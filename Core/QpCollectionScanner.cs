using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;

namespace CadSectionTool.Core
{
    /// <summary>一次采集的图面状态摘要，供体检单读取，不参与任何几何计算。</summary>
    internal sealed class ScanStats
    {
        public List<string> SkippedLayers = new List<string>();
        public double UcsOriginZ;
        public bool UcsRotated;
        public int TopLevelEntityCount;
        public string Note = "";
        /// <summary>V3.41.0 / G-08 · 嵌套扫描是否因超限截断（部分结果，不得当完整结果保存）。</summary>
        public bool NestedTruncated;
        public int NestedVisitedCount;
        /// <summary>V366 / P0-2 · 本次扫描所属稳定 DocId，防止跨文档残留统计污染体检单。</summary>
        public string DocId = "";
        /// <summary>V366 / C-P1-4 · 实体级几何求交异常计数，纳入采集完整性决策。</summary>
        public int GeometryErrorCount;
        /// <summary>V366 / C-P2-3 · 弧长采样失败次数，失败不再静默退化。</summary>
        public int SampleFailureCount;
        /// <summary>V369 / C-P1-1 · CASS XData 读取异常次数，纳入采集完整性决策。</summary>
        public int XDataErrorCount;
        /// <summary>V369 / C-P0-3 · 剖面线是否沿程 Z 变化（显式记录每段 Z 的标记）。</summary>
        public bool ProfileZVariable;
        /// <summary>V366 / P0-1 · 本次采集完整性决策，出图闸门据此硬阻断。</summary>
        public CollectionCompletenessDecision Completeness;
    }

    /// <summary>AutoCAD 运行时相关的统一入口：单位识别、扫描策略、提示回显。</summary>
    internal static class QpRuntime
    {
        /// <summary>最近一次采集的图面状态。命令是模态串行的，不存在并发覆盖。</summary>
        public static ScanStats LastScan { get; set; }

