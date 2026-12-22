using System;

namespace CadSectionTool.Core
{
    /// <summary>
    /// V3.33.0 · 剖面成果范围与缓冲带判定（CAD-free 纯规则）。
    ///
    /// 硬约束：成果图横向长度 = 剖面线真实长度 L，缓冲只扩大采集范围，不改变成果范围。
    /// 采集端里程以真实剖面起点为 0、终点为 L；两端缓冲带内采到的交点不进交点表、
    /// 不出图，只把高程留给端点处地形线的连续性补正。
    ///
    /// 本类只依赖 double 与泛型，不引用 AutoCAD / WinForms，可 headless 单测。
    /// </summary>
    internal static class ProfileRangePolicy
    {
        /// <summary>里程比较容差：图面单位下的浮点噪声阈值。</summary>
        public const double DistanceTolerance = 1e-6;

        /// <summary>
        /// 真实剖面长度（图面单位），与 VbaProfileGenerator 的 totalLen 公式逐位同源。
        /// </summary>
        public static double RealLength(double[] profileCoords, double ps)
        {
            double scale = double.IsNaN(ps) || double.IsInfinity(ps) ? 1.0 : ps;
            double length = 0;
            if (profileCoords == null || profileCoords.Length < 4) return 0;
            // R2/P1-12 · 用偶数配对数求段数，奇数长度时丢弃最后一个孤立值，避免末段访问越界。
            int segments = profileCoords.Length / 2 - 2;
            for (int i = 0; i <= segments; i++)
            {
                double x1 = profileCoords[2 * i], y1 = profileCoords[2 * i + 1];
                double x2 = profileCoords[2 * i + 2], y2 = profileCoords[2 * i + 3];
                double dx = x2 - x1, dy = y2 - y1;
                length += Math.Sqrt(dx * dx + dy * dy) * scale;
            }
            return length;
        }

        /// <summary>里程是否落在真实剖面区间 [0, L] 内。</summary>
        public static bool IsInside(double distance, double length)
        {
            if (double.IsNaN(distance) || double.IsInfinity(distance)) return false;
            return distance >= -DistanceTolerance && distance <= length + DistanceTolerance;
        }

        /// <summary>-1 = 前端缓冲带，0 = 真实区间，1 = 后端缓冲带。</summary>
        public static int Side(double distance, double length)
        {
            if (double.IsNaN(distance) || double.IsInfinity(distance)) return 0;
            if (distance < -DistanceTolerance) return -1;
            if (distance > length + DistanceTolerance) return 1;
            return 0;
        }

    }
}
