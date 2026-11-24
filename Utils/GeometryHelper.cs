using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.DatabaseServices;

namespace CadSectionTool.Utils
{
    /// <summary>
    /// 几何计算辅助类
    /// 提供常用的几何运算工具方法
    /// </summary>
    public static class GeometryHelper
    {
        #region 点与线

        /// <summary>
        /// 判断两个点是否相等（在容差范围内）
        /// </summary>
        public static bool PointsEqual(Point3d p1, Point3d p2, double tolerance = Tolerance.PointEqual)
        {
            return p1.DistanceTo(p2) < tolerance;
        }

        /// <summary>
        /// 判断两个2D点是否相等（忽略Z值）
        /// </summary>
        public static bool PointsEqual2d(Point3d p1, Point3d p2, double tolerance = Tolerance.PointEqual)
        {
            return Math.Abs(p1.X - p2.X) < tolerance &&
                   Math.Abs(p1.Y - p2.Y) < tolerance;
        }

        /// <summary>
        /// 计算两点的中点
        /// </summary>
        public static Point3d MidPoint(Point3d p1, Point3d p2)
        {
            return new Point3d(
                (p1.X + p2.X) / 2.0,
                (p1.Y + p2.Y) / 2.0,
                (p1.Z + p2.Z) / 2.0
            );
        }

