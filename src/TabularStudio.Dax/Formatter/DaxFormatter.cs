using System.Text;
using TabularStudio.Core.Model;
using TabularStudio.Dax.Lexer;

namespace TabularStudio.Dax.Formatter;

public sealed record DaxFormatOptions(
    int IndentSize = 4,
    bool UppercaseKeywords = true,
    bool BreakAfterCommaInMultiline = true);

/// <summary>
/// Deterministic offline DAX code formatter (zero external network calls).
/// </summary>
public static class DaxFormatter
{
    private static readonly HashSet<string> BlockFunctions = new(StringComparer.OrdinalIgnoreCase)
    {
        "CALCULATE", "CALCULATETABLE", "SWITCH", "IF", "SUMX", "AVERAGEX", "MINX", "MAXX",
        "COUNTX", "FILTER", "ADDCOLUMNS", "SELECTCOLUMNS", "SUMMARIZE", "SUMMARIZECOLUMNS", "VAR"
    };

    public static string Format(string dax, DaxFormatOptions? options = null)
    {
        options ??= new DaxFormatOptions();
        if (string.IsNullOrWhiteSpace(dax)) return string.Empty;

        var tokens = DaxLexer.Tokenize(dax, includeTrivia: true);
        var meaningful = tokens.Where(t => t.Kind != DaxTokenKind.Whitespace).ToList();
        if (meaningful.Count == 0) return string.Empty;

        var sb = new StringBuilder();
        int indent = 0;
        var multilineParenStack = new Stack<bool>();
        bool atLineStart = true;

        void AppendIndent()
        {
            if (atLineStart && indent > 0)
                sb.Append(' ', indent * options.IndentSize);
            atLineStart = false;
        }

        void NewLine()
        {
            while (sb.Length > 0 && sb[^1] == ' ') sb.Length--;
            sb.AppendLine();
            atLineStart = true;
        }

        for (int i = 0; i < meaningful.Count; i++)
        {
            var tok = meaningful[i];
            var prev = i > 0 ? meaningful[i - 1] : null;
            var next = i + 1 < meaningful.Count ? meaningful[i + 1] : null;

            if (tok.Kind == DaxTokenKind.LineComment || tok.Kind == DaxTokenKind.BlockComment)
            {
                if (!atLineStart) sb.Append(' ');
                AppendIndent();
                sb.Append(tok.Text);
                NewLine();
                continue;
            }

            if (tok.Kind == DaxTokenKind.Keyword)
            {
                var kw = options.UppercaseKeywords ? tok.Text.ToUpperInvariant() : tok.Text;
                if (kw is "VAR" or "RETURN" or "DEFINE" or "EVALUATE" or "ORDER")
                {
                    if (!atLineStart) NewLine();
                    AppendIndent();
                    sb.Append(kw);
                    if (kw == "RETURN")
                    {
                        NewLine();
                        indent++;
                    }
                    else
                    {
                        sb.Append(' ');
                    }
                    continue;
                }
                AppendIndent();
                if (NeedSpaceBefore(prev, tok)) sb.Append(' ');
                sb.Append(kw);
                continue;
            }

            if (tok.Kind == DaxTokenKind.Punctuation)
            {
                if (tok.Text == "(")
                {
                    sb.Append('(');
                    bool shouldExpand = prev is { Kind: DaxTokenKind.Identifier } &&
                                        BlockFunctions.Contains(prev.Text) &&
                                        HasComplexBody(meaningful, i);
                    multilineParenStack.Push(shouldExpand);
                    if (shouldExpand)
                    {
                        indent++;
                        NewLine();
                    }
                    continue;
                }

                if (tok.Text == ")")
                {
                    bool wasExpanded = multilineParenStack.Count > 0 && multilineParenStack.Pop();
                    if (wasExpanded)
                    {
                        indent = Math.Max(0, indent - 1);
                        if (!atLineStart) NewLine();
                        AppendIndent();
                    }
                    sb.Append(')');
                    continue;
                }

                if (tok.Text == ",")
                {
                    sb.Append(',');
                    if (options.BreakAfterCommaInMultiline && multilineParenStack.Count > 0 && multilineParenStack.Peek())
                        NewLine();
                    else
                        sb.Append(' ');
                    continue;
                }

                AppendIndent();
                sb.Append(tok.Text);
                continue;
            }

            if (tok.Kind == DaxTokenKind.Operator)
            {
                AppendIndent();
                bool isUnary = tok.Text is "+" or "-" && (prev is null || prev.Kind == DaxTokenKind.Operator || (prev.Kind == DaxTokenKind.Punctuation && prev.Text is "(" or "," or "{"));
                if (!isUnary && sb.Length > 0 && sb[^1] != ' ' && !atLineStart)
                    sb.Append(' ');
                sb.Append(tok.Text);
                if (!isUnary) sb.Append(' ');
                continue;
            }

            AppendIndent();
            if (NeedSpaceBefore(prev, tok)) sb.Append(' ');
            sb.Append(tok.Text);
        }

        return sb.ToString().Trim();
    }

