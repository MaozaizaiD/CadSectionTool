using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace CadSectionTool.Core
{
    /// <summary>每个交点的高程来源。NONE 表示"确实取不到"，成图前必须让用户看见。</summary>
    public enum ElevationSourceKind
    {
        None = 0,
        EntityZ = 1,
        Text = 2,
        Point = 3,
        Interp = 4
    }

    public sealed class ElevationResolution
    {
        public double Value { get; set; }
        public ElevationSourceKind Source { get; set; }
        public bool HasValue { get; set; }
        public string Note { get; set; }

        public static ElevationResolution Missing(string note)
        {
            ElevationResolution r = new ElevationResolution();
            r.Value = 0;
            r.Source = ElevationSourceKind.None;
            r.HasValue = false;
            r.Note = note ?? "";
            return r;
        }
    }

    /// <summary>
    /// 零高程多级回退（问题台账 I007 / I008 / I009 / I010）。
    ///
    /// 定稿版只按实体 Z 判高程，Z≈0 时按 zeroMode 三档处理，结果要么丢点、
    /// 要么出一条平线。这里把"实体 Z / 邻近注记 / 邻近高程点 / 相邻等高线内插"
    /// 排成确定的优先级，并把来源记录在结果里，体检单据此提示"哪些点的高程是猜的"。
    /// 该类是纯函数，不依赖 AutoCAD，可在单元测试中逐档验证。
    /// </summary>
    public static class ElevationSourceResolver
    {
        // B-V362-05：与高程采样 / 文字解析的 Z≈0 唯一真源同源。
        public const double ZeroTolerance = ZeroElevationPolicy.SampleZeroTolerance;

        private static readonly Regex[] Patterns = new Regex[]
        {
            new Regex(@"^\s*([-+]?\d+(?:\.\d+)?)\s*$", RegexOptions.Compiled),
            new Regex(@"^\s*[Hh]\s*[=:：]\s*([-+]?\d+(?:\.\d+)?)", RegexOptions.Compiled),
            new Regex(@"^\s*(?:高程|标高|標高)\s*[=:：]?\s*([-+]?\d+(?:\.\d+)?)", RegexOptions.Compiled),
            new Regex(@"^\s*EL\s*[=:：]?\s*([-+]?\d+(?:\.\d+)?)", RegexOptions.IgnoreCase | RegexOptions.Compiled),
            new Regex(@"^\s*([-+]?\d+(?:\.\d+)?)\s*(?:m|M|米)\s*$", RegexOptions.Compiled)
        };

        public static bool IsZero(double value, double tolerance)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return true;
            double tol = tolerance > 0 ? tolerance : ZeroTolerance;
            return Math.Abs(value) <= tol;
        }

        /// <summary>解析高程文字。只认"数值本身"与明确的 H=/高程=/EL=/单位后缀，避免把桩号当高程。</summary>
        public static double? ParseElevationText(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            for (int i = 0; i < Patterns.Length; i++)
            {
                Match m = Patterns[i].Match(text);
                if (!m.Success) continue;
                Group g = m.Groups.Count > 1 ? m.Groups[1] : m.Groups[0];
                double v;
                if (double.TryParse(g.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out v) &&
                    !double.IsNaN(v) && !double.IsInfinity(v))
                    return v;
            }
            return null;
        }

        /// <summary>
        /// 按 Z → 注记 → 高程点 → 内插 的优先级解析。
        /// 所有入参都可为 null；全为 null 时返回 HasValue=false，绝不返回"假装是 0"的高程。
        /// </summary>
        public static ElevationResolution Resolve(double rawZ,
            double? fromText, double? fromPoint, double? fromInterp)
        {
            return Resolve(rawZ, fromText, fromPoint, fromInterp, ZeroTolerance);
        }

        public static ElevationResolution Resolve(double rawZ,
            double? fromText, double? fromPoint, double? fromInterp, double zeroTolerance)
        {
            if (!IsZero(rawZ, zeroTolerance))
            {
                return Make(rawZ, ElevationSourceKind.EntityZ, "实体 Z 值");
            }
            if (fromText.HasValue && IsFinite(fromText.Value))
            {
                return Make(fromText.Value, ElevationSourceKind.Text, "邻近高程注记");
            }
            if (fromPoint.HasValue && IsFinite(fromPoint.Value))
            {
                return Make(fromPoint.Value, ElevationSourceKind.Point, "邻近高程点投影");
            }
            if (fromInterp.HasValue && IsFinite(fromInterp.Value))
            {
                return Make(fromInterp.Value, ElevationSourceKind.Interp, "相邻等高线内插");
            }
            return ElevationResolution.Missing("Z≈0 且未找到注记、高程点或可内插的相邻等高线");
        }

        private static ElevationResolution Make(double value, ElevationSourceKind kind, string note)
        {
            ElevationResolution r = new ElevationResolution();
            r.Value = value;
            r.Source = kind;
            r.HasValue = true;
            r.Note = note;
            return r;
        }

        private static bool IsFinite(double v)
        {
            return !double.IsNaN(v) && !double.IsInfinity(v);
        }

        /// <summary>两相邻交点之间按里程线性内插；里程相同或越界时返回 null。</summary>
        public static double? Interpolate(double d0, double e0, double d1, double e1, double d)
        {
            double span = d1 - d0;
            if (Math.Abs(span) < 1e-12) return null;
            if (double.IsNaN(e0) || double.IsNaN(e1) || double.IsNaN(d)) return null;
            return e0 + (e1 - e0) * ((d - d0) / span);
        }

        /// <summary>相邻等高线内插：一条带高程的等高线采样（位置取曲线包围盒中心，Z 不在判定内）。</summary>
        public sealed class ContourElevationSample
        {
            public double X { get; set; }
            public double Y { get; set; }
            public double Elevation { get; set; }
        }

        /// <summary>
        /// 相邻等高线内插（问题台账 I007 / 外部调研第 1 号现场问题）。
        ///
        /// 给定测点与其附近若干带高程的等高线（已预计算到测点的 2D 距离），
        /// 取距离最近且高程不同的两条作为上下界，按「测点到两线的距离」做线性内插：
        ///   e = eLow + (eHigh - eLow) * (dLow / (dLow + dHigh))
        /// 越靠近某条线，高程越接近该线；落在两条线正中间则取均值。
        /// 纯函数：不引用 AutoCAD，可在单元测试中穷举。无可用上下界时返回 null（交还上层 zeroMode）。
        /// </summary>
        public static double? InterpolateBetweenContours(double x, double y,
            IList<ContourElevationSample> contours, double radius)
        {
            if (contours == null || contours.Count < 2 || radius <= 0) return null;
            const double tol = 1e-9;
            double bestD1 = double.MaxValue, bestE1 = 0;
            double bestD2 = double.MaxValue, bestE2 = 0;
            for (int i = 0; i < contours.Count; i++)
            {
                ContourElevationSample c = contours[i];
                if (c == null || double.IsNaN(c.Elevation) || double.IsInfinity(c.Elevation)) continue;
                double dx = c.X - x, dy = c.Y - y;
                double d = Math.Sqrt(dx * dx + dy * dy);
                if (d > radius) continue;
                if (d < bestD1) { bestD1 = d; bestE1 = c.Elevation; }
                else if (d < bestD2) { bestD2 = d; bestE2 = c.Elevation; }
            }
            if (bestD2 >= double.MaxValue) return null;          // 只有一条或没有
            if (Math.Abs(bestE1 - bestE2) < tol) return null;    // 两条同高，无法内插
            double sum = bestD1 + bestD2;
            if (sum < tol) return null;
            // 距离加权：越靠近 e1 越接近 e1；用 (1 - w)*e1 + w*e2，w = dLow/(dLow+dHigh)。
            double w = bestD1 / sum;
            return bestE1 + (bestE2 - bestE1) * w;
        }
    }
}
