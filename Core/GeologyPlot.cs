using System;
using System.Collections.Generic;
using System.Globalization;

namespace CadSectionTool.Core
{
    /// <summary>
    /// V3.25.0 建立、V3.26.0 重构 · 地质图层「绘制指令」唯一真源。
    ///
    /// 所有几何一律用剖面坐标 (里程 s, 高程 z) 表达，不掺任何屏幕像素或 CAD 图面长度。
    /// 预览窗（GDI）与成图器（AutoCAD 实体）各自只负责把 (s,z) 映射到自己的坐标系。
    ///
    /// V3.26.0 三条结构性改进：
    /// ① 符号尺寸由渲染器通过 GeologyPlotContext.SymbolMeters 显式给定（按文字高/像素反算），
    ///    不再用「里程跨度×2.5%」——后者在垂直夸大的 CAD 图面上会缩到不足文字 1/10，
    ///    正是「视倾角算出来了却看不见」的第二个根因。
    /// ② 高程可缺省，统一由 TerrainProfile 按里程吸附地形线，杜绝符号被画到图面窗口外。
    /// ③ 样品并入同一指令集，与产状/钻孔共用图层顺序、标签避让与图例体系。
    ///
    /// 本文件不引用 WinForms / DatabaseServices，指令结果可直接做确定性单测。
    /// </summary>

    public enum GeologyLegendPosition { None = 0, TopLeft = 1, TopRight = 2 }

    /// <summary>一次编译的窗口与尺度上下文（由渲染器提供，几何本身不含像素）。</summary>
    public sealed class GeologyPlotContext
    {
        public double SMin { get; set; }
        public double SMax { get; set; }
        public double MinE { get; set; }
        public double MaxE { get; set; }

        /// <summary>
        /// 产状符号基准长度（剖面坐标单位）。渲染器按「期望像素 / 横向比例」或
        /// 「文字高×4 / ssx」反算后传入；&lt;=0 时退回窗口自适应（仅供管理窗图例预览与旧单测）。
        /// </summary>
        public double SymbolMeters { get; set; }

        /// <summary>剖线脊线，仅用于旧数据（只有世界 X/Y）的孔口里程反算，可为 null。</summary>
        public ProfileSpine Spine { get; set; }

        /// <summary>渲染器手上的地形线（优先于快照中的副本）；用于预览窗直接用当前 SectionData。</summary>
        public IList<TerrainNode> TerrainOverride { get; set; }

        /// <summary>剖面总里程，用于「轨迹是否落在剖线范围内」判定；&lt;=0 时取窗口跨度。</summary>
        public double SectionLength { get; set; }

        public GeologyLegendPosition LegendPosition { get; set; } = GeologyLegendPosition.TopRight;

        public bool ShowDepthTicks { get; set; } = true;

        /// <summary>孔深刻度「数字」的最大个数；超出后只画刻度点不写字，避免深孔标注挤成一列。</summary>
        public int MaxDepthTickLabels { get; set; } = 6;

        /// <summary>
        /// V3.27.0 · 钻孔标注详略开关。false（默认）= 简版：孔号 + 各分层节点「深度m(高程m)」；
        /// true = 详细版：额外显示孔深刻度数字与分层代号/品位。色带与轨迹两种模式都画。
        /// </summary>
        public bool DetailedBorehole { get; set; } = false;
    }

    public sealed class PlotLine
    {
        public double S1 { get; set; }
        public double E1 { get; set; }
        public double S2 { get; set; }
        public double E2 { get; set; }
        public int ColorIndex { get; set; }
        /// <summary>线宽档位：1=细 2=中 3=粗（渲染器自行换算成像素或线宽）。</summary>
        public int Weight { get; set; }
        public bool Dashed { get; set; }
        /// <summary>0=外推背景 1=钻孔/分层 2=产状 3=样品 4=标注</summary>
        public int Layer { get; set; }
        /// <summary>attitude / attitude-tooth / borehole / interval / interval-bound / boundary / grade-band</summary>
        public string Tag { get; set; }
    }

    public sealed class PlotDot
    {
        public double S { get; set; }
        public double E { get; set; }
        public int ColorIndex { get; set; }
        /// <summary>半径，按剖面横向尺度（里程单位）表达。</summary>
        public double Radius { get; set; }
        public int Layer { get; set; }
        /// <summary>attitude / collar / depth-tick / sample</summary>
        public string Tag { get; set; }
    }

