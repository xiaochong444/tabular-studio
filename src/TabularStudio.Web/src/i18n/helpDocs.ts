import type { Locale } from './I18nContext';

export type HelpJumpTarget =
  | 'new-model'
  | 'connect'
  | 'connect-import'
  | 'create-rel'
  | 'time-intel'
  | 'deploy'
  | 'save'
  | 'editor'
  | 'diagram'
  | 'debugger'
  | 'pivot'
  | 'scripting'
  | 'optimizer'
  | 'query'
  | 'daxscript'
  | 'perspectives'
  | 'ecosystem'
  | 'operations'
  | 'ai'
  | 'mcp';

export interface HelpSectionBlock {
  stepBadge?: string;
  heading: string;
  paragraphs?: string[];
  bullets?: string[];
  code?: string;
  tip?: string;
  action?: { label: string; target: HelpJumpTarget };
}

export interface HelpChapter {
  id: string;
  icon: 'compass' | 'rocket' | 'tree' | 'code' | 'database' | 'bug' | 'gauge' | 'terminal' | 'bot';
  title: string;
  subtitle: string;
  jumpTarget?: HelpJumpTarget;
  jumpLabel?: string;
  blocks: HelpSectionBlock[];
  shortcuts?: { keys: string; action: string }[];
}

const HELP_ZH: HelpChapter[] = [
  {
    id: 'zero-to-model',
    icon: 'compass',
    title: '从零开始做一个模型',
    subtitle: '手把手 8 步实战教程：从空白模型、连接数据库导入表与视图，到关系建模、时间智能、存储模式、部署刷新与透视验收。',
    jumpTarget: 'new-model',
    jumpLabel: '立即新建空白模型',
    blocks: [
      {
        stepBadge: '第 1 步',
        heading: '新建空白语义模型（设定引擎版本与默认模式）',
        paragraphs: [
          '点击顶部工具栏「新建」按钮，打开新建模型向导，配置核心基础参数：',
        ],
        bullets: [
          '模型名称 / 数据库名称：例如填写 Retail_Analytics，部署到 SSAS 时将直接作为数据库名。',
          '兼容级别（Compatibility Level）：本机 SSAS 2019 选 1500，SSAS 2022/2025 推荐 1600，Power BI / Fabric 选 1604 或 1702（支持 DAX UDF）。',
          '默认存储模式：优先高性能缓存选 Import（导入）；需要实时直连源库选 DirectQuery（直连查询）。',
          '勾选「创建后立即打开从数据库导入表向导」，创建完成将自动进入下一步！',
        ],
        tip: '如果只是想先熟悉界面，随时可点击顶部「示例」加载内置 Contoso 模型练手。',
        action: { label: '打开新建模型向导', target: 'new-model' },
      },
      {
        stepBadge: '第 2 步',
        heading: '连接数据源并导入表 / 视图（支持选存储模式）',
        paragraphs: [
          '语义模型需要至少一个数据源和若干事实表 / 维度表。在「连接 → 数据源连接器插件」页完成导入：',
        ],
        bullets: [
          '选择数据库类型（如 SQL Server / Azure SQL / Databricks / Snowflake / Oracle / ODBC），填写服务器地址（如 localhost）、数据库名与认证信息。',
          '先点「测试连接」确认网络与账号畅通，再点「浏览表和视图」自动读取源库所有表（Table）与视图（View）及其列类型。',
          '勾选需要的事实表（如 FactSales）和维度表（如 DimDate、DimProduct、DimCustomer）或 SQL 视图。',
          '在列表下方选择「导入存储模式」（Import 内存缓存 / DirectQuery 实时 SQL / Dual 混合模式），点击「导入选中表」一键生成数据源、表结构、列映射与 SQL 分区！',
        ],
        tip: '后续如果想从已有数据源继续补导新表或视图，直接在左侧「数据源」节点右键 →「导入表或视图...」即可自动带入连接参数并浏览！',
        action: { label: '打开数据源导入向导', target: 'connect-import' },
      },
      {
        stepBadge: '第 3 步',
        heading: '规范表、列属性与标记日期表',
        paragraphs: [
          '导入后的原始表列建议在右侧「属性」面板做一次标准化整理（支持单选，也支持 Ctrl / Shift 多选批量设置）：',
        ],
        bullets: [
          '标记日期表：选中日期维度表（如 DimDate），在右侧属性点击「一键标记为日期表 (DataCategory = Time)」，确保时间智能函数正常工作。',
          '隐藏外键与关闭错误汇总：按住 Ctrl 选中事实表中的 DateKey / ProductKey / CustomerKey 等键列，在右侧「批量属性编辑」中一键点击「全部隐藏」，并将「默认汇总」设为 None（不汇总）。',
          '设置月份/名称按编码排序：选中维度列（如 MonthName），在属性面板「按列排序 (SortByColumn)」下拉选择 MonthNumber。',
          '配置列数据类型与格式：属性面板所有数据类型、数据类别、编码提示均采用结构化下拉选择，格式字符串内置 18 种常用财务/百分比预设并带实时预览。',
        ],
      },
      {
        stepBadge: '第 4 步',
        heading: '在关系图中搭建星型模型关系',
        paragraphs: [
          '星型模型是高性能分析的核心：事实表居中，维度表环绕，通过「多对一 (* → 1)」单向筛选连接。',
        ],
        bullets: [
          '切换到中央「关系图」标签，自由拖动每张表调整排布（位置自动持久记忆），也可点击工具栏「自动排列星型布局」一键排布。',
          '建关系的两种方式：① 直接按住事实表外键列左右任意一侧圆点，拖到维度表主键列圆点上松开；② 右键画布、表、列或左侧「关系」节点 →「新建关系...」在弹窗中精确指定表列、基数（Many → One）与交叉筛选方向。',
          '连线会自动选择最短两侧正交路径并标注 1 → *（单向）或 1 ↔ *（双向）箭头；右键连线可随时启停、切换双向筛选或删除。',
        ],
        action: { label: '打开关系图工作区', target: 'diagram' },
      },
      {
        stepBadge: '第 5 步',
        heading: '编写核心度量值与一键生成时间智能（YTD / 同比 / 环比）',
        paragraphs: [
          '不要把数值列直接拖给业务用户汇总，应该用显式 DAX 度量值定义清晰口径：',
        ],
        bullets: [
          '快捷生成基础聚合：在左侧展开事实表，右键任意数值列 →「一键生成 SUM() 度量值」，或右键表 →「新建度量值...」。',
          '编写并格式化 DAX：在中央 Monaco 编辑器输入公式，按 Ctrl+Shift+F 离线格式化、Ctrl+S 保存应用；右侧属性面板用「格式化选择器」设为货币（¥#,0.00）或百分比（0.0%），并填写「显示文件夹」（支持多级路径如 Revenue\\KPIs）。',
          '一键生成时间智能：右键任意核心度量值（如 Net Sales）→「时间智能向导...」，勾选 YTD / MTD / QTD / 去年同期 PY / 同比 YoY / 同比增长率 YoY% / 环比 MoM / 环比增长率 MoM% / 滚动 12 月 MAT，一键批量生成标准度量值，或直接生成「时间智能计算组（Calculation Group）」复用于全模型所有度量值！',
        ],
        code: `-- 示例：核心净销售额度量值
Net Sales =
SUMX(
    'FactSales',
    'FactSales'[Quantity] * 'FactSales'[UnitPrice] - 'FactSales'[DiscountAmount]
)`,
        action: { label: '打开时间智能向导', target: 'time-intel' },
      },
      {
        stepBadge: '第 6 步',
        heading: '按需配置存储模式（Import 内存缓存 vs DirectQuery 实时直连）',
        bullets: [
          '单表切换：选中表后在右侧「存储与查询模式」下拉切换，或在左侧表节点右键 →「切换存储模式」一键更改；多表支持 Ctrl 多选批量切换。',
          '视觉识别：DirectQuery 表会显示橙色 DQ 徽章，Dual 表显示紫色 Dual 徽章，Direct Lake 表显示青色 DL 徽章。',
          '本地 SSAS 重要规则：本机 SSAS (On-Premises) 不支持同库混用 Import 与 DirectQuery；请选中左侧最顶端「模型根节点」，在右侧点击「全表设为 Import」或「全表设为 DirectQuery」一键统一。Power BI / Fabric 语义模型则支持同模型混用（复合模型 + Dual 维度表）。',
        ],
      },
      {
        stepBadge: '第 7 步',
        heading: '最佳实践审查（BPA 一键修复）与性能自检',
        bullets: [
          '展开底部「最佳实践」面板，查看模型是否存在格式缺失、外键未隐藏、未关闭数值列默认汇总、DAX 除法未用 DIVIDE() 等规范问题。',
          '点击面板右上角绿色「一键修复全部」，可将支持自动修复的规则一次性批量修正（纳入单个 Ctrl+Z 撤销事务）。',
          '切换到「性能」标签运行本地 DAX 性能优化器，查看 0–100 健康评分与一键改写建议；复杂度量值可切到「调试」标签逐节点步进排错。',
        ],
        action: { label: '打开 DAX 性能优化器', target: 'optimizer' },
      },
      {
        stepBadge: '第 8 步',
        heading: '部署到 SSAS / Power BI、透视验收与保存 TMDL',
        bullets: [
          '首次发布模型：点击顶部绿色「部署」按钮，填写目标服务器（如 localhost）与数据库名；Import 模式建议勾选「部署成功后立即执行全量刷新 (Refresh Full)」，DirectQuery 模式可取消刷新直接实时查数！',
          '数据业务验收：① 切到「透视表（VTable）」，直接把维度字段拖入「行 / 列」、度量值拖入「值」，实时交互式交叉分析并导出 Excel (.xlsx)；② 切到「查询」标签或右键表 →「预览表数据 (DAX 查询)」验证明细数据。',
          '日常增量迭代：已连上 SSAS / Power BI 服务器后，后续新增度量值/改公式/改关系无需重新部署，直接点顶部「保存 (Ctrl+S)」即可直接增量保存进当前服务器模型且保留内存数据！若检测到同事修改过线上版本或兼容级别不一致，系统会自动弹出版本冲突保护提示。',
          '版本存档：点击顶部「另存为 (Ctrl+Shift+S)」可随时将线上或本地模型另存为 Git 友好的 TMDL 文件夹或 model.bim 文件（若本身是打开的本地文件，点「保存」会直接覆盖回原路径）。',
        ],
        action: { label: '打开部署向导', target: 'deploy' },
      },
    ],
  },
  {
    id: 'quickstart',
    icon: 'rocket',
    title: '界面布局与核心操作',
    subtitle: '快速认识 TabularStudio 四大工作区、显示文件夹树、多选批量编辑与拖拽自定义布局。',
    jumpTarget: 'editor',
    jumpLabel: '回到主编辑器',
    blocks: [
      {
        heading: '界面四大区域一览',
        bullets: [
          '左侧「TOM 浏览器」：树形管理表、显示文件夹、度量值、计算组/计算项、列、层次结构、分区、关系、自定义函数（DAX UDF）、共享表达式（M）、数据源、安全角色（RLS/OLS）、透视与多语言翻译。',
          '中央「多功能工作区」：涵盖 11 个专业视图（DAX/M 编辑器、关系图、DAX 调试器、VTable 透视表、C# 脚本、性能优化、DAX 查询、批量脚本、透视/翻译、函数包/语义桥接、建模工作室）。',
          '底部「诊断与分析面板」：最佳实践审查（BPA + 一键修复全部）、全模型消息诊断、DAX 依赖树、VertiPaq 内存占用估算及 Git 变更提交。',
          '右侧「属性 / AI 对话 / MCP 与治理」：12 类对象分组属性面板、批量多选属性编辑器、内置/云端 AI 建模助手与 MCP 2025-03-26 能力目录。',
        ],
        tip: '所有面板分隔线支持鼠标拖拽调整宽高（自动记忆），双击分隔线可一键恢复默认尺寸；点击侧边栏搜索框右侧文件夹图标可随时切换「显示文件夹嵌套树」视图！',
      },
      {
        heading: 'Ctrl / Shift 多选与批量属性编辑',
        bullets: [
          '在左侧 TOM 浏览器中按住 Ctrl 点选多个对象，或按住 Shift 连选一个区间，右侧属性面板将自动切换为「批量属性编辑」模式。',
          '支持一键批量修改：显示文件夹（支持多级路径）、批量隐藏/显示、批量格式字符串、列默认汇总（SummarizeBy）、数据类别、编码提示、MDX 可用性、多表批量存储模式及批量删除。',
          '多选对象后右键同样支持批量菜单与针对选中对象批量执行宏！',
        ],
      },
    ],
  },
  {
    id: 'tom-context',
    icon: 'tree',
    title: '对象建模、右键菜单与关系图',
    subtitle: '全覆盖 TOM 对象右键快捷创建、数据源导入视图，以及可自由拖拽的星型关系图。',
    jumpTarget: 'diagram',
    jumpLabel: '打开星型关系图',
    blocks: [
      {
        heading: '全对象右键上下文菜单',
        paragraphs: ['在 TOM 浏览器任意节点右键，自动选中对象并弹出专属菜单（全程自定义弹窗，无浏览器原生弹窗）：'],
        bullets: [
          '模型根节点：新建表、新建计算组、新建关系、新建 DAX UDF、时间智能计算组向导、性能优化器、批量重命名、导出 model.bim / TMSL。',
          '表节点：新建度量值/数据列/计算列/层次结构/分区/关系、切换存储模式（Import/DirectQuery/Dual/DirectLake）、预览表数据、单表在线刷新（Full/DataOnly/Calculate）、全表度量值脚本、在关系图查看、显隐/F2 重命名/删除。',
          '度量值节点：打开编辑、时间智能向导（YTD/同比/环比）、DAX 调试器、离线格式化、询问 AI 优化、复制引用/表达式、右键运行宏。',
          '数据源节点：测试连接、导入表或视图（自动带入连接信息浏览源库）、显隐与删除；选中后在右侧可直接编辑连接字符串、提供程序与身份模拟模式。',
          '关系 / 共享表达式 / 层次结构 / 分区 / 计算项：均支持右键新建、启停、切换单双向筛选、编辑与删除。',
        ],
      },
      {
        heading: '可视化关系图（自由拖拽 & 精准连线）',
        bullets: [
          '每张表卡片均可自由鼠标拖动，坐标按模型自动保存到本地；点击「自动排列星型布局」可按事实表居中、维度表分列两侧重新排布。',
          '所有列左右两侧均提供连接点，连线会自动选取两表最近一侧正交平滑连接，并在端点明确绘制 1 → *（单向）或 1 ↔ *（双向）箭头。',
          '点击连线可选中并在右侧修改基数与筛选方向；右键连线、表卡片或空白画布均可直接新建/切换/删除关系。',
        ],
        action: { label: '直接新建一条关系', target: 'create-rel' },
      },
    ],
  },
  {
    id: 'dax-editor',
    icon: 'code',
    title: 'DAX / M 编辑器与时间智能',
    subtitle: 'Monaco 高亮编辑、15 项快速重构、离线格式化、18 种格式预设与时间智能向导。',
    jumpTarget: 'editor',
    jumpLabel: '打开 DAX / M 编辑器',
    blocks: [
      {
        heading: 'Monaco 专业编辑器与快捷键',
        bullets: [
          '内置完整 DAX 词法与语义分析，实时标记未解析表/列/度量值引用、未使用 VAR、IFERROR 性能隐患及原生除法 / 风险。',
          '在编辑器内按 Ctrl+S 直接将当前公式应用到模型（已连接服务器时外层 Ctrl+S 可直接增量同步元数据），按 Ctrl+Shift+F 一键离线格式化 DAX。',
          '选中分区（SQL/M）或共享表达式（M）时，自动切换为对应 SQL / Power Query M 语法模式。',
        ],
      },
      {
        heading: '时间智能向导（YTD / MTD / QTD / 同比 / 环比）',
        bullets: [
          '支持两种生成模式：① 批量生成时间智能度量值（为指定基础度量值按需勾选生成 YTD/MTD/QTD/PY/YoY/YoY%/PM/MoM/MoM%/MAT 等，并自动归入显示文件夹与设置百分比格式）；② 一键生成「时间智能计算组（Calculation Group）」，通过 SELECTEDMEASURE() 复用于模型中任意度量值！',
          '自动探测模型中标记为日期表（DataCategory = Time）的日期列，也支持手动切换目标日期表与日期列。',
        ],
        action: { label: '打开时间智能向导', target: 'time-intel' },
      },
    ],
  },
  {
    id: 'storage-deploy',
    icon: 'database',
    title: '存储模式、部署与版本冲突保护',
    subtitle: '深入理解 Import 缓存与 DirectQuery 直连、增量元数据同步及多用户并发版本冲突防护。',
    jumpTarget: 'deploy',
    jumpLabel: '打开部署向导',
    blocks: [
      {
        heading: '四大存储模式对比与适用场景',
        bullets: [
          'Import（导入缓存 · 默认）：数据压缩加载到 VertiPaq 内存中，查询速度最快，支持全部 DAX 特性，源数据更新后需要执行 Refresh 刷新。',
          'DirectQuery（直连查询 · 橙色 DQ 徽章）：不缓存数据到内存，每次 DAX 查询实时翻译为 SQL 透传至源数据库，零内存占用、数据实时最新、无需刷新。',
          'Dual（混合双模式 · 紫色 Dual 徽章）：Power BI / Fabric 复合模型专用，维度表设为 Dual 后既能极速服务 Import 查询，也能随 DirectQuery 事实表下推 SQL JOIN。',
          'Direct Lake（青色 DL 徽章）：Fabric OneLake 湖仓直读模式，直接按需加载 Delta Parquet 列数据。',
        ],
        tip: '注意：本地 SSAS（On-Premises）引擎不支持同库混用 Import 与 DirectQuery/Dual，必须整库统一（可在模型根节点一键「全表设为 Import / DirectQuery」）；Power BI / Fabric 支持同模型自由混用。',
      },
      {
        heading: '「部署」、「保存 (Ctrl+S)」与「另存为」的区别',
        bullets: [
          '部署（Deploy / CreateOrReplace）：适用于首次将新模型发布到 SSAS / Power BI，或整库重建；支持勾选是否覆盖数据源/分区/角色，以及是否部署后立即执行 Refresh Full。',
          '保存（Smart Save / Ctrl+S）：智能感知当前模型来源 —— ① 若是直接打开的 SSAS / Power BI 在线模型，点「保存」会直接增量保存回服务器数据库（保留已加载数据，不弹文件框）；② 若是打开的本地 .bim / TMDL 文件，直接保存回原路径；③ 若是尚未落盘的新建空白模型，则引导选择首次保存路径。',
          '另存为（Save As / Ctrl+Shift+S）：随时将当前模型（无论来自 SSAS 还是本地）另存为新的 TMDL 文件夹或 model.bim 文件。',
        ],
      },
      {
        heading: '服务器版本冲突与兼容级别保护',
        bullets: [
          '每次向服务器执行「保存」或「部署」前，系统都会自动比对服务器数据库的实时修改时间戳（LastUpdate / LastSchemaUpdate）与兼容级别（CompatibilityLevel）。',
          '若检测到① 同事已在线上修改过该库（本地基线过期），或② 本地兼容级别低于线上版本，将自动拦截并弹出「服务器版本冲突检测」弹窗，支持一键「从服务器重新加载最新版本」或确认风险后「强制覆盖保存」。',
        ],
      },
    ],
  },
  {
    id: 'debugger-pivot',
    icon: 'bug',
    title: 'DAX 调试器与 VTable 透视表',
    subtitle: '逐节点单步拆解度量值上下文，并用 VisActor VTable 拖拽式透视表实时验证业务结果。',
    jumpTarget: 'pivot',
    jumpLabel: '打开 VTable 透视表',
    blocks: [
      {
        heading: 'VTable 拖拽式多维透视表',
        bullets: [
          '切换到「透视表」标签，左侧展示模型全部表的维度列与度量值（支持搜索过滤）。',
          '直接用鼠标将维度字段拖入「行（Rows）」或「列（Columns）」槽位，将度量值拖入「值（Values）」槽位，自动生成 SUMMARIZECOLUMNS 查询并由高性能 Canvas VTable 渲染交叉透视与汇总行。',
          '支持数据条、热力色阶、一键查看底层生成的 DAX 代码，以及导出标准 Excel (.xlsx) / CSV 文件。',
        ],
      },
      {
        heading: 'DAX 单步调试器',
        bullets: [
          '右键任意度量值 →「在 DAX 调试器中单步调试」，自动构建 VAR / CALCULATE 表达式求值树。',
          '支持步入（Step Into）、步过（Step Over）、动态勾选/添加筛选上下文与监视表达式，直观定位公式逻辑偏差。',
        ],
        action: { label: '打开 DAX 调试器', target: 'debugger' },
      },
    ],
  },
  {
    id: 'bpa-optimizer',
    icon: 'gauge',
    title: 'BPA 审查、性能优化与脚本宏',
    subtitle: '自动化治理模型质量、优化 DAX 执行效率，并用 Roslyn C# 脚本批量改造模型。',
    jumpTarget: 'scripting',
    jumpLabel: '打开 C# 脚本工作区',
    blocks: [
      {
        heading: '最佳实践审查 (BPA) 与 DAX 性能优化',
        bullets: [
          '底部「最佳实践」内置 19 条行业规则，点击条目自动定位对象，支持单条「一键修复」与顶部「一键修复全部」。',
          '「性能」标签给出 0–100 健康评分并自动识别高危 DAX 性能反模式（重复 CALCULATE、空值转 0 膨胀矩阵、事实表直设 RLS 等），支持一键改写。',
          '底部「VertiPaq」展示表内存占比，在「工作室」还可导出明文 .vpax 或脱敏混淆 .ovpax 分享诊断。',
        ],
      },
      {
        heading: 'Roslyn C# 脚本引擎与宏库',
        bullets: [
          '支持与 Tabular Editor 兼容的 Model、Selected、FormatDax()、AnalyzeBpa()、Output()、Info() 等全局 API，每次执行包裹在单一 Ctrl+Z 原子撤销事务内。',
          '保存为宏后，不仅可在脚本工作区一键触发，还可直接在 TOM 浏览器对任意表/列/度量值右键 →「运行宏」执行！',
        ],
        code: `// 示例：批量隐藏所有名称以 Key 结尾的列并关闭默认汇总
int n = 0;
foreach (var c in Model.AllColumns.Where(x => x.Name.EndsWith("Key")))
{
    c.IsHidden = true;
    c.SummarizeBy = SummarizeBy.None;
    n++;
}
Info($"已标准化处理 {n} 个键列。");`,
      },
    ],
  },
  {
    id: 'ai-mcp-shortcuts',
    icon: 'bot',
    title: 'AI 助手、MCP 协议与快捷键',
    subtitle: '通过内置 AI 对话或外部 AI 编程工具（Claude Code / Cursor / VS Code）直接协同建模。',
    jumpTarget: 'mcp',
    jumpLabel: '打开 MCP 能力目录',
    blocks: [
      {
        heading: '内置 AI 助手与云端 LLM 接入',
        bullets: [
          '零密钥开箱可用：内置本地语义助手可直接执行模型概览、BPA 审查、DAX 性能优化、VertiPaq 分析与批量格式化。',
          '填入 OpenAI / Claude / Azure OpenAI 或兼容接口 API Key 后，即可用自然语言直接创建度量值、建立关系、审查模型或编写 C# 脚本。',
        ],
      },
      {
        heading: 'MCP 2025-03-26 服务端（55 个建模工具 + 自动同步 UI）',
        bullets: [
          '本地 Streamable HTTP 端点位于 /mcp，暴露 55 个结构化建模工具（含新建表/列/度量值/关系/计算组/时间智能、导入 SQL 表、切换存储模式、BPA 修复、部署与刷新）、7 个实时只读资源与 4 套引导提示词。',
          '右侧「MCP 与治理」面板支持一键复制 Claude Code / Cursor / VS Code / Codex 接入配置，并可实时浏览所有工具参数说明与权限开关。',
          '当外部 AI 智能体通过 MCP 修改当前模型时，IDE 前端每 2.5 秒自动感知版本变更并实时刷新界面，无需手动重刷！',
        ],
        action: { label: '打开 AI 助手对话', target: 'ai' },
      },
    ],
    shortcuts: [
      { keys: 'F1', action: '随时打开 / 关闭帮助中心' },
      { keys: 'F2', action: '快速重命名当前选中的模型对象' },
      { keys: 'Ctrl + S', action: '智能保存：编辑器内应用公式；主界面中 SSAS 在线模型直接保存回服务器、本地文件直接保存回原路径' },
      { keys: 'Ctrl + Shift + S', action: '另存为本地 .bim 文件或 TMDL 文件夹' },
      { keys: 'Ctrl + Shift + F', action: '在 DAX 编辑器中一键离线格式化代码' },
      { keys: 'Ctrl + Z / Ctrl + Y', action: '原子撤销 / 重做（支持脚本与批量修改整笔回滚）' },
      { keys: 'Ctrl + 点击 / Shift + 点击', action: '在 TOM 浏览器多选对象并进入批量属性编辑模式' },
      { keys: '鼠标右键（树节点 / 关系图）', action: '呼出专属上下文快捷菜单与宏菜单' },
      { keys: '拖拽 / 双击面板分隔线', action: '自由调节侧栏与底栏宽高，双击一键恢复默认尺寸' },
      { keys: 'Esc', action: '关闭当前弹窗或右键菜单' },
    ],
  },
];

