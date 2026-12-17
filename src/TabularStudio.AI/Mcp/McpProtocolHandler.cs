using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using TabularStudio.AI.Governance;
using TabularStudio.AI.Tools;

namespace TabularStudio.AI.Mcp;

public sealed class McpServerConfig
{
    public bool IsEnabled { get; set; } = true;
    public int Port { get; set; } = 42100;
    public string AccessToken { get; set; } = GenerateToken();
    public bool RequireAccessToken { get; set; } = true;
    public PermissionGrants Permissions { get; set; } = new();

    public static string GenerateToken() =>
        "ts_mcp_" + Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
}

public sealed record McpResourceSpec(string Uri, string Name, string Description, string MimeType);
public sealed record McpPromptArgumentSpec(string Name, string Description, bool Required);
public sealed record McpPromptSpec(string Name, string Title, string Description, IReadOnlyList<McpPromptArgumentSpec> Arguments);
public sealed record McpToolCatalogItem(string Name, string Title, string Category, string Description, string Resource, string Access, bool ReadOnly, bool Destructive, bool Allowed);
public sealed record McpCapabilityCatalog(
    string ProtocolVersion,
    int ToolCount,
    int AllowedToolCount,
    int ResourceCount,
    int PromptCount,
    string Instructions,
    IReadOnlyList<McpToolCatalogItem> Tools,
    IReadOnlyList<McpResourceSpec> Resources,
    IReadOnlyList<McpPromptSpec> Prompts);

/// <summary>
/// Full Streamable HTTP Model Context Protocol (MCP 2025-03-26) JSON-RPC 2.0 handler enabling
/// external AI coding agents (Claude Code, VS Code, Cursor, Codex, Antigravity, Copilot CLI)
/// to intuitively discover all TabularStudio capabilities via initialize.instructions,
/// 54 typed tools with annotations, 7 live/guide Resources, and 4 guided Workflow Prompts.
/// </summary>
public sealed class McpProtocolHandler
{
    private readonly TabularAiToolSuite _toolSuite;
    private readonly GovernancePolicy _policy;
    private static readonly JsonSerializerOptions PrettyJson = new() { WriteIndented = true };

    public McpProtocolHandler(TabularAiToolSuite toolSuite, GovernancePolicy policy)
    {
        _toolSuite = toolSuite;
        _policy = policy;
    }

    public McpServerConfig Config { get; } = new();

    public string BuildAgentInstructions() => """
        # TabularStudio Semantic Modeling MCP Server

        TabularStudio is a live Tabular semantic modeling IDE (SSAS / Power BI / Fabric TOM).
        Every edit made through MCP is atomic and recorded on TabularStudio's live Undo/Redo stack,
        and immediately visible in the open IDE workspace.

        ## Recommended End-to-End Modeling Workflow
        1. **Inspect first**: Call `get_model_overview` or `list_tables_and_columns` (or read resource `tabular://model/schema`) to see exact table, column, measure, relationship, and data source names.
        2. **Import tables / views from SQL or Data Warehouses**:
           - If the model already has a DataSource, call `browse_source_schema(dataSourceName="...")` to list source Tables & Views, then `import_tables_from_source(dataSourceName="...", tables=["dbo.TableOrView"])`.
           - For a new SQL Server / warehouse, call `list_data_connectors` -> `browse_source_schema(providerId="sqlserver", settings={"server":"localhost","database":"MyDB"})` -> `import_tables_from_source(...)`.
        3. **Configure Date table & Columns**:
           - Call `mark_as_date_table(tableName="DimDate", dateColumnName="FullDate")`.
           - Fix sorting or aggregation with `update_column` (e.g., `sortByColumn="MonthNumber"`, `summarizeBy="None"` on keys/IDs).
        4. **Create Relationships**:
           - Call `create_relationship(fromTable="FactSales", fromColumn="DateKey", toTable="DimDate", toColumn="DateKey")` (Many -> One, OneDirection by default).
        5. **Author Measures & Time Intelligence**:
           - Create measures directly with `create_measure(tableName, name, expression, formatString, displayFolder)`. It auto-formats and validates DAX immediately.
           - Modify existing measures with `update_measure`.
           - Batch-generate YTD/QTD/MTD/PY/YoY/YoY %/PM/MoM/MoM % via `generate_time_intelligence(mode="measures", baseMeasureName="Net Sales")` or `mode="calcgroup"`.
           - For complex batch changes, you can also use `execute_csharp_script` or `run_macro`.
        6. **Quality Check & Deployment**:
           - Validate with `get_model_messages`, `get_bpa_rule_results`, `apply_bpa_autofix`, and `run_dax_optimizer`.
           - Deploy to SSAS / Power BI with `deploy_model(connectionString="localhost", databaseName="...", autoRefresh=true)`.
           - Verify live numbers with `execute_dax_query(query="EVALUATE ...")`.
           - Undo any mistake anytime with `undo_last_change`.

        ## Common Format Strings (see resource `tabular://format-strings/presets`)
        - Integer: `#,0` | Decimal: `#,0.00`
        - CNY Currency: `¥#,0.00;¥-#,0.00;¥0.00` | USD Currency: `$#,0.00;($#,0.00);$0.00`
        - Percentage: `0.0%` | Signed Growth (YoY/MoM %): `+0.0%;-0.0%;0.0%`
        - Date: `yyyy-MM-dd`

        Read resource `tabular://guide/quickstart` for concrete JSON call examples of every operation.
        """;

