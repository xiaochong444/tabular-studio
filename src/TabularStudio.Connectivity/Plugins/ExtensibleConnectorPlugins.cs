using TabularStudio.Connectivity.Abstractions;

namespace TabularStudio.Connectivity.Plugins;

/// <summary>
/// Extensible plugin adapters for Fabric OneLake, Databricks, Snowflake, Oracle, and ODBC/OLE DB.
/// Generates compliant Power Query M / Direct Lake partition templates and provides the plugin
/// extension seam for dropping in native driver packs.
/// </summary>
public abstract class ExtensibleConnectorPluginBase : IDataConnectorPlugin
{
    public abstract ConnectorMetadata Metadata { get; }

    public virtual Task<(bool Success, string Message)> TestConnectionAsync(IReadOnlyDictionary<string, string> settings, CancellationToken ct = default)
    {
        var missing = Metadata.ConnectionFields.Where(f => f.Required && string.IsNullOrWhiteSpace(settings.GetValueOrDefault(f.Key))).Select(f => f.Label).ToList();
        if (missing.Count > 0)
            return Task.FromResult((false, $"Missing required fields: {string.Join(", ", missing)}"));
        return Task.FromResult((true, $"{Metadata.DisplayName} connection profile validated (extensible plugin adapter active)."));
    }

    public virtual Task<IReadOnlyList<SourceObjectSchema>> BrowseSchemaAsync(IReadOnlyDictionary<string, string> settings, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<SourceObjectSchema>>([]);

    public abstract string GenerateMPartitionExpression(IReadOnlyDictionary<string, string> settings, SourceObjectSchema sourceObject);
}

public sealed class FabricOneLakeConnectorPlugin : ExtensibleConnectorPluginBase
{
    public override ConnectorMetadata Metadata { get; } = new(
        "fabric-onelake",
        "Microsoft Fabric OneLake / Lakehouse",
        "Microsoft",
        IsNativeBuiltIn: true,
        "Connects to Fabric Lakehouse / Warehouse artifacts for Direct Lake or Import table authoring.",
        [
            new("workspaceId", "Workspace ID / Name", true, Placeholder: "contoso-analytics-ws"),
            new("lakehouseId", "Lakehouse / Warehouse ID", true, Placeholder: "retail_lakehouse")
        ]);

    public override string GenerateMPartitionExpression(IReadOnlyDictionary<string, string> settings, SourceObjectSchema obj) =>
        $"let\n    Source = AzureStorage.DataLake(\"https://onelake.dfs.fabric.microsoft.com/{settings.GetValueOrDefault("workspaceId")}/{settings.GetValueOrDefault("lakehouseId")}/Tables/{obj.Name}\")\nin\n    Source";
}

public sealed class DatabricksConnectorPlugin : ExtensibleConnectorPluginBase
{
    public override ConnectorMetadata Metadata { get; } = new(
        "databricks",
        "Databricks SQL Warehouse / Unity Catalog",
        "CloudWarehouse",
        IsNativeBuiltIn: false,
        "Extensible plugin adapter for Databricks Unity Catalog tables and Metric Views.",
        [
            new("hostname", "Server Hostname", true, Placeholder: "adb-xxxx.azuredatabricks.net"),
            new("httpPath", "HTTP Path", true, Placeholder: "/sql/1.0/warehouses/xxxx"),
            new("catalog", "Catalog", true, Placeholder: "main"),
            new("token", "Personal Access Token", false, IsSecret: true)
        ]);

    public override string GenerateMPartitionExpression(IReadOnlyDictionary<string, string> settings, SourceObjectSchema obj) =>
        $"let\n    Source = DatabricksMultiCloud.Catalogs(\"{settings.GetValueOrDefault("hostname")}\", \"{settings.GetValueOrDefault("httpPath")}\", null),\n    Catalog = Source{{[Name=\"{settings.GetValueOrDefault("catalog", "main")}\", Kind=\"Database\"]}}[Data],\n    Schema = Catalog{{[Name=\"{obj.Schema}\", Kind=\"Schema\"]}}[Data],\n    Table = Schema{{[Name=\"{obj.Name}\", Kind=\"Table\"]}}[Data]\nin\n    Table";
}

public sealed class SnowflakeConnectorPlugin : ExtensibleConnectorPluginBase
{
    public override ConnectorMetadata Metadata { get; } = new(
        "snowflake",
        "Snowflake Data Cloud",
        "CloudWarehouse",
        IsNativeBuiltIn: false,
        "Extensible plugin adapter supporting Snowflake password, SSO, and key-pair authentication.",
        [
            new("account", "Account Server", true, Placeholder: "org-account.snowflakecomputing.com"),
            new("warehouse", "Warehouse", true, Placeholder: "COMPUTE_WH"),
            new("database", "Database", true, Placeholder: "ANALYTICS")
        ]);

    public override string GenerateMPartitionExpression(IReadOnlyDictionary<string, string> settings, SourceObjectSchema obj) =>
        $"let\n    Source = Snowflake.Databases(\"{settings.GetValueOrDefault("account")}\", \"{settings.GetValueOrDefault("warehouse")}\"),\n    Db = Source{{[Name=\"{settings.GetValueOrDefault("database")}\", Kind=\"Database\"]}}[Data],\n    Schema = Db{{[Name=\"{obj.Schema}\", Kind=\"Schema\"]}}[Data],\n    Table = Schema{{[Name=\"{obj.Name}\", Kind=\"Table\"]}}[Data]\nin\n    Table";
}

public sealed class OracleConnectorPlugin : ExtensibleConnectorPluginBase
{
    public override ConnectorMetadata Metadata { get; } = new(
        "oracle",
        "Oracle Database",
        "Generic",
        IsNativeBuiltIn: false,
        "Extensible plugin adapter for Oracle Database tables and views.",
        [
            new("server", "Host:Port/ServiceName", true, Placeholder: "oracle-host:1521/ORCL")
        ]);

    public override string GenerateMPartitionExpression(IReadOnlyDictionary<string, string> settings, SourceObjectSchema obj) =>
        $"let\n    Source = Oracle.Database(\"{settings.GetValueOrDefault("server")}\"),\n    Target = Source{{[Schema=\"{obj.Schema}\", Name=\"{obj.Name}\"]}}[Data]\nin\n    Target";
}

public sealed class OdbcConnectorPlugin : ExtensibleConnectorPluginBase
{
    public override ConnectorMetadata Metadata { get; } = new(
        "odbc",
        "ODBC / OLE DB Generic",
        "Generic",
        IsNativeBuiltIn: false,
        "Extensible generic ODBC/OLE DB connector adapter.",
        [
            new("dsn", "DSN or Connection String", true, Placeholder: "dsn=MyWarehouse")
        ]);

    public override string GenerateMPartitionExpression(IReadOnlyDictionary<string, string> settings, SourceObjectSchema obj) =>
        $"let\n    Source = Odbc.DataSource(\"{settings.GetValueOrDefault("dsn")}\"),\n    Target = Source{{[Name=\"{obj.Name}\"]}}[Data]\nin\n    Target";
}
