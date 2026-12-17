using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using TabularStudio.AI.Governance;
using TabularStudio.AI.Tools;

namespace TabularStudio.AI.Providers;

public enum AiProviderType
{
    LocalBuiltIn,
    OpenAI,
    Anthropic,
    AzureOpenAI,
    CustomOpenAICompatible
}

public sealed class AiProviderSettings
{
    public AiProviderType Provider { get; set; } = AiProviderType.LocalBuiltIn;
    public string ApiKey { get; set; } = string.Empty;
    public string Endpoint { get; set; } = string.Empty;
    public string ModelName { get; set; } = "gpt-4o";
    public string? OrganizationId { get; set; }
    public PermissionGrants Permissions { get; set; } = new();
}

public sealed record AiSkillInfo(string Id, string Name, string Description, string Instructions);

public sealed record AiToolTrace(string ToolName, string ArgumentsJson, bool Success, string OutputPreview, bool MutatedModel);

public sealed record AiChatMessage(string Role, string Content, DateTimeOffset Timestamp, IReadOnlyList<AiToolTrace>? ToolTraces = null);

public sealed record AiChatResponse(
    AiChatMessage AssistantMessage,
    bool ModelWasModified,
    int PromptTokens,
    int CompletionTokens);

/// <summary>
/// Multi-provider Semantic Modeling AI Assistant supporting OpenAI, Anthropic, Azure OpenAI,
/// Custom OpenAI-compatible gateways, AND a zero-key Local Built-In Semantic Assistant mode
/// that runs real model tools (BPA, DAX analysis/formatting, overview, search, C# scripting).
/// </summary>
public sealed class AiChatService
{
    private readonly TabularAiToolSuite _toolSuite;
    private readonly GovernancePolicy _policy;
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(90) };
    private readonly List<AiChatMessage> _history = [];

    public AiChatService(TabularAiToolSuite toolSuite, GovernancePolicy policy)
    {
        _toolSuite = toolSuite;
        _policy = policy;
    }

    public AiProviderSettings Settings { get; } = new();
    public IReadOnlyList<AiChatMessage> History => _history;

    public static IReadOnlyList<AiSkillInfo> BuiltInSkills { get; } =
    [
        new("model-design", "Semantic Model Design", "Star schema, relationships, date tables, calculation groups, naming conventions.",
            "Enforce star schema (facts + dimensions), single-direction 1:* relationships, dedicated Date table, explicit measures, and clear display folders."),
        new("bpa", "Best Practice Analyzer", "Audit semantic model quality via BPA rules and propose fixes.",
            "Run get_bpa_rule_results, group findings by severity and category, and propose safe C# fixes."),
        new("dax-querying", "DAX Querying & Optimization", "Write, format, validate, and optimize DAX measures and queries.",
            "Qualify column refs ('Table'[Col]), never qualify measure refs ([Measure]), prefer DIVIDE() over '/', and use VAR/RETURN."),
        new("model-modification", "Model Modification via C#", "Automate batch model changes via Roslyn C# scripts with atomic Undo.",
            "Call execute_csharp_script with idempotent C# scripts on Model and summarize the returned diff."),
        new("optimize-model", "VertiPaq Size Optimization", "Analyze memory hotspots and reduce RAM footprint.",
            "Inspect get_vpax_stats, disable IsAvailableInMdx on hidden keys, eliminate unnecessary calculated columns and Double types."),
        new("udf", "DAX User-Defined Functions", "Author parameterized DAX UDFs with namespaces (compat 1702+).",
            "Use dotted namespace conventions (Area.SubArea.FnName) and explicit VAL/EXPR parameter types.")
    ];

    public void ClearHistory() => _history.Clear();

    public async Task<AiChatResponse> SendMessageAsync(string userMessage, string? activeSkillId = null, string? locale = null, CancellationToken ct = default)
    {
        if (_policy.DisableAi)
            throw new InvalidOperationException("AI Assistant is disabled by enterprise policy.");

        _history.Add(new AiChatMessage("user", userMessage, DateTimeOffset.UtcNow));

        if (Settings.Provider == AiProviderType.LocalBuiltIn || string.IsNullOrWhiteSpace(Settings.ApiKey))
        {
            return await HandleLocalAssistantAsync(userMessage, activeSkillId, locale, ct);
        }

        if (Settings.Provider == AiProviderType.Anthropic)
        {
            return await HandleAnthropicAsync(userMessage, activeSkillId, locale, ct);
        }

        return await HandleOpenAiCompatibleAsync(userMessage, activeSkillId, locale, ct);
    }

    private string BuildSystemPrompt(string? activeSkillId, string? locale)
    {
        var sb = new StringBuilder();
        sb.AppendLine("You are the TabularStudio AI Assistant: an expert in Power BI, Microsoft Fabric, Analysis Services, DAX, Power Query M, TMDL, and semantic model architecture.");
        sb.AppendLine("Use your available tools to inspect the live semantic model before answering. When asked to modify the model, call execute_csharp_script so changes run in a single Undo step.");
        if (!string.IsNullOrWhiteSpace(locale))
            sb.AppendLine($"Respond in the user's active UI language ({locale}).");
        if (!string.IsNullOrWhiteSpace(activeSkillId))
        {
            var skill = BuiltInSkills.FirstOrDefault(s => s.Id.Equals(activeSkillId, StringComparison.OrdinalIgnoreCase));
            if (skill is not null)
                sb.AppendLine($"\nActive Skill [{skill.Name}]: {skill.Instructions}");
        }
        return sb.ToString();
    }

    private async Task<AiChatResponse> HandleOpenAiCompatibleAsync(string userMessage, string? skillId, string? locale, CancellationToken ct)
    {
        var traces = new List<AiToolTrace>();
        bool mutated = false;
        int promptTokens = 0, completionTokens = 0;

        string url = Settings.Provider switch
        {
            AiProviderType.AzureOpenAI => Settings.Endpoint.TrimEnd('/'),
            AiProviderType.CustomOpenAICompatible when !string.IsNullOrWhiteSpace(Settings.Endpoint)
                => Settings.Endpoint.TrimEnd('/') + (Settings.Endpoint.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase) ? "" : "/chat/completions"),
            _ => string.IsNullOrWhiteSpace(Settings.Endpoint)
                ? "https://api.openai.com/v1/chat/completions"
                : Settings.Endpoint.TrimEnd('/') + "/chat/completions"
        };

        var messages = new JsonArray
        {
            new JsonObject { ["role"] = "system", ["content"] = BuildSystemPrompt(skillId, locale) }
        };
        foreach (var h in _history.TakeLast(12))
            messages.Add(new JsonObject { ["role"] = h.Role, ["content"] = h.Content });

        var tools = new JsonArray();
        foreach (var spec in _toolSuite.GetToolSpecs())
        {
            if (!Settings.Permissions.Allows(spec.RequiredResource, spec.RequiredAccess)) continue;
            tools.Add(new JsonObject
            {
                ["type"] = "function",
                ["function"] = new JsonObject
                {
                    ["name"] = spec.Name,
                    ["description"] = spec.Description,
                    ["parameters"] = spec.InputSchema.DeepClone()
                }
            });
        }

        string finalReply = string.Empty;

        for (int round = 0; round < 5; round++)
        {
            var body = new JsonObject
            {
                ["model"] = Settings.ModelName,
                ["messages"] = messages.DeepClone(),
                ["tools"] = tools.DeepClone()
            };

            using var req = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json")
            };
            if (Settings.Provider == AiProviderType.AzureOpenAI)
                req.Headers.Add("api-key", Settings.ApiKey);
            else
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Settings.ApiKey);
            if (!string.IsNullOrWhiteSpace(Settings.OrganizationId))
                req.Headers.Add("OpenAI-Organization", Settings.OrganizationId);

            using var resp = await _http.SendAsync(req, ct);
            var raw = await resp.Content.ReadAsStringAsync(ct);
            if (!resp.IsSuccessStatusCode)
                throw new HttpRequestException($"AI provider returned {(int)resp.StatusCode}: {raw}");

            var doc = JsonNode.Parse(raw)!.AsObject();
            if (doc["usage"] is JsonObject usage)
            {
                promptTokens += usage["prompt_tokens"]?.GetValue<int>() ?? 0;
                completionTokens += usage["completion_tokens"]?.GetValue<int>() ?? 0;
            }

            var msgObj = doc["choices"]![0]!["message"]!.AsObject();
            var toolCalls = msgObj["tool_calls"]?.AsArray();

            if (toolCalls is null || toolCalls.Count == 0)
            {
                finalReply = msgObj["content"]?.GetValue<string>() ?? string.Empty;
                break;
            }

            messages.Add(msgObj.DeepClone());
            foreach (var tc in toolCalls.OfType<JsonObject>())
            {
                var tcId = tc["id"]?.GetValue<string>() ?? Guid.NewGuid().ToString("N");
                var fnName = tc["function"]!["name"]!.GetValue<string>();
                var fnArgsStr = tc["function"]!["arguments"]?.GetValue<string>() ?? "{}";
                var fnArgs = JsonNode.Parse(fnArgsStr)?.AsObject();

                var exec = await _toolSuite.InvokeAsync(fnName, fnArgs, Settings.Permissions, _policy, "AiChat", ct);
                if (exec.MutatedModel) mutated = true;
                traces.Add(new AiToolTrace(fnName, fnArgsStr, exec.Success, Truncate(exec.ContentJson, 300), exec.MutatedModel));

                messages.Add(new JsonObject
                {
                    ["role"] = "tool",
                    ["tool_call_id"] = tcId,
                    ["content"] = exec.ContentJson
                });
            }
        }

        var assistantMsg = new AiChatMessage("assistant", finalReply, DateTimeOffset.UtcNow, traces);
        _history.Add(assistantMsg);
        return new AiChatResponse(assistantMsg, mutated, promptTokens, completionTokens);
    }

    private async Task<AiChatResponse> HandleAnthropicAsync(string userMessage, string? skillId, string? locale, CancellationToken ct)
    {
        var traces = new List<AiToolTrace>();
        bool mutated = false;
        int inputTok = 0, outputTok = 0;

        var url = string.IsNullOrWhiteSpace(Settings.Endpoint)
            ? "https://api.anthropic.com/v1/messages"
            : Settings.Endpoint.TrimEnd('/') + "/v1/messages";

        var messages = new JsonArray();
        foreach (var h in _history.TakeLast(12))
            messages.Add(new JsonObject { ["role"] = h.Role, ["content"] = h.Content });

        var tools = new JsonArray();
        foreach (var spec in _toolSuite.GetToolSpecs())
        {
            if (!Settings.Permissions.Allows(spec.RequiredResource, spec.RequiredAccess)) continue;
            tools.Add(new JsonObject
            {
                ["name"] = spec.Name,
                ["description"] = spec.Description,
                ["input_schema"] = spec.InputSchema.DeepClone()
            });
        }

        string finalReply = string.Empty;
        for (int round = 0; round < 5; round++)
        {
            var body = new JsonObject
            {
                ["model"] = string.IsNullOrWhiteSpace(Settings.ModelName) ? "claude-sonnet-4-6" : Settings.ModelName,
                ["max_tokens"] = 4096,
                ["system"] = BuildSystemPrompt(skillId, locale),
                ["messages"] = messages.DeepClone(),
                ["tools"] = tools.DeepClone()
            };

            using var req = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json")
            };
            req.Headers.Add("x-api-key", Settings.ApiKey);
            req.Headers.Add("anthropic-version", "2023-06-01");

            using var resp = await _http.SendAsync(req, ct);
            var raw = await resp.Content.ReadAsStringAsync(ct);
            if (!resp.IsSuccessStatusCode)
                throw new HttpRequestException($"Anthropic returned {(int)resp.StatusCode}: {raw}");

            var doc = JsonNode.Parse(raw)!.AsObject();
            if (doc["usage"] is JsonObject u)
            {
                inputTok += u["input_tokens"]?.GetValue<int>() ?? 0;
                outputTok += u["output_tokens"]?.GetValue<int>() ?? 0;
            }

            var contentArr = doc["content"]!.AsArray();
            var toolUses = contentArr.OfType<JsonObject>().Where(c => c["type"]?.GetValue<string>() == "tool_use").ToList();
            var textBlocks = contentArr.OfType<JsonObject>().Where(c => c["type"]?.GetValue<string>() == "text").Select(c => c["text"]?.GetValue<string>() ?? "");

            if (toolUses.Count == 0)
            {
                finalReply = string.Join("\n", textBlocks);
                break;
            }

            messages.Add(new JsonObject { ["role"] = "assistant", ["content"] = contentArr.DeepClone() });
            var toolResults = new JsonArray();
            foreach (var tu in toolUses)
            {
                var id = tu["id"]!.GetValue<string>();
                var name = tu["name"]!.GetValue<string>();
                var input = tu["input"]?.AsObject();
                var exec = await _toolSuite.InvokeAsync(name, input, Settings.Permissions, _policy, "AiChat", ct);
                if (exec.MutatedModel) mutated = true;
                traces.Add(new AiToolTrace(name, input?.ToJsonString() ?? "{}", exec.Success, Truncate(exec.ContentJson, 300), exec.MutatedModel));
                toolResults.Add(new JsonObject
                {
                    ["type"] = "tool_result",
                    ["tool_use_id"] = id,
                    ["content"] = exec.ContentJson
                });
            }
            messages.Add(new JsonObject { ["role"] = "user", ["content"] = toolResults });
        }

        var msg = new AiChatMessage("assistant", finalReply, DateTimeOffset.UtcNow, traces);
        _history.Add(msg);
        return new AiChatResponse(msg, mutated, inputTok, outputTok);
    }

    /// <summary>
    /// Built-in deterministic semantic assistant that executes real model tools even when no external LLM API key is configured.
    /// </summary>
    private async Task<AiChatResponse> HandleLocalAssistantAsync(string prompt, string? skillId, string? locale, CancellationToken ct)
    {
        bool isZh = string.IsNullOrWhiteSpace(locale) || locale.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
        var lower = prompt.ToLowerInvariant();
        var traces = new List<AiToolTrace>();
        bool mutated = false;
        var sb = new StringBuilder();

        if (lower.Contains("bpa") || lower.Contains("best practice") || lower.Contains("最佳") || lower.Contains("检查") || lower.Contains("问题"))
        {
            var res = await _toolSuite.InvokeAsync("get_bpa_rule_results", null, Settings.Permissions, _policy, "AiChat", ct);
            traces.Add(new AiToolTrace("get_bpa_rule_results", "{}", res.Success, Truncate(res.ContentJson, 240), false));
            var doc = JsonNode.Parse(res.ContentJson)!;
            var violations = doc["Violations"]?.AsArray();
            sb.AppendLine(isZh
                ? $"### Best Practice Analyzer 审查结果（共发现 **{violations?.Count ?? 0}** 项问题）"
                : $"### Best Practice Analyzer Audit (**{violations?.Count ?? 0}** findings)");
            if (violations is not null)
            {
                foreach (var v in violations.OfType<JsonObject>().Take(12))
                    sb.AppendLine($"- **[Severity {v["Severity"]}] {v["RuleName"]}** → `{v["ObjectPath"]}`");
            }
        }
        else if (lower.Contains("format") || lower.Contains("格式化"))
        {
            var code = "int n = 0; foreach (var m in Model.AllMeasures) { var f = FormatDax(m.Expression); if (f != m.Expression) { m.Expression = f; n++; } } Output($\"Formatted {n} measures.\");";
            var args = new JsonObject { ["code"] = code, ["description"] = "AI: Format all DAX measures" };
            var res = await _toolSuite.InvokeAsync("execute_csharp_script", args, Settings.Permissions, _policy, "AiChat", ct);
            traces.Add(new AiToolTrace("execute_csharp_script", args.ToJsonString(), res.Success, Truncate(res.ContentJson, 240), res.MutatedModel));
            mutated = res.MutatedModel;
            sb.AppendLine(res.Success
                ? (isZh ? "已通过 Roslyn C# 脚本完成所有度量值的离线 DAX 格式化（已记录为单步 Undo，可随时撤销）。" : "Formatted all model DAX measures via Roslyn C# script (recorded as a single atomic Undo step).")
                : (isZh ? $"执行失败：{res.Error}" : $"Execution failed: {res.Error}"));
        }
        else if (lower.Contains("error") || lower.Contains("diagnostic") || lower.Contains("错误") || lower.Contains("语法"))
        {
            var res = await _toolSuite.InvokeAsync("get_model_messages", null, Settings.Permissions, _policy, "AiChat", ct);
            traces.Add(new AiToolTrace("get_model_messages", "{}", res.Success, Truncate(res.ContentJson, 240), false));
            var doc = JsonNode.Parse(res.ContentJson)!;
            var msgs = doc["messages"]?.AsArray();
            sb.AppendLine(isZh
                ? $"### 全模型 DAX 语义诊断（共 **{msgs?.Count ?? 0}** 条消息）"
                : $"### Model DAX Semantic Diagnostics (**{msgs?.Count ?? 0}** messages)");
            if (msgs is not null)
            {
                foreach (var m in msgs.OfType<JsonObject>().Take(12))
                    sb.AppendLine($"- `[{m["Code"]}]` **{m["ObjectPath"]}**: {m["Message"]}");
            }
        }
        else if (lower.Contains("optimiz") || lower.Contains("performance") || lower.Contains("性能") || lower.Contains("瓶颈"))
        {
            var res = await _toolSuite.InvokeAsync("run_dax_optimizer", null, Settings.Permissions, _policy, "AiChat", ct);
            traces.Add(new AiToolTrace("run_dax_optimizer", "{}", res.Success, Truncate(res.ContentJson, 240), false));
            var doc = JsonNode.Parse(res.ContentJson)!;
            var issues = doc["Issues"]?.AsArray();
            sb.AppendLine(isZh
                ? $"### 本地 DAX 性能优化分析报告（健康评分：**{doc["HealthScore"]}/100**，共 **{issues?.Count ?? 0}** 项建议）"
                : $"### Local DAX Performance Optimizer (**Health Score: {doc["HealthScore"]}/100**, **{issues?.Count ?? 0}** recommendations)");
            if (issues is not null)
            {
                foreach (var iss in issues.OfType<JsonObject>().Take(10))
                    sb.AppendLine($"- **[{iss["Priority"]}] {iss["RuleCode"]}** {iss["Title"]} → `{iss["ObjectPath"]}`");
            }
        }
        else if (lower.Contains("kb") || lower.Contains("知识") || lower.Contains("docs") || lower.Contains("tmdl") || lower.Contains("direct lake"))
        {
            var args = new JsonObject { ["query"] = prompt };
            var res = await _toolSuite.InvokeAsync("search_knowledge_base", args, Settings.Permissions, _policy, "AiChat", ct);
            traces.Add(new AiToolTrace("search_knowledge_base", args.ToJsonString(), res.Success, Truncate(res.ContentJson, 240), false));
            var doc = JsonNode.Parse(res.ContentJson)!;
            var hits = doc["hits"]?.AsArray();
            sb.AppendLine(isZh
                ? $"### 本地 SQLite FTS5 知识库检索（匹配 **{hits?.Count ?? 0}** 篇文档）"
                : $"### Local SQLite FTS5 Knowledge Base (**{hits?.Count ?? 0}** articles found)");
            if (hits is not null)
            {
                foreach (var h in hits.OfType<JsonObject>().Take(6))
                    sb.AppendLine($"- `[{h["Category"]}]` **{h["Title"]}**: {h["Snippet"]}");
            }
        }
        else if (lower.Contains("vpax") || lower.Contains("内存") || lower.Contains("size") || lower.Contains("优化"))
        {
            var res = await _toolSuite.InvokeAsync("get_vpax_stats", null, Settings.Permissions, _policy, "AiChat", ct);
            traces.Add(new AiToolTrace("get_vpax_stats", "{}", res.Success, Truncate(res.ContentJson, 240), false));
            var doc = JsonNode.Parse(res.ContentJson)!;
            sb.AppendLine(isZh
                ? $"### VertiPaq 模型体积分析（来源：`{doc["Source"]}`）"
                : $"### VertiPaq Model Size Analysis (Source: `{doc["Source"]}`)");
            sb.AppendLine(isZh
                ? $"- 总表数：**{doc["TableCount"]}** | 总列数：**{doc["ColumnCount"]}** | 关系数：**{doc["RelationshipCount"]}**"
                : $"- Tables: **{doc["TableCount"]}** | Columns: **{doc["ColumnCount"]}** | Relationships: **{doc["RelationshipCount"]}**");
            if (doc["Tables"] is JsonArray arr)
            {
                foreach (var t in arr.OfType<JsonObject>().Take(8))
                    sb.AppendLine(isZh
                        ? $"- 表 `{t["TableName"]}`：{t["ColumnCount"]} 列，占比 {t["PercentOfModel"]}%"
                        : $"- Table `{t["TableName"]}`: {t["ColumnCount"]} cols, {t["PercentOfModel"]}% share");
            }
        }
        else
        {
            var res = await _toolSuite.InvokeAsync("get_model_overview", null, Settings.Permissions, _policy, "AiChat", ct);
            traces.Add(new AiToolTrace("get_model_overview", "{}", res.Success, Truncate(res.ContentJson, 240), false));
            var doc = JsonNode.Parse(res.ContentJson)!;
            var tables = doc["tables"]?.AsArray();
            var rels = doc["relationships"]?.AsArray();
            sb.AppendLine(isZh
                ? $"### 当前语义模型概览：`{doc["Name"]}` (Compat `{doc["CompatibilityLevel"]}`)"
                : $"### Semantic Model Overview: `{doc["Name"]}` (Compat `{doc["CompatibilityLevel"]}`)");
            sb.AppendLine(isZh
                ? $"- 共 **{tables?.Count ?? 0}** 张表、**{rels?.Count ?? 0}** 条关系。"
                : $"- **{tables?.Count ?? 0}** tables and **{rels?.Count ?? 0}** relationships.");
            if (tables is not null)
            {
                foreach (var t in tables.OfType<JsonObject>())
                    sb.AppendLine(isZh
                        ? $"  - **{t["Name"]}** ({t["TableGroup"] ?? "常规"}): {t["columns"]} 列 / {t["measures"]} 度量值"
                        : $"  - **{t["Name"]}** ({t["TableGroup"] ?? "General"}): {t["columns"]} cols / {t["measures"]} measures");
            }
            sb.AppendLine(isZh
                ? "\n> 当前运行在**本地零密钥内置模式**（支持自动调用 BPA 审查、DAX 性能优化、知识库检索与一键格式化）。在上方配置 **OpenAI / Anthropic / Azure OpenAI / 自定义端点 API Key** 后，可解锁全功能自由对话与自动脚本建模。"
                : "\n> Running in **Local Built-In Mode** (zero API key). Configure **OpenAI / Anthropic / Azure OpenAI / Custom Endpoint** under Provider Config to unlock full free-form LLM modeling.");
        }

        var assistantMsg = new AiChatMessage("assistant", sb.ToString().Trim(), DateTimeOffset.UtcNow, traces);
        _history.Add(assistantMsg);
        return new AiChatResponse(assistantMsg, mutated, 0, 0);
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max] + "...";
}
