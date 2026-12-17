import type { Locale } from './I18nContext';

const DOMAIN_ZH_MAP: Record<string, string> = {
  // Model Object Types
  Model: '模型',
  Table: '表',
  Column: '列',
  CalculatedColumn: '计算列',
  Measure: '度量值',
  Partition: '分区',
  Relationship: '关系',
  Role: '安全角色',
  RLS: '行级安全 (RLS)',
  Hierarchy: '层次结构',
  CalculationGroup: '计算组',
  CalculationItem: '计算项',
  Function: '自定义函数 (UDF)',
  NamedExpression: '共享表达式 (M)',
  DataSource: '数据源',
  Perspective: '透视',
  Culture: '语言文化',
  Object: '对象',

  // Model Sources & Modes
  InMemory: '内存示例',
  TmdlFolder: 'TMDL 文件夹',
  BimFile: 'BIM 文件',
  StructuredFolder: '结构化目录',
  LiveServer: '实时服务器',
  OfflineSimulation: '本地模拟引擎',
  LiveXmla: '在线 XMLA 引擎',
  LiveAdomd: '在线 SSAS / ADOMD 引擎',
  ModelMetadataEstimate: '模型元数据估算',
  VPAX: 'VPAX 快照',
  'Grand Total': '总计',

  // Table Groups
  Facts: '事实表',
  Dimensions: '维度表',
  'Calculation Groups': '计算组',

  // Categories (BPA / KB / Macro / Connector)
  'DAX Expressions': 'DAX 表达式',
  Formatting: '格式规范',
  Performance: '性能优化',
  Maintenance: '可维护性',
  'Error Prevention': '错误预防',
  Metadata: '元数据',
  Modeling: '模型建模',
  Naming: '命名规范',
  Security: '安全治理',
  Automation: '自动化脚本',
  'AI & MCP': 'AI 与 MCP',
  'Semantic Bridge': '语义桥接',
  CloudWarehouse: '云数据仓库',
  Generic: '通用连接器',
  Measures: '度量值',
  Diagnostics: '诊断检查',
  General: '常规',
  Custom: '自定义',

  // Optimizer Priority & Impact
  High: '高',
  Medium: '中',
  Low: '低',
  'Storage Engine': '存储引擎',
  'Formula Engine': '公式引擎',
  Memory: '内存占用',
  Readability: '可读性',

  // Properties Enums
  Default: '默认',
  None: '无 / 禁用',
  Sum: '求和 (Sum)',
  Min: '最小值 (Min)',
  Max: '最大值 (Max)',
  Count: '计数 (Count)',
  Average: '平均值 (Average)',
  DistinctCount: '去重计数 (DistinctCount)',
  OneDirection: '单向筛选',
  BothDirections: '双向交叉筛选',
  Automatic: '自动',
  Read: '只读',
  ReadRefresh: '只读并刷新',
  Administrator: '管理员',
  Import: '导入',
  DirectQuery: '直连查询',
  Dual: '混合模式',
  Push: '推送模式',
  DirectLake: 'Direct Lake',

  // Refresh Types & Job Status
  Full: '完全刷新 (Full)',
  Calculate: '仅重新计算 (Calculate)',
  DataOnly: '仅刷新数据 (DataOnly)',
  ClearValues: '清除数据 (ClearValues)',
  Defragment: '碎片整理 (Defragment)',
  Succeeded: '成功',
  Completed: '已完成',
  Failed: '失败',
  Simulated: '模拟执行',
  Queued: '排队中',

  // Schema Drift Kinds
  AddedColumn: '源库新增列',
  RemovedColumn: '源库已删列',
  TypeChanged: '数据类型变更',

  // Calendar Time Units
  Year: '年 (Year)',
  Quarter: '季度 (Quarter)',
  Month: '月 (Month)',
  Week: '周 (Week)',
  Date: '日期 (Date)',

  // AI Providers & Built-in Skills
  LocalBuiltIn: '本地内置语义助手',
  CustomOpenAICompatible: '自定义端点',
  'Semantic Model Design': '语义模型架构设计',
  'DAX Authoring & Optimization': 'DAX 编写与性能优化',
  'Best Practice Audit & Remediation': '最佳实践审查与修复',
  'C# Bulk Automation Macro': 'C# 批量自动化宏',
  'Databricks Metric View Bridge': 'Databricks 指标视图桥接',
  'Power Query M & Data Sources': 'Power Query M 与数据源',
  'TMDL & Git Source Control': 'TMDL 与 Git 版本控制',
};

