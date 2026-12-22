using System;
using System.Collections.Generic;

namespace CadSectionTool.Models
{
    /// <summary>
    /// 剖面生成样式配置
    /// 控制剖面图的外观样式
    /// </summary>
    public class ProfileStyleSettings
    {
        #region 比例尺设置

        /// <summary>
        /// 平面图比例尺分母（如1000表示1:1000）
        /// </summary>
        public int MapScale { get; set; }

        /// <summary>
        /// 剖面横向比例尺分母
        /// </summary>
        public int HorizontalScale { get; set; }

        /// <summary>
        /// 剖面纵向比例尺分母
        /// </summary>
        public int VerticalScale { get; set; }

        #endregion

        #region 图层设置

        /// <summary>
        /// 剖面线图层名
        /// </summary>
        public string ProfileLineLayer { get; set; }

        /// <summary>
        /// 坐标轴图层名
        /// </summary>
        public string AxisLayer { get; set; }

        /// <summary>
        /// 网格线图层名
        /// </summary>
        public string GridLayer { get; set; }

        /// <summary>
        /// 标注文字图层名
        /// </summary>
        public string TextLayer { get; set; }

        /// <summary>
        /// 标题图层名
        /// </summary>
        public string TitleLayer { get; set; }

        #endregion

        #region 颜色设置

        /// <summary>
        /// 剖面线颜色索引（1=红, 2=黄, 3=绿, 7=白/黑）
        /// </summary>
        public int ProfileLineColor { get; set; }

        /// <summary>
        /// 坐标轴颜色索引
        /// </summary>
        public int AxisColor { get; set; }

        /// <summary>
        /// 网格线颜色索引
        /// </summary>
        public int GridColor { get; set; }

        /// <summary>
        /// 文字颜色索引
        /// </summary>
        public int TextColor { get; set; }

        #endregion

        #region 线宽设置

        /// <summary>
        /// 剖面线线宽（mm）。R2/P2-2 · 已退役：正式成图链不读取，由图层/图式模板统一控制；
        /// 保留属性仅为兼容旧配置 JSON 反序列化与设置往返，界面已无对应控件（V3.13 起）。
        /// </summary>
        public double ProfileLineWidth { get; set; }

        /// <summary>
        /// 坐标轴线宽。R2/P2-2 · 已退役，同 ProfileLineWidth：仅兼容旧配置，正式链不读。
        /// </summary>
        public double AxisLineWidth { get; set; }

        /// <summary>
        /// 网格线宽。R2/P2-2 · 已退役，同 ProfileLineWidth：仅兼容旧配置，正式链不读。
        /// </summary>
        public double GridLineWidth { get; set; }

        #endregion

        #region 文字设置

        /// <summary>
        /// 文字样式名
        /// </summary>
        public string TextStyleName { get; set; }

        /// <summary>
        /// 标题文字高度（图面单位）
        /// </summary>
        public double TitleHeight { get; set; }

        /// <summary>
        /// 标注文字高度
        /// </summary>
        public double AnnotationHeight { get; set; }

        /// <summary>
        /// 刻度文字高度
        /// </summary>
        public double TickLabelHeight { get; set; }

        #endregion

        #region 显示选项

        /// <summary>
        /// 是否显示网格线
        /// </summary>
        public bool ShowGridLines { get; set; }

        /// <summary>
        /// 是否显示关键点编号
        /// </summary>
        public bool ShowKeyPointNumbers { get; set; }

        /// <summary>
        /// 是否显示比例尺
        /// </summary>
        public bool ShowScaleBar { get; set; }

        /// <summary>
        /// 是否显示方位标注
        /// </summary>
        public bool ShowDirection { get; set; }

        /// <summary>
        /// 是否绘制剖面线下填充
        /// </summary>
        public bool ShowFill { get; set; }

        #endregion

        #region 边距设置

        /// <summary>
        /// 左边距（留给Y轴标注，图面单位）
        /// </summary>
        public double LeftMargin { get; set; }

        /// <summary>
        /// 右边距
        /// </summary>
        public double RightMargin { get; set; }

        /// <summary>
        /// 下边距（留给X轴标注）
        /// </summary>
        public double BottomMargin { get; set; }

        /// <summary>
        /// 上边距（留给标题）
        /// </summary>
        public double TopMargin { get; set; }

