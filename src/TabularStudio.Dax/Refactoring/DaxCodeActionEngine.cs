using System.Text.RegularExpressions;
using TabularStudio.Core.Model;
using TabularStudio.Dax.Analyzer;

namespace TabularStudio.Dax.Refactoring;

public sealed record DaxCodeAction(
    string Id,
    string Title,
    string Category,
    string Description,
    string RefactoredExpression);

/// <summary>
/// Built-in DAX Code Actions / Quick-Fix Refactoring Engine covering 15 common
/// Tabular Editor 3 DAX refactorings.
/// </summary>
public static partial class DaxCodeActionEngine
{
    public static IReadOnlyList<DaxCodeAction> GetAvailableActions(string expression, TabularModel? model = null)
    {
        var actions = new List<DaxCodeAction>();
        if (string.IsNullOrWhiteSpace(expression)) return actions;

        // 1. SimplifyIfDivide: IF(ISBLANK(den), alt, num / den) or IF(den = 0, alt, num / den) -> DIVIDE(num, den, alt)
        var ifDivideMatch = IfDivideRegex().Match(expression);
        if (ifDivideMatch.Success)
        {
            var alt = ifDivideMatch.Groups["alt"].Value.Trim();
            var num = ifDivideMatch.Groups["num"].Value.Trim();
            var den = ifDivideMatch.Groups["den"].Value.Trim();
            var replacement = alt.Equals("BLANK()", StringComparison.OrdinalIgnoreCase)
                ? $"DIVIDE({num}, {den})"
                : $"DIVIDE({num}, {den}, {alt})";
            actions.Add(new DaxCodeAction(
                "SimplifyIfDivide",
                $"Simplify IF guard to {replacement}",
                "Refactoring",
                "Replaces manual zero/blank IF check around division with native DIVIDE().",
                expression.Replace(ifDivideMatch.Value, replacement)));
        }

        // 2. DivisionToDivide: [A] / [B] -> DIVIDE([A], [B])
        var divMatch = SimpleDivisionRegex().Match(expression);
        if (divMatch.Success)
        {
            var num = divMatch.Groups["num"].Value.Trim();
            var den = divMatch.Groups["den"].Value.Trim();
            var replacement = $"DIVIDE({num}, {den})";
            actions.Add(new DaxCodeAction(
                "DivisionToDivide",
                $"Convert '/' to {replacement}",
                "Best Practice",
                "Replaces division operator with safe DIVIDE() function.",
                expression.Replace(divMatch.Value, replacement)));
        }

        // 3. DivideToDivision: DIVIDE(a, b) -> a / b
        var divideMatch = SimpleDivideFuncRegex().Match(expression);
        if (divideMatch.Success)
        {
            var num = divideMatch.Groups["num"].Value.Trim();
            var den = divideMatch.Groups["den"].Value.Trim();
            actions.Add(new DaxCodeAction(
                "DivideToDivision",
                $"Convert DIVIDE() to {num} / {den}",
                "Refactoring",
                "Replaces two-argument DIVIDE() with '/' operator.",
                expression.Replace(divideMatch.Value, $"{num} / {den}")));
        }

        // 4. RewriteUsingCoalesce: IF(ISBLANK(x), fallback, x) -> COALESCE(x, fallback)
        var coalesceMatch = IfIsBlankCoalesceRegex().Match(expression);
        if (coalesceMatch.Success &&
            coalesceMatch.Groups["expr1"].Value.Trim().Equals(coalesceMatch.Groups["expr2"].Value.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            var target = coalesceMatch.Groups["expr1"].Value.Trim();
            var fallback = coalesceMatch.Groups["fallback"].Value.Trim();
            actions.Add(new DaxCodeAction(
                "RewriteUsingCoalesce",
                $"Rewrite using COALESCE({target}, {fallback})",
                "Modernize",
                "Replaces IF(ISBLANK(x), y, x) with concise COALESCE(x, y).",
                expression.Replace(coalesceMatch.Value, $"COALESCE({target}, {fallback})")));
        }

        // 5. ReplaceIfError: IFERROR(num / den, alt) -> DIVIDE(num, den, alt)
        var ifErrMatch = IfErrorDivideRegex().Match(expression);
        if (ifErrMatch.Success)
        {
            var num = ifErrMatch.Groups["num"].Value.Trim();
            var den = ifErrMatch.Groups["den"].Value.Trim();
            var alt = ifErrMatch.Groups["alt"].Value.Trim();
            actions.Add(new DaxCodeAction(
                "ReplaceIfError",
                $"Replace IFERROR division with DIVIDE({num}, {den}, {alt})",
                "Performance",
                "Eliminates slow IFERROR error trapping by using DIVIDE().",
                expression.Replace(ifErrMatch.Value, $"DIVIDE({num}, {den}, {alt})")));
        }

        // 6. RewriteUsingIsblank: expr = BLANK() -> ISBLANK(expr)
        var eqBlankMatch = EqualsBlankRegex().Match(expression);
        if (eqBlankMatch.Success)
        {
            var target = eqBlankMatch.Groups["expr"].Value.Trim();
            actions.Add(new DaxCodeAction(
                "RewriteUsingIsblank",
                $"Rewrite as ISBLANK({target})",
                "Readability",
                "Replaces '= BLANK()' comparison with ISBLANK().",
                expression.Replace(eqBlankMatch.Value, $"ISBLANK({target})")));
        }

        // 7. RemoveUnnecessaryBlank: IF(cond, val, BLANK()) -> IF(cond, val)
        var trailingBlankMatch = IfTrailingBlankRegex().Match(expression);
        if (trailingBlankMatch.Success)
        {
            var cond = trailingBlankMatch.Groups["cond"].Value.Trim();
            var val = trailingBlankMatch.Groups["val"].Value.Trim();
            actions.Add(new DaxCodeAction(
                "RemoveUnnecessaryBlank",
                "Remove redundant BLANK() third argument in IF()",
                "Cleanup",
                "IF() returns BLANK() by default when the 3rd argument is omitted.",
                expression.Replace(trailingBlankMatch.Value, $"IF({cond}, {val})")));
        }

        // 8. SimplifyUsingIn: col = "A" || col = "B" -> col IN { "A", "B" }
        var orInMatch = OrEqualityRegex().Match(expression);
        if (orInMatch.Success &&
            orInMatch.Groups["lhs1"].Value.Trim().Equals(orInMatch.Groups["lhs2"].Value.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            var lhs = orInMatch.Groups["lhs1"].Value.Trim();
            var v1 = orInMatch.Groups["v1"].Value.Trim();
            var v2 = orInMatch.Groups["v2"].Value.Trim();
            actions.Add(new DaxCodeAction(
                "SimplifyUsingIn",
                $"Simplify OR conditions using {lhs} IN {{ {v1}, {v2} }}",
                "Modernize",
                "Consolidates repeated equality checks into IN table constructor syntax.",
                expression.Replace(orInMatch.Value, $"{lhs} IN {{ {v1}, {v2} }}")));
        }

        // 9. RemoveSuperfluousCalculate: CALCULATE(singleArg) -> singleArg
        var calcMatch = SuperfluousCalculateRegex().Match(expression);
        if (calcMatch.Success)
        {
            var inner = calcMatch.Groups["inner"].Value.Trim();
            actions.Add(new DaxCodeAction(
                "RemoveSuperfluousCalculate",
                "Remove superfluous CALCULATE() with no filter arguments",
                "Cleanup",
                "Removes redundant CALCULATE() wrapper when no filter modifiers are present.",
                expression.Replace(calcMatch.Value, inner)));
        }

        // 10. InvertIf: IF(NOT(cond), a, b) -> IF(cond, b, a)
        var invertIfMatch = InvertIfRegex().Match(expression);
        if (invertIfMatch.Success)
        {
            var cond = invertIfMatch.Groups["cond"].Value.Trim();
            var a = invertIfMatch.Groups["a"].Value.Trim();
            var b = invertIfMatch.Groups["b"].Value.Trim();
            actions.Add(new DaxCodeAction(
                "InvertIf",
                "Invert IF(NOT(...)) branches",
                "Readability",
                "Eliminates negation in IF condition by swapping true and false branches.",
                expression.Replace(invertIfMatch.Value, $"IF({cond}, {b}, {a})")));
        }

        // 11. SimplifyNegatedLogic: NOT(a = b) -> a <> b
        var negEqMatch = NegatedEqualityRegex().Match(expression);
        if (negEqMatch.Success)
        {
            var a = negEqMatch.Groups["a"].Value.Trim();
            var b = negEqMatch.Groups["b"].Value.Trim();
            actions.Add(new DaxCodeAction(
                "SimplifyNegatedLogic",
                $"Simplify NOT({a} = {b}) to {a} <> {b}",
                "Readability",
                "Simplifies negated equality expression.",
                expression.Replace(negEqMatch.Value, $"{a} <> {b}")));
        }

        // 12. RewriteTotalXtd: TOTALYTD(expr, col) -> CALCULATE(expr, DATESYTD(col))
        var totalXtdMatch = TotalXtdRegex().Match(expression);
        if (totalXtdMatch.Success)
        {
            var kind = totalXtdMatch.Groups["kind"].Value.ToUpperInvariant();
            var inner = totalXtdMatch.Groups["expr"].Value.Trim();
            var col = totalXtdMatch.Groups["col"].Value.Trim();
            actions.Add(new DaxCodeAction(
                "RewriteTotalXtd",
                $"Rewrite TOTAL{kind} using CALCULATE(..., DATES{kind}(...))",
                "Best Practice",
                "Replaces TOTALYTD/QTD/MTD syntactic sugar with explicit CALCULATE + DATES* pattern.",
                expression.Replace(totalXtdMatch.Value, $"CALCULATE({inner}, DATES{kind}({col}))")));
        }

        // 13 & 14. RemoveUnusedVariable / RemoveAllUnusedVariables
        var analysis = DaxSemanticAnalyzer.Analyze(expression, model);
        if (analysis.UnusedVariables.Count > 0)
        {
            foreach (var v in analysis.UnusedVariables)
            {
                var removed = RemoveVarLine(expression, v);
                actions.Add(new DaxCodeAction(
                    $"RemoveUnusedVariable:{v}",
                    $"Remove unused variable '{v}'",
                    "Cleanup",
                    $"Removes unreferenced VAR {v} declaration.",
                    removed));
            }
            if (analysis.UnusedVariables.Count > 1)
            {
                var allRemoved = expression;
                foreach (var v in analysis.UnusedVariables)
                    allRemoved = RemoveVarLine(allRemoved, v);
                actions.Add(new DaxCodeAction(
                    "RemoveAllUnusedVariables",
                    $"Remove all {analysis.UnusedVariables.Count} unused variables",
                    "Cleanup",
                    "Removes all unreferenced VAR declarations.",
                    allRemoved));
            }
        }

        // 15. RemoveTableQualifier on measures (if model confirms it's a measure)
        if (model is not null)
        {
            var measureNames = model.AllMeasures.Select(m => m.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var qualifiedMeasure = QualifiedRefRegex().Match(expression);
            if (qualifiedMeasure.Success && measureNames.Contains(qualifiedMeasure.Groups["name"].Value))
            {
                var mName = qualifiedMeasure.Groups["name"].Value;
                actions.Add(new DaxCodeAction(
                    "RemoveTableQualifier",
                    $"Remove table qualifier from measure [{mName}]",
                    "Best Practice",
                    "Follows DAX best practice: never prefix measure references with table names.",
                    expression.Replace(qualifiedMeasure.Value, $"[{mName}]")));
            }
        }

        return actions;
    }

    private static string RemoveVarLine(string expression, string varName)
    {
        var pattern = $@"(?im)^[ \t]*VAR[ \t]+{Regex.Escape(varName)}[ \t]*=[^\r\n]*(\r?\n)?";
        return Regex.Replace(expression, pattern, string.Empty).Trim();
    }

    [GeneratedRegex(@"IF\s*\(\s*(?:ISBLANK\s*\(\s*(?<den>\[[^\]]+\]|'[^']+'\[[^\]]+\]|[A-Za-z_]\w*)\s*\)|(?<den>\[[^\]]+\]|'[^']+'\[[^\]]+\]|[A-Za-z_]\w*)\s*=\s*0)\s*,\s*(?<alt>[^,]+?)\s*,\s*(?<num>\[[^\]]+\]|'[^']+'\[[^\]]+\]|[A-Za-z_]\w*)\s*/\s*\k<den>\s*\)", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex IfDivideRegex();

    [GeneratedRegex(@"(?<num>\[[^\]]+\]|'[^']+'\[[^\]]+\]|[A-Za-z_]\w*)\s*/\s*(?<den>\[[^\]]+\]|'[^']+'\[[^\]]+\]|[A-Za-z_]\w*)")]
    private static partial Regex SimpleDivisionRegex();

    [GeneratedRegex(@"DIVIDE\s*\(\s*(?<num>[^,()]+?)\s*,\s*(?<den>[^,()]+?)\s*\)", RegexOptions.IgnoreCase)]
    private static partial Regex SimpleDivideFuncRegex();

    [GeneratedRegex(@"IF\s*\(\s*ISBLANK\s*\(\s*(?<expr1>[^()]+?)\s*\)\s*,\s*(?<fallback>[^,()]+?)\s*,\s*(?<expr2>[^,()]+?)\s*\)", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex IfIsBlankCoalesceRegex();

    [GeneratedRegex(@"IFERROR\s*\(\s*(?<num>[^/,()]+?)\s*/\s*(?<den>[^,()]+?)\s*,\s*(?<alt>[^()]+?)\s*\)", RegexOptions.IgnoreCase)]
    private static partial Regex IfErrorDivideRegex();

    [GeneratedRegex(@"(?<expr>\[[^\]]+\]|'[^']+'\[[^\]]+\]|[A-Za-z_]\w*)\s*=\s*BLANK\s*\(\s*\)", RegexOptions.IgnoreCase)]
    private static partial Regex EqualsBlankRegex();

    [GeneratedRegex(@"IF\s*\(\s*(?<cond>[^,]+?)\s*,\s*(?<val>[^,]+?)\s*,\s*BLANK\s*\(\s*\)\s*\)", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex IfTrailingBlankRegex();

    [GeneratedRegex(@"(?<lhs1>(?:'[^']+'|[A-Za-z_]\w*)\[[^\]]+\])\s*=\s*(?<v1>""[^""]*""|\d+)\s*\|\|\s*(?<lhs2>(?:'[^']+'|[A-Za-z_]\w*)\[[^\]]+\])\s*=\s*(?<v2>""[^""]*""|\d+)")]
    private static partial Regex OrEqualityRegex();

    [GeneratedRegex(@"CALCULATE\s*\(\s*(?<inner>\[[^\]]+\])\s*\)", RegexOptions.IgnoreCase)]
    private static partial Regex SuperfluousCalculateRegex();

    [GeneratedRegex(@"IF\s*\(\s*NOT\s*\(\s*(?<cond>[^()]+?)\s*\)\s*,\s*(?<a>[^,()]+?)\s*,\s*(?<b>[^,()]+?)\s*\)", RegexOptions.IgnoreCase)]
    private static partial Regex InvertIfRegex();

    [GeneratedRegex(@"NOT\s*\(\s*(?<a>[^=()]+?)\s*=\s*(?<b>[^=()]+?)\s*\)", RegexOptions.IgnoreCase)]
    private static partial Regex NegatedEqualityRegex();

    [GeneratedRegex(@"TOTAL(?<kind>YTD|QTD|MTD)\s*\(\s*(?<expr>[^,]+?)\s*,\s*(?<col>[^,)]+?)\s*\)", RegexOptions.IgnoreCase)]
    private static partial Regex TotalXtdRegex();

    [GeneratedRegex(@"(?:'[^']+'|[A-Za-z_]\w*)\[(?<name>[^\]]+)\]")]
    private static partial Regex QualifiedRefRegex();
}
