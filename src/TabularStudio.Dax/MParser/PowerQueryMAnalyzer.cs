using System.Text.RegularExpressions;
using TabularStudio.Dax.Analyzer;

namespace TabularStudio.Dax.MParser;

public sealed record MAnalysisResult(
    IReadOnlyList<DaxDiagnostic> Diagnostics,
    IReadOnlyList<string> DetectedSources,
    IReadOnlyList<string> StepNames);

/// <summary>
/// Power Query M syntax checker and source/step extractor for M partitions and shared expressions.
/// </summary>
public static partial class PowerQueryMAnalyzer
{
    public static MAnalysisResult Analyze(string mExpression)
    {
        var diags = new List<DaxDiagnostic>();
        var sources = new List<string>();
        var steps = new List<string>();

        if (string.IsNullOrWhiteSpace(mExpression))
            return new MAnalysisResult(diags, sources, steps);

        // Balance checks outside strings
        bool inStr = false;
        int paren = 0, brace = 0, bracket = 0;
        int line = 1, col = 1;
        for (int i = 0; i < mExpression.Length; i++)
        {
            char c = mExpression[i];
            if (c == '\n') { line++; col = 1; continue; }
            col++;
            if (c == '"')
            {
                if (inStr && i + 1 < mExpression.Length && mExpression[i + 1] == '"') { i++; continue; }
                inStr = !inStr;
                continue;
            }
            if (inStr) continue;
            if (c == '(') paren++; else if (c == ')') paren--;
            else if (c == '{') brace++; else if (c == '}') brace--;
            else if (c == '[') bracket++; else if (c == ']') bracket--;
        }

        if (inStr) diags.Add(new DaxDiagnostic("M001", DiagnosticSeverity.Error, "Unterminated string literal in Power Query M expression.", line, col, 0, 1));
        if (paren != 0) diags.Add(new DaxDiagnostic("M002", DiagnosticSeverity.Error, "Unbalanced parentheses '()' in Power Query M expression.", line, col, 0, 1));
        if (brace != 0) diags.Add(new DaxDiagnostic("M003", DiagnosticSeverity.Error, "Unbalanced curly braces '{}' in Power Query M expression.", line, col, 0, 1));
        if (bracket != 0) diags.Add(new DaxDiagnostic("M004", DiagnosticSeverity.Error, "Unbalanced square brackets '[]' in Power Query M expression.", line, col, 0, 1));

        bool hasLet = Regex.IsMatch(mExpression, @"\blet\b");
        bool hasIn = Regex.IsMatch(mExpression, @"\bin\b");
        if (hasLet && !hasIn)
            diags.Add(new DaxDiagnostic("M005", DiagnosticSeverity.Error, "'let' block is missing a matching 'in' clause.", 1, 1, 0, 3));

        foreach (Match m in StepNameRegex().Matches(mExpression))
            steps.Add(m.Groups["name"].Value.Trim());

        foreach (Match m in ConnectorCallRegex().Matches(mExpression))
            sources.Add(m.Value);

        return new MAnalysisResult(diags, sources.Distinct().ToList(), steps);
    }

    [GeneratedRegex(@"^\s*(?<name>#""[^""]+""|[A-Za-z_]\w*)\s*=", RegexOptions.Multiline)]
    private static partial Regex StepNameRegex();

    [GeneratedRegex(@"\b(?:Sql\.Database|Snowflake\.Databases|Databricks\.Catalogs|Oracle\.Database|Odbc\.DataSource|OleDb\.DataSource|Lakehouse\.Contents|PowerPlatform\.Dataflows|Web\.Contents|Csv\.Document|Excel\.Workbook)\b")]
    private static partial Regex ConnectorCallRegex();
}
