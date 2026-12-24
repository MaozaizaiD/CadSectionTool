using System;
using System.Collections.Generic;
using System.Globalization;

namespace CadSectionTool.Core
{
    /// <summary>
    /// V3.18.0 · 真机反馈六项修复共用的 CAD-free 规则层。
    ///
    /// 覆盖四组确定性判定：
    ///   ① 参数速调：三个比例的正整数校验、标尺上下界解析、有效高程范围（排除 0 值点）；
    ///   ② 图名注记：下划线落点、标题宽度估算、剖面编号左右端文案；
    ///   ③ 预览窗：四种 0 高程模式的横幅文案、标注车道避让、两行状态栏；
    ///   ④ 界面：固定尺寸 Label 的文字容量判定（用于「全面核查所有界面」的确定性断言）。
    ///
    /// 本文件不引用 AutoCAD / WinForms / System.Drawing，可直接链接进三套工程与单测。
    /// </summary>
    public static class QuickTuningPolicy
    {
        public const int MinScale = 1;
        public const int MaxScale = 1000000;

        /// <summary>比例输入框提示文案：本轮起可直接改值，不再要求跳「更多设置」。</summary>
        public const string ScaleHint = "比例可直接改，回车或移开焦点即保存";

        /// <summary>正整数比例；拒绝空、小数、负数、越界与 int 溢出。</summary>
        public static bool TryParseScale(string text, out int value, out string error)
        {
            value = 0;
            error = "";
            if (string.IsNullOrWhiteSpace(text))
            {
                error = "数值为空";
                return false;
            }
            double parsed;
            if (!double.TryParse(text.Trim(), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out parsed) ||
                double.IsNaN(parsed) || double.IsInfinity(parsed))
            {
                error = "数值格式无效";
                return false;
            }
            if (parsed != Math.Floor(parsed))
            {
                error = "比例必须是整数";
                return false;
            }
            if (parsed < MinScale || parsed > MaxScale)
            {
                error = "比例必须在 " + MinScale.ToString(CultureInfo.InvariantCulture) +
                        "~" + MaxScale.ToString(CultureInfo.InvariantCulture) + " 之间";
                return false;
            }
            value = (int)parsed;
            return true;
        }

