# CadSectionTool 开发交接文档（AI 接手专用）

> **生成时间**：2026-12-22 10:05 GMT+8
> **适用对象**：接手本项目的 AI 助手 / 开发人员
> **权威口径**：**当前源码 + 冻结基线 + 门禁脚本**。早期 `D:\TRAE\CADPM_C#\技术设计文档.md`（v1.0 / 2026-06-29）仅作历史参考，其中的技术栈、命令数、版本号均已过时，不要据此判断当前状态。
> **隐私约定**：本文只记录聚合数值与工程事实，不含客户名、项目地名、坐标或图纸内容。

---

## 0. 接手前必读：12 条硬约束

1. **改代码前先取得用户明确授权**。用户长期约定是"确认前不要改代码"。只读分析、跑门禁、写报告可以直接做；修改产品代码 / DLL / 门禁阈值必须先问。
2. **三个根目录要分清**：代码在 `D:\TRAE\CADPM_C#\CadSectionTool`；门禁/交付/大量历史报告在父目录 `D:\TRAE\CADPM_C#`；会话报告与证据在 `D:\WorkBuddy\2026-11-04-15-02-45`。`selfcheck.py` 在**父目录**，不在代码项目内。
3. **版本号口径（2026-12-22 用户拍板更新）**：对外发布号 `3.39.0`（程序集 / PackageContents / 对外文档不变）；界面显示号 `V3.45.0`（用户要求主面板直接显示内部标记，与主面板/地质工具箱/批量窗/加载提示一致）；内部标记 `V3.45.0`（与 release.json 单一真相一致，本轮 V3.50–V3.55 为内部迭代轮次，不改界面号与内部标记）。
4. **冻结基线**：当前 `V3.39.0-GA-20261223-V355`，目录 `D:\TRAE\CADPM_C#\Delivery_V3.39.0\验证资料\发布冻结_20261223_V355\`；旧 V354/V353/V352/V351/V350 等基线保留不覆盖。发布结论 **FROZEN / Go**。任何改动都会使冻结失效，必须重新取锁 + 重新冻结。
5. **门禁默认锁版模式**：`python selfcheck.py` 构建阶段只做静态复核，不真正重编。只有显式 `CADPM_ALLOW_REBUILD=1 python selfcheck.py` 才真编，且真编后必须重新取 MD5 锁。
6. **net48 必须用最低版本引用集编译**：`refs\acad2016`（只编译期使用，不随包交付）。用高版本（如 2026）引用编出的 net48 DLL 在 2016 上会因 CS1705 / 加载失败而不可用。
7. **单测数量单一真源是 `selfcheck.py` 的 `EXPECT_UNIT_TESTS`（当前 1892）与 `release.json` 的 `gates.unit_tests`**。新增单测只改这两处，`ci_run_tests.py` 会读取前者；不要在多处硬编码。
8. **命令调用统一走 `CommandDispatch.NormalizeForSend()` 生成 `._CMD`**。Ribbon、主面板、诊断入口、线型加载四条路共用，禁止各自拼接 `SendStringToExecute` 字符串。
9. **停靠态 Esc 不关闭面板**：`AcadDialogHelper.EnableEscapeToClose` 已加 `form.IsDisposed || !form.TopLevel` 短路。独立窗体行为不变；关闭主工作台请用 PaletteSet 的 X。这是用户实测 BUG 的修复，勿回退。
10. **UI 一律非模态**：用户明确要求"所有窗口打开期间 CAD 绘图区都可操作"。19 处业务 `ShowModal` 已改 `ShowModeless`，只保留出图同步安全闸门为模态（默认关闭）。后台不得抢占鼠标键盘。
11. **剩余外部边界不要冒充"已修复"**：真实 CASS DWG 已于 V346 用用户提供的标准图件真机闭环；de-DE 区域 CSV 与 Excel 重存防护已于 V345 闭环；150% 缩放停靠态字体尺度与安装/卸载 bat 编码闪退已于 V347 修复；V348 举一反三全面排查并修复同类隐患（H1–H5 高 DPI/停靠态字体、E1–E4 编码/代码页、L1/L2 区域格式化、G1 单一真相门禁）；V349 DPI 变化治本+兜底、V349.1 补 `<RuntimeRequirements>` 使 Autoloader 真正注册 `QP`、V350 按地形图层选线 0 值点语义统一、V351 非零 `TARGET` 图双击定位 WCS/DCS 换算、V353 三处举一反三真实例（I1 APPLOAD 启动组清理、I2 高程判定单一真源、I3 修改数据窗定位口径）均已落地。用户已确认实测通过：#1/#3（150–200% 与切回 100% 无偏差）、#2（卸载.bat 无闪退）、#4（经天正进 CAD 直接 QP 无需 NETLOAD）、#5（按图层选线 0 值点按 DZ 标 dzN）、#6（非零 TARGET 图双击定位准确）。用户已确认 V3.50–V3.54 整体实测无问题（含 V3.52 双击缩放手感、V3.53 I1/I3、装卸载与 Win10/多版本相关覆盖）。V3.55 为方案 C 界面提醒文案单通道/单一真源与 M01 三类 CSV 导入整批拒绝对齐，未做真机实测。仍挂账：Win10/英文版/多版本共存安装卸载、2016/2020 真机、2024 net48 bundle 单独部署、未签名 DLL、经典工作空间 Ribbon 需 `RIBBON`、同步更新与路径参数化规划项。详见 §11。
12. **数据不出本机**：用户明确要求运行数据与资料不上传云端。排查只输出聚合数值，不输出文件名/路径/客户名/项目地名/坐标；需要打开具体文件前先询问。

---

## 1. FAST FACTS（机器可读摘要）

```yaml
project: CadSectionTool
product_name: CAD图切剖面工具
language: C#
source_root: "D:/TRAE/CADPM_C#/CadSectionTool"
toolchain_root: "D:/TRAE/CADPM_C#"      # selfcheck.py / stage_delivery.py / 交付包 / 历史报告
workspace_root: "D:/WorkBuddy/2026-11-04-15-02-45"
release_version: "3.39.0"
ui_build_number: "V3.45.0"
internal_marker: "V3.45.0"
freeze_baseline: "V3.39.0-GA-20261223-V355"
release_manifest: "D:/TRAE/CADPM_C#/release.json"   # 版本/门禁/单测/DLL 摘要/渲染预算/冻结清单唯一真源
gate_run_id: "34db9a59fc1195e171b889df3ff56b236e659dcf6509241a134ce006d62fc303"
verdict: "FROZEN / Go"
target_frameworks:
  net48: "bin/Release/CadSectionTool.dll"          # AutoCAD 2016-2024, refs/acad2016 编译
  net8:  "bin/Net8Release/CadSectionTool.dll"      # AutoCAD 2025-2026
