using System;
using System.Collections.Generic;
using System.Globalization;
using Autodesk.AutoCAD.Geometry;

namespace CadSectionTool.Core
{
    /// <summary>
    /// V3.23.0 · 样品 / 品位投影数据层（CAD-free，可脱离 AutoCAD 单测）。
    ///
    /// 离散样品（钻孔样 / 刻槽样 / 民采样等）按「里程 + 高程」投到当前剖面：
    /// - 带 CAD 坐标的样品用 <see cref="ProfileSpine.ArcLengthAt"/> 反算里程；
    /// - 带显式里程的样品直接用，并夹到剖面线跨度内。
    /// 投影后在图面叠加标记并按品位着色，导出按里程相邻样品分段的平均品位表。
    ///
    /// 本文件不引用 DatabaseServices / WinForms，可接入 net48 / net8 / 单测三套编译集合。
    /// </summary>

    /// <summary>单个样品的源数据（未投影）。</summary>
    public sealed class SamplePoint
    {
        /// <summary>孔号 / 样品编号（如 ZK1、TC3）。</summary>
        public string HoleId { get; set; }

        /// <summary>显式里程（沿剖面线累计距离）。可空：为空时由 <see cref="Position"/> 反算。</summary>
        public double? Mileage { get; set; }

        /// <summary>CAD 世界坐标（平面图上的位置）。可空：为空时由 <see cref="Mileage"/> 直接给定。</summary>
        public Point3d? Position { get; set; }

        /// <summary>高程（米）。</summary>
        public double Elevation { get; set; }

        /// <summary>
        /// V3.26.0 · 高程留空标记：true 时按该里程处地形线自动吸附高程，
        /// 避免手填高程与图面窗口不一致导致标记被裁切。默认 false 保留旧口径。
        /// </summary>
        public bool AutoElevation { get; set; }

        /// <summary>品位（如 0.52 表示 0.52%）。可空：缺测样品不参与平均。</summary>
        public double? Grade { get; set; }

        /// <summary>岩性 / 岩石名称（如 花岗岩、板岩）。可空。</summary>
        public string Lithology { get; set; }

        /// <summary>备注。</summary>
        public string Comment { get; set; }

        public SamplePoint()
        {
            HoleId = "";
            Lithology = "";
            Comment = "";
        }

        public SamplePoint Clone()
        {
            return new SamplePoint
            {
                HoleId = this.HoleId ?? "",
                Mileage = this.Mileage,
                Position = this.Position,
                Elevation = this.Elevation,
                AutoElevation = this.AutoElevation,
                Grade = this.Grade,
                Lithology = this.Lithology ?? "",
                Comment = this.Comment ?? ""
            };
        }

        public override string ToString()
        {
            return "[" + (HoleId ?? "") + "] 里程=" +
                   (Mileage.HasValue ? Mileage.Value.ToString("F2", CultureInfo.InvariantCulture) : "?") +
                   " 高程=" + Elevation.ToString("F2", CultureInfo.InvariantCulture) +
                   " 品位=" + (Grade.HasValue ? Grade.Value.ToString("F3", CultureInfo.InvariantCulture) : "-");
        }
    }

    /// <summary>投影后的样品：里程已解析并夹取，附带是否在剖面范围内。</summary>
    public sealed class ProjectedSample
    {
        public SamplePoint Source { get; set; }
        public double Mileage { get; set; }
        /// <summary>
        /// V3.42.0/I-03 · 导出用源里程：显式里程原样保留，坐标反算的记录用反算值。
        /// 与 <see cref="Mileage"/>（图面夹取后）分离，避免导出把越界里程夹断或空脊线写 0。
        /// </summary>
        public double SourceMileage { get; set; }
        public double Elevation { get; set; }

        /// <summary>原始里程是否落在剖面线跨度内（含小容差）。越界样品仍给出夹取后的里程用于绘制，但标记为非范围内。</summary>
        public bool WithinExtent { get; set; }

        public double? Grade { get; set; }
        public string Lithology { get; set; }
        public string HoleId { get; set; }
    }

    /// <summary>相邻两样品之间的分段（用于品位色带与分段平均品位表）。</summary>
    public sealed class SampleSegment
    {
        public double MileageStart { get; set; }
        public double MileageEnd { get; set; }
        public double? AverageGrade { get; set; }
        public string DominantLithology { get; set; }
        public int SampleCount { get; set; }
    }

    /// <summary>
    /// 样品投影与分段平均的纯函数集合。所有方法确定性、可单测。
    /// </summary>
    public static class SampleProjection
    {
        /// <summary>里程范围判定的容差（图面单位）。</summary>
        private const double ExtentTol = 1e-6;

