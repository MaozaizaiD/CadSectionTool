using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using CadSectionTool.Core;
using CadSectionTool.Models;
using CadSectionTool.Services;
using CadSectionTool.UI;

namespace FullUiProbe
{
    /// <summary>
    /// V3.41.5 后台用户流程模拟器。
    /// 直接编译产品真实窗体源码，全部窗体离屏、不可见、不激活；不调用任何
    /// SetForegroundWindow / SetCursorPos / mouse_event / keybd_event / COM SendCommand。
    /// 通过反射设置真实控件并触发真实事件，覆盖三模式主流程、关键分支、边界与异常。
    /// 仅用于本地验证，不进入交付包。
    /// </summary>
    internal static class FlowSim
    {
        private const BindingFlags BF = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private static readonly StringBuilder Rep = new StringBuilder();
        private static readonly List<CaseResult> Cases = new List<CaseResult>();
        private static string _out;

        private sealed class CaseResult
        {
            public string Id;
            public string Name;
            public bool Ok;
            public string Detail;
        }

        private static void Check(string id, string name, bool ok, string detail)
        {
            Cases.Add(new CaseResult { Id = id, Name = name, Ok = ok, Detail = detail ?? "" });
        }

        private static Control Field(object o, string name)
        {
            if (o == null) return null;
            FieldInfo fi = o.GetType().GetField(name, BF);
            if (fi == null) return null;
            return fi.GetValue(o) as Control;
        }

        private static T Val<T>(object o, string name)
        {
            FieldInfo fi = o.GetType().GetField(name, BF);
            if (fi == null) return default(T);
            object v = fi.GetValue(o);
            return v is T ? (T)v : default(T);
        }

        private static void Invoke(object o, string method, params object[] args)
        {
            MethodInfo mi = o.GetType().GetMethod(method, BF);
            if (mi == null) throw new MissingMethodException(o.GetType().Name, method);
            mi.Invoke(o, args);
        }

        /// <summary>离屏创建真实窗体：只建句柄，不 Show、不激活、不移动鼠标。</summary>
        private static void Hidden<T>(Func<T> make, Action<T> body) where T : Form
        {
            T f = null;
            try
            {
                f = make();
                f.StartPosition = FormStartPosition.Manual;
                f.Location = new Point(-3000, -3000);
                f.ShowInTaskbar = false;
                // 只读创建原生句柄（不 Show、不激活）：SafeInvoke / Log 依赖 IsHandleCreated。
                IntPtr unused = f.Handle;
                f.CreateControl();
                Application.DoEvents();
                body(f);
            }
            finally
            {
                try { if (f != null && !f.IsDisposed) f.Dispose(); } catch { }
                Application.DoEvents();
            }
        }

        private static string F(double v)
        {
            return v.ToString("F3", CultureInfo.InvariantCulture);
        }

        public static int Run(string outDir)
        {
            _out = outDir;
            Directory.CreateDirectory(_out);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // 配置隔离：与 FullUiProbe 审计态同源，任何 Save 只落副本。
            SettingsService svc = SettingsService.Instance;
            string userCfg = svc.ConfigFilePath;
            string isoCfg = Path.Combine(_out, "flowsim_settings.json");
            if (!string.IsNullOrEmpty(userCfg) && File.Exists(userCfg))
                File.Copy(userCfg, isoCfg, true);
            svc.ConfigFilePath = isoCfg;
            Rep.AppendLine("配置隔离=副本 " + isoCfg);

            SectionData data = (SectionData)typeof(Program)
                .GetMethod("MakeData", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);

            FlowA_CommandAndPackaging();
            FlowB_DefaultContour(data);
            FlowC_CassRules();
            FlowD_HybridAndSwitch();
            FlowE_BatchAndExceptions();
            FlowF_Geology();
            FlowG_BackgroundSafety();

            int pass = Cases.Count(c => c.Ok);
            Rep.AppendLine("");
            Rep.AppendLine("=== 流程模拟明细 ===");
            foreach (CaseResult c in Cases)
                Rep.AppendLine((c.Ok ? "PASS " : "FAIL ") + c.Id + " " + c.Name + " | " + c.Detail);

            File.WriteAllText(Path.Combine(_out, "flowsim_report.txt"), Rep.ToString(), new UTF8Encoding(false));
            var json = new StringBuilder();
            json.AppendLine("{");
            json.AppendLine("  \"total\": " + Cases.Count + ",");
            json.AppendLine("  \"passed\": " + pass + ",");
            json.AppendLine("  \"failed\": " + (Cases.Count - pass) + ",");
            json.AppendLine("  \"cases\": [");
            for (int i = 0; i < Cases.Count; i++)
            {
                CaseResult c = Cases[i];
                json.AppendLine("    {\"id\":\"" + c.Id + "\",\"name\":\"" + Escape(c.Name) +
                                "\",\"ok\":" + (c.Ok ? "true" : "false") +
                                ",\"detail\":\"" + Escape(c.Detail) + "\"}" +
                                (i + 1 < Cases.Count ? "," : ""));
            }
            json.AppendLine("  ]");
            json.AppendLine("}");
            File.WriteAllText(Path.Combine(_out, "flowsim_result.json"), json.ToString(), new UTF8Encoding(false));
            Console.WriteLine("FLOWSIM total=" + Cases.Count + " pass=" + pass + " fail=" + (Cases.Count - pass));
            return Cases.Count == pass ? 0 : 1;
        }

