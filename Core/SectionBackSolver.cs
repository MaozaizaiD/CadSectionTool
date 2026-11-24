using System;
using System.Collections.Generic;

namespace CadSectionTool.Core
{
    public struct BackPoint
    {
        public double Mileage;
        public double Elevation;

        public BackPoint(double mileage, double elevation)
        {
            Mileage = mileage;
            Elevation = elevation;
        }
    }

    /// <summary>
    /// 从已有断面图反算里程 / 高程（V3.4.0）。
    /// 与成图器使用同一组比例系数：ssx = 1000/横向比例分母，ssy = 1000/纵向比例分母。
    /// 用户必须显式指定比例与插入点；被手工缩放过的图会算错，调用方需给出偏差告警。
    /// </summary>
    public static class SectionBackSolver
    {
        public static BackPoint Solve(double drawingX, double drawingY,
            double originX, double originY, double horizontalScale, double verticalScale,
            double baseElevation)
        {
            double ssx = horizontalScale > 0 ? 1000.0 / horizontalScale : 1.0;
            double ssy = verticalScale > 0 ? 1000.0 / verticalScale : 1.0;
            return new BackPoint(
                (drawingX - originX) / ssx,
                baseElevation + (drawingY - originY) / ssy);
        }

        public static List<BackPoint> SolveAll(IList<double> xs, IList<double> ys,
            double originX, double originY, double horizontalScale, double verticalScale,
            double baseElevation)
        {
            List<BackPoint> result = new List<BackPoint>();
            if (xs == null || ys == null) return result;
            int n = Math.Min(xs.Count, ys.Count);
            for (int i = 0; i < n; i++)
                result.Add(Solve(xs[i], ys[i], originX, originY,
                    horizontalScale, verticalScale, baseElevation));
            return result;
        }

        /// <summary>逐点最大误差；用于「已知断面图反算 100 点，坐标误差 ≤ 1e-3」这类夹具。</summary>
        public static double MaxError(IList<BackPoint> actual, IList<BackPoint> expected)
        {
            if (actual == null || expected == null || actual.Count != expected.Count) return double.MaxValue;
            double max = 0;
            for (int i = 0; i < actual.Count; i++)
            {
                max = Math.Max(max, Math.Abs(actual[i].Mileage - expected[i].Mileage));
                max = Math.Max(max, Math.Abs(actual[i].Elevation - expected[i].Elevation));
            }
            return max;
        }

        /// <summary>手工缩放过的图会破坏比例假设：用两点已知间距估计实际系数并给出偏差。</summary>
        public static double ScaleDeviation(double measuredDistance, double expectedDistance)
        {
            if (Math.Abs(expectedDistance) < 1e-12) return double.MaxValue;
            return Math.Abs(measuredDistance / expectedDistance - 1.0);
        }
    }
}