    public IReadOnlyList<McpResourceSpec> GetResourceSpecs() =>
    [
        new("tabular://guide/quickstart", "Agent Quickstart & Tool Playbook",
            "Complete step-by-step guide with concrete JSON call examples for creating measures, creating relationships, importing SQL tables/views, Time Intelligence, RLS, BPA auto-fix, and SSAS deployment.",
            "text/markdown"),
        new("tabular://model/schema", "Live Semantic Model Schema",
            "Full live JSON snapshot of the active semantic model: tables, columns (types, sortBy, dataCategory), measures, relationships, data sources, partitions, calculation groups, roles, and UDFs.",
            "application/json"),
        new("tabular://model/datasources", "Model Data Sources & Parsed Settings",
            "All configured DataSources in the active model along with parsed connector providerId and settings ready to pass to browse_source_schema or import_tables_from_source.",
            "application/json"),
        new("tabular://model/measures", "All DAX Measures Catalog",
            "Compact catalog of every DAX measure in the model with table, displayFolder, formatString, and expression.",
            "application/json"),
        new("tabular://model/relationships", "All Model Relationships",
            "All relationships with source/target tables & columns, cardinality, cross-filtering, security filtering, and active status.",
            "application/json"),
        new("tabular://connectors/catalog", "Data Source Connectors Catalog",
            "All built-in and plugin data connectors (SQL Server, Fabric OneLake, Databricks, Snowflake, Oracle, ODBC) with required settings fields.",
            "application/json"),
        new("tabular://format-strings/presets", "Format String Presets",
            "Curated Tabular format string masks (currency, whole/decimal numbers, percentages, signed growth, dates) with sample outputs.",
            "application/json")
    ];

    public IReadOnlyList<McpPromptSpec> GetPromptSpecs() =>
    [
        new("import_and_build_star_schema",
            "Import SQL Tables/Views & Build Star Schema",
            "Guided workflow to connect to a SQL Server database, browse available tables and views, import selected objects, mark the Date table, hide foreign keys, and wire star-schema relationships.",
            [
                new("server", "SQL Server host or endpoint (e.g. 'localhost').", true),
                new("database", "Source database name (e.g. 'TabularStudio_E2E_Demo').", true)
            ]),
        new("create_kpi_and_time_intelligence",
            "Author KPI Measures & Time Intelligence",
            "Guided workflow to inspect a fact table, author formatted base KPI measures with display folders, and generate YTD/QTD/MTD/PY/YoY/YoY%/PM/MoM/MoM% analytics.",
            [
                new("factTable", "Fact table name (e.g. 'FactSales').", true),
                new("language", "Naming language for time intelligence suffixes: 'en' or 'zh' (default 'en').", false)
            ]),
        new("audit_and_optimize_model",
            "Audit, Auto-Fix BPA & Optimize DAX",
            "Guided workflow to run DAX semantic validation, Best Practice Analyzer, automatic BPA fixes, VertiPaq memory inspection, and DAX Performance Optimizer.",
            []),
        new("deploy_and_verify_ssas",
            "Deploy Model to SSAS & Verify with DAX",
            "Guided workflow to validate the model, deploy to a local/remote SSAS or Power BI server with Full refresh, and run a verification EVALUATE DAX query.",
            [
                new("server", "Target SSAS / XMLA server (e.g. 'localhost').", true),
                new("databaseName", "Target database name.", true)
            ])
    ];

