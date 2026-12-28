using Microsoft.AspNetCore.Mvc;
using TabularStudio.AI.Governance;
using TabularStudio.AI.KnowledgeBase;
using TabularStudio.Bpa.Optimizer;
using TabularStudio.Bpa.VertiPaq;
using TabularStudio.Connectivity.Abstractions;
using TabularStudio.Connectivity.AnalysisServices;
using TabularStudio.Connectivity.Pivot;
using TabularStudio.Connectivity.Refresh;
using TabularStudio.Core.Diff;
using TabularStudio.Core.Model;
using TabularStudio.Core.Serialization;
using TabularStudio.Dax.Debugger;
using TabularStudio.Server.Services;

namespace TabularStudio.Server.Controllers;

/* 1. Interactive DAX Source-Level Debugger */
[ApiController]
[Route("api/debugger")]
public sealed class DebuggerController : ControllerBase
{
    private readonly WorkspaceSession _session;
    private readonly DaxDebuggerService _debugger;
    private readonly AnalysisServicesQueryService _asQuery;

    public DebuggerController(WorkspaceSession session, DaxDebuggerService debugger, AnalysisServicesQueryService asQuery)
    {
        _session = session;
        _debugger = debugger;
        _asQuery = asQuery;
    }

    [HttpPost("start")]
    public async Task<IActionResult> Start([FromBody] DebugStartRequest req, CancellationToken ct)
    {
        var model = _session.GetCurrentModel();
        var expr = req.Expression;
        if (string.IsNullOrWhiteSpace(expr) && !string.IsNullOrWhiteSpace(req.MeasureName))
        {
            expr = model.AllMeasures.FirstOrDefault(m => m.Name.Equals(req.MeasureName, StringComparison.OrdinalIgnoreCase))?.Expression ?? "0";
        }

        var conn = _session.GetConnectionInfo();
        Func<string, Task<string?>>? liveEval = conn is null || string.IsNullOrWhiteSpace(conn.Server)
            ? null
            : async (dax) =>
            {
                var r = await _asQuery.ExecuteDaxQueryAsync(conn, model.DatabaseName, dax, 1, ct);
                return r.Rows.FirstOrDefault()?.FirstOrDefault()?.ToString();
            };

        var state = await _debugger.StartModelSessionAsync(expr ?? "0", model, req.InitialContext, liveEval, ct);
        return Ok(state);
    }

    [HttpPost("{sessionId}/step-into")]
    public async Task<IActionResult> StepInto(string sessionId, CancellationToken ct) =>
        Ok(await _debugger.StepIntoAsync(sessionId, ct));

    [HttpPost("{sessionId}/step-over")]
    public async Task<IActionResult> StepOver(string sessionId, CancellationToken ct) =>
        Ok(await _debugger.StepOverAsync(sessionId, ct));

    [HttpPost("{sessionId}/jump")]
    public async Task<IActionResult> Jump(string sessionId, [FromBody] DebugJumpRequest req) =>
        Ok(await _debugger.JumpToNodeAsync(sessionId, req.NodeId));

    [HttpPost("{sessionId}/toggle-filter")]
    public async Task<IActionResult> ToggleFilter(string sessionId, [FromBody] DebugToggleFilterRequest req, CancellationToken ct) =>
        Ok(await _debugger.ToggleFilterAsync(sessionId, req.FilterId, req.Enabled, ct));

    [HttpPost("{sessionId}/add-filter")]
    public async Task<IActionResult> AddFilter(string sessionId, [FromBody] DebugAddFilterRequest req, CancellationToken ct) =>
        Ok(await _debugger.AddFilterAsync(sessionId, req.TableName, req.ColumnName, req.FilterExpression, ct));

    [HttpPost("{sessionId}/watch")]
    public async Task<IActionResult> Watch(string sessionId, [FromBody] DebugWatchRequest req, CancellationToken ct) =>
        Ok(await _debugger.EvaluateWatchAsync(sessionId, req.Expression, ct));

    [HttpDelete("{sessionId}")]
    public IActionResult Stop(string sessionId)
    {
        _debugger.StopSession(sessionId);
        return Ok(new { stopped = true });
    }
}

/* 2. Local DAX Performance Optimizer */
[ApiController]
[Route("api/optimizer")]
public sealed class OptimizerController : ControllerBase
{
    private readonly WorkspaceSession _session;
    public OptimizerController(WorkspaceSession session) => _session = session;

    [HttpGet("analyze")]
    public IActionResult Analyze()
    {
        var model = _session.GetCurrentModel();
        var vpa = VertiPaqAnalyzerService.EstimateFromMetadata(model);
        return Ok(DaxPerformanceOptimizerService.AnalyzeModel(model, vpa));
    }