ui_framework: WinForms + WPF (Ribbon ICommand only)
selfcheck_gates: 11
unit_tests: 1892
unit_tests_failed: 0
fullui_probe: "12 forms / 35 PNG / ALL_OK"
render_suite: "36/36 deterministic, overlap 54/24"
dual_session_probe: "7 scenarios all_pass + 7 fault-injection controls valid; real product services, not isolated pure-function asserts; FI 6/6"
published_commands: 23       # 另 2 条 DebugOnly: QPTEST / QPFULLTEST
primary_command: QPPAL
ribbon: "剖面工具选项卡, 8 buttons"
autoloader: "%APPDATA%/Autodesk/ApplicationPlugins"
dll_md5_net8: 8801672d6afb7daec1e346f25f9ec507
dll_md5_net48_debug: 501bb110c7cb47c03bdcce466154a7d8
dll_md5_net48_release: e10b168f5dc12ea42b8fc6d2408a4c70
dpi_font_lock: "V347 起 Core/DpiFontPolicy.cs + AcadDialogHelper.LockFontsToBaselinePixels()，停靠态 Point 字体锁 96 DPI 基准像素（9pt→12px）；V348 举一反三加固：诊断面板 ProfileToolControl 同构锁定、DataGridView 样式字体/独立菜单/ControlAdded 动态控件/旧 Font 安全释放、PreviewForm 离屏绘图显式 GraphicsUnit.Pixel；_v347_dpi_verify.py GDI 度量 4/4 通过；V349 加 DpiChanged 纯函数 + RebuildThrottleMs=800"
dpi_rebuild_policy: "V349 治本+兜底：MainPaletteHost 记录宿主创建时 DPI 基线，订阅 SystemEvents.DisplaySettingsChanged 实时响应（跨线程 BeginInvoke 守护 + 800ms 节流）+ Show() 入口 DPI 比对（GetDpiForSystem 主 / GetDeviceCaps LOGPIXELSY 回退），变化时幂等重建 PaletteSet 宿主，复现重启 CAD 后正常；字号与布局策略完全不变（仍锁 96 基准像素 + AutoScaleMode=None + 固定像素布局），杜绝裁切/挤成一坨复发"
bat_encoding_fix: "V347 四份活跃安装/卸载 bat 改 GBK/ANSI + chcp 936 + CRLF；V348 举一反三：5 份辅助 bat 同改 GBK+chcp936+CRLF、修复_APPLOAD启动组重复加载.ps1 改 UTF-8 BOM+CRLF、BatchForm 导入 CSV 走 CsvTextDecoder、Logger 三处写日志显式 UTF-8 无 BOM；V353 I1 修卸载.bat [4/4]：遍历 Dialogs\\Appload\\Startup 的值（1Startup/2Startup + NumStartup），只读判定命中 Applications\\CadSectionTool 才 reg delete /v 并重排连续编号，不碰其他软件启动项"
autoloader_gate: "V349.1 两份 PackageContents.xml 补包级+组件级 <RuntimeRequirements OS=Win64 Platform=AutoCAD|AutoCAD* SeriesMin/SeriesMax>（net48 R20.1~R24.3、net8 R25.0~R25.1），SupportedLocales=*；保留 <AutodeskProductVersion> 供 A1 防护与门禁；用户实测经天正进 CAD 直接 QP 无需 NETLOAD"
zero_elevation_policy: "V350 Core/VbaInterpreter.cs 新增 FillZeroElevationSemantics，case 0（按地形图层选线）与 default(nx=100) 的 0 值分支同源调用，四种 ZERO_* 去向齐全；有真实高程值的地形点仍走 DXD_LAYER；V353 I2 PointLabelPolicy.ZeroTolerance/HasElevationValue 委托 ZeroElevationPolicy 单一真源"
plan_view_dcs: "V351 Core/SectionData.cs PlanViewDcs.FromWcs/ToWcs（DCS=WCS-Target），改造 5 处 CenterPoint 混用（双击定位、编辑窗 ZoomToPoint、3 处自动落点）；闪烁圆仍 WCS；用户实测非零 TARGET 图双击定位准确"
plan_point_zoom: "V352/V353 方案A：PlanPointZoom.Compute 取目标点前后各 2 邻点包围盒 + 20% 边距，按当前宽高比与剖面总长夹逼视窗高，当前高在理想高 ±2 倍内只平移不 resize；ProfileDataEditorForm 与 EditDataForm（V353 I3）共用同一口径与 PlanPointFlash 半径，移除编辑窗写死 20/1.5/3/6"
render_budget: "36 案例逐项审批基线：V3.45 图面单位口径修复后出框 4（window_outside 故意告警，不可归零）/ 压图例 0；4 假阳性已消除"
render_qc_fix: "V3.45 render_geology_case.py quality() 用图面单位判定出框/压图例，消除 x 压缩 2.84px/单位 vs 字高 7.5px/单位 2.465 倍失配；产品 DLL 未改；故障注入证明非护绿"
excel_dede_verify: "_v345_excel_verify.py + _v345_reimport_verify.py，Excel 16.0 de-DE 真机闭环（公式未求值/中文完整/数值不拆列/重存契约 5/5）"
cass_real_dwg_verify: "V346 用户提供标准 CASS 图件（AC1018）真机只读识别：识别点 9839 / 高置信 9839 / 有注记 0 / 有实体 Z 9839 / 硬冲突 0 / 扫描异常 0；临时审计 CSV 未读取内容、测试后删除；图件未保存"
unit_test_result: "selfcheck_out/unit_test_result.json (cad-section-tool.unit-tests/1)"
```

---

## 2. 项目定位与业务域

在 AutoCAD 图上选一条剖面线，自动采集**等高线交点**或 **CASS 高程点**，生成可编辑的剖面数据，再出剖面图、批量出图、导出 CSV，并叠加产状 / 钻孔 / 分层 / 样品等地质信息。面向矿业、测绘、地质勘查的地形剖面成图场景。

工作流（用户视角）：`QPPAL` 打开主工作台 → 选线/逐点拾取 → 采集 → 编辑数据 → 预览 → 出图（含批量）→ 导出 CSV。

---

## 3. 目录地图

### 3.1 代码项目 `D:\TRAE\CADPM_C#\CadSectionTool`

