using System;
using System.Collections.Generic;
using System.Globalization;

namespace CadSectionTool.Core
{
    /// <summary>
    /// V3.25.0 · 地层界线外推与岩性配色（CAD-free 纯函数）。
    ///
    /// 外推规则（显式、可单测）：以「界线种子点」(里程 s0, 高程 z0) 为锚，
    /// 沿剖面按视倾角 α' 画直线 z(s) = z0 − tan(α')·(s − s0)，
    /// 再裁剪到绘图窗口 [sMin,sMax] × [minE,maxE]。α' 由 <see cref="ApparentDip"/> 换算，
    /// 与产状符号、钻孔分层着色共用同一套产状口径。
    /// 直立层（α'=90）退化为过 s0 的竖直线。
    /// </summary>

    /// <summary>一条界线种子：位置 + 用于换算视倾角的产状 + 岩性代号。</summary>
    public sealed class BoundarySeed
    {
        public double Mileage { get; set; }
        public double Elevation { get; set; }
        public double DipAzimuth { get; set; }
        public double TrueDip { get; set; }
        public string Code { get; set; }
        public string Name { get; set; }

        public BoundarySeed()
        {
            Code = "";
            Name = "";
        }
    }

    /// <summary>裁剪后的外推界线（剖面坐标下的一段直线）。</summary>
    public sealed class ExtrapolatedBoundary
    {
        public string Code { get; set; }
        public string Name { get; set; }
        public double MileageStart { get; set; }
        public double ElevationStart { get; set; }
        public double MileageEnd { get; set; }
        public double ElevationEnd { get; set; }
        public double SignedDipDegrees { get; set; }
        public double SlopeTan { get; set; }
        public double SeedMileage { get; set; }
        public double SeedElevation { get; set; }
        public int ColorIndex { get; set; }
    }

    /// <summary>图例条目：岩性代号 → 名称 → 颜色索引。</summary>
    public sealed class LegendItem
    {
        public string Code { get; set; }
        public string Name { get; set; }
        public int ColorIndex { get; set; }
    }

    /// <summary>地层界线外推与岩性配色。</summary>
    public static class StratigraphyPlot
    {
        private const double Eps = 1e-9;

        /// <summary>AutoCAD ACI 色板（避开 7 黑白，保证浅/深底都可见）。</summary>
        private static readonly int[] Palette =
            { 1, 2, 3, 4, 5, 6, 8, 30, 40, 50, 60, 70, 80, 90, 110, 140, 180, 210 };

        /// <summary>岩性代号 → 稳定颜色索引（同一代号任何一次运行都同色）。</summary>
        public static int ColorIndex(string code)
        {
            string key = (code ?? "").Trim();
            if (key.Length == 0) return 8;
            unchecked
            {
                uint h = 2166136261u;
                foreach (char ch in key)
                {
                    h ^= ch;
                    h *= 16777619u;
                }
                return Palette[(int)(h % (uint)Palette.Length)];
            }
        }

        /// <summary>
        /// 颜色索引 → 0xRRGGBB，供 GDI 预览使用（CAD 端直接用索引）。
        /// 未列索引按确定性哈希给一个中等饱和色。
        /// </summary>
        public static int ToRgb(int colorIndex)
        {
            switch (colorIndex)
            {
                case 1: return 0xC62828;   // 红
                case 2: return 0xC8A000;   // 黄
                case 3: return 0x2E7D32;   // 绿
                case 4: return 0x00838F;   // 青
                case 5: return 0x1565C0;   // 蓝
                case 6: return 0xAD1457;   // 洋红
                case 8: return 0x546E7A;   // 深灰
                case 30: return 0xEF6C00;
                case 40: return 0xD84315;
                case 50: return 0x9E9D24;
                case 60: return 0x00897B;
                case 70: return 0x0277BD;
                case 80: return 0x6A1B9A;
                case 90: return 0x4527A0;
                case 110: return 0x8E24AA;
                case 140: return 0x5E35B1;
                case 180: return 0x6D4C41;
                case 210: return 0x455A64;
            }
            int v = Math.Abs(colorIndex);
            int r = 60 + (v * 37) % 150;
            int g = 60 + (v * 71) % 150;
            int b = 60 + (v * 113) % 150;
            return (r << 16) | (g << 8) | b;
        }

        /// <summary>
        /// V3.28.7 · RGB(0~255) → 色板里最近的 ACI 索引。供「钻孔标注颜色」按钮选色后
        /// 落到 AutoCAD ACI 口径，保证 CAD / 预览 / 同源渲染三端用同一个索引。
        /// 纯函数、确定性；同色必得同索引。
        /// </summary>
        public static int NearestAciIndex(int r, int g, int b)
        {
            int rr = r < 0 ? 0 : (r > 255 ? 255 : r);
            int gg = g < 0 ? 0 : (g > 255 ? 255 : g);
            int bb = b < 0 ? 0 : (b > 255 ? 255 : b);
            long best = long.MaxValue;
            int bestIdx = 6;   // 洋红：色板内一定存在，作为安全回落
            foreach (int idx in Palette)
            {
                int rgb = ToRgb(idx);
                long dr = ((rgb >> 16) & 0xFF) - rr;
                long dg = ((rgb >> 8) & 0xFF) - gg;
                long db = (rgb & 0xFF) - bb;
                long dist = dr * dr + dg * dg + db * db;
                if (dist < best) { best = dist; bestIdx = idx; }
            }
            return bestIdx;
        }

