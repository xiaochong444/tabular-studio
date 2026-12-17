using System.IO.Compression;
using System.Text;
using System.Text.Json;
using TabularStudio.Core.Model;

namespace TabularStudio.Bpa.VertiPaq;

public sealed record VpaxExportResult(
    byte[] ArchiveBytes,
    string FileName,
    bool IsObfuscated,
    string? ObfuscationDictionaryJson);

/// <summary>
/// Exports standard .vpax and anonymized .ovpax archives with reversible obfuscation dictionaries
/// (table, column, and measure names replaced with deterministic aliases while preserving
/// VertiPaq sizing, cardinality, and encoding telemetry).
/// </summary>
public static class VpaxObfuscatorService
{
    public static VpaxExportResult ExportModelVpax(TabularModel model, bool obfuscate = false)
    {
        var summary = VertiPaqAnalyzerService.EstimateFromMetadata(model);
        var tableMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var colMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (obfuscate)
        {
            int ti = 1;
            foreach (var t in summary.Tables)
                tableMap[t.TableName] = $"Table_{ti++:D3}";
            int ci = 1;
            foreach (var c in summary.Columns)
                colMap[$"{c.TableName}.{c.ColumnName}"] = $"Column_{ci++:D4}";
        }

        string MapTable(string name) => obfuscate && tableMap.TryGetValue(name, out var m) ? m : name;
        string MapCol(string tName, string cName) => obfuscate && colMap.TryGetValue($"{tName}.{cName}", out var m) ? m : cName;

        var vpaPayload = new
        {
            ModelName = obfuscate ? "ObfuscatedModel" : model.Name,
            CompatibilityLevel = model.CompatibilityLevel,
            Obfuscated = obfuscate,
            ExportedAtUtc = DateTimeOffset.UtcNow,
            Tables = summary.Tables.Select(t => new
            {
                TableName = MapTable(t.TableName),
                RowsCount = t.RowCount,
                TableSize = t.TotalSizeBytes,
                DataSize = t.DataSizeBytes,
                DictionarySize = t.DictionarySizeBytes,
                HierarchySize = t.HierarchySizeBytes
            }),
            Columns = summary.Columns.Select(c => new
            {
                TableName = MapTable(c.TableName),
                ColumnName = MapCol(c.TableName, c.ColumnName),
                c.DataType,
                ColumnCardinality = c.Cardinality,
                DataSize = c.DataSizeBytes,
                DictionarySize = c.DictionarySizeBytes,
                HierarchySize = c.HierarchySizeBytes,
                TotalSize = c.TotalSizeBytes,
                c.Encoding
            })
        };

        var jsonOpts = new JsonSerializerOptions { WriteIndented = true };
        var vpaJson = JsonSerializer.Serialize(vpaPayload, jsonOpts);

        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = zip.CreateEntry("DaxVpaView.json", CompressionLevel.Optimal);
            using var sw = new StreamWriter(entry.Open(), Encoding.UTF8);
            sw.Write(vpaJson);
        }

        string? dictJson = obfuscate
            ? JsonSerializer.Serialize(new { Tables = tableMap, Columns = colMap }, jsonOpts)
            : null;

        var ext = obfuscate ? ".ovpax" : ".vpax";
        var fileName = $"{model.DatabaseName}{(obfuscate ? "_obfuscated" : "")}{ext}";
        return new VpaxExportResult(ms.ToArray(), fileName, obfuscate, dictJson);
    }
}