    public McpCapabilityCatalog GetCapabilityCatalog()
    {
        var tools = _toolSuite.GetToolSpecs().Select(spec => new McpToolCatalogItem(
            Name: spec.Name,
            Title: spec.Title ?? spec.Name,
            Category: spec.Category,
            Description: spec.Description,
            Resource: spec.RequiredResource.ToString(),
            Access: spec.RequiredAccess.ToString(),
            ReadOnly: spec.ReadOnlyHint,
            Destructive: spec.DestructiveHint,
            Allowed: !_policy.McpDisabledTools.Contains(spec.Name) && Config.Permissions.Allows(spec.RequiredResource, spec.RequiredAccess)
        )).ToList();

        var resources = GetResourceSpecs();
        var prompts = GetPromptSpecs();

        return new McpCapabilityCatalog(
            ProtocolVersion: "2025-03-26",
            ToolCount: tools.Count,
            AllowedToolCount: tools.Count(t => t.Allowed),
            ResourceCount: resources.Count,
            PromptCount: prompts.Count,
            Instructions: BuildAgentInstructions(),
            Tools: tools,
            Resources: resources,
            Prompts: prompts);
    }

    public Dictionary<string, string> BuildClientRegistrationSnippets(string serverUri) => new()
    {
        ["ClaudeCode"] = $"claude mcp add --transport http tabular-studio \"{serverUri}\" --header \"Authorization: Bearer {Config.AccessToken}\"",
        ["VsCode"] = JsonSerializer.Serialize(new
        {
            servers = new Dictionary<string, object>
            {
                ["tabular-studio"] = new
                {
                    type = "http",
                    url = serverUri,
                    headers = new Dictionary<string, string> { ["Authorization"] = $"Bearer {Config.AccessToken}" }
                }
            }
        }, PrettyJson),
        ["Cursor"] = JsonSerializer.Serialize(new
        {
            mcpServers = new Dictionary<string, object>
            {
                ["tabular-studio"] = new
                {
                    url = serverUri,
                    headers = new Dictionary<string, string> { ["Authorization"] = $"Bearer {Config.AccessToken}" }
                }
            }
        }, PrettyJson),
        ["Codex"] = $"[mcp_servers.tabular_studio]\nurl = \"{serverUri}\"\nbearer_token_env_var = \"TABULAR_STUDIO_MCP_TOKEN\""
    };

    public bool ValidateToken(string? authHeader, string? tokenHeader)
    {
        if (!Config.RequireAccessToken && !_policy.RequireMcpAccessToken)
            return true;

        var candidate = !string.IsNullOrWhiteSpace(tokenHeader)
            ? tokenHeader.Trim()
            : authHeader is not null && authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
                ? authHeader["Bearer ".Length..].Trim()
                : null;

        return string.Equals(candidate, Config.AccessToken, StringComparison.Ordinal);
    }

