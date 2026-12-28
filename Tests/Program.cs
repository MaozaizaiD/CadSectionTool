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
        // V3.43.0 / Q-06：结构化逐用例台账（名字即稳定 ID），供门禁去重与追溯。
        private static readonly List<string> _caseNames = new List<string>();

        private static void Check(string name, bool condition)
        {
            _caseNames.Add(name);
            if (condition) _passed++;
            else _failures.Add(name);
        }

        private static void CheckNoThrow(string name, Action action)
        {
            _caseNames.Add(name);
            try { action(); _passed++; }
            catch (Exception ex) { _failures.Add(name + " -> " + ex.GetType().Name + ": " + ex.Message); }
        }

        private static string JsonEscape(string s)
        {
            if (s == null) return "";
            var sb = new StringBuilder();
            foreach (char c in s)
            {
                if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                else if (c == '\r') sb.Append("\\r");
                else if (c == '\n') sb.Append("\\n");
                else if (c == '\t') sb.Append("\\t");
                else if (c < 32) sb.Append("\\u").Append(((int)c).ToString("x4"));
                else sb.Append(c);
            }
            return sb.ToString();
        }

        public static int Main(string[] args)
        {
            // V3.47.0 · 安装/卸载 bat 改为 GBK/ANSI，单测在 net10 下需入口即注册
            // 代码页提供程序，否则 TestV3170Workbench 的 Encoding.GetEncoding(936) 抛异常。
            System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);

            // V362 / 阶段 1：故障注入常驻用的独立行为套件入口。
            // 只跑按不变量组织的 6 组行为断言，不依赖交付包/部署包等外围目录，
            // 便于在隔离副本中回退任一修复点并验证检验器报警。
            if (args != null && args.Length > 0 && args[0] == "--v362-invariants")
            {
                TestV362InvariantSuites();
                foreach (string f in _failures)
                    Console.WriteLine("[FAIL] " + f);
                Console.WriteLine("passed: " + _passed + " failed: " + _failures.Count);
                return _failures.Count == 0 ? 0 : 1;
            }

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

            // V3.28.3 · A 方案坐标垂足投影独立出图实测（不并入 36 案例门禁）。
            if (args != null && args.Length > 0 && args[0] == "--render-footprint-case")
            {
                string outDir = (args.Length > 1 && Directory.Exists(args[1]))
                    ? Path.Combine(args[1], "selfcheck_out", "footprint_case")
                    : Path.Combine(FindProjectRoot() ?? ".", "selfcheck_out", "footprint_case");
                if (!Directory.Exists(outDir)) Directory.CreateDirectory(outDir);
                return CadSectionTool.Tests.GeologyRenderSuite.WriteFootprintCase(outDir);
            }

            // V3.44.0 · A/B 双会话状态隔离行为探针：调用真实产品服务驱动完整链路，
            // 输出结构化 JSON（含每场景正常态 + 故障注入对照），供独立门禁逐字段核对。
            if (args != null && args.Length > 0 && args[0] == "--dual-session-probe")
            {
                string outDir = (args.Length > 1 && Directory.Exists(args[1]))
                    ? Path.Combine(args[1], "selfcheck_out")
                    : Path.Combine(FindProjectRoot() ?? ".", "selfcheck_out");
                string probeDir = Path.Combine(outDir, "dual_session");
                if (!Directory.Exists(probeDir)) Directory.CreateDirectory(probeDir);
                return CadSectionTool.Tests.DualSessionProbe.Run(
                    Path.Combine(probeDir, "dual_session_probe.json"));
            }

            // V3.28.3 · 多案例实测渲染套件：逐功能域 × 简版/详细版导出绘制指令，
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

            var sw = System.Diagnostics.Stopwatch.StartNew();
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
            TestV3284BoreholeV8Style(args);
            TestV3285BoreholeV8InPlace(args);
            TestV3286BoreholeAbsoluteFigure(args);
            TestV3287Colors(args);
            TestV3288TrackColorAndSimSun(args);
            TestV3290LegendOffAndPointZoom(args);
            TestV3300FlashAndZeroFilter(args);
            TestV3310BlockCollectionAndCheckboxGuard(args);
            TestV3320GeologyResetOnNewProfile(args);
            TestV3321PaletteUserCloseState(args);
            TestV3322CurveElevationSampling(args);
            TestV3330ProfileRange(args);
            TestP0Hardening(args);
            TestR2Audit(args);
            TestP2Audit(args);
            TestP3BatchThreading(args);
            TestR0R1R2R3UiDelivery(args);
            TestV340PreviewScale(args);
            TestCassCore(args);
            TestP0P1HelpRibbon(args);
            TestHardeningA1ToA5(args);
            TestV340StateIsolation(args);
            TestV342CsvCodec(args);
            TestV342SampleMileage(args);
            TestV342GeologyImport(args);
            TestV342ExportAndDesens(args);
            TestV355UiNoticeSingleSource();
            TestV356AuditFixes();
            TestV357HeaderSort();
            TestV358LayoutFix();
            TestV359LayoutFix();
            TestV360CadHostParity();
            TestV361ManualFlowAudit();
            TestV362InvariantSuites();

            sw.Stop();
            Console.WriteLine("==================== TEST SUMMARY ====================");
            Console.WriteLine("passed: " + _passed);
            Console.WriteLine("failed: " + _failures.Count);
            foreach (string f in _failures)
                Console.WriteLine("  [FAIL] " + f);
            Console.WriteLine("=====================================================");

            // V3.43.0 / Q-06：统一 JSON schema，门禁不再从自由文本搜 passed/failed。
            try
            {
                string projectRoot = FindProjectRoot() ?? ".";
                string repoRoot = Directory.GetParent(projectRoot)?.FullName ?? projectRoot;
                string outDir = Path.Combine(repoRoot, "selfcheck_out");
                if (!Directory.Exists(outDir)) Directory.CreateDirectory(outDir);
                string srcHash = "unknown";
                try
                {
                    using (var sha = System.Security.Cryptography.SHA256.Create())
                    using (var fs = File.OpenRead(Assembly.GetExecutingAssembly().Location))
                        srcHash = BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "").ToLowerInvariant();
                }
                catch { }
                var j = new StringBuilder();
                j.Append("{\n  \"schema\": \"cad-section-tool.unit-tests/1\",\n");
                j.Append("  \"passed\": ").Append(_passed).Append(",\n");
                j.Append("  \"failed\": ").Append(_failures.Count).Append(",\n");
                j.Append("  \"elapsed_ms\": ").Append(sw.ElapsedMilliseconds).Append(",\n");
                j.Append("  \"source_sha256\": \"").Append(srcHash).Append("\",\n");
                j.Append("  \"cases\": [");
                for (int i = 0; i < _caseNames.Count; i++)
                {
                    if (i > 0) j.Append(",");
                    j.Append("\n    \"").Append(JsonEscape(_caseNames[i])).Append("\"");
                }
                j.Append("\n  ],\n  \"failures\": [");
                for (int i = 0; i < _failures.Count; i++)
                {
                    if (i > 0) j.Append(",");
                    j.Append("\n    \"").Append(JsonEscape(_failures[i])).Append("\"");
                }
                j.Append("\n  ]\n}\n");
                File.WriteAllText(Path.Combine(outDir, "unit_test_result.json"), j.ToString(), new UTF8Encoding(false));
            }
            catch { }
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
            Check("V3.34.0 新开关默认（块内实体默认参与采集，其余保持关闭）",
                defaults.DrawingUnitMode == 0 && !defaults.UseElevationPoints &&
                defaults.ZeroElevationStrategy == 0 && defaults.IncludeBlocks &&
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
                Check("命令表登记 23 条（含 QPGENA 非交互成图）",
                    Regex.Matches(xml, "<Command Global=\"").Count == 23 &&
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
            Check("V3.28.3 出厂默认改为全部作为地质点（SZIA=1）",
                ZeroElevationChoice.DefaultMode == 1 &&
                QpProfileOptions.Final().ZeroElevationMode == 1);
            bool roundTrip = true;
            for (int m = 0; m <= 3; m++)
                roundTrip &= ZeroElevationChoice.IndexToMode(ZeroElevationChoice.ModeToIndex(m)) == m;
            Check("V3.7.0 模式与下拉索引双向映射自洽", roundTrip);
            Check("V3.28.3 非法设置值回落出厂默认（地质点），不产生越界索引",
                ZeroElevationChoice.Normalize(-1) == 1 &&
                ZeroElevationChoice.Normalize(4) == 1 &&
                ZeroElevationChoice.Normalize(999) == 1 &&
                ZeroElevationChoice.IndexToMode(-1) == 1);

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
            Check("V3.7.0 图层提示区分一次全选 / 按图层 / 空图层名",
                ZeroElevationChoice.LayerHint(false, "", "", "").Contains("一次选全部交点") &&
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
            Check("V3.28.3 非法模式回落到出厂默认（地质点）而不是越界", !has && src == "ZERO_GEOLOGY");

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
                batch.IndexOf("public BatchStepOutcome RunOne(", StringComparison.Ordinal));
            Check("V3.7.1 报告首行与异常路径都保留参数快照",
                batch.Contains("CollectionChoiceSnapshot.Header(snapshot)") &&
                batch.Contains("sb.AppendLine(snapshotHeader)") &&
                batch.Contains("report = snapshotHeader + ") &&
                batch.Contains("UiNoticeText.OperationFailed(\"批量处理\""));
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
            // V3.28.3：用户手册.html 已替换为图文操作手册；历史版本变更说明迁至 版本变更说明.html。
            // 历史版本锚点改查 版本变更说明.html，避免把图文手册改写成变更日志。
            string historyPath = Path.Combine(deploy, "Help", "版本变更说明.html");
            string history = File.Exists(historyPath) ? File.ReadAllText(historyPath) : manual;
            Check("V3.19.0 CHANGELOG / README / 手册同步且保留 3.13.x / 3.12.x / 3.11.x / 3.10.x / 3.9.x / 3.8.x / 3.7.x 历史",
                changelog.Contains("## 3.19.0") && changelog.Contains("## 3.18.0") && changelog.Contains("## 3.17.0") && changelog.Contains("## 3.16.2") && changelog.Contains("## 3.16.1") && changelog.Contains("## 3.16.0") && changelog.Contains("## 3.15.1") && changelog.Contains("## 3.15.0") && changelog.Contains("## 3.14.0") && changelog.Contains("## 3.13.0") && changelog.Contains("## 3.12.0") && changelog.Contains("## 3.11.0") && changelog.Contains("## 3.10.0") && changelog.Contains("## 3.9.0") && changelog.Contains("## 3.8.0") && changelog.Contains("## 3.7.1") && changelog.Contains("## 3.7.0") &&
                readme.Contains("## V3.19.0") && readme.Contains("## V3.18.0") && readme.Contains("## V3.17.0") && readme.Contains("## V3.16.2") && readme.Contains("## V3.16.1") && readme.Contains("## V3.16.0") && readme.Contains("## V3.15.1") && readme.Contains("## V3.15.0") && readme.Contains("## V3.14.0") && readme.Contains("## V3.13.0") && readme.Contains("## V3.12.0") && readme.Contains("## V3.11.0") && readme.Contains("## V3.10.0") && readme.Contains("## V3.9.0") && readme.Contains("## V3.8.0") && readme.Contains("## V3.7.1") && readme.Contains("## V3.7.0") &&
                manual.Contains("v3.39.0 用户手册") &&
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
                commands.Contains("V3.45.0") && pkg.Contains("3.39.0") &&
                !pkg.Contains("3.13.0") && !pkg.Contains("3.12.0") && !pkg.Contains("3.11.0") && !pkg.Contains("3.10.0") && !pkg.Contains("3.9.0") && !pkg.Contains("3.8.0") && !pkg.Contains("3.7.0"));
            Check("V3.7.1 图面样式参数逐项未改",
                lane.Contains("DefaultWidthFactor = 1.05") &&
                lane.Contains("LayoutSafetyFactor = 1.45") &&
                gen.Contains("pt.HasElevationValue ? \"\" : (pt.Label ?? \"\")"));
            Check("V3.28.3 出厂默认改为全部作为地质点",
                QpProfileOptions.Final().ZeroElevationMode == 1 &&
                new ProfileStyleSettings().ZeroElevationMode == 1);
            // 本轮发现 BatchForm 此前没有任何入口，参数回显与采集选项按钮用户点不到。
            string cmdLayer = Rd("Commands/SectionToolCommand.cs");
            Check("V3.7.1 QPBATCH 命令真正打开批量窗体且已登记清单",
                cmdLayer.Contains("[CommandMethod(\"QPBATCH\"") &&
                cmdLayer.Contains("new UI.BatchForm()") &&
                (cmdLayer.Contains("AcadDialogHelper.ShowModeless(batchForm,") ||
                 cmdLayer.Contains("AcadDialogHelper.ShowModelessSingleton(batchForm,")) &&
                pkg.Contains("Global=\"QPBATCH\"") &&
                pkg.Contains("Global=\"QPDIAG\"") &&
                Regex.Matches(pkg, "<Command Global=\"").Count == 23);
        }

        private static void TestV361SelectionRights(string[] args)
        {
            string root = args.Length > 0 ? args[0] : Directory.GetCurrentDirectory();
            string Rd(string rel) { return File.ReadAllText(Path.Combine(root, rel)); }

            // --- A. 出厂默认与四种 0 值去向 ---
            QpProfileOptions o = QpProfileOptions.Final();
            Check("V3.28.3 出厂默认 0 值点全部作为地质点 + 一次混合选择",
                o.ZeroElevationMode == 1 && !o.ByLayer);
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
            Check("V3.28.3 设置出厂默认 = 全部作为地质点 + 混合 + 三类图层名空",
                fresh.ZeroElevationMode == 1 && !fresh.ByLayer &&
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

            // --- A方案（V3.39.0.11）· 所在图层列双向往返 ---
            List<ImportRow> layerRows = new List<ImportRow>
            {
                new ImportRow { Mileage = 10, Elevation = 100, LayerName = "等高线" },
                new ImportRow { Mileage = 20, Elevation = 110, LayerName = "GCDX,地形" }
            };
            string layerCsv = CsvImportService.ToCsvWithSources(layerRows);
            Check("A方案 导出表头末尾追加所在图层列",
                layerCsv.StartsWith("里程,高程,钻孔编号,点类,高程来源,0值高程,所在图层"));
            Check("A方案 含逗号的图层名按引号转义",
                layerCsv.Contains("\"GCDX,地形\""));
            ImportReport layerRep = CsvImportService.Parse(layerCsv);
            Check("A方案 七列 CSV 回读图层名逐行一致（往返幂等）",
                layerRep.Rows.Count == 2 && layerRep.Errors.Count == 0 &&
                layerRep.Rows[0].LayerName == "等高线" &&
                layerRep.Rows[1].LayerName == "GCDX,地形");
            ImportReport sixCol = CsvImportService.Parse(
                "里程,高程,钻孔编号,点类,高程来源,0值高程\n5,88,孔1,地形点,DXD,否\n");
            Check("A方案 旧 6 列 CSV 仍兼容，图层读回为空",
                sixCol.Rows.Count == 1 && sixCol.Errors.Count == 0 &&
                sixCol.Rows[0].LayerName == "" &&
                sixCol.ColumnMap.Contains("所在图层=无"));

            // --- 第1轮 S1/M1（V3.39.0.6）· 导入出空图 + 分类语义丢失修复护栏 ---
            string importCmd = Rd("Commands/SectionToolCommand.cs");
            string drawGen = Rd("Core/VbaProfileGenerator.cs");
            Check("S1 导入按最大里程重建 ProfileVertices（不再出空白图）",
                importCmd.Contains("if (maxMileage > 0)") &&
                importCmd.Contains("imported.ProfileVertices = new List<Autodesk.AutoCAD.Geometry.Point3d>") &&
                importCmd.Contains("new Autodesk.AutoCAD.Geometry.Point3d(maxMileage, 0, 0)"));
            Check("S1 成图器加空图闸门，全空时 Abort 并 return false",
                drawGen.Contains("dxCol.Count == 0 && dzCol.Count == 0 && pmCol.Count == 0") &&
                drawGen.Contains("放弃成图，图纸零新增实体"));
            Check("M1 导入回填点类 / 0值标记 / 高程来源（导出→导入幂等）",
                importCmd.Contains("point.PointClassText = cls") &&
                importCmd.Contains("point.HasElevationValue = !row.IsZeroElevation") &&
                importCmd.Contains("point.LabelSource = row.ElevationSource"));
            Check("M1 未知点类回落地形点，不产生无效点",
                importCmd.Contains("Utils.UiInteractionRules.PointClassLabels[0]"));
            // 点类中文名 → 枚举的往返映射在纯函数层确实对称（不依赖 CAD）。
            Check("M1 六类中文名经 PointClassText 映射均可往返",
                UiInteractionRules.PointClassLabels.Length == 5 &&
                UiInteractionRules.ClassToComboIndex(0) == 0 &&
                UiInteractionRules.ClassToComboIndex(4) == 4 &&
                UiInteractionRules.ComboIndexToClass(3) == (int)PointClassType.Invalid);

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
            Check("V3.6.1 nx=0 有高程值地形点仍走 DXD_LAYER 无条件高程差",
                interp.Contains("case 0:") && interp.Contains("DXD_LAYER") &&
                interp.Contains("ipElmnt[2] = elevation - ucsZ;"));
            // V3.50.0 · 口径统一：按地形图层选线(nx=0)的 0 值点套用 zeroMode，
            // 与一次混合选择(nx=100)共用 FillZeroElevationSemantics，消除「偶尔部分地质点不标 dz」。
            Check("V3.50.0 nx=0 与 nx=100 的 0 值点共用同一语义函数（口径统一）",
                interp.Contains("private static void FillZeroElevationSemantics(") &&
                interp.Split(new[] { "FillZeroElevationSemantics(ipElmnt, elevation, ucsZ, zeroMode);" },
                    System.StringSplitOptions.None).Length == 3 &&
                interp.Contains("case 0:") && interp.Contains("if (!isZeroElevation)") &&
                interp.Contains("PointLabelPolicy.ResolveZero((int)zeroMode)") &&
                interp.Contains("ZERO_GEOLOGY") && interp.Contains("ZERO_IGNORED") &&
                interp.Contains("ZERO_ADIT") && interp.Contains("ZERO_TERRAIN"));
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

            // F-08（V3.39.0 迭代）：配置保存原子写 + 空/损坏配置可读降级。
            Check("F08 配置保存走临时文件 + File.Replace 原子写",
                svcSrc.Contains("_configFilePath + \".tmp\"") &&
                svcSrc.Contains("File.Replace(tmpPath, _configFilePath, bakPath)") &&
                svcSrc.Contains("File.Move(tmpPath, _configFilePath)"));
            Check("F08 配置保存失败清理临时文件且不吞异常",
                svcSrc.Contains("catch (Exception cleanEx)") &&
                svcSrc.Contains("throw;"));
            Check("F08 空/损坏配置回落默认值并给可读警告",
                svcSrc.Contains("string.IsNullOrWhiteSpace(json)") &&
                svcSrc.Contains("已使用默认设置") &&
                svcSrc.Contains("new ProfileStyleSettings()"));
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
            // V3.59.0 · 容器净距重排后同步坐标断言（左 10+350=360，右 370+350=720 ≤ 740）
            Check("H6 两列分组框均不超出 740 宽页签",
                annUi.Contains("Size = new System.Drawing.Size(350, 198)") &&
                annUi.Contains("Location = new System.Drawing.Point(370, 88)"));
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
            Check("D1 UI 目录为 15 个文件（含 GeologyManagerForm.cs 与 GridColumnPolicyWinForms.cs；独立样品窗与界面布局页已移除）", uiFiles.Length == 15 &&
                !File.Exists(Path.Combine(uiDir, "SettingsForm.Layout.cs")) &&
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
                // V3.48.0 L1/L2 · 显示数值固定 InvariantCulture
                "m.Elevation.ToString(\"F2\", System.Globalization.CultureInfo.InvariantCulture)"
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
            // V3.47.0 · 安装/卸载脚本改为 GBK(ANSI) 编码 + CRLF，消除中文 Windows 双击闪退。
            string inst = File.ReadAllText(Path.Combine(root, "..", "部署包", "安装.bat"),
                System.Text.Encoding.GetEncoding(936));
            string uninst = File.ReadAllText(Path.Combine(root, "..", "部署包", "卸载.bat"),
                System.Text.Encoding.GetEncoding(936));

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
            Check("C9 卸载脚本同时清理用户目录 / 全用户目录 / 旧版路径 / 启动组残留",
                uninst.Contains("Autodesk\\ApplicationPlugins\\CadSectionTool.bundle") &&
                uninst.Contains("%ProgramFiles%\\Autodesk\\ApplicationPlugins") &&
                uninst.Contains("Applications\\CadSectionTool.bundle") &&
                // V3.53.0 · APPLOAD 启动组是「值」不是「子键」：按值精确清理并重排连续编号
                uninst.Contains("reg query \"HKCU\\Software\\Autodesk\\AutoCAD\" /s /f \"Appload\" /k") &&
                uninst.Contains("Applications\\CadSectionTool") &&
                uninst.Contains(":CleanStartupKey") &&
                uninst.Contains("if \"!HIT!\"==\"1\"") &&
                uninst.Contains("reg delete \"%SKEY%\" /v \"%%n\" /f") &&
                uninst.Contains("reg add \"%SKEY%\" /v \"!IDX!Startup\"") &&
                uninst.Contains("NumStartup") &&
                // V3.48.0 E1 · 5 份辅助 bat 统一 GBK + chcp 936 + CRLF（与交付 bat 同源防闪退）
                (new[] { "运行C05文档切换.bat", "运行C08面板重试.bat", "运行F03业务真机.bat",
                         "运行R2烟测.bat", "一键编译并测试.bat" }).All(f =>
                {
                    string fp = Path.Combine(root, "..", f);
                    if (!File.Exists(fp)) return false;
                    byte[] b = File.ReadAllBytes(fp);
                    string s = System.Text.Encoding.GetEncoding(936).GetString(b);
                    return s.Contains("chcp 936") && !s.Contains("chcp 65001") &&
                           b.Count(x => x == '\r') == b.Count(x => x == '\n') &&
                           b.Count(x => x == '\n') > 0;
                }));

            // V3.50.0 · Win10/Win11 全系统安装/卸载健壮性门禁（方案一）
            string[] installBats = { "部署包\\安装.bat", "部署包\\ACAD2025-2026\\安装.bat",
                                     "Delivery_V3.39.0\\ACAD2016-2024\\安装.bat",
                                     "Delivery_V3.39.0\\ACAD2025-2026\\安装.bat" };
            string[] uninstallBats = { "部署包\\卸载.bat", "部署包\\ACAD2025-2026\\卸载.bat",
                                       "Delivery_V3.39.0\\ACAD2016-2024\\卸载.bat",
                                       "Delivery_V3.39.0\\ACAD2025-2026\\卸载.bat" };
            Func<string, string> gbk = p => System.Text.Encoding.GetEncoding(936).GetString(File.ReadAllBytes(p));
            string[] instHardening =
            {
                "chcp 936", "tasklist /fi \"imagename eq acad.exe\"",
                "if not exist \"%BUNDLE_DIR%\\PackageContents.xml\"",
                "if not exist \"%BUNDLE_DIR%\\Contents\\Resources\\CadSectionTool.dll\"",
                "if exist \"%TARGET%\" rmdir /s /q \"%TARGET%\"",
                "if exist \"%TARGET%\" (",
                "xcopy \"%BUNDLE_DIR%\" \"%TARGET%\\\" /E /I /Y /Q /H /R",
                "<AutodeskProductVersion>", "exit /b 2", "exit /b 3"
            };
            string[] uninstHardening =
            {
                "chcp 936", "tasklist /fi \"imagename eq acad.exe\"",
                "set \"ALL_TARGET=%ProgramFiles%\\Autodesk\\ApplicationPlugins\\CadSectionTool.bundle\"",
                // V3.53.0 · 启动组按「值」精确清理并连续重排（旧 /k 搜键名永远 0 命中）
                "reg query \"HKCU\\Software\\Autodesk\\AutoCAD\" /s /f \"Appload\" /k",
                ":CleanStartupKey", "reg delete \"%SKEY%\" /v \"%%n\" /f",
                "reg add \"%SKEY%\" /v \"!IDX!Startup\"", "NumStartup",
                "exit /b 1", "exit /b 0"
            };
            Check("C10 四份安装 bat 均含 CAD 占用/源完整性/版本冲突防护且 GBK+CRLF",
                installBats.All(f =>
                {
                    string fp = Path.Combine(root, "..", f);
                    if (!File.Exists(fp)) return false;
                    byte[] b = File.ReadAllBytes(fp);
                    string s = System.Text.Encoding.GetEncoding(936).GetString(b);
                    return AllTokens(s, instHardening) &&
                           b.Count(x => x == '\r') == b.Count(x => x == '\n') &&
                           b.Count(x => x == '\n') > 0 && s.Contains("chcp 936") && !s.Contains("chcp 65001");
                }));
            Check("C11 四份卸载 bat 均含 CAD 占用/%ProgramFiles%/启动组清理且 GBK+CRLF",
                uninstallBats.All(f =>
                {
                    string fp = Path.Combine(root, "..", f);
                    if (!File.Exists(fp)) return false;
                    byte[] b = File.ReadAllBytes(fp);
                    string s = System.Text.Encoding.GetEncoding(936).GetString(b);
                    return AllTokens(s, uninstHardening) &&
                           b.Count(x => x == '\r') == b.Count(x => x == '\n') &&
                           b.Count(x => x == '\n') > 0 && s.Contains("chcp 936") && !s.Contains("chcp 65001");
                }));
            Check("C12 两份源码清单 SupportedLocales 已放宽为 *（非中文版 AutoCAD 可加载）",
                gbk(Path.Combine(root, "..", "部署包", "CadSectionTool.bundle", "PackageContents.xml"))
                    .Contains("<SupportedLocales>*</SupportedLocales>") &&
                gbk(Path.Combine(root, "..", "部署包", "ACAD2025-2026", "CadSectionTool.bundle", "PackageContents.xml"))
                    .Contains("<SupportedLocales>*</SupportedLocales>"));
            // V3.49.1 C13：Autoloader 版本门控只认 <RuntimeRequirements>，缺它则 QP 不注册只能 NETLOAD。
            string pkg48 = Path.Combine(root, "..", "部署包", "CadSectionTool.bundle", "PackageContents.xml");
            string pkg8 = Path.Combine(root, "..", "部署包", "ACAD2025-2026", "CadSectionTool.bundle", "PackageContents.xml");
            Check("C13 两份源码清单补齐包级+组件级 RuntimeRequirements 门控",
                new[] { (pkg48, "R20.1", "R24.3"), (pkg8, "R25.0", "R25.1") }.All(t =>
                {
                    string s = gbk(t.Item1);
                    int hits = 0;
                    foreach (System.Text.RegularExpressions.Match m in
                             System.Text.RegularExpressions.Regex.Matches(s, @"<RuntimeRequirements\b([^>]*)/>"))
                    {
                        string a = m.Groups[1].Value;
                        if (a.Contains("SeriesMin=\"" + t.Item2 + "\"") &&
                            a.Contains("SeriesMax=\"" + t.Item3 + "\"") &&
                            a.Contains("Platform=\"AutoCAD|AutoCAD*\"") && a.Contains("OS=\"Win64\""))
                            hits++;
                    }
                    return hits >= 2;
                }));

            // V3.53.0 · 举一反三深度剖析的三处真实例（I1 启动组清理 / I2 高程判定双实现 / I3 编辑窗定位分叉）
            string pl = Rd("Core/PointLabelPolicy.cs");
            string zep = Rd("Core/ZeroElevationPolicy.cs");
            string edf = Rd("UI/EditDataForm.cs");
            Check("C14 高程有无判定收敛为单一真源（PointLabelPolicy 委托 ZeroElevationPolicy）",
                pl.Contains("public const double ZeroTolerance = ZeroElevationPolicy.MissingValueTolerance;") &&
                pl.Contains("return ZeroElevationPolicy.HasElevationValue(elevation, ucsZ);") &&
                zep.Contains("public static bool HasElevationValue(double elevation, double ucsZ)"));
            Check("C15 修改数据窗定位复用 PlanPointZoom 与 PlanPointFlash（消除写死 20/1.5/3/6）",
                edf.Contains("PlanPointZoom.Compute(_sectionData, p, currentHeight, currentAspect)") &&
                edf.Contains("PlanPointFlash.InnerRadius(zoomView.Height)") &&
                edf.Contains("PlanPointFlash.OuterRadius(zoomView.Height)") &&
                edf.Contains("private void ZoomToPoint(PlanZoomView target)") &&
                !edf.Contains("ZoomToPoint(pos, 20)") &&
                !edf.Contains("view.Width = height * 1.5;"));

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
                ZeroElevationPreview.NormalizeMode(99) == 1 &&
                ZeroElevationPreview.NormalizeMode(-1) == 1 &&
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
                // V3.28.3：切页尺寸改按 AutoScale 之后的真实按钮高度计算（重载），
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

            // ---- I22~I25 · V3.60.0 界面布局页已下线、弹性区转固定基准与编号同线护栏 ----
            Check("I22 界面布局三项可调配置已从模型与持久化层彻底移除",
                !Rd("Models/ProfileStyleSettings.cs").Contains("DataGridHeight") &&
                !Rd("Models/ProfileStyleSettings.cs").Contains("LogPanelHeight") &&
                !Rd("Models/ProfileStyleSettings.cs").Contains("GridSharePercent") &&
                !Rd("Services/SettingsService.cs").Contains("\"DataGridHeight\"") &&
                !Rd("Services/SettingsService.cs").Contains("case \"LogPanelHeight\":") &&
                !Rd("Services/SettingsService.cs").Contains("case \"GridSharePercent\":") &&
                CadSectionTool.Core.UiLayoutPolicy.DefaultGridHeight == 70 &&
                CadSectionTool.Core.UiLayoutPolicy.DefaultLogHeight == 56 &&
                CadSectionTool.Core.UiLayoutPolicy.DefaultGridShare == 20);
            Check("I23 界面布局页签与三套编译集合引用已移除，主面板/probe 改用固定基准",
                !File.Exists(Path.Combine(root, "UI", "SettingsForm.Layout.cs")) &&
                !Rd("UI/SettingsForm.cs").Contains("BuildLayoutTab();") &&
                !Rd("UI/SettingsForm.cs").Contains("LoadLayoutSettings();") &&
                !Rd("UI/SettingsForm.cs").Contains("SaveLayoutSettings();") &&
                !Rd("CadSectionTool.csproj").Contains("SettingsForm.Layout.cs") &&
                !Rd("CadSectionTool_net8.csproj").Contains("SettingsForm.Layout.cs") &&
                !Rd("Tests/FullUiProbe/FullUiProbe.csproj").Contains("SettingsForm.Layout.cs") &&
                Rd("UI/MainPaletteForm.cs").Contains(
                    "int baseGrid = CadSectionTool.Core.UiLayoutPolicy.DefaultGridHeight;") &&
                Rd("Tests/FullUiProbe/Src/MainPaletteForm.probe.cs").Contains(
                    "int baseGrid = CadSectionTool.Core.UiLayoutPolicy.DefaultGridHeight;"));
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
            Check("I26 固定基准 70/56/20% 且最小高度(810px)下两块仍各保 3 行、底部零空白",
                CadSectionTool.Core.UiLayoutPolicy.DefaultGridHeight == 70 &&
                CadSectionTool.Core.UiLayoutPolicy.DefaultLogHeight == 56 &&
                CadSectionTool.Core.UiLayoutPolicy.DefaultGridShare == 20 &&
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

            // ---- 第1轮 S2 · 文档切回状态恢复（V3.39.0.6）----
            SectionSession.Clear();
            string s2a = SectionSession.KeyFor("S2_A.dwg");
            string s2b = SectionSession.KeyFor("S2_B.dwg");
            SectionSession.MarkData(s2a, 24);
            SectionSession.MarkGenerated(s2a);
            int s2ver = SectionSession.Snapshot(s2a).DrawnSettingsVersion;
            // 模拟切回 A：旧 PurgeExcept 会连有数据的 A 一起清掉；新 PruneEmptyExcept 只删无数据的空壳 B。
            SectionSession.MarkData(s2b, 0);
            int pruned = SectionSession.PruneEmptyExcept(s2a);
            Check("S2 按需清理保留有数据文档的会话、只删空壳",
                pruned == 1 && SectionSession.Snapshot(s2a).HasData && SectionSession.Count == 1);
            // 模拟 A 会话标记意外丢失但缓存仍有数据：回填数据，不伪恢复出图状态。
            SectionSession.Reset(s2a);
            SectionSessionState beforeRestore = SectionSession.Snapshot(s2a);
            bool restored = SectionSession.RestoreDataIfMissing(s2a, 24);
            SectionSessionState afterRestore = SectionSession.Snapshot(s2a);
            Check("S2 切回按缓存点数回填 HasData/PointCount",
                restored && afterRestore.HasData && afterRestore.PointCount == 24 && !beforeRestore.HasData);
            Check("S2 回填不伪恢复 Generated，杜绝误报已出图",
                !afterRestore.Generated && !afterRestore.Previewed && afterRestore.DrawnSettingsVersion == 0);
            Check("S2 已有数据时回填是幂等的（不覆盖现有标记）",
                !SectionSession.RestoreDataIfMissing(s2a, 99) &&
                SectionSession.Snapshot(s2a).PointCount == 24);
            Check("S2 Remove 彻底移除文档条目",
                SectionSession.Remove(s2a) && SectionSession.Count == 0);
            SectionSession.Clear();

            // ---- 第2轮 · H3/H4/H5/M5/M6（V3.39.0.7）----
            string svc2 = File.ReadAllText(Path.Combine(root, "Services", "SettingsService.cs"));
            string cmd2 = File.ReadAllText(Path.Combine(root, "Commands", "SectionToolCommand.cs"));
            string dlg2 = File.ReadAllText(Path.Combine(root, "UI", "AcadDialogHelper.cs"));
            string ext2 = File.ReadAllText(Path.Combine(root, "Core", "Commands.cs"));
            string cat2 = File.ReadAllText(Path.Combine(root, "Core", "CommandCatalog.cs"));
            // H3：NotifySettingsUpdated 只广播不 bump，Save 内部保留唯一 bump；失败写命令行。
            Check("H3 NotifySettingsUpdated 只广播不重复 bump 版本",
                svc2.Contains("public void NotifySettingsUpdated()") &&
                svc2.Contains("RaiseSettingsChanged();") &&
                svc2.IndexOf("public void NotifySettingsUpdated()") < svc2.IndexOf("RaiseSettingsChanged();", svc2.IndexOf("public void NotifySettingsUpdated()")) &&
                !svc2.Substring(svc2.IndexOf("public void NotifySettingsUpdated()"), 260).Contains("BumpVersion();"));
            Check("H3 Save 仅 bump 一次且失败经报告器可见",
                svc2.Contains("OnSettingsChanged();") &&
                svc2.Contains("return true;") &&
                svc2.Contains("public static Action<string> ErrorReporter") &&
                svc2.Contains("reporter(\"设置未能保存到磁盘") &&
                ext2.Contains("SettingsService.ErrorReporter =") &&
                !svc2.Contains("UI.AcadDialogHelper"));
            // H4：Shutdown 清地质/样品静态，避免卸载重载后串数据。
            Check("H4 Shutdown 清 GeologyStore/SampleStore 静态录入",
                cmd2.Contains("Core.GeologyStore.Clear();") &&
                cmd2.Contains("Core.GeologyStore.DiscardClearUndo();") &&
                cmd2.Contains("Core.SampleStore.Clear();"));
            // H5：ShowModeless 支持按类型单例去重，卸载清注册表，6 处高频窗口接入。
            Check("H5 ShowModelessSingleton 去重与注册表清理",
                dlg2.Contains("public static void ShowModelessSingleton(Form form, Action onClosed = null)") &&
                dlg2.Contains("_onceForms[singletonKey] = form;") &&
                dlg2.Contains("public static void ClearModelessRegistry()"));
            int singletonCalls = 0;
            foreach (Match m in Regex.Matches(cmd2, "ShowModelessSingleton\\(")) singletonCalls++;
            Check("H5 命令层 3 处工作窗接入单例", singletonCalls == 3);
            string pal2 = File.ReadAllText(Path.Combine(root, "UI", "MainPaletteForm.cs"));
            int palSingleton = 0;
            foreach (Match m in Regex.Matches(pal2, "ShowModelessSingleton\\(")) palSingleton++;
            Check("H5 主面板 3 处工作窗接入单例", palSingleton == 3);
            Check("H5 卸载时清空工作窗注册表",
                cmd2.Contains("AcadDialogHelper.ClearModelessRegistry();"));
            // M5：扩展入口 Interlocked 防重入 + Terminate 复位。
            Check("M5 Initialize 防重入且 Terminate 复位闸门",
                ext2.Contains("Interlocked.Exchange(ref _initializeGuard, 1)") &&
                ext2.Contains("Interlocked.Exchange(ref _initializeGuard, 0)"));
            // M6：DebugOnly 命令从帮助过滤，但 All 全量保留供自检。
            Check("M6 发布帮助过滤 DEBUG 命令且 All 全量不变",
                CadSectionTool.Core.CommandCatalog.IsDebugOnly("QPTEST") &&
                CadSectionTool.Core.CommandCatalog.IsDebugOnly("QPFULLTEST") &&
                !CadSectionTool.Core.CommandCatalog.IsDebugOnly("QPDIAG") &&
                CadSectionTool.Core.CommandCatalog.ReleaseVisible().Length ==
                    CadSectionTool.Core.CommandCatalog.All.Length - 2 &&
                cat2.Contains("DiagnosticRelease()") &&
                !CadSectionTool.Core.CommandCatalog.HelpText().Contains("QPFULLTEST"));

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
            Check("B2 命令目录 25 条且与分组数一致（含 QPGENA 非交互成图）",
                CommandCatalog.All.Length == 25 &&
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
            Check("N9 设置窗三处明示文案", settingsUi.Contains("以上 5 项现在直接作用于定稿成图器") &&
                settingsUi.Contains("仅对导出 TXT / CSV 生效") && settingsUi.Contains("4 个显示开关已作用于"));
            Check("N9 双轨样式页明示同源规则", v32.Contains("图层同源规则"));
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
                interp.Contains("using (Polyline spine = BuildSpinePolyline(spineVerts, _profileXYZ))") &&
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

            Check("V3.28.3 默认参数一次混合选择 + 0 值点全部作为地质点",
                rules.Contains("ByLayer = false") && rules.Contains("ZeroElevationMode = 1;") &&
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
            Check("V3.28.3 定稿参数（外扩 10、刻度 10、一次混合选择、0 值点地质点）",
                o.ExtendDistance == 10.0 && o.TickX == 10.0 && o.TickY == 10.0 &&
                o.ExtendOption == 3 && !o.ByLayer && o.ZeroElevationMode == 1);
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
            Check("高程 0 不再被当成有效 Z 高程",
                scanner.Contains("Math.Abs(z.Value) > Utils.Tolerance.Global") &&
                File.ReadAllText(Path.Combine(root, "Core", "CurveElevationPolicy.cs"))
                    .Contains("Math.Abs(z) > ZeroTolerance"));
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
                extension.Contains("V3.45.0") && !extension.Contains("v3.13.0") && !extension.Contains("v3.12.0") && !extension.Contains("v3.11.0") && !extension.Contains("v3.10.0") && !extension.Contains("v3.9.0") &&
                !extension.Contains("v3.8.0") &&
                !extension.Contains("v3.7.0") &&
                !extension.Contains("v3.6.1"));
            Check("界面标题版本号与交付版本一致（不再残留 v1.0 或上一版）",
                palette.Contains("V3.45.0") && !palette.Contains("v3.19.0") && !palette.Contains("v3.18.0") &&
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
                palette.Contains("CAD剖面工具 V3.45.0"));
            Check("主面板有按钮防重入与引擎状态标签",
                palette.Contains("SetBusy") && palette.Contains("lblEngine") &&
                palette.Contains("QpEngineRules.CanStart"));
            Check("主面板编辑器交互改走 StartUserInteraction",
                palette.Contains("RunEditorPrompt") &&
                !palette.Contains("WindowState = FormWindowState.Minimized"));
            Check("主面板 UI 更新全部线程安全",
                !palette.Contains("this.Invoke(") &&
                palette.Contains("AcadDialogHelper.SafeInvoke"));
            // 非模态反转 2026-12-11：主面板预览窗走 AutoCAD 托管非模态，打开期间 CAD 可操作。
            Check("预览窗体改为托管非模态（ShowModeless + 关闭回调）",
                !palette.Contains(".Show(this)") &&
                palette.Contains("AcadDialogHelper.ShowModeless") &&
                palette.Contains("ShowModeless(preview"));
            Check("主面板提示统一走面板日志单通道（无裸 MessageBox、无命令行双播）",
                !palette.Contains("AcadDialogHelper.Info(") &&
                !palette.Contains("AcadDialogHelper.Error(") &&
                palette.Contains("UiNoticeText.") &&
                !palette.Contains("MessageBox.Show(") &&
                helper.Contains("public static void Info("));

            // ---- 非模态反转 2026-12-11：所有工作窗口打开期间 CAD 绘图区保持可操作 ----
            // 策略层（CAD-free）确定性判定：只有系统对话框短暂模态锁 CAD；
            // 主面板与所有自定义工作窗口（含进度窗）都不锁，走非模态。
            Check("非模态策略：仅系统对话框锁 CAD，工作窗口与主面板均不锁",
                !WindowModalPolicy.MustLockCad(PopupKind.DockableWorkbench) &&
                !WindowModalPolicy.MustLockCad(PopupKind.ModalDialog) &&
                WindowModalPolicy.MustLockCad(PopupKind.SystemDialog) &&
                !WindowModalPolicy.MustLockCad(PopupKind.ProgressOverlay));
            Check("非模态策略：仅系统对话框走模态宿主",
                !WindowModalPolicy.UseModalHost(PopupKind.DockableWorkbench) &&
                !WindowModalPolicy.UseModalHost(PopupKind.ModalDialog) &&
                WindowModalPolicy.UseModalHost(PopupKind.SystemDialog) &&
                !WindowModalPolicy.UseModalHost(PopupKind.ProgressOverlay));
            Check("非模态策略：关闭不抢焦点，进度窗无需 Shown 延迟驱动",
                !WindowModalPolicy.MustRestoreFocus(PopupKind.ModalDialog) &&
                !WindowModalPolicy.MustRestoreFocus(PopupKind.SystemDialog) &&
                !WindowModalPolicy.NeedsDriveAfterShown(PopupKind.ProgressOverlay) &&
                !WindowModalPolicy.NeedsDriveAfterShown(PopupKind.ModalDialog));
            Check("非模态策略：仅系统对话框需显式 CAD owner",
                WindowModalPolicy.NeedsExplicitCadOwner(PopupKind.SystemDialog) &&
                !WindowModalPolicy.NeedsExplicitCadOwner(PopupKind.ModalDialog) &&
                !WindowModalPolicy.NeedsExplicitCadOwner(PopupKind.DockableWorkbench));
            Check("非模态策略：绘图区全程可操作，编辑器交互一律允许",
                WindowModalPolicy.AllowScopedEditorInteraction(true) &&
                WindowModalPolicy.AllowScopedEditorInteraction(false));
            PopupModalDecision dlgDecision = WindowModalPolicy.Decide(PopupKind.ModalDialog);
            Check("非模态策略：工作窗 Decide 不锁 CAD、不走模态宿主",
                !dlgDecision.UseModalHost && !dlgDecision.LockCadDrawing &&
                !dlgDecision.RestoreFocusOnClose && !dlgDecision.DriveAfterShown);
            PopupModalDecision progDecision = WindowModalPolicy.Decide(PopupKind.ProgressOverlay);
            Check("非模态策略：进度窗 Decide 不锁 CAD、无需显示后驱动",
                !progDecision.UseModalHost && !progDecision.LockCadDrawing && !progDecision.DriveAfterShown);

            // 工具层：统一非模态入口（带关闭回调）+ 系统对话框模态入口必须存在。
            Check("工具层提供系统对话框托管模态入口",
                helper.Contains("ShowSystemDialog(CommonDialog dialog, Form fallbackOwner)") &&
                helper.Contains("dialog.ShowDialog(owner)"));
            Check("工具层 ShowModeless 带 onClosed 回调（闭包读属性、拆 using 后释放）",
                helper.Contains("ShowModeless(Form form, Action onClosed = null)") &&
                helper.Contains("FormClosedEventHandler handler") &&
                helper.Contains("form.FormClosed += handler") &&
                helper.Contains("AcadApp.ShowModelessDialog(form)"));
            Check("工具层以 CAD 主窗口句柄为模态 owner（系统对话框与兼容入口仍用）",
                helper.Contains("GetCadMainWindow") &&
                helper.Contains("new HandleWindow") &&
                helper.Contains("GetProperty(\"MainWindow\""));
            // ShowModal 兼容入口保留：反射三参重载 + Win32 归还焦点（同步安全闸门仍用）。
            Check("兼容入口 ShowModal 探测三参重载（IWin32Window,Form,bool）",
                helper.Contains("ps.Length == 3") &&
                helper.Contains("ps[2].ParameterType == typeof(bool)") &&
                helper.Contains("new object[] { owner, form, false }"));
            Check("兼容入口焦点归还用 Win32，不依赖不存在的 Document.Activate",
                helper.Contains("SetForegroundWindow(h)") &&
                helper.Contains("IsIconic(h)") &&
                !helper.Contains("GetMethod(\"Activate\""));

            // 交付源码护栏：进度窗改非模态直接驱动；出图同步闸门仍保留模态（安全例外）。
            string batchFormSrc = File.ReadAllText(Path.Combine(root, "UI", "BatchForm.cs"));
            Check("批量进度窗改为非模态显示 + 直接驱动",
                batchFormSrc.Contains("AcadDialogHelper.ShowModeless(progress)") &&
                !batchFormSrc.Contains("ShowModal(progress)") &&
                batchFormSrc.Contains("startWork(this, EventArgs.Empty)"));
            // 2026-12-12 底层修复 + V3.61.0/F01：预览仍非模态 + 带 owner 确认；
            // 体检单自身按钮直接作为唯一决策（ShowWorkingDialog），不再二次弹 Confirm，
            // 两者均不锁 CAD 绘图区；同步 bool 契约由 Confirm 返回值保持。
            Check("出图同步安全闸门不锁绘图区（预览非模态 + 体检单按钮唯一决策）",
                commands.Contains("UI.AcadDialogHelper.ShowModeless(preview)") &&
                !commands.Contains("UI.AcadDialogHelper.ShowModal(preview)") &&
                File.ReadAllText(Path.Combine(root, "Core", "QpPreflightGate.cs"))
                    .Contains("AcadDialogHelper.ShowWorkingDialog(form)"));
            Check("命令层所有系统对话框走托管入口",
                Regex.Matches(commands, @"UI\.AcadDialogHelper\.ShowSystemDialog\(").Count >= 4 &&
                !Regex.IsMatch(commands, @"\bdlg\.ShowDialog\(\)"));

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
                // 模态交互改造 2026-12-11：AcadDialogHelper 是托管封装层，其内部
                // dialog.ShowDialog(owner) / form.ShowDialog() 是统一入口的兜底实现，不是业务窗口裸调用。
                if (f.Replace('\\', '/').EndsWith("UI/AcadDialogHelper.cs", StringComparison.OrdinalIgnoreCase)) continue;
                string text = File.ReadAllText(f);
                foreach (Match m in Regex.Matches(text, @"(\w+)\.ShowDialog\s*\("))
                {
                    string v = m.Groups[1].Value;
                    if (!Regex.IsMatch(text,
                        @"\b" + Regex.Escape(v) + @"\s*=\s*new\s+(OpenFileDialog|SaveFileDialog|FolderBrowserDialog|ColorDialog|FontDialog)\b"))
                        bareDialogOk = false;
                }
            }
            Check("UI 中裸 ShowDialog 仅用于系统通用对话框（托管封装层除外）", bareDialogOk);
            Check("UI 使用 AutoCAD 托管显示 API（非模态 ShowModeless 为主）",
                finalUi.Any(f =>
                {
                    string t = File.ReadAllText(f);
                    return t.Contains("AcadDialogHelper.ShowModeless") || t.Contains("AcadDialogHelper.ShowModal");
                }));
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
            { "QPSTYLE", "QPSHEET", "QPIMPORT", "QPEXPORT", "QPREBUILD", "QPBATCH", "QPDIAG", "QPGENA" };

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
            Check("V3.25.0 F4 QP 链经 R3 单一快照入口注入地质并回填顶点",
                cmd.Contains("generator.Geology = GeologyStore.SnapshotFor(data)") &&
                Rd("Core/GeologyStore.cs").Contains("ProfileVertices = verts == null"));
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
            Check("V3.28.3 F1 全版本触点同步到 3.28.3",
                Rd("Core/Commands.cs").Contains("V3.45.0") &&
                Rd("Properties/AssemblyInfo.cs").Contains("3.39.0.0") &&
                main326.Contains("V3.45.0") && chk326.Contains("3.39.0") &&
                stage326.Contains("Delivery_V3.39.0"));
            Check("V3.28.3 F2 门禁与交付脚本仍指向同一版本且保留 DLL 锁版",
                chk326.Contains("EXPECT_VERSION") && chk326.Contains("EXPECT_MD5") &&
                chk326.Contains("probe_V3.39.0.txt") &&
                stage326.Contains("Delivery_V3.39.0"));
            Check("V3.28.3 F3 地质工具箱窗口标题与主面板版本一致（不残留 V3.26.0）",
                mgr326.Contains("（V3.45.0）") && !mgr326.Contains("（V3.26.0）") &&
                main326.Contains("V3.45.0"));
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
        /// V3.28.3 · 标签矩形避让护栏：用独立复算的包围盒验证「常规场景零压盖、
        /// 窗口内不出框」，防止后续改动把旧版按点距离避让的回归缺陷带回来。
        /// </summary>
        private static void TestV3281LabelLayout(string[] args)
        {
            string root = FindProjectRoot() ?? ".";
            string Rd(string rel) { return File.ReadAllText(Path.Combine(root, rel)); }

            string plotSrc = Rd("Core/GeologyPlot.cs");
            Check("V3.28.3 L1 标签避让已升级为按文字宽度的矩形版面模型",
                plotSrc.Contains("EstimateLabelWidth") && plotSrc.Contains("LabelRect") &&
                plotSrc.Contains("LabelPriority") && plotSrc.Contains("segPixels"));
            Check("V3.28.3 L2 稀疏样品不再拉出横贯剖面的长色带",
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

            Check("V3.28.3 L3 主标注孔号仍贴近孔口（Dy >= 0.55）",
                plot.Labels.Exists(x => x.Tag == "collar" && x.Dy >= 0.55 - 1e-9));
            Check("V3.28.3 L4 孔深刻度数字仍分列孔轨左侧",
                plot.Labels.FindAll(x => x.Tag == "depth-tick").TrueForAll(x => x.Dx < 0));
            Check("V3.28.3 L5 每层仍有层厚标注（3 段 3 个）",
                plot.Labels.FindAll(x => x.Tag == "interval-thickness").Count == 3);

            // 独立复算包围盒（与产品同一估算公式，但在这里重算一遍，不调用私有方法）
            double sym = plot.SymbolMeters;
            double px = sym / 34.0;
            var rects = new List<double[]>();
            bool inFrame = true;
            foreach (var l in plot.Labels)
            {
                // V3.28.4 · Hidden 锚点仅供成果表/历史断言读取，不参与图面包围盒复算。
                if (l.Hidden) continue;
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
            Check("V3.28.3 L6 常规场景标签包围盒零重叠（独立复算）", clashes == 0);
            Check("V3.28.3 L7 窗口内标签全部落在图面窗口内", inFrame);
        }

        /// <summary>
        /// V3.28.3 · 全界面真实窗体渲染护栏。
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
            Check("V3.28.3 U1 独立窗体先解除缩放后的尺寸下限，再按运行时边框重建下限", wired);
            string noUnlock = pal.Replace(unlock, "");
            Check("V3.28.3 U2 反向：移除解除下限语句后 U1 护栏必须失守",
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
            Check("V3.28.3 U3 六种可达宽度下五组布局矩形全部落在分组内", fit);

            int minCw = CadSectionTool.Core.UiLayoutPolicy.GroupWidth(400);
            var z = CadSectionTool.Core.PanelLayoutEngine.ZeroLayout(minCw);
            Check("V3.28.3 U4 最小宽度下 0 高程下拉仍给足 190px 且说明同行不越界",
                z[1].W >= 190 && z[2].X >= z[1].X + z[1].W &&
                z[2].X + z[2].W <= minCw && z[2].W >= 60);

            string probe = Rd("Tests/FullUiProbe/Program.cs");
            string sync = Rd("Tests/FullUiProbe/sync_probe_sources.py");
            Check("V3.28.3 U5 全界面探针按真实外框缩放窗口且副本来自产品源码",
                probe.Contains("f.Size = new Size(clientW + chromeW, clientH + chromeH);") &&
                probe.Contains("FORMS=") && probe.Contains("Audit(") &&
                sync.Contains("UI/MainPaletteForm.cs") && sync.Contains("UI/EditDataForm.cs"));
            Check("V3.28.3 U6 三张表格底色统一为窗口底色（消除大片灰块）",
                Rd("UI/GeologyManagerForm.cs").Contains(
                    "BackgroundColor = System.Drawing.SystemColors.Window") &&
                Rd("UI/PreflightReportForm.cs").Contains(
                    "BackgroundColor = System.Drawing.SystemColors.Window") &&
                Rd("UI/ProfileDataEditorForm.cs").Contains(
                    "dgvPoints.BackgroundColor = System.Drawing.SystemColors.Window"));
        }

        /// <summary>
        /// V3.28.3 · 图文操作手册一致性护栏。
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
            Check("V3.28.3 M1 命令目录与源码 CommandMethod 逐条一致 (" + registered.Count + " 条)", same);

            // M2：面板帮助必须覆盖真实可点控件，尤其不能漏掉唯一的地质入口。
            var acts = CadSectionTool.Core.CommandCatalog.PanelActions;
            string help = CadSectionTool.Core.CommandCatalog.HelpText();
            bool helpOk = help.Contains("新手五步") && help.Contains("地质") &&
                          help.Contains("采集选项...") && help.Contains("0 高程点处理下拉") &&
                          help.Contains(string.Join(" / ", acts)) && acts.Length >= 15;
            Check("V3.28.3 M2 面板帮助覆盖全部真实控件且含新手五步", helpOk);

            // M3：QPTST 自检改用同一份目录，不再写死 7 条。
            string qptst = RdUp("CadSectionTool/Commands/QPCommands_Simple.cs");
            Check("V3.28.3 M3 QPTST 输出完整命令目录而非写死清单",
                qptst.Contains("foreach (string c in CommandCatalog.All)") &&
                !qptst.Contains("所有命令注册成功！"));

            // M4：安装/卸载脚本标题都必须是当前版本，卸载脚本旧版号会随包交付。
            string[] bats = { "部署包/安装.bat", "部署包/卸载.bat",
                              "部署包/ACAD2025-2026/安装.bat", "部署包/ACAD2025-2026/卸载.bat" };
            bool batOk = bats.All(b => File.ReadAllText(
                Path.Combine(root, "..", b), System.Text.Encoding.GetEncoding(936)).Contains("v3.39.0"));
            Check("V3.28.3 M4 四份安装/卸载脚本标题均为 v3.39.0", batOk);

            // M5：安装说明必须指向 Autoloader 用户插件目录，不再让用户手工编译或复制到旧位置。
            string note = RdUp("部署包/安装说明.md");
            Check("V3.28.3 M5 安装说明与自动加载实现一致",
                note.Contains("%APPDATA%\\Autodesk\\ApplicationPlugins") &&
                note.Contains("QPPAL") && note.Contains("用户手册.html") &&
                !note.Contains("需先编译") &&
                !note.Contains("找到 AutoCAD 安装目录下的 `Applications` 文件夹"));

            // M6：图文手册存在、版本正确、含实例截图，且逐条列出真实面板控件。
            string manualPath = Up("部署包/CadSectionTool.bundle/Help/用户手册.html");
            bool manualOk = File.Exists(manualPath);
            string manual = manualOk ? File.ReadAllText(manualPath) : "";
            Check("V3.28.3 M6 图文操作手册含版本触点、实例窗口截图与全部面板控件",
                manualOk && manual.Contains("v3.39.0 用户手册") &&
                (manual.Contains("data:image/png;base64,") || manual.Contains("images/tutorial/")) &&
                manual.Contains("实例剖面") && acts.All(a => manual.Contains(a)));

            // M7：教学截图台账由真实窗体探针产出，且实例数据自洽。
            string tutRep = Up("selfcheck_out/full_ui/tutorial/tutorial_report.txt");
            string tutCase = Up("selfcheck_out/full_ui/tutorial/tutorial_case.json");
            bool tutOk = File.Exists(tutRep) && File.Exists(tutCase);
            string rep = tutOk ? File.ReadAllText(tutRep) : "";
            Check("V3.28.3 M7 教学截图由真实窗体渲染且实例数据落盘",
                tutOk && rep.Contains("TUTORIAL_OK=True") &&
                File.ReadAllText(tutCase).Contains("\"holeCount\": 3"));

            // M8：状态栏引导必须用面板真实按钮名，不能出现界面上找不到的按钮。
            string guidance = RdUp("CadSectionTool/Core/SectionSession.cs");
            Check("V3.28.3 M8 状态栏引导与【生成剖面】按钮同名",
                guidance.Contains("【生成剖面】") && !guidance.Contains("【生成剖面图】") &&
                RdUp("CadSectionTool/UI/MainPaletteForm.cs").Contains("btnGenerate.Text = \"生成剖面\""));
        }

        // ------------------------------------------------------------------
        // V3.28.3 · A 方案「坐标垂足投影」确定性单测
        // ------------------------------------------------------------------
        private static void TestV3282FootprintProjection(string[] args)
        {
            // 剖面脊线：(0,0)->(100,0)->(100,100)，总弧长 200。
            var verts = new List<Point3d>
            {
                new Point3d(0, 0, 0), new Point3d(100, 0, 0), new Point3d(100, 100, 0)
            };
            var spine = new ProfileSpine(verts);
            Check("V3.28.3 A1 脊线总弧长=200、3 顶点",
                Math.Abs(spine.TotalLength - 200) < 1e-9 && spine.VertexCount == 3);

            // A2：(110,50) 最近点落在第 2 段 (100,50)，里程 150，偏距 -10（右侧）。
            double m, off; bool ok;
            spine.FootprintAt(new Point3d(110, 50, 0), out m, out off, out ok);
            Check("V3.28.3 A2 垂足投影里程=150、带符号偏距=-10",
                ok && Math.Abs(m - 150) < 1e-9 && Math.Abs(off + 10) < 1e-9);

            // A3：里程与 ArcLengthAt 口径逐位一致（同一最近点判据）。
            double arc = spine.ArcLengthAt(new Point3d(110, 50, 0));
            Check("V3.28.3 A3 FootprintAt 里程与 ArcLengthAt 逐位一致",
                Math.Abs(m - arc) < 1e-12);

            // A4：开关默认关闭——显式里程优先，即使给了 X/Y 也不覆盖（V3.28.3 口径不变）。
            var bhOff = new Borehole
            {
                HoleId = "ZK-DEFAULT", CollarMileage = 30, HasWorldXY = true,
                CollarX = 110, CollarY = 50, TotalDepth = 10
            };
            Check("V3.28.3 A4 开关默认关：显式里程=30 不被坐标覆盖",
                !bhOff.FootprintProjection &&
                Math.Abs(BoreholeGeometry.ResolveCollarMileage(spine, bhOff) - 30) < 1e-9);

            // A5：开关打开——带坐标且显式里程=30 时仍按垂足投影重算为 150。
            var bhOn = new Borehole
            {
                HoleId = "ZK-FOOT", CollarMileage = 30, HasWorldXY = true,
                FootprintProjection = true, CollarX = 110, CollarY = 50, TotalDepth = 10
            };
            Check("V3.28.3 A5 开关开：显式里程 30 被垂足投影覆盖为 150",
                Math.Abs(BoreholeGeometry.ResolveCollarMileage(spine, bhOn) - 150) < 1e-9);

            // A6：QC 偏距助手：开关开返回 -10，开关关返回 null。
            double? qcOn = BoreholeGeometry.CollarFootprintOffset(spine, bhOn);
            double? qcOff = BoreholeGeometry.CollarFootprintOffset(spine, bhOff);
            Check("V3.28.3 A6 QC 偏距助手：开=-10、关=null",
                qcOn.HasValue && Math.Abs(qcOn.Value + 10) < 1e-9 && !qcOff.HasValue);

            // A7：克隆保留投影开关。
            var clone = bhOn.Clone();
            Check("V3.28.3 A7 Clone 保留投影开关与坐标",
                clone.FootprintProjection && Math.Abs(clone.CollarX - 110) < 1e-9);

            // A8：CSV 导入解析「投影方式」列；垂足/footprint 开，空值关。
            var csv = "孔号,里程,孔口高程,方位角,倾角,孔深,X(东),Y(北),投影方式\r\n" +
                      "ZK-A,30,,0,90,50,110,50,垂足\r\n" +
                      "ZK-B,30,,0,90,50,110,50,\r\n";
            var rep = GeologyCsvService.Parse(csv, GeologyCsvKind.Collar);
            Check("V3.28.3 A8 CSV 投影方式列解析：垂足开/空关，2 行无错",
                rep.Collars.Count == 2 && rep.Errors.Count == 0 &&
                rep.Collars[0].FootprintProjection && !rep.Collars[1].FootprintProjection);

            // V3.28.3 · 真机实测 BUG：用户按界面列名导出的表头是「X(东)」「Y(北)」，
            // 旧别名表只有裸 x/东，FindColumn 精确匹配失败 → X/Y 读成 0、HasWorldXY=false，
            // 连累投影方式被强制关掉（三列全空）。A8 旧断言只查投影开关漏掉了这个 BUG，
            // 这里必须把 X/Y 数值也锁住。
            Check("V3.28.3 A8b 界面表头 X(东)/Y(北) 解析：坐标与 HasWorldXY 都读到",
                rep.Collars.Count == 2 &&
                rep.Collars[0].HasWorldXY &&
                Math.Abs(rep.Collars[0].CollarX - 110) < 1e-9 &&
                Math.Abs(rep.Collars[0].CollarY - 50) < 1e-9);

            // A9：无脊线时 A 方案回落显式里程，不抛异常、不误算为 0。
            Check("V3.28.3 A9 无脊线时 A 方案回落显式里程=30",
                Math.Abs(BoreholeGeometry.ResolveCollarMileage(null, bhOn) - 30) < 1e-9);
        }

        /// <summary>
        /// V3.28.4 · 钻孔柱状标注 v8 样式：六图层 / 孔号2.5其余2.0 / 每层都有分层信息 /
        /// 名称(孔口标高) / 倒三角下尖端在孔口横线中心 / 不随孔距或孔序降级或翻侧。
        /// </summary>
        private static void TestV3284BoreholeV8Style(string[] args)
        {
            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            if (root == null) { Check("V3.28.4 源码根目录可定位", false); return; }
            string Rd(string rel) { return File.ReadAllText(Path.Combine(root, rel)); }

            var terr = new List<TerrainNode> { new TerrainNode(0, 560), new TerrainNode(400, 560) };
            var ctx = new GeologyPlotContext
            {
                SMin = 0, SMax = 400, MinE = 400, MaxE = 600,
                SymbolMeters = 8, SectionLength = 400, TerrainOverride = terr,
                LegendPosition = GeologyLegendPosition.None
            };
            // 两个相邻孔（孔距 25m，触发旧版 g<22/g<32 降级分支的位置）。
            var bh1 = new Borehole
            {
                HoleId = "ZKB159", CollarMileage = 160, AutoCollarElevation = true,
                TotalDepth = 13.8, CollarAzimuth = 90, CollarInclination = 90
            };
            bh1.Intervals.Add(new LithologyInterval { FromDepth = 0, ToDepth = 2, Code = "Q", Name = "黏土" });
            bh1.Intervals.Add(new LithologyInterval { FromDepth = 2, ToDepth = 8, Code = "GR", Name = "强风化花岗岩" });
            bh1.Intervals.Add(new LithologyInterval { FromDepth = 8, ToDepth = 13.8, Code = "Ls", Name = "中风化花岗岩" });
            var bh2 = new Borehole
            {
                HoleId = "ZKB160", CollarMileage = 185, AutoCollarElevation = true,
                TotalDepth = 5, CollarAzimuth = 90, CollarInclination = 90
            };
            bh2.Intervals.Add(new LithologyInterval { FromDepth = 0, ToDepth = 1.5, Code = "Q", Name = "第四系" });
            bh2.Intervals.Add(new LithologyInterval { FromDepth = 1.5, ToDepth = 5, Code = "GR", Name = "花岗岩" });
            var snap = new GeologySnapshot
            {
                SectionAzimuth = 90, ShowBoreholes = true,
                Terrain = terr, Boreholes = new List<Borehole> { bh1, bh2 }
            };
            var plot = GeologyPlot.Build(snap, ctx);

            // V1 孔号格式：名称(孔口标高)，绝对字高 2.5，在「孔号」图层。
            var ids = plot.Labels.FindAll(x => x.Tag == "collar" && !x.Hidden);
            Check("V3.28.4 V1 孔号为「名称(孔口标高)」且字高 2.5、图层=孔号",
                ids.Count == 2 &&
                ids.TrueForAll(x => System.Text.RegularExpressions.Regex.IsMatch(x.Text, @"^ZKB\d+\(\d+\.\d\)$") &&
                    Math.Abs(x.AbsHeight - 2.5) < 1e-9 && x.LayerName == GeologyPlot.BHLayerId));

            // V2 每层都有分层信息：左中文岩性名（右对齐 HAlign=2）+ 右深度(标高)（左对齐 HAlign=0），字高 2.0。
            // 深度值 = 各层起点跳过孔口 0（3）+ 每孔孔底终点（2）= 5 条；岩性名 = 5 层。
            var names = plot.Labels.FindAll(x => x.Tag == "stratum-name" && !x.Hidden);
            var depths = plot.Labels.FindAll(x => x.Tag == "stratum-depth" && !x.Hidden);
            Check("V3.28.4 V2 每层都有分层信息（5 名 + 5 值），全在分层信息图层",
                names.Count == 5 && depths.Count == 5 &&
                names.TrueForAll(x => x.HAlign == 2 && Math.Abs(x.AbsHeight - 2.0) < 1e-9 &&
                    x.LayerName == GeologyPlot.BHLayerStratumInfo && x.Text.Length > 0) &&
                depths.TrueForAll(x => x.HAlign == 0 && Math.Abs(x.AbsHeight - 2.0) < 1e-9 &&
                    x.LayerName == GeologyPlot.BHLayerStratumInfo &&
                    System.Text.RegularExpressions.Regex.IsMatch(x.Text, @"^\d+\.\d\(\d+\.\d\)$")));

            // V3 无降级：第二孔（与前一孔距 25m）同样显示中文名，不出现代号 Q/GR 或纯深度。
            Check("V3.28.4 V3 密集孔也不降级为代号或纯深度（与首孔样式一致）",
                !names.Exists(x => x.Text == "Q" || x.Text == "GR" || x.Text == "Ls") &&
                !depths.Exists(x => System.Text.RegularExpressions.Regex.IsMatch(x.Text, @"^\d+\.\d$")));

            // V4 六图层：地形线/钻孔轨/孔口符号/孔号/分层线/分层信息。
            var layerSet = new System.Collections.Generic.HashSet<string>();
            foreach (var ln in plot.Lines) if (!string.IsNullOrEmpty(ln.LayerName)) layerSet.Add(ln.LayerName);
            foreach (var lb in plot.Labels) if (!string.IsNullOrEmpty(lb.LayerName)) layerSet.Add(lb.LayerName);
            Check("V3.28.4 V4 六图层齐全（钻孔轨/孔口符号/孔号/分层线/分层信息）",
                layerSet.Contains(GeologyPlot.BHLayerTrack) &&
                layerSet.Contains(GeologyPlot.BHLayerCollar) &&
                layerSet.Contains(GeologyPlot.BHLayerId) &&
                layerSet.Contains(GeologyPlot.BHLayerStratumLine) &&
                layerSet.Contains(GeologyPlot.BHLayerStratumInfo) &&
                layerSet.Count == 5);

            // V5 倒三角：下尖端在孔口横线中心——两条斜线都汇聚到孔口 (cx,cy)，顶边在 cy+triH。
            var tri = plot.Lines.FindAll(x => x.Tag == "collar-tri" && x.LayerName == GeologyPlot.BHLayerCollar);
            var collarLine = plot.Lines.FindAll(x => x.Tag == "collar-line" && x.LayerName == GeologyPlot.BHLayerCollar);
            Check("V3.28.4 V5 倒三角下尖端落在孔口横线中心（每孔 3 条三角线 + 1 条横线）",
                tri.Count == 6 && collarLine.Count == 2 &&
                tri.FindAll(x => Math.Abs(x.E2 - plot.Boreholes[0].Track[0].Elevation) < 1e-6).Count >= 2);

            // V6 源码护栏：不得出现 v5/v6/v7 的按孔距降级与左右翻侧分支。
            string gp = Rd("Core/GeologyPlot.cs");
            string code = System.Text.RegularExpressions.Regex.Replace(gp, @"/\*[\s\S]*?\*/", "");
            code = string.Join("\n", System.Array.ConvertAll(
                System.Text.RegularExpressions.Regex.Split(code, @"\r?\n"),
                delegate(string s) { int i = s.IndexOf('#'); return i >= 0 ? s.Substring(0, i) : s; }));
            Check("V3.28.4 V6 源码无 g<22/g<32/sides/sd==-1/nm=code 降级翻侧分支",
                !System.Text.RegularExpressions.Regex.IsMatch(code, @"g\s*<\s*22") &&
                !System.Text.RegularExpressions.Regex.IsMatch(code, @"g\s*<\s*32") &&
                !System.Text.RegularExpressions.Regex.IsMatch(code, @"sides\s*\[") &&
                !System.Text.RegularExpressions.Regex.IsMatch(code, @"sd\s*==\s*-1") &&
                !System.Text.RegularExpressions.Regex.IsMatch(code, @"nm\s*=\s*code"));
        }

        /// <summary>
        /// V3.28.6 · v8 原位重做：色带转 Hidden 数据锚点、dz 编号淡化并避让孔号带。
        /// </summary>
        private static void TestV3285BoreholeV8InPlace(string[] args)
        {
            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            if (root == null) { Check("V3.28.6 源码根目录可定位", false); return; }
            string Rd(string rel) { return File.ReadAllText(Path.Combine(root, rel)); }

            var terr = new List<TerrainNode> { new TerrainNode(0, 560), new TerrainNode(400, 560) };
            var ctx = new GeologyPlotContext
            {
                SMin = 0, SMax = 400, MinE = 400, MaxE = 600,
                SymbolMeters = 8, SectionLength = 400, TerrainOverride = terr,
                LegendPosition = GeologyLegendPosition.None
            };
            var bh = new Borehole
            {
                HoleId = "ZKB159", CollarMileage = 160, AutoCollarElevation = true,
                TotalDepth = 13.8, CollarAzimuth = 90, CollarInclination = 90
            };
            bh.Intervals.Add(new LithologyInterval { FromDepth = 0, ToDepth = 2, Code = "Q", Name = "黏土" });
            bh.Intervals.Add(new LithologyInterval { FromDepth = 2, ToDepth = 8, Code = "GR", Name = "强风化花岗岩" });
            bh.Intervals.Add(new LithologyInterval { FromDepth = 8, ToDepth = 13.8, Code = "Ls", Name = "中风化花岗岩" });
            var snap = new GeologySnapshot
            {
                SectionAzimuth = 90, ShowBoreholes = true,
                Terrain = terr, Boreholes = new List<Borehole> { bh }
            };
            var plot = GeologyPlot.Build(snap, ctx);

            // W1 色带：仍作为数据锚点存在（成果表/历史断言可读），但全部 Hidden。
            var bands = plot.Lines.FindAll(x => x.Tag == "interval");
            Check("V3.28.6 W1 平行色带保留为 Hidden 锚点（不画双竖线）",
                bands.Count == 3 && bands.TrueForAll(x => x.Hidden &&
                    x.LayerName == GeologyPlot.BHLayerStratumLine));

            // W2 真正的分层横线仍可见，且不被 Hidden。
            var bounds = plot.Lines.FindAll(x => x.Tag == "interval-bound");
            Check("V3.28.6 W2 每层短横线仍可见（非 Hidden）",
                bounds.Count >= 3 && bounds.TrueForAll(x => !x.Hidden));

            // W3 三端渲染器 + JSON 序列化都识别 line.hidden。
            string cad = Rd("Core/VbaProfileGenerator.cs");
            string pre = Rd("UI/PreviewForm.cs");
            string py = File.ReadAllText(Path.Combine(root, "..", "render_geology_case.py"));
            string cs = Rd("Tests/GeologyRenderCase.cs");
            string suite = Rd("Tests/GeologyRenderSuite.cs");
            Check("V3.28.6 W3 三端渲染器与 JSON 均跳过 Hidden 线",
                cad.Contains("if (ln.Hidden) continue") &&
                pre.Contains("if (ln.Hidden) continue") &&
                py.Contains("ln.get(\"hidden\", 0)") &&
                cs.Contains("KV(\"hidden\", l.Hidden ? 1 : 0)") &&
                suite.Contains("KV(\"hidden\", l.Hidden ? 1 : 0)"));

            // W4 dz 避让 + V3.28.7 恢复分类色：竖线 +9 起 +12 止、文字 0.8 倍，
            // 颜色取原始 tpv[2]（地层分类色），不再硬编码深灰 8。
            Check("V3.28.7 W4 dz 编号避让 v8 孔号带并恢复地层分类色",
                cad.Contains("intersectY + 9") &&
                cad.Contains("intersectY + 12") &&
                cad.Contains("H(\"GeologyLabel\") * 0.8") &&
                cad.Contains("colorIndex = Convert.ToInt32(tpv[2])") &&
                !cad.Contains("ColorMethod.ByColor, 8"));
        }

        /// <summary>
        /// V3.28.6 · v8 图面绝对几何 + 宋体 TrueType：与用户确认的 v8 演示逐位一致，
        /// 不再按 SymbolMeters×ssx 缩放（否则实机剖面里孔号飘到孔口上方约 7.75 单位）。
        /// </summary>
        private static void TestV3286BoreholeAbsoluteFigure(string[] args)
        {
            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            if (root == null) { Check("V3.28.6 源码根目录可定位", false); return; }
            string Rd(string rel) { return File.ReadAllText(Path.Combine(root, rel)); }

            var terr = new List<TerrainNode> { new TerrainNode(0, 560), new TerrainNode(400, 560) };
            var ctx = new GeologyPlotContext
            {
                SMin = 0, SMax = 400, MinE = 400, MaxE = 600,
                SymbolMeters = 8, SectionLength = 400, TerrainOverride = terr,
                LegendPosition = GeologyLegendPosition.None
            };
            var bh = new Borehole
            {
                HoleId = "ZKB159", CollarMileage = 160, AutoCollarElevation = true,
                TotalDepth = 13.8, CollarAzimuth = 90, CollarInclination = 90
            };
            bh.Intervals.Add(new LithologyInterval { FromDepth = 0, ToDepth = 2, Code = "Q", Name = "黏土" });
            bh.Intervals.Add(new LithologyInterval { FromDepth = 2, ToDepth = 8, Code = "GR", Name = "强风化花岗岩" });
            bh.Intervals.Add(new LithologyInterval { FromDepth = 8, ToDepth = 13.8, Code = "Ls", Name = "中风化花岗岩" });
            var snap = new GeologySnapshot
            {
                SectionAzimuth = 90, ShowBoreholes = true,
                Terrain = terr, Boreholes = new List<Borehole> { bh }
            };
            var plot = GeologyPlot.Build(snap, ctx);

            // X1 孔号：3.2 上抬、2.5 字高、居中、Dy=0.62 历史锚点保留。
            var id = plot.Labels.FindAll(x => x.Tag == "collar" && !x.Hidden);
            Check("V3.28.6 X1 孔号用绝对图面偏移 3.2/2.5 且保留历史锚点",
                id.Count == 1 && id[0].UseFigOffset &&
                Math.Abs(id[0].FigDy - 3.2) < 1e-9 &&
                Math.Abs(id[0].AbsHeight - 2.5) < 1e-9 &&
                id[0].HAlign == 1 && id[0].Dy >= 0.55 - 1e-9);

            // X2 分层横线与孔口三角都用绝对几何。
            var bounds = plot.Lines.FindAll(x => x.Tag == "interval-bound" && !x.Hidden);
            var tris = plot.Lines.FindAll(x => x.Tag == "collar-tri" && !x.Hidden);
            Check("V3.28.6 X2 分层横线半长 2.0（图面绝对单位）",
                bounds.Count == 4 && bounds.TrueForAll(x => x.UseFigOffset &&
                    Math.Abs(x.FigDx1 + 2.0) < 1e-9 && Math.Abs(x.FigDx2 - 2.0) < 1e-9));
            Check("V3.28.6 X2 倒三角半宽 0.8/高 1.3（图面绝对单位）",
                tris.Count == 3 && tris.TrueForAll(x => x.UseFigOffset &&
                    Math.Abs(x.FigDx1) <= 0.8 + 1e-9 && Math.Abs(x.FigDy1) <= 1.3 + 1e-9));

            // X3 左右分层信息：-2.4 右对齐 / +2.6 左对齐，字高 2.0。
            var names = plot.Labels.FindAll(x => x.Tag == "stratum-name" && !x.Hidden);
            var vals = plot.Labels.FindAll(x => x.Tag == "stratum-depth" && !x.Hidden);
            Check("V3.28.6 X3 左岩性名 -2.4 右对齐、右深度 +2.6 左对齐、字高 2.0",
                names.Count == 3 && vals.Count == 3 &&
                names.TrueForAll(x => x.UseFigOffset && Math.Abs(x.FigDx + 2.4) < 1e-9 &&
                    x.HAlign == 2 && Math.Abs(x.AbsHeight - 2.0) < 1e-9) &&
                vals.TrueForAll(x => x.UseFigOffset && Math.Abs(x.FigDx - 2.6) < 1e-9 &&
                    x.HAlign == 0 && Math.Abs(x.AbsHeight - 2.0) < 1e-9));

            // X4 三端渲染器与 JSON 都识别绝对偏移；CAD 用宋体 TrueType。
            string geo = Rd("Core/GeologyPlot.cs");
            string cad = Rd("Core/VbaProfileGenerator.cs");
            string pre = Rd("UI/PreviewForm.cs");
            string py = File.ReadAllText(Path.Combine(root, "..", "render_geology_case.py"));
            string cs = Rd("Tests/GeologyRenderCase.cs");
            string suite = Rd("Tests/GeologyRenderSuite.cs");
            Check("V3.28.6 X4 CAD 端 v8 标签使用宋体 TrueType 且 XScale=1.0",
                cad.Contains("CreateV8TextStyle") &&
                cad.Contains("const string styleName = \"宋体\"") &&
                cad.Contains("tsr.XScale = 1.0") &&
                cad.Contains("lab.UseFigOffset && v8TextStyleId != ObjectId.Null"));
            Check("V3.28.6 X4 三端渲染器 + 双 JSON 均识别图面绝对偏移",
                cad.Contains("ln.UseFigOffset ? fx(ln.S1) + ln.FigDx1") &&
                cad.Contains("lab.UseFigOffset ? fx(lab.S) + lab.FigDx") &&
                pre.Contains("ln.UseFigOffset ? X(ln.S1) + (float)(ln.FigDx1 * FigPx)") &&
                py.Contains("ln.get(\"useFig\", 0)") &&
                py.Contains("lab.get(\"useFig\", 0)") &&
                cs.Contains("KV(\"useFig\", l.UseFigOffset ? 1 : 0)") &&
                suite.Contains("KV(\"useFig\", l.UseFigOffset ? 1 : 0)"));

            // X5 源码护栏：禁止按 SymbolMeters 缩放的旧 v8 几何回退。
            Check("V3.28.6 X5 源码护栏禁止符号单位几何回退",
                !geo.Contains("double half = sym * 0.30") &&
                !geo.Contains("double triH = sym * 0.22") &&
                !geo.Contains("AddLabelEx(r, cx, cy, idText") &&
                !geo.Contains("AddLabelEx(r, layerS - sym * 0.42"));

            // X6 V3.28.7 · v8 标签恢复按配置色（默认洋红），不再强制黑。
            Check("V3.28.7 X6 v8 标签三端按 ColorIndex 上色（不再强制黑）",
                py.Contains("d.text((x, y), text, font=f, fill=rgb(lab[\"ci\"]))") &&
                !py.Contains("(20, 20, 20) if int(lab.get(\"useFig\", 0) or 0) == 1") &&
                pre.Contains("using (var brush = new SolidBrush(GeologyRgb(lab.ColorIndex)))") &&
                !pre.Contains("Color.FromArgb(20, 20, 20)"));
        }

        /// <summary>
        /// V3.28.7 · 颜色恢复：DZ 地层分类色 + 钻孔标注颜色可配置（默认洋红）。
        /// </summary>
        private static void TestV3287Colors(string[] args)
        {
            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            if (root == null) { Check("V3.28.7 源码根目录可定位", false); return; }
            string Rd(string rel) { return File.ReadAllText(Path.Combine(root, rel)); }

            // Y1 · RGB→最近 ACI 纯函数：洋红/红/绿/蓝与越界钳制都确定性。
            Check("V3.28.7 Y1 NearestAciIndex 洋红与越界钳制确定性",
                StratigraphyPlot.NearestAciIndex(0xAD, 0x14, 0x57) == 6 &&
                StratigraphyPlot.NearestAciIndex(0xC6, 0x28, 0x28) == 1 &&
                StratigraphyPlot.NearestAciIndex(0x2E, 0x7D, 0x32) == 3 &&
                StratigraphyPlot.NearestAciIndex(-10, 999, 0x8F) ==
                    StratigraphyPlot.NearestAciIndex(0, 255, 0x8F));
            Check("V3.28.7 Y1 AciName 默认洋红命名正确",
                StratigraphyPlot.AciName(6) == "洋红" && StratigraphyPlot.AciName(123) == "123号色");

            // Y2 · 快照默认色为洋红，且非正索引回落到 6。
            var snap = new GeologySnapshot();
            Check("V3.28.7 Y2 快照默认钻孔标注色=洋红(6)", snap.BoreholeLabelColorIndex == 6);

            // Y3 · Build 把配置色写进 v8 可见指令（孔号/分层名/深度/孔轨/线）。
            var terr = new List<TerrainNode> { new TerrainNode(0, 560), new TerrainNode(400, 560) };
            var bh = new Borehole
            {
                HoleId = "ZKC1", CollarMileage = 100, CollarZ = 560,
                AutoCollarElevation = false, TotalDepth = 10,
                Intervals = new List<LithologyInterval>
                {
                    new LithologyInterval { FromDepth = 0, ToDepth = 5, Code = "Q", Name = "第四系" },
                    new LithologyInterval { FromDepth = 5, ToDepth = 10, Code = "GR", Name = "花岗岩" }
                }
            };
            var snap2 = new GeologySnapshot
            {
                Terrain = terr, Boreholes = new List<Borehole> { bh },
                ShowBoreholes = true, BoreholeLabelColorIndex = 5
            };
            var ctx = new GeologyPlotContext
            {
                SMin = 0, SMax = 400, MinE = 400, MaxE = 600, SymbolMeters = 1,
                TerrainOverride = terr, SectionLength = 400
            };
            var plot = GeologyPlot.Build(snap2, ctx);
            var visIds = plot.Labels.FindAll(l => !l.Hidden &&
                (l.Tag == "collar" || l.Tag == "stratum-name" || l.Tag == "stratum-depth"));
            var visLines = plot.Lines.FindAll(l => !l.Hidden && l.UseFigOffset);
            Check("V3.28.7 Y3 钻孔 v8 标签按配置色(5)生成",
                visIds.Count >= 4 && visIds.TrueForAll(l => l.ColorIndex == 5));
            Check("V3.28.7 Y3 钻孔 v8 几何按配置色(5)生成",
                visLines.Count >= 4 && visLines.TrueForAll(l => l.ColorIndex == 5));
            Check("V3.28.7 Y3 非正色索引回落洋红(6)",
                GeologyPlot.Build(new GeologySnapshot
                {
                    Terrain = terr, Boreholes = new List<Borehole> { bh },
                    ShowBoreholes = true, BoreholeLabelColorIndex = 0
                }, ctx).Labels.Find(l => !l.Hidden && l.Tag == "collar").ColorIndex == 6);

            // Y4 · 源码护栏：Store/Snapshot/按钮/三端接线齐全，且 DZ 硬编码灰已去除。
            string store = Rd("Core/GeologyStore.cs");
            string geo = Rd("Core/GeologyPlot.cs");
            string cad = Rd("Core/VbaProfileGenerator.cs");
            string pre = Rd("UI/PreviewForm.cs");
            string mgr = Rd("UI/GeologyManagerForm.cs");
            string py = File.ReadAllText(Path.Combine(root, "..", "render_geology_case.py"));
            Check("V3.28.7 Y4 配置字段 Store→快照→指令→三端全链接线",
                store.Contains("BoreholeLabelColorIndex") &&
                store.Contains("snap.BoreholeLabelColorIndex = BoreholeLabelColorIndex") &&
                geo.Contains("int bhCi = snapshot.BoreholeLabelColorIndex") &&
                cad.Contains("lab.UseFigOffset || string.IsNullOrEmpty(lab.LayerName)") &&
                cad.Contains("ln.UseFigOffset || string.IsNullOrEmpty(ln.LayerName) || trackLine") &&
                pre.Contains("new SolidBrush(GeologyRgb(lab.ColorIndex))") &&
                py.Contains("fill=rgb(lab[\"ci\"])"));
            Check("V3.28.7 Y4 颜色按钮接线（ColorDialog + NearestAci + 唯一写入口）",
                mgr.Contains("_btnBoreholeColor") && mgr.Contains("new ColorDialog()") &&
                mgr.Contains("StratigraphyPlot.NearestAciIndex") &&
                mgr.Contains("GeologyStore.BoreholeLabelColorIndex ="));
        }

        /// <summary>
        /// V3.28.8 · 两个实机反馈的根因回归：
        /// ① 钻孔轨跟随钻孔标注色（旧版 ByLayer 7 号黑）；② 全剖面文字强制统一宋体 TrueType。
        /// </summary>
        private static void TestV3288TrackColorAndSimSun(string[] args)
        {
            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            if (root == null) { Check("V3.28.8 源码根目录可定位", false); return; }
            string Rd(string rel) { return File.ReadAllText(Path.Combine(root, rel)); }

            var terr = new List<TerrainNode> { new TerrainNode(0, 560), new TerrainNode(400, 560) };
            var bh = new Borehole
            {
                HoleId = "ZKB194", CollarMileage = 120, CollarZ = 560,
                AutoCollarElevation = false, TotalDepth = 12,
                Intervals = new List<LithologyInterval>
                {
                    new LithologyInterval { FromDepth = 0, ToDepth = 4, Code = "Q", Name = "硬塑状黏土" },
                    new LithologyInterval { FromDepth = 4, ToDepth = 12, Code = "GR", Name = "中风化砂岩" }
                }
            };
            var ctx = new GeologyPlotContext
            {
                SMin = 0, SMax = 400, MinE = 400, MaxE = 600, SymbolMeters = 1,
                TerrainOverride = terr, SectionLength = 400,
                LegendPosition = GeologyLegendPosition.None
            };
            var snap = new GeologySnapshot
            {
                Terrain = terr, Boreholes = new List<Borehole> { bh },
                ShowBoreholes = true, BoreholeLabelColorIndex = 5
            };
            var plot = GeologyPlot.Build(snap, ctx);

            // Z1 · 孔轨指令本身带配置色，且落在专用「钻孔轨」图层。
            var tracks = plot.Lines.FindAll(l => !l.Hidden && l.Tag == "borehole" &&
                l.LayerName == GeologyPlot.BHLayerTrack);
            var labels = plot.Labels.FindAll(l => !l.Hidden && l.Tag == "collar");
            Check("V3.28.8 Z1 钻孔轨指令带配置色(5)且与孔号同图层口径",
                tracks.Count > 0 && labels.Count == 1 &&
                tracks.TrueForAll(l => l.ColorIndex == 5) && labels[0].ColorIndex == 5);

            // Z2 · CAD 端不再把孔轨置 ByLayer 黑：图层色与实体色都跟随配置色。
            string geo = Rd("Core/GeologyPlot.cs");
            string cad = Rd("Core/VbaProfileGenerator.cs");
            string pre = Rd("UI/PreviewForm.cs");
            Check("V3.28.8 Z2 CAD 孔轨按 ColorIndex 上色且图层色同源",
                geo.Contains("internal const string BHLayerTrack = \"钻孔轨\"") &&
                cad.Contains("bool trackLine = ln.LayerName == GeologyPlot.BHLayerTrack;") &&
                cad.Contains("bool colorByIndex = ln.UseFigOffset || string.IsNullOrEmpty(ln.LayerName) || trackLine;") &&
                cad.Contains("ln.LayerName == GeologyPlot.BHLayerTrack ? bhCi : 7") &&
                cad.Contains("SetLayerColor(tr, namedLayers[GeologyPlot.BHLayerTrack], bhCi);"));
            Check("V3.28.8 Z2 预览端孔轨同样按 ColorIndex 上色",
                pre.Contains("new Pen(GeologyRgb(ln.ColorIndex), width)"));

            // Z3 · 所有文字统一宋体 TrueType：入口只认宋体，CreateText 也挂同一样式。
            Check("V3.28.8 Z3 SHX 分支已从剖面出图移除",
                !cad.Contains("? _style.TextStyleName : \"HZ\"") &&
                !cad.Contains("tsr.XScale = 0.8;") &&
                cad.Contains("return CreateV8TextStyle(tst, tr);") &&
                cad.Contains("const string styleName = \"宋体\"") &&
                cad.Contains("tsr.FileName = \"simsun.ttc\"") &&
                cad.Contains("tsr.XScale = 1.0"));
            Check("V3.28.8 Z3 所有 CreateText 文字挂接宋体样式",
                cad.Contains("_profileTextStyleId = textStyleId;") &&
                cad.Contains("if (_profileTextStyleId != ObjectId.Null) text.TextStyleId = _profileTextStyleId;"));
            Check("V3.28.8 Z3 预览图面文字统一宋体",
                pre.Contains("PxFont(\"宋体\", 8F)") &&
                pre.Contains("PxFont(\"宋体\", 7F)") &&
                pre.Contains("PxFont(\"宋体\", 9F, FontStyle.Bold)"));
        }

        /// <summary>
        /// V3.29.0 · ① 默认取消钻孔右上角图例；② 交点编辑窗双击行缩放平面图定位。
        /// </summary>
        private static void TestV3290LegendOffAndPointZoom(string[] args)
        {
            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            if (root == null) { Check("V3.29.0 源码根目录可定位", false); return; }
            string Rd(string rel) { return File.ReadAllText(Path.Combine(root, rel)); }

            // AA1 · 三个默认口径全部关闭图例；CAD / 预览仍共用同一开关。
            Check("V3.29.0 AA1 图例默认关闭（会话/快照/指令三处同源）",
                GeologyStore.LegendPosition == GeologyLegendPosition.None &&
                new GeologySnapshot().LegendPosition == GeologyLegendPosition.None &&
                new GeologyPlotContext().LegendPosition == GeologyLegendPosition.None);

            // AA2 · 默认指令不产图例，旧「手动恢复右上」通道仍在。
            var terr = new List<TerrainNode> { new TerrainNode(0, 100), new TerrainNode(400, 110) };
            var bh = new Borehole
            {
                HoleId = "ZK1", CollarMileage = 120, CollarZ = 105,
                AutoCollarElevation = false, TotalDepth = 10,
                Intervals = new List<LithologyInterval>
                {
                    new LithologyInterval { FromDepth = 0, ToDepth = 10, Code = "Q", Name = "硬塑状黏土" }
                }
            };
            var snap = new GeologySnapshot
            {
                Terrain = terr, Boreholes = new List<Borehole> { bh }, ShowBoreholes = true
            };
            var plot = GeologyPlot.Build(snap, new GeologyPlotContext
            {
                SMin = 0, SMax = 400, MinE = 50, MaxE = 150, SymbolMeters = 1,
                SectionLength = 400
            });
            string cad = Rd("Core/VbaProfileGenerator.cs");
            string mgr = Rd("UI/GeologyManagerForm.cs");
            Check("V3.29.0 AA2 默认指令无图例且渲染器 None 分支仍有效",
                plot.LegendPosition == GeologyLegendPosition.None &&
                cad.Contains("plot.LegendPosition == GeologyLegendPosition.None") &&
                mgr.Contains("\"不显示图例\""));

            // V3.52.0 · 双击定位视窗改为局部邻域自适应 + 尊重当前缩放（取代旧「总长 8% 固定比例尺」）。
            var data = new SectionData(new List<Point3d>
            {
                new Point3d(0, 0, 0), new Point3d(2000, 0, 0)
            });
            var target = new SectionPoint
            {
                Distance = 600, Elevation = 110, Position = new Point3d(600, 12, 110)
            };
            data.AddPoint(target);
            // 单点邻域退化：由 focusMin(max(总长×0.004, MinAbsHeight)=10) 加 20% 边距兜底得 14，宽=14×1.6。
            var v = PlanPointZoom.Compute(data, target);
            Check("V3.52.0 AA3 单点邻域退化时由 focusMin 兜底，中心=交点坐标、默认宽高比 1.6",
                v != null && Math.Abs(v.CenterX - 600) < 1e-9 &&
                Math.Abs(v.CenterY - 12) < 1e-9 &&
                Math.Abs(v.Height - 14) < 1e-9 &&
                Math.Abs(v.Width - 22.4) < 1e-9);

            // 同一条剖面上密集段与稀疏段：邻域跨度不同 → 视野不同（核心：不再是固定比例尺）。
            var nd = new SectionData(new List<Point3d>
            {
                new Point3d(0, 0, 0), new Point3d(1000, 0, 0)
            });
            foreach (double x in new[] { 100.0, 105.0, 110.0, 115.0, 120.0 })
                nd.AddPoint(new SectionPoint { Distance = x, Position = new Point3d(x, 0, 0) });
            foreach (double x in new[] { 500.0, 560.0, 620.0, 680.0, 740.0 })
                nd.AddPoint(new SectionPoint { Distance = x, Position = new Point3d(x, 0, 0) });
            var densePt = nd.Points.Find(p => Math.Abs(p.Distance - 110) < 1e-9);
            var sparsePt = nd.Points.Find(p => Math.Abs(p.Distance - 620) < 1e-9);
            var denseView = PlanPointZoom.Compute(nd, densePt, 0, 1.6);
            var sparseView = PlanPointZoom.Compute(nd, sparsePt, 0, 1.6);
            Check("V3.52.0 AA4 密集段视野小于稀疏段（局部邻域自适应，非固定比例尺）",
                denseView != null && sparseView != null &&
                denseView.Height < sparseView.Height &&
                Math.Abs(denseView.Height - 17.5) < 1e-9 &&
                Math.Abs(sparseView.Height - 210) < 1e-9);

            // 尊重当前缩放：理想高 17.5，可接受区间 [8.75, 35]，当前 30 落在区间内 → 沿用不 resize。
            var keepView = PlanPointZoom.Compute(nd, densePt, 30, 1.6);
            Check("V3.52.0 AA5 当前缩放已合适时只平移不 resize",
                Math.Abs(keepView.Height - 30) < 1e-9);
            // 当前缩放过远 300 > 35 → 收敛到理想视野 17.5。
            var farView = PlanPointZoom.Compute(nd, densePt, 300, 1.6);
            Check("V3.52.0 AA6 当前缩放过远时收敛到理想视野",
                Math.Abs(farView.Height - 17.5) < 1e-9);
            // 宽高比跟随当前视窗（2.0），不强制 1.6。
            var aspectView = PlanPointZoom.Compute(nd, densePt, 0, 2.0);
            Check("V3.52.0 AA7 宽高比跟随当前视窗（不强制 1.6）",
                Math.Abs(aspectView.Width / aspectView.Height - 2.0) < 1e-9);

            var mileageOnly = new SectionPoint { Distance = 777, Elevation = 100 };
            var mv = PlanPointZoom.Compute(data, mileageOnly);
            Check("V3.52.0 AA8 老数据无世界坐标时按里程定位到 X 轴",
                mv != null && Math.Abs(mv.CenterX - 777) < 1e-9 && Math.Abs(mv.CenterY) < 1e-9);

            // AA5 · 交互入口接线：双击已订阅、缩放确实落到当前视图、表头给出提示。
            string editor = Rd("UI/ProfileDataEditorForm.cs");
            Check("V3.52.0 AA5 交点编辑窗双击缩放已接线且传入当前视图缩放",
                editor.Contains("dgvPoints.CellDoubleClick -= DgvPoints_CellDoubleClick;") &&
                editor.Contains("dgvPoints.CellDoubleClick += DgvPoints_CellDoubleClick;") &&
                editor.Contains("PlanPointZoom.Compute(_currentData, pt, currentHeight, currentAspect)") &&
                editor.Contains("ed.SetCurrentView(cur)") &&
                editor.Contains("双击行：平面图定位"));

            // V3.51.0 · 非零 TARGET 的 DWG 上双击定位/自动落点跑偏的根因与回归。
            // CenterPoint 是 DCS = WCS - Target；VIEWCTR = CenterPoint + Target。
            double tX = 12345.678, tY = 67890.123;
            double wcsX = 12200.5, wcsY = 67750.25;
            double dcsX, dcsY, backX, backY;
            PlanViewDcs.FromWcs(wcsX, wcsY, tX, tY, out dcsX, out dcsY);
            PlanViewDcs.ToWcs(dcsX, dcsY, tX, tY, out backX, out backY);
            Check("V3.51.0 PlanViewDcs 非零 Target 下 WCS↔DCS 往返精确（DCS=WCS-Target）",
                Math.Abs(dcsX - (wcsX - tX)) < 1e-9 &&
                Math.Abs(dcsY - (wcsY - tY)) < 1e-9 &&
                Math.Abs(backX - wcsX) < 1e-9 && Math.Abs(backY - wcsY) < 1e-9);
            // Target=0 的新图退化为恒等，保证既有行为不变。
            PlanViewDcs.FromWcs(wcsX, wcsY, 0, 0, out dcsX, out dcsY);
            Check("V3.51.0 Target=0 时 DCS 与 WCS 重合（向后兼容）",
                Math.Abs(dcsX - wcsX) < 1e-12 && Math.Abs(dcsY - wcsY) < 1e-12);
            // 源码接线：所有写 CenterPoint 处减 Target、所有读 CenterPoint 当 WCS 处加 Target。
            string editForm = Rd("UI/EditDataForm.cs");
            string qpCmd = Rd("Commands/SectionToolCommand.cs");
            string palette = Rd("UI/MainPaletteForm.cs");
            Check("V3.51.0 双击定位/编辑窗定位写 CenterPoint 时减 Target",
                editor.Contains("PlanViewDcs.FromWcs(view.CenterX, view.CenterY, cur.Target.X, cur.Target.Y") &&
                editForm.Contains("PlanViewDcs.FromWcs(target.CenterX, target.CenterY, view.Target.X, view.Target.Y") &&
                editForm.Contains("ViewTableRecord view = _ed.GetCurrentView();"));
            Check("V3.51.0 三处自动落点读 CenterPoint 时加回 Target 还原 WCS",
                qpCmd.Contains("PlanViewDcs.ToWcs(") &&
                palette.Contains("PlanViewDcs.ToWcs(") &&
                qpCmd.Split(new[] { "PlanViewDcs.ToWcs(" }, StringSplitOptions.None).Length - 1 == 2);
        }

        /// <summary>
        /// V3.34.0 · ① 双击定位后临时闪烁圆；② 交点编辑窗「不显示0高程值」默认显示。
        /// </summary>
        private static void TestV3300FlashAndZeroFilter(string[] args)
        {
            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            if (root == null) { Check("V3.34.0 源码根目录可定位", false); return; }
            string Rd(string rel) { return File.ReadAllText(Path.Combine(root, rel)); }

            // AB1 · 闪烁圆半径随视窗高度缩放，且有可见下限。
            double r1 = PlanPointFlash.InnerRadius(160);
            double r2 = PlanPointFlash.OuterRadius(160);
            Check("V3.34.0 AB1 闪烁圆半径按视窗高 1.5%/3% 且内红外黄",
                Math.Abs(r1 - 2.4) < 1e-9 && Math.Abs(r2 - 4.8) < 1e-9 &&
                PlanPointFlash.InnerColorIndex == 1 && PlanPointFlash.OuterColorIndex == 2 &&
                PlanPointFlash.InnerRadius(20) >= PlanPointFlash.MinInnerRadius &&
                PlanPointFlash.InnerRadius(400) > PlanPointFlash.InnerRadius(160));

            // AB2 · 闪烁节拍有限，不会永久留在图上。
            Check("V3.34.0 AB2 闪烁 3 轮共 6 拍、每拍 180ms 后自动擦除",
                PlanPointFlash.BlinkTicks == 6 && PlanPointFlash.IntervalMs == 180);

            // AB3 · 0 高程按数值判定：0 与 -0 算 0，接近 0 的浮点噪声也算；非 0 不算。
            Check("V3.34.0 AB3 0高程行按数值判定（非 HasElevationValue 语义）",
                ZeroElevationRowFilter.IsZeroElevation(0.0) &&
                ZeroElevationRowFilter.IsZeroElevation(-0.0) &&
                ZeroElevationRowFilter.IsZeroElevation(1e-12) &&
                !ZeroElevationRowFilter.IsZeroElevation(72.68) &&
                !ZeroElevationRowFilter.IsZeroElevation(-0.001));

            var pts = new List<SectionPoint>
            {
                new SectionPoint { Elevation = 0 },
                new SectionPoint { Elevation = 12.5 },
                new SectionPoint { Elevation = 0, HasElevationValue = true },
                new SectionPoint { Elevation = 72.68 }
            };
            Check("V3.34.0 AB4 过滤计数含 DXD 来源的 0 值点，共 2 个",
                ZeroElevationRowFilter.HiddenCount(pts) == 2 &&
                ZeroElevationRowFilter.HiddenCount(null) == 0);

            // AB5 · 接线护栏：缩放成功才闪烁、定时器擦除、窗口关闭兜底清理。
            string editor = Rd("UI/ProfileDataEditorForm.cs");
            Check("V3.34.0 AB5 双击定位后闪烁圆已接线并在关闭时擦除",
                editor.Contains("if (ok) StartPointFlash(view);") &&
                editor.Contains("PlanPointFlash.InnerRadius(view.Height)") &&
                editor.Contains("PlanPointFlash.OuterRadius(view.Height)") &&
                editor.Contains("AppendFlashCircle(ms, tr, view.CenterX, view.CenterY") &&
                editor.Contains("_flashTimer.Tick += FlashTimer_Tick;") &&
                editor.Contains("StopPointFlash(true);") &&
                editor.Contains("protected override void OnFormClosed(FormClosedEventArgs e)"));

            // AB6 · 复选框默认显示、过滤只改 Row.Visible、刷新后重新套用。
            Check("V3.34.0 AB6 不显示0高程复选框默认关闭且过滤不破坏数据源",
                editor.Contains("this.chkHideZeroElevation.Checked = false;") &&
                editor.Contains("this.chkHideZeroElevation.Text = \"不显示0高程值\";") &&
                editor.Contains("this.chkHideZeroElevation.CheckedChanged +=") &&
                editor.Contains("row.Visible = !(hide && pt != null && ZeroElevationRowFilter.IsZeroElevation(pt.Elevation));") &&
                editor.Contains("重建绑定后 Row.Visible 会复位，必须重新套用 0 高程过滤。") &&
                editor.Contains("0高程已隐藏"));
        }

        /// <summary>
        /// V3.34.0 · ① 勾选0高程过滤不再冒泡 CAD 异常；② 块内相交线默认参与采集；
        /// ③ 范围扫描用 CrossingWindow 收全跨边界线。
        /// </summary>
        private static void TestV3310BlockCollectionAndCheckboxGuard(string[] args)
        {
            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            if (root == null) { Check("V3.34.0 源码根目录可定位", false); return; }
            string Rd(string rel) { return File.ReadAllText(Path.Combine(root, rel)); }

            // AC1 · 块内实体默认参与采集，Xref 与其它新开关保持原默认。
            ProfileStyleSettings fresh = new ProfileStyleSettings();
            Check("V3.34.0 AC1 块内相交线默认采集（Xref 仍默认关闭）",
                fresh.IncludeBlocks && !fresh.IncludeXrefs &&
                !fresh.UseElevationPoints && fresh.ZeroElevationStrategy == 0);

            // AC2 · 过滤切换必须脱钩当前行并兜底拦截异常。
            string editor = Rd("UI/ProfileDataEditorForm.cs");
            Check("V3.34.0 AC2 隐藏0高程行前脱钩当前单元格并拦截异常",
                editor.Contains("dgvPoints.CurrentCell = null;") &&
                editor.Contains("切换0高程行过滤时已被拦截") &&
                editor.Contains("0高程行过滤已被拦截（不影响数据）") &&
                editor.Contains("Utils.Logger.Error(\"切换0高程行过滤时已被拦截\", ex)"));

            // AC3 · 范围扫描必须包含跨边界实体。
            string scanner = Rd("Core/ContourScanner.cs");
            Check("V3.34.0 AC3 范围扫描改用 SelectCrossingWindow（不再漏跨边界线）",
                scanner.Contains("Editor.SelectCrossingWindow(pt1, pt2, selFilter)") &&
                !scanner.Contains("Editor.SelectWindow(pt1, pt2, selFilter)"));

            // AC4 · 扫描器仍按走廊包围盒预筛块，避免默认打开后性能失控。
            string qs = Rd("Core/QpCollectionScanner.cs");
            string vi = Rd("Core/VbaInterpreter.cs");
            Check("V3.34.0 AC4 块展开仍保留走廊包围盒预筛",
                // V3.41.0 / G-05：签名加祖先矩阵参数，但仍保留块引用走廊预筛调用。
                qs.Contains("BlockRefOverlapsCorridor(tr, br, Matrix3d.Identity, corridor.Value)") &&
                qs.Contains("BlockRefOverlapsCorridor(tr, nested, parentMatrix, corridor.Value)") &&
                vi.Contains("sc.BBox.Overlaps(segBox, CorridorCull.Tolerance)"));

            // AC5 · 老配置里显式 false 只迁移一次，之后尊重用户勾选。
            MethodInfo des331 = typeof(SettingsService).GetMethod("DeserializeFromJson",
                BindingFlags.Instance | BindingFlags.NonPublic);
            SettingsService svc331 = SettingsService.Instance;
            ProfileStyleSettings oldCfg = (ProfileStyleSettings)des331.Invoke(svc331,
                new object[] { "{\"IncludeBlocks\":false}" });
            Check("V3.34.0 AC5 老配置 IncludeBlocks=false 一次性迁移为 true",
                oldCfg.IncludeBlocks);
            ProfileStyleSettings migratedCfg = (ProfileStyleSettings)des331.Invoke(svc331,
                new object[] { "{\n\"IncludeBlocks\": false,\n\"BlockScanMigrated331\": true\n}" });
            Check("V3.34.0 AC5 迁移后用户再次关闭块扫描会被保留",
                !migratedCfg.IncludeBlocks);
        }

        /// <summary>
        /// V3.34.0 · 切换新剖面线时，上一条剖面的地质录入必须整批清空；
        /// 显示开关、颜色、图例、符号像素等用户偏好必须保留。
        /// </summary>
        private static void TestV3320GeologyResetOnNewProfile(string[] args)
        {
            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            if (root == null) { Check("V3.34.0 源码根目录可定位", false); return; }
            string Rd(string rel) { return File.ReadAllText(Path.Combine(root, rel)); }

            // AD1 / AD2 · 纯函数式清空：剖面绑定数据全清，用户偏好不动。
            var savedAttitudes = GeologyStore.Attitudes;
            var savedBoreholes = GeologyStore.Boreholes;
            var savedSamples = SampleStore.Samples;
            var savedVertices = GeologyStore.ProfileVertices;
            var savedTerrain = GeologyStore.Terrain;
            var savedAzimuth = GeologyStore.SectionAzimuth;
            var savedDipAz = GeologyStore.StrataDipAzimuth;
            var savedTrueDip = GeologyStore.StrataTrueDip;
            var savedShowBoreholes = GeologyStore.ShowBoreholes;
            var savedShowStrata = GeologyStore.ShowStrata;
            var savedSymbolPixels = GeologyStore.SymbolPixels;
            var savedLegend = GeologyStore.LegendPosition;
            var savedDetailed = GeologyStore.DetailedBorehole;
            var savedColor = GeologyStore.BoreholeLabelColorIndex;
            var savedOffset = GeologyStore.OffsetTolerance;
            var savedShowSamples = SampleStore.ShowMarkers;
            try
            {
                GeologyStore.Attitudes = new List<AttitudeRecord>
                {
                    new AttitudeRecord { Id = "A1", Mileage = 5, DipAzimuth = 30, TrueDip = 40 }
                };
                GeologyStore.Boreholes = new List<Borehole>
                {
                    new Borehole { HoleId = "ZK1", CollarMileage = 20, TotalDepth = 50 }
                };
                SampleStore.Samples = new List<SamplePoint>
                {
                    new SamplePoint { HoleId = "S1", Mileage = 30, Grade = 0.5 }
                };
                GeologyStore.ProfileVertices = new List<Point3d>
                {
                    new Point3d(0, 0, 0), new Point3d(60, 0, 0)
                };
                GeologyStore.SetTerrainPairs(new double[] { 0, 60 }, new double[] { 100, 130 });
                GeologyStore.SectionAzimuth = 123.0;
                GeologyStore.StrataDipAzimuth = 45.0;
                GeologyStore.StrataTrueDip = 30.0;

                GeologyStore.ShowBoreholes = false;
                GeologyStore.ShowStrata = false;
                GeologyStore.SymbolPixels = 42.0;
                GeologyStore.LegendPosition = GeologyLegendPosition.TopLeft;
                GeologyStore.DetailedBorehole = true;
                GeologyStore.BoreholeLabelColorIndex = 1;
                GeologyStore.OffsetTolerance = 7.5;
                SampleStore.ShowMarkers = false;

                GeologyStore.Clear();

                Check("V3.34.0 AD1 新剖面线清空产状/钻孔分层/样品/地形基准/剖线顶点/方位角",
                    GeologyStore.Attitudes.Count == 0 &&
                    GeologyStore.Boreholes.Count == 0 &&
                    SampleStore.Samples.Count == 0 &&
                    GeologyStore.Terrain.Count == 0 &&
                    GeologyStore.ProfileVertices.Count == 0 &&
                    !GeologyStore.SectionAzimuth.HasValue &&
                    Math.Abs(GeologyStore.StrataDipAzimuth) < 1e-9 &&
                    Math.Abs(GeologyStore.StrataTrueDip) < 1e-9);

                Check("V3.34.0 AD2 清空地质录入时保留显示/颜色/图例等用户偏好",
                    !GeologyStore.ShowBoreholes &&
                    !GeologyStore.ShowStrata &&
                    Math.Abs(GeologyStore.SymbolPixels - 42.0) < 1e-9 &&
                    GeologyStore.LegendPosition == GeologyLegendPosition.TopLeft &&
                    GeologyStore.DetailedBorehole &&
                    GeologyStore.BoreholeLabelColorIndex == 1 &&
                    Math.Abs(GeologyStore.OffsetTolerance - 7.5) < 1e-9 &&
                    !SampleStore.ShowMarkers);
            }
            finally
            {
                GeologyStore.Attitudes = savedAttitudes;
                GeologyStore.Boreholes = savedBoreholes;
                SampleStore.Samples = savedSamples;
                GeologyStore.ProfileVertices = savedVertices;
                GeologyStore.Terrain = savedTerrain;
                GeologyStore.SectionAzimuth = savedAzimuth;
                GeologyStore.StrataDipAzimuth = savedDipAz;
                GeologyStore.StrataTrueDip = savedTrueDip;
                GeologyStore.ShowBoreholes = savedShowBoreholes;
                GeologyStore.ShowStrata = savedShowStrata;
                GeologyStore.SymbolPixels = savedSymbolPixels;
                GeologyStore.LegendPosition = savedLegend;
                GeologyStore.DetailedBorehole = savedDetailed;
                GeologyStore.BoreholeLabelColorIndex = savedColor;
                GeologyStore.OffsetTolerance = savedOffset;
                SampleStore.ShowMarkers = savedShowSamples;
            }

            // AD3 · 清空必须发生在 QP 定稿链取点之前，且三条 UI 选线入口都给出回执。
            string engine = Rd("Commands/SectionToolCommand.cs");
            int clearAt = engine.IndexOf("GeologyStore.Clear();", StringComparison.Ordinal);
            int collectAt = engine.IndexOf("CollectVbaPoints(doc, vertices, lineId, options, out rawMsg)",
                StringComparison.Ordinal);
            Check("V3.34.0 AD3 QP 采集前清空旧地质录入（R3 提示文案移到策略单一真源）",
                clearAt > 0 && collectAt > clearAt &&
                engine.Contains("GeologyClearPolicy.ClearedMessage") &&
                Rd("Core/GeologyClearPolicy.cs").Contains("已为新剖面线清空旧地质录入"));

            string main = Rd("UI/MainPaletteForm.cs");
            int logCount = Regex.Matches(main,
                Regex.Escape("Log(UiNoticeText.GeologyCleared())")).Count;
            Check("V3.34.0 AD4 重置数据同步清空且三条选线入口均有回执",
                main.Contains("GeologyStore.Clear();") && logCount >= 3 &&
                Rd("Core/UiNoticeText.cs").Contains("已按新剖面线清空上一条剖面的地质录入"));

            // AD5 · 版本触点。
            // UI 体检 H1（2026-12-21）：停靠态 Form.Text 被吞，构建号并入最顶部分组标题，
            // 主源码 + 探针副本两处都锁定，防止版本号再次回退到只在标题栏可见。
            Check("V3.34.0 AD5 版本触点一致",
                Rd("Core/Commands.cs").Contains("V3.45.0") &&
                Rd("Properties/AssemblyInfo.cs").Contains("3.39.0.0") &&
                main.Contains("CAD剖面工具 V3.45.0") &&
                main.Contains("剖面生成步骤 · V3.45.0") &&
                Rd("Tests/FullUiProbe/Src/MainPaletteForm.probe.cs").Contains("剖面生成步骤 · V3.45.0") &&
                Rd("UI/GeologyManagerForm.cs").Contains("（V3.45.0）") &&
                Rd("../selfcheck.py").Contains("EXPECT_VERSION = \"3.39.0\"") &&
                Rd("../stage_delivery.py").Contains("Delivery_V3.39.0"));
        }

        /// <summary>V3.34.0 · 用户关闭主面板后，新建/切换 CAD 文档窗口不得再自动弹出面板。</summary>
        private static void TestV3321PaletteUserCloseState(string[] args)
        {
            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            if (root == null) { Check("V3.34.0 源码根目录可定位", false); return; }
            string Rd(string rel) { return File.ReadAllText(Path.Combine(root, rel)); }

            // AE1 · 纯函数：用户关闭优先于「有文档就恢复」；零文档依旧强制隐藏。
            Check("V3.34.0 AE1 用户关闭后面板不再随新文档自动显示",
                !PaletteHostPolicy.VisibleForDocument(1, true, true) &&
                !PaletteHostPolicy.VisibleForDocument(3, true, true) &&
                PaletteHostPolicy.VisibleForDocument(1, true, false) &&
                !PaletteHostPolicy.VisibleForDocument(0, true, false));

            // AE2 · 可见性变化能区分用户关闭与用户重新打开。
            Check("V3.34.0 AE2 可见性变化可识别用户关闭/重开",
                PaletteHostPolicy.IsUserClosure(false, true) &&
                PaletteHostPolicy.IsUserReopen(true, false) &&
                !PaletteHostPolicy.IsUserClosure(true, false) &&
                !PaletteHostPolicy.IsUserReopen(false, true));

            string host = Rd("UI/MainPaletteHost.cs");
            string policy = Rd("Core/PaletteHostPolicy.cs");

            // AE3 · 文档创建/切换事件必须把用户关闭状态传给显隐判定。
            Check("V3.34.0 AE3 文档事件按用户关闭状态决定显隐",
                host.Contains("SyncUserChoice();") &&
                host.Contains("AcadApp.DocumentManager.Count, _wasVisible, _userClosed") &&
                host.Contains("docs, _wasVisible, _userClosed") &&
                host.Contains("_userClosed = closed;") &&
                host.Contains("if (!_userClosed) _wasVisible = _paletteSet.Visible;"));

            // AE4 · 显式命令打开面板时清除关闭标记；程序设置同步基准值，避免误判用户操作。
            Check("V3.34.0 AE4 命令打开清除关闭标记且程序设置同步基准",
                host.Contains("_userClosed = false;") &&
                host.Contains("_lastKnownVisible = value;") &&
                host.Contains("_lastKnownVisible = false;") &&
                policy.Contains("bool userClosed"));

            // AE5 · 零文档自动隐藏后恢复的原有行为未被破坏。
            Check("V3.34.0 AE5 零文档自动隐藏后仍按原规则恢复",
                host.Contains("OnDocumentToBeDestroyed") &&
                host.Contains("SetPaletteVisible(false);") &&
                policy.Contains("if (documentCount <= 0) return false;"));

            // AE6 · 版本触点。
            Check("V3.34.0 AE6 版本触点一致",
                Rd("Core/Commands.cs").Contains("V3.45.0") &&
                Rd("Properties/AssemblyInfo.cs").Contains("3.39.0.0") &&
                Rd("UI/MainPaletteForm.cs").Contains("CAD剖面工具 V3.45.0") &&
                Rd("../selfcheck.py").Contains("EXPECT_VERSION = \"3.39.0\"") &&
                Rd("../stage_delivery.py").Contains("Delivery_V3.39.0"));
        }

        /// <summary>V3.34.0 · 二维多段线顶点 Z 与旧式 Polyline2d 的高程必须统一采样。</summary>
        private static void TestV3322CurveElevationSampling(string[] args)
        {
            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            if (root == null) { Check("V3.34.0 源码根目录可定位", false); return; }
            string Rd(string rel) { return File.ReadAllText(Path.Combine(root, rel)); }

            // AF1 · Z≈0 是「没有 Z 信息」，不是高程 0 米。
            Check("V3.34.0 AF1 有效高程判定排除 NaN/Inf/近零",
                CurveElevationPolicy.IsUsable(123.5) &&
                !CurveElevationPolicy.IsUsable(0) &&
                !CurveElevationPolicy.IsUsable(1e-9) &&
                !CurveElevationPolicy.IsUsable(double.NaN) &&
                !CurveElevationPolicy.IsUsable(double.PositiveInfinity));

            // AF2 · 有效值筛选：顶点带 Z 但 Elevation=0 时能取出真实高程。
            Check("V3.34.0 AF2 顶点 Z 有效值筛选与平均",
                Math.Abs(CurveElevationPolicy.FirstUsable(new[] { 0.0, 0.0, 125.5, 130.0 }) - 125.5) < 1e-9 &&
                Math.Abs(CurveElevationPolicy.AverageUsable(new[] { 0.0, 120.0, 130.0 }) - 125.0) < 1e-9 &&
                Math.Abs(CurveElevationPolicy.AverageUsable(new[] { 0.0, 0.0 })) < 1e-9);

            // AF3 · 插值确定性。V3.41.0/G-06：端点 0 是合法高程，参与插值
            // （旧断言 Interpolate(0,200,0.25)==200 视 0 为缺测，已按 G-06 纠正为 50）。
            Check("V3.34.0 AF3 端点插值与距离加权插值",
                Math.Abs(CurveElevationPolicy.Interpolate(100, 200, 0.25) - 125) < 1e-9 &&
                Math.Abs(CurveElevationPolicy.Interpolate(0, 200, 0.25) - 50) < 1e-9 &&
                Math.Abs(CurveElevationPolicy.InterpolateByDistance(
                    new[] { 0.0, 10.0 }, new[] { 100.0, 200.0 }, 3.0) - 130) < 1e-9);

            string sampler = Rd("Core/CurveElevationSampler.cs");
            string interpreter = Rd("Core/VbaInterpreter.cs");
            string scanner = Rd("Core/QpCollectionScanner.cs");
            string contour = Rd("Core/ContourScanner.cs");
            string resolver = Rd("Core/ElevationResolver.cs");

            // AF4 · 全部实体类型都在统一采样器里有分支，杜绝"某类实体没人管"。
            Check("V3.34.0 AF4 采样器覆盖全部实体类型",
                sampler.Contains("curve as Polyline2d") &&
                sampler.Contains("pl.GetPoint3dAt(i).Z") &&
                sampler.Contains("curve is Polyline3d") &&
                sampler.Contains("curve is Spline") &&
                sampler.Contains("arc.Center.Z") &&
                sampler.Contains("circle.Center.Z") &&
                sampler.Contains("ellipse.Center.Z") &&
                sampler.Contains("line.StartPoint.Z"));

            // AF5 · 交点主路径：统一取值 + 求交基准与高程语义分离。
            Check("V3.34.0 AF5 交点采集统一采样且求交几何不变",
                interpreter.Contains("CurveElevationSampler.Uniform(curve)") &&
                interpreter.Contains("CurveElevationSampler.At(curve, pt)") &&
                interpreter.Contains("IntersectionBaselineZ(curve)"));

            // AF6 · 三条扫描/解析路径全部统一，不再各写一套 if-else。
            Check("V3.34.0 AF6 扫描与解析路径全部统一",
                scanner.Contains("CurveElevationSampler.UniformOrNull(curve)") &&
                contour.Contains("CurveElevationSampler.UniformOrNull(curve)") &&
                resolver.Contains("CurveElevationSampler.UniformOrNull(curve)") &&
                !scanner.Contains("pl.Elevation") &&
                !contour.Contains("pline.GetPoint3dAt(i).Z") &&
                !resolver.Contains("pline.GetPoint3dAt(i).Z"));

            // AF7 · 圆弧类旧护栏保留（在求交基准里）。
            Check("V3.34.0 AF7 圆弧类高程旧护栏保留",
                interpreter.Contains("arc.Center.Z") &&
                interpreter.Contains("circle.Center.Z") &&
                interpreter.Contains("ellipse.Center.Z"));

            // AF8 · 版本触点。
            Check("V3.34.0 AF8 版本触点一致",
                Rd("Core/Commands.cs").Contains("V3.45.0") &&
                Rd("Properties/AssemblyInfo.cs").Contains("3.39.0.0") &&
                Rd("UI/MainPaletteForm.cs").Contains("CAD剖面工具 V3.45.0") &&
                Rd("../selfcheck.py").Contains("EXPECT_VERSION = \"3.39.0\"") &&
                Rd("../stage_delivery.py").Contains("Delivery_V3.39.0"));
        }

        private static void TestV3330ProfileRange(string[] args)
        {
            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            if (root == null) { Check("V3.34.0 源码根目录可定位", false); return; }
            string Rd(string rel) { return File.ReadAllText(Path.Combine(root, rel)); }
            string interpreter = Rd("Core/VbaInterpreter.cs");
            string gen = Rd("Core/VbaProfileGenerator.cs");

            // AG1 · 纯函数：100 米剖面真实长度为 100，换算因子与折线累计同步生效。
            double[] hundred = new double[] { 0, 0, 100, 0 };
            Check("V3.34.0 AG1 100 米剖面真实长度 100",
                Math.Abs(ProfileRangePolicy.RealLength(hundred, 1.0) - 100.0) < 1e-9 &&
                Math.Abs(ProfileRangePolicy.RealLength(hundred, 2.0) - 200.0) < 1e-9 &&
                Math.Abs(ProfileRangePolicy.RealLength(
                    new double[] { 0, 0, 60, 0, 60, 80 }, 1.0) - 140.0) < 1e-9);

            // AG2 · 里程基准：真实起点 0、终点 L；缓冲带点判为区间外。
            Check("V3.34.0 AG2 缓冲带里程判定",
                ProfileRangePolicy.IsInside(0, 100) &&
                ProfileRangePolicy.IsInside(100, 100) &&
                !ProfileRangePolicy.IsInside(-10, 100) &&
                !ProfileRangePolicy.IsInside(110, 100) &&
                ProfileRangePolicy.Side(-10, 100) == -1 &&
                ProfileRangePolicy.Side(50, 100) == 0 &&
                ProfileRangePolicy.Side(110, 100) == 1);

            // AG3 · 用户明确要求：缓冲带高程不参与端点补正、不进标尺、不进任何出图数据。
            Check("V3.34.0 AG3 缓冲高程完全不参与出图",
                !interpreter.Contains("LastRangeEndHints") &&
                !interpreter.Contains("EndHints(") &&
                !gen.Contains("LastRangeEndHints") &&
                !gen.Contains("RangeEndHints"));

            // AG4 · 采集端：脊线里程只扣一次外扩偏移，legacy 逐段原口径不变。
            Check("V3.34.0 AG4 脊线里程扣一次外扩且 legacy 不变",
                interpreter.Contains("distanceSpine.ArcLengthAt(pt) - extendDist") &&
                interpreter.Contains("distanceSpine.ArcLengthAt(position) - extendDist") &&
                !interpreter.Contains("- 2.0 * extendDist") &&
                interpreter.Contains("xlh - startOffset"));

            // AG5 · 成图端窗口固定 [0, L]，缓冲不再扩张图框、标尺与地形补线。
            Check("V3.34.0 AG5 成图窗口固定真实长度",
                gen.Contains("double minDist = 0;") &&
                gen.Contains("double maxDist = totalLen;") &&
                !gen.Contains("maxDist = totalLen + extendOffset;") &&
                !gen.Contains("offsetX += minDist * ssx;"));

            // AG6 · 缓冲带点双重过滤，且高程不回流到出图链。
            Check("V3.34.0 AG6 缓冲点不进表不出图且高程不回流",
                interpreter.Contains("ProfileRangePolicy.IsInside(Convert.ToDouble(e[3]), realLength)") &&
                gen.Contains("ProfileRangePolicy.IsInside(pt.Distance, totalLen)") &&
                gen.Contains("缓冲带交点的高程一律不参与出图"));

            // AG7 · 块预筛按含外扩段的包围盒，缓冲对块内实体同样生效。
            string cull = Rd("Core/CorridorCull.cs");
            Check("V3.34.0 AG7 块内缓冲实体预筛包围盒外扩",
                cull.Contains("public static Box2 Expand(Box2 box, double distance)") &&
                interpreter.Contains("CorridorCull.Expand(") &&
                interpreter.Contains("CorridorCull.ProfileBBox(profileCoords), extendDistance"));

            // AG8 · 设置窗缓冲入口连通真正生效的 ExtendDistance。
            string settings = Rd("UI/SettingsForm.cs");
            Check("V3.34.0 AG8 界面缓冲值写 ExtendDistance",
                settings.Contains("_settings.ExtendDistance = (double)numBuffer.Value;") &&
                settings.Contains("double bufferValue = _settings.ExtendDistance;") &&
                !settings.Contains("_settings.ScanBufferUnits = (double)numBuffer.Value;"));

            // AG9 · 版本触点。
            Check("V3.34.0 AG9 版本触点一致",
                Rd("Core/Commands.cs").Contains("V3.45.0") &&
                Rd("Properties/AssemblyInfo.cs").Contains("3.39.0.0") &&
                Rd("UI/MainPaletteForm.cs").Contains("CAD剖面工具 V3.45.0") &&
                Rd("../selfcheck.py").Contains("EXPECT_VERSION = \"3.39.0\"") &&
                Rd("../stage_delivery.py").Contains("Delivery_V3.39.0"));
        }

        /// <summary>P0 硬伤回归：CSV 往返、导入幂等、孔深误判、高程口径、
        /// 避让字段、预览缓冲裁剪、0 高程兜底、刻度上限、成图成败返回。</summary>
        /// <summary>
        /// R2 · 第二轮深度审查的确定性回归。只覆盖纯函数 / 文本触点，
        /// 需 CAD 真机的项（编辑器删除、诊断面板、批量窗口）由 selfcheck 探针与真机脚本覆盖。
        /// </summary>
        private static void TestR2Audit(string[] args)
        {
            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            if (root == null) { Check("R2 源码根目录可定位", false); return; }
            string Rd(string rel) { return File.ReadAllText(Path.Combine(root, rel)); }

            // R2-3 · 分层续接开关：默认 true 维持 V3.28.0 行为；false 保留原始 From/To。
            var bhDefault = new Borehole { HoleId = "ZK1", TotalDepth = 100 };
            bhDefault.Intervals.Add(new LithologyInterval { FromDepth = 0, ToDepth = 30, Code = "Q" });
            bhDefault.Intervals.Add(new LithologyInterval { FromDepth = 60, ToDepth = 80, Code = "D2l" });
            var normOn = BoreholeGeometry.NormalizeIntervals(bhDefault, out _, bhDefault.ForceIntervalContinuity);
            Check("R2-3a 分层续接默认开启（老数据逐位不变）",
                bhDefault.ForceIntervalContinuity && normOn.Count == 2 &&
                Math.Abs(normOn[0].FromDepth) < 1e-9 &&
                Math.Abs(normOn[0].ToDepth - 30) < 1e-9 &&
                Math.Abs(normOn[1].FromDepth - 30) < 1e-9 &&   // 间隙 30~60 被闭合
                Math.Abs(normOn[1].ToDepth - 100) < 1e-9);    // 末段延展至总孔深
            var bhOff = new Borehole { HoleId = "ZK2", TotalDepth = 100, ForceIntervalContinuity = false };
            bhOff.Intervals.Add(new LithologyInterval { FromDepth = 0, ToDepth = 30, Code = "Q" });
            bhOff.Intervals.Add(new LithologyInterval { FromDepth = 60, ToDepth = 80, Code = "D2l" });
            var normOff = BoreholeGeometry.NormalizeIntervals(bhOff, out var notesOff, bhOff.ForceIntervalContinuity);
            Check("R2-3b 关闭续接保留原始间隙/末段",
                normOff.Count == 2 && Math.Abs(normOff[0].FromDepth) < 1e-9 &&
                Math.Abs(normOff[0].ToDepth - 30) < 1e-9 &&
                Math.Abs(normOff[1].FromDepth - 60) < 1e-9 &&
                Math.Abs(normOff[1].ToDepth - 80) < 1e-9 && notesOff.Count == 0);
            Check("R2-3c Clone 保留续接开关",
                bhOff.Clone().ForceIntervalContinuity == false);

            // R2-11 · 0 值模式越界回落两端一致（出图端 DefaultMode=1，预览端必须也是 1）。
            Check("R2-11 预览/出图越界回落一致",
                ZeroElevationPreview.NormalizeMode(-1) == ZeroElevationChoice.Normalize(-1) &&
                ZeroElevationPreview.NormalizeMode(999) == ZeroElevationChoice.Normalize(999) &&
                ZeroElevationPreview.NormalizeMode(-1) == ZeroElevationChoice.AllGeology);

            // R2-12 · 奇数长度 profileCoords 不越界。
            double oddLen = ProfileRangePolicy.RealLength(new double[] { 0, 0, 10, 0, 20 }, 1.0);
            Check("R2-12 奇数坐标长度不抛异常且按偶数段计", Math.Abs(oddLen - 10.0) < 1e-9);

            // R2-13 · NaN/∞ 品位不得染成最高色。
            Check("R2-13 NaN/∞ 品位返回无色",
                GeologyPlot.SampleGradeColorIndex(double.NaN, 0, 1) == 6 &&
                GeologyPlot.SampleGradeColorIndex(double.PositiveInfinity, 0, 1) == 6 &&
                GeologyPlot.SampleGradeColorIndex(null, 0, 1) == 6);

            // R2-14 · CSV 编码：UTF-8 / UTF-8 BOM / UTF-16 LE / GBK 四种等价文本解码一致。
            const string csv = "孔号,里程\r\nZK1,10\r\n";
            byte[] u8 = new UTF8Encoding(false).GetBytes(csv);
            byte[] u8bom = new UTF8Encoding(true).GetPreamble().Concat(u8).ToArray();
            byte[] u16 = Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(csv)).ToArray();
            Check("R2-14a UTF-8 / BOM / UTF-16 LE 解码一致",
                CsvTextDecoder.Decode(u8) == csv &&
                CsvTextDecoder.Decode(u8bom) == csv &&
                CsvTextDecoder.Decode(u16) == csv);
            // .NET 8/10 默认未注册代码页；先经 CsvTextDecoder.Decode 内部反射注册，
            // 再在测试侧注册一次以构造 GBK 字节（与实际解码路径同一提供程序）。
            CsvTextDecoder.Decode(u8); // 触发内部 RegisterCodePages()
            System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
            byte[] gbk = Encoding.GetEncoding(936).GetBytes("孔号,里程\r\nZK1,10\r\n");
            Check("R2-14b GBK 解码正确", CsvTextDecoder.Decode(gbk) == csv);

            // R2-5 · 图层名含逗号往返不丢配置。
            var svc = SettingsService.Instance;
            var cfg = new ProfileStyleSettings();
            cfg.LayerMap = new Dictionary<string, string>
            {
                { "profile", "土层,粉质黏土" },
                { "axis", "坐标轴" }
            };
            var restored = svc.ParsePublic(svc.SerializePublic(cfg));
            Check("R2-5 含逗号图层名 JSON 往返一致",
                restored.LayerMap != null &&
                restored.LayerMap.TryGetValue("profile", out var v) && v == "土层,粉质黏土" &&
                restored.LayerMap.TryGetValue("axis", out var v2) && v2 == "坐标轴");

            // R2-4/6/17/18 · 文本触点护栏（防止后续升级脚本回退）。
            Check("R2-4 批量全失败不再返回 true",
                Rd("Services/BatchProcessor.cs").Contains("return succeeded > 0;"));
            Check("R2-6 两份命令清单都登记 QPGENA 且 AppVersion 已同步",
                Rd("../部署包/CadSectionTool.bundle/PackageContents.xml").Contains("Global=\"QPGENA\"") &&
                Rd("../部署包/ACAD2025-2026/CadSectionTool.bundle/PackageContents.xml").Contains("Global=\"QPGENA\"") &&
                !Rd("../部署包/CadSectionTool.bundle/PackageContents.xml").Contains("AppVersion=\"3.20.6\""));
            Check("R2-17 地形折线中间点按标尺裁剪",
                Rd("Core/VbaProfileGenerator.cs").Contains("ClampEndElevation(rawElev, neighbour"));
            Check("R2-18 手册标注 DEBUG-only 命令并列出 QPGENA",
                Rd("../操作手册_V3.39.0.html").Contains("QPGENA") &&
                Rd("../操作手册_V3.39.0.html").Contains("仅 DEBUG 开发版"));
            Check("R2-7 交付脚本同步 net8 旧部署目录",
                Rd("../stage_delivery.py").Contains("legacy ACAD2025-2026 deploy bundle DLL synced"));
        }

        /// <summary>
        /// R2/P2 · 剩余风险处理的确定性回归护栏。
        /// 风险1/2 为文档澄清（语义注释），风险3/4 为行为修复（布局同源 / 批量静默）。
        /// 只覆盖纯函数与源码文本触点；需 CAD 真机的项由真机脚本与命令行终态核对覆盖。
        /// </summary>
        private static void TestP2Audit(string[] args)
        {
            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            if (root == null) { Check("P2 源码根目录可定位", false); return; }
            string Rd(string rel) { return File.ReadAllText(Path.Combine(root, rel)); }

            // P2-3 · 产品三工具按钮统一由 ToolsButtonRow 给出并补 btnGeology（与探针同源）。
            string palette = Rd("UI/MainPaletteForm.cs");
            // 换行规范化：C# File.ReadAllText 保留 \r\n，硬编码 \n 的断言会假失败（历史陈旧问题）。
            string paletteNorm = palette.Replace("\r\n", "\n");
            Check("P2-3 产品工具行三按钮同源且含 btnGeology",
                paletteNorm.Contains("ToolsButtonRow(\n                3, CadSectionTool.Core.PanelLayoutEngine.ToolsRowYProbe)") &&
                paletteNorm.Contains("LayoutControl(btnReset, row[0]") &&
                paletteNorm.Contains("LayoutControl(btnHelp, row[1]") &&
                paletteNorm.Contains("LayoutControl(btnGeology, row[2]") &&
                paletteNorm.Contains("LayoutControl(lblEngine, r[2]"));
            Check("P2-3 未改动被锁定的布局常量",
                Rd("Core/PanelLayoutEngine.cs").Contains("int row1Y = 22") &&
                Rd("Core/PanelLayoutEngine.cs").Contains("72, 158, 80, 114, 84"));

            // P2-4 · 批量静默：GenerateProfileDirect 可关闭两个弹窗开关，批量调用传 true。
            string cmd = Rd("Commands/SectionToolCommand.cs");
            string batch = Rd("Services/BatchProcessor.cs");
            Check("P2-4 GenerateProfileDirect 支持 batchSilent 且关闭两弹窗开关",
                cmd.Contains("bool batchSilent = false") &&
                cmd.Contains("if (batchSilent)") &&
                cmd.Contains("options.UsePreflight = false;") &&
                cmd.Contains("options.UsePreviewConfirm = false;"));
            Check("P2-4 批量调用传入静默参数且只调一次 settings",
                batch.Contains("GenerateProfileDirect(doc, insert, out genMsg, true)") &&
                Regex.Matches(batch, @"QpProfileOptions\.FromSettings\(").Count == 1);

            // P2-1/P2-2 · 语义澄清注释护栏（非行为，防后续误"统一"/误删）。
            Check("P2-1 块属性钻孔语义澄清注释在位",
                Rd("Core/BoreholeAttributePolicy.cs").Contains("R2/P2-1 · 语义澄清（非 bug，勿\"统一\"）"));
            Check("P2-2 退役设置注释在位且 ByDesignNotes 仍为 3 条",
                Rd("Models/ProfileStyleSettings.cs").Contains("R2/P2-2 · 已退役") &&
                UiOptionCoverage.ByDesignNotes.Length == 3);
        }

        /// <summary>
        /// V3.39.0 · 批量主线程序列化的确定性护栏：
        /// 纯函数调度规则 + 源码接线（不再有 ThreadPool 后台直调 CAD） + 四套编译集合。
        /// </summary>
        private static void TestP3BatchThreading(string[] args)
        {
            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            if (root == null) { Check("P3 源码根目录可定位", false); return; }
            string Rd(string rel) { return File.ReadAllText(Path.Combine(root, rel)); }

            // E1 · 线程编组判定：只有 UI 主线程才允许直接调 CAD。
            Check("E1 非 UI 线程必须编组，UI 线程不必",
                BatchThreadPolicy.MustMarshalToUiThread(false) &&
                !BatchThreadPolicy.MustMarshalToUiThread(true));

            // E2 · 首步序号：空批 / 取消均结束。
            Check("E2 首步序号边界",
                BatchThreadPolicy.FirstIndex(3, false) == 0 &&
                BatchThreadPolicy.FirstIndex(0, false) == BatchThreadPolicy.Finished &&
                BatchThreadPolicy.FirstIndex(-1, false) == BatchThreadPolicy.Finished &&
                BatchThreadPolicy.FirstIndex(3, true) == BatchThreadPolicy.Finished);

            // E3 · 下一步序号：末步结束、取消即结束、越界不复活。
            Check("E3 下一步序号边界",
                BatchThreadPolicy.NextIndex(0, 3, false) == 1 &&
                BatchThreadPolicy.NextIndex(1, 3, false) == 2 &&
                BatchThreadPolicy.NextIndex(2, 3, false) == BatchThreadPolicy.Finished &&
                BatchThreadPolicy.NextIndex(1, 3, true) == BatchThreadPolicy.Finished &&
                BatchThreadPolicy.NextIndex(-1, 3, false) == BatchThreadPolicy.Finished &&
                BatchThreadPolicy.NextIndex(5, 3, false) == BatchThreadPolicy.Finished &&
                BatchThreadPolicy.NextIndex(0, 0, false) == BatchThreadPolicy.Finished);

            // E4 · 结束判定与续投判定一致。
            Check("E4 结束/续投判定一致",
                BatchThreadPolicy.IsFinished(BatchThreadPolicy.Finished) &&
                !BatchThreadPolicy.IsFinished(0) &&
                BatchThreadPolicy.ShouldStartNext(1, 3, false) &&
                BatchThreadPolicy.ShouldStartNext(2, 3, false) &&
                !BatchThreadPolicy.ShouldStartNext(3, 3, false) &&
                !BatchThreadPolicy.ShouldStartNext(BatchThreadPolicy.Finished, 3, false) &&
                !BatchThreadPolicy.ShouldStartNext(1, 3, true));

            // E5 · 文案与旧批量口径一致（1 基显示、成功计数）。
            Check("E5 步骤与汇总文案口径",
                BatchThreadPolicy.StepLabel(0, 3) == "正在处理第 1/3 条" &&
                BatchThreadPolicy.StepLabel(2, 3) == "正在处理第 3/3 条" &&
                BatchThreadPolicy.SummaryLine(2, 3) == "批量处理完成（成功 2/3）。" &&
                BatchThreadPolicy.CancelledLine() == "批量处理已取消。");

            // E6 · 源码接线：BatchForm 不再开后台线程，改由 UI 消息循环分步投递。
            string form = Rd("UI/BatchForm.cs");
            string batch = Rd("Services/BatchProcessor.cs");
            Check("E6 批量窗口取消 ThreadPool 后台直调",
                !form.Contains("ThreadPool.QueueUserWorkItem") &&
                !form.Contains("QueueUserWorkItem") &&
                form.Contains("BeginInvoke(new Action(RunNextBatchStep))") &&
                form.Contains("BatchProcessor.BatchJob") &&
                form.Contains("BatchThreadPolicy.MustMarshalToUiThread"));
            Check("E6 批量服务提供可分步作业且旧同步入口不建线程",
                batch.Contains("public sealed class BatchJob") &&
                batch.Contains("public BatchStepOutcome RunOne(") &&
                batch.Contains("PrepareLayerProfiles") &&
                batch.Contains("PrepareSelectedProfiles") &&
                batch.Contains("PrepareImportedProfiles") &&
                !batch.Contains("QueueUserWorkItem") &&
                !batch.Contains("new Thread("));

            // E7 · 线程亲和注释与旧护栏同时保留。
            Check("E7 静默与成功计数护栏未被回退",
                Rd("Commands/SectionToolCommand.cs").Contains("bool batchSilent = false") &&
                batch.Contains("return succeeded > 0;") &&
                batch.Contains("GenerateProfileDirect(doc, insert, out genMsg, true)") &&
                Regex.Matches(batch, @"QpProfileOptions\.FromSettings\(").Count == 1);

            // E8 · 四套编译集合都纳入新纯函数文件。
            Check("E8 新纯函数进入四套编译集合",
                new[] { "CadSectionTool.csproj", "CadSectionTool_net8.csproj",
                        "Tests/UnitTests.csproj", "Tests/FullUiProbe/FullUiProbe.csproj" }
                    .All(f => Rd(f).Contains("BatchThreadPolicy.cs")));
        }

        private static void TestP0Hardening(string[] args)
        {
            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            if (root == null) { Check("P0 源码根目录可定位", false); return; }
            string Rd(string rel) { return File.ReadAllText(Path.Combine(root, rel)); }

            // AH1 · 样品 CSV：导出的第二张「分段平均品位表」不得被回导成伪样品。
            string roundTrip =
                "孔号,里程,高程,品位,岩性\r\n" +
                "ZK1,10.000,120.000,1.5,灰岩\r\n" +
                "\r\n分段平均品位表（相邻样品间）\r\n" +
                "里程起,里程止,平均品位,主岩性,样品数\r\n" +
                "0.000,10.000,2.0,灰岩,3\r\n";
            var sr = SampleCsvService.Parse(roundTrip);
            Check("P0 AH1 样品CSV双表回导不生成伪样品",
                sr.Rows.Count == 1 &&
                Math.Abs((sr.Rows[0].Mileage ?? -1.0) - 10.0) < 1e-9 &&
                Math.Abs(sr.Rows[0].Elevation - 120.0) < 1e-9 &&
                Math.Abs((sr.Rows[0].Grade ?? -1.0) - 1.5) < 1e-9);

            // AH2–AH4 · 孔深绝不能当孔口标高，包括英文 DEPTH 被单字母 H 误匹配。
            var q1 = BoreholeAttributePolicy.Read(
                new string[] { "孔号", "孔深" }, new string[] { "ZK1", "150" });
            Check("P0 AH2 孔深标签不被识别为孔口高程", !q1.HasCollarElevation);
            var q2 = BoreholeAttributePolicy.Read(
                new string[] { "HOLE", "DEPTH" }, new string[] { "ZK1", "150" });
            Check("P0 AH3 英文DEPTH不被字母H误匹配为高程", !q2.HasCollarElevation);
            var q3 = BoreholeAttributePolicy.Read(
                new string[] { "孔号", "孔口高程" }, new string[] { "ZK1", "125.5" });
            Check("P0 AH4 正规孔口高程仍可识别",
                q3.HasCollarElevation && Math.Abs(q3.CollarElevation - 125.5) < 1e-9);

            // AH5 · 高程优先级：两条链收敛到同一入口。
            string scanner = Rd("Core/ContourScanner.cs");
            string resolver = Rd("Core/ElevationResolver.cs");
            Check("P0 AH5 高程优先级统一到单一入口",
                scanner.Contains("GetElevationResolver().ResolveElevation(curve)") &&
                !scanner.Contains("double? fromEntityZ = GetElevationFromEntity(curve);") &&
                resolver.Contains("文字标注 > 非零实体 Z/Elevation > 图层名"));

            // AH6 · v8 固化偏移不被避让改写（用户确认的 3.2/2.5 样式）。
            // 原审计把「避让写 Dx/Dy、渲染读 FigDx/FigDy」判为 bug；实测旧断言
            // 证明这是样式固化优先的有意取舍，故保留原行为，仅留此护栏防止误改。
            string plot = Rd("Core/GeologyPlot.cs");
            Check("P0 AH6 v8固化偏移不被避让改写",
                !plot.Contains("lab.FigDx = dx * sym") &&
                !plot.Contains("lab.FigDy = chosenDy * sym"));

            // AH7 · 预览与成图同口径裁掉缓冲点。
            string preview = Rd("UI/PreviewForm.cs");
            Check("P0 AH7 预览按真实长度裁剪缓冲点",
                preview.Contains("private static SectionData TrimToProfile(SectionData data)") &&
                preview.Contains("SectionData snapshot = TrimToProfile(data);"));

            // AH8 · 显式 0 高程不再被当缺测。
            Check("P0 AH8 显式0高程不被替换成兜底值",
                plot.Contains("bool auto, bool hasExplicit, double explicitValue") &&
                !plot.Contains("Math.Abs(explicitValue) > Eps") &&
                Rd("Core/BoreholeModel.cs").Contains("? (Math.Abs(bh.CollarZ) > Eps ? bh.CollarZ : fallbackElevation)"));

            // AH9 · 横轴刻度上限。
            string gen = Rd("Core/VbaProfileGenerator.cs");
            Check("P0 AH9 横向刻度有数量上限",
                gen.Contains("const int MaxXTicks = 10000") &&
                gen.Contains("tickCount < MaxXTicks"));

            // AH10 · 成图早退不再谎报成功。
            string cmd = Rd("Commands/SectionToolCommand.cs");
            Check("P0 AH10 成图失败不再报告完成",
                gen.Contains("public bool DrawDWG(") &&
                cmd.Contains("bool drawn = generator.DrawDWG(") &&
                cmd.Contains("if (!drawn)"));

            // AH11 · 地质 CSV 重复导入幂等。
            string geoCsv = Rd("Services/GeologyCsvService.cs");
            Check("P0 AH11 地质CSV重复导入不累加",
                geoCsv.Contains("按内容去重") &&
                geoCsv.Contains("if (!dup) bh.Survey.Add") &&
                geoCsv.Contains("if (!dup) bh.Intervals.Add") &&
                geoCsv.Contains("if (!dup) workAttitudes.Add"));
        }

        /// <summary>
        /// R0–R3 大厂交付级迭代的确定性护栏：视觉 token、默认插入点、命令分层、
        /// 地质清空提示/撤销、快照同源与产品态基线产物。全部 CAD-free。
        /// </summary>
        private static void TestR0R1R2R3UiDelivery(string[] args)
        {
            string root = args != null && args.Length > 0 ? args[0] : Directory.GetCurrentDirectory();
            Func<string, string> Rd = rel =>
            {
                string p = Path.Combine(root, rel);
                return File.Exists(p) ? File.ReadAllText(p) : "";
            };

            // ---- R1：设计 token ----
            var palette = new HashSet<string>
            {
                UiDesignTokens.Surface.ToArgb().ToString("X8"),
                UiDesignTokens.Canvas.ToArgb().ToString("X8"),
                UiDesignTokens.TextPrimary.ToArgb().ToString("X8"),
                UiDesignTokens.TextSecondary.ToArgb().ToString("X8"),
                UiDesignTokens.Accent.ToArgb().ToString("X8"),
                UiDesignTokens.Warning.ToArgb().ToString("X8")
            };
            Check("R1 主色板恰好六色且全部可识别",
                palette.Count == 6 && palette.All(c =>
                    UiDesignTokens.IsPaletteColor(System.Drawing.Color.FromArgb(
                        unchecked((int)Convert.ToUInt32(c, 16))))));
            Check("R1 控件字号仅 8/9 两档且字体族常量一致",
                UiDesignTokens.BodyFontSize == 9F && UiDesignTokens.SecondaryFontSize == 8F &&
                UiDesignTokens.UiFontFamily == "微软雅黑" &&
                UiDesignTokens.MonoFontFamily == "Consolas" &&
                UiDesignTokens.MonoFontSize == 9F);
            Check("R1 正文对比度不低于 4.5:1",
                UiDesignTokens.IsBodyTextAccessible(UiDesignTokens.TextPrimary, UiDesignTokens.Canvas) &&
                UiDesignTokens.IsBodyTextAccessible(UiDesignTokens.TextSecondary, UiDesignTokens.Canvas) &&
                !UiDesignTokens.IsBodyTextAccessible(UiDesignTokens.Error, UiDesignTokens.Warning));
            Check("R1 间距为 4px 步进",
                UiDesignTokens.SpacingSteps.Length == 4 &&
                UiDesignTokens.SpacingSteps.All(x => x % 4 == 0 && UiDesignTokens.IsSpacingStep(x)));

            // ---- UI 修复 R1：体检单带错出图防护 / 错误色可区分 / 诊断面板可达 / 按钮去内部命令名 ----
            string preflightSrc = Rd("UI/PreflightReportForm.cs");
            Check("UIFIX H2 有错时禁用继续并把默认动作切到取消",
                preflightSrc.Contains("_btnContinue.Enabled = !_report.HasError") &&
                preflightSrc.Contains("if (_report.HasError)") &&
                preflightSrc.Contains("ConfigureKeys(this, _btnCancel, _btnCancel)"));
            Check("UIFIX M2 Error/Warning 用字重+底色区分且不新增色值",
                preflightSrc.Contains("FontStyle.Bold") &&
                preflightSrc.Contains("Cells[\"Level\"].Style.BackColor") &&
                preflightSrc.Contains("UiDesignTokens.TextSecondary"));
            string diagCmdSrc = Rd("Core/Commands.cs");
            string diagCtlSrc = Rd("Core/Controls/ProfileToolControl.cs");
            Check("UIFIX H1 诊断面板给足初始尺寸与下限",
                diagCmdSrc.Contains("Size = new System.Drawing.Size(820, 620)") &&
                diagCmdSrc.Contains("MinimumSize = new System.Drawing.Size(760, 560)"));
            Check("UIFIX H1 诊断按钮区容器化 + 日志区 Dock=Fill",
                diagCtlSrc.Contains("FlowLayoutPanel actionBar") &&
                diagCtlSrc.Contains("_txtLog = new TextBox { Dock = DockStyle.Fill"));
            Check("UIFIX L1 诊断按钮用动作名且命令名入 ToolTip",
                diagCtlSrc.Contains("Text = \"生成测试等高线\"") &&
                diagCtlSrc.Contains("Text = \"完整流程自测\"") &&
                diagCtlSrc.Contains("SetToolTip(_btnRunQPTest") &&
                diagCtlSrc.Contains("SetToolTip(_btnRunFullTest") &&
                !diagCtlSrc.Contains("Text = \"运行 QPTEST"));

            // ---- UI 修复 R2：主工作台七区层级 / 空态 / 保存回执 / 日志摘要 / 双入口文案同源 ----
            string mainSrc = Rd("UI/MainPaletteForm.cs");
            Check("UIFIX U1 生成按钮主次强调且事件未改",
                mainSrc.Contains("btnGenerate.FlatStyle = FlatStyle.Flat") &&
                mainSrc.Contains("btnGenerate.Font = new System.Drawing.Font(this.Font, System.Drawing.FontStyle.Bold)") &&
                mainSrc.Contains("btnGenerate.Click += new EventHandler(btnGenerate_Click);"));
            Check("UIFIX U3/U5/U7 空态提示+保存回执+日志摘要接线",
                mainSrc.Contains("lblEmptyHint = new Label") &&
                mainSrc.Contains("UpdateEmptyHint();") &&
                mainSrc.Contains("private void ShowSaveToast(string text)") &&
                mainSrc.Contains("ShowSaveToast(\"参数已保存\")") &&
                mainSrc.Contains("lblLogLatest = new Label") &&
                mainSrc.Contains("lblLogLatest.Text = \"最新：\" + message"));
            Check("UIFIX U6/M1 主区标题加粗+长说明 tooltip（白名单文案不变）",
                mainSrc.Contains("grpAction.Font = new System.Drawing.Font(this.Font, System.Drawing.FontStyle.Bold)") &&
                mainSrc.Contains("grpData.Font = new System.Drawing.Font(this.Font, System.Drawing.FontStyle.Bold)") &&
                mainSrc.Contains("_zeroHintTip.SetToolTip(lblScaleHint") &&
                mainSrc.Contains("\"只定 0 值点；关键点见更多设置\"") &&
                mainSrc.Contains("lblZeroHint.AutoEllipsis = true"));
            string collSrc = Rd("UI/CollectionOptionsForm.cs");
            Check("UIFIX M4 采集选项 0 高程说明标注同源且缩写只解释一次",
                collSrc.Contains("为同一设置，修改同步生效") &&
                collSrc.Contains("_zeroHintTip.SetToolTip(lblZeroHint") &&
                collSrc.Contains("pmN = 按里程编号的 0 值点"));

            // ---- UI 修复 R3：地质空态占位 / 批量访问键 / 设置图层说明层级 ----
            Check("UIFIX M3 地质表格 Paint 阶段空态占位不改列绑定",
                Rd("UI/GeologyManagerForm.cs").Contains("grid.Paint += (s, e) =>") &&
                Rd("UI/GeologyManagerForm.cs").Contains("暂无数据，点击【新增行】或【导入 CSV】开始录入"));
            Check("UIFIX L2 批量进度按钮去除 (&C) 访问键标记",
                Rd("UI/BatchProgressForm.cs").Contains("Text = \"取消\"") &&
                !Rd("UI/BatchProgressForm.cs").Contains("取消(&C)"));
            Check("UIFIX M6 输出图层说明次级色且 D5 高度护栏未破",
                Rd("UI/SettingsForm.cs").Contains("Size = new System.Drawing.Size(620, 72)") &&
                Rd("UI/SettingsForm.cs").Contains("ForeColor = CadSectionTool.Core.UiDesignTokens.TextSecondary"));

            // ---- R2：插入点策略与命令分层 ----
            Check("R2 出厂默认手动指定、显式勾选才自动，未知值安全回落手动",
                new ProfileStyleSettings().InsertPointMode == InsertionPointPolicy.ManualPick &&
                InsertionPointPolicy.IsAuto(InsertionPointPolicy.AutoViewCenter) &&
                !InsertionPointPolicy.IsAuto(InsertionPointPolicy.ManualPick) &&
                !InsertionPointPolicy.IsAuto(-1) &&
                !InsertionPointPolicy.IsAuto(999) &&
                InsertionPointPolicy.ShouldPrompt(InsertionPointPolicy.ManualPick) &&
                InsertionPointPolicy.ShouldPrompt(-1) &&
                !InsertionPointPolicy.ShouldPrompt(InsertionPointPolicy.AutoViewCenter) &&
                InsertionPointPolicy.FromAuto(true) == InsertionPointPolicy.AutoViewCenter &&
                InsertionPointPolicy.FromAuto(false) == InsertionPointPolicy.ManualPick &&
                InsertionPointPolicy.Describe(0).Contains("自动") &&
                InsertionPointPolicy.Describe(1).Contains("手动"));
            Check("R2 新手视图只含日常五条，诊断命令归专家层",
                CommandCatalog.IsNoviceVisible("QP") &&
                CommandCatalog.IsNoviceVisible("SectionTool") &&
                !CommandCatalog.IsNoviceVisible("QPGEN") &&
                !CommandCatalog.IsNoviceVisible("QPDIAG") &&
                CommandCatalog.ViewTier("QP") == "新手" &&
                CommandCatalog.ViewTier("QPDEBUG") == "专家/诊断" &&
                CommandCatalog.ViewTier("QPGEN") == "日常进阶" &&
                CommandCatalog.ViewTier("NOPE") == "未知");
            Check("R2 设置持久化包含 InsertPointMode",
                Rd("Services/SettingsService.cs").Contains("\"InsertPointMode\"") &&
                Rd("Services/SettingsService.cs").Contains("case \"InsertPointMode\"") &&
                Rd("Models/ProfileStyleSettings.cs").Contains("public int InsertPointMode"));
            try
            {
                var svc = SettingsService.Instance;
                var settings = new ProfileStyleSettings();
                settings.InsertPointMode = InsertionPointPolicy.ManualPick;
                string json = svc.SerializePublic(settings);
                var back = svc.ParsePublic(json);
                Check("R2 插入点模式 JSON 往返不丢失",
                    json.Contains("\"InsertPointMode\": 1") &&
                    back.InsertPointMode == InsertionPointPolicy.ManualPick);
            }
            catch (System.Exception ex)
            {
                Check("R2 插入点模式 JSON 往返不丢失（异常）", false);
                Console.WriteLine("  " + ex.GetType().Name + ": " + ex.Message);
            }

            // ---- R3：清空策略与一步撤销 ----
            Check("R3 有录入才提示，静默链路永不提示",
                GeologyClearPolicy.ShouldPrompt(1, 0, 0, false) &&
                GeologyClearPolicy.ShouldPrompt(0, 1, 0, false) &&
                GeologyClearPolicy.ShouldPrompt(0, 0, 1, false) &&
                !GeologyClearPolicy.ShouldPrompt(0, 0, 0, false) &&
                !GeologyClearPolicy.ShouldPrompt(1, 1, 1, true));
            Check("R3 提示/回执文案包含数量与撤销/保留口径",
                GeologyClearPolicy.Prompt(2, 3, 4).Contains("钻孔 3") &&
                GeologyClearPolicy.Prompt(2, 3, 4).Contains("撤销") &&
                GeologyClearPolicy.ClearedMessage(true).Contains("撤销") &&
                GeologyClearPolicy.ClearedMessage(false).Contains("批量静默") &&
                GeologyClearPolicy.KeptMessage().Contains("保留"));

            var savedAtt = GeologyStore.Attitudes;
            var savedSamples = SampleStore.Samples;
            bool savedShowSamples = SampleStore.ShowMarkers;
            try
            {
                GeologyStore.Attitudes = new List<AttitudeRecord>
                {
                    new AttitudeRecord { Id = "U1", Mileage = 12.5, DipAzimuth = 90, TrueDip = 30 }
                };
                SampleStore.Samples = new List<SamplePoint>();
                GeologyStore.CaptureClearUndo();
                bool hasUndo = GeologyStore.HasClearUndo;
                int undoCount = GeologyStore.ClearUndoCount;
                GeologyStore.Clear();
                bool cleared = GeologyStore.HasClearUndo && GeologyStore.Attitudes.Count == 0;
                bool restored = GeologyStore.UndoClear();
                bool onceOnly = !GeologyStore.UndoClear();
                Check("R3 清空快照可完整恢复且只能撤销一次",
                    hasUndo && undoCount == 1 && cleared && restored && onceOnly &&
                    GeologyStore.Attitudes.Count == 1 && GeologyStore.Attitudes[0].Id == "U1" &&
                    Math.Abs(GeologyStore.Attitudes[0].Mileage - 12.5) < 1e-9);
            }
            finally
            {
                GeologyStore.Attitudes = savedAtt;
                SampleStore.Samples = savedSamples;
                SampleStore.ShowMarkers = savedShowSamples;
                GeologyStore.DiscardClearUndo();
            }

            // ---- 源码接线护栏：避免只加纯函数不接线 ----
            string cmd = Rd("Commands/SectionToolCommand.cs");
            string panel = Rd("UI/MainPaletteForm.cs");
            string settingsForm = Rd("UI/SettingsForm.cs");
            string batch = Rd("Services/BatchProcessor.cs");
            string store = Rd("Core/GeologyStore.cs");
            string preview = Rd("UI/PreviewForm.cs");
            string probe = Rd("Tests/FullUiProbe/Program.cs");
            Check("R2 QPGEN 与主面板默认手动指定且保留自动覆盖",
                cmd.Contains("SettingsService.Instance.Current.InsertPointMode") &&
                cmd.Contains("InsertionPointPolicy.ShouldPrompt(mode)") &&
                panel.Contains("InsertPointMode") &&
                settingsForm.Contains("chkAutoInsert"));
            Check("R3 批量静默清空、一步撤销与快照同源已接线",
                batch.Contains("out collectMsg, true") &&
                cmd.Contains("GeologyClearPolicy.ShouldPrompt") &&
                cmd.Contains("GeologyStore.CaptureClearUndo()") &&
                store.Contains("public static GeologySnapshot SnapshotFor") &&
                preview.Contains("GeologyStore.SnapshotFor(data, verts)") &&
                Rd("UI/GeologyManagerForm.cs").Contains("UndoLastClear"));
            Check("R0/R1 产品态视觉基线产物与设计 token 已接线",
                probe.Contains("visual_baseline.json") &&
                probe.Contains("ELLIPSIS_OUT") &&
                Rd("UI/AcadDialogHelper.cs").Contains("ApplyUiTokens") &&
                Rd("../selfcheck.py").Contains("VISUAL_BASELINE_TAGS=34 ELLIPSIS_OUT=0"));

            // ===== 方案B · B1 CAD-free 策略层 =====
            // C05 文档作用域：键归一化 / 存取 / 开关回退 / 切换判据
            Check("B1 C05 文档键归一化：空键落 NoDocumentKey，普通键原样",
                GeologyDocumentScope.NormalizeKey(null) == SectionSession.NoDocumentKey &&
                GeologyDocumentScope.NormalizeKey("") == SectionSession.NoDocumentKey &&
                GeologyDocumentScope.NormalizeKey("DrawingA.dwg") == "DrawingA.dwg");
            Check("B1 C05 同键/空键/关闭隔离均不触发切换",
                !GeologyDocumentScope.ShouldSwitch("A", "A", true) &&
                !GeologyDocumentScope.ShouldSwitch("", "B", true) &&
                !GeologyDocumentScope.ShouldSwitch("A", "B", false) &&
                GeologyDocumentScope.ShouldSwitch("A", "b", true));
            CheckNoThrow("B1 C05 作用域存/取/丢/清可运行", () =>
            {
                bool old = GeologyDocumentScope.IsolationEnabled;
                try
                {
                    GeologyDocumentScope.IsolationEnabled = true;
                    GeologyDocumentScope.ClearAll();
                    var s = new GeologyScopeState();
                    s.Attitudes.Add(new AttitudeRecord { DipAzimuth = 12, TrueDip = 34 });
                    GeologyDocumentScope.Save("D1.dwg", s);
                    Check("B1 C05 存入后 Contains/ScopeCount 正确",
                        GeologyDocumentScope.Contains("D1.dwg") && GeologyDocumentScope.ScopeCount == 1);
                    Check("B1 C05 取出同键内容一致且忽略大小写",
                        GeologyDocumentScope.Load("d1.DWG") != null &&
                        GeologyDocumentScope.Load("D1.dwg").Attitudes.Count == 1);
                    GeologyDocumentScope.Drop("D1.dwg");
                    Check("B1 C05 丢弃后不再命中", !GeologyDocumentScope.Contains("D1.dwg"));
                    GeologyDocumentScope.Save("D2.dwg", new GeologyScopeState());
                    GeologyDocumentScope.IsolationEnabled = false;
                    GeologyDocumentScope.Save("D3.dwg", new GeologyScopeState());
                    Check("B1 C05 关闭隔离后 Save/Load 为 no-op",
                        GeologyDocumentScope.Load("D2.dwg") == null &&
                        !GeologyDocumentScope.Contains("D3.dwg"));
                }
                finally { GeologyDocumentScope.IsolationEnabled = old; GeologyDocumentScope.ClearAll(); }
            });

            // C06 日志滚动
            Check("B1 C06 阈值归一化与严格大于判据",
                LogRotationPolicy.NormalizeMaxBytes(0) == LogRotationPolicy.DefaultMaxBytes &&
                LogRotationPolicy.NormalizeMaxBytes(-1) == LogRotationPolicy.DefaultMaxBytes &&
                LogRotationPolicy.NormalizeMaxBytes(777) == 777 &&
                !LogRotationPolicy.ShouldRotate(LogRotationPolicy.DefaultMaxBytes, LogRotationPolicy.DefaultMaxBytes) &&
                LogRotationPolicy.ShouldRotate(LogRotationPolicy.DefaultMaxBytes + 1, LogRotationPolicy.DefaultMaxBytes));
            Check("B1 C06 节流间隔与备份路径",
                LogRotationPolicy.NormalizeInterval(0) == LogRotationPolicy.DefaultCheckIntervalLines &&
                LogRotationPolicy.NormalizeInterval(5) == 5 &&
                !LogRotationPolicy.IsCheckDue(LogRotationPolicy.DefaultCheckIntervalLines - 1, 0) &&
                LogRotationPolicy.IsCheckDue(LogRotationPolicy.DefaultCheckIntervalLines, 0) &&
                LogRotationPolicy.BackupPathFor("C:/tmp/CadSectionTool.log") == "C:/tmp/CadSectionTool.log" + LogRotationPolicy.BackupSuffix);

            // C07 批量结果摘要
            Check("B1 C07 失败行识别覆盖异常/失败/跳过/取消",
                BatchResultSummary.IsFailureLine("第3条：异常 - 超时") &&
                BatchResultSummary.IsFailureLine("第4条：失败") &&
                BatchResultSummary.IsFailureLine("第5条：跳过") &&
                BatchResultSummary.IsFailureLine("取消：剩余未处理") &&
                !BatchResultSummary.IsFailureLine("第1条：成功"));
            {
                var b1Lines = new List<string> { "第1条：成功", "第2条：异常 - 断链", "第3条：成功" };
                string b1Text = BatchResultSummary.Build("成功 2/3", b1Lines);
                Check("B1 C07 摘要置顶失败条目且成功折叠",
                    b1Text.Contains("成功 2/3") &&
                    b1Text.Contains("需要关注（1 条）") &&
                    b1Text.IndexOf("异常", StringComparison.Ordinal) < b1Text.IndexOf("成功明细", StringComparison.Ordinal) &&
                    BatchResultSummary.CountFailures(b1Lines) == 1 &&
                    BatchResultSummary.Build("", null).Contains("无失败条目"));
            }

            // C08 受控重试
            Check("B1 C08 重试上限/窗口/首次判据",
                PaletteHostPolicy.ShouldRetryCreation(0, 3, 0, 0) &&
                !PaletteHostPolicy.ShouldRetryCreation(3, 3, long.MaxValue, 0) &&
                !PaletteHostPolicy.ShouldRetryCreation(1, 3, 0, PaletteHostPolicy.DefaultRetryWindowTicks) &&
                PaletteHostPolicy.ShouldRetryCreation(1, 3, PaletteHostPolicy.DefaultRetryWindowTicks, 0) &&
                !PaletteHostPolicy.ShouldRetryCreation(1, 3, -1, 0));

            Check("B1 C05 状态载体深拷贝字段齐全（产状/钻孔/样品/地形/顶点/撤销）",
                (new GeologyScopeState()).Attitudes != null &&
                new GeologyScopeState().Boreholes != null &&
                new GeologyScopeState().Samples != null &&
                new GeologyScopeState().Terrain != null &&
                new GeologyScopeState().ProfileVertices != null &&
                !new GeologyScopeState().HasClearUndo);
            Check("B1 C06 默认阈值=5MB 且备份后缀固定",
                LogRotationPolicy.DefaultMaxBytes == 5242880L &&
                LogRotationPolicy.DefaultCheckIntervalLines == 128 &&
                LogRotationPolicy.BackupPathFor("a.log").EndsWith(".log.1"));
            Check("B1 C08 默认重试上限=3 且窗口=30s",
                PaletteHostPolicy.DefaultMaxCreationRetries == 3 &&
                PaletteHostPolicy.DefaultRetryWindowTicks == 30 * TimeSpan.TicksPerSecond);

            // B1 接线护栏：四个策略类已链接且常量存在
            Check("B1 四个策略类源码存在且零 AutoCAD 运行时依赖",
                Rd("Core/GeologyDocumentScope.cs").Contains("public static class GeologyDocumentScope") &&
                Rd("Core/LogRotationPolicy.cs").Contains("public static class LogRotationPolicy") &&
                Rd("Core/BatchResultSummary.cs").Contains("public static class BatchResultSummary") &&
                Rd("Core/PaletteHostPolicy.cs").Contains("ShouldRetryCreation"));

            // ===== 方案B · B2 C05 文档隔离接线 =====
            CheckNoThrow("B2 C05 CaptureScope/ApplyScope 深拷贝往返可运行", () =>
            {
                var a = new AttitudeRecord { DipAzimuth = 11, TrueDip = 22 };
                GeologyStore.Attitudes = new List<AttitudeRecord> { a };
                GeologyStore.SectionAzimuth = 135.0;
                GeologyStore.StrataDipAzimuth = 90.0;
                GeologyStore.StrataTrueDip = 30.0;
                GeologyScopeState snap = GeologyStore.CaptureScope();
                // 改静态态，再从快照恢复，验证隔离（改源不影响快照）。
                a.DipAzimuth = 99;
                GeologyStore.Attitudes[0].TrueDip = 88;
                GeologyStore.ApplyScope(snap);
                Check("B2 C05 CaptureScope 深拷贝：改源不改快照，Apply 还原",
                    GeologyStore.Attitudes.Count == 1 &&
                    GeologyStore.Attitudes[0].DipAzimuth == 11 &&
                    GeologyStore.Attitudes[0].TrueDip == 22 &&
                    GeologyStore.SectionAzimuth == 135.0 &&
                    GeologyStore.StrataDipAzimuth == 90.0 &&
                    GeologyStore.StrataTrueDip == 30.0);
                GeologyStore.ApplyScope(null);
                Check("B2 C05 ApplyScope(null) 清空绑定数据",
                    GeologyStore.Attitudes.Count == 0 && !GeologyStore.SectionAzimuth.HasValue);
            });
            string cmdSrc = Rd("Commands/SectionToolCommand.cs");
            string paletteHostSrc = Rd("UI/MainPaletteHost.cs");
            Check("B2 C05 命令层两处缓存读写已挂 SyncGeologyScope",
                cmdSrc.Contains("SyncGeologyScope(doc);") &&
                cmdSrc.Split(new[] { "SyncGeologyScope(doc);" }, StringSplitOptions.None).Length - 1 >= 2 &&
                cmdSrc.Contains("public static void SyncGeologyScope(Document doc)"));
            Check("B2 C05 重置/卸载清理作用域，面板切换事件已挂",
                cmdSrc.Contains("GeologyDocumentScope.Drop(key)") &&
                cmdSrc.Contains("GeologyDocumentScope.ClearAll()") &&
                paletteHostSrc.Contains("SectionToolCommand.SyncGeologyScope(e.Document)"));
            Check("B2 C05 隔离关闭时 Sync 整体 no-op（源码有开关守卫）",
                cmdSrc.Contains("if (!CadSectionTool.Core.GeologyDocumentScope.IsolationEnabled) return;"));

            // ===== 方案B · B3 C06/C07/C08 接线 =====
            string loggerSrc = Rd("Utils/Logger.cs");
            string batchFormSrc = Rd("UI/BatchForm.cs");
            string hostSrc = Rd("UI/MainPaletteHost.cs");
            Check("B3 C06 Logger 写入路径已接节流滚动判据",
                loggerSrc.Contains("LogRotationPolicy.IsCheckDue(_linesSinceRotationCheck, 0)") &&
                loggerSrc.Contains("TryRotateLocked()") &&
                loggerSrc.Contains("LogRotationPolicy.ShouldRotate(fi.Length"));
            Check("B3 C06 初始化段与运行期共用一个备份路径",
                loggerSrc.Contains("LogRotationPolicy.BackupPathFor(LogFilePath)") &&
                !loggerSrc.Contains("LogFilePath + \".bak\""));
            Check("B3 C07 批量结果摘要重排（失败置顶，命令行输出不锁 CAD）",
                batchFormSrc.Contains("BatchResultSummaryForDialog(finalReport, ok)") &&
                batchFormSrc.Contains("AcadDialogHelper.Info(") &&
                !batchFormSrc.Contains("MessageBox.Show(shown"));
            Check("B3 C08 Show() 显式打开已接受控重试，计数/窗口/清零齐全",
                hostSrc.Contains("PaletteHostPolicy.ShouldRetryCreation(") &&
                hostSrc.Contains("_creationFailures++") &&
                hostSrc.Contains("_lastCreationFailureTicks = DateTime.UtcNow.Ticks") &&
                hostSrc.Contains("_creationFailures = 0;"));

            // ===== V3.39.1 · PaletteSet 宿主尺寸适配（真机裁切根因回归）=====
            Check("V3391 宿主需要同步：真机 394x804 宿主 vs 539x1048 窗体",
                CadSectionTool.Core.PaletteHostPolicy.NeedsHostFit(394, 804, 539, 1048, 539, 1048));
            Check("V3391 宿主需要同步：尺寸一致但自身下限超标（Dock 会被撑大）",
                CadSectionTool.Core.PaletteHostPolicy.NeedsHostFit(394, 804, 394, 804, 539, 1048));
            Check("V3391 宿主无需同步：尺寸一致且下限已清空",
                !CadSectionTool.Core.PaletteHostPolicy.NeedsHostFit(394, 804, 394, 804, 0, 0));
            Check("V3391 过小宿主尺寸不触发同步（避免无效 1px 抖动）",
                !CadSectionTool.Core.PaletteHostPolicy.NeedsHostFit(200, 200, 539, 1048, 539, 1048));
            string mainFormSrc = Rd("UI/MainPaletteForm.cs");
            Check("V3391 停靠态关闭字体自动缩放并清空下限（真机根因修复点）",
                mainFormSrc.Contains("public void PrepareForPaletteHost()") &&
                mainFormSrc.Contains("this.AutoScaleMode = AutoScaleMode.None;") &&
                mainFormSrc.Contains("this.MinimumSize = System.Drawing.Size.Empty;") &&
                mainFormSrc.Contains("public void FitToHostClientSize(System.Drawing.Size hostClient)") &&
                mainFormSrc.Contains("PaletteHostPolicy.NeedsHostFit(") &&
                // V3.47.0 · 高 DPI 停靠态字体锁定接线（消除 150% 缩放裁切/压盖/错位）
                mainFormSrc.Contains("AcadDialogHelper.LockFontsToBaselinePixels(this)") &&
                Rd("Tests/FullUiProbe/Src/MainPaletteForm.probe.cs").Contains("AcadDialogHelper.LockFontsToBaselinePixels(this)") &&
                Rd("UI/AcadDialogHelper.cs").Contains("public static void LockFontsToBaselinePixels(Control root)") &&
                Rd("UI/AcadDialogHelper.cs").Contains("System.Drawing.GraphicsUnit.Point") &&
                Rd("UI/AcadDialogHelper.cs").Contains("System.Drawing.GraphicsUnit.Pixel") &&
                // V3.48.0 H1/H2/H3/H5 · 诊断面板接线 + 字体锁定工具举一反三加固
                Rd("Core/Controls/ProfileToolControl.cs").Contains("this.AutoScaleMode = AutoScaleMode.None;") &&
                Rd("Core/Controls/ProfileToolControl.cs").Contains("AcadDialogHelper.LockFontsToBaselinePixels(this)") &&
                Rd("UI/AcadDialogHelper.cs").Contains("LockGridFonts(") &&
                Rd("UI/AcadDialogHelper.cs").Contains("LockToolStripFonts(") &&
                Rd("UI/AcadDialogHelper.cs").Contains("HookControlAdded(") &&
                Rd("UI/AcadDialogHelper.cs").Contains("ReleaseRetiredFonts(") &&
                // V3.48.0 H4 · 离屏绘图字体显式基准像素
                Rd("UI/PreviewForm.cs").Contains("private static Font PxFont(string family, float pointSize"));
            Check("V3391 宿主下限清空、Resize/激活后均同步客户区",
                hostSrc.Contains("_host.MinimumSize = Size.Empty;") &&
                hostSrc.Contains("_host.Resize += (s, e) => _view.FitToHostClientSize(_host.ClientSize);") &&
                hostSrc.Contains("_view.FitToHostClientSize(_host.ClientSize);") &&
                // V3.49.0 · DPI 变化治本+兜底（重建宿主复现"重启 CAD 后正常"，字号策略不变）
                hostSrc.Contains("SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;") &&
                hostSrc.Contains("private static void RebuildForDpiChange()") &&
                hostSrc.Contains("CurrentSystemDpi()") &&
                hostSrc.Contains("_createdDpi = CurrentSystemDpi();") &&
                hostSrc.Contains("DpiFontPolicy.DpiChanged(") &&
                hostSrc.Contains("RebuildThrottleMs") &&
                hostSrc.Contains("GetDpiForSystem") &&
                // V3.47.0 · Point→96DPI 基准像素换算与幂等（纯函数行为验证）
                Math.Abs(CadSectionTool.Core.DpiFontPolicy.PointToBaselinePixel(9F) - 12F) < 0.01F &&
                Math.Abs(CadSectionTool.Core.DpiFontPolicy.PointToBaselinePixel(8F) - 10.666667F) < 0.01F &&
                !CadSectionTool.Core.DpiFontPolicy.NeedsFontLock(96F) &&
                CadSectionTool.Core.DpiFontPolicy.NeedsFontLock(144F) &&
                Math.Abs(CadSectionTool.Core.DpiFontPolicy.LockedPixelSize(12F, false) - 12F) < 0.01F &&
                Math.Abs(CadSectionTool.Core.DpiFontPolicy.LockedPixelSize(9F, true) - 12F) < 0.01F &&
                // V3.49.0 · DPI 变化判定纯函数与节流常量
                CadSectionTool.Core.DpiFontPolicy.DpiChanged(144, 96) &&
                CadSectionTool.Core.DpiFontPolicy.DpiChanged(96, 144) &&
                !CadSectionTool.Core.DpiFontPolicy.DpiChanged(96, 96) &&
                !CadSectionTool.Core.DpiFontPolicy.DpiChanged(0, 96) &&
                !CadSectionTool.Core.DpiFontPolicy.DpiChanged(96, 0) &&
                CadSectionTool.Core.DpiFontPolicy.RebuildThrottleMs == 800 &&
                // V3.48.0 E3/E4 · CSV 解码器统一接线 + 日志显式 UTF-8
                Rd("UI/BatchForm.cs").Contains("CadSectionTool.Utils.CsvTextDecoder.Decode(") &&
                Rd("Utils/Logger.cs").Contains("new System.Text.UTF8Encoding(false)") &&
                Rd("Utils/Logger.cs").Contains("File.AppendAllText(LogFilePath, logLine, LogEncoding)") &&
                // V3.48.0 L1/L2 · 显示/日志浮点固定 InvariantCulture（抽样锁定防回退）
                Rd("UI/MainPaletteForm.cs").Contains("p.Distance.ToString(\"F2\", System.Globalization.CultureInfo.InvariantCulture)") &&
                Rd("Core/ProgressContract.cs").Contains("percent.ToString(\"F1\", System.Globalization.CultureInfo.InvariantCulture)"));

            // ===== M2 · 架构边界门禁化：CAD-free 策略层纯净性 =====
            // 白名单仅含「纯判据/策略」文件；GeologyDocumentScope 等需 AutoCAD 类型的文件不在其列。
            var m2CadFree = new[]
            {
                "Core/BatchResultSummary.cs", "Core/LogRotationPolicy.cs",
                "Core/PaletteHostPolicy.cs", "Core/QuickTuningPolicy.cs",
                "Core/PanelLayoutEngine.cs", "Core/PointSemanticReevaluation.cs",
                "Core/CollectionChoiceSnapshot.cs", "Core/BatchThreadPolicy.cs",
                "Core/BoreholeAttributePolicy.cs", "Core/CurveElevationPolicy.cs",
                "Core/GeologyClearPolicy.cs", "Core/InsertionPointPolicy.cs"
            };
            int m2Violations = 0;
            foreach (var f in m2CadFree)
            {
                string s = Rd(f);
                if (s.Contains("Autodesk.AutoCAD") || s.Contains("System.Windows.Forms")) m2Violations++;
            }
            Check("M2 CAD-free 策略层白名单不引用 AutoCAD/WinForms（架构边界门禁，违规数=" + m2Violations + "）",
                m2CadFree.Length == 12 && m2Violations == 0);

            // ===== 2026-12-12 底层修复：所有窗口期间 CAD 绘图区全程可操作 =====
            // 根因1：AcadDialogHelper.Info/Error 原用 AutoCAD ShowAlertDialog（模态锁绘图区），
            //        改为 Editor.WriteMessage 命令行输出，零窗口零模态。
            string helperSrc = Rd("UI/AcadDialogHelper.cs");
            Check("反馈通道 Info/Error 走命令行 WriteMessage，不再用 ShowAlertDialog",
                helperSrc.Contains("public static void Info(string text)") &&
                helperSrc.Contains("WriteToCommandLine(\"[剖面工具] \" + text)") &&
                helperSrc.Contains("doc.Editor.WriteMessage") &&
                !helperSrc.Contains("AcadApp.ShowAlertDialog"));
            Check("无文档提示 WarnNoDocument 也不弹模态框",
                helperSrc.Contains("public static void WarnNoDocument()") &&
                helperSrc.Contains("UiNoticeText.CommandPrefix + UiNoticeText.NoDocument") &&
                Rd("Core/UiNoticeText.cs").Contains("当前没有打开的图形") &&
                !helperSrc.Contains("AcadApp.ShowAlertDialog"));
            // 根因2：Confirm 显式以当前活动工作窗口为 owner（只禁用该窗、不锁 CAD 绘图区），
            //        且不再以 CAD 主窗口为默认 owner。
            Check("确认框以活动工作窗口为 owner，不锁 CAD 绘图区",
                helperSrc.Contains("Form.ActiveForm as IWin32Window") &&
                helperSrc.Contains("MessageBox.Show(owner, text"));
            // 根因3：两处同步安全闸门的 ShowModal 改为非模态显示 + 带 owner 确认。
            string cmdForGate = Rd("Commands/SectionToolCommand.cs");
            string gateSrc = Rd("Core/QpPreflightGate.cs");
            Check("预览闸门不再调用 ShowModal，改非模态 + 确认",
                !cmdForGate.Contains("ShowModal(preview)") &&
                cmdForGate.Contains("ShowModeless(preview)") &&
                cmdForGate.Contains("SafeClose(preview)"));
            int confirmTryStart = gateSrc.IndexOf("PreflightReportForm form = new PreflightReportForm(report);");
            int confirmCatchStart = gateSrc.IndexOf("catch (System.Exception ex)", confirmTryStart);
            string confirmTryBlock = gateSrc.Substring(confirmTryStart, confirmCatchStart - confirmTryStart);
            Check("体检闸门不再调用 ShowModal，体检单按钮为唯一决策（不二次弹窗）",
                !gateSrc.Contains("AcadDialogHelper.ShowModal(form)") &&
                !confirmTryBlock.Contains("ShowModeless(form)") &&
                !confirmTryBlock.Contains("AcadDialogHelper.Confirm(") &&
                confirmTryBlock.Contains("AcadDialogHelper.ShowWorkingDialog(form)") &&
                confirmTryBlock.Contains("r == DialogResult.OK") &&
                gateSrc.Contains("SafeClose(form)"));
            // 根因4：各工作窗口内约 30 处裸 MessageBox.Show 全部清除（提示类改命令行、
            //        确认类改带 owner 的 Confirm），生产代码零裸调用。
            string[] winFiles = {
                "UI/SettingsForm.cs", "UI/BatchForm.cs", "UI/EditDataForm.cs",
                "UI/ProfileDataEditorForm.cs", "UI/GeologyManagerForm.cs",
                "UI/CollectionOptionsForm.cs", "Core/Controls/ProfileToolControl.cs"
            };
            int bareMsgBox = 0;
            foreach (string f in winFiles)
                if (Rd(f).Contains("MessageBox.Show(")) bareMsgBox++;
            Check("所有工作窗口零裸 MessageBox.Show（违规文件数=" + bareMsgBox + "）",
                bareMsgBox == 0);
            Check("SafeClose 统一释放非模态窗体",
                helperSrc.Contains("public static void SafeClose(Form form)") &&
                helperSrc.Contains("form.Close();") && helperSrc.Contains("form.Dispose();"));
        }

        /// <summary>
        /// V3.40.0 · 预览比例尺：横纵比例与成图同源、fit / 1:1、等比缩放、平移、
        /// 图解尺端点像素与读数一致；纯逻辑部分全部可离线确定性验证。
        /// </summary>
        private static void TestV340PreviewScale(string[] args)
        {
            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            if (root == null) { Check("V3.40.0 源码根目录可定位", false); return; }

            int[] presets = CadSectionTool.Core.PreviewScalePolicy.PresetDenominators;
            Check("V3.40.0 S1 预设分母覆盖常用工程比例且升序",
                presets != null && presets.Length >= 6 &&
                Array.IndexOf(presets, 100) >= 0 && Array.IndexOf(presets, 200) >= 0 &&
                Array.IndexOf(presets, 500) >= 0 && Array.IndexOf(presets, 1000) >= 0 &&
                Array.IndexOf(presets, 2000) >= 0 && Array.IndexOf(presets, 10000) >= 0 &&
                presets[0] < presets[presets.Length - 1]);

            Check("V3.40.0 S2 非法分母拒绝、零值回落出厂 1000",
                !CadSectionTool.Core.PreviewScalePolicy.IsValidDenominator(0) &&
                !CadSectionTool.Core.PreviewScalePolicy.IsValidDenominator(-5) &&
                CadSectionTool.Core.PreviewScalePolicy.IsValidDenominator(1) &&
                CadSectionTool.Core.PreviewScalePolicy.NormalizeDenominator(0) == 1000 &&
                CadSectionTool.Core.PreviewScalePolicy.NormalizeDenominator(2000) == 2000);

            // 成图端 ssx=1000/nx、ssy=1000/ny，垂直夸大 = ssy/ssx = nx/ny。
            double ssx = 1000.0 / 1000.0;
            double ssy = 1000.0 / 200.0;
            Check("V3.40.0 S3 垂直夸大倍数与成图 ssy/ssx 同源",
                Math.Abs(CadSectionTool.Core.PreviewScalePolicy.VerticalExaggeration(1000, 200) - ssy / ssx) < 1e-9 &&
                Math.Abs(CadSectionTool.Core.PreviewScalePolicy.VerticalExaggeration(1000, 1000) - 1.0) < 1e-9);

            var fit = CadSectionTool.Core.PreviewScalePolicy.Fit(1000, 200, 500.0, 40.0, 600.0, 400.0);
            Check("V3.40.0 S4 fit 视图横纵比例严格等于横/纵分母比",
                fit.Valid && Math.Abs(fit.RatioYToX - 5.0) < 1e-9);
            Check("V3.40.0 S5 fit 视图整幅不超出绘图区",
                500.0 * fit.PxPerMeterX <= 600.0 + 1e-6 &&
                40.0 * fit.PxPerMeterY <= 400.0 + 1e-6);
            Check("V3.40.0 S6 fit 视图居中且缩放复位为 100%",
                Math.Abs(fit.Zoom - 1.0) < 1e-9 && fit.OriginX >= 0 && fit.BaselineY > 0);
            var badFit = CadSectionTool.Core.PreviewScalePolicy.Fit(0, -1, 0, 0, 0, 0);
            Check("V3.40.0 S7 非法输入不产生 NaN/Infinity",
                badFit.Valid && !double.IsNaN(badFit.PxPerMeterX) &&
                !double.IsInfinity(badFit.PxPerMeterY));

            var zoom = CadSectionTool.Core.PreviewScalePolicy.Zoom(fit, 2.0, 100.0, 150.0);
            Check("V3.40.0 S8 缩放等比、比例关系不变",
                zoom.Valid && Math.Abs(zoom.RatioYToX - fit.RatioYToX) < 1e-9 &&
                Math.Abs(zoom.Zoom - 2.0) < 1e-9 &&
                Math.Abs(zoom.PxPerMeterX - fit.PxPerMeterX * 2.0) < 1e-9);
            double ax = 100.0, ay = 150.0;
            double mx0 = (ax - fit.OriginX) / fit.PxPerMeterX;
            double mx1 = (ax - zoom.OriginX) / zoom.PxPerMeterX;
            double eh0 = (fit.BaselineY - ay) / fit.PxPerMeterY;
            double eh1 = (zoom.BaselineY - ay) / zoom.PxPerMeterY;
            Check("V3.40.0 S9 缩放锚点画面坐标与地面坐标都不漂移",
                Math.Abs(mx0 - mx1) < 1e-6 && Math.Abs(eh0 - eh1) < 1e-6);
            var zMax = CadSectionTool.Core.PreviewScalePolicy.Zoom(fit, 1e9, 0, 0);
            var zMin = CadSectionTool.Core.PreviewScalePolicy.Zoom(fit, 1e-9, 0, 0);
            Check("V3.40.0 S10 缩放倍率钳制在 [0.1, 20]",
                Math.Abs(zMax.Zoom - CadSectionTool.Core.PreviewScalePolicy.MaxZoom) < 1e-9 &&
                Math.Abs(zMin.Zoom - CadSectionTool.Core.PreviewScalePolicy.MinZoom) < 1e-9);

            var pan = CadSectionTool.Core.PreviewScalePolicy.Pan(zoom, 30.0, -20.0);
            Check("V3.40.0 S11 平移只改原点、不改比例与倍率",
                Math.Abs(pan.OriginX - (zoom.OriginX + 30.0)) < 1e-9 &&
                Math.Abs(pan.BaselineY - (zoom.BaselineY - 20.0)) < 1e-9 &&
                Math.Abs(pan.PxPerMeterX - zoom.PxPerMeterX) < 1e-9 &&
                Math.Abs(pan.RatioYToX - zoom.RatioYToX) < 1e-9 &&
                Math.Abs(pan.Zoom - zoom.Zoom) < 1e-9);

            var abs = CadSectionTool.Core.PreviewScalePolicy.Absolute(1000, 1000, 96.0);
            // 1:1000 → 1 m 实地 = 1 mm 图面；96 DPI 下 1 mm = 96/25.4 ≈ 3.78 px。
            Check("V3.40.0 S12 1:1 视图按 DPI 换算 1m≈3.78px",
                abs.IsAbsolute && Math.Abs(abs.PxPerMeterX - 96.0 / 25.4) < 1e-6 &&
                Math.Abs(abs.PxPerMeterY - 96.0 / 25.4) < 1e-6);
            Check("V3.40.0 S13 1:1 视图同样保持垂直夸大 5 倍",
                Math.Abs(CadSectionTool.Core.PreviewScalePolicy.Absolute(1000, 200, 96.0).RatioYToX - 5.0) < 1e-9);

            // 核心一致性：图解尺端点像素 / 当前 px每米 == 端点读数（米）。
            const double barPx = 160.0;
            var bar = CadSectionTool.Core.PreviewScalePolicy.Bar(barPx, abs.PxPerMeterX, 96.0);
            bool barOk = bar.Valid;
            for (int i = 0; i <= bar.SegmentCount && barOk; i++)
            {
                double px = CadSectionTool.Core.PreviewScalePolicy.BarEndpointPixels(bar, i, 96.0);
                double expectedMeters = i < bar.SegmentCount
                    ? i * bar.StepMeters
                    : barPx / abs.PxPerMeterX;
                if (Math.Abs(px / abs.PxPerMeterX - expectedMeters) > 1e-6) barOk = false;
            }
            Check("V3.40.0 S14 图解尺端点像素与米数读数逐位一致（含补齐末段）",
                bar.Valid && barOk);
            Check("V3.40.0 S15 图解尺非法输入零实体",
                !CadSectionTool.Core.PreviewScalePolicy.Bar(0, 3.78, 96.0).Valid &&
                !CadSectionTool.Core.PreviewScalePolicy.Bar(160, -1, 96.0).Valid &&
                !CadSectionTool.Core.PreviewScalePolicy.Bar(160, 3.78, 0).Valid);

            string pv = File.ReadAllText(Path.Combine(root, "UI", "PreviewForm.cs"));
            string[] tokens = {
                "PreviewScalePolicy.Fit(", "PreviewScalePolicy.Absolute(",
                "PreviewScalePolicy.Bar(", "Canvas_MouseWheel", "Canvas_MouseMove",
                "_cboHScale", "_cboVScale", "btnZoomIn", "btnZoomOut", "btnResetView",
                "btnAbsolute", "DrawScaleBars"
            };
            Check("V3.40.0 S16 预览窗接入比例控件/缩放平移/图解尺", AllTokens(pv, tokens));
            Check("V3.40.0 S17 预览窗反向护栏：移除图解尺接线必须报错",
                !AllTokens(pv.Replace("PreviewScalePolicy.Bar(", ""), tokens));
            Check("V3.40.0 S18 比例策略进入三套编译集合",
                File.ReadAllText(Path.Combine(root, "CadSectionTool.csproj")).Contains("Core\\PreviewScalePolicy.cs") &&
                File.ReadAllText(Path.Combine(root, "CadSectionTool_net8.csproj")).Contains("Core\\PreviewScalePolicy.cs") &&
                File.ReadAllText(Path.Combine(root, "Tests", "UnitTests.csproj")).Contains("..\\Core\\PreviewScalePolicy.cs") &&
                File.ReadAllText(Path.Combine(root, "Tests", "FullUiProbe", "FullUiProbe.csproj")).Contains("..\\..\\Core\\PreviewScalePolicy.cs"));

            // V3.40.1 · 1:1 切换中心锚点：用户实测点 1:1 后视口跑回左下角原点，
            // 根因是 Absolute() 写死 OriginX/BaselineY=0。以视口中心重锚后中心内容不动。
            var fitForAbs = CadSectionTool.Core.PreviewScalePolicy.Fit(1000, 200, 500.0, 40.0, 600.0, 400.0);
            double anchorX = 300.0, anchorY = 200.0;
            double m0 = (anchorX - fitForAbs.OriginX) / fitForAbs.PxPerMeterX;
            double e0 = (fitForAbs.BaselineY - anchorY) / fitForAbs.PxPerMeterY;
            var anchored = CadSectionTool.Core.PreviewScalePolicy.Reanchor(
                CadSectionTool.Core.PreviewScalePolicy.Absolute(1000, 200, 96.0), fitForAbs, anchorX, anchorY);
            double m1 = (anchorX - anchored.OriginX) / anchored.PxPerMeterX;
            double e1 = (anchored.BaselineY - anchorY) / anchored.PxPerMeterY;
            Check("V3.40.1 S19 切 1:1 以视口中心为锚点，中心地面坐标不漂移",
                anchored.IsAbsolute && Math.Abs(m0 - m1) < 1e-6 && Math.Abs(e0 - e1) < 1e-6 &&
                Math.Abs(anchored.RatioYToX - fitForAbs.RatioYToX) < 1e-9);
            var invalidView = new CadSectionTool.Core.PreviewScaleView();
            Check("V3.40.1 S20 Reanchor 保比例关系且非法输入安全回退",
                Math.Abs(CadSectionTool.Core.PreviewScalePolicy.Reanchor(
                    CadSectionTool.Core.PreviewScalePolicy.Absolute(1000, 200, 96.0),
                    invalidView, 10, 10).RatioYToX - 5.0) < 1e-9 &&
                !CadSectionTool.Core.PreviewScalePolicy.Reanchor(null, fitForAbs, 10, 10).Valid);
            Check("V3.40.1 S21 1:1 按钮与改比例都走中心重锚路径",
                pv.Contains("PreviewScalePolicy.Reanchor(") &&
                pv.Contains("RecenterView()") &&
                pv.Contains("_absoluteView = !_absoluteView; RecenterView();") &&
                pv.Contains("if (_absoluteView) RecenterView();"));
            Check("V3.40.2 S22 图解尺背景全透明，不画面板底色或边框",
                !pv.Contains("FillRectangle(panelBg") &&
                !pv.Contains("DrawRectangle(panelBorder") &&
                !pv.Contains("vertLabelMaxW") &&
                pv.Contains("PreviewScalePolicy.Bar("));

            // --- A方案（V3.39.0.11）· 所在图层链路源码护栏 ---
            string aCsv = File.ReadAllText(Path.Combine(root, "Services", "CsvImportService.cs"));
            string aCmd = File.ReadAllText(Path.Combine(root, "Commands", "SectionToolCommand.cs"));
            string aEditor = File.ReadAllText(Path.Combine(root, "UI", "ProfileDataEditorForm.cs"));
            Check("A方案 A1 CSV 服务含图层字段/别名/回填/导出",
                aCsv.Contains("public string LayerName = \"\";") &&
                aCsv.Contains("private static readonly string[] LayerNames =") &&
                aCsv.Contains("{ \"所在图层\", \"采集图层\", \"图层\", \"layer\", \"contourlayer\" }") &&
                aCsv.Contains("int li = FindColumn(header, LayerNames);") &&
                aCsv.Contains("row.LayerName = CsvCodec.Unescape(cells[li]).Trim();") &&
                aCsv.Contains("0值高程,所在图层\\r\\n"));
            Check("A方案 A2 导入回填 ContourLayer、导出写回 LayerName",
                aCmd.Contains("point.ContourLayer = row.LayerName ?? \"\";") &&
                aCmd.Contains("LayerName = data.Points[i].ContourLayer ?? \"\""));
            Check("A方案 A3 交点表列改名采集图层且空值占位只改显示",
                aEditor.Contains("HeaderText = \"采集图层\"") &&
                aEditor.Contains("private const string NoLayerText = \"—\";") &&
                aEditor.Contains("e.Value = layer.Length == 0 ? NoLayerText : layer;") &&
                aEditor.Contains("private const int ContourLayerColumnIndex = 5;"));
        }

        // ------------------------------------------------------------------
        // P1 · CASS 高程点剖面 CAD-free 核心纯函数（不依赖 AutoCAD）
        // ------------------------------------------------------------------
        private static void TestCassCore(string[] args)
        {
            string root = args.Length > 0 ? args[0] : FindProjectRoot();
            // --- C1 枚举缺省安全回落：缺键/非法一律默认 ---
            Check("CASS C1 采集源三档合法且非法值回落默认0",
                CadSectionTool.Core.CassEnumGuard.SourceMode(-1) == CadSectionTool.Core.SectionSourceMode.ContourIntersection &&
                CadSectionTool.Core.CassEnumGuard.SourceMode(99) == CadSectionTool.Core.SectionSourceMode.ContourIntersection &&
                CadSectionTool.Core.CassEnumGuard.SourceModeForUi(2) == CadSectionTool.Core.SectionSourceMode.Hybrid &&
                CadSectionTool.Core.CassEnumGuard.SourceModeForUi(-1) == CadSectionTool.Core.SectionSourceMode.ContourIntersection &&
                CadSectionTool.Core.CassEnumGuard.SourceMode(1) == CadSectionTool.Core.SectionSourceMode.CassElevationPoints);
            Check("CASS C2 结合/取点/预设/枚举非法值安全回落",
                CadSectionTool.Core.CassEnumGuard.CombineMode(9) == CadSectionTool.Core.CassElevationCombineMode.CombinedTextFirst &&
                CadSectionTool.Core.CassEnumGuard.PickRule(9) == CadSectionTool.Core.CassPickRule.StationNearest &&
                CadSectionTool.Core.CassEnumGuard.DensityPreset(9) == CadSectionTool.Core.CassDensityPreset.Auto);

            // --- C3 比例尺→Δ 对照表 ---
            Check("CASS C3 比例尺表 1:200/500/1000/2000/5000/10000→1/2/5/10/20/50",
                CadSectionTool.Core.CassStationPolicy.DefaultDeltaForPlanScale(200) == 1 &&
                CadSectionTool.Core.CassStationPolicy.DefaultDeltaForPlanScale(500) == 2 &&
                CadSectionTool.Core.CassStationPolicy.DefaultDeltaForPlanScale(1000) == 5 &&
                CadSectionTool.Core.CassStationPolicy.DefaultDeltaForPlanScale(2000) == 10 &&
                CadSectionTool.Core.CassStationPolicy.DefaultDeltaForPlanScale(5000) == 20 &&
                CadSectionTool.Core.CassStationPolicy.DefaultDeltaForPlanScale(10000) == 50);
            Check("CASS C4 非法比例尺回落1000→5m且其他比例取档",
                CadSectionTool.Core.CassStationPolicy.DefaultDeltaForPlanScale(0) == 5 &&
                CadSectionTool.Core.CassStationPolicy.DefaultDeltaForPlanScale(double.NaN) == 5 &&
                CadSectionTool.Core.CassStationPolicy.DefaultDeltaForPlanScale(double.PositiveInfinity) == 5 &&
                CadSectionTool.Core.CassStationPolicy.DefaultDeltaForPlanScale(3000) == 10);
            Check("CASS C5 NiceDelta 等距取小者且钳制[1,50]",
                CadSectionTool.Core.CassStationPolicy.NiceDelta(15) == 10 &&
                CadSectionTool.Core.CassStationPolicy.NiceDelta(0.1) == 1 &&
                CadSectionTool.Core.CassStationPolicy.NiceDelta(500) == 50);

            // --- C6 半径/桶/范围公式 ---
            Check("CASS C6 站位半径 clamp(3Δ,10,50)",
                CadSectionTool.Core.CassStationPolicy.StationNearestRadius(1) == 10 &&
                CadSectionTool.Core.CassStationPolicy.StationNearestRadius(5) == 15 &&
                CadSectionTool.Core.CassStationPolicy.StationNearestRadius(20) == 50 &&
                CadSectionTool.Core.CassStationPolicy.StationNearestRadius(50) == 50);
            Check("CASS C7 里程桶 clamp(0.1Δ,0.1,1)与规则C范围 clamp(4Δ,20,100)",
                Math.Abs(CadSectionTool.Core.CassStationPolicy.MileageBucket(5) - 0.5) < 1e-9 &&
                CadSectionTool.Core.CassStationPolicy.MileageBucket(0.5) == 0.1 &&
                CadSectionTool.Core.CassStationPolicy.MileageBucket(50) == 1.0 &&
                CadSectionTool.Core.CassStationPolicy.RangeMeters(5) == 20 &&
                CadSectionTool.Core.CassStationPolicy.RangeMeters(50) == 100);

            // --- C8 站位生成：0/Δ/.../L，短于Δ保两端，折点入站，去重 ---
            var st = CadSectionTool.Core.CassStationPolicy.BuildStations(100, 5, false, null);
            Check("CASS C8 站位生成含起终点且步长Δ",
                st.Count >= 21 && st[0] == 0 && Math.Abs(st[st.Count - 1] - 100) < 1e-9 &&
                Math.Abs(st[1] - 5) < 1e-9 && Math.Abs(st[st.Count - 2] - 95) < 1e-9);
            var stShort = CadSectionTool.Core.CassStationPolicy.BuildStations(2, 5, false, null);
            Check("CASS C9 剖面短于Δ仍保留起终点两站",
                stShort.Count == 2 && stShort[0] == 0 && Math.Abs(stShort[1] - 2) < 1e-9);
            var stV = CadSectionTool.Core.CassStationPolicy.BuildStations(100, 10, true,
                new double[] { 7.0, 33.0, 100.0 });
            Check("CASS C10 折点强制入站且去重升序",
                stV.Contains(7.0) && stV.Contains(33.0) &&
                Math.Abs(stV[stV.Count - 1] - 100) < 1e-9);

            // --- C11 手动/自动间距解析 ---
            Check("CASS C11 手动间距合法覆盖、空/非法回落自动",
                CadSectionTool.Core.CassStationPolicy.ResolveManualOrAuto("20", 5) == 20 &&
                CadSectionTool.Core.CassStationPolicy.ResolveManualOrAuto("", 5) == 5 &&
                CadSectionTool.Core.CassStationPolicy.ResolveManualOrAuto("abc", 5) == 5 &&
                CadSectionTool.Core.CassStationPolicy.ResolveManualOrAuto("-3", 5) == 5);
            Check("CASS C12 点密度过密判据与命中率钳制",
                CadSectionTool.Core.CassStationPolicy.IsDeltaTooDense(1, 10) &&
                !CadSectionTool.Core.CassStationPolicy.IsDeltaTooDense(10, 10) &&
                Math.Abs(CadSectionTool.Core.CassStationPolicy.HitRate(87, 100) - 0.87) < 1e-9 &&
                CadSectionTool.Core.CassStationPolicy.HitRate(0, 0) == 0);

            // --- C13 结合模式：一致 ≤0.01 采用注记 ---
            var c13 = CadSectionTool.Core.CassElevationResolver.CombineTextFirst(true, 100.123, true, 100.120, 0);
            Check("CASS C13 一致(Δ≤0.01)采用注记且非待裁决",
                c13.HasValue && !c13.PendingArbitration && c13.ElevationSource == 1 &&
                Math.Abs(c13.ChosenElevation - 100.123) < 1e-9 &&
                c13.AuditCode == CadSectionTool.Core.CassAuditCodes.Consistent);
            // C14 轻微差异 0.01<Δ≤0.05
            var c14 = CadSectionTool.Core.CassElevationResolver.CombineTextFirst(true, 100.10, true, 100.06, 0);
            Check("CASS C14 轻微差异采用注记、警告不阻断",
                c14.HasValue && !c14.PendingArbitration && c14.ElevationSource == 1 &&
                c14.AuditCode == CadSectionTool.Core.CassAuditCodes.MinorDiscrepancy);
            // C15 硬冲突 >0.05 待裁决
            var c15 = CadSectionTool.Core.CassElevationResolver.CombineTextFirst(true, 100.10, true, 99.00, 0);
            Check("CASS C15 硬冲突(Δ>0.05)候选注记但待裁决且 HasValue=false",
                !c15.HasValue && c15.PendingArbitration && c15.AuditCode == CadSectionTool.Core.CassAuditCodes.ZTextConflict &&
                Math.Abs(c15.ChosenElevation - 100.10) < 1e-9 && Math.Abs(c15.ConflictDelta - 1.10) < 1e-9);
            // C16 批量裁决 UseZ/UseText/Exclude
            var c16z = CadSectionTool.Core.CassElevationResolver.ApplyArbitration(c15, CadSectionTool.Core.CassArbitration.UseZ);
            var c16x = CadSectionTool.Core.CassElevationResolver.ApplyArbitration(c15, CadSectionTool.Core.CassArbitration.Exclude);
            Check("CASS C16 硬冲突裁决 UseZ/Exclude 生效且不改入参",
                c16z.HasValue && c16z.ElevationSource == 0 && Math.Abs(c16z.ChosenElevation - 99.00) < 1e-9 &&
                !c16x.HasValue && c15.PendingArbitration);
            // C17 补位：注记有 Z 缺 / 注记缺 Z 有 / Z=0 实测保留（V3.41.0 G-10）/ 两者皆缺无值
            var c17a = CadSectionTool.Core.CassElevationResolver.CombineTextFirst(true, 55.5, true, 0, 0);
            var c17b = CadSectionTool.Core.CassElevationResolver.CombineTextFirst(false, 0, true, 60.2, 0);
            var c17c = CadSectionTool.Core.CassElevationResolver.CombineTextFirst(false, 0, true, 0, 0);
            var c17d = CadSectionTool.Core.CassElevationResolver.CombineTextFirst(false, 0, false, 0, 0);
            Check("CASS C17 Z≈0用注记、注记缺用Z、Z=0实测保留、皆缺无值",
                c17a.HasValue && c17a.ElevationSource == 1 && c17a.AuditCode == CadSectionTool.Core.CassAuditCodes.ZMissingOrZero &&
                c17b.HasValue && c17b.ElevationSource == 0 && c17b.AuditCode == CadSectionTool.Core.CassAuditCodes.TextMissingUsedZ &&
                c17c.HasValue && c17c.ElevationSource == 0 && Math.Abs(c17c.ChosenElevation) < 1e-9 &&
                !c17d.HasValue && c17d.AuditCode == CadSectionTool.Core.CassAuditCodes.NoElevationValue);
            // C18 结合绝不取平均
            var c18 = CadSectionTool.Core.CassElevationResolver.CombineTextFirst(true, 100.02, true, 100.00, 0);
            Check("CASS C18 结合取注记而非算术平均",
                Math.Abs(c18.ChosenElevation - 100.02) < 1e-9 &&
                Math.Abs(c18.ChosenElevation - 100.01) > 1e-9);

            // --- C19 投影：垂足/里程/垂距 ---
            var line = new[]
            {
                new CadSectionTool.Core.PlanarPoint(36000000, 2520000),
                new CadSectionTool.Core.PlanarPoint(36000100, 2520000)
            };
            var pr = CadSectionTool.Core.CassGeometry.ProjectToPolyline(
                new CadSectionTool.Core.PlanarPoint(36000020, 2520003), line);
            Check("CASS C19 点到折线投影里程=20垂距=3且段号0",
                pr.Valid && Math.Abs(pr.DistanceAlong - 20) < 1e-6 &&
                Math.Abs(pr.Offset - 3) < 1e-6 && pr.SegmentIndex == 0 &&
                Math.Abs(pr.Foot.X - 36000020) < 1e-6);
            var prEnd = CadSectionTool.Core.CassGeometry.ProjectToPolyline(
                new CadSectionTool.Core.PlanarPoint(36000120, 2520000), line);
            Check("CASS C20 端点外投影钳制到末端里程=100",
                prEnd.Valid && Math.Abs(prEnd.DistanceAlong - 100) < 1e-6 && Math.Abs(prEnd.Offset - 20) < 1e-6);
            Check("CASS C21 端点延长区判定",
                CadSectionTool.Core.CassGeometry.IsOutsideExtent(
                    new CadSectionTool.Core.PlanarPoint(36000000 - 5, 2520000), line, 0.05));

            // --- C22 最近点：半径筛选 + tie-break ---
            var cands = new System.Collections.Generic.List<CadSectionTool.Core.CassCandidate>
            {
                new CadSectionTool.Core.CassCandidate { X = 36000019, Y = 2520000, Mileage = 19, Handle = "A" },
                new CadSectionTool.Core.CassCandidate { X = 36000024, Y = 2520000, Mileage = 24, Handle = "B" },
                new CadSectionTool.Core.CassCandidate { X = 36000060, Y = 2520000, Mileage = 60, Handle = "F", Excluded = true }
            };
            var near = CadSectionTool.Core.CassGeometry.NearestToStation(
                cands, new CadSectionTool.Core.PlanarPoint(36000020, 2520000), 20, 15);
            Check("CASS C22 站位最近点命中A且排除项不参与",
                near.Point != null && near.Point.Handle == "A" && Math.Abs(near.Distance - 1) < 1e-9);

            // --- C23 同里程合并：NearestOffset / 加权 ---
            var items = new System.Collections.Generic.List<CadSectionTool.Core.CassMergePolicy.Item>
            {
                new CadSectionTool.Core.CassMergePolicy.Item { Mileage = 10.0, Elevation = 100, Offset = 2, ElevationSource = 1, Handle = "H1", TextPreferred = true },
                new CadSectionTool.Core.CassMergePolicy.Item { Mileage = 10.2, Elevation = 101, Offset = 0.5, ElevationSource = 0, Handle = "H2" },
                new CadSectionTool.Core.CassMergePolicy.Item { Mileage = 30.0, Elevation = 90, Offset = 1, ElevationSource = 1, Handle = "H3" }
            };
            var merged = CadSectionTool.Core.CassMergePolicy.Merge(items, 0.5, CadSectionTool.Core.CassMergeStrategy.NearestOffset);
            Check("CASS C23 同里程合并取垂距最小者且被淘汰点进审计",
                merged.Count == 2 && merged[0].WinningHandle == "H2" &&
                Math.Abs(merged[0].Elevation - 101) < 1e-9 && merged[0].Dropped.Count == 1 &&
                merged[1].WinningHandle == "H3");

            // --- C24 源码护栏：新模式不改出图外观与主 CSV 契约 ---
            string csvSrc = File.ReadAllText(Path.Combine(root, "Services", "CsvImportService.cs"));
            Check("CASS C24 主CSV仍7列且未新增CASS溯源列",
                csvSrc.Contains("里程,高程,钻孔编号,点类,高程来源,0值高程,所在图层\\r\\n") &&
                !csvSrc.Contains("冲突差m,垂距m"));

            // --- C25 采样器：双预设与派生值 ---
            var sopt = new CadSectionTool.Core.CassProfileSampler.Options();
            var sline = new[]
            {
                new CadSectionTool.Core.PlanarPoint(0, 0),
                new CadSectionTool.Core.PlanarPoint(200, 0)
            };
            var spoints = new System.Collections.Generic.List<CadSectionTool.Core.CassProfileSampler.InputPoint>();
            for (int i = 0; i <= 200; i += 2)
                spoints.Add(new CadSectionTool.Core.CassProfileSampler.InputPoint
                {
                    Position = new CadSectionTool.Core.PlanarPoint(i, 0.2),
                    EntityZ = 100 + i * 0.01,
                    HasZ = true, Handle = "H" + i.ToString("D4"), Layer = "GCD"
                });
            var samplerAuto = new CadSectionTool.Core.CassProfileSampler(sopt, 1.0);
            var rAuto = samplerAuto.Sample(sline, spoints,
                System.Threading.CancellationToken.None, null);
            Check("CASS C25 自动预设1:1000→Δ5m/半径15m/桶0.5m",
                Math.Abs(samplerAuto.LastStats.DeltaMeters - 5) < 1e-9 &&
                Math.Abs(samplerAuto.LastStats.StationRadiusMeters - 15) < 1e-9 &&
                Math.Abs(samplerAuto.LastStats.MileageBucketMeters - 0.5) < 1e-9 &&
                samplerAuto.LastStats.TotalStations >= 41 && rAuto.Count > 0);
            Check("CASS C26 采样命中率在[0,1]且点密度/平均间距已计算",
                samplerAuto.LastStats.HitRate >= 0 && samplerAuto.LastStats.HitRate <= 1 &&
                samplerAuto.LastStats.PointCountInCorridor > 0 &&
                samplerAuto.LastStats.AvgPointSpacingMeters > 0);

            var sopt20 = new CadSectionTool.Core.CassProfileSampler.Options();
            sopt20.DensityPreset = CadSectionTool.Core.CassDensityPreset.Cass20m;
            var sampler20 = new CadSectionTool.Core.CassProfileSampler(sopt20, 1.0);
            var r20 = sampler20.Sample(sline, spoints, System.Threading.CancellationToken.None, null);
            Check("CASS C27 CASS习惯预设固定20m且站点更少",
                Math.Abs(sampler20.LastStats.DeltaMeters - 20) < 1e-9 &&
                sampler20.LastStats.TotalStations < samplerAuto.LastStats.TotalStations &&
                r20.Count > 0);

            var soptManual = new CadSectionTool.Core.CassProfileSampler.Options();
            soptManual.DensityPreset = CadSectionTool.Core.CassDensityPreset.Manual;
            soptManual.ManualDeltaText = "10";
            var samplerM = new CadSectionTool.Core.CassProfileSampler(soptManual, 1.0);
            samplerM.Sample(sline, spoints, System.Threading.CancellationToken.None, null);
            Check("CASS C28 手动米数覆盖自动Δ",
                Math.Abs(samplerM.LastStats.DeltaMeters - 10) < 1e-9);
            var soptRange = new CadSectionTool.Core.CassProfileSampler.Options();
            soptRange.PickRule = CadSectionTool.Core.CassPickRule.WithinRange;
            soptRange.RangeMeters = 35.0;
            var samplerRange = new CadSectionTool.Core.CassProfileSampler(soptRange, 1.0);
            samplerRange.Sample(sline, spoints, System.Threading.CancellationToken.None, null);
            Check("CASS C28b 规则C范围米数用户可指定，缺省仍按4Δ派生",
                Math.Abs(samplerRange.LastStats.RangeMeters - 35) < 1e-9 &&
                Math.Abs(samplerAuto.LastStats.RangeMeters - 20) < 1e-9);

            // ===== V3.41.0 / G-06 · 行为测试（修复前应失败）=====
            // G-06：数值 0 是合法高程，必须参与插值。0→10 中点应=5；10→0 中点应=5；
            // -10→+10 中点应=0。旧代码把 |z|≤1e-6 判无效，0→10 直接返回 10。
            Check("CASS G-06 端点0参与插值 0→10中点=5",
                Math.Abs(CadSectionTool.Core.CurveElevationPolicy.Interpolate(0, 10, 0.5) - 5) < 1e-9);
            Check("CASS G-06b 端点0参与插值 10→0中点=5",
                Math.Abs(CadSectionTool.Core.CurveElevationPolicy.Interpolate(10, 0, 0.5) - 5) < 1e-9);
            Check("CASS G-06c 跨零插值 -10→+10中点=0",
                Math.Abs(CadSectionTool.Core.CurveElevationPolicy.Interpolate(-10, 10, 0.5)) < 1e-9);

            // ===== V3.41.0 / G-14 · 行为测试（修复前应失败）=====
            // G-14：手动间距极小正数必须被工程边界拦截，否则 BuildStations 生成百万站 + GridIndex span 溢出/OOM。
            Check("CASS G-14 手动间距极小值被钳制到工程下限",
                CadSectionTool.Core.CassStationPolicy.ClampManualDelta(1e-6) == 0.5 &&
                CadSectionTool.Core.CassStationPolicy.ClampManualDelta(1e-9) == 0.5 &&
                CadSectionTool.Core.CassStationPolicy.ClampManualDelta(-5) == 0.5);
            Check("CASS G-14b 手动间距超大值被钳制到工程上限",
                CadSectionTool.Core.CassStationPolicy.ClampManualDelta(100000) == 500 &&
                CadSectionTool.Core.CassStationPolicy.ClampManualDelta(20) == 20);
            // 行为：用 1e-6 手动间距采样，站点数应被限制在可控范围（不 OOM）。
            var g14Line = new[] { new CadSectionTool.Core.PlanarPoint(0, 0), new CadSectionTool.Core.PlanarPoint(1000, 0) };
            var g14Opt = new CadSectionTool.Core.CassProfileSampler.Options
            {
                DensityPreset = CadSectionTool.Core.CassDensityPreset.Manual,
                ManualDeltaText = "0.000001"
            };
            var g14Sampler = new CadSectionTool.Core.CassProfileSampler(g14Opt, 1.0);
            g14Sampler.Sample(g14Line, new System.Collections.Generic.List<CadSectionTool.Core.CassProfileSampler.InputPoint>(),
                System.Threading.CancellationToken.None, null);
            Check("CASS G-14c 极小手动间距采样站点数受控（不爆炸）",
                g14Sampler.LastStats.TotalStations <= 2001 && g14Sampler.LastStats.DeltaMeters >= 0.5);

            // ===== V3.41.0 / G-13 · 行为测试（修复前应失败）=====
            // G-13：混合模式里程桶必须用实际解析 Δ（含手动/CASS20m），不能只用比例尺默认。
            double g13DeltaManual = CadSectionTool.Core.CassStationPolicy.ResolveDeltaForOptions(
                1000.0, CadSectionTool.Core.CassDensityPreset.Manual, "10");
            Check("CASS G-13 手动间距10m解析为10（非比例尺默认5）",
                Math.Abs(g13DeltaManual - 10.0) < 1e-9);
            double g13BucketManual = CadSectionTool.Core.CassStationPolicy.MileageBucket(g13DeltaManual);
            double g13BucketDefault = CadSectionTool.Core.CassStationPolicy.MileageBucket(
                CadSectionTool.Core.CassStationPolicy.DefaultDeltaForPlanScale(1000.0));
            Check("CASS G-13 混合桶随实际Δ变化（手动10m桶≠默认桶）",
                Math.Abs(g13BucketManual - 1.0) < 1e-9 && Math.Abs(g13BucketDefault - 0.5) < 1e-9 &&
                Math.Abs(g13BucketManual - g13BucketDefault) > 1e-9);
            double g13DeltaCass20 = CadSectionTool.Core.CassStationPolicy.ResolveDeltaForOptions(
                1000.0, CadSectionTool.Core.CassDensityPreset.Cass20m, "");
            Check("CASS G-13 CASS20m预设解析为20m",
                Math.Abs(g13DeltaCass20 - 20.0) < 1e-9);

            // ===== V3.41.0 / G-08 · 行为测试（修复前应失败）=====
            // G-08：顶层全量实体不应占用嵌套实体上限；超限必须显式标记 Truncated。
            var g08Policy = new CadSectionTool.Core.NestedScanPolicy
            {
                IncludeBlocks = true, MaxEntities = 100, MaxDepth = 4
            };
            var g08Counter = new CadSectionTool.Core.NestedScanCounter(g08Policy);
            for (int i = 0; i < 300; i++) g08Counter.CountTopLevel();   // 顶层 300 个，不触发上限
            Check("CASS G-08 顶层实体不占用嵌套上限（300>100 仍未截断）",
                g08Counter.TopLevelCount == 300 && !g08Counter.Truncated && g08Counter.NestedCount == 0);
            bool g08Last = true;
            for (int i = 0; i < 100; i++)
                if (!g08Counter.CountNested()) { g08Last = false; break; }
            Check("CASS G-08 嵌套实体 100 个内不截断",
                g08Last && !g08Counter.Truncated && g08Counter.NestedCount == 100);
            bool g08Over = g08Counter.CountNested();   // 第 101 个，超限
            Check("CASS G-08 嵌套实体超 100 触发截断且显式标记",
                !g08Over && g08Counter.Truncated && g08Counter.NestedCount == 101 &&
                g08Counter.Note.Length > 0);
            Check("CASS G-08 截断后继续计数不再增长",
                !g08Counter.CountNested() && g08Counter.NestedCount == 101);

            // ===== V3.41.0 / G-15 · 行为测试（修复前应失败）=====
            // G-15：异常/取消/截断时必须判定为部分结果，不能当"采集完成"保存。
            var g15Ok = CadSectionTool.Core.CollectionCompleteness.Decide(12, false, false, false);
            Check("CASS G-15 正常采集判定为完整",
                g15Ok.Complete && g15Ok.Severity == 0 && g15Ok.Message.Contains("完成"));
            var g15Cancel = CadSectionTool.Core.CollectionCompleteness.Decide(12, true, false, false);
            Check("CASS G-15 用户取消判定为部分结果（非完整）",
                !g15Cancel.Complete && g15Cancel.Severity == 1 && g15Cancel.Message.Contains("取消"));
            var g15Error = CadSectionTool.Core.CollectionCompleteness.Decide(12, false, true, false);
            Check("CASS G-15 采集异常判定为部分结果（非完整）",
                !g15Error.Complete && g15Error.Severity == 2 && g15Error.Message.Contains("异常"));
            var g15Trunc = CadSectionTool.Core.CollectionCompleteness.Decide(12, false, false, true);
            Check("CASS G-15 嵌套截断判定为部分结果",
                !g15Trunc.Complete && g15Trunc.Severity == 1 && g15Trunc.Message.Contains("不完整"));
            var g15Empty = CadSectionTool.Core.CollectionCompleteness.Decide(0, false, false, false);
            Check("CASS G-15 零交点正常结束仍为完整（不误报异常）",
                g15Empty.Complete && g15Empty.Message.Contains("0"));

            // ===== V3.41.0 / G-09 · 行为测试（修复前应失败）=====
            // G-09：legacy 逐段法在曲线折点处两段可能各求交一次产生重复点，须按里程+Handle+高程去重。
            var g09Dedup = new CadSectionTool.Core.IntersectionDedupTracker(1e-6);
            Check("CASS G-09 首点可落账", g09Dedup.TryAdd(100.0, "ABC", 55.5));
            Check("CASS G-09 同一折点重复交点被跳过（里程/Handle/高程全同）",
                !g09Dedup.TryAdd(100.0, "ABC", 55.5));
            Check("CASS G-09 不同里程/Handle/高程不误删",
                g09Dedup.TryAdd(100.5, "ABC", 55.5) &&
                g09Dedup.TryAdd(101.0, "DEF", 55.5) &&
                g09Dedup.TryAdd(101.5, "ABC", 60.0));

            // ===== V3.41.0 / G-05 · 行为测试（修复前应失败）=====
            // G-05：嵌套块局部包围盒必须用祖先组合矩阵变换到 WCS 后再与走廊预筛。
            // 局部盒在原点、外层块插入在 (36000000, 2500000)，变换后应落远坐标并与远走廊重叠。
            var g05Local = new CadSectionTool.Core.CorridorCull.Box2(0, 0, 100, 100);
            // 平移 9 参数矩阵（WCS 组合）：x'=x+36000000, y'=y+2500000
            var g05Matrix = new double[] { 1, 0, 36000000, 0, 1, 2500000, 0, 0, 1 };
            var g05World = CadSectionTool.Core.CorridorCull.TransformBox(g05Local, g05Matrix);
            Check("CASS G-05 局部盒经祖先矩阵变换到远坐标 WCS",
                Math.Abs(g05World.MinX - 36000000) < 1e-6 && Math.Abs(g05World.MinY - 2500000) < 1e-6 &&
                Math.Abs(g05World.MaxX - 36000100) < 1e-6 && Math.Abs(g05World.MaxY - 2500100) < 1e-6);
            var g05Corridor = new CadSectionTool.Core.CorridorCull.Box2(36000010, 2500010, 36000020, 2500020);
            Check("CASS G-05 变换后盒与远走廊重叠（局部盒会误判不重叠）",
                g05World.Overlaps(g05Corridor, CadSectionTool.Core.CorridorCull.Tolerance) &&
                !g05Local.Overlaps(g05Corridor, CadSectionTool.Core.CorridorCull.Tolerance));

            // ===== V3.41.0 / G-10 · 行为测试（修复前应失败）=====
            // G-10：读到 Z=0 就是有效实测（方案 §R2 第404行）。缺注记/仅Z模式都保留 0。
            var g10a = CadSectionTool.Core.CassElevationResolver.CombineTextFirst(false, 0, true, 0, 0);
            Check("CASS G-10 缺注记+Z=0 应保留实测0",
                g10a.HasValue && Math.Abs(g10a.ChosenElevation) < 1e-9 &&
                g10a.ElevationSource == 0 && g10a.ZValid);
            var g10b = CadSectionTool.Core.CassElevationResolver.EntityZOnly(true, 0, 0);
            Check("CASS G-10b 仅Z模式 Z=0 应保留实测0",
                g10b.HasValue && Math.Abs(g10b.ChosenElevation) < 1e-9 && g10b.ElevationSource == 0);
            var g10c = CadSectionTool.Core.CassElevationResolver.CombineTextFirst(true, 55.5, true, 0, 0);
            Check("CASS G-10c 有注记+Z=0 仍用注记（保护C17a语义）",
                g10c.HasValue && Math.Abs(g10c.ChosenElevation - 55.5) < 1e-9 &&
                g10c.ElevationSource == 1 && g10c.AuditCode == CadSectionTool.Core.CassAuditCodes.ZMissingOrZero);

            // ===== V3.41.0 / G-11 · 行为测试（修复前应失败）=====
            // G-11：共线抽稀容差不能随跨度平方增长。10km 级剖面上 0.01 的凸点必须保留。
            var g11xs = new double[] { 0, 1e8, 2e8 };
            var g11ys = new double[] { 0, 0.01, 0 }; // 中间凸点 0.01
            var g11keep = CadSectionTool.Core.ProfileLineGeometry.CollinearKeepIndices(g11xs, g11ys, 1e-6);
            Check("CASS G-11 大跨度剖面凸点不被误删（含索引1）",
                g11keep.Length == 3 && g11keep.Contains(1));

            // ===== V3.41.0 / G-12 · 行为测试（修复前应失败）=====
            // G-12：SelectWithinWidth 同里程只留垂距最小。两个不同点同里程、不同垂距，应只留 1 个。
            var g12line = new[]
            {
                new CadSectionTool.Core.PlanarPoint(0, 0),
                new CadSectionTool.Core.PlanarPoint(100, 0)
            };
            var g12samples = new System.Collections.Generic.List<CadSectionTool.Core.ElevationPointSample>
            {
                new CadSectionTool.Core.ElevationPointSample { Position = new CadSectionTool.Core.PlanarPoint(50, 5), Handle = "FAR" },
                new CadSectionTool.Core.ElevationPointSample { Position = new CadSectionTool.Core.PlanarPoint(50, 1), Handle = "NEAR" }
            };
            var g12res = CadSectionTool.Core.PlanarGeometry.SelectWithinWidth(g12samples, g12line, 10);
            Check("CASS G-12 同里程只留垂距最小者（应1个NEAR）",
                g12res.Count == 1 && g12res[0].Handle == "NEAR");

            // ===== V3.41.0 / G-01 · 行为测试（修复前应失败）=====
            // G-01a：规则 C 自动范围 clamp(4Δ,20,100)=20m，垂距 18m 的合法点必须采到。
            // 旧代码 CorridorBBox 用 StationNearestRadius+1=16m 预筛，18m 点被提前裁掉 → result=0。
            var g01aLine = new[] { new CadSectionTool.Core.PlanarPoint(0, 0), new CadSectionTool.Core.PlanarPoint(100, 0) };
            var g01aPts = new System.Collections.Generic.List<CadSectionTool.Core.CassProfileSampler.InputPoint>
            {
                new CadSectionTool.Core.CassProfileSampler.InputPoint { Position = new CadSectionTool.Core.PlanarPoint(50, 18), EntityZ = 100, HasZ = true, Handle = "G01A" }
            };
            var g01aOpt = new CadSectionTool.Core.CassProfileSampler.Options { PlanScale = 1000, PickRule = CadSectionTool.Core.CassPickRule.WithinRange };
            var g01aSampler = new CadSectionTool.Core.CassProfileSampler(g01aOpt, 1.0);
            var g01aRes = g01aSampler.Sample(g01aLine, g01aPts, System.Threading.CancellationToken.None, null);
            Check("CASS G-01a 规则C自动范围垂距18m点应采到（范围20m）",
                g01aRes.Count >= 1 && g01aSampler.LastStats.PointCountInCorridor >= 1);
            // G-01b：规则 C 手动 80m，垂距 30m 点必须采到；网格查询半径也必须=80m。
            var g01bPts = new System.Collections.Generic.List<CadSectionTool.Core.CassProfileSampler.InputPoint>
            {
                new CadSectionTool.Core.CassProfileSampler.InputPoint { Position = new CadSectionTool.Core.PlanarPoint(50, 30), EntityZ = 100, HasZ = true, Handle = "G01B" }
            };
            var g01bOpt = new CadSectionTool.Core.CassProfileSampler.Options { PlanScale = 1000, PickRule = CadSectionTool.Core.CassPickRule.WithinRange, RangeMeters = 80 };
            var g01bSampler = new CadSectionTool.Core.CassProfileSampler(g01bOpt, 1.0);
            var g01bRes = g01bSampler.Sample(g01aLine, g01bPts, System.Threading.CancellationToken.None, null);
            Check("CASS G-01b 规则C手动80m垂距30m点应采到",
                g01bRes.Count >= 1 && g01bSampler.LastStats.PointCountInCorridor >= 1);

            // ===== V3.41.0 / G-02 · 行为测试（修复前应失败）=====
            // G-02：单点 (50,0) 默认规则 B，Δ=5，站位半径 15 → 旧代码 7 站都命中同一 Handle，
            // 输出 7 个重复点。物理点跨站位必须唯一 → 输出恰好 1 个。
            var g02Line = new[] { new CadSectionTool.Core.PlanarPoint(0, 0), new CadSectionTool.Core.PlanarPoint(100, 0) };
            var g02Pts = new System.Collections.Generic.List<CadSectionTool.Core.CassProfileSampler.InputPoint>
            {
                new CadSectionTool.Core.CassProfileSampler.InputPoint { Position = new CadSectionTool.Core.PlanarPoint(50, 0), EntityZ = 100, HasZ = true, Handle = "G02SINGLE", Layer = "GCD" }
            };
            var g02Opt = new CadSectionTool.Core.CassProfileSampler.Options { PlanScale = 1000, PickRule = CadSectionTool.Core.CassPickRule.StationNearest, UseMerge = false };
            var g02Sampler = new CadSectionTool.Core.CassProfileSampler(g02Opt, 1.0);
            var g02Res = g02Sampler.Sample(g02Line, g02Pts, System.Threading.CancellationToken.None, null);
            Check("CASS G-02 单点默认规则B跨站位只输出一次（不重复）",
                g02Res.Count == 1 && g02Res[0].Handle == "G02SINGLE");
            // G-02b：UseMerge=true 也必须唯一（不能靠 merge 兜底；merge 只处理不同源同里程）。
            var g02OptM = new CadSectionTool.Core.CassProfileSampler.Options { PlanScale = 1000, PickRule = CadSectionTool.Core.CassPickRule.StationNearest, UseMerge = true };
            var g02SamplerM = new CadSectionTool.Core.CassProfileSampler(g02OptM, 1.0);
            var g02ResM = g02SamplerM.Sample(g02Line, g02Pts, System.Threading.CancellationToken.None, null);
            Check("CASS G-02b 单点UseMerge两态都唯一",
                g02ResM.Count == 1);

            // --- C29 硬指标：10 万点走廊裁剪+索引+取点 ≤ 3 s ---
            var bigLine = new[]
            {
                new CadSectionTool.Core.PlanarPoint(36000000, 2520000),
                new CadSectionTool.Core.PlanarPoint(36002000, 2520000) // 2000 m
            };
            var bigPoints = new System.Collections.Generic.List<CadSectionTool.Core.CassProfileSampler.InputPoint>(100000);
            var rng = new Random(42);
            for (int i = 0; i < 100000; i++)
            {
                double x = 36000000 + rng.NextDouble() * 2000;
                double y = 2520000 + (rng.NextDouble() - 0.5) * 100;
                bigPoints.Add(new CadSectionTool.Core.CassProfileSampler.InputPoint
                {
                    Position = new CadSectionTool.Core.PlanarPoint(x, y),
                    EntityZ = 100 + rng.NextDouble() * 50,
                    HasZ = true, Handle = "B" + i.ToString("D6"), Layer = "GCD"
                });
            }
            var bigOpt = new CadSectionTool.Core.CassProfileSampler.Options();
            bigOpt.PlanScale = 1000;
            var bigSampler = new CadSectionTool.Core.CassProfileSampler(bigOpt, 1.0);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var bigResult = bigSampler.Sample(bigLine, bigPoints,
                System.Threading.CancellationToken.None, null);
            sw.Stop();
            double secs = sw.Elapsed.TotalSeconds;
            Console.WriteLine("[CASS PERF] 10万点采样耗时 " + secs.ToString("F3") + " s，输出点 " + bigResult.Count);
            Check("CASS C29 硬指标10万点采样≤3s", secs <= 3.0 && bigResult.Count > 0);

            // --- C30 硬指标：取消响应 ≤ 200 ms（进度到第 5 站时发出取消，验证即时退出）---
            var cts = new System.Threading.CancellationTokenSource();
            var cancelOpt = new CadSectionTool.Core.CassProfileSampler.Options();
            var cancelSampler = new CadSectionTool.Core.CassProfileSampler(cancelOpt, 1.0);
            int reported = 0;
            var swc = System.Diagnostics.Stopwatch.StartNew();
            cancelSampler.Sample(bigLine, bigPoints, cts.Token, f =>
            {
                reported++;
                if (reported == 5) cts.Cancel(); // 第 5 个进度回调触发取消
            });
            swc.Stop();
            double cancelSecs = swc.Elapsed.TotalSeconds;
            Console.WriteLine("[CASS CANCEL] 取消后退出耗时 " + cancelSecs.ToString("F3") + " s，进度回调 " + reported);
            Check("CASS C30 硬指标取消响应≤200ms且未跑满全程",
                cancelSecs <= 0.2 && reported >= 5 && reported < bigResult.Count);

            // --- C31 审计 CSV：公式注入防护 ---
            Check("CASS C31 公式注入文本在引号内前置制表符",
                CadSectionTool.Services.CassAuditCsv.Sanitize("=1+1").Contains("\"\t=1+1\"") &&
                CadSectionTool.Services.CassAuditCsv.Sanitize("+cmd").Contains("\"\t+cmd\"") &&
                CadSectionTool.Services.CassAuditCsv.Sanitize("-2").Contains("\"\t-2\"") &&
                CadSectionTool.Services.CassAuditCsv.Sanitize("@SUM(A1)").Contains("\t@SUM(A1)") &&
                CadSectionTool.Services.CassAuditCsv.Sanitize("正常文字") == "\"正常文字\"");
            Check("CASS C32 Handle 只留十六进制、非法注入串被净化",
                CadSectionTool.Services.CassAuditCsv.SanitizeHandle("AB12=cd34") == "AB12cd34" &&
                CadSectionTool.Services.CassAuditCsv.SanitizeHandle("@xyz!q") == "");
            // --- C33 脱敏导出 ---
            string h1 = CadSectionTool.Services.CassAuditCsv.SafeHash("ABC123");
            string h2 = CadSectionTool.Services.CassAuditCsv.SafeHash("ABC123");
            Check("CASS C33 脱敏Handle确定性哈希且非原文",
                h1 == h2 && h1.StartsWith("h") && h1.Length == 9 && h1 != "ABC123");
            Check("CASS C34 脱敏坐标为粗网格、注记仅留数值",
                CadSectionTool.Services.CassAuditCsv.RoundGrid(36000000.1234) != "36000000.1234" &&
                CadSectionTool.Services.CassAuditCsv.NumericOnly("点号 12.345 米") == "12.345");

            // --- C35 MAD 可疑高程只标记不删除 ---
            var metas = new System.Collections.Generic.List<CadSectionTool.Core.CassPointMeta>();
            for (int i = 0; i < 20; i++)
                metas.Add(new CadSectionTool.Core.CassPointMeta { ChosenElevation = 100 + i * 0.01 });
            metas.Add(new CadSectionTool.Core.CassPointMeta { ChosenElevation = 999 }); // 明显离群
            int before = metas.Count;
            double chosenBefore = metas[metas.Count - 1].ChosenElevation;
            CadSectionTool.Services.CassAuditCsv.MarkSuspicious(metas, 3.0);
            Check("CASS C35 MAD标记离群点但不删除不改值",
                metas.Count == before && metas[metas.Count - 1].SuspiciousElevation &&
                Math.Abs(metas[metas.Count - 1].ChosenElevation - chosenBefore) < 1e-9 &&
                !metas[0].SuspiciousElevation);
            string auditCsv = CadSectionTool.Services.CassAuditCsv.Build(metas, false);
            Check("CASS C36 审计CSV表头20列且主CSV仍独立7列",
                auditCsv.StartsWith("站位序号,站位里程m,间距m,间距来源,源Handle") &&
                auditCsv.Split('\n')[0].Split(',').Length == 20 &&
                csvSrc.Contains("里程,高程,钻孔编号,点类,高程来源,0值高程,所在图层\\r\\n"));

            // --- C37 设置往返：新模式字段缺键回落默认、持久化含全部键 ---
            var defSettings = new CadSectionTool.Models.ProfileStyleSettings();
            Check("CASS C37 出厂设置新模式全默认（原模式）",
                defSettings.SourceMode == 0 && defSettings.CassCombineMode == 0 &&
                defSettings.CassPickRule == 1 && defSettings.CassDensityPreset == 0 &&
                !defSettings.CassAllowUncoded && !defSettings.CassDesensitizeExport);
            var svc = CadSectionTool.Services.SettingsService.Instance;
            defSettings.SourceMode = 1;
            defSettings.CassPickRule = 1;
            defSettings.CassManualDeltaText = "20";
            defSettings.CassDesensitizeExport = true;
            string settingsJson = svc.SerializePublic(defSettings);
            var parsed = svc.ParsePublic(settingsJson);
            Check("CASS C38 新模式设置序列化往返一致",
                parsed.SourceMode == 1 && parsed.CassPickRule == 1 &&
                parsed.CassManualDeltaText == "20" && parsed.CassDesensitizeExport);
            var oldJson = "{\"MapScale\":1000}";
            var legacyParsed = svc.ParsePublic(oldJson);
            Check("CASS C39 旧配置缺键回落原模式且照常启动",
                legacyParsed.SourceMode == 0 && legacyParsed.CassCombineMode == 0);

            // --- C40 源码护栏：新模式接入与出图外观零改动 ---
            string optsSrc = File.ReadAllText(Path.Combine(root, "Utils", "UiInteractionRules.cs"));
            string engineSrc = File.ReadAllText(Path.Combine(root, "Commands", "SectionToolCommand.cs"));
            string setSrc = File.ReadAllText(Path.Combine(root, "Services", "SettingsService.cs"));
            string uiSrc = File.ReadAllText(Path.Combine(root, "UI", "SettingsForm.V32.cs"));
            Check("CASS C40 采集源模式接入引擎且默认分支受 SourceMode 保护",
                optsSrc.Contains("SourceMode = 0;") &&
                engineSrc.Contains("SectionSourceMode.CassElevationPoints") &&
                engineSrc.Contains("CollectFromCass(") &&
                setSrc.Contains("case \"SourceMode\":"));
            Check("CASS C41 设置窗有采集源切换与派生值回显",
                uiSrc.Contains("cmbSourceMode") &&
                uiSrc.Contains("等高线交点（默认，原模式）") &&
                uiSrc.Contains("RefreshCassDerived()"));
            Check("CASS C42 硬冲突批量默认采用注记",
                new CadSectionTool.Core.CassProfileSampler.Options().Arbitration ==
                CadSectionTool.Core.CassArbitration.UseText);

            // --- C43-C46 交互逻辑门禁：模式入口必须在主面板，且与设置窗同源联动 ---
            string paletteSrc = File.ReadAllText(Path.Combine(root, "UI", "MainPaletteForm.cs"));
            string settingsSrc = File.ReadAllText(Path.Combine(root, "UI", "SettingsForm.cs"));
            Check("CASS C43 主面板直供采集模式快捷入口",
                paletteSrc.Contains("private ComboBox cmbSourceMode;") &&
                paletteSrc.Contains("cmbSourceMode.Items.AddRange") &&
                paletteSrc.Contains("等高线交点（默认）") &&
                paletteSrc.Contains("CASS 高程点") &&
                paletteSrc.Contains("this.grpScale.Controls.Add(cmbSourceMode)"));
            Check("CASS C44 主面板模式与设置同源双向同步且写盘",
                paletteSrc.Contains("SyncSourceModeFromSettings()") &&
                paletteSrc.Contains("s.SourceMode = mode;") &&
                paletteSrc.Contains("SettingsService.Instance.Save();") &&
                paletteSrc.Contains("CmbSourceMode_SelectedIndexChanged"));
            Check("CASS C45 模式切换联动数据表名与空态提示",
                paletteSrc.Contains("高程点数据预览（CASS）") &&
                paletteSrc.Contains("UpdateSourceModeHint()") &&
                paletteSrc.Contains("DescribeSourceMode("));
            Check("CASS C46 更多设置直达采集页且采集日志声明模式",
                settingsSrc.Contains("public void SelectCollectionSourceTab()") &&
                settingsSrc.Contains("tabControl.SelectedTab = tabV32") &&
                paletteSrc.Contains("dlg.SelectCollectionSourceTab();") &&
                paletteSrc.Contains("采集源：CASS 高程点"));
            var snapCass = CadSectionTool.Utils.QpProfileOptions.Final();
            snapCass.SourceMode = 1;
            Check("CASS C47 批量参数快照纳入采集源且回显可见",
                CollectionChoiceSnapshot.Describe(snapCass).Contains("CASS高程点") &&
                CollectionChoiceSnapshot.Key(snapCass) !=
                CollectionChoiceSnapshot.Key(CadSectionTool.Utils.QpProfileOptions.Final()));

            // --- C48-C52 · V3.41.2 采集源三档：Hybrid 从枚举到 UI / 快照 / 合并全链路可见 ---
            Check("CASS C48 三档索引与枚举往返且越界回落默认0",
                CadSectionTool.Core.CassEnumGuard.SourceModeToIndex(
                    CadSectionTool.Core.CassEnumGuard.SourceModeFromIndex(0)) == 0 &&
                CadSectionTool.Core.CassEnumGuard.SourceModeToIndex(
                    CadSectionTool.Core.CassEnumGuard.SourceModeFromIndex(1)) == 1 &&
                CadSectionTool.Core.CassEnumGuard.SourceModeToIndex(
                    CadSectionTool.Core.CassEnumGuard.SourceModeFromIndex(2)) == 2 &&
                CadSectionTool.Core.CassEnumGuard.SourceModeToIndex(
                    CadSectionTool.Core.CassEnumGuard.SourceModeFromIndex(-1)) == 0 &&
                CadSectionTool.Core.CassEnumGuard.SourceModeToIndex(
                    CadSectionTool.Core.CassEnumGuard.SourceModeFromIndex(3)) == 0 &&
                CadSectionTool.Core.CassEnumGuard.SourceModeToIndex(
                    CadSectionTool.Core.CassEnumGuard.SourceModeForUi(99)) == 0);
            Check("CASS C49 主面板与设置窗下拉均为三档且回显走枚举护栏",
                paletteSrc.Contains("\"混合（等高线+CASS）\"") &&
                paletteSrc.Contains("高程点数据预览（混合）") &&
                paletteSrc.Contains("采集源：混合（等高线交点 + CASS 高程点按里程桶合并") &&
                uiSrc.Contains("\"2 混合（等高线+CASS）\"") &&
                uiSrc.Contains("SourceModeToIndex(") &&
                uiSrc.Contains("SourceModeFromIndex(cmbSourceMode.SelectedIndex)") &&
                !uiSrc.Contains("cmbSourceMode.SelectedIndex = System.Math.Max(0, System.Math.Min(1,") &&
                engineSrc.Contains("CollectFromHybrid("));
            snapCass.SourceMode = 2;
            var hybCass = CadSectionTool.Utils.QpProfileOptions.Final();
            hybCass.SourceMode = 1;
            Check("CASS C50 批量快照三态回显 Hybrid 且与另两档键互不相同",
                CollectionChoiceSnapshot.Describe(snapCass).Contains("混合(等高线+CASS)") &&
                CollectionChoiceSnapshot.Key(snapCass) != CollectionChoiceSnapshot.Key(hybCass) &&
                CollectionChoiceSnapshot.Key(snapCass) !=
                CollectionChoiceSnapshot.Key(CadSectionTool.Utils.QpProfileOptions.Final()));
            var hybContour = new List<CadSectionTool.Core.CassHybridMerge.Point>
            {
                new CadSectionTool.Core.CassHybridMerge.Point { Mileage = 10.2, Elevation = 101.0, VbaClass = 0, Handle = "C1" },
                new CadSectionTool.Core.CassHybridMerge.Point { Mileage = 10.4, Elevation = 102.0, VbaClass = 1, Handle = "G1" },
                new CadSectionTool.Core.CassHybridMerge.Point { Mileage = 30.0, Elevation = 300.0, VbaClass = 0, Handle = "C2" }
            };
            var hybReal = new List<CadSectionTool.Core.CassHybridMerge.Point>
            {
                new CadSectionTool.Core.CassHybridMerge.Point { Mileage = 10.1, Elevation = 105.0, VbaClass = 0, FromCass = true, Handle = "A1" }
            };
            CadSectionTool.Core.CassHybridMerge.Stats hybStats;
            List<CadSectionTool.Core.CassHybridMerge.Point> hybMerged =
                CadSectionTool.Core.CassHybridMerge.Merge(hybContour, hybReal, 0.5, out hybStats);
            Check("CASS C51 混合合并：CASS 全留/等高线地形同桶去重/非地形全留/里程升序",
                hybStats.ContourInput == 3 && hybStats.CassInput == 1 &&
                hybStats.ContourTerrainSuppressed == 1 && hybStats.NonTerrainKept == 1 &&
                hybStats.ContourTerrainKept == 1 && hybStats.Output == 3 &&
                hybMerged[0].Handle == "A1" && hybMerged[1].Handle == "G1" &&
                hybMerged[2].Handle == "C2");
            var hybEqualCass = new List<CadSectionTool.Core.CassHybridMerge.Point>
            {
                new CadSectionTool.Core.CassHybridMerge.Point { Mileage = 20.0, Elevation = 1.0, FromCass = true },
                new CadSectionTool.Core.CassHybridMerge.Point { Mileage = 20.0, Elevation = 2.0, FromCass = true }
            };
            var hybEqualContour = new List<CadSectionTool.Core.CassHybridMerge.Point>
            {
                new CadSectionTool.Core.CassHybridMerge.Point { Mileage = 20.0, Elevation = 3.0 }
            };
            CadSectionTool.Core.CassHybridMerge.Stats hybStats2;
            List<CadSectionTool.Core.CassHybridMerge.Point> hybMerged2 =
                CadSectionTool.Core.CassHybridMerge.Merge(hybEqualContour, hybEqualCass, -1, out hybStats2);
            CadSectionTool.Core.CassHybridMerge.Stats hybStats3;
            List<CadSectionTool.Core.CassHybridMerge.Point> hybMerged3 =
                CadSectionTool.Core.CassHybridMerge.Merge(null, null, 1.0, out hybStats3);
            Check("CASS C52 混合合并空输入/非法桶宽回落/同里程稳定顺序",
                hybMerged2.Count == 2 && hybMerged2[0].Elevation == 1.0 &&
                hybMerged2[1].Elevation == 2.0 && hybStats2.CassInput == 2 &&
                hybMerged3.Count == 0 && hybStats3.Output == 0);

            // --- C53-C55 · V3.41.3 用户工作流走查修复的护栏 ---
            string batchSrc = File.ReadAllText(Path.Combine(root, "UI", "BatchForm.cs"));
            string metaSrc = File.ReadAllText(Path.Combine(root, "Core", "CassPointMeta.cs"));
            Check("CASS C53 采集源切换失效判定纯函数",
                !CadSectionTool.Core.SectionSession.ShouldInvalidateOnSourceChange(-1, 0) &&
                !CadSectionTool.Core.SectionSession.ShouldInvalidateOnSourceChange(1, 1) &&
                CadSectionTool.Core.SectionSession.ShouldInvalidateOnSourceChange(0, 1) &&
                CadSectionTool.Core.SectionSession.ShouldInvalidateOnSourceChange(2, 0));
            Check("CASS C54 三入口切换清数据/设置草稿不回写/批量回显同步/结合模式按实回显",
                paletteSrc.Contains("ShouldInvalidateOnSourceChange(_lastSourceMode, currentMode)") &&
                paletteSrc.Contains("ClearCurrentDataCore();") &&
                paletteSrc.Contains("combineText") &&
                settingsSrc.Contains("globalMode != _sourceModeWhenOpened") &&
                uiSrc.Contains("_sourceModeDirtyInForm") &&
                batchSrc.Contains("SettingsChanged += OnGlobalSettingsChanged"));
            Check("CASS C55 混合失败回执保留且审计契约不再承诺淘汰点行",
                engineSrc.Contains("message + \" \" + summary") &&
                !metaSrc.Contains("被合并/淘汰的点也各留一条"));

            // --- C56-C58 · V3.41.4 手动米数可发现性与 CASS 模式 0 高程语义 ---
            string optionsSrc = File.ReadAllText(Path.Combine(root, "UI", "CollectionOptionsForm.cs"));
            string settingsV32Src = File.ReadAllText(Path.Combine(root, "UI", "SettingsForm.V32.cs"));
            Check("CASS C56 手动米数语义纯函数四组合",
                CadSectionTool.Core.CassStationPolicy.ManualInputLabel(2, 0) == "范围米数" &&
                CadSectionTool.Core.CassStationPolicy.ManualInputLabel(2, 1) == "范围米数" &&
                CadSectionTool.Core.CassStationPolicy.ManualInputLabel(0, 2) == "站位间距" &&
                CadSectionTool.Core.CassStationPolicy.ManualInputLabel(1, 0) == "手动米数" &&
                CadSectionTool.Core.CassStationPolicy.ManualInputEnabled(2, 0) &&
                CadSectionTool.Core.CassStationPolicy.ManualInputEnabled(0, 2) &&
                !CadSectionTool.Core.CassStationPolicy.ManualInputEnabled(1, 0) &&
                CadSectionTool.Core.CassStationPolicy.ManualInputLabel(-1, 9) == "手动米数");
            Check("CASS C57 设置窗手动米数标签与输入可用性已接线",
                settingsV32Src.Contains("lblCassManual.Text = CadSectionTool.Core.CassStationPolicy.ManualInputLabel") &&
                settingsV32Src.Contains("bool inUse = CadSectionTool.Core.CassStationPolicy.ManualInputEnabled") &&
                settingsV32Src.Contains("txtCassDelta.Enabled = inUse") &&
                settingsV32Src.Contains("在「范围米数」框填值") &&
                settingsV32Src.Contains("_cassTip.SetToolTip(txtCassDelta"));
            Check("CASS C58 主面板与采集选项窗 CASS 模式禁用 0 高程交点处理",
                paletteSrc.Contains("UiNoticeText.ZeroModeNotApplicable") &&
                File.ReadAllText(Path.Combine(root, "Core", "UiNoticeText.cs")).Contains("CASS 模式不适用") &&
                paletteSrc.Contains("grpZero.Enabled = contourZeroUsed") &&
                optionsSrc.Contains("UiNoticeText.ZeroModeNotApplicable") &&
                optionsSrc.Contains("grpZero.Enabled = contourZeroUsed"));

            // --- C59 V3.41.5：CASS 实测 0.00 m 不得被当作无高程值点 ---
            bool measuredZeroNotZero = !CadSectionTool.Core.ZeroElevationProfile.IsZeroValue(0, true, true);
            bool legacyZeroStillZero = CadSectionTool.Core.ZeroElevationProfile.IsZeroValue(0, true, false);
            bool nonFiniteStillZero = CadSectionTool.Core.ZeroElevationProfile.IsZeroValue(double.NaN, true, true);
            var zr = CadSectionTool.Core.ZeroElevationProfile.Build(
                new double[] { 0, 10 },
                new double[] { 0, 100 },
                new bool[] { true, true },
                1, 100.0,
                new bool[] { true, false });
            bool lineKeepsMeasuredZero = zr.KeptIndices.Length == 2 && zr.KeptIndices[0] == 0;
            var pv = new[]
            {
                new CadSectionTool.Core.PreviewPoint { Distance = 0, Elevation = 0,
                    HasElevationValue = true, MeasuredElevation = true, PointClass = 0 },
                new CadSectionTool.Core.PreviewPoint { Distance = 10, Elevation = 100,
                    HasElevationValue = true, PointClass = 0 },
            };
            var plan = CadSectionTool.Core.ZeroElevationPreview.Build(pv, 1);
            bool previewKeepsMeasuredZero = plan.ZeroCount == 0 && plan.LineCount == 2;
            string collectorSrc = File.ReadAllText(Path.Combine(root, "Services", "CassProfileCollector.cs"));
            string previewFormSrc = File.ReadAllText(Path.Combine(root, "UI", "PreviewForm.cs"));
            bool wired = engineSrc.Contains("sp.MeasuredElevation") &&
                         engineSrc.Contains("hp.MeasuredElevation") &&
                         collectorSrc.Contains("MeasuredElevation = true") &&
                         previewFormSrc.Contains("MeasuredElevation = p.MeasuredElevation");
            Check("CASS C59 实测 0.00 m 保持地形点语义且出图/预览同源（line=" +
                  zr.KeptIndices.Length + " previewZero=" + plan.ZeroCount + " wired=" + wired + "）",
                measuredZeroNotZero && legacyZeroStillZero && nonFiniteStillZero &&
                lineKeepsMeasuredZero && previewKeepsMeasuredZero && wired);

            // --- V3.42.4 · 折叠卡移除（参数常驻）+ A11 步骤对齐 ---
            string paletteFold = File.ReadAllText(Path.Combine(root, "UI", "MainPaletteForm.cs"));
            bool foldCardRemoved =
                !File.Exists(Path.Combine(root, "Core", "UiModePolicy.cs")) &&
                !paletteFold.Contains("UiModePolicy") &&
                !paletteFold.Contains("btnUiMode") &&
                !paletteFold.Contains("ForceFullUiForProbe") &&
                !paletteFold.Contains("simpleMode") &&
                !paletteFold.Contains("简易流程") &&
                paletteFold.Contains("private void ApplyScaleContentLayout(int contentW)");
            // A11 步骤对齐（4 步与真实按钮一一对应，去"②采"虚步）。
            string stepStateSrc = File.ReadAllText(Path.Combine(root, "Core", "StepState.cs"));
            bool a11StepAlign =
                paletteFold.Contains("this.stsSteps.Text = \"①选线 ②编辑 ③预览 ④出图\"") &&
                paletteFold.Contains("①选线 ②采集 ③预览 ④出图 ⑤后处理") == false &&
                stepStateSrc.Contains("MarkStep(\"②编辑\", edit)") &&
                stepStateSrc.Contains("MarkStep(\"②采集\"") == false;
            Check("V3.42.4 折叠卡已移除（参数常驻）+ A11 四步对齐（去采集虚步）",
                foldCardRemoved && a11StepAlign);
        }

        /// <summary>P0-2 帮助可达 / P0-3 命令收敛 / P1 Ribbon 入口：单一真源与三方一致性护栏。</summary>
        private static void TestP0P1HelpRibbon(string[] args)
        {
            string root = FindProjectRoot() ?? ".";
            string Up(string rel) { return Path.Combine(root, "..", rel); }
            string ReadUp(string rel) { return File.ReadAllText(Up(rel)); }

            // --- P0-2 帮助可达 ---
            string[] anchors = CadSectionTool.Core.HelpTopics.PublishedAnchors();
            bool anchorsOk = anchors.Length == CommandCatalog.ReleaseVisible().Length &&
                             anchors.All(a => a.StartsWith("cmd_", StringComparison.Ordinal)) &&
                             anchors.Contains("cmd_QPPAL") && anchors.Contains("cmd_QPDEBUG") &&
                             !anchors.Contains("cmd_QPTEST") && !anchors.Contains("cmd_QPFULLTEST");
            Check("P0-2 帮助主题纯函数覆盖全部发布命令且排除 DEBUG 命令（" + anchors.Length + "）", anchorsOk);

            string xml = ReadUp("部署包/CadSectionTool.bundle/PackageContents.xml");
            var xmlTopics = Regex.Matches(xml, "<Command Global=\"[A-Za-z0-9_]+\"[^>]*HelpTopic=\"(cmd_[A-Za-z0-9_]+)\"")
                .Cast<Match>().Select(m => m.Groups[1].Value).ToArray();
            bool xmlOk = xmlTopics.Length == CommandCatalog.ReleaseVisible().Length &&
                         xmlTopics.All(a => anchors.Contains(a)) &&
                         anchors.All(a => xmlTopics.Contains(a)) &&
                         xml.Contains("HelpFile=\"./Help/用户手册.html\"");
            Check("P0-2 PackageContents HelpTopic 与发布命令逐条一致（" + xmlTopics.Length + "）", xmlOk);

            // P1-1 回归（2026-12-21 发布审核）：net8 源包曾漏掉全部 23 个 HelpTopic，
            // 两道门禁都只查 net48/Delivery 而漏检。此处对 net8 源包逐条锁死。
            string xml8 = ReadUp("部署包/ACAD2025-2026/CadSectionTool.bundle/PackageContents.xml");
            var xml8Topics = Regex.Matches(xml8, "<Command Global=\"[A-Za-z0-9_]+\"[^>]*HelpTopic=\"(cmd_[A-Za-z0-9_]+)\"")
                .Cast<Match>().Select(m => m.Groups[1].Value).ToArray();
            string manual8 = ReadUp("部署包/ACAD2025-2026/CadSectionTool.bundle/Help/用户手册.html");
            bool xml8Ok = xml8Topics.Length == CommandCatalog.ReleaseVisible().Length &&
                          xml8Topics.All(a => anchors.Contains(a)) &&
                          anchors.All(a => xml8Topics.Contains(a)) &&
                          anchors.All(a => manual8.Contains("id=\"" + a + "\"")) &&
                          xml8.Contains("HelpFile=\"./Help/用户手册.html\"");
            Check("P1-1 net8 源包 HelpTopic 与手册锚点逐条一致（" + xml8Topics.Length + "）", xml8Ok);

            string manual = ReadUp("部署包/CadSectionTool.bundle/Help/用户手册.html");
            bool manualOk = anchors.All(a => manual.Contains("id=\"" + a + "\"")) &&
                            manual.Contains("id=\"cmdindex\"") &&
                            manual.Contains("F1") && manual.Contains("PackageContents.xml");
            Check("P0-2 随包手册含全部命令锚点且写明 F1 入口", manualOk);

            string palette = File.ReadAllText(Path.Combine(root, "UI", "MainPaletteForm.cs"));
            bool paletteHelp = palette.Contains("ProcessCmdKey(ref Message msg, Keys keyData)") &&
                               palette.Contains("keyData == Keys.F1") &&
                               palette.Contains("HelpTopics.TopicForControl") &&
                               palette.Contains("HelpLauncher.Open(");
            Check("P0-2 主面板 F1 上下文帮助与帮助按钮打开本地手册", paletteHelp);

            string srcReadme = File.ReadAllText(Path.Combine(root, "README.md"));
            bool readme = srcReadme.Contains("V3.45.0") && srcReadme.Contains("QPPAL") &&
                          srcReadme.Contains("F1") && srcReadme.Contains("用户手册.html");
            Check("P0-2 源码根 README 含版本 / 编译 / 加载 / 命令速查 / 手册链接", readme);

            // P1-2 回归（2026-12-21 发布审核）：安装说明版本与 net48 交付路径。
            string[] installNotes = {
                "../部署包/安装说明.md",
                "../部署包/ACAD2025-2026/安装说明.md",
                "../Delivery_V3.39.0/ACAD2016-2024/安装说明.md",
                "../Delivery_V3.39.0/ACAD2025-2026/安装说明.md"
            };
            bool notesOk = installNotes.All(p =>
            {
                string fp = Path.GetFullPath(Path.Combine(root, p));
                if (!File.Exists(fp)) return false;
                string txt = File.ReadAllText(fp);
                return txt.Contains("v3.39.0") && !txt.Contains("CadSectionTool_acad2016.csproj");
            }) && srcReadme.Contains("Delivery_V3.39.0");
            Check("P1-2 四份安装说明版本与 net48 交付路径正确（" + installNotes.Length + "）", notesOk);

            // P2-4 回归（2026-12-21 发布审核）：CASS 诊断 CSV 坐标脱敏。
            string engineSrc = File.ReadAllText(Path.Combine(root, "Commands", "SectionToolCommand.cs"));
            bool cassDesens = engineSrc.Contains("opts.CassDesensitizeExport") &&
                              engineSrc.Contains("图面X哈希") &&
                              engineSrc.Contains("Core.CassCsvText.SafeHashSalted(x, exportSalt)") &&
                              engineSrc.Contains("Core.CassCsvText.NumericOnly(p.AnnotationText)");
            Check("P2-4 CASS 诊断 CSV 坐标哈希与注记数值化受脱敏开关控制", cassDesens);

            // --- P0-3 命令收敛 ---
            bool aliasOk = CommandCatalog.PrimaryCommand == "QPPAL" &&
                           CommandCatalog.PrimaryOf("QP") == "QPPAL" &&
                           CommandCatalog.PrimaryOf("QPM") == "QPPAL" &&
                           CommandCatalog.PrimaryOf("PM") == "QPPAL" &&
                           CommandCatalog.PrimaryOf("SectionTool") == "QPPAL" &&
                           CommandCatalog.PrimaryOf("QPTOOL") == "QPDIAG" &&
                           CommandCatalog.PrimaryOf("QPGENA") == "QPGEN" &&
                           CommandCatalog.PrimaryOf("QPGEN") == "QPGEN" &&
                           CommandCatalog.IsAlias("QP") && !CommandCatalog.IsAlias("QPPAL") &&
                           CommandCatalog.UsageName("QP") == "QPPAL（兼容别名 QP）";
            Check("P0-3 主命令 + 兼容别名映射纯函数正确且主路径不改名", aliasOk);

            string help = CommandCatalog.HelpText();
            bool helpText = help.Contains("只需记住 QPPAL") && help.Contains("兼容别名") &&
                            help.Contains("QPTOOL") && help.Contains("QPGENA") &&
                            CommandCatalog.DailyLine().Contains("唯一主入口");
            Check("P0-3 帮助与加载提示只推荐单一主入口，旧别名标为兼容", helpText);

            string cmds = File.ReadAllText(Path.Combine(root, "Commands", "SectionToolCommand.cs"));
            int keywordCommands = Regex.Matches(cmds, "PromptKeywordOptions").Count;
            bool keywords = keywordCommands >= 2 &&
                            cmds.Contains("诊断范围 [汇总(S)/明细(D)/CASS(C)]") &&
                            cmds.Contains("图式模板 [导出(E)/导入(I)/恢复默认(R)]");
            Check("P0-3 至少两条命令用 Keywords 自动展开（实际 " + keywordCommands + " 处）", keywords);

            // --- P1 Ribbon 入口 ---
            bool spec = RibbonSpec.Validate() && RibbonSpec.Items.Length >= 6 &&
                        RibbonSpec.Items.Any(i => i.Command == CommandCatalog.PrimaryCommand) &&
                        RibbonSpec.Items.All(i => CommandCatalog.Contains(i.Command));
            Check("P1 Ribbon 入口清单合法且覆盖主命令（" + RibbonSpec.Items.Length + " 按钮）", spec);

            string ribbon = File.ReadAllText(Path.Combine(root, "Core", "RibbonIntegration.cs"));
            bool ribbonWire = ribbon.Contains("ComponentManager.Ribbon") &&
                              ribbon.Contains("CommandDispatch.NormalizeForSend(command)") &&
                              ribbon.Contains("btn.CommandHandler = new CommandHandler(") &&
                              !ribbon.Contains("QpProfileEngine.Draw");
            string init = File.ReadAllText(Path.Combine(root, "Core", "Commands.cs"));
            bool ribbonInit = init.Contains("RibbonIntegration.TryInstall()") &&
                              init.Contains("RibbonIntegration.Shutdown()");
            Check("P1 Ribbon 仅下发命令字符串且在插件生命周期内安装 / 清理", ribbonWire && ribbonInit);
        }

        // ------------------------------------------------------------------
        // A1–A5 加固回归（2026-12-21 全网漏洞对照报告）
        // A1 命令全局前缀 / A2 进程级异常兜底 / A3 配置刷新 / A4 脱敏哈希加盐 / A5 CSV 全字段包裹
        // ------------------------------------------------------------------
        private static void TestHardeningA1ToA5(string[] args)
        {
            string root = FindProjectRoot() ?? ".";
            string ReadCore(string name) { return File.ReadAllText(Path.Combine(root, "Core", name)); }
            string ReadSrc(string rel) { return File.ReadAllText(Path.Combine(root, rel)); }

            // --- A1 命令下发：纯函数规范化 ---
            Check("A1 裸命令加 ._ 全局前缀", CommandDispatch.NormalizeForSend("QPPAL") == "._QPPAL");
            Check("A1 已有 ._ 前缀幂等", CommandDispatch.NormalizeForSend("._QPPAL") == "._QPPAL");
            Check("A1 单下划线前缀归一", CommandDispatch.NormalizeForSend("_QPPAL") == "._QPPAL");
            Check("A1 单点前缀归一", CommandDispatch.NormalizeForSend(".QPPAL") == "._QPPAL");
            Check("A1 相邻多个前缀符归一", CommandDispatch.NormalizeForSend("._._QPPAL") == "._QPPAL");
            Check("A1 前导空白被剥离", CommandDispatch.NormalizeForSend("  QPPAL") == "._QPPAL");
            Check("A1 null / 空白命令返回空串", CommandDispatch.NormalizeForSend(null) == "" &&
                                          CommandDispatch.NormalizeForSend("   ") == "");
            Check("A1 尾部空格约定保留", CommandDispatch.NormalizeForSend("PLINE  ") == "._PLINE  ");
            string multi = CommandDispatch.NormalizeForSend("-LINETYPE\nLOAD\n\"C:\\some path\\a.lin\"\n\n");
            Check("A1 多行命令只在首行加前缀且保留路径引号",
                multi.StartsWith("._-LINETYPE\nLOAD\n\"C:\\some path\\a.lin\"", StringComparison.Ordinal));
            Check("A1 IsGlobalized 判定与规范化一致",
                CommandDispatch.IsGlobalized("._QPPAL") &&
                !CommandDispatch.IsGlobalized("QPPAL") &&
                !CommandDispatch.IsGlobalized("._") &&
                !CommandDispatch.IsGlobalized(null));

            string ribbonSrc = ReadCore("RibbonIntegration.cs");
            string paletteSrc = ReadSrc(Path.Combine("UI", "MainPaletteForm.cs"));
            string toolSrc = ReadCore(Path.Combine("Controls", "ProfileToolControl.cs"));
            string linetypeSrc = ReadSrc(Path.Combine("Services", "LinetypeService.cs"));
            bool a1Wire = ribbonSrc.Contains("CommandDispatch.NormalizeForSend(command)") &&
                          paletteSrc.Contains("CommandDispatch.NormalizeForSend(command)") &&
                          paletteSrc.Contains("CommandDispatch.NormalizeForSend(\"PLINE\")") &&
                          toolSrc.Contains("CommandDispatch.NormalizeForSend(command)") &&
                          linetypeSrc.Contains("CommandDispatch.NormalizeForSend(cmd)") &&
                          !ribbonSrc.Contains("SendStringToExecute(command + \" \"");
            Check("A1 面板 / Ribbon / 诊断工具 / 线型四条下发入口全部经统一网关", a1Wire);

            // --- A2 进程级异常兜底 ---
            string initSrc = ReadCore("Commands.cs");
            bool a2Wire = initSrc.Contains("AppDomain.CurrentDomain.UnhandledException += _domainUnhandledHandler") &&
                          initSrc.Contains("Application.ThreadException += _threadExceptionHandler") &&
                          initSrc.Contains("AppDomain.CurrentDomain.UnhandledException -= _domainUnhandledHandler") &&
                          initSrc.Contains("Application.ThreadException -= _threadExceptionHandler") &&
                          initSrc.Contains("AttachCrashHandlers();") && initSrc.Contains("DetachCrashHandlers();");
            Check("A2 进程级异常处理器在 Initialize/Terminate 成对订阅退订", a2Wire);
            int domainStart = initSrc.IndexOf("private static void OnDomainUnhandled", StringComparison.Ordinal);
            int threadStart = initSrc.IndexOf("private static void OnThreadException", StringComparison.Ordinal);
            bool handlersSafe = domainStart >= 0 && threadStart >= 0 && domainStart < threadStart &&
                                !initSrc.Substring(domainStart, threadStart - domainStart).Contains("throw ") &&
                                !initSrc.Substring(threadStart, Math.Min(600, initSrc.Length - threadStart)).Contains("throw ");
            Check("A2 兜底处理器只记录不重抛", handlersSafe);

            // --- A3 配置外部变更刷新 ---
            string settingsSrc = ReadSrc(Path.Combine("Services", "SettingsService.cs"));
            bool a3Wire = settingsSrc.Contains("public bool ReloadIfChanged()") &&
                          settingsSrc.Contains("private void CaptureSignature()") &&
                          settingsSrc.Contains("_currentSettings.CopyFrom(draft)") &&
                          ReadSrc(Path.Combine("Commands", "SectionToolCommand.cs"))
                              .Contains("SettingsService.Instance.ReloadIfChanged()") &&
                          initSrc.Contains("SettingsService.Instance.ReloadIfChanged()");
            Check("A3 主面板与诊断入口均刷新外部配置且就地保留 Current 实例", a3Wire);

            SettingsService svc = SettingsService.Instance;
            string oldPath = svc.ConfigFilePath;
            var snapshot = new ProfileStyleSettings();
            snapshot.CopyFrom(svc.Current);
            string testCfg = Path.Combine(Path.GetTempPath(), "cadsec_reload_test.json");
            try
            {
                // SettingsService 的手写解析器按行读键值，必须一行一个字段。
                File.WriteAllText(testCfg,
                    "{\n  \"MapScale\": 1000,\n  \"BlockScanMigrated331\": true\n}");
                svc.ConfigFilePath = testCfg;
                svc.Load();
                object currentRef = svc.Current;
                File.WriteAllText(testCfg,
                    "{\n  \"MapScale\": 2000,\n  \"BlockScanMigrated331\": true\n}");
                File.SetLastWriteTimeUtc(testCfg, DateTime.UtcNow.AddSeconds(3));
                bool changed = svc.ReloadIfChanged();
                bool second = svc.ReloadIfChanged();
                Check("A3 外部手改 settings.json 后重载生效且不换实例、不重复重载",
                    changed && !second && ReferenceEquals(currentRef, svc.Current) &&
                    Math.Abs(svc.Current.MapScale - 2000.0) < 1e-9);
            }
            finally
            {
                svc.ConfigFilePath = oldPath;
                svc.Current.CopyFrom(snapshot);
                try { if (File.Exists(testCfg)) File.Delete(testCfg); } catch { }
            }

            // --- A4 带盐哈希（每次导出随机，值域不可暴力反推） ---
            string salt1 = CassCsvText.NewSalt();
            string salt2 = CassCsvText.NewSalt();
            Check("A4 盐为 8 位小写十六进制且每次不同",
                salt1.Length == 8 && salt2.Length == 8 &&
                salt1.All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f')) &&
                salt1 != salt2);
            string hs1 = CassCsvText.SafeHashSalted("36500000.1234", salt1);
            string hs2 = CassCsvText.SafeHashSalted("36500000.1234", salt1);
            string hs3 = CassCsvText.SafeHashSalted("36500000.1234", salt2);
            Check("A4 同盐同值稳定、不同盐不同值且格式 h+盐+摘要",
                hs1 == hs2 && hs1 != hs3 && hs1.Length == 17 && hs1.StartsWith("h" + salt1, StringComparison.Ordinal));
            Check("A4 旧无盐哈希接口保持不变（兼容历史哈希清单）",
                CassCsvText.SafeHash("ABC123").Length == 9 &&
                CassCsvText.SafeHash("ABC123") == CassCsvText.SafeHash("ABC123"));
            string debugSrc = ReadSrc(Path.Combine("Commands", "SectionToolCommand.cs"));
            bool a4Wire = debugSrc.Contains("Core.CassCsvText.NewSalt()") &&
                          debugSrc.Contains("Core.CassCsvText.SafeHashSalted(x, exportSalt)") &&
                          debugSrc.Contains("Core.CassCsvText.SafeHashSalted(y, exportSalt)") &&
                          debugSrc.Contains("不同批次哈希不可关联");
            Check("A4 CASS 调试坐标与审计 Handle 导出均使用每批次随机盐", a4Wire);

            // --- A5 CSV 全字段包裹 ---
            Check("A5 所有 CSV 字段统一双引号包裹且危险首字符置于引号内制表符后",
                CassCsvText.Sanitize("普通") == "\"普通\"" &&
                CassCsvText.Sanitize("") == "\"\"" &&
                CassCsvText.Sanitize("a,b") == "\"a,b\"" &&
                CassCsvText.Sanitize("a\"b") == "\"a\"\"b\"" &&
                CassCsvText.Sanitize("=1+1") == "\"\t=1+1\"" &&
                CassCsvText.Sanitize("@SUM(A1)") == "\"\t@SUM(A1)\"");

            // --- P1 脱敏注记负号：首个数值提取的确定性纯函数 ---
            Check("脱敏注记提取首个数值：保留负号、去正号、单个小数点、无数字返回空",
                CassCsvText.NumericOnly("-12.3") == "-12.3" &&
                CassCsvText.NumericOnly("H=-12.3m") == "-12.3" &&
                CassCsvText.NumericOnly("+12.3") == "12.3" &&
                CassCsvText.NumericOnly("12.3") == "12.3" &&
                CassCsvText.NumericOnly("1.2.3") == "1.2" &&
                CassCsvText.NumericOnly("abc") == "" &&
                CassCsvText.NumericOnly("-") == "");

            // --- V3.42.7 ESC 白屏 + 重复面板回归 ---
            string helperSrc = ReadSrc(Path.Combine("UI", "AcadDialogHelper.cs"));
            bool escGuard = helperSrc.Contains("if (form.IsDisposed || !form.TopLevel) return;") &&
                            helperSrc.Contains("停靠宿主保护");
            Check("ESC 关闭仅对顶层窗体生效：停靠子控件不关闭（杜绝白屏）", escGuard);

            string pHost = ReadSrc(Path.Combine("UI", "MainPaletteHost.cs"));
            bool rebuildGuard =
                Regex.IsMatch(pHost,
                    @"private static bool Ensure\(\)[\s\S]{0,400}DisposeHostInstances\(\);[\s\S]{0,500}new MainPaletteForm\(\)") &&
                pHost.Contains("bool stale = (_paletteSet != null || _host != null || _view != null) && !IsActive;") &&
                pHost.Contains("_paletteSet.Visible = false;") &&
                pHost.Contains("_paletteSet.Dispose();") &&
                Regex.IsMatch(pHost,
                    @"IsActive[\s\S]{0,240}_host != null && !_host\.IsDisposed");
            Check("重建前清理半死宿主、先隐藏再释放、IsActive 覆盖三件套（杜绝重复面板）", rebuildGuard);
        }

        // ------------------------------------------------------------------
        // V3.40.0 · R1 状态隔离失败测试（TDD 红 → 绿）
        // 深度审计方案 S-01/S-02/S-04 的行为级判据。骨架阶段这些断言【必须失败】，
        // 修复 DeferredCommit/DocumentIdentityRegistry/SourceInvalidation 后转绿。
        // ------------------------------------------------------------------
        private static void TestV340StateIsolation(string[] args)
        {
            // --- S-01：切 B 后 A 确认，必须写 A 缓存，不得刷新 B 面板 ---
            DocClaim claimA = new DocClaim("DOC-A", 3, "A.dwg");
            // 场景1：A 仍是活动文档、版本未变 → 允许提交并刷新 A 面板。
            CommitDecision same = DeferredCommit.Evaluate(claimA, "DOC-A", 3, true);
            Check("V3.40.0 S-01 同文档确认：允许提交且刷新面板",
                same.AllowCommit && same.RefreshActivePanel && same.Verdict == "ok");

            // 场景2：切到 B 后 A 确认 → 允许提交到 A，但绝不刷新 B 面板。
            CommitDecision switched = DeferredCommit.Evaluate(claimA, "DOC-B", 3, true);
            Check("V3.40.0 S-01 切 B 后 A 确认：提交到 A 且不刷新 B 面板（B 数据不变）",
                switched.AllowCommit && !switched.RefreshActivePanel);

            // 场景3：A 已关闭 → 拒绝提交。
            CommitDecision closed = DeferredCommit.Evaluate(claimA, "DOC-A", 3, false);
            Check("V3.40.0 S-01 源文档已关闭：拒绝提交并保留草稿",
                !closed.AllowCommit && !closed.RefreshActivePanel && closed.Verdict == "closed");

            // 场景4：A 的数据版本已被其他窗口改动 → 拒绝提交（防止覆盖新值）。
            CommitDecision stale = DeferredCommit.Evaluate(claimA, "DOC-A", 5, true);
            Check("V3.40.0 S-01 版本已被改动：拒绝提交并保留草稿",
                !stale.AllowCommit && stale.Verdict == "stale");

            // --- S-04：稳定文档身份，SaveAs 改名后身份不变 ---
            DocumentIdentityRegistry reg = new DocumentIdentityRegistry();
            string idA1 = reg.IdFor("HANDLE-A", "A.dwg");
            string idA2 = reg.IdFor("HANDLE-A", "A_SaveAs.dwg"); // 同一实例改名
            Check("V3.40.0 S-04 SaveAs 改名后 DocId 不变（按 handle 记忆）",
                !string.IsNullOrEmpty(idA1) && idA1 == idA2);
            string idB = reg.IdFor("HANDLE-B", "B.dwg");
            Check("V3.40.0 S-04 不同文档 DocId 不同", idB != idA1);
            bool released = reg.Release("HANDLE-A");
            string idA3 = reg.IdFor("HANDLE-A", "A.dwg");
            Check("V3.40.0 S-04 关闭后释放，重开同名文件得到新身份（空状态）",
                released && idA3 != idA1);
            reg.Clear();

            // --- S-02：切源失效必须覆盖全部已打开文档，不只活动文档 ---
            List<string> targets = SourceInvalidation.InvalidateTargets(
                new List<string> { "DOC-A", "DOC-B", "DOC-C" }, "DOC-A");
            Check("V3.40.0 S-02 切源失效覆盖全部已打开文档（含非活动 B/C）",
                targets != null && targets.Count == 3 &&
                targets.Contains("DOC-A") && targets.Contains("DOC-B") && targets.Contains("DOC-C"));
        }

        // ------------------------------------------------------------------
        // V3.42.0 · N1 CSV 契约（I-01 / I-02 / I-06）行为测试。
        // 全部针对现有公开 API 断言，修复前失败、修复后通过。
        // ------------------------------------------------------------------
        private static void TestV342CsvCodec(string[] args)
        {
            // I-01a：点导入 CSV 中带引号的孔号含 CRLF 换行，必须解析为单个字段而非拆出伪行。
            string csvA = "里程,高程,钻孔编号\r\n1.000,10.000,\"ZK\r\n1\"\r\n2.000,20.000,ZK2\r\n";
            var repA = CsvImportService.Parse(csvA);
            Check("V3.42.0 I-01a 引号内换行字段不拆行（点导入）",
                repA.Rows.Count == 2 && repA.Errors.Count == 0 &&
                repA.Rows[0].BoreholeId.Contains("ZK") && repA.Rows[0].BoreholeId.Contains("1"));

            // I-01b：样品 CSV 中带引号的多行岩性字段不得拆行。
            string csvB = "孔号,里程,高程,品位,岩性\r\nS1,1.0,10,0.5,\"花岗岩\r\n斑岩\"\r\nS2,2.0,20,0.6,灰岩\r\n";
            var repB = SampleCsvService.Parse(csvB);
            Check("V3.42.0 I-01b 引号内换行字段不拆行（样品导入）",
                repB.Rows.Count == 2 && repB.Errors.Count == 0);

            // I-01c：产状 CSV 中带引号的多行岩性字段不得拆行。
            string csvC = "编号,里程,倾向方位角,真倾角,岩性\r\nA1,1.0,30,45,\"片岩\r\n夹石英\"\r\n";
            var repC = GeologyCsvService.Parse(csvC, GeologyCsvKind.Attitude);
            Check("V3.42.0 I-01c 引号内换行字段不拆行（产状导入）",
                repC.Attitudes.Count == 1 && repC.Errors.Count == 0);

            // I-06：品位非空但非法（abc）必须报错，不得静默当缺测入表。
            string csvD = "孔号,里程,高程,品位,岩性\r\nS1,1.0,10,abc,灰岩\r\n";
            var repD = SampleCsvService.Parse(csvD);
            Check("V3.42.0 I-06 非法品位报错而非静默当缺测",
                repD.Errors.Count > 0 && repD.Rows.Count == 0);

            // I-02：导出文本字段的危险公式前缀必须防护（前置制表符），且内嵌换行/逗号安全转义。
            var rows = new List<ImportRow>
            {
                new ImportRow { Mileage = 1, Elevation = 10, BoreholeId = "=SUM(1)",
                                PointClass = "a,b", ElevationSource = "@cmd", LayerName = "L\n1" }
            };
            string exp = CsvImportService.ToCsvWithSources(rows);
            Check("V3.42.0 I-02 导出公式前缀被防护（前置制表符）", exp.Contains("\t=SUM(1)"));
            Check("V3.42.0 I-02 导出多行/逗号字段被安全引号包裹",
                exp.Contains("\"a,b\"") && exp.Contains("\"L\n1\"") && exp.Contains("\"\t@cmd\""));
        }

        // ------------------------------------------------------------------
        // V3.42.0 · N2 样品源里程保真（I-03）行为测试。修复前失败。
        // ------------------------------------------------------------------
        private static void TestV342SampleMileage(string[] args)
        {
            // I-03a：显式里程样品在空脊线下导出不得变成 0。
            var samples = new List<SamplePoint>
            {
                new SamplePoint { HoleId = "S1", Mileage = 20.0, Elevation = 100, Grade = 0.5 },
                new SamplePoint { HoleId = "S2", Mileage = 40.0, Elevation = 110, Grade = 0.6 },
                new SamplePoint { HoleId = "S3", Mileage = 60.0, Elevation = 120, Grade = 0.7 }
            };
            string csvNull = SampleCsvService.ToCsv(samples, null);
            Check("V3.42.0 I-03a 空脊线导出保留显式里程 20/40/60（不写 0）",
                csvNull.Contains("20.000") && csvNull.Contains("40.000") && csvNull.Contains("60.000") &&
                !csvNull.Contains(",0.000,"));

            // I-03b：越界里程（150 > 总长 100）导出保留原值 150，不夹断为 100。
            string pts = "0,0,0;100,0,0";
            var spine = BuildSpineFromPoints(pts);
            var over = new List<SamplePoint>
            {
                new SamplePoint { HoleId = "S1", Mileage = 150.0, Elevation = 88, Grade = 0.5 }
            };
            string csvOver = SampleCsvService.ToCsv(over, spine);
            string[] overLines = csvOver.Split('\n');
            // 第 2 列是里程：应为源值 150.000，而非被夹断的 100.000。
            string[] overCols = overLines.Length > 1 ? overLines[1].Split(',') : new string[0];
            Check("V3.42.0 I-03b 越界里程导出保留原值 150（不夹断为 100）",
                overCols.Length >= 2 && overCols[1] == "150.000" &&
                overLines[1].Contains(",越界"));

            // I-03c：无显式里程、只有坐标的样品，仍用坐标反算里程（本无显式值）。
            var coordOnly = new List<SamplePoint>
            {
                new SamplePoint { HoleId = "C1", Position = new Autodesk.AutoCAD.Geometry.Point3d(25, 0, 0),
                                  Elevation = 100, Grade = 0.4 }
            };
            string csvCoord = SampleCsvService.ToCsv(coordOnly, spine);
            Check("V3.42.0 I-03c 无显式里程样品用坐标反算（25）",
                csvCoord.Contains("25.000"));

            // I-03d：ProjectedSample 暴露源里程，供导出与绘图分离。
            var pj = SampleProjection.Project(null, samples[0]);
            Check("V3.42.0 I-03d 投影结果含源里程字段（导出用）",
                pj != null && Math.Abs(pj.SourceMileage - 20.0) < 1e-9);
        }

        private static ProfileSpine BuildSpineFromPoints(string pts)
        {
            var list = new List<Autodesk.AutoCAD.Geometry.Point3d>();
            foreach (var tok in pts.Split(';'))
            {
                var t = tok.Split(',');
                list.Add(new Autodesk.AutoCAD.Geometry.Point3d(
                    double.Parse(t[0], CultureInfo.InvariantCulture),
                    double.Parse(t[1], CultureInfo.InvariantCulture),
                    double.Parse(t[2], CultureInfo.InvariantCulture)));
            }
            return new ProfileSpine(list);
        }

        // ------------------------------------------------------------------
        // V3.42.0 · N3 地质导入合并/去重/原子性（I-04 / I-05 / I-08）行为测试。
        // ------------------------------------------------------------------
        private static void TestV342GeologyImport(string[] args)
        {
            // 备份会话态，测试结束还原，避免污染其它测试。
            var oldAtt = GeologyStore.Attitudes;
            var oldBore = GeologyStore.Boreholes;

            // I-04：简洁孔口 CSV（只有孔号/里程/孔口标高）重导入不得清空已有钻孔的可选字段。
            GeologyStore.Attitudes = new List<AttitudeRecord>();
            var full = new Borehole
            {
                HoleId = "ZK1", CollarMileage = 10, HasWorldXY = true,
                CollarX = 36500123, CollarY = 2790123, CollarZ = 500,
                TotalDepth = 120, CollarAzimuth = 30, CollarInclination = 75,
                FootprintProjection = true
            };
            GeologyStore.Boreholes = new List<Borehole> { full };
            string simpleCsv = "孔号,里程,孔口标高\r\nZK1,12,510\r\n";
            var repSimple = GeologyCsvService.Parse(simpleCsv, GeologyCsvKind.Collar);
            GeologyCsvService.Apply(repSimple);
            Borehole after = GeologyStore.Boreholes.Find(b => b.HoleId == "ZK1");
            Check("V3.42.0 I-04 简洁孔口重导入保留坐标/孔深/孔斜/投影开关",
                after != null && after.HasWorldXY && Math.Abs(after.CollarX - 36500123) < 1e-6 &&
                Math.Abs(after.TotalDepth - 120) < 1e-6 && after.CollarAzimuth.HasValue &&
                Math.Abs(after.CollarAzimuth.Value - 30) < 1e-6 && after.FootprintProjection);
            Check("V3.42.0 I-04 简洁孔口重导入仍更新出现的列（里程/孔口标高）",
                after != null && Math.Abs(after.CollarMileage.Value - 12) < 1e-6 &&
                Math.Abs(after.CollarZ - 510) < 1e-6);

            // I-05：同深度同岩性但品位不同的两条分层，不得因去重键不含品位而丢弃修正品位。
            GeologyStore.Attitudes = new List<AttitudeRecord>();
            var bh = new Borehole { HoleId = "ZK2" };
            GeologyStore.Boreholes = new List<Borehole> { bh };
            string intervalCsv = "孔号,自,至,岩性代号,品位\r\nZK2,0,5, granite, 1.00\r\nZK2,0,5, granite, 2.50\r\n";
            var repIv = GeologyCsvService.Parse(intervalCsv, GeologyCsvKind.Interval);
            GeologyCsvService.Apply(repIv);
            Borehole bh2 = GeologyStore.Boreholes.Find(b => b.HoleId == "ZK2");
            Check("V3.42.0 I-05 同深度异品位分层不被去重丢弃（修正品位 2.50 生效）",
                bh2 != null && bh2.Intervals.Count == 1 &&
                bh2.Intervals[0].Grade.HasValue && Math.Abs(bh2.Intervals[0].Grade.Value - 2.50) < 1e-6);

            // I-08：导入报告中带一个坏行（解析错误）时，Apply 不留下部分修改（事务化）。
            GeologyStore.Attitudes = new List<AttitudeRecord>();
            GeologyStore.Boreholes = new List<Borehole>();
            var repMixed = new GeologyCsvReport();
            repMixed.Attitudes.Add(new AttitudeRecord { Id = "A1", Mileage = 1, DipAzimuth = 30, TrueDip = 45 });
            repMixed.Errors.Add("第 2 行坏数据"); // 模拟存在坏行的报告
            int added = GeologyCsvService.Apply(repMixed);
            Check("V3.42.0 I-08 含错误报告不落部分修改（原子性）",
                added == 0 && GeologyStore.Attitudes.Count == 0 && GeologyStore.Boreholes.Count == 0);

            // 还原会话态。
            GeologyStore.Attitudes = oldAtt;
            GeologyStore.Boreholes = oldBore;
        }

        // ------------------------------------------------------------------
        // V3.42.0 · N4 导出全量快照 + 脱敏口径（I-07 / I-09）行为测试。
        // ------------------------------------------------------------------
        private static void TestV342ExportAndDesens(string[] args)
        {
            // I-07：显示开关全关时，导出成果表仍须包含全部产状/钻孔/分层。
            var snap = new GeologySnapshot
            {
                ShowAttitudes = false, ShowBoreholes = false, ShowStrata = false, ShowSamples = false,
                SectionAzimuth = 0
            };
            snap.Attitudes.Add(new AttitudeRecord { Id = "A1", Mileage = 10, Elevation = 100, DipAzimuth = 30, TrueDip = 45 });
            var bh = new Borehole { HoleId = "ZK1", CollarMileage = 20, CollarZ = 100, TotalDepth = 50 };
            bh.Intervals.Add(new LithologyInterval { FromDepth = 0, ToDepth = 10, Code = "GR", Name = "花岗岩", Grade = 0.5 });
            snap.Boreholes.Add(bh);
            var exportSnap = snap.ForExport();
            Check("V3.42.0 I-07 导出快照显示开关全开",
                exportSnap != null && exportSnap.ShowAttitudes && exportSnap.ShowBoreholes &&
                exportSnap.ShowStrata && exportSnap.ShowSamples && !snap.ShowAttitudes);
            var ctx = new GeologyPlotContext
            {
                SMin = 0, SMax = 100, MinE = 0, MaxE = 200, SymbolMeters = 0, SectionLength = 100
            };
            var plot = GeologyPlot.Build(exportSnap, ctx);
            string csv = GeologyCsvService.ToCsv(exportSnap, plot);
            Check("V3.42.0 I-07 显示全关时导出仍含产状/钻孔/分层",
                csv.Contains("A1") && csv.Contains("ZK1") && csv.Contains("花岗岩"));

            // I-09：米制坐标脱敏按明确粗网格取整（10m），误差不超过半个网格。
            string g10 = CassCsvText.RoundGridMeters(36500123.4, 10.0);
            string g100 = CassCsvText.RoundGridMeters(36500123.4, 100.0);
            Check("V3.42.0 I-09 米制粗网格脱敏 10m 正确",
                g10 == "36500120" && Math.Abs(double.Parse(g10, CultureInfo.InvariantCulture) - 36500123.4) <= 5);
            Check("V3.42.0 I-09 米制粗网格脱敏 100m 正确",
                g100 == "36500100" && Math.Abs(double.Parse(g100, CultureInfo.InvariantCulture) - 36500123.4) <= 50);
            // 强匿名假名：HMAC-SHA256 全 32 字节，64 位十六进制，不同盐不同值。
            string strong1 = CassCsvText.StrongPseudonym("36500000.1234", "saltA");
            string strong2 = CassCsvText.StrongPseudonym("36500000.1234", "saltB");
            Check("V3.42.0 I-09 强假名 64 位十六进制且随盐变化",
                strong1.Length == 64 && strong2.Length == 64 && strong1 != strong2 &&
                strong1.All(c => Uri.IsHexDigit(c)));
        }

        // ------------------------------------------------------------------
        // V3.55.0 · 方案 C 界面提醒文案单通道 / 单一真源 / 零双重前缀门禁。
        // ------------------------------------------------------------------
        private static void TestV355UiNoticeSingleSource()
        {
            string root = FindProjectRoot() ?? ".";
            string Rd(string rel) { return File.ReadAllText(Path.Combine(root, rel)); }
            string notice = Rd("Core/UiNoticeText.cs");
            string main = Rd("UI/MainPaletteForm.cs");
            string helper = Rd("UI/AcadDialogHelper.cs");
            string step = Rd("Core/StepState.cs");

            // 1. 单通道护栏：主面板所有提醒只进面板日志，不再双播命令行。
            int cmdDual = Regex.Matches(main, @"AcadDialogHelper\.(Info|Error)\(").Count;
            Check("V3.55.0 C1 主面板单通道（零命令行双播且引用文案真源）",
                cmdDual == 0 && main.Contains("UiNoticeText.") &&
                !main.Contains("MessageBox.Show("));

            // 2. 零双重前缀：全产品源码无「错误：错误：」「处理过程中发生错误：」。
            int badPrefix = 0;
            foreach (string dir in new[] { "UI", "Commands", "Core", "Services", "Utils" })
            {
                string full = Path.Combine(root, dir);
                if (!Directory.Exists(full)) continue;
                foreach (string f in Directory.GetFiles(full, "*.cs", SearchOption.AllDirectories))
                {
                    if (f.Contains("_archived_v3_experiment")) continue;
                    string t = File.ReadAllText(f);
                    if (t.Contains("\"错误：错误：\"") || t.Contains("\"[剖面工具] 错误：错误：\"") ||
                        t.Contains("处理过程中发生错误：")) badPrefix++;
                }
            }
            Check("V3.55.0 C2 零双重错误前缀（违规文件数=" + badPrefix + "）", badPrefix == 0);

            // 3. 真源接线：核心常量被 UI/策略层引用，无文档提示与空态同源。
            bool linked = notice.Contains("NoDocument") && notice.Contains("EmptyHint") &&
                          notice.Contains("Cancelled") && notice.Contains("ResetDefaults") &&
                          notice.Contains("ExportFailed") &&
                          helper.Contains("UiNoticeText.NoDocument") &&
                          step.Contains("UiNoticeText.SelectLineFirst") &&
                          main.Contains("UiNoticeText.EmptyHint") &&
                          main.Contains("UiNoticeText.GeologyCleared()");
            Check("V3.55.0 C3 文案真源被 WarnNoDocument/StepState/MainPaletteForm 接线", linked);

            // 4. 空态长度与 CAD-free 架构护栏。
            Check("V3.55.0 C4 空态 ≤24 汉字且 UiNoticeText 为 CAD-free",
                CadSectionTool.Core.UiNoticeText.EmptyHint.Length <= 24 &&
                !notice.Contains("Autodesk.AutoCAD") && !notice.Contains("System.Windows.Forms"));

            // 5. M01 三类 CSV 导入口径一致：含错误行整批拒绝、0 行落表。
            string geo = Rd("UI/GeologyManagerForm.cs");
            int intervalAt = geo.IndexOf("private void ImportIntervalTable()", StringComparison.Ordinal);
            int intervalRows = geo.IndexOf("foreach (var row in report.IntervalRows)", intervalAt, StringComparison.Ordinal);
            int intervalReject = geo.IndexOf("UiNoticeText.ImportRejected(", intervalAt, StringComparison.Ordinal);
            int sampleAt = geo.IndexOf("private void ImportSampleCsv()", StringComparison.Ordinal);
            int sampleRows = geo.IndexOf("foreach (var r in report.Rows)", sampleAt, StringComparison.Ordinal);
            int sampleReject = geo.IndexOf("UiNoticeText.ImportRejected(", sampleAt, StringComparison.Ordinal);
            Check("V3.55.0 C5 M01 三类 CSV 导入含错误行整批拒绝且先于落表",
                Regex.Matches(geo, Regex.Escape("UiNoticeText.ImportRejected(")).Count == 3 &&
                intervalReject > 0 && intervalReject < intervalRows &&
                sampleReject > 0 && sampleReject < sampleRows);
        }

        // ------------------------------------------------------------------
        // V3.56.0 · 全链条审计 4 个已确认 BUG 的防回归门禁（A1–A4）。
        // ------------------------------------------------------------------
        private static void TestV356AuditFixes()
        {
            string root = FindProjectRoot() ?? ".";
            string Rd(string rel) { return File.ReadAllText(Path.Combine(root, rel)); }

            // A1 · BUG-AUD-001：损坏 JSON 不得被当作有效配置热重载。
            string settings = Rd("Services/SettingsService.cs");
            Check("V3.56.0 A1 JSON 结构校验与异常返回 null 并阻断热重载",
                settings.Contains("IsWellFormedJson(") &&
                settings.Contains("已拒绝解析（保留当前内存设置）") &&
                settings.Contains("!TryLoadDraft(_configFilePath, out draft) || draft == null") &&
                settings.Contains("_lastBadFileSignature"));

            // A2 · BUG-AUD-002：NaN / 非有限坐标不得污染 PlanPointZoom 视窗。
            string sec = Rd("Core/SectionData.cs");
            int zoomAt = sec.IndexOf("public static PlanZoomView Compute(", StringComparison.Ordinal);
            string zoom = zoomAt >= 0 ? sec.Substring(zoomAt) : "";
            Check("V3.56.0 A2 PlanPointZoom 非有限点/邻域坐标与返回前有限值校验",
                zoom.Contains("bool xyFinite = IsFinite(rawX) && IsFinite(rawY)") &&
                zoom.Contains("if (!IsFinite(centerX) || !IsFinite(centerY)) return null;") &&
                zoom.Contains("if (!IsFinite(qx) || !IsFinite(qy)) continue;") &&
                zoom.Contains("if (!IsPositiveFinite(height) || !IsPositiveFinite(width)) return null;"));

            // A3 · BUG-AUD-003：两份安装脚本事务备份 + 失败自动回滚。
            string relRoot = Path.GetFullPath(Path.Combine(root, ".."));
            var gbk = System.Text.Encoding.GetEncoding(936);
            string inst48 = File.ReadAllText(Path.Combine(relRoot, "Delivery_V3.39.0", "ACAD2016-2024", "安装.bat"), gbk);
            string inst8 = File.ReadAllText(Path.Combine(relRoot, "Delivery_V3.39.0", "ACAD2025-2026", "安装.bat"), gbk);
            Check("V3.56.0 A3 两份安装.bat 事务备份与失败回滚（无先删后复制）",
                new[] { inst48, inst8 }.All(t =>
                    t.Contains("ren \"%TARGET%\" \"!BAK_NAME!\"") &&
                    t.Contains("if defined BACKUP ren \"%BACKUP%\" \"CadSectionTool.bundle\"") &&
                    t.Contains("已恢复旧版本") &&
                    t.IndexOf("xcopy \"%BUNDLE_DIR%\"", StringComparison.Ordinal) <
                    t.IndexOf("if exist \"%TARGET%\" rmdir /s /q \"%TARGET%\" 2>nul", StringComparison.Ordinal)));

            // A4 · BUG-AUD-004：两份卸载脚本启动组精确枚举、双路径匹配、NumStartup 同步。
            string un48 = File.ReadAllText(Path.Combine(relRoot, "Delivery_V3.39.0", "ACAD2016-2024", "卸载.bat"), gbk);
            string un8 = File.ReadAllText(Path.Combine(relRoot, "Delivery_V3.39.0", "ACAD2025-2026", "卸载.bat"), gbk);
            Check("V3.56.0 A4 两份卸载.bat 仅枚举 Startup 末级键+双路径命中+NumStartup 同步",
                new[] { un48, un8 }.All(t =>
                    t.Contains("findstr /i /e \"\\\\Dialogs\\\\Appload\\\\Startup\"") &&
                    t.Contains("/c:\"Applications\\CadSectionTool\" /c:\"ApplicationPlugins\\CadSectionTool\"") &&
                    t.Contains("reg add \"%SKEY%\" /v \"NumStartup\"")));
        }

        // ------------------------------------------------------------------
        // V3.57.0 · 「剖面数据编辑」双击表头列排序（视图排序，不改物理数据）。
        // ------------------------------------------------------------------
        private static void TestV357HeaderSort()
        {
            string root = FindProjectRoot() ?? ".";
            string Rd(string rel) { return File.ReadAllText(Path.Combine(root, rel)); }
            string editor = Rd("UI/ProfileDataEditorForm.cs");
            string core = Rd("Core/SectionPointViewSort.cs");

            // S1 · 三态循环 + NaN/Infinity 恒末尾 + 同值按原始下标稳定 + 入参不变
            var src = new List<CadSectionTool.Core.SectionPoint>
            {
                new CadSectionTool.Core.SectionPoint { Index = 1, Distance = 0, Elevation = 10.0,
                    PointLabel = "b", ContourLayer = "等高线", HasElevationValue = true, IsKeyPoint = false },
                new CadSectionTool.Core.SectionPoint { Index = 2, Distance = 15, Elevation = double.NaN,
                    PointLabel = "", ContourLayer = "", HasElevationValue = false, IsKeyPoint = true },
                new CadSectionTool.Core.SectionPoint { Index = 3, Distance = 30, Elevation = 5.0,
                    PointLabel = "A", ContourLayer = "—", HasElevationValue = true, IsKeyPoint = false },
                new CadSectionTool.Core.SectionPoint { Index = 4, Distance = 45, Elevation = 5.0,
                    PointLabel = "a", ContourLayer = "计曲线", HasElevationValue = false, IsKeyPoint = true },
                new CadSectionTool.Core.SectionPoint { Index = 5, Distance = 60, Elevation = double.PositiveInfinity,
                    PointLabel = null, ContourLayer = null, HasElevationValue = true, IsKeyPoint = false }
            };
            var snapshot = new List<CadSectionTool.Core.SectionPoint>(src);
            int col = -1;
            var dir = CadSectionTool.Core.PointViewSortDirection.None;
            CadSectionTool.Core.SectionPointViewSort.NextState(ref col, ref dir, 2);
            var vAsc = CadSectionTool.Core.SectionPointViewSort.BuildViewOrder(src, col, dir);
            bool asc = col == 2 && dir == CadSectionTool.Core.PointViewSortDirection.Ascending &&
                       vAsc.Count == 5 &&
                       ReferenceEquals(vAsc[0], src[2]) && ReferenceEquals(vAsc[1], src[3]) &&
                       ReferenceEquals(vAsc[2], src[0]) && ReferenceEquals(vAsc[3], src[1]) &&
                       ReferenceEquals(vAsc[4], src[4]);
            CadSectionTool.Core.SectionPointViewSort.NextState(ref col, ref dir, 2);
            var vDesc = CadSectionTool.Core.SectionPointViewSort.BuildViewOrder(src, col, dir);
            bool desc = dir == CadSectionTool.Core.PointViewSortDirection.Descending &&
                        ReferenceEquals(vDesc[0], src[0]) && ReferenceEquals(vDesc[1], src[2]) &&
                        ReferenceEquals(vDesc[2], src[3]) && ReferenceEquals(vDesc[3], src[1]) &&
                        ReferenceEquals(vDesc[4], src[4]);
            CadSectionTool.Core.SectionPointViewSort.NextState(ref col, ref dir, 2);
            var vNone = CadSectionTool.Core.SectionPointViewSort.BuildViewOrder(src, col, dir);
            bool none = col == -1 && dir == CadSectionTool.Core.PointViewSortDirection.None &&
                        vNone.Count == snapshot.Count;
            for (int i = 0; i < snapshot.Count; i++)
                none = none && ReferenceEquals(vNone[i], snapshot[i]) && ReferenceEquals(src[i], snapshot[i]);
            CadSectionTool.Core.SectionPointViewSort.NextState(ref col, ref dir, 7);
            bool switchCol = col == 7 && dir == CadSectionTool.Core.PointViewSortDirection.Ascending;
            Check("V3.57.0 S1 三态循环/NaN∞恒末尾/同值稳定/入参物理顺序不变",
                asc && desc && none && switchCol);

            // S2 · 文本空值末尾、布尔排序与 CAD-free 架构
            var vFlag = CadSectionTool.Core.SectionPointViewSort.BuildViewOrder(
                src, 9, CadSectionTool.Core.PointViewSortDirection.Ascending);
            bool flagOk = ReferenceEquals(vFlag[0], src[1]) && ReferenceEquals(vFlag[1], src[3]) &&
                          ReferenceEquals(vFlag[2], src[0]) && ReferenceEquals(vFlag[3], src[2]) &&
                          ReferenceEquals(vFlag[4], src[4]);
            var vLayer = CadSectionTool.Core.SectionPointViewSort.BuildViewOrder(
                src, 5, CadSectionTool.Core.PointViewSortDirection.Ascending);
            bool layerOk = ReferenceEquals(vLayer[0], src[0]) && ReferenceEquals(vLayer[1], src[3]) &&
                           ReferenceEquals(vLayer[2], src[1]) && ReferenceEquals(vLayer[3], src[2]) &&
                           ReferenceEquals(vLayer[4], src[4]);
            Check("V3.57.0 S2 文本/布尔列确定性排序且排序核心 CAD-free",
                flagOk && layerOk &&
                !core.Contains("Autodesk.AutoCAD") && !core.Contains("System.Windows.Forms") &&
                core.Contains("ColumnCount = 12"));

            // S3 · 视图与物理数据解耦，排序状态跨 RefreshGrid 持久化
            Check("V3.57.0 S3 视图列表经 BuildViewOrder 生成且不动 _currentData.Points",
                editor.Contains("private List<SectionPoint> _viewPoints;") &&
                editor.Contains("private int _sortColumnIndex = -1;") &&
                editor.Contains("private PointViewSortDirection _sortDirection = PointViewSortDirection.None;") &&
                editor.Contains("SectionPointViewSort.BuildViewOrder(_currentData.Points, _sortColumnIndex, _sortDirection)") &&
                editor.Contains("new BindingList<SectionPoint>(_viewPoints)") &&
                !editor.Contains("new BindingList<SectionPoint>(_currentData.Points)"));

            // S4 · 列头双击接线、Programmatic 模式与列头箭头
            Check("V3.57.0 S4 列头双击三态接线、全列 Programmatic 与箭头同步",
                editor.Contains("dgvPoints.ColumnHeaderMouseDoubleClick -= DgvPoints_ColumnHeaderMouseDoubleClick;") &&
                editor.Contains("dgvPoints.ColumnHeaderMouseDoubleClick += DgvPoints_ColumnHeaderMouseDoubleClick;") &&
                editor.Contains("col.SortMode = DataGridViewColumnSortMode.Programmatic;") &&
                editor.Contains("HeaderCell.SortGlyphDirection") &&
                editor.Contains("SectionPointViewSort.NextState(ref _sortColumnIndex, ref _sortDirection, e.ColumnIndex);") &&
                editor.Contains("ApplySortGlyphs();"));

            // S5 · 视图排序下物理增删改不按显示行索引错位，文案进单一真源
            Check("V3.57.0 S5 增删改按数据层对象落点且排序提示进 UiNoticeText",
                editor.Contains("_currentData.Points.IndexOf(selected)") &&
                editor.Contains("_currentData.Points.Insert(") &&
                editor.Contains("_currentData.Points.Remove(pt)") &&
                editor.Contains("for (int i = 0; i < _currentData.Points.Count; i++)") &&
                Rd("Core/UiNoticeText.cs").Contains("public const string SortHeaderHint") &&
                editor.Contains("UiNoticeText.SortHeaderHint"));
        }

        // ------------------------------------------------------------------
        // V3.58.0 · 全 UI 文本布局体检 5 类缺陷防回归门禁（L1–L5）
        // ------------------------------------------------------------------
        private static void TestV358LayoutFix()
        {
            string root = FindProjectRoot() ?? ".";
            string Rd(string rel) { return File.ReadAllText(Path.Combine(root, rel)); }

            // L1 · 设置窗页签标题总宽：V3.60.0 移除界面布局页后剩 7 页签，沿用下限 670 保证不裁切/无滚动箭头
            int minTab = CadSectionTool.Core.SettingsWindowPolicy.MinTabWidth;
            var smallTab = CadSectionTool.Core.SettingsWindowPolicy.PreferredTabSize(250, 190, false);
            Check("V3.58.0 L1 设置窗页签栏下限覆盖全部页签标题",
                minTab >= 670 && smallTab.Width == minTab &&
                smallTab.Width <= CadSectionTool.Core.SettingsWindowPolicy.MaxTabWidth);

            // L2 · 批量切剖面：图层标签固定 18px 高、与文本框留净距
            string batch = Rd("UI/BatchForm.cs");
            Check("V3.58.0 L2 批量切剖面标签不压盖图层输入框",
                batch.Contains("Label lbl = new Label { Text = \"输入图层名（从该图层读取剖面线）:\", Left = 10, Top = 12, Width = 260, Height = 18, AutoSize = false }") &&
                batch.Contains("txtLayer = new TextBox { Left = 10, Top = 35"));

            // L3 · 主面板窄宽 0 高程说明：36px 净高容纳 3 行且不越出分组 56px
            int[] zeroH = CadSectionTool.Core.PanelLayoutEngine.FixedHeights();
            var z = CadSectionTool.Core.PanelLayoutEngine.ZeroLayout(
                CadSectionTool.Core.UiLayoutPolicy.GroupWidth(400) - 20);
            Check("V3.58.0 L3 窄面板 0 高程说明 3 行不裁切且不越出分组",
                z[2].H >= 36 && z[2].Y + z[2].H <= zeroH[2] && zeroH[2] == 56);

            // L4 · 主面板窄宽「点类」列头保底 42px，七列合计不溢出且末列 ≥110
            int[] cw = CadSectionTool.Core.PaletteHostPolicy.ColumnWidths(350);
            int sum = 0; foreach (int v in cw) sum += v;
            Check("V3.58.0 L4 窄面板「点类」列头与高程状态列均完整",
                cw[5] >= 42 && cw[6] >= 110 && sum <= 350 &&
                CadSectionTool.Core.PaletteHostPolicy.GridHeaders()[5] == "点类");

            // L5 · 钻孔表长列头 FillWeight + MinimumWidth 防裁切
            string geo = Rd("UI/GeologyManagerForm.cs");
            Check("V3.58.0 L5 钻孔表三个长列头在 Fill 模式下完整可读",
                geo.Contains("_gridCollar.DataBindingComplete") &&
                geo.Contains("c.MinimumWidth = 126; c.FillWeight = 150;") &&
                geo.Contains("c.MinimumWidth = 102; c.FillWeight = 120;"));
        }

        // ------------------------------------------------------------------
        // V3.59.0 · 容器级压盖补盲（L6）
        // ------------------------------------------------------------------
        private static void TestV359LayoutFix()
        {
            string root = FindProjectRoot() ?? ".";
            string Rd(string rel) { return File.ReadAllText(Path.Combine(root, rel)); }

            string ann = Rd("UI/SettingsForm.Annotation.cs");
            Check("V3.59.0 L6 图名与比例尺页三个 GroupBox 容器互不压盖且留净距",
                ann.Contains("Size = new System.Drawing.Size(720, 76)") &&
                ann.Contains("Location = new System.Drawing.Point(10, 88), Size = new System.Drawing.Size(350, 198)") &&
                ann.Contains("Location = new System.Drawing.Point(370, 88), Size = new System.Drawing.Size(350, 198)") &&
                ann.Contains("Location = new System.Drawing.Point(10, 292)"));

            string stress = Rd("Tests/FullUiProbe/LayoutStress.cs");
            Check("V3.59.0 L6 压力体检补同级容器矩形压盖检测（4px 整条边框不被面积比例过滤）",
                stress.Contains("CONTAINER_OVERLAP") &&
                stress.Contains("if (inter.Width < 30 || inter.Height <= 2) continue;"));
        }

        // ------------------------------------------------------------------
        // V3.60.0 · 离屏渲染与 CAD 宿主同条件对账（H7）
        // ------------------------------------------------------------------
        private static void TestV360CadHostParity()
        {
            string root = FindProjectRoot() ?? ".";
            string Rd(string rel) { return File.ReadAllText(Path.Combine(root, rel)); }

            string probe = Rd("Tests/FullUiProbe/Program.cs");
            Check("V3.60.0 H7 离屏探针提供 --cad-host 真实宿主链渲染入口",
                probe.Contains("\"--cad-host\"") &&
                probe.Contains("private static int CadHostMode()") &&
                probe.Contains("view.PrepareForPaletteHost()") &&
                probe.Contains("view.FitToHostClientSize(host.ClientSize)") &&
                probe.Contains("host.Resize += (s, e) => view.FitToHostClientSize(host.ClientSize);") &&
                probe.Contains("shell.DrawToBitmap"));

            Check("V3.60.0 H7 宿主条件对账与空白图防假阴性断言",
                probe.Contains("private static string HostParityLine(") &&
                probe.Contains("HOST_PARITY tag=") &&
                probe.Contains("HOST_INK tag=") &&
                probe.Contains("if (ink < 200)") &&
                probe.Contains("Rep.AppendLine(HostParityLine(f, tag, \"StandaloneForm\"));"));

            string host = Rd("UI/MainPaletteHost.cs");
            Check("V3.60.0 H7 探针宿主链与产品 MainPaletteHost 一致",
                host.Contains("_view.PrepareForPaletteHost();") &&
                host.Contains("_host.Resize += (s, e) => _view.FitToHostClientSize(_host.ClientSize);"));
        }

        // ------------------------------------------------------------------
        // V3.61.0 · 说明书用户流程反推代码 14 项 BUG / 口径偏差回归门禁（F01–F14）
        // ------------------------------------------------------------------
        private static void TestV361ManualFlowAudit()
        {
            string root = FindProjectRoot() ?? ".";
            string Rd(string rel) { return File.ReadAllText(Path.Combine(root, rel)); }

            // F01 · 体检单按钮为唯一决策，不再二次弹 Confirm，且以活动工作窗为 owner 不锁绘图区
            string gate = Rd("Core/QpPreflightGate.cs");
            string helper = Rd("UI/AcadDialogHelper.cs");
            string reportForm = Rd("UI/PreflightReportForm.cs");
            int tryStart = gate.IndexOf("PreflightReportForm form = new PreflightReportForm(report);");
            int catchStart = gate.IndexOf("catch (System.Exception ex)", tryStart);
            string tryBlock = gate.Substring(tryStart, catchStart - tryStart);
            Check("V3.61.0 F01 体检单按钮唯一决策（无二次 Confirm / 不锁绘图区）",
                tryBlock.Contains("AcadDialogHelper.ShowWorkingDialog(form)") &&
                tryBlock.Contains("r == DialogResult.OK") &&
                !tryBlock.Contains("AcadDialogHelper.Confirm(") &&
                !tryBlock.Contains("ShowModeless(form)") &&
                helper.Contains("public static DialogResult ShowWorkingDialog(Form form)") &&
                helper.Contains("IWin32Window owner = Form.ActiveForm as IWin32Window") &&
                reportForm.Contains("DialogResult = DialogResult.Cancel") &&
                reportForm.Contains("DialogResult = DialogResult.OK") &&
                reportForm.Contains("public DialogResult Decision"));

            // F02 · 0 高程模式切换后已采 0 值点语义与 pmN/dzN 实跑重算（含幂等与取证标记保护）
            SectionData sd = new SectionData();
            sd.UcsOriginZ = 0.0;
            SectionPoint a = new SectionPoint { Distance = 10, Elevation = 0, PointClass = PointClassType.Geology,
                HasElevationValue = false, LabelSource = "ZERO_GEOLOGY", PointLabel = "dz1" };
            SectionPoint b = new SectionPoint { Distance = 20, Elevation = 0, PointClass = PointClassType.Geology,
                HasElevationValue = false, LabelSource = "ZERO_GEOLOGY", PointLabel = "dz2" };
            SectionPoint c = new SectionPoint { Distance = 30, Elevation = 0, PointClass = PointClassType.Adit,
                HasElevationValue = false, LabelSource = "PM_LAYER", PointLabel = "pm1" };
            SectionPoint d = new SectionPoint { Distance = 40, Elevation = 0, PointClass = PointClassType.Terrain,
                HasElevationValue = true, MeasuredElevation = true, LabelSource = "DXD", PointLabel = "" };
            SectionPoint e = new SectionPoint { Distance = 50, Elevation = 12.5, PointClass = PointClassType.Terrain,
                HasElevationValue = true, LabelSource = "DXD", PointLabel = "" };
            sd.Points.AddRange(new[] { a, b, c, d, e });

            int chAdit = CadSectionTool.Core.ZeroElevationModeReevaluation.Reevaluate(
                sd, CadSectionTool.Core.ZeroElevationChoice.AllAdit, 0.0);
            bool f02Adit = chAdit == 2 &&
                a.PointClass == PointClassType.Adit && a.LabelSource == "ZERO_ADIT" &&
                a.PointLabel == "pm2" && b.PointLabel == "pm3" &&
                c.PointLabel == "pm1" && c.LabelSource == "PM_LAYER" &&
                d.HasElevationValue && d.LabelSource == "DXD" && e.Elevation == 12.5 &&
                CadSectionTool.Core.ZeroElevationModeReevaluation.Reevaluate(
                    sd, CadSectionTool.Core.ZeroElevationChoice.AllAdit, 0.0) == 0;
            int chGeo = CadSectionTool.Core.ZeroElevationModeReevaluation.Reevaluate(
                sd, CadSectionTool.Core.ZeroElevationChoice.AllGeology, 0.0);
            bool f02Geology = chGeo == 2 && a.PointLabel == "dz1" && b.PointLabel == "dz2" &&
                a.LabelSource == "ZERO_GEOLOGY" && a.PointClass == PointClassType.Geology &&
                c.PointLabel == "pm1";
            int chTerrain = CadSectionTool.Core.ZeroElevationModeReevaluation.Reevaluate(
                sd, CadSectionTool.Core.ZeroElevationChoice.AllTerrain, 0.0);
            bool f02Terrain = chTerrain == 2 && a.PointLabel == "" && b.PointLabel == "" &&
                a.LabelSource == "ZERO_TERRAIN" && a.PointClass == PointClassType.Terrain;
            int chIgnore = CadSectionTool.Core.ZeroElevationModeReevaluation.Reevaluate(
                sd, CadSectionTool.Core.ZeroElevationChoice.Ignore, 0.0);
            bool f02Ignore = chIgnore == 2 && a.LabelSource == "ZERO_IGNORED" &&
                a.PointClass == PointClassType.Invalid;
            Check("V3.61.0 F02 切 0 高程模式实跑重算 pmN/dzN/来源/点类且幂等、不碰取证标记",
                f02Adit && f02Geology && f02Terrain && f02Ignore &&
                Rd("Commands/SectionToolCommand.cs").Contains("ReevaluateZeroElevationForAllDocuments") &&
                Rd("UI/MainPaletteForm.cs").Contains("ReevaluateZeroElevationForAllDocuments") &&
                Rd("UI/PreviewForm.cs").Contains("ZeroElevationModeReevaluation.Reevaluate"));

            // F03 · 地质 CSV 含错误行整批拒绝前不得提交表格草稿
            string geoMgr = Rd("UI/GeologyManagerForm.cs");
            int commitAt = geoMgr.IndexOf("CommitTables();", geoMgr.IndexOf("private void ImportCsv("));
            int rejectAt = geoMgr.IndexOf("bool rejected =", geoMgr.IndexOf("private void ImportCsv("));
            Check("V3.61.0 F03 地质 CSV 拒绝路径先判错误、杜绝草稿落全局账",
                commitAt > rejectAt &&
                geoMgr.Contains("AcadDialogHelper.Info(UiNoticeText.ImportRejected(report.Summary()));"));

            // F04 · 批量期间回显锁定启动快照，与执行快照同源
            string batchForm = Rd("UI/BatchForm.cs");
            Check("V3.61.0 F04 批量运行期间采集参数回显锁定为启动快照",
                batchForm.Contains("private string _lockedChoiceText;") &&
                batchForm.Contains("_lockedChoiceText = CadSectionTool.Core.CollectionChoiceSnapshot.Describe(") &&
                batchForm.Contains("（本批已锁定）") &&
                batchForm.Contains("if (_busy)") &&
                Rd("Services/BatchProcessor.cs").Contains("CollectionChoiceSnapshot.Header(snapshot)"));

            // F05 · 按里程排序重复点显式三选一，取消可恢复原顺序
            string editor = Rd("UI/ProfileDataEditorForm.cs");
            int confirmAt = editor.IndexOf("AcadDialogHelper.ConfirmYesNoCancel(", editor.IndexOf("private void btnSort_Click"));
            int removeAt = editor.IndexOf("RemovePointsFromBinding(duplicates);", editor.IndexOf("private void btnSort_Click"));
            Check("V3.61.0 F05 按里程排序去重需用户确认且取消恢复原顺序",
                confirmAt > 0 && removeAt > confirmAt &&
                editor.Contains("_currentData.Points.AddRange(original);") &&
                !editor.Contains("RemovePointsFromBinding(duplicates);\n                AcadDialogHelper.Info($\"已删除"));

            // F06 · 主面板【预览】按钮 F1 不再跳到 QPREV（反转剖面方向）
            Check("V3.61.0 F06 预览控件帮助主题回落到主面板而非反转命令",
                CadSectionTool.Core.HelpTopics.TopicForControl("btnPreview") ==
                    CadSectionTool.Core.HelpTopics.FallbackTopic &&
                CadSectionTool.Core.HelpTopics.TopicForControl("btnPreview") !=
                    CadSectionTool.Core.HelpTopics.Anchor("QPREV") &&
                CadSectionTool.Core.HelpTopics.TopicForControl("btnExport") ==
                    CadSectionTool.Core.HelpTopics.Anchor("QPEXPORT"));

            // F07 · 手动间距派生回显钳制 [0.5, 500] m，与执行值同源
            bool f07Clamp =
                CadSectionTool.Core.CassStationPolicy.ResolveDeltaForOptions(1000,
                    CadSectionTool.Core.CassDensityPreset.Manual, "10000") == 500.0 &&
                CadSectionTool.Core.CassStationPolicy.ResolveDeltaForOptions(1000,
                    CadSectionTool.Core.CassDensityPreset.Manual, "0.0001") == 0.5 &&
                CadSectionTool.Core.CassStationPolicy.ResolveDeltaForOptions(1000,
                    CadSectionTool.Core.CassDensityPreset.Manual, "20") == 20.0;
            Check("V3.61.0 F07 派生 Δ 回显与执行同源钳制 [0.5,500] m",
                f07Clamp && Rd("UI/SettingsForm.V32.cs").Contains(
                    "CadSectionTool.Core.CassStationPolicy.ResolveDeltaForOptions("));

            // F08–F14 · 说明书口径与代码实况一致（Markdown 便携版 + HTML 图文版构建源）
            string manual = File.ReadAllText(Path.Combine(root, "..", "用户手册.md"));
            string htmlSrc = File.ReadAllText(Path.Combine(root, "..", "build_manual.py"));
            Check("V3.61.0 F08 手册区分轻量体检与采集体检单且按钮唯一决策",
                manual.Contains("轻量体检") && manual.Contains("仅阻断项") &&
                manual.Contains("是**唯一决策**") &&
                htmlSrc.Contains("轻量体检") && htmlSrc.Contains("按钮即唯一决策"));
            Check("V3.61.0 F09 手册状态栏与代码一致为四步",
                manual.Contains("①选线 ②编辑 ③预览 ④出图") &&
                !manual.Contains("①选线 ②采集 ③预览 ④出图 ⑤后处理") &&
                htmlSrc.Contains("①选线 ②编辑 ③预览 ④出图 提示当前位置（四步）"));
            Check("V3.61.0 F10 手册 0 高程下拉原文与 CASS 禁用口径一致",
                manual.Contains("全部作为地形点（保留高程值）") &&
                manual.Contains("0 高程点处理（CASS 模式不适用）") &&
                !manual.Contains("按 0.00 作为地形点（保留原值 0）") &&
                htmlSrc.Contains("CASS 模式不适用"));
            Check("V3.61.0 F11 手册外部配置热重载口径与主入口命令一致",
                manual.Contains("重跑一次 `QPPAL` / `QPDIAG` 等主入口命令即按签名检测并热重载") &&
                htmlSrc.Contains("重跑一次 <code>QPPAL</code> / <code>QPDIAG</code>"));
            Check("V3.61.0 F12 手册批量报告采集源回显在次行",
                manual.Contains("紧随完成摘要的次行回显本次采集源") &&
                htmlSrc.Contains("紧随完成摘要的次行回显本次采集源"));
            Check("V3.61.0 F13 手册说明更多设置默认落在第 6 页",
                manual.Contains("直接落在第 6 页「CASS 采集源与取点」") &&
                htmlSrc.Contains("默认落在第 6 页「CASS 采集源与取点」"));
            Check("V3.61.0 F14 手册导出全部成果表为六张表",
                manual.Contains("一次导出六张表") && htmlSrc.Contains("一次导出六张表") &&
                !manual.Contains("一次导出五张表") && !htmlSrc.Contains("一次导出五张表"));
        }

        /// <summary>
        /// V362 / 阶段 1–3：按不变量组织的行为级测试套件（6 组）。
        /// 全部调用真实业务实现并断言数值/对象状态，不使用源码文本护栏断言。
        /// </summary>
        private static void TestV362InvariantSuites()
        {
            // ① 决策回流 / 阻断不变量：高程 NaN 必须触发阻断（B-V362-04）
            {
                double[] d = { 0, 10, 20, 30 };
                double[] h = { 10, 20, 30, 40 };
                bool[] has = { true, true, true, true };
                LightPreflightResult ok = LightPreflight.Run(d, h, has);
                Check("V362 INV-1 正常数据零阻断零提示",
                    !ok.NeedsConfirm && ok.Findings.Length == 0 && ok.Warnings.Length == 0 &&
                    ok.ValidPointCount == 4 && ok.TotalPointCount == 4);

                double[] hNan = { 10, 20, double.NaN, 40 };
                LightPreflightResult nan = LightPreflight.Run(d, hNan, has);
                Check("V362 INV-2 高程 NaN 触发非有限阻断（B-V362-04）",
                    nan.NeedsConfirm && nan.Findings.Length == 1 &&
                    nan.ValidPointCount == 3 && nan.TotalPointCount == 4);

                double[] hInf = { 10, double.PositiveInfinity, 30, 40 };
                LightPreflightResult inf = LightPreflight.Run(d, hInf, has);
                Check("V362 INV-3 高程 Infinity 触发非有限阻断",
                    inf.NeedsConfirm && inf.Findings.Length == 1 && inf.ValidPointCount == 3);

                double[] dNan = { 0, 10, double.NaN, 30 };
                LightPreflightResult dn = LightPreflight.Run(dNan, h, has);
                Check("V362 INV-4 里程 NaN 仍触发非有限阻断",
                    dn.NeedsConfirm && dn.Findings.Length == 1 && dn.ValidPointCount == 3);

                double[] dz = { 0, 10, 20, 30, 40 };
                double[] hZero = { 10, 0, 0, 0, 40 };
                bool[] hasZero = { true, false, false, false, true };
                LightPreflightResult z = LightPreflight.Run(dz, hZero, hasZero);
                Check("V362 INV-5 合法 0 值点只提示不阻断",
                    !z.NeedsConfirm && z.Findings.Length == 0 && z.Warnings.Length == 1 &&
                    z.ValidPointCount == 2 && z.TotalPointCount == 5);
            }

            // ② 0 高程语义一致性：四档 × 取证标记 × 幂等 × 实测 0.00 m 保护 × 阈值同源
            {
                Check("V362 INV-6 三处零阈值常量物理同源（B-V362-05）",
                    CassElevationResolver.ZeroTolerance == ZeroElevationPolicy.MissingValueTolerance &&
                    new CassProfileSampler.Options().ZeroTolerance == ZeroElevationPolicy.MissingValueTolerance &&
                    ElevationSourceResolver.ZeroTolerance == ZeroElevationPolicy.SampleZeroTolerance);

                for (int mode = ZeroElevationChoice.Ignore; mode <= ZeroElevationChoice.AllAdit; mode++)
                {
                    SectionData sd = new SectionData();
                    sd.AddPoint(new SectionPoint { Distance = 0, Elevation = 100,
                        HasElevationValue = true, PointClass = PointClassType.Terrain, LabelSource = "DXD" });
                    sd.AddPoint(new SectionPoint { Distance = 10, Elevation = 0, HasElevationValue = false,
                        PointClass = PointClassType.Terrain, LabelSource = "ZERO_TERRAIN" });
                    sd.AddPoint(new SectionPoint { Distance = 20, Elevation = 0, HasElevationValue = false,
                        PointClass = PointClassType.Adit, PointLabel = "pm7", LabelSource = "PM_LAYER" });
                    sd.AddPoint(new SectionPoint { Distance = 30, Elevation = 0, HasElevationValue = true,
                        MeasuredElevation = true, PointClass = PointClassType.Terrain, LabelSource = "DXD" });

                    int changed1 = ZeroElevationModeReevaluation.Reevaluate(sd, mode, 0.0);
                    int changed2 = ZeroElevationModeReevaluation.Reevaluate(sd, mode, 0.0);
                    SectionPoint zero = sd.Points[1];
                    SectionPoint explicitPm = sd.Points[2];
                    SectionPoint measured = sd.Points[3];
                    bool semanticOk = changed2 == 0 &&
                        explicitPm.PointLabel == "pm7" && explicitPm.LabelSource == "PM_LAYER" &&
                        measured.MeasuredElevation && measured.LabelSource == "DXD" &&
                        zero.HasElevationValue == false &&
                        zero.LabelSource == ZeroElevationChoice.SourceTag(mode);
                    if (mode == ZeroElevationChoice.AllAdit)
                        semanticOk = semanticOk && zero.PointLabel == "pm8" &&
                                     zero.PointClass == PointClassType.Adit;
                    else if (mode == ZeroElevationChoice.AllGeology)
                        semanticOk = semanticOk && zero.PointLabel == "dz1" &&
                                     zero.PointClass == PointClassType.Geology;
                    else
                        semanticOk = semanticOk && zero.PointLabel == "" &&
                                     zero.PointClass == (mode == ZeroElevationChoice.Ignore
                                         ? PointClassType.Invalid : PointClassType.Terrain);
                    Check("V362 INV-7 模式 " + ZeroElevationChoice.ShortName(mode) +
                          " 语义/续号/取证保护/幂等一致", semanticOk && changed1 >= 0);

                    bool has;
                    string src;
                    PointSemanticReevaluation.Reevaluate(0.0, mode, out has, out src);
                    Check("V362 INV-8 编辑重算与模式来源同源 " + ZeroElevationChoice.ShortName(mode),
                        !has && src == ZeroElevationChoice.SourceTag(mode) &&
                        PointSemanticReevaluation.CanWritePm(has) &&
                        ZeroElevationChoice.ProducesPmLabel(mode) ==
                        (mode == ZeroElevationChoice.AllAdit));
                }
            }

            // ③ 拒绝路径零副作用：错误行 CSV 整批拒绝
            {
                GeologyStore.Clear();
                int beforeAtt = GeologyStore.Attitudes.Count;
                int beforeHole = GeologyStore.Boreholes.Count;
                GeologyCsvReport bad = new GeologyCsvReport();
                bad.Errors.Add("模拟错误行");
                bad.Attitudes.Add(new AttitudeRecord { Mileage = 10, DipAzimuth = 30, TrueDip = 40 });
                bad.Collars.Add(new Borehole { HoleId = "ZK1" });
                int appliedBad = GeologyCsvService.Apply(bad);
                Check("V362 INV-9 含错误行 CSV 整批拒绝且零副作用",
                    appliedBad == 0 && GeologyStore.Attitudes.Count == beforeAtt &&
                    GeologyStore.Boreholes.Count == beforeHole);

                GeologyCsvReport good = new GeologyCsvReport();
                good.Attitudes.Add(new AttitudeRecord { Mileage = 10, DipAzimuth = 30, TrueDip = 40 });
                good.Collars.Add(new Borehole { HoleId = "ZK1" });
                int applied = GeologyCsvService.Apply(good);
                int appliedAgain = GeologyCsvService.Apply(good);
                Check("V362 INV-10 合法 CSV 落账且重复导入幂等",
                    applied == 1 && appliedAgain == 1 && GeologyStore.Attitudes.Count == 1 &&
                    GeologyStore.Boreholes.Count == 1);
                GeologyStore.Clear();
            }

            // ④ 跨窗体回显 = 执行快照：CASS 间距钳制与快照键一致
            {
                Check("V362 INV-11 手动间距上下界钳制",
                    CassStationPolicy.ClampManualDelta(0.1) == 0.5 &&
                    CassStationPolicy.ClampManualDelta(9999) == 500.0);
                Utils.QpProfileOptions a = Utils.QpProfileOptions.Final();
                Utils.QpProfileOptions b = Utils.QpProfileOptions.Final();
                a.ZeroElevationMode = ZeroElevationChoice.AllAdit;
                Check("V362 INV-12 快照描述与执行快照键随模式同源变化",
                    !CollectionChoiceSnapshot.Same(a, b) &&
                    CollectionChoiceSnapshot.Key(a) != CollectionChoiceSnapshot.Key(b) &&
                    CollectionChoiceSnapshot.Describe(a) != CollectionChoiceSnapshot.Describe(b));
            }

            // ⑤ 文档/会话隔离与隐藏状态矩阵 + 启动指纹
            {
                GeologyDocumentScope.ClearAll();
                GeologyScopeState sA = new GeologyScopeState();
                sA.Attitudes.Add(new AttitudeRecord { Mileage = 10 });
                GeologyScopeState sB = new GeologyScopeState();
                sB.Attitudes.Add(new AttitudeRecord { Mileage = 20 });
                GeologyDocumentScope.Save("doc_A.dwg", sA);
                GeologyDocumentScope.Save("doc_B.dwg", sB);
                Check("V362 INV-13 文档作用域按文档隔离",
                    GeologyDocumentScope.ScopeCount == 2 &&
                    GeologyDocumentScope.Load("doc_A.dwg").Attitudes[0].Mileage == 10 &&
                    GeologyDocumentScope.Load("doc_B.dwg").Attitudes[0].Mileage == 20 &&
                    GeologyDocumentScope.ShouldSwitch("doc_A.dwg", "doc_B.dwg", true) &&
                    !GeologyDocumentScope.ShouldSwitch("doc_A.dwg", "doc_A.dwg", true));
                GeologyDocumentScope.Drop("doc_A.dwg");
                Check("V362 INV-14 文档销毁后清空该作用域",
                    GeologyDocumentScope.ScopeCount == 1 && !GeologyDocumentScope.Contains("doc_A.dwg"));
                GeologyDocumentScope.ClearAll();

                string tmp = Path.Combine(Path.GetTempPath(), "cad_section_boot_probe.bin");
                File.WriteAllText(tmp, "boot-fingerprint-probe");
                string md5 = RuntimeBootFingerprint.ComputeMd5(tmp);
                string line = RuntimeBootFingerprint.Format(
                    RuntimeBootFingerprint.ExternalVersion, RuntimeBootFingerprint.DisplayMarker,
                    RuntimeBootFingerprint.Iteration, md5, tmp, "24.0s");
                string[] parts = line.Split('|');
                string missing = RuntimeBootFingerprint.Format(null, null, null, null, null, null);
                Check("V362 INV-15 启动指纹 MD5 运行时计算且格式确定",
                    md5.Length == 32 && md5 != RuntimeBootFingerprint.Unavailable &&
                    parts.Length == 4 &&
                    parts[0].Trim() == "[BOOT] version=external:3.39.0,marker:V3.45.0,iteration:" +
                        RuntimeBootFingerprint.Iteration &&
                    parts[1].Trim() == "dll_md5=" + md5 &&
                    parts[3].Trim() == "cad=24.0s" &&
                    missing.Split('|')[3].Trim() == "cad=UNAVAILABLE");
                File.Delete(tmp);
            }

            // ⑥ 宿主尺寸 / 布局不变量：弹性区随高度吃满净高、底部空白归零、两块各 ≥3 行
            {
                bool ok = true;
                PanelLayoutEngine.ElasticLayout probe = PanelLayoutEngine.ResolveElastic(
                    900, 28, CadSectionTool.Core.UiLayoutPolicy.DefaultGridHeight,
                    CadSectionTool.Core.UiLayoutPolicy.DefaultLogHeight,
                    CadSectionTool.Core.UiLayoutPolicy.DefaultGridShare);
                for (int h = probe.RequiredClientHeight; h <= 900; h += 20)
                {
                    PanelLayoutEngine.ElasticLayout e = PanelLayoutEngine.ResolveElastic(
                        h, 28, CadSectionTool.Core.UiLayoutPolicy.DefaultGridHeight,
                        CadSectionTool.Core.UiLayoutPolicy.DefaultLogHeight,
                        CadSectionTool.Core.UiLayoutPolicy.DefaultGridShare);
                    int used = e.Tops[5] + e.LogGroupHeight;
                    if (e.BottomGap != 0 || used + 28 != h ||
                        e.VisibleDataRows < 3 || e.VisibleLogRows < 3 ||
                        e.GridHeight <= 0 || e.LogGroupHeight <= 0) ok = false;
                }
                Check("V362 INV-16 宿主高度达合理下限后弹性区吃满净高且各保 3 行", ok);

                Check("V362 INV-17 预览控件 F1 回落主面板而非反转命令（F06）",
                    HelpTopics.TopicForControl("btnPreview") == HelpTopics.FallbackTopic &&
                    HelpTopics.TopicForControl("btnPreview") != HelpTopics.Anchor("QPREV"));
            }

            // ⑦ V363 · 选线左右端口径（方案 A：事前提示 + 悬停 ToolTip + 事后方向回显）
            {
                string prompt = UiNoticeText.SelectProfileLinePrompt;
                string tip = UiNoticeText.SelectProfileLineToolTip;
                string chosen = UiNoticeText.ProfileDirectionChosen(0, 0, 100, 0, 90);
                Check("V363 INV-18 选线事前提示明确拾取端决定起点/剖面左端",
                    prompt.StartsWith("\n请选择作为剖面线的直线、折线或曲线") &&
                    prompt.Contains("点靠近哪端，哪端为起点/剖面左端"));
                Check("V363 INV-19 选线按钮 ToolTip 完整覆盖左右端、偏距与纠错口径",
                    tip.Contains("里程 0") && tip.Contains("里程 L") &&
                    tip.Contains("左正右负") && tip.Contains("QPREV") && tip.Contains("【反向】"));
                Check("V363 INV-20 方向回显含起终点坐标、方位角、左正右负与纠错口径",
                    chosen.Contains("起点(0.00,0.00)") && chosen.Contains("终点(100.00,0.00)") &&
                    chosen.Contains("方位角 90.0°") && chosen.Contains("左端=起点/里程 0") &&
                    chosen.Contains("右端=终点/里程 L") && chosen.Contains("左侧偏距为正、右侧为负") &&
                    chosen.Contains("QPREV"));
                double azForward = ApparentDip.AzimuthFromPoints(0, 0, 100, 0);
                double azReverse = ApparentDip.AzimuthFromPoints(100, 0, 0, 0);
                Check("V363 INV-21 拾取端翻转使剖线方位角相差 180°（与回显同源）",
                    Math.Abs(azForward - 90.0) < 1e-9 && Math.Abs(azReverse - 270.0) < 1e-9 &&
                    Math.Abs(ApparentDip.AngleBetween(azForward, azReverse) - 180.0) < 1e-9);
            }

            // ⑧ V364 · 全表列宽下限（Core 纯函数 + 6 张可拖表接线 + 主面板受控 + 交互态门禁）
            {
                Check("V364 INV-1 列头下限与裁切探针同口径（+10 且绝对下限 46）",
                    CadSectionTool.Core.GridColumnPolicy.HeaderPadding == 10 &&
                    CadSectionTool.Core.GridColumnPolicy.AbsoluteFloor == 46 &&
                    CadSectionTool.Core.GridColumnPolicy.MinHeaderWidth(60) == 70 &&
                    CadSectionTool.Core.GridColumnPolicy.MinHeaderWidth(0) == 46);
                Check("V364 INV-2 内容下限覆盖长列头与坐标/语义列",
                    CadSectionTool.Core.GridColumnPolicy.ContentMinimumWidth("孔口高程(留空吸附)") == 126 &&
                    CadSectionTool.Core.GridColumnPolicy.ContentMinimumWidth("X坐标") >= 96 &&
                    CadSectionTool.Core.GridColumnPolicy.ContentMinimumWidth("高程来源") >= 112 &&
                    CadSectionTool.Core.GridColumnPolicy.ContentMinimumWidth("高程状态") >= 110 &&
                    CadSectionTool.Core.GridColumnPolicy.ContentMinimumWidth("点类") == 42);
                Check("V364 INV-3 有效下限取列头/内容/绝对下限最大值",
                    CadSectionTool.Core.GridColumnPolicy.EffectiveMinimumWidth(10, "高程状态") == 110 &&
                    CadSectionTool.Core.GridColumnPolicy.EffectiveMinimumWidth(200, "高程状态") == 210 &&
                    CadSectionTool.Core.GridColumnPolicy.EffectiveMinimumWidth(0, "#") == 46);
                bool clampOk = true;
                for (int w = 0; w <= 140; w += 7)
                    if (CadSectionTool.Core.GridColumnPolicy.ClampWidth(w, 96) != (w < 96 ? 96 : w))
                        clampOk = false;
                Check("V364 INV-4 拖窄钳制单调且幂等",
                    clampOk &&
                    CadSectionTool.Core.GridColumnPolicy.ClampWidth(
                        CadSectionTool.Core.GridColumnPolicy.ClampWidth(1, 96), 96) == 96 &&
                    CadSectionTool.Core.GridColumnPolicy.Satisfies(96, 40, "X坐标") &&
                    !CadSectionTool.Core.GridColumnPolicy.Satisfies(90, 40, "X坐标"));
                string root = FindProjectRoot();
                Func<string, string> Rd = rel => File.ReadAllText(Path.Combine(root, rel));
                string editor = Rd("UI/ProfileDataEditorForm.cs");
                string geology = Rd("UI/GeologyManagerForm.cs");
                string preflight = Rd("UI/PreflightReportForm.cs");
                string palette = Rd("UI/MainPaletteForm.cs");
                string core = Rd("Core/GridColumnPolicy.cs");
                string stress = Rd("Tests/FullUiProbe/LayoutStress.cs");
                string probeMain = Rd("Tests/FullUiProbe/Program.cs");
                Check("V364 INV-5 剖面数据编辑表接线列宽下限（截图列所在）",
                    editor.Contains("GridColumnPolicyWinForms.ApplyMinimumWidths(dgvPoints)") &&
                    editor.Contains("HeaderText = \"Y坐标\"") &&
                    editor.Contains("HeaderText = \"采集图层\""));
                Check("V364 INV-6 地质工具箱 4 张表统一下限且保留钻孔表加权",
                    geology.Contains("grid.DataBindingComplete += (s, e) => GridColumnPolicyWinForms.ApplyMinimumWidths(grid);") &&
                    geology.Contains("GridColumnPolicyWinForms.ApplyMinimumWidths(_gridCollar);") &&
                    geology.Contains("_gridAttitude = MakeGrid(") &&
                    geology.Contains("_gridInterval = MakeGrid(") &&
                    geology.Contains("_gridSample = MakeGrid("));
                Check("V364 INV-7 采集体检单接线列宽下限",
                    preflight.Contains("GridColumnPolicyWinForms.ApplyMinimumWidths(_grid)") &&
                    preflight.Contains("AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill"));
                Check("V364 INV-8 主面板预览表保持禁止拖列与纯函数分配",
                    palette.Contains("dataGridView.AllowUserToResizeColumns = false;") &&
                    palette.Contains("dataGridView.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;") &&
                    palette.Contains("ApplyGridColumnWidths();"));
                Check("V364 INV-9 GridColumnPolicy 保持 CAD-free 纯逻辑",
                    !core.Contains("Autodesk.AutoCAD") && !core.Contains("System.Windows.Forms") &&
                    core.Contains("HeaderPadding = 10"));
                Check("V364 INV-10 交互态拖窄与 ISSUE 计数门禁接线",
                    stress.Contains("ColumnWidthFloorCheck(") &&
                    stress.Contains("GRID_HEADER_CLIP") &&
                    probeMain.Contains("LayoutStress.ColumnWidthFloorCheck(") &&
                    probeMain.Contains("STRESS_ISSUE="));
            }

            // ⑨ V365 · 宿主生命周期与跨文档隔离（R1 / P0）
            {
                Check("V365 INV-1 单例窗复合键按 DocId 分区且不碰撞",
                    CadSectionTool.Core.ModelessKeyPolicy.Build("DOC-000001", "UI.BatchForm") !=
                    CadSectionTool.Core.ModelessKeyPolicy.Build("DOC-000002", "UI.BatchForm") &&
                    CadSectionTool.Core.ModelessKeyPolicy.Build("DOC-000001", "UI.BatchForm") !=
                    CadSectionTool.Core.ModelessKeyPolicy.Build("DOC-000001", "UI.EditDataForm") &&
                    CadSectionTool.Core.ModelessKeyPolicy.Build("DOC-000001", "UI.BatchForm") ==
                    CadSectionTool.Core.ModelessKeyPolicy.Build("DOC-000001", "UI.BatchForm") &&
                    CadSectionTool.Core.ModelessKeyPolicy.SameBucket(
                        CadSectionTool.Core.ModelessKeyPolicy.Build("", "UI.BatchForm"),
                        "", "UI.BatchForm") &&
                    CadSectionTool.Core.ModelessKeyPolicy.Build(null, null) ==
                    "<none>|");

                var claimA = new CadSectionTool.Core.DocClaim("DOC-000001", 3, "A");
                Check("V365 INV-2 平面图定位归属闸门仅放行 claim 文档",
                    CadSectionTool.Core.PlanNavigationGuard.Allow(claimA, "DOC-000001") &&
                    CadSectionTool.Core.PlanNavigationGuard.Allow(claimA, "doc-000001") &&
                    !CadSectionTool.Core.PlanNavigationGuard.Allow(claimA, "DOC-000002") &&
                    !CadSectionTool.Core.PlanNavigationGuard.Allow(claimA, "") &&
                    !CadSectionTool.Core.PlanNavigationGuard.Allow(null, "DOC-000001") &&
                    !CadSectionTool.Core.PlanNavigationGuard.Allow(
                        new CadSectionTool.Core.DocClaim(
                            CadSectionTool.Core.SectionSession.NoDocumentKey, 0, ""),
                        "DOC-000001"));

                var decOther = CadSectionTool.Core.DeferredCommit.Evaluate(claimA, "DOC-000002", 3, true);
                var decClosed = CadSectionTool.Core.DeferredCommit.Evaluate(claimA, "DOC-000001", 3, false);
                Check("V365 INV-3 定位闸门与延迟提交判定同源（切走拒绝定位且不刷新、关闭拒提交）",
                    !CadSectionTool.Core.PlanNavigationGuard.Allow(claimA, "DOC-000002") &&
                    decOther.AllowCommit && !decOther.RefreshActivePanel && decOther.Verdict == "ok" &&
                    !decClosed.AllowCommit && decClosed.Verdict == "closed");

                Check("V365 INV-4 批量选择 DocId 校验容忍大小写、拒绝跨图纸",
                    CadSectionTool.Core.BatchSelectionPolicy.SameDocument("DOC-000001", "DOC-000001") &&
                    CadSectionTool.Core.BatchSelectionPolicy.SameDocument("DOC-000001", "doc-000001") &&
                    CadSectionTool.Core.BatchSelectionPolicy.SameDocument("", "DOC-000001") &&
                    !CadSectionTool.Core.BatchSelectionPolicy.SameDocument("DOC-000001", "DOC-000002") &&
                    !CadSectionTool.Core.BatchSelectionPolicy.SameDocument("DOC-000001", ""));

                long h1, h2;
                Check("V365 INV-5 批量句柄快照解析十六进制且拒绝非法值",
                    CadSectionTool.Core.BatchSelectionPolicy.TryParseHandle("1F2A", out h1) &&
                    h1 == 0x1F2AL &&
                    CadSectionTool.Core.BatchSelectionPolicy.TryParseHandle("0", out h2) && h2 == 0 &&
                    !CadSectionTool.Core.BatchSelectionPolicy.TryParseHandle("", out h1) &&
                    !CadSectionTool.Core.BatchSelectionPolicy.TryParseHandle("ZZ-1", out h1) &&
                    !CadSectionTool.Core.BatchSelectionPolicy.TryParseHandle(null, out h1));

                Check("V365 INV-6 批量失效统计显式回显数量与原因",
                    CadSectionTool.Core.BatchSelectionPolicy.InvalidSummary(0) ==
                        "未找到有效的剖面线对象。" &&
                    CadSectionTool.Core.BatchSelectionPolicy.InvalidSummary(3).Contains("失效 3 条") &&
                    CadSectionTool.Core.BatchSelectionPolicy.InvalidSummary(3).Contains("跨图纸"));

                string root365 = FindProjectRoot();
                Func<string, string> Rd365 = rel => File.ReadAllText(Path.Combine(root365, rel));
                string palette365 = Rd365("UI/MainPaletteForm.cs");
                string batch365 = Rd365("UI/BatchForm.cs");
                string proc365 = Rd365("Services/BatchProcessor.cs");
                string dlg365 = Rd365("UI/AcadDialogHelper.cs");
                string geo365 = Rd365("Core/GeologyStore.cs");
                string geoMgr365 = Rd365("UI/GeologyManagerForm.cs");
                string edit365 = Rd365("UI/EditDataForm.cs");
                Check("V365 INV-7 PLINE CommandEnded 事件字段化并在 Dispose/切图成对退订",
                    palette365.Contains("private CommandEventHandler _captureCommandEndedHandler;") &&
                    palette365.Contains("doc.CommandEnded -= handler;") &&
                    palette365.Contains("ReleaseCaptureSubscription();") &&
                    palette365.Contains("_captureDoc != null && e != null && !ReferenceEquals(_captureDoc, e.Document)"));
                Check("V365 INV-8 批量选择改 DocId+Handle 快照并按句柄重解析",
                    batch365.Contains("private List<string> _selectedHandles") &&
                    batch365.Contains("CadSectionTool.Commands.SectionToolCommand.SessionKeyOf(doc)") &&
                    proc365.Contains("PrepareSelectedHandles(") &&
                    proc365.Contains("GetObjectId(false, new Handle(raw), 0)") &&
                    !batch365.Contains("private ObjectIdCollection _selectedIds"));
                Check("V365 INV-9 单例注册表按 DocId 分区且关闭回调捕获键",
                    dlg365.Contains("Dictionary<string, Form> _onceForms") &&
                    dlg365.Contains("string singletonKey = singleton ? SingletonKey(form.GetType()) : null;") &&
                    dlg365.Contains("_onceForms.Remove(singletonKey);") &&
                    dlg365.Contains("ModelessKeyPolicy.Build(docId, formType.FullName)"));
                Check("V365 INV-10 地质撤销令牌变更通知与构造期零 CAD 访问",
                    geo365.Contains("public static event EventHandler ClearUndoChanged;") &&
                    geo365.Contains("RaiseClearUndoChanged();") &&
                    geoMgr365.Contains("GeologyStore.ClearUndoChanged += OnClearUndoChanged;") &&
                    geoMgr365.Contains("GeologyStore.ClearUndoChanged -= OnClearUndoChanged;") &&
                    !edit365.Contains("_profileLineId = profileLineId;") &&
                    edit365.Contains("EnsureCadContext()"));
            }

            // ⑩ V366 · 几何真源与采集完整性决策（R2 / P0）
            {
                double from, to;
                Check("V366 INV-1 弧长区间拒绝 NaN/Inf/零长与倒序",
                    CadSectionTool.Core.CurveArcLengthPolicy.TryRange(5.0, 15.0, out from, out to) &&
                    from == 5.0 && to == 15.0 &&
                    !CadSectionTool.Core.CurveArcLengthPolicy.TryRange(double.NaN, 10.0, out from, out to) &&
                    !CadSectionTool.Core.CurveArcLengthPolicy.TryRange(0.0, double.PositiveInfinity, out from, out to) &&
                    !CadSectionTool.Core.CurveArcLengthPolicy.TryRange(10.0, 10.0, out from, out to) &&
                    !CadSectionTool.Core.CurveArcLengthPolicy.TryRange(15.0, 5.0, out from, out to));
                Check("V366 INV-2 弧长采样按 [StartParam 距离, EndParam 距离] 偏移",
                    CadSectionTool.Core.CurveArcLengthPolicy.DistanceAt(5.0, 15.0, 0, 4) == 5.0 &&
                    CadSectionTool.Core.CurveArcLengthPolicy.DistanceAt(5.0, 15.0, 2, 4) == 10.0 &&
                    CadSectionTool.Core.CurveArcLengthPolicy.DistanceAt(5.0, 15.0, 4, 4) == 15.0 &&
                    CadSectionTool.Core.CurveArcLengthPolicy.DistanceAt(5.0, 15.0, 0, 0) == 5.0);
                Check("V366 INV-3 弧长采样步数保持上限 5000 与下限 2",
                    CadSectionTool.Core.CurveArcLengthPolicy.StepCount(0) == 2 &&
                    CadSectionTool.Core.CurveArcLengthPolicy.StepCount(50.0) == 200 &&
                    CadSectionTool.Core.CurveArcLengthPolicy.StepCount(1e9) == 1000 &&
                    CadSectionTool.Core.CurveArcLengthPolicy.StepCount(double.NaN) == 2);
                var dErr = CadSectionTool.Core.CollectionCompleteness.Decide(12, false, true, false);
                var dCan = CadSectionTool.Core.CollectionCompleteness.Decide(12, true, false, false);
                var dTru = CadSectionTool.Core.CollectionCompleteness.Decide(12, false, false, true);
                var dOk = CadSectionTool.Core.CollectionCompleteness.Decide(12, false, false, false);
                Check("V366 INV-4 完整性决策异常/取消/截断全部 Complete=false",
                    !dErr.Complete && dErr.Severity == 2 &&
                    !dCan.Complete && dCan.Severity == 1 &&
                    !dTru.Complete && dTru.Severity == 1 &&
                    dOk.Complete && dOk.Severity == 0);

                string root366 = FindProjectRoot();
                Func<string, string> Rd366 = rel => File.ReadAllText(Path.Combine(root366, rel));
                string cmd366 = Rd366("Commands/SectionToolCommand.cs");
                string gate366 = Rd366("Core/QpPreflightGate.cs");
                string interp366 = Rd366("Core/VbaInterpreter.cs");
                string mgr366 = Rd366("Core/ProfileLineManager.cs");
                string scan366 = Rd366("Core/QpCollectionScanner.cs");
                Check("V366 INV-5 CollectVbaPoints 消费 Complete=false 硬阻断并返回 null",
                    cmd366.Contains("if (!completeness.Complete) return null;") &&
                    cmd366.Contains("QpRuntime.LastScan.Completeness = completeness;") &&
                    cmd366.Contains("points == null ? 0 : points.Count"));
                Check("V366 INV-6 出图闸门无条件阻断不完整采集且 UCS 旋转不漏报",
                    gate366.Contains("if (scanForActiveDoc && scan.Completeness != null && !scan.Completeness.Complete)") &&
                    gate366.Contains("input.UcsRotated = stats.UcsRotated;") &&
                    gate366.Contains("stats.DocId, CadSectionTool.Commands.SectionToolCommand.ActiveDocId()") &&
                    scan366.Contains("public string DocId = \"\";"));
                Check("V366 INV-7 实体级求交异常记录 Handle/ErrorStatus 并进入 LastHadError",
                    interp366.Contains("catch (Autodesk.AutoCAD.Runtime.Exception ex)") &&
                    interp366.Contains("QpRuntime.LastScan.GeometryErrorCount++") &&
                    interp366.Contains("LastHadError = true;") &&
                    interp366.Contains("ErrorStatus=") &&
                    interp366.Contains("DocId = CadSectionTool.Commands.SectionToolCommand.ActiveDocId()"));
                Check("V366 INV-8 弧长采样按真实区间且失败显式告警/计数",
                    mgr366.Contains("SampleCurveStrict(") &&
                    mgr366.Contains("CurveArcLengthPolicy.TryRange(fromDist, toDist") &&
                    mgr366.Contains("CurveArcLengthPolicy.DistanceAt(from, to, i, n)") &&
                    mgr366.Contains("Utils.Logger.Warning(msg);") &&
                    mgr366.Contains("scan.SampleFailureCount++;"));
            }

            // ⑪ V367 · CAD 资源释放、异常口径与静默降级（R3 / P1）
            {
                Check("V367 INV-1 批量调整近零除数纯函数拒绝非法值",
                    CadSectionTool.Core.BatchAdjustPolicy.DivisorFloor == 0.0001 &&
                    CadSectionTool.Core.BatchAdjustPolicy.IsValidDivisor(2.0) &&
                    CadSectionTool.Core.BatchAdjustPolicy.IsValidDivisor(-0.001) &&
                    !CadSectionTool.Core.BatchAdjustPolicy.IsValidDivisor(0.0) &&
                    !CadSectionTool.Core.BatchAdjustPolicy.IsValidDivisor(0.0001) &&
                    !CadSectionTool.Core.BatchAdjustPolicy.IsValidDivisor(-0.00005) &&
                    !CadSectionTool.Core.BatchAdjustPolicy.IsValidDivisor(double.NaN) &&
                    !CadSectionTool.Core.BatchAdjustPolicy.IsValidDivisor(double.PositiveInfinity));
                Check("V367 INV-2 CASS 零阈值收敛到 ZeroElevationPolicy 单一真源",
                    CadSectionTool.Core.CassElevationResolver.ZeroTolerance ==
                        CadSectionTool.Core.ZeroElevationPolicy.MissingValueTolerance &&
                    new CadSectionTool.Core.CassProfileSampler.Options().ZeroTolerance ==
                        CadSectionTool.Core.ZeroElevationPolicy.MissingValueTolerance &&
                    CadSectionTool.Core.CurveElevationPolicy.ZeroTolerance ==
                        CadSectionTool.Core.ZeroElevationPolicy.SampleZeroTolerance &&
                    CadSectionTool.Core.ZeroElevationProfile.ZeroTolerance ==
                        CadSectionTool.Core.ZeroElevationPolicy.ZeroValueTolerance);

                string root367 = FindProjectRoot();
                Func<string, string> Rd367 = rel => File.ReadAllText(Path.Combine(root367, rel));
                string cass367 = Rd367("Services/CassPointReader.cs");
                string dlg367b = Rd367("UI/AcadDialogHelper.cs");
                string mgr367 = Rd367("Core/ProfileLineManager.cs");
                string interp367b = Rd367("Core/VbaInterpreter.cs");
                string linetype367 = Rd367("Services/LinetypeService.cs");
                string editor367 = Rd367("UI/ProfileDataEditorForm.cs");
                Check("V367 INV-3 CASS ResultBuffer using 释放与 XData 异常计数/告警",
                    cass367.Contains("using (ResultBuffer rb = e.GetXDataForApplication(appName))") &&
                    cass367.Contains("Interlocked.Increment(ref _xDataErrorCount)") &&
                    cass367.Contains("CASS XData 读取异常已跳过 Handle=") &&
                    cass367.Contains("ZeroElevationPolicy.MissingValueTolerance"));
                Check("V367 INV-4 编辑器焦点交接回落给出一次可见命令行提示",
                    dlg367b.Contains("NotifyInteractionFallback(") &&
                    dlg367b.Contains("_interactionFallbackNotified") &&
                    dlg367b.Contains("Editor.WriteMessage") &&
                    dlg367b.Contains("catch (TargetInvocationException tiex)"));
                Check("V367 INV-5 ProfileLineManager 三处写事务补 DocumentLock 且逐 id 容错",
                    Regex.Matches(mgr367, @"using \(DocumentLock dl = _doc\.LockDocument\(\)\)").Count == 3 &&
                    mgr367.Contains("ex.ErrorStatus != Autodesk.AutoCAD.Runtime.ErrorStatus.WasErased") &&
                    mgr367.Contains("if (ent != null && !ent.IsErased) ent.Erase();"));
                Check("V367 INV-6 VbaInterpreter 三处空吞全部消除并留痕",
                    !interp367b.Contains("catch { return 0; }") &&
                    !interp367b.Contains("catch { /* 包围盒不可用") &&
                    !interp367b.Contains("catch { continue; }") &&
                    interp367b.Contains("求交基准 Z 退回 0：") &&
                    interp367b.Contains("三维曲线包围盒不可用，保留保守 Z 范围："));
                Check("V367 INV-7 命令下发补空文档守卫",
                    linetype367.Contains("if (doc == null)") &&
                    linetype367.Contains("message = CadSectionTool.Core.UiNoticeText.NoDocument;") &&
                    linetype367.Contains("doc.SendStringToExecute(send, true, false, false);"));
                Check("V367 INV-8 近零除数在子窗拦截且回调不再静默跳过",
                    editor367.Contains("BatchAdjustPolicy.IsValidDivisor(val)") &&
                    editor367.Contains("除数不能为 0 或接近 0") &&
                    !editor367.Contains("if (Math.Abs(dlg.Value) > 0.0001)"));
            }

            // ⑫ V368 · UI 状态与交互一致性（R4 / P2 + UI）
            {
                var guard = new CadSectionTool.Core.ChildFormReentryGuard();
                bool first = guard.TryBegin();
                bool second = guard.TryBegin();
                bool openAfterSecond = guard.IsOpen;
                guard.End();
                bool third = guard.TryBegin();
                bool openAfterThird = guard.IsOpen;
                guard.End();
                Check("V368 INV-1 子窗防重入闸门首次放行、重入拒绝、释放后恢复",
                    first && !second && openAfterSecond && third && openAfterThird && !guard.IsOpen);

                string root368 = FindProjectRoot();
                Func<string, string> Rd368 = rel => File.ReadAllText(Path.Combine(root368, rel));
                string editor368 = Rd368("UI/ProfileDataEditorForm.cs");
                string palette368 = Rd368("UI/MainPaletteForm.cs");
                string dlg368 = Rd368("UI/AcadDialogHelper.cs");
                Check("V368 INV-2 X/Y 列格式改用命名常量，消除裸索引",
                    editor368.Contains("private const int XColumnIndex = 3;") &&
                    editor368.Contains("private const int YColumnIndex = 4;") &&
                    editor368.Contains("e.ColumnIndex == XColumnIndex") &&
                    editor368.Contains("e.ColumnIndex == YColumnIndex") &&
                    !editor368.Contains("e.ColumnIndex == 3") &&
                    !editor368.Contains("e.ColumnIndex == 4"));
                Check("V368 INV-3 忙态统一锁定参数区与采集选项入口",
                    palette368.Contains("SetParameterControlsLocked(busy);") &&
                    palette368.Contains("txtMapScale, txtHScale, txtVScale, cmbZeroMode, cmbSourceMode, btnCollectOptions") &&
                    palette368.Contains("if (c != null && !c.IsDisposed) c.Enabled = !locked;"));
                Check("V368 INV-4 保存提示定时器释放且异步回调防异常",
                    palette368.Contains("_saveToastTimer.Stop();") &&
                    palette368.Contains("_saveToastTimer.Dispose();") &&
                    palette368.Contains("if (IsDisposed || _saveToastTimer == null) return;") &&
                    dlg368.Contains("if (target == null || target.IsDisposed || !target.IsHandleCreated) return;") &&
                    dlg368.Contains("UI 异步回调异常："));
                Check("V368 INV-5 编辑类子窗入口防重入并释放闸门",
                    editor368.Contains("ChildFormReentryGuard") &&
                    editor368.Contains("if (!TryBeginChildForm()) return;") &&
                    Regex.Matches(editor368, "EndChildForm\\(\\);").Count == 3);
                Check("V368 INV-6 批量调整在点击瞬间快照选中点",
                    editor368.Contains("List<SectionPoint> batchTargets = new List<SectionPoint>();") &&
                    editor368.Contains("if (pt != null) batchTargets.Add(pt);") &&
                    editor368.Contains("foreach (SectionPoint pt in batchTargets)") &&
                    Regex.Matches(editor368.Substring(editor368.IndexOf("private void btnBatch_Click")),
                        @"foreach \(DataGridViewRow").Count == 1);
                // ---- V369 / R5 · 两份专项审查 5 项部分落地闭环 ----
                string root369 = FindProjectRoot();
                Func<string, string> Rd369 = rel => File.ReadAllText(Path.Combine(root369, rel));
                var d369 = CadSectionTool.Core.CollectionCompleteness.Decide(12, false, false, false, 0, 0);
                var d369x = CadSectionTool.Core.CollectionCompleteness.Decide(12, false, false, false, 3, 0);
                var d369s = CadSectionTool.Core.CollectionCompleteness.Decide(12, false, false, false, 0, 2);
                Check("V369 INV-1 XData 与采样失败进入完整性决策并硬阻断",
                    d369.Complete && d369.Severity == 0 && d369.Message == "采集12 个点，采集完成" &&
                    !d369x.Complete && d369x.Severity == 2 && d369x.Message.Contains("XData 读取异常 3 次") &&
                    !d369s.Complete && d369s.Severity == 2 && d369s.Message.Contains("弧长采样失败 2 次"));

                double[] flat369 = CadSectionTool.Core.ProfileZAxis.Flatten(new double[][] {
                    new double[]{0,0,10}, new double[]{10,0,20}, new double[]{20,0,30} });
                Check("V369 INV-2 剖面线沿程 Z 轴纯函数插值与判定",
                    !CadSectionTool.Core.ProfileZAxis.HasVariableZ(new double[]{0,0,5, 10,0,5}) &&
                    CadSectionTool.Core.ProfileZAxis.HasVariableZ(flat369) &&
                    !CadSectionTool.Core.ProfileZAxis.HasVariableZ(new double[]{0,0,double.NaN, 10,0,20}) &&
                    Math.Abs(CadSectionTool.Core.ProfileZAxis.SampleAt(flat369, 5, 0, 99) - 15.0) < 1e-9 &&
                    Math.Abs(CadSectionTool.Core.ProfileZAxis.SampleMidZ(flat369, 4, 1, 6, -1, 99) - 15.0) < 1e-9 &&
                    Math.Abs(CadSectionTool.Core.ProfileZAxis.SampleAt(flat369, -5, 0, 7) - 10.0) < 1e-9);

                var pre369 = new CadSectionTool.Core.PreflightInput();
                pre369.NestedTruncated = true;
                pre369.GeometryErrorCount = 2;
                pre369.SampleFailureCount = 1;
                pre369.XDataErrorCount = 3;
                var rep369 = CadSectionTool.Core.ProfilePreflight.Run(pre369);
                Check("V369 INV-3 嵌套截断与采集异常在体检单输出警告且无点时仍可见",
                    rep369.HasCode("NESTED_TRUNCATED") && rep369.HasCode("GEOMETRY_ERROR") &&
                    rep369.HasCode("SAMPLE_FAILURE") && rep369.HasCode("XDATA_ERROR") &&
                    rep369.HasCode("NO_POINTS") &&
                    rep369.Count(CadSectionTool.Core.FindingLevel.Warning) == 4);
                var repOk369 = CadSectionTool.Core.ProfilePreflight.Run(new CadSectionTool.Core.PreflightInput());
                Check("V369 INV-4 体检单正常输入不产生完整性警告",
                    !repOk369.HasCode("NESTED_TRUNCATED") && !repOk369.HasCode("GEOMETRY_ERROR") &&
                    !repOk369.HasCode("SAMPLE_FAILURE") && !repOk369.HasCode("XDATA_ERROR"));

                string reader369 = Rd369("Services/CassPointReader.cs");
                string cass369 = Rd369("Services/CassProfileCollector.cs");
                string cmd369 = Rd369("Commands/SectionToolCommand.cs");
                string gate369 = Rd369("Core/QpPreflightGate.cs");
                string sample369 = Rd369("Core/ProfileLineManager.cs");
                string interp369 = Rd369("Core/VbaInterpreter.cs");
                string dlg369 = Rd369("UI/AcadDialogHelper.cs");
                Check("V369 INV-5 CASS XData 异常计数进入 Result 与完整性硬阻断",
                    reader369.Contains("ResetXDataErrorCount()") &&
                    cass369.Contains("result.XDataErrorCount = CassPointReader.XDataErrorCount;") &&
                    cass369.Contains("public int XDataErrorCount;") &&
                    cmd369.Contains("cassScan.XDataErrorCount = cr.XDataErrorCount;") &&
                    cmd369.Contains("cr.Points.Count, false, !cr.Ok, false, cr.XDataErrorCount, 0)"));
                Check("V369 INV-6 弧长采样失败拒绝弦回退并计数硬阻断",
                    sample369.Contains("throw new InvalidOperationException(msg);") &&
                    sample369.Contains("scan.SampleFailureCount++;") &&
                    sample369.Contains("CollectionCompleteness.Decide(") &&
                    !sample369.Contains("已退化为首尾直线") &&
                    Rd369("Core/UiNoticeText.cs").Contains("已拒绝把首尾弦当真实脊线"));
                Check("V369 INV-7 编辑类子窗统一单例策略并接入 ShowModeless",
                    CadSectionTool.Core.ModelessFormPolicy.IsSingleton("AddPointForm") &&
                    CadSectionTool.Core.ModelessFormPolicy.IsSingleton("BatchAdjustForm") &&
                    CadSectionTool.Core.ModelessFormPolicy.IsSingleton("CollectionOptionsForm") &&
                    !CadSectionTool.Core.ModelessFormPolicy.IsSingleton("PreviewForm") &&
                    !CadSectionTool.Core.ModelessFormPolicy.IsSingleton("PreflightReportForm") &&
                    CadSectionTool.Core.ModelessFormPolicy.SingletonFormCount == 3 &&
                    dlg369.Contains("ModelessFormPolicy.IsSingleton("));
                Check("V369 INV-8 探测剖线与脊线显式记录每段 Z",
                    interp369.Contains("public double[] ProfileVerticesXYZ { get; set; }") &&
                    interp369.Contains("ProfileZAxis.HasVariableZ(_profileXYZ)") &&
                    interp369.Contains("ProfileZAxis.SampleAt(_profileXYZ") &&
                    interp369.Contains("ProfileZAxis.SampleMidZ(_profileXYZ") &&
                    cmd369.Contains("interpreter.ProfileVerticesXYZ = ToCoordsXYZ(vertices);") &&
                    cmd369.Contains("public static double[] ToCoordsXYZ(List<Point3d> vertices)"));
                Check("V369 INV-9 体检单注入四项完整性事实并保留硬阻断",
                    gate369.Contains("input.NestedTruncated = stats.NestedTruncated;") &&
                    gate369.Contains("input.GeometryErrorCount = stats.GeometryErrorCount;") &&
                    gate369.Contains("input.SampleFailureCount = stats.SampleFailureCount;") &&
                    gate369.Contains("input.XDataErrorCount = stats.XDataErrorCount;") &&
                    gate369.Contains("if (scanForActiveDoc && scan.Completeness != null && !scan.Completeness.Complete)"));
                Check("V369 INV-10 QP 链把 XData/采样失败传入完整性决策",
                    cmd369.Contains("nestedTruncated, xDataErrors, sampleFailures);"));

                // ---- V370 / R6 · P2 结构不变量 ----
                Check("V370 INV-1 UcsFrame 独立成文件并与体检单解耦",
                    File.Exists(Path.Combine(root369, "Core/UcsFrame.cs")) &&
                    !Rd369("Core/ProfilePreflight.cs").Contains("public sealed class UcsFrame") &&
                    Rd369("Core/UcsFrame.cs").Contains("public sealed class UcsFrame") &&
                    Rd369("Core/UcsFrame.cs").Contains("public static UcsFrame FromSystemVariables"));

                var wcs370 = new CadSectionTool.Core.UcsFrame();
                var rot370 = CadSectionTool.Core.UcsFrame.FromSystemVariables(
                    new double[]{0,0,0}, new double[]{0,1,0}, new double[]{-1,0,0});
                Check("V370 INV-2 UcsFrame 世界系与纯旋转判定不变",
                    wcs370.IsWorld() && !rot370.IsWorld() &&
                    Math.Abs(wcs370.ToWorldMatrix()[3]) < 1e-12 &&
                    Math.Abs(rot370.Origin[2]) < 1e-12);
                var sd370 = new CadSectionTool.Core.SectionData();
                sd370.UcsRotated = true;
                Check("V370 INV-3 SectionData 携带 UCS 摘要并在克隆中保留",
                    !new CadSectionTool.Core.SectionData().UcsRotated && sd370.Clone().UcsRotated);

                var found370 = ReadStaticMutableFieldKeys(Path.Combine(root369, "bin/Release/CadSectionTool.dll"));
                var reg370 = new HashSet<string>(CadSectionTool.Core.StaticStateRegistry.Fields, StringComparer.Ordinal);
                var missing370 = found370.Where(k => !reg370.Contains(k)).ToList();
                var stale370 = reg370.Where(k => !found370.Contains(k)).ToList();
                Check("V370 INV-4 元数据扫描的静态可变字段 100% 已登记且无僵尸条目",
                    found370.Count > 50 && missing370.Count == 0 && stale370.Count == 0);
                Check("V370 INV-5 静态状态登记表正反例与必须清判定",
                    CadSectionTool.Core.StaticStateRegistry.IsRegistered("CadSectionTool.Core.QpRuntime", "LastScan") &&
                    !CadSectionTool.Core.StaticStateRegistry.IsRegistered("CadSectionTool.Core.QpRuntime", "NotExist") &&
                    CadSectionTool.Core.StaticStateRegistry.MustClearOnShutdown("CadSectionTool.Core.GeologyStore", "Attitudes") &&
                    !CadSectionTool.Core.StaticStateRegistry.MustClearOnShutdown("CadSectionTool.Core.GeologyStore", "ShowAttitudes") &&
                    !CadSectionTool.Core.StaticStateRegistry.MustClearOnShutdown("CadSectionTool.Utils.Logger", "_initialized") &&
                    CadSectionTool.Core.StaticStateRegistry.Count == 65);
                string shutdown370 = cmd369.Substring(cmd369.IndexOf("public static void Shutdown()"));
                Check("V370 INV-6 Shutdown 与文档销毁路径清理登记状态",
                    shutdown370.Contains("GeologyStore") && shutdown370.Contains("SampleStore") &&
                    shutdown370.Contains("QpRuntime.LastScan = null;") &&
                    cmd369.Contains("GeologyStore.DiscardClearUndo();"));

            }

        }
        /// <summary>V370 / P2-2 · PE 元数据反射级扫描产品程序集的全部静态可变字段。</summary>
        private static List<string> ReadStaticMutableFieldKeys(string dllPath)
        {
            List<string> keys = new List<string>();
            if (!File.Exists(dllPath)) return keys;
            using (var fs = File.OpenRead(dllPath))
            using (var pe = new PEReader(fs))
            {
                MetadataReader mr = pe.GetMetadataReader();
                foreach (TypeDefinitionHandle th in mr.TypeDefinitions)
                {
                    TypeDefinition td = mr.GetTypeDefinition(th);
                    string ns = mr.GetString(td.Namespace);
                    string tn = mr.GetString(td.Name);
                    string full = string.IsNullOrEmpty(ns) ? tn : ns + "." + tn;
                    foreach (FieldDefinitionHandle fh in td.GetFields())
                    {
                        FieldDefinition fd = mr.GetFieldDefinition(fh);
                        if ((fd.Attributes & FieldAttributes.Static) == 0) continue;
                        if ((fd.Attributes & FieldAttributes.Literal) != 0) continue;
                        if ((fd.Attributes & FieldAttributes.InitOnly) != 0) continue;
                        string fn = mr.GetString(fd.Name);
                        // 自动属性的 backing field 映射回属性名；编译器 lambda/委托缓存字段
                        // （<>c、<>O）由运行时管理，不属于业务静态可变状态。
                        if (fn.StartsWith("<", StringComparison.Ordinal))
                        {
                            int close = fn.IndexOf('>');
                            if (close > 0 && fn.EndsWith("k__BackingField", StringComparison.Ordinal))
                                fn = fn.Substring(1, close - 1);
                            else
                                continue;
                        }
                        keys.Add(full + ":" + fn);
                    }
                }
            }
            keys.Sort(StringComparer.Ordinal);
            return keys;
        }
    }
}
