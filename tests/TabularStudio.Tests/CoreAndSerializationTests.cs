using TabularStudio.Connectivity.Abstractions;
using TabularStudio.Core.Diff;
using TabularStudio.Core.Model;
using TabularStudio.Core.Samples;
using TabularStudio.Core.Serialization;
using TabularStudio.Core.TomBridge;
using TabularStudio.Core.Undo;
using TabularStudio.Server.Services;
using Xunit;

namespace TabularStudio.Tests;

public sealed class CoreAndSerializationTests
{
    [Fact]
    public void BimSerialization_RoundTrip_PreservesFullModelAndOfficialTomCompatibility()
    {
        var original = SampleModelFactory.CreateContosoRetailModel();
        var bim = BimSerializer.Serialize(original);
        var loaded = BimSerializer.Deserialize(bim);

        Assert.Equal(original.DatabaseName, loaded.DatabaseName);
        Assert.Equal(original.CompatibilityLevel, loaded.CompatibilityLevel);
        Assert.Equal(original.Tables.Count, loaded.Tables.Count);
        Assert.Equal(original.AllMeasures.Count(), loaded.AllMeasures.Count());
        Assert.Equal(original.Relationships.Count, loaded.Relationships.Count);
        Assert.Equal(original.Roles.Count, loaded.Roles.Count);
        Assert.Equal(original.Perspectives.Count, loaded.Perspectives.Count);
        Assert.Equal(original.Functions.Count, loaded.Functions.Count);
        Assert.Contains(loaded.Tables, t => t.IsCalculationGroup && t.CalculationGroup!.CalculationItems.Count == 5);

        // Verify Microsoft's official TOM JsonSerializer accepts our generated .bim!
        var tmsl = OfficialTomBridge.GenerateCreateOrReplaceTmsl(loaded, "ContosoTestDb");
        Assert.Contains("\"createOrReplace\"", tmsl);
        Assert.Contains("ContosoTestDb", tmsl);
    }

