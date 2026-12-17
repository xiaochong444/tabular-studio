using System.IO.Compression;
using System.Text.Json;
using TabularStudio.Core.Model;

namespace TabularStudio.Bpa.VertiPaq;

public sealed record VpaColumnStats(
    string TableName,
    string ColumnName,
    string DataType,
    long Cardinality,
    long DataSizeBytes,
    long DictionarySizeBytes,
    long HierarchySizeBytes,
    long TotalSizeBytes,
    double PercentOfTable,
    double PercentOfModel,
    string Encoding);

public sealed record VpaTableStats(
    string TableName,
    long RowCount,
    long TotalSizeBytes,
    long DataSizeBytes,
    long DictionarySizeBytes,
    long HierarchySizeBytes,
    double PercentOfModel,
    int ColumnCount,
    int PartitionCount);

public sealed record VpaSummary(
    string ModelName,
    long TotalSizeBytes,
    int TableCount,
    int ColumnCount,
    int RelationshipCount,
    string Source, // "VPAX", "DMV", or "Estimated"
    IReadOnlyList<VpaTableStats> Tables,
    IReadOnlyList<VpaColumnStats> Columns);

/// <summary>
/// Reads .vpax / .ovpax VertiPaq Analyzer archives or computes structural model metrics
/// for offline semantic models.
/// </summary>
public static class VertiPaqAnalyzerService
{
    public static VpaSummary LoadFromVpax(string vpaxFilePath)
    {
        using var zip = ZipFile.OpenRead(vpaxFilePath);
        var entry = zip.GetEntry("DaxVpaView.json") ?? zip.GetEntry("DaxModel.json")
            ?? throw new InvalidDataException("VPAX archive does not contain DaxVpaView.json or DaxModel.json.");

        using var stream = entry.Open();
        using var doc = JsonDocument.Parse(stream);
        var root = doc.RootElement;

        var tables = new List<VpaTableStats>();
        var columns = new List<VpaColumnStats>();
        long totalBytes = 0;

        if (root.TryGetProperty("Tables", out var tArr) && tArr.ValueKind == JsonValueKind.Array)
        {
            foreach (var t in tArr.EnumerateArray())
            {
                var name = t.TryGetProperty("TableName", out var tn) ? tn.GetString() ?? "Table"
                    : t.TryGetProperty("Name", out var tn2) ? tn2.GetString() ?? "Table" : "Table";
                long rows = GetLong(t, "RowsCount", "RowCount");
                long tSize = GetLong(t, "TableSize", "TotalSize");
                long dSize = GetLong(t, "DataSize", "ColumnsDataSize");
                long dictSize = GetLong(t, "DictionarySize", "ColumnsDictionarySize");
                long hSize = GetLong(t, "HierarchySize", "ColumnsHierarchySize");
                totalBytes += tSize;
                tables.Add(new VpaTableStats(name, rows, tSize, dSize, dictSize, hSize, 0, 0, 1));
            }
        }

        if (root.TryGetProperty("Columns", out var cArr) && cArr.ValueKind == JsonValueKind.Array)
        {
            foreach (var c in cArr.EnumerateArray())
            {
                var tName = GetString(c, "TableName") ?? "";
                var cName = GetString(c, "ColumnName") ?? GetString(c, "Name") ?? "Column";
                var dt = GetString(c, "DataType") ?? "String";
                long card = GetLong(c, "ColumnCardinality", "Cardinality");
                long dSize = GetLong(c, "DataSize");
                long dictSize = GetLong(c, "DictionarySize");
                long hSize = GetLong(c, "HierarchySize");
                long tot = GetLong(c, "TotalSize");
                if (tot == 0) tot = dSize + dictSize + hSize;
                var enc = GetString(c, "Encoding") ?? "HASH";
                columns.Add(new VpaColumnStats(tName, cName, dt, card, dSize, dictSize, hSize, tot, 0, 0, enc));
            }
        }

        if (totalBytes == 0) totalBytes = columns.Sum(c => c.TotalSizeBytes);

        var normalizedTables = tables.Select(t => t with
        {
            PercentOfModel = totalBytes > 0 ? Math.Round(t.TotalSizeBytes * 100.0 / totalBytes, 2) : 0,
            ColumnCount = columns.Count(c => c.TableName.Equals(t.TableName, StringComparison.OrdinalIgnoreCase))
        }).OrderByDescending(t => t.TotalSizeBytes).ToList();

        var tableSizeMap = normalizedTables.ToDictionary(t => t.TableName, t => t.TotalSizeBytes, StringComparer.OrdinalIgnoreCase);
        var normalizedCols = columns.Select(c => c with
        {
            PercentOfTable = tableSizeMap.TryGetValue(c.TableName, out var ts) && ts > 0 ? Math.Round(c.TotalSizeBytes * 100.0 / ts, 2) : 0,
            PercentOfModel = totalBytes > 0 ? Math.Round(c.TotalSizeBytes * 100.0 / totalBytes, 2) : 0
        }).OrderByDescending(c => c.TotalSizeBytes).ToList();

        return new VpaSummary(
            Path.GetFileNameWithoutExtension(vpaxFilePath),
            totalBytes,
            normalizedTables.Count,
            normalizedCols.Count,
            0,
            "VPAX",
            normalizedTables,
            normalizedCols);
    }

    public static VpaSummary EstimateFromMetadata(TabularModel model)
    {
        var cols = new List<VpaColumnStats>();
        var tables = new List<VpaTableStats>();

        foreach (var t in model.Tables)
        {
            long estTableSize = 0;
            foreach (var c in t.Columns)
            {
                // Structural estimation when offline (no live AS engine attached)
                long dict = c.DataType == DataType.String ? 65536 : 16384;
                long data = c.ColumnType == ColumnType.Calculated ? 131072 : 32768;
                long hier = c.IsAvailableInMdx ? 24576 : 0;
                long tot = dict + data + hier;
                estTableSize += tot;
                cols.Add(new VpaColumnStats(t.Name, c.Name, c.DataType.ToString(), 0, data, dict, hier, tot, 0, 0,
                    c.DataType is DataType.Int64 or DataType.Decimal ? "VALUE" : "HASH"));
            }
            tables.Add(new VpaTableStats(t.Name, 0, estTableSize, estTableSize / 2, estTableSize / 3, estTableSize / 6, 0, t.Columns.Count, t.Partitions.Count));
        }

        long grand = Math.Max(1, tables.Sum(t => t.TotalSizeBytes));
        var normTables = tables.Select(t => t with { PercentOfModel = Math.Round(t.TotalSizeBytes * 100.0 / grand, 2) }).OrderByDescending(t => t.TotalSizeBytes).ToList();
        var normCols = cols.Select(c => c with { PercentOfModel = Math.Round(c.TotalSizeBytes * 100.0 / grand, 2) }).OrderByDescending(c => c.TotalSizeBytes).ToList();

        return new VpaSummary(model.Name, grand, normTables.Count, normCols.Count, model.Relationships.Count, "Estimated (Connect to AS/PBI or load .vpax for exact memory stats)", normTables, normCols);
    }

    private static long GetLong(JsonElement el, params string[] names)
    {
        foreach (var n in names)
            if (el.TryGetProperty(n, out var v) && v.TryGetInt64(out var l)) return l;
        return 0;
    }

    private static string? GetString(JsonElement el, string name) =>
        el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
