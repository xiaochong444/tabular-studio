using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc;
using TabularStudio.AI.Governance;
using TabularStudio.AI.Mcp;
using TabularStudio.AI.Providers;
using TabularStudio.Connectivity.Abstractions;
using TabularStudio.Connectivity.AnalysisServices;
using TabularStudio.Core.Model;
using TabularStudio.Core.TomBridge;
using TabularStudio.Git;
using TabularStudio.SemanticBridge.Databricks;
using TabularStudio.Server.Services;

namespace TabularStudio.Server.Controllers;

[ApiController]
[Route("api/connect")]
public sealed class ConnectivityController : ControllerBase
{
    private readonly WorkspaceSession _session;
    private readonly AnalysisServicesQueryService _queryService;
    private readonly DataConnectorRegistry _registry;

    public ConnectivityController(WorkspaceSession session, AnalysisServicesQueryService queryService, DataConnectorRegistry registry)
    {
        _session = session;
        _queryService = queryService;
        _registry = registry;
    }

    private AsConnectionInfo? ResolveConnection(string? rawServer, string? authMode = null, string? username = null, string? password = null)
    {
        var active = _session.GetConnectionInfo();
        if (string.IsNullOrWhiteSpace(rawServer))
            return active;

        var trimmed = rawServer.Trim();
        var reuseSession = string.IsNullOrWhiteSpace(authMode)
            || authMode.Equals("Session", StringComparison.OrdinalIgnoreCase);

        if (active is not null
            && reuseSession
            && string.IsNullOrWhiteSpace(username)
            && (trimmed.Equals(active.Server, StringComparison.OrdinalIgnoreCase)
                || trimmed.Equals(active.ToSafeDisplayString(), StringComparison.OrdinalIgnoreCase)))
        {
            return active;
        }

        return AsConnectionInfo.FromInput(trimmed, reuseSession ? null : authMode, username, password);
    }

    [HttpGet("pbi-instances")]
    public IActionResult DiscoverPbi() => Ok(OfficialTomBridge.DiscoverLocalPowerBiInstances());

    [HttpPost("databases")]
    public IActionResult ListDatabases([FromBody] ServerConnectRequest req)
    {
        var conn = ResolveConnection(req.ConnectionString, req.AuthMode, req.Username, req.Password);
        if (conn is null || string.IsNullOrWhiteSpace(conn.Server))
            return BadRequest(new { error = "请填写服务器地址或连接字符串。" });
        return Ok(OfficialTomBridge.ListDatabases(conn));
    }

    [HttpPost("open-server")]
    public IActionResult OpenFromServer([FromBody] ServerConnectRequest req)
    {
        var conn = ResolveConnection(req.ConnectionString, req.AuthMode, req.Username, req.Password);
        if (conn is null || string.IsNullOrWhiteSpace(conn.Server))
            return BadRequest(new { error = "请填写服务器地址或连接字符串。" });
        var model = OfficialTomBridge.LoadFromServer(conn, req.DatabaseName);
        _session.SetModel(model, conn);
        return Ok(new { connectedServer = conn.ToSafeDisplayString(), model });
    }

    [HttpPost("query")]
    public async Task<IActionResult> RunDaxQuery([FromBody] DaxQueryExecuteRequest req, CancellationToken ct)
    {
        var conn = ResolveConnection(req.ConnectionString, req.AuthMode, req.Username, req.Password);
        if (conn is null || string.IsNullOrWhiteSpace(conn.Server))
            return BadRequest(new { error = "Not connected to an Analysis Services / Power BI Desktop instance. Connect via Server dialog first." });

        var db = string.IsNullOrWhiteSpace(req.DatabaseName) ? _session.GetCurrentModel().DatabaseName : req.DatabaseName;
        var res = await _queryService.ExecuteDaxQueryAsync(conn, db, req.Query, req.MaxRows > 0 ? req.MaxRows : 500, ct);
        return Ok(res);
    }

