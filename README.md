# CAD 图切剖面工具（CadSectionTool）

基于 AutoCAD .NET API 的地形剖面成图插件：在图上选一条剖面线，自动采集等高线交点或 CASS 高程点，生成可编辑的剖面数据，再出剖面图、批量出图、导出 CSV，并叠加产状 / 钻孔 / 分层 / 样品等地质信息。面向矿业、测绘、地质勘查场景。

**版本：V3.45.0**（界面写死的显示标记，不随迭代变化；对外发布号 3.39.0；当前冻结基线 `V3.39.0-GA-20261224-V360`）
**适用：** AutoCAD 2016–2024（.NET Framework 4.8）与 AutoCAD 2025–2026（.NET 8）。

## 特性

- 单一主入口 `QPPAL`：可停靠主工作台，选线 → 采集 → 编辑 → 预览 → 出图全流程在一处完成。
- 非模态交互：所有工作窗口打开期间 CAD 绘图区保持可操作。
- CASS 高程点 / 等高线双采集源，支持直线与折线剖面。
- 产状、钻孔、分层、样品等地质信息叠加出图。
- 23 条发布命令 + Ribbon「剖面工具」选项卡（8 按钮）+ 随包 HTML 手册与 F1 上下文帮助。
- 双层门禁：离线自查（11 gate）+ 真实窗体探针（12 窗体 / 34 PNG）+ CAD 宿主同条件渲染与布局压力体检。

## 1. 它做什么

在 AutoCAD 图上选一条剖面线，自动采集等高线交点或 CASS 高程点，生成可编辑的剖面数据，
再出剖面图、批量出图、导出 CSV，并叠加产状 / 钻孔 / 分层 / 样品等地质信息。

## 2. 从源码构建

**前置条件**：Windows 10/11 x64、.NET SDK（含 net10.0 targeting pack）、对应版本 AutoCAD 安装（提供托管 API 程序集 `acmgd.dll` / `acdbmgd.dll` / `accoremgd.dll` / `AcWindows.dll` / `AdWindows.dll`）。AutoCAD 程序集**不随本仓库分发**，需从本机 AutoCAD 安装目录引用。

```bat
REM net48（AutoCAD 2016-2024）：用最低版本引用集编译，保证向后兼容
dotnet build CadSectionTool.csproj -c Release -p:AcadDir=<AutoCAD 2016-2024 安装目录> -m:1 -nodeReuse:false

REM net8（AutoCAD 2025-2026）：默认引用 AutoCAD 2026，可用 -p:AcadDir 覆盖
dotnet build CadSectionTool_net8.csproj -c Release -m:1 -nodeReuse:false
REM 例：dotnet build CadSectionTool_net8.csproj -c Release -p:AcadDir="D:\Autodesk\AutoCAD 2026"
```

- net48 产物：`bin/Release/CadSectionTool.dll`
- net8 产物：`bin/Net8Release/CadSectionTool.dll`
- 离线门禁：在仓库父目录执行 `python selfcheck.py`（要求 11/11 PASS，单测 1911/0）。门禁脚本 `selfcheck.py` 位于本仓库上一级目录；单独检出本仓库时可从项目发布页获取随包版本。

> 单元测试工程 `Tests/UnitTests.csproj` 为目标框架 net10.0 的纯逻辑测试，使用 `Tests/AcadStubs.cs` 提供最小几何类型，无需启动 AutoCAD 即可运行。

## 3. 加载

按 AutoCAD 版本取对应 bundle：net48（2016–2024）用 `交付包/Delivery_V3.39.0/ACAD2016-2024/CadSectionTool.bundle`
（源码侧对应 `部署包/CadSectionTool.bundle`），net8（2025–2026）用 `交付包/Delivery_V3.39.0/ACAD2025-2026/CadSectionTool.bundle`
（源码侧对应 `部署包/ACAD2025-2026/CadSectionTool.bundle`）。
把该文件复制到 `%APPDATA%\Autodesk\ApplicationPlugins\`，重启 AutoCAD。
首次输入命令时按需加载；也可在 CAD 里用 `NETLOAD` 指定对应 DLL。

> 未签名 DLL 在 `NETLOAD` 时会弹出「安全性 - 未签名的可执行文件」对话框，请选择「加载一次」。在经典工作空间下若看不到 Ribbon，先执行 `RIBBON` 命令。

## 4. 命令速查

| 命令 | 作用 |
|---|---|
| `QPPAL` | **唯一主入口**：打开可停靠主工作台（选线、采集、编辑、预览、出图全在里面） |
| `QPGEN` | 按当前数据生成剖面图 |
| `QPBATCH` | 批量切剖面 |
| `QPDIAG` | 诊断面板（只读回显） |
| `QPSTYLE` | 图式模板导入 / 导出 / 恢复默认 |

`QP` / `QPM` / `PM` / `SectionTool` 是 `QPPAL` 的**兼容别名**；`QPTOOL` 是 `QPDIAG` 的兼容别名，
`QPGENA` 是 `QPGEN` 的自动落点兼容入口。新用户只记主命令即可。全部 23 条发布命令与调试命令见 `Core/CommandCatalog.cs`。

## 5. 帮助

- 随包手册：`部署包/CadSectionTool.bundle/Help/用户手册.html`
- 主面板【使用帮助】按钮直接打开手册；主面板内按 `F1` 打开当前上下文主题。
- 命令行执行发布命令时按 `F1`，由 `PackageContents.xml` 的 `HelpTopic` 指向对应命令主题。
- 完整命令清单与更新记录见 `CHANGELOG.md`。

## 6. 项目结构

```
CadSectionTool/
├── Core/        业务核心：几何、采集、高程解析、剖面生成、会话、命令目录、Ribbon
├── UI/          WinForms 窗体与停靠宿主（MainPaletteForm / MainPaletteHost 等）
├── Services/    配置、CSV 导入导出、CASS 采集/审计、批量、线型、模板
├── Commands/    命令注册入口
├── Models/      样式设置模型
├── Utils/       日志、错误处理、几何辅助、帮助启动
├── Tests/       单元测试（1911 条）、FullUiProbe 真实窗体探针
├── CHANGELOG.md 完整修复与版本演进记录
└── AI_HANDOFF.md 面向 AI 接手开发者的详细交接文档
```

面向 AI 接手与二次开发，见 `AI_HANDOFF.md`（目录地图、门禁体系、设计决策、历史坑、协作约定）。

## 7. 状态与边界

- 冻结基线：`V3.39.0-GA-20261224-V360`，发布结论 **Go**。
- 已归档 47 项问题，44 项经复测不可复现；8 项挂账/外部边界如实标注，详见交付评估报告。
- 边界：停靠态 `Esc` 不关闭面板（关闭用 PaletteSet 的 X）；未签名 DLL 每次 NETLOAD 弹安全警告；天正 T30 下 Autoloader 不触发需手动 NETLOAD；经典工作空间 Ribbon 需先执行 `RIBBON`。

## 8. 许可证与声明

本仓库**未附带开源许可证**，所有权利保留（All rights reserved）。未经授权，不得复制、修改、分发或用于商业用途。

AutoCAD、AutoCAD .NET API 及相关程序集为 Autodesk, Inc. 的商标或版权所有。本项目为独立开发插件，与 Autodesk 无隶属或背书关系。CASS 为南方测绘相关产品的名称，本项目仅实现与其数据格式的互操作，不代表官方关联。