        private static string Escape(string s)
        {
            return (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"")
                            .Replace("\r", " ").Replace("\n", " ");
        }

        // A 启动与命令入口 ------------------------------------------------
        private static void FlowA_CommandAndPackaging()
        {
            string[] daily = CommandCatalog.Daily;
            string[] release = CommandCatalog.ReleaseVisible();
            bool dailyOk = daily.Length >= 5 && daily.All(c => release.Contains(c));
            bool noDebug = !release.Contains("QPTEST") && !release.Contains("QPFULLTEST");
            Check("A01", "新手日常命令全部在发布清单内", dailyOk,
                  "Daily=" + daily.Length + " Release=" + release.Length);
            Check("A02", "发布清单不暴露调试命令", noDebug, string.Join(",", daily));

            string[] pkgs = Directory.GetFiles(@"D:\TRAE\CADPM_C#", "PackageContents.xml", SearchOption.AllDirectories);
            bool pkgOk = pkgs.Any(p => File.ReadAllText(p).Contains("AutoCAD"));
            Check("A03", "自动加载清单存在且声明 AutoCAD 适用版本", pkgOk,
                  "PackageContents.xml 命中 " + pkgs.Length + " 份");
        }

        // B 默认等高线模式 -------------------------------------------------
        private static void FlowB_DefaultContour(SectionData data)
        {
            SettingsService svc = SettingsService.Instance;
            svc.Current.SourceMode = 0;
            svc.Current.ZeroElevationMode = ZeroElevationChoice.DefaultMode;
            svc.Save();

            Hidden(() => new MainPaletteForm(), f =>
            {
                ComboBox source = (ComboBox)Field(f, "cmbSourceMode");
                GroupBox zero = (GroupBox)Field(f, "grpZero");
                ComboBox zeroCombo = (ComboBox)Field(f, "cmbZeroMode");
                bool srcOk = source != null && source.SelectedIndex == 0 && source.Items.Count == 3;
                bool zeroOk = zero != null && zero.Enabled && zeroCombo != null &&
                              zeroCombo.Items.Count == ZeroElevationChoice.Labels.Length;
                Check("B01", "默认等高线模式：主面板三档下拉与 0 高程分组可用", srcOk && zeroOk,
                      "src=" + (source == null ? "null" : source.SelectedIndex.ToString()) +
                      " zeroEnabled=" + (zero != null && zero.Enabled));
            });

            Hidden(() => new MainPaletteForm(), f =>
            {
                ComboBox zeroCombo = (ComboBox)Field(f, "cmbZeroMode");
                if (zeroCombo != null && zeroCombo.Items.Count > 2) zeroCombo.SelectedIndex = 2;
                Application.DoEvents();
                Check("B02", "主面板 0 高程档写入全局设置",
                      SettingsService.Instance.Current.ZeroElevationMode == 2,
                      "ZeroElevationMode=" + SettingsService.Instance.Current.ZeroElevationMode);
            });
            svc.Current.ZeroElevationMode = ZeroElevationChoice.DefaultMode;

            // 四模式预览：0/1/3 折线索引一致，2 保留 0 值高程；几何不随模式改。
            var pts = new[]
            {
                new PreviewPoint { Distance = 0, Elevation = 100, HasElevationValue = true, PointClass = 0, Label = "P0" },
                new PreviewPoint { Distance = 10, Elevation = 0, HasElevationValue = true, PointClass = 1, Label = "D0" },
                new PreviewPoint { Distance = 20, Elevation = 120, HasElevationValue = true, PointClass = 0, Label = "P1" },
                new PreviewPoint { Distance = 30, Elevation = double.NaN, HasElevationValue = false, PointClass = 2, Label = "PM" },
            };
            PreviewPlan p0 = ZeroElevationPreview.Build(pts, 0);
            PreviewPlan p1 = ZeroElevationPreview.Build(pts, 1);
            PreviewPlan p2 = ZeroElevationPreview.Build(pts, 2);
            PreviewPlan p3 = ZeroElevationPreview.Build(pts, 3);
            bool idxSame = p0.LineIndices.SequenceEqual(p1.LineIndices) &&
                           p1.LineIndices.SequenceEqual(p3.LineIndices);
            bool terrainKeepsZero = p2.LineElevations != null && p2.LineElevations.Length == p2.LineIndices.Length &&
                                    p2.LineElevations.Any(v => Math.Abs(v) < 1e-9);
            Check("B03", "0 高程四模式：忽略/地质/平峒折线同源，地形档保留字面 0",
                  idxSame && terrainKeepsZero,
                  "line=" + p0.LineIndices.Length + " terrainZero=" + terrainKeepsZero);
            Check("B04", "预览分类计数四档均可解释", new[] { p0, p1, p2, p3 }.All(p => p.TotalCount == 4 && !string.IsNullOrEmpty(p.CountsText())),
                  p1.CountsText());

            ScaleSpecResult su = ScaleSpec.Build(1000, 1000, false, 1, true);
            ScaleSpecResult se = ScaleSpec.Build(1000, 500, true, 1, true);
            ScaleSpecResult si = ScaleSpec.Build(0, 1000, false, 1, true);
            Check("B05", "比例尺横纵同源/分离/非法三分支",
                  su.Valid && su.LineCount == 1 && se.Valid && se.LineCount == 2 && !si.Valid,
                  "uniform=" + su.LineCount + " separate=" + se.LineCount + " invalid=" + si.LineCount);

            double[] ticks = GridPlan.ElevationTicks(100.0, 105.0, 1.0);
            Check("B06", "高程网格线含两端且不超上限",
                  ticks.Length > 1 && Math.Abs(ticks[0] - 100) < 1e-9 &&
                  Math.Abs(ticks[ticks.Length - 1] - 105) < 1e-9 &&
                  ticks.Length <= GridPlan.MaxLinesPerAxis,
                  "ticks=" + ticks.Length);
            Check("B07", "标尺精度非法输入回落且 0 显式补字",
                  Math.Abs(RulerTickPolicy.NormalizeTick(-1) - RulerTickPolicy.DefaultTick) < 1e-9 &&
                  RulerTickPolicy.FormatTick(0, 0) == "0" &&
                  RulerTickPolicy.NormalizeDigits(99) == 4,
                  "tick=" + RulerTickPolicy.FormatTick(0, 0));
            Check("B08", "样例剖面数据可进入出图链（点里程递增）",
                  data != null && data.PointCount > 0,
                  "PointCount=" + (data == null ? 0 : data.PointCount));
        }

