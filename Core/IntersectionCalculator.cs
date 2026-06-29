using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using CadSectionTool.Core;

namespace CadSectionTool.Core
{
    /// <summary>
    /// 交点计算器
    /// 负责计算剖面线与等高线的交点，排序、去重、里程计算
    /// 支持直线剖面和折线剖面
    /// </summary>
    public class IntersectionCalculator
    {
        #region 字段

        private readonly double _tolerance;

        #endregion

        #region 属性

        /// <summary>
        /// 几何容差
        /// </summary>
        public double Tolerance
        {
            get { return _tolerance; }
        }

        /// <summary>
        /// 里程去重容差
        /// 两个交点距离小于此值则视为同一点，保留一个
        /// </summary>
        public double MileageTolerance { get; set; }

        /// <summary>
        /// 是否移除高程为0的点
        /// </summary>
        public bool RemoveZeroElevation { get; set; }

        /// <summary>
        /// 最大支持交点数（防止内存溢出）
        /// </summary>
        public int MaxIntersectionCount { get; set; }

        #endregion

        #region 构造函数

        /// <summary>
        /// 构造函数
        /// </summary>
        public IntersectionCalculator()
        {
            _tolerance = Utils.Tolerance.Intersection;
            MileageTolerance = Utils.Tolerance.MileageEqual;
            RemoveZeroElevation = true;
            MaxIntersectionCount = 10000; // 最多支持10000个交点
        }

        #endregion

        #region 公共方法

        /// <summary>
        /// 计算剖面线与所有等高线的交点
        /// 支持折线剖面
        /// </summary>
        /// <param name="sectionData">剖面数据（包含剖面线段和初始数据）</param>
        /// <param name="contours">等高线列表</param>
        /// <returns>交点列表（按里程排序）</returns>
        public List<SectionPoint> Calculate(SectionData sectionData, List<ContourInfo> contours)
        {
            if (sectionData == null)
                throw new ArgumentNullException(nameof(sectionData));
            if (contours == null)
                throw new ArgumentNullException(nameof(contours));

            List<SectionPoint> allPoints = new List<SectionPoint>();

            // 如果没有等高线，直接返回空
            if (contours.Count == 0 || sectionData.SegmentCount == 0)
                return allPoints;

            // 逐段计算交点
            int totalIntersections = 0;

            for (int segIndex = 0; segIndex < sectionData.Segments.Count; segIndex++)
            {
                SectionSegment seg = sectionData.Segments[segIndex];

                // 用这段的边界框快速筛选等高线
                Extents3d segBounds = GetSegmentBounds(seg);

                // 遍历等高线
                foreach (ContourInfo contour in contours)
                {
                    // 跳过无效的等高线
                    if (!contour.IsValid)
                        continue;

                    // 边界框预检测：如果不相交则跳过
                    if (!segBounds.MinPoint.IsEqualTo(segBounds.MaxPoint) && !contour.Bounds.MinPoint.IsEqualTo(contour.Bounds.MaxPoint))
                    {
                        if (!Utils.GeometryHelper.ExtentsIntersect2d(
                            segBounds, contour.Bounds, _tolerance))
                        {
                            continue;
                        }
                    }

                    // 计算交点
                    List<Point3d> intersectPts = GetIntersectionPoints(
                        seg.StartPoint, seg.EndPoint, contour.Geometry);

                    if (intersectPts != null && intersectPts.Count > 0)
                    {
                        foreach (Point3d pt in intersectPts)
                        {
                            // 计算段内距离
                            double segDist = Utils.GeometryHelper.Distance2d(seg.StartPoint, pt);

                            // 计算总里程
                            double totalMileage = seg.StartMileage + segDist;

                            // 创建交点对象
                            SectionPoint sp = new SectionPoint();
                            sp.Position = new Point3d(pt.X, pt.Y, contour.Elevation.Value);
                            sp.Distance = totalMileage;
                            sp.Elevation = contour.Elevation.Value;
                            sp.ContourLayer = contour.LayerName;
                            sp.ElevationSource = contour.ElevationSource;

                            allPoints.Add(sp);
                            totalIntersections++;

                            // 安全检查：超过最大数则停止
                            if (totalIntersections >= MaxIntersectionCount)
                            {
                                Utils.Logger.Warning($"交点数达到上限 {MaxIntersectionCount}，停止计算。");
                                goto FinishCalculation;
                            }
                        }
                    }
                }
            }

            FinishCalculation:

            // 按里程排序
            allPoints.Sort((a, b) => a.Distance.CompareTo(b.Distance));

            // 去重
            int removedDup = RemoveDuplicates(allPoints);

            // 移除0高程点
            int removedZero = 0;
            if (RemoveZeroElevation)
            {
                removedZero = allPoints.RemoveAll(p =>
                    Math.Abs(p.Elevation) < Utils.Tolerance.ElevationEqual);
            }

            // 重新编号
            for (int i = 0; i < allPoints.Count; i++)
            {
                allPoints[i].Index = i + 1;
            }

            Utils.Logger.Info(
                $"交点计算完成：共{allPoints.Count}个有效交点" +
                $"（原始{totalIntersections}个，去重{removedDup}个，移除0高程{removedZero}个）");

            return allPoints;
        }

