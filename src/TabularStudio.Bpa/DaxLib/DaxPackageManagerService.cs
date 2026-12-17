using System.Net.Http.Json;
using TabularStudio.Core.Model;

namespace TabularStudio.Bpa.DaxLib;

public sealed record DaxPackageInfo(
    string Id,
    string Version,
    string Authors,
    string Description,
    IReadOnlyList<string> Tags,
    IReadOnlyList<DaxPackageFunction> Functions);

public sealed record DaxPackageFunction(string FullName, string Expression, string Description);

/// <summary>
/// DAX Package Manager (DPM) client inspired by daxlib.org for discovering, installing,
/// and removing reusable DAX User-Defined Function (UDF) packages.
/// </summary>
public sealed class DaxPackageManagerService
{
    private static readonly List<DaxPackageInfo> BuiltInCatalog =
    [
        new DaxPackageInfo(
            "DaxLib.TimeIntelligence",
            "1.0.0",
            "TabularStudio Community",
            "Reusable DAX User-Defined Functions for standard period-over-period growth, rolling totals, and YTD comparisons.",
            ["time-intelligence", "udf", "yoy", "rolling"],
            [
                new DaxPackageFunction("DaxLib.TimeIntelligence.PctChange",
                    "(currentValue : NUMERIC VAL, priorValue : NUMERIC VAL) =>\n    DIVIDE(currentValue - priorValue, priorValue)",
                    "Safe percentage change between current and prior values."),
                new DaxPackageFunction("DaxLib.TimeIntelligence.RollingNDays",
                    "(measureExpr : NUMERIC EXPR, dateCol : ANYREF, days : INT64 VAL) =>\n    CALCULATE(measureExpr, DATESINPERIOD(dateCol, MAX(dateCol), -days, DAY))",
                    "Evaluates a measure over a rolling N-day window.")
            ]),
        new DaxPackageInfo(
            "DaxLib.SVG",
            "1.1.0",
            "SQLBI / Community",
            "DAX UDF library for generating crisp inline SVG sparklines, KPI pills, and progress bars in Power BI tables.",
            ["svg", "visualization", "kpi", "sparkline"],
            [
                new DaxPackageFunction("DaxLib.SVG.ProgressBar",
                    "(pct : DOUBLE VAL, fillColor : STRING VAL) =>\n    VAR Clamped = MAX(0, MIN(1, pct))\n    VAR Width = ROUND(Clamped * 100, 0)\n    RETURN\n        \"data:image/svg+xml;utf8,<svg xmlns='http://www.w3.org/2000/svg' width='100' height='14'><rect width='100' height='14' rx='3' fill='%23e2e8f0'/><rect width='\" & Width & \"' height='14' rx='3' fill='\" & fillColor & \"'/></svg>\"",
                    "Generates an inline SVG horizontal progress bar data URI.")
            ]),
        new DaxPackageInfo(
            "DaxLib.Formatting",
            "1.0.0",
            "TabularStudio Community",
            "Helpers for compact currency scaling (K/M/B) and dynamic variance labels.",
            ["formatting", "currency", "display"],
            [
                new DaxPackageFunction("DaxLib.Formatting.CompactNumber",
                    "(val : DOUBLE VAL) =>\n    SWITCH(\n        TRUE(),\n        ABS(val) >= 1E9, FORMAT(val / 1E9, \"0.0B\"),\n        ABS(val) >= 1E6, FORMAT(val / 1E6, \"0.0M\"),\n        ABS(val) >= 1E3, FORMAT(val / 1E3, \"0.0K\"),\n        FORMAT(val, \"#,0\")\n    )",
                    "Formats numeric values into compact K / M / B notation.")
            ])
    ];

    public IReadOnlyList<DaxPackageInfo> SearchPackages(string? query = null)
    {
        if (string.IsNullOrWhiteSpace(query)) return BuiltInCatalog;
        var q = query.Trim();
        return BuiltInCatalog.Where(p =>
            p.Id.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            p.Description.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            p.Tags.Any(t => t.Contains(q, StringComparison.OrdinalIgnoreCase))).ToList();
    }

    public int InstallPackage(TabularModel model, string packageId)
    {
        var pkg = BuiltInCatalog.FirstOrDefault(p => p.Id.Equals(packageId, StringComparison.OrdinalIgnoreCase))
            ?? throw new KeyNotFoundException($"DAX package '{packageId}' was not found.");

        int installed = 0;
        foreach (var fn in pkg.Functions)
        {
            var existing = model.Functions.FirstOrDefault(f => f.Name.Equals(fn.FullName, StringComparison.OrdinalIgnoreCase));
            if (existing is not null)
            {
                existing.Expression = fn.Expression;
                existing.Description = fn.Description;
                existing.PackageId = pkg.Id;
                existing.PackageVersion = pkg.Version;
            }
            else
            {
                var created = model.AddFunction(fn.FullName, fn.Expression, fn.Description);
                created.PackageId = pkg.Id;
                created.PackageVersion = pkg.Version;
            }
            installed++;
        }
        return installed;
    }

    public int UninstallPackage(TabularModel model, string packageId) =>
        model.Functions.RemoveAll(f => string.Equals(f.PackageId, packageId, StringComparison.OrdinalIgnoreCase));
}
