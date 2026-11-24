using System;
using System.Collections.Generic;

namespace CadSectionTool.Core
{
    /// <summary>剖面成果的九项交付内容开关。按方案整理的工程审图清单，逐项独立判定。</summary>
    public sealed class CecsInput
    {
        public bool HasProfileLine { get; set; }
        public bool HasMileageAxis { get; set; }
        public bool HasElevationAxis { get; set; }
        public bool HasScaleBar { get; set; }
        public bool HasLegend { get; set; }
        public bool HasLithologyPattern { get; set; }
        public bool HasTitleBlock { get; set; }
        public bool HasBoreholeMarks { get; set; }
        public bool HasDirectionMark { get; set; }
    }

    public sealed class CecsReport
    {
        public List<string> MissingCodes { get; set; }
        public List<string> MissingNames { get; set; }
        public bool IsComplete { get; set; }

        public CecsReport()
        {
            MissingCodes = new List<string>();
            MissingNames = new List<string>();
            IsComplete = false;
        }
    }

    public struct LayoutBox
    {
        public double X;
        public double Y;
        public double W;
        public double H;

        public LayoutBox(double x, double y, double w, double h)
        {
            X = x; Y = y; W = w; H = h;
        }

        public double Right { get { return X + W; } }
        public double Top { get { return Y + H; } }

        public bool Intersects(LayoutBox other)
        {
            return X < other.Right && Right > other.X && Y < other.Top && Top > other.Y;
        }
    }

    /// <summary>
    /// 交付前内容与版面自检（V3.2.1）。
    /// 三项判定都是纯函数：九项清单、版面碰撞让位、填充区域闭合性。
    /// 不依赖 AutoCAD，可逐项构造残缺夹具验证。
    /// </summary>
    public static class CecsChecklist
    {
        private static readonly string[] Codes =
        {
            "PROFILE_LINE", "MILEAGE_AXIS", "ELEVATION_AXIS", "SCALE_BAR", "LEGEND",
            "LITHOLOGY_PATTERN", "TITLE_BLOCK", "BOREHOLE_MARKS", "DIRECTION_MARK"
        };

        private static readonly string[] Names =
        {
            "剖面地形线", "里程/距离坐标轴", "高程坐标轴", "比例尺", "图例",
            "岩性花纹/填充", "图签与图名", "钻孔位置与编号", "剖面方向/方位"
        };

        public static readonly int ItemCount = 9;

        public static CecsReport Check(CecsInput input)
        {
            CecsReport r = new CecsReport();
            if (input == null) input = new CecsInput();
            bool[] values =
            {
                input.HasProfileLine, input.HasMileageAxis, input.HasElevationAxis,
                input.HasScaleBar, input.HasLegend, input.HasLithologyPattern,
                input.HasTitleBlock, input.HasBoreholeMarks, input.HasDirectionMark
            };
            for (int i = 0; i < Codes.Length; i++)
            {
                if (!values[i]) { r.MissingCodes.Add(Codes[i]); r.MissingNames.Add(Names[i]); }
            }
            r.IsComplete = r.MissingCodes.Count == 0;
            return r;
        }

        /// <summary>由采集结果与出图参数推导九项状态；未实现的项一律如实记为缺失。</summary>
        public static CecsInput FromData(int pointCount, bool labelCoords, bool noRuler,
            bool showFill, bool showScaleBar, bool showDirection, bool showGridLines,
            bool hasBoreholes, bool hasTitle)
        {
            return new CecsInput
            {
                HasProfileLine = pointCount >= 2,
                HasMileageAxis = !noRuler,
                HasElevationAxis = !noRuler,
                HasScaleBar = showScaleBar,
                HasLegend = showGridLines,
                HasLithologyPattern = showFill,
                HasTitleBlock = hasTitle,
                HasBoreholeMarks = hasBoreholes,
                HasDirectionMark = showDirection || labelCoords
            };
        }

        /// <summary>把缺项转成体检单条目，缺什么、在哪补都写清楚。</summary>
        public static List<Finding> ToFindings(CecsReport report)
        {
            List<Finding> list = new List<Finding>();
            if (report == null) return list;
            for (int i = 0; i < report.MissingCodes.Count; i++)
            {
                string code = report.MissingCodes[i];
                string name = report.MissingNames[i];
                list.Add(new Finding
                {
                    Level = FindingLevel.Warning,
                    Code = "CECS_" + code,
                    Mileage = double.NaN,
                    PointIndex = -1,
                    Message = "剖面成果缺少「" + name + "」",
                    Suggestion = "在出图设置 / 图式模板中补齐该项后再提交审图"
                });
            }
            return list;
        }

        /// <summary>版面自动让位：把 b 沿 Y 上移直到与 a 不相交；次数超限则沿 X 右移。</summary>
        public static LayoutBox Avoid(LayoutBox fixedBox, LayoutBox moving, double step)
        {
            double s = step > 0 ? step : 5.0;
            LayoutBox result = moving;
            for (int i = 0; i < 100 && result.Intersects(fixedBox); i++)
                result = new LayoutBox(result.X, result.Y + s, result.W, result.H);
            for (int i = 0; i < 100 && result.Intersects(fixedBox); i++)
                result = new LayoutBox(result.X + s, result.Y, result.W, result.H);
            return result;
        }

        /// <summary>区域闭合判定：首尾点重合（容差内）且至少 4 个点、面积非零。</summary>
        public static bool IsClosed(IList<PlanarPoint> ring, double tolerance, out double area)
        {
            area = 0;
            if (ring == null || ring.Count < 4) return false;
            double tol = tolerance > 0 ? tolerance : 1e-6;
            PlanarPoint first = ring[0];
            PlanarPoint last = ring[ring.Count - 1];
            if (Math.Abs(first.X - last.X) > tol || Math.Abs(first.Y - last.Y) > tol) return false;

            double sum = 0;
            for (int i = 0; i < ring.Count - 1; i++)
                sum += ring[i].X * ring[i + 1].Y - ring[i + 1].X * ring[i].Y;
            area = Math.Abs(sum) / 2.0;
            return area > tol;
        }

        /// <summary>未闭合区域一律不填充，并返回可回显的告警条目。</summary>
        public static bool ShouldFill(IList<PlanarPoint> ring, out string reason)
        {
            double area;
            if (IsClosed(ring, 1e-6, out area))
            {
                reason = "";
                return true;
            }
            reason = "地层填充区域未闭合（首尾点不重合或面积为零），已跳过填充以避免花纹泄漏";
            return false;
        }
    }
}
