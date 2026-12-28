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

        /// <summary>V3.29.0 · 图例默认关闭（用户要求取消钻孔右上角的圆点+代号+岩性图例）；预览窗与 CAD 出图同源，UI 下拉仍可手动恢复。</summary>
        public static GeologyLegendPosition LegendPosition { get; set; } = GeologyLegendPosition.None;

        /// <summary>V3.27.0 · 钻孔标注详略：false=简版（孔号+分层节点深度/高程），true=详细（加刻度数字与分层代号/品位）。</summary>
        public static bool DetailedBorehole { get; set; } = false;

        /// <summary>
        /// V3.28.7 · 钻孔 v8 标注颜色（AutoCAD ACI 索引，默认 6=洋红）。
        /// 唯一写入口是地质工具箱「钻孔 / 分层」页的颜色按钮；快照/三端渲染共用此值。
        /// </summary>
        public static int BoreholeLabelColorIndex { get; set; } = 6;

        /// <summary>
        /// V3.32.0 · 新剖面线 / 重置数据时清空上一条剖面的全部地质录入。
        /// 只清与具体剖面线绑定的数据（产状、钻孔/分层、样品、地形基准、剖线顶点、
        /// 方位角与外推产状）；显示开关、标注颜色、图例位置、符号像素等是用户偏好，保留。
        /// </summary>
        public static void Clear()
        {
            Attitudes = new List<AttitudeRecord>();
            Boreholes = new List<Borehole>();
            SampleStore.Samples = new List<SamplePoint>();
            ProfileVertices = new List<Point3d>();
            Terrain = new List<TerrainNode>();
            SectionAzimuth = null;
            StrataDipAzimuth = 0.0;
            StrataTrueDip = 0.0;
        }

        // R3 · 一步撤销令牌：只在切换剖面线清空前捕获，批量静默也保留最后一次。
        // 不进入 Clear()，避免重置按钮/单测直接调用 Clear() 时意外生成可撤销状态。
        private static GeologySnapshot _clearUndo;
        private static List<Point3d> _clearUndoVertices;
        private static List<TerrainNode> _clearUndoTerrain;
        private static double? _clearUndoAzimuth;
        private static double _clearUndoStrataDip;
        private static double _clearUndoStrataTrueDip;

        public static bool HasClearUndo { get { return _clearUndo != null; } }

        /// <summary>V365 / U-S2 · 撤销清空令牌状态变化通知；已打开的地质窗据此即时刷新按钮。</summary>
        public static event EventHandler ClearUndoChanged;

        private static void RaiseClearUndoChanged()
        {
            EventHandler handler = ClearUndoChanged;
            if (handler != null) handler(null, EventArgs.Empty);
        }

        public static int ClearUndoCount
        {
            get
            {
                if (_clearUndo == null) return 0;
                int n = 0;
                if (_clearUndo.Attitudes != null) n += _clearUndo.Attitudes.Count;
                if (_clearUndo.Boreholes != null) n += _clearUndo.Boreholes.Count;
                if (_clearUndo.Samples != null) n += _clearUndo.Samples.Count;
                return n;
            }
        }

        /// <summary>清空前捕获一次可恢复快照；重复调用只保留最后一次，符合"一步撤销"口径。</summary>
        public static void CaptureClearUndo()
        {
            _clearUndo = Snapshot(ProfileVertices);
            _clearUndoVertices = ProfileVertices == null
                ? new List<Point3d>() : new List<Point3d>(ProfileVertices);
            _clearUndoTerrain = Terrain == null
                ? new List<TerrainNode>() : new List<TerrainNode>(Terrain);
            _clearUndoAzimuth = SectionAzimuth;
            _clearUndoStrataDip = StrataDipAzimuth;
            _clearUndoStrataTrueDip = StrataTrueDip;
            RaiseClearUndoChanged();
        }

        /// <summary>恢复上一次清空令牌；恢复后令牌立即失效，只能撤销一次。</summary>
        public static bool UndoClear()
        {
            if (_clearUndo == null) return false;
            Attitudes = _clearUndo.Attitudes ?? new List<AttitudeRecord>();
            Boreholes = _clearUndo.Boreholes ?? new List<Borehole>();
            SampleStore.Samples = _clearUndo.Samples ?? new List<SamplePoint>();
            SampleStore.ShowMarkers = _clearUndo.ShowSamples;
            ProfileVertices = _clearUndoVertices ?? new List<Point3d>();
            Terrain = _clearUndoTerrain ?? new List<TerrainNode>();
            SectionAzimuth = _clearUndoAzimuth;
            StrataDipAzimuth = _clearUndoStrataDip;
            StrataTrueDip = _clearUndoStrataTrueDip;
            _clearUndo = null;
            _clearUndoVertices = null;
            _clearUndoTerrain = null;
            _clearUndoAzimuth = null;
            RaiseClearUndoChanged();
            return true;
        }

        /// <summary>文档切换/会话重置时丢弃撤销令牌，避免跨图纸恢复。</summary>
        public static void DiscardClearUndo()
        {
            _clearUndo = null;
            _clearUndoVertices = null;
            _clearUndoTerrain = null;
            _clearUndoAzimuth = null;
            RaiseClearUndoChanged();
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
            snap.BoreholeLabelColorIndex = BoreholeLabelColorIndex;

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

        /// <summary>
        /// R3 · 预览 / 成图唯一快照入口。
        /// 两端都必须从同一份 SectionData 回填地形与剖线顶点，再取 GeologySnapshot；
        /// 避免各自 SetTerrain 后再 Snapshot 造成预览与 CAD 图面分叉。
        /// </summary>
        public static GeologySnapshot SnapshotFor(SectionData data, IList<Point3d> verticesOverride = null)
        {
            var terrain = new List<TerrainNode>();
            if (data != null && data.Points != null)
                foreach (var p in data.Points)
                    if (p != null && p.HasElevationValue)
                        terrain.Add(new TerrainNode(p.Distance, p.Elevation));
            SetTerrain(terrain);

            var verts = verticesOverride ?? (data == null ? null : data.ProfileVertices);
            ProfileVertices = verts == null ? new List<Point3d>() : new List<Point3d>(verts);
            return Snapshot(ProfileVertices);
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

        #region C05 · 按文档作用域存取（不改静态属性签名）

        /// <summary>
        /// 把当前静态地质录入深拷贝到作用域状态。只拷与剖线绑定的数据；
        /// 显示开关/标注颜色/图例/符号像素属于用户偏好，不进作用域。
        /// </summary>
        public static GeologyScopeState CaptureScope()
        {
            var s = new GeologyScopeState();
            if (Attitudes != null)
                foreach (var a in Attitudes) if (a != null) s.Attitudes.Add(a.Clone());
            if (Boreholes != null)
                foreach (var b in Boreholes) if (b != null) s.Boreholes.Add(b.Clone());
            if (SampleStore.Samples != null)
                foreach (var sp in SampleStore.Samples) if (sp != null) s.Samples.Add(sp.Clone());
            s.ShowSamples = SampleStore.ShowMarkers;
            if (Terrain != null)
                foreach (var t in Terrain) if (t != null)
                    s.Terrain.Add(new TerrainNode(t.Mileage, t.Elevation));
            if (ProfileVertices != null)
                foreach (var v in ProfileVertices) s.ProfileVertices.Add(v);
            s.SectionAzimuth = SectionAzimuth;
            s.StrataDipAzimuth = StrataDipAzimuth;
            s.StrataTrueDip = StrataTrueDip;
            s.HasClearUndo = HasClearUndo;
            return s;
        }

        /// <summary>
        /// 用作用域状态覆盖当前静态地质录入（切回文档时调用）；
        /// 不碰用户偏好开关。撤销令牌由调用方显式处置，不在这里恢复。
        /// </summary>
        public static void ApplyScope(GeologyScopeState s)
        {
            if (s == null) s = new GeologyScopeState();
            Attitudes = new List<AttitudeRecord>();
            if (s.Attitudes != null)
                foreach (var a in s.Attitudes) if (a != null) Attitudes.Add(a.Clone());
            Boreholes = new List<Borehole>();
            if (s.Boreholes != null)
                foreach (var b in s.Boreholes) if (b != null) Boreholes.Add(b.Clone());
            SampleStore.Samples = new List<SamplePoint>();
            if (s.Samples != null)
                foreach (var sp in s.Samples) if (sp != null) SampleStore.Samples.Add(sp.Clone());
            SampleStore.ShowMarkers = s.ShowSamples;
            Terrain = new List<TerrainNode>();
            if (s.Terrain != null)
                foreach (var t in s.Terrain) if (t != null)
                    Terrain.Add(new TerrainNode(t.Mileage, t.Elevation));
            ProfileVertices = new List<Point3d>();
            if (s.ProfileVertices != null)
                foreach (var v in s.ProfileVertices) ProfileVertices.Add(v);
            SectionAzimuth = s.SectionAzimuth;
            StrataDipAzimuth = s.StrataDipAzimuth;
            StrataTrueDip = s.StrataTrueDip;
        }

        #endregion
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
        public GeologyLegendPosition LegendPosition { get; set; } = GeologyLegendPosition.None;

        /// <summary>V3.27.0 · 钻孔标注详略开关（见 GeologyStore.DetailedBorehole）。</summary>
        public bool DetailedBorehole { get; set; }

        /// <summary>V3.28.7 · 钻孔 v8 标注颜色 ACI 索引（默认 6=洋红）。</summary>
        public int BoreholeLabelColorIndex { get; set; } = 6;

        /// <summary>全关或全空时不产出任何绘制指令。</summary>
        public bool HasContent()
        {
            return (ShowAttitudes && Attitudes != null && Attitudes.Count > 0) ||
                   (ShowBoreholes && Boreholes != null && Boreholes.Count > 0) ||
                   (ShowStrata && ((Attitudes != null && Attitudes.Count > 0) ||
                                   (Boreholes != null && Boreholes.Count > 0))) ||
                   (ShowSamples && Samples != null && Samples.Count > 0);
        }

        /// <summary>
        /// V3.42.0/I-07 · 导出专用快照：显示开关全开，数据列表共享引用（只读导出，不改动原数据）。
        /// 地质成果表必须导出全部录入内容，不受界面 Show* 显示开关影响。
        /// </summary>
        public GeologySnapshot ForExport()
        {
            return new GeologySnapshot
            {
                Attitudes = this.Attitudes,
                Boreholes = this.Boreholes,
                Samples = this.Samples,
                Terrain = this.Terrain,
                SectionAzimuth = this.SectionAzimuth,
                ShowAttitudes = true,
                ShowBoreholes = true,
                ShowStrata = true,
                ShowSamples = true,
                OffsetTolerance = this.OffsetTolerance,
                StrataDipAzimuth = this.StrataDipAzimuth,
                StrataTrueDip = this.StrataTrueDip,
                SymbolPixels = this.SymbolPixels,
                LegendPosition = this.LegendPosition,
                DetailedBorehole = this.DetailedBorehole,
                BoreholeLabelColorIndex = this.BoreholeLabelColorIndex
            };
        }
    }
}
