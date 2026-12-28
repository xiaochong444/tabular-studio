using System.Diagnostics;
using Microsoft.AnalysisServices.AdomdClient;
using TabularStudio.Connectivity.Abstractions;
using TabularStudio.Core.Model;
using TabularStudio.Core.TomBridge;

namespace TabularStudio.Connectivity.AnalysisServices;

public sealed record RefreshOverrideProfile(
    string Name,
    string? TargetTable,
    string? OverridePartitionExpression,
    RefreshType RefreshType = RefreshType.Full);

public sealed record RefreshJobRecord(
    string JobId,
    string Target,
    RefreshType RefreshType,
    string Status,
    DateTimeOffset StartedAt,
    DateTimeOffset? CompletedAt,
    string? ErrorMessage,
    DateTime? NewServerLastSchemaUpdateUtc = null,
    int? NewServerCompatibilityLevel = null);

/// <summary>
/// Real ADOMD.NET execution service for DAX queries, table data preview, and DMV inspection
/// against Power BI Desktop, SSAS, Azure Analysis Services, and Microsoft Fabric XMLA endpoints.
/// </summary>
public sealed class AnalysisServicesQueryService
{
    private readonly List<RefreshJobRecord> _jobs = [];
    public IReadOnlyList<RefreshJobRecord> Jobs => _jobs;

    public Task<QueryResultTable> ExecuteDaxQueryAsync(
        string connectionString,
        string? databaseName,
        string daxQuery,
        int maxRows = 1000,
        CancellationToken ct = default) =>
        ExecuteDaxQueryAsync(AsConnectionInfo.FromInput(connectionString), databaseName, daxQuery, maxRows, ct);

    public Task<QueryResultTable> ExecuteDaxQueryAsync(
        AsConnectionInfo connInfo,
        string? databaseName,
        string daxQuery,
        int maxRows = 1000,
        CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            return AsConnectionCredentials.RunWithCredentials(connInfo, () =>
            {
                var connStr = connInfo.BuildConnectionString(databaseName, includeProvider: false);
                var sw = Stopwatch.StartNew();

                using var conn = new AdomdConnection(connStr);
                conn.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = daxQuery;
                using var reader = cmd.ExecuteReader();

                var cols = new List<string>();
                for (int i = 0; i < reader.FieldCount; i++)
                    cols.Add(reader.GetName(i));

                var rows = new List<IReadOnlyList<object?>>();
                while (reader.Read() && rows.Count < maxRows)
                {
                    ct.ThrowIfCancellationRequested();
                    var row = new object?[reader.FieldCount];
                    for (int i = 0; i < reader.FieldCount; i++)
                        row[i] = reader.IsDBNull(i) ? null : reader.GetValue(i);
                    rows.Add(row);
                }

                sw.Stop();
                return new QueryResultTable(cols, rows, sw.ElapsedMilliseconds, rows.Count, daxQuery);
            });
        }, ct);
    }

    public Task<QueryResultTable> PreviewTableAsync(
        string connectionString,
        string? databaseName,
        string tableName,
        int topN = 100,
        CancellationToken ct = default) =>
        PreviewTableAsync(AsConnectionInfo.FromInput(connectionString), databaseName, tableName, topN, ct);

    public Task<QueryResultTable> PreviewTableAsync(
        AsConnectionInfo connInfo,
        string? databaseName,
        string tableName,
        int topN = 100,
        CancellationToken ct = default)
    {
        var escaped = tableName.Replace("'", "''");
        var query = $"EVALUATE TOPN({Math.Clamp(topN, 1, 5000)}, '{escaped}')";
        return ExecuteDaxQueryAsync(connInfo, databaseName, query, topN, ct);
    }

    public Task<RefreshJobRecord> TriggerRefreshAsync(
        string connectionString,
        string databaseName,
        string? tableName,
        RefreshType refreshType,
        CancellationToken ct = default) =>
        TriggerRefreshAsync(AsConnectionInfo.FromInput(connectionString), databaseName, tableName, refreshType, ct);

    public Task<RefreshJobRecord> TriggerRefreshAsync(
        AsConnectionInfo connInfo,
        string databaseName,
        string? tableName,
        RefreshType refreshType,
        CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            var id = Guid.NewGuid().ToString("N")[..8];
            var started = DateTimeOffset.UtcNow;
            var target = string.IsNullOrWhiteSpace(tableName) ? databaseName : $"{databaseName}.{tableName}";
            try
            {
                DateTime? afterRefreshUtc = null;
                int? afterRefreshCompat = null;

                AsConnectionCredentials.RunWithCredentials(connInfo, () =>
                {
                    using var server = new Microsoft.AnalysisServices.Tabular.Server();
                    server.Connect(connInfo.BuildConnectionString(null, includeProvider: true));
                    var db = server.Databases.FindByName(databaseName)
                        ?? throw new InvalidOperationException($"Database '{databaseName}' not found.");

                    var tomRefresh = refreshType switch
                    {
                        RefreshType.DataOnly => Microsoft.AnalysisServices.Tabular.RefreshType.DataOnly,
                        RefreshType.Calculate => Microsoft.AnalysisServices.Tabular.RefreshType.Calculate,
                        RefreshType.ClearValues => Microsoft.AnalysisServices.Tabular.RefreshType.ClearValues,
                        RefreshType.Automatic => Microsoft.AnalysisServices.Tabular.RefreshType.Automatic,
                        RefreshType.Defragment => Microsoft.AnalysisServices.Tabular.RefreshType.Defragment,
                        _ => Microsoft.AnalysisServices.Tabular.RefreshType.Full
                    };

                    if (string.IsNullOrWhiteSpace(tableName))
                        db.Model.RequestRefresh(tomRefresh);
                    else
                    {
                        var tbl = db.Model.Tables.Find(tableName)
                            ?? throw new InvalidOperationException($"Table '{tableName}' not found.");
                        tbl.RequestRefresh(tomRefresh);
                    }

                    db.Model.SaveChanges();

                    // Refresh advances SSAS db.LastUpdate; capture the updated server timestamp & CL
                    // so subsequent SaveMetadataToServer() calls do not falsely trigger concurrent schema conflicts.
                    server.Refresh(true);
                    var afterDb = server.Databases.FindByName(databaseName) ?? db;
                    afterDb.Refresh(false);
                    afterRefreshUtc = OfficialTomBridge.GetServerModifiedUtc(afterDb);
                    afterRefreshCompat = afterDb.CompatibilityLevel;
                });

                var completed = new RefreshJobRecord(
                    id,
                    target,
                    refreshType,
                    "Succeeded",
                    started,
                    DateTimeOffset.UtcNow,
                    null,
                    afterRefreshUtc,
                    afterRefreshCompat);
                _jobs.Insert(0, completed);
                return completed;
            }
            catch (Exception ex)
            {
                var failed = new RefreshJobRecord(id, target, refreshType, "Failed", started, DateTimeOffset.UtcNow, ex.Message);
                _jobs.Insert(0, failed);
                return failed;
            }
        }, ct);
    }

    private static string BuildAdomdConnectionString(string serverOrConnStr, string? databaseName)
    {
        var trimmed = serverOrConnStr.Trim();
        if (!trimmed.Contains('=', StringComparison.Ordinal))
            trimmed = $"Data Source={trimmed};";
        if (!string.IsNullOrWhiteSpace(databaseName) && !trimmed.Contains("Initial Catalog", StringComparison.OrdinalIgnoreCase))
            trimmed = trimmed.TrimEnd(';') + $";Initial Catalog={databaseName};";
        return trimmed;
    }
}
