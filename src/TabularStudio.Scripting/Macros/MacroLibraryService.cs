using System.Text.Json;

namespace TabularStudio.Scripting.Macros;

public sealed class MacroDefinition
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = "General";
    public string Description { get; set; } = string.Empty;
    public string ValidContexts { get; set; } = "Model"; // Model, Table, Column, Measure
    public string Code { get; set; } = string.Empty;
    public bool IsBuiltIn { get; set; }
}

/// <summary>
/// Manages persistent reusable C# macros saved in MacroActions.json alongside built-in modeling macros.
/// </summary>
public sealed class MacroLibraryService
{
    private readonly string _storePath;
    private readonly List<MacroDefinition> _macros = [];

    public MacroLibraryService(string? storePath = null)
    {
        _storePath = storePath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "TabularStudio", "MacroActions.json");
        Load();
    }

    public IReadOnlyList<MacroDefinition> GetAll() => _macros;

    public MacroDefinition? GetById(string id) =>
        _macros.FirstOrDefault(m => m.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    public MacroDefinition SaveMacro(MacroDefinition macro)
    {
        var idx = _macros.FindIndex(m => m.Id.Equals(macro.Id, StringComparison.OrdinalIgnoreCase));
        if (idx >= 0) _macros[idx] = macro;
        else _macros.Add(macro);
        Persist();
        return macro;
    }

    public bool DeleteMacro(string id)
    {
        var removed = _macros.RemoveAll(m => m.Id.Equals(id, StringComparison.OrdinalIgnoreCase) && !m.IsBuiltIn) > 0;
        if (removed) Persist();
        return removed;
    }

    private void Load()
    {
        _macros.Clear();
        _macros.AddRange(CreateStarterMacros());

        if (!File.Exists(_storePath)) return;
        try
        {
            var custom = JsonSerializer.Deserialize<List<MacroDefinition>>(File.ReadAllText(_storePath));
            if (custom is not null)
            {
                foreach (var m in custom)
                {
                    if (!_macros.Any(x => x.Id == m.Id))
                        _macros.Add(m);
                }
            }
        }
        catch { /* ignore corrupt user macro file */ }
    }

    private void Persist()
    {
        var dir = Path.GetDirectoryName(_storePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var customOnly = _macros.Where(m => !m.IsBuiltIn).ToList();
        File.WriteAllText(_storePath, JsonSerializer.Serialize(customOnly, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static IReadOnlyList<MacroDefinition> CreateStarterMacros() =>
    [
        new MacroDefinition
        {
            Id = "macro-format-all-dax",
            Name = "Format All Measures (Offline DAX)",
            Category = "DAX",
            Description = "Formats every measure expression in the model using the built-in offline DAX formatter.",
            ValidContexts = "Model",
            IsBuiltIn = true,
            Code = """
                int count = 0;
                foreach (var m in Model.AllMeasures)
                {
                    var formatted = FormatDax(m.Expression);
                    if (formatted != m.Expression) { m.Expression = formatted; count++; }
                }
                Info($"Formatted {count} measure(s).");
                """
        },
        new MacroDefinition
        {
            Id = "macro-hide-fks",
            Name = "Hide All Foreign Key Columns",
            Category = "Modeling",
            Description = "Hides all many-side relationship columns and disables MDX attribute hierarchies on them.",
            ValidContexts = "Model",
            IsBuiltIn = true,
            Code = """
                var fkKeys = Model.Relationships.Select(r => $"{r.FromTable}.{r.FromColumn}").ToHashSet(StringComparer.OrdinalIgnoreCase);
                int updated = 0;
                foreach (var c in Model.AllColumns)
                {
                    if (fkKeys.Contains($"{c.TableName}.{c.Name}") && (!c.IsHidden || c.IsAvailableInMdx))
                    {
                        c.IsHidden = true;
                        c.IsAvailableInMdx = false;
                        updated++;
                    }
                }
                Info($"Hid and optimized {updated} foreign key column(s).");
                """
        },
        new MacroDefinition
        {
            Id = "macro-disable-implicit-sum",
            Name = "Set SummarizeBy = None on Numeric Columns",
            Category = "Formatting",
            Description = "Sets SummarizeBy to None on all visible numeric columns to enforce explicit DAX measures.",
            ValidContexts = "Model",
            IsBuiltIn = true,
            Code = """
                int count = 0;
                foreach (var c in Model.AllColumns.Where(c => !c.IsHidden && (c.DataType == DataType.Int64 || c.DataType == DataType.Decimal || c.DataType == DataType.Double)))
                {
                    if (c.SummarizeBy != SummarizeBy.None) { c.SummarizeBy = SummarizeBy.None; count++; }
                }
                Model.DiscourageImplicitMeasures = true;
                Info($"Updated SummarizeBy on {count} numeric column(s) and enabled DiscourageImplicitMeasures.");
                """
        },
        new MacroDefinition
        {
            Id = "macro-create-sum-measures",
            Name = "Create Base SUM Measures for Numeric Columns",
            Category = "Measures",
            Description = "Generates explicit SUM() measures for selected numeric columns (or Sales numeric columns if none selected).",
            ValidContexts = "Column",
            IsBuiltIn = true,
            Code = """
                var cols = Selected.Columns.Count > 0
                    ? Selected.Columns
                    : Model.Tables.SelectMany(t => t.Columns).Where(c => !c.IsHidden && c.DataType == DataType.Decimal).ToList();
                int created = 0;
                foreach (var c in cols)
                {
                    var tbl = Model.GetTable(c.TableName);
                    if (tbl == null) continue;
                    var mName = $"Sum of {c.Name}";
                    if (tbl.Measures.Any(m => m.Name.Equals(mName, StringComparison.OrdinalIgnoreCase))) continue;
                    tbl.AddMeasure(mName, $"SUM('{c.TableName}'[{c.Name}])", "Auto Measures", c.FormatString ?? "#,0.00");
                    created++;
                }
                Info($"Created {created} SUM measure(s).");
                """
        },
        new MacroDefinition
        {
            Id = "macro-time-intelligence-measures",
            Name = "Generate Time Intelligence Measures (YTD/QTD/MTD/YoY/MoM)",
            Category = "Time Intelligence",
            Description = "Generates 9 VAR-optimized Time Intelligence measures (YTD, QTD, MTD, PY, YoY, YoY %, PM, MoM, MoM %) for selected measures.",
            ValidContexts = "Measure",
            IsBuiltIn = true,
            Code = """
                var dateTable = Model.Tables.FirstOrDefault(t =>
                    string.Equals(t.DataCategory, "Time", StringComparison.OrdinalIgnoreCase)
                    || t.Name.Contains("Date", StringComparison.OrdinalIgnoreCase));
                var dateCol = dateTable?.Columns.FirstOrDefault(c => c.DataType == DataType.DateTime);
                if (dateTable == null || dateCol == null) { Warning("No Date table with a DateTime column found."); return; }

                var dateRef = $"'{dateTable.Name}'[{dateCol.Name}]";
                var targets = Selected.Measures.Count > 0 ? Selected.Measures.ToList() : Model.AllMeasures.Take(1).ToList();
                int created = 0;

                foreach (var m in targets)
                {
                    var tbl = Model.GetTable(m.TableName);
                    if (tbl == null) continue;
                    var b = $"[{m.Name}]";
                    var folder = string.IsNullOrWhiteSpace(m.DisplayFolder) ? "Time Intelligence" : $"{m.DisplayFolder}\\Time Intelligence";
                    var numFmt = string.IsNullOrWhiteSpace(m.FormatString) ? "#,0.00" : m.FormatString;

                    void Add(string suffix, string dax, string fmt)
                    {
                        var name = $"{m.Name} {suffix}";
                        if (tbl.Measures.Any(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) return;
                        tbl.AddMeasure(name, FormatDax(dax), folder, fmt);
                        created++;
                    }

                    Add("YTD", $"CALCULATE({b}, DATESYTD({dateRef}))", numFmt);
                    Add("QTD", $"CALCULATE({b}, DATESQTD({dateRef}))", numFmt);
                    Add("MTD", $"CALCULATE({b}, DATESMTD({dateRef}))", numFmt);
                    Add("PY",  $"CALCULATE({b}, SAMEPERIODLASTYEAR({dateRef}))", numFmt);
                    Add("YoY", $"VAR _Curr = {b}\nVAR _PY = CALCULATE({b}, SAMEPERIODLASTYEAR({dateRef}))\nRETURN IF(NOT ISBLANK(_Curr) && NOT ISBLANK(_PY), _Curr - _PY)", numFmt);
                    Add("YoY %", $"VAR _Curr = {b}\nVAR _PY = CALCULATE({b}, SAMEPERIODLASTYEAR({dateRef}))\nRETURN DIVIDE(_Curr - _PY, _PY)", "+0.0%;-0.0%;0.0%");
                    Add("PM",  $"CALCULATE({b}, DATEADD({dateRef}, -1, MONTH))", numFmt);
                    Add("MoM", $"VAR _Curr = {b}\nVAR _PM = CALCULATE({b}, DATEADD({dateRef}, -1, MONTH))\nRETURN IF(NOT ISBLANK(_Curr) && NOT ISBLANK(_PM), _Curr - _PM)", numFmt);
                    Add("MoM %", $"VAR _Curr = {b}\nVAR _PM = CALCULATE({b}, DATEADD({dateRef}, -1, MONTH))\nRETURN DIVIDE(_Curr - _PM, _PM)", "+0.0%;-0.0%;0.0%");
                }
                Info($"Created {created} Time Intelligence measure(s) using {dateRef}.");
                """
        },
        new MacroDefinition
        {
            Id = "macro-time-intelligence-calcgroup",
            Name = "Create Time Intelligence Calculation Group",
            Category = "Time Intelligence",
            Description = "Creates a reusable 'Time Intelligence' Calculation Group (Current, YTD, QTD, MTD, PY, YoY, YoY %, PM, MoM, MoM %) with dynamic percentage formatting.",
            ValidContexts = "Model",
            IsBuiltIn = true,
            Code = """
                var dateTable = Model.Tables.FirstOrDefault(t =>
                    string.Equals(t.DataCategory, "Time", StringComparison.OrdinalIgnoreCase)
                    || t.Name.Contains("Date", StringComparison.OrdinalIgnoreCase));
                var dateCol = dateTable?.Columns.FirstOrDefault(c => c.DataType == DataType.DateTime);
                if (dateTable == null || dateCol == null) { Warning("No Date table with a DateTime column found."); return; }

                var dateRef = $"'{dateTable.Name}'[{dateCol.Name}]";
                var existing = Model.GetTable("Time Intelligence");
                if (existing != null) { Warning("Calculation Group 'Time Intelligence' already exists."); return; }

                Model.DiscourageImplicitMeasures = true;
                var cgTable = Model.AddCalculationGroup("Time Intelligence", precedence: 10, columnName: "Time Calculation");
                cgTable.TableGroup = "Calculation Groups";
                var cg = cgTable.CalculationGroup!;
                cg.AddItem("Current", "SELECTEDMEASURE()");
                cg.AddItem("YTD", $"CALCULATE(SELECTEDMEASURE(), DATESYTD({dateRef}))");
                cg.AddItem("QTD", $"CALCULATE(SELECTEDMEASURE(), DATESQTD({dateRef}))");
                cg.AddItem("MTD", $"CALCULATE(SELECTEDMEASURE(), DATESMTD({dateRef}))");
                cg.AddItem("PY", $"CALCULATE(SELECTEDMEASURE(), SAMEPERIODLASTYEAR({dateRef}))");
                cg.AddItem("YoY", $"VAR _Curr = SELECTEDMEASURE()\nVAR _PY = CALCULATE(SELECTEDMEASURE(), SAMEPERIODLASTYEAR({dateRef}))\nRETURN IF(NOT ISBLANK(_Curr) && NOT ISBLANK(_PY), _Curr - _PY)");
                cg.AddItem("YoY %", $"VAR _Curr = SELECTEDMEASURE()\nVAR _PY = CALCULATE(SELECTEDMEASURE(), SAMEPERIODLASTYEAR({dateRef}))\nRETURN DIVIDE(_Curr - _PY, _PY)", formatStringExpression: "\"+0.0%;-0.0%;0.0%\"");
                cg.AddItem("PM", $"CALCULATE(SELECTEDMEASURE(), DATEADD({dateRef}, -1, MONTH))");
                cg.AddItem("MoM", $"VAR _Curr = SELECTEDMEASURE()\nVAR _PM = CALCULATE(SELECTEDMEASURE(), DATEADD({dateRef}, -1, MONTH))\nRETURN IF(NOT ISBLANK(_Curr) && NOT ISBLANK(_PM), _Curr - _PM)");
                cg.AddItem("MoM %", $"VAR _Curr = SELECTEDMEASURE()\nVAR _PM = CALCULATE(SELECTEDMEASURE(), DATEADD({dateRef}, -1, MONTH))\nRETURN DIVIDE(_Curr - _PM, _PM)", formatStringExpression: "\"+0.0%;-0.0%;0.0%\"");
                Info($"Created Calculation Group 'Time Intelligence' with 10 items using {dateRef}.");
                """
        },
        new MacroDefinition
        {
            Id = "macro-model-summary",
            Name = "Print Model Inventory Summary",
            Category = "Diagnostics",
            Description = "Outputs counts of tables, columns, measures, relationships, roles, perspectives, and BPA findings.",
            ValidContexts = "Model",
            IsBuiltIn = true,
            Code = """
                var bpa = AnalyzeBpa();
                Output($"Model: {Model.Name} (Compat {Model.CompatibilityLevel})");
                Output($"Tables: {Model.Tables.Count} | Columns: {Model.AllColumns.Count()} | Measures: {Model.AllMeasures.Count()}");
                Output($"Relationships: {Model.Relationships.Count} | Roles: {Model.Roles.Count} | UDFs: {Model.Functions.Count}");
                Output($"BPA Violations: {bpa.Violations.Count} ({bpa.Violations.Count(v => v.Severity == 3)} errors, {bpa.Violations.Count(v => v.Severity == 2)} warnings)");
                """
        }
    ];
}