    public sealed class PlotLabel
    {
        public double S { get; set; }
        public double E { get; set; }
        public string Text { get; set; }
        public int ColorIndex { get; set; }
        public int Layer { get; set; }
        /// <summary>字号档位：0=小 1=中 2=大。</summary>
        public int Size { get; set; }
        /// <summary>相对锚点的偏移，单位为 SymbolMeters；Dy 向上为正（渲染器负责坐标系翻转）。</summary>
        public double Dx { get; set; }
        public double Dy { get; set; }
        /// <summary>attitude / collar / collar-elev / interval / interval-thickness / boundary / depth-tick / offset-warning / sample</summary>
        public string Tag { get; set; }
    }

    /// <summary>一次构建的完整指令集 + 统计，供预览/出图/导出三处共用。</summary>
    public sealed class GeologyPlotResult
    {
        public List<PlotLine> Lines { get; set; } = new List<PlotLine>();
        public List<PlotDot> Dots { get; set; } = new List<PlotDot>();
        public List<PlotLabel> Labels { get; set; } = new List<PlotLabel>();
        public List<LegendItem> Legend { get; set; } = new List<LegendItem>();
        public List<ExtrapolatedBoundary> Boundaries { get; set; } = new List<ExtrapolatedBoundary>();
        public List<ProjectedBorehole> Boreholes { get; set; } = new List<ProjectedBorehole>();
        public List<ApparentDipResult> AttitudeResults { get; set; } = new List<ApparentDipResult>();
        /// <summary>V3.26.0 · 与 AttitudeResults 同序的实际出图高程（吸附地形后），供成果表输出。</summary>
        public List<double> AttitudePlotElevations { get; set; } = new List<double>();
        /// <summary>落在图面窗口之外的对象提示，供管理窗与日志展示，避免「画了却看不见」。</summary>
        public List<string> Warnings { get; set; } = new List<string>();

        public int AttitudeCount { get; set; }
        public int BoreholeCount { get; set; }
        public int IntervalCount { get; set; }
        public int BoundaryCount { get; set; }
        public int SampleCount { get; set; }

        public double SymbolMeters { get; set; }
        public GeologyLegendPosition LegendPosition { get; set; }

        public bool IsEmpty()
        {
            return Lines.Count == 0 && Dots.Count == 0 && Labels.Count == 0;
        }

        public string Summary()
        {
            return "产状 " + AttitudeCount + " 条，钻孔 " + BoreholeCount + " 个，分层 " + IntervalCount +
                   " 段，样品 " + SampleCount + " 件，外推界线 " + BoundaryCount + " 条，指令 " +
                   (Lines.Count + Dots.Count + Labels.Count) + " 个";
        }
    }

    /// <summary>把会话快照编译成绘制指令。确定性、纯函数、无 IO。</summary>
    public static class GeologyPlot
    {
        private const double Eps = 1e-9;

        /// <summary>V3.25.0 兼容签名：符号尺寸退回窗口自适应，产品两端应使用带 Context 的重载。</summary>
        public static GeologyPlotResult Build(GeologySnapshot snapshot, ProfileSpine spine,
            double sMin, double sMax, double minE, double maxE)
        {
            return Build(snapshot, new GeologyPlotContext
            {
                SMin = sMin, SMax = sMax, MinE = minE, MaxE = maxE,
                SymbolMeters = 0, Spine = spine,
                SectionLength = spine != null ? spine.TotalLength : (sMax - sMin)
            });
        }

