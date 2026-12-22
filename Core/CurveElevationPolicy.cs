using System;
using System.Collections.Generic;

namespace CadSectionTool.Core
{
    /// <summary>
    /// V3.32.2 · 高程取值的 CAD-free 判定规则。
    ///
    /// 历史缺陷：同一条二维多段线在「等高线扫描」路径能靠顶点 Z 取到高程，
    /// 在「交点采集」路径却只读 Polyline.Elevation，顶点带 Z 而统一标高为 0 时
    /// 交点高程被判成 0；旧式 Polyline2d 在所有路径都没有分支。
    /// 这里把「什么算有效高程、怎么权重插值」抽成显式纯函数，供各路径共用。
    /// </summary>
    public static class CurveElevationPolicy
    {
        /// <summary>Z≈0 视为「没有 Z 信息」，而不是「高程 0 米」。P1/B1：统一取真源。</summary>
        public const double ZeroTolerance = ZeroElevationPolicy.SampleZeroTolerance;

        public static bool IsUsable(double z)
        {
            return !double.IsNaN(z) && !double.IsInfinity(z) && Math.Abs(z) > ZeroTolerance;
        }

        public static double FirstUsable(IEnumerable<double> values)
        {
            if (values == null) return 0;
            foreach (double v in values)
                if (IsUsable(v)) return v;
            return 0;
        }

        public static double AverageUsable(IEnumerable<double> values)
        {
            double sum = 0;
            int count = 0;
            if (values != null)
            {
                foreach (double v in values)
                {
                    if (!IsUsable(v)) continue;
                    sum += v;
                    count++;
                }
            }
            return count == 0 ? 0 : sum / count;
        }

        /// <summary>
        /// 端点插值。V3.41.0 / G-06 · 数值 0 是合法高程（海平面/跨零地形），必须参与插值。
        /// 这里用 IsFinite 判断"端点是否已有数值"，不再用 IsUsable（后者把 0 当缺测，仅用于
        /// 从实体读 Z 时的有效性判定）。0→10 中点=5、10→0 中点=5、-10→+10 中点=0。
        /// 真正未赋值的缺测用 NaN/Infinity 表示，此时退化为另一端。
        /// </summary>
        public static double Interpolate(double z0, double z1, double t)
        {
            bool ok0 = IsFinite(z0), ok1 = IsFinite(z1);
            if (!ok0 && !ok1) return 0;
            if (!ok0) return z1;
            if (!ok1) return z0;
            double u = t < 0 ? 0 : t > 1 ? 1 : t;
            return z0 + (z1 - z0) * u;
        }

        private static bool IsFinite(double z)
        {
            return !double.IsNaN(z) && !double.IsInfinity(z);
        }

        /// <summary>按到相邻顶点的距离加权插值：目标靠近哪个顶点，结果就偏向哪个顶点的高程。</summary>
        public static double InterpolateByDistance(
            IList<double> distances, IList<double> elevations, double targetDistance)
        {
            if (distances == null || elevations == null) return 0;
            int n = Math.Min(distances.Count, elevations.Count);
            if (n == 0) return 0;
            if (n == 1) return IsUsable(elevations[0]) ? elevations[0] : 0;

            for (int i = 0; i < n - 1; i++)
            {
                double d0 = distances[i], d1 = distances[i + 1];
                if (targetDistance < d0 || targetDistance > d1) continue;
                double span = d1 - d0;
                double t = Math.Abs(span) < 1e-12 ? 0 : (targetDistance - d0) / span;
                return Interpolate(elevations[i], elevations[i + 1], t);
            }

            return targetDistance < distances[0]
                ? (IsUsable(elevations[0]) ? elevations[0] : 0)
                : (IsUsable(elevations[n - 1]) ? elevations[n - 1] : 0);
        }
    }
}
