using System.Diagnostics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Scripting;
using Microsoft.CodeAnalysis.Scripting;
using TabularStudio.Bpa.Rules;
using TabularStudio.Bpa.VertiPaq;
using TabularStudio.Core.Diff;
using TabularStudio.Core.Model;
using TabularStudio.Core.Undo;
using TabularStudio.Dax.Analyzer;
using TabularStudio.Dax.Formatter;
using TabularStudio.Scripting.Safety;

namespace TabularStudio.Scripting.Engine;

public sealed record ScriptMessage(string Level, string Text, DateTimeOffset Timestamp);

public sealed record ScriptDiagnosticItem(int Line, int Column, string Id, string Message, string Severity);

public sealed record ScriptExecutionResult(
    bool Success,
    object? ReturnValue,
    long ElapsedMilliseconds,
    IReadOnlyList<ScriptMessage> Messages,
    IReadOnlyList<ScriptDiagnosticItem> CompileErrors,
    ModelDiffResult? Diff,
    string? RuntimeError = null);

public sealed class ScriptSelectionContext
{
    public IReadOnlyList<TabularTable> Tables { get; init; } = [];
    public IReadOnlyList<TabularColumn> Columns { get; init; } = [];
    public IReadOnlyList<TabularMeasure> Measures { get; init; } = [];
    public TabularTable? Table => Tables.FirstOrDefault();
    public TabularColumn? Column => Columns.FirstOrDefault();
    public TabularMeasure? Measure => Measures.FirstOrDefault();
}

/// <summary>
/// Global host context injected into every Roslyn C# script (mirrors Tabular Editor's ScriptHost).
/// </summary>
public sealed class ScriptHost
{
    private readonly List<ScriptMessage> _messages = [];
    private readonly BpaAnalyzerEngine _bpaEngine;

    public ScriptHost(TabularModel model, ScriptSelectionContext? selected, BpaAnalyzerEngine bpaEngine)
    {
        Model = model;
        Selected = selected ?? new ScriptSelectionContext();
        _bpaEngine = bpaEngine;
    }

    public TabularModel Model { get; }
    public ScriptSelectionContext Selected { get; }
    public IReadOnlyList<ScriptMessage> Messages => _messages;

    public BpaAnalysisResult AnalyzeBpa() => _bpaEngine.Analyze(Model);
    public VpaSummary GetVpaSummary() => VertiPaqAnalyzerService.EstimateFromMetadata(Model);

    public void Output(object? value) => _messages.Add(new ScriptMessage("Output", value?.ToString() ?? "null", DateTimeOffset.UtcNow));
    public void Info(string message) => _messages.Add(new ScriptMessage("Info", message, DateTimeOffset.UtcNow));
    public void Warning(string message) => _messages.Add(new ScriptMessage("Warning", message, DateTimeOffset.UtcNow));
    public void Error(string message) => _messages.Add(new ScriptMessage("Error", message, DateTimeOffset.UtcNow));

    public string FormatDax(string expression) => DaxFormatter.Format(expression);
    public void FormatDax(TabularMeasure measure) => measure.Expression = DaxFormatter.Format(measure.Expression);
    public void FormatDax(IEnumerable<TabularMeasure> measures)
    {
        foreach (var m in measures) m.Expression = DaxFormatter.Format(m.Expression);
    }

    public DaxAnalysisResult AnalyzeDax(string expression) => DaxSemanticAnalyzer.Analyze(expression, Model);
}

/// <summary>
/// Roslyn-backed C# scripting engine supporting compile-only validation, enterprise sandbox
/// enforcement, single-transaction Undo/Redo capture, and structured model diff reporting.
/// </summary>
public sealed class CSharpScriptEngine
{
    private readonly BpaAnalyzerEngine _bpaEngine;

    public CSharpScriptEngine(BpaAnalyzerEngine bpaEngine)
    {
        _bpaEngine = bpaEngine;
    }

    private static ScriptOptions CreateOptions() => ScriptOptions.Default
        .AddReferences(
            typeof(object).Assembly,
            typeof(Enumerable).Assembly,
            typeof(TabularModel).Assembly,
            typeof(DaxFormatter).Assembly,
            typeof(BpaAnalyzerEngine).Assembly)
        .AddImports(
            "System",
            "System.Linq",
            "System.Collections.Generic",
            "System.Text",
            "System.Text.RegularExpressions",
            "TabularStudio.Core.Model",
            "TabularStudio.Dax.Formatter",
            "TabularStudio.Dax.Analyzer",
            "TabularStudio.Bpa.Rules");