        /// <summary>按比例尺格式化回显，避免用户输入 "01000" 后界面与设置不同步。</summary>
        public static string ScaleText(int value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>有效高程范围：只统计有真实高程值且不是 0 值占位点的点。</summary>
        public static ElevationRangeResult EffectiveRange(double[] elevations, bool[] hasValues)
        {
            ElevationRangeResult r = new ElevationRangeResult();
            if (elevations == null) return r;
            int n = Math.Min(elevations.Length, hasValues == null ? elevations.Length : hasValues.Length);
            double lo = double.MaxValue;
            double hi = double.MinValue;
            int count = 0;
            for (int i = 0; i < n; i++)
            {
                bool has = hasValues == null || hasValues[i];
                double v = elevations[i];
                if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                // 与出图链同一口径：无高程值占位点、以及数值 0 的占位点都不算有效高程。
                if (ZeroElevationProfile.IsZeroValue(v, has)) continue;
                if (v < lo) lo = v;
                if (v > hi) hi = v;
                count++;
            }
            if (count == 0) return r;
            r.Min = lo;
            r.Max = hi;
            r.Count = count;
            r.Valid = true;
            return r;
        }

        /// <summary>面板里的只读回显文字；无有效数据时给出明确提示而不是 "0 ~ 0"。</summary>
        public static string RangeText(double min, double max, bool valid, int digits)
        {
            if (!valid) return "有效高程：暂无数据";
            int d = digits < 0 ? 0 : (digits > 4 ? 4 : digits);
            string fmt = "F" + d.ToString(CultureInfo.InvariantCulture);
            return "有效高程(排除0值) " + min.ToString(fmt, CultureInfo.InvariantCulture) +
                   " ~ " + max.ToString(fmt, CultureInfo.InvariantCulture) + " m";
        }

        /// <summary>
        /// 标尺上下界：两框全空等同自动；只填一侧视为输入未完成，返回错误但不拦截出图。
        ///
        /// V3.24.0 真机反馈修正：旧实现遇到自动勾选就直接返回未启用的结果，
        /// 把「选线后自动带出」勾选状态下的手填值全部丢弃，于是用户在面板里把标尺最高改成 650 也不影响出图，
        /// 与 V3.20.5「手输值仍即时生效」的既定口径自相矛盾。
        /// auto 的正确职责只有一个：控制 PrefillRulerRange 是否自动把建议值写进输入框，
        /// 不应决定输入框里的合法数值是否参与出图。参数保留以兼容既有调用方。
        /// </summary>
        public static RulerOverride ParseRuler(string minText, string maxText, bool auto)
        {
            RulerOverride r = new RulerOverride();
            string a = (minText ?? "").Trim();
            string b = (maxText ?? "").Trim();
            if (a.Length == 0 && b.Length == 0) return r;
            if (a.Length == 0 || b.Length == 0)
            {
                r.Error = "标尺最低值与最高值需同时填写，或都留空使用自动范围";
                return r;
            }
            double lo, hi;
            if (!TryFinite(a, out lo) || !TryFinite(b, out hi))
            {
                r.Error = "标尺上下界必须是有限数值";
                return r;
            }
            if (hi <= lo)
            {
                r.Error = "标尺最高值必须大于最低值";
                return r;
            }
            if (hi - lo > 1000000.0)
            {
                r.Error = "标尺跨度过大（上限 1000000 m）";
                return r;
            }
            r.Enabled = true;
            r.Min = lo;
            r.Max = hi;
            return r;
        }

        /// <summary>手工上下界生成完整标尺结果；刻度序列与自动模式同一套规则，绝不外扩越界。</summary>
        public static RulerRangeResult BuildRuler(double min, double max, double preferredTick)
        {
            RulerRangeResult r = new RulerRangeResult();
            r.Ticks = new double[0];
            r.IntervalText = "";
            r.UsedFallback = false;
            double tick = RulerRange.NormalizeTick(preferredTick);
            r.Tick = tick;
            if (double.IsNaN(min) || double.IsNaN(max) ||
                double.IsInfinity(min) || double.IsInfinity(max) || max <= min) return r;
            r.Ell = min;
            r.Emt = max;
            int lo = (int)Math.Ceiling(min / tick - 1e-9);
            int hi = (int)Math.Floor(max / tick + 1e-9);
            if (hi < lo) hi = lo - 1;
            const int MaxTicks = 10000;
            if (hi - lo + 1 > MaxTicks) return r;
            List<double> ticks = new List<double>();
            for (int i = lo; i <= hi; i++) ticks.Add(i * tick);
            r.Ticks = ticks.ToArray();
            r.ValidPointCount = ticks.Count;
            r.IntervalText = min.ToString("0.######", CultureInfo.InvariantCulture) + "~" +
                             max.ToString("0.######", CultureInfo.InvariantCulture);
            r.Valid = true;
            return r;
        }

        private static bool TryFinite(string text, out double value)
        {
            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                   && !double.IsNaN(value) && !double.IsInfinity(value);
        }

        /// <summary>
        /// V3.19.0：按本次选线的有效高程算出「当前出图实际使用的标尺上下界」。
        /// 与定稿链 RulerRange.Resolve 同源，用于每次采集后预填参数速调两个输入框，
        /// 用户看到的就是这次坡面标尺的真实范围，觉得不合适可直接改。
        /// 返回 [Ell, Emt]；无有效数据返回空数组。
        /// </summary>
        public static double[] SuggestRulerBounds(double[] elevations,
            double tickY, bool autoTickInterval)
        {
            if (elevations == null || elevations.Length == 0) return new double[0];
            RulerRangeResult r = RulerRange.Resolve(elevations, tickY, autoTickInterval);
            if (r == null || !r.Valid || r.Emt <= r.Ell) return new double[0];
            return new double[] { r.Ell, r.Emt };
        }

        /// <summary>标尺上下界写入输入框的文本：固定不变区域设置，去掉无意义的小数尾零。</summary>
        public static string RulerBoundText(double value)
        {
            return value.ToString("0.#", CultureInfo.InvariantCulture);
        }
    }

