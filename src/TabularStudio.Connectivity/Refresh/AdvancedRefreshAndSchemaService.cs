using TabularStudio.Connectivity.Abstractions;
using TabularStudio.Connectivity.AnalysisServices;
using TabularStudio.Core.Model;

namespace TabularStudio.Connectivity.Refresh;

public sealed class SavedRefreshOverrideProfile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public RefreshType DefaultRefreshType { get; set; } = RefreshType.Full;
    public List<TableRefreshOverride> TableOverrides { get; set; } = [];
}

public sealed class TableRefreshOverride
{
    public string TableName { get; set; } = string.Empty;
    public string? PartitionName { get; set; }
    public string? OverrideExpression { get; set; }
    public RefreshType? RefreshType { get; set; }
}

public sealed record SchemaDriftItem(
    string DriftKind,   // "AddedColumn", "RemovedColumn", "TypeChanged"
    string TableName,
    string ColumnName,
    string? ModelType,
    string? SourceType,
    DataType SuggestedDataType);

public sealed record SchemaCompareResult(
    string TableName,
    bool HasDrift,
    IReadOnlyList<SchemaDriftItem> Drifts);

/// <summary>
/// Manages Advanced Refresh Override Profiles and Schema Drift Comparison / Synchronization.
/// </summary>
public sealed class AdvancedRefreshAndSchemaService
{
    private readonly List<SavedRefreshOverrideProfile> _profiles =
    [
        new SavedRefreshOverrideProfile
        {
            Name = "Fast Dev Sample (Top 10,000 Rows)",
            Description = "Limits Fact Sales partition during local development refreshes to speed up iteration.",
            DefaultRefreshType = RefreshType.Full,
            TableOverrides =
            [
                new TableRefreshOverride
                {
                    TableName = "Sales",
                    PartitionName = "Sales-2025",
                    OverrideExpression = "let\n    Source = Sql.Database(SqlServerName, \"ContosoRetailDW\"),\n    dbo_FactSales = Table.FirstN(Source{[Schema=\"dbo\",Item=\"FactSales\"]}[Data], 10000)\nin\n    dbo_FactSales",
                    RefreshType = RefreshType.Full
                }
            ]
        },
        new SavedRefreshOverrideProfile
        {
            Name = "Recalculate Measures & Relationships Only",
            Description = "Runs RefreshType.Calculate across the model without re-importing source partitions.",
            DefaultRefreshType = RefreshType.Calculate
        }
    ];

    public IReadOnlyList<SavedRefreshOverrideProfile> Profiles => _profiles;

    public SavedRefreshOverrideProfile SaveProfile(SavedRefreshOverrideProfile profile)
    {
        var idx = _profiles.FindIndex(p => p.Id.Equals(profile.Id, StringComparison.OrdinalIgnoreCase));
        if (idx >= 0) _profiles[idx] = profile;
        else _profiles.Add(profile);
        return profile;
    }

    public bool DeleteProfile(string id) =>
        _profiles.RemoveAll(p => p.Id.Equals(id, StringComparison.OrdinalIgnoreCase)) > 0;

    public static SchemaCompareResult CompareTableSchema(TabularTable table, SourceObjectSchema sourceSchema)
    {
        var drifts = new List<SchemaDriftItem>();
        var modelCols = table.Columns
            .Where(c => c.ColumnType == ColumnType.Data)
            .ToDictionary(c => c.SourceColumn ?? c.Name, StringComparer.OrdinalIgnoreCase);
        var sourceCols = sourceSchema.Columns.ToDictionary(c => c.Name, StringComparer.OrdinalIgnoreCase);

        foreach (var (name, srcCol) in sourceCols)
        {
            if (!modelCols.TryGetValue(name, out var mCol))
            {
                drifts.Add(new SchemaDriftItem("AddedColumn", table.Name, name, null, srcCol.ProviderType, srcCol.SuggestedTabularType));
            }
            else if (mCol.DataType != srcCol.SuggestedTabularType)
            {
                drifts.Add(new SchemaDriftItem("TypeChanged", table.Name, mCol.Name, mCol.DataType.ToString(), srcCol.ProviderType, srcCol.SuggestedTabularType));
            }
        }

        foreach (var (name, mCol) in modelCols)
        {
            if (!sourceCols.ContainsKey(name))
            {
                drifts.Add(new SchemaDriftItem("RemovedColumn", table.Name, mCol.Name, mCol.DataType.ToString(), null, mCol.DataType));
            }
        }

        return new SchemaCompareResult(table.Name, drifts.Count > 0, drifts);
    }

    public static int ApplySchemaSync(TabularTable table, IReadOnlyList<SchemaDriftItem> drifts)
    {
        int applied = 0;
        foreach (var d in drifts)
        {
            if (d.DriftKind == "AddedColumn")
            {
                if (!table.Columns.Any(c => c.Name.Equals(d.ColumnName, StringComparison.OrdinalIgnoreCase)))
                {
                    table.AddColumn(d.ColumnName, d.SuggestedDataType, d.ColumnName);
                    applied++;
                }
            }
            else if (d.DriftKind == "TypeChanged")
            {
                var col = table.Columns.FirstOrDefault(c => c.Name.Equals(d.ColumnName, StringComparison.OrdinalIgnoreCase));
                if (col is not null) { col.DataType = d.SuggestedDataType; applied++; }
            }
            else if (d.DriftKind == "RemovedColumn")
            {
                applied += table.Columns.RemoveAll(c => c.Name.Equals(d.ColumnName, StringComparison.OrdinalIgnoreCase));
            }
        }
        return applied;
    }
}
