# Changelog / 更新日志

## [v1.1.0] - 2026-12-18

### 新增特性 / New Features

- **GitHub Releases 自动发现与绿色免安装一键自更新**：
  - 启动后静默检测 `GitHub Releases` 新版本（内网/离线静默跳过不弹窗，支持手动检查、开关自动检查与切换 Pre-release 预发布通道）。
  - 发现新版本时，顶部栏与底部状态栏高亮提醒；软件更新弹窗完整展示版本变更、安装包大小、GitHub Release 更新日志与实时流式下载进度条（支持中途取消）。
  - 强制执行 **SHA256 完整性校验**，校验不通过自动清理损坏包；校验通过后解压至当前程序目录 `<AppDir>\.update\`。
- **独立轻量升级程序 `TabularStudio.Updater.exe`（~37 KB）**：
  - 基于 Windows 原生 `.NET Framework 4.8` 构建，免 PowerShell（不受企业组策略限制）、零 `.NET 10` 文件锁冲突。
  - 从 `.update\runner\` 隔离副本运行，弹出深色原生进度窗口，等待主程序退出 → 清理过期 `wwwroot\assets` → 逐文件重试覆盖 `TabularStudio.exe`、全部 `.NET 10` 运行时、前端资源与升级程序自身（任一异常自动备份回滚）→ 自动重启新版并由新版清理 `.update\` 临时目录。
  - 桌面端 WebView2 同步支持外部 GitHub 链接自动通过系统默认浏览器打开。
- **测试覆盖**：新增 SemVer 版本对比、多行 `SHA256SUMS.txt` 解析及真实拉起 `TabularStudio.Updater.exe` 原地覆盖的端到端集成测试，自动化测试扩展至 **24 项全部通过**。

## [v1.0.1] - 2026-12-18

### Bug 修复与体验优化 / Bug Fixes & Improvements

- **禁止重复导入已有表和视图**：修复数据源导入向导允许重复勾选并再次导入已有表/视图的问题。
  - 新增统一分区溯源检测（`SourceImportMatcher`），同时识别**直接同名表**与**导入后重命名的表/视图**（解析 SQL `Query` 主 `FROM`、Power Query `M` 与 `Entity` 分区，不误判 `JOIN` 关联表并支持跨库隔离）。
  - 导入弹窗中已存在的表/视图自动禁用复选框并标注 **`已导入（不可重复）`** 或 **`已导入 → <模型表名>`**；新增 **`共 X 项 · 可导入 Y · 已导入 Z`** 统计栏、**`仅看未导入`** 筛选开关、**`全选可导入`** 与 **`清空`** 快捷按钮。
  - 后端 REST API（`/api/connect/plugins/{providerId}/import-tables`、`/api/model/table`）与 MCP `import_tables_from_source` 同步加入防重硬拦截，重复提交直接返回 HTTP 400 提示且不产生无效撤销记录。
- **测试覆盖**：新增 `SourceImportMatcher` 单元测试（覆盖直接重名、重命名 SQL/M 分区溯源、`JOIN` 豁免与跨库隔离），自动化测试扩展至 **22 项全部通过**。

## [v1.0.0] - 2026-12-18

首个正式发行版本，提供完整的 SSAS / Power BI / Fabric 语义模型开发、可视化建模、DAX 工程化工具链与 AI / MCP 能力。

### 核心亮点 / Highlights

- **完整 TOM 建模与批量编辑**：支持表、数据列/计算列、度量值、KPI、层次结构、计算组/计算项、分区、多日历、关系、DAX UDF、M 共享表达式、数据源、RLS/OLS 角色、透视与翻译；支持嵌套 `DisplayFolder` 树、多选批量编辑、`Ctrl+Z / Ctrl+Y` 原子撤销重做、18 种格式字符串预设实时预览。
- **远程 SSAS Windows 账号密码登录**：支持 4 种连接认证模式——本机 Windows 集成认证、**Windows 账号密码登录（Win32 NetOnly / NTLM 跨机远程 TCP 2383）**、HTTP `msmdpump.dll` / Power BI / AAS 账号密码连接、自定义连接字符串；凭据仅驻留会话内存并全程脱敏，覆盖连接、查询、刷新、透视表、保存与部署全链路。
- **兼容级别联动 DAX 速查手册与常用片段**：内置 65+ 核心 DAX 函数文档与 20+ 业务模板（含 6 大类与自定义片段持久化），实时按当前模型 `CompatibilityLevel`（1200–1702）过滤隐藏超纲函数并给出 `DAX109` 兼容诊断；支持 Monaco 悬浮文档、补全联想与新建对象弹窗全覆盖。
- **存储模式全链路支持**：完整支持 `Import` / `DirectQuery` / `Dual` / `DirectLake` 配置、彩色模式徽章、一键全表切换及本地 SSAS 引擎混用前置拦截与 `DataView = Full` 自动序列化。
- **可视化星型关系图 & VTable 透视表**：React Flow 可拖拽持久化关系图（左右双侧句柄连线 + 最近侧正交路由）与 VisActor VTable 拖拽式多维透视分析（条件格式 + XLSX/CSV 流式导出）。
- **智能保存、文件选择器与版本冲突保护**：直连 SSAS 时 `Ctrl+S` 直接增量保存元数据回服务器；桌面端集成 Windows 原生文件/目录对话框，浏览器端提供内置可视化目录选择器；内置服务器时间戳与兼容级别冲突拦截。
- **时间智能向导、BPA、优化器与 C# 脚本宏**：一键批量生成 `YTD/MTD/QTD/YoY/MoM/MAT` 度量值或时间智能计算组；19 条 BPA 规则与一键修复；DAX 调试器、性能优化器、VPAX/脱敏 O-VPAX 导出与 Roslyn `.NET 10` C# 宏引擎。
- **AI 助手 & MCP `2025-03-26` 服务端**：内置 `/mcp` 端点（55 个语义建模工具、7 个实时资源、4 套引导提示词），支持 Claude Code / Cursor / VS Code / Codex 接入并实时同步前端视图。
- **Windows 原生一体化桌面端 & 双语帮助**：无边框单顶栏 WebView2 原生应用、Power BI Desktop 外部工具一键注册脚本，以及中英文 8 步「从零开始做一个模型」交互式帮助中心（`F1`）。