        /// <summary>
        /// 把单个样品投影到给定剖面脊线。
        /// - 显式里程优先，夹到 [0, TotalLength]；
        /// - 否则用 CAD 坐标经 <see cref="ProfileSpine.ArcLengthAt"/> 反算里程（结果已在 [0,TotalLength] 内）；
        /// - <see cref="ProjectedSample.WithinExtent"/> 仅对显式里程越界、或脊线无效（长度 0）时返回 false。
        /// </summary>
        public static ProjectedSample Project(ProfileSpine spine, SamplePoint sample)
        {
            if (sample == null) return null;
            var result = new ProjectedSample
            {
                Source = sample,
                Elevation = sample.Elevation,
                Grade = sample.Grade,
                Lithology = sample.Lithology ?? "",
                HoleId = sample.HoleId ?? ""
            };

            if (spine == null || spine.TotalLength <= 0)
            {
                // 无有效脊线：能直接给定里程才认为有效。
                if (sample.Mileage.HasValue)
                {
                    // V3.42.0/I-03 · 源里程原样保留（导出用），图面里程仍归零避免画到错误位置。
                    result.SourceMileage = sample.Mileage.Value;
                    result.Mileage = Clamp(sample.Mileage.Value, 0, 0);
                    result.WithinExtent = Math.Abs(sample.Mileage.Value) <= ExtentTol;
                }
                else
                {
                    result.Mileage = 0;
                    result.SourceMileage = 0;
                    result.WithinExtent = false;
                }
                return result;
            }

            double raw;
            if (sample.Mileage.HasValue)
            {
                raw = sample.Mileage.Value;
                result.SourceMileage = raw; // 显式里程原样保留，不夹断。
                result.WithinExtent = raw >= -ExtentTol && raw <= spine.TotalLength + ExtentTol;
            }
            else if (sample.Position.HasValue)
            {
                raw = spine.ArcLengthAt(sample.Position.Value);
                result.SourceMileage = raw; // 坐标反算值（本无显式里程）。
                result.WithinExtent = true; // 反算结果恒在 [0,TotalLength] 内
            }
            else
            {
                // 既无里程也无坐标：无法定位。
                result.Mileage = 0;
                result.SourceMileage = 0;
                result.WithinExtent = false;
                return result;
            }

            result.Mileage = Clamp(raw, 0, spine.TotalLength); // 图面夹取不变。
            return result;
        }

        /// <summary>批量投影并按里程升序返回（保留源序用于稳定排序）。</summary>
        public static List<ProjectedSample> ProjectAll(ProfileSpine spine, IEnumerable<SamplePoint> samples)
        {
            var list = new List<ProjectedSample>();
            if (samples == null) return list;
            int order = 0;
            foreach (var s in samples)
            {
                var p = Project(spine, s);
                if (p == null) continue;
                p.Source = s ?? p.Source;
                list.Add(p);
                order++;
            }
            // 确定性排序：里程 → 孔号 → 原始序（用 HoleId 保证稳定，避免同里程时乱序）。
            list.Sort((a, b) =>
            {
                if (Math.Abs(a.Mileage - b.Mileage) > 1e-9) return a.Mileage.CompareTo(b.Mileage);
                int h = string.CompareOrdinal(a.HoleId ?? "", b.HoleId ?? "");
                if (h != 0) return h;
                return 0;
            });
            return list;
        }

        /// <summary>
        /// 把投影样品（按里程排序后）切成相邻两段之间的分段，输出每段平均品位与主岩性。
        /// 仅使用 <see cref="ProjectedSample.WithinExtent"/> 为 true 的样品；
        /// 不足 2 个时返回空列表（单点不形成分段，由导出层单列成点行）。
        /// </summary>
        public static List<SampleSegment> SegmentAverageGrade(IEnumerable<ProjectedSample> projected)
        {
            var segs = new List<SampleSegment>();
            if (projected == null) return segs;

            var valid = new List<ProjectedSample>();
            foreach (var p in projected)
                if (p != null && p.WithinExtent) valid.Add(p);
            valid.Sort((a, b) =>
            {
                if (Math.Abs(a.Mileage - b.Mileage) > 1e-9) return a.Mileage.CompareTo(b.Mileage);
                return string.CompareOrdinal(a.HoleId ?? "", b.HoleId ?? "");
            });

            for (int i = 0; i < valid.Count - 1; i++)
            {
                var a = valid[i];
                var b = valid[i + 1];
                double? avg = null;
                if (a.Grade.HasValue && b.Grade.HasValue)
                    avg = (a.Grade.Value + b.Grade.Value) / 2.0;

                string dom = DominantLithology(a.Lithology, b.Lithology);
                segs.Add(new SampleSegment
                {
                    MileageStart = a.Mileage,
                    MileageEnd = b.Mileage,
                    AverageGrade = avg,
                    DominantLithology = dom,
                    SampleCount = 2
                });
            }
            return segs;
        }

        /// <summary>主岩性：两样品中第一个非空岩性；都为空则返回空串。</summary>
        private static string DominantLithology(string x, string y)
        {
            if (!string.IsNullOrWhiteSpace(x)) return x.Trim();
            if (!string.IsNullOrWhiteSpace(y)) return y.Trim();
            return "";
        }

        /// <summary>品位格式化：缺测返回空串；否则按指定位数固定小数（不变科学计数）。</summary>
        public static string FormatGrade(double? grade, int decimals)
        {
            if (!grade.HasValue) return "";
            if (decimals < 0) decimals = 0;
            if (decimals > 6) decimals = 6;
            return grade.Value.ToString("F" + decimals, CultureInfo.InvariantCulture);
        }

        private static double Clamp(double v, double lo, double hi)
        {
            if (v < lo) return lo;
            if (v > hi) return hi;
            return v;
        }
    }
}
