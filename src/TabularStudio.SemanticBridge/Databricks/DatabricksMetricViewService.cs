using System.Text.RegularExpressions;
using TabularStudio.Core.Model;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace TabularStudio.SemanticBridge.Databricks;

public sealed class MetricViewDocument
{
    public string Version { get; set; } = "0.1";
    public string? Name { get; set; }
    public string? Source { get; set; }
    public string? Filter { get; set; }
    public string? Comment { get; set; }
    public List<MetricViewJoin> Joins { get; set; } = [];
    public List<MetricViewDimension> Dimensions { get; set; } = [];
    public List<MetricViewMeasure> Measures { get; set; } = [];
}

public sealed class MetricViewJoin
{
    public string Name { get; set; } = string.Empty;
    public string Source { get; set; } = string.Empty;
    public string On { get; set; } = string.Empty;
}

public sealed class MetricViewDimension
{
    public string Name { get; set; } = string.Empty;
    public string Expr { get; set; } = string.Empty;
    public string? Comment { get; set; }
}

public sealed class MetricViewMeasure
{
    public string Name { get; set; } = string.Empty;
    public string Expr { get; set; } = string.Empty;
    public string? Comment { get; set; }
    public string? Format { get; set; }
}

public sealed record SemanticBridgeDiagnostic(string Severity, string Message);

public sealed record MetricViewImportResult(
    bool Success,
    string TableName,
    int ColumnsAdded,
    int MeasuresAdded,
    int RelationshipsAdded,
    IReadOnlyList<SemanticBridgeDiagnostic> Diagnostics);

/// <summary>
/// Cross-platform Semantic Bridge translating Databricks Metric View YAML definitions
/// into Tabular semantic model tables, Databricks M partitions, columns, relationships, and DAX measures.
/// </summary>
public static partial class DatabricksMetricViewService
{
    private static readonly IDeserializer YamlDeserializer = new DeserializerBuilder()
        .WithNamingConvention(UnderscoredNamingConvention.Instance)
        .IgnoreUnmatchedProperties()
        .Build();

    private static readonly ISerializer YamlSerializer = new SerializerBuilder()
        .WithNamingConvention(UnderscoredNamingConvention.Instance)
        .ConfigureDefaultValuesHandling(DefaultValuesHandling.OmitNull)
        .Build();

    public static MetricViewDocument Deserialize(string yaml) =>
        YamlDeserializer.Deserialize<MetricViewDocument>(yaml)
        ?? throw new InvalidDataException("Empty or invalid Databricks Metric View YAML.");

    public static string Serialize(MetricViewDocument doc) => YamlSerializer.Serialize(doc);

    public static IReadOnlyList<SemanticBridgeDiagnostic> Validate(MetricViewDocument doc)
    {
        var diags = new List<SemanticBridgeDiagnostic>();
        if (string.IsNullOrWhiteSpace(doc.Source))
            diags.Add(new SemanticBridgeDiagnostic("Error", "Metric View YAML must define a 'source' table or SQL reference."));
        if (doc.Dimensions.Count == 0 && doc.Measures.Count == 0)
            diags.Add(new SemanticBridgeDiagnostic("Warning", "Metric View contains neither dimensions nor measures."));
        foreach (var m in doc.Measures.Where(m => string.IsNullOrWhiteSpace(m.Name) || string.IsNullOrWhiteSpace(m.Expr)))
            diags.Add(new SemanticBridgeDiagnostic("Error", $"Measure '{m.Name}' is missing a name or SQL expression."));
        return diags;
    }

