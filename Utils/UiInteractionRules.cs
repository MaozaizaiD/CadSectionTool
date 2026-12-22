using System;
using System.Collections.Generic;
using System.Globalization;

namespace CadSectionTool.Utils
{
    /// <summary>
    /// 界面输入与状态判定规则。
    /// 本文件不引用 AutoCAD / WinForms 类型，可直接链接进纯逻辑单元测试工程实跑。
    /// 规则全部是确定性纯函数：同样的输入永远得到同样的结果与错误文案。
    /// </summary>
    public static class UiInteractionRules
    {
        /// <summary>比例、间距等绘图参数允许的上限，防止溢出与超大循环次数。</summary>
        public const double MaxScaleValue = 10000000.0;

        /// <summary>网格线最大条数，避免极小间距导致 (int)Math.Ceiling 溢出或界面冻结。</summary>
        public const int MaxGridLines = 10000;

        // PointClassType: Terrain=0, Geology=1, Adit=2, Invalid=3, Borehole=4
        // 下拉项必须覆盖全部 5 个枚举值，否则钻孔点会被静默改写。
        public static readonly string[] PointClassLabels =
            { "地形点", "地质点", "平峒点", "无效点", "钻孔点" };

        /// <summary>列表里用的单字简称，与点类型枚举顺序一致。</summary>
        public static readonly string[] PointClassShortLabels =
            { "地", "质", "峒", "无", "钻" };

        public struct ProfileDrawParams
        {
            public double HorizontalScale;
            public double VerticalScale;
            public double MinElevation;
            public double MaxElevation;
            public double HorizontalSpacing;
            public double VerticalSpacing;
        }