const HELP_EN: HelpChapter[] = [
  {
    id: 'zero-to-model',
    icon: 'compass',
    title: 'Build a Model from Scratch',
    subtitle: 'Complete 8-step hands-on guide: blank model, SQL import, star-schema relationships, DAX & Time Intelligence, Storage Modes, Deploy & VTable Pivot.',
    jumpTarget: 'new-model',
    jumpLabel: 'Create New Model Now',
    blocks: [
      {
        stepBadge: 'STEP 1',
        heading: 'Create a Blank Semantic Model',
        paragraphs: [
          'Click "New" in the top bar to configure your model foundation:',
        ],
        bullets: [
          'Model & Database Name: e.g. Retail_Analytics (used as the SSAS database name on deployment).',
          'Compatibility Level: choose 1500 (SSAS 2019), 1600 (SSAS 2022/2025 recommended), or 1604 / 1702 (Power BI / Fabric with DAX UDFs).',
          'Default Storage Mode: choose Import for fastest VertiPaq caching, or DirectQuery for live SQL pass-through.',
          'Keep "Open Import Tables wizard immediately" checked to jump straight into Step 2.',
        ],
        tip: 'Want to explore first? Click "Sample" in the top bar anytime to load the built-in Contoso model.',
        action: { label: 'Open New Model Wizard', target: 'new-model' },
      },
      {
        stepBadge: 'STEP 2',
        heading: 'Connect a Database & Import Tables / Views',
        paragraphs: [
          'In "Connect → Data Connector Plugins", import your fact tables, dimension tables, or SQL views:',
        ],
        bullets: [
          'Pick a connector (SQL Server, Azure SQL, Fabric OneLake, Databricks, Snowflake, Oracle, ODBC), enter server/database/credentials, and click "Test Connection".',
          'Click "Browse Tables" to inspect all tables and views with exact column metadata.',
          'Check the tables/views you need, pick the target "Storage Mode" (Import / DirectQuery / Dual) right beneath the list, and click "Import Selected Tables".',
        ],
        tip: 'Need more tables later? Right-click any Data Source in TOM Explorer → "Import Tables / Views..." to browse immediately with saved connection settings.',
        action: { label: 'Open Import Wizard', target: 'connect-import' },
      },
      {
        stepBadge: 'STEP 3',
        heading: 'Configure Table, Column & Date Table Properties',
        bullets: [
          'Mark Date Table: select your Date table (e.g. DimDate) and click "Mark as Date Table (DataCategory = Time)" in the right Properties inspector.',
          'Hide Foreign Keys & Disable Summarization: Ctrl+Click key columns (DateKey, ProductKey, CustomerKey) to open Batch Properties, click "Hide All", and set Summarize By = None.',
          'Configure Sort By Column & Formatting: select MonthName → set Sort By Column = MonthNumber; use the Format String Picker (18 presets + live preview) and structured dropdowns for Data Type & Data Category.',
        ],
      },
      {
        stepBadge: 'STEP 4',
        heading: 'Wire Star-Schema Relationships in Diagram View',
        bullets: [
          'Open the "Diagram" tab. Drag table cards freely (positions persist automatically per model) or click "Auto-Layout Star Schema".',
          'Create relationships by dragging from any column handle (left or right side) to the target key column, or right-click a table/column/canvas → "New Relationship...".',
          'Edges automatically route cleanly along the nearest orthogonal side with clear 1 → * (single) or 1 ↔ * (bi-directional) arrows.',
        ],
        action: { label: 'Open Star-Schema Diagram', target: 'diagram' },
      },
      {
        stepBadge: 'STEP 5',
        heading: 'Author Measures & Generate Time Intelligence (YTD / YoY / MoM)',
        bullets: [
          'Right-click any numeric column → "Create SUM() Measure", or right-click a table → "New Measure...".',
          'Edit DAX in Monaco with Ctrl+Shift+F (offline format) and Ctrl+S (save); organize measures into nested Display Folders (e.g. Revenue\\KPIs).',
          'Right-click any base measure → "Time Intelligence Wizard..." to batch-generate YTD, MTD, QTD, PY, YoY, YoY%, MoM, MoM%, and MAT measures — or create a reusable Time Intelligence Calculation Group!',
        ],
        code: `-- Example: Core Net Sales Measure
Net Sales =
SUMX(
    'FactSales',
    'FactSales'[Quantity] * 'FactSales'[UnitPrice] - 'FactSales'[DiscountAmount]
)`,
        action: { label: 'Open Time Intelligence Wizard', target: 'time-intel' },
      },
      {
        stepBadge: 'STEP 6',
        heading: 'Configure Storage Mode (Import vs DirectQuery vs Dual)',
        bullets: [
          'Switch any table via the right Properties "Storage Mode" dropdown, table right-click → "Storage Mode", or Ctrl-select multiple tables for batch switching.',
          'Visual badges: orange DQ (DirectQuery), purple Dual, cyan DL (Direct Lake) appear in both TOM Explorer and Diagram View.',
          'On-Premises SSAS rule: local SSAS requires all tables in a database to share Import or DirectQuery (use the 1-click "All Tables Import" / "All Tables DQ" buttons on the Model root). Power BI / Fabric supports mixed Composite Models.',
        ],
      },
      {
        stepBadge: 'STEP 7',
        heading: 'Audit with BPA Auto-Fix & DAX Performance Optimizer',
        bullets: [
          'Review findings in the bottom Best Practice Analyzer (BPA) tab and click "Fix All" to auto-remediate eligible rules in a single Undoable transaction.',
          'Open the "Optimize" tab for a 0–100 model health score and one-click DAX rewrites; step through complex measures in the "Debugger" tab.',
        ],
        action: { label: 'Open DAX Optimizer', target: 'optimizer' },
      },
      {
        stepBadge: 'STEP 8',
        heading: 'Deploy, Validate in VTable Pivot & Save to TMDL',
        bullets: [
          'First publish: click green "Deploy", enter your server (e.g. localhost) and database name. Keep "Refresh Full" checked for Import models (uncheck for DirectQuery to query live SQL immediately with zero refresh!).',
          'Validate live data: switch to "Pivot" (VisActor VTable), drag dimensions to Rows/Columns and measures to Values to slice live SSAS data and export Excel (.xlsx), or right-click any table → "Preview Data (DAX Query)".',
          'Fast incremental edits: once connected to SSAS / Power BI, simply click "Save (Ctrl+S)" to save metadata changes straight back into the live server model while preserving loaded VertiPaq data — protected by automatic server version & CompatibilityLevel conflict detection.',
          'Version control: click "Save As (Ctrl+Shift+S)" anytime to save a copy as a Git-friendly TMDL folder or model.bim (local files opened from disk also save straight back to their original path on Ctrl+S).',
        ],
        action: { label: 'Open Deploy Wizard', target: 'deploy' },
      },
    ],
  },
  {
    id: 'quickstart',
    icon: 'rocket',
    title: 'Workspace Layout & Multi-Select',
    subtitle: 'Overview of the 4 IDE regions, Display Folder grouping, batch editing, and resizable panes.',
    jumpTarget: 'editor',
    jumpLabel: 'Back to Editor',
    blocks: [
      {
        heading: 'Four IDE Regions',
        bullets: [
          'Left — TOM Explorer: Full tree of Tables, nested Display Folders, Measures, Calculation Groups, Columns, Hierarchies, Partitions, Relationships, UDFs, Named Expressions, Data Sources, Roles, Perspectives, and Cultures.',
          'Center — 11 Workbench Tabs: DAX/M Editor, Diagram, DAX Debugger, VTable Pivot, C# Scripting, Optimizer, DAX Query, Batch Script, Views/Translations, DaxLib/Bridge, and Operations Studio.',
          'Bottom — Diagnostics Dock: BPA (with Fix All), DAX Diagnostics, Dependency Explorer, VertiPaq Stats, and Git.',
          'Right — Inspector, AI & MCP: 12-type grouped Properties Inspector, Batch Properties Editor, AI Chat, and MCP 2025-03-26 Capability Catalog.',
        ],
        tip: 'Drag any splitter bar to resize panes (saved automatically); double-click any splitter to reset defaults. Toggle Display Folder tree grouping with the folder icon next to the Explorer filter.',
      },
      {
        heading: 'Ctrl / Shift Multi-Select Batch Editing',
        bullets: [
          'Use Ctrl+Click or Shift+Click in TOM Explorer to select multiple tables, columns, or measures and edit Display Folder, Hidden state, Format String, SummarizeBy, Data Category, Encoding Hint, MDX availability, or Table Storage Mode in bulk.',
        ],
      },
    ],
  },
  {
    id: 'tom-context',
    icon: 'tree',
    title: 'TOM Explorer, Context Menus & Diagram',
    subtitle: 'Zero-prompt creation modals, full right-click actions, and interactive star-schema modeling.',
    jumpTarget: 'diagram',
    jumpLabel: 'Open Diagram',
    blocks: [
      {
        heading: 'Rich Right-Click Context Menus',
        bullets: [
          'Model Root: Create Table, Calculation Group, Relationship, DAX UDF, Time Intelligence Calc Group, Optimizer, Batch Rename, Export.',
          'Tables: Create Measure / Column / Calculated Column / Hierarchy / Partition / Relationship, Switch Storage Mode, Preview Data, Live SSAS Table Refresh (Full/DataOnly/Calculate), Script Measures, Rename (F2), Delete.',
          'Data Sources: Test Connection, Import Tables / Views (auto-browsing with saved credentials), and full inline property editing.',
          'Measures & Columns: Time Intelligence Wizard, DAX Debugger, Format DAX, Ask AI, Create SUM() Measure, Disable SummarizeBy, Run Macros.',
        ],
      },
      {
        heading: 'Interactive Star-Schema Diagram',
        bullets: [
          'Smooth node dragging with persistent localStorage layout, bi-sided column handles with automatic nearest-side orthogonal routing, exact 1 → * / 1 ↔ * cardinality arrows, and right-click edge/table/canvas menus.',
        ],
        action: { label: 'Create Relationship', target: 'create-rel' },
      },
    ],
  },
  {
    id: 'dax-editor',
    icon: 'code',
    title: 'DAX / M Editor & Time Intelligence',
    subtitle: 'Monaco diagnostics, 15 Quick Refactorings, Format String Picker, and Time Intelligence Wizard.',
    jumpTarget: 'editor',
    jumpLabel: 'Open Editor',
    blocks: [
      {
        heading: 'Live Semantics, Formatting & Shortcuts',
        bullets: [
          'Real-time DAX semantic diagnostics with inline Monaco squiggles, 15 one-click Quick Refactorings, offline DAX formatter (Ctrl+Shift+F), and instant save (Ctrl+S).',
          'Structured Format String Picker offers 18 currency/number/percent/date presets with live sample value preview.',
        ],
      },
      {
        heading: 'Time Intelligence Wizard',
        bullets: [
          'Generate YTD, MTD, QTD, PY, YoY, YoY%, MoM, MoM%, and MAT either as batch measures on selected base measures or as a model-wide Calculation Group using SELECTEDMEASURE().',
        ],
        action: { label: 'Open Time Intelligence Wizard', target: 'time-intel' },
      },
    ],
  },
  {
    id: 'storage-deploy',
    icon: 'database',
    title: 'Storage Modes, Sync & Version Safety',
    subtitle: 'Import vs DirectQuery vs Dual, incremental TOM metadata sync, and server conflict detection.',
    jumpTarget: 'deploy',
    jumpLabel: 'Open Deploy Wizard',
    blocks: [
      {
        heading: 'Import, DirectQuery, Dual & Direct Lake',
        bullets: [
          'Import: In-memory VertiPaq cache — fastest analytical queries, requires Refresh to pull new source data.',
          'DirectQuery (orange DQ badge): Live SQL pass-through with zero memory cache and zero refresh needed.',
          'Dual (purple Dual badge) & Direct Lake (cyan DL badge): Supported in Power BI / Fabric Composite & Lakehouse models.',
        ],
        tip: 'On-Premises SSAS does not support mixed Import + DirectQuery in one database. Use "All Tables Import" or "All Tables DQ" on the Model root when targeting local SSAS.',
      },
      {
        heading: 'Deploy vs Smart Save (Ctrl+S) vs Save As',
        bullets: [
          'Deploy publishes a full database (with optional Refresh Full). Smart Save (Ctrl+S) saves live SSAS models directly back into the server database without prompting for a file path, saves opened local .bim/TMDL files back in place, and prompts only for brand-new unsaved models.',
          'Use "Save As (Ctrl+Shift+S)" anytime to write a copy to a new TMDL folder or .bim file.',
          'Before overwriting a server database, TabularStudio checks server LastUpdate timestamps and CompatibilityLevel, popping up a conflict guard dialog if a colleague updated the server or CompatibilityLevel mismatches.',
        ],
      },
    ],
  },
  {
    id: 'debugger-pivot',
    icon: 'bug',
    title: 'DAX Debugger & VTable Pivot Grid',
    subtitle: 'Interactive drag-and-drop VisActor VTable pivot analysis and step-by-step DAX debugging.',
    jumpTarget: 'pivot',
    jumpLabel: 'Open VTable Pivot',
    blocks: [
      {
        heading: 'Drag-and-Drop VTable Pivot Grid',
        bullets: [
          'Drag dimension columns into Rows or Columns and measures into Values to query live SSAS data via auto-generated SUMMARIZECOLUMNS, with Data Bars, Heat Map, and Excel (.xlsx) / CSV export.',
        ],
      },
      {
        heading: 'DAX Step Debugger',
        bullets: [
          'Step into VAR and CALCULATE nodes, toggle live filter context overrides, and inspect ad-hoc Watch expressions.',
        ],
        action: { label: 'Open DAX Debugger', target: 'debugger' },
      },
    ],
  },
  {
    id: 'bpa-optimizer',
    icon: 'gauge',
    title: 'BPA, Optimizer & C# Scripts / Macros',
    subtitle: 'Automated quality governance, VertiPaq diagnostics, and Roslyn C# bulk scripting.',
    jumpTarget: 'scripting',
    jumpLabel: 'Open C# Scripting',
    blocks: [
      {
        heading: 'BPA Fix-All, DAX Optimizer & Obfuscated VPAX',
        bullets: [
          'Evaluate 19 BPA rules with one-click Fix All, run the 0–100 DAX Performance Optimizer, inspect VertiPaq memory shares, and export .vpax or obfuscated .ovpax snapshots.',
        ],
      },
      {
        heading: 'Roslyn C# Scripting & Context Macros',
        bullets: [
          'Write Tabular Editor-compatible C# scripts using Model, Selected, FormatDax(), AnalyzeBpa(), and Output() inside atomic Ctrl+Z transactions, and save reusable macros callable directly from TOM Explorer right-click menus.',
        ],
      },
    ],
  },
  {
    id: 'ai-mcp-shortcuts',
    icon: 'bot',
    title: 'AI Assistant, MCP 2025-03-26 & Shortcuts',
    subtitle: 'Built-in AI modeling assistant, 55-tool MCP server for external coding agents, and shortcuts.',
    jumpTarget: 'mcp',
    jumpLabel: 'Open MCP Catalog',
    blocks: [
      {
        heading: 'Built-In AI & Cloud LLM Providers',
        bullets: [
          'Works out-of-the-box with zero API key for Model Overview, BPA Audit, DAX Optimization, VertiPaq stats, and formatting; connect OpenAI, Claude, or Azure OpenAI for free-form AI modeling.',
        ],
      },
      {
        heading: 'MCP 2025-03-26 Server (55 Tools + Live Auto-Sync)',
        bullets: [
          'Streamable HTTP /mcp endpoint exposes 55 typed modeling tools, 7 live resources, and 4 workflow prompts with 1-click config copy for Claude Code, Cursor, VS Code, and Codex. External MCP edits auto-sync into the IDE every 2.5s.',
        ],
        action: { label: 'Open AI Chat', target: 'ai' },
      },
    ],
    shortcuts: [
      { keys: 'F1', action: 'Toggle Help Center anytime' },
      { keys: 'F2', action: 'Rename the currently selected model object' },
      { keys: 'Ctrl + S', action: 'Smart Save: saves expression in editor; saves directly to live SSAS model or existing local file path' },
      { keys: 'Ctrl + Shift + S', action: 'Save As local .bim file or TMDL folder' },
      { keys: 'Ctrl + Shift + F', action: 'Offline format DAX in the expression editor' },
      { keys: 'Ctrl + Z / Ctrl + Y', action: 'Atomic Undo / Redo across single and bulk operations' },
      { keys: 'Ctrl + Click / Shift + Click', action: 'Multi-select objects in TOM Explorer for Batch Properties' },
      { keys: 'Right-Click (Tree / Diagram)', action: 'Open context menu & macro actions' },
      { keys: 'Drag / Double-Click Splitter', action: 'Resize panes smoothly or double-click to reset' },
      { keys: 'Esc', action: 'Close active dialog or context menu' },
    ],
  },
];

export function getHelpChapters(locale: Locale): HelpChapter[] {
  return locale === 'zh-CN' ? HELP_ZH : HELP_EN;
}
