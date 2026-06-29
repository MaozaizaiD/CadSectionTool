using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using CadSectionTool.Core;

namespace CadSectionTool.Core
{
    /// <summary>
    /// 等高线信息类
    /// 存储一条等高线的几何和属性信息
    /// </summary>
    public class ContourInfo
    {
        /// <summary>
        /// 等高线的ObjectId
        /// </summary>
        public ObjectId EntityId { get; set; }

        /// <summary>
        /// 等高线几何（曲线对象）
        /// 使用Curve基类，支持Line/Polyline/Arc/Spline等
        /// </summary>
        public Curve Geometry { get; set; }

        /// <summary>
        /// 高程值
        /// null表示未获取到高程
        /// </summary>
        public double? Elevation { get; set; }

        /// <summary>
        /// 图层名
        /// </summary>
        public string LayerName { get; set; }

        /// <summary>
        /// 高程来源
        /// 0=未知, 1=Z值(Elevation), 2=文字识别, 3=图层名解析
        /// </summary>
        public int ElevationSource { get; set; }

        /// <summary>
        /// 边界框（缓存，用于快速排除）
        /// </summary>
        public Extents3d Bounds { get; set; }

        /// <summary>
        /// 构造函数
        /// </summary>
        public ContourInfo()
        {
            EntityId = ObjectId.Null;
            Elevation = null;
            LayerName = string.Empty;
            ElevationSource = 0;
        }

        /// <summary>
        /// 是否有效（有几何且有高程）
        /// </summary>
        public bool IsValid
        {
            get { return Geometry != null && Elevation.HasValue; }
        }
    }

    /// <summary>
    /// 等高线扫描器
    /// 负责从CAD数据库中扫描并识别等高线实体
    /// 支持：图层过滤、空间范围过滤、类型过滤
    /// </summary>
    public class ContourScanner
    {
        #region 字段

        private readonly Database _db;
        private readonly Document _doc;

        #endregion

        #region 属性

        /// <summary>
        /// 等高线图层名列表
        /// 支持精确匹配和通配符（如"等高线*"）
        /// 如果为空则扫描所有图层的曲线
        /// </summary>
        public List<string> ContourLayers { get; set; }

        /// <summary>
        /// 是否忽略高程为0的等高线
        /// </summary>
        public bool IgnoreZeroElevation { get; set; }

        /// <summary>
        /// 最小有效高程（用于过滤异常值）
        /// </summary>
        public double MinValidElevation { get; set; }

        /// <summary>
        /// 最大有效高程（用于过滤异常值）
        /// </summary>
        public double MaxValidElevation { get; set; }

        /// <summary>
        /// 扫描到的等高线总数
        /// </summary>
        public int TotalScannedCount { get; private set; }

        /// <summary>
        /// 有效等高线数量（有高程的）
        /// </summary>
        public int ValidCount { get; private set; }

        /// <summary>
        /// 无高程的等高线数量
        /// </summary>
        public int NoElevationCount { get; private set; }

        #endregion

        #region 构造函数

        /// <summary>
        /// 构造函数
        /// </summary>
        public ContourScanner(Database db)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
            ContourLayers = new List<string>();
            IgnoreZeroElevation = true;
            MinValidElevation = -1000;
            MaxValidElevation = 10000;
        }

        /// <summary>
        /// 构造函数（带文档）
        /// </summary>
        public ContourScanner(Document doc) : this(doc.Database)
        {
            _doc = doc;
        }

        #endregion

        #region 公共方法

        /// <summary>
        /// 扫描所有等高线（无空间过滤）
        /// </summary>
        /// <returns>等高线信息列表</returns>
        public List<ContourInfo> ScanAll()
        {
            return ScanInExtents(null);
        }

