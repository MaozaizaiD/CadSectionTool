using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;

namespace CadSectionTool.Core
{
    public class ContourScanner
    {
        private readonly Database _db;
        private readonly Document _doc;
        private ElevationResolver _elevationResolver;

        /// <summary>可作为等高线的曲线实体类型（选择过滤器统一使用这一份定义）。</summary>
        private static readonly string[] CurveEntityTypes =
        {
            "LINE", "LWPOLYLINE", "POLYLINE", "ARC", "CIRCLE", "SPLINE", "ELLIPSE"
        };

        /// <summary>
        /// 构造带 OR 组的选择过滤器。
        /// 多个 (0, "LINE") 并列在 AutoCAD 选择过滤器里是 AND 关系，永远选不中任何实体；
        /// 必须用 -4 组码的 &lt;OR ... OR&gt; 包起来才是 OR 关系。
        /// </summary>
        private static TypedValue[] BuildCurveSelectionFilter()
        {
            var values = new List<TypedValue>();
            values.Add(new TypedValue((int)DxfCode.Operator, "<OR"));
            foreach (string type in CurveEntityTypes)
                values.Add(new TypedValue((int)DxfCode.Start, type));
            values.Add(new TypedValue((int)DxfCode.Operator, "OR>"));
            return values.ToArray();
        }

        public List<string> ContourLayers { get; set; }
        public bool IgnoreZeroElevation { get; set; }
        public double MinValidElevation { get; set; }
        public double MaxValidElevation { get; set; }
        public int TotalScannedCount { get; private set; }
        public int ValidCount { get; private set; }
        public int NoElevationCount { get; private set; }
        public ObjectId ExcludeObjectId { get; set; }

        public ContourScanner(Database db)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
            ContourLayers = new List<string>();
            IgnoreZeroElevation = false;
            MinValidElevation = -1000;
            MaxValidElevation = 10000;
        }

        public ContourScanner(Document doc) : this(doc.Database)
        {
            _doc = doc;
        }

        public List<ContourInfo> ScanAll()
        {
            return ScanInExtents(null);
        }

        public List<ContourInfo> ScanWithConfiguredLayers()
        {
            var settings = Services.SettingsService.Instance.Current;
            if (settings.ContourLayers != null && settings.ContourLayers.Count > 0)
            {
                this.ContourLayers = new List<string>(settings.ContourLayers);
            }
            return ScanAll();
        }

        public List<ContourInfo> ScanWithFence(List<Point3d> fencePoints)
        {
            List<ContourInfo> result = new List<ContourInfo>();
            TotalScannedCount = 0;
            ValidCount = 0;
            NoElevationCount = 0;
            GetElevationResolver().RefreshTextIndex();

            if (fencePoints.Count < 2)
            {
                return ScanInExtents(null);
            }

            using (Transaction tr = _db.TransactionManager.StartTransaction())
            {
                try
                {
                    SelectionFilter selFilter = new SelectionFilter(BuildCurveSelectionFilter());

                    Point3dCollection fence = new Point3dCollection();
                    foreach (var pt in fencePoints)
                    {
                        fence.Add(new Point3d(pt.X, pt.Y, 0));
                    }

                    PromptSelectionResult psr = _doc.Editor.SelectFence(fence, selFilter);
                    if (psr.Status != PromptStatus.OK || psr.Value == null)
                    {
                        tr.Commit();
                        return result;
                    }

                    TotalScannedCount = psr.Value.Count;

                    foreach (SelectedObject so in psr.Value)
                    {
                        ObjectId id = so.ObjectId;
                        if (id.IsErased) continue;
                        if (!id.IsNull && id == ExcludeObjectId) continue;

                        Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                        if (ent == null) continue;

                        if (!PassLayerFilter(ent.Layer))
                            continue;

                        Curve curve = ent as Curve;
                        if (curve == null) continue;

                        double? elevation = ResolveElevation(curve, ent.Layer);

                        if (!elevation.HasValue)
                        {
                            NoElevationCount++;
                            continue;
                        }

                        if (elevation.Value < MinValidElevation || elevation.Value > MaxValidElevation)
                        {
                            NoElevationCount++;
                            continue;
                        }

                        if (IgnoreZeroElevation && Math.Abs(elevation.Value) < Utils.Tolerance.ElevationEqual)
                        {
                            NoElevationCount++;
                            continue;
                        }

                        ContourInfo info = CreateContourInfo(id, curve, ent, elevation.Value, 1);
                        result.Add(info);
                        ValidCount++;
                    }

                    tr.Commit();
                }
                catch (Exception ex)
                {
                    Utils.Logger.Error($"扫描等高线出错：{ex.Message}", ex);
                    tr.Abort();
                }
            }

            Utils.Logger.Info($"等高线扫描完成：总计{TotalScannedCount}条，有效{ValidCount}条，无高程{NoElevationCount}条");
            return result;
        }