        /// <summary>读 UCSORG / UCSXDIR / UCSYDIR，组装完整的 UCS→WCS 变换（I013）。</summary>
        public static UcsFrame ReadUcsFrame()
        {
            object org = null, xdir = null, ydir = null;
            try { org = Application.GetSystemVariable("UCSORG"); }
            catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug(CadSectionTool.Utils.Logger.IgnoredExceptionPrefix + ignoredEx.Message); }
            try { xdir = Application.GetSystemVariable("UCSXDIR"); }
            catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug(CadSectionTool.Utils.Logger.IgnoredExceptionPrefix + ignoredEx.Message); }
            try { ydir = Application.GetSystemVariable("UCSYDIR"); }
            catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug(CadSectionTool.Utils.Logger.IgnoredExceptionPrefix + ignoredEx.Message); }
            return UcsFrame.FromSystemVariables(org, xdir, ydir);
        }

        public static UnitScaleResult ResolveUnit(Utils.QpProfileOptions options)
        {
            Utils.QpProfileOptions o = options ?? Utils.QpProfileOptions.Final();
            short insunits = 0;
            try
            {
                object raw = Application.GetSystemVariable("INSUNITS");
                if (raw != null) insunits = Convert.ToInt16(raw);
            }
            catch (System.Exception ex)
            {
                CadSectionTool.Utils.Logger.Debug("读取 INSUNITS 失败：" + ex.Message);
            }
            return DrawingUnitScale.Resolve(insunits, (DrawingUnitMode)o.DrawingUnitMode);
        }

        public static NestedScanPolicy MakePolicy(Utils.QpProfileOptions options)
        {
            Utils.QpProfileOptions o = options ?? Utils.QpProfileOptions.Final();
            return new NestedScanPolicy
            {
                IncludeBlocks = o.IncludeBlocks,
                IncludeXrefs = o.IncludeXrefs,
                IncludeFrozenLayers = o.IncludeFrozenLayers,
                MaxEntities = o.NestedEntityLimit > 0 ? o.NestedEntityLimit : 20000,
                MaxDepth = 4
            };
        }

        /// <summary>只有「确实改变了换算」或「识别不出来」才提示，避免每次切图都刷命令行。</summary>
        public static void ReportUnit(UnitScaleResult unit)
        {
            if (unit == null) return;
            if (unit.Mode == DrawingUnitMode.Legacy) return;
            if (!unit.Recognized || !DrawingUnitScale.IsLegacy(unit))
            {
                try { Application.DocumentManager.MdiActiveDocument.Editor.WriteMessage(
                    "\n[剖面工具] 图面单位：" + unit.Note); }
                catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug(CadSectionTool.Utils.Logger.IgnoredExceptionPrefix + ignoredEx.Message); }
            }
        }
    }

    /// <summary>块内 / 外部参照内变换后的曲线副本。只做几何求交，不写回数据库。</summary>
    internal sealed class ScannedCurve
    {
        public Curve Curve;
        public string Handle;
        public int ColorIndex;

        // N10 分块裁剪：变换后曲线在 WCS 的 2D XY 包围盒。
        // 默认「全世界」（MinX=MinValue 等），一旦填真实范围即参与裁剪；取不到范围则保守保留。
        public CorridorCull.Box2 BBox =
            new CorridorCull.Box2(double.MinValue, double.MinValue, double.MaxValue, double.MaxValue);
    }

    internal sealed class ScannedText
    {
        public Point3d Position;
        public string Content;
    }

    /// <summary>
    /// 采集前置扫描（V3.1.0）。
    ///
    /// 定稿版用 Editor.SelectCrossingPolygon 只扫当前空间，块内 / 外部参照内的
    /// 等高线、高程点、高程注记完全不参与（问题台账 I004）。这里把块定义按
    /// BlockReference.BlockTransform 递归展开成内存副本，供交点计算使用；
    /// 全程 OpenMode.ForRead，不写、不炸开、不改参照文件。
    ///
    /// 顶层文字与 POINT 也一并建索引，供零高程回退与高程点投影复用。
    /// </summary>
    internal sealed class QpCollectionScanner : IDisposable
    {
        public readonly List<ScannedCurve> Curves = new List<ScannedCurve>();
        public readonly List<ElevationPointSample> ElevationPoints = new List<ElevationPointSample>();
        public readonly List<ScannedText> Texts = new List<ScannedText>();
        /// <summary>V3.21.0：带高程的等高线采样（地形线/等高线曲线，高程来自 Z 或图层名）。仅供给零高程多级回退第 4 级内插使用，不影响既有 Curves / ElevationPoints。</summary>
        public readonly List<ElevationSourceResolver.ContourElevationSample> Contours = new List<ElevationSourceResolver.ContourElevationSample>();
        public readonly List<string> SkippedLayers = new List<string>();

        /// <summary>超限或其他需要回显给用户的说明；空串表示正常。</summary>
        public string Note = "";
        public int Seen;
        public int TopLevelEntityCount;
        /// <summary>V3.41.0 / G-08 · 嵌套扫描是否因超限截断（显式部分结果状态）。</summary>
        public bool NestedTruncated;
        public int NestedVisitedCount;
        private NestedScanCounter _counter;

        private readonly HashSet<string> _visitedLayers = new HashSet<string>();

        public void Scan(Database db, Transaction tr, NestedScanPolicy policy, double[] corridorBBox = null)
        {
            if (db == null || tr == null) return;
            NestedScanPolicy p = policy ?? NestedScanPolicy.Legacy();
            // V3.41.0 / G-08 · 顶层与嵌套计数分离：顶层全量读出，只有嵌套展开受上限约束。
            _counter = new NestedScanCounter(p);
            NestedTruncated = false;
            NestedVisitedCount = 0;
            // N10 分块裁剪：走廊包围盒（剖面折线整体 2D XY 盒）。为 null 时不做块展开裁剪（全展开）。
            CorridorCull.Box2? corridor = CorridorCull.ToBox(corridorBBox);

            BlockTable bt = tr.GetObject(db.BlockTableId, OpenMode.ForRead) as BlockTable;
            if (bt == null) return;
            ObjectId msId = bt[BlockTableRecord.ModelSpace];
            BlockTableRecord ms = tr.GetObject(msId, OpenMode.ForRead) as BlockTableRecord;
            if (ms == null) return;

            // 1) 顶层：文字 / 高程点建索引，冻结层记统计（V3.1.1 体检单要读）
            foreach (ObjectId id in ms)
            {
                // V3.41.0 / G-08 · 顶层不占嵌套上限，全量读出。
                _counter.CountTopLevel();
                Entity ent = OpenRead(tr, id) as Entity;
                if (ent == null) continue;
                TopLevelEntityCount++;
                if (IsLayerHidden(tr, ent, p)) continue;
                IndexTopLevel(ent, Matrix3d.Identity);
            }

            if (!p.IncludeBlocks && !p.IncludeXrefs) return;

            // 2) 块引用：按块变换递归展开。外部参照与内部块分开控制。
            foreach (ObjectId id in ms)
            {
                // V3.41.0 / G-08 · 顶层块引用本身也不占嵌套上限（其展开的内部实体才计）。
                _counter.CountTopLevel();
                BlockReference br = OpenRead(tr, id) as BlockReference;   // 顶层块引用
                if (br == null) continue;
                if (IsLayerHidden(tr, br, p)) continue;
                // N10 分块裁剪：块引用整体包围盒与走廊不重叠 → 其内曲线必不相交，跳过展开。
                if (corridor != null && !BlockRefOverlapsCorridor(tr, br, Matrix3d.Identity, corridor.Value)) continue;
                ExpandBlockReference(tr, br, br.BlockTransform, p, 1, corridor);
            }
        }

        private void ExpandBlockReference(Transaction tr, BlockReference br,
            Matrix3d parentMatrix, NestedScanPolicy p, int depth, CorridorCull.Box2? corridor)
        {
            if (br == null || depth > (p.MaxDepth > 0 ? p.MaxDepth : 4)) return;

            BlockTableRecord def = OpenRead(tr, br.BlockTableRecord) as BlockTableRecord;
            if (def == null) return;

            bool isXref = false;
            try { isXref = def.IsFromExternalReference; }
            catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug(CadSectionTool.Utils.Logger.IgnoredExceptionPrefix + ignoredEx.Message); }

            if (isXref && !p.IncludeXrefs) return;
            if (!isXref && !p.IncludeBlocks) return;

            foreach (ObjectId id in def)
            {
                // V3.41.0 / G-08 · 只有嵌套展开的实体受 MaxEntities 约束；超限显式标记截断。
                if (!_counter.CountNested())
                {
                    NestedTruncated = true;
                    NestedVisitedCount = _counter.NestedCount;
                    Note = _counter.Note;
                    CadSectionTool.Utils.Logger.Warning(Note);
                    return;
                }
                Entity ent = OpenRead(tr, id) as Entity;
                if (ent == null) continue;
                if (IsLayerHidden(tr, ent, p)) continue;

                // 变换顺序：先按块定义内坐标，再逐级套用父块变换。
                Matrix3d world = ent is BlockReference
                    ? Matrix3d.Identity
                    : parentMatrix;
                IndexEntity(tr, ent, world, p, depth);

                BlockReference nested = ent as BlockReference;
                if (nested != null)
                {
                    // V3.41.0 / G-05 · 嵌套块预筛必须先用祖先组合矩阵把局部包围盒变换到 WCS，
                    // 否则远坐标外层块内的深层内容会被整支误判不重叠而漏采。
                    Matrix3d composed = nested.BlockTransform.PreMultiplyBy(parentMatrix);
                    if (corridor != null && !BlockRefOverlapsCorridor(tr, nested, parentMatrix, corridor.Value)) continue;
                    ExpandBlockReference(tr, nested, composed, p, depth + 1, corridor);
                }
            }
        }

        private void IndexEntity(Transaction tr, Entity ent, Matrix3d mat,
            NestedScanPolicy p, int depth)
        {
            string handle;
            try { handle = ent.Handle.ToString(); }
            catch { handle = ""; }

            int colorIndex = ent.ColorIndex;
            if (colorIndex == 256)
            {
                LayerTableRecord ltr = OpenRead(tr, ent.LayerId) as LayerTableRecord;
                if (ltr != null) colorIndex = (int)ltr.Color.ColorIndex;
            }

            if (ent is Curve)
            {
                Curve copy = null;
                try { copy = ent.GetTransformedCopy(mat) as Curve; }
                catch (System.Exception ex)
                {
                    CadSectionTool.Utils.Logger.Debug("块内曲线变换失败：" + ex.Message);
                    return;
                }
                if (copy == null) return;
                ScannedCurve sc = new ScannedCurve
                {
                    Curve = copy,
                    Handle = string.IsNullOrEmpty(handle) ? "BLOCK" : handle,
                    ColorIndex = colorIndex
                };
                // N10 分块裁剪：记录变换后曲线在 WCS 的 2D XY 包围盒；取不到则保持默认「全世界」（不误删）。
                try
                {
                    Extents3d e = copy.GeometricExtents;
                    double minX = Math.Min(e.MinPoint.X, e.MaxPoint.X);
                    double maxX = Math.Max(e.MinPoint.X, e.MaxPoint.X);
                    double minY = Math.Min(e.MinPoint.Y, e.MaxPoint.Y);
                    double maxY = Math.Max(e.MinPoint.Y, e.MaxPoint.Y);
                    sc.BBox = new CorridorCull.Box2(minX, minY, maxX, maxY);
                }
                catch (System.Exception ignoredEx)
                {
                    CadSectionTool.Utils.Logger.Debug("块内曲线取包围盒失败，保守保留：" + ignoredEx.Message);
                }
                Curves.Add(sc);
                // V3.21.0：若曲线本身带高程（折线 Z）或图层名可解析出高程，记一条等高线采样，
                // 供零高程多级回退第 4 级「相邻等高线内插」使用；解析不出就跳过，不加任何实体。
                double? contourElev = TryContourElevation(copy, ent.Layer);
                if (contourElev.HasValue)
                {
                    ElevationSourceResolver.ContourElevationSample sample = MakeContourSample(copy, contourElev.Value);
                    if (sample != null) Contours.Add(sample);
                }
                return;
            }

            IndexTopLevel(ent, mat);
        }

        private void IndexTopLevel(Entity ent, Matrix3d mat)
        {
            try
            {
                DBText t = ent as DBText;
                if (t != null)
                {
                    Point3d pos = Transform(t.Position, mat);
                    Texts.Add(new ScannedText { Position = pos, Content = t.TextString ?? "" });
                    double? fromLabel = ElevationSourceResolver.ParseElevationText(t.TextString);
                    if (fromLabel.HasValue)
                        ElevationPoints.Add(MakeSample(pos, fromLabel.Value, ent));
                    return;
                }

                MText mt = ent as MText;
                if (mt != null)
                {
                    Point3d pos = Transform(mt.Location, mat);
                    Texts.Add(new ScannedText { Position = pos, Content = mt.Text ?? "" });
                    return;
                }

                DBPoint dp = ent as DBPoint;
                if (dp != null)
                {
                    Point3d pos = Transform(dp.Position, mat);
                    // POINT 的 Z 就是高程；Z≈0 时留给文字索引去补，不假装它是 0 米。
                    if (!ElevationSourceResolver.IsZero(pos.Z, ElevationSourceResolver.ZeroTolerance))
                        ElevationPoints.Add(MakeSample(pos, pos.Z, ent));
                }
            }
            catch (System.Exception ex)
            {
                CadSectionTool.Utils.Logger.Debug("建立文字/高程点索引失败：" + ex.Message);
            }
        }

        private static ElevationPointSample MakeSample(Point3d pos, double elev, Entity ent)
        {
            string h;
            try { h = ent.Handle.ToString(); }
            catch { h = ""; }
            return new ElevationPointSample
            {
                Position = new PlanarPoint(pos.X, pos.Y),
                Elevation = elev,
                Handle = string.IsNullOrEmpty(h) ? "TEXT" : h
            };
        }

        /// <summary>V3.21.0：等高线高程来源——优先实体 Z，其次图层名（如 GC500 / 等高线_1200）。</summary>
        private static double? TryContourElevation(Curve curve, string layer)
        {
            // V3.32.2 · 统一走采样器：顶点带 Z 的二维多段线、旧式 Polyline2d
            // 此前只认 Polyline.Elevation，导致这部分等高线没有高程样本参与内插。
            double? fromEntity = CurveElevationSampler.UniformOrNull(curve);
            if (fromEntity.HasValue) return fromEntity.Value;
            if (!string.IsNullOrWhiteSpace(layer))
            {
                double? fromLayer = ElevationSourceResolver.ParseElevationText(layer);
                if (fromLayer.HasValue) return fromLayer.Value;
            }
            return null;
        }

        /// <summary>V3.21.0：取曲线 2D 包围盒中心作为等高线采样位置（内插用近似，非逐点投影）。</summary>
        private static ElevationSourceResolver.ContourElevationSample MakeContourSample(Curve curve, double elev)
        {
            try
            {
                Extents3d e = curve.GeometricExtents;
                double cx = (e.MinPoint.X + e.MaxPoint.X) * 0.5;
                double cy = (e.MinPoint.Y + e.MaxPoint.Y) * 0.5;
                return new ElevationSourceResolver.ContourElevationSample
                {
                    X = cx,
                    Y = cy,
                    Elevation = elev
                };
            }
            catch (System.Exception ignoredEx)
            {
                CadSectionTool.Utils.Logger.Debug("等高线采样取包围盒失败，跳过：" + ignoredEx.Message);
                return null;
            }
        }

        private static Point3d Transform(Point3d p, Matrix3d mat)
        {
            try { return p.TransformBy(mat); }
            catch { return p; }
        }

        private static DBObject OpenRead(Transaction tr, ObjectId id)
        {
            if (id.IsNull || id.IsErased) return null;
            try { return tr.GetObject(id, OpenMode.ForRead, false, true); }
            catch { return null; }
        }

        private bool IsLayerHidden(Transaction tr, Entity ent, NestedScanPolicy p)
        {
            LayerTableRecord ltr = OpenRead(tr, ent.LayerId) as LayerTableRecord;
            bool hidden = false;
            if (ltr != null)
            {
                try { hidden = ltr.IsFrozen || ltr.IsOff; }
                catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug(CadSectionTool.Utils.Logger.IgnoredExceptionPrefix + ignoredEx.Message); }
            }
            if (!hidden) return false;
            string layer = ent.Layer ?? "";
            if (_visitedLayers.Add(layer)) SkippedLayers.Add(layer);
            // 冻结/关闭层的实体不参与采集，但要留下统计供体检单显示；
            // IncludeFrozenLayers=true 时仍强制纳入（用户明确要求"连冻结层一起切"）。
            return !p.IncludeFrozenLayers;
        }

        private bool CountOne(NestedScanPolicy p)
        {
            Seen++;
            string note;
            if (PlanarGeometry.WithinLimit(Seen, p, out note)) return true;
            Note = note;
            CadSectionTool.Utils.Logger.Warning(note);
            return false;
        }

        /// <summary>
        /// N10 分块裁剪：块引用整体在 WCS 的包围盒是否与走廊重叠。
        /// V3.41.0 / G-05：ancestorMatrix 为祖先组合矩阵，嵌套块的局部包围盒须先变换到 WCS 再预筛。
        /// 取不到范围（异常）时保守返回 true（保留该块，不误删）。
        /// </summary>
        private static bool BlockRefOverlapsCorridor(Transaction tr, BlockReference br,
            Matrix3d ancestorMatrix, CorridorCull.Box2 corridor)
        {
            try
            {
                Extents3d e = br.GeometricExtents;
                double minX = Math.Min(e.MinPoint.X, e.MaxPoint.X);
                double maxX = Math.Max(e.MinPoint.X, e.MaxPoint.X);
                double minY = Math.Min(e.MinPoint.Y, e.MaxPoint.Y);
                double maxY = Math.Max(e.MinPoint.Y, e.MaxPoint.Y);
                CorridorCull.Box2 box = new CorridorCull.Box2(minX, minY, maxX, maxY);
                // G-05：把祖先组合矩阵拆成 2D 仿射 9 参数，变换局部盒到 WCS 后再预筛。
                double[] m = Matrix2dAffine(ancestorMatrix);
                if (m != null) box = CorridorCull.TransformBox(box, m);
                return box.Overlaps(corridor, CorridorCull.Tolerance);
            }
            catch (System.Exception ignoredEx)
            {
                CadSectionTool.Utils.Logger.Debug("块引用取包围盒失败，保守保留：" + ignoredEx.Message);
                return true;
            }
        }

        /// <summary>把 AutoCAD Matrix3d 的 XY 分量拆成 PlanarGeometry 约定的 9 参数仿射矩阵。</summary>
        private static double[] Matrix2dAffine(Matrix3d mat)
        {
            try
            {
                // Matrix3d 是值类型，永不为 null；旧版 `mat == null` 永假并触发 CS8073，已删除。
                return new double[]
                {
                    mat[0, 0], mat[0, 1], mat[0, 3],
                    mat[1, 0], mat[1, 1], mat[1, 3],
                    mat[2, 0], mat[2, 1], mat[2, 3]
                };
            }
            catch (System.Exception ignoredEx)
            {
                CadSectionTool.Utils.Logger.Debug("矩阵拆 2D 仿射失败：" + ignoredEx.Message);
                return null;
            }
        }

        public void Dispose()
        {
            for (int i = 0; i < Curves.Count; i++)
            {
                try { if (Curves[i].Curve != null) Curves[i].Curve.Dispose(); }
                catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug(CadSectionTool.Utils.Logger.IgnoredExceptionPrefix + ignoredEx.Message); }
            }
            Curves.Clear();
        }
    }
}
