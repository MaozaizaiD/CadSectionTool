using System;
using System.Globalization;

namespace CadSectionTool.Core
{
    /// <summary>
    /// N1 · 采集完成日志的高程范围口径（CAD-free 纯函数）。
    /// V3.13.0 折线与标尺已排除 0 值 / 无值 / 非有限高程点，但日志仍直接打印
    /// SectionData.MinElevation，于是真机出现「0.00~640.00」而图面标尺是 550~650。
    /// 本类与 ZeroElevationProfile.IsZeroValue 共用同一过滤规则，不另写一套判定。
    /// </summary>
    public static class ElevationRangeForLog
    {
        public sealed class Result
        {
            /// <summary>有效点最小高程；无有效点时为 0。</summary>
            public double Min { get; set; }
            /// <summary>有效点最大高程；无有效点时为 0。</summary>
            public double Max { get; set; }
            /// <summary>有效点个数。</summary>
            public int ValidCount { get; set; }
            /// <summary>被过滤的 0 值 / 无值 / 非有限高程点个数。</summary>
            public int ExcludedCount { get; set; }
            /// <summary>是否存在至少一个有效点。</summary>
            public bool HasValid { get { return ValidCount > 0; } }
        }

        /// <summary>
        /// 逐点过滤并统计。hasValues 为 null 时视为全部有值；长度不足时同样按有值处理，
        /// 避免调用方漏传数组导致把有效点误判为无值点。
        /// </summary>
        public static Result Build(double[] elevations, bool[] hasValues)
        {
            Result r = new Result();
            if (elevations == null) return r;
            bool found = false;
            double min = double.MaxValue, max = double.MinValue;
            for (int i = 0; i < elevations.Length; i++)
            {
                bool has = hasValues == null || i >= hasValues.Length || hasValues[i];
                if (ZeroElevationProfile.IsZeroValue(elevations[i], has))
                {
                    r.ExcludedCount++;
                    continue;
                }
                double v = elevations[i];
                if (double.IsNaN(v) || double.IsInfinity(v))
                {
                    r.ExcludedCount++;
                    continue;
                }
                if (!found) { min = v; max = v; found = true; }
                else { if (v < min) min = v; if (v > max) max = v; }
                r.ValidCount++;
            }
            if (found) { r.Min = min; r.Max = max; }
            return r;
        }

        /// <summary>日志中的范围文案；无有效点时用「无有效高程点」而不打印 0.00。</summary>
        public static string FormatRange(Result r)
        {
            if (r == null || !r.HasValid) return "无有效高程点";
            return r.Min.ToString("F2", CultureInfo.InvariantCulture) + "~" +
                   r.Max.ToString("F2", CultureInfo.InvariantCulture);
        }

        /// <summary>完整口径文案，明确说明被排除的点数与模式，便于真机核对。</summary>
        public static string FormatDetail(Result r, int zeroMode)
        {
            if (r == null) return FormatRange(null);
            return "有效高程范围：" + FormatRange(r) +
                   "（有效 " + r.ValidCount.ToString(CultureInfo.InvariantCulture) +
                   " 点，0 值/无值点 " + r.ExcludedCount.ToString(CultureInfo.InvariantCulture) +
                   " 个按模式 " + zeroMode.ToString(CultureInfo.InvariantCulture) + " 映射，不计入折线与标尺）";
        }
    }
}