    [HttpPost("preview")]
    public async Task<IActionResult> PreviewTable([FromBody] TablePreviewRequest req, CancellationToken ct)
    {
        var conn = _session.GetConnectionInfo();
        if (conn is null || string.IsNullOrWhiteSpace(conn.Server))
        {
            // Offline structural preview fallback so UI remains informative even without live AS
            var tbl = _session.GetCurrentModel().GetTable(req.TableName);
            if (tbl is null) return NotFound(new { error = $"Table '{req.TableName}' not found." });
            var cols = tbl.Columns.Select(c => c.Name).ToList();
            return Ok(new QueryResultTable(cols, [], 0, 0, $"EVALUATE TOPN({req.TopN}, '{tbl.Name}') -- Connect to Power BI Desktop / SSAS / Fabric to fetch live rows"));
        }

        var res = await _queryService.PreviewTableAsync(conn, _session.GetCurrentModel().DatabaseName, req.TableName, req.TopN > 0 ? req.TopN : 100, ct);
        return Ok(res);
    }

    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh([FromBody] RefreshRequest req, CancellationToken ct)
    {
        var conn = _session.GetConnectionInfo();
        if (conn is null || string.IsNullOrWhiteSpace(conn.Server))
            return BadRequest(new { error = "Connect to a live Power BI / Analysis Services server before refreshing." });

        var rt = Enum.TryParse<RefreshType>(req.RefreshType, true, out var parsed) ? parsed : RefreshType.Full;
        var job = await _queryService.TriggerRefreshAsync(conn, _session.GetCurrentModel().DatabaseName, req.TableName, rt, ct);
        if (job.Status.Equals("Succeeded", StringComparison.OrdinalIgnoreCase))
        {
            _session.UpdateServerBaseline(job.NewServerLastSchemaUpdateUtc, job.NewServerCompatibilityLevel);
        }
        return Ok(job);
    }

    [HttpGet("refresh/jobs")]
    public IActionResult GetRefreshJobs() => Ok(_queryService.Jobs);

    [HttpPost("deploy")]
    public IActionResult Deploy([FromBody] DeployModelRequest req)
    {
        var conn = ResolveConnection(req.ConnectionString, req.AuthMode, req.Username, req.Password);
        if (conn is null || string.IsNullOrWhiteSpace(conn.Server))
            return BadRequest(new { error = "请填写目标服务器地址。" });

        var opts = new DeploymentOptions(conn.Server, req.DatabaseName, true, req.DeployPartitions, req.DeployRoles, req.DeployDataSources);
        var result = OfficialTomBridge.DeployToServer(_session.GetCurrentModel(), opts, req.Execute, req.Force, conn);
        if (result.Success && req.Execute)
        {
            _session.SetConnectedServer(conn, req.DatabaseName);
            _session.UpdateServerBaseline(result.NewServerLastSchemaUpdateUtc, result.NewServerCompatibilityLevel, syncModelCompatibilityLevel: true);
        }
        return Ok(result);
    }

    [HttpPost("save-server")]
    public IActionResult SaveMetadataToServer([FromBody] SaveServerRequest? req = null)
    {
        var conn = _session.GetConnectionInfo();
        if (conn is null || string.IsNullOrWhiteSpace(conn.Server))
            return BadRequest(new { error = "Not connected to a live Analysis Services / Power BI server. Connect or Deploy first." });

        var model = _session.GetCurrentModel();
        var result = OfficialTomBridge.SaveMetadataToServer(model, conn, model.DatabaseName, req?.Force ?? false);
        if (result.Success)
        {
            _session.UpdateServerBaseline(result.NewServerLastSchemaUpdateUtc, result.NewServerCompatibilityLevel, syncModelCompatibilityLevel: true);
        }
        return Ok(result);
    }

    [HttpGet("plugins")]
    public IActionResult ListPlugins() => Ok(_registry.ListConnectors());

    [HttpPost("plugins/{providerId}/test")]
    public async Task<IActionResult> TestPlugin(string providerId, [FromBody] Dictionary<string, string> settings, CancellationToken ct)
    {
        var plugin = _registry.GetPlugin(providerId);
        if (plugin is null) return NotFound(new { error = $"Connector plugin '{providerId}' not found." });
        var (success, message) = await plugin.TestConnectionAsync(settings, ct);
        return Ok(new { success, message });
    }

    [HttpPost("plugins/{providerId}/browse")]
    public async Task<IActionResult> BrowsePlugin(string providerId, [FromBody] Dictionary<string, string> settings, CancellationToken ct)
    {
        var plugin = _registry.GetPlugin(providerId);
        if (plugin is null) return NotFound(new { error = $"Connector plugin '{providerId}' not found." });
        var objects = await plugin.BrowseSchemaAsync(settings, ct);
        var model = _session.GetCurrentModel();
        var enriched = objects.Select(o =>
        {
            var existing = SourceImportMatcher.FindExistingTable(model, o, settings);
            return new
            {
                o.Schema,
                o.Name,
                o.ObjectType,
                o.Columns,
                alreadyInModel = existing is not null,
                existingTableName = existing?.Name
            };
        }).ToList();
        return Ok(enriched);
    }

    [HttpPost("plugins/{providerId}/import-tables")]
    public async Task<IActionResult> ImportTablesFromPlugin(string providerId, [FromBody] ImportTablesFromPluginRequest req, CancellationToken ct)
    {
        var plugin = _registry.GetPlugin(providerId);
        if (plugin is null) return NotFound(new { error = $"Connector plugin '{providerId}' not found." });

        var schemaObjects = await plugin.BrowseSchemaAsync(req.Settings, ct);
        var wanted = req.Tables is { Count: > 0 }
            ? new HashSet<string>(req.Tables, StringComparer.OrdinalIgnoreCase)
            : null;

        var selected = wanted is null
            ? schemaObjects.ToList()
            : schemaObjects.Where(o => wanted.Contains(o.Name) || wanted.Contains($"{o.Schema}.{o.Name}")).ToList();

        if (selected.Count == 0)
            return BadRequest(new { error = "No matching tables found in source database." });

        var currentModel = _session.GetCurrentModel();
        var toImport = new List<SourceObjectSchema>();
        var skippedTables = new List<string>();
        foreach (var obj in selected)
        {
            var existing = SourceImportMatcher.FindExistingTable(currentModel, obj, req.Settings, req.DataSourceName);
            if (existing is not null)
            {
                var label = existing.Name.Equals(obj.Name, StringComparison.OrdinalIgnoreCase)
                    ? $"{obj.Schema}.{obj.Name}"
                    : $"{obj.Schema}.{obj.Name} → {existing.Name}";
                skippedTables.Add(label);
            }
            else
            {
                toImport.Add(obj);
            }
        }

        if (toImport.Count == 0)
        {
            return BadRequest(new
            {
                error = $"所选表或视图已存在于当前模型中，不能重复导入：{string.Join("、", skippedTables)}",
                skippedTables
            });
        }

        var importedTables = new List<string>();
        _session.Mutate($"Import {toImport.Count} table(s) from {providerId}", model =>
        {
            var server = req.Settings.GetValueOrDefault("server", "localhost");
            var database = req.Settings.GetValueOrDefault("database", "master");
            var dsName = !string.IsNullOrWhiteSpace(req.DataSourceName)
                ? req.DataSourceName.Trim()
                : model.DataSources.FirstOrDefault(d =>
                      d.Type.Equals("provider", StringComparison.OrdinalIgnoreCase) &&
                      d.ConnectionString.Contains(database, StringComparison.OrdinalIgnoreCase))?.Name
                  ?? $"SqlServer_{database}";

            if (providerId.Equals("sqlserver", StringComparison.OrdinalIgnoreCase) && !req.UseMPartition)
            {
                if (!model.DataSources.Any(d => d.Name.Equals(dsName, StringComparison.OrdinalIgnoreCase)))
                {
                    var user = req.Settings.GetValueOrDefault("username");
                    var pwd = req.Settings.GetValueOrDefault("password");
                    var authPart = string.IsNullOrWhiteSpace(user)
                        ? "Integrated Security=True"
                        : $"User ID={user};Password={pwd}";
                    model.DataSources.Add(new TabularDataSource
                    {
                        Name = dsName,
                        Type = "provider",
                        Provider = "System.Data.SqlClient",
                        ConnectionString = $"Data Source={server};Initial Catalog={database};{authPart};TrustServerCertificate=True;",
                        ImpersonationMode = "impersonateServiceAccount",
                        Description = $"SQL Server source ({server}/{database})"
                    });
                }
            }

            foreach (var obj in toImport)
            {
                if (SourceImportMatcher.FindExistingTable(model, obj, req.Settings, dsName) is not null) continue;
                var tableGroup = obj.Name.StartsWith("Fact", StringComparison.OrdinalIgnoreCase) ? "Facts"
                    : obj.Name.StartsWith("Dim", StringComparison.OrdinalIgnoreCase) ? "Dimensions"
                    : "Imported";
                var tbl = model.AddTable(obj.Name, $"Imported from {obj.Schema}.{obj.Name}", tableGroup);
                if (obj.Name.Contains("Date", StringComparison.OrdinalIgnoreCase))
                    tbl.DataCategory = "Time";

                foreach (var c in obj.Columns)
                {
                    var col = tbl.AddColumn(c.Name, c.SuggestedTabularType, c.Name);
                    col.IsNullable = c.IsNullable;
                    if (c.Name.EndsWith("Key", StringComparison.OrdinalIgnoreCase) || c.Name.EndsWith("Id", StringComparison.OrdinalIgnoreCase))
                        col.SummarizeBy = SummarizeBy.None;
                }

                var partMode = Enum.TryParse<ModeType>(req.StorageMode, true, out var parsedMode) ? parsedMode : ModeType.Import;
                if (providerId.Equals("sqlserver", StringComparison.OrdinalIgnoreCase) && !req.UseMPartition)
                {
                    var colList = string.Join(", ", obj.Columns.Select(c => $"[{c.Name}]"));
                    tbl.AddPartition(obj.Name, PartitionSourceType.Query, $"SELECT {colList} FROM [{obj.Schema}].[{obj.Name}]", partMode, dsName);
                }
                else
                {
                    var mExpr = plugin.GenerateMPartitionExpression(req.Settings, obj);
                    tbl.AddPartition(obj.Name, PartitionSourceType.M, mExpr, partMode);
                }
                importedTables.Add(tbl.Name);
            }
        });

        return Ok(new
        {
            importedCount = importedTables.Count,
            importedTables,
            skippedCount = skippedTables.Count,
            skippedTables,
            model = _session.GetCurrentModel()
        });
    }
}

[ApiController]
[Route("api/bridge")]
public sealed class SemanticBridgeController : ControllerBase
{
    private readonly WorkspaceSession _session;
    public SemanticBridgeController(WorkspaceSession session) => _session = session;

    [HttpPost("databricks/import")]
    public IActionResult ImportDatabricksMetricView([FromBody] MetricViewImportRequest req)
    {
        var result = _session.Mutate("Semantic Bridge: Import Databricks Metric View", m =>
            DatabricksMetricViewService.ImportIntoModel(m, req.Yaml, req.Hostname, req.HttpPath, req.OverrideTableName));
        return Ok(new { result, model = _session.GetCurrentModel() });
    }
}

[ApiController]
[Route("api/ai")]
public sealed class AiController : ControllerBase
{
    private readonly AiChatService _ai;
    private readonly GovernancePolicy _policy;
    private readonly JsonlAiAuditLog _audit;

    public AiController(AiChatService ai, GovernancePolicy policy, JsonlAiAuditLog audit)
    {
        _ai = ai;
        _policy = policy;
        _audit = audit;
    }

    [HttpGet("status")]
    public IActionResult Status() => Ok(new
    {
        provider = _ai.Settings.Provider.ToString(),
        endpoint = _ai.Settings.Endpoint,
        modelName = _ai.Settings.ModelName,
        hasApiKey = !string.IsNullOrWhiteSpace(_ai.Settings.ApiKey),
        permissions = _ai.Settings.Permissions,
        policy = _policy,
        skills = AiChatService.BuiltInSkills,
        history = _ai.History,
        recentAudit = _audit.ReadRecent(30),
        auditDirectory = _audit.LogDirectory
    });

    [HttpPut("settings")]
    public IActionResult UpdateSettings([FromBody] UpdateAiSettingsRequest req)
    {
        if (Enum.TryParse<AiProviderType>(req.Provider, true, out var pt)) _ai.Settings.Provider = pt;
        if (req.ApiKey is not null) _ai.Settings.ApiKey = req.ApiKey;
        if (req.Endpoint is not null) _ai.Settings.Endpoint = req.Endpoint;
        if (!string.IsNullOrWhiteSpace(req.ModelName)) _ai.Settings.ModelName = req.ModelName;
        if (req.OrganizationId is not null) _ai.Settings.OrganizationId = req.OrganizationId;
        if (req.Permissions is not null)
        {
            _ai.Settings.Permissions.ModelMetadata = req.Permissions.ModelMetadata;
            _ai.Settings.Permissions.ModelData = req.Permissions.ModelData;
            _ai.Settings.Permissions.Bpa = req.Permissions.Bpa;
            _ai.Settings.Permissions.Documents = req.Permissions.Documents;
            _ai.Settings.Permissions.Macros = req.Permissions.Macros;
        }
        return Status();
    }

    [HttpPut("policy")]
    public IActionResult UpdatePolicy([FromBody] GovernancePolicy updated)
    {
        _policy.DisableAi = updated.DisableAi;
        _policy.DisableMcpServer = updated.DisableMcpServer;
        _policy.RequireMcpAccessToken = updated.RequireMcpAccessToken;
        _policy.BlockUnsafeScripts = updated.BlockUnsafeScripts;
        return Status();
    }

    [HttpPost("chat")]
    public async Task<IActionResult> Chat([FromBody] ChatMessageRequest req, CancellationToken ct)
    {
        var resp = await _ai.SendMessageAsync(req.Message, req.SkillId, req.Locale, ct);
        return Ok(resp);
    }

    [HttpPost("clear")]
    public IActionResult Clear()
    {
        _ai.ClearHistory();
        return Ok(new { cleared = true });
    }
}

[ApiController]
[Route("api/mcp")]
public sealed class McpController : ControllerBase
{
    private readonly McpProtocolHandler _mcp;

    public McpController(McpProtocolHandler mcp) => _mcp = mcp;

    [HttpGet("status")]
    public IActionResult GetStatus()
    {
        var uri = $"{Request.Scheme}://{Request.Host}/mcp";
        return Ok(new
        {
            isEnabled = _mcp.Config.IsEnabled,
            serverUri = uri,
            accessToken = _mcp.Config.AccessToken,
            requireAccessToken = _mcp.Config.RequireAccessToken,
            permissions = _mcp.Config.Permissions,
            snippets = _mcp.BuildClientRegistrationSnippets(uri),
            catalog = _mcp.GetCapabilityCatalog()
        });
    }

    [HttpGet("guide")]
    public IActionResult GetAgentGuide() =>
        Content(_mcp.BuildAgentInstructions(), "text/markdown");

    [HttpPut("config")]
    public IActionResult UpdateConfig([FromBody] UpdateMcpConfigRequest req)
    {
        if (req.IsEnabled.HasValue) _mcp.Config.IsEnabled = req.IsEnabled.Value;
        if (req.RequireAccessToken.HasValue) _mcp.Config.RequireAccessToken = req.RequireAccessToken.Value;
        if (req.Permissions is not null)
        {
            _mcp.Config.Permissions.ModelMetadata = req.Permissions.ModelMetadata;
            _mcp.Config.Permissions.ModelData = req.Permissions.ModelData;
            _mcp.Config.Permissions.Bpa = req.Permissions.Bpa;
            _mcp.Config.Permissions.Documents = req.Permissions.Documents;
            _mcp.Config.Permissions.Macros = req.Permissions.Macros;
        }
        return GetStatus();
    }

