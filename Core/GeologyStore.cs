using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.Geometry;

namespace CadSectionTool.Core
{
    /// <summary>
    /// V3.25.0 · 地质图层当前会话态（内存）。与 SampleStore 同风格，避免耦合已稳定的 SectionSession。
    /// 预览窗与成图器都只读取 <see cref="Snapshot"/>，不直接读静态字段，保证同源。
    /// </summary>
    public static class GeologyStore
    {
        /// <summary>岩层产状记录（真倾角口径）。</summary>
        public static List<AttitudeRecord> Attitudes { get; set; } = new List<AttitudeRecord>();

        /// <summary>钻孔（孔口 + 测斜 + 分层）。</summary>
        public static List<Borehole> Boreholes { get; set; } = new List<Borehole>();

        /// <summary>剖线方位角（度，自正北顺时针）。null = 由剖面线顶点自动反算。</summary>
        public static double? SectionAzimuth { get; set; }

        /// <summary>图面：产状符号。</summary>
        public static bool ShowAttitudes { get; set; } = true;

        /// <summary>图面：钻孔轨迹与分层。</summary>
        public static bool ShowBoreholes { get; set; } = true;

        /// <summary>图面：分层外推界线与岩性图例。</summary>
        public static bool ShowStrata { get; set; } = true;

        /// <summary>偏距告警阈值（米）：孔轨离剖面线超过它在标注里提示。</summary>
        public static double OffsetTolerance { get; set; } = 5.0;

        /// <summary>分层外推使用的代表产状（倾向、真倾角）。未设时由第一条产状记录接管。</summary>
        public static double StrataDipAzimuth { get; set; } = 0.0;
        public static double StrataTrueDip { get; set; } = 0.0;

        /// <summary>V3.26.0 · 产状符号在预览窗中的期望像素长度（默认 34），唯一写入口是地质工具箱「显示」页。</summary>
        public static double SymbolPixels { get; set; } = 34.0;

        /// <summary>V3.26.0 · 图例位置，预览窗与 CAD 出图同源。</summary>
        public static GeologyLegendPosition LegendPosition { get; set; } = GeologyLegendPosition.TopRight;

        /// <summary>V3.27.0 · 钻孔标注详略：false=简版（孔号+分层节点深度/高程），true=详细（加刻度数字与分层代号/品位）。</summary>
        public static bool DetailedBorehole { get; set; } = false;

        public static void Clear()
        {
            Attitudes = new List<AttitudeRecord>();
            Boreholes = new List<Borehole>();
        }

        /// <summary>当前剖线顶点（用于自动反算方位角）。不持久化，仅供预览/成图当次使用。</summary>
        public static List<Point3d> ProfileVertices { get; set; } = new List<Point3d>();

        /// <summary>
        /// V3.26.0 · 当前剖面地形线（里程, 高程）。由 QP 定稿链 / 预览窗从 SectionData.Points 回填，
        /// 供「高程留空」的产状点、钻孔孔口、样品自动吸附。任何一次写入都先归一化。
        /// </summary>
        public static List<TerrainNode> Terrain { get; set; } = new List<TerrainNode>();

        public static void SetTerrain(IEnumerable<TerrainNode> nodes)
        {
            Terrain = TerrainProfile.Normalize(nodes);
        }

        /// <summary>由「里程 / 高程」成对序列回填地形线（UI 层构造后一次写入）。</summary>
        public static void SetTerrainPairs(IList<double> mileages, IList<double> elevations)
        {
            Terrain = TerrainProfile.FromPairs(mileages, elevations);
        }

        /// <summary>解析剖线方位角：手填优先；否则由顶点首末点反算；无顶点时返回 0。</summary>
        public static double ResolveSectionAzimuth(IList<Point3d> vertices)
        {
            if (SectionAzimuth.HasValue)
                return ApparentDip.NormalizeAzimuth(SectionAzimuth.Value);

            if (vertices != null && vertices.Count >= 2)
            {
                var a = vertices[0];
                var b = vertices[vertices.Count - 1];
                return ApparentDip.AzimuthFromPoints(a.X, a.Y, b.X, b.Y);
            }
            return 0.0;
        }