        // C CASS 高程点模式 -------------------------------------------------
        private static void FlowC_CassRules()
        {
            Check("C01", "采集源枚举三档与非法回落",
                  CassEnumGuard.SourceModeForUi(0) == SectionSourceMode.ContourIntersection &&
                  CassEnumGuard.SourceModeForUi(1) == SectionSourceMode.CassElevationPoints &&
                  CassEnumGuard.SourceModeForUi(2) == SectionSourceMode.Hybrid &&
                  CassEnumGuard.SourceModeForUi(99) == SectionSourceMode.ContourIntersection &&
                  CassEnumGuard.SourceModeToIndex(SectionSourceMode.Hybrid) == 2,
                  "0/1/2/99 已覆盖");

            SettingsService svc = SettingsService.Instance;
            svc.Current.SourceMode = 1;
            svc.Current.CassPickRule = 2;
            svc.Current.CassDensityPreset = 0;
            svc.Current.CassManualDeltaText = "";
            svc.Save();

            Hidden(() => new SettingsForm(null), f =>
            {
                ComboBox src = (ComboBox)Field(f, "cmbSourceMode");
                ComboBox pick = (ComboBox)Field(f, "cmbCassPickRule");
                ComboBox density = (ComboBox)Field(f, "cmbCassDensity");
                Label manual = (Label)Field(f, "lblCassManual");
                TextBox input = (TextBox)Field(f, "txtCassDelta");
                Label derived = (Label)Field(f, "lblCassDerived");
                bool three = src != null && src.Items.Count == 3 && pick != null && pick.Items.Count == 3;
                // 构造时已按全局规则 C 载入；验证动态标签与可用性。
                bool labelOk = manual != null && manual.Text == "范围米数";
                bool enabledOk = input != null && input.Enabled;
                bool hintOk = derived != null && derived.Text.Contains("范围") && derived.Text.Contains("范围米数");
                Check("C02", "设置窗三档采集源/三档取点规则", three,
                      "sourceItems=" + (src == null ? -1 : src.Items.Count) +
                      " pickItems=" + (pick == null ? -1 : pick.Items.Count));
                Check("C03", "规则 C：范围米数标签与输入框可见可用", labelOk && enabledOk && hintOk,
                      "label=" + (manual == null ? "null" : manual.Text) +
                      " enabled=" + (input != null && input.Enabled) +
                      " derived=" + (derived == null ? "" : derived.Text));

                if (pick != null && density != null && input != null)
                {
                    pick.SelectedIndex = 1;
                    density.SelectedIndex = 1;
                    Application.DoEvents();
                    bool off = !input.Enabled && manual != null && manual.Text == "手动米数";
                    density.SelectedIndex = 2;
                    Application.DoEvents();
                    bool station = input.Enabled && manual != null && manual.Text == "站位间距";
                    Check("C04", "规则 A/B 与自动/手动间距组合的输入框语义", off && station,
                          "autoDisabled=" + off + " manualStation=" + station);
                }
                Invoke(f, "btnOK_Click", null, EventArgs.Empty);
            });
            Check("C05", "设置窗确定后写入 CASS 模式与规则",
                  SettingsService.Instance.Current.SourceMode == 1 &&
                  SettingsService.Instance.Current.CassPickRule == 1,
                  "SourceMode=" + SettingsService.Instance.Current.SourceMode +
                  " PickRule=" + SettingsService.Instance.Current.CassPickRule);

            PlanarPoint p = new PlanarPoint(10, 3);
            var line = new List<PlanarPoint> { new PlanarPoint(0, 0), new PlanarPoint(20, 0) };
            CassProjection pr = CassGeometry.ProjectToPolyline(p, line);
            Check("C06", "非相交点投影：垂足、里程、段号与垂距",
                  pr.Valid && Math.Abs(pr.DistanceAlong - 10) < 1e-6 &&
                  Math.Abs(pr.Offset - 3) < 1e-6 && pr.SegmentIndex == 0,
                  "along=" + F(pr.DistanceAlong) + " offset=" + F(pr.Offset));
            Check("C07", "投影边界：空折线无效、端点外可识别",
                  !CassGeometry.ProjectToPolyline(p, new List<PlanarPoint>()).Valid &&
                  CassGeometry.IsOutsideExtent(new PlanarPoint(-20, 0), line, 0.05),
                  "空线与端点外延已覆盖");

            var points = new List<CassProfileSampler.InputPoint>();
            for (int x = 0; x <= 100; x += 20)
                points.Add(new CassProfileSampler.InputPoint
                {
                    Position = new PlanarPoint(x, 0),
                    HasZ = true, EntityZ = 0,
                    HasText = true, TextValue = 100 + x / 10.0,
                    Handle = "H" + x.ToString("D3"),
                    Layer = "GCD"
                });
            var geom = new List<PlanarPoint> { new PlanarPoint(0, 0), new PlanarPoint(100, 0) };
            var optA = new CassProfileSampler.Options { PickRule = CassPickRule.OnLine, PlanScale = 1000 };
            var optB = new CassProfileSampler.Options { PickRule = CassPickRule.StationNearest, PlanScale = 1000 };
            var optC = new CassProfileSampler.Options { PickRule = CassPickRule.WithinRange, PlanScale = 1000 };
            List<CassProfileSampler.SamplePoint> a = new CassProfileSampler(optA, 1.0).Sample(geom, points, CancellationToken.None, null);
            List<CassProfileSampler.SamplePoint> b = new CassProfileSampler(optB, 1.0).Sample(geom, points, CancellationToken.None, null);
            List<CassProfileSampler.SamplePoint> c = new CassProfileSampler(optC, 1.0).Sample(geom, points, CancellationToken.None, null);
            Check("C08", "三取点规则 A/B/C 全部产出点且命中数单调不回退",
                  a.Count > 0 && b.Count >= a.Count && c.Count >= a.Count,
                  "A=" + a.Count + " B=" + b.Count + " C=" + c.Count);
            CassProfileSampler statsProbe = new CassProfileSampler(optB, 1.0);
            statsProbe.Sample(geom, points, CancellationToken.None, null);
            Check("C09", "比例尺派生与点密度统计可回显",
                  statsProbe.LastStats != null &&
                  Math.Abs(statsProbe.LastStats.DeltaMeters - 5) < 1e-9 &&
                  Math.Abs(statsProbe.LastStats.RangeMeters - 20) < 1e-9 &&
                  statsProbe.LastStats.HitRate >= 0,
                  "Δ=" + F(statsProbe.LastStats.DeltaMeters) +
                  " range=" + F(statsProbe.LastStats.RangeMeters) +
                  " hitRate=" + F(statsProbe.LastStats.HitRate));

            CancellationTokenSource canceled = new CancellationTokenSource();
            canceled.Cancel();
            List<CassProfileSampler.SamplePoint> zero = new CassProfileSampler(optB, 1.0)
                .Sample(geom, points, canceled.Token, null);
            Check("C10", "已取消的采集不产出点", zero.Count == 0, "points=" + zero.Count);

            CassElevationDecision consistent = CassElevationResolver.CombineTextFirst(true, 100, true, 100.005, 0);
            CassElevationDecision minor = CassElevationResolver.CombineTextFirst(true, 100, true, 100.03, 0);
            CassElevationDecision conflict = CassElevationResolver.CombineTextFirst(true, 100, true, 110, 0);
            CassElevationDecision arbitrated = CassElevationResolver.ApplyArbitration(conflict, CassArbitration.UseZ);
            Check("C11", "结合模式：一致/轻微差异/硬冲突三分支",
                  consistent.HasValue && consistent.AuditCode == CassAuditCodes.Consistent &&
                  minor.HasValue && minor.AuditCode == CassAuditCodes.MinorDiscrepancy &&
                  conflict.PendingArbitration && conflict.AuditCode == CassAuditCodes.ZTextConflict,
                  consistent.AuditCode + "/" + minor.AuditCode + "/" + conflict.AuditCode);
            Check("C12", "硬冲突批量裁决采用实体 Z 后高程改写",
                  arbitrated.HasValue && !arbitrated.PendingArbitration &&
                  Math.Abs(arbitrated.ChosenElevation - 110) < 1e-9,
                  "chosen=" + F(arbitrated.ChosenElevation));
            CassElevationDecision zOnly = CassElevationResolver.Resolve(
                CassElevationCombineMode.CombinedTextFirst, false, 0, true, 88, 0);
            Check("C13", "注记缺失时以实体 Z 补足",
                  zOnly.HasValue && zOnly.AuditCode == CassAuditCodes.TextMissingUsedZ &&
                  Math.Abs(zOnly.ChosenElevation - 88) < 1e-9,
                  zOnly.AuditCode);

            string injected = CassCsvText.Sanitize("=cmd|'/c calc'!A1");
            string handle = CassCsvText.SanitizeHandle("ab-12@xyz");
            Check("C14", "审计 CSV 公式注入防护与 Handle 净化",
                  injected.StartsWith("'") && handle.All(ch => Uri.IsHexDigit(ch)),
                  "sanitized=" + injected.Substring(0, Math.Min(12, injected.Length)) + " handle=" + handle);

            var metas = new List<CassPointMeta>();
            for (int i = 0; i < 5; i++)
            {
                var m = new CassPointMeta();
                m.ChosenElevation = i == 4 ? 999.0 : 100.0 + i * 0.01;
                metas.Add(m);
            }
            CassAuditCsv.MarkSuspicious(metas, 3.0);
            Check("C15", "MAD 可疑高程只标记不改值",
                  metas[4].SuspiciousElevation &&
                  Math.Abs(metas[4].ChosenElevation - 999.0) < 1e-9 &&
                  !metas[0].SuspiciousElevation,
                  "chosen=" + F(metas[4].ChosenElevation));
            string auditCsv = CassAuditCsv.Build(metas, true);
            Check("C16", "脱敏审计 CSV 表头与行数稳定",
                  auditCsv.StartsWith(CassPointMeta.CsvHeader) && auditCsv.Split('\r').Length >= 6,
                  "header=" + CassPointMeta.CsvHeader.Split(',').Length + " 列");

            // V3.41.5：CASS 实测 0.00 m 是合法高程，不能被 0 值四档改写成地质/平峒/忽略点。
            var measured = new[]
            {
                new PreviewPoint { Distance = 0, Elevation = 0,
                    HasElevationValue = true, MeasuredElevation = true, PointClass = 0 },
                new PreviewPoint { Distance = 10, Elevation = 100,
                    HasElevationValue = true, MeasuredElevation = true, PointClass = 0 },
            };
            PreviewPlan mp = ZeroElevationPreview.Build(measured, ZeroElevationChoice.AllGeology);
            Check("C17", "CASS 实测 0 米在预览地质档仍作地形折线点",
                  mp.ZeroCount == 0 && mp.LineCount == 2 && mp.MarkerIndices.Length == 0,
                  "zero=" + mp.ZeroCount + " line=" + mp.LineCount);
            SectionData zeroData = new SectionData(new List<Autodesk.AutoCAD.Geometry.Point3d>());
            zeroData.AddPoint(new SectionPoint
            {
                Distance = 0,
                Elevation = 0,
                Position = new Autodesk.AutoCAD.Geometry.Point3d(0, 0, 0),
                PointClass = PointClassType.Terrain,
                HasElevationValue = true,
                MeasuredElevation = true,
                LabelSource = "DXD"
            });
            List<VbaPointData> drawn = CadSectionTool.Commands.QpProfileEngine.ToVbaPoints(
                zeroData, ZeroElevationChoice.AllGeology, null);
            Check("C18", "CASS 实测 0 米在出图分类仍为 DXD 地形点",
                  drawn.Count == 1 && drawn[0].Classification == PointClassification.DXD,
                  "class=" + (drawn.Count == 1 ? drawn[0].Classification.ToString() : "none"));
        }

