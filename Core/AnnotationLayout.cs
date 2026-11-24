using System;
using System.Collections.Generic;

namespace CadSectionTool.Core
{
    /// <summary>文字水平对齐；成图器映射为 TextHorizontalMode，纯函数层不引用 AutoCAD。</summary>
    public enum AnnotationAlign
    {
        Center = 0,
        Left = 1,
        Right = 2
    }

    /// <summary>
    /// V3.16.1 出厂文案：用户指定的默认图名模板与高程系统。
    /// 集中成 CAD-free 常量，模型层、设置窗显示、成图器回落、单测断言共用同一份，
    /// 避免「设置窗显示一套、出图写另一套」。
    /// </summary>
    public static class AnnotationDefaults
    {
        /// <summary>默认图名模板。含 U+00D7 × 与 U+2032 ′，真机需确认文字样式支持。</summary>
        public const string ChartTitle = "××××项目A-A′工程地质剖面图";
        /// <summary>默认高程基准（SL 73.3-2013 3.0.8 要求剖面图标示高程系统）。</summary>
        public const string ElevationDatum = "1985国家高程基准";

        /// <summary>
        /// V3.16.2：历史占位图名。用户旧 settings.json 里可能存着这些值，
        /// 它们都不是真实项目名，却因为「非空」把出厂模板挡在门外，
        /// 导致真机截图里「图名文字」仍显示 CS 而不是用户指定的模板。
        /// 空串、大小写不敏感的 CS、出厂标题「地形剖面图」一律视为「未填写」。
        /// </summary>
        public static bool IsLegacyTitle(string title)
        {
            string t = (title ?? "").Trim();
            if (t.Length == 0) return true;
            if (string.Equals(t, "CS", StringComparison.OrdinalIgnoreCase)) return true;
            if (t == UiOptionCoverage.FactoryTitle) return true;
            return false;
        }

        /// <summary>
        /// 有效图名：用户自定义 > 用户在「显示样式」页改过的默认标题 > 出厂模板。
        /// 出厂 DefaultTitle 恰为 FactoryTitle（地形剖面图）时视为「未自定义」，
        /// 不让它挡住新模板；用户真改过该字段则仍然优先，旧控件不变成死选项。
        /// V3.16.2：历史占位值（含 CS）先判为未填写，再走同一条回落链。
        /// </summary>
        public static string EffectiveTitle(string title, string defaultTitle)
        {
            string t = (title ?? "").Trim();
            if (!IsLegacyTitle(t)) return t;
            string d = (defaultTitle ?? "").Trim();
            if (d.Length > 0 && d != UiOptionCoverage.FactoryTitle &&
                !string.Equals(d, "CS", StringComparison.OrdinalIgnoreCase)) return d;
            return ChartTitle;
        }

        /// <summary>配置读取时的图名迁移：把历史占位值一次性写回出厂模板。</summary>
        public static string NormalizeChartTitle(string title)
        {
            return EffectiveTitle(title, "");
        }

        /// <summary>有效高程系统：留空即回落到出厂基准，保证图上始终有高程系统注记。</summary>
        public static string EffectiveDatum(string datum)
        {
            string v = (datum ?? "").Trim();
            return v.Length > 0 ? v : ElevationDatum;
        }
    }

