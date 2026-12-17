using TabularStudio.Core.Model;
using TabularStudio.Dax.Lexer;

namespace TabularStudio.Dax.Analyzer;

public enum DiagnosticSeverity
{
    Info,
    Warning,
    Error
}

public sealed record DaxDiagnostic(
    string Code,
    DiagnosticSeverity Severity,
    string Message,
    int Line,
    int Column,
    int StartOffset,
    int Length,
    string? ObjectPath = null);

public sealed record DaxReference(
    string Kind, // "Table", "Column", "Measure", "Function", "Variable"
    string? TableName,
    string ObjectName,
    int StartOffset,
    int Length);

public sealed record DaxAnalysisResult(
    IReadOnlyList<DaxDiagnostic> Diagnostics,
    IReadOnlyList<DaxReference> References,
    IReadOnlyList<string> DeclaredVariables,
    IReadOnlyList<string> UnusedVariables)
{
    public bool HasErrors => Diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error);
}

public sealed record DependencyNode(string Id, string Name, string ObjectType, string? TableName);
public sealed record DependencyEdge(string FromId, string ToId, string ReferenceKind);
public sealed record DependencyGraph(IReadOnlyList<DependencyNode> Nodes, IReadOnlyList<DependencyEdge> Edges);

public static class DaxBuiltInFunctions
{
    public static readonly HashSet<string> Catalog = new(StringComparer.OrdinalIgnoreCase)
    {
        "ABS", "ADDCOLUMNS", "ALL", "ALLEXCEPT", "ALLNOBLANKROW", "ALLSELECTED", "AND", "AVERAGE",
        "AVERAGEX", "BLANK", "CALCULATE", "CALCULATETABLE", "CALENDAR", "CALENDARAUTO", "CLOSINGBALANCEMONTH",
        "CLOSINGBALANCEQUARTER", "CLOSINGBALANCEYEAR", "COALESCE", "COMBINEVALUES", "CONCATENATE", "CONCATENATEX",
        "CONTAINS", "CONTAINSROW", "CONTAINSSTRING", "CONTAINSSTRINGEXACT", "CONVERT", "COUNT", "COUNTA",
        "COUNTAX", "COUNTBLANK", "COUNTROWS", "COUNTX", "CROSSFILTER", "CROSSJOIN", "CURRENCY", "CURRENTGROUP",
        "CUSTOMDATA", "DATE", "DATEADD", "DATEDIFF", "DATESBETWEEN", "DATESINPERIOD", "DATESMTD", "DATESQTD",
        "DATESYTD", "DATEVALUE", "DAY", "DISTINCT", "DISTINCTCOUNT", "DISTINCTCOUNTNOBLANK", "DIVIDE", "EARLIER",
        "EARLIEST", "EDATE", "ENDOFMONTH", "ENDOFQUARTER", "ENDOFYEAR", "EOMONTH", "ERROR", "EVALUATEANDLOG",
        "EXACT", "EXCEPT", "EXP", "FALSE", "FILTER", "FILTERS", "FIND", "FIRSTDATE", "FIRSTNONBLANK",
        "FIRSTNONBLANKVALUE", "FIXED", "FLOOR", "FORMAT", "GENERATE", "GENERATEALL", "GENERATESERIES", "GROUPBY",
        "HASONEFILTER", "HASONEVALUE", "HOUR", "IF", "IF.EAGER", "IFERROR", "IGNORE", "INDEX", "INT", "INTERSECT",
        "ISAFTER", "ISBLANK", "ISCROSSFILTERED", "ISEMPTY", "ISERROR", "ISEVEN", "ISFILTERED", "ISINSCOPE",
        "ISLOGICAL", "ISNONTEXT", "ISNUMBER", "ISODD", "ISONORAFTER", "ISSELECTEDMEASURE", "ISSUBTOTAL", "ISTEXT",
        "KEEPFILTERS", "KEYWORDMATCH", "LASTDATE", "LASTNONBLANK", "LASTNONBLANKVALUE", "LEFT", "LEN", "LN",
        "LOG", "LOG10", "LOOKUPVALUE", "LOWER", "MATCHBY", "MAX", "MAXA", "MAXX", "MEDIAN", "MEDIANX", "MID",
        "MIN", "MINA", "MINUTE", "MINX", "MOD", "MONTH", "MOVINGAVERAGE", "MROUND", "NAMEOF", "NATURALINNERJOIN",
        "NATURALLEFTOUTERJOIN", "NEXTDAY", "NEXTMONTH", "NEXTQUARTER", "NEXTYEAR", "NONVISUAL", "NOT", "NOW",
        "OFFSET", "OPENINGBALANCEMONTH", "OPENINGBALANCEQUARTER", "OPENINGBALANCEYEAR", "OR", "ORDERBY",
        "PARALLELPERIOD", "PARTITIONBY", "PATH", "PATHCONTAINS", "PATHITEM", "PATHITEMREVERSE", "PATHLENGTH",
        "PERCENTILE.EXC", "PERCENTILE.INC", "PERCENTILEX.EXC", "PERCENTILEX.INC", "PI", "POWER", "PREVIOUSDAY",
        "PREVIOUSMONTH", "PREVIOUSQUARTER", "PREVIOUSYEAR", "PRODUCT", "PRODUCTX", "QUARTER", "QUOTIENT", "RAND",
        "RANDBETWEEN", "RANGE", "RANK", "RANKX", "RELATED", "RELATEDTABLE", "REMOVEFILTERS", "REPLACE", "REPT",
        "RIGHT", "ROLLUP", "ROLLUPADDISSUBTOTAL", "ROLLUPGROUP", "ROLLUPISSUBTOTAL", "ROUND", "ROUNDDOWN",
        "ROUNDUP", "ROW", "RUNNINGSUM", "SAMEPERIODLASTYEAR", "SEARCH", "SECOND", "SELECTCOLUMNS",
        "SELECTEDMEASURE", "SELECTEDMEASUREFORMATSTRING", "SELECTEDMEASURENAME", "SELECTEDVALUE", "SIGN", "SQRT",
        "STARTOFMONTH", "STARTOFQUARTER", "STARTOFYEAR", "STDEV.P", "STDEV.S", "STDEVX.P", "STDEVX.S", "SUBSTITUTE",
        "SUBSTITUTEWITHINDEX", "SUM", "SUMMARIZE", "SUMMARIZECOLUMNS", "SUMX", "SWITCH", "TIME", "TIMEVALUE",
        "TOCSV", "TODAY", "TOJSON", "TOPN", "TOTALMTD", "TOTALQTD", "TOTALYTD", "TREATAS", "TRIM", "TRUE", "TRUNC",
        "UNICHAR", "UNICODE", "UNION", "UPPER", "USERCULTURE", "USERELATIONSHIP", "USERNAME", "USEROBJECTID",
        "USERPRINCIPALNAME", "UTCNOW", "UTCTODAY", "VALUE", "VALUES", "VAR.P", "VAR.S", "VARX.P", "VARX.S",
        "WEEKDAY", "WEEKNUM", "WINDOW", "YEAR", "YEARFRAC"
    };

