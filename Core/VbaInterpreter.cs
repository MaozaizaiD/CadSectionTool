using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;

namespace CadSectionTool.Core
{
    public enum PointClassification
    {
        DXD = 0,
        PMD = 1,
        DZD = 2,
        INO = 3,
        ZKD = 4
    }

    public class VbaPointData
    {
        public double X { get; set; }
        public double Y { get; set; }
        public double Distance { get; set; }
        public string Handle { get; set; }
        public PointClassification Classification { get; set; }
        public string Label { get; set; }
        public double Elevation { get; set; }
        public int ColorIndex { get; set; }
        public int Lor { get; set; }

        /// <summary>V3.5.0：是否有真实高程值；决定该点能否写 pm 标注。</summary>
        public bool HasElevationValue { get; set; } = true;
        /// <summary>
        /// V3.41.5：高程数值是否为实测所得（CASS 注记 / 实体 Z）。实测 0.00 m 是合法高程，
        /// 不得再按 |z|≤0.001 归入「无高程值点」并改写成 DZD / PMD / INO。
        /// 等高线链保持 false，原有 0 高程四档口径逐位不变。
        /// </summary>
        public bool MeasuredElevation { get; set; } = false;
        /// <summary>V3.5.0：标注来源（DXD / DZ / PM / IN），成图器不再靠字符串猜语义。</summary>
        public string LabelSource { get; set; } = string.Empty;
    }

    public class VbaInterpreter
    {
        private Document _doc;
        private Database _db;
        private Editor _editor;
        private ObjectId _sectionLineId;

        /// <summary>V3.1 采集开关。null 等价于定稿版参数（所有新开关全关）。</summary>
        public Utils.QpProfileOptions Options { get; set; }
        /// <summary>V369 / C-P0-3 · 剖面线顶点 x,y,z 交替数组，用于显式记录每段 Z。</summary>
        public double[] ProfileVerticesXYZ { get; set; }
        private double[] _profileXYZ;
        /// <summary>V3.3.0 进度 / 取消接收器；null 时行为与定稿版一致。</summary>
        internal QpRuntimeProgress Progress { get; set; }
        private Utils.QpProfileOptions _activeOptions;
        private UnitScaleResult _unit;
        private QpCollectionScanner _scanner;
        private readonly HashSet<string> _addedSampleHandles = new HashSet<string>();
        // V3.5.0：分类段要判「有没有真实高程值」，必须与求交时的 UCS 原点同源。
        private double _lastUcsZ = 0.0;
        // V3.41.0 / G-15：采集执行异常标志。有异常时结果只是部分点，不得称"采集完成"。
        public bool LastHadError { get; private set; }
        // V3.41.0 / G-09：折点重复交点去重（legacy 逐段法相邻段共享顶点会各求交一次）。
        private readonly IntersectionDedupTracker _intersectionDedup = new IntersectionDedupTracker(1e-6);

        public VbaInterpreter(Document doc)
        {
            _doc = doc;
            _db = doc.Database;
            _editor = doc.Editor;
        }