        /// <summary>
        /// V3.26.0 主入口：窗口 + 符号尺寸 + 脊线由渲染器一次性给定，
        /// 所有几何（含吸附、避让、裁剪）只在这里算一次。
        /// </summary>
        public static GeologyPlotResult Build(GeologySnapshot snapshot, GeologyPlotContext ctx)
        {
            var r = new GeologyPlotResult();
            if (snapshot == null || ctx == null || !snapshot.HasContent()) return r;

            double sMin = ctx.SMin, sMax = ctx.SMax, minE = ctx.MinE, maxE = ctx.MaxE;
            if (sMax <= sMin) return r;
            if (maxE <= minE) maxE = minE + 1;

            double span = sMax - sMin;
            double sym = ctx.SymbolMeters > Eps ? ctx.SymbolMeters : span * 0.025;
            if (sym < Eps) sym = 0.5;
            r.SymbolMeters = sym;
            r.LegendPosition = ctx.LegendPosition;

            IList<TerrainNode> terrain = ctx.TerrainOverride ?? snapshot.Terrain ?? new List<TerrainNode>();
            double sectionLen = ctx.SectionLength > Eps ? ctx.SectionLength : span;
            // 没有任何高程信息时的兜底：贴在图面窗口上部，绝不飘出窗口。
            double elevFallback = maxE - (maxE - minE) * 0.20;

            var seeds = new List<BoundarySeed>();
            var legendRaw = new List<LegendItem>();

            // ① 产状：标准迹线 + 倾向齿 + 中心点 + 视倾角标注
            if (snapshot.ShowAttitudes && snapshot.Attitudes != null)
            {
                foreach (var att in snapshot.Attitudes)
                {
                    if (att == null) continue;
                    var dip = ApparentDip.Resolve(att.DipAzimuth, att.TrueDip, snapshot.SectionAzimuth);
                    r.AttitudeResults.Add(dip);
                    r.AttitudeCount++;

                    double s0 = att.Mileage;
                    double e0 = ResolveElevation(terrain, s0, att.AutoElevation, att.Elevation, elevFallback);
                    r.AttitudePlotElevations.Add(e0);
                    int ci = StratigraphyPlot.ColorIndex(att.Lithology);
                    AddOutsideWarning(r, "产状", att.Id, s0, e0, sMin, sMax, minE, maxE);

                    double us, ue;
                    if (dip.IsVertical) { us = 0; ue = 1; }
                    else
                    {
                        double norm = Math.Sqrt(1 + dip.SlopeTan * dip.SlopeTan);
                        us = 1.0 / norm; ue = dip.SlopeTan / norm;
                    }

                    // V3.27.0 · 标准产状符号 = 走向线（垂直倾向）+ 倾向箭头（自中心指向下倾端）。
                    // 旧版只用一条短斜线 + 两齿，读数时难以区分「走向」与「倾没方向」；新版一眼可读。
                    double dir = dip.DipsTowardIncreasingMileage ? 1.0 : -1.0;
                    if (dip.IsVertical) dir = 1.0;
                    double ns = -ue, ne = us; // 走向（垂直于倾向）单位向量

                    // ① 走向参考线：过中心、垂直于倾向，长度 1.0·sym，中粗。
                    AddLine(r, s0 - ns * sym * 0.5, e0 - ne * sym * 0.5,
                                s0 + ns * sym * 0.5, e0 + ne * sym * 0.5,
                                ci, 2, false, 2, "attitude");
                    // ② 倾向箭头：自中心指向下倾端，加粗并略长，明确倾没方向。
                    double tipS = s0 + dir * us * sym * 0.62;
                    double tipE = e0 + dir * ue * sym * 0.62;
                    AddLine(r, s0, e0, tipS, tipE, ci, 3, false, 2, "attitude");
                    // ③ 箭头齿：更宽（半张角约 30°）、更长，呈清晰箭头头。
                    AddLine(r, tipS, tipE,
                        tipS - dir * us * sym * 0.30 + ns * sym * 0.18,
                        tipE - dir * ue * sym * 0.30 + ne * sym * 0.18,
                        ci, 2, false, 2, "attitude-tooth");
                    AddLine(r, tipS, tipE,
                        tipS - dir * us * sym * 0.30 - ns * sym * 0.18,
                        tipE - dir * ue * sym * 0.30 - ne * sym * 0.18,
                        ci, 2, false, 2, "attitude-tooth");
                    AddDot(r, s0, e0, ci, sym * 0.06, 2, "attitude");

                    // 图面文字用中文写明「视倾角」，避免 α' 在部分 CAD 文字样式里显示成乱码；
                    // 直立层没有倾没方向，用 ⊥ 代替左右箭头。
                    string id = (att.Id ?? "").Trim();
                    string dipText = dip.IsVertical
                        ? "90.0°⊥" : ApparentDip.Format(dip, 1);
                    AddLabel(r, s0, e0, (id.Length > 0 ? id + " " : "") + "视倾角" + dipText,
                        ci, "attitude", 4, 0.65, 1.35, 1);

                    // V3.26.0 逻辑修正：产状点是「测量点」，不是「地层界面」，
                    // 不再拿它当地层外推种子——否则 4 个产状点 + 11 个分层段会铺出
                    // 15 条彩色贯穿线，把地形线和钻孔全压住。产状只进图例。
                    if (!string.IsNullOrWhiteSpace(att.Lithology))
                    {
                        string code = att.Lithology.Trim();
                        legendRaw.Add(new LegendItem { Code = code, Name = code });
                    }
                }
            }

            // ② 钻孔：孔轨 + 孔口 + 孔深刻度 + 分层柱状色带
            if (snapshot.ShowBoreholes && snapshot.Boreholes != null && snapshot.Boreholes.Count > 0)
            {
                foreach (var bh in snapshot.Boreholes)
                {
                    if (bh == null) continue;
                    double sCollar = BoreholeGeometry.ResolveCollarMileage(ctx.Spine, bh);
                    var pbh = BoreholeGeometry.ProjectOnSection(snapshot.SectionAzimuth, terrain, bh,
                        elevFallback, sectionLen, sCollar);
                    // V3.28.2 · A 方案 QC：仅记录偏距到成果表，不新增图面标签（保护 26/10 基线）。
                    pbh.CollarFootprintOffset = BoreholeGeometry.CollarFootprintOffset(ctx.Spine, bh);
                    r.Boreholes.Add(pbh);
                    r.BoreholeCount++;

                    for (int i = 0; i < pbh.Track.Count - 1; i++)
                    {
                        var a = pbh.Track[i];
                        var b = pbh.Track[i + 1];
                        AddLine(r, a.Mileage, a.Elevation, b.Mileage, b.Elevation,
                            5, 2, false, 1, "borehole");
                    }

                    if (pbh.Track.Count > 0)
                    {
                        var collar = pbh.Track[0];
                        AddOutsideWarning(r, "钻孔", bh.HoleId, collar.Mileage, collar.Elevation,
                            sMin, sMax, minE, maxE);
                        AddDot(r, collar.Mileage, collar.Elevation, 1, sym * 0.10, 1, "collar");
                        // V3.28.1 · 孔口三标签整体右移到色带外侧（Dx 1.15 个符号单位≈39px）：
                        // 旧值 0.45 与「层厚/分层代号」标签（Dx 0.12）水平重叠，实测基线案例
                        // 出现「ZK1」压住「Q」、孔号压住首个「10m」。水平分列比继续上抬更稳。
                        AddLabel(r, collar.Mileage, collar.Elevation, bh.HoleId ?? "",
                            1, "collar", 4, 1.15, 0.55, 1);
                        // V3.28.0 · 孔口标高标注：取吸附/手填后的实际孔口高程（Track[0].Elevation），
                        // 未填高程时即剖面线在该里程处的高程。与孔号分列上下，始终显示。
                        AddLabel(r, collar.Mileage, collar.Elevation,
                            "标高 " + collar.Elevation.ToString("0.#", CultureInfo.InvariantCulture) + "m",
                            1, "collar-elev", 4, 1.15, -0.55, 0);
                        string warn = BoreholeGeometry.FormatOffset(collar.Offset, snapshot.OffsetTolerance);
                        if (warn.Length > 0)
                            AddLabel(r, collar.Mileage, collar.Elevation, warn,
                                1, "offset-warning", 4, 1.15, -1.15, 0);
                    }

                    // V3.27.0 · 孔深刻度数字与分层代号/品位都属于「详细版」标注；
                    // 简版只保留色带 + 孔号 + 分层节点深度/高程，避免钻孔标注过密。
                    if (ctx.ShowDepthTicks && ctx.DetailedBorehole)
                    {
                        double endDepth = pbh.Track.Count > 0 ? pbh.Track[pbh.Track.Count - 1].Depth : 0;
                        double step = DepthTickStep(endDepth);
                        int labels = 0;
                        for (double d = step; d < endDepth - Eps; d += step)
                        {
                            var pp = BoreholeGeometry.InterpolateAtDepth(pbh.Track, d);
                            if (pp == null) continue;
                            AddDot(r, pp.Mileage, pp.Elevation, 5, sym * 0.035, 1, "depth-tick");
                            // 深孔只保留前若干个数字，其余用刻度点表达，避免挤成一列压住分层代号。
                            if (labels < ctx.MaxDepthTickLabels)
                            {
                                // 孔深刻度数字放孔轨左侧，与右侧的岩性代号标签分列，互不压盖。
                                AddLabel(r, pp.Mileage, pp.Elevation,
                                    d.ToString("F0", CultureInfo.InvariantCulture),
                                    5, "depth-tick", 4, -0.85, 0.15, 0);
                                labels++;
                            }
                        }
                    }

                    int ivCount = pbh.Intervals.Count;
                    for (int i = 0; i < ivCount; i++)
                    {
                        var iv = pbh.Intervals[i];
                        r.IntervalCount++;
                        string code = string.IsNullOrWhiteSpace(iv.Code) ? (iv.Name ?? "") : iv.Code;
                        string name = string.IsNullOrWhiteSpace(iv.Name) ? code : iv.Name;
                        int ci = StratigraphyPlot.ColorIndex(code);
                        legendRaw.Add(new LegendItem { Code = code, Name = name });

                        double ds = iv.MileageEnd - iv.MileageStart;
                        double de = iv.ElevationEnd - iv.ElevationStart;
                        double len = Math.Sqrt(ds * ds + de * de);
                        double ns = len > Eps ? -de / len : 1.0;
                        double ne = len > Eps ? ds / len : 0.0;
                        double off = sym * 0.38;
                        // V3.28.1 · 薄层抽稀判据：该分层段在图面上的像素长度。
                        // 详细版每段要写「层厚 + 节点深度/高程 + 代号/品位」三类文字，
                        // 段长不足约 3 行文字高时物理上放不下，硬排只会把标签顶到
                        // 几十米之外、脱离对应地质体，比省略次要文字更误导。
                        double segPixels = len / sym * 34.0;
                        bool dense = segPixels < 64.0;

                        // 与孔轨平行的分层色带（钻孔柱状图表达）—— 合理线宽（中粗，weight 2）。
                        AddLine(r, iv.MileageStart + ns * off, iv.ElevationStart + ne * off,
                                    iv.MileageEnd + ns * off, iv.ElevationEnd + ne * off,
                                    ci, 2, false, 1, "interval");

                        // V3.28.0 · 分层界面「单条干净界线」：跨色带的垂向刻度（weight 2），
                        // 替代旧版细短齿（weight 1），更简洁、更易读。
                        AddLine(r, iv.MileageStart - ns * off * 0.25, iv.ElevationStart - ne * off * 0.25,
                                    iv.MileageStart + ns * off * 1.25, iv.ElevationStart + ne * off * 1.25,
                                    ci, 2, false, 1, "interval-bound");
                        if (i == ivCount - 1)
                            AddLine(r, iv.MileageEnd - ns * off * 0.25, iv.ElevationEnd - ne * off * 0.25,
                                        iv.MileageEnd + ns * off * 1.25, iv.ElevationEnd + ne * off * 1.25,
                                        ci, 2, false, 1, "interval-bound");

                        // V3.27.0 · 分层节点深度/高程标注（始终显示，简版也包含）：
                        // 顶部节点标「深度m(高程m)」，末段底部节点补同样标注。
                        // 顶部若为孔口（深度≈0）则与孔号重复，跳过。
                        // 薄层时省略「内部」节点标签（相邻两层必然互相压盖），
                        // 末段底部节点标注代表总孔深，读图必需，始终保留。
                        if (iv.FromDepth > Eps && !dense)
                            AddNodeLabel(r, iv.MileageStart, iv.ElevationStart, iv.FromDepth, ci, ns, ne, off);
                        if (i == ivCount - 1)
                            AddNodeLabel(r, iv.MileageEnd, iv.ElevationEnd, iv.ToDepth, ci, ns, ne, off);

                        // V3.28.0 · 每个分层标注层厚（To−From），置于段中点、色带外侧，简版/详细均显示。
                        double thick = iv.ToDepth - iv.FromDepth;
                        if (thick > Eps)
                        {
                            double ms = (iv.MileageStart + iv.MileageEnd) * 0.5 + ns * off * 1.6;
                            double me = (iv.ElevationStart + iv.ElevationEnd) * 0.5 + ne * off * 1.6;
                            AddLabel(r, ms, me, thick.ToString("0.#", CultureInfo.InvariantCulture) + "m",
                                ci, "interval-thickness", 4, 0.12, 0.12, 0);
                        }

                        // V3.27.0 · 分层代号/品位仅「详细版」标注，推到更外侧，避免与层厚标注/节点标注重叠。
                        if (ctx.DetailedBorehole && !dense)
                        {
                            string txt = code;
                            if (iv.Grade.HasValue)
                                txt += " " + iv.Grade.Value.ToString("F2", CultureInfo.InvariantCulture);
                            double sm = (iv.MileageStart + iv.MileageEnd) * 0.5 + ns * off * 2.6;
                            double em = (iv.ElevationStart + iv.ElevationEnd) * 0.5 + ne * off * 2.6;
                            AddLabel(r, sm, em, txt, ci, "interval", 4, 0.12, 0.12, 0);
                        }

                        seeds.Add(new BoundarySeed
                        {
                            Mileage = iv.MileageStart, Elevation = iv.ElevationStart,
                            DipAzimuth = snapshot.StrataDipAzimuth,
                            TrueDip = snapshot.StrataTrueDip,
                            Code = code, Name = name
                        });
                    }
                }
            }

            // ③ 样品：并入地质图层，与产状/钻孔共用避让与图例
            if (snapshot.ShowSamples && snapshot.Samples != null && snapshot.Samples.Count > 0)
            {
                var projected = SampleProjection.ProjectAll(ctx.Spine, snapshot.Samples);
                double minG = double.MaxValue, maxG = double.MinValue;
                foreach (var p in projected)
                    if (p != null && p.Grade.HasValue)
                    {
                        if (p.Grade.Value < minG) minG = p.Grade.Value;
                        if (p.Grade.Value > maxG) maxG = p.Grade.Value;
                    }
                if (minG > maxG) { minG = 0; maxG = 0; }

                var elevationOf = new Dictionary<ProjectedSample, double>();
                foreach (var p in projected)
                {
                    if (p == null) continue;
                    double e = ResolveElevation(terrain, p.Mileage,
                        p.Source != null && p.Source.AutoElevation, p.Elevation, elevFallback);
                    elevationOf[p] = e;
                    int ci = SampleGradeColorIndex(p.Grade, minG, maxG);
                    AddDot(r, p.Mileage, e, ci, sym * 0.07, 3, "sample");
                    string txt = (p.HoleId ?? "").Trim();
                    if (p.Grade.HasValue)
                        txt += (txt.Length > 0 ? " " : "") + SampleProjection.FormatGrade(p.Grade, 2);
                    if (txt.Length > 0)
                        AddLabel(r, p.Mileage, e, txt, ci, "sample", 4, 0.40, -0.55, 0);
                    AddOutsideWarning(r, "样品", p.HoleId, p.Mileage, e, sMin, sMax, minE, maxE);
                    r.SampleCount++;
                }

                // 相邻样品之间的分段平均品位色带（贴样品点连线下方，不与地形线抢位置）
                var valid = new List<ProjectedSample>();
                foreach (var p in projected) if (p != null && p.WithinExtent) valid.Add(p);
                var segs = SampleProjection.SegmentAverageGrade(valid);
                for (int i = 0; i < segs.Count && i + 1 < valid.Count; i++)
                {
                    if (!segs[i].AverageGrade.HasValue) continue;
                    var a = valid[i];
                    var b = valid[i + 1];
                    // V3.28.1 · 稀疏样品之间不再拉出横贯剖面的长斜线：
                    // 两件样品相距过远时，连线会被误读成地层界线（实测陡坎案例曾横跨 150 m）。
                    // 超过 8 个符号单位即视为「不相邻」，该段不画色带，改由样品点自身颜色表达品位。
                    if (Math.Abs(b.Mileage - a.Mileage) > sym * 8.0) continue;
                    double za, zb;
                    if (!elevationOf.TryGetValue(a, out za)) za = elevFallback;
                    if (!elevationOf.TryGetValue(b, out zb)) zb = elevFallback;
                    double drop = sym * 0.90;
                    AddLine(r, a.Mileage, za - drop, b.Mileage, zb - drop,
                        SampleGradeColorIndex(segs[i].AverageGrade, minG, maxG),
                        2, false, 3, "grade-band");
                }
            }

            // ④ 分层外推界线：只从「钻孔分层界面」按岩性代号去重后示意性外推，
            //    统一用中性灰细虚线画在最底图层，不再逐条配彩色标签。
            //    外推本质是示意，颜色与线宽都不应与实测地形线、钻孔柱状争夺视觉层级。
            if (snapshot.ShowStrata && seeds.Count > 0)
            {
                var distinct = DistinctSeeds(seeds);
                var bounds = StratigraphyPlot.Extrapolate(distinct,
                    snapshot.SectionAzimuth, sMin, sMax, minE, maxE);
                foreach (var bd in bounds)
                {
                    r.Boundaries.Add(bd);
                    AddLine(r, bd.MileageStart, bd.ElevationStart, bd.MileageEnd, bd.ElevationEnd,
                        8, 1, true, 0, "boundary");
                    legendRaw.Add(new LegendItem { Code = bd.Code, Name = bd.Name });
                }
                r.BoundaryCount = bounds.Count;
            }

            r.Legend = StratigraphyPlot.BuildLegend(legendRaw);
            ResolveLabelLanes(r.Labels, sym, sMin, sMax, minE, maxE);
            return r;
        }

