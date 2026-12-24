using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace CadSectionTool.Core
{
    public sealed class LightPreflightResult
    {
        public string[] Findings { get; set; }
        public string[] Warnings { get; set; }
        public bool NeedsConfirm { get; set; }
        public string Summary { get; set; }
        public int ValidPointCount { get; set; }
        public int TotalPointCount { get; set; }
    }

    /// <summary>
    /// B3 · 出图前轻量体检（CAD-free）。
    ///
    /// 与 QpPreflightGate 的分工：后者是可选的详细体检单（默认关闭，会弹窗、可导 CSV）；
    /// 这里每次出图都跑一次，只做常数次扫描、不碰 CAD、不写文件。
    /// 正常数据 Findings 为空 → 零新增交互；只有会明显画错的阻断级问题才请求用户确认。
    /// </summary>
    public static class LightPreflight
    {
        /// <summary>0 值 / 无值点占比超过该阈值只给提示，不阻断。</summary>
        public const double ZeroRatioWarning = 0.5;
        /// <summary>有效高差超过该值提示核对单位，不阻断。</summary>
        public const double ElevationSpanWarning = 5000.0;

        public static LightPreflightResult Run(double[] distances, double[] elevations, bool[] hasValues)
        {
            List<string> blocking = new List<string>();
            List<string> warnings = new List<string>();
            int total = distances == null ? 0 : distances.Length;
            int valid = 0;
            double minElev = double.MaxValue;
            double maxElev = double.MinValue;

            if (distances == null || elevations == null || hasValues == null ||
                distances.Length != elevations.Length || distances.Length != hasValues.Length)
            {
                blocking.Add("点集数组长度不一致，出图结果不可预期");
                return Finish(blocking, warnings, 0, 0);
            }

            double prevDistance = double.NegativeInfinity;
            int decreasing = 0;
            int duplicate = 0;
            int nonFinite = 0;
            int zeroPoints = 0;

            for (int i = 0; i < total; i++)
            {
                double d = distances[i];
                double h = elevations[i];
                bool has = hasValues[i];

                if (double.IsNaN(d) || double.IsInfinity(d))
                {
                    nonFinite++;
                    continue;
                }
                if (i > 0 && d < prevDistance - 1e-9) decreasing++;
                if (i > 0 && Math.Abs(d - prevDistance) <= 1e-9) duplicate++;
                prevDistance = d;

                // B-V362-04：IsZeroValue 对 NaN/Infinity 也返回 true；必须先判非有限值，
                // 否则「存在非有限数值」这条阻断项永远不可达，坏高程会被当成普通 0 值点放行。
                if (double.IsNaN(h) || double.IsInfinity(h)) { nonFinite++; continue; }
                bool isZero = ZeroElevationProfile.IsZeroValue(h, has);
                if (isZero) { zeroPoints++; continue; }

                valid++;
                if (h < minElev) minElev = h;
                if (h > maxElev) maxElev = h;
            }

            if (total < 2) blocking.Add("交点少于 2 个，无法形成剖面折线");
            if (valid < 2) blocking.Add("有效高程点少于 2 个，折线与标尺无法确定");
            if (nonFinite > 0)
                blocking.Add("存在 " + nonFinite + " 个非有限数值（NaN / Infinity），请先修复数据");
            if (decreasing > 0)
                blocking.Add("存在 " + decreasing + " 处里程倒退，剖面折线会自交");

            if (duplicate > 0)
                warnings.Add("存在 " + duplicate + " 处重复里程（同桩号多值）");
            if (total > 0 && (double)zeroPoints / total > ZeroRatioWarning)
                warnings.Add("0 值 / 无值点占比 " +
                    ((double)zeroPoints / total).ToString("P0", CultureInfo.InvariantCulture) +
                    "，请核对 0 高程处理模式");
            if (valid >= 2 && maxElev - minElev > ElevationSpanWarning)
                warnings.Add("有效高差 " +
                    (maxElev - minElev).ToString("F1", CultureInfo.InvariantCulture) +
                    "，请核对高程单位");

            return Finish(blocking, warnings, valid, total);
        }

        private static LightPreflightResult Finish(
            List<string> blocking, List<string> warnings, int valid, int total)
        {
            LightPreflightResult r = new LightPreflightResult();
            r.Findings = blocking.ToArray();
            r.Warnings = warnings.ToArray();
            r.NeedsConfirm = blocking.Count > 0;
            r.ValidPointCount = valid;
            r.TotalPointCount = total;
            r.Summary = "轻量体检：" + total + " 点 / 有效 " + valid + " 点，阻断 " +
                        blocking.Count + " 项，提示 " + warnings.Count + " 项";
            return r;
        }

        /// <summary>仅在阻断级问题存在时调用：生成确认框正文，不用于正常路径。</summary>
        public static string Format(LightPreflightResult r)
        {
            if (r == null) return "";
            StringBuilder sb = new StringBuilder();
            sb.Append(r.Summary);
            foreach (string f in r.Findings) sb.Append("\n  [阻断] ").Append(f);
            foreach (string w in r.Warnings) sb.Append("\n  [提示] ").Append(w);
            sb.Append(UiNoticeText.LightPreflightConfirmSuffix);
            return sb.ToString();
        }
    }
}