        /// <summary>V3.28.7 · ACI 索引 → 中文色名，供颜色按钮回显。</summary>
        public static string AciName(int idx)
        {
            switch (idx)
            {
                case 1: return "红";
                case 2: return "黄";
                case 3: return "绿";
                case 4: return "青";
                case 5: return "蓝";
                case 6: return "洋红";
                case 8: return "深灰";
                default: return idx.ToString(CultureInfo.InvariantCulture) + "号色";
            }
        }

        /// <summary>从岩性代号 + 名称去重生成图例（按代号序数排序，确定性）。</summary>
        public static List<LegendItem> BuildLegend(IEnumerable<LegendItem> raw)
        {
            var map = new Dictionary<string, LegendItem>(StringComparer.Ordinal);
            if (raw != null)
            {
                foreach (var it in raw)
                {
                    if (it == null) continue;
                    string key = (it.Code ?? "").Trim();
                    if (key.Length == 0) key = (it.Name ?? "").Trim();
                    if (key.Length == 0) continue;
                    if (!map.ContainsKey(key))
                        map.Add(key, new LegendItem
                        {
                            Code = key,
                            Name = (it.Name ?? "").Trim().Length > 0 ? it.Name.Trim() : key,
                            ColorIndex = ColorIndex(key)
                        });
                }
            }
            var list = new List<LegendItem>(map.Values);
            list.Sort((a, b) => string.CompareOrdinal(a.Code, b.Code));
            return list;
        }

        /// <summary>
        /// 把种子点按视倾角外推并裁剪到绘图窗口。返回首尾 (里程,高程) 均为窗口内点的线段列表；
        /// 完全落在窗口外的种子不产出线段。直立层输出竖直线。
        /// </summary>
        public static List<ExtrapolatedBoundary> Extrapolate(IEnumerable<BoundarySeed> seeds,
            double sectionAzimuth, double sMin, double sMax, double minE, double maxE)
        {
            var result = new List<ExtrapolatedBoundary>();
            if (seeds == null) return result;
            if (sMax <= sMin) return result;
            if (maxE <= minE) maxE = minE + 1;

            foreach (var seed in seeds)
            {
                if (seed == null) continue;
                ApparentDipResult dip = ApparentDip.Resolve(
                    seed.DipAzimuth, seed.TrueDip, sectionAzimuth);

                double s0 = seed.Mileage;
                double z0 = seed.Elevation;
                double slope = dip.SlopeTan;
                bool vertical = dip.IsVertical;

                double x1, y1, x2, y2;
                if (vertical)
                {
                    if (s0 < sMin - Eps || s0 > sMax + Eps) continue;
                    double s = ApparentDip.Clamp(s0, sMin, sMax);
                    x1 = s; y1 = minE; x2 = s; y2 = maxE;
                }
                else
                {
                    // 候选端点：左右窗口边 + 上下高程边的交点。
                    var cand = new List<double[]>();
                    AddIfInside(cand, sMin, ZAt(slope, s0, z0, sMin), sMin, sMax, minE, maxE);
                    AddIfInside(cand, sMax, ZAt(slope, s0, z0, sMax), sMin, sMax, minE, maxE);
                    if (Math.Abs(slope) > Eps)
                    {
                        double sLo = s0 + (minE - z0) / slope;
                        double sHi = s0 + (maxE - z0) / slope;
                        AddIfInside(cand, sLo, minE, sMin, sMax, minE, maxE);
                        AddIfInside(cand, sHi, maxE, sMin, sMax, minE, maxE);
                    }
                    if (cand.Count < 2) continue;
                    cand.Sort((a, b) => a[0].CompareTo(b[0]));
                    x1 = cand[0][0]; y1 = cand[0][1];
                    x2 = cand[cand.Count - 1][0]; y2 = cand[cand.Count - 1][1];
                    if (Math.Abs(x2 - x1) < Eps && Math.Abs(y2 - y1) < Eps) continue;
                }

                string code = (seed.Code ?? "").Trim();
                result.Add(new ExtrapolatedBoundary
                {
                    Code = code,
                    Name = (seed.Name ?? "").Trim(),
                    MileageStart = x1,
                    ElevationStart = y1,
                    MileageEnd = x2,
                    ElevationEnd = y2,
                    SignedDipDegrees = dip.SignedDegrees,
                    SlopeTan = slope,
                    SeedMileage = s0,
                    SeedElevation = z0,
                    ColorIndex = ColorIndex(code.Length > 0 ? code : (seed.Name ?? ""))
                });
            }
            return result;
        }

        private static double ZAt(double slope, double s0, double z0, double s)
        {
            return z0 + slope * (s - s0);
        }

        private static void AddIfInside(List<double[]> cand, double s, double z,
            double sMin, double sMax, double minE, double maxE)
        {
            if (s < sMin - Eps || s > sMax + Eps) return;
            if (z < minE - Eps || z > maxE + Eps) return;
            double cs = ApparentDip.Clamp(s, sMin, sMax);
            double cz = ApparentDip.Clamp(z, minE, maxE);
            cand.Add(new double[] { cs, cz });
        }
    }
}
