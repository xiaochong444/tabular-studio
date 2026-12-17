using System.Linq.Dynamic.Core;
using System.Linq.Expressions;
using System.Text.Json;
using TabularStudio.Core.Model;
using TabularStudio.Dax.Analyzer;

namespace TabularStudio.Bpa.Rules;

public enum BpaSeverity
{
    Info = 1,
    Warning = 2,
    Error = 3
}

public sealed class BpaRule
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = "General";
    public string Description { get; set; } = string.Empty;
    public int Severity { get; set; } = 2; // 1=Info, 2=Warning, 3=Error
    public List<string> Scope { get; set; } = [];
    public string Expression { get; set; } = string.Empty;
    public string? FixExpression { get; set; }
    public bool IsEnabled { get; set; } = true;
    public bool IsBuiltIn { get; set; }
}

public sealed record BpaViolation(
    string RuleId,
    string RuleName,
    string Category,
    int Severity,
    string Description,
    string ObjectId,
    string ObjectName,
    string ObjectType,
    string ObjectPath,
    string? TableName,
    bool HasAutoFix,
    string? FixExpression);

public sealed record BpaRuleError(string RuleId, string Message);

public sealed record BpaAnalysisResult(
    IReadOnlyList<BpaViolation> Violations,
    IReadOnlyList<BpaRuleError> Errors,
    int RulesEvaluated,
    DateTimeOffset AnalyzedAt);

/// <summary>
/// Dynamic LINQ-powered Best Practice Analyzer (BPA) engine matching Tabular Editor's rule model.
/// Evaluates both built-in rules and user-defined LINQ Dynamic expressions against TOM objects.
/// </summary>
public sealed class BpaAnalyzerEngine
{
    private readonly List<BpaRule> _rules = [];

    public BpaAnalyzerEngine()
    {
        _rules.AddRange(BuiltInBpaRules.CreateDefaults());
    }

    public IReadOnlyList<BpaRule> Rules => _rules;

    public void AddOrUpdateRule(BpaRule rule)
    {
        var idx = _rules.FindIndex(r => r.Id.Equals(rule.Id, StringComparison.OrdinalIgnoreCase));
        if (idx >= 0) _rules[idx] = rule;
        else _rules.Add(rule);
    }

    public bool RemoveRule(string ruleId) =>
        _rules.RemoveAll(r => r.Id.Equals(ruleId, StringComparison.OrdinalIgnoreCase)) > 0;

    public string ExportRulesJson() =>
        JsonSerializer.Serialize(new { Rules = _rules }, new JsonSerializerOptions { WriteIndented = true });

