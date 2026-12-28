using System;

namespace CadSectionTool.Core
{
    /// <summary>
    /// V366 / C-P0-3 · 曲线按弧长采样的纯函数口径（CAD-free）。
    /// 裁剪 Spline / Ellipse 的 StartParam 可能不为 0，弧长必须从
    /// GetDistanceAtParameter(StartParam) 起算，不能从 0 起算。
    /// </summary>
    public static class CurveArcLengthPolicy
    {
        public static bool TryRange(double fromDist, double toDist, out double from, out double to)
        {
            from = fromDist;
            to = toDist;
            if (double.IsNaN(from) || double.IsInfinity(from) ||
                double.IsNaN(to) || double.IsInfinity(to))
                return false;
            return to - from > 1e-9;
        }

        public static double DistanceAt(double from, double to, int index, int steps)
        {
            if (steps <= 0) return from;
            return from + (to - from) * ((double)index / steps);
        }

        public static int StepCount(double length, double minStep = 0.25,
            double maxLength = 1000.0, int maxSteps = 5000)
        {
            if (length <= 0 || double.IsNaN(length) || double.IsInfinity(length)) return 2;
            double step = Math.Max(minStep, length / maxLength);
            int n = (int)Math.Ceiling(length / step);
            return Math.Max(2, Math.Min(n, maxSteps));
        }
    }
}