        #endregion

        #region 精度设置

        /// <summary>
        /// 里程小数位数
        /// </summary>
        public int DistancePrecision { get; set; }

        /// <summary>
        /// 高程小数位数
        /// </summary>
        public int ElevationPrecision { get; set; }

        /// <summary>
        /// 坐标小数位数
        /// </summary>
        public int CoordinatePrecision { get; set; }

        #endregion

        #region V3.21.0 标尺精度设置（作用于图面刻度，非导出）

        /// <summary>高程标尺刻度间隔（m）：左右两侧高程刻度与横网格的步长。默认 10，与 RulerRange.DefaultTick 一致。</summary>
        public double RulerTickY { get; set; }

        /// <summary>距离标尺刻度间隔（m）：底部距离刻度与纵网格的步长。默认 10。</summary>
        public double RulerTickX { get; set; }

        /// <summary>图面刻度数字小数位：0=整数（默认），&gt;0 时左右高程与底部距离数字按该位数显示。不影响导出位数。</summary>
        public int RulerTickDigits { get; set; }

        #endregion

        #region 标题设置

        /// <summary>
        /// 默认标题文本
        /// </summary>
        public string DefaultTitle { get; set; }

        #endregion

        #region V3.16.0 图名与比例尺注记布局

        /// <summary>
        /// 图名与比例尺注记布局的总勾选。出厂默认 false：
        /// 不勾选时成图器零新增实体，图面与 V3.15.1 逐位一致。
        /// 勾选后默认走 AnnotationPreset=0（勘测图 / 工程地质剖面式）。
        /// </summary>
        public bool AnnotationEnabled { get; set; }

        /// <summary>行业预设：0 勘测图 / 1 岩土勘察图例 / 2 建筑统一 / 3 挂图 / 9 自定义。</summary>
        public int AnnotationPreset { get; set; }

        /// <summary>图名文字；为空时回落 DefaultTitle，仍为空时用「地形剖面图」。</summary>
        public string ChartTitle { get; set; }

        /// <summary>图名字高（图纸毫米），走 GB/T 50001-2017 5.0.3 字高序列。</summary>
        public double ChartTitleHeight { get; set; }

        /// <summary>比例注记比图名小 1 号或 2 号。</summary>
        public int ScaleNoteHeightStep { get; set; }

        /// <summary>图名下划线，可选非强制，默认关。</summary>
        public bool ChartTitleUnderline { get; set; }

        /// <summary>剖面编号（G6 6.2.6），空则不绘制。</summary>
        public string ProfileNumber { get; set; }

        /// <summary>高程系统名称（G3 3.0.8），空则不绘制。</summary>
        public string ElevationDatum { get; set; }
        /// <summary>V3.20.5：高程系统可勾选项目，出厂默认不勾选；不勾选时图上不输出该注记。</summary>
        public bool ElevationDatumEnabled { get; set; }

        /// <summary>V3.20.6：交点数据预览表格的基准高度（px），在「界面布局」页可调。</summary>
        public int DataGridHeight { get; set; }
        /// <summary>V3.20.6：操作日志的基准高度（px）。</summary>
        public int LogPanelHeight { get; set; }
        /// <summary>V3.20.6：工作台被拉高时，多余净高分给数据表格的百分比（其余给日志）。</summary>
        public int GridSharePercent { get; set; }

        /// <summary>仅预设 9 生效：图名位置 0 上 / 1 下 / 2 左上 / 3 右上。</summary>
        public int ChartTitlePosition { get; set; }

        /// <summary>仅预设 9 生效：比例注记位置 0 图名下 / 1 图廓外下 / 2 图名左 / 3 图名右。</summary>
        public int ScaleSpecPosition { get; set; }

        /// <summary>0 数字文字 / 1 文字＋水平图解尺 / 2 文字＋横垂双图解尺。</summary>
        public int ScaleSpecStyle { get; set; }

        /// <summary>0 紧凑 1:1000 / 1 分组 1:1 000。</summary>
        public int ScaleNumberFormat { get; set; }

        /// <summary>横纵分母相等时仍分列标注（矿区统一规定）。</summary>
        public bool ForceSeparate { get; set; }

        /// <summary>横纵不统一时显示垂直放大倍数。</summary>
        public bool ShowExaggeration { get; set; }

