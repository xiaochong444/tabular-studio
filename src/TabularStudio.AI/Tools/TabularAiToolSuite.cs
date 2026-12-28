using System.Text.Json;
using System.Text.Json.Nodes;
using TabularStudio.AI.Governance;
using TabularStudio.AI.KnowledgeBase;
using TabularStudio.Bpa.Optimizer;
using TabularStudio.Bpa.Rules;
using TabularStudio.Bpa.VertiPaq;
using TabularStudio.Connectivity.Abstractions;
using TabularStudio.Connectivity.AnalysisServices;
using TabularStudio.Core.Model;
using TabularStudio.Core.TomBridge;
using TabularStudio.Core.Undo;
using TabularStudio.Dax.Analyzer;
using TabularStudio.Dax.Formatter;
using TabularStudio.Dax.Refactoring;
using TabularStudio.Scripting.Engine;
using TabularStudio.Scripting.Macros;

namespace TabularStudio.AI.Tools;

public sealed record AiToolSpec(
    string Name,
    string Description,
    PermissionResource RequiredResource,
    PermissionAccess RequiredAccess,
    JsonObject InputSchema,
    string Category = "General",
    string? Title = null,
    bool ReadOnlyHint = false,
    bool DestructiveHint = false,
    bool IdempotentHint = false,
    bool OpenWorldHint = false);

public sealed record AiToolExecutionResult(
    bool Success,
    string ContentJson,
    bool MutatedModel = false,
    string? Error = null);

public interface IWorkspaceModelAccessor
{
    long Version { get; }
    TabularModel GetCurrentModel();
    UndoManager GetUndoManager();
    string? GetConnectedServer();
    AsConnectionInfo? GetConnectionInfo();
    void SetConnectedServer(string? connectedServer, string? databaseName = null);
    void SetConnectedServer(AsConnectionInfo? connectionInfo, string? databaseName = null);
    void UpdateServerBaseline(DateTime? lastSchemaUpdateUtc, int? serverCompatibilityLevel, bool syncModelCompatibilityLevel = false);
    void SetModel(TabularModel model, string? connectedServer = null);
    void SetModel(TabularModel model, AsConnectionInfo? connectionInfo);
    T Mutate<T>(string description, Func<TabularModel, T> action);
    void Mutate(string description, Action<TabularModel> action);
    bool Undo();
    bool Redo();
    void NotifyModelMutated(string reason);
}

/// <summary>
/// Shared tool suite invoked by BOTH the built-in AI Assistant and the local Streamable HTTP MCP Server.
/// Exposes 54 first-class semantic modeling, SQL/warehouse import, Time Intelligence, DAX, BPA,
/// C# macro, and SSAS deployment/refresh tools with unified PermissionGrants, GovernancePolicy,
/// atomic Undo/Redo snapshots, and JSONL audit logging.
/// </summary>
public sealed partial class TabularAiToolSuite
{
    private readonly IWorkspaceModelAccessor _workspace;
    private readonly BpaAnalyzerEngine _bpa;
    private readonly CSharpScriptEngine _scriptEngine;
    private readonly MacroLibraryService _macros;
    private readonly AnalysisServicesQueryService _queryService;
    private readonly DataConnectorRegistry _connectors;
    private readonly JsonlAiAuditLog _auditLog;
    private readonly KnowledgeBaseService _kb;

    public TabularAiToolSuite(
        IWorkspaceModelAccessor workspace,
        BpaAnalyzerEngine bpa,
        CSharpScriptEngine scriptEngine,
        MacroLibraryService macros,
        AnalysisServicesQueryService queryService,
        DataConnectorRegistry connectors,
        JsonlAiAuditLog auditLog,
        KnowledgeBaseService kb)
    {
        _workspace = workspace;
        _bpa = bpa;
        _scriptEngine = scriptEngine;
        _macros = macros;
        _queryService = queryService;
        _connectors = connectors;
        _auditLog = auditLog;
        _kb = kb;
    }

    public IWorkspaceModelAccessor Workspace => _workspace;
    public DataConnectorRegistry Connectors => _connectors;
    public MacroLibraryService Macros => _macros;
    public BpaAnalyzerEngine Bpa => _bpa;

