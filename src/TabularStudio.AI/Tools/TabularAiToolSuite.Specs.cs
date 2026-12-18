using System.Text.Json.Nodes;
using TabularStudio.AI.Governance;

namespace TabularStudio.AI.Tools;

public sealed partial class TabularAiToolSuite
{
    public IReadOnlyList<AiToolSpec> GetToolSpecs() =>
    [
        // =========================================================================
        // 1. INSPECTION & DISCOVERY
        // =========================================================================
        new("workspace_info",
            "Get active semantic model workspace status: model/database name, compatibility level, source format/path, connected SSAS/Power BI server, workspace version, and Undo/Redo history status.",
            PermissionResource.ModelMetadata, PermissionAccess.Read, EmptySchema(),
            Category: "Inspection", Title: "Get Workspace Info", ReadOnlyHint: true),

        new("get_model_overview",
            "Get a complete high-level overview of the active semantic model: tables (counts of columns, measures, partitions, tableGroup, dataCategory), relationships, data sources, roles, perspectives, calculation groups, and DAX UDFs. Always call this first before editing a model.",
            PermissionResource.ModelMetadata, PermissionAccess.Read, EmptySchema(),
            Category: "Inspection", Title: "Get Model Overview", ReadOnlyHint: true),

        new("list_tables_and_columns",
            "List every table and its columns (with dataType, dataCategory, summarizeBy, sortByColumn, isHidden, isKey) plus measure names. Use this to verify exact table and column names before creating relationships or writing DAX measures.",
            PermissionResource.ModelMetadata, PermissionAccess.Read,
            Obj(Prop("tableName", "string", "Optional table name filter. Omit to list all tables.")),
            Category: "Inspection", Title: "List Tables & Columns", ReadOnlyHint: true),

        new("search_model",
            "Search tables, columns, measures, data sources, relationships, roles, and DAX UDFs by keyword (matches names, descriptions, and DAX expressions).",
            PermissionResource.ModelMetadata, PermissionAccess.Read,
            Obj(Prop("query", "string", "Case-insensitive search keyword.", required: true)),
            Category: "Inspection", Title: "Search Semantic Model", ReadOnlyHint: true),

        new("get_object_details",
            "Retrieve the full JSON definition of any object (Table, Measure, Column, Relationship, DataSource, Partition, Role, Perspective, Hierarchy, or UDF) by object name or ID.",
            PermissionResource.ModelMetadata, PermissionAccess.Read,
            Obj(
                Prop("name", "string", "Object name (table name, measure name, data source name, role name, etc.) or exact object ID.", required: true),
                Prop("tableName", "string", "Optional parent table name to disambiguate columns, partitions, hierarchies, or measures.")),
            Category: "Inspection", Title: "Get Object Details", ReadOnlyHint: true),

        new("get_model_messages",
            "Run full DAX syntax & semantic validation across all measures, calculated columns, calculation items, and RLS filters in the model.",
            PermissionResource.ModelMetadata, PermissionAccess.Read, EmptySchema(),
            Category: "Inspection", Title: "Validate Model DAX Messages", ReadOnlyHint: true),

        new("get_dependencies",
            "Get upstream and downstream DAX dependency graph for the whole model or a specific object (e.g. 'M:FactSales.Net Sales').",
            PermissionResource.ModelMetadata, PermissionAccess.Read,
            Obj(Prop("focusObject", "string", "Optional object key like 'M:Sales.Margin %' or measure name.")),
            Category: "Inspection", Title: "Get DAX Dependencies", ReadOnlyHint: true),

        new("get_vpax_stats",
            "Return VertiPaq Analyzer memory footprint and structural cardinality statistics for all tables and columns.",
            PermissionResource.ModelMetadata, PermissionAccess.Read, EmptySchema(),
            Category: "Inspection", Title: "Get VertiPaq Stats", ReadOnlyHint: true),

        new("run_dax_optimizer",
            "Analyze all DAX measures, calculation items, and RLS filters for Storage Engine / Formula Engine bottlenecks and return concrete rewrite suggestions with health score.",
            PermissionResource.ModelMetadata, PermissionAccess.Read, EmptySchema(),
            Category: "Inspection", Title: "Run DAX Performance Optimizer", ReadOnlyHint: true),

        new("search_knowledge_base",
            "Full-text search the built-in SQLite FTS5 semantic modeling knowledge base (DAX patterns, Time Intelligence, TMDL, VertiPaq, Direct Lake, RLS, C# scripting, MCP).",
            PermissionResource.ModelMetadata, PermissionAccess.Read,
            Obj(Prop("query", "string", "Search query keywords (e.g. 'DIVIDE BLANK', 'Time Intelligence', 'Direct Lake').", required: true)),
            Category: "Inspection", Title: "Search Modeling Knowledge Base", ReadOnlyHint: true),

        // =========================================================================
        // 2. MEASURES & TIME INTELLIGENCE
        // =========================================================================
        new("create_measure",
            "Create a new DAX measure on a table with optional formatString, displayFolder, description, dynamic format expression, and automatic DAX formatting + validation. Example: tableName='FactSales', name='Total Sales', expression='SUM(FactSales[Amount])', formatString='¥#,0.00', displayFolder='KPIs'.",
            PermissionResource.ModelMetadata, PermissionAccess.Write,
            Obj(
                Prop("tableName", "string", "Target table name (e.g. 'FactSales').", required: true),
                Prop("name", "string", "New measure name (must be unique across the model, e.g. 'Net Sales').", required: true),
                Prop("expression", "string", "DAX formula without leading '=' (e.g. 'SUM(FactSales[Amount])' or 'DIVIDE([Gross Profit], [Net Sales])').", required: true),
                Prop("formatString", "string", "Optional display format mask. Common presets: '#,0', '#,0.00', '¥#,0.00', '$#,0.00', '0.0%', '+0.0%;-0.0%;0.0%', 'yyyy-MM-dd'."),
                Prop("displayFolder", "string", "Optional folder path for organizing measures (e.g. 'Revenue' or 'Time Intelligence\\YTD')."),
                Prop("description", "string", "Optional business description of the measure."),
                Prop("isHidden", "boolean", "Whether to hide the measure from report builders. Default false."),
                Prop("formatStringExpression", "string", "Optional dynamic format string DAX expression (Compat 1600+)."),
                Prop("detailRowsExpression", "string", "Optional drill-through Detail Rows DAX table expression."),
                Prop("autoFormatDax", "boolean", "Automatically format DAX expression cleanly. Default true.")),
            Category: "Measures & Time Intelligence", Title: "Create DAX Measure"),

        new("update_measure",
            "Update an existing DAX measure's expression, name, formatString, displayFolder, description, visibility, dynamic format expression, or detailRowsExpression.",
            PermissionResource.ModelMetadata, PermissionAccess.Write,
            Obj(
                Prop("name", "string", "Existing measure name (or object ID).", required: true),
                Prop("tableName", "string", "Optional table name containing the measure."),
                Prop("newName", "string", "Optional new name to rename the measure."),
                Prop("expression", "string", "Updated DAX expression."),
                Prop("formatString", "string", "Updated format string (e.g. '¥#,0.00', '0.0%')."),
                Prop("displayFolder", "string", "Updated display folder."),
                Prop("description", "string", "Updated description."),
                Prop("isHidden", "boolean", "Show/hide measure."),
                Prop("formatStringExpression", "string", "Updated dynamic format string DAX expression."),
                Prop("detailRowsExpression", "string", "Updated Detail Rows DAX expression."),
                Prop("autoFormatDax", "boolean", "Auto-format DAX if expression is updated. Default false.")),
            Category: "Measures & Time Intelligence", Title: "Update DAX Measure", IdempotentHint: true),

        new("generate_time_intelligence",
            "Batch-generate standard Time Intelligence analytics (YTD, QTD, MTD, PY, YoY, YoY %, PM, MoM, MoM %) in one atomic Undo step — either as derived Measures for a base measure OR as a reusable Calculation Group table using SELECTEDMEASURE(). Automatically detects the Date table & DateTime column if omitted.",
            PermissionResource.ModelMetadata, PermissionAccess.Write,
            Obj(
                Prop("mode", "string", "'measures' creates derived measures for baseMeasureName; 'calcgroup' creates a reusable Calculation Group table.", required: true, enumVals: ["measures", "calcgroup"]),
                Prop("baseMeasureName", "string", "Required when mode='measures': existing base measure name (e.g. 'Net Sales')."),
                Prop("metrics", "array", "List of time intelligence metrics to generate. Defaults to all 9: ['YTD','QTD','MTD','PY','YoY','YoY %','PM','MoM','MoM %'].", itemType: "string"),
                Prop("dateTableName", "string", "Date table name (e.g. 'DimDate'). Auto-detected if omitted."),
                Prop("dateColumnName", "string", "DateTime column on the Date table (e.g. 'FullDate'). Auto-detected if omitted."),
                Prop("displayFolder", "string", "Display folder for generated measures (default 'Time Intelligence')."),
                Prop("calcGroupName", "string", "Calculation group table name when mode='calcgroup' (default 'Time Intelligence')."),
                Prop("language", "string", "Suffix naming style: 'en' (YTD, PY, YoY %) or 'zh' (年初至今, 去年同期, 同比增长率). Default 'en'.", enumVals: ["en", "zh"])),
            Category: "Measures & Time Intelligence", Title: "Generate Time Intelligence (YTD/YoY/MoM)"),

        // =========================================================================
        // 3. TABLES, COLUMNS, PARTITIONS, CALC GROUPS & HIERARCHIES
        // =========================================================================
        new("create_table",
            "Create a new table in the semantic model (either a data table with optional columns/partition, or a DAX calculated table when daxExpression is provided).",
            PermissionResource.ModelMetadata, PermissionAccess.Write,
            Obj(
                Prop("name", "string", "New table name (e.g. 'DimChannel' or 'DateTable').", required: true),
                Prop("description", "string", "Optional table description."),
                Prop("tableGroup", "string", "Logical table group.", enumVals: ["Facts", "Dimensions", "Bridge", "Parameters", "Imported", "Metrics", "Other"]),
                Prop("dataCategory", "string", "TOM DataCategory (set 'Time' for Date tables).", enumVals: ["", "Time", "Customer", "Geography", "Product", "Organization", "BillTo", "Regular"]),
                Prop("isHidden", "boolean", "Hide table from client tools. Default false."),
                Prop("daxExpression", "string", "Optional DAX table expression (e.g. 'CALENDARAUTO()') to create a Calculated Table."),
                Prop("mExpression", "string", "Optional Power Query M partition expression."),
                Prop("sqlQuery", "string", "Optional SQL query partition expression (use with dataSourceName)."),
                Prop("dataSourceName", "string", "Existing DataSource name when using sqlQuery."),
                Prop("columns", "array", "Optional initial columns: array of {name, dataType, sourceColumn?, formatString?, isHidden?}.", itemType: "object")),
            Category: "Tables & Structure", Title: "Create Table"),

        new("update_table",
            "Update table properties: rename, description, tableGroup, dataCategory, isHidden, isPrivate, or calculation group precedence.",
            PermissionResource.ModelMetadata, PermissionAccess.Write,
            Obj(
                Prop("tableName", "string", "Existing table name.", required: true),
                Prop("newName", "string", "Optional new table name."),
                Prop("description", "string", "Updated description."),
                Prop("tableGroup", "string", "Logical table group.", enumVals: ["Facts", "Dimensions", "Bridge", "Parameters", "Imported", "Metrics", "Other"]),
                Prop("dataCategory", "string", "TOM DataCategory.", enumVals: ["", "Time", "Customer", "Geography", "Product", "Organization", "BillTo", "Regular"]),
                Prop("isHidden", "boolean", "Hide/show table."),
                Prop("isPrivate", "boolean", "Mark table private."),
                Prop("storageMode", "string", "Set storage mode for all non-calculated partitions of the table ('Import' = in-memory cache, 'DirectQuery' = live SQL pass-through, 'Dual' = hybrid cache + DirectQuery, 'DirectLake').", enumVals: ["Import", "DirectQuery", "Dual", "DirectLake"]),
                Prop("precedence", "integer", "Calculation Group precedence (only for Calculation Group tables).")),
            Category: "Tables & Structure", Title: "Update Table Properties", IdempotentHint: true),

        new("mark_as_date_table",
            "Mark a table as the official Date Table (sets DataCategory='Time' and marks the specified DateTime column as IsKey=true).",
            PermissionResource.ModelMetadata, PermissionAccess.Write,
            Obj(
                Prop("tableName", "string", "Date table name (e.g. 'DimDate').", required: true),
                Prop("dateColumnName", "string", "DateTime key column name (e.g. 'FullDate'). Auto-detects first DateTime column if omitted.")),
            Category: "Tables & Structure", Title: "Mark Table as Date Table", IdempotentHint: true),

        new("create_column",
            "Add a new physical data column OR DAX calculated column to an existing table.",
            PermissionResource.ModelMetadata, PermissionAccess.Write,
            Obj(
                Prop("tableName", "string", "Target table name.", required: true),
                Prop("name", "string", "New column name.", required: true),
                Prop("dataType", "string", "Column data type.", required: true, enumVals: ["String", "Int64", "Decimal", "Double", "DateTime", "Boolean", "Binary"]),
                Prop("isCalculated", "boolean", "Set true for a DAX Calculated Column (requires expression). Default false."),
                Prop("expression", "string", "DAX expression when isCalculated=true (e.g. 'FactSales[Quantity] * FactSales[UnitPrice]')."),
                Prop("sourceColumn", "string", "Upstream SQL/source column name when isCalculated=false (defaults to name)."),
                Prop("formatString", "string", "Optional format string (e.g. 'yyyy-MM-dd', '#,0.00')."),
                Prop("dataCategory", "string", "Optional semantic data category.", enumVals: ["", "Uncategorized", "Address", "City", "Continent", "Country", "County", "Latitude", "Longitude", "Place", "PostalCode", "StateOrProvince", "WebUrl", "ImageUrl", "Barcode"]),
                Prop("summarizeBy", "string", "Default aggregation behavior (set 'None' on ID/Key/Year columns).", enumVals: ["Default", "None", "Sum", "Min", "Max", "Count", "Average", "DistinctCount"]),
                Prop("sortByColumn", "string", "Optional sibling column name in the same table to sort by (e.g. sort 'MonthName' by 'MonthNumber')."),
                Prop("displayFolder", "string", "Optional display folder."),
                Prop("description", "string", "Optional column description."),
                Prop("isHidden", "boolean", "Hide column (recommended for foreign keys). Default false.")),
            Category: "Tables & Structure", Title: "Create Column / Calculated Column"),

        new("update_column",
            "Update any property of an existing column: rename, dataType, DAX expression, formatString, dataCategory, summarizeBy, sortByColumn, encodingHint, isHidden, isKey, isNullable, isUnique.",
            PermissionResource.ModelMetadata, PermissionAccess.Write,
            Obj(
                Prop("tableName", "string", "Parent table name.", required: true),
                Prop("columnName", "string", "Existing column name.", required: true),
                Prop("newName", "string", "Optional new column name."),
                Prop("dataType", "string", "Column data type.", enumVals: ["String", "Int64", "Decimal", "Double", "DateTime", "Boolean", "Binary"]),
                Prop("expression", "string", "Updated DAX expression (for calculated columns)."),
                Prop("sourceColumn", "string", "Updated source column mapping."),
                Prop("formatString", "string", "Updated format string."),
                Prop("dataCategory", "string", "Semantic data category.", enumVals: ["", "Uncategorized", "Address", "City", "Continent", "Country", "County", "Latitude", "Longitude", "Place", "PostalCode", "StateOrProvince", "WebUrl", "ImageUrl", "Barcode"]),
                Prop("summarizeBy", "string", "Default summarization.", enumVals: ["Default", "None", "Sum", "Min", "Max", "Count", "Average", "DistinctCount"]),
                Prop("sortByColumn", "string", "Sibling column name in the same table to sort by (empty string to clear)."),
                Prop("encodingHint", "string", "VertiPaq encoding hint.", enumVals: ["Default", "Hash", "Value"]),
                Prop("displayFolder", "string", "Display folder."),
                Prop("description", "string", "Column description."),
                Prop("isHidden", "boolean", "Show/hide column."),
                Prop("isKey", "boolean", "Mark as table key column."),
                Prop("isNullable", "boolean", "Allow nulls."),
                Prop("isUnique", "boolean", "Mark values unique.")),
            Category: "Tables & Structure", Title: "Update Column Properties", IdempotentHint: true),

        new("create_partition",
            "Add a new partition (SQL Query, Power Query M, DAX Calculated, or Direct Lake Entity) to a table.",
            PermissionResource.ModelMetadata, PermissionAccess.Write,
            Obj(
                Prop("tableName", "string", "Target table name.", required: true),
                Prop("name", "string", "Partition name.", required: true),
                Prop("sourceType", "string", "Partition source type.", required: true, enumVals: ["Query", "M", "Calculated", "Entity"]),
                Prop("expression", "string", "SQL query, Power Query M script, or DAX expression.", required: true),
                Prop("mode", "string", "Storage mode. Default 'Import'.", enumVals: ["Import", "DirectQuery", "Dual", "DirectLake"]),
                Prop("dataSourceName", "string", "Bound DataSource name (required for SQL Query partitions)."),
                Prop("schemaName", "string", "Optional schema name (for Direct Lake Entity partitions)."),
                Prop("entityName", "string", "Optional entity/table name (for Direct Lake Entity partitions).")),
            Category: "Tables & Structure", Title: "Create Partition"),

        new("update_partition",
            "Update an existing table partition's query/M expression, storage mode, sourceType, or bound dataSourceName.",
            PermissionResource.ModelMetadata, PermissionAccess.Write,
            Obj(
                Prop("tableName", "string", "Parent table name.", required: true),
                Prop("partitionName", "string", "Existing partition name (omit to update first partition)."),
                Prop("expression", "string", "Updated SQL / M / DAX expression."),
                Prop("mode", "string", "Updated storage mode.", enumVals: ["Import", "DirectQuery", "Dual", "DirectLake"]),
                Prop("sourceType", "string", "Updated source type.", enumVals: ["Query", "M", "Calculated", "Entity"]),
                Prop("dataSourceName", "string", "Updated bound DataSource name."),
                Prop("description", "string", "Updated description.")),
            Category: "Tables & Structure", Title: "Update Partition", IdempotentHint: true),

        new("create_calculation_group",
            "Create a Calculation Group table (and enable DiscourageImplicitMeasures=true per TOM requirements) with optional initial Calculation Items.",
            PermissionResource.ModelMetadata, PermissionAccess.Write,
            Obj(
                Prop("name", "string", "Calculation group table name (e.g. 'Time Intelligence' or 'Currency Conversion').", required: true),
                Prop("attributeColumnName", "string", "Display column name (default 'Calculation Item')."),
                Prop("precedence", "integer", "Evaluation precedence (default 10)."),
                Prop("items", "array", "Optional list of calculation items: [{name, expression, formatStringExpression?, ordinal?}].", itemType: "object")),
            Category: "Tables & Structure", Title: "Create Calculation Group"),

        new("add_calculation_item",
            "Add or update a Calculation Item inside an existing Calculation Group table.",
            PermissionResource.ModelMetadata, PermissionAccess.Write,
            Obj(
                Prop("tableName", "string", "Calculation Group table name.", required: true),
                Prop("name", "string", "Calculation item name (e.g. 'YTD', 'YoY %').", required: true),
                Prop("expression", "string", "DAX expression using SELECTEDMEASURE().", required: true),
                Prop("formatStringExpression", "string", "Optional dynamic format string DAX expression (e.g. '\"+0.0%;-0.0%;0.0%\"')."),
                Prop("ordinal", "integer", "Sort order index (0, 1, 2...)."),
                Prop("description", "string", "Optional item description.")),
            Category: "Tables & Structure", Title: "Add / Update Calculation Item", IdempotentHint: true),

        new("create_hierarchy",
            "Create a multi-level drill-down Hierarchy on a table (e.g. Date: CalendarYear -> CalendarQuarter -> MonthName).",
            PermissionResource.ModelMetadata, PermissionAccess.Write,
            Obj(
                Prop("tableName", "string", "Target table name.", required: true),
                Prop("name", "string", "Hierarchy name (e.g. 'Calendar Hierarchy').", required: true),
                Prop("levelColumns", "array", "Ordered list of existing column names from top level to bottom level.", required: true, itemType: "string"),
                Prop("displayFolder", "string", "Optional display folder."),
                Prop("description", "string", "Optional description."),
                Prop("isHidden", "boolean", "Hide hierarchy. Default false.")),
            Category: "Tables & Structure", Title: "Create Hierarchy"),

        // =========================================================================
        // 4. RELATIONSHIPS
        // =========================================================================
        new("create_relationship",
            "Create a relationship between two table columns (typically Fact[ForeignKey] Many -> Dim[PrimaryKey] One). Validates that both tables and columns exist and prevents duplicates.",
            PermissionResource.ModelMetadata, PermissionAccess.Write,
            Obj(
                Prop("fromTable", "string", "Many-side / Fact table name (e.g. 'FactSales').", required: true),
                Prop("fromColumn", "string", "Foreign key column on fromTable (e.g. 'DateKey').", required: true),
                Prop("toTable", "string", "One-side / Dimension table name (e.g. 'DimDate').", required: true),
                Prop("toColumn", "string", "Primary key column on toTable (e.g. 'DateKey').", required: true),
                Prop("fromCardinality", "string", "Cardinality on fromTable side. Default 'Many'.", enumVals: ["Many", "One"]),
                Prop("toCardinality", "string", "Cardinality on toTable side. Default 'One'.", enumVals: ["One", "Many"]),
                Prop("crossFilteringBehavior", "string", "Filter direction. Prefer 'OneDirection' for star schemas. Default 'OneDirection'.", enumVals: ["OneDirection", "BothDirections"]),
                Prop("isActive", "boolean", "Whether relationship is active. Default true."),
                Prop("securityFilteringBehavior", "string", "RLS propagation direction. Default 'OneDirection'.", enumVals: ["OneDirection", "BothDirections"]),
                Prop("relyOnReferentialIntegrity", "boolean", "Use INNER JOIN optimization in DirectQuery. Default false.")),
            Category: "Relationships", Title: "Create Relationship"),

        new("update_relationship",
            "Update an existing relationship (locate by relationship id OR by fromTable + fromColumn + toTable + toColumn).",
            PermissionResource.ModelMetadata, PermissionAccess.Write,
            Obj(
                Prop("id", "string", "Relationship ID (optional if fromTable/fromColumn/toTable/toColumn are provided)."),
                Prop("fromTable", "string", "Source table name."),
                Prop("fromColumn", "string", "Source column name."),
                Prop("toTable", "string", "Target table name."),
                Prop("toColumn", "string", "Target column name."),
                Prop("fromCardinality", "string", "Updated fromCardinality.", enumVals: ["Many", "One"]),
                Prop("toCardinality", "string", "Updated toCardinality.", enumVals: ["One", "Many"]),
                Prop("crossFilteringBehavior", "string", "Updated filter direction.", enumVals: ["OneDirection", "BothDirections"]),
                Prop("securityFilteringBehavior", "string", "Updated RLS direction.", enumVals: ["OneDirection", "BothDirections"]),
                Prop("isActive", "boolean", "Activate or deactivate relationship."),
                Prop("relyOnReferentialIntegrity", "boolean", "Enable/disable referential integrity.")),
            Category: "Relationships", Title: "Update Relationship", IdempotentHint: true),

        // =========================================================================
        // 5. DATA SOURCES & IMPORT TABLES / VIEWS
        // =========================================================================
        new("list_data_connectors",
            "List all registered data source connector plugins (SQL Server, Fabric OneLake, Databricks, Snowflake, Oracle, ODBC) along with their exact required connection settings fields.",
            PermissionResource.ModelMetadata, PermissionAccess.Read, EmptySchema(),
            Category: "Data Sources & Import", Title: "List Data Connectors", ReadOnlyHint: true),

        new("create_datasource",
            "Create a new DataSource in the semantic model (e.g. SQL Server provider data source or structured Power Query data source).",
            PermissionResource.ModelMetadata, PermissionAccess.Write,
            Obj(
                Prop("name", "string", "Unique DataSource name (e.g. 'SqlServer_SalesDW').", required: true),
                Prop("type", "string", "DataSource type: 'provider' (on-prem SSAS SQL query partitions) or 'structured' (M / Power BI). Default 'provider'.", enumVals: ["provider", "structured"]),
                Prop("provider", "string", "Data provider (default 'System.Data.SqlClient')."),
                Prop("server", "string", "Optional server host (used to auto-build connectionString if connectionString is omitted, e.g. 'localhost')."),
                Prop("database", "string", "Optional database name (used with server to auto-build connectionString)."),
                Prop("username", "string", "Optional SQL username (blank = Windows Integrated Security)."),
                Prop("password", "string", "Optional SQL password."),
                Prop("connectionString", "string", "Explicit connection string (overrides server/database builder if provided)."),
                Prop("impersonationMode", "string", "SSAS credential impersonation mode. Default 'impersonateServiceAccount'.", enumVals: ["impersonateServiceAccount", "impersonateCurrentUser", "impersonateAccount", "default"]),
                Prop("protocol", "string", "Protocol for structured data sources (e.g. 'tds')."),
                Prop("description", "string", "Optional DataSource description.")),
            Category: "Data Sources & Import", Title: "Create Data Source"),

        new("update_datasource",
            "Update an existing DataSource's connection string, provider, type, impersonationMode, server/database address, or description.",
            PermissionResource.ModelMetadata, PermissionAccess.Write,
            Obj(
                Prop("name", "string", "Existing DataSource name (or ID).", required: true),
                Prop("newName", "string", "Optional new DataSource name."),
                Prop("type", "string", "DataSource type.", enumVals: ["provider", "structured"]),
                Prop("provider", "string", "Data provider name."),
                Prop("connectionString", "string", "Updated connection string."),
                Prop("impersonationMode", "string", "Updated impersonation mode.", enumVals: ["impersonateServiceAccount", "impersonateCurrentUser", "impersonateAccount", "default"]),
                Prop("protocol", "string", "Updated protocol."),
                Prop("server", "string", "Updated structured Address.server."),
                Prop("database", "string", "Updated structured Address.database."),
                Prop("description", "string", "Updated description.")),
            Category: "Data Sources & Import", Title: "Update Data Source", IdempotentHint: true),

        new("test_datasource_connection",
            "Test live connectivity for either an existing model DataSource (by dataSourceName) OR an ad-hoc connector (providerId + settings).",
            PermissionResource.ModelMetadata, PermissionAccess.Read,
            Obj(
                Prop("dataSourceName", "string", "Existing model DataSource name (automatically parses server/database from its connection string)."),
                Prop("providerId", "string", "Connector provider ID when testing ad-hoc (e.g. 'sqlserver')."),
                Prop("settings", "object", "Connection settings map for ad-hoc test (e.g. {\"server\":\"localhost\",\"database\":\"TabularStudio_E2E_Demo\"}).")),
            Category: "Data Sources & Import", Title: "Test Data Source Connection", ReadOnlyHint: true, OpenWorldHint: true),

        new("browse_source_schema",
            "Browse all available Tables and Views (with columns, SQL types, suggested Tabular types, and whether already in the model) from an existing DataSource OR ad-hoc connector.",
            PermissionResource.ModelMetadata, PermissionAccess.Read,
            Obj(
                Prop("dataSourceName", "string", "Existing model DataSource name to browse (recommended when model already has a DataSource)."),
                Prop("providerId", "string", "Connector provider ID for ad-hoc browse (default 'sqlserver')."),
                Prop("settings", "object", "Connection settings map for ad-hoc browse (e.g. {\"server\":\"localhost\",\"database\":\"MyDB\"})."),
                Prop("filter", "string", "Optional substring filter on schema/table/view name.")),
            Category: "Data Sources & Import", Title: "Browse Source Tables & Views", ReadOnlyHint: true, OpenWorldHint: true),

        new("import_tables_from_source",
            "Import one or more Tables or Views from a live SQL Server / data warehouse into the semantic model — automatically creating table schema, typed columns, partitions bound to the DataSource, SummarizeBy=None on Key/Id columns, and DataCategory='Time' on Date tables!",
            PermissionResource.ModelMetadata, PermissionAccess.Write,
            Obj(
                Prop("tables", "array", "List of table/view names to import (e.g. ['dbo.FactSales', 'dbo.vw_SalesByCategory'] or ['FactSales']). Omit to import all non-existing objects.", itemType: "string"),
                Prop("dataSourceName", "string", "Existing model DataSource name to import from and bind partitions to (easiest!)."),
                Prop("providerId", "string", "Connector provider ID when importing without an existing DataSource (default 'sqlserver')."),
                Prop("settings", "object", "Connection settings map when importing without an existing DataSource (e.g. {\"server\":\"localhost\",\"database\":\"MyDB\"})."),
                Prop("storageMode", "string", "Storage mode for imported table partitions: 'Import' (in-memory cache, default), 'DirectQuery' (live SQL), or 'Dual'.", enumVals: ["Import", "DirectQuery", "Dual", "DirectLake"]),
                Prop("useMPartition", "boolean", "Use Power Query M partitions instead of SQL provider Query partitions. Default false (recommended for on-prem SSAS).")),
            Category: "Data Sources & Import", Title: "Import Tables or Views from Data Source", OpenWorldHint: true),

        // =========================================================================
        // 6. SECURITY (RLS), PERSPECTIVES, UDFS, DELETE & UNDO/REDO
        // =========================================================================
        new("create_role",
            "Create a security Role with model permission and optional Row-Level Security (RLS) DAX table filters.",
            PermissionResource.ModelMetadata, PermissionAccess.Write,
            Obj(
                Prop("name", "string", "Role name (e.g. 'Regional Managers').", required: true),
                Prop("modelPermission", "string", "Role permission level. Default 'Read'.", enumVals: ["Read", "ReadRefresh", "Administrator", "None"]),
                Prop("description", "string", "Optional role description."),
                Prop("tableFilters", "array", "Optional RLS filters: [{tableName, filterExpression}].", itemType: "object")),
            Category: "Security & Governance", Title: "Create Security Role"),

        new("set_rls_filter",
            "Set or clear a Row-Level Security (RLS) DAX filter expression for a Role on a specific Table.",
            PermissionResource.ModelMetadata, PermissionAccess.Write,
            Obj(
                Prop("roleName", "string", "Existing Role name.", required: true),
                Prop("tableName", "string", "Target table name.", required: true),
                Prop("filterExpression", "string", "DAX boolean filter expression (e.g. 'DimCustomer[Region] = \"East\"'). Pass empty string to remove filter.", required: true)),
            Category: "Security & Governance", Title: "Set RLS Table Filter", IdempotentHint: true),

        new("create_perspective",
            "Create a Perspective and optionally include specific tables, measures, or columns.",
            PermissionResource.ModelMetadata, PermissionAccess.Write,
            Obj(
                Prop("name", "string", "Perspective name (e.g. 'Executive Summary').", required: true),
                Prop("tables", "array", "Optional table names to include.", itemType: "string"),
                Prop("measures", "array", "Optional measure keys ('Table.Measure' or measure name) to include.", itemType: "string"),
                Prop("columns", "array", "Optional column keys ('Table.Column') to include.", itemType: "string")),
            Category: "Security & Governance", Title: "Create Perspective"),

        new("create_udf",
            "Create a reusable DAX User-Defined Function (UDF, Compat 1702+).",
            PermissionResource.ModelMetadata, PermissionAccess.Write,
            Obj(
                Prop("name", "string", "Namespaced function name (e.g. 'Finance.SafeDivide').", required: true),
                Prop("expression", "string", "DAX UDF body (e.g. '(numerator : DOUBLE, denominator : DOUBLE) => DIVIDE(numerator, denominator, 0)').", required: true),
                Prop("description", "string", "Optional function description.")),
            Category: "Security & Governance", Title: "Create DAX User-Defined Function"),

        new("delete_object",
            "Delete any object from the semantic model as a single Undo-safe operation. Identify either by exact object 'id' OR by 'objectType' + 'name' (+ 'tableName' for columns/measures/partitions/hierarchies/calc items).",
            PermissionResource.ModelMetadata, PermissionAccess.Write,
            Obj(
                Prop("id", "string", "Exact object ID (if known)."),
                Prop("objectType", "string", "Object type when deleting by name.", enumVals: ["Table", "Measure", "Column", "Partition", "Hierarchy", "CalculationItem", "Relationship", "DataSource", "Role", "Perspective", "Function", "NamedExpression"]),
                Prop("name", "string", "Object name to delete."),
                Prop("tableName", "string", "Parent table name (required for Measure, Column, Partition, Hierarchy, CalculationItem).")),
            Category: "Security & Governance", Title: "Delete Model Object", DestructiveHint: true),

        new("undo_last_change",
            "Undo the most recent semantic model edit using TabularStudio's atomic Undo stack.",
            PermissionResource.ModelMetadata, PermissionAccess.Write, EmptySchema(),
            Category: "Security & Governance", Title: "Undo Last Model Change"),

        new("redo_last_change",
            "Redo the most recently undone semantic model edit.",
            PermissionResource.ModelMetadata, PermissionAccess.Write, EmptySchema(),
            Category: "Security & Governance", Title: "Redo Model Change"),

        // =========================================================================
        // 7. DAX, BPA & C# AUTOMATION
        // =========================================================================
        new("analyze_and_format_dax",
            "Format a DAX expression offline, run semantic validation against the open model, and return available refactoring code actions.",
            PermissionResource.ModelMetadata, PermissionAccess.Read,
            Obj(Prop("expression", "string", "DAX expression to analyze and format.", required: true)),
            Category: "DAX, BPA & Automation", Title: "Analyze & Format DAX", ReadOnlyHint: true),

        new("get_bpa_rules",
            "List all configured Best Practice Analyzer (BPA) rules.",
            PermissionResource.Bpa, PermissionAccess.Read, EmptySchema(),
            Category: "DAX, BPA & Automation", Title: "List BPA Rules", ReadOnlyHint: true),

        new("get_bpa_rule_results",
            "Run Best Practice Analyzer across the semantic model and return violations grouped by severity, category, and auto-fixability.",
            PermissionResource.Bpa, PermissionAccess.Read, EmptySchema(),
            Category: "DAX, BPA & Automation", Title: "Run Best Practice Analyzer", ReadOnlyHint: true),

        new("add_bpa_rule",
            "Add or update a custom Dynamic LINQ Best Practice Analyzer rule.",
            PermissionResource.Bpa, PermissionAccess.Write,
            Obj(
                Prop("id", "string", "Unique rule ID (e.g. 'CUSTOM_MEASURE_DESC').", required: true),
                Prop("name", "string", "Rule display name.", required: true),
                Prop("category", "string", "Rule category (Performance, DAX Expressions, Formatting, Maintenance, Naming).", required: true),
                Prop("scope", "string", "Comma-separated scopes: Measure, Column, Table, Relationship, Model.", required: true),
                Prop("expression", "string", "Dynamic LINQ predicate defining a violation.", required: true),
                Prop("severity", "integer", "1=Info, 2=Warning, 3=Error. Default 2.")),
            Category: "DAX, BPA & Automation", Title: "Add Custom BPA Rule", IdempotentHint: true),

        new("apply_bpa_autofix",
            "Automatically run BPA fix scripts for a specific ruleId (and optional objectId) or across all auto-fixable BPA violations.",
            PermissionResource.Bpa, PermissionAccess.Write,
            Obj(
                Prop("ruleId", "string", "Optional specific BPA rule ID to fix. Omit to fix all auto-fixable violations."),
                Prop("objectId", "string", "Optional specific object ID to fix.")),
            Category: "DAX, BPA & Automation", Title: "Auto-Fix BPA Violations"),

        new("get_macros",
            "List all built-in and user-saved C# modeling macros in TabularStudio.",
            PermissionResource.Macros, PermissionAccess.Read, EmptySchema(),
            Category: "DAX, BPA & Automation", Title: "List C# Macros", ReadOnlyHint: true),

        new("run_macro",
            "Execute a saved C# macro by macroId (with optional targetObjectIds) as an atomic Undo step and return the model diff.",
            PermissionResource.Macros, PermissionAccess.Write,
            Obj(
                Prop("macroId", "string", "Macro ID from get_macros (e.g. 'macro-time-intelligence-calcgroup').", required: true),
                Prop("targetObjectIds", "array", "Optional object IDs to populate Selected.Measures / Selected.Tables / Selected.Columns.", itemType: "string")),
            Category: "DAX, BPA & Automation", Title: "Run Saved C# Macro"),

        new("execute_csharp_script",
            "Compile and execute a Roslyn C# script against the live semantic model (globals: Model, Selected, Info, Warning, Error, Output, FormatDax, AnalyzeBpa) as a single atomic Undo step and return the full model diff. Ideal for complex bulk batch operations.",
            PermissionResource.ModelMetadata, PermissionAccess.Write,
            Obj(
                Prop("code", "string", "C# script body operating on Model.", required: true),
                Prop("description", "string", "Short description for the Undo history entry."),
                Prop("selectedObjectIds", "array", "Optional object IDs to populate Selected context.", itemType: "string")),
            Category: "DAX, BPA & Automation", Title: "Execute C# Modeling Script"),

        // =========================================================================
        // 8. LIFECYCLE, SSAS/POWER BI DEPLOYMENT, REFRESH & LIVE DAX QUERY
        // =========================================================================
        new("create_new_model",
            "Create a brand-new empty semantic model in the active workspace.",
            PermissionResource.Documents, PermissionAccess.Write,
            Obj(
                Prop("name", "string", "Model & database name (e.g. 'RetailAnalytics').", required: true),
                Prop("compatibilityLevel", "integer", "TOM compatibility level (1500, 1600, 1702). Default 1600 for on-prem SSAS or 1702 for Fabric/PBI."),
                Prop("culture", "string", "Default culture (e.g. 'zh-CN', 'en-US'). Default 'en-US'."),
                Prop("defaultMode", "string", "Default storage mode. Default 'Import'.", enumVals: ["Import", "DirectQuery", "DirectLake"])),
            Category: "Lifecycle & Server", Title: "Create New Empty Model"),

        new("open_model_file",
            "Open an existing semantic model from disk (.bim, model.bim, .pbip, or TMDL folder).",
            PermissionResource.Documents, PermissionAccess.Read,
            Obj(Prop("path", "string", "Absolute path to .bim file, .pbip file, or TMDL folder.", required: true)),
            Category: "Lifecycle & Server", Title: "Open Model File (.bim / TMDL / PBIP)"),

        new("save_model_file",
            "Save/export the active semantic model to disk in TMDL folder format or single-file .bim JSON format.",
            PermissionResource.Documents, PermissionAccess.Write,
            Obj(
                Prop("path", "string", "Absolute destination file path (.bim) or folder path (TMDL).", required: true),
                Prop("format", "string", "Output format: 'Tmdl' or 'Bim'. Default 'Tmdl'.", enumVals: ["Tmdl", "Bim"])),
            Category: "Lifecycle & Server", Title: "Save Model File (.bim / TMDL)", IdempotentHint: true),

        new("list_server_databases",
            "List all Tabular databases hosted on a local/remote SSAS, Power BI Desktop, or XMLA endpoint. Supports Windows integrated auth, explicit Windows domain\\user + password (cross-machine NetOnly impersonation for remote TCP 2383 SSAS), or HTTP/cloud username + password.",
            PermissionResource.ModelData, PermissionAccess.Read,
            Obj(
                Prop("connectionString", "string", "Server address or connection string (e.g. 'localhost', '192.168.1.100', 'localhost:54321', or 'powerbi://...').", required: true),
                Prop("authMode", "string", "Optional authentication mode: 'WindowsIntegrated' (default), 'WindowsCredentials' (remote SSAS TCP 2383), 'UsernamePassword' (HTTP/Power BI/AAS), or 'ConnectionString'.", enumVals: ["WindowsIntegrated", "WindowsCredentials", "UsernamePassword", "ConnectionString"]),
                Prop("username", "string", "Optional Windows account (e.g. 'DOMAIN\\User' or 'ServerName\\Administrator') or cloud UPN."),
                Prop("password", "string", "Optional password paired with username (held in memory only, never logged).")),
            Category: "Lifecycle & Server", Title: "List Server Databases", ReadOnlyHint: true, OpenWorldHint: true),

        new("connect_to_server",
            "Connect to a live SSAS / Power BI Desktop / Fabric XMLA database and load its semantic model into the workspace. Supports Windows username & password for remote SSAS servers.",
            PermissionResource.ModelData, PermissionAccess.Read,
            Obj(
                Prop("connectionString", "string", "Server address (e.g. 'localhost' or '192.168.1.100').", required: true),
                Prop("databaseName", "string", "Database name to open (optional if server hosts only one DB)."),
                Prop("authMode", "string", "Optional authentication mode: 'WindowsIntegrated', 'WindowsCredentials', 'UsernamePassword', or 'ConnectionString'.", enumVals: ["WindowsIntegrated", "WindowsCredentials", "UsernamePassword", "ConnectionString"]),
                Prop("username", "string", "Optional Windows account (DOMAIN\\User) or HTTP/cloud username."),
                Prop("password", "string", "Optional password (held in memory only).")),
            Category: "Lifecycle & Server", Title: "Connect & Open Live Server Database", OpenWorldHint: true),

        new("deploy_model",
            "Deploy the active semantic model to a target SSAS / Power BI / Fabric server (or preview the generated TMSL script when execute=false). Optionally trigger a Full data refresh immediately after deployment.",
            PermissionResource.Documents, PermissionAccess.Write,
            Obj(
                Prop("connectionString", "string", "Target SSAS / XMLA server (defaults to currently connected server, e.g. 'localhost')."),
                Prop("databaseName", "string", "Target database name (defaults to current model.DatabaseName)."),
                Prop("execute", "boolean", "Set true to actually deploy to server; false returns TMSL dry-run preview. Default true."),
                Prop("deployDataSources", "boolean", "Include DataSources in deployment. Default true."),
                Prop("deployPartitions", "boolean", "Include Partitions in deployment. Default true."),
                Prop("deployRoles", "boolean", "Include Roles & RLS in deployment. Default true."),
                Prop("autoRefresh", "boolean", "Trigger RefreshType.Full automatically after successful deployment so data is immediately queryable. Default false."),
                Prop("force", "boolean", "Override server schema conflict / CompatibilityLevel mismatch warnings. Default false."),
                Prop("authMode", "string", "Optional authentication mode: 'WindowsIntegrated', 'WindowsCredentials', 'UsernamePassword', or 'ConnectionString'.", enumVals: ["WindowsIntegrated", "WindowsCredentials", "UsernamePassword", "ConnectionString"]),
                Prop("username", "string", "Optional Windows account (DOMAIN\\User) or HTTP/cloud username."),
                Prop("password", "string", "Optional password (held in memory only).")),
            Category: "Lifecycle & Server", Title: "Deploy Model to SSAS / Power BI", OpenWorldHint: true),

        new("save_metadata_to_server",
            "Incrementally save metadata edits (new/updated measures, relationships, folders, formats, roles) directly to the connected SSAS / Power BI database via TOM SaveChanges(), preserving already-loaded VertiPaq table data in memory without needing a full refresh! Automatically checks for concurrent server modifications and CompatibilityLevel mismatches unless force=true.",
            PermissionResource.Documents, PermissionAccess.Write,
            Obj(
                Prop("connectionString", "string", "Optional SSAS / XMLA server (defaults to currently connected server)."),
                Prop("databaseName", "string", "Optional target database name (defaults to active model.DatabaseName)."),
                Prop("force", "boolean", "Override server version conflict warning if server was modified concurrently or CompatibilityLevel differs. Default false.")),
            Category: "Lifecycle & Server", Title: "Save Metadata Incrementally to Live Server", IdempotentHint: true, OpenWorldHint: true),

        new("refresh_model",
            "Trigger a live data refresh on the connected SSAS / Power BI database (entire model or a single table).",
            PermissionResource.ModelData, PermissionAccess.Read,
            Obj(
                Prop("tableName", "string", "Optional table name to refresh. Omit to refresh entire model."),
                Prop("refreshType", "string", "Refresh mode. Default 'Full'.", enumVals: ["Full", "DataOnly", "Calculate", "Automatic", "ClearValues"])),
            Category: "Lifecycle & Server", Title: "Refresh Live Model / Table", OpenWorldHint: true),

        new("execute_dax_query",
            "Execute a live EVALUATE DAX query against the currently connected SSAS / Power BI server and return result columns and rows.",
            PermissionResource.ModelData, PermissionAccess.Read,
            Obj(
                Prop("query", "string", "DAX query starting with EVALUATE (or DEFINE ... EVALUATE ...).", required: true),
                Prop("maxRows", "integer", "Max rows to return (default 500).")),
            Category: "Lifecycle & Server", Title: "Execute Live DAX Query", ReadOnlyHint: true, OpenWorldHint: true)
    ];

