using System;
using System.Collections.Generic;

namespace CadSectionTool.Core
{
    /// <summary>
    /// 站位/间距/半径/里程桶的确定性纯函数。
    /// 全部来自 V0.2 定稿表，不引用 AutoCAD 类型，可直接进单元测试。
    /// 默认原则：站位间距 ≈ 图上 4~5 mm 对应的实地距离。
    /// </summary>
    public static class CassStationPolicy
    {
        /// <summary>工程常用取整档位。</summary>
        private static readonly double[] NiceSteps = { 1, 2, 5, 10, 20, 50 };

        /// <summary>
        /// 平面图比例尺 → 默认采集间距 Δ（米）。
        /// 非法（≤0/NaN/∞）回落 1000 → 5 m。
        /// 表内比例直接给值；其余按"约图上 4~5 mm"推 NiceRound(PlanScale/200)，钳制 [1,50]。
        /// </summary>
        public static double DefaultDeltaForPlanScale(double planScale)
        {
            if (double.IsNaN(planScale) || double.IsInfinity(planScale) || planScale <= 0)
                planScale = 1000.0;

            if (Nearly(planScale, 200)) return 1;
            if (Nearly(planScale, 500)) return 2;
            if (Nearly(planScale, 1000)) return 5;
            if (Nearly(planScale, 2000)) return 10;
            if (Nearly(planScale, 5000)) return 20;
            if (Nearly(planScale, 10000)) return 50;

            return NiceDelta(planScale / 200.0);
        }

        /// <summary>取 {1,2,5,10,20,50} 中最接近 v 的档；相同距离取小者；钳制 [1,50]。</summary>
        public static double NiceDelta(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return 5;
            if (v <= 1) return 1;
            if (v >= 50) return 50;
            double best = NiceSteps[0];
            double bestGap = Math.Abs(v - best);
            for (int i = 1; i < NiceSteps.Length; i++)
            {
                double gap = Math.Abs(v - NiceSteps[i]);
                if (gap < bestGap - 1e-12)
                {
                    best = NiceSteps[i];
                    bestGap = gap;
                }
            }
            return best;
        }

        /// <summary>
        /// V3.41.4 · 手动米数输入框在当前参数组合下的语义标签。
        /// 规则 C（指定米数范围内全部点）时始终是「范围米数」，与站位间距解耦；
        /// 规则 A/B 且采集间距选「手动米数」时是「站位间距」；其余组合不参与计算。
        /// </summary>
        public static string ManualInputLabel(int pickRule, int densityPreset)
        {
            int rule = (int)CassEnumGuard.PickRule(pickRule);
            int density = (int)CassEnumGuard.DensityPreset(densityPreset);
            if (rule == 2) return "范围米数";
            if (density == 2) return "站位间距";
            return "手动米数";
        }

        /// <summary>V3.41.4 · 手动米数输入框是否参与当前计算（规则 C 或手动间距预设）。</summary>
        public static bool ManualInputEnabled(int pickRule, int densityPreset)
        {
            int rule = (int)CassEnumGuard.PickRule(pickRule);
            int density = (int)CassEnumGuard.DensityPreset(densityPreset);
            return rule == 2 || density == 2;
        }

        /// <summary>每站最近点搜索半径 = clamp(3Δ, 10, 50) m。</summary>
        public static double StationNearestRadius(double delta)
        {
            return Clamp(3.0 * SanitizeDelta(delta), 10.0, 50.0);
        }

        /// <summary>规则 C 搜索范围 = clamp(4Δ, 20, 100) m。</summary>
        public static double RangeMeters(double delta)
        {
            return Clamp(4.0 * SanitizeDelta(delta), 20.0, 100.0);
        }

        /// <summary>同里程合并桶 = clamp(0.1Δ, 0.1, 1.0) m。</summary>
        public static double MileageBucket(double delta)
        {
            return Clamp(0.1 * SanitizeDelta(delta), 0.1, 1.0);
        }

        /// <summary>
        /// 站点去重阈值 = 0.001Δ，避免浮点重复站。
        /// </summary>
        public static double StationDedupTol(double delta)
        {
            return 0.001 * SanitizeDelta(delta);
        }