const BPA_RULE_ZH: Record<string, { name: string; desc: string }> = {
  DAX_USE_DIVIDE: {
    name: "使用 DIVIDE() 替代 '/' 除法运算符",
    desc: '使用 DIVIDE() 可安全处理除零异常并生成更优的查询执行计划。',
  },
  DAX_AVOID_IFERROR: {
    name: '避免在 DAX 表达式中使用 IFERROR()',
    desc: 'IFERROR() 会破坏存储引擎优化并导致逐行计算，请改用 DIVIDE() 或显式条件判断。',
  },
  DAX_UNUSED_VARIABLE: {
    name: '清理未使用的 VAR 变量声明',
    desc: '声明但从未引用的 VAR 变量会增加代码噪音并降低可维护性。',
  },
  PERF_HIDE_FOREIGN_KEYS: {
    name: '隐藏外键列（关系多端列）',
    desc: '关系多端的外键列应当隐藏，引导报表作者使用维度表属性进行切片。',
  },
  PERF_AVOID_FLOATING_POINT: {
    name: '避免使用浮点数据类型 (Double)',
    desc: '优先使用定点数 (Decimal) 或整数 (Int64) 以避免精度误差并提升 VertiPaq 压缩率。',
  },
  PERF_AVOID_BIDIRECTIONAL_REL: {
    name: '避免在高基数列上使用双向交叉筛选关系',
    desc: '除非业务模型明确需要，否则双向关系会引入筛选歧义并带来额外查询开销。',
  },
  PERF_AVOID_MANY_TO_MANY: {
    name: '避免直接创建多对多关系',
    desc: '建议通过引入桥接表替代直接多对多关系，提升查询准确性与性能。',
  },
  PERF_DISABLE_MDX_HIDDEN_COLS: {
    name: '将非属性隐藏列的 IsAvailableInMDX 设为 false',
    desc: '对隐藏的外键和数值列禁用 MDX 属性层次结构可显著减少模型内存与刷新耗时。',
  },
  PERF_AVOID_CALC_COLUMNS: {
    name: '评估计算列是否可下推至上游数据源',
    desc: 'DAX 计算列的 VertiPaq 压缩率低于源列且消耗更多内存，建议在 SQL 或 Power Query 中预处理。',
  },
  FMT_MEASURES_FORMAT_STRING: {
    name: '为可见度量值配置格式字符串',
    desc: '所有可见度量值都应定义明确的 FormatString 或动态格式字符串表达式。',
  },
  FMT_NUMERIC_SUMMARIZE_NONE: {
    name: '关闭数值列默认汇总（改用显式度量值）',
    desc: '将可见数值列的 SummarizeBy 设为 None，避免报表自动产生隐式聚合。',
  },
  FMT_MONTH_SORT_BY: {
    name: '按月份编号列对月份名称列进行排序',
    desc: '名为 Month 的文本列应配置 SortByColumn，确保图表按自然时间顺序而非字母序排列。',
  },
  MAINT_MEASURE_DESCRIPTIONS: {
    name: '为可见度量值补充业务描述',
    desc: '完善的度量值描述可显著提升自助 BI 可发现性与 AI 助手理解准确度。',
  },
  MAINT_TABLE_DESCRIPTIONS: {
    name: '为可见表补充业务描述',
    desc: '为可见表添加清晰的业务说明，便于团队协作与语义模型治理。',
  },
  MAINT_DISCOURAGE_IMPLICIT_MEASURES: {
    name: '将模型 DiscourageImplicitMeasures 设为 true',
    desc: '使用计算组时必须开启该属性，企业级语义模型均建议强制禁用隐式度量值。',
  },
  MAINT_DATE_TABLE_EXISTS: {
    name: '模型应标记日期表或配置日历元数据',
    desc: '时间智能函数依赖专用的日期表（DataCategory = Time）或多日历映射配置。',
  },
  MAINT_ENSURE_TABLES_CONNECTED: {
    name: '确保可见数据表已参与模型关系连接',
    desc: '孤立的可见非参数表通常意味着缺少星型架构关联关系。',
  },
  NAMING_NO_LEADING_TRAILING_SPACES: {
    name: '对象名称不得包含首尾空格',
    desc: '名称首尾多余的空格极易引发难以排查的 DAX 引用错误。',
  },
  SEC_ROLE_NO_PERMISSIONS: {
    name: 'RLS 角色尚未配置任何表筛选权限',
    desc: '未配置表权限的只读角色默认允许访问全表数据行，请核对行级安全策略。',
  },
};