    // =========================================================================
    // JSON Schema Builder Helpers
    // =========================================================================
    private sealed record SchemaProp(
        string Name,
        string Type,
        string Description,
        bool Required = false,
        string[]? EnumValues = null,
        string? ItemType = null);

    private static SchemaProp Prop(
        string name,
        string type,
        string description,
        bool required = false,
        string[]? enumVals = null,
        string? itemType = null) =>
        new(name, type, description, required, enumVals, itemType);

    private static JsonObject EmptySchema() => new()
    {
        ["type"] = "object",
        ["properties"] = new JsonObject()
    };

    private static JsonObject Obj(params SchemaProp[] props)
    {
        var pObj = new JsonObject();
        var req = new JsonArray();
        foreach (var p in props)
        {
            var def = new JsonObject
            {
                ["type"] = p.Type,
                ["description"] = p.Description
            };
            if (p.EnumValues is { Length: > 0 })
            {
                var enumArr = new JsonArray();
                foreach (var v in p.EnumValues) enumArr.Add(v);
                def["enum"] = enumArr;
            }
            if (p.Type == "array")
            {
                def["items"] = new JsonObject { ["type"] = p.ItemType ?? "string" };
            }
            pObj[p.Name] = def;
            if (p.Required) req.Add(p.Name);
        }

        var root = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = pObj
        };
        if (req.Count > 0) root["required"] = req;
        return root;
    }
}
