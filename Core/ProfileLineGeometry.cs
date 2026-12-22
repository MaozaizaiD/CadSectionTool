using System;
using System.Collections.Generic;

namespace CadSectionTool.Core
{
    /// <summary>
    /// V3.13.0：剖面折线的 CAD-free 几何纯函数。
    ///
    /// 两个用途，都为了把「往图纸里塞临时实体再删掉」和「把简单直线重采样成几百段」
    /// 这两类多余操作从成图链 / 采集链里彻底拿掉：
    ///   1. CollinearKeepIndices —— 删除严格共线的中间顶点，折线形状与累计弧长逐位不变；
    ///   2. EvaluateY —— 竖线与折线交点的 Y，用来取代每个标注点一次
    ///      AppendEntity + IntersectWith + Erase 的临时探测线。
    ///
    /// 本文件不引用 AutoCAD / WinForms，可直接链接进 Tests/UnitTests.csproj 实跑。
    /// </summary>
    public static class ProfileLineGeometry
    {
        /// <summary>共线判定容差（图面单位²），按跨点线段长度缩放，兼容 1e7 量级的世界坐标。</summary>
        public const double DefaultCollinearTolerance = 1e-6;

        /// <summary>求交时的坐标容差。</summary>
        public const double QueryTolerance = 1e-9;

        /// <summary>
        /// 返回应保留的原始顶点索引。删除的是「与前后保留点严格共线、且方向不回头」的中间点，
        /// 因此折线形状不变、累计弧长不变、任意 x 处的 y 也不变（零几何误差）。
        /// </summary>
        public static int[] CollinearKeepIndices(double[] xs, double[] ys, double tolerance)
        {
            if (xs == null || ys == null || xs.Length != ys.Length || xs.Length == 0)
                return new int[0];

            int n = xs.Length;
            if (n <= 2)
            {
                int[] all = new int[n];
                for (int i = 0; i < n; i++) all[i] = i;
                return all;
            }

            double tol = tolerance > 0 ? tolerance : DefaultCollinearTolerance;
            List<int> keep = new List<int>();
            keep.Add(0);
            int last = 0;

            for (int i = 1; i < n - 1; i++)
            {
                double ax = xs[last], ay = ys[last];
                double bx = xs[i], by = ys[i];
                double cx = xs[i + 1], cy = ys[i + 1];

                double dx1 = bx - ax, dy1 = by - ay;
                double dx2 = cx - bx, dy2 = cy - by;
                double cross = dx1 * (cy - ay) - dy1 * (cx - ax);
                double dot = dx1 * dx2 + dy1 * dy2;

                // V3.41.0 / G-11 · 共线判定用「点到直线距离」阈值，不再用 cross≤tol*span。
                // 旧公式 eps=tol*span（span 为跨度平方）在 10km 剖面达 1e8，
                // 会把 0.01 图面单位的真实凸点误删。距离 = |cross| / |AC|，与跨度线性无关。
                double acLen = Math.Sqrt((cx - ax) * (cx - ax) + (cy - ay) * (cy - ay));
                double perpDist = acLen > 1e-12 ? Math.Abs(cross) / acLen : Math.Abs(cross);
                double dotTol = tol * Math.Max(1.0, acLen);

                // 回头的点（dot < 0）绝不删除，否则折线形状会被改写。
                if (perpDist <= tol && dot >= -dotTol)
                    continue;

                keep.Add(i);
                last = i;
            }

            keep.Add(n - 1);
            return keep.ToArray();
        }

        /// <summary>
        /// 竖线 x=queryX 与折线的交点 Y；折线在该 x 无覆盖时返回 NaN。
        /// 折线 x 单调递增（剖面折线按里程构造）时与 AutoCAD IntersectWith 的结果一致；
        /// 垂直段返回该段较高的端点，重复 x 段取最靠前的一段，保证确定性。
        /// </summary>
        public static double EvaluateY(double[] xs, double[] ys, double queryX)
        {
            if (xs == null || ys == null || xs.Length < 2 || xs.Length != ys.Length)
                return double.NaN;
            if (double.IsNaN(queryX) || double.IsInfinity(queryX))
                return double.NaN;

            double eps = QueryTolerance;
            for (int i = 0; i < xs.Length - 1; i++)
            {
                double x0 = xs[i], x1 = xs[i + 1];
                double lo = Math.Min(x0, x1), hi = Math.Max(x0, x1);
                if (queryX < lo - eps || queryX > hi + eps) continue;

                double y0 = ys[i], y1 = ys[i + 1];
                if (Math.Abs(x1 - x0) <= eps)
                    return Math.Max(y0, y1);

                double t = (queryX - x0) / (x1 - x0);
                if (t < 0) t = 0;
                if (t > 1) t = 1;
                return y0 + t * (y1 - y0);
            }
            return double.NaN;
        }

        /// <summary>折线累计长度，供单测验证抽稀前后弧长逐位不变。</summary>
        public static double PolylineLength(double[] xs, double[] ys)
        {
            if (xs == null || ys == null || xs.Length < 2 || xs.Length != ys.Length) return 0.0;
            double sum = 0.0;
            for (int i = 0; i < xs.Length - 1; i++)
            {
                double dx = xs[i + 1] - xs[i], dy = ys[i + 1] - ys[i];
                sum += Math.Sqrt(dx * dx + dy * dy);
            }
            return sum;
        }
    }
}