        public List<ContourInfo> ScanInExtents(Extents3d? clipExtents)
        {
            List<ContourInfo> result = new List<ContourInfo>();
            TotalScannedCount = 0;
            ValidCount = 0;
            NoElevationCount = 0;
            GetElevationResolver().RefreshTextIndex();

            using (Transaction tr = _db.TransactionManager.StartTransaction())
            {
                try
                {
                    List<ObjectId> candidateIds = new List<ObjectId>();

                    if (clipExtents.HasValue && _doc != null)
                    {
                        candidateIds = SelectCurvesInExtents(tr, clipExtents.Value);
                    }
                    else
                    {
                        BlockTable bt = tr.GetObject(_db.BlockTableId, OpenMode.ForRead) as BlockTable;
                        if (bt == null) return result;
                        BlockTableRecord ms = tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead) as BlockTableRecord;
                        if (ms == null) return result;

                        foreach (ObjectId id in ms)
                        {
                            if (IsCurveClass(tr, id))
                                candidateIds.Add(id);
                        }
                    }

                    foreach (ObjectId id in candidateIds)
                    {
                        if (id.IsErased) continue;

                        Entity ent = null;
                        try
                        {
                            ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                        }
                        catch { continue; }

                        if (ent == null) continue;

                        if (!PassLayerFilter(ent.Layer))
                            continue;

                        Curve curve = ent as Curve;
                        if (curve == null) continue;

                        TotalScannedCount++;

                        double? elevation = ResolveElevation(curve, ent.Layer);

                        if (!elevation.HasValue)
                        {
                            NoElevationCount++;
                            continue;
                        }

                        if (elevation.Value < MinValidElevation || elevation.Value > MaxValidElevation)
                        {
                            NoElevationCount++;
                            continue;
                        }

                        if (IgnoreZeroElevation && Math.Abs(elevation.Value) < Utils.Tolerance.ElevationEqual)
                        {
                            NoElevationCount++;
                            continue;
                        }

                        ContourInfo info = CreateContourInfo(id, curve, ent, elevation.Value, 1);
                        result.Add(info);
                        ValidCount++;
                    }

                    tr.Commit();
                }
                catch (Exception ex)
                {
                    Utils.Logger.Error($"扫描等高线出错：{ex.Message}", ex);
                    tr.Abort();
                }
            }