const OPTIMIZER_ZH: Record<string, { title: string; explanation: string; recommendation: string }> = {
  OPT001: {
    title: '避免在 CALCULATE() 中对整张表使用 FILTER()',
    explanation: '对整张表执行 FILTER() 会在公式引擎中物化整张扩展表后再筛选，大幅拉高 CPU 与内存消耗。',
    recommendation: '改用 CALCULATE() 原生列筛选谓词，或使用 VALUES() / ALL() 仅包裹目标单列。',
  },
  OPT002: {
    title: 'IFERROR() / ISERROR() 会阻断存储引擎融合优化',
    explanation: '错误捕获函数会强制引擎退化为逐行公式引擎计算，导致存储引擎批处理失效。',
    recommendation: '将 IFERROR(a / b, alt) 替换为 DIVIDE(a, b, alt)，或改用显式 BLANK / 零值判断。',
  },
  OPT004: {
    title: '迭代函数内部嵌套迭代器或 FILTER()',
    explanation: '在 SUMX / AVERAGEX 等迭代函数内再次嵌套迭代或 FILTER 会引发 O(N×M) 级别回调开销。',
    recommendation: '将筛选条件下推至 CALCULATE()，或在迭代前先通过 SUMMARIZE() / VAR 预聚合。',
  },
  OPT005: {
    title: '相同的 CALCULATE() 子表达式被重复计算多次',
    explanation: '未使用 VAR 缓存而多次重复调用相同的 CALCULATE() 表达式，会触发冗余存储引擎扫描。',
    recommendation: '将公共 CALCULATE() 结果提取到 VAR 变量中缓存，并在 RETURN 中复用该变量。',
  },
  OPT007: {
    title: '将 BLANK() 强制转为 0 会导致密集矩阵内存激增',
    explanation: '在空值处返回 0 会迫使 Power BI 视觉对象对所有空交叉组合进行物化计算，大幅推高查询内存。',
    recommendation: '除非业务明确要求显示 0，否则优先返回 BLANK()（例如使用两参数 DIVIDE(分子, 分母)）。',
  },
  OPT009: {
    title: "建议使用 DIVIDE() 替代 '/' 运算符",
    explanation: "直接使用 '/' 进行除法运算可能产生 Infinity/NaN 异常，或需要冗余的零值判断分支。",
    recommendation: '改用内置安全除法函数 DIVIDE(分子, 分母) 以获得更安全简洁的执行计划。',
  },
  OPT010: {
    title: '避免使用已过时的 CONTAINS() 函数',
    explanation: '与现代集合运算相比，CONTAINS() 逐行扫描效率偏低。',
    recommendation: '请改用 IN 集合运算符，或使用 TREATAS() 实现虚拟关系筛选。',
  },
  OPT011: {
    title: 'RLS 行级安全筛选直接作用在事实表上',
    explanation: '直接在千万级事实表上施加 RLS 筛选表达式，会导致每次查询都需要扫描海量安全谓词。',
    recommendation: '将 RLS 筛选迁移至关联的维度表（如 Store 或 Customer），通过单向关系高效传递筛选。',
  },
  OPT012: {
    title: '存在声明但未使用的 VAR 变量',
    explanation: '未被引用的局部变量会干扰阅读并降低公式可维护性。',
    recommendation: '移除未被使用的 VAR 变量声明。',
  },
  OPT013: {
    title: '建议将 TOTALYTD/QTD/MTD 语法糖改写为显式 CALCULATE + DATES*',
    explanation: '显式 CALCULATE(..., DATESYTD(...)) 在组合其他筛选参数与计算组时行为更清晰可控。',
    recommendation: '使用 CALCULATE(表达式, DATESYTD/QTD/MTD(日期列)) 替代快捷函数。',
  },
};

