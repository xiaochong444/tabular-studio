using System.Text.Json;
using System.Text.Json.Nodes;
using TabularStudio.Core.Model;

namespace TabularStudio.Core.Serialization;

/// <summary>
/// Full bidirectional serializer for standard TMSL / TOM .bim JSON files compatible with
/// Power BI, SSAS, Azure Analysis Services, and Tabular Editor.
/// </summary>
public static class BimSerializer
{
    private static readonly JsonSerializerOptions PrettyOptions = new() { WriteIndented = true };

    public static string Serialize(TabularModel model, bool strictTomCompat = false, int? maxCompatLevel = null, bool isPowerBiService = false)
    {
        int compat = strictTomCompat
            ? Math.Min(model.CompatibilityLevel, maxCompatLevel ?? 1600)
            : model.CompatibilityLevel;
        var root = new JsonObject
        {
            ["name"] = model.DatabaseName,
            ["compatibilityLevel"] = compat
        };

        var hasDirectQueryOrDual =
            model.DefaultMode is ModeType.DirectQuery or ModeType.Dual ||
            model.Tables.Any(t => t.Partitions.Any(p => p.Mode is ModeType.DirectQuery or ModeType.Dual));
        var modelObj = new JsonObject
        {
            ["culture"] = model.Culture,
            ["defaultMode"] = ToCamel(model.DefaultMode.ToString())
        };
        if (hasDirectQueryOrDual)
            modelObj["defaultDataView"] = "full";
        if (!strictTomCompat || isPowerBiService)
            modelObj["defaultPowerBIDataSourceVersion"] = model.DefaultPowerBIDataSourceVersion;

        if (model.DiscourageImplicitMeasures)
            modelObj["discourageImplicitMeasures"] = true;
        if (!string.IsNullOrEmpty(model.Description))
            modelObj["description"] = model.Description;

        if (model.DataSources.Count > 0)
        {
            var dsArr = new JsonArray();
            foreach (var ds in model.DataSources)
            {
                var d = new JsonObject
                {
                    ["name"] = ds.Name
                };
                if (ds.Type.Equals("structured", StringComparison.OrdinalIgnoreCase))
                {
                    d["type"] = "structured";
                    var addr = new JsonObject();
                    foreach (var kv in ds.Address) addr[kv.Key] = kv.Value;
                    d["connectionDetails"] = new JsonObject
                    {
                        ["protocol"] = string.IsNullOrEmpty(ds.Protocol) ? "tds" : ds.Protocol,
                        ["address"] = addr
                    };
                }
                else
                {
                    if (!strictTomCompat) d["type"] = ds.Type;
                    if (!string.IsNullOrEmpty(ds.Provider)) d["provider"] = ds.Provider;
                    if (!string.IsNullOrEmpty(ds.ConnectionString)) d["connectionString"] = ds.ConnectionString;
                    var imp = !string.IsNullOrEmpty(ds.ImpersonationMode)
                        ? ds.ImpersonationMode
                        : (strictTomCompat ? "impersonateServiceAccount" : null);
                    if (!string.IsNullOrEmpty(imp)) d["impersonationMode"] = imp;
                }
                if (!string.IsNullOrEmpty(ds.Description)) d["description"] = ds.Description;
                dsArr.Add(d);
            }
            modelObj["dataSources"] = dsArr;
        }

        if (model.Tables.Count > 0)
        {
            var tablesArr = new JsonArray();
            foreach (var table in model.Tables)
            {
                var tObj = new JsonObject { ["name"] = table.Name };
                if (!string.IsNullOrEmpty(table.Description)) tObj["description"] = table.Description;
                if (table.IsHidden) tObj["isHidden"] = true;
                if (table.IsPrivate) tObj["isPrivate"] = true;
                if (!string.IsNullOrEmpty(table.DataCategory)) tObj["dataCategory"] = table.DataCategory;
                if (!string.IsNullOrEmpty(table.LineageTag)) tObj["lineageTag"] = table.LineageTag;

                if (table.CalculationGroup is { } cg)
                {
                    var cgObj = new JsonObject { ["precedence"] = cg.Precedence };
                    var items = new JsonArray();
                    foreach (var ci in cg.CalculationItems.OrderBy(i => i.Ordinal))
                    {
                        var ciObj = new JsonObject
                        {
                            ["name"] = ci.Name,
                            ["expression"] = SplitExpression(ci.Expression),
                            ["ordinal"] = ci.Ordinal
                        };
                        if (!string.IsNullOrEmpty(ci.Description)) ciObj["description"] = ci.Description;
                        if (!string.IsNullOrEmpty(ci.FormatStringExpression))
                        {
                            ciObj["formatStringDefinition"] = new JsonObject
                            {
                                ["expression"] = SplitExpression(ci.FormatStringExpression)
                            };
                        }
                        items.Add(ciObj);
                    }
                    cgObj["calculationItems"] = items;
                    tObj["calculationGroup"] = cgObj;
                }

                if (table.Columns.Count > 0)
                {
                    var colsArr = new JsonArray();
                    foreach (var col in table.Columns)
                    {
                        if (strictTomCompat && (col.ColumnType == ColumnType.RowNumber || col.Name.StartsWith("RowNumber-", StringComparison.OrdinalIgnoreCase)))
                            continue;
                        var cObj = new JsonObject
                        {
                            ["name"] = col.Name,
                            ["dataType"] = ToBimDataType(col.DataType)
                        };
                        if (col.ColumnType != ColumnType.Data)
                            cObj["type"] = ToCamel(col.ColumnType.ToString());
                        if (!string.IsNullOrEmpty(col.SourceColumn)) cObj["sourceColumn"] = col.SourceColumn;
                        if (!string.IsNullOrEmpty(col.Expression)) cObj["expression"] = SplitExpression(col.Expression);
                        if (!string.IsNullOrEmpty(col.FormatString)) cObj["formatString"] = col.FormatString;
                        if (!string.IsNullOrEmpty(col.DisplayFolder)) cObj["displayFolder"] = col.DisplayFolder;
                        if (!string.IsNullOrEmpty(col.Description)) cObj["description"] = col.Description;
                        if (!string.IsNullOrEmpty(col.DataCategory)) cObj["dataCategory"] = col.DataCategory;
                        if (!string.IsNullOrEmpty(col.SortByColumn)) cObj["sortByColumn"] = col.SortByColumn;
                        if (col.SummarizeBy != SummarizeBy.Default) cObj["summarizeBy"] = ToCamel(col.SummarizeBy.ToString());
                        if (col.IsHidden) cObj["isHidden"] = true;
                        if (col.IsKey) cObj["isKey"] = true;
                        if (!col.IsAvailableInMdx) cObj["isAvailableInMdx"] = false;
                        WriteAnnotations(cObj, col.Annotations);
                        colsArr.Add(cObj);
                    }
                    tObj["columns"] = colsArr;
                }

                if (table.Partitions.Count > 0)
                {
                    var partsArr = new JsonArray();
                    foreach (var part in table.Partitions)
                    {
                        var srcObj = new JsonObject
                        {
                            ["type"] = ToCamel(part.SourceType.ToString())
                        };
                        if (part.SourceType == PartitionSourceType.Entity)
                        {
                            if (!string.IsNullOrEmpty(part.EntityName)) srcObj["entityName"] = part.EntityName;
                            if (!string.IsNullOrEmpty(part.SchemaName)) srcObj["schemaName"] = part.SchemaName;
                            if (!string.IsNullOrEmpty(part.DataSourceName)) srcObj["expressionSource"] = part.DataSourceName;
                        }
                        else if (part.SourceType == PartitionSourceType.Query)
                        {
                            srcObj["query"] = SplitExpression(part.Expression);
                            if (!string.IsNullOrEmpty(part.DataSourceName)) srcObj["dataSource"] = part.DataSourceName;
                        }
                        else
                        {
                            srcObj["expression"] = SplitExpression(part.Expression);
                        }

                        var effMode = part.Mode == ModeType.Default ? model.DefaultMode : part.Mode;
                        var pObj = new JsonObject
                        {
                            ["name"] = part.Name,
                            ["mode"] = ToCamel(part.Mode.ToString()),
                            ["source"] = srcObj
                        };
                        if (effMode is ModeType.DirectQuery or ModeType.Dual)
                            pObj["dataView"] = "full";
                        partsArr.Add(pObj);
                    }
                    tObj["partitions"] = partsArr;
                }

                if (table.Measures.Count > 0)
                {
                    var mArr = new JsonArray();
                    foreach (var m in table.Measures)
                    {
                        var mObj = new JsonObject
                        {
                            ["name"] = m.Name,
                            ["expression"] = SplitExpression(m.Expression)
                        };
                        if (!string.IsNullOrEmpty(m.FormatString)) mObj["formatString"] = m.FormatString;
                        if (!string.IsNullOrEmpty(m.FormatStringExpression))
                        {
                            mObj["formatStringDefinition"] = new JsonObject
                            {
                                ["expression"] = SplitExpression(m.FormatStringExpression)
                            };
                        }
                        if (!string.IsNullOrEmpty(m.DisplayFolder)) mObj["displayFolder"] = m.DisplayFolder;
                        if (!string.IsNullOrEmpty(m.Description)) mObj["description"] = m.Description;
                        if (m.IsHidden) mObj["isHidden"] = true;
                        if (!string.IsNullOrEmpty(m.DetailRowsExpression))
                        {
                            mObj["detailRowsDefinition"] = new JsonObject
                            {
                                ["expression"] = SplitExpression(m.DetailRowsExpression)
                            };
                        }
                        if (m.Kpi is { } kpi)
                        {
                            var kObj = new JsonObject();
                            if (!string.IsNullOrEmpty(kpi.TargetExpression)) kObj["targetExpression"] = kpi.TargetExpression;
                            if (!string.IsNullOrEmpty(kpi.TargetFormatString)) kObj["targetFormatString"] = kpi.TargetFormatString;
                            if (!string.IsNullOrEmpty(kpi.StatusExpression)) kObj["statusExpression"] = kpi.StatusExpression;
                            if (!string.IsNullOrEmpty(kpi.StatusGraphic)) kObj["statusGraphic"] = kpi.StatusGraphic;
                            if (!string.IsNullOrEmpty(kpi.TrendExpression)) kObj["trendExpression"] = kpi.TrendExpression;
                            if (!string.IsNullOrEmpty(kpi.TrendGraphic)) kObj["trendGraphic"] = kpi.TrendGraphic;
                            mObj["kpi"] = kObj;
                        }
                        WriteAnnotations(mObj, m.Annotations);
                        mArr.Add(mObj);
                    }
                    tObj["measures"] = mArr;
                }

                if (table.Hierarchies.Count > 0)
                {
                    var hArr = new JsonArray();
                    foreach (var h in table.Hierarchies)
                    {
                        var hObj = new JsonObject { ["name"] = h.Name };
                        if (!string.IsNullOrEmpty(h.DisplayFolder)) hObj["displayFolder"] = h.DisplayFolder;
                        if (h.IsHidden) hObj["isHidden"] = true;
                        var lArr = new JsonArray();
                        foreach (var l in h.Levels.OrderBy(x => x.Ordinal))
                        {
                            lArr.Add(new JsonObject
                            {
                                ["name"] = l.Name,
                                ["ordinal"] = l.Ordinal,
                                ["column"] = l.ColumnName
                            });
                        }
                        hObj["levels"] = lArr;
                        hArr.Add(hObj);
                    }
                    tObj["hierarchies"] = hArr;
                }

                if (!strictTomCompat && table.Calendars.Count > 0)
                {
                    var calArr = new JsonArray();
                    foreach (var cal in table.Calendars)
                    {
                        var cObj = new JsonObject { ["name"] = cal.Name };
                        var cgArr = new JsonArray();
                        foreach (var map in cal.Mappings)
                        {
                            var mObj = new JsonObject
                            {
                                ["timeUnit"] = map.TimeUnit,
                                ["primaryColumn"] = map.PrimaryColumn
                            };
                            if (map.AssociatedColumns.Count > 0)
                                mObj["associatedColumns"] = new JsonArray(map.AssociatedColumns.Select(s => (JsonNode)JsonValue.Create(s)!).ToArray());
                            cgArr.Add(mObj);
                        }
                        cObj["calendarColumnGroups"] = cgArr;
                        calArr.Add(cObj);
                    }
                    tObj["calendars"] = calArr;
                }

                if (table.RefreshPolicy is { } rp)
                {
                    tObj["refreshPolicy"] = new JsonObject
                    {
                        ["policyType"] = rp.PolicyType,
                        ["rollingWindowGranularity"] = rp.RollingWindowGranularity,
                        ["rollingWindowPeriods"] = rp.RollingWindowPeriods,
                        ["incrementalGranularity"] = rp.IncrementalGranularity,
                        ["incrementalPeriods"] = rp.IncrementalPeriods,
                        ["mode"] = ToCamel(rp.Mode.ToString()),
                        ["sourceExpression"] = rp.SourceExpression ?? string.Empty
                    };
                }

                var tAnnotations = new Dictionary<string, string>(table.Annotations, StringComparer.OrdinalIgnoreCase);
                if (!string.IsNullOrEmpty(table.TableGroup))
                    tAnnotations["TabularEditor_TableGroup"] = table.TableGroup;
                WriteAnnotations(tObj, tAnnotations);

                tablesArr.Add(tObj);
            }
            modelObj["tables"] = tablesArr;
        }

        if (model.Relationships.Count > 0)
        {
            var rArr = new JsonArray();
            foreach (var r in model.Relationships)
            {
                var rObj = new JsonObject
                {
                    ["name"] = string.IsNullOrEmpty(r.Name) ? Guid.NewGuid().ToString() : r.Name,
                    ["fromTable"] = r.FromTable,
                    ["fromColumn"] = r.FromColumn,
                    ["toTable"] = r.ToTable,
                    ["toColumn"] = r.ToColumn
                };
                if (r.FromCardinality != RelationshipCardinality.Many)
                    rObj["fromCardinality"] = ToCamel(r.FromCardinality.ToString());
                if (r.ToCardinality != RelationshipCardinality.One)
                    rObj["toCardinality"] = ToCamel(r.ToCardinality.ToString());
                if (r.CrossFilteringBehavior != CrossFilteringBehavior.OneDirection)
                    rObj["crossFilteringBehavior"] = ToCamel(r.CrossFilteringBehavior.ToString());
                if (r.SecurityFilteringBehavior != SecurityFilteringBehavior.OneDirection)
                    rObj["securityFilteringBehavior"] = ToCamel(r.SecurityFilteringBehavior.ToString());
                if (!r.IsActive) rObj["isActive"] = false;
                if (r.RelyOnReferentialIntegrity) rObj["relyOnReferentialIntegrity"] = true;
                rArr.Add(rObj);
            }
            modelObj["relationships"] = rArr;
        }

        if (model.Expressions.Count > 0)
        {
            var exArr = new JsonArray();
            foreach (var ex in model.Expressions)
            {
                var eObj = new JsonObject
                {
                    ["name"] = ex.Name,
                    ["kind"] = ex.Kind,
                    ["expression"] = SplitExpression(ex.Expression)
                };
                if (!string.IsNullOrEmpty(ex.QueryGroup)) eObj["queryGroup"] = ex.QueryGroup;
                if (!string.IsNullOrEmpty(ex.Description)) eObj["description"] = ex.Description;
                exArr.Add(eObj);
            }
            modelObj["expressions"] = exArr;
        }

        if (!strictTomCompat && model.Functions.Count > 0)
        {
            var fnArr = new JsonArray();
            foreach (var fn in model.Functions)
            {
                var fObj = new JsonObject
                {
                    ["name"] = fn.Name,
                    ["expression"] = SplitExpression(fn.Expression)
                };
                if (!string.IsNullOrEmpty(fn.Description)) fObj["description"] = fn.Description;
                WriteAnnotations(fObj, fn.Annotations);
                fnArr.Add(fObj);
            }
            modelObj["functions"] = fnArr;
        }

        if (model.Roles.Count > 0)
        {
            var roleArr = new JsonArray();
            foreach (var role in model.Roles)
            {
                var ro = new JsonObject
                {
                    ["name"] = role.Name,
                    ["modelPermission"] = ToCamel(role.ModelPermission.ToString())
                };
                if (!string.IsNullOrEmpty(role.Description)) ro["description"] = role.Description;
                if (role.TablePermissions.Count > 0)
                {
                    var tpArr = new JsonArray();
                    foreach (var tp in role.TablePermissions)
                    {
                        var tpo = new JsonObject { ["name"] = tp.TableName };
                        if (!string.IsNullOrEmpty(tp.FilterExpression)) tpo["filterExpression"] = tp.FilterExpression;
                        if (tp.MetadataPermission != MetadataPermission.Default)
                            tpo["metadataPermission"] = ToCamel(tp.MetadataPermission.ToString());
                        tpArr.Add(tpo);
                    }
                    ro["tablePermissions"] = tpArr;
                }
                if (role.Members.Count > 0)
                {
                    var memArr = new JsonArray();
                    foreach (var mem in role.Members)
                    {
                        memArr.Add(new JsonObject
                        {
                            ["memberName"] = mem.MemberName,
                            ["identityProvider"] = mem.IdentityProvider
                        });
                    }
                    ro["members"] = memArr;
                }
                roleArr.Add(ro);
            }
            modelObj["roles"] = roleArr;
        }

        if (model.Perspectives.Count > 0)
        {
            var pArr = new JsonArray();
            foreach (var p in model.Perspectives)
            {
                var po = new JsonObject { ["name"] = p.Name };
                var ptArr = new JsonArray();
                foreach (var tableName in p.IncludedTables)
                {
                    var pto = new JsonObject { ["name"] = tableName };
                    var cols = p.IncludedColumns.Where(c => c.StartsWith(tableName + ".", StringComparison.OrdinalIgnoreCase)).Select(c => c[(tableName.Length + 1)..]).ToList();
                    var ms = p.IncludedMeasures.Where(m => m.StartsWith(tableName + ".", StringComparison.OrdinalIgnoreCase)).Select(m => m[(tableName.Length + 1)..]).ToList();
                    if (cols.Count > 0) pto["columns"] = new JsonArray(cols.Select(c => (JsonNode)new JsonObject { ["name"] = c }).ToArray());
                    if (ms.Count > 0) pto["measures"] = new JsonArray(ms.Select(m => (JsonNode)new JsonObject { ["name"] = m }).ToArray());
                    ptArr.Add(pto);
                }
                po["tables"] = ptArr;
                pArr.Add(po);
            }
            modelObj["perspectives"] = pArr;
        }

        if (!strictTomCompat && model.Cultures.Count > 0)
        {
            var cArr = new JsonArray();
            foreach (var c in model.Cultures)
            {
                var co = new JsonObject { ["name"] = c.Name };
                var tr = new JsonObject();
                foreach (var (k, v) in c.Translations)
                {
                    var te = new JsonObject();
                    if (!string.IsNullOrEmpty(v.TranslatedCaption)) te["translatedCaption"] = v.TranslatedCaption;
                    if (!string.IsNullOrEmpty(v.TranslatedDescription)) te["translatedDescription"] = v.TranslatedDescription;
                    if (!string.IsNullOrEmpty(v.TranslatedDisplayFolder)) te["translatedDisplayFolder"] = v.TranslatedDisplayFolder;
                    tr[k] = te;
                }
                co["translations"] = tr;
                cArr.Add(co);
            }
            modelObj["cultures"] = cArr;
        }

        WriteAnnotations(modelObj, model.Annotations);
        root["model"] = modelObj;
        return root.ToJsonString(PrettyOptions);
    }

