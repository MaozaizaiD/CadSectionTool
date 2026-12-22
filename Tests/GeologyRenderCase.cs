using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Autodesk.AutoCAD.Geometry;
using CadSectionTool.Core;

namespace CadSectionTool.Tests
{
    /// <summary>
    /// V3.26.0 · 模拟真实矿区剖面的出图渲染案例生成器（确定性、纯数据、无 IO 之外的依赖）。
    ///
    /// 用途：用与产品完全相同的 GeologyPlot.Build 编译一份绘制指令，导出为 JSON，
    /// 再由 render_geology_case.py 按与 PreviewForm 同源的坐标映射渲染成 PNG，
    /// 用于人工检查「产状符号是否看得见、钻孔柱状是否清晰、分层界线是否合理、标注是否压盖」。
    ///
    /// 案例数据全部为虚构，不来自任何真实项目。
    /// </summary>
    public static class GeologyRenderCase
    {
        public static int Write(string path, bool detailed = false)
        {
            // 剖线：正东向 500 m 直线；方位角 90°（里程增大方向 = 东）。
            var verts = new List<Point3d> { new Point3d(0, 0, 0), new Point3d(500, 0, 0) };
            var spine = new ProfileSpine(verts);

            // 地形线：起伏 520~640 m，12 个节点。
            var terrain = new List<TerrainNode>
            {
                new TerrainNode(0, 545), new TerrainNode(45, 560), new TerrainNode(90, 588),
                new TerrainNode(140, 604), new TerrainNode(190, 596), new TerrainNode(235, 578),
                new TerrainNode(280, 600), new TerrainNode(325, 622), new TerrainNode(370, 610),
                new TerrainNode(415, 592), new TerrainNode(460, 566), new TerrainNode(500, 552)
            };

            var snap = new GeologySnapshot
            {
                SectionAzimuth = 90,
                ShowAttitudes = true, ShowBoreholes = true, ShowStrata = true,
                ShowSamples = true, OffsetTolerance = 5,
                StrataDipAzimuth = 110, StrataTrueDip = 35,
                SymbolPixels = 34, LegendPosition = GeologyLegendPosition.TopRight,
                Terrain = new List<TerrainNode>(terrain)
            };

            // 产状：高程全部留空 → 自动吸附地形线（正是 V3.25.0 会画到窗口外的场景）。
            snap.Attitudes.Add(Att("DZ1", 80, 110, 40, "D2l"));
            snap.Attitudes.Add(Att("DZ2", 210, 100, 30, "D2l"));
            snap.Attitudes.Add(Att("DZ3", 340, 260, 55, "γ5"));
            snap.Attitudes.Add(Att("DZ4", 455, 90, 90, "F"));

            // 钻孔：全部只填里程，不填 X/Y；孔口高程留空吸附地形线。
            var zk1 = Hole("ZK1", 120, 150, 90, 90);
            AddIv(zk1, 0, 25, "Q", "第四系", null);
            AddIv(zk1, 25, 90, "D2l", "灰岩", null);
            AddIv(zk1, 90, 140, "D3m", "白云岩", 0.85);
            AddIv(zk1, 140, 150, "S", "板岩", null);
            snap.Boreholes.Add(zk1);

            var zk2 = Hole("ZK2", 280, 180, 110, 70);
            AddIv(zk2, 0, 30, "Q", "第四系", null);
            AddIv(zk2, 30, 110, "D2l", "灰岩", null);
            AddIv(zk2, 110, 165, "D3m", "白云岩", 1.62);
            AddIv(zk2, 165, 180, "γ5", "花岗岩", null);
            snap.Boreholes.Add(zk2);

            var zk3 = Hole("ZK3", 410, 120, 90, 90);
            AddIv(zk3, 0, 20, "Q", "第四系", null);
            AddIv(zk3, 20, 85, "γ5", "花岗岩", null);
            AddIv(zk3, 85, 120, "F", "断层破碎带", null);
            snap.Boreholes.Add(zk3);

            // 样品：8 件，高程留空吸附地形线，品位呈低→高→低。
            double[] sm = { 60, 120, 170, 230, 280, 330, 390, 450 };
            double?[] sg = { 0.12, 0.45, 0.88, 1.35, 2.10, 1.70, 0.95, 0.30 };
            for (int i = 0; i < sm.Length; i++)
                snap.Samples.Add(new SamplePoint
                {
                    HoleId = "TC" + (i + 1), Mileage = sm[i],
                    AutoElevation = true, Grade = sg[i], Lithology = "刻槽样"
                });

            double ex = 1420.0 / 500.0;           // 与渲染脚本的绘图区宽度一致
            double sym = 34.0 / ex;               // 预览窗口径：期望 34 像素
            var ctx = new GeologyPlotContext
            {
                SMin = 0, SMax = 500, MinE = 400, MaxE = 680,
                SymbolMeters = sym, Spine = spine, SectionLength = spine.TotalLength,
                LegendPosition = GeologyLegendPosition.TopRight,
                TerrainOverride = terrain,
                DetailedBorehole = detailed
            };
            var plot = GeologyPlot.Build(snap, ctx);

            var sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append("  \"window\": {").Append(KV("sMin", 0, true)).Append(KV("sMax", 500))
              .Append(KV("minE", 400)).Append(KV("maxE", 680))
              .Append(KV("symbolMeters", sym)).Append(KV("symbolPixels", 34, false, true)).Append("},\n");
            sb.Append("  \"terrain\": [");
            for (int i = 0; i < terrain.Count; i++)
            {
                if (i > 0) sb.Append(",");
                sb.Append("{").Append(KV("s", terrain[i].Mileage, true))
                  .Append(KV("e", terrain[i].Elevation, false, true)).Append("}");
            }
            sb.Append("],\n");

            sb.Append("  \"lines\": [\n");
            for (int i = 0; i < plot.Lines.Count; i++)
            {
                var l = plot.Lines[i];
                sb.Append("    {").Append(KV("s1", l.S1, true)).Append(KV("e1", l.E1))
                  .Append(KV("s2", l.S2)).Append(KV("e2", l.E2))
                  .Append(KV("ci", l.ColorIndex)).Append(KV("w", l.Weight))
                  .Append(KV("dashed", l.Dashed ? 1 : 0)).Append(KV("layer", l.Layer))
                  .Append(KV("layerName", l.LayerName ?? ""))
                  .Append(KV("hidden", l.Hidden ? 1 : 0))
                  .Append(KV("useFig", l.UseFigOffset ? 1 : 0))
                  .Append(KV("fdx1", l.FigDx1)).Append(KV("fdy1", l.FigDy1))
                  .Append(KV("fdx2", l.FigDx2)).Append(KV("fdy2", l.FigDy2))
                  .Append(KV("tag", l.Tag, false, true)).Append("}")
                  .Append(i + 1 < plot.Lines.Count ? ",\n" : "\n");
            }
            sb.Append("  ],\n");

            sb.Append("  \"dots\": [\n");
            for (int i = 0; i < plot.Dots.Count; i++)
            {
                var d = plot.Dots[i];
                sb.Append("    {").Append(KV("s", d.S, true)).Append(KV("e", d.E))
                  .Append(KV("ci", d.ColorIndex)).Append(KV("r", d.Radius))
                  .Append(KV("layer", d.Layer)).Append(KV("layerName", d.LayerName ?? ""))
                  .Append(KV("tag", d.Tag, false, true)).Append("}")
                  .Append(i + 1 < plot.Dots.Count ? ",\n" : "\n");
            }
            sb.Append("  ],\n");

            sb.Append("  \"labels\": [\n");
            for (int i = 0; i < plot.Labels.Count; i++)
            {
                var l = plot.Labels[i];
                sb.Append("    {").Append(KV("s", l.S, true)).Append(KV("e", l.E))
                  .Append(KV("text", l.Text)).Append(KV("ci", l.ColorIndex))
                  .Append(KV("layer", l.Layer)).Append(KV("size", l.Size))
                  .Append(KV("dx", l.Dx)).Append(KV("dy", l.Dy))
                  .Append(KV("layerName", l.LayerName ?? "")).Append(KV("absHeight", l.AbsHeight))
                  .Append(KV("hAlign", l.HAlign)).Append(KV("vCenter", l.VCenter ? 1 : 0))
                  .Append(KV("hidden", l.Hidden ? 1 : 0))
                  .Append(KV("useFig", l.UseFigOffset ? 1 : 0))
                  .Append(KV("fdx", l.FigDx)).Append(KV("fdy", l.FigDy))
                  .Append(KV("tag", l.Tag, false, true)).Append("}")
                  .Append(i + 1 < plot.Labels.Count ? ",\n" : "\n");
            }
            sb.Append("  ],\n");

            sb.Append("  \"legend\": [");
            for (int i = 0; i < plot.Legend.Count; i++)
            {
                var it = plot.Legend[i];
                if (i > 0) sb.Append(",");
                sb.Append("{").Append(KV("code", it.Code, true))
                  .Append(KV("name", it.Name)).Append(KV("ci", it.ColorIndex, false, true)).Append("}");
            }
            sb.Append("],\n");
            sb.Append("  \"warnings\": [");
            for (int i = 0; i < plot.Warnings.Count; i++)
                sb.Append(i > 0 ? "," : "").Append(JS(plot.Warnings[i]));
            sb.Append("],\n");
            sb.Append("  \"summary\": ").Append(JS(plot.Summary())).Append(",\n");
            sb.Append("  \"mode\": ").Append(JS(detailed
                ? "详细版（孔深刻度数字 + 分层代号/品位）"
                : "简版（默认 · 孔号 + 分层节点深度/高程）")).Append(",\n");
            sb.Append("  \"stats\": {").Append(KV("attitudes", plot.AttitudeCount, true))
              .Append(KV("boreholes", plot.BoreholeCount)).Append(KV("intervals", plot.IntervalCount))
              .Append(KV("samples", plot.SampleCount)).Append(KV("boundaries", plot.BoundaryCount))
              .Append(KV("lines", plot.Lines.Count)).Append(KV("dots", plot.Dots.Count))
              .Append(KV("labels", plot.Labels.Count, false, true)).Append("}\n");
            sb.Append("}\n");

            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            Console.WriteLine("地质案例指令已导出: " + path);
            Console.WriteLine(plot.Summary());
            if (plot.Warnings.Count > 0)
                foreach (var w in plot.Warnings) Console.WriteLine("  WARN " + w);
            return 0;
        }