    public async Task<AiToolExecutionResult> InvokeAsync(
        string toolName,
        JsonObject? arguments,
        PermissionGrants grants,
        GovernancePolicy policy,
        string surface,
        CancellationToken ct = default)
    {
        var spec = GetToolSpecs().FirstOrDefault(t => t.Name.Equals(toolName, StringComparison.OrdinalIgnoreCase));
        if (spec is null)
            return Fail($"Unknown tool '{toolName}'. Call tools/list to discover all available tools.");

        if (surface == "Mcp" && policy.McpDisabledTools.Contains(spec.Name))
        {
            _auditLog.Record(surface, "PolicyDenied", spec.Name, "Denied", "Disabled by McpDisabledTools policy.");
            return Fail($"Tool '{spec.Name}' is disabled by enterprise policy.");
        }

        if (!grants.Allows(spec.RequiredResource, spec.RequiredAccess))
        {
            var msg = $"Permission denied: '{spec.Name}' requires {spec.RequiredResource}:{spec.RequiredAccess}, current grant is {grants.Get(spec.RequiredResource)}.";
            _auditLog.Record(surface, "PolicyDenied", spec.Name, "Denied", msg);
            return Fail(msg);
        }

        try
        {
            var result = await DispatchToolAsync(spec.Name, arguments ?? new JsonObject(), policy, surface, ct);
            if (!result.Success && string.IsNullOrWhiteSpace(result.Error))
                return result with { Error = "Tool execution failed." };
            return result;
        }
        catch (Exception ex)
        {
            _auditLog.Record(surface, "ToolCall", spec.Name, "Failed", ex.Message);
            return Fail(ex.Message);
        }
    }

    private static readonly JsonSerializerOptions PrettyJson = new() { WriteIndented = true };

    private static AiToolExecutionResult Ok(object payload, bool mutated = false) =>
        new(true, JsonSerializer.Serialize(payload, PrettyJson), mutated);

    private static AiToolExecutionResult Fail(string message) =>
        new(false, JsonSerializer.Serialize(new { error = message }, PrettyJson), false, message);

    private static bool Matches(string? text, string q) =>
        !string.IsNullOrEmpty(text) && text.Contains(q, StringComparison.OrdinalIgnoreCase);

    private static string? GetStr(JsonObject args, string key)
    {
        if (!args.TryGetPropertyValue(key, out var node) || node is null) return null;
        return node is JsonValue v && v.TryGetValue<string>(out var s) ? s : node.ToJsonString();
    }

    private static string RequireStr(JsonObject args, string key)
    {
        var s = GetStr(args, key);
        if (string.IsNullOrWhiteSpace(s))
            throw new ArgumentException($"Missing required parameter '{key}'.");
        return s.Trim();
    }

    private static bool? GetBool(JsonObject args, string key)
    {
        if (!args.TryGetPropertyValue(key, out var node) || node is null) return null;
        if (node is JsonValue v)
        {
            if (v.TryGetValue<bool>(out var b)) return b;
            if (v.TryGetValue<string>(out var s) && bool.TryParse(s, out var pb)) return pb;
        }
        return null;
    }

    private static int? GetInt(JsonObject args, string key)
    {
        if (!args.TryGetPropertyValue(key, out var node) || node is null) return null;
        if (node is JsonValue v)
        {
            if (v.TryGetValue<int>(out var i)) return i;
            if (v.TryGetValue<string>(out var s) && int.TryParse(s, out var pi)) return pi;
        }
        return null;
    }

    private static List<string> GetStringList(JsonObject args, string key)
    {
        var list = new List<string>();
        if (!args.TryGetPropertyValue(key, out var node) || node is null) return list;
        if (node is JsonArray arr)
        {
            foreach (var item in arr)
            {
                if (item is JsonValue v && v.TryGetValue<string>(out var s) && !string.IsNullOrWhiteSpace(s))
                    list.Add(s.Trim());
            }
        }
        else if (node is JsonValue sv && sv.TryGetValue<string>(out var csv) && !string.IsNullOrWhiteSpace(csv))
        {
            list.AddRange(csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        }
        return list;
    }

    private static Dictionary<string, string> GetStringMap(JsonObject args, string key)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!args.TryGetPropertyValue(key, out var node) || node is not JsonObject obj) return map;
        foreach (var kv in obj)
        {
            if (kv.Value is null) continue;
            map[kv.Key] = kv.Value is JsonValue v && v.TryGetValue<string>(out var s) ? s : kv.Value.ToJsonString();
        }
        return map;
    }
}
