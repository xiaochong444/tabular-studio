using TabularStudio.Core.Model;

namespace TabularStudio.Core.Diff;

public enum DiffAction
{
    Added,
    Removed,
    Modified
}

public sealed record DiffChange(
    DiffAction Action,
    string ObjectType,
    string ObjectPath,
    string? PropertyName = null,
    string? OldValue = null,
    string? NewValue = null);

public sealed record ModelDiffResult(
    IReadOnlyList<DiffChange> Changes)
{
    public bool HasChanges => Changes.Count > 0;
    public int AddedCount => Changes.Count(c => c.Action == DiffAction.Added);
    public int RemovedCount => Changes.Count(c => c.Action == DiffAction.Removed);
    public int ModifiedCount => Changes.Count(c => c.Action == DiffAction.Modified);
}

public static class ModelDiffEngine
{
    public static ModelDiffResult Compare(TabularModel before, TabularModel after)
    {
        var changes = new List<DiffChange>();

        CompareScalar(changes, "Model", before.Name, nameof(before.Name), before.Name, after.Name);
        CompareScalar(changes, "Model", before.Name, nameof(before.CompatibilityLevel), before.CompatibilityLevel.ToString(), after.CompatibilityLevel.ToString());
        CompareScalar(changes, "Model", before.Name, nameof(before.Culture), before.Culture, after.Culture);
        CompareScalar(changes, "Model", before.Name, nameof(before.DiscourageImplicitMeasures), before.DiscourageImplicitMeasures.ToString(), after.DiscourageImplicitMeasures.ToString());

        // Tables
        var beforeTables = before.Tables.ToDictionary(t => t.Name, StringComparer.OrdinalIgnoreCase);
        var afterTables = after.Tables.ToDictionary(t => t.Name, StringComparer.OrdinalIgnoreCase);

        foreach (var (name, bt) in beforeTables)
        {
            if (!afterTables.TryGetValue(name, out var at))
            {
                changes.Add(new DiffChange(DiffAction.Removed, "Table", $"Tables.{name}"));
                continue;
            }
            CompareTable(changes, bt, at);
        }

        foreach (var (name, at) in afterTables)
        {
            if (!beforeTables.ContainsKey(name))
            {
                changes.Add(new DiffChange(DiffAction.Added, "Table", $"Tables.{name}"));
            }
        }

        // Relationships
        var beforeRels = before.Relationships.ToDictionary(RelKey, StringComparer.OrdinalIgnoreCase);
        var afterRels = after.Relationships.ToDictionary(RelKey, StringComparer.OrdinalIgnoreCase);
        foreach (var (k, br) in beforeRels)
        {
            if (!afterRels.TryGetValue(k, out var ar))
            {
                changes.Add(new DiffChange(DiffAction.Removed, "Relationship", $"Relationships.{k}"));
                continue;
            }
            CompareScalar(changes, "Relationship", $"Relationships.{k}", "IsActive", br.IsActive.ToString(), ar.IsActive.ToString());
            CompareScalar(changes, "Relationship", $"Relationships.{k}", "CrossFilteringBehavior", br.CrossFilteringBehavior.ToString(), ar.CrossFilteringBehavior.ToString());
            CompareScalar(changes, "Relationship", $"Relationships.{k}", "FromCardinality", br.FromCardinality.ToString(), ar.FromCardinality.ToString());
            CompareScalar(changes, "Relationship", $"Relationships.{k}", "ToCardinality", br.ToCardinality.ToString(), ar.ToCardinality.ToString());
        }
        foreach (var (k, _) in afterRels)
        {
            if (!beforeRels.ContainsKey(k))
                changes.Add(new DiffChange(DiffAction.Added, "Relationship", $"Relationships.{k}"));
        }

        // Roles
        CompareNamedCollection(changes, "Role", "Roles", before.Roles, after.Roles, (b, a, p) =>
        {
            CompareScalar(changes, "Role", p, "ModelPermission", b.ModelPermission.ToString(), a.ModelPermission.ToString());
            var bp = b.TablePermissions.ToDictionary(x => x.TableName, StringComparer.OrdinalIgnoreCase);
            var ap = a.TablePermissions.ToDictionary(x => x.TableName, StringComparer.OrdinalIgnoreCase);
            foreach (var (tn, btp) in bp)
            {
                if (!ap.TryGetValue(tn, out var atp))
                    changes.Add(new DiffChange(DiffAction.Removed, "TablePermission", $"{p}.Permissions.{tn}"));
                else
                    CompareScalar(changes, "TablePermission", $"{p}.Permissions.{tn}", "FilterExpression", btp.FilterExpression, atp.FilterExpression);
            }
            foreach (var (tn, _) in ap)
            {
                if (!bp.ContainsKey(tn))
                    changes.Add(new DiffChange(DiffAction.Added, "TablePermission", $"{p}.Permissions.{tn}"));
            }
        });

        // Perspectives
        CompareNamedCollection(changes, "Perspective", "Perspectives", before.Perspectives, after.Perspectives, (b, a, p) =>
        {
            if (!b.IncludedTables.SetEquals(a.IncludedTables) || !b.IncludedMeasures.SetEquals(a.IncludedMeasures) || !b.IncludedColumns.SetEquals(a.IncludedColumns))
                changes.Add(new DiffChange(DiffAction.Modified, "Perspective", p, "Membership", $"{b.IncludedTables.Count}T/{b.IncludedMeasures.Count}M", $"{a.IncludedTables.Count}T/{a.IncludedMeasures.Count}M"));
        });

        // Functions (DAX UDFs)
        CompareNamedCollection(changes, "Function", "Functions", before.Functions, after.Functions, (b, a, p) =>
        {
            CompareScalar(changes, "Function", p, "Expression", b.Expression, a.Expression);
            CompareScalar(changes, "Function", p, "Description", b.Description, a.Description);
        });

        // Named Expressions
        CompareNamedCollection(changes, "Expression", "Expressions", before.Expressions, after.Expressions, (b, a, p) =>
        {
            CompareScalar(changes, "Expression", p, "Expression", b.Expression, a.Expression);
        });

        return new ModelDiffResult(changes);
    }

    private static string RelKey(TabularRelationship r) =>
        $"{r.FromTable}[{r.FromColumn}]->{r.ToTable}[{r.ToColumn}]";

    private static void CompareTable(List<DiffChange> changes, TabularTable bt, TabularTable at)
    {
        var prefix = $"Tables.{bt.Name}";
        CompareScalar(changes, "Table", prefix, "Description", bt.Description, at.Description);
        CompareScalar(changes, "Table", prefix, "IsHidden", bt.IsHidden.ToString(), at.IsHidden.ToString());
        CompareScalar(changes, "Table", prefix, "TableGroup", bt.TableGroup, at.TableGroup);
        CompareScalar(changes, "Table", prefix, "DataCategory", bt.DataCategory, at.DataCategory);

        CompareNamedCollection(changes, "Column", $"{prefix}.Columns", bt.Columns, at.Columns, (b, a, p) =>
        {
            CompareScalar(changes, "Column", p, "DataType", b.DataType.ToString(), a.DataType.ToString());
            CompareScalar(changes, "Column", p, "Expression", b.Expression, a.Expression);
            CompareScalar(changes, "Column", p, "FormatString", b.FormatString, a.FormatString);
            CompareScalar(changes, "Column", p, "DisplayFolder", b.DisplayFolder, a.DisplayFolder);
            CompareScalar(changes, "Column", p, "Description", b.Description, a.Description);
            CompareScalar(changes, "Column", p, "IsHidden", b.IsHidden.ToString(), a.IsHidden.ToString());
            CompareScalar(changes, "Column", p, "SummarizeBy", b.SummarizeBy.ToString(), a.SummarizeBy.ToString());
            CompareScalar(changes, "Column", p, "SortByColumn", b.SortByColumn, a.SortByColumn);
            CompareScalar(changes, "Column", p, "IsAvailableInMdx", b.IsAvailableInMdx.ToString(), a.IsAvailableInMdx.ToString());
        });

        CompareNamedCollection(changes, "Measure", $"{prefix}.Measures", bt.Measures, at.Measures, (b, a, p) =>
        {
            CompareScalar(changes, "Measure", p, "Expression", b.Expression, a.Expression);
            CompareScalar(changes, "Measure", p, "FormatString", b.FormatString, a.FormatString);
            CompareScalar(changes, "Measure", p, "FormatStringExpression", b.FormatStringExpression, a.FormatStringExpression);
            CompareScalar(changes, "Measure", p, "DisplayFolder", b.DisplayFolder, a.DisplayFolder);
            CompareScalar(changes, "Measure", p, "Description", b.Description, a.Description);
            CompareScalar(changes, "Measure", p, "IsHidden", b.IsHidden.ToString(), a.IsHidden.ToString());
        });

        CompareNamedCollection(changes, "Partition", $"{prefix}.Partitions", bt.Partitions, at.Partitions, (b, a, p) =>
        {
            CompareScalar(changes, "Partition", p, "Mode", b.Mode.ToString(), a.Mode.ToString());
            CompareScalar(changes, "Partition", p, "Expression", b.Expression, a.Expression);
        });

        CompareNamedCollection(changes, "Hierarchy", $"{prefix}.Hierarchies", bt.Hierarchies, at.Hierarchies, (b, a, p) =>
        {
            var bl = string.Join(" > ", b.Levels.OrderBy(l => l.Ordinal).Select(l => l.ColumnName));
            var al = string.Join(" > ", a.Levels.OrderBy(l => l.Ordinal).Select(l => l.ColumnName));
            CompareScalar(changes, "Hierarchy", p, "Levels", bl, al);
        });

        if (bt.CalculationGroup is not null && at.CalculationGroup is not null)
        {
            CompareNamedCollection(changes, "CalculationItem", $"{prefix}.CalculationItems",
                bt.CalculationGroup.CalculationItems, at.CalculationGroup.CalculationItems, (b, a, p) =>
                {
                    CompareScalar(changes, "CalculationItem", p, "Expression", b.Expression, a.Expression);
                    CompareScalar(changes, "CalculationItem", p, "Ordinal", b.Ordinal.ToString(), a.Ordinal.ToString());
                    CompareScalar(changes, "CalculationItem", p, "FormatStringExpression", b.FormatStringExpression, a.FormatStringExpression);
                });
        }
    }

