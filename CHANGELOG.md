# CHANGELOG

All notable changes to this project are documented in this file.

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