        public List<VbaPointData> ExecuteInciSepL(double[] profileCoords, ObjectId sectionLineId,
            double planScale, double elevationZoom, double extendDistance,
            int extendOption, bool byLayer, string terrainLayers,
            string geologyLayers, string aditLayers, ZeroElevationMode zeroMode)
        {
            List<VbaPointData> result = new List<VbaPointData>();

            if (profileCoords == null || profileCoords.Length < 4)
            {
                Utils.Logger.Warning("ExecuteInciSepL: 剖面线坐标无效");
                return result;
            }

            if (planScale <= 0)
            {
                Utils.Logger.Warning("ExecuteInciSepL: 平面图比例无效，使用默认值1000");
                planScale = 1000;
            }

            _activeOptions = Options ?? Utils.QpProfileOptions.Final();
            _unit = QpRuntime.ResolveUnit(_activeOptions);
            QpRuntime.ReportUnit(_unit);
            _addedSampleHandles.Clear();
            _intersectionDedup.Reset();  // V3.41.0 / G-09
            // V369 / C-P0-3 · 显式记录剖面线每段 Z，替代"整条线同一 Elevation"的单值假设。
            _profileXYZ = ProfileVerticesXYZ;
            bool zVariable = ProfileZAxis.HasVariableZ(_profileXYZ);
            if (zVariable)
                Utils.Logger.Info("剖面线沿程 Z 变化：已按每段 (X,Y,Z) 记录脊线高程基准；" +
                    "求交仍按 XY 投影，交点高程由 CurveElevationSampler 独立采样。");

            // V3.1.1：完整 UCS 帧（原点 + X/Y 方向），不再只读 UCSORG 的 Z 分量。
            UcsFrame ucsFrame = QpRuntime.ReadUcsFrame();
            QpRuntime.LastScan = new ScanStats
            {
                UcsOriginZ = ucsFrame.Origin[2],
                UcsRotated = !ucsFrame.IsWorld(),
                DocId = CadSectionTool.Commands.SectionToolCommand.ActiveDocId(),
                ProfileZVariable = zVariable
            };

            // Legacy / 单位未识别时与定稿版 planScale/1000.0 逐位相等。
            double ps = DrawingUnitScale.PlanScaleFactor(planScale, _unit);
            double xlh = 0;
            double ucsZ = ucsFrame.Origin[2];
            _lastUcsZ = ucsZ;
            _sectionLineId = sectionLineId;

            List<object[]> ipCol = new List<object[]>();

            try
            {
                using (DocumentLock dl = _doc.LockDocument())
                using (Transaction tr = _db.TransactionManager.StartTransaction())
                {
                    BlockTable bt = tr.GetObject(_db.BlockTableId, OpenMode.ForRead) as BlockTable;
                    BlockTableRecord ms = tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite) as BlockTableRecord;

                    // 默认全关时一次都不扫：金标准路径零额外开销。
                    bool needScan = _activeOptions.UsePreflight ||
                                    _activeOptions.UseElevationPoints ||
                                    _activeOptions.ZeroElevationStrategy > 0 ||
                                    _activeOptions.IncludeBlocks ||
                                    _activeOptions.IncludeXrefs;
                    _scanner = needScan ? new QpCollectionScanner() : null;
                    if (_scanner != null)
                    {
                        // N10 分块裁剪：剖面折线整体包围盒传给扫描器，仅展开与走廊重叠的块/外部参照。
                        // V3.33.0 · 缓冲采集必须对块内实体同样生效：预筛盒按外扩距离四向扩张，
                        // 否则只落在外扩带内、不落在原始剖线盒内的块内线会被裁掉。
                        CorridorCull.Box2 cb = CorridorCull.Expand(
                            CorridorCull.ProfileBBox(profileCoords), extendDistance);
                        double[] corridorBBox = (cb.MinX <= cb.MaxX && cb.MinY <= cb.MaxY)
                            ? new double[] { cb.MinX, cb.MinY, cb.MaxX, cb.MaxY }
                            : null;
                        _scanner.Scan(_db, tr, QpRuntime.MakePolicy(_activeOptions), corridorBBox);
                        if (!string.IsNullOrEmpty(_scanner.Note))
                            _editor.WriteMessage("\n[剖面工具] " + _scanner.Note);
                        QpRuntime.LastScan.SkippedLayers = new List<string>(_scanner.SkippedLayers);
                        QpRuntime.LastScan.TopLevelEntityCount = _scanner.TopLevelEntityCount;
                        QpRuntime.LastScan.Note = _scanner.Note;
                        QpRuntime.LastScan.NestedTruncated = _scanner.NestedTruncated;
                        QpRuntime.LastScan.NestedVisitedCount = _scanner.NestedVisitedCount;
                        Utils.Logger.Info("采集前置扫描：块内曲线 " + _scanner.Curves.Count +
                                          " 条 / 高程注记 " + _scanner.Texts.Count +
                                          " 条 / 高程点 " + _scanner.ElevationPoints.Count + " 个");
                    }

                    int totalSegments = (profileCoords.Length - 1) / 2;

                    // N9：脊线单趟（默认开启；UseLegacySegmentScan=true 时回落 legacy 逐段法）。
                    // 仅在「曲线剖面线(>2 顶点) 且 未启用块/外部参照嵌套扫描(_scanner==null)」时启用；
                    // 否则（直线 / 嵌套扫描 / 开关打开）一律回落 legacy，保证 legacy 全路径零改动。
                    List<Point3d> spineSource = new List<Point3d>();
                    for (int vi = 0; vi + 1 < profileCoords.Length; vi += 2)
                        spineSource.Add(new Point3d(profileCoords[vi], profileCoords[vi + 1],
                            ProfileZAxis.SampleAt(_profileXYZ, profileCoords[vi], profileCoords[vi + 1], 0)));
                    bool legacyLayerFallback = _activeOptions != null && _activeOptions.UseLegacyLayerFallback;
                    LayerSelectionMode resolvedMode = LayerSelectionPolicy.Resolve(
                        byLayer, terrainLayers, geologyLayers, aditLayers);
                    bool useSpineScan = _activeOptions != null && !_activeOptions.UseLegacySegmentScan;
                    if (useSpineScan && spineSource.Count > 2 && _scanner == null)
                    {
                        if (Progress != null) Progress.Report(ProgressPhase.Scan, 60.0);
                        CollectViaSpine(tr, ms, spineSource, extendDistance, ps, ipCol,
                            resolvedMode, terrainLayers, geologyLayers, aditLayers, zeroMode, ucsZ, legacyLayerFallback);
                    }
                    else
                    {
                    for (int li = 0; li <= totalSegments - 1; li++)
                    {
                        if (Progress != null && Progress.Cancelled)
                        {
                            Utils.Logger.Warning("采集被用户取消，提前结束；未提交任何几何结果");
                            break;
                        }
                        if (Progress != null)
                            Progress.Report(ProgressPhase.Scan, totalSegments <= 0 ? 0 : 60.0 * li / totalSegments);
                        double slsX = profileCoords[2 * li];
                        double slsY = profileCoords[2 * li + 1];
                        double sleX = profileCoords[2 * li + 2];
                        double sleY = profileCoords[2 * li + 3];

                        double dx = sleX - slsX;
                        double dy = sleY - slsY;
                        double angle = 0;
                        if (Math.Abs(dx) > 0.0001 || Math.Abs(dy) > 0.0001)
                        {
                            angle = Math.Atan2(dy, dx);
                        }
                        else
                        {
                            Utils.Logger.Warning($"VbaInterpreter: 剖面线段端点重合 ({slsX},{slsY})");
                            continue;
                        }

                        double extSlsX = slsX;
                        double extSlsY = slsY;
                        double extSleX = sleX;
                        double extSleY = sleY;
                        double startOffset = 0;

                        if (extendDistance > 0)
                        {
                            extSlsX = slsX - Math.Cos(angle) * extendDistance;
                            extSlsY = slsY - Math.Sin(angle) * extendDistance;
                            extSleX = sleX + Math.Cos(angle) * extendDistance;
                            extSleY = sleY + Math.Sin(angle) * extendDistance;
                            startOffset = extendDistance * ps;
                        }

                        // V3.13.0：逐段探测线只作几何求交，不再 AppendEntity 到模型空间。
                        // 旧写法每段都往图纸塞一条已删除实体（Undo / 数据库膨胀），而且这条
                        // 临时线自己还会被 SelectCrossingPolygon 选回去参与求交。
                        using (Polyline sl = new Polyline())
                        {
                        sl.AddVertexAt(0, new Point2d(extSlsX, extSlsY), 0, 0, 0);
                        sl.AddVertexAt(1, new Point2d(extSleX, extSleY), 0, 0, 0);
                        // V369 / C-P0-3 · 逐段探测线的初始 Z 取剖面线该段中点插值 Z（Z=0 时仍为 0）。
                        sl.Elevation = ProfileZAxis.SampleMidZ(_profileXYZ, extSlsX, extSlsY, extSleX, extSleY, 0);

                        double[] sspTl = GenerateSelectionPolygon(extSlsX, extSlsY, extSleX, extSleY, angle, extendDistance);

                        // V3.5.0：选择分支由纯函数统一判定。
                        // 默认（Final/FromSettings）= 一次混合选择；只有用户显式勾了
                        // 「按图层分别设置」并填了图层名，才走三次图层过滤。
                        // 空图层名不再被当成 "*"，也不会静默产生三份点。
                        bool legacy = _activeOptions.UseLegacyLayerFallback;
                        LayerSelectionMode selectionMode = LayerSelectionPolicy.Resolve(
                            byLayer, terrainLayers, geologyLayers, aditLayers);
                        if (selectionMode == LayerSelectionMode.Mixed)
                        {
                            SelectEntity(tr, ms, sspTl, extSlsX, extSlsY, ps, sl, ipCol,
                                LayerSelectionPolicy.Wildcard, 100, 1.0, 0, zeroMode, ucsZ,
                                xlh - startOffset, legacy);
                        }
                        else
                        {
                            if (selectionMode == LayerSelectionMode.EmptyByLayer && !legacy)
                            {
                                Utils.Logger.Warning("按图层模式已启用，但三个图层名均为空；" +
                                    "按原 VBA 语义本次不选择任何实体。请填写图层名或改用一次选全部交点。");
                                _editor.WriteMessage(UiNoticeText.CommandPrefix + UiNoticeText.EmptyLayerNames);
                            }
                            SelectEntity(tr, ms, sspTl, extSlsX, extSlsY, ps, sl, ipCol,
                                terrainLayers, 0, 1.0, 0, zeroMode, ucsZ, xlh - startOffset, legacy);
                            SelectEntity(tr, ms, sspTl, extSlsX, extSlsY, ps, sl, ipCol,
                                geologyLayers, 2, 1.0, 0, zeroMode, ucsZ, xlh - startOffset, legacy);
                            SelectEntity(tr, ms, sspTl, extSlsX, extSlsY, ps, sl, ipCol,
                                aditLayers, 1, 1.0, 0, zeroMode, ucsZ, xlh - startOffset, legacy);
                        }

                        SearchBoreholes(tr, ms, sspTl, extSlsX, extSlsY, ps, sl, ipCol, ucsZ, 1.0, zeroMode, xlh - startOffset);

                        // 块 / 外部参照内的曲线与高程点：只在开关打开时参与，默认不改变定稿点序。
                        if (_scanner != null)
                            ProcessNested(sl, extSlsX, extSlsY, extSleX, extSleY, ps, ipCol,
                                          zeroMode, ucsZ, xlh - startOffset);

                        sl.Elevation = ProfileZAxis.SampleMidZ(_profileXYZ, extSlsX, extSlsY, extSleX, extSleY, 0);
                        xlh = xlh + Math.Sqrt(Math.Pow(slsX - sleX, 2) + Math.Pow(slsY - sleY, 2)) * ps;
                        }
                    }
                    }

                    if (Progress != null) Progress.Report(ProgressPhase.Intersect, 65.0);
                    if (Progress != null) Progress.Report(ProgressPhase.Sort, 70.0);
                    List<object[]> sipCol = SortByDistance(ipCol);

                    // V3.33.0 · 缓冲带只负责「采得到」，不改变成果范围：
                    // 里程在 [0, L] 外的点连同高程一并丢弃，不进交点表、不出图、不进标尺、
                    // 也不参与端点补正。
                    double realLength = ProfileRangePolicy.RealLength(profileCoords, ps);
                    List<object[]> inRange = new List<object[]>();
                    int bufferedCount = 0;
                    foreach (var e in sipCol)
                    {
                        if (!ProfileRangePolicy.IsInside(Convert.ToDouble(e[3]), realLength))
                        {
                            bufferedCount++;
                            continue;
                        }
                        inRange.Add(e);
                    }
                    if (bufferedCount > 0)
                        Utils.Logger.Info("缓冲带交点未进成果表：" + bufferedCount +
                            " 个（真实里程 0~" + realLength.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + "）");
                    sipCol = inRange;

                    int dfi = 0, pfi = 0;
                    foreach (var elem in sipCol)
                    {
                        VbaPointData spd = new VbaPointData();
                        spd.X = Convert.ToDouble(elem[0]);
                        spd.Y = Convert.ToDouble(elem[1]);
                        spd.Distance = Convert.ToDouble(elem[3]);
                        spd.Handle = elem[4].ToString();
                        spd.Elevation = Convert.ToDouble(elem[5]);
                        spd.ColorIndex = Convert.ToInt32(elem[6]);
                        spd.Lor = Convert.ToInt32(elem[7]);

                        string typeStr = elem[2].ToString();
                        double rawElev = Convert.ToDouble(elem[5]);
                        // V3.5.0：点是否真的带高程值，只在这里判一次；
                        // 后续成图、导出、逐实体验证都消费这个字段，不再靠 label 字符串猜。
                        bool hasElevation = PointLabelPolicy.HasElevationValue(rawElev, _lastUcsZ);
                        spd.HasElevationValue = hasElevation;
                        // V3.6.1：兼容旧 8 元素点数组（例如外接调用者构造的点）。
                        string sourceTag = elem.Length > 8 && elem[8] != null ? elem[8].ToString() : "";
                        switch (typeStr)
                        {
                            case "IN":
                                spd.Classification = PointClassification.INO;
                                spd.Label = "";
                                spd.LabelSource = sourceTag == "" ? "IN" : sourceTag;
                                spd.Elevation = rawElev;
                                break;
                            case "DZ":
                                dfi++;
                                spd.Classification = PointClassification.DZD;
                                spd.Label = "dz" + dfi;
                                spd.LabelSource = sourceTag == "" ? "DZ" : sourceTag;
                                spd.Elevation = rawElev;
                                break;
                            case "PM":
                                spd.Classification = PointClassification.PMD;
                                spd.LabelSource = sourceTag == "" ? "PM" : sourceTag;
                                spd.Elevation = rawElev;
                                // 来自平峒线图层的 PM 是用户显式指定的，按原 VBA Case PMD
                                // 无条件写 pmN；只有「0 值点全按平峒」产生的 PM 才受
                                // RequireZeroElevationForPmLabel 约束。
                                bool fromAditLayer = sourceTag == "PM_LAYER";
                                if (fromAditLayer || PointLabelPolicy.ShouldLabelPm(
                                        PointSemantic.Adit, hasElevation,
                                        _activeOptions.RequireZeroElevationForPmLabel))
                                {
                                    pfi++;
                                    spd.Label = "pm" + pfi;
                                }
                                else
                                {
                                    spd.Label = "";
                                    Utils.Logger.Debug("PM 点带真实高程值，按规则不写 pm 标注；" +
                                        "Elev=" + rawElev.ToString("F2", System.Globalization.CultureInfo.InvariantCulture));
                                }
                                break;
                            case "ZK":
                                spd.Classification = PointClassification.ZKD;
                                // 原 VBA 用块属性里的孔号作标注；V3.6.0 固定写 "zk"。
                                spd.Label = sourceTag != "" ? sourceTag : "zk";
                                spd.LabelSource = "ZK";
                                spd.Elevation = rawElev;
                                break;
                            default:
                                double elev;
                                if (double.TryParse(typeStr, out elev))
                                {
                                    spd.Classification = PointClassification.DXD;
                                    spd.Label = "";
                                    spd.LabelSource = sourceTag == "" ? "DXD" : sourceTag;
                                    spd.Elevation = elev;
                                }
                                else
                                {
                                    spd.Classification = PointClassification.INO;
                                    spd.Label = "";
                                    spd.LabelSource = "IN";
                                    spd.Elevation = rawElev;
                                }
                                break;
                        }

                        Utils.Logger.Debug($"点分类: Dist={spd.Distance:F2}, Elev={spd.Elevation:F2}, Class={spd.Classification}, TypeStr={typeStr}");
                        result.Add(spd);
                    }

                    tr.Commit();
                    Utils.Logger.Info($"交点计算完成: {result.Count}个点");
                }
            }
            catch (Exception ex)
            {
                // V3.41.0 / G-15：异常不再被静默吞掉——显式标记，交调用方判为部分结果。
                LastHadError = true;
                Utils.Logger.Error("ExecuteInciSepL 执行异常", ex);
            }
            finally
            {
                // 克隆出来的曲线不入库，必须显式释放，否则大块地形图会留下大量托管包装对象。
                if (_scanner != null) { _scanner.Dispose(); _scanner = null; }
            }