    /// <summary>
    /// V3.16.0 · 图名与比例尺注记的唯一配置对象（CAD-free 纯数据）。
    ///
    /// 用户口径：注记布局本身是一个勾选项目，出厂默认不勾选（Enabled=false）；
    /// 勾选后默认预设 0（勘测图 / 工程地质剖面式），四套行业预设全部可切换。
    /// QpProfileOptions.FromSettings 负责把 ProfileStyleSettings 映射到这里。
    /// </summary>
    public sealed class AnnotationConfig
    {
        /// <summary>总勾选：false 时成图器零新增实体，图面与 V3.15.1 逐位一致。</summary>
        public bool Enabled { get; set; }
        /// <summary>V3.20.5：高程系统单独勾选，出厂默认 false；未勾选时 HasDatum 为 false。</summary>
        public bool DatumEnabled { get; set; }
        /// <summary>0 勘测图 / 1 岩土图例 / 2 建筑统一 / 3 挂图 / 9 自定义。</summary>
        public int Preset { get; set; }
        /// <summary>图名文字；为空时回落 DefaultTitle，仍为空时用「地形剖面图」。</summary>
        public string Title { get; set; }
        public string DefaultTitle { get; set; }
        /// <summary>图名字高（图纸毫米），走 G1 序列 2.5/3.5/5/7/10/14/20。</summary>
        public double TitleHeightMm { get; set; }
        /// <summary>比例注记比图名小 1 号或 2 号。</summary>
        public int HeightStep { get; set; }
        public bool Underline { get; set; }
        /// <summary>剖面编号（G6 6.2.6），空则不绘制。</summary>
        public string ProfileNumber { get; set; }
        /// <summary>高程系统名称（G3 3.0.8），空则不绘制。</summary>
        public string ElevationDatum { get; set; }
        /// <summary>0 数字文字 / 1 文字＋水平图解尺 / 2 文字＋横垂双图解尺。</summary>
        public int ScaleSpecStyle { get; set; }
        /// <summary>0 紧凑 1:1000 / 1 分组 1:1 000。</summary>
        public int NumberFormat { get; set; }
        public bool ForceSeparate { get; set; }
        public bool ShowExaggeration { get; set; }
        public bool StabilitySection { get; set; }
        /// <summary>注记图层；空则复用 TextLayer 同源规则。</summary>
        public string ScaleSpecLayer { get; set; }
        /// <summary>仅预设 9 生效：0 上方 / 1 下方 / 2 左上 / 3 右上。</summary>
        public int TitlePosition { get; set; }
        /// <summary>仅预设 9 生效：0 图名下 / 1 图廓外下 / 2 图名左 / 3 图名右。</summary>
        public int ScaleSpecPosition { get; set; }
        public int HorizontalDenominator { get; set; }
        public int VerticalDenominator { get; set; }

        public AnnotationConfig()
        {
            Enabled = false;
            DatumEnabled = false;
            Preset = 0;
            Title = "";
            DefaultTitle = "";
            TitleHeightMm = 5.0;
            HeightStep = 1;
            Underline = false;
            ProfileNumber = "";
            ElevationDatum = "";
            ScaleSpecStyle = 0;
            NumberFormat = 0;
            ForceSeparate = false;
            ShowExaggeration = true;
            StabilitySection = false;
            ScaleSpecLayer = "";
            TitlePosition = 0;
            ScaleSpecPosition = 0;
            HorizontalDenominator = 1000;
            VerticalDenominator = 1000;
        }

        /// <summary>生成规范化副本：非法值一律回落到出厂默认，绝不把 NaN 写进图面坐标。</summary>
        public AnnotationConfig Normalized()
        {
            AnnotationConfig c = (AnnotationConfig)MemberwiseClone();
            if (!AnnotationLayout.IsValidPreset(c.Preset)) c.Preset = 0;
            if (c.TitleHeightMm <= 0 || double.IsNaN(c.TitleHeightMm) || double.IsInfinity(c.TitleHeightMm))
                c.TitleHeightMm = 5.0;
            if (c.HeightStep < 1 || c.HeightStep > 2) c.HeightStep = 1;
            if (c.ScaleSpecStyle < 0 || c.ScaleSpecStyle > 2) c.ScaleSpecStyle = 0;
            if (c.NumberFormat != 1) c.NumberFormat = 0;
            if (c.TitlePosition < 0 || c.TitlePosition > 3) c.TitlePosition = 0;
            if (c.ScaleSpecPosition < 0 || c.ScaleSpecPosition > 3) c.ScaleSpecPosition = 0;
            if (!ScaleSpec.ValidDenominator(c.HorizontalDenominator)) c.HorizontalDenominator = 1000;
            if (!ScaleSpec.ValidDenominator(c.VerticalDenominator)) c.VerticalDenominator = 1000;
            c.Title = c.Title ?? "";
            c.DefaultTitle = c.DefaultTitle ?? "";
            c.ProfileNumber = c.ProfileNumber ?? "";
            c.ScaleSpecLayer = c.ScaleSpecLayer ?? "";
            // V3.20.5：高程系统改为可勾选项目、出厂默认不勾选。
            // 未勾选时把文字置空，HasDatum=false，成图器不再绘制该注记；
            // 勾选后才回落到出厂基准，保证勾选时不会因空值缺失高程系统。
            c.ElevationDatum = c.DatumEnabled
                ? AnnotationDefaults.EffectiveDatum(c.ElevationDatum)
                : "";
            return c;
        }