const MACRO_ZH: Record<string, { name: string; desc: string }> = {
  'macro-format-all-dax': {
    name: '批量格式化全部度量值 (离线 DAX)',
    desc: '使用内置离线 DAX 格式化引擎统一美化模型中所有度量值的缩进与排版。',
  },
  'macro-hide-fks': {
    name: '一键隐藏全部外键列并优化 MDX',
    desc: '自动隐藏所有关系多端的外键列，同时将其 IsAvailableInMdx 设为 false 以节省内存。',
  },
  'macro-disable-implicit-sum': {
    name: '关闭所有数值列的默认汇总',
    desc: '将所有可见数值列的 SummarizeBy 设为 None，并开启模型禁用隐式度量值选项。',
  },
  'macro-create-sum-measures': {
    name: '为数值列自动生成基础 SUM 度量值',
    desc: '为当前选中数值列（若未选中则为默认小数列）批量生成显式 SUM() 聚合度量值。',
  },
  'macro-time-intelligence-measures': {
    name: '一键生成全套时间智能度量值 (YTD/QTD/MTD/同比/环比)',
    desc: '为当前选中度量值批量生成 9 个 VAR 缓存优化的时间智能指标（YTD/QTD/MTD/去年同期/同比增减/同比增长率/上月/环比增减/环比增长率）。',
  },
  'macro-time-intelligence-calcgroup': {
    name: '一键生成标准时间智能计算组 (Calculation Group)',
    desc: '自动创建可复用全模型的 Time Intelligence 计算组（含 10 个计算项与百分比动态格式），并开启禁用隐式度量值。',
  },
  'macro-model-summary': {
    name: '输出语义模型资产统计摘要',
    desc: '统计并打印模型中的表、列、度量值、关系、角色、自定义函数与 BPA 违规数量。',
  },
};

const DAXLIB_ZH: Record<string, string> = {
  'DaxLib.TimeIntelligence': '可复用的时间智能 DAX 自定义函数包，覆盖同环比增长率、滚动 N 天汇总与年初至今对比。',
  'DaxLib.SVG': '用于 Power BI 表格/矩阵的内联 SVG 可视化函数库，轻松生成迷你折线图、KPI 胶囊与进度条。',
  'DaxLib.Formatting': '提供紧凑货币缩写（K/M/B）及动态差异标签格式化辅助函数。',
};

const REFRESH_PROFILE_ZH: Record<string, { name: string; desc: string }> = {
  'Fast Dev Sample (Top 10,000 Rows)': {
    name: '快速开发采样（仅加载前 10,000 行）',
    desc: '在本地开发迭代期间自动限制 Sales 事实表分区行数，大幅加快刷新验证速度。',
  },
  'Recalculate Measures & Relationships Only': {
    name: '仅重算度量值与关系 (Calculate)',
    desc: '全模型执行 RefreshType.Calculate 重算计算列、关系与索引，不重新拉取源数据分区。',
  },
};

const CONNECTOR_ZH: Record<string, { name: string; desc: string }> = {
  sqlserver: {
    name: 'SQL Server / Azure SQL / Fabric SQL',
    desc: '原生 TDS 连接器，完整支持 SQL Server、Azure SQL 数据库、Synapse SQL 及 Fabric 仓库 SQL 端点。',
  },
  'fabric-onelake': {
    name: 'Microsoft Fabric OneLake / Lakehouse',
    desc: '直连 Fabric Lakehouse / Data Warehouse 资产，支持 Direct Lake 与导入模式建表。',
  },
  databricks: {
    name: 'Databricks SQL Warehouse / Unity Catalog',
    desc: '可扩展插件适配器，支持浏览 Databricks Unity Catalog 表及导入 Metric Views 指标视图。',
  },
  snowflake: {
    name: 'Snowflake 云数据仓库',
    desc: '可扩展插件适配器，支持密码、SSO 单点登录与密钥对身份认证。',
  },
  oracle: {
    name: 'Oracle 数据库',
    desc: '可扩展插件适配器，用于连接 Oracle 数据库表与视图并生成 M 分区表达式。',
  },
  odbc: {
    name: 'ODBC / OLE DB 通用数据源',
    desc: '通用 ODBC / OLE DB 连接器适配器，支持通过 DSN 或连接字符串接入任意数据源。',
  },
};

const FIELD_LABEL_ZH: Record<string, string> = {
  'Server / Endpoint': '服务器 / 端点地址',
  Database: '数据库名称',
  'Username (blank = Integrated Auth)': '用户名（留空使用集成认证）',
  Password: '密码',
  'Trust Server Certificate (true/false)': '信任服务器证书 (true/false)',
  'Workspace ID / Name': '工作区 ID / 名称',
  'Lakehouse / Warehouse ID': 'Lakehouse / 仓库 ID',
  'Server Hostname': '服务器主机名',
  'HTTP Path': 'HTTP 路径',
  Catalog: '目录 (Catalog)',
  'Personal Access Token': '个人访问令牌 (PAT)',
  'Account Server': '账户服务器地址',
  Warehouse: '计算仓库 (Warehouse)',
  'Host:Port/ServiceName': '主机:端口/服务名',
  'DSN or Connection String': 'DSN 或连接字符串',
};

