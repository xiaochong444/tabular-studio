using System.Text.RegularExpressions;
using TabularStudio.Bpa.VertiPaq;
using TabularStudio.Core.Model;
using TabularStudio.Dax.Analyzer;
using TabularStudio.Dax.Refactoring;

namespace TabularStudio.Bpa.Optimizer;

public sealed record DaxOptimizationIssue(
    string IssueId,
    string RuleCode,
    string Title,
    string Priority,          // "High", "Medium", "Low"
    string ImpactCategory,    // "Storage Engine", "Formula Engine", "Memory", "Readability"
    string ObjectId,
    string ObjectType,        // "Measure", "CalculationItem", "RLS", "CalculatedColumn"
    string ObjectPath,
    string Explanation,
    string Recommendation,
    string OriginalExpression,
    string? SuggestedExpression);

public sealed record DaxOptimizationReport(
    string ModelName,
    int HealthScore,          // 0-100
    int TotalMeasuresAnalyzed,
    int TotalCalcItemsAnalyzed,
    int TotalRlsAnalyzed,
    int HighPriorityCount,
    int MediumPriorityCount,
    int LowPriorityCount,
    DateTimeOffset AnalyzedAt,
    IReadOnlyList<DaxOptimizationIssue> Issues);

/// <summary>
/// Built-in local DAX Performance Optimizer (open-source equivalent to SQLBI DAX Optimizer):
/// scans Measures, Calculation Items, Calculated Columns, and RLS filters for Storage Engine /
/// Formula Engine bottlenecks, redundant measure evaluations, full-table FILTER scans,
/// IFERROR disabling SE batching, and zero-replacement dense-matrix explosions.
/// </summary>
public static partial class DaxPerformanceOptimizerService
{
    public static DaxOptimizationReport AnalyzeModel(TabularModel model, VpaSummary? vpa = null)
    {
        var issues = new List<DaxOptimizationIssue>();
        int measuresCount = 0, calcItemsCount = 0, rlsCount = 0;

        foreach (var table in model.Tables)
        {
            foreach (var m in table.Measures)
            {
                measuresCount++;
                AnalyzeExpression(model, m.Id, "Measure", $"{table.Name}[{m.Name}]", m.Expression, table.Name, issues);
            }

            foreach (var col in table.Columns.Where(c => c.ColumnType == ColumnType.Calculated && !string.IsNullOrWhiteSpace(c.Expression)))
            {
                AnalyzeExpression(model, col.Id, "CalculatedColumn", $"'{table.Name}'[{col.Name}]", col.Expression!, table.Name, issues);
            }

            if (table.CalculationGroup is { } cg)
            {
                foreach (var ci in cg.CalculationItems)
                {
                    calcItemsCount++;
                    AnalyzeExpression(model, ci.Id, "CalculationItem", $"{table.Name}.{ci.Name}", ci.Expression, table.Name, issues);
                }
            }
        }

        foreach (var role in model.Roles)
        {
            foreach (var tp in role.TablePermissions.Where(p => !string.IsNullOrWhiteSpace(p.FilterExpression)))
            {
                rlsCount++;
                AnalyzeExpression(model, tp.Id, "RLS", $"Role.{role.Name}.{tp.TableName}", tp.FilterExpression!, tp.TableName, issues);

                // OPT011: RLS applied directly on fact table instead of dimension table
                var tbl = model.GetTable(tp.TableName);
                if (tbl is not null && (tbl.TableGroup?.Contains("Fact", StringComparison.OrdinalIgnoreCase) == true || tbl.Measures.Count >= 3))
                {
                    issues.Add(new DaxOptimizationIssue(
                        Guid.NewGuid().ToString("N")[..8], "OPT011",
                        "RLS filter applied directly to Fact table",
                        "High", "Storage Engine", tp.Id, "RLS", $"Role.{role.Name}.{tp.TableName}",
                        "Applying Row-Level Security filters directly on large Fact tables forces the engine to evaluate security predicates over millions of rows on every query.",
                        "Move the RLS filter expression onto a related Dimension table (e.g. Store or Customer) so filter propagation secures the Fact table efficiently.",
                        tp.FilterExpression!, null));
                }
            }
        }

        int high = issues.Count(i => i.Priority == "High");
        int med = issues.Count(i => i.Priority == "Medium");
        int low = issues.Count(i => i.Priority == "Low");
        int score = Math.Clamp(100 - high * 12 - med * 5 - low * 2, 15, 100);

        return new DaxOptimizationReport(
            model.Name, score, measuresCount, calcItemsCount, rlsCount,
            high, med, low, DateTimeOffset.UtcNow,
            issues.OrderBy(i => i.Priority == "High" ? 0 : i.Priority == "Medium" ? 1 : 2).ThenBy(i => i.RuleCode).ToList());
    }