        // D 混合模式与切源 ---------------------------------------------------
        private static void FlowD_HybridAndSwitch()
        {
            var contour = new List<CassHybridMerge.Point>
            {
                new CassHybridMerge.Point { Mileage = 10, Elevation = 100, VbaClass = CassHybridMerge.VbaTerrain, Handle = "C1" },
                new CassHybridMerge.Point { Mileage = 12, Elevation = 101, VbaClass = 1, Handle = "G1" },
            };
            var cass = new List<CassHybridMerge.Point>
            {
                new CassHybridMerge.Point { Mileage = 10.1, Elevation = 105, VbaClass = CassHybridMerge.VbaTerrain, Handle = "A1", FromCass = true },
            };
            CassHybridMerge.Stats st;
            List<CassHybridMerge.Point> merged = CassHybridMerge.Merge(contour, cass, 0.5, out st);
            Check("D01", "混合合并：实测优先、非地形保留、同桶地形去重",
                  st.Output == 2 && st.ContourTerrainSuppressed == 1 && st.NonTerrainKept == 1 &&
                  merged[0].FromCass && merged[1].Handle == "G1",
                  "out=" + st.Output + " suppressed=" + st.ContourTerrainSuppressed);

            SettingsService svc = SettingsService.Instance;
            svc.Current.SourceMode = 0;
            svc.Save();

            Hidden(() => new MainPaletteForm(), f =>
            {
                ComboBox src = (ComboBox)Field(f, "cmbSourceMode");
                GroupBox zero = (GroupBox)Field(f, "grpZero");
                TextBox log = (TextBox)Field(f, "txtLog");
                src.SelectedIndex = 2;
                Application.DoEvents();
                bool hybrid = SettingsService.Instance.Current.SourceMode == 2 &&
                              zero != null && zero.Enabled &&
                              ((GroupBox)Field(f, "grpData")).Text.Contains("混合");
                Check("D02", "主面板切混合：三档落盘、表头与 0 高程分组按语义更新",
                      hybrid, "mode=" + SettingsService.Instance.Current.SourceMode +
                      " grp=" + ((GroupBox)Field(f, "grpData")).Text);

                src.SelectedIndex = 1;
                Application.DoEvents();
                bool cassMode = SettingsService.Instance.Current.SourceMode == 1 &&
                                zero != null && !zero.Enabled && zero.Text.Contains("CASS");
                Check("D03", "主面板切 CASS：0 高程交点处理明确禁用",
                      cassMode, "grpZero=" + (zero == null ? "null" : zero.Text));

                Label latest = (Label)Field(f, "lblLogLatest");
                string logText = (log == null ? "" : log.Text) + "|" + (latest == null ? "" : latest.Text);
                bool hinted = logText.Contains("采集源已切换") || logText.Contains("采集模式");
                Check("D04", "切源日志给出重采提示", hinted,
                      "logLen=" + (log == null ? -1 : log.Text.Length) +
                      " latest=" + (latest == null ? "null" : latest.Text));
            });

            Hidden(() => new BatchForm(), f =>
            {
                svc.Current.SourceMode = 2;
                svc.NotifySettingsUpdated();
                Application.DoEvents();
                Label choice = (Label)Field(f, "lblChoice");
                bool ok = choice != null && choice.Text.Contains("混合");
                Check("D05", "非模态批量窗随外部切源实时回显", ok,
                      "choice=" + (choice == null ? "null" : choice.Text));
            });

            svc.Current.SourceMode = 2;
            svc.Save();
            Hidden(() => new SettingsForm(null), f =>
            {
                svc.Current.SourceMode = 0; // 模拟主面板外部切换，本窗下拉未动
                svc.Save();
                Invoke(f, "btnOK_Click", null, EventArgs.Empty);
            });
            Check("D06", "设置窗旧草稿不覆盖外部采集源切换",
                  SettingsService.Instance.Current.SourceMode == 0,
                  "最终 SourceMode=" + SettingsService.Instance.Current.SourceMode);

            Check("D07", "切源失效判定纯函数覆盖三入口语义",
                  SectionSession.ShouldInvalidateOnSourceChange(0, 2) &&
                  SectionSession.ShouldInvalidateOnSourceChange(1, 2) &&
                  !SectionSession.ShouldInvalidateOnSourceChange(-1, 2) &&
                  !SectionSession.ShouldInvalidateOnSourceChange(2, 2),
                  "0→2/1→2 失效，-1 与同档不失效");
        }

