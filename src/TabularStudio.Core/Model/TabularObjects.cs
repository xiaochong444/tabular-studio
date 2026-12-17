using System.Text.Json.Serialization;

namespace TabularStudio.Core.Model;

public abstract class TabularObject
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? LineageTag { get; set; }
    public Dictionary<string, string> Annotations { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> ExtendedProperties { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public abstract TabularObjectType ObjectType { get; }

    public string GetAnnotation(string key) => Annotations.TryGetValue(key, out var v) ? v : string.Empty;
    public void SetAnnotation(string key, string value) => Annotations[key] = value;
    public bool HasAnnotation(string key) => Annotations.ContainsKey(key);
}

public sealed class TabularModel : TabularObject
{
    public override TabularObjectType ObjectType => TabularObjectType.Model;

    public string DatabaseName { get; set; } = "SemanticModel";
    public int CompatibilityLevel { get; set; } = 1702;
    public string Culture { get; set; } = "en-US";
    public string DefaultPowerBIDataSourceVersion { get; set; } = "powerBI_V3";
    public ModeType DefaultMode { get; set; } = ModeType.Import;
    public DirectLakeBehavior DirectLakeBehavior { get; set; } = DirectLakeBehavior.Automatic;
    public bool DiscourageImplicitMeasures { get; set; }
    public string? SourcePath { get; set; }
    public string? ServerName { get; set; }
    public DateTime? ServerLastSchemaUpdateUtc { get; set; }
    public int? ServerCompatibilityLevel { get; set; }
    public ModelSourceType SourceType { get; set; } = ModelSourceType.InMemory;
    public SaveFormat SaveFormat { get; set; } = SaveFormat.Bim;

    public List<TabularDataSource> DataSources { get; set; } = [];
    public List<TabularTable> Tables { get; set; } = [];
    public List<TabularRelationship> Relationships { get; set; } = [];
    public List<TabularNamedExpression> Expressions { get; set; } = [];
    public List<TabularRole> Roles { get; set; } = [];
    public List<TabularPerspective> Perspectives { get; set; } = [];
    public List<TabularCulture> Cultures { get; set; } = [];
    public List<TabularDaxFunction> Functions { get; set; } = [];
    public List<string> QueryGroups { get; set; } = [];

    [JsonIgnore]
    public IEnumerable<TabularMeasure> AllMeasures => Tables.SelectMany(t => t.Measures);

    [JsonIgnore]
    public IEnumerable<TabularColumn> AllColumns => Tables.SelectMany(t => t.Columns);

    [JsonIgnore]
    public IEnumerable<TabularHierarchy> AllHierarchies => Tables.SelectMany(t => t.Hierarchies);

    [JsonIgnore]
    public IEnumerable<TabularPartition> AllPartitions => Tables.SelectMany(t => t.Partitions);

    public TabularTable? GetTable(string name) =>
        Tables.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));

    public TabularTable AddTable(string name, string? description = null, string? tableGroup = null)
    {
        var table = new TabularTable
        {
            Name = name,
            Description = description,
            TableGroup = tableGroup
        };
        Tables.Add(table);
        return table;
    }

    public TabularTable AddCalculationGroup(string name, int precedence = 0, string columnName = "Time Calculation")
    {
        var table = new TabularTable
        {
            Name = name,
            CalculationGroup = new TabularCalculationGroup { Precedence = precedence }
        };
        table.Columns.Add(new TabularColumn
        {
            Name = columnName,
            TableName = name,
            DataType = DataType.String,
            SourceColumn = "Name",
            SortByColumn = "Ordinal"
        });
        table.Columns.Add(new TabularColumn
        {
            Name = "Ordinal",
            TableName = name,
            DataType = DataType.Int64,
            SourceColumn = "Ordinal",
            IsHidden = true
        });
        table.Partitions.Add(new TabularPartition
        {
            Name = name,
            Mode = ModeType.Import,
            SourceType = PartitionSourceType.Calculated,
            Expression = string.Empty
        });
        Tables.Add(table);
        return table;
    }

    public TabularRelationship AddRelationship(
        string fromTable, string fromColumn,
        string toTable, string toColumn,
        RelationshipCardinality fromCardinality = RelationshipCardinality.Many,
        RelationshipCardinality toCardinality = RelationshipCardinality.One,
        CrossFilteringBehavior crossFilter = CrossFilteringBehavior.OneDirection,
        bool isActive = true)
    {
        var rel = new TabularRelationship
        {
            Name = Guid.NewGuid().ToString(),
            FromTable = fromTable,
            FromColumn = fromColumn,
            ToTable = toTable,
            ToColumn = toColumn,
            FromCardinality = fromCardinality,
            ToCardinality = toCardinality,
            CrossFilteringBehavior = crossFilter,
            IsActive = isActive
        };
        Relationships.Add(rel);
        return rel;
    }

    public TabularRole AddRole(string name, ModelPermission permission = ModelPermission.Read)
    {
        var role = new TabularRole { Name = name, ModelPermission = permission };
        Roles.Add(role);
        return role;
    }

    public TabularPerspective AddPerspective(string name)
    {
        var p = new TabularPerspective { Name = name };
        Perspectives.Add(p);
        return p;
    }

    public TabularDaxFunction AddFunction(string fullName, string expression, string? description = null)
    {
        var fn = new TabularDaxFunction
        {
            Name = fullName,
            Expression = expression,
            Description = description
        };
        Functions.Add(fn);
        return fn;
    }

    public TabularObject? FindById(string id)
    {
        if (Id == id) return this;
        foreach (var ds in DataSources) if (ds.Id == id) return ds;
        foreach (var ex in Expressions) if (ex.Id == id) return ex;
        foreach (var r in Relationships) if (r.Id == id) return r;
        foreach (var role in Roles) if (role.Id == id) return role;
        foreach (var p in Perspectives) if (p.Id == id) return p;
        foreach (var c in Cultures) if (c.Id == id) return c;
        foreach (var fn in Functions) if (fn.Id == id) return fn;
        foreach (var t in Tables)
        {
            if (t.Id == id) return t;
            foreach (var col in t.Columns) if (col.Id == id) return col;
            foreach (var m in t.Measures) if (m.Id == id) return m;
            foreach (var h in t.Hierarchies)
            {
                if (h.Id == id) return h;
                foreach (var l in h.Levels) if (l.Id == id) return l;
            }
            foreach (var pt in t.Partitions) if (pt.Id == id) return pt;
            foreach (var cal in t.Calendars) if (cal.Id == id) return cal;
            if (t.CalculationGroup is { } cg)
            {
                if (cg.Id == id) return cg;
                foreach (var ci in cg.CalculationItems) if (ci.Id == id) return ci;
            }
        }
        return null;
    }

    public void NormalizeParentLinks()
    {
        foreach (var t in Tables)
        {
            foreach (var c in t.Columns) c.TableName = t.Name;
            foreach (var m in t.Measures) m.TableName = t.Name;
            foreach (var h in t.Hierarchies) h.TableName = t.Name;
            foreach (var p in t.Partitions) p.TableName = t.Name;
            foreach (var cal in t.Calendars) cal.TableName = t.Name;
            if (t.CalculationGroup is { } cg)
            {
                cg.TableName = t.Name;
                foreach (var ci in cg.CalculationItems) ci.TableName = t.Name;
            }
        }
    }
}

