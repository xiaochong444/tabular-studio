using System.Diagnostics;
using System.Text;
using Microsoft.AnalysisServices.Tabular;
using TabularStudio.Core.Model;
using TabularStudio.Core.Serialization;

namespace TabularStudio.Core.TomBridge;

public sealed record LocalPowerBiInstance(
    string DisplayName,
    string ConnectionString,
    int Port,
    int ProcessId,
    string? WorkspaceDirectory);

public sealed record DatabaseSummary(
    string Name,
    string Id,
    int CompatibilityLevel,
    long EstimatedSizeBytes,
    DateTime LastUpdate);

public sealed record DeploymentOptions(
    string ConnectionString,
    string DatabaseName,
    bool DeployStructure = true,
    bool DeployPartitions = false,
    bool DeployRoles = false,
    bool DeployDataSources = false,
    bool OverwriteExisting = true);

public sealed record ServerVersionCheck(
    bool HasConflict,
    bool IsSchemaOutdated,
    bool IsCompatLevelLower,
    bool IsCompatLevelCapped,
    DateTime? LocalBaselineSchemaUpdateUtc,
    DateTime? ServerLastSchemaUpdateUtc,
    int LocalCompatibilityLevel,
    int? ServerDatabaseCompatibilityLevel,
    int? ServerMaxSupportedCompatibilityLevel,
    IReadOnlyList<string> Reasons);

public sealed record DeploymentResult(
    bool Success,
    string Message,
    string? GeneratedTmsl = null,
    IReadOnlyList<string>? Warnings = null,
    bool RequiresConfirmation = false,
    ServerVersionCheck? VersionCheck = null,
    DateTime? NewServerLastSchemaUpdateUtc = null,
    int? NewServerCompatibilityLevel = null);

/// <summary>
/// Bridges TabularStudio's clean-room TabularModel with Microsoft's official
/// Microsoft.AnalysisServices.Tabular (TOM) SDK for live Power BI Desktop, SSAS,
/// Azure Analysis Services, and Microsoft Fabric XMLA endpoints.
/// </summary>
public static class OfficialTomBridge
{
    /// <summary>
    /// Discovers all locally running Power BI Desktop Analysis Services (msmdsrv.exe) instances.
    /// </summary>
    public static IReadOnlyList<LocalPowerBiInstance> DiscoverLocalPowerBiInstances()
    {
        var results = new List<LocalPowerBiInstance>();
        var workspacesRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Microsoft", "Power BI Desktop", "AnalysisServicesWorkspaces");

        if (!Directory.Exists(workspacesRoot))
            return results;

        var activePids = new HashSet<int>();
        try
        {
            foreach (var p in Process.GetProcessesByName("msmdsrv"))
                activePids.Add(p.Id);
        }
        catch { /* ignore process inspection restrictions */ }

        foreach (var wsDir in Directory.GetDirectories(workspacesRoot, "AnalysisServicesWorkspace*"))
        {
            try
            {
                var dataDir = Path.Combine(wsDir, "Data");
                var portFile = Path.Combine(dataDir, "msmdsrv.port.txt");
                if (!File.Exists(portFile)) continue;

                var portText = File.ReadAllText(portFile, Encoding.Unicode).Trim('\0', ' ', '\r', '\n');
                if (!int.TryParse(portText, out var port) || port <= 0) continue;

                // Verify port file is recent or msmdsrv is active
                var pidFile = Path.Combine(dataDir, "msmdsrv.pid.txt");
                int pid = 0;
                if (File.Exists(pidFile))
                {
                    var pidText = File.ReadAllText(pidFile, Encoding.Unicode).Trim('\0', ' ', '\r', '\n');
                    int.TryParse(pidText, out pid);
                    if (pid > 0 && activePids.Count > 0 && !activePids.Contains(pid))
                        continue;
                }

                var displayName = $"Power BI Desktop (localhost:{port})";
                results.Add(new LocalPowerBiInstance(displayName, $"localhost:{port}", port, pid, wsDir));
            }
            catch
            {
                // Skip locked/stale workspace directories
            }
        }

        return results;
    }

    public static IReadOnlyList<DatabaseSummary> ListDatabases(string connectionString) =>
        ListDatabases(AsConnectionInfo.FromInput(connectionString));

    public static IReadOnlyList<DatabaseSummary> ListDatabases(AsConnectionInfo conn)
    {
        return AsConnectionCredentials.RunWithCredentials(conn, () =>
        {
            using var server = new Server();
            server.Connect(conn.BuildConnectionString(includeProvider: true));
            var list = new List<DatabaseSummary>();
            foreach (Database db in server.Databases)
            {
                list.Add(new DatabaseSummary(db.Name, db.ID, db.CompatibilityLevel, db.EstimatedSize, db.LastUpdate));
            }
            return (IReadOnlyList<DatabaseSummary>)list;
        });
    }

