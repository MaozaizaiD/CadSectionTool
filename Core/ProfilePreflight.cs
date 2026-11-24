using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace CadSectionTool.Core
{
    public enum FindingLevel
    {
        Info = 0,
        Warning = 1,
        Error = 2
    }

    public sealed class Finding
    {
        public FindingLevel Level { get; set; }
        public string Code { get; set; }
        public double Mileage { get; set; }
        public int PointIndex { get; set; }
        public string Message { get; set; }
        public string Suggestion { get; set; }

        public string LevelText
        {
            get
            {
                switch (Level)
                {
                    case FindingLevel.Error: return "错误";
                    case FindingLevel.Warning: return "警告";
                    default: return "提示";
                }
            }
        }
    }

    /// <summary>体检器的最小点模型。SourceKind：0 未知 / 1 实体Z / 2 注记 / 3 高程点 / 4 内插 / 5 取不到。</summary>
    public sealed class PreflightPoint
    {
        public double Distance { get; set; }
        public double Elevation { get; set; }
        public string Handle { get; set; }
        public int SourceKind { get; set; }
    }

    public sealed class PreflightInput
    {
        public List<PreflightPoint> Points { get; set; }
        public List<string> SkippedLayers { get; set; }
        public double UcsOriginZ { get; set; }
        public bool UcsRotated { get; set; }
        public double GapFactor { get; set; }
        public double TotalLength { get; set; }
        /// <summary>V3.21.0 F4：剖线长（用户所选剖面线的 2D 弧长，模型单位，与里程同源）。供「剖线长 vs 地面线长一致性」体检。</summary>
        public double SectionLineLength { get; set; }
        public double ElevationJumpLimit { get; set; }

        public PreflightInput()
        {
            Points = new List<PreflightPoint>();
            SkippedLayers = new List<string>();
            GapFactor = 3.0;
            ElevationJumpLimit = 50.0;
        }
    }

    public sealed class PreflightReport
    {
        public List<Finding> Findings { get; set; }
        public double MedianSpacing { get; set; }
        public double GapThreshold { get; set; }
        public int PointCount { get; set; }
        public bool HasError { get; set; }
        public string Summary { get; set; }

        public PreflightReport()
        {
            Findings = new List<Finding>();
            Summary = "";
        }

        public int Count(FindingLevel level)
        {
            int n = 0;
            for (int i = 0; i < Findings.Count; i++) if (Findings[i].Level == level) n++;
            return n;
        }

        public bool HasCode(string code)
        {
            for (int i = 0; i < Findings.Count; i++)
                if (Findings[i].Code == code) return true;
            return false;
        }

        /// <summary>可直接用 Excel 打开的 CSV；字段固定为 级别/里程/代码/说明/建议。</summary>
        public string ToCsv()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("级别,里程,代码,说明,建议\r\n");
            for (int i = 0; i < Findings.Count; i++)
            {
                Finding f = Findings[i];
                sb.Append(Csv(f.LevelText)).Append(',')
                  .Append(Csv(f.Mileage.ToString("F3", CultureInfo.InvariantCulture))).Append(',')
                  .Append(Csv(f.Code)).Append(',')
                  .Append(Csv(f.Message)).Append(',')
                  .Append(Csv(f.Suggestion)).Append("\r\n");
            }
            return sb.ToString();
        }

        private static string Csv(string s)
        {
            string v = s ?? "";
            if (v.IndexOf(',') >= 0 || v.IndexOf('"') >= 0 || v.IndexOf('\n') >= 0 || v.IndexOf('\r') >= 0)
                return "\"" + v.Replace("\"", "\"\"") + "\"";
            return v;
        }
    }

    /// <summary>
    /// 出图前体检（V3.1.1）。
    ///
    /// 与旧 QPCHECK 的差别：旧版只查"数据出来的样子"（重复点/逆序/高程突变），
    /// 且只能事后手动调用；这里把"数据之所以少"的原因也列出来（冻结层、缺测段、
    /// UCS 偏移、零高程来源），并作为出图前的必经环节。
    /// 该类是纯函数：不修改输入点序，用户选"仍然出图"时成图结果与不体检逐点一致。
    /// </summary>
    public static class ProfilePreflight
    {
        public static PreflightReport Run(PreflightInput input)
        {
            PreflightReport report = new PreflightReport();
            if (input == null) input = new PreflightInput();
            List<PreflightPoint> pts = input.Points ?? new List<PreflightPoint>();
            report.PointCount = pts.Count;

            if (pts.Count == 0)
            {
                Add(report, FindingLevel.Error, "NO_POINTS", 0, -1,
                    "没有采到任何交点", "检查剖面线是否穿过等高线、图层是否被冻结、单位是否选错");
                Finish(report);
                return report;
            }

            List<double> gaps = new List<double>();
            for (int i = 1; i < pts.Count; i++)
            {
                double g = pts[i].Distance - pts[i - 1].Distance;
                if (!double.IsNaN(g) && !double.IsInfinity(g)) gaps.Add(g);
            }
            report.MedianSpacing = Median(gaps);
            double factor = input.GapFactor > 0 ? input.GapFactor : 3.0;
            double fallback = input.TotalLength > 0 ? input.TotalLength / 10.0 : 10.0;
            report.GapThreshold = report.MedianSpacing > 1e-9
                ? report.MedianSpacing * factor
                : fallback * factor;

            // 1) 冻结 / 关闭图层：定稿版静默跳过，用户只看到"点少了"
            List<string> layers = input.SkippedLayers ?? new List<string>();
            for (int i = 0; i < layers.Count; i++)
            {
                Add(report, FindingLevel.Warning, "FROZEN_LAYER", double.NaN, -1,
                    "图层「" + layers[i] + "」被冻结或关闭，其上的实体未参与采集",
                    "解冻该图层后重切，或在设置中启用「连冻结层一起采集」");
            }

            // 2) 缺测段 / 空段：两交点间距超过自适应阈值
            for (int i = 1; i < pts.Count; i++)
            {
                double g = pts[i].Distance - pts[i - 1].Distance;
                if (double.IsNaN(g) || double.IsInfinity(g)) continue;
                if (g > report.GapThreshold)
                {
                    double middle = (pts[i - 1].Distance + pts[i].Distance) / 2.0;
                    Add(report, FindingLevel.Warning, "MISSING_SEGMENT", middle, i,
                        "K" + Fmt(pts[i - 1].Distance) + " 至 K" + Fmt(pts[i].Distance) +
                        " 之间 " + Fmt(g) + " m 没有交点（阈值 " + Fmt(report.GapThreshold) + " m）",
                        "回平面图检查该段是否缺高程点/等高线，或启用高程点投影补点");
                }
            }

            // 3) 零高程 / 高程来源可疑：静默出平线的根因
            for (int i = 0; i < pts.Count; i++)
            {
                PreflightPoint p = pts[i];
                bool zero = Math.Abs(p.Elevation) < 1e-6;
                bool noSource = p.SourceKind == 5;
                if (zero || noSource)
                {
                    Add(report, FindingLevel.Warning, "ZERO_ELEVATION", p.Distance, i,
                        "第 " + (i + 1) + " 点高程为 0 或来源不明",
                        "检查等高线 Z 值；如只有文字注记，请启用零高程多级回退");
                }
            }

            // 4) 里程重复 / 逆序：剖面自交的两类直接原因
            for (int i = 1; i < pts.Count; i++)
            {
                double d = pts[i].Distance - pts[i - 1].Distance;
                if (d < -1e-9)
                {
                    Add(report, FindingLevel.Error, "ORDER", pts[i].Distance, i,
                        "第 " + (i + 1) + " 点里程小于前一点（点序错误）",
                        "使用稳定排序修正点序后再出图");
                }
                else if (Math.Abs(d) < 1e-9)
                {
                    Add(report, FindingLevel.Warning, "DUPLICATE_MILEAGE", pts[i].Distance, i,
                        "第 " + i + " / " + (i + 1) + " 点里程相同，剖面线可能自交",
                        "在预览编辑器里合并或微调同里程点；里程相同时按高程与 Handle 稳定排序");
                }
            }

            // 5) UCS 偏移 / 旋转：高程整体偏移与平面坐标错位
            if (Math.Abs(input.UcsOriginZ) > 1e-6 || input.UcsRotated)
            {
                Add(report, FindingLevel.Warning, "UCS_OFFSET", double.NaN, -1,
                    "当前 UCS 非世界坐标系（原点 Z=" + Fmt(input.UcsOriginZ) +
                    (input.UcsRotated ? "，且存在旋转" : "") + "）",
                    "切到 WCS 后重切，或核对高程基准；体检单所示里程按当前单位换算");
            }

            // 6) 沿用旧 QPCHECK 的两条数值检查，避免功能回退
            double jumpLimit = input.ElevationJumpLimit > 0 ? input.ElevationJumpLimit : 50.0;
            for (int i = 1; i < pts.Count; i++)
            {
                double diff = Math.Abs(pts[i].Elevation - pts[i - 1].Elevation);
                if (diff > jumpLimit)
                    Add(report, FindingLevel.Warning, "ELEVATION_JUMP", pts[i].Distance, i,
                        "相邻点高程突变 " + Fmt(diff) + " m", "核对该处高程注记或等高线 Z 值");
            }
            if (pts.Count < 3)
            {
                Add(report, FindingLevel.Warning, "TOO_FEW_POINTS", double.NaN, -1,
                    "仅采到 " + pts.Count.ToString() + " 个交点，剖面形状不可信",
                    "检查图层过滤、扫描范围与剖面线是否穿过地形");
            }

            // 7) V3.21.0 F4（理正 SP3 第 13 条）：剖线长 vs 地面线长一致性
            CheckSectionGroundLength(report, input, pts);

            Finish(report);
            return report;
        }

        /// <summary>
        /// F4：剖线长（用户所选剖面线 2D 弧长）与由交点重建的地面线长度一致性。
        /// 两点口径：① 地面线水平投影长应等于剖线长，偏差过大说明地面线未覆盖完整剖线或剖面线选错；
        /// ② 地面线 3D 长 / 水平长 远超 1 说明高程单位或采集异常（如把毫米当米）。
        /// 纯函数，不修改输入。
        /// </summary>
        private static void CheckSectionGroundLength(PreflightReport report, PreflightInput input, List<PreflightPoint> pts)
        {
            if (pts == null || pts.Count < 2) return;
            double minD = pts[0].Distance, maxD = pts[0].Distance;
            double ground3d = 0;
            for (int i = 0; i < pts.Count; i++)
            {
                if (pts[i].Distance < minD) minD = pts[i].Distance;
                if (pts[i].Distance > maxD) maxD = pts[i].Distance;
                if (i > 0)
                {
                    double dh = pts[i].Distance - pts[i - 1].Distance;
                    double de = pts[i].Elevation - pts[i - 1].Elevation;
                    if (!double.IsNaN(dh) && !double.IsNaN(de))
                        ground3d += Math.Sqrt(dh * dh + de * de);
                }
            }
            double groundHoriz = maxD - minD;                 // 地面线水平投影长（模型单位）
            double sectionLen = input.SectionLineLength;       // 剖线长（模型单位，与里程同源）

            if (sectionLen > 1e-6 && groundHoriz > 1e-6)
            {
                double rel = Math.Abs(groundHoriz - sectionLen) / sectionLen;
                if (rel > 0.05)  // 5% 容差
                    Add(report, FindingLevel.Warning, "GROUND_VS_SECTION", double.NaN, -1,
                        "地面线水平长 " + Fmt(groundHoriz) + " 与剖线长 " + Fmt(sectionLen) +
                        " 不一致（偏差 " + Fmt(rel * 100) + "%）",
                        "核对地面线是否覆盖完整剖面线，或剖面线是否选错");
            }
            if (groundHoriz > 1e-6)
            {
                double undul = ground3d / groundHoriz;
                if (undul > 1.5)
                    Add(report, FindingLevel.Warning, "GROUND_UNDULATION", double.NaN, -1,
                        "地面线起伏过大（3D长/水平长=" + Fmt(undul) + "），疑似高程单位或采集异常",
                        "核对高程单位设置与等高线 Z 值");
            }
        }

        private static void Add(PreflightReport report, FindingLevel level, string code,
            double mileage, int index, string message, string suggestion)
        {
            report.Findings.Add(new Finding
            {
                Level = level,
                Code = code,
                Mileage = mileage,
                PointIndex = index,
                Message = message,
                Suggestion = suggestion
            });
        }

        private static void Finish(PreflightReport report)
        {
            report.HasError = report.Count(FindingLevel.Error) > 0;
            report.Summary = "共 " + report.PointCount.ToString() + " 点，错误 " +
                report.Count(FindingLevel.Error).ToString() + " / 警告 " +
                report.Count(FindingLevel.Warning).ToString() + " / 提示 " +
                report.Count(FindingLevel.Info).ToString() +
                "；缺测段阈值 " + Fmt(report.GapThreshold) + " m（间距中位数 " +
                Fmt(report.MedianSpacing) + " m）";
        }

        /// <summary>把外部检查器（如 CECS 九项）的结果并入体检单并重算汇总。</summary>
        public static void AppendFindings(PreflightReport report, IEnumerable<Finding> more)
        {
            if (report == null || more == null) return;
            foreach (Finding f in more) report.Findings.Add(f);
            Finish(report);
        }

        /// <summary>间距中位数；偶数个时取中间两数均值。</summary>
        public static double Median(IList<double> values)
        {
            if (values == null || values.Count == 0) return 0;
            List<double> sorted = new List<double>(values);
            sorted.Sort();
            int n = sorted.Count;
            if (n % 2 == 1) return sorted[n / 2];
            return (sorted[n / 2 - 1] + sorted[n / 2]) / 2.0;
        }

        /// <summary>稳定排序：里程 → 高程 → Handle。只在用户显式应用时调用，不改动 Run 的输入。</summary>
        public static List<PreflightPoint> StableSort(IList<PreflightPoint> points)
        {
            List<PreflightPoint> copy = new List<PreflightPoint>();
            if (points == null) return copy;
            for (int i = 0; i < points.Count; i++) copy.Add(points[i]);
            copy.Sort(delegate (PreflightPoint a, PreflightPoint b)
            {
                if (a == null || b == null) return 0;
                if (Math.Abs(a.Distance - b.Distance) > 1e-9) return a.Distance.CompareTo(b.Distance);
                if (Math.Abs(a.Elevation - b.Elevation) > 1e-9) return a.Elevation.CompareTo(b.Elevation);
                return string.CompareOrdinal(a.Handle ?? "", b.Handle ?? "");
            });
            return copy;
        }

        private static string Fmt(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return "-";
            return v.ToString("F2", CultureInfo.InvariantCulture);
        }
    }

    /// <summary>
    /// UCS→WCS 变换（I013）。系统变量取出的三个向量先在这里组装成矩阵，
    /// 再由 AutoCAD 侧读取后传入，保证纯函数可单测、不依赖运行时。
    /// </summary>
    public sealed class UcsFrame
    {
        public double[] Origin { get; set; }
        public double[] XDir { get; set; }
        public double[] YDir { get; set; }

        public UcsFrame()
        {
            Origin = new double[] { 0, 0, 0 };
            XDir = new double[] { 1, 0, 0 };
            YDir = new double[] { 0, 1, 0 };
        }

        public static UcsFrame FromSystemVariables(object ucsOrg, object ucsXDir, object ucsYDir)
        {
            UcsFrame f = new UcsFrame();
            double[] o = AsVector(ucsOrg); if (o != null) f.Origin = o;
            double[] x = AsVector(ucsXDir); if (x != null) f.XDir = Normalize(x);
            double[] y = AsVector(ucsYDir); if (y != null) f.YDir = Normalize(y);
            return f;
        }

        private static double[] AsVector(object raw)
        {
            double[] v = raw as double[];
            if (v == null || v.Length < 3) return null;
            return new double[] { v[0], v[1], v[2] };
        }

        private static double[] Normalize(double[] v)
        {
            double n = Math.Sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]);
            if (n < 1e-12) return new double[] { 1, 0, 0 };
            return new double[] { v[0] / n, v[1] / n, v[2] / n };
        }

        public bool IsWorld()
        {
            return Math.Abs(Origin[0]) < 1e-9 && Math.Abs(Origin[1]) < 1e-9 &&
                   Math.Abs(Origin[2]) < 1e-9 &&
                   Math.Abs(XDir[0] - 1) < 1e-9 && Math.Abs(XDir[1]) < 1e-9 && Math.Abs(XDir[2]) < 1e-9 &&
                   Math.Abs(YDir[0]) < 1e-9 && Math.Abs(YDir[1] - 1) < 1e-9 && Math.Abs(YDir[2]) < 1e-9;
        }

        /// <summary>行主序 3×4 变换：前三列是 UCS 三轴在 WCS 中的方向，第四列是原点平移。</summary>
        public double[] ToWorldMatrix()
        {
            double[] x = XDir, y = YDir;
            double[] z = new double[]
            {
                x[1] * y[2] - x[2] * y[1],
                x[2] * y[0] - x[0] * y[2],
                x[0] * y[1] - x[1] * y[0]
            };
            return new double[]
            {
                x[0], y[0], z[0], Origin[0],
                x[1], y[1], z[1], Origin[1],
                x[2], y[2], z[2], Origin[2]
            };
        }

        public double[] Transform(double[] p)
        {
            if (p == null || p.Length < 3) return new double[] { 0, 0, 0 };
            double[] m = ToWorldMatrix();
            return new double[]
            {
                m[0] * p[0] + m[1] * p[1] + m[2] * p[2] + m[3],
                m[4] * p[0] + m[5] * p[1] + m[6] * p[2] + m[7],
                m[8] * p[0] + m[9] * p[1] + m[10] * p[2] + m[11]
            };
        }
    }
}
