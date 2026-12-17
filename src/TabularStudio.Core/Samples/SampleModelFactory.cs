using TabularStudio.Core.Model;

namespace TabularStudio.Core.Samples;

/// <summary>
/// Builds a realistic Contoso Retail Analytics semantic model complete with Star Schema,
/// Calculation Group, Multi-Calendar metadata, RLS, Perspectives, Translations, DAX UDFs,
/// and intentional BPA/DAX refactoring opportunities so users can test every IDE feature immediately.
/// </summary>
public static class SampleModelFactory
{
    public static TabularModel CreateContosoRetailModel()
    {
        var model = new TabularModel
        {
            DatabaseName = "ContosoRetailAnalytics",
            Name = "Contoso Retail Analytics",
            CompatibilityLevel = 1702,
            Culture = "en-US",
            DefaultMode = ModeType.Import,
            DiscourageImplicitMeasures = true,
            Description = "Enterprise star-schema retail analytics semantic model with Time Intelligence Calculation Group, RLS, and DAX UDFs."
        };

        model.DataSources.Add(new TabularDataSource
        {
            Name = "SqlServer ContosoDW",
            Type = "structured",
            Protocol = "tds",
            Address = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["server"] = "localhost",
                ["database"] = "ContosoRetailDW"
            }
        });

        model.Expressions.Add(new TabularNamedExpression
        {
            Name = "SqlServerName",
            Kind = "m",
            Expression = "\"localhost\" meta [IsParameterQuery=true, Type=\"Text\", IsParameterQueryRequired=true]",
            QueryGroup = "Parameters",
            Description = "Target SQL Server hostname for ContosoDW."
        });

        model.Expressions.Add(new TabularNamedExpression
        {
            Name = "RangeStart",
            Kind = "m",
            Expression = "#datetime(2023, 1, 1, 0, 0, 0) meta [IsParameterQuery=true, Type=\"DateTime\", IsParameterQueryRequired=true]",
            QueryGroup = "Parameters"
        });

        model.Expressions.Add(new TabularNamedExpression
        {
            Name = "RangeEnd",
            Kind = "m",
            Expression = "#datetime(2027, 1, 1, 0, 0, 0) meta [IsParameterQuery=true, Type=\"DateTime\", IsParameterQueryRequired=true]",
            QueryGroup = "Parameters"
        });

        // 1. Fact Sales
        var sales = model.AddTable("Sales", "Core retail order line transactions.", "Facts");
        sales.AddColumn("OrderNumber", DataType.String, "OrderNumber");
        sales.AddColumn("OrderDateKey", DataType.DateTime, "OrderDate", isHidden: true, formatString: "yyyy-MM-dd");
        sales.AddColumn("ProductKey", DataType.Int64, "ProductKey", isHidden: true);
        sales.AddColumn("CustomerKey", DataType.Int64, "CustomerKey", isHidden: true);
        sales.AddColumn("StoreKey", DataType.Int64, "StoreKey", isHidden: true);
        sales.AddColumn("Quantity", DataType.Int64, "Quantity", formatString: "#,0").SummarizeBy = SummarizeBy.None;
        sales.AddColumn("UnitPrice", DataType.Decimal, "UnitPrice", formatString: "$#,0.00").SummarizeBy = SummarizeBy.None;
        sales.AddColumn("UnitCost", DataType.Decimal, "UnitCost", formatString: "$#,0.00").SummarizeBy = SummarizeBy.None;
        // Intentional BPA demo: floating point price or unhidden FK? Let's add one unformatted numeric column & calculated column
        sales.AddCalculatedColumn("LineAmount", "Sales[Quantity] * Sales[UnitPrice]", DataType.Decimal, "$#,0.00");