    /// <summary>有效高程统计结果。</summary>
    public sealed class ElevationRangeResult
    {
        public double Min { get; set; }
        public double Max { get; set; }
        public int Count { get; set; }
        public bool Valid { get; set; }
    }

    /// <summary>标尺手工上下界解析结果；Enabled=false 表示仍走自动区间。</summary>
    public sealed class RulerOverride
    {
        public bool Enabled { get; set; }
        public double Min { get; set; }
        public double Max { get; set; }
        public string Error { get; set; }

        public RulerOverride()
        {
            Error = "";
        }
    }

    /// <summary>
    /// 图名注记的几何规则。真机截图里下划线穿过「××××项目A-A′」下半部，
    /// 根因是成图器用 TextVerticalMid：文字以 Position 为垂直中点，下划线却按
    /// 「基线下方 0.35 字高」放，等于落在文字盒内。本类给成图器唯一正确落点。
    /// </summary>
    public static class AnnotationTuning
    {
        /// <summary>下划线与文字下缘的净距，按字高倍数。</summary>
        public const double UnderlineGapFactor = 0.30;

        /// <summary>文字垂直居中时，下缘 = Title.Y - 字高/2；再往下留净距。</summary>
        public static double UnderlineY(double titleY, double titleHeight, double scaleHeight)
        {
            double th = titleHeight > 0 ? titleHeight : 1.0;
            return titleY - 0.5 * th - UnderlineGapFactor * th;
        }

        /// <summary>预设 0 中图名相对下一行注记的抬升量，给下划线留出不被压住的空间。</summary>
        public static double TitleLiftFactor = 1.10;

        /// <summary>按全角/半角估算标题宽度：中文与 × ′ 按一个字高，ASCII 按 0.58 字高。</summary>
        public static double TitleWidth(string title, double titleHeight)
        {
            double th = titleHeight > 0 ? titleHeight : 1.0;
            string s = title ?? "";
            double w = 0.0;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                w += (c > 0x2E80 || c == '×' || c == '′') ? th : 0.58 * th;
            }
            return Math.Max(th, w);
        }

        /// <summary>V3.19.0：图名下划线为「上细下粗」双线，两线共用同一左右端点。</summary>
        public const double UnderlineFineGapFactor = 0.24;

        /// <summary>粗线宽度（按字高倍数，写成 Polyline.ConstantWidth，模型空间直接可见）。</summary>
        public const double UnderlineThickWidthFactor = 0.16;

        /// <summary>粗线落点：在细线下方，间距按字高倍数。</summary>
        public static double ThickUnderlineY(double fineY, double titleHeight)
        {
            double th = titleHeight > 0 ? titleHeight : 1.0;
            return fineY - UnderlineFineGapFactor * th;
        }

        /// <summary>粗线几何宽度。</summary>
        public static double ThickUnderlineWidth(double titleHeight)
        {
            double th = titleHeight > 0 ? titleHeight : 1.0;
            return UnderlineThickWidthFactor * th;
        }

        /// <summary>
        /// 用 DBText 实测宽度重算下划线端点，使线长与字体长度逐位一致。
        /// align: 0=居中 1=左对齐 2=右对齐；anchorX 为文字对齐基点；
        /// measuredWidth 为实测宽度，非正数时退回估算宽度。
        /// </summary>
        public static double[] UnderlineEnds(double anchorX, int align,
            double measuredWidth, double fallbackWidth)
        {
            double w = measuredWidth > 0 ? measuredWidth
                       : (fallbackWidth > 0 ? fallbackWidth : 1.0);
            if (align == 1) return new double[] { anchorX, anchorX + w };
            if (align == 2) return new double[] { anchorX - w, anchorX };
            return new double[] { anchorX - w / 2.0, anchorX + w / 2.0 };
        }