        /// <summary>边坡 / 滑坡稳定性分析剖面，触发横纵一致提示。</summary>
        public bool StabilitySection { get; set; }

        /// <summary>比例注记 / 剖面编号 / 高程系统 / 图解尺图层；空则复用 TextLayer。</summary>
        public string ScaleSpecLayer { get; set; }

        #endregion

        #region 扩展设置

        /// <summary>
        /// V3.33.0 已退役：保留属性只为兼容旧配置反序列化与设置往返测试。
        /// 真正生效的采集缓冲是 <see cref="ExtendDistance"/>，设置窗也只写它。
        /// </summary>
        public bool BufferAsPercent { get; set; }

        /// <summary>V3.33.0 已退役，仅兼容旧配置；采集缓冲以 ExtendDistance 为准。</summary>
        public double BufferPercent { get; set; }

        /// <summary>V3.33.0 已退役，仅兼容旧配置；采集缓冲以 ExtendDistance 为准。</summary>
        public double ScanBufferUnits { get; set; }

        /// <summary>
        /// 曲线采样点数（用于 Arc/Spline/Circle 等）
        /// </summary>
        public int SamplePointsPerCurve { get; set; }

        /// <summary>
        /// 剖面主线的线型名（如 Continuous）
        /// </summary>
        public string ProfileLineLinetype { get; set; }

        /// <summary>
        /// 等高线图层名列表（支持通配符）
        /// </summary>
        public List<string> ContourLayers { get; set; }

        /// <summary>
        /// 高程文字图层名列表（支持通配符）
        /// </summary>
        public List<string> ElevationTextLayers { get; set; }

        /// <summary>
        /// 高程文字搜索半径（图面单位）
        /// </summary>
        public double ElevationTextSearchRadius { get; set; }

        #endregion

        #region V3.2 图式与图层映射

        /// <summary>按元素角色命名的一组字高；默认逐项等于 V2.8.1 交付版的 15 处字面量。</summary>
        public Dictionary<string, double> TextHeights { get; set; }

        /// <summary>角色 → 图层名。默认 ZK / PM / DZ / PM_GRID，换院标不用改代码。</summary>
        public Dictionary<string, string> LayerMap { get; set; }

        /// <summary>角色 → 图层颜色索引。</summary>
        public Dictionary<string, int> LayerColors { get; set; }

        /// <summary>是否强制使用指定文字样式；缺字体时会给替换建议并回退 Standard。</summary>
        public bool UseShxTextStyle { get; set; }

        /// <summary>轴标题单位后缀（默认 m）。</summary>
        public string UnitLabel { get; set; }

        /// <summary>当前套用的模板名，仅用于显示。</summary>
        public string TemplateName { get; set; }

        #endregion

        #region V3.1 采集与体检设置

        /// <summary>图面单位模式：0=定稿版换算，1=按 INSUNITS 自动，2=米，3=毫米。</summary>
        public int DrawingUnitMode { get; set; }

        /// <summary>是否把邻近高程点投影到剖面线补点（默认关闭，保持定稿出图）。</summary>
        public bool UseElevationPoints { get; set; }

        /// <summary>高程点投影搜索宽度（图面单位）。</summary>
        public double PointSearchWidth { get; set; }

        /// <summary>零高程策略：0=定稿版三档处理，1=启用注记/高程点/内插多级回退。</summary>
        public int ZeroElevationStrategy { get; set; }

        /// <summary>是否递归采集块内实体。</summary>
        public bool IncludeBlocks { get; set; }

        /// <summary>是否递归采集外部参照内实体（只读）。</summary>
        public bool IncludeXrefs { get; set; }

        /// <summary>是否连冻结/关闭图层一起采集。</summary>
        public bool IncludeFrozenLayers { get; set; }

        /// <summary>嵌套实体扫描上限，超限必须提示而不是静默截断。</summary>
        public int NestedEntityLimit { get; set; }

        /// <summary>是否在出图前显示采集体检单。</summary>
        public bool UsePreflight { get; set; }

        /// <summary>缺测段判定阈值 = 交点间距中位数 × 该系数。</summary>
        public double PreflightGapFactor { get; set; }

        /// <summary>体检单是否自动导出 CSV。</summary>
        public bool PreflightAutoCsv { get; set; }

