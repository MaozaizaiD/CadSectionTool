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
        private List<TextEntry> _textIndex;

        private sealed class TextEntry
        {
            public Point3d Position;
            public string Content;
        }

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
                @"^(?:标高|標高)\s*[=:：]?\s*([-+]?\d+\.?\d*)", // 标高 / 標高（原字符串是错别字，从不匹配）
                @"^EL\s*[=:：]?\s*([-+]?\d+\.?\d*)",   // EL=125.5
                @"^([-+]?\d+\.?\d*)\s*m$",             // 125.5m
                @"^([-+]?\d+\.?\d*)\s*米$",            // 125.5米
            };
        }

        #endregion

        #region 公共方法

        /// <summary>
        /// 解析单条等高线的高程
        /// 优先级：文字标注 > 实体Z值/Elevation > 图层名
        /// </summary>
        /// <param name="contour">等高线实体</param>
        /// <returns>高程值，解析失败返回null</returns>
        public double? ResolveElevation(Curve contour)
        {
            if (contour == null) return null;

            // 方法1：从附近文字获取（如果配置了文字图层）
            if (TextLayers != null && TextLayers.Count > 0)
            {
                double? fromText = GetElevationFromNearbyText(contour);
                if (fromText.HasValue && IsValidElevation(fromText.Value))
                {
                    return fromText.Value;
                }
            }

            // 方法2：从实体Z值获取（等高线统一标高）
            double? fromZ = GetElevationFromZ(contour);
            if (fromZ.HasValue && IsValidElevation(fromZ.Value))
            {
                return fromZ.Value;
            }

            // 方法3：从图层名解析（仅作为最后的备选）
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
        /// 对于2D Polyline：优先使用Elevation属性（统一标高）
        /// 对于3D Polyline/Line：使用顶点Z值
        /// </summary>
        private double? GetElevationFromZ(Curve curve)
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

                // Z≈0 是"2D 实体没有 Z 信息"，不是"高程 0 米"。
                // 返回 null 才能让图层名/文字标注这些后续来源生效。
                return Math.Abs(z) > Utils.Tolerance.Global ? (double?)z : null;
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
        /// <summary>
        /// 一次性把模型空间里通过图层过滤的文字建成索引。
        /// 原实现每解析一条等高线就新开事务遍历整个模型空间，复杂度 O(等高线数 × 实体数)，
        /// 大图会长时间无响应；且只取 contour.StartPoint 作参考点，等高线中部的标注找不到。
        /// 每次批量扫描开始前调用一次，之后所有等高线复用同一份索引。
        /// </summary>
        public void RefreshTextIndex()
        {
            _textIndex = new List<TextEntry>();
            if (_db == null || TextLayers == null || TextLayers.Count == 0)
                return;

            try
            {
                using (Transaction tr = _db.TransactionManager.StartTransaction())
                {
                    BlockTable bt = tr.GetObject(_db.BlockTableId, OpenMode.ForRead) as BlockTable;
                    if (bt == null) return;
                    BlockTableRecord ms = tr.GetObject(
                        bt[BlockTableRecord.ModelSpace], OpenMode.ForRead) as BlockTableRecord;
                    if (ms == null) return;

                    foreach (ObjectId id in ms)
                    {
                        Entity ent = tr.GetObject(id, OpenMode.ForRead, false, true) as Entity;
                        if (ent == null || !PassTextLayerFilter(ent.Layer)) continue;

                        if (ent is DBText t)
                            _textIndex.Add(new TextEntry { Position = t.Position, Content = t.TextString });
                        else if (ent is MText mt)
                            _textIndex.Add(new TextEntry { Position = mt.Location, Content = mt.Text });
                    }

                    tr.Commit();
                }
            }
            catch (Exception ex)
            {
                Utils.Logger.Warning($"建立高程文字索引失败：{ex.Message}");
            }
        }

        private double? GetElevationFromNearbyText(Curve contour)
        {
            if (contour == null || _db == null) return null;
            if (_textIndex == null) RefreshTextIndex();
            if (_textIndex == null || _textIndex.Count == 0) return null;

            Point3d reference = GetReferencePoint(contour);
            double bestDistance = double.MaxValue;
            double? bestElevation = null;

            foreach (TextEntry entry in _textIndex)
            {
                double dist = Utils.GeometryHelper.Distance2d(reference, entry.Position);
                if (dist > TextSearchRadius || dist >= bestDistance) continue;

                double? elev = ParseElevationText(entry.Content);
                if (elev.HasValue)
                {
                    bestDistance = dist;
                    bestElevation = elev.Value;
                }
            }
            return bestElevation;
        }

        /// <summary>取曲线参数中点；失败时退化为包围盒中心，再退化为起点。</summary>
        private static Point3d GetReferencePoint(Curve contour)
        {
            try
            {
                double midParam = (contour.StartParam + contour.EndParam) / 2.0;
                return contour.GetPointAtParameter(midParam);
            }
            catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug("已忽略非关键异常：" + ignoredEx.Message); }

            try
            {
                Extents3d ext = contour.GeometricExtents;
                return new Point3d(
                    (ext.MinPoint.X + ext.MaxPoint.X) / 2.0,
                    (ext.MinPoint.Y + ext.MaxPoint.Y) / 2.0, 0);
            }
            catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug("已忽略非关键异常：" + ignoredEx.Message); }

            try { return contour.StartPoint; }
            catch { return Point3d.Origin; }
        }

        /// <summary>
        /// 检查文字图层是否通过过滤
        /// </summary>
        private bool PassTextLayerFilter(string layerName)
        {
            if (TextLayers == null || TextLayers.Count == 0)
                return false; // 没有配置文字图层时不搜索
            return Utils.LayerPatternMatcher.IsMatch(layerName, TextLayers);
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
