using Microsoft.AspNetCore.Mvc;
using TabularStudio.Bpa.DaxLib;
using TabularStudio.Bpa.Rules;
using TabularStudio.Bpa.VertiPaq;
using TabularStudio.Core.Model;
using TabularStudio.Dax.Analyzer;
using TabularStudio.Dax.Formatter;
using TabularStudio.Dax.MParser;
using TabularStudio.Dax.Refactoring;
using TabularStudio.Scripting.Engine;
using TabularStudio.Scripting.Macros;
using TabularStudio.AI.Governance;
using TabularStudio.Server.Services;

namespace TabularStudio.Server.Controllers;

[ApiController]
[Route("api/dax")]
public sealed class DaxController : ControllerBase
{
    private readonly WorkspaceSession _session;
    public DaxController(WorkspaceSession session) => _session = session;

    [HttpPost("analyze")]
    public IActionResult Analyze([FromBody] DaxExpressionRequest req)
    {
        var model = _session.GetCurrentModel();
        var analysis = DaxSemanticAnalyzer.Analyze(req.Expression ?? "", model, req.ContextTable);
        var codeActions = DaxCodeActionEngine.GetAvailableActions(req.Expression ?? "", model);
        return Ok(new { analysis, codeActions });
    }

    [HttpGet("diagnostics")]
    public IActionResult GetModelDiagnostics() =>
        Ok(DaxSemanticAnalyzer.AnalyzeEntireModel(_session.GetCurrentModel()));

    [HttpPost("format")]
    public IActionResult Format([FromBody] DaxExpressionRequest req) =>
        Ok(new { formatted = DaxFormatter.Format(req.Expression ?? "") });

    [HttpPost("code-actions")]
    public IActionResult GetCodeActions([FromBody] DaxExpressionRequest req) =>
        Ok(DaxCodeActionEngine.GetAvailableActions(req.Expression ?? "", _session.GetCurrentModel()));

    [HttpGet("dependencies")]
    public IActionResult GetDependencies([FromQuery] string? focus) =>
        Ok(DaxSemanticAnalyzer.BuildDependencyGraph(_session.GetCurrentModel(), focus));

    [HttpGet("script/{tableName}")]
    public IActionResult GetMeasureScript(string tableName)
    {
        var table = _session.GetCurrentModel().GetTable(tableName);
        if (table is null) return NotFound(new { error = $"Table '{tableName}' not found." });
        return Ok(new { tableName = table.Name, script = DaxScriptEngine.GenerateMeasureScript(table) });
    }

    [HttpPost("script/apply")]
    public IActionResult ApplyMeasureScript([FromBody] DaxExpressionRequest req)
    {
        var count = _session.Mutate("Apply DAX Measure Script", m => DaxScriptEngine.ApplyMeasureScript(m, req.Expression ?? ""));
        return Ok(new { updatedCount = count, model = _session.GetCurrentModel() });
    }

    [HttpPost("m/analyze")]
    public IActionResult AnalyzeM([FromBody] DaxExpressionRequest req) =>
        Ok(PowerQueryMAnalyzer.Analyze(req.Expression ?? ""));

    [HttpGet("completions")]
    public IActionResult GetCompletions()
    {
        var model = _session.GetCurrentModel();
        var modelCl = model.CompatibilityLevel > 0 ? model.CompatibilityLevel : 1600;
        var items = new List<object>();

        foreach (var fn in DaxBuiltInFunctions.Catalog.OrderBy(x => x))
        {
            if (!DaxBuiltInFunctions.IsSupportedAt(fn, modelCl))
                continue;
            items.Add(new { label = fn, kind = "Function", insertText = fn + "($1)", detail = "DAX Function" });
        }

        foreach (var udf in model.Functions)
            items.Add(new { label = udf.Name, kind = "Function", insertText = udf.Name + "($1)", detail = udf.Description ?? "DAX UDF" });

        foreach (var t in model.Tables)
        {
            var qt = t.Name.Contains(' ') ? $"'{t.Name}'" : t.Name;
            var userCols = t.Columns.Where(c => c.ColumnType != ColumnType.RowNumber && !c.Name.StartsWith("RowNumber-", StringComparison.OrdinalIgnoreCase)).ToList();
            items.Add(new { label = t.Name, kind = "Table", insertText = qt, detail = $"Table ({userCols.Count} cols)" });
            foreach (var c in userCols)
                items.Add(new { label = $"{qt}[{c.Name}]", kind = "Column", insertText = $"{qt}[{c.Name}]", detail = $"{c.DataType} Column" });
            foreach (var m in t.Measures)
                items.Add(new { label = $"[{m.Name}]", kind = "Measure", insertText = $"[{m.Name}]", detail = $"Measure ({t.Name})" });
        }
        return Ok(items);
    }
}