    private static readonly Dictionary<string, int> MinCompatLevels = new(StringComparer.OrdinalIgnoreCase)
    {
        // CL 1400 (SSAS 2017+)
        ["SELECTEDVALUE"] = 1400, ["TREATAS"] = 1400, ["COMBINEVALUES"] = 1400,
        ["DETAILROWS"] = 1400,
        // CL 1500 (SSAS 2019+)
        ["REMOVEFILTERS"] = 1500, ["COALESCE"] = 1500,
        ["SELECTEDMEASURE"] = 1500, ["SELECTEDMEASURENAME"] = 1500,
        ["SELECTEDMEASUREFORMATSTRING"] = 1500, ["ISSELECTEDMEASURE"] = 1500,
        ["CONVERT"] = 1500, ["QUARTER"] = 1500, ["DISTINCTCOUNTNOBLANK"] = 1500,
        // CL 1600 (SSAS 2022 / 2025 / Power BI 2022+)
        ["OFFSET"] = 1600, ["WINDOW"] = 1600, ["INDEX"] = 1600,
        ["ORDERBY"] = 1600, ["PARTITIONBY"] = 1600, ["MATCHBY"] = 1600,
        ["RANK"] = 1600, ["ROWNUMBER"] = 1600, ["NETWORKDAYS"] = 1600,
        ["EVALUATEANDLOG"] = 1600, ["TOCSV"] = 1600, ["TOJSON"] = 1600,
        ["LINEST"] = 1600, ["LINESTX"] = 1600,
        // CL 1604+ (Power BI Visual Calculations)
        ["RUNNINGSUM"] = 1604, ["MOVINGAVERAGE"] = 1604, ["RANGE"] = 1604
    };

    public static int GetMinCompatibilityLevel(string functionName) =>
        MinCompatLevels.TryGetValue(functionName, out var cl) ? cl : 1200;

