using System.Diagnostics;
using System.Text;
using TabularStudio.Connectivity.AnalysisServices;
using TabularStudio.Core.Model;
using TabularStudio.Core.TomBridge;

namespace TabularStudio.Connectivity.Pivot;

public sealed record PivotFieldRef(string TableName, string ColumnName)
{
    public string DaxRef => $"'{TableName}'[{ColumnName}]";
}

public sealed record PivotFilterSpec(string TableName, string ColumnName, IReadOnlyList<string> AllowedValues);

public sealed record PivotQueryRequest(
    IReadOnlyList<PivotFieldRef> Rows,
    IReadOnlyList<PivotFieldRef> Columns,
    IReadOnlyList<string> Measures,
    IReadOnlyList<PivotFilterSpec>? Filters = null,
    int MaxRows = 500);

public sealed record PivotGridResult(
    IReadOnlyList<string> Headers,
    IReadOnlyList<IReadOnlyList<object?>> DataRows,
    IReadOnlyList<object?> GrandTotalRow,
    string GeneratedDax,
    string ExecutionMode, // "LiveAdomd" or "OfflineSimulation"
    long ElapsedMilliseconds);

/// <summary>
/// Pivot Grid engine generating authentic SUMMARIZECOLUMNS DAX, executing against live
/// Power BI / Analysis Services via ADOMD.NET or running a deterministic in-memory retail
/// OLAP simulator when offline.
/// </summary>
public sealed class PivotGridService
{
    private readonly AnalysisServicesQueryService _asQuery;

    public PivotGridService(AnalysisServicesQueryService asQuery)
    {
        _asQuery = asQuery;
    }

