using System;
using System.Collections.Generic;

namespace CadSectionTool.Core
{
    /// <summary>
    /// CASS 取点几何纯函数：点到折线垂足投影、最近点选择、投影段判定。
    /// 全程 double，按 EPSG:4524（东坐标约 3.6×10⁷）直接计算，不做字符串截断或 Math.Round 后比较。
    /// </summary>
    public static class CassGeometry
    {
        /// <summary>投影到折线：给出沿线路程（米）、垂距（米）、段号、垂足坐标与并列标记。</summary>
        public static CassProjection ProjectToPolyline(PlanarPoint p, IList<PlanarPoint> line)
        {
            CassProjection r = new CassProjection();
            if (line == null || line.Count < 2)
                return r;

            double accumulated = 0;
            double bestOffset = double.MaxValue;
            for (int i = 0; i < line.Count - 1; i++)
            {
                PlanarPoint a = line[i];
                PlanarPoint b = line[i + 1];
                double dx = b.X - a.X;
                double dy = b.Y - a.Y;
                double len2 = dx * dx + dy * dy;
                double t = 0;
                if (len2 > 1e-18)
                    t = ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len2;
                if (t < 0) t = 0;
                if (t > 1) t = 1;
                double qx = a.X + dx * t;
                double qy = a.Y + dy * t;
                double offset = Math.Sqrt((p.X - qx) * (p.X - qx) + (p.Y - qy) * (p.Y - qy));
                double segLen = Math.Sqrt(len2);
                double along = accumulated + segLen * t;

                if (offset < bestOffset - 1e-12)
                {
                    bestOffset = offset;
                    r.Valid = true;
                    r.DistanceAlong = along;
                    r.Offset = offset;
                    r.SegmentIndex = i;
                    r.Foot = new PlanarPoint(qx, qy);
                    r.Ambiguous = false;
                }
                else if (Math.Abs(offset - bestOffset) <= 1e-12 && r.Valid)
                {
                    // 并列最近段：段号小者优先，并标记 AmbiguousProjection。
                    r.Ambiguous = true;
                }
                accumulated += segLen;
            }
            return r;
        }

        /// <summary>点在折线端点延长区（投影落首端 t=0 或末端 t=1 且垂距显著）判定。</summary>
        public static bool IsOutsideExtent(PlanarPoint p, IList<PlanarPoint> line, double tol)
        {
            if (line == null || line.Count < 2) return true;
            PlanarPoint first = line[0];
            PlanarPoint last = line[line.Count - 1];
            PlanarPoint next = line[1];
            PlanarPoint prev = line[line.Count - 2];

            // 首段之前：与首段方向反向投影为负。
            double dx0 = next.X - first.X, dy0 = next.Y - first.Y;
            double dot0 = (p.X - first.X) * dx0 + (p.Y - first.Y) * dy0;
            double len0 = Math.Sqrt(dx0 * dx0 + dy0 * dy0);
            if (len0 > 1e-12 && dot0 < -tol * len0) return true;

            // 末段之后：与末段方向同向且超出。
            double dx1 = last.X - prev.X, dy1 = last.Y - prev.Y;
            double dot1 = (p.X - last.X) * dx1 + (p.Y - last.Y) * dy1;
            double len1 = Math.Sqrt(dx1 * dx1 + dy1 * dy1);
            if (len1 > 1e-12 && dot1 > tol * len1) return true;

            return false;
        }

        /// <summary>
        /// 在候选点中找离站位坐标平面距离最近者（站位坐标 = 剖面线上里程 s 处的点）。
        /// tie-break：距离近乎相等（差 &lt; 0.01 m）时，先比 |点里程 - 站位里程| 小者，再比 Handle 字典序。
        /// 超出 radius 的候选不参与。
        /// </summary>
        public static CassNearestResult NearestToStation(
            IList<CassCandidate> candidates, PlanarPoint station,
            double stationMeters, double radius)
        {
            CassNearestResult r = new CassNearestResult();
            CassCandidate best = null;
            double bestDist = double.MaxValue;
            double radiusLimit = radius > 0 ? radius : 0;

            for (int i = 0; i < candidates.Count; i++)
            {
                CassCandidate c = candidates[i];
                if (c.Excluded) continue;
                double d = Math.Sqrt((c.X - station.X) * (c.X - station.X) +
                                     (c.Y - station.Y) * (c.Y - station.Y));
                if (d > radiusLimit) continue;
                if (best == null || d < bestDist - 1e-9)
                {
                    best = c;
                    bestDist = d;
                    r.Ambiguous = false;
                }
                else if (Math.Abs(d - bestDist) <= 0.01)
                {
                    // 近乎等距：|里程差| 小者优先，再 Handle 字典序。
                    double aMile = Math.Abs(best.Mileage - stationMeters);
                    double bMile = Math.Abs(c.Mileage - stationMeters);
                    if (bMile < aMile - 1e-9 ||
                        (Math.Abs(bMile - aMile) <= 1e-9 &&
                         string.CompareOrdinal(c.Handle ?? "", best.Handle ?? "") < 0))
                    {
                        best = c;
                        bestDist = d;
                    }
                    r.Ambiguous = true;
                }
            }
            r.Point = best;
            r.Distance = best == null ? double.MaxValue : bestDist;
            return r;
        }

        /// <summary>两点平面距离（double）。</summary>
        public static double Distance(PlanarPoint a, PlanarPoint b)
        {
            double dx = a.X - b.X, dy = a.Y - b.Y;
            return Math.Sqrt(dx * dx + dy * dy);
        }
    }

    /// <summary>投影结果。</summary>
    public sealed class CassProjection
    {
        public bool Valid;
        public double DistanceAlong;
        public double Offset;
        public int SegmentIndex;
        public PlanarPoint Foot;
        public bool Ambiguous;
    }

    /// <summary>取点候选（几何部分，审计元数据见 CassPointMeta）。</summary>
    public sealed class CassCandidate
    {
        public double X;
        public double Y;
        public double Mileage;   // 该点投影到剖面线的里程（米）
        public string Handle;
        public bool Excluded;
        /// <summary>V3.41.0 / G-02 · 候选在原始 InputPoint 列表中的索引，用于精确回填引用（空 Handle 也稳定）。</summary>
        public int SourceIndex = -1;
    }

    /// <summary>最近点结果。</summary>
    public sealed class CassNearestResult
    {
        public CassCandidate Point;
        public double Distance;
        public bool Ambiguous;
    }
}