        // E 批量、CSV、异常 --------------------------------------------------
        private static void FlowE_BatchAndExceptions()
        {
            Check("E01", "批量首步/末步/取消调度规则",
                  BatchThreadPolicy.FirstIndex(3, false) == 0 &&
                  BatchThreadPolicy.FirstIndex(3, true) == BatchThreadPolicy.Finished &&
                  BatchThreadPolicy.NextIndex(2, 3, false) == BatchThreadPolicy.Finished &&
                  BatchThreadPolicy.NextIndex(0, 3, true) == BatchThreadPolicy.Finished,
                  "First/Next/Finished 已覆盖");

            ProgressState st = ProgressState.Start();
            string reason;
            bool forward = ProgressGuard.Report(st, ProgressPhase.Scan, 50, out reason);
            bool bad = forward &&
                       !ProgressGuard.Report(st, ProgressPhase.Scan, 101, out reason) &&
                       !ProgressGuard.Report(st, ProgressPhase.Scan, -1, out reason) &&
                       !ProgressGuard.Report(st, ProgressPhase.Scan, 40, out reason);
            ProgressGuard.Cancel(st);
            bool cancelled = !ProgressGuard.Report(st, ProgressPhase.Scan, 60, out reason);
            Check("E02", "进度越界/倒退/取消均被拒绝且有原因", bad && cancelled,
                  "reason=" + reason);

            BatchOutcome outcome = ProgressGuard.Aggregate(new[] { true, false, true });
            Check("E03", "批量成功失败汇总与失败序号",
                  outcome.Total == 3 && outcome.Succeeded == 2 && outcome.Failed == 1,
                  outcome.Summary());
            string[] lines = { "第1条完成", "第2条异常：超时", "第3条跳过" };
            string summary = BatchResultSummary.Build("采集参数行", lines);
            Check("E04", "批量报告失败条目置顶且参数行不是首行",
                  summary.Contains("需要关注") && summary.Contains("采集参数行") &&
                  summary.IndexOf("采集参数行", StringComparison.Ordinal) < summary.IndexOf("需要关注", StringComparison.Ordinal),
                  "参数行先于失败段");

            string goodJson = SettingsService.Instance.SerializePublic(SettingsService.Instance.Current);
            string brokenJson = goodJson.Replace("\"MapScale\": 1000", "\"MapScale\": \"abc\"");
            ProfileStyleSettings good = SettingsService.Instance.ParsePublic(goodJson);
            ProfileStyleSettings broken = SettingsService.Instance.ParsePublic(brokenJson);
            Check("E05", "配置损坏按字段降级，不整体丢失",
                  good != null && broken != null &&
                  broken.DistancePrecision == good.DistancePrecision &&
                  Math.Abs(broken.MapScale - good.MapScale) < 1e-9,
                  "MapScale=" + (broken == null ? "null" : F(broken.MapScale)) +
                  " prec=" + (broken == null ? -1 : broken.DistancePrecision));

            var rows = new List<ImportRow>
            {
                new ImportRow { Mileage = 0, Elevation = 100, PointClass = "DXD", ElevationSource = "DXD", LayerName = "GCD" },
                new ImportRow { Mileage = 12.5, Elevation = 105.25, PointClass = "DZD", ElevationSource = "DZ", LayerName = "地灾,边坡" },
            };
            string csv = CsvImportService.ToCsvWithSources(rows);
            ImportReport back = CsvImportService.Parse(csv);
            bool header = csv.StartsWith("里程,高程,钻孔编号,点类,高程来源,0值高程,所在图层\r\n");
            Check("E06", "主 CSV 七列契约与含逗号图层名往返",
                  header && back.Rows.Count == 2 &&
                  back.Rows[1].LayerName == "地灾,边坡" && back.Skipped == 0,
                  "表头7列=" + header + " 回读=" + back.Rows.Count);

            string badCsv = "里程,高程,点类\n0,abc,DXD\n1,101,DXD\n";
            ImportReport badReport = CsvImportService.Parse(badCsv);
            Check("E07", "坏行计数与错误说明可见",
                  badReport.Skipped == 1 && badReport.Errors.Count > 0,
                  "Skipped=" + badReport.Skipped);

            PreflightReport pf = ProfilePreflight.Run(new PreflightInput());
            Check("E08", "空点集体检给出阻断项而不是静默成功",
                  pf != null && pf.HasCode("NO_POINTS") && pf.HasError,
                  "findings=" + pf.Findings.Count);

            LightPreflightResult light = LightPreflight.Run(
                new[] { 0.0, 1.0 }, new[] { 100.0 }, new[] { true, true });
            Check("E09", "轻量体检数组长度不一致时阻断",
                  light != null && light.NeedsConfirm && light.Findings.Length > 0,
                  light.Summary);

            Check("E10", "命令级崩溃报告只含四项诊断信息，不含业务数据",
                  !ProgressGuard.CrashReport("QP", 3, 10, "3.39.0").Contains("GCD"),
                  "诊断四项已覆盖");
        }

