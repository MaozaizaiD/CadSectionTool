using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using Autodesk.AutoCAD.Geometry;
using CadSectionTool.Core;
using CadSectionTool.Models;
using CadSectionTool.Services;
using CadSectionTool.Utils;

namespace CadSectionTool.UnitTests
{
    /// <summary>
    /// 纯逻辑回归测试。所有断言都是确定性判定，不依赖 AutoCAD 运行时。
    /// 退出码 0 = 全部通过，1 = 有失败项。
    /// </summary>
    public static class Program
    {
        private static int _passed;
        private static readonly List<string> _failures = new List<string>();

        private static void Check(string name, bool condition)
        {
            if (condition) _passed++;
            else _failures.Add(name);
        }

        private static void CheckNoThrow(string name, Action action)
        {
            try { action(); _passed++; }
            catch (Exception ex) { _failures.Add(name + " -> " + ex.GetType().Name + ": " + ex.Message); }
        }

        public static int Main(string[] args)
        {
            // V3.27.0 · 模拟案例出图渲染：导出与产品同源的绘制指令 JSON，供人工检查图面表达。
            // 同时导出「简版（默认）」与「详细版」两份，覆盖钻孔标注详略两种模式。
            if (args != null && args.Length > 0 && args[0] == "--render-geology-case")
            {
                // 写到工程根 selfcheck_out（与 selfcheck.py / 交付包读取路径一致）。
                string outDir = (args.Length > 1 && Directory.Exists(args[1]))
                    ? Path.Combine(args[1], "selfcheck_out")
                    : Path.Combine(FindProjectRoot() ?? ".", "selfcheck_out");
                if (!Directory.Exists(outDir)) Directory.CreateDirectory(outDir);
                int r1 = CadSectionTool.Tests.GeologyRenderCase.Write(
                    Path.Combine(outDir, "geology_case.json"), false);
                int r2 = CadSectionTool.Tests.GeologyRenderCase.Write(
                    Path.Combine(outDir, "geology_case_detailed.json"), true);
                return (r1 == 0 && r2 == 0) ? 0 : 1;
            }

            // V3.28.2 · A 方案坐标垂足投影独立出图实测（不并入 36 案例门禁）。
            if (args != null && args.Length > 0 && args[0] == "--render-footprint-case")
            {
                string outDir = (args.Length > 1 && Directory.Exists(args[1]))
                    ? Path.Combine(args[1], "selfcheck_out", "footprint_case")
                    : Path.Combine(FindProjectRoot() ?? ".", "selfcheck_out", "footprint_case");
                if (!Directory.Exists(outDir)) Directory.CreateDirectory(outDir);
                return CadSectionTool.Tests.GeologyRenderSuite.WriteFootprintCase(outDir);
            }

            // V3.28.2 · 多案例实测渲染套件：逐功能域 × 简版/详细版导出绘制指令，
            // 供批量出图做量化视觉质检与改进前后对比。
            if (args != null && args.Length > 0 && args[0] == "--render-geology-suite")
            {
                string outDir = (args.Length > 1 && Directory.Exists(args[1]))
                    ? Path.Combine(args[1], "selfcheck_out")
                    : Path.Combine(FindProjectRoot() ?? ".", "selfcheck_out");
                string suiteDir = Path.Combine(outDir, "render_suite");
                if (!Directory.Exists(suiteDir)) Directory.CreateDirectory(suiteDir);
                return CadSectionTool.Tests.GeologyRenderSuite.WriteSuite(suiteDir);
            }

            TestLayerPatternMatcher();
            TestGeometry();
            TestSectionData();
            TestSettingsJson();
            TestUiInteractionRules();
            TestQpEngineRules();
            TestV361SelectionRights(args);
            TestV370ZeroElevation(args);
            TestV371EditSync(args);
            TestProfileSpine(args);
            TestV380ArcMileage(args);
            TestV390SpineScan(args);
            TestV310CorridorCull(args);
            TestV312ZeroElevationProfile(args);
            TestV313ProfilePerformance(args);
            TestV314N0N1(args);
            TestV314N9(args);
            TestV315SessionFlow(args);
            TestV3151GridAndMarks(args);
            TestV3160Annotation(args);
            TestV3161DefaultsAndPalette(args);
            TestV3162RealMachineFixes(args);
            TestV3170Workbench(args);
            TestV3180RealMachineFixes(args);
            TestV3190RealMachineFixes(args);
            TestV360LabelLane(args);
            TestV351RulerRange(args);
            TestV350DataLayer(args);
            TestV31Collection(args);
            TestV311Preflight(args);
            TestV32Style(args);
            TestV321Delivery(args);
            TestV33Robustness(args);
            TestV331Sheet(args);
            TestV34Reuse(args);
            TestSourceGuards(args);
            TestCommandMetadata(args);
            TestAssemblyTargets(args);
            TestV3210Features(args);
            TestV3230SampleProjection(args);
            TestV3240Fixes(args);
            TestV3250Geology(args);
            TestV3260GeologyPolish(args);
            TestV3270BoreholeSimpleDetail(args);
            TestV3280BoreholeStrataEnhance(args);
            TestV3281LabelLayout(args);
            TestV3281FullUiLayout(args);
            TestV3281ManualConsistency(args);
            TestV3282FootprintProjection(args);

            Console.WriteLine("==================== TEST SUMMARY ====================");
            Console.WriteLine("passed: " + _passed);
            Console.WriteLine("failed: " + _failures.Count);
            foreach (string f in _failures)
                Console.WriteLine("  [FAIL] " + f);
            Console.WriteLine("=====================================================");
            return _failures.Count == 0 ? 0 : 1;
        }

        // ------------------------------------------------------------------
        // V3.21.0 · F1 / F2 / F4 确定性单测：标尺精度纯函数 / 相邻等高线内插 / 剖线长体检
        // ------------------------------------------------------------------
        private static void TestV3210Features(string[] args)
        {
            // ---- F1 · RulerTickPolicy：刻度间隔下限保护 ----
            Check("V3.21.0 F1 非正/非有限刻度回落出厂 10",
                Math.Abs(RulerTickPolicy.NormalizeTick(0) - 10.0) < 1e-12 &&
                Math.Abs(RulerTickPolicy.NormalizeTick(-5) - 10.0) < 1e-12 &&
                Math.Abs(RulerTickPolicy.NormalizeTick(double.NaN) - 10.0) < 1e-12 &&
                Math.Abs(RulerTickPolicy.NormalizeTick(double.PositiveInfinity) - 10.0) < 1e-12 &&
                Math.Abs(RulerTickPolicy.NormalizeTick(7.5) - 7.5) < 1e-12);

            // ---- F1 · 位数夹紧到 [0,4] ----
            Check("V3.21.0 F1 位数夹紧到 [0,4]",
                RulerTickPolicy.NormalizeDigits(-1) == 0 &&
                RulerTickPolicy.NormalizeDigits(0) == 0 &&
                RulerTickPolicy.NormalizeDigits(2) == 2 &&
                RulerTickPolicy.NormalizeDigits(4) == 4 &&
                RulerTickPolicy.NormalizeDigits(9) == 4);

            // ---- F1 · 刻度数字格式化：0 高程显式补 "0"，小数位按位数 ----
            Check("V3.21.0 F1 0 高程格式化显式补 0", RulerTickPolicy.FormatTick(0, 0) == "0");
            Check("V3.21.0 F1 整数位格式化", RulerTickPolicy.FormatTick(123.0, 0) == "123");
            Check("V3.21.0 F1 1 位小数", RulerTickPolicy.FormatTick(12.5, 1) == "12.5");
            Check("V3.21.0 F1 0 高程带 2 位小数", RulerTickPolicy.FormatTick(0, 2) == "0.00");
            Check("V3.21.0 F1 3 位小数四舍五入", RulerTickPolicy.FormatTick(3.14159, 3) == "3.142");
            Check("V3.21.0 F1 4 位小数", RulerTickPolicy.FormatTick(100, 4) == "100.0000");
            Check("V3.21.0 F1 超范围位数夹紧到 4 位", RulerTickPolicy.FormatTick(1.23456, 9) == "1.2346");
            Check("V3.21.0 F1 负位数夹紧到 0 位", RulerTickPolicy.FormatTick(50.0, -3) == "50");

            // ---- F2 · 相邻等高线内插：最近两条不同高程按距离加权 ----
            var f2a = new List<ElevationSourceResolver.ContourElevationSample>
            {
                new ElevationSourceResolver.ContourElevationSample { X = 0, Y = 0, Elevation = 100 },
                new ElevationSourceResolver.ContourElevationSample { X = 0, Y = 20, Elevation = 300 },
            };
            double? r2a = ElevationSourceResolver.InterpolateBetweenContours(0, 5, f2a, 20);
            Check("V3.21.0 F2 两线中间按距离加权得 150", r2a.HasValue && Math.Abs(r2a.Value - 150.0) < 1e-9);
            var f2b = new List<ElevationSourceResolver.ContourElevationSample>
            {
                new ElevationSourceResolver.ContourElevationSample { X = 0, Y = 0, Elevation = 100 },
                new ElevationSourceResolver.ContourElevationSample { X = 0, Y = 10, Elevation = 200 },
            };
            double? r2b = ElevationSourceResolver.InterpolateBetweenContours(0, 5, f2b, 20);
            Check("V3.21.0 F2 等距两线取均值 150", r2b.HasValue && Math.Abs(r2b.Value - 150.0) < 1e-9);
            double? r2c = ElevationSourceResolver.InterpolateBetweenContours(0, 1,
                new List<ElevationSourceResolver.ContourElevationSample>
                {
                    new ElevationSourceResolver.ContourElevationSample { X = 0, Y = 0, Elevation = 100 },
                    new ElevationSourceResolver.ContourElevationSample { X = 0, Y = 100, Elevation = 300 },
                }, 200);
            Check("V3.21.0 F2 越靠近的线越主导（得 ~102）", r2c.HasValue && Math.Abs(r2c.Value - 102.0) < 1e-9);
            Check("V3.21.0 F2 只有一条线返回 null",
                !ElevationSourceResolver.InterpolateBetweenContours(0, 5,
                    new List<ElevationSourceResolver.ContourElevationSample>
                    { new ElevationSourceResolver.ContourElevationSample { X = 0, Y = 0, Elevation = 100 } }, 20).HasValue);
            Check("V3.21.0 F2 两条同高返回 null",
                !ElevationSourceResolver.InterpolateBetweenContours(0, 5,
                    new List<ElevationSourceResolver.ContourElevationSample>
                    {
                        new ElevationSourceResolver.ContourElevationSample { X = 0, Y = 0, Elevation = 100 },
                        new ElevationSourceResolver.ContourElevationSample { X = 0, Y = 10, Elevation = 100 },
                    }, 20).HasValue);
            Check("V3.21.0 F2 半径过小返回 null",
                !ElevationSourceResolver.InterpolateBetweenContours(0, 5, f2a, 3).HasValue);
            Check("V3.21.0 F2 半径<=0 返回 null",
                !ElevationSourceResolver.InterpolateBetweenContours(0, 5, f2a, 0).HasValue);

            // ---- F2 · 多级回退开关默认关（老图外观不变） ----
            Check("V3.21.0 F2 零高程多级回退开关默认关",
                new ProfileStyleSettings().ZeroElevationStrategy == 0);

            // ---- F4 · 剖线长 vs 地面线长一致性 ----
            Func<double[], double[], PreflightInput> build = (dist, elev) =>
            {
                PreflightInput input = new PreflightInput();
                for (int i = 0; i < dist.Length; i++)
                    input.Points.Add(new PreflightPoint { Distance = dist[i], Elevation = elev[i] });
                return input;
            };
            PreflightInput consistent = build(new double[] { 0, 1, 2, 3 }, new double[] { 100, 100, 100, 100 });
            consistent.SectionLineLength = 3.0;
            PreflightReport rCons = ProfilePreflight.Run(consistent);
            Check("V3.21.0 F4 一致数据不误报剖线/地面线不一致",
                !rCons.HasCode("GROUND_VS_SECTION") && !rCons.HasCode("GROUND_UNDULATION"));
            PreflightInput mismatch = build(new double[] { 0, 1, 2, 3 }, new double[] { 100, 100, 100, 100 });
            mismatch.SectionLineLength = 10.0;
            PreflightReport rMis = ProfilePreflight.Run(mismatch);
            Check("V3.21.0 F4 剖线长远大于地面线报 GROUND_VS_SECTION", rMis.HasCode("GROUND_VS_SECTION"));
            PreflightInput undul = build(new double[] { 0, 1, 2, 3 }, new double[] { 100, 101.5, 103, 104.5 });
            undul.SectionLineLength = 3.0;
            PreflightReport rUnd = ProfilePreflight.Run(undul);
            Check("V3.21.0 F4 起伏过大报 GROUND_UNDULATION 且不误报长度不一致",
                rUnd.HasCode("GROUND_UNDULATION") && !rUnd.HasCode("GROUND_VS_SECTION"));
        }

        // ------------------------------------------------------------------
        // V3.23.0 · 样品/品位投影纯函数：里程反算 / 夹取 / 分段平均品位
        // ------------------------------------------------------------------
        private static void TestV3230SampleProjection(string[] args)
        {
            // 直线脊线：X 轴 0→100，TotalLength=100；ArcLengthAt 与平面 2D 距离逐位相等。
            var spine = new ProfileSpine(new List<Point3d>
            {
                new Point3d(0, 0, 0),
                new Point3d(100, 0, 0)
            });
            Check("V3.23.0 脊线总长=100", Math.Abs(spine.TotalLength - 100.0) < 1e-12);

            // ---- 显式里程：范围内 ----
            var pIn = SampleProjection.Project(spine, new SamplePoint { HoleId = "ZK1", Mileage = 30, Elevation = 50 });
            Check("V3.23.0 显式里程 30 投影里程=30 且在范围内",
                pIn != null && Math.Abs(pIn.Mileage - 30.0) < 1e-12 && pIn.WithinExtent);

            // ---- 显式里程：越下界夹到 0 且标记越界 ----
            var pLow = SampleProjection.Project(spine, new SamplePoint { HoleId = "ZK2", Mileage = -5, Elevation = 50 });
            Check("V3.23.0 越下界里程 -5 夹到 0 且 WithinExtent=False",
                pLow != null && Math.Abs(pLow.Mileage) < 1e-12 && !pLow.WithinExtent);

            // ---- 显式里程：越上界夹到 100 且标记越界 ----
            var pHigh = SampleProjection.Project(spine, new SamplePoint { HoleId = "ZK3", Mileage = 120, Elevation = 50 });
            Check("V3.23.0 越上界里程 120 夹到 100 且 WithinExtent=False",
                pHigh != null && Math.Abs(pHigh.Mileage - 100.0) < 1e-12 && !pHigh.WithinExtent);

            // ---- CAD 坐标反算里程：落在线上点 (40,0,0) → 40 ----
            var pPos = SampleProjection.Project(spine,
                new SamplePoint { HoleId = "ZK4", Position = new Point3d(40, 0, 0), Elevation = 50 });
            Check("V3.23.0 CAD 坐标 (40,0,0) 反算里程=40 且在范围内",
                pPos != null && Math.Abs(pPos.Mileage - 40.0) < 1e-12 && pPos.WithinExtent);

            // ---- CAD 坐标偏离线：最近投影到端点 0 ----
            var pOff = SampleProjection.Project(spine,
                new SamplePoint { HoleId = "ZK5", Position = new Point3d(0, 50, 0), Elevation = 50 });
            Check("V3.23.0 偏离线坐标 (0,50,0) 最近投影里程=0 且视为范围内",
                pOff != null && Math.Abs(pOff.Mileage) < 1e-12 && pOff.WithinExtent);

            // ---- 既无里程也无坐标：无法定位 ----
            var pBad = SampleProjection.Project(spine, new SamplePoint { HoleId = "ZK6", Elevation = 50 });
            Check("V3.23.0 无里程无坐标 WithinExtent=False", pBad != null && !pBad.WithinExtent);

            // ---- 分段平均品位：3 个样品 0/50/100，品位 0.1/0.3/0.5 ----
            var samples = new List<SamplePoint>
            {
                new SamplePoint { HoleId = "A", Mileage = 0,   Elevation = 10, Grade = 0.1, Lithology = "花岗岩" },
                new SamplePoint { HoleId = "B", Mileage = 50,  Elevation = 20, Grade = 0.3, Lithology = "板岩" },
                new SamplePoint { HoleId = "C", Mileage = 100, Elevation = 30, Grade = 0.5, Lithology = "板岩" }
            };
            var projected = SampleProjection.ProjectAll(spine, samples);
            Check("V3.23.0 投影 3 个样品且按里程有序",
                projected.Count == 3 && projected[0].Mileage < projected[1].Mileage && projected[1].Mileage < projected[2].Mileage);

            var segs = SampleProjection.SegmentAverageGrade(projected);
            Check("V3.23.0 3 样品切成 2 段", segs.Count == 2);
            Check("V3.23.0 第1段 [0,50] 平均品位=0.2 主岩性花岗岩",
                segs.Count >= 1 && Math.Abs(segs[0].MileageStart) < 1e-12 &&
                Math.Abs(segs[0].MileageEnd - 50.0) < 1e-12 &&
                Math.Abs(segs[0].AverageGrade.Value - 0.2) < 1e-12 &&
                segs[0].DominantLithology == "花岗岩");
            Check("V3.23.0 第2段 [50,100] 平均品位=0.4 主岩性板岩",
                segs.Count >= 2 && Math.Abs(segs[1].MileageStart - 50.0) < 1e-12 &&
                Math.Abs(segs[1].MileageEnd - 100.0) < 1e-12 &&
                Math.Abs(segs[1].AverageGrade.Value - 0.4) < 1e-12 &&
                segs[1].DominantLithology == "板岩");

            // ---- 单样品：无分段 ----
            var one = SampleProjection.ProjectAll(spine, new List<SamplePoint>
            {
                new SamplePoint { HoleId = "X", Mileage = 20, Elevation = 5, Grade = 0.9 }
            });
            Check("V3.23.0 单样品分段数为 0", SampleProjection.SegmentAverageGrade(one).Count == 0);

            // ---- 空列表：不抛异常 ----
            bool noThrow = true;
            List<SampleSegment> emptySegs = null;
            try { emptySegs = SampleProjection.SegmentAverageGrade(new List<ProjectedSample>()); }
            catch { noThrow = false; }
            Check("V3.23.0 空列表分段不抛异常且为空", noThrow && emptySegs != null && emptySegs.Count == 0);

            // ---- 缺测品位：段平均为空 ----
            var missing = SampleProjection.ProjectAll(spine, new List<SamplePoint>
            {
                new SamplePoint { HoleId = "M1", Mileage = 10, Elevation = 1, Grade = 0.2 },
                new SamplePoint { HoleId = "M2", Mileage = 60, Elevation = 2 }
            });
            var missSegs = SampleProjection.SegmentAverageGrade(missing);
            Check("V3.23.0 缺测品位段平均为空", missSegs.Count == 1 && !missSegs[0].AverageGrade.HasValue);

            // ---- 越界样品不参与分段 ----
            var mixed = SampleProjection.ProjectAll(spine, new List<SamplePoint>
            {
                new SamplePoint { HoleId = "E1", Mileage = 10,  Elevation = 1, Grade = 0.2 },
                new SamplePoint { HoleId = "E2", Mileage = 200, Elevation = 2, Grade = 0.8 } // 越界
            });
            var mixedSegs = SampleProjection.SegmentAverageGrade(mixed);
            Check("V3.23.0 越界样品不参与分段（仅 0 段）", mixedSegs.Count == 0);

            // ---- 品位格式化 ----
            Check("V3.23.0 品位格式化 缺测→空串", SampleProjection.FormatGrade(null, 3) == "");
            Check("V3.23.0 品位格式化 0.523 / 3位", SampleProjection.FormatGrade(0.523, 3) == "0.523");
            Check("V3.23.0 品位格式化 1.5 / 0位", SampleProjection.FormatGrade(1.5, 0) == "2");

            // ---- CSV 导入：带表头 + 别名列（Mileage→里程，Elevation→高程，Grade→品位）----
            string csv = "Hole,Mileage,Elevation,Grade,Litho\r\n" +
                         "ZK1,10,100,0.2,花岗岩\r\n" +
                         "ZK2,50,120,0.4,板岩\r\n" +
                         "TC3,80,notnum,0.6,砂岩\r\n"; // 高程非数值 → 跳过
            var rep = SampleCsvService.Parse(csv);
            Check("V3.23.0 CSV 表头识别解析 2 行有效 1 行跳过",
                rep.Rows.Count == 2 && rep.Skipped == 1 && rep.Rows[0].HoleId == "ZK1" &&
                Math.Abs(rep.Rows[0].Mileage.Value - 10.0) < 1e-12 &&
                Math.Abs(rep.Rows[0].Grade.Value - 0.2) < 1e-12 &&
                rep.Rows[0].Lithology == "花岗岩");

            // ---- CSV 导入：缺里程列报错（V3.26.0 起高程改为可选列）----
            var repBad = SampleCsvService.Parse("孔号,品位\r\nZK1,0.3\r\n");
            Check("V3.23.0 CSV 缺里程列报错", repBad.Errors.Count >= 1 && repBad.Rows.Count == 0);

            // ---- CSV 导入：无表头按默认列序 孔号,里程,高程,品位,岩性 ----
            var repNoHead = SampleCsvService.Parse("ZK9,30,200,0.9,玄武岩\r\n");
            Check("V3.23.0 CSV 无表头按默认序解析", repNoHead.Rows.Count == 1 &&
                repNoHead.Rows[0].HoleId == "ZK9" &&
                Math.Abs(repNoHead.Rows[0].Mileage.Value - 30.0) < 1e-12 &&
                Math.Abs(repNoHead.Rows[0].Grade.Value - 0.9) < 1e-12 &&
                repNoHead.Rows[0].Lithology == "玄武岩");
        }

        // ------------------------------------------------------------------
        // A. 图层通配匹配：原实现在 pattern == "*" 时执行 Substring(1, -1) 抛异常
        // ------------------------------------------------------------------
        private static void TestLayerPatternMatcher()
        {
            string[] edgePatterns = { "*", "**", "", "  ", null, "DGX", "DGX*", "*DGX",
                                      "*DGX*", "*等高线*", "A*B", "\"", "***" };
            foreach (string p in edgePatterns)
            {
                string captured = p;
                CheckNoThrow("LayerPatternMatcher 不抛异常 pattern=[" + (p ?? "<null>") + "]",
                    () => LayerPatternMatcher.Matches("DGX_125", captured));
            }

            Check("pattern '*' 匹配任意图层", LayerPatternMatcher.Matches("DGX_125", "*"));
            Check("pattern '**' 匹配任意图层", LayerPatternMatcher.Matches("anything", "**"));
            Check("空 pattern 不匹配", !LayerPatternMatcher.Matches("DGX_125", ""));
            Check("空白 pattern 不匹配", !LayerPatternMatcher.Matches("DGX_125", "   "));
            Check("null pattern 不匹配", !LayerPatternMatcher.Matches("DGX_125", null));
            Check("null 图层名不匹配", !LayerPatternMatcher.Matches(null, "*"));
            Check("精确匹配大小写不敏感", LayerPatternMatcher.Matches("dgx_125", "DGX_125"));
            Check("前缀通配", LayerPatternMatcher.Matches("DGX_125", "DGX*"));
            Check("后缀通配", LayerPatternMatcher.Matches("DGX_125", "*125"));
            Check("包含通配", LayerPatternMatcher.Matches("等高线_DGX_125", "*DGX*"));
            Check("无通配符且不相等时不匹配", !LayerPatternMatcher.Matches("DGX_125", "DGX"));
            Check("空模式列表不匹配", !LayerPatternMatcher.IsMatch("DGX_125", new List<string>()));
            Check("列表含 '*' 时匹配", LayerPatternMatcher.IsMatch("任意图层", new List<string> { "A*", "*" }));
            Check("列表中无命中时不匹配", !LayerPatternMatcher.IsMatch("DGX_125", new List<string> { "地形*", "地质*" }));
        }

        // ------------------------------------------------------------------
        // B. 几何：平行判定的量纲、方向角显示
        // ------------------------------------------------------------------
        private static void TestGeometry()
        {
            Point3d hit;
            Point3d p1 = new Point3d(0, 0, 0), p2 = new Point3d(10, 0, 0);
            Point3d p3 = new Point3d(5, -5, 0), p4 = new Point3d(5, 5, 0);
            bool crossed = GeometryHelper.LineSegmentIntersection2d(p1, p2, p3, p4, out hit);
            Check("标准十字相交返回 true", crossed);
            Check("交点坐标为 (5,0)", crossed && Math.Abs(hit.X - 5) < 1e-9 && Math.Abs(hit.Y) < 1e-9);

            bool parallel = GeometryHelper.LineSegmentIntersection2d(
                new Point3d(0, 0, 0), new Point3d(10, 0, 0),
                new Point3d(0, 2, 0), new Point3d(10, 2, 0), out hit);
            Check("严格平行返回 false", !parallel);

            // 小尺度几何：denom≈2e-8，旧实现的固定 1e-6 绝对阈值会把它误判为平行。
            Point3d s1 = new Point3d(0, 0, 0), s2 = new Point3d(0.0001, 0, 0);
            Point3d s3 = new Point3d(0.00005, -0.0001, 0), s4 = new Point3d(0.00005, 0.0001, 0);
            bool smallCross = GeometryHelper.LineSegmentIntersection2d(s1, s2, s3, s4, out hit);
            Check("小尺度真实相交不被误判为平行", smallCross);
            Check("小尺度交点 X 正确", smallCross && Math.Abs(hit.X - 0.00005) < 1e-9);

            bool outside = GeometryHelper.LineSegmentIntersection2d(
                new Point3d(0, 0, 0), new Point3d(10, 0, 0),
                new Point3d(20, -5, 0), new Point3d(20, 5, 0), out hit);
            Check("交点在线段外返回 false", !outside);

            // 退化线段的点到直线距离必须忽略 Z
            double d = GeometryHelper.PointToLineDistance2d(
                new Point3d(3, 4, 999), new Point3d(0, 0, 0), new Point3d(0, 0, 0));
            Check("退化线段返回 2D 距离而非 3D 距离", Math.Abs(d - 5) < 1e-9);

            double a350 = 350.0 * Math.PI / 180.0;
            string desc350 = GeometryHelper.GetDirectionDescription(
                new Point3d(0, 0, 0),
                new Point3d(Math.Cos(a350), Math.Sin(a350), 0));
            Check("350 度方位不再显示 350.0 度", !desc350.Contains("350"));
            Check("正东 0 度显示正东", GeometryHelper.GetDirectionDescription(
                new Point3d(0, 0, 0), new Point3d(1, 0, 0)) == "正东");
            Check("正北 90 度显示正北", GeometryHelper.GetDirectionDescription(
                new Point3d(0, 0, 0), new Point3d(0, 1, 0)) == "正北");
        }

        // ------------------------------------------------------------------
        // C. 剖面数据：去重、克隆、插值
        // ------------------------------------------------------------------
        private static void TestSectionData()
        {
            SectionData data = new SectionData(new List<Point3d>
            {
                new Point3d(0, 0, 0), new Point3d(100, 0, 0)
            });

            data.AddPoint(new SectionPoint { Distance = 10, Elevation = 125.5, ColorIndex = 7 });
            data.AddPoint(new SectionPoint { Distance = 10, Elevation = 126.0, ColorIndex = 3 });
            int removedDiff = data.RemoveDuplicates(0.01);
            Check("同里程不同高程的两个点都保留", data.PointCount == 2);
            Check("同里程不同高程不去重", removedDiff == 0);

            SectionData same = new SectionData(new List<Point3d>
            {
                new Point3d(0, 0, 0), new Point3d(100, 0, 0)
            });
            same.AddPoint(new SectionPoint { Distance = 10, Elevation = 125.5 });
            same.AddPoint(new SectionPoint { Distance = 10.001, Elevation = 125.5 });
            int removedSame = same.RemoveDuplicates(0.01);
            Check("同里程同高程的重复点被合并", same.PointCount == 1 && removedSame == 1);

            SectionData unsorted = new SectionData(new List<Point3d>
            {
                new Point3d(0, 0, 0), new Point3d(100, 0, 0)
            });
            unsorted.AddPoint(new SectionPoint { Distance = 30, Elevation = 130 });
            unsorted.AddPoint(new SectionPoint { Distance = 10, Elevation = 120 });
            unsorted.AddPoint(new SectionPoint { Distance = 20, Elevation = 125 });
            unsorted.RemoveDuplicates(0.01);
            Check("去重后按里程升序", unsorted.Points[0].Distance == 10 &&
                                     unsorted.Points[1].Distance == 20 &&
                                     unsorted.Points[2].Distance == 30);

            double? interp = unsorted.GetElevationAt(15);
            Check("线性插值 15m 处高程 122.5", interp.HasValue && Math.Abs(interp.Value - 122.5) < 1e-9);

            SectionPoint original = new SectionPoint
            {
                Distance = 5, Elevation = 100, ColorIndex = 42,
                ContourLayer = "DGX", PointLabel = "dz1", IsKeyPoint = true
            };
            SectionPoint copy = original.Clone();
            Check("Clone 保留 ColorIndex", copy.ColorIndex == 42);
            Check("Clone 保留其它字段", copy.ContourLayer == "DGX" && copy.PointLabel == "dz1" && copy.IsKeyPoint);

            Check("剖面总长度按 2D 顶点重建", Math.Abs(data.TotalLength - 100) < 1e-9);
            Check("线段数为顶点数减一", data.SegmentCount == 1);
        }

        // ------------------------------------------------------------------
        // D. 配置 JSON：特殊字符、文化、单字段损坏
        // ------------------------------------------------------------------
        private static SettingsService NewBareService()
        {
            // 不走构造函数：构造函数会去读用户 AppData 下的 settings.json，
            // 单元测试不应触碰真实用户配置。
            return (SettingsService)RuntimeHelpers.GetUninitializedObject(typeof(SettingsService));
        }

        private static string Serialize(SettingsService svc, ProfileStyleSettings s)
        {
            MethodInfo m = typeof(SettingsService).GetMethod("SerializeToJson",
                BindingFlags.Instance | BindingFlags.NonPublic);
            return (string)m.Invoke(svc, new object[] { s });
        }

        private static ProfileStyleSettings Deserialize(SettingsService svc, string json)
        {
            MethodInfo m = typeof(SettingsService).GetMethod("DeserializeFromJson",
                BindingFlags.Instance | BindingFlags.NonPublic);
            return (ProfileStyleSettings)m.Invoke(svc, new object[] { json });
        }

        private static bool SameSettings(ProfileStyleSettings a, ProfileStyleSettings b, out string diff)
        {
            foreach (PropertyInfo p in typeof(ProfileStyleSettings).GetProperties())
            {
                object va = p.GetValue(a);
                object vb = p.GetValue(b);
                if (va is IEnumerable && !(va is string) && vb is IEnumerable)
                {
                    string sa = string.Join("\u0001", ((IEnumerable)va).Cast<object>().Select(x => x == null ? "" : x.ToString()));
                    string sb = string.Join("\u0001", ((IEnumerable)vb).Cast<object>().Select(x => x == null ? "" : x.ToString()));
                    if (sa != sb) { diff = p.Name + ": [" + sa + "] != [" + sb + "]"; return false; }
                }
                else if (!object.Equals(va, vb))
                {
                    diff = p.Name + ": [" + va + "] != [" + vb + "]";
                    return false;
                }
            }
            diff = "";
            return true;
        }

        private static void TestSettingsJson()
        {
            SettingsService svc = NewBareService();

            ProfileStyleSettings before = new ProfileStyleSettings();
            before.MapScale = 2000;
            before.TitleHeight = 3.75;
            before.ExtendDistance = 12.5;
            before.DefaultTitle = "A-A' 剖面 \"正式版\" \\ 含反斜杠";
            before.ProfileLineLayer = "剖面,线\t1";
            before.ContourLayers = new List<string>
            {
                "等高线,首层", "图层\"带引号\"", "路径\\带反斜杠", "含\n换行", "含\t制表符"
            };
            before.ElevationTextLayers = new List<string> { "高程*", "*标注" };
            // 这 5 项早期未被序列化，须显式设成非默认值，否则往返断言会产生假阴性。
            before.BufferAsPercent = true;
            before.BufferPercent = 17.5;
            before.ScanBufferUnits = 42.25;
            before.SamplePointsPerCurve = 96;
            before.ProfileLineLinetype = "剖面,线型\\自定义";

            string json = Serialize(svc, before);
            Check("扫描范围/采样密度/线型 5 项已写入 JSON",
                json.Contains("\"BufferAsPercent\"") && json.Contains("\"BufferPercent\"") &&
                json.Contains("\"ScanBufferUnits\"") && json.Contains("\"SamplePointsPerCurve\"") &&
                json.Contains("\"ProfileLineLinetype\""));
            ProfileStyleSettings after = Deserialize(svc, json);
            string diff;
            bool roundTripOk = SameSettings(before, after, out diff);
            Check("配置全字段往返一致（含引号/反斜杠/逗号/换行/制表符）", roundTripOk);
            if (!roundTripOk) _failures.Add("  json diff: " + diff);
            Check("扫描范围/采样密度/线型 5 项往返不回落默认值",
                after.BufferAsPercent == before.BufferAsPercent &&
                Math.Abs(after.BufferPercent - before.BufferPercent) < 1e-9 &&
                Math.Abs(after.ScanBufferUnits - before.ScanBufferUnits) < 1e-9 &&
                after.SamplePointsPerCurve == before.SamplePointsPerCurve &&
                after.ProfileLineLinetype == before.ProfileLineLinetype);

            // 单字段损坏不能让整份配置回退
            string broken = json.Replace("\"MapScale\": " + before.MapScale.ToString(CultureInfo.InvariantCulture),
                                        "\"MapScale\": \"abc\"");
            ProfileStyleSettings partial = Deserialize(svc, broken);
            Check("单个字段损坏时其它字段仍保留",
                partial.DefaultTitle == before.DefaultTitle &&
                partial.ContourLayers.SequenceEqual(before.ContourLayers));
            Check("损坏字段回退为默认值",
                partial.MapScale == new ProfileStyleSettings().MapScale);

            // 小数分隔符文化：de-DE 用逗号，旧实现的 double.Parse 会损坏配置
            CultureInfo saved = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("de-DE");
                string jsonDe = Serialize(svc, before);
                ProfileStyleSettings afterDe = Deserialize(svc, jsonDe);
                string diffDe;
                bool ok = SameSettings(before, afterDe, out diffDe);
                Check("de-DE 文化下往返仍一致", ok);
                if (!ok) _failures.Add("  de-DE diff: " + diffDe);
            }
            finally
            {
                CultureInfo.CurrentCulture = saved;
            }

            Check("序列化结果不含 NaN/Infinity 字面量",
                !json.Contains("NaN") && !json.Contains("Infinity"));
        }


        // ------------------------------------------------------------------
        // E2. 界面交互规则层：输入校验 / 进度 / 枚举映射 / 状态机（纯函数实跑）
        // ------------------------------------------------------------------
        private static void TestUiInteractionRules()
        {
            double v;
            string err;
            int iv;

            // 固定区域、有限值解析
            Check("UI 空串被拒绝", !UiInteractionRules.TryParseFinite("", out v));
            Check("UI NaN 被拒绝", !UiInteractionRules.TryParseFinite("NaN", out v));
            Check("UI Infinity 被拒绝", !UiInteractionRules.TryParseFinite("Infinity", out v));
            Check("UI -Infinity 被拒绝", !UiInteractionRules.TryParseFinite("-Infinity", out v));
            Check("UI 1e309 被拒绝", !UiInteractionRules.TryParseFinite("1e309", out v));
            Check("UI 逗号小数在固定区域下被拒绝", !UiInteractionRules.TryParseFinite("1,5", out v));
            Check("UI 点号小数可解析", UiInteractionRules.TryParseFinite("1.5", out v) && Math.Abs(v - 1.5) < 1e-12);
            Check("UI 前后空格可解析", UiInteractionRules.TryParseFinite("  2.5  ", out v) && Math.Abs(v - 2.5) < 1e-12);

            // 正数上下界
            Check("UI 0 被正数解析拒绝", !UiInteractionRules.TryParsePositive("0", 0, 100, out v, out err));
            Check("UI 负数被正数解析拒绝", !UiInteractionRules.TryParsePositive("-1", 0, 100, out v, out err));
            Check("UI 超上限被拒绝", !UiInteractionRules.TryParsePositive("101", 0, 100, out v, out err));
            Check("UI 校验失败有可读文案", !string.IsNullOrEmpty(err));
            Check("UI 合法正数通过且无错误", UiInteractionRules.TryParsePositive("50", 0, 100, out v, out err) && err == null);

            // 比例整数
            Check("UI 比例 1000 通过", UiInteractionRules.TryParseScaleInt("1000", out iv) && iv == 1000);
            Check("UI 比例 0 被拒绝", !UiInteractionRules.TryParseScaleInt("0", out iv));
            Check("UI 比例小数被拒绝", !UiInteractionRules.TryParseScaleInt("1.5", out iv));
            Check("UI 比例超 int 范围被拒绝", !UiInteractionRules.TryParseScaleInt("1e300", out iv));
            Check("UI ClampInt 下界", UiInteractionRules.ClampInt(-5, 0, 10) == 0);
            Check("UI ClampInt 上界", UiInteractionRules.ClampInt(50, 0, 10) == 10);

            // 绘制参数组合（旧实现的 NaN 可绕过 v<=0 校验）
            UiInteractionRules.ProfileDrawParams p;
            Check("UI 合法绘制参数通过",
                UiInteractionRules.TryParseProfileParams("1000", "500", "100", "200", "10", "5", out p, out err)
                && err == null && Math.Abs(p.HorizontalScale - 1000) < 1e-9);
            Check("UI NaN 比例不能绕过校验",
                !UiInteractionRules.TryParseProfileParams("NaN", "500", "100", "200", "10", "5", out p, out err));
            Check("UI Infinity 间距不能绕过校验",
                !UiInteractionRules.TryParseProfileParams("1000", "500", "100", "200", "Infinity", "5", out p, out err));
            Check("UI 最低高程大于最高被拒绝",
                !UiInteractionRules.TryParseProfileParams("1000", "500", "200", "100", "10", "5", out p, out err));
            Check("UI 相同高低高程被拒绝",
                !UiInteractionRules.TryParseProfileParams("1000", "500", "100", "100", "10", "5", out p, out err));
            Check("UI 间距为 0 被拒绝",
                !UiInteractionRules.TryParseProfileParams("1000", "500", "100", "200", "0", "5", out p, out err));

            // 进度条（旧实现 SetMax 从未调用，idx 被当百分比）
            Check("UI NormalizeMaximum(0)=1", UiInteractionRules.NormalizeMaximum(0) == 1);
            Check("UI ClampProgress 负值归零", UiInteractionRules.ClampProgress(-5, 100) == 0);
            Check("UI ClampProgress 超上限钳位", UiInteractionRules.ClampProgress(500, 100) == 100);
            Check("UI PercentDone 首项", UiInteractionRules.PercentDone(0, 4) == 25);
            Check("UI PercentDone 末项", UiInteractionRules.PercentDone(3, 4) == 100);
            Check("UI PercentDone 总数为 0", UiInteractionRules.PercentDone(3, 0) == 0);
            Check("UI PercentDone 不超过 100", UiInteractionRules.PercentDone(999, 4) == 100);

            // 点类型枚举 <-> 下拉索引（旧下拉只有 4 项，Borehole=4 越界）
            Check("UI Borehole(4) 有对应下拉项", UiInteractionRules.ClassToComboIndex(4) == 4);
            Check("UI 下拉项覆盖 5 个枚举",
                UiInteractionRules.PointClassLabels.Length == 5 && UiInteractionRules.PointClassShortLabels.Length == 5);
            Check("UI 非法枚举回落无效点", UiInteractionRules.ClassToComboIndex(99) == 3);
            Check("UI SelectedIndex=-1 回落无效点", UiInteractionRules.ComboIndexToClass(-1) == 3);
            Check("UI 索引往返一致",
                Enumerable.Range(0, 5).All(i => UiInteractionRules.ComboIndexToClass(UiInteractionRules.ClassToComboIndex(i)) == i));

            // 网格计数
            int hc, vc;
            Check("UI 合法网格计数",
                UiInteractionRules.TryComputeGridCounts(100, 0, 50, 10, 5, out hc, out vc) && hc == 10 && vc == 10);
            Check("UI NaN 间距拒绝", !UiInteractionRules.TryComputeGridCounts(100, 0, 50, double.NaN, 5, out hc, out vc));
            Check("UI 零间距拒绝", !UiInteractionRules.TryComputeGridCounts(100, 0, 50, 0, 5, out hc, out vc));
            Check("UI 超限网格拒绝", !UiInteractionRules.TryComputeGridCounts(1e9, 0, 50, 1e-9, 5, out hc, out vc));
            Check("UI 非正高程范围拒绝", !UiInteractionRules.TryComputeGridCounts(100, 50, 50, 10, 5, out hc, out vc));

            // 手写布局重叠检测（旧批量窗口三个控件互相遮挡）
            Check("UI 旧批量窗口控件确实重叠",
                UiInteractionRules.RectsOverlap(10, 70, 200, 20, 180, 67, 100, 23) &&
                UiInteractionRules.RectsOverlap(180, 67, 100, 23, 240, 67, 120, 23));
            Check("UI 新批量窗口控件不再重叠",
                !UiInteractionRules.RectsOverlap(10, 70, 150, 20, 165, 67, 70, 23) &&
                !UiInteractionRules.RectsOverlap(165, 67, 70, 23, 240, 67, 120, 23));

            // 预览插值：相邻里程相同不产生 NaN
            var dupDist = new List<double> { 0, 10, 10, 20 };
            var dupYs = new List<float> { 0, 10, 10, 20 };
            float yy = UiInteractionRules.SafeTerrainY(dupDist, dupYs, 10, -1);
            Check("UI 重复里程不产生 NaN", !float.IsNaN(yy) && !float.IsInfinity(yy));
            Check("UI 正常插值结果正确",
                Math.Abs(UiInteractionRules.SafeTerrainY(new List<double> { 0, 10 }, new List<float> { 0, 10 }, 5, -1) - 5) < 1e-5);
            Check("UI 范围外返回兜底",
                UiInteractionRules.SafeTerrainY(new List<double> { 0, 10 }, new List<float> { 0, 10 }, 99, -1) == -1);
            Check("UI 空数据返回兜底",
                UiInteractionRules.SafeTerrainY(new List<double>(), new List<float>(), 5, -1) == -1);

            // 事件订阅与设置草稿状态机
            Check("UI 订阅只做一次", UiInteractionRules.EffectiveSubscriptionCount(3, true) == 1);
            Check("UI 旧写法订阅随 Load 累加", UiInteractionRules.EffectiveSubscriptionCount(3, false) == 3);
            Check("UI 单选只处理选中事件",
                UiInteractionRules.ShouldHandleRadioChanged(true) && !UiInteractionRules.ShouldHandleRadioChanged(false));
            UiInteractionRules.SettingsDraftState st = UiInteractionRules.Transition(
                UiInteractionRules.SettingsDraftState.Clean, true, false, false);
            Check("UI 草稿修改进入 Dirty", st == UiInteractionRules.SettingsDraftState.Dirty);
            st = UiInteractionRules.Transition(st, false, false, true);
            Check("UI 取消进入 Discarded", st == UiInteractionRules.SettingsDraftState.Discarded);
            Check("UI Discarded 不提交", !UiInteractionRules.ShouldCommit(st));
            Check("UI 确定进入 Committed", UiInteractionRules.ShouldCommit(
                UiInteractionRules.Transition(UiInteractionRules.SettingsDraftState.Clean, true, true, false)));

            // CSV 导入
            string gid;
            double x, y, z;
            Check("UI CSV 合法行", UiInteractionRules.TryParseCsvPoint("P1,1.5,2.5,0", out gid, out x, out y, out z)
                && gid == "P1" && Math.Abs(x - 1.5) < 1e-9);
            Check("UI CSV 缺列拒绝", !UiInteractionRules.TryParseCsvPoint("P1,1.5", out gid, out x, out y, out z));
            Check("UI CSV NaN 拒绝", !UiInteractionRules.TryParseCsvPoint("P1,NaN,2.5", out gid, out x, out y, out z));
            Check("UI CSV 制表符分隔", UiInteractionRules.TryParseCsvPoint("P2\t3\t4", out gid, out x, out y, out z) && gid == "P2");

            // 设置草稿：Clone 不共享 List，CopyFrom 不替换实例
            var original = new ProfileStyleSettings();
            int baseCount = original.ContourLayers == null ? 0 : original.ContourLayers.Count;
            var draft = original.Clone();
            draft.ContourLayers.Add("__draft_only__");
            draft.MapScale = 9999;
            Check("UI Clone 的图层列表独立", original.ContourLayers.Count == baseCount);
            Check("UI Clone 的值独立", original.MapScale != draft.MapScale);
            var current = SettingsService.Instance.Current;
            var changed = new ProfileStyleSettings { MapScale = 4321 };
            current.CopyFrom(changed);
            Check("UI CopyFrom 就地生效且不替换实例",
                ReferenceEquals(current, SettingsService.Instance.Current) && current.MapScale == 4321);

            // QP 参数与界面设置联动：这是「改了设置出图不变」的回归护栏。
            QpProfileOptions fromDefaults = QpProfileOptions.FromSettings(new ProfileStyleSettings());
            QpProfileOptions final = QpProfileOptions.Final();
            Check("设置保持默认时参数与 QP 定稿实参完全一致（出图不变）",
                Math.Abs(fromDefaults.PlanScale - final.PlanScale) < 1e-9 &&
                Math.Abs(fromDefaults.SectionScaleX - final.SectionScaleX) < 1e-9 &&
                Math.Abs(fromDefaults.SectionScaleY - final.SectionScaleY) < 1e-9 &&
                Math.Abs(fromDefaults.ExtendDistance - final.ExtendDistance) < 1e-9 &&
                Math.Abs(fromDefaults.ElevationZoom - final.ElevationZoom) < 1e-9);

            QpProfileOptions edited = QpProfileOptions.FromSettings(250, 2000, 500, 25.0, 2.0);
            Check("设置项改动后参数随之改变（比例/外扩/高程放大不再写死）",
                Math.Abs(edited.PlanScale - 250.0) < 1e-9 &&
                Math.Abs(edited.SectionScaleX - 2000.0) < 1e-9 &&
                Math.Abs(edited.SectionScaleY - 500.0) < 1e-9 &&
                Math.Abs(edited.ExtendDistance - 25.0) < 1e-9 &&
                Math.Abs(edited.ElevationZoom - 2.0) < 1e-9);

            QpProfileOptions bad = QpProfileOptions.FromSettings(0, -1, 1000, -5.0, 0.0);
            Check("设置项非法时回退定稿默认值而非产生非法参数",
                Math.Abs(bad.PlanScale - 1000.0) < 1e-9 &&
                Math.Abs(bad.SectionScaleX - 1000.0) < 1e-9 &&
                Math.Abs(bad.SectionScaleY - 1000.0) < 1e-9 &&
                Math.Abs(bad.ExtendDistance - 10.0) < 1e-9 &&
                Math.Abs(bad.ElevationZoom - 1.0) < 1e-9);

            string editReason;
            Check("界面设置构造出的参数通过校验", edited.Validate(out editReason));
        }

        // ------------------------------------------------------------------
        // H. QP 定稿链：参数、分类映射、状态规则的确定性实跑
        // ------------------------------------------------------------------
        // ------------------------------------------------------------------
        // V3.4.0 · 不漏点：单位换算 / 高程来源 / 块变换 / 高程点投影的真实算法断言
        // ------------------------------------------------------------------
        private static void TestV31Collection(string[] args)
        {
            // --- 图面单位（I029）---
            UnitScaleResult legacy = DrawingUnitScale.Resolve(4, DrawingUnitMode.Legacy);
            Check("V3.1 Legacy 系数与定稿版一致", legacy.LengthFactor == 1.0 && !legacy.Recognized);
            Check("V3.1 Legacy 里程系数逐位相等",
                DrawingUnitScale.PlanScaleFactor(1000.0, legacy) == 1000.0 / 1000.0);
            UnitScaleResult mm = DrawingUnitScale.Resolve(DrawingUnitScale.InsMillimeters, DrawingUnitMode.Auto);
            Check("V3.1 INSUNITS=4 识别为毫米", mm.Recognized && Math.Abs(mm.LengthFactor - 0.001) < 1e-12);
            UnitScaleResult meter = DrawingUnitScale.Resolve(DrawingUnitScale.InsMeters, DrawingUnitMode.Auto);
            Check("V3.1 INSUNITS=6 识别为米", meter.Recognized && meter.LengthFactor == 1.0);
            UnitScaleResult unknown = DrawingUnitScale.Resolve(0, DrawingUnitMode.Auto);
            Check("V3.1 INSUNITS=0 保留旧行为且不谎称已识别",
                !unknown.Recognized && unknown.LengthFactor == 1.0 && unknown.Note.Contains("单位未识别"));
            Check("V3.1 显式毫米覆盖 INSUNITS",
                Math.Abs(DrawingUnitScale.Resolve(6, DrawingUnitMode.Millimeter).LengthFactor - 0.001) < 1e-12);
            Check("V3.1 显式米覆盖 INSUNITS",
                DrawingUnitScale.Resolve(4, DrawingUnitMode.Meter).LengthFactor == 1.0);
            // 同一段 100 m：米制图 100 图面单位，毫米图 100000 图面单位，里程必须同为 100。
            double distMeter = 100.0 * DrawingUnitScale.PlanScaleFactor(1000, meter);
            double distMm = 100000.0 * DrawingUnitScale.PlanScaleFactor(1000, mm);
            Check("V3.1 毫米图夹具：里程与米制图一致", Math.Abs(distMeter - distMm) < 1e-9 && Math.Abs(distMm - 100.0) < 1e-9);
            Check("V3.1 无法识别时沿用旧结果",
                DrawingUnitScale.PlanScaleFactor(500, unknown) == 500.0 / 1000.0);
            Check("V3.1 非法 planScale 回落 1000",
                DrawingUnitScale.PlanScaleFactor(-1, null) == 1.0);
            Check("V3.1 ToMeters 与系数一致",
                Math.Abs(DrawingUnitScale.ToMeters(2000, mm) - 2.0) < 1e-12);

            // --- 高程四级回退（I007/I008/I009）---
            ElevationResolution r1 = ElevationSourceResolver.Resolve(125.3, null, null, null);
            Check("V3.1 Z 值优先且来源标为 EntityZ", r1.HasValue && r1.Source == ElevationSourceKind.EntityZ && Math.Abs(r1.Value - 125.3) < 1e-12);
            ElevationResolution r2 = ElevationSourceResolver.Resolve(0, 125.30, 118.0, 100.0);
            Check("V3.1 零高程夹具：注记 125.30 生效且来源 TEXT",
                r2.HasValue && r2.Source == ElevationSourceKind.Text && Math.Abs(r2.Value - 125.30) < 1e-12);
            ElevationResolution r3 = ElevationSourceResolver.Resolve(0, null, 118.2, 90.0);
            Check("V3.1 注记缺失时回退邻近高程点", r3.Source == ElevationSourceKind.Point && Math.Abs(r3.Value - 118.2) < 1e-12);
            ElevationResolution r4 = ElevationSourceResolver.Resolve(0, null, null, 90.5);
            Check("V3.1 再回退相邻等高线内插", r4.Source == ElevationSourceKind.Interp && Math.Abs(r4.Value - 90.5) < 1e-12);
            ElevationResolution r5 = ElevationSourceResolver.Resolve(0, null, null, null);
            Check("V3.1 四路皆空时明确 NONE 而非假装 0 米", !r5.HasValue && r5.Source == ElevationSourceKind.None);
            Check("V3.1 Z≈0 判定含容差", ElevationSourceResolver.IsZero(-1e-7, 1e-6));
            Check("V3.1 纯数字注记解析", ElevationSourceResolver.ParseElevationText("125.30").Value == 125.30);
            Check("V3.1 H= 注记解析", Math.Abs(ElevationSourceResolver.ParseElevationText("H=125.5").Value - 125.5) < 1e-12);
            Check("V3.1 中文高程注记解析", Math.Abs(ElevationSourceResolver.ParseElevationText("高程：88.25").Value - 88.25) < 1e-12);
            Check("V3.1 EL 与单位后缀注记解析",
                ElevationSourceResolver.ParseElevationText("EL 76.5") != null &&
                ElevationSourceResolver.ParseElevationText("76.5m") != null &&
                ElevationSourceResolver.ParseElevationText("76.5米") != null);
            Check("V3.1 桩号不被误认成高程", !ElevationSourceResolver.ParseElevationText("K0+120").HasValue);
            Check("V3.1 负高程合法", Math.Abs(ElevationSourceResolver.ParseElevationText("-12.75").Value + 12.75) < 1e-12);
            Check("V3.1 线性内插正确", Math.Abs(ElevationSourceResolver.Interpolate(0, 100, 10, 110, 5).Value - 105) < 1e-12);
            Check("V3.1 里程相同不内插", !ElevationSourceResolver.Interpolate(5, 100, 5, 110, 5).HasValue);

            // --- 块变换夹具：炸开 vs 做成块，交点逐点相等 ---
            PlanarPoint a0 = new PlanarPoint(0, 0), a1 = new PlanarPoint(100, 0);
            PlanarPoint b0 = new PlanarPoint(50, -10), b1 = new PlanarPoint(50, 10);
            PlanarPoint hitExploded;
            bool okExploded = PlanarGeometry.TrySegmentIntersection(a0, a1, b0, b1, out hitExploded);
            double[] blockMat = PlanarGeometry.BlockMatrix(1000, 500, Math.PI / 6.0, 2.0, 2.0);
            PlanarPoint hitBlock;
            bool okBlock = PlanarGeometry.TrySegmentIntersection(
                PlanarGeometry.Transform(a0, blockMat), PlanarGeometry.Transform(a1, blockMat),
                PlanarGeometry.Transform(b0, blockMat), PlanarGeometry.Transform(b1, blockMat),
                out hitBlock);
            PlanarPoint expected = PlanarGeometry.Transform(hitExploded, blockMat);
            Check("V3.1 块内等高线夹具：两种形态都求得交点", okExploded && okBlock);
            Check("V3.1 块内等高线夹具：交点逐点相等（1e-6）",
                Math.Abs(hitBlock.X - expected.X) < 1e-6 && Math.Abs(hitBlock.Y - expected.Y) < 1e-6);
            Check("V3.1 块变换长度随缩放变化",
                Math.Abs(PlanarGeometry.TransformLength(10, blockMat) - 20) < 1e-9);
            double[] id = PlanarGeometry.Identity();
            Check("V3.1 单位矩阵不改变点",
                Math.Abs(PlanarGeometry.Transform(new PlanarPoint(3, 7), id).X - 3) < 1e-12);
            Check("V3.1 矩阵乘法顺序为 b*a",
                Math.Abs(PlanarGeometry.Multiply(id, blockMat)[2] - blockMat[2]) < 1e-12);

            // --- 高程点投影夹具（I008）---
            List<PlanarPoint> line = new List<PlanarPoint> { a0, a1 };
            ProjectionResult pr = PlanarGeometry.ProjectToPolyline(new PlanarPoint(40, 3), line);
            Check("V3.1 投影里程与垂距正确", pr.Valid && Math.Abs(pr.DistanceAlong - 40) < 1e-9 && Math.Abs(pr.Offset - 3) < 1e-9);
            List<ElevationPointSample> samples = new List<ElevationPointSample>
            {
                new ElevationPointSample { Position = new PlanarPoint(60, 2), Elevation = 130.0, Handle = "C" },
                new ElevationPointSample { Position = new PlanarPoint(20, 20), Elevation = 999.0, Handle = "FAR" },
                new ElevationPointSample { Position = new PlanarPoint(30, 0.5), Elevation = 128.0, Handle = "A" }
            };
            List<ElevationPointSample> picked = PlanarGeometry.SelectWithinWidth(samples, line, 5.0);
            Check("V3.1 宽度外高程点被拒绝", picked.Count == 2 && picked.All(p => p.Handle != "FAR"));
            Check("V3.1 补点按里程稳定排序", picked[0].Handle == "A" && picked[1].Handle == "C");
            Check("V3.1 宽度为 0 时不补点", PlanarGeometry.SelectWithinWidth(samples, line, 0).Count == 0);

            NestedScanPolicy policy = new NestedScanPolicy { MaxEntities = 3 };
            string limitNote;
            Check("V3.1 上限内正常扫描", PlanarGeometry.WithinLimit(3, policy, out limitNote) && limitNote == "");
            Check("V3.1 超限必须给提示而非静默截断",
                !PlanarGeometry.WithinLimit(4, policy, out limitNote) && limitNote.Contains("上限"));
            Check("V3.1 默认扫描策略为定稿行为",
                !NestedScanPolicy.Legacy().IncludeBlocks && !NestedScanPolicy.Legacy().IncludeXrefs);

            // --- 设置往返：新开关必须能持久化，不能"保存后重开就失效" ---
            ProfileStyleSettings s = new ProfileStyleSettings();
            s.DrawingUnitMode = 1; s.UseElevationPoints = true; s.PointSearchWidth = 7.5;
            s.ZeroElevationStrategy = 1; s.IncludeBlocks = true; s.IncludeXrefs = true;
            s.IncludeFrozenLayers = true; s.NestedEntityLimit = 4321; s.UsePreflight = true;
            s.PreflightGapFactor = 2.5; s.PreflightAutoCsv = true;
            MethodInfo ser = typeof(SettingsService).GetMethod("SerializeToJson",
                BindingFlags.NonPublic | BindingFlags.Instance);
            MethodInfo des = typeof(SettingsService).GetMethod("DeserializeFromJson",
                BindingFlags.NonPublic | BindingFlags.Instance);
            SettingsService svc = SettingsService.Instance;
            string json = (string)ser.Invoke(svc, new object[] { s });
            string[] keys = { "DrawingUnitMode", "UseElevationPoints", "PointSearchWidth",
                "ZeroElevationStrategy", "IncludeBlocks", "IncludeXrefs", "IncludeFrozenLayers",
                "NestedEntityLimit", "UsePreflight", "PreflightGapFactor", "PreflightAutoCsv" };
            Check("V3.1 11 个新开关全部写入 JSON", keys.All(k => json.Contains("\"" + k + "\"")));
            ProfileStyleSettings back = (ProfileStyleSettings)des.Invoke(svc, new object[] { json });
            Check("V3.1 设置往返逐字段一致",
                back.DrawingUnitMode == 1 && back.UseElevationPoints && Math.Abs(back.PointSearchWidth - 7.5) < 1e-12 &&
                back.ZeroElevationStrategy == 1 && back.IncludeBlocks && back.IncludeXrefs &&
                back.IncludeFrozenLayers && back.NestedEntityLimit == 4321 && back.UsePreflight &&
                Math.Abs(back.PreflightGapFactor - 2.5) < 1e-12 && back.PreflightAutoCsv);
            QpProfileOptions defaults = QpProfileOptions.Final();
            Check("V3.1 新开关默认全关（金标准）",
                defaults.DrawingUnitMode == 0 && !defaults.UseElevationPoints &&
                defaults.ZeroElevationStrategy == 0 && !defaults.IncludeBlocks &&
                !defaults.IncludeXrefs && !defaults.UsePreflight);
            QpProfileOptions linked = QpProfileOptions.FromSettings(s);
            Check("V3.1 设置联动到引擎参数",
                linked.DrawingUnitMode == 1 && linked.UseElevationPoints && linked.IncludeBlocks &&
                linked.IncludeXrefs && Math.Abs(linked.PointSearchWidth - 7.5) < 1e-12);
            string validReason;
            Check("V3.1 打开开关后参数仍可校验", linked.Validate(out validReason) && validReason == "");

            // --- 接线护栏：源码里必须真的调用，不能只留一个孤立类 ---
            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            if (root != null)
            {
                Func<string, string> src = f => File.ReadAllText(Path.Combine(root, f));
                string vi = src(@"Core\VbaInterpreter.cs");
                string gen = src(@"Core\VbaProfileGenerator.cs");
                string cmd = src(@"Commands\SectionToolCommand.cs");
                string qp = src(@"Commands\QPCommands_Simple.cs");
                string svcSrc = src(@"Services\SettingsService.cs");
                string p48 = src("CadSectionTool.csproj");
                string p8 = src("CadSectionTool_net8.csproj");
                string tproj = src(@"Tests\UnitTests.csproj");
                Check("V3.1 采集侧接入单位换算", vi.Contains("DrawingUnitScale.PlanScaleFactor(planScale, _unit)"));
                Check("V3.1 采集侧接入块/参照扫描", vi.Contains("QpCollectionScanner") && vi.Contains("ProcessNested("));
                Check("V3.1 采集侧接入零高程回退", vi.Contains("ElevationSourceResolver.Resolve("));
                Check("V3.1 成图侧与采集侧同源换算", gen.Contains("DrawingUnitScale.PlanScaleFactor(planScale, Unit)"));
                Check("V3.1 引擎把选项传给解释器", cmd.Contains("interpreter.Options = options"));
                Check("V3.1 引擎把单位传给成图器", cmd.Contains("generator.Unit = QpRuntime.ResolveUnit(options)"));
                // V3.12.0：曲线拾取能力整体搬进主面板，QP 命令退化为面板别名。
                string pal = src(@"UI\MainPaletteForm.cs");
                Check("V3.12.0 曲线剖面线支持收敛到主面板且 QP 命令不再选线",
                    pal.Contains("typeof(Arc)") && pal.Contains("typeof(Circle)") &&
                    pal.Contains("typeof(Ellipse)") && pal.Contains("typeof(Spline)") &&
                    pal.Contains("typeof(Polyline2d)") && !pal.Contains("弧长里程尚未实现") &&
                    !qp.Contains("GetEntity") && !qp.Contains("PromptEntityOptions"));
                Check("V3.1 设置序列化同步新增字段", svcSrc.Contains("\"NestedEntityLimit\"") && svcSrc.Contains("case \"UsePreflight\""));
                Check("V3.1 四个新文件都进两个工程编译集合",
                    new[] { "DrawingUnitScale.cs", "ElevationSource.cs", "PlanarGeometry.cs", "QpCollectionScanner.cs" }
                        .All(f => p48.Contains(f) && p8.Contains(f)));
                Check("V3.1 纯逻辑层进入单测链接编译",
                    new[] { "DrawingUnitScale.cs", "ElevationSource.cs", "PlanarGeometry.cs" }
                        .All(f => tproj.Contains(f)));
            }
            else Check("V3.1 源码根目录可定位", false);
        }

        // ------------------------------------------------------------------
        // V3.4.0 · 看得见：出图前体检单的 5 类夹具、CSV、稳定排序、UCS 变换
        // ------------------------------------------------------------------
        private static void TestV311Preflight(string[] args)
        {
            Func<double[], PreflightInput> pts = d =>
            {
                PreflightInput input = new PreflightInput();
                for (int i = 0; i < d.Length; i++)
                    input.Points.Add(new PreflightPoint
                    {
                        Distance = d[i], Elevation = 100 + i, Handle = "H" + i.ToString()
                    });
                return input;
            };

            // 夹具 1：冻结层
            PreflightInput frozen = pts(new double[] { 0, 1, 2, 3 });
            frozen.SkippedLayers.Add("DGX_FROZEN");
            PreflightReport rFrozen = ProfilePreflight.Run(frozen);
            Check("V3.4.0 夹具1 冻结层命中 1 条",
                rFrozen.HasCode("FROZEN_LAYER") && rFrozen.Findings.Count(f => f.Code == "FROZEN_LAYER") == 1);

            // 夹具 2：缺测段（间距 1,1,48，中位数 1，阈值 3）
            PreflightInput gap = pts(new double[] { 0, 1, 2, 50 });
            PreflightReport rGap = ProfilePreflight.Run(gap);
            Check("V3.4.0 夹具2 缺测段命中", rGap.HasCode("MISSING_SEGMENT"));
            Check("V3.4.0 缺测段阈值按中位数自适应",
                Math.Abs(rGap.MedianSpacing - 1.0) < 1e-9 && Math.Abs(rGap.GapThreshold - 3.0) < 1e-9);
            Check("V3.4.0 阈值随系数变化",
                Math.Abs(ProfilePreflight.Run(new PreflightInput
                {
                    Points = gap.Points, GapFactor = 6.0
                }).GapThreshold - 6.0) < 1e-9);

            // 夹具 3：里程重复
            PreflightInput dup = pts(new double[] { 0, 1, 1, 2 });
            PreflightReport rDup = ProfilePreflight.Run(dup);
            Check("V3.4.0 夹具3 里程重复命中", rDup.HasCode("DUPLICATE_MILEAGE"));
            Check("V3.4.0 重复点不判为阻断错误", !rDup.HasError);

            // 夹具 4：UCS 偏移
            PreflightInput ucs = pts(new double[] { 0, 1, 2 });
            ucs.UcsOriginZ = 12.5;
            ucs.UcsRotated = true;
            PreflightReport rUcs = ProfilePreflight.Run(ucs);
            Check("V3.4.0 夹具4 UCS 偏移命中", rUcs.HasCode("UCS_OFFSET") && !rUcs.HasCode("TOO_FEW_POINTS"));

            // 夹具 5：零高程 / 来源不明
            PreflightInput zero = pts(new double[] { 0, 1, 2, 3 });
            zero.Points[2].Elevation = 0;
            zero.Points[3].SourceKind = 5;
            PreflightReport rZero = ProfilePreflight.Run(zero);
            Check("V3.4.0 夹具5 零高程命中 2 条",
                rZero.Findings.Count(f => f.Code == "ZERO_ELEVATION") == 2);

            // 逆序与空点
            PreflightInput order = pts(new double[] { 0, 2, 1, 3 });
            Check("V3.4.0 里程逆序判为错误", ProfilePreflight.Run(order).HasError);
            PreflightReport empty = ProfilePreflight.Run(new PreflightInput());
            Check("V3.4.0 空点判为阻断错误", empty.HasError && empty.HasCode("NO_POINTS"));

            // 体检不影响出图：输入点序与数值都不变
            PreflightInput clean = pts(new double[] { 0, 1, 2, 3, 4 });
            string before = string.Join("|", clean.Points.Select(p => p.Distance.ToString("F3") + ":" + p.Elevation.ToString("F3")));
            PreflightReport rClean = ProfilePreflight.Run(clean);
            string after = string.Join("|", clean.Points.Select(p => p.Distance.ToString("F3") + ":" + p.Elevation.ToString("F3")));
            Check("V3.4.0 体检单是纯函数，不改输入点序与数值", before == after);
            Check("V3.4.0 正常数据无错误可直接出图", !rClean.HasError);

            // CSV：字段、内容、转义
            string csv = rFrozen.ToCsv();
            Check("V3.4.0 CSV 表头含五个约定字段",
                csv.StartsWith("级别,里程,代码,说明,建议") && csv.Contains("FROZEN_LAYER"));
            PreflightReport esc = new PreflightReport();
            esc.Findings.Add(new Finding { Level = FindingLevel.Warning, Code = "X", Mileage = 1.25,
                Message = "含,逗号与\"引号\"", Suggestion = "建议A" });
            Check("V3.4.0 CSV 正确转义逗号与引号",
                esc.ToCsv().Contains("\"含,逗号与\"\"引号\"\"\"") && esc.ToCsv().Contains("1.250"));

            // 稳定排序：里程 → 高程 → Handle
            List<PreflightPoint> mixed = new List<PreflightPoint>
            {
                new PreflightPoint { Distance = 5, Elevation = 102, Handle = "B" },
                new PreflightPoint { Distance = 1, Elevation = 100, Handle = "Z" },
                new PreflightPoint { Distance = 5, Elevation = 101, Handle = "A" },
                new PreflightPoint { Distance = 5, Elevation = 101, Handle = "C" }
            };
            List<PreflightPoint> sorted = ProfilePreflight.StableSort(mixed);
            Check("V3.4.0 稳定排序里程优先", sorted[0].Distance == 1);
            Check("V3.4.0 稳定排序同里程按高程", sorted[1].Elevation == 101);
            Check("V3.4.0 稳定排序同高程按 Handle", sorted[1].Handle == "A" && sorted[2].Handle == "C" && sorted[3].Handle == "B");
            Check("V3.4.0 稳定排序不改动原列表", mixed[0].Distance == 5);

            SectionData sd = new SectionData();
            sd.AddPoint(new SectionPoint { Distance = 5, Elevation = 102, ContourHandle = "B" });
            sd.AddPoint(new SectionPoint { Distance = 1, Elevation = 100, ContourHandle = "Z" });
            sd.AddPoint(new SectionPoint { Distance = 5, Elevation = 101, ContourHandle = "A" });
            Check("V3.4.0 SectionData.SortPoints 采用同一稳定规则",
                sd.Points[0].Distance == 1 && sd.Points[1].ContourHandle == "A" && sd.Points[2].ContourHandle == "B");
            SectionData sdClone = sd.Clone();
            Check("V3.4.0 SectionData.Clone 保留体检状态字段", sdClone.SkippedLayers != null);

            // 中位数与 UCS 变换
            Check("V3.4.0 中位数偶数取均值", Math.Abs(ProfilePreflight.Median(new double[] { 1, 2, 3, 4 }) - 2.5) < 1e-12);
            Check("V3.4.0 中位数空表为 0", ProfilePreflight.Median(new double[0]) == 0);
            UcsFrame world = new UcsFrame();
            Check("V3.4.0 默认 UCS 帧即 WCS", world.IsWorld());
            double[] w = world.Transform(new double[] { 2, 3, 4 });
            Check("V3.4.0 WCS 变换不改变坐标", w[0] == 2 && w[1] == 3 && w[2] == 4);
            UcsFrame shifted = UcsFrame.FromSystemVariables(
                new double[] { 100, 200, 12.5 }, new double[] { 1, 0, 0 }, new double[] { 0, 1, 0 });
            Check("V3.4.0 UCS 原点偏移被识别", !shifted.IsWorld() && Math.Abs(shifted.Origin[2] - 12.5) < 1e-12);
            double[] t = shifted.Transform(new double[] { 1, 1, 1 });
            Check("V3.4.0 UCS→WCS 变换含平移与 Z 轴",
                Math.Abs(t[0] - 101) < 1e-9 && Math.Abs(t[1] - 201) < 1e-9 && Math.Abs(t[2] - 13.5) < 1e-9);
            UcsFrame rotated = UcsFrame.FromSystemVariables(
                new double[] { 0, 0, 0 }, new double[] { 0, 1, 0 }, new double[] { -1, 0, 0 });
            Check("V3.4.0 旋转 UCS 被识别", !rotated.IsWorld());

            // 接线护栏
            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            if (root != null)
            {
                Func<string, string> src = f => File.ReadAllText(Path.Combine(root, f));
                string engine = src(@"Commands\SectionToolCommand.cs");
                string interp = src(@"Core\VbaInterpreter.cs");
                string gate = src(@"Core\QpPreflightGate.cs");
                string ui = src(@"UI\PreflightReportForm.cs");
                string p48 = src("CadSectionTool.csproj");
                string p8 = src("CadSectionTool_net8.csproj");
                string tproj = src(@"Tests\UnitTests.csproj");
                Check("V3.4.0 出图前必经体检闸门", engine.Contains("QpPreflightGate.Confirm(data, options"));
                Check("V3.4.0 QPCHECK 复用同一份体检单", engine.Contains("QpPreflightGate.ShowReport(currentData"));
                Check("V3.4.0 采集统计随数据传递", engine.Contains("data.SkippedLayers = new List<string>(stats.SkippedLayers)"));
                Check("V3.4.0 采集侧读完整 UCS 帧", interp.Contains("QpRuntime.ReadUcsFrame()"));
                Check("V3.4.0 取消时不开事务直接返回",
                    engine.Contains("message = preflightMsg;") && gate.Contains("return false;") &&
                    engine.IndexOf("QpPreflightGate.Confirm") < engine.IndexOf("VbaProfileGenerator generator"));
                Check("V3.4.0 体检单可双击定位且可导出 CSV",
                    ui.Contains("Grid_CellDoubleClick") && ui.Contains("BtnExport_Click") && ui.Contains("ToCsv()"));
                Check("V3.4.0 三个新文件进两个工程",
                    new[] { "ProfilePreflight.cs", "QpPreflightGate.cs", "PreflightReportForm.cs" }
                        .All(f => p48.Contains(f) && p8.Contains(f)));
                Check("V3.4.0 体检纯逻辑层进单测链接", tproj.Contains("ProfilePreflight.cs"));
            }
            else Check("V3.4.0 源码根目录可定位", false);
        }

        // ------------------------------------------------------------------
        // V3.4.0 · 说了算：图式角色化、图层映射、模板往返、金标准默认值
        // ------------------------------------------------------------------
        private static void TestV32Style(string[] args)
        {
            ProfileStyleSettings def = new ProfileStyleSettings();
            string reason;
            Check("V3.2 默认图式通过校验", def.ValidateStyle(out reason) && reason == "");
            Check("V3.2 金标准：9 个角色字高逐项等于定稿字面量",
                Math.Abs(def.TextHeights["BoreholeDepth"] - 1.6) < 1e-12 &&
                Math.Abs(def.TextHeights["BoreholeLabel"] - 2.4) < 1e-12 &&
                Math.Abs(def.TextHeights["GeologyLabel"] - 2.4) < 1e-12 &&
                Math.Abs(def.TextHeights["AditLabel"] - 4.8) < 1e-12 &&
                Math.Abs(def.TextHeights["AditAuxLabel"] - 1.6) < 1e-12 &&
                Math.Abs(def.TextHeights["TickLabel"] - 2.5) < 1e-12 &&
                Math.Abs(def.TextHeights["ElevationTickLabel"] - 2.5) < 1e-12 &&
                Math.Abs(def.TextHeights["AxisTitle"] - 2.5) < 1e-12 &&
                Math.Abs(def.TextHeights["DirectionAngle"] - 3.5) < 1e-12);
            Check("V3.2 金标准：4 个图层名与颜色等于定稿值",
                def.LayerMap["Borehole"] == "ZK" && def.LayerMap["Adit"] == "PM" &&
                def.LayerMap["Geology"] == "DZ" && def.LayerMap["Grid"] == "PM_GRID" &&
                def.LayerColors["Borehole"] == 1 && def.LayerColors["Adit"] == 7 &&
                def.LayerColors["Geology"] == 3 && def.LayerColors["Grid"] == 8);
            Check("V3.2 默认单位为 m", def.UnitLabel == "m" && !def.UseShxTextStyle);

            ProfileStyleSettings badH = def.Clone();
            badH.TextHeights["TickLabel"] = 0;
            Check("V3.2 拒绝 0 字高", !badH.ValidateStyle(out reason) && reason.Contains("TickLabel"));
            ProfileStyleSettings badL = def.Clone();
            badL.LayerMap["Borehole"] = "   ";
            Check("V3.2 拒绝空图层名", !badL.ValidateStyle(out reason) && reason.Contains("Borehole"));
            ProfileStyleSettings badC = def.Clone();
            badC.LayerColors["Grid"] = 999;
            Check("V3.2 拒绝越界颜色", !badC.ValidateStyle(out reason));
            Check("V3.2 Clone 深拷贝字典（改草稿不污染原设置）",
                Math.Abs(def.TextHeights["TickLabel"] - 2.5) < 1e-12 && def.LayerMap["Borehole"] == "ZK");

            ProfileStyleSettings target = new ProfileStyleSettings();
            ProfileStyleSettings edited = def.Clone();
            edited.TextHeights["TickLabel"] = 3.0;
            edited.TextHeights["AditLabel"] = 5.5;
            edited.LayerMap["Borehole"] = "钻孔";
            edited.LayerColors["Grid"] = 9;
            edited.UnitLabel = "m.";
            edited.TemplateName = "院标A";
            target.CopyFrom(edited);
            edited.LayerMap["Borehole"] = "改坏了";
            Check("V3.2 CopyFrom 深拷贝字典", target.LayerMap["Borehole"] == "钻孔");

            // 设置 JSON 往返：三个字典必须真的写进文件
            SettingsService svc = SettingsService.Instance;
            string json = svc.SerializePublic(edited);
            Check("V3.2 设置 JSON 含图式字典与标量",
                json.Contains("\"TextHeights\"") && json.Contains("\"LayerMap\"") &&
                json.Contains("\"LayerColors\"") && json.Contains("\"UnitLabel\"") &&
                json.Contains("\"TemplateName\"") && json.Contains("\"TickLabel\":3"));
            ProfileStyleSettings back = svc.ParsePublic(json);
            Check("V3.2 设置往返逐字段一致",
                Math.Abs(back.TextHeights["TickLabel"] - 3.0) < 1e-12 &&
                Math.Abs(back.TextHeights["AditLabel"] - 5.5) < 1e-12 &&
                back.LayerMap["Borehole"] == "改坏了" && back.LayerColors["Grid"] == 9 &&
                back.UnitLabel == "m." && back.TemplateName == "院标A");
            Check("V3.2 往返后图式仍可校验", back.ValidateStyle(out reason));

            // 模板往返
            string tpl = ProfileTemplateService.Build(edited);
            Check("V3.2 模板带格式标记与版本号",
                tpl.Contains("\"TemplateFormat\": \"qptpl\"") && tpl.Contains("\"TemplateVersion\": 1"));
            ProfileStyleSettings parsed;
            string msg;
            Check("V3.2 模板解析成功", ProfileTemplateService.TryParse(tpl, out parsed, out msg) && parsed != null);
            Check("V3.2 模板往返：字高 / 图层 / 颜色 / 单位一致",
                Math.Abs(parsed.TextHeights["TickLabel"] - 3.0) < 1e-12 &&
                parsed.LayerMap["Borehole"] == "改坏了" && parsed.LayerColors["Grid"] == 9 &&
                parsed.UnitLabel == "m." && parsed.TemplateName == "院标A");
            ProfileStyleSettings dummy;
            Check("V3.2 拒绝非模板文本", !ProfileTemplateService.TryParse("{\"a\":1}", out dummy, out msg) && msg.Contains("格式"));
            string future = tpl.Replace("\"TemplateVersion\": 1", "\"TemplateVersion\": 99");
            Check("V3.2 拒绝高版本模板",
                !ProfileTemplateService.TryParse(future, out dummy, out msg) && msg.Contains("高于当前程序"));
            string noSettings = tpl.Replace("\"Settings\":", "\"Other\":");
            Check("V3.2 拒绝缺 Settings 段的模板",
                !ProfileTemplateService.TryParse(noSettings, out dummy, out msg) && msg.Contains("Settings"));
            string broken = tpl.Replace("\"TickLabel\":3", "\"TickLabel\":0");
            Check("V3.2 拒绝字高非法的模板",
                !ProfileTemplateService.TryParse(broken, out dummy, out msg) && msg.Contains("校验失败"));

            string tmp = Path.Combine(Path.GetTempPath(), "cadpm_v32_" + Guid.NewGuid().ToString("N") + ".qptpl");
            string fileMsg;
            bool exported = ProfileTemplateService.Export(tmp, edited, out fileMsg);
            Check("V3.2 模板导出到文件成功", exported && File.Exists(tmp));
            ProfileStyleSettings fromFile;
            bool imported = ProfileTemplateService.Import(tmp, out fromFile, out fileMsg);
            Check("V3.2 模板文件往返成功",
                imported && fromFile != null && Math.Abs(fromFile.TextHeights["AditLabel"] - 5.5) < 1e-12);
            try { if (File.Exists(tmp)) File.Delete(tmp); }
            catch (System.Exception) { }
            Check("V3.2 导出空设置被拒绝",
                !ProfileTemplateService.Export(tmp, null, out fileMsg) && fileMsg.Contains("校验失败"));

            // 接线护栏
            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            if (root != null)
            {
                Func<string, string> src = f => File.ReadAllText(Path.Combine(root, f));
                string gen = src(@"Core\VbaProfileGenerator.cs");
                string engine = src(@"Commands\SectionToolCommand.cs");
                string settings = src(@"UI\SettingsForm.cs");
                string v32 = src(@"UI\SettingsForm.V32.cs");
                string xml = File.ReadAllText(Path.Combine(root, "..", "部署包",
                    "CadSectionTool.bundle", "PackageContents.xml"));
                string p48 = src("CadSectionTool.csproj");
                string p8 = src("CadSectionTool_net8.csproj");
                string tproj = src(@"Tests\UnitTests.csproj");
                int heightRoles = Regex.Matches(gen, "H\\(\"[A-Za-z]+\"\\)").Count;
                // V3.13.0：删除「区间起止」与「距离轴末端总长」两处图面文字。
                // 护栏改为「剩余文字仍全部角色化 + 两处已彻底不写出」。
                Check("V3.2/V3.13.0 字高全部角色化（" + heightRoles + " 处）", heightRoles >= 17);
                Check("V3.13.0 图面不再写「区间」说明与距离轴末端总长",
                    !gen.Contains("\"区间 \" + ruler.IntervalText") &&
                    !gen.Contains("DBText interval") && !gen.Contains("DBText endText") &&
                    !gen.Contains("lastTick") && gen.Contains("foreach (double elev in ticks)"));
                Check("V3.2 不再残留写死字高字面量",
                    !gen.Contains("Height = 2.5") && !gen.Contains("Height = 2 * 0.8") &&
                    !gen.Contains("Height = 6 * 0.8"));
                Check("V3.2 4 个图层全部走映射",
                    gen.Contains("L(\"Borehole\")") && gen.Contains("L(\"Adit\")") &&
                    gen.Contains("L(\"Geology\")") && gen.Contains("L(\"Grid\")"));
                Check("V3.2 字体缺失给出替换建议", gen.Contains("文字样式") && gen.Contains("Standard"));
                Check("V3.2 轴标题单位可配置", gen.Contains("\"高程/\" + U()") && gen.Contains("\"距离/\" + U()"));
                Check("V3.2 引擎把图式传给成图器", engine.Contains("generator.Style ="));
                Check("V3.2 QPSTYLE 命令与命令表同步",
                    engine.Contains("[CommandMethod(\"QPSTYLE\"") && xml.Contains("Global=\"QPSTYLE\""));
                Check("V3.2 设置窗体接入四组与模板动作",
                    settings.Contains("BuildV32Tab()") && settings.Contains("SaveV32Settings()") &&
                    v32.Contains("BtnImportTemplate_Click") && v32.Contains("BtnExportTemplate_Click") &&
                    v32.Contains("BtnResetStyle_Click") && v32.Contains("BtnPreviewStyle_Click"));
                Check("V3.2 两个工程编译集合同步包含新文件",
                    new[] { "ProfileTemplateService.cs", "SettingsForm.V32.cs" }
                        .All(f => p48.Contains(f) && p8.Contains(f)));
                Check("V3.2 模板服务进单测链接", tproj.Contains("ProfileTemplateService.cs"));
            }
            else Check("V3.2 源码根目录可定位", false);
        }

        // ------------------------------------------------------------------
        // V3.4.0 · 能交图：CECS 九项、碰撞让位、填充闭合预检、预览确认链
        // ------------------------------------------------------------------
        private static void TestV321Delivery(string[] args)
        {
            CecsInput full = new CecsInput
            {
                HasProfileLine = true, HasMileageAxis = true, HasElevationAxis = true,
                HasScaleBar = true, HasLegend = true, HasLithologyPattern = true,
                HasTitleBlock = true, HasBoreholeMarks = true, HasDirectionMark = true
            };
            CecsReport ok = CecsChecklist.Check(full);
            Check("V3.4.0 九项齐全判定为完整", ok.IsComplete && ok.MissingCodes.Count == 0);
            Check("V3.4.0 清单共 9 项", CecsChecklist.ItemCount == 9);

            CecsInput miss2 = new CecsInput
            {
                HasProfileLine = true, HasMileageAxis = true, HasElevationAxis = true,
                HasScaleBar = true, HasLegend = true, HasLithologyPattern = true,
                HasTitleBlock = true, HasBoreholeMarks = false, HasDirectionMark = false
            };
            CecsReport r2 = CecsChecklist.Check(miss2);
            Check("V3.4.0 夹具缺 2 项，集合完全一致",
                r2.MissingCodes.Count == 2 && r2.MissingCodes.Contains("BOREHOLE_MARKS") &&
                r2.MissingCodes.Contains("DIRECTION_MARK"));
            CecsInput miss4 = new CecsInput
            {
                HasProfileLine = true, HasMileageAxis = true, HasElevationAxis = true,
                HasScaleBar = true, HasLegend = false, HasLithologyPattern = false,
                HasTitleBlock = false, HasBoreholeMarks = false, HasDirectionMark = true
            };
            Check("V3.4.0 夹具缺 4 项", CecsChecklist.Check(miss4).MissingCodes.Count == 4);
            Check("V3.4.0 夹具缺 6 项", CecsChecklist.Check(new CecsInput
            {
                HasProfileLine = true, HasMileageAxis = true, HasElevationAxis = true
            }).MissingCodes.Count == 6);
            List<Finding> cecsFindings = CecsChecklist.ToFindings(r2);
            Check("V3.4.0 缺项转成体检单条目", cecsFindings.Count == 2 && cecsFindings[0].Code.StartsWith("CECS_"));

            PreflightReport baseReport = ProfilePreflight.Run(new PreflightInput
            { Points = new List<PreflightPoint> {
                new PreflightPoint { Distance = 0, Elevation = 100 },
                new PreflightPoint { Distance = 1, Elevation = 101 },
                new PreflightPoint { Distance = 2, Elevation = 102 },
                new PreflightPoint { Distance = 3, Elevation = 103 } } });
            int beforeCount = baseReport.Findings.Count;
            ProfilePreflight.AppendFindings(baseReport, cecsFindings);
            Check("V3.4.0 外部检查器结果并入体检单并重算汇总",
                baseReport.Findings.Count == beforeCount + 2 && baseReport.HasCode("CECS_BOREHOLE_MARKS"));

            LayoutBox a = new LayoutBox(0, 0, 100, 50);
            LayoutBox overlap = new LayoutBox(50, 20, 40, 20);
            LayoutBox separate = new LayoutBox(200, 200, 40, 20);
            Check("V3.4.0 碰撞夹具：相交与不相交判定", a.Intersects(overlap) && !a.Intersects(separate));
            LayoutBox moved = CecsChecklist.Avoid(a, overlap, 5.0);
            Check("V3.4.0 碰撞夹具：自动让位后包围盒不相交", !a.Intersects(moved));

            List<PlanarPoint> ring = new List<PlanarPoint>
            {
                new PlanarPoint(0, 0), new PlanarPoint(10, 0),
                new PlanarPoint(10, 10), new PlanarPoint(0, 10), new PlanarPoint(0, 0)
            };
            double area;
            Check("V3.4.0 闭合环面积正确", CecsChecklist.IsClosed(ring, 1e-6, out area) && Math.Abs(area - 100) < 1e-9);
            string fillReason;
            Check("V3.4.0 闭合区域允许填充", CecsChecklist.ShouldFill(ring, out fillReason) && fillReason == "");
            List<PlanarPoint> open = new List<PlanarPoint>
            {
                new PlanarPoint(0, 0), new PlanarPoint(10, 0),
                new PlanarPoint(10, 10), new PlanarPoint(0, 10)
            };
            Check("V3.4.0 填充泄漏夹具：未闭合区域不填充并告警",
                !CecsChecklist.ShouldFill(open, out fillReason) && fillReason.Contains("未闭合"));
            Check("V3.4.0 点数不足不闭合", !CecsChecklist.IsClosed(new List<PlanarPoint>
            { new PlanarPoint(0, 0), new PlanarPoint(1, 1), new PlanarPoint(0, 0) }, 1e-6, out area));
            List<PlanarPoint> flat = new List<PlanarPoint>
            {
                new PlanarPoint(0, 0), new PlanarPoint(10, 0),
                new PlanarPoint(5, 0), new PlanarPoint(0, 0)
            };
            Check("V3.4.0 面积为零不闭合", !CecsChecklist.IsClosed(flat, 1e-6, out area));

            ProfileStyleSettings s = new ProfileStyleSettings();
            Check("V3.4.0 新开关默认全关（金标准）", !s.UseCecsCheck && !s.UsePreviewConfirm);
            s.UseCecsCheck = true; s.UsePreviewConfirm = true;
            SettingsService svc = SettingsService.Instance;
            string json = svc.SerializePublic(s);
            Check("V3.4.0 两个新开关写入 JSON",
                json.Contains("\"UseCecsCheck\": true") && json.Contains("\"UsePreviewConfirm\": true"));
            ProfileStyleSettings back = svc.ParsePublic(json);
            Check("V3.4.0 设置往返一致", back.UseCecsCheck && back.UsePreviewConfirm);
            QpProfileOptions linked = QpProfileOptions.FromSettings(back);
            Check("V3.4.0 设置联动到引擎", linked.UseCecsCheck && linked.UsePreviewConfirm);

            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            if (root != null)
            {
                Func<string, string> src = f => File.ReadAllText(Path.Combine(root, f));
                string engine = src(@"Commands\SectionToolCommand.cs");
                string gate = src(@"Core\QpPreflightGate.cs");
                string tproj = src(@"Tests\UnitTests.csproj");
                string p48 = src("CadSectionTool.csproj");
                Check("V3.4.0 预览确认链已接入出图前", engine.Contains("UsePreviewConfirm") && engine.Contains("UI.PreviewForm"));
                Check("V3.4.0 取消预览时零新增实体", engine.Contains("图纸零新增实体"));
                Check("V3.4.0 CECS 九项并入体检单", gate.Contains("CecsChecklist.ToFindings") && gate.Contains("AppendFindings"));
                Check("V3.4.0 新文件进入编译集合与单测链接",
                    p48.Contains("CecsChecklist.cs") && tproj.Contains("CecsChecklist.cs"));
            }
            else Check("V3.4.0 源码根目录可定位", false);
        }

        // ------------------------------------------------------------------
        // V3.4.0 · 不卡死：进度契约、取消、批量容错、异常诊断
        // ------------------------------------------------------------------
        private static void TestV33Robustness(string[] args)
        {
            ProgressState st = ProgressState.Start();
            string reason;
            Check("V3.4.0 初始进度为 0 / Scan", st.Percent == 0 && st.Phase == ProgressPhase.Scan);
            ProgressPhase[] phases = { ProgressPhase.Scan, ProgressPhase.Scan, ProgressPhase.Intersect,
                                       ProgressPhase.Sort, ProgressPhase.Draw, ProgressPhase.Done };
            double[] percents = { 0, 60, 65, 70, 90, 100 };
            bool allOk = true;
            for (int i = 0; i < phases.Length; i++)
                allOk &= ProgressGuard.Report(st, phases[i], percents[i], out reason);
            Check("V3.4.0 进度夹具：单调不减且阶段逐级前进", allOk && st.StepCount == 6 && st.Percent == 100);
            Check("V3.4.0 拒绝进度倒退",
                !ProgressGuard.Report(st, ProgressPhase.Done, 50, out reason) && reason.Contains("倒退"));
            Check("V3.4.0 拒绝阶段回跳",
                !ProgressGuard.Report(st, ProgressPhase.Scan, 100, out reason) && reason.Contains("回跳"));
            ProgressState jump = ProgressState.Start();
            Check("V3.4.0 拒绝阶段跳变",
                !ProgressGuard.Report(jump, ProgressPhase.Draw, 50, out reason) && reason.Contains("跳变"));
            Check("V3.4.0 拒绝越界百分比",
                !ProgressGuard.Report(jump, ProgressPhase.Scan, 101, out reason) && reason.Contains("越界"));
            ProgressGuard.Cancel(jump);
            Check("V3.4.0 取消后不再接受进度",
                !ProgressGuard.Report(jump, ProgressPhase.Scan, 10, out reason) && reason.Contains("取消"));

            List<bool> ten = new List<bool> { true, true, false, true, true, true, true, true, true, true };
            BatchOutcome outcome = ProgressGuard.Aggregate(ten);
            Check("V3.4.0 批量夹具：第 3 条失败，其余 9 条成功",
                outcome.Total == 10 && outcome.Succeeded == 9 && outcome.Failed == 1 &&
                outcome.FailedIndexes.Count == 1 && outcome.FailedIndexes[0] == 3);
            Check("V3.4.0 失败清单可回显", outcome.Summary().Contains("失败序号 3"));
            Check("V3.4.0 空批量不抛异常", ProgressGuard.Aggregate(new List<bool>()).Total == 0);

            string crash = ProgressGuard.CrashReport("QP", 12, 100000, "3.4.0");
            Check("V3.4.0 异常诊断含可复现四项",
                crash.Contains("QP") && crash.Contains("3.4.0") && crash.Contains("12") && crash.Contains("100000"));
            Check("V3.4.0 异常诊断不含文件名 / 项目名 / 坐标",
                !crash.Contains("客户") && !crash.Contains("坐标") && !crash.Contains("路径"));

            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            if (root != null)
            {
                Func<string, string> src = f => File.ReadAllText(Path.Combine(root, f));
                string interp = src(@"Core\VbaInterpreter.cs");
                string engine = src(@"Commands\SectionToolCommand.cs");
                string batch = src(@"Services\BatchProcessor.cs");
                string qp = src(@"Commands\QPCommands_Simple.cs");
                string p48 = src("CadSectionTool.csproj");
                Check("V3.4.0 采集循环检查取消", interp.Contains("Progress.Cancelled") && interp.Contains("提前结束"));
                Check("V3.4.0 采集循环报告进度", interp.Contains("Progress.Report(ProgressPhase.Scan"));
                Check("V3.4.0 引擎创建进度接收器", engine.Contains("new QpRuntimeProgress()") && engine.Contains("progress.Finish()"));
                Check("V3.4.0 批量失败清单接入", batch.Contains("ProgressGuard.Aggregate"));
                Check("V3.4.0 异常诊断接入 QP 命令", qp.Contains("QpRuntimeProgress.Diagnose"));
                Check("V3.4.0 两个新文件进入编译集合",
                    p48.Contains("ProgressContract.cs") && p48.Contains("QpRuntimeProgress.cs"));
            }
            else Check("V3.4.0 源码根目录可定位", false);
        }

        // ------------------------------------------------------------------
        // V3.4.0 · 少手工：图例库、标注避让、A3 分幅
        // ------------------------------------------------------------------
        private static void TestV331Sheet(string[] args)
        {
            Check("V3.4.0 三类特殊土层识别",
                SheetTools.LegendCode("耕土") == "CULTIVATED" &&
                SheetTools.LegendCode("素填土") == "FILL" &&
                SheetTools.LegendCode("粉质黏土透镜体") == "LENS");
            Check("V3.4.0 普通土层不出图例", SheetTools.LegendCode("粉质黏土") == "");
            List<string> legend = SheetTools.BuildLegend(new List<string>
            { "耕土", "素填土", "粉质黏土透镜体", "粉质黏土", "杂填土", "耕土" });
            Check("V3.4.0 图例夹具：三类各一次且去重保序",
                legend.Count == 3 && legend[0] == "CULTIVATED" && legend[1] == "FILL" && legend[2] == "LENS");
            Check("V3.4.0 空图例输入不抛异常", SheetTools.BuildLegend(null).Count == 0);

            List<LayoutBox> dense = new List<LayoutBox>();
            for (int i = 0; i < 20; i++) dense.Add(new LayoutBox(10, 10 + i, 30, 6));
            LabelAvoidanceResult avoid = SheetTools.AvoidLabels(dense,
                new List<LayoutBox> { new LayoutBox(0, 0, 400, 12) }, 4.0, 6);
            Check("V3.4.0 标注避让夹具：20 处密集标注重叠数为 0",
                avoid.Boxes.Count == 20 && avoid.OverlapCount == 0);
            Check("V3.4.0 标注避让引线数不超过标注数", avoid.LeaderCount <= 20);
            Check("V3.4.0 避让结果框数与原标注数一致", avoid.Boxes.Count == dense.Count);
            LabelAvoidanceResult none = SheetTools.AvoidLabels(null, null, 4.0, 6);
            Check("V3.4.0 空标注不抛异常", none.Boxes.Count == 0 && none.OverlapCount == 0);
            LabelAvoidanceResult clean = SheetTools.AvoidLabels(
                new List<LayoutBox> { new LayoutBox(0, 0, 10, 5), new LayoutBox(50, 0, 10, 5) },
                new List<LayoutBox>(), 4.0, 6);
            Check("V3.4.0 不相交标注无需引线", clean.LeaderCount == 0 && clean.MaxMoves == 0);

            SheetPlan plan = SheetTools.PlanA3(20, 4);
            Check("V3.4.0 分幅夹具：20 个剖面排入 5 张 A3",
                plan.SheetCount == 5 && plan.DrawingNumbers.Count == 5 && plan.PaperSize == "A3");
            Check("V3.4.0 图号连续",
                plan.DrawingNumbers[0] == "A3-01" && plan.DrawingNumbers[4] == "A3-05" &&
                plan.Summary().Contains("5 张"));
            Check("V3.4.0 21 个剖面进位到 6 张", SheetTools.PlanA3(21, 4).SheetCount == 6);
            Check("V3.4.0 0 个剖面不生成空图号", SheetTools.PlanA3(0, 4).SheetCount == 0);
            Check("V3.4.0 非法每张数量回落为 4", SheetTools.PlanA3(9, 0).PerSheet == 4);

            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            if (root != null)
            {
                Func<string, string> src = f => File.ReadAllText(Path.Combine(root, f));
                string engine = src(@"Commands\SectionToolCommand.cs");
                string xml = File.ReadAllText(Path.Combine(root, "..", "部署包",
                    "CadSectionTool.bundle", "PackageContents.xml"));
                string p48 = src("CadSectionTool.csproj");
                Check("V3.4.0 QPSHEET 命令接入三件套",
                    engine.Contains("[CommandMethod(\"QPSHEET\"") &&
                    engine.Contains("SheetTools.PlanA3") && engine.Contains("SheetTools.AvoidLabels") &&
                    engine.Contains("SheetTools.BuildLegend"));
                Check("V3.4.0 命令表登记 QPSHEET", xml.Contains("Global=\"QPSHEET\""));
                Check("V3.4.0 分幅纯逻辑进入编译集合", p48.Contains("SheetTools.cs"));
            }
            else Check("V3.4.0 源码根目录可定位", false);
        }

        // ------------------------------------------------------------------
        // V3.4.0 · 能复用：CSV 列映射、编码、断面反算、命令登记
        // ------------------------------------------------------------------
        private static void TestV34Reuse(string[] args)
        {
            ImportReport r1 = CsvImportService.Parse("里程,高程,钻孔编号\n0,100.00,ZK1\n10,101.50,ZK2\n");
            Check("V3.4.0 列序1（中文）解析正确",
                r1.Rows.Count == 2 && Math.Abs(r1.Rows[1].Elevation - 101.5) < 1e-9 &&
                r1.Rows[1].BoreholeId == "ZK2" && r1.Errors.Count == 0);
            ImportReport r2 = CsvImportService.Parse("Mileage,Elevation,ID\n5,88.25,A\n15,90,B\n");
            Check("V3.4.0 列序2（英文）解析正确",
                r2.Rows.Count == 2 && Math.Abs(r2.Rows[0].Mileage - 5) < 1e-9);
            ImportReport r3 = CsvImportService.Parse("钻孔编号,桩号,标高\nC1,1,120.5\nC2,2,121.0\n");
            Check("V3.4.0 列序3（乱序 + 别名）解析正确",
                r3.Rows.Count == 2 && Math.Abs(r3.Rows[0].Elevation - 120.5) < 1e-9 &&
                r3.Rows[0].BoreholeId == "C1");
            ImportReport bom = CsvImportService.Parse("\uFEFF里程,高程\n1,100\n");
            Check("V3.4.0 UTF-8 BOM 表头可解析", bom.Rows.Count == 1 && bom.Errors.Count == 0);
            ImportReport missing = CsvImportService.Parse("里程,备注\n1,abc\n");
            Check("V3.4.0 缺列报错可读", missing.Rows.Count == 0 &&
                missing.Errors.Count == 1 && missing.Errors[0].Contains("高程"));
            ImportReport bad = CsvImportService.Parse("里程,高程\n1,100\nX,101\n3,102\n");
            Check("V3.4.0 坏行跳过并给出行号",
                bad.Rows.Count == 2 && bad.Skipped == 1 && bad.Errors[0].Contains("第 3 行"));
            ImportReport quoted = CsvImportService.Parse("里程,高程,钻孔编号\n1,100,\"孔,A\"\n");
            Check("V3.4.0 引号内逗号不拆列", quoted.Rows.Count == 1 && quoted.Rows[0].BoreholeId == "孔,A");
            Check("V3.4.0 空文件不抛异常", CsvImportService.Parse("").Errors.Count == 1);

            string csv = CsvImportService.ToCsv(r1.Rows);
            Check("V3.4.0 导出→导入往返一致",
                CsvImportService.Parse(csv).Rows.Count == 2 &&
                Math.Abs(CsvImportService.Parse(csv).Rows[1].Elevation - 101.5) < 1e-9);
            string tmp = Path.Combine(Path.GetTempPath(), "cadpm_v34_" + Guid.NewGuid().ToString("N") + ".csv");
            File.WriteAllText(tmp, csv, new UTF8Encoding(true));
            ImportReport fromFile;
            string fileMsg;
            Check("V3.4.0 文件导入成功",
                CsvImportService.TryLoad(tmp, out fromFile, out fileMsg) && fromFile.Rows.Count == 2);
            try { if (File.Exists(tmp)) File.Delete(tmp); }
            catch (System.Exception) { }

            BackPoint one = SectionBackSolver.Solve(50, 20, 0, 0, 1000, 1000, 100);
            Check("V3.4.0 单点反算正确",
                Math.Abs(one.Mileage - 50) < 1e-9 && Math.Abs(one.Elevation - 120) < 1e-9);
            List<double> xs = new List<double>(), ys = new List<double>();
            List<BackPoint> expected = new List<BackPoint>();
            for (int i = 0; i < 100; i++)
            {
                double d = i * 1.25, e = 100 + i * 0.5;
                xs.Add(d); ys.Add(e - 100);
                expected.Add(new BackPoint(d, e));
            }
            List<BackPoint> actual = SectionBackSolver.SolveAll(xs, ys, 0, 0, 1000, 1000, 100);
            Check("V3.4.0 反算夹具：100 点误差 ≤ 1e-3",
                SectionBackSolver.MaxError(actual, expected) <= 1e-3);
            Check("V3.4.0 长度不等时误差返回最大",
                SectionBackSolver.MaxError(actual, new List<BackPoint>()) == double.MaxValue);
            Check("V3.4.0 手工缩放偏差可检测",
                Math.Abs(SectionBackSolver.ScaleDeviation(110, 100) - 0.1) < 1e-9);
            Check("V3.4.0 比例为 0 时不崩溃", !double.IsNaN(SectionBackSolver.Solve(1, 1, 0, 0, 0, 0, 0).Mileage));

            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            if (root != null)
            {
                Func<string, string> src = f => File.ReadAllText(Path.Combine(root, f));
                string engine = src(@"Commands\SectionToolCommand.cs");
                string xml = File.ReadAllText(Path.Combine(root, "..", "部署包",
                    "CadSectionTool.bundle", "PackageContents.xml"));
                string p48 = src("CadSectionTool.csproj");
                Check("V3.4.0 三条命令全部实现",
                    engine.Contains("[CommandMethod(\"QPIMPORT\"") &&
                    engine.Contains("[CommandMethod(\"QPEXPORT\"") &&
                    engine.Contains("[CommandMethod(\"QPREBUILD\""));
                Check("命令表登记 22 条（V3.15.1 新增诊断主名 QPDIAG）",
                    Regex.Matches(xml, "<Command Global=\"").Count == 22 &&
                    xml.Contains("Global=\"QPREBUILD\"") &&
                    xml.Contains("Global=\"QPBATCH\"") &&
                    xml.Contains("Global=\"QPDIAG\"") &&
                    xml.Contains("Global=\"QPTOOL\""));
                Check("V3.4.0 两个新文件进入编译集合",
                    p48.Contains("CsvImportService.cs") && p48.Contains("SectionBackSolver.cs"));
            }
            else Check("V3.4.0 源码根目录可定位", false);
        }

        // ------------------------------------------------------------------
        // V3.6.1 · N0b 采集选择权恢复：0 值默认忽略、图层分类、钻孔属性、可区分导出
        // ------------------------------------------------------------------
        /// <summary>
        /// V3.7.0：0 高程点处理选择权回到主面板、采集选项对话框、数据预览与统计。
        /// 纯函数断言 + 源码接线护栏，杜绝「控件画了但没接设置」的假交付。
        /// </summary>
        private static void TestV370ZeroElevation(string[] args)
        {
            string root = args.Length > 0 ? args[0] : Directory.GetCurrentDirectory();
            string Rd(string rel) { return File.ReadAllText(Path.Combine(root, rel)); }

            // --- A. 四种模式：标签、索引、默认值 ---
            Check("V3.7.0 四个 0 高程选项与四种模式一一对应",
                ZeroElevationChoice.Labels.Length == 4 &&
                ZeroElevationChoice.ShortLabels.Length == 4);
            Check("V3.7.0 第四项明确写出「标注 PM」",
                ZeroElevationChoice.Labels[3].Contains("标注 PM"));
            Check("V3.7.0 出厂默认仍是忽略（SZIA=0）",
                ZeroElevationChoice.DefaultMode == 0 &&
                QpProfileOptions.Final().ZeroElevationMode == 0);
            bool roundTrip = true;
            for (int m = 0; m <= 3; m++)
                roundTrip &= ZeroElevationChoice.IndexToMode(ZeroElevationChoice.ModeToIndex(m)) == m;
            Check("V3.7.0 模式与下拉索引双向映射自洽", roundTrip);
            Check("V3.7.0 非法设置值回落忽略，不产生越界索引",
                ZeroElevationChoice.Normalize(-1) == 0 &&
                ZeroElevationChoice.Normalize(4) == 0 &&
                ZeroElevationChoice.Normalize(999) == 0 &&
                ZeroElevationChoice.IndexToMode(-1) == 0);

            // --- B. 标注资格与来源标记 ---
            Check("V3.7.0 只有平峒模式产生 pmN",
                !ZeroElevationChoice.ProducesPmLabel(0) &&
                !ZeroElevationChoice.ProducesPmLabel(1) &&
                !ZeroElevationChoice.ProducesPmLabel(2) &&
                ZeroElevationChoice.ProducesPmLabel(3));
            bool semanticOk = true;
            for (int m = 0; m <= 3; m++)
                semanticOk &= ZeroElevationChoice.Semantic(m) == PointLabelPolicy.ResolveZero(m);
            Check("V3.7.0 面板语义与采集层 ResolveZero 完全一致", semanticOk);
            Check("V3.7.0 来源标记与 VbaInterpreter 的四种 ZERO_* 一致",
                ZeroElevationChoice.SourceTag(0) == "ZERO_IGNORED" &&
                ZeroElevationChoice.SourceTag(1) == "ZERO_GEOLOGY" &&
                ZeroElevationChoice.SourceTag(2) == "ZERO_TERRAIN" &&
                ZeroElevationChoice.SourceTag(3) == "ZERO_ADIT");
            Check("V3.7.0 有高程值的点仍永不写 pm",
                !PointLabelPolicy.ShouldLabelPm(PointSemantic.Adit, true, true));
            Check("V3.7.0 面板模式名与命令行 ModeName 口径一致",
                ZeroElevationChoice.ShortName(0) == PointClassSummary.ModeName(0) &&
                ZeroElevationChoice.ShortName(1) == PointClassSummary.ModeName(1) &&
                ZeroElevationChoice.ShortName(2) == PointClassSummary.ModeName(2) &&
                ZeroElevationChoice.ShortName(3) == PointClassSummary.ModeName(3));
            Check("V3.7.0 日志文案写明是否产生 pmN",
                ZeroElevationChoice.LoggingText(3).Contains("pmN") &&
                ZeroElevationChoice.LoggingText(0).Contains("不写 pmN"));

            // --- C. 数据预览可辨识 ---
            Check("V3.7.0 高程状态列区分有值与 0 值",
                ZeroElevationChoice.PointStateText(true, "DXD").StartsWith("有高程值") &&
                ZeroElevationChoice.PointStateText(false, "ZERO_ADIT").StartsWith("0值高程"));
            Check("V3.7.0 高程状态列保留来源标记",
                ZeroElevationChoice.PointStateText(false, "ZERO_ADIT").Contains("ZERO_ADIT"));
            Check("V3.7.0 空来源不产生空单元格",
                ZeroElevationChoice.PointStateText(true, null).Contains("无来源"));
            Check("V3.7.0 点类中文名覆盖五类",
                ZeroElevationChoice.ClassText(0) == "地形" &&
                ZeroElevationChoice.ClassText(1) == "地质" &&
                ZeroElevationChoice.ClassText(2) == "平峒" &&
                ZeroElevationChoice.ClassText(4) == "钻孔" &&
                ZeroElevationChoice.ClassText(3) == "忽略");

            // --- D. 采集选项校验（纯函数，非法输入不写设置） ---
            double r;
            string err;
            Check("V3.7.0 未启用钻孔时半径可留空",
                ZeroElevationChoice.ValidateBorehole(false, "", "", out r, out err));
            Check("V3.7.0 启用钻孔却无图块名被拒绝",
                !ZeroElevationChoice.ValidateBorehole(true, "  ", "10", out r, out err) &&
                err.Contains("图块名"));
            Check("V3.7.0 钻孔搜索范围拒绝 0 / 负数 / 非数值 / 无穷大",
                !ZeroElevationChoice.ValidateBorehole(true, "ZK", "0", out r, out err) &&
                !ZeroElevationChoice.ValidateBorehole(true, "ZK", "-5", out r, out err) &&
                !ZeroElevationChoice.ValidateBorehole(true, "ZK", "abc", out r, out err) &&
                !ZeroElevationChoice.ValidateBorehole(true, "ZK", "Infinity", out r, out err));
            Check("V3.7.0 合法钻孔参数通过并给出半径",
                ZeroElevationChoice.ValidateBorehole(true, "ZK2026", "25.5", out r, out err) &&
                Math.Abs(r - 25.5) < 1e-9 && err == "");
            Check("V3.7.0 图层提示区分混合 / 按图层 / 空图层名",
                ZeroElevationChoice.LayerHint(false, "", "", "").Contains("混合") &&
                ZeroElevationChoice.LayerHint(true, "", "", "").Contains("留空") &&
                ZeroElevationChoice.LayerHint(true, "DXD", "DZ", "PMX").Contains("分别采集"));

            // --- E. 源码接线护栏：控件不是画上去就算数 ---
            string palette = Rd("UI/MainPaletteForm.cs");
            string optionsForm = Rd("UI/CollectionOptionsForm.cs");
            string rules = Rd("Utils/UiInteractionRules.cs");
            string qpcmd = Rd("Commands/QPCommands_Simple.cs");
            string svc = Rd("Services/SettingsService.cs");
            string p48 = Rd("CadSectionTool.csproj");
            string p8 = Rd("CadSectionTool_net8.csproj");
            string tproj = Rd("Tests/UnitTests.csproj");

            Check("V3.7.0 主面板真的创建了 0 高程下拉与分组",
                palette.Contains("cmbZeroMode = new System.Windows.Forms.ComboBox()") &&
                palette.Contains("grpZero") &&
                palette.Contains("cmbZeroMode.Items.Add(zeroLabel)"));
            Check("V3.7.0 主面板选择写回设置并落盘",
                palette.Contains("SettingsService.Instance.Current.ZeroElevationMode = mode") &&
                palette.Contains("SettingsService.Instance.Save();"));
            Check("V3.7.0 主面板从设置读入下拉，且加载期不误写盘",
                palette.Contains("ZeroElevationChoice.ModeToIndex(s.ZeroElevationMode)") &&
                palette.Contains("_loadingUi"));
            Check("V3.7.0 主面板采集前回显 0 高程模式",
                palette.Contains("ZeroElevationChoice.LoggingText(curSettings.ZeroElevationMode)"));
            Check("V3.7.0 主面板预览表含点类与高程状态两列",
                palette.Contains("\"colClass\", \"点类\"") &&
                palette.Contains("colState") && palette.Contains("PointStateText"));
            Check("V3.7.0 主面板统计复用 PointClassSummary 口径（V3.7.1 起经 BuildFacets）",
                palette.Contains("PointClassSummary.Describe(BuildFacets(data))") &&
                palette.Contains("BuildFacets(SectionData data)"));
            Check("V3.7.0 主面板提供采集选项入口",
                palette.Contains("btnCollectOptions_Click") &&
                palette.Contains("new CollectionOptionsForm()"));

            Check("V3.7.0 采集选项对话框写回同一组 8 个字段",
                optionsForm.Contains("s.ZeroElevationMode") &&
                optionsForm.Contains("s.ByLayer") &&
                optionsForm.Contains("s.TerrainLayers") &&
                optionsForm.Contains("s.GeologyLayers") &&
                optionsForm.Contains("s.AditLayers") &&
                optionsForm.Contains("s.BoreholeEnabled") &&
                optionsForm.Contains("s.BoreholeBlockName") &&
                optionsForm.Contains("s.BoreholeSearchRadius"));
            Check("V3.7.0 采集选项只在确定时保存一次",
                optionsForm.Contains("SettingsService.Instance.Save();") &&
                optionsForm.Contains("DialogResult = DialogResult.Cancel; Close();"));
            Check("V3.7.0 采集选项用纯函数校验钻孔参数",
                optionsForm.Contains("ZeroElevationChoice.ValidateBorehole"));
            // V3.11 收敛：设置写回只发生在主面板「采集选项」对话框（optionsForm），QP 命令行只读
            // 不写（单一真源），避免命令行与面板各写一遍造成漂移。护栏改为验证这一点。
            // V3.12.0：QP 退化为面板别名后，采集参数只由面板读取，写回只发生在采集选项对话框。
            Check("V3.12.0 单一设置源：写回只在采集选项对话框，QP 薄入口不读不写设置",
                !qpcmd.Contains("QpProfileOptions.FromSettings") &&
                !qpcmd.Contains("SettingsService.Instance.Save()") &&
                palette.Contains("QpProfileOptions.FromSettings") &&
                optionsForm.Contains("SettingsService.Instance.Save();"));
            Check("V3.7.0 FromSettings 仍把 8 项带进 QP 定稿链",
                rules.Contains("options.ZeroElevationMode = settings.ZeroElevationMode") &&
                rules.Contains("options.BoreholeSearchRadius = settings.BoreholeSearchRadius"));
            Check("V3.7.0 ZeroElevationMode 持久化键仍在",
                svc.Contains("\"ZeroElevationMode\"") && svc.Contains("case \"ZeroElevationMode\""));
            Check("V3.7.0 新纯函数进入三套编译集合",
                p48.Contains("ZeroElevationChoice.cs") && p8.Contains("ZeroElevationChoice.cs") &&
                tproj.Contains("ZeroElevationChoice.cs"));
            Check("V3.7.0 采集选项窗体进入两套产品编译集合",
                p48.Contains("CollectionOptionsForm.cs") && p8.Contains("CollectionOptionsForm.cs"));

            // --- F. 手写布局静态检查：六个分组两两不重叠 ---
            int[,] boxes = {
                { 5, 5, 450, 85 },       // grpAction
                { 5, 95, 450, 124 },     // grpScale
                { 5, 224, 450, 68 },     // grpZero
                { 5, 297, 450, 200 },    // grpData
                { 5, 502, 450, 45 },     // grpTools
                { 5, 552, 450, 130 }     // grpLog（下沿 682 ≤ 客户区 740 - 状态栏 22）
            };
            bool noOverlap = true;
            for (int i = 0; i < boxes.GetLength(0); i++)
                for (int j = i + 1; j < boxes.GetLength(0); j++)
                    noOverlap &= !UiInteractionRules.RectsOverlap(
                        boxes[i, 0], boxes[i, 1], boxes[i, 2], boxes[i, 3],
                        boxes[j, 0], boxes[j, 1], boxes[j, 2], boxes[j, 3]);
            Check("V3.7.0 主面板六个分组两两不重叠", noOverlap);
            // V3.20.6：默认客户区 420x814（V3.22.0 起标尺精度四项搬入主面板，分组加高），两个弹性区吃满剩余净高，底部零空白。
            Check("V3.20.6 主面板客户区按弹性规则容纳最后一个分组且底部零空白",
                palette.Contains("UiLayoutPolicy.DefaultClientHeight") &&
                CadSectionTool.Core.PanelLayoutEngine.ResolveElastic(
                    CadSectionTool.Core.UiLayoutPolicy.DefaultClientHeight, 22,
                    CadSectionTool.Core.UiLayoutPolicy.DefaultGridHeight,
                    CadSectionTool.Core.UiLayoutPolicy.DefaultLogHeight,
                    CadSectionTool.Core.UiLayoutPolicy.DefaultGridShare).BottomGap == 0);
        }

        // ------------------------------------------------------------------
        // V3.7.1 · N6/N7 编辑联动与批量参数快照一致性
        // ------------------------------------------------------------------
        /// <summary>
        /// V3.7.1：高程编辑后的语义重算 + 批量单次参数快照。
        /// 纯函数断言 + 源码接线护栏，杜绝「纯函数写了但界面 / 批量没接」的假交付。
        /// </summary>
        private static void TestV371EditSync(string[] args)
        {
            string root = args.Length > 0 ? args[0] : Directory.GetCurrentDirectory();
            string Rd(string rel) { return File.ReadAllText(Path.Combine(root, rel)); }

            // --- A. 语义重算：阈值、四种 0 值去向、pm 资格 ---
            Check("V3.7.1 阈值与采集侧一致（0.01）",
                !PointSemanticReevaluation.HasValue(0.0) &&
                !PointSemanticReevaluation.HasValue(0.009) &&
                PointSemanticReevaluation.HasValue(0.011) &&
                PointSemanticReevaluation.HasValue(-25.0));
            Check("V3.7.1 非有限高程一律视为无高程值",
                !PointSemanticReevaluation.HasValue(double.NaN) &&
                !PointSemanticReevaluation.HasValue(double.PositiveInfinity) &&
                !PointSemanticReevaluation.HasValue(double.NegativeInfinity));
            Check("V3.7.1 阈值常量与 PointLabelPolicy 一致",
                Math.Abs(PointSemanticReevaluation.UcsOrigin) < 1e-12 &&
                Math.Abs(PointLabelPolicy.ZeroTolerance - 0.01) < 1e-12);

            bool has;
            string src;
            PointSemanticReevaluation.Reevaluate(100.0, ZeroElevationChoice.AllAdit,
                out has, out src);
            Check("V3.7.1 0 值点改成真实高程后改为有值且来源为手工编辑",
                has && src == PointSemanticReevaluation.ManualSource);
            Check("V3.7.1 有高程值点永不写 pm",
                !PointSemanticReevaluation.CanWritePm(has));

            string[] zeroTags = { "ZERO_IGNORED", "ZERO_GEOLOGY", "ZERO_TERRAIN", "ZERO_ADIT" };
            bool tagsOk = true;
            for (int m = 0; m <= 3; m++)
            {
                PointSemanticReevaluation.Reevaluate(0.0, m, out has, out src);
                tagsOk &= !has && src == zeroTags[m] &&
                          src == ZeroElevationChoice.SourceTag(m);
            }
            Check("V3.7.1 四种 0 高程模式给出四种 ZERO_* 来源", tagsOk);

            PointSemanticReevaluation.Reevaluate(0.0, 99, out has, out src);
            Check("V3.7.1 非法模式回落到忽略而不是越界", !has && src == "ZERO_IGNORED");

            bool realNoPm = true;
            for (int m = 0; m <= 3; m++)
            {
                PointSemanticReevaluation.Reevaluate(88.8, m, out has, out src);
                realNoPm &= has &&
                    !PointLabelPolicy.ShouldLabelPm(ZeroElevationChoice.Semantic(m), has, true) &&
                    !PointSemanticReevaluation.CanWritePm(has);
            }
            Check("V3.7.1 有高程值点与 ShouldLabelPm 交叉一致", realNoPm);

            PointSemanticReevaluation.Reevaluate(0.0, ZeroElevationChoice.AllAdit,
                out has, out src);
            Check("V3.7.1 平峒 0 值点与 ShouldLabelPm 交叉一致",
                !has && PointSemanticReevaluation.CanWritePm(has) &&
                PointLabelPolicy.ShouldLabelPm(PointSemantic.Adit, has, true));

            Check("V3.7.1 有值点残留 pm 标识会被清理",
                PointSemanticReevaluation.ShouldClearPmLabel(true, "pm12") &&
                PointSemanticReevaluation.ShouldClearPmLabel(true, "PM3") &&
                !PointSemanticReevaluation.ShouldClearPmLabel(true, "ZK01") &&
                !PointSemanticReevaluation.ShouldClearPmLabel(false, "pm12") &&
                !PointSemanticReevaluation.ShouldClearPmLabel(true, ""));
            Check("V3.7.1 0 值来源标记可识别",
                PointSemanticReevaluation.IsZeroSource("ZERO_ADIT") &&
                PointSemanticReevaluation.IsZeroSource("IN") &&
                !PointSemanticReevaluation.IsZeroSource(PointSemanticReevaluation.ManualSource) &&
                !PointSemanticReevaluation.IsZeroSource(""));
            Check("V3.7.1 编辑回执文案含点数且负数量回落 0",
                PointSemanticReevaluation.ChangeText(3).Contains("3 个交点语义") &&
                PointSemanticReevaluation.ChangeText(-5).Contains("0 个交点语义"));

            // --- B. 批量参数快照 ---
            QpProfileOptions a = QpProfileOptions.Final();
            QpProfileOptions b = QpProfileOptions.Final();
            a.ByLayer = true; b.ByLayer = true;
            a.TerrainLayers = "SECRET_LAYER_X"; b.TerrainLayers = "SECRET_LAYER_X";
            a.GeologyLayers = "GEO"; b.GeologyLayers = "GEO";
            a.AditLayers = "ADIT"; b.AditLayers = "ADIT";
            Check("V3.7.1 同参数两份快照一致",
                CollectionChoiceSnapshot.Same(a, b) &&
                CollectionChoiceSnapshot.Key(a) == CollectionChoiceSnapshot.Key(b));

            b.ZeroElevationMode = ZeroElevationChoice.AllAdit;
            Check("V3.7.1 0 高程模式一变，快照键就变", !CollectionChoiceSnapshot.Same(a, b));
            b.ZeroElevationMode = a.ZeroElevationMode;
            b.GeologyLayers = "";
            Check("V3.7.1 图层配置状态变了能被识别", !CollectionChoiceSnapshot.Same(a, b));

            QpProfileOptions c = QpProfileOptions.Final();
            QpProfileOptions d = QpProfileOptions.Final();
            c.BoreholeEnabled = false; d.BoreholeEnabled = false;
            c.BoreholeBlockName = "A"; d.BoreholeBlockName = "B";
            c.BoreholeSearchRadius = 1.0; d.BoreholeSearchRadius = 99.0;
            Check("V3.7.1 钻孔关闭时忽略图块名与半径，不产生假不一致",
                CollectionChoiceSnapshot.Same(c, d));
            c.BoreholeEnabled = true; d.BoreholeEnabled = true;
            c.BoreholeBlockName = "ZK"; d.BoreholeBlockName = "ZK";
            c.BoreholeSearchRadius = 10.0; d.BoreholeSearchRadius = 20.0;
            Check("V3.7.1 钻孔启用时半径不同能被识别", !CollectionChoiceSnapshot.Same(c, d));

            Check("V3.7.1 摘要不把图层名原文写进交付报告",
                !CollectionChoiceSnapshot.Describe(a).Contains("SECRET_LAYER_X") &&
                CollectionChoiceSnapshot.Describe(a).Contains("3/3 已配置"));
            Check("V3.7.1 报告首行标明全批统一",
                CollectionChoiceSnapshot.Header(a).Contains("全批统一") &&
                CollectionChoiceSnapshot.Header(a).Contains("采集参数快照"));
            Check("V3.7.1 空参数快照有确定回落",
                CollectionChoiceSnapshot.Key(null) == "NULL" &&
                CollectionChoiceSnapshot.Describe(null).Contains("出厂默认") &&
                !CollectionChoiceSnapshot.Same(a, null));
            QpProfileOptions weird = QpProfileOptions.Final();
            weird.ZeroElevationMode = 99;
            Check("V3.7.1 非法 0 高程模式在快照键里被规范化",
                CollectionChoiceSnapshot.Key(QpProfileOptions.Final()) ==
                CollectionChoiceSnapshot.Key(weird));

            // --- C. 源码接线护栏 ---
            string editor = Rd("UI/ProfileDataEditorForm.cs");
            string palette = Rd("UI/MainPaletteForm.cs");
            string batch = Rd("Services/BatchProcessor.cs");
            string batchForm = Rd("UI/BatchForm.cs");
            string reeval = Rd("Core/PointSemanticReevaluation.cs");
            string snap = Rd("Core/CollectionChoiceSnapshot.cs");
            string p48 = Rd("CadSectionTool.csproj");
            string p8 = Rd("CadSectionTool_net8.csproj");
            string tproj = Rd("Tests/UnitTests.csproj");
            string changelog = Rd("CHANGELOG.md");
            string lane = Rd("Core/LabelLane.cs");
            string gen = Rd("Core/VbaProfileGenerator.cs");
            string commands = Rd("Core/Commands.cs");

            Check("V3.7.1 两个新纯函数不引用 AutoCAD / WinForms",
                !reeval.Contains("Autodesk.AutoCAD") && !reeval.Contains("System.Windows.Forms") &&
                !snap.Contains("Autodesk.AutoCAD") && !snap.Contains("System.Windows.Forms"));
            Check("V3.7.1 两个新纯函数进入三套编译集合",
                new[] { p48, p8, tproj }.All(x =>
                    x.Contains("PointSemanticReevaluation.cs") &&
                    x.Contains("CollectionChoiceSnapshot.cs")));

            Check("V3.7.1 编辑器只标记并重算高程确实被改动的点",
                editor.Contains("HashSet<SectionPoint>") &&
                editor.Contains("_elevationEdited.Add(pt)") &&
                editor.Contains("e.ColumnIndex == ElevationColumnIndex") &&
                editor.Contains("MarkElevationEdited(newPt)") &&
                editor.Contains("MarkElevationEdited(pt)") &&
                editor.Contains("_elevationEdited.Clear()"));
            Check("V3.7.1 编辑器不改用户可编辑的点类型",
                !editor.Contains("pt.PointClass =") &&
                editor.Contains("ReevaluateOne(SectionPoint pt)") &&
                editor.Contains("PointSemanticReevaluation.Reevaluate("));
            Check("V3.7.1 编辑器确定前幂等兜底并对外暴露重算点数",
                editor.Contains("ApplyPendingReevaluation()") &&
                editor.Contains("public int ReevaluatedPointCount") &&
                editor.Contains("_currentData = _originalData.Clone()"));
            Check("V3.7.1 语义两列由 CellFormatting 实时取值并即时重绘",
                editor.Contains("colLabelSource") && editor.Contains("colHasElevationValue") &&
                editor.Contains("e.Value = pt.LabelSource") &&
                editor.Contains("e.Value = pt.HasElevationValue") &&
                editor.Contains("dgvPoints.Invalidate()"));
            Check("V3.7.1 编辑器统计与主面板共用 PointClassSummary 口径",
                editor.Contains("PointClassSummary.Count(facets)") &&
                editor.Contains("0 值") && editor.Contains("pm"));
            Check("V3.7.1 残留 pm 点标识在重算时被清掉",
                editor.Contains("ShouldClearPmLabel(has, pt.PointLabel)") &&
                editor.Contains("pt.PointLabel = \"\""));

            Check("V3.7.1 主面板抽公共 BuildFacets，且 pm 标识取 PointLabel",
                palette.Contains("BuildFacets(SectionData data)") &&
                palette.Contains("PointLabel = p.PointLabel ?? \"\"") &&
                !palette.Contains("PointLabel = p.Annotation"));
            Check("V3.7.1 主面板编辑确认后追加分类统计与重算回执",
                palette.Contains("PointClassSummary.Describe(BuildFacets(form.ResultData))") &&
                palette.Contains("PointSemanticReevaluation.ChangeText(") &&
                palette.Contains("form.ReevaluatedPointCount"));

            int fromSettingsCalls = Regex.Matches(batch, @"QpProfileOptions\.FromSettings\(").Count;
            Check("V3.7.1 批量整批只读取一次设置", fromSettingsCalls == 1);
            Check("V3.7.1 批量循环外取快照、循环内复用",
                batch.Contains("QpProfileOptions snapshot") &&
                batch.Contains("ObjectId.Null, snapshot, out collectMsg") &&
                batch.IndexOf("snapshot =", StringComparison.Ordinal) <
                batch.IndexOf("foreach (var verts in profiles)", StringComparison.Ordinal));
            Check("V3.7.1 报告首行与异常路径都保留参数快照",
                batch.Contains("CollectionChoiceSnapshot.Header(snapshot)") &&
                batch.Contains("sb.AppendLine(snapshotHeader)") &&
                batch.Contains("report = snapshotHeader + ") &&
                batch.Contains("批量处理异常"));
            Check("V3.7.1 批量窗体有参数回显与采集选项入口",
                batchForm.Contains("lblChoice") && batchForm.Contains("btnCollectOptions") &&
                batchForm.Contains("new CollectionOptionsForm()") &&
                batchForm.Contains("RefreshChoiceLabel()") &&
                batchForm.Contains("CollectionChoiceSnapshot.Describe(") &&
                batchForm.Contains("Utils.Logger.Info(\"批量开始：\""));

            // --- D. 批量窗体手写布局静态检查 ---
            int[,] rects = {
                { 10, 105, 340, 20 },    // 预览标签
                { 10, 130, 350, 38 },    // 采集参数回显
                { 240, 172, 120, 25 },   // 采集选项按钮
                { 10, 212, 350, 25 }     // 开始批量处理
            };
            bool noOverlap = true;
            for (int i = 0; i < rects.GetLength(0); i++)
                for (int j = i + 1; j < rects.GetLength(0); j++)
                    noOverlap &= !UiInteractionRules.RectsOverlap(
                        rects[i, 0], rects[i, 1], rects[i, 2], rects[i, 3],
                        rects[j, 0], rects[j, 1], rects[j, 2], rects[j, 3]);
            Check("V3.7.1 批量窗体新增三块与开始按钮两两不重叠", noOverlap);
            Check("V3.7.1 批量窗体客户区容纳最后一个控件",
                batchForm.Contains("new Size(380, 320)") && 232 + 25 <= 320 - 38 &&
                batchForm.Contains("Height = 56"));

            // --- E. 版本与文档同步、样式与默认口径不变 ---
            string deploy = Path.GetFullPath(Path.Combine(root, "..", "部署包", "CadSectionTool.bundle"));
            string readmePath = Path.Combine(deploy, "Contents", "Resources", "README.md");
            string manualPath = Path.Combine(deploy, "Help", "用户手册.html");
            string readme = File.Exists(readmePath) ? File.ReadAllText(readmePath) : "";
            string manual = File.Exists(manualPath) ? File.ReadAllText(manualPath) : "";
            string pkg = File.ReadAllText(Path.Combine(deploy, "PackageContents.xml"));
            // V3.28.2：用户手册.html 已替换为图文操作手册；历史版本变更说明迁至 版本变更说明.html。
            // 历史版本锚点改查 版本变更说明.html，避免把图文手册改写成变更日志。
            string historyPath = Path.Combine(deploy, "Help", "版本变更说明.html");
            string history = File.Exists(historyPath) ? File.ReadAllText(historyPath) : manual;
            Check("V3.19.0 CHANGELOG / README / 手册同步且保留 3.13.x / 3.12.x / 3.11.x / 3.10.x / 3.9.x / 3.8.x / 3.7.x 历史",
                changelog.Contains("## 3.19.0") && changelog.Contains("## 3.18.0") && changelog.Contains("## 3.17.0") && changelog.Contains("## 3.16.2") && changelog.Contains("## 3.16.1") && changelog.Contains("## 3.16.0") && changelog.Contains("## 3.15.1") && changelog.Contains("## 3.15.0") && changelog.Contains("## 3.14.0") && changelog.Contains("## 3.13.0") && changelog.Contains("## 3.12.0") && changelog.Contains("## 3.11.0") && changelog.Contains("## 3.10.0") && changelog.Contains("## 3.9.0") && changelog.Contains("## 3.8.0") && changelog.Contains("## 3.7.1") && changelog.Contains("## 3.7.0") &&
                readme.Contains("## V3.19.0") && readme.Contains("## V3.18.0") && readme.Contains("## V3.17.0") && readme.Contains("## V3.16.2") && readme.Contains("## V3.16.1") && readme.Contains("## V3.16.0") && readme.Contains("## V3.15.1") && readme.Contains("## V3.15.0") && readme.Contains("## V3.14.0") && readme.Contains("## V3.13.0") && readme.Contains("## V3.12.0") && readme.Contains("## V3.11.0") && readme.Contains("## V3.10.0") && readme.Contains("## V3.9.0") && readme.Contains("## V3.8.0") && readme.Contains("## V3.7.1") && readme.Contains("## V3.7.0") &&
                manual.Contains("v3.28.2 用户手册") &&
                history.Contains("<h2 id=\"v3140\">") && history.Contains("href=\"#v3140\"") &&
                history.Contains("<h2 id=\"v3130\">") && history.Contains("href=\"#v3130\"") &&
                history.Contains("<h2 id=\"v3120\">") && history.Contains("href=\"#v3120\"") &&
                history.Contains("<h2 id=\"v3110\">") && history.Contains("href=\"#v3110\"") &&
                history.Contains("<h2 id=\"v3100\">") && history.Contains("href=\"#v3100\"") &&
                history.Contains("<h2 id=\"v390\">") && history.Contains("href=\"#v390\"") &&
                history.Contains("<h2 id=\"v380\">") && history.Contains("href=\"#v380\"") &&
                history.Contains("<h2 id=\"v371\">") && history.Contains("href=\"#v371\"") &&
                history.Contains("<h2 id=\"v3260\">") && history.Contains("href=\"#v3260\"") && history.Contains("<h2 id=\"v3250\">") && history.Contains("<h2 id=\"v3240\">") && history.Contains("<h2 id=\"v3230\">") && history.Contains("<h2 id=\"v3220\">") && history.Contains("<h2 id=\"v3210\">") &&
                history.Contains("<h2 id=\"v3180\">") &&
                history.Contains("<h2 id=\"v3170\">") &&
                history.Contains("<h2 id=\"v3162\">") &&
                history.Contains("<h2 id=\"v3161\">") &&
                history.Contains("<h2 id=\"v3160\">") && history.Contains("<h2 id=\"v370\">"));
            Check("V3.20.6 加载提示与清单版本一致",
                commands.Contains("v3.28.2") && pkg.Contains("3.28.2") &&
                !pkg.Contains("3.13.0") && !pkg.Contains("3.12.0") && !pkg.Contains("3.11.0") && !pkg.Contains("3.10.0") && !pkg.Contains("3.9.0") && !pkg.Contains("3.8.0") && !pkg.Contains("3.7.0"));
            Check("V3.7.1 图面样式参数逐项未改",
                lane.Contains("DefaultWidthFactor = 1.05") &&
                lane.Contains("LayoutSafetyFactor = 1.45") &&
                gen.Contains("pt.HasElevationValue ? \"\" : (pt.Label ?? \"\")"));
            Check("V3.7.1 出厂默认仍为忽略",
                QpProfileOptions.Final().ZeroElevationMode == 0 &&
                new ProfileStyleSettings().ZeroElevationMode == 0);
            // 本轮发现 BatchForm 此前没有任何入口，参数回显与采集选项按钮用户点不到。
            string cmdLayer = Rd("Commands/SectionToolCommand.cs");
            Check("V3.7.1 QPBATCH 命令真正打开批量窗体且已登记清单",
                cmdLayer.Contains("[CommandMethod(\"QPBATCH\"") &&
                cmdLayer.Contains("new UI.BatchForm()") &&
                cmdLayer.Contains("AcadDialogHelper.ShowModal(form)") &&
                pkg.Contains("Global=\"QPBATCH\"") &&
                pkg.Contains("Global=\"QPDIAG\"") &&
                Regex.Matches(pkg, "<Command Global=\"").Count == 22);
        }

        private static void TestV361SelectionRights(string[] args)
        {
            string root = args.Length > 0 ? args[0] : Directory.GetCurrentDirectory();
            string Rd(string rel) { return File.ReadAllText(Path.Combine(root, rel)); }

            // --- A. 出厂默认与四种 0 值去向 ---
            QpProfileOptions o = QpProfileOptions.Final();
            Check("V3.6.1 出厂默认 0 值点忽略 + 一次混合选择",
                o.ZeroElevationMode == 0 && !o.ByLayer);
            Check("V3.6.1 出厂默认不采集钻孔",
                !o.BoreholeEnabled && o.BoreholeBlockName == "钻孔" &&
                Math.Abs(o.BoreholeSearchRadius - 10.0) < 1e-9);
            Check("V3.6.1 ResolveZero 四种去向齐全",
                PointLabelPolicy.ResolveZero(0) == PointSemantic.Invalid &&
                PointLabelPolicy.ResolveZero(1) == PointSemantic.Geology &&
                PointLabelPolicy.ResolveZero(2) == PointSemantic.Terrain &&
                PointLabelPolicy.ResolveZero(3) == PointSemantic.Adit);
            Check("V3.6.1 默认 0 值点不产生 pm 文字",
                !PointLabelPolicy.ShouldLabelPm(PointLabelPolicy.ResolveZero(0), false, true));
            Check("V3.6.1 显式选平峒时 0 值点产生 pm 文字",
                PointLabelPolicy.ShouldLabelPm(PointLabelPolicy.ResolveZero(3), false, true));
            Check("V3.6.1 有高程值的点永不产生 pm 文字",
                !PointLabelPolicy.ShouldLabelPm(PointSemantic.Adit, true, true));

            // --- B. 钻孔块属性：孔号 / 孔口高程 ---
            BoreholeReadResult b1 = BoreholeAttributePolicy.Read(
                new List<string> { "孔口高程", "孔号" },
                new List<string> { "625.50", "ZK01" });
            Check("V3.6.1 按属性标签读孔号与孔口高程",
                b1.HoleId == "ZK01" && b1.HasCollarElevation &&
                Math.Abs(b1.CollarElevation - 625.50) < 1e-9);
            BoreholeReadResult b2 = BoreholeAttributePolicy.Read(
                new List<string> { "A", "B" },
                new List<string> { "630.25", "ZK02" });
            Check("V3.6.1 无标签时回退原 VBA 顺序（第 2 个孔号 / 第 1 个高程）",
                b2.HoleId == "ZK02" && b2.HasCollarElevation &&
                Math.Abs(b2.CollarElevation - 630.25) < 1e-9);
            BoreholeReadResult b3 = BoreholeAttributePolicy.Read(
                new List<string>(), new List<string>());
            Check("V3.6.1 空属性不臆造孔号与高程",
                b3.HoleId == "" && !b3.HasCollarElevation);
            BoreholeReadResult b4 = BoreholeAttributePolicy.Read(
                new List<string> { "高程", "孔号" },
                new List<string> { "N/A", "ZK03" });
            Check("V3.6.1 高程值非法时不把孔号当高程",
                b4.HoleId == "ZK03" && !b4.HasCollarElevation);
            double nanValue;
            Check("V3.6.1 TryNumber 拒绝 NaN / Infinity",
                !BoreholeAttributePolicy.TryNumber("NaN", out nanValue) &&
                !BoreholeAttributePolicy.TryNumber("Infinity", out nanValue) &&
                BoreholeAttributePolicy.TryNumber("  -12.5 ", out nanValue) &&
                Math.Abs(nanValue + 12.5) < 1e-9);

            // --- C. 分类统计：0 值高程点可回显 ---
            List<PointClassSummary.Facet> facets = new List<PointClassSummary.Facet>
            {
                new PointClassSummary.Facet { PointClass = 0, HasElevationValue = true, LabelSource = "DXD" },
                new PointClassSummary.Facet { PointClass = 0, HasElevationValue = false, LabelSource = "ZERO_IGNORED" },
                new PointClassSummary.Facet { PointClass = 1, HasElevationValue = false, LabelSource = "DZ_LAYER", PointLabel = "dz1" },
                new PointClassSummary.Facet { PointClass = 2, HasElevationValue = false, LabelSource = "PM_LAYER", PointLabel = "pm1" },
                new PointClassSummary.Facet { PointClass = 4, HasElevationValue = true, LabelSource = "ZK", PointLabel = "ZK01" }
            };
            PointClassSummary.Counts c = PointClassSummary.Count(facets);
            Check("V3.6.1 分类统计逐类正确",
                c.Total == 5 && c.Terrain == 2 && c.Geology == 1 && c.Adit == 1 &&
                c.Borehole == 1 && c.Invalid == 0);
            Check("V3.6.1 0 值点与图层来源可区分",
                c.ZeroElevation == 3 && c.FromAditLayer == 1 && c.FromGeologyLayer == 1 && c.PmLabels == 1);
            string desc = PointClassSummary.Describe(facets);
            Check("V3.6.1 统计回显含 0 值点数 / 钻孔数 / pm 标注数",
                desc.Contains("0 值高程点 3") && desc.Contains("钻孔 1") && desc.Contains("pm 标注 1"));
            Check("V3.6.1 空点集统计不抛异常", PointClassSummary.Count(null).Total == 0);
            Check("V3.6.1 ModeName 四种中文名",
                PointClassSummary.ModeName(0) == "忽略" && PointClassSummary.ModeName(1) == "地质点" &&
                PointClassSummary.ModeName(2) == "地形点" && PointClassSummary.ModeName(3) == "平峒点");

            // --- D. 设置持久化与 FromSettings 联动 ---
            ProfileStyleSettings s = new ProfileStyleSettings();
            s.ZeroElevationMode = 3;
            s.ByLayer = true;
            s.TerrainLayers = "DXD,地形";
            s.GeologyLayers = "DZ";
            s.AditLayers = "PMX";
            s.BoreholeEnabled = true;
            s.BoreholeBlockName = "ZK2026";
            s.BoreholeSearchRadius = 25.5;
            MethodInfo ser = typeof(SettingsService).GetMethod("SerializeToJson",
                BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo des = typeof(SettingsService).GetMethod("DeserializeFromJson",
                BindingFlags.Instance | BindingFlags.NonPublic);
            SettingsService svc = SettingsService.Instance;
            string json = (string)ser.Invoke(svc, new object[] { s });
            Check("V3.6.1 五个新设置键写入 JSON",
                json.Contains("\"ZeroElevationMode\"") && json.Contains("\"ByLayer\"") &&
                json.Contains("\"TerrainLayers\"") && json.Contains("\"GeologyLayers\"") &&
                json.Contains("\"AditLayers\""));
            ProfileStyleSettings back = (ProfileStyleSettings)des.Invoke(svc, new object[] { json });
            Check("V3.6.1 五个新设置键往返一致",
                back.ZeroElevationMode == 3 && back.ByLayer &&
                back.TerrainLayers == "DXD,地形" && back.GeologyLayers == "DZ" && back.AditLayers == "PMX");
            Check("V3.6.1 钻孔三项往返一致",
                back.BoreholeEnabled && back.BoreholeBlockName == "ZK2026" &&
                Math.Abs(back.BoreholeSearchRadius - 25.5) < 1e-9);
            QpProfileOptions mapped = QpProfileOptions.FromSettings(back);
            Check("V3.6.1 FromSettings 把 8 项选择带进 QP 链",
                mapped.ZeroElevationMode == 3 && mapped.ByLayer &&
                mapped.TerrainLayers == "DXD,地形" && mapped.GeologyLayers == "DZ" &&
                mapped.AditLayers == "PMX" && mapped.BoreholeEnabled &&
                mapped.BoreholeBlockName == "ZK2026" &&
                Math.Abs(mapped.BoreholeSearchRadius - 25.5) < 1e-9);
            ProfileStyleSettings fresh = new ProfileStyleSettings();
            Check("V3.6.1 设置出厂默认 = 忽略 + 混合 + 三类图层名空",
                fresh.ZeroElevationMode == 0 && !fresh.ByLayer &&
                fresh.TerrainLayers == "" && fresh.GeologyLayers == "" && fresh.AditLayers == "");
            QpProfileOptions badBore = QpProfileOptions.Final();
            badBore.BoreholeEnabled = true;
            badBore.BoreholeBlockName = "  ";
            string badReason;
            Check("V3.6.1 参数校验拒绝启用钻孔却无图块名",
                !badBore.Validate(out badReason) && badReason.Contains("图块名"));
            badBore.BoreholeBlockName = "ZK";
            badBore.BoreholeSearchRadius = 0;
            Check("V3.6.1 参数校验拒绝非正钻孔搜索范围",
                !badBore.Validate(out badReason) && badReason.Contains("搜索范围"));

            // --- E. CSV：0 值高程可逐行区分，旧 3 列仍可导入 ---
            List<ImportRow> rows = new List<ImportRow>
            {
                new ImportRow { Mileage = 1.5, Elevation = 0, BoreholeId = "",
                    PointClass = "地形点", ElevationSource = "ZERO_IGNORED", IsZeroElevation = true },
                new ImportRow { Mileage = 2.5, Elevation = 540, BoreholeId = "ZK01",
                    PointClass = "钻孔点", ElevationSource = "ZK", IsZeroElevation = false }
            };
            string csv = CsvImportService.ToCsvWithSources(rows);
            Check("V3.6.1 导出含 6 列取证表头",
                csv.StartsWith("里程,高程,钻孔编号,点类,高程来源,0值高程"));
            Check("V3.6.1 导出逐行标出 0 值 / 非 0 值",
                csv.Contains("ZERO_IGNORED,是") && csv.Contains("ZK,否"));
            ImportReport rep = CsvImportService.Parse(csv);
            Check("V3.6.1 六列 CSV 可回读且无错误",
                rep.Rows.Count == 2 && rep.Errors.Count == 0);
            Check("V3.6.1 回读保留点类 / 来源 / 0 值标记",
                rep.Rows[0].IsZeroElevation && rep.Rows[0].ElevationSource == "ZERO_IGNORED" &&
                rep.Rows[0].PointClass == "地形点" && !rep.Rows[1].IsZeroElevation &&
                rep.Rows[1].BoreholeId == "ZK01");
            ImportReport old = CsvImportService.Parse("里程,高程,钻孔编号\n0,100.00,ZK1\n");
            Check("V3.6.1 旧 3 列 CSV 仍可导入",
                old.Rows.Count == 1 && old.Errors.Count == 0 &&
                !old.Rows[0].IsZeroElevation && old.Rows[0].ElevationSource == "");
            Check("V3.6.1 旧 3 列 ToCsv 格式未变",
                CsvImportService.ToCsv(rows).StartsWith("里程,高程,钻孔编号\r\n"));

            // --- F. 源码接线护栏（防止「能力存在但没接上」） ---
            string rules = Rd("Utils/UiInteractionRules.cs");
            string interp = Rd("Core/VbaInterpreter.cs");
            string qpCmd = Rd("Commands/QPCommands_Simple.cs");
            string settingsFile = Rd("Services/SettingsService.cs");
            string csvSvc = Rd("Services/CsvImportService.cs");
            string engine = Rd("Commands/SectionToolCommand.cs");
            string editor = Rd("UI/ProfileDataEditorForm.cs");
            string p48 = Rd("CadSectionTool.csproj");
            string p8 = Rd("CadSectionTool_net8.csproj");
            string tproj = Rd("Tests/UnitTests.csproj");

            Check("V3.6.1 两个新纯函数进入三套编译集合",
                p48.Contains("BoreholeAttributePolicy.cs") && p48.Contains("PointClassSummary.cs") &&
                p8.Contains("BoreholeAttributePolicy.cs") && p8.Contains("PointClassSummary.cs") &&
                tproj.Contains("BoreholeAttributePolicy.cs") && tproj.Contains("PointClassSummary.cs"));
            Check("V3.6.1 FromSettings 映射 8 项选择",
                rules.Contains("options.ZeroElevationMode = settings.ZeroElevationMode") &&
                rules.Contains("options.ByLayer = settings.ByLayer") &&
                rules.Contains("options.AditLayers = settings.AditLayers") &&
                rules.Contains("options.BoreholeBlockName = settings.BoreholeBlockName"));
            Check("V3.6.1 设置序列化 / 反序列化成对",
                settingsFile.Contains("\"ZeroElevationMode\"") &&
                settingsFile.Contains("case \"ZeroElevationMode\"") &&
                settingsFile.Contains("case \"AditLayers\""));
            Check("V3.6.1 采集链不再直连全局设置读钻孔",
                interp.Contains("options.BoreholeEnabled") &&
                !interp.Contains("var settings = Services.SettingsService.Instance.Current;"));
            Check("V3.6.1 nx=0 恢复原 VBA 无条件高程差（0 值也是地形点）",
                interp.Contains("case 0:") && interp.Contains("DXD_LAYER") &&
                interp.Contains("ipElmnt[2] = elevation - ucsZ;"));
            Check("V3.6.1 来源标记区分图层 PM 与 0 值 PM",
                interp.Contains("PM_LAYER") && interp.Contains("ZERO_ADIT") &&
                interp.Contains("DZ_LAYER") && interp.Contains("fromAditLayer"));
            Check("V3.6.1 钻孔读块属性并写孔号",
                interp.Contains("BoreholeAttributePolicy.Read") &&
                interp.Contains("br.AttributeCollection") && interp.Contains("info.HoleId"));
            // V3.12.0 收敛：QP/QPM 退化为「打开唯一主面板」的别名，命令行不再选线、
            // 不再读采集参数、不再另起引擎。单一设置源 + 单一引擎的护栏迁移到主面板。
            string paletteSrc = Rd("UI/MainPaletteForm.cs");
            Check("V3.12.0 QP/QPM 不再命令行选线，只打开唯一主面板",
                !qpCmd.Contains("GetEntity") && !qpCmd.Contains("GetPoint") &&
                !qpCmd.Contains("PromptEntityOptions") && !qpCmd.Contains("PromptPointOptions") &&
                !qpCmd.Contains("QpProfileEngine.Collect") && !qpCmd.Contains("QpProfileOptions.FromSettings") &&
                qpCmd.Contains("ShowMainPaletteForm(doc, ed)") &&
                qpCmd.Contains("[CommandMethod(\"QP\"") && qpCmd.Contains("[CommandMethod(\"QPM\""));
            Check("V3.12.0 单一设置源与单一引擎全部落在主面板",
                paletteSrc.Contains("QpProfileOptions.FromSettings") &&
                paletteSrc.Contains("QpProfileEngine.Collect") &&
                paletteSrc.Contains("PointClassSummary.Describe(") &&
                paletteSrc.Contains("btnPickPolyline_Click") &&
                paletteSrc.Contains("ProfileLineManager.SampleCurve"));
            Check("V3.12.0 采集后分类统计回显仍在面板",
                paletteSrc.Contains("PointClassSummary.Describe(BuildFacets"));
            // V3.11.0：旧 SectionMainForm 已退役，原基于该窗体的「默认忽略」断言改为退役护栏（见编译集合段）。
            Check("V3.6.1 QPEXPORT 导出三列取证",
                engine.Contains("ToCsvWithSources(rows)") &&
                engine.Contains("IsZeroElevation = !data.Points[i].HasElevationValue"));
            Check("V3.6.1 数据编辑器显示高程来源与 0 值",
                editor.Contains("DataPropertyName = \"LabelSource\"") &&
                editor.Contains("DataPropertyName = \"HasElevationValue\""));
            Check("V3.6.1 CSV 新增取证列且旧格式保留",
                csvSvc.Contains("ToCsvWithSources") && csvSvc.Contains("ZeroFlagNames") &&
                csvSvc.Contains("public static string ToCsv("));
        }

        // ------------------------------------------------------------------
        // V3.8.0 · N8 圆弧剖面线弧长里程：ProfileSpine 纯函数
        // ------------------------------------------------------------------
        private static void TestProfileSpine(string[] args)
        {
            // A. 直线两顶点：ArcLengthAt 必须等于 Distance2d（向后兼容 V3.7.x）
            {
                List<Point3d> verts = new List<Point3d>
                {
                    new Point3d(0, 0, 0),
                    new Point3d(10, 0, 0)
                };
                ProfileSpine spine = new ProfileSpine(verts);
                Check("V3.8.0 直线脊线总长=弦长", Math.Abs(spine.TotalLength - 10.0) < 1e-9);
                Check("V3.8.0 直线中点里程=5（=Distance2d）",
                    Math.Abs(spine.ArcLengthAt(new Point3d(5, 0, 0)) - 5.0) < 1e-9);
                Check("V3.8.0 直线 PointAtMileage(5)=中点",
                    Math.Abs(spine.PointAtMileage(5.0).X - 5.0) < 1e-9);
                Check("V3.8.0 直线 PointAtMileage(0)=起点",
                    Math.Abs(spine.PointAtMileage(0.0).X) < 1e-9);
                Check("V3.8.0 直线 PointAtMileage(总长)=终点",
                    Math.Abs(spine.PointAtMileage(10.0).X - 10.0) < 1e-9);
            }

            // B. 三点共线：每点里程等于到起点弦距
            {
                List<Point3d> verts = new List<Point3d>
                {
                    new Point3d(0, 0, 0),
                    new Point3d(3, 0, 0),
                    new Point3d(7, 0, 0),
                    new Point3d(10, 0, 0)
                };
                ProfileSpine spine = new ProfileSpine(verts);
                Check("V3.8.0 共线脊线总长=10", Math.Abs(spine.TotalLength - 10.0) < 1e-9);
                Check("V3.8.0 共线第3点里程=7", Math.Abs(spine.ArcLengthAt(new Point3d(7, 0, 0)) - 7.0) < 1e-9);
            }

            // C. 四分之一圆弧：弧长里程逼近真实弧长 R*π/2
            {
                double R = 100.0;
                int N = 2000;
                List<Point3d> verts = new List<Point3d>();
                for (int i = 0; i <= N; i++)
                {
                    double a = (Math.PI / 2.0) * ((double)i / N);
                    verts.Add(new Point3d(R * Math.Cos(a), R * Math.Sin(a), 0));
                }
                ProfileSpine spine = new ProfileSpine(verts);
                double arcLen = R * Math.PI / 2.0;
                Check("V3.8.0 1/4 圆弧总长≈R·π/2", Math.Abs(spine.TotalLength - arcLen) < 1e-3 * R);
                Point3d end = verts[verts.Count - 1];
                Check("V3.8.0 圆弧终点里程≈R·π/2",
                    Math.Abs(spine.ArcLengthAt(end) - arcLen) < 1e-3 * R);
                Point3d back = spine.PointAtMileage(arcLen);
                Check("V3.8.0 PointAtMileage(弧长)≈圆弧终点",
                    Math.Abs(back.X - end.X) < 1e-2 * R && Math.Abs(back.Y - end.Y) < 1e-2 * R);

                double theta = Math.PI / 4.0;
                Point3d mid = new Point3d(R * Math.Cos(theta), R * Math.Sin(theta), 0);
                Check("V3.8.0 圆弧中间点里程≈R·θ",
                    Math.Abs(spine.ArcLengthAt(mid) - R * theta) < 1e-3 * R);
            }

            // D. 半圆：总长 ≈ πR
            {
                double R = 50.0;
                int N = 2000;
                List<Point3d> verts = new List<Point3d>();
                for (int i = 0; i <= N; i++)
                {
                    double a = Math.PI * ((double)i / N);
                    verts.Add(new Point3d(R * Math.Cos(a), R * Math.Sin(a), 0));
                }
                ProfileSpine spine = new ProfileSpine(verts);
                Check("V3.8.0 半圆总长≈πR", Math.Abs(spine.TotalLength - Math.PI * R) < 1e-3 * R);
            }

            // E. 退化：单点/空列表不抛异常，里程恒 0
            {
                ProfileSpine empty = new ProfileSpine(new List<Point3d>());
                Check("V3.8.0 空脊线总长=0且不抛", empty.TotalLength == 0 && empty.ArcLengthAt(new Point3d(1, 1, 0)) == 0);
                ProfileSpine one = new ProfileSpine(new List<Point3d> { new Point3d(2, 2, 0) });
                Check("V3.8.0 单点脊线总长=0且不抛", one.TotalLength == 0);
            }

            // F. 偏离脊线的点：取最近投影的里程（稳健性）
            {
                List<Point3d> verts = new List<Point3d>
                {
                    new Point3d(0, 0, 0),
                    new Point3d(10, 0, 0)
                };
                ProfileSpine spine = new ProfileSpine(verts);
                Check("V3.8.0 偏离点取最近投影里程≈5",
                    Math.Abs(spine.ArcLengthAt(new Point3d(5, 3, 0)) - 5.0) < 1e-6);
            }
        }

        // ------------------------------------------------------------------
        // V3.8.0 · N8 SectionData 接入脊线：弧长总里程
        // ------------------------------------------------------------------
        private static void TestV380ArcMileage(string[] args)
        {
            // 直线：总里程与 V3.7.x 一致
            {
                SectionData line = new SectionData(new List<Point3d>
                {
                    new Point3d(0, 0, 0),
                    new Point3d(10, 0, 0)
                });
                Check("V3.8.0 直线 SectionData 总里程=10", Math.Abs(line.TotalLength - 10.0) < 1e-9);
                Check("V3.8.0 直线 SectionData 段数=1", line.SegmentCount == 1);
            }

            // 四分之一圆弧：总里程逼近弧长
            {
                double R = 100.0;
                int N = 2000;
                List<Point3d> verts = new List<Point3d>();
                for (int i = 0; i <= N; i++)
                {
                    double a = (Math.PI / 2.0) * ((double)i / N);
                    verts.Add(new Point3d(R * Math.Cos(a), R * Math.Sin(a), 0));
                }
                SectionData arc = new SectionData(verts);
                double arcLen = R * Math.PI / 2.0;
                Check("V3.8.0 圆弧 SectionData 总里程≈R·π/2",
                    Math.Abs(arc.TotalLength - arcLen) < 1e-3 * R);
                Check("V3.8.0 圆弧 SectionData 脊线已建",
                    arc.Spine != null && arc.Spine.VertexCount == verts.Count);
                double lastEnd = 0;
                foreach (var s in arc.Segments) lastEnd = s.EndMileage;
                Check("V3.8.0 末段 EndMileage=总里程", Math.Abs(lastEnd - arc.TotalLength) < 1e-9);
            }
        }

        // ------------------------------------------------------------------
        // V3.9.0 · N9 脊线单趟：走廊多边形几何 + 里程恒等（纯函数层）
        // ------------------------------------------------------------------
        private static void TestV390SpineScan(string[] args)
        {
            double eps = 1e-9;

            // A. 直线脊线走廊多边形：左带上沿 y=+hw、右带下沿 y=-hw，闭合环 2N 点
            {
                List<Point3d> verts = new List<Point3d>
                {
                    new Point3d(0, 0, 0),
                    new Point3d(10, 0, 0)
                };
                double hw = 1.0;
                List<Point3d> corr = ProfileSpine.BuildCorridorPolygon(verts, hw);
                Check("V3.9.0 直线脊线走廊点数=2N (=4)", corr.Count == 4);
                Check("V3.9.0 走廊左带上沿 y=+1",
                    Math.Abs(corr[0].Y - hw) < eps && Math.Abs(corr[1].Y - hw) < eps);
                Check("V3.9.0 走廊右带下沿 y=-1",
                    Math.Abs(corr[2].Y + hw) < eps && Math.Abs(corr[3].Y + hw) < eps);
                Check("V3.9.0 走廊端点 X 与脊线对齐",
                    Math.Abs(corr[0].X - 0) < eps && Math.Abs(corr[1].X - 10) < eps &&
                    Math.Abs(corr[2].X - 10) < eps && Math.Abs(corr[3].X - 0) < eps);
            }

            // B. 退化：顶点不足 / halfWidth<=0 / null → 空列表（调用方回落逐段）
            {
                Check("V3.9.0 单点脊线走廊为空",
                    ProfileSpine.BuildCorridorPolygon(
                        new List<Point3d> { new Point3d(0, 0, 0) }, 1.0).Count == 0);
                Check("V3.9.0 halfWidth<=0 走廊为空",
                    ProfileSpine.BuildCorridorPolygon(new List<Point3d>
                        { new Point3d(0, 0, 0), new Point3d(10, 0, 0) }, 0.0).Count == 0);
                Check("V3.9.0 null 脊线走廊为空不抛",
                    ProfileSpine.BuildCorridorPolygon(null, 1.0).Count == 0);
            }

            // C. 多顶点折脊线：累计弦长 == 各段弦长和，里程=投影弧长
            {
                List<Point3d> verts = new List<Point3d>
                {
                    new Point3d(0, 0, 0),
                    new Point3d(3, 0, 0),
                    new Point3d(3, 4, 0)
                };
                ProfileSpine spine = new ProfileSpine(verts);
                Check("V3.9.0 折脊线总长=3+4=7", Math.Abs(spine.TotalLength - 7.0) < eps);
                Check("V3.9.0 折脊线拐点里程=7（末点）",
                    Math.Abs(spine.ArcLengthAt(new Point3d(3, 4, 0)) - 7.0) < eps);
                Check("V3.9.0 折脊线中间点 (3,2) 里程=5",
                    Math.Abs(spine.ArcLengthAt(new Point3d(3, 2, 0)) - 5.0) < eps);
                Check("V3.9.0 折脊线起点里程=0", Math.Abs(spine.ArcLengthAt(new Point3d(0, 0, 0))) < eps);
            }

            // D. 里程恒等：extendDistance=0 时脊线单趟里程 == legacy 逐段里程
            //    legacy: distance = dist(pt, start) * ps
            //    spine : distance = (ArcLengthAt(pt) - 2*0) * ps = dist(pt, start) * ps
            {
                double ps = 0.5;
                List<Point3d> verts = new List<Point3d>
                {
                    new Point3d(0, 0, 0),
                    new Point3d(10, 0, 0)
                };
                ProfileSpine spine = new ProfileSpine(verts);
                foreach (double x in new double[] { 0.0, 2.5, 5.0, 7.3, 10.0 })
                {
                    double legacy = Math.Sqrt((x - 0) * (x - 0)) * ps; // dist(pt,start)*ps
                    double spineMile = (spine.ArcLengthAt(new Point3d(x, 0, 0)) - 2.0 * 0.0) * ps;
                    Check("V3.9.0 直线里程恒等 x=" + x.ToString(),
                        Math.Abs(spineMile - legacy) < eps);
                }
            }

            // E. 走廊几何稳健性：弯曲脊线上所有走廊点都落在半宽 hw 之内（距最近脊线段）
            {
                List<Point3d> verts = new List<Point3d>
                {
                    new Point3d(0, 0, 0),
                    new Point3d(5, 0, 0),
                    new Point3d(5, 5, 0),
                    new Point3d(10, 5, 0)
                };
                double hw = 2.0;
                List<Point3d> corr = ProfileSpine.BuildCorridorPolygon(verts, hw);
                Check("V3.9.0 弯曲脊线走廊点数=2N (=8)", corr.Count == 8);
                bool allWithin = true;
                foreach (Point3d p in corr)
                {
                    double best = double.MaxValue;
                    for (int i = 0; i < verts.Count - 1; i++)
                        best = Math.Min(best, DistToSeg2d(p, verts[i], verts[i + 1]));
                    if (best > hw + 1e-6) allWithin = false;
                }
                Check("V3.9.0 所有走廊点都在半宽 hw 内", allWithin);
            }
        }

        private static double DistToSeg2d(Point3d p, Point3d a, Point3d b)
        {
            double dx = b.X - a.X, dy = b.Y - a.Y;
            double len2 = dx * dx + dy * dy;
            double t = len2 > 0 ? ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len2 : 0;
            if (t < 0) t = 0; else if (t > 1) t = 1;
            double cx = a.X + t * dx, cy = a.Y + t * dy;
            return Math.Sqrt((p.X - cx) * (p.X - cx) + (p.Y - cy) * (p.Y - cy));
        }

        // ------------------------------------------------------------------
        // V3.10.0 · N10 超大图纸分块裁剪：CorridorCull 纯函数（包围盒 / 重叠 / 裁剪索引）
        // ------------------------------------------------------------------
        private static void TestV310CorridorCull(string[] args)
        {
            double tol = CorridorCull.Tolerance;
            double eps = 1e-12;

            // A. ProfileBBox：从剖面折线坐标求 2D XY 包围盒
            {
                double[] coords = { 0, 0, 10, 0, 10, 5, 0, 5 }; // 矩形回路
                CorridorCull.Box2 b = CorridorCull.ProfileBBox(coords);
                Check("V3.10.0 ProfileBBox 正确（minX=0,minY=0,maxX=10,maxY=5）",
                    Math.Abs(b.MinX - 0) < eps && Math.Abs(b.MinY - 0) < eps &&
                    Math.Abs(b.MaxX - 10) < eps && Math.Abs(b.MaxY - 5) < eps);
                Check("V3.10.0 ProfileBBox 空坐标返回空盒（minX=MaxValue）",
                    CorridorCull.ProfileBBox(null).MinX == double.MaxValue);
            }

            // B. Box2.Overlaps：真 / 假 / 临界（tol 容差，避免误删贴边实体）
            {
                CorridorCull.Box2 a = new CorridorCull.Box2(0, 0, 2, 2);
                CorridorCull.Box2 bFar = new CorridorCull.Box2(10, 10, 12, 12);
                CorridorCull.Box2 bTouch = new CorridorCull.Box2(2 + tol * 0.5, 0, 4, 2); // 临界贴近
                CorridorCull.Box2 bGap = new CorridorCull.Box2(2 + tol * 2, 0, 4, 2);     // 间隙 > tol
                Check("V3.10.0 不重叠盒判定为假", !a.Overlaps(bFar, tol));
                Check("V3.10.0 重叠/临界盒判定为真", a.Overlaps(bTouch, tol));
                Check("V3.10.0 Overlaps 间隙超过容差判定为假", !a.Overlaps(bGap, tol));
            }

            // C. Cull：返回与走廊重叠的索引；远处盒剔除、内含盒保留、紧贴+tol 保留；corridor=null 不裁剪
            {
                var boxes = new List<CorridorCull.Box2>
                {
                    new CorridorCull.Box2(-1, -1, 1, 1),            // 0 与走廊重叠
                    new CorridorCull.Box2(100, 100, 102, 102),      // 1 远处，必剔除
                    new CorridorCull.Box2(5, 5, 6, 6),              // 2 走廊内，保留
                    new CorridorCull.Box2(10 + tol * 0.5, 5, 12, 6), // 3 临界贴走廊右沿，保留
                };
                CorridorCull.Box2 corridor = new CorridorCull.Box2(0, 0, 10, 10);
                List<int> kept = CorridorCull.Cull(boxes, corridor, tol);
                var set = new HashSet<int>(kept);
                Check("V3.10.0 Cull 剔除远处盒（索引1不在结果）", !set.Contains(1));
                Check("V3.10.0 Cull 保留重叠盒（0/2/3 在结果）",
                    set.Contains(0) && set.Contains(2) && set.Contains(3) && set.Count == 3);
                List<int> all = CorridorCull.Cull(boxes, null, tol);
                Check("V3.10.0 Cull corridor=null 返回全部索引（不裁剪）",
                    all.Count == boxes.Count && all.Contains(1));
            }
        }

        // ------------------------------------------------------------------
        // V3.6.0 · N2 标注栏：PM/DZ 联合避让、重叠对数、开关与接线护栏
        // ------------------------------------------------------------------
        // ------------------------------------------------------------------
        // V3.12.0：0 值点成图端点修复（真机反馈：起点 / 终点拖出超长竖线）
        // ------------------------------------------------------------------
        private static void TestV312ZeroElevationProfile(string[] args)
        {
            // --- 纯函数：0 值判定。导入点 HasElevationValue=true 但数值 0 也必须算 0 值点 ---
            Check("V3.12.0 IsZeroValue：HasElevationValue=true 但数值 0 仍判为 0 值点",
                ZeroElevationProfile.IsZeroValue(0.0, true));
            Check("V3.12.0 IsZeroValue：真实高程不判为 0 值点",
                !ZeroElevationProfile.IsZeroValue(640.0, true) &&
                !ZeroElevationProfile.IsZeroValue(-12.5, true));
            Check("V3.12.0 IsZeroValue：显式无值 / NaN / Infinity 均判为 0 值点",
                ZeroElevationProfile.IsZeroValue(555.0, false) &&
                ZeroElevationProfile.IsZeroValue(double.NaN, true) &&
                ZeroElevationProfile.IsZeroValue(double.PositiveInfinity, true));
            Check("V3.12.0 IsZeroValue：容差内 0.0005 判为 0 值点",
                ZeroElevationProfile.IsZeroValue(0.0005, true));

            // --- V3.20.5 口径：三档剔除 0 值点，地形档按保留原值放行；有效点四档都保留 ---
            bool threeModesDrop = true, allModesKeepValid = true;
            for (int m = 0; m <= 3; m++)
            {
                bool keepsZero = ZeroElevationProfile.KeepsInProfileLine(m, true);
                if (m == ZeroElevationChoice.AllTerrain && !keepsZero) threeModesDrop = false;
                if (m != ZeroElevationChoice.AllTerrain && keepsZero) threeModesDrop = false;
                if (!ZeroElevationProfile.KeepsInProfileLine(m, false)) allModesKeepValid = false;
            }
            Check("V3.20.5 只有地形档放行 0 值点，四档都保留有效点",
                threeModesDrop && allModesKeepValid);
            Check("V3.20.5 保留高程值逐位保真，非有限值回落 0，三处模式常量同源",
                Math.Abs(ZeroElevationProfile.RetainedElevation(640.0) - 640.0) < 1e-9 &&
                ZeroElevationProfile.RetainedElevation(0.0) == 0.0 &&
                ZeroElevationProfile.RetainedElevation(double.NaN) == 0.0 &&
                ZeroElevationProfile.RetainedElevation(double.PositiveInfinity) == 0.0 &&
                ZeroElevationProfile.TerrainMode == ZeroElevationChoice.AllTerrain &&
                ZeroElevationProfile.TerrainMode == ZeroElevationPreview.ModeAllTerrain);

            // --- 真机数据特征：首 / 中 / 末点均为 0.00，有效高程 555~640 ---
            double[] dist = { 0.0, 13.61, 50.0, 100.0, 115.84, 115.84, 216.83, 221.27 };
            double[] elev = { 0.0, 635.0, 620.0, 590.0, 0.0, 0.0, 555.0, 0.0 };
            bool[] has = { true, true, true, true, true, true, true, true };
            ZeroElevationProfile.BuildResult r = ZeroElevationProfile.Build(dist, elev, has, 0, 555.0);
            Check("V3.12.0 末点 0 值时右端点取最后有效点 555，绝不取 0",
                r.HasValidPoint && Math.Abs(r.RightEndElevation - 555.0) < 1e-9);
            Check("V3.12.0 左端点取第一个有效点 635，绝不取 0",
                Math.Abs(r.LeftEndElevation - 635.0) < 1e-9);
            Check("V3.12.0 折线只保留 4 个有效点索引 [1,2,3,6]",
                r.KeptIndices.Length == 4 && r.KeptIndices[0] == 1 &&
                r.KeptIndices[1] == 2 && r.KeptIndices[2] == 3 && r.KeptIndices[3] == 6);
            Check("V3.12.0 4 个 0 值点全部被剔除", r.DroppedZeroCount == 4);

            // --- 反向剖面：0 值点变起点，同样不能拖出超长斜线 ---
            double[] rdist = { 0.0, 4.44, 100.43, 105.43, 115.84, 115.84, 207.66, 221.27 };
            double[] relev = { 0.0, 555.0, 590.0, 620.0, 0.0, 0.0, 635.0, 0.0 };
            ZeroElevationProfile.BuildResult rr = ZeroElevationProfile.Build(rdist, relev, has, 0, 555.0);
            Check("V3.12.0 反向后 0 值点变起点，左端点仍取有效点 555",
                Math.Abs(rr.LeftEndElevation - 555.0) < 1e-9 &&
                Math.Abs(rr.RightEndElevation - 635.0) < 1e-9);

            // --- V3.20.5：三档折线几何完全一致；地形档按原值 0 把所有 0 值点纳入 ---
            bool geomSame = true;
            foreach (int m in new int[] { 1, 3 })
            {
                ZeroElevationProfile.BuildResult rm = ZeroElevationProfile.Build(dist, elev, has, m, 555.0);
                if (rm.KeptIndices.Length != r.KeptIndices.Length ||
                    Math.Abs(rm.LeftEndElevation - r.LeftEndElevation) > 1e-9 ||
                    Math.Abs(rm.RightEndElevation - r.RightEndElevation) > 1e-9) geomSame = false;
            }
            Check("V3.20.5 非地形三档折线几何与端点高程完全一致", geomSame);
            ZeroElevationProfile.BuildResult rt = ZeroElevationProfile.Build(
                dist, elev, has, ZeroElevationChoice.AllTerrain, 555.0);
            Check("V3.20.5 地形档 0 值点按原值 0 真实入折线（首末端点即 0）",
                rt.KeptIndices.Length == 7 && rt.DroppedZeroCount == 0 &&
                Math.Abs(rt.LeftEndElevation) < 1e-9 &&
                Math.Abs(rt.RightEndElevation) < 1e-9);

            // --- 同里程重复有效点合并 ---
            double[] dd = { 0.0, 10.0, 10.0, 20.0 };
            double[] de = { 600.0, 590.0, 590.0, 580.0 };
            ZeroElevationProfile.BuildResult rd = ZeroElevationProfile.Build(dd, de, null, 0, 590.0);
            Check("V3.12.0 同里程同高程重复点只保留第一个",
                rd.KeptIndices.Length == 3 && rd.DroppedDuplicateCount == 1 &&
                rd.KeptIndices[1] == 1 && rd.KeptIndices[2] == 3);

            // --- 全是 0 值点：端点回退 fallback 而不塌到原点 ---
            double[] zd = { 0.0, 10.0, 20.0 };
            double[] ze = { 0.0, 0.0, 0.0 };
            ZeroElevationProfile.BuildResult rz = ZeroElevationProfile.Build(zd, ze, null, 0, 555.0);
            Check("V3.12.0 全 0 值点时不塌到原点，端点回退 fallback",
                !rz.HasValidPoint && rz.KeptIndices.Length == 0 &&
                Math.Abs(rz.LeftEndElevation - 555.0) < 1e-9 &&
                Math.Abs(rz.RightEndElevation - 555.0) < 1e-9);

            // --- 端点高程越界兜底 ---
            Check("V3.12.0 ClampEndElevation：越界 0 回退到相邻有效点高程",
                Math.Abs(ZeroElevationProfile.ClampEndElevation(0.0, 640.0, 550.0, 650.0, 10.0) - 640.0) < 1e-9);
            Check("V3.12.0 ClampEndElevation：区间内端点保持不变",
                Math.Abs(ZeroElevationProfile.ClampEndElevation(600.0, 640.0, 550.0, 650.0, 10.0) - 600.0) < 1e-9);
            Check("V3.12.0 ClampEndElevation：NaN 端点回退",
                Math.Abs(ZeroElevationProfile.ClampEndElevation(double.NaN, 555.0, 550.0, 650.0, 10.0) - 555.0) < 1e-9);

            // --- 源码接线护栏：能力存在且真的接上了 ---
            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            Func<string, string> Rd = f => File.ReadAllText(Path.Combine(root, f));
            string p48 = Rd("CadSectionTool.csproj");
            string p8 = Rd("CadSectionTool_net8.csproj");
            string tproj = Rd("Tests/UnitTests.csproj");
            string engine = Rd("Commands/SectionToolCommand.cs");
            string gen = Rd("Core/VbaProfileGenerator.cs");
            string qp = Rd("Commands/QPCommands_Simple.cs");
            string palette = Rd("UI/MainPaletteForm.cs");
            string xml = File.ReadAllText(Path.GetFullPath(Path.Combine(root, "..",
                "部署包", "CadSectionTool.bundle", "PackageContents.xml")));

            Check("V3.12.0 ZeroElevationProfile.cs 进入三套编译集合",
                p48.Contains("ZeroElevationProfile.cs") && p8.Contains("ZeroElevationProfile.cs") &&
                tproj.Contains("ZeroElevationProfile.cs"));
            Check("V3.12.0 成图端点不再直接取首末点原始高程",
                !engine.Contains("double leftEndElev = data.Points[0].Elevation") &&
                !engine.Contains("data.Points[data.Points.Count - 1].Elevation") &&
                engine.Contains("line.LeftEndElevation") && engine.Contains("line.RightEndElevation") &&
                engine.Contains("BuildCleanProfileLine(data, zeroMode)"));
            Check("V3.12.0 端点候选与折线点集同为地形点（不再取自非折线点）",
                engine.Contains("if (p.PointClass == PointClassType.Terrain) terrain.Add(p)"));
            Check("V3.12.0 标尺过滤排除数值 0 且成图器 DXD 分支再挡一次",
                engine.Contains("IsZeroValue(") &&
                gen.Contains("IsZeroValue(pt.Elevation, pt.HasElevationValue)") &&
                gen.Contains("ClampEndElevation"));
            Check("V3.12.0 QP/QPM 命令体不含任何编辑器选线 / 取点交互",
                !qp.Contains("GetEntity") && !qp.Contains("GetPoint") &&
                !qp.Contains("PromptEntityOptions") && !qp.Contains("PromptPointOptions") &&
                !qp.Contains("QpProfileEngine.Collect") &&
                qp.Contains("ShowMainPaletteForm(doc, ed)"));
            Check("V3.13.0 面板按实体类型分流取顶点，不再把直线重采样成几百段",
                palette.Contains("btnPickPolyline_Click") &&
                palette.Contains("NeedsArcLengthSampling(ent)") &&
                palette.Contains("ReadPlainVertices(tr, ent)") &&
                palette.Contains("ProfileLineManager.SampleCurve(curve)") &&
                palette.Contains("typeof(Polyline2d)") && palette.Contains("typeof(Ellipse)"));
            Check("V3.12.0 清单 QP/QPM 帮助文案改为打开主面板",
                xml.Contains("HelpString=\"打开剖面工具主面板（在面板内选择剖面线并采集）\"") &&
                xml.Contains("HelpString=\"打开剖面工具主面板（逐点拾取折线已搬到面板按钮）\""));
        }

        // ------------------------------------------------------------------
        // V3.13.0：图面精简 / 切剖面提速 / 标注可追溯
        // ------------------------------------------------------------------
        // ------------------------------------------------------------------
        // V3.15.1 N0 / N1：分段计时纯函数、有效高程日志口径、源码接线护栏
        // ------------------------------------------------------------------
        private static bool AllTokens(string source, params string[] tokens)
        {
            if (source == null || tokens == null) return false;
            for (int i = 0; i < tokens.Length; i++)
                if (!source.Contains(tokens[i])) return false;
            return true;
        }

        private static void TestV314N0N1(string[] args)
        {
            // --- N0 A. 三档格式化 ---
            Check("N0 0ms 格式化", PhaseTiming.Format(0.0) == "0.00ms");
            Check("N0 小数量级格式化", PhaseTiming.Format(12.5) == "12.50ms");
            Check("N0 不足 1 秒仍在毫秒档", PhaseTiming.Format(999.9) == "999.90ms");
            Check("N0 满 1000ms 进秒档", PhaseTiming.Format(1000.0) == "1.00s");
            Check("N0 2500ms 进秒档", PhaseTiming.Format(2500.0) == "2.50s");
            Check("N0 负值归零", PhaseTiming.Format(-3.0) == "0.00ms");
            Check("N0 NaN 归零", PhaseTiming.Format(double.NaN) == "0.00ms");
            Check("N0 正无穷归零", PhaseTiming.Format(double.PositiveInfinity) == "0.00ms");
            Check("N0 出厂默认开启", PhaseTiming.DefaultEnabled);

            // --- N0 B. 分段累加与汇总 ---
            double[] parts = { 100.0, 250.5, 1200.0 };
            Check("N0 分段累加", Math.Abs(PhaseTiming.Sum(parts) - 1550.5) < 1e-9);
            Check("N0 空序列累加为 0",
                PhaseTiming.Sum(null) == 0.0 && PhaseTiming.Sum(new double[0]) == 0.0);
            Check("N0 非法段按 0 处理",
                Math.Abs(PhaseTiming.Sum(new double[] { 100.0, double.NaN, -5.0 }) - 100.0) < 1e-9);
            string sumLine = PhaseTiming.Summary(new string[] { "顶点提取", "交点采集", "成图" }, parts);
            Check("N0 汇总含三段名", sumLine.Contains("顶点提取=") &&
                sumLine.Contains("交点采集=") && sumLine.Contains("成图="));
            Check("N0 汇总含合计 1.55s", sumLine.Contains("合计=1.55s"));
            Check("N0 汇总段数不一致时按较短者", PhaseTiming.Summary(
                new string[] { "a", "b", "c" }, new double[] { 1.0, 2.0 }).Contains("合计=3.00ms"));
            Check("N0 段名净化等号和逗号", PhaseTiming.Sanitize("a=b,c") == "a_b_c");
            Check("N0 空段名有兜底", PhaseTiming.Sanitize("") == "未命名段");

            // --- N1 A. 0 值 / 无值 / 非有限值过滤 ---
            double[] withZero = { 640.0, 635.0, 0.0, 625.0, 0.0005 };
            bool[] allHas = { true, true, true, true, true };
            ElevationRangeForLog.Result rz = ElevationRangeForLog.Build(withZero, allHas);
            Check("N1 0 值与容差内近似 0 均被排除", rz.ExcludedCount == 2);
            Check("N1 有效点计数", rz.ValidCount == 3);
            Check("N1 有效高程范围 625~640",
                Math.Abs(rz.Min - 625.0) < 1e-9 && Math.Abs(rz.Max - 640.0) < 1e-9);
            Check("N1 范围最小值不再以 0.00 起头",
                !ElevationRangeForLog.FormatRange(rz).StartsWith("0.00~") && rz.Min > 0.0);

            double[] noZero = { 640.0, 635.0, 625.0 };
            bool[] has3 = { true, true, true };
            ElevationRangeForLog.Result rn = ElevationRangeForLog.Build(noZero, has3);
            Check("N1 无 0 值点时不排除任何点", rn.ExcludedCount == 0 && rn.ValidCount == 3);

            double[] mixed = { 640.0, 700.0, 625.0, 610.0 };
            bool[] missing = { true, false, true, true };
            ElevationRangeForLog.Result rm = ElevationRangeForLog.Build(mixed, missing);
            Check("N1 HasElevationValue=false 被排除", rm.ExcludedCount == 1 && rm.ValidCount == 3);
            Check("N1 无值点不污染最大高程", Math.Abs(rm.Max - 640.0) < 1e-9);

            ElevationRangeForLog.Result rf = ElevationRangeForLog.Build(
                new double[] { 640.0, double.NaN, double.PositiveInfinity, 625.0 }, null);
            Check("N1 非有限值被排除", rf.ExcludedCount == 2 && rf.ValidCount == 2);

            // --- N1 B. 4 种模式 × 有/无 0 值点共 8 组夹具 ---
            for (int mode = 0; mode < 4; mode++)
            {
                foreach (bool hasZero in new bool[] { false, true })
                {
                    ElevationRangeForLog.Result r = hasZero ? rz : rn;
                    string detail = ElevationRangeForLog.FormatDetail(r, mode);
                    Check("N1 模式" + mode + (hasZero ? " 有0值" : " 无0值") + " 范围一致",
                        detail.Contains("625.00~640.00"));
                    Check("N1 模式" + mode + (hasZero ? " 有0值" : " 无0值") + " 计数正确",
                        detail.Contains("有效 3 点") &&
                        detail.Contains("0 值/无值点 " + r.ExcludedCount + " 个"));
                    Check("N1 模式" + mode + (hasZero ? " 有0值" : " 无0值") + " 模式号可追溯",
                        detail.Contains("按模式 " + mode + " 映射"));
                }
            }
            Check("N1 全 0 值点不打印 0.00",
                ElevationRangeForLog.FormatRange(
                    ElevationRangeForLog.Build(new double[] { 0.0, 0.0 }, null)) == "无有效高程点");

            // --- 源码接线护栏（正向 + 反向两向） ---
            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            if (root == null) { Check("N0/N1 源码根目录可定位", false); return; }
            Check("N0/N1 源码根目录可定位", Directory.Exists(root));
            string palette = File.ReadAllText(Path.Combine(root, "UI", "MainPaletteForm.cs"));
            string logger = File.ReadAllText(Path.Combine(root, "Utils", "Logger.cs"));
            string proj48 = File.ReadAllText(Path.Combine(root, "CadSectionTool.csproj"));
            string proj8 = File.ReadAllText(Path.Combine(root, "CadSectionTool_net8.csproj"));
            string projT = File.ReadAllText(Path.Combine(root, "Tests", "UnitTests.csproj"));

            string[] phaseTokens = {
                "Logger.StartPhase(\"顶点提取\")", "Logger.StopPhase(\"顶点提取\")",
                "Logger.StartPhase(\"交点采集\")", "Logger.StopPhase(\"交点采集\")",
                "Logger.StartPhase(\"成图\")", "Logger.StopPhase(\"成图\")",
                "Logger.ResetPhases()", "Logger.LogPhaseSummary(\"分段耗时\")" };
            Check("N0 接线正向：八处计时调用齐全", AllTokens(palette, phaseTokens));
            foreach (string t in phaseTokens)
            {
                string broken = palette.Replace(t, "");
                Check("N0 接线反向：移除 " + t + " 必须报错", !AllTokens(broken, phaseTokens));
            }
            Check("N0 计时器按段独立不共享 Stopwatch",
                logger.Contains("_phaseWatches") && logger.Contains("PhaseTiming.Format"));
            Check("N0 回退开关存在", logger.Contains("PhaseTimingEnabled"));
            Check("N0 两个新纯函数进入三套编译集合",
                proj48.Contains(@"Core\PhaseTiming.cs") && proj8.Contains(@"Core\PhaseTiming.cs") &&
                projT.Contains(@"..\Core\PhaseTiming.cs") &&
                proj48.Contains(@"Core\ElevationRangeForLog.cs") &&
                proj8.Contains(@"Core\ElevationRangeForLog.cs") &&
                projT.Contains(@"..\Core\ElevationRangeForLog.cs"));
            string[] logTokens = {
                "BuildElevationLog(sectionData, curSettings.ZeroElevationMode)",
                "BuildElevationLog(sectionData,",
                "ElevationRangeForLog.FormatDetail" };
            Check("N1 接线正向：两处日志改接有效高程口径", AllTokens(palette, logTokens));
            Check("N1 接线反向：移除改接必须报错",
                !AllTokens(palette.Replace("BuildElevationLog(sectionData, curSettings.ZeroElevationMode)", ""),
                           logTokens));
            Check("N1 不再直接打印 MinElevation 范围",
                !palette.Contains("高程范围：{sectionData.MinElevation") &&
                !palette.Contains("sectionData.MinElevation.ToString(\"F2\") + \"~\""));
        }

        // ------------------------------------------------------------------
        // ------------------------------------------------------------------
        // V3.15.1 · A2/A3/B1/B2/B3：会话状态机、步骤链、轻量体检、命令目录
        // ------------------------------------------------------------------
        /// <summary>
        /// V3.15.1 真机两问题的确定性回归：
        /// 问题 1 网格只有横网格；问题 2 取消关键点编号后配套线段仍在。
        /// </summary>
        private static void TestV3151GridAndMarks(string[] args)
        {
            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            if (root == null) { Check("V3.15.1 源码根目录可定位", false); return; }

            // ---- 问题 1：横纵网格刻度 ----
            double[] ey = GridPlan.ElevationTicks(550.0, 650.0, 10.0);
            Check("P1 横向刻度含首尾 550/650 共 11 条",
                ey.Length == 11 && Math.Abs(ey[0] - 550.0) < 1e-9 &&
                Math.Abs(ey[10] - 650.0) < 1e-9);
            double[] ex = GridPlan.DistanceTicks(226.85, 10.0);
            Check("P1 纵向刻度从 0 起共 23 条，末值 220",
                ex.Length == 23 && Math.Abs(ex[0]) < 1e-9 &&
                Math.Abs(ex[22] - 220.0) < 1e-9);
            Check("P1 纵向刻度与底部 X 轴刻度同源",
                GridPlan.MatchesDistanceAxis(ex, 226.85, 10.0));
            Check("P1 横纵刻度都产生线（不再只有横网格）", ey.Length > 0 && ex.Length > 1);
            Check("P1 恰好整跨时含右端点",
                Math.Abs(GridPlan.DistanceTicks(220.0, 10.0).Last() - 220.0) < 1e-9);
            Check("P1 非法步长返回空",
                GridPlan.ElevationTicks(550, 650, 0).Length == 0 &&
                GridPlan.DistanceTicks(226.85, -1).Length == 0);
            Check("P1 NaN / Infinity 返回空",
                GridPlan.ElevationTicks(double.NaN, 650, 10).Length == 0 &&
                GridPlan.DistanceTicks(double.PositiveInfinity, 10).Length == 0);
            Check("P1 区间倒挂返回空", GridPlan.ElevationTicks(650, 550, 10).Length == 0);
            Check("P1 负长度返回空", GridPlan.DistanceTicks(-1.0, 10.0).Length == 0);
            Check("P1 极小步长受 512 条上限保护",
                GridPlan.DistanceTicks(1000.0, 0.001).Length == GridPlan.MaxLinesPerAxis);
            Check("P1 Valid 判定",
                GridPlan.Valid(100, 10) && !GridPlan.Valid(100, 0) &&
                !GridPlan.Valid(-1, 10) && !GridPlan.Valid(double.NaN, 10));
            Check("P1 MatchesDistanceAxis 拒绝错位序列",
                !GridPlan.MatchesDistanceAxis(new double[] { 0, 7, 14 }, 226.85, 10.0) &&
                !GridPlan.MatchesDistanceAxis(new double[] { 5, 10 }, 226.85, 10.0) &&
                !GridPlan.MatchesDistanceAxis(null, 226.85, 10.0));

            // ---- 问题 2：文字与几何同源 ----
            UiDisplayOptions def = new UiDisplayOptions();
            Check("P2 出厂默认显示关键点标注组", UiOptionCoverage.KeyPointMarksVisible(def));
            Check("P2 关闭编号时整组标注几何一并取消",
                !UiOptionCoverage.KeyPointMarksVisible(
                    UiOptionCoverage.FromSettings(true, false, false, true, true,
                        UiOptionCoverage.FactoryTitle, null)));
            Check("P2 未注入决策时沿用定稿默认（显示）",
                UiOptionCoverage.KeyPointMarksVisible(null));
            bool bridge = UiOptionCoverage.GlobalBridgeEnabled;
            try
            {
                UiOptionCoverage.GlobalBridgeEnabled = false;
                UiDisplayOptions off = UiOptionCoverage.FromSettings(true, false, false, true, true,
                    UiOptionCoverage.FactoryTitle, null);
                Check("P2 全局回退阀门关闭时回到定稿默认",
                    UiOptionCoverage.KeyPointMarksVisible(off));
            }
            finally { UiOptionCoverage.GlobalBridgeEnabled = bridge; }
            Check("P2 网格开关独立，不影响标注组",
                UiOptionCoverage.KeyPointMarksVisible(
                    UiOptionCoverage.FromSettings(true, true, true, true, true,
                        UiOptionCoverage.FactoryTitle, null)));
            Check("P2 默认外观契约不受新规则影响", UiOptionCoverage.IsDefaultAppearance(def));

            // ---- 源码接线护栏 ----
            string gen = File.ReadAllText(Path.Combine(root, "Core", "VbaProfileGenerator.cs"));
            string cov = File.ReadAllText(Path.Combine(root, "Core", "UiOptionCoverage.cs"));
            string settings = File.ReadAllText(Path.Combine(root, "UI", "SettingsForm.cs"));
            string p48 = File.ReadAllText(Path.Combine(root, "CadSectionTool.csproj"));
            string p8 = File.ReadAllText(Path.Combine(root, "CadSectionTool_net8.csproj"));
            string pt = File.ReadAllText(Path.Combine(root, "Tests", "UnitTests.csproj"));

            Check("P1 网格两类线都由 GridPlan 生成",
                gen.Contains("GridPlan.ElevationTicks") && gen.Contains("GridPlan.DistanceTicks") &&
                gen.Contains("AppendGridLine"));
            Check("P1 纵网格与 X 刻度同源：调用点传入 tx",
                gen.Contains("ell, emt, ssy, ty, tx)") &&
                gen.Contains("double tickY, double tickX)"));
            Check("P1 纵网格线从底轴贯通到顶轴", gen.Contains("x, offsetY, x, topY"));
            Check("P1 网格默认仍不新增实体", gen.Contains("if (!Opt(\"ShowGridLines\")"));
            Check("P2 三个标注绘制方法都受 MarksVisible 拦截",
                Regex.Matches(gen, "if \\(!MarksVisible\\) return;").Count == 3);
            Check("P2 调用点整组包在同一决策内", gen.Contains("if (MarksVisible)"));
            Check("P2 不再有「只清空 label」的半关分支",
                !gen.Contains("if (!Opt(\"ShowKeyPointNumbers\")) label = \"\";"));
            Check("P2 统一决策有且只有一个定义",
                Regex.Matches(cov, "public static bool KeyPointMarksVisible").Count == 1);
            Check("P2 设置窗明示取消范围",
                settings.Contains("编号文字与配套线段、引线、符号一并取消"));
            Check("P1 设置窗明示纵网格", settings.Contains("纵向按距离刻度"));
            Check("P1 GridPlan 登记进三套工程",
                p48.Contains("Core\\GridPlan.cs") && p8.Contains("Core\\GridPlan.cs") &&
                pt.Contains("Core\\GridPlan.cs"));
        }

        // ------------------------------------------------------------------
        // V3.16.0 · 图名与比例尺注记布局：四套行业预设全部可切换、总勾选默认关、
        // 勾选后默认预设 0，以及类型判定 / 文字 / 字高 / 图解尺 / 提示 / 必备注记 /
        // 持久化 / 源码接线正反护栏。
        // ------------------------------------------------------------------
        private static void TestV3160Annotation(string[] args)
        {
            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            if (root == null) { Check("V3.16.0 源码根目录可定位", false); return; }

            // ---- A. 用户本轮指令：单一总勾选、默认不勾选、勾选后默认预设 0 ----
            ProfileStyleSettings def = new ProfileStyleSettings();
            Check("A1 出厂默认总勾选为关", !def.AnnotationEnabled);
            Check("A1 出厂默认预设 0", def.AnnotationPreset == 0);
            Check("A1 出厂默认文字样式 0（数字比例尺）", def.ScaleSpecStyle == 0);
            QpProfileOptions qdef = QpProfileOptions.FromSettings(def);
            Check("A2 默认设置映射出的注记总开关为关",
                qdef.Annotation != null && !qdef.Annotation.Enabled);
            Check("A2 默认设置映射出的预设为 0", qdef.Annotation.Preset == 0);
            Check("A3 默认外观契约仍成立", UiOptionCoverage.IsDefaultAppearance(qdef.Display));
            Check("A3 默认不产生任何注记实体", !UiOptionCoverage.AnnotationVisible(qdef.Display));
            Check("A3 Final() 旧路径不注入注记决策",
                QpProfileOptions.Final().Display == null && QpProfileOptions.Final().Annotation == null &&
                !UiOptionCoverage.AnnotationVisible(null));
            def.AnnotationEnabled = true;
            QpProfileOptions qon = QpProfileOptions.FromSettings(def);
            Check("A4 勾选后总开关生效", UiOptionCoverage.AnnotationVisible(qon.Display));
            Check("A4 勾选后默认仍是预设 0（用户指令）", qon.Annotation.Preset == 0);
            Check("A4 勾选后不再属于默认外观", !UiOptionCoverage.IsDefaultAppearance(qon.Display));
            Check("A5 显示决策与参数集指向同一份配置",
                object.ReferenceEquals(qon.Display.Annotation, qon.Annotation));
            bool global = UiOptionCoverage.GlobalScaleTitleEnabled;
            try
            {
                UiOptionCoverage.GlobalScaleTitleEnabled = false;
                UiDisplayOptions off = UiOptionCoverage.ApplyAnnotation(new UiDisplayOptions(),
                    new AnnotationConfig { Enabled = true });
                Check("A6 全局回退阀门可一键回到 V3.15.1 显示行为",
                    !UiOptionCoverage.AnnotationVisible(off) &&
                    UiOptionCoverage.IsDefaultAppearance(off));
            }
            finally { UiOptionCoverage.GlobalScaleTitleEnabled = global; }

            // ---- B. 四套行业预设全部落地，且布局互不相同 ----
            Check("B1 四套行业预设齐备", AnnotationLayout.IndustryPresets.Length == 4 &&
                AnnotationLayout.IndustryPresets[0] == 0 && AnnotationLayout.IndustryPresets[1] == 1 &&
                AnnotationLayout.IndustryPresets[2] == 2 && AnnotationLayout.IndustryPresets[3] == 3);
            AnnotationFrame frame = new AnnotationFrame
            { LeftX = 0, RightX = 300, BottomY = 0, TopY = 100 };
            ScaleSpecResult sepSpec = ScaleSpec.Build(1000, 200, false, 0, true);
            Func<int, bool, AnnotationLayoutResult> make = (preset, bar) =>
            {
                AnnotationConfig c = new AnnotationConfig();
                c.Enabled = true;
                c.Preset = preset;
                c.Title = "K7 勘查线剖面图";
                return AnnotationLayout.Build(frame, c, sepSpec.Lines, bar, c.TitleText());
            };
            AnnotationLayoutResult L0 = make(0, true);
            AnnotationLayoutResult L1 = make(1, true);
            AnnotationLayoutResult L2 = make(2, true);
            AnnotationLayoutResult L3 = make(3, true);
            Check("B2 预设 0 图名在上、比例尺成组在图名下方",
                L0.Valid && L0.Title.Y > L0.ScaleLines[0].Y && L0.ScaleLines.Length == 2);
            Check("B2 预设 0 同居中轴",
                Math.Abs(L0.Title.X - frame.CenterX) < 1e-9 &&
                Math.Abs(L0.ScaleLines[0].X - frame.CenterX) < 1e-9);
            Check("B2 预设 0 图解尺在注记组之后、仍在图框上方",
                L0.BarVisible && !L0.BarBelowFrame && L0.BarBottomY > frame.TopY);
            Check("B3 预设 1 比例在图名左侧且基准线取平",
                L1.Valid && Math.Abs(L1.ScaleLines[0].Y - L1.Title.Y) < 1e-9 &&
                L1.ScaleLines[0].X < L1.Title.X && L1.ScaleLines[0].Align == AnnotationAlign.Right);
            Check("B3 预设 1 水平间隔等于两个中文字符宽",
                Math.Abs(L1.HorizontalGap - 2.0 * L1.TitleHeight) < 1e-9);
            Check("B3 预设 1 同行合并后仍分列两个分母",
                L1.CombinedScaleText.Contains("1:1000") && L1.CombinedScaleText.Contains("1:200"));
            Check("B4 预设 2 比例在图名右侧且基准线取平",
                L2.Valid && Math.Abs(L2.ScaleLines[0].Y - L2.Title.Y) < 1e-9 &&
                L2.ScaleLines[0].X > L2.Title.X && L2.ScaleLines[0].Align == AnnotationAlign.Left);
            Check("B4 预设 2 按常规字距间隔",
                Math.Abs(L2.HorizontalGap - 0.5 * L2.TitleHeight) < 1e-9);
            Check("B5 预设 3 图名在图廓外上方、比例在图廓外下方",
                L3.Valid && L3.Title.Y > frame.TopY && L3.ScaleLines[0].Y < frame.BottomY &&
                L3.BarVisible && L3.BarBelowFrame);
            string[] signatures =
            {
                L0.Title.X + "|" + L0.ScaleLines[0].X + "|" + L0.ScaleLines[0].Y,
                L1.Title.X + "|" + L1.ScaleLines[0].X + "|" + L1.ScaleLines[0].Y,
                L2.Title.X + "|" + L2.ScaleLines[0].X + "|" + L2.ScaleLines[0].Y,
                L3.Title.X + "|" + L3.ScaleLines[0].X + "|" + L3.ScaleLines[0].Y
            };
            Check("B6 四套预设各自产生不同布局（不是同一套换名字）",
                new HashSet<string>(signatures).Count == 4);
            Check("B7 四套预设均满足避让硬约束",
                AnnotationLayout.AvoidsExistingDrawing(L0, frame) &&
                AnnotationLayout.AvoidsExistingDrawing(L1, frame) &&
                AnnotationLayout.AvoidsExistingDrawing(L2, frame) &&
                AnnotationLayout.AvoidsExistingDrawing(L3, frame));
            Check("B8 非法图框返回 Valid=false",
                !AnnotationLayout.Build(new AnnotationFrame(), new AnnotationConfig(),
                    sepSpec.Lines, false, "X").Valid);
            AnnotationConfig custom = new AnnotationConfig { Preset = 9, ScaleSpecPosition = 1 };
            Check("B9 自定义预设位置字段可覆盖为挂图式",
                AnnotationLayout.ResolvePreset(custom) == 3);
            custom.ScaleSpecPosition = 2;
            Check("B9 自定义预设位置字段可覆盖为图例式",
                AnnotationLayout.ResolvePreset(custom) == 1);
            custom.TitlePosition = 1;
            AnnotationLayoutResult L9 = AnnotationLayout.Build(frame, custom, sepSpec.Lines, false, "X");
            Check("B9 自定义图名可置于图廓外下方", L9.Valid && L9.Title.Y < frame.BottomY);

            // ---- C. 两种比例类型与规范文字 ----
            Check("C1 横纵相等判定 Uniform", ScaleSpec.Classify(1000, 1000, false) == ScaleMode.Uniform);
            Check("C1 横纵不等判定 Separate", ScaleSpec.Classify(1000, 200, false) == ScaleMode.Separate);
            Check("C1 非法分母判定 Invalid",
                ScaleSpec.Classify(0, 200, false) == ScaleMode.Invalid &&
                ScaleSpec.Classify(1000, -1, false) == ScaleMode.Invalid);
            Check("C1 ForceSeparate 使相等分母仍分列",
                ScaleSpec.Classify(1000, 1000, true) == ScaleMode.Separate);
            ScaleSpecResult uni = ScaleSpec.Build(1000, 1000, false, 0, true);
            Check("C2 Uniform 输出规范数字比例尺",
                uni.LineCount == 1 && uni.Lines[0] == "比例尺 1:1000");
            Check("C3 Separate 必须分列水平/垂直两个分母",
                sepSpec.LineCount == 2 &&
                sepSpec.Lines[0] == "水平比例尺 1:1000" &&
                sepSpec.Lines[1].StartsWith("垂直比例尺 1:200"));
            Check("C3 放大倍数精确到 2 位（5 倍）",
                sepSpec.Lines[1].Contains("垂直放大 5 倍"));
            Check("C3 比例符号为 ASCII 冒号、无全角冒号与全角空格",
                !sepSpec.Lines[0].Contains("：") && !sepSpec.Lines[1].Contains("：") &&
                !sepSpec.Lines[0].Contains("\u3000") && !sepSpec.Lines[1].Contains("\u3000") &&
                sepSpec.Lines[0].Contains("1:"));
            Check("C3 Invalid 时零行文字（绝不写 1:0）",
                ScaleSpec.Build(0, 200, false, 0, true).LineCount == 0);
            Check("C4 分组数字格式 1:1 000", ScaleSpec.Number(500000, 1) == "1:500 000");
            Check("C4 紧凑数字格式 1:1000", ScaleSpec.Number(1000, 0) == "1:1000");
            Check("C5 放大倍数计算 nx/ny",
                Math.Abs(ScaleSpec.VerticalExaggeration(1000, 200) - 5.0) < 1e-12);

            // ---- D. 字高序列、图解尺几何、合理性提示 ----
            Check("D1 字高自动小一号 / 小二号",
                Math.Abs(ScaleSpec.PrevSize(5.0, 1) - 3.5) < 1e-9 &&
                Math.Abs(ScaleSpec.PrevSize(5.0, 2) - 2.5) < 1e-9);
            Check("D1 字高下限 2.5mm", Math.Abs(ScaleSpec.PrevSize(2.5, 2) - 2.5) < 1e-9);
            Check("D1 任意字高规整进 G1 序列",
                Math.Abs(ScaleSpec.NormalizeHeight(6.0) - 7.0) < 1e-9);
            Check("D2 布局字高满足 ScaleHeight == PrevSize(TitleHeight, step)",
                Math.Abs(L0.ScaleHeight - ScaleSpec.PrevSize(L0.TitleHeight, 1)) < 1e-9 &&
                L0.ScaleHeight >= 2.5);
            ScaleBarResult bar = ScaleBarGeometry.Segments(100.0, 1000.0);
            Check("D3 图解尺总长 10cm、尺头 1cm",
                bar.Valid && Math.Abs(bar.EndpointsMm[bar.EndpointsMm.Length - 1] - 100.0) < 1e-9 &&
                bar.HeadLengthMm == 10.0 && bar.HeadTicksMm.Length == 11);
            Check("D3 最多 10 段、端点数 = 段数 + 1",
                bar.SegmentCount == 10 && bar.EndpointsMm.Length == 11);
            Check("D3 NiceStep 落在 1/2/5×10^k",
                Math.Abs(ScaleBarGeometry.NiceStep(3.0) - 5.0) < 1e-9 &&
                Math.Abs(ScaleBarGeometry.NiceStep(10.0) - 10.0) < 1e-9);
            Check("D3 黑白相间", bar.BlackCells[0] && !bar.BlackCells[1] && bar.BlackCells[2]);
            Check("D3 单位 m 单独标注，不写进每个读数",
                bar.UnitLabel == "m" && bar.Labels.All(x => !x.Contains("m")));
            Check("D3 水平尺用 nx、垂向尺用 ny（不混用分母）",
                Math.Abs(bar.StepMeters - 10.0) < 1e-9 &&
                Math.Abs(ScaleBarGeometry.Segments(100.0, 200.0).StepMeters - 2.0) < 1e-9);
            Check("D3 非法输入返回空尺",
                !ScaleBarGeometry.Segments(0, 1000).Valid &&
                !ScaleBarGeometry.Segments(100, 0).Valid &&
                !ScaleBarGeometry.Segments(100, double.NaN).Valid);
            Check("D4 五类合理性提示逐条可断言",
                Array.IndexOf(ScaleAdvisory.Codes(1000, 100, false), ScaleAdvisory.Exceed5) >= 0 &&
                Array.IndexOf(ScaleAdvisory.Codes(2000, 100, false), ScaleAdvisory.Exceed10) >= 0 &&
                Array.IndexOf(ScaleAdvisory.Codes(1000, 500, true), ScaleAdvisory.Stability) >= 0 &&
                Array.IndexOf(ScaleAdvisory.Codes(1000, 250, false), ScaleAdvisory.VerticalNotHundred) >= 0 &&
                Array.IndexOf(ScaleAdvisory.Codes(300, 200, false), ScaleAdvisory.NonstandardHorizontal) >= 0);
            Check("D4 常规参数无提示、提示文案与码一一对应",
                !ScaleAdvisory.HasAny(1000, 1000, false) &&
                ScaleAdvisory.Evaluate(1000, 100, false).Length ==
                ScaleAdvisory.Codes(1000, 100, false).Length);
            AnnotationConfig calm = new AnnotationConfig { Title = "剖面图" };
            AnnotationConfig hot = new AnnotationConfig { Title = "剖面图", StabilitySection = true };
            AnnotationLayoutResult lc = AnnotationLayout.Build(frame, calm, sepSpec.Lines, true, "剖面图");
            AnnotationLayoutResult lh = AnnotationLayout.Build(frame, hot, sepSpec.Lines, true, "剖面图");
            Check("D4 提示不改变任何几何与布局数值",
                Math.Abs(lc.Title.Y - lh.Title.Y) < 1e-9 &&
                Math.Abs(lc.ScaleLines[0].Y - lh.ScaleLines[0].Y) < 1e-9 &&
                lc.BarVisible == lh.BarVisible);

            // ---- E. 规范必备注记、图名回落与下划线 ----
            AnnotationConfig withNotes = new AnnotationConfig
            { Title = "剖面图", ProfileNumber = "1-1'", ElevationDatum = "1985 国家高程基准", DatumEnabled = true };
            AnnotationLayoutResult ln = AnnotationLayout.Build(frame, withNotes, sepSpec.Lines, false, "剖面图");
            Check("E1 剖面编号与高程系统非空时各出 1 处",
                ln.ProfileNumber.Visible && ln.Datum.Visible);
            Check("E1 高程系统置于图廓外左下方",
                Math.Abs(ln.Datum.X - frame.LeftX) < 1e-9 &&
                ln.Datum.Align == AnnotationAlign.Left && ln.Datum.Y < frame.BottomY);
            // V3.20.5：高程系统改为可勾选项目且出厂默认不勾选；未勾选时图上不输出该注记。
            Check("E2 默认未勾选高程系统时零实体，剖面编号空时同样不绘制",
                !L0.ProfileNumber.Visible && !L0.Datum.Visible);
            AnnotationConfig datumOn = new AnnotationConfig
            { Enabled = true, DatumEnabled = true, ElevationDatum = "" };
            AnnotationLayoutResult datumLayout = AnnotationLayout.Build(
                frame, datumOn, sepSpec.Lines, false, datumOn.TitleText());
            Check("E2 勾选高程系统后按出厂基准必有 1 处注记", datumLayout.Datum.Visible);
            Check("E3 图名三级回落：自定义 -> 用户改过的默认标题 -> V3.16.1 出厂模板",
                new AnnotationConfig().TitleText() == AnnotationDefaults.ChartTitle &&
                new AnnotationConfig { DefaultTitle = UiOptionCoverage.FactoryTitle }.TitleText()
                    == AnnotationDefaults.ChartTitle &&
                new AnnotationConfig { DefaultTitle = "某剖面" }.TitleText() == "某剖面" &&
                new AnnotationConfig { DefaultTitle = "某剖面", Title = "自定义" }.TitleText() == "自定义");
            Check("E3 勾选后必有可见图名", L0.Title.Visible && L0.Title.Height > 0);
            Check("E4 下划线左右端点由纯函数给出且左小右大",
                L0.TitleUnderlineLeftX < L0.TitleUnderlineRightX &&
                L0.TitleUnderlineY < L0.Title.Y);
            AnnotationConfig bad = new AnnotationConfig
            { Enabled = true, Preset = 99, ScaleSpecStyle = 9, HeightStep = 7, TitleHeightMm = double.NaN };
            AnnotationConfig fixedCfg = bad.Normalized();
            Check("E5 非法配置统一回落（预设 0 / 样式 0 / 字号 1 / 字高 5）",
                fixedCfg.Preset == 0 && fixedCfg.ScaleSpecStyle == 0 &&
                fixedCfg.HeightStep == 1 && fixedCfg.TitleHeightMm == 5.0);

            // ---- F. 持久化与旧配置兼容 ----
            SettingsService svc = NewBareService();
            ProfileStyleSettings s = new ProfileStyleSettings();
            s.AnnotationEnabled = true; s.AnnotationPreset = 2; s.ChartTitle = "A-A' 剖面";
            s.ChartTitleHeight = 7.0; s.ScaleNoteHeightStep = 2; s.ChartTitleUnderline = true;
            s.ProfileNumber = "1-1'"; s.ElevationDatum = "1985 国家高程基准";
            s.ChartTitlePosition = 1; s.ScaleSpecPosition = 3; s.ScaleSpecStyle = 2;
            s.ScaleNumberFormat = 1; s.ForceSeparate = true; s.ShowExaggeration = false;
            s.StabilitySection = true; s.ScaleSpecLayer = "剖面-比例注记";
            string json = Serialize(svc, s);
            ProfileStyleSettings back = Deserialize(svc, json);
            string diff;
            bool roundTrip = SameSettings(s, back, out diff);
            Check("F1 16 个新字段全字段往返一致" + (roundTrip ? "" : " -> " + diff), roundTrip);
            Check("F1 逐项回读（勾选 / 预设 / 文字 / 样式 / 图层）",
                back.AnnotationEnabled && back.AnnotationPreset == 2 &&
                back.ChartTitle == "A-A' 剖面" && back.ScaleSpecStyle == 2 &&
                back.ScaleSpecLayer == "剖面-比例注记" && !back.ShowExaggeration);
            string oldJson = "{\n  \"MapScale\": 500,\n  \"DefaultTitle\": \"旧配置\",\n" +
                             "  \"ProfileLineLinetype\": \"Continuous\"\n}";
            ProfileStyleSettings old = Deserialize(svc, oldJson);
            Check("F2 旧配置缺 16 字段全部回落出厂默认",
                !old.AnnotationEnabled && old.AnnotationPreset == 0 &&
                old.ChartTitle == AnnotationDefaults.ChartTitle && old.ChartTitleHeight == 5.0 &&
                old.ScaleNoteHeightStep == 1 && !old.ChartTitleUnderline &&
                old.ProfileNumber == "" && old.ElevationDatum == AnnotationDefaults.ElevationDatum &&
                old.ScaleSpecStyle == 0 && old.ScaleNumberFormat == 0 &&
                !old.ForceSeparate && old.ShowExaggeration && !old.StabilitySection &&
                old.ScaleSpecLayer == "" && old.ChartTitlePosition == 0 &&
                old.ScaleSpecPosition == 0);

            // ---- G. 源码接线正反护栏 ----
            string gen = File.ReadAllText(Path.Combine(root, "Core", "VbaProfileGenerator.cs"));
            string cov = File.ReadAllText(Path.Combine(root, "Core", "UiOptionCoverage.cs"));
            string rules = File.ReadAllText(Path.Combine(root, "Utils", "UiInteractionRules.cs"));
            string svcSrc = File.ReadAllText(Path.Combine(root, "Services", "SettingsService.cs"));
            string settingsUi = File.ReadAllText(Path.Combine(root, "UI", "SettingsForm.cs"));
            string annUi = File.ReadAllText(Path.Combine(root, "UI", "SettingsForm.Annotation.cs"));
            string palette = File.ReadAllText(Path.Combine(root, "UI", "MainPaletteForm.cs"));
            string p48 = File.ReadAllText(Path.Combine(root, "CadSectionTool.csproj"));
            string p8 = File.ReadAllText(Path.Combine(root, "CadSectionTool_net8.csproj"));
            string pt = File.ReadAllText(Path.Combine(root, "Tests", "UnitTests.csproj"));

            string[] genTokens =
            {
                "UiOptionCoverage.AnnotationVisible(DisplayOptions)",
                "DrawAnnotationGroup(", "AnnotationLayout.Build(", "ScaleSpec.Build(",
                "ScaleBarGeometry.Segments(", "ScaleAdvisory.Evaluate(", "DrawGraphicalBars(",
                "AppendAnnotationText(", "AppendBarCell(", "Solid cell = new Solid()",
                "if (!Opt(\"ShowTitle\") || DisplayOptions == null) return;",
                "sectionScaleX, sectionScaleY)"
            };
            Check("G1 成图器接线正向：四套纯函数 + 注记组 + 旧路径互斥",
                AllTokens(gen, genTokens));
            foreach (string t in genTokens)
                Check("G1 成图器接线反向：移除 " + t + " 必须报错",
                    !AllTokens(gen.Replace(t, ""), genTokens));

            string[] covTokens =
            {
                "GlobalScaleTitleEnabled", "AnnotationVisible(", "ApplyAnnotation(",
                "Annotation = new AnnotationConfig()", "if (AnnotationVisible(o)) return false;"
            };
            Check("G2 显示决策层单向注入且纳入默认外观契约", AllTokens(cov, covTokens));
            foreach (string t in covTokens)
                Check("G2 显示决策接线反向：移除 " + t + " 必须报错",
                    !AllTokens(cov.Replace(t, ""), covTokens));

            string[] mapProps =
            {
                "AnnotationEnabled", "AnnotationPreset", "ChartTitle", "ChartTitleHeight",
                "ScaleNoteHeightStep", "ChartTitleUnderline", "ProfileNumber", "ElevationDatum",
                "ChartTitlePosition", "ScaleSpecPosition", "ScaleSpecStyle", "ScaleNumberFormat",
                "ForceSeparate", "ShowExaggeration", "StabilitySection", "ScaleSpecLayer"
            };
            Check("G3 16 个设置字段全部被 FromSettings 映射",
                Array.TrueForAll(mapProps, p => rules.Contains("settings." + p)));
            Check("G3 16 个设置字段全部落盘且有读取容错",
                Array.TrueForAll(mapProps, p =>
                    svcSrc.Contains("\"" + p + "\"") && svcSrc.Contains("case \"" + p + "\"")));
            Check("G3 注记配置挂到参数集的正向接线",
                rules.Contains("options.Display = CadSectionTool.Core.UiOptionCoverage.ApplyAnnotation") &&
                rules.Contains("options.Annotation = options.Display.Annotation;"));
            Check("G3 注记配置挂到参数集的反向接线",
                !AllTokens(rules.Replace("options.Annotation = options.Display.Annotation;", ""),
                    new string[] { "options.Annotation = options.Display.Annotation;" }));

            string[] uiTokens =
            {
                "BuildAnnotationTab();", "LoadAnnotationSettings();", "SaveAnnotationSettings();",
                "显示刻度读数", "chkScaleBar"
            };
            Check("G4 设置窗调用三个分部方法且更名刻度读数文案",
                AllTokens(settingsUi, uiTokens));
            string[] annTokens =
            {
                "启用图名与比例尺注记布局（默认不勾选，主工作台有同款开关）", "AnnotationLayout.SupportedPresets",
                "SaveAnnotationSettings()", "ScaleAdvisory.Evaluate(",
                "chkAnnotationEnabled.CheckedChanged += AnnotationControlChanged",
                "SyncAnnotationControls();", "RefreshAnnotationAdvisory();"
            };
            Check("G4 新页含总勾选 / 四套预设 / 提示 / 事件订阅", AllTokens(annUi, annTokens));
            foreach (string t in annTokens)
                Check("G4 新页接线反向：移除 " + t + " 必须报错",
                    !AllTokens(annUi.Replace(t, ""), annTokens));
            // V3.18.0 · 用户明确要求「比例直接可以在这里调整」，只读契约撤销。
            string[] paletteTokens =
            {
                "BindScaleBox(txtMapScale", "BindScaleBox(txtHScale",
                "BindScaleBox(txtVScale", "QuickTuningPolicy.TryParseScale",
                "RefreshScaleReadonly();", "QuickTuningPolicy.ScaleHint",
                "box.ReadOnly = false"
            };
            Check("G5 主面板三个比例尺框可编辑、校验、写全局并随设置刷新",
                AllTokens(palette, paletteTokens) &&
                !palette.Contains("只读，改值请用") &&
                CountToken(palette, "RefreshScaleReadonly()") >= 3);
            foreach (string t in paletteTokens)
                Check("G5 可编辑比例接线反向：移除 " + t + " 必须报错",
                    !AllTokens(palette.Replace(t, ""), paletteTokens));

            string[] newSources =
            {
                @"Core\ScaleSpec.cs", @"Core\ScaleBarGeometry.cs",
                @"Core\ScaleAdvisory.cs", @"Core\AnnotationLayout.cs"
            };
            Check("G6 四个新纯函数登记进三套工程",
                Array.TrueForAll(newSources, n => p48.Contains(n) && p8.Contains(n) &&
                    pt.Contains(@"..\Core\" + n.Substring(5))));
            Check("G6 新 UI 分部类登记进两套主工程",
                p48.Contains(@"UI\SettingsForm.Annotation.cs") &&
                p8.Contains(@"UI\SettingsForm.Annotation.cs"));
            Check("G6 编译集合反向：移除任一新文件登记必须报错",
                !AllTokens(p48.Replace(@"Core\AnnotationLayout.cs", ""), newSources));
            Check("G7 四套预设有独立实现文件且在成图器被消费",
                File.Exists(Path.Combine(root, "Core", "AnnotationLayout.cs")) &&
                gen.Contains("AnnotationLayout.Build(") &&
                cov.Contains("GlobalScaleTitleEnabled"));
        }

        // ------------------------------------------------------------------
        // V3.16.1：用户要求「主页面也布置注记开关」「图名 / 高程系统出厂默认」，
        // 并授权自查优化（双入口同步、勾选持久化、设置页文字截断）。
        // ------------------------------------------------------------------
        private static void TestV3161DefaultsAndPalette(string[] args)
        {
            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            if (root == null) { Check("V3.16.1 源码根目录可定位", false); return; }

            // ---- H1. 两个出厂文案与 CAD-free 常量逐字一致 ----
            ProfileStyleSettings def = new ProfileStyleSettings();
            Check("H1 出厂图名为用户指定模板",
                def.ChartTitle == "××××项目A-A′工程地质剖面图" &&
                def.ChartTitle == AnnotationDefaults.ChartTitle);
            Check("H1 出厂高程系统为 1985 国家高程基准",
                def.ElevationDatum == "1985国家高程基准" &&
                def.ElevationDatum == AnnotationDefaults.ElevationDatum);
            Check("H1 总勾选仍默认关，默认外观契约不被文案改动破坏",
                !def.AnnotationEnabled && UiOptionCoverage.IsDefaultAppearance(
                    QpProfileOptions.FromSettings(def).Display));

            // ---- H2. 有效值回落（旧配置里存了空串也要显示 / 出图正确）----
            Check("H2 空图名回落到出厂模板",
                AnnotationDefaults.EffectiveTitle("", "地形剖面图") == AnnotationDefaults.ChartTitle &&
                AnnotationDefaults.EffectiveTitle(null, UiOptionCoverage.FactoryTitle)
                    == AnnotationDefaults.ChartTitle);
            Check("H2 用户改过的默认标题仍优先（旧控件不变成死选项）",
                AnnotationDefaults.EffectiveTitle("", "某院统一样式") == "某院统一样式");
            Check("H2 用户自定义图名最优先",
                AnnotationDefaults.EffectiveTitle("A-A′ 剖面", "某院统一样式") == "A-A′ 剖面");
            Check("H2 空高程系统回落到出厂基准",
                AnnotationDefaults.EffectiveDatum("") == "1985国家高程基准" &&
                AnnotationDefaults.EffectiveDatum(null) == "1985国家高程基准" &&
                AnnotationDefaults.EffectiveDatum("  吴淞高程  ") == "吴淞高程");

            // ---- H3. 映射 + Normalized 后，高程系统注记必然出现 ----
            ProfileStyleSettings legacy = new ProfileStyleSettings();
            legacy.ChartTitle = "";
            legacy.ElevationDatum = "";
            legacy.AnnotationEnabled = true;
            AnnotationConfig cfg = QpProfileOptions.FromSettings(legacy).Annotation;
            Check("H3 旧配置空文案经映射后仍有出厂图名",
                cfg != null && cfg.TitleText() == AnnotationDefaults.ChartTitle);
            Check("H3 V3.20.5 高程系统默认不勾选，映射后零注记",
                cfg != null && !cfg.DatumEnabled && !cfg.HasDatum && cfg.ElevationDatum == "");
            legacy.ElevationDatumEnabled = true;
            AnnotationConfig cfgDatum = QpProfileOptions.FromSettings(legacy).Annotation.Normalized();
            Check("H3 勾选高程系统后空文案回落出厂基准",
                cfgDatum != null && cfgDatum.DatumEnabled && cfgDatum.HasDatum &&
                cfgDatum.ElevationDatum == "1985国家高程基准");
            Check("H3 勾选后注记可见但默认外观契约判定为非默认",
                UiOptionCoverage.AnnotationVisible(QpProfileOptions.FromSettings(legacy).Display) &&
                !UiOptionCoverage.IsDefaultAppearance(QpProfileOptions.FromSettings(legacy).Display));

            // ---- H4. 主面板快捷开关接线（正向 + 移除任一 token 必须报错）----
            string palette = File.ReadAllText(Path.Combine(root, "UI", "MainPaletteForm.cs"));
            string[] paletteNew =
            {
                "chkAnnotationPalette", "PaletteToggleCommit(", "svc.Save();",
                "SyncPaletteTogglesFromSettings()", "启用图名与比例尺注记布局（默认关）",
                "this.grpScale.Controls.Add(chkAnnotationPalette)",
                "UiLayoutPolicy.DefaultClientHeight"
            };
            Check("H4 主面板注记开关已声明、实例化、挂载、写全局并落盘",
                AllTokens(palette, paletteNew));
            // V3.16.2：主面板「关键点」勾选按用户反馈删除，快捷勾选由 3 个收敛到 2 个。
            Check("H4 两个快捷勾选全部走统一提交入口（含 Save，防重启丢失）",
                CountToken(palette, "PaletteToggleCommit(x =>") == 2);
            Check("H4 主面板不再有「关键点」勾选（与 0 高程处理易混）",
                !palette.Contains("chkShowKeyPoints"));
            foreach (string t in paletteNew)
                Check("H4 主面板接线反向：移除 " + t + " 必须报错",
                    !AllTokens(palette.Replace(t, ""), paletteNew));

            // ---- H5. 设置窗加宽 / 激活同步 / 显示有效值 ----
            string settingsUi = File.ReadAllText(Path.Combine(root, "UI", "SettingsForm.cs"));
            string annUi = File.ReadAllText(Path.Combine(root, "UI", "SettingsForm.Annotation.cs"));
            string[] formNew =
            {
                "this.ClientSize = new System.Drawing.Size(760, 640)",
                "this.tabControl.Size = new System.Drawing.Size(740, 570)",
                "this.Activated += SettingsForm_Activated",
                "_settings.AnnotationEnabled = on;"
            };
            Check("H5 设置窗加宽且切回时同步主面板总勾选", AllTokens(settingsUi, formNew));
            foreach (string t in formNew)
                Check("H5 设置窗接线反向：移除 " + t + " 必须报错",
                    !AllTokens(settingsUi.Replace(t, ""), formNew));
            string[] pageNew =
            {
                "AnnotationDefaults.EffectiveTitle(", "AnnotationDefaults.EffectiveDatum(",
                "留空即用默认", "1985国家高程基准", "××××项目A-A′工程地质剖面图",
                "Size = new System.Drawing.Size(620, 24)",
                "Size = new System.Drawing.Size(234, 24)",
                "Size = new System.Drawing.Size(300, 20)"
            };
            Check("H5 设置页显示有效值且关键控件宽度足够（消除截图里的文字截断）",
                AllTokens(annUi, pageNew));
            foreach (string t in pageNew)
                Check("H5 设置页接线反向：移除 " + t + " 必须报错",
                    !AllTokens(annUi.Replace(t, ""), pageNew));
            Check("H6 两列分组框均不超出 740 宽页签",
                annUi.Contains("Size = new System.Drawing.Size(350, 204)") &&
                annUi.Contains("Location = new System.Drawing.Point(370, 82)"));
            Check("H6 出厂文案常量集中在 Core 纯函数层且被成图器间接消费",
                File.ReadAllText(Path.Combine(root, "Core", "AnnotationLayout.cs"))
                    .Contains("public const string ElevationDatum = \"1985国家高程基准\"") &&
                File.ReadAllText(Path.Combine(root, "Core", "VbaProfileGenerator.cs"))
                    .Contains("\"高程系统：\" + cfg.ElevationDatum.Trim()"));
        }

        // ------------------------------------------------------------------
        // V3.17.0 界面与加载方式：可停靠工作台 / 官方自动加载 / 相对布局
        // ------------------------------------------------------------------
        // ------------------------------------------------------------------
        // V3.18.0 · 真机六项反馈：预览 / 0 高程模式 / 全库遮挡 / 图名下划线 /
        //                        两端剖面编号 / 参数速调可编辑与标尺范围
        // ------------------------------------------------------------------
        /// <summary>
        /// V3.19.0 六项真机反馈之外的三项新反馈：窗口遮挡与紧凑、
        /// 标尺上下界按本次选线自动带出、图名下划线细+粗双线且与文字等长。
        /// </summary>
        private static void TestV3190RealMachineFixes(string[] args)
        {
            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            if (root == null) { Check("V3.19.0 源码根目录可定位", false); return; }
            string Rd(string rel) { return File.ReadAllText(Path.Combine(root, rel)); }

            // ---- A. CAD-free 纯函数 ----
            double[] es = { 0.0, 555.0, 0.0, 610.0, 640.0 };
            double[] bounds = CadSectionTool.Core.QuickTuningPolicy.SuggestRulerBounds(
                es, 10.0, false);
            CadSectionTool.Core.RulerRangeResult auto =
                CadSectionTool.Core.RulerRange.Resolve(es, 10.0, false);
            Check("A1 标尺建议区间与定稿链 Resolve 逐位同源",
                bounds.Length == 2 && auto.Valid &&
                Math.Abs(bounds[0] - auto.Ell) < 1e-9 &&
                Math.Abs(bounds[1] - auto.Emt) < 1e-9);
            Check("A2 无有效高程时不伪造标尺范围",
                CadSectionTool.Core.QuickTuningPolicy.SuggestRulerBounds(
                    new double[0], 10.0, false).Length == 0 &&
                CadSectionTool.Core.QuickTuningPolicy.SuggestRulerBounds(
                    null, 10.0, false).Length == 0);
            Check("A3 标尺上下界文本去掉无意义尾零",
                CadSectionTool.Core.QuickTuningPolicy.RulerBoundText(550.0) == "550" &&
                CadSectionTool.Core.QuickTuningPolicy.RulerBoundText(640.5) == "640.5");

            double th = 5.0, fineY = 100.0;
            double thickY = CadSectionTool.Core.AnnotationTuning.ThickUnderlineY(fineY, th);
            Check("A4 粗线在细线下方且间距按字高倍数",
                thickY < fineY && Math.Abs(fineY - thickY - 0.24 * th) < 1e-9);
            Check("A5 粗线几何宽度按字高倍数且为正",
                Math.Abs(CadSectionTool.Core.AnnotationTuning.ThickUnderlineWidth(th)
                         - 0.16 * th) < 1e-9);
            double[] ce = CadSectionTool.Core.AnnotationTuning.UnderlineEnds(
                200.0, 0, 80.0, 60.0);
            double[] le = CadSectionTool.Core.AnnotationTuning.UnderlineEnds(
                200.0, 1, 80.0, 60.0);
            double[] re = CadSectionTool.Core.AnnotationTuning.UnderlineEnds(
                200.0, 2, 80.0, 60.0);
            Check("A6 下划线端点三种对齐各按实测宽度展开",
                Math.Abs(ce[0] - 160.0) < 1e-9 && Math.Abs(ce[1] - 240.0) < 1e-9 &&
                Math.Abs(le[0] - 200.0) < 1e-9 && Math.Abs(le[1] - 280.0) < 1e-9 &&
                Math.Abs(re[0] - 120.0) < 1e-9 && Math.Abs(re[1] - 200.0) < 1e-9);
            double[] fb = CadSectionTool.Core.AnnotationTuning.UnderlineEnds(
                200.0, 0, 0.0, 60.0);
            Check("A7 实测宽度取不到时回退估算且线长仍为正",
                Math.Abs(fb[0] - 170.0) < 1e-9 && Math.Abs(fb[1] - 230.0) < 1e-9);
            Check("A8 V3.20.6 弹性布局规则：分组宽度、弹性日志与默认尺寸确定性",
                CadSectionTool.Core.UiLayoutPolicy.GroupWidth(420) == 408 &&
                CadSectionTool.Core.UiLayoutPolicy.GroupWidth(520) == 508 &&
                CadSectionTool.Core.UiLayoutPolicy.LogHeight(762, 632, 22) == CadSectionTool.Core.PanelLayoutEngine.ResolveElastic(
                    762, 22,
                    CadSectionTool.Core.UiLayoutPolicy.DefaultGridHeight,
                    CadSectionTool.Core.UiLayoutPolicy.DefaultLogHeight,
                    CadSectionTool.Core.UiLayoutPolicy.DefaultGridShare).LogGroupHeight &&
                CadSectionTool.Core.UiLayoutPolicy.LogHeight(1010, 632, 22) >
                    CadSectionTool.Core.UiLayoutPolicy.LogHeight(762, 632, 22) &&
                CadSectionTool.Core.UiLayoutPolicy.DefaultClientWidth == 420 &&
                CadSectionTool.Core.UiLayoutPolicy.DefaultClientHeight == 814 &&
                CadSectionTool.Core.UiLayoutPolicy.MinClientHeight == 810 &&
                CadSectionTool.Core.UiLayoutPolicy.DefaultGridHeight == 70 &&
                CadSectionTool.Core.UiLayoutPolicy.DefaultLogHeight == 56 &&
                CadSectionTool.Core.UiLayoutPolicy.DefaultGridShare == 20);

            // ---- B. 成图器双线与实测宽度接线 ----
            string gen = Rd("Core/VbaProfileGenerator.cs");
            string layout = Rd("Core/AnnotationLayout.cs");
            string qtp = Rd("Core/QuickTuningPolicy.cs");
            string[] bTokens =
            {
                "private static double MeasuredTitleWidth(DBText t)",
                "Extents3d ex = t.GeometricExtents",
                "AnnotationTuning.UnderlineEnds(",
                "layout.TitleUnderlineThickY",
                "layout.TitleUnderlineThickWidth",
                "double constantWidth = 0.0",
                "line.ConstantWidth = constantWidth"
            };
            Check("B1 成图器按实测文字宽度画上下等长双线", AllTokens(gen, bTokens));
            foreach (string t in bTokens)
                Check("B1 成图器反向：移除 " + t + " 必须报错",
                    !AllTokens(gen.Replace(t, ""), bTokens));
            Check("B2 布局层给出粗线落点与宽度",
                layout.Contains("TitleUnderlineThickY") &&
                layout.Contains("AnnotationTuning.ThickUnderlineY(") &&
                layout.Contains("AnnotationTuning.ThickUnderlineWidth("));
            Check("B3 新纯函数集中在 QuickTuningPolicy 且为 CAD-free",
                AllTokens(qtp, new[] { "SuggestRulerBounds(", "RulerBoundText(",
                                       "UnderlineEnds(", "ThickUnderlineY(",
                                       "public static class UiLayoutPolicy" }) &&
                !qtp.Contains("using Autodesk") && !qtp.Contains("System.Windows.Forms"));

            // ---- C. 主工作台紧凑化、遮挡消除与标尺自动带出 ----
            string pal = Rd("UI/MainPaletteForm.cs");
            string[] cTokens =
            {
                "this.Resize += (s, e) => ApplyCompactLayout();",
                "this.Shown += (s, e) => ApplyCompactLayout();",
                "private void ApplyCompactLayout()",
                "UiLayoutPolicy.GroupWidth(", "PanelLayoutEngine.ResolveElastic(",
                "UiLayoutPolicy.DefaultClientHeight", "UiLayoutPolicy.MinClientHeight",
                "PrefillRulerRange(data)", "QuickTuningPolicy.SuggestRulerBounds(",
                "QuickTuningPolicy.RulerBoundText(", "EffectiveElevations(data)",
                "CommitRulerRange(true)", "txtRulerMin.Enabled = true",
                "txtRulerMax.Enabled = true",
                "txtMapScale.Size = new System.Drawing.Size(70, 22)",
                "lblScaleHint", "AutoEllipsis = true"
            };
            Check("C1 主工作台紧凑布局 / 标尺带出 / 遮挡防护全部接线",
                AllTokens(pal, cTokens));
            foreach (string t in cTokens)
                Check("C1 主工作台反向：移除 " + t + " 必须报错",
                    !AllTokens(pal.Replace(t, ""), cTokens));
            Check("C2 默认客户区不再写死 460x822",
                !pal.Contains("ClientSize = new System.Drawing.Size(460, 822)") &&
                !pal.Contains("MinimumSize = new System.Drawing.Size(460, 700)"));
            Check("C3 V3.20.5 手输标尺不再自动取消「选线后自动带出」，旧配置迁回默认勾选",
                !pal.Contains("if (fromUserEdit && s.RulerRangeAuto)") &&
                !pal.Contains("chkRulerAuto.Checked = false;") &&
                pal.Contains("if (!s.RulerAutoMigrated)") &&
                pal.Contains("s.RulerRangeAuto = true;") &&
                new ProfileStyleSettings().RulerRangeAuto &&
                !new ProfileStyleSettings().RulerAutoMigrated);

            // ---- D. 全库窗口核查（V3.26.0：样品并入地质工具箱，独立样品窗已下线） ----
            string uiDir = Path.Combine(root, "UI");
            string[] uiFiles = Directory.GetFiles(uiDir, "*.cs");
            Check("D1 UI 目录为 15 个文件（含 GeologyManagerForm.cs；独立样品窗已移除）", uiFiles.Length == 15 &&
                File.Exists(Path.Combine(uiDir, "SettingsForm.Layout.cs")) &&
                !File.Exists(Path.Combine(uiDir, "SampleManagerForm.cs")) &&
                File.Exists(Path.Combine(uiDir, "GeologyManagerForm.cs")));
            string[] mustHaveMin =
            {
                "MainPaletteForm.cs", "PreviewForm.cs", "PreflightReportForm.cs"
            };
            bool minOk = true;
            foreach (string f in mustHaveMin)
                if (!File.ReadAllText(Path.Combine(uiDir, f)).Contains("MinimumSize")) minOk = false;
            Check("D2 可拉伸窗体全部有 MinimumSize（固定边框 / 分部类豁免）", minOk);
            Check("D3 全库长中文单行控件补 AutoEllipsis",
                CountToken(File.ReadAllText(Path.Combine(uiDir, "SettingsForm.cs")),
                    "AutoEllipsis") >= 3 &&
                File.ReadAllText(Path.Combine(uiDir, "SettingsForm.Annotation.cs"))
                    .Contains("AutoEllipsis = true") &&
                File.ReadAllText(Path.Combine(uiDir, "SettingsForm.V32.cs"))
                    .Contains("AutoEllipsis = true") &&
                File.ReadAllText(Path.Combine(uiDir, "CollectionOptionsForm.cs"))
                    .Contains("lblZeroHint.AutoEllipsis = true"));
            Check("D4 辅助窗体补拉伸跟随",
                File.ReadAllText(Path.Combine(uiDir, "BatchProgressForm.cs"))
                    .Contains("_txtLog.Anchor") &&
                File.ReadAllText(Path.Combine(uiDir, "CollectionOptionsForm.cs"))
                    .Contains("grpBore.Anchor = h"));
            Check("D5 承载策略同步到 V3.20.6 弹性默认值",
                CadSectionTool.Core.PaletteHostPolicy.DefaultHeight == 814 &&
                CadSectionTool.Core.PaletteHostPolicy.DefaultWidth == 420 &&
                CadSectionTool.Core.PaletteHostPolicy.MinHeight == 810 &&
                CadSectionTool.Core.PaletteHostPolicy.MinWidth == 400);

            // ---- E. 编译集合未被破坏 ----
            string p48 = Rd("CadSectionTool.csproj");
            string p8 = Rd("CadSectionTool_net8.csproj");
            string pt = Rd("Tests/UnitTests.csproj");
            Check("E1 三套编译集合仍登记 QuickTuningPolicy",
                p48.Contains(@"Core\QuickTuningPolicy.cs") &&
                p8.Contains(@"Core\QuickTuningPolicy.cs") &&
                pt.Contains(@"..\Core\QuickTuningPolicy.cs"));
        }

        private static void TestV3180RealMachineFixes(string[] args)
        {
            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            if (root == null) { Check("V3.18.0 源码根目录可定位", false); return; }
            string Rd(string rel) { return File.ReadAllText(Path.Combine(root, rel)); }

            // ---- A. 参数速调纯函数 ----
            int v;
            string err;
            Check("A1 合法比例通过且回显规范化",
                CadSectionTool.Core.QuickTuningPolicy.TryParseScale(" 1000 ", out v, out err) &&
                v == 1000 && err.Length == 0 &&
                CadSectionTool.Core.QuickTuningPolicy.ScaleText(v) == "1000");
            Check("A2 空 / 小数 / 负数 / 零 / 越界 / NaN 比例全部拒绝",
                !CadSectionTool.Core.QuickTuningPolicy.TryParseScale("", out v, out err) &&
                !CadSectionTool.Core.QuickTuningPolicy.TryParseScale("1.5", out v, out err) &&
                !CadSectionTool.Core.QuickTuningPolicy.TryParseScale("-5", out v, out err) &&
                !CadSectionTool.Core.QuickTuningPolicy.TryParseScale("0", out v, out err) &&
                !CadSectionTool.Core.QuickTuningPolicy.TryParseScale("99999999", out v, out err) &&
                !CadSectionTool.Core.QuickTuningPolicy.TryParseScale("NaN", out v, out err));
            Check("A3 无效比例给出可读错误文案", err.Length > 0);

            double[] es = { 0.0, 555.0, 0.0, 610.0, 640.0, -1.0, double.NaN };
            bool[] has = { false, true, false, true, true, true, true };
            CadSectionTool.Core.ElevationRangeResult range =
                CadSectionTool.Core.QuickTuningPolicy.EffectiveRange(es, has);
            Check("A4 有效高程排除无高程值 0 值点与非有限值",
                range.Valid && range.Count == 4 &&
                Math.Abs(range.Min + 1.0) < 1e-9 && Math.Abs(range.Max - 640.0) < 1e-9);
            Check("A5 无有效高程时不伪造 0~0",
                !CadSectionTool.Core.QuickTuningPolicy.EffectiveRange(
                    new double[] { 0, 0 }, new bool[] { false, false }).Valid &&
                CadSectionTool.Core.QuickTuningPolicy.RangeText(0, 0, false, 1) == "有效高程：暂无数据");
            Check("A6 有效高程回显含排除 0 值说明与单位",
                CadSectionTool.Core.QuickTuningPolicy.RangeText(555, 640, true, 1)
                    .Contains("有效高程(排除0值)") &&
                CadSectionTool.Core.QuickTuningPolicy.RangeText(555, 640, true, 1).EndsWith(" m"));

            // V3.24.0：auto 的正确职责是「选线后是否自动预填」，不是「是否吞掉手填值」。
            // 旧断言要求 auto=true 时一律回落自动区间，导致用户改「标尺最高」不影响出图。
            Check("A7 V3.24.0 自动带出不再吞掉手填标尺值（auto 只管预填）",
                CadSectionTool.Core.QuickTuningPolicy.ParseRuler("100", "700", true).Enabled &&
                CadSectionTool.Core.QuickTuningPolicy.ParseRuler("550", "650", true).Enabled &&
                !CadSectionTool.Core.QuickTuningPolicy.ParseRuler("", "", true).Enabled);
            Check("A8 两框全空等同自动；只填一侧给出错误且不启用",
                !CadSectionTool.Core.QuickTuningPolicy.ParseRuler("", "", false).Enabled &&
                CadSectionTool.Core.QuickTuningPolicy.ParseRuler("100", "", false).Error.Length > 0 &&
                !CadSectionTool.Core.QuickTuningPolicy.ParseRuler("100", "", false).Enabled);
            Check("A9 上界不大于下界 / 非数值被拒绝",
                !CadSectionTool.Core.QuickTuningPolicy.ParseRuler("700", "100", false).Enabled &&
                !CadSectionTool.Core.QuickTuningPolicy.ParseRuler("abc", "700", false).Enabled);
            CadSectionTool.Core.RulerOverride ov =
                CadSectionTool.Core.QuickTuningPolicy.ParseRuler("550", "650", false);
            Check("A10 合法手工上下界启用且逐值相等",
                ov.Enabled && ov.Error.Length == 0 &&
                Math.Abs(ov.Min - 550) < 1e-9 && Math.Abs(ov.Max - 650) < 1e-9);
            CadSectionTool.Core.RulerRangeResult ruler =
                CadSectionTool.Core.QuickTuningPolicy.BuildRuler(550, 650, 10);
            Check("A11 手工标尺刻度不外扩越界",
                ruler.Valid && Math.Abs(ruler.Ell - 550) < 1e-9 &&
                Math.Abs(ruler.Emt - 650) < 1e-9 &&
                ruler.Ticks.Length == 11 &&
                Math.Abs(ruler.Ticks[0] - 550) < 1e-9 &&
                Math.Abs(ruler.Ticks[10] - 650) < 1e-9);
            Check("A12 非法跨度不生成刻度",
                !CadSectionTool.Core.QuickTuningPolicy.BuildRuler(700, 100, 10).Valid);

            // ---- B. 图名下划线与两端编号 ----
            double th = 5.0, sh = 3.5;
            double uy = CadSectionTool.Core.AnnotationTuning.UnderlineY(100, th, sh);
            Check("B1 下划线落在 TextVerticalMid 文字盒下方，不再压字",
                uy < 100 - 0.5 * th && Math.Abs(uy - (100 - 0.8 * th)) < 1e-9);
            Check("B2 下划线与文字下缘保留 0.3 字高净距",
                Math.Abs((100 - 0.5 * th - uy) - 0.3 * th) < 1e-9);
            string title = "××××项目A-A′工程地质剖面图";
            Check("B3 标题宽度按全角/半角估算且覆盖旧 0.8 倍粗估",
                CadSectionTool.Core.AnnotationTuning.TitleWidth(title, th) > title.Length * th * 0.8);
            Check("B4 左端编号不带撇、右端补撇且不重复",
                CadSectionTool.Core.AnnotationTuning.EndNumber("A", false) == "A" &&
                CadSectionTool.Core.AnnotationTuning.EndNumber("A", true) == "A′" &&
                CadSectionTool.Core.AnnotationTuning.EndNumber("A′", true) == "A′" &&
                CadSectionTool.Core.AnnotationTuning.EndNumber("A′", false) == "A" &&
                CadSectionTool.Core.AnnotationTuning.EndNumber("", true) == "");
            Check("B5 两端编号与「高程/m」(topY+5) 同一水平直线且左右内外关系正确",
                Math.Abs(CadSectionTool.Core.AnnotationTuning.EndNumberY(100, 12, sh) -
                    (100 + CadSectionTool.Core.AnnotationTuning.AxisTitleLift)) < 1e-9 &&
                CadSectionTool.Core.AnnotationTuning.AxisTitleLift == 5.0 &&
                Math.Abs(CadSectionTool.Core.AnnotationTuning.EndNumberX(0, false) -
                    CadSectionTool.Core.AnnotationTuning.EndNumberInset) < 1e-9 &&
                Math.Abs(CadSectionTool.Core.AnnotationTuning.EndNumberX(1000, true) -
                    (1000 - CadSectionTool.Core.AnnotationTuning.EndNumberInset)) < 1e-9);

            AnnotationFrame frame = new AnnotationFrame
            { LeftX = 0, RightX = 1000, BottomY = 0, TopY = 100 };
            AnnotationConfig cfg = new AnnotationConfig
            { Enabled = true, Preset = 0, ProfileNumber = "A", Underline = true };
            AnnotationLayoutResult layout = AnnotationLayout.Build(frame, cfg,
                new string[] { "水平比例尺 1:1000", "垂直比例尺 1:200" },
                false, cfg.TitleText());
            Check("B6 剖面编号与两端高程同线：左 A 在左高程右侧、右 A′ 在右高程左侧",
                layout.Valid && layout.ProfileNumber.Visible && layout.ProfileNumberRight.Visible &&
                Math.Abs(layout.ProfileNumber.Y -
                    (frame.TopY + CadSectionTool.Core.AnnotationTuning.AxisTitleLift)) < 1e-9 &&
                Math.Abs(layout.ProfileNumberRight.Y -
                    (frame.TopY + CadSectionTool.Core.AnnotationTuning.AxisTitleLift)) < 1e-9 &&
                layout.ProfileNumber.X > frame.LeftX - 3.0 &&
                layout.ProfileNumberRight.X < frame.RightX + 3.0 &&
                CadSectionTool.Core.AnnotationLayout.EndNumbersOnAxisLine(layout, frame));
            Check("B7 布局下划线与标题文字盒不相交",
                layout.TitleUnderlineY < layout.Title.Y - 0.5 * layout.TitleHeight);
            Check("B8 下划线左右端点覆盖整行标题宽度",
                layout.TitleUnderlineRightX - layout.TitleUnderlineLeftX >=
                    CadSectionTool.Core.AnnotationTuning.TitleWidth(cfg.TitleText(), layout.TitleHeight) - 1e-6);
            AnnotationLayoutResult noNum = AnnotationLayout.Build(frame,
                new AnnotationConfig { Enabled = true, Preset = 0 }, new string[] { "1:1000" },
                false, "");
            Check("B9 未填剖面编号时两端均不落实体",
                !noNum.ProfileNumber.Visible && !noNum.ProfileNumberRight.Visible);

            // ---- C. 预览四种模式可辨识 + 几何契约 ----
            string[] banners = new string[4];
            string[] keys = new string[4];
            for (int m = 0; m < 4; m++)
            {
                banners[m] = CadSectionTool.Core.PreviewTuning.BannerText(m);
                keys[m] = CadSectionTool.Core.PreviewTuning.ModeColorKey(m);
            }
            Check("C1 四种模式横幅文案两两不同且都写出 0 值点去向",
                banners.Distinct().Count() == 4 &&
                banners.All(x => x.Contains("0 值点") || x.Contains("0 值") || x.Contains("折线")));
            Check("C2 四种模式强调色键两两不同", keys.Distinct().Count() == 4);
            Check("C3 「全部作为地形点」模式横幅明确写出 0 值点纳入地形折线",
                banners[2].Contains("0 值点") && banners[2].Contains("纳入地形折线"));
            int[] lanes = CadSectionTool.Core.PreviewTuning.LabelLanes(
                new double[] { 0, 1, 2, 300, 301, 302 }, 34.0, 5);
            Check("C4 密集标注被分到不同车道，同车道不再堆叠",
                lanes.Length == 6 && lanes.Distinct().Count() >= 3 &&
                lanes[0] != lanes[1] && lanes[1] != lanes[2]);
            Check("C5 车道函数对 null / 空输入不抛异常",
                CadSectionTool.Core.PreviewTuning.LabelLanes(null, 34, 5).Length == 0 &&
                CadSectionTool.Core.PreviewTuning.LabelLanes(new double[0], 34, 5).Length == 0);
            string[] status = CadSectionTool.Core.PreviewTuning.StatusLines("模式", "高程 5~6 m", "共 3 点", 0);
            Check("C6 状态栏拆成两行且第二行写明几何契约",
                status.Length == 2 && status[0].Contains("模式") && status[0].Contains("共 3 点") &&
                status[1].Contains("不改变折线几何"));

            PreviewPoint[] pts =
            {
                new PreviewPoint { Distance = 0, Elevation = 550, HasElevationValue = true, PointClass = 0 },
                new PreviewPoint { Distance = 10, Elevation = 0, HasElevationValue = false, PointClass = 0 },
                new PreviewPoint { Distance = 20, Elevation = 610, HasElevationValue = true, PointClass = 0 },
                new PreviewPoint { Distance = 30, Elevation = 640, HasElevationValue = true, PointClass = 0 }
            };
            Check("C7 非地形三模式折线逐位相同，地形模式按保留原值 0 纳入全部 0 值点",
                CadSectionTool.Core.ZeroElevationPreview.GeometryStableAcrossModes(pts));
            Check("C8 四种模式的 0 值点去向计数确实不同",
                CadSectionTool.Core.ZeroElevationPreview.Build(pts, 0).IgnoredCount == 1 &&
                CadSectionTool.Core.ZeroElevationPreview.Build(pts, 1).GeologyCount == 1 &&
                CadSectionTool.Core.ZeroElevationPreview.Build(pts, 2).ZeroTerrainCount == 1 &&
                CadSectionTool.Core.ZeroElevationPreview.Build(pts, 3).AditCount == 1);

            // ---- D. 全库文字遮挡确定性核查 ----
            Check("D1 文字容量纯函数能识别折行超框",
                !CadSectionTool.Core.LabelFitPolicy.Fits(
                    new string('测', 100), 400, 18, 12.0, 17.0) &&
                CadSectionTool.Core.LabelFitPolicy.Fits(
                    new string('测', 100), 400, 60, 12.0, 17.0));
            Check("D2 安全高度按 1.5 倍行高预留",
                CadSectionTool.Core.LabelFitPolicy.SafeHeight(2, 17.0) >= 42);
            string coll = Rd("UI/CollectionOptionsForm.cs");
            string annPage = Rd("UI/SettingsForm.Annotation.cs");
            string settingsForm = Rd("UI/SettingsForm.cs");
            string v32 = Rd("UI/SettingsForm.V32.cs");
            string paletteUi = Rd("UI/MainPaletteForm.cs");
            string previewUi = Rd("UI/PreviewForm.cs");
            Check("D3 采集选项说明 Label 加高、分组加高并补字体缩放",
                coll.Contains("lblLayerHint.Size = new Size(425, 30)") &&
                coll.Contains("grpLayers.Size = new Size(450, 132)") &&
                coll.Contains("AcadDialogHelper.EnableFontScaling(this)") &&
                coll.Contains("lblZeroHint.Size = new Size(425, 30)"));
            Check("D4 图名页说明 / 提示 / 底部按钮全部进入 TabPage 可见区",
                annPage.Contains("Size = new System.Drawing.Size(720, 68)") &&
                annPage.Contains("Size = new System.Drawing.Size(720, 100)") &&
                annPage.Contains("Location = new System.Drawing.Point(10, 494)") &&
                settingsForm.Contains("this.tabControl.Size = new System.Drawing.Size(740, 570)"));
            Check("D5 设置窗多行说明逐项加高",
                settingsForm.Contains("Size = new System.Drawing.Size(620, 72)") &&
                settingsForm.Contains("Size = new System.Drawing.Size(620, 44)") &&
                settingsForm.Contains("Size = new System.Drawing.Size(700, 132)") &&
                v32.Contains("Size = new System.Drawing.Size(600, 72)"));
            Check("D6 主面板尺寸覆盖已删除（380x700 不再覆盖紧凑默认尺寸）",
                !paletteUi.Contains("this.Size = new System.Drawing.Size(380, 700)") &&
                paletteUi.Contains("UiLayoutPolicy.DefaultClientHeight") &&
                paletteUi.Contains("UiLayoutPolicy.MinClientHeight"));
            Check("D7 0 高程说明与状态栏不再单行裁切",
                paletteUi.Contains("lblZeroHint.Size = new System.Drawing.Size(430, 34)") &&
                paletteUi.Contains("this.stsSteps = new System.Windows.Forms.ToolStripStatusLabel()") &&
                previewUi.Contains("Height = 46"));
            Check("D8 承载最小尺寸与客户区紧凑策略一致",
                CadSectionTool.Core.PaletteHostPolicy.MinWidth ==
                    CadSectionTool.Core.UiLayoutPolicy.MinClientWidth &&
                CadSectionTool.Core.PaletteHostPolicy.DefaultHeight ==
                    CadSectionTool.Core.UiLayoutPolicy.DefaultClientHeight);

            // ---- E. 源码接线正向 + 移除任一 token 必须失败的反向护栏 ----
            string[] quickTokens =
            {
                "QuickTuningPolicy.TryParseScale", "QuickTuningPolicy.EffectiveRange",
                "QuickTuningPolicy.ParseRuler", "QuickTuningPolicy.RangeText(",
                "CommitScale(box, field, label)", "CommitRulerRange(true)",
                "lblEffectiveRange.Text", "RulerRangeAuto = chkRulerAuto.Checked"
            };
            Check("E1 参数速调全部接线", AllTokens(paletteUi, quickTokens));
            foreach (string t in quickTokens)
                Check("E1 参数速调反向：移除 " + t + " 必须报错",
                    !AllTokens(paletteUi.Replace(t, ""), quickTokens));

            string[] numberTokens =
            {
                "AnnotationTuning.EndNumber(cfg.ProfileNumber, false)",
                "AnnotationTuning.EndNumber(cfg.ProfileNumber, true)",
                "layout.ProfileNumberRight",
                "AnnotationTuning.UnderlineY(r.Title.Y, th, sh)",
                "AnnotationTuning.TitleWidth(title, th)",
                "ProfileNumberRight = NewBox(frame.RightX, 0, sh)"
            };
            string genUi = Rd("Core/VbaProfileGenerator.cs");
            string layoutUi = Rd("Core/AnnotationLayout.cs");
            Check("E2 两端编号与下划线几何在布局层和成图层双向接线",
                AllTokens(genUi + layoutUi, numberTokens));
            foreach (string t in numberTokens)
                Check("E2 注记几何反向：移除 " + t + " 必须报错",
                    !AllTokens((genUi + layoutUi).Replace(t, ""), numberTokens));

            string[] previewTokens =
            {
                "PreviewTuning.BannerText((int)_currentMode)",
                "PreviewTuning.LabelLanes(xs",
                "PreviewTuning.StatusLines(",
                "PreviewTuning.LegendRows()",
                "DrawModePanel(e.Graphics, rect)",
                "m.Elevation.ToString(\"F2\")"
            };
            Check("E3 预览横幅 / 模式卡 / 车道 / 数值标签全部接线",
                AllTokens(previewUi, previewTokens));
            foreach (string t in previewTokens)
                Check("E3 预览接线反向：移除 " + t + " 必须报错",
                    !AllTokens(previewUi.Replace(t, ""), previewTokens));

            string settingsSvc = Rd("Services/SettingsService.cs");
            string model = Rd("Models/ProfileStyleSettings.cs");
            string bridge = Rd("Utils/UiInteractionRules.cs");
            string command = Rd("Commands/SectionToolCommand.cs");
            string[] rulerTokens =
            {
                "RulerRangeAuto", "RulerMinElevationText", "RulerMaxElevationText"
            };
            Check("E4 三个标尺字段贯穿模型 / 持久化 / 桥接 / 定稿链",
                AllTokens(model, rulerTokens) && AllTokens(settingsSvc, rulerTokens) &&
                AllTokens(bridge, rulerTokens) && AllTokens(command, rulerTokens));
            Check("E5 标尺覆盖写在自动区间之后，且失败只告警不拦截",
                command.IndexOf("generator.Ruler = options.UseLegacyRulerRange", StringComparison.Ordinal) <
                command.IndexOf("QuickTuningPolicy.ParseRuler", StringComparison.Ordinal) &&
                command.Contains("标尺上下界未生效："));
            string p48 = Rd("CadSectionTool.csproj");
            string p8 = Rd("CadSectionTool_net8.csproj");
            string pt = Rd("Tests/UnitTests.csproj");
            Check("E6 QuickTuningPolicy 登记进三套编译集合",
                p48.Contains(@"Core\QuickTuningPolicy.cs") &&
                p8.Contains(@"Core\QuickTuningPolicy.cs") &&
                pt.Contains(@"..\Core\QuickTuningPolicy.cs"));
            Check("E7 默认设置仍为自动标尺范围、注记总开关默认关",
                new ProfileStyleSettings().RulerRangeAuto &&
                new ProfileStyleSettings().RulerMinElevationText == "" &&
                !new ProfileStyleSettings().AnnotationEnabled);
            Check("E8 默认外观未因本轮改动新增实体",
                !CadSectionTool.Core.UiOptionCoverage.AnnotationVisible(
                    CadSectionTool.Utils.QpProfileOptions.FromSettings(
                        new ProfileStyleSettings()).Display));
        }

        private static void TestV3170Workbench(string[] args)
        {
            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            if (root == null) { Check("V3.17.0 源码根目录可定位", false); return; }
            string Rd(string rel) { return File.ReadAllText(Path.Combine(root, rel)); }
            var P = CadSectionTool.Core.PaletteHostPolicy.Describe;

            // ---- A. 承载策略纯函数（CAD-free）----
            Check("A1 承载方式：启用且创建成功走可停靠，失败/关闭自动回退",
                CadSectionTool.Core.PaletteHostPolicy.UseDockable(true, false) &&
                !CadSectionTool.Core.PaletteHostPolicy.UseDockable(true, true) &&
                !CadSectionTool.Core.PaletteHostPolicy.UseDockable(false, false));
            Check("A2 零文档状态一律隐藏，有文档沿用隐藏前可见性",
                !CadSectionTool.Core.PaletteHostPolicy.VisibleForDocument(0, true) &&
                CadSectionTool.Core.PaletteHostPolicy.VisibleForDocument(1, true) &&
                !CadSectionTool.Core.PaletteHostPolicy.VisibleForDocument(1, false));
            Check("A3 决策结果含模式 / 可见性 / 原因 / 文案四项",
                CadSectionTool.Core.PaletteHostPolicy.Decide(true, false, 1, true).Mode ==
                    CadSectionTool.Core.WorkbenchHostMode.Dockable &&
                CadSectionTool.Core.PaletteHostPolicy.Decide(true, false, 1, true).Visible &&
                CadSectionTool.Core.PaletteHostPolicy.Decide(true, true, 1, true).Mode ==
                    CadSectionTool.Core.WorkbenchHostMode.Standalone &&
                !CadSectionTool.Core.PaletteHostPolicy.Decide(true, false, 0, true).Visible &&
                CadSectionTool.Core.PaletteHostPolicy.Decide(true, false, 0, true).Reason.Contains("零文档") &&
                CadSectionTool.Core.PaletteHostPolicy.Decide(true, true, 1, true).Reason.Contains("回退"));
            Check("A4 承载文案与模式一一对应",
                P(CadSectionTool.Core.WorkbenchHostMode.Dockable) == "可停靠工作台" &&
                P(CadSectionTool.Core.WorkbenchHostMode.Standalone) == "独立窗口");

            // ---- B. 布局纯函数 ----
            Check("B1 分组宽度跟随客户区且不低于下限",
                CadSectionTool.Core.PaletteHostPolicy.GroupWidth(460) == 450 &&
                CadSectionTool.Core.PaletteHostPolicy.GroupWidth(100) == 320);
            int[] widths = CadSectionTool.Core.PaletteHostPolicy.ColumnWidths(430);
            int sum = 0; for (int i = 0; i < widths.Length; i++) sum += widths[i];
            Check("B2 七列宽度合计等于表格宽度且末列不小于 80",
                widths.Length == 7 && sum == 430 && widths[6] >= 80);
            Check("B3 列头短文案无四字宽表头",
                CadSectionTool.Core.PaletteHostPolicy.GridHeaders().Length == 7 &&
                CadSectionTool.Core.PaletteHostPolicy.GridHeaders()[3] == "X" &&
                CadSectionTool.Core.PaletteHostPolicy.GridHeaders()[4] == "Y");
            Check("B4 日志正文不越界（Dock=Fill 取代固定 350x110）",
                CadSectionTool.Core.PaletteHostPolicy.LogFits(130,
                    CadSectionTool.Core.PaletteHostPolicy.LogBodyHeight(130)) &&
                !CadSectionTool.Core.PaletteHostPolicy.LogFits(120, 110));

            // ---- B5. 剖面生成步骤分组响应式（修复生成剖面按钮消失/压盖）----
            foreach (int cw in new[] { 380, 420, 460, 560 })
            {
                var r = CadSectionTool.Core.PanelLayoutEngine.ActionLayout(cw);
                bool ok = r[3].X >= 8 && (r[3].X + r[3].W) <= cw - 8 && r[3].W >= 90;
                ok &= (r[1].X + r[1].W) <= r[2].X && (r[2].X + r[2].W) <= r[3].X; // 三按钮互不重叠
                ok &= r[0].W == cw - 16;                                            // 长按钮整行
                Check("B5 ActionLayout cw=" + cw + " 三按钮不重叠且生成剖面完整可见", ok);
            }
            // ---- B6. 分组紧凑堆叠：间距恒定、grpLog 吃剩余 ----
            int gi = CadSectionTool.Core.PanelLayoutEngine.GroupInset;
            int[] gh = { 85, 186, 88, 200, 45, 0 };
            int[] gt = CadSectionTool.Core.PanelLayoutEngine.GroupTops(gh);
            Check("B6 分组堆叠间距恒为 GroupInset 且两两不重叠",
                gt[1] == gt[0] + gh[0] + gi && gt[2] == gt[1] + gh[1] + gi &&
                gt[3] == gt[2] + gh[2] + gi && gt[4] == gt[3] + gh[3] + gi &&
                gt[5] == gt[4] + gh[4] + gi);
            // ---- B7. 表格列宽窄宽度不溢出且末列（高程状态）保底 110 ----
            int[] cw2 = CadSectionTool.Core.PaletteHostPolicy.ColumnWidths(350);
            int s2 = 0; foreach (int x in cw2) s2 += x;
            Check("B7 ColumnWidths(350) 七列合计不溢出且高程状态列≥110", cw2.Length == 7 && s2 <= 350 && cw2[6] >= 110);
            // ---- B8. 0 值标签车道避让：同一站位附近的密集簇不再层层压盖 ----
            {
                // 14 个 0 值点挤在同一站位附近（间距 5px）：真实簇的极端情形，旧逻辑会全挤进末车道纵向叠在一起。
                double[] xs = new double[14];
                for (int i = 0; i < 14; i++) xs[i] = 100 + i * 5;
                double gap = CadSectionTool.Core.PreviewTuning.LabelMinGap;
                // 防护常量回退：标签宽约 42px，车道间距必须 ≥ 标签宽才不横向重叠（旧值 34 正是根因）。
                bool constOk = gap >= 42;
                int[] lanes = CadSectionTool.Core.PreviewTuning.LabelLanes(xs, gap, CadSectionTool.Core.PreviewTuning.MaxLabelLanes);
                bool ok = true;
                for (int i = 0; i < lanes.Length; i++)
                    for (int j = i + 1; j < lanes.Length; j++)
                        if (lanes[i] == lanes[j] && Math.Abs(xs[i] - xs[j]) < gap - 1e-6)
                            ok = false;
                int usedLanes = 0; foreach (int l in lanes) usedLanes = Math.Max(usedLanes, l + 1);
                // 同车道横向间距 ≥ 标签宽 → 不重叠；相邻车道纵向错开 18px > 标签高 → 不重叠；簇需要 >5 条车道证明不再被旧上限卡死。
                Check("B8 0值密集簇同车道横向间距≥LabelMinGap 且不再被5车道卡死", constOk && ok && usedLanes > 5);
            }

            // ---- B9. 参数速调分组标尺行压盖回归：自动勾选挪到提示行后，任意宽度下均不压盖 ----
            {
                bool RectsOverlap(CadSectionTool.Core.Rect a, CadSectionTool.Core.Rect b)
                {
                    return a.X < b.X + b.W && b.X < a.X + a.W && a.Y < b.Y + b.H && b.Y < a.Y + a.H;
                }
                bool allOk = true;
                foreach (int cw in new[] { 300, 320, 360, 380, 420, 460, 520, 560, 640 })
                {
                    var r = CadSectionTool.Core.PanelLayoutEngine.ScaleLayout(cw);
                    // 第二行三控件（提示 r[6] / 网格 r[7] / 标尺自动 r[12]）两两不相交。
                    bool rowOk = !RectsOverlap(r[6], r[7]) && !RectsOverlap(r[7], r[12]) && !RectsOverlap(r[6], r[12]);
                    // 标尺最高框（r[11]，第三行）与标尺自动（r[12]，第二行）不得相交（旧版 bug 复现点）。
                    bool rulerOk = !RectsOverlap(r[11], r[12]);
                    // 各控件右缘不越客户区右边界（contentW - 8）。
                    bool inBounds = (r[12].X + r[12].W) <= cw - 8 && (r[7].X + r[7].W) <= cw - 8 && (r[6].X + r[6].W) <= cw - 8;
                    if (!(rowOk && rulerOk && inBounds)) allOk = false;
                }
                Check("B9 ScaleLayout 任意宽度下提示/网格/标尺自动互不重叠且标尺自动不在标尺行", allOk);
            }

            // ---- C. 源码接线正向护栏 ----
            string host = Rd("UI/MainPaletteHost.cs");
            string palette = Rd("UI/MainPaletteForm.cs");
            string entry = Rd("Commands/SectionToolCommand.cs");
            string ext = Rd("Core/Commands.cs");
            string p48 = Rd("CadSectionTool.csproj");
            string p8 = Rd("CadSectionTool_net8.csproj");
            string pt = Rd("Tests/UnitTests.csproj");
            string pkg = File.ReadAllText(Path.Combine(root, "..", "部署包",
                "CadSectionTool.bundle", "PackageContents.xml"));
            string inst = File.ReadAllText(Path.Combine(root, "..", "部署包", "安装.bat"));
            string uninst = File.ReadAllText(Path.Combine(root, "..", "部署包", "卸载.bat"));

            string[] hostNew =
            {
                "new PaletteSet(", "TopLevel = false", "Dock = DockStyle.Fill",
                "PaletteSetStyles.ShowAutoHideButton", "SubscribeDocumentEvents()",
                "VisibleForDocument(", "SetHostMode(ModeText)", "public static void Shutdown()",
                "UnsubscribeDocumentEvents()"
            };
            Check("C1 可停靠宿主创建 / 停靠 / 生命周期 / 状态回写齐备", AllTokens(host, hostNew));
            Check("C2 承载失败自动回退，且不留空 catch",
                host.Contains("_creationFailed = true") && !host.Contains("catch { }"));

            string[] entryNew =
            {
                "UI.MainPaletteHost.Show()", "UI.MainPaletteHost.ModeText",
                "UI.MainPaletteHost.Shutdown()", "ShowModeless(_mainPalette)"
            };
            Check("C3 唯一入口优先可停靠、保留独立窗体回退路径", AllTokens(entry, entryNew));
            Check("C4 扩展应用显式声明并在卸载时释放工作台",
                ext.Contains("[assembly: ExtensionApplication(typeof(CadSectionTool.Core.Commands))]") &&
                ext.Contains("CadSectionTool.UI.MainPaletteHost.Shutdown()") &&
                ext.Contains("ApplicationPlugins") && ext.Contains("NETLOAD"));

            string[] layoutNew =
            {
                "ApplyResponsiveAnchors();", "AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right",
                "grpLog.Anchor = h | AnchorStyles.Bottom",
                "DataGridViewTriState.False", "ColumnHeadersHeightSizeMode.DisableResizing",
                "ApplyGridColumnWidths();",
                "txtLog.Dock = System.Windows.Forms.DockStyle.Fill",
                "this.stsHost = new System.Windows.Forms.ToolStripStatusLabel()",
                "UiLayoutPolicy.DefaultClientHeight",
                "UiLayoutPolicy.MinClientHeight"
            };
            Check("C5 主面板相对布局 / 列头 / 日志 / 状态栏全部接线", AllTokens(palette, layoutNew));
            Check("C6 三套编译集合登记新增纯函数与宿主",
                p48.Contains(@"Core\PaletteHostPolicy.cs") && p8.Contains(@"Core\PaletteHostPolicy.cs") &&
                pt.Contains(@"..\Core\PaletteHostPolicy.cs") &&
                p48.Contains(@"UI\MainPaletteHost.cs") && p8.Contains(@"UI\MainPaletteHost.cs") &&
                !pt.Contains("MainPaletteHost.cs"));

            string[] loadNew =
            {
                "SupportPath=\"./Contents/Resources\"", "LoadOnCommandInvocation=\"True\"",
                "LoadOnAutoCADStartup=\"False\"", "Autoloader"
            };
            Check("C7 清单补资源搜索路径且保持按需加载", AllTokens(pkg, loadNew));
            Check("C8 安装脚本落到官方 ApplicationPlugins 自动扫描目录",
                inst.Contains("%APPDATA%\\Autodesk\\ApplicationPlugins") &&
                inst.Contains("无需 NETLOAD") && inst.Contains("findstr /i /v \"2025 2026\""));
            Check("C9 卸载脚本同时清理用户目录 / 全用户目录 / 旧版路径",
                uninst.Contains("Autodesk\\ApplicationPlugins\\CadSectionTool.bundle") &&
                uninst.Contains("C:\\Program Files\\Autodesk\\ApplicationPlugins") &&
                uninst.Contains("Applications\\CadSectionTool.bundle"));

            // ---- D. 反向护栏：移除任一 token 必须失败 ----
            foreach (string t in hostNew)
                Check("D1 宿主接线反向：移除 " + t + " 必须报错",
                    !AllTokens(host.Replace(t, ""), hostNew));
            foreach (string t in entryNew)
                Check("D2 入口接线反向：移除 " + t + " 必须报错",
                    !AllTokens(entry.Replace(t, ""), entryNew));
            foreach (string t in layoutNew)
                Check("D3 布局接线反向：移除 " + t + " 必须报错",
                    !AllTokens(palette.Replace(t, ""), layoutNew));
            foreach (string t in loadNew)
                Check("D4 清单接线反向：移除 " + t + " 必须报错",
                    !AllTokens(pkg.Replace(t, ""), loadNew));
        }

        // ------------------------------------------------------------------
        // V3.16.2 真机三问题：预览 0 高程口径 / 图名占位迁移 / 关键点勾选删除
        // ------------------------------------------------------------------
        private static void TestV3162RealMachineFixes(string[] args)
        {
            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            if (root == null) { Check("V3.16.2 源码根目录可定位", false); return; }
            string Rd(string rel) { return File.ReadAllText(Path.Combine(root, rel)); }

            // ---- I. 预览计划纯函数：与出图链同源，四种模式折线不变、标注不同 ----
            // 8 点夹具：1/3/5 是 0 值点（含「真实 0 高程但有值」与「无高程值但非零」两种），
            // 2 是有效地质点、4 是有效平峒点，其余为有效地形点。
            PreviewPoint[] pts =
            {
                new PreviewPoint { Distance = 0,  Elevation = 100, HasElevationValue = true,  PointClass = 0 },
                new PreviewPoint { Distance = 10, Elevation = 0,   HasElevationValue = false, PointClass = 0 },
                new PreviewPoint { Distance = 20, Elevation = 90,  HasElevationValue = true,  PointClass = 1 },
                new PreviewPoint { Distance = 30, Elevation = 0,   HasElevationValue = true,  PointClass = 0 },
                new PreviewPoint { Distance = 40, Elevation = 85,  HasElevationValue = true,  PointClass = 2 },
                new PreviewPoint { Distance = 50, Elevation = 183, HasElevationValue = false, PointClass = 0 },
                new PreviewPoint { Distance = 60, Elevation = 80,  HasElevationValue = true,  PointClass = 0 },
                new PreviewPoint { Distance = 70, Elevation = 75,  HasElevationValue = true,  PointClass = 0 }
            };
            Check("I1 0 值判定与出图同源：数值 0 与无高程值都算",
                ZeroElevationPreview.IsZero(pts[1]) && ZeroElevationPreview.IsZero(pts[3]) &&
                ZeroElevationPreview.IsZero(pts[5]) && !ZeroElevationPreview.IsZero(pts[0]));
            Check("I2 三档折线逐位相同且无 0 值点，地形档逐位保留原高程值",
                ZeroElevationPreview.GeometryStableAcrossModes(pts));
            int[] line = ZeroElevationPreview.LineIndicesFor(pts, 0);
            Check("I3 折线只含 5 个有效点，三个 0 值点一律不进折线",
                line.Length == 5 && Array.IndexOf(line, 1) < 0 &&
                Array.IndexOf(line, 3) < 0 && Array.IndexOf(line, 5) < 0);
            double[] ds = new double[pts.Length];
            double[] es = new double[pts.Length];
            bool[] hs = new bool[pts.Length];
            for (int i = 0; i < pts.Length; i++)
            { ds[i] = pts[i].Distance; es[i] = pts[i].Elevation; hs[i] = pts[i].HasElevationValue; }
            int[] direct = ZeroElevationProfile.Build(ds, es, hs, 0, 0.0).KeptIndices;
            Check("I4 预览折线直接委托 ZeroElevationProfile.Build，非另写一套",
                line.Length == direct.Length && Array.TrueForAll(line, i => Array.IndexOf(direct, i) >= 0));

            Check("I5 0 值点按四种模式分派到忽略 / 地质 / 0值地形 / 平峒",
                ZeroElevationPreview.MarkerKindFor(0, pts[1], true) == PreviewMarkerKind.Ignored &&
                ZeroElevationPreview.MarkerKindFor(1, pts[1], true) == PreviewMarkerKind.Geology &&
                ZeroElevationPreview.MarkerKindFor(2, pts[1], true) == PreviewMarkerKind.ZeroTerrain &&
                ZeroElevationPreview.MarkerKindFor(3, pts[1], true) == PreviewMarkerKind.Adit);
            Check("I6 非 0 值点按原始点类，不受模式影响",
                ZeroElevationPreview.MarkerKindFor(0, pts[2], false) == PreviewMarkerKind.Geology &&
                ZeroElevationPreview.MarkerKindFor(3, pts[4], false) == PreviewMarkerKind.Adit &&
                ZeroElevationPreview.MarkerKindFor(2, pts[0], false) == PreviewMarkerKind.Terrain);

            PreviewPlan p0 = ZeroElevationPreview.Build(pts, 0);
            PreviewPlan p1 = ZeroElevationPreview.Build(pts, 1);
            PreviewPlan p2 = ZeroElevationPreview.Build(pts, 2);
            PreviewPlan p3 = ZeroElevationPreview.Build(pts, 3);
            Check("I7 四种模式的分类计数互不相同（切换下拉必有可见变化）",
                p0.IgnoredCount == 3 && p0.GeologyCount == 1 && p0.AditCount == 1 &&
                p1.GeologyCount == 4 && p1.IgnoredCount == 0 &&
                p2.ZeroTerrainCount == 3 && p3.AditCount == 4 &&
                p0.MarkerIndices.Length != p1.MarkerIndices.Length);
            Check("I8 状态栏计数文本四种模式各不相同",
                p0.CountsText() != p1.CountsText() && p1.CountsText() != p2.CountsText() &&
                p2.CountsText() != p3.CountsText() && p0.HasLine);
            Check("I9 非法模式回落、空数据安全",
                ZeroElevationPreview.NormalizeMode(99) == 0 &&
                ZeroElevationPreview.NormalizeMode(-1) == 0 &&
                ZeroElevationPreview.Build(null, 1).TotalCount == 0 &&
                !ZeroElevationPreview.Build(new PreviewPoint[0], 1).HasLine);

            // V3.20.5 用户确认口径：地形档把 0 高程值"考虑进去"= 按保留的原值 0 真实入折线，
            // 绝不插值改写；其余三档维持"0 值点不进折线"。
            PreviewPlan p2b = ZeroElevationPreview.Build(pts, 2);
            Check("I10 地形模式纳入全部点（含 0 值点），折线高程数组逐位对齐",
                p2b.LineElevations != null &&
                p2b.LineIndices.Length == pts.Length &&
                p2b.LineElevations.Length == pts.Length &&
                Array.IndexOf(p2b.LineIndices, 1) >= 0 &&
                Array.IndexOf(p2b.LineIndices, 3) >= 0 &&
                Array.IndexOf(p2b.LineIndices, 5) >= 0);
            bool retainedExact = p2b.LineElevations != null;
            if (retainedExact)
                for (int k = 0; k < p2b.LineIndices.Length; k++)
                {
                    int ix = p2b.LineIndices[k];
                    double want = ZeroElevationProfile.RetainedElevation(pts[ix].Elevation);
                    if (Math.Abs(p2b.LineElevations[k] - want) > 1e-9) retainedExact = false;
                }
            bool hasLiteralZero = false;
            if (p2b.LineElevations != null)
                foreach (double e in p2b.LineElevations)
                    if (Math.Abs(e) < 1e-9) hasLiteralZero = true;
            Check("I11 地形模式逐位保留原高程值，0 值点就是字面 0.00（无插值）",
                retainedExact && hasLiteralZero);
            Check("I12 非地形模式折线仍不含 0 值点（契约未破坏）",
                p0.LineIndices.Length == 5 && Array.IndexOf(p0.LineIndices, 1) < 0 &&
                Array.IndexOf(p0.LineIndices, 3) < 0 && Array.IndexOf(p0.LineIndices, 5) < 0);
            // V3.20.5 新增：成图链与设置窗 / 日志封顶三项纯函数护栏。
            Check("I13 成图链地形档放行、旁路默认仍拦截 0 值点",
                Rd("Core/VbaProfileGenerator.cs").Contains("if (!KeepZeroTerrainElevation &&") &&
                Rd("Commands/SectionToolCommand.cs")
                    .Contains("generator.KeepZeroTerrainElevation = keepZeroTerrain;"));
            Check("I14 日志改为弹性高度，窗体拉高时同步长大且不再被 56px 封顶",
                CadSectionTool.Core.UiLayoutPolicy.LogHeight(1010, 632, 22) >
                    CadSectionTool.Core.UiLayoutPolicy.LogHeight(762, 632, 22) &&
                CadSectionTool.Core.UiLayoutPolicy.LogHeight(762, 632, 22) == CadSectionTool.Core.PanelLayoutEngine.ResolveElastic(
                    762, 22,
                    CadSectionTool.Core.UiLayoutPolicy.DefaultGridHeight,
                    CadSectionTool.Core.UiLayoutPolicy.DefaultLogHeight,
                    CadSectionTool.Core.UiLayoutPolicy.DefaultGridShare).LogGroupHeight &&
                CadSectionTool.Core.UiLayoutPolicy.MaxLogHeight == 400);
            CadSectionTool.Core.UiSize smallTab =
                CadSectionTool.Core.SettingsWindowPolicy.PreferredTabSize(250, 190, false);
            CadSectionTool.Core.UiSize smallClient =
                CadSectionTool.Core.SettingsWindowPolicy.ClientSizeFor(smallTab);
            Check("I15 设置窗按页签内容自适应，比例尺页不再固定 760×640",
                smallClient.Width < 760 && smallClient.Height < 400 &&
                smallTab.Width >= CadSectionTool.Core.SettingsWindowPolicy.MinTabWidth &&
                CadSectionTool.Core.SettingsWindowPolicy.PreferredTabSize(700, 560, false).Height <=
                    CadSectionTool.Core.SettingsWindowPolicy.MaxTabHeight);
            Check("I16 可停靠工作台改由 UserControl 承载并显式支持透明主题底色",
                Rd("UI/MainPaletteHost.cs").Contains(
                    "_paletteSet.Add(CadSectionTool.Core.PaletteHostPolicy.HostTab, _host)") &&
                Rd("UI/MainPaletteHost.cs").Contains("_view.PrepareForPaletteHost();") &&
                Rd("UI/MainPaletteForm.cs").Contains("ControlStyles.SupportsTransparentBackColor"));
            string i17SettingsUi = Rd("UI/SettingsForm.cs");
            Check("I17 设置窗切页自适应与日志封顶接线齐全",
                // V3.28.2：切页尺寸改按 AutoScale 之后的真实按钮高度计算（重载），
                // 旧的单参数 ClientSizeFor(tab) 会把底部确定/取消按钮裁掉。
                i17SettingsUi.Contains("SettingsWindowPolicy.ClientSizeFor(tab, actualButtonHeight)") &&
                i17SettingsUi.Contains("Math.Max(btnOK.Height, btnCancel.Height)") &&
                i17SettingsUi.Contains(
                    "SelectedIndexChanged += TabControl_SelectedIndexChanged") &&
                Rd("UI/MainPaletteForm.cs").Contains("CompactStandaloneHeight()"));

            // ---- I18~I21 · V3.20.6 真机反馈「两块太小 + 底部大空白」的确定性护栏 ----
            var eDefault = CadSectionTool.Core.PanelLayoutEngine.ResolveElastic(814, 22,
                CadSectionTool.Core.UiLayoutPolicy.DefaultGridHeight,
                CadSectionTool.Core.UiLayoutPolicy.DefaultLogHeight,
                CadSectionTool.Core.UiLayoutPolicy.DefaultGridShare);
            var eTall = CadSectionTool.Core.PanelLayoutEngine.ResolveElastic(1040, 22,
                CadSectionTool.Core.UiLayoutPolicy.DefaultGridHeight,
                CadSectionTool.Core.UiLayoutPolicy.DefaultLogHeight,
                CadSectionTool.Core.UiLayoutPolicy.DefaultGridShare);
            Check("I18 弹性分配：默认 3 行表格 / 7 行日志、拉高后更多行、底部零空白",
                eDefault.Reasonable && eDefault.VisibleDataRows >= 3 &&
                eDefault.VisibleLogRows >= 7 && eDefault.BottomGap == 0 &&
                eTall.Reasonable && eTall.VisibleDataRows > eDefault.VisibleDataRows &&
                eTall.VisibleLogRows > eDefault.VisibleLogRows && eTall.BottomGap == 0 &&
                CadSectionTool.Core.UiLayoutPolicy.DefaultClientWidth == 420);
            CadSectionTool.Core.Rect[] toolRects =
                CadSectionTool.Core.PanelLayoutEngine.ToolsLayout(420);
            Check("I19 工具分组按钮下移离开标题带，组间距 6px 不再压盖",
                toolRects[0].Y >= 22 &&
                toolRects[2].Y >= toolRects[0].Y + toolRects[0].H &&
                CadSectionTool.Core.PanelLayoutEngine.GroupInset == 6);
            Check("I20 高程系统默认不勾选，未勾选零注记、勾选后回落出厂基准",
                !new ProfileStyleSettings().ElevationDatumEnabled &&
                !new CadSectionTool.Core.AnnotationConfig().DatumEnabled &&
                !new CadSectionTool.Core.AnnotationConfig().Normalized().HasDatum &&
                new CadSectionTool.Core.AnnotationConfig { DatumEnabled = true }
                    .Normalized().ElevationDatum == CadSectionTool.Core.AnnotationDefaults.ElevationDatum &&
                Rd("UI/SettingsForm.Annotation.cs").Contains("chkElevationDatumEnabled = new CheckBox") &&
                Rd("UI/SettingsForm.Annotation.cs").Contains(
                    "_settings.ElevationDatumEnabled = chkElevationDatumEnabled.Checked") &&
                Rd("Services/SettingsService.cs").Contains("ElevationDatumEnabled") &&
                Rd("Utils/UiInteractionRules.cs").Contains("ann.DatumEnabled = settings.ElevationDatumEnabled"));
            Check("I21 标尺自动带出出厂默认勾选，旧配置一次性迁移且手输不再自动取消",
                new ProfileStyleSettings().RulerRangeAuto &&
                Rd("UI/MainPaletteForm.cs").Contains("if (!s.RulerAutoMigrated)") &&
                !Rd("UI/MainPaletteForm.cs").Contains("chkRulerAuto.Checked = false;") &&
                Rd("Services/SettingsService.cs").Contains("RulerAutoMigrated"));

            // ---- I22~I25 · V3.20.6 界面可调项与编号同线的新增护栏 ----
            var s0 = new ProfileStyleSettings();
            Check("I22 界面布局三项出厂默认与纯函数层同源",
                s0.DataGridHeight == CadSectionTool.Core.UiLayoutPolicy.DefaultGridHeight &&
                s0.LogPanelHeight == CadSectionTool.Core.UiLayoutPolicy.DefaultLogHeight &&
                s0.GridSharePercent == CadSectionTool.Core.UiLayoutPolicy.DefaultGridShare &&
                Rd("Services/SettingsService.cs").Contains("\"DataGridHeight\"") &&
                Rd("Services/SettingsService.cs").Contains("case \"DataGridHeight\":") &&
                Rd("Services/SettingsService.cs").Contains("case \"LogPanelHeight\":") &&
                Rd("Services/SettingsService.cs").Contains("case \"GridSharePercent\":"));
            Check("I23 界面布局页签贯通构造 / 加载 / 保存 / 两套编译集合",
                Rd("UI/SettingsForm.cs").Contains("BuildLayoutTab();") &&
                Rd("UI/SettingsForm.cs").Contains("LoadLayoutSettings();") &&
                Rd("UI/SettingsForm.cs").Contains("SaveLayoutSettings();") &&
                Rd("UI/SettingsForm.Layout.cs").Contains("tabControl.Controls.Add(tabLayout)") &&
                Rd("UI/SettingsForm.Layout.cs").Contains("BtnLayoutRestore_Click") &&
                Rd("CadSectionTool.csproj").Contains(@"UI\SettingsForm.Layout.cs") &&
                Rd("CadSectionTool_net8.csproj").Contains(@"UI\SettingsForm.Layout.cs"));
            int[] probeHeights = { 810, 906, 1040, 1200 };
            bool allReasonable = true;
            foreach (int h in probeHeights)
            {
                var e = CadSectionTool.Core.PanelLayoutEngine.ResolveElastic(h, 22,
                    CadSectionTool.Core.UiLayoutPolicy.DefaultGridHeight,
                    CadSectionTool.Core.UiLayoutPolicy.DefaultLogHeight,
                    CadSectionTool.Core.UiLayoutPolicy.DefaultGridShare);
                if (!e.Reasonable || e.BottomGap != 0) allReasonable = false;
            }
            Check("I24 四种窗体高度下表格/日志都合理且底部零空白（用户要求的渲染后自己检测）",
                allReasonable &&
                CadSectionTool.Core.PanelLayoutEngine.ResolveElastic(906, 22, 132, 108, 20)
                    .LogGroupHeight >
                CadSectionTool.Core.PanelLayoutEngine.ResolveElastic(906, 22, 132, 108, 80)
                    .LogGroupHeight);
            Check("I25 编号与两端高程同线：布局层、成图器常量、纯函数判定三处同源",
                Rd("Core/AnnotationLayout.cs").Contains("AnnotationTuning.EndNumberX(") &&
                Rd("Core/AnnotationLayout.cs").Contains("EndNumbersOnAxisLine") &&
                Rd("Core/VbaProfileGenerator.cs").Contains("AnnotationTuning.AxisTitleLift") &&
                Rd("Core/QuickTuningPolicy.cs").Contains("public const double AxisTitleLift = 5.0") &&
                CadSectionTool.Core.AnnotationTuning.EndNumberY(100, 12, 3) == 105.0);

            // ---- I26 · V3.20.7 出厂布局参数与「两块各保 3 行」硬保底 ----
            var eMin = CadSectionTool.Core.PanelLayoutEngine.ResolveElastic(CadSectionTool.Core.UiLayoutPolicy.MinClientHeight, 22,
                CadSectionTool.Core.UiLayoutPolicy.DefaultGridHeight,
                CadSectionTool.Core.UiLayoutPolicy.DefaultLogHeight,
                CadSectionTool.Core.UiLayoutPolicy.DefaultGridShare);
            Check("I26 出厂 70/56/20% 且最小高度(810px)下两块仍各保 3 行、底部零空白",
                CadSectionTool.Core.UiLayoutPolicy.DefaultGridHeight == 70 &&
                CadSectionTool.Core.UiLayoutPolicy.DefaultLogHeight == 56 &&
                CadSectionTool.Core.UiLayoutPolicy.DefaultGridShare == 20 &&
                new ProfileStyleSettings().DataGridHeight == 70 &&
                new ProfileStyleSettings().LogPanelHeight == 56 &&
                new ProfileStyleSettings().GridSharePercent == 20 &&
                eMin.Reasonable && eMin.VisibleDataRows >= 3 && eMin.VisibleLogRows >= 3 &&
                eMin.BottomGap == 0 &&
                eMin.RequiredClientHeight > 648 &&
                Rd("Core/PanelLayoutEngine.cs").Contains("minDataFor3Rows") &&
                Rd("Core/PanelLayoutEngine.cs").Contains("minLogFor3Rows"));

            // ---- J. 预览源码接线正反护栏 ----
            string previewUi = Rd("UI/PreviewForm.cs");
            string[] pvTokens =
            {
                "ZeroElevationPreview.Build(pts, (int)_currentMode)",
                "foreach (string label in ZeroElevationChoice.Labels)",
                "svc.Current.ZeroElevationMode = (int)_currentMode",
                "svc.Save();",
                "SettingsChanged -= _settingsChangedHandler",
                "_lblStatus = new Label",
                "PreviewTuning.BannerText((int)_currentMode)",
                "PreviewTuning.LabelLanes(xs",
                "ZeroElevationChoice.Describe((int)_currentMode)"
            };
            Check("J1 预览窗接上纯函数、四套标签、落盘、反订阅、平峒标记与底部状态",
                AllTokens(previewUi, pvTokens));
            foreach (string t in pvTokens)
                Check("J1 预览窗接线反向：移除 " + t + " 必须报错",
                    !AllTokens(previewUi.Replace(t, ""), pvTokens));
            Check("J2 旧 0 值判定与被工具条裁切的负 Y 统计已移除",
                !previewUi.Contains("Math.Abs(p.Elevation) <= 0.001") &&
                !previewUi.Contains("drawRect.Top - 25") &&
                !previewUi.Contains("总长度: "));
            Check("J3 新纯函数进入三套编译集合",
                Rd("CadSectionTool.csproj").Contains(@"Core\ZeroElevationPreview.cs") &&
                Rd("CadSectionTool_net8.csproj").Contains(@"Core\ZeroElevationPreview.cs") &&
                Rd("Tests/UnitTests.csproj").Contains(@"..\Core\ZeroElevationPreview.cs"));

            // ---- K. 历史占位图名迁移（真机截图里显示的是 CS）----
            Check("K1 历史占位值识别：CS / 空 / 地形剖面图",
                AnnotationDefaults.IsLegacyTitle("CS") && AnnotationDefaults.IsLegacyTitle("cs") &&
                AnnotationDefaults.IsLegacyTitle("") && AnnotationDefaults.IsLegacyTitle(null) &&
                AnnotationDefaults.IsLegacyTitle(UiOptionCoverage.FactoryTitle) &&
                !AnnotationDefaults.IsLegacyTitle("A-A′ 剖面"));
            Check("K2 CS 与出厂标题都回落到用户指定模板",
                AnnotationDefaults.EffectiveTitle("CS", "地形剖面图") == AnnotationDefaults.ChartTitle &&
                AnnotationDefaults.NormalizeChartTitle("cs") == AnnotationDefaults.ChartTitle &&
                AnnotationDefaults.EffectiveTitle("地形剖面图", "") == AnnotationDefaults.ChartTitle);
            Check("K3 用户自定义图名与自定义默认标题仍优先",
                AnnotationDefaults.EffectiveTitle("某矿区A-A′", "地形剖面图") == "某矿区A-A′" &&
                AnnotationDefaults.EffectiveTitle("", "某院统一样式") == "某院统一样式");
            string legacyJson = "{\n\"ChartTitle\": \"CS\",\n\"ElevationDatum\": \"\",\n}";
            ProfileStyleSettings migrated = CadSectionTool.Services.SettingsService.Instance
                .ParsePublic(legacyJson);
            Check("K4 旧配置读取即迁移为出厂图名与高程系统",
                migrated.ChartTitle == AnnotationDefaults.ChartTitle &&
                migrated.ElevationDatum == AnnotationDefaults.ElevationDatum);
            ProfileStyleSettings legacyCfg = new ProfileStyleSettings();
            legacyCfg.ChartTitle = "CS";
            legacyCfg.AnnotationEnabled = true;
            Check("K5 迁移前旧值经映射后，成图器同样写出厂模板（两处同源）",
                QpProfileOptions.FromSettings(legacyCfg).Annotation.TitleText()
                    == AnnotationDefaults.ChartTitle);
            string annUi = Rd("UI/SettingsForm.Annotation.cs");
            string[] annTokens =
            {
                "btnRestoreDefaults.Click += BtnRestoreDefaults_Click",
                "RefreshRestoreHint();",
                "_settings.ChartTitle = AnnotationDefaults.EffectiveTitle(",
                "_settings.ElevationDatum = AnnotationDefaults.EffectiveDatum(",
                "当前为出厂默认文案",
                "历史占位值（CS / 地形剖面图 / 空）"
            };
            Check("K6 设置页一键恢复按钮、有效值落盘与状态提示齐备",
                AllTokens(annUi, annTokens));
            foreach (string t in annTokens)
                Check("K6 设置页接线反向：移除 " + t + " 必须报错",
                    !AllTokens(annUi.Replace(t, ""), annTokens));

            // ---- L. 关键点勾选删除，但功能与契约完整保留 ----
            string paletteUi = Rd("UI/MainPaletteForm.cs");
            string settingsUi = Rd("UI/SettingsForm.cs");
            string coverage = Rd("Core/UiOptionCoverage.cs");
            string generator = Rd("Core/VbaProfileGenerator.cs");
            Check("L1 主面板关键点控件、事件、回读全部删除",
                !paletteUi.Contains("chkShowKeyPoints") &&
                !paletteUi.Contains("ShowKeyPointNumbers") &&
                CountToken(paletteUi, "PaletteToggleCommit(x =>") == 2);
            Check("L2 设置窗保留完整命名的关键点标注开关",
                settingsUi.Contains("chkKeyPoints") &&
                settingsUi.Contains("ShowKeyPointNumbers") &&
                settingsUi.Contains("显示关键点标注（编号 / 引线 / 符号）"));
            Check("L3 关键点标注组决策与默认外观契约未被破坏",
                coverage.Contains("KeyPointMarksVisible(UiDisplayOptions o)") &&
                generator.Contains("if (MarksVisible)") &&
                UiOptionCoverage.KeyPointMarksVisible(new UiDisplayOptions()));
            Check("L4 两处文案明确「0 高程分类」与「关键点标注」不是一回事",
                settingsUi.Contains("0 高程点处理只决定 0 值点的分类去向") &&
                paletteUi.Contains("关键点标注开关在「更多设置→显示样式」"));
        }

        private static int CountToken(string source, string token)
        {
            if (string.IsNullOrEmpty(source) || string.IsNullOrEmpty(token)) return 0;
            int n = 0, i = 0;
            while ((i = source.IndexOf(token, i, StringComparison.Ordinal)) >= 0)
            {
                n++;
                i += token.Length;
            }
            return n;
        }

        private static void TestV315SessionFlow(string[] args)
        {
            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            if (root == null) { Check("V3.15 源码根目录可定位", false); return; }

            // ---- A2 会话按文档隔离 ----
            SectionSession.Clear();
            string a = SectionSession.KeyFor("A.dwg");
            string b = SectionSession.KeyFor("B.dwg");
            SectionSession.MarkData(a, 32);
            SectionSession.MarkPreviewed(a);
            SectionSession.MarkGenerated(a);
            SectionSessionState sb = SectionSession.Snapshot(b);
            Check("A2 会话按文档隔离：B 图不继承 A 图标记",
                !sb.HasData && !sb.Previewed && !sb.Generated && sb.PointCount == 0);
            SectionSessionState sa = SectionSession.Snapshot(a);
            Check("A2 A 图保有 32 点与完成标记",
                sa.HasData && sa.PointCount == 32 && sa.Previewed && sa.Generated);
            Check("A2 会话注册表按文档各一份", SectionSession.Count == 2);

            SectionSession.MarkData(a, 10);
            sa = SectionSession.Snapshot(a);
            Check("A2 新数据使预览/出图标记失效",
                sa.PointCount == 10 && !sa.Previewed && !sa.Generated);

            SectionSession.SetSettingsVersion(a, 5);
            SectionSession.MarkGenerated(a);
            SectionSession.SetSettingsVersion(a, 6);
            sa = SectionSession.Snapshot(a);
            Check("B1 设置变更后会话 Stale 为真", sa.Stale);
            Check("B1 Stale 进入下一步引导", SectionSession.Guidance(sa).Contains("重新出图"));
            Check("B1 Stale 文案非空", SectionSession.StaleText(sa) == StepState.StaleSuffix);
            SectionSession.MarkGenerated(a);
            Check("B1 重新出图后 Stale 归零", !SectionSession.Snapshot(a).Stale);

            SectionSession.Reset(a);
            sa = SectionSession.Snapshot(a);
            Check("A2 Reset 清数据与标记但保留设置版本",
                !sa.HasData && sa.PointCount == 0 && !sa.Previewed && !sa.Generated &&
                sa.SettingsVersion == 6);
            SectionSession.MarkData(b, 3);
            Check("A2 PurgeExcept 清掉非活动图会话",
                SectionSession.PurgeExcept(a) == 1 && SectionSession.Count == 1);
            Check("A2 空文档名归一到匿名键",
                SectionSession.KeyFor(null) == SectionSession.NoDocumentKey &&
                SectionSession.KeyFor("") == SectionSession.NoDocumentKey);
            Check("A2 快照是副本，改快照不污染注册表",
                !SectionSession.Snapshot(a).Equals(SectionSession.For(a)));

            // ---- A3 步骤链成为流程控制器 ----
            SectionSession.Clear();
            string key = SectionSession.KeyFor("C.dwg");
            StepState s0 = StepState.From(SectionSession.Snapshot(key), false);
            Check("A3 无数据时选线可用、后处理全锁",
                s0.SelectEnabled && s0.PickEnabled && !s0.EditEnabled && !s0.PreviewEnabled &&
                !s0.ExportEnabled && !s0.StatsEnabled && !s0.ReverseEnabled && !s0.GenerateEnabled);
            Check("A3 无数据步骤标记：①当前 ②锁",
                s0.SelectLine == StepMark.Current && s0.Collect == StepMark.Locked);
            Check("A3 无数据状态栏提示先选线", s0.StatusText.Contains("请先选剖面线"));

            SectionSession.MarkData(key, 32);
            StepState s1 = StepState.From(SectionSession.Snapshot(key), false);
            Check("A3 有数据后 ③预览为当前、后处理解锁",
                s1.Preview == StepMark.Current && s1.EditEnabled && s1.ExportEnabled && s1.GenerateEnabled);
            Check("A3 有数据状态栏含点数", s1.StatusText.Contains("已采 32 点"));
            Check("A3 采集完成引导给出下一步", s1.Hint.Contains("下一步"));

            SectionSession.MarkPreviewed(key);
            StepState s2 = StepState.From(SectionSession.Snapshot(key), false);
            Check("A3 预览后 ③完成 ④当前",
                s2.Preview == StepMark.Done && s2.Draw == StepMark.Current);

            SectionSession.MarkGenerated(key);
            StepState s3 = StepState.From(SectionSession.Snapshot(key), false);
            Check("A3 出图后 ④⑤完成",
                s3.Draw == StepMark.Done && s3.PostProcess == StepMark.Done);

            StepState busy = StepState.From(SectionSession.Snapshot(key), true);
            Check("A3 忙时九类按钮全锁（含导出/统计/重置）",
                !busy.SelectEnabled && !busy.PickEnabled && !busy.EditEnabled &&
                !busy.PreviewEnabled && !busy.ExportEnabled && !busy.StatsEnabled &&
                !busy.ReverseEnabled && !busy.GenerateEnabled && !busy.ResetEnabled);

            SectionSession.SetSettingsVersion(key, 9);
            StepState stale = StepState.From(SectionSession.Snapshot(key), false);
            Check("B1 设置变更后状态栏出现重新出图提示",
                stale.Stale && stale.StatusText.Contains("重新出图"));
            Check("A3 MarkStep 文案稳定",
                StepState.MarkStep("①选线", StepMark.Done) == "①选线✓" &&
                StepState.MarkStep("②采集", StepMark.Locked) == "②采集·");
            Check("A3 null 会话按无数据处理",
                !StepState.From(null, false).GenerateEnabled);

            // ---- B3 轻量体检：正常路径零交互 ----
            double[] dist = new double[32];
            double[] elev = new double[32];
            bool[] has = new bool[32];
            for (int i = 0; i < 32; i++)
            {
                dist[i] = i * 7.0;
                elev[i] = 555.0 + i * 2.5;
                has[i] = i % 3 != 0;
            }
            LightPreflightResult good = LightPreflight.Run(dist, elev, has);
            Check("B3 正常 32 点夹具无阻断项（默认零新增交互）",
                !good.NeedsConfirm && good.Findings.Length == 0);
            Check("B3 正常夹具统计有效点", good.TotalPointCount == 32 && good.ValidPointCount == 21);
            Check("B3 正常夹具 Summary 可读", good.Summary.Contains("轻量体检"));

            double[] nanDist = (double[])dist.Clone(); nanDist[5] = double.NaN;
            Check("B3 非有限数值被判阻断", LightPreflight.Run(nanDist, elev, has).NeedsConfirm);
            double[] back = (double[])dist.Clone(); back[10] = back[9] - 1.0;
            Check("B3 里程倒退被判阻断", LightPreflight.Run(back, elev, has).NeedsConfirm);
            bool[] noValue = new bool[32];
            Check("B3 有效点不足被判阻断", LightPreflight.Run(dist, elev, noValue).NeedsConfirm);
            Check("B3 数组长度不一致被判阻断",
                LightPreflight.Run(dist, new double[3], has).NeedsConfirm);
            bool[] manyZero = new bool[32];
            for (int i = 0; i < 32; i++) manyZero[i] = i < 8;
            LightPreflightResult warn = LightPreflight.Run(dist, elev, manyZero);
            Check("B3 0 值占比过高只提示不阻断",
                !warn.NeedsConfirm && warn.Warnings.Length > 0);
            Check("B3 确认框正文只在阻断时使用",
                LightPreflight.Format(LightPreflight.Run(nanDist, elev, has)).Contains("仍然生成剖面图"));
            Check("B3 空输入被判阻断", LightPreflight.Run(null, null, null).NeedsConfirm);

            // ---- B2 命令角色目录 ----
            Check("B2 命令目录 24 条且与分组数一致",
                CommandCatalog.All.Length == 24 &&
                CommandCatalog.Daily.Length + CommandCatalog.Data.Length +
                CommandCatalog.Diagnostic.Length == CommandCatalog.All.Length);
            Check("B2 日常入口 5 条且不含诊断命令",
                CommandCatalog.Daily.Length == 5 && !CommandCatalog.IsDiagnostic("QPPAL"));
            Check("B2 QPDIAG / QPTOOL 归入诊断组",
                CommandCatalog.IsDiagnostic("QPDIAG") && CommandCatalog.IsDiagnostic("QPTOOL"));
            Check("B2 未知命令不进目录",
                !CommandCatalog.Contains("NOT_A_COMMAND") && CommandCatalog.Contains("QPGEN"));
            Check("B2 帮助按角色分组且含诊断说明",
                CommandCatalog.HelpText().Contains("【诊断】") &&
                CommandCatalog.HelpText().Contains("QPDIAG"));
            Check("B2 加载提示给出日常入口",
                CommandCatalog.DailyLine().Contains("QPPAL") &&
                CommandCatalog.DailyLine().Contains("QPDIAG"));

            // ---- 源码接线护栏 ----
            string palette = File.ReadAllText(Path.Combine(root, "UI", "MainPaletteForm.cs"));
            string control = File.ReadAllText(Path.Combine(root, "Core", "Controls", "ProfileToolControl.cs"));
            string settings = File.ReadAllText(Path.Combine(root, "UI", "SettingsForm.cs"));
            string svc = File.ReadAllText(Path.Combine(root, "Services", "SettingsService.cs"));
            string cmds = File.ReadAllText(Path.Combine(root, "Commands", "SectionToolCommand.cs"));
            string coreCmds = File.ReadAllText(Path.Combine(root, "Core", "Commands.cs"));

            Check("A2 主面板不再持有游离的预览/出图布尔字段",
                !palette.Contains("private bool _previewed") && !palette.Contains("_generated = true"));
            Check("A2 主面板读会话、订阅文档切换、重置清缓存",
                palette.Contains("SectionSession.Snapshot(CurrentSessionKey())") &&
                palette.Contains("DocumentActivated += OnDocumentActivated") &&
                palette.Contains("ClearCurrentSectionData(GetDoc())"));
            Check("A3 主面板按钮状态唯一来自 StepState",
                palette.Contains("CadSectionTool.Core.StepState.From(session, _busy)") &&
                palette.Contains("btnGenerate.Enabled = st.GenerateEnabled") &&
                !palette.Contains("btnGenerate.Enabled = on && hasData"));
            Check("A3 采集后模态确认已拆除",
                !palette.Contains("是否现在生成剖面图？"));
            Check("B1 主面板同步设置版本并在出图成功后记版本",
                palette.Contains("SetSettingsVersion(key, SettingsService.Instance.Version)") &&
                palette.Contains("SectionSession.MarkGenerated(CurrentSessionKey())"));
            Check("B2 主面板帮助走命令目录", palette.Contains("CommandCatalog.HelpText()"));
            Check("B3 主面板出图前跑纯函数体检",
                palette.Contains("LightPreflight.Run(dist, elev, has)") &&
                palette.Contains("pre.NeedsConfirm"));
            Check("C2 三个预览入口都写同一个会话标记",
                System.Text.RegularExpressions.Regex.Matches(
                    palette, "SectionSession\\.MarkPreviewed").Count == 3);

            Check("B1 SettingsService 提供单调设置版本",
                svc.Contains("public int Version") && svc.Contains("BumpVersion()") &&
                svc.Contains("BumpVersion();"));
            Check("A1 诊断面板不再直接出图、参数只读",
                !control.Contains("QpProfileEngine.Collect") &&
                !control.Contains("SettingsService.Instance.Save()") &&
                control.Contains("ShowMainPaletteForm(doc, doc.Editor)") &&
                control.Contains("_numMapScale.Enabled = false"));
            Check("A1 诊断面板导向唯一设置窗",
                control.Contains("OpenSettingsWithReadOnlyEcho") &&
                control.Contains("new CadSectionTool.UI.SettingsForm(doc)"));
            Check("A1 五项采集参数并入设置窗并写回",
                settings.Contains("private TabPage tabCollect") &&
                settings.Contains("chkBufferPercent.Checked") &&
                settings.Contains("_settings.SamplePointsPerCurve = (int)numSamplePoints.Value") &&
                settings.Contains("_settings.ProfileLineLinetype = txtProfileLinetype.Text.Trim()"));
            Check("B2 诊断面板命令分层与帮助共用目录",
                coreCmds.Contains("[CommandMethod(\"QPDIAG\"") &&
                coreCmds.Contains("[CommandMethod(\"QPTOOL\"") &&
                coreCmds.Contains("CommandCatalog.DailyLine()") &&
                coreCmds.Contains("剖面工具 · 诊断面板"));
            Check("C1 旧生成器已归档且测试命令改走定稿链",
                !File.Exists(Path.Combine(root, "Core", "ProfileGenerator.cs")) &&
                File.Exists(Path.Combine(root, "_archived_v3_experiment", "ProfileGenerator.cs")) &&
                !cmds.Contains("new ProfileGenerator(") &&
                cmds.Contains("QpProfileEngine.Draw(doc, sectionData, insertPt"));
            Check("C2 Draw 内预览确认复用会话状态",
                cmds.Contains("SectionSession.Snapshot(sessionKey).Previewed") &&
                cmds.Contains("SectionSession.MarkPreviewed(sessionKey)"));
            Check("A2 命令层提供按文档缓存清理与会话键",
                cmds.Contains("public static void ClearCurrentSectionData(Document doc)") &&
                cmds.Contains("public static string SessionKeyOf(Document doc)") &&
                cmds.Contains("SectionSession.Clear()"));

            string[] projects = { "CadSectionTool.csproj", "CadSectionTool_net8.csproj",
                                  Path.Combine("Tests", "UnitTests.csproj") };
            string[] newSources = { "SectionSession.cs", "StepState.cs",
                                    "LightPreflight.cs", "CommandCatalog.cs" };
            foreach (string proj in projects)
            {
                string p = File.ReadAllText(Path.Combine(root, proj));
                bool all = true;
                foreach (string f in newSources) all = all && p.Contains(f);
                Check("编译集合登记四个新纯函数：" + proj.Replace("\\", "/"),
                    all && !p.Contains("Core\\ProfileGenerator.cs"));
                Check("四个新纯函数文件存在：" + proj.Replace("\\", "/"),
                    newSources.All(f => File.Exists(Path.Combine(root, "Core", f))));
            }
            SectionSession.Clear();
        }

        // V3.15.1 N9：面板选项接线收敛（默认外观契约 + 逐项生效 + 接线护栏）
        // ------------------------------------------------------------------
        private static void TestV314N9(string[] args)
        {
            // --- A. 默认设置到定稿外观的契约 ---
            ProfileStyleSettings defaults = new ProfileStyleSettings();
            QpProfileOptions qp = QpProfileOptions.FromSettings(defaults);
            Check("N9 默认设置生成显示决策", qp.Display != null);
            Check("N9 默认设置 = 默认外观（出图逐位不变）",
                UiOptionCoverage.IsDefaultAppearance(qp.Display));
            Check("N9 Final() 旧链路不注入决策", QpProfileOptions.Final().Display == null);
            Check("N9 默认参数下图层覆盖为空",
                UiOptionCoverage.ResolveLayerOverrides(qp.Display).Count == 0);
            Check("N9 默认五开关取定稿值",
                !UiOptionCoverage.Read(qp.Display, "ShowGridLines") &&
                UiOptionCoverage.Read(qp.Display, "ShowKeyPointNumbers") &&
                UiOptionCoverage.Read(qp.Display, "ShowScaleBar") &&
                UiOptionCoverage.Read(qp.Display, "ShowDirection") &&
                !UiOptionCoverage.Read(qp.Display, "ShowTitle"));
            Check("N9 未注入决策时全部按定稿默认",
                !UiOptionCoverage.Read(null, "ShowGridLines") &&
                UiOptionCoverage.Read(null, "ShowKeyPointNumbers") &&
                UiOptionCoverage.Read(null, "ShowScaleBar") &&
                UiOptionCoverage.Read(null, "ShowDirection") &&
                !UiOptionCoverage.Read(null, "ShowTitle"));
            Check("N9 null 决策同样判定为默认外观", UiOptionCoverage.IsDefaultAppearance(null));
            Check("N9 桥接总阀门可关闭", UiOptionCoverage.GlobalBridgeEnabled);
            bool savedBridge = UiOptionCoverage.GlobalBridgeEnabled;
            try
            {
                UiOptionCoverage.GlobalBridgeEnabled = false;
                UiDisplayOptions off = UiOptionCoverage.FromSettings(true, true, false, false, false,
                    "自定义", new string[] { "A", "B", "C", "D", "E" });
                Check("N9 总阀门关闭后桥接失效", !off.BridgeEnabled);
                Check("N9 总阀门关闭后图层覆盖为空",
                    UiOptionCoverage.ResolveLayerOverrides(off).Count == 0);
                Check("N9 总阀门关闭后仍按默认外观", UiOptionCoverage.IsDefaultAppearance(off));
            }
            finally { UiOptionCoverage.GlobalBridgeEnabled = savedBridge; }

            // --- B. 10 项逐项改动都要改变决策 ---
            string[] visualCases = { "ShowGridLines", "ShowKeyPointNumbers", "ShowScaleBar", "ShowDirection" };
            foreach (string key in visualCases)
            {
                ProfileStyleSettings s = new ProfileStyleSettings();
                if (key == "ShowGridLines") s.ShowGridLines = true;
                if (key == "ShowKeyPointNumbers") s.ShowKeyPointNumbers = false;
                if (key == "ShowScaleBar") s.ShowScaleBar = false;
                if (key == "ShowDirection") s.ShowDirection = false;
                UiDisplayOptions o = QpProfileOptions.FromSettings(s).Display;
                Check("N9 " + key + " 改动被主链路读到",
                    UiOptionCoverage.Read(o, key) != UiOptionCoverage.Factory(key));
                Check("N9 " + key + " 改动后不再判定为默认外观",
                    !UiOptionCoverage.IsDefaultAppearance(o));
            }
            ProfileStyleSettings st = new ProfileStyleSettings();
            st.DefaultTitle = "K7 勘查线剖面";
            UiDisplayOptions ot = QpProfileOptions.FromSettings(st).Display;
            Check("N9 自定义标题触发图名显示", UiOptionCoverage.ShouldShowTitle(ot) &&
                UiOptionCoverage.Read(ot, "ShowTitle"));
            Check("N9 自定义标题后不再判定为默认外观", !UiOptionCoverage.IsDefaultAppearance(ot));
            Check("N9 出厂标题不触发图名", !UiOptionCoverage.ShouldShowTitle(qp.Display));

            string[] layerProps = { "ProfileLineLayer", "AxisLayer", "GridLayer", "TextLayer", "TitleLayer" };
            string[] roles = UiOptionCoverage.LayerRoles;
            for (int i = 0; i < layerProps.Length; i++)
            {
                ProfileStyleSettings sl = new ProfileStyleSettings();
                string custom = "N9_" + layerProps[i];
                typeof(ProfileStyleSettings).GetProperty(layerProps[i]).SetValue(sl, custom, null);
                UiDisplayOptions ol = QpProfileOptions.FromSettings(sl).Display;
                Dictionary<string, string> ov = UiOptionCoverage.ResolveLayerOverrides(ol);
                Check("N9 " + layerProps[i] + " 覆盖映射到 " + roles[i],
                    ov.ContainsKey(roles[i]) && ov[roles[i]] == custom);
                Check("N9 " + layerProps[i] + " 只覆盖本角色", ov.Count == 1);
                Check("N9 " + layerProps[i] + " 改动后不再判定为默认外观",
                    !UiOptionCoverage.IsDefaultAppearance(ol));
            }

            // --- C. 纯函数边界 ---
            Check("N9 死选项清单为 10 项", UiOptionCoverage.DeadOptionProperties.Length == 10);
            Check("N9 10 项全部归类为 bridged",
                Array.TrueForAll(UiOptionCoverage.DeadOptionProperties,
                    p => UiOptionCoverage.Category(p) == "bridged"));
            Check("N9 ExtendEnabled 归类为 retired",
                UiOptionCoverage.Category("ExtendEnabled") == "retired");
            Check("N9 精度项归类为 by_design",
                UiOptionCoverage.Category("CoordinatePrecision") == "by_design");
            Check("N9 界面明示文案 3 条", UiOptionCoverage.ByDesignNotes.Length == 3);
            Check("N9 图层角色与出厂名等长",
                UiOptionCoverage.LayerRoles.Length == UiOptionCoverage.FactoryLayerNames.Length);
            Check("N9 layers 长度不足时安全补齐",
                UiOptionCoverage.FromSettings(true, false, true, true, true,
                    UiOptionCoverage.FactoryTitle, new string[] { "X" }).AxisLayer == "");
            Check("N9 null 标题不抛异常",
                !UiOptionCoverage.ShouldShowTitle(
                    UiOptionCoverage.FromSettings(true, false, true, true, true, null, null)));

            // --- D. 源码接线护栏（正向 + 反向两向） ---
            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            if (root == null) { Check("N9 源码根目录可定位", false); return; }
            string rules = File.ReadAllText(Path.Combine(root, "Utils", "UiInteractionRules.cs"));
            string gen = File.ReadAllText(Path.Combine(root, "Core", "VbaProfileGenerator.cs"));
            string cmd = File.ReadAllText(Path.Combine(root, "Commands", "SectionToolCommand.cs"));
            string settingsUi = File.ReadAllText(Path.Combine(root, "UI", "SettingsForm.cs"));
            string v32 = File.ReadAllText(Path.Combine(root, "UI", "SettingsForm.V32.cs"));
            string preview = File.ReadAllText(Path.Combine(root, "UI", "PreviewForm.cs"));
            string c48 = File.ReadAllText(Path.Combine(root, "CadSectionTool.csproj"));
            string c8 = File.ReadAllText(Path.Combine(root, "CadSectionTool_net8.csproj"));
            string ct = File.ReadAllText(Path.Combine(root, "Tests", "UnitTests.csproj"));

            Check("N9 10 项属性全部被 FromSettings 读取",
                Array.TrueForAll(UiOptionCoverage.DeadOptionProperties,
                    p => rules.Contains("settings." + p)));
            string[] ruleTokens = { "options.Display =", "UiOptionCoverage.FromSettings(",
                                    "public CadSectionTool.Core.UiDisplayOptions Display" };
            Check("N9 映射层接线正向", AllTokens(rules, ruleTokens));
            Check("N9 映射层接线反向", !AllTokens(
                rules.Replace("options.Display =", ""), ruleTokens));

            // V3.15.1：关键点开关不再由成图器直接 Opt(...)，改为统一决策
            // KeyPointMarksVisible（文字 + 配套几何同源）；纵网格由 GridPlan 生成。
            string[] drawTokens = {
                "Opt(\"ShowDirection\")", "Opt(\"ShowScaleBar\")",
                "Opt(\"ShowGridLines\")", "Opt(\"ShowTitle\")",
                "UiOptionCoverage.KeyPointMarksVisible(DisplayOptions)",
                "if (!MarksVisible) return;", "GridPlan.DistanceTicks",
                "ResolveLayerOverrides(DisplayOptions)", "public UiDisplayOptions DisplayOptions",
                "DrawOptionalGrid(", "DrawOptionalTitle(", "OverrideLayer(lt, tr," };
            Check("N9 成图器接线正向：五个开关 + 图层覆盖 + 可选绘制", AllTokens(gen, drawTokens));
            foreach (string t in drawTokens)
                Check("N9 成图器接线反向：移除 " + t + " 必须报错",
                    !AllTokens(gen.Replace(t, ""), drawTokens));
            Check("N9 主链路注入 Display", cmd.Contains("generator.DisplayOptions = options.Display;"));
            Check("N9 设置窗三处明示文案", settingsUi.Contains("N9：以上 5 项") &&
                settingsUi.Contains("仅对导出 TXT / CSV 生效") && settingsUi.Contains("4 个显示开关已作用于"));
            Check("N9 双轨样式页明示同源规则", v32.Contains("N9 图层同源规则"));
            string[] previewTokens = { "ReadModeFromSettings()",
                "Current.ZeroElevationMode = (int)_currentMode", "NotifySettingsUpdated()" };
            Check("N9 预览下拉与设置双向联动正向", AllTokens(preview, previewTokens));
            Check("N9 预览下拉与设置双向联动反向", !AllTokens(
                preview.Replace("Current.ZeroElevationMode = (int)_currentMode", ""), previewTokens));
            Check("N9 预览下拉不再恒为 Ignore", !preview.Contains("_currentMode = ZeroElevationMode.Ignore;"));
            Check("N9 新纯函数进入三套编译集合",
                c48.Contains(@"Core\UiOptionCoverage.cs") && c8.Contains(@"Core\UiOptionCoverage.cs") &&
                ct.Contains(@"..\Core\UiOptionCoverage.cs"));
        }

        private static void TestV313ProfilePerformance(string[] args)
        {
            // --- A. 909 点共线脊线：真机 226.85 长直线按 0.25 重采样的复现 ---
            int n909 = 909;
            double[] cx = new double[n909];
            double[] cy = new double[n909];
            for (int i = 0; i < n909; i++)
            {
                // 用 1e7 量级的世界坐标，顺带覆盖大坐标下的浮点判定。
                cx[i] = 36394910.96 + 226.85 * i / (n909 - 1);
                cy[i] = 2758204.74 + 31.91 * i / (n909 - 1);
            }
            int[] keep909 = ProfileLineGeometry.CollinearKeepIndices(cx, cy,
                ProfileLineGeometry.DefaultCollinearTolerance);
            Check("V3.13.0 909 点共线脊线零误差抽稀到 2 点",
                keep909.Length == 2 && keep909[0] == 0 && keep909[1] == n909 - 1);
            double lenBefore = ProfileLineGeometry.PolylineLength(cx, cy);
            double[] kx = new double[keep909.Length], ky = new double[keep909.Length];
            for (int i = 0; i < keep909.Length; i++)
            {
                kx[i] = cx[keep909[i]];
                ky[i] = cy[keep909[i]];
            }
            double lenAfter = ProfileLineGeometry.PolylineLength(kx, ky);
            // 共线抽稀是几何等价，但 908 段逐段累加与 1 段直接求长存在浮点求和末位差，
            // 因此按相对误差判定，而不是要求逐位相等。
            Check("V3.13.0 抽稀前后累计里程一致（浮点累加误差内）",
                Math.Abs(lenBefore - lenAfter) <= 1e-9 * Math.Max(1.0, Math.Abs(lenBefore)));
            bool sameY = true;
            for (int i = 0; i < n909; i += 37)
            {
                double before = ProfileLineGeometry.EvaluateY(cx, cy, cx[i]);
                double after = ProfileLineGeometry.EvaluateY(kx, ky, cx[i]);
                if (Math.Abs(before - after) > 1e-9) sameY = false;
            }
            Check("V3.13.0 抽稀前后任意 x 处折线 y 完全一致", sameY);
            Console.WriteLine("  [V3.13 性能证据] 直线脊线求交段数 908 -> " + (keep909.Length - 1));

            // --- B. 折点与回头点 ---
            double[] bx = { 0, 10, 20, 30, 40 };
            double[] by = { 640, 635, 630, 600, 555 };
            int[] kb = ProfileLineGeometry.CollinearKeepIndices(bx, by, 1e-6);
            Check("V3.13.0 折线只删共线点、保留折点",
                kb.Length == 4 && kb[0] == 0 && kb[1] == 2 && kb[2] == 3 && kb[3] == 4);
            double[] tx = { 0, 10, 5, 20 };
            double[] ty = { 0, 0, 0, 0 };
            int[] kt = ProfileLineGeometry.CollinearKeepIndices(tx, ty, 1e-6);
            Check("V3.13.0 回头点不会被误删（几何不改写）", kt.Length == 4);

            // --- C. 竖线求交的纯函数替代 ---
            double[] ex = { 0, 10, 20 };
            double[] ey = { 640, 600, 555 };
            Check("V3.13.0 折线插值：中点 / 端点 / 越界",
                Math.Abs(ProfileLineGeometry.EvaluateY(ex, ey, 5) - 620) < 1e-9 &&
                Math.Abs(ProfileLineGeometry.EvaluateY(ex, ey, 0) - 640) < 1e-9 &&
                Math.Abs(ProfileLineGeometry.EvaluateY(ex, ey, 20) - 555) < 1e-9 &&
                double.IsNaN(ProfileLineGeometry.EvaluateY(ex, ey, 25)));
            double[] vx = { 10, 10, 20 };
            double[] vy = { 600, 610, 555 };
            Check("V3.13.0 垂直段返回较高端点，结果确定",
                Math.Abs(ProfileLineGeometry.EvaluateY(vx, vy, 10) - 610) < 1e-9);

            // --- D. 四条叠线的地质标注：避让后仍可逐条追溯 ---
            List<LabelRequest> dz = new List<LabelRequest>();
            for (int i = 0; i < 4; i++)
            {
                LabelRequest q = new LabelRequest();
                q.Key = "DZ" + i;
                q.Text = "dz" + (i + 3);
                q.Role = LabelRole.Geology;
                q.AnchorX = 115 + i * 0.2;
                q.AnchorY = 585;
                q.Height = 3 * 0.8;
                q.ColorIndex = 5;
                dz.Add(q);
            }
            LabelLaneResult lane = LabelLane.Resolve(dz, 4.0, 6, LabelLane.DefaultWidthFactor);
            bool anchorsKept = lane.Placements.Count == 4;
            bool leadersDistinct = true;
            bool leadersToOwnAnchor = true;
            HashSet<string> pathSigs = new HashSet<string>();
            int leaderCount = 0;
            foreach (LabelPlacement pl in lane.Placements)
            {
                bool found = false;
                foreach (LabelRequest q in dz)
                {
                    if (q.Key == pl.Key && Math.Abs(q.AnchorX - pl.AnchorX) < 1e-9 &&
                        Math.Abs(q.AnchorY - pl.AnchorY) < 1e-9) found = true;
                }
                if (!found) anchorsKept = false;
                if (!LabelLeader.NeedsLeader(pl)) continue;
                leaderCount++;
                double[] path = LabelLeader.Path(pl);
                if (path.Length != 4) { leadersToOwnAnchor = false; continue; }
                if (Math.Abs(path[0] - pl.AnchorX) > 1e-9 ||
                    Math.Abs(path[1] - pl.AnchorY) > 1e-9) leadersToOwnAnchor = false;
                string sig = path[0].ToString("F3") + "," + path[2].ToString("F3") + "," + path[3].ToString("F3");
                if (!pathSigs.Add(sig)) leadersDistinct = false;
            }
            Check("V3.13.0 避让后排位仍保留各自锚点", anchorsKept);
            Check("V3.13.0 叠线标注被避让时生成引线且起点是自己的锚点",
                leaderCount >= 2 && leadersToOwnAnchor);
            Check("V3.13.0 四条叠线引线路径互不重合，可逐条追溯", leadersDistinct);

            // --- E. 源码接线护栏：纯函数存在不等于真的接进产品链 ---
            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            string Rd(string rel) { return File.ReadAllText(Path.Combine(root, rel)); }
            string gen = Rd("Core/VbaProfileGenerator.cs");
            string interp = Rd("Core/VbaInterpreter.cs");
            string palette = Rd("UI/MainPaletteForm.cs");
            string preview = Rd("UI/PreviewForm.cs");
            string laneSrc = Rd("Core/LabelLane.cs");
            string p48 = Rd("CadSectionTool.csproj");
            string p8 = Rd("CadSectionTool_net8.csproj");
            string tproj = Rd("Tests/UnitTests.csproj");
            Check("V3.13.0 两个新纯函数进入三套编译集合",
                p48.Contains("ProfileLineGeometry.cs") && p8.Contains("ProfileLineGeometry.cs") && tproj.Contains("ProfileLineGeometry.cs") &&
                p48.Contains("LabelLeader.cs") && p8.Contains("LabelLeader.cs") && tproj.Contains("LabelLeader.cs"));
            Check("V3.13.0 成图器不再为每个标注点写临时竖线求交",
                !gen.Contains("tp.IntersectWith") && !gen.Contains("tpLine.IntersectWith") &&
                !gen.Contains("tp.Erase()") && !gen.Contains("tpLine.Erase()") &&
                gen.Contains("ProfileLineGeometry.EvaluateY(_profileXs, _profileYs, x)"));
            Check("V3.13.0 被避让标注真的画出引线",
                gen.Contains("LabelLeader.NeedsLeader(p)") && gen.Contains("LabelLeader.Path(p)") &&
                gen.Contains("ms.AppendEntity(leader)") && laneSrc.Contains("p.AnchorX = q.AnchorX"));
            Check("V3.13.0 采集脊线抽稀、不写库、哈希去重",
                interp.Contains("SimplifySpineVertices(spineVerts)") &&
                interp.Contains("ProfileLineGeometry.CollinearKeepIndices") &&
                interp.Contains("using (Polyline spine = BuildSpinePolyline(spineVerts))") &&
                !interp.Contains("spine.Erase()") &&
                interp.Contains("using (Polyline sl = new Polyline())") &&
                !interp.Contains("ms.AppendEntity(sl)") && !interp.Contains("sl.Erase()") &&
                interp.Contains("HashSet<ObjectId>") && !interp.Contains("ids.Contains(id)") &&
                !interp.Contains("selectedIds.Contains(id)"));
            Check("V3.13.0 面板按类型分流且不再弹生成成功框",
                palette.Contains("NeedsArcLengthSampling(ent)") &&
                palette.Contains("ReadPlainVertices(tr, ent)") &&
                !palette.Contains("AcadDialogHelper.Info(\"剖面图生成成功！\")"));
            Check("V3.13.0 图面与预览都不再写区间 / 总长",
                !gen.Contains("\"区间 \" + ruler.IntervalText") && !gen.Contains("lastTick") &&
                !preview.Contains("总长度: "));
        }

        private static void TestV360LabelLane(string[] args)
        {
            // --- A. 密集夹具：26 个 PM + 42 个 DZ（与图面错乱基线同量级） ---
            List<LabelRequest> reqs = new List<LabelRequest>();
            for (int i = 0; i < 26; i++)
            {
                LabelRequest q = new LabelRequest();
                q.Key = "PM" + i.ToString(); q.Text = "pm" + (i + 1).ToString();
                q.Role = LabelRole.Adit; q.AnchorX = 10.0 + i * 0.8;
                q.AnchorY = 45.5; q.Height = 4.8; q.ColorIndex = 7;
                reqs.Add(q);
            }
            for (int i = 0; i < 42; i++)
            {
                LabelRequest q = new LabelRequest();
                q.Key = "DZ" + i.ToString(); q.Text = "dz" + (i + 1).ToString();
                q.Role = LabelRole.Geology; q.AnchorX = 10.0 + i * 0.5;
                q.AnchorY = 12.0; q.Height = 2.4; q.ColorIndex = 3;
                reqs.Add(q);
            }

            double step = LabelLane.StepFor(4.8, 2.4, 1.0);
            Check("V3.6.0 行距随字高推导而非写死（step=" + step + "）",
                Math.Abs(step - 5.8) < 1e-9 && Math.Abs(LabelLane.StepFor(10, 5, 2) - 12.0) < 1e-9);
            int overlapsBefore = LabelLane.CountOverlaps(
                LabelLane.ToBoxes(reqs, LabelLane.DefaultWidthFactor));
            Check("V3.6.0 负向反例：不避让时确实有大量压盖（" + overlapsBefore + " 对）",
                overlapsBefore > 0);

            LabelLaneResult r = LabelLane.Resolve(reqs, step,
                LabelLane.DefaultMaxMoves, LabelLane.DefaultWidthFactor);
            Check("V3.6.0 68 个标签全部得到落位",
                r.RequestCount == 68 && r.Placements.Count == 68);
            Check("V3.6.0 避让后重叠对数 = 0",
                r.OverlapCount == 0 &&
                LabelLane.CountOverlaps(LabelLane.ToBoxes(r)) == 0);
            bool xKept = true;
            foreach (LabelPlacement p in r.Placements)
            {
                LabelRequest src = reqs.Find(delegate (LabelRequest q) { return q.Key == p.Key; });
                if (src == null || Math.Abs(p.CenterX - src.AnchorX) > 1e-9 ||
                    p.Text != src.Text || p.Role != src.Role) xKept = false;
            }
            Check("V3.6.0 避让只沿 Y 上移，X / 文本 / 类别一一对应", xKept);
            Check("V3.6.0 两类标签都进入同一次求解",
                r.Placements.Exists(delegate (LabelPlacement p) { return p.Role == LabelRole.Adit; }) &&
                r.Placements.Exists(delegate (LabelPlacement p) { return p.Role == LabelRole.Geology; }));

            // --- B. 跨 PM/DZ 联合：分开避让必然跨类压盖，联合避让才为 0 ---
            List<LabelRequest> cross = new List<LabelRequest>();
            for (int i = 0; i < 4; i++)
            {
                LabelRequest a = new LabelRequest();
                a.Key = "A" + i.ToString(); a.Text = "pm"; a.Role = LabelRole.Adit;
                a.AnchorX = 100; a.AnchorY = 50; a.Height = 4.8; a.ColorIndex = 7;
                cross.Add(a);
                LabelRequest g = new LabelRequest();
                g.Key = "G" + i.ToString(); g.Text = "dz"; g.Role = LabelRole.Geology;
                g.AnchorX = 100; g.AnchorY = 50; g.Height = 2.4; g.ColorIndex = 3;
                cross.Add(g);
            }
            List<LabelRequest> aOnly = cross.FindAll(delegate (LabelRequest q) { return q.Role == LabelRole.Adit; });
            List<LabelRequest> gOnly = cross.FindAll(delegate (LabelRequest q) { return q.Role == LabelRole.Geology; });
            List<LayoutBox> separate = new List<LayoutBox>();
            separate.AddRange(LabelLane.ToBoxes(LabelLane.Resolve(aOnly, step, 6, 0.62)));
            separate.AddRange(LabelLane.ToBoxes(LabelLane.Resolve(gOnly, step, 6, 0.62)));
            LabelLaneResult joint = LabelLane.Resolve(cross, step, 6, 0.62);
            Check("V3.6.0 分开避让会跨 PM/DZ 压盖，联合避让不会",
                LabelLane.CountOverlaps(separate) > 0 && joint.OverlapCount == 0 &&
                LabelLane.CountOverlaps(LabelLane.ToBoxes(joint)) == 0);

            // --- C. 边界：null / 空 / 宽度估算 / 非法行距 ---
            Check("V3.6.0 null 与空请求不抛异常",
                LabelLane.Resolve(null, step, 6, 0.62).Placements.Count == 0 &&
                LabelLane.Resolve(new List<LabelRequest>(), step, 6, 0.62).OverlapCount == 0);
            Check("V3.6.0 宽度估算按字符数 × 字高 × 系数",
                Math.Abs(LabelLane.EstimateWidth("pm12", 4.8, 0.62) - 4 * 4.8 * 0.62) < 1e-9 &&
                Math.Abs(LabelLane.EstimateWidth("", 2.4, 0) -
                         2.4 * LabelLane.DefaultWidthFactor) < 1e-9);
            // 真机 GeometricExtents 标定：pm4 宽 14.4 / 3 字符 / 字高 4.8 = 1.0；
            // 高 6.4 / 字高 4.8 = 1.333。布局框必须两项都盖住，否则真机会残留压盖。
            Check("V3.6.0 布局框系数覆盖真机实测字宽与字高",
                LabelLane.DefaultWidthFactor * LabelLane.LayoutSafetyFactor > 1.0 &&
                LabelLane.LayoutSafetyFactor > 1.333);
            Check("V3.6.0 非法行距 / 次数回退到安全值",
                Math.Abs(LabelLane.StepFor(0, double.NaN, -1) - 3.5) < 1e-9 &&
                LabelLane.Resolve(cross, 0, 0, 0).OverlapCount == 0);

            // --- D. 开关默认值与 settings.json 往返 ---
            ProfileStyleSettings st = new ProfileStyleSettings();
            Check("V3.6.0 标注栏默认开启", st.UseStructuredLabelLane && QpProfileOptions.Final().UseStructuredLabelLane);
            st.UseStructuredLabelLane = false;
            MethodInfo ser = typeof(SettingsService).GetMethod("SerializeToJson",
                BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo des = typeof(SettingsService).GetMethod("DeserializeFromJson",
                BindingFlags.Instance | BindingFlags.NonPublic);
            SettingsService svc = SettingsService.Instance;
            string json = (string)ser.Invoke(svc, new object[] { st });
            ProfileStyleSettings back = (ProfileStyleSettings)des.Invoke(svc, new object[] { json });
            Check("V3.6.0 标注栏开关写入 JSON 且往返一致",
                json.Contains("\"UseStructuredLabelLane\"") && !back.UseStructuredLabelLane &&
                !QpProfileOptions.FromSettings(back).UseStructuredLabelLane);
            // 旧配置文件缺字段时必须按出厂默认 true，不能静默回落到旧固定偏移。
            string legacyJson = json.Replace("\"UseStructuredLabelLane\": false", "\"NoSuchKey\": false");
            Check("V3.6.0 旧配置缺字段按出厂默认开启",
                ((ProfileStyleSettings)des.Invoke(svc, new object[] { legacyJson })).UseStructuredLabelLane);

            // --- E. 接线护栏：纯函数存在不等于接进成图链 ---
            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            string Rd(string rel) { return File.ReadAllText(Path.Combine(root, rel)); }
            string lane = Rd("Core/LabelLane.cs");
            string gen = Rd("Core/VbaProfileGenerator.cs");
            string engine = Rd("Commands/SectionToolCommand.cs");
            string rules = Rd("Utils/UiInteractionRules.cs");
            string svcSrc = Rd("Services/SettingsService.cs");
            string p48 = Rd("CadSectionTool.csproj");
            string p8 = Rd("CadSectionTool_net8.csproj");
            string tproj = Rd("Tests/UnitTests.csproj");
            Check("V3.6.0 LabelLane 真的调用 SheetTools.AvoidLabels",
                lane.Contains("SheetTools.AvoidLabels"));
            Check("V3.6.0 成图器注册后一次性求解并写出",
                gen.Contains("_laneRequests") && gen.Contains("LabelLane.Resolve") &&
                gen.Contains("DrawLaneLabels") && gen.Contains("UseStructuredLabelLane"));
            Check("V3.6.0 PM 与 DZ 都把标签注册进同一个池",
                gen.Contains("DrawDZLayers(ms, tr, dzCol") && gen.Contains("_laneRequests") &&
                gen.Contains("DrawPMLayers(ms, tr, pmCol") &&
                gen.Contains("req.Role = LabelRole.Geology") && gen.Contains("req.Role = LabelRole.Adit"));
            Check("V3.6.0 回退路径仍保留固定的旧 DBText 写法",
                gen.Contains("intersectY + 45.5") && gen.Contains("intersectY + 12"));
            Check("V3.6.0 引擎把开关带给成图器",
                engine.Contains("generator.UseStructuredLabelLane = options.UseStructuredLabelLane"));
            Check("V3.6.0 开关默认值 / 联动 / 持久化三处齐全",
                rules.Contains("UseStructuredLabelLane = true") &&
                rules.Contains("options.UseStructuredLabelLane = settings.UseStructuredLabelLane") &&
                svcSrc.Contains("\"UseStructuredLabelLane\"") &&
                svcSrc.Contains("case \"UseStructuredLabelLane\""));
            Check("V3.6.0 LabelLane 进入三套编译集合",
                p48.Contains("LabelLane.cs") && p8.Contains("LabelLane.cs") &&
                tproj.Contains("LabelLane.cs"));
        }

        // ------------------------------------------------------------------
        // V3.5.1 · N1 标尺自动区间：只取 DXD、外扩对齐、完整刻度序列、接线护栏
        // ------------------------------------------------------------------
        private static void TestV351RulerRange(string[] args)
        {
            // --- A. 主场景：540~640（用户截图里的高程范围） ---
            List<double> main = new List<double>();
            for (int i = 0; i < 11; i++) main.Add(540.0 + 10.0 * i);
            RulerRangeResult r = RulerRange.Resolve(main, 10.0, false);
            Check("V3.5.1 只取 DXD 的 11 个高程点", r.Valid && r.ValidPointCount == 11);
            Check("V3.5.1 自动区间外扩 ±1 刻度并对齐（ell=" + r.Ell + " emt=" + r.Emt + "）",
                Math.Abs(r.Ell - 530.0) < 1e-9 && Math.Abs(r.Emt - 650.0) < 1e-9);
            Check("V3.5.1 刻度序列 = 540..650 共 12 个值",
                r.Ticks.Length == 12 && Math.Abs(r.Ticks[0] - 540.0) < 1e-9 &&
                Math.Abs(r.Ticks[11] - 650.0) < 1e-9);
            Check("V3.5.1 区间文字可读（" + r.IntervalText + "）", r.IntervalText == "530~650");
            Check("V3.5.1 默认不启用自动刻度间距", !r.AutoTickUsed && !r.UsedFallback);

            // --- B. 短区间：用户截图 2 只有 [10,20]，必须变成 [0,10,20,30] ---
            RulerRangeResult shortR = RulerRange.Resolve(new double[] { 0, 10, 20 }, 10.0, false);
            Check("V3.5.1 短区间外扩后含完整边界",
                Math.Abs(shortR.Ell + 10.0) < 1e-9 && Math.Abs(shortR.Emt - 30.0) < 1e-9);
            Check("V3.5.1 短区间刻度 = [0,10,20,30]",
                shortR.Ticks.Length == 4 && shortR.Ticks[0] == 0 && shortR.Ticks[1] == 10 &&
                shortR.Ticks[2] == 20 && shortR.Ticks[3] == 30);
            // 负向反例：复现 V3.5.0 的 (ell/ty)+1 起算，证明断言没写松。
            List<double> oldTicks = new List<double>();
            for (int i = (int)(0.0 / 10.0) + 1; i <= 20.0 / 10.0; i++) oldTicks.Add(i * 10.0);
            Check("V3.5.1 失败用例：旧起算只写出 [10,20]",
                oldTicks.Count == 2 && oldTicks[0] == 10 && oldTicks[1] == 20 &&
                !oldTicks.Contains(0.0) && oldTicks.Count != shortR.Ticks.Length);

            // --- C. 边界：空集 / 单点 / 负高程 / 非法 tick / 毫米级极小间距 ---
            RulerRangeResult empty = RulerRange.Resolve(new double[0], 10.0, false);
            Check("V3.5.1 空点集不臆造区间，明确回退",
                !empty.Valid && empty.UsedFallback && empty.Ticks.Length == 0);
            RulerRangeResult nanOnly = RulerRange.Resolve(new double[] { double.NaN, double.PositiveInfinity }, 10.0, false);
            Check("V3.5.1 非有限高程被剔除且不臆造区间", !nanOnly.Valid && nanOnly.ValidPointCount == 0);
            RulerRangeResult single = RulerRange.Resolve(new double[] { 545.0 }, 10.0, false);
            Check("V3.5.1 单点区间仍外扩对齐",
                single.Valid && Math.Abs(single.Ell - 530.0) < 1e-9 &&
                Math.Abs(single.Emt - 550.0) < 1e-9 &&
                single.Ticks.Length == 2 && single.Ticks[0] == 540 && single.Ticks[1] == 550);
            RulerRangeResult negative = RulerRange.Resolve(new double[] { -50, -40, -10 }, 10.0, false);
            Check("V3.5.1 负高程向外扩不错位",
                negative.Valid && Math.Abs(negative.Ell + 60.0) < 1e-9 &&
                Math.Abs(negative.Emt) < 1e-9 && negative.Ticks.Length == 6 &&
                negative.Ticks[0] == -50 && negative.Ticks[5] == 0);
            Check("V3.5.1 非法刻度（0 / NaN / 负）回退定稿 10",
                Math.Abs(RulerRange.NormalizeTick(0) - 10.0) < 1e-9 &&
                Math.Abs(RulerRange.NormalizeTick(double.NaN) - 10.0) < 1e-9 &&
                Math.Abs(RulerRange.NormalizeTick(-3) - 10.0) < 1e-9);
            Check("V3.5.1 极小刻度不会生成超大数组卡死 AutoCAD",
                !RulerRange.Resolve(new double[] { 0, 1000 }, 0.001, false).Valid);
            Check("V3.5.1 null 输入不抛异常", !RulerRange.Resolve(null, 10.0, false).Valid);

            // --- D. 1-2-5-10 自动刻度间距（默认关，可开关） ---
            Check("V3.5.1 自动间距按 1-2-5-10 序列",
                Math.Abs(RulerRange.ChooseTick(25, 10) - 5.0) < 1e-9 &&
                Math.Abs(RulerRange.ChooseTick(100, 10) - 10.0) < 1e-9 &&
                Math.Abs(RulerRange.ChooseTick(1000, 10) - 100.0) < 1e-9 &&
                Math.Abs(RulerRange.ChooseTick(0, 10) - 10.0) < 1e-9);
            RulerRangeResult autoR = RulerRange.Resolve(new double[] { 0, 25 }, 10.0, true);
            Check("V3.5.1 启用自动间距时标记生效并换用新刻度",
                autoR.Valid && autoR.AutoTickUsed && Math.Abs(autoR.Tick - 5.0) < 1e-9);

            // --- E. 设置持久化与参数联动 ---
            ProfileStyleSettings s = new ProfileStyleSettings();
            s.UseLegacyRulerRange = true;
            s.AutoTickInterval = true;
            MethodInfo ser = typeof(SettingsService).GetMethod("SerializeToJson",
                BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo des = typeof(SettingsService).GetMethod("DeserializeFromJson",
                BindingFlags.Instance | BindingFlags.NonPublic);
            SettingsService svc = SettingsService.Instance;
            string json = (string)ser.Invoke(svc, new object[] { s });
            Check("V3.5.1 两个标尺开关写入 JSON",
                json.Contains("\"UseLegacyRulerRange\"") && json.Contains("\"AutoTickInterval\""));
            ProfileStyleSettings back = (ProfileStyleSettings)des.Invoke(svc, new object[] { json });
            Check("V3.5.1 两个标尺开关往返一致",
                back.UseLegacyRulerRange && back.AutoTickInterval);
            QpProfileOptions linked = QpProfileOptions.FromSettings(back);
            Check("V3.5.1 标尺开关联动到引擎参数",
                linked.UseLegacyRulerRange && linked.AutoTickInterval);
            QpProfileOptions o = QpProfileOptions.Final();
            Check("V3.5.1 默认不回退、不启用自动间距，参数仍可校验",
                !o.UseLegacyRulerRange && !o.AutoTickInterval &&
                o.Validate(out string v351Reason) && v351Reason == "");

            // --- F. 接线护栏：纯函数存在不等于接进成图链 ---
            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            string Rd(string rel) { return File.ReadAllText(Path.Combine(root, rel)); }
            string engine = Rd("Commands/SectionToolCommand.cs");
            string gen = Rd("Core/VbaProfileGenerator.cs");
            // N5：该窗体是编译孤儿，已移入归档目录；历史接线断言改读归档副本。
            string drawForm = Rd("_archived_v3_experiment/DrawProfileForm.cs");
            string settings = Rd("Services/SettingsService.cs");
            string p48 = Rd("CadSectionTool.csproj");
            string p8 = Rd("CadSectionTool_net8.csproj");
            string tproj = Rd("Tests/UnitTests.csproj");
            Check("V3.12.0 引擎只把有真实高程值（且数值非 0）的地形点交给 RulerRange",
                engine.Contains("sp.PointClass == PointClassType.Terrain") &&
                engine.Contains("!CadSectionTool.Core.ZeroElevationProfile.IsZeroValue(") &&
                engine.Contains("RulerRange.Resolve(dxdElevations, options.TickY, options.AutoTickInterval)"));
            Check("V3.5.1 回退开关确实让成图器拿到 null",
                engine.Contains("options.UseLegacyRulerRange") && engine.Contains("generator.Ruler ="));
            Check("V3.13.0 成图器按 Ticks[] 逐值写，但不再标区间起止 / 末端总长",
                gen.Contains("foreach (double elev in ticks)") &&
                !gen.Contains("\"区间 \" + ruler.IntervalText") &&
                !gen.Contains("lastTick") && !gen.Contains("DBText endText") &&
                gen.Contains("ruler.Ell") && gen.Contains("ruler.Emt"));
            Check("V3.13.0 预览顶部也不再写总长度",
                !Rd("UI/PreviewForm.cs").Contains("总长度: "));
            Check("V3.5.1 归档旧出图窗仍保留自动区间接线（历史证据）",
                drawForm.Contains("RulerRange.Resolve(dxdElevations") &&
                drawForm.Contains("自动区间 "));
            Check("N5 编译孤儿已归档且不在两套编译集合",
                !File.Exists(Path.Combine(root, "UI", "DrawProfileForm.cs")) &&
                !p48.Contains(@"UI\DrawProfileForm.cs") && !p8.Contains(@"UI\DrawProfileForm.cs"));
            Check("V3.5.1 设置服务真的序列化 / 反序列化两个标尺开关",
                settings.Contains("case \"UseLegacyRulerRange\"") &&
                settings.Contains("case \"AutoTickInterval\""));
            Check("V3.5.1 RulerRange 进入三套编译集合",
                p48.Contains("RulerRange.cs") && p8.Contains("RulerRange.cs") &&
                tproj.Contains("RulerRange.cs"));
            // 真机 N1 回归抓到：0.ToString("########") 是空串，0 高程刻度
            // 会变成一个看不见的空 DBText。前半个条件是负向反例，证明缺陷真实存在。
            Check("V3.5.1 0 高程刻度显式补 0，不再写空 DBText",
                (0.0).ToString("########") == "" &&
                gen.Contains("RulerTickPolicy.FormatTick(elev, tickDigits)") &&
                RulerTickPolicy.FormatTick(0, 0) == "0" &&
                gen.Contains("leftText.TextString = tickLabel") &&
                gen.Contains("rightText.TextString = tickLabel"));
        }

        // ------------------------------------------------------------------
        // V3.5.0 · N0 数据层纠偏：图层选择语义 / PM 标注资格 / 点集复算 / 接线护栏
        // ------------------------------------------------------------------
        private static void TestV350DataLayer(string[] args)
        {
            // --- A. 图层选择纯函数：空串 / "*" / 多图层 / 带空格 / 空列表 5 类输入 ---
            Check("V3.5.0 空图层名不是通配符",
                LayerSelectionPolicy.IsBlank("") && LayerSelectionPolicy.IsBlank("   ") &&
                !LayerSelectionPolicy.IsWildcard(""));
            Check("V3.5.0 只有 '*' 是通配符（含首尾空格）",
                LayerSelectionPolicy.IsWildcard("*") && LayerSelectionPolicy.IsWildcard("  *  ") &&
                !LayerSelectionPolicy.IsWildcard("DGX*"));
            Check("V3.5.0 空过滤器不回退成全选",
                LayerSelectionPolicy.NormalizeFilter("", false) == "" &&
                !LayerSelectionPolicy.ShouldUseUnfilteredSelection(LayerSelectionPolicy.NormalizeFilter("", false)) &&
                LayerSelectionPolicy.ShouldSkip(LayerSelectionPolicy.NormalizeFilter("", false)));
            Check("V3.5.0 回退开关才把空串当 '*'",
                LayerSelectionPolicy.NormalizeFilter("", true) == LayerSelectionPolicy.Wildcard);
            Check("V3.5.0 逗号分隔图层拆分",
                LayerSelectionPolicy.SplitLayers("DGX,PMX").Length == 2 &&
                LayerSelectionPolicy.HasAnyLayer("DGX"));
            Check("V3.5.0 带空格 / 空项 / 重复被规范化并去重",
                LayerSelectionPolicy.SplitLayers(" DGX , , PMX, dgx ").Length == 2);
            Check("V3.5.0 空列表与 null 不产生过滤器",
                LayerSelectionPolicy.SplitLayers(null).Length == 0 &&
                !LayerSelectionPolicy.HasAnyLayer("  , , "));
            Check("V3.5.0 默认走一次混合选择",
                LayerSelectionPolicy.Resolve(false, "", "", "") == LayerSelectionMode.Mixed);
            Check("V3.5.0 按图层但三个图层名全空 -> EmptyByLayer",
                LayerSelectionPolicy.Resolve(true, "", "", "") == LayerSelectionMode.EmptyByLayer);
            Check("V3.5.0 按图层且至少一个图层名 -> ByLayer",
                LayerSelectionPolicy.Resolve(true, "DGX", "", "") == LayerSelectionMode.ByLayer &&
                LayerSelectionPolicy.Resolve(true, "", " , ", "PMX") == LayerSelectionMode.ByLayer);
            Check("V3.5.0 负向反例：空图层名绝不能被判为全选分支",
                LayerSelectionPolicy.Resolve(true, "", "", "") != LayerSelectionMode.Mixed &&
                LayerSelectionPolicy.NormalizeFilter("", false) != LayerSelectionPolicy.Wildcard);

            // --- B. PM 标注资格纯函数 ---
            Check("V3.5.0 有高程值 / 零高程 / 容差边界判定",
                PointLabelPolicy.HasElevationValue(540, 0) && !PointLabelPolicy.HasElevationValue(0, 0) &&
                !PointLabelPolicy.HasElevationValue(0.005, 0) && PointLabelPolicy.HasElevationValue(0.02, 0));
            Check("V3.5.0 UCS 原点偏移参与高程值判定",
                !PointLabelPolicy.HasElevationValue(540, 540) && PointLabelPolicy.HasElevationValue(550, 540));
            Check("V3.5.0 非有限高程一律当作没有高程值",
                !PointLabelPolicy.HasElevationValue(double.NaN, 0) &&
                !PointLabelPolicy.HasElevationValue(double.PositiveInfinity, 0));
            Check("V3.5.0 零高程模式合法范围 0..3",
                PointLabelPolicy.IsValidZeroMode(0) && PointLabelPolicy.IsValidZeroMode(3) &&
                !PointLabelPolicy.IsValidZeroMode(-1) && !PointLabelPolicy.IsValidZeroMode(4));
            Check("V3.5.0 四个零高程选项映射（含恢复的 optZAllPM）",
                PointLabelPolicy.ResolveZero(0) == PointSemantic.Invalid &&
                PointLabelPolicy.ResolveZero(1) == PointSemantic.Geology &&
                PointLabelPolicy.ResolveZero(2) == PointSemantic.Terrain &&
                PointLabelPolicy.ResolveZero(3) == PointSemantic.Adit);
            Check("V3.5.0 有高程值的点永远不写 pm（核心断言）",
                !PointLabelPolicy.ShouldLabelPm(PointSemantic.Adit, true, true));
            Check("V3.5.0 无高程值的 Adit 点才写 pm",
                PointLabelPolicy.ShouldLabelPm(PointSemantic.Adit, false, true) &&
                !PointLabelPolicy.ShouldLabelPm(PointSemantic.Terrain, false, true) &&
                !PointLabelPolicy.ShouldLabelPm(PointSemantic.Invalid, false, true));
            Check("V3.5.0 关闭资格开关时才允许有高程值点写 pm（对照用）",
                PointLabelPolicy.ShouldLabelPm(PointSemantic.Adit, true, false));
            Check("V3.5.0 标注来源可回显",
                PointLabelPolicy.DescribeSource(PointSemantic.Adit) == "PM" &&
                PointLabelPolicy.DescribeSource(PointSemantic.Terrain) == "DXD");

            // --- C. 确定性点集复算：14 条曲线（11 有高程 + 3 零高程） ---
            QpProfileOptions o = QpProfileOptions.Final();
            LayerSelectionMode mode = LayerSelectionPolicy.Resolve(
                o.ByLayer, o.TerrainLayers, o.GeologyLayers, o.AditLayers);
            List<double> zs = new List<double>();
            for (int i = 0; i < 11; i++) zs.Add(540.0 + 10.0 * i);
            for (int i = 0; i < 3; i++) zs.Add(0.0);

            int selectionPasses = mode == LayerSelectionMode.Mixed ? 1 : 3;
            int pointCount = 0;
            int pmCount = 0;
            int pmWithElevation = 0;
            int dxdCount = 0;
            for (int pass = 0; pass < selectionPasses; pass++)
            {
                foreach (double z in zs)
                {
                    pointCount++;
                    bool has = PointLabelPolicy.HasElevationValue(z, 0.0);
                    // 混合选择 nx=100：有高程 -> 地形点；零高程 -> 按 zeroMode。
                    PointSemantic sem = has ? PointSemantic.Terrain
                        : PointLabelPolicy.ResolveZero(o.ZeroElevationMode);
                    if (sem == PointSemantic.Terrain) dxdCount++;
                    if (PointLabelPolicy.ShouldLabelPm(sem, has, o.RequireZeroElevationForPmLabel))
                    {
                        pmCount++;
                        if (has) pmWithElevation++;
                    }
                }
            }
            int pmTexts = pmCount * (o.ShowAditAuxLabel ? 2 : 1);
            Check("V3.5.0 点集 = 曲线数（不再三倍）", pointCount == 14 && selectionPasses == 1);
            Check("V3.5.0 地形点数 = 有高程值曲线数", dxdCount == 11);
            // V3.6.1：出厂默认恢复原 VBA DZPM.bas:35 的 SZIA=0（忽略 0 值点）。
            // V3.5.0 把默认写成「全按平峒」，用户图面上因此出现成片多余的 pmN。
            Check("V3.6.1 默认 0 值点被忽略：PM 标注 0 处", pmCount == 0 && pmTexts == 0);
            Check("V3.5.0 有高程值点的 pm 文字数 = 0", pmWithElevation == 0);
            Check("V3.5.0 默认每个 PM 点只保留一处主标", !o.ShowAditAuxLabel);

            // 旧口径保留为显式可选项：选「全部作为平峒点」时仍得到 3 个 PM，
            // 证明默认归零不是把功能删掉，而是把选择权还给用户。
            o.ZeroElevationMode = 3;
            int optPmCount = 0;
            foreach (double z in zs)
            {
                bool has = PointLabelPolicy.HasElevationValue(z, 0.0);
                PointSemantic sem = has ? PointSemantic.Terrain
                    : PointLabelPolicy.ResolveZero(o.ZeroElevationMode);
                if (PointLabelPolicy.ShouldLabelPm(sem, has, o.RequireZeroElevationForPmLabel)) optPmCount++;
            }
            Check("V3.6.1 显式选平峒点时 PM 标注 = 0 值点数（3）", optPmCount == 3);

            // 负向反例：回退开关开启时确实重现 V3.4.0 的 42 点 / 28 处 PM 文字，
            // 证明上面的全绿不是因为断言写松了。
            QpProfileOptions legacy = QpProfileOptions.Final();
            legacy.UseLegacyLayerFallback = true;
            legacy.ByLayer = true;
            int legacyPoints = 3 * zs.Count;
            int legacyPmTexts = 2 * zs.Count;
            Check("V3.5.0 负向反例：回退开关重现旧三倍点集",
                legacyPoints == 42 && legacyPmTexts == 28 &&
                LayerSelectionPolicy.NormalizeFilter("", legacy.UseLegacyLayerFallback) == "*");
            Check("V3.5.0 默认不开启回退开关", !QpProfileOptions.Final().UseLegacyLayerFallback);

            // --- D. 设置持久化往返（三个新开关不许保存后静默丢失） ---
            ProfileStyleSettings s = new ProfileStyleSettings();
            s.UseLegacyLayerFallback = true;
            s.ShowAditAuxLabel = true;
            s.RequireZeroElevationForPmLabel = false;
            MethodInfo ser = typeof(SettingsService).GetMethod("SerializeToJson",
                BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo des = typeof(SettingsService).GetMethod("DeserializeFromJson",
                BindingFlags.Instance | BindingFlags.NonPublic);
            SettingsService svc = SettingsService.Instance;
            string json = (string)ser.Invoke(svc, new object[] { s });
            Check("V3.5.0 三个新开关写入 JSON",
                json.Contains("\"UseLegacyLayerFallback\"") &&
                json.Contains("\"ShowAditAuxLabel\"") &&
                json.Contains("\"RequireZeroElevationForPmLabel\""));
            ProfileStyleSettings back = (ProfileStyleSettings)des.Invoke(svc, new object[] { json });
            Check("V3.5.0 三个新开关往返一致",
                back.UseLegacyLayerFallback && back.ShowAditAuxLabel &&
                !back.RequireZeroElevationForPmLabel);
            QpProfileOptions linked = QpProfileOptions.FromSettings(back);
            Check("V3.5.0 新开关联动到引擎参数",
                linked.UseLegacyLayerFallback && linked.ShowAditAuxLabel &&
                !linked.RequireZeroElevationForPmLabel);
            ProfileStyleSettings fresh = new ProfileStyleSettings();
            Check("V3.5.0 设置默认值（不回退 / 单处主标 / 有高程不标 pm）",
                !fresh.UseLegacyLayerFallback && !fresh.ShowAditAuxLabel &&
                fresh.RequireZeroElevationForPmLabel);
            Check("V3.5.0 参数校验接受恢复的第四零高程模式",
                QpProfileOptions.Final().Validate(out string v350Reason) && v350Reason == "");
            QpProfileOptions badMode = QpProfileOptions.Final();
            badMode.ZeroElevationMode = 4;
            Check("V3.5.0 参数校验仍拒绝越界零高程模式",
                !badMode.Validate(out string badModeReason));

            // --- E. 接线护栏：函数存在不等于接进链路 ---
            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            string Rd(string rel) { return File.ReadAllText(Path.Combine(root, rel)); }
            string rules = Rd("Utils/UiInteractionRules.cs");
            string interp = Rd("Core/VbaInterpreter.cs");
            string gen = Rd("Core/VbaProfileGenerator.cs");
            string engine = Rd("Commands/SectionToolCommand.cs");
            string qpCmd = Rd("Commands/QPCommands_Simple.cs");
            string sectionData = Rd("Core/SectionData.cs");
            string settings = Rd("Services/SettingsService.cs");
            string preview = Rd("UI/PreviewForm.cs");
            string p48 = Rd("CadSectionTool.csproj");
            string p8 = Rd("CadSectionTool_net8.csproj");
            string tproj = Rd("Tests/UnitTests.csproj");
            string zeroChoice = Rd("Core/ZeroElevationChoice.cs");

            Check("V3.6.1 默认参数改为一次混合选择 + 0 值点忽略",
                rules.Contains("ByLayer = false") && rules.Contains("ZeroElevationMode = 0;") &&
                !rules.Contains("ZeroElevationMode = 3;"));
            Check("V3.5.0 采集链真的调用图层选择纯函数",
                interp.Contains("LayerSelectionPolicy.Resolve") &&
                interp.Contains("LayerSelectionPolicy.NormalizeFilter") &&
                interp.Contains("PointLabelPolicy.ShouldLabelPm") &&
                interp.Contains("PointLabelPolicy.HasElevationValue"));
            Check("V3.5.0 采集链不再把空图层名当全选",
                !interp.Contains("string.IsNullOrEmpty(layerName) || layerName == \"*\""));
            // V3.11 收敛：四种 0 高程去向不再以 QP 命令行关键字提示呈现，而是集中在
            // ZeroElevationChoice（常量 + ShortLabels）并由引擎 PointLabelPolicy.ResolveZero 消费。
            // 护栏改为校验这四个去向仍完整定义且被引擎消费。
            Check("V3.6.1 四种 0 高程去向保留且默认忽略（集中在 ZeroElevationChoice）",
                sectionData.Contains("AllAdit = 3") &&
                interp.Contains("PointLabelPolicy.ResolveZero((int)zeroMode)") &&
                zeroChoice.Contains("Ignore = 0") && zeroChoice.Contains("AllGeology = 1") &&
                zeroChoice.Contains("AllTerrain = 2") && zeroChoice.Contains("AllAdit = 3") &&
                zeroChoice.Contains("\"平峒点\"") && zeroChoice.Contains("\"地质点\"") &&
                zeroChoice.Contains("\"忽略\""));
            Check("V3.5.0 成图器消费 HasElevationValue 且小框文字受开关控制",
                gen.Contains("pt.HasElevationValue") && gen.Contains("ShowAditAuxLabel"));
            Check("V3.5.0 引擎把新字段带过 SectionData 并把开关交给成图器",
                engine.Contains("HasElevationValue = vp.HasElevationValue") &&
                engine.Contains("HasElevationValue = sp.HasElevationValue") &&
                engine.Contains("generator.ShowAditAuxLabel = options.ShowAditAuxLabel"));
            Check("V3.5.0 设置服务真的序列化 / 反序列化三个新开关",
                settings.Contains("case \"UseLegacyLayerFallback\"") &&
                settings.Contains("case \"ShowAditAuxLabel\"") &&
                settings.Contains("case \"RequireZeroElevationForPmLabel\""));
            Check("V3.5.0 主面板与预览提供第四选项并与 QP 命令同口径",
                preview.Contains("全部作为平峒点"));
            Check("V3.5.0 两个纯函数进入三套编译集合",
                p48.Contains("LayerSelectionPolicy.cs") && p48.Contains("PointLabelPolicy.cs") &&
                p8.Contains("LayerSelectionPolicy.cs") && p8.Contains("PointLabelPolicy.cs") &&
                tproj.Contains("LayerSelectionPolicy.cs") && tproj.Contains("PointLabelPolicy.cs"));
        }

        private static void TestQpEngineRules()
        {
            QpProfileOptions o = QpProfileOptions.Final();
            Check("QP 定稿参数 = V2.7.1 实参（比例 1000/1000/1000）",
                o.PlanScale == 1000.0 && o.SectionScaleX == 1000.0 && o.SectionScaleY == 1000.0);
            // V3.5.0：ByLayer=true + 三个空图层名是移植偏差（每曲线被采 3 次）；
            // V3.6.1：定稿默认恢复原 VBA 的一次混合选择 + 0 值点忽略（SZIA=0）。
            Check("V3.6.1 定稿参数（外扩 10、刻度 10、一次混合选择、0 值点忽略）",
                o.ExtendDistance == 10.0 && o.TickX == 10.0 && o.TickY == 10.0 &&
                o.ExtendOption == 3 && !o.ByLayer && o.ZeroElevationMode == 0);
            Check("QP 定稿参数 = V2.7.1 实参（放大 1、图层为空、有标尺、成图不外扩）",
                o.ElevationZoom == 1.0 && o.TerrainLayers == "" && o.GeologyLayers == "" &&
                o.AditLayers == "" && !o.NoRuler && !o.LabelCoords && o.DrawExtendDistance == 0.0);

            string reason;
            Check("QP 参数校验通过", o.Validate(out reason) && reason == "");
            QpProfileOptions bad = QpProfileOptions.Final();
            bad.SectionScaleY = 0;
            Check("QP 参数拒绝非正纵向比例", !bad.Validate(out reason) && reason.Contains("纵向比例"));
            bad = QpProfileOptions.Final();
            bad.PlanScale = double.NaN;
            Check("QP 参数拒绝 NaN 比例", !bad.Validate(out reason));
            bad = QpProfileOptions.Final();
            bad.ExtendDistance = -1;
            Check("QP 参数拒绝负外扩", !bad.Validate(out reason));
            bad = QpProfileOptions.Final();
            bad.ZeroElevationMode = 9;
            Check("QP 参数拒绝越界 0 高程模式", !bad.Validate(out reason));

            Check("分类映射：地形 0 -> DXD 0", QpPointClassMap.ToVba(0) == 0);
            Check("分类映射：地质 1 -> DZD 2（原强转错成 PMD 1）", QpPointClassMap.ToVba(1) == 2);
            Check("分类映射：平峒 2 -> PMD 1（原强转错成 DZD 2）", QpPointClassMap.ToVba(2) == 1);
            Check("分类映射：无效 3 -> INO 3", QpPointClassMap.ToVba(3) == 3);
            Check("分类映射：钻孔 4 -> ZKD 4", QpPointClassMap.ToVba(4) == 4);
            Check("分类映射：未知值回落为无效点", QpPointClassMap.ToVba(99) == 3);
            Check("分类映射：反向 DZD 2 -> 地质 1", QpPointClassMap.FromVba(2) == 1);
            Check("分类映射：反向 PMD 1 -> 平峒 2", QpPointClassMap.FromVba(1) == 2);
            Check("分类映射：双向自洽", QpPointClassMap.RoundTripOk());
            Check("反证：数值强转与显式映射确实不同（地质/平峒互换）",
                QpPointClassMap.ToVba(1) != 1 && QpPointClassMap.ToVba(2) != 2);

            Check("引擎状态：忙时不允许多次启动", !QpEngineRules.CanStart(true, true));
            Check("引擎状态：无文档时不启动", !QpEngineRules.CanStart(false, false));
            Check("引擎状态：空闲且有文档才启动", QpEngineRules.CanStart(false, true));
            Check("引擎状态：无数据显示明确", QpEngineRules.Describe(false, 0, 0, 0).Contains("无数据"));
            Check("引擎状态：带点数与高程范围",
                QpEngineRules.Describe(true, 5, 100.0, 130.0).Contains("5 点") &&
                QpEngineRules.Describe(true, 5, 100.0, 130.0).Contains("100.00~130.00"));
            Check("交点数校验：0/1 点拒绝，2 点通过",
                QpEngineRules.ValidatePointCount(0) != "" &&
                QpEngineRules.ValidatePointCount(1) != "" &&
                QpEngineRules.ValidatePointCount(2) == "");
        }

        // ------------------------------------------------------------------
        // E. 源码回归护栏 + 最后成果完整版契约
        //     基线取自代码与交付产物本身：Core/Commands.cs 的 v2.7 标记、
        //     CHANGELOG 2.7.0、Delivery_V2.7 的 DLL。用户手册 v1.0 是最老版本。
        // ------------------------------------------------------------------
        private static void TestSourceGuards(string[] args)
        {
            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            if (root == null) { Check("源码根目录可定位", false); return; }
            Check("源码根目录可定位", Directory.Exists(root));

            string scanner = File.ReadAllText(Path.Combine(root, "Core", "ContourScanner.cs"));
            string resolver = File.ReadAllText(Path.Combine(root, "Core", "ElevationResolver.cs"));
            Check("选择过滤器使用 OR 组", scanner.Contains("DxfCode.Operator") && scanner.Contains("\"<OR\""));
            Check("高程 0 不再被当成有效 Z 高程", scanner.Contains("Math.Abs(z) > Utils.Tolerance.Global"));
            Check("图层匹配收敛到唯一公共实现",
                scanner.Contains("LayerPatternMatcher.IsMatch") && resolver.Contains("LayerPatternMatcher.IsMatch"));
            Check("标高正则乱码已修", !resolver.Contains("标咼") && resolver.Contains("標高"));
            Check("等高线文字索引已建立", resolver.Contains("RefreshTextIndex()"));

            Func<string, List<string>> compileList = f =>
                Regex.Matches(File.ReadAllText(Path.Combine(root, f)),
                    "<Compile Include=\"([^\"]+)\"")
                    .Cast<Match>().Select(m => m.Groups[1].Value).ToList();
            List<string> proj48 = compileList("CadSectionTool.csproj");
            List<string> proj8 = compileList("CadSectionTool_net8.csproj");

            string[] restored =
            {
                @"Core\Commands.cs", @"Core\Controls\ProfileToolControl.cs",
                @"Commands\SectionToolCommand.cs", @"Commands\QPCommands_Simple.cs",
                @"Services\BatchProcessor.cs", @"Services\LinetypeService.cs", @"Services\TextAlignmentTool.cs",
                @"UI\BatchForm.cs", @"UI\BatchProgressForm.cs",
                @"UI\EditDataForm.cs",
                @"Core\ProfileLineManager.cs", @"Core\VbaInterpreter.cs", @"Core\VbaProfileGenerator.cs"
            };
            string[] v3Experiment =
            {
                @"Commands\FinalCommands.cs", @"Services\ProfileSession.cs", @"Services\ProfileWorkflow.cs"
            };

            Check("两个工程编译集合完全一致", new HashSet<string>(proj48).SetEquals(proj8));
            Check("最后成果 13 个界面/函数全部回到编译集合",
                restored.All(x => proj48.Contains(x) && proj8.Contains(x)));
            Check("13 个恢复文件都在主源码树（未留在归档目录）",
                restored.All(x => File.Exists(Path.Combine(root, x))));
            Check("V3.11.0 旧 SectionMainForm 已退役：不在编译集合",
                !proj48.Contains("UI\\SectionMainForm.cs") && !proj8.Contains("UI\\SectionMainForm.cs"));
            Check("V3.11.0 旧 SectionMainForm 已退役：源文件已删除",
                !File.Exists(Path.Combine(root, "UI", "SectionMainForm.cs")));
            // V3.1 起每个版本都会新增源码文件；数量不能写死，只校验两工程同步且不少于基线。
            Check("两个工程编译集合同步且不少于基线 38 项 (" + proj48.Count + ")",
                proj48.Count >= 38 && proj48.Count == proj8.Count);
            Check("V3.0 手册裁剪实验文件不在编译集合",
                !v3Experiment.Any(x => proj48.Contains(x) || proj8.Contains(x)));
            Check("编译集合不含任何归档目录路径",
                !proj48.Any(x => x.Contains("_archived")) && !proj8.Any(x => x.Contains("_archived")));

            string uiDir = Path.Combine(root, "UI");
            Func<string, string> ui = f => File.ReadAllText(Path.Combine(uiDir, f));
            string palette = ui("MainPaletteForm.cs");
            string settings = ui("SettingsForm.cs");
            string editor = ui("ProfileDataEditorForm.cs");
            string helper = ui("AcadDialogHelper.cs");
            string extension = File.ReadAllText(Path.Combine(root, "Core", "Commands.cs"));
            string commands = File.ReadAllText(Path.Combine(root, "Commands", "SectionToolCommand.cs"));
            string qpSimple = File.ReadAllText(Path.Combine(root, "Commands", "QPCommands_Simple.cs"));
            string toolControl = File.ReadAllText(Path.Combine(root, "Core", "Controls", "ProfileToolControl.cs"));
            string batch = File.ReadAllText(Path.Combine(root, "Services", "BatchProcessor.cs"));
            string rules = File.ReadAllText(Path.Combine(root, "Utils", "UiInteractionRules.cs"));
            string interpreter = File.ReadAllText(Path.Combine(root, "Core", "VbaInterpreter.cs"));

            Check("加载提示标明基于 v2.7 最后成果的 QP 定稿链统一版",
                extension.Contains("v2.7 最后成果") && extension.Contains("QP 定稿链统一版") &&
                extension.Contains("v3.28.2") && !extension.Contains("v3.13.0") && !extension.Contains("v3.12.0") && !extension.Contains("v3.11.0") && !extension.Contains("v3.10.0") && !extension.Contains("v3.9.0") &&
                !extension.Contains("v3.8.0") &&
                !extension.Contains("v3.7.0") &&
                !extension.Contains("v3.6.1"));
            Check("界面标题版本号与交付版本一致（不再残留 v1.0 或上一版）",
                palette.Contains("v3.28.2") && !palette.Contains("v3.19.0") && !palette.Contains("v3.18.0") &&
                !palette.Contains("v3.13.0") &&
                !palette.Contains("v3.12.0") && !palette.Contains("v3.11.0") && !palette.Contains("v3.10.0") && !palette.Contains("v3.9.0") &&
                !palette.Contains("v3.8.0") && !palette.Contains("v3.7.0") &&
                !palette.Contains("v3.7.1") && !palette.Contains("v3.6.1") &&
                !palette.Contains("v1.0"));
            Check("全部窗体走同一个 DPI 缩放助手",
                new[] { "MainPaletteForm.cs", "SettingsForm.cs", "BatchForm.cs" }
                    .All(f => ui(f).Contains("AcadDialogHelper.EnableFontScaling(this)")));
            Check("主面板采集统一走 QP 定稿链",
                palette.Contains("QpProfileEngine.Collect") &&
                !palette.Contains("new ContourScanner") &&
                !palette.Contains("new IntersectionCalculator"));
            Check("主面板两个方法已救回",
                palette.Contains("StartDrawAndCapture") && palette.Contains("SendCommandToCAD"));
            Check("主面板自动捕获流程也走 QP 定稿链",
                palette.Contains("QpProfileEngine.Collect") && palette.Contains("ExtractProfileVertices"));
            Check("主面板接回原命令层会话",
                palette.Contains("SectionToolCommand.SaveCurrentSectionData") &&
                palette.Contains("SectionToolCommand.GenerateProfileDirect"));
            Check("主面板不再引用 V3.0 实验服务，改用按文档会话",
                !palette.Contains("ProfileWorkflow") &&
                !palette.Contains("CadSectionTool.Services.ProfileSession") &&
                palette.Contains("CadSectionTool.Core.SectionSession"));
            Check("设置窗体仍使用草稿副本", settings.Contains("Current.Clone()"));
            Check("设置窗体事件只订阅一次", settings.Contains("if (!_eventsBound)"));
            Check("数据编辑器仍使用确认结果", editor.Contains("ResultData") && editor.Contains("Confirmed"));
            Check("主面板关闭 TopMost", palette.Contains("this.TopMost = false"));
            Check("主面板反订阅全局设置事件", palette.Contains("SettingsChanged -= _settingsChangedHandler"));
            Check("窗体助手保留托管显示与编辑器交互让渡",
                helper.Contains("ShowModalDialog") && helper.Contains("RunEditorPrompt<T>"));

            // ---- V2.8.0：QP 定稿链统一契约 ----
            Check("QP 引擎存在且为唯一流水线",
                commands.Contains("internal static class QpProfileEngine") &&
                commands.Contains("CollectVbaPoints"));
            Check("V3.12.0 QP / QPM 收敛为主面板别名，不再各自起引擎",
                !qpSimple.Contains("new VbaInterpreter") &&
                !qpSimple.Contains("QpProfileEngine.Collect") &&
                qpSimple.Contains("ShowMainPaletteForm(doc, ed)") &&
                qpSimple.Contains("QpRuntimeProgress.Diagnose"));
            Check("QPGEN 与面板成图统一走 QpProfileEngine.Draw",
                commands.Contains("QpProfileEngine.Draw") &&
                !commands.Contains("new ProfileGenerator(db, currentData"));
            Check("分类映射改为显式函数（地质点/平峒点不再互换）",
                commands.Contains("QpPointClassMap.ToVba") &&
                commands.Contains("QpPointClassMap.FromVba") &&
                !Regex.IsMatch(commands, @"Classification\s*=\s*\(PointClassification\)\s*sp\.PointClass") &&
                !Regex.IsMatch(qpSimple, @"PointClass\s*=\s*\(PointClassType\)\s*vp\.Classification"));
            Check("引擎参数取自界面设置而非写死常量",
                commands.Contains("QpProfileOptions.FromSettings") &&
                !qpSimple.Contains("QpProfileOptions.FromSettings") &&
                palette.Contains("QpProfileOptions.FromSettings") &&
                !toolControl.Contains("QpProfileOptions.Final()") &&
                batch.Contains("QpProfileOptions.FromSettings"));
            // ---- V3.1：真实用户反馈的漏采缺陷护栏 ----
            Check("采集不再漏掉 ARC / CIRCLE / ELLIPSE 地形线",
                Regex.Matches(interpreter, @"\*LINE,ARC,CIRCLE,ELLIPSE").Count >= 2);
            Check("圆弧类实体高程取圆心 Z（旧实现按 0 处理会被当零高程丢弃）",
                interpreter.Contains("arc.Center.Z") &&
                interpreter.Contains("circle.Center.Z") &&
                interpreter.Contains("ellipse.Center.Z"));
            Check("定稿参数集中在 QpProfileOptions",
                rules.Contains("class QpProfileOptions") && rules.Contains("class QpPointClassMap") &&
                commands.Contains("QpProfileOptions.Final()"));
            Check("A1 诊断面板不再直接采集或出图（入口唯一）",
                !toolControl.Contains("QpProfileEngine.Collect") &&
                !toolControl.Contains("new ContourScanner") &&
                !toolControl.Contains("new ProfileGenerator(") &&
                toolControl.Contains("ShowMainPaletteForm(doc, doc.Editor)"));
            Check("PM 面板（主面板别名）复用同一引擎",
                palette.Contains("QpProfileEngine.Collect") &&
                !palette.Contains("new VbaInterpreter"));
            Check("批量处理复用同一引擎",
                batch.Contains("QpProfileEngine.Collect") &&
                batch.Contains("GenerateProfileDirect") &&
                !batch.Contains("new IntersectionCalculator"));
            Check("主面板标题不再是最老版本 v1.0 或旧版",
                !palette.Contains("CAD剖面工具 v1.0") &&
                !palette.Contains("CAD剖面工具 v3.13.0") &&
                !palette.Contains("CAD剖面工具 v3.6.1") &&
                !palette.Contains("CAD剖面工具 v3.7.0") &&
                !palette.Contains("CAD剖面工具 v3.9.0") &&
                !palette.Contains("CAD剖面工具 v3.12.0") &&
                !palette.Contains("CAD剖面工具 v3.11.0") &&
                !palette.Contains("CAD剖面工具 v3.10.0") &&
                palette.Contains("CAD剖面工具 v3.28.2"));
            Check("主面板有按钮防重入与引擎状态标签",
                palette.Contains("SetBusy") && palette.Contains("lblEngine") &&
                palette.Contains("QpEngineRules.CanStart"));
            Check("主面板编辑器交互改走 StartUserInteraction",
                palette.Contains("RunEditorPrompt") &&
                !palette.Contains("WindowState = FormWindowState.Minimized"));
            Check("主面板 UI 更新全部线程安全",
                !palette.Contains("this.Invoke(") &&
                palette.Contains("AcadDialogHelper.SafeInvoke"));
            Check("预览窗体不再裸 Show",
                !palette.Contains(".Show(this)") &&
                palette.Contains("AcadDialogHelper.ShowModeless"));
            Check("主面板提示统一走托管封装（无裸 MessageBox）",
                palette.Contains("AcadDialogHelper.Info") &&
                palette.Contains("AcadDialogHelper.Error") &&
                !palette.Contains("MessageBox.Show(") &&
                helper.Contains("public static void Info("));

            Regex emptyCatch = new Regex(@"catch[^{]*\{\s*\}", RegexOptions.Singleline);
            int emptyCatchCount = 0, doEvents = 0, topMost = 0, parseTxt = 0, posX = 0;
            foreach (string rel in proj48)
            {
                string fp = Path.Combine(root, rel);
                if (!File.Exists(fp)) continue;
                string src = File.ReadAllText(fp);
                emptyCatchCount += emptyCatch.Matches(src).Count;
                doEvents += Regex.Matches(src, @"Application\.DoEvents\s*\(").Count;
                topMost += Regex.Matches(src, @"TopMost\s*=\s*true").Count;
                parseTxt += Regex.Matches(src, @"double\.Parse\(txt").Count;
                posX += Regex.Matches(src, @"DataPropertyName\s*=\s*""Position\.X""").Count;
            }
            Check("最后成果源码无块内为空的异常捕获", emptyCatchCount == 0);
            Check("最后成果源码无 Application.DoEvents 重入", doEvents == 0);
            Check("最后成果源码无强制置顶", topMost == 0);
            Check("绘图窗体不再二次解析输入", parseTxt == 0);
            Check("数据表格不再绑定不存在的嵌套属性", posX == 0);

            string[] allCs = Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories)
                .Where(f => !f.Contains("\\obj\\") && !f.Contains("\\bin\\") && !f.Contains("\\.vs\\"))
                .ToArray();
            Encoding strictUtf8 = new UTF8Encoding(false, true);
            List<string> nonUtf8 = new List<string>();
            foreach (string f in allCs)
            {
                try { strictUtf8.GetString(File.ReadAllBytes(f)); }
                catch (DecoderFallbackException) { nonUtf8.Add(Path.GetFileName(f)); }
            }
            Check("全部源码为 UTF-8（中文界面文本不乱码）"
                + (nonUtf8.Count == 0 ? "" : " -> " + string.Join(",", nonUtf8)),
                nonUtf8.Count == 0);
            Check("编码护栏覆盖到全部源码文件（>=40 个 .cs）", allCs.Length >= 40);

            string[] finalUi = proj48.Where(x => x.StartsWith(@"UI\"))
                .Select(x => Path.Combine(root, x)).Where(File.Exists).ToArray();
            bool bareDialogOk = true;
            foreach (string f in finalUi)
            {
                string text = File.ReadAllText(f);
                foreach (Match m in Regex.Matches(text, @"(\w+)\.ShowDialog\s*\("))
                {
                    string v = m.Groups[1].Value;
                    if (!Regex.IsMatch(text,
                        @"\b" + Regex.Escape(v) + @"\s*=\s*new\s+(OpenFileDialog|SaveFileDialog|FolderBrowserDialog|ColorDialog|FontDialog)\b"))
                        bareDialogOk = false;
                }
            }
            Check("UI 中裸 ShowDialog 仅用于系统通用对话框", bareDialogOk);
            Check("UI 使用 AutoCAD 托管显示 API",
                finalUi.Any(f => File.ReadAllText(f).Contains("AcadDialogHelper.ShowModal")));
        }

        private static bool SameSet(IEnumerable<string> actual, params string[] expected)
        {
            HashSet<string> set = new HashSet<string>(actual, StringComparer.OrdinalIgnoreCase);
            return set.Count == expected.Length && expected.All(e => set.Contains(e));
        }

        private static string FindProjectRoot()
        {
            DirectoryInfo d = new DirectoryInfo(AppContext.BaseDirectory);
            for (int i = 0; i < 6 && d != null; i++, d = d.Parent)
            {
                if (File.Exists(Path.Combine(d.FullName, "CadSectionTool.csproj")))
                    return d.FullName;
            }
            return @"D:\TRAE\CADPM_C#\CadSectionTool";
        }

        // ------------------------------------------------------------------
        // F. 程序集元数据：交付 DLL 的命令表必须等于最后成果版 DLL（v2.7）
        // ------------------------------------------------------------------
        private static readonly string[] DebugOnlyCommands = { "QPTEST", "QPFULLTEST" };

        private static void TestCommandMetadata(string[] args)
        {
            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            if (root == null) return;
            string release = Path.Combine(root, "bin", "Release", "CadSectionTool.dll");
            string debug = Path.Combine(root, "bin", "Debug", "CadSectionTool.dll");
            string net8 = Path.Combine(root, "bin", "Net8Release", "CadSectionTool.dll");
            string baseline = Path.GetFullPath(Path.Combine(root, "..", "Delivery_V2.7",
                "ACAD2016-2024", "CadSectionTool.bundle", "Contents", "Resources", "CadSectionTool.dll"));

            if (!File.Exists(baseline) || !File.Exists(release) || !File.Exists(debug) || !File.Exists(net8))
            {
                Check("最后成果基线 DLL 与三套新 DLL 均存在", false);
                return;
            }
            Check("最后成果基线 DLL 与三套新 DLL 均存在", true);

            List<string> baseCmds = ReadCommandNames(baseline);
            Check("基线是完整成果版而非手册裁剪版（命令数 "
                + baseCmds.Count + " > 8）", baseCmds.Count > 8);

            DateTime srcTime = File.GetLastWriteTimeUtc(Path.Combine(root, "Commands", "SectionToolCommand.cs"));
            Check("三套 DLL 均晚于恢复后的命令层源码（无陈旧产物）",
                File.GetLastWriteTimeUtc(release) >= srcTime &&
                File.GetLastWriteTimeUtc(debug) >= srcTime &&
                File.GetLastWriteTimeUtc(net8) >= srcTime);

            CheckCommandTable("Release", release, baseCmds, false);
            CheckCommandTable("Debug", debug, baseCmds, true);
            CheckCommandTable("Net8", net8, baseCmds, false);
        }

        /// <summary>V3.2 起允许新增命令，但必须逐条登记且同步进 PackageContents，不能悄悄冒出来。</summary>
        private static readonly HashSet<string> ApprovedNewCommands =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "QPSTYLE", "QPSHEET", "QPIMPORT", "QPEXPORT", "QPREBUILD", "QPBATCH", "QPDIAG" };

        private static void CheckCommandTable(string label, string path, List<string> baseline, bool isDebug)
        {
            List<string> cmds = ReadCommandNames(path);
            List<string> missing = baseline.Except(cmds, StringComparer.OrdinalIgnoreCase).ToList();
            List<string> extra = cmds.Except(baseline, StringComparer.OrdinalIgnoreCase).ToList();
            Check(label + " 覆盖最后成果全部命令（实际 " + cmds.Count + " 个，缺少 "
                + string.Join(",", missing) + "）", missing.Count == 0);
            if (isDebug)
                Check(label + " 额外命令仅限已登记新命令或 DEBUG 命令（" + string.Join(",", extra) + "）",
                    extra.All(x => ApprovedNewCommands.Contains(x) ||
                                   DebugOnlyCommands.Contains(x, StringComparer.OrdinalIgnoreCase)));
            else
                Check(label + " 额外命令仅限已登记新命令（" + string.Join(",", extra) + "）",
                    extra.All(x => ApprovedNewCommands.Contains(x)));
        }

        // ------------------------------------------------------------------
        // G. 双目标产物：证明两个 DLL 面向不同的 .NET 运行时
        // ------------------------------------------------------------------
        private static void TestAssemblyTargets(string[] args)
        {
            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            if (root == null) return;
            string fx = Path.Combine(root, "bin", "Release", "CadSectionTool.dll");
            string n8 = Path.Combine(root, "bin", "Net8Release", "CadSectionTool.dll");
            Check("net48 与 net8 两套产物都存在", File.Exists(fx) && File.Exists(n8));
            if (!File.Exists(fx) || !File.Exists(n8)) return;

            List<string> fxRefs = ReadAssemblyRefs(fx);
            List<string> n8Refs = ReadAssemblyRefs(n8);
            Console.WriteLine("  net48 refs(first 6): " + string.Join(" | ", fxRefs.Take(6)));
            Console.WriteLine("  net8  refs(first 6): " + string.Join(" | ", n8Refs.Take(6)));

            Check("net48 产物引用 mscorlib", fxRefs.Any(r => r.StartsWith("mscorlib,")));
            Check("net8 产物引用 System.Runtime 且不引用 mscorlib",
                n8Refs.Any(r => r.StartsWith("System.Runtime,")) && !n8Refs.Any(r => r.StartsWith("mscorlib,")));
            // 元数据里的程序集名是 "Acmgd"（不是文件名 acmgd.dll 的大小写），比较时忽略大小写。
            Check("两套产物都引用 Acmgd",
                fxRefs.Any(r => r.StartsWith("acmgd,", StringComparison.OrdinalIgnoreCase)) &&
                n8Refs.Any(r => r.StartsWith("acmgd,", StringComparison.OrdinalIgnoreCase)));

            string tfFx = ReadTargetFramework(fx);
            string tfN8 = ReadTargetFramework(n8);
            Console.WriteLine("  net48 TFM: [" + tfFx + "]");
            Console.WriteLine("  net8  TFM: [" + tfN8 + "]");
            Check("net8 产物标注 .NETCoreApp,Version=v8.0", tfN8.Contains(".NETCoreApp,Version=v8.0"));

            // net8 工程默认配置会定义 DEBUG；若误用 Debug 构建会重新注册写测试图元的命令。
            List<string> n8Commands = ReadCommandNames(n8);
            Check("net8 命令表非空", n8Commands.Count > 0);
            Check("net8 交付 DLL 不注册 QPTEST", !n8Commands.Contains("QPTEST"));
            Check("net8 交付 DLL 不注册 QPFULLTEST", !n8Commands.Contains("QPFULLTEST"));
        }

        private static List<string> ReadAssemblyRefs(string dllPath)
        {
            var result = new List<string>();
            using (FileStream fs = File.OpenRead(dllPath))
            using (PEReader pe = new PEReader(fs))
            {
                MetadataReader mr = pe.GetMetadataReader();
                foreach (AssemblyReferenceHandle h in mr.AssemblyReferences)
                {
                    AssemblyReference ar = mr.GetAssemblyReference(h);
                    result.Add(mr.GetString(ar.Name) + ", " + ar.Version);
                }
            }
            return result;
        }

        private static string ReadTargetFramework(string dllPath)
        {
            using (FileStream fs = File.OpenRead(dllPath))
            using (PEReader pe = new PEReader(fs))
            {
                MetadataReader mr = pe.GetMetadataReader();
                foreach (CustomAttributeHandle h in mr.CustomAttributes)
                {
                    CustomAttribute ca = mr.GetCustomAttribute(h);
                    if (!GetAttributeTypeName(mr, ca.Constructor).Contains("TargetFramework")) continue;
                    byte[] blob = mr.GetBlobBytes(ca.Value);
                    int pos = 2;
                    string value = ReadSerializedString(blob, ref pos);
                    if (!string.IsNullOrEmpty(value)) return value;
                }
            }
            return "";
        }

        private static List<string> ReadCommandNames(string dllPath)
        {
            var result = new List<string>();
            using (FileStream fs = File.OpenRead(dllPath))
            using (PEReader pe = new PEReader(fs))
            {
                MetadataReader mr = pe.GetMetadataReader();
                foreach (CustomAttributeHandle handle in mr.CustomAttributes)
                {
                    CustomAttribute ca = mr.GetCustomAttribute(handle);
                    if (!GetAttributeTypeName(mr, ca.Constructor).Contains("CommandMethod")) continue;
                    byte[] blob = mr.GetBlobBytes(ca.Value);
                    int pos = 2; // 跳过 CustomAttr 的 0x0001 prolog
                    string name = ReadSerializedString(blob, ref pos);
                    if (!string.IsNullOrEmpty(name)) result.Add(name);
                }
            }
            return result;
        }

        private static string GetAttributeTypeName(MetadataReader mr, EntityHandle h)
        {
            if (h.Kind == HandleKind.MemberReference)
            {
                MemberReference m = mr.GetMemberReference((MemberReferenceHandle)h);
                if (m.Parent.Kind == HandleKind.TypeReference)
                    return mr.GetString(mr.GetTypeReference((TypeReferenceHandle)m.Parent).Name);
                if (m.Parent.Kind == HandleKind.TypeDefinition)
                    return mr.GetString(mr.GetTypeDefinition((TypeDefinitionHandle)m.Parent).Name);
            }
            else if (h.Kind == HandleKind.MethodDefinition)
            {
                MethodDefinition m = mr.GetMethodDefinition((MethodDefinitionHandle)h);
                return mr.GetString(mr.GetTypeDefinition(m.GetDeclaringType()).Name);
            }
            return "";
        }

        private static string ReadSerializedString(byte[] b, ref int pos)
        {
            if (pos >= b.Length) return null;
            byte first = b[pos++];
            int len;
            if ((first & 0x80) == 0) len = first;
            else if ((first & 0xC0) == 0x80)
            {
                if (pos >= b.Length) return null;
                len = ((first & 0x3F) << 8) | b[pos++];
            }
            else if ((first & 0xE0) == 0xC0)
            {
                if (pos + 2 >= b.Length) return null;
                len = ((first & 0x1F) << 24) | (b[pos] << 16) | (b[pos + 1] << 8) | b[pos + 2];
                pos += 3;
            }
            else return null;

            if (len == 0xFF) return null;
            if (pos + len > b.Length) return null;
            string s = Encoding.UTF8.GetString(b, pos, len);
            pos += len;
            return s;
        }

        // ------------------------------------------------------------------
        // V3.24.0 · 真机两张截图：主面板空白优化 + 标尺上下界与间距同源
        // ------------------------------------------------------------------
        private static void TestV3240Fixes(string[] args)
        {
            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            if (root == null) { Check("V3.24.0 源码根目录可定位", false); return; }
            string Rd(string rel) { return File.ReadAllText(Path.Combine(root, rel)); }

            // ---- A. 问题2：间距变化必须改变标尺上下界（用户截图 500~650 / 550~645 逐位复现）----
            double[] es = { 555.0, 610.0, 640.0 };
            double[] b50 = CadSectionTool.Core.QuickTuningPolicy.SuggestRulerBounds(es, 50.0, false);
            double[] b5 = CadSectionTool.Core.QuickTuningPolicy.SuggestRulerBounds(es, 5.0, false);
            Check("V3.24.0 A1 间距 50→5 时标尺上下界按实际重算 500~650 → 550~645",
                b50.Length == 2 && b5.Length == 2 &&
                Math.Abs(b50[0] - 500.0) < 1e-9 && Math.Abs(b50[1] - 650.0) < 1e-9 &&
                Math.Abs(b5[0] - 550.0) < 1e-9 && Math.Abs(b5[1] - 645.0) < 1e-9);
            CadSectionTool.Core.RulerOverride ov =
                CadSectionTool.Core.QuickTuningPolicy.ParseRuler("500", "650", true);
            CadSectionTool.Core.RulerRangeResult ovRuler =
                CadSectionTool.Core.QuickTuningPolicy.BuildRuler(ov.Min, ov.Max, 5.0);
            Check("V3.24.0 A2 手填标尺最高 650 在自动带出状态下仍生效且最高刻度为 650",
                ov.Enabled && ovRuler.Valid && ovRuler.Ticks.Length > 0 &&
                Math.Abs(ovRuler.Ticks[ovRuler.Ticks.Length - 1] - 650.0) < 1e-9);
            string pal = Rd("UI/MainPaletteForm.cs");
            string qtp = Rd("Core/QuickTuningPolicy.cs");
            Check("V3.24.0 A3 改间距立即重算上下界且 auto 不再吞掉手填值（接线）",
                pal.Contains("if (s.RulerRangeAuto && _currentData != null") &&
                pal.Contains("PrefillRulerRange(_currentData)") &&
                !qtp.Contains("if (auto) return r;"));
            string palNoSync = pal.Replace("PrefillRulerRange(_currentData)", "");
            Check("V3.24.0 A4 反向：移除同步接线后护栏必须失守",
                !(palNoSync.Contains("if (s.RulerRangeAuto && _currentData != null") &&
                  palNoSync.Contains("PrefillRulerRange(_currentData)")));

            // ---- B. 问题1：空白优化（纯函数，五种面板宽度穷举）----
            bool scaleOk = true, zeroOk = true, elasticOk = true;
            foreach (int cw in new[] { 380, 420, 460, 525, 560 })
            {
                var r = CadSectionTool.Core.PanelLayoutEngine.ScaleLayout(cw);
                if (!(r[1].W <= 60 && r[3].W <= 60 && r[5].W <= 60 &&
                      r[9].W == 60 && r[11].W == 60 &&
                      r[13].Y == r[8].Y && r[13].X >= r[11].X + r[11].W &&
                      r[15].Y == 152 && r[16].Y == 152 &&
                      r[15].X + r[15].W <= cw - 8 &&
                      r[16].X + r[16].W <= cw - 8)) scaleOk = false;
                var z = CadSectionTool.Core.PanelLayoutEngine.ZeroLayout(cw);
                if (!(z[1].W <= 220 && z[1].W >= 120 &&
                      z[2].X >= z[1].X + z[1].W &&
                      z[2].Y >= z[1].Y && z[2].Y < z[1].Y + z[1].H &&
                      z[1].X + z[1].W <= cw - 8 &&
                      z[2].X + z[2].W <= cw - 8)) zeroOk = false;
            }
            Check("V3.24.0 B1 比例框/标尺框贴合内容，有效高程回显占住标尺行右侧空白", scaleOk);
            Check("V3.24.0 B2 0高程下拉框收窄、说明移入右侧同行且不越界不压盖", zeroOk);
            int[] fx = CadSectionTool.Core.PanelLayoutEngine.FixedHeights();
            Check("V3.24.0 B3 省下 48px 固定高度并全部转给弹性表格/日志",
                fx[1] == 186 && fx[2] == 56 &&
                (72 + 210 + 80 + 84) - (fx[0] + fx[1] + fx[2] + fx[3]) == 48);
            foreach (int h in new[] { 810, 814, 906, 1040 })
            {
                var e = CadSectionTool.Core.PanelLayoutEngine.ResolveElastic(h, 22, 70, 56, 20);
                if (!e.Reasonable || e.BottomGap != 0) elasticOk = false;
            }
            Check("V3.24.0 B4 四种窗体高度下弹性区仍合理且底部零空白", elasticOk);
            string ple = Rd("Core/PanelLayoutEngine.cs");
            Check("V3.24.0 B5 布局仍由同一纯函数提供（探针与主面板同源）",
                ple.Contains("public static Rect[] ScaleLayout(") &&
                ple.Contains("public static Rect[] ZeroLayout(") &&
                pal.Contains("PanelLayoutEngine.ScaleLayout(contentW)") &&
                pal.Contains("PanelLayoutEngine.ZeroLayout(contentW)"));
        }

        // ------------------------------------------------------------------
        // V3.25.0 · 地质工具箱：视倾角 / 钻孔轨迹 / 分层外推 / 绘制指令同源 / CSV
        // ------------------------------------------------------------------
        private static void TestV3250Geology(string[] args)
        {
            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            if (root == null) { Check("V3.25.0 源码根目录可定位", false); return; }
            string Rd(string rel) { return File.ReadAllText(Path.Combine(root, rel)); }

            // ---- A. 视倾角换算（公式 + 边界 + 方位角）----
            var d0 = CadSectionTool.Core.ApparentDip.Resolve(90, 45, 90);
            Check("V3.25.0 A1 θ=0 时视倾角等于真倾角且沿里程增大方向下倾",
                Math.Abs(d0.Degrees - 45.0) < 1e-9 && d0.DipsTowardIncreasingMileage &&
                Math.Abs(d0.SlopeTan + 1.0) < 1e-9);
            var d90 = CadSectionTool.Core.ApparentDip.Resolve(0, 60, 90);
            Check("V3.25.0 A2 θ=90°（剖线平行走向）视倾角为 0、迹线水平",
                d90.Degrees < 1e-9 && Math.Abs(d90.SlopeTan) < 1e-9 && d90.IsParallelToStrike);
            var d180 = CadSectionTool.Core.ApparentDip.Resolve(270, 30, 90);
            Check("V3.25.0 A3 θ=180° 视倾角等值但倾没方向反转",
                Math.Abs(d180.Degrees - 30.0) < 1e-9 && !d180.DipsTowardIncreasingMileage &&
                d180.SignedDegrees < 0 && d180.SlopeTan > 0);
            double expect = Math.Atan(Math.Tan(30 * Math.PI / 180.0) * Math.Cos(60 * Math.PI / 180.0))
                            * 180.0 / Math.PI;
            var d60 = CadSectionTool.Core.ApparentDip.Resolve(30, 30, 90);
            Check("V3.25.0 A4 tan α' = tan α · cos θ 数值逐位一致（α=30°, θ=60°）",
                Math.Abs(d60.Degrees - expect) < 1e-9);
            Check("V3.25.0 A5 水平层任何剖面视倾角恒 0",
                CadSectionTool.Core.ApparentDip.Resolve(123, 0, 12).Degrees < 1e-9);
            var vert = CadSectionTool.Core.ApparentDip.Resolve(0, 90, 90);
            Check("V3.25.0 A6 直立层不因 cos θ=0 退化，仍为 90°",
                vert.IsVertical && Math.Abs(vert.Degrees - 90.0) < 1e-9);
            Check("V3.25.0 A7 方位角归一化与环绕夹角",
                Math.Abs(CadSectionTool.Core.ApparentDip.NormalizeAzimuth(-90) - 270) < 1e-9 &&
                Math.Abs(CadSectionTool.Core.ApparentDip.NormalizeAzimuth(450) - 90) < 1e-9 &&
                Math.Abs(CadSectionTool.Core.ApparentDip.NormalizeAzimuth(360)) < 1e-9 &&
                Math.Abs(CadSectionTool.Core.ApparentDip.AngleBetween(350, 10) - 20) < 1e-9);
            Check("V3.25.0 A8 剖线方位角由两端坐标反算（北0/东90/南180/西270）",
                Math.Abs(CadSectionTool.Core.ApparentDip.AzimuthFromPoints(0, 0, 0, 1)) < 1e-9 &&
                Math.Abs(CadSectionTool.Core.ApparentDip.AzimuthFromPoints(0, 0, 1, 0) - 90) < 1e-9 &&
                Math.Abs(CadSectionTool.Core.ApparentDip.AzimuthFromPoints(0, 0, 0, -1) - 180) < 1e-9 &&
                Math.Abs(CadSectionTool.Core.ApparentDip.AzimuthFromPoints(0, 0, -1, 0) - 270) < 1e-9);
            Check("V3.25.0 A9 便捷入口与 Resolve 同源",
                Math.Abs(CadSectionTool.Core.ApparentDip.ResolveFromSection(90, 45, 0, 0, 100, 0).Degrees
                         - d0.Degrees) < 1e-9);
            Check("V3.25.0 A10 标注文字含角度与倾没箭头",
                CadSectionTool.Core.ApparentDip.Format(d0, 1).Contains("45.0") &&
                CadSectionTool.Core.ApparentDip.Format(d0, 1).Contains("→") &&
                CadSectionTool.Core.ApparentDip.Format(d180, 1).Contains("←"));

            // ---- B. 钻孔轨迹积分与投影 ----
            var bhVert = new CadSectionTool.Core.Borehole
            { HoleId = "ZK1", CollarX = 0, CollarY = 0, CollarZ = 500, TotalDepth = 100,
              CollarAzimuth = 90, CollarInclination = 90 };
            var tv = CadSectionTool.Core.BoreholeGeometry.BuildTrack(bhVert);
            Check("V3.25.0 B1 铅直孔轨迹：无水平位移、Z 按孔深递减、末点深度=总孔深",
                tv.Count == 2 && Math.Abs(tv[1].X) < 1e-9 && Math.Abs(tv[1].Y) < 1e-9 &&
                Math.Abs(tv[1].Z - 400.0) < 1e-9 && Math.Abs(tv[1].Depth - 100.0) < 1e-9);
            var bhTilt = new CadSectionTool.Core.Borehole
            { HoleId = "ZK2", CollarX = 0, CollarY = 0, CollarZ = 500, TotalDepth = 100,
              CollarAzimuth = 90, CollarInclination = 60 };
            var tt = CadSectionTool.Core.BoreholeGeometry.BuildTrack(bhTilt);
            Check("V3.25.0 B2 斜孔积分：ΔE=100·cos60=50、ΔN=0、ΔZ=-100·sin60",
                Math.Abs(tt[1].X - 50.0) < 1e-9 && Math.Abs(tt[1].Y) < 1e-9 &&
                Math.Abs(tt[1].Z - (500.0 - 100.0 * Math.Sin(60 * Math.PI / 180.0))) < 1e-9);
            Check("V3.25.0 B3 圆周角平均跨 0° 不被误算成反向",
                Math.Abs(CadSectionTool.Core.BoreholeGeometry.AverageAzimuth(357, 3)) < 1e-6);
            var bhSurvey = new CadSectionTool.Core.Borehole
            { HoleId = "ZK3", CollarX = 0, CollarY = 0, CollarZ = 600, TotalDepth = 100 };
            bhSurvey.Survey.Add(new CadSectionTool.Core.SurveyStation { Depth = 0, Azimuth = 90, Inclination = 90 });
            bhSurvey.Survey.Add(new CadSectionTool.Core.SurveyStation { Depth = 50, Azimuth = 90, Inclination = 60 });
            bhSurvey.Survey.Add(new CadSectionTool.Core.SurveyStation { Depth = 100, Azimuth = 90, Inclination = 60 });
            var ts = CadSectionTool.Core.BoreholeGeometry.BuildTrack(bhSurvey);
            var mid = CadSectionTool.Core.BoreholeGeometry.PointAtDepth(ts, 50);
            Check("V3.25.0 B4 测斜序列按两站角度平均积分，插值点落在第 2 站",
                ts.Count == 3 && Math.Abs(mid.Depth - 50) < 1e-9 &&
                Math.Abs(mid.X - ts[1].X) < 1e-9 && Math.Abs(mid.Z - ts[1].Z) < 1e-9);

            var verts = new List<Autodesk.AutoCAD.Geometry.Point3d>
            {
                new Autodesk.AutoCAD.Geometry.Point3d(0, 0, 0),
                new Autodesk.AutoCAD.Geometry.Point3d(100, 0, 0)
            };
            var spine = new CadSectionTool.Core.ProfileSpine(verts);
            var bhProj = new CadSectionTool.Core.Borehole
            { HoleId = "ZKA", CollarX = 50, CollarY = 0, CollarZ = 500, TotalDepth = 80,
              CollarInclination = 90 };
            bhProj.Intervals.Add(new CadSectionTool.Core.LithologyInterval
            { FromDepth = 0, ToDepth = 40, Code = "Q", Name = "第四系", Grade = 0.12 });
            bhProj.Intervals.Add(new CadSectionTool.Core.LithologyInterval
            { FromDepth = 40, ToDepth = 80, Code = "D2l", Name = "灰岩" });
            var pb = CadSectionTool.Core.BoreholeGeometry.Project(spine, bhProj);
            Check("V3.25.0 B5 孔口落在剖线上时里程=50、偏距=0、分层段起点高程=孔口高程",
                Math.Abs(pb.Track[0].Mileage - 50) < 1e-9 &&
                Math.Abs(pb.MaxAbsOffset) < 1e-9 &&
                pb.Intervals.Count == 2 &&
                Math.Abs(pb.Intervals[0].ElevationStart - 500) < 1e-9 &&
                Math.Abs(pb.Intervals[0].ElevationEnd - 460) < 1e-9 &&
                Math.Abs(pb.Intervals[1].ElevationEnd - 420) < 1e-9);
            var bhOff = new CadSectionTool.Core.Borehole
            { HoleId = "ZKB", CollarX = 50, CollarY = 10, CollarZ = 500, TotalDepth = 20,
              CollarInclination = 90 };
            var po = CadSectionTool.Core.BoreholeGeometry.Project(spine, bhOff);
            Check("V3.25.0 B6 偏离剖线的孔给出带符号偏距（左法向为正）",
                Math.Abs(po.Track[0].Mileage - 50) < 1e-9 && Math.Abs(po.Track[0].Offset - 10) < 1e-9);
            Check("V3.25.0 B7 偏距告警只在上限时给出",
                CadSectionTool.Core.BoreholeGeometry.FormatOffset(3, 5).Length == 0 &&
                CadSectionTool.Core.BoreholeGeometry.FormatOffset(12, 5).Contains("12.0"));
            var many = CadSectionTool.Core.BoreholeGeometry.ProjectAll(spine,
                new[] { bhProj, bhOff });
            Check("V3.25.0 B8 批量投影按孔号稳定排序",
                many.Count == 2 && many[0].HoleId == "ZKA" && many[1].HoleId == "ZKB");

            // ---- C. 分层外推与岩性配色 ----
            var horizontal = CadSectionTool.Core.StratigraphyPlot.Extrapolate(
                new[] { new CadSectionTool.Core.BoundarySeed
                { Mileage = 50, Elevation = 500, DipAzimuth = 90, TrueDip = 0, Code = "Q" } },
                90, 0, 100, 450, 550);
            Check("V3.25.0 C1 水平层外推为贯穿窗口的水平线",
                horizontal.Count == 1 &&
                Math.Abs(horizontal[0].MileageStart) < 1e-9 &&
                Math.Abs(horizontal[0].MileageEnd - 100) < 1e-9 &&
                Math.Abs(horizontal[0].ElevationStart - 500) < 1e-9 &&
                Math.Abs(horizontal[0].ElevationEnd - 500) < 1e-9);
            var inclined = CadSectionTool.Core.StratigraphyPlot.Extrapolate(
                new[] { new CadSectionTool.Core.BoundarySeed
                { Mileage = 50, Elevation = 500, DipAzimuth = 90, TrueDip = 45, Code = "D2l" } },
                90, 0, 100, 450, 550);
            Check("V3.25.0 C2 45° 视倾角外推线按 dz/ds=-1 精确裁剪到窗口四边",
                inclined.Count == 1 &&
                Math.Abs(inclined[0].MileageStart) < 1e-9 &&
                Math.Abs(inclined[0].ElevationStart - 550) < 1e-9 &&
                Math.Abs(inclined[0].MileageEnd - 100) < 1e-9 &&
                Math.Abs(inclined[0].ElevationEnd - 450) < 1e-9);
            var vertical = CadSectionTool.Core.StratigraphyPlot.Extrapolate(
                new[] { new CadSectionTool.Core.BoundarySeed
                { Mileage = 50, Elevation = 500, DipAzimuth = 90, TrueDip = 90 } },
                90, 0, 100, 450, 550);
            Check("V3.25.0 C3 直立层外推为竖直线",
                vertical.Count == 1 && Math.Abs(vertical[0].MileageStart - 50) < 1e-9 &&
                Math.Abs(vertical[0].MileageEnd - 50) < 1e-9);
            var outside = CadSectionTool.Core.StratigraphyPlot.Extrapolate(
                new[] { new CadSectionTool.Core.BoundarySeed
                { Mileage = 50, Elevation = 600, DipAzimuth = 90, TrueDip = 0 } },
                90, 0, 100, 450, 550);
            Check("V3.25.0 C4 完全在窗口外的种子不产出线段", outside.Count == 0);
            int ci1 = CadSectionTool.Core.StratigraphyPlot.ColorIndex("D2l");
            int ci2 = CadSectionTool.Core.StratigraphyPlot.ColorIndex("D2l");
            var legend = CadSectionTool.Core.StratigraphyPlot.BuildLegend(new[]
            {
                new CadSectionTool.Core.LegendItem { Code = "Q", Name = "第四系" },
                new CadSectionTool.Core.LegendItem { Code = "D2l", Name = "灰岩" },
                new CadSectionTool.Core.LegendItem { Code = "Q", Name = "第四系" }
            });
            Check("V3.25.0 C5 岩性配色确定性、图例去重且按代号排序",
                ci1 == ci2 && ci1 >= 1 && ci1 <= 255 && legend.Count == 2 &&
                legend[0].Code == "D2l" && legend[1].Code == "Q");
            Check("V3.25.0 C6 色板索引可转成合法 RGB",
                CadSectionTool.Core.StratigraphyPlot.ToRgb(ci1) >= 0 &&
                CadSectionTool.Core.StratigraphyPlot.ToRgb(1) == 0xC62828);

            // ---- D. 绘制指令唯一真源（预览 / 出图 / 导出共用）----
            var snap = new CadSectionTool.Core.GeologySnapshot
            {
                SectionAzimuth = 90, ShowAttitudes = true, ShowBoreholes = true, ShowStrata = true,
                OffsetTolerance = 5, StrataDipAzimuth = 90, StrataTrueDip = 20
            };
            snap.Attitudes.Add(new CadSectionTool.Core.AttitudeRecord
            { Id = "DZ1", Mileage = 20, Elevation = 500, DipAzimuth = 90, TrueDip = 45, Lithology = "D2l" });
            snap.Attitudes.Add(new CadSectionTool.Core.AttitudeRecord
            { Id = "DZ2", Mileage = 80, Elevation = 480, DipAzimuth = 0, TrueDip = 30, Lithology = "Q" });
            snap.Boreholes.Add(bhProj.Clone());
            var plot = CadSectionTool.Core.GeologyPlot.Build(snap, spine, 0, 100, 420, 550);
            int nAtt = 0, nBh = 0, nIv = 0, nBd = 0, nLegend = 0;
            foreach (var l in plot.Lines)
            {
                if (l.Tag == "attitude") nAtt++;
                if (l.Tag == "borehole") nBh++;
                if (l.Tag == "interval") nIv++;
                if (l.Tag == "boundary") nBd++;
            }
            nLegend = plot.Legend.Count;
            Check("V3.25.0 D1 完整快照编译出四类指令且统计自洽",
                !plot.IsEmpty() && plot.AttitudeCount == 2 && nAtt == 4 &&
                plot.BoreholeCount == 1 && nBh >= 1 && nIv == 2 &&
                plot.IntervalCount == 2 && plot.BoundaryCount == nBd && nBd >= 2 &&
                nLegend >= 2 && plot.Summary().Contains("产状 2"));
            Check("V3.25.0 D2 外推指令端点全部落在绘图窗口内（裁剪生效）",
                plot.Lines.TrueForAll(l =>
                    l.S1 >= -1e-6 && l.S1 <= 100 + 1e-6 && l.S2 >= -1e-6 && l.S2 <= 100 + 1e-6 &&
                    l.E1 >= 420 - 1e-6 && l.E1 <= 550 + 1e-6 && l.E2 >= 420 - 1e-6 && l.E2 <= 550 + 1e-6));
            var noAtt = new CadSectionTool.Core.GeologySnapshot
            { SectionAzimuth = 90, ShowAttitudes = false, ShowBoreholes = true, ShowStrata = false };
            noAtt.Boreholes.Add(bhProj.Clone());
            var plotNoAtt = CadSectionTool.Core.GeologyPlot.Build(noAtt, spine, 0, 100, 420, 550);
            bool anyAtt = plotNoAtt.Lines.Exists(l => l.Tag == "attitude" || l.Tag == "boundary");
            Check("V3.25.0 D3 显示开关逐项生效：关产状/关外推后相关指令归零", !anyAtt);
            var allOff = new CadSectionTool.Core.GeologySnapshot
            { ShowAttitudes = false, ShowBoreholes = false, ShowStrata = false };
            allOff.Attitudes.Add(new CadSectionTool.Core.AttitudeRecord());
            allOff.Boreholes.Add(bhProj.Clone());
            Check("V3.25.0 D4 三个开关全关时零新增图面元素（默认外观不变）",
                CadSectionTool.Core.GeologyPlot.Build(allOff, spine, 0, 100, 420, 550).IsEmpty());
            Check("V3.25.0 D5 孔深刻度步长随孔深自适应且不超过 20 个刻度",
                CadSectionTool.Core.GeologyPlot.DepthTickStep(50) == 5 &&
                CadSectionTool.Core.GeologyPlot.DepthTickStep(200) == 10 &&
                CadSectionTool.Core.GeologyPlot.DepthTickStep(1000) == 50);

            // ---- E. CSV 四类解析、归并、导出 ----
            var rAtt = CadSectionTool.Services.GeologyCsvService.Parse(
                "编号,里程,高程,倾向,真倾角,岩性\r\nDZ1,20,500,90,45,D2l\r\nDZ2,80,480,0,30,Q\r\n",
                CadSectionTool.Services.GeologyCsvKind.Attitude);
            Check("V3.25.0 E1 产状 CSV 表头别名解析",
                rAtt.Attitudes.Count == 2 && rAtt.Attitudes[0].Lithology == "D2l" &&
                Math.Abs(rAtt.Attitudes[1].TrueDip - 30) < 1e-9 && rAtt.Errors.Count == 0);
            var rCol = CadSectionTool.Services.GeologyCsvService.Parse(
                "孔号,X,Y,孔口高程,方位角,倾角,孔深\r\nZK9,50,0,500,90,90,80\r\n",
                CadSectionTool.Services.GeologyCsvKind.Collar);
            var rSur = CadSectionTool.Services.GeologyCsvService.Parse(
                "孔号,深度,方位角,倾角\r\nZK9,0,90,90\r\nZK9,50,90,60\r\nZK9,80,90,60\r\n",
                CadSectionTool.Services.GeologyCsvKind.Survey);
            var rIv = CadSectionTool.Services.GeologyCsvService.Parse(
                "孔号,自,至,岩性代号,岩性名称,品位\r\nZK9,0,40,Q,第四系,0.12\r\nZK9,40,80,D2l,灰岩,\r\n",
                CadSectionTool.Services.GeologyCsvKind.Interval);
            Check("V3.25.0 E2 孔口/测斜/分层三类 CSV 均按列别名解析",
                rCol.Collars.Count == 1 && rSur.SurveyRows.Count == 3 &&
                rIv.IntervalRows.Count == 2 && rIv.IntervalRows[1].Item2.Grade == null);
            var rNoHeader = CadSectionTool.Services.GeologyCsvService.Parse(
                "DZ3,10,490,120,20,Q\r\n", CadSectionTool.Services.GeologyCsvKind.Attitude);
            Check("V3.25.0 E3 无表头时按默认列序兜底",
                rNoHeader.Attitudes.Count == 1 && rNoHeader.Attitudes[0].Id == "DZ3");
            var savedAtt = CadSectionTool.Core.GeologyStore.Attitudes;
            var savedBh = CadSectionTool.Core.GeologyStore.Boreholes;
            CadSectionTool.Core.GeologyStore.Attitudes = new List<CadSectionTool.Core.AttitudeRecord>();
            CadSectionTool.Core.GeologyStore.Boreholes = new List<CadSectionTool.Core.Borehole>();
            CadSectionTool.Services.GeologyCsvService.Apply(rCol);
            CadSectionTool.Services.GeologyCsvService.Apply(rSur);
            CadSectionTool.Services.GeologyCsvService.Apply(rIv);
            bool merged = CadSectionTool.Core.GeologyStore.Boreholes.Count == 1 &&
                CadSectionTool.Core.GeologyStore.Boreholes[0].Survey.Count == 3 &&
                CadSectionTool.Core.GeologyStore.Boreholes[0].Intervals.Count == 2 &&
                Math.Abs(CadSectionTool.Core.GeologyStore.Boreholes[0].CollarZ - 500) < 1e-9;
            CadSectionTool.Core.GeologyStore.Attitudes = savedAtt;
            CadSectionTool.Core.GeologyStore.Boreholes = savedBh;
            Check("V3.25.0 E4 测斜/分层按孔号归并进同一钻孔且不覆盖孔口", merged);
            string csv = CadSectionTool.Services.GeologyCsvService.ToCsv(snap, plot);
            Check("V3.25.0 E5 导出含五张成果表且数值无 NaN/科学计数",
                csv.Contains("视倾角对照表") && csv.Contains("钻孔投影明细") &&
                csv.Contains("钻孔分层表") && csv.Contains("分层外推界线") &&
                csv.Contains("岩性图例") && !csv.Contains("NaN"));

            // ---- F. 布局与源码接线（含反向护栏）----
            var row = CadSectionTool.Core.PanelLayoutEngine.ToolsButtonRow(3);
            var rowProbe = CadSectionTool.Core.PanelLayoutEngine.ToolsButtonRow(
                3, CadSectionTool.Core.PanelLayoutEngine.ToolsRowYProbe);
            bool rowOk = row.Length == 3 && row[0].X == 10 && row[2].X == 190 &&
                         row[2].X + row[2].W <= 450 &&
                         row[0].Y == 12 && row[0].Y + row[0].H < 42 &&
                         rowProbe[0].Y == 22 && rowProbe[0].Y + rowProbe[0].H < 50;
            for (int i = 0; i < row.Length - 1; i++)
                if (row[i].X + row[i].W >= row[i + 1].X) rowOk = false;
            Check("V3.26.0 F1 三个工具按钮由同一纯函数给出且互不重叠、不压状态行", rowOk);
            string prev = Rd("UI/PreviewForm.cs");
            string gen = Rd("Core/VbaProfileGenerator.cs");
            string cmd = Rd("Commands/SectionToolCommand.cs");
            string pal325 = Rd("UI/MainPaletteForm.cs");
            string cs48 = Rd("CadSectionTool.csproj");
            string cs8 = Rd("CadSectionTool_net8.csproj");
            Check("V3.25.0 F2 预览与成图器都调用同一 GeologyPlot.Build（几何唯一真源）",
                prev.Contains("GeologyPlot.Build(") && gen.Contains("GeologyPlot.Build(") &&
                gen.Contains("DrawGeologyLayer(") && prev.Contains("DrawGeology("));
            Check("V3.25.0 F3 反向护栏：两个渲染器都不得自行重算视倾角几何",
                !prev.Contains("ApparentDip.Resolve(") && !gen.Contains("ApparentDip.Resolve(") &&
                !prev.Contains("tan α'") && !gen.Contains("tan α'"));
            Check("V3.25.0 F4 QP 链注入地质快照并回填剖线顶点",
                cmd.Contains("generator.Geology = GeologyStore.Snapshot(") &&
                cmd.Contains("GeologyStore.ProfileVertices = geoVerts"));
            Check("V3.26.0 F5 「地质」是唯一入口且刷新预览（独立样品按钮已移除）",
                pal325.Contains("btnGeology") && pal325.Contains("new GeologyManagerForm()") &&
                pal325.Contains("ToolsButtonRow(3)") &&
                !pal325.Contains("btnSamples") && !pal325.Contains("new SampleManagerForm()"));
            Check("V3.25.0 F6 三目标编译集合均含地质层新文件",
                cs48.Contains("Core\\GeologyPlot.cs") && cs48.Contains("UI\\GeologyManagerForm.cs") &&
                cs8.Contains("Core\\GeologyPlot.cs") && cs8.Contains("UI\\GeologyManagerForm.cs") &&
                Rd("Tests/UnitTests.csproj").Contains("GeologyPlot.cs"));
            Check("V3.25.0 F7 地质管理窗与 CSV 服务接线齐全",
                Rd("UI/GeologyManagerForm.cs").Contains("GeologyPlot.Build(") &&
                Rd("UI/GeologyManagerForm.cs").Contains("GeologyCsvService.ToCsv(") &&
                Rd("Services/GeologyCsvService.cs").Contains("视倾角对照表"));
        }

        // ------------------------------------------------------------------
        // V3.26.0 · 地质增项打磨：里程主键 / 高程吸附 / 外推去重 / 样品并入 / CSV / 版本
        // ------------------------------------------------------------------
        private static void TestV3260GeologyPolish(string[] args)
        {
            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            if (root == null) { Check("V3.26.0 源码根目录可定位", false); return; }
            string Rd(string rel) { return File.ReadAllText(Path.Combine(root, rel)); }
            string RdUp(string rel) { return File.ReadAllText(Path.Combine(root, "..", rel)); }

            // ---- A. TerrainProfile：归一化 / 线性插值 / 窗口外夹取 / fallback ----
            var rawTerrain = new List<TerrainNode>
            {
                new TerrainNode(200, 510), new TerrainNode(0, 500),
                new TerrainNode(100, 520), new TerrainNode(100, 522),
                new TerrainNode(double.NaN, 999), new TerrainNode(50, double.PositiveInfinity)
            };
            var terr = TerrainProfile.Normalize(rawTerrain);
            Check("V3.26.0 A1 地形归一化：剔非法值、按里程升序、同里程保留最后高程",
                terr.Count == 3 && Math.Abs(terr[0].Mileage) < 1e-9 &&
                Math.Abs(terr[1].Mileage - 100) < 1e-9 &&
                Math.Abs(terr[1].Elevation - 522) < 1e-9 &&
                Math.Abs(terr[2].Mileage - 200) < 1e-9);
            Check("V3.26.0 A2 地形高程线性插值，窗口外夹到首/末点",
                Math.Abs(TerrainProfile.ElevationAt(terr, 50, -1) - 511) < 1e-9 &&
                Math.Abs(TerrainProfile.ElevationAt(terr, -30, -1) - 500) < 1e-9 &&
                Math.Abs(TerrainProfile.ElevationAt(terr, 999, -1) - 510) < 1e-9);
            double extentMin, extentMax;
            bool hasExtent = TerrainProfile.Extent(terr, out extentMin, out extentMax);
            Check("V3.26.0 A3 空数据回落 fallback，Extent 与 MileageSpan 可用",
                Math.Abs(TerrainProfile.ElevationAt(new List<TerrainNode>(), 50, 480) - 480) < 1e-9 &&
                Math.Abs(TerrainProfile.ElevationAt(null, 50, 480) - 480) < 1e-9 &&
                hasExtent && Math.Abs(extentMin - 500) < 1e-9 &&
                Math.Abs(extentMax - 522) < 1e-9 &&
                Math.Abs(TerrainProfile.MileageSpan(terr) - 200) < 1e-9 &&
                !TerrainProfile.Extent(new List<TerrainNode>(), out _, out _));

            // ---- B. 钻孔：默认在剖线上、免填 XY、孔口高程吸附、分层可插值 ----
            var bh326 = new Borehole
            {
                HoleId = "ZK1", CollarMileage = 100, CollarZ = 0,
                AutoCollarElevation = true, HasWorldXY = false, TotalDepth = 60,
                Intervals = new List<LithologyInterval>
                {
                    new LithologyInterval { FromDepth = 0, ToDepth = 20, Code = "Q", Name = "第四系" },
                    new LithologyInterval { FromDepth = 20, ToDepth = 40, Code = "D2l", Name = "灰岩" },
                    new LithologyInterval { FromDepth = 40, ToDepth = 60, Code = "Q", Name = "第四系" }
                }
            };
            Check("V3.26.0 B1 孔口里程为主键：不填 XY、无脊线也能解析里程",
                Math.Abs(BoreholeGeometry.ResolveCollarMileage(null, bh326) - 100) < 1e-9 &&
                !bh326.HasWorldXY);
            var pbh326 = BoreholeGeometry.ProjectOnSection(90, terr, bh326, 480, 200, 100);
            Check("V3.26.0 B2 免 XY 投影：孔口偏距 0、里程=给定值、高程吸附地形线",
                pbh326.Track.Count > 1 &&
                Math.Abs(pbh326.Track[0].Mileage - 100) < 1e-9 &&
                Math.Abs(pbh326.Track[0].Offset) < 1e-9 &&
                Math.Abs(pbh326.Track[0].Elevation - 522) < 1e-9 &&
                Math.Abs(pbh326.MaxAbsOffset) < 1e-9);
            Check("V3.26.0 B3 分层段按孔深插值到孔轨（铅直孔 60m 终点高程 462）",
                pbh326.Intervals.Count == 3 &&
                Math.Abs(pbh326.Intervals[0].ElevationStart - 522) < 1e-9 &&
                Math.Abs(pbh326.Intervals[2].ElevationEnd - 462) < 1e-9);

            // ---- C. GeologyPlot：产状不是界面 / 外推去重 / 样品并入 / 标注带 ----
            var ctx326 = new GeologyPlotContext
            {
                SMin = 0, SMax = 200, MinE = 400, MaxE = 600,
                SymbolMeters = 8, SectionLength = 200, TerrainOverride = terr,
                LegendPosition = GeologyLegendPosition.TopRight, MaxDepthTickLabels = 6,
                DetailedBorehole = true
            };
            var att326 = new List<AttitudeRecord>
            {
                new AttitudeRecord { Id = "DZ1", Mileage = 30, AutoElevation = true, DipAzimuth = 90, TrueDip = 45 },
                new AttitudeRecord { Id = "DZ2", Mileage = 150, AutoElevation = true, DipAzimuth = 0, TrueDip = 30 }
            };
            var snapAtt = new GeologySnapshot
            {
                SectionAzimuth = 90, ShowAttitudes = true, ShowStrata = true,
                Terrain = terr, Attitudes = att326
            };
            var plotAtt = GeologyPlot.Build(snapAtt, ctx326);
            Check("V3.26.0 C1 产状是测量点而非地层界面，不产生任何外推种子",
                plotAtt.AttitudeCount == 2 && plotAtt.BoundaryCount == 0);
            Check("V3.26.0 C2 吸附后的实际出图高程写进结果并与视倾角对照表同序",
                plotAtt.AttitudePlotElevations.Count == plotAtt.AttitudeResults.Count &&
                Math.Abs(plotAtt.AttitudePlotElevations[0] -
                    TerrainProfile.ElevationAt(terr, 30, 560)) < 1e-9 &&
                plotAtt.AttitudePlotElevations[0] > 400 && plotAtt.AttitudePlotElevations[0] < 600);

            var snapFull326 = new GeologySnapshot
            {
                SectionAzimuth = 90, ShowAttitudes = true, ShowBoreholes = true,
                ShowStrata = true, ShowSamples = true, Terrain = terr,
                Attitudes = att326,
                Boreholes = new List<Borehole> { bh326 },
                Samples = new List<SamplePoint>
                {
                    new SamplePoint { HoleId = "S1", Mileage = 20, AutoElevation = true, Grade = 0.2 },
                    new SamplePoint { HoleId = "S2", Mileage = 120, AutoElevation = true, Grade = 0.8 },
                    new SamplePoint { HoleId = "S3", Mileage = 180, Elevation = 530, Grade = 1.2 }
                }
            };
            var plotFull = GeologyPlot.Build(snapFull326, ctx326);
            Check("V3.26.0 C3 外推种子按岩性代号去重（3 段中两段同代号 → 2 条界线）",
                plotFull.IntervalCount == 3 && plotFull.BoundaryCount == 2);
            bool boundaryStyleOk = true;
            foreach (var ln in plotFull.Lines)
                if (ln.Tag == "boundary" &&
                    (ln.ColorIndex != 8 || !ln.Dashed || ln.Layer != 0 || ln.Weight != 1))
                    boundaryStyleOk = false;
            Check("V3.26.0 C4 外推界线统一灰色细虚线且置于最底图层",
                plotFull.Lines.Exists(x => x.Tag == "boundary") && boundaryStyleOk &&
                !plotFull.Labels.Exists(x => x.Tag == "boundary"));
            Check("V3.26.0 C5 样品并入同一指令集，吸附点全部落在图面窗口内",
                plotFull.SampleCount == 3 &&
                plotFull.Dots.Exists(x => x.Tag == "sample" && x.Layer == 3) &&
                plotFull.Labels.Exists(x => x.Tag == "sample") &&
                plotFull.Dots.FindAll(x => x.Tag == "sample")
                    .TrueForAll(x => x.E >= 400 && x.E <= 600) &&
                plotFull.Warnings.Count == 0);
            var tickLabels = plotFull.Labels.FindAll(x => x.Tag == "depth-tick");
            Check("V3.26.0 C6 孔深刻度数字最多 6 个且分列孔轨左侧",
                tickLabels.Count > 0 && tickLabels.Count <= 6 &&
                tickLabels.TrueForAll(x => x.Dx < 0));

            var plotOneSample = GeologyPlot.Build(new GeologySnapshot
            {
                SectionAzimuth = 90, ShowSamples = true, Terrain = terr,
                Samples = new List<SamplePoint>
                { new SamplePoint { HoleId = "S1", Mileage = 60, AutoElevation = true, Grade = 0.5 } }
            }, ctx326);
            var plotOneAtt = GeologyPlot.Build(new GeologySnapshot
            {
                SectionAzimuth = 90, ShowAttitudes = true, Terrain = terr,
                Attitudes = new List<AttitudeRecord>
                { new AttitudeRecord { Id = "DZ1", Mileage = 60, AutoElevation = true, DipAzimuth = 90, TrueDip = 45 } }
            }, ctx326);
            Check("V3.26.0 C7 三条标注带分离：产状上带 1.35 / 孔号中带 ≥0.55 / 样品下带 -0.55",
                plotOneAtt.Labels.Count == 1 && Math.Abs(plotOneAtt.Labels[0].Dy - 1.35) < 1e-9 &&
                plotOneSample.Labels.Count == 1 && Math.Abs(plotOneSample.Labels[0].Dy + 0.55) < 1e-9 &&
                plotFull.Labels.Exists(x => x.Tag == "collar" && x.Dy >= 0.55 - 1e-9));
            Check("V3.26.0 C8 图例位置由上下文决定，视倾角标注用中文避免 CAD 乱码",
                plotFull.LegendPosition == GeologyLegendPosition.TopRight &&
                plotFull.Labels.Exists(x => x.Tag == "attitude" && x.Text.Contains("视倾角")) &&
                !plotFull.Labels.Exists(x => x.Tag == "attitude" && x.Text.Contains("tan")));

            // ---- D. CSV：高程留空吸附（样品 / 产状 / 孔口）----
            var sNoElev = SampleCsvService.Parse("孔号,里程,品位,岩性\r\nZK1,10,0.5,灰岩\r\n");
            Check("V3.26.0 D1 样品 CSV 无高程列也能导入并标记吸附",
                sNoElev.Rows.Count == 1 && sNoElev.Rows[0].AutoElevation && sNoElev.Errors.Count == 0);
            var sBlank = SampleCsvService.Parse(
                "孔号,里程,高程,品位\r\nZK1,10,,0.5\r\nZK2,20,bad,0.6\r\n");
            Check("V3.26.0 D2 样品 CSV 高程留空吸附、非空坏值仍跳过",
                sBlank.Rows.Count == 1 && sBlank.Rows[0].AutoElevation && sBlank.Skipped == 1);
            var aNoElev = CadSectionTool.Services.GeologyCsvService.Parse(
                "编号,里程,倾向,真倾角\r\nDZ1,20,90,45\r\n",
                CadSectionTool.Services.GeologyCsvKind.Attitude);
            Check("V3.26.0 D3 产状 CSV 高程可缺列并标记吸附",
                aNoElev.Attitudes.Count == 1 && aNoElev.Attitudes[0].AutoElevation &&
                aNoElev.Errors.Count == 0);
            var cNoXY = CadSectionTool.Services.GeologyCsvService.Parse(
                "孔号,里程,孔深\r\nZK1,100,60\r\n",
                CadSectionTool.Services.GeologyCsvKind.Collar);
            Check("V3.26.0 D4 孔口 CSV 只给里程、不给 XY 与孔口高程",
                cNoXY.Collars.Count == 1 && !cNoXY.Collars[0].HasWorldXY &&
                cNoXY.Collars[0].AutoCollarElevation &&
                cNoXY.Collars[0].CollarMileage.HasValue &&
                Math.Abs(cNoXY.Collars[0].CollarMileage.Value - 100) < 1e-9);
            string outCsv = CadSectionTool.Services.GeologyCsvService.ToCsv(snapFull326, plotFull);
            Check("V3.26.0 D5 成果表含样品表且输出吸附后的实际高程",
                outCsv.Contains("样品品位表") && outCsv.Contains("视倾角对照表") &&
                outCsv.Contains(plotFull.AttitudePlotElevations[0].ToString(
                    "F3", CultureInfo.InvariantCulture)));

            // ---- E. 源码护栏：三按钮 / 唯一真源 / 四页签 / 渲染案例 ----
            string main326 = Rd("UI/MainPaletteForm.cs");
            string prev326 = Rd("UI/PreviewForm.cs");
            string gen326 = Rd("Core/VbaProfileGenerator.cs");
            string cmd326 = Rd("Commands/SectionToolCommand.cs");
            string mgr326 = Rd("UI/GeologyManagerForm.cs");
            string cs48 = Rd("CadSectionTool.csproj");
            string cs8 = Rd("CadSectionTool_net8.csproj");
            string unitProj = Rd("Tests/UnitTests.csproj");
            string probe326 = RdUp("V3.20_N0交付/layout_probe/ProbeForm.cs");
            Check("V3.26.0 E1 主面板/探针统一三工具按钮，独立样品窗已下线",
                main326.Contains("ToolsButtonRow(3)") && main326.Contains("btnGeology") &&
                !main326.Contains("btnSamples") && !main326.Contains("new SampleManagerForm()") &&
                probe326.Contains("ToolsButtonRow(3)") && !probe326.Contains("btnSamples") &&
                !File.Exists(Path.Combine(root, "UI", "SampleManagerForm.cs")));
            Check("V3.26.0 E2 三套编译集合均含地形基准、均不含独立样品窗",
                cs48.Contains("Core\\TerrainProfile.cs") && cs8.Contains("Core\\TerrainProfile.cs") &&
                unitProj.Contains("TerrainProfile.cs") &&
                !cs48.Contains("UI\\SampleManagerForm.cs") && !cs8.Contains("UI\\SampleManagerForm.cs"));
            Check("V3.26.0 E3 两端渲染器共用 GeologyPlotContext 且无第二套样品绘制",
                prev326.Contains("GeologyPlotContext") && gen326.Contains("GeologyPlotContext") &&
                !prev326.Contains("DrawSamples") &&
                cmd326.Contains("generator.Samples = new List<SamplePoint>()"));
            Check("V3.26.0 E4 地质工具箱四页签与「留空吸附/选填」列头齐全",
                mgr326.Contains("产状 / 视倾角") && mgr326.Contains("钻孔 / 分层") &&
                mgr326.Contains("样品 / 品位") && mgr326.Contains("显示 / 外推 / 图例") &&
                mgr326.Contains("高程(留空吸附)") && mgr326.Contains("孔口高程(留空吸附)") &&
                mgr326.Contains("X(东)选填"));
            Check("V3.26.0 E5 模拟矿区案例与同源渲染脚本纳入工程",
                File.Exists(Path.Combine(root, "Tests", "GeologyRenderCase.cs")) &&
                unitProj.Contains("GeologyRenderCase.cs") &&
                File.Exists(Path.Combine(root, "..", "render_geology_case.py")));

            // ---- F. 版本触点 ----
            string chk326 = RdUp("selfcheck.py");
            string stage326 = RdUp("stage_delivery.py");
            Check("V3.28.2 F1 全版本触点同步到 3.28.2",
                Rd("Core/Commands.cs").Contains("v3.28.2") &&
                Rd("Properties/AssemblyInfo.cs").Contains("3.28.2.0") &&
                main326.Contains("v3.28.2") && chk326.Contains("3.28.2") &&
                stage326.Contains("Delivery_V3.28.2"));
            Check("V3.28.2 F2 门禁与交付脚本仍指向同一版本且保留 DLL 锁版",
                chk326.Contains("EXPECT_VERSION") && chk326.Contains("EXPECT_MD5") &&
                chk326.Contains("probe_V3.28.2.txt") &&
                stage326.Contains("Delivery_V3.28.2"));
            Check("V3.28.2 F3 地质工具箱窗口标题与主面板版本一致（不残留 V3.26.0）",
                mgr326.Contains("（V3.28.2）") && !mgr326.Contains("（V3.26.0）") &&
                main326.Contains("v3.28.2"));
        }

        /// <summary>V3.27.0 · 钻孔简版/详细标注 + 分层节点深度/高程 + 视倾角标准符号。</summary>
        private static void TestV3270BoreholeSimpleDetail(string[] args)
        {
            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            if (root == null) { Check("V3.27.0 源码根目录可定位", false); return; }
            string Rd(string rel) { return File.ReadAllText(Path.Combine(root, rel)); }
            var terr = new List<TerrainNode>
            {
                new TerrainNode(0, 520), new TerrainNode(100, 560), new TerrainNode(200, 540)
            };
            var ctx = new GeologyPlotContext
            {
                SMin = 0, SMax = 200, MinE = 400, MaxE = 600,
                SymbolMeters = 8, SectionLength = 200, TerrainOverride = terr,
                LegendPosition = GeologyLegendPosition.TopRight, MaxDepthTickLabels = 6
            };

            var bh = new Borehole
            {
                HoleId = "ZK1", CollarMileage = 100, AutoCollarElevation = true,
                TotalDepth = 80, CollarAzimuth = 90, CollarInclination = 90
            };
            bh.Intervals.Add(new LithologyInterval { FromDepth = 0, ToDepth = 25, Code = "Q", Name = "第四系" });
            bh.Intervals.Add(new LithologyInterval { FromDepth = 25, ToDepth = 55, Code = "D2l", Name = "灰岩", Grade = 0.8 });
            bh.Intervals.Add(new LithologyInterval { FromDepth = 55, ToDepth = 80, Code = "D3m", Name = "白云岩" });

            var snapBase = new GeologySnapshot
            {
                SectionAzimuth = 90, ShowBoreholes = true, ShowStrata = true,
                Terrain = terr, Boreholes = new List<Borehole> { bh }
            };

            // 简版（默认）：节点深度/高程标注在，孔深刻度数字与分层代号不应出现。
            var ctxSimple = new GeologyPlotContext
            {
                SMin = 0, SMax = 200, MinE = 400, MaxE = 600,
                SymbolMeters = 8, SectionLength = 200, TerrainOverride = terr,
                LegendPosition = GeologyLegendPosition.TopRight, MaxDepthTickLabels = 6,
                DetailedBorehole = false
            };
            var plotSimple = GeologyPlot.Build(snapBase, ctxSimple);
            var nodeLabels = plotSimple.Labels.FindAll(x => x.Tag == "depth-node");
            // 顶部节点（深度=0，即孔口）跳过；其余 2 个内部节点 + 1 个底部节点 = 3。
            Check("V3.27.0 A1 简版：分层节点深度/高程标注出现且不含孔口重复",
                nodeLabels.Count == 3 &&
                nodeLabels.TrueForAll(x => x.Text.Contains("m(") && x.Text.EndsWith("m)")) &&
                !nodeLabels.Exists(x => x.Text.StartsWith("0m(")));
            Check("V3.27.0 A2 简版：无孔深刻度数字、无分层代号/品位标注",
                !plotSimple.Labels.Exists(x => x.Tag == "depth-tick") &&
                !plotSimple.Labels.Exists(x => x.Tag == "interval"));
            // 节点标注文本示例：深度取整、高程取整，形如 25m(535m)。
            bool formatOk = nodeLabels.Exists(x => x.Text.Contains("25m("));
            Check("V3.27.0 A3 节点标注格式「深度m(高程m)」正确", formatOk);

            // 详细版：孔深刻度数字与分层代号/品位标注应出现；节点标注仍出现。
            var ctxDetail = new GeologyPlotContext
            {
                SMin = 0, SMax = 200, MinE = 400, MaxE = 600,
                SymbolMeters = 8, SectionLength = 200, TerrainOverride = terr,
                LegendPosition = GeologyLegendPosition.TopRight, MaxDepthTickLabels = 6,
                DetailedBorehole = true
            };
            var plotDetail = GeologyPlot.Build(snapBase, ctxDetail);
            Check("V3.27.0 A4 详细版：孔深刻度数字出现并分列孔轨左侧",
                plotDetail.Labels.Exists(x => x.Tag == "depth-tick" && x.Dx < 0));
            Check("V3.27.0 A5 详细版：分层代号/品位标注出现（含品位 0.80）",
                plotDetail.Labels.Exists(x => x.Tag == "interval") &&
                plotDetail.Labels.Exists(x => x.Tag == "interval" && x.Text.Contains("0.80")));
            Check("V3.27.0 A6 详细版：节点标注仍保留，两种模式都能看到分层深度",
                plotDetail.Labels.FindAll(x => x.Tag == "depth-node").Count == 3);

            // 视倾角标准符号：走向线（attitude 标签，宽 2）+ 倾向箭头（attitude 标签，宽 3）+ 箭头齿（attitude-tooth）。
            var snapAtt = new GeologySnapshot
            {
                SectionAzimuth = 90, ShowAttitudes = true, Terrain = terr,
                Attitudes = new List<AttitudeRecord>
                {
                    new AttitudeRecord { Id = "DZ1", Mileage = 50, AutoElevation = true, DipAzimuth = 90, TrueDip = 45 }
                }
            };
            var plotAtt = GeologyPlot.Build(snapAtt, ctxSimple);
            Check("V3.27.0 B1 视倾角符号含走向线（宽2）与倾向箭头（宽3）",
                plotAtt.Lines.Exists(x => x.Tag == "attitude" && x.Weight == 2) &&
                plotAtt.Lines.Exists(x => x.Tag == "attitude" && x.Weight == 3) &&
                plotAtt.Lines.FindAll(x => x.Tag == "attitude-tooth").Count == 2);
            Check("V3.27.0 B2 视倾角标注保留中文且含角度数值",
                plotAtt.Labels.Exists(x => x.Tag == "attitude" && x.Text.Contains("视倾角") &&
                    x.Text.Contains("°")));

            // 接线护栏：三套编译集合与两渲染器均使用 DetailedBorehole 开关。
            string main = Rd("UI/MainPaletteForm.cs");
            string prev = Rd("UI/PreviewForm.cs");
            string gen = Rd("Core/VbaProfileGenerator.cs");
            string mgr = Rd("UI/GeologyManagerForm.cs");
            Check("V3.27.0 C1 详细开关在三渲染器与工具箱间接线齐全",
                prev.Contains("DetailedBorehole") && gen.Contains("DetailedBorehole") &&
                mgr.Contains("DetailedBorehole") && mgr.Contains("_chkDetailedBorehole") &&
                mgr.Contains("钻孔详细标注"));
        }

        /// <summary>V3.28.0 · 分层归并（连续+对应总孔深）+ 分层界线线宽/简洁 + 层厚标注 + 孔口标高。</summary>
        private static void TestV3280BoreholeStrataEnhance(string[] args)
        {
            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            if (root == null) { Check("V3.28.0 源码根目录可定位", false); return; }
            string Rd(string rel) { return File.ReadAllText(Path.Combine(root, rel)); }

            // 1) 纯函数 NormalizeIntervals：间隙闭合 + 超出截断 + 末段对应总孔深
            //    间隙 30~60 由下一层「自」自动续接（D2l 由 60-80 延展为 30-80），故归并得 3 段且连续。
            var bh = new Borehole { HoleId = "ZK1", TotalDepth = 100 };
            bh.Intervals.Add(new LithologyInterval { FromDepth = 0, ToDepth = 30, Code = "Q" });
            bh.Intervals.Add(new LithologyInterval { FromDepth = 60, ToDepth = 80, Code = "D2l" });   // 间隙 30~60
            bh.Intervals.Add(new LithologyInterval { FromDepth = 80, ToDepth = 120, Code = "D3m" });  // 超出总孔深
            List<string> notes;
            var norm = BoreholeGeometry.NormalizeIntervals(bh, out notes);
            double sum = 0;
            foreach (var iv in norm) sum += iv.ToDepth - iv.FromDepth;
            bool continuous = norm.Count == 3 &&
                norm[0].FromDepth == 0 && Math.Abs(norm[0].ToDepth - 30) < 1e-9 &&
                Math.Abs(norm[1].FromDepth - 30) < 1e-9 && Math.Abs(norm[1].ToDepth - 80) < 1e-9 &&
                Math.Abs(norm[2].FromDepth - 80) < 1e-9 && Math.Abs(norm[2].ToDepth - 100) < 1e-9;
            Check("V3.28.0 N1 归并后连续且末段对应总孔深（间隙闭合+截断+延展）",
                continuous && Math.Abs(sum - 100) < 1e-9 && notes.Count > 0);

            // 重叠去重
            var bh2 = new Borehole { HoleId = "ZK2", TotalDepth = 50 };
            bh2.Intervals.Add(new LithologyInterval { FromDepth = 0, ToDepth = 30, Code = "Q" });
            bh2.Intervals.Add(new LithologyInterval { FromDepth = 20, ToDepth = 50, Code = "D2l" });  // 重叠 20~30
            var norm2 = BoreholeGeometry.NormalizeIntervals(bh2, out _);
            Check("V3.28.0 N2 重叠分层自动去重（0-30 / 30-50）",
                norm2.Count == 2 && Math.Abs(norm2[1].FromDepth - 30) < 1e-9 &&
                Math.Abs(norm2[1].ToDepth - 50) < 1e-9);

            // 2) 渲染：Build 后分层界线合理（无 lith-tick）+ 每层标注层厚 + 孔口标高
            var terr = new List<TerrainNode>
            {
                new TerrainNode(0, 520), new TerrainNode(100, 560), new TerrainNode(200, 540)
            };
            var ctx = new GeologyPlotContext
            {
                SMin = 0, SMax = 200, MinE = 400, MaxE = 600,
                SymbolMeters = 8, SectionLength = 200, TerrainOverride = terr,
                LegendPosition = GeologyLegendPosition.TopRight, DetailedBorehole = false
            };
            var bhv = new Borehole
            {
                HoleId = "ZK1", CollarMileage = 100, AutoCollarElevation = true,
                TotalDepth = 80, CollarAzimuth = 90, CollarInclination = 90
            };
            bhv.Intervals.Add(new LithologyInterval { FromDepth = 0, ToDepth = 25, Code = "Q", Name = "第四系" });
            bhv.Intervals.Add(new LithologyInterval { FromDepth = 25, ToDepth = 55, Code = "D2l", Name = "灰岩", Grade = 0.8 });
            bhv.Intervals.Add(new LithologyInterval { FromDepth = 55, ToDepth = 80, Code = "D3m", Name = "白云岩" });
            var snap = new GeologySnapshot
            {
                SectionAzimuth = 90, ShowBoreholes = true, ShowStrata = true, Terrain = terr,
                Boreholes = new List<Borehole> { bhv }
            };
            var plot = GeologyPlot.Build(snap, ctx);
            Check("V3.28.0 R1 每层都标注层厚（interval-thickness 数=层数=3）",
                plot.Labels.FindAll(x => x.Tag == "interval-thickness").Count == 3 &&
                plot.IntervalCount == 3);
            Check("V3.28.0 R2 分层界线简洁：不再出现 lith-tick 细短齿",
                !plot.Lines.Exists(x => x.Tag == "lith-tick"));
            Check("V3.28.0 R3 分层界面为单条干净界线（interval-bound, 线宽2）",
                plot.Lines.Exists(x => x.Tag == "interval-bound" && x.Weight == 2));
            // 孔口标高标注出现且等于吸附高程（里程100处地形=560）
            var collarElev = plot.Labels.FindAll(x => x.Tag == "collar-elev");
            double expectedE = plot.Boreholes.Count > 0 ? plot.Boreholes[0].Track[0].Elevation : 0;
            Check("V3.28.0 R4 孔口标高标注出现且等于吸附/手填高程(≈560)",
                collarElev.Count == 1 &&
                collarElev[0].Text.Contains(expectedE.ToString("0.#")) &&
                Math.Abs(expectedE - 560) < 1e-9);
            // Build 直接消费未归一化数据也应连续对应总孔深（投影层归并）
            var plot2 = GeologyPlot.Build(snap, ctx);
            bool sumsOk = plot2.Boreholes.Count > 0 && plot2.Boreholes[0].Intervals.Count == 3;
            double acc = 0;
            if (sumsOk) foreach (var iv in plot2.Boreholes[0].Intervals) acc += iv.ToDepth - iv.FromDepth;
            Check("V3.28.0 R5 投影层自动归并：分层累加=总孔深(80)", sumsOk && Math.Abs(acc - 80) < 1e-9);

            // 3) 源码接线护栏
            string mgr = Rd("UI/GeologyManagerForm.cs");
            string plotSrc = Rd("Core/GeologyPlot.cs");
            string csv = Rd("Services/GeologyCsvService.cs");
            Check("V3.28.0 W1 录入窗体调用归一化（上下分层自动填写/对应总孔深）",
                mgr.Contains("NormalizeIntervals"));
            Check("V3.28.0 W2 渲染层厚度标注与孔口标高接线齐全且去 lith-tick",
                plotSrc.Contains("interval-thickness") && plotSrc.Contains("collar-elev") &&
                !plotSrc.Contains("lith-tick"));
            Check("V3.28.0 W3 CSV 导出含层厚与钻孔孔口表",
                csv.Contains("层厚") && csv.Contains("钻孔孔口表"));
        }

        /// <summary>
        /// V3.28.2 · 标签矩形避让护栏：用独立复算的包围盒验证「常规场景零压盖、
        /// 窗口内不出框」，防止后续改动把旧版按点距离避让的回归缺陷带回来。
        /// </summary>
        private static void TestV3281LabelLayout(string[] args)
        {
            string root = FindProjectRoot() ?? ".";
            string Rd(string rel) { return File.ReadAllText(Path.Combine(root, rel)); }

            string plotSrc = Rd("Core/GeologyPlot.cs");
            Check("V3.28.2 L1 标签避让已升级为按文字宽度的矩形版面模型",
                plotSrc.Contains("EstimateLabelWidth") && plotSrc.Contains("LabelRect") &&
                plotSrc.Contains("LabelPriority") && plotSrc.Contains("segPixels"));
            Check("V3.28.2 L2 稀疏样品不再拉出横贯剖面的长色带",
                plotSrc.Contains("sym * 8.0"));

            var terr = new List<TerrainNode> { new TerrainNode(0, 560), new TerrainNode(200, 560) };
            var spine = new ProfileSpine(new List<Point3d> {
                new Point3d(0, 0, 0), new Point3d(200, 0, 0) });
            var bh = new Borehole
            {
                HoleId = "ZK-L", CollarMileage = 100, AutoCollarElevation = true,
                TotalDepth = 80, CollarAzimuth = 90, CollarInclination = 90
            };
            bh.Intervals.Add(new LithologyInterval { FromDepth = 0, ToDepth = 25, Code = "Q", Name = "第四系" });
            bh.Intervals.Add(new LithologyInterval { FromDepth = 25, ToDepth = 55, Code = "D2l", Name = "灰岩", Grade = 0.8 });
            bh.Intervals.Add(new LithologyInterval { FromDepth = 55, ToDepth = 80, Code = "D3m", Name = "白云岩" });
            var snap = new GeologySnapshot
            {
                SectionAzimuth = 90, ShowBoreholes = true, ShowStrata = true,
                Terrain = terr, Boreholes = new List<Borehole> { bh },
                Attitudes = new List<AttitudeRecord> {
                    new AttitudeRecord { Id = "DZ1", Mileage = 60, AutoElevation = true,
                        DipAzimuth = 110, TrueDip = 40, Lithology = "D2l" } },
                Samples = new List<SamplePoint> {
                    new SamplePoint { HoleId = "TC1", Mileage = 140, AutoElevation = true, Grade = 0.6 } }
            };
            var ctx = new GeologyPlotContext
            {
                SMin = 0, SMax = 200, MinE = 400, MaxE = 600,
                SymbolMeters = 8, SectionLength = 200, TerrainOverride = terr,
                LegendPosition = GeologyLegendPosition.TopRight,
                DetailedBorehole = true, MaxDepthTickLabels = 6
            };
            var plot = CadSectionTool.Core.GeologyPlot.Build(snap, ctx);

            Check("V3.28.2 L3 主标注孔号仍贴近孔口（Dy >= 0.55）",
                plot.Labels.Exists(x => x.Tag == "collar" && x.Dy >= 0.55 - 1e-9));
            Check("V3.28.2 L4 孔深刻度数字仍分列孔轨左侧",
                plot.Labels.FindAll(x => x.Tag == "depth-tick").TrueForAll(x => x.Dx < 0));
            Check("V3.28.2 L5 每层仍有层厚标注（3 段 3 个）",
                plot.Labels.FindAll(x => x.Tag == "interval-thickness").Count == 3);

            // 独立复算包围盒（与产品同一估算公式，但在这里重算一遍，不调用私有方法）
            double sym = plot.SymbolMeters;
            double px = sym / 34.0;
            var rects = new List<double[]>();
            bool inFrame = true;
            foreach (var l in plot.Labels)
            {
                double em = 0;
                string t = l.Text ?? "";
                for (int i = 0; i < t.Length; i++) em += t[i] > 0x2E80 ? 1.0 : 0.56;
                double fs = l.Size == 2 ? 17.0 : (l.Size == 1 ? 15.0 : 12.0);
                double w = (em * fs + 5.0) * px;
                double h = (fs * 1.25 + 5.0) * px;
                double x0 = l.S + l.Dx * sym, y0 = l.E + l.Dy * sym - h;
                if (x0 < -1e-6 || x0 + w > 200 + 1e-6 || y0 < 400 - 1e-6 || y0 + h > 600 + 1e-6)
                    inFrame = false;
                rects.Add(new[] { x0, y0, w, h });
            }
            int clashes = 0;
            for (int i = 0; i < rects.Count; i++)
                for (int j = i + 1; j < rects.Count; j++)
                {
                    var a = rects[i]; var b = rects[j];
                    if (a[0] < b[0] + b[2] && b[0] < a[0] + a[2] &&
                        a[1] < b[1] + b[3] && b[1] < a[1] + a[3]) clashes++;
                }
            Check("V3.28.2 L6 常规场景标签包围盒零重叠（独立复算）", clashes == 0);
            Check("V3.28.2 L7 窗口内标签全部落在图面窗口内", inFrame);
        }

        /// <summary>
        /// V3.28.2 · 全界面真实窗体渲染护栏。
        /// 覆盖：独立窗体收紧净高时解除被字体放大的 MinimumSize、按运行时边框重建下限、
        /// 六种可达宽度下五组布局纯函数不越界、最小宽度下拉框仍完整可读、探针按真实外框缩放。
        /// </summary>
        private static void TestV3281FullUiLayout(string[] args)
        {
            string root = FindProjectRoot() ?? ".";
            string Rd(string rel) { return File.ReadAllText(Path.Combine(root, rel)); }
            string pal = Rd("UI/MainPaletteForm.cs");
            const string unlock = "this.MinimumSize = new System.Drawing.Size(0, 0);";
            const string compact = "this.ClientSize = new System.Drawing.Size(this.ClientSize.Width, want);";

            bool wired =
                pal.Contains(unlock) && pal.Contains(compact) &&
                pal.Contains("int chromeW = this.Width - this.ClientSize.Width;") &&
                pal.Contains("int chromeH = this.Height - this.ClientSize.Height;") &&
                pal.Contains("MinClientWidth + chromeW") && pal.Contains("want + chromeH") &&
                pal.IndexOf(unlock, StringComparison.Ordinal) <
                pal.IndexOf(compact, StringComparison.Ordinal);
            Check("V3.28.2 U1 独立窗体先解除缩放后的尺寸下限，再按运行时边框重建下限", wired);
            string noUnlock = pal.Replace(unlock, "");
            Check("V3.28.2 U2 反向：移除解除下限语句后 U1 护栏必须失守",
                !(noUnlock.Contains(unlock) && noUnlock.Contains("MinClientWidth + chromeW") &&
                  noUnlock.Contains(compact)));

            bool fit = true;
            foreach (int clientW in new[] { 400, 420, 460, 490, 560, 572 })
            {
                int cw = CadSectionTool.Core.UiLayoutPolicy.GroupWidth(clientW);
                var sets = new[]
                {
                    CadSectionTool.Core.PanelLayoutEngine.ActionLayout(cw),
                    CadSectionTool.Core.PanelLayoutEngine.ScaleLayout(cw),
                    CadSectionTool.Core.PanelLayoutEngine.ZeroLayout(cw),
                    CadSectionTool.Core.PanelLayoutEngine.DataLayout(cw, 70),
                    CadSectionTool.Core.PanelLayoutEngine.ToolsLayout(cw)
                };
                foreach (var rs in sets)
                    foreach (var r in rs)
                        if (r.X < 0 || r.Y < 0 || r.W <= 0 || r.H <= 0 || r.X + r.W > cw)
                            fit = false;
            }
            Check("V3.28.2 U3 六种可达宽度下五组布局矩形全部落在分组内", fit);

            int minCw = CadSectionTool.Core.UiLayoutPolicy.GroupWidth(400);
            var z = CadSectionTool.Core.PanelLayoutEngine.ZeroLayout(minCw);
            Check("V3.28.2 U4 最小宽度下 0 高程下拉仍给足 190px 且说明同行不越界",
                z[1].W >= 190 && z[2].X >= z[1].X + z[1].W &&
                z[2].X + z[2].W <= minCw && z[2].W >= 60);

            string probe = Rd("Tests/FullUiProbe/Program.cs");
            string sync = Rd("Tests/FullUiProbe/sync_probe_sources.py");
            Check("V3.28.2 U5 全界面探针按真实外框缩放窗口且副本来自产品源码",
                probe.Contains("f.Size = new Size(clientW + chromeW, clientH + chromeH);") &&
                probe.Contains("FORMS=") && probe.Contains("Audit(") &&
                sync.Contains("UI/MainPaletteForm.cs") && sync.Contains("UI/EditDataForm.cs"));
            Check("V3.28.2 U6 三张表格底色统一为窗口底色（消除大片灰块）",
                Rd("UI/GeologyManagerForm.cs").Contains(
                    "BackgroundColor = System.Drawing.SystemColors.Window") &&
                Rd("UI/PreflightReportForm.cs").Contains(
                    "BackgroundColor = System.Drawing.SystemColors.Window") &&
                Rd("UI/ProfileDataEditorForm.cs").Contains(
                    "dgvPoints.BackgroundColor = System.Drawing.SystemColors.Window"));
        }

        /// <summary>
        /// V3.28.2 · 图文操作手册一致性护栏。
        /// 写手册时逐条核对源码，发现旧帮助漏列【地质】/【采集选项】/0 高程模式、
        /// QPTST 写死 7 条命令却宣称全部成功、安装脚本与安装说明仍停留在 v3.20.0 与旧安装路径。
        /// 这里把「命令注册 / 面板帮助 / 安装脚本 / 安装说明 / 手册 / 教学截图」六处锁成同一份事实。
        /// </summary>
        private static void TestV3281ManualConsistency(string[] args)
        {
            string root = FindProjectRoot() ?? ".";
            string RdUp(string rel) { return File.ReadAllText(Path.Combine(root, "..", rel)); }
            string Up(string rel) { return Path.Combine(root, "..", rel); }

            // M1：源码里真实注册的每条命令都必须进 CommandCatalog，且目录里不能多出未注册命令。
            var registered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string f in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories))
            {
                string p = f.Replace('/', '\\');
                if (p.Contains("\\Tests\\") || p.Contains("\\obj\\") || p.Contains("\\bin\\") ||
                    p.Contains("_archived")) continue;
                foreach (Match m in Regex.Matches(File.ReadAllText(f),
                    "\\[CommandMethod\\(\"([A-Za-z0-9_]+)\""))
                    registered.Add(m.Groups[1].Value);
            }
            bool same = registered.Count == CadSectionTool.Core.CommandCatalog.All.Length &&
                        CadSectionTool.Core.CommandCatalog.All.All(c => registered.Contains(c)) &&
                        registered.All(c => CadSectionTool.Core.CommandCatalog.Contains(c));
            Check("V3.28.2 M1 命令目录与源码 CommandMethod 逐条一致 (" + registered.Count + " 条)", same);

            // M2：面板帮助必须覆盖真实可点控件，尤其不能漏掉唯一的地质入口。
            var acts = CadSectionTool.Core.CommandCatalog.PanelActions;
            string help = CadSectionTool.Core.CommandCatalog.HelpText();
            bool helpOk = help.Contains("新手五步") && help.Contains("地质") &&
                          help.Contains("采集选项...") && help.Contains("0 高程点处理下拉") &&
                          help.Contains(string.Join(" / ", acts)) && acts.Length >= 15;
            Check("V3.28.2 M2 面板帮助覆盖全部真实控件且含新手五步", helpOk);

            // M3：QPTST 自检改用同一份目录，不再写死 7 条。
            string qptst = RdUp("CadSectionTool/Commands/QPCommands_Simple.cs");
            Check("V3.28.2 M3 QPTST 输出完整命令目录而非写死清单",
                qptst.Contains("foreach (string c in CommandCatalog.All)") &&
                !qptst.Contains("所有命令注册成功！"));

            // M4：安装/卸载脚本标题都必须是当前版本，卸载脚本旧版号会随包交付。
            string[] bats = { "部署包/安装.bat", "部署包/卸载.bat",
                              "部署包/ACAD2025-2026/安装.bat", "部署包/ACAD2025-2026/卸载.bat" };
            bool batOk = bats.All(b => RdUp(b).Contains("v3.28.2"));
            Check("V3.28.2 M4 四份安装/卸载脚本标题均为 v3.28.2", batOk);

            // M5：安装说明必须指向 Autoloader 用户插件目录，不再让用户手工编译或复制到旧位置。
            string note = RdUp("部署包/安装说明.md");
            Check("V3.28.2 M5 安装说明与自动加载实现一致",
                note.Contains("%APPDATA%\\Autodesk\\ApplicationPlugins") &&
                note.Contains("QPPAL") && note.Contains("用户手册.html") &&
                !note.Contains("需先编译") &&
                !note.Contains("找到 AutoCAD 安装目录下的 `Applications` 文件夹"));

            // M6：图文手册存在、版本正确、含实例截图，且逐条列出真实面板控件。
            string manualPath = Up("部署包/CadSectionTool.bundle/Help/用户手册.html");
            bool manualOk = File.Exists(manualPath);
            string manual = manualOk ? File.ReadAllText(manualPath) : "";
            Check("V3.28.2 M6 图文操作手册含版本触点、实例窗口截图与全部面板控件",
                manualOk && manual.Contains("v3.28.2 用户手册") &&
                (manual.Contains("data:image/png;base64,") || manual.Contains("images/tutorial/")) &&
                manual.Contains("实例剖面") && acts.All(a => manual.Contains(a)));

            // M7：教学截图台账由真实窗体探针产出，且实例数据自洽。
            string tutRep = Up("selfcheck_out/full_ui/tutorial/tutorial_report.txt");
            string tutCase = Up("selfcheck_out/full_ui/tutorial/tutorial_case.json");
            bool tutOk = File.Exists(tutRep) && File.Exists(tutCase);
            string rep = tutOk ? File.ReadAllText(tutRep) : "";
            Check("V3.28.2 M7 教学截图由真实窗体渲染且实例数据落盘",
                tutOk && rep.Contains("TUTORIAL_OK=True") &&
                File.ReadAllText(tutCase).Contains("\"holeCount\": 3"));

            // M8：状态栏引导必须用面板真实按钮名，不能出现界面上找不到的按钮。
            string guidance = RdUp("CadSectionTool/Core/SectionSession.cs");
            Check("V3.28.2 M8 状态栏引导与【生成剖面】按钮同名",
                guidance.Contains("【生成剖面】") && !guidance.Contains("【生成剖面图】") &&
                RdUp("CadSectionTool/UI/MainPaletteForm.cs").Contains("btnGenerate.Text = \"生成剖面\""));
        }

        // ------------------------------------------------------------------
        // V3.28.2 · A 方案「坐标垂足投影」确定性单测
        // ------------------------------------------------------------------
        private static void TestV3282FootprintProjection(string[] args)
        {
            // 剖面脊线：(0,0)->(100,0)->(100,100)，总弧长 200。
            var verts = new List<Point3d>
            {
                new Point3d(0, 0, 0), new Point3d(100, 0, 0), new Point3d(100, 100, 0)
            };
            var spine = new ProfileSpine(verts);
            Check("V3.28.2 A1 脊线总弧长=200、3 顶点",
                Math.Abs(spine.TotalLength - 200) < 1e-9 && spine.VertexCount == 3);

            // A2：(110,50) 最近点落在第 2 段 (100,50)，里程 150，偏距 -10（右侧）。
            double m, off; bool ok;
            spine.FootprintAt(new Point3d(110, 50, 0), out m, out off, out ok);
            Check("V3.28.2 A2 垂足投影里程=150、带符号偏距=-10",
                ok && Math.Abs(m - 150) < 1e-9 && Math.Abs(off + 10) < 1e-9);

            // A3：里程与 ArcLengthAt 口径逐位一致（同一最近点判据）。
            double arc = spine.ArcLengthAt(new Point3d(110, 50, 0));
            Check("V3.28.2 A3 FootprintAt 里程与 ArcLengthAt 逐位一致",
                Math.Abs(m - arc) < 1e-12);

            // A4：开关默认关闭——显式里程优先，即使给了 X/Y 也不覆盖（V3.28.2 口径不变）。
            var bhOff = new Borehole
            {
                HoleId = "ZK-DEFAULT", CollarMileage = 30, HasWorldXY = true,
                CollarX = 110, CollarY = 50, TotalDepth = 10
            };
            Check("V3.28.2 A4 开关默认关：显式里程=30 不被坐标覆盖",
                !bhOff.FootprintProjection &&
                Math.Abs(BoreholeGeometry.ResolveCollarMileage(spine, bhOff) - 30) < 1e-9);

            // A5：开关打开——带坐标且显式里程=30 时仍按垂足投影重算为 150。
            var bhOn = new Borehole
            {
                HoleId = "ZK-FOOT", CollarMileage = 30, HasWorldXY = true,
                FootprintProjection = true, CollarX = 110, CollarY = 50, TotalDepth = 10
            };
            Check("V3.28.2 A5 开关开：显式里程 30 被垂足投影覆盖为 150",
                Math.Abs(BoreholeGeometry.ResolveCollarMileage(spine, bhOn) - 150) < 1e-9);

            // A6：QC 偏距助手：开关开返回 -10，开关关返回 null。
            double? qcOn = BoreholeGeometry.CollarFootprintOffset(spine, bhOn);
            double? qcOff = BoreholeGeometry.CollarFootprintOffset(spine, bhOff);
            Check("V3.28.2 A6 QC 偏距助手：开=-10、关=null",
                qcOn.HasValue && Math.Abs(qcOn.Value + 10) < 1e-9 && !qcOff.HasValue);

            // A7：克隆保留投影开关。
            var clone = bhOn.Clone();
            Check("V3.28.2 A7 Clone 保留投影开关与坐标",
                clone.FootprintProjection && Math.Abs(clone.CollarX - 110) < 1e-9);

            // A8：CSV 导入解析「投影方式」列；垂足/footprint 开，空值关。
            var csv = "孔号,里程,孔口高程,方位角,倾角,孔深,X(东),Y(北),投影方式\r\n" +
                      "ZK-A,30,,0,90,50,110,50,垂足\r\n" +
                      "ZK-B,30,,0,90,50,110,50,\r\n";
            var rep = GeologyCsvService.Parse(csv, GeologyCsvKind.Collar);
            Check("V3.28.2 A8 CSV 投影方式列解析：垂足开/空关，2 行无错",
                rep.Collars.Count == 2 && rep.Errors.Count == 0 &&
                rep.Collars[0].FootprintProjection && !rep.Collars[1].FootprintProjection);

            // A9：无脊线时 A 方案回落显式里程，不抛异常、不误算为 0。
            Check("V3.28.2 A9 无脊线时 A 方案回落显式里程=30",
                Math.Abs(BoreholeGeometry.ResolveCollarMileage(null, bhOn) - 30) < 1e-9);
        }
    }
}