            Utils.Logger.Info($"等高线扫描完成：总计{TotalScannedCount}条，有效{ValidCount}条，无高程{NoElevationCount}条");
            return result;
        }

        private List<ObjectId> SelectCurvesInExtents(Transaction tr, Extents3d extents)
        {
            List<ObjectId> result = new List<ObjectId>();

            try
            {
                SelectionFilter selFilter = new SelectionFilter(BuildCurveSelectionFilter());

                Point3d pt1 = new Point3d(extents.MinPoint.X, extents.MinPoint.Y, 0);
                Point3d pt2 = new Point3d(extents.MaxPoint.X, extents.MaxPoint.Y, 0);

                PromptSelectionResult psr = _doc.Editor.SelectWindow(pt1, pt2, selFilter);
                if (psr.Status == PromptStatus.OK && psr.Value != null)
                {
                    foreach (SelectedObject so in psr.Value)
                    {
                        if (!so.ObjectId.IsErased)
                            result.Add(so.ObjectId);
                    }
                }
            }
            catch (Exception ex)
            {
                Utils.Logger.Warning($"使用SelectWindow查询失败，回退到遍历方式：{ex.Message}");

                BlockTable bt = tr.GetObject(_db.BlockTableId, OpenMode.ForRead) as BlockTable;
                if (bt != null)
                {
                    BlockTableRecord ms = tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead) as BlockTableRecord;
                    if (ms != null)
                    {
                        foreach (ObjectId id in ms)
                        {
                            if (IsCurveClass(tr, id))
                                result.Add(id);
                        }
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// 复用调用方的事务判断实体类型。原实现为每一个 ObjectId 新开一个事务，
        /// 既形成事务嵌套，又让大图扫描产生上万次事务开销。
        /// </summary>
        private bool IsCurveClass(Transaction tr, ObjectId id)
        {
            if (tr == null || id.IsErased) return false;
            try
            {
                return tr.GetObject(id, OpenMode.ForRead, false, true) is Curve;
            }
            catch
            {
                return false;
            }
        }

        private bool PassLayerFilter(string layerName)
        {
            if (ContourLayers == null || ContourLayers.Count == 0)
                return true; // 未配置图层时不过滤
            return Utils.LayerPatternMatcher.IsMatch(layerName, ContourLayers);
        }

        private ElevationResolver GetElevationResolver()
        {
            if (_elevationResolver != null)
                return _elevationResolver;

            var settings = Services.SettingsService.Instance.Current;
            _elevationResolver = new ElevationResolver(_db)
            {
                TextLayers = settings.ElevationTextLayers != null
                    ? new List<string>(settings.ElevationTextLayers)
                    : new List<string>(),
                TextSearchRadius = settings.ElevationTextSearchRadius > 0
                    ? settings.ElevationTextSearchRadius
                    : Utils.Tolerance.DefaultTextSearchRadius,
                MinValidElevation = MinValidElevation,
                MaxValidElevation = MaxValidElevation
            };
            return _elevationResolver;
        }

        /// <summary>
        /// 高程解析顺序：实体 Z（仅非零才有效）→ 附近高程文字 → 图层名。
        /// 原实现把 2D 等高线恒为 0 的 Z/Elevation 当成"0 米高程"直接返回，
        /// 使图层名（如 DGX_125）与文字标注永远不会被解析，整幅剖面被拉平到 0。
        /// </summary>
        private double? ResolveElevation(Curve curve, string layerName)
        {
            double? fromEntityZ = GetElevationFromEntity(curve);
            if (fromEntityZ.HasValue &&
                fromEntityZ.Value >= MinValidElevation &&
                fromEntityZ.Value <= MaxValidElevation)
            {
                return fromEntityZ.Value;
            }

            double? fromTextOrLayer = GetElevationResolver().ResolveElevation(curve);
            if (fromTextOrLayer.HasValue)
                return fromTextOrLayer.Value;

            return ParseElevationFromLayerName(layerName);
        }

        private double? GetElevationFromEntity(Curve curve)
        {
            if (curve == null) return null;

            try
            {
                double z;
                if (curve is Line line)
                {
                    z = (line.StartPoint.Z + line.EndPoint.Z) / 2.0;
                }
                else if (curve is Polyline pline)
                {
                    z = double.IsNaN(pline.Elevation) ? 0 : pline.Elevation;
                    if (Math.Abs(z) <= Utils.Tolerance.Global)
                    {
                        double sumZ = 0;
                        int countZ = 0;
                        for (int i = 0; i < pline.NumberOfVertices; i++)
                        {
                            double vz = pline.GetPoint3dAt(i).Z;
                            if (Math.Abs(vz) > Utils.Tolerance.Global)
                            {
                                sumZ += vz;
                                countZ++;
                            }
                        }
                        if (countZ > 0)
                            z = sumZ / countZ;
                    }
                }
                else if (curve is Arc arc)
                {
                    z = arc.Center.Z;
                }
                else if (curve is Circle circle)
                {
                    z = circle.Center.Z;
                }
                else if (curve is Spline spline)
                {
                    z = spline.StartPoint.Z;
                }
                else
                {
                    try { z = curve.StartPoint.Z; }
                    catch { return null; }
                }

                if (double.IsNaN(z) || double.IsInfinity(z))
                    return null;
                return Math.Abs(z) > Utils.Tolerance.Global ? (double?)z : null;
            }
            catch
            {
                return null;
            }
        }

        private double? ParseElevationFromLayerName(string layerName)
        {
            if (string.IsNullOrEmpty(layerName)) return null;

            System.Text.RegularExpressions.Match match = System.Text.RegularExpressions.Regex.Match(layerName, @"[-+]?\d+\.?\d*");
            if (match.Success)
            {
                double value;
                if (double.TryParse(match.Value,
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out value))
                {
                    if (value >= MinValidElevation && value <= MaxValidElevation)
                        return value;
                }
            }

            return null;
        }

        private ContourInfo CreateContourInfo(ObjectId id, Curve curve, Entity ent, double elevation, int contourIndex)
        {
            ContourInfo info = new ContourInfo();
            info.EntityId = id;
            info.LayerName = ent.Layer;
            info.Elevation = elevation;
            info.ElevationSource = 1;
            info.ContourIndex = contourIndex;

            if (ent.ColorIndex == 256)
            {
                info.ColorIndex = 0;
            }
            else
            {
                info.ColorIndex = ent.ColorIndex;
            }

            try
            {
                info.Bounds = curve.GeometricExtents;
            }
            catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug("已忽略非关键异常：" + ignoredEx.Message); }

            return info;
        }
    }
}