    public int ImportRulesJson(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        JsonElement arr = root.ValueKind == JsonValueKind.Array
            ? root
            : root.TryGetProperty("Rules", out var r1) ? r1 : root.GetProperty("rules");

        int count = 0;
        foreach (var el in arr.EnumerateArray())
        {
            var rule = new BpaRule
            {
                Id = el.TryGetProperty("ID", out var id1) ? id1.GetString() ?? Guid.NewGuid().ToString("N")
                    : el.TryGetProperty("id", out var id2) ? id2.GetString() ?? Guid.NewGuid().ToString("N")
                    : Guid.NewGuid().ToString("N"),
                Name = el.TryGetProperty("Name", out var n1) ? n1.GetString() ?? "Rule"
                    : el.TryGetProperty("name", out var n2) ? n2.GetString() ?? "Rule" : "Rule",
                Category = el.TryGetProperty("Category", out var c1) ? c1.GetString() ?? "Custom"
                    : el.TryGetProperty("category", out var c2) ? c2.GetString() ?? "Custom" : "Custom",
                Description = el.TryGetProperty("Description", out var d1) ? d1.GetString() ?? ""
                    : el.TryGetProperty("description", out var d2) ? d2.GetString() ?? "" : "",
                Severity = el.TryGetProperty("Severity", out var s1) ? s1.GetInt32()
                    : el.TryGetProperty("severity", out var s2) ? s2.GetInt32() : 2,
                Expression = el.TryGetProperty("Expression", out var e1) ? e1.GetString() ?? "false"
                    : el.TryGetProperty("expression", out var e2) ? e2.GetString() ?? "false" : "false",
                FixExpression = el.TryGetProperty("FixExpression", out var f1) ? f1.GetString()
                    : el.TryGetProperty("fixExpression", out var f2) ? f2.GetString() : null,
                IsEnabled = true
            };

            if (el.TryGetProperty("Scope", out var sc) || el.TryGetProperty("scope", out sc))
            {
                if (sc.ValueKind == JsonValueKind.String)
                    rule.Scope = sc.GetString()!.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
                else if (sc.ValueKind == JsonValueKind.Array)
                    rule.Scope = sc.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => !string.IsNullOrEmpty(x)).ToList();
            }

            AddOrUpdateRule(rule);
            count++;
        }
        return count;
    }

    public BpaAnalysisResult Analyze(TabularModel model)
    {
        var violations = new List<BpaViolation>();
        var errors = new List<BpaRuleError>();
        var ignoredRules = ParseIgnoredRules(model);

        var activeRules = _rules.Where(r => r.IsEnabled && !ignoredRules.Contains(r.Id)).ToList();
        var fkColumns = model.Relationships
            .Select(r => $"{r.FromTable}.{r.FromColumn}")
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var rule in activeRules)
        {
            try
            {
                if (rule.Expression.StartsWith("@BUILTIN:", StringComparison.OrdinalIgnoreCase))
                {
                    EvaluateBuiltInSpecialized(rule, model, fkColumns, violations);
                    continue;
                }

                foreach (var scope in rule.Scope)
                {
                    EvaluateDynamicRule(rule, scope, model, violations);
                }
            }
            catch (Exception ex)
            {
                errors.Add(new BpaRuleError(rule.Id, ex.Message));
            }
        }

        return new BpaAnalysisResult(
            violations.OrderByDescending(v => v.Severity).ThenBy(v => v.Category).ThenBy(v => v.ObjectPath).ToList(),
            errors,
            activeRules.Count,
            DateTimeOffset.UtcNow);
    }

    private static void EvaluateDynamicRule(BpaRule rule, string scope, TabularModel model, List<BpaViolation> violations)
    {
        switch (scope.ToLowerInvariant())
        {
            case "model":
                if (EvaluatePredicate(model, rule.Expression))
                    violations.Add(MakeViolation(rule, model.Id, model.Name, "Model", model.Name, null));
                break;

            case "table":
                var tblPred = CompilePredicate<TabularTable>(rule.Expression);
                foreach (var t in model.Tables)
                    if (tblPred(t))
                        violations.Add(MakeViolation(rule, t.Id, t.Name, "Table", $"Tables.{t.Name}", t.Name));
                break;

            case "measure":
                var mPred = CompilePredicate<TabularMeasure>(rule.Expression);
                foreach (var m in model.AllMeasures)
                    if (mPred(m))
                        violations.Add(MakeViolation(rule, m.Id, m.Name, "Measure", $"{m.TableName}[{m.Name}]", m.TableName));
                break;

            case "column":
            case "datacolumn":
            case "calculatedcolumn":
                var cPred = CompilePredicate<TabularColumn>(rule.Expression);
                var cols = scope.Equals("calculatedcolumn", StringComparison.OrdinalIgnoreCase)
                    ? model.AllColumns.Where(c => c.ColumnType == ColumnType.Calculated)
                    : scope.Equals("datacolumn", StringComparison.OrdinalIgnoreCase)
                        ? model.AllColumns.Where(c => c.ColumnType == ColumnType.Data)
                        : model.AllColumns;
                foreach (var c in cols)
                    if (cPred(c))
                        violations.Add(MakeViolation(rule, c.Id, c.Name, c.ColumnType == ColumnType.Calculated ? "CalculatedColumn" : "Column", $"'{c.TableName}'[{c.Name}]", c.TableName));
                break;

            case "relationship":
                var rPred = CompilePredicate<TabularRelationship>(rule.Expression);
                foreach (var r in model.Relationships)
                    if (rPred(r))
                        violations.Add(MakeViolation(rule, r.Id, $"{r.FromTable}[{r.FromColumn}] -> {r.ToTable}[{r.ToColumn}]", "Relationship", $"Relationships.{r.FromTable}.{r.FromColumn}", r.FromTable));
                break;

            case "role":
                var rolePred = CompilePredicate<TabularRole>(rule.Expression);
                foreach (var role in model.Roles)
                    if (rolePred(role))
                        violations.Add(MakeViolation(rule, role.Id, role.Name, "Role", $"Roles.{role.Name}", null));
                break;

            case "partition":
                var pPred = CompilePredicate<TabularPartition>(rule.Expression);
                foreach (var p in model.AllPartitions)
                    if (pPred(p))
                        violations.Add(MakeViolation(rule, p.Id, p.Name, "Partition", $"{p.TableName}.Partitions.{p.Name}", p.TableName));
                break;
        }
    }

    private static void EvaluateBuiltInSpecialized(BpaRule rule, TabularModel model, HashSet<string> fkColumns, List<BpaViolation> violations)
    {
        switch (rule.Expression)
        {
            case "@BUILTIN:HIDE_FOREIGN_KEYS":
                foreach (var c in model.AllColumns)
                {
                    if (!c.IsHidden && fkColumns.Contains($"{c.TableName}.{c.Name}"))
                        violations.Add(MakeViolation(rule, c.Id, c.Name, "Column", $"'{c.TableName}'[{c.Name}]", c.TableName));
                }
                break;

            case "@BUILTIN:DAX_UNUSED_VARIABLE":
                foreach (var m in model.AllMeasures)
                {
                    var res = DaxSemanticAnalyzer.Analyze(m.Expression, model, m.TableName);
                    if (res.UnusedVariables.Count > 0)
                        violations.Add(MakeViolation(rule, m.Id, m.Name, "Measure", $"{m.TableName}[{m.Name}]", m.TableName));
                }
                break;

            case "@BUILTIN:DAX_USE_DIVIDE":
                foreach (var m in model.AllMeasures)
                {
                    var res = DaxSemanticAnalyzer.Analyze(m.Expression, model, m.TableName);
                    if (res.Diagnostics.Any(d => d.Code == "DAX204"))
                        violations.Add(MakeViolation(rule, m.Id, m.Name, "Measure", $"{m.TableName}[{m.Name}]", m.TableName));
                }
                break;

            case "@BUILTIN:DATE_TABLE_EXISTS":
                bool hasDateTable = model.Tables.Any(t =>
                    string.Equals(t.DataCategory, "Time", StringComparison.OrdinalIgnoreCase) || t.Calendars.Count > 0);
                if (!hasDateTable && model.Tables.Count > 0)
                    violations.Add(MakeViolation(rule, model.Id, model.Name, "Model", model.Name, null));
                break;

            case "@BUILTIN:ISOLATED_TABLES":
                var connected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var r in model.Relationships) { connected.Add(r.FromTable); connected.Add(r.ToTable); }
                foreach (var t in model.Tables.Where(t => !t.IsCalculationGroup && !t.IsHidden && t.Columns.Count > 0))
                {
                    if (!connected.Contains(t.Name) && model.Tables.Count > 1)
                        violations.Add(MakeViolation(rule, t.Id, t.Name, "Table", $"Tables.{t.Name}", t.Name));
                }
                break;
        }
    }

    private static Func<T, bool> CompilePredicate<T>(string expr)
    {
        var config = new ParsingConfig { AllowEqualsAndToStringMethodsOnObject = true };
        var param = Expression.Parameter(typeof(T), "it");
        var lambda = DynamicExpressionParser.ParseLambda(config, new[] { param }, typeof(bool), expr);
        return (Func<T, bool>)lambda.Compile();
    }

    private static bool EvaluatePredicate<T>(T target, string expr) => CompilePredicate<T>(expr)(target);

    private static HashSet<string> ParseIgnoredRules(TabularModel model)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!model.Annotations.TryGetValue("BestPracticeAnalyzer_IgnoreRules", out var raw) || string.IsNullOrWhiteSpace(raw))
            return set;
        try
        {
            using var doc = JsonDocument.Parse(raw);
            if (doc.RootElement.TryGetProperty("RuleIDs", out var arr) && arr.ValueKind == JsonValueKind.Array)
                foreach (var e in arr.EnumerateArray())
                    if (e.GetString() is { } s) set.Add(s);
        }
        catch { /* ignore malformed annotation */ }
        return set;
    }

    private static BpaViolation MakeViolation(BpaRule rule, string objId, string objName, string objType, string path, string? tableName) =>
        new(rule.Id, rule.Name, rule.Category, rule.Severity, rule.Description, objId, objName, objType, path, tableName,
            !string.IsNullOrWhiteSpace(rule.FixExpression), rule.FixExpression);
}