        /// <summary>左端编号原样（去掉用户可能自带的撇），右端补一个撇号且不重复。</summary>
        public static string EndNumber(string number, bool rightEnd)
        {
            string s = (number ?? "").Trim();
            if (s.Length == 0) return "";
            bool hasPrime = s.EndsWith("′", StringComparison.Ordinal) ||
                            s.EndsWith("'", StringComparison.Ordinal) ||
                            s.EndsWith("`", StringComparison.Ordinal);
            if (!rightEnd)
                return hasPrime ? s.Substring(0, s.Length - 1).TrimEnd() : s;
            return hasPrime ? s : s + "′";
        }

        /// <summary>两端「高程/m」轴标题相对图框顶的抬升量；与 DrawElevationLabels 同源。</summary>
        public const double AxisTitleLift = 5.0;

        /// <summary>编号向图框内收进的距离：左 A 更靠右、右 A′ 更靠左，与轴标题隔框线相望。</summary>
        public const double EndNumberInset = 1.5;

        /// <summary>
        /// V3.20.6 真机反馈：剖面编号与两端「高程/m」必须在同一水平直线上。
        /// 旧实现把编号放到轴标题上方（topY + clearance + 0.5sh），本轮改为轴标题同一 Y。
        /// clearance / scaleHeight 参数保留以兼容既有调用点与静态接线审计，不再参与计算。
        /// </summary>
        public static double EndNumberY(double frameTopY, double clearance, double scaleHeight)
        {
            return frameTopY + AxisTitleLift;
        }

        /// <summary>左端编号在左高程的右侧、右端编号在右高程的左侧。</summary>
        public static double EndNumberX(double frameEdgeX, bool rightEnd)
        {
            return rightEnd ? frameEdgeX - EndNumberInset : frameEdgeX + EndNumberInset;
        }
    }

    /// <summary>预览窗四种 0 高程模式的可辨识呈现规则。</summary>
    public static class PreviewTuning
    {
        public const int LegendPanelWidth = 178;
        public const int BannerHeight = 34;
        // V3.20.2：标注车道最小横向间距必须 ≥ 实际标签宽度（"0值 0.00" 在 8pt 下约 42px），
        // 否则同一车道内相邻标签横向重叠；旧值 34 正是中部 0 值标签层层压盖的根因。
        public const double LabelMinGap = 54.0;
        // 密集簇可能需要较多车道纵向错开，旧值 5 会让第 6+ 个点全挤进末车道再次重叠。
        public const int MaxLabelLanes = 14;
        /// <summary>
        /// 绘图区右边界到右侧独立面板之间还有 margin + 间距可用。旧实现只要标签越过
        /// drawRect.Right 就向左翻折，密集尾簇翻折后会压到左侧相邻标签上（真机截图可见）。
        /// 允许标签向右多占这段空隙，只有仍放不下才翻折。
        /// </summary>
        public const int LabelRightSlack = 48;

        /// <summary>四种模式的横幅文案；每一条都写出 0 值点的实际去向，切换后不再「看不出变化」。</summary>
        public static string BannerText(int mode)
        {
            switch (ZeroElevationPreview.NormalizeMode(mode))
            {
                case ZeroElevationPreview.ModeIgnore:
                    return "① 忽略：0 值点不绘制、不标注（只在计数里体现）";
                case ZeroElevationPreview.ModeAllGeology:
                    return "② 全部作为地质点 DZ：绿色引线 + dz 编号，不进折线";
                case ZeroElevationPreview.ModeAllTerrain:
                    return "③ 全部作为地形点：0 值点按保留的原高程 0 真实纳入地形折线（橙色标原值）";
                case ZeroElevationPreview.ModeAllAdit:
                    return "④ 全部作为平峒点 PM：紫色虚线方块 + pm 编号，不进折线";
                default:
                    return "0 值点去向未定义";
            }
        }

        /// <summary>模式强调色键；UI 层映射到画笔，纯函数层不引用 System.Drawing。</summary>
        public static string ModeColorKey(int mode)
        {
            switch (ZeroElevationPreview.NormalizeMode(mode))
            {
                case ZeroElevationPreview.ModeIgnore: return "gray";
                case ZeroElevationPreview.ModeAllGeology: return "green";
                case ZeroElevationPreview.ModeAllTerrain: return "orange";
                case ZeroElevationPreview.ModeAllAdit: return "purple";
                default: return "black";
            }
        }

        /// <summary>图例固定行文案；顺序与绘制行一一对应，避免各行互相压盖。</summary>
        public static string[] LegendRows()
        {
            return new string[]
            {
                "地形线（蓝）",
                "地形点（红）",
                "地质点 dz（绿）",
                "平峒点 pm（紫）",
                "0值·保留数值（橙）"
            };
        }

        /// <summary>
        /// 标注车道分配：按里程从左到右，给每个标注挑一条「上一个标注已离开 minGap」的车道。
        /// 返回与输入等长的车道号；同车道内任意两点横向距离不小于 minGap。
        /// </summary>
        public static int[] LabelLanes(double[] xs, double minGap, int laneCount)
        {
            if (xs == null) return new int[0];
            int n = xs.Length;
            int[] lanes = new int[n];
            int count = laneCount < 1 ? QuickTuningPolicy.MinScale : laneCount;
            if (count > MaxLabelLanes) count = MaxLabelLanes;
            double gap = minGap <= 0 ? LabelMinGap : minGap;
            double[] lastX = new double[count];
            for (int i = 0; i < count; i++) lastX[i] = double.NegativeInfinity;
            int[] order = new int[n];
            for (int i = 0; i < n; i++) order[i] = i;
            Array.Sort(order, delegate (int a, int b) { return xs[a].CompareTo(xs[b]); });
            for (int k = 0; k < n; k++)
            {
                int idx = order[k];
                int chosen = -1;
                for (int lane = 0; lane < count; lane++)
                {
                    if (double.IsNegativeInfinity(lastX[lane]) || xs[idx] - lastX[lane] >= gap)
                    {
                        chosen = lane;
                        break;
                    }
                }
                if (chosen < 0)
                {
                    // 所有车道都还太近：选 lastX 最大（离当前点最远）的车道，把重叠降到最低，
                    // 绝不再像旧实现那样全部塞进最后一条车道导致纵向也叠在一起。
                    double best = double.NegativeInfinity;
                    for (int lane = 0; lane < count; lane++)
                    {
                        if (lastX[lane] > best) { best = lastX[lane]; chosen = lane; }
                    }
                }
                lastX[chosen] = xs[idx];
                lanes[idx] = chosen;
            }
            return lanes;
        }

        /// <summary>底部两行状态栏：第一行模式与去向计数，第二行几何说明，避免单行被省略号吃掉。
        /// 地形模式（AllTerrain）下 0 值点按保留原值 0 真实入折线，第二行据实说明。</summary>
        public static string[] StatusLines(string modeText, string rangeText, string countsText, int mode)
        {
            string geoLine;
            if (ZeroElevationPreview.NormalizeMode(mode) == ZeroElevationPreview.ModeAllTerrain)
                geoLine = "地形模式：0 值点按保留原值 0 真实入折线（橙色标注落在真实高程）；其余模式 0 值点不进折线。";
            else
                geoLine = "折线只含有真实高程值的点，其余三模式只改变 0 值点的标注去向，不改变折线几何。";
            return new string[]
            {
                (modeText ?? "") + " ｜ " + (rangeText ?? "") + " ｜ " + (countsText ?? ""),
                geoLine
            };
        }
    }

    /// <summary>
    /// 全库「文字遮挡」确定性核查规则：固定尺寸 Label 的容量按全角字宽与行高估算，
    /// 单测对每条说明文案逐项断言，杜绝「看着正常、高 DPI 折行就被裁」。
    /// </summary>
    public static class LabelFitPolicy
    {
        public const double DefaultCharWidth = 12.0;
        public const double DefaultLineHeight = 17.0;