    [HttpPost("regenerate-token")]
    public IActionResult RegenerateToken()
    {
        _mcp.Config.AccessToken = McpServerConfig.GenerateToken();
        return GetStatus();
    }
}

[ApiController]
[Route("api/git")]
public sealed class GitController : ControllerBase
{
    private readonly WorkspaceSession _session;
    private readonly GitCliService _git;

    public GitController(WorkspaceSession session, GitCliService git)
    {
        _session = session;
        _git = git;
    }

    private string ResolveWorkingDir(string? path)
    {
        if (!string.IsNullOrWhiteSpace(path)) return path;
        var sp = _session.GetCurrentModel().SourcePath;
        if (!string.IsNullOrWhiteSpace(sp))
            return Directory.Exists(sp) ? sp : Path.GetDirectoryName(sp) ?? Environment.CurrentDirectory;
        return Environment.CurrentDirectory;
    }

    [HttpGet("status")]
    public async Task<IActionResult> Status([FromQuery] string? path, CancellationToken ct) =>
        Ok(await _git.GetStatusAsync(ResolveWorkingDir(path), ct));

    [HttpPost("stage")]
    public async Task<IActionResult> Stage([FromBody] GitFileActionRequest req, CancellationToken ct) =>
        Ok(await _git.StageFileAsync(ResolveWorkingDir(req.RepoPath), req.FilePath, ct));

    [HttpPost("unstage")]
    public async Task<IActionResult> Unstage([FromBody] GitFileActionRequest req, CancellationToken ct) =>
        Ok(await _git.UnstageFileAsync(ResolveWorkingDir(req.RepoPath), req.FilePath, ct));

    [HttpPost("commit")]
    public async Task<IActionResult> Commit([FromBody] GitCommitRequest req, CancellationToken ct) =>
        Ok(await _git.CommitAsync(ResolveWorkingDir(req.RepoPath), req.Message, req.StageAll, ct));

    [HttpGet("diff")]
    public async Task<IActionResult> Diff([FromQuery] string? repoPath, [FromQuery] string? filePath, CancellationToken ct) =>
        Ok(await _git.GetDiffAsync(ResolveWorkingDir(repoPath), filePath, ct));
}

public sealed record ServerConnectRequest(
    string ConnectionString,
    string? DatabaseName = null,
    string? AuthMode = null,
    string? Username = null,
    string? Password = null);
public sealed record DaxQueryExecuteRequest(
    string Query,
    string? ConnectionString = null,
    string? DatabaseName = null,
    int MaxRows = 500,
    string? AuthMode = null,
    string? Username = null,
    string? Password = null);
public sealed record TablePreviewRequest(string TableName, int TopN = 100);
public sealed record RefreshRequest(string? TableName, string RefreshType = "Full");
public sealed record DeployModelRequest(
    string ConnectionString,
    string DatabaseName,
    bool DeployPartitions,
    bool DeployRoles,
    bool DeployDataSources,
    bool Execute,
    bool Force = false,
    string? AuthMode = null,
    string? Username = null,
    string? Password = null);
public sealed record SaveServerRequest(bool Force = false);
public sealed record MetricViewImportRequest(string Yaml, string Hostname, string HttpPath, string? OverrideTableName = null);
public sealed record UpdateAiSettingsRequest(string? Provider, string? ApiKey, string? Endpoint, string? ModelName, string? OrganizationId, PermissionGrants? Permissions);
public sealed record ChatMessageRequest(string Message, string? SkillId = null, string? Locale = null);
public sealed record UpdateMcpConfigRequest(bool? IsEnabled, bool? RequireAccessToken, PermissionGrants? Permissions);
public sealed record GitFileActionRequest(string? RepoPath, string FilePath);
public sealed record GitCommitRequest(string? RepoPath, string Message, bool StageAll = true);
public sealed record ImportTablesFromPluginRequest(Dictionary<string, string> Settings, List<string>? Tables = null, bool UseMPartition = false, string? DataSourceName = null, string? StorageMode = null);
