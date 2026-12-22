using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;

namespace CadSectionTool.Core
{
    /// <summary>
    /// V3.32.2 · 全部实体类型的高程统一采样器。
    ///
    /// - Uniform：整条线的代表高程，用于扫描索引与无法按交点插值的实体。
    /// - UniformOrNull：无可识别高程返回 null，让图层名 / 文字标注等后续来源生效。
    /// - At：交点处的高程，轻量多段线按相邻顶点 Z 加权插值，普通直线按投影比例插值。
    ///
    /// Polyline2d（旧式二维多段线）按 Autodesk 文档，顶点 Position.Z 不承载高程，
    /// 真实高程在父线 Elevation（OCS Z）上，因此只取父线 Elevation，不做逐顶点插值。
    /// </summary>
    public static class CurveElevationSampler
    {
        public static double? UniformOrNull(Curve curve)
        {
            double z = Uniform(curve);
            return CurveElevationPolicy.IsUsable(z) ? z : (double?)null;
        }

        public static double Uniform(Curve curve)
        {
            if (curve == null) return 0;
            try
            {
                Polyline pl = curve as Polyline;
                if (pl != null)
                {
                    // 统一标高优先；为 0 时退回顶点各自 Z（二维多段线的顶点 Z 是真实高程来源）。
                    if (CurveElevationPolicy.IsUsable(pl.Elevation)) return pl.Elevation;
                    List<double> vertexZ = new List<double>();
                    for (int i = 0; i < pl.NumberOfVertices; i++)
                        vertexZ.Add(pl.GetPoint3dAt(i).Z);
                    return CurveElevationPolicy.AverageUsable(vertexZ);
                }

                Polyline2d p2 = curve as Polyline2d;
                if (p2 != null)
                {
                    if (CurveElevationPolicy.IsUsable(p2.Elevation)) return p2.Elevation;
                    Extents3d e2 = p2.GeometricExtents;
                    return CurveElevationPolicy.FirstUsable(
                        new[] { e2.MinPoint.Z, e2.MaxPoint.Z });
                }

                Line line = curve as Line;
                if (line != null)
                    return CurveElevationPolicy.AverageUsable(
                        new[] { line.StartPoint.Z, line.EndPoint.Z });

                Arc arc = curve as Arc;
                if (arc != null) return arc.Center.Z;
                Circle circle = curve as Circle;
                if (circle != null) return circle.Center.Z;
                Ellipse ellipse = curve as Ellipse;
                if (ellipse != null) return ellipse.Center.Z;

                // 三维多段线顶点 Z 即真实高程；样条的控制点 Z 不代表曲线高程，优先起点 Z。
                if (curve is Polyline3d)
                {
                    Extents3d e3 = curve.GeometricExtents;
                    double mid = (e3.MinPoint.Z + e3.MaxPoint.Z) * 0.5;
                    if (CurveElevationPolicy.IsUsable(mid)) return mid;
                    return CurveElevationPolicy.FirstUsable(
                        new[] { e3.MinPoint.Z, e3.MaxPoint.Z, curve.StartPoint.Z });
                }
                if (curve is Spline)
                {
                    double sz = curve.StartPoint.Z;
                    if (CurveElevationPolicy.IsUsable(sz)) return sz;
                    Extents3d es = curve.GeometricExtents;
                    return CurveElevationPolicy.FirstUsable(
                        new[] { (es.MinPoint.Z + es.MaxPoint.Z) * 0.5, es.MinPoint.Z, es.MaxPoint.Z });
                }

                return curve.StartPoint.Z;
            }
            catch (System.Exception ex)
            {
                Utils.Logger.Debug("采样实体高程失败：" + ex.Message);
                return 0;
            }
        }

        public static double At(Curve curve, Point3d hit)
        {
            double uniform = Uniform(curve);
            if (curve == null) return 0;
            try
            {
                Polyline pl = curve as Polyline;
                if (pl != null)
                {
                    // 统一标高是整条线的语义，直接采用；只有"靠顶点 Z 表达高程"时才插值。
                    if (CurveElevationPolicy.IsUsable(pl.Elevation)) return pl.Elevation;
                    int n = pl.NumberOfVertices;
                    if (n == 0) return uniform;

                    List<double> distances = new List<double>();
                    List<double> elevations = new List<double>();
                    for (int i = 0; i < n; i++)
                    {
                        Point3d v = pl.GetPoint3dAt(i);
                        double dx = v.X - hit.X, dy = v.Y - hit.Y;
                        distances.Add(Math.Sqrt(dx * dx + dy * dy));
                        elevations.Add(v.Z);
                    }

                    int nearest = 0, second = -1;
                    for (int i = 1; i < n; i++)
                    {
                        if (distances[i] < distances[nearest])
                        {
                            second = nearest;
                            nearest = i;
                        }
                        else if (second < 0 || distances[i] < distances[second])
                        {
                            second = i;
                        }
                    }
                    if (second < 0) return CurveElevationPolicy.IsUsable(elevations[nearest]) ? elevations[nearest] : uniform;

                    // 距离比例：命中点贴住最近顶点时权重为 0，落在两顶点中间时为 0.5。
                    double d0 = distances[nearest], d1 = distances[second];
                    double t = d0 + d1 < 1e-12 ? 0 : d0 / (d0 + d1);
                    double value = CurveElevationPolicy.Interpolate(
                        elevations[nearest], elevations[second], t);
                    return CurveElevationPolicy.IsUsable(value) ? value : uniform;
                }

                Line line = curve as Line;
                if (line != null)
                {
                    double dx = line.EndPoint.X - line.StartPoint.X;
                    double dy = line.EndPoint.Y - line.StartPoint.Y;
                    double len2 = dx * dx + dy * dy;
                    double t = len2 < 1e-12 ? 0
                        : ((hit.X - line.StartPoint.X) * dx + (hit.Y - line.StartPoint.Y) * dy) / len2;
                    double value = CurveElevationPolicy.Interpolate(
                        line.StartPoint.Z, line.EndPoint.Z, t);
                    return CurveElevationPolicy.IsUsable(value) ? value : uniform;
                }

                // Polyline2d / 圆弧 / 圆 / 椭圆 / 三维多段线 / 样条：交点处没有逐点高程语义。
                return uniform;
            }
            catch (System.Exception ex)
            {
                Utils.Logger.Debug("采样交点高程失败，退回整线高程：" + ex.Message);
                return uniform;
            }
        }
    }
}
