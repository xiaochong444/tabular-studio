using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using TabularStudio.AI.Governance;
using TabularStudio.AI.KnowledgeBase;
using TabularStudio.Bpa.Optimizer;
using TabularStudio.Bpa.VertiPaq;
using TabularStudio.Connectivity.Abstractions;
using TabularStudio.Connectivity.AnalysisServices;
using TabularStudio.Connectivity.Pivot;
using TabularStudio.Connectivity.Refresh;
using TabularStudio.Core.Model;
using TabularStudio.Core.Samples;
using TabularStudio.Dax.Debugger;
using Xunit;

namespace TabularStudio.Tests;

public sealed class Phase2ComprehensiveTests : IClassFixture<WebApplicationFactory<TabularStudio.Server.Program>>
{
    private readonly WebApplicationFactory<TabularStudio.Server.Program> _factory;

    public Phase2ComprehensiveTests(WebApplicationFactory<TabularStudio.Server.Program> factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task DaxDebugger_BuildsCallTree_StepsThroughNodes_TogglesFilters_AndEvaluatesWatches()
    {
        var model = SampleModelFactory.CreateContosoRetailModel();
        var dbg = new DaxDebuggerService();
        var yoy = model.AllMeasures.First(m => m.Name == "YoY Growth %");

        var state = await dbg.StartModelSessionAsync(yoy.Expression, model);
        Assert.NotNull(state.CallTree);
        Assert.NotEmpty(state.CallTree.Children);
        Assert.Contains(state.CallTree.Children, c => c.Label.StartsWith("VAR CurrentSales"));
        Assert.NotEmpty(state.Locals);

        var initialVal = state.CallTree.Children.First(c => c.Label == "VAR CurrentSales").EvaluatedValue;
        var stepped = await dbg.StepIntoAsync(state.SessionId);
        Assert.NotEqual(state.CurrentNodeId, stepped.CurrentNodeId);

        // Toggle filter off -> value must recalculate cleanly!
        var firstFilter = state.Context.FilterContext.First(f => f.IsEnabled);
        var toggled = await dbg.ToggleFilterAsync(state.SessionId, firstFilter.Id, false);
        var updatedVal = toggled.CallTree.Children.First(c => c.Label == "VAR CurrentSales").EvaluatedValue;
        Assert.NotEqual(initialVal, updatedVal);

        // Evaluate watch expression
        var watched = await dbg.EvaluateWatchAsync(state.SessionId, "[Sales Amount] - [Total Cost]");
        Assert.True(watched.Watches.ContainsKey("[Sales Amount] - [Total Cost]"));
    }

    [Fact]
    public void LocalDaxOptimizer_DetectsRealAntiPatternsAndProvidesSuggestions()
    {
        var model = SampleModelFactory.CreateContosoRetailModel();
        var report = DaxPerformanceOptimizerService.AnalyzeModel(model);

        Assert.InRange(report.HealthScore, 15, 100);
        Assert.True(report.TotalMeasuresAnalyzed >= 10);
        Assert.True(report.TotalCalcItemsAnalyzed >= 5);
        Assert.True(report.TotalRlsAnalyzed >= 1);
        // Contoso intentionally has duplicate CALCULATE in YoY % calc item, blank->0 in Margin %, unused VAR in YoY Growth %
        Assert.Contains(report.Issues, i => i.RuleCode == "OPT005");
        Assert.Contains(report.Issues, i => i.RuleCode == "OPT007" && i.SuggestedExpression is not null);
        Assert.Contains(report.Issues, i => i.RuleCode == "OPT012" && i.SuggestedExpression is not null);
    }

    [Fact]
    public async Task PivotGrid_GeneratesSummarizeColumnsDax_SimulatesOlap_AndExportsValidXlsxAndCsv()
    {
        var model = SampleModelFactory.CreateContosoRetailModel();
        var svc = new PivotGridService(new AnalysisServicesQueryService());

        var req = new PivotQueryRequest(
            Rows: [new PivotFieldRef("Product", "Category"), new PivotFieldRef("Date", "Year")],
            Columns: [],
            Measures: ["Sales Amount", "Gross Margin", "Margin %"]);

        var result = await svc.ExecuteAsync(model, req, connectedServer: null);
        Assert.Contains("SUMMARIZECOLUMNS(", result.GeneratedDax);
        Assert.Equal(5, result.Headers.Count);
        Assert.Equal(15, result.DataRows.Count); // 5 categories * 3 years
        Assert.Equal("Grand Total", result.GrandTotalRow[0]);

        // Verify valid OpenXML .xlsx ZIP structure
        var xlsx = TabularDataExporter.ExportXlsx("PivotSheet", result.Headers, result.DataRows);
        Assert.True(xlsx.Length > 500);
        using (var zip = new ZipArchive(new MemoryStream(xlsx), ZipArchiveMode.Read))
        {
            Assert.NotNull(zip.GetEntry("[Content_Types].xml"));
            Assert.NotNull(zip.GetEntry("xl/workbook.xml"));
            Assert.NotNull(zip.GetEntry("xl/worksheets/sheet1.xml"));
        }

        // Verify CSV output
        var csv = Encoding.UTF8.GetString(TabularDataExporter.ExportCsv(result.Headers, result.DataRows));
        Assert.Contains("Sales Amount", csv);
        Assert.Contains("Audio", csv);
    }

    [Fact]
    public void VpaxObfuscator_ExportsValidVpaxAndObfuscatedOvpaxRoundTrip()
    {
        var model = SampleModelFactory.CreateContosoRetailModel();
        var obf = VpaxObfuscatorService.ExportModelVpax(model, obfuscate: true);

        Assert.True(obf.IsObfuscated);
        Assert.EndsWith(".ovpax", obf.FileName);
        Assert.NotNull(obf.ObfuscationDictionaryJson);
        Assert.Contains("Table_001", obf.ObfuscationDictionaryJson);

        var tempFile = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".ovpax");
        try
        {
            File.WriteAllBytes(tempFile, obf.ArchiveBytes);
            var parsed = VertiPaqAnalyzerService.LoadFromVpax(tempFile);
            Assert.Equal("VPAX", parsed.Source);
            Assert.Equal(model.Tables.Count, parsed.TableCount);
            Assert.All(parsed.Tables, t => Assert.StartsWith("Table_", t.TableName));
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public void SchemaCompare_DetectsDriftAndAppliesSyncCleanly()
    {
        var model = SampleModelFactory.CreateContosoRetailModel();
        var sales = model.GetTable("Sales")!;
        var upstream = new SourceObjectSchema("dbo", "FactSales", "Table",
        [
            new SourceColumnSchema("OrderNumber", "nvarchar", DataType.String, false),
            new SourceColumnSchema("OrderDate", "datetime2", DataType.DateTime, false),
            new SourceColumnSchema("ProductKey", "bigint", DataType.Int64, false),
            new SourceColumnSchema("CustomerKey", "bigint", DataType.Int64, false),
            new SourceColumnSchema("StoreKey", "bigint", DataType.Int64, false),
            new SourceColumnSchema("Quantity", "bigint", DataType.Int64, false),
            new SourceColumnSchema("UnitPrice", "money", DataType.Decimal, false),
            new SourceColumnSchema("UnitCost", "money", DataType.Decimal, false),
            new SourceColumnSchema("ChannelCode", "nvarchar", DataType.String, true)
        ]);

        var cmp = AdvancedRefreshAndSchemaService.CompareTableSchema(sales, upstream);
        Assert.True(cmp.HasDrift);
        Assert.Contains(cmp.Drifts, d => d.DriftKind == "AddedColumn" && d.ColumnName == "ChannelCode");

        int applied = AdvancedRefreshAndSchemaService.ApplySchemaSync(sales, cmp.Drifts);
        Assert.Equal(1, applied);
        Assert.Contains(sales.Columns, c => c.Name == "ChannelCode");
    }

    [Fact]
    public void SqliteFts5KnowledgeBase_And_AdmxEnterprisePolicyGenerator_WorkEndToEnd()
    {
        var tempDb = Path.Combine(Path.GetTempPath(), $"ts_kb_{Guid.NewGuid():N}.sqlite");
        try
        {
            var kb = new KnowledgeBaseService(tempDb);
            var hits = kb.Search("DIVIDE BLANK performance");
            Assert.NotEmpty(hits);
            Assert.Contains(hits, h => h.Id == "dax-divide-best-practice");

            var art = kb.GetArticle("tmdl-source-control");
            Assert.NotNull(art);
            Assert.Contains("TMDL", art!.Title);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (File.Exists(tempDb)) File.Delete(tempDb);
        }

        var admx = EnterprisePolicyService.GenerateAdmxTemplate();
        var adml = EnterprisePolicyService.GenerateAdmlTemplate();
        Assert.Contains("BlockUnsafeScripts", admx);
        Assert.Contains("RequireMcpAccessToken", admx);
        Assert.Contains("TabularStudio Enterprise Policies", adml);
    }

    [Fact]
    public async Task Phase2_HttpEndpoints_AllRespondSuccessfully()
    {
        var client = _factory.CreateClient();

        // Debugger Start
        var dbgResp = await client.PostAsync("/api/debugger/start",
            new StringContent(JsonSerializer.Serialize(new { measureName = "Margin %" }), Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, dbgResp.StatusCode);

        // Optimizer Analyze
        var optJson = await client.GetStringAsync("/api/optimizer/analyze");
        Assert.Contains("healthScore", optJson);

        // Pivot Grid XLSX binary download
        var pivotPayload = JsonSerializer.Serialize(new
        {
            rows = new[] { new { tableName = "Product", columnName = "Category" } },
            columns = Array.Empty<object>(),
            measures = new[] { "Sales Amount" }
        });
        var xlsxResp = await client.PostAsync("/api/pivot/export/xlsx", new StringContent(pivotPayload, Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, xlsxResp.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", xlsxResp.Content.Headers.ContentType?.MediaType);

        // Obfuscated VPAX export
        var ovpaxResp = await client.GetAsync("/api/vpax/export?obfuscate=true");
        Assert.Equal(HttpStatusCode.OK, ovpaxResp.StatusCode);

        // SQLite FTS5 Knowledge Base Search
        var kbJson = await client.GetStringAsync("/api/kb/search?q=TMDL");
        Assert.Contains("tmdl-source-control", kbJson);

        // ADMX Enterprise Policy Template
        var admxXml = await client.GetStringAsync("/api/governance/admx");
        Assert.Contains("BlockUnsafeScripts", admxXml);

        // Refresh Override Profiles
        var refJson = await client.GetStringAsync("/api/advanced/refresh-profiles");
        Assert.Contains("Fast Dev Sample", refJson);

        // Bilingual AI Chat (zh-CN vs en-US)
        var zhResp = await client.PostAsync("/api/ai/chat",
            new StringContent(JsonSerializer.Serialize(new { message = "模型概览", locale = "zh-CN" }), Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, zhResp.StatusCode);
        var zhBody = await zhResp.Content.ReadAsStringAsync();
        Assert.Contains("当前语义模型概览", zhBody);

        var enResp = await client.PostAsync("/api/ai/chat",
            new StringContent(JsonSerializer.Serialize(new { message = "Model overview", locale = "en-US" }), Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, enResp.StatusCode);
        var enBody = await enResp.Content.ReadAsStringAsync();
        Assert.Contains("Semantic Model Overview", enBody);
    }

    [Fact]
    public async Task AllTomObjectProperties_And_DataSourceCrud_WorkEndToEnd()
    {
        var client = _factory.CreateClient();

        // Reset to clean sample model
        var resetResp = await client.PostAsync("/api/model/sample", null);
        Assert.Equal(HttpStatusCode.OK, resetResp.StatusCode);

        // 1. Add a DataSource and edit all its properties
        var createDsResp = await client.PostAsync("/api/model/datasource",
            new StringContent(JsonSerializer.Serialize(new { name = "DW_Test_Source", type = "provider", provider = "System.Data.SqlClient" }), Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, createDsResp.StatusCode);
        using var createDoc = JsonDocument.Parse(await createDsResp.Content.ReadAsStringAsync());
        var dsId = createDoc.RootElement.GetProperty("created").GetProperty("id").GetString()!;
        Assert.False(string.IsNullOrWhiteSpace(dsId));

        var updDsResp = await client.PutAsync($"/api/model/object/{dsId}",
            new StringContent(JsonSerializer.Serialize(new Dictionary<string, object?>
            {
                ["connectionString"] = "Data Source=localhost;Initial Catalog=SalesDW;Integrated Security=True;",
                ["impersonationMode"] = "impersonateServiceAccount",
                ["description"] = "Warehouse SQL connection"
            }), Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, updDsResp.StatusCode);
        var updDsBody = await updDsResp.Content.ReadAsStringAsync();
        Assert.Contains("SalesDW", updDsBody);
        Assert.Contains("impersonateServiceAccount", updDsBody);

        // Parse sample workspace objects to test Table, Column, Measure, Partition, Relationship updates
        using var wsDoc = JsonDocument.Parse(updDsBody);
        var modelEl = wsDoc.RootElement.GetProperty("model");
        var dateTable = modelEl.GetProperty("tables").EnumerateArray().First(t => t.GetProperty("name").GetString() == "Date");
        var tableId = dateTable.GetProperty("id").GetString()!;
        var monthCol = dateTable.GetProperty("columns").EnumerateArray().First(c => c.GetProperty("name").GetString() == "Month");
        var colId = monthCol.GetProperty("id").GetString()!;
        var salesTable = modelEl.GetProperty("tables").EnumerateArray().First(t => t.GetProperty("name").GetString() == "Sales");
        var measureId = salesTable.GetProperty("measures")[0].GetProperty("id").GetString()!;
        var relId = modelEl.GetProperty("relationships")[0].GetProperty("id").GetString()!;

        // 2. Update Table structured properties including table-level storageMode (updates non-calculated partitions)
        var salesTableId = salesTable.GetProperty("id").GetString()!;
        var updTblResp = await client.PutAsync($"/api/model/object/{tableId}",
            new StringContent(JsonSerializer.Serialize(new Dictionary<string, object?>
            {
                ["dataCategory"] = "Time",
                ["tableGroup"] = "Dimensions",
                ["isPrivate"] = false,
                ["storageMode"] = "Dual"
            }), Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, updTblResp.StatusCode);

        var updSalesModeResp = await client.PutAsync($"/api/model/object/{salesTableId}",
            new StringContent(JsonSerializer.Serialize(new Dictionary<string, object?>
            {
                ["storageMode"] = "DirectQuery"
            }), Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, updSalesModeResp.StatusCode);
        using (var modeDoc = JsonDocument.Parse(await updSalesModeResp.Content.ReadAsStringAsync()))
        {
            var salesAfter = modeDoc.RootElement.GetProperty("model").GetProperty("tables")
                .EnumerateArray().First(t => t.GetProperty("name").GetString() == "Sales");
            var firstPartMode = salesAfter.GetProperty("partitions")[0].GetProperty("mode").GetString();
            Assert.Equal("DirectQuery", firstPartMode);
        }

        // 3. Update Column structured properties (DataCategory, SortByColumn, EncodingHint, FormatString)
        var updColResp = await client.PutAsync($"/api/model/object/{colId}",
            new StringContent(JsonSerializer.Serialize(new Dictionary<string, object?>
            {
                ["sortByColumn"] = "MonthNumber",
                ["encodingHint"] = "Value",
                ["dataCategory"] = "Uncategorized",
                ["isUnique"] = false
            }), Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, updColResp.StatusCode);
        Assert.Contains("MonthNumber", await updColResp.Content.ReadAsStringAsync());

        // 4. Update Measure FormatString & DetailRowsExpression
        var updMeasureResp = await client.PutAsync($"/api/model/object/{measureId}",
            new StringContent(JsonSerializer.Serialize(new Dictionary<string, object?>
            {
                ["formatString"] = "¥#,0.00",
                ["displayFolder"] = "Core KPIs",
                ["detailRowsExpression"] = "SELECTCOLUMNS('Sales', \"Order\", 'Sales'[OrderNumber])"
            }), Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, updMeasureResp.StatusCode);
        var measureBody = await updMeasureResp.Content.ReadAsStringAsync();
        Assert.Contains("Core KPIs", measureBody);

        // 5. Update Relationship SecurityFilteringBehavior & RelyOnReferentialIntegrity
        var updRelResp = await client.PutAsync($"/api/model/object/{relId}",
            new StringContent(JsonSerializer.Serialize(new Dictionary<string, object?>
            {
                ["securityFilteringBehavior"] = "BothDirections",
                ["relyOnReferentialIntegrity"] = true
            }), Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, updRelResp.StatusCode);
        Assert.Contains("BothDirections", await updRelResp.Content.ReadAsStringAsync());

        // 6. Delete DataSource cleanly
        var delDsResp = await client.DeleteAsync($"/api/model/object/{dsId}");
        Assert.Equal(HttpStatusCode.OK, delDsResp.StatusCode);
        Assert.DoesNotContain("DW_Test_Source", await delDsResp.Content.ReadAsStringAsync());

        // 7. Batch update multiple measures, create hierarchy/calcgroup/calcitem/partition/expression, and BPA fix-all
        var mIds = salesTable.GetProperty("measures").EnumerateArray().Take(2).Select(x => x.GetProperty("id").GetString()!).ToList();
        var batchResp = await client.PostAsync("/api/model/batch-update",
            new StringContent(JsonSerializer.Serialize(new
            {
                ids = mIds,
                updates = new Dictionary<string, object?> { ["displayFolder"] = "Batch\\KPIs", ["isHidden"] = false }
            }), Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, batchResp.StatusCode);
        var batchBody = await batchResp.Content.ReadAsStringAsync();
        Assert.Contains("Batch\\\\KPIs", batchBody);

        var hierResp = await client.PostAsync("/api/model/hierarchy",
            new StringContent(JsonSerializer.Serialize(new
            {
                tableName = "Date",
                name = "Calendar Drill",
                levelColumns = new[] { "Year", "Quarter", "Month" },
                displayFolder = "Calendars"
            }), Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, hierResp.StatusCode);
        Assert.Contains("Calendar Drill", await hierResp.Content.ReadAsStringAsync());

        var cgResp = await client.PostAsync("/api/model/calculation-group",
            new StringContent(JsonSerializer.Serialize(new { name = "Unit Calc Group", attributeColumnName = "Calc", precedence = 20 }), Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, cgResp.StatusCode);

        var ciResp = await client.PostAsync("/api/model/calculation-item",
            new StringContent(JsonSerializer.Serialize(new { tableName = "Unit Calc Group", name = "Double", expression = "SELECTEDMEASURE() * 2" }), Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, ciResp.StatusCode);

        var fixAllResp = await client.PostAsync("/api/bpa/fix-all", null);
        Assert.Equal(HttpStatusCode.OK, fixAllResp.StatusCode);
        Assert.Contains("fixedCount", await fixAllResp.Content.ReadAsStringAsync());

        // 8. Verify DAX completions & semantic diagnostics honor model CompatibilityLevel (CL 1500 hides CL 1600 window functions)
        var modelId = modelEl.GetProperty("id").GetString()!;
        var set1500Resp = await client.PutAsync($"/api/model/object/{modelId}",
            new StringContent(JsonSerializer.Serialize(new Dictionary<string, object?> { ["compatibilityLevel"] = 1500 }), Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, set1500Resp.StatusCode);

        var comp1500 = await client.GetStringAsync("/api/dax/completions");
        Assert.DoesNotContain("\"label\":\"OFFSET\"", comp1500);
        Assert.DoesNotContain("\"label\":\"WINDOW\"", comp1500);
        Assert.Contains("\"label\":\"REMOVEFILTERS\"", comp1500);

        var diag1500Resp = await client.PostAsync("/api/dax/analyze",
            new StringContent(JsonSerializer.Serialize(new { expression = "CALCULATE([Sales Amount], OFFSET(-1))" }), Encoding.UTF8, "application/json"));
        Assert.Contains("DAX109", await diag1500Resp.Content.ReadAsStringAsync());

        var set1600Resp = await client.PutAsync($"/api/model/object/{modelId}",
            new StringContent(JsonSerializer.Serialize(new Dictionary<string, object?> { ["compatibilityLevel"] = 1600 }), Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, set1600Resp.StatusCode);

        var comp1600 = await client.GetStringAsync("/api/dax/completions");
        Assert.Contains("\"label\":\"OFFSET\"", comp1600);
        Assert.Contains("\"label\":\"WINDOW\"", comp1600);
    }
}