| 路径 | 内容 |
|---|---|
| `CadSectionTool.csproj` | net48 工程（旧式 MSBuild 格式，x64，v4.8） |
| `CadSectionTool_net8.csproj` | net8.0-windows 工程（SDK 风格，共用同一份源码） |
| `CadSectionTool.sln` | 解决方案 |
| `Core\` | 业务核心：几何、采集、高程解析、剖面生成、会话、命令目录、Ribbon、策略类等（86 个 .cs，不含 `Controls\` 子目录） |
| `Core\Controls\ProfileToolControl.cs` | 主工作台内的剖面工具子控件 |
| `UI\` | 15 个 .cs（窗体 + 宿主/辅助类，`SettingsForm` 含 `.V32/.Layout/.Annotation` 分部）：`MainPaletteForm`、`MainPaletteHost`、`SettingsForm`、`GeologyManagerForm`、`PreviewForm`、`BatchForm` 等 |
| `Services\` | 12 个服务类（配置、CSV 导入导出、CASS 采集/审计、批量、线型、模板等） |
| `Commands\` | `SectionToolCommand.cs`、`QPCommands_Simple.cs`（命令注册入口） |
| `Models\` | `ProfileStyleSettings.cs` |
| `Utils\` | 日志、错误处理、几何辅助、帮助启动、容差、CSV 解码、UI 交互规则 |
| `Properties\AssemblyInfo.cs` | 程序集版本与标题（版本一致性触点） |
| `Tests\` | 单测 `Program.cs`（9912 行）、`UnitTests.csproj`、`FullUiProbe\`、`WinFormsRepro\`、`AcadStubs.cs` |
| `CHANGELOG.md` | 1885 行，版本演进与每次修复的权威记录 |
| `README.md` | 面向用户的简版说明（编译/加载/命令速查） |
| `bin\`、`obj\`、`selfcheck_out\` | 构建产物与门禁输出（可重新生成） |
| `_archived_v3_experiment\` | 历史实验代码，不参与编译 |

> 注意：源码目录里存在 `.bak3282` / `.bak_v8` 备份文件，它们**不在 csproj 的 Compile 列表**中，不要误当有效代码。

### 3.2 工具目录 `D:\TRAE\CADPM_C#`（父目录）

| 文件/目录 | 用途 |
|---|---|
| `selfcheck.py` | **离线总门禁**（10 gate），所有基线常量在这里 |
| `stage_delivery.py` | 交付组包 + 一致性检查（`failed checks: 0` 为通过） |
| `deploy_v3390.ps1` | net8 一键部署（staging + 两次 Move-Item 原子交换，无递归删除） |
| `ci.ps1` / `ci.py` / `ci_run_*.py` / `ci_verify_build.py` | CI 入口 |
| `render_suite.py` / `render_geology_case.py` | 同源绘制套件出图与 QC |
| `_netload_fresh.py` / `_netload_verify_fix.py` / `_netload_and_probe.py` | 真机 NETLOAD 自动化（含未签名警告处理） |
| `_workflow_user_walkthrough.py` / `非模态反转_真机验证_v3.py` / `绘图区可操作性_严格验证_v*.py` | 真实用户路径与可操作性验证脚本 |
| `refs\acad2016\` | net48 最低版本编译引用集 |
| `部署包\` | 源码侧 bundle（net48 主包 + `ACAD2025-2026\` net8 包 + 安装说明） |
| `Delivery_V3.39.0\` | **权威交付目录**：`ACAD2016-2024\`、`ACAD2025-2026\`、`验证资料\` |
| `Delivery_V*` | 大量历史交付版本（V2.6 → V3.39.0），仅作追溯 |
| 顶层 `*.md` | PRD、技术设计、测试流程、测试用例、追溯矩阵、各类评估报告（部分为历史口径） |

### 3.3 交付包结构（两套 bundle 结构相同，DLL 不能混用）

```
Delivery_V3.39.0/
├── ACAD2016-2024/CadSectionTool.bundle/     # net48, AutoCAD 2016-2024
├── ACAD2025-2026/CadSectionTool.bundle/     # net8,  AutoCAD 2025-2026
└── 验证资料/                                  # 门禁/单测/探针/渲染/手册/报告
    └── 发布冻结_20261222_0938/               # 当前冻结基线
        ├── 交付基线_V3.39.0_冻结版.md
        └── 关键文件_SHA256_MD5清单.txt        # 19 项
```

单个 bundle 内部：

```
CadSectionTool.bundle/
├── PackageContents.xml              # Autoloader 清单（23 个 HelpTopic）
├── Contents/Resources/
│   ├── CadSectionTool.dll           # 插件本体
│   └── README.md
└── Help/
    ├── 用户手册.html                # 主面板【使用帮助】/ F1 目标
    ├── 版本变更说明.html
    └── images/                      # 手册截图