const KB_ZH: Record<string, { title: string; summary: string; body: string }> = {
  'dax-divide-best-practice': {
    title: "使用 DIVIDE() 替代 '/' 除法运算符",
    summary: '安全除法可避免 Infinity/NaN 错误并提升存储引擎查询性能。',
    body: "始终优先使用 DIVIDE(分子, 分母[, 备选结果])，而非 '/' 或 IFERROR(a/b, 0)。省略第三参数以在除零时返回 BLANK()，可有效防止 Power BI 矩阵视觉对象出现密集空行内存膨胀。",
  },
  'dax-filter-columns-not-tables': {
    title: '在 CALCULATE 中筛选单列，切忌筛选整张表',
    summary: '避免在 CALCULATE 内编写 FILTER(整表, ...)，改用针对单列的筛选谓词。',
    body: "在 CALCULATE 内部传递 FILTER(Sales, Sales[Qty] > 5) 会迫使公式引擎物化整张扩展事实表。建议改写为 CALCULATE([Sales Amount], Sales[Qty] > 5) 或 FILTER(VALUES(Sales[Qty]), Sales[Qty] > 5)。",
  },
  'dax-variables-caching': {
    title: '使用 VAR / RETURN 缓存重复子表达式',
    summary: '将重复出现的度量值或 CALCULATE 子表达式存入 VAR，避免重复扫描。',
    body: "DAX 会对每个 VAR 在定义上下文中仅计算一次，并在 RETURN 中直接复用标量或表结果。在同比增长率等公式中切勿重复编写相同的 CALCULATE([Sales Amount], SAMEPERIODLASTYEAR('Date'[Date]))。",
  },
  'dax-udfs-1702': {
    title: '在兼容级别 1702+ 中编写 DAX 自定义函数 (UDF)',
    summary: '使用点分命名空间与 VAL/EXPR 传参模式封装可复用的参数化 DAX 逻辑。',
    body: 'DAX UDF 需要兼容级别 1702 及以上。推荐使用 领域.子领域.函数名 的命名规范，按需声明参数传递模式（VAL 急切求值 / EXPR 延迟表达式），并以单文件形式序列化到 functions/*.tmdl 中。',
  },
  'tmdl-source-control': {
    title: 'TMDL（表格模型定义语言）与 Git 协作工作流',
    summary: '面向 Git PR 代码审查的缩进式语义模型可读文本序列化格式。',
    body: 'TMDL 将语义模型拆分为 database.tmdl、model.tmdl、relationships.tmdl、expressions.tmdl 及 tables/*.tmdl、roles/*.tmdl、perspectives/*.tmdl、functions/*.tmdl，彻底消除多人协作时的单文件 JSON 合并冲突。',
  },
  'vertipaq-memory-tuning': {
    title: 'VertiPaq 内存占用与列式压缩调优',
    summary: '通过精简高基数列、关闭非必要 IsAvailableInMDX 及采用定点数显著降低内存。',
    body: '高基数文本列、Double 浮点列与冗余计算列是 VertiPaq 内存的主要消耗源。建议对隐藏外键和数值列设置 IsAvailableInMdx = false，将 DateTime 拆分为独立日期列与时间列，并关闭自动日期/时间隐藏表。',
  },
  'direct-lake-fabric': {
    title: 'Microsoft Fabric Direct Lake（OneLake 与 SQL 模式对比）',
    summary: '解析 Fabric Direct Lake 语义模型按需加载架构与回退策略配置。',
    body: 'Direct Lake 可直接将 OneLake 中的 Delta Parquet 列按需加载进 VertiPaq 内存，无需定时导入刷新。可通过 DirectLakeBehavior（Automatic / DirectLakeOnly / DirectQueryOnly）精细控制向 SQL 分析端点的回退行为。',
  },
  'rls-ols-security': {
    title: '行级安全 (RLS) 与对象级安全 (OLS) 最佳实践',
    summary: '在维度表上施加 RLS 筛选表达式，并严格核验角色元数据权限。',
    body: '务必将 RLS 筛选表达式定义在低基数维度表（例如 Store[Region] = "EMEA"）上，依靠单向关系高效向下传递至事实表，避免在数百万行事实表上直接评估行级安全条件。',
  },
  'csharp-scripting-macros': {
    title: '基于 Roslyn 的 C# 自动化脚本与可复用宏库',
    summary: '通过 Model、Selected、FormatDax 与 AnalyzeBpa 高效执行批量 TOM 建模操作。',
    body: '所有 C# 脚本均在单一原子撤销事务中运行，并自动产出完整的 ModelDiffResult 差异报告。开启企业治理策略 BlockUnsafeScripts 后，Roslyn AST 沙箱将拦截 System.IO、System.Net、Process 与反射调用，仅放行安全的语义模型自动化操作。',
  },
  'mcp-server-agents': {
    title: '通过内置 MCP 服务连接外部 AI 智能体',
    summary: '内置支持令牌认证与 5 项精细权限矩阵的 Streamable HTTP MCP 服务端。',
    body: 'TabularStudio 在 /mcp 托管本地 Streamable HTTP MCP 服务端。外部编码助手（Claude Code、VS Code、Cursor、Codex）可通过标准协议实时读取 TOM 元数据、触发 BPA/DAX 诊断并执行带审计和原子撤销的 C# 建模脚本。',
  },
  'semantic-bridge-databricks': {
    title: '使用语义桥接导入 Databricks 指标视图 (Metric Views)',
    summary: '自动将 Databricks Unity Catalog Metric View YAML 转换为 DAX 度量值与 M 分区。',
    body: '语义桥接引擎会解析 Metric View YAML 中的 source、joins、dimensions 与 measures，将 SQL 聚合（SUM、COUNT DISTINCT、COUNT *）转换为标准 DAX 度量值，自动生成 DatabricksMultiCloud.Catalogs M 分区并连接星型架构关系。',
  },
  'multi-calendar-time-intelligence': {
    title: '日历元数据与多日历时间智能建模',
    summary: '在日期表上直接映射财年、零售 4-4-5 与公历等多套日历体系。',
    body: '通过为日期表配置 Table.Calendars 及显式 TimeUnit 映射（年、季、月、周、日）和关联排序列，基于日历的 DAX 时间智能函数无需依赖隐式日期层次结构即可准确求值。',
  },
};