            return result;
        }

        /// <summary>
        /// N9 脊线单趟采集：把曲线剖面线（>2 顶点）的逐段微循环，改为「整条脊线 Polyline + 一次性走廊围栏选择 +
        /// 每条曲线只 IntersectWith 一次」。里程由距离脊线 ArcLengthAt 给出，与 legacy 逐段法里程语义等价
        /// （extendDistance=0 时逐位相等）。仅在 UseSpineScan 开启且未启用块/外部参照嵌套扫描时由调用方进入，
        /// legacy 逐段法全路径保持不变。
        /// </summary>
        private void CollectViaSpine(Transaction tr, BlockTableRecord ms, List<Point3d> vertices,
            double extendDistance, double ps, List<object[]> ipCol,
            LayerSelectionMode selectionMode, string terrainLayers, string geologyLayers, string aditLayers,
            ZeroElevationMode zeroMode, double ucsZ, bool legacyFallback)
        {
            if (Progress != null && Progress.Cancelled) return;

            try
            {
                // 构造两端各外扩 extendDistance 的脊线顶点（与 legacy 每段外扩等价，仅收拢为全局两端）。
                List<Point3d> spineVerts = new List<Point3d>(vertices.Count + 2);
                if (extendDistance > 0 && vertices.Count >= 2)
                {
                    Point3d a = vertices[0], b = vertices[1];
                    double dx = b.X - a.X, dy = b.Y - a.Y;
                    double len = Math.Sqrt(dx * dx + dy * dy);
                    if (len > 1e-9) { dx /= len; dy /= len; }
                    spineVerts.Add(new Point3d(a.X - dx * extendDistance, a.Y - dy * extendDistance, a.Z));
                    for (int i = 0; i < vertices.Count; i++) spineVerts.Add(vertices[i]);
                    Point3d c = vertices[vertices.Count - 2], d = vertices[vertices.Count - 1];
                    double ex = d.X - c.X, ey = d.Y - c.Y;
                    double elen = Math.Sqrt(ex * ex + ey * ey);
                    if (elen > 1e-9) { ex /= elen; ey /= elen; }
                    spineVerts.Add(new Point3d(d.X + ex * extendDistance, d.Y + ey * extendDistance, d.Z));
                }
                else
                {
                    for (int i = 0; i < vertices.Count; i++) spineVerts.Add(vertices[i]);
                }

                // V3.13.0：面板此前对任意 Curve 一律按 0.25 图面单位重采样，
                // 一条 226.85 的线会变成 909 个顶点，随后每条候选曲线都要与这
                // 909 段求交。共线抽稀是零几何误差的，折线形状与累计里程逐位不变。
                int spineBefore = spineVerts.Count;
                spineVerts = SimplifySpineVertices(spineVerts);
                if (spineBefore != spineVerts.Count)
                {
                    Utils.Logger.Info($"脊线共线抽稀：{spineBefore} -> {spineVerts.Count} 顶点（零几何误差）");
                }
                ProfileSpine profileSpine = new ProfileSpine(spineVerts);

                // V3.13.0：脊线只用于求交，不再 AppendEntity 到模型空间再 Erase。
                // 写库/删除会污染 Undo 记录并触发图形重生成，属于纯多余操作。
                using (Polyline spine = BuildSpinePolyline(spineVerts, _profileXYZ))
                {
                    double halfWidth = extendDistance > 0 ? extendDistance : 1.0;
                    List<Point3d> corridorPts = ProfileSpine.BuildCorridorPolygon(spineVerts, halfWidth);
                    Point3dCollection corridor = new Point3dCollection();
                    foreach (Point3d p in corridorPts) corridor.Add(p);

                    if (selectionMode == LayerSelectionMode.Mixed)
                    {
                        List<ObjectId> ids = SelectCorridorCurves(LayerSelectionPolicy.Wildcard, corridor, legacyFallback);
                        ProcessSelection(tr, ms, ids, 0, 0, ps, spine, ipCol, 100, 1.0, 0, zeroMode, ucsZ, 0, profileSpine, extendDistance);
                    }
                    else
                    {
                        if (selectionMode == LayerSelectionMode.EmptyByLayer && !legacyFallback)
                        {
                            _editor.WriteMessage(UiNoticeText.CommandPrefix + UiNoticeText.EmptyLayerNames);
                        }
                        List<ObjectId> tIds = SelectCorridorCurves(terrainLayers, corridor, legacyFallback);
                        ProcessSelection(tr, ms, tIds, 0, 0, ps, spine, ipCol, 0, 1.0, 0, zeroMode, ucsZ, 0, profileSpine, extendDistance);
                        List<ObjectId> gIds = SelectCorridorCurves(geologyLayers, corridor, legacyFallback);
                        ProcessSelection(tr, ms, gIds, 0, 0, ps, spine, ipCol, 2, 1.0, 0, zeroMode, ucsZ, 0, profileSpine, extendDistance);
                        List<ObjectId> aIds = SelectCorridorCurves(aditLayers, corridor, legacyFallback);
                        ProcessSelection(tr, ms, aIds, 0, 0, ps, spine, ipCol, 1, 1.0, 0, zeroMode, ucsZ, 0, profileSpine, extendDistance);
                    }

                    // 钻孔：一次窗口选择（spine 端点即外扩起止）。sspTl 仅作退化兜底。
                    double[] sspTl = new double[12];
                    SearchBoreholes(tr, ms, sspTl, 0, 0, ps, spine, ipCol, ucsZ, 1.0, zeroMode, 0, profileSpine, extendDistance);
                }
            }
            catch (System.Exception ex)
            {
                Utils.Logger.Error("CollectViaSpine 执行异常", ex);
            }
        }