    public static TabularModel LoadFromServer(string connectionString, string? databaseName = null) =>
        LoadFromServer(AsConnectionInfo.FromInput(connectionString), databaseName);

    public static TabularModel LoadFromServer(AsConnectionInfo conn, string? databaseName = null)
    {
        return AsConnectionCredentials.RunWithCredentials(conn, () =>
        {
            using var server = new Server();
            server.Connect(conn.BuildConnectionString(includeProvider: true));

            Database db = string.IsNullOrWhiteSpace(databaseName)
                ? server.Databases.Cast<Database>().FirstOrDefault()
                  ?? throw new InvalidOperationException("No tabular databases found on the server.")
                : server.Databases.FindByName(databaseName)
                  ?? throw new InvalidOperationException($"Database '{databaseName}' was not found on '{conn.ToSafeDisplayString()}'.");

            var bimJson = JsonSerializer.SerializeDatabase(db);
            var model = BimSerializer.Deserialize(bimJson);
            model.DatabaseName = db.Name;
            model.ServerName = conn.ToSafeDisplayString();
            model.ServerLastSchemaUpdateUtc = GetServerModifiedUtc(db);
            model.ServerCompatibilityLevel = db.CompatibilityLevel;
            model.SourceType = ModelSourceType.Database;
            return model;
        });
    }

    public static string GenerateCreateOrReplaceTmsl(TabularModel model, string? targetDatabaseName = null, int? maxCompatLevel = null, bool isPowerBiService = false)
    {
        var bim = BimSerializer.Serialize(model, strictTomCompat: true, maxCompatLevel: maxCompatLevel, isPowerBiService: isPowerBiService);
        var db = JsonSerializer.DeserializeDatabase(bim);
        if (!string.IsNullOrWhiteSpace(targetDatabaseName))
        {
            db.Name = targetDatabaseName;
            db.ID = targetDatabaseName;
        }
        return JsonScripter.ScriptCreateOrReplace(db);
    }

    public static DateTime GetServerModifiedUtc(Database db)
    {
        var schemaUtc = db.LastSchemaUpdate.ToUniversalTime();
        var updateUtc = db.LastUpdate.ToUniversalTime();
        return updateUtc > schemaUtc ? updateUtc : schemaUtc;
    }

    public static ServerVersionCheck EvaluateServerVersionCheck(
        Server server,
        Database? liveDb,
        TabularModel model)
    {
        int? serverMaxCl = ParseMaxSupportedCompatibilityLevel(server.SupportedCompatibilityLevels);
        DateTime? serverSchemaUtc = liveDb is not null ? GetServerModifiedUtc(liveDb) : null;
        int? serverDbCl = liveDb?.CompatibilityLevel;
        var reasons = new List<string>();

        bool isSchemaOutdated =
            liveDb is not null &&
            model.ServerLastSchemaUpdateUtc.HasValue &&
            serverSchemaUtc.HasValue &&
            serverSchemaUtc.Value > model.ServerLastSchemaUpdateUtc.Value.AddSeconds(1);

        if (isSchemaOutdated && serverSchemaUtc.HasValue && model.ServerLastSchemaUpdateUtc.HasValue)
        {
            reasons.Add(
                $"Server database '{liveDb!.Name}' was modified at {serverSchemaUtc.Value:yyyy-MM-dd HH:mm:ss} UTC, which is newer than your local baseline ({model.ServerLastSchemaUpdateUtc.Value:yyyy-MM-dd HH:mm:ss} UTC).");
        }

        bool isCompatLower =
            liveDb is not null &&
            model.CompatibilityLevel < liveDb.CompatibilityLevel;

        if (isCompatLower)
        {
            reasons.Add(
                $"Local model CompatibilityLevel ({model.CompatibilityLevel}) is lower than existing server database '{liveDb!.Name}' ({liveDb.CompatibilityLevel}).");
        }

        bool isCompatCapped =
            serverMaxCl.HasValue &&
            model.CompatibilityLevel > serverMaxCl.Value;

        if (isCompatCapped && serverMaxCl.HasValue)
        {
            reasons.Add(
                $"Local model CompatibilityLevel ({model.CompatibilityLevel}) exceeds server maximum supported level ({serverMaxCl.Value}) and will be capped to {serverMaxCl.Value}.");
        }

        return new ServerVersionCheck(
            HasConflict: isSchemaOutdated || isCompatLower || isCompatCapped,
            IsSchemaOutdated: isSchemaOutdated,
            IsCompatLevelLower: isCompatLower,
            IsCompatLevelCapped: isCompatCapped,
            LocalBaselineSchemaUpdateUtc: model.ServerLastSchemaUpdateUtc,
            ServerLastSchemaUpdateUtc: serverSchemaUtc,
            LocalCompatibilityLevel: model.CompatibilityLevel,
            ServerDatabaseCompatibilityLevel: serverDbCl,
            ServerMaxSupportedCompatibilityLevel: serverMaxCl,
            Reasons: reasons);
    }