```

### 3.4 会话工作区 `D:\WorkBuddy\2026-11-04-15-02-45`

存放本会话产出的报告与证据，例如：
- `CAD插件_问题归档与逐项复测报告_20261222.md`（8 模块 47 项问题归档，246 行）
- `_retest_selfcheck_baseline.log`、`_retest_unittests_direct.log`、`_retest_esc_realcad.log`、`_retest_esc_after.png`
- `.workbuddy\memory\YYYY-MM-DD.md`（按日工作日志，append-only）

---

## 4. 技术栈与运行时矩阵

| 层次 | 选型 |
|---|---|
| 语言 | C#（net48 侧 LangVersion=default；net8 侧 latest） |
| 目标框架 | .NET Framework 4.8（x64）/ .NET 8.0-windows（x64） |
| CAD API | AutoCAD .NET：`acmgd.dll` / `acdbmgd.dll` / `accoremgd.dll` / `AcWindows.dll` / `AdWindows.dll`（Ribbon 在 **AdWindows**，不是 AcWindows） |
| UI | WinForms 主界面；WPF 仅用于 Ribbon 按钮的 `ICommand`（net48 加 PresentationFramework/PresentationCore/WindowsBase，net8 加 `<UseWPF>true</UseWPF>`） |
| 配置 | JSON，手写序列化（无第三方依赖），支持时间戳签名热重载 |
| 日志 | 自定义 `Logger`，文件日志（1MB 滚动），`%TEMP%\CadSectionTool.log` |
| 加载 | Autoloader `.bundle` + `LoadOnCommandInvocation=True`（按需加载）；开发期 `NETLOAD` |
| 测试 | 自研单测 exe（net10.0）+ 离线门禁 Python + 真实窗体探针 WinForms exe + 同源绘制套件 |

### 版本适用范围

| AutoCAD | 运行时 | bundle | DLL |
|---|---|---|---|
| 2016 – 2024 | .NET Framework 4.8 | `Delivery_V3.39.0\ACAD2016-2024`（源码侧 `部署包\CadSectionTool.bundle`） | net48 产物 |
| 2025 – 2026 | .NET 8 | `Delivery_V3.39.0\ACAD2025-2026` | net8 产物 |

> `PackageContents.xml` 故意不设 `SeriesMin/SeriesMax`，版本适用范围由 `<AutodeskProductVersion>` 声明；未经逐版本真机验证前用 Series 门控可能导致 AutoCAD 直接忽略整个插件。

---

## 5. 架构与模块职责

### 5.1 分层

```
UI 层        MainPaletteForm / MainPaletteHost / SettingsForm / 12 个窗体
   ↓
Commands 层  SectionToolCommand / QPCommands_Simple（命令注册与转发）
   ↓
Services 层  SettingsService / Cass* / DataExportService / BatchProcessor / ...
   ↓
Core 层      ProfileLineManager / ContourScanner / ElevationResolver /
             VbaProfileGenerator / GeologyStore / SectionSession / 策略类
   ↓
AutoCAD DB   DWG 数据库（事务写入）
```

### 5.2 Core 功能簇（按职责归纳，便于定位）

| 功能簇 | 代表文件 |
|---|---|
| 命令与帮助 | `CommandCatalog.cs`、`CommandDispatch.cs`、`Commands.cs`、`HelpTopics.cs`、`RibbonSpec.cs`、`RibbonIntegration.cs` |
| 剖面线与几何 | `ProfileLineManager.cs`、`ProfileSpine.cs`、`ProfileLineGeometry.cs`、`PlanarGeometry.cs`、`IntersectionCalculator.cs`、`ContourScanner.cs`、`ContourInfo.cs` |
| CASS 高程点链 | `CassPointMeta.cs`、`CassCsvText.cs`、`CassElevationResolver.cs`、`CassGeometry.cs`、`CassHybridMerge.cs`、`CassMergePolicy.cs`、`CassProfileSampler.cs`、`CassStationPolicy.cs` |
| 高程与剖面采样 | `ElevationResolver.cs`、`ElevationSource.cs`、`CurveElevationSampler.cs`、`CurveElevationPolicy.cs`、`ZeroElevation*.cs`、`TerrainProfile.cs`、`SectionBackSolver.cs` |
| 地质数据 | `GeologyStore.cs`、`GeologyPlot.cs`、`GeologyDocumentScope.cs`、`BoreholeModel.cs`、`BoreholeAttributePolicy.cs`、`StratigraphyModel.cs`、`ApparentDip.cs`、`SampleModel.cs`、`SampleStore.cs` |
| 会话与状态 | `SectionSession.cs`、`StepState.cs`、`CollectionChoiceSnapshot.cs`、`PointClassSummary.cs`、`PointSemanticReevaluation.cs` |
| 出图 | `VbaProfileGenerator.cs`、`VbaInterpreter.cs`、`SheetTools.cs`、`ScaleSpec.cs`、`ScaleBarGeometry.cs`、`RulerRange.cs`、`RulerTickPolicy.cs`、`AnnotationLayout.cs`、`LabelLane.cs`、`LabelLeader.cs` |
| 预检与防呆 | `QpPreflightGate.cs`、`ProfilePreflight.cs`、`LightPreflight.cs`、`QpCollectionScanner.cs`、`QpRuntimeProgress.cs`、`ProgressContract.cs`、`CecsChecklist.cs` |
| UI 策略 | `UiDesignTokens.cs`、`PanelLayoutEngine.cs`、`PaletteHostPolicy.cs`、`WindowModalPolicy.cs`、`UiOptionCoverage.cs`、`QuickTuningPolicy.cs`、`PreviewScalePolicy.cs` |
| 事务/日志 | `TransactionHelper.cs`、`PhaseTiming.cs`、`LogRotationPolicy.cs`、`DrawingUnitScale.cs`、`CorridorCull.cs` |

### 5.3 UI 窗体（`UI\`）

`MainPaletteForm`（主工作台，停靠 PaletteSet）、`MainPaletteHost`（宿主生命周期）、`AcadDialogHelper`（Esc / 单例 / 模态策略）、`SettingsForm`（含 `.V32/.Layout/.Annotation` 分部）、`GeologyManagerForm`、`ProfileDataEditorForm`、`PreviewForm`、`BatchForm`、`BatchProgressForm`、`CollectionOptionsForm`、`PreflightReportForm`、`EditDataForm`。

### 5.4 Services（`Services\`）

`SettingsService`、`CsvImportService`、`DataExportService`、`CassPointReader`、`CassAuditCsv`、`CassProfileCollector`、`GeologyCsvService`、`SampleCsvService`、`BatchProcessor`、`LinetypeService`、`ProfileTemplateService`、`TextAlignmentTool`。

---

## 6. 命令体系

### 6.1 命令清单（单一真源：`Core\CommandCatalog.cs`）

| 类别 | 命令 | 说明 |
|---|---|---|
| 日常（5） | `QPPAL` | **唯一主入口**，打开可停靠主工作台；`QP`/`QPM`/`PM`/`SectionTool` 为兼容别名 |
| 数据（13） | `QPGEN` | 按当前数据生成剖面图 |
| | `QPGENA` | `QPGEN` 的自动落点兼容入口 |
| | `QPREV` | 预览 |
| | `QPEDIT` | 编辑剖面数据 |
| | `QPEXPORT` | 导出 CSV |
| | `QPIMPORT` | 导入 CSV |
| | `QPLEN` | 剖面长度相关 |
| | `QPBATCH` | 批量切剖面 |
| | `QPSHEET` | 图幅/出图 |
| | `QPCHECK` | 检查 |
| | `QPREBUILD` | 重建采集 |
| | `QPSTYLE` | 图式模板导入/导出/恢复默认 |
| | `QPS` | 参数设置 |
| 诊断（7） | `QPDIAG` | 只读诊断面板（`QPTOOL` 为兼容别名） |
| | `QPTST` | 命令注册表自检（输出 `CommandCatalog` 全量） |
| | `QPDEBUG` | 诊断入口 |
| | `TestTrans` | 事务测试 |
| | `QPTEST` / `QPFULLTEST` | **仅 DEBUG 编译注册**，Release 帮助文本必须过滤（`DebugOnly`） |

合计 25 条注册，其中 2 条 DebugOnly → **发布口径 23 条**（四份 `PackageContents.xml` 各 23 个 `HelpTopic`）。

> 命令语义由命令名与源码注释归纳；面向用户的权威描述以随包 `用户手册.html` 为准。

### 6.2 命令归一化（A1 加固）

`Core\CommandDispatch.cs` 提供 CAD-free 纯函数 `NormalizeForSend(command)`，统一生成 `._CMD`（`._` 为 AutoCAD 全局命令前缀，可绕过局部别名劫持）。四条接线：

- `Core\RibbonIntegration.cs`
- `UI\MainPaletteForm.cs`
- `Core\Controls\ProfileToolControl.cs`
- `Services\LinetypeService.cs`

统一调用形态：

```csharp
doc.SendStringToExecute(CommandDispatch.NormalizeForSend(command), true, false, false);
```

### 6.3 Ribbon

`Core\RibbonSpec.cs` + `Core\RibbonIntegration.cs`：AutoCAD「剖面工具」选项卡，**8 个按钮**。经典工作空间下 Ribbon 可能不显示，需先执行 `RIBBON` 命令。

---

## 7. 构建与编译

### 7.1 构建命令

```bat
cd /d D:\TRAE\CADPM_C#\CadSectionTool

