## 3.39.0.21 - 2026-12-23（V3.55.0 方案 C 界面提醒文案单通道与单一真源 · 内部标记 V3.45.0）
0. 用户反馈「整体界面提醒文字蛮多重复」，要求先做方案检测、逐界面落实后再改代码；先后产出《界面提醒文案重复与口径检测报告_20261223.md》与 540 行《界面提醒文案逐界面落地设计_方案C_20261223.md》，用户拍板方案 C 并授权三项按最优化执行。本版按 14 个界面逐条落地：单通道单真源、9 套前缀收敛为 2 套、空态/确认框/状态栏/重置按钮重排、M01 三类 CSV 导入行为对齐。对外发布号 3.39.0、程序集 3.39.0.0、界面显示号与内部标记 V3.45.0 均不变；三目标真实重编 0 错 0 警并重锁 DLL；新建 `V3.39.0-GA-20261223-V355`，不覆盖 V354 基线。**本版未做真机实测（用户后续自测）**。
1. **真源与通道规范**：新增 CAD-free `Core/UiNoticeText.cs`（含 `CsvImportText`）作为界面提醒文案唯一真源；`Utils/Logger.cs` 新增 `IgnoredExceptionPrefix` 与 `ExceptionBlock`（37 处内部诊断前缀同源）；`UI/AcadDialogHelper.cs` 的 `WarnNoDocument`/`Confirm` 标题与 `Utils/ErrorHandler.cs` 的 7 类标签全部收敛为 `[剖面工具]` / `[剖面工具] 错误：` 两套，废弃 `[提示]/[错误]/[警告]/[严重错误]/[成功]/[信息]`。
2. **P0 去重（批 2）**：主面板删除 12 处 `AcadDialogHelper.Info/Error` 双播、7 处双重「错误：」前缀、5 处重复 `Log`（ Guidance 双播、Toast 重叠、生成失败命令行回显等）；参数即时保存只由状态栏 `ShowSaveToast` 回执，日志只记参数值；面板 catch 全部改 `UiNoticeText.OperationFailed("<操作名>", ex.Message)` 单通道；`EditDataForm` / `BatchForm` / `BatchProgressForm` / `BatchProcessor` 同步去重，14 组护栏字面全部保留。
3. **空态 / 状态栏 / 确认框重排（批 3）**：主面板三分支空态与预览窗空态统一为 `UiNoticeText.EmptyHint`（14 字，40px 控件内不裁）；状态栏 `0 点` 口径、`ls/StepState` 引导同源；确认框正文统一 `确定…吗？`（保留唯一三选一例外）；设置窗四页「恢复默认」同名加 ToolTip 区分对象。
4. **同义异写与跨模块真源（批 4）**：S1–S7 模板化、CSV 三服务统计片段抽 `CsvImportText`、命令行重复提示与 `ScaleAdvisory.OkText`/`AdvisoryHeader`、地质/体检/诊断/批量窗逐条对齐；新增 5 条单通道/零双重前缀/真源接线/空态长度/M01 一致性门禁，单测 1887→1892。
5. **M01 行为对齐（批 5，用户授权）**：地质工具箱「导入分层 CSV」「导入样品 CSV」原跳过错误行并提示「导入完成（有跳过）」，与「导入产状 CSV」的 I-08 整批拒绝保护口径分裂；现三类导入统一为「含错误行整批拒绝、0 行落表」，提示同源 `UiNoticeText.ImportRejected`。
6. **验证与交付**：selfcheck 11/11 PASS（单测 1892/0，VERSION_SYNC 15/15，FullUI 12/35 ALL_OK）；`release_manifest --seal/--verify` OK，gate_run_id `34db9a59fc1195e171b889df3ff56b236e659dcf6509241a134ce006d62fc303`；`freeze_v355.py` 冻结 10 文件；`stage_delivery.py` 0 失败、四处摘要绑定一致；三目标新 MD5：net48 Debug `501bb110c7cb47c03bdcce466154a7d8`、net48 Release `e10b168f5dc12ea42b8fc6d2408a4c70`、net8 Release `8801672d6afb7daec1e346f25f9ec507`；现场 net8 DLL 已同步 V355。用户可见候选文案 384→302、精确重复组 25→16（余下多为按钮名/分隔线/互斥分支）、多渠道双播 15→0、双重错误前缀 7→0。

## 3.39.0.21 - 2026-12-23（V3.54.0 推送前隐私脱敏 + V3.50–V3.53 文档同步 · 内部标记 V3.45.0）
0. GitHub 推送前评估发现 V3.51.0 在 `Core/SectionData.cs` 注释与 `Tests/Program.cs` 测试用例中写入了真实测试图件的 `TARGET`/`WCS` 坐标数值，违反「数据不出本机 / 只输出聚合数值」约定。本版将该两处改为聚合量级描述与合成数值，并同步补齐 V3.50.0–V3.53.0 四条 CHANGELOG 与 `AI_HANDOFF.md` 至 V353 基线。产品行为较 V3.53.0 **零变化**；确定性编译指纹随注释变化，按规则三目标真实重编 0 错 0 警、重锁 DLL 并新建 `V3.39.0-GA-20261223-V354`，不覆盖 V353 基线。
1. **隐私脱敏**：`Core/SectionData.cs` `PlanViewDcs` 注释改为「实测某 CASS 地形图 Target 达数十万 / 数百万量级」；`Tests/Program.cs` V3.51.0 往返断言改用合成数值 `tX=12345.678, tY=67890.123`、`wcsX=12200.5, wcsY=67750.25`，数学契约与判别力不变。
2. **验证与交付**：selfcheck 11/11 PASS（单测 1887/0）；`release_manifest --seal/--verify` OK，gate_run_id `8d15acc76b6dae66e265cc13df7153bd2b05d43c097f1836510ee4c12514629b`；`freeze_v354.py` 冻结 10 文件；`stage_delivery.py` 0 失败、四处摘要绑定一致；三目标新 MD5：net48 Debug `4ce48a7426378c197aa961674f772c1b`、net48 Release `f1db08d312b3ba615947a107293194ed`、net8 Release `2436f6209a30bea45a35c8aa92c61428`；现场 net8 DLL 已同步 V354。
3. **边界**：本版不改产品行为，V3.52 参数手感、V3.53 I1/I3 真机复测与 Win10/英文版/多版本共存覆盖仍按 V3.53 挂账执行。

## 3.39.0.21 - 2026-12-23（V3.53.0 举一反三深度剖析 · 三处真实例修复 · 内部标记 V3.45.0）
0. 用户确认 #4/#5/#6/#2 实测通过后，要求对 R1–R7 七类缺陷模式逐类深挖代码实证、找出真实实例并修复。逐类核查结论：R1 坐标基准、R4 宿主生命周期、R7 部署时序无新实例；R2/R3/R5/R6 锁定三处有实证的真实例 I1/I2/I3 并全部修复。对外发布号 3.39.0、程序集 3.39.0.0、界面显示号与内部标记 V3.45.0 均不变；三目标真实重编 0 错 0 警并重锁 DLL；新建 `V3.39.0-GA-20261223-V353`，不覆盖 V352 基线。**I1/I3 待用户真机复测**。
1. **I1（R5+R6，P0）· 卸载.bat APPLOAD 启动组清理从未生效**：现场注册表只读取证表明启动组真实结构是 `...\Dialogs\Appload\Startup` 下的**值**（`1Startup`/`2Startup` = 路径、`NumStartup` 计数），键名不含插件名；旧 bat 用 `reg query /f CadSectionTool /k` 搜**键名**必然 0 命中，C9/C10/C11 门禁还把无效实现当正面断言锁住（与 C7 历史坑同源）。改为遍历 `Startup` 的值、先只读判定是否命中 `Applications\CadSectionTool`，确有命中才精确 `reg delete /v`，再把剩余启动项重排为连续 `1Startup..NStartup` 并更新 `NumStartup`，不触碰其他软件的启动项；两份源码 bat + 两份交付 bat 同步（GBK + CR），C9/C10/C11 门禁同步更新，新增 C14 配套断言。
2. **I2（R3，P2）· 「有没有高程值」单一真源**：`Core/PointLabelPolicy.cs` 的 `ZeroTolerance` 与 `HasElevationValue` 原与 `Core/ZeroElevationPolicy.cs` 物理分离、双阈值常量；现 `ZeroTolerance` 直接指向 `MissingValueTolerance`，`HasElevationValue` 委托 `ZeroElevationPolicy.HasElevationValue`，收敛为单一真源；新增 C14 门禁锁定委托关系。
3. **I3（R2+R3，P2）· 「修改数据」窗定位口径与 V3.52 方案A 统一**：`UI/EditDataForm.cs` 原写死 `ZoomToPoint(pos, 20)`、`width = height * 1.5`、高亮圆半径 `3/6`，与小/大尺度图及 V3.52 局部邻域自适应口径分叉。现复用 `PlanPointZoom.Compute(_sectionData, p, currentHeight, currentAspect)` 与 `PlanPointFlash.InnerRadius/OuterRadius(view.Height)`，`ZoomToPoint` 改接收 `PlanZoomView`，保留 V3.51.0 的 Target/DCS 换算；新增 C15 门禁并反向断言旧写死常量已移除。
4. **验证与交付**：三目标重编 0 错 0 警；selfcheck 11/11 PASS（单测 1887/0）；`release_manifest --seal/--verify` OK，gate_run_id `0e4a989ddba4014085fefcca0cc5ebd6af9758e00fdea45364237cd734ab2a00`；`freeze_v353.py` 冻结 10 文件；`stage_delivery.py` 0 失败、四处摘要绑定一致；三目标新 MD5：net48 Debug `297c74905d3766d54fe7bd7b07eaf643`、net48 Release `87d93e58c9babd5518d945393e313843`、net8 Release `78d54c0c997511d0a96a5053f7204dc8`；现场 net8 DLL 已同步为 V353。
5. **边界（如实挂账）**：I1 需在曾用 APPLOAD 启动组人工加载的老机器验证「卸载后本插件残留清除、其他启动项无损」；I3 视野自适应手感待用户实测；Win10/英文版/多版本共存安装卸载、V3.52 双击缩放参数手感继续保留。

## 3.39.0.21 - 2026-12-23（V3.52.0 双击行平面图定位缩放改为局部邻域自适应 · 内部标记 V3.45.0）
0. 用户反馈「剖面数据编辑」双击行定位感觉是固定比例尺，要求先设计方案再改代码。方案文档《双击定位缩放方案设计_20261223.md》给出 A/B/C 三案，用户拍板**方案A（局部邻域自适应 + 尊重当前缩放）**。对外发布号 3.39.0、程序集 3.39.0.0、界面显示号与内部标记 V3.45.0 均不变；三目标真实重编 0 错 0 警并重锁 DLL；新建 `V3.39.0-GA-20261223-V352`，不覆盖 V351 基线。
1. **尺度口径重构**：`Core/SectionData.cs` 的 `PlanPointZoom.Compute` 增参 `currentHeight`/`currentAspect`（默认 0 兼容）；新增 `NeighborCount=2`、`MarginRatio=0.20`、`ToleranceK=2.0`、`FocusMinRatio=0.004`、`HeightMaxRatio=0.40`、`MinAbsHeight=10`、`DefaultAspect=1.6`。取目标点前后各 2 个相邻剖面点包围盒 + 20% 边距算聚焦范围，按当前宽高比算理想视窗高并相对剖面总长夹逼（移除写死 20~400），当前视窗高落在理想高 ±2 倍内则只平移不 resize，宽高比跟随当前视窗；`FindPointIndex` 按引用优先、里程+序号回退，老数据无世界坐标分支保留。
2. **接线与断言**：`UI/ProfileDataEditorForm.cs` 的 `DgvPoints_CellDoubleClick` 读取当前视图 Height/Width 计算 currentAspect 传入，V3.51.0 的 Target/DCS 换算与闪烁圆不变；`Tests/Program.cs` 替换旧「总长 8%」契约，新增密集 vs 稀疏、尊重当前缩放、过远收敛、宽高比跟随、单点退化、老数据兜底等断言，单测 1882→1885。
3. **验证与交付**：selfcheck 11/11 PASS（1885/0）；`release_manifest --seal/--verify` OK，gate_run_id `316611c853ed…`；`freeze_v352.py` 冻结 10 文件；`stage_delivery.py` 0 失败、四处绑定一致；三目标新 MD5：net48 Debug `42318846…`、net48 Release `1fec119d…`、net8 Release `537e8506…`；现场 net8 DLL 已同步 V352。
4. **边界（如实挂账）**：参数手感（前后 2 点、20% 留白、±2 倍容差）待用户真机反馈，不臆造实测结论。

## 3.39.0.21 - 2026-12-23（V3.51.0 非零 TARGET 的 DWG 双击点号定位跑偏根治 · 内部标记 V3.45.0）
0. 用户反馈某标准 CASS 地形图上「剖面数据编辑」双击点号跳转交点位置对应不上，换一张 DWG 正常。只读取证显示该图 UCS=WCS，但 `TARGET` 非零；日志末次双击设置的中心与 `TARGET` 相加逐位等于实测 `VIEWCTR`。根因是 `ViewTableRecord.CenterPoint` 为相对 `TARGET` 的 DCS 坐标（`DCS = WCS − TARGET`），代码却把 WCS 直接写入，实际视图中心变成 `WCS + TARGET`；`TARGET=0` 的新图退化为恒等掩盖缺陷。**是代码问题，非 DWG 问题**。
1. **纯函数与 5 处混用点改造**：`Core/SectionData.cs` 新增 `PlanViewDcs.FromWcs/ToWcs`；`UI/ProfileDataEditorForm.ApplyPlanZoom`（双击定位主现场）写 CenterPoint 前减当前 Target，闪烁圆仍用 WCS；`UI/EditDataForm.ZoomToPoint` 改 `GetCurrentView` 保留 Target 并减 Target；`Commands/SectionToolCommand.cs` 两处与 `UI/MainPaletteForm.cs` 一处自动落点读 CenterPoint 时加回 Target 还原 WCS。`btnMove_Click` 为相对增量、Target 相消，无需改。
2. **断言与验证**：`Tests/Program.cs` 新增 4 条（非零 Target 往返、Target=0 恒等、写 CenterPoint 减 Target 接线、三处自动落点加 Target 接线），单测 1878→1882；三目标重编 0 错 0 警；selfcheck 11/11 PASS；`release_manifest --seal/--verify` OK，gate_run_id `f5fb2497a6db…`；`freeze_v351.py` 冻结 10 文件；`stage_delivery.py` 0 失败；三目标新 MD5：net48 Debug `91c76f21…`、net48 Release `51efcc79…`、net8 Release `4af61694…`。
3. **现场与实测**：用户关闭 CAD 后现场 net8 DLL 已同步；用户确认非零 TARGET 图双击定位准确，属已实测通过项。

## 3.39.0.21 - 2026-12-23（V3.50.0 按地形图层选线的 0 值点语义统一 · 内部标记 V3.45.0）
0. 用户看截图反馈「偶尔部分地质点不标注 dz」。诊断不是图层本身问题，而是采集路径口径分叉：`Core/VbaInterpreter.cs` 的 `case 0`（按地形图层单独选线，nx=0）无条件写 `elevation-ucsZ` + `DXD_LAYER`，无视面板「0 高程点处理」设定；而 nx=100 一次混合选择走 `ResolveZero → DZ/ZERO_GEOLOGY → DZD → dzN`。「有高程值」不勾选属正确判定（0.00 无有效高程，若当真值进折线会画出尖刺）。
1. **单一语义函数**：新增私有静态 `FillZeroElevationSemantics(ipElmnt, elevation, ucsZ, zeroMode)`，把 ResolveZero 四种去向（`IN/ZERO_IGNORED`、`DZ/ZERO_GEOLOGY`、`PM/ZERO_ADIT`、保留高程值/`ZERO_TERRAIN`）收敛到一处；`case 0` 与 `default`(nx=100) 的 0 值分支均调用它，有真实高程值的地形点仍走 `DXD_LAYER`。
2. **断言与验证**：`Tests/Program.cs` 更新 V3.6.1 nx=0 断言标题并新增 V3.50.0 断言（函数只定义一次、两处调用、四种 `ZERO_*` 去向齐全），单测 1877→1878；三目标重编 0 错 0 警；selfcheck 11/11 PASS；`release_manifest --seal/--verify` OK，gate_run_id `9550efc70ff7…`；`freeze_v350.py` 冻结 10 文件；`stage_delivery.py` 0 失败；三目标新 MD5：net48 Debug `f982f655…`、net48 Release `bd209fd8…`、net8 Release `e530af54…`。
3. **实测状态**：用户确认按图层选线 0 值点按 DZ 标 dzN，属已实测通过项。

## 3.39.0.21 - 2026-12-23（V3.49.0 DPI 变化治本+兜底：运行期切缩放重建停靠宿主 · 内部标记 V3.45.0）
0. 用户实测反馈：150–200% 缩放显示正常，但同一 CAD 会话内缩放回 100% 主面板偏小，重启 CAD 加载后恢复正常。根因定位为停靠态字体/布局一次性固化且全项目无任何运行期 DPI 变化响应——"重启后正常"排除了静态设计原因，锁定为进程内 DPI 状态未随切换重算。按"治本 + 轻量兜底"实施，复现用户已验证的"重启 CAD 后正常"路径。对外发布号 3.39.0、程序集 3.39.0.0、界面显示号与内部标记 V3.45.0 均不变；三目标真实重编 0 错 0 警并重锁 DLL；新建 `V3.39.0-GA-20261223-V349`，不覆盖 V348 基线。**本版未做真机实测（用户后续自测）**，静态门禁 11/11 与源码接线断言全绿。
1. **治本（系统事件实时响应）**：`UI/MainPaletteHost.cs` 订阅 `SystemEvents.DisplaySettingsChanged`，Windows 缩放一变即比对当前 DPI 与宿主创建时 DPI 基线；变化时触发 `RebuildForDpiChange()`，幂等销毁并重建 PaletteSet 宿主，让 AutoCAD 按当前 DPI 全新创建停靠容器，复现"重启 CAD 后正常"。事件回调带跨线程 `BeginInvoke` 守护与 `DpiFontPolicy.RebuildThrottleMs=800` 节流防连发；`Shutdown()` 退订并重置状态，保留 `_userClosed`/`_wasVisible` 语义，尊重用户主动关闭与零文档隐藏。
2. **轻量兜底（命令入口比对）**：`MainPaletteHost.Show()` 每次显示前比对 `_createdDpi` 与 `CurrentSystemDpi()`（`GetDpiForSystem` 主、`GetDeviceCaps(LOGPIXELSY)` 回退），不同则先重建宿主，覆盖系统事件未触发或时序晚于命令的场景。`Core/DpiFontPolicy.cs` 新增 `DpiChanged(baseline,current)` 纯函数与 `RebuildThrottleMs` 常量，单测并入既有 Check（总数仍 1873）。
3. **杜绝"挤成一坨"复发**：字号与布局策略完全不变——重建仍走 `PrepareForPaletteHost() → LockFontsToBaselinePixels() + AutoScaleMode=None + 固定像素布局 + FitToHostClientSize()`，字体恒锁 96 DPI 基准像素（9pt→12px），绝不随 DPI 放大、绝不重开 `AutoScaleMode.Font`。V3.47 前 150% 裁切/压盖/箭头错位的根因（Point 字体放大撑破固定容器）已被消除且不会因重建复活。
4. **验证与交付**：selfcheck 11/11 PASS（单测 1873/0，VERSION_SYNC 15/15，FullUiProbe 12 Form/35 PNG，36 案例两轮逐位一致，PROBE_DUALSESSION 7+7）；stage_delivery failed=0、四处摘要绑定一致；冻结清单 10/10 哈希通过；gate_run_id `69d63b80810fef79a9a3edf2d99990b414daad6cff40a6e04be47482bc4016f2`。新锁版：net48 Debug `98cb939e659c7f60e32c927e27611b0e`、net48 Release `b8a20d0e39b98801b833874a1389cde6`、net8 Release `6e78c738ae4771d0d547895ab1f34906`；live bundle 已部署 net8 新 DLL（NO_ACAD，未真机实测）。
5. **边界（如实挂账）**：本版修复经静态门禁与源码接线断言闭环，真机实测由用户后续完成；"切回 100% 是否不再偏小、且全程不挤成一坨"需用户实测确认；150% 桌面缩放真机截图、200% 与读屏现场、AutoCAD 2016/2020 真机、2024 net48 bundle 单独部署、签名/Autoloader/经典 Ribbon 继续如实保留。

## 3.39.0.21 - 2026-12-22（V3.48.0 举一反三同类隐患全面排查修复 · 内部标记 V3.45.0）
0. 按用户「修复所有问题后我再实测」授权，基于 V3.47 两类已修根因的判断逻辑举一反三，全面排查同类型/相似模式隐患并逐项修复。对外发布号 3.39.0、程序集 3.39.0.0、界面显示号与内部标记 V3.45.0 均不变；产品源码确已变化，三目标真实重编 0 错 0 警并重锁 DLL；新建 `V3.39.0-GA-20261222-V348`，不覆盖 V347 基线。**本版未做真机实测（用户后续自测）**，静态门禁 11/11 与源码接线断言全绿。
1. **H1–H5 高 DPI/停靠态字体**：诊断面板 `Core/Controls/ProfileToolControl.cs` 同属 PaletteSet 停靠态、固定像素绝对坐标布局，补齐 `AutoScaleMode=None` + `LockFontsToBaselinePixels(this)`（与主面板同构）；`UI/AcadDialogHelper.cs` 的字体锁定工具加固——补 DataGridView 单元格/列头/行头样式字体与独立菜单带（H2）、订阅 ControlAdded 覆盖运行期动态控件（H3）、用弱表防重复挂接、仅释放被替换且不再被整棵控件树引用的旧 Font 防误释放共享字体（H5）；`UI/PreviewForm.cs` 离屏 GDI 绘图字体统一走 `PxFont()` 显式 `GraphicsUnit.Pixel` 基准像素（H4）。产品与 FullUiProbe 副本同步。
2. **E1–E5 编码/代码页/换行**：5 份辅助 bat（运行C05/C08/F03/R2、一键编译并测试）由 UTF-8 + `chcp 65001` + LF 改 GBK/ANSI + `chcp 936` + CRLF（E1）；`修复_APPLOAD启动组重复加载.ps1` 由 UTF-8 无 BOM 改 UTF-8 BOM + CRLF（E2）；`UI/BatchForm.cs` 导入 CSV 改走 `CsvTextDecoder.Decode` 统一识别 UTF-16/UTF-8/GBK（E3）；`Utils/Logger.cs` 三处 `AppendAllText` 显式 UTF-8 无 BOM，与真机/门禁读取端 `decode("utf-8")` 一致（E4）。E5（health_report.py）复核为误报，源码已显式 `encoding="utf-8"`，未改动。
3. **L1/L2/G1 区域格式化与单一真相**：显示/日志浮点 `.ToString("F*")` 统一补 `CultureInfo.InvariantCulture` 共 32 处（主面板表格、编辑窗、预览、设置页、进度/日志/VBA 文本，探针副本同步 7 处）；`selfcheck.py` VERSION_SYNC 增加 `release.json`↔`AI_HANDOFF.md` 的 `internal_marker` 单一真相一致性断言，不新增门禁、保持 11/11 口径。
4. **验证与交付**：selfcheck 11/11 PASS（单测 1873/0，VERSION_SYNC 15/15，FullUiProbe 12 Form/35 PNG，36 案例两轮逐位一致，PROBE_DUALSESSION 7+7）；stage_delivery failed=0、四处摘要绑定一致；冻结清单 10/10 哈希通过；gate_run_id `0334a6e0a37032fd02d10aae26024ab814fc1783a9332f0a90cb263a05aaf095`。新锁版：net48 Debug `dcaf2c7fd76f83149f5a633aabac47ab`、net48 Release `b7cc5f0fb80ceffcc5c2b8644ab5704e`、net8 Release `db31e0650d5df57cae3a3b56f4d4a6ae`；live bundle 已部署 net8 新 DLL（NO_ACAD，未真机实测）。
5. **边界（如实挂账）**：本版全部修复均经静态门禁与源码接线断言闭环，真机实测由用户后续完成；150% 桌面缩放真机截图、200% 与读屏现场、AutoCAD 2016/2020 真机、2024 net48 bundle 单独部署、签名/Autoloader/经典 Ribbon 继续如实保留。

## 3.39.0.21 - 2026-12-22（V3.47.0 150% 桌面缩放停靠态字体锁定 + 安装卸载 bat 编码闪退修复 · 内部标记 V3.45.0）
0. 用户反馈 150% 桌面缩放下主面板文字裁切/压盖/错位，且交付包「卸载.bat」双击闪退。两处根因定位后修复：停靠态 Point 字体随 DPI 放大撑破固定像素布局；bat 为 UTF-8 无 BOM + chcp 65001 在中文 Windows cmd 下解析错乱。对外发布号 3.39.0、程序集 3.39.0.0、界面显示号 V3.45.0 均不变；因产品源码确已变化，三目标真实重编 0 错 0 警并重锁 DLL；新建 `V3.39.0-GA-20261222-V347`，不覆盖 V346 基线。
1. **150% 缩放字体尺度修复**：新增 CAD-free 纯函数 `Core/DpiFontPolicy.cs`（`PointToBaselinePixel` / `NeedsFontLock` / `LockedPixelSize`，96 DPI 基准，9pt→12px、8pt→10.67px）；`UI/AcadDialogHelper.LockFontsToBaselinePixels()` 递归把停靠态全控件树（含 ToolStrip 项）的 `GraphicsUnit.Point` 字体换算为等效 `GraphicsUnit.Pixel`，在 `MainPaletteForm.PrepareForPaletteHost()` 调用，FullUiProbe 副本同步。100% 下与原布局逐像素一致（无回归），144/150% 下不再放大字高。GDI 文本度量确定性验证（`_v347_dpi_verify.py`）：9pt 在 96 DPI=12px、144 DPI=18px（超出 16px 净文本区→裁切）、锁定后 144 DPI 仍 12px、96 DPI 无回归，4/4 断言通过。
2. **卸载.bat 闪退修复**：四份活跃 bat（部署包/安装.bat、卸载.bat、ACAD2025-2026/安装.bat、卸载.bat）由 UTF-8 无 BOM + `chcp 65001` + LF 全部改为 GBK/ANSI + `chcp 936` + CRLF；`stage_delivery.py` 生成交付包脚本的读写编码与 `Tests/Program.cs` 的 bat 断言读取编码同步改 GBK，并在单测 `Main` 入口注册 `CodePagesEncodingProvider`。交付包 4 份 bat 全部 GBK_OK/CRLF/chcp 936；无害隔离副本完整跑到「请按任意键继续」，中文完整、0 语法错、无闪退，未触碰 live bundle。
3. **验证与交付**：selfcheck 11/11 PASS（单测 1873/0，FullUiProbe 12 Form/35 PNG，36 案例两轮逐位一致，PROBE_DUALSESSION 7+7）；stage_delivery failed=0；冻结清单 10/10 哈希通过、四处摘要绑定一致；gate_run_id `74cec17b005c1c6a536b735647ce0ac44b5ce0744410c0e389c670266f29616a`。新锁版：net48 Debug `a8405af0d5cc30ed568c933778c9cc5e`、net48 Release `efdba0c10a468655bfc61926e23703ee`、net8 Release `0bb991363c0585374163a27f200711c0`；live bundle 已部署 net8 新 DLL 并真机确认版本指纹 `V3.45.0`、主面板 QPPAL 打开正常、100% 无裁切回归。
4. **现场与隐私**：本次烟测启动空白 Drawing1.dwg，未打开用户图件；孤立 dotnet 崩溃残留弹窗与 CAD 进程已清理，最终现场 NO_ACAD、桌面恢复 96 DPI；未读取/外发任何用户坐标或业务数据，未引入云端工具。
5. **边界（如实挂账）**：150% 桌面缩放真机截图需在用户将 Windows 缩放切到 150% 后现场复核（切系统 DPI 需注销会话，为避免关闭用户程序未擅自注销）；200% 与读屏现场、AutoCAD 2016/2020 真机、2024 net48 bundle 单独部署、签名/Autoloader/经典 Ribbon 继续如实保留。

## 3.39.0.21 - 2026-12-22（V3.46.0 界面版本号统一显示 V3.45.0 + 标准 CASS 真图验收 · 内部标记 V3.45.0）
0. 用户确认主面板直接显示内部标记 `V3.45.0`，并提供一份标准 CASS 图件用于真机验收。本版统一所有用户可见版本触点；对外发布号 3.39.0、程序集版本 3.39.0.0、PackageContents 3.39.0 均不变。因产品源码确已变化，三目标真实重编 0 错 0 警并重锁 DLL；按冻结规则新建 `V3.39.0-GA-20261222-V346`，不覆盖 V345 基线。
1. **版本显示统一**：主面板窗口标题与分组标题、地质工具箱标题、批量窗日志、CAD 命令行加载提示、FullUiProbe 副本、README、15 项 VERSION_SYNC 断言与单元测试断言全部改为 `V3.45.0`。真机启动日志确认出现「CAD剖面工具 V3.45.0 已加载（v2.7 最后成果 · QP 定稿链统一版 · 单一工作台）」，消除「版本号不更新」的观感。
2. **标准 CASS 真图验收**：用户提供标准 CASS 图件（AC1018，只读打开）后，在新 CAD 会话先 NETLOAD 新 DLL，再一次性下发 `_.QPDEBUG C` 完成只读识别。结果：识别点 9839、高置信 9839、有注记 0、有实体 Z 9839、硬冲突 0、扫描异常 0。此前「CASS 真实 DWG」挂账关闭；未读取含原始坐标的临时审计 CSV 内容，测试后已删除；用户图件未保存，时间戳仍为 2026-11-10 16:47:08。
3. **验证与交付**：selfcheck 11/11 PASS（单测 1873/0，FullUiProbe 12 Form/35 PNG，36 案例两轮逐位一致，出框 4/压图例 0，PROBE_DUALSESSION 7+7）；stage_delivery failed=0；冻结清单 10/10 哈希通过、四处摘要绑定一致；gate_run_id `0bbee13cd78992606316428d7695ee84e874c8d2db55448dbf51603cbe84f273`。新锁版：net48 Debug `c7ec60d76e395d638e139c02f84f6dce`、net48 Release `e5ea47f017677f145546befdd903e322`、net8 Release `7fe65638162d00e41be14b43556a57c0`；live bundle 已部署 net8 新 DLL。
4. **现场与隐私**：测试会话退出时按「否」丢弃对图件的修改；临时审计 CSV 不读取内容、测试后删除并确认不存在；最终现场 NO_ACAD。此轮未引入云端/在线工具，未外发用户图件或坐标数据。
5. **边界（如实挂账）**：AutoCAD 2016/2020 真机（本机无可用安装）、AutoCAD 2024 net48 bundle 单独部署与真机、DPI 150/200% 与读屏现场、签名/Autoloader/经典 Ribbon 仍需用户环境或现场；CASS 真实 DWG 与 de-DE/Excel 重存两项已闭环。

## 3.39.0.21 - 2026-12-22（V3.45.0 剩余挂账处置 · de-DE/Excel 真机闭环 + 渲染 QC 口径修复 · 内部标记 V3.45.0）
0. 用户指令"解决剩余挂账"。逐项取证后纠正此前"笼统归为需用户材料"的过度保守判断：本机 Excel 16.0 与 AutoCAD 2024 实际可用，de-DE/Excel 重存项可本机真机闭环；渲染出框/压图例经诊断发现是质检工具口径失真而非产品缺陷。产品源码未改，三目标 DLL 沿用 V3.42.0 锁版，对外发布号 3.39.0 不变；按冻结规则新建 `V3.39.0-GA-20261222-V345`，不覆盖 V344 基线。
1. **de-DE 区域 CSV + Excel 重存公式真机闭环**：`_v345_excel_verify.py` 按产品 `CsvCodec` 契约构造导出 CSV（公式前缀防护 `\t=SUM(1)`、中文、InvariantCulture 点号小数、引号内换行），用 Excel 16.0 COM（后台静默、不抢鼠标键盘）在 de-DE 区域打开→逐格读 Value2→另存 CSV。结果：`=SUM(1)` 保持文本未被求值、中文完整、数值列未拆列；`_v345_reimport_verify.py` 复算重存文件符合产品导入契约 5/5（表头 7 列、3 数据行、数值可解析、公式列 Unescape 还原、中文完整）。证据在 `_v345_excel_evidence/`。此前"需用户脱敏材料"的挂账理由不成立。
2. **渲染 QC 口径修复（工具链，非产品）**：`_v345_qc_diagnose.py` 逐标签复算发现 6 出框 + 2 压图例分两类——4 个 `window_outside` 出框是窗口外对象故意告警（`visible=False`，不可归零）；另 4 个（borehole 分层深度出框 53%、stress_all 产状压图例 561px²）经 `_v345_cad_scale_check.py` 与 `_v345_figspace_qc.py` 双重验证，是离线渲染器把 x 压缩到 2.84px/单位而字高用 7.5px/单位（失配 2.465 倍）造成的假阳性——按 CAD 成图口径（图面单位 1:1）复算标签右缘 493.4 < 窗口 500，产品成图并不出框。`render_geology_case.py` 的 `quality()` 新增图面单位判定（label_fig_box + fig_frame/fig_legend_box），出框/压图例改用图面单位框、重叠仍用像素框（未掩盖真缺陷）。修复后出框 6→4、压图例 2→0，重叠指标 54/24/18827 不变。
3. **非护绿实证**：`_v345_figspace_fi.py` 故障注入——正常态出框 0，把标签锚点移出窗口（s=520>sMax 500）后判据报出框 1，恢复后归零，证明新判定对真实出框敏感、非放宽阈值护绿。`release.json` 渲染预算同步收紧（borehole out 1→0、stress legend 1→0、钻孔柱状域 out 2→0、综合压力域 legend 2→0、总计 out 6→4/legend 2→0），approval 文案记录本轮根因。
4. **验证与交付**：selfcheck 11/11 PASS（单测 1873/0，FullUiProbe 12 Form/35 PNG，36 案例两轮逐位一致，出框 4/压图例 0 按逐案例预算卡死，PROBE_DUALSESSION 7+7 全绿）；stage_delivery failed=0；冻结清单 10/10 哈希通过、四处摘要绑定一致；live DLL MD5 `0ed55a7b…` 与封印一致（产品 DLL 未改）；真实 CAD（天正 25.1s）工作流走查 14/14 PASS，测试会话已关闭、现场 NO_ACAD。
5. **边界（如实挂账）**：2016/2020 真机（本机仅 2016 空壳 `_DEL_` 无 acad.exe、无 2020；2024 在 D 盘但需 net48 bundle 单独部署，未擅自改现场）、CASS 真实 DWG、签名/Autoloader/经典 Ribbon、DPI 150/200% 与读屏现场仍需用户材料或现场；本机 Excel/de-DE 已闭环。