        public static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        /// <summary>固定区域解析：拒绝空串、非点号小数、NaN 与 Infinity。</summary>
        public static bool TryParseFinite(string text, out double value)
        {
            value = 0.0;
            if (string.IsNullOrWhiteSpace(text)) return false;
            if (!double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                return false;
            return IsFinite(value);
        }

        /// <summary>解析正数并强制上下界。NaN/Infinity 必须显式拒绝，否则 `v &lt;= 0` 会放行。</summary>
        public static bool TryParsePositive(string text, double minExclusive, double maxInclusive,
            out double value, out string error)
        {
            value = 0.0;
            error = null;
            if (!TryParseFinite(text, out value))
            {
                error = "数值为空、格式无效或为 NaN/无穷大";
                return false;
            }
            if (value <= minExclusive)
            {
                error = "数值必须大于 " + minExclusive.ToString("G", CultureInfo.InvariantCulture);
                return false;
            }
            if (value > maxInclusive)
            {
                error = "数值超出上限 " + maxInclusive.ToString("G", CultureInfo.InvariantCulture);
                return false;
            }
            return true;
        }

        /// <summary>比例类整数输入：必须为正整数且落在 int 范围内。</summary>
        public static bool TryParseScaleInt(string text, out int value)
        {
            value = 0;
            if (!TryParseFinite(text, out double d)) return false;
            if (d <= 0 || d > int.MaxValue) return false;
            if (Math.Floor(d) != d) return false;
            value = (int)d;
            return true;
        }

        public static int ClampInt(int value, int min, int max)
        {
            if (min > max) return min;
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        /// <summary>
        /// 绘制剖面参数的唯一解析入口。校验通过后把结果传给绘图函数，
        /// 不允许校验用 TryParse、绘图时再 Parse 一次（文本可能在中间被改动）。
        /// </summary>
        public static bool TryParseProfileParams(string horizontalScale, string verticalScale,
            string minElevation, string maxElevation, string hSpacing, string vSpacing,
            out ProfileDrawParams result, out string error)
        {
            result = new ProfileDrawParams();
            error = null;
            string fieldError;

            if (!TryParsePositive(horizontalScale, 0.0, MaxScaleValue, out result.HorizontalScale, out fieldError))
            {
                error = "水平比例：" + fieldError;
                return false;
            }
            if (!TryParsePositive(verticalScale, 0.0, MaxScaleValue, out result.VerticalScale, out fieldError))
            {
                error = "垂直比例：" + fieldError;
                return false;
            }
            if (!TryParseFinite(minElevation, out result.MinElevation))
            {
                error = "最低高程：数值无效或为 NaN/无穷大";
                return false;
            }
            if (!TryParseFinite(maxElevation, out result.MaxElevation))
            {
                error = "最高高程：数值无效或为 NaN/无穷大";
                return false;
            }
            if (result.MinElevation >= result.MaxElevation)
            {
                error = "最低高程必须小于最高高程";
                return false;
            }
            double range = result.MaxElevation - result.MinElevation;
            if (!IsFinite(range) || range > MaxScaleValue)
            {
                error = "高程范围过大";
                return false;
            }
            if (!TryParsePositive(hSpacing, 0.0, MaxScaleValue, out result.HorizontalSpacing, out fieldError))
            {
                error = "水平间距：" + fieldError;
                return false;
            }
            if (!TryParsePositive(vSpacing, 0.0, MaxScaleValue, out result.VerticalSpacing, out fieldError))
            {
                error = "垂直间距：" + fieldError;
                return false;
            }
            return true;
        }

        /// <summary>进度条最大值必须为正，避免 Maximum=0 时钳位失真。</summary>
        public static int NormalizeMaximum(int maximum)
        {
            return maximum > 0 ? maximum : 1;
        }

        public static int ClampProgress(int value, int maximum)
        {
            int max = NormalizeMaximum(maximum);
            if (value < 0) return 0;
            return value > max ? max : value;
        }

        /// <summary>把「第 index 项 / 共 total 项」换算成 0..100 的百分比。</summary>
        public static int PercentDone(int index, int total)
        {
            if (total <= 0 || index < 0) return 0;
            long value = ((long)index + 1L) * 100L / total;
            if (value < 0) value = 0;
            if (value > 100) value = 100;
            return (int)value;
        }

        /// <summary>点类型枚举 → 下拉索引；非法值回落到「无效点」，绝不产生越界索引。</summary>
        public static int ClassToComboIndex(int pointClass)
        {
            return (pointClass >= 0 && pointClass < PointClassLabels.Length) ? pointClass : 3;
        }

        /// <summary>下拉索引 → 点类型枚举；-1（尚未选择）回落到「无效点」。</summary>
        public static int ComboIndexToClass(int index)
        {
            return (index >= 0 && index < PointClassLabels.Length) ? index : 3;
        }

        /// <summary>网格线数量：拒绝非有限输入、除零与超限循环。</summary>
        public static bool TryComputeGridCounts(double totalLength, double minElevation, double maxElevation,
            double hSpacing, double vSpacing, out int hCount, out int vCount)
        {
            hCount = 0;
            vCount = 0;
            if (!IsFinite(totalLength) || !IsFinite(minElevation) || !IsFinite(maxElevation) ||
                !IsFinite(hSpacing) || !IsFinite(vSpacing)) return false;
            if (totalLength <= 0 || hSpacing <= 0 || vSpacing <= 0) return false;
            double range = maxElevation - minElevation;
            if (!IsFinite(range) || range <= 0) return false;

            double hc = Math.Ceiling(totalLength / hSpacing);
            double vc = Math.Ceiling(range / vSpacing);
            if (!IsFinite(hc) || !IsFinite(vc) || hc < 0 || vc < 0) return false;
            if (hc > MaxGridLines || vc > MaxGridLines) return false;
            hCount = (int)hc;
            vCount = (int)vc;
            return true;
        }

        /// <summary>两个矩形是否重叠（用于静态检查手写布局是否互相遮挡）。</summary>
        public static bool RectsOverlap(int ax, int ay, int aw, int ah, int bx, int by, int bw, int bh)
        {
            return ax < bx + bw && bx < ax + aw && ay < by + bh && by < ay + ah;
        }

        /// <summary>
        /// 预览图里按里程插值地形 Y。相邻点里程相同（分母为 0）时跳过该段，
        /// 不产生 NaN/Infinity 坐标。
        /// </summary>
        public static float SafeTerrainY(IReadOnlyList<double> distances, IReadOnlyList<float> ys,
            double distance, float fallback)
        {
            if (distances == null || ys == null) return fallback;
            int n = Math.Min(distances.Count, ys.Count);
            if (n <= 0) return fallback;
            if (n == 1) return ys[0];

            for (int i = 0; i < n - 1; i++)
            {
                double d0 = distances[i];
                double d1 = distances[i + 1];
                double denominator = d1 - d0;
                if (!IsFinite(denominator) || Math.Abs(denominator) < 1e-9) continue;
                double lo = Math.Min(d0, d1) - 1e-9;
                double hi = Math.Max(d0, d1) + 1e-9;
                if (distance < lo || distance > hi) continue;
                double t = (distance - d0) / denominator;
                double y = ys[i] + t * (ys[i + 1] - ys[i]);
                if (!IsFinite(y)) return fallback;
                if (y > float.MaxValue || y < float.MinValue) return fallback;
                return (float)y;
            }
            return fallback;
        }

        /// <summary>RadioButton 的 CheckedChanged 一对事件只应处理「被选中」的那一次。</summary>
        public static bool ShouldHandleRadioChanged(bool isChecked)
        {
            return isChecked;
        }

        /// <summary>
        /// 事件订阅次数：订阅写在 Load 之类的可重复调用方法里时会随调用次数累加。
        /// 返回只订阅一次时的真实订阅数，用于确定性回归断言。
        /// </summary>
        public static int EffectiveSubscriptionCount(int loadCalls, bool subscribeOnlyOnce)
        {
            return subscribeOnlyOnce ? 1 : Math.Max(0, loadCalls);
        }

        public enum SettingsDraftState
        {
            Clean,
            Dirty,
            Committed,
            Discarded
        }

        /// <summary>设置草稿状态机：未提交时的修改只影响副本，取消必须丢弃。</summary>
        public static SettingsDraftState Transition(SettingsDraftState state, bool changed, bool confirmed, bool cancelled)
        {
            if (state == SettingsDraftState.Committed || state == SettingsDraftState.Discarded)
                return state;
            if (cancelled) return SettingsDraftState.Discarded;
            if (confirmed) return SettingsDraftState.Committed;
            if (changed) return SettingsDraftState.Dirty;
            return state;
        }

        public static bool ShouldCommit(SettingsDraftState state)
        {
            return state == SettingsDraftState.Committed;
        }

        /// <summary>CSV 剖面点解析：固定区域、拒绝非有限坐标、跳过行数可统计。</summary>
        public static bool TryParseCsvPoint(string line, out string groupId, out double x, out double y, out double z)
        {
            groupId = null;
            x = y = z = 0.0;
            if (string.IsNullOrWhiteSpace(line)) return false;
            string[] parts = line.Trim().Split(new char[] { ',', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3) return false;
            groupId = parts[0].Trim();
            if (groupId.Length == 0) return false;
            if (!TryParseFinite(parts[1], out x) || !TryParseFinite(parts[2], out y)) return false;
            if (parts.Length >= 4 && !TryParseFinite(parts[3], out z)) return false;
            return true;
        }
    }

    /// <summary>
    /// QP 定稿链的唯一参数集。默认值逐项对应 V2.7.1 里 QP 命令调用
    /// VbaInterpreter.ExecuteInciSepL 与 QPGEN 调用 VbaProfileGenerator.DrawDWG 的实参数。
    /// 原先这组数字散落在命令层、主面板和自动捕获流程三处，任何一处改了都会造成
    /// 「同一张图两个入口出两张图」。集中定义后命令与面板共用同一份配置。
    /// 本类型不引用 AutoCAD / WinForms，可直接链接进纯逻辑单元测试实跑。
    /// </summary>
    public sealed class QpProfileOptions
    {
        public double PlanScale { get; set; }
        public double ElevationZoom { get; set; }
        public double ExtendDistance { get; set; }
        public int ExtendOption { get; set; }
        public bool ByLayer { get; set; }
        public string TerrainLayers { get; set; }
        public string GeologyLayers { get; set; }
        public string AditLayers { get; set; }
        public int ZeroElevationMode { get; set; }

        // ---- V3.5.0 数据层纠偏开关 ----
        // UseLegacyLayerFallback：只用于对照 V3.4.0 的「空图层名当全选、三次采集」行为。
        //   默认 false。开启后图面会重新出现三倍点与满图 pm，不能作为交付默认。
        // ShowAditAuxLabel：平峒引线下方小框里的第二处 pm 文字。默认关闭，
        //   同一个 PM 点只保留引线上方一处主标；小框几何仍保留。
        // RequireZeroElevationForPmLabel：有高程值的点永远不写 pm 文字。默认 true。
        public bool UseLegacyLayerFallback { get; set; }
        public bool ShowAditAuxLabel { get; set; }
        public bool RequireZeroElevationForPmLabel { get; set; }

        // ---- V3.5.1 标尺自动区间开关 ----
        // UseLegacyRulerRange：true 时回到 V3.5.0 的「直接传 Min/MaxElevation」，仅供对照。
        // AutoTickInterval：按 1-2-5-10 序列自动挑刻度间距；关闭时仍用定稿实参 10。
        public bool UseLegacyRulerRange { get; set; }
        public bool AutoTickInterval { get; set; }

        // ---- V3.18.0 参数速调：手工标尺上下界 ----
        public bool RulerRangeAuto { get; set; }
        public string RulerMinElevationText { get; set; }
        public string RulerMaxElevationText { get; set; }

        // ---- V3.6.0 标注栏开关 ----
        // UseStructuredLabelLane：PM 与 DZ 共用版面占位池，统一避让后写 DBText。
        //   默认 true；false 时回到 V3.5.1 的「点的 X + 固定偏移」路径，仅供对照。
        public bool UseStructuredLabelLane { get; set; }

        /// <summary>
        /// N9 · 面板显示选项桥接决策。null 表示调用方走旧链路，成图器按 V3.13.0 行为出图；
        /// 由 FromSettings(settings) 从设置服务填入，避免旧 Final() 路径的默认外观被改变。
        /// </summary>
        public CadSectionTool.Core.UiDisplayOptions Display { get; set; }

        /// <summary>
        /// V3.16.0 · 图名与比例尺注记配置，与 Display.Annotation 指向同一实例。
        /// 单独暴露便于确定性单测与出图前体检直接断言，不必穿透显示决策对象。
        /// </summary>
        public CadSectionTool.Core.AnnotationConfig Annotation { get; set; }

        // ---- V3.6.1 采集选择权 ----
        // 原 VBA ufmPM.frm 让用户决定：按图层分别选（txtDXX/txtDZX/txtPMX）
        // 还是一次混合选（"*"）、0 值点归到哪里、是否采集钻孔及其图块/搜索范围。
        // V3.5.0 只把 0 值模式留在 QP 命令里问一次，其余四项既没有界面入口、
        // 也没有写进 settings.json，QP 链永远拿到「混合全选 + 全按平峒」，
        // 地质点与钻孔点因此无法被单独区分。这组参数把选择权交回用户。
        public bool BoreholeEnabled { get; set; }
        public string BoreholeBlockName { get; set; }
        public double BoreholeSearchRadius { get; set; }

        public double SectionScaleX { get; set; }
        public double SectionScaleY { get; set; }
        public double TickX { get; set; }
        public double TickY { get; set; }
        /// <summary>V3.21.0：图面刻度数字小数位（0=整数）；由 ProfileStyleSettings.RulerTickDigits 映射而来。</summary>
        public int TickDigits { get; set; }
        public bool LabelCoords { get; set; }
        public bool NoRuler { get; set; }
        public double DrawExtendDistance { get; set; }

        // ---- V3.1 采集与体检开关 ----
        // 全部默认「关」：Final() 与旧设置文件加载后的行为必须与 V2.7.1 定稿逐点一致。
        public int DrawingUnitMode { get; set; }
        public bool UseElevationPoints { get; set; }
        public double PointSearchWidth { get; set; }
        public int ZeroElevationStrategy { get; set; }
        public bool IncludeBlocks { get; set; }
        public bool IncludeXrefs { get; set; }
        public bool IncludeFrozenLayers { get; set; }
        public int NestedEntityLimit { get; set; }
        public bool UsePreflight { get; set; }
        public double PreflightGapFactor { get; set; }
        public bool PreflightAutoCsv { get; set; }
        public bool UseCecsCheck { get; set; }
        public bool UsePreviewConfirm { get; set; }

        /// <summary>
        /// N9 安全阀门：true 时强制回落 V3.8.0 的 legacy 逐段微循环（生产验证路径），
        /// false（默认）走 N9 脊线单趟。仅当用户在 CAD 中验证脊线单趟发现异常时置 true。
        /// 经 SettingsService 持久化（settings.UseLegacySegmentScan）。
        /// </summary>
        public bool UseLegacySegmentScan { get; set; }

        // ---- V3.41.0 采集源模式（CASS 高程点）----
        // SourceMode=0 保持原等高线交点模式；仅显式切换后走 CASS 链。
        // 这些字段默认全为 0/空，Final()/旧设置文件行为与定稿版逐点一致。
        public int SourceMode { get; set; }
        public int CassCombineMode { get; set; }
        public int CassPickRule { get; set; }
        public int CassDensityPreset { get; set; }
        public string CassManualDeltaText { get; set; }
        public bool CassAllowUncoded { get; set; }
        public bool CassUseMerge { get; set; }
        public bool CassDesensitizeExport { get; set; }

        public QpProfileOptions()
        {
            PlanScale = 1000.0;
            ElevationZoom = 1.0;
            ExtendDistance = 10.0;
            ExtendOption = 3;
            // V3.5.0：默认一次混合选择（原 VBA optAccL=False），
            // 不再让三个空图层名触发三次 SelectEntity 而产生三倍点集。
            ByLayer = false;
            TerrainLayers = "";
            GeologyLayers = "";
            AditLayers = "";
            // V3.28.2-p1 / V3.28.3：按用户真机要求，出厂默认 0 值点改判「全部作为地质点（DZ）」(=1)。
            // V3.6.1 起曾对齐原 VBA DZPM.bas:35 的 SZIA=0（忽略），现为合法选项而非常驻默认。
            // V3.5.0 的 3（全按平峒）仍不回退：想标平峒的用户显式选「平峒点(P)」，
            // 或改用按图层模式把平峒线图层填进 AditLayers。
            ZeroElevationMode = 1;
            UseLegacyLayerFallback = false;
            ShowAditAuxLabel = false;
            RequireZeroElevationForPmLabel = true;
            UseLegacyRulerRange = false;
            AutoTickInterval = false;
            UseStructuredLabelLane = true;
            BoreholeEnabled = false;
            BoreholeBlockName = "钻孔";
            BoreholeSearchRadius = 10.0;
            SectionScaleX = 1000.0;
            SectionScaleY = 1000.0;
            TickX = 10.0;
            TickY = 10.0;
            TickDigits = 0;
            LabelCoords = false;
            NoRuler = false;
            DrawExtendDistance = 0.0;

            DrawingUnitMode = 0;
            UseElevationPoints = false;
            PointSearchWidth = 10.0;
            ZeroElevationStrategy = 0;
            // V3.31.0 · 块内相交线默认参与采集（较短剖面上原本会漏掉整批块内线）。
            IncludeBlocks = true;
            IncludeXrefs = false;
            IncludeFrozenLayers = false;
            NestedEntityLimit = 20000;
            UsePreflight = false;
            PreflightGapFactor = 3.0;
            PreflightAutoCsv = false;
            UseCecsCheck = false;
            UsePreviewConfirm = false;
            UseLegacySegmentScan = false;
            // CASS 模式全部保持出厂默认（0/空/false），与定稿版逐点一致。
            SourceMode = 0;
            CassCombineMode = 0;
            CassPickRule = 1;              // StationNearest 是新模式默认规则
            CassDensityPreset = 0;         // Auto
            CassManualDeltaText = "";
            CassAllowUncoded = false;
            CassUseMerge = false;
            CassDesensitizeExport = false;
        }

        /// <summary>取得 QP 最后定稿版本的参数快照，调用方可安全改写副本。</summary>
        public static QpProfileOptions Final()
        {
            return new QpProfileOptions();
        }

        /// <summary>
        /// 用界面设置构造参数。未设置或设置值非法时回退到定稿默认值，
        /// 因此「设置保持默认」与 Final() 完全等价，出图结果与 V2.7.1 定稿一致。
        /// 三项比例、外扩距离与高程放大系数是用户可在 QPS / 主面板直接改的量，
        /// 旧实现把它们写死在引擎里，改了设置也不生效。
        /// </summary>
        public static QpProfileOptions FromSettings(int mapScale, int horizontalScale, int verticalScale,
            double extendDistance, double elevationZoom)
        {
            QpProfileOptions options = new QpProfileOptions();

            if (mapScale > 0) options.PlanScale = mapScale;
            if (horizontalScale > 0) options.SectionScaleX = horizontalScale;
            if (verticalScale > 0) options.SectionScaleY = verticalScale;
            if (UiInteractionRules.IsFinite(extendDistance) && extendDistance >= 0) options.ExtendDistance = extendDistance;
            if (UiInteractionRules.IsFinite(elevationZoom) && elevationZoom > 0) options.ElevationZoom = elevationZoom;

            return options;
        }

        /// <summary>用设置对象构造参数；settings 为空时等同于 Final()。</summary>
        public static QpProfileOptions FromSettings(Models.ProfileStyleSettings settings)
        {
            if (settings == null) return Final();
            QpProfileOptions options = FromSettings(settings.MapScale, settings.HorizontalScale,
                settings.VerticalScale, settings.ExtendDistance, settings.ElevationZoom);

            options.DrawingUnitMode = settings.DrawingUnitMode;
            options.UseElevationPoints = settings.UseElevationPoints;
            options.PointSearchWidth = settings.PointSearchWidth;
            options.ZeroElevationStrategy = settings.ZeroElevationStrategy;
            options.IncludeBlocks = settings.IncludeBlocks;
            options.IncludeXrefs = settings.IncludeXrefs;
            options.IncludeFrozenLayers = settings.IncludeFrozenLayers;
            options.NestedEntityLimit = settings.NestedEntityLimit;
            options.UsePreflight = settings.UsePreflight;
            options.PreflightGapFactor = settings.PreflightGapFactor;
            options.PreflightAutoCsv = settings.PreflightAutoCsv;
            options.UseCecsCheck = settings.UseCecsCheck;
            options.UsePreviewConfirm = settings.UsePreviewConfirm;
            options.UseLegacyLayerFallback = settings.UseLegacyLayerFallback;
            options.UseLegacySegmentScan = settings.UseLegacySegmentScan;
            options.ShowAditAuxLabel = settings.ShowAditAuxLabel;
            options.RequireZeroElevationForPmLabel = settings.RequireZeroElevationForPmLabel;
            options.UseLegacyRulerRange = settings.UseLegacyRulerRange;
            options.AutoTickInterval = settings.AutoTickInterval;
            // V3.21.0：标尺精度真正带进定稿链。下限保护由 RulerTickPolicy 统一做，
            // 这里只管映射；非正 / 非有限值会在成图器与 RulerRange 回落出厂 10。
            options.TickX = CadSectionTool.Core.RulerTickPolicy.NormalizeTick(settings.RulerTickX);
            options.TickY = CadSectionTool.Core.RulerTickPolicy.NormalizeTick(settings.RulerTickY);
            options.TickDigits = CadSectionTool.Core.RulerTickPolicy.NormalizeDigits(settings.RulerTickDigits);
            options.RulerRangeAuto = settings.RulerRangeAuto;
            options.RulerMinElevationText = settings.RulerMinElevationText ?? "";
            options.RulerMaxElevationText = settings.RulerMaxElevationText ?? "";
            options.UseStructuredLabelLane = settings.UseStructuredLabelLane;

            // V3.6.1：把「采集选择权」真正带进 QP 定稿链。
            // 之前这 8 项只存在于主面板的局部变量里，FromSettings 完全没读，
            // 于是 QP / QPGEN 永远按出厂默认跑，用户在面板里选的图层与钻孔无效。
            options.ZeroElevationMode = settings.ZeroElevationMode;
            options.ByLayer = settings.ByLayer;
            options.TerrainLayers = settings.TerrainLayers ?? "";
            options.GeologyLayers = settings.GeologyLayers ?? "";
            options.AditLayers = settings.AditLayers ?? "";
            options.BoreholeEnabled = settings.BoreholeEnabled;
            options.BoreholeBlockName = settings.BoreholeBlockName ?? "";
            options.BoreholeSearchRadius = settings.BoreholeSearchRadius;

            // V3.41.0 · CASS 采集源模式：非法/越界值经枚举护栏回落，Hybrid(2) 不进 UI。
            options.SourceMode = (int)CadSectionTool.Core.CassEnumGuard.SourceModeForUi(settings.SourceMode);
            options.CassCombineMode = (int)CadSectionTool.Core.CassEnumGuard.CombineMode(settings.CassCombineMode);
            options.CassPickRule = (int)CadSectionTool.Core.CassEnumGuard.PickRule(settings.CassPickRule);
            options.CassDensityPreset = (int)CadSectionTool.Core.CassEnumGuard.DensityPreset(settings.CassDensityPreset);
            options.CassManualDeltaText = settings.CassManualDeltaText ?? "";
            options.CassAllowUncoded = settings.CassAllowUncoded;
            options.CassUseMerge = settings.CassUseMerge;
            options.CassDesensitizeExport = settings.CassDesensitizeExport;

            // N9 · 把界面上 10 项原本只被旧生成器读取的设置，桥接成定稿成图器可消费的
            // 显示决策。默认参数下 UiOptionCoverage.IsDefaultAppearance 为 true，
            // 成图器逐位走 V3.13.0 原路径；只有用户改动后才可能改变图面。
            options.Display = CadSectionTool.Core.UiOptionCoverage.FromSettings(
                CadSectionTool.Core.UiOptionCoverage.GlobalBridgeEnabled,
                settings.ShowGridLines, settings.ShowKeyPointNumbers,
                settings.ShowScaleBar, settings.ShowDirection,
                settings.DefaultTitle,
                new string[] { settings.ProfileLineLayer, settings.AxisLayer,
                               settings.GridLayer, settings.TextLayer, settings.TitleLayer });

            // V3.16.0 · 图名与比例尺注记布局：单一总勾选，默认不勾选；勾选后默认预设 0。
            // 16 个设置字段在这里一次性映射成 CAD-free 的 AnnotationConfig，成图器只读它，
            // 不允许再散落读 SettingsService，也不允许另设第二个写入口。
            CadSectionTool.Core.AnnotationConfig ann = new CadSectionTool.Core.AnnotationConfig();
            ann.Enabled = settings.AnnotationEnabled;
            ann.Preset = settings.AnnotationPreset;
            ann.Title = settings.ChartTitle;
            ann.DefaultTitle = settings.DefaultTitle;
            ann.TitleHeightMm = settings.ChartTitleHeight;
            ann.HeightStep = settings.ScaleNoteHeightStep;
            ann.Underline = settings.ChartTitleUnderline;
            ann.ProfileNumber = settings.ProfileNumber;
            ann.ElevationDatum = settings.ElevationDatum;
            ann.DatumEnabled = settings.ElevationDatumEnabled;
            ann.TitlePosition = settings.ChartTitlePosition;
            ann.ScaleSpecPosition = settings.ScaleSpecPosition;
            ann.ScaleSpecStyle = settings.ScaleSpecStyle;
            ann.NumberFormat = settings.ScaleNumberFormat;
            ann.ForceSeparate = settings.ForceSeparate;
            ann.ShowExaggeration = settings.ShowExaggeration;
            ann.StabilitySection = settings.StabilitySection;
            ann.ScaleSpecLayer = settings.ScaleSpecLayer;
            ann.HorizontalDenominator = settings.HorizontalScale;
            ann.VerticalDenominator = settings.VerticalScale;
            options.Display = CadSectionTool.Core.UiOptionCoverage.ApplyAnnotation(options.Display, ann);
            options.Annotation = options.Display.Annotation;
            // 空图层名不再由这一层补成全选，由 Core/LayerSelectionPolicy 统一判定。
            return options;
        }

        /// <summary>参数校验：拒绝非有限值、非正比例与非正刻度，给出可直接回显的原因。</summary>
        public bool Validate(out string reason)
        {
            reason = "";
            if (!UiInteractionRules.IsFinite(PlanScale) || PlanScale <= 0) { reason = "平面图比例必须为正数"; return false; }
            if (!UiInteractionRules.IsFinite(ElevationZoom) || ElevationZoom <= 0) { reason = "高程放大系数必须为正数"; return false; }
            if (!UiInteractionRules.IsFinite(ExtendDistance) || ExtendDistance < 0) { reason = "外扩距离不能为负"; return false; }
            if (!UiInteractionRules.IsFinite(SectionScaleX) || SectionScaleX <= 0) { reason = "横向比例必须为正数"; return false; }
            if (!UiInteractionRules.IsFinite(SectionScaleY) || SectionScaleY <= 0) { reason = "纵向比例必须为正数"; return false; }
            if (!UiInteractionRules.IsFinite(TickX) || TickX <= 0) { reason = "横向刻度必须为正数"; return false; }
            if (!UiInteractionRules.IsFinite(TickY) || TickY <= 0) { reason = "纵向刻度必须为正数"; return false; }
            if (!UiInteractionRules.IsFinite(DrawExtendDistance) || DrawExtendDistance < 0) { reason = "成图外扩距离不能为负"; return false; }
            if (ZeroElevationMode < 0 || ZeroElevationMode > 3) { reason = "0 高程处理模式越界"; return false; }
            if (BoreholeEnabled)
            {
                if (string.IsNullOrWhiteSpace(BoreholeBlockName)) { reason = "启用钻孔采集时必须指定钻孔图块名"; return false; }
                if (!UiInteractionRules.IsFinite(BoreholeSearchRadius) || BoreholeSearchRadius <= 0)
                { reason = "钻孔搜索范围必须为正数"; return false; }
            }
            if (DrawingUnitMode < 0 || DrawingUnitMode > 3) { reason = "图面单位模式越界"; return false; }
            if (ZeroElevationStrategy < 0 || ZeroElevationStrategy > 1) { reason = "零高程策略越界"; return false; }
            if (UseElevationPoints && (!UiInteractionRules.IsFinite(PointSearchWidth) || PointSearchWidth <= 0))
            { reason = "启用高程点补点时搜索宽度必须为正数"; return false; }
            if (NestedEntityLimit < 0 || NestedEntityLimit > 2000000) { reason = "嵌套实体上限越界"; return false; }
            if (!UiInteractionRules.IsFinite(PreflightGapFactor) || PreflightGapFactor <= 0)
            { reason = "缺测段阈值系数必须为正数"; return false; }
            return true;
        }
    }

    /// <summary>
    /// 两套点分类枚举的显式映射。
    /// SectionData.PointClassType：Terrain=0 / Geology=1 / Adit=2 / Invalid=3 / Borehole=4
    /// VbaInterpreter.PointClassification：DXD=0 / PMD=1 / DZD=2 / INO=3 / ZKD=4
    /// 数值并不一一对应：旧实现把点分类枚举按数值直接转换，
    /// 会让地质点变成平峒点、平峒点变成地质点，成图层 ZK/PM/DZ 标注随之互换。
    /// </summary>
    public static class QpPointClassMap
    {
        public static int ToVba(int pointClass)
        {
            switch (pointClass)
            {
                case 0: return 0;  // Terrain  -> DXD 地形点
                case 1: return 2;  // Geology  -> DZD 地质点
                case 2: return 1;  // Adit     -> PMD 平峒点
                case 3: return 3;  // Invalid  -> INO 无效点
                case 4: return 4;  // Borehole -> ZKD 钻孔点
                default: return 3; // 未知值保守当作无效点
            }
        }

        public static int FromVba(int vbaClass)
        {
            switch (vbaClass)
            {
                case 0: return 0;  // DXD -> Terrain
                case 1: return 2;  // PMD -> Adit
                case 2: return 1;  // DZD -> Geology
                case 3: return 3;  // INO -> Invalid
                case 4: return 4;  // ZKD -> Borehole
                default: return 3;
            }
        }

        public static bool IsKnownCore(int pointClass) { return pointClass >= 0 && pointClass <= 4; }
        public static bool IsKnownVba(int vbaClass) { return vbaClass >= 0 && vbaClass <= 4; }

        /// <summary>双向映射必须自洽，用于确定性回归，不依赖 AutoCAD 运行时。</summary>
        public static bool RoundTripOk()
        {
            for (int i = 0; i <= 4; i++)
            {
                if (FromVba(ToVba(i)) != i) return false;
                if (ToVba(FromVba(i)) != i) return false;
            }
            return true;
        }
    }

    /// <summary>引擎状态与按钮防重入规则，界面只消费这些确定性结果。</summary>
    public static class QpEngineRules
    {
        public const string EngineName = "QP 定稿链";

        public static bool CanStart(bool busy, bool hasDocument)
        {
            return !busy && hasDocument;
        }

        public static string Describe(bool hasData, int pointCount, double minElev, double maxElev)
        {
            if (!hasData || pointCount <= 0) return EngineName + " | 无数据";
            if (!UiInteractionRules.IsFinite(minElev) || !UiInteractionRules.IsFinite(maxElev)) return EngineName + " | 高程无效";
            return EngineName + " | " + pointCount + " 点 | " +
                   minElev.ToString("F2", CultureInfo.InvariantCulture) + "~" +
                   maxElev.ToString("F2", CultureInfo.InvariantCulture);
        }

        public static string ValidatePointCount(int count)
        {
            if (count < 0) return "交点数异常";
            if (count < 2) return "有效交点不足 2 个，无法生成剖面";
            return "";
        }
    }
}
