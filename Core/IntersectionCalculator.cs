using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;

namespace CadSectionTool.Core
{
    public class IntersectionCalculator
    {
        public int MaxIntersectionCount { get; set; } = 5000;

        public bool RemoveZeroElevation { get; set; }
        public bool EnableContourInterpolation { get; set; }
        public double ContourInterval { get; set; }
        public double MileageTolerance { get; set; }

        public IntersectionCalculator()
        {
            RemoveZeroElevation = false;
            EnableContourInterpolation = false;
            ContourInterval = 0;
            MileageTolerance = 0.01;
        }

        public List<SectionPoint> Calculate(SectionData sectionData, List<ContourInfo> contours)
        {
            if (sectionData == null || contours == null)
                return new List<SectionPoint>();

            if (contours.Count == 0 || sectionData.SegmentCount == 0)
                return new List<SectionPoint>();

            List<SectionPoint> allPoints = new List<SectionPoint>();

            Database db = null;
            foreach (var c in contours)
            {
                if (!c.EntityId.IsValid) continue;
                try
                {
                    if (c.EntityId.Database != null)
                    {
                        db = c.EntityId.Database;
                        break;
                    }
                }
                catch { /* 该 ObjectId 不属于可访问数据库，继续找下一条 */ }
            }

            if (db == null)
                return allPoints;

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                try
                {
                    // V3.8.0：一次性构建整条剖面线脊线 Polyline，交点里程按弧长累计。
                    // 直线剖面线下脊线退化为两顶点直线，求交与里程与旧实现（Distance2d + 段起点）数学等价。
                    Polyline spinePline = null;
                    try
                    {
                        spinePline = BuildSpinePolyline(sectionData.ProfileVertices);
                        double planeZ = AverageZ(sectionData.ProfileVertices);

                        foreach (var contour in contours)
                        {
                            if (!contour.EntityId.IsValid || contour.EntityId.IsErased)
                                continue;

                            Entity ent = tr.GetObject(contour.EntityId, OpenMode.ForRead) as Entity;
                            Curve contourCurve = ent as Curve;
                            if (contourCurve == null)
                                continue;

                            double elevation = contour.Elevation.GetValueOrDefault(0);

                            // 每条等高线先把脊线放回 planeZ 平面再求交（重试路径可能改过高程）。
                            spinePline.Elevation = planeZ;
                            Point3dCollection intersectPts = new Point3dCollection();
                            contourCurve.IntersectWith(spinePline, Intersect.OnBothOperands, intersectPts, IntPtr.Zero, IntPtr.Zero);

                            // 2D 等高线位于 Z=0（或与剖面线同高）时按 planeZ 求交；
                            // 若为空且等高线本身带非零高程（3D 等高线），再抬到该高程平面重试一次。
                            if (intersectPts.Count == 0 &&
                                Math.Abs(elevation - planeZ) > Utils.Tolerance.Global)
                            {
                                spinePline.Elevation = elevation;
                                intersectPts.Clear();
                                contourCurve.IntersectWith(spinePline, Intersect.OnBothOperands, intersectPts, IntPtr.Zero, IntPtr.Zero);
                            }

                            foreach (Point3d pt in intersectPts)
                            {
                                // 里程：交点投影到脊线的累计弧长（弧线=真实弧长；直线=弦长，向后兼容）。
                                double m = sectionData.Spine != null
                                    ? sectionData.Spine.ArcLengthAt(pt)
                                    : Utils.GeometryHelper.Distance2d(sectionData.ProfileVertices[0], pt);

                                SectionPoint sp = new SectionPoint();
                                sp.Position = new Point3d(pt.X, pt.Y, elevation);
                                sp.Distance = m;
                                sp.Elevation = elevation;
                                sp.ContourLayer = contour.LayerName;
                                sp.ElevationSource = contour.ElevationSource;
                                sp.ContourHandle = contour.EntityId.Handle.ToString();
                                sp.ColorIndex = contour.ColorIndex;

                                allPoints.Add(sp);

                                if (allPoints.Count >= MaxIntersectionCount)
                                    break;
                            }

                            if (allPoints.Count >= MaxIntersectionCount)
                                break;
                        }
                    }
                    catch (System.Exception ex)
                    {
                        Utils.Logger.Debug($"交点计算出错：{ex.Message}");
                    }
                    finally
                    {
                        if (spinePline != null)
                            spinePline.Dispose();
                    }

                    tr.Commit();
                }
                catch (System.Exception ex)
                {
                    Utils.Logger.Error($"交点计算出错：{ex.Message}", ex);
                    tr.Abort();
                }
            }

            allPoints.Sort((a, b) => a.Distance.CompareTo(b.Distance));

            RemoveDuplicates(allPoints);

            if (EnableContourInterpolation)
            {
                if (ContourInterval <= 0)
                    ContourInterval = DetectContourInterval(allPoints);
                allPoints = InterpolateContours(allPoints);
            }