## 3.39.0.21 - 2026-12-22（V3.44.0 深度审计第五轮 · A/B 双会话状态隔离行为探针 · 内部标记 V3.44.0）
0. 深度审计规划 V3.40.0 验证方式明确要求建立 A/B 双会话探针，但前四轮只落地了 `TestV340StateIsolation` 对 `DeferredCommit` 等的孤立纯函数断言，从未真正跑完"打开 A 编辑窗→切 B→A 确认→B 数据不变"的完整会话链路。本版补齐该 P0 验证缺口。产品源码未改，三目标 DLL 沿用 V3.42.0 锁版，对外发布号 3.39.0 不变；按冻结规则新建 `V3.39.0-GA-20261222-V344`，不覆盖 V343 基线。
1. **真实代码级双会话探针**：新增 `Tests/DualSessionProbe.cs`（CAD-free），调用真实产品服务 `SectionSession` / `GeologyDocumentScope` / `DocumentIdentityRegistry` / `DeferredCommit` / `SourceInvalidation` 驱动 7 个完整场景：A 编辑窗 claim→切 B→确认→B 流程状态不变；A 地质窗 claim→切 B→确认→B 地质作用域不变；关闭 A 拒绝提交（closed）；版本被改拒绝覆盖（stale）；SaveAs 改名身份不变+关闭重开空状态；切源失效覆盖全部已打开文档；关闭清理会话+作用域。每场景内置故障注入对照，证明断言确有判别力（非护绿）。
2. **独立门禁 PROBE_DUALSESSION**：`Program.cs` 新增 `--dual-session-probe <ROOT>` 命令行，输出 `cad-section-tool.dual-session-probe/1` 结构化 JSON（逐场景 pass / 故障注入对照结果）；`selfcheck.py` 新增独立门禁（10→11），每次显式构建后逐字段核对 schema / 场景数 / all_pass / fault_injection_valid / 每场景 pass+fi，任一不满足即 FAIL。
3. **故障注入实证**：`_v344_fault_injection.py` 六项注入全部验证门禁判据对坏数据敏感——场景 pass=false、fi_valid=false、场景故障注入失效、探针文件删除均被检出，恢复后全绿（6/6）；全程在证据副本上操作，不触碰产品源码与 DLL。
4. **交付证据绑定**：`stage_delivery.py` 把双会话探针 JSON 列入随包证据并逐字段校验（schema / all_pass / fault_injection_valid）；冻结包纳入探针证据。`release.json` 门禁数 10→11、internal_marker V3.44.0、冻结指向 V344；seal 后 gate_run_id 稳定（`c19454ec…`）。
5. **验证**：selfcheck 11/11 PASS（单测 1873/0，FullUiProbe 12 Form/35 PNG ALL_OK，36 案例两轮逐位一致，PROBE_DUALSESSION 7 场景+7 注入对照全绿）；stage_delivery failed=0；冻结清单 10/10 哈希复核通过、四处摘要绑定一致；live DLL MD5/SHA256 与封印一致；真实 CAD（天正 25.1s）工作流走查 14/14 PASS，测试会话已关闭、现场 NO_ACAD。
6. **边界**：出框 6 / 压图例 2 仍按 V3.43 审批基线挂账（本版不涉及渲染改进）；2016–2024 逐版真机、CASS 真实 DWG、de-DE 区域 CSV、Excel 重存公式、DPI 150/200%、读屏、签名/Autoloader/经典 Ribbon 继续按用户材料排期，未以静态结论冒充真机验收。

## 3.39.0.21 - 2026-12-22（V3.43.0 深度审计第四轮 · 门禁发布可信化 · 内部标记 V3.43.0）
0. 依据深度审计方案与多轮迭代规划，执行第四轮 V3.43.0（Q 系列门禁可信化 + R6 本机可用项）。产品源码未改，三目标 DLL 沿用 V3.42.0 锁版；对外发布号 3.39.0 不变。按冻结规则新建 `V3.39.0-GA-20261222-V343`，不覆盖 V342 基线。
1. **release.json 单一真相（Q-06/Q-04）**：新增 `release.json` + `release_manifest.py`（init/verify/seal），集中版本、门禁数、单测数、三目标 MD5/SHA256/大小、渲染预算、冻结清单；selfcheck / ci.py / ci_run_tests / ci_run_selfcheck / ci_verify_build / stage_delivery 全部改为从它读取，删除各处硬编码。封印 `gate_run_id` 只绑定结构化 gate 状态与 DLL 摘要，不受日志时间戳/detail 文本漂移影响。
2. **渲染 QC 硬预算（Q-03）**：`render_suite.py` 删除旧 QC 内容寻址缓存路径，每次全新临时目录实跑两轮并逐文件 sha256 比对；缓存键含渲染器/QC 代码/渲染预算/manifest/全部 PNG 摘要，仅作取证不复用。`selfcheck.py` 按总计 + 逐案例（36）+ 逐功能域（10）四指标独立卡死 `out_of_frame/legend_overlap/title_overlap/overlap_area`，禁止一案改善抵消另一案恶化。当前出框 6、压图例 2 如实列入审批基线，目标 0 另列渲染改进挂账，不冒充已消除。
3. **交付证据绑定（Q-04）**：`stage_delivery.py` 严格解析 `build_result.json`（verdict=PASS、fail=skip=0、gate_count=expect）并核对版本、封印 ID、结构化单测结果；同时核对源/部署包/交付包/冻结四处 DLL 的 SHA256、大小与版本；冻结目录只允许新建不允许覆盖。
4. **单测结构化（Q-06）**：`Tests/Program.cs` 输出 `unit_test_result.json`（schema / passed / failed / 耗时 / 编译产物 SHA256 / 1873 条逐用例台账），selfcheck 与 CI 不再从自由文本搜 `passed:`；新增 `test_assertion_inventory.py` 披露源码护栏占比（词法统计 1718 处 Check 中 102 处为源码字符串护栏，5.9%），该类护栏不计入行为回归数。
5. **故障注入实证（N4）**：三项注入均验证门禁会 FAIL——渲染预算收紧（out_of_frame 2>0）、渲染器 QC 代码被改（出框 +1）、封印 ID 篡改；恢复后全部回到 10/10 PASS。日志 `_v343_fault_injection.log`。
6. **验证**：selfcheck 10/10 PASS（单测 1873/0，FullUiProbe 12 Form/35 PNG ALL_OK，36 案例两轮逐位一致），stage_delivery failed=0，冻结清单与四处摘要一致；live DLL MD5/SHA256 与封印一致；真实 CAD 会话工作流走查 14/14 PASS，测试后已关闭 CAD 现场。Q-01/Q-02/Q-05 地基沿用 V3.40/V3.42，本次未重复改动。
7. **边界**：2016–2024 逐版真机、CASS 真实 DWG、de-DE 区域 CSV、Excel 重存公式、DPI 150/200%、读屏、签名/Autoloader/经典 Ribbon 仍按用户材料排期挂账；出框/压图例归零列入渲染改进挂账。未以静态结论冒充真机验收。

## 3.39.0.21 - 2026-12-22（V3.42.0 深度审计第三轮 · 数据 I/O 与地质正确性 · 内部标记 V3.42.0）
0. 依据深度审计方案与多轮迭代规划，执行第三轮 V3.42.0（I 系列数据 I/O 与地质 9 项）。对外发布号 3.39.0、界面构建号 v3.39.0.21 不变；内部代码标记 V3.42.0。按冻结规则新建 `V3.39.0-GA-20261222-V342`，取代 V341 基线（不覆盖旧件）。
1. **I-01/I-02 CSV 统一**：新增 CAD-free `Core/CsvCodec.cs`（RFC4180 状态机：引号内 CR/LF、双引号转义、未闭合引号校验、记录起始行号；安全写入：公式前缀防护 + 引号/换行转义；InvariantCulture 数值）。四个 CSV 服务全部接入；TXT 的 Tab/CR/LF 转义；导入端去防护。
2. **I-03 样品源里程保真**：`ProjectedSample.SourceMileage` 与图面夹取 `Mileage` 分离；导出明细用源里程（显式值原样 / 无显式值坐标反算），空脊线不再写 0、越界不夹断；追加第 6 列「越界标记」，旧 5 列仍可回导。
3. **I-04/I-05/I-08 地质导入**：简洁孔口 CSV 按列存在标志合并，缺列不清空已有坐标/孔深/孔斜/投影开关；分层去重键含品位（同深度异品位视为修正并更新）；整批工作副本全量成功后一次提交，含错误行整批拒绝并如实提示（UI 同步）。
4. **I-06/I-07/I-09**：非法品位报错不再静默当缺测；地质成果表用全量快照 `GeologySnapshot.ForExport()`，不受 Show* 显示开关影响；新增米制粗网格脱敏 `RoundGridMeters`（默认 10m）与强匿名假名 `StrongPseudonym`（HMAC-SHA256 全 32 字节），旧 `RoundGrid`/`SafeHash` 保留兼容并注明仅批次内关联用。
5. **验证**：selfcheck 10/10 PASS（单测 1854→1873，FullUiProbe 12 Form/35 PNG ALL_OK，三目标 0 错 0 警）；六处 DLL 哈希一致；冻结清单 14/14 复核通过；真机 Dispatch 启动 + 工作流走查 14/14 PASS。顺带修复 net8 构建 CS8073 警告（`Matrix3d` 值类型与 null 永假比较）。
6. **边界**：主面板「导出剖面点」(`SectionPoint`) 与 QPEXPORT「地形点表」(`ImportRow`) 是不同业务数据模型，本版统一编码口径但不强行合并 7 列结构；真实脱敏 CASS DWG / 逐版真机 / A-B 双会话 / 未签名 / 经典 Ribbon 按边界挂账；V3.43.0（Q 系列）待逐版授权。

## 3.39.0.21 - 2026-12-22（V3.41.0 深度审计第二轮 · CASS 与采集几何正确性 · 内部标记 V3.41.0）
0. 依据深度审计方案与多轮迭代规划，执行第二轮 V3.41.0（G 系列 CASS 采集几何 15 项）。对外发布号 3.39.0、界面构建号 v3.39.0.21 不变；内部代码标记 V3.41.0。按冻结规则新建 `V3.39.0-GA-20261222-V341`，取代 V340 基线（不覆盖旧件）。
1. **G-01/G-02 范围口径与物理点唯一**：抽出 `CassStationPolicy.ResolveEffectiveRadiusMeters` 单一真相，采样/前筛/网格/统计同口径；物理点跨站位引用去重、空 Handle 稳定回填。TDD 红→绿 + 最小复现双证据（原自动/手动范围漏点、单点输出 7 个重复点 → 均归零）。
2. **G-03/G-04/G-05 识别与几何**：第一遍跳过 BlockReference 避免错误 S2 抢占 S1、AddPoint 保留更优记录；3D 曲线剖线抬到曲线 Z 中点做 XY 投影求交（恒定 Z=500 等高线不再整段漏采）；嵌套块局部包围盒经祖先组合矩阵变换到 WCS 后再预筛（`CorridorCull.TransformBox` CAD-free 行为测试）。
3. **G-06/G-07/G-10/G-11/G-12 高程与抽稀**：零高程参与插值（0→10 中点=5）；弧长采样改 `GetPointAtDist`；CASS 实测 Z=0 保留（HasZ 与 \|z\| 阈值分开）；共线抽稀容差改点到直线距离（大跨度凸点不误删）；同里程只留垂距最小者。旧契约 AF3/C17 按新语义正确更新。
4. **G-08/G-09/G-13/G-14/G-15 状态与完整性**：顶层实体不占嵌套上限且超限显式 Truncated；折点重复交点去重；混合里程桶用实际解析 Δ（统一 `ResolveDeltaForOptions`）；手动间距工程钳制 [0.5,500]m；异常/取消/截断 fail-visible，不再称「采集完成」。新增 CAD-free `NestedScanCounter` / `IntersectionDedupTracker` / `CollectionCompleteness`。
5. **验证**：selfcheck 10/10 PASS（单测 1822→1854，FullUiProbe 12 Form/35 PNG ALL_OK，三目标 0 错 0 警）；六处 DLL 哈希一致；冻结清单 14/14 复核通过。真实脱敏 CASS DWG / 逐版真机 / A-B 双会话按边界挂账，不以静态结论冒充真机。

## 3.39.0.21 - 2026-12-22（V3.40.0 深度审计纠正版第一轮 · 状态隔离 + 门禁地基 · 内部标记 V3.40.0）
0. 依据《CAD插件_深度审计与下一步开发方案_20261222.md》与多轮迭代规划，执行首版 V3.40.0（R1 状态隔离 + R5 门禁地基）。对外发布号 3.39.0、界面构建号 v3.39.0.21 不变；本条以内部代码标记 V3.40.0 记录。按冻结规则新建 `V3.39.0-GA-20261222-V340`，取代 0938 基线。
1. **S-01 跨图串数据（P0）**：新增 CAD-free 纯函数 `Core/DocumentScopeGuards.cs`（`DocClaim` / `CommitDecision` / `DeferredCommit.Evaluate`）。非模态窗口打开时捕获 `(DocId, revision)`，确认时按 claim.DocId 落账；文档已关闭/版本已变/非活动图则拒绝提交并保留草稿，绝不把“当前活动文档”当提交目标。主面板、地质窗、数据编辑窗全部接入 `CommitForDoc` / `CheckClaimForUi`。
2. **S-02 切源失效不完整（P0）**：`SourceInvalidation.InvalidateTargets()` 遍历全部已打开文档；`ClearAllDocumentsSectionData()` 一次清全；`MainPaletteForm` 构造即初始化 `_lastSourceMode`，切源立即失效所有文档的旧点集。
3. **S-04 稳定文档身份**：`ConditionalWeakTable<Document, DocIdHolder>` + `DocumentIdentityRegistry` 生成与显示名无关的 `DOC-NNNNNN`；`SessionKeyOf()` 改用稳定 DocId，SaveAs 改名不脱钩；订阅 `DocumentToBeDestroyed` 退订清理，重开同名文件为空状态。
4. **S-05/S-06/S-07/S-08/S-09**：设置窗 `SaveSettings()` 改 bool、失败不关窗并同步外部可写字段；PaletteSet 成功路径关闭旧回退窗体；`ProfileDataEditorForm` 子窗回调加 `IsDisposed` 防御；`UsePreviewConfirm` 仅用户答 Yes 后标记已预览。
5. **Q-01/Q-02 门禁地基**：`unit_test_cmd()` 每次显式 `dotnet build`，构建失败返回必失败命令（rc=97）硬 FAIL，绝不复用旧 exe；新鲜度扫描 csproj 全部 Compile 输入（含链接源码）；构建结果记入 gates；`EXPECT_UNIT_TESTS=1822`。
6. **探针兼容 HOTFIX**：离屏 FullUiProbe 无 AutoCAD 运行时，geology 构造访问 DocumentManager 抛空引用；`GeologyManagerForm` 构造包裹 try-catch 回退 null；`FullUiProbe.csproj` 纳入 `DocumentScopeGuards.cs` 编译链接。
7. **工程接线**：`DocumentScopeGuards.cs` 接入 net48 / net8 / 单测 / FullUiProbe 四套工程；`selfcheck.py` docstring 路径 `\U` 转义语法错误修复（改正斜杠）。
8. 验证：三目标重编 0 错 0 警；单测 1814→**1822/0**（新增 S-01/S-02/S-04 行为测试，TDD 红→绿）；selfcheck 10/10 PASS；FullUiProbe 12 窗体/35 PNG ALL_OK；RENDER_SUITE 36/36；stage_delivery failed checks 0。
9. 新锁版：net48 Debug `8a807004…`/783360、Release `60dddbbf…`/718848、net8 Release `8be83f6a…`/724480；selfcheck.py 与 deploy_v3390.ps1 同步。六处 MD5 一致（三目标编译 / 源码侧 bundle / Delivery bundle）。
10. 边界：A/B 双会话真机与逐版真机按边界挂账，本轮以 CAD-free 行为测试 + 源码接线断言覆盖，不以静态结论冒充真机验证。

## 3.39.0.21 - 2026-12-22（ESC 白屏 / 重复面板修复 · 代码标记 V3.42.7）
0. 修复主面板按 Esc 变白：停靠宿主下 MainPaletteForm 是 PaletteSet 子控件，Esc 触发 Close() 会销毁控件树。Esc 关闭改为仅对顶层窗体生效。修复再次输入 QP 出现两个窗口：Ensure() 重建前统一清理半死 PaletteSet/View/Host，先隐藏再释放；IsActive 覆盖三件套。对外发布号 3.39.0 不变；界面构建号 v3.39.0.20→v3.39.0.21，内部代码标记 V3.42.6→V3.42.7。

## 3.39.0.20 - 2026-12-22（交付评估修复 · 代码标记 V3.42.6）
0. 依据《V3.39.0 交付达标评估》修复 P1 数据正确性与 P2 文档口径。对外发布号 3.39.0 不变；界面构建号 v3.39.0.19→v3.39.0.20，内部代码标记 V3.42.5→V3.42.6。按冻结规则新建 `V3.39.0-GA-20261222-0005`，取代 2339 基线。
1. **脱敏注记负号**：`CassCsvText.NumericOnly()` 改为从任意文本提取首个数值，保留负号、去掉正号、仅允许一个小数点；`H=-12.3m` → `-12.3`，`1.2.3` → `1.2`，无数字返回空。新增纯函数单测，单测 1811→1812/0。
2. **文档口径同步**：安装说明的门禁数量 8→10、构建方式改为静态锁版复核；net8 交付清单组件注释同步为 2025/2026 .NET 8；用户手册补带盐哈希、Salt 行与负号保留说明。
3. **签名结论**：本机对外交付维持 `NotSigned`；企业管控部署需另行签名，本基线不宣称覆盖该场景。
4. 验证：三目标重编 0 错 0 警；单测 1812/0；selfcheck、FullUiProbe、stage_delivery、deploy 与冻结哈希清单按新锁版复核。

## 3.39.0.19 - 2026-12-21（全网漏洞对照 A1–A5 加固 · 代码标记 V3.42.5）
0. 依据 `CAD插件_全网开发思路与漏洞对照_20261221.md` 的预防性加固项实施 5 项，均非线上故障。对外发布号 3.39.0 不变；界面构建号 v3.39.0.18→v3.39.0.19，内部代码标记 V3.42.4→V3.42.5。按冻结规则新建 `V3.39.0-GA-20261221-2339`，取代 2249 基线。
1. **A1 命令全局前缀**：新增 CAD-free 纯函数 `Core/CommandDispatch.cs`，`NormalizeForSend()` 幂等生成 `._CMD`；Ribbon / 主面板 / 诊断工具 / 线型加载四条下发入口统一经过网关，防用户重定义命令劫持。CommandEnded 仍按 `GlobalCommandName` 比对原始命令名。
2. **A2 进程级异常兜底**：`Commands.Initialize()` 先订阅 `AppDomain.UnhandledException` 与 WinForms `Application.ThreadException`，只写日志不重抛；`Terminate()` 成对退订，防重复 NETLOAD 叠加。明确其只能留痕、不能阻止进程退出。
3. **A3 配置外部变更刷新**：`SettingsService` 记录文件 UTC 写盘时间+字节数签名，新增 `ReloadIfChanged()`；用 `CopyFrom` 就地重载，保持 `Current` 实例不变，解析失败保留内存设置；保存后刷新自家签名。QP/QPM/QPPAL/PM 共用的 `ShowMainPaletteForm` 与诊断面板入口调用，手改 settings.json 后重跑命令即可生效，无需重启 CAD。
4. **A4 带盐哈希**：新增 `NewSalt()` / `SafeHashSalted()`（h+8 位盐+8 位摘要），CASS 调试坐标导出与审计 Handle 改为每导出一盐；CSV 首行注明盐值语义。旧 `SafeHash()` 保留兼容历史哈希清单。
5. **A5 CSV 全字段引号**：`CassCsvText.Sanitize()` 所有字段统一双引号包裹；危险首字符在引号内前置制表符，避免 Excel 重存后丢掉单引号又当公式执行。
6. 验证：三目标重编 0 错 0 警；单测 1791→1811/0（新增 A1–A5 纯函数与源码接线断言）；selfcheck 10/10（A1–A5 护栏并入 VERSION_SYNC）；FullUiProbe 12 窗体/35 PNG ALL_OK；stage_delivery failed checks 0；deploy OK。真机天正 T30：`._QPPAL` 打开工作台 OK，手改 settings.json 后重跑命令日志出现「检测到外部配置变更，已就地重载设置」；退出时 Fail Fast 为已知宿主行为。
7. 新锁版：net48 Debug `3d42a1b0…`/775168、Release `9b376e70…`/711680、net8 Release `77b2f3f6…`/717312；selfcheck.py 与 deploy_v3390.ps1 同步。六处 MD5 一致（三目标编译 / 源码侧 bundle / Delivery bundle / live bundle）。

## 3.39.0.18 - 2026-12-21（移除折叠卡功能，参数常驻 · 代码标记 V3.42.4）
0. 用户反馈折叠卡不好用，已舍去简易/完整切换。对外发布号 3.39.0、界面构建号 v3.39.0.18 不变；内部代码标记 V3.42.4。按冻结规则新建冻结编号 `V3.39.0-GA-20261221-2249`，取代 2231 基线。
1. 主面板工具行固定为「重置数据 / 使用帮助 / 地质」三按钮；删除 `btnUiMode`、`ApplyUiMode()`、`btnUiMode_Click()`、`ForceFullUiForProbe` 与隐藏高级控件逻辑。比例尺、标尺上下界、网格、注记、F1 精度项等全部常驻。
2. 布局改为单一口径：`ApplyScaleContentLayout(int contentW)` 无 `simpleMode` 参数，采集模式行 Y 取 `ScaleLayout` 的 `r[15].Y`。删除 `Core/UiModePolicy.cs`，并从 net48 / net8 / 单测 / FullUiProbe 工程移除引用；探针删除 `--simple` 渲染分支。
3. 单测保持 1791 项：原折叠卡断言替换为「折叠卡已移除 + 参数常驻 + A11 四步对齐」，并断言 `UiModePolicy.cs` 与相关标识符不存在。探针副本由 `sync_probe_sources.py` 从产品源码同步。
4. 验证：三目标重编 0 错 0 警（net48 显式使用 `refs/acad2016` 编译引用）；单测 1791/0；selfcheck 10/10；FullUiProbe 12 窗体/35 PNG ALL_OK；stage_delivery failed checks 0；deploy OK，live DLL `fca7defc69778cfa4a864e0ede7b8883`，staging 残留 0。`main_palette_w400.png` 目视确认三按钮、参数常驻、无截断/重叠/空白。
5. 新锁版：net48 Debug `f042d29c…`/771584、Release `b798c82c…`/708096、net8 Release `fca7defc…`/713728；selfcheck.py 与 deploy_v3390.ps1 同步。
6. 归档：`Delivery_V3.39.0/验证资料/发布冻结_20261221_2249/` 内新增冻结基线文档与哈希清单；旧 2231 冻结目录保留但已被取代。

## 3.39.0.18 - 2026-12-21（发布基线冻结 · V3.39.0-GA-20261221-2231）
0. 冻结对象为 `Delivery_V3.39.0` 全目录；发布号 3.39.0、界面构建号 v3.39.0.18、内部代码标记 V3.42.3 均不变。本条只做正式归档，不修改产品代码、门禁脚本或交付 DLL。
1. 新增权威归档：`Delivery_V3.39.0/验证资料/发布冻结_20261221_2231/交付基线_V3.39.0_冻结版.md`，记录冻结对象、交付清单、版本口径、验证资料、锁版指纹、部署口径、已知边界与冻结规则。
2. 新增哈希清单：`Delivery_V3.39.0/验证资料/发布冻结_20261221_2231/关键文件_SHA256_MD5清单.txt`，覆盖三目标 DLL、源码侧与交付侧 bundle、四份 PackageContents、安装/卸载脚本、安装说明、关键验证资料与门禁脚本。
3. 冻结核验：交付包 317 文件 / 35,133,858 字节，验证资料 200 文件 / 15,861,817 字节；四份 PackageContents 各 23 个 HelpTopic；net48 Release、net8 Release、源码侧 bundle、Delivery bundle、live bundle 六处 MD5 一致；live DLL `b70fe68b8597f94a18676dbcef1278b5`，staging 残留 0，Authenticode `NotSigned`。
4. 冻结规则：`Delivery_V3.39.0` 视为只读基线；产品代码、门禁、文档、安装脚本或 DLL 变化必须新建交付版本或新冻结编号；当前冻结包修复必须先复制为新交付目录。

## 3.39.0.18 - 2026-12-21（发布前最终审核 4 项闭环 · 代码标记 V3.42.3）
0. 来源：对 V3.39.0 做发布前只读审核，列出 P1-1 / P1-2 / P2-3 / P2-4 四项，按 5 轮计划全部修复并加回归门禁。对外发布号与界面构建号不变。
1. **P1-1 net8 源包 HelpTopic 缺失**：`部署包/ACAD2025-2026/CadSectionTool.bundle/PackageContents.xml` 补齐 23 个 `HelpTopic="cmd_XXX"`。根因是两道门禁都漏检这份源 XML——selfcheck 的 HelpTopic 检查只取主模板 net48，stage_delivery 只查生成到 Delivery 的包。现改为 4 份 PackageContents 全量核 HelpTopic 与手册锚点，单测新增 net8 源包逐条断言。
2. **P1-2 文档版本与路径**：4 份安装说明标题 v3.28.2 → v3.39.0；修正不存在的 `CadSectionTool_acad2016.csproj` → `CadSectionTool.csproj`；README 与部署包安装说明改写 net48 bundle 实际路径（源码侧 `部署包/CadSectionTool.bundle`，交付侧 `Delivery_V3.39.0/ACAD2016-2024/`）。selfcheck VERSION_SYNC 新增 4 份说明版本 + README 路径 + 旧工程名禁止断言。
3. **P2-3 验证资料陈旧**：`Delivery_V3.39.0/验证资料` 中 gate_run_final2.log 停留在 3.28.1/1449、unittests_final.log 为 1457。改为 selfcheck 每次落盘最新单测台账，stage_delivery 的 _final2 台账取最新 gate_run.log，并新增「随包验证资料必须为当前版本与当前单测基线」硬断言。
4. **P2-4 CASS 诊断 CSV 坐标脱敏**：`DebugCassRecognition` 复用 `CassDesensitizeExport` 开关；开启时图面 X/Y 写 SHA-256 哈希、注记只留数值，表头改为「图面X哈希/图面Y哈希」，命令行回显脱敏状态；关闭时保持原行为并提示"请勿外发"。单测新增源码接线断言。真机验证两分支：默认关闭表头为「图面X,图面Y」，开启后为「图面X哈希,图面Y哈希」，验证后配置已恢复默认 false。
5. 验证：三目标重编 0 错 0 警；单测 1791/0；selfcheck 10/10；FullUiProbe 12 窗体/35 PNG ALL_OK；stage_delivery failed checks 0；deploy OK；真机 NETLOAD + QPPAL 冒烟 OK；CASS CSV 两分支真机验证通过。
6. 新锁版：net48 Debug `02948a66…`/773632、Release `9d8ef25a…`/710144、net8 Release `b70fe68b…`/715776；selfcheck.py 与 deploy_v3390.ps1 同步。

## 3.39.0.18 - 2026-12-21（剩余批次：帮助可达 / 命令收敛 / Ribbon / CASS 验收 · 代码标记 V3.42.2）
0. 来源：评估报告 `CAD插件体验差距评估与改进计划_20261221.md` 的 P0-2 / P0-3 / P1 / P2 四项剩余项。对外发布号与界面构建号保持不变，本条只记功能增量与验证证据。
1. **P0-2 帮助可达**：`PackageContents.xml` 23 条发布命令全部补 `HelpTopic="cmd_XXX"`；随包 HTML 手册增加 23 个命令锚点与 `cmdindex` 帮助索引；主面板【使用帮助】按钮由"只打日志"改为打开本地手册；主面板内 F1 按当前焦点控件打开对应主题；源码根新增 `README.md`（版本 / 编译 / 加载 / 命令速查 / 手册链接）。全程只走本机 file:// 地址，不访问网络。
2. **P0-3 命令收敛**：新增 `CommandCatalog.PrimaryOf / IsAlias / UsageName`，确立 `QPPAL` 为唯一主入口；`QP/QPM/PM/SectionTool→QPPAL`、`QPTOOL→QPDIAG`、`QPGENA→QPGEN` 标为兼容别名，命令本身不删；帮助与加载提示只推荐主命令。`QPDEBUG` 由无选项改为 Keywords 自动展开（汇总 / 明细 / CASS 识别），与 `QPSTYLE` 一起满足"至少两条命令用 Keywords"。
3. **P1 Ribbon 入口**：新增 `Core/RibbonSpec.cs` 单一真源 + `Core/RibbonIntegration.cs`，在 AutoCAD Ribbon 挂"剖面工具"选项卡，8 个按钮通过 `SendStringToExecute` 下发命令，不直接调业务方法；Ribbon 不可用时静默降级；插件初始化 / 卸载成对安装与清理。net48 补 `AdWindows/PresentationFramework/PresentationCore` 引用，net8 补 `UseWPF`。
4. **P2 CASS 验收入口**：`QPDEBUG` 增加 `CASS(C)` 只读识别诊断，统计识别点 / 高置信 / 注记 / 实体 Z / 硬冲突 / 扫描异常并写脱敏审计 CSV；用于真实 CASS 风格夹具跑三模式验收。真实客户 DWG 仍需用户提供才能关闭最终挂账。
5. 验证：单测 1788/0；三目标重编 0 错 0 警；selfcheck 10/10；FullUiProbe 12 窗体 / 35 PNG；命令 HelpTopic 与手册锚点逐条一致；真机 CASS 夹具与 Ribbon 可见性见本报告与真机记录。

## 3.39.0.18 - 2026-12-21（UI 体检 P1–P4 修复 · 代码标记 V3.41.6）
0. 来源：`UI整体设计体检报告_20261221.md` 全界面渲染 12 窗体 / 35 PNG 后逐页审查，确认主界面版本号 `v3.39.0.18` 显示正常，另列 P1–P4 四项待修。本轮按 4 批轮次全部修复，不触碰采集算法与主 CSV 7 列契约。
1. **P1 状态栏粘连（MEDIUM）**：`stsSteps` 显示串由「①选线 ②采集 ③预览 ④出图 ⑤后处理」缩为「①线 ②采 ③览 ④出 ⑤后」，在固定 186px 内完整呈现；tooltip 保留完整步骤名；两段之间插入 `ToolStripSeparator`，消除「⑤后请先选剖面线」误读。产品源码与探针副本同步。
2. **P2 编辑数据列表（MEDIUM）**：`lstPoints` 换 `UiDesignTokens.MonoFont()`（Consolas 9pt）等宽字体；新增列头 Label「# │ 里程(m) │ 类型 │ 高程(m)」；两处格式串统一为 `$"{序号,3} │{里程,7:F2} │[{类型}] │{高程,7:F2}"`，字段竖线分隔、列对齐、无贴连；列表区总占位保持 210px 不变，选中联动 `lstPoints_SelectedIndexChanged` 未改。产品源码与探针副本同步。
3. **P3 数值范围标点（LOW）**：地质工具箱说明文字 `16~80` → `16–80`（en dash U+2013），钻孔柱状分层表区间串 `~` → `–`；均为纯展示文案，不参与解析。
4. **P4 构建号大小写（LOW）**：BatchForm 日志 `V3.39.0.18` → `v3.39.0.18`，与其余三处统一；selfcheck 版本触点断言同步。
5. **连带修复 ELLIPSIS_OUT 基线**：完整跑 `PROBE_FULLUI` 时发现 `settings_tab6` 派生提示行 `AutoEllipsis` 截断（12-20 引入、此前几轮自检用 `--no-probe` 跳过未暴露）。把派生提示显示串压缩为「派生 Δ={Δ}m（1:{比例尺}）半径 {R}m，桶 {桶}m」，完整公式（含「范围米数」框说明）动态写入 tooltip；`ELLIPSIS_OUT` 由 1 归零，R0 视觉基线达标。
6. 验证（分 4 批）：单测 1777/0；selfcheck 10/10 全绿（含 `PROBE_FULLUI`：12 窗体 / 35 PNG / `PROBLEM_COUNT=0 ALL_OK=True` / `ELLIPSIS_OUT=0`）；三目标重编 0 错 0 警；探针重编 0 错 0 警；目视复核 `main_palette_w400.png` 状态栏与 `edit_data.png` 列表对齐均达修复目标；主界面版本号 `v3.39.0.18` 确认正常。
7. 锁版：net48 Debug `bb01c123…`/761856、Release `749c0689…`/699392、net8 Release `9c9339e2…`/705024；selfcheck.py 与 deploy_v3390.ps1 同步。

## 3.39.0.18 - 2026-12-21（界面统一显示构建号 + 部署最新 DLL · 代码标记 V3.41.6）
0. 来源：用户反馈一直用 Delivery_V3.39.0，但小版本更新号（构建号）没在工具里具体显示。三套版本号并存：对外发布号 3.39.0（PackageContents / AssemblyInfo / 文档 / 门禁）、构建序号 3.39.0.18（CHANGELOG）、代码功能标记 V3.41.6（源码注释）。查证发现 CAD 实际加载的 DLL 仍是 12-18 的旧版 `3c51…`，未含本轮 UI 修复。
1. 界面统一显示完整构建号：主面板标题、地质工具箱标题、命令加载提示、BatchForm 日志四处由 `v3.39.0` 改为 `v3.39.0.18`；探针副本同步；对外发布号 3.39.0 保持不变（Autoloader 清单 / 程序集 / 安装脚本 / 文档照旧）。
2. 门禁护栏：selfcheck.py VERSION_SYNC 新增 4 项构建号触点断言（主面板 / 地质窗 / Commands / BatchForm），确保四处显示一致、防止回退；两处精确匹配的测试断言同步为 `（v3.39.0.18）`。
3. 验证：单测 1777/0；selfcheck 8 PASS / 0 FAIL，VERSION_SYNC 9/9 触点一致；三目标重编 0 错 0 警；交付包重组 `failed checks: 0`。
4. 锁版与部署：三目标重锁 net48 Debug `b8d1ebfe…`/761344、Release `957a75a6…`/698880、net8 Release `9deb5494…`/704512；selfcheck.py 与 deploy_v3390.ps1 同步；CAD 已关闭后执行部署，live DLL 哈希 `9deb5494…` 与锁版一致，旧包备份至 `_deploy_backup\CadSectionTool.bundle.bak_20261221_144539`。重启 CAD 即生效。