export function localizeDomainValue(locale: Locale, value: string): string {
  if (locale !== 'zh-CN' || !value) return value;
  if (DOMAIN_ZH_MAP[value]) return DOMAIN_ZH_MAP[value];
  return value
    .replace(/^Entry Expression\b/, '入口表达式')
    .replace(/^Measure \[/, '度量值 [')
    .replace(/\(Active Node\)$/, '(当前节点)');
}

export function localizeBpa(locale: Locale, ruleId: string, name: string, desc: string): { name: string; desc: string } {
  if (locale !== 'zh-CN') return { name, desc };
  const hit = BPA_RULE_ZH[ruleId];
  return hit ? hit : { name, desc };
}

export function localizeDiagnosticMessage(locale: Locale, code: string, message: string): string {
  if (locale !== 'zh-CN') return message;
  switch (code) {
    case 'DAX001': return '字符串字面量未闭合（缺少结束双引号 "）。';
    case 'DAX002': return "带引号的表标识符未闭合（缺少结束单引号 '）。";
    case 'DAX003': return '方括号列或度量值引用未闭合（缺少 ]）。';
    case 'DAX004': return "存在多余的右括号 ')'。";
    case 'DAX005': return "存在多余的右大括号 '}'。";
    case 'DAX006': return 'VAR 关键字后缺少变量标识符名称。';
    case 'DAX007': return "左括号 '(' 未闭合。";
    case 'DAX008': return "左大括号 '{' 未闭合。";
    case 'DAX009': return 'VAR 变量声明块缺少匹配的 RETURN 关键字。';
    case 'DAX101': {
      const m = /Table '([^']+)'/.exec(message);
      return m ? `语义模型中不存在表 '${m[1]}'。` : '引用的表不存在于语义模型中。';
    }
    case 'DAX102': {
      const m = /measure '([^']+)' was not found on table '([^']+)'/.exec(message);
      return m ? `在表 '${m[2]}' 中未找到列或度量值 '${m[1]}'。` : '目标表中未找到指定的列或度量值。';
    }
    case 'DAX103': {
      const m = /\[([^\]]+)\]/.exec(message);
      return m ? `无法解析的度量值或列引用 [${m[1]}]。` : '无法解析的度量值或列引用。';
    }
    case 'DAX104': {
      const m = /function '([^']+)'/.exec(message);
      return m ? `未知的 DAX 函数 '${m[1]}'，请检查拼写或确认自定义函数 (UDF) 已定义。` : '未知的 DAX 函数。';
    }
    case 'DAX201': {
      const m = /measure '([^']+)'\[([^\]]+)\]/.exec(message);
      return m ? `避免为度量值 '${m[1]}'[${m[2]}] 添加表名前缀，请直接引用 [${m[2]}]。` : '建议直接引用度量值，不要添加表名前缀。';
    }
    case 'DAX202': {
      const m = /reference \[([^\]]+)\] with its table name '([^']+)'/.exec(message);
      return m ? `建议为列引用 [${m[1]}] 添加表名限定：'${m[2]}'[${m[1]}]。` : '建议为列引用添加完整表名限定。';
    }
    case 'DAX203': return '出于性能考虑请避免使用 IFERROR()，建议改用 DIVIDE() 或显式条件检查。';
    case 'DAX204': return "建议使用 DIVIDE(分子, 分母) 替代 '/' 运算符，以安全处理除零情况。";
    case 'DAX205': {
      const m = /Variable '([^']+)'/.exec(message);
      return m ? `变量 '${m[1]}' 已声明但从未被使用。` : '存在已声明但未使用的局部变量。';
    }
    default: return message;
  }
}