    [HttpPost("apply")]
    public IActionResult ApplySuggestion([FromBody] ApplyOptimizationRequest req)
    {
        _session.Mutate($"DAX Optimizer: {req.RuleCode}", m =>
        {
            var obj = m.FindById(req.ObjectId) ?? throw new KeyNotFoundException($"Object '{req.ObjectId}' not found.");
            if (obj is TabularMeasure ms) ms.Expression = req.SuggestedExpression;
            else if (obj is TabularCalculationItem ci) ci.Expression = req.SuggestedExpression;
            else if (obj is TabularColumn col) col.Expression = req.SuggestedExpression;
        });
        return Ok(new { applied = true, report = DaxPerformanceOptimizerService.AnalyzeModel(_session.GetCurrentModel()) });
    }
}

/* 3. Pivot Grid & OpenXML Streaming Export (.xlsx / .csv) */
[ApiController]
[Route("api/pivot")]
public sealed class PivotGridController : ControllerBase
{
    private readonly WorkspaceSession _session;
    private readonly PivotGridService _pivot;

    public PivotGridController(WorkspaceSession session, PivotGridService pivot)
    {
        _session = session;
        _pivot = pivot;
    }

    [HttpPost("query")]
    public async Task<IActionResult> RunPivot([FromBody] PivotQueryRequest req, CancellationToken ct) =>
        Ok(await _pivot.ExecuteAsync(_session.GetCurrentModel(), req, _session.GetConnectionInfo(), ct));

    [HttpPost("export/xlsx")]
    public async Task<IActionResult> ExportXlsx([FromBody] PivotQueryRequest req, CancellationToken ct)
    {
        var res = await _pivot.ExecuteAsync(_session.GetCurrentModel(), req, _session.GetConnectionInfo(), ct);
        var allRows = res.DataRows.Concat([res.GrandTotalRow]).ToList();
        var bytes = TabularDataExporter.ExportXlsx(_session.GetCurrentModel().Name, res.Headers, allRows);
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"{_session.GetCurrentModel().DatabaseName}_Pivot.xlsx");
    }

    [HttpPost("export/csv")]
    public async Task<IActionResult> ExportCsv([FromBody] PivotQueryRequest req, CancellationToken ct)
    {
        var res = await _pivot.ExecuteAsync(_session.GetCurrentModel(), req, _session.GetConnectionInfo(), ct);
        var allRows = res.DataRows.Concat([res.GrandTotalRow]).ToList();
        var bytes = TabularDataExporter.ExportCsv(res.Headers, allRows);
        return File(bytes, "text/csv", $"{_session.GetCurrentModel().DatabaseName}_Pivot.csv");
    }
}

/* 4. VPAX Export & Obfuscator */
[ApiController]
[Route("api/vpax")]
public sealed class VpaxExportController : ControllerBase
{
    private readonly WorkspaceSession _session;
    public VpaxExportController(WorkspaceSession session) => _session = session;

    [HttpGet("export")]
    public IActionResult ExportVpax([FromQuery] bool obfuscate = false)
    {
        var exp = VpaxObfuscatorService.ExportModelVpax(_session.GetCurrentModel(), obfuscate);
        return File(exp.ArchiveBytes, "application/octet-stream", exp.FileName);
    }

    [HttpGet("obfuscation-preview")]
    public IActionResult PreviewObfuscation()
    {
        var exp = VpaxObfuscatorService.ExportModelVpax(_session.GetCurrentModel(), obfuscate: true);
        return Ok(new { exp.FileName, archiveSizeBytes = exp.ArchiveBytes.Length, dictionaryJson = exp.ObfuscationDictionaryJson });
    }
}

/* 5. Advanced Refresh Override Profiles, Schema Compare & Deployment Diff */
[ApiController]
[Route("api/advanced")]
public sealed class AdvancedOperationsController : ControllerBase
{
    private readonly WorkspaceSession _session;
    private readonly AdvancedRefreshAndSchemaService _refreshSchema;
    private readonly AnalysisServicesQueryService _asQuery;

    public AdvancedOperationsController(WorkspaceSession session, AdvancedRefreshAndSchemaService refreshSchema, AnalysisServicesQueryService asQuery)
    {
        _session = session;
        _refreshSchema = refreshSchema;
        _asQuery = asQuery;
    }

    [HttpGet("refresh-profiles")]
    public IActionResult ListProfiles() => Ok(new { profiles = _refreshSchema.Profiles, jobs = _asQuery.Jobs });

    [HttpPost("refresh-profiles")]
    public IActionResult SaveProfile([FromBody] SavedRefreshOverrideProfile profile) => Ok(_refreshSchema.SaveProfile(profile));

    [HttpDelete("refresh-profiles/{id}")]
    public IActionResult DeleteProfile(string id) => Ok(new { deleted = _refreshSchema.DeleteProfile(id) });