        /// <summary>
        /// V3.13.0：按 CAD-free 纯函数给出的保留索引删除严格共线点，保留原始 Z 值。
        /// 只删「与前后保留点共线且不回头」的点，折线形状、累计里程、任意 x 处的 y 都不变。
        /// </summary>
        private static List<Point3d> SimplifySpineVertices(List<Point3d> verts)
        {
            if (verts == null || verts.Count <= 2) return verts;
            double[] xs = new double[verts.Count];
            double[] ys = new double[verts.Count];
            for (int i = 0; i < verts.Count; i++)
            {
                xs[i] = verts[i].X;
                ys[i] = verts[i].Y;
            }
            int[] keep = ProfileLineGeometry.CollinearKeepIndices(
                xs, ys, ProfileLineGeometry.DefaultCollinearTolerance);
            if (keep == null || keep.Length < 2 || keep.Length == verts.Count) return verts;
            List<Point3d> result = new List<Point3d>(keep.Length);
            foreach (int i in keep) result.Add(verts[i]);
            return result;
        }

        /// <summary>
        /// N9：由脊线顶点构造一条（未加入数据库的）脊线 Polyline，供整条单趟 IntersectWith。
        /// V369 / C-P0-3 · 当剖面线沿程 Z 变化时，用显式记录的分段 Z 计算脊线高程基准；
        /// 求交仍走 XY 投影 + 独立高程语义，不改变 Z=0 黄金路径的逐位结果。
        /// </summary>
        private static Polyline BuildSpinePolyline(List<Point3d> vertices, double[] profileXYZ)
        {
            Polyline pl = new Polyline();
            pl.SetDatabaseDefaults();
            if (vertices != null)
            {
                for (int i = 0; i < vertices.Count; i++)
                {
                    pl.AddVertexAt(i, new Point2d(vertices[i].X, vertices[i].Y), 0, 0, 0);
                }
                if (vertices.Count >= 2 && ProfileZAxis.HasVariableZ(profileXYZ))
                {
                    Point3d a = vertices[0], b = vertices[vertices.Count - 1];
                    pl.Elevation = ProfileZAxis.SampleMidZ(profileXYZ, a.X, a.Y, b.X, b.Y, 0);
                }
            }
            return pl;
        }

        /// <summary>N9：沿走廊多边形用与 SelectEntity 同一套图层判定做一次围栏选择（取代逐段选择）。</summary>
        private List<ObjectId> SelectCorridorCurves(string layerName, Point3dCollection corridor, bool legacyFallback)
        {
            List<ObjectId> ids = new List<ObjectId>();
            // V3.13.0：List.Contains 在候选上千条时是 O(n^2)，换成哈希去重。
            HashSet<ObjectId> seenIds = new HashSet<ObjectId>();
            string normalized = LayerSelectionPolicy.NormalizeFilter(layerName, legacyFallback);
            if (LayerSelectionPolicy.ShouldSkip(normalized)) return ids;

            TypedValue[] unfiltered = new TypedValue[]
            {
                new TypedValue((int)DxfCode.Start, "*LINE,ARC,CIRCLE,ELLIPSE")
            };

            if (LayerSelectionPolicy.ShouldUseUnfilteredSelection(normalized))
            {
                return SelectCrossingPolygon(unfiltered, corridor);
            }

            foreach (string ln in LayerSelectionPolicy.SplitLayers(normalized))
            {
                if (LayerSelectionPolicy.IsWildcard(ln))
                {
                    foreach (ObjectId id in SelectCrossingPolygon(unfiltered, corridor))
                    {
                        if (seenIds.Add(id)) ids.Add(id);
                    }
                }
                else
                {
                    TypedValue[] filterValues = new TypedValue[]
                    {
                        new TypedValue((int)DxfCode.Start, "*LINE,ARC,CIRCLE,ELLIPSE"),
                        new TypedValue((int)DxfCode.LayerName, ln)
                    };
                    foreach (ObjectId id in SelectCrossingPolygon(filterValues, corridor))
                    {
                        if (seenIds.Add(id)) ids.Add(id);
                    }
                }
            }
            return ids;
        }

        private double[] GenerateSelectionPolygon(double slsX, double slsY, double sleX, double sleY, double angle, double setd)
        {
            double[] sspTl = new double[12];

            double polygonWidth = setd;
            if (polygonWidth <= 0)
            {
                polygonWidth = 1.0;
            }

            double pt1X = slsX + Math.Cos(angle + Math.PI / 2) * polygonWidth;
            double pt1Y = slsY + Math.Sin(angle + Math.PI / 2) * polygonWidth;
            sspTl[0] = pt1X; sspTl[1] = pt1Y; sspTl[2] = 0;

            double pt2X = sleX + Math.Cos(angle + Math.PI / 2) * polygonWidth;
            double pt2Y = sleY + Math.Sin(angle + Math.PI / 2) * polygonWidth;
            sspTl[3] = pt2X; sspTl[4] = pt2Y; sspTl[5] = 0;

            double pt3X = sleX + Math.Cos(angle - Math.PI / 2) * polygonWidth;
            double pt3Y = sleY + Math.Sin(angle - Math.PI / 2) * polygonWidth;
            sspTl[6] = pt3X; sspTl[7] = pt3Y; sspTl[8] = 0;

            double pt4X = slsX + Math.Cos(angle - Math.PI / 2) * polygonWidth;
            double pt4Y = slsY + Math.Sin(angle - Math.PI / 2) * polygonWidth;
            sspTl[9] = pt4X; sspTl[10] = pt4Y; sspTl[11] = 0;

            return sspTl;
        }