    public static TabularModel Deserialize(string bimJson)
    {
        var root = JsonNode.Parse(bimJson)?.AsObject()
            ?? throw new InvalidDataException("Invalid .bim JSON document.");

        var model = new TabularModel
        {
            DatabaseName = root["name"]?.GetValue<string>() ?? "SemanticModel",
            Name = root["name"]?.GetValue<string>() ?? "Model",
            CompatibilityLevel = root["compatibilityLevel"]?.GetValue<int>() ?? 1600
        };

        var mObj = root["model"]?.AsObject() ?? root;
        model.Culture = mObj["culture"]?.GetValue<string>() ?? "en-US";
        model.DefaultPowerBIDataSourceVersion = mObj["defaultPowerBIDataSourceVersion"]?.GetValue<string>() ?? "powerBI_V3";
        model.Description = mObj["description"]?.GetValue<string>();
        model.DiscourageImplicitMeasures = mObj["discourageImplicitMeasures"]?.GetValue<bool>() ?? false;
        if (mObj["defaultMode"] is { } dm)
            model.DefaultMode = ParseEnum(dm.GetValue<string>(), ModeType.Import);

        ReadAnnotations(mObj, model.Annotations);

        if (mObj["dataSources"] is JsonArray dsArr)
        {
            foreach (var n in dsArr.OfType<JsonObject>())
            {
                var ds = new TabularDataSource
                {
                    Name = n["name"]?.GetValue<string>() ?? "DataSource",
                    Type = n["type"]?.GetValue<string>() ?? (n["connectionString"] is not null ? "provider" : "structured"),
                    Provider = n["provider"]?.GetValue<string>(),
                    ConnectionString = n["connectionString"]?.GetValue<string>(),
                    Protocol = n["protocol"]?.GetValue<string>() ?? n["connectionDetails"]?["protocol"]?.GetValue<string>(),
                    ImpersonationMode = n["impersonationMode"]?.GetValue<string>(),
                    Description = n["description"]?.GetValue<string>()
                };
                if (n["connectionDetails"]?["address"] is JsonObject addrObj)
                {
                    foreach (var kv in addrObj)
                        if (kv.Value is not null) ds.Address[kv.Key] = kv.Value.ToString();
                }
                model.DataSources.Add(ds);
            }
        }

        if (mObj["tables"] is JsonArray tArr)
        {
            foreach (var tn in tArr.OfType<JsonObject>())
            {
                var table = new TabularTable
                {
                    Name = tn["name"]?.GetValue<string>() ?? "Table",
                    Description = tn["description"]?.GetValue<string>(),
                    IsHidden = tn["isHidden"]?.GetValue<bool>() ?? false,
                    IsPrivate = tn["isPrivate"]?.GetValue<bool>() ?? false,
                    DataCategory = tn["dataCategory"]?.GetValue<string>(),
                    LineageTag = tn["lineageTag"]?.GetValue<string>()
                };
                ReadAnnotations(tn, table.Annotations);
                if (table.Annotations.TryGetValue("TabularEditor_TableGroup", out var tg))
                    table.TableGroup = tg;

                if (tn["calculationGroup"] is JsonObject cgObj)
                {
                    var cg = new TabularCalculationGroup
                    {
                        TableName = table.Name,
                        Precedence = cgObj["precedence"]?.GetValue<int>() ?? 0
                    };
                    if (cgObj["calculationItems"] is JsonArray ciArr)
                    {
                        foreach (var ci in ciArr.OfType<JsonObject>())
                        {
                            cg.CalculationItems.Add(new TabularCalculationItem
                            {
                                TableName = table.Name,
                                Name = ci["name"]?.GetValue<string>() ?? "Item",
                                Expression = ReadExpression(ci["expression"]),
                                Ordinal = ci["ordinal"]?.GetValue<int>() ?? cg.CalculationItems.Count,
                                Description = ci["description"]?.GetValue<string>(),
                                FormatStringExpression = ReadExpression(ci["formatStringDefinition"]?["expression"])
                            });
                        }
                    }
                    table.CalculationGroup = cg;
                }

                if (tn["columns"] is JsonArray cArr)
                {
                    foreach (var cn in cArr.OfType<JsonObject>())
                    {
                        var col = new TabularColumn
                        {
                            TableName = table.Name,
                            Name = cn["name"]?.GetValue<string>() ?? "Column",
                            DataType = ParseBimDataType(cn["dataType"]?.GetValue<string>()),
                            ColumnType = ParseEnum(cn["type"]?.GetValue<string>(), ColumnType.Data),
                            SourceColumn = cn["sourceColumn"]?.GetValue<string>(),
                            Expression = cn["expression"] is not null ? ReadExpression(cn["expression"]) : null,
                            FormatString = cn["formatString"]?.GetValue<string>(),
                            DisplayFolder = cn["displayFolder"]?.GetValue<string>(),
                            Description = cn["description"]?.GetValue<string>(),
                            DataCategory = cn["dataCategory"]?.GetValue<string>(),
                            SortByColumn = cn["sortByColumn"]?.GetValue<string>(),
                            SummarizeBy = ParseEnum(cn["summarizeBy"]?.GetValue<string>(), SummarizeBy.Default),
                            IsHidden = cn["isHidden"]?.GetValue<bool>() ?? false,
                            IsKey = cn["isKey"]?.GetValue<bool>() ?? false,
                            IsAvailableInMdx = cn["isAvailableInMdx"]?.GetValue<bool>() ?? true
                        };
                        ReadAnnotations(cn, col.Annotations);
                        table.Columns.Add(col);
                    }
                }

                if (tn["measures"] is JsonArray mArr)
                {
                    foreach (var mn in mArr.OfType<JsonObject>())
                    {
                        var measure = new TabularMeasure
                        {
                            TableName = table.Name,
                            Name = mn["name"]?.GetValue<string>() ?? "Measure",
                            Expression = ReadExpression(mn["expression"]),
                            FormatString = mn["formatString"]?.GetValue<string>(),
                            FormatStringExpression = mn["formatStringDefinition"]?["expression"] is not null
                                ? ReadExpression(mn["formatStringDefinition"]!["expression"])
                                : null,
                            DisplayFolder = mn["displayFolder"]?.GetValue<string>(),
                            Description = mn["description"]?.GetValue<string>(),
                            IsHidden = mn["isHidden"]?.GetValue<bool>() ?? false,
                            DetailRowsExpression = mn["detailRowsDefinition"]?["expression"] is not null
                                ? ReadExpression(mn["detailRowsDefinition"]!["expression"])
                                : null
                        };
                        if (mn["kpi"] is JsonObject kObj)
                        {
                            measure.Kpi = new TabularKpi
                            {
                                TargetExpression = ReadExpression(kObj["targetExpression"]),
                                TargetFormatString = kObj["targetFormatString"]?.GetValue<string>(),
                                StatusExpression = ReadExpression(kObj["statusExpression"]),
                                StatusGraphic = kObj["statusGraphic"]?.GetValue<string>(),
                                TrendExpression = ReadExpression(kObj["trendExpression"]),
                                TrendGraphic = kObj["trendGraphic"]?.GetValue<string>()
                            };
                        }
                        ReadAnnotations(mn, measure.Annotations);
                        table.Measures.Add(measure);
                    }
                }

                if (tn["partitions"] is JsonArray pArr)
                {
                    foreach (var pn in pArr.OfType<JsonObject>())
                    {
                        var src = pn["source"]?.AsObject();
                        var srcType = ParseEnum(src?["type"]?.GetValue<string>(), PartitionSourceType.M);
                        var expr = srcType == PartitionSourceType.Query
                            ? ReadExpression(src?["query"])
                            : ReadExpression(src?["expression"]);

                        table.Partitions.Add(new TabularPartition
                        {
                            TableName = table.Name,
                            Name = pn["name"]?.GetValue<string>() ?? table.Name,
                            Mode = ParseEnum(pn["mode"]?.GetValue<string>(), ModeType.Import),
                            SourceType = srcType,
                            Expression = expr,
                            DataSourceName = src?["dataSource"]?.GetValue<string>() ?? src?["expressionSource"]?.GetValue<string>(),
                            EntityName = src?["entityName"]?.GetValue<string>(),
                            SchemaName = src?["schemaName"]?.GetValue<string>()
                        });
                    }
                }

                if (tn["hierarchies"] is JsonArray hArr)
                {
                    foreach (var hn in hArr.OfType<JsonObject>())
                    {
                        var h = new TabularHierarchy
                        {
                            TableName = table.Name,
                            Name = hn["name"]?.GetValue<string>() ?? "Hierarchy",
                            DisplayFolder = hn["displayFolder"]?.GetValue<string>(),
                            IsHidden = hn["isHidden"]?.GetValue<bool>() ?? false
                        };
                        if (hn["levels"] is JsonArray lArr)
                        {
                            foreach (var ln in lArr.OfType<JsonObject>())
                            {
                                h.Levels.Add(new TabularLevel
                                {
                                    Name = ln["name"]?.GetValue<string>() ?? "Level",
                                    ColumnName = ln["column"]?.GetValue<string>() ?? "",
                                    Ordinal = ln["ordinal"]?.GetValue<int>() ?? h.Levels.Count
                                });
                            }
                        }
                        table.Hierarchies.Add(h);
                    }
                }

                if (tn["calendars"] is JsonArray calArr)
                {
                    foreach (var caln in calArr.OfType<JsonObject>())
                    {
                        var cal = new TabularCalendar
                        {
                            TableName = table.Name,
                            Name = caln["name"]?.GetValue<string>() ?? "Calendar"
                        };
                        if (caln["calendarColumnGroups"] is JsonArray cgArr)
                        {
                            foreach (var grp in cgArr.OfType<JsonObject>())
                            {
                                var map = new TabularCalendarMapping
                                {
                                    TimeUnit = grp["timeUnit"]?.GetValue<string>() ?? "Date",
                                    PrimaryColumn = grp["primaryColumn"]?.GetValue<string>() ?? ""
                                };
                                if (grp["associatedColumns"] is JsonArray acArr)
                                    map.AssociatedColumns.AddRange(acArr.Select(x => x?.GetValue<string>() ?? "").Where(s => !string.IsNullOrEmpty(s)));
                                cal.Mappings.Add(map);
                            }
                        }
                        table.Calendars.Add(cal);
                    }
                }

                model.Tables.Add(table);
            }
        }

        if (mObj["relationships"] is JsonArray rArr)
        {
            foreach (var rn in rArr.OfType<JsonObject>())
            {
                model.Relationships.Add(new TabularRelationship
                {
                    Name = rn["name"]?.GetValue<string>() ?? Guid.NewGuid().ToString(),
                    FromTable = rn["fromTable"]?.GetValue<string>() ?? "",
                    FromColumn = rn["fromColumn"]?.GetValue<string>() ?? "",
                    ToTable = rn["toTable"]?.GetValue<string>() ?? "",
                    ToColumn = rn["toColumn"]?.GetValue<string>() ?? "",
                    FromCardinality = ParseEnum(rn["fromCardinality"]?.GetValue<string>(), RelationshipCardinality.Many),
                    ToCardinality = ParseEnum(rn["toCardinality"]?.GetValue<string>(), RelationshipCardinality.One),
                    CrossFilteringBehavior = ParseEnum(rn["crossFilteringBehavior"]?.GetValue<string>(), CrossFilteringBehavior.OneDirection),
                    SecurityFilteringBehavior = ParseEnum(rn["securityFilteringBehavior"]?.GetValue<string>(), SecurityFilteringBehavior.OneDirection),
                    IsActive = rn["isActive"]?.GetValue<bool>() ?? true,
                    RelyOnReferentialIntegrity = rn["relyOnReferentialIntegrity"]?.GetValue<bool>() ?? false
                });
            }
        }

        if (mObj["expressions"] is JsonArray eArr)
        {
            foreach (var en in eArr.OfType<JsonObject>())
            {
                model.Expressions.Add(new TabularNamedExpression
                {
                    Name = en["name"]?.GetValue<string>() ?? "Expression",
                    Kind = en["kind"]?.GetValue<string>() ?? "m",
                    Expression = ReadExpression(en["expression"]),
                    QueryGroup = en["queryGroup"]?.GetValue<string>(),
                    Description = en["description"]?.GetValue<string>()
                });
            }
        }

        if (mObj["functions"] is JsonArray fArr)
        {
            foreach (var fn in fArr.OfType<JsonObject>())
            {
                var f = new TabularDaxFunction
                {
                    Name = fn["name"]?.GetValue<string>() ?? "Function",
                    Expression = ReadExpression(fn["expression"]),
                    Description = fn["description"]?.GetValue<string>()
                };
                ReadAnnotations(fn, f.Annotations);
                model.Functions.Add(f);
            }
        }

        if (mObj["roles"] is JsonArray roleArr)
        {
            foreach (var rn in roleArr.OfType<JsonObject>())
            {
                var role = new TabularRole
                {
                    Name = rn["name"]?.GetValue<string>() ?? "Role",
                    Description = rn["description"]?.GetValue<string>(),
                    ModelPermission = ParseEnum(rn["modelPermission"]?.GetValue<string>(), ModelPermission.Read)
                };
                if (rn["tablePermissions"] is JsonArray tpArr)
                {
                    foreach (var tpn in tpArr.OfType<JsonObject>())
                    {
                        role.TablePermissions.Add(new TabularTablePermission
                        {
                            Name = tpn["name"]?.GetValue<string>() ?? "",
                            TableName = tpn["name"]?.GetValue<string>() ?? "",
                            FilterExpression = ReadExpression(tpn["filterExpression"]),
                            MetadataPermission = ParseEnum(tpn["metadataPermission"]?.GetValue<string>(), MetadataPermission.Default)
                        });
                    }
                }
                if (rn["members"] is JsonArray memArr)
                {
                    foreach (var mn in memArr.OfType<JsonObject>())
                    {
                        role.Members.Add(new TabularRoleMember
                        {
                            MemberName = mn["memberName"]?.GetValue<string>() ?? "",
                            IdentityProvider = mn["identityProvider"]?.GetValue<string>() ?? "AzureAD"
                        });
                    }
                }
                model.Roles.Add(role);
            }
        }

        if (mObj["perspectives"] is JsonArray perspArr)
        {
            foreach (var pn in perspArr.OfType<JsonObject>())
            {
                var p = new TabularPerspective { Name = pn["name"]?.GetValue<string>() ?? "Perspective" };
                if (pn["tables"] is JsonArray ptArr)
                {
                    foreach (var ptn in ptArr.OfType<JsonObject>())
                    {
                        var tn = ptn["name"]?.GetValue<string>();
                        if (string.IsNullOrEmpty(tn)) continue;
                        p.IncludedTables.Add(tn);
                        if (ptn["columns"] is JsonArray pc)
                            foreach (var c in pc.OfType<JsonObject>())
                                if (c["name"]?.GetValue<string>() is { } cn) p.IncludedColumns.Add($"{tn}.{cn}");
                        if (ptn["measures"] is JsonArray pm)
                            foreach (var m in pm.OfType<JsonObject>())
                                if (m["name"]?.GetValue<string>() is { } mn) p.IncludedMeasures.Add($"{tn}.{mn}");
                    }
                }
                model.Perspectives.Add(p);
            }
        }

        if (mObj["cultures"] is JsonArray cultArr)
        {
            foreach (var cn in cultArr.OfType<JsonObject>())
            {
                var cult = new TabularCulture { Name = cn["name"]?.GetValue<string>() ?? "en-US" };
                if (cn["translations"] is JsonObject tr)
                {
                    foreach (var kv in tr)
                    {
                        if (kv.Value is JsonObject te)
                        {
                            cult.Translations[kv.Key] = new TranslationEntry
                            {
                                TranslatedCaption = te["translatedCaption"]?.GetValue<string>(),
                                TranslatedDescription = te["translatedDescription"]?.GetValue<string>(),
                                TranslatedDisplayFolder = te["translatedDisplayFolder"]?.GetValue<string>()
                            };
                        }
                    }
                }
                model.Cultures.Add(cult);
            }
        }

        model.NormalizeParentLinks();
        return model;
    }