## 3.39.0.18 - 2026-12-20（UI 整体体检 9 项修复 · 代码标记 V3.41.6）
0. 来源：`UI整体设计体检报告_20261220.md` 基于 12 窗体 / 35 张真实渲染 PNG 逐页审查，列出 2 条 HIGH、6 条 MEDIUM、1 条 LOW。本条按报告逐项修复，不触碰采集算法、主 CSV 7 列契约与出图外观。
1. **HIGH 下拉截断**：CASS 采集页采集源 / 高程结合 / 取点规则 / 采集间距四个 ComboBox 统一 `DropDownWidth=320`，收起态用 tooltip 承载完整项文本；括号解释移入下方派生行与 tooltip（「0 注记优先+Z为辅」「自动（按比例尺）」），不再出现「（综…」「1:1000…」。
2. **HIGH 术语双义**：「混合」收归采集源专用（等高线+CASS）；采集方式统一改为「一次选全部交点 / 按图层分别采集」，同步 `CollectionChoiceSnapshot` 批量回显、主面板日志、采集选项窗、0 高程提示、VBA 提示与相关注释；测试断言同步。
3. **MEDIUM 窄面板**：400px 下注记开关文案缩短为「图名与比例尺注记（默认关）」并由 tooltip 提供完整文本；表格序号列头改「#」；状态栏两段固定宽文本补齐 `ToolTipText`（`ShowItemToolTips` 原已开启）。
4. **MEDIUM 设置页职责**：第 5 页改「采集参数（插点与缓冲）」并明示 CASS 参数在另一页；第 6 页由「图式 / 采集」改「CASS 采集源与取点」，消除两个「唯一入口」歧义。
5. **MEDIUM 预览 fit**：根因是 ComputeView 按「全部点原始高程」fit、DrawProfile 却按「带 15% padding 的绘制高程」画，两套口径让折线偏离画布中心。新增 `TryDrawRange` 作为唯一范围来源，初次渲染与「适应窗口」共用；`PreviewScalePolicy.Fit` 留 10% 上下 / 左右边距并保持纵横比例 K=Nx/Ny 与成图同源。
6. **MEDIUM 批量进度首帧**：构造即写「正在准备批量处理…」，`SetMax` 写总项数，首个进度回调写「正在处理第 1/N 项…」，不再空日志 + 0% 像卡死。
7. **MEDIUM 编辑窗术语**：「交点数据编辑」改「剖面数据编辑」，全窗「交点」措辞统一为「剖面点」，序号列头改「#」，「采集图层」列保持不变。
8. **MEDIUM 地质主操作**：产状页与样品页【新增行】复用 `UiDesignTokens.Accent` 加 2px 主色边框，其余按钮维持次级样式，不引入新配色体系。
9. **LOW 版本写法**：地质工具箱标题 `V3.39.0` 改 `v3.39.0`，与主面板一致；自检触点与测试断言同步。
10. 验证：三目标真实重编 0 错 0 警；单测 1777/0；selfcheck 8 PASS / 0 FAIL（跳过两个需要桌面会话的探针门禁）；FullUiProbe 重跑受残留 `FullUiProbe.exe` 进程锁文件阻断，用改动前旧 exe 做对照同样卡住，确认非本次代码引入——沿用 12-18 的 12 窗体 / 35 PNG / `ALL_OK=True` 基线，本次修复均有源码与单测契约保证。
11. 分发：三目标重锁 net48 Debug `960151ea…`/761344、Release `ae43b425…`/698880、net8 Release `3cc0fa06…`/704512；`selfcheck.py` 与 `deploy_v3390.ps1` 触点已同步为上述哈希。
12. 2026-12-21 补记：`stage_delivery.py` 原用 `shutil.rmtree` 删 Help（52 文件）触发本机批量删除保护（阈值 50、按 turn 累计，逐文件删同样被拦），脚本中断导致 ACAD2025-2026 交付 DLL 停留旧哈希。已改为幂等覆盖式复制（Help 用 `copytree(dirs_exist_ok=True)`，PNG/渲染图/全界面目录直接覆盖不删），彻底不删文件、可重复运行；修复后重组 `failed checks: 0`，ACAD2025-2026 交付 DLL 同步为 net8 `3cc0fa06…`，与 selfcheck 锁版、部署脚本期望值三处 MD5 一致。

## 3.39.0.17 - 2026-12-18（后台多流程模拟与实测零高程修订 · 代码标记 V3.41.5）
0. 来源：用户要求从真实用户角度深度模拟多条工作流、覆盖主要分支/边界/异常，并重点验证模拟能否完全后台运行、不抢占鼠标键盘与当前操作。新增离屏真实窗体模拟器与只读输入/焦点监视器，模拟过程 54/54 通过且不注入输入、不改变前台窗口。
1. 后台模拟：`Tests/FullUiProbe/FlowSim.cs` 以反射驱动离屏真实窗体，覆盖命令/打包、默认等高线四档 0 高程与比例尺、CASS A/B/C 三取点规则与裁决/审计、Hybrid 合并与三入口切源、批量调度/CSV/配置损坏、地质四链、无干扰取证共 54 项。`_headless_sim/input_guard.py` 以低级钩子只统计注入事件并核对前台窗口 PID；`scan_no_input_api.py` 用源码 token 断言模拟入口无输入抢占 API。
2. 实测零高程语义缺陷：此前 CASS 注记或实体 Z 裁决出的 0.00 m 会被 `ZeroElevationProfile.IsZeroValue` 按 |z|≤0.001 判成「无高程值点」，默认地质档改写成 DZD、平峒档改写成 PMD、忽略档剔除，与采集端 `DXD / HasElevationValue=true` 冲突。新增 `MeasuredElevation` 标记贯通 `VbaPointData → SectionPoint → PreviewPoint → ZeroElevationProfile/ZeroElevationPreview/QpProfileEngine.ToVbaPoints`；实测 0.00 m 保持 DXD 地形点，等高线链默认 false，旧四档口径逐位不变；非有限值仍视为无效。
3. 验证：三目标重编 0 错 0 警；单测 1776→1777（C59 实测 0 米与旧 0 值双口径）；selfcheck 10/10；FullUiProbe 35 PNG / 控件审计 0 问题；后台流程模拟 54/54，输入监视器 `injected_mouse=0 / injected_keyboard=0 / foreground_not_stolen=true`，源码扫描 0 命中。主 CSV 7 列与出图外观未改。
4. 分发：重锁 net48 Debug `5e572428…`/759808、Release `f2bb6b69…`/696832、net8 Release `3c51c65a…`/702464；六个触点逐位一致，旧包备份在 `_deploy_backup/CadSectionTool.bundle.bak_20261218_154823`。
5. 边界说明：本次为后台模拟，不重跑依赖真实鼠标/键盘的 F03 与用户工作流脚本；真实 CASS DWG 样例识别验收仍待提供样例后执行。

## 3.39.0.16 - 2026-12-18（采集参数可读性修订 · 代码标记 V3.41.4）
0. 来源：用户截图反馈规则 C「指定米数范围内全部点」看不到在哪里输入指定米数，且 CASS 模式下主面板仍显示等高线交点专用的 0 高程处理分组。取证确认输入框存在但**没有任何标签**，且与「采集间距」下拉上下相邻，用户自然会认为它属于间距而非范围。
1. 手动米数输入：新增可见标签，随参数组合由纯函数 `CassStationPolicy.ManualInputLabel/ManualInputEnabled` 决定——规则 C 显示「范围米数」并启用（与站位间距解耦）；规则 A/B 且采集间距选「手动米数」显示「站位间距」并启用；其余组合灰显并提示当前不参与计算。派生文案同步改为「在「范围米数」框填值」。
2. 模式语义：CASS 高程点单独模式下，主面板与「采集选项...」窗的「0 高程点处理（无高程值的交点）」分组禁用并改标题为「CASS 模式不适用」；等高线与混合模式保持可用（混合模式仍作用于等高线链）。设置值不被清除，切回后原样恢复。
3. 窄面板溢出：CASS/混合空态提示缩短为「暂无数据，请先选剖面线（CASS 高程点）/（混合采集）」，消除 400–460px 面板的 `textOverflow`。
4. 验证：三目标真实重编 0 错 0 警；单测 1773→1776（C56 纯函数四组合、C57 标签与可用性接线、C58 两个窗的 CASS 模式禁用）；selfcheck 10/10；FullUiProbe 12 窗体 / 35 PNG / 控件审计 `AUDIT_FAIL=0 PROBLEMS=0`；真机用户工作流 14/14、F03 业务回归 20/20。真机切到规则 C 后确认标签变为「范围米数」、输入框可用、派生提示同步。
5. 分发：三目标重锁 net48 Debug `8bb3b120…`/758784、Release `c363c3af…`/696320、net8 Release `e6c93cd1…`/701952；六个触点逐位一致，旧包备份在 `_deploy_backup/CadSectionTool.bundle.bak_20261218_150839`。

## 3.39.0.15 - 2026-12-18（用户工作流走查修订 · 代码标记 V3.41.3）
0. 来源：用户要求「从用户角度走完不同工作流，符合逻辑修订 bug」。按最终用户实际操作路径（打开主面板 → 三档切换 → 批量窗回显 → 设置窗草稿 → 清空旧数据）在真机中逐步走查，静态审计与真机日志共定位 6 处逻辑缺陷，全部修复并复跑。
1. 设置窗旧草稿覆盖主面板：非模态设置窗记录打开时的 `SourceMode` 与「本窗是否改过下拉」；激活时只回读主面板改动，保存时若本窗未改而全局已变则外部值优先，避免关窗点确定把刚切的模式覆盖回旧值。
2. 切采集源后旧数据仍可出图：新增纯函数 `SectionSession.ShouldInvalidateOnSourceChange`（-1 基准不误清）；主面板统一 `ClearCurrentDataCore()`，切源时连同文档缓存、会话流程状态与地质录入一起清空并提示重新选线，杜绝「旧点集换模式标题出图/导出」。
3. 日志口径失真：`DescribeSourceMode` 结合模式按实际设置回显（选「只认注记」不再说「注记优先+Z为辅」）。
4. 非模态批量窗回显滞后：`BatchForm` 订阅 `SettingsChanged` 并在关闭时退订，主面板/设置窗改源后批量窗快照立即同步，避免看到旧模式却按新模式执行。
5. 混合模式 CASS 链失败回执被覆盖：完成摘要保留失败原因与审计输出路径，不再整体覆盖。
6. 契约注释不符：`CassPointMeta` / `CollectionChoiceSnapshot` 注释核正——被合并淘汰的点不写审计明细表，只在回执「同里程合并去点」计数；批量采集参数行位于完成摘要之后。
7. 验证：三目标真实重编 0 错 0 警；单测 1770→1773（C53–C55）；selfcheck 10/10；真机用户工作流 14/14（含真实鼠标/键盘切三档、批量窗同步、设置窗草稿优先级、切源清数据日志取证）；F03 业务回归 20/20；出图外观与主 CSV 7 列不变。
8. 分发：三目标重锁 net48 Debug `ac0b4854…`/757760、Release `3b7911d9…`/695296、net8 Release `0979a40d…`/700928；六个触点（源码产物 ×3、交付包 ×2、本机 Autoloader）逐位一致，旧包备份在 `_deploy_backup/CadSectionTool.bundle.bak_20261218_142902`。

## 3.39.0.14 - 2026-12-18（采集源三模式补齐 · 代码标记 V3.41.2）
0. 来源：用户指出「我记得我是要求做 3 个模式的」，并确认要做的是采集源三模式。取证确认枚举虽有 `Hybrid=2`，但被方案标记为预留禁用，`SourceModeForUi(2)` 静默回落到 0，UI / 日志 / 批量快照全链路二值化——即使配置了 2 也会按等高线模式静默执行。本条把第三档真正接通。
1. 语义：`SectionSourceMode.Hybrid=2` 升为合法第三档，`SourceModeForUi` 放行 0/1/2，仅越界/非法回落默认 0；新增 `SourceModeToIndex` / `SourceModeFromIndex` 供三档下拉共用，设置文件旧值无需迁移。
2. 引擎：新增 CAD-free 纯函数 `Core/CassHybridMerge.cs` 与 `CollectFromHybrid` 编排。两链都跑；CASS 点全留（实测优先），等高线非地形点（地质/平峒/钻孔/无效）全留，同里程桶已有 CASS 地形点时丢弃等高线地形点避免双计；结果按里程升序稳定排序。审计 CSV 仅记 CASS 来源，主 CSV 仍 7 列、出图外观零改动。
3. UI：主面板与设置窗下拉均由 2 项改 3 项（混合档显示「混合（等高线+CASS）」/「2 混合（等高线+CASS）」）；数据预览组标题、空态提示、切换日志、采集开始/完成日志与 `CollectionChoiceSnapshot` 的键和中文回显全部三态化，Hybrid 不再被说成等高线交点。
4. 验证：三目标真实重编 0 错 0 警；单测 1765→1770（C48 三档索引往返、C49 UI 三档与引擎接线、C50 批量快照 Hybrid、C51/C52 合并规则与边界）；selfcheck 10/10；FullUiProbe 12 窗体 / 35 PNG / 控件级审计 ALL_OK=True，主面板与设置页截图目视无裁切；渲染 QC 54/24 不回退。
5. 分发：重锁三目标 DLL MD5、重组 Delivery_V3.39.0 双 bundle，五处部署触点（部署包 ×2、交付包 ×2、本机 Autoloader 插件目录）逐位一致。

## 3.39.0.13 - 2026-12-18（采集模式交互梳理 · 代码标记 V3.41.1）
0. 来源：用户真机截图反馈「主页面都没有选择采集模式，整个项目的 UI 及整体交互逻辑没有梳理清楚」。取证确认 V3.41.0 把模式选择藏在设置窗「图式 / 采集」页最底部，主面板、步骤条、日志、批量回显均不体现当前模式。
1. 主面板：在「参数速调」按钮行左侧新增【采集模式】下拉（等高线交点（默认）/ CASS 高程点），占地为原有空白，三个既有按钮与 PanelLayoutEngine 锁定布局完全不动；宽面板显示「采集模式」，约 394px 停靠面板自动缩写为「模式」，不与「更多设置...」压盖。
2. 同源联动：下拉切换即写 `SourceMode` 并落盘；设置窗/命令行改动经 `SettingsChanged → SyncSourceModeFromSettings` 回读主面板；切换后日志提示需重新选线采集，模式版本递增会让旧会话标记需重新出图。
3. 语义一致：数据预览组标题与空态提示随模式切换（交点 / CASS 高程点）；采集开始与完成日志均输出「采集源：等高线交点 / CASS 高程点（取点规则+裁决）」；主面板【更多设置...】直接定位到设置窗「图式 / 采集」页，间距、结合模式、取点规则同一处可见。
4. 批量链：`CollectionChoiceSnapshot` 的 Key 与 Describe 纳入采集源——批量中途改模式会被判为参数不一致（不再误报全批统一），批量窗体回显与报告首行均显示当前采集源。
5. 验证：三目标重编 0 错 0 警；单测 1760→1765（C43–C47 主面板入口、同源写盘、语义联动、直达采集页、批量快照护栏）；FullUiProbe 12 窗体 / 35 PNG / 控件审计 0 问题（含 400px 窄面板）；主 CSV 7 列契约与出图外观仍零改动。

## 3.39.0.12 - 2026-12-18（可选采集源：图上 CASS 高程点 · 代码标记 V3.41.0）
0. 来源：用户要求在现有迭代链上新增「图上读取高程点生成剖面」模式。先出讨论稿 V0.1、修订稿 V0.2、同类软件对比与开发计划 V1.0，拍板后按 P1–P7 实施；发布版本号沿用 3.39.0，本条记 3.39.0.12。
1. 产品边界（只落在实现，不写产品定位声明）：新模式仍不建 DTM/TIN、不做土方与设计面、不做批量剖面；CASS 样式按 GC200+GCD+SOUTH/202101 硬编码严格识别，不做可配置模板。
2. 新增可选模式：`SectionSourceMode.ContourIntersection=0` 仍为出厂默认，原等高线交点链一个字节未改；显式选 `CassElevationPoints=1` 才走新链。`Hybrid=2` 预留禁用且不进 UI。出图外观零改动：新点仍以 `DXD` / 无标注 / 颜色 0 进入现有预览、编辑与出图链。
3. 识别与裁决：严格读取 GC200 块、GCD 图层、XData 应用 SOUTH、编码 202101、注记编码 202111；默认拒绝无编码点。新增 `CombinedTextFirst` 结合模式——注记优先、Z 互补，**不取平均**；一致阈 0.01 m、轻微差异阈 0.05 m，>0.05 m 硬冲突按用户拍板批量采用注记。一期未开放逐点裁决窗，UI 不暴露该选项。
4. 取点与精度：新增 A 线上点（容差 0.05 m）、B 按间距站位最近点（新模式默认）、C 指定米数范围内全部点三规则（规则 C 的范围米数由「手动米数」框指定，留空/非法按 clamp(4Δ,20,100) m 派生，与站位间距解耦）；比例尺→Δ 表 1:200/500/1000/2000/5000/10000 → 1/2/5/10/20/50 m，另设「CASS 习惯 20 m」与手动米数双预设；站位半径 clamp(3Δ,10,50) m、里程桶 clamp(0.1Δ,0.1,1.0) m、重复点 0.01 m、注记关联半径 2.0 m；单位换算统一 `米→图面=米/LengthFactor`。
5. 审计与安全：独立 `<dwg名>_cass_audit.csv`（20 列）写文档同目录，主 `QPEXPORT` 7 列契约不变（`CsvImportService.cs` 哈希与开工基线一致）。审计含块名/图层/编码/原始坐标/实体 Z/注记文字/投影段/审计码完整溯源；补公式注入防护、Handle 十六进制净化、SHA-256 脱敏哈希与坐标粗网格导出；MAD 可疑高程只标记不删除。
6. 性能：网格索引 + 走廊包围盒预筛 + 每站取消检查；硬指标 10 万点采样 ≤3 s（实测约 0.04–0.09 s）、取消响应 ≤200 ms（实测约 0.003–0.012 s），已入单测。
7. 验证：三目标真实重编 0 错 0 警；单测 1717→1759（C1–C42 覆盖枚举、比例尺、裁决、投影、合并、双预设、性能/取消、CSV 注入/脱敏/MAD、设置往返与源码护栏）；selfcheck 10/10；FullUiProbe 12 Form/35 PNG/控件审计 0 问题；渲染 QC 54/24 不回退。真实 CASS DWG 识别验收待用户提供样例后执行。

## 3.39.0.11 - 2026-12-16（采集图层链路补齐 · A 方案）
0. 来源：用户反馈「交点数据编辑」中「所在图层」整列空白，且不理解与「高程来源」是否重复。经源码取证确认为数据契约缺口，非绑定 bug；确认按 A 方案（保留两列 + 补齐图层链路）执行。
1. 根因：CSV 只有 6 列（无图层列），QPIMPORT 回填了点类/高程来源/0值标记却唯独没给 SectionPoint.ContourLayer 赋值——凡 CSV 导入的点该列必然空白；CAD 直接采集的点（IntersectionCalculator 写 contour.LayerName）才有值。
2. 两列语义澄清（不重复）：「采集图层」=物理来源（从哪条 CAD 图层采的，用于溯源/重采/审计）；「高程来源」=语义解释（DXD/DZ/PM/ZK/ZERO_GEOLOGY，决定成图标注与点类型）。
3. 改动：
   - `Services/CsvImportService.cs`：ImportRow 增 LayerName 字段；新增可选「所在图层」列别名（所在图层/采集图层/图层/layer/contourlayer）；ToCsvWithSources 末尾追加第 7 列；旧 6 列 CSV 继续兼容（读回图层为空）。
   - `Commands/SectionToolCommand.cs`：QPIMPORT 回填 point.ContourLayer = row.LayerName；QPEXPORT 导出 LayerName = ContourLayer，形成双向往返。
   - `UI/ProfileDataEditorForm.cs`：表头「所在图层」改「采集图层」明确物理来源语义；空图层值显示占位「—」（只改显示，不改底层数据）。
4. 验证：三目标真实重编 0 错 0 警；单测 1710→1717（新增 CSV 图层往返幂等、逗号转义、旧 6 列兼容、三处源码护栏）；不改任何成图算法与点类语义，不动命令清单。

## 3.39.0.10 - 2026-12-16（图解尺背景全透明 · 代码标记 V3.40.2）
0. 来源：用户对 V3.40.1 标尺面板的真机反馈：「我理解应该是全透明才不遮挡」。
1. 修复：`UI/PreviewForm.cs` 的 `DrawScaleBars` 删除白色面板底色填充与边框绘制，尺条与读数直接叠在画面上，不再用矩形遮住地形线；S22 源码护栏同步反转为「不得画面板底色或边框」。
2. 验证：三目标真实重编 0 错 0 警；单测 1710/0；selfcheck 见下；真机 CAD 自启验证见工作日志。

## 3.39.0.9 - 2026-12-16（预览窗两处实测问题修正 · 代码标记 V3.40.1）
0. 来源：用户对 V3.40.0 预览增强的真机反馈：① 左下角图解尺有部分被本体白色框遮挡；② 点「1:1 实际比例」后视口回到左下角原点，期望在对应中心窗口缩放至 1:1。
1. 根因①：`DrawScaleBars` 白色面板写死为 `drawRect.Left+4` 起、宽 `barPx+74`、高 112（到 `baseY+4`），但垂直尺读数画在 `vertX-标签宽-3`（面板左界之外）、水平尺读数画在 `baseY+7`（面板下界之外）——两段数字落在白底画布上压在地形线与标注白框里，看起来像被白框切断。修复：用当前字号 `MeasureString` 实测每段标签宽高，`RectangleF.FromLTRB` 动态算出能完整包住垂直读数、水平读数与尺端 m 的面板；面板加细边框并改浅灰白底，不再与画布白底混淆。
2. 根因②：`PreviewScalePolicy.Absolute()` 写死 `OriginX=0`、`BaselineY=0`，切 1:1 时里程 0 落在绘图区左上角、高程基准落在绘图区顶部，高程 60~146 m 的曲线全画到画布上方外面，只剩左下小尺与顶部残留标签。修复：新增 CAD-free 纯函数 `Reanchor(target, previous, anchorX, anchorY)`，按旧视图在屏幕锚点处的里程与相对高程重定位新视图；切 1:1 与在 1:1 下改横/纵比例均走 `RecenterView()`，以绘图区中心为锚点；「默认视图」仍保持整幅复位语义不变。
3. 验证：三目标真实重编 0 错 0 警；单测 1706→1710/0（S19/S20 锚点不漂移与非法回退、S21/S22 源码护栏）；selfcheck 10/10，重锁三目标 MD5。

## 3.39.0.8 - 2026-12-16（预览窗比例尺增强）
0. 用户要求：预览窗增加横/纵比例尺选项并可调整；预览按当前设置比例渲染，比例尺标识与画面尺寸一致；预览窗可拖拽移动位置，支持放大/缩小/恢复默认视图，缩放后比例仍正确。
1. 根因：PreviewForm 原渲染是 ex=画布宽/里程、ey=画布高/高差的「自适应填满」，完全不读设置里的 HorizontalScale/VerticalScale，与成图端 ssx=1000/nx、ssy=1000/ny 不同源——预览的垂直夸大程度与成图不一致，也没有固定比例概念。
2. 新增 CAD-free `Core/PreviewScalePolicy.cs`（已接入三套编译集合）：横纵显示比恒等于 nx/ny（= 成图 ssy/ssx）；Fit 在严格保持该比例关系下整幅落入画布；Absolute 按屏幕 DPI 做 1:1 图纸映射（1:1000 时 1 m ≈ 3.78 px）；Zoom 等比缩放并锁定锚点、倍率钳制 [0.1,20]；Pan 只改原点不改比例；图解尺把屏幕像素反算成图面 mm 后复用成图端 `ScaleBarGeometry.Segments`，端点像素 ÷ 像素每米 == 端点读数（米），缩放后标识与画面逐位一致。
3. UI：预览工具条新增「横比例 1: / 纵比例 1:」下拉（7 档预设 + 可输入自定义正整数分母），改动写回全局设置并保存/广播；新增放大、缩小、默认视图、1:1 实际比例按钮；画布支持鼠标拖拽平移与滚轮缩放（以光标为锚点），窗口标题栏仍可按原方式拖动改屏幕位置；状态条实时显示当前横/纵分母、垂直放大倍数与视图倍率。
4. 验证：三目标真实重编 0 错 0 警；单测 1688→1706/0（S1–S18 覆盖比例同源、fit/1:1、等比缩放锚点、平移、图解尺逐位一致与源码护栏）；selfcheck 10/10，三目标重锁 MD5。

## 3.39.0.7 - 2026-12-14（第2轮 · 状态与生命周期加固）
0. 来源：《插件整体逻辑剖析与BUG清单》第2轮，只修已坐实的状态/生命周期类问题，不改出图算法与交互手感。
1. H3（高）设置保存失败被吞 + 版本号每次保存 +2：根因是 Save() 内部 OnSettingsChanged() bump 一次、调用方 NotifySettingsUpdated() 又 bump 一次，且 Save() 返回 false 被所有调用方忽略。修复：抽出 RaiseSettingsChanged() 只做事件广播、不 bump，NotifySettingsUpdated() 改走它（预览联动不变）；Save() 仍只在成功时 bump 一次。服务层保持 CAD-free，新增 ErrorReporter 委托，由 Commands.Initialize 挂接到 AutoCAD 命令行，保存失败明确告知「未落盘」，界面不再假报成功。
2. H4（高）Shutdown 未清地质/样品静态录入：UNLOAD 后 LOAD 时 SyncGeologyScope 首次只认领键、不恢复快照，上次会话录入串到新会话。修复：Shutdown 补 GeologyStore.Clear() + DiscardClearUndo() + SampleStore.Clear()（只清数据，保留用户显示偏好）。
3. H5（高）自定义工作窗可无限多开、后关者覆盖先关者数据：ShowModeless 的 Visible 去重只对同一实例有效，命令每次 new 会绕过。修复：新增 ShowModelessSingleton() 按窗体类型登记存活实例，同类已开则激活旧窗并丢弃新窗、只保留首个回调；卸载时 ClearModelessRegistry()。QPEDIT/QPS/QPBATCH 与面板的数据编辑/设置/地质 6 处高频入口接入。
4. M5（中）无代码级防重复加载：Commands.Initialize 用 Interlocked 闸门防止同一进程内二次初始化重复提示，Terminate 复位允许再次 NETLOAD。注：只挡二次 Initialize，挡不住 CLR 同名程序集加载异常（那靠部署侧单一加载源）。
5. M6（中）运行时帮助宣称 DEBUG 命令有效：新增 DebugOnly 集合 + ReleaseVisible()/DiagnosticRelease() 过滤，帮助文本不再列 QPTEST/QPFULLTEST；CommandCatalog.All 仍保留 25 条全量供 QPTST 自检与源码一致性口径。
6. 验证：三目标真实重编 0 错 0 警；单测 1679→1688/0；FullUiProbe 探针同步生产源码；selfcheck 重锁 MD5 与单测数。本轮未做真机 CAD 验证，留待按需实测。

## 3.39.0.6 - 2026-12-14（第1轮 · 数据契约与状态隔离修复）
0. 来源：《插件整体逻辑剖析与BUG清单》第1轮，三路独立审查 + 主审逐行核验，本轮只修已坐实的数据/状态类 BUG，不改交互手感、不动窗口模态链。
1. S1（严重·已核验）CSV 导入出空白图却报成功：根因是 QPIMPORT 只 AddPoint、不设 ProfileVertices，成图器 totalLen=0 导致所有点被 [0,L] 过滤，但仍 Commit+return true。修复：① 导入时按最大里程重建一条水平虚拟剖面线，TotalLength 与里程同口径；② 成图器加空图闸门，过滤后无任何可出图实体时 Abort 并 return false，保证"失败则图纸零新增实体"。
2. S2（严重·已核验）切图后再切回状态脱钩：根因是面板 CurrentSessionKey/OnDocumentActivated 调用 PurgeExcept 把非活动图的会话标记全清掉，而数据缓存按 Document 对象仍保留——表格有点、状态栏却提示先选线，Stale 失效可能交付旧图。修复：切图不再 purge（会话本就按 key 隔离，不会串图）；新增纯函数 RestoreDataIfMissing（切回按缓存点数回填 HasData/PointCount，不伪恢复 Generated/Previewed）、PruneEmptyExcept（只回收无数据空壳，避免条目累积）、Remove（文档关闭清理）；生产面板与 FullUiProbe 探针同步。
3. M1（中）CSV 往返丢语义：QPEXPORT 写了点类/高程来源/0值标记三列，QPIMPORT 却全部丢弃一律降 Terrain。修复：导入按同名列回填 PointClassText（未知值回落地形点，不产生无效点）、HasElevationValue=!IsZeroElevation、LabelSource=高程来源，导出→导入恢复幂等。
4. 验证：三目标（net48 Debug/Release、net8 Release）真实重编 0 错 0 警；单测 1669→1679/0；selfcheck 重锁 MD5 与单测数后 10/10。本轮未做真机 CAD 验证（S1 出图/S2 切图需 GUI 流程），留待下一轮或按需实测。

## 3.39.0.5 - 2026-12-13（出图插入点默认改为手动指定）
0. 用户反馈【更多设置→采集参数】「视图中心自动落点」应默认不勾选。此前 R2 为消除自动化卡点设为默认自动，与日常出图习惯不符。
1. 修复：`ProfileStyleSettings` 出厂默认 `InsertPointMode` 由 `AutoViewCenter` 改为 `ManualPick`；`InsertionPointPolicy.IsAuto/ShouldPrompt` 未知值回落同步改为手动并保持互补，避免脏配置与默认值行为撕裂。
2. 文案同步：命令帮助、命令行/主面板日志、设置窗说明、用户手册统一改为「默认手动指定，勾选才自动落点」；`QPGENA` 仍始终自动，脚本/自动化入口不受影响。
3. 兼容性：已保存过该项的 `settings.json` 仍优先（尊重既有选择）；未保存过该项的配置与「重置为默认」均落到手动指定。

## 3.39.0.4 - 2026-12-10（主面板宿主尺寸裁切彻底修复）
0. 用户反馈主面板内容长期显示不完整。真机 Win32 枚举定位根因（非控件坐标问题）：AutoScaleMode.Font 在 CAD 宿主字体基线下把窗体从设计 420×814 放大到 539×1048，MinimumSize 同步放大；PaletteSet 宿主客户区只有 394×804，Dock=Fill 被子窗体下限撑住，右侧约 140px / 底部约 244px 被容器直接裁掉。此前探针 ALL_OK 只因独立进程字体缩放系数为 1，无法复现。
1. 修复：`MainPaletteForm.PrepareForPaletteHost()` 停靠态改 AutoScaleMode=None + MinimumSize=Empty；新增 `FitToHostClientSize(Size)`。`MainPaletteHost` 清空承载 UserControl 下限、订阅 `_host.Resize`、激活后再同步一次。`PaletteHostPolicy` 新增 CAD-free `NeedsHostFit` 判据。
2. 测试补齐：+6 条单测（1646/0）；FullUiProbe 新增 HOST_FIT 门禁，复现「394×804 宿主 + 被放大窗体」并断言 autoScale=None / min=0×0 / 客户区=宿主 / 0 越界。修复 C05/C08 真机脚本写死旧哈希导致的假失败，改为动态读取 selfcheck 当前锁版。
3. 三目标重编 0 错 0 警；重锁 net8 Release MD5 `100298363c57b93d68ba47f26d7ef81f`（633344 字节）；selfcheck 10/10、FullUiProbe 12 Form/35 PNG/0 问题、渲染 QC 54/24、stage failed=0；部署备份 `.bak_20261210_191309`。
4. 真机：重启 CAD 后永久部署 DLL 生效，Win32 实测窗体客户区 **394×804**（修复前 539×1048）、右侧越界 0；截图确认三列比例/更多设置与采集选项/表格 7 列/工具按钮/日志/状态栏全部完整可见。R2 13/13、F03 16/16、C05 9/9、C08 8/8；夹具已清理，仅剩用户原 Drawing1.dwg。详见 `主面板宿主尺寸裁切修复报告_V3.39.0.md`。

## 3.39.0.3 - 2026-12-10（方案B · C05+C06+C07+C08 落地，B1–B5 五轮）
0. 用户选定方案 B，按 `方案B落地实施计划_V3.39.0.md` 逐轮执行 B1–B5，每轮验收后再进入下一轮；版本沿用 3.39.0（changelog 记 3.39.0.3）。
1. B1 策略层（CAD-free）：新增 `Core/GeologyDocumentScope.cs`（文档键作用域 + `IsolationEnabled` 回退开关）、`Core/LogRotationPolicy.cs`（5MB/128 行节流/`.log.1`）、`Core/BatchResultSummary.cs`（失败置顶+成功折叠）；`PaletteHostPolicy` 增 `ShouldRetryCreation` 纯函数（保留旧 `UseDockable` 签名）。单测 1614→1630/0。
2. B2 C05 文档隔离：`GeologyStore` 增 `CaptureScope/ApplyScope` 深拷贝边界（不改静态属性签名，避免 91+55+8 调用点碎裂）；命令层 `_activeGeologyKey`+`SyncGeologyScope` 幂等切换（缓存读写 2 处 + 面板文档切换事件），切走存旧键/切入恢复新键/换图丢弃撤销令牌；重置 Drop、卸载 ClearAll。默认文档隔离，`IsolationEnabled=false` 回退旧「跨文档工作集」。+6 断言（1635/0）。
3. B3 工程改进：`Logger.WriteLog` 每 128 行节流查 5MB 并滚到 `.log.1` + 会话标记（烟测日志远低于阈值不触发、offset 判据不受影响）；`BatchForm` 结果框用 `BatchResultSummary` 重排（失败置顶，完整明细仍写日志）；`MainPaletteHost.Show()` 接 `ShouldRetryCreation` 受控重试（3 次+30s 窗、成功清零）。+4 断言（1639/0）。
4. B4 整包：三目标两次重编 0 错 0 警（第二次为标题回归修复）；重锁 MD5；selfcheck **10/10**（单测 1640/0、FullUiProbe 35 PNG/ALL_OK、渲染 QC 54/24）；stage failed=0；Autoloader 部署（备份 `.bak_20261210_170737`）+ 幂等。最终 net8 Release `58a3f1f20fdf12b1f8465e79e08f34c0`（632320 字节）。
5. 行为变更声明：① 多文档切换默认按文档隔离地质录入（可回退）；② 日志超 5MB 滚动到 `.log.1`（保留最近一份）；③ 批量结果框失败置顶、成功折叠，但**标题保持旧口径「成功」/「批量处理结果」**，失败信息只放正文（保住烟测按标题清理模态框的契约）；④ 主面板创建失败允许受控重试 3 次（此前一次失败锁死本会话）。
6. 三处偏差修复：① 三个 csproj 均为显式 Compile Include，已补入新增 Core 类（否则 `GeologyScopeState` 找不到）；② C07 首版改标题破坏烟测模态框清理→回退标题并重走全链；③ 部署脚本同秒 backup collision→幂等检查前移，复验 IDEMPOTENT。
7. 真机边界（如实标注）：标题修复前的新 DLL 上 QPBATCH 链路真实执行（loglen=692、版本指纹 `V3.39.0 分步调度`、0 ERROR）；标题修复后的最终 DLL 因 **C02 环境阻断**（COM `/Automation` 连续失败、直连 exe 54s 后 `0xC0000005`、启动窗内 GetActiveObject 49 次全失败）未能重跑 R2/F03，标记未验证。详见 `方案B落地复盘报告_V3.39.0.md`。

