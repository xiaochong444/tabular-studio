# TabularStudio

[![Release](https://img.shields.io/github/v/release/xiaochong444/tabular-studio?display_name=tag&color=2ea8ff)](https://github.com/xiaochong444/tabular-studio/releases/latest)
[![CI](https://github.com/xiaochong444/tabular-studio/actions/workflows/ci.yml/badge.svg)](https://github.com/xiaochong444/tabular-studio/actions/workflows/ci.yml)
[![Platform](https://img.shields.io/badge/platform-Windows%20x64-0078d4)](https://github.com/xiaochong444/tabular-studio/releases/latest)
[![.NET 10](https://img.shields.io/badge/.NET-10.0-512bd4)](https://dotnet.microsoft.com/)

**TabularStudio** 是一款面向 **SQL Server Analysis Services (SSAS)**、**Power BI Desktop / Premium**、**Microsoft Fabric** 与 **Azure Analysis Services (AAS)** 的全功能中英双语语义模型集成开发环境（Semantic Model IDE）。

> 📦 **直接下载 Windows 桌面免安装便携版**：前往 [GitHub Releases](https://github.com/xiaochong444/tabular-studio/releases/latest) 下载 `TabularStudio-v1.1.0-win-x64-portable.zip`（内置独立 `.NET 10` 运行时，解压双击 `TabularStudio.exe` 即可运行）。

基于 **.NET 10** + **React 19 / TypeScript / Monaco / React Flow / VisActor VTable** + **Windows WebView2** 构建，提供与 Tabular Editor 3 齐平的语义建模体验，并原生内置 **MCP (`2025-03-26`) 协议服务端** 与 **AI 建模助手**。

---

## 核心特性

- **完整 TOM 对象建模与多选批量编辑**
  - 完整覆盖表、数据列/计算列、度量值、KPI、层次结构、计算组/计算项、分区、多日历、关系、自定义函数（DAX UDF）、共享表达式（M）、数据源、RLS/OLS 安全角色、透视与多语言翻译。
  - TOM 浏览器支持 **嵌套显示文件夹（DisplayFolder）树**、实时搜索过滤、全对象右键上下文菜单、**`Ctrl` / `Shift` 多选批量属性编辑**，以及原子级 **`Ctrl+Z / Ctrl+Y`** 撤销重做。
  - 12 类 TOM 对象分组属性面板，全下拉结构化控件（零原生 `<select>` / `window.prompt`），内置 **18 种格式预设 + 实时预览**的格式字符串选择器。
- **可视化星型关系图（React Flow）**
  - 支持自由拖拽排布并按模型持久化坐标、一键星型布局、左右双侧列句柄拖拽连线、自动最近侧正交路由与清晰 `1 → *` / `1 ↔ *` 箭头标注，以及画布/表/连线右键快捷操作。
- **专业 DAX / M 编辑器、兼容级别联动速查与时间智能向导**
  - Monaco 语法高亮、实时词法/语义诊断、15 项一键快速重构、离线 DAX 格式化（`Ctrl+Shift+F`）、批量 DAX 脚本（`DEFINE MEASURE`）与单步 **DAX 调试器**（调用树 / 步入步过 / 动态筛选上下文 / 监视表达式）；新建度量值/计算列/计算项/DAX UDF/分区/共享表达式弹窗全覆盖 Monaco 智能提示。
  - **兼容级别联动 DAX 函数速查手册与常用片段**：内置 65+ 核心 DAX 函数与 20+ 常用片段（支持自定义片段持久化），自动关联当前模型 `CompatibilityLevel`（1200–1702）隐藏超纲高版本函数并提供 `DAX109` 兼容诊断与 Monaco 悬浮文档。
  - 内置 **时间智能向导（Time Intelligence Wizard）**：一键批量生成 `YTD / MTD / QTD / PY / YoY / YoY% / PM / MoM / MoM% / MAT` 度量值或通用 **时间智能计算组（Calculation Group）**。
- **本地 / 远程 SSAS 多模式登录认证**
  - 连接与部署弹窗均支持 **Windows 集成认证**、**Windows 账号密码登录（Win32 NetOnly / NTLM 跨机远程 TCP 2383 SSAS）**、**HTTP `msmdpump.dll` / Power BI / AAS 账号密码连接** 与 **自定义连接字符串**；凭据仅驻留会话内存不落盘，状态栏与日志自动脱敏。
- **存储模式配置（Import / DirectQuery / Dual / Direct Lake）**
  - 支持模型级、表级、多表批量与分区级存储模式配置；数据源导入表/视图向导可直接选择存储模式导入。
  - TOM 浏览器与关系图以彩色徽章直觉区分 **`DQ`**（橙色 DirectQuery）、**`Dual`**（紫色混合）、**`DL`**（青色 Direct Lake）。
  - 模型根节点提供 **`全表设为 Import`** / **`全表设为 DirectQuery`** 快捷切换，并对本地 SSAS 引擎不支持混用的约束提供友好前置拦截与自动 `DataView = Full` 序列化。
- **智能保存、增量同步与版本冲突保护**
  - **智能「保存 (`Ctrl+S`)」**：直连 SSAS / Power BI 模型时直接增量保存元数据回服务器（保留已加载 VertiPaq 内存数据）；打开本地 `.bim` / TMDL 时直接回写原路径。
  - **「另存为 (`Ctrl+Shift+S`)」** 与 **「打开」**：桌面端调用 Windows 原生 `SaveFileDialog` / `OpenFileDialog` / `FolderBrowserDialog`；浏览器端提供内置可视化本地磁盘与目录选择器（支持新建文件夹与 `.bim` 文件名自动拼接）。
  - **服务器版本冲突与兼容级别保护**：同步或部署前自动比对线上库时间戳（`LastUpdate` / `LastSchemaUpdate`）与 `CompatibilityLevel`，防止静默覆盖同事修改或非法降级。
- **拖拽式多维透视表（VisActor VTable）与实时查询**
  - 维度字段拖拽至行/列、度量值拖拽至值，自动生成 `SUMMARIZECOLUMNS` 直查 SSAS，支持条件格式（数据条 / 热力图）与流式导出 Excel (`.xlsx`) / CSV。
- **最佳实践审查（BPA）、性能优化器与 C# 脚本宏**
  - 内置 19 条行业 BPA 规则并支持 **一键修复全部**；内置 0–100 分本地 DAX 性能优化器、VertiPaq 内存分析与明文/脱敏 VPAX（`.vpax` / `.ovpax`）导出。
  - 内置 Roslyn `.NET 10` C# 脚本引擎（兼容 `Model`、`Selected`、`FormatDax()`、`AnalyzeBpa()` 等 API）、安全沙箱策略与右键可调用宏库。
- **AI 助手与 MCP `2025-03-26` 服务端**
  - 零密钥可用内置语义助手，支持接入 OpenAI / Anthropic Claude / Azure OpenAI 及兼容接口。
  - 本地 Streamable HTTP 端点 `/mcp` 暴露 **55 个建模工具**、**7 个实时资源**与 **4 套引导提示词**，支持 Claude Code / Cursor / VS Code / Codex 一键接入，前端每 2.5 秒自动感知外部 Agent 变更并同步刷新。
- **Windows 原生一体化桌面应用与自动更新**
  - 独立打包 `TabularStudio.exe`（自包含 `.NET 10` 运行时，免装环境），采用无重复系统标题栏的一体化单顶栏设计，支持命令行与 **Power BI Desktop 外部工具**直接拉起，内建中英文双语 8 步「从零开始做一个模型」交互式帮助中心（按 `F1` 随时呼出）。
  - **GitHub Releases 自动发现与独立升级程序**：启动自动检测 GitHub Releases 新版本（支持手动检查与 Pre-release 通道），将安装包直接下载至程序本地 `.update\` 目录并执行 **SHA256 完整性校验**，随后由独立轻量升级程序 **`TabularStudio.Updater.exe`**（~37 KB，免 PowerShell、无文件锁冲突、失败自动回滚）原地覆盖全部程序文件并自动重启新版、清理临时目录。

---

## 技术栈与项目结构

```text
tabulareditor/
├── TabularStudio.slnx                  # .NET 10 解决方案
├── Directory.Build.props               # 统一编译属性 (net10.0, C# latest)
├── scripts/
│   └── package-desktop.ps1             # 一键构建前端、发布独立 win-x64 桌面端与便携 ZIP
├── src/
│   ├── TabularStudio.Core              # TOM 模型图、Undo/Diff、.bim/TMDL/PBIP 序列化、官方 TOM 桥接
│   ├── TabularStudio.Dax               # DAX 词法/语义分析、离线格式化、15 项重构、M 解析、DAX 调试器
│   ├── TabularStudio.Bpa               # 19+ 规则 BPA、DAX 性能优化器、VertiPaq / 脱敏 VPAX、DaxLib
│   ├── TabularStudio.Connectivity      # ADOMD 查询、VTable 透视后端、XLSX/CSV 导出、刷新方案、SQL/云仓插件
│   ├── TabularStudio.Scripting         # Roslyn C# 脚本引擎、安全 AST 沙箱、宏库
│   ├── TabularStudio.SemanticBridge    # Databricks Metric View YAML → Tabular 语义桥接
│   ├── TabularStudio.AI                # AI 对话服务、MCP 2025-03-26 (55 工具)、SQLite FTS5 知识库、ADMX/审计
│   ├── TabularStudio.Git               # TMDL / PBIP Git CLI 集成
│   ├── TabularStudio.Server            # ASP.NET Core .NET 10 REST API + /mcp + 静态前端宿主
│   ├── TabularStudio.Desktop           # Windows WinForms + WebView2 一体化无边框桌面宿主
│   ├── TabularStudio.Updater           # 独立便携升级程序（TabularStudio.Updater.exe，原地覆盖 + 失败回滚）
│   └── TabularStudio.Web               # React 19 + TypeScript + Vite + Monaco + React Flow + VTable 前端
└── tests/
    └── TabularStudio.Tests             # 24 项 xUnit 单元与全链路集成测试
```

---

## 快速开始

### 环境要求

- **开发环境**：[.NET 10 SDK](https://dotnet.microsoft.com/)、[Node.js 20+](https://nodejs.org/)
- **运行桌面发行版**：Windows 10 / 11 (x64) + Microsoft Edge WebView2 Runtime（系统通常已预装，**无需安装 .NET**）

### 1. 构建前端并启动 Web IDE

```powershell
# 1) 安装依赖并构建前端（输出到 src/TabularStudio.Server/wwwroot）
cd src\TabularStudio.Web
npm install
npm run build

# 2) 返回根目录启动服务（默认 http://127.0.0.1:5280）
cd ..\..
dotnet run --project src\TabularStudio.Server\TabularStudio.Server.csproj
```

浏览器访问 `http://127.0.0.1:5280` 即可使用（右上角支持一键切换 **中文 / EN**）。

### 2. 开发模式运行桌面应用

```powershell
dotnet run --project src\TabularStudio.Desktop\TabularStudio.Desktop.csproj
```

### 3. 一键打包 Windows 独立桌面应用与便携 ZIP

```powershell
powershell -ExecutionPolicy Bypass -File scripts\package-desktop.ps1 -Version "1.0.0" -Runtime "win-x64"
```

打包产物位于 `dist/` 目录（已加入 `.gitignore`）：
- `dist\TabularStudio-win-x64\TabularStudio.exe`：免安装独立桌面主程序
- `dist\TabularStudio-v1.0.0-win-x64-portable.zip`：便携版压缩包（约 67 MB，含 `.NET 10` 独立运行时）
- `dist\TabularStudio-v1.0.0-win-x64-portable.zip.sha256` / `dist\SHA256SUMS.txt`：SHA256 完整性校验文件
- `dist\TabularStudio-win-x64\Register-PowerBI-ExternalTool.ps1`：以管理员运行即可注册为 Power BI Desktop 外部工具

> 🚀 **自动发布 GitHub Release**：推送任意 `v*.*.*` 标签（如 `git tag -a v1.0.0 -m "Release v1.0.0" && git push origin v1.0.0`）或在 GitHub Actions 手动触发 `Release Windows Desktop App`，将自动运行全量测试、打包便携 ZIP + SHA256 并发布至 GitHub Releases。

支持命令行直接启动并加载目标：

```powershell
# 直接打开本地 .bim 或 TMDL 文件夹
TabularStudio.exe "D:\Models\Retail\model.bim"

# 直接连接本地 SSAS / Power BI Desktop 实例（兼容 Power BI 外部工具参数）
TabularStudio.exe "localhost" "TabularStudio_E2E_Retail"
```

### 4. 运行自动化测试

```powershell
dotnet test TabularStudio.slnx
```

---

## 存储模式与目标引擎说明

| 目标引擎 | 同库混用存储模式 | 说明 |
|---|---|---|
| **本地 SSAS**（2019 / 2022 / 2025）& **AAS** | ❌ 不支持复合模型 | 需整库统一为纯 `Import` 或纯 `DirectQuery`（可在模型根节点一键点击 `全表设为 Import` / `全表设为 DirectQuery`） |
| **Power BI Desktop / Premium / Fabric** | ✅ 支持复合模型 | 可同库按表混用 `Import`、`DirectQuery`、`Dual` 与 `DirectLake` |

---

## 接入外部 AI Agent（MCP 2025-03-26）

启动 Web 或桌面端后，内置 Streamable HTTP MCP 端点默认运行在 `http://127.0.0.1:5280/mcp`（也可在右侧 **「MCP 与治理」** 面板查看 55 个工具目录、权限开关与一键复制配置）：

```json
{
  "mcpServers": {
    "tabular-studio": {
      "type": "http",
      "url": "http://127.0.0.1:5280/mcp"
    }
  }
}
```

---

## 常用快捷键

| 快捷键 / 操作 | 功能 |
|---|---|
| `F1` | 打开 / 关闭中英文帮助中心（含 8 步「从零开始做一个模型」交互式指南） |
| `F2` | 重命名当前选中的模型对象 |
| `Ctrl + S` | 编辑器内应用公式；主界面中 SSAS 在线模型直接保存回服务器、本地文件直接回写原路径 |
| `Ctrl + Shift + S` | 另存为本地 `.bim` 文件或 TMDL / PBIP 文件夹 |
| `Ctrl + Shift + F` | 离线格式化 DAX 代码 |
| `Ctrl + Z` / `Ctrl + Y` | 原子撤销 / 重做（支持脚本与批量编辑整笔回滚） |
| `Ctrl + 点击` / `Shift + 点击` | 在 TOM 浏览器多选对象进入批量属性编辑模式 |
| 拖拽 / 双击面板分隔线 | 调整侧栏与底栏尺寸（自动记忆），双击恢复默认 |

---

## 许可证

本项目仅供学习、研究与语义模型工程实践使用。