        /// <summary>勾选后必有可见图名：自定义文字 -> 用户改过的默认标题 -> 出厂模板。</summary>
        public string TitleText()
        {
            return AnnotationDefaults.EffectiveTitle(Title, DefaultTitle);
        }

        public bool HasProfileNumber { get { return (ProfileNumber ?? "").Trim().Length > 0; } }
        public bool HasDatum { get { return (ElevationDatum ?? "").Trim().Length > 0; } }
    }

    /// <summary>图框几何（图面单位）。TopY 是标尺顶，BottomY 是底轴。</summary>
    public sealed class AnnotationFrame
    {
        public double LeftX { get; set; }
        public double RightX { get; set; }
        public double BottomY { get; set; }
        public double TopY { get; set; }
        public double CenterX { get { return (LeftX + RightX) / 2.0; } }
        public double Width { get { return RightX - LeftX; } }
        public double Height { get { return TopY - BottomY; } }

        public bool Valid
        {
            get
            {
                return !double.IsNaN(LeftX) && !double.IsNaN(RightX) &&
                       !double.IsNaN(BottomY) && !double.IsNaN(TopY) &&
                       !double.IsInfinity(LeftX) && !double.IsInfinity(RightX) &&
                       !double.IsInfinity(BottomY) && !double.IsInfinity(TopY) &&
                       RightX > LeftX && TopY > BottomY;
            }
        }
    }

    /// <summary>单个注记的落点；Align 决定文字相对 X 的对齐方式。</summary>
    public sealed class AnnotationBox
    {
        public double X { get; set; }
        public double Y { get; set; }
        public double Height { get; set; }
        public AnnotationAlign Align { get; set; }
        public bool Visible { get; set; }

        public AnnotationBox()
        {
            Align = AnnotationAlign.Center;
        }
    }

    /// <summary>一次成图的完整布局结果；成图器只读它，不自行计算任何位置常量。</summary>
    public sealed class AnnotationLayoutResult
    {
        public AnnotationBox Title { get; set; }
        public AnnotationBox[] ScaleLines { get; set; }
        public AnnotationBox ProfileNumber { get; set; }
        /// <summary>V3.18.0：剖面编号右端 A′，与左端 A 成对出现在两端「高程/m」上方。</summary>
        public AnnotationBox ProfileNumberRight { get; set; }
        public AnnotationBox Datum { get; set; }
        public double BarLeftX { get; set; }
        public double BarBottomY { get; set; }
        public double BarTopY { get; set; }
        public double BarWidthMm { get; set; }
        public double BarHeightMm { get; set; }
        public bool BarVisible { get; set; }
        public bool BarBelowFrame { get; set; }
        public double TitleHeight { get; set; }
        public double ScaleHeight { get; set; }
        public double BaselineY { get; set; }
        public double MinClearance { get; set; }
        public double HorizontalGap { get; set; }
        public double TitleUnderlineLeftX { get; set; }
        public double TitleUnderlineRightX { get; set; }
        public double TitleUnderlineY { get; set; }
        /// <summary>V3.19.0：粗线落点（细线下方）与粗线几何宽度。</summary>
        public double TitleUnderlineThickY { get; set; }
        public double TitleUnderlineThickWidth { get; set; }
        public int Preset { get; set; }
        public bool Valid { get; set; }
        public string CombinedScaleText { get; set; }