    public static DeploymentResult DeployToServer(TabularModel model, DeploymentOptions options, bool execute = true, bool force = false, AsConnectionInfo? connectionInfo = null)
    {
        var conn = connectionInfo ?? AsConnectionInfo.FromInput(options.ConnectionString);
        bool isPowerBi = conn.IsPowerBiOrCloud;

        if (!execute)
        {
            var dryTmsl = GenerateCreateOrReplaceTmsl(model, options.DatabaseName, isPowerBiService: isPowerBi);
            return new DeploymentResult(true, "TMSL deployment script generated (dry-run).", dryTmsl);
        }

        if (ValidateOnPremisesStorageModes(model, isPowerBi) is { } modeErr)
            return new DeploymentResult(false, modeErr);

        return AsConnectionCredentials.RunWithCredentials(conn, () =>
        {
            using var server = new Server();
            server.Connect(conn.BuildConnectionString(includeProvider: true));

            var targetDbName = string.IsNullOrWhiteSpace(options.DatabaseName) ? model.DatabaseName : options.DatabaseName;
            var existingDb = server.Databases.FindByName(targetDbName);
            var versionCheck = EvaluateServerVersionCheck(server, existingDb, model);
            if (!force && versionCheck.HasConflict)
            {
                return new DeploymentResult(
                    false,
                    "Version conflict detected between local model and target server database. Confirmation required before deploying.",
                    null,
                    versionCheck.Reasons,
                    RequiresConfirmation: true,
                    VersionCheck: versionCheck);
            }

            int? serverMaxCl = versionCheck.ServerMaxSupportedCompatibilityLevel;
            int effectiveCompat = existingDb is not null && model.CompatibilityLevel < existingDb.CompatibilityLevel
                ? existingDb.CompatibilityLevel // prevent illegal SSAS downgrade when user forces deploy
                : Math.Min(model.CompatibilityLevel, serverMaxCl ?? 1600);
            var bim = BimSerializer.Serialize(model, strictTomCompat: true, maxCompatLevel: effectiveCompat, isPowerBiService: isPowerBi);
            var desiredDb = JsonSerializer.DeserializeDatabase(bim);
            NormalizeOnPremisesDirectQueryModel(desiredDb.Model, isPowerBi);
            if (existingDb is not null && desiredDb.CompatibilityLevel < existingDb.CompatibilityLevel)
                desiredDb.CompatibilityLevel = existingDb.CompatibilityLevel;
            if (!string.IsNullOrWhiteSpace(options.DatabaseName))
            {
                desiredDb.Name = options.DatabaseName;
                desiredDb.ID = options.DatabaseName;
            }

            // Preserve existing server DataSources / Roles / Partitions when user opted out of overwriting them
            if (existingDb is not null)
            {
                if (!options.DeployDataSources)
                {
                    desiredDb.Model.DataSources.Clear();
                    foreach (DataSource ds in existingDb.Model.DataSources)
                        desiredDb.Model.DataSources.Add(ds.Clone());
                }
                if (!options.DeployRoles)
                {
                    desiredDb.Model.Roles.Clear();
                    foreach (ModelRole r in existingDb.Model.Roles)
                        desiredDb.Model.Roles.Add(r.Clone());
                }
                if (!options.DeployPartitions)
                {
                    foreach (Table t in desiredDb.Model.Tables)
                    {
                        var liveTable = existingDb.Model.Tables.Find(t.Name);
                        if (liveTable is not null && liveTable.Partitions.Count > 0)
                        {
                            t.Partitions.Clear();
                            foreach (Partition p in liveTable.Partitions)
                                t.Partitions.Add(p.Clone());
                        }
                    }
                }
            }

            var tmsl = JsonScripter.ScriptCreateOrReplace(desiredDb);
            var results = server.Execute(tmsl);
            var warnings = new List<string>();
            foreach (Microsoft.AnalysisServices.XmlaResult r in results)
            {
                foreach (Microsoft.AnalysisServices.XmlaMessage msg in r.Messages)
                {
                    if (msg is Microsoft.AnalysisServices.XmlaError err)
                        return new DeploymentResult(false, $"Deployment error: {err.Description}", tmsl, warnings);
                    warnings.Add(msg.Description);
                }
            }

            server.Refresh(true);
            var afterDb = server.Databases.FindByName(targetDbName);
            afterDb?.Refresh(false);
            return new DeploymentResult(
                true,
                $"Deployed '{targetDbName}' to '{conn.ToSafeDisplayString()}' successfully.",
                tmsl,
                warnings,
                RequiresConfirmation: false,
                VersionCheck: versionCheck,
                NewServerLastSchemaUpdateUtc: afterDb is not null ? GetServerModifiedUtc(afterDb) : null,
                NewServerCompatibilityLevel: afterDb?.CompatibilityLevel);
        });
    }

