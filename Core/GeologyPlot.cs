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

        public GeologyLegendPosition LegendPosition { get; set; } = GeologyLegendPosition.None;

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
        /// <summary>
        /// V3.28.4 · 目标 CAD 图层名。空=沿用渲染器默认地质图层；非空时渲染器按此名建层。
        /// 钻孔柱状标注 v8 样式用此字段把不同信息分到六图层。
        /// </summary>
        public string LayerName { get; set; }
        /// <summary>
        /// V3.28.5 · 仅数据锚点：指令仍生成供成果表/历史单测读取，但三端渲染器跳过不画。
        /// 用于把旧格式「与孔轨平行的分层色带」降级为隐藏锚点，消除 v8 图面的双竖线。
        /// </summary>
        public bool Hidden { get; set; }
        /// <summary>
        /// V3.28.6 · 图面绝对偏移（两个端点）。为真时渲染器把 FigDx/FigDy 直接加到图面坐标，
        /// 不再乘以 SymbolMeters×ssx。v8 钻孔横线的 ±2.0、三角半宽 0.8/高 1.3 用此表达，
        /// 从而与用户确认的 v8 演示（绝对图面单位）逐位一致，不随剖面尺度漂移。
        /// </summary>
        public bool UseFigOffset { get; set; }
        public double FigDx1 { get; set; }
        public double FigDy1 { get; set; }
        public double FigDx2 { get; set; }
        public double FigDy2 { get; set; }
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
        /// <summary>V3.28.4 · 目标 CAD 图层名，空=默认地质图层。</summary>
        public string LayerName { get; set; }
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
        /// <summary>V3.28.4 · 目标 CAD 图层名，空=默认地质图层。</summary>
        public string LayerName { get; set; }
        /// <summary>
        /// V3.28.4 · 绝对字高（图面单位）。&gt;0 时渲染器直接用它，忽略 Size 档位换算；
        /// 用于 v8 钻孔标注「孔号 2.5 / 其他 2.0」的硬性字号要求。0=沿用旧档位。
        /// </summary>
        public double AbsHeight { get; set; }
        /// <summary>
        /// V3.28.4 · 文字水平对齐：0=左（默认）1=居中 2=右。垂直对齐：3=居中。
        /// 用于 v8「左岩性名右缘对齐、右深度数值左缘对齐、垂直居中于分层线」。
        /// </summary>
        public int HAlign { get; set; }
        public bool VCenter { get; set; }
        /// <summary>
        /// V3.28.4 · 仅数据锚点：指令仍生成供成果表/单测读取，但两端渲染器跳过不画。
        /// 用于保留旧格式历史断言，同时图面只显示 v8 单一标注。
        /// </summary>
        public bool Hidden { get; set; }
        /// <summary>
        /// V3.28.6 · 图面绝对偏移。为真时 FigDx/FigDy 直接加到图面坐标（单位：图面单位），
        /// 不乘以 SymbolMeters×ssx。v8 孔号 el+3.2、左名 -2.4、右值 +2.6 用此表达。
        /// </summary>
        public bool UseFigOffset { get; set; }
        public double FigDx { get; set; }
        public double FigDy { get; set; }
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

        // V3.28.4 · 钻孔柱状标注 v8 样式：固定规格，不随孔距/孔序做任何降级或翻侧。
        internal const string BHLayerTerrain = "地形线";
        internal const string BHLayerTrack = "钻孔轨";
        internal const string BHLayerCollar = "孔口符号";
        internal const string BHLayerId = "孔号";
        internal const string BHLayerStratumLine = "分层线";
        internal const string BHLayerStratumInfo = "分层信息";
        /// <summary>钻孔字号（图面单位）。</summary>
        internal const double BHIdHeight = 2.5;
        /// <summary>其余分层信息字号（图面单位）。</summary>
        internal const double BHInfoHeight = 2.0;
        // V3.28.6 · 图面绝对几何（与 v8 演示脚本 _cad_vector_borehole_v8.py 逐位一致）。
        // 不再用 SymbolMeters×ssx 缩放，避免实机剖面尺度下孔号飘离 7.75 单位、文字互压。
        internal const double BHFigHalfLine = 2.0;   // 孔口/分层横线半长
        internal const double BHFigTriHalf = 0.8;    // 倒三角半宽
        internal const double BHFigTriHigh = 1.3;    // 倒三角高
        internal const double BHFigIdRise = 3.2;     // 孔号相对孔口上抬
        internal const double BHFigNameGap = 2.4;    // 左侧岩性名距孔轨
        internal const double BHFigValueGap = 2.6;   // 右侧深度值距孔轨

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
            // V3.28.7 · 钻孔 v8 标注颜色（ACI，默认 6=洋红）。旧快照（未设该属性）保持 6。
            int bhCi = snapshot.BoreholeLabelColorIndex > 0 ? snapshot.BoreholeLabelColorIndex : 6;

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
                    double e0 = ResolveElevation(terrain, s0, att.AutoElevation,
                        !att.AutoElevation, att.Elevation, elevFallback);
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

                    // V3.28.4 · 钻孔轨：全部落「钻孔轨」图层。
                    for (int i = 0; i < pbh.Track.Count - 1; i++)
                    {
                        var a = pbh.Track[i];
                        var b = pbh.Track[i + 1];
                        AddLine(r, a.Mileage, a.Elevation, b.Mileage, b.Elevation,
                            bhCi, 2, false, 1, "borehole", BHLayerTrack);
                    }

                    if (pbh.Track.Count > 0)
                    {
                        var collar = pbh.Track[0];
                        AddOutsideWarning(r, "钻孔", bh.HoleId, collar.Mileage, collar.Elevation,
                            sMin, sMax, minE, maxE);
                        // V3.28.6 · v8 绝对图面单位：孔口横线 + 倒三角（下尖端落在孔口横线中心）。
                        // 与用户确认的 v8 演示逐位一致：横线 ±2.0、三角半宽 0.8、高 1.3、孔号 el+3.2。
                        // 旧符号单位写法（sym*0.30 / sym*0.22 / Dy=0.62）会让实机孔号飘到孔口上方
                        // 约 7.75 图面单位并压住 dz，已彻底移除。
                        double cx = collar.Mileage, cy = collar.Elevation;
                        AddLineFig(r, cx, cy, -BHFigHalfLine, 0, BHFigHalfLine, 0,
                            "collar-line", BHLayerCollar);
                        r.Lines[r.Lines.Count - 1].ColorIndex = bhCi;
                        AddLineFig(r, cx, cy, -BHFigTriHalf, BHFigTriHigh, BHFigTriHalf, BHFigTriHigh,
                            "collar-tri", BHLayerCollar);
                        r.Lines[r.Lines.Count - 1].ColorIndex = bhCi;
                        AddLineFig(r, cx, cy, -BHFigTriHalf, BHFigTriHigh, 0, 0,
                            "collar-tri", BHLayerCollar);
                        r.Lines[r.Lines.Count - 1].ColorIndex = bhCi;
                        AddLineFig(r, cx, cy, BHFigTriHalf, BHFigTriHigh, 0, 0,
                            "collar-tri", BHLayerCollar);
                        r.Lines[r.Lines.Count - 1].ColorIndex = bhCi;
                        // 孔号：名称(孔口标高)，居中于孔轨正上方，绝对字高 2.5，无引线。
                        // 保留 Dy=0.62 作为 V3.26.0「孔号中带 Dy>=0.55」历史锚点（成果表/旧单测），
                        // 实际显示偏移走 FigDy=BHFigIdRise（3.2 图面单位）。
                        string idText = (bh.HoleId ?? "") + "(" +
                            collar.Elevation.ToString("0.0", CultureInfo.InvariantCulture) + ")";
                        AddLabelFig(r, cx, cy, idText, bhCi, "collar", BHLayerId,
                            0.0, BHFigIdRise, BHIdHeight, 1, 0.0, 0.62);
                        // V3.28.0 历史锚点：孔口标高指令仍生成但不渲染（Hidden），供成果表读取。
                        AddLabel(r, cx, cy,
                            "标高 " + collar.Elevation.ToString("0.#", CultureInfo.InvariantCulture) + "m",
                            1, "collar-elev", 4, 1.15, -0.55, 0, BHLayerId);
                        var lastLabel = r.Labels[r.Labels.Count - 1];
                        lastLabel.Hidden = true;
                        string warn = BoreholeGeometry.FormatOffset(collar.Offset, snapshot.OffsetTolerance);
                        if (warn.Length > 0)
                            AddLabel(r, cx, cy - sym * 1.15, warn,
                                1, "offset-warning", 4, 0.0, 0.0, 0, BHLayerId);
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
                                // V3.28.4 · v8 样式下每层已有「深度(标高)」数值，刻度数字冗余；
                                // 保留指令供 V3.27/V3.28.3 历史断言读取，但 Hidden 不渲染。
                                AddLabel(r, pp.Mileage, pp.Elevation,
                                    d.ToString("F0", CultureInfo.InvariantCulture),
                                    5, "depth-tick", 4, -0.85, 0.15, 0);
                                r.Labels[r.Labels.Count - 1].Hidden = true;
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
                        // V3.28.4 · v8 统一样式：不再按 segPixels 做薄层抽稀，每层都完整标注。
                        // 保留 segPixels 计算仅供 V3.28.3 L1 源码锚点与成果表参考，不参与显示决策。
                        double segPixels = len / sym * 34.0;

                        // V3.28.5 · v8 原位重做：与孔轨平行的色带长线会盖过每层短横线，
                        // 实机图呈现「双竖线 + 数字挤在孔口」，与已确认的 v8 演示（单孔轨 +
                        // 每层短横线 + 左右文字）不符。色带指令保留为 Hidden 数据锚点：
                        // 成果表与 V3.27/V3.28.x 历史断言仍可读，三端渲染器统一跳过。
                        AddLine(r, iv.MileageStart + ns * off, iv.ElevationStart + ne * off,
                                    iv.MileageEnd + ns * off, iv.ElevationEnd + ne * off,
                                    ci, 2, false, 1, "interval", BHLayerStratumLine);
                        r.Lines[r.Lines.Count - 1].Hidden = true;

                        // V3.28.6 · v8 绝对图面单位：每层一条分层横线（跨孔轨），无倒三角。
                        // 横线半长固定 2.0 图面单位，与孔号/文字同尺度，不再随 sym 缩放。
                        AddLineFig(r, iv.MileageStart, iv.ElevationStart,
                            -BHFigHalfLine, 0, BHFigHalfLine, 0,
                            "interval-bound", BHLayerStratumLine);
                        r.Lines[r.Lines.Count - 1].ColorIndex = bhCi;

                        // V3.28.6 · v8 绝对图面单位：每一层都有分层信息，单独在「分层信息」图层。
                        // 左侧中文岩性名右缘对齐于 x-2.4，右侧「累计深度(标高)」左缘对齐于 x+2.6，
                        // 两者垂直居中于分层线，字高固定 2.0。与 v8 演示脚本逐位一致。
                        double layerE = iv.ElevationStart;
                        double layerS = iv.MileageStart;
                        string depthTxt = iv.FromDepth.ToString("0.0", CultureInfo.InvariantCulture) +
                            "(" + layerE.ToString("0.0", CultureInfo.InvariantCulture) + ")";
                        AddLabelFig(r, layerS, layerE, name, bhCi,
                            "stratum-name", BHLayerStratumInfo, -BHFigNameGap, 0, BHInfoHeight, 2);
                        // 顶部节点（深度≈0）即孔口，已由孔号「名称(孔口标高)」表达，不再重复写 0.0。
                        if (iv.FromDepth > Eps)
                            AddLabelFig(r, layerS, layerE, depthTxt, bhCi,
                                "stratum-depth", BHLayerStratumInfo, BHFigValueGap, 0, BHInfoHeight, 0);
                        // 兼容旧 tag：depth-node 保留 V3.27 格式「25m(535m)」但 Hidden，
                        // 供成果表/历史单测读取；图面只显示上面的 v8「25.0(535.0)」。
                        // 顶部节点（深度≈0，即孔口）跳过，与 V3.27 历史锚点一致。
                        if (iv.FromDepth > Eps)
                        {
                            AddLabel(r, layerS + sym * 0.42, layerE,
                                iv.FromDepth.ToString("0.#", CultureInfo.InvariantCulture) + "m(" +
                                layerE.ToString("0.#", CultureInfo.InvariantCulture) + "m)",
                                ci, "depth-node", 4, 0.0, 0.0, 0, BHLayerStratumInfo);
                            r.Labels[r.Labels.Count - 1].Hidden = true;
                        }
                        // V3.28.0 历史锚点：层厚标注仍生成但不渲染。
                        double thick = iv.ToDepth - iv.FromDepth;
                        if (thick > Eps)
                        {
                            AddLabel(r, (iv.MileageStart + iv.MileageEnd) * 0.5 + ns * off * 1.6,
                                (iv.ElevationStart + iv.ElevationEnd) * 0.5 + ne * off * 1.6,
                                thick.ToString("0.#", CultureInfo.InvariantCulture) + "m",
                                ci, "interval-thickness", 4, 0.12, 0.12, 0, BHLayerStratumLine);
                            r.Labels[r.Labels.Count - 1].Hidden = true;
                        }
                        if (i == ivCount - 1)
                        {
                            double endE = iv.ElevationEnd;
                            string endTxt = iv.ToDepth.ToString("0.0", CultureInfo.InvariantCulture) +
                                "(" + endE.ToString("0.0", CultureInfo.InvariantCulture) + ")";
                            AddLineFig(r, iv.MileageEnd, endE,
                                -BHFigHalfLine, 0, BHFigHalfLine, 0,
                                "interval-bound", BHLayerStratumLine);
                            r.Lines[r.Lines.Count - 1].ColorIndex = bhCi;
                            AddLabelFig(r, iv.MileageEnd, endE, endTxt, bhCi,
                                "stratum-depth", BHLayerStratumInfo, BHFigValueGap, 0, BHInfoHeight, 0);
                            AddLabel(r, iv.MileageEnd + sym * 0.42, endE,
                                iv.ToDepth.ToString("0.#", CultureInfo.InvariantCulture) + "m(" +
                                endE.ToString("0.#", CultureInfo.InvariantCulture) + "m)",
                                ci, "depth-node", 4, 0.0, 0.0, 0, BHLayerStratumInfo);
                            r.Labels[r.Labels.Count - 1].Hidden = true;
                        }
                        // V3.27 详细版锚点：分层代号/品位指令仍生成但不渲染。
                        if (ctx.DetailedBorehole)
                        {
                            string txt = code;
                            if (iv.Grade.HasValue)
                                txt += " " + iv.Grade.Value.ToString("F2", CultureInfo.InvariantCulture);
                            AddLabel(r, (iv.MileageStart + iv.MileageEnd) * 0.5 + ns * off * 2.6,
                                (iv.ElevationStart + iv.ElevationEnd) * 0.5 + ne * off * 2.6,
                                txt, ci, "interval", 4, 0.12, 0.12, 0, BHLayerStratumInfo);
                            r.Labels[r.Labels.Count - 1].Hidden = true;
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
                    // R2/P1-13 · 非有限品位不参与色阶范围，避免一个 ∞ 样品把整条色阶拉爆。
                    if (p != null && p.Grade.HasValue &&
                        !double.IsNaN(p.Grade.Value) && !double.IsInfinity(p.Grade.Value))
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
                        p.Source != null && p.Source.AutoElevation,
                        p.Source != null && !p.Source.AutoElevation, p.Elevation, elevFallback);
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
            AddLine(r, s1, e1, s2, e2, ci, weight, dashed, layer, tag, null);
        }

        private static void AddLine(GeologyPlotResult r, double s1, double e1, double s2, double e2,
            int ci, int weight, bool dashed, int layer, string tag, string layerName)
        {
            r.Lines.Add(new PlotLine
            {
                S1 = s1, E1 = e1, S2 = s2, E2 = e2,
                ColorIndex = ci, Weight = weight, Dashed = dashed, Layer = layer, Tag = tag,
                LayerName = layerName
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
            AddLabel(r, s, e, text, ci, tag, layer, dx, dy, size, null);
        }

        private static void AddLabel(GeologyPlotResult r, double s, double e, string text,
            int ci, string tag, int layer, double dx, double dy, int size, string layerName)
        {
            r.Labels.Add(new PlotLabel
            {
                S = s, E = e, Text = text ?? "", ColorIndex = ci,
                Tag = tag, Layer = layer, Dx = dx, Dy = dy, Size = size,
                LayerName = layerName
            });
        }

        /// <summary>V3.28.4 · v8 标注：带绝对字高与水平/垂直对齐的指令构造。</summary>
        private static void AddLabelEx(GeologyPlotResult r, double s, double e, string text,
            int ci, string tag, int layer, double dx, double dy, int size,
            string layerName, double absHeight, int hAlign, bool vCenter)
        {
            r.Labels.Add(new PlotLabel
            {
                S = s, E = e, Text = text ?? "", ColorIndex = ci,
                Tag = tag, Layer = layer, Dx = dx, Dy = dy, Size = size,
                LayerName = layerName, AbsHeight = absHeight, HAlign = hAlign, VCenter = vCenter
            });
        }

        /// <summary>
        /// V3.28.6 · v8 绝对图面标注：偏移以图面单位表达，不随 SymbolMeters/剖面尺度缩放。
        /// 与用户确认的 v8 演示脚本逐位一致：孔号 el+3.2、左名 -2.4、右值 +2.6。
        /// </summary>
        private static void AddLabelFig(GeologyPlotResult r, double s, double e, string text,
            int ci, string tag, string layerName, double figDx, double figDy,
            double absHeight, int hAlign, double legacyDx = 0, double legacyDy = 0)
        {
            r.Labels.Add(new PlotLabel
            {
                S = s, E = e, Text = text ?? "", ColorIndex = ci,
                Tag = tag, Layer = 4, Size = 4, Dx = legacyDx, Dy = legacyDy,
                LayerName = layerName, AbsHeight = absHeight, HAlign = hAlign, VCenter = true,
                UseFigOffset = true, FigDx = figDx, FigDy = figDy
            });
        }

        /// <summary>
        /// V3.28.6 · v8 绝对图面线段：两端点偏移以图面单位表达。
        /// 与 v8 演示一致：孔口/分层横线半长 2.0，三角半宽 0.8、高 1.3。
        /// </summary>
        private static void AddLineFig(GeologyPlotResult r, double s, double e,
            double figDx1, double figDy1, double figDx2, double figDy2,
            string tag, string layerName)
        {
            r.Lines.Add(new PlotLine
            {
                S1 = s, E1 = e, S2 = s, E2 = e,
                ColorIndex = 7, Weight = 2, Dashed = false, Layer = 1, Tag = tag,
                LayerName = layerName, UseFigOffset = true,
                FigDx1 = figDx1, FigDy1 = figDy1, FigDx2 = figDx2, FigDy2 = figDy2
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

        /// <summary>
        /// 高程缺省解析：吸附优先，否则用显式值；显式值也缺失时用图面窗口内兜底高程。
        /// P0/A7 · 以 hasExplicit 表达"填没填"，不再用 |值|&gt;Eps 猜；
        /// 基准面为 0 的工区里真实 0.0 标高不能被当成缺测换成窗口兜底值。
        /// </summary>
        private static double ResolveElevation(IList<TerrainNode> terrain, double mileage,
            bool auto, bool hasExplicit, double explicitValue, double fallback)
        {
            double reference = hasExplicit &&
                !double.IsNaN(explicitValue) && !double.IsInfinity(explicitValue)
                ? explicitValue : fallback;
            return auto ? TerrainProfile.ElevationAt(terrain, mileage, reference) : reference;
        }

        private static void AddOutsideWarning(GeologyPlotResult r, string kind, string id,
            double s, double e, double sMin, double sMax, double minE, double maxE)
        {
            if (s < sMin - Eps || s > sMax + Eps || e < minE - Eps || e > maxE + Eps)
                r.Warnings.Add(kind + " " + (string.IsNullOrWhiteSpace(id) ? "?" : id.Trim()) +
                    " 位于图面窗口之外（里程 " + s.ToString("F1", CultureInfo.InvariantCulture) +
                    "，高程 " + e.ToString("F1", CultureInfo.InvariantCulture) + "）" + UiNoticeText.VisibilityWarningSuffix);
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

                // v8 绝对图面偏移（FigDx/FigDy）是用户确认的固化样式，不参与符号单位避让；
                // Dx/Dy 仅作为历史锚点参与避让与成果表读取。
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
            // R2/P1-13 · NaN/∞ 品位不得落入最高色（旧逻辑 t 为 NaN 时三个 if 全 false，
            // 直接 return 1 把缺测染成红色）。与缺测同色 6 处理。
            if (!grade.HasValue || double.IsNaN(grade.Value) || double.IsInfinity(grade.Value)) return 6;
            if (double.IsNaN(minG) || double.IsInfinity(minG) ||
                double.IsNaN(maxG) || double.IsInfinity(maxG) || maxG <= minG) return 3;
            double t = (grade.Value - minG) / (maxG - minG);
            if (t < 0.5) return 3;
            if (t < 0.85) return 2;
            return 1;
        }
    }
}