        /// <summary>出图前做 CECS 九项交付内容自检。</summary>
        public bool UseCecsCheck { get; set; }

        /// <summary>出图前显示剖面预览并确认。</summary>
        public bool UsePreviewConfirm { get; set; }

        /// <summary>
        /// R2 · 插入点模式：0=视图中心自动落点，1=手动指定（出厂默认）。
        /// 默认手动，由用户在 CAD 中点选插入位置；自动化脚本可用 QPGENA 走免拾取自动落点。
        /// </summary>
        public int InsertPointMode { get; set; }

        /// <summary>
        /// V3.5.0 回退开关：true 时恢复 V3.4.0「空图层名当全选、同一批曲线采三次」的旧行为。
        /// 仅供新旧图面对照，默认 false，不作为交付默认。
        /// </summary>
        public bool UseLegacyLayerFallback { get; set; }

        /// <summary>
        /// N9 安全阀门：true 时强制回落 legacy 逐段微循环；false（默认）走 N9 脊线单趟。
        /// 由 QpProfileOptions.UseLegacySegmentScan 映射而来，经 SettingsService 持久化。
        /// </summary>
        public bool UseLegacySegmentScan { get; set; }

        /// <summary>平峒引线下方小框的第二处 pm 文字；默认关闭，每个 PM 点只保留一处主标。</summary>
        public bool ShowAditAuxLabel { get; set; }

        /// <summary>有高程值的点不写 pm 文字；默认 true，对应「没有高程值的才标注」。</summary>
        public bool RequireZeroElevationForPmLabel { get; set; }

        /// <summary>V3.5.1：true 时标尺回到旧行为（直接传含零高程点的 Min/MaxElevation），仅供对照。</summary>
        public bool UseLegacyRulerRange { get; set; }

        /// <summary>V3.5.1：按 1-2-5-10 序列自动挑刻度间距；默认关，仍用定稿实参 10。</summary>
        public bool AutoTickInterval { get; set; }

        /// <summary>V3.6.0：PM 与 DZ 共用标注栏版面池并统一避让；默认 true。</summary>
        public bool UseStructuredLabelLane { get; set; }

        /// <summary>V3.6.1：0 高程点去向。0 忽略 / 1 地质点 / 2 地形点 / 3 平峒点；默认 0（原 VBA SZIA=0）。</summary>
        public int ZeroElevationMode { get; set; }

        /// <summary>V3.6.1：是否按图层分别采集地形 / 地质 / 平峒线；默认 false（一次选全部交点）。</summary>
        public bool ByLayer { get; set; }

        /// <summary>V3.6.1：地形线图层名，逗号分隔；仅 ByLayer=true 时生效。</summary>
        public string TerrainLayers { get; set; }

        /// <summary>V3.6.1：地质界线图层名，逗号分隔；该图层交点会成为可区分的地质点。</summary>
        public string GeologyLayers { get; set; }

        /// <summary>V3.6.1：平峒线图层名，逗号分隔；该图层交点才写 pmN，不再靠 0 值一刀切。</summary>
        public string AditLayers { get; set; }

        #endregion

        #region 主面板设置

        /// <summary>
        /// 是否启用双向延伸。R2/P2-2 · 已退役（UiOptionCoverage 分类 retired）：正式采集/成图链
        /// 不读取，界面无对应控件；保留属性仅为兼容旧配置 JSON 反序列化与设置往返。
        /// 现行缓冲口径统一走 ExtendDistance / ExtendOption（V3.33.0 起）。
        /// </summary>
        public bool ExtendEnabled { get; set; }

        /// <summary>
        /// 双向延伸距离（米）
        /// </summary>
        public double ExtendDistance { get; set; }

        /// <summary>
        /// 高程放大倍数
        /// </summary>
        public double ElevationZoom { get; set; }

        /// <summary>V3.18.0 · 参数速调：true 时标尺区间按数据自动计算。</summary>
        public bool RulerRangeAuto { get; set; }
        /// <summary>
        /// V3.20.5：旧版本在用户手动改标尺数值时会自动把 RulerRangeAuto 关掉，
        /// 使「选线后自动带出」永久失效。该标记用于一次性把旧配置迁回出厂默认勾选；
        /// 迁移完成后，用户显式取消的选择正常保留。
        /// </summary>
        public bool RulerAutoMigrated { get; set; }
        /// <summary>V3.18.0 · 手工标尺最低值文本；空串表示不覆盖。</summary>
        public string RulerMinElevationText { get; set; }
        /// <summary>V3.18.0 · 手工标尺最高值文本；空串表示不覆盖。</summary>
        public string RulerMaxElevationText { get; set; }

