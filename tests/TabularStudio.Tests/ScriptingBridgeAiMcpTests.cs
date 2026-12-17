using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using TabularStudio.AI.Governance;
using TabularStudio.AI.Mcp;
using TabularStudio.Bpa.Rules;
using TabularStudio.Core.Samples;
using TabularStudio.Core.Undo;
using TabularStudio.Scripting.Engine;
using TabularStudio.SemanticBridge.Databricks;
using Xunit;

namespace TabularStudio.Tests;

public sealed class ScriptingBridgeAiMcpTests : IClassFixture<WebApplicationFactory<TabularStudio.Server.Program>>
{
    private readonly WebApplicationFactory<TabularStudio.Server.Program> _factory;

    public ScriptingBridgeAiMcpTests(WebApplicationFactory<TabularStudio.Server.Program> factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task RoslynCSharpScript_MutatesModelWithAtomicUndo_AndEnforcesBlockUnsafeScripts()
    {
        var model = SampleModelFactory.CreateContosoRetailModel();
        var undo = new UndoManager();
        var engine = new CSharpScriptEngine(new BpaAnalyzerEngine());

        // Safe script mutating model
        var res = await engine.ExecuteAsync(
            """
            var t = Model.GetTable("Sales");
            t.AddMeasure("Net Units", "SUM(Sales[Quantity])", "Volume", "#,0");
            Info("Created Net Units");
            """,
            model, null, undo, "Add Net Units", blockUnsafeScripts: true);

        Assert.True(res.Success, res.RuntimeError);
        Assert.NotNull(res.Diff);
        Assert.True(res.Diff!.HasChanges);
        Assert.Contains(res.Messages, m => m.Text == "Created Net Units");
        Assert.NotNull(model.GetTable("Sales")!.Measures.FirstOrDefault(m => m.Name == "Net Units"));
        Assert.True(undo.CanUndo);

        // Unsafe script attempting file I/O must be blocked under BlockUnsafeScripts
        var blocked = await engine.ExecuteAsync(
            """
            var secret = System.IO.File.ReadAllText("C:\\Windows\\win.ini");
            Output(secret);
            """,
            model, null, undo, "Unsafe Test", blockUnsafeScripts: true);

        Assert.False(blocked.Success);
        Assert.Contains(blocked.CompileErrors, e => e.Id == "POLICY001");
    }

    [Fact]
    public void SemanticBridge_ImportsDatabricksMetricViewYamlIntoTabularModel()
    {
        var model = SampleModelFactory.CreateContosoRetailModel();
        const string yaml = """
            version: 0.1
            name: DatabricksOrders
            source: prod_cat.sales.orders
            joins:
              - name: ChannelDim
                source: prod_cat.sales.channels
                on: orders.channel_id = channels.channel_id
            dimensions:
              - name: OrderRegion
                expr: region
            measures:
              - name: DBX Revenue
                expr: SUM(amount)
                format: currency
              - name: DBX Unique Buyers
                expr: COUNT(DISTINCT buyer_id)
                format: number
              - name: DBX Row Count
                expr: COUNT(*)
            """;

        var result = DatabricksMetricViewService.ImportIntoModel(model, yaml, "adb.azuredatabricks.net", "/sql/1.0/warehouses/wh1");
        Assert.True(result.Success);
        Assert.Equal("DatabricksOrders", result.TableName);
        Assert.Equal(3, result.MeasuresAdded);
        Assert.Equal(1, result.RelationshipsAdded);

        var tbl = model.GetTable("DatabricksOrders");
        Assert.NotNull(tbl);
        Assert.Equal("SUM(DatabricksOrders[amount])", tbl!.Measures.First(m => m.Name == "DBX Revenue").Expression);
        Assert.Equal("DISTINCTCOUNT(DatabricksOrders[buyer_id])", tbl.Measures.First(m => m.Name == "DBX Unique Buyers").Expression);
        Assert.Equal("COUNTROWS(DatabricksOrders)", tbl.Measures.First(m => m.Name == "DBX Row Count").Expression);
    }

    [Fact]
    public async Task ServerApi_And_McpStreamableHttpEndpoint_WorkEndToEnd()
    {
        var client = _factory.CreateClient();

        // 1. Health & Model endpoints
        var health = await client.GetAsync("/api/health");
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);

        var modelJson = await client.GetStringAsync("/api/model");
        Assert.Contains("Contoso Retail Analytics", modelJson);

        // 2. MCP without access token -> 401 Unauthorized
        var unauthMcp = await client.PostAsync("/mcp",
            new StringContent("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\"}", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.Unauthorized, unauthMcp.StatusCode);

        // 3. Fetch MCP status & token, then run initialize + tools/list + tools/call
        var mcpStatus = JsonNode.Parse(await client.GetStringAsync("/api/mcp/status"))!.AsObject();
        var token = mcpStatus["accessToken"]!.GetValue<string>();
        Assert.False(string.IsNullOrWhiteSpace(token));

        using var initReq = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = new StringContent("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\"}", Encoding.UTF8, "application/json")
        };
        initReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var initResp = await client.SendAsync(initReq);
        Assert.Equal(HttpStatusCode.OK, initResp.StatusCode);
        var initBody = await initResp.Content.ReadAsStringAsync();
        Assert.Contains("tabular-studio", initBody);

        // 4. Call tools/list
        using var listReq = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = new StringContent("{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"tools/list\"}", Encoding.UTF8, "application/json")
        };
        listReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var listResp = await client.SendAsync(listReq);
        var listBody = await listResp.Content.ReadAsStringAsync();
        Assert.Contains("get_model_overview", listBody);
        Assert.Contains("execute_csharp_script", listBody);

