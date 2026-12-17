using Microsoft.Data.SqlClient;
using TabularStudio.Connectivity.Abstractions;
using TabularStudio.Core.Model;

namespace TabularStudio.Connectivity.SqlServer;

/// <summary>
/// Native SQL Server / Azure SQL / Microsoft Fabric SQL Analytics Endpoint connector using Microsoft.Data.SqlClient.
/// </summary>
public sealed class SqlServerConnectorPlugin : IDataConnectorPlugin
{
    public ConnectorMetadata Metadata { get; } = new(
        ProviderId: "sqlserver",
        DisplayName: "SQL Server / Azure SQL / Fabric SQL",
        Category: "Microsoft",
        IsNativeBuiltIn: true,
        Description: "Native TDS connector supporting SQL Server, Azure SQL Database, Synapse SQL, and Fabric Warehouse/Lakehouse SQL endpoints.",
        ConnectionFields:
        [
            new ConnectorFieldSpec("server", "Server / Endpoint", true, Placeholder: "localhost or myserver.database.windows.net"),
            new ConnectorFieldSpec("database", "Database", true, Placeholder: "ContosoRetailDW"),
            new ConnectorFieldSpec("username", "Username (blank = Integrated Auth)", false),
            new ConnectorFieldSpec("password", "Password", false, IsSecret: true),
            new ConnectorFieldSpec("trustServerCertificate", "Trust Server Certificate (true/false)", false, Placeholder: "true")
        ]);

    public async Task<(bool Success, string Message)> TestConnectionAsync(IReadOnlyDictionary<string, string> settings, CancellationToken ct = default)
    {
        try
        {
            await using var conn = new SqlConnection(BuildConnectionString(settings));
            await conn.OpenAsync(ct);
            return (true, $"Connected to SQL Server {conn.ServerVersion} ({conn.Database}).");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public async Task<IReadOnlyList<SourceObjectSchema>> BrowseSchemaAsync(IReadOnlyDictionary<string, string> settings, CancellationToken ct = default)
    {
        var objects = new Dictionary<string, (string Schema, string Name, string Type, List<SourceColumnSchema> Cols)>(StringComparer.OrdinalIgnoreCase);

        await using var conn = new SqlConnection(BuildConnectionString(settings));
        await conn.OpenAsync(ct);

        const string sql = """
            SELECT t.TABLE_SCHEMA, t.TABLE_NAME, t.TABLE_TYPE, c.COLUMN_NAME, c.DATA_TYPE, c.IS_NULLABLE
            FROM INFORMATION_SCHEMA.TABLES t
            JOIN INFORMATION_SCHEMA.COLUMNS c
              ON t.TABLE_SCHEMA = c.TABLE_SCHEMA AND t.TABLE_NAME = c.TABLE_NAME
            ORDER BY t.TABLE_SCHEMA, t.TABLE_NAME, c.ORDINAL_POSITION
            """;

        await using var cmd = new SqlCommand(sql, conn);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var schema = reader.GetString(0);
            var name = reader.GetString(1);
            var type = reader.GetString(2).Contains("VIEW", StringComparison.OrdinalIgnoreCase) ? "View" : "Table";
            var colName = reader.GetString(3);
            var colType = reader.GetString(4);
            var isNull = reader.GetString(5).Equals("YES", StringComparison.OrdinalIgnoreCase);

            var key = $"{schema}.{name}";
            if (!objects.TryGetValue(key, out var entry))
            {
                entry = (schema, name, type, new List<SourceColumnSchema>());
                objects[key] = entry;
            }
            entry.Cols.Add(new SourceColumnSchema(colName, colType, MapSqlType(colType), isNull));
        }

        return objects.Values.Select(v => new SourceObjectSchema(v.Schema, v.Name, v.Type, v.Cols)).ToList();
    }

    public string GenerateMPartitionExpression(IReadOnlyDictionary<string, string> settings, SourceObjectSchema sourceObject)
    {
        var server = settings.GetValueOrDefault("server", "localhost");
        var db = settings.GetValueOrDefault("database", "Database");
        return $$"""
            let
                Source = Sql.Database("{{server}}", "{{db}}"),
                Target = Source{[Schema="{{sourceObject.Schema}}", Item="{{sourceObject.Name}}"]}[Data]
            in
                Target
            """;
    }

    private static string BuildConnectionString(IReadOnlyDictionary<string, string> settings)
    {
        var sb = new SqlConnectionStringBuilder
        {
            DataSource = settings.GetValueOrDefault("server", "localhost"),
            InitialCatalog = settings.GetValueOrDefault("database", "master"),
            TrustServerCertificate = !settings.TryGetValue("trustServerCertificate", out var tsc) || !tsc.Equals("false", StringComparison.OrdinalIgnoreCase),
            ConnectTimeout = 8
        };

        var user = settings.GetValueOrDefault("username");
        if (string.IsNullOrWhiteSpace(user))
            sb.IntegratedSecurity = true;
        else
        {
            sb.UserID = user;
            sb.Password = settings.GetValueOrDefault("password", string.Empty);
        }
        return sb.ConnectionString;
    }

    private static DataType MapSqlType(string sqlType) => sqlType.ToLowerInvariant() switch
    {
        "bigint" or "int" or "smallint" or "tinyint" => DataType.Int64,
        "decimal" or "numeric" or "money" or "smallmoney" => DataType.Decimal,
        "float" or "real" => DataType.Double,
        "bit" => DataType.Boolean,
        "date" or "datetime" or "datetime2" or "smalldatetime" or "datetimeoffset" => DataType.DateTime,
        "binary" or "varbinary" or "image" => DataType.Binary,
        _ => DataType.String
    };
}