    private static JsonNode SplitExpression(string? expression)
    {
        if (string.IsNullOrEmpty(expression)) return JsonValue.Create(string.Empty)!;
        var lines = expression.Replace("\r\n", "\n").Split('\n');
        if (lines.Length == 1) return JsonValue.Create(lines[0])!;
        return new JsonArray(lines.Select(l => (JsonNode)JsonValue.Create(l)!).ToArray());
    }

    private static string ReadExpression(JsonNode? node)
    {
        if (node is null) return string.Empty;
        if (node is JsonArray arr)
            return string.Join(Environment.NewLine, arr.Select(x => x?.GetValue<string>() ?? string.Empty));
        return node.GetValue<string>() ?? string.Empty;
    }

    private static void WriteAnnotations(JsonObject target, Dictionary<string, string> annotations)
    {
        if (annotations.Count == 0) return;
        var arr = new JsonArray();
        foreach (var (k, v) in annotations)
            arr.Add(new JsonObject { ["name"] = k, ["value"] = v });
        target["annotations"] = arr;
    }

    private static void ReadAnnotations(JsonObject source, Dictionary<string, string> target)
    {
        if (source["annotations"] is not JsonArray arr) return;
        foreach (var n in arr.OfType<JsonObject>())
        {
            var k = n["name"]?.GetValue<string>();
            var v = n["value"]?.GetValue<string>() ?? string.Empty;
            if (!string.IsNullOrEmpty(k)) target[k] = v;
        }
    }

    private static string ToCamel(string s) => string.IsNullOrEmpty(s) ? s : char.ToLowerInvariant(s[0]) + s[1..];

    private static string ToBimDataType(DataType dt) => dt switch
    {
        DataType.Int64 => "int64",
        DataType.Double => "double",
        DataType.DateTime => "dateTime",
        DataType.Decimal => "decimal",
        DataType.Boolean => "boolean",
        DataType.Binary => "binary",
        DataType.Variant => "variant",
        _ => "string"
    };

    private static DataType ParseBimDataType(string? s) => s?.ToLowerInvariant() switch
    {
        "int64" => DataType.Int64,
        "double" => DataType.Double,
        "datetime" => DataType.DateTime,
        "decimal" => DataType.Decimal,
        "boolean" => DataType.Boolean,
        "binary" => DataType.Binary,
        "variant" => DataType.Variant,
        "string" => DataType.String,
        _ => DataType.Unknown
    };

    private static T ParseEnum<T>(string? value, T fallback) where T : struct, Enum =>
        !string.IsNullOrEmpty(value) && Enum.TryParse<T>(value, true, out var parsed) ? parsed : fallback;
}