        private List<object[]> SortByDistance(List<object[]> ipCol)
        {
            List<object[]> sipCol = new List<object[]>();
            if (ipCol.Count == 0) return sipCol;

            sipCol.AddRange(ipCol);
            sipCol.Sort((a, b) =>
            {
                double distA = Convert.ToDouble(a[3]);
                double distB = Convert.ToDouble(b[3]);
                return distA.CompareTo(distB);
            });

            return sipCol;
        }

        private void SelectEntity(Transaction tr, BlockTableRecord ms,
            double[] sspTl, double slsX, double slsY, double ps, Polyline sl, List<object[]> ipCol,
            string layerName, int nx, double zh, int extOption, ZeroElevationMode zeroMode, double ucsZ,
            double accumulatedLength, bool legacyFallback = false)
        {
            // V3.5.0：空图层名 != 通配全选。原 VBA 里只有 "*" 才是全选，
            // 空的过滤器值 8="" 选不到实体。V3.4.0 把两者混为一谈，造成三倍点集。
            string normalized = LayerSelectionPolicy.NormalizeFilter(layerName, legacyFallback);
            if (LayerSelectionPolicy.ShouldSkip(normalized))
            {
                Utils.Logger.Debug("图层过滤器为空，本次跳过选择（不做全选，nx=" + nx + "）");
                return;
            }

            List<ObjectId> selectedIds = new List<ObjectId>();
            HashSet<ObjectId> seenSelected = new HashSet<ObjectId>();

            Point3dCollection polygon = new Point3dCollection();
            for (int i = 0; i < sspTl.Length; i += 3)
            {
                polygon.Add(new Point3d(sspTl[i], sspTl[i + 1], sspTl[i + 2]));
            }

            // 旧实现只有 "*LINE"：ARC / CIRCLE / ELLIPSE 不以 "LINE" 结尾会被过滤掉，
            // 圆弧等高线与圆形构筑物会凭空少点。保留 V3.4.0 已修好的完整类型表。
            TypedValue[] unfiltered = new TypedValue[]
            {
                new TypedValue((int)DxfCode.Start, "*LINE,ARC,CIRCLE,ELLIPSE")
            };

            if (LayerSelectionPolicy.ShouldUseUnfilteredSelection(normalized))
            {
                selectedIds = SelectCrossingPolygon(unfiltered, polygon);
            }
            else
            {
                string[] layers = LayerSelectionPolicy.SplitLayers(normalized);
                foreach (string ln in layers)
                {
                    List<ObjectId> batch;
                    if (LayerSelectionPolicy.IsWildcard(ln))
                    {
                        batch = SelectCrossingPolygon(unfiltered, polygon);
                    }
                    else
                    {
                        TypedValue[] filterValues = new TypedValue[]
                        {
                            new TypedValue((int)DxfCode.Start, "*LINE,ARC,CIRCLE,ELLIPSE"),
                            new TypedValue((int)DxfCode.LayerName, ln)
                        };
                        batch = SelectCrossingPolygon(filterValues, polygon);
                    }
                    // 多个图层名可能同时匹配同一实体；不去重会再次产生重复交点。
                    foreach (ObjectId id in batch)
                    {
                        if (seenSelected.Add(id)) selectedIds.Add(id);
                    }
                }
            }

            ProcessSelection(tr, ms, selectedIds, slsX, slsY, ps, sl, ipCol, nx, zh, extOption, zeroMode, ucsZ, accumulatedLength);
        }

