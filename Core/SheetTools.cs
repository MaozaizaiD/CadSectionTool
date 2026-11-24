using System;
using System.Collections.Generic;

namespace CadSectionTool.Core
{
    public sealed class LabelAvoidanceResult
    {
        public List<LayoutBox> Boxes = new List<LayoutBox>();
        public int LeaderCount;
        public int OverlapCount;
        public int MaxMoves;
    }

    public sealed class SheetPlan
    {
        public string PaperSize;
        public int SheetCount;
        public int PerSheet;
        public List<string> DrawingNumbers = new List<string>();

        public string Summary()
        {
            return PaperSize + " 共 " + SheetCount.ToString() + " 张，每张 " +
                   PerSheet.ToString() + " 个剖面，图号 " +
                   (DrawingNumbers.Count == 0 ? "-" : DrawingNumbers[0] + "…" + DrawingNumbers[DrawingNumbers.Count - 1]);
        }
    }

    /// <summary>
    /// 少手工三件套（V3.3.1）：特殊土层图例、标注避让、A3 分幅排版。
    /// 全部是不依赖 AutoCAD 的纯函数，逐项可用夹具验证；AutoCAD 侧由 QPSHEET 命令消费结果。
    /// </summary>
    public static class SheetTools
    {
        public static string LegendCode(string soilName)
        {
            string s = soilName ?? "";
            if (s.IndexOf("耕") >= 0 || s.IndexOf("种植") >= 0) return "CULTIVATED";
            if (s.IndexOf("填") >= 0 || s.IndexOf("素填") >= 0 || s.IndexOf("杂填") >= 0) return "FILL";
            if (s.IndexOf("透镜") >= 0) return "LENS";
            return "";
        }

        /// <summary>图例去重且保序；普通土层不出图例。</summary>
        public static List<string> BuildLegend(IList<string> soilNames)
        {
            List<string> codes = new List<string>();
            if (soilNames == null) return codes;
            for (int i = 0; i < soilNames.Count; i++)
            {
                string code = LegendCode(soilNames[i]);
                if (code.Length > 0 && !codes.Contains(code)) codes.Add(code);
            }
            return codes;
        }

        /// <summary>
        /// 标注避让：与已有标注或障碍线相交时先沿 Y 上移；多次仍相交则降级为引线
        /// （移到一个确定的空白带），保证最终重叠数为 0。
        /// </summary>
        public static LabelAvoidanceResult AvoidLabels(IList<LayoutBox> labels,
            IList<LayoutBox> obstacles, double step, int maxMovesPerLabel)
        {
            LabelAvoidanceResult r = new LabelAvoidanceResult();
            double s = step > 0 ? step : 4.0;
            int maxMoves = maxMovesPerLabel > 0 ? maxMovesPerLabel : 6;
            List<LayoutBox> placed = new List<LayoutBox>();
            if (obstacles != null) placed.AddRange(obstacles);
            int obstaclesCount = placed.Count;

            if (labels != null)
            {
                for (int i = 0; i < labels.Count; i++)
                {
                    LayoutBox box = labels[i];
                    int moves = 0;
                    while (Collides(box, placed) && moves < maxMoves)
                    {
                        box = new LayoutBox(box.X, box.Y + s, box.W, box.H);
                        moves++;
                    }
                    if (Collides(box, placed))
                    {
                        // 仍相交：降级为引线，沿 Y 单调搜到第一个完全空白的位置。
                        // 步长取框高 + 间距，保证不会与已放置项再相交。
                        for (int k = 0; k < 200 && Collides(box, placed); k++)
                            box = new LayoutBox(box.X, box.Y + box.H + s, box.W, box.H);
                        r.LeaderCount++;
                    }
                    if (moves > r.MaxMoves) r.MaxMoves = moves;
                    placed.Add(box);
                    r.Boxes.Add(box);
                }
            }

            // 只统计「标注 vs 障碍」「标注 vs 标注」的重叠，障碍之间不算。
            for (int i = obstaclesCount; i < placed.Count; i++)
            {
                for (int j = 0; j < i; j++)
                    if (placed[i].Intersects(placed[j])) r.OverlapCount++;
            }
            return r;
        }

        private static bool Collides(LayoutBox box, IList<LayoutBox> others)
        {
            for (int i = 0; i < others.Count; i++)
                if (box.Intersects(others[i])) return true;
            return false;
        }

        /// <summary>按每张 perSheet 个剖面排 A3，图号连续。</summary>
        public static SheetPlan PlanA3(int sectionCount, int perSheet)
        {
            int per = perSheet > 0 ? perSheet : 4;
            SheetPlan p = new SheetPlan();
            p.PaperSize = "A3";
            p.PerSheet = per;
            if (sectionCount <= 0) return p;
            p.SheetCount = (sectionCount + per - 1) / per;
            for (int i = 1; i <= p.SheetCount; i++)
                p.DrawingNumbers.Add("A3-" + i.ToString("00"));
            return p;
        }

        public static SheetPlan PlanA3(int sectionCount)
        {
            return PlanA3(sectionCount, 4);
        }
    }
}
