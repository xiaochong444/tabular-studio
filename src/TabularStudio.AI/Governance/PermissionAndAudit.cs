using System.Text.Json;

namespace TabularStudio.AI.Governance;

public enum PermissionResource
{
    ModelMetadata,
    ModelData,
    Bpa,
    Documents,
    Macros
}

public enum PermissionAccess
{
    Deny = 0,
    Read = 1,
    Write = 2
}

public sealed class PermissionGrants
{
    public PermissionAccess ModelMetadata { get; set; } = PermissionAccess.Write;
    public PermissionAccess ModelData { get; set; } = PermissionAccess.Read;
    public PermissionAccess Bpa { get; set; } = PermissionAccess.Write;
    public PermissionAccess Documents { get; set; } = PermissionAccess.Write;
    public PermissionAccess Macros { get; set; } = PermissionAccess.Write;

    public PermissionAccess Get(PermissionResource resource) => resource switch
    {
        PermissionResource.ModelMetadata => ModelMetadata,
        PermissionResource.ModelData => ModelData,
        PermissionResource.Bpa => Bpa,
        PermissionResource.Documents => Documents,
        PermissionResource.Macros => Macros,
        _ => PermissionAccess.Deny
    };

    public bool Allows(PermissionResource resource, PermissionAccess required) =>
        Get(resource) >= required;
}

public sealed class GovernancePolicy
{
    public bool DisableAi { get; set; }
    public bool DisableMcpServer { get; set; }
    public bool RequireMcpAccessToken { get; set; } = true;
    public bool BlockUnsafeScripts { get; set; }
    public HashSet<string> McpDisabledTools { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public string? AuditLogDirectory { get; set; }
    public int AuditRetentionDays { get; set; } = 30;
}

public sealed record AiAuditRecord(
    DateTimeOffset TimestampUtc,
    string Surface,      // "AiChat" or "Mcp"
    string EventType,    // "ToolCall", "ScriptExecuted", "PolicyDenied"
    string ToolName,
    string Outcome,      // "Succeeded", "Denied", "Failed"
    string? Summary,
    string? SavedScriptFile = null);

/// <summary>
/// Append-only JSONL AI & MCP audit logger with verbatim C# script archival.
/// </summary>
public sealed class JsonlAiAuditLog
{
    private readonly string _directory;
    private readonly object _lock = new();

    public JsonlAiAuditLog(string? directory = null)
    {
        _directory = directory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "TabularStudio", "AuditLogs");
    }

    public string LogDirectory => _directory;

    public void Record(string surface, string eventType, string toolName, string outcome, string? summary = null, string? executedScript = null)
    {
        try
        {
            Directory.CreateDirectory(_directory);
            string? scriptFile = null;
            if (!string.IsNullOrWhiteSpace(executedScript))
            {
                var scriptsDir = Path.Combine(_directory, "scripts");
                Directory.CreateDirectory(scriptsDir);
                scriptFile = $"{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N")[..6]}.csx";
                File.WriteAllText(Path.Combine(scriptsDir, scriptFile), executedScript);
            }

            var rec = new AiAuditRecord(DateTimeOffset.UtcNow, surface, eventType, toolName, outcome, summary, scriptFile);
            var line = JsonSerializer.Serialize(rec) + Environment.NewLine;
            var logFile = Path.Combine(_directory, $"ai-audit-{DateTimeOffset.UtcNow:yyyy-MM-dd}.jsonl");

            lock (_lock)
            {
                File.AppendAllText(logFile, line);
            }
        }
        catch
        {
            // Audit failure must never crash modeling operations
        }
    }

    public IReadOnlyList<AiAuditRecord> ReadRecent(int maxEntries = 50)
    {
        var results = new List<AiAuditRecord>();
        if (!Directory.Exists(_directory)) return results;

        foreach (var file in Directory.GetFiles(_directory, "ai-audit-*.jsonl").OrderByDescending(f => f))
        {
            foreach (var line in File.ReadLines(file).Reverse())
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                try
                {
                    var rec = JsonSerializer.Deserialize<AiAuditRecord>(line);
                    if (rec is not null) results.Add(rec);
                }
                catch { }
                if (results.Count >= maxEntries) return results;
            }
        }
        return results;
    }
}
