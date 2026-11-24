using System;
using System.Collections.Generic;

namespace CadSectionTool.Core
{
    /// <summary>
    /// V3.15.1 · 网格刻度的 CAD-free 纯函数层。
    ///
    /// 真机反馈：勾选「显示网格线」后图面只有横向（高程）线，没有纵向（距离）线。
    /// 根因是旧实现只按 ty 生成水平线，DrawXTicks 又只在底轴画 2 单位短刻度，
    /// 从未产生纵向贯通线。本类把两个方向的刻度序列收敛到同一套规则：
    ///   - 横向刻度取高程区间 [minElev, maxElev]，步长 tickY，含两端；
    ///   - 纵向刻度取距离区间 [0, totalLen]，步长 tickX，含 0；
    /// 纵向步长与 DrawXTicks 使用的 tx 是同一个值，因此纵网格线必然落在
    /// 底部距离刻度上，不会出现「网格与刻度错位」。
    ///
    /// 只返回数值序列，坐标变换与实体写入仍由成图器负责，便于穷举单测。
    /// </summary>
    public static class GridPlan
    {
        /// <summary>单轴最多 512 条，防止极小步长把图纸写爆（与旧 guard 一致）。</summary>
        public const int MaxLinesPerAxis = 512;

        /// <summary>参与比较的容差，避免浮点累加把恰好落在边界的刻度漏掉。</summary>
        public const double Epsilon = 1e-9;

        /// <summary>刻度参数是否可用：区间非负有限、步长正有限。</summary>
        public static bool Valid(double span, double step)
        {
            if (double.IsNaN(span) || double.IsInfinity(span)) return false;
            if (double.IsNaN(step) || double.IsInfinity(step)) return false;
            return step > 0 && span >= 0;
        }

        /// <summary>横向网格的高程序列（绝对高程值），含 minElev 与不超过 maxElev 的末值。</summary>
        public static double[] ElevationTicks(double minElev, double maxElev, double tickY)
        {
            if (double.IsNaN(minElev) || double.IsInfinity(minElev)) return new double[0];
            if (!Valid(maxElev - minElev, tickY)) return new double[0];
            List<double> result = new List<double>();
            double e = minElev;
            int guard = 0;
            while (e <= maxElev + Epsilon && guard < MaxLinesPerAxis)
            {
                result.Add(e);
                guard++;
                e += tickY;
                if (double.IsNaN(e) || double.IsInfinity(e)) break;
            }
            return result.ToArray();
        }

        /// <summary>纵向网格的距离序列（距起点的距离值），从 0 起，不超过 totalLen。</summary>
        public static double[] DistanceTicks(double totalLen, double tickX)
        {
            if (!Valid(totalLen, tickX)) return new double[0];
            List<double> result = new List<double>();
            double d = 0;
            int guard = 0;
            while (d <= totalLen + Epsilon && guard < MaxLinesPerAxis)
            {
                result.Add(d);
                guard++;
                d += tickX;
                if (double.IsNaN(d) || double.IsInfinity(d)) break;
            }
            return result.ToArray();
        }

        /// <summary>
        /// 纵向网格与底部 X 刻度的同源断言：DrawXTicks 从 tx 起按 tx 递进，
        /// 另有 0 处一个独立刻度；本函数返回的序列去掉首项 0 后必须逐项一致。
        /// </summary>
        public static bool MatchesDistanceAxis(double[] ticks, double totalLen, double tickX)
        {
            if (ticks == null || ticks.Length == 0) return false;
            if (Math.Abs(ticks[0]) > Epsilon) return false;
            List<double> axis = new List<double>();
            for (double d = tickX, guard = 0; d <= totalLen + Epsilon && guard < MaxLinesPerAxis; d += tickX, guard++)
                axis.Add(d);
            if (ticks.Length - 1 != axis.Count) return false;
            for (int i = 0; i < axis.Count; i++)
                if (Math.Abs(ticks[i + 1] - axis[i]) > Epsilon) return false;
            return true;
        }
    }
}