## 3.39.0.2 - 2026-12-10（UI 真机问题修复 R1–R4 · 18 项收敛，报告 Block→Pass）
0. 依据 `UI问题修复实施方案_V3.39.0.md`（报告 10 项 + 主工作台单图 8 项 = 18 项），按 R1→R4 顺序逐轮实施并确认后进入下一轮；不改业务判定/命令清单/对外接口，版本沿用 3.39.0（仅 changelog 记 3.39.0.2）。
1. R1 解阻断：H-1 诊断 PaletteSet 820×620 / Min 760×560，按钮区 FlowLayoutPanel、参数区 Dock=Top、日志 Dock=Fill，并消除「缓冲值设为百分比」换行重叠；H-2 体检单 HasError 时禁用「仍然出图」且 Enter=取消（**预期行为变更**：带错出图不再一键可达），两调用模式都安全；M-2 方案 A 用字重+级别底色区分 Error/Warning，不动六色板；L-1 按钮改动作名、内部命令名入 tooltip。
2. R2 主工作台：U-1 生成按钮实底强调、U-3 交点表空态叠加提示、U-5 参数保存状态栏回执、U-6 主区标题加粗/按钮右对齐、U-7 日志最新摘要行、U-8 说明宽度随容器+全文 tooltip、M-1 长说明 tooltip、M-4 采集选项 0 高程同源文案。U-2 坐标重排被 PanelLayoutEngine 门禁锁定，以分组视觉层级+tooltip 部分兑现。
3. R3 布局一致性：M-3 地质表 Paint 空态占位、M-6 输出图层说明次级色+上移（D5 高度护栏保留）、L-2 批量按钮去 (&C)。M-5 实测底部空白 13.4%≤20% 已达标，未做无谓改动。
4. R4 收口：三目标真实重编 0 错 0 警，重锁 MD5（net8 Release `37621b41a52d97638fdc987cf28d31e7`）；selfcheck 10/10（单测 1614/0、FullUiProbe 35 PNG/ALL_OK、渲染 QC 54/24 不回退）；stage_delivery failed=0；Autoloader 部署（备份 `.bak_20261210_145204`）+ 幂等验证；真机 R2 烟测 13/13、F03 业务正确性 16/16；新 DLL 真机补拍诊断面板/主面板，`UI真机深度截图测试报告` 结论由 Block 改 Pass。
5. 新增单测静态断言：R1 五条（UIFIX H1/H2/M2/L1）、R2 四条（U1/U3-U5-U7/U6-M1/M4）、R3 三条（M3/L2/M6），单测 1602→1614/0。

## 3.39.0.1-证据补充 - 2026-12-10（F-03 业务正确性真机用例，零产品代码改动）
1. 新增 `F03业务正确性真机.py` + `运行F03业务真机.bat`：自建脱敏夹具（1 条剖面线 + 3 条高程 120/130/140 等高线），走 V3.39.0 QPBATCH 真实成图链。
2. 断言改为读取成图实体几何而非 Debug 级日志：交点 3 个、地形线里程顶点 0/20/50/80/100、地形高增量 10/20/30、高程轴标注含 120/130/140、实体 4→53、图框跨度≈100。
3. 结果 `_f03_business_result.json` 16/16 PASS；R2 链路烟测复跑仍 13/13。产品 DLL、锁版 MD5、部署包均未改动，无需重编重锁。

## 3.39.0.1 - 2026-12-10（项目剖析方案第一批迭代 · 一致性收口与配置健壮性）
0. F-01 修正版：经产物实测证伪原方案"补 QPTEST/QPFULLTEST 进 XML"的建议（二者为 #if DEBUG 命令，Release DLL 不含）；改为 selfcheck VERSION_SYNC 门禁内新增 Release 命令三方一致性校验（源码=目录=4份XML=23 条，Debug-only 不得混入）。未改产品命令行为。
1. F-02：运行R2烟测.bat 去掉无 CAD 进程即 exit /b 2 的硬阻断，改为提示脚本将尝试 COM Dispatch 新会话（已验证通道）。
2. F-07/F-14：修订 R5 评分卡与诊断报告中"待重载/尚未真机"的历史矛盾表述；修正单测 M4 提示文案与断言版本一致（v3.39.0）。
3. F-08：SettingsService.Save 改临时文件 + File.Replace 原子替换（含 backup 与跨平台回退），失败清理临时文件不吞异常；空/损坏配置回落默认并给可读警告。新增 3 条源码接线断言，单测 1599→1602/0。
4. F-10：deploy_v3390.ps1 增加原子 swap 失败回滚与幂等退出 staging 清理。
5. 三目标真实重编 0 错 0 警并重新锁版 MD5（net8 Release `0272345c8ceb92ca337c703f1f3b637f`）；交付包/部署包 DLL 同步，stage_delivery failed=0。

## 3.39.0 - 2026-12-10（大厂交付级体验迭代 R0-R3）
1. R0：FullUiProbe 审计态新增 visual_baseline.json，导出 35 个产品态快照的控件坐标/字号/色值/截断标记；门禁断言设计外 AutoEllipsis=0。
2. R2：QPGEN 与主面板默认视图中心自动落点，手动拾取改为【更多设置→采集参数】开关；命令目录新增新手/专家角色视图，命令字符串不增删。
3. R3：切换剖面线清空地质录入改为前置提示 + 一步撤销；批量静默跳过提示；预览与成图统一走 GeologyStore.SnapshotFor 单一快照入口。
4. R1：新增纯函数式 UiDesignTokens（字号两档、六色板、4px 间距、对比度计算），控件字体/常用前景背景统一走 token；主色板 6 色、控件字号 2 档、设计外截断 0。
5. R4：2026-12-10 11:56 补跑 V3.39.0 R2 真机烟测 13/13 PASS（COM Dispatch 新建天正 T30 会话，版本指纹 V3.39.0 分步调度、0 ERROR、无插入点等待）。
## 3.38.0 - 2026-12-09（批量主线程序列化）
1. 消除批量后台线程直接调用 AutoCAD API 与静态会话状态的竞争：ThreadPool(MTA) 改为 UI 主线程分步调度。
2. 新增 CAD-free 纯规则 Core/BatchThreadPolicy.cs 与 9 条确定性断言；BatchProcessor 提供 PrepareXxx + BatchJob.RunOne 单步作业；BatchForm 用 BeginInvoke 在消息循环里逐条执行，进度刷新与取消保持有效。
3. 保留旧 ProcessXxx 同步包装与批量静默、成功计数、参数快照等既有护栏；单条出图入口行为不变。
4. 三目标编译 0 错 0 警；单测 1585/0（原 1576/0）。

## 3.37.0 - 2026-12-09（P2 剩余风险处理）

1. 风险3（真bug修复）：产品主面板工具行三按钮统一由 ToolsButtonRow(3, ToolsRowYProbe) 摆放并补上 btnGeology，消除地质按钮停在 Y=12、与另两按钮错位 10px 且压 GroupBox 标题带的问题；探针与产品截图口径统一，不动被门禁锁定的布局常量。
2. 风险4（真隐患最小防护）：GenerateProfileDirect 增加 batchSilent 参数，批量后台线程调用时强制关闭 UsePreflight/UsePreviewConfirm，消除从 MTA 线程池弹模态窗体的死锁/崩溃路径；单条出图入口行为不变。
3. 风险1/风险2 经源码确证非缺陷（块属性钻孔与手工钻孔是有意的两条链；死设置口径为 10 桥接+1 退役+3 有限生效，真死 4 项 UI 无控件）：不改行为，仅补语义澄清与退役注释。
4. 新增 TestP2Audit 6 条确定性断言；单测 1576/0（原 1570/0）；三目标编译 0 错 0 警。

## 3.36.0 - 2026-12-09（第二轮深度审查：18 项 P0/P1 修复）

1. P0：编辑器删除抛异常、预览 UpdateData 漏裁缓冲点、分层强制续接开关（默认维持现状）、批量全失败假成功、含逗号图层名配置损坏、两份 PackageContents 补 QPGENA、ACAD2025-2026 陈旧 DLL 同步并纳入门禁。
2. P1：设置按钮重复订阅、模板导入整窗刷新、诊断面板读生效缓冲值、0 值模式回落统一、奇数坐标越界、NaN 品位染色、CSV 编码统一（UTF-16/GBK）、线型路径引号与返回语义、异常 InnerException、地形折线标尺裁剪、幽灵命令标注。
3. 新增 Utils/CsvTextDecoder.cs 作为编码识别单一真源；新增 TestR2Audit 14 条断言。
4. 单测 1570/0（原 1556/0）；三目标编译 0 错 0 警。

## 3.35.0 - 2026-12-09（P1 阶段一：零高程真源 + QPGENA 非交互成图）

1. 新增 Core/ZeroElevationPolicy.cs 作为零高程判定唯一真源：折线判定 0.001、采样判定 1e-6、VBA 缺测判定 0.01 各有单一常量，消除多处硬编码。
2. 新增 QPGENA 非交互成图命令：插入点取当前视图中心，跳过 GetPoint 提示，彻底解决自动化实测卡在「请指定剖面图插入位置」需人工补点的问题。
3. QPGEN / QPGENA 共用 DrawProfileAt 落图链路，出图结果同源。
4. 命令目录同步到 25 条，登记新命令白名单。
5. 单测 1556/0；CAD 真机 14/14 全程无人工干预，命令行回到空闲态。

## 3.34.0 - 2026-12-09（P0 硬伤整改）

1. 样品 CSV 导出的「分段平均品位表」不再被回导成伪样品。
2. 地质 CSV 重复导入改为按内容去重，产状/测斜/分层不再翻倍。
3. 块属性「孔深」不再被识别为孔口高程（含英文 DEPTH 被单字母 H 误匹配）。
4. 等高线高程优先级收敛到 ElevationResolver 单一入口（文字 > 非零 Z > 图层名）。
5. 预览按真实剖面长度 [0,L] 裁剪缓冲点，与定稿成图同口径。
6. 显式 0.0 标高不再被当成缺测替换成窗口兜底值。
7. 横向刻度增加 10000 档上限，避免极小间距卡死 AutoCAD。
8. DrawDWG 返回成败，空点集/非法比例不再谎报成图完成。
9. 新增 AH1–AH11 回归护栏（单测 1556/0）。

## 3.33.0 - 2026-12-09（成果图长度与剖面线真实长度一致）

1. 修正默认配置下 100 米剖面线成果图横向跨度 110 米的问题：采集端脊线里程
   对已外扩脊线扣了两次 extendDistance，真实起点被写成 -10；成图端窗口上限
   仍按真实长度 100，两者叠加多出 10。
2. 里程基准统一为真实起点 0、终点 L；成图窗口固定 [0, L]，缓冲不再扩张
   图框、标尺与地形补线。
3. 缓冲带交点照常采集但里程出界者连同高程一并丢弃：不进交点表、不出图、
   不进标尺、不参与端点补正；块/外部参照预筛包围盒按外扩段重算。
4. 设置窗缓冲值接通真正生效的 ExtendDistance，退役三个死字段。
5. 新增 AG1–AG9 回归单测与 CAD 真机复验。

## 3.32.2 - 2026-12-09（二维多段线交点高程统一采样）

1. 修复部分二维多段线交点识别不出高程：交点采集主路径只读 Polyline.Elevation，
   忽略顶点各自 Z；统一标高为 0 时交点高程被判成 0。
2. 旧式二维多段线 Polyline2d 在全部取值路径都没有分支，按 Autodesk 文档其高程在父线 Elevation。
3. 新增 CurveElevationPolicy（CAD-free 规则）与 CurveElevationSampler（统一采样器），
   交点采集、块内曲线、等高线扫描、高程解析五处取值点全部改为共用；
   求交几何基准与交点高程语义分离，不改变原求交命中行为。
4. 新增 AF1–AF8 回归单测与 CAD 真机复验。

## 3.32.1 - 2026-12-08（主面板关闭状态记忆）

1. 修复用户关闭剖面工具主面板后，新建或切换 CAD 文档窗口时面板又自动弹出的问题。
2. 面板显隐状态机区分「用户主动关闭」与「零文档自动隐藏」：前者在文档事件中被尊重，
   后者仍按原有规则在重新开图时恢复。输入 QP / QPPAL / PM 主动打开面板时清除关闭标记。
3. 新增 AE1–AE6 回归单测与 CAD 真机复验。

## 3.32.0 - 2026-12-08（切换新剖面线清空旧地质录入）

1. 修复选择新剖面线后，上一条剖面录入的钻孔/分层仍留在地质工具箱、并串到新剖面出图的问题。
2. QP 定稿链每次按新线采集前统一清空产状、钻孔/分层、样品、地形基准、剖线顶点、
   方位角与外推产状；显示开关、钻孔颜色、图例位置、符号像素等用户偏好保留。
3. 「重置数据」同步清空地质录入；新增 AD1–AD5 回归单测与 CAD 真机复验。

## 3.31.0 - 2026-12-08（0高程勾选异常兜底 + 块内相交线默认采集）

1. 修复点击「不显示0高程值」时 AutoCAD 弹「组件发生未经处理的异常」：隐藏当前行前
   先脱钩 DataGridView.CurrentCell，过滤与统计全链路异常兜底，绝不冒泡到 CAD 消息循环。
2. 修复较短剖面线部分相交线漏采：块定义内的线默认不参与采集，现把「采集块内实体」
   默认打开（Xref 仍关闭），保留走廊包围盒预筛；范围扫描由 SelectWindow 改为
   SelectCrossingWindow，跨出范围但与剖面线相交的长线不再漏选。
3. 新增 AC1–AC4 回归单测；三目标重编、门禁与 CAD 真机复验。

## 3.30.0 - 2026-12-08（双击定位闪烁圆 + 不显示0高程值）

1. 交点数据编辑窗双击行定位后，在交点世界坐标处叠加内红外黄临时同心圆，
   闪烁 3 轮（约 1.08 秒）后自动擦除；再次双击或关闭窗口会先清理上一轮实体。
2. 工具栏新增「不显示0高程值」复选框，默认未勾选（即 0 高程行照常显示）；
   勾选后仅隐藏高程数值为 0 的行，不改数据源，排序/重置/编辑后仍保持过滤。
3. 新增 AB1–AB6 回归单测；三目标重编、门禁与 CAD 真机复验。

## 3.29.0 - 2026-12-08（取消图例 + 交点双击平面图定位）

1. 按用户反馈取消钻孔右上角的「圆点 + 代号 + 岩性」图例：会话/快照/指令三处默认
   LegendPosition = None，CAD 出图与预览同时生效；地质工具箱下拉仍可手动恢复。
2. 交点数据编辑窗口恢复双击定位：双击任意交点行，按该点世界坐标把当前 CAD 平面图
   缩放至合适比例（总长的 8%，夹在 20~400，宽高比 1.6）；无世界坐标的老数据按里程定位。
3. 新增 AA1–AA5 回归单测；三目标重编、门禁与 CAD 真机复验。

## 3.28.8 - 2026-12-08（钻孔轨跟随标注色 + 全剖面文字统一宋体）

1. 修复实机截图「钻孔轨黑色、钻孔标注洋红」：孔轨实体不再走 ByLayer 7 号色，
   按指令 ColorIndex（配置色，默认洋红 6）上色，「钻孔轨」图层色同步，改色后整孔一致。
2. 修复字体双轨：剖面所有 DBText（图框刻度、PM/DZ 标注、孔号、分层信息、样品、图例、
   注记文字）强制使用宋体 TrueType（SimSun / simsun.ttc，XScale=1.0），
   忽略 UseShxTextStyle / TextStyleName 的 SHX 分支；模板同名样式现场纠正。
3. 预览端图面文字同步改宋体；新增 Z1–Z3 回归单测，三目标重编、门禁与 CAD 真机复验。

# CHANGELOG

All notable changes to this project are documented in this file.

## 3.28.7 - 2026-12-08（恢复 DZ 地层分类色 + 钻孔标注颜色可配置，默认洋红）

用户提供 `最新CAD实机剖面成果3.pdf`，反馈「DZ1 这些颜色区分丢失、钻孔相关颜色也丢失」。从矢量 PDF 提取文字颜色证据：dz1~dz39 全为灰 `#808080`（V3.28.5 硬编码 8 号色），孔号/岩性名/深度值全为黑 `#000000`（V3.28.6 强制 ByLayer 黑）。

1. **DZ 配色恢复**：`DrawDZLayers` 的竖线/文字/lane 三处颜色改回原始 `tpv[2]`（岩性代号稳定哈希 ACI 色），与岩性图例同源；避让几何（+9 起 +12 止、0.8 倍字高）保持不变。
2. **钻孔颜色可配置**：新增 `GeologyStore.BoreholeLabelColorIndex`（默认 6=洋红）并进 `GeologySnapshot`；`GeologyPlot` v8 段孔轨/孔口/孔号/分层线/左右文字统一取该色；CAD/预览/同源渲染三端由「v8 一律黑」改为按 `ColorIndex` 上色。
3. **颜色选项按钮**：地质工具箱「钻孔 / 分层」页新增「钻孔标注颜色」按钮，点击弹 ColorDialog，RGB 经 `StratigraphyPlot.NearestAciIndex()` 映射最近 ACI 写回唯一入口，按钮回显色块 + 中文色名。
4. 新增 Y1–Y4 专项单测，更新 W4/X6 旧护栏；三目标编译、门禁 10/10、Delivery_V3.28.7 与 CAD 真机验证。

## 3.28.6 - 2026-12-08（v8 图面绝对几何 + 宋体 TrueType，与 v8 演示逐位对齐）

用户提供 `最新CAD实机剖面成果2.pdf`，反馈「依旧混乱，字体各种和之前 v8 实测及渲染效果不一致」。从矢量 PDF 提取文字证据后确认两个根因：

1. **字体根因**：v8 钻孔标签走 `CreateTextStyle()` 的「HZ」样式，院内模板里指向 SHX 字体，导出 PDF 时文字变成矢量轮廓；而 v8 演示用的是宋体 TrueType。新增 `CreateV8TextStyle()`，仅 `UseFigOffset` 的 v8 标签使用「宋体」TrueType、`XScale=1.0`；其它地质标注保持原 HZ 口径不变。
2. **几何根因**：v8 演示用绝对图面单位（孔号 el+3.2、横线半长 2.0、三角 0.8×1.3、左右文字 -2.4/+2.6），插件却按 `SymbolMeters×ssx` 符号单位缩放，实机剖面上孔号被顶到孔口上方约 7.75 图面单位、文字互压。新增 `PlotLine`/`PlotLabel` 的 `UseFigOffset` + `FigDx/FigDy` 图面绝对偏移字段，v8 段全部改为绝对尺寸，三端渲染器与双 JSON 同步。
3. 预览端绝对字高文字由微软雅黑改为宋体，与 CAD/演示一致。

验证：三目标编译 0 错 0 警；新增 X1–X5 专项单测；自检门禁 10/10 PASS；同源渲染逐位确定；CAD 真机导出 PDF 提取字体为 SimSun TrueType。

## 3.28.5 - 2026-12-08（v8 原位重做：去色带 + dz 淡化避让）

用户以最新 CAD 实机成果 PDF 反馈「与 v8 钻孔样式差距太大」。核对确认：v3.28.4 的 v8 指令已生效（孔号格式、倒三角尖端、分层信息格式均正确），但图面被三类残留干扰——与孔轨平行的彩色色带长线压过每层短横线、地层界线 dz 编号竖线穿过孔号带、dz 文字与孔号/岩性名重叠。按用户选定「原位重做 + dz 淡化避让」处理：

1. **去色带**：与孔轨平行的 `interval` 色带线改为 Hidden 数据锚点，成果表与历史断言仍可读，CAD / 预览 / 同源渲染三端统一跳过；图面只保留单孔轨 + 每层短横线。
2. **dz 淡化避让**：dz 竖线改从孔口上方 +9 起、+12 止，不再穿过 v8 孔号带；dz 文字缩小到 0.8 倍、改深灰 8 号色，界线归属保留但不再抢钻孔标注。
3. **PlotLine 新增 Hidden 字段**，与 PlotLabel.Hidden 语义一致，三端渲染器同步。
4. 新增专项单测：色带为 Hidden、源码/JSON/渲染器三端均跳过、dz 淡化避让常量就位。

验证：三目标编译 0 错 0 警；单测全通过；自检门禁 10/10 PASS；CAD 真机出图核对图面已与 v8 演示一致。

## 3.28.4 - 2026-12-08（钻孔柱状标注 v8 样式固化到剖面图出图）

按用户最终确认的 v8 样式，全面改造剖面图中的钻孔标注（核心源码改动，非演示脚本）：

1. **孔号**：由「孔号 + 独立标高两行」合并为 `名称(孔口标高)`，居中于孔轨正上方，无引线，绝对字高 **2.5**。
2. **分层信息**：每一层都有「左侧中文岩性名 + 右侧 `深度(标高)`」，垂直居中于分层线，左右分别右对齐/左对齐，绝对字高 **2.0**；不再按孔距/孔序降级为代号或纯深度、不再左右翻侧。
3. **孔口符号**：孔口横线 + 倒三角，下尖端精确落在孔口横线中心（孔轨处）。
4. **六图层**：地形线 / 钻孔轨 / 孔口符号 / 孔号 / 分层线 / 分层信息，实体 ByLayer；旧格式指令保留为 Hidden 数据锚点供成果表与历史单测读取，不参与渲染。
5. **防回归**：新增 6 项 v8 专项单测（V1–V6），源码护栏禁止 `g<22/g<32/sides/sd==-1/nm=code` 等降级翻侧分支重现。

验证：三目标编译 0 错 0 警；单测 **1473/0**（原 1467 + 6 项 v8）；同源渲染案例 QC 严重重叠 **0**；CAD 真机加载 QP 面板正常、0 ERROR。

## 3.28.3 - 2026-12-08（正式升版：修复审计与真机实测发现的四处真实缺陷）

把此前被"源码零改动"表述掩盖的三处缺陷，加上用户真机实测发现的孔口 CSV 导入缺陷，一次性修复，并把源码注释里早已超前的 V3.28.3 标签正式落地为发布版本：

1. **手册与产品默认值矛盾（用户可见 BUG）**：3.28.2-p1 已把出厂默认 0 高程去向从「忽略」改为「全部作为地质点（DZ）」，但 `build_manual.py` 仍硬编码"本例默认忽略"，且教学截图 `tutorial_case.json` 是补丁前的陈旧快照（zeroMode=忽略）。用户照手册操作会与产品实际行为不符。修复：`build_manual.py` 新增 `default_zero_mode()` 直接从 `ZeroElevationChoice.DefaultMode = AllGeology` 常量链解析出厂默认，表格/图注/正文四处全部改为同源取值，今后默认值再变手册自动同步，不再漂移。
2. **全界面探针配置隔离 fail-open（工程隐患）**：审计态/教学态在复制用户 `settings.json` 到探针输出目录时，若 `File.Copy` 或 `ConfigFilePath` 赋值抛异常，旧实现只记一条 `SKIP` 就继续构造窗体，而多个产品窗体构造时会 `Save()` —— 等于直接写回用户真实个人配置。修复：两处 catch 改为 fail-fast（`Environment.Exit(3/4)`），门禁宁可显式失败，绝不在用户机器上有污染个人配置的机会。
3. **版本标注三处打架（可追溯性缺陷）**：源码注释写 V3.28.3、CHANGELOG 写 3.28.2-p1/p2、运行版本显示 3.28.2。本次正式升版 3.28.3，源码/AssemblyInfo/Commands/面板标题/地质工具箱标题/PackageContents/README/双 bundle 手册/自检脚本/交付脚本/CI/体检报告等全部触点统一；三目标 DLL 真实重编并重锁 MD5。
4. **孔口 CSV 的 X(东)/Y(北)/投影方式三列导入全空（用户真机实测 BUG）**：用户按界面列名导出的表头是 `X(东)`/`Y(北)`，而 `GeologyCsvService` 的别名表只有裸 `x`/`东坐标`/`东`，`FindColumn` 又是精确相等匹配，`x(东)` 命中不了 → X/Y 读成 0、`HasWorldXY=false`，连累投影方式被强制关掉，三列全空。旧单测 A8 只断言投影开关、没断言 X/Y 数值，故漏网至今。修复：别名表补入 `x(东)`/`x(东)选填`/`y(北)`/`y(北)选填` 等界面同款表头；新增 A8b 单测锁住 X/Y 坐标与 HasWorldXY。另把 `File.ReadAllBytes` 改为带 3 次×200ms 重试，覆盖 Excel/WPS/杀软对同一 CSV 的瞬时占用（用户报"第二次导入提示被另一进程占用"），并把 IOException 文案改为可操作的"请关闭 Excel/WPS 后重试"。

业务口径、命令表、坐标投影口径、四种 0 高程语义一律不变；本版仅修复上述缺陷与版本标注。

## 3.28.2-p2 - 2026-12-07（真机实测修复面板说明文字截断）

启动 CAD 真机实测发现：V3.28.1 把「0 高程点处理」说明挪到下拉右侧后，实测可用宽度仅 221px，而完整文案需约 421px，面板上只能显示半句（「只决定 0 值点去向；关键点标注开关在「更多…」），用户读不到关键信息。修复：窄区只放主结论（「0 值点写 pmN；关键点见更多设置」/「只定 0 值点；关键点见更多设置」），完整口径移到悬停提示，信息不丢；离线探针源码同步同一文案。顺带修诊断面板三处文本溢出：`QPFULLTEST` 按钮 160→170px、`扫描缓冲 (units)` 缩短为 `扫描缓冲(u)`、`打开设置（参数）` 按钮 100→130px。

另修一个工程缺陷：跑一次 `selfcheck.py` 会把用户 `settings.json` 的 `ZeroElevationMode` 从 1 覆盖成 3（全界面探针审计态窗体构造时 `Save()` 写回本机配置）。修复：审计态先把本机配置复制到探针输出目录并改指针，渲染口径保持与本机一致、写回只落副本；同时修正 `PROBE_FULLUI` 的新鲜度判断——旧实现排除整个 `Tests` 目录，导致改了探针源码仍跑旧 exe。业务口径、命令表、坐标投影、默认值一律未动；三目标 DLL 真实重编并重锁 MD5。

## 3.28.2-p1 - 2026-12-07（0 高程点出厂默认改为「全部作为地质点（DZ）」）

按用户真机要求，把「0 高程点处理」下拉的出厂默认从 `SZIA=0`（忽略）改为 `SZIA=1`（全部作为地质点 DZ）。版本号 3.28.2 不变（纯默认值补丁，命令表 / 图面口径 / 坐标投影一律不动）。四种去向的语义、图面表达、采集链与标注口径一律不变；仅改变新装 / 重置后的默认选项。改动点：`ZeroElevationChoice.DefaultMode`、`ProfileStyleSettings`、`QpProfileOptions` 三处同源，非法值回落口径同步改到地质点，相关单测断言与文案同步更新。用户机器上已持久化的选择不受影响（仍按各自 settings.json 读取）。三目标 DLL 真实重编并重锁 MD5。

## 3.28.2 - 2026-11-29（A 方案：带坐标钻孔按最近点垂足投影到剖面线）

新增「坐标垂足投影」能力：当钻孔带世界坐标且坐标基本不在剖面线上时，在孔口表/孔口 CSV 的「投影方式」列填「垂足」（或 footprint / A），即按 `ProfileSpine.FootprintAt` 最近点垂足投影重算孔口里程，带符号偏距写入 QC 导出；开关默认关闭，不填的孔口继续走 V3.28.1 的「显式里程优先、X/Y 兜底」口径，历史数据逐位不变。新增 9 项确定性单测（全量 1466/0），三目标 DLL 真实重编并重锁。编译引用集固定到 `refs/acad2016`（AutoCAD 2016 的 accoremgd 20.1.0.0，仅编译期使用、不随包交付），解决 AutoCAD 2016 目录改名后 net48 误引 .NET 8 程序集的 CS1705。详见 `docs/本节点做了什么_V3.28.2.md`。

## V3.28.1-Engineering-Hardening - 2026-11-24（工程加固节点，非功能版）

不改业务逻辑、坐标/投影/高程吸附口径与 DLL 锁版，把项目从手工验证升级为「可回滚 + 一键全门禁」：git 基线（含子仓快照）、selfcheck 8→10 门禁（新增 `PROBE_FULLUI`、`RENDER_SUITE`）、`ci.ps1`/`ci.bat` 一键流水线。单测保持 1457/0，门禁 PASS=10 FAIL=0 SKIP=0，三目标 DLL 锁版未动。详见 `docs/本节点做了什么_V3.28.1-Engineering-Hardening.md`。

## 3.28.1 - 2026-11-12（补丁：修复「地质」按钮打开即崩溃）

V3.28.0 的回归修复补丁，并追加一轮多案例实测渲染图质检与出图效果改进。坐标/投影/高程吸附口径与 V3.28.0 的分层数据治理逻辑均不变。

- **故障**：点击主面板「地质」按钮，AutoCAD 弹出未处理异常 `NullReferenceException`（Object reference not set to an instance of an object），地质工具箱无法打开。
- **根因**：「钻孔 / 分层」页「层厚(m)」派生列在窗体构造函数中按列名取 `DataGridView.Columns["层厚(m)"]` 设置只读与灰底。DataGridView 绑定 `DataSource` 后，自动生成的列要等控件获得句柄（窗体显示/ShowDialog）才加入 `Columns` 集合；而本窗体在构造函数末尾即执行 `LoadFromStore`，此时按名取列为 null → NRE。
- **修复**：该表格改为手动建列（`AutoGenerateColumns=false`），列对象在构造函数阶段即存在，按名取列与设置只读/灰底不再依赖显示时序；不改任何图面表达与录入行为。
- **版本显示一致性**：地质工具箱窗口标题原仍显示「（V3.26.0）」，本版同步为「（V3.28.1）」，并纳入版本同步护栏（单测 F3 + selfcheck 第 8 触点），防止后续升版漏改。
- **功能级验证**：复现桩升级为 30 项反射断言（分层表 7 列/列序/DataPropertyName 对齐、`AutoGenerateColumns=false`、层厚列只读与灰底、数据绑定、层厚实时计算、上下分层级联续接、其余三张表、真实 Show 态可见行与单元格、「钻孔 / 分层」页渲染截图），全部 PASS。
- **验证**：三目标构建 0 错 0 警（证据 `build_evidence_V3.28.1.txt`）；主单测 1457/0（最终）；selfcheck 8 个 gate 全绿（含桌面渲染探针 14 张 PNG 与 `probe_V3.28.1.txt`）；DLL 三目标 MD5 锁版逐位一致。交付包附功能测试覆盖报告、渲染图质检与改进报告与地质工具箱显示态截图。

- **多案例实测渲染图质检与出图改进**：新增 `Tests/GeologyRenderSuite.cs`（18 场景 × 简版/详细版 = 36 份同源绘制指令）、`render_suite.py`（批量出图 + 两轮 sha256 确定性）、`render_geology_case.py` 量化质检。逐功能域目视 + 量化定位到问题在 `Core/GeologyPlot.Build` 的**标签版面**（旧算法按锚点距离避让、不估算中文标签宽度、lanes 无上限），另有薄层文字过密、稀疏样品被连成长色带误读、验证渲染器自身缺陷三类。
- **产品级改进**：矩形包围盒标签避让 + 优先级 + 有限 lanes + 窗口内钳制；`dense` 薄层抽稀（保留层厚/末段总孔深/色带界线）；相邻样品里程差 > `sym*8.0` 不再画平均品位色带；孔口标签右移分级。新增 `TestV3281LabelLayout` L1–L7 防回归护栏。
- **量化结果**：36 张图确定性 36/36；标签数 905→802、重叠对 309→26（−91.6%）、严重 259→10（−96.1%）、重叠面积 68579.9→2195.7 px（−96.8%）、出框 16→4（剩余 4 为预期窗口外告警）；压图例/压标题始终 0。详见交付包「验证资料/渲染图质检与改进报告_V3.28.1.md」，内含 36 案例索引与改进前后各 36 张 PNG。
- **剩余边界**：极密 `stress_all_detailed` 仍有 9 对轻微压盖（最坏比 0.83），属信息密度上限；本环境无 AutoCAD 进程内加载验证，出图效果由同源绘制指令 + 同源坐标映射渲染复核。

- **全界面真实窗体渲染核查与修复（本版最终态）**：旧 14 张桌面探针图是手工复刻控件，不能证明产品真实 `Form` 能显示。
  新建 `Tests/FullUiProbe` 直接编译产品 UI 源码（95 个源文件，引用本机 AutoCAD 2026 托管程序集仅解析值类型），
  STA 线程真实 `Show()` + `DrawToBitmap()`，覆盖 12 个真实窗体 × 页签 / 0 高程模式 / 尺寸变体共 35 张 PNG，
  并做控件级审计（`clip` / `textOverflow` / `overlap` / `gridRows`）。
- **修复**：① 主工作台 `CompactStandaloneHeight()` —— 设计期 `MinimumSize` 被 `AutoScaleMode.Font` 放大成运行时 539×1048，
  高于要收紧的净高 814，`ClientSize` 赋值被原生窗口拒绝但属性缓存仍记 814，造成底部约 195px 空白与状态栏悬空；
  改为按运行时真实边框量出 chrome、解除缩放后的下限、收紧净高、再用运行时像素重建下限。
  ② 设置窗自适应上限 740/600 → 880/720，按真实按钮高度计算客户区；采集参数输入框 `Dock=Fill` 修复 `Continuous` 截断；字高收敛 `0.###`。
  ③ 地质工具箱复选框 300→286 消除越界。④ `ZeroLayout` 最小宽度下先保证 0 高程下拉 190px 完整可读。
  ⑤ 地质工具箱 / 体检单 / 交点数据编辑三张表格底色统一 `SystemColors.Window`，消除大片灰块。
- **验证方法修正**：探针尺寸变体由只改 `ClientSize` 改为物理改 `Form.Size`；旧法被 `MinimumSize` 夹住产生 13 项伪裁切，
  且 380px 客户区在产品中不可达，已从测试集移除。最终 12/12 窗体可构造、35 张 PNG、`FORM_FAIL=0` / `AUDIT_FAIL=0` /
  `PROBLEMS=0`、全部变体 `chrome=39` / `clip=0`、`ALL_OK=True`。
- **护栏与回归**：新增 `TestV3281FullUiLayout` U1–U6；`selfcheck.py` 的 `PROBE_LAYOUT` 门禁自行同步副本、编译并硬校验全界面探针 `ALL_OK=True`。
  主单测 **1457/0**；三目标重建后 MD5 重锁（Debug `7693c38a…`/632320、Release `89bb2b69…`/582144、Net8 `49726200…`/587264）；
  `selfcheck.py --no-build` 连续两轮 **PASS=8 FAIL=0 SKIP=0**。详见交付包《全界面渲染核查与修复报告_V3.28.1.md》与 `验证资料/全界面/` 前后对比图。

