namespace TabularStudio.Dax.Lexer;

public enum DaxTokenKind
{
    Identifier,
    Keyword,
    QuotedTable,      // 'Date Table'
    BracketedIdent,   // [Sales Amount]
    StringLiteral,    // "hello"
    NumberLiteral,    // 123, 45.67
    Operator,         // +, -, *, /, =, ==, <>, <=, >=, &&, ||, &, ^, =>
    Punctuation,      // ( ) { } , . : ;
    LineComment,      // -- ... or // ...
    BlockComment,     // /* ... */
    Whitespace,
    Unknown
}

public sealed record DaxToken(
    DaxTokenKind Kind,
    string Text,
    int Start,
    int Length,
    int Line,
    int Column)
{
    public int End => Start + Length;
    public bool IsTrivia => Kind is DaxTokenKind.Whitespace or DaxTokenKind.LineComment or DaxTokenKind.BlockComment;
}

public static class DaxLexer
{
    public static readonly HashSet<string> Keywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "VAR", "RETURN", "DEFINE", "MEASURE", "EVALUATE", "ORDER", "BY", "START", "AT",
        "ASC", "DESC", "IN", "NOT", "TRUE", "FALSE", "AND", "OR", "TABLE", "COLUMN",
        "FUNCTION", "CALCULATION", "GROUP", "MPARAMETER", "CREATE", "DATATABLE",
        "VAL", "EXPR", "SCALAR", "ANYVAL", "NUMERIC", "STRING", "DATETIME", "BOOLEAN",
        "INT64", "DOUBLE", "DECIMAL", "CURRENCY", "FORMAT_STRING", "DISPLAY_FOLDER", "DESCRIPTION"
    };

    public static IReadOnlyList<DaxToken> Tokenize(string text, bool includeTrivia = false)
    {
        var tokens = new List<DaxToken>();
        if (string.IsNullOrEmpty(text)) return tokens;

        int i = 0;
        int line = 1;
        int col = 1;
        int len = text.Length;

        void Advance(int count = 1)
        {
            for (int k = 0; k < count && i < len; k++)
            {
                if (text[i] == '\n') { line++; col = 1; }
                else col++;
                i++;
            }
        }

        while (i < len)
        {
            int start = i, sLine = line, sCol = col;
            char c = text[i];

            // Whitespace
            if (char.IsWhiteSpace(c))
            {
                while (i < len && char.IsWhiteSpace(text[i])) Advance();
                if (includeTrivia)
                    tokens.Add(new DaxToken(DaxTokenKind.Whitespace, text[start..i], start, i - start, sLine, sCol));
                continue;
            }

            // Line comments: -- or //
            if ((c == '-' && i + 1 < len && text[i + 1] == '-') ||
                (c == '/' && i + 1 < len && text[i + 1] == '/'))
            {
                Advance(2);
                while (i < len && text[i] != '\n' && text[i] != '\r') Advance();
                if (includeTrivia)
                    tokens.Add(new DaxToken(DaxTokenKind.LineComment, text[start..i], start, i - start, sLine, sCol));
                continue;
            }

            // Block comment: /* ... */
            if (c == '/' && i + 1 < len && text[i + 1] == '*')
            {
                Advance(2);
                while (i < len && !(text[i] == '*' && i + 1 < len && text[i + 1] == '/')) Advance();
                if (i < len) Advance(2);
                if (includeTrivia)
                    tokens.Add(new DaxToken(DaxTokenKind.BlockComment, text[start..i], start, i - start, sLine, sCol));
                continue;
            }

            // Quoted table name: 'Table Name'
            if (c == '\'')
            {
                Advance();
                while (i < len)
                {
                    if (text[i] == '\'')
                    {
                        Advance();
                        if (i < len && text[i] == '\'') { Advance(); continue; }
                        break;
                    }
                    Advance();
                }
                tokens.Add(new DaxToken(DaxTokenKind.QuotedTable, text[start..i], start, i - start, sLine, sCol));
                continue;
            }

            // Bracketed identifier: [Column or Measure]
            if (c == '[')
            {
                Advance();
                while (i < len)
                {
                    if (text[i] == ']')
                    {
                        Advance();
                        if (i < len && text[i] == ']') { Advance(); continue; }
                        break;
                    }
                    Advance();
                }
                tokens.Add(new DaxToken(DaxTokenKind.BracketedIdent, text[start..i], start, i - start, sLine, sCol));
                continue;
            }

            // String literal: "..."
            if (c == '"')
            {
                Advance();
                while (i < len)
                {
                    if (text[i] == '"')
                    {
                        Advance();
                        if (i < len && text[i] == '"') { Advance(); continue; }
                        break;
                    }
                    Advance();
                }
                tokens.Add(new DaxToken(DaxTokenKind.StringLiteral, text[start..i], start, i - start, sLine, sCol));
                continue;
            }

            // Number literal
            if (char.IsDigit(c) || (c == '.' && i + 1 < len && char.IsDigit(text[i + 1])))
            {
                bool hasDot = c == '.';
                Advance();
                while (i < len && (char.IsDigit(text[i]) || (!hasDot && text[i] == '.')))
                {
                    if (text[i] == '.') hasDot = true;
                    Advance();
                }
                if (i < len && (text[i] == 'e' || text[i] == 'E'))
                {
                    Advance();
                    if (i < len && (text[i] == '+' || text[i] == '-')) Advance();
                    while (i < len && char.IsDigit(text[i])) Advance();
                }
                tokens.Add(new DaxToken(DaxTokenKind.NumberLiteral, text[start..i], start, i - start, sLine, sCol));
                continue;
            }

            // Multi-char operators
            if (i + 1 < len)
            {
                var two = text.Substring(i, 2);
                if (two is "<>" or "<=" or ">=" or "&&" or "||" or "==" or "=>" or ":=")
                {
                    Advance(2);
                    tokens.Add(new DaxToken(DaxTokenKind.Operator, two, start, 2, sLine, sCol));
                    continue;
                }
            }

            // Single-char operators
            if ("+-*/=<>&^".Contains(c))
            {
                Advance();
                tokens.Add(new DaxToken(DaxTokenKind.Operator, c.ToString(), start, 1, sLine, sCol));
                continue;
            }

            // Punctuation
            if ("(){},.:;".Contains(c))
            {
                Advance();
                tokens.Add(new DaxToken(DaxTokenKind.Punctuation, c.ToString(), start, 1, sLine, sCol));
                continue;
            }

            // Identifier / Keyword (supports dotted UDF namespaces like Contoso.Math.SafeGrowth)
            if (char.IsLetter(c) || c == '_')
            {
                Advance();
                while (i < len && (char.IsLetterOrDigit(text[i]) || text[i] == '_' || text[i] == '.'))
                    Advance();
                var word = text[start..i];
                var kind = Keywords.Contains(word) ? DaxTokenKind.Keyword : DaxTokenKind.Identifier;
                tokens.Add(new DaxToken(kind, word, start, i - start, sLine, sCol));
                continue;
            }

            Advance();
            tokens.Add(new DaxToken(DaxTokenKind.Unknown, c.ToString(), start, 1, sLine, sCol));
        }

        return tokens;
    }

    public static string UnquoteTable(string raw) =>
        raw.Length >= 2 && raw[0] == '\'' && raw[^1] == '\''
            ? raw[1..^1].Replace("''", "'")
            : raw;

    public static string UnbracketIdent(string raw) =>
        raw.Length >= 2 && raw[0] == '[' && raw[^1] == ']'
            ? raw[1..^1].Replace("]]", "]")
            : raw;
}