        public static int Lines(string text, int widthPx, int explicitBreaks,
            double charWidthPx, double lineHeightPx)
        {
            if (string.IsNullOrEmpty(text)) return 1;
            double cw = charWidthPx <= 0 ? DefaultCharWidth : charWidthPx;
            int perLine = (int)Math.Max(1.0, Math.Floor(widthPx / cw));
            string[] parts = text.Split('\n');
            int total = 0;
            for (int i = 0; i < parts.Length; i++)
                total += Math.Max(1, (int)Math.Ceiling((double)parts[i].Length / perLine));
            return total + (explicitBreaks > 0 ? 0 : 0);
        }

        public static bool Fits(string text, int widthPx, int heightPx,
            double charWidthPx, double lineHeightPx)
        {
            double lh = lineHeightPx <= 0 ? DefaultLineHeight : lineHeightPx;
            int need = Lines(text, widthPx, 0, charWidthPx, lh);
            return need * lh <= heightPx + 0.5 * lh;
        }

        /// <summary>说明 Label 统一预留 1.5 倍行高余量；用于 UI 布局常量断言。</summary>
        public static int SafeHeight(int lines, double lineHeightPx)
        {
            double lh = lineHeightPx <= 0 ? DefaultLineHeight : lineHeightPx;
            return (int)Math.Ceiling(lines * lh + 0.5 * lh);
        }
    }

    /// <summary>
    /// V3.19.0：可停靠工作台的紧凑布局确定性规则。
    /// 真机截图显示只靠 Anchor 在 PaletteSet 被拉高 / 拉宽时并不生效，
    /// 右侧与底部会留出大片空白；改由窗体 Resize 时按本类显式重算。
    /// </summary>
    public static class UiLayoutPolicy
    {
        // V3.20.6 真机反馈「数据预览和日志太小、底部一大片空白」：
        // 停靠面板被拉高后，固定分组 + 日志封顶使剩余净高无人接管。
        // 现由 PanelLayoutEngine.ResolveElastic 把剩余净高分给表格与日志，底部空白归零。
        // V3.20.7 出厂基准按用户真机选定：表格 70px（表头 + 2 行下限）、日志 56px、
        // 多余净高分给表格 20%（其余给日志）。默认窗体净高仍为 762，弹性分配后
        // 默认态表格 3 行 / 日志 7 行；面板被拉高时两块继续同步增长。
        public const int DefaultClientWidth = 420;
        public const int DefaultClientHeight = 814;
        public const int MinClientWidth = 400;
        public const int MinClientHeight = 810;
        public const int GroupInset = 6;
        // 默认弹性布局下 grpLog 的 Top，供 InitializeComponent 首帧定位（避免旧坐标闪一下）。
        public const int LogTop = 632;
        public const int MinLogHeight = 56;
        public const int MaxLogHeight = 400;
        public const int StatusStripHeight = 22;

        /// <summary>V3.60.0 · 主工作台弹性区固定基准（原「界面布局」页三项已移除）。</summary>
        public const int DefaultGridHeight = 70;
        public const int DefaultLogHeight = 56;
        public const int DefaultGridShare = 20;

        /// <summary>六个分组统一宽度：客户区宽度减左右各 GroupInset 留白。</summary>
        public static int GroupWidth(int clientWidth)
        {
            int w = clientWidth - 2 * GroupInset;
            return w < 300 ? 300 : w;
        }

        /// <summary>
        /// V3.20.5 旧口径（按 logTop 夹到封顶值），产品已改用 ResolveElastic。
        /// 保留供回归单测比对；logTop 参数仅为兼容旧调用签名。
        /// </summary>
        public static int LogHeight(int clientHeight, int logTop, int statusHeight)
        {
            int e = CadSectionTool.Core.PanelLayoutEngine.ResolveElastic(
                clientHeight, statusHeight, DefaultGridHeight, DefaultLogHeight, DefaultGridShare).LogGroupHeight;
            if (e < MinLogHeight) return MinLogHeight;
            if (e > MaxLogHeight) return MaxLogHeight;
            return e;
        }
    }