public sealed class TabularTable : TabularObject
{
    public override TabularObjectType ObjectType => TabularObjectType.Table;

    public bool IsHidden { get; set; }
    public bool IsPrivate { get; set; }
    public string? DataCategory { get; set; }
    public string? TableGroup { get; set; }
    public bool ShowAsVariationsOnly { get; set; }
    public string? CalculationExpression { get; set; }

    public List<TabularColumn> Columns { get; set; } = [];
    public List<TabularMeasure> Measures { get; set; } = [];
    public List<TabularHierarchy> Hierarchies { get; set; } = [];
    public List<TabularPartition> Partitions { get; set; } = [];
    public List<TabularCalendar> Calendars { get; set; } = [];
    public TabularCalculationGroup? CalculationGroup { get; set; }
    public TabularRefreshPolicy? RefreshPolicy { get; set; }

    [JsonIgnore]
    public bool IsCalculated => Partitions.Any(p => p.SourceType == PartitionSourceType.Calculated) && CalculationGroup is null;

    [JsonIgnore]
    public bool IsCalculationGroup => CalculationGroup is not null;

    public TabularMeasure AddMeasure(string name, string expression, string? displayFolder = null, string? formatString = null, string? description = null)
    {
        var m = new TabularMeasure
        {
            Name = name,
            TableName = Name,
            Expression = expression,
            DisplayFolder = displayFolder,
            FormatString = formatString,
            Description = description
        };
        Measures.Add(m);
        return m;
    }