    /// <summary>
    /// Incrementally saves metadata changes directly to a connected SSAS / Power BI / Fabric database
    /// via surgical in-place TOM sync + SaveChanges(), never touching read-only RowNumber system columns
    /// and preserving already-loaded VertiPaq partition data in memory!
    /// Checks server schema timestamp (optimistic concurrency) and CompatibilityLevel mismatch unless force=true.
    /// </summary>
    public static DeploymentResult SaveMetadataToServer(TabularModel model, string connectionString, string? databaseName = null, bool force = false) =>
        SaveMetadataToServer(model, AsConnectionInfo.FromInput(connectionString), databaseName, force);

    public static DeploymentResult SaveMetadataToServer(TabularModel model, AsConnectionInfo conn, string? databaseName = null, bool force = false)
    {
        var sw = Stopwatch.StartNew();
        bool isPowerBi = conn.IsPowerBiOrCloud;

        if (ValidateOnPremisesStorageModes(model, isPowerBi) is { } modeErr)
            return new DeploymentResult(false, modeErr);

        return AsConnectionCredentials.RunWithCredentials(conn, () =>
        {
            using var server = new Server();
            server.Connect(conn.BuildConnectionString(includeProvider: true));

            var targetDbName = string.IsNullOrWhiteSpace(databaseName) ? model.DatabaseName : databaseName;
            var liveDb = server.Databases.FindByName(targetDbName);
            if (liveDb is null)
                return new DeploymentResult(false, $"Database '{targetDbName}' does not exist on '{conn.ToSafeDisplayString()}'. Use Deploy first to create it.");

            var versionCheck = EvaluateServerVersionCheck(server, liveDb, model);
            if (!force && versionCheck.HasConflict)
            {
                return new DeploymentResult(
                    false,
                    "Server version conflict detected. Confirmation required before saving metadata.",
                    null,
                    versionCheck.Reasons,
                    RequiresConfirmation: true,
                    VersionCheck: versionCheck);
            }

            int? serverMaxCl = versionCheck.ServerMaxSupportedCompatibilityLevel;
            var bim = BimSerializer.Serialize(model, strictTomCompat: true, maxCompatLevel: serverMaxCl, isPowerBiService: isPowerBi);
            var desiredDb = JsonSerializer.DeserializeDatabase(bim);
            NormalizeOnPremisesDirectQueryModel(desiredDb.Model, isPowerBi);

            SyncModelInPlace(desiredDb.Model, liveDb.Model);

            var saveResult = liveDb.Model.SaveChanges();
            sw.Stop();

            var warnings = new List<string>();
            if (saveResult.XmlaResults is not null)
            {
                foreach (Microsoft.AnalysisServices.XmlaResult r in saveResult.XmlaResults)
                {
                    foreach (Microsoft.AnalysisServices.XmlaMessage msg in r.Messages)
                    {
                        if (msg is Microsoft.AnalysisServices.XmlaError err)
                            return new DeploymentResult(false, $"SaveChanges error: {err.Description}", null, warnings);
                        warnings.Add(msg.Description);
                    }
                }
            }

            server.Refresh(true);
            var afterSaveDb = server.Databases.FindByName(targetDbName) ?? liveDb;
            afterSaveDb.Refresh(false);
            return new DeploymentResult(
                true,
                $"Saved metadata changes to '{targetDbName}' on '{conn.ToSafeDisplayString()}' in {sw.ElapsedMilliseconds}ms (loaded table data preserved).",
                null,
                warnings,
                RequiresConfirmation: false,
                VersionCheck: versionCheck,
                NewServerLastSchemaUpdateUtc: GetServerModifiedUtc(afterSaveDb),
                NewServerCompatibilityLevel: afterSaveDb.CompatibilityLevel);
        });
    }

    private static string? ValidateOnPremisesStorageModes(TabularModel model, bool isPowerBi)
    {
        if (isPowerBi) return null;

        var effectiveModes = new HashSet<TabularStudio.Core.Model.ModeType>();
        foreach (var table in model.Tables)
        {
            if (table.CalculationGroup is not null) continue;
            foreach (var part in table.Partitions)
            {
                if (part.SourceType == TabularStudio.Core.Model.PartitionSourceType.Calculated) continue;
                var eff = part.Mode == TabularStudio.Core.Model.ModeType.Default ? model.DefaultMode : part.Mode;
                effectiveModes.Add(eff);
            }
        }

        bool hasImport = effectiveModes.Contains(TabularStudio.Core.Model.ModeType.Import);
        bool hasDirectQuery = effectiveModes.Contains(TabularStudio.Core.Model.ModeType.DirectQuery);
        bool hasDual = effectiveModes.Contains(TabularStudio.Core.Model.ModeType.Dual);

        if (hasDual || (hasImport && hasDirectQuery))
        {
            return "本地 SSAS (On-Premises) 不支持在同一数据库中混用 Import 与 DirectQuery/Dual（复合模型仅 Power BI / Fabric 支持）。"
                 + "当前模型存在混合存储模式，请在左侧选中模型根节点 → 右侧「属性 → 模型引擎与存储」一键将全部表统一为 DirectQuery 或 Import 后再同步/部署。";
        }
        return null;
    }

