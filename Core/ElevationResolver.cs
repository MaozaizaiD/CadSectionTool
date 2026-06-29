using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;

namespace CadSectionTool.Core
{
    /// <summary>
    /// 高程解析器
    /// 负责从各种来源解析等高线的高程值
    /// 来源优先级：Z值 > 高程文字标注 > 图层名 > 扩展数据
    /// </summary>
    public class ElevationResolver
    {
        #region 字段

        private readonly Database _db;

        #endregion

        #region 属性

        /// <summary>
        /// 高程文字图层名列表
        /// </summary>
        public List<string> TextLayers { get; set; }

        /// <summary>
        /// 文字搜索半径（图面单位）
        /// </summary>
        public double TextSearchRadius { get; set; }

        /// <summary>
        /// 最小有效高程
        /// </summary>
        public double MinValidElevation { get; set; }

        /// <summary>
        /// 最大有效高程
        /// </summary>
        public double MaxValidElevation { get; set; }

        /// <summary>
        /// 高程文字正则表达式模式列表
        /// 按优先级排序，匹配到即返回
        /// </summary>
        public List<string> ElevationTextPatterns { get; private set; }

        #endregion

        #region 构造函数

        /// <summary>
        /// 构造函数
        /// </summary>
        public ElevationResolver(Database db)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
            TextLayers = new List<string>();
            TextSearchRadius = Utils.Tolerance.DefaultTextSearchRadius;
            MinValidElevation = -1000;
            MaxValidElevation = 10000;

            // 初始化默认的高程文字匹配模式
            ElevationTextPatterns = new List<string>
            {
                @"^[-+]?\d+\.?\d*$",                   // 纯数字：125.50
                @"^[Hh]\s*[=:：]\s*([-+]?\d+\.?\d*)",  // H=125.5, H:125.5
                @"^高程\s*[=:：]?\s*([-+]?\d+\.?\d*)", // 高程125.5, 高程=125.5
                @"^标咼\s*[=:：]?\s*([-+]?\d+\.?\d*)", // 标咼（繁体）
                @"^EL\s*[=:：]?\s*([-+]?\d+\.?\d*)",   // EL=125.5
                @"^([-+]?\d+\.?\d*)\s*m$",             // 125.5m
                @"^([-+]?\d+\.?\d*)\s*米$",            // 125.5米
            };
        }

        #endregion

        #region 公共方法

        /// <summary>
        /// 解析单条等高线的高程
        /// 优先从Z值，其次从附近文字
        /// </summary>
        /// <param name="contour">等高线实体</param>
        /// <returns>高程值，解析失败返回null</returns>
        public double? ResolveElevation(Curve contour)
        {
            if (contour == null) return null;

            // 方法1：从Z值获取
            double? fromZ = GetElevationFromZ(contour);
            if (fromZ.HasValue && IsValidElevation(fromZ.Value))
            {
                return fromZ.Value;
            }

            // 方法2：从附近文字获取（如果配置了文字图层）
            if (TextLayers != null && TextLayers.Count > 0)
            {
                double? fromText = GetElevationFromNearbyText(contour);
                if (fromText.HasValue && IsValidElevation(fromText.Value))
                {
                    return fromText.Value;
                }
            }

            // 方法3：从图层名解析
            double? fromLayer = ParseElevationFromLayerName(contour.Layer);
            if (fromLayer.HasValue && IsValidElevation(fromLayer.Value))
            {
                return fromLayer.Value;
            }

            return null;
        }

        /// <summary>
        /// 从文字内容中解析高程值
        /// </summary>
        /// <param name="text">文字内容</param>
        /// <returns>高程值，解析失败返回null</returns>
        public double? ParseElevationText(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return null;

            // 去除首尾空白
            text = text.Trim();

            // 逐个尝试匹配模式
            foreach (string pattern in ElevationTextPatterns)
            {
                try
                {
                    Match match = Regex.Match(text, pattern, RegexOptions.IgnoreCase);
                    if (match.Success)
                    {
                        // 优先取捕获组，否则取完整匹配
                        string numStr = match.Groups.Count > 1 && match.Groups[1].Success
                            ? match.Groups[1].Value
                            : match.Value;

                        double value;
                        if (double.TryParse(numStr,
                            System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture,
                            out value))
                        {
                            if (IsValidElevation(value))
                            {
                                return value;
                            }
                        }
                    }
                }
                catch
                {
                    // 正则匹配失败，跳过这个模式
                    continue;
                }
            }

            return null;
        }

        /// <summary>
        /// 判断高程值是否在有效范围内
        /// </summary>
        public bool IsValidElevation(double elevation)
        {
            return elevation >= MinValidElevation && elevation <= MaxValidElevation;
        }

        #endregion

        #region 私有方法