[ApiController]
[Route("api/bpa")]
public sealed class BpaController : ControllerBase
{
    private readonly WorkspaceSession _session;
    private readonly BpaAnalyzerEngine _bpa;
    private readonly CSharpScriptEngine _scriptEngine;
    private readonly GovernancePolicy _policy;

    public BpaController(WorkspaceSession session, BpaAnalyzerEngine bpa, CSharpScriptEngine scriptEngine, GovernancePolicy policy)
    {
        _session = session;
        _bpa = bpa;
        _scriptEngine = scriptEngine;
        _policy = policy;
    }

    [HttpGet("analyze")]
    public IActionResult Analyze() => Ok(_bpa.Analyze(_session.GetCurrentModel()));

    [HttpGet("rules")]
    public IActionResult GetRules() => Ok(_bpa.Rules);

    [HttpPost("rules")]
    public IActionResult UpsertRule([FromBody] BpaRule rule)
    {
        _bpa.AddOrUpdateRule(rule);
        return Ok(rule);
    }

    [HttpDelete("rules/{id}")]
    public IActionResult DeleteRule(string id) => Ok(new { removed = _bpa.RemoveRule(id) });

    [HttpGet("rules/export")]
    public IActionResult ExportRules() => Content(_bpa.ExportRulesJson(), "application/json");

    [HttpPost("rules/import")]
    public IActionResult ImportRules([FromBody] RawJsonRequest req) =>
        Ok(new { imported = _bpa.ImportRulesJson(req.Json) });

    [HttpPost("fix")]
    public async Task<IActionResult> ApplyFix([FromBody] BpaFixRequest req, CancellationToken ct)
    {
        var rule = _bpa.Rules.FirstOrDefault(r => r.Id.Equals(req.RuleId, StringComparison.OrdinalIgnoreCase));
        if (rule is null || string.IsNullOrWhiteSpace(rule.FixExpression))
            return BadRequest(new { error = "Rule has no auto-fix script." });

        var model = _session.GetCurrentModel();
        var obj = model.FindById(req.ObjectId);
        var sel = new ScriptSelectionContext
        {
            Tables = obj is TabularTable t ? [t] : [],
            Columns = obj is TabularColumn c ? [c] : [],
            Measures = obj is TabularMeasure m ? [m] : []
        };

        var result = await _scriptEngine.ExecuteAsync(
            rule.FixExpression, model, sel, _session.GetUndoManager(),
            $"BPA Fix: {rule.Name}", _policy.BlockUnsafeScripts, ct);
        if (result.Success) _session.NotifyModelMutated($"BPA Fix: {rule.Name}");
        return Ok(result);
    }

    [HttpPost("fix-all")]
    public async Task<IActionResult> ApplyAllFixes(CancellationToken ct)
    {
        var model = _session.GetCurrentModel();
        var analysis = _bpa.Analyze(model);
        var fixable = analysis.Violations.Where(v => v.HasAutoFix).ToList();
        int applied = 0;
        var errors = new List<string>();
        foreach (var v in fixable)
        {
            var rule = _bpa.Rules.FirstOrDefault(r => r.Id.Equals(v.RuleId, StringComparison.OrdinalIgnoreCase));
            if (rule is null || string.IsNullOrWhiteSpace(rule.FixExpression)) continue;
            var obj = model.FindById(v.ObjectId);
            var sel = new ScriptSelectionContext
            {
                Tables = obj is TabularTable t ? [t] : [],
                Columns = obj is TabularColumn c ? [c] : [],
                Measures = obj is TabularMeasure m ? [m] : []
            };
            var res = await _scriptEngine.ExecuteAsync(rule.FixExpression, model, sel, _session.GetUndoManager(), $"BPA Auto-Fix: {rule.Name}", _policy.BlockUnsafeScripts, ct);
            if (res.Success) applied++;
            else if (!string.IsNullOrWhiteSpace(res.RuntimeError)) errors.Add($"{v.RuleId}: {res.RuntimeError}");
        }
        if (applied > 0) _session.NotifyModelMutated($"BPA Auto-Fix All ({applied})");
        return Ok(new { fixedCount = applied, remainingViolations = _bpa.Analyze(model).Violations.Count, errors });
    }
}

[ApiController]
[Route("api/vpax")]
public sealed class VertiPaqController : ControllerBase
{
    private readonly WorkspaceSession _session;
    public VertiPaqController(WorkspaceSession session) => _session = session;

    [HttpGet("stats")]
    public IActionResult GetStats() =>
        Ok(VertiPaqAnalyzerService.EstimateFromMetadata(_session.GetCurrentModel()));

    [HttpPost("load")]
    public IActionResult LoadVpax([FromBody] PathRequest req) =>
        Ok(VertiPaqAnalyzerService.LoadFromVpax(req.Path));
}