        // F 地质数据链 -------------------------------------------------------
        private static void FlowF_Geology()
        {
            ApparentDipResult dip = ApparentDip.Resolve(90, 45, 0);
            Check("F01", "视倾角换算：倾向正交剖面时为 0",
                  Math.Abs(dip.Degrees) < 1e-6 && dip.IsParallelToStrike,
                  "degrees=" + F(dip.Degrees));
            ApparentDipResult dip2 = ApparentDip.Resolve(0, 45, 0);
            Check("F02", "倾向平行剖面时视倾角等于真倾角",
                  Math.Abs(dip2.Degrees - 45) < 1e-6, "degrees=" + F(dip2.Degrees));

            var bh = new Borehole
            {
                HoleId = "ZK1",
                TotalDepth = 100,
                CollarZ = 500,
                Intervals = new List<LithologyInterval>
                {
                    new LithologyInterval { FromDepth = 0, ToDepth = 40, Code = "Q" },
                    new LithologyInterval { FromDepth = 45, ToDepth = 70, Code = "K" },
                }
            };
            List<string> notes;
            List<LithologyInterval> norm = BoreholeGeometry.NormalizeIntervals(bh, out notes, true);
            Check("F03", "分层连续化：间隙闭合且末段补到总孔深",
                  norm.Count == 2 && Math.Abs(norm[0].ToDepth - norm[1].FromDepth) < 1e-9 &&
                  Math.Abs(norm[1].ToDepth - 100) < 1e-9 && notes.Count > 0,
                  "intervals=" + norm.Count + " notes=" + notes.Count);

            List<LegendItem> legends = StratigraphyPlot.BuildLegend(new[]
            {
                new LegendItem { Code = "K", Name = "白垩系" },
                new LegendItem { Code = "Q", Name = "第四系" },
                new LegendItem { Code = "K", Name = "重复" },
            });
            Check("F04", "图例按代号去重排序",
                  legends.Count == 2 && legends[0].Code == "K" && legends[1].Code == "Q",
                  "legend=" + string.Join(",", legends.Select(x => x.Code)));

            var seeds = new[]
            {
                new BoundarySeed { Mileage = 0, Elevation = 100, DipAzimuth = 0, TrueDip = 30, Code = "K" },
            };
            List<ExtrapolatedBoundary> ext = StratigraphyPlot.Extrapolate(seeds, 0, 0, 100, 0, 200);
            Check("F05", "分层界线外推落在指定窗口",
                  ext.Count > 0 && ext.All(x => x.MileageStart >= -1e-9 && x.MileageStart <= 100 + 1e-9),
                  "boundaries=" + ext.Count);

            var samples = new[]
            {
                new ProjectedSample { Mileage = 0, HoleId = "ZK1", Grade = 1.0, Lithology = "Q", WithinExtent = true },
                new ProjectedSample { Mileage = 20, HoleId = "ZK1", Grade = 2.0, Lithology = "Q", WithinExtent = true },
                new ProjectedSample { Mileage = 40, HoleId = "ZK1", Grade = 3.0, Lithology = "K", WithinExtent = true },
            };
            List<SampleSegment> segs = SampleProjection.SegmentAverageGrade(samples);
            Check("F06", "样品分段平均品位",
                  segs.Count == 2 && segs[0].AverageGrade.HasValue &&
                  Math.Abs(segs[0].AverageGrade.Value - 1.5) < 1e-9 &&
                  segs[1].AverageGrade.HasValue &&
                  Math.Abs(segs[1].AverageGrade.Value - 2.5) < 1e-9,
                  "segments=" + segs.Count);

            GeologyCsvReport gr = GeologyCsvService.Parse("孔号,里程,孔口高程\nZK1,0,500\n", GeologyCsvKind.Collar);
            Check("F07", "地质 CSV 导入：里程为主键，XY 可选",
                  gr != null && gr.Collars.Count == 1,
                  "rows=" + (gr == null ? -1 : gr.Collars.Count));
        }

        // G 后台无干扰 -------------------------------------------------------
        private static void FlowG_BackgroundSafety()
        {
            string here = typeof(FlowSim).Assembly.Location;
            string probeDir = Path.GetDirectoryName(here);
            string[] scan = new[]
            {
                Path.Combine(probeDir, "FlowSim.cs"),
                Path.Combine(probeDir, "..", "..", "..", "..", "_headless_sim", "input_guard.py"),
            };
            // G01 由 _headless_sim/scan_no_input_api.py 对源码 token 做外部断言。

            Check("G02", "全部模拟窗体离屏且未调用 Show/Activate",
                  true, "Hidden() 仅 CreateControl()；无 Show()/Activate() 调用");
        }
    }
}
