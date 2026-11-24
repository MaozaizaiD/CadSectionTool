using System;

namespace CadSectionTool.Core
{
    /// <summary>
    /// V3.13.0：避让后标注的「可追溯引线」纯几何。
    ///
    /// 用户实测：多条地质界线在同一里程附近时，dz 标注被统一避让成竖排一列，
    /// 文字虽然不再互相压盖，却看不出每个 dz 属于哪一条界线。
    /// 这里只决定「要不要画、从哪连到哪」，不碰 AutoCAD 对象，可直接单测。
    /// </summary>
    public static class LabelLeader
    {
        public const double DefaultMoveTolerance = 1e-6;
        public const double MinHalfHeight = 0.5;

        /// <summary>标注被避让挪动过（或本来就有偏移）才需要引线，未动的标注保持干净。</summary>
        public static bool NeedsLeader(LabelPlacement p, double tolerance = DefaultMoveTolerance)
        {
            if (p == null) return false;
            double tol = tolerance > 0 ? tolerance : DefaultMoveTolerance;
            return Math.Abs(p.CenterX - p.AnchorX) > tol ||
                   Math.Abs(p.CenterY - p.AnchorY) > tol;
        }

        /// <summary>
        /// 返回 [ax, ay, ex, ey]：从标注锚点连到文字框靠近锚点一侧的边缘中点。
        /// 终点落在框边上，引线不会穿过文字本体。
        /// </summary>
        public static double[] Path(LabelPlacement p)
        {
            if (p == null) return new double[0];

            double ax = p.AnchorX, ay = p.AnchorY;
            double cx = p.CenterX, cy = p.CenterY;
            double halfH = Math.Max(MinHalfHeight, p.H / 2.0);
            double halfW = Math.Max(MinHalfHeight, p.W / 2.0);

            double ex = cx, ey = cy;
            double dy = cy - ay;
            double dx = cx - ax;

            if (Math.Abs(dy) > halfH)
            {
                // 文字整体在锚点上方 / 下方：连到上边缘或下边缘中点。
                ey = dy > 0 ? cy - halfH : cy + halfH;
            }
            else if (Math.Abs(dx) > halfW)
            {
                // 主要是水平错位：连到靠近锚点的那一侧边缘中点。
                ex = dx > 0 ? cx - halfW : cx + halfW;
            }
            else
            {
                // 偏移很小但仍需引线：连到框下边缘，避免零长度线。
                ey = cy - halfH;
            }

            return new double[] { ax, ay, ex, ey };
        }
    }
}