    private static void NormalizeOnPremisesDirectQueryModel(Microsoft.AnalysisServices.Tabular.Model tomModel, bool isPowerBi)
    {
        if (isPowerBi) return;
        var dataPartitions = tomModel.Tables.Cast<Table>()
            .Where(t => t.CalculationGroup is null)
            .SelectMany(t => t.Partitions.Cast<Partition>())
            .Where(p => p.Source is not CalculatedPartitionSource)
            .ToList();
        if (dataPartitions.Count == 0) return;

        bool allDirectQuery = dataPartitions.All(p =>
            p.Mode == Microsoft.AnalysisServices.Tabular.ModeType.DirectQuery ||
            (p.Mode == Microsoft.AnalysisServices.Tabular.ModeType.Default && tomModel.DefaultMode == Microsoft.AnalysisServices.Tabular.ModeType.DirectQuery));
        if (allDirectQuery)
        {
            tomModel.DefaultMode = Microsoft.AnalysisServices.Tabular.ModeType.DirectQuery;
            tomModel.DefaultDataView = DataViewType.Full;
            foreach (var p in dataPartitions)
            {
                p.Mode = Microsoft.AnalysisServices.Tabular.ModeType.DirectQuery;
                p.DataView = DataViewType.Full;
            }
        }
    }