    public async Task<JsonObject> HandleJsonRpcAsync(JsonObject request, CancellationToken ct = default)
    {
        var id = request["id"]?.DeepClone();
        var method = request["method"]?.GetValue<string>() ?? string.Empty;
        var @params = request["params"]?.AsObject();

        if (_policy.DisableAi || _policy.DisableMcpServer || !Config.IsEnabled)
            return RpcError(id, -32001, "MCP Server is disabled.");

        switch (method)
        {
            case "initialize":
                return RpcResult(id, new JsonObject
                {
                    ["protocolVersion"] = "2025-03-26",
                    ["capabilities"] = new JsonObject
                    {
                        ["tools"] = new JsonObject { ["listChanged"] = false },
                        ["resources"] = new JsonObject { ["subscribe"] = false, ["listChanged"] = false },
                        ["prompts"] = new JsonObject { ["listChanged"] = false }
                    },
                    ["serverInfo"] = new JsonObject
                    {
                        ["name"] = "tabular-studio",
                        ["title"] = "TabularStudio Semantic Modeling IDE",
                        ["version"] = "2.0.0"
                    },
                    ["instructions"] = BuildAgentInstructions()
                });

            case "notifications/initialized":
            case "notifications/cancelled":
            case "ping":
                return RpcResult(id, new JsonObject());

            case "tools/list":
            {
                var toolsArr = new JsonArray();
                foreach (var spec in _toolSuite.GetToolSpecs())
                {
                    if (_policy.McpDisabledTools.Contains(spec.Name)) continue;
                    if (!Config.Permissions.Allows(spec.RequiredResource, spec.RequiredAccess)) continue;

                    toolsArr.Add(new JsonObject
                    {
                        ["name"] = spec.Name,
                        ["title"] = spec.Title ?? spec.Name,
                        ["description"] = $"[{spec.Category}] {spec.Description}",
                        ["inputSchema"] = spec.InputSchema.DeepClone(),
                        ["annotations"] = new JsonObject
                        {
                            ["title"] = spec.Title ?? spec.Name,
                            ["readOnlyHint"] = spec.ReadOnlyHint,
                            ["destructiveHint"] = spec.DestructiveHint,
                            ["idempotentHint"] = spec.IdempotentHint,
                            ["openWorldHint"] = spec.OpenWorldHint
                        }
                    });
                }
                return RpcResult(id, new JsonObject { ["tools"] = toolsArr });
            }

            case "tools/call":
            {
                var toolName = @params?["name"]?.GetValue<string>() ?? string.Empty;
                var toolArgs = @params?["arguments"]?.AsObject();
                var exec = await _toolSuite.InvokeAsync(toolName, toolArgs, Config.Permissions, _policy, "Mcp", ct);

                return RpcResult(id, new JsonObject
                {
                    ["isError"] = !exec.Success,
                    ["content"] = new JsonArray
                    {
                        new JsonObject
                        {
                            ["type"] = "text",
                            ["text"] = exec.ContentJson
                        }
                    }
                });
            }

            case "resources/list":
            {
                var arr = new JsonArray();
                foreach (var r in GetResourceSpecs())
                {
                    arr.Add(new JsonObject
                    {
                        ["uri"] = r.Uri,
                        ["name"] = r.Name,
                        ["description"] = r.Description,
                        ["mimeType"] = r.MimeType
                    });
                }
                return RpcResult(id, new JsonObject { ["resources"] = arr });
            }

            case "resources/read":
            {
                var uri = @params?["uri"]?.GetValue<string>() ?? string.Empty;
                if (!Config.Permissions.Allows(PermissionResource.ModelMetadata, PermissionAccess.Read))
                    return RpcError(id, -32002, "Permission denied: reading resources requires ModelMetadata:Read.");

                var (mime, text) = ReadResourceContent(uri);
                if (text is null)
                    return RpcError(id, -32602, $"Unknown resource URI '{uri}'. Call resources/list to see valid URIs.");

                return RpcResult(id, new JsonObject
                {
                    ["contents"] = new JsonArray
                    {
                        new JsonObject
                        {
                            ["uri"] = uri,
                            ["mimeType"] = mime,
                            ["text"] = text
                        }
                    }
                });
            }

            case "prompts/list":
            {
                var arr = new JsonArray();
                foreach (var p in GetPromptSpecs())
                {
                    var argsArr = new JsonArray();
                    foreach (var a in p.Arguments)
                    {
                        argsArr.Add(new JsonObject
                        {
                            ["name"] = a.Name,
                            ["description"] = a.Description,
                            ["required"] = a.Required
                        });
                    }
                    arr.Add(new JsonObject
                    {
                        ["name"] = p.Name,
                        ["title"] = p.Title,
                        ["description"] = p.Description,
                        ["arguments"] = argsArr
                    });
                }
                return RpcResult(id, new JsonObject { ["prompts"] = arr });
            }

            case "prompts/get":
            {
                var promptName = @params?["name"]?.GetValue<string>() ?? string.Empty;
                var promptArgs = @params?["arguments"]?.AsObject();
                var promptResult = BuildPromptMessages(promptName, promptArgs);
                if (promptResult is null)
                    return RpcError(id, -32602, $"Unknown prompt '{promptName}'. Call prompts/list to see available prompts.");
                return RpcResult(id, promptResult);
            }

            default:
                return RpcError(id, -32601, $"Unsupported MCP method '{method}'.");
        }
    }