            if (RemoveZeroElevation)
            {
                allPoints.RemoveAll(p => Math.Abs(p.Elevation) < Utils.Tolerance.ElevationEqual);
            }

            return allPoints;
        }

        /// <summary>
        /// 去重时同时比较里程与高程。原实现只看里程，陡崖处两条不同高程的等高线
        /// 落在同一里程会被合并，剖面直接丢失一层地形。
        /// </summary>
        private int RemoveDuplicates(List<SectionPoint> points)
        {
            int removed = 0;
            for (int i = points.Count - 1; i > 0; i--)
            {
                bool sameMileage = Math.Abs(points[i].Distance - points[i - 1].Distance) < MileageTolerance;
                bool sameElevation = Math.Abs(points[i].Elevation - points[i - 1].Elevation) < Utils.Tolerance.ElevationEqual;
                if (sameMileage && sameElevation)
                {
                    points.RemoveAt(i);
                    removed++;
                }
            }
            return removed;
        }

        private double DetectContourInterval(List<SectionPoint> points)
        {
            if (points.Count < 2) return 10;
            var elevations = points.Select(p => p.Elevation).Distinct().OrderBy(e => e).ToList();
            if (elevations.Count < 2) return 10;
            double minDiff = double.MaxValue;
            for (int i = 1; i < elevations.Count; i++)
            {
                double diff = elevations[i] - elevations[i - 1];
                if (diff > 0 && diff < minDiff) minDiff = diff;
            }
            // 检测到接近 0 的间距时禁用内插，避免生成海量点
            return minDiff > Utils.Tolerance.ElevationEqual ? minDiff : 0;
        }

        /// <summary>
        /// 等高线内插：在相邻交点之间，按等高距的整数倍高程补点。
        /// 这是 EnableContourInterpolation / ContourInterval 两个属性原本声明却从未接线的功能。
        /// 内插点 ElevationSource = 3（插值），并按里程线性插值平面坐标。
        /// </summary>
        private List<SectionPoint> InterpolateContours(List<SectionPoint> points)
        {
            if (!EnableContourInterpolation || ContourInterval <= 0 || points.Count < 2)
                return points;

            var result = new List<SectionPoint>();
            result.Add(points[0]);

            for (int i = 1; i < points.Count; i++)
            {
                SectionPoint a = points[i - 1];
                SectionPoint b = points[i];
                double dElev = b.Elevation - a.Elevation;
                double dDist = b.Distance - a.Distance;

                if (Math.Abs(dElev) > ContourInterval && dDist > 0)
                {
                    double lo = Math.Min(a.Elevation, b.Elevation);
                    double hi = Math.Max(a.Elevation, b.Elevation);
                    double first = Math.Ceiling((lo + Utils.Tolerance.ElevationEqual) / ContourInterval) * ContourInterval;

                    for (double e = first; e < hi - Utils.Tolerance.ElevationEqual; e += ContourInterval)
                    {
                        double t = (e - a.Elevation) / dElev;
                        if (t <= 0 || t >= 1) continue;

                        SectionPoint sp = new SectionPoint();
                        sp.Distance = a.Distance + dDist * t;
                        sp.Elevation = e;
                        sp.Position = new Point3d(
                            a.Position.X + (b.Position.X - a.Position.X) * t,
                            a.Position.Y + (b.Position.Y - a.Position.Y) * t,
                            e);
                        sp.ElevationSource = 3;
                        sp.ContourLayer = a.ContourLayer;
                        sp.ContourHandle = a.ContourHandle;
                        sp.ColorIndex = a.ColorIndex;
                        result.Add(sp);

                        if (result.Count >= MaxIntersectionCount) break;
                    }
                }

                result.Add(b);
                if (result.Count >= MaxIntersectionCount) break;
            }

            return result;
        }

        /// <summary>
        /// 用剖面线顶点构建一条（未加入数据库的）脊线 Polyline，供 IntersectWith 整条求交。
        /// 顶点已是弧长采样后的脊线点，段间为直线短弦，近似原曲线几何。
        /// </summary>
        private static Polyline BuildSpinePolyline(List<Point3d> vertices)
        {
            Polyline pl = new Polyline();
            pl.SetDatabaseDefaults();
            if (vertices != null)
            {
                for (int i = 0; i < vertices.Count; i++)
                {
                    pl.AddVertexAt(i, new Point2d(vertices[i].X, vertices[i].Y), 0, 0, 0);
                }
            }
            return pl;
        }

        /// <summary>剖面线顶点 Z 的平均值，作为整条脊线的求交平面高程（平面剖面线恒为 0）。</summary>
        private static double AverageZ(List<Point3d> vertices)
        {
            if (vertices == null || vertices.Count == 0) return 0;
            double sum = 0;
            foreach (var v in vertices) sum += v.Z;
            return sum / vertices.Count;
        }
    }
}