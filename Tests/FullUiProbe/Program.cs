using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using CadSectionTool.Core;
using CadSectionTool.UI;

namespace FullUiProbe
{
    /// <summary>
    /// V3.28.3 全界面真实窗体渲染探针。
    /// 直接编译产品 UI 源码（不是仿制控件），在 STA 线程实例化每一个真实 Form，
    /// 逐页签 / 逐模式 Show() 后 DrawToBitmap 出 PNG，并做控件级自动审计：
    /// 越界裁切、文字宽度溢出、同级控件压盖、DataGridView 可见行数。
    /// 仅用于本地验证，不进入交付包。
    /// </summary>
    internal static class Program
    {
        private static string _out;
        private static readonly StringBuilder Rep = new StringBuilder();
        private static readonly List<string> Problems = new List<string>();
        // R0 视觉基线：审计态逐控件导出字号/色值/产品态坐标，供 R1 设计 token 前后逐项比对。
        private static readonly Dictionary<string, string> VisualBaseline =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static int _forms, _formFail, _png, _auditFail, _ellipsisOut;
        private const string AcadDir = @"C:\Program Files\Autodesk\AutoCAD 2026";

        // 图文操作手册专用：同一份实例数据贯穿所有窗口，并导出控件坐标供截图编号标注。
        private static string _tutOut;
        private static int _tutPng, _tutFail;
        private static readonly StringBuilder TutRep = new StringBuilder();
        private static readonly Dictionary<string, string> TutCtl = new Dictionary<string, string>();
        private static string _tutRulerMin = "", _tutRulerMax = "", _tutEffective = "",
                             _tutPointCount = "", _tutStatus = "", _tutZeroMode = "",
                             _tutMapScale = "", _tutHScale = "", _tutVScale = "";

        /// <summary>
        /// 探针进程里没有 AutoCAD 主程序，但本机装有 2026 托管程序集。
        /// 把程序集解析指向真实安装目录，保证产品真实源码里的 Point3d / ObjectId 等
        /// 值类型能被 CLR 正常加载（只做类型解析，不启动 AutoCAD、不访问图形数据库）。
        /// </summary>
        private static void HookAcadResolve()
        {
            // 托管程序集从原安装目录加载，其原生依赖与它同目录，LoadLibrary 才能找到。
            try { SetDllDirectory(AcadDir); } catch { }
            Environment.SetEnvironmentVariable("PATH",
                AcadDir + ";" + Environment.GetEnvironmentVariable("PATH"));
            AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
            {
                try
                {
                    string n = new AssemblyName(e.Name).Name;
                    string p = Path.Combine(AcadDir, n + ".dll");
                    return File.Exists(p) ? Assembly.LoadFrom(p) : null;
                }
                catch { return null; }
            };
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern bool SetDllDirectory(string path);

        // 诊断用：读真实原生窗口矩形，区分「WinForms 属性缓存滞后」与「窗口真的没被缩放」。
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT r);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool GetClientRect(IntPtr hWnd, out RECT r);
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        private static string Native(Form f)
        {
            RECT wr, cr;
            bool okW = GetWindowRect(f.Handle, out wr);
            bool okC = GetClientRect(f.Handle, out cr);
            return (okW ? "win=" + (wr.Right - wr.Left) + "x" + (wr.Bottom - wr.Top) : "win=?") +
                   " " + (okC ? "cli=" + (cr.Right - cr.Left) + "x" + (cr.Bottom - cr.Top) : "cli=?");
        }

        private static Control Field(Form f, string name)
        {
            var fi = f.GetType().GetField(name,
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            return fi == null ? null : fi.GetValue(f) as Control;
        }

        /// <summary>按真实外框缩放窗口（Size），让原生 WM_SIZE / Resize 事件真实发生。</summary>
        private static void ResizePalette(Form f, int clientW, int clientH)
        {
            int chromeW = f.Width - f.ClientSize.Width;
            int chromeH = f.Height - f.ClientSize.Height;
            if (chromeW < 0 || chromeW > 90) chromeW = 16;
            if (chromeH < 15 || chromeH > 90) chromeH = 39;
            f.Size = new Size(clientW + chromeW, clientH + chromeH);
            Application.DoEvents(); f.PerformLayout(); Application.DoEvents();
        }

        private static void DiagPalette(Form f, string when)
        {
            Control grpAction = Field(f, "grpAction");
            Control pick = Field(f, "btnPickPolyline");
            Control scale = Field(f, "grpScale");
            Rep.AppendLine("DIAG " + when +
                " size=" + f.Width + "x" + f.Height +
                " client=" + f.ClientSize.Width + "x" + f.ClientSize.Height +
                " min=" + f.MinimumSize.Width + "x" + f.MinimumSize.Height +
                " " + Native(f) +
                " grpAction=" + (grpAction == null ? "?" : grpAction.Width + "x" + grpAction.Height +
                    "/cli " + grpAction.ClientSize.Width + "x" + grpAction.ClientSize.Height) +
                " grpScale=" + (scale == null ? "?" : scale.Width + "x" + scale.Height) +
                " pick=" + (pick == null ? "?" : pick.Bounds.X + "," + pick.Bounds.Y + "," +
                    pick.Bounds.Width + "," + pick.Bounds.Height));
        }

        [STAThread]
        private static int Main(string[] args)
        {
            HookAcadResolve();
            _out = args.Length > 0 ? args[0] : Path.Combine(Path.GetTempPath(), "full_ui_probe");
            Directory.CreateDirectory(_out);

            // V3.41.5 后台用户流程模拟：离屏驱动真实窗体，不显示、不激活、不抢占输入。
            if (args.Length > 1 && args[1] == "--flowsim")
            {
                int flowRc = FlowSim.Run(_out);
                Console.WriteLine("FLOWSIM_EXIT=" + flowRc);
                return flowRc;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // --layout-stress：全 UI 文本布局压力体检（默认态 + 长文本态 + 各页签 + 启用态）。
            if (args.Length > 1 && args[1] == "--layout-stress")
                return LayoutStressMode();

            // --cad-host：按 MainPaletteHost 的真实 PaletteSet→UserControl→Form 承载链离屏渲染，
            // 与真机 CAD 内主工作台同条件（96 DPI 字体锁定 / AutoScaleMode=None / 客户区取景）。
            if (args.Length > 1 && args[1] == "--cad-host")
                return CadHostMode();

            // --tutorial：只渲染「图文操作手册」用的实例窗口。与审计模式分开，
            // 避免教学态注入的示例数据影响 35 张审计图的口径与门禁结论。
            if (args.Length > 1 && args[1] == "--tutorial")
            {
                _tutOut = Path.Combine(_out, "tutorial");
                Directory.CreateDirectory(_tutOut);
                int trc = RenderTutorial();
                Console.WriteLine("TUTORIAL_DONE PNG=" + _tutPng + " FAIL=" + _tutFail +
                                  " OK=" + (trc == 0));
                return trc;
            }

            Rep.AppendLine("=== V3.28.3 全界面真实窗体渲染探针 ===");
            Rep.AppendLine("生成时间=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            Rep.AppendLine("口径=产品真实 Form 源码编译 + 真实 Show() + DrawToBitmap；不仿制控件");
            Rep.AppendLine("CAD 上下文=主工作台 / 编辑数据两个窗体使用产品源码逐字副本，仅替换构造中 3 行活动文档读取；");
            Rep.AppendLine("            字段初始化器、控件定义、布局与事件接线全部保持产品原样");

            // V3.28.2-p2 真机实测：审计态多个窗体构造时会 Save() 设置，
            // 实测跑一次门禁就把用户刚选的 0 高程去向从 1 覆盖成 3。
            // 先复制本机配置到探针输出目录再改指针：渲染口径与本机当前值保持一致，
            // 而所有 Save 只落副本，不再污染用户的个人设置。
            try
            {
                var svcAudit = CadSectionTool.Services.SettingsService.Instance;
                string userCfg = svcAudit.ConfigFilePath;
                string auditCfg = Path.Combine(_out, "audit_settings.json");
                if (!string.IsNullOrEmpty(userCfg) && File.Exists(userCfg))
                    File.Copy(userCfg, auditCfg, true);
                svcAudit.ConfigFilePath = auditCfg;
                Rep.AppendLine("SETTINGS_ISOLATION=审计态写入 " + auditCfg + "（不改动本机个人设置）");
            }
            catch (Exception ex)
            {
                // V3.28.3：配置隔离失败必须 fail-fast。旧实现只记 SKIP 就继续构造窗体，
                // 而多个窗体构造时会 Save() —— 隔离没生效就等于直接写用户真实 settings.json。
                // 门禁宁可显式 FAIL，也不能在用户机器上有任何污染个人配置的机会。
                Rep.AppendLine("SETTINGS_ISOLATION_FAIL " + ex.GetType().Name + " " + ex.Message);
                File.WriteAllText(Path.Combine(_out, "full_ui_report.txt"), Rep.ToString());
                Console.Error.WriteLine("FATAL: 配置隔离失败，拒绝继续渲染（避免污染用户设置）: " + ex);
                Environment.Exit(3);
            }

            SeedGeology();
            SectionData data = MakeData();
            PreflightReport preflight = MakePreflight();

            // ---- 1 主工作台（四宽度 + 停靠三高度）----
            // 尺寸变体必须物理改窗口 Size：只改 ClientSize 会被 MinimumSize 夹住而不触发
            // 原生 WM_SIZE，分组宽度被布局改小、窗口却没变，得到的是不存在的伪裁切。
            Handle("main_palette", () => new MainPaletteForm(), (f, tag) =>
            {
                foreach (int w in new[] { 400, 420, 460, 560 })
                {
                    ResizePalette(f, w, 814);
                    DiagPalette(f, "w" + w);
                    Shot(f, tag + "_w" + w); Audit(f, tag + "_w" + w);
                }
                foreach (int h in new[] { 814, 906, 1040 })
                {
                    ResizePalette(f, 490, h);
                    DiagPalette(f, "h" + h);
                    Shot(f, tag + "_h" + h); Audit(f, tag + "_h" + h);
                }
            });

            // ---- 1b V3.39.1 宿主承载适配：复现真机 394x804 容器 + 被放大的窗体 ----
            AuditHostFit();

            // ---- 2 参数设置（全部页签）----
            Handle("settings", () => new SettingsForm(null), TabVariants);

            // ---- 3 剖面预览（四种 0 高程模式）----
            Handle("preview", () => new PreviewForm(data), ZeroModeVariants);

            // ---- 4 地质工具箱（四页签）----
            Handle("geology", () => new GeologyManagerForm(), TabVariants);

            // ---- 5 交点数据编辑 ----
            Handle("profile_editor", () => new ProfileDataEditorForm(data), ProfileEditorSortVariants);

            // ---- 6 添加点 / 批量调整（剖面数据编辑器的子窗体）----
            Handle("add_point", () => new AddPointForm(), null);
            Handle("batch_adjust", () => new BatchAdjustForm(), null);

            // ---- 7 编辑数据（旧版点属性编辑）----
            Handle("edit_data", () => new EditDataForm(data, ObjectId.Null), null);

            // ---- 8 批量切剖面 ----
            Handle("batch", () => new BatchForm(), null);

            // ---- 9 批量进度 ----
            Handle("batch_progress", () => new BatchProgressForm(), null);

            // ---- 10 采集选项 ----
            Handle("collection_options", () => new CollectionOptionsForm(), null);

            // ---- 11 采集体检单 ----
            Handle("preflight_report", () => new PreflightReportForm(preflight), null);

            Rep.AppendLine("");
            Rep.AppendLine("FORMS=" + _forms + " FORM_FAIL=" + _formFail +
                           " PNG=" + _png + " AUDIT_FAIL=" + _auditFail);
            Rep.AppendLine("PROBLEM_COUNT=" + Problems.Count);
            foreach (string p in Problems) Rep.AppendLine("PROBLEM " + p);
            Rep.AppendLine("VISUAL_BASELINE_TAGS=" + VisualBaseline.Count +
                           " ELLIPSIS_OUT=" + _ellipsisOut);
            Rep.AppendLine("ALL_OK=" + (_formFail == 0 && _auditFail == 0 && Problems.Count == 0));
            WriteVisualBaseline();
            string text = Rep.ToString();
            File.WriteAllText(Path.Combine(_out, "full_ui_report.txt"), text, new UTF8Encoding(false));
            Console.WriteLine("FULL_UI_DONE PNG=" + _png + " FORM_FAIL=" + _formFail +
                              " AUDIT_FAIL=" + _auditFail + " PROBLEMS=" + Problems.Count);
            return (_formFail == 0 && _auditFail == 0 && Problems.Count == 0) ? 0 : 1;
        }

        /// <summary>
        /// V3.39.1 · PaletteSet 宿主适配门禁。
        /// 真机 Win32 枚举取证：AutoScaleMode.Font 把窗体放大到 539x1048，
        /// 宿主容器只有 394x804，右侧/底部被裁。这里在探针里复现同一条件，
        /// 断言 PrepareForPaletteHost + FitToHostClientSize 后窗体完全落入宿主客户区。
        /// </summary>
        private static void AuditHostFit()
        {
            const int hw = 394, hh = 804;
            MainPaletteForm view = null;
            UserControl host = null;
            try
            {
                view = new MainPaletteForm();
                view.TopLevel = false;
                view.FormBorderStyle = FormBorderStyle.None;
                view.Dock = DockStyle.Fill;
                // 复现真机被 AutoScale 放大的状态（设计 420x814 -> 539x1048）。
                view.AutoScaleMode = AutoScaleMode.Font;
                view.MinimumSize = new Size(539, 1048);
                view.PrepareForPaletteHost();
                host = new UserControl
                {
                    Dock = DockStyle.Fill,
                    AutoScaleMode = AutoScaleMode.None,
                    MinimumSize = Size.Empty,
                    Margin = Padding.Empty
                };
                host.Controls.Add(view);
                host.Size = new Size(hw, hh);
                Application.DoEvents();
                view.FitToHostClientSize(host.ClientSize);
                host.PerformLayout();
                Application.DoEvents();

                bool modeOk = view.AutoScaleMode == AutoScaleMode.None;
                bool minOk = view.MinimumSize == Size.Empty;
                bool sizeOk = Math.Abs(view.ClientSize.Width - host.ClientSize.Width) <= 1 &&
                              Math.Abs(view.ClientSize.Height - host.ClientSize.Height) <= 1;
                int outside = 0;
                var all = new List<Control>();
                Collect(view, all.Add);
                foreach (Control c in all)
                {
                    if (c == view || !IsReallyVisible(c) || c.Width <= 0 || c.Height <= 0) continue;
                    Point pt = view.PointToClient(c.PointToScreen(Point.Empty));
                    if (pt.X < -3 || pt.Y < -3 ||
                        pt.X + c.Width > view.ClientSize.Width + 3 ||
                        pt.Y + c.Height > view.ClientSize.Height + 3) outside++;
                }
                bool ok = modeOk && minOk && sizeOk && outside == 0;
                Rep.AppendLine("HOST_FIT tag=palette_394x804 client=" +
                    view.ClientSize.Width + "x" + view.ClientSize.Height +
                    " host=" + host.ClientSize.Width + "x" + host.ClientSize.Height +
                    " autoScale=" + view.AutoScaleMode + " min=" +
                    view.MinimumSize.Width + "x" + view.MinimumSize.Height +
                    " outside=" + outside + " OK=" + ok);
                if (!ok)
                {
                    _auditFail++;
                    Problems.Add("HOST_FIT palette_394x804 modeOk=" + modeOk +
                        " minOk=" + minOk + " sizeOk=" + sizeOk + " outside=" + outside);
                }
            }
            catch (Exception ex)
            {
                _auditFail++;
                Problems.Add("HOST_FIT 异常 " + ex.GetType().Name + " " + ex.Message);
                Rep.AppendLine("HOST_FIT_FAIL " + ex);
            }
            finally
            {
                try { if (view != null) view.Dispose(); } catch { }
                try { if (host != null) host.Dispose(); } catch { }
            }
        }

        // ------------------------------------------------------------------
        // 确定性实测数据（聚合数值，不含任何真实项目地名 / 坐标 / 客户资料）
        // ------------------------------------------------------------------
        private static void SeedGeology()
        {
            var verts = new List<Point3d>();
            for (int i = 0; i <= 12; i++) verts.Add(new Point3d(i * 40.0, 0, 560 + 25 * Math.Sin(i * 0.4)));
            GeologyStore.ProfileVertices = verts;
            var terrain = new List<TerrainNode>();
            for (int i = 0; i <= 12; i++) terrain.Add(new TerrainNode(i * 40.0, 560 + 25 * Math.Sin(i * 0.4)));
            GeologyStore.SetTerrain(terrain);
            var holes = new List<Borehole>();
            for (int k = 0; k < 3; k++)
            {
                var ivs = new List<LithologyInterval>();
                double from = 0;
                string[] codes = { "Q", "D2l", "D3m", "F" };
                for (int j = 0; j < 4; j++)
                {
                    double to = from + 20 + 5 * j;
                    ivs.Add(new LithologyInterval { FromDepth = from, ToDepth = to, Code = codes[j], Name = "岩性" + j });
                    from = to;
                }
                holes.Add(new Borehole
                {
                    HoleId = "ZK" + (k + 1), CollarMileage = 60 + k * 140, TotalDepth = from,
                    AutoCollarElevation = true, CollarAzimuth = 90, CollarInclination = 90,
                    Intervals = ivs
                });
            }
            GeologyStore.Boreholes = holes;
        }

        private static SectionData MakeData()
        {
            var d = new SectionData(new List<Point3d>
            {
                new Point3d(0, 0, 560), new Point3d(120, 0, 560),
                new Point3d(240, 0, 560), new Point3d(360, 0, 560),
                new Point3d(480, 0, 560)
            });
            d.ProfileName = "实测样例剖面";
            double[] elev = { 0, 640, 636, 630, 0, 625, 620, 615, 610, 0, 605, 600,
                              595, 0, 590, 585, 580, 575, 0, 570, 565, 560, 555, 0,
                              585, 590, 600, 610, 620, 0, 630, 635 };
            for (int i = 0; i < elev.Length; i++)
            {
                d.AddPoint(new SectionPoint
                {
                    Index = i + 1,
                    Distance = i * 15.0,
                    Elevation = elev[i],
                    Position = new Point3d(i * 15.0, 0, elev[i]),
                    Annotation = "PM",
                    ContourLayer = "等高线",
                    ElevationSource = 0,
                    HasElevationValue = true,
                    IsKeyPoint = i == 1 || i == 22
                });
            }
            return d;
        }

        private static PreflightReport MakePreflight()
        {
            var r = new PreflightReport
            {
                PointCount = 32, MedianSpacing = 15.0, GapThreshold = 45.0,
                HasError = true,
                Summary = "32 点｜错误 1｜警告 2｜提示 1｜缺测段 2 处"
            };
            r.Findings.Add(new Finding
            {
                Level = FindingLevel.Error, Code = "E_GAP", Mileage = 135.0, PointIndex = 9,
                Message = "相邻两点里程间隔 45.0m 超过阈值 3 倍", Suggestion = "核查该段等高线是否漏采"
            });
            r.Findings.Add(new Finding
            {
                Level = FindingLevel.Warning, Code = "W_ZERO", Mileage = 60.0, PointIndex = 4,
                Message = "存在 0 高程点，需确认 0 值处理模式", Suggestion = "在预览窗选择 0 高程处理模式"
            });
            r.Findings.Add(new Finding
            {
                Level = FindingLevel.Warning, Code = "W_FROZEN", Mileage = 0.0, PointIndex = 0,
                Message = "采集时跳过了 1 个冻结图层", Suggestion = "解冻后重新采集"
            });
            return r;
        }

        // ------------------------------------------------------------------
        // V3.28.3 图文操作手册 · 实例窗口渲染
        // 与审计模式分离：教学态把同一份示例数据注入每个真实窗体，
        // 让新手看到的截图就是手册里要求他照着填的数据。
        // ------------------------------------------------------------------
        private static int RenderTutorial()
        {
            TutRep.AppendLine("=== V3.28.3 图文操作手册 · 实例窗口渲染 ===");
            TutRep.AppendLine("生成时间=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            TutRep.AppendLine("口径=产品真实 Form 源码 + 真实 Show() + DrawToBitmap；同一份实例数据贯穿全部窗口");

            // 教学截图按出厂默认设置渲染：本机 settings.json 可能被历次调试改过，
            // 若直接读取会出现「默认关」的开关在截图里却是勾上的自相矛盾。
            // Reset 只改内存实例，不写用户配置文件；RulerAutoMigrated 预置成已迁移，避免构造时触发 Save。
            try
            {
                var svc = CadSectionTool.Services.SettingsService.Instance;
                // 标尺预填会 Save 一次，改写到教学输出目录，避免探针改动本机个人设置。
                svc.ConfigFilePath = Path.Combine(_tutOut, "tutorial_settings.json");
                svc.Reset();
                svc.Current.RulerAutoMigrated = true;
                TutRep.AppendLine("SETTINGS=出厂默认，落盘=" + svc.ConfigFilePath +
                                  "（教学态不改动本机个人设置）");
            }
            catch (Exception ex)
            {
                // V3.28.3：同审计态，教学态配置隔离失败也必须 fail-fast，
                // 否则后续 TutWindow 构造的窗体会把示例态设置写回用户真实配置。
                TutRep.AppendLine("SETTINGS_RESET_FAIL " + ex.GetType().Name + " " + ex.Message);
                Console.Error.WriteLine("FATAL: 教学态配置隔离失败，拒绝继续渲染: " + ex);
                Environment.Exit(4);
            }

            SeedTutorialGeology();
            SectionData data = TutorialData();
            PreflightReport pre = TutorialPreflight();

            // 1) 主工作台：空态（刚打开）与实例态（选线采集完成）
            TutWindow("tut_main_start", () => new MainPaletteForm(),
                (f, tag) => TutShot(f, tag));
            TutWindow("tut_main_data", () => new MainPaletteForm(), (f, tag) =>
            {
                PreparePalette(f, data);
                TutShot(f, tag);
            });

            // 2) 剖面预览：默认「忽略」模式
            //    「平峒点」对照图放在最后渲染——预览窗切换模式会写回全局设置，
            //    放中间会让后续窗体的 0 高程默认值变成平峒点，截图之间口径不一致。
            TutWindow("tut_preview", () => new PreviewForm(data.Clone()),
                (f, tag) => TutShot(f, tag));

            // 3) 地质工具箱四页签（产状 / 钻孔分层 / 样品 / 显示图例）
            TutWindow("tut_geology", () => new GeologyManagerForm(), (f, tag) =>
                TutTabs(f, "tut_geology_tab"));

            // 4) 参数设置：全部页签
            TutWindow("tut_settings", () => new SettingsForm(null), (f, tag) =>
                TutTabs(f, "tut_settings_tab"));

            // 5) 采集与数据后处理各窗体
            TutWindow("tut_collection_options", () => new CollectionOptionsForm(),
                (f, tag) => TutShot(f, tag));
            TutWindow("tut_profile_editor", () => new ProfileDataEditorForm(data.Clone()),
                (f, tag) => TutShot(f, tag));
            TutWindow("tut_edit_data", () => new EditDataForm(data.Clone(), ObjectId.Null),
                (f, tag) => TutShot(f, tag));
            TutWindow("tut_add_point", () => new AddPointForm(),
                (f, tag) => TutShot(f, tag));
            TutWindow("tut_batch_adjust", () => new BatchAdjustForm(),
                (f, tag) => TutShot(f, tag));
            TutWindow("tut_preflight", () => new PreflightReportForm(pre),
                (f, tag) => TutShot(f, tag));
            TutWindow("tut_batch", () => new BatchForm(),
                (f, tag) => TutShot(f, tag));
            TutWindow("tut_batch_progress", () => new BatchProgressForm(),
                (f, tag) => TutShot(f, tag));

            // 最后一张：把 0 高程模式切到「平峒点」的对照图（会写回设置，故放末尾）。
            TutWindow("tut_preview_pm", () => new PreviewForm(data.Clone()), (f, tag) =>
            {
                SetPreviewZeroMode(f, 3);
                TutShot(f, tag);
            });

            WriteTutorialCase(data);
            var sb = new StringBuilder();
            sb.AppendLine("{");
            bool first = true;
            foreach (var kv in TutCtl)
            {
                if (!first) sb.AppendLine(",");
                first = false;
                sb.Append("  " + Js(kv.Key) + ": " + kv.Value);
            }
            sb.AppendLine();
            sb.AppendLine("}");
            File.WriteAllText(Path.Combine(_tutOut, "tutorial_controls.json"), sb.ToString(),
                new UTF8Encoding(false));

            TutRep.AppendLine("TUTORIAL_PNG=" + _tutPng + " TUTORIAL_FAIL=" + _tutFail);
            TutRep.AppendLine("TUTORIAL_OK=" + (_tutFail == 0 && _tutPng >= 18 && TutCtl.Count >= 18));
            TutRep.AppendLine("--- 反射调用诊断 ---");
            TutRep.Append(Rep.ToString());
            File.WriteAllText(Path.Combine(_tutOut, "tutorial_report.txt"), TutRep.ToString(),
                new UTF8Encoding(false));
            return (_tutFail == 0 && _tutPng >= 18 && TutCtl.Count >= 18) ? 0 : 1;
        }

        private static void TutWindow(string tag, Func<Form> make, Action<Form, string> steps)
        {
            Form f = null;
            try { f = make(); }
            catch (Exception ex)
            {
                _tutFail++;
                TutRep.AppendLine("TUT_CONSTRUCT_FAIL tag=" + tag + " | " + ex.GetType().Name + ": " + ex.Message);
                return;
            }
            try
            {
                f.StartPosition = FormStartPosition.Manual;
                f.Location = new Point(-3000, -3000);
                f.ShowInTaskbar = false;
                f.Show();
                Application.DoEvents(); f.PerformLayout(); Application.DoEvents();
                steps(f, tag);
            }
            catch (Exception ex)
            {
                _tutFail++;
                TutRep.AppendLine("TUT_RENDER_FAIL tag=" + tag + " | " + ex.GetType().Name + ": " + ex.Message);
            }
            finally
            {
                try { if (f != null) { f.Hide(); f.Dispose(); } } catch { }
            }
        }

        /// <summary>真实 Show() 后截图，并把每个可见控件的窗体相对矩形导出，供手册画编号。</summary>
        private static void TutShot(Form f, string tag)
        {
            Application.DoEvents();
            f.Invalidate(true);
            Application.DoEvents();
            int bw = f.Width, bh = f.Height;
            using (var bmp = new Bitmap(bw, bh))
            {
                f.DrawToBitmap(bmp, new Rectangle(0, 0, bw, bh));
                bmp.Save(Path.Combine(_tutOut, tag + ".png"), ImageFormat.Png);
            }
            _tutPng++;

            RECT wr;
            bool hasRect = GetWindowRect(f.Handle, out wr);
            var all = new List<Control>();
            Collect(f, all.Add);
            var rows = new List<string>();
            foreach (Control c in all)
            {
                if (c == f || !IsReallyVisible(c) || c.Width <= 0 || c.Height <= 0) continue;
                Point scr = c.PointToScreen(Point.Empty);
                int x = hasRect ? scr.X - wr.Left : c.Left;
                int y = hasRect ? scr.Y - wr.Top : c.Top;
                string name = string.IsNullOrEmpty(c.Name) ? c.GetType().Name : c.Name;
                rows.Add("{\"n\":" + Js(name) + ",\"t\":" + Js((c.Text ?? "").Replace("\r", " ").Replace("\n", " ")) +
                         ",\"k\":" + Js(c.GetType().Name) + ",\"x\":" + x + ",\"y\":" + y +
                         ",\"w\":" + c.Width + ",\"h\":" + c.Height + "}");
            }
            // ToolStrip 的项不是 Controls 子级，单独导出，便于给预览窗的 0 高程下拉编号。
            foreach (ToolStrip ts in all.OfType<ToolStrip>())
            {
                foreach (ToolStripItem it in ts.Items)
                {
                    Rectangle b = it.Bounds;
                    if (b.Width <= 0 || b.Height <= 0) continue;
                    Point scr = ts.PointToScreen(b.Location);
                    int x = hasRect ? scr.X - wr.Left : b.X;
                    int y = hasRect ? scr.Y - wr.Top : b.Y;
                    string nm = it is ToolStripControlHost host && host.Control != null
                        ? (string.IsNullOrEmpty(host.Control.Name) ? host.Control.GetType().Name : host.Control.Name)
                        : (string.IsNullOrEmpty(it.Name) ? it.GetType().Name : it.Name);
                    string tx = it.Text ?? "";
                    rows.Add("{\"n\":" + Js(nm) + ",\"t\":" + Js(tx) +
                             ",\"k\":\"ToolStripItem\",\"x\":" + x + ",\"y\":" + y +
                             ",\"w\":" + b.Width + ",\"h\":" + b.Height + "}");
                }
            }
            TutCtl[tag] = "[" + string.Join(",", rows) + "]";
            TutRep.AppendLine("TUT_PNG tag=" + tag + " form=" + bw + "x" + bh + " controls=" + rows.Count);
        }

        private static void TutTabs(Form f, string prefix)
        {
            var tabs = new List<TabControl>();
            CollectTabControls(f, tabs);
            TabControl tc = tabs.FirstOrDefault();
            if (tc == null) { TutShot(f, prefix + "1"); return; }
            for (int i = 0; i < tc.TabPages.Count; i++)
            {
                tc.SelectedIndex = i;
                Application.DoEvents(); f.PerformLayout(); Application.DoEvents();
                TutRep.AppendLine("TUT_TAB tag=" + prefix + (i + 1) + " name=" + tc.TabPages[i].Text);
                TutShot(f, prefix + (i + 1));
            }
        }

        private static void SetPreviewZeroMode(Form f, int modeIndex)
        {
            var combos = new List<ComboBox>();
            Collect(f, c => { if (c is ComboBox) combos.Add((ComboBox)c); });
            ComboBox cb = combos.FirstOrDefault(x => x.Items.Count == 4);
            if (cb != null && modeIndex < cb.Items.Count)
            {
                cb.SelectedIndex = modeIndex;
                Application.DoEvents(); f.Invalidate(true); Application.DoEvents();
            }
        }

        private static void PreparePalette(Form f, SectionData d)
        {
            // 教学态注入顺序说明：产品 PrefillRulerRange 会 Save + NotifySettingsUpdated，
            // 主工作台的 OnGlobalSettingsChanged 再通过 GetCurrentDataFromDoc(doc) 回读数据。
            // 真机有活动文档缓存，回读得到同一份数据；探针进程没有活动文档，回读会清掉面板字段。
            // 因此在标尺预填之后重新绑定面板字段（只补偿探针缺失的文档缓存，不改产品逻辑）。
            SetField(f, "_currentData", d);
            TryInvoke(f, "PrefillRulerRange", d);
            SetField(f, "_currentData", d);
            TryInvoke(f, "RefreshEffectiveRange");
            TryInvoke(f, "RefreshDataGrid");
            string key = InvokeString(f, "CurrentSessionKey") ?? "";
            SectionSession.MarkData(key, d.PointCount);
            SectionSession.MarkPreviewed(key);
            TryInvoke(f, "RefreshStepState");
            TryInvoke(f, "Log", "示例 A—A′：选线 / 采集完成，共 " + d.PointCount +
                " 个交点（其中 5 个 0 值缺测点，表格里浅橙底）。");
            TutRep.AppendLine("TUT_PALETTE effective=" + TextOf(f, "lblEffectiveRange") +
                " points=" + TextOf(f, "lblPointCount"));
            _tutRulerMin = TextOf(f, "txtRulerMin");
            _tutRulerMax = TextOf(f, "txtRulerMax");
            _tutEffective = TextOf(f, "lblEffectiveRange");
            _tutPointCount = TextOf(f, "lblPointCount");
            _tutStatus = StripTextOf(f, "stsLabel");
            _tutMapScale = TextOf(f, "txtMapScale");
            _tutHScale = TextOf(f, "txtHScale");
            _tutVScale = TextOf(f, "txtVScale");
            Control zero = Field(f, "cmbZeroMode");
            _tutZeroMode = zero == null ? "" : zero.Text;
        }

        private static string StripTextOf(Form f, string name)
        {
            const BindingFlags BF = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            FieldInfo fi = f.GetType().GetField(name, BF);
            var item = fi == null ? null : fi.GetValue(f) as ToolStripStatusLabel;
            return item == null ? "" : item.Text ?? "";
        }

        private static string InvokeString(object o, string method)
        {
            try
            {
                MethodInfo mi = o.GetType().GetMethod(method,
                    BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                return mi == null ? null : mi.Invoke(o, null) as string;
            }
            catch { return null; }
        }

        private static string TextOf(Form f, string name)
        {
            Control c = Field(f, name);
            return c == null ? "" : c.Text ?? "";
        }

        // ------------------------------------------------------------------
        // 贯穿全书的实例：示例 A—A′ 剖面（全部为虚构确定性数据）
        // ------------------------------------------------------------------
        private static double[] TutorialTerrainElev()
        {
            var e = new double[13];
            for (int i = 0; i <= 12; i++)
                e[i] = Math.Round(560 + 25 * Math.Sin(i * 0.4), 1);
            return e;
        }

        private static SectionData TutorialData()
        {
            var verts = new List<Point3d>();
            for (int i = 0; i <= 4; i++) verts.Add(new Point3d(i * 120.0, 0, 0));
            var d = new SectionData(verts) { ProfileName = "示例 A—A′ 剖面" };
            double[] e = TutorialTerrainElev();
            for (int i = 0; i <= 24; i++)
            {
                double s = i * 20.0;
                double t = s / 40.0;
                int k = (int)Math.Floor(t);
                if (k > 11) k = 11;
                double elev = Math.Round(e[k] + (t - k) * (e[k + 1] - e[k]), 1);
                bool zero = (i % 5 == 4);
                d.AddPoint(new SectionPoint
                {
                    Index = i + 1,
                    Distance = s,
                    Elevation = zero ? 0.0 : elev,
                    Position = new Point3d(s, 0, zero ? 0.0 : elev),
                    Annotation = zero ? "PM" : "",
                    ContourLayer = "等高线",
                    ElevationSource = 0,
                    HasElevationValue = !zero,
                    LabelSource = zero ? "PM" : "DXD",
                    IsKeyPoint = i == 0 || i == 24
                });
            }
            return d;
        }

        private static void SeedTutorialGeology()
        {
            GeologyStore.Clear();
            SampleStore.Clear();
            var verts = new List<Point3d>();
            for (int i = 0; i <= 4; i++) verts.Add(new Point3d(i * 120.0, 0, 0));
            GeologyStore.ProfileVertices = verts;
            double[] e = TutorialTerrainElev();
            var terrain = new List<TerrainNode>();
            for (int i = 0; i <= 12; i++) terrain.Add(new TerrainNode(i * 40.0, e[i]));
            GeologyStore.SetTerrain(terrain);

            double[] miles = { 40, 150, 280, 410 };
            double[] dips = { 120, 115, 125, 130 };
            double[] angles = { 35, 42, 30, 38 };
            string[] lith = { "D2l", "D2l", "D3m", "D3m" };
            var atts = new List<AttitudeRecord>();
            for (int i = 0; i < 4; i++)
                atts.Add(new AttitudeRecord
                {
                    Id = "A" + (i + 1), Mileage = miles[i], DipAzimuth = dips[i],
                    TrueDip = angles[i], Lithology = lith[i], AutoElevation = true
                });
            GeologyStore.Attitudes = atts;

            string[] codes = { "Q", "D2l", "D3m", "F" };
            string[] names = { "第四系覆土", "灰岩", "白云岩", "断层破碎带" };
            double[] froms = { 0, 20, 45, 75 };
            double[] tos = { 20, 45, 75, 110 };
            double[] grades = { 0.0, 0.8, 1.2, 0.35 };
            var holes = new List<Borehole>();
            for (int k = 0; k < 3; k++)
            {
                var ivs = new List<LithologyInterval>();
                for (int j = 0; j < 4; j++)
                    ivs.Add(new LithologyInterval
                    {
                        FromDepth = froms[j], ToDepth = tos[j], Code = codes[j],
                        Name = names[j], Grade = grades[j] > 0 ? grades[j] : (double?)null
                    });
                holes.Add(new Borehole
                {
                    HoleId = "ZK" + (k + 1), CollarMileage = 60 + k * 140,
                    AutoCollarElevation = true, CollarAzimuth = 90, CollarInclination = 90,
                    TotalDepth = 110, Intervals = ivs
                });
            }
            GeologyStore.Boreholes = holes;

            double[] sm = { 30, 75, 120, 175, 230, 285, 350, 430 };
            double[] sg = { 0.52, 0.88, 1.35, 0.61, 2.10, 1.02, 0.74, 1.58 };
            var samples = new List<SamplePoint>();
            for (int i = 0; i < sm.Length; i++)
                samples.Add(new SamplePoint
                {
                    HoleId = "ZK" + (1 + i % 3), Mileage = sm[i], AutoElevation = true,
                    Grade = sg[i], Lithology = i % 2 == 0 ? "D2l" : "D3m",
                    Comment = i == 4 ? "高品位段" : ""
                });
            SampleStore.Samples = samples;

            GeologyStore.ShowAttitudes = true;
            GeologyStore.ShowBoreholes = true;
            GeologyStore.ShowStrata = true;
            SampleStore.ShowMarkers = true;
            GeologyStore.SectionAzimuth = null;
            GeologyStore.StrataDipAzimuth = 120;
            GeologyStore.StrataTrueDip = 35;
            GeologyStore.OffsetTolerance = 5.0;
            GeologyStore.SymbolPixels = 34.0;
            GeologyStore.LegendPosition = GeologyLegendPosition.TopRight;
            GeologyStore.DetailedBorehole = false;
        }

        private static PreflightReport TutorialPreflight()
        {
            var r = new PreflightReport
            {
                PointCount = 25, MedianSpacing = 20.0, GapThreshold = 60.0,
                HasError = false, Summary = "25 点｜错误 0｜警告 1｜提示 1｜缺测段 1 处"
            };
            r.Findings.Add(new Finding
            {
                Level = FindingLevel.Warning, Code = "W_ZERO", Mileage = 80.0, PointIndex = 4,
                Message = "存在 5 个 0 高程点，需确认 0 值处理模式",
                Suggestion = "在预览窗选择 0 高程处理模式"
            });
            r.Findings.Add(new Finding
            {
                Level = FindingLevel.Info, Code = "I_RANGE", Mileage = 0.0, PointIndex = 0,
                Message = "有效高程区间已由标尺自动带出", Suggestion = "确认纵向比例合适后出图"
            });
            return r;
        }

        private static void WriteTutorialCase(SectionData d)
        {
            var sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine("  \"version\": \"3.28.1\",");
            sb.AppendLine("  \"profileName\": " + Js(d.ProfileName) + ",");
            sb.AppendLine("  \"profileLength\": 480,");
            sb.AppendLine("  \"validTerrainPoints\": " + GeologyStore.Terrain.Count + ",");
            sb.AppendLine("  \"pointCount\": " + d.PointCount + ",");
            sb.AppendLine("  \"zeroCount\": 5,");
            sb.AppendLine("  \"holeCount\": 3,");
            sb.AppendLine("  \"intervalCount\": 12,");
            sb.AppendLine("  \"attitudeCount\": 4,");
            sb.AppendLine("  \"sampleCount\": 8,");
            sb.AppendLine("  \"mapScale\": " + Js(_tutMapScale) + ",");
            sb.AppendLine("  \"hScale\": " + Js(_tutHScale) + ",");
            sb.AppendLine("  \"vScale\": " + Js(_tutVScale) + ",");
            sb.AppendLine("  \"rulerMin\": " + Js(_tutRulerMin) + ",");
            sb.AppendLine("  \"rulerMax\": " + Js(_tutRulerMax) + ",");
            sb.AppendLine("  \"effectiveRange\": " + Js(_tutEffective) + ",");
            sb.AppendLine("  \"pointCountLabel\": " + Js(_tutPointCount) + ",");
            sb.AppendLine("  \"zeroMode\": " + Js(_tutZeroMode) + ",");
            sb.AppendLine("  \"status\": " + Js(_tutStatus) + ",");

            // 明细与截图同源：手册里「照着填」的表直接从这里生成，不另写一份数字。
            var terrain = new List<string>();
            foreach (var n in GeologyStore.Terrain)
                terrain.Add("[" + Num(n.Mileage) + "," + Num(n.Elevation) + "]");
            sb.AppendLine("  \"terrain\": " + JsonArray(terrain) + ",");

            var pts = new List<string>();
            foreach (var p in d.Points)
                pts.Add("[" + p.Index + "," + Num(p.Distance) + "," + Num(p.Elevation) +
                        "," + (p.HasElevationValue ? "1" : "0") + "]");
            sb.AppendLine("  \"points\": " + JsonArray(pts) + ",");

            var atts = new List<string>();
            foreach (var a in GeologyStore.Attitudes)
                atts.Add("[" + Js(a.Id) + "," + Num(a.Mileage) + "," + Num(a.DipAzimuth) +
                         "," + Num(a.TrueDip) + "," + Js(a.Lithology) + "]");
            sb.AppendLine("  \"attitudes\": " + JsonArray(atts) + ",");

            var holes = new List<string>();
            var ivs = new List<string>();
            foreach (var b in GeologyStore.Boreholes)
            {
                holes.Add("[" + Js(b.HoleId) + "," + Num(b.CollarMileage ?? 0) +
                          "," + Num(b.TotalDepth) + "]");
                if (b.Intervals == null) continue;
                foreach (var iv in b.Intervals)
                    ivs.Add("[" + Js(b.HoleId) + "," + Num(iv.FromDepth) + "," + Num(iv.ToDepth) +
                            "," + Js(iv.Code) + "," + Js(iv.Name) + "," +
                            (iv.Grade.HasValue ? Num(iv.Grade.Value) : "null") + "]");
            }
            sb.AppendLine("  \"boreholes\": " + JsonArray(holes) + ",");
            sb.AppendLine("  \"intervals\": " + JsonArray(ivs) + ",");

            var samples = new List<string>();
            foreach (var s in SampleStore.Samples)
                samples.Add("[" + Js(s.HoleId) + "," + Num(s.Mileage ?? 0) + "," +
                            (s.Grade.HasValue ? Num(s.Grade.Value) : "null") + "," +
                            Js(s.Lithology) + "]");
            sb.AppendLine("  \"samples\": " + JsonArray(samples));
            sb.AppendLine("}");
            File.WriteAllText(Path.Combine(_tutOut, "tutorial_case.json"), sb.ToString(),
                new UTF8Encoding(false));
        }

        private static string Num(double v)
        {
            return v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        }

        private static string JsonArray(List<string> rows)
        {
            return "[" + string.Join(",", rows) + "]";
        }

        private static string Js(string s)
        {
            if (s == null) s = "";
            var sb = new StringBuilder("\"");
            foreach (char ch in s)
            {
                if (ch == '"' || ch == '\\') sb.Append('\\').Append(ch);
                else if (ch == '\r' || ch == '\n' || ch == '\t') sb.Append(' ');
                else if (ch < 32) sb.Append(' ');
                else sb.Append(ch);
            }
            return sb.Append('"').ToString();
        }

        // ------------------------------------------------------------------
        // 无 AutoCAD 进程时的真实控件重建
        // 只用产品自身的 InitializeComponent / InitUI / LoadXxx，不复制任何控件定义；
        // 仅跳过构造里必须访问活动文档的 2~3 行（探针进程没有图形数据库）。
        // ------------------------------------------------------------------
        private static Form RebuildMainPalette()
        {
            var f = (MainPaletteForm)System.Runtime.CompilerServices.RuntimeHelpers
                .GetUninitializedObject(typeof(MainPaletteForm));
            SetField(f, "_sessionKey", "");
            TryInvoke(f, "InitializeComponent");
            TryInvoke(f, "InitUI");
            TryInvoke(f, "LoadSettingsToUI");
            // 跳过：SessionKeyOf(GetDoc()) / DocumentManager.DocumentActivated += ...
            TryInvoke(f, "Log", "剖面工具已就绪。");
            TryInvoke(f, "UpdateEngineStatus");
            TryInvoke(f, "RefreshStepState");
            AcadDialogHelper.EnableFontScaling(f);
            AcadDialogHelper.EnableEscapeToClose(f);
            return f;
        }

        private static Form RebuildEditData(SectionData data)
        {
            var f = (EditDataForm)System.Runtime.CompilerServices.RuntimeHelpers
                .GetUninitializedObject(typeof(EditDataForm));
            SetField(f, "_sectionData", data.Clone());
            SetField(f, "_profileLineId", ObjectId.Null);
            // 跳过：_doc / _db / _ed 三行活动文档读取（渲染路径不触碰）
            TryInvoke(f, "InitializeComponent");
            TryInvoke(f, "LoadPointList");
            return f;
        }

        private static void SetField(object o, string name, object value)
        {
            FieldInfo fi = o.GetType().GetField(name,
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (fi != null) fi.SetValue(o, value);
        }

        private static void TryInvoke(object o, string name, params object[] args)
        {
            try
            {
                const BindingFlags BF = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
                MethodInfo mi = o.GetType().GetMethods(BF).FirstOrDefault(
                    m => m.Name == name && m.GetParameters().Length == args.Length && !m.IsGenericMethod);
                if (mi != null) mi.Invoke(o, args);
            }
            catch (Exception ex)
            {
                Rep.AppendLine("REBUILD_SKIP " + o.GetType().Name + "." + name + " | " + ex.GetType().Name);
            }
        }

        // ------------------------------------------------------------------
        // 真实窗体生命周期
        // ------------------------------------------------------------------
        private static void Handle(string tag, Func<Form> make, Action<Form, string> variants)
        {
            _forms++;
            Form f = null;
            try
            {
                f = make();
            }
            catch (Exception ex)
            {
                _formFail++;
                string msg = ex.GetType().Name + ": " + ex.Message;
                Rep.AppendLine("CONSTRUCT_FAIL tag=" + tag + " | " + msg);
                string[] frames = (ex.StackTrace ?? "").Split('\n');
                for (int i = 0; i < Math.Min(6, frames.Length); i++)
                    Rep.AppendLine("  STACK " + frames[i].Trim());
                Problems.Add(tag + " 构造失败 " + msg);
                return;
            }
            try
            {
                f.StartPosition = FormStartPosition.Manual;
                f.Location = new Point(-3000, -3000);
                f.ShowInTaskbar = false;
                f.Show();
                Application.DoEvents();
                f.PerformLayout();
                Application.DoEvents();
                if (tag == "main_palette") DiagPalette(f, "after_show");
                Rep.AppendLine("");
                Rep.AppendLine("FORM tag=" + tag + " type=" + f.GetType().FullName +
                               " text=" + f.Text + " size=" + f.Width + "x" + f.Height);
                Rep.AppendLine(HostParityLine(f, tag, "StandaloneForm"));
                Shot(f, tag);
                Audit(f, tag);
                if (variants != null) variants(f, tag);
            }
            catch (Exception ex)
            {
                _auditFail++;
                Rep.AppendLine("RENDER_FAIL tag=" + tag + " | " + ex.GetType().Name + ": " + ex.Message);
                Problems.Add(tag + " 渲染/审计异常 " + ex.GetType().Name);
            }
            finally
            {
                try { if (f != null) { f.Hide(); f.Dispose(); } } catch { }
            }
        }

        /// <summary>
        /// V3.57.0 · 双击表头列排序离屏实测：真实调用 ProfileDataEditorForm 的列头双击处理器，
        /// 验证三态循环、SortGlyphDirection、视图排序不改物理数据、0 高程过滤叠加。
        /// </summary>
        private static void ProfileEditorSortVariants(Form f, string tag)
        {
            const string p = "SORT_V357";
            try
            {
                Type t = f.GetType();
                FieldInfo gridField = t.GetField("dgvPoints", BindingFlags.Instance | BindingFlags.NonPublic);
                MethodInfo handler = t.GetMethod("DgvPoints_ColumnHeaderMouseDoubleClick",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                PropertyInfo resultProp = t.GetProperty("ResultData");
                FieldInfo chkField = t.GetField("chkHideZeroElevation", BindingFlags.Instance | BindingFlags.NonPublic);
                FieldInfo statsField = t.GetField("lblStats", BindingFlags.Instance | BindingFlags.NonPublic);
                if (gridField == null || handler == null || resultProp == null || chkField == null || statsField == null)
                    throw new InvalidOperationException("排序接线字段或方法缺失");

                var grid = (DataGridView)gridField.GetValue(f);
                var result = (SectionData)resultProp.GetValue(f);
                var chk = (CheckBox)chkField.GetValue(f);
                var stats = (Label)statsField.GetValue(f);
                var physical = new List<SectionPoint>(result.Points);

                bool allProgrammatic = grid.Columns.Count == 12 &&
                    grid.Columns.Cast<DataGridViewColumn>().All(c => c.SortMode == DataGridViewColumnSortMode.Programmatic);
                if (!allProgrammatic) throw new InvalidOperationException("列 SortMode 非 Programmatic");
                if (!stats.Text.Contains("双击表头")) throw new InvalidOperationException("统计栏缺排序提示");

                Action<int> dbl = col =>
                {
                    var ev = new DataGridViewCellMouseEventArgs(col, -1, 10, 10,
                        new MouseEventArgs(MouseButtons.Left, 2, 10, 10, 0));
                    handler.Invoke(f, new object[] { grid, ev });
                    Application.DoEvents();
                };
                Func<int, double> firstVal = col =>
                {
                    var pt = grid.Rows[0].DataBoundItem as SectionPoint;
                    if (pt == null) throw new InvalidOperationException("首行未绑定 SectionPoint");
                    switch (col)
                    {
                        case 1: return pt.Distance;
                        case 2: return pt.Elevation;
                        default: throw new InvalidOperationException("未覆盖列 " + col);
                    }
                };

                double minElev = physical.Min(x => x.Elevation);
                double maxElev = physical.Max(x => x.Elevation);

                dbl(2);
                if (grid.Columns[2].HeaderCell.SortGlyphDirection != SortOrder.Ascending ||
                    Math.Abs(firstVal(2) - minElev) > 1e-9)
                    throw new InvalidOperationException("高程升序失败");

                dbl(2);
                if (grid.Columns[2].HeaderCell.SortGlyphDirection != SortOrder.Descending ||
                    Math.Abs(firstVal(2) - maxElev) > 1e-9)
                    throw new InvalidOperationException("高程降序失败");

                dbl(2);
                if (grid.Columns[2].HeaderCell.SortGlyphDirection != SortOrder.None ||
                    grid.Columns.Cast<DataGridViewColumn>().Any(c => c.HeaderCell.SortGlyphDirection != SortOrder.None) ||
                    Math.Abs(firstVal(1) - physical[0].Distance) > 1e-9)
                    throw new InvalidOperationException("三态恢复默认失败");

                dbl(7);
                if (grid.Columns[7].HeaderCell.SortGlyphDirection != SortOrder.Ascending ||
                    grid.Columns[2].HeaderCell.SortGlyphDirection != SortOrder.None)
                    throw new InvalidOperationException("换列箭头切换失败");

                chk.Checked = true;
                Application.DoEvents();
                dbl(2);
                var visible = grid.Rows.Cast<DataGridViewRow>()
                    .Where(r => r.Visible && r.DataBoundItem is SectionPoint)
                    .Select(r => (SectionPoint)r.DataBoundItem).ToList();
                for (int i = 1; i < visible.Count; i++)
                    if (visible[i].Elevation < visible[i - 1].Elevation - 1e-9)
                        throw new InvalidOperationException("0高程过滤叠加排序后行序异常");

                if (result.Points.Count != physical.Count)
                    throw new InvalidOperationException("物理点数变化");
                for (int i = 0; i < physical.Count; i++)
                    if (!ReferenceEquals(result.Points[i], physical[i]))
                        throw new InvalidOperationException("物理点序被改动 index=" + i);

                Rep.AppendLine(p + " PASS cols=" + grid.Columns.Count +
                               " visible=" + visible.Count + " physical=" + physical.Count);
            }
            catch (Exception ex)
            {
                _auditFail++;
                string msg = ex.GetType().Name + ": " + ex.Message;
                Rep.AppendLine(p + " FAIL " + msg);
                Problems.Add(tag + " 双击表头排序实测失败 " + msg);
            }
        }

        private static void Shot(Form f, string tag)
        {
            Application.DoEvents();
            f.Invalidate(true);
            Application.DoEvents();
            int bw = f.Width, bh = f.Height;
            int chrome = f.Height - f.ClientSize.Height;
            using (var bmp = new Bitmap(bw, bh))
            {
                f.DrawToBitmap(bmp, new Rectangle(0, 0, bw, bh));
                bmp.Save(Path.Combine(_out, tag + ".png"), ImageFormat.Png);
            }
            _png++;
            Rep.AppendLine("BITMAP tag=" + tag + " form=" + bw + "x" + bh +
                           " client=" + f.ClientSize.Width + "x" + f.ClientSize.Height +
                           " chrome=" + chrome);
            if (chrome < 15 || chrome > 90)
                Problems.Add(tag + " 取景 chrome 异常=" + chrome);
        }

        // ------------------------------------------------------------------
        // 变体：页签 / 0 高程模式
        // ------------------------------------------------------------------
        private static void TabVariants(Form f, string tag)
        {
            var tabs = new List<TabControl>();
            CollectTabControls(f, tabs);
            for (int t = 0; t < tabs.Count; t++)
            {
                TabControl tc = tabs[t];
                for (int i = 0; i < tc.TabPages.Count; i++)
                {
                    try
                    {
                        tc.SelectedIndex = i;
                        Application.DoEvents(); f.PerformLayout(); Application.DoEvents();
                        string t2 = tag + "_tab" + (i + 1);
                        Rep.AppendLine("TAB tag=" + t2 + " name=" + tc.TabPages[i].Text);
                        Shot(f, t2);
                        Audit(f, t2);
                    }
                    catch (Exception ex)
                    {
                        _auditFail++;
                        Problems.Add(tag + " 页签" + (i + 1) + " 异常 " + ex.GetType().Name);
                    }
                }
            }
        }

        private static void ZeroModeVariants(Form f, string tag)
        {
            var combos = new List<ComboBox>();
            Collect(f, c =>
            {
                if (c is ComboBox) combos.Add((ComboBox)c);
                if (c is ToolStrip ts)
                    foreach (ToolStripItem it in ts.Items)
                        if (it is ToolStripControlHost host && host.Control is ComboBox cb) combos.Add(cb);
            });
            ComboBox mode = combos.FirstOrDefault(x => x.Items.Count == 4);
            if (mode == null) return;
            for (int i = 0; i < mode.Items.Count; i++)
            {
                try
                {
                    mode.SelectedIndex = i;
                    Application.DoEvents(); f.Invalidate(true); Application.DoEvents();
                    string t2 = tag + "_mode" + i;
                    Rep.AppendLine("MODE tag=" + t2 + " name=" + mode.Items[i]);
                    Shot(f, t2);
                    Audit(f, t2);
                }
                catch (Exception ex)
                {
                    _auditFail++;
                    Problems.Add(tag + " 模式" + i + " 异常 " + ex.GetType().Name);
                }
            }
        }

        private static void CollectTabControls(Control root, List<TabControl> found)
        {
            if (root is TabControl tc) found.Add(tc);
            foreach (Control c in root.Controls) CollectTabControls(c, found);
        }

        private static void Collect(Control root, Action<Control> visit)
        {
            visit(root);
            foreach (Control c in root.Controls) Collect(c, visit);
        }

        // ------------------------------------------------------------------
        // 控件级审计：越界 / 文字溢出 / 同级压盖 / 表格可见行
        // ------------------------------------------------------------------
        private static void Audit(Form f, string tag)
        {
            var all = new List<Control>();
            Collect(f, all.Add);
            int visible = 0, clip = 0, overflow = 0, overlap = 0, gridRows = -1;
            var details = new List<string>();
            var baselineRows = new List<string>();
            var fontSizes = new SortedSet<string>(StringComparer.Ordinal);
            var colors = new SortedSet<string>(StringComparer.Ordinal);
            int ellipsisIn = 0, ellipsisOut = 0;

            foreach (Control c in all)
            {
                if (c == f || !IsReallyVisible(c) || c.Width <= 0 || c.Height <= 0) continue;
                visible++;
                Control p = c.Parent;
                if (p == null) continue;
                Rectangle r = c.Bounds;
                int pw = p.ClientSize.Width, ph = p.ClientSize.Height;
                if (r.Right > pw + 3 || r.Bottom > ph + 3 || r.X < -3 || r.Y < -3)
                {
                    clip++;
                    if (details.Count < 40)
                        details.Add("CLIP " + Name(c) + " bounds=" + r.X + "," + r.Y + "," + r.Width + "," + r.Height +
                                    " parent=" + pw + "x" + ph);
                }
                if (c is DataGridView dg) gridRows = dg.DisplayedRowCount(true);

                // ---- R0：产品态样式/坐标取证（真实控件树，不用探针仿制图）----
                string fsz = c.Font == null ? "" : c.Font.Name + "|" + c.Font.SizeInPoints.ToString("0.##");
                if (!string.IsNullOrEmpty(fsz)) fontSizes.Add(fsz);
                string fc = ColorHex(c.ForeColor), bc = ColorHex(c.BackColor);
                colors.Add(fc);
                // TabControl/TabPage 的背景由 Windows 视觉样式绘制，读回值不是产品可设置的 token；
                // 不计入主色板统计，避免把 OS 系统灰误判为设计色。
                if (!(c is TabControl) && !(c is TabPage)) colors.Add(bc);
                Point formPt = f.PointToClient(c.PointToScreen(Point.Empty));
                var lab = c as Label;
                bool ellipsis = lab != null && lab.AutoEllipsis;
                bool truncated = false;
                if (lab != null && ellipsis && !string.IsNullOrEmpty(lab.Text))
                {
                    // 多行/自动换行标签不能用单行 MeasureText 判截断，否则高度足够的两行说明会被误报。
                    int lineH = TextRenderer.MeasureText("高", lab.Font).Height;
                    bool wrapped = lab.Text.IndexOf('\n') >= 0 || lab.Height > lineH + 4;
                    if (!wrapped)
                    {
                        Size needE = TextRenderer.MeasureText(lab.Text, lab.Font);
                        truncated = needE.Width > lab.ClientSize.Width - lab.Padding.Horizontal + 6;
                        bool designIn = lab.Text.StartsWith("比例可直接改", StringComparison.Ordinal) ||
                                        lab.Text.StartsWith("0 值点写 pmN", StringComparison.Ordinal) ||
                                        lab.Text.StartsWith("只定 0 值点", StringComparison.Ordinal);
                        if (truncated && designIn) ellipsisIn++;
                        else if (truncated) ellipsisOut++;
                    }
                }
                baselineRows.Add("{\"n\":" + Js(Name(c)) + ",\"k\":" + Js(c.GetType().Name) +
                    ",\"x\":" + formPt.X + ",\"y\":" + formPt.Y +
                    ",\"w\":" + c.Width + ",\"h\":" + c.Height +
                    ",\"f\":" + Js(fsz) + ",\"fc\":" + Js(fc) + ",\"bc\":" + Js(bc) +
                    ",\"e\":" + (ellipsis ? "true" : "false") +
                    ",\"tr\":" + (truncated ? "true" : "false") + "}");

                if (c is Label || c is Button || c is CheckBox || c is RadioButton)
                {
                    string t = c.Text ?? "";
                    if (t.Length == 0) continue;
                    bool autoSize = c is Label lb && lb.AutoSize;
                    Size need = TextRenderer.MeasureText(t, c.Font);
                    int avail = c.ClientSize.Width - c.Padding.Horizontal;
                    if (!autoSize && !ellipsis && need.Width > avail + 6 && avail > 0)
                    {
                        overflow++;
                        if (details.Count < 40)
                            details.Add("TEXT_OVERFLOW " + Name(c) + " need=" + need.Width +
                                        " avail=" + avail + " text=" + t.Replace("\n", " ").Replace("\r", " "));
                    }
                }
            }

            // 同一父容器下的叶子控件互相压盖（排除容器与表格画布）
            foreach (var g in all.Where(x => x.Parent != null).GroupBy(x => x.Parent))
            {
                var leaves = g.Where(x => IsReallyVisible(x) && x.Controls.Count == 0 &&
                                          !(x is PictureBox) && !(x is Panel) &&
                                          x.Width > 0 && x.Height > 0).ToList();
                for (int i = 0; i < leaves.Count; i++)
                    for (int j = i + 1; j < leaves.Count; j++)
                    {
                        Rectangle a = leaves[i].Bounds, b = leaves[j].Bounds;
                        Rectangle inter = Rectangle.Intersect(a, b);
                        if (inter.Width <= 2 || inter.Height <= 2) continue;
                        int minArea = Math.Min(a.Width * a.Height, b.Width * b.Height);
                        if (minArea <= 0 || (double)inter.Width * inter.Height < 0.30 * minArea) continue;
                        overlap++;
                        if (details.Count < 40)
                            details.Add("OVERLAP " + Name(leaves[i]) + " x " + Name(leaves[j]) +
                                        " area=" + inter.Width + "x" + inter.Height);
                    }
            }

            Rep.AppendLine("AUDIT tag=" + tag + " controls=" + all.Count + " visible=" + visible +
                           " clip=" + clip + " textOverflow=" + overflow + " overlap=" + overlap +
                           " gridRows=" + gridRows);
            Rep.AppendLine("VISUAL_BASELINE tag=" + tag + " controls=" + visible +
                           " fontSizes=" + fontSizes.Count + " colors=" + colors.Count +
                           " ellipsisIn=" + ellipsisIn + " ellipsisOut=" + ellipsisOut);
            VisualBaseline[tag] = "{\"form\":\"" + f.Width + "x" + f.Height +
                "\",\"controls\":" + JsonArray(baselineRows) +
                ",\"fontSizes\":" + JsonArray(fontSizes.Select(x => Js(x)).ToList()) +
                ",\"colors\":" + JsonArray(colors.Select(x => Js(x)).ToList()) +
                ",\"ellipsisIn\":" + ellipsisIn + ",\"ellipsisOut\":" + ellipsisOut + "}";
            _ellipsisOut += ellipsisOut;
            foreach (string d in details) Rep.AppendLine("  " + d);
            if (clip > 0 || overflow > 0 || overlap > 0)
            {
                _auditFail++;
                Problems.Add(tag + " clip=" + clip + " textOverflow=" + overflow + " overlap=" + overlap);
            }
        }

        private static bool IsReallyVisible(Control c)
        {
            Control cur = c;
            while (cur != null)
            {
                if (!cur.Visible) return false;
                cur = cur.Parent;
            }
            return true;
        }

        private static string ColorHex(Color c)
        {
            return c.IsEmpty ? "" : c.ToArgb().ToString("X8");
        }

        private static void WriteVisualBaseline()
        {
            var sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine("  \"version\": 1,");
            sb.AppendLine("  \"note\": \"R0 product-state visual baseline; coordinates are form-relative\",");
            bool first = true;
            foreach (var kv in VisualBaseline)
            {
                if (!first) sb.AppendLine(",");
                first = false;
                sb.Append("  " + Js(kv.Key) + ": " + kv.Value);
            }
            sb.AppendLine();
            sb.AppendLine("}");
            File.WriteAllText(Path.Combine(_out, "visual_baseline.json"), sb.ToString(),
                new UTF8Encoding(false));
        }

        private static string Name(Control c)
        {
            string n = string.IsNullOrEmpty(c.Name) ? c.GetType().Name : c.Name;
            string t = (c.Text ?? "").Replace("\n", " ").Replace("\r", " ");
            if (t.Length > 18) t = t.Substring(0, 18);
            return n + "[" + t + "]";
        }

        /// <summary>
        /// V3.60.0 · 渲染条件对账行：把离屏窗体的实际缩放/字体/底色策略写入报告，
        /// 便于与 CAD 内同窗体逐项核对，避免把环境差异误判为源码坐标缺陷。
        /// </summary>
        private static string HostParityLine(Form f, string tag, string hostMode)
        {
            System.Drawing.Font sample = null;
            Action<Control> walk = null;
            walk = c =>
            {
                if (sample == null && c.Font != null && c.Controls.Count == 0) sample = c.Font;
                foreach (Control ch in c.Controls) walk(ch);
            };
            walk(f);
            string fontUnit = sample == null ? "?" : sample.Unit.ToString();
            string fontSpec = sample == null ? "?" : sample.Name + "/" + sample.SizeInPoints.ToString("0.##") + "pt";
            bool pixelLocked = sample != null && sample.Unit == GraphicsUnit.Pixel;
            return "HOST_PARITY tag=" + tag + " mode=" + hostMode +
                   " autoScale=" + f.AutoScaleMode +
                   " autoScaleDim=" + f.AutoScaleDimensions.Width.ToString("0.##") + "x" +
                   f.AutoScaleDimensions.Height.ToString("0.##") +
                   " fontUnit=" + fontUnit + " font=" + fontSpec +
                   " pixelLocked=" + pixelLocked +
                   " backColor=" + f.BackColor.ToArgb().ToString("X8") +
                   " min=" + f.MinimumSize.Width + "x" + f.MinimumSize.Height +
                   " size=" + f.Width + "x" + f.Height;
        }

        /// <summary>
        /// V3.60.0 · CAD 宿主同条件离屏渲染入口。
        /// 完全复刻 MainPaletteHost.cs:140-162 的承载链：
        /// PaletteSet 客户区 → UserControl(AutoScaleMode=None, Surface 底色, MinimumSize=Empty)
        /// → MainPaletteForm(TopLevel=false, Border=None, Dock=Fill, PrepareForPaletteHost)
        /// → _host.Resize 驱动 FitToHostClientSize；按客户区无标题栏取景，与 CAD 内逐像素同条件。
        /// </summary>
        private static int CadHostMode()
        {
            string dir = Path.Combine(_out, "cad_host");
            Directory.CreateDirectory(dir);
            Rep.AppendLine("=== V3.60.0 CAD 宿主同条件离屏渲染 ===");
            Rep.AppendLine("生成时间=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            Rep.AppendLine("宿主链=MainPaletteHost.cs:140-162（PrepareForPaletteHost + LockFontsToBaselinePixels + FitToHostClientSize）");
            Rep.AppendLine("取景=UserControl 客户区 DrawToBitmap（无标题栏 chrome，与 CAD PaletteSet 客户区同口径）");

            try
            {
                var svcAudit = CadSectionTool.Services.SettingsService.Instance;
                string userCfg = svcAudit.ConfigFilePath;
                string auditCfg = Path.Combine(dir, "audit_settings.json");
                if (!string.IsNullOrEmpty(userCfg) && File.Exists(userCfg))
                    File.Copy(userCfg, auditCfg, true);
                svcAudit.ConfigFilePath = auditCfg;
                Rep.AppendLine("SETTINGS_ISOLATION=审计态写入 " + auditCfg + "（不改动本机个人设置）");
            }
            catch (Exception ex)
            {
                Rep.AppendLine("SETTINGS_ISOLATION_FAIL " + ex.GetType().Name + " " + ex.Message);
                File.WriteAllText(Path.Combine(dir, "cad_host_report.txt"), Rep.ToString(), new UTF8Encoding(false));
                Console.Error.WriteLine("FATAL: 配置隔离失败，拒绝继续渲染（避免污染用户设置）: " + ex);
                Environment.Exit(3);
            }

            SeedGeology();
            var sizes = new[]
            {
                Tuple.Create("w400_h814", 400, 814),
                Tuple.Create("w420_h814", 420, 814),
                Tuple.Create("w460_h814", 460, 814),
                Tuple.Create("w490_h814", 490, 814),
                Tuple.Create("w490_h906", 490, 906),
                Tuple.Create("w490_h1040", 490, 1040),
                Tuple.Create("w560_h814", 560, 814)
            };

            var hostRep = new StringBuilder();
            int fail = 0, png = 0;
            foreach (var sz in sizes)
            {
                Form shell = null;
                try
                {
                    MainPaletteForm view = new MainPaletteForm();
                    view.TopLevel = false;
                    view.FormBorderStyle = FormBorderStyle.None;
                    view.Dock = DockStyle.Fill;
                    view.PrepareForPaletteHost();

                    UserControl host = new UserControl
                    {
                        Dock = DockStyle.Fill,
                        AutoScaleMode = AutoScaleMode.None,
                        BackColor = UiDesignTokens.Surface,
                        Margin = Padding.Empty,
                        MinimumSize = Size.Empty
                    };
                    host.Controls.Add(view);

                    shell = new Form
                    {
                        StartPosition = FormStartPosition.Manual,
                        Location = new Point(-3000, -3000),
                        ShowInTaskbar = false,
                        FormBorderStyle = FormBorderStyle.None,
                        AutoScaleMode = AutoScaleMode.None,
                        BackColor = UiDesignTokens.Surface,
                        MinimumSize = Size.Empty
                    };
                    shell.Controls.Add(host);
                    shell.ClientSize = new Size(sz.Item2, sz.Item3);
                    host.Resize += (s, e) => view.FitToHostClientSize(host.ClientSize);
                    view.Visible = true;
                    shell.Show();
                    Application.DoEvents();
                    view.FitToHostClientSize(host.ClientSize);
                    view.Invalidate(true);
                    Application.DoEvents();
                    view.PerformLayout();
                    Application.DoEvents();

                    bool hostOk = view.AutoScaleMode == AutoScaleMode.None &&
                                  view.MinimumSize == Size.Empty &&
                                  view.ClientSize == host.ClientSize &&
                                  view.BackColor == UiDesignTokens.Surface &&
                                  host.AutoScaleMode == AutoScaleMode.None;
                    string parity = HostParityLine(view, "main_palette_host_" + sz.Item1, "PaletteSetHost");
                    Rep.AppendLine(parity);
                    Rep.AppendLine("HOST_FIT tag=" + sz.Item1 + " expected=" + sz.Item2 + "x" + sz.Item3 +
                                   " host=" + host.ClientSize.Width + "x" + host.ClientSize.Height +
                                   " view=" + view.ClientSize.Width + "x" + view.ClientSize.Height +
                                   " ok=" + hostOk);
                    if (!hostOk) { fail++; Problems.Add("CAD 宿主条件不一致 " + sz.Item1); }

                    string pngPath = Path.Combine(dir, "main_palette_host_" + sz.Item1 + ".png");
                    // 由顶层无边框 shell 取景：与原 Shot() 同路径递归绘制子控件树，
                    // Border=None 下 shell 整窗即宿主客户区，无标题栏 chrome。
                    using (var bmp = new Bitmap(shell.Width, shell.Height))
                    {
                        shell.DrawToBitmap(bmp, new Rectangle(0, 0, shell.Width, shell.Height));
                        Color bg = UiDesignTokens.Surface;
                        int ink = 0;
                        for (int yy = 0; yy < bmp.Height; yy += 4)
                            for (int xx = 0; xx < bmp.Width; xx += 4)
                            {
                                Color p = bmp.GetPixel(xx, yy);
                                if (Math.Abs(p.R - bg.R) + Math.Abs(p.G - bg.G) + Math.Abs(p.B - bg.B) > 24)
                                    ink++;
                            }
                        Rep.AppendLine("HOST_INK tag=" + sz.Item1 + " pixels=" + ink);
                        if (ink < 200) { fail++; Problems.Add("CAD 宿主渲染疑似空白 " + sz.Item1); }
                        bmp.Save(pngPath, ImageFormat.Png);
                    }
                    png++;
                    LayoutStress.Check(view, "main_palette_host", sz.Item1, hostRep);
                }
                catch (Exception ex)
                {
                    fail++;
                    Rep.AppendLine("CAD_HOST_FAIL tag=" + sz.Item1 + " " + ex.GetType().Name + ": " + ex.Message);
                }
                finally
                {
                    try { if (shell != null) { shell.Hide(); shell.Dispose(); } } catch { }
                }
            }

            string stressText = hostRep.ToString();
            int issue = 0;
            foreach (string line in stressText.Split('\n'))
                if (line.Contains("ISSUE")) issue++;
            File.WriteAllText(Path.Combine(dir, "cad_host_layout_stress.txt"), stressText, new UTF8Encoding(false));
            Rep.AppendLine("CAD_HOST_PNG=" + png + " FAIL=" + fail + " STRESS_ISSUE=" + issue);
            File.WriteAllText(Path.Combine(dir, "cad_host_report.txt"), Rep.ToString(), new UTF8Encoding(false));
            Console.WriteLine("CAD_HOST_DONE PNG=" + png + " FAIL=" + fail + " STRESS_ISSUE=" + issue);
            return (fail == 0 && issue == 0 && png == sizes.Length) ? 0 : 1;
        }

        /// <summary>全 UI 文本布局压力体检入口：真实 Form 逐页签、默认态与长文本态测量。</summary>
        private static int LayoutStressMode()
        {
            var rep = new StringBuilder();
            rep.AppendLine("=== 全 UI 文本布局压力体检 ===");
            rep.AppendLine("生成时间=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            rep.AppendLine("口径=产品真实 Form 源码 + 真实 GDI+ TextRenderer 测量；离屏、不抢键鼠");
            try
            {
                var svc = CadSectionTool.Services.SettingsService.Instance;
                string auditCfg = Path.Combine(_out, "stress_settings.json");
                if (!string.IsNullOrEmpty(svc.ConfigFilePath) && File.Exists(svc.ConfigFilePath))
                    File.Copy(svc.ConfigFilePath, auditCfg, true);
                svc.ConfigFilePath = auditCfg;
            }
            catch (Exception ex)
            {
                rep.AppendLine("SETTINGS_ISOLATION_FAIL " + ex.Message);
                File.WriteAllText(Path.Combine(_out, "layout_stress_report.txt"), rep.ToString(), new UTF8Encoding(false));
                return 3;
            }

            SeedGeology();
            SectionData data = MakeData();
            PreflightReport preflight = MakePreflight();

            var cases = new List<Tuple<string, Func<Form>>>
            {
                Tuple.Create<string, Func<Form>>("main_palette", () => new MainPaletteForm()),
                Tuple.Create<string, Func<Form>>("settings", () => new SettingsForm(null)),
                Tuple.Create<string, Func<Form>>("preview", () => new PreviewForm(data)),
                Tuple.Create<string, Func<Form>>("geology", () => new GeologyManagerForm()),
                Tuple.Create<string, Func<Form>>("profile_editor", () => new ProfileDataEditorForm(data)),
                Tuple.Create<string, Func<Form>>("add_point", () => new AddPointForm()),
                Tuple.Create<string, Func<Form>>("batch_adjust", () => new BatchAdjustForm()),
                Tuple.Create<string, Func<Form>>("edit_data", () => new EditDataForm(data, ObjectId.Null)),
                Tuple.Create<string, Func<Form>>("batch", () => new BatchForm()),
                Tuple.Create<string, Func<Form>>("batch_progress", () => new BatchProgressForm()),
                Tuple.Create<string, Func<Form>>("collection_options", () => new CollectionOptionsForm()),
                Tuple.Create<string, Func<Form>>("preflight_report", () => new PreflightReportForm(preflight)),
            };

            // 常见状态：比例合理性命中全部 6 类提示时，检查提示区是否垂直截断
            try
            {
                var svcExt = CadSectionTool.Services.SettingsService.Instance;
                int oldX = svcExt.Current.HorizontalScale, oldY = svcExt.Current.VerticalScale;
                svcExt.Current.HorizontalScale = 1333;
                svcExt.Current.VerticalScale = 117;
                using (Form sf = new SettingsForm(null))
                {
                    sf.StartPosition = FormStartPosition.Manual;
                    sf.Location = new Point(-3000, -3000);
                    sf.ShowInTaskbar = false;
                    sf.Show();
                    Application.DoEvents();
                    var cbs = new List<CheckBox>();
                    Action<Control> walk = null;
                    walk = c => { if (c is CheckBox cb) cbs.Add(cb); foreach (Control ch in c.Controls) walk(ch); };
                    walk(sf);
                    foreach (CheckBox cb in cbs)
                        if (cb.Text != null && cb.Text.Contains("边坡 / 滑坡稳定性剖面")) cb.Checked = true;
                    foreach (TabControl tc in sf.Controls.OfType<TabControl>())
                        foreach (TabPage tp in tc.TabPages)
                            if (tp.Text == "图名与比例尺") tc.SelectedTab = tp;
                    Application.DoEvents();
                    LayoutStress.Check(sf, "settings", "advisory6", rep);
                }
                svcExt.Current.HorizontalScale = oldX;
                svcExt.Current.VerticalScale = oldY;
            }
            catch (Exception ex)
            {
                rep.AppendLine("STRESS_EXCEPTION tag=settings phase=advisory6 " + ex.Message);
            }

            int fail = 0;
            foreach (var item in cases)
            {
                Form f = null;
                try
                {
                    f = item.Item2();
                    f.StartPosition = FormStartPosition.Manual;
                    f.Location = new Point(-3000, -3000);
                    f.ShowInTaskbar = false;
                    f.Show();
                    Application.DoEvents();
                    f.PerformLayout();
                    Application.DoEvents();

                    rep.AppendLine("");
                    rep.AppendLine("FORM tag=" + item.Item1 + " size=" + f.Width + "x" + f.Height);
                    LayoutStress.Check(f, item.Item1, "default", rep);
                    // V3.64.0 · 交互态列宽下限体检（模拟拖窄至 1px + 负向对照），
                    // 静态默认态检出不到用户拖动列分隔线造成的裁字。
                    LayoutStress.ColumnWidthFloorCheck(f, item.Item1, rep);

                    if (item.Item1 == "main_palette")
                    {
                        foreach (int w in new[] { 400, 420, 460, 560 })
                        {
                            ResizePalette(f, w, 814);
                            LayoutStress.Check(f, item.Item1, "w" + w, rep);
                        }
                        foreach (int h in new[] { 814, 906, 1040 })
                        {
                            ResizePalette(f, 490, h);
                            LayoutStress.Check(f, item.Item1, "h" + h, rep);
                        }
                        ResizePalette(f, 490, 814);
                    }

                    var tabs = new List<TabControl>();
                    Action<Control> collectTabs = null;
                    collectTabs = c =>
                    {
                        if (c is TabControl tc) tabs.Add(tc);
                        foreach (Control ch in c.Controls) collectTabs(ch);
                    };
                    collectTabs(f);
                    foreach (TabControl tc in tabs)
                    {
                        foreach (TabPage tp in tc.TabPages)
                        {
                            tc.SelectedTab = tp;
                            Application.DoEvents();
                            LayoutStress.Check(f, item.Item1, "tab:" + tp.Text, rep);
                            // V3.64.0 · 地质工具箱 4 页签逐页做交互态拖窄体检（覆盖 4 张表）
                            if (item.Item1 == "geology")
                                LayoutStress.ColumnWidthFloorCheck(
                                    f, item.Item1, rep, "tab:" + tp.Text);
                        }
                    }

                    var restore = LayoutStress.InjectLongText(f);
                    Application.DoEvents();
                    LayoutStress.Check(f, item.Item1, "longtext", rep);
                    foreach (TabControl tc in tabs)
                    {
                        foreach (TabPage tp in tc.TabPages)
                        {
                            tc.SelectedTab = tp;
                            Application.DoEvents();
                            LayoutStress.Check(f, item.Item1, "longtext-tab:" + tp.Text, rep);
                        }
                    }
                    restore();
                }
                catch (Exception ex)
                {
                    fail++;
                    rep.AppendLine("STRESS_EXCEPTION tag=" + item.Item1 + " " + ex.GetType().Name + ": " + ex.Message);
                }
                finally
                {
                    try { if (f != null) { f.Hide(); f.Dispose(); } } catch { }
                }
            }

            int issue = 0;
            foreach (string line in rep.ToString().Split('\n'))
                if (line.Contains("  ISSUE ")) issue++;
            rep.AppendLine("");
            rep.AppendLine("STRESS_FORMS=" + cases.Count + " EXCEPTIONS=" + fail + " STRESS_ISSUE=" + issue);
            File.WriteAllText(Path.Combine(_out, "layout_stress_report.txt"), rep.ToString(), new UTF8Encoding(false));
            Console.WriteLine("LAYOUT_STRESS_DONE FORMS=" + cases.Count + " EXCEPTIONS=" + fail + " STRESS_ISSUE=" + issue);
            return (fail == 0 && issue == 0) ? 0 : 1;
        }
    }
}