        public AnnotationLayoutResult()
        {
            Title = new AnnotationBox();
            ScaleLines = new AnnotationBox[0];
            ProfileNumber = new AnnotationBox();
            ProfileNumberRight = new AnnotationBox();
            Datum = new AnnotationBox();
            BarWidthMm = ScaleBarGeometry.TotalLengthMm;
            BarHeightMm = ScaleBarGeometry.BarHeightMm;
            CombinedScaleText = "";
        }
    }

    /// <summary>
    /// V3.16.0 · 四套行业预设的布局纯函数（A.4 / B.4，方案 M1 核心）。
    ///
    /// 规范默认（预设 0）：图名在图面正上方居中，比例尺注记成组放在图名正下方，
    /// 不再拆到图框上下两端；左右之争交给预设 1（左）与预设 2（右）；
    /// 预设 3 是 GB/T 43214-2023 的挂图式，才把数字比例与图解尺放在图廓外正下方。
    /// 所有位置常量集中在这里，禁止散落进成图器。
    /// </summary>
    public static class AnnotationLayout
    {
        /// <summary>用户要求"4 个预设方案都做"：0/1/2/3 全部实际可切换。</summary>
        public static readonly int[] IndustryPresets = { 0, 1, 2, 3 };
        public static readonly int[] SupportedPresets = { 0, 1, 2, 3, 9 };
        public const int CustomPreset = 9;

        public static bool IsValidPreset(int preset)
        {
            return Array.IndexOf(SupportedPresets, preset) >= 0;
        }

        public static string PresetName(int preset)
        {
            switch (preset)
            {
                case 0: return "勘测图 / 工程地质剖面（图名上、比例尺图名下）";
                case 1: return "岩土勘察图例式（比例在图名左侧，基准线平齐）";
                case 2: return "建筑统一标准式（比例在图名右侧，基准线平齐）";
                case 3: return "挂图 / 国土空间规划式（图廓外上方图名、下方比例与图解尺）";
                case 9: return "自定义（按两个位置字段覆盖）";
                default: return "未知预设";
            }
        }

        /// <summary>预设 9 的位置字段映射回等价的行业标准预设。</summary>
        public static int ResolvePreset(AnnotationConfig cfg)
        {
            if (cfg == null || cfg.Preset != CustomPreset) return cfg == null ? 0 : cfg.Preset;
            switch (cfg.ScaleSpecPosition)
            {
                case 1: return 3;
                case 2: return 1;
                case 3: return 2;
                default: return 0;
            }
        }

        /// <summary>同行预设（1/2）把两行比例文字合并成一行，保证基准线取平且仍分列两个分母。</summary>
        public static string Combine(string[] lines)
        {
            if (lines == null || lines.Length == 0) return "";
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int i = 0; i < lines.Length; i++)
            {
                if (i > 0) sb.Append("  ");
                sb.Append(lines[i] ?? "");
            }
            return sb.ToString();
        }