        /// <summary>
        /// 生成站位集合：{0, Δ, 2Δ, ...} ∪ {L} ∪ {折点里程(可选)}，
        /// 升序去重（阈 0.001Δ）；L&lt;Δ 时仍保留 0 与 L 两站。
        /// vertexStations 为折点在剖面线上的累计里程，可为 null。
        /// </summary>
        public static List<double> BuildStations(double length, double delta,
            bool forceVertices, IList<double> vertexStations)
        {
            List<double> result = new List<double>();
            double L = length > 0 && !double.IsNaN(length) && !double.IsInfinity(length) ? length : 0;
            double d = SanitizeDelta(delta);

            result.Add(0.0);
            if (L > 0)
            {
                int n = (int)Math.Floor(L / d);
                for (int i = 1; i <= n; i++)
                {
                    double s = i * d;
                    if (s < L - 1e-12) result.Add(s);
                }
                result.Add(L);
            }
            if (forceVertices && vertexStations != null)
            {
                for (int i = 0; i < vertexStations.Count; i++)
                {
                    double v = vertexStations[i];
                    if (v > 0 && v < L) result.Add(v);
                }
            }

            result.Sort();
            double tol = StationDedupTol(d);
            List<double> dedup = new List<double>();
            for (int i = 0; i < result.Count; i++)
            {
                double s = result[i];
                if (s < 0) s = 0;
                if (s > L) s = L;
                if (dedup.Count == 0 || s - dedup[dedup.Count - 1] > tol)
                    dedup.Add(s);
            }
            // 保证终点 L 必在（若被去重误吞）。
            if (L > 0 && (dedup.Count == 0 || Math.Abs(dedup[dedup.Count - 1] - L) > tol))
                dedup.Add(L);
            return dedup;
        }

        /// <summary>
        /// 解析手动间距输入：有效正数即返回；否则回落到 autoDelta。
        /// manualText 为 null/空/非法/≤0 时都回落 auto（与"空=自动"一致）。
        /// </summary>
        public static double ResolveManualOrAuto(string manualText, double autoDelta)
        {
            double auto = SanitizeDelta(autoDelta);
            if (string.IsNullOrWhiteSpace(manualText)) return auto;
            double v;
            if (!double.TryParse(manualText.Trim(),
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out v))
                return auto;
            if (double.IsNaN(v) || double.IsInfinity(v) || v <= 0) return auto;
            return v;
        }

        /// <summary>手动间距小于线上容差时给提示，但仍允许（由调用方决定显示）。</summary>
        public static bool IsDeltaBelowTolerance(double delta, double onLineTol)
        {
            return delta > 0 && delta < onLineTol;
        }

        /// <summary>
        /// 点密度提示：平均点间距 avgSpacing（米）与 Δ 比较。
        /// Δ 小于 0.5×平均点间距 → 判定"过密"，建议 Δ≈avgSpacing。
        /// </summary>
        public static bool IsDeltaTooDense(double delta, double avgSpacing)
        {
            if (delta <= 0 || avgSpacing <= 0 || double.IsNaN(avgSpacing) || double.IsInfinity(avgSpacing))
                return false;
            return delta < 0.5 * avgSpacing;
        }

        /// <summary>命中率 = 命中站位数 / 总站位；无站位返回 0。</summary>
        public static double HitRate(int hitStations, int totalStations)
        {
            if (totalStations <= 0) return 0;
            double r = (double)hitStations / totalStations;
            if (r < 0) r = 0;
            if (r > 1) r = 1;
            return r;
        }

        private static double SanitizeDelta(double delta)
        {
            if (double.IsNaN(delta) || double.IsInfinity(delta) || delta <= 0) return 5;
            return delta;
        }

        private static double Clamp(double v, double lo, double hi)
        {
            if (double.IsNaN(v)) return lo;
            if (v < lo) return lo;
            if (v > hi) return hi;
            return v;
        }

        private static bool Nearly(double a, double b)
        {
            return Math.Abs(a - b) < 1e-9;
        }
    }
}