    private (string MimeType, string? Text) ReadResourceContent(string uri)
    {
        var model = _toolSuite.Workspace.GetCurrentModel();
        switch (uri)
        {
            case "tabular://guide/quickstart":
                return ("text/markdown", BuildQuickstartMarkdown());

            case "tabular://model/schema":
            {
                var schema = new
                {
                    model.Name,
                    model.DatabaseName,
                    model.CompatibilityLevel,
                    model.Culture,
                    defaultMode = model.DefaultMode.ToString(),
                    connectedServer = _toolSuite.Workspace.GetConnectedServer(),
                    dataSources = model.DataSources.Select(d => new { d.Id, d.Name, d.Type, d.Provider, d.ImpersonationMode, d.Description }),
                    tables = model.Tables.Select(t => new
                    {
                        t.Id,
                        t.Name,
                        t.TableGroup,
                        t.DataCategory,
                        t.IsHidden,
                        t.IsCalculationGroup,
                        columns = t.Columns.Where(c => !c.Name.StartsWith("RowNumber-", StringComparison.OrdinalIgnoreCase))
                            .Select(c => new { c.Name, dataType = c.DataType.ToString(), c.DataCategory, summarizeBy = c.SummarizeBy.ToString(), c.SortByColumn, c.FormatString, c.IsHidden, c.IsKey }),
                        measures = t.Measures.Select(m => new { m.Id, m.Name, m.DisplayFolder, m.FormatString, m.IsHidden, m.Expression }),
                        hierarchies = t.Hierarchies.Select(h => new { h.Name, levels = h.Levels.Select(l => l.ColumnName) }),
                        partitions = t.Partitions.Select(p => new { p.Name, sourceType = p.SourceType.ToString(), mode = p.Mode.ToString(), p.DataSourceName })
                    }),
                    relationships = model.Relationships.Select(r => new
                    {
                        r.Id, r.FromTable, r.FromColumn, r.ToTable, r.ToColumn,
                        fromCardinality = r.FromCardinality.ToString(),
                        toCardinality = r.ToCardinality.ToString(),
                        crossFilteringBehavior = r.CrossFilteringBehavior.ToString(),
                        securityFilteringBehavior = r.SecurityFilteringBehavior.ToString(),
                        r.IsActive
                    }),
                    roles = model.Roles.Select(r => new
                    {
                        r.Name,
                        permission = r.ModelPermission.ToString(),
                        filters = r.TablePermissions.Select(tp => new { tp.TableName, tp.FilterExpression })
                    }),
                    perspectives = model.Perspectives.Select(p => p.Name),
                    functions = model.Functions.Select(f => new { f.Name, f.Description, f.Expression })
                };
                return ("application/json", JsonSerializer.Serialize(schema, PrettyJson));
            }

            case "tabular://model/datasources":
            {
                var list = model.DataSources.Select(d =>
                {
                    var (prov, settings) = TabularAiToolSuite.ParseDataSourceConnection(d);
                    var safeSettings = settings.Where(kv => !kv.Key.Equals("password", StringComparison.OrdinalIgnoreCase))
                        .ToDictionary(kv => kv.Key, kv => kv.Value);
                    return new
                    {
                        d.Id,
                        d.Name,
                        d.Type,
                        d.Provider,
                        d.ImpersonationMode,
                        d.Description,
                        detectedProviderId = prov,
                        parsedSettings = safeSettings,
                        usageHint = $"Call browse_source_schema or import_tables_from_source with dataSourceName=\"{d.Name}\""
                    };
                });
                return ("application/json", JsonSerializer.Serialize(list, PrettyJson));
            }

            case "tabular://model/measures":
            {
                var measures = model.AllMeasures.Select(m => new
                {
                    m.Id,
                    m.TableName,
                    m.Name,
                    m.DisplayFolder,
                    m.FormatString,
                    m.FormatStringExpression,
                    m.IsHidden,
                    m.Description,
                    m.Expression
                });
                return ("application/json", JsonSerializer.Serialize(measures, PrettyJson));
            }

            case "tabular://model/relationships":
            {
                var rels = model.Relationships.Select(r => new
                {
                    r.Id,
                    summary = $"{r.FromTable}[{r.FromColumn}] ({r.FromCardinality}) -> {r.ToTable}[{r.ToColumn}] ({r.ToCardinality})",
                    r.FromTable,
                    r.FromColumn,
                    r.ToTable,
                    r.ToColumn,
                    fromCardinality = r.FromCardinality.ToString(),
                    toCardinality = r.ToCardinality.ToString(),
                    crossFilteringBehavior = r.CrossFilteringBehavior.ToString(),
                    securityFilteringBehavior = r.SecurityFilteringBehavior.ToString(),
                    r.IsActive,
                    r.RelyOnReferentialIntegrity
                });
                return ("application/json", JsonSerializer.Serialize(rels, PrettyJson));
            }

            case "tabular://connectors/catalog":
                return ("application/json", JsonSerializer.Serialize(_toolSuite.Connectors.ListConnectors(), PrettyJson));

            case "tabular://format-strings/presets":
            {
                var presets = new[]
                {
                    new { category = "Number", label = "Whole Number", mask = "#,0", example = "12,346" },
                    new { category = "Number", label = "Decimal (2dp)", mask = "#,0.00", example = "12,345.68" },
                    new { category = "Currency", label = "CNY Whole", mask = "¥#,0;¥-#,0;¥0", example = "¥12,346" },
                    new { category = "Currency", label = "CNY 2 Decimals", mask = "¥#,0.00;¥-#,0.00;¥0.00", example = "¥12,345.68" },
                    new { category = "Currency", label = "USD Whole", mask = "$#,0;($#,0);$0", example = "$12,346" },
                    new { category = "Currency", label = "USD 2 Decimals", mask = "$#,0.00;($#,0.00);$0.00", example = "$12,345.68" },
                    new { category = "Percent", label = "Percent (1dp)", mask = "0.0%", example = "12.3%" },
                    new { category = "Percent", label = "Percent (2dp)", mask = "0.00%", example = "12.35%" },
                    new { category = "Percent", label = "Signed Growth (YoY / MoM %)", mask = "+0.0%;-0.0%;0.0%", example = "+12.3%" },
                    new { category = "Date", label = "ISO Date", mask = "yyyy-MM-dd", example = "2026-12-17" },
                    new { category = "Date", label = "Year-Month", mask = "yyyy-MM", example = "2026-12" },
                    new { category = "Date", label = "ISO DateTime", mask = "yyyy-MM-dd HH:mm:ss", example = "2026-12-17 14:30:00" }
                };
                return ("application/json", JsonSerializer.Serialize(presets, PrettyJson));
            }

            default:
                return ("text/plain", null);
        }
    }