    public static bool IsSupportedAt(string functionName, int compatibilityLevel)
    {
        int effectiveCl = compatibilityLevel > 0 ? compatibilityLevel : 1600;
        return GetMinCompatibilityLevel(functionName) <= effectiveCl;
    }
}

public static class DaxSemanticAnalyzer
{
    public static DaxAnalysisResult Analyze(string expression, TabularModel? model = null, string? contextTable = null, string? objectPath = null)
    {
        var diagnostics = new List<DaxDiagnostic>();
        var references = new List<DaxReference>();
        var declaredVars = new Dictionary<string, DaxToken>(StringComparer.OrdinalIgnoreCase);
        var usedVars = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (string.IsNullOrWhiteSpace(expression))
            return new DaxAnalysisResult(diagnostics, references, [], []);

        var tokens = DaxLexer.Tokenize(expression, includeTrivia: false);

        // 1. Check unterminated literals & balanced delimiters
        var parenStack = new Stack<DaxToken>();
        var braceStack = new Stack<DaxToken>();

        for (int i = 0; i < tokens.Count; i++)
        {
            var tok = tokens[i];

            if (tok.Kind == DaxTokenKind.StringLiteral && (tok.Text.Length < 2 || tok.Text[^1] != '"'))
                diagnostics.Add(new DaxDiagnostic("DAX001", DiagnosticSeverity.Error, "Unterminated string literal.", tok.Line, tok.Column, tok.Start, tok.Length, objectPath));

            if (tok.Kind == DaxTokenKind.QuotedTable && (tok.Text.Length < 2 || tok.Text[^1] != '\''))
                diagnostics.Add(new DaxDiagnostic("DAX002", DiagnosticSeverity.Error, "Unterminated quoted table identifier.", tok.Line, tok.Column, tok.Start, tok.Length, objectPath));

            if (tok.Kind == DaxTokenKind.BracketedIdent && (tok.Text.Length < 2 || tok.Text[^1] != ']'))
                diagnostics.Add(new DaxDiagnostic("DAX003", DiagnosticSeverity.Error, "Unterminated bracketed column or measure reference.", tok.Line, tok.Column, tok.Start, tok.Length, objectPath));

            if (tok.Kind == DaxTokenKind.Punctuation)
            {
                if (tok.Text == "(") parenStack.Push(tok);
                else if (tok.Text == ")")
                {
                    if (parenStack.Count == 0)
                        diagnostics.Add(new DaxDiagnostic("DAX004", DiagnosticSeverity.Error, "Unexpected closing parenthesis ')'.", tok.Line, tok.Column, tok.Start, tok.Length, objectPath));
                    else parenStack.Pop();
                }
                else if (tok.Text == "{") braceStack.Push(tok);
                else if (tok.Text == "}")
                {
                    if (braceStack.Count == 0)
                        diagnostics.Add(new DaxDiagnostic("DAX005", DiagnosticSeverity.Error, "Unexpected closing brace '}'.", tok.Line, tok.Column, tok.Start, tok.Length, objectPath));
                    else braceStack.Pop();
                }
            }

            // VAR declarations
            if (tok.Kind == DaxTokenKind.Keyword && tok.Text.Equals("VAR", StringComparison.OrdinalIgnoreCase))
            {
                if (i + 1 < tokens.Count && tokens[i + 1].Kind == DaxTokenKind.Identifier)
                {
                    var varTok = tokens[i + 1];
                    declaredVars[varTok.Text] = varTok;
                }
                else
                {
                    diagnostics.Add(new DaxDiagnostic("DAX006", DiagnosticSeverity.Error, "Expected variable identifier after VAR.", tok.Line, tok.Column, tok.Start, tok.Length, objectPath));
                }
            }
        }

        while (parenStack.Count > 0)
        {
            var unclosed = parenStack.Pop();
            diagnostics.Add(new DaxDiagnostic("DAX007", DiagnosticSeverity.Error, "Unclosed opening parenthesis '('.", unclosed.Line, unclosed.Column, unclosed.Start, unclosed.Length, objectPath));
        }

        while (braceStack.Count > 0)
        {
            var unclosed = braceStack.Pop();
            diagnostics.Add(new DaxDiagnostic("DAX008", DiagnosticSeverity.Error, "Unclosed opening brace '{'.", unclosed.Line, unclosed.Column, unclosed.Start, unclosed.Length, objectPath));
        }

        if (declaredVars.Count > 0 && !tokens.Any(t => t.Kind == DaxTokenKind.Keyword && t.Text.Equals("RETURN", StringComparison.OrdinalIgnoreCase)))
        {
            var firstVar = declaredVars.Values.First();
            diagnostics.Add(new DaxDiagnostic("DAX009", DiagnosticSeverity.Error, "VAR declaration block is missing a matching RETURN keyword.", firstVar.Line, firstVar.Column, firstVar.Start, firstVar.Length, objectPath));
        }

        // Build lookup maps if model is provided
        var tableMap = model?.Tables.ToDictionary(t => t.Name, StringComparer.OrdinalIgnoreCase);
        var allMeasures = model?.AllMeasures.ToDictionary(m => m.Name, m => m, StringComparer.OrdinalIgnoreCase);
        var udfNames = model?.Functions.Select(f => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase) ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 2. Semantic symbol resolution & anti-pattern checks
        for (int i = 0; i < tokens.Count; i++)
        {
            var tok = tokens[i];
            var prev = i > 0 ? tokens[i - 1] : null;
            var next = i + 1 < tokens.Count ? tokens[i + 1] : null;

            // Skip variable name at declaration site
            if (prev is { Kind: DaxTokenKind.Keyword } && prev.Text.Equals("VAR", StringComparison.OrdinalIgnoreCase))
                continue;

            // Table[Column] or 'Table'[Column]
            if ((tok.Kind == DaxTokenKind.QuotedTable || tok.Kind == DaxTokenKind.Identifier) &&
                next is { Kind: DaxTokenKind.BracketedIdent })
            {
                var tblName = tok.Kind == DaxTokenKind.QuotedTable ? DaxLexer.UnquoteTable(tok.Text) : tok.Text;
                var colName = DaxLexer.UnbracketIdent(next.Text);
                references.Add(new DaxReference("Column", tblName, colName, tok.Start, next.End - tok.Start));

                if (tableMap is not null)
                {
                    if (!tableMap.TryGetValue(tblName, out var tbl))
                    {
                        diagnostics.Add(new DaxDiagnostic("DAX101", DiagnosticSeverity.Error,
                            $"Table '{tblName}' does not exist in the semantic model.",
                            tok.Line, tok.Column, tok.Start, tok.Length, objectPath));
                    }
                    else
                    {
                        var hasCol = tbl.Columns.Any(c => c.Name.Equals(colName, StringComparison.OrdinalIgnoreCase));
                        var hasMeasure = tbl.Measures.Any(m => m.Name.Equals(colName, StringComparison.OrdinalIgnoreCase));
                        if (!hasCol && !hasMeasure)
                        {
                            diagnostics.Add(new DaxDiagnostic("DAX102", DiagnosticSeverity.Error,
                                $"Column or measure '{colName}' was not found on table '{tblName}'.",
                                next.Line, next.Column, next.Start, next.Length, objectPath));
                        }
                        else if (hasMeasure && !hasCol)
                        {
                            diagnostics.Add(new DaxDiagnostic("DAX201", DiagnosticSeverity.Warning,
                                $"Avoid table-qualifying measure '{tblName}'[{colName}]; reference measures simply as [{colName}].",
                                tok.Line, tok.Column, tok.Start, next.End - tok.Start, objectPath));
                        }
                    }
                }
                i++; // consumed next
                continue;
            }

            // Standalone [Measure] or unqualified [Column]
            if (tok.Kind == DaxTokenKind.BracketedIdent)
            {
                var name = DaxLexer.UnbracketIdent(tok.Text);
                if (allMeasures is not null && allMeasures.TryGetValue(name, out var m))
                {
                    references.Add(new DaxReference("Measure", m.TableName, m.Name, tok.Start, tok.Length));
                }
                else if (tableMap is not null && contextTable is not null && tableMap.TryGetValue(contextTable, out var ctxTbl) &&
                         ctxTbl.Columns.Any(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                {
                    references.Add(new DaxReference("Column", contextTable, name, tok.Start, tok.Length));
                    diagnostics.Add(new DaxDiagnostic("DAX202", DiagnosticSeverity.Info,
                        $"Consider qualifying column reference [{name}] with its table name '{contextTable}'[{name}].",
                        tok.Line, tok.Column, tok.Start, tok.Length, objectPath));
                }
                else if (tableMap is not null && model!.Tables.SelectMany(t => t.Columns).Any(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                {
                    references.Add(new DaxReference("Column", null, name, tok.Start, tok.Length));
                }
                else if (model is not null)
                {
                    // Might be a virtual column in ADDCOLUMNS/SUMMARIZE — report as Info/Warning if query, Error if measure
                    var isQuery = tokens.Any(t => t.Kind == DaxTokenKind.Keyword && t.Text.Equals("EVALUATE", StringComparison.OrdinalIgnoreCase));
                    diagnostics.Add(new DaxDiagnostic("DAX103", isQuery ? DiagnosticSeverity.Warning : DiagnosticSeverity.Error,
                        $"Unresolved measure or column reference [{name}].",
                        tok.Line, tok.Column, tok.Start, tok.Length, objectPath));
                }
                continue;
            }

            // Function call: IDENT(...)
            if (tok.Kind == DaxTokenKind.Identifier && next is { Kind: DaxTokenKind.Punctuation, Text: "(" })
            {
                references.Add(new DaxReference("Function", null, tok.Text, tok.Start, tok.Length));
                if (!DaxBuiltInFunctions.Catalog.Contains(tok.Text) && !udfNames.Contains(tok.Text))
                {
                    diagnostics.Add(new DaxDiagnostic("DAX104", DiagnosticSeverity.Warning,
                        $"Unknown DAX function '{tok.Text}'. Verify spelling or ensure the UDF is defined.",
                        tok.Line, tok.Column, tok.Start, tok.Length, objectPath));
                }
                else if (model is not null && DaxBuiltInFunctions.Catalog.Contains(tok.Text) && !DaxBuiltInFunctions.IsSupportedAt(tok.Text, model.CompatibilityLevel))
                {
                    var reqCl = DaxBuiltInFunctions.GetMinCompatibilityLevel(tok.Text);
                    diagnostics.Add(new DaxDiagnostic("DAX109", DiagnosticSeverity.Error,
                        $"Function '{tok.Text.ToUpperInvariant()}()' requires Compatibility Level {reqCl}+ (current model is CL {model.CompatibilityLevel}).",
                        tok.Line, tok.Column, tok.Start, tok.Length, objectPath));
                }

                if (tok.Text.Equals("IFERROR", StringComparison.OrdinalIgnoreCase))
                {
                    diagnostics.Add(new DaxDiagnostic("DAX203", DiagnosticSeverity.Warning,
                        "Avoid IFERROR() for performance reasons; prefer DIVIDE() or explicit checks.",
                        tok.Line, tok.Column, tok.Start, tok.Length, objectPath));
                }
                continue;
            }

            // Variable or bare Table reference
            if (tok.Kind == DaxTokenKind.Identifier)
            {
                if (declaredVars.ContainsKey(tok.Text))
                {
                    usedVars.Add(tok.Text);
                    references.Add(new DaxReference("Variable", null, tok.Text, tok.Start, tok.Length));
                }
                else if (tableMap is not null && tableMap.ContainsKey(tok.Text))
                {
                    references.Add(new DaxReference("Table", tok.Text, tok.Text, tok.Start, tok.Length));
                }
            }
            else if (tok.Kind == DaxTokenKind.QuotedTable)
            {
                var tblName = DaxLexer.UnquoteTable(tok.Text);
                references.Add(new DaxReference("Table", tblName, tblName, tok.Start, tok.Length));
                if (tableMap is not null && !tableMap.ContainsKey(tblName))
                {
                    diagnostics.Add(new DaxDiagnostic("DAX101", DiagnosticSeverity.Error,
                        $"Table '{tblName}' does not exist in the semantic model.",
                        tok.Line, tok.Column, tok.Start, tok.Length, objectPath));
                }
            }

            // Division operator warning (suggest DIVIDE)
            if (tok.Kind == DaxTokenKind.Operator && tok.Text == "/")
            {
                diagnostics.Add(new DaxDiagnostic("DAX204", DiagnosticSeverity.Info,
                    "Consider using DIVIDE(numerator, denominator) instead of '/' to safely handle divide-by-zero.",
                    tok.Line, tok.Column, tok.Start, tok.Length, objectPath));
            }
        }

        // Unused VAR warnings
        var unused = new List<string>();
        foreach (var (varName, varTok) in declaredVars)
        {
            if (!usedVars.Contains(varName))
            {
                unused.Add(varName);
                diagnostics.Add(new DaxDiagnostic("DAX205", DiagnosticSeverity.Warning,
                    $"Variable '{varName}' is declared but never used.",
                    varTok.Line, varTok.Column, varTok.Start, varTok.Length, objectPath));
            }
        }

        return new DaxAnalysisResult(diagnostics, references, declaredVars.Keys.ToList(), unused);
    }

    public static IReadOnlyList<DaxDiagnostic> AnalyzeEntireModel(TabularModel model)
    {
        var all = new List<DaxDiagnostic>();
        foreach (var table in model.Tables)
        {
            foreach (var m in table.Measures)
            {
                var res = Analyze(m.Expression, model, table.Name, $"{table.Name}[{m.Name}]");
                all.AddRange(res.Diagnostics);
            }
            foreach (var c in table.Columns.Where(c => c.ColumnType == ColumnType.Calculated && !string.IsNullOrWhiteSpace(c.Expression)))
            {
                var res = Analyze(c.Expression!, model, table.Name, $"{table.Name}[{c.Name}]");
                all.AddRange(res.Diagnostics);
            }
            if (table.CalculationGroup is { } cg)
            {
                foreach (var ci in cg.CalculationItems)
                {
                    var res = Analyze(ci.Expression, model, table.Name, $"{table.Name}.{ci.Name}");
                    all.AddRange(res.Diagnostics);
                }
            }
        }
        foreach (var role in model.Roles)
        {
            foreach (var tp in role.TablePermissions.Where(p => !string.IsNullOrWhiteSpace(p.FilterExpression)))
            {
                var res = Analyze(tp.FilterExpression!, model, tp.TableName, $"Role.{role.Name}.{tp.TableName}");
                all.AddRange(res.Diagnostics);
            }
        }
        return all;
    }

    public static DependencyGraph BuildDependencyGraph(TabularModel model, string? focusObjectId = null)
    {
        var nodes = new Dictionary<string, DependencyNode>(StringComparer.OrdinalIgnoreCase);
        var edges = new List<DependencyEdge>();

        string MeasureKey(string table, string name) => $"M:{table}.{name}";
        string ColumnKey(string table, string name) => $"C:{table}.{name}";
        string TableKey(string table) => $"T:{table}";

        foreach (var t in model.Tables)
        {
            nodes[TableKey(t.Name)] = new DependencyNode(TableKey(t.Name), t.Name, "Table", t.Name);
            foreach (var c in t.Columns)
                nodes[ColumnKey(t.Name, c.Name)] = new DependencyNode(ColumnKey(t.Name, c.Name), $"'{t.Name}'[{c.Name}]", c.ColumnType == ColumnType.Calculated ? "CalculatedColumn" : "Column", t.Name);
            foreach (var m in t.Measures)
                nodes[MeasureKey(t.Name, m.Name)] = new DependencyNode(MeasureKey(t.Name, m.Name), $"[{m.Name}]", "Measure", t.Name);
        }

        void CollectEdges(string sourceId, string? expr, string? ctxTable)
        {
            if (string.IsNullOrWhiteSpace(expr)) return;
            var analysis = Analyze(expr, model, ctxTable);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in analysis.References)
            {
                string? targetId = r.Kind switch
                {
                    "Measure" when r.TableName is not null => MeasureKey(r.TableName, r.ObjectName),
                    "Column" when r.TableName is not null => ColumnKey(r.TableName, r.ObjectName),
                    "Table" => TableKey(r.ObjectName),
                    _ => null
                };
                if (targetId is not null && targetId != sourceId && nodes.ContainsKey(targetId) && seen.Add(targetId))
                    edges.Add(new DependencyEdge(sourceId, targetId, r.Kind));
            }
        }

        foreach (var t in model.Tables)
        {
            foreach (var m in t.Measures) CollectEdges(MeasureKey(t.Name, m.Name), m.Expression, t.Name);
            foreach (var c in t.Columns.Where(c => c.ColumnType == ColumnType.Calculated)) CollectEdges(ColumnKey(t.Name, c.Name), c.Expression, t.Name);
        }

        if (!string.IsNullOrWhiteSpace(focusObjectId))
        {
            var related = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { focusObjectId };
            bool changed = true;
            while (changed)
            {
                changed = false;
                foreach (var e in edges)
                {
                    if (related.Contains(e.FromId) && related.Add(e.ToId)) changed = true;
                    if (related.Contains(e.ToId) && related.Add(e.FromId)) changed = true;
                }
            }
            return new DependencyGraph(
                nodes.Values.Where(n => related.Contains(n.Id)).ToList(),
                edges.Where(e => related.Contains(e.FromId) && related.Contains(e.ToId)).ToList());
        }

        return new DependencyGraph(nodes.Values.ToList(), edges);
    }
}