        // ---------------- 指令构造小工具 ----------------

        private static void AddLine(GeologyPlotResult r, double s1, double e1, double s2, double e2,
            int ci, int weight, bool dashed, int layer, string tag)
        {
            r.Lines.Add(new PlotLine
            {
                S1 = s1, E1 = e1, S2 = s2, E2 = e2,
                ColorIndex = ci, Weight = weight, Dashed = dashed, Layer = layer, Tag = tag
            });
        }

        private static void AddDot(GeologyPlotResult r, double s, double e, int ci,
            double radius, int layer, string tag)
        {
            r.Dots.Add(new PlotDot
            {
                S = s, E = e, ColorIndex = ci, Radius = radius, Layer = layer, Tag = tag
            });
        }

        private static void AddLabel(GeologyPlotResult r, double s, double e, string text,
            int ci, string tag, int layer, double dx, double dy, int size)
        {
            r.Labels.Add(new PlotLabel
            {
                S = s, E = e, Text = text ?? "", ColorIndex = ci,
                Tag = tag, Layer = layer, Dx = dx, Dy = dy, Size = size
            });
        }

        /// <summary>
        /// V3.27.0 · 分层节点标注：沿孔轨法向外侧写「深度m(高程m)」。
        /// 深度取孔深（自孔口累计），高程取该节点实际出图高程，与图面窗口吸附一致。
        /// </summary>
        private static void AddNodeLabel(GeologyPlotResult r, double s, double e, double depth,
            int ci, double ns, double ne, double off)
        {
            string txt = depth.ToString("0.#", CultureInfo.InvariantCulture) + "m(" +
                         e.ToString("0.#", CultureInfo.InvariantCulture) + "m)";
            double sm = s + ns * off * 1.6;
            double em = e + ne * off * 1.6;
            AddLabel(r, sm, em, txt, ci, "depth-node", 4, 0.0, 0.0, 0);
        }