        /// <summary>
        /// 是否启用钻孔连接
        /// </summary>
        public bool BoreholeEnabled { get; set; }

        /// <summary>
        /// 钻孔图块名
        /// </summary>
        public string BoreholeBlockName { get; set; }

        /// <summary>
        /// 钻孔搜索范围（米）
        /// </summary>
        public double BoreholeSearchRadius { get; set; }

        #endregion

        #region V3.41.0 采集源模式（CASS 高程点）
        // 缺键/非法值一律回落 0（原等高线交点模式），旧 settings.json 不改也能照常启动。
        /// <summary>采集源：0=等高线交点(默认)，1=CASS 高程点，2=混合(预留禁用)。</summary>
        public int SourceMode { get; set; }
        public int CassCombineMode { get; set; }
        public int CassPickRule { get; set; }
        public int CassDensityPreset { get; set; }
        public string CassManualDeltaText { get; set; }
        public bool CassAllowUncoded { get; set; }
        public bool CassUseMerge { get; set; }
        public bool CassDesensitizeExport { get; set; }
        #endregion

        #region 构造函数 - 默认值

        public ProfileStyleSettings()
        {
            // 比例尺默认值
            MapScale = 1000;
            HorizontalScale = 1000;
            VerticalScale = 1000;

            // 图层默认值
            ProfileLineLayer = "剖面-地形线";
            AxisLayer = "剖面-坐标轴";
            GridLayer = "剖面-网格线";
            TextLayer = "剖面-标注文字";
            TitleLayer = "剖面-标题";

            // 颜色默认值
            ProfileLineColor = 1;    // 红
            AxisColor = 7;           // 白/黑
            GridColor = 8;           // 灰
            TextColor = 7;           // 白/黑

            // 线宽默认值
            ProfileLineWidth = 0.3;
            AxisLineWidth = 0.2;
            GridLineWidth = 0.1;

            // 文字默认值
            TextStyleName = "Standard";
            TitleHeight = 50;
            AnnotationHeight = 25;
            TickLabelHeight = 20;

            // 显示选项
            ShowGridLines = false;
            ShowKeyPointNumbers = true;
            ShowScaleBar = true;
            ShowDirection = true;
            ShowFill = false;

            // 边距默认值（图面单位，根据文字高度自动计算更合理，这里给默认值）
            LeftMargin = 120;
            RightMargin = 40;
            BottomMargin = 60;
            TopMargin = 80;

            // 精度
            DistancePrecision = 2;
            ElevationPrecision = 2;
            CoordinatePrecision = 2;

            // V3.21.0：标尺精度默认 10 m / 整数，与历史行为逐位一致，避免升级后老图外观突变。
            RulerTickY = CadSectionTool.Core.RulerTickPolicy.DefaultTick;
            RulerTickX = CadSectionTool.Core.RulerTickPolicy.DefaultTick;
            RulerTickDigits = 0;

            // 标题
            DefaultTitle = "地形剖面图";

            // V3.16.0：注记布局默认不勾选；勾选后默认预设 0，图名与比例尺成组。
            // 这一组默认值是「默认外观契约」的一部分，任何一项改成非默认都会改变图面。
            AnnotationEnabled = false;
            AnnotationPreset = 0;
            // V3.16.1 用户指定出厂文案：与 Core.AnnotationDefaults 的常量逐字一致，
            // 由确定性单测双向断言，避免模型层与纯函数层各写一份后漂移。
            ChartTitle = "××××项目A-A′工程地质剖面图";
            ChartTitleHeight = 5.0;
            ScaleNoteHeightStep = 1;
            ChartTitleUnderline = false;
            ProfileNumber = "";
            ElevationDatum = "1985国家高程基准";
            ElevationDatumEnabled = false;
            // V3.20.6：界面布局可调项的出厂默认，与 Core.UiLayoutPolicy 同源单点定义。
            DataGridHeight = CadSectionTool.Core.UiLayoutPolicy.DefaultGridHeight;
            LogPanelHeight = CadSectionTool.Core.UiLayoutPolicy.DefaultLogHeight;
            GridSharePercent = CadSectionTool.Core.UiLayoutPolicy.DefaultGridShare;
            ChartTitlePosition = 0;
            ScaleSpecPosition = 0;
            ScaleSpecStyle = 0;
            ScaleNumberFormat = 0;
            ForceSeparate = false;
            ShowExaggeration = true;
            StabilitySection = false;
            ScaleSpecLayer = "";

            // 扩展默认
            BufferAsPercent = false;
            BufferPercent = 5.0;
            ScanBufferUnits = 10.0;
            SamplePointsPerCurve = 40;
            ProfileLineLinetype = "Continuous";

            // 等高线图层配置
            ContourLayers = new List<string> { "等高线", "GCDX", "等高线-*", "Terrain" };
            // 高程文字图层配置
            ElevationTextLayers = new List<string> { "高程文字", "Elevation", "标高" };
            ElevationTextSearchRadius = 200;

            // 主面板设置默认值
            ExtendEnabled = false;
            ExtendDistance = 10.0;
            ElevationZoom = 1.0;
            RulerRangeAuto = true;
            RulerAutoMigrated = false;
            RulerMinElevationText = "";
            RulerMaxElevationText = "";
            BoreholeEnabled = false;
            BoreholeBlockName = "钻孔";
            BoreholeSearchRadius = 10.0;
            // V3.41.0 CASS 模式：字符串字段必须初始化为空串，保证反射全字段往返一致。
            CassManualDeltaText = "";
            SourceMode = 0;
            CassCombineMode = 0;
            CassPickRule = 1;   // 新模式取点默认 B「按间距站位最近点」；仅 CASS 模式生效，原等高线模式不受影响。
            CassDensityPreset = 0;
            CassAllowUncoded = false;
            CassUseMerge = false;
            CassDesensitizeExport = false;

            // V3.2 图式默认值：逐项等于定稿成图器里的字面量，保证"不配置"时逐实体一致。
            TextHeights = new Dictionary<string, double>
            {
                { "BoreholeDepth", 2 * 0.8 }, { "BoreholeLabel", 3 * 0.8 },
                { "GeologyLabel", 3 * 0.8 }, { "AditLabel", 6 * 0.8 },
                { "AditAuxLabel", 2 * 0.8 }, { "TickLabel", 2.5 },
                { "ElevationTickLabel", 2.5 }, { "AxisTitle", 2.5 },
                { "DirectionAngle", 3.5 }
            };
            LayerMap = new Dictionary<string, string>
            {
                { "Borehole", "ZK" }, { "Adit", "PM" }, { "Geology", "DZ" }, { "Grid", "PM_GRID" }
            };
            LayerColors = new Dictionary<string, int>
            {
                { "Borehole", 1 }, { "Adit", 7 }, { "Geology", 3 }, { "Grid", 8 }
            };
            UseShxTextStyle = false;
            UnitLabel = "m";
            TemplateName = "默认图式";

            // V3.31.0 · 块内相交线默认参与采集：用户实测较短剖面线上部分相交线漏采，
            // 根因是这些线位于块定义内，而 V3.1 起「采集块内实体」默认关闭。
            // 扫描器有走廊包围盒预筛，只展开与剖面线相交的块，正常图纸开销可控。
            // Xref / 高程点 / 预检仍保持默认关闭，避免改变既有里程与点序口径。
            DrawingUnitMode = 0;
            UseElevationPoints = false;
            PointSearchWidth = 10.0;
            ZeroElevationStrategy = 0;
            IncludeBlocks = true;
            IncludeXrefs = false;
            IncludeFrozenLayers = false;
            NestedEntityLimit = 20000;
            UsePreflight = false;
            PreflightGapFactor = 3.0;
            PreflightAutoCsv = false;
            UseCecsCheck = false;
            UsePreviewConfirm = false;
            InsertPointMode = Core.InsertionPointPolicy.ManualPick;

            // V3.5.0 数据层纠偏的默认口径：不回退、单处主标、有高程值不标 pm。
            UseLegacyLayerFallback = false;
            ShowAditAuxLabel = false;
            RequireZeroElevationForPmLabel = true;
            UseLegacyRulerRange = false;
            AutoTickInterval = false;
            UseStructuredLabelLane = true;

            // V3.28.2-p1 / V3.28.3：按用户真机要求，出厂默认 0 值点改判「全部作为地质点（DZ）」。
            // V3.6.1 起曾对齐原 VBA 的 SZIA=0（忽略），现保留为合法选项但不再是默认。
            // 一次混合选择、三类图层名为空的口径不变。
            ZeroElevationMode = 1;
            ByLayer = false;
            TerrainLayers = "";
            GeologyLayers = "";
            AditLayers = "";
        }

