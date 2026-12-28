using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TabularStudio.AI.Governance;
using TabularStudio.Bpa.Optimizer;
using TabularStudio.Bpa.Rules;
using TabularStudio.Bpa.VertiPaq;
using TabularStudio.Connectivity.Abstractions;
using TabularStudio.Connectivity.AnalysisServices;
using TabularStudio.Core.Model;
using TabularStudio.Core.Serialization;
using TabularStudio.Core.TomBridge;
using TabularStudio.Dax.Analyzer;
using TabularStudio.Dax.Formatter;
using TabularStudio.Dax.Refactoring;
using TabularStudio.Scripting.Engine;

namespace TabularStudio.AI.Tools;

public sealed partial class TabularAiToolSuite
{
    private async Task<AiToolExecutionResult> DispatchToolAsync(
        string toolName,
        JsonObject args,
        GovernancePolicy policy,
        string surface,
        CancellationToken ct)
    {
        var model = _workspace.GetCurrentModel();

        switch (toolName)
        {
            // =========================================================================
            // 1. INSPECTION & DISCOVERY
            // =========================================================================
            case "workspace_info":
            {
                var undo = _workspace.GetUndoManager();
                var payload = new
                {
                    version = _workspace.Version,
                    modelName = model.Name,
                    databaseName = model.DatabaseName,
                    compatibilityLevel = model.CompatibilityLevel,
                    culture = model.Culture,
                    defaultMode = model.DefaultMode.ToString(),
                    sourceType = model.SourceType.ToString(),
                    sourcePath = model.SourcePath,
                    connectedServer = _workspace.GetConnectedServer(),
                    canUndo = undo.CanUndo,
                    canRedo = undo.CanRedo,
                    undoSteps = undo.UndoCount,
                    nextUndo = undo.NextUndoDescription
                };
                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded");
                return Ok(payload);
            }

            case "get_model_overview":
            {
                var payload = new
                {
                    model.Name,
                    model.DatabaseName,
                    model.CompatibilityLevel,
                    model.Culture,
                    defaultMode = model.DefaultMode.ToString(),
                    model.DiscourageImplicitMeasures,
                    connectedServer = _workspace.GetConnectedServer(),
                    dataSources = model.DataSources.Select(d => new
                    {
                        d.Id,
                        d.Name,
                        d.Type,
                        d.Provider,
                        d.ImpersonationMode,
                        d.Description
                    }),
                    tables = model.Tables.Select(t => new
                    {
                        t.Id,
                        t.Name,
                        t.TableGroup,
                        t.DataCategory,
                        t.IsHidden,
                        t.IsCalculationGroup,
                        columns = t.Columns.Count,
                        measures = t.Measures.Count,
                        hierarchies = t.Hierarchies.Count,
                        partitions = t.Partitions.Count
                    }),
                    relationships = model.Relationships.Select(r => new
                    {
                        r.Id,
                        summary = $"{r.FromTable}[{r.FromColumn}] ({r.FromCardinality}) -> {r.ToTable}[{r.ToColumn}] ({r.ToCardinality})",
                        crossFilter = r.CrossFilteringBehavior.ToString(),
                        securityFilter = r.SecurityFilteringBehavior.ToString(),
                        r.IsActive
                    }),
                    roles = model.Roles.Select(r => new { r.Name, permission = r.ModelPermission.ToString(), filters = r.TablePermissions.Count }),
                    perspectives = model.Perspectives.Select(p => p.Name),
                    functions = model.Functions.Select(f => f.Name)
                };
                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded");
                return Ok(payload);
            }

            case "list_tables_and_columns":
            {
                var filterTable = GetStr(args, "tableName");
                var tables = string.IsNullOrWhiteSpace(filterTable)
                    ? model.Tables
                    : model.Tables.Where(t => t.Name.Equals(filterTable, StringComparison.OrdinalIgnoreCase)).ToList();

                var payload = tables.Select(t => new
                {
                    t.Name,
                    t.TableGroup,
                    t.DataCategory,
                    t.IsHidden,
                    t.IsCalculationGroup,
                    columns = t.Columns
                        .Where(c => !c.Name.StartsWith("RowNumber-", StringComparison.OrdinalIgnoreCase))
                        .Select(c => new
                        {
                            c.Name,
                            dataType = c.DataType.ToString(),
                            columnType = c.ColumnType.ToString(),
                            c.DataCategory,
                            summarizeBy = c.SummarizeBy.ToString(),
                            c.SortByColumn,
                            c.FormatString,
                            c.IsHidden,
                            c.IsKey
                        }),
                    measures = t.Measures.Select(m => new
                    {
                        m.Name,
                        m.DisplayFolder,
                        m.FormatString,
                        m.IsHidden,
                        m.Expression
                    })
                });
                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded");
                return Ok(new { tableCount = tables.Count, tables = payload });
            }

            case "search_model":
            {
                var q = GetStr(args, "query") ?? "";
                var hits = new List<object>();
                foreach (var ds in model.DataSources.Where(d => Matches(d.Name, q) || Matches(d.ConnectionString, q) || Matches(d.Description, q)))
                    hits.Add(new { type = "DataSource", ds.Id, ds.Name, ds.Type, ds.Provider });
                foreach (var t in model.Tables)
                {
                    if (Matches(t.Name, q) || Matches(t.Description, q) || Matches(t.TableGroup, q))
                        hits.Add(new { type = "Table", t.Id, t.Name, t.TableGroup, t.DataCategory, t.Description });
                    foreach (var m in t.Measures.Where(m => Matches(m.Name, q) || Matches(m.Expression, q) || Matches(m.Description, q) || Matches(m.DisplayFolder, q)))
                        hits.Add(new { type = "Measure", m.Id, table = t.Name, m.Name, m.DisplayFolder, m.FormatString, m.Expression });
                    foreach (var c in t.Columns.Where(c => Matches(c.Name, q) || Matches(c.Expression, q) || Matches(c.Description, q)))
                        hits.Add(new { type = "Column", c.Id, table = t.Name, c.Name, dataType = c.DataType.ToString(), c.IsHidden });
                }
                foreach (var r in model.Relationships.Where(r => Matches(r.FromTable, q) || Matches(r.ToTable, q) || Matches(r.FromColumn, q) || Matches(r.ToColumn, q)))
                    hits.Add(new { type = "Relationship", r.Id, from = $"{r.FromTable}[{r.FromColumn}]", to = $"{r.ToTable}[{r.ToColumn}]", r.IsActive });
                foreach (var role in model.Roles.Where(r => Matches(r.Name, q) || Matches(r.Description, q)))
                    hits.Add(new { type = "Role", role.Id, role.Name, permission = role.ModelPermission.ToString() });
                foreach (var f in model.Functions.Where(f => Matches(f.Name, q) || Matches(f.Expression, q)))
                    hits.Add(new { type = "Function", f.Id, f.Name, f.Expression });
                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded", $"query={q}, hits={hits.Count}");
                return Ok(new { query = q, count = hits.Count, results = hits.Take(80) });
            }

            case "get_object_details":
            {
                var name = RequireStr(args, "name");
                var tableHint = GetStr(args, "tableName");

                var byId = model.FindById(name);
                if (byId is not null)
                {
                    _auditLog.Record(surface, "ToolCall", toolName, "Succeeded", $"id={name}");
                    return Ok(byId);
                }

                if (!string.IsNullOrWhiteSpace(tableHint))
                {
                    var tbl = model.GetTable(tableHint) ?? throw new KeyNotFoundException($"Table '{tableHint}' not found.");
                    var child = (TabularObject?)tbl.Measures.FirstOrDefault(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                        ?? (TabularObject?)tbl.Columns.FirstOrDefault(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                        ?? (TabularObject?)tbl.Partitions.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                        ?? (TabularObject?)tbl.Hierarchies.FirstOrDefault(h => h.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                        ?? tbl.CalculationGroup?.CalculationItems.FirstOrDefault(ci => ci.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                    if (child is not null)
                    {
                        _auditLog.Record(surface, "ToolCall", toolName, "Succeeded", $"{tableHint}.{name}");
                        return Ok(child);
                    }
                }

                TabularObject? found =
                    (TabularObject?)model.GetTable(name)
                    ?? (TabularObject?)model.AllMeasures.FirstOrDefault(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                    ?? (TabularObject?)model.DataSources.FirstOrDefault(d => d.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                    ?? (TabularObject?)model.Roles.FirstOrDefault(r => r.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                    ?? (TabularObject?)model.Perspectives.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                    ?? (TabularObject?)model.Functions.FirstOrDefault(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                    ?? (TabularObject?)model.AllColumns.FirstOrDefault(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                    ?? (TabularObject?)model.AllHierarchies.FirstOrDefault(h => h.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                    ?? model.AllPartitions.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

                if (found is null)
                    return Fail($"Object '{name}' not found. Available tables: {string.Join(", ", model.Tables.Select(t => t.Name))}.");

                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded", $"{found.ObjectType}:{found.Name}");
                return Ok(found);
            }

            case "get_model_messages":
            {
                var msgs = DaxSemanticAnalyzer.AnalyzeEntireModel(model);
                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded", $"messages={msgs.Count}");
                return Ok(new { count = msgs.Count, messages = msgs });
            }

            case "get_dependencies":
            {
                var focus = GetStr(args, "focusObject");
                var graph = DaxSemanticAnalyzer.BuildDependencyGraph(model, focus);
                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded");
                return Ok(graph);
            }

            case "get_vpax_stats":
            {
                var stats = VertiPaqAnalyzerService.EstimateFromMetadata(model);
                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded");
                return Ok(stats);
            }

            case "run_dax_optimizer":
            {
                var report = DaxPerformanceOptimizerService.AnalyzeModel(model);
                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded", $"score={report.HealthScore}, issues={report.Issues.Count}");
                return Ok(report);
            }

            case "search_knowledge_base":
            {
                var q = RequireStr(args, "query");
                var hits = _kb.Search(q, 8);
                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded", $"query={q}, hits={hits.Count}");
                return Ok(new { query = q, count = hits.Count, hits });
            }

            // =========================================================================
            // 2. MEASURES & TIME INTELLIGENCE
            // =========================================================================
            case "create_measure":
            {
                var tableName = RequireStr(args, "tableName");
                var name = RequireStr(args, "name");
                var rawExpr = RequireStr(args, "expression");
                var autoFormat = GetBool(args, "autoFormatDax") ?? true;
                var expr = autoFormat ? DaxFormatter.Format(rawExpr) : rawExpr;

                var created = _workspace.Mutate($"MCP: Create Measure '{name}' on '{tableName}'", m =>
                {
                    var tbl = FindTableOrThrow(m, tableName);
                    if (m.AllMeasures.Any(ms => ms.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                        throw new InvalidOperationException($"Measure '{name}' already exists in the model. Use update_measure to modify it.");

                    var measure = tbl.AddMeasure(
                        name,
                        expr,
                        GetStr(args, "displayFolder"),
                        GetStr(args, "formatString"),
                        GetStr(args, "description"));
                    if (GetBool(args, "isHidden") is { } h) measure.IsHidden = h;
                    if (GetStr(args, "formatStringExpression") is { } fse) measure.FormatStringExpression = fse;
                    if (GetStr(args, "detailRowsExpression") is { } dre) measure.DetailRowsExpression = dre;
                    return measure;
                });

                var validation = DaxSemanticAnalyzer.Analyze(created.Expression, _workspace.GetCurrentModel(), tableName);
                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded", $"{tableName}[{name}]");
                return Ok(new { created, daxValidation = validation }, mutated: true);
            }

            case "update_measure":
            {
                var name = RequireStr(args, "name");
                var tableHint = GetStr(args, "tableName");
                var autoFormat = GetBool(args, "autoFormatDax") ?? false;

                var updated = _workspace.Mutate($"MCP: Update Measure '{name}'", m =>
                {
                    var target = m.FindById(name) as TabularMeasure
                        ?? (!string.IsNullOrWhiteSpace(tableHint)
                            ? FindTableOrThrow(m, tableHint).Measures.FirstOrDefault(ms => ms.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                            : m.AllMeasures.FirstOrDefault(ms => ms.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                        ?? throw new KeyNotFoundException($"Measure '{name}' not found.");

                    if (GetStr(args, "newName") is { Length: > 0 } nn) target.Name = nn.Trim();
                    if (GetStr(args, "expression") is { } ex) target.Expression = autoFormat ? DaxFormatter.Format(ex) : ex;
                    if (args.ContainsKey("formatString")) target.FormatString = GetStr(args, "formatString");
                    if (args.ContainsKey("displayFolder")) target.DisplayFolder = GetStr(args, "displayFolder");
                    if (args.ContainsKey("description")) target.Description = GetStr(args, "description");
                    if (GetBool(args, "isHidden") is { } h) target.IsHidden = h;
                    if (args.ContainsKey("formatStringExpression")) target.FormatStringExpression = GetStr(args, "formatStringExpression");
                    if (args.ContainsKey("detailRowsExpression")) target.DetailRowsExpression = GetStr(args, "detailRowsExpression");
                    return target;
                });

                var validation = DaxSemanticAnalyzer.Analyze(updated.Expression, _workspace.GetCurrentModel(), updated.TableName);
                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded", $"{updated.TableName}[{updated.Name}]");
                return Ok(new { updated, daxValidation = validation }, mutated: true);
            }

            case "generate_time_intelligence":
            {
                var mode = RequireStr(args, "mode").ToLowerInvariant();
                var metrics = GetStringList(args, "metrics");
                if (metrics.Count == 0)
                    metrics = ["YTD", "QTD", "MTD", "PY", "YoY", "YoY %", "PM", "MoM", "MoM %"];

                var lang = (GetStr(args, "language") ?? "en").ToLowerInvariant();
                var dateTableHint = GetStr(args, "dateTableName");
                var dateColHint = GetStr(args, "dateColumnName");
                var folder = GetStr(args, "displayFolder") ?? "Time Intelligence";
                var cgName = GetStr(args, "calcGroupName") ?? "Time Intelligence";

                var (dateTable, dateCol) = ResolveDateColumn(model, dateTableHint, dateColHint);
                var dateRef = $"'{dateTable.Name}'[{dateCol.Name}]";

                if (mode == "measures")
                {
                    var baseName = RequireStr(args, "baseMeasureName");
                    var createdList = _workspace.Mutate($"MCP: Generate Time Intelligence measures for [{baseName}]", m =>
                    {
                        var baseMeasure = m.AllMeasures.FirstOrDefault(ms => ms.Name.Equals(baseName, StringComparison.OrdinalIgnoreCase))
                            ?? throw new KeyNotFoundException($"Base measure '{baseName}' not found. Available measures: {string.Join(", ", m.AllMeasures.Select(x => x.Name))}.");
                        var tbl = FindTableOrThrow(m, baseMeasure.TableName);
                        var created = new List<TabularMeasure>();

                        foreach (var key in metrics)
                        {
                            var spec = ResolveTiMetric(key);
                            if (spec is null) continue;
                            var suffix = lang == "zh" ? spec.Value.ZhSuffix : spec.Value.EnSuffix;
                            var newName = $"{baseMeasure.Name} {suffix}";
                            if (m.AllMeasures.Any(ms => ms.Name.Equals(newName, StringComparison.OrdinalIgnoreCase)))
                                continue;

                            var expr = DaxFormatter.Format(spec.Value.BuildDax($"[{baseMeasure.Name}]", dateRef));
                            var fmt = spec.Value.IsPercent ? "+0.0%;-0.0%;0.0%" : (baseMeasure.FormatString ?? "#,0.00");
                            var added = tbl.AddMeasure(newName, expr, folder, fmt, $"{spec.Value.EnSuffix} ({spec.Value.ZhSuffix}) of [{baseMeasure.Name}] using {dateRef}");
                            created.Add(added);
                        }
                        return created;
                    });

                    _auditLog.Record(surface, "ToolCall", toolName, "Succeeded", $"measures={createdList.Count}, base={baseName}");
                    return Ok(new
                    {
                        mode = "measures",
                        baseMeasure = baseName,
                        dateColumn = dateRef,
                        createdCount = createdList.Count,
                        measures = createdList.Select(x => new { x.Id, x.TableName, x.Name, x.FormatString, x.DisplayFolder, x.Expression })
                    }, mutated: createdList.Count > 0);
                }
                else if (mode == "calcgroup")
                {
                    var cgTable = _workspace.Mutate($"MCP: Generate Time Intelligence Calculation Group '{cgName}'", m =>
                    {
                        m.DiscourageImplicitMeasures = true;
                        var existing = m.GetTable(cgName);
                        var tbl = existing is { IsCalculationGroup: true }
                            ? existing
                            : m.AddCalculationGroup(cgName, 10, "Time Calculation");
                        var cg = tbl.CalculationGroup!;

                        if (!cg.CalculationItems.Any(i => i.Name.Equals("Current", StringComparison.OrdinalIgnoreCase)))
                            cg.AddItem("Current", "SELECTEDMEASURE()", 0);

                        foreach (var key in metrics)
                        {
                            var spec = ResolveTiMetric(key);
                            if (spec is null) continue;
                            var itemName = lang == "zh" ? spec.Value.ZhSuffix : spec.Value.EnSuffix;
                            if (cg.CalculationItems.Any(i => i.Name.Equals(itemName, StringComparison.OrdinalIgnoreCase)))
                                continue;

                            var expr = DaxFormatter.Format(spec.Value.BuildDax("SELECTEDMEASURE()", dateRef));
                            var fmtExpr = spec.Value.IsPercent ? "\"+0.0%;-0.0%;0.0%\"" : null;
                            cg.AddItem(itemName, expr, cg.CalculationItems.Count, fmtExpr);
                        }
                        return tbl;
                    });

                    _auditLog.Record(surface, "ToolCall", toolName, "Succeeded", $"calcgroup={cgTable.Name}");
                    return Ok(new
                    {
                        mode = "calcgroup",
                        dateColumn = dateRef,
                        tableName = cgTable.Name,
                        items = cgTable.CalculationGroup!.CalculationItems.Select(i => new { i.Name, i.Ordinal, i.FormatStringExpression, i.Expression })
                    }, mutated: true);
                }
                else
                {
                    return Fail("Parameter 'mode' must be 'measures' or 'calcgroup'.");
                }
            }

            // =========================================================================
            // 3. TABLES, COLUMNS, PARTITIONS, CALC GROUPS & HIERARCHIES
            // =========================================================================
            case "create_table":
            {
                var name = RequireStr(args, "name");
                var created = _workspace.Mutate($"MCP: Create Table '{name}'", m =>
                {
                    if (m.GetTable(name) is not null)
                        throw new InvalidOperationException($"Table '{name}' already exists.");

                    var tbl = m.AddTable(name, GetStr(args, "description"), GetStr(args, "tableGroup"));
                    if (GetStr(args, "dataCategory") is { } dc) tbl.DataCategory = string.IsNullOrWhiteSpace(dc) ? null : dc;
                    if (GetBool(args, "isHidden") is { } h) tbl.IsHidden = h;

                    if (args["columns"] is JsonArray colArr)
                    {
                        foreach (var item in colArr.OfType<JsonObject>())
                        {
                            var colName = GetStr(item, "name");
                            if (string.IsNullOrWhiteSpace(colName)) continue;
                            var dt = Enum.TryParse<DataType>(GetStr(item, "dataType"), true, out var parsedDt) ? parsedDt : DataType.String;
                            var c = tbl.AddColumn(colName.Trim(), dt, GetStr(item, "sourceColumn") ?? colName.Trim(), GetBool(item, "isHidden") ?? false, GetStr(item, "formatString"));
                            if (GetStr(item, "summarizeBy") is { } sb && Enum.TryParse<SummarizeBy>(sb, true, out var parsedSb)) c.SummarizeBy = parsedSb;
                        }
                    }

                    if (GetStr(args, "daxExpression") is { Length: > 0 } dax)
                    {
                        tbl.AddPartition(name, PartitionSourceType.Calculated, DaxFormatter.Format(dax), ModeType.Import);
                    }
                    else if (GetStr(args, "sqlQuery") is { Length: > 0 } sql)
                    {
                        tbl.AddPartition(name, PartitionSourceType.Query, sql, ModeType.Import, GetStr(args, "dataSourceName"));
                    }
                    else if (GetStr(args, "mExpression") is { Length: > 0 } mExpr)
                    {
                        tbl.AddPartition(name, PartitionSourceType.M, mExpr, ModeType.Import);
                    }

                    return tbl;
                });

                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded", $"table={name}");
                return Ok(new { created }, mutated: true);
            }

            case "update_table":
            {
                var tableName = RequireStr(args, "tableName");
                var updated = _workspace.Mutate($"MCP: Update Table '{tableName}'", m =>
                {
                    var tbl = FindTableOrThrow(m, tableName);
                    if (GetStr(args, "newName") is { Length: > 0 } nn) tbl.Name = nn.Trim();
                    if (args.ContainsKey("description")) tbl.Description = GetStr(args, "description");
                    if (args.ContainsKey("tableGroup")) tbl.TableGroup = GetStr(args, "tableGroup");
                    if (args.ContainsKey("dataCategory")) tbl.DataCategory = string.IsNullOrWhiteSpace(GetStr(args, "dataCategory")) ? null : GetStr(args, "dataCategory");
                    if (GetBool(args, "isHidden") is { } h) tbl.IsHidden = h;
                    if (GetBool(args, "isPrivate") is { } p) tbl.IsPrivate = p;
                    if (GetStr(args, "storageMode") is { } sm && Enum.TryParse<ModeType>(sm, true, out var smv))
                    {
                        foreach (var pt in tbl.Partitions.Where(x => x.SourceType != PartitionSourceType.Calculated))
                            pt.Mode = smv;
                    }
                    if (GetInt(args, "precedence") is { } prec && tbl.CalculationGroup is not null) tbl.CalculationGroup.Precedence = prec;
                    return tbl;
                });

                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded", $"table={updated.Name}");
                return Ok(new { updated }, mutated: true);
            }

            case "mark_as_date_table":
            {
                var tableName = RequireStr(args, "tableName");
                var colHint = GetStr(args, "dateColumnName");
                var (tblName, keyCol) = _workspace.Mutate($"MCP: Mark '{tableName}' as Date Table", m =>
                {
                    var tbl = FindTableOrThrow(m, tableName);
                    tbl.DataCategory = "Time";
                    var col = !string.IsNullOrWhiteSpace(colHint)
                        ? tbl.Columns.FirstOrDefault(c => c.Name.Equals(colHint, StringComparison.OrdinalIgnoreCase))
                          ?? throw new KeyNotFoundException($"Column '{colHint}' not found in '{tbl.Name}'.")
                        : tbl.Columns.FirstOrDefault(c => c.DataType == DataType.DateTime)
                          ?? tbl.Columns.FirstOrDefault(c => c.Name.Contains("Date", StringComparison.OrdinalIgnoreCase));

                    if (col is not null)
                    {
                        foreach (var c in tbl.Columns) c.IsKey = false;
                        col.IsKey = true;
                        col.IsNullable = false;
                        col.IsUnique = true;
                    }
                    return (tbl.Name, col?.Name);
                });

                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded", $"{tblName} ({keyCol})");
                return Ok(new { tableName = tblName, dataCategory = "Time", dateKeyColumn = keyCol }, mutated: true);
            }

            case "create_column":
            {
                var tableName = RequireStr(args, "tableName");
                var name = RequireStr(args, "name");
                var dtStr = RequireStr(args, "dataType");
                var dt = Enum.TryParse<DataType>(dtStr, true, out var parsedDt) ? parsedDt : DataType.String;
                var isCalc = GetBool(args, "isCalculated") ?? false;

                var created = _workspace.Mutate($"MCP: Create Column '{tableName}[{name}]'", m =>
                {
                    var tbl = FindTableOrThrow(m, tableName);
                    if (tbl.Columns.Any(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                        throw new InvalidOperationException($"Column '{name}' already exists on table '{tbl.Name}'.");

                    TabularColumn col;
                    if (isCalc)
                    {
                        var expr = RequireStr(args, "expression");
                        col = tbl.AddCalculatedColumn(name, DaxFormatter.Format(expr), dt, GetStr(args, "formatString"));
                    }
                    else
                    {
                        col = tbl.AddColumn(name, dt, GetStr(args, "sourceColumn") ?? name, GetBool(args, "isHidden") ?? false, GetStr(args, "formatString"));
                    }

                    if (GetStr(args, "dataCategory") is { } dc) col.DataCategory = string.IsNullOrWhiteSpace(dc) ? null : dc;
                    if (GetStr(args, "summarizeBy") is { } sb && Enum.TryParse<SummarizeBy>(sb, true, out var parsedSb)) col.SummarizeBy = parsedSb;
                    if (GetStr(args, "sortByColumn") is { Length: > 0 } sbc) col.SortByColumn = sbc;
                    if (GetStr(args, "displayFolder") is { } df) col.DisplayFolder = df;
                    if (GetStr(args, "description") is { } desc) col.Description = desc;
                    if (GetBool(args, "isHidden") is { } h) col.IsHidden = h;
                    return col;
                });

                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded", $"{tableName}[{name}]");
                return Ok(new { created }, mutated: true);
            }

            case "update_column":
            {
                var tableName = RequireStr(args, "tableName");
                var colName = RequireStr(args, "columnName");

                var updated = _workspace.Mutate($"MCP: Update Column '{tableName}[{colName}]'", m =>
                {
                    var tbl = FindTableOrThrow(m, tableName);
                    var col = FindColumnOrThrow(tbl, colName);

                    if (GetStr(args, "newName") is { Length: > 0 } nn) col.Name = nn.Trim();
                    if (GetStr(args, "dataType") is { } dtStr && Enum.TryParse<DataType>(dtStr, true, out var dt)) col.DataType = dt;
                    if (args.ContainsKey("expression")) col.Expression = GetStr(args, "expression");
                    if (args.ContainsKey("sourceColumn")) col.SourceColumn = GetStr(args, "sourceColumn");
                    if (args.ContainsKey("formatString")) col.FormatString = GetStr(args, "formatString");
                    if (args.ContainsKey("dataCategory")) col.DataCategory = string.IsNullOrWhiteSpace(GetStr(args, "dataCategory")) ? null : GetStr(args, "dataCategory");
                    if (GetStr(args, "summarizeBy") is { } sbStr && Enum.TryParse<SummarizeBy>(sbStr, true, out var sb)) col.SummarizeBy = sb;
                    if (args.ContainsKey("sortByColumn"))
                    {
                        var sbc = GetStr(args, "sortByColumn");
                        if (!string.IsNullOrWhiteSpace(sbc) && !tbl.Columns.Any(c => c.Name.Equals(sbc, StringComparison.OrdinalIgnoreCase)))
                            throw new KeyNotFoundException($"SortByColumn '{sbc}' does not exist in table '{tbl.Name}'.");
                        col.SortByColumn = string.IsNullOrWhiteSpace(sbc) ? null : sbc;
                    }
                    if (args.ContainsKey("encodingHint")) col.EncodingHint = GetStr(args, "encodingHint");
                    if (args.ContainsKey("displayFolder")) col.DisplayFolder = GetStr(args, "displayFolder");
                    if (args.ContainsKey("description")) col.Description = GetStr(args, "description");
                    if (GetBool(args, "isHidden") is { } h) col.IsHidden = h;
                    if (GetBool(args, "isKey") is { } k) col.IsKey = k;
                    if (GetBool(args, "isNullable") is { } nul) col.IsNullable = nul;
                    if (GetBool(args, "isUnique") is { } uq) col.IsUnique = uq;
                    return col;
                });

                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded", $"{tableName}[{updated.Name}]");
                return Ok(new { updated }, mutated: true);
            }

            case "create_partition":
            {
                var tableName = RequireStr(args, "tableName");
                var name = RequireStr(args, "name");
                var srcTypeStr = RequireStr(args, "sourceType");
                var expr = RequireStr(args, "expression");
                var srcType = Enum.TryParse<PartitionSourceType>(srcTypeStr, true, out var st) ? st : PartitionSourceType.Query;
                var mode = Enum.TryParse<ModeType>(GetStr(args, "mode"), true, out var mt) ? mt : ModeType.Import;

                var created = _workspace.Mutate($"MCP: Create Partition '{name}' on '{tableName}'", m =>
                {
                    var tbl = FindTableOrThrow(m, tableName);
                    var p = tbl.AddPartition(name, srcType, expr, mode, GetStr(args, "dataSourceName"));
                    p.SchemaName = GetStr(args, "schemaName");
                    p.EntityName = GetStr(args, "entityName");
                    return p;
                });

                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded", $"{tableName}/{name}");
                return Ok(new { created }, mutated: true);
            }

            case "update_partition":
            {
                var tableName = RequireStr(args, "tableName");
                var partName = GetStr(args, "partitionName");

                var updated = _workspace.Mutate($"MCP: Update Partition on '{tableName}'", m =>
                {
                    var tbl = FindTableOrThrow(m, tableName);
                    var p = string.IsNullOrWhiteSpace(partName)
                        ? tbl.Partitions.FirstOrDefault()
                        : tbl.Partitions.FirstOrDefault(x => x.Name.Equals(partName, StringComparison.OrdinalIgnoreCase));
                    if (p is null) throw new KeyNotFoundException($"Partition '{partName ?? "(first)"}' not found on table '{tbl.Name}'.");

                    if (args.ContainsKey("expression")) p.Expression = GetStr(args, "expression") ?? p.Expression;
                    if (GetStr(args, "mode") is { } ms && Enum.TryParse<ModeType>(ms, true, out var mt)) p.Mode = mt;
                    if (GetStr(args, "sourceType") is { } sts && Enum.TryParse<PartitionSourceType>(sts, true, out var st)) p.SourceType = st;
                    if (args.ContainsKey("dataSourceName")) p.DataSourceName = GetStr(args, "dataSourceName");
                    if (args.ContainsKey("description")) p.Description = GetStr(args, "description");
                    return p;
                });

                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded", $"{tableName}/{updated.Name}");
                return Ok(new { updated }, mutated: true);
            }

            case "create_calculation_group":
            {
                var name = RequireStr(args, "name");
                var colName = GetStr(args, "attributeColumnName") ?? "Calculation Item";
                var prec = GetInt(args, "precedence") ?? 10;

                var created = _workspace.Mutate($"MCP: Create Calculation Group '{name}'", m =>
                {
                    if (m.GetTable(name) is not null)
                        throw new InvalidOperationException($"Table '{name}' already exists.");

                    m.DiscourageImplicitMeasures = true;
                    var tbl = m.AddCalculationGroup(name, prec, colName);
                    var cg = tbl.CalculationGroup!;
                    if (args["items"] is JsonArray itemsArr)
                    {
                        foreach (var itemObj in itemsArr.OfType<JsonObject>())
                        {
                            var itemName = GetStr(itemObj, "name");
                            var itemExpr = GetStr(itemObj, "expression") ?? "SELECTEDMEASURE()";
                            if (string.IsNullOrWhiteSpace(itemName)) continue;
                            cg.AddItem(itemName.Trim(), DaxFormatter.Format(itemExpr), GetInt(itemObj, "ordinal"), GetStr(itemObj, "formatStringExpression"));
                        }
                    }
                    return tbl;
                });

                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded", $"calcGroup={name}");
                return Ok(new { created }, mutated: true);
            }

            case "add_calculation_item":
            {
                var tableName = RequireStr(args, "tableName");
                var name = RequireStr(args, "name");
                var expr = DaxFormatter.Format(RequireStr(args, "expression"));

                var item = _workspace.Mutate($"MCP: Add Calculation Item '{name}' on '{tableName}'", m =>
                {
                    var tbl = FindTableOrThrow(m, tableName);
                    if (tbl.CalculationGroup is null)
                        throw new InvalidOperationException($"Table '{tbl.Name}' is not a Calculation Group. Use create_calculation_group first.");

                    var existing = tbl.CalculationGroup.CalculationItems.FirstOrDefault(ci => ci.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                    if (existing is not null)
                    {
                        existing.Expression = expr;
                        if (args.ContainsKey("formatStringExpression")) existing.FormatStringExpression = GetStr(args, "formatStringExpression");
                        if (GetInt(args, "ordinal") is { } ord) existing.Ordinal = ord;
                        if (args.ContainsKey("description")) existing.Description = GetStr(args, "description");
                        return existing;
                    }

                    var added = tbl.CalculationGroup.AddItem(name, expr, GetInt(args, "ordinal"), GetStr(args, "formatStringExpression"));
                    added.Description = GetStr(args, "description");
                    return added;
                });

                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded", $"{tableName}/{name}");
                return Ok(new { calculationItem = item }, mutated: true);
            }

            case "create_hierarchy":
            {
                var tableName = RequireStr(args, "tableName");
                var name = RequireStr(args, "name");
                var levelCols = GetStringList(args, "levelColumns");
                if (levelCols.Count == 0)
                    return Fail("Parameter 'levelColumns' must contain at least one column name.");

                var created = _workspace.Mutate($"MCP: Create Hierarchy '{name}' on '{tableName}'", m =>
                {
                    var tbl = FindTableOrThrow(m, tableName);
                    foreach (var lc in levelCols)
                        FindColumnOrThrow(tbl, lc);

                    var h = tbl.AddHierarchy(name, levelCols.ToArray());
                    h.DisplayFolder = GetStr(args, "displayFolder");
                    h.Description = GetStr(args, "description");
                    if (GetBool(args, "isHidden") is { } hid) h.IsHidden = hid;
                    return h;
                });

                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded", $"{tableName}/{name}");
                return Ok(new { created }, mutated: true);
            }

            // =========================================================================
            // 4. RELATIONSHIPS
            // =========================================================================
            case "create_relationship":
            {
                var fromTable = RequireStr(args, "fromTable");
                var fromColumn = RequireStr(args, "fromColumn");
                var toTable = RequireStr(args, "toTable");
                var toColumn = RequireStr(args, "toColumn");
                var fromCard = Enum.TryParse<RelationshipCardinality>(GetStr(args, "fromCardinality"), true, out var fc) ? fc : RelationshipCardinality.Many;
                var toCard = Enum.TryParse<RelationshipCardinality>(GetStr(args, "toCardinality"), true, out var tc) ? tc : RelationshipCardinality.One;
                var crossFilter = Enum.TryParse<CrossFilteringBehavior>(GetStr(args, "crossFilteringBehavior"), true, out var cf) ? cf : CrossFilteringBehavior.OneDirection;
                var secFilter = Enum.TryParse<SecurityFilteringBehavior>(GetStr(args, "securityFilteringBehavior"), true, out var sf) ? sf : SecurityFilteringBehavior.OneDirection;
                var isActive = GetBool(args, "isActive") ?? true;
                var relyRi = GetBool(args, "relyOnReferentialIntegrity") ?? false;

                var created = _workspace.Mutate($"MCP: Create Relationship {fromTable}[{fromColumn}] -> {toTable}[{toColumn}]", m =>
                {
                    var ft = FindTableOrThrow(m, fromTable);
                    var fcObj = FindColumnOrThrow(ft, fromColumn);
                    var tt = FindTableOrThrow(m, toTable);
                    var tcObj = FindColumnOrThrow(tt, toColumn);

                    var dup = m.Relationships.FirstOrDefault(r =>
                        r.FromTable.Equals(ft.Name, StringComparison.OrdinalIgnoreCase) &&
                        r.FromColumn.Equals(fcObj.Name, StringComparison.OrdinalIgnoreCase) &&
                        r.ToTable.Equals(tt.Name, StringComparison.OrdinalIgnoreCase) &&
                        r.ToColumn.Equals(tcObj.Name, StringComparison.OrdinalIgnoreCase));
                    if (dup is not null)
                        throw new InvalidOperationException($"Relationship {ft.Name}[{fcObj.Name}] -> {tt.Name}[{tcObj.Name}] already exists (id={dup.Id}).");

                    var rel = m.AddRelationship(ft.Name, fcObj.Name, tt.Name, tcObj.Name, fromCard, toCard, crossFilter, isActive);
                    rel.SecurityFilteringBehavior = secFilter;
                    rel.RelyOnReferentialIntegrity = relyRi;
                    return rel;
                });

                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded", $"{created.FromTable}[{created.FromColumn}] -> {created.ToTable}[{created.ToColumn}]");
                return Ok(new { created }, mutated: true);
            }

            case "update_relationship":
            {
                var id = GetStr(args, "id");
                var ft = GetStr(args, "fromTable");
                var fc = GetStr(args, "fromColumn");
                var tt = GetStr(args, "toTable");
                var tc = GetStr(args, "toColumn");

                var updated = _workspace.Mutate("MCP: Update Relationship", m =>
                {
                    var rel = !string.IsNullOrWhiteSpace(id)
                        ? m.Relationships.FirstOrDefault(r => r.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
                        : m.Relationships.FirstOrDefault(r =>
                            r.FromTable.Equals(ft, StringComparison.OrdinalIgnoreCase) &&
                            r.FromColumn.Equals(fc, StringComparison.OrdinalIgnoreCase) &&
                            r.ToTable.Equals(tt, StringComparison.OrdinalIgnoreCase) &&
                            r.ToColumn.Equals(tc, StringComparison.OrdinalIgnoreCase));

                    if (rel is null)
                        throw new KeyNotFoundException("Relationship not found. Provide either exact 'id' or fromTable/fromColumn/toTable/toColumn.");

                    if (GetStr(args, "fromCardinality") is { } fcs && Enum.TryParse<RelationshipCardinality>(fcs, true, out var pfc)) rel.FromCardinality = pfc;
                    if (GetStr(args, "toCardinality") is { } tcs && Enum.TryParse<RelationshipCardinality>(tcs, true, out var ptc)) rel.ToCardinality = ptc;
                    if (GetStr(args, "crossFilteringBehavior") is { } cfs && Enum.TryParse<CrossFilteringBehavior>(cfs, true, out var pcf)) rel.CrossFilteringBehavior = pcf;
                    if (GetStr(args, "securityFilteringBehavior") is { } sfs && Enum.TryParse<SecurityFilteringBehavior>(sfs, true, out var psf)) rel.SecurityFilteringBehavior = psf;
                    if (GetBool(args, "isActive") is { } active) rel.IsActive = active;
                    if (GetBool(args, "relyOnReferentialIntegrity") is { } ri) rel.RelyOnReferentialIntegrity = ri;
                    return rel;
                });

                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded", $"rel={updated.Id}");
                return Ok(new { updated }, mutated: true);
            }

            // =========================================================================
            // 5. DATA SOURCES & IMPORT TABLES / VIEWS
            // =========================================================================
            case "list_data_connectors":
            {
                var list = _connectors.ListConnectors();
                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded", $"count={list.Count}");
                return Ok(new { count = list.Count, connectors = list });
            }

            case "create_datasource":
            {
                var name = RequireStr(args, "name");
                var dsType = GetStr(args, "type") ?? "provider";
                var provider = GetStr(args, "provider") ?? "System.Data.SqlClient";
                var server = GetStr(args, "server");
                var database = GetStr(args, "database");
                var user = GetStr(args, "username");
                var pwd = GetStr(args, "password");
                var connStr = GetStr(args, "connectionString");

                if (string.IsNullOrWhiteSpace(connStr) && (!string.IsNullOrWhiteSpace(server) || !string.IsNullOrWhiteSpace(database)))
                {
                    var auth = string.IsNullOrWhiteSpace(user) ? "Integrated Security=True" : $"User ID={user};Password={pwd}";
                    connStr = $"Data Source={server ?? "localhost"};Initial Catalog={database ?? "master"};{auth};TrustServerCertificate=True;";
                }

                var created = _workspace.Mutate($"MCP: Create DataSource '{name}'", m =>
                {
                    if (m.DataSources.Any(d => d.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                        throw new InvalidOperationException($"DataSource '{name}' already exists.");

                    var ds = new TabularDataSource
                    {
                        Name = name,
                        Type = dsType,
                        Provider = provider,
                        ConnectionString = connStr,
                        ImpersonationMode = GetStr(args, "impersonationMode") ?? "impersonateServiceAccount",
                        Protocol = GetStr(args, "protocol"),
                        Description = GetStr(args, "description")
                    };
                    if (!string.IsNullOrWhiteSpace(server)) ds.Address["server"] = server;
                    if (!string.IsNullOrWhiteSpace(database)) ds.Address["database"] = database;
                    m.DataSources.Add(ds);
                    return ds;
                });

                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded", $"ds={name}");
                return Ok(new { created }, mutated: true);
            }

            case "update_datasource":
            {
                var name = RequireStr(args, "name");
                var updated = _workspace.Mutate($"MCP: Update DataSource '{name}'", m =>
                {
                    var ds = m.FindById(name) as TabularDataSource
                        ?? m.DataSources.FirstOrDefault(d => d.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                        ?? throw new KeyNotFoundException($"DataSource '{name}' not found.");

                    if (GetStr(args, "newName") is { Length: > 0 } nn) ds.Name = nn.Trim();
                    if (GetStr(args, "type") is { Length: > 0 } ty) ds.Type = ty;
                    if (args.ContainsKey("provider")) ds.Provider = GetStr(args, "provider");
                    if (args.ContainsKey("connectionString")) ds.ConnectionString = GetStr(args, "connectionString");
                    if (args.ContainsKey("impersonationMode")) ds.ImpersonationMode = GetStr(args, "impersonationMode");
                    if (args.ContainsKey("protocol")) ds.Protocol = GetStr(args, "protocol");
                    if (args.ContainsKey("description")) ds.Description = GetStr(args, "description");
                    if (GetStr(args, "server") is { Length: > 0 } srv) ds.Address["server"] = srv;
                    if (GetStr(args, "database") is { Length: > 0 } db) ds.Address["database"] = db;
                    return ds;
                });

                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded", $"ds={updated.Name}");
                return Ok(new { updated }, mutated: true);
            }

            case "test_datasource_connection":
            {
                var (providerId, settings, resolvedDsName) = ResolveConnectorArgs(model, args);
                var plugin = _connectors.GetPlugin(providerId)
                    ?? throw new KeyNotFoundException($"Connector plugin '{providerId}' not found.");
                var (success, message) = await plugin.TestConnectionAsync(settings, ct);
                _auditLog.Record(surface, "ToolCall", toolName, success ? "Succeeded" : "Failed", message);
                return Ok(new { success, message, providerId, dataSourceName = resolvedDsName });
            }

            case "browse_source_schema":
            {
                var (providerId, settings, resolvedDsName) = ResolveConnectorArgs(model, args);
                var plugin = _connectors.GetPlugin(providerId)
                    ?? throw new KeyNotFoundException($"Connector plugin '{providerId}' not found.");
                var objs = await plugin.BrowseSchemaAsync(settings, ct);
                var filter = GetStr(args, "filter");
                if (!string.IsNullOrWhiteSpace(filter))
                    objs = objs.Where(o => $"{o.Schema}.{o.Name}".Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();

                var payload = objs.Select(o =>
                {
                    var existing = SourceImportMatcher.FindExistingTable(model, o, settings, resolvedDsName);
                    return new
                    {
                        fullName = $"{o.Schema}.{o.Name}",
                        o.Schema,
                        o.Name,
                        o.ObjectType,
                        alreadyInModel = existing is not null,
                        existingTableName = existing?.Name,
                        columnCount = o.Columns.Count,
                        columns = o.Columns.Select(c => new { c.Name, providerType = c.ProviderType, suggestedType = c.SuggestedTabularType.ToString(), c.IsNullable })
                    };
                });

                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded", $"objects={objs.Count}");
                return Ok(new { providerId, dataSourceName = resolvedDsName, count = objs.Count, objects = payload });
            }

            case "import_tables_from_source":
            {
                var (providerId, settings, resolvedDsName) = ResolveConnectorArgs(model, args);
                var plugin = _connectors.GetPlugin(providerId)
                    ?? throw new KeyNotFoundException($"Connector plugin '{providerId}' not found.");

                var schemaObjects = await plugin.BrowseSchemaAsync(settings, ct);
                var requested = GetStringList(args, "tables");
                var useM = GetBool(args, "useMPartition") ?? false;

                List<SourceObjectSchema> matched;
                if (requested.Count > 0)
                {
                    var wanted = new HashSet<string>(requested, StringComparer.OrdinalIgnoreCase);
                    matched = schemaObjects.Where(o => wanted.Contains(o.Name) || wanted.Contains($"{o.Schema}.{o.Name}")).ToList();
                }
                else
                {
                    matched = schemaObjects.ToList();
                }

                if (matched.Count == 0)
                    return Fail("No matching tables or views found in source database.");

                var selected = new List<SourceObjectSchema>();
                var skippedTables = new List<string>();
                foreach (var obj in matched)
                {
                    var existing = SourceImportMatcher.FindExistingTable(model, obj, settings, resolvedDsName);
                    if (existing is not null)
                    {
                        var label = existing.Name.Equals(obj.Name, StringComparison.OrdinalIgnoreCase)
                            ? $"{obj.Schema}.{obj.Name}"
                            : $"{obj.Schema}.{obj.Name} -> {existing.Name}";
                        skippedTables.Add(label);
                    }
                    else
                    {
                        selected.Add(obj);
                    }
                }

                if (selected.Count == 0)
                    return Fail($"Duplicate import blocked: all matching table(s)/view(s) already exist in the model ({string.Join(", ", skippedTables)}).");

                var imported = _workspace.Mutate($"MCP: Import {selected.Count} table(s)/view(s) from {providerId}", m =>
                {
                    var server = settings.GetValueOrDefault("server", "localhost");
                    var database = settings.GetValueOrDefault("database", "master");
                    var dsName = !string.IsNullOrWhiteSpace(resolvedDsName)
                        ? resolvedDsName
                        : m.DataSources.FirstOrDefault(d =>
                              d.Type.Equals("provider", StringComparison.OrdinalIgnoreCase) &&
                              (d.ConnectionString?.Contains(database, StringComparison.OrdinalIgnoreCase) ?? false))?.Name
                          ?? $"SqlServer_{database}";

                    if (providerId.Equals("sqlserver", StringComparison.OrdinalIgnoreCase) && !useM)
                    {
                        if (!m.DataSources.Any(d => d.Name.Equals(dsName, StringComparison.OrdinalIgnoreCase)))
                        {
                            var user = settings.GetValueOrDefault("username");
                            var pwd = settings.GetValueOrDefault("password");
                            var authPart = string.IsNullOrWhiteSpace(user) ? "Integrated Security=True" : $"User ID={user};Password={pwd}";
                            m.DataSources.Add(new TabularDataSource
                            {
                                Name = dsName,
                                Type = "provider",
                                Provider = "System.Data.SqlClient",
                                ConnectionString = $"Data Source={server};Initial Catalog={database};{authPart};TrustServerCertificate=True;",
                                ImpersonationMode = "impersonateServiceAccount",
                                Description = $"SQL Server source ({server}/{database})"
                            });
                        }
                    }

                    var createdTables = new List<object>();
                    foreach (var obj in selected)
                    {
                        if (SourceImportMatcher.FindExistingTable(m, obj, settings, dsName) is not null) continue;
                        var tableGroup = obj.Name.StartsWith("Fact", StringComparison.OrdinalIgnoreCase) ? "Facts"
                            : obj.Name.StartsWith("Dim", StringComparison.OrdinalIgnoreCase) ? "Dimensions"
                            : "Imported";

                        var tbl = m.AddTable(obj.Name, $"Imported {obj.ObjectType} from {obj.Schema}.{obj.Name}", tableGroup);
                        if (obj.Name.Contains("Date", StringComparison.OrdinalIgnoreCase))
                            tbl.DataCategory = "Time";

                        foreach (var c in obj.Columns)
                        {
                            var col = tbl.AddColumn(c.Name, c.SuggestedTabularType, c.Name);
                            col.IsNullable = c.IsNullable;
                            if (c.Name.EndsWith("Key", StringComparison.OrdinalIgnoreCase) || c.Name.EndsWith("Id", StringComparison.OrdinalIgnoreCase))
                                col.SummarizeBy = SummarizeBy.None;
                        }

                        var partMode = Enum.TryParse<ModeType>(GetStr(args, "storageMode"), true, out var parsedMode) ? parsedMode : ModeType.Import;
                        if (providerId.Equals("sqlserver", StringComparison.OrdinalIgnoreCase) && !useM)
                        {
                            var colList = string.Join(", ", obj.Columns.Select(c => $"[{c.Name}]"));
                            tbl.AddPartition(obj.Name, PartitionSourceType.Query, $"SELECT {colList} FROM [{obj.Schema}].[{obj.Name}]", partMode, dsName);
                        }
                        else
                        {
                            var mExpr = plugin.GenerateMPartitionExpression(settings, obj);
                            tbl.AddPartition(obj.Name, PartitionSourceType.M, mExpr, partMode);
                        }

                        createdTables.Add(new
                        {
                            tbl.Id,
                            tbl.Name,
                            objectType = obj.ObjectType,
                            tbl.TableGroup,
                            tbl.DataCategory,
                            dataSourceName = useM ? null : dsName,
                            columnCount = tbl.Columns.Count,
                            columns = tbl.Columns.Select(x => $"{x.Name} ({x.DataType})")
                        });
                    }
                    return createdTables;
                });

                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded", $"imported={imported.Count}, skipped={skippedTables.Count}");
                return Ok(new { importedCount = imported.Count, importedTables = imported, skippedCount = skippedTables.Count, skippedTables }, mutated: imported.Count > 0);
            }

            // =========================================================================
            // 6. SECURITY (RLS), PERSPECTIVES, UDFS, DELETE & UNDO/REDO
            // =========================================================================
            case "create_role":
            {
                var name = RequireStr(args, "name");
                var perm = Enum.TryParse<ModelPermission>(GetStr(args, "modelPermission"), true, out var mp) ? mp : ModelPermission.Read;

                var created = _workspace.Mutate($"MCP: Create Role '{name}'", m =>
                {
                    if (m.Roles.Any(r => r.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                        throw new InvalidOperationException($"Role '{name}' already exists.");
                    var role = m.AddRole(name, perm);
                    role.Description = GetStr(args, "description");
                    if (args["tableFilters"] is JsonArray arr)
                    {
                        foreach (var f in arr.OfType<JsonObject>())
                        {
                            var tn = GetStr(f, "tableName");
                            var expr = GetStr(f, "filterExpression");
                            if (string.IsNullOrWhiteSpace(tn) || string.IsNullOrWhiteSpace(expr)) continue;
                            FindTableOrThrow(m, tn);
                            role.TablePermissions.Add(new TabularTablePermission { Name = tn, TableName = tn, FilterExpression = expr });
                        }
                    }
                    return role;
                });

                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded", $"role={name}");
                return Ok(new { created }, mutated: true);
            }

            case "set_rls_filter":
            {
                var roleName = RequireStr(args, "roleName");
                var tableName = RequireStr(args, "tableName");
                var expr = GetStr(args, "filterExpression") ?? string.Empty;

                var role = _workspace.Mutate($"MCP: Set RLS filter for '{roleName}' on '{tableName}'", m =>
                {
                    var r = m.Roles.FirstOrDefault(x => x.Name.Equals(roleName, StringComparison.OrdinalIgnoreCase))
                        ?? throw new KeyNotFoundException($"Role '{roleName}' not found.");
                    var tbl = FindTableOrThrow(m, tableName);

                    var existing = r.TablePermissions.FirstOrDefault(tp => tp.TableName.Equals(tbl.Name, StringComparison.OrdinalIgnoreCase));
                    if (string.IsNullOrWhiteSpace(expr))
                    {
                        if (existing is not null) r.TablePermissions.Remove(existing);
                    }
                    else if (existing is not null)
                    {
                        existing.FilterExpression = expr;
                    }
                    else
                    {
                        r.TablePermissions.Add(new TabularTablePermission { Name = tbl.Name, TableName = tbl.Name, FilterExpression = expr });
                    }
                    return r;
                });

                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded", $"{roleName}/{tableName}");
                return Ok(new { role }, mutated: true);
            }

            case "create_perspective":
            {
                var name = RequireStr(args, "name");
                var created = _workspace.Mutate($"MCP: Create Perspective '{name}'", m =>
                {
                    if (m.Perspectives.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                        throw new InvalidOperationException($"Perspective '{name}' already exists.");
                    var p = m.AddPerspective(name);
                    foreach (var t in GetStringList(args, "tables")) p.IncludedTables.Add(t);
                    foreach (var ms in GetStringList(args, "measures")) p.IncludedMeasures.Add(ms);
                    foreach (var c in GetStringList(args, "columns")) p.IncludedColumns.Add(c);
                    return p;
                });

                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded", $"perspective={name}");
                return Ok(new { created }, mutated: true);
            }

            case "create_udf":
            {
                var name = RequireStr(args, "name");
                var expr = RequireStr(args, "expression");
                var created = _workspace.Mutate($"MCP: Create DAX UDF '{name}'", m =>
                    m.AddFunction(name, expr, GetStr(args, "description")));

                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded", $"udf={name}");
                return Ok(new { created }, mutated: true);
            }

            case "delete_object":
            {
                var id = GetStr(args, "id");
                var objType = GetStr(args, "objectType");
                var name = GetStr(args, "name");
                var tableName = GetStr(args, "tableName");

                var deletedSummary = _workspace.Mutate($"MCP: Delete {objType ?? "Object"} '{name ?? id}'", m =>
                {
                    string? targetId = id;
                    if (string.IsNullOrWhiteSpace(targetId))
                    {
                        if (string.IsNullOrWhiteSpace(name))
                            throw new ArgumentException("Provide either 'id' or 'objectType' + 'name'.");

                        targetId = ResolveObjectIdForDelete(m, objType, name, tableName);
                    }
                    if (string.IsNullOrWhiteSpace(targetId))
                        throw new KeyNotFoundException($"Object '{name ?? id}' not found.");

                    var targetObj = m.FindById(targetId) ?? throw new KeyNotFoundException($"Object '{targetId}' not found.");
                    var label = $"{targetObj.ObjectType}:{targetObj.Name} ({targetObj.Id})";

                    bool removed =
                        m.Tables.RemoveAll(x => x.Id == targetId) > 0 ||
                        m.DataSources.RemoveAll(x => x.Id == targetId) > 0 ||
                        m.Relationships.RemoveAll(x => x.Id == targetId) > 0 ||
                        m.Roles.RemoveAll(x => x.Id == targetId) > 0 ||
                        m.Perspectives.RemoveAll(x => x.Id == targetId) > 0 ||
                        m.Functions.RemoveAll(x => x.Id == targetId) > 0 ||
                        m.Expressions.RemoveAll(x => x.Id == targetId) > 0 ||
                        m.Cultures.RemoveAll(x => x.Id == targetId) > 0;

                    if (!removed)
                    {
                        foreach (var t in m.Tables)
                        {
                            if (t.Columns.RemoveAll(x => x.Id == targetId) > 0 ||
                                t.Measures.RemoveAll(x => x.Id == targetId) > 0 ||
                                t.Hierarchies.RemoveAll(x => x.Id == targetId) > 0 ||
                                t.Partitions.RemoveAll(x => x.Id == targetId) > 0 ||
                                (t.CalculationGroup?.CalculationItems.RemoveAll(x => x.Id == targetId) ?? 0) > 0)
                            {
                                removed = true;
                                break;
                            }
                        }
                    }

                    if (!removed) throw new KeyNotFoundException($"Failed to remove object '{targetId}'.");
                    return label;
                });

                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded", deletedSummary);
                return Ok(new { deleted = true, summary = deletedSummary }, mutated: true);
            }

            case "undo_last_change":
            {
                var ok = _workspace.Undo();
                var undo = _workspace.GetUndoManager();
                _auditLog.Record(surface, "ToolCall", toolName, ok ? "Succeeded" : "Failed", $"canUndo={undo.CanUndo}");
                return Ok(new { undone = ok, canUndo = undo.CanUndo, canRedo = undo.CanRedo, nextUndo = undo.NextUndoDescription }, mutated: ok);
            }

            case "redo_last_change":
            {
                var ok = _workspace.Redo();
                var undo = _workspace.GetUndoManager();
                _auditLog.Record(surface, "ToolCall", toolName, ok ? "Succeeded" : "Failed", $"canRedo={undo.CanRedo}");
                return Ok(new { redone = ok, canUndo = undo.CanUndo, canRedo = undo.CanRedo, nextRedo = undo.NextRedoDescription }, mutated: ok);
            }

            // =========================================================================
            // 7. DAX, BPA & C# AUTOMATION
            // =========================================================================
            case "analyze_and_format_dax":
            {
                var expr = RequireStr(args, "expression");
                var analysis = DaxSemanticAnalyzer.Analyze(expr, model);
                var formatted = DaxFormatter.Format(expr);
                var codeActions = DaxCodeActionEngine.GetAvailableActions(expr, model);
                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded");
                return Ok(new { formatted, analysis, codeActions });
            }

            case "get_bpa_rules":
            {
                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded");
                return Ok(_bpa.Rules);
            }

            case "get_bpa_rule_results":
            {
                var res = _bpa.Analyze(model);
                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded", $"violations={res.Violations.Count}");
                return Ok(res);
            }

            case "add_bpa_rule":
            {
                var rule = new BpaRule
                {
                    Id = GetStr(args, "id") ?? Guid.NewGuid().ToString("N")[..8],
                    Name = GetStr(args, "name") ?? "Custom Rule",
                    Category = GetStr(args, "category") ?? "Custom",
                    Scope = (GetStr(args, "scope") ?? "Measure").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList(),
                    Expression = GetStr(args, "expression") ?? "false",
                    Severity = GetInt(args, "severity") ?? 2,
                    IsEnabled = true
                };
                _bpa.AddOrUpdateRule(rule);
                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded", $"ruleId={rule.Id}");
                return Ok(new { added = true, rule });
            }

            case "apply_bpa_autofix":
            {
                var ruleId = GetStr(args, "ruleId");
                var objectId = GetStr(args, "objectId");
                var analysis = _bpa.Analyze(model);
                var targets = analysis.Violations
                    .Where(v => v.HasAutoFix)
                    .Where(v => string.IsNullOrWhiteSpace(ruleId) || v.RuleId.Equals(ruleId, StringComparison.OrdinalIgnoreCase))
                    .Where(v => string.IsNullOrWhiteSpace(objectId) || v.ObjectId.Equals(objectId, StringComparison.OrdinalIgnoreCase))
                    .ToList();

                int applied = 0;
                var errors = new List<string>();
                foreach (var v in targets)
                {
                    var rule = _bpa.Rules.FirstOrDefault(r => r.Id.Equals(v.RuleId, StringComparison.OrdinalIgnoreCase));
                    if (rule is null || string.IsNullOrWhiteSpace(rule.FixExpression)) continue;
                    var obj = model.FindById(v.ObjectId);
                    var sel = new ScriptSelectionContext
                    {
                        Tables = obj is TabularTable t ? [t] : [],
                        Columns = obj is TabularColumn c ? [c] : [],
                        Measures = obj is TabularMeasure ms ? [ms] : []
                    };
                    var exec = await _scriptEngine.ExecuteAsync(rule.FixExpression, model, sel, _workspace.GetUndoManager(), $"MCP BPA Fix: {rule.Name}", policy.BlockUnsafeScripts, ct);
                    if (exec.Success) applied++;
                    else errors.Add($"{v.RuleId} on {v.ObjectName}: {exec.RuntimeError}");
                }

                if (applied > 0) _workspace.NotifyModelMutated($"MCP BPA Auto-Fix ({applied})");
                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded", $"applied={applied}");
                return Ok(new { fixedCount = applied, remainingViolations = _bpa.Analyze(model).Violations.Count, errors }, mutated: applied > 0);
            }

            case "get_macros":
            {
                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded");
                return Ok(_macros.GetAll());
            }

            case "run_macro":
            {
                var macroId = RequireStr(args, "macroId");
                var macro = _macros.GetById(macroId) ?? throw new KeyNotFoundException($"Macro '{macroId}' not found. Call get_macros to list macro IDs.");
                var targetIds = GetStringList(args, "targetObjectIds");
                var sel = BuildSelection(model, targetIds);
                var exec = await _scriptEngine.ExecuteAsync(macro.Code, model, sel, _workspace.GetUndoManager(), $"MCP Macro: {macro.Name}", policy.BlockUnsafeScripts, ct);
                _auditLog.Record(surface, "ScriptExecuted", toolName, exec.Success ? "Succeeded" : "Failed", $"macro={macro.Id}");
                if (exec.Success && exec.Diff?.HasChanges == true)
                    _workspace.NotifyModelMutated($"MCP Macro: {macro.Name}");
                return new AiToolExecutionResult(exec.Success, JsonSerializer.Serialize(exec, PrettyJson), exec.Success && exec.Diff?.HasChanges == true, exec.RuntimeError);
            }

            case "execute_csharp_script":
            {
                var code = RequireStr(args, "code");
                var desc = GetStr(args, "description") ?? $"AI ({surface}) C# Script";
                var selIds = GetStringList(args, "selectedObjectIds");
                var sel = selIds.Count > 0 ? BuildSelection(model, selIds) : null;
                var exec = await _scriptEngine.ExecuteAsync(
                    code, model, sel, _workspace.GetUndoManager(), desc, policy.BlockUnsafeScripts, ct);

                _auditLog.Record(surface, "ScriptExecuted", toolName, exec.Success ? "Succeeded" : "Failed",
                    exec.Success ? $"changes={exec.Diff?.Changes.Count ?? 0}" : exec.RuntimeError, code);

                if (exec.Success && exec.Diff?.HasChanges == true)
                    _workspace.NotifyModelMutated(desc);

                return new AiToolExecutionResult(exec.Success, JsonSerializer.Serialize(exec, PrettyJson), exec.Success && exec.Diff?.HasChanges == true, exec.RuntimeError);
            }

            // =========================================================================
            // 8. LIFECYCLE, SERVER CONNECTION, DEPLOY, REFRESH & LIVE DAX QUERY
            // =========================================================================
            case "create_new_model":
            {
                var name = RequireStr(args, "name");
                var cl = GetInt(args, "compatibilityLevel") ?? 1600;
                var culture = GetStr(args, "culture") ?? "en-US";
                var defMode = Enum.TryParse<ModeType>(GetStr(args, "defaultMode"), true, out var dm) ? dm : ModeType.Import;

                var newModel = new TabularModel
                {
                    Name = name,
                    DatabaseName = name,
                    CompatibilityLevel = cl,
                    Culture = culture,
                    DefaultMode = defMode,
                    DiscourageImplicitMeasures = true
                };
                _workspace.SetModel(newModel);
                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded", $"model={name}");
                return Ok(new { created = true, newModel.Name, newModel.DatabaseName, newModel.CompatibilityLevel, newModel.Culture }, mutated: true);
            }

            case "open_model_file":
            {
                var path = RequireStr(args, "path");
                var loaded = TmdlSerializer.LoadFromPath(path);
                _workspace.SetModel(loaded);
                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded", $"path={path}");
                return Ok(new { opened = true, loaded.Name, tables = loaded.Tables.Count, measures = loaded.AllMeasures.Count(), relationships = loaded.Relationships.Count }, mutated: true);
            }

            case "save_model_file":
            {
                var path = RequireStr(args, "path");
                var format = Enum.TryParse<SaveFormat>(GetStr(args, "format"), true, out var sf) ? sf : SaveFormat.Tmdl;
                TmdlSerializer.SaveToPath(model, path, format);
                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded", $"{format}:{path}");
                return Ok(new { saved = true, path, format = format.ToString() });
            }

            case "list_server_databases":
            {
                var rawServer = RequireStr(args, "connectionString");
                var connInfo = ResolveToolConnection(rawServer, args) ?? AsConnectionInfo.FromInput(rawServer);
                var dbs = OfficialTomBridge.ListDatabases(connInfo);
                var safeServer = connInfo.ToSafeDisplayString();
                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded", $"server={safeServer}, count={dbs.Count}");
                return Ok(new { connectionString = safeServer, count = dbs.Count, databases = dbs });
            }

            case "connect_to_server":
            {
                var rawServer = RequireStr(args, "connectionString");
                var connInfo = ResolveToolConnection(rawServer, args) ?? AsConnectionInfo.FromInput(rawServer);
                var dbName = GetStr(args, "databaseName");
                var loaded = OfficialTomBridge.LoadFromServer(connInfo, dbName);
                _workspace.SetModel(loaded, connInfo);
                var safeServer = connInfo.ToSafeDisplayString();
                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded", $"{safeServer}/{loaded.DatabaseName}");
                return Ok(new
                {
                    connected = true,
                    server = safeServer,
                    databaseName = loaded.DatabaseName,
                    compatibilityLevel = loaded.CompatibilityLevel,
                    tables = loaded.Tables.Count,
                    measures = loaded.AllMeasures.Count(),
                    relationships = loaded.Relationships.Count,
                    dataSources = loaded.DataSources.Count
                }, mutated: true);
            }

            case "deploy_model":
            {
                var rawServer = GetStr(args, "connectionString");
                var connInfo = ResolveToolConnection(rawServer, args);
                if (connInfo is null || string.IsNullOrWhiteSpace(connInfo.Server))
                    return Fail("Specify 'connectionString' (e.g. 'localhost') or connect to a server first.");

                var dbName = GetStr(args, "databaseName") ?? model.DatabaseName;
                var execute = GetBool(args, "execute") ?? true;
                var deployDs = GetBool(args, "deployDataSources") ?? true;
                var deployParts = GetBool(args, "deployPartitions") ?? true;
                var deployRoles = GetBool(args, "deployRoles") ?? true;
                var autoRefresh = GetBool(args, "autoRefresh") ?? false;
                var force = GetBool(args, "force") ?? false;

                var opts = new DeploymentOptions(connInfo.Server, dbName, true, deployParts, deployRoles, deployDs);
                var result = OfficialTomBridge.DeployToServer(model, opts, execute, force, connInfo);
                if (result.Success && execute)
                {
                    _workspace.SetConnectedServer(connInfo, dbName);
                    _workspace.UpdateServerBaseline(result.NewServerLastSchemaUpdateUtc, result.NewServerCompatibilityLevel, syncModelCompatibilityLevel: true);
                }

                RefreshJobRecord? refreshJob = null;
                if (result.Success && execute && autoRefresh)
                {
                    refreshJob = await _queryService.TriggerRefreshAsync(connInfo, dbName, null, RefreshType.Full, ct);
                    if (refreshJob.Status.Equals("Succeeded", StringComparison.OrdinalIgnoreCase))
                    {
                        _workspace.UpdateServerBaseline(refreshJob.NewServerLastSchemaUpdateUtc, refreshJob.NewServerCompatibilityLevel);
                    }
                }

                _auditLog.Record(surface, "ToolCall", toolName, result.Success ? "Succeeded" : "Failed", $"{connInfo.ToSafeDisplayString()}/{dbName} execute={execute}");
                return Ok(new { deployment = result, refreshJob });
            }

            case "save_metadata_to_server":
            {
                var rawServer = GetStr(args, "connectionString");
                var connInfo = ResolveToolConnection(rawServer, args);
                if (connInfo is null || string.IsNullOrWhiteSpace(connInfo.Server))
                    return Fail("Not connected to a live SSAS / Power BI server. Call connect_to_server or deploy_model first.");

                var dbName = GetStr(args, "databaseName") ?? model.DatabaseName;
                var force = GetBool(args, "force") ?? false;
                var result = OfficialTomBridge.SaveMetadataToServer(model, connInfo, dbName, force);
                if (result.Success)
                {
                    _workspace.UpdateServerBaseline(result.NewServerLastSchemaUpdateUtc, result.NewServerCompatibilityLevel, syncModelCompatibilityLevel: true);
                }
                _auditLog.Record(surface, "ToolCall", toolName, result.Success ? "Succeeded" : "Failed", $"{connInfo.ToSafeDisplayString()}/{dbName}");
                return result.Success || result.RequiresConfirmation ? Ok(result) : Fail(result.Message);
            }

            case "refresh_model":
            {
                var connInfo = _workspace.GetConnectionInfo();
                if (connInfo is null || string.IsNullOrWhiteSpace(connInfo.Server))
                    return Fail("Not connected to a live SSAS / Power BI server. Call connect_to_server or deploy_model first.");

                var tableName = GetStr(args, "tableName");
                var rt = Enum.TryParse<RefreshType>(GetStr(args, "refreshType"), true, out var parsedRt) ? parsedRt : RefreshType.Full;
                var job = await _queryService.TriggerRefreshAsync(connInfo, model.DatabaseName, tableName, rt, ct);
                if (job.Status.Equals("Succeeded", StringComparison.OrdinalIgnoreCase))
                {
                    _workspace.UpdateServerBaseline(job.NewServerLastSchemaUpdateUtc, job.NewServerCompatibilityLevel);
                }
                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded", $"{tableName ?? "(Model)"} {rt}");
                return Ok(job);
            }

            case "execute_dax_query":
            {
                var query = RequireStr(args, "query");
                var maxRows = GetInt(args, "maxRows") ?? 500;
                var connInfo = _workspace.GetConnectionInfo();
                if (connInfo is null || string.IsNullOrWhiteSpace(connInfo.Server))
                    return Fail("No live Analysis Services / Power BI Desktop server is connected. Call connect_to_server or deploy_model first.");

                var table = await _queryService.ExecuteDaxQueryAsync(connInfo, model.DatabaseName, query, maxRows, ct);
                _auditLog.Record(surface, "ToolCall", toolName, "Succeeded", $"rows={table.TotalRowsReturned}");
                return Ok(table);
            }

            default:
                return Fail($"Unimplemented tool '{toolName}'.");
        }
    }

    // =========================================================================
    // Helper Methods
    // =========================================================================
    private AsConnectionInfo? ResolveToolConnection(string? rawServer, JsonObject args)
    {
        var active = _workspace.GetConnectionInfo();
        if (string.IsNullOrWhiteSpace(rawServer))
            return active;

        var trimmed = rawServer.Trim();
        var authMode = GetStr(args, "authMode");
        var username = GetStr(args, "username");
        var password = GetStr(args, "password");
        var reuseSession = string.IsNullOrWhiteSpace(authMode)
            || authMode.Equals("Session", StringComparison.OrdinalIgnoreCase);

        if (active is not null
            && reuseSession
            && string.IsNullOrWhiteSpace(username)
            && (trimmed.Equals(active.Server, StringComparison.OrdinalIgnoreCase)
                || trimmed.Equals(active.ToSafeDisplayString(), StringComparison.OrdinalIgnoreCase)))
        {
            return active;
        }

        return AsConnectionInfo.FromInput(trimmed, reuseSession ? null : authMode, username, password);
    }

    private static TabularTable FindTableOrThrow(TabularModel model, string tableName) =>
        model.GetTable(tableName)
        ?? throw new KeyNotFoundException($"Table '{tableName}' not found. Available tables: {string.Join(", ", model.Tables.Select(t => t.Name))}.");

    private static TabularColumn FindColumnOrThrow(TabularTable table, string colName) =>
        table.Columns.FirstOrDefault(c => c.Name.Equals(colName, StringComparison.OrdinalIgnoreCase))
        ?? throw new KeyNotFoundException($"Column '{colName}' not found on table '{table.Name}'. Available columns: {string.Join(", ", table.Columns.Select(c => c.Name))}.");

    private static ScriptSelectionContext BuildSelection(TabularModel model, IEnumerable<string> ids)
    {
        var tables = new List<TabularTable>();
        var columns = new List<TabularColumn>();
        var measures = new List<TabularMeasure>();
        foreach (var id in ids)
        {
            var obj = model.FindById(id);
            switch (obj)
            {
                case TabularTable t: tables.Add(t); break;
                case TabularColumn c: columns.Add(c); break;
                case TabularMeasure m: measures.Add(m); break;
            }
        }
        return new ScriptSelectionContext { Tables = tables, Columns = columns, Measures = measures };
    }

    private static string? ResolveObjectIdForDelete(TabularModel m, string? objType, string name, string? tableName)
    {
        var kind = (objType ?? "").ToLowerInvariant();
        return kind switch
        {
            "table" => m.GetTable(name)?.Id,
            "datasource" => m.DataSources.FirstOrDefault(d => d.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Id,
            "role" => m.Roles.FirstOrDefault(r => r.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Id,
            "perspective" => m.Perspectives.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Id,
            "function" => m.Functions.FirstOrDefault(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Id,
            "namedexpression" => m.Expressions.FirstOrDefault(e => e.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Id,
            "relationship" => m.Relationships.FirstOrDefault(r => r.Id.Equals(name, StringComparison.OrdinalIgnoreCase) || r.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Id,
            "measure" => (!string.IsNullOrWhiteSpace(tableName)
                ? m.GetTable(tableName)?.Measures.FirstOrDefault(ms => ms.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                : m.AllMeasures.FirstOrDefault(ms => ms.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))?.Id,
            "column" => (!string.IsNullOrWhiteSpace(tableName)
                ? m.GetTable(tableName)?.Columns.FirstOrDefault(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                : m.AllColumns.FirstOrDefault(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))?.Id,
            "partition" => (!string.IsNullOrWhiteSpace(tableName)
                ? m.GetTable(tableName)?.Partitions.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                : m.AllPartitions.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))?.Id,
            "hierarchy" => (!string.IsNullOrWhiteSpace(tableName)
                ? m.GetTable(tableName)?.Hierarchies.FirstOrDefault(h => h.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                : m.AllHierarchies.FirstOrDefault(h => h.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))?.Id,
            "calculationitem" => (!string.IsNullOrWhiteSpace(tableName)
                ? m.GetTable(tableName)?.CalculationGroup?.CalculationItems.FirstOrDefault(ci => ci.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                : m.Tables.SelectMany(t => t.CalculationGroup?.CalculationItems ?? []).FirstOrDefault(ci => ci.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))?.Id,
            _ => m.GetTable(name)?.Id
                 ?? m.AllMeasures.FirstOrDefault(ms => ms.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Id
                 ?? m.DataSources.FirstOrDefault(d => d.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Id
        };
    }

    public static (string ProviderId, Dictionary<string, string> Settings) ParseDataSourceConnection(TabularDataSource ds)
    {
        var cs = ds.ConnectionString ?? string.Empty;
        var providerId = "sqlserver";
        if (Matches(ds.Provider, "oracle") || Matches(ds.Protocol, "oracle")) providerId = "oracle";
        else if (Matches(ds.Provider, "snowflake") || Matches(ds.Protocol, "snowflake")) providerId = "snowflake";
        else if (Matches(ds.Provider, "databricks") || Matches(ds.Protocol, "databricks")) providerId = "databricks";
        else if (Matches(ds.Provider, "odbc") || Matches(ds.Protocol, "odbc")) providerId = "odbc";
        else if (Matches(ds.Protocol, "onelake") || Matches(ds.Protocol, "fabric")) providerId = "fabric-onelake";

        var settings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (ds.Address.TryGetValue("server", out var addrServer) && !string.IsNullOrWhiteSpace(addrServer))
            settings["server"] = addrServer;
        if (ds.Address.TryGetValue("database", out var addrDb) && !string.IsNullOrWhiteSpace(addrDb))
            settings["database"] = addrDb;

        string? Extract(params string[] keys)
        {
            foreach (var k in keys)
            {
                var m = Regex.Match(cs, $@"(?:^|;)\s*{Regex.Escape(k)}\s*=\s*([^;]+)", RegexOptions.IgnoreCase);
                if (m.Success) return m.Groups[1].Value.Trim();
            }
            return null;
        }

        if (!settings.ContainsKey("server") && Extract("Data Source", "Server", "Addr", "Address") is { } srv)
            settings["server"] = srv;
        if (!settings.ContainsKey("database") && Extract("Initial Catalog", "Database") is { } db)
            settings["database"] = db;
        if (Extract("User ID", "UID", "User") is { } uid)
            settings["username"] = uid;
        if (Extract("Password", "PWD") is { } pwd)
            settings["password"] = pwd;
        if (Extract("TrustServerCertificate") is { } tsc)
            settings["trustServerCertificate"] = tsc;
        else if (providerId == "sqlserver")
            settings["trustServerCertificate"] = "true";

        return (providerId, settings);
    }

    private static (string ProviderId, Dictionary<string, string> Settings, string? DataSourceName) ResolveConnectorArgs(TabularModel model, JsonObject args)
    {
        var dsName = GetStr(args, "dataSourceName");
        var settings = GetStringMap(args, "settings");
        var providerId = GetStr(args, "providerId");

        if (!string.IsNullOrWhiteSpace(dsName))
        {
            var ds = model.DataSources.FirstOrDefault(d => d.Name.Equals(dsName, StringComparison.OrdinalIgnoreCase))
                ?? throw new KeyNotFoundException($"DataSource '{dsName}' not found. Available data sources: {string.Join(", ", model.DataSources.Select(d => d.Name))}.");
            var (parsedProv, parsedSettings) = ParseDataSourceConnection(ds);
            foreach (var kv in settings) parsedSettings[kv.Key] = kv.Value;
            return (providerId ?? parsedProv, parsedSettings, ds.Name);
        }

        if (settings.Count == 0 && model.DataSources.Count == 1)
        {
            var only = model.DataSources[0];
            var (parsedProv, parsedSettings) = ParseDataSourceConnection(only);
            return (providerId ?? parsedProv, parsedSettings, only.Name);
        }

        if (settings.Count == 0)
            throw new ArgumentException("Provide either 'dataSourceName' (an existing model DataSource) or 'providerId' + 'settings' (e.g. {\"server\":\"localhost\",\"database\":\"MyDB\"}).");

        return (providerId ?? "sqlserver", settings, null);
    }

    private static (TabularTable DateTable, TabularColumn DateCol) ResolveDateColumn(TabularModel model, string? dateTableHint, string? dateColHint)
    {
        TabularTable? dt = null;
        if (!string.IsNullOrWhiteSpace(dateTableHint))
            dt = FindTableOrThrow(model, dateTableHint);
        else
            dt = model.Tables.FirstOrDefault(t => string.Equals(t.DataCategory, "Time", StringComparison.OrdinalIgnoreCase))
                 ?? model.Tables.FirstOrDefault(t => t.Name.Contains("Date", StringComparison.OrdinalIgnoreCase))
                 ?? model.Tables.FirstOrDefault(t => t.Columns.Any(c => c.DataType == DataType.DateTime));

        if (dt is null)
            throw new InvalidOperationException("No Date table found. Provide 'dateTableName' and 'dateColumnName', or mark a Date table first with mark_as_date_table.");

        TabularColumn? col = null;
        if (!string.IsNullOrWhiteSpace(dateColHint))
            col = FindColumnOrThrow(dt, dateColHint);
        else
            col = dt.Columns.FirstOrDefault(c => c.DataType == DataType.DateTime && c.IsKey)
                  ?? dt.Columns.FirstOrDefault(c => c.DataType == DataType.DateTime)
                  ?? dt.Columns.FirstOrDefault(c => c.Name.Contains("Date", StringComparison.OrdinalIgnoreCase));

        if (col is null)
            throw new InvalidOperationException($"No DateTime column found on '{dt.Name}'. Specify 'dateColumnName'.");

        return (dt, col);
    }

    private readonly record struct TiSpec(string EnSuffix, string ZhSuffix, bool IsPercent, Func<string, string, string> BuildDax);

    private static TiSpec? ResolveTiMetric(string raw) => raw.Trim().ToUpperInvariant() switch
    {
        "YTD" => new("YTD", "年初至今", false, (b, d) => $"CALCULATE({b}, DATESYTD({d}))"),
        "QTD" => new("QTD", "季初至今", false, (b, d) => $"CALCULATE({b}, DATESQTD({d}))"),
        "MTD" => new("MTD", "月初至今", false, (b, d) => $"CALCULATE({b}, DATESMTD({d}))"),
        "PY" or "SPLY" => new("PY", "去年同期", false, (b, d) => $"CALCULATE({b}, SAMEPERIODLASTYEAR({d}))"),
        "YOY" => new("YoY", "同比增减", false, (b, d) => $"VAR _Curr = {b}\nVAR _PY = CALCULATE({b}, SAMEPERIODLASTYEAR({d}))\nRETURN IF(NOT ISBLANK(_Curr) && NOT ISBLANK(_PY), _Curr - _PY)"),
        "YOY %" or "YOY%" or "YOY_PCT" => new("YoY %", "同比增长率", true, (b, d) => $"VAR _Curr = {b}\nVAR _PY = CALCULATE({b}, SAMEPERIODLASTYEAR({d}))\nRETURN DIVIDE(_Curr - _PY, _PY)"),
        "PM" => new("PM", "上月同期", false, (b, d) => $"CALCULATE({b}, DATEADD({d}, -1, MONTH))"),
        "MOM" => new("MoM", "环比增减", false, (b, d) => $"VAR _Curr = {b}\nVAR _PM = CALCULATE({b}, DATEADD({d}, -1, MONTH))\nRETURN IF(NOT ISBLANK(_Curr) && NOT ISBLANK(_PM), _Curr - _PM)"),
        "MOM %" or "MOM%" or "MOM_PCT" => new("MoM %", "环比增长率", true, (b, d) => $"VAR _Curr = {b}\nVAR _PM = CALCULATE({b}, DATEADD({d}, -1, MONTH))\nRETURN DIVIDE(_Curr - _PM, _PM)"),
        _ => null
    };
}