        sales.AddPartition("Sales-2025", PartitionSourceType.M,
            "let\n    Source = Sql.Database(SqlServerName, \"ContosoRetailDW\"),\n    dbo_FactSales = Source{[Schema=\"dbo\",Item=\"FactSales\"]}[Data]\nin\n    dbo_FactSales",
            ModeType.Import);
        sales.RefreshPolicy = new TabularRefreshPolicy
        {
            RollingWindowGranularity = "Year",
            RollingWindowPeriods = 3,
            IncrementalGranularity = "Month",
            IncrementalPeriods = 2,
            Mode = ModeType.Import
        };

        sales.AddMeasure("Sales Amount", "SUMX(\n    Sales,\n    Sales[Quantity] * Sales[UnitPrice]\n)", "Revenue", "$#,0.00", "Total gross sales revenue.");
        sales.AddMeasure("Total Cost", "SUMX(\n    Sales,\n    Sales[Quantity] * Sales[UnitCost]\n)", "Cost", "$#,0.00", "Total cost of goods sold.");
        sales.AddMeasure("Gross Margin", "[Sales Amount] - [Total Cost]", "Profitability", "$#,0.00", "Sales Amount minus Total Cost.");
        // Intentional refactorable DAX (DivisionToDivide / IF + ISBLANK -> COALESCE) for Code Actions & BPA demo!
        sales.AddMeasure("Margin %", "IF(\n    ISBLANK([Sales Amount]),\n    0,\n    [Gross Margin] / [Sales Amount]\n)", "Profitability", "0.0%", "Gross margin percentage.");
        sales.AddMeasure("Orders Count", "DISTINCTCOUNT(Sales[OrderNumber])", "Volume", "#,0", "Distinct number of retail orders.");
        sales.AddMeasure("Avg Order Value", "DIVIDE([Sales Amount], [Orders Count])", "Revenue", "$#,0.00", "Average revenue per order.");
        sales.AddMeasure("Sales YTD", "CALCULATE(\n    [Sales Amount],\n    DATESYTD('Date'[Date])\n)", "Time Intelligence", "$#,0.00", "Year-to-date cumulative sales.");
        sales.AddMeasure("Sales PY", "CALCULATE(\n    [Sales Amount],\n    SAMEPERIODLASTYEAR('Date'[Date])\n)", "Time Intelligence", "$#,0.00", "Prior year sales for YoY comparisons.");
        sales.AddMeasure("YoY Growth %", "VAR CurrentSales = [Sales Amount]\nVAR PriorSales = [Sales PY]\nVAR UnusedDebugVar = 42\nRETURN\n    DIVIDE(CurrentSales - PriorSales, PriorSales)", "Time Intelligence", "+0.0%;-0.0%;0.0%", "Year-over-year sales growth rate.");

        var salesKpi = sales.AddMeasure("Revenue vs Target", "[Sales Amount]", "KPIs", "$#,0.00", "Primary executive revenue KPI.");
        salesKpi.Kpi = new TabularKpi
        {
            TargetExpression = "[Sales PY] * 1.15",
            TargetFormatString = "$#,0.00",
            StatusExpression = "IF([Sales Amount] >= [Sales PY] * 1.15, 1, IF([Sales Amount] >= [Sales PY], 0, -1))",
            StatusGraphic = "Traffic Light - Single"
        };