export function localizeCodeActionItem(locale: Locale, id: string, title: string, description: string): { title: string; description: string } {
  if (locale !== 'zh-CN') return { title, description };
  if (id === 'SimplifyIfDivide') {
    const m = /to (.+)$/.exec(title);
    return {
      title: m ? `将 IF 空值判断简化为 ${m[1]}` : '将 IF 除法保护简化为 DIVIDE()',
      description: '用原生 DIVIDE() 函数替代手动编写的零值/空值 IF 保护逻辑。',
    };
  }
  if (id === 'DivisionToDivide') {
    const m = /to (.+)$/.exec(title);
    return {
      title: m ? `将 '/' 替换为 ${m[1]}` : "将 '/' 运算符转换为 DIVIDE()",
      description: '用安全除法函数 DIVIDE() 替代普通除法运算符。',
    };
  }
  if (id === 'DivideToDivision') {
    const m = /to (.+)$/.exec(title);
    return {
      title: m ? `将 DIVIDE() 转换为 ${m[1]}` : "将 DIVIDE() 转换为 '/'",
      description: "将两参数 DIVIDE() 改写为 '/' 运算符。",
    };
  }
  if (id === 'RewriteUsingCoalesce') {
    const m = /using (.+)$/.exec(title);
    return {
      title: m ? `使用 ${m[1]} 简化空值回退` : '使用 COALESCE() 简化',
      description: '使用更简洁的 COALESCE(x, y) 替代 IF(ISBLANK(x), y, x)。',
    };
  }
  if (id === 'ReplaceIfError') {
    const m = /with (.+)$/.exec(title);
    return {
      title: m ? `用 ${m[1]} 替换 IFERROR 除法` : '用 DIVIDE() 替换 IFERROR',
      description: '消除性能低下的 IFERROR 错误捕获，改用 DIVIDE()。',
    };
  }
  if (id === 'RewriteUsingIsblank') {
    const m = /as (.+)$/.exec(title);
    return {
      title: m ? `改写为 ${m[1]}` : '改写为 ISBLANK()',
      description: "用标准 ISBLANK() 函数替代 '= BLANK()' 比较。",
    };
  }
  if (id === 'RemoveUnnecessaryBlank') {
    return {
      title: '移除 IF() 中多余的第三参数 BLANK()',
      description: '省略第三参数时 IF() 默认即返回 BLANK()。',
    };
  }
  if (id === 'SimplifyUsingIn') {
    const m = /using (.+)$/.exec(title);
    return {
      title: m ? `使用 ${m[1]} 合并 OR 条件` : '使用 IN 运算符简化 OR 条件',
      description: '将重复的等值判断合并为更简洁的 IN 表构造语法。',
    };
  }
  if (id === 'RemoveSuperfluousCalculate') {
    return {
      title: '移除无筛选参数的多余 CALCULATE()',
      description: '当不含筛选修饰器时移除冗余的 CALCULATE() 包裹。',
    };
  }
  if (id === 'InvertIf') {
    return {
      title: '反转 IF(NOT(...)) 分支逻辑',
      description: '交换真假分支以消除条件中的 NOT() 取反。',
    };
  }
  if (id === 'SimplifyNegatedLogic') {
    const m = /to (.+)$/.exec(title);
    return {
      title: m ? `将取反等式简化为 ${m[1]}` : '简化 NOT(a = b) 为 a <> b',
      description: '简化带 NOT 的等值判断表达式。',
    };
  }
  if (id === 'RewriteTotalXtd') {
    const m = /Rewrite (TOTAL\w+) using (.+)$/.exec(title);
    return {
      title: m ? `将 ${m[1]} 改写为 ${m[2]}` : '将 TOTAL* 改写为 CALCULATE + DATES*',
      description: '用显式 CALCULATE + DATES* 组合替代 TOTALYTD/QTD/MTD 语法糖。',
    };
  }
  if (id.startsWith('RemoveUnusedVariable:')) {
    const v = id.slice('RemoveUnusedVariable:'.length);
    return {
      title: `移除未使用的变量 '${v}'`,
      description: `删除未被引用的 VAR ${v} 声明行。`,
    };
  }
  if (id === 'RemoveAllUnusedVariables') {
    return {
      title: '一键移除全部未使用的变量',
      description: '清理当前表达式中所有未被引用的 VAR 声明。',
    };
  }
  if (id === 'RemoveTableQualifier') {
    const m = /\[([^\]]+)\]/.exec(title);
    return {
      title: m ? `移除度量值 [${m[1]}] 的表名前缀` : '移除度量值的表名前缀',
      description: '遵循 DAX 最佳实践：引用度量值时不加表名前缀。',
    };
  }
  return { title, description };
}