[ApiController]
[Route("api/daxlib")]
public sealed class DaxLibController : ControllerBase
{
    private readonly WorkspaceSession _session;
    private readonly DaxPackageManagerService _dpm;

    public DaxLibController(WorkspaceSession session, DaxPackageManagerService dpm)
    {
        _session = session;
        _dpm = dpm;
    }

    [HttpGet("search")]
    public IActionResult Search([FromQuery] string? q) => Ok(_dpm.SearchPackages(q));

    [HttpPost("install")]
    public IActionResult Install([FromBody] PackageActionRequest req)
    {
        var count = _session.Mutate($"Install DAX Package '{req.PackageId}'", m => _dpm.InstallPackage(m, req.PackageId));
        return Ok(new { installedFunctions = count, model = _session.GetCurrentModel() });
    }

    [HttpPost("uninstall")]
    public IActionResult Uninstall([FromBody] PackageActionRequest req)
    {
        var count = _session.Mutate($"Uninstall DAX Package '{req.PackageId}'", m => _dpm.UninstallPackage(m, req.PackageId));
        return Ok(new { removedFunctions = count, model = _session.GetCurrentModel() });
    }
}

[ApiController]
[Route("api/scripting")]
public sealed class ScriptingController : ControllerBase
{
    private readonly WorkspaceSession _session;
    private readonly CSharpScriptEngine _engine;
    private readonly MacroLibraryService _macros;
    private readonly GovernancePolicy _policy;

    public ScriptingController(WorkspaceSession session, CSharpScriptEngine engine, MacroLibraryService macros, GovernancePolicy policy)
    {
        _session = session;
        _engine = engine;
        _macros = macros;
        _policy = policy;
    }

    [HttpPost("validate")]
    public IActionResult Validate([FromBody] ScriptRunRequest req) =>
        Ok(_engine.Validate(req.Code ?? "", _policy.BlockUnsafeScripts));

    [HttpPost("execute")]
    public async Task<IActionResult> Execute([FromBody] ScriptRunRequest req, CancellationToken ct)
    {
        var model = _session.GetCurrentModel();
        var selection = BuildSelection(model, req.SelectedObjectIds);
        var result = await _engine.ExecuteAsync(
            req.Code ?? "", model, selection, _session.GetUndoManager(),
            req.TransactionName ?? "Run C# Script", _policy.BlockUnsafeScripts, ct);
        if (result.Success && result.Diff?.HasChanges == true)
            _session.NotifyModelMutated("C# Script");
        return Ok(result);
    }

    [HttpGet("macros")]
    public IActionResult ListMacros() => Ok(_macros.GetAll());

    [HttpPost("macros")]
    public IActionResult SaveMacro([FromBody] MacroDefinition macro) => Ok(_macros.SaveMacro(macro));

    [HttpDelete("macros/{id}")]
    public IActionResult DeleteMacro(string id) => Ok(new { deleted = _macros.DeleteMacro(id) });

    [HttpPost("macros/{id}/run")]
    public async Task<IActionResult> RunMacro(string id, [FromBody] MacroRunRequest? req, CancellationToken ct)
    {
        var macro = _macros.GetById(id);
        if (macro is null) return NotFound(new { error = $"Macro '{id}' not found." });
        var model = _session.GetCurrentModel();
        var sel = BuildSelection(model, req?.SelectedObjectIds);
        var res = await _engine.ExecuteAsync(macro.Code, model, sel, _session.GetUndoManager(), $"Macro: {macro.Name}", _policy.BlockUnsafeScripts, ct);
        if (res.Success && res.Diff?.HasChanges == true) _session.NotifyModelMutated($"Macro: {macro.Name}");
        return Ok(res);
    }

    private static ScriptSelectionContext BuildSelection(TabularModel model, List<string>? ids)
    {
        if (ids is null || ids.Count == 0) return new ScriptSelectionContext();
        var objs = ids.Select(model.FindById).Where(o => o is not null).ToList();
        return new ScriptSelectionContext
        {
            Tables = objs.OfType<TabularTable>().ToList(),
            Columns = objs.OfType<TabularColumn>().ToList(),
            Measures = objs.OfType<TabularMeasure>().ToList()
        };
    }
}

public sealed record DaxExpressionRequest(string? Expression, string? ContextTable = null);
public sealed record RawJsonRequest(string Json);
public sealed record BpaFixRequest(string RuleId, string ObjectId);
public sealed record PackageActionRequest(string PackageId);
public sealed record ScriptRunRequest(string? Code, List<string>? SelectedObjectIds = null, string? TransactionName = null);
public sealed record MacroRunRequest(List<string>? SelectedObjectIds = null);