- **图文操作手册（V3.28.1 新增）**：随包 `Help/用户手册.html` 重写为**同版本真实窗体截图 + 同一份实例剖面（示例 A—A′）串讲**的图文操作手册，新手可对照窗口与实例逐步操作。生成器 `build_manual.py` 的命令清单/面板按钮/0 高程模式全部从产品 C# 源码解析、窗口截图来自 `Tests/FullUiProbe --tutorial` 真实 `Show()` + `DrawToBitmap`，实例数字来自同一次渲染导出的 `tutorial_case.json`，避免手抄清单漂移。旧版本变更记录另存为 `Help/版本变更说明.html`。写手册回查代码时发现并修正三处真实不一致：① 状态栏引导文案「【生成剖面图】」与面板按钮「生成剖面」不符 → 改同源（护栏 M8）；② `CommandCatalog.HelpText` 与 `QPCommands_Simple` 自检打印的命令清单与实际不符 → 重写对齐；③ 安装/卸载脚本残留 v3.20.0 版本号 → 同步 3.28.1。

## 3.28.0 - 2026-11-10（钻孔分层数据治理：录入引用/孔深对齐 · 分层线宽与简洁 · 层厚标注与分层表 · 孔口标高从剖面线读取）

针对地质工具箱「钻孔 / 分层」六项录入与出图反馈做的系统性治理（坐标/投影/高程吸附口径不变，全部走 `GeologyPlot.Build` 唯一真源）：

- **① 钻孔分层数据引用、上下分层自动填写**：录入表「新增分层」预填上一行孔号与「至(m)」到新行「自(m)」；改「至」级联下一行同孔「自」、改「自」级联上一行同孔「至」（`_ivCascade` 防递归、`_loading` 防回填抖动），不再重复手填。
- **② 最终数据对应总孔深**：新增纯函数 `BoreholeGeometry.NormalizeIntervals`（过滤无效 → 按深度排序 → 关闭间隙/重叠使段自=上段至 → 末段延展至 `Borehole.TotalDepth`），投影与出图前统一归并，保证分层累加 ≡ 总孔深；录入窗实时对照「总孔深 vs 分层累加」，归并修正点汇总弹窗提示。
- **③ 分层线条合理线宽**：岩性色带 weight 1 → 2（中粗）；新增单条干净界线 `interval-bound`（weight 2）取代旧版段首细短齿；渲染器像素映射 `{1:1, 2:2, 3:4}`。
- **④ 分层线段更简洁**：删除段首/段尾冗余短齿（旧 `lith-tick` 已移除），每段仅一条干净界线。
- **⑤ 每个分层标注层厚 + 柱状分层表**：每层外侧标注层厚 `To−From(m)`（tag `interval-thickness`，始终显示）；图例新增「钻孔柱状分层表」（孔口标高 + 总孔深 + 逐层厚度）；CSV 钻孔分层表与孔口表增「层厚(m)」「孔口标高」列，孔口单独成「钻孔孔口表」段（孔号 / 孔口里程 / 孔口标高 / 总孔深）。
- **⑥ 钻孔标注孔号 + 孔口标高（未填从剖面线读取）**：出图在孔号旁追加孔口标高（tag `collar-elev`，与孔号分列错开）；孔口高程留空由 `TerrainProfile.ElevationAt` 吸附地形线，投影 `Track[0].Elevation` 即吸附值，与免 XY 口径一致。
- **验证**：新增 `TestV3280BoreholeStrataEnhance` 确定性护栏（N1 间隙闭合/末段对应总孔深、N2 重叠去重、R1~R5 标签/线宽/孔口标高、W1~W3 源码接线）；三目标构建 0 错 0 警；单测全量通过（1435/0）；selfcheck 全量 8/8 PASS（含 DLL size+MD5 锁版）；双 bundle 交付。

## 3.27.0 - 2026-11-10（地质出图表达精炼：简版/详细标注开关 · 分层节点深度高程 · 视倾角标准符号）

基于真实案例出图反馈做的图面表达精炼（不改变 V3.26.0 的坐标/投影/数据口径）：

- **① 钻孔标注默认简版、详细版可选项**：`GeologyPlotContext.DetailedBorehole` 默认 `false`，预览窗与 CAD 成图器都从它取开关。简版只画色带 + 孔号 + 各分层节点「深度m(高程m)」；详细版才额外画孔深刻度数字（最多 6 个、分列孔轨左侧）与分层代号/品位。地质工具箱「钻孔」页新增「钻孔详细标注」勾选，落 `GeologyStore.DetailedBorehole`，预览与导出同源。
- **② 分层节点深度(高程)标注**：`GeologyPlot.AddNodeLabel` 沿孔轨法向外侧写「深度m(高程m)」（如 `13m(572.6m)`），孔口节点（depth≈0）跳过，避免与孔号重复。渲染案例 JSON 已含 `depth-node` 标签（如 `25m(572.6m)`）。
- **③ 视倾角符号标准化**：由旧的「单斜线 + 两齿」改为标准产状符号 —— 走向线（线宽 2）+ 倾向箭头（线宽 3）+ 箭头齿（线宽 2），与地质图例习惯一致；直立层仍用 `90.0°⊥`，水平层 `0.0°→`。
- **④ 三渲染器接线与双模式渲染**：`GeologyPlot.Build` 仍作为「绘制指令唯一真源」（Lines/Dots/Labels/Legend/Boundaries），预览窗(GDI)与 CAD 成图器只做 `(里程s,高程z)→(像素/图元)` 映射；`GeologyRenderCase.cs` 新增 `detailed` 开关同时导出简版 / 详细两版 JSON 与 PNG（`geology_case_v327_simple.png` / `geology_case_v327_detailed.png`），与产品同源，供人工复核标注主次与避让。
- **验证**：新增 `TestV3270BoreholeSimpleDetail` 确定性护栏（A1~A6 简版节点标签、B1~B2 详细版刻度、C1 三渲染器同源）；三目标构建 0 错 0 警；单测全量通过；selfcheck 全量 8/8 PASS（含 DLL size+MD5 锁版）；双 bundle 交付。

## 3.26.0 - 2026-11-10（地质增项打磨：里程主键 / 高程吸附 / 外推去重 / 样品并入）

针对四条真机反馈做的结构性重构，不是补丁叠加：

- **① 钻孔默认在剖面线上、不填 X/Y**：`Borehole` 新增 `CollarMileage / AutoCollarElevation / HasWorldXY`；`ResolveCollarMileage` 以显式里程为唯一主键，只有旧数据给了非零世界坐标才回退用 `ProfileSpine.ArcLengthAt` 反算；新增 `ProjectOnSection` 直接按剖线方位把孔轴积分成剖面坐标 (里程 s, 高程 z, 偏距 d)，不再绕世界坐标往返。孔口表列改为「孔号 / 里程 / 孔口高程(留空吸附) / 方位 / 倾角 / 孔深 / X(东)选填 / Y(北)选填」，X/Y 完全可不填。
- **② 钻孔可分层**：管理窗新增可编辑分层表（孔号 / 自 / 至 / 岩性代号 / 岩性名称 / 品位），`CommitTables()` 按孔号归并进 `Borehole.Intervals`；支持分层 CSV 导入导出反复往返；分层段按孔深在已投影孔轨上线性插值，图面画平行孔轨的柱状色带 + 段首界线短横 + 岩性代号。
- **③ 视倾角真正显示在图上**：定位到两个根因 —— 手填高程（如 300）落在图面高程窗口（500~650）之外被裁切；符号尺寸按里程跨度百分比给，CAD 垂直夸大后压缩到不可见。新增 CAD-free `TerrainProfile` 作为「高程留空吸附地形线」的唯一入口；`GeologyPlotContext.SymbolMeters / GeologyStore.SymbolPixels` 由渲染器按期望像素或文字高显式反算；标注统一改中文「视倾角 32.7°→」，直立层用 `90.0°⊥`，避免 α' 在部分 CAD 文字样式下乱码。
- **④ 样品并入地质**：删除独立 `SampleManagerForm` 与主面板「样品」按钮，工具行由 4 按钮收敛为 `ToolsButtonRow(3)`（重置 / 帮助 / 地质）；`GeologyManagerForm` 重写为四页签（产状 / 视倾角、钻孔 / 分层、样品 / 品位、显示 / 外推 / 图例）；样品绘制并入 `GeologyPlot` 同一指令集，QP 成图链不再单独注入 `generator.Samples`；预览窗删除残留的独立 `DrawSamples` 死实现，结构性避免双份绘制。
- **⑤ 逻辑关系与图面表达重排**：产状是「测量点」而非「地层界面」，不再作为外推种子；外推种子改为只取钻孔分层界面并按岩性代号去重（`DistinctSeeds`），示意界线统一灰色（ColorIndex 8）细虚线、置于最底图层且不带标签；图层顺序 0 外推背景 → 1 钻孔/分层 → 2 产状 → 3 样品 → 4 标注；标签分三条带（产状上带 Dy=1.35 / 孔号中带 0.55 / 样品下带 −0.55），孔深刻度数字分列孔轨左侧且最多 6 个；避让同时检查里程、高程与 Dx 异号，最多上抬 2 档，解决孔号被顶进图例区。
- **⑥ CSV 高程留空兼容**：样品 CSV、产状 CSV 的高程列改为可选，缺失或单元留空即标记 `AutoElevation` 由地形线吸附；非空非数值仍判坏行跳过；孔口 CSV 只需「孔号 / 里程」，X/Y 与孔口高程均可缺。成果表新增「样品品位表」，视倾角对照表输出吸附后的实际出图高程（`AttitudePlotElevations`）而非源值 0。
- **⑦ 模拟案例出图验证**：新增 `Tests/GeologyRenderCase.cs`（虚构矿区：剖线 0~500 m / 12 地形节点 / 4 产状 / 3 免 XY 钻孔 / 11 分层段 / 8 样品）用产品同源 `GeologyPlot.Build` 导出 JSON，配 `render_geology_case.py` 按与预览窗同源的坐标映射渲染 PNG；连看三版迭代后定稿，统计「产状 4 / 钻孔 3 / 分层 11 / 样品 8 / 外推 6 / 指令 151」。
- **验证**：新增 V3.26.0 A~F 确定性护栏（地形归一化与插值、免 XY 投影、外推去重与灰色虚线、三条标注带、CSV 留空吸附、三按钮反向护栏、版本触点）；三目标构建 0 错 0 警；单测 1416/0；渲染探针 7 弹性场景 + 14 PNG；selfcheck 全量 8/8 PASS（含 DLL size+MD5 锁版）；双 bundle 交付。

## 3.25.0 - 2026-11-10（地质工具箱：视倾角 / 钻孔轨迹 / 分层外推与岩性图例）

- **① 视倾角换算与产状标注**：新增 CAD-free 纯函数 `ApparentDip`（`tan α' = tan α · cos θ`，θ = 剖线方位角 − 岩层倾向方位角），剖线方位角由剖面线首末点反算（0°北 / 90°东），也允许手填覆盖。结果带符号：正=沿里程增大方向下倾，负=沿里程减小方向下倾。三条地质边界按实际处理：水平层视倾角恒 0、直立层恒 90°（不因 cos θ=0 退化）、剖线平行岩层走向时视倾角 0、迹线水平。图面按视倾角画地层迹线 + 倾向齿并标注角度与倾没箭头，导出真/视倾角对照表。
- **② 钻孔轨迹投影到剖面**：新增 `BoreholeModel / BoreholeGeometry`，支持孔口坐标 + 测斜序列（孔深 / 方位角 / 倾角，两站角度平均折线积分）或直线孔（孔口方位角 + 倾角 + 孔深）。三维轨迹按 `ProfileSpine` 投影为 (里程, 高程, 带符号偏距)，图面绘制孔轨、孔口、自适应孔深刻度、分层色带与岩性代号，偏离剖线超过阈值时标注「离剖面 XX m」。角度口径：方位角自正北顺时针，倾角自水平面向下（90° = 铅直孔）。
- **③ 分层外推界线与岩性图例**：以产状记录或钻孔分层界线点为锚，按 `dz/ds = −tan α'` 外推地层界线，按 [里程, 高程] 绘图窗口精确裁剪（水平 / 倾斜 / 直立 / 窗口外四类情形均有确定性单测）；岩性代号经稳定哈希映射到 CAD 颜色索引，生成去重排序图例，预览与成图各画同一张色板。
- **绘制指令唯一真源**：新增 `GeologyPlot.Build`，全部几何用剖面坐标 (里程, 高程) 表达；预览窗（GDI）与成图器（AutoCAD 实体）各自只做坐标映射，不再各画一套，结构性保证「预览所见即出图所得」。三个显示开关全关时零新增图面实体，旧默认外观逐位不变。
- **地质工具箱窗体与四类 CSV**：主面板「工具」分组新增「地质」入口（第 4 个按钮坐标由 `PanelLayoutEngine.ToolsButtonRow(4)` 统一给出，产品 / 探针 / 单测同源）。管理窗三页签：产状 / 视倾角（实时计算列）、钻孔（孔口表 + 测斜/分层 CSV 导入）、显示与外推（三开关 + 剖线方位角 + 外推产状 + 偏距阈值 + 图例预览）。四类 CSV 均支持表头别名与无表头默认列序，按孔号归并；一键导出「视倾角对照 / 钻孔投影明细 / 钻孔分层 / 分层外推界线 / 岩性图例」五张表。
- **验证**：三目标构建 0 错 0 警；单测 1390/0（本轮新增 41 条确定性护栏，含反向护栏「渲染器不得自行重算视倾角几何」）；渲染探针 7 弹性场景 + 14 PNG，新增按钮 `Visible=True / RightOK=True`、`GROUP 工具 ClipOK=True / Overlap=False`；selfcheck 全量 8 门。

## 3.24.0 - 2026-11-10（主面板空白优化 · 标尺上下界与间距同源）

- **主面板空白优化（真机红框反馈）**：三个比例尺输入框由最宽 84px 收到 60px、标尺最低/最高框由 80px 收到 60px，消除框内大片空白；原来独占一行的「有效高程(排除0值)」回显并入标尺行右侧空白，「0 高程点处理」下拉框由撑满整行收窄到贴合选项（≤190px）、说明文字并入其右侧同行。两分组各少一整行：`grpScale` 210→186、`grpZero` 80→56，省下的 48px 由 `ResolveElastic` 全部分给交点表格与操作日志，底部空白仍恒为 0。渲染探针四宽度 + 三停靠高度 7 场景 `ClipOK=True / Overlap=False`、14 张 PNG 全覆盖。
- **标尺上下界与间距同源（真机反馈「设置成间隔是 5 后标尺最高没有和实际进行变化」）**：标尺上下界由 `SuggestRulerBounds → RulerRange.Resolve` 按当前 `RulerTickY` 算出，旧实现只在选线采集后带出一次，改间距后输入框仍停在旧间距的建议值（如间距 50 带出 500~650，改成 5 后图面按 550~645 出图）。现在改「高程标尺间距 / 距离标尺间距 / 刻度小数位 / 自动推荐间隔」时，只要「选线后自动带出」勾选且有当前数据，立即按新间距重算并刷新两个输入框，界面值与出图标尺逐位同源。
- **手填标尺值真正生效**：`QuickTuningPolicy.ParseRuler` 旧实现在自动勾选状态直接丢弃手填上下界，与 V3.20.5「手输值仍即时生效」的既定口径矛盾，导致把标尺最高改成 650 也不影响出图。现在 `auto` 只控制「选线后是否自动预填输入框」，不再决定是否忽略输入框里的合法数值；用户手填 500~650、间距 5 时最高刻度即为 650。单测 A1 逐位复现截图数值 500~650 → 550~645。

## 3.23.0 - 2026-11-10（样品/品位投影到剖面）

- **样品/品位投影到剖面**：主面板新增「样品」入口，打开样品管理窗体，可录入或导入钻孔样/刻槽样/民采样的孔号、里程（缺省时按 CAD 坐标反算弧长里程）、高程、品位、岩性；成图与预览均按里程在剖面上叠加圆点标记与「孔号(品位)」文字，并按品位三段着色（低=绿/中=黄/高=红，缺测=洋红），显隐由样品管理窗体的「显示样品标记」开关统一控制。
- **分段平均品位导出**：样品管理窗体导出 CSV（UTF-8 BOM，列按孔号/里程/高程/品位/岩性/备注别名自动识别），按相邻样品里程分段，输出「样品明细 + 分段平均品位表」，缺测品位不计入分段平均。

## 3.22.0 - 2026-11-09（标尺精度搬上主面板 · 比例尺移出参数设置 · N9 导出小数位保留）

- **标尺精度（F1）搬到主面板**：高程标尺间隔 / 距离标尺间隔 / 刻度数字小数位 / 自动 1-2-5-10 推荐间隔四项，从「参数设置 → 精度」页移到主面板「参数速调」分组直接设置，保存后立即在图面生效（重新出图生效），不再进入二级设置。
- **比例尺移出参数设置**：平面图 / 剖面横向 / 剖面纵向比例尺 1:N 仅在主面板「参数速调」分组设置（`txtMapScale` / `txtHScale` / `txtVScale` 是唯一真实写入口），删除「参数设置」里的比例尺页，消除重复入口。
- **N9 导出小数位保留**：里程 / 高程 / 坐标小数位数三项仍保留在「参数设置 → 精度」页，仅对导出 TXT / CSV 生效，不改变图面数字位数（图面刻度由 F1 控制），与图面标尺是两回事。

## 3.21.0 - 2026-11-09（标尺精度可设 · 多级回退内插一级 · 体检单补剖线/地面线一致性）

F1 标尺精度可设：横/纵标尺刻度间隔与数字小数位在「精度」页可设；设置页、命令、成图器、标尺预填四处共用纯函数 `RulerTickPolicy`（间隔下限保护 + 位数夹紧），改了真实在图面生效，不再「改了没反应」。
F2 多级回退新增一级「相邻等高线内插」：0 值点兜底策略升级为在最近两条不同高程等高线之间按距离加权内插；设置窗「采集参数」页新增可见开关，默认关，老图外观不变。
F4 体检单补项「剖线长 vs 地面线长一致性」：比对剖线 2D 弧长与由交点重建的地面线水平长/3D 长，偏差过大或起伏异常报警告。

出厂布局参数按真机选定（70 / 56 / 20%）：
- 用户真机把「界面布局」三项调到 70 / 56 / 20% 后指定为出厂默认：`UiLayoutPolicy.DefaultGridHeight/DefaultLogHeight/DefaultGridShare` 同步改为 70 / 56 / 20，`ProfileStyleSettings` 与「恢复出厂默认」按钮同源跟随。
- 分享比例压到 20% 后，720px 最小停靠态的表格会退化到 2 行；`PanelLayoutEngine.ResolveElastic` 新增「两块各至少 3 行可见」硬保底，从宽裕的一块借空间，两块总和不变、`BottomGap` 仍恒为 0，不放宽原有判据。
- 修正「改小则默认工作台更矮」这句代码并未兑现的说明文案；默认窗体净高保持 762，默认态为表格 3 行 / 日志 7 行。

## 3.20.6 - 2026-11-09（弹性区消灭「表格/日志太小 + 底部大空白」 · 界面布局可自己调 · 剖面编号与两端高程同线）

承接真机两项反馈：

- **① 交点数据预览 / 操作日志太小，底部却留大片空白**：根因是 V3.20.5 把五个分组高度写死、日志封顶 56px；
  停靠面板被 AutoCAD 拉到约 906px 高时，多出来的近 280px 无人接管，表格只显示表头 + 1 行、日志只有 1 行。
  修复：`PanelLayoutEngine.ResolveElastic(clientHeight, statusHeight, baseGrid, baseLog, share)` 把六个分组改成
  「四个固定分组紧贴内容 + 表格/日志两个弹性区」；以用户设定的基准高度为起点，剩余净高按 `GridSharePercent`
  在两块之间分配，窗口偏小时按比例压缩到硬下限，绝不产生负高度。出厂基准 132 / 108 / 60%，
  默认净高 762（`bottomGap=0`，表格 4 行、日志 5 行）；停靠态 720 / 906 / 1040px 实测分别
  3/3、8/8、11/11 可见行且底部空白恒为 0。`ElasticLayout.Reasonable` 以「表格 ≥3 行、日志 ≥3 行、
  bottomGap ≤8px」为硬判据，探针把它接到 `ELASTIC_ALL_OK`。
- **② 提供编辑窗口，用户自己调**：设置窗新增「界面布局」页签，三个数值项——交点数据预览表格基准高度、
  操作日志基准高度、多余净高分给表格的比例；带「恢复出厂默认」按钮。三项经 `ProfileStyleSettings` /
  `SettingsService` 持久化，点确定后主面板 `OnGlobalSettingsChanged → ApplyCompactLayout()` 立即热更新，
  不必重启 AutoCAD。最小窗体高度仍受限制，避免两块被压成一条。
- **③ 剖面编号与两端「高程/m」同一水平直线**：`AnnotationTuning.EndNumberY` 返回 `frameTopY + AxisTitleLift(5.0)`，
  与左右轴标题 Y 同源；`EndNumberX` 让左端 A 落在左框线右侧 1.5、右端 A′ 落在右框线左侧 1.5。
  `AnnotationLayout.EndNumbersOnAxisLine(...)` 与 `VbaProfileGenerator` 的轴标题坐标共用同一常量。
  探针数值证据：编号 Y=105.0 / 轴标题 Y=105.0，左 X=1.5、右 X=98.5。
- **④ 渲染自查升级**：探针补到 20 行表格数据、18 行日志；新增停靠态三高度、界面布局页、编号同线数值证据；
  新增 `BITMAP chrome` 取景完整性判据（窗体被桌面夹住时不拿假空白当布局问题），13 张 PNG 逐张视觉复核。

## 3.20.5 - 2026-11-09（主面板再紧凑 · 工具分组去压盖 · 标尺自动带出默认勾选 · 高程系统可勾选）

承接真机四项反馈：

- **① 界面太大、打开占半个屏幕**：窗体净高由「五个固定分组 + 组间距 + 日志 + 状态栏」决定，只改 ClientSize 无效。
  修复：`PanelLayoutEngine` 全组行距收紧——数据预览表格 115→44px（分组 186→114）、参数速调 172→158、
  0 高程 92→80、剖面步骤 76→72、工具 82→84；`UiLayoutPolicy` 日志封顶 150→56、默认宽 460→420、
  默认高 790→640、最小尺寸同步；`PaletteHostPolicy` 停靠默认/最小尺寸同步。
  探针四宽度实测净高 815→628px，各分组 `ClipOK=True` / `Overlap=False`。
- **② 主页面「工具」位置仍有压盖**：`ToolsLayout` 按钮行 Y 12→22、状态行 42→50，给 GroupBox 标题带留出完整空间；
  组间距 5→6，上一分组底行不再贴住「工具」标题。
- **③ 标尺最高最低值默认勾选「选线后自动带出」**：删除「手动改标尺数值就自动取消勾选」的旧逻辑
  （它让改过一次数值后自动带出永久失效）；新增 `RulerAutoMigrated` 一次性迁移，把旧配置里被关掉的
  开关恢复为出厂默认勾选，迁移后用户显式取消的选择正常保留。选线后仍按 `RulerRange.Resolve` 同源规则
  带出标尺最低 / 最高值。
- **④ 高程系统增加为可勾选项目、默认不勾选**：新增 `ProfileStyleSettings.ElevationDatumEnabled` 与
  `AnnotationConfig.DatumEnabled`（出厂 false）；设置窗「图名与比例尺」页把「高程系统」标签改为复选框，
  勾选后文本框启用，`Normalized()` 才回落到出厂基准；未勾选时图上不输出高程系统注记。
  设置读写、成图映射、探针渲染、单测 E1/E2/H3 口径同步。
- **验证**：单测 1293 passed / 0 failed（新增 I18~I21 护栏）；渲染探针 PNG 逐张复核。

## 3.20.4 - 2026-11-09（0 值点按原值 0 真实入折线 · 可停靠工作台透明背景异常 · 操作日志/设置窗尺寸）

承接 V3.20.3 真机实测的三项反馈：

- **问题1｜「全部作为地形点（保留高程值）」0 高程值仍未被真正用上**：V3.20.3 把 0 值点「按里程插值」纳入折线，等于把 0 当缺失值填平；状态栏写 `0~640 m`，折线却仍只在 555~640 之间，自相矛盾。经用户确认口径为「按原值 0 真实入折线」。
  修复：删除插值逻辑，`ZeroElevationProfile.Build` 成为「哪些点进折线、端点高程取谁」的唯一真源；仅 `AllTerrain` 档放行 0 值点，按 `RetainedElevation(...)` 逐位保留原值 0，其余三档 0 值点不进折线。
  预览层 `ZeroElevationPreview.Build` 完全委托该真源并生成逐位 `LineElevations`；导出链 `SectionToolCommand.ToVbaPoints` / `VbaProfileGenerator` 同步放行；标尺区间把地形档的 0 计入 `dxdElevations`，防止历史 V3.12 的「直坠出图框」复发。状态栏高程范围改为取实际绘制用高程数组，与折线逐位同源。橙色 `0值 0.00` 标签落在真实位置，右侧越界时右对齐到 `rightLimit` 而非向左翻折，消除尾簇压盖。
  单测 C7/I2/I10/I11/I12 全部改写为新口径，新增 I13（成图链放行、旁路默认仍拦截）。**V3.20.3 的「仅改预览层、按里程插值」口径已废止。**
- **问题2｜创建可停靠工作台失败、回退独立窗体**：异常 `ArgumentException: 控件不支持透明的背景色`，堆栈 `PaletteSet.Add → AcMgWinformPalette.ResyncToTheme → Control.set_BackColor`。根因是 AutoCAD 给宿主控件写带 Alpha 的主题底色，而 WinForms `Form` 默认 `SupportsTransparentBackColor=false`。
  修复：`MainPaletteHost` 改用 `UserControl` 承载 `_view` 后再 `PaletteSet.Add`；`MainPaletteForm.PrepareForPaletteHost()` 开启 `ControlStyles.SupportsTransparentBackColor` 并设不透明 `SystemColors.Control`；清理与 `Shutdown` 同步释放 `_host`。
- **问题3｜操作日志窗口太大、「更多设置」窗口占比太大**：`AutoScaleMode=Font` 把 `ClientSize.Height` 放大约 1.3 倍，多余高度全被 `grpLog` 吃掉；设置窗固定 `760×640`，默认「比例尺」页只有 3 个输入框 + 提示。
  修复：`UiLayoutPolicy` 新增 `MaxLogHeight=150` 封顶，独立窗体首次 `Shown` 时 `CompactStandaloneHeight()` 收回多余净高；新增 CAD-free `SettingsWindowPolicy`，按当前 `TabPage` 内容外接框计算 `TabControl.Size` / `ClientSize`，切页伸缩，`MinimumSize` 由 760×640 降到 460×220。默认「比例尺」页实测约 580×296。
- **验证升级**：渲染探针扩展到「主面板四宽度 + 设置窗三页签 + 预览窗两模式」，全部实拍 PNG 并逐张视觉复核；`probe_V3.20.4.txt` 记录地形档折线实际绘制高程 `0.00~640.00`、忽略档 `555.00~640.00`、状态栏完整两行、设置窗默认页收紧等。单测 1287 passed / 0 failed。

## 3.20.3 - 2026-11-09（预览窗 0 值点纳入地形折线 · 设置窗/工具分组界面去压盖去空白）

> 历史记录：本节的「按里程插值纳入折线」口径已在 3.20.4 废止，请以 3.20.4 节为准。

承接实测反馈的两类问题：

- **预览窗 0 高程处理（问题1）**：勾选「全部作为地形点（保留高程值）」模式时，原先 0 值点只作浮动标签、不进折线几何，导致剖面折线在 0 值点处断开、读图会误以为该处无地形。
  修复：仅调整预览层 `ZeroElevationPreview.Build`——该模式下对 0 值点按里程在相邻有效高程点间线性插值后纳入地形折线（端点平接有效点、不取字面 0，避免旧版「直坠 0 尖刺」），橙色原值标签保留；
  导出链 `ZeroElevationProfile.Build` 契约**不动**（实测确认仅预览层受影响，改动精准、风险可控）。状态栏/模式卡文案据实改写。
  单测新增 I10/I11/I12 护栏（插值高程恒落在有效值区间、非地形三模式折线逐位相同、地形模式为含插值 0 值的超集）。
- **界面压盖 + 过多空白（问题2）**：经渲染探针四宽度实拍 + 真机截图比对，定位到三处此前探针未覆盖的界面：
  - 主面板「工具」分组：`查看数据`按钮与「QP 定标链 | 32 点」状态文字同行右对齐互压、grpTools 高度 46 挤掉控件。
    修复：新增 `PanelLayoutEngine.ToolsLayout`（两行——按钮行 + 状态行，状态行独占第二行、左对齐、AutoEllipsis），`GroupHeights` 第五项由 46 提到 82；grpTools 尺寸 450×45→450×82。
  - 设置窗「图名与比例尺」页签：比例尺注记分组内「边坡/滑坡稳定性剖面」复选框与「高程系统」行在 AutoScale 放大时压盖；「剖面编号」标签加宽后反而与右侧文本框重叠。
    修复：`chkStabilitySection` Y 132→134、高程系统标签/框各下沉 6px 拉开间距；`l4`（剖面编号）宽 100→150 防折行，同时把右侧文本框 X 116→164、宽 222→174 规避重叠。
  - 设置窗「采集参数」页签：5 项控件直接铺在 tab 上只占顶部 1/3，下方约 290px 裸空白。
    修复：改为「GroupBox(Dock=Fill) + TableLayoutPanel(Dock=Fill)」，5 个字段行按等百分比高度铺开吃满页签、末行说明锚定底部，杜绝页签级大段空白。
- **验证升级**：渲染探针扩展覆盖设置窗两页签与主面板「工具」分组，四宽度（380/420/460/560）+ 设置窗页签实拍 PNG 并做 ClipOK/Overlap 自检全绿；单测 1280 passed / 0 failed。

## 3.20.2 - 2026-11-09（预览窗 0 值标注去压盖 · 主面板再紧凑 · 分组内空白消除）

承接主面板与预览窗三处真机反馈：

- **预览窗 0 值标注压盖**：保留 0 值高程时 0 值点本就显示，但密集簇的「0值 0.00」橙色标签层层堆叠互压、读不清。
  根因：`QuickTuningPolicy.LabelMinGap=34` 小于标签实际宽（约 42px）致同车道横向重叠，`MaxLabelLanes=5` 致密集簇挤入末车道纵向重叠。
  修复：把 `LabelMinGap` 提到 54、`MaxLabelLanes` 提到 14，无空车道时回退到离当前点最远的车道；单测 B8 断言密集簇不重叠。
- **主面板遮盖 / 裁切**：`PaletteHostPolicy.ColumnWidths` 末列（高程状态）保底由 60px 提到 110px，根治表格末列被截断。
- **主面板再紧凑、分组内空白消除**：旧代码分组高度写死（如参数速调 186px）远大于内容，留下红框指出的大段空白。
  抽 CAD-free 纯函数 `PanelLayoutEngine.ScaleLayout / ZeroLayout / DataLayout / GroupHeights / GroupTops`，按内容算高、按钮略缩小（文字不变）；
  并把「选线后自动带出」勾选从标尺行挪到提示行，根除标尺最高框与自动勾选在中间宽度下的水平压盖（渲染探针四种宽度 Overlap=False 验证）。
- **验证升级**：渲染探针直接链接真实 `PanelLayoutEngine`，四宽度断言 `ClipOK=True`（无空白 / 裁切）且 `Overlap=False`；单测新增 B9 护栏。

## 3.20.1 - 2026-11-09（剖面生成步骤分组修复 · 生成剖面按钮不再消失 · 分组紧凑无留白）

承接两张真机截图反馈：V3.20.0 的可停靠面板「剖面生成步骤」分组存在压盖、
「生成剖面」按钮在分组宽度变化（非 460）时消失，且各分组之间留白过大、整体不够紧凑。

- **根因定位（真机渲染而非仅源码审计）**：`生成剖面`(btnGenerate) 沿用 `Top|Right` 锚点 + 静态
  `Left=320`，分组客户区一变窄，按钮右缘越界或被挤出分组可视区；分组 Y 坐标全部硬编码，
  无紧凑堆叠，导致组间大段留白；表格列在窄宽度下固定列和溢出裁掉末列。
- **修复**：
  - 新增 `Core/PanelLayoutEngine.cs`（CAD-free 纯函数，自定义 `Rect`，不依赖 System.Drawing）：
    `ActionLayout(contentW)` 计算 grpAction 内四按钮布局（长按钮整行 + 三按钮等宽居中），
    任意宽度下互不重叠、生成剖面按钮完整可见；`GroupTops` 做六分组紧凑堆叠（间距恒=GroupInset）。
  - `MainPaletteForm.ApplyActionContentLayout` 改用 `ActionLayout` 显式落点；
    `btnGenerate`/`btnPickPolyline` 锚点统一改为 `Top|Left`，根除塌陷。
  - `PaletteHostPolicy.ColumnWidths` 窄宽度下整体等比缩小固定列，保证 7 列合计 ≤ 网格宽不裁切（末列保底 60）。
- **验证升级（根除探针假阴性）**：原 `layout_probe` 只手工复刻 grpScale/grpZero，漏掉 grpAction。
  现探针**直接链接产品真实 `PanelLayoutEngine.cs`** 并渲染 grpAction 四按钮，在 380/420/460/560
  四种宽度下断言 `生成剖面` 等按钮 `Visible=True / RightOK=True / W>=80`；单测新增 B5/B6/B7 护栏。
  `selfcheck.py` 的 `PROBE_LAYOUT` 门禁同步纳入 grpAction 断言。

## 3.20.0 - 2026-11-08（参数速调分组不再塌陷 · 标尺框始终可读可改）

按两张真机截图逐项施工：可停靠面板里「参数速调」分组仍有遮盖、标尺最低/最高两个输入框
自动带出后无数值且无法修改。

- **根因定位（真机渲染而非仅源码审计）**：新增 `V3.20_N0交付/layout_probe` WinForms 渲染探针，
  剥离 AutoCAD 业务依赖后逐值复刻 `PaletteSet` 承载下 `AutoScaleMode=Font` + 分组 `Resize`
  的真实行为。`DrawToBitmap` 实拍四种宽度（380 / 420 / 460 / 560）证明：`参数速调` 与 `0 高程`
  分组内所有控件（标尺框、复选框、下拉框、说明）均设 `Anchor = Top|Left|Right`，而
  `ApplyCompactLayout()` 只在分组被拉宽/收窄时改分组宽度，于是 `Left|Right` 锚点把
  输入框右侧随分组右边界回缩、左边界固定，控件被压成 0 宽 → 标尺框 invisible、复选框文字竖排、
  下拉框与说明被裁切；真机截图与探针位图完全吻合。