export function localizeOptimizerItem(
  locale: Locale,
  ruleCode: string,
  title: string,
  explanation: string,
  recommendation: string,
): { title: string; explanation: string; recommendation: string } {
  if (locale !== 'zh-CN') return { title, explanation, recommendation };
  const hit = OPTIMIZER_ZH[ruleCode];
  if (!hit) return { title, explanation, recommendation };
  if (ruleCode === 'OPT012') {
    const m = /variable\(s\): (.+)$/.exec(title);
    return {
      ...hit,
      title: m ? `未使用的 VAR 变量：${m[1]}` : hit.title,
    };
  }
  return hit;
}

export function localizeMacroItem(locale: Locale, id: string, name: string, description: string): { name: string; description: string } {
  if (locale !== 'zh-CN') return { name, description };
  const hit = MACRO_ZH[id];
  return hit ? { name: hit.name, description: hit.desc } : { name, description };
}

export function localizeDaxLibDesc(locale: Locale, id: string, description: string): string {
  if (locale !== 'zh-CN') return description;
  return DAXLIB_ZH[id] ?? description;
}

export function localizeRefreshProfileItem(locale: Locale, name: string, description?: string | null): { name: string; description: string } {
  if (locale !== 'zh-CN') return { name, description: description ?? '' };
  const hit = REFRESH_PROFILE_ZH[name];
  return hit ? { name: hit.name, description: hit.desc } : { name, description: description ?? '' };
}

export function localizeConnectorItem(locale: Locale, providerId: string, displayName: string, description: string): { displayName: string; description: string } {
  if (locale !== 'zh-CN') return { displayName, description };
  const hit = CONNECTOR_ZH[providerId];
  return hit ? { displayName: hit.name, description: hit.desc } : { displayName, description };
}

export function localizeConnectorField(locale: Locale, label: string): string {
  if (locale !== 'zh-CN') return label;
  return FIELD_LABEL_ZH[label] ?? label;
}

export function localizeKbItem(
  locale: Locale,
  id: string,
  title: string,
  summaryOrSnippet: string,
  body?: string,
): { title: string; summary: string; body: string } {
  if (locale !== 'zh-CN') return { title, summary: summaryOrSnippet, body: body ?? '' };
  const hit = KB_ZH[id];
  return hit ? hit : { title, summary: summaryOrSnippet, body: body ?? '' };
}

export function localizeGitErrorMsg(locale: Locale, err?: string | null): string | null {
  if (!err) return null;
  if (locale !== 'zh-CN') return err;
  if (/not a git repository/i.test(err) || /no git/i.test(err)) {
    return '当前工作区未打开本地 Git 仓库目录（请先通过「打开」加载已纳入 Git 管理的 TMDL 文件夹）。';
  }
  return err;
}
