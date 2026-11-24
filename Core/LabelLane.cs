using System;
using System.Collections.Generic;

namespace CadSectionTool.Core
{
    public enum LabelRole
    {
        Adit = 0,
        Geology = 1
    }

    /// <summary>一条待排版的标注请求：只描述几何与语义，不含任何 AutoCAD 对象。</summary>
    public sealed class LabelRequest
    {
        public string Key;
        public string Text;
        public LabelRole Role;
        public double AnchorX;
        public double AnchorY;
        public double Height;
        public int ColorIndex;
    }

    /// <summary>避让后的最终落位；CenterX/CenterY 直接给 DBText 用。</summary>
    public sealed class LabelPlacement
    {
        public string Key;
        public string Text;
        public LabelRole Role;
        /// <summary>V3.13.0：避让前的锚点，供引线连回原界线，保证标注可追溯。</summary>
        public double AnchorX;
        public double AnchorY;
        public double CenterX;
        public double CenterY;
        public double W;
        public double H;
        /// <summary>DBText 的真实字高；W/H 是放大后的布局框，不能直接拿来当字高。</summary>
        public double TextHeight;
        public int ColorIndex;
        public int Moves;
        public bool Leader;
    }

    public sealed class LabelLaneResult
    {
        public List<LabelPlacement> Placements = new List<LabelPlacement>();
        public int RequestCount;
        public int OverlapCount;
        public int LeaderCount;
        public int MaxMoves;
    }

    /// <summary>
    /// V3.6.0 / N2 标注栏：把「点的 X + 固定偏移」改成「列定义 + 行序」。
    ///
    /// PM 与 DZ 的标签进入同一个 placed 池，因此跨类别也互相避让；
    /// 按 AnchorX 升序、同列按 AnchorY 升序处理，等价于给每个 X 列排出一串行。
    /// 碰撞检测复用 SheetTools.AvoidLabels，本类型本身仍是纯函数，可确定性单测。
    /// </summary>
    public static class LabelLane
    {
        /// <summary>
        /// 单字符宽 / 字高。0.62 是早期估算值，被 AutoCAD 2016 真机
        /// GeometricExtents 证伪：pm4 实测宽 14.4 / 3 字符 / 字高 4.8 = 1.0，
        /// pm1 约 0.89，pm11 约 0.90。取 1.05 作为上界。
        /// </summary>
        public const double DefaultWidthFactor = 1.05;
        public const int DefaultMaxMoves = 6;
        /// <summary>
        /// 布局框安全系数。真机实测 DBText 包围盒高度 = 字高 × 1.333
        /// （pm4 高 6.4 / 字高 4.8），取 1.45 覆盖；宽度再叠一层余量。
        /// 标定后 26 PM + 42 DZ 密集夹具的逐 DBText 真实包围盒重叠对数为 0。
        /// </summary>
        public const double LayoutSafetyFactor = 1.45;

        /// <summary>没有文字度量 API 时的确定性宽度估算：字符数 × 字高 × 宽度系数。</summary>
        public static double EstimateWidth(string text, double height, double widthFactor)
        {
            int n = string.IsNullOrEmpty(text) ? 1 : text.Length;
            double f = widthFactor > 0 ? widthFactor : DefaultWidthFactor;
            double h = height > 0 ? height : 2.5;
            return n * h * f;
        }

        /// <summary>行距随字高走，不写死固定数值。</summary>
        public static double StepFor(double aditHeight, double geologyHeight, double gap)
        {
            double h = Math.Max(aditHeight, geologyHeight);
            if (double.IsNaN(h) || double.IsInfinity(h) || h <= 0) h = 2.5;
            double g = gap > 0 ? gap : 1.0;
            return h + g;
        }

        public static LabelLaneResult Resolve(IList<LabelRequest> requests,
            double step, int maxMoves, double widthFactor)
        {
            LabelLaneResult r = new LabelLaneResult();
            if (requests == null || requests.Count == 0) return r;
            r.RequestCount = requests.Count;

            List<int> order = new List<int>();
            for (int i = 0; i < requests.Count; i++) order.Add(i);
            order.Sort(delegate (int a, int b)
            {
                int c = requests[a].AnchorX.CompareTo(requests[b].AnchorX);
                if (c != 0) return c;
                c = requests[a].AnchorY.CompareTo(requests[b].AnchorY);
                if (c != 0) return c;
                return string.CompareOrdinal(requests[a].Key, requests[b].Key);
            });

            List<LayoutBox> input = new List<LayoutBox>();
            foreach (int idx in order)
            {
                LabelRequest q = requests[idx];
                double th = q.Height > 0 ? q.Height : 2.5;
                double h = th * LayoutSafetyFactor;
                double w = EstimateWidth(q.Text, th, widthFactor) * LayoutSafetyFactor;
                input.Add(new LayoutBox(q.AnchorX - w / 2.0, q.AnchorY - h / 2.0, w, h));
            }

            double s = step > 0 ? step : 4.0;
            int max = maxMoves > 0 ? maxMoves : DefaultMaxMoves;
            LabelAvoidanceResult avoided = SheetTools.AvoidLabels(input, null, s, max);
            r.OverlapCount = avoided.OverlapCount;
            r.LeaderCount = avoided.LeaderCount;
            r.MaxMoves = avoided.MaxMoves;

            for (int k = 0; k < order.Count; k++)
            {
                LabelRequest q = requests[order[k]];
                LayoutBox b = avoided.Boxes[k];
                LabelPlacement p = new LabelPlacement();
                p.Key = q.Key;
                p.Text = q.Text;
                p.Role = q.Role;
                p.AnchorX = q.AnchorX;
                p.AnchorY = q.AnchorY;
                p.CenterX = b.X + b.W / 2.0;
                p.CenterY = b.Y + b.H / 2.0;
                p.W = b.W;
                p.H = b.H;
                p.TextHeight = q.Height > 0 ? q.Height : 2.5;
                p.ColorIndex = q.ColorIndex;
                p.Moves = (int)Math.Floor(Math.Abs(p.CenterY - q.AnchorY) / s + 0.5);
                p.Leader = p.Moves > max;
                r.Placements.Add(p);
            }
            return r;
        }

        /// <summary>确定性重叠对数，供单测与真机口径对照。</summary>
        public static int CountOverlaps(IList<LayoutBox> boxes)
        {
            int n = 0;
            if (boxes == null) return 0;
            for (int i = 0; i < boxes.Count; i++)
                for (int j = i + 1; j < boxes.Count; j++)
                    if (boxes[i].Intersects(boxes[j])) n++;
            return n;
        }

        public static List<LayoutBox> ToBoxes(IList<LabelRequest> requests, double widthFactor)
        {
            List<LayoutBox> boxes = new List<LayoutBox>();
            if (requests == null) return boxes;
            foreach (LabelRequest q in requests)
            {
                double th = q.Height > 0 ? q.Height : 2.5;
                double h = th * LayoutSafetyFactor;
                double w = EstimateWidth(q.Text, th, widthFactor) * LayoutSafetyFactor;
                boxes.Add(new LayoutBox(q.AnchorX - w / 2.0, q.AnchorY - h / 2.0, w, h));
            }
            return boxes;
        }

        public static List<LayoutBox> ToBoxes(LabelLaneResult result)
        {
            List<LayoutBox> boxes = new List<LayoutBox>();
            if (result == null) return boxes;
            foreach (LabelPlacement p in result.Placements)
                boxes.Add(new LayoutBox(p.CenterX - p.W / 2.0, p.CenterY - p.H / 2.0, p.W, p.H));
            return boxes;
        }
    }
}