    public IReadOnlyList<ScriptDiagnosticItem> Validate(string code, bool blockUnsafeScripts = false)
    {
        var result = new List<ScriptDiagnosticItem>();
        if (blockUnsafeScripts)
        {
            var safety = ScriptSafetyAnalyzer.Analyze(code);
            if (!safety.IsSafe)
            {
                result.AddRange(safety.Violations.Select(v => new ScriptDiagnosticItem(1, 1, "POLICY001", v, "Error")));
                return result;
            }
        }

        var script = CSharpScript.Create<object>(code, CreateOptions(), typeof(ScriptHost));
        var diagnostics = script.Compile();
        foreach (var d in diagnostics.Where(d => d.Severity is Microsoft.CodeAnalysis.DiagnosticSeverity.Error or Microsoft.CodeAnalysis.DiagnosticSeverity.Warning))
        {
            var pos = d.Location.GetLineSpan().StartLinePosition;
            result.Add(new ScriptDiagnosticItem(pos.Line + 1, pos.Character + 1, d.Id, d.GetMessage(), d.Severity.ToString()));
        }
        return result;
    }

    public async Task<ScriptExecutionResult> ExecuteAsync(
        string code,
        TabularModel model,
        ScriptSelectionContext? selection = null,
        UndoManager? undoManager = null,
        string transactionName = "Run C# Script",
        bool blockUnsafeScripts = false,
        CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();

        if (blockUnsafeScripts)
        {
            var safety = ScriptSafetyAnalyzer.Analyze(code);
            if (!safety.IsSafe)
            {
                var errs = safety.Violations.Select(v => new ScriptDiagnosticItem(1, 1, "POLICY001", v, "Error")).ToList();
                return new ScriptExecutionResult(false, null, sw.ElapsedMilliseconds, [], errs, null, "Blocked by BlockUnsafeScripts policy.");
            }
        }

        var script = CSharpScript.Create<object>(code, CreateOptions(), typeof(ScriptHost));
        var compileDiags = script.Compile(ct);
        var errors = compileDiags
            .Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
            .Select(d =>
            {
                var pos = d.Location.GetLineSpan().StartLinePosition;
                return new ScriptDiagnosticItem(pos.Line + 1, pos.Character + 1, d.Id, d.GetMessage(), "Error");
            }).ToList();

        if (errors.Count > 0)
            return new ScriptExecutionResult(false, null, sw.ElapsedMilliseconds, [], errors, null, "Script compilation failed.");

        var beforeSnapshot = UndoManager.CaptureSnapshot(model);
        var beforeModel = UndoManager.RestoreSnapshot(beforeSnapshot);
        var host = new ScriptHost(model, selection, _bpaEngine);

        try
        {
            var state = await script.RunAsync(host, ct);
            model.NormalizeParentLinks();
            var diff = ModelDiffEngine.Compare(beforeModel, model);

            if (diff.HasChanges)
                undoManager?.RecordChange(transactionName, beforeSnapshot, model);

            sw.Stop();
            return new ScriptExecutionResult(true, state.ReturnValue?.ToString(), sw.ElapsedMilliseconds, host.Messages, [], diff);
        }
        catch (Exception ex)
        {
            // Restore clean state on runtime exception
            var restored = UndoManager.RestoreSnapshot(beforeSnapshot);
            CopyModelInPlace(restored, model);
            sw.Stop();
            return new ScriptExecutionResult(false, null, sw.ElapsedMilliseconds, host.Messages, [], null, ex.Message);
        }
    }

    private static void CopyModelInPlace(TabularModel src, TabularModel dst)
    {
        dst.Name = src.Name;
        dst.DatabaseName = src.DatabaseName;
        dst.Description = src.Description;
        dst.CompatibilityLevel = src.CompatibilityLevel;
        dst.Culture = src.Culture;
        dst.DiscourageImplicitMeasures = src.DiscourageImplicitMeasures;
        dst.DataSources = src.DataSources;
        dst.Tables = src.Tables;
        dst.Relationships = src.Relationships;
        dst.Expressions = src.Expressions;
        dst.Roles = src.Roles;
        dst.Perspectives = src.Perspectives;
        dst.Cultures = src.Cultures;
        dst.Functions = src.Functions;
        dst.Annotations = src.Annotations;
    }
}