REM net48（AutoCAD 2016-2024）—— 必须显式指定最低版引用集
dotnet build CadSectionTool.csproj -c Release -p:AcadDir=D:\TRAE\CADPM_C#\refs\acad2016 -m:1 -nodeReuse:false

REM net8（AutoCAD 2025-2026）—— 引用本机 AutoCAD 2026
dotnet build CadSectionTool_net8.csproj -c Release -m:1 -nodeReuse:false
```

产物：

- net48 Debug：`bin\Debug\CadSectionTool.dll`
- net48 Release：`bin\Release\CadSectionTool.dll`
- net8 Release：`bin\Net8Release\CadSectionTool.dll`

当前锁版 MD5（完整值见 `selfcheck.py` 的 `EXPECT_MD5`）：net48 Debug `85f26f86…`、net48 Release `f9b407da…`、net8 Release `0ed55a7bc3be7660978d467995edb186`。三目标 0 错 0 警。（V3.42.0 数据 I/O 与地质正确性 9 项 2026-12-22 重锁）

### 7.2 编译期注意

- net48 工程 `Deterministic=true`、`PlatformTarget=x64`、`AcadDir` 按 2016→2026 顺序探测，且每个条件都带 `'$(AcadDir)' == ''`，避免后来的条件覆盖已探测到的低版本。
- net8 工程 `EnableDefaultCompileItems=false`，所有 `.cs` 显式列出（与 net48 共用源码）；`GenerateAssemblyInfo=false`（版本来自 `Properties\AssemblyInfo.cs`）。
- `NoWarn` 屏蔽 `CA1416`；`MSBuildWarningsAsMessages` 把 `MSB3277` 降为消息（AutoCAD 2026 的 WindowsBase 8.0 与 net8 ref pack 的 4.0 统一提示，运行时无影响）。
- 单测工程在 `Tests\UnitTests.csproj`（net10.0），产物 `Tests\bin\Release\net10.0\CadSectionTool.UnitTests.exe`，可直接运行。

---

## 8. 测试与门禁体系

### 8.1 总门禁 `selfcheck.py`（10 gate）

```bat
cd /d D:\TRAE\CADPM_C#
python selfcheck.py
```

| # | Gate | 判定要点 |
|---|---|---|
| 1 | `BUILD_NET48_DEBUG` | 0 错 0 警（锁版模式为静态复核） |
| 2 | `BUILD_NET48_RELEASE` | 同上 |
| 3 | `BUILD_NET8_RELEASE` | 同上 |
| 4 | `UNIT_TESTS` | `passed == 1892 && failed == 0`，退出码 0（与 `release.json` 单一真源一致） |
| 5 | `VERSION_SYNC` | 15/15 触点一致 + A1–A5 护栏 + 负号回归 + Esc/重复面板护栏；4 份 `PackageContents.xml` 各 23 HelpTopic 与手册锚点一致 |
| 6 | `UI_LAYOUT_AUDIT` | 危险锚点、关键方法、V3.20.4~V3.20.6 修复源码接线 |
| 7 | `PROBE_LAYOUT` | 主面板四宽度 + 停靠三高度 + 旧探针 14 PNG |
| 8 | `PROBE_FULLUI` | `sync_probe_sources.py` → 编译 `FullUiProbe.csproj` → 运行 exe；断言 **12 Form / 35 PNG / ALL_OK=True** |
| 9 | `RENDER_SUITE` | 36 份绘制指令 JSON → 出图 + QC；36/36 逐位一致，重叠对 54 / 严重 24（等于允许上限，回退即 FAIL） |
| 10 | `PROBE_DUALSESSION` | 真实产品服务驱动 7 场景 A/B 会话隔离 + 7 项故障注入对照，全通过且注入有效 |
| 11 | `DLL_MD5_LOCK` | 三目标 DLL 的 MD5/大小与 `release.json` 锁版一致 |

- 开关：`--no-build`（锁版模式等价）、`--no-probe`（跳过依赖桌面会话的 7/8 号探针）、`CADPM_ALLOW_REBUILD=1`（恢复真实构建，需重新取锁）。
- 输出：`selfcheck_out\gate_run.log`（人类可读）、`selfcheck_out\build_result.json`（机读）、`selfcheck_out\probe_fullui\`、`selfcheck_out\render_suite\`。
- 综合结论：`PASS` / `PASS(partial)`（有 SKIP）/ `FAIL`；退出码 FAIL→1。
- 门禁自身也有自检：实际 gate 数 ≠ `EXPECT_GATES=11` 时即便各项 PASS 也判 FAIL，防止漏跑。

**当前基线**：`PASS=11 / FAIL=0 / SKIP=0`，综合 `PASS`。

### 8.2 单测

- 数量：**1892**，failed 0（`Tests\Program.cs`）。
- 覆盖：V3.21~V3.39 各轮修复的回归断言、A1–A5 加固、`NumericOnly` 负号、Esc 顶层短路、`DisposeHostInstances` 三件套、命令目录一致性等。
- 直接运行：`cd D:\TRAE\CADPM_C#\CadSectionTool && .\Tests\bin\Release\net10.0\CadSectionTool.UnitTests.exe`。