        // 5. Call tools/call -> get_bpa_rule_results
        using var callReq = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = new StringContent("{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"tools/call\",\"params\":{\"name\":\"get_bpa_rule_results\",\"arguments\":{}}}", Encoding.UTF8, "application/json")
        };
        callReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var callResp = await client.SendAsync(callReq);
        Assert.Equal(HttpStatusCode.OK, callResp.StatusCode);
        var callBody = await callResp.Content.ReadAsStringAsync();
        Assert.Contains("DAX_USE_DIVIDE", callBody);

        // 6. AI Assistant local built-in chat
        var aiResp = await client.PostAsync("/api/ai/chat",
            new StringContent(JsonSerializer.Serialize(new { message = "运行 BPA 检查" }), Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.OK, aiResp.StatusCode);
        var aiBody = await aiResp.Content.ReadAsStringAsync();
        Assert.Contains("get_bpa_rule_results", aiBody);
    }

    [Fact]
    public async Task McpProtocol_FullDiscovery_Resources_Prompts_And_ModelingTools_WorkEndToEnd()
    {
        var client = _factory.CreateClient();
        await client.PostAsync("/api/model/sample", null);

        // 0. GET /mcp discovery endpoint
        var discoveryJson = await client.GetStringAsync("/mcp");
        Assert.Contains("2025-03-26", discoveryJson);
        Assert.Contains("resources/list", discoveryJson);
        Assert.Contains("prompts/list", discoveryJson);

        var mcpStatus = JsonNode.Parse(await client.GetStringAsync("/api/mcp/status"))!.AsObject();
        var token = mcpStatus["accessToken"]!.GetValue<string>();
        Assert.True(mcpStatus["catalog"]!["toolCount"]!.GetValue<int>() >= 50);

        async Task<JsonObject> CallMcpAsync(int id, string method, object? @params = null)
        {
            var payload = @params is null
                ? JsonSerializer.Serialize(new { jsonrpc = "2.0", id, method })
                : JsonSerializer.Serialize(new { jsonrpc = "2.0", id, method, @params });
            using var req = new HttpRequestMessage(HttpMethod.Post, "/mcp")
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            var resp = await client.SendAsync(req);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            return JsonNode.Parse(await resp.Content.ReadAsStringAsync())!.AsObject();
        }

        // 1. initialize returns rich instructions & tools/resources/prompts capabilities
        var init = await CallMcpAsync(1, "initialize");
        var initRes = init["result"]!.AsObject();
        Assert.Contains("create_measure", initRes["instructions"]!.GetValue<string>());
        Assert.Contains("create_relationship", initRes["instructions"]!.GetValue<string>());
        Assert.Contains("import_tables_from_source", initRes["instructions"]!.GetValue<string>());
        Assert.NotNull(initRes["capabilities"]!["resources"]);
        Assert.NotNull(initRes["capabilities"]!["prompts"]);

        // 2. tools/list includes all key modeling, import, TI, and deploy tools with annotations
        var toolsResp = await CallMcpAsync(2, "tools/list");
        var tools = toolsResp["result"]!["tools"]!.AsArray();
        Assert.True(tools.Count >= 50, $"Expected >=50 tools, got {tools.Count}");
        var toolNames = tools.Select(t => t!["name"]!.GetValue<string>()).ToHashSet();
        Assert.Contains("create_measure", toolNames);
        Assert.Contains("update_measure", toolNames);
        Assert.Contains("create_relationship", toolNames);
        Assert.Contains("browse_source_schema", toolNames);
        Assert.Contains("import_tables_from_source", toolNames);
        Assert.Contains("generate_time_intelligence", toolNames);
        Assert.Contains("mark_as_date_table", toolNames);
        Assert.Contains("deploy_model", toolNames);
        Assert.Contains("delete_object", toolNames);
        Assert.Contains("undo_last_change", toolNames);
        var createMeasureTool = tools.First(t => t!["name"]!.GetValue<string>() == "create_measure")!.AsObject();
        Assert.NotNull(createMeasureTool["annotations"]);
        Assert.Equal("Create DAX Measure", createMeasureTool["title"]!.GetValue<string>());

        // 3. resources/list & resources/read
        var resList = await CallMcpAsync(3, "resources/list");
        var resources = resList["result"]!["resources"]!.AsArray();
        Assert.True(resources.Count >= 7);
        var quickstart = await CallMcpAsync(4, "resources/read", new { uri = "tabular://guide/quickstart" });
        Assert.Contains("import_tables_from_source", quickstart["result"]!["contents"]![0]!["text"]!.GetValue<string>());
        var liveSchema = await CallMcpAsync(5, "resources/read", new { uri = "tabular://model/schema" });
        Assert.Contains("Sales Amount", liveSchema["result"]!["contents"]![0]!["text"]!.GetValue<string>());

        // 4. prompts/list & prompts/get
        var promptsList = await CallMcpAsync(6, "prompts/list");
        Assert.True(promptsList["result"]!["prompts"]!.AsArray().Count >= 4);
        var promptGet = await CallMcpAsync(7, "prompts/get", new
        {
            name = "import_and_build_star_schema",
            arguments = new { server = "localhost", database = "DemoDB" }
        });
        Assert.Contains("DemoDB", promptGet["result"]!["messages"]![0]!["content"]!["text"]!.GetValue<string>());

        // 5. End-to-end modeling via dedicated MCP tools (Table -> Column -> Relationship -> Measure -> TI -> DataSource -> Delete -> Undo)
        var mkTable = await CallMcpAsync(10, "tools/call", new
        {
            name = "create_table",
            arguments = new
            {
                name = "DimChannel",
                tableGroup = "Dimensions",
                columns = new object[]
                {
                    new { name = "ChannelKey", dataType = "Int64" },
                    new { name = "ChannelName", dataType = "String" }
                }
            }
        });
        Assert.False(mkTable["result"]!["isError"]!.GetValue<bool>());

        var mkCol = await CallMcpAsync(11, "tools/call", new
        {
            name = "create_column",
            arguments = new { tableName = "Sales", name = "ChannelKey", dataType = "Int64", summarizeBy = "None", isHidden = true }
        });
        Assert.False(mkCol["result"]!["isError"]!.GetValue<bool>());

        var mkRel = await CallMcpAsync(12, "tools/call", new
        {
            name = "create_relationship",
            arguments = new { fromTable = "Sales", fromColumn = "ChannelKey", toTable = "DimChannel", toColumn = "ChannelKey" }
        });
        Assert.False(mkRel["result"]!["isError"]!.GetValue<bool>());
        Assert.Contains("DimChannel", mkRel["result"]!["content"]![0]!["text"]!.GetValue<string>());

        var mkMeasure = await CallMcpAsync(13, "tools/call", new
        {
            name = "create_measure",
            arguments = new
            {
                tableName = "Sales",
                name = "MCP Avg Price",
                expression = "DIVIDE([Sales Amount], SUM(Sales[Quantity]))",
                formatString = "¥#,0.00",
                displayFolder = "MCP KPIs"
            }
        });
        Assert.False(mkMeasure["result"]!["isError"]!.GetValue<bool>());
        Assert.Contains("MCP Avg Price", mkMeasure["result"]!["content"]![0]!["text"]!.GetValue<string>());

        var tiCall = await CallMcpAsync(14, "tools/call", new
        {
            name = "generate_time_intelligence",
            arguments = new
            {
                mode = "measures",
                baseMeasureName = "Sales Amount",
                metrics = new[] { "YTD", "YoY %" },
                displayFolder = "MCP TI"
            }
        });
        Assert.False(tiCall["result"]!["isError"]!.GetValue<bool>());
        var tiText = tiCall["result"]!["content"]![0]!["text"]!.GetValue<string>();
        Assert.Contains("Sales Amount YTD", tiText);
        Assert.Contains("Sales Amount YoY %", tiText);

        var mkDs = await CallMcpAsync(15, "tools/call", new
        {
            name = "create_datasource",
            arguments = new { name = "MCP_Test_SQL", server = "localhost", database = "SalesDW" }
        });
        Assert.False(mkDs["result"]!["isError"]!.GetValue<bool>());

        var delDs = await CallMcpAsync(16, "tools/call", new
        {
            name = "delete_object",
            arguments = new { objectType = "DataSource", name = "MCP_Test_SQL" }
        });
        Assert.False(delDs["result"]!["isError"]!.GetValue<bool>());

        var undoCall = await CallMcpAsync(17, "tools/call", new { name = "undo_last_change", arguments = new { } });
        Assert.False(undoCall["result"]!["isError"]!.GetValue<bool>());
        var dsResAfterUndo = await CallMcpAsync(18, "resources/read", new { uri = "tabular://model/datasources" });
        Assert.Contains("MCP_Test_SQL", dsResAfterUndo["result"]!["contents"]![0]!["text"]!.GetValue<string>());
    }
}