    [Fact]
    public void TmdlSerialization_RoundTrip_PreservesTablesMeasuresFunctionsAndRelationships()
    {
        var original = SampleModelFactory.CreateContosoRetailModel();
        var tempDir = Path.Combine(Path.GetTempPath(), "TabularStudioTests_" + Guid.NewGuid().ToString("N"));
        try
        {
            TmdlSerializer.SaveToTmdlFolder(original, tempDir);
            Assert.True(File.Exists(Path.Combine(tempDir, "database.tmdl")));
            Assert.True(File.Exists(Path.Combine(tempDir, "model.tmdl")));
            Assert.True(File.Exists(Path.Combine(tempDir, "relationships.tmdl")));
            Assert.True(File.Exists(Path.Combine(tempDir, "tables", "Sales.tmdl")));
            Assert.True(File.Exists(Path.Combine(tempDir, "functions", "Contoso.Math.SafeGrowth.tmdl")));

            var reloaded = TmdlSerializer.LoadFromPath(tempDir);
            Assert.Equal(original.DatabaseName, reloaded.DatabaseName);
            Assert.Equal(original.Tables.Count, reloaded.Tables.Count);
            Assert.Equal(original.Relationships.Count, reloaded.Relationships.Count);
            Assert.Equal(original.Functions.Count, reloaded.Functions.Count);
            Assert.NotNull(reloaded.GetTable("Sales")?.Measures.FirstOrDefault(m => m.Name == "Margin %"));
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void UndoManager_And_ModelDiff_TrackAtomicChangesAndReversal()
    {
        var model = SampleModelFactory.CreateContosoRetailModel();
        var undo = new UndoManager();
        var beforeSnap = UndoManager.CaptureSnapshot(model);
        var beforeCopy = UndoManager.RestoreSnapshot(beforeSnap);

        var sales = model.GetTable("Sales")!;
        sales.AddMeasure("Test KPI", "SUM(Sales[Quantity])", "Test", "#,0");
        sales.Measures.First(m => m.Name == "Gross Margin").Description = "Updated description";
        undo.RecordChange("Add Test KPI & Update Description", beforeSnap, model);

        var diff = ModelDiffEngine.Compare(beforeCopy, model);
        Assert.True(diff.HasChanges);
        Assert.Equal(1, diff.AddedCount);
        Assert.Contains(diff.Changes, c => c.Action == DiffAction.Added && c.ObjectPath.EndsWith("Test KPI"));
        Assert.Contains(diff.Changes, c => c.Action == DiffAction.Modified && c.PropertyName == "Description");

        Assert.True(undo.CanUndo);
        var undone = undo.Undo()!;
        Assert.Null(undone.GetTable("Sales")!.Measures.FirstOrDefault(m => m.Name == "Test KPI"));
        Assert.True(undo.CanRedo);

        var redone = undo.Redo()!;
        Assert.NotNull(redone.GetTable("Sales")!.Measures.FirstOrDefault(m => m.Name == "Test KPI"));
    }

    [Fact]
    public void AsConnectionInfo_BuildsSafeStringsAndParsesWindowsAccountsCorrectly()
    {
        // 1. Remote WindowsCredentials mode — uses Integrated Security=SSPI under impersonated token, never exposes password
        var winConn = AsConnectionInfo.FromInput("192.168.10.25", "WindowsCredentials", @"CORP\bi_admin", "SuperSecret!123");
        Assert.Equal(AsAuthMode.WindowsCredentials, winConn.AuthMode);
        Assert.False(winConn.IsLocalTarget);
        var builtWin = winConn.BuildConnectionString("SalesModel");
        Assert.Contains("Data Source=192.168.10.25", builtWin);
        Assert.Contains("Integrated Security=SSPI", builtWin);
        Assert.Contains("Initial Catalog=SalesModel", builtWin);
        Assert.DoesNotContain("SuperSecret!123", builtWin);

        var safeWin = winConn.ToSafeDisplayString();
        Assert.Equal(@"192.168.10.25 (Windows: CORP\bi_admin)", safeWin);
        Assert.DoesNotContain("SuperSecret!123", safeWin);

        // 2. HTTP / Cloud UsernamePassword mode — embeds credentials only in BuildConnectionString, never in safe display
        var cloudConn = AsConnectionInfo.FromInput("https://bi.corp.local/olap/msmdpump.dll", "UsernamePassword", "analyst@corp.com", "P@ss;word");
        Assert.Equal(AsAuthMode.UsernamePassword, cloudConn.AuthMode);
        var builtCloud = cloudConn.BuildConnectionString("FinanceDb");
        Assert.Contains("User ID=analyst@corp.com", builtCloud);
        Assert.Contains("Password=\"P@ss;word\"", builtCloud);
        Assert.DoesNotContain("P@ss;word", cloudConn.ToSafeDisplayString());

        // 3. Raw ConnectionString masks Password/Pwd
        var rawConn = AsConnectionInfo.FromInput("Provider=MSOLAP;Data Source=srv01;User ID=u1;Password=TopSecret99;Initial Catalog=DB1;");
        Assert.Equal(AsAuthMode.ConnectionString, rawConn.AuthMode);
        Assert.DoesNotContain("TopSecret99", rawConn.ToSafeDisplayString());
        Assert.Contains("Password=***", rawConn.ToSafeDisplayString());

        // 4. ParseWindowsAccount handles DOMAIN\User, UPN, local plain user, and remote workgroup plain user
        var (d1, u1) = AsConnectionCredentials.ParseWindowsAccount(@"CONTOSO\alice", "192.168.1.50", false);
        Assert.Equal("CONTOSO", d1);
        Assert.Equal("alice", u1);

        var (d2, u2) = AsConnectionCredentials.ParseWindowsAccount("alice@contoso.com", "192.168.1.50", false);
        Assert.Null(d2);
        Assert.Equal("alice@contoso.com", u2);

        var (d3, u3) = AsConnectionCredentials.ParseWindowsAccount("Administrator", "localhost", true);
        Assert.Equal(".", d3);
        Assert.Equal("Administrator", u3);

        var (d4, u4) = AsConnectionCredentials.ParseWindowsAccount("Administrator", "10.0.0.8\\TABULAR", false);
        Assert.Equal("10.0.0.8", d4);
        Assert.Equal("Administrator", u4);

        // 5. Missing credentials throw ArgumentException
        Assert.Throws<ArgumentException>(() =>
            AsConnectionCredentials.RunWithCredentials(new AsConnectionInfo("10.0.0.8", AsAuthMode.WindowsCredentials, "", "pwd"), () => 1));
        Assert.Throws<ArgumentException>(() =>
            AsConnectionCredentials.RunWithCredentials(new AsConnectionInfo("10.0.0.8", AsAuthMode.WindowsCredentials, "admin", ""), () => 1));

        // 6. Local WindowsCredentials with invalid password fails immediately with UnauthorizedAccessException & never leaks password
        if (OperatingSystem.IsWindows())
        {
            var badLocal = AsConnectionInfo.FromInput("localhost", "WindowsCredentials", "__NonExistentTabularUser__", "WrongSecretPwd999");
            Assert.True(badLocal.IsLocalTarget);
            var ex = Assert.Throws<UnauthorizedAccessException>(() =>
                AsConnectionCredentials.RunWithCredentials(badLocal, () => 42));
            Assert.DoesNotContain("WrongSecretPwd999", ex.Message);
        }
    }

    [Fact]
    public void SourceImportMatcher_DetectsDirectAndRenamedPartitionDuplicatesWithoutFalsePositives()
    {
        var model = new TabularModel { Name = "ImportDupTest", DatabaseName = "ImportDupTest" };
        model.DataSources.Add(new TabularDataSource
        {
            Name = "SqlMain",
            Type = "provider",
            Provider = "System.Data.SqlClient",
            ConnectionString = "Data Source=localhost;Initial Catalog=SalesDW;Integrated Security=True;"
        });
        model.DataSources.Add(new TabularDataSource
        {
            Name = "SqlOther",
            Type = "provider",
            Provider = "System.Data.SqlClient",
            ConnectionString = "Data Source=localhost;Initial Catalog=OtherDW;Integrated Security=True;"
        });

        // 1. Direct name match
        var fact = model.AddTable("FactSales");
        fact.AddPartition("FactSales", PartitionSourceType.Query,
            "SELECT s.* FROM [dbo].[FactSales] s INNER JOIN [dbo].[DimUnimported] u ON s.Key = u.Key",
            ModeType.Import, "SqlMain");

        // 2. Renamed table backed by SQL Query partition (e.g. Chinese display name in SSAS)
        var renamedDim = model.AddTable("商品维表");
        renamedDim.AddPartition("p1", PartitionSourceType.Query,
            "-- load product table\r\nSELECT [ProductKey], [ProductName] FROM [dbo].[DimProduct] WITH (NOLOCK)",
            ModeType.Import, "SqlMain");

        // 3. Renamed view backed by Power Query M partition
        var renamedView = model.AddTable("销售汇总视图");
        renamedView.AddPartition("p_view", PartitionSourceType.M,
            "let Source = Sql.Database(\"localhost\", \"SalesDW\"), Data = Source{[Schema=\"dbo\", Item=\"v_sales_summary\"]}[Data] in Data",
            ModeType.Import);

        // 4. Table from a different database with renamed display name
        var otherDbTbl = model.AddTable("其他库订单");
        otherDbTbl.AddPartition("p_other", PartitionSourceType.Query,
            "SELECT * FROM [dbo].[DimStore]", ModeType.Import, "SqlOther");

        // Direct match (case-insensitive)
        Assert.Equal("FactSales", SourceImportMatcher.FindExistingTable(model, "dbo", "factsales", "SalesDW")?.Name);

        // Renamed SQL partition table match
        Assert.Equal("商品维表", SourceImportMatcher.FindExistingTable(model, "dbo", "DimProduct", "SalesDW")?.Name);

        // Renamed M partition view match
        Assert.Equal("销售汇总视图", SourceImportMatcher.FindExistingTable(model, "dbo", "v_sales_summary", "SalesDW")?.Name);

        // Joined table in SQL query must NOT be falsely treated as already imported
        Assert.Null(SourceImportMatcher.FindExistingTable(model, "dbo", "DimUnimported", "SalesDW"));

        // Different database partition does NOT collide with SalesDW
        Assert.Null(SourceImportMatcher.FindExistingTable(model, "dbo", "DimStore", "SalesDW"));
        // Same database DOES match
        Assert.Equal("其他库订单", SourceImportMatcher.FindExistingTable(model, "dbo", "DimStore", "OtherDW")?.Name);

        // Brand-new table returns null
        Assert.Null(SourceImportMatcher.FindExistingTable(model, "dbo", "DimBrandNew", "SalesDW"));
    }

    [Fact]
    public void AppUpdateService_SemVerComparisonAndSha256Parsing_WorkAccurately()
    {
        Assert.Equal("1.0.1", AppUpdateService.NormalizeVersion("v1.0.1+abcdef123"));
        Assert.Equal("1.2.0-rc.1", AppUpdateService.NormalizeVersion("V1.2.0-rc.1"));

        Assert.True(AppUpdateService.CompareVersions("v1.0.2", "v1.0.1") > 0);
        Assert.True(AppUpdateService.CompareVersions("v1.10.0", "v1.2.0") > 0);
        Assert.True(AppUpdateService.CompareVersions("v2.0.0", "v1.9.9") > 0);
        Assert.Equal(0, AppUpdateService.CompareVersions("v1.0.1", "1.0.1+build42"));
        Assert.True(AppUpdateService.CompareVersions("1.1.0", "1.1.0-rc.1") > 0);
        Assert.True(AppUpdateService.CompareVersions("1.1.0-rc.2", "1.1.0-rc.1") > 0);
        Assert.True(AppUpdateService.CompareVersions("1.0.0", "1.0.1") < 0);

        const string sums = """
            aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa  TabularStudio-v1.0.0-win-x64-portable.zip
            3d7206d0ee4165f4ce9cec12949c6c477187e409c24fbcd5418f59e77186fe03  TabularStudio-v1.0.1-win-x64-portable.zip
            """;
        var matched = AppUpdateService.ParseSha256ForAsset(sums, "TabularStudio-v1.0.1-win-x64-portable.zip");
        Assert.Equal("3d7206d0ee4165f4ce9cec12949c6c477187e409c24fbcd5418f59e77186fe03", matched);

        var singleHash = AppUpdateService.ParseSha256ForAsset("ABCDEF0123456789abcdef0123456789ABCDEF0123456789abcdef0123456789", "any.zip");
        Assert.Equal("abcdef0123456789abcdef0123456789abcdef0123456789abcdef0123456789", singleHash);
    }

    [Fact]
    public void StandaloneUpdaterExe_ReplacesPortableFilesAndCleansStaleAssets()
    {
        if (!OperatingSystem.IsWindows()) return;

        // Locate built TabularStudio.Updater.exe in repo (Debug or Release)
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        string? repoRoot = null;
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "TabularStudio.slnx")))
            {
                repoRoot = dir.FullName;
                break;
            }
            dir = dir.Parent;
        }
        Assert.NotNull(repoRoot);

        var debugExe = Path.Combine(repoRoot!, "src", "TabularStudio.Updater", "bin", "Debug", "net48", "TabularStudio.Updater.exe");
        var releaseExe = Path.Combine(repoRoot!, "src", "TabularStudio.Updater", "bin", "Release", "net48", "TabularStudio.Updater.exe");
        var updaterExe = File.Exists(releaseExe) ? releaseExe : debugExe;
        if (!File.Exists(updaterExe))
        {
            var updaterProj = Path.Combine(repoRoot!, "src", "TabularStudio.Updater", "TabularStudio.Updater.csproj");
            var buildPsi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = "dotnet",
                Arguments = $"build \"{updaterProj}\" -c Release --nologo",
                WorkingDirectory = repoRoot!,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var buildProc = System.Diagnostics.Process.Start(buildPsi)!;
            Assert.True(buildProc.WaitForExit(60000), "Building TabularStudio.Updater timed out.");
            Assert.Equal(0, buildProc.ExitCode);
            updaterExe = releaseExe;
        }
        Assert.True(File.Exists(updaterExe), $"Expected standalone updater at '{debugExe}' or '{releaseExe}'");

        var sandbox = Path.Combine(Path.GetTempPath(), "TabularStudioUpdaterTest_" + Guid.NewGuid().ToString("N"));
        var targetDir = Path.Combine(sandbox, "app");
        var updateDir = Path.Combine(targetDir, ".update");
        var runnerDir = Path.Combine(updateDir, "runner");
        var stagingDir = Path.Combine(updateDir, "v1.1.0", "staging");
        var logFile = Path.Combine(updateDir, "last-update.log");

        try
        {
            // Seed mock existing portable installation (v1.0.1)
            Directory.CreateDirectory(Path.Combine(targetDir, "wwwroot", "assets"));
            File.WriteAllText(Path.Combine(targetDir, "TabularStudio.exe"), "OLD_EXE_1.0.1");
            File.WriteAllText(Path.Combine(targetDir, "TabularStudio.Server.dll"), "OLD_DLL_1.0.1");
            File.WriteAllText(Path.Combine(targetDir, "wwwroot", "index.html"), "OLD_INDEX");
            File.WriteAllText(Path.Combine(targetDir, "wwwroot", "assets", "index-OLDHASH.js"), "OLD_BUNDLE");
            File.WriteAllText(Path.Combine(targetDir, "user-custom-note.txt"), "KEEP_ME");

            // Seed mock extracted new version (v1.1.0)
            Directory.CreateDirectory(Path.Combine(stagingDir, "wwwroot", "assets"));
            File.WriteAllText(Path.Combine(stagingDir, "TabularStudio.exe"), "NEW_EXE_1.1.0");
            File.WriteAllText(Path.Combine(stagingDir, "TabularStudio.Server.dll"), "NEW_DLL_1.1.0");
            File.WriteAllText(Path.Combine(stagingDir, "wwwroot", "index.html"), "NEW_INDEX");
            File.WriteAllText(Path.Combine(stagingDir, "wwwroot", "assets", "index-NEWHASH.js"), "NEW_BUNDLE");

            // Copy standalone updater into .update\runner\ exactly as AppUpdateService does
            Directory.CreateDirectory(runnerDir);
            var runnerExe = Path.Combine(runnerDir, "TabularStudio.Updater.exe");
            File.Copy(updaterExe, runnerExe, overwrite: true);

            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = runnerExe,
                Arguments = $"--source \"{stagingDir}\" --target \"{targetDir}\" --exe \"TabularStudio.exe\" --version \"1.1.0\" --log \"{logFile}\" --headless --no-relaunch",
                WorkingDirectory = runnerDir,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = System.Diagnostics.Process.Start(psi)!;
            Assert.True(proc.WaitForExit(15000), "Updater process timed out.");
            Assert.Equal(0, proc.ExitCode);

            // Assert new files replaced old files cleanly
            Assert.Equal("NEW_EXE_1.1.0", File.ReadAllText(Path.Combine(targetDir, "TabularStudio.exe")));
            Assert.Equal("NEW_DLL_1.1.0", File.ReadAllText(Path.Combine(targetDir, "TabularStudio.Server.dll")));
            Assert.Equal("NEW_INDEX", File.ReadAllText(Path.Combine(targetDir, "wwwroot", "index.html")));
            Assert.True(File.Exists(Path.Combine(targetDir, "wwwroot", "assets", "index-NEWHASH.js")));

            // Assert obsolete hashed JS bundle was removed while user custom files remain intact
            Assert.False(File.Exists(Path.Combine(targetDir, "wwwroot", "assets", "index-OLDHASH.js")));
            Assert.Equal("KEEP_ME", File.ReadAllText(Path.Combine(targetDir, "user-custom-note.txt")));

            // Assert completion marker and log were written
            Assert.True(File.Exists(Path.Combine(updateDir, "update-completed.txt")));
            Assert.True(File.Exists(logFile));
            Assert.Contains("finished successfully", File.ReadAllText(logFile));
        }
        finally
        {
            try { if (Directory.Exists(sandbox)) Directory.Delete(sandbox, true); } catch { }
        }
    }

    [Fact]
    public void WorkspaceSession_SyncsServerBaselineAndPreservesItAcrossUndoRedo()
    {
        var session = new WorkspaceSession();
        var t1 = new DateTime(2026, 12, 28, 6, 0, 0, DateTimeKind.Utc);
        var t2 = new DateTime(2026, 12, 28, 6, 5, 0, DateTimeKind.Utc);
        var t3 = new DateTime(2026, 12, 28, 6, 6, 0, DateTimeKind.Utc);

        // Simulate connecting/deploying a CL 1702 sample model to an SSAS 1600 server
        session.SetConnectedServer(AsConnectionInfo.FromInput("localhost"), "DemoDb");
        session.UpdateServerBaseline(t1, 1600, syncModelCompatibilityLevel: true);

        Assert.Equal(t1, session.GetCurrentModel().ServerLastSchemaUpdateUtc);
        Assert.Equal(1600, session.GetCurrentModel().ServerCompatibilityLevel);
        Assert.Equal(1600, session.GetCurrentModel().CompatibilityLevel);
        Assert.Equal(ModelSourceType.Database, session.GetCurrentModel().SourceType);

        // User edits a measure
        session.Mutate("Edit measure", m => m.GetTable("Sales")!.AddMeasure("TempCheck", "1"));

        // Deploy & subsequent auto-refresh advance server timestamps (t2 -> t3)
        long vBefore = session.Version;
        session.UpdateServerBaseline(t2, 1600, syncModelCompatibilityLevel: true);
        Assert.True(session.Version > vBefore);
        session.UpdateServerBaseline(t3, 1600);
        Assert.Equal(t3, session.GetCurrentModel().ServerLastSchemaUpdateUtc);

        // Undoing or redoing must NEVER rewind the server timestamp baseline back to t1
        Assert.True(session.Undo());
        Assert.Equal(t3, session.GetCurrentModel().ServerLastSchemaUpdateUtc);
        Assert.Equal(1600, session.GetCurrentModel().ServerCompatibilityLevel);
        Assert.Equal("DemoDb", session.GetCurrentModel().DatabaseName);

        Assert.True(session.Redo());
        Assert.Equal(t3, session.GetCurrentModel().ServerLastSchemaUpdateUtc);
        Assert.Equal(1600, session.GetCurrentModel().ServerCompatibilityLevel);
    }
}