        /// <summary>
        /// 计算注记组。frame 非法 / cfg 为空时返回 Valid=false，成图器据此零实体。
        /// hasGraphicalBar 由 ScaleSpecStyle 决定，剖面编号与高程系统由配置文字是否为空决定。
        /// </summary>
        public static AnnotationLayoutResult Build(AnnotationFrame frame, AnnotationConfig rawCfg,
            string[] scaleLines, bool hasGraphicalBar, string titleText)
        {
            AnnotationLayoutResult r = new AnnotationLayoutResult();
            if (frame == null || !frame.Valid || rawCfg == null) return r;
            AnnotationConfig cfg = rawCfg.Normalized();
            int preset = ResolvePreset(cfg);

            double th = ScaleSpec.NormalizeHeight(cfg.TitleHeightMm);
            double sh = ScaleSpec.PrevSize(th, cfg.HeightStep);
            double clearance = Math.Max(2.0 * th, 12.0);
            double lineStep = 1.4 * sh;
            double barHeight = ScaleBarGeometry.BarHeightMm;
            double centerX = frame.CenterX;

            string[] lines = scaleLines ?? new string[0];
            if (lines.Length > 2) lines = new string[] { lines[0], lines[1] };
            if (lines.Length == 0) lines = new string[] { "" };

            r.TitleHeight = th;
            r.ScaleHeight = sh;
            r.MinClearance = clearance;
            r.Preset = preset;
            r.BarWidthMm = ScaleBarGeometry.TotalLengthMm;
            r.BarHeightMm = barHeight;
            r.Valid = true;

            bool sameRow = (preset == 1 || preset == 2);
            if (sameRow)
            {
                string combined = Combine(lines);
                r.CombinedScaleText = combined;
                r.ScaleLines = new AnnotationBox[] { NewBox(centerX, 0, sh) };
            }
            else
            {
                r.CombinedScaleText = "";
                r.ScaleLines = new AnnotationBox[lines.Length];
                for (int i = 0; i < lines.Length; i++)
                    r.ScaleLines[i] = NewBox(centerX, 0, sh);
            }

            // 图名
            r.Title = NewBox(centerX, 0, th);
            r.Title.Visible = true;
            r.Title.Height = th;
            string title = (titleText ?? "").Trim();
            if (title.Length == 0) title = AnnotationDefaults.ChartTitle;

            // V3.20.6 · 剖面编号：左右两端各一处，与两侧「高程/m」轴标题同一水平直线。
            // 左端为 A（不带撇）落在左高程右侧，右端为 A′ 落在右高程左侧；
            // 不再在图名下方居中重复出现一个孤立编号。
            r.ProfileNumber = NewBox(frame.LeftX, 0, sh);
            r.ProfileNumber.Align = AnnotationAlign.Left;
            r.ProfileNumberRight = NewBox(frame.RightX, 0, sh);
            r.ProfileNumberRight.Align = AnnotationAlign.Right;
            r.ProfileNumber.Visible = cfg.HasProfileNumber;
            r.ProfileNumberRight.Visible = cfg.HasProfileNumber;
            r.Datum = NewBox(frame.LeftX, 0, sh);
            r.Datum.Align = AnnotationAlign.Left;
            r.Datum.Visible = cfg.HasDatum;
            r.Datum.Y = frame.BottomY - clearance - 5.0 * sh;
            // G8 第 10 条 / B1 3.3.4.3：高程基准注于图廓外左下方。
            // 图廓外下方正中的比例注记与图解尺在 X 上分离，不会与之相交。

            if (preset == 0)
            {
                // 规范默认：图名在上，比例尺紧随其下，同居中轴，成组位于图框上方。
                double y = frame.TopY + clearance;
                if (hasGraphicalBar)
                {
                    r.BarBottomY = y;
                    r.BarTopY = y + barHeight;
                    r.BarLeftX = centerX - r.BarWidthMm / 2.0;
                    r.BarVisible = true;
                    y += barHeight + 0.8 * sh;
                }
                // V3.18.0：两端编号已移到 frame 左右上角，此处只保留原有行距推进，
                // 保证图名与比例尺文字的相对位置不因本轮改动而位移。
                if (cfg.HasProfileNumber) y += lineStep;
                for (int i = r.ScaleLines.Length - 1; i >= 0; i--)
                {
                    r.ScaleLines[i].X = centerX;
                    r.ScaleLines[i].Y = y;
                    r.ScaleLines[i].Visible = true;
                    y += lineStep;
                }
                r.Title.X = centerX;
                r.Title.Y = y + AnnotationTuning.TitleLiftFactor * th;
                r.BaselineY = r.Title.Y;
            }
            else if (preset == 1 || preset == 2)
            {
                // 左右之争由预设解决；比例注记与图名基准线取平，间隔按规范取两个中文字符宽。
                double halfW = 0.5 * Math.Max(1, title.Length) * th;
                double gap = preset == 1 ? 2.0 * th : 0.5 * th;
                r.HorizontalGap = gap;
                double baseline = frame.TopY + clearance + th;
                // V3.18.0：编号不在图名同行出现，统一由末尾的两端布局给出。
                if (preset == 1)
                {
                    r.Title.Align = AnnotationAlign.Left;
                    r.Title.X = centerX - halfW / 2.0 + gap / 2.0;
                    r.ScaleLines[0].Align = AnnotationAlign.Right;
                    r.ScaleLines[0].X = r.Title.X - gap;
                }
                else
                {
                    r.Title.Align = AnnotationAlign.Right;
                    r.Title.X = centerX + halfW / 2.0 - gap / 2.0;
                    r.ScaleLines[0].Align = AnnotationAlign.Left;
                    r.ScaleLines[0].X = r.Title.X + gap;
                }
                r.Title.Y = baseline;
                r.ScaleLines[0].Y = baseline;
                r.ScaleLines[0].Visible = true;
                r.BaselineY = baseline;
                if (hasGraphicalBar)
                {
                    r.BarLeftX = centerX - r.BarWidthMm / 2.0;
                    r.BarBottomY = frame.BottomY - clearance - 3.0 * sh - barHeight;
                    r.BarTopY = r.BarBottomY + barHeight;
                    r.BarVisible = true;
                    r.BarBelowFrame = true;
                }
            }
            else // preset 3：挂图 / 国土空间规划式
            {
                r.Title.X = centerX;
                r.Title.Y = frame.TopY + clearance;
                r.BaselineY = r.Title.Y;
                // V3.18.0：挂图式同样使用两端编号，不再写图名下方的单处编号。
                double below = frame.BottomY - clearance;
                for (int i = 0; i < r.ScaleLines.Length; i++)
                {
                    r.ScaleLines[i].X = centerX;
                    r.ScaleLines[i].Y = below - i * lineStep;
                    r.ScaleLines[i].Visible = true;
                }
                if (hasGraphicalBar)
                {
                    r.BarLeftX = centerX - r.BarWidthMm / 2.0;
                    r.BarBottomY = below - r.ScaleLines.Length * lineStep - 0.8 * sh - barHeight;
                    r.BarTopY = r.BarBottomY + barHeight;
                    r.BarVisible = true;
                    r.BarBelowFrame = true;
                }
            }

            // 预设 9 的「图名置于图廓外下方」覆盖；其余位置字段已由 ResolvePreset 处理。
            if (cfg.Preset == CustomPreset && cfg.TitlePosition == 1)
            {
                r.Title.Align = AnnotationAlign.Center;
                r.Title.X = centerX;
                r.Title.Y = frame.BottomY - clearance - 4.0 * th;
                r.BaselineY = r.Title.Y;
            }

            // V3.20.6：两端编号与「高程/m」轴标题同一水平直线，四种预设一致。
            // 左编号 X 比左框线向内收进，位于左轴标题（LeftX-3，右对齐）的右侧；
            // 右编号 X 比右框线向内收进，位于右轴标题（RightX+3，左对齐）的左侧。
            double endNumberY = AnnotationTuning.EndNumberY(frame.TopY, clearance, sh);
            r.ProfileNumber.Y = endNumberY;
            r.ProfileNumberRight.Y = endNumberY;
            r.ProfileNumber.X = AnnotationTuning.EndNumberX(frame.LeftX, false);
            r.ProfileNumberRight.X = AnnotationTuning.EndNumberX(frame.RightX, true);

            // 可选下划线：V3.18.0 起端点用全角/半角混合宽度估算，落点由
            // AnnotationTuning 按 TextVerticalMid 的文字盒计算，不再压住图名文字。
            double titleWidth = AnnotationTuning.TitleWidth(title, th);
            if (r.Title.Align == AnnotationAlign.Left)
            {
                r.TitleUnderlineLeftX = r.Title.X;
                r.TitleUnderlineRightX = r.Title.X + titleWidth;
            }
            else if (r.Title.Align == AnnotationAlign.Right)
            {
                r.TitleUnderlineLeftX = r.Title.X - titleWidth;
                r.TitleUnderlineRightX = r.Title.X;
            }
            else
            {
                r.TitleUnderlineLeftX = r.Title.X - titleWidth / 2.0;
                r.TitleUnderlineRightX = r.Title.X + titleWidth / 2.0;
            }
            r.TitleUnderlineY = AnnotationTuning.UnderlineY(r.Title.Y, th, sh);
            // V3.19.0：图名下划线改为「上细下粗」双线，两线等长且按实测文字宽度定端点。
            r.TitleUnderlineThickY = AnnotationTuning.ThickUnderlineY(r.TitleUnderlineY, th);
            r.TitleUnderlineThickWidth = AnnotationTuning.ThickUnderlineWidth(th);
            return r;
        }