    private static JsonObject? BuildPromptMessages(string promptName, JsonObject? args)
    {
        string Arg(string key, string fallback) =>
            args is not null && args.TryGetPropertyValue(key, out var v) && v is JsonValue jv && jv.TryGetValue<string>(out var s) && !string.IsNullOrWhiteSpace(s)
                ? s.Trim() : fallback;

        switch (promptName)
        {
            case "import_and_build_star_schema":
            {
                var srv = Arg("server", "localhost");
                var db = Arg("database", "MyDatabase");
                return PromptEnvelope(
                    "Import SQL tables/views and build a clean star schema",
                    $"Connect to SQL Server `{srv}` database `{db}` and build a star schema in TabularStudio:\n" +
                    $"1. Call `browse_source_schema` with `providerId=\"sqlserver\"` and `settings={{\"server\":\"{srv}\",\"database\":\"{db}\"}}` to inspect all tables and views.\n" +
                    $"2. Call `import_tables_from_source` to import the relevant fact/dimension tables and views.\n" +
                    $"3. Call `list_tables_and_columns` to verify key columns and date columns.\n" +
                    $"4. Call `mark_as_date_table` on the Date dimension table, and set `sortByColumn` on month/day names via `update_column`.\n" +
                    $"5. Wire all Fact -> Dimension relationships via `create_relationship` (Many -> One, OneDirection), and hide foreign key columns on the Fact table with `update_column(isHidden=true, summarizeBy=\"None\")`.\n" +
                    $"6. Verify with `get_model_overview` and `get_bpa_rule_results`.");
            }

            case "create_kpi_and_time_intelligence":
            {
                var fact = Arg("factTable", "FactSales");
                var lang = Arg("language", "en");
                return PromptEnvelope(
                    "Create KPI measures and full Time Intelligence suite",
                    $"Inspect `{fact}` and build a complete analytical KPI layer:\n" +
                    $"1. Call `list_tables_and_columns(tableName=\"{fact}\")` and `get_model_overview`.\n" +
                    $"2. Create clean, formatted base measures on `{fact}` using `create_measure` (with proper `formatString` and `displayFolder`).\n" +
                    $"3. Call `generate_time_intelligence(mode=\"measures\", baseMeasureName=\"<primary KPI>\", language=\"{lang}\")` (or `mode=\"calcgroup\"` if a reusable Calculation Group is preferred).\n" +
                    $"4. Validate all DAX expressions with `get_model_messages` and `run_dax_optimizer`.");
            }

            case "audit_and_optimize_model":
                return PromptEnvelope(
                    "Audit model quality, fix BPA violations, and optimize DAX",
                    "Perform a comprehensive health audit of the open semantic model:\n" +
                    "1. Call `get_model_messages` to check for DAX syntax or reference errors.\n" +
                    "2. Call `get_bpa_rule_results` to identify Best Practice violations, then run `apply_bpa_autofix` to fix auto-fixable issues.\n" +
                    "3. Call `run_dax_optimizer` and `get_vpax_stats` to identify Storage Engine / Formula Engine and memory bottlenecks.\n" +
                    "4. Summarize findings and applied fixes clearly.");

            case "deploy_and_verify_ssas":
            {
                var srv = Arg("server", "localhost");
                var db = Arg("databaseName", "SemanticModel");
                return PromptEnvelope(
                    "Deploy semantic model to SSAS and verify live DAX results",
                    $"Validate, deploy, refresh, and test the current model on `{srv}` / `{db}`:\n" +
                    $"1. Call `get_model_messages` to ensure there are no DAX errors.\n" +
                    $"2. Call `deploy_model(connectionString=\"{srv}\", databaseName=\"{db}\", execute=true, autoRefresh=true)`.\n" +
                    $"3. Call `execute_dax_query` with an `EVALUATE SUMMARIZECOLUMNS(...)` query to verify live aggregated results.\n" +
                    $"4. Report deployment status, refresh status, and verified KPI figures.");
            }

            default:
                return null;
        }
    }