        /// <summary>
        /// 从曲线的Z值获取高程
        /// </summary>
        private double? GetElevationFromZ(Curve curve)
        {
            if (curve == null) return null;

            try
            {
                if (curve is Line line)
                {
                    // Line：取两端点Z的平均值
                    double startZ = line.StartPoint.Z;
                    double endZ = line.EndPoint.Z;

                    // 两端点Z都不为0才认为有效
                    if (Math.Abs(startZ) > Utils.Tolerance.Global &&
                        Math.Abs(endZ) > Utils.Tolerance.Global)
                    {
                        return (startZ + endZ) / 2.0;
                    }
                    // 只要一端有Z也可以
                    else if (Math.Abs(startZ) > Utils.Tolerance.Global)
                    {
                        return startZ;
                    }
                    else if (Math.Abs(endZ) > Utils.Tolerance.Global)
                    {
                        return endZ;
                    }
                }
                else if (curve is Polyline pline)
                {
                    // Polyline：优先用Elevation属性
                    if (Math.Abs(pline.Elevation) > Utils.Tolerance.Global)
                    {
                        return pline.Elevation;
                    }

                    // 其次检查顶点Z值
                    if (pline.NumberOfVertices > 0)
                    {
                        Point3d pt0 = pline.GetPoint3dAt(0);
                        if (Math.Abs(pt0.Z) > Utils.Tolerance.Global)
                        {
                            return pt0.Z;
                        }
                    }
                }
                else if (curve is Arc arc)
                {
                    // Arc：圆心Z值
                    if (Math.Abs(arc.Center.Z) > Utils.Tolerance.Global)
                    {
                        return arc.Center.Z;
                    }
                }
                else if (curve is Circle circle)
                {
                    if (Math.Abs(circle.Center.Z) > Utils.Tolerance.Global)
                    {
                        return circle.Center.Z;
                    }
                }
                else if (curve is Spline spline)
                {
                    // Spline：起点Z
                    if (Math.Abs(spline.StartPoint.Z) > Utils.Tolerance.Global)
                    {
                        return spline.StartPoint.Z;
                    }
                }
                else
                {
                    // 其他曲线类型：尝试用StartPoint
                    try
                    {
                        double startZ = curve.StartPoint.Z;
                        if (Math.Abs(startZ) > Utils.Tolerance.Global)
                        {
                            return startZ;
                        }
                    }
                    catch { }
                }
            }
            catch (Exception ex)
            {
                Utils.Logger.Debug($"从Z值获取高程失败：{ex.Message}");
            }

            return null;
        }

        /// <summary>
        /// 从等高线附近的高程文字获取高程
        /// 搜索等高线附近指定半径内的文字，选择距离最近的
        /// </summary>
        private double? GetElevationFromNearbyText(Curve contour)
        {
            if (contour == null || _db == null) return null;

            try
            {
                // 获取等高线的中点（或曲线上一点）
                Point3d pointOnCurve;
                try
                {
                    pointOnCurve = contour.StartPoint;
                }
                catch
                {
                    return null;
                }

                double bestDistance = double.MaxValue;
                double? bestElevation = null;

                using (Transaction tr = _db.TransactionManager.StartTransaction())
                {
                    BlockTable bt = tr.GetObject(_db.BlockTableId, OpenMode.ForRead) as BlockTable;
                    if (bt == null) return null;

                    BlockTableRecord modelSpace = tr.GetObject(
                        bt[BlockTableRecord.ModelSpace], OpenMode.ForRead) as BlockTableRecord;
                    if (modelSpace == null) return null;

                    // 遍历文字实体
                    foreach (ObjectId id in modelSpace)
                    {
                        DBText dbText = null;
                        MText mText = null;
                        Point3d textPosition = Point3d.Origin;
                        string textContent = string.Empty;

                        // 检查图层
                        Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                        if (ent == null) continue;

                        if (!PassTextLayerFilter(ent.Layer))
                            continue;

                        if (ent is DBText t)
                        {
                            dbText = t;
                            textPosition = t.Position;
                            textContent = t.TextString;
                        }
                        else if (ent is MText mt)
                        {
                            mText = mt;
                            textPosition = mt.Location;
                            textContent = mt.Text;
                        }
                        else
                        {
                            continue;
                        }

                        // 距离检查
                        double dist = Utils.GeometryHelper.Distance2d(pointOnCurve, textPosition);
                        if (dist > TextSearchRadius)
                            continue;

                        // 解析高程
                        double? elev = ParseElevationText(textContent);
                        if (elev.HasValue)
                        {
                            if (dist < bestDistance)
                            {
                                bestDistance = dist;
                                bestElevation = elev.Value;
                            }
                        }
                    }

                    tr.Commit();
                }

                return bestElevation;
            }
            catch (Exception ex)
            {
                Utils.Logger.Debug($"从文字获取高程失败：{ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// 检查文字图层是否通过过滤
        /// </summary>
        private bool PassTextLayerFilter(string layerName)
        {
            if (TextLayers == null || TextLayers.Count == 0)
                return false; // 没有配置文字图层时不搜索

            foreach (string pattern in TextLayers)
            {
                if (string.Equals(pattern, layerName, StringComparison.OrdinalIgnoreCase))
                    return true;

                // 简单通配符匹配
                if (pattern.StartsWith("*") && pattern.EndsWith("*"))
                {
                    string middle = pattern.Substring(1, pattern.Length - 2);
                    if (layerName.IndexOf(middle, StringComparison.OrdinalIgnoreCase) >= 0)
                        return true;
                }
                else if (pattern.StartsWith("*"))
                {
                    string suffix = pattern.Substring(1);
                    if (layerName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
                else if (pattern.EndsWith("*"))
                {
                    string prefix = pattern.Substring(0, pattern.Length - 1);
                    if (layerName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 从图层名解析高程
        /// </summary>
        private double? ParseElevationFromLayerName(string layerName)
        {
            if (string.IsNullOrEmpty(layerName)) return null;

            // 匹配图层名中的数字
            Match match = Regex.Match(layerName, @"[-+]?\d+\.?\d*");
            if (match.Success)
            {
                double value;
                if (double.TryParse(match.Value,
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out value))
                {
                    if (IsValidElevation(value))
                    {
                        return value;
                    }
                }
            }

            return null;
        }

        #endregion
    }
}