    private static void CompareNamedCollection<T>(
        List<DiffChange> changes, string typeName, string pathPrefix,
        IEnumerable<T> before, IEnumerable<T> after,
        Action<T, T, string> compareProps) where T : TabularObject
    {
        var bMap = before.ToDictionary(x => x.Name, StringComparer.OrdinalIgnoreCase);
        var aMap = after.ToDictionary(x => x.Name, StringComparer.OrdinalIgnoreCase);

        foreach (var (name, bObj) in bMap)
        {
            var path = $"{pathPrefix}.{name}";
            if (!aMap.TryGetValue(name, out var aObj))
                changes.Add(new DiffChange(DiffAction.Removed, typeName, path));
            else
                compareProps(bObj, aObj, path);
        }

        foreach (var (name, _) in aMap)
        {
            if (!bMap.ContainsKey(name))
                changes.Add(new DiffChange(DiffAction.Added, typeName, $"{pathPrefix}.{name}"));
        }
    }

    private static void CompareScalar(List<DiffChange> changes, string objType, string path, string prop, string? oldVal, string? newVal)
    {
        if (!string.Equals(oldVal ?? string.Empty, newVal ?? string.Empty, StringComparison.Ordinal))
        {
            changes.Add(new DiffChange(DiffAction.Modified, objType, path, prop, oldVal, newVal));
        }
    }
}