    [HttpPost("refresh-profiles/{id}/run")]
    public async Task<IActionResult> RunProfile(string id, CancellationToken ct)
    {
        var profile = _refreshSchema.Profiles.FirstOrDefault(p => p.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (profile is null) return NotFound(new { error = "Refresh profile not found." });

        var conn = _session.GetConnectionInfo();
        if (conn is null || string.IsNullOrWhiteSpace(conn.Server))
        {
            return Ok(new
            {
                simulated = true,
                profileName = profile.Name,
                refreshType = profile.DefaultRefreshType.ToString(),
                overridesApplied = profile.TableOverrides.Count,
                message = $"Profile '{profile.Name}' validated in offline mode. Connect to Power BI Desktop / SSAS / Fabric to execute live refresh."
            });
        }

        var job = await _asQuery.TriggerRefreshAsync(conn, _session.GetCurrentModel().DatabaseName,
            profile.TableOverrides.FirstOrDefault()?.TableName, profile.DefaultRefreshType, ct);
        if (job.Status.Equals("Succeeded", StringComparison.OrdinalIgnoreCase))
        {
            _session.UpdateServerBaseline(job.NewServerLastSchemaUpdateUtc, job.NewServerCompatibilityLevel);
        }
        return Ok(job);
    }

    [HttpPost("schema/compare")]
    public IActionResult CompareSchema([FromBody] SchemaCompareRequest req)
    {
        var table = _session.GetCurrentModel().GetTable(req.TableName);
        if (table is null) return NotFound(new { error = $"Table '{req.TableName}' not found." });

        // Compare against supplied source schema (or simulated upstream schema drift if columns omitted for quick check)
        var sourceCols = req.SourceColumns is { Count: > 0 }
            ? req.SourceColumns
            : table.Columns.Where(c => c.ColumnType == ColumnType.Data)
                .Select(c => new SourceColumnSchema(c.SourceColumn ?? c.Name, c.DataType.ToString(), c.DataType, c.IsNullable))
                .Append(new SourceColumnSchema("LastModifiedUtc", "datetime2", DataType.DateTime, true))
                .ToList();

        var sourceObj = new SourceObjectSchema("dbo", table.Name, "Table", sourceCols);
        return Ok(AdvancedRefreshAndSchemaService.CompareTableSchema(table, sourceObj));
    }

    [HttpPost("schema/sync")]
    public IActionResult SyncSchema([FromBody] SchemaSyncRequest req)
    {
        int applied = _session.Mutate($"Schema Sync '{req.TableName}'", m =>
        {
            var t = m.GetTable(req.TableName) ?? throw new KeyNotFoundException($"Table '{req.TableName}' not found.");
            return AdvancedRefreshAndSchemaService.ApplySchemaSync(t, req.Drifts);
        });
        return Ok(new { appliedCount = applied, model = _session.GetCurrentModel() });
    }

    [HttpPost("deploy/diff")]
    public IActionResult CompareAgainstTargetPath([FromBody] PathRequest req)
    {
        var baseline = TmdlSerializer.LoadFromPath(req.Path);
        var diff = ModelDiffEngine.Compare(baseline, _session.GetCurrentModel());
        return Ok(diff);
    }
}

/* 6. Multi-Calendar Manager & RLS/OLS Security Role Management */
[ApiController]
[Route("api/modeling")]
public sealed class ModelingEditorsController : ControllerBase
{
    private readonly WorkspaceSession _session;
    public ModelingEditorsController(WorkspaceSession session) => _session = session;

    [HttpPost("calendars/{tableName}")]
    public IActionResult UpsertCalendar(string tableName, [FromBody] TabularCalendar calendar)
    {
        _session.Mutate($"Update Calendar '{calendar.Name}' on '{tableName}'", m =>
        {
            var t = m.GetTable(tableName) ?? throw new KeyNotFoundException($"Table '{tableName}' not found.");
            calendar.TableName = t.Name;
            var idx = t.Calendars.FindIndex(c => c.Id == calendar.Id || c.Name.Equals(calendar.Name, StringComparison.OrdinalIgnoreCase));
            if (idx >= 0) t.Calendars[idx] = calendar;
            else t.Calendars.Add(calendar);
            if (string.IsNullOrWhiteSpace(t.DataCategory)) t.DataCategory = "Time";
        });
        return Ok(new { model = _session.GetCurrentModel() });
    }

    [HttpDelete("calendars/{tableName}/{calendarId}")]
    public IActionResult DeleteCalendar(string tableName, string calendarId)
    {
        _session.Mutate($"Delete Calendar on '{tableName}'", m =>
        {
            var t = m.GetTable(tableName) ?? throw new KeyNotFoundException($"Table '{tableName}' not found.");
            t.Calendars.RemoveAll(c => c.Id == calendarId);
        });
        return Ok(new { model = _session.GetCurrentModel() });
    }

    [HttpPut("roles/{roleId}/permission")]
    public IActionResult UpsertRoleTablePermission(string roleId, [FromBody] UpsertTablePermissionRequest req)
    {
        _session.Mutate($"Update RLS/OLS for role {roleId} on {req.TableName}", m =>
        {
            var role = m.Roles.FirstOrDefault(r => r.Id == roleId) ?? throw new KeyNotFoundException("Role not found.");
            var perm = role.TablePermissions.FirstOrDefault(p => p.TableName.Equals(req.TableName, StringComparison.OrdinalIgnoreCase));
            var ols = Enum.TryParse<MetadataPermission>(req.MetadataPermission, true, out var mp) ? mp : MetadataPermission.Default;
            if (perm is null)
            {
                role.TablePermissions.Add(new TabularTablePermission
                {
                    Name = req.TableName,
                    TableName = req.TableName,
                    FilterExpression = req.FilterExpression,
                    MetadataPermission = ols
                });
            }
            else
            {
                perm.FilterExpression = req.FilterExpression;
                perm.MetadataPermission = ols;
            }
        });
        return Ok(new { model = _session.GetCurrentModel() });
    }

    [HttpPost("roles/{roleId}/member")]
    public IActionResult AddRoleMember(string roleId, [FromBody] TabularRoleMember member)
    {
        _session.Mutate($"Add Role Member '{member.MemberName}'", m =>
        {
            var role = m.Roles.FirstOrDefault(r => r.Id == roleId) ?? throw new KeyNotFoundException("Role not found.");
            if (!role.Members.Any(x => x.MemberName.Equals(member.MemberName, StringComparison.OrdinalIgnoreCase)))
                role.Members.Add(member);
        });
        return Ok(new { model = _session.GetCurrentModel() });
    }
}

/* 7. Local SQLite FTS5 Knowledge Base & Enterprise ADMX/ADML Policy Templates */
[ApiController]
[Route("api/kb")]
public sealed class KnowledgeBaseController : ControllerBase
{
    private readonly KnowledgeBaseService _kb;
    public KnowledgeBaseController(KnowledgeBaseService kb) => _kb = kb;

    [HttpGet("search")]
    public IActionResult Search([FromQuery] string? q, [FromQuery] int limit = 12) =>
        Ok(new { databasePath = _kb.DatabasePath, hits = _kb.Search(q ?? "", limit) });

    [HttpGet("article/{id}")]
    public IActionResult GetArticle(string id)
    {
        var art = _kb.GetArticle(id);
        return art is null ? NotFound() : Ok(art);
    }
}

[ApiController]
[Route("api/governance")]
public sealed class GovernanceController : ControllerBase
{
    private readonly JsonlAiAuditLog _audit;
    private readonly GovernancePolicy _policy;

    public GovernanceController(JsonlAiAuditLog audit, GovernancePolicy policy)
    {
        _audit = audit;
        _policy = policy;
    }

    [HttpGet("admx")]
    public IActionResult DownloadAdmx() => Content(EnterprisePolicyService.GenerateAdmxTemplate(), "application/xml");

    [HttpGet("adml")]
    public IActionResult DownloadAdml() => Content(EnterprisePolicyService.GenerateAdmlTemplate(), "application/xml");

    [HttpGet("audit/script/{fileName}")]
    public IActionResult GetSavedScript(string fileName)
    {
        var safe = Path.GetFileName(fileName);
        var path = Path.Combine(_audit.LogDirectory, "scripts", safe);
        if (!System.IO.File.Exists(path)) return NotFound();
        return Content(System.IO.File.ReadAllText(path), "text/plain");
    }

    [HttpGet("effective")]
    public IActionResult EffectivePolicies() => Ok(new
    {
        policy = _policy,
        registryKey = EnterprisePolicyService.PolicySubKey,
        auditDirectory = _audit.LogDirectory
    });
}

public sealed record DebugStartRequest(string? Expression, string? MeasureName, DebugEvaluationContext? InitialContext = null);
public sealed record DebugJumpRequest(string NodeId);
public sealed record DebugToggleFilterRequest(string FilterId, bool Enabled);
public sealed record DebugAddFilterRequest(string TableName, string ColumnName, string FilterExpression);
public sealed record DebugWatchRequest(string Expression);
public sealed record ApplyOptimizationRequest(string ObjectId, string RuleCode, string SuggestedExpression);
public sealed record SchemaCompareRequest(string TableName, List<SourceColumnSchema>? SourceColumns = null);
public sealed record SchemaSyncRequest(string TableName, List<SchemaDriftItem> Drifts);
public sealed record UpsertTablePermissionRequest(string TableName, string? FilterExpression, string? MetadataPermission);