### 8.3 真机验证（不可由离线门禁替代）

已在父目录沉淀多套脚本：NETLOAD 加载（含未签名安全警告处理）、GUI 自动化、逐窗口截图、模态/非模态可操作性、真实用户工作流走查、后台无干扰模拟。

**真机自动化踩坑（重要）**：

1. 未签名 DLL 每次 NETLOAD 都会弹「安全性 - 未签名的可执行文件」，需点**「加载一次」**；按钮是 `#32770` 对话框的深层子控件，要用 `EnumChildWindows` 递归找，不是直接子级。
2. **停靠态承载 Form 不是顶层窗口**，用标题 `EnumWindows` 找不到（会误判 FAIL）。必须从 PaletteSet 递归 `EnumChildWindows`。
3. Esc 复测判据用**子控件数量 before/after + 截图白像素比**，不能用"标题窗口是否存在"。白屏时白像素接近 100%，正常 UI 约 17%。
4. 投递按键用 `WM_KEYDOWN/WM_KEYUP`；操作 CAD 窗口前需 `AttachThreadInput` + `BringWindowToTop` + `SetForegroundWindow` + `Alt` 键激活。
5. CAD 退出时可能出现 Fail Fast 弹窗（已知宿主行为），需单独关闭；测试结束确认 `tasklist | grep acad` 为空，且按"不保存"丢弃测试图。
6. 天正 COM 有时静默失效，需先 `force_foreground`。

---

## 9. 部署与发布

### 9.1 安装

把对应 bundle 复制到 `%APPDATA%\Autodesk\ApplicationPlugins\`，重启 AutoCAD。首次输入命令时按需加载，也可 `NETLOAD` 指定 DLL。安装位置**不是** AutoCAD 安装目录下的 `Applications`（按旧位置手工复制会显示"未知命令"）。

### 9.2 一键部署（net8）

```powershell
powershell -File D:\TRAE\CADPM_C#\deploy_v3390.ps1
```

安全设计：无递归删除。staging 与 backup 用唯一时间戳名；交换是同卷两次原子 `Move-Item`；第二次失败会回滚第一次；幂等检查在创建 staging **之前**执行，空跑不产生残留。若 AutoCAD 仍在运行则 fail fast（避免 DLL 被占用）。备份放在 `D:\TRAE\CADPM_C#\_deploy_backup`（**不能**放在 ApplicationPlugins 内，否则第二个 `PackageContents.xml` 会触发重复程序集加载）。

### 9.3 版本一致性 15 触点

`selfcheck.py` 的 `VERSION_SYNC` 会核对：主面板标题、分组标题、地质窗、AssemblyInfo、Commands、批量窗、PackageContents、CHANGELOG、README、用户手册（10 项）+ 双 bundle 适用范围 + 4 份 PackageContents 的 HelpTopic 与手册锚点 + A1–A5 源码护栏 + 负号回归 + Esc/重复面板护栏。

### 9.4 冻结归档

当前冻结为 `Delivery_V3.39.0\验证资料\发布冻结_20261223_V355\`（旧 V353/V352/V351/V350 等保留不覆盖），含基线文档、证据副本、三目标 DLL 副本与 SHA256/MD5 清单；V355 冻结清单 10/10 哈希复核通过。复核口径：live `selfcheck_out\` 的日志因重跑门禁会变化（属预期），**权威冻结副本**在冻结目录内（`gate_run_final.log`、`unittests_final.log`、`unit_test_result.json`、`build_result.json`、`suite_qc_after.json`、`dual_session_probe.json`），按冻结副本与 release.json 摘要复核。

---

## 10. 关键设计决策与实现约定

| 主题 | 实现 | 位置 |
|---|---|---|
| 命令前缀（A1） | 统一 `._CMD` 归一化 | `Core\CommandDispatch.cs` |
| 进程级兜底（A2） | `AppDomain.UnhandledException` + `Application.ThreadException`，只记录不重抛，`Terminate()` 成对退订 | `Core\Commands.cs` |
| 配置热重载（A3） | UTC 写盘时间 + 字节数签名检测外部 JSON 修改，`CopyFrom` 就地重载，保持 `Current` 实例 | `Services\SettingsService.cs` |
| CSV 安全（A4） | 全字段双引号包裹 + 危险首字符前置制表符；带随机盐 SHA-256 哈希；审计 CSV 增加 Salt 行 | `Core\CassCsvText.cs`、`Services\CassAuditCsv.cs` |
| 负号修复（P1） | `NumericOnly()` 提取首个数值并保留负号（`H=-12.3m → -12.3`） | `Core\CassCsvText.cs` |
| Esc 白屏（A16） | `if (form.IsDisposed \|\| !form.TopLevel) return;` 短路，停靠子控件不 `Close()` | `UI\AcadDialogHelper.cs` |
| 重复面板（A16） | `DisposeHostInstances()` 先隐藏再逐成员释放；`Ensure()` 创建前调用；`IsActive` 加 `_host` 检查 | `UI\MainPaletteHost.cs` |
| 非模态 | 19 处业务 `ShowModal` → `ShowModeless` + `FormClosed` 回调读属性；`WindowModalPolicy` 语义反转为"仅系统对话框锁 CAD" | 各 UI 窗体 |
| 空图闸门（S1） | CSV 导入按里程重建 `ProfileVertices`，成图前空图闸门 | `Core\VbaProfileGenerator.cs`、`Commands\SectionToolCommand.cs` |
| 会话恢复（S2） | `RestoreDataIfMissing` / `PruneEmptyExcept` 防切图后数据脱钩 | `Core\SectionSession.cs`、`UI\MainPaletteForm.cs` |
| 折叠卡移除 | 用户反馈不好用，已整体删除（`UiModePolicy` / `btnUiMode` 不存在），默认完整 UI + A11 四步 | `Core\StepState.cs`、`UI\MainPaletteForm.cs` |
| 帮助可达 | 主面板【使用帮助】、F1 上下文、命令行 F1 → `HelpTopic` 锚点 | `Utils\HelpLauncher.cs`、`Core\HelpTopics.cs` |

---

## 11. 已知边界与挂账项（不要冒充已修复）

> 历史归档按 8 类归并（其中 Autoloader / 经典 Ribbon / 未签名合并为一类）；本表展开为 9 行以便逐项定位。

| # | 边界 | 状态 |
|---|---|---|
| 1 | 真实客户 CASS DWG | 已于 V346 用用户提供的标准 CASS 图件真机验收（识别点 9839 / 硬冲突 0 / 扫描异常 0）；未读取原始坐标，临时 CSV 已删除 |
| 2 | AutoCAD 2016 / 2020 / 2024 真机 | 2016/2020 本机无可用安装；2024 需 net48 bundle 单独部署；2026 net8 已走查 14/14 |
| 3 | 非 en-US 区域 CSV 小数分隔 | 已于 V345 用 Excel 16.0 de-DE 真机闭环：公式未求值、中文完整、数值不拆列 |
| 4 | Excel 重存 CSV 的公式注入防护 | 已于 V345 闭环：重存文件按产品导入契约复算 5/5 |
| 5 | A2 崩溃注入 | 未做故障注入测试 |
| 6 | 未签名 DLL | 每次 NETLOAD 弹安全警告（需点"加载一次"），未签名 |
| 7 | 天正 T30 Autoloader | 已于 V349.1 补 `<RuntimeRequirements>` 修复；用户实测经天正进 CAD2026 直接 `QP` 无需 NETLOAD |
| 8 | 经典工作空间 Ribbon 不显示 | 需先执行 `RIBBON` 命令 |
| 9 | 同步更新、路径参数化 | 规划项，未实施 |
| 10 | DPI 150% / 200% 与读屏现场 | V347 修停靠态字体尺度、V348 同构锁定加固、V349 加 DPI 变化治本+兜底；用户实测 150–200% 与切回 100% 均无偏差，读屏现场仍挂账 |
| 11 | V3.52 双击定位邻域自适应参数手感 | 用户已确认实测无问题 |
| 12 | V3.53 I1 / I3 真机复测 | 用户已确认实测无问题 |
| 13 | Win10 / 英文版 / 多版本 CAD 共存装卸载 | 主链路与脚本健壮性已按方案一补齐（B1/B2/A1/C1/C2/C3/A2），用户已确认整体实测无问题；A1 架构级双版本目录隔离仍待拍板 |
| 14 | V3.55 方案 C 文案单通道与 M01 整批拒绝 | 静态门禁 11/11、1892/0、FullUI 12/35 ALL_OK，现场 DLL 已同步 V355；主面板一次操作只响一条、空态 14 字不裁、三类 CSV 导入含错误行整批拒绝，待用户真机体验确认 |

另：停靠态 Esc 不关闭面板（设计如此，关闭用 PaletteSet 的 X）；CAD 退出时 Fail Fast 弹窗是已知宿主行为。

---

## 12. 历史坑与排查手册

| 现象 | 根因 / 正确处理 |
|---|---|
| `LibreOffice/WPS` 打得开但 Word 报"文件损坏" | Word 对 OOXML 是 xsd:sequence 强校验。带图表/图形的 docx 必须跑结构校验 + Word COM 真机打开验证（与本项目 DLL 无关，但项目文档交付时踩过） |
| net48 加载失败 / CS1705 | 用高版本 AutoCAD 引用编译。必须 `-p:AcadDir=refs\acad2016` |
| `dotnet run` 退出码 139 | 改为 `dotnet build` 后直接运行 exe |
| PowerShell 5.1 读 UTF-8 无 BOM 中文脚本乱码 | 脚本内避免中文，改由参数传入；`deploy_v3390.ps1` 全 ASCII |
| `xargs: environment is too large for exec` | 环境变量过大，改用 Python 或 shell `for` 循环枚举文件 |
| 三模式 DLL 加载误判 | 不要拿"窗口存在"当证据；用 DLL 内存映射 + 日志 + 命令回显多证据交叉 |
| 全界面探针"有图例无线" | 本项目不涉及 ArcGIS CIM，但若接手 GIS 侧：现场构造的 CIM 符号 Pro 画不出来，符号一律走 `.lyrx`，验证靠 Layout 渲染截图 |
| 用户说"彻底解决" | 不要只给方向，要给可执行步骤 + 证据 + 复测结论 |

---

## 13. 协作约定（用户偏好）

- 简体中文；**先给结论和证据，再给可执行的分步操作**。
- 系统排查：先跑命令取证据，用表格呈现"正常值 vs 实际值"，再下结论。
- 优化建议按优先级排序，标注预期效果与操作耗时。
- 涉及管理员权限：明确告知"需要你手动执行"，并给出可直接粘贴的完整命令。当前会话进程为 Medium 完整性，无法 UAC 提权（解锁账户、设置网络配置文件、读 Security/SMB 日志等必然失败）。
- 每次完成实质工作后，追加记录到工作区当日日志（append-only）。
- **隐私**：默认脱敏，只输出聚合数值；不主动读取敏感文件内容；优先本地方案，不引入云服务/在线工具。

---

## 14. 接手 AI 推荐工作流程

1. **只读开局**：先读 `README.md` → `CHANGELOG.md` 最近 3 节 → 本文件 §0 → 冻结基线文档。不要急着改代码。
2. **验证现状**：`cd D:\TRAE\CADPM_C# && python selfcheck.py`，确认 11/11 PASS、1892/0、12/35 ALL_OK。若失败，先判断是否因自己重跑导致 live 日志变化（见 §9.4）。
3. **定位问题**：按 §5.2 功能簇找源码；命令相关看 `CommandCatalog.cs` / `CommandDispatch.cs`；UI 生命周期看 `MainPaletteHost.cs` / `AcadDialogHelper.cs`。
4. **改动前**：向用户说明改哪个文件、为什么、影响面，等明确授权。
5. **改动后**：三目标编译 → 单测 → selfcheck → 若新增单测同步改 `EXPECT_UNIT_TESTS` → 重新取 DLL 锁 → `stage_delivery.py` → 部署 → 必要时真机复测 → 重新冻结归档。
6. **交付**：报告要含"测试步骤 / 结果 / 证据 / 是否仍可复现"；挂账项如实标注，不冒充已修复。

---

## 15. 关键路径速查表

| 用途 | 路径 |
|---|---|
| 代码根 | `D:\TRAE\CADPM_C#\CadSectionTool` |
| 总门禁 | `D:\TRAE\CADPM_C#\selfcheck.py` |
| 单测数量真源 | `D:\TRAE\CADPM_C#\selfcheck.py` → `EXPECT_UNIT_TESTS` |
| 单测源码 | `D:\TRAE\CADPM_C#\CadSectionTool\Tests\Program.cs` |
| 单测 exe | `...\Tests\bin\Release\net10.0\CadSectionTool.UnitTests.exe` |
| 完整修复记录 | `...\CadSectionTool\CHANGELOG.md` |
| 命令目录 | `...\Core\CommandCatalog.cs` |
| 命令归一化 | `...\Core\CommandDispatch.cs` |
| 主面板宿主 | `...\UI\MainPaletteHost.cs` |
| Esc 策略 | `...\UI\AcadDialogHelper.cs` |
| 配置服务 | `...\Services\SettingsService.cs` |
| CASS 文本/哈希 | `...\Core\CassCsvText.cs` |
| 权威交付 | `D:\TRAE\CADPM_C#\Delivery_V3.39.0` |
| 冻结基线 | `...\验证资料\发布冻结_20261223_V355\交付基线_V3.39.0_冻结版.md` |
| 部署脚本 | `D:\TRAE\CADPM_C#\deploy_v3390.ps1` |
| 安装说明 | `D:\TRAE\CADPM_C#\部署包\安装说明.md` |
| 问题归档与复测 | `D:\WorkBuddy\2026-11-04-15-02-45\CAD插件_问题归档与逐项复测报告_20261222.md` |
| 工作日志 | `D:\WorkBuddy\2026-11-04-15-02-45\.workbuddy\memory\2026-12-22.md` |

---

## 16. 证据与报告索引

父目录 `D:\TRAE\CADPM_C#` 顶层报告（部分为历史口径，引用时注意版本）：

- `产品需求文档(PRD)-CAD图切剖面工具.md`、`技术选型与系统架构设计.md`、`技术设计文档.md`（v1.0，历史）
- `测试流程.md`、`测试用例设计.md`、`需求测试追溯矩阵_V3.39.0.md`、`问题闭环总台账_V3.39.0.md`
- `性能基线报告_V3.39.0.md`、`C04性能口径取证报告_V3.39.0.md`、`C05C08补测报告_V3.39.0.md`
- `UI真机深度截图测试报告_V3.39.0.md`、`UI问题修复实施方案_V3.39.0.md`、`主面板宿主尺寸裁切修复报告_V3.39.0.md`
- `非模态反转_落地报告_20261211.md`、`模态交互改造_落地报告_20261211.md`、`程序集重复加载错误_修复报告_20261211.md`
- `项目剖析与交付改进方案_V3.39.0.md`、`未完成任务与后续迭代清单_V3.39.0.md`

工作区 `D:\WorkBuddy\2026-11-04-15-02-45` 本会话产出：

- `CAD插件_问题归档与逐项复测报告_20261222.md`（47 项归档，44 项不可复现、8 项挂账）
- `CAD插件体验差距评估与改进计划_20261221.md`、`CAD插件_全网开发思路与漏洞对照_20261221.md`
- `插件整体逻辑剖析与BUG清单.md`、`UI整体设计体检报告_20261221.md` / `_20261220.md`
- `后台多流程模拟验证报告_20261218.md`

---

**文档结束。** 若发现本文与源码/门禁脚本冲突，以**源码与 `selfcheck.py` 为准**，并请更新本文件。