        private static AttitudeRecord Att(string id, double s, double dipAz, double trueDip, string lith)
        {
            return new AttitudeRecord
            {
                Id = id, Mileage = s, AutoElevation = true,
                DipAzimuth = dipAz, TrueDip = trueDip, Lithology = lith
            };
        }

        private static Borehole Hole(string id, double s, double depth, double az, double inc)
        {
            return new Borehole
            {
                HoleId = id, CollarMileage = s, AutoCollarElevation = true,
                TotalDepth = depth, CollarAzimuth = az, CollarInclination = inc
            };
        }

        private static void AddIv(Borehole bh, double from, double to,
            string code, string name, double? grade)
        {
            bh.Intervals.Add(new LithologyInterval
            {
                FromDepth = from, ToDepth = to, Code = code, Name = name, Grade = grade
            });
        }

        private static string KV(string key, double v, bool first = false, bool last = false)
        {
            return (first ? "" : ", ") + "\"" + key + "\":" + N(v) + (last ? "" : "");
        }

        private static string KV(string key, string v, bool first = false, bool last = false)
        {
            return (first ? "" : ", ") + "\"" + key + "\":" + JS(v);
        }

        private static string N(double v)
        {
            return v.ToString("F6", CultureInfo.InvariantCulture);
        }

        private static string JS(string s)
        {
            s = s ?? "";
            var sb = new StringBuilder("\"");
            foreach (char c in s)
            {
                if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                else if (c == '\r') sb.Append("\\r");
                else if (c == '\n') sb.Append("\\n");
                else sb.Append(c);
            }
            return sb.Append('"').ToString();
        }
    }
}