        /// <summary>
        /// 对交点列表按里程排序
        /// </summary>
        public void SortByMileage(List<SectionPoint> points)
        {
            if (points == null || points.Count <= 1) return;
            points.Sort((a, b) => a.Distance.CompareTo(b.Distance));
        }

        /// <summary>
        /// 去除重复交点（距离太近的）
        /// </summary>
        /// <returns>移除的数量</returns>
        public int RemoveDuplicates(List<SectionPoint> points)
        {
            if (points == null || points.Count <= 1) return 0;

            List<SectionPoint> unique = new List<SectionPoint>(points.Count);
            unique.Add(points[0]);

            for (int i = 1; i < points.Count; i++)
            {
                SectionPoint last = unique[unique.Count - 1];
                if (points[i].Distance - last.Distance > MileageTolerance)
                {
                    unique.Add(points[i]);
                }
                else
                {
                    // 距离太近，保留高程较高的（或保留第一个）
                    // 这里选择保留第一个，因为按里程排序后先遇到的更接近起点
                }
            }

            int removed = points.Count - unique.Count;
            points.Clear();
            points.AddRange(unique);
            return removed;
        }

        /// <summary>
        /// 计算多段线剖面的累计里程
        /// 将顶点列表转换为带累计里程的线段列表
        /// </summary>
        public static List<SectionSegment> BuildSegments(List<Point3d> vertices)
        {
            List<SectionSegment> segments = new List<SectionSegment>();

            if (vertices == null || vertices.Count < 2)
                return segments;

            double mileage = 0;
            for (int i = 0; i < vertices.Count - 1; i++)
            {
                SectionSegment seg = new SectionSegment(vertices[i], vertices[i + 1]);
                seg.SegmentIndex = i;
                seg.StartMileage = mileage;
                segments.Add(seg);
                mileage += seg.Length;
            }

            return segments;
        }

        #endregion

        #region 私有方法

        /// <summary>
        /// 获取线段的边界框
        /// </summary>
        private Extents3d GetSegmentBounds(SectionSegment seg)
        {
            double minX = Math.Min(seg.StartPoint.X, seg.EndPoint.X);
            double maxX = Math.Max(seg.StartPoint.X, seg.EndPoint.X);
            double minY = Math.Min(seg.StartPoint.Y, seg.EndPoint.Y);
            double maxY = Math.Max(seg.StartPoint.Y, seg.EndPoint.Y);

            // 扩展一点容差
            double buf = _tolerance * 10;

            return new Extents3d(
                new Point3d(minX - buf, minY - buf, 0),
                new Point3d(maxX + buf, maxY + buf, 0)
            );
        }

        /// <summary>
        /// 计算一条线段与一条曲线的所有交点（2D）
        /// 使用AutoCAD原生的IntersectWith方法
        /// </summary>
        /// <param name="lineStart">线段起点</param>
        /// <param name="lineEnd">线段终点</param>
        /// <param name="curve">曲线（等高线）</param>
        /// <returns>交点列表</returns>
        private List<Point3d> GetIntersectionPoints(Point3d lineStart, Point3d lineEnd, Curve curve)
        {
            List<Point3d> result = new List<Point3d>();

            if (curve == null) return result;

            try
            {
                // 创建一条临时的Line用于求交（Z=0平面）
                Point3d flatStart = new Point3d(lineStart.X, lineStart.Y, 0);
                Point3d flatEnd = new Point3d(lineEnd.X, lineEnd.Y, 0);

                using (Line tempLine = new Line(flatStart, flatEnd))
                {
                    // 将等高线投影到Z=0平面（2D求交）
                    // 因为剖面线和等高线可能不在同一高程平面
                    Curve flatCurve = null;
                    try
                    {
                        // 获取投影到XY平面的曲线
                        flatCurve = curve.GetOrthoProjectedCurve(
                            new Plane(Point3d.Origin, Vector3d.ZAxis));

                        if (flatCurve == null)
                        {
                            // 如果投影失败，尝试直接使用原曲线（有些曲线本身就在XY平面）
                            flatCurve = curve;
                        }

                        // 使用IntersectWith求交点
                        Point3dCollection intPoints = new Point3dCollection();

                        tempLine.IntersectWith(
                            flatCurve,
                            Intersect.OnBothOperands,
                            intPoints,
                            IntPtr.Zero,
                            IntPtr.Zero);

                        // 将交点添加到结果
                        foreach (Point3d pt in intPoints)
                        {
                            result.Add(pt);
                        }
                    }
                    finally
                    {
                        // 释放临时投影曲线（如果是新建的）
                        if (flatCurve != null && flatCurve != curve && !flatCurve.IsDisposed)
                        {
                            flatCurve.Dispose();
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                // 求交失败，记录日志但不中断
                Utils.Logger.Debug($"求交失败：{ex.Message}");
            }

            return result;
        }

        #endregion
    }
}