        #endregion

        /// <summary>
        /// 创建可编辑草稿：值类型与字符串按值复制，两个图层列表复制为新集合，
        /// 避免设置窗体的草稿与全局单例共用 List 实例。
        /// </summary>
        public ProfileStyleSettings Clone()
        {
            ProfileStyleSettings copy = (ProfileStyleSettings)MemberwiseClone();
            copy.ContourLayers = ContourLayers == null
                ? new List<string>() : new List<string>(ContourLayers);
            copy.ElevationTextLayers = ElevationTextLayers == null
                ? new List<string>() : new List<string>(ElevationTextLayers);
            // 三个图式字典必须深拷贝，否则设置窗体的草稿会直接改到全局单例。
            copy.TextHeights = CopyDict(TextHeights);
            copy.LayerMap = CopyDict(LayerMap);
            copy.LayerColors = CopyDict(LayerColors);
            return copy;
        }

        /// <summary>
        /// 就地提交：不替换 Current 实例。已缓存 Current 引用的窗体/局部变量仍能继续写入，
        /// 避免「导入/重置后改了没生效」。
        /// </summary>
        public void CopyFrom(ProfileStyleSettings source)
        {
            if (source == null || ReferenceEquals(this, source)) return;
            foreach (System.Reflection.PropertyInfo property in
                typeof(ProfileStyleSettings).GetProperties(
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
            {
                if (!property.CanRead || !property.CanWrite) continue;
                if (property.GetIndexParameters().Length != 0) continue;
                object value = property.GetValue(source, null);
                if (value is List<string>)
                    value = new List<string>((List<string>)value);
                else if (value is Dictionary<string, double>)
                    value = new Dictionary<string, double>((Dictionary<string, double>)value);
                else if (value is Dictionary<string, string>)
                    value = new Dictionary<string, string>((Dictionary<string, string>)value);
                else if (value is Dictionary<string, int>)
                    value = new Dictionary<string, int>((Dictionary<string, int>)value);
                property.SetValue(this, value, null);
            }
        }

        private static Dictionary<string, T> CopyDict<T>(Dictionary<string, T> src)
        {
            return src == null ? new Dictionary<string, T>() : new Dictionary<string, T>(src);
        }

        /// <summary>图式校验：模板导入、设置保存前都要跑，拒绝把非法字高写进图纸。</summary>
        public bool ValidateStyle(out string reason)
        {
            reason = "";
            string[] roles = { "BoreholeDepth", "BoreholeLabel", "GeologyLabel", "AditLabel",
                               "AditAuxLabel", "TickLabel", "ElevationTickLabel", "AxisTitle",
                               "DirectionAngle" };
            if (TextHeights == null) { reason = "缺少字高配置"; return false; }
            for (int i = 0; i < roles.Length; i++)
            {
                double h;
                if (!TextHeights.TryGetValue(roles[i], out h) || double.IsNaN(h) || double.IsInfinity(h) || h <= 0)
                { reason = "字高配置缺失或非法：" + roles[i]; return false; }
            }
            string[] layerRoles = { "Borehole", "Adit", "Geology", "Grid" };
            if (LayerMap == null || LayerColors == null) { reason = "缺少图层映射"; return false; }
            for (int i = 0; i < layerRoles.Length; i++)
            {
                string name;
                if (!LayerMap.TryGetValue(layerRoles[i], out name) || string.IsNullOrWhiteSpace(name))
                { reason = "图层映射缺失：" + layerRoles[i]; return false; }
                int color;
                if (!LayerColors.TryGetValue(layerRoles[i], out color) || color < 1 || color > 255)
                { reason = "图层颜色非法：" + layerRoles[i]; return false; }
            }
            return true;
        }
    }
}