    public static MetricViewImportResult ImportIntoModel(
        TabularModel model,
        string yaml,
        string databricksHostname,
        string httpPath,
        string? overrideTableName = null)
    {
        var diagnostics = new List<SemanticBridgeDiagnostic>();
        MetricViewDocument doc;
        try
        {
            doc = Deserialize(yaml);
        }
        catch (Exception ex)
        {
            return new MetricViewImportResult(false, "", 0, 0, 0, [new SemanticBridgeDiagnostic("Error", ex.Message)]);
        }

        diagnostics.AddRange(Validate(doc));
        if (diagnostics.Any(d => d.Severity == "Error"))
            return new MetricViewImportResult(false, "", 0, 0, 0, diagnostics);

        var sourceParts = (doc.Source ?? "main.default.metrics").Split('.');
        var catalog = sourceParts.Length >= 3 ? sourceParts[0] : "main";
        var schema = sourceParts.Length >= 2 ? sourceParts[^2] : "default";
        var rawTable = sourceParts[^1];
        var tableName = overrideTableName ?? doc.Name ?? rawTable;

        var table = model.GetTable(tableName) ?? model.AddTable(tableName, doc.Comment ?? $"Imported from Databricks Metric View ({doc.Source})", "Metric Views");

        // Create Databricks M partition
        if (table.Partitions.Count == 0)
        {
            var mExpr = $$"""
                let
                    Source = DatabricksMultiCloud.Catalogs("{{databricksHostname}}", "{{httpPath}}", null),
                    Catalog = Source{[Name="{{catalog}}", Kind="Database"]}[Data],
                    Schema = Catalog{[Name="{{schema}}", Kind="Schema"]}[Data],
                    Table = Schema{[Name="{{rawTable}}", Kind="Table"]}[Data]
                in
                    Table
                """;
            table.AddPartition(tableName, PartitionSourceType.M, mExpr, ModeType.DirectQuery);
        }

        int colsAdded = 0, measuresAdded = 0, relsAdded = 0;

        foreach (var dim in doc.Dimensions)
        {
            var colName = string.IsNullOrWhiteSpace(dim.Name) ? dim.Expr : dim.Name;
            if (!table.Columns.Any(c => c.Name.Equals(colName, StringComparison.OrdinalIgnoreCase)))
            {
                var c = table.AddColumn(colName, DataType.String, dim.Expr);
                c.Description = dim.Comment;
                colsAdded++;
            }
        }

        foreach (var m in doc.Measures)
        {
            var dax = TranslateSqlMetricToDax(m.Expr, tableName, diagnostics);
            var existing = table.Measures.FirstOrDefault(x => x.Name.Equals(m.Name, StringComparison.OrdinalIgnoreCase));
            if (existing is not null)
            {
                existing.Expression = dax;
                existing.Description = m.Comment;
            }
            else
            {
                var created = table.AddMeasure(m.Name, dax, "Metric View Measures", InferFormatString(m.Format), m.Comment);
                measuresAdded++;
            }
        }

        foreach (var join in doc.Joins)
        {
            var joinParts = join.Source.Split('.');
            var dimTableName = string.IsNullOrWhiteSpace(join.Name) ? joinParts[^1] : join.Name;
            var dimTable = model.GetTable(dimTableName) ?? model.AddTable(dimTableName, $"Joined dimension from {join.Source}", "Dimensions");
            var onMatch = JoinOnRegex().Match(join.On ?? string.Empty);
            if (onMatch.Success)
            {
                var leftCol = onMatch.Groups["leftCol"].Value;
                var rightCol = onMatch.Groups["rightCol"].Value;
                if (!table.Columns.Any(c => c.Name.Equals(leftCol, StringComparison.OrdinalIgnoreCase)))
                    table.AddColumn(leftCol, DataType.Int64, leftCol, isHidden: true);
                if (!dimTable.Columns.Any(c => c.Name.Equals(rightCol, StringComparison.OrdinalIgnoreCase)))
                    dimTable.AddColumn(rightCol, DataType.Int64, rightCol, isHidden: true).IsKey = true;

                if (!model.Relationships.Any(r => r.FromTable.Equals(table.Name, StringComparison.OrdinalIgnoreCase) && r.FromColumn.Equals(leftCol, StringComparison.OrdinalIgnoreCase)))
                {
                    model.AddRelationship(table.Name, leftCol, dimTable.Name, rightCol);
                    relsAdded++;
                }
            }
            else
            {
                diagnostics.Add(new SemanticBridgeDiagnostic("Warning", $"Could not auto-parse join predicate '{join.On}' for join '{join.Name}'."));
            }
        }

        model.NormalizeParentLinks();
        return new MetricViewImportResult(true, table.Name, colsAdded, measuresAdded, relsAdded, diagnostics);
    }

    public static string TranslateSqlMetricToDax(string sqlExpr, string tableName, List<SemanticBridgeDiagnostic> diagnostics)
    {
        var expr = sqlExpr.Trim();
        var qTable = tableName.Contains(' ') ? $"'{tableName}'" : tableName;

        // COUNT(DISTINCT col) -> DISTINCTCOUNT(Table[col])
        var cdMatch = CountDistinctRegex().Match(expr);
        if (cdMatch.Success)
            return $"DISTINCTCOUNT({qTable}[{StripAlias(cdMatch.Groups["col"].Value)}])";

        // COUNT(*) -> COUNTROWS(Table)
        if (Regex.IsMatch(expr, @"^COUNT\s*\(\s*\*\s*\)$", RegexOptions.IgnoreCase))
            return $"COUNTROWS({qTable})";

        // Simple aggregation: SUM(col), AVG(col), MIN(col), MAX(col), COUNT(col)
        var aggMatch = SimpleAggRegex().Match(expr);
        if (aggMatch.Success)
        {
            var fn = aggMatch.Groups["fn"].Value.ToUpperInvariant() switch
            {
                "AVG" => "AVERAGE",
                var other => other
            };
            var inner = aggMatch.Groups["arg"].Value.Trim();
            if (!inner.Contains('+') && !inner.Contains('-') && !inner.Contains('*') && !inner.Contains('/'))
                return $"{fn}({qTable}[{StripAlias(inner)}])";

            // Arithmetic inside SUM -> SUMX
            if (fn is "SUM" or "AVERAGE" or "MIN" or "MAX")
            {
                var daxRow = Regex.Replace(inner, @"\b([A-Za-z_]\w*)\b", m => $"{qTable}[{m.Value}]");
                return $"{fn}X({qTable}, {daxRow})";
            }
        }

        diagnostics.Add(new SemanticBridgeDiagnostic("Info", $"Complex SQL expression '{sqlExpr}' passed through for manual DAX review."));
        return $"/* Review SQL->DAX: {sqlExpr} */\nBLANK()";
    }

    private static string StripAlias(string col) => col.Contains('.') ? col[(col.LastIndexOf('.') + 1)..].Trim('`', '"') : col.Trim('`', '"');

    private static string? InferFormatString(string? fmt) => fmt?.ToLowerInvariant() switch
    {
        "currency" => "$#,0.00",
        "percentage" or "percent" => "0.0%",
        "number" or "integer" => "#,0",
        _ => null
    };

    [GeneratedRegex(@"^COUNT\s*\(\s*DISTINCT\s+(?<col>[^)]+)\)$", RegexOptions.IgnoreCase)]
    private static partial Regex CountDistinctRegex();

    [GeneratedRegex(@"^(?<fn>SUM|AVG|MIN|MAX|COUNT)\s*\(\s*(?<arg>.+)\)$", RegexOptions.IgnoreCase)]
    private static partial Regex SimpleAggRegex();

    [GeneratedRegex(@"(?<leftTbl>\w+)\.(?<leftCol>\w+)\s*=\s*(?<rightTbl>\w+)\.(?<rightCol>\w+)")]
    private static partial Regex JoinOnRegex();
}
