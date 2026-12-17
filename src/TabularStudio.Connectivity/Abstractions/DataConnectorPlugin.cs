using TabularStudio.Core.Model;

namespace TabularStudio.Connectivity.Abstractions;

public sealed record ConnectorMetadata(
    string ProviderId,
    string DisplayName,
    string Category, // "Microsoft", "CloudWarehouse", "Generic"
    bool IsNativeBuiltIn,
    string Description,
    IReadOnlyList<ConnectorFieldSpec> ConnectionFields);

public sealed record ConnectorFieldSpec(
    string Key,
    string Label,
    bool Required,
    bool IsSecret = false,
    string? Placeholder = null);

public sealed record SourceColumnSchema(string Name, string ProviderType, DataType SuggestedTabularType, bool IsNullable);

public sealed record SourceObjectSchema(
    string Schema,
    string Name,
    string ObjectType, // "Table", "View"
    IReadOnlyList<SourceColumnSchema> Columns);

public sealed record QueryResultTable(
    IReadOnlyList<string> Columns,
    IReadOnlyList<IReadOnlyList<object?>> Rows,
    long ElapsedMilliseconds,
    int TotalRowsReturned,
    string? ExecutedQuery = null);

/// <summary>
/// Standard extensible data source connector plugin interface.
/// Microsoft SQL Server & Analysis Services are implemented natively; Snowflake, Databricks,
/// Oracle, Fabric OneLake, ODBC/OLE DB plug into this exact contract.
/// </summary>
public interface IDataConnectorPlugin
{
    ConnectorMetadata Metadata { get; }
    Task<(bool Success, string Message)> TestConnectionAsync(IReadOnlyDictionary<string, string> settings, CancellationToken ct = default);
    Task<IReadOnlyList<SourceObjectSchema>> BrowseSchemaAsync(IReadOnlyDictionary<string, string> settings, CancellationToken ct = default);
    string GenerateMPartitionExpression(IReadOnlyDictionary<string, string> settings, SourceObjectSchema sourceObject);
}

public sealed class DataConnectorRegistry
{
    private readonly Dictionary<string, IDataConnectorPlugin> _plugins = new(StringComparer.OrdinalIgnoreCase);

    public DataConnectorRegistry(IEnumerable<IDataConnectorPlugin> plugins)
    {
        foreach (var p in plugins)
            _plugins[p.Metadata.ProviderId] = p;
    }

    public IReadOnlyList<ConnectorMetadata> ListConnectors() =>
        _plugins.Values.Select(p => p.Metadata).OrderBy(m => m.Category).ThenBy(m => m.DisplayName).ToList();

    public IDataConnectorPlugin? GetPlugin(string providerId) =>
        _plugins.TryGetValue(providerId, out var plugin) ? plugin : null;

    public void Register(IDataConnectorPlugin plugin) =>
        _plugins[plugin.Metadata.ProviderId] = plugin;
}