        /// <summary>高程缺省解析：吸附优先，否则用显式值；显式值也缺失时用图面窗口内兜底高程。</summary>
        private static double ResolveElevation(IList<TerrainNode> terrain, double mileage,
            bool auto, double explicitValue, double fallback)
        {
            double reference = Math.Abs(explicitValue) > Eps ? explicitValue : fallback;
            return auto ? TerrainProfile.ElevationAt(terrain, mileage, reference) : reference;
        }

        private static void AddOutsideWarning(GeologyPlotResult r, string kind, string id,
            double s, double e, double sMin, double sMax, double minE, double maxE)
        {
            if (s < sMin - Eps || s > sMax + Eps || e < minE - Eps || e > maxE + Eps)
                r.Warnings.Add(kind + " " + (string.IsNullOrWhiteSpace(id) ? "?" : id.Trim()) +
                    " 位于图面窗口之外（里程 " + s.ToString("F1", CultureInfo.InvariantCulture) +
                    "，高程 " + e.ToString("F1", CultureInfo.InvariantCulture) + "），出图时不可见");
        }

        /// <summary>
        /// 外推种子按岩性代号去重：同一地层在多个钻孔里重复出现时只外推一条示意界线。
        /// 保留每个代号首次出现的界面（按输入顺序确定），再按代号排序保证编译结果稳定。
        /// </summary>
        private static List<BoundarySeed> DistinctSeeds(IEnumerable<BoundarySeed> raw)
        {
            var map = new Dictionary<string, BoundarySeed>(StringComparer.Ordinal);
            foreach (var s in raw)
            {
                if (s == null) continue;
                string key = (s.Code ?? "").Trim();
                if (key.Length == 0) key = (s.Name ?? "").Trim();
                if (key.Length == 0) key = "?";
                if (!map.ContainsKey(key)) map.Add(key, s);
            }
            var list = new List<BoundarySeed>(map.Values);
            list.Sort((a, b) => string.CompareOrdinal(a.Code ?? "", b.Code ?? ""));
            return list;
        }