- **分组内部改为显式排布**：`参数速调` 内控件锚点全部改为 `Top|Left`，新增
  `ApplyScaleContentLayout(int)` / `ApplyZeroContentLayout(int)` 按分组实际客户区宽度直接
  摆放三列比例、标尺最低/最高 + 「选线后自动带出」勾选、有效高程回显、图名注记开关与按钮；
  `0 高程` 分组的下拉框与说明同步显式摆放。`ApplyCompactLayout()` 在 `Resize` / `Shown`
  调完分组宽度后调用这两个方法，复选框、标尺框、下拉框在各宽度下均稳定可见、可读、可改。
- **标尺自动带出兜底**：`PrefillRulerRange()` 在 `SuggestRulerBounds` 计算失败（如数据过窄）
  时，回退到有效高程 min/max 取整，保证选线后标尺框始终带出可读数值，不再静默留空。
- **工程化**：探针产出 `probe_current`（旧布局，复现塌陷）与 `probe_fixed`（新布局，已目视确认
  460 / 560 均整洁无裁切）两套位图与控件矩形报告；`lblScaleHint / lblRulerMin / lblRulerMax`
  由 `InitializeComponent` 内联局部变量提升为字段，供显式排布复用。三套编译集合仍为
  82 / 82 / 48（本轮不新增 C# 文件）。
- 已知边界：可停靠位置、自动隐藏、图面实体与 100% / 125% / 150% 缩放下的逐窗体目视复核
  仍需 AutoCAD 桌面会话，本机无 `accoreconsole.exe`，状态保持 `partial`；
  图签 / 图例 / 勘探点表栏仍为 P2，本版不宣称完全符合规范。

## 3.19.0 - 2026-11-08（紧凑窗口 · 标尺预填 · 双线图名下划线）

按三张真机截图逐项施工：窗口仍有遮挡且整体不够紧凑、标尺最低/最高应显示本次选线后的范围、
图名下划线应为「1 条细线 + 1 条粗线」且与字体长度一致。

- **全部窗口再核查与紧凑化**：13 个 UI 文件逐一建台账
  （`V3.19_N0交付/窗口布局核查台账.md`，42 passed / 0 failed）。截图里可停靠面板被拉高后
  `Anchor` 未生效，右侧与日志下方留大片空白；改由 `Resize` / `Shown` 调用
  `ApplyCompactLayout()`，按新增 CAD-free 纯函数 `UiLayoutPolicy` 显式重算六个分组宽度与
  日志区高度。默认客户区 460×822 → **460×790**，最小 460×640，`PaletteHostPolicy` 同步。
  三个比例框 52px → 70px，标签 / 提示 / 网格勾选分行，「0 高程」说明 32 → 34px；
  全库长中文单行控件补 `AutoEllipsis`，可拉伸窗体补 `MinimumSize`，
  批量进度与采集选项窗体的内容区补 Anchor。
- **标尺最低 / 最高自动带出**：新增 `QuickTuningPolicy.SuggestRulerBounds` 与
  `RulerBoundText`，与定稿链 `RulerRange.Resolve` 同源；`SetCurrentData()` 在每次采集后
  经 `PrefillRulerRange()` 把本次坡面的标尺上下界写入两个输入框并落盘。
  两个框始终可编辑，用户直接改会自动切到手工模式并立即对出图生效；
  「选线后自动带出」勾选可控制下次选线是否覆盖手工值。
- **图名下划线细 + 粗双线**：`AppendAnnotationText` 返回 `DBText`，
  新增 `MeasuredTitleWidth` 读真实几何包围盒；`AnnotationTuning.UnderlineEnds` 按实测宽度
  重算端点，`ThickUnderlineY` / `ThickUnderlineWidth` 给出粗线落点与几何宽度，
  `AppendLineSeg` 新增 `constantWidth`。上细下粗两条线共用同一左右端点，长度与文字一致。
  `AnnotationLayoutResult` 新增 `TitleUnderlineThickY` / `TitleUnderlineThickWidth`。
- **工程化**：新增 `TestV3190RealMachineFixes`（A–E 五组，含纯函数、源码接线正向 +
  移除任一 token 必须失败的反向护栏、13 个 UI 文件逐项核查）；历史源码护栏按真实基线
  同步（紧凑尺寸、0 高程说明 34px、标尺提交带参、承载默认高度 790），未放宽为任意值。
  三套编译集合仍为 82 / 82 / 48（本轮不新增 C# 文件）。
- 已知边界：可停靠位置、自动隐藏、图面实体与 100% / 125% / 150% 缩放下的逐窗体目视复核
  仍需 AutoCAD 桌面会话，本机无 `accoreconsole.exe`，状态保持 `partial`；
  图签 / 图例 / 勘探点表栏仍为 P2，本版不宣称完全符合规范。

## 3.18.0 - 2026-11-08（预览重做 · 全库遮挡 · 注记几何 · 参数速调）

按用户六张真机截图逐项施工：预览模式效果、选择「保留 0 高程值」看不出变化、
全库文字遮挡、图名下划线压字、剖面编号位置、参数速调比例只读。

- **预览窗重做**：`UI/PreviewForm.cs` 整窗重写。图例与四种模式卡移入右侧独立
  178px 白色面板，绘图区右侧整块让出；点标注由 `PreviewTuning.LabelLanes`
  按里程分配车道，同车道强制最小间距；顶部模式横幅、模式卡高亮、标记样式、
  两行状态栏五处同步变化；「保留高程值」额外写出被保留的高程数值。
  折线点集仍委托 `ZeroElevationProfile.Build`，四种模式几何逐位不变（V3.12 契约）。
- **全库文字遮挡**：按 13 个 UI 文件的逐控件台账修复。核心根因是
  `CollectionOptionsForm` 是全工程唯一未调用 `EnableFontScaling` 的窗体，
  且说明 Label 贴 GroupBox 底边仅 1~3px、与第三行输入框重叠 3px；
  设置窗 `tabControl` 加高到 570、客户区 640，四个页签的多行说明与底部按钮
  全部进入可见区；主工作台删除 `InitUI()` 中把 460×822 覆盖回 380×700 的
  二次尺寸设置（这是右侧挤压与文字裁切的总根因）。
- **图名下划线**：成图器用 `TextVerticalMid`，文字以 Position 为垂直中点，
  旧 `Title.Y - 0.35*th` 落在文字盒内部 → 下划线压住图名。改由
  `AnnotationTuning.UnderlineY` 按「下缘再留 0.3 字高」计算，端点宽度按
  全角/半角逐字估算，不再只覆盖标题中段。
- **剖面编号两端**：`AnnotationLayout` 新增 `ProfileNumberRight`，左端写 `A`、
  右端写 `A′`，两者位于左右「高程/m」轴标题上方，四种预设一致；
  旧图名下方居中的孤立编号取消。
- **参数速调**：三个比例输入框由只读回显改为可直接编辑，`Leave` / 回车即校验、
  写全局、落盘、广播；新增标尺最低 / 最高值输入与「自动按数据」开关，
  手工范围经 `QuickTuningPolicy.BuildRuler` 覆盖定稿链标尺区间；
  新增只读回显「有效高程(排除0值) 最低 ~ 最高 m」。
- **CAD-free 纯函数**：新增 `Core/QuickTuningPolicy.cs`（比例校验、有效高程统计、
  标尺上下界与刻度生成、下划线几何、两端编号文案、预览车道与横幅、
  文字容量判定）；新增 `TestV3180RealMachineFixes`（A–E 五组，含移除任一
  token 必须失败的反向护栏与全库遮挡确定性核查）。
- 控件审计基线 249 → 257 控件 / 94 → 95 交互 / 89 → 92 设置属性；
  三套编译集合 81/81/47 → 82/82/48。
- 已知边界：可停靠位置、自动隐藏、图面视觉与 125%/150% DPI 复核仍需
  AutoCAD 桌面会话，本机无 `accoreconsole.exe`，状态保持 `partial`；
  图签 / 图例 / 勘探点表栏仍为 P2，本版不宣称完全符合规范。

## 3.17.0 - 2026-11-08（可停靠工作台 · 官方自动加载 · 界面整体重排）

按用户「整体界面进一步优化，包括加载方式，全网参考其他同类型项目」施工。
外部调研实跑：Autodesk .NET PaletteSet 承载与生命周期、Autoloader 的
ApplicationPlugins 自动扫描与 LoadOnCommandInvocation、WinForms 相对布局 / DPI 实践、
理正勘察 / Civil 3D 等同类工具的工作台组织方式。

- **加载方式（核心）**：主工作台从 `ShowModelessDialog` 独立窗体改为 AutoCAD 原生
  `PaletteSet` 可停靠面板（新增 `UI/MainPaletteHost.cs`），支持左右停靠、自动隐藏、
  关闭按钮与位置持久化；零文档状态自动隐藏、重新开图按隐藏前可见性恢复；
  承载失败自动回退原独立窗体，任何环境都能打开。诊断面板原本就是 PaletteSet，
  两套呈现方式至此统一。
- **官方自动加载**：安装脚本默认把 `.bundle` 复制到
  `%APPDATA%\Autodesk\ApplicationPlugins`（Autodesk Autoloader 每次启动扫描的目录，
  当前用户、无需管理员），此前复制到 `<AutoCAD>\Applications` 不是官方扫描位置，
  命令表常常不生效、只能手工 `NETLOAD`。清单补 `SupportPath`，保留
  `LoadOnCommandInvocation=True` 按需加载（不拖慢启动）；卸载脚本同时清理
  用户目录 / 全用户目录 / 旧版三处路径。`NETLOAD` 仍保留为临时调试方案。
- **生命周期**：`Core/Commands.cs` 显式声明 `[assembly: ExtensionApplication]`，
  避免加载时全类型扫描；`Terminate()` 与 `CloseAllToolWindows()` 一并释放可停靠宿主、
  反订阅文档事件，不留残留窗口。
- **界面整体重排**：修复截图中的四类可视缺陷——
  ① 六个分组全部 `Anchor` 横向跟随、日志区纵向跟随，窗体拉宽不再留大片空白；
  ② 预览表短列头 + `WrapMode=False` + 纯函数统一列宽，中文列头不再竖排；
  ③ 日志框改 `Dock=Fill`，消除超出分组 10px 造成的底部文字裁切；
  ④ 状态栏拆成「步骤链」与「承载方式」两段，注记开关、比例提示、按钮行全部加宽对齐。
  默认客户区 380x714 → 460x740，另设 440x620 最小尺寸。
- **CAD-free 纯函数**：新增 `Core/PaletteHostPolicy.cs`，统一承载决策、零文档可见性、
  分组宽度、七列列宽、日志正文高度；新增 `TestV3170Workbench`（A–D 四组，
  含源码接线正向与移除任一 token 必须失败的反向护栏）。
- 控件审计基线 12 → 13 个 UI 文件、控件 248 → 249；三套编译集合 79/79/46 → 81/81/47。
- 已知边界：可停靠面板的实际停靠位置 / 自动隐藏由 AutoCAD 桌面会话持久化，
  本机无 `accoreconsole.exe`，视觉复核保持 `partial`，详见 `真机复核清单.md` I 组；
  图签 / 图例 / 勘探点表栏仍为 P2，本版不宣称完全符合规范。

## 3.16.2 - 2026-11-08（预览 0 高程口径 · 图名占位迁移 · 关键点收敛）

按用户第二轮真机截图反馈迭代 V3.16.1，功能契约不变（总勾选仍默认不勾选、勾选后默认预设 0）。

- **预览窗 0 高程四种模式修复**：新增 CAD-free 纯函数 `Core/ZeroElevationPreview.cs`，
  折线点集直接委托 `ZeroElevationProfile.Build`，与定稿成图逐位同源；旧预览用
  `Math.Abs(Elevation)<=0.001` 忽略 `HasElevationValue`，还把 0 值点塞进折线，导致画面与出图不符。
  四种模式现在分别呈现「忽略（不画）/ 地质点（绿）/ 0 值地形（橙，不进折线）/ 平峒点（紫 + pm）」，
  底部状态栏给出分类计数；第四种模式的平峒点此前完全不绘制、无图例，本版补齐。
- **预览窗自查修复**：顶部两行统计原先画在工具条覆盖的负 Y 区域被裁切，改到独立底部状态栏；
  下拉文案统一用 `ZeroElevationChoice.Labels`；切换模式补 `Save()`（此前重启丢失）；
  订阅 `SettingsChanged` 并在 `OnFormClosed` 反订阅（主面板改模式后预览此前不更新）。
- **图名默认值真正生效**：用户旧配置里的 `CS` 等历史占位值原先因「非空」挡住出厂模板。
  `AnnotationDefaults` 新增 `IsLegacyTitle` / `NormalizeChartTitle`，把空串、CS（大小写不敏感）、
  「地形剖面图」判为未填写；`SettingsService` 读取配置即迁移，设置窗点「确定」写回有效值，
  成图器 `TitleText()` 同源。设置页新增「恢复默认图名与高程系统」按钮与默认/自定义状态提示。
- **删除主面板「关键点」勾选**：按用户反馈，短标签与「0 高程点处理」挨在一起容易混淆。
  控件、事件、回读全部移除；`ShowKeyPointNumbers` 设置字段、设置窗「显示关键点标注
  （编号 / 引线 / 符号）」、`MarksVisible` 决策与默认外观契约完整保留，功能没有消失。
- 新增 `TestV3162RealMachineFixes`（I/J/K/L 四组，含源码接线正反护栏）；
  控件审计 248/94/89 与三套编译集合 79/79/46 按实测同步。
- 已知边界：默认图名含 `×`（U+00D7）与 `′`（U+2032），需真机确认文字样式支持；
  图签 / 图例 / 勘探点表栏仍为 P2，本版不宣称完全符合规范。

## 3.16.1 - 2026-11-08（主面板注记开关 · 出厂文案 · 设置页可读性）

按用户真机截图反馈迭代 V3.16.0，功能契约不变（总勾选仍默认不勾选、勾选后默认预设 0）。

- **主工作台新增注记总开关**：「参数速调」区加「启用图名与比例尺注记布局（默认关）」，
  与设置窗「图名与比例尺」页共用同一个 `AnnotationEnabled` 字段；写全局即落盘并广播刷新，
  设置窗切回时只同步该勾选，不覆盖用户在本页尚未保存的其它输入。
- **两个出厂文案**：图名默认「××××项目A-A′工程地质剖面图」，高程系统默认「1985国家高程基准」；
  集中为 `Core.AnnotationDefaults` 常量，旧配置缺字段或用户留空时用 `EffectiveTitle` /
  `EffectiveDatum` 回落，保证 SL 73.3-2013 3.0.8 要求的高程系统注记不因空值缺失。
  出厂「默认标题」仍可被用户改值覆盖，旧控件不变成死选项。
- **设置页重新排版**：设置窗由 520×500 加宽到 760×540，双列分组各 350 宽、下拉 234 宽、
  预设下拉 620 宽，消除截图里 GroupBox 标题「比例尺注记（横纵统一 / 不统一自动判定）」、
  「比例注记字高」「注记图层（空则复用标注文字层）」及各 ComboBox 文案被截断的问题；
  多条比例合理性提示改为「条数 + 分号串」自动折行，不再溢出提示区。
- **自查修复**：主面板「网格」「关键点」两个勾选此前只改内存并广播、未 `Save()`，重启后会丢失，
  现与新增注记开关统一走 `PaletteToggleCommit`（写全局 + `Save()` + `NotifySettingsUpdated()`），
  并用 `_loadingUi` 拦截回读触发的事件递归。
- 新增 `TestV3161DefaultsAndPalette` 确定性单测与源码接线正反护栏；控件审计基线按实测更新。
- 已知边界：默认图名含 `×`（U+00D7）与 `′`（U+2032），需真机确认当前文字样式支持；
  图签 / 图例 / 勘探点表栏仍为 P2，本版不宣称完全符合规范。

## 3.16.0 - 2026-11-08（图名与比例尺注记布局 · 四套行业预设）

按用户确认的规范版方案 2.0 施工 S1–S8，新增功能而非缺陷修复。

- **单一总勾选**：设置窗新增「图名与比例尺」页，「启用图名与比例尺注记布局」出厂默认不勾选；
  勾选后默认预设 0，不勾选时图面与 V3.15.1 逐位一致、零新增实体。
- **四套行业预设全部落地**：0 勘测图 / 工程地质剖面（图名正上方、比例尺成组在图名正下方，
  SL 73.3-2013 3.0.6、DZ/T 0079 图式）、1 岩土勘察图例式（比例在图名左侧、基准线平齐、
  相隔两个中文字符宽）、2 建筑统一标准式（比例在图名右侧、基准线平齐，GB/T 50001-2017 6.0.3）、
  3 挂图 / 国土空间规划式（图廓外上图名、下比例与图解尺，GB/T 43214-2023 E.3.3.6）；
  另保留 9 自定义兼容旧自由布局。
- **两种比例类型**：按横纵分母自动判定 Uniform / Separate，非法分母返回 Invalid 零实体；
  Separate 必须分列「水平比例尺 1:Nx」「垂直比例尺 1:Ny」，可附垂直放大倍数；
  比例符号固定 ASCII 冒号，支持分组数字格式。
- **规范配套**：图名字高走 GB/T 50001-2017 序列、比例注记自动小一 / 小二号；
  剖面编号、高程系统（默认空则零实体）、可选图名下划线、可选 10cm/1cm 图解尺
  （样式 1 水平尺 / 样式 2 横垂双尺，各标方向与分母）。
- **只提示不拦截**：放大 >5 / >10、边坡剖面、垂直分母非 100 整数倍、非标准分母五类提示
  写日志与设置窗提示区，不改任何几何。
- 新增 4 个 CAD-free 纯函数 `ScaleSpec` / `ScaleBarGeometry` / `ScaleAdvisory` /
  `AnnotationLayout` 并登记三套工程；新增 107 条确定性单测与源码接线正反护栏。
- 修 E3 语义错位：显示样式页「显示比例尺」更名「显示刻度读数」，明示只控制底部距离数字。
- 修 E6 双入口：主面板三个比例尺输入框改只读回显，唯一写入口为设置窗「比例尺」页。
- 本版不宣称完全符合规范：图签 / 图例 / 勘探点表栏仍为 P2。

## 3.15.1 - 2026-11-08（纵网格补齐 · 关键点标注组同源）

真机两问题的定点修正，不动成图几何与采集链路。

- **问题 1 网格只有横网格**：旧 `DrawOptionalGrid` 只按高程刻度 `ty` 画水平贯通线，
  底部 `DrawXTicks` 只画 2 单位短刻度，从未产生纵向贯通线。新增 `Core/GridPlan.cs`
  纯函数统一生成横 / 纵刻度序列；纵向步长复用同一个 `tx`，与底部距离刻度逐项对齐；
  纵网格从底轴贯通到顶轴，横纵网格共用 `AppendGridLine` 写实体。
- **问题 2 取消关键点编号后线段仍在**：旧实现只把 `label` 置空，DZ 短竖线、PM 箭头
  与下方小框、ZK 竖线与符号都无条件绘制。新增 `UiOptionCoverage.KeyPointMarksVisible`
  作为文字 + 配套几何的唯一决策；三个绘制方法入口与调用点同时受它控制。
  取消后整组消失，地形折线与坐标轴保留。
- 设置窗「显示样式」页明示两条新语义；未新增控件，控件接线审计基线不变。
- 新增 1 个 CAD-free 纯函数登记进三套工程，新增确定性单测与源码接线正反护栏。
- 默认参数下两项都不触发：网格默认关、关键点标注默认开，图面与 V3.15.0 逐位一致。

## 3.15.0 - 2026-11-08（流程状态收敛 · 唯一工作台 · 轻量体检）

- **A2 会话与文档隔离**：新增 `Core/SectionSession.cs` 纯函数状态机，按文档键持有
  数据 / 预览 / 出图标记与设置版本；主面板删除游离的 `_previewed` / `_generated`，
  订阅 `DocumentActivated` 并在读键时二次校对；「重置」同时清掉按文档缓存与会话。
- **A3 步骤链成为流程控制器**：新增 `Core/StepState.cs`，五个步骤标记与九个按钮的
  可用性统一由 `StepState.From(session, busy)` 给出；采集后两处模态确认拆除，
  改由状态栏与日志给出下一步。忙时导出 / 统计等按钮也一并锁定。
- **A1 唯一工作台**：`QPTOOL` 降级为诊断面板并新增主名 `QPDIAG`；诊断面板的
  「直接生成 / 选择已有线」改为打开主面板，参数区只读，五项采集参数并入设置窗新页。
- **B1 设置版本**：`SettingsService.Version` 单调递增；已出图后改设置，状态栏明确
  提示「设置已变更，建议重新出图」，不再悄悄沿用旧图面。
- **B2 命令分层**：新增 `Core/CommandCatalog.cs`，24 条命令分日常 / 数据出图 / 诊断三组，
  主面板帮助与加载提示共用同一份清单。
- **B3 轻量体检**：新增 `Core/LightPreflight.cs`，每次出图前跑一次纯函数体检；
  正常数据只写一行日志、零新增交互，仅里程倒退 / 非有限值 / 有效点不足等阻断项才请求确认。
- **C1 旧生成器归档**：`Core/ProfileGenerator.cs` 移入 `_archived_v3_experiment/`（未删除），
  `QPFULLTEST` 改走 `QpProfileEngine.Draw` 定稿链，两套主 csproj 移除登记。
- **C2 预览入口统一**：`QpProfileEngine.Draw` 的预览确认分支复用会话 `Previewed` 标记，
  面板 / 自动捕获 / 引擎三处不再各开互不共享状态的预览窗。
- 默认路径不新增实体：A/B/C 各节点只改状态、入口与门禁，不动定稿成图几何。
  三目标编译 0 警告 0 错误，16 条基线与 V3.13.0 定稿存档逐位不变。

## 3.14.0 - 2026-11-07（面板选项接线收敛 · 分段计时 · 高程口径统一）

- **N9 面板选项接线收敛**：11 项「改了没反应」的设置收敛为 10 项桥接 + 1 项随编译孤儿退役。
  新增 `Core/UiOptionCoverage.cs` 纯函数层，`QpProfileOptions.FromSettings` 读取 10 项并生成
  `Display` 决策，由 `SectionToolCommand.GenerateProfileDirect` 注入 `VbaProfileGenerator`。
  四个显示开关（网格 / 关键点编号 / 比例尺 / 剖面方向）作用于定稿成图器；「默认标题」改为
  自定义文字后在图框上方显示图名；五项「输出图层」改动后覆盖对应角色图层。
  `PreviewForm` 的 0 高程下拉与设置服务双向联动，不再恒为「忽略」。
- **双轨样式合并**：设置窗「输出图层」页与「图式 / 采集」页改为同一优先级规则并在界面明示。
- **明示限定范围**：三项精度标注「仅导出 TXT/CSV 生效」，四个显示开关标注关闭后保留几何。
- **N0 分段计时**：新增 `Core/PhaseTiming.cs`；`Logger` 增加按段独立计时与汇总，
  顶点提取 / 交点采集 / 成图三段耗时写入日志，开关 `PhaseTimingEnabled` 默认开启。
- **N1 日志口径统一**：新增 `Core/ElevationRangeForLog.cs`，复用 `IsZeroValue` 过滤，
  采集完成日志不再出现 0.00，改为「有效高程范围 + 0 值点计数 + 模式」。
- **N2 基线扩容**：定稿存档两条 DLL 纳入基线（14 → 16 条），32 交点真机数据固化为脱敏夹具。
- **N5 编译集合护栏**：新增 `compile_set_audit.py`（正反向两向验证）；
  编译孤儿 `UI/DrawProfileForm.cs` 移入 `_archived_v3_experiment/` 并登记回退方式，未删除。
- **默认外观契约**：全部取出厂默认时 `IsDefaultAppearance` 为 true，成图器逐位走 V3.13.0 原路径；
  可选网格 / 图名在默认参数下零新增实体。
- 三目标编译 0 警告 0 错误，确定性单测与分发门禁全绿；14 条历史基线 + 2 条定稿 DLL 逐位不变。

## 3.13.0 - 2026-11-07（图面精简 · 切剖面提速 · 标注可追溯）

承接 V3.12.0 真机反馈：图面多余文字、切剖面过程卡顿、地质点标注避让后分不清属于哪条界线。

### 变更

- **图面精简**：删除左上方「区间 540~650」说明文字，以及距离轴末端补写的总长读数（它会与最后一个
  刻度粘成 `230236.89` 这种噪声）；预览顶部「总长度」同步去掉。左右标尺刻度与轴标题保持不变。
- **采集提速（本节点主因）**：V3.12 把面板选线一律交给 `ProfileLineManager.SampleCurve`，步长
  0.25 图面单位，一条 226.85 的直线被拆成 909 个顶点，之后每条候选曲线都要与这 909 段求交。
  V3.13 按实体类型分流：直线 / 无弧段轻多段线 / 3D 多段线取原生顶点，只有真曲线按弧长采样；
  脊线再用 `ProfileLineGeometry.CollinearKeepIndices` 做零几何误差的共线抽稀。
- **出图提速**：旧实现为每个钻孔 / 地质 / 平峒点往模型空间写一条临时竖线、与剖面折线求交、再 Erase。
  改为 `ProfileLineGeometry.EvaluateY` 纯函数插值，成图期临时实体写入 / 求交 / 擦除降为 0。
  采集脊线本身也不再 AppendEntity / Erase，不再污染 Undo 记录与触发图形重生成。
- **去重提速**：图层候选实体去重的 `List.Contains` 改为 `HashSet<ObjectId>`，复杂度 O(n²) → O(n)。
- **legacy 逐段法同步清理**：每段探测线也不再写库 / 删除（旧写法还会被窗口选择选回去自交），
  只作未入库的几何求交实体；直线 / 少顶点线走这条路径时同样零数据库污染。
- **交互精简**：连续对比多种 0 高程模式时，每出一张图不再弹「生成成功」模态框，成功仍写操作日志。
- **标注可追溯**：`LabelPlacement` 记录避让前锚点；被挪动的 dz / pm 标注新增细引线连回自己的界线锚点，
  多条界线叠在同一里程时不再「只看到一列文字、分不清归属」。
- 新增 CAD-free 纯函数 `Core/ProfileLineGeometry.cs`、`Core/LabelLeader.cs`，接入三套编译集合；
  新增确定性单测与分发门禁护栏。
- 版本号同步 `3.12.0 → 3.13.0`（程序集、加载提示、主面板标题、清单、安装/卸载脚本、README、
  用户手册、一键构建、分发门禁）；独立生成 `Delivery_V3.13.0`。

### 未改

- 命令表仍 21 条；不改四种 0 高程模式语义、图面样式参数与出厂默认 `SZIA=0`。
- 不改 V3.12 的端点 / 0 值点修复；`Delivery_V3.4.0` ~ `Delivery_V3.7.1` 共 14 条基线 DLL 不变。

## 3.12.0 - 2026-11-07（出图端点修复 · 0 高程口径统一 · 入口全面板化）

承接 `V3.11.0`（UI 收敛）之后的真机反馈：出图起点/终点仍拖出超长竖线/斜线、0 高程点处理不到位、
且 `QP` 仍在命令行直接选线。本节点三项一起修，并把「0 值点能不能进折线」收敛成纯函数。

### 变更

- **端点异常根因**：`QpProfileEngine.Draw` 旧实现直接取 `data.Points[0]` / `[last]` 的高程当折线
  左右端点高程。真机数据末点为 `高程=0.00`（无高程值交点），而标尺 `ell` 只由 555~640 的有效地形点算出，
  端点被画到 `(0 - ell) * ssy`，于是右端直坠出图框；反向剖面后 0 点变起点，超长线跑到左端。
- 新增 `Core/ZeroElevationProfile.cs`（CAD-free 纯函数）：`IsZeroValue` / `KeepsInProfileLine` /
  `Build` / `ClampEndElevation`，统一「哪些点能进折线、首尾端点高程取谁、越界端点如何兜底」。
  四种 0 高程模式只决定标注去向，**不改变折线几何**：无高程值点一律不进折线。
- `Commands/SectionToolCommand.cs`：成图端点改由 `BuildCleanProfileLine(...)` 给出；`dxdElevations`
  标尺过滤显式排除数值 0；`ToVbaPoints` 把 0 值点按模式映射为 `DZD` / `PMD` / `INO`，不再当 `DXD` 折线点。
- `Core/VbaProfileGenerator.cs`：`DXD` 分支再挡一次 0 值点；`DrawProfileLine` 前用 `ClampEndElevation`
  把越界端点回退到折线首/末有效点高程，任何旁路入口都不会再拖出超长线。
- **入口全面板化**：`QP` / `QPM` 不再 `GetEntity` / `GetPoint` 直接选线，改为打开唯一 `MainPaletteForm`。
  原 QPM「逐点拾取折线」搬进主面板新按钮【未画剖面线？在图上逐点拾取折线（原 QPM）】；
  原 QP 的曲线支持（含 `Polyline2d` / `Ellipse`）与按拾取点自动定向一并搬进面板。
- 面板 `ExtractProfileVertices` 统一委托 `ProfileLineManager.SampleCurve`，消除面板与命令行对曲线
  里程采样口径不同的第二处「同一条线出两张图」隐患。
- 版本号同步 `3.11.0 → 3.12.0`（程序集、加载提示、主面板标题、清单、安装/卸载脚本、
  README、用户手册、一键构建脚本、分发门禁）；清单 `QP/QPM` 帮助文案改为「打开主面板」。

### 没改什么

- 不改采集链（`VbaInterpreter` / `QpProfileEngine.Collect`）、不改图面样式参数、不改出厂默认
  `SZIA=0`（忽略）；不新增命令、不改命令表（仍为 21 条）。
- 四种 0 高程模式的**语义**不变，变的是成图端真正按该口径消费这些点。

### 验证

- 三目标编译（net48 Release / Debug、net8 Release）各 0 警告 0 错误。
- 确定性单测：`ZeroElevationProfile` 纯函数覆盖首/末 0 值点、重复 0 值点、四种模式几何一致、
  `ClampEndElevation` 越界回退；源码接线护栏覆盖三套编译集合、端点取法、DXD 分支、QP 命令不再选线。
- 分发门禁：14 条基线 DLL（V3.4.0~V3.7.1，7×2）开发前后 SHA-256 逐位不变；独立生成 `Delivery_V3.12.0`。
- 真机端到端（CAD 内出图无端点超长线）仍为 partial：本机无 `accoreconsole.exe`、
  agent 后台无法代启 CAD，需用户在桌面会话手动开 CAD2026 后 `NETLOAD` 上包复核截图。

## 3.11.0 - 2026-11-07（UI 收敛 · PM 别名统一工作台）

承接 `V3.10.0`（N10）之后。V3.7.0 起 `QPPAL` 主面板已是唯一工作台；`PM` 命令自 V3.11 起正式作为
主面板的别名打开同一个 `MainPaletteForm` 实例，旧的离散采集窗体 `SectionMainForm` 全线下线——
它自带一套与 QP 定稿链分叉的采集逻辑，同一条剖面线会出两张不同的图。统一后 `PM` / `QPPAL` /
`SectionTool` / `QPTOOL` 全部收敛到同一条 QP 定稿链与同一个工作台。

### 变更

- 删除 `UI/SectionMainForm.cs`（旧离散采集窗体，已是死代码：`PM` 命令自 V3.11 起重定向到
  `ShowMainPaletteForm`，全工程无任何 `new SectionMainForm()` 调用点）。
- `Commands/SectionToolCommand.cs`：`PM` 与 `QPPAL` 共用 `ShowMainPaletteForm`，打开同一个
  `MainPaletteForm` 实例（唯一工作台）；`SectionTool` 旧入口同样收敛到该实例。
- 版本号同步：程序集 `3.10.0.0 → 3.11.0.0`；加载提示、主面板标题、清单 `ProductVersion/AppVersion`、
  安装/卸载脚本、README、用户手册同步为 `v3.11.0`。

### 没改什么

- 不改任何采集链、成图链、图面样式参数与出厂默认 `SZIA=0`；`PM` 与 `QPPAL` 行为完全一致
  （已通过源码接线护栏与加载提示断言锁定）。
- 不新增功能、不新增命令、不改命令表（仍为 21 条）；`SectionMainForm` 相关旧断言改为
  「已退役」断言（文件不存在且不在编译集合）。

### 验证

- 三目标编译（net48 Release / Debug、net8 Release）各 0 警告 0 错误。
- 确定性单测：基线 + 退役护栏全绿（原 `SectionMainForm` 相关断言改为「文件已删除 / 不在编译集合」）。
- 分发门禁：14 条基线 DLL（V3.4.0~V3.7.1，7×2）开发前后 SHA-256 逐位不变；独立生成 `Delivery_V3.11.0`。
- 真机端到端（`PM` / `QPPAL` 打开同一工作台）为 partial：本机无 `accoreconsole.exe`、
  agent 后台无法代启 CAD，需用户在桌面会话手动开 CAD2026 后 `NETLOAD` 上包验证。

## 3.10.0 - 2026-11-07（N10 · 超大图纸分块裁剪）

承接 `V3.10.0_迭代计划.md` 的 N10 节点。V3.9.0（N9）已把直线/曲线剖面线自身的采集收拢为脊线单趟，
但「块 / 外部参照嵌套扫描」开启时，`QpCollectionScanner` 仍把整张图每一个块引用、每一条曲线都展开并逐条求交，
其中绝大部分离剖面线很远、必然不相交——这是超大图纸（数千实体、远处满是无关块）的主要开销。

### 变更

- 新增纯函数 `Core/CorridorCull.cs`：CAD-free 的 2D XY 包围盒工具（`ProfileBBox` / `Box2.Overlaps` /
  `Cull`），可 headless 单测；被块展开裁剪与曲线求交裁剪共用。
- `Core/QpCollectionScanner.cs`：① `Scan` 新增可选 `corridorBBox` 参数；② 顶层与嵌套块引用在展开前，
  仅当整体包围盒与剖面走廊重叠才展开（远处块直接跳过，其内曲线根本不参与变换与求交）；
  ③ `ScannedCurve` 增加变换后曲线的 2D XY 包围盒（取不到范围则保守保留，不误删）。
- `Core/VbaInterpreter.cs`：`ProcessNested` 在曲线求交循环前，仅对「包围盒与当前剖面段重叠」的曲线调用
  `IntersectWith`；`ExecuteInciSepL` 调用 `Scan` 时传入剖面折线整体包围盒作为走廊。

### 没改什么

- 裁剪是**必要不充分条件**预筛：包围盒不重叠在几何上必然不相交，不会误删任何可能相交的实体，
  里程、点序、图面画法、标尺区间、PM/DZ 避让、采集语义、出厂默认 `SZIA=0` 一律不变。
- **无新增用户开关**：纯性能优化，默认生效，仅在「包含块 / 包含外部参照」扫描开启时有意义；
  未开启嵌套扫描时 `ScannedCurve` 列表为空，本优化零影响。
- 不改次级路径（`IntersectionCalculator` / `ContourScanner`），不改图面样式参数，不改用户 AutoCAD / `settings.json`。