        /// <summary>
        /// 计算两点之间的2D距离（忽略Z值）
        /// </summary>
        public static double Distance2d(Point3d p1, Point3d p2)
        {
            double dx = p2.X - p1.X;
            double dy = p2.Y - p1.Y;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        #endregion

        #region 线段求交

        /// <summary>
        /// 计算两条线段的交点（2D，忽略Z）
        /// </summary>
        /// <param name="p1">线段1起点</param>
        /// <param name="p2">线段1终点</param>
        /// <param name="p3">线段2起点</param>
        /// <param name="p4">线段2终点</param>
        /// <param name="intersection">输出交点</param>
        /// <param name="tolerance">容差</param>
        /// <returns>true表示相交</returns>
        /// <remarks>
        /// 这是纯数学实现，用于简单场景。
        /// 复杂场景推荐使用 AutoCAD 原生的 Curve.IntersectWith()
        /// </remarks>
        public static bool LineSegmentIntersection2d(
            Point3d p1, Point3d p2,
            Point3d p3, Point3d p4,
            out Point3d intersection,
            double tolerance = Tolerance.Intersection)
        {
            intersection = Point3d.Origin;

            double x1 = p1.X, y1 = p1.Y;
            double x2 = p2.X, y2 = p2.Y;
            double x3 = p3.X, y3 = p3.Y;
            double x4 = p4.X, y4 = p4.Y;

            double denom = (y4 - y3) * (x2 - x1) - (x4 - x3) * (y2 - y1);

            // denom 的量纲是"坐标长度²"，用固定 1e-6 的绝对阈值判断平行是错的：
            // 大坐标（矿区图常见 1e5~1e6）下接近平行会被误判为平行而漏掉真实交点；
            // 局部小坐标下真正平行又可能被当成相交。改为按两线段长度之积缩放的相对阈值。
            double len1 = Math.Sqrt((x2 - x1) * (x2 - x1) + (y2 - y1) * (y2 - y1));
            double len2 = Math.Sqrt((x4 - x3) * (x4 - x3) + (y4 - y3) * (y4 - y3));
            // |denom| / (len1*len2) 即两线段夹角正弦；用相对阈值，
            // 小尺度几何（len≈1e-4）真实相交的 denom≈1e-8 也不会再被 1e-6 绝对阈值误判为平行。
            double denomTolerance = tolerance * len1 * len2;
            if (denomTolerance < 1e-300) denomTolerance = 1e-300;

            if (Math.Abs(denom) < denomTolerance)
            {
                return false;
            }

            double ua = ((x4 - x3) * (y1 - y3) - (y4 - y3) * (x1 - x3)) / denom;
            double ub = ((x2 - x1) * (y1 - y3) - (y2 - y1) * (x1 - x3)) / denom;

            // 交点在两条线段上（包含端点，考虑容差）
            if (ua >= -tolerance && ua <= 1.0 + tolerance &&
                ub >= -tolerance && ub <= 1.0 + tolerance)
            {
                // 限制在[0,1]范围内
                ua = Math.Max(0, Math.Min(1, ua));

                double x = x1 + ua * (x2 - x1);
                double y = y1 + ua * (y2 - y1);

                intersection = new Point3d(x, y, 0);
                return true;
            }

            return false;
        }

        /// <summary>
        /// 判断点是否在线段上（2D）
        /// </summary>
        public static bool IsPointOnSegment2d(Point3d pt, Point3d segStart, Point3d segEnd, double tolerance = Tolerance.PointEqual)
        {
            // 点到线段两端的距离之和 ≈ 线段长度
            double d1 = Distance2d(pt, segStart);
            double d2 = Distance2d(pt, segEnd);
            double segLen = Distance2d(segStart, segEnd);

            return Math.Abs(d1 + d2 - segLen) < tolerance;
        }

        /// <summary>
        /// 计算点到直线的垂直距离（2D）
        /// </summary>
        public static double PointToLineDistance2d(Point3d pt, Point3d lineStart, Point3d lineEnd)
        {
            double A = pt.X - lineStart.X;
            double B = pt.Y - lineStart.Y;
            double C = lineEnd.X - lineStart.X;
            double D = lineEnd.Y - lineStart.Y;

            double dot = A * C + B * D;
            double lenSq = C * C + D * D;

            // 退化线段：这里必须返回 2D 距离，否则 Z 差会混进一个本方法承诺的平面距离里。
            if (lenSq < Tolerance.Global) return Distance2d(pt, lineStart);

            double param = dot / lenSq;

            Point3d closest;
            if (param < 0)
                closest = lineStart;
            else if (param > 1)
                closest = lineEnd;
            else
                closest = new Point3d(
                    lineStart.X + param * C,
                    lineStart.Y + param * D,
                    0);

            return Distance2d(pt, closest);
        }

        /// <summary>
        /// 获取点在线段上的投影参数 t (0~1)
        /// </summary>
        public static double GetParameterOnSegment(Point3d pt, Point3d segStart, Point3d segEnd)
        {
            double dx = segEnd.X - segStart.X;
            double dy = segEnd.Y - segStart.Y;

            double lenSq = dx * dx + dy * dy;
            if (lenSq < Tolerance.Global) return 0;

            double t = ((pt.X - segStart.X) * dx + (pt.Y - segStart.Y) * dy) / lenSq;
            return t;
        }

        #endregion

        #region 多段线相关

        /// <summary>
        /// 从多段线提取所有顶点
        /// </summary>
        public static List<Point3d> GetPolylineVertices(Polyline pline)
        {
            List<Point3d> vertices = new List<Point3d>();

            if (pline == null) return vertices;

            for (int i = 0; i < pline.NumberOfVertices; i++)
            {
                vertices.Add(pline.GetPoint3dAt(i));
            }

            return vertices;
        }

        /// <summary>
        /// 计算多段线总长度
        /// </summary>
        public static double GetPolylineLength(List<Point3d> vertices)
        {
            if (vertices == null || vertices.Count < 2) return 0;

            double length = 0;
            for (int i = 0; i < vertices.Count - 1; i++)
            {
                length += Distance2d(vertices[i], vertices[i + 1]);
            }
            return length;
        }

        /// <summary>
        /// 计算点到多段线的最近距离和最近点
        /// </summary>
        /// <param name="pt">查询点</param>
        /// <param name="vertices">多段线顶点</param>
        /// <param name="closestPoint">输出最近点</param>
        /// <param name="segmentIndex">输出最近线段索引</param>
        /// <returns>最近距离</returns>
        public static double PointToPolylineDistance2d(
            Point3d pt,
            List<Point3d> vertices,
            out Point3d closestPoint,
            out int segmentIndex)
        {
            closestPoint = Point3d.Origin;
            segmentIndex = -1;

            if (vertices == null || vertices.Count < 2)
                return double.MaxValue;

            double minDist = double.MaxValue;

            for (int i = 0; i < vertices.Count - 1; i++)
            {
                Point3d segStart = vertices[i];
                Point3d segEnd = vertices[i + 1];

                // 计算到这段的最近点
                double dx = segEnd.X - segStart.X;
                double dy = segEnd.Y - segStart.Y;
                double lenSq = dx * dx + dy * dy;

                Point3d closest;
                if (lenSq < Tolerance.Global)
                {
                    closest = segStart;
                }
                else
                {
                    double t = ((pt.X - segStart.X) * dx + (pt.Y - segStart.Y) * dy) / lenSq;
                    t = Math.Max(0, Math.Min(1, t));
                    closest = new Point3d(
                        segStart.X + t * dx,
                        segStart.Y + t * dy,
                        0);
                }

                double dist = Distance2d(pt, closest);
                if (dist < minDist)
                {
                    minDist = dist;
                    closestPoint = closest;
                    segmentIndex = i;
                }
            }

            return minDist;
        }

        #endregion

        #region 范围计算

        /// <summary>
        /// 计算点集的包围盒
        /// </summary>
        public static Extents3d GetExtents(IEnumerable<Point3d> points, double buffer = 0)
        {
            Extents3d ext = new Extents3d();

            bool first = true;
            foreach (Point3d pt in points)
            {
                if (first)
                {
                    ext = new Extents3d(pt, pt);
                    first = false;
                }
                else
                {
                    ext.AddPoint(pt);
                }
            }

            // 扩展缓冲区域
            if (buffer > 0 && !first)
            {
                Point3d minPt = ext.MinPoint;
                Point3d maxPt = ext.MaxPoint;
                ext = new Extents3d(
                    new Point3d(minPt.X - buffer, minPt.Y - buffer, minPt.Z - buffer),
                    new Point3d(maxPt.X + buffer, maxPt.Y + buffer, maxPt.Z + buffer)
                );
            }

            return ext;
        }

        /// <summary>
        /// 判断两个包围盒是否相交（2D）
        /// </summary>
        public static bool ExtentsIntersect2d(Extents3d a, Extents3d b, double tolerance = Tolerance.Global)
        {
            return a.MinPoint.X - tolerance <= b.MaxPoint.X &&
                   a.MaxPoint.X + tolerance >= b.MinPoint.X &&
                   a.MinPoint.Y - tolerance <= b.MaxPoint.Y &&
                   a.MaxPoint.Y + tolerance >= b.MinPoint.Y;
        }

        #endregion

        #region 角度与方向

        /// <summary>
        /// 计算线段的角度（弧度，0~2π）
        /// </summary>
        public static double GetSegmentAngle(Point3d start, Point3d end)
        {
            double angle = Math.Atan2(end.Y - start.Y, end.X - start.X);
            if (angle < 0) angle += 2 * Math.PI;
            return angle;
        }

        /// <summary>
        /// 弧度转角度
        /// </summary>
        public static double RadToDeg(double rad)
        {
            return rad * 180.0 / Math.PI;
        }

        /// <summary>
        /// 角度转弧度
        /// </summary>
        public static double DegToRad(double deg)
        {
            return deg * Math.PI / 180.0;
        }

        /// <summary>
        /// 获取剖面线方位描述（如"北偏东30°"）
        /// </summary>
        public static string GetDirectionDescription(Point3d start, Point3d end)
        {
            double angleRad = GetSegmentAngle(start, end);
            double angleDeg = RadToDeg(angleRad);

            string direction;
            double displayAngle;

            // 按八个方位描述
            if (angleDeg >= 337.5 || angleDeg < 22.5)
            {
                direction = "正东";
                // 337.5~360 是"东偏南"，应显示成负角；原实现直接写 350.0°。
                displayAngle = angleDeg > 180 ? angleDeg - 360 : angleDeg;
            }
            else if (angleDeg >= 22.5 && angleDeg < 67.5)
            {
                direction = "北偏东";
                displayAngle = 90 - angleDeg;
            }
            else if (angleDeg >= 67.5 && angleDeg < 112.5)
            {
                direction = "正北";
                displayAngle = angleDeg - 90;
            }
            else if (angleDeg >= 112.5 && angleDeg < 157.5)
            {
                direction = "北偏西";
                displayAngle = angleDeg - 90;
            }
            else if (angleDeg >= 157.5 && angleDeg < 202.5)
            {
                direction = "正西";
                displayAngle = 180 - angleDeg;
            }
            else if (angleDeg >= 202.5 && angleDeg < 247.5)
            {
                direction = "南偏西";
                displayAngle = 270 - angleDeg;
            }
            else if (angleDeg >= 247.5 && angleDeg < 292.5)
            {
                direction = "正南";
                displayAngle = angleDeg - 270;
            }
            else
            {
                direction = "南偏东";
                displayAngle = 360 - angleDeg;
            }

            // 如果接近正方向，只显示方向
            if (Math.Abs(displayAngle) < 1)
            {
                return direction;
            }
            else
            {
                return $"{direction}{displayAngle:F1}°";
            }
        }

        #endregion
    }
}