        private struct LabelRect
        {
            public double X, Y, W, H;
            public LabelRect(double x, double y, double w, double h)
            { X = x; Y = y; W = w; H = h; }
            public bool Intersects(LabelRect o)
            {
                return X < o.X + o.W && o.X < X + W && Y < o.Y + o.H && o.Y < Y + H;
            }
        }

        /// <summary>字号档 → 渲染器实际像素字号（与 PreviewForm / render_geology_case.py 一致）。</summary>
        private static double LabelFontPixels(int size)
        {
            return size == 2 ? 17.0 : (size == 1 ? 15.0 : 12.0);
        }

        /// <summary>
        /// 估算标签包围盒宽度（像素）：中文/全角按 1 em、ASCII 按 0.56 em，
        /// 末尾补 5px 覆盖白底框。旧版完全没算文字宽度，长中文标签必然互相压盖。
        /// </summary>
        private static double EstimateLabelWidth(PlotLabel lab)
        {
            double em = 0;
            string text = lab.Text ?? "";
            for (int i = 0; i < text.Length; i++)
                em += text[i] > 0x2E80 ? 1.0 : 0.56;
            return em * LabelFontPixels(lab.Size) + 5.0;
        }

        private static double EstimateLabelHeight(PlotLabel lab)
        {
            return LabelFontPixels(lab.Size) * 1.25 + 5.0;
        }