    private static void SyncModelInPlace(Microsoft.AnalysisServices.Tabular.Model desired, Microsoft.AnalysisServices.Tabular.Model live)
    {
        // 1. Model-level metadata
        if (live.Description != desired.Description) live.Description = desired.Description;
        if (live.DiscourageImplicitMeasures != desired.DiscourageImplicitMeasures)
            live.DiscourageImplicitMeasures = desired.DiscourageImplicitMeasures;
        if (live.DefaultMode != desired.DefaultMode)
            live.DefaultMode = desired.DefaultMode;
        if (live.DefaultDataView != desired.DefaultDataView)
            live.DefaultDataView = desired.DefaultDataView;

        // 2. DataSources (add new, update existing, remove deleted)
        var desiredDsNames = new HashSet<string>(desired.DataSources.Cast<DataSource>().Select(d => d.Name), StringComparer.OrdinalIgnoreCase);
        foreach (var rem in live.DataSources.Cast<DataSource>().Where(d => !desiredDsNames.Contains(d.Name)).ToList())
            live.DataSources.Remove(rem);
        foreach (DataSource dds in desired.DataSources)
        {
            var lds = live.DataSources.Find(dds.Name);
            if (lds is null)
            {
                live.DataSources.Add(dds.Clone());
            }
            else if (lds is ProviderDataSource lp && dds is ProviderDataSource dp)
            {
                if (lp.ConnectionString != dp.ConnectionString) lp.ConnectionString = dp.ConnectionString;
                if (lp.Provider != dp.Provider) lp.Provider = dp.Provider;
                if (lp.ImpersonationMode != dp.ImpersonationMode) lp.ImpersonationMode = dp.ImpersonationMode;
                if (lp.Description != dp.Description) lp.Description = dp.Description;
            }
            else if (lds.GetType() == dds.GetType())
            {
                dds.CopyTo(lds);
            }
        }

        // 3. Remove deleted relationships BEFORE removing/modifying tables/columns
        static string RelKey(SingleColumnRelationship r) =>
            $"{r.FromTable?.Name}|{r.FromColumn?.Name}|{r.ToTable?.Name}|{r.ToColumn?.Name}".ToLowerInvariant();
        var desiredRelMap = desired.Relationships.OfType<SingleColumnRelationship>()
            .GroupBy(RelKey).ToDictionary(g => g.Key, g => g.First());
        foreach (var rem in live.Relationships.OfType<SingleColumnRelationship>().Where(lr => !desiredRelMap.ContainsKey(RelKey(lr))).ToList())
            live.Relationships.Remove(rem);

        // 4. Tables (remove deleted, add new, surgically update existing WITHOUT touching RowNumber system columns or unchanged partitions)
        var desiredTableNames = new HashSet<string>(desired.Tables.Cast<Table>().Select(t => t.Name), StringComparer.OrdinalIgnoreCase);
        foreach (var rem in live.Tables.Cast<Table>().Where(t => !desiredTableNames.Contains(t.Name)).ToList())
            live.Tables.Remove(rem);

        foreach (Table dt in desired.Tables)
        {
            var lt = live.Tables.Find(dt.Name);
            if (lt is null)
            {
                var clonedTable = dt.Clone();
                foreach (Partition cp in clonedTable.Partitions)
                {
                    if (cp.Source is QueryPartitionSource qps)
                    {
                        var origQps = dt.Partitions.Find(cp.Name)?.Source as QueryPartitionSource;
                        var dsName = origQps?.DataSource?.Name ?? qps.DataSource?.Name;
                        var resolvedDs = !string.IsNullOrEmpty(dsName)
                            ? live.DataSources.Find(dsName)
                            : live.DataSources.Cast<DataSource>().FirstOrDefault();
                        if (resolvedDs is not null)
                            qps.DataSource = resolvedDs;
                    }
                    if (cp.Mode is Microsoft.AnalysisServices.Tabular.ModeType.DirectQuery or Microsoft.AnalysisServices.Tabular.ModeType.Dual && cp.DataView != DataViewType.Full)
                        cp.DataView = DataViewType.Full;
                }
                live.Tables.Add(clonedTable);
                continue;
            }

            if (lt.Description != dt.Description) lt.Description = dt.Description;
            if (lt.IsHidden != dt.IsHidden) lt.IsHidden = dt.IsHidden;
            if (lt.IsPrivate != dt.IsPrivate) lt.IsPrivate = dt.IsPrivate;
            if (lt.DataCategory != dt.DataCategory) lt.DataCategory = dt.DataCategory;

            // 4a. User Columns only (NEVER modify or remove ColumnType.RowNumber system columns!)
            var desiredColNames = new HashSet<string>(
                dt.Columns.Cast<Column>()
                    .Where(c => c.Type != Microsoft.AnalysisServices.Tabular.ColumnType.RowNumber)
                    .Select(c => c.Name),
                StringComparer.OrdinalIgnoreCase);

            foreach (var rem in lt.Columns.Cast<Column>().Where(lc => lc.Type != Microsoft.AnalysisServices.Tabular.ColumnType.RowNumber && !desiredColNames.Contains(lc.Name)).ToList())
                lt.Columns.Remove(rem);

            foreach (Column dc in dt.Columns)
            {
                if (dc.Type == Microsoft.AnalysisServices.Tabular.ColumnType.RowNumber) continue;
                var lc = lt.Columns.Find(dc.Name);
                if (lc is null)
                {
                    var cloned = dc.Clone();
                    cloned.SortByColumn = null; // resolve after all columns exist
                    lt.Columns.Add(cloned);
                }
                else
                {
                    if (lc.DataType != dc.DataType) lc.DataType = dc.DataType;
                    if (lc.FormatString != dc.FormatString) lc.FormatString = dc.FormatString;
                    if (lc.DisplayFolder != dc.DisplayFolder) lc.DisplayFolder = dc.DisplayFolder;
                    if (lc.Description != dc.Description) lc.Description = dc.Description;
                    if (lc.DataCategory != dc.DataCategory) lc.DataCategory = dc.DataCategory;
                    if (lc.SummarizeBy != dc.SummarizeBy) lc.SummarizeBy = dc.SummarizeBy;
                    if (lc.IsHidden != dc.IsHidden) lc.IsHidden = dc.IsHidden;
                    if (lc.IsKey != dc.IsKey) lc.IsKey = dc.IsKey;
                    if (lc.IsAvailableInMDX != dc.IsAvailableInMDX) lc.IsAvailableInMDX = dc.IsAvailableInMDX;
                    if (lc is DataColumn ldc && dc is DataColumn ddc && ldc.SourceColumn != ddc.SourceColumn)
                        ldc.SourceColumn = ddc.SourceColumn;
                    if (lc is CalculatedColumn lcc && dc is CalculatedColumn dcc && lcc.Expression != dcc.Expression)
                        lcc.Expression = dcc.Expression;
                }
            }

            // Resolve SortByColumn references cleanly now that all columns exist
            foreach (Column dc in dt.Columns)
            {
                if (dc.Type == Microsoft.AnalysisServices.Tabular.ColumnType.RowNumber) continue;
                var lc = lt.Columns.Find(dc.Name);
                if (lc is null) continue;
                var desiredSortName = dc.SortByColumn?.Name;
                if (lc.SortByColumn?.Name != desiredSortName)
                    lc.SortByColumn = string.IsNullOrEmpty(desiredSortName) ? null : lt.Columns.Find(desiredSortName);
            }

            // 4b. Measures (full add / update / delete)
            var desiredMeasNames = new HashSet<string>(dt.Measures.Cast<Measure>().Select(m => m.Name), StringComparer.OrdinalIgnoreCase);
            foreach (var rem in lt.Measures.Cast<Measure>().Where(m => !desiredMeasNames.Contains(m.Name)).ToList())
                lt.Measures.Remove(rem);
            foreach (Measure dm in dt.Measures)
            {
                var lm = lt.Measures.Find(dm.Name);
                if (lm is null)
                {
                    lt.Measures.Add(dm.Clone());
                }
                else
                {
                    if (lm.Expression != dm.Expression) lm.Expression = dm.Expression;
                    if (lm.FormatString != dm.FormatString) lm.FormatString = dm.FormatString;
                    if (lm.DisplayFolder != dm.DisplayFolder) lm.DisplayFolder = dm.DisplayFolder;
                    if (lm.Description != dm.Description) lm.Description = dm.Description;
                    if (lm.IsHidden != dm.IsHidden) lm.IsHidden = dm.IsHidden;
                    if ((lm.FormatStringDefinition?.Expression ?? "") != (dm.FormatStringDefinition?.Expression ?? ""))
                    {
                        lm.FormatStringDefinition = dm.FormatStringDefinition is null
                            ? null
                            : new FormatStringDefinition { Expression = dm.FormatStringDefinition.Expression };
                    }
                    if ((lm.DetailRowsDefinition?.Expression ?? "") != (dm.DetailRowsDefinition?.Expression ?? ""))
                    {
                        lm.DetailRowsDefinition = dm.DetailRowsDefinition is null
                            ? null
                            : new DetailRowsDefinition { Expression = dm.DetailRowsDefinition.Expression };
                    }
                }
            }

            // 4c. Hierarchies (add / update / delete)
            var desiredHierNames = new HashSet<string>(dt.Hierarchies.Cast<Hierarchy>().Select(h => h.Name), StringComparer.OrdinalIgnoreCase);
            foreach (var rem in lt.Hierarchies.Cast<Hierarchy>().Where(h => !desiredHierNames.Contains(h.Name)).ToList())
                lt.Hierarchies.Remove(rem);
            foreach (Hierarchy dh in dt.Hierarchies)
            {
                var lh = lt.Hierarchies.Find(dh.Name);
                if (lh is null)
                {
                    var nh = new Hierarchy
                    {
                        Name = dh.Name,
                        Description = dh.Description,
                        DisplayFolder = dh.DisplayFolder,
                        IsHidden = dh.IsHidden
                    };
                    foreach (Level dl in dh.Levels)
                    {
                        var col = lt.Columns.Find(dl.Column?.Name);
                        if (col is not null)
                            nh.Levels.Add(new Level { Name = dl.Name, Ordinal = dl.Ordinal, Column = col });
                    }
                    lt.Hierarchies.Add(nh);
                }
                else
                {
                    if (lh.Description != dh.Description) lh.Description = dh.Description;
                    if (lh.DisplayFolder != dh.DisplayFolder) lh.DisplayFolder = dh.DisplayFolder;
                    if (lh.IsHidden != dh.IsHidden) lh.IsHidden = dh.IsHidden;
                }
            }

            // 4d. Calculation Group items (if calculation group)
            if (dt.CalculationGroup is not null && lt.CalculationGroup is not null)
            {
                if (lt.CalculationGroup.Precedence != dt.CalculationGroup.Precedence)
                    lt.CalculationGroup.Precedence = dt.CalculationGroup.Precedence;
                var desiredItemNames = new HashSet<string>(dt.CalculationGroup.CalculationItems.Cast<CalculationItem>().Select(ci => ci.Name), StringComparer.OrdinalIgnoreCase);
                foreach (var rem in lt.CalculationGroup.CalculationItems.Cast<CalculationItem>().Where(ci => !desiredItemNames.Contains(ci.Name)).ToList())
                    lt.CalculationGroup.CalculationItems.Remove(rem);
                foreach (CalculationItem dci in dt.CalculationGroup.CalculationItems)
                {
                    var lci = lt.CalculationGroup.CalculationItems.Find(dci.Name);
                    if (lci is null) lt.CalculationGroup.CalculationItems.Add(dci.Clone());
                    else
                    {
                        if (lci.Expression != dci.Expression) lci.Expression = dci.Expression;
                        if (lci.Ordinal != dci.Ordinal) lci.Ordinal = dci.Ordinal;
                        if (lci.Description != dci.Description) lci.Description = dci.Description;
                        if ((lci.FormatStringDefinition?.Expression ?? "") != (dci.FormatStringDefinition?.Expression ?? ""))
                        {
                            lci.FormatStringDefinition = dci.FormatStringDefinition is null
                                ? null
                                : new FormatStringDefinition { Expression = dci.FormatStringDefinition.Expression };
                        }
                    }
                }
            }

            // 4e. Partitions: ONLY add brand-new partitions or update expression when actually modified
            foreach (Partition dp in dt.Partitions)
            {
                var lp = lt.Partitions.Find(dp.Name);
                if (lp is null)
                {
                    var clonedP = dp.Clone();
                    if (clonedP.Source is QueryPartitionSource qps)
                    {
                        var dsName = (dp.Source as QueryPartitionSource)?.DataSource?.Name ?? qps.DataSource?.Name;
                        var resolvedDs = !string.IsNullOrEmpty(dsName)
                            ? live.DataSources.Find(dsName)
                            : live.DataSources.Cast<DataSource>().FirstOrDefault();
                        if (resolvedDs is not null)
                            qps.DataSource = resolvedDs;
                    }
                    if (clonedP.Mode is Microsoft.AnalysisServices.Tabular.ModeType.DirectQuery or Microsoft.AnalysisServices.Tabular.ModeType.Dual && clonedP.DataView != DataViewType.Full)
                        clonedP.DataView = DataViewType.Full;
                    lt.Partitions.Add(clonedP);
                }
                else
                {
                    if (lp.Mode != dp.Mode)
                        lp.Mode = dp.Mode;
                    if (lp.DataView != dp.DataView)
                        lp.DataView = dp.DataView;
                    if (lp.Source is QueryPartitionSource lq && dp.Source is QueryPartitionSource dq)
                    {
                        if (lq.Query != dq.Query) lq.Query = dq.Query;
                        if (dq.DataSource is not null && lq.DataSource?.Name != dq.DataSource.Name)
                            lq.DataSource = live.DataSources.Find(dq.DataSource.Name) ?? lq.DataSource;
                    }
                    else if (lp.Source is MPartitionSource lm && dp.Source is MPartitionSource dm && lm.Expression != dm.Expression)
                        lm.Expression = dm.Expression;
                    else if (lp.Source is CalculatedPartitionSource lc && dp.Source is CalculatedPartitionSource dc && lc.Expression != dc.Expression)
                        lc.Expression = dc.Expression;
                }
            }
        }

        // 5. Add/Update Relationships now that all tables & columns exist
        var liveRelMap = live.Relationships.OfType<SingleColumnRelationship>()
            .GroupBy(RelKey).ToDictionary(g => g.Key, g => g.First());
        foreach (var (key, dr) in desiredRelMap)
        {
            if (liveRelMap.TryGetValue(key, out var lr))
            {
                if (lr.IsActive != dr.IsActive) lr.IsActive = dr.IsActive;
                if (lr.CrossFilteringBehavior != dr.CrossFilteringBehavior) lr.CrossFilteringBehavior = dr.CrossFilteringBehavior;
                if (lr.SecurityFilteringBehavior != dr.SecurityFilteringBehavior) lr.SecurityFilteringBehavior = dr.SecurityFilteringBehavior;
                if (lr.FromCardinality != dr.FromCardinality) lr.FromCardinality = dr.FromCardinality;
                if (lr.ToCardinality != dr.ToCardinality) lr.ToCardinality = dr.ToCardinality;
                if (lr.RelyOnReferentialIntegrity != dr.RelyOnReferentialIntegrity) lr.RelyOnReferentialIntegrity = dr.RelyOnReferentialIntegrity;
            }
            else
            {
                var ft = live.Tables.Find(dr.FromTable?.Name);
                var tt = live.Tables.Find(dr.ToTable?.Name);
                var fc = ft?.Columns.Find(dr.FromColumn?.Name);
                var tc = tt?.Columns.Find(dr.ToColumn?.Name);
                if (fc is not null && tc is not null)
                {
                    live.Relationships.Add(new SingleColumnRelationship
                    {
                        Name = string.IsNullOrWhiteSpace(dr.Name) ? Guid.NewGuid().ToString() : dr.Name,
                        FromColumn = fc,
                        ToColumn = tc,
                        FromCardinality = dr.FromCardinality,
                        ToCardinality = dr.ToCardinality,
                        CrossFilteringBehavior = dr.CrossFilteringBehavior,
                        SecurityFilteringBehavior = dr.SecurityFilteringBehavior,
                        IsActive = dr.IsActive,
                        RelyOnReferentialIntegrity = dr.RelyOnReferentialIntegrity
                    });
                }
            }
        }

        // 6. Roles
        var desiredRoleNames = new HashSet<string>(desired.Roles.Cast<ModelRole>().Select(r => r.Name), StringComparer.OrdinalIgnoreCase);
        foreach (var rem in live.Roles.Cast<ModelRole>().Where(r => !desiredRoleNames.Contains(r.Name)).ToList())
            live.Roles.Remove(rem);
        foreach (ModelRole drole in desired.Roles)
        {
            var lrole = live.Roles.Find(drole.Name);
            if (lrole is null) live.Roles.Add(drole.Clone());
            else if (lrole.ModelPermission != drole.ModelPermission) lrole.ModelPermission = drole.ModelPermission;
        }
    }

    private static int? ParseMaxSupportedCompatibilityLevel(string? supported)
    {
        if (string.IsNullOrWhiteSpace(supported)) return 1600;
        var levels = supported.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => int.TryParse(s, out var v) ? v : 0)
            .Where(v => v >= 1200)
            .ToList();
        return levels.Count > 0 ? levels.Max() : 1600;
    }

    private static string NormalizeConnectionString(string input)
    {
        var trimmed = input.Trim();
        if (trimmed.Contains('=', StringComparison.Ordinal))
            return trimmed;
        return $"Provider=MSOLAP;Data Source={trimmed};";
    }
}