    private static bool NeedSpaceBefore(DaxToken? prev, DaxToken curr)
    {
        if (prev is null) return false;
        if (prev.Kind == DaxTokenKind.Punctuation && prev.Text is "(" or "{" or "," or ".") return false;
        if (prev.Kind == DaxTokenKind.Operator) return false;
        if (prev.Kind is DaxTokenKind.QuotedTable or DaxTokenKind.Identifier && curr.Kind == DaxTokenKind.BracketedIdent) return false;
        if (prev.Kind == DaxTokenKind.Keyword && prev.Text.ToUpperInvariant() is "VAR" or "RETURN" or "DEFINE" or "EVALUATE" or "ORDER") return false;
        return true;
    }

    private static bool HasComplexBody(List<DaxToken> tokens, int openIdx)
    {
        int depth = 0;
        int commas = 0;
        int tokenCount = 0;
        for (int i = openIdx; i < tokens.Count; i++)
        {
            var t = tokens[i];
            if (t.Kind == DaxTokenKind.Punctuation)
            {
                if (t.Text == "(") depth++;
                else if (t.Text == ")")
                {
                    depth--;
                    if (depth == 0) return commas >= 1 && tokenCount > 8;
                }
                else if (t.Text == "," && depth == 1) commas++;
            }
            tokenCount++;
        }
        return false;
    }
}

/// <summary>
/// Parses and applies TE3-style DAX Scripts allowing batch editing of multiple measures
/// and calculation items in a single document.
/// </summary>
public static class DaxScriptEngine
{
    public static string GenerateMeasureScript(TabularTable table)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"DEFINE");
        foreach (var m in table.Measures)
        {
            sb.AppendLine($"    MEASURE '{table.Name}'[{m.Name}] =");
            foreach (var line in m.Expression.Replace("\r\n", "\n").Split('\n'))
                sb.AppendLine($"        {line}");
            if (!string.IsNullOrEmpty(m.FormatString))
                sb.AppendLine($"        FORMAT_STRING = \"{m.FormatString}\"");
            if (!string.IsNullOrEmpty(m.DisplayFolder))
                sb.AppendLine($"        DISPLAY_FOLDER = \"{m.DisplayFolder}\"");
            sb.AppendLine();
        }
        return sb.ToString().TrimEnd();
    }

    public static int ApplyMeasureScript(TabularModel model, string script)
    {
        int updated = 0;
        var lines = script.Replace("\r\n", "\n").Split('\n');
        TabularMeasure? current = null;
        var exprLines = new List<string>();

        void Flush()
        {
            if (current is not null)
            {
                current.Expression = string.Join(Environment.NewLine, exprLines).Trim();
                updated++;
                current = null;
                exprLines.Clear();
            }
        }

        foreach (var raw in lines)
        {
            var t = raw.Trim();
            if (t.Equals("DEFINE", StringComparison.OrdinalIgnoreCase)) continue;
            if (t.StartsWith("MEASURE ", StringComparison.OrdinalIgnoreCase))
            {
                Flush();
                var rest = t["MEASURE ".Length..];
                var eq = rest.IndexOf('=');
                if (eq < 0) continue;
                var lhs = rest[..eq].Trim();
                var rhs = rest[(eq + 1)..].Trim();

                var bStart = lhs.IndexOf('[');
                var bEnd = lhs.LastIndexOf(']');
                if (bStart < 0 || bEnd <= bStart) continue;

                var tableName = DaxLexer.UnquoteTable(lhs[..bStart].Trim());
                var measureName = lhs[(bStart + 1)..bEnd].Trim();
                var table = model.GetTable(tableName) ?? model.AddTable(tableName);
                current = table.Measures.FirstOrDefault(m => m.Name.Equals(measureName, StringComparison.OrdinalIgnoreCase))
                          ?? table.AddMeasure(measureName, string.Empty);
                if (!string.IsNullOrEmpty(rhs)) exprLines.Add(rhs);
                continue;
            }

            if (current is not null)
            {
                if (t.StartsWith("FORMAT_STRING", StringComparison.OrdinalIgnoreCase) && t.Contains('='))
                {
                    var val = t[(t.IndexOf('=') + 1)..].Trim().Trim('"');
                    current.FormatString = val;
                }
                else if (t.StartsWith("DISPLAY_FOLDER", StringComparison.OrdinalIgnoreCase) && t.Contains('='))
                {
                    var val = t[(t.IndexOf('=') + 1)..].Trim().Trim('"');
                    current.DisplayFolder = val;
                }
                else if (t.StartsWith("DESCRIPTION", StringComparison.OrdinalIgnoreCase) && t.Contains('='))
                {
                    var val = t[(t.IndexOf('=') + 1)..].Trim().Trim('"');
                    current.Description = val;
                }
                else
                {
                    exprLines.Add(raw);
                }
            }
        }

        Flush();
        return updated;
    }
}
