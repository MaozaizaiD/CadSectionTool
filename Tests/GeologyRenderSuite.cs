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
    /// V3.28.1 · 多案例实测渲染套件（出图视觉质检用）。
    ///
    /// 与 GeologyRenderCase 一样，全部通过产品唯一真源 GeologyPlot.Build 编译绘制指令，
    /// 不含任何屏幕像素几何；再由 render_geology_case.py 按 PreviewForm 同源坐标映射出 PNG。
    ///
    /// 目的：逐功能域、多组密度/边界数据、简版+详细版各出一张图，
    /// 用量化 QC + 人工目视定位「哪个环节出问题、出图效果要改进」。
    ///
    /// 数据全部为本地构造的确定性输入，不读取任何业务/项目资料。
    /// </summary>
    public static class GeologyRenderSuite
    {
        private sealed class CaseDef
        {
            public string Name;
            public string Domain;
            public string Note;
            public double SMin = 0, SMax = 500, MinE = 400, MaxE = 680;
            public List<TerrainNode> Terrain = new List<TerrainNode>();
            public List<AttitudeRecord> Attitudes = new List<AttitudeRecord>();
            public List<Borehole> Boreholes = new List<Borehole>();
            public List<SamplePoint> Samples = new List<SamplePoint>();
            public bool ShowAttitudes = true, ShowBoreholes = true, ShowStrata = true, ShowSamples = true;
            public GeologyLegendPosition Legend = GeologyLegendPosition.TopRight;
            public int MaxDepthTickLabels = 6;
            public string Version = "3.28.2";
        }

        private static List<TerrainNode> BaseTerrain()
        {
            return new List<TerrainNode>
            {
                new TerrainNode(0, 545), new TerrainNode(45, 560), new TerrainNode(90, 588),
                new TerrainNode(140, 604), new TerrainNode(190, 596), new TerrainNode(235, 578),
                new TerrainNode(280, 600), new TerrainNode(325, 622), new TerrainNode(370, 610),
                new TerrainNode(415, 592), new TerrainNode(460, 566), new TerrainNode(500, 552)
            };
        }

        private static AttitudeRecord Att(string id, double s, double dipAz, double dip, string lith)
        {
            return new AttitudeRecord
            {
                Id = id, Mileage = s, AutoElevation = true,
                DipAzimuth = dipAz, TrueDip = dip, Lithology = lith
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

        private static void Iv(Borehole bh, double from, double to,
            string code, string name, double? grade)
        {
            bh.Intervals.Add(new LithologyInterval
            {
                FromDepth = from, ToDepth = to, Code = code, Name = name, Grade = grade
            });
        }

        private static SamplePoint Sample(string id, double s, double? grade)
        {
            return new SamplePoint
            {
                HoleId = id, Mileage = s, AutoElevation = true,
                Grade = grade, Lithology = "刻槽样"
            };
        }

        private static Borehole StandardHole(string id, double s, double depth)
        {
            var bh = Hole(id, s, depth, 90, 90);
            double[] cuts = { 0, 25, 90, 140, depth };
            string[] codes = { "Q", "D2l", "D3m", "S" };
            string[] names = { "第四系", "灰岩", "白云岩", "板岩" };
            for (int i = 0; i < 4 && cuts[i] < depth - 1e-9; i++)
            {
                double to = Math.Min(cuts[i + 1], depth);
                Iv(bh, cuts[i], to, codes[i], names[i], i == 2 ? (double?)0.85 : null);
            }
            return bh;
        }

        private static List<CaseDef> BuildDefs()
        {
            var defs = new List<CaseDef>();

            // 1) 综合基线：与既有 V3.28.0 案例同源，作为改进前后对照
            var baseline = new CaseDef
            {
                Name = "baseline", Domain = "综合基线", Note = "3 孔 / 4 产状 / 8 样品 / 起伏地形",
                Terrain = BaseTerrain()
            };
            baseline.Attitudes.Add(Att("DZ1", 80, 110, 40, "D2l"));
            baseline.Attitudes.Add(Att("DZ2", 210, 100, 30, "D2l"));
            baseline.Attitudes.Add(Att("DZ3", 340, 260, 55, "γ5"));
            baseline.Attitudes.Add(Att("DZ4", 455, 90, 90, "F"));
            var z1 = Hole("ZK1", 120, 150, 90, 90);
            Iv(z1, 0, 25, "Q", "第四系", null); Iv(z1, 25, 90, "D2l", "灰岩", null);
            Iv(z1, 90, 140, "D3m", "白云岩", 0.85); Iv(z1, 140, 150, "S", "板岩", null);
            var z2 = Hole("ZK2", 280, 180, 110, 70);
            Iv(z2, 0, 30, "Q", "第四系", null); Iv(z2, 30, 110, "D2l", "灰岩", null);
            Iv(z2, 110, 165, "D3m", "白云岩", 1.62); Iv(z2, 165, 180, "γ5", "花岗岩", null);
            var z3 = Hole("ZK3", 410, 120, 90, 90);
            Iv(z3, 0, 20, "Q", "第四系", null); Iv(z3, 20, 85, "γ5", "花岗岩", null);
            Iv(z3, 85, 120, "F", "断层破碎带", null);
            baseline.Boreholes.Add(z1); baseline.Boreholes.Add(z2); baseline.Boreholes.Add(z3);
            double[] sm = { 60, 120, 170, 230, 280, 330, 390, 450 };
            double?[] sg = { 0.12, 0.45, 0.88, 1.35, 2.10, 1.70, 0.95, 0.30 };
            for (int i = 0; i < sm.Length; i++) baseline.Samples.Add(Sample("TC" + (i + 1), sm[i], sg[i]));
            defs.Add(baseline);

            // 2) 产状基础：只有 4 个产状，检验符号本体与视倾角标签
            var att = new CaseDef
            {
                Name = "attitudes_basic", Domain = "产状符号", Note = "4 产状 / 无钻孔 / 无样品",
                Terrain = BaseTerrain(), ShowBoreholes = false, ShowSamples = false,
                ShowStrata = false
            };
            att.Attitudes.Add(Att("DZ1", 80, 110, 40, "D2l"));
            att.Attitudes.Add(Att("DZ2", 210, 100, 30, "D2l"));
            att.Attitudes.Add(Att("DZ3", 340, 260, 55, "γ5"));
            att.Attitudes.Add(Att("DZ4", 455, 90, 90, "F"));
            defs.Add(att);

            // 3) 产状密集：12 个产状，专测长中文标签的水平压盖
            var attDense = new CaseDef
            {
                Name = "attitudes_dense", Domain = "产状符号", Note = "12 产状密集 / 长标签压盖压力",
                Terrain = BaseTerrain(), ShowBoreholes = false, ShowSamples = false,
                ShowStrata = false
            };
            for (int i = 0; i < 12; i++)
                attDense.Attitudes.Add(Att("DZ" + (i + 1), 35 + i * 38, 90 + i * 12, 20 + i * 5,
                    i % 3 == 0 ? "D2l" : (i % 3 == 1 ? "γ5" : "F")));
            defs.Add(attDense);

            // 4) 直立层 / 反向倾向：检验 ⊥ 与左右箭头
            var attVert = new CaseDef
            {
                Name = "attitudes_vertical", Domain = "产状符号", Note = "直立层 90° + 左右双向倾向",
                Terrain = BaseTerrain(), ShowBoreholes = false, ShowSamples = false,
                ShowStrata = false
            };
            attVert.Attitudes.Add(Att("DZ-V1", 100, 90, 90, "S"));
            attVert.Attitudes.Add(Att("DZ-L", 220, 270, 45, "D2l"));
            attVert.Attitudes.Add(Att("DZ-R", 340, 90, 45, "D3m"));
            attVert.Attitudes.Add(Att("DZ-V2", 440, 90, 90, "F"));
            defs.Add(attVert);

            // 5) 单孔直孔：钻孔柱状最干净的表达
            var bh1 = new CaseDef
            {
                Name = "borehole_single", Domain = "钻孔柱状", Note = "单直孔 / 4 分层",
                Terrain = BaseTerrain(), ShowAttitudes = false, ShowSamples = false,
                ShowStrata = false
            };
            bh1.Boreholes.Add(StandardHole("ZK1", 250, 150));
            defs.Add(bh1);

            // 6) 三斜孔：检验斜孔投影与分层色带法向
            var bhInc = new CaseDef
            {
                Name = "borehole_inclined", Domain = "钻孔柱状", Note = "3 斜孔 (60°/70°/110°)",
                Terrain = BaseTerrain(), ShowAttitudes = false, ShowSamples = false,
                ShowStrata = false, MinE = 380
            };
            bhInc.Boreholes.Add(StandardHole("ZK-A", 110, 170));
            bhInc.Boreholes[0].CollarAzimuth = 60; bhInc.Boreholes[0].CollarInclination = 65;
            bhInc.Boreholes.Add(StandardHole("ZK-B", 260, 190));
            bhInc.Boreholes[1].CollarAzimuth = 110; bhInc.Boreholes[1].CollarInclination = 70;
            bhInc.Boreholes.Add(StandardHole("ZK-C", 410, 140));
            bhInc.Boreholes[2].CollarAzimuth = 75; bhInc.Boreholes[2].CollarInclination = 60;
            defs.Add(bhInc);

            // 7) 深孔：孔深刻度密集，检验限流与刻度标签
            var bhDeep = new CaseDef
            {
                Name = "borehole_deep", Domain = "钻孔柱状", Note = "420m 深孔 / 刻度限流",
                Terrain = BaseTerrain(), ShowAttitudes = false, ShowSamples = false,
                ShowStrata = false, MinE = 100, MaxE = 680, MaxDepthTickLabels = 6
            };
            bhDeep.Boreholes.Add(StandardHole("ZK-DEEP", 250, 420));
            defs.Add(bhDeep);

            // 8) 薄分层：12 段，每层层厚/节点/代号标签高度密集
            var thin = new CaseDef
            {
                Name = "strata_thin", Domain = "分层与层厚标注", Note = "12 段薄分层 / 标签密度压力",
                Terrain = BaseTerrain(), ShowAttitudes = false, ShowSamples = false,
                ShowStrata = false, MinE = 420
            };
            var t = Hole("ZK-THIN", 250, 120, 90, 90);
            string[] tc = { "Q", "D2l", "D3m", "S", "γ5", "F", "D2l", "D3m", "S", "γ5", "F", "Q" };
            string[] tn = { "第四系", "灰岩", "白云岩", "板岩", "花岗岩", "断层带", "灰岩",
                            "白云岩", "板岩", "花岗岩", "断层带", "第四系" };
            for (int i = 0; i < 12; i++) Iv(t, i * 10, (i + 1) * 10, tc[i], tn[i], i % 4 == 2 ? (double?)1.25 : null);
            thin.Boreholes.Add(t);
            defs.Add(thin);

            // 9) 样品基础：品位梯度 + 分段色带
            var smp = new CaseDef
            {
                Name = "samples_basic", Domain = "样品与品位", Note = "8 样品 / 低→高→低品位",
                Terrain = BaseTerrain(), ShowAttitudes = false, ShowBoreholes = false,
                ShowStrata = false
            };
            double[] sm2 = { 60, 120, 170, 230, 280, 330, 390, 450 };
            double?[] sg2 = { 0.12, 0.45, 0.88, 1.35, 2.10, 1.70, 0.95, 0.30 };
            for (int i = 0; i < sm2.Length; i++) smp.Samples.Add(Sample("TC" + (i + 1), sm2[i], sg2[i]));
            defs.Add(smp);

            // 10) 样品密集：20 件，专测样品标签压盖
            var smpDense = new CaseDef
            {
                Name = "samples_dense", Domain = "样品与品位", Note = "20 样品密集 / 标签压盖压力",
                Terrain = BaseTerrain(), ShowAttitudes = false, ShowBoreholes = false,
                ShowStrata = false
            };
            for (int i = 0; i < 20; i++)
                smpDense.Samples.Add(Sample("TC" + (i + 1), 25 + i * 24,
                    Math.Round(0.1 + 1.8 * Math.Sin(i * 0.6) * Math.Sin(i * 0.6), 2)));
            defs.Add(smpDense);

            // 11) 外推界线 + 多种岩性：检验虚线与图例项数
            var bnd = new CaseDef
            {
                Name = "boundary_heavy", Domain = "外推界线与图例", Note = "8 岩性 / 外推虚线最多",
                Terrain = BaseTerrain(), ShowAttitudes = false, ShowSamples = false
            };
            string[] bc = { "Q", "D2l", "D3m", "S", "γ5", "F", "Pt", "∈" };
            string[] bn = { "第四系", "灰岩", "白云岩", "板岩", "花岗岩", "断层带", "Pt", "寒武系" };
            var b1 = Hole("ZK-B1", 160, 160, 90, 90);
            for (int i = 0; i < 8; i++) Iv(b1, i * 20, (i + 1) * 20, bc[i], bn[i], null);
            var b2 = Hole("ZK-B2", 360, 160, 90, 90);
            for (int i = 0; i < 8; i++) Iv(b2, i * 20, (i + 1) * 20, bc[i], bn[i], null);
            bnd.Boreholes.Add(b1); bnd.Boreholes.Add(b2);
            defs.Add(bnd);

            // 12) 图例位置：左上 / 无图例
            var lgLeft = new CaseDef
            {
                Name = "legend_topleft", Domain = "图例位置", Note = "图例置左上 / 检验压图名",
                Terrain = BaseTerrain(), ShowAttitudes = false, ShowSamples = false,
                ShowStrata = false, Legend = GeologyLegendPosition.TopLeft
            };
            lgLeft.Boreholes.Add(StandardHole("ZK-L", 250, 150));
            defs.Add(lgLeft);

            var lgNone = new CaseDef
            {
                Name = "legend_none", Domain = "图例位置", Note = "关闭图例",
                Terrain = BaseTerrain(), ShowAttitudes = false, ShowSamples = false,
                ShowStrata = false, Legend = GeologyLegendPosition.None
            };
            lgNone.Boreholes.Add(StandardHole("ZK-N", 250, 150));
            defs.Add(lgNone);

            // 13) 平坦地形：所有吸附点同高，检验重合标签
            var flat = new CaseDef
            {
                Name = "terrain_flat", Domain = "地形与高程吸附", Note = "平坦地形 580m / 吸附点同高",
                ShowAttitudes = true, ShowBoreholes = true, ShowSamples = true, ShowStrata = false
            };
            flat.Terrain.Add(new TerrainNode(0, 580)); flat.Terrain.Add(new TerrainNode(500, 580));
            flat.Attitudes.Add(Att("DZ1", 120, 110, 40, "D2l"));
            flat.Attitudes.Add(Att("DZ2", 300, 100, 30, "D3m"));
            flat.Boreholes.Add(StandardHole("ZK-F1", 200, 120));
            flat.Boreholes.Add(StandardHole("ZK-F2", 360, 120));
            for (int i = 0; i < 6; i++) flat.Samples.Add(Sample("TC" + (i + 1), 60 + i * 78, 0.5 + i * 0.2));
            defs.Add(flat);

            // 14) 陡坎地形：10m 内落差 60m，检验吸附边界
            var cliff = new CaseDef
            {
                Name = "terrain_cliff", Domain = "地形与高程吸附", Note = "陡坎 / 短距大落差吸附",
                ShowAttitudes = false, ShowBoreholes = true, ShowSamples = true, ShowStrata = false,
                MinE = 420, MaxE = 700
            };
            cliff.Terrain.Add(new TerrainNode(0, 540));
            cliff.Terrain.Add(new TerrainNode(200, 545));
            cliff.Terrain.Add(new TerrainNode(210, 610));
            cliff.Terrain.Add(new TerrainNode(350, 615));
            cliff.Terrain.Add(new TerrainNode(360, 555));
            cliff.Terrain.Add(new TerrainNode(500, 550));
            cliff.Boreholes.Add(StandardHole("ZK-C1", 205, 120));
            cliff.Boreholes.Add(StandardHole("ZK-C2", 355, 120));
            cliff.Samples.Add(Sample("TC1", 208, 0.8));
            cliff.Samples.Add(Sample("TC2", 358, 1.2));
            defs.Add(cliff);

            // 15) 窗口外对象：检验 warnings 与出框
            var outside = new CaseDef
            {
                Name = "window_outside", Domain = "边界与告警", Note = "含窗口外产状/样品 / 告警",
                Terrain = BaseTerrain(), ShowBoreholes = false, ShowStrata = false
            };
            var outAtt = Att("DZ-OUT", 560, 110, 40, "D2l");
            outAtt.AutoElevation = false; outAtt.Elevation = 760;
            outside.Attitudes.Add(outAtt);
            outside.Attitudes.Add(Att("DZ-IN", 200, 110, 40, "D2l"));
            var outSm = Sample("TC-OUT", -30, 1.2);
            outSm.AutoElevation = false; outSm.Elevation = 380;
            outside.Samples.Add(outSm);
            outside.Samples.Add(Sample("TC-IN", 300, 0.6));
            defs.Add(outside);

            // 16) 空内容：全关，检验不崩且不出脏图元
            var empty = new CaseDef
            {
                Name = "empty_content", Domain = "边界与告警", Note = "四开关全关 / 空图",
                Terrain = BaseTerrain(), ShowAttitudes = false, ShowBoreholes = false,
                ShowStrata = false, ShowSamples = false
            };
            defs.Add(empty);

            // 17) 综合压力：全开 + 高密度，最能暴露标签压盖
            var stress = new CaseDef
            {
                Name = "stress_all", Domain = "综合压力", Note = "6 孔 / 10 产状 / 12 样品 / 全开",
                Terrain = BaseTerrain(), MinE = 360, MaxE = 680, MaxDepthTickLabels = 4
            };
            for (int i = 0; i < 6; i++)
                stress.Boreholes.Add(StandardHole("ZK" + (i + 1), 55 + i * 78, 110 + i * 12));
            for (int i = 0; i < 10; i++)
                stress.Attitudes.Add(Att("DZ" + (i + 1), 40 + i * 47, 90 + i * 9, 25 + i * 4,
                    i % 2 == 0 ? "D2l" : "γ5"));
            for (int i = 0; i < 12; i++)
                stress.Samples.Add(Sample("TC" + (i + 1), 30 + i * 40,
                    Math.Round(0.2 + 1.6 * Math.Abs(Math.Sin(i * 0.8)), 2)));
            defs.Add(stress);

            return defs;
        }

        /// <summary>
        /// V3.28.2 · A 方案「坐标垂足投影」独立出图实测。
        /// 构造两孔：ZK-FP 显式里程 30（故意错误）+ 世界坐标 (180,50) + 垂足投影开，
        /// 产品应把孔口重算到垂足里程 180；ZK-OLD 无坐标、显式里程 320 走老口径。
        /// 导出到独立目录，不并入 36 案例门禁，避免改动 26/10 基线。
        /// </summary>
        public static int WriteFootprintCase(string dir)
        {
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            var def = new CaseDef
            {
                Name = "footprint_projection", Domain = "A方案垂足投影",
                Note = "带坐标偏离孔走垂足投影 vs 无坐标孔走显式里程",
                Terrain = BaseTerrain(), Version = "3.28.2"
            };

            var fp = new Borehole
            {
                HoleId = "ZK-FP", CollarMileage = 30, HasWorldXY = true,
                FootprintProjection = true, CollarX = 180, CollarY = 50,
                TotalDepth = 120, CollarAzimuth = 90, CollarInclination = 90,
                AutoCollarElevation = true
            };
            Iv(fp, 0, 40, "Q", "第四系", null);
            Iv(fp, 40, 120, "D2l", "灰岩", 0.85);

            var old = Hole("ZK-OLD", 320, 100, 90, 90);
            Iv(old, 0, 50, "Q", "第四系", null);
            Iv(old, 50, 100, "D3m", "白云岩", null);

            def.Boreholes.Add(fp);
            def.Boreholes.Add(old);

            try
            {
                Emit(def, false, Path.Combine(dir, "footprint_projection_simple.json"));
                Emit(def, true, Path.Combine(dir, "footprint_projection_detailed.json"));
                Console.WriteLine("FOOTPRINT_JSON=2 FAILED=0 DIR=" + dir);
                return 0;
            }
            catch (Exception ex)
            {
                Console.WriteLine("FOOTPRINT_FAILED " + ex.GetType().Name + ": " + ex.Message);
                return 1;
            }
        }

        public static int WriteSuite(string dir)
        {
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            var defs = BuildDefs();
            var manifest = new StringBuilder();
            manifest.Append("{\n  \"version\": \"3.28.2\",\n  \"cases\": [\n");
            int total = 0, failed = 0;

            foreach (var def in defs)
            {
                foreach (bool detailed in new[] { false, true })
                {
                    string caseName = def.Name + (detailed ? "_detailed" : "_simple");
                    string jsonPath = Path.Combine(dir, caseName + ".json");
                    try
                    {
                        Emit(def, detailed, jsonPath);
                        if (total > 0) manifest.Append(",\n");
                        manifest.Append("    {").Append(S("name", caseName, true))
                            .Append(S("domain", def.Domain)).Append(S("note", def.Note))
                            .Append(S("mode", detailed ? "详细版" : "简版"))
                            .Append(S("file", caseName + ".json", false, true)).Append("}");
                        total++;
                    }
                    catch (Exception ex)
                    {
                        failed++;
                        Console.WriteLine("CASE_FAILED " + caseName + " -> " + ex.GetType().Name + ": " + ex.Message);
                    }
                }
            }
            manifest.Append("\n  ],\n  \"total\": ").Append(total).Append(",\n  \"failed\": ").Append(failed).Append("\n}\n");
            File.WriteAllText(Path.Combine(dir, "suite_manifest.json"), manifest.ToString(), new UTF8Encoding(false));
            Console.WriteLine("SUITE_JSON=" + total + " FAILED=" + failed + " DIR=" + dir);
            return failed == 0 ? 0 : 1;
        }

        private static void Emit(CaseDef def, bool detailed, string path)
        {
            var verts = new List<Point3d> { new Point3d(0, 0, 0), new Point3d(500, 0, 0) };
            var spine = new ProfileSpine(verts);
            var snap = new GeologySnapshot
            {
                SectionAzimuth = 90,
                ShowAttitudes = def.ShowAttitudes, ShowBoreholes = def.ShowBoreholes,
                ShowStrata = def.ShowStrata, ShowSamples = def.ShowSamples,
                OffsetTolerance = 5,
                StrataDipAzimuth = 110, StrataTrueDip = 35,
                SymbolPixels = 34, LegendPosition = def.Legend,
                Terrain = new List<TerrainNode>(def.Terrain),
                Attitudes = def.Attitudes, Boreholes = def.Boreholes, Samples = def.Samples
            };

            double ex = 1420.0 / (def.SMax - def.SMin);
            double sym = 34.0 / ex;
            var ctx = new GeologyPlotContext
            {
                SMin = def.SMin, SMax = def.SMax, MinE = def.MinE, MaxE = def.MaxE,
                SymbolMeters = sym, Spine = spine, SectionLength = spine.TotalLength,
                LegendPosition = def.Legend, TerrainOverride = def.Terrain,
                DetailedBorehole = detailed, MaxDepthTickLabels = def.MaxDepthTickLabels
            };
            var plot = GeologyPlot.Build(snap, ctx);
            string caseName = def.Name + (detailed ? "_detailed" : "_simple");

            var sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append("  \"version\": ").Append(JS(def.Version)).Append(",\n");
            sb.Append("  \"caseName\": ").Append(JS(caseName)).Append(",\n");
            sb.Append("  \"domain\": ").Append(JS(def.Domain)).Append(",\n");
            sb.Append("  \"note\": ").Append(JS(def.Note)).Append(",\n");
            sb.Append("  \"window\": {").Append(KV("sMin", def.SMin, true)).Append(KV("sMax", def.SMax))
              .Append(KV("minE", def.MinE)).Append(KV("maxE", def.MaxE))
              .Append(KV("symbolMeters", sym)).Append(KV("symbolPixels", 34, false, true)).Append("},\n");
            sb.Append("  \"legendPos\": ").Append((int)def.Legend).Append(",\n");

            sb.Append("  \"terrain\": [");
            for (int i = 0; i < def.Terrain.Count; i++)
            {
                if (i > 0) sb.Append(",");
                sb.Append("{").Append(KV("s", def.Terrain[i].Mileage, true))
                  .Append(KV("e", def.Terrain[i].Elevation, false, true)).Append("}");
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
                  .Append(KV("layer", d.Layer))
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
            sb.Append("  \"mode\": ").Append(JS(detailed ? "详细版（孔深刻度数字 + 分层代号/品位）"
                : "简版（默认 · 孔号 + 分层节点深度/高程）")).Append(",\n");
            sb.Append("  \"stats\": {").Append(KV("attitudes", plot.AttitudeCount, true))
              .Append(KV("boreholes", plot.BoreholeCount)).Append(KV("intervals", plot.IntervalCount))
              .Append(KV("samples", plot.SampleCount)).Append(KV("boundaries", plot.BoundaryCount))
              .Append(KV("lines", plot.Lines.Count)).Append(KV("dots", plot.Dots.Count))
              .Append(KV("labels", plot.Labels.Count, false, true)).Append("}\n");
            sb.Append("}\n");

            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        }

        private static string KV(string key, double v, bool first = false, bool last = false)
        {
            return (first ? "" : ", ") + "\"" + key + "\":" + N(v);
        }

        private static string KV(string key, string v, bool first = false, bool last = false)
        {
            return (first ? "" : ", ") + "\"" + key + "\":" + JS(v);
        }

        private static string S(string key, string v, bool first = false, bool last = false)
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