        // 2. Dim Date + Calendar Metadata
        var date = model.AddTable("Date", "Standard Gregorian & Fiscal calendar dimension.", "Dimensions");
        date.DataCategory = "Time";
        var dateCol = date.AddColumn("Date", DataType.DateTime, "Date", formatString: "yyyy-MM-dd");
        dateCol.IsKey = true;
        date.AddColumn("Year", DataType.Int64, "CalendarYear", formatString: "0").SummarizeBy = SummarizeBy.None;
        date.AddColumn("Quarter", DataType.String, "CalendarQuarter");
        date.AddColumn("MonthNumber", DataType.Int64, "MonthOfYear", isHidden: true).SummarizeBy = SummarizeBy.None;
        var monthCol = date.AddColumn("Month", DataType.String, "MonthName");
        monthCol.SortByColumn = "MonthNumber";
        date.AddColumn("FiscalYear", DataType.String, "FiscalYear");
        date.AddHierarchy("Calendar", "Year", "Quarter", "Month", "Date");
        date.Calendars.Add(new TabularCalendar
        {
            Name = "Gregorian Calendar",
            TableName = "Date",
            Mappings =
            [
                new TabularCalendarMapping { TimeUnit = "Year", PrimaryColumn = "Year" },
                new TabularCalendarMapping { TimeUnit = "Quarter", PrimaryColumn = "Quarter" },
                new TabularCalendarMapping { TimeUnit = "Month", PrimaryColumn = "Month", AssociatedColumns = ["MonthNumber"] },
                new TabularCalendarMapping { TimeUnit = "Date", PrimaryColumn = "Date" }
            ]
        });
        date.AddPartition("Date", PartitionSourceType.Calculated,
            "ADDCOLUMNS(\n    CALENDAR(DATE(2023, 1, 1), DATE(2027, 12, 31)),\n    \"Year\", YEAR([Date]),\n    \"Quarter\", \"Q\" & FORMAT([Date], \"Q\"),\n    \"MonthNumber\", MONTH([Date]),\n    \"Month\", FORMAT([Date], \"MMMM\"),\n    \"FiscalYear\", \"FY\" & YEAR([Date])\n)");

        // 3. Dim Product
        var product = model.AddTable("Product", "Product catalog with brand and category hierarchy.", "Dimensions");
        product.AddColumn("ProductKey", DataType.Int64, "ProductKey", isHidden: true).IsKey = true;
        product.AddColumn("ProductName", DataType.String, "ProductName");
        product.AddColumn("Brand", DataType.String, "BrandName");
        product.AddColumn("Category", DataType.String, "CategoryName");
        product.AddColumn("Subcategory", DataType.String, "SubcategoryName");
        product.AddColumn("Color", DataType.String, "ColorName");
        product.AddHierarchy("Product Category", "Category", "Subcategory", "ProductName");
        product.AddPartition("Product", PartitionSourceType.M,
            "let\n    Source = Sql.Database(SqlServerName, \"ContosoRetailDW\"),\n    dbo_DimProduct = Source{[Schema=\"dbo\",Item=\"DimProduct\"]}[Data]\nin\n    dbo_DimProduct");

        // 4. Dim Customer
        var customer = model.AddTable("Customer", "Customer demographics and geographic region.", "Dimensions");
        customer.AddColumn("CustomerKey", DataType.Int64, "CustomerKey", isHidden: true).IsKey = true;
        customer.AddColumn("CustomerName", DataType.String, "FullName");
        customer.AddColumn("Country", DataType.String, "CountryRegionName").DataCategory = "Country";
        customer.AddColumn("City", DataType.String, "CityName").DataCategory = "City";
        customer.AddColumn("Segment", DataType.String, "CustomerSegment");
        customer.AddHierarchy("Geography", "Country", "City");
        customer.AddPartition("Customer", PartitionSourceType.M,
            "let\n    Source = Sql.Database(SqlServerName, \"ContosoRetailDW\"),\n    dbo_DimCustomer = Source{[Schema=\"dbo\",Item=\"DimCustomer\"]}[Data]\nin\n    dbo_DimCustomer");

        // 5. Dim Store
        var store = model.AddTable("Store", "Physical and online retail stores.", "Dimensions");
        store.AddColumn("StoreKey", DataType.Int64, "StoreKey", isHidden: true).IsKey = true;
        store.AddColumn("StoreName", DataType.String, "StoreName");
        store.AddColumn("Region", DataType.String, "SalesRegion");
        store.AddColumn("StoreType", DataType.String, "StoreType");
        store.AddPartition("Store", PartitionSourceType.M,
            "let\n    Source = Sql.Database(SqlServerName, \"ContosoRetailDW\"),\n    dbo_DimStore = Source{[Schema=\"dbo\",Item=\"DimStore\"]}[Data]\nin\n    dbo_DimStore");

