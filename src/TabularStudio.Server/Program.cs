using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using TabularStudio.AI.Governance;
using TabularStudio.AI.KnowledgeBase;
using TabularStudio.AI.Mcp;
using TabularStudio.AI.Providers;
using TabularStudio.AI.Tools;
using TabularStudio.Bpa.DaxLib;
using TabularStudio.Bpa.Rules;
using TabularStudio.Connectivity.Abstractions;
using TabularStudio.Connectivity.AnalysisServices;
using TabularStudio.Connectivity.Pivot;
using TabularStudio.Connectivity.Plugins;
using TabularStudio.Connectivity.Refresh;
using TabularStudio.Connectivity.SqlServer;
using TabularStudio.Dax.Debugger;
using TabularStudio.Git;
using TabularStudio.Scripting.Engine;
using TabularStudio.Scripting.Macros;
using TabularStudio.Server.Services;

namespace TabularStudio.Server;

public static class ServerHostFactory
{
    public static WebApplication CreateApp(string[] args, string? listenUrl = null)
    {
        var baseWwwRoot = Path.Combine(AppContext.BaseDirectory, "wwwroot");
        var cwdWwwRoot = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
        var webRoot = File.Exists(Path.Combine(baseWwwRoot, "index.html"))
            ? baseWwwRoot
            : File.Exists(Path.Combine(cwdWwwRoot, "index.html"))
                ? cwdWwwRoot
                : baseWwwRoot;
        var contentRoot = File.Exists(Path.Combine(baseWwwRoot, "index.html"))
            ? AppContext.BaseDirectory
            : Directory.GetCurrentDirectory();

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = args,
            ContentRootPath = contentRoot,
            WebRootPath = webRoot
        });

        if (!string.IsNullOrWhiteSpace(listenUrl))
            builder.WebHost.UseUrls(listenUrl);

        builder.Services
            .AddControllers()
            .AddApplicationPart(typeof(ServerHostFactory).Assembly)
            .AddJsonOptions(opts =>
            {
                opts.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
            });

        builder.Services.AddCors(o => o.AddDefaultPolicy(p =>
            p.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod()));

        // Core & Feature Services
        builder.Services.AddSingleton<WorkspaceSession>();
        builder.Services.AddSingleton<IWorkspaceModelAccessor>(sp => sp.GetRequiredService<WorkspaceSession>());
        builder.Services.AddSingleton<BpaAnalyzerEngine>();
        builder.Services.AddSingleton<DaxPackageManagerService>();
        builder.Services.AddSingleton<AnalysisServicesQueryService>();
        builder.Services.AddSingleton<PivotGridService>();
        builder.Services.AddSingleton<AdvancedRefreshAndSchemaService>();
        builder.Services.AddSingleton<DaxDebuggerService>();
        builder.Services.AddSingleton<CSharpScriptEngine>();
        builder.Services.AddSingleton<MacroLibraryService>();
        builder.Services.AddSingleton<GitCliService>();
        builder.Services.AddSingleton<GovernancePolicy>(_ =>
        {
            var pol = new GovernancePolicy();
            EnterprisePolicyService.ApplyRegistryOverrides(pol);
            return pol;
        });
        builder.Services.AddSingleton<JsonlAiAuditLog>();
        builder.Services.AddSingleton<KnowledgeBaseService>();
        builder.Services.AddSingleton<TabularAiToolSuite>();
        builder.Services.AddSingleton<McpProtocolHandler>();
        builder.Services.AddSingleton<AiChatService>();
        builder.Services.AddSingleton<AppUpdateService>();

        // Extensible Data Connector Registry
        builder.Services.AddSingleton<DataConnectorRegistry>(_ => new DataConnectorRegistry(
        [
            new SqlServerConnectorPlugin(),
            new FabricOneLakeConnectorPlugin(),
            new DatabricksConnectorPlugin(),
            new SnowflakeConnectorPlugin(),
            new OracleConnectorPlugin(),
            new OdbcConnectorPlugin()
        ]));

        var app = builder.Build();
        app.UseCors();
        app.UseDefaultFiles();
        app.UseStaticFiles();

        // Global error handler returning clean JSON error envelopes
        app.Use(async (ctx, next) =>
        {
            try
            {
                await next();
            }
            catch (Exception ex) when (!ctx.Response.HasStarted)
            {
                ctx.Response.StatusCode = ex is KeyNotFoundException ? 404 : 400;
                ctx.Response.ContentType = "application/json";
                await ctx.Response.WriteAsJsonAsync(new { error = ex.Message });
            }
        });

        app.MapControllers();

        // Streamable HTTP Model Context Protocol (MCP 2025-03-26) endpoint
        app.MapGet("/mcp", (HttpContext ctx, McpProtocolHandler mcp) =>
        {
            var uri = $"{ctx.Request.Scheme}://{ctx.Request.Host}/mcp";
            var catalog = mcp.GetCapabilityCatalog();
            return Results.Ok(new
            {
                name = "tabular-studio",
                title = "TabularStudio Semantic Modeling IDE MCP Server",
                protocolVersion = catalog.ProtocolVersion,
                transport = "streamable-http",
                endpoint = uri,
                auth = mcp.Config.RequireAccessToken ? "Authorization: Bearer <token> or X-MCP-Token header required" : "open",
                methods = new[] { "initialize", "tools/list", "tools/call", "resources/list", "resources/read", "prompts/list", "prompts/get", "ping" },
                catalogSummary = new
                {
                    tools = catalog.ToolCount,
                    allowedTools = catalog.AllowedToolCount,
                    resources = catalog.ResourceCount,
                    prompts = catalog.PromptCount
                }
            });
        });

        app.MapPost("/mcp", async (HttpContext ctx, McpProtocolHandler mcp, CancellationToken ct) =>
        {
            var auth = ctx.Request.Headers.Authorization.FirstOrDefault();
            var tok = ctx.Request.Headers["X-MCP-Token"].FirstOrDefault();
            if (!mcp.ValidateToken(auth, tok))
            {
                ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
                await ctx.Response.WriteAsJsonAsync(new { error = "Invalid or missing MCP Access Token." }, ct);
                return;
            }

            using var reader = new StreamReader(ctx.Request.Body);
            var raw = await reader.ReadToEndAsync(ct);
            var json = JsonNode.Parse(raw)?.AsObject();
            if (json is null)
            {
                ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
                await ctx.Response.WriteAsJsonAsync(new { error = "Invalid JSON-RPC payload." }, ct);
                return;
            }

            var method = json["method"]?.GetValue<string>() ?? string.Empty;
            var hasId = json.ContainsKey("id") && json["id"] is not null;
            var response = await mcp.HandleJsonRpcAsync(json, ct);

            if (!hasId && method.StartsWith("notifications/", StringComparison.OrdinalIgnoreCase))
            {
                ctx.Response.StatusCode = StatusCodes.Status202Accepted;
                return;
            }

            ctx.Response.ContentType = "application/json";
            await ctx.Response.WriteAsync(response.ToJsonString(), ct);
        });

        app.MapGet("/api/health", () => Results.Ok(new
        {
            status = "healthy",
            product = "TabularStudio",
            version = "1.0.0",
            runtime = Environment.Version.ToString()
        }));

        // SPA fallback for React frontend
        app.MapFallback(async ctx =>
        {
            var indexPath = Path.Combine(app.Environment.WebRootPath ?? "", "index.html");
            if (File.Exists(indexPath))
            {
                ctx.Response.ContentType = "text/html";
                await ctx.Response.SendFileAsync(indexPath);
                return;
            }
            ctx.Response.StatusCode = 404;
            await ctx.Response.WriteAsync("TabularStudio API is running. Build TabularStudio.Web to serve the IDE frontend.");
        });

        return app;
    }
}

public partial class Program
{
    public static void Main(string[] args)
    {
        var listenUrl = Environment.GetEnvironmentVariable("TABULARSTUDIO_URL") ?? "http://127.0.0.1:5280";
        var app = ServerHostFactory.CreateApp(args, listenUrl);
        app.Run();
    }
}