    private static void AnalyzeExpression(
        TabularModel model, string objectId, string objectType, string path,
        string expr, string tableName, List<DaxOptimizationIssue> issues)
    {
        if (string.IsNullOrWhiteSpace(expr)) return;
        var codeActions = DaxCodeActionEngine.GetAvailableActions(expr, model);

        // OPT001: FILTER(FullTable, ...) inside CALCULATE
        var filterTable = FilterFullTableRegex().Match(expr);
        if (filterTable.Success && expr.Contains("CALCULATE", StringComparison.OrdinalIgnoreCase))
        {
            var tbl = filterTable.Groups["tbl"].Value.Trim();
            issues.Add(new DaxOptimizationIssue(
                Guid.NewGuid().ToString("N")[..8], "OPT001",
                "Avoid FILTER() over an entire table inside CALCULATE()",
                "High", "Storage Engine", objectId, objectType, path,
                $"FILTER({tbl}, ...) materializes the entire expanded table in the Formula Engine before filtering, dramatically increasing memory and CPU cost.",
                "Use direct column predicate syntax inside CALCULATE() or wrap a single column with VALUES()/ALL() instead of scanning the entire table.",
                expr, null));
        }

        // OPT002: IFERROR / ISERROR disables SE batching
        if (Regex.IsMatch(expr, @"\b(IFERROR|ISERROR)\s*\(", RegexOptions.IgnoreCase))
        {
            var fix = codeActions.FirstOrDefault(a => a.Id == "ReplaceIfError")?.RefactoredExpression;
            issues.Add(new DaxOptimizationIssue(
                Guid.NewGuid().ToString("N")[..8], "OPT002",
                "IFERROR() / ISERROR() prevents Storage Engine optimization",
                "High", "Formula Engine", objectId, objectType, path,
                "Error-trapping functions force row-by-row Formula Engine evaluation and break Storage Engine fusion.",
                "Replace IFERROR(a / b, alt) with DIVIDE(a, b, alt) or explicit BLANK/zero checks.",
                expr, fix));
        }

        // OPT004: Nested Iterators (SUMX/AVERAGEX wrapping FILTER/SUMX)
        if (NestedIteratorRegex().IsMatch(expr))
        {
            issues.Add(new DaxOptimizationIssue(
                Guid.NewGuid().ToString("N")[..8], "OPT004",
                "Nested iterator / FILTER inside X-aggregator",
                "High", "Formula Engine", objectId, objectType, path,
                "Nesting an iterator inside another iterator or FILTER creates O(N*M) Formula Engine callbacks.",
                "Push predicates into CALCULATE() or pre-aggregate with SUMMARIZE()/VAR before iterating.",
                expr, null));
        }

        // OPT005: Repeated identical CALCULATE or Measure subexpression (cache in VAR!)
        var repeatedCalc = RepeatedCalculateRegex().Matches(expr);
        if (repeatedCalc.Count >= 2)
        {
            var first = repeatedCalc[0].Value;
            if (repeatedCalc.Count(m => m.Value.Equals(first, StringComparison.OrdinalIgnoreCase)) >= 2)
            {
                issues.Add(new DaxOptimizationIssue(
                    Guid.NewGuid().ToString("N")[..8], "OPT005",
                    "Duplicate CALCULATE() expression evaluated multiple times",
                    "High", "Formula Engine", objectId, objectType, path,
                    "Repeating identical CALCULATE() sub-expressions without storing the result in a VAR forces duplicate Storage Engine scans.",
                    "Store the shared CALCULATE() expression in a VAR declaration and reuse the variable in RETURN.",
                    expr, null));
            }
        }

        // OPT007: IF(ISBLANK(...), 0, ...) dense matrix explosion
        if (BlankToZeroRegex().IsMatch(expr))
        {
            var simplify = codeActions.FirstOrDefault(a => a.Id == "SimplifyIfDivide")?.RefactoredExpression;
            issues.Add(new DaxOptimizationIssue(
                Guid.NewGuid().ToString("N")[..8], "OPT007",
                "Replacing BLANK() with 0 causes dense visual evaluation",
                "Medium", "Memory", objectId, objectType, path,
                "Returning 0 instead of BLANK() forces Power BI visuals to materialize every empty combination in cross-joins, ballooning query RAM.",
                "Return BLANK() (e.g., use 2-argument DIVIDE(num, den)) unless business logic strictly requires explicit zeros.",
                expr, simplify));
        }

        // OPT009: Division operator '/' instead of DIVIDE()
        var divFix = codeActions.FirstOrDefault(a => a.Id is "SimplifyIfDivide" or "DivisionToDivide");
        if (divFix is not null && !BlankToZeroRegex().IsMatch(expr))
        {
            issues.Add(new DaxOptimizationIssue(
                Guid.NewGuid().ToString("N")[..8], "OPT009",
                "Use DIVIDE() for safe division and cleaner query plans",
                "Medium", "Formula Engine", objectId, objectType, path,
                "Manual '/' division risks Infinity/NaN errors or requires redundant branching.",
                divFix.Title, expr, divFix.RefactoredExpression));
        }

        // OPT010: CONTAINS() instead of IN / TREATAS
        if (Regex.IsMatch(expr, @"\bCONTAINS\s*\(", RegexOptions.IgnoreCase))
        {
            issues.Add(new DaxOptimizationIssue(
                Guid.NewGuid().ToString("N")[..8], "OPT010",
                "Avoid legacy CONTAINS() function",
                "Medium", "Storage Engine", objectId, objectType, path,
                "CONTAINS() scans rows inefficiently compared to modern set operations.",
                "Use the IN operator or TREATAS() for virtual relationship filtering.",
                expr, null));
        }

        // OPT012: Unused VAR declarations
        var analysis = DaxSemanticAnalyzer.Analyze(expr, model, tableName);
        if (analysis.UnusedVariables.Count > 0)
        {
            var fix = codeActions.FirstOrDefault(a => a.Id.StartsWith("RemoveUnusedVariable") || a.Id == "RemoveAllUnusedVariables")?.RefactoredExpression;
            issues.Add(new DaxOptimizationIssue(
                Guid.NewGuid().ToString("N")[..8], "OPT012",
                $"Unused VAR variable(s): {string.Join(", ", analysis.UnusedVariables)}",
                "Low", "Readability", objectId, objectType, path,
                "Unused variables clutter the expression and obscure intent.",
                "Remove unreferenced VAR declarations.",
                expr, fix));
        }

        // OPT013: TOTALYTD/QTD/MTD syntactic sugar
        var xtdFix = codeActions.FirstOrDefault(a => a.Id == "RewriteTotalXtd");
        if (xtdFix is not null)
        {
            issues.Add(new DaxOptimizationIssue(
                Guid.NewGuid().ToString("N")[..8], "OPT013",
                "Prefer explicit CALCULATE(..., DATESYTD/QTD/MTD) over TOTAL*TD",
                "Low", "Readability", objectId, objectType, path,
                "TOTALYTD/QTD/MTD hides an implicit CALCULATE context transition and limits multi-filter composition.",
                xtdFix.Title, expr, xtdFix.RefactoredExpression));
        }
    }

    [GeneratedRegex(@"FILTER\s*\(\s*(?<tbl>'[^']+'|[A-Za-z_]\w*)\s*,", RegexOptions.IgnoreCase)]
    private static partial Regex FilterFullTableRegex();

    [GeneratedRegex(@"\b(?:SUMX|AVERAGEX|MINX|MAXX|COUNTX)\s*\([^)]*\b(?:FILTER|SUMX|AVERAGEX|MAXX|MINX)\s*\(", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex NestedIteratorRegex();

    [GeneratedRegex(@"CALCULATE\s*\([^()]*(?:\([^()]*\)[^()]*)*\)", RegexOptions.IgnoreCase)]
    private static partial Regex RepeatedCalculateRegex();

    [GeneratedRegex(@"IF\s*\(\s*ISBLANK\s*\([^)]+\)\s*,\s*0\s*,", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex BlankToZeroRegex();
}