        // 6. Calculation Group: Time Intelligence
        var tiCg = model.AddCalculationGroup("Time Intelligence", precedence: 10, columnName: "Time Calculation");
        tiCg.TableGroup = "Calculation Groups";
        tiCg.Description = "Dynamic time intelligence calculation group applicable to any base measure.";
        tiCg.CalculationGroup!.AddItem("Current", "SELECTEDMEASURE()");
        tiCg.CalculationGroup.AddItem("YTD", "CALCULATE(SELECTEDMEASURE(), DATESYTD('Date'[Date]))");
        tiCg.CalculationGroup.AddItem("PY", "CALCULATE(SELECTEDMEASURE(), SAMEPERIODLASTYEAR('Date'[Date]))");
        tiCg.CalculationGroup.AddItem("YoY", "SELECTEDMEASURE() - CALCULATE(SELECTEDMEASURE(), SAMEPERIODLASTYEAR('Date'[Date]))");
        tiCg.CalculationGroup.AddItem("YoY %", "DIVIDE(SELECTEDMEASURE() - CALCULATE(SELECTEDMEASURE(), SAMEPERIODLASTYEAR('Date'[Date])), CALCULATE(SELECTEDMEASURE(), SAMEPERIODLASTYEAR('Date'[Date])))", formatStringExpression: "\"+0.0%;-0.0%;0.0%\"");

        // Relationships
        model.AddRelationship("Sales", "OrderDateKey", "Date", "Date");
        model.AddRelationship("Sales", "ProductKey", "Product", "ProductKey");
        model.AddRelationship("Sales", "CustomerKey", "Customer", "CustomerKey");
        model.AddRelationship("Sales", "StoreKey", "Store", "StoreKey");

        // RLS Roles
        var emeaRole = model.AddRole("EMEA Regional Managers", ModelPermission.Read);
        emeaRole.Description = "Restricts visibility to EMEA retail stores.";
        emeaRole.TablePermissions.Add(new TabularTablePermission
        {
            Name = "Store",
            TableName = "Store",
            FilterExpression = "Store[Region] = \"EMEA\""
        });

        // Perspectives
        var execPersp = model.AddPerspective("Executive Dashboard");
        execPersp.IncludedTables.UnionWith(["Sales", "Date", "Product", "Store"]);
        execPersp.IncludedMeasures.UnionWith(["Sales.Sales Amount", "Sales.Gross Margin", "Sales.Margin %", "Sales.YoY Growth %"]);
        execPersp.IncludedColumns.UnionWith(["Date.Year", "Date.Month", "Product.Category", "Store.Region"]);

        // Cultures / Translations
        var zhCn = new TabularCulture { Name = "zh-CN" };
        zhCn.Translations["Sales"] = new TranslationEntry { TranslatedCaption = "销售事实表", TranslatedDescription = "零售订单明细" };
        zhCn.Translations["Sales.Sales Amount"] = new TranslationEntry { TranslatedCaption = "销售额", TranslatedDisplayFolder = "收入指标" };
        zhCn.Translations["Sales.Gross Margin"] = new TranslationEntry { TranslatedCaption = "毛利", TranslatedDisplayFolder = "盈利指标" };
        zhCn.Translations["Sales.Margin %"] = new TranslationEntry { TranslatedCaption = "毛利率", TranslatedDisplayFolder = "盈利指标" };
        zhCn.Translations["Date"] = new TranslationEntry { TranslatedCaption = "日期维度" };
        zhCn.Translations["Product"] = new TranslationEntry { TranslatedCaption = "产品维度" };
        model.Cultures.Add(zhCn);

        // DAX User-Defined Functions (UDFs, compat 1702+)
        model.AddFunction("Contoso.Math.SafeGrowth",
            "(currentVal : NUMERIC VAL, priorVal : NUMERIC VAL) =>\n    DIVIDE(currentVal - priorVal, priorVal)",
            "Computes safe period-over-period growth rate avoiding divide-by-zero.");

        model.NormalizeParentLinks();
        return model;
    }
}
