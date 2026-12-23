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

                // V3.31.0 · 必须用 CrossingWindow：SelectWindow 只收「整条线都在矩形内」
                // 的实体，跨出扫描范围但与剖面线相交的长线会被漏掉（短剖面尤其明显）。
                PromptSelectionResult psr = _doc.Editor.SelectCrossingWindow(pt1, pt2, selFilter);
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
                Utils.Logger.Warning($"使用SelectCrossingWindow查询失败，回退到遍历方式：{ex.Message}");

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
        /// P0/A4 · 高程解析统一收敛到 ElevationResolver.ResolveElevation：
        /// 文字标注 > 非零实体 Z/Elevation > 图层名。
        /// 旧实现让实体 Z 覆盖文字，而 ElevationResolver 让文字覆盖 Z，
        /// 同一张图走不同入口得到不同高程；两处注释也互相矛盾。
        /// GetElevationFromZ 内部已排除 Z≈0，仍保留 2D 等高线靠文字/图层生效的能力。
        /// </summary>
        private double? ResolveElevation(Curve curve, string layerName)
        {
            double? resolved = GetElevationResolver().ResolveElevation(curve);
            if (resolved.HasValue) return resolved.Value;

            // 块内复制件的 Layer 可能不同于原始图层名，保留调用方传入的图层名兜底。
            return ParseElevationFromLayerName(layerName);
        }

        private double? GetElevationFromEntity(Curve curve)
        {
            if (curve == null) return null;
            try
            {
                // V3.32.2 · 与交点采集共用同一采样器，避免"扫描能识别、交点识别不出"的分裂。
                double? z = CurveElevationSampler.UniformOrNull(curve);
                return z.HasValue && Math.Abs(z.Value) > Utils.Tolerance.Global ? z : null;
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
            catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug(CadSectionTool.Utils.Logger.IgnoredExceptionPrefix + ignoredEx.Message); }

            return info;
        }
    }
}