    public TabularColumn AddColumn(string name, DataType dataType = DataType.String, string? sourceColumn = null, bool isHidden = false, string? formatString = null)
    {
        var c = new TabularColumn
        {
            Name = name,
            TableName = Name,
            ColumnType = ColumnType.Data,
            DataType = dataType,
            SourceColumn = sourceColumn ?? name,
            IsHidden = isHidden,
            FormatString = formatString
        };
        Columns.Add(c);
        return c;
    }

    public TabularColumn AddCalculatedColumn(string name, string expression, DataType dataType = DataType.String, string? formatString = null)
    {
        var c = new TabularColumn
        {
            Name = name,
            TableName = Name,
            ColumnType = ColumnType.Calculated,
            DataType = dataType,
            Expression = expression,
            FormatString = formatString
        };
        Columns.Add(c);
        return c;
    }

    public TabularHierarchy AddHierarchy(string name, params string[] columnNames)
    {
        var h = new TabularHierarchy { Name = name, TableName = Name };
        for (int i = 0; i < columnNames.Length; i++)
        {
            h.Levels.Add(new TabularLevel
            {
                Name = columnNames[i],
                ColumnName = columnNames[i],
                Ordinal = i
            });
        }
        Hierarchies.Add(h);
        return h;
    }

    public TabularPartition AddPartition(string name, PartitionSourceType sourceType, string expression, ModeType mode = ModeType.Import, string? dataSourceName = null)
    {
        var p = new TabularPartition
        {
            Name = name,
            TableName = Name,
            SourceType = sourceType,
            Expression = expression,
            Mode = mode,
            DataSourceName = dataSourceName
        };
        Partitions.Add(p);
        return p;
    }
}

public sealed class TabularColumn : TabularObject
{
    public override TabularObjectType ObjectType => TabularObjectType.Column;

    public string TableName { get; set; } = string.Empty;
    public ColumnType ColumnType { get; set; } = ColumnType.Data;
    public DataType DataType { get; set; } = DataType.String;
    public string? SourceColumn { get; set; }
    public string? Expression { get; set; }
    public string? FormatString { get; set; }
    public string? DisplayFolder { get; set; }
    public string? DataCategory { get; set; }
    public string? SortByColumn { get; set; }
    public SummarizeBy SummarizeBy { get; set; } = SummarizeBy.Default;
    public bool IsHidden { get; set; }
    public bool IsKey { get; set; }
    public bool IsNullable { get; set; } = true;
    public bool IsUnique { get; set; }
    public bool IsAvailableInMdx { get; set; } = true;
    public string? EncodingHint { get; set; }

    [JsonIgnore]
    public string DaxFullName => $"'{TableName}'[{Name}]";
}