        /// <summary>生成不可变语义的纯数据快照（深拷贝，避免绘制期间被 UI 改动）。</summary>
        public static GeologySnapshot Snapshot(IList<Point3d> vertices)
        {
            var snap = new GeologySnapshot();
            if (Attitudes != null)
                foreach (var a in Attitudes) if (a != null) snap.Attitudes.Add(a.Clone());
            if (Boreholes != null)
                foreach (var b in Boreholes) if (b != null) snap.Boreholes.Add(b.Clone());

            snap.SectionAzimuth = ResolveSectionAzimuth(vertices);
            snap.ShowAttitudes = ShowAttitudes;
            snap.ShowBoreholes = ShowBoreholes;
            snap.ShowStrata = ShowStrata;
            snap.OffsetTolerance = OffsetTolerance;
            snap.StrataDipAzimuth = StrataDipAzimuth;
            snap.StrataTrueDip = StrataTrueDip;
            snap.SymbolPixels = SymbolPixels;
            snap.LegendPosition = LegendPosition;
            snap.DetailedBorehole = DetailedBorehole;

            // V3.26.0 · 地形基准与样品并入同一份快照；样品唯一写入口仍是 SampleStore，
            // 这里只读不写，避免「地质工具箱 / 样品管理窗」出现第二份状态。
            snap.Terrain = Terrain == null
                ? new List<TerrainNode>() : new List<TerrainNode>(Terrain);
            if (SampleStore.Samples != null)
                foreach (var sp in SampleStore.Samples)
                    if (sp != null) snap.Samples.Add(sp.Clone());
            snap.ShowSamples = SampleStore.ShowMarkers;

            // 未显式设定外推产状时，取第一条产状记录；仍无则水平（0°）。
            if (snap.Attitudes.Count > 0 &&
                Math.Abs(snap.StrataDipAzimuth) < 1e-9 && Math.Abs(snap.StrataTrueDip) < 1e-9)
            {
                var first = snap.Attitudes[0];
                snap.StrataDipAzimuth = first.DipAzimuth;
                snap.StrataTrueDip = first.TrueDip;
            }
            return snap;
        }

        /// <summary>是否为空（无任何产状 / 钻孔 / 可见样品），供渲染器快速跳过。</summary>
        public static bool IsEmpty()
        {
            bool noAtt = Attitudes == null || Attitudes.Count == 0;
            bool noBh = Boreholes == null || Boreholes.Count == 0;
            bool noSample = !SampleStore.ShowMarkers || SampleStore.Samples == null ||
                            SampleStore.Samples.Count == 0;
            return noAtt && noBh && noSample;
        }
    }

    /// <summary>地质图层纯数据快照。不含 AutoCAD 运行时与 WinForms 依赖。</summary>
    public sealed class GeologySnapshot
    {
        public List<AttitudeRecord> Attitudes { get; set; } = new List<AttitudeRecord>();
        public List<Borehole> Boreholes { get; set; } = new List<Borehole>();
        public double SectionAzimuth { get; set; }
        public bool ShowAttitudes { get; set; }
        public bool ShowBoreholes { get; set; }
        public bool ShowStrata { get; set; }
        public double OffsetTolerance { get; set; }
        public double StrataDipAzimuth { get; set; }
        public double StrataTrueDip { get; set; }

        /// <summary>V3.26.0 · 地形基准（里程 → 高程），缺省高程的唯一吸附来源。</summary>
        public List<TerrainNode> Terrain { get; set; } = new List<TerrainNode>();

        /// <summary>V3.26.0 · 样品并入地质图层，与产状/钻孔共用同一套绘制指令。</summary>
        public List<SamplePoint> Samples { get; set; } = new List<SamplePoint>();
        public bool ShowSamples { get; set; }

        public double SymbolPixels { get; set; } = 34.0;
        public GeologyLegendPosition LegendPosition { get; set; } = GeologyLegendPosition.TopRight;

        /// <summary>V3.27.0 · 钻孔标注详略开关（见 GeologyStore.DetailedBorehole）。</summary>
        public bool DetailedBorehole { get; set; }

        /// <summary>全关或全空时不产出任何绘制指令。</summary>
        public bool HasContent()
        {
            return (ShowAttitudes && Attitudes != null && Attitudes.Count > 0) ||
                   (ShowBoreholes && Boreholes != null && Boreholes.Count > 0) ||
                   (ShowStrata && ((Attitudes != null && Attitudes.Count > 0) ||
                                   (Boreholes != null && Boreholes.Count > 0))) ||
                   (ShowSamples && Samples != null && Samples.Count > 0);
        }
    }
}