    public static string GenerateSummarizeColumnsDax(PivotQueryRequest req)
    {
        var sb = new StringBuilder();
        sb.AppendLine("EVALUATE");
        sb.AppendLine("SUMMARIZECOLUMNS(");

        var args = new List<string>();
        foreach (var r in req.Rows) args.Add($"    {r.DaxRef}");
        foreach (var c in req.Columns) args.Add($"    {c.DaxRef}");

        if (req.Filters is not null)
        {
            foreach (var f in req.Filters.Where(x => x.AllowedValues.Count > 0))
            {
                var vals = string.Join(", ", f.AllowedValues.Select(v => $"\"{v.Replace("\"", "\"\"")}\""));
                args.Add($"    TREATAS({{ {vals} }}, '{f.TableName}'[{f.ColumnName}])");
            }
        }

        foreach (var m in req.Measures)
            args.Add($"    \"{m.Replace("\"", "\"\"")}\", [{m}]");

        sb.AppendLine(string.Join(",\n", args));
        sb.Append(')');

        if (req.Rows.Count > 0)
        {
            sb.AppendLine();
            sb.Append("ORDER BY ");
            sb.Append(string.Join(", ", req.Rows.Select(r => $"{r.DaxRef} ASC")));
        }
        return sb.ToString();
    }

    public Task<PivotGridResult> ExecuteAsync(
        TabularModel model,
        PivotQueryRequest req,
        string? connectedServer,
        CancellationToken ct = default) =>
        ExecuteAsync(model, req, string.IsNullOrWhiteSpace(connectedServer) ? null : AsConnectionInfo.FromInput(connectedServer), ct);

    public async Task<PivotGridResult> ExecuteAsync(
        TabularModel model,
        PivotQueryRequest req,
        AsConnectionInfo? connectionInfo,
        CancellationToken ct = default)
    {
        var dax = GenerateSummarizeColumnsDax(req);
        var sw = Stopwatch.StartNew();

        if (connectionInfo is not null && !string.IsNullOrWhiteSpace(connectionInfo.Server))
        {
            var table = await _asQuery.ExecuteDaxQueryAsync(connectionInfo, model.DatabaseName, dax, req.MaxRows, ct);
            sw.Stop();
            var grand = ComputeGrandTotals(table.Columns, table.Rows, req.Rows.Count + req.Columns.Count);
            return new PivotGridResult(table.Columns, table.Rows, grand, dax, "LiveAdomd", sw.ElapsedMilliseconds);
        }

        // Deterministic offline OLAP simulation across common dimension values so Pivot Grid is immediately interactive!
        var groupFields = req.Rows.Concat(req.Columns).ToList();
        var measures = req.Measures.Count > 0 ? req.Measures : (model.AllMeasures.Take(2).Select(m => m.Name).ToList());
        var headers = groupFields.Select(f => $"{f.TableName}[{f.ColumnName}]").Concat(measures).ToList();

        var domainValues = groupFields.Select(f => GetSampleDomainValues(f, req.Filters)).ToList();
        var combinations = CartesianProduct(domainValues, req.MaxRows);

        var rows = new List<IReadOnlyList<object?>>();
        foreach (var combo in combinations)
        {
            var row = new List<object?>(headers.Count);
            row.AddRange(combo);

            // Deterministic numeric metrics seeded by dimension tuple
            int seed = HashCode.Combine(string.Join("|", combo).GetHashCode(StringComparison.OrdinalIgnoreCase));
            double baseSales = Math.Round(180_000 + (Math.Abs(seed) % 920_000) * 1.13, 2);
            double costRatio = 0.52 + (Math.Abs(seed / 7) % 18) / 100.0;
            double totalCost = Math.Round(baseSales * costRatio, 2);
            double grossMargin = Math.Round(baseSales - totalCost, 2);
            double orders = 400 + (Math.Abs(seed / 13) % 2800);
            double salesPy = Math.Round(baseSales * (0.84 + (Math.Abs(seed / 19) % 28) / 100.0), 2);

            foreach (var m in measures)
            {
                double val = m.ToLowerInvariant() switch
                {
                    "sales amount" or "sales ytd" or "revenue vs target" => baseSales,
                    "total cost" => totalCost,
                    "gross margin" => grossMargin,
                    "margin %" => Math.Round(grossMargin / baseSales * 100, 1),
                    "orders count" => orders,
                    "avg order value" => Math.Round(baseSales / orders, 2),
                    "sales py" => salesPy,
                    "yoy growth %" => Math.Round((baseSales - salesPy) / salesPy * 100, 1),
                    _ => Math.Round(baseSales * 0.15, 2)
                };
                row.Add(val);
            }
            rows.Add(row);
        }

        sw.Stop();
        var totals = ComputeGrandTotals(headers, rows, groupFields.Count);
        return new PivotGridResult(headers, rows, totals, dax, "OfflineSimulation", sw.ElapsedMilliseconds);
    }

    private static IReadOnlyList<object?> ComputeGrandTotals(IReadOnlyList<string> headers, IReadOnlyList<IReadOnlyList<object?>> rows, int dimCount)
    {
        var totals = new object?[headers.Count];
        if (headers.Count == 0) return totals;
        totals[0] = "Grand Total";
        for (int c = dimCount; c < headers.Count; c++)
        {
            var isPct = headers[c].Contains('%');
            double sum = 0;
            int cnt = 0;
            foreach (var r in rows)
            {
                if (c < r.Count && r[c] is IConvertible conv)
                {
                    try { sum += Convert.ToDouble(conv); cnt++; } catch { }
                }
            }
            totals[c] = cnt == 0 ? null : isPct ? Math.Round(sum / cnt, 1) : Math.Round(sum, 2);
        }
        return totals;
    }

    private static IReadOnlyList<string> GetSampleDomainValues(PivotFieldRef field, IReadOnlyList<PivotFilterSpec>? filters)
    {
        var flt = filters?.FirstOrDefault(f =>
            f.TableName.Equals(field.TableName, StringComparison.OrdinalIgnoreCase) &&
            f.ColumnName.Equals(field.ColumnName, StringComparison.OrdinalIgnoreCase) &&
            f.AllowedValues.Count > 0);
        if (flt is not null) return flt.AllowedValues;

        return field.ColumnName.ToLowerInvariant() switch
        {
            "year" => ["2024", "2025", "2026"],
            "quarter" => ["Q1", "Q2", "Q3", "Q4"],
            "month" => ["January", "February", "March", "April", "May", "June"],
            "category" => ["Audio", "Cameras", "Computers", "Home Appliances", "Phones"],
            "brand" => ["Contoso", "Fabrikam", "Litware", "Adventure Works"],
            "region" => ["North America", "EMEA", "APAC", "LATAM"],
            "country" => ["United States", "Germany", "United Kingdom", "Japan", "China"],
            "segment" => ["Consumer", "Corporate", "Enterprise"],
            "storetype" => ["Online", "Flagship", "Reseller"],
            _ => [$"{field.ColumnName} A", $"{field.ColumnName} B", $"{field.ColumnName} C"]
        };
    }

    private static List<List<string>> CartesianProduct(List<IReadOnlyList<string>> sequences, int maxRows)
    {
        if (sequences.Count == 0) return [[]];
        var acc = new List<List<string>> { new() };
        foreach (var seq in sequences)
        {
            var next = new List<List<string>>();
            foreach (var prefix in acc)
            {
                foreach (var item in seq)
                {
                    var row = new List<string>(prefix.Count + 1);
                    row.AddRange(prefix);
                    row.Add(item);
                    next.Add(row);
                    if (next.Count >= maxRows) return next;
                }
            }
            acc = next;
        }
        return acc;
    }
}