public sealed class TabularMeasure : TabularObject
{
    public override TabularObjectType ObjectType => TabularObjectType.Measure;

    public string TableName { get; set; } = string.Empty;
    public string Expression { get; set; } = string.Empty;
    public string? FormatString { get; set; }
    public string? FormatStringExpression { get; set; }
    public string? DisplayFolder { get; set; }
    public string? DetailRowsExpression { get; set; }
    public DataType DataType { get; set; } = DataType.Unknown;
    public bool IsHidden { get; set; }
    public TabularKpi? Kpi { get; set; }

    [JsonIgnore]
    public string DaxFullName => $"[{Name}]";
}

public sealed class TabularKpi : TabularObject
{
    public override TabularObjectType ObjectType => TabularObjectType.KPI;

    public string? TargetExpression { get; set; }
    public string? TargetFormatString { get; set; }
    public string? StatusExpression { get; set; }
    public string? StatusGraphic { get; set; }
    public string? TrendExpression { get; set; }
    public string? TrendGraphic { get; set; }
}

public sealed class TabularHierarchy : TabularObject
{
    public override TabularObjectType ObjectType => TabularObjectType.Hierarchy;

    public string TableName { get; set; } = string.Empty;
    public string? DisplayFolder { get; set; }
    public bool IsHidden { get; set; }
    public List<TabularLevel> Levels { get; set; } = [];
}

public sealed class TabularLevel : TabularObject
{
    public override TabularObjectType ObjectType => TabularObjectType.Level;

    public string ColumnName { get; set; } = string.Empty;
    public int Ordinal { get; set; }
}

public sealed class TabularPartition : TabularObject
{
    public override TabularObjectType ObjectType => TabularObjectType.Partition;

    public string TableName { get; set; } = string.Empty;
    public ModeType Mode { get; set; } = ModeType.Import;
    public PartitionSourceType SourceType { get; set; } = PartitionSourceType.M;
    public string Expression { get; set; } = string.Empty;
    public string? DataSourceName { get; set; }
    public string? EntityName { get; set; }
    public string? SchemaName { get; set; }
}

public sealed class TabularCalculationGroup : TabularObject
{
    public override TabularObjectType ObjectType => TabularObjectType.CalculationGroup;

    public string TableName { get; set; } = string.Empty;
    public int Precedence { get; set; }
    public List<TabularCalculationItem> CalculationItems { get; set; } = [];

    public TabularCalculationItem AddItem(string name, string expression, int? ordinal = null, string? formatStringExpression = null)
    {
        var item = new TabularCalculationItem
        {
            Name = name,
            TableName = TableName,
            Expression = expression,
            Ordinal = ordinal ?? CalculationItems.Count,
            FormatStringExpression = formatStringExpression
        };
        CalculationItems.Add(item);
        return item;
    }
}

public sealed class TabularCalculationItem : TabularObject
{
    public override TabularObjectType ObjectType => TabularObjectType.CalculationItem;

    public string TableName { get; set; } = string.Empty;
    public string Expression { get; set; } = "SELECTEDMEASURE()";
    public int Ordinal { get; set; }
    public string? FormatStringExpression { get; set; }
}

public sealed class TabularRelationship : TabularObject
{
    public override TabularObjectType ObjectType => TabularObjectType.Relationship;

    public string FromTable { get; set; } = string.Empty;
    public string FromColumn { get; set; } = string.Empty;
    public string ToTable { get; set; } = string.Empty;
    public string ToColumn { get; set; } = string.Empty;
    public RelationshipCardinality FromCardinality { get; set; } = RelationshipCardinality.Many;
    public RelationshipCardinality ToCardinality { get; set; } = RelationshipCardinality.One;
    public CrossFilteringBehavior CrossFilteringBehavior { get; set; } = CrossFilteringBehavior.OneDirection;
    public SecurityFilteringBehavior SecurityFilteringBehavior { get; set; } = SecurityFilteringBehavior.OneDirection;
    public bool IsActive { get; set; } = true;
    public bool RelyOnReferentialIntegrity { get; set; }
}

public sealed class TabularDataSource : TabularObject
{
    public override TabularObjectType ObjectType => TabularObjectType.DataSource;

    public string Type { get; set; } = "structured";
    public string? Provider { get; set; }
    public string? ConnectionString { get; set; }
    public string? Protocol { get; set; }
    public Dictionary<string, string> Address { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public string? ImpersonationMode { get; set; }
}

public sealed class TabularNamedExpression : TabularObject
{
    public override TabularObjectType ObjectType => TabularObjectType.NamedExpression;

    public string Kind { get; set; } = "m";
    public string Expression { get; set; } = string.Empty;
    public string? QueryGroup { get; set; }
}

public sealed class TabularRole : TabularObject
{
    public override TabularObjectType ObjectType => TabularObjectType.Role;

    public ModelPermission ModelPermission { get; set; } = ModelPermission.Read;
    public List<TabularTablePermission> TablePermissions { get; set; } = [];
    public List<TabularRoleMember> Members { get; set; } = [];
}

public sealed class TabularTablePermission : TabularObject
{
    public override TabularObjectType ObjectType => TabularObjectType.TablePermission;

    public string TableName { get; set; } = string.Empty;
    public string? FilterExpression { get; set; }
    public MetadataPermission MetadataPermission { get; set; } = MetadataPermission.Default;
    public Dictionary<string, MetadataPermission> ColumnPermissions { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class TabularRoleMember
{
    public string MemberName { get; set; } = string.Empty;
    public string? MemberId { get; set; }
    public string IdentityProvider { get; set; } = "AzureAD";
    public string MemberType { get; set; } = "User";
}

public sealed class TabularPerspective : TabularObject
{
    public override TabularObjectType ObjectType => TabularObjectType.Perspective;

    public HashSet<string> IncludedTables { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> IncludedColumns { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> IncludedMeasures { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> IncludedHierarchies { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class TabularCulture : TabularObject
{
    public override TabularObjectType ObjectType => TabularObjectType.Culture;

    public Dictionary<string, TranslationEntry> Translations { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class TranslationEntry
{
    public string? TranslatedCaption { get; set; }
    public string? TranslatedDescription { get; set; }
    public string? TranslatedDisplayFolder { get; set; }
}

public sealed class TabularDaxFunction : TabularObject
{
    public override TabularObjectType ObjectType => TabularObjectType.Function;

    public string Expression { get; set; } = string.Empty;
    public string? PackageId { get; set; }
    public string? PackageVersion { get; set; }

    [JsonIgnore]
    public string Namespace => Name.Contains('.') ? Name[..Name.LastIndexOf('.')] : string.Empty;
}

public sealed class TabularCalendar : TabularObject
{
    public override TabularObjectType ObjectType => TabularObjectType.Calendar;

    public string TableName { get; set; } = string.Empty;
    public List<TabularCalendarMapping> Mappings { get; set; } = [];
}

public sealed class TabularCalendarMapping
{
    public string TimeUnit { get; set; } = "Date"; // Year, Quarter, Month, Week, Date, DayOfYear, etc.
    public string PrimaryColumn { get; set; } = string.Empty;
    public List<string> AssociatedColumns { get; set; } = [];
}

public sealed class TabularRefreshPolicy
{
    public string PolicyType { get; set; } = "basic";
    public string RollingWindowGranularity { get; set; } = "Year";
    public int RollingWindowPeriods { get; set; } = 3;
    public string IncrementalGranularity { get; set; } = "Month";
    public int IncrementalPeriods { get; set; } = 3;
    public string? PollingExpression { get; set; }
    public string? SourceExpression { get; set; }
    public ModeType Mode { get; set; } = ModeType.Import;
}