public static class BuiltInBpaRules
{
    public static IReadOnlyList<BpaRule> CreateDefaults() =>
    [
        new BpaRule
        {
            Id = "DAX_USE_DIVIDE",
            Name = "Use DIVIDE() instead of '/' operator",
            Category = "DAX Expressions",
            Description = "Using DIVIDE() safely handles division by zero and produces cleaner execution plans.",
            Severity = 2,
            Scope = ["Measure"],
            Expression = "@BUILTIN:DAX_USE_DIVIDE",
            IsBuiltIn = true
        },
        new BpaRule
        {
            Id = "DAX_AVOID_IFERROR",
            Name = "Avoid IFERROR() in DAX expressions",
            Category = "DAX Expressions",
            Description = "IFERROR() degrades Storage Engine performance. Use DIVIDE() or explicit checks instead.",
            Severity = 3,
            Scope = ["Measure"],
            Expression = "Expression.ToUpper().Contains(\"IFERROR(\")",
            IsBuiltIn = true
        },
        new BpaRule
        {
            Id = "DAX_UNUSED_VARIABLE",
            Name = "Remove unused VAR declarations",
            Category = "DAX Expressions",
            Description = "Declared VAR variables that are never referenced add noise and can confuse maintainers.",
            Severity = 2,
            Scope = ["Measure"],
            Expression = "@BUILTIN:DAX_UNUSED_VARIABLE",
            IsBuiltIn = true
        },
        new BpaRule
        {
            Id = "PERF_HIDE_FOREIGN_KEYS",
            Name = "Hide foreign key columns",
            Category = "Performance",
            Description = "Columns on the many-side of relationships should be hidden so report authors slice by dimension attributes.",
            Severity = 2,
            Scope = ["Column"],
            Expression = "@BUILTIN:HIDE_FOREIGN_KEYS",
            FixExpression = "Selected.Column.IsHidden = true;",
            IsBuiltIn = true
        },
        new BpaRule
        {
            Id = "PERF_AVOID_FLOATING_POINT",
            Name = "Do not use floating point data types (Double)",
            Category = "Performance",
            Description = "Prefer Decimal (Fixed Decimal) or Int64 over Double to avoid precision loss and improve VertiPaq compression.",
            Severity = 2,
            Scope = ["Column"],
            Expression = "DataType.ToString() == \"Double\"",
            IsBuiltIn = true
        },
        new BpaRule
        {
            Id = "PERF_AVOID_BIDIRECTIONAL_REL",
            Name = "Avoid bi-directional relationships against high-cardinality columns",
            Category = "Performance",
            Description = "Bi-directional cross-filtering introduces ambiguity and query overhead unless intentionally designed.",
            Severity = 2,
            Scope = ["Relationship"],
            Expression = "CrossFilteringBehavior.ToString() == \"BothDirections\"",
            IsBuiltIn = true
        },
        new BpaRule
        {
            Id = "PERF_AVOID_MANY_TO_MANY",
            Name = "Avoid many-to-many relationships",
            Category = "Performance",
            Description = "Consider introducing a bridge table instead of direct many-to-many relationships.",
            Severity = 2,
            Scope = ["Relationship"],
            Expression = "FromCardinality.ToString() == \"Many\" and ToCardinality.ToString() == \"Many\"",
            IsBuiltIn = true
        },
        new BpaRule
        {
            Id = "PERF_DISABLE_MDX_HIDDEN_COLS",
            Name = "Set IsAvailableInMDX to false on non-attribute hidden columns",
            Category = "Performance",
            Description = "Disabling attribute hierarchies on hidden key/numeric columns reduces model memory and refresh time.",
            Severity = 1,
            Scope = ["Column"],
            Expression = "IsHidden and IsAvailableInMdx and not IsKey and (DataType.ToString() == \"Int64\" or DataType.ToString() == \"Decimal\")",
            FixExpression = "Selected.Column.IsAvailableInMdx = false;",
            IsBuiltIn = true
        },
        new BpaRule
        {
            Id = "PERF_AVOID_CALC_COLUMNS",
            Name = "Evaluate whether calculated columns can be pushed upstream",
            Category = "Performance",
            Description = "Calculated columns are compressed less effectively than source columns and consume RAM.",
            Severity = 1,
            Scope = ["CalculatedColumn"],
            Expression = "true",
            IsBuiltIn = true
        },
        new BpaRule
        {
            Id = "FMT_MEASURES_FORMAT_STRING",
            Name = "Provide format string for visible measures",
            Category = "Formatting",
            Description = "Visible measures should define an explicit FormatString or dynamic FormatStringExpression.",
            Severity = 2,
            Scope = ["Measure"],
            Expression = "not IsHidden and string.IsNullOrWhiteSpace(FormatString) and string.IsNullOrWhiteSpace(FormatStringExpression)",
            FixExpression = "Selected.Measure.FormatString = \"#,0\";",
            IsBuiltIn = true
        },
        new BpaRule
        {
            Id = "FMT_NUMERIC_SUMMARIZE_NONE",
            Name = "Do not summarize numeric columns (use explicit measures)",
            Category = "Formatting",
            Description = "Visible numeric columns should have SummarizeBy set to None to discourage implicit aggregation.",
            Severity = 2,
            Scope = ["Column"],
            Expression = "not IsHidden and (DataType.ToString() == \"Int64\" or DataType.ToString() == \"Decimal\" or DataType.ToString() == \"Double\") and SummarizeBy.ToString() == \"Default\"",
            FixExpression = "Selected.Column.SummarizeBy = TabularStudio.Core.Model.SummarizeBy.None;",
            IsBuiltIn = true
        },
        new BpaRule
        {
            Id = "FMT_MONTH_SORT_BY",
            Name = "Sort Month name column by Month number column",
            Category = "Formatting",
            Description = "Text columns named Month should have SortByColumn configured so visuals sort chronologically.",
            Severity = 2,
            Scope = ["Column"],
            Expression = "Name.ToLower() == \"month\" and DataType.ToString() == \"String\" and string.IsNullOrWhiteSpace(SortByColumn)",
            IsBuiltIn = true
        },
        new BpaRule
        {
            Id = "MAINT_MEASURE_DESCRIPTIONS",
            Name = "Visible measures should have descriptions",
            Category = "Maintenance",
            Description = "Documenting measures improves self-service BI discoverability and AI copilot accuracy.",
            Severity = 1,
            Scope = ["Measure"],
            Expression = "not IsHidden and string.IsNullOrWhiteSpace(Description)",
            IsBuiltIn = true
        },
        new BpaRule
        {
            Id = "MAINT_TABLE_DESCRIPTIONS",
            Name = "Visible tables should have descriptions",
            Category = "Maintenance",
            Description = "Add business descriptions to visible tables for model governance.",
            Severity = 1,
            Scope = ["Table"],
            Expression = "not IsHidden and string.IsNullOrWhiteSpace(Description)",
            IsBuiltIn = true
        },
        new BpaRule
        {
            Id = "MAINT_DISCOURAGE_IMPLICIT_MEASURES",
            Name = "Set DiscourageImplicitMeasures to true",
            Category = "Maintenance",
            Description = "Required when using Calculation Groups and recommended for enterprise semantic models.",
            Severity = 2,
            Scope = ["Model"],
            Expression = "not DiscourageImplicitMeasures",
            FixExpression = "Model.DiscourageImplicitMeasures = true;",
            IsBuiltIn = true
        },
        new BpaRule
        {
            Id = "MAINT_DATE_TABLE_EXISTS",
            Name = "Model should mark a Date table or configure Calendar metadata",
            Category = "Modeling",
            Description = "Time intelligence functions require a dedicated Date table with DataCategory = Time or Calendar mappings.",
            Severity = 2,
            Scope = ["Model"],
            Expression = "@BUILTIN:DATE_TABLE_EXISTS",
            IsBuiltIn = true
        },
        new BpaRule
        {
            Id = "MAINT_ENSURE_TABLES_CONNECTED",
            Name = "Ensure visible data tables participate in relationships",
            Category = "Modeling",
            Description = "Disconnected non-parameter tables may indicate missing star-schema joins.",
            Severity = 1,
            Scope = ["Table"],
            Expression = "@BUILTIN:ISOLATED_TABLES",
            IsBuiltIn = true
        },
        new BpaRule
        {
            Id = "NAMING_NO_LEADING_TRAILING_SPACES",
            Name = "Object names should not contain leading or trailing spaces",
            Category = "Naming",
            Description = "Leading or trailing whitespace causes hard-to-spot DAX reference bugs.",
            Severity = 3,
            Scope = ["Table", "Column", "Measure"],
            Expression = "Name != Name.Trim()",
            IsBuiltIn = true
        },
        new BpaRule
        {
            Id = "SEC_ROLE_NO_PERMISSIONS",
            Name = "RLS role has no table filter permissions configured",
            Category = "Security",
            Description = "A Read role without table permissions grants unrestricted access to all rows.",
            Severity = 1,
            Scope = ["Role"],
            Expression = "ModelPermission.ToString() == \"Read\" and TablePermissions.Count == 0",
            IsBuiltIn = true
        }
    ];
}