        private List<ObjectId> SelectCrossingPolygon(TypedValue[] filterValues, Point3dCollection polygon)
        {
            List<ObjectId> ids = new List<ObjectId>();

            try
            {
                SelectionFilter filter = new SelectionFilter(filterValues);
                PromptSelectionResult result = _editor.SelectCrossingPolygon(polygon, filter);

                if (result.Status == PromptStatus.OK)
                {
                    foreach (SelectedObject so in result.Value)
                    {
                        if (!so.ObjectId.IsErased && so.ObjectId != _sectionLineId)
                        {
                            ids.Add(so.ObjectId);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                // 选择失败时原实现静默返回空，用户只看到"0 个点"却无从判断原因。
                Utils.Logger.Warning($"穿越多边形选择失败：{ex.Message}");
            }

            return ids;
        }

        /// <summary>
        /// 处理块 / 外部参照内变换后的曲线，以及按搜索宽度投影的高程点。
        /// 与顶层选择集的结果进入同一个 ipCol，之后同样走 SortByDistance，点序规则一致。
        /// </summary>
        private void ProcessNested(Polyline sl, double slsX, double slsY, double sleX, double sleY,
            double ps, List<object[]> ipCol, ZeroElevationMode zeroMode, double ucsZ, double accumulated)
        {
            if (_scanner == null || sl == null) return;

            // N10 分块裁剪：当前剖面段（sls→sle）的 2D XY 包围盒；曲线包围盒不与其重叠则必不相交，跳过求交。
            double segMinX = Math.Min(slsX, sleX), segMaxX = Math.Max(slsX, sleX);
            double segMinY = Math.Min(slsY, sleY), segMaxY = Math.Max(slsY, sleY);
            CorridorCull.Box2 segBox = new CorridorCull.Box2(segMinX, segMinY, segMaxX, segMaxY);

            for (int ci = 0; ci < _scanner.Curves.Count; ci++)
            {
                ScannedCurve sc = _scanner.Curves[ci];
                Curve curve = sc.Curve;
                if (curve == null) continue;
                if (!sc.BBox.Overlaps(segBox, CorridorCull.Tolerance)) continue;
                double ze = GetCurveElevation(curve);
                // 求交基准保持原几何行为；交点高程按局部几何采样。
                sl.Elevation = IntersectionBaselineZ(curve);

                Point3dCollection hits = new Point3dCollection();
                try
                {
                    curve.IntersectWith(sl, (Intersect)0, hits, IntPtr.Zero, IntPtr.Zero);
                }
                catch (System.Exception ex)
                {
                    Utils.Logger.Debug("块内曲线求交失败：" + ex.Message);
                    continue;
                }

                for (int k = 0; k < hits.Count; k++)
                {
                    Point3d pt = hits[k];
                    double sampled = CurveElevationSampler.At(curve, pt);
                    double baseZ = CurveElevationPolicy.IsUsable(sampled) ? sampled : ze;
                    double elev = ResolvePointElevation(pt, baseZ);
                    ProcessIntersectionPoint(ipCol, pt, elev, slsX, slsY, ps, 0, 1.0, ucsZ,
                        zeroMode, sc.Handle, sc.ColorIndex, accumulated);
                }
            }

            if (!_activeOptions.UseElevationPoints || _scanner.ElevationPoints.Count == 0) return;

            List<PlanarPoint> line = new List<PlanarPoint>
            {
                new PlanarPoint(slsX, slsY),
                new PlanarPoint(sleX, sleY)
            };
            double width = _activeOptions.PointSearchWidth;
            List<ElevationPointSample> samples =
                PlanarGeometry.SelectWithinWidth(_scanner.ElevationPoints, line, width);

            for (int i = 0; i < samples.Count; i++)
            {
                ElevationPointSample s = samples[i];
                string key = s.Handle ?? "";
                if (!_addedSampleHandles.Add(key)) continue;

                ProjectionResult pr = PlanarGeometry.ProjectToPolyline(s.Position, line);
                if (!pr.Valid) continue;

                object[] elem = new object[9];
                elem[0] = s.Position.X;
                elem[1] = s.Position.Y;
                elem[2] = s.Elevation - ucsZ;   // 数值型类型串 = 地形点
                elem[3] = pr.DistanceAlong * ps + accumulated;
                elem[4] = string.IsNullOrEmpty(key) ? "ELEVPT" : key;
                elem[5] = s.Elevation;
                elem[6] = 0;
                elem[7] = 0;
                elem[8] = "ELEVPT";
                ipCol.Add(elem);
            }
        }

        /// <summary>
        /// V3.32.2 · 单一高程真源：块内/外部参照内曲线与顶层曲线共用同一采样器。
        /// 旧实现只读 Polyline.Elevation，顶点带 Z 的二维多段线与旧式 Polyline2d 都会丢高程。
        /// </summary>
        private static double GetCurveElevation(Curve curve)
        {
            return CurveElevationSampler.Uniform(curve);
        }

        /// <summary>
        /// 求交用的几何基准 Z，保持原有行为，避免改变 IntersectWith 的三维求交结果。
        /// 与「交点高程语义」分离：后者统一走 CurveElevationSampler.At。
        /// </summary>
        private static double IntersectionBaselineZ(Curve curve)
        {
            if (curve == null) return 0;
            if (curve is Polyline pl) return pl.Elevation;
            if (curve is Polyline2d p2) return p2.Elevation;
            if (curve is Line line) return line.StartPoint.Z;
            if (curve is Arc arc) return arc.Center.Z;
            if (curve is Circle circle) return circle.Center.Z;
            if (curve is Ellipse ellipse) return ellipse.Center.Z;
            try { return curve.StartPoint.Z; }
            catch (System.Exception ex)
            {
                Utils.Logger.Debug("求交基准 Z 退回 0：" + ex.Message);
                return 0;
            }
        }

        /// <summary>Z≈0 时按「注记 → 邻近高程点 → 相邻等高线内插」回退；解析不出来就保持原值交给 zeroMode。</summary>
        private double ResolvePointElevation(Point3d pt, double ze)
        {
            if (_activeOptions.ZeroElevationStrategy == 0) return ze;
            if (!ElevationSourceResolver.IsZero(ze, ElevationSourceResolver.ZeroTolerance)) return ze;
            if (_scanner == null) return ze;

            double radius = _activeOptions.PointSearchWidth > 0 ? _activeOptions.PointSearchWidth : 10.0;
            double? fromText = FindNearestTextElevation(pt, radius);
            double? fromPoint = FindNearestPointElevation(pt, radius);
            double? fromInterp = FindNearestContourInterp(pt, radius);
            ElevationResolution r = ElevationSourceResolver.Resolve(ze, fromText, fromPoint, fromInterp);
            return r.HasValue ? r.Value : ze;
        }

        /// <summary>V3.21.0：相邻等高线内插——从扫描得到的等高线采样里取最近两条不同高程线距离加权内插。</summary>
        private double? FindNearestContourInterp(Point3d pt, double radius)
        {
            if (_scanner == null || _scanner.Contours == null || _scanner.Contours.Count < 2) return null;
            return ElevationSourceResolver.InterpolateBetweenContours(
                pt.X, pt.Y, _scanner.Contours, radius);
        }

        private double? FindNearestTextElevation(Point3d pt, double radius)
        {
            if (_scanner == null) return null;
            double best = double.MaxValue;
            double? value = null;
            for (int i = 0; i < _scanner.Texts.Count; i++)
            {
                ScannedText t = _scanner.Texts[i];
                double d = Utils.GeometryHelper.Distance2d(pt, t.Position);
                if (d > radius || d >= best) continue;
                double? parsed = ElevationSourceResolver.ParseElevationText(t.Content);
                if (!parsed.HasValue) continue;
                best = d;
                value = parsed.Value;
            }
            return value;
        }

        private double? FindNearestPointElevation(Point3d pt, double radius)
        {
            if (_scanner == null) return null;
            double best = double.MaxValue;
            double? value = null;
            for (int i = 0; i < _scanner.ElevationPoints.Count; i++)
            {
                ElevationPointSample s = _scanner.ElevationPoints[i];
                double dx = s.Position.X - pt.X;
                double dy = s.Position.Y - pt.Y;
                double d = Math.Sqrt(dx * dx + dy * dy);
                if (d > radius || d >= best) continue;
                best = d;
                value = s.Elevation;
            }
            return value;
        }

        private void ProcessSelection(Transaction tr, BlockTableRecord ms, List<ObjectId> ids,
            double slsX, double slsY, double ps, Polyline sl, List<object[]> ipCol, int nx, double zh,
            int extOption, ZeroElevationMode zeroMode, double ucsZ, double accumulatedLength,
            ProfileSpine distanceSpine = null, double extendDist = 0)
        {
            foreach (ObjectId entId in ids)
            {
                if (entId.IsErased) continue;
                if (entId == _sectionLineId) continue;

                Entity ent = tr.GetObject(entId, OpenMode.ForRead) as Entity;
                if (ent == null) continue;

                int colorIndex = ent.ColorIndex;
                if (colorIndex == 256)
                {
                    LayerTableRecord ltr = tr.GetObject(ent.LayerId, OpenMode.ForRead) as LayerTableRecord;
                    if (ltr != null) colorIndex = (int)ltr.Color.ColorIndex;
                }

                if (ent is Polyline3d || ent is Spline)
                {
                    Process3DEntity(tr, ms, ent, sl, slsX, slsY, ps, ipCol, nx, zh, ucsZ, extOption, zeroMode, colorIndex, accumulatedLength, distanceSpine, extendDist);
                    continue;
                }

                Curve curve = ent as Curve;
                if (curve == null) continue;

                // 求交基准 Z 保持原有几何行为，避免改变三维求交是否命中；
                // 交点高程语义改为按局部几何采样，二者职责分离。
                sl.Elevation = IntersectionBaselineZ(curve);

                Point3dCollection eplPt = new Point3dCollection();
                try
                {
                    curve.IntersectWith(sl, (Intersect)extOption, eplPt, IntPtr.Zero, IntPtr.Zero);
                }
                catch (Autodesk.AutoCAD.Runtime.Exception ex)
                {
                    // V366 / C-P1-4 · 实体级求交异常不再空吞：记录 Handle/ErrorStatus 并纳入完整性决策。
                    string handle = "<unknown>";
                    try { handle = ent.Handle.ToString(); }
                    catch (System.Exception ignoredEx)
                    { Utils.Logger.Debug(Utils.Logger.IgnoredExceptionPrefix + ignoredEx.Message); }
                    if (QpRuntime.LastScan != null) QpRuntime.LastScan.GeometryErrorCount++;
                    LastHadError = true;
                    Utils.Logger.Warning("等高线求交异常已跳过 Handle=" + handle +
                        " ErrorStatus=" + ex.ErrorStatus + "：" + ex.Message);
                    continue;
                }

                for (int fi = 0; fi < eplPt.Count; fi++)
                {
                    Point3d pt = eplPt[fi];
                    // V3.32.2 · 二维多段线顶点各自带 Z、旧式 Polyline2d 等情况，
                    // 不再把整线 Elevation（可能为 0）直接当成交点高程。
                    double elevation = CurveElevationSampler.At(curve, pt);
                    ProcessIntersectionPoint(ipCol, pt, elevation, slsX, slsY, ps, nx, zh, ucsZ, zeroMode, ent.Handle.ToString(), colorIndex, accumulatedLength, distanceSpine, extendDist);
                }
            }
        }

        private void Process3DEntity(Transaction tr, BlockTableRecord ms, Entity ent, Polyline sl,
            double slsX, double slsY, double ps, List<object[]> ipCol, int nx, double zh, double ucsZ,
            int extOption, ZeroElevationMode zeroMode, int colorIndex, double accumulatedLength,
            ProfileSpine distanceSpine = null, double extendDist = 0)
        {
            Curve curve = ent as Curve;
            if (curve == null) return;

            // 原实现把垂直探测线硬编码为 Z=0..100，矿山地形高程超过 100 m 时
            // 永远求不到交点，zValue 恒为 0。这里按曲线自身 Z 包围盒动态取范围。
            double zMin = -1.0;
            double zMax = 100.0;
            double curveZMid = 0.0;
            try
            {
                Extents3d ext = curve.GeometricExtents;
                double lo = Math.Min(ext.MinPoint.Z, ext.MaxPoint.Z) - 1.0;
                double hi = Math.Max(ext.MinPoint.Z, ext.MaxPoint.Z) + 1.0;
                if (hi > lo)
                {
                    zMin = lo;
                    zMax = hi;
                    curveZMid = (ext.MinPoint.Z + ext.MaxPoint.Z) / 2.0;
                }
            }
            catch (System.Exception ex)
            {
                Utils.Logger.Debug("三维曲线包围盒不可用，保留保守 Z 范围：" + ex.Message);
            }

            // V3.41.0 / G-04 · 在 XY 投影平面求交：把剖线临时抬到曲线 Z 范围中点，
            // 恒定 Z=500 的 3D 等高线/样条才会产生应有的 XY 穿越点；Z=0 固定剖线会整段漏采。
            // 原 sl.Elevation=0 强制穿过 Z=0，非零高程实体不产生交点。
            double savedElevation = sl.Elevation;
            sl.Elevation = curveZMid;
            Point3dCollection eplPt = new Point3dCollection();
            try
            {
                curve.IntersectWith(sl, (Intersect)extOption, eplPt, IntPtr.Zero, IntPtr.Zero);
            }
            catch (Exception ex)
            {
                Utils.Logger.Debug($"3D 曲线求交失败：{ex.Message}");
            }
            finally
            {
                sl.Elevation = savedElevation;  // 恢复剖线，避免污染后续实体求交
            }

            for (int fi = 0; fi < eplPt.Count; fi++)
            {
                Point3d pt = eplPt[fi];
                double zValue = 0;

                // 临时探测线只作几何运算，不再 AppendEntity 到模型空间后 Erase：
                // 那样每个交点都会往用户图纸里塞一条已删除实体，Undo 记录与数据库都会膨胀。
                using (Line l3d = new Line(new Point3d(pt.X, pt.Y, zMin), new Point3d(pt.X, pt.Y, zMax)))
                {
                    Point3dCollection zPts = new Point3dCollection();
                    try
                    {
                        curve.IntersectWith(l3d, Intersect.OnBothOperands, zPts, IntPtr.Zero, IntPtr.Zero);
                        if (zPts.Count > 0)
                            zValue = zPts[0].Z;
                    }
                    catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug(CadSectionTool.Utils.Logger.IgnoredExceptionPrefix + ignoredEx.Message); }
                }

                ProcessIntersectionPoint(ipCol, pt, zValue, slsX, slsY, ps, nx, zh, ucsZ, zeroMode, ent.Handle.ToString(), colorIndex, accumulatedLength, distanceSpine, extendDist);
            }
        }

        private void ProcessIntersectionPoint(List<object[]> ipCol, Point3d pt,
            double elevation, double slsX, double slsY, double ps, int nx, double zh, double ucsZ,
            ZeroElevationMode zeroMode, string handle, int colorIndex, double accumulatedLength,
            ProfileSpine distanceSpine = null, double extendDist = 0)
        {
            if (double.IsNaN(elevation) || double.IsInfinity(elevation))
            {
                Utils.Logger.Warning($"ProcessIntersectionPoint: 无效高程值 {elevation}，跳过此点");
                return;
            }

            object[] ipElmnt = new object[9];
            ipElmnt[0] = pt.X;
            ipElmnt[1] = pt.Y;
            ipElmnt[5] = elevation;
            ipElmnt[6] = colorIndex;
            ipElmnt[7] = 0;
            // V3.6.1：第 9 位记录「这个点是怎么来的」。此前成图器只能靠
            // label 字符串猜语义，导致来自平峒线图层的 PM 与 0 值点一刀切产生的 PM
            // 无法区分，用户也就没法单独选择地质点 / 平峒点 / 钻孔点。
            ipElmnt[8] = "";

            // V3.5.0：与原 VBA 相同的「有没有真实高程值」判定，
            // 分类段用同一个纯函数，避免求交与标注两处各写一套容差。
            bool isZeroElevation = !PointLabelPolicy.HasElevationValue(elevation, ucsZ);

            switch (nx)
            {
                case 2:
                    // 原 VBA Case DZD：无条件 "DZ"，不看高程值。
                    ipElmnt[2] = "DZ";
                    ipElmnt[8] = "DZ_LAYER";
                    break;
                case 1:
                    // 原 VBA Case PMD：无条件 "PM"。PM 编号应当来自平峒线图层，
                    // 而不是「Z≈0」这个数值判定。
                    ipElmnt[2] = "PM";
                    ipElmnt[8] = "PM_LAYER";
                    break;
                case 0:
                    // 原 VBA Case DXD：IPELMNT(2) = (ZE - UCSZ) * ZH，无条件给数值。
                    // V3.6.1 曾把 nx=0 与 nx=100 分开，让按图层选中的地形线 0 值点固定
                    // 当「高程 0 的地形点」（DXD_LAYER）、无视面板上的 0 高程处理模式；
                    // 但这与「一次混合选择」（nx=100）口径分叉，导致用户选了
                    // 「0 高程点处理 = 全部作为地质点（DZ）」后，按图层选线采来的 0 值点
                    // 却绕过了 zeroMode、既不标 dzN 也不入折线，表现为「偶尔部分地质点不标注」。
                    // V3.50.0 统一口径：有真实高程值的地形点仍走 DXD_LAYER；
                    // 0 值点（无高程值）与 nx=100 共用 FillZeroElevationSemantics，
                    // 两条采集路径对 0 值点的去向物理上完全同源，杜绝再次分叉。
                    if (!isZeroElevation)
                    {
                        ipElmnt[2] = elevation - ucsZ;
                        ipElmnt[8] = "DXD_LAYER";
                    }
                    else
                    {
                        FillZeroElevationSemantics(ipElmnt, elevation, ucsZ, zeroMode);
                    }
                    break;
                default:
                    // nx=100：一次混合选择 "*"，0 值点走 0 高程处理模式。
                    if (!isZeroElevation)
                    {
                        ipElmnt[2] = elevation - ucsZ;
                        ipElmnt[8] = "DXD";
                    }
                    else
                    {
                        FillZeroElevationSemantics(ipElmnt, elevation, ucsZ, zeroMode);
                    }
                    break;
            }

            // V3.33.0 · 里程基准：真实剖面起点 = 0、终点 = L。
            // 脊线 ArcLengthAt 是对「两端各外扩 extendDist 的脊线」量的弧长，
            // 真实起点处读数为 extendDist，因此只扣一次外扩偏移即为 0；
            // 旧公式扣 2 次会把真实起点错写成 -extendDist，导致成果图横向多出缓冲。
            // legacy 逐段路径 dist(pt,外扩段起点)·ps + (xlh - extendDist·ps) 本来就是 0~L，保持不变。
            double distance;
            if (distanceSpine != null)
                distance = (distanceSpine.ArcLengthAt(pt) - extendDist) * ps;
            else
                distance = Math.Sqrt(Math.Pow(pt.X - slsX, 2) + Math.Pow(pt.Y - slsY, 2)) * ps + accumulatedLength;
            ipElmnt[3] = distance;
            ipElmnt[4] = handle;

            // V3.41.0 / G-09 · legacy 逐段法折点重复点去重（N9 脊线法不产生此类重复，跳过）。
            // 只与上一落账点比，里程/Handle/高程全同才跳过，避免误删真实同里程点。
            if (distanceSpine == null && !_intersectionDedup.TryAdd(distance, handle, elevation))
                return;

            ipCol.Add(ipElmnt);
        }

        /// <summary>
        /// V3.50.0 · 0 高程（无高程值）点的唯一语义填充，供 nx=0（按地形图层选线）
        /// 与 nx=100（一次混合选择）共用。把去向完全收敛到 PointLabelPolicy.ResolveZero，
        /// 保证「按图层分别选线」与「一次混合选择」对 0 值点的处理口径一致：
        /// 忽略→IN/ZERO_IGNORED、全部作为地质点→DZ/ZERO_GEOLOGY（下游写 dzN）、
        /// 全部作为平峒点→PM/ZERO_ADIT、全部作为地形点→保留高程值/ZERO_TERRAIN。
        /// </summary>
        private static void FillZeroElevationSemantics(object[] ipElmnt, double elevation,
            double ucsZ, ZeroElevationMode zeroMode)
        {
            switch (PointLabelPolicy.ResolveZero((int)zeroMode))
            {
                case PointSemantic.Invalid:
                    ipElmnt[2] = "IN";
                    ipElmnt[8] = "ZERO_IGNORED";
                    break;
                case PointSemantic.Geology:
                    ipElmnt[2] = "DZ";
                    ipElmnt[8] = "ZERO_GEOLOGY";
                    break;
                case PointSemantic.Adit:
                    ipElmnt[2] = "PM";
                    ipElmnt[8] = "ZERO_ADIT";
                    break;
                default:
                    ipElmnt[2] = elevation - ucsZ;
                    ipElmnt[8] = "ZERO_TERRAIN";
                    break;
            }
        }

        private void SearchBoreholes(Transaction tr, BlockTableRecord ms,
            double[] sspTl, double slsX, double slsY, double ps, Polyline sl, List<object[]> ipCol,
            double ucsZ, double zh, ZeroElevationMode zeroMode, double accumulatedLength,
            ProfileSpine distanceSpine = null, double extendDist = 0)
        {
            // V3.6.1：钻孔采集参数改由 QP 定稿链的 options 提供。
            // 旧实现直接读 SettingsService.Instance.Current，QP 命令链既没有界面入口、
            // 也没有办法把用户在面板里的选择带进来，等于「钻孔点的选择没有了」。
            Utils.QpProfileOptions options = _activeOptions ?? Utils.QpProfileOptions.Final();
            if (!options.BoreholeEnabled || string.IsNullOrWhiteSpace(options.BoreholeBlockName))
                return;

            double searchRadius = options.BoreholeSearchRadius;
            if (double.IsNaN(searchRadius) || double.IsInfinity(searchRadius) || searchRadius <= 0)
                searchRadius = 10.0;

            // 原 VBA：ZKFW = CDbl(txtZKFW) / PS，用钻孔搜索范围单独构造一个窄窗口，
            // 不借用外扩距离 SETD 的窗口。C# 旧实现复用了 sspTl，导致搜索范围设置无效。
            Point3dCollection polygon = new Point3dCollection();
            try
            {
                Point3d a = sl.StartPoint;
                Point3d b = sl.EndPoint;
                Vector3d dir = b - a;
                if (dir.Length > 1e-9)
                {
                    dir = dir.GetNormal();
                    double half = searchRadius / (ps > 0 ? ps : 1.0);
                    double nx = -dir.Y * half, ny = dir.X * half;
                    polygon.Add(new Point3d(a.X + nx, a.Y + ny, 0));
                    polygon.Add(new Point3d(b.X + nx, b.Y + ny, 0));
                    polygon.Add(new Point3d(b.X - nx, b.Y - ny, 0));
                    polygon.Add(new Point3d(a.X - nx, a.Y - ny, 0));
                }
            }
            catch (System.Exception ex)
            {
                Utils.Logger.Debug("钻孔窗口构造失败，退回外扩窗口：" + ex.Message);
            }
            if (polygon.Count == 0)
            {
                for (int i = 0; i < sspTl.Length; i += 3)
                    polygon.Add(new Point3d(sspTl[i], sspTl[i + 1], sspTl[i + 2]));
            }

            TypedValue[] filterValues = new TypedValue[]
            {
                new TypedValue((int)DxfCode.Start, "INSERT"),
                new TypedValue((int)DxfCode.BlockName, options.BoreholeBlockName)
            };

            try
            {
                SelectionFilter filter = new SelectionFilter(filterValues);
                PromptSelectionResult result = _editor.SelectCrossingPolygon(polygon, filter);

                if (result.Status == PromptStatus.OK)
                {
                    foreach (SelectedObject so in result.Value)
                    {
                        if (so.ObjectId.IsErased) continue;

                        BlockReference br = tr.GetObject(so.ObjectId, OpenMode.ForRead) as BlockReference;
                        if (br == null) continue;

                        Point3d position = br.Position;
                        // 折线剖面时里程必须加上前面各段的累计长度，
                        // 否则第 2 段之后的钻孔全部落在第一段的里程区间里。
                        // V3.33.0 · 与交点同一里程基准：扣一次外扩偏移，真实起点为 0。
                        double distance;
                        if (distanceSpine != null)
                            distance = (distanceSpine.ArcLengthAt(position) - extendDist) * ps;
                        else
                            distance = Math.Sqrt(Math.Pow(position.X - slsX, 2) + Math.Pow(position.Y - slsY, 2)) * ps
                                      + accumulatedLength;

                        int colorIndex = br.ColorIndex;

                        // 原 VBA ZKARA(1)=孔号 / ZKARA(0)=孔口高程，V3.6.0 全丢了。
                        List<string> tags = new List<string>();
                        List<string> values = new List<string>();
                        try
                        {
                            foreach (ObjectId attId in br.AttributeCollection)
                            {
                                AttributeReference ar = tr.GetObject(attId, OpenMode.ForRead) as AttributeReference;
                                if (ar == null) continue;
                                tags.Add(ar.Tag ?? "");
                                values.Add(ar.TextString ?? "");
                            }
                        }
                        catch (System.Exception attEx)
                        {
                            Utils.Logger.Debug("钻孔块属性读取失败：" + attEx.Message);
                        }

                        BoreholeReadResult info = BoreholeAttributePolicy.Read(tags, values);
                        double elevation = info.HasCollarElevation ? info.CollarElevation : position.Z;

                        object[] ipElmnt = new object[9];
                        ipElmnt[0] = position.X;
                        ipElmnt[1] = position.Y;
                        ipElmnt[2] = "ZK";
                        ipElmnt[3] = distance;
                        ipElmnt[4] = br.Handle.ToString();
                        ipElmnt[5] = elevation;
                        ipElmnt[6] = colorIndex;
                        ipElmnt[7] = 0;
                        ipElmnt[8] = info.HoleId;   // 分类段把它写成点标签（孔号）

                        ipCol.Add(ipElmnt);
                        Utils.Logger.Info("钻孔点: 孔号=" + info.HoleId +
                            ", 孔口高程=" + elevation.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) +
                            ", 来源=" + (info.HasCollarElevation ? "块属性" : "块插入点Z"));
                    }
                }
            }
            catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug(CadSectionTool.Utils.Logger.IgnoredExceptionPrefix + ignoredEx.Message); }
        }
    }
}