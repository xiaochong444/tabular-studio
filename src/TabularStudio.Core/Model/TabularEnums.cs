namespace TabularStudio.Core.Model;

public enum TabularObjectType
{
    Model,
    DataSource,
    Table,
    Column,
    Measure,
    Hierarchy,
    Level,
    Partition,
    Relationship,
    CalculationGroup,
    CalculationItem,
    Role,
    TablePermission,
    Perspective,
    Culture,
    NamedExpression,
    Function,
    Calendar,
    KPI
}

public enum DataType
{
    Unknown,
    String,
    Int64,
    Double,
    DateTime,
    Decimal,
    Boolean,
    Binary,
    Variant
}

public enum ColumnType
{
    Data,
    Calculated,
    RowNumber,
    CalculatedTableColumn
}

public enum ModeType
{
    Import,
    DirectQuery,
    Dual,
    DirectLake,
    Push,
    Default
}

public enum PartitionSourceType
{
    M,
    Query,
    Calculated,
    Entity,
    PolicyRange
}

public enum RelationshipCardinality
{
    One,
    Many
}

public enum CrossFilteringBehavior
{
    OneDirection,
    BothDirections,
    Automatic
}

public enum SecurityFilteringBehavior
{
    OneDirection,
    BothDirections,
    None
}

public enum RefreshType
{
    Full,
    Automatic,
    DataOnly,
    Calculate,
    ClearValues,
    Defragment
}

public enum ModelPermission
{
    None,
    Read,
    ReadRefresh,
    Refresh,
    Administrator
}

public enum MetadataPermission
{
    Default,
    None,
    Read
}

public enum SummarizeBy
{
    Default,
    None,
    Sum,
    Min,
    Max,
    Count,
    Average,
    DistinctCount
}

public enum DirectLakeBehavior
{
    Automatic,
    DirectLakeOnly,
    DirectQueryOnly
}

public enum SaveFormat
{
    Bim,
    Tmdl,
    Folder,
    Pbip,
    Pbit
}

public enum ModelSourceType
{
    InMemory,
    BimFile,
    TmdlFolder,
    Folder,
    Pbip,
    Pbit,
    Database
}
