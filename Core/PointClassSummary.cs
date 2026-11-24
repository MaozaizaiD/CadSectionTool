using System;
using System.Collections.Generic;
using System.Globalization;

namespace CadSectionTool.Core
{
    /// <summary>
    /// 一次采集的点分类统计。纯函数，不引用 AutoCAD / WinForms 类型，
    /// 可直接链接进纯逻辑单元测试实跑。
    ///
    /// V3.6.1 之前，用户只能从图面上看到一堆 pmN，看不到「哪些点有真实高程、
    /// 哪些是 Z≈0 被忽略的 0 值点、地质点/钻孔点各有多少」。
    /// 采集完成后把这些数字回显到命令行，并写入导出的点表，
    /// 0 值高程与真实高程点才真正可区分。
    /// </summary>
    public static class PointClassSummary
    {
        /// <summary>命令层把 SectionPoint 投影成这个无依赖的小结构。</summary>
        public sealed class Facet
        {
            public int PointClass;          // PointClassType 的数值
            public bool HasElevationValue;
            public string LabelSource = "";
            public string PointLabel = "";
        }

        public sealed class Counts
        {
            public int Total;
            public int Terrain;
            public int Geology;
            public int Adit;
            public int Borehole;
            public int Invalid;
            public int ZeroElevation;      // HasElevationValue == false
            public int PmLabels;           // 真正写出的 pmN 数
            public int FromAditLayer;      // 来自平峒线图层的点
            public int FromGeologyLayer;   // 来自地质界线图层的点
        }

        public static Counts Count(IEnumerable<Facet> points)
        {
            Counts c = new Counts();
            if (points == null) return c;
            foreach (Facet f in points)
            {
                if (f == null) continue;
                c.Total++;
                switch (f.PointClass)
                {
                    case 0: c.Terrain++; break;   // Terrain
                    case 1: c.Geology++; break;   // Geology
                    case 2: c.Adit++; break;      // Adit
                    case 4: c.Borehole++; break;  // Borehole
                    default: c.Invalid++; break;  // Invalid / 忽略
                }
                if (!f.HasElevationValue) c.ZeroElevation++;
                string label = f.PointLabel ?? "";
                if (label.StartsWith("pm", StringComparison.OrdinalIgnoreCase)) c.PmLabels++;
                string src = f.LabelSource ?? "";
                if (src == "PM_LAYER") c.FromAditLayer++;
                if (src == "DZ_LAYER") c.FromGeologyLayer++;
            }
            return c;
        }

        /// <summary>命令行回显用的一行中文说明；每个数字都带单位含义。</summary>
        public static string Describe(IEnumerable<Facet> points)
        {
            Counts c = Count(points);
            return "点分类：地形 " + c.Terrain.ToString(CultureInfo.InvariantCulture) +
                   " / 地质 " + c.Geology.ToString(CultureInfo.InvariantCulture) +
                   " / 平峒 " + c.Adit.ToString(CultureInfo.InvariantCulture) +
                   " / 钻孔 " + c.Borehole.ToString(CultureInfo.InvariantCulture) +
                   " / 忽略 " + c.Invalid.ToString(CultureInfo.InvariantCulture) +
                   "；0 值高程点 " + c.ZeroElevation.ToString(CultureInfo.InvariantCulture) +
                   "（其中来自地质图层 " + c.FromGeologyLayer.ToString(CultureInfo.InvariantCulture) +
                   "、平峒图层 " + c.FromAditLayer.ToString(CultureInfo.InvariantCulture) +
                   "）；pm 标注 " + c.PmLabels.ToString(CultureInfo.InvariantCulture) + " 处。";
        }

        /// <summary>0 高程模式的中文名，供交互提示与回显共用。</summary>
        public static string ModeName(int mode)
        {
            switch (mode)
            {
                case 1: return "地质点";
                case 2: return "地形点";
                case 3: return "平峒点";
                default: return "忽略";
            }
        }
    }
}