    /// <summary>CAD-free 尺寸值，避免纯函数层引用 System.Drawing。</summary>
    public struct UiSize
    {
        public int Width;
        public int Height;
        public UiSize(int width, int height) { Width = width; Height = height; }
    }

    /// <summary>
    /// V3.20.4 真机反馈「『更多设置』后的窗口占比太大」：原设置窗固定 760×640，
    /// 但默认的「比例尺」页只有 3 个输入框 + 1 行提示，下面约 400px 全是空白。
    /// 本策略按「当前页签实际内容外接框」给出该页需要的 TabControl 尺寸与窗体客户区尺寸，
    /// 切页时窗体随内容伸缩；内容最多的页仍保证不被裁切。纯函数，可直接进单测。
    /// </summary>
    public static class SettingsWindowPolicy
    {
        // V3.58.0 起下限 670；V3.60.0 移除「界面布局」页后剩 7 个页签，
        // 沿用 670 保证任意页签下 7 个标题完整可读、无滚动箭头，仍小于原固定 760 宽。
        public const int MinTabWidth = 670;
        public const int MinTabHeight = 210;
        // V3.28.1 全界面真实窗体渲染实测：AutoScaleMode.Font 之后控件按字体放大约 1.166 倍，
        // 设计时 700px 宽的多行说明会变成 817px、设计时 400px 高的说明会落到 567px。
        // 旧上限 740/600 把「显示样式」的说明框右侧与「扫描配置」的零高程回退说明底部裁掉。
        // 上限改为按运行时真实外接框给足，内容少的页仍由自适应收缩，不会一律撑大。
        public const int MaxTabWidth = 880;
        public const int MaxTabHeight = 720;
        public const int ContentPadding = 22;
        public const int TabStripHeight = 26;
        public const int WindowMargin = 10;
        public const int ButtonGap = 10;
        public const int ButtonHeight = 28;
        /// <summary>Dock=Fill 的分组（采集参数页）不参与外接框测量，给一个可读的最小内容框。</summary>
        public const int FilledPageMinRight = 500;
        public const int FilledPageMinBottom = 300;

        public static UiSize PreferredTabSize(int contentRight, int contentBottom, bool hasFilledChild)
        {
            int right = contentRight;
            int bottom = contentBottom;
            if (hasFilledChild)
            {
                if (right < FilledPageMinRight) right = FilledPageMinRight;
                if (bottom < FilledPageMinBottom) bottom = FilledPageMinBottom;
            }
            int w = right + ContentPadding;
            int h = bottom + ContentPadding + TabStripHeight;
            if (w < MinTabWidth) w = MinTabWidth;
            if (h < MinTabHeight) h = MinTabHeight;
            if (w > MaxTabWidth) w = MaxTabWidth;
            if (h > MaxTabHeight) h = MaxTabHeight;
            return new UiSize(w, h);
        }

        /// <summary>TabControl 在 (10,10)，按钮行在其下方 10px，底部再留 10px。</summary>
        public static UiSize ClientSizeFor(UiSize tabSize)
        {
            return ClientSizeFor(tabSize, ButtonHeight);
        }

        /// <summary>
        /// V3.28.1：设置窗启用 AutoScaleMode.Font 后，按钮实际高度会大于设计基准 28px
        /// （本机全界面渲染实测 40px）。客户区必须按运行时真实按钮高计算，
        /// 否则每个页签的「确定 / 取消」都会越出客户区约 6~12px 被裁。
        /// </summary>
        public static UiSize ClientSizeFor(UiSize tabSize, int actualButtonHeight)
        {
            int bh = actualButtonHeight > 0 ? actualButtonHeight : ButtonHeight;
            return new UiSize(
                tabSize.Width + 2 * WindowMargin,
                tabSize.Height + WindowMargin + ButtonGap + bh + WindowMargin);
        }
    }

}