    private static JsonObject PromptEnvelope(string description, string userMessage) => new()
    {
        ["description"] = description,
        ["messages"] = new JsonArray
        {
            new JsonObject
            {
                ["role"] = "user",
                ["content"] = new JsonObject
                {
                    ["type"] = "text",
                    ["text"] = userMessage
                }
            }
        }
    };

    private static string BuildQuickstartMarkdown() => """
        # TabularStudio MCP Playbook (Quickstart Examples)

        Below are concrete JSON `tools/call` examples for the most common semantic modeling tasks.

        ## 1. Create a DAX Measure (`create_measure`)
        ```json
        {
          "name": "create_measure",
          "arguments": {
            "tableName": "FactSales",
            "name": "Average Order Value",
            "expression": "DIVIDE([Net Sales], [Order Count])",
            "formatString": "¥#,0.00;¥-#,0.00;¥0.00",
            "displayFolder": "Revenue",
            "description": "Average net revenue per sales order"
          }
        }
        ```

        ## 2. Create a Relationship (`create_relationship`)
        ```json
        {
          "name": "create_relationship",
          "arguments": {
            "fromTable": "FactSales",
            "fromColumn": "ProductKey",
            "toTable": "DimProduct",
            "toColumn": "ProductKey",
            "fromCardinality": "Many",
            "toCardinality": "One",
            "crossFilteringBehavior": "OneDirection",
            "isActive": true
          }
        }
        ```

        ## 3. Browse & Import Tables / Views from SQL Server (`browse_source_schema` -> `import_tables_from_source`)
        Using an existing model DataSource:
        ```json
        {
          "name": "browse_source_schema",
          "arguments": { "dataSourceName": "SqlServer_TabularStudio_E2E_Demo" }
        }
        ```
        Then import selected tables/views:
        ```json
        {
          "name": "import_tables_from_source",
          "arguments": {
            "dataSourceName": "SqlServer_TabularStudio_E2E_Demo",
            "tables": ["dbo.vw_SalesByCategory"]
          }
        }
        ```
        Or import directly from an ad-hoc SQL Server connection:
        ```json
        {
          "name": "import_tables_from_source",
          "arguments": {
            "providerId": "sqlserver",
            "settings": { "server": "localhost", "database": "TabularStudio_E2E_Demo" },
            "tables": ["dbo.DimDate", "dbo.FactSales"]
          }
        }
        ```

        ## 4. Generate Time Intelligence (YTD / QTD / MTD / PY / YoY / YoY % / PM / MoM / MoM %)
        Derived measures for a KPI:
        ```json
        {
          "name": "generate_time_intelligence",
          "arguments": {
            "mode": "measures",
            "baseMeasureName": "Net Sales",
            "metrics": ["YTD", "MTD", "PY", "YoY", "YoY %", "MoM %"],
            "displayFolder": "Time Intelligence",
            "language": "en"
          }
        }
        ```
        Or create a reusable Calculation Group:
        ```json
        {
          "name": "generate_time_intelligence",
          "arguments": {
            "mode": "calcgroup",
            "calcGroupName": "Time Intelligence"
          }
        }
        ```

        ## 5. Mark Date Table & Set Sort-By Column
        ```json
        { "name": "mark_as_date_table", "arguments": { "tableName": "DimDate", "dateColumnName": "FullDate" } }
        ```
        ```json
        { "name": "update_column", "arguments": { "tableName": "DimDate", "columnName": "MonthName", "sortByColumn": "MonthNumber" } }
        ```

        ## 6. Deploy to SSAS & Auto-Refresh, then Query Live Data
        ```json
        {
          "name": "deploy_model",
          "arguments": {
            "connectionString": "localhost",
            "databaseName": "TabularStudio_E2E_Retail",
            "execute": true,
            "autoRefresh": true
          }
        }
        ```
        ```json
        {
          "name": "execute_dax_query",
          "arguments": {
            "query": "EVALUATE SUMMARIZECOLUMNS(DimProduct[Category], \"Net Sales\", [Net Sales])"
          }
        }
        ```

        ## 7. Undo Any Mistake Safely
        ```json
        { "name": "undo_last_change", "arguments": {} }
        ```
        """;

    private static JsonObject RpcResult(JsonNode? id, JsonObject result) => new()
    {
        ["jsonrpc"] = "2.0",
        ["id"] = id,
        ["result"] = result
    };

    private static JsonObject RpcError(JsonNode? id, int code, string message) => new()
    {
        ["jsonrpc"] = "2.0",
        ["id"] = id,
        ["error"] = new JsonObject { ["code"] = code, ["message"] = message }
    };
}