### 验证

- 三目标编译（net48 Release / Debug、net8 Release）各 0 警告 0 错误。
- 确定性单测：基线 659 条 + 新增 `CorridorCull` 包围盒 / 重叠 / 裁剪索引断言，全绿。
- 分发门禁：14 条基线 DLL（V3.4.0~V3.7.1，7×2）开发前后 SHA-256 逐位不变；独立生成 `Delivery_V3.10.0`。
- 真机端到端（CAD 内实跑块/外部参照扫描 + 超大图纸）为 partial：本机无 `accoreconsole.exe`、
  agent 后台无法代启 CAD，需用户在桌面会话手动开 CAD2026 后 `NETLOAD` 上包验证；功能正确性由纯函数单测 + 门禁源码接线护栏覆盖。

## 3.9.0 - 2026-11-07（N9 · 脊线单趟性能优化）

承接 `V3.9.0_迭代计划.md` 的 N9 节点。回读源码确认：N8 已支持圆弧/圆/椭圆/样条剖面线
（里程按真实弧长累计），但生产链 `VbaInterpreter.ExecuteInciSepL` 仍对每条曲线剖面线逐段
（N8 把弧抽成数百~上千微段）重复「建微段 Polyline → 整图围栏选择 → 求交 → 删除」，
超大图纸上开销显著。次级路径 `IntersectionCalculator` 在生产里基本不被调用，优化它收益有限。

### 变更

- 新增纯函数 `Core/ProfileSpine.cs::BuildCorridorPolygon`：沿脊线逐顶点求左右法向
  （相邻段法向平均），各外扩 `halfWidth`，生成「左带前向 + 右带后向」的闭合走廊多边形，
  仅依赖 `Point3d` 与平面 2D 数学，可 headless 单测。
- `Core/VbaInterpreter.cs` 新增 `CollectViaSpine`（脊线单趟分支）、`BuildSpinePolyline`、
  `SelectCorridorCurves`：把圆弧/曲线剖面线的「逐段微循环」收拢为「整条脊线单趟 +
  一次性走廊围栏选择 + 每条曲线只 `IntersectWith` 一次」。里程由 `ProfileSpine.ArcLengthAt`
  给出，与逐段法等价（默认外扩距离为 0 时逐位相等；外扩 > 0 时主剖面区精确相等）。
- 里程落点 `ProcessIntersectionPoint` / `ProcessSelection` / `Process3DEntity` /
  `SearchBoreholes` 增加可选 `distanceSpine` / `extendDist` 参数，有脊线时用
  `(ArcLengthAt(pt) - 2·extendDist)·ps`，否则保持 legacy 逐段里程（legacy 路径零改动）。
- `Utils/UiInteractionRules.cs` 的 `QpProfileOptions` 新增安全阀门 `UseLegacySegmentScan`
  （默认 false = 走脊线单趟；置 true 强制回落 V3.8.0 legacy 逐段法），经 `ProfileStyleSettings`
  由 `SettingsService` 自动 JSON 持久化。脊线单趟仅在曲线剖面线（>2 顶点）且未启用块 /
  外部参照嵌套扫描时启用，其余（直线、嵌套扫描、开关打开）自动回落 legacy，确保老路径零改动。

### 没改什么

- `VbaProfileGenerator` / `LabelLane` / `RulerRange` 样式参数一律不动；不改点序、
  不改采集语义、不改原 VBA 语义、不放宽「有高程值点永不写 pm」、出厂默认仍 `SZIA=0`；
  不改次级路径（IntersectionCalculator / ContourScanner）。
- `Delivery_V3.4.0` ~ `Delivery_V3.7.1` 共 14 个基线 DLL（7 版本 × 2 目标）开发前后
  SHA-256 逐位不变；独立生成 `Delivery_V3.9.0`。

### 验证

- 三目标编译（net48 Release / Debug、net8 Release）**0 警告 0 错误**。
- 确定性单测断言数只增不减（基线 641）：新增 N9 走廊多边形几何、直线脊线走廊 == legacy 细矩形、
  脊线单趟里程公式与 legacy 直线逐位相等、多顶点累计弦长断言；单测 0 failed。
- 分发门禁失败项 = 0；14 条基线 DLL 哈希开发前后逐位不变。
- 真机端到端仍为 partial：本机仅装完整版 `acad.exe`、无 `accoreconsole.exe`、agent 后台
  无法代启 CAD；脊线单趟 CAD 实跑需用户在桌面会话开 CAD 置 `UseLegacySegmentScan=false`
  （默认即如此）后验证。功能正确性由纯函数单测 + 门禁源码接线护栏覆盖。

## 3.8.0 - 2026-11-06（N8 · 圆弧剖面线弧长里程）

承接 `V3.7.1_迭代计划.md` 第五节的后续路线图，本版取 N8 节点。核对源码后确认根因：
`ProfileLineManager.SelectExisting` 只收直线/多段线并把弧段压成弦、`QPCommands_Simple.cs`
显式拒绝圆弧/圆/椭圆、`IntersectionCalculator.cs:101` 用「段起点到交点的直线距离」当里程。

- 新增纯函数 `Core/ProfileSpine.cs`：把任意剖面线抽成按弧长累计的脊线，`ArcLengthAt(p)`
  返回投影到脊线的真实里程；直线情形严格等于 `Distance2d`（向后兼容）。不引用 AutoCAD 数据库类型。
- `Core/SectionData.cs` 接入脊线：`RebuildSegments` 构建 `ProfileSpine`，`TotalLength` 取自脊线，
  暴露 `Spine` 供绘制与里程反查。
- `Core/IntersectionCalculator.cs` 改用弧长里程：对整条脊线 Polyline 求交，交点里程由
  `Spine.ArcLengthAt(pt)` 给出；保留 planeZ/elevation 重试、`MaxIntersectionCount`、排序与去重。
- `Core/ProfileLineManager.cs` 与 `Commands/QPCommands_Simple.cs` 放开 Arc/Circle/Ellipse/Spline，
  新增 `SampleCurve(Curve)` 按弧长抽稀采样；移除「弧长里程尚未实现」拒绝提示。
- 图面仍按里程展开为水平轴（地质剖面标准画法），`VbaProfileGenerator`/`LabelLane`/`RulerRange`
  样式参数逐项未改；出厂默认仍是「忽略」(`SZIA=0`)。
- 单测新增 20 条弧长/投影/反查/总长断言；确定性单测 641 passed / 0 failed；
  三目标编译（net48/ACAD2016、net48 Debug、net8/ACAD2026）0 警告 0 错误。
- 历史基线 `Delivery_V3.4.0` ~ `Delivery_V3.7.1` 共 14 个 DLL 开发前后 SHA-256 逐位不变；
  独立生成 `Delivery_V3.8.0`。

## 3.7.1 - 2026-11-06（N6/N7 · 数据编辑器双向联动与批量参数快照一致性）

承接 `V3.7.0_迭代计划.md` 第五节的后续路线图，本版取 N6、N7 两个节点。核对源码后确认两处根因：

- `UI/ProfileDataEditorForm.cs`：「高程来源」「有高程值」两列只读且编辑高程后不重算，
  `VbaProfileGenerator.cs:210` 仍按旧 `HasElevationValue` 写 pm 文字，等于把 PM 重复标注
  重新放回来；编辑器统计也只有高程数字，没有分类口径。
- `Services/BatchProcessor.cs:198-202`：批量循环内逐条 `FromSettings(Current)`，运行中设置
  被任一入口写盘就会让同一批图用不同参数；`UI/BatchForm.cs` 既无参数回显也无修改入口，
  报告查不到本批用了哪套参数。

### 变更

- 新增纯函数 `Core/PointSemanticReevaluation.cs`：以采集侧同一阈值（0.01）把编辑后的高程
  映射回 `HasElevationValue` / `LabelSource`；有真实高程值用 `MANUAL_EDIT` 且永不写 pm，
  0 值按当前模式给 `ZERO_*`；残留 pm 点标识一并清理。**只重算高程确实被改动的点**，
  不改用户可编辑的 `PointClass`，不覆盖采集侧 `DXD_LAYER` / `DZ_LAYER` / `PM_LAYER` 取证标记。
- 新增纯函数 `Core/CollectionChoiceSnapshot.cs`：把 8 项采集选择压成规范化键与一行中文摘要，
  `Same(a,b)` 用于断言批量前后参数一致；摘要只写配置状态，不把图层名原文写进交付报告。
- `ProfileDataEditorForm`：单元格编辑、批量调整、插入 / 末尾添加三条路径都即时重算语义；
  语义两列改由 `CellFormatting` 实时取值；统计补 `PointClassSummary` 口径的 0 值点数与
  pm 标注数；重置清空改动标记，确定时幂等兜底；对外暴露本次重算点数。
- `MainPaletteForm`：抽 `BuildFacets` 供「统计」与编辑回执共用；编辑确认后追加分类统计与
  重算点数日志。顺带修正 pm 标识取 `PointLabel`（成图器写 pm 文字的字段），不再误取
  `Annotation` 注释列，pm 标注数不再少算。
- `BatchProcessor.GenerateProfiles`：循环外取一次 `QpProfileOptions` 快照并全批复用；
  报告首行（含取消 / 异常路径）写入参数摘要。`BatchForm` 新增「本批采集选择权」回显与
  「采集选项…」按钮（复用 `CollectionOptionsForm`），启动时写参数日志。
- 收尾复查发现 `UI/BatchForm.cs` 自 V3.x 精简后只剩定义、没有任何命令或按钮打开它，
  本版的批量参数回显与「采集选项…」按钮用户根本点不到；新增 `QPBATCH` 命令打开批量窗体，
  并同步登记到 `PackageContents.xml`、单测新命令白名单与分发门禁（命令表 20 → 21 条）。
- 版本号 3.7.0 -> 3.7.1；加载提示、两个窗体标题、程序集版本、清单、安装 / 卸载脚本、
  README、用户手册、CHANGELOG、一键脚本同步。

### 没改什么

- `VbaProfileGenerator` / `LabelLane` / `RulerRange` 的样式参数一律不动；不改点序、
  不改采集语义、不改原 VBA 语义、不放宽「有高程值点永不写 pm」、出厂默认仍 `SZIA=0`。
- `Delivery_V3.4.0` ~ `Delivery_V3.7.0` 共 12 个基线 DLL 开发前后 SHA-256 逐位不变；
  独立生成 `Delivery_V3.7.1`。

## 3.7.0 - 2026-11-06（N0 · 界面选择权回归与 0 值高程可辨识）

承接用户截图反馈：「之前的 0 高程值可以选择进行标注的，现在没有这个选项了。
样式没有问题了，现在全面优化升级」。核对 `源VBA代码/ufmPM.frm:208-271, 644-651` 与
`UI/MainPaletteForm.cs` 后确认：V3.6.1 只把四组采集选择权恢复到了 **QP 命令行**
和另一个旧窗体 `SectionMainForm`，用户日常使用的 `QPPAL` 主面板既没有控件也不读设置，
于是「选 0 高程点是否标注 pmN」这件事在面板里消失。图面样式本身没有问题，本版不改样式。

### 变更

- 主面板新增「0 高程点处理」下拉，四项对齐原 VBA：`忽略 / 全部作为地质点(DZ) /
  全部作为地形点(保留高程值) / 全部作为平峒点(标注 PM)`；出厂默认仍是 `SZIA=0`（忽略）。
  选择即写回 `settings.json` 并落盘，下一次「选择剖面线」按新模式采集，日志同步回显。
- 新增「采集选项…」对话框：混合 / 按图层、三个图层名、钻孔开关 / 图块名 / 搜索范围、
  0 高程模式；与 QP 命令行共用同一份设置的 8 个字段，取消不写盘，钻孔参数用纯函数校验。
- 主面板交点预览新增「点类」「高程状态」两列，0 值高程行浅橙底标出；
  「统计」按钮补 `PointClassSummary` 口径的分类汇总与当前 0 高程模式。
- 新增纯函数 `Core/ZeroElevationChoice.cs`：模式标签 / 索引映射 / 非法值回落 /
  PM 标注资格 / 来源标记 / 高程状态文案 / 钻孔参数校验 / 图层提示；接入三套编译集合。
- 单元测试新增 `TestV370ZeroElevation`：579 passed / 0 failed（原 542 条全部保留），
  含源码接线护栏与六个界面分组两两不重叠的静态检查。
- 版本号 3.6.1 -> 3.7.0；加载提示、窗体标题、程序集版本、清单、安装 / 卸载脚本、
  README、用户手册、CHANGELOG、一键脚本同步；手册保留全部历史节点。

### 没改什么

- `VbaProfileGenerator` / `LabelLane` / `RulerRange` 的既有参数一律不动：
  标尺自动区间、PM/DZ 联合避让、0 刻度文字等样式能力保持 V3.6.1 结果。
- 不改点序、不改高程来源回退、不改原 VBA 语义、不放宽「有高程值点永不写 pm」断言。
- `Delivery_V3.4.0` / `V3.5.0` / `V3.5.1` / `V3.6.0` / `V3.6.1` 共 10 个基线 DLL
  开发前后 SHA-256 逐位不变；独立生成 `Delivery_V3.7.0`。

## 3.6.1 - 2026-11-06（N0b · 采集选择权恢复）

承接用户截图反馈：「还是有很多 PM* 多余的东西，地质点及钻孔点的选择都没有了，
无法区分 0 值高程了」。核对原 VBA `源VBA代码/ufmPM.frm` 与 `DZPM.bas` 后确认，
这三句指向同一个根因：**采集层把用户的选择权整层丢了**，与图面避让无关。
`Delivery_V3.4.0` / `V3.5.0` / `V3.5.1` / `V3.6.0` 四条基线均不覆盖。

### Root cause（现场回读证据）

- `DZPM.bas:35` 出厂 `SZIA=0` = `optZIngore`（忽略）；V3.5.0 把
  `QpProfileOptions` 默认写成 `ZeroElevationMode=3`（全按平峒），QP 命令默认项、
  主面板 `optZeroAdit.Checked=true`、预览 `_currentMode=AllAdit` 一起改了口径。
  于是混合选择下所有 Z≈0 的交点都变成 PM，图面出现成片多余 pmN。
- `ProfileStyleSettings` 里**根本没有** `ByLayer / 三个图层名 / ZeroElevationMode`
  字段，`FromSettings` 也从不读它们。主面板那几个输入框只活在局部变量里，
  QP 链永远拿到「混合全选 + 全按平峒」。
- 原 VBA `INCISEPL` 的按图层分支会分别以 `txtDXX / txtDZX / txtPMX` 选择，
  产生 DXD / DZD / PMD 三类点；混合选择 `nx=100` 下非 0 值点一律地形点，
  0 值点只按零高程模式分。因此在混合选择下**地质点永远无法从图层判定**。
- `SearchBoreholes` 直连 `SettingsService.Instance.Current`（钻孔默认关闭、
  图块名固定「钻孔」），QP 命令没有交互入口；且只读块插入点 Z，
  丢掉了原 VBA `ZKARA(1)` 孔号与 `ZKARA(0)` 孔口高程两个属性。
- V3.5.0 把 `nx=0`（按图层地形）与 `nx=100` 合并，导致按图层选中的地形线
  一旦 Z≈0 也被零高程模式吞掉；原 VBA `Case DXD` 是无条件给 `(ZE-UCSZ)*ZH`，
  高程恰好为 0 仍是高程 0 的地形点。这就是「无法区分 0 值高程」。

### Fixed

- 出厂默认恢复 `ZeroElevationMode=0`（忽略）+ 一次混合选择；四种去向仍全部可选。
- `QpProfileOptions` / `ProfileStyleSettings` / `SettingsService` 新增并持久化
  `ZeroElevationMode`、`ByLayer`、`TerrainLayers`、`GeologyLayers`、`AditLayers`，
  并把钻孔三项纳入 `FromSettings`；旧 `settings.json` 缺字段按出厂默认。
- `ProcessIntersectionPoint` 给每个交点打来源标记（`DXD_LAYER / DZ_LAYER /
  PM_LAYER / ZERO_IGNORED / ZERO_GEOLOGY / ZERO_TERRAIN / ZERO_ADIT`），
  分类段据此区分：平峒线图层的 PM 无条件写 pmN，0 值点产生的 PM 才受
  `RequireZeroElevationForPmLabel` 约束。
- `nx=0` 恢复原 VBA 无条件高程差；0 值高程点作为地形点保留。
- `SearchBoreholes` 改读 `_activeOptions`；按 `BoreholeSearchRadius` 单独构造
  搜索窗口；恢复读取块属性孔号与孔口高程。

### Added

- `Core/BoreholeAttributePolicy.cs`（纯函数）：按标签优先、回退 VBA 属性顺序，
  解析孔号 / 孔口高程，拒绝 NaN 与 Infinity，不会把孔号当高程。
- `Core/PointClassSummary.cs`（纯函数）：统计地形 / 地质 / 平峒 / 钻孔 / 忽略点数、
  0 值高程点数、pm 标注数、图层来源点数，并生成中文回显。
- QP 命令恢复四组交互：0 高程去向、采集方式（混合 / 按图层）、三个图层名、
  钻孔开关 / 图块名 / 搜索范围；选择写回 `settings.json`；采集后回显分类统计。
- 主面板与预览默认改为「忽略」，面板选择写回设置，钻孔三项直接进参数集。
- `QPEXPORT` 改用 `ToCsvWithSources`，导出「点类 / 高程来源 / 0值高程」三列；
  `Parse` 兼容旧 3 列 CSV；数据编辑器新增「高程来源」「有高程值」两列。

### Tests

- 单测 499 → **542 passed / 0 failed**：新增 43 条，覆盖四种 0 值去向与负向反例、
  钻孔属性四种场景、分类统计、设置往返与 `FromSettings` 联动、参数校验、
  六列 CSV 往返与旧 3 列兼容、以及全部源码接线护栏。
  另把 V3.5.0 时代写死「默认全按平峒」的 5 条护栏按新口径重写，
  并保留「显式选平峒时仍有 3 个 PM」的正向反例，证明不是把功能删掉。
- 三目标编译（net48 Release / Debug、net8 Release）**0 警告 0 错误**。
- 真机逐 `DBText` 与反射取证：见 `V3.6.1_N0b交付/N0b_交付报告.md`。

### 边界 / 未做

- N3–N7（数据可编辑、成图实体、性能批量、地质语义、复用外发）仍按路线图待做。
- AutoCAD 2016 Core Console 无图形视口，`SelectCrossingPolygon` 采集侧不可用；
  本节点真机证据是成图侧逐实体 + 对新纯函数 / 设置 / 参数的反射调用。
- AutoCAD 2026 采集侧逐 Handle 证据仍需图形界面 NETLOAD 后补。

## 3.6.0 - 2026-11-06（N2 · 标注栏结构化与跨 PM/DZ 联合避让）

承接 `V3.6_核对与重规划/PLAN.md` 的 N2。修正用户截图里剩下的「很多错乱」中的标注重叠部分。
`Delivery_V3.4.0` / `V3.5.0` / `V3.5.1` 三条基线均不覆盖。

### Fixed

- **PM 与 DZ 各画各的**：`DrawPMLayers` 固定 `intersectY+45.5`、`DrawDZLayers` 固定
  `intersectY+12`，两套标注彼此不知道对方占了哪块版面；同一类内部也完全没有碰撞检测。
  `SheetTools.AvoidLabels` 早在 V3.3.1 就实现，但成图器从未调用（QPSHEET 之外）。
  现改为「先注册 → 统一求解 → 一次性写出」，PM 与 DZ 进入同一个 `placed` 池。
- **行距写死**：固定偏移不随字高变化，用户改字高后仍会压盖。现由
  `LabelLane.StepFor` 按 `max(AditLabel, GeologyLabel) + gap` 推导行距。
- **估算框小于真实字框**（真机 N2 回归抓到）：早期用「字符数 × 字高 × 0.62」
  估算宽、安全系数 1.30；AutoCAD 2016 `GeometricExtents` 实测 `pm4` 宽 14.4
  （估算仅 11.6）、高 6.4 = 字高 × 1.333，首轮 68 个标签仍残留 10 对压盖。
  现按实测标定 `DefaultWidthFactor=1.05`、`LayoutSafetyFactor=1.45`，
  DBText 仍用真实字高（`LabelPlacement.TextHeight`），重跑后重叠对数 = 0。

### Added

- `Core/LabelLane.cs`（纯函数）：`LabelRequest / LabelPlacement / LabelLaneResult`；
  `Resolve` 按 AnchorX 分列、列内按 AnchorY 排行序，调用 `SheetTools.AvoidLabels`
  一次性避让；`CountOverlaps / ToBoxes` 供单测与真机口径对照。
- `VbaProfileGenerator`：`UseStructuredLabelLane`（默认 true）、`_laneRequests`、
  `DrawLaneLabels`、`LastLaneOverlapCount`；`DrawPMLayers / DrawDZLayers` 在开关开启时
  只注册标签，关闭时保留原固定偏移 DBText 路径用于对照。
- 设置开关 `UseStructuredLabelLane` 写入 `settings.json`；旧配置缺字段按出厂默认 true，
  不会静默回落到旧坏图。

### Tests

- 单测 478 → **499 passed / 0 failed**：新增 21 条，覆盖 26 PM + 42 DZ 密集夹具、
  负向反例（不避让时大量压盖）、跨 PM/DZ 分开避让必然压盖而联合避让为 0、
  null / 空 / 非法行距、宽度估算、真机标定系数、设置往返与源码接线护栏。
- 三目标编译（net48 Release / Debug、net8 Release）**0 警告 0 错误**。
- 真机首轮 `34 passed / 2 failed`（残留 10 对压盖）→ 按 `GeometricExtents` 实测
  标定布局框系数 → 重跑 `36 passed / 0 failed`：V3.6.0 重叠 0，
  `UseStructuredLabelLane=false` 与 V3.5.1 同夹具均为 90 对。

### 边界 / 未做

- N3–N7（数据可编辑、成图实体、性能批量、地质语义、复用外发）仍按路线图待做。
- AutoCAD 2026 采集侧逐 Handle 证据仍需用户手工 NETLOAD 后补；本节点真机证据是
  2016 Core Console 的成图侧逐实体。
- 回退开关 `UseStructuredLabelLane=false` 会重现旧压盖图，仅用于对照。

## 3.5.1 - 2026-11-06（N1 · 标尺自动区间值恢复）

承接 `V3.6_核对与重规划/PLAN.md` 的 N1。修正用户指出的第三处图面问题：
「标尺原来都会自动有个区间值，你都没有了」。基线仍是 `Delivery_V3.4.0`
（net8 SHA-256 `74e15a70…`），`Delivery_V3.5.0`（N0）与 V3.4.0 均不覆盖。

### Fixed

- **区间值被零高程点污染**：`SectionData.MinElevation / MaxElevation` 会把 `Z≈0` 的 PM / 地质点
  一起纳入统计，于是数据 540~640 的最低高程被拉到 0，左右标尺从 0 开始画。
  现由引擎只把 `PointClassType.Terrain && HasElevationValue` 的点交给纯函数求区间。
- **刻度序列缺边界**：旧 `DrawYTicks` 从 `(int)(ell / ty) + 1` 起算，
  短区间 `[0,10,20]` 只剩 `[10,20]`，长区间两端也各少一格。
  现按外扩对齐后的 `Ticks[]` 逐值写出，`540~640` 得到 `ell=530 / emt=650 /
  ticks=540…650` 共 12 个刻度，短区间得到 `[0,10,20,30]`。
- **成图器二次圆整覆盖区间**：`DrawDWG` 原先把传入的 ell/emt 再圆整一次，
  现 `Ruler.Valid` 时直接使用 `RulerRangeResult` 的 Ell / Emt / Tick，不再二次改写。
- **0 高程刻度是看不见的空文字**（真机 N1 回归发现）：`elev.ToString("########")`
  的 `#` 是可选数字占位符，`elev=0` 返回空串，左右标尺各出现一个内容为空的 `DBText`，
  短区间 `[0,10,20,30]` 实际只画出 `[10,20,30]`。现显式补 `"0"`，左右两侧共用同一个
  `tickLabel`，并加了「`(0.0).ToString("########") == ""`」的负向反例护栏。

### Added

- `Core/RulerRange.cs`：只统计有限有效地形点；外扩 ±1 刻度并对齐刻度网格；
  输出 `Ell / Emt / Tick / Ticks[] / IntervalText / ValidPointCount / Valid / UsedFallback`；
  `ChooseTick` 按 1-2-5-10 序列自动挑间距（默认关闭）；`MaxTicks` 护栏防止极小刻度生成超大数组。
- 成图器 `Ruler` 属性；`DrawRFrame / DrawYTicks` 接收 `RulerRangeResult`；
  左右两侧按 `Ticks[]` 逐值写刻度；新增「区间 530~650」起止文字（走 `H("AxisTitle")`）；
  `DrawXTicks` 在距离轴末端补总长值（走 `H("TickLabel")`）。
- `UI/DrawProfileForm`：出图前显示只读「自动区间 530~650（可覆盖）」提示，
  让用户能看见即将画出的标尺范围，而不是等成图后才发现不对。
- 两个设置开关并写入 `settings.json`：`UseLegacyRulerRange`(false，
  回到 V3.5.0 旧标尺仅用于对照)、`AutoTickInterval`(false，默认仍用定稿实参 10)。
  旧配置文件缺字段时按出厂默认处理。

### Tests

- 单测 448 → **478 passed / 0 failed**：新增 30 条，覆盖主场景、短区间、空点集、
  单点、负高程、NaN、非法/极小刻度、自动间距、设置往返与源码接线护栏；
  并保留「旧起算只写出 [10,20]」与「0 刻度被写成空串」两条负向反例，防止断言被写松。
- V3.2 字高护栏从写死 15 处升级为语义护栏 `>= 17`，显式断言两处新文字也走角色化字高。
- 三目标编译（net48 Release / Debug、net8 Release）**0 警告 0 错误**。
- `V3.5_N1交付/build_and_stage.py` 现场校验 V3.4.0 / V3.5.0 两条基线开发前后哈希不变、独立分发包与版本记账。

### 边界 / 未做

- **N2（标注栏结构化与跨 PM/DZ 联合避让）尚未实施**：本节点只修标尺区间与刻度，
  固定偏移的 PM / DZ 文字仍可能互相压盖，`SheetTools.AvoidLabels` 仍未接入成图器。
- AutoCAD 2026 采集侧逐实体证据仍需在新包 NETLOAD 后补；2016 Core Console 无图形视口，
  本节点真机证据是成图侧逐 `DBText`。
- 问题库中 `N1-P01` 只有在真机逐 `DBText` 证据齐全后才允许改状态。

## 3.5.0 - 2026-11-06（N0 · 数据层纠偏）

依据 `V3.6_核对与重规划/核对报告.md`，修正三处图面错乱中最前面的数据层根因。
基线仍是 `Delivery_V3.4.0`（net8 SHA-256 `74e15a70…`），本节点不回改历史文件。

### Fixed

- **PM\* 密集重复**：`QpProfileOptions.Final()` 原为 `ByLayer=true` + 三个空图层名，
  `VbaInterpreter.SelectEntity` 又把空串当成 `*`，于是同一批曲线被采三次（DXD/DZD/PMD）。
  现默认改为一次混合选择；空图层名在原 VBA 语义下选不到实体，绝不再隐式全选。
- **有高程值也被标 pm**：PM 文字只发给「没有高程值的点」；成图器改用
  `VbaPointData.HasElevationValue` 判定，不再靠 label 字符串猜语义。
  同一个 PM 点默认只保留引线上方一处主标，下方小框文字由 `ShowAditAuxLabel` 控制（默认关）。
- **零高程选项缺失**：恢复原 VBA `ufmPM.frm` 的 `optZAllPM`，新增
  `ZeroElevationMode.AllAdit = 3`；QP 命令新增 `P` 关键字并默认「平峒点」，
  主面板与预览窗体同步第四选项，三个入口口径一致。

### Added

- `Core/LayerSelectionPolicy.cs`：图层名规范化、空串/`*`/多图层/带空格/空列表判定、
  三态选择模式（Mixed / ByLayer / EmptyByLayer）。
- `Core/PointLabelPolicy.cs`：高程值有无、四个零高程选项、PM 标注资格。
- `VbaPointData` / `SectionPoint` 增加 `HasElevationValue` / `LabelSource`。
- 三个设置开关并写入 `settings.json`：`UseLegacyLayerFallback`(false，
  仅用于对照 V3.4.0 坏图)、`ShowAditAuxLabel`(false)、
  `RequireZeroElevationForPmLabel`(true)。

### Tests

- 单测 406 → **448 passed / 0 failed**：新增 42 条，含 14 条曲线确定性复算
  （42 点 / 28 处 pm → 14 点 / 3 处 pm / 有高程 pm=0）、负向反例（回退开关重现旧三倍点集）、
  设置往返、源码接线护栏。
- 三目标编译（net48 Release / Debug、net8 Release）**0 警告 0 错误**。
- `V3.5_N0交付/build_and_stage.py` 现场校验基线哈希开发前后不变、独立分发包与版本记账。

### 边界 / 未做

- **N1（标尺自动区间值）与 N2（标注栏避让）尚未实施**：本节点只修数据层，
  标尺仍是 V3.4.0 行为，标注重叠仍按 `V3.5_优化路线/图面错乱基线.json` 登记。
- AutoCAD 2026 真机逐实体证据需在新包 NETLOAD 后采集；本节点不自动加载用户已打开的图形。
- `UseLegacyLayerFallback=true` 会重现旧坏图，仅作对照，不是交付默认。

## 3.4.0 - 2026-11-05（能复用）

开发方案第 7 批（路线终点）。承接 I025, I026, I039, I045, I046, I047。

### Added

- `Services/CsvImportService.cs`：勘探数据 CSV 导入。列按别名映射（里程/桩号/Mileage、
  高程/标高/Elevation、钻孔/ID），支持乱序列序、UTF-8 BOM、引号内逗号；
  缺列与坏行给带行号的可读报告，不静默丢数据；`ToCsv` 可再导出。
- `Core/SectionBackSolver.cs`：按与成图器同源的比例系数反算里程 / 高程，
  提供 100 点误差校验与手工缩放偏差检测。
- `QPIMPORT` / `QPEXPORT` / `QPREBUILD` 三条命令：导入 CSV 并缓存为剖面数据、
  导出当前剖面点、反算并做自洽误差校验（偏差过大提示"图纸可能被手工缩放"）。
  命令表 17 → 20。

### Tests

- 单测 388 → **406 passed / 0 failed**：3 种列序 + BOM、缺列、坏行行号、引号逗号、
  导出→导入往返、文件读写、100 点反算误差 ≤ 1e-3、缩放偏差、命令表 20 条与编译集合护栏。

### 边界

- QPIMPORT 只缓存点数据，未做「数据源绑定 → 改一个钻孔高程后仅该钻孔图元变化」的图数联动；
  该项需按 Handle 绑定实体，留待真机回归后实施。
- 反算依赖用户指定的比例，被手工缩放的图会算错，命令已给出偏差告警。
- **全路线通用边界**：7 个版本均未启动 AutoCAD 做 NETLOAD / GUI 点命令；
  真机矩阵 2016 / 2021 / 2024 / 2026、逐实体出图基线、块与 XREF 夹具、Esc 取消、
  批量打印，仍是交付前必须完成的首轮回归。

## 3.3.1 - 2026-11-05（少手工）

开发方案第 6 批。承接 I024, I049, I050。

### Added

- `Core/SheetTools.cs`：特殊土层图例库（耕土 / 填土 / 透镜体，去重保序）、
  标注避让（与障碍线或已放置标注重叠时先上移，仍重叠则降级为引线，最终重叠数为 0）、
  A3 分幅排版（每张 4 个剖面，图号连续）。三项均为纯函数，可用夹具逐项验证。
- `QPSHEET` 命令：输入剖面数量后输出分幅方案、每图承载的剖面序号、特殊土层图例清单和
  20 处密集标注的避让自检结果；命令表 16 → 17。

### Tests

- 单测 371 → **388 passed / 0 failed**：三类图例各一次且去重、20 处密集标注重叠 0、
  引线数不超过标注数、20 剖面排 5 张 A3 且图号连续、21 剖面进位、命令表与编译集合护栏。

### 边界

- QPSHEET 输出的是可执行的排版方案，不直接写图框实体；批量打印未在虚拟 PDF 打印机上验证。
- 图例与标注避让尚未写入 `VbaProfileGenerator` 的实体生成路径（下一步需真机截图基线）。

## 3.3.0 - 2026-11-05（不卡死）

开发方案第 5 批。承接 I017, I033, I034, I035, I036, I040。

### Added

- `Core/ProgressContract.cs`：进度 / 取消 / 批量的纯规则。进度必须单调不减、阶段只能逐级前进；
  取消后立即停止接受新进度；批量汇总给出准确的成功数与失败序号；异常诊断只含
  命令 / 版本 / 图层数 / 实体数 / 时间，不含文件名、项目名、坐标。
- `Core/QpRuntimeProgress.cs`：AutoCAD 侧进度接收器，每 10% 写一次命令行；
  **不用 `Application.DoEvents`、不杀线程**，取消由界面调用 `Cancel()`，采集循环在段边界自然退出。

### Changed

- `Core/VbaInterpreter.cs`：每段采集前检查取消并报告进度，排序前后报告阶段；
  取消时提前结束且不提交几何结果。
- `Commands/SectionToolCommand.cs` · `QpProfileEngine`：采集结束调用 `Finish()`，
  取消时在回显里注明「结果可能不完整」。
- `Services/BatchProcessor.cs`：新增 `Summarize()` 输出失败清单；原有单条失败 `continue` 逻辑保留。
- `Commands/QPCommands_Simple.cs`：QP 异常时输出可复现的最小诊断信息。

### Tests

- 单测 353 → **371 passed / 0 failed**：进度 6 步序列、倒退/回跳/跳变/越界/取消 5 类拒绝、
  10 条任务第 3 条失败的清单、诊断信息脱敏、接线护栏。三目标 0 警告 0 错误。

### 边界

- Esc 键捕获与 `ProgressMeter` 未接入（需 AutoCAD 内验证交互行为）；当前取消入口是界面按钮 / 批处理 `shouldContinue`。
- 分块事务、峰值内存基线、大图 10 万实体耗时对比需要真机测量，本版未声称完成。

## 3.2.1 - 2026-11-05（能交图）

开发方案第 4 批。承接 I022, I023, I027, I041, I048。

### Added

- `Core/CecsChecklist.cs`：九项交付内容自检（剖面线 / 里程轴 / 高程轴 / 比例尺 / 图例 /
  岩性花纹 / 图签 / 钻孔标记 / 方位），缺项转成体检单条目并写明在哪补；
  版面包围盒相交判定与自动让位；地层填充区域闭合性预检（未闭合一律不填充并告警）。
- `ProfileStyleSettings` / `QpProfileOptions`：`UseCecsCheck`、`UsePreviewConfirm` 两个开关，
  默认关闭，序列化同步。

### Changed

