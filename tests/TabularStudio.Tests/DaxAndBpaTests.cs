using TabularStudio.Bpa.DaxLib;
using TabularStudio.Bpa.Rules;
using TabularStudio.Core.Samples;
using TabularStudio.Dax.Analyzer;
using TabularStudio.Dax.Formatter;
using TabularStudio.Dax.MParser;
using TabularStudio.Dax.Refactoring;
using Xunit;

namespace TabularStudio.Tests;

public sealed class DaxAndBpaTests
{
    [Fact]
    public void DaxAnalyzer_DetectsUnknownReferencesUnusedVarsAndBuildsDependencies()
    {
        var model = SampleModelFactory.CreateContosoRetailModel();

        var bad = DaxSemanticAnalyzer.Analyze("VAR X = [Sales Amount] VAR Unused = 1 RETURN [NonExistentMeasure] + GhostTable[Col]", model, "Sales");
        Assert.True(bad.HasErrors);
        Assert.Contains(bad.Diagnostics, d => d.Code == "DAX101"); // unknown table
        Assert.Contains(bad.Diagnostics, d => d.Code == "DAX103"); // unknown measure
        Assert.Contains("Unused", bad.UnusedVariables);

        var deps = DaxSemanticAnalyzer.BuildDependencyGraph(model, "M:Sales.Margin %");
        Assert.Contains(deps.Nodes, n => n.Name == "[Gross Margin]");
        Assert.Contains(deps.Nodes, n => n.Name == "[Sales Amount]");
        Assert.NotEmpty(deps.Edges);
    }

    [Fact]
    public void DaxCodeActions_RefactorCommonPatternsAccurately()
    {
        var model = SampleModelFactory.CreateContosoRetailModel();

        var actions1 = DaxCodeActionEngine.GetAvailableActions("IF(ISBLANK([Sales Amount]), 0, [Gross Margin] / [Sales Amount])", model);
        var simplify = Assert.Single(actions1, a => a.Id == "SimplifyIfDivide");
        Assert.Equal("DIVIDE([Gross Margin], [Sales Amount], 0)", simplify.RefactoredExpression);

        var actions2 = DaxCodeActionEngine.GetAvailableActions("IF(ISBLANK([Sales Amount]), 0, [Sales Amount])", model);
        var coalesce = Assert.Single(actions2, a => a.Id == "RewriteUsingCoalesce");
        Assert.Equal("COALESCE([Sales Amount], 0)", coalesce.RefactoredExpression);

        var actions3 = DaxCodeActionEngine.GetAvailableActions("Product[Category] = \"Audio\" || Product[Category] = \"Video\"", model);
        var usingIn = Assert.Single(actions3, a => a.Id == "SimplifyUsingIn");
        Assert.Equal("Product[Category] IN { \"Audio\", \"Video\" }", usingIn.RefactoredExpression);

        var actions4 = DaxCodeActionEngine.GetAvailableActions("TOTALYTD([Sales Amount], 'Date'[Date])", model);
        var totalYtd = Assert.Single(actions4, a => a.Id == "RewriteTotalXtd");
        Assert.Equal("CALCULATE([Sales Amount], DATESYTD('Date'[Date]))", totalYtd.RefactoredExpression);

        var formatted = DaxFormatter.Format("var x=[Sales Amount] return calculate([Sales Amount],datesytd('Date'[Date]))");
        Assert.Contains("VAR x = [Sales Amount]", formatted);
        Assert.Contains("RETURN", formatted);
    }

    [Fact]
    public void PowerQueryMAnalyzer_DetectsStepsConnectorsAndErrors()
    {
        var ok = PowerQueryMAnalyzer.Analyze("let\n    Source = Sql.Database(\"localhost\", \"DW\"),\n    Table1 = Source{[Item=\"Sales\"]}[Data]\nin\n    Table1");
        Assert.Empty(ok.Diagnostics);
        Assert.Contains("Sql.Database", ok.DetectedSources);
        Assert.Contains("Source", ok.StepNames);

        var broken = PowerQueryMAnalyzer.Analyze("let\n    Source = Sql.Database(\"localhost\"");
        Assert.NotEmpty(broken.Diagnostics);
    }

    [Fact]
    public void BpaAnalyzer_EvaluatesBuiltInAndCustomDynamicLinqRules()
    {
        var model = SampleModelFactory.CreateContosoRetailModel();
        var engine = new BpaAnalyzerEngine();

        var result = engine.Analyze(model);
        Assert.Empty(result.Errors);
        Assert.True(result.RulesEvaluated >= 15);
        // Contoso intentionally includes '/' in Margin % and UnusedDebugVar in YoY Growth %
        Assert.Contains(result.Violations, v => v.RuleId == "DAX_USE_DIVIDE" && v.ObjectName == "Margin %");
        Assert.Contains(result.Violations, v => v.RuleId == "DAX_UNUSED_VARIABLE" && v.ObjectName == "YoY Growth %");

        // Add custom Dynamic LINQ rule
        engine.AddOrUpdateRule(new BpaRule
        {
            Id = "CUSTOM_TEST",
            Name = "Flag Sales Amount measure",
            Category = "Custom",
            Scope = ["Measure"],
            Expression = "Name == \"Sales Amount\"",
            Severity = 3
        });

        var result2 = engine.Analyze(model);
        Assert.Contains(result2.Violations, v => v.RuleId == "CUSTOM_TEST" && v.ObjectName == "Sales Amount");
    }

    [Fact]
    public void DaxPackageManager_InstallsAndUninstallsUdfPackages()
    {
        var model = SampleModelFactory.CreateContosoRetailModel();
        var dpm = new DaxPackageManagerService();

        var found = dpm.SearchPackages("svg");
        Assert.Single(found);

        int installed = dpm.InstallPackage(model, "DaxLib.SVG");
        Assert.Equal(1, installed);
        Assert.Contains(model.Functions, f => f.Name == "DaxLib.SVG.ProgressBar");

        int removed = dpm.UninstallPackage(model, "DaxLib.SVG");
        Assert.Equal(1, removed);
        Assert.DoesNotContain(model.Functions, f => f.Name == "DaxLib.SVG.ProgressBar");
    }
}