        /// <summary>读图基准标注优先落位，次要标注（层厚/节点/刻度）让位。</summary>
        private static int LabelPriority(PlotLabel lab)
        {
            switch (lab.Tag)
            {
                case "attitude": return 0;
                case "collar": return 0;
                case "collar-elev": return 1;
                case "offset-warning": return 1;
                case "sample": return 2;
                case "interval-thickness": return 3;
                case "depth-node": return 4;
                case "interval": return 5;
                case "depth-tick": return 6;
                default: return 3;
            }
        }

        /// <summary>
        /// V3.28.1 · 确定性标签避让（矩形版面模型）。
        ///
        /// 旧版按「锚点距离 &lt; 1.2 sym」判冲突且最多上抬 2 档，完全没有考虑中文标签
        /// 的实际文字宽度：实测 36 张出图中 905 个标签有 259 对严重压盖，薄分层详细版
        /// 的文字全部挤成一列。新版按字号与字数估算包围盒、主标注优先落位、逐档寻找
        /// 不重叠空位，并把锚点在窗口内的标签钳制回图面窗口，避免被推出图框。
        /// 纯函数，两端渲染器不再各排一遍。
        /// </summary>
        private static void ResolveLabelLanes(List<PlotLabel> labels, double sym,
            double sMin, double sMax, double minE, double maxE)
        {
            if (labels == null || labels.Count < 2) return;
            const double SymbolPixels = 34.0;
            double pxToMeter = sym / SymbolPixels;
            double margin = 2.0 * pxToMeter;
            const double LaneStep = 0.60;   // 单位 sym；≈20px，大于最大字号行高
            // 最多偏移 ±1.8 sym（≈60px）：再远标签就脱离所标注的地质体了，
            // 宁可留一处轻微重叠，也不把孔号/代号顶到剖面另一头。
            int[] lanes = { 0, 1, 2, 3, -1, -2, -3 };

            var ordered = new List<PlotLabel>(labels);
            ordered.Sort((a, b) =>
            {
                int pa = LabelPriority(a), pb = LabelPriority(b);
                if (pa != pb) return pa.CompareTo(pb);
                int c = a.S.CompareTo(b.S);
                if (c != 0) return c;
                return a.E.CompareTo(b.E);
            });

            var placed = new List<LabelRect>();
            foreach (var lab in ordered)
            {
                double w = EstimateLabelWidth(lab) * pxToMeter;
                double h = EstimateLabelHeight(lab) * pxToMeter;
                bool inWindow = lab.S >= sMin && lab.S <= sMax &&
                                lab.E >= minE && lab.E <= maxE;

                // 水平钳制：长标签靠近右边界时改为向左伸展，而不是被裁掉半截。
                double dx = lab.Dx;
                if (inWindow)
                {
                    double maxDx = (sMax - margin - lab.S - w) / sym;
                    double minDx = (sMin + margin - lab.S) / sym;
                    if (dx > maxDx) dx = maxDx;
                    if (dx < minDx) dx = minDx;
                }

                double chosenDy = lab.Dy;
                bool found = false;
                foreach (int lane in lanes)
                {
                    double dy = lab.Dy + lane * LaneStep;
                    if (inWindow)
                    {
                        double maxDy = (maxE - margin - lab.E) / sym;
                        double minDy = (minE + margin + h - lab.E) / sym;
                        if (dy > maxDy) dy = maxDy;
                        if (dy < minDy) dy = minDy;
                    }
                    var rect = new LabelRect(lab.S + dx * sym, lab.E + dy * sym - h, w, h);
                    bool clash = false;
                    for (int i = 0; i < placed.Count; i++)
                    {
                        if (rect.Intersects(placed[i])) { clash = true; break; }
                    }
                    if (!clash)
                    {
                        chosenDy = dy;
                        found = true;
                        break;
                    }
                }
                // 极端拥挤时仍给一个确定性的最终位置，绝不写死随机或依赖设备状态。
                if (!found) chosenDy = lab.Dy + 3 * LaneStep;

                lab.Dx = dx;
                lab.Dy = chosenDy;
                placed.Add(new LabelRect(lab.S + dx * sym, lab.E + chosenDy * sym - h, w, h));
            }
        }

        /// <summary>孔深刻度步长：浅孔 10m、中孔 20m、深孔 50/100m，最多约 20 个刻度。</summary>
        public static double DepthTickStep(double totalDepth)
        {
            if (totalDepth <= 0) return 10;
            double[] steps = { 1, 2, 5, 10, 20, 50, 100, 200, 500 };
            for (int i = 0; i < steps.Length; i++)
                if (totalDepth / steps[i] <= 20) return steps[i];
            return 500;
        }

        /// <summary>品位 → 颜色索引：低=绿(3) / 中=黄(2) / 高=红(1)；缺测=洋红(6)；全同或单值=绿。</summary>
        public static int SampleGradeColorIndex(double? grade, double minG, double maxG)
        {
            if (!grade.HasValue) return 6;
            if (maxG <= minG) return 3;
            double t = (grade.Value - minG) / (maxG - minG);
            if (t < 0.5) return 3;
            if (t < 0.85) return 2;
            return 1;
        }
    }
}