        /// <summary>
        /// 扫描指定范围内的等高线（空间过滤）
        /// </summary>
        /// <param name="clipExtents">裁剪范围，null表示不限制</param>
        /// <returns>等高线信息列表</returns>
        public List<ContourInfo> ScanInExtents(Extents3d? clipExtents)
        {
            List<ContourInfo> result = new List<ContourInfo>();
            TotalScannedCount = 0;
            ValidCount = 0;
            NoElevationCount = 0;

            using (Transaction tr = _db.TransactionManager.StartTransaction())
            {
                try
                {
                    BlockTable bt = tr.GetObject(_db.BlockTableId, OpenMode.ForRead) as BlockTable;
                    if (bt == null) return result;

                    BlockTableRecord modelSpace = tr.GetObject(
                        bt[BlockTableRecord.ModelSpace], OpenMode.ForRead) as BlockTableRecord;
                    if (modelSpace == null) return result;

                    // 遍历模型空间所有实体
                    foreach (ObjectId id in modelSpace)
                    {
                        // 先检查是否是曲线类型（避免打开非曲线实体）
                        if (!IsCurveClass(id))
                            continue;

                        // 打开实体
                        Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                        if (ent == null) continue;

                        // 图层过滤
                        if (!PassLayerFilter(ent.Layer))
                            continue;

                        // 空间范围过滤（用边界框粗筛）
                        if (clipExtents.HasValue)
                        {
                            try
                            {
                                Extents3d entBounds = ent.GeometricExtents;
                                if (!Utils.GeometryHelper.ExtentsIntersect2d(
                                    clipExtents.Value, entBounds, Utils.Tolerance.Global))
                                {
                                    continue;
                                }
                            }
                            catch
                            {
                                // 无法获取边界框的实体跳过
                                continue;
                            }
                        }

                        // 类型转换为Curve
                        Curve curve = ent as Curve;
                        if (curve == null) continue;

                        TotalScannedCount++;

                        // 解析高程
                        double? elevation = ResolveElevation(curve, ent.Layer);

                        // 高程有效性检查
                        if (!elevation.HasValue)
                        {
                            NoElevationCount++;
                            // 如果不忽略无高程的，还是加入列表（但标记为无效）
                            if (!IgnoreZeroElevation)
                            {
                                ContourInfo infoNoElev = CreateContourInfo(id, curve, ent.Layer, null, 0);
                                result.Add(infoNoElev);
                            }
                            continue;
                        }

                        // 高程范围检查
                        if (elevation.Value < MinValidElevation || elevation.Value > MaxValidElevation)
                        {
                            NoElevationCount++;
                            continue;
                        }

                        // 忽略0高程
                        if (IgnoreZeroElevation && Math.Abs(elevation.Value) < Utils.Tolerance.ElevationEqual)
                        {
                            NoElevationCount++;
                            continue;
                        }

                        // 创建等高线信息对象
                        ContourInfo info = CreateContourInfo(id, curve, ent.Layer, elevation.Value, 1);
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

        /// <summary>
        /// 获取当前图纸中所有图层名
        /// 用于图层设置的下拉列表
        /// </summary>
        /// <returns>图层名列表（按字母排序）</returns>
        public List<string> GetAllLayerNames()
        {
            List<string> layers = new List<string>();

            using (Transaction tr = _db.TransactionManager.StartTransaction())
            {
                try
                {
                    LayerTable lt = tr.GetObject(_db.LayerTableId, OpenMode.ForRead) as LayerTable;
                    if (lt != null)
                    {
                        foreach (ObjectId id in lt)
                        {
                            LayerTableRecord ltr = tr.GetObject(id, OpenMode.ForRead) as LayerTableRecord;
                            if (ltr != null)
                            {
                                layers.Add(ltr.Name);
                            }
                        }
                    }
                    tr.Commit();
                }
                catch { tr.Abort(); }
            }

            layers.Sort();
            return layers;
        }

        #endregion

        #region 私有方法

        /// <summary>
        /// 检查ObjectId是否表示一个Curve类（避免打开非曲线实体）
        /// </summary>
        private bool IsCurveClass(ObjectId id)
        {
            // 常见的曲线类型
            // 这里只做快速判断，实际打开后还会再检查
            string className = id.ObjectClass.Name;
            return className == "AcDbLine" ||
                   className == "AcDbPolyline" ||
                   className == "AcDb2dPolyline" ||
                   className == "AcDb3dPolyline" ||
                   className == "AcDbArc" ||
                   className == "AcDbCircle" ||
                   className == "AcDbEllipse" ||
                   className == "AcDbSpline";
        }

        /// <summary>
        /// 检查图层是否通过过滤
        /// </summary>
        private bool PassLayerFilter(string layerName)
        {
            // 如果没有设置图层过滤，全部通过
            if (ContourLayers == null || ContourLayers.Count == 0)
                return true;

            // 精确匹配或通配符匹配
            foreach (string pattern in ContourLayers)
            {
                if (string.Equals(pattern, layerName, StringComparison.OrdinalIgnoreCase))
                    return true;

                // 通配符匹配（支持*和?）
                if (IsWildcardMatch(layerName, pattern))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// 简单的通配符匹配（支持*和?）
        /// </summary>
        private bool IsWildcardMatch(string input, string pattern)
        {
            if (string.IsNullOrEmpty(input) || string.IsNullOrEmpty(pattern))
                return false;

            // 转换为小写比较
            input = input.ToLower();
            pattern = pattern.ToLower();

            // 如果没有通配符，直接相等比较
            if (!pattern.Contains("*") && !pattern.Contains("?"))
                return input == pattern;

            // 简单的*匹配（仅支持前缀或后缀匹配）
            if (pattern.StartsWith("*") && pattern.EndsWith("*"))
            {
                string middle = pattern.Substring(1, pattern.Length - 2);
                return input.Contains(middle);
            }
            else if (pattern.StartsWith("*"))
            {
                string suffix = pattern.Substring(1);
                return input.EndsWith(suffix);
            }
            else if (pattern.EndsWith("*"))
            {
                string prefix = pattern.Substring(0, pattern.Length - 1);
                return input.StartsWith(prefix);
            }

            return false;
        }

        /// <summary>
        /// 解析等高线的高程值
        /// 优先级：Z值（Elevation）> 顶点Z值 > 图层名解析
        /// </summary>
        private double? ResolveElevation(Curve curve, string layerName)
        {
            double elevation = 0;
            bool found = false;

            // 方法1：从Elevation获取（对于Line/Arc等有Elevation属性的）
            if (curve is Line line)
            {
                // Line的StartPoint和EndPoint的Z值
                double startZ = line.StartPoint.Z;
                double endZ = line.EndPoint.Z;

                // 如果两端Z值不同，取平均值（但一般等高线应该是水平的）
                if (Math.Abs(startZ) > Utils.Tolerance.Global ||
                    Math.Abs(endZ) > Utils.Tolerance.Global)
                {
                    elevation = (startZ + endZ) / 2.0;
                    found = true;
                }
            }
            else if (curve is Polyline pline)
            {
                // 多段线的Elevation属性
                if (Math.Abs(pline.Elevation) > Utils.Tolerance.Global)
                {
                    elevation = pline.Elevation;
                    found = true;
                }
                else
                {
                    // 检查第一个顶点的Z值
                    if (pline.NumberOfVertices > 0)
                    {
                        Point3d pt = pline.GetPoint3dAt(0);
                        if (Math.Abs(pt.Z) > Utils.Tolerance.Global)
                        {
                            elevation = pt.Z;
                            found = true;
                        }
                    }
                }
            }
            else if (curve is Arc arc)
            {
                double z = arc.Center.Z;
                if (Math.Abs(z) > Utils.Tolerance.Global)
                {
                    elevation = z;
                    found = true;
                }
            }
            else if (curve is Spline spline)
            {
                // 样条曲线：取起点Z值
                double startZ = spline.StartPoint.Z;
                if (Math.Abs(startZ) > Utils.Tolerance.Global)
                {
                    elevation = startZ;
                    found = true;
                }
            }

            // 方法2：从图层名解析（如"等高线-125.5"）
            // 作为备选方案，当Z值为0时尝试
            if (!found || Math.Abs(elevation) < Utils.Tolerance.Global)
            {
                double? fromLayer = ParseElevationFromLayerName(layerName);
                if (fromLayer.HasValue)
                {
                    elevation = fromLayer.Value;
                    found = true;
                }
            }

            if (found)
                return elevation;
            else
                return null;
        }

        /// <summary>
        /// 从图层名解析高程值
        /// 支持的格式：等高线-125.5、GCDX_125、高程125.50等
        /// </summary>
        private double? ParseElevationFromLayerName(string layerName)
        {
            if (string.IsNullOrEmpty(layerName))
                return null;

            // 正则匹配图层名中的数字
            // 匹配模式：数字（含小数点）
            System.Text.RegularExpressions.Match match =
                System.Text.RegularExpressions.Regex.Match(layerName, @"[-+]?\d+\.?\d*");

            if (match.Success)
            {
                double value;
                if (double.TryParse(match.Value,
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out value))
                {
                    // 检查是否在合理范围内
                    if (value >= MinValidElevation && value <= MaxValidElevation)
                    {
                        return value;
                    }
                }
            }

            return null;
        }

        /// <summary>
        /// 创建等高线信息对象
        /// </summary>
        private ContourInfo CreateContourInfo(
            ObjectId id, Curve curve, string layer,
            double? elevation, int source)
        {
            ContourInfo info = new ContourInfo();
            info.EntityId = id;
            info.Geometry = curve;
            info.LayerName = layer;
            info.Elevation = elevation;
            info.ElevationSource = source;

            // 缓存边界框
            try
            {
                info.Bounds = curve.GeometricExtents;
            }
            catch
            {
                info.Bounds = new Extents3d();
            }

            return info;
        }

        #endregion
    }
}