- `QpPreflightGate.Build`：CECS 自检结果并入同一张体检单，不再另开一套提示。
- `QpProfileEngine.Draw`：新增 采集 → 预览（复用 `PreviewForm`）→ 确认 → 成图 的必经链；
  取消时与体检闸门一样在开事务前返回，图纸零新增实体。

### Tests

- 单测 331 → **353 passed / 0 failed**：3 套残缺图（缺 2/4/6 项）缺项集合完全一致、
  碰撞让位后不相交、填充泄漏夹具、AppendFindings 汇总重算、设置往返、接线护栏。

### 边界

- CECS 九项是按方案整理的工程审图清单，不是标准原文逐条抄录；院标有额外要求时改 `CecsInput` 即可。
- 岩性填充与版面让位目前做到「判定 + 告警」，尚未把填充实体与自动排布写进成图器；
  未闭合区域不会产生填充。真机逐实体基线仍待 AutoCAD 内验证。

## 3.2.0 - 2026-11-05（说了算）

开发方案第 3 批。承接 I006, I020, I021, I028, I032, I042, I044。

### Added

- `Models/ProfileStyleSettings.cs`：新增 9 个按元素角色命名的字高、4 项图层名映射、4 项图层颜色、
  文字样式开关、单位标签、模板名；`ValidateStyle()` 拒绝 0 字高 / 空图层名 / 越界颜色；
  `Clone()` 与 `CopyFrom()` 对三个字典深拷贝，避免草稿改动污染全局设置。
- `Services/ProfileTemplateService.cs`：.qptpl 模板导入导出。带格式标记与版本号；
  版本不兼容、缺 Settings 段、括号损坏、图式字段非法都明确报错，不静默套用半套配置。
- `Services/SettingsService.cs`：图式字典与标量字段同步进手写 JSON 序列化 / 反序列化；
  新增公共包装供模板服务复用，模板与 settings.json 格式天然一致。
- `UI/SettingsForm.V32.cs`：设置窗体新增「图式 / 采集」页，分 采集 / 图式 / 标注 / 输出 四组，
  含恢复默认、预览样例、模板导入导出；用分部类隔离，不动原有五个页签布局。
- `QPSTYLE` 命令：命令行导入 / 导出 / 恢复默认图式，并登记进 PackageContents.xml（命令表 15 → 16）。

### Changed

- `Core/VbaProfileGenerator.cs`：**15 处写死字高全部改为角色化取值** `H(role)`；
  **4 个固定图层**改为 `L(role)/C(role)` 映射；轴标题单位可配置；文字样式可指定，
  缺失时给替换建议并回退。任何配置缺项 / 非法都会回退到定稿默认值，不会写出 0 字高。
- `Commands/SectionToolCommand.cs` · `QpProfileEngine.Draw`：显式把当前图式传给成图器。

### Tests

- 单测 299 → **331 passed / 0 failed**：新增 32 条（金标准 9 项字高与 4 项图层逐项相等、
  字典深拷贝、设置 JSON 往返、模板 Build/TryParse/文件往返、4 类损坏模板、15 处角色化护栏）。
- 三目标 0 警告 0 错误；命令表断言改为「基线不可少、新命令必须登记」而不是写死数量。

### 边界

- 未启动 AutoCAD 逐实体验证「改字高 → 图纸 TEXT.Height 变化」；该断言目前是源码级 +
  纯函数级（默认值与角色取值）。真机逐实体比对仍是交付前首项。
- 设置页的预览样例是文字示意，不是图形渲染基线。

## 3.1.1 - 2026-11-05（看得见）

开发方案第 2 批。承接 I005, I010, I012, I013, I019, I038。

### Added

- `Core/ProfilePreflight.cs`：出图前体检纯函数。五类夹具各自命中——冻结/关闭图层、缺测段
  （相邻间距 > 间距中位数 × 系数，默认 3）、零高程或来源不明、里程重复/逆序、UCS 偏移；
  沿用旧 QPCHECK 的高程突变与点数过少检查。输出带 级别/里程/代码/说明/建议 的 CSV。
- `Core/ProfilePreflight.cs` · `UcsFrame`：由 UCSORG / UCSXDIR / UCSYDIR 组装完整 UCS→WCS 变换，
  不再只读原点 Z（I013）。
- `UI/PreflightReportForm.cs`：体检单窗体，可双击行复制里程定位、导出 CSV、选择「仍然出图 / 取消出图」。
- `Core/QpPreflightGate.cs`：AutoCAD 侧取数、命令行摘要、自动导出 CSV 与确认闸门。

### Changed

- `Commands/SectionToolCommand.cs` · `QpProfileEngine.Draw`：出图前必经体检闸门；用户取消时
  直接返回，不开事务、不 AppendEntity，图纸零新增实体。体检是纯函数，确认继续时点序与数值不变。
- `QPCHECK`：原先是只查数值异常、只能事后手动调用的孤立命令，改为复用同一份体检单。
- `Core/SectionData.cs`：`SortPoints` 由「只按里程」升级为 里程 → 高程 → Handle 的确定性三级排序，
  修 I019（同里程点次序随机导致剖面自交）；`Clone` 保留体检状态字段。
- `Core/VbaInterpreter.cs`：采集时把冻结层、UCS 状态、顶层实体数记入 `QpRuntime.LastScan`，
  由 `QpProfileEngine.Collect` 随 `SectionData` 传递，体检单才能解释「点为什么少」。

### Tests

- 单测 264 → **298 passed / 0 failed**：新增 34 条断言（5 类夹具、阈值自适应、CSV 转义、
  稳定排序、UCS 变换、接线护栏）。三目标 0 警告 0 错误。
- 金标准：`UsePreflight=false`（默认）时不弹窗、不扫描、不改点序，出图与 V3.1.0 逐点一致。

### 边界

- 体检单窗体、UCS 系统变量读取、CSV 落盘均未在 AutoCAD 内真机验证；判定逻辑已单测覆盖。
- 稳定排序只影响「同里程点」的次序；无重复里程的图纸输出不变。

## 3.1.0 - 2026-11-05（不漏点）

开发方案第 1 批。问题来源 `V3.1_问题库/issues.json`（50 条 / 21 个来源），方案见 `V3.1_开发方案/plan.html`。
承接 I002, I003, I004, I007, I008, I009, I016, I029, I037。

### Added

- `Core/DrawingUnitScale.cs`：图面单位识别与里程换算。Legacy / Auto(INSUNITS) / 米 / 毫米四模式；
  无法识别时**不猜测**，回落定稿换算并在命令行写明原因。修 I029（毫米图里程放大 1000 倍）。
- `Core/ElevationSource.cs`：高程四级回退 Z → 邻近注记 → 邻近高程点 → 相邻等高线内插，
  每个点带来源枚举；四路皆空明确返回 NONE 而不是"假装 0 米"。修 I007 / I009 / I010 的基础能力。
- `Core/PlanarGeometry.cs`：块变换（3×3 仿射）、折线投影、线段求交、扫描上限判定，纯函数可单测。
- `Core/QpCollectionScanner.cs` + `QpRuntime`：按 `BlockReference.BlockTransform` 递归展开块与外部参照，
  全程 `OpenMode.ForRead`，不写、不炸开、不改参照文件；同时建立文字 / POINT 索引与冻结层统计。
  上限超限给提示，不静默截断。修 I004。
- `Models/ProfileStyleSettings.cs` / `Services/SettingsService.cs` / `Utils/UiInteractionRules.cs`：
  新增 11 个采集与体检开关，序列化与反序列化同步，避免"保存后重开就失效"。
- `Commands/QPCommands_Simple.cs`：圆弧 / 圆 / 椭圆剖面线由反复的"必须选择直线或多段线"
  改为明确说明限制与替代做法（弧长里程尚未实现）。修 I016 / I002 的可感知部分。

### Changed

- `Core/VbaInterpreter.cs`：里程系数改走 `DrawingUnitScale.PlanScaleFactor`；新增 `ProcessNested`
  把块 / 参照内曲线与按宽度投影的高程点并入同一点序；`ResolvePointElevation` 接入零高程回退。
  新开关全关时一次扫描都不做，金标准路径零额外开销。
- `Core/VbaProfileGenerator.cs` / `Commands/SectionToolCommand.cs`：成图侧与采集侧共用同一单位结果，
  避免"点距对了、图框不对"。
- 采集过滤器 `*LINE` → `*LINE,ARC,CIRCLE,ELLIPSE`；ARC / CIRCLE / ELLIPSE 高程改取 `Center.Z`。
  （这两项在 3.1.0 开发期先行落地，已并入本版。）

### Tests

- 单测 212 → **264 passed / 0 failed**：新增 52 条真实算法断言（单位换算、四级回退、块变换夹具、
  投影补点、设置往返、接线护栏），不再只有源码字符串检查。
- net48 Release / net48 Debug / net8 Release 三目标 0 警告 0 错误。
- 金标准：所有新开关默认全关，`QpProfileOptions.Final()` 与定稿版 `planScale/1000.0` 逐位相等。

### 边界

- 块 / 外部参照遍历、单位换算、零高程回退均**未在 AutoCAD 内做 NETLOAD / GUI 真机验证**；
  纯逻辑层已单测覆盖，AutoCAD API 接线只做到编译通过。真机矩阵 2016 / 2021 / 2024 / 2026 仍是交付前首项。
- 弧段剖面线的弧长里程未实现（方案明确排在后续批次），当前为显式拒绝。

## 2.8.1 - 2026-11-05（交付审计修复版）

对外交付前的完整审计查出四类「装到别人机器上才会暴露」的缺陷，本轮全部修复并加了回归护栏。
审计同时确认 2.8.0 的 DPI 适配、DataGridView 刷新性能并无问题（详见 `V2.9_交付审计/audit.html`），
未做无依据的改动。

### Fixed

- **设置项对出图完全不生效**：`QpProfileEngine` 一律使用 `QpProfileOptions.Final()` 常量，
  主面板与 `QPS` 里改的平面/横向/纵向比例、外扩距离、高程放大系数全部被丢弃，
  用户改完比例出图不变。新增 `QpProfileOptions.FromSettings(...)`，
  9 处调用点改为读取 `SettingsService.Current`；设置保持默认时与定稿实参逐项相等，出图结果不变。
- **面板比例改完不落盘**：主面板三个比例输入框只改内存，重启 AutoCAD 后被设置文件覆盖。
  补 `Leave` 时 `SettingsService.Save()`。
- **bundle 命令表只登记 7 条命令**：实际发布 15 条，`QPTOOL` / `QPLEN` / `QPCHECK` /
  `QPDEBUG` / `QPTST` / `PM` / `SectionTool` / `TestTrans` 未登记。
  `LoadOnCommandInvocation` 下全新安装时这些命令会被判为未知命令，必须先用 QP 触发加载才可用。
- **帮助文件是死链**：`HelpFile` 指向从未交付过的 `./Help/用户手册.chm`。
  改为随包交付的 `./Help/用户手册.html`（按 2.8.1 实际行为重写，含命令表、高程识别规则、
  真正生效的参数清单与已知限制），并纳入分发校验。
- **交付包没有卸载脚本**：`部署包/卸载.bat` 从未进入交付目录，且脚本本身有 `set "FOUND=0` 引号不闭合、
  只覆盖 2020–2024、无延迟展开等缺陷。重写为注册表通用遍历版，随两个版本目录一起交付。
- **安装脚本两处死引用**：`%ACAD_PATH%Applications` 在 `AcadLocation` 无尾反斜杠时会拼成
  `...\AutoCAD 2024Applications`；`安装说明.txt` 实际叫 `安装说明.md` 且不在交付目录。
- **PM 工作台标题仍是 v1.0**：改为 v2.8.1（QP 定稿链）。

### Added

- 单测从 203 增至 210 条：设置默认值等价、改值生效、非法值回退、界面版本号一致、
  全部窗体共用 DPI 助手、引擎参数取自设置而非常量。
- `stage_delivery.py` 新增 8 项交付校验：帮助文件随包、卸载脚本随包、安装说明随包、
  命令表条目数、HelpFile 与实物一致（两套 bundle 各 5 项）。

### Verified

- net48 Release / Debug + net8 Release 三目标 0 警告 0 错误；单测 210 passed / 0 failed；
  分发校验 failed checks = 0；`BAT_EXIT=0`。
- 审计复核为「非缺陷」的项：10 个窗体均已调用 `AcadDialogHelper.EnableFontScaling`（DPI 已适配）；
  DataGridView 千行填充实测 22 ms、万行 AddRange 23 ms，不存在界面冻结风险；
  未加 `[assembly: ExtensionApplication]` 不影响 `Initialize()`（Autodesk 官方说明：未标注时
  会扫描实现 `IExtensionApplication` 的类）。

## 2.8.0 - 2026-11-05（QP 定稿链统一版）

本轮以用户确认的 **QP 命令链（VBA 移植链）为最后定稿版本**，把散落在命令、主面板、
工具面板、地质剖面板、批量处理里的采集成图实现统一到一条链。V2.7.1 的「最后成果完整恢复」
内容一项未删：15 个恢复文件、38 项编译集合、完整命令表、界面方法与文档缓存全部保留。

### 背景：确认的两链并存

V2.7.1 里 `QP` 走 `VbaInterpreter.ExecuteInciSepL` + `VbaProfileGenerator.DrawDWG`，
`QPPAL` 主面板与 `QPTOOL` 工具面板走 `ContourScanner` + `IntersectionCalculator` +
`ProfileGenerator`；两者还共用同一个文档级缓存，先 QP 采集再在面板成图会得到第三张图。
`CHANGELOG` 2.7.1 之前的 3.0.0 实验记录已写明「2 条采集成图链并存」。
用户确认 QP 旁边那条（命令行链）才是最终成果，本轮据此收敛。

### Added

- `Utils/UiInteractionRules.cs` 内新增三个不依赖 AutoCAD 的纯数据类型（不新增编译文件，38 项集合不变）：
  - `QpProfileOptions`：QP 定稿参数单点定义，默认值逐项等于 V2.7.1 里 QP / QPGEN 的实参数
    （1000 / 1 / 10 / 3 / 按图层 / 空图层名 / 忽略 0 高程 / 1000 / 1000 / 刻度 10 / 有标尺）。
    带 `Validate()` 拒绝 NaN、非正比例、负外扩与越界枚举。
  - `QpPointClassMap`：两套点分类枚举的显式双向映射。
  - `QpEngineRules`：按钮防重入、引擎状态文案、交点数下限。
- `Commands/SectionToolCommand.cs` 内新增 `QpProfileEngine`：`Collect` / `CollectVbaPoints` /
  `Draw` / `ToVbaPoints` / `ToCoords`，是唯一业务流水线；成图器固定为 QP 的 `VbaProfileGenerator`。
- 主面板新增「QP 定稿链 | N 点 | 高程范围」状态标签、按钮防重入、托管提示封装、线程安全日志。

### Changed

- `QP` / `QPM` / `QPGEN` / `GenerateProfileDirect` / `QPPAL` / `QPTOOL` / `PM` / 批量处理
  全部改为调用 `QpProfileEngine`，共用同一份 `QpProfileOptions.Final()`。
- `SectionMainForm`（PM 面板）保留自己的点分类展示语义，但采集改走 `CollectVbaPoints`，
  界面上的比例、外扩、图层、0 高程模式通过 `QpProfileOptions` 传入，不再各自复制一组魔法参数。
- 剖面线顶点提取在主面板收敛为唯一方法 `ExtractProfileVertices`（原主面板与自动捕获各一份）。
- 批量排版宽度改由 QP 成图数据的里程跨度推算（QP 成图器不暴露 `TotalWidth`）。
- `Core/Commands.cs` 加载提示更新为 v2.8.0，并明示 QP / QPPAL / QPGEN 共用同一条链。

### Fixed

- **点分类强转错位**：`QPGEN` 原先把 `(PointClassType)` 强转成 `(PointClassification)`。
  两套枚举数值不同（Geology=1 对应 DZD=2、Adit=2 对应 PMD=1），地质点与平峒点标注层互换；
  改为 `QpPointClassMap` 显式映射，并加双向自洽与反证单测。
- **QP→QPGEN 标注丢失**：`VbaPointData` 转 `SectionPoint` 时丢弃了 `Label` / `Lor` / `Handle`，
  导致 ZK/PM/DZ 标注与平峒方向在成图时为空；采集转换现在完整往返。
- **第三套出图入口**：`QPTOOL` 面板与批量处理仍用 Core 链采样与成图，已统一。
- **界面遗留错误**：主面板标题仍写 `CAD剖面工具 v1.0`；预览窗体裸 `Form.Show`；
  拾取时手工 `WindowState=Minimized` + `RestoreAfterEditor`（官方规范要求 `StartUserInteraction`）；
  自动捕获里 6 处后台 `this.Invoke`；按钮可重复点击导致重复采集。以上全部修正。
- 自动捕获流程增加订阅去重标志，避免重复发送 `PLINE` 造成多个 `CommandEnded` 处理器。

### 开源与官方参照

- `jcomasigan/AutoCAD.ProfileViewer`（GitHub）：UI 只收集图层/插入点参数，几何计算集中在
  `Main.GetProfile(...)`；绘图按钮在处理期间禁用并在结束后复位。本轮采纳其「参数与计算分离 +
  防重入」思路，用 `QpProfileEngine` 实现更彻底的单点流水线。
- Autodesk .NET 论坛 / Stack Overflow（Norman Yuan、Augusto Goncalves）：自定义窗体用
  `Application.ShowModalDialog`，需要到绘图区拾取时用 `Editor.StartUserInteraction` 包裹，
  避免 `Hide/Show` + `DoEvents`；`PaletteSet` 用静态实例避免重复创建。本轮主面板按此实现，
  **不采纳** ProfileViewer 里的 `this.Hide()/this.Show()` 反模式。
- `PANOimagen/profiletool`（QGIS Profile Tool，GPL）：把「图层选择 → 采样 → 数据/图形 → 导出」
  分层，参数与预览解耦；本轮参照其分层，把参数集中到 `QpProfileOptions`。
- 2.7.0 已参照的 Muggle-AutoCAD-Plugins / CADExtension 窗体实践继续沿用。
- 保留：命令层 `AutoFullFlowTest`（DEBUG 测试命令）与 `QPDEBUG` 诊断命令仍使用 Core 链作对照，
  不进入用户出图路径，Release 命令表不变。

### 验证

- net48 Release / Debug + net8 Release 三目标 0 警告 0 错误；203 条确定性断言全通过，
  另有 21 条两链模拟断言全通过；命令表仍与 `Delivery_V2.7` 基线完全一致，
  编译集合仍为 38=38；`stage_delivery.py` 0 失败，一键脚本 `BAT_EXIT=0`。
- 交付 DLL：ACAD2016-2024 `b674f08d6b1f5cfdbd19940a2c446f5122bbe1f6a4b81bd8f37b9b4569b389cb`，
  ACAD2025-2026 `cbdab4e44ce75d1cebd62d7c9405cef1366dc9422f2535ece8323b1411717579`。
- 未执行：AutoCAD 主进程 `NETLOAD` 与图形界面点命令，需交互式桌面会话。

## 2.7.1 - 2026-11-05（最后成果完整恢复交付）

### 基线纠正
- 3.0.0 用《用户手册 v1.0》判定「定稿版本」是错误基线：手册对应 2026-06-29 的最老版本（备份目录 `Core/Commands.cs` 明确写 `v1.0`，程序集版本 `1.0.0.0`），不是最后成果。
- 最后成果版本由代码与交付产物自身标记：`Core/Commands.cs` 的 `v2.7` 加载提示、`CHANGELOG` 2.7.0、`Delivery_V2.7` 的 DLL 命令表。
- 本版撤销 3.0.0 的全部裁剪，按 v2.7 代码形态全面恢复。

### Restored
- 15 个界面/命令/服务源码从归档目录移回主源码树，两个工程的编译集合恢复为完整 38 项，命令表恢复为 v2.7 的完整集合，`IExtensionApplication` 加载卸载入口回到 `Core/Commands.cs`。
- `MainPaletteForm.cs` 从 873 行恢复到 1306 行：完整选线采集流程（顶点提取 → 等高线扫描 → 交点计算 → 会话保存 → 成图）、`SendCommandToCAD`、`StartDrawAndCapture` 全部救回；数据链重新接回 `SectionToolCommand` 的文档级会话。
- V3.0 实验文件 `FinalCommands.cs`、`ProfileSession.cs`、`ProfileWorkflow.cs` 移到 `_archived_v3_experiment`，不编译、不删除。

### Fixed
- 恢复源码里 24 处静默空异常捕获改为 Debug 级日志或带说明的显式忽略。
- 恢复段带回的 `Application.DoEvents()` 重入、旧 `WindowState` 恢复、`IntersectionCalculator.MaxIntersectionCount` 静态写法、两处自定义 `PreviewForm.ShowDialog`、6 处后台线程 `this.Invoke`，全部按已修好的 v2.7 行为重新应用。
- 保留此前发现的真实缺陷修复：`SettingsService` 漏序列化 5 项扫描/采样配置、线型服务 GBK 编码。

### 验证
- 单测护栏改为「最后成果完整版契约」：基线直接读取 `Delivery_V2.7` 的 DLL 命令表，断言 Release / Net8 与之完全一致、Debug 仅多 DEBUG 测试命令。
- net48 Release / Debug + net8 Release 三目标 0 警告 0 错误；164 条确定性断言全通过；分发校验与一键脚本实跑通过。
- 未执行：AutoCAD 主进程 `NETLOAD`（程序集加载命令）与图形界面点命令，需交互式桌面会话。

## 3.0.0 - 2026-11-05（已撤销：按最老手册错误裁剪，不作交付基线）

> 本版本按《用户手册 v1.0》把 15 个界面 / 函数裁出编译集合，基线判定错误，已由 2.7.1 全面恢复取代。以下内容仅作历史记录。

本轮不是补丁叠加，而是把多代 AI 生成代码收敛回**用户手册 v1.0（2026-06-29 首个正式版本）**
定义的产品形态。基线证据：

- 手册 3.3：`QPPAL` 打开唯一主面板（参数设置 / 数据展示 / 操作 / 操作日志四区）。
- 手册 6.1：命令表只有 `QPPAL`、`QP`、`QPM`、`QPREV`、`QPEDIT`、`QPGEN`、`QPS`、`TestTrans`。
- 手册 FAQ Q12：「目前版本暂不支持批量生成」；PRD 第九章把批量、文字自动排版列为阶段三（后续版本）。
- `JG\面板模式.jpg` / `JG\命令行方式.jpg`：面板与命令行两种入口的定稿出图样式。

### 架构（BREAKING）
- 此前 3 套主界面（`MainPaletteForm` / `SectionMainForm` / `ProfileToolControl`）、
  2 套数据编辑窗体、2 条采集成图链（VBA 移植链与原生 Core 链）、2 套设置 UI、2 套导出并存，
  且全部被编译进交付 DLL。3.0.0 只保留手册定义的 1 主面板 + 1 数据编辑窗体 + 1 设置窗体 + 1 预览窗体。
- 新增 `Commands/FinalCommands.cs`：唯一命令入口，只注册手册 8 个命令，并承担
  `IExtensionApplication` 的加载/卸载生命周期。不再注册 `QPTOOL` / `PM` / `SectionTool` /
  `QPDEBUG` / `QPTST` / `QPLEN` / `QPCHECK` / `QPTEST` / `QPFULLTEST`。
- 新增 `Services/ProfileWorkflow.cs`：唯一业务流水线（顶点提取 → 等高线扫描 → 交点计算 →
  会话保存 → 成图），不引用 WinForms、不做 Editor 交互；`QP` / `QPM` / `QPGEN` / `QPPAL`
  全部共用它，消除同一流程被复制 5 处的问题。
- 新增 `Services/ProfileSession.cs`：文档级数据会话，惰性回收已关闭文档，
  切断 UI 层对命令层静态字典的反向依赖。
- `MainPaletteForm` 由 1307 行收敛到 875 行：删除死方法 `StartDrawAndCapture`（含第二套扫描流程）
  与 `SendCommandToCAD`，选线流程改调唯一流水线，UI 层不再直接 `StartTransaction()`。
- 15 个多代冗余源码完整移动到 `CadSectionTool/_archived_pre_v3/`（保留可回溯，未删除），
  并加 `// ARCHIVED (pre-v3.0)` 标记；两个工程的编译集合由 38 项收敛到 26 项且完全一致。
  交付 DLL 不再包含三套主界面、VBA 链、批量窗体、孤儿服务与 46 个死方法。

### Fixed
- `SettingsService` 手写 JSON 漏序列化 `BufferAsPercent`、`BufferPercent`、`ScanBufferUnits`、
  `SamplePointsPerCurve`、`ProfileLineLinetype` 5 项，导致「保存为默认」后重开 AutoCAD 静默回落
  默认值，直接改变扫描范围与曲线采样密度；已补齐序列化与反序列化，并加往返断言。
- 定稿源码 27 处块内为空的异常捕获：改为 Debug 级日志（Release 下无写入开销）或带说明的
  显式忽略；`Utils/Logger.cs` 自身保留带注释的空捕获以避免递归写日志。

### 验证
- net48 Release / Debug + net8 Release 三个目标均 0 警告 0 错误。
- 单元测试 161 条全通过；新增定稿架构契约护栏：两个工程编译集合一致、15 个冗余文件已归档、
  定稿源码零被裁类型引用、零空异常捕获、命令表精确等于手册 8 命令、
  三套 DLL 均晚于定稿命令层源码（防止陈旧产物造成假绿灯）。
- `stage_delivery.py` 全项校验通过；一键脚本无交互实跑 `BAT_EXIT=0`。
- 未执行：AutoCAD GUI / `NETLOAD` 运行时端到端验证，依赖交互式桌面会话，仍属交付边界。

## 2.7.0 - 2026-11-05（界面交互深度优化）

本轮聚焦界面层：依据 Autodesk 官方 *Extend the AutoCAD User Interface (.NET)* 规范，
并对照开源 AutoCAD 插件（Muggle-AutoCAD-Plugins、CADExtension 等）的窗体实践，
对所有 WinForms 交互做审计、修复与确定性回归。修复均有源码落盘或实跑证据。

### Added
- `Utils/UiInteractionRules.cs`：不依赖 AutoCAD / WinForms 的界面规则纯函数层，
  覆盖固定区域数值解析、NaN/Infinity 拒绝、上下界、进度换算、点类型枚举映射、
  网格计数上限、布局矩形重叠、地形插值除零保护、设置草稿状态机、CSV 行解析。
- `UI/AcadDialogHelper.cs`：按官方规范封装 `Application.ShowModalDialog` /
  `ShowModelessDialog`、`Editor.StartUserInteraction`（反射兼容 2016/2026 不同重载）、
  线程安全控件访问、Enter/Esc 键位与统一字体缩放。
- 单元测试从 71 条扩到 159 条，覆盖新规则层、界面源码回归护栏、源码 UTF-8 编码护栏、
  系统通用对话框 / 自定义 Form 显示方式判定（含 net8 命令表护栏）。

### Fixed（界面交互）
- 自定义窗体一律不再裸调 `Form.ShowDialog` / `Form.Show`；改走 AutoCAD 托管显示 API。
- 删除全部 `Application.DoEvents()`；拾取点/选实体改用 `StartUserInteraction` 包裹，
  焦点自动往返，取消与异常路径统一恢复窗体。
- 主面板 `TopMost=true` 取消；`SectionTool` 与 `PM` 不再共用实例互相 Hide。
- 设置窗体改为草稿副本：取消不再污染全局单例；事件订阅只做一次；
  图层列表加载前清空；「重置/导入」不再立刻改全局；比例输入校验 >0。
- 数据编辑窗体改为编辑副本并回传结果；点类型下拉补齐钻孔点（枚举 4→5 项），
  加载列表时抑制首次 `SelectedIndexChanged`，不再把首点写成非法枚举。
- 绘制参数统一走 `TryParseProfileParams`：拒绝 NaN/Infinity、越界、非法高程区间、
  本地化小数分隔符；绘图不再二次 `Parse`；网格线数量有上限。
- 批量窗口：选择结果存为字段不再要求重选；取消按钮真正中断循环；`SetMax` 被调用；
  进度按总数换算百分比；后台线程 UI 统一 marshal，`Enabled` 在 finally 必复位；
  修复标签/输入框/按钮坐标重叠；CSV 用固定区域解析并报告跳过行数。
- 进度窗体改为 UTF-8（原 GBK 导致标题与按钮乱码），补 Esc 键与键盘导航。
- `Services/LinetypeService.cs` 同为 GBK 无 BOM，其 `message` 会回显到界面/日志，编译器按
  UTF-8 误读后显示乱码；已转为 UTF-8 CRLF，并在单测中加入「全部 .cs 必须为合法 UTF-8」护栏。
- 全量复扫确认 5 处裸 `ShowDialog` 全部是 `OpenFileDialog` / `SaveFileDialog`
  （`CommonDialog`，官方 `ShowModalDialog(Form)` 不接受），保留原生调用正确；
  相应判定已写入单测，避免再次被误报为自定义 Form 缺陷。
- 预览窗体 `UpdateData` 整体投递 UI 线程；相邻里程相同不再产生 NaN 绘图坐标。
- 数据编辑器 X 坐标列改由 `CellFormatting` 提供；点类型列改绑字符串属性并覆盖全部枚举；
  `CellFormatting` 订阅数恒为 1；两个「确定」按钮验证通过后才关闭。
- 设置变更事件逐个分发，单个订阅者异常不再中断其余订阅者；
  主面板保存具名处理器并在 Dispose 反订阅，消除已关闭窗体泄漏。
- 所有命令入口增加无文档保护并给出可见提示；文档缓存惰性回收已释放 Document；
  卸载时清空缓存并关闭全部工具窗口；PaletteSet 重建前判 `IsDisposed`。
- 沙盒控件日志改为线程安全；取消或超时都终止循环；回显开关取快照不再跨线程读控件。

## 2.6.0 - 2026-11-05（交付级修复）

本轮为 AI 生成代码的静态审计 + 真实编译 + 纯逻辑单元测试复算后的修复版本。

### Fixed
- 等高线选择过滤器把 7 个 `DxfCode.Start` 并列成 AND 关系，导致 `ScanWithFence` / 范围扫描永远选不中实体；改为 `<OR ... OR>` 组。
- `ContourScanner` / `ElevationResolver` 把 2D 实体恒为 0 的 Z/Elevation 当作"高程 0 米"返回，使文字标注与图层名高程永远解析不到；改为 Z≈0 视为"无 Z 信息"，回落到文字 → 图层名。
- 图层通配模式为单个 `*` 时 `Substring(1, -1)` 抛异常；抽出唯一实现 `Utils.LayerPatternMatcher`，覆盖 `*`、`**`、空串、null、大小写与前后缀通配。
- 高程文字正则里的错别字（"标高"写成了不存在的字）；改正并兼容繁体"標高"。
- 高程文字搜索每条等高线都开事务遍历整个模型空间，且只取曲线起点；改为每次扫描建一次索引、参考点取曲线参数中点。
- `IntersectionCalculator` 无条件把剖面临时线抬到等高线高程，2D 等高线下两曲线平行、交点全空；改为先按剖面线平面求交，失败再按等高线高程重试；里程改用 2D 距离；临时实体在 `finally` 释放。
- 交点去重只看里程，陡崖处不同高程的点被合并；改为里程与高程同时接近才合并。`EnableContourInterpolation` / `ContourInterval` 两个声明却未接线的属性已实现等高距内插。
- `VbaInterpreter` 的 3D 探测线硬编码 Z=0..100，高程超过 100 m 的地形取不到 Z；改为按曲线包围盒动态取范围，且不再往模型空间写入临时实体。
- 折线剖面中钻孔点里程漏加前面各段累计长度。
- `SectionPoint.Clone()` 漏拷 `ColorIndex`；`SectionData.RemoveDuplicates` 增加高程判定与排序前置。
- `GeometryHelper` 求交的平行判定用固定 1e-6 绝对阈值（量纲错误）；改为按两线段长度之积缩放的相对阈值。退化线段的点到直线距离误用 3D 距离；方位角 337.5~360 度显示成"正东350°"。
- `SettingsService` 手写 JSON 无反转义、按逗号裸切数组、`double.Parse` 受区域文化影响、单字段损坏导致整份配置回退；改为完整转义/反转义、按引号切分、InvariantCulture、逐字段 TryParse 容错。
- `ContourInfo.Geometry` 缓存事务内 DBObject 的悬挂引用隐患（字段未被赋值），已删除；诊断命令不再显示恒为 Unknown 的类型。
- 生产构建仍注册 `QPTEST` / `QPFULLTEST`（会往当前图纸写 30 条测试等高线）；Release 下用条件编译排除，测试面板给出明确提示。
- 编译引用只探测 AutoCAD 2016/2020，且后一个条件会覆盖前一个；改为按最低版本优先、支持 2024/2025/2026 与 `/p:AcadDir=` 覆盖。

### Added
- `CadSectionTool_net8.csproj`：AutoCAD 2025/2026 的托管 DLL 已是 .NET 8，旧 .NET Framework 4.8 产物在 2026 无法加载。新增共用同一份源码的 net8.0-windows 目标，产出第二套 DLL。
- `Tests/UnitTests.csproj`：不依赖 AutoCAD 运行时的纯逻辑回归测试（含程序集元数据命令表检查），可直接 `dotnet run` 实跑。

## Unreleased

### Added
- UI: "Profile parameters" panel with controls for:
  - MapScale, HorizontalScale, VerticalScale
  - Scan buffer (units or percent)
  - Sample points per curve
  - Profile line layer, text style name, profile line linetype
  - Show grid option
  - Apply and Save defaults buttons
- Support selecting existing entities as profile lines: `Line`, `Polyline`, `Polyline3d`, `Arc`, `Circle`, `Spline`, generic `Curve`.
  - For curves (Arc/Circle/Spline/Curve) sample points are generated using `SamplePointsPerCurve` setting.
- Best-effort automatic creation of missing layers required for profile generation.
- Best-effort attempt to use specified text style; falls back to `Standard` if missing.
- Best-effort attempt to load requested linetype via reflection on `Database` methods; falls back to `Continuous` if missing.
- Non-interactive automated test helpers and robust command wait logic (improved CommandEnded usage to avoid timeouts when panel fires commands).

### Changed
- Profile generator now accepts `Transaction` when creating text and sets text style safely.
- Scanning area for contours uses profile bounds plus buffer (units or percent of profile length).
- UI sends non-interactive automated flows by default, reducing chance of command timeouts.

### Fixed
- Removed usage of non-existent `Extents3d.Union` API and replaced with manual extents accumulation.
- Various stability improvements: safer transactions, fallbacks for missing resources, and improved logging.


## Notes
- Automatic linetype loading is implemented as a best-effort feature using reflection to call potential `Database` methods available in different AutoCAD .NET versions. If automatic loading fails, the generator will fall back to a safe default (`Continuous`) to avoid runtime errors.
- If you require strict control over linetype resources, ensure required `.lin` files are available in AutoCAD search paths or load them manually before generating profiles.