        private static AnnotationBox NewBox(double x, double y, double height)
        {
            AnnotationBox b = new AnnotationBox();
            b.X = x;
            b.Y = y;
            b.Height = height;
            b.Align = AnnotationAlign.Center;
            b.Visible = false;
            return b;
        }

        /// <summary>
        /// 避让硬约束的数值判定，按成图器实测常量：
        /// 图框上方方向角箭头写在 topY-5 附近、左右角高程文字写在 topY+5（字高 2.5），
        /// 已有元素带的上界取 topY+8；下方距离刻度数字 / PM 小框最低到 bottomY-5。
        /// 返回 true 表示注记组与两者都不相交，供单测逐预设断言。
        /// </summary>
        public static bool AvoidsExistingDrawing(AnnotationLayoutResult r, AnnotationFrame frame)
        {
            if (r == null || frame == null || !r.Valid) return false;
            if (r.MinClearance < 2.0 * r.TitleHeight - 1e-9) return false;
            double aboveLimit = frame.TopY + 8.0;
            double belowLimit = frame.BottomY - 5.0;
            foreach (AnnotationBox b in r.ScaleLines)
            {
                if (!b.Visible) continue;
                if (b.Y > frame.TopY && b.Y < aboveLimit) return false;
                if (b.Y < frame.BottomY && b.Y + b.Height > belowLimit) return false;
            }
            if (r.Title.Visible)
            {
                if (r.Title.Y > frame.TopY && r.Title.Y < aboveLimit) return false;
                if (r.Title.Y < frame.BottomY && r.Title.Y + r.Title.Height > belowLimit) return false;
            }
            if (r.BarVisible)
            {
                if (!r.BarBelowFrame && r.BarBottomY < aboveLimit) return false;
                if (r.BarBelowFrame && r.BarTopY > belowLimit) return false;
            }
            return true;
        }

        /// <summary>
        /// V3.20.6：两端编号与「高程/m」轴标题同水平线的确定性判定，供单测与门禁共用。
        /// 轴标题写在 TopY+5；左轴标题锚点 LeftX-3（右对齐），右轴标题锚点 RightX+3（左对齐）。
        /// </summary>
        public static bool EndNumbersOnAxisLine(AnnotationLayoutResult r, AnnotationFrame frame)
        {
            if (r == null || frame == null || !r.Valid) return false;
            double axisY = frame.TopY + AnnotationTuning.AxisTitleLift;
            if (Math.Abs(r.ProfileNumber.Y - axisY) > 1e-9) return false;
            if (Math.Abs(r.ProfileNumberRight.Y - axisY) > 1e-9) return false;
            if (Math.Abs(r.ProfileNumber.Y - r.ProfileNumberRight.Y) > 1e-9) return false;
            if (!(r.ProfileNumber.X > frame.LeftX - 3.0)) return false;
            if (!(r.ProfileNumberRight.X < frame.RightX + 3.0)) return false;
            if (!(r.ProfileNumber.X < r.ProfileNumberRight.X)) return false;
            return true;
        }
    }
}
