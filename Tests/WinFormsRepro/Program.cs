using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Autodesk.AutoCAD.Geometry;
using CadSectionTool.Core;
using CadSectionTool.UI;

namespace WinFormsRepro
{
    /// <summary>
    /// V3.28.1 功能级验证桩：在 STA 线程实例化 GeologyManagerForm（等价于点击「地质」），
    /// 除「构造不抛异常」外，用反射逐项校验分层表的列定义、只读派生列、数据绑定、
    /// 层厚实时计算与上下分层级联续接，并核对其余三张表与窗口标题。
    /// 仅用于本地验证，不进入交付。
    /// </summary>
    class Program
    {
        static int _pass, _fail;
        static readonly List<string> _lines = new List<string>();

        const BindingFlags BF = BindingFlags.NonPublic | BindingFlags.Instance;

        [STAThread]
        static void Main(string[] args)
        {
            string report = args.Length > 0 ? args[0]
                : Path.Combine(Path.GetTempPath(), "geology_form_functional_report.txt");
            string png = args.Length > 1 ? args[1] : null;
            var t = new Thread(() => Run(report, png));
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            t.Join();
            Environment.ExitCode = _fail > 0 ? 1 : 0;
        }

        static void Emit(string s)
        {
            _lines.Add(s);
            Console.WriteLine(s);
        }

        static void Check(string name, bool ok, string detail = "")
        {
            if (ok) _pass++; else _fail++;
            Emit((ok ? "[PASS] " : "[FAIL] ") + name + (detail.Length > 0 ? " | " + detail : ""));
        }

        static object Field(object o, string name)
        {
            var f = o.GetType().GetField(name, BF);
            return f == null ? null : f.GetValue(o);
        }

        static double Num(object o)
        {
            double v;
            double.TryParse(Convert.ToString(o), NumberStyles.Any, CultureInfo.InvariantCulture, out v);
            return v;
        }

        static void SeedData()
        {
            GeologyStore.ProfileVertices = new List<Point3d>
            {
                new Point3d(0, 0, 560), new Point3d(40, 0, 560),
                new Point3d(80, 0, 560), new Point3d(120, 0, 560),
            };
            GeologyStore.SetTerrain(new List<TerrainNode>
            {
                new TerrainNode(0, 560), new TerrainNode(120, 560),
            });
            GeologyStore.Boreholes = new List<Borehole>
            {
                new Borehole
                {
                    HoleId = "ZK1", CollarMileage = 20, TotalDepth = 80,
                    AutoCollarElevation = true, CollarAzimuth = 90, CollarInclination = 90,
                    Intervals = new List<LithologyInterval>
                    {
                        new LithologyInterval { FromDepth = 0, ToDepth = 30, Code = "Q", Name = "残积土" },
                        new LithologyInterval { FromDepth = 30, ToDepth = 60, Code = "D2l", Name = "灰岩" },
                        new LithologyInterval { FromDepth = 60, ToDepth = 80, Code = "D3m", Name = "白云岩" },
                    }
                },
                new Borehole
                {
                    HoleId = "ZK2", CollarMileage = 70, TotalDepth = 50,
                    AutoCollarElevation = false, CollarZ = 580, CollarAzimuth = 90, CollarInclination = 90,
                    Intervals = new List<LithologyInterval>
                    {
                        new LithologyInterval { FromDepth = 0, ToDepth = 25, Code = "Q", Name = "残积土" },
                        new LithologyInterval { FromDepth = 25, ToDepth = 50, Code = "D2l", Name = "灰岩" },
                    }
                }
            };
            GeologyStore.Attitudes = new List<AttitudeRecord>
            {
                new AttitudeRecord { Id = "A1", Mileage = 50, AutoElevation = true,
                    DipAzimuth = 120, TrueDip = 35, Lithology = "灰岩" }
            };
            GeologyStore.ShowBoreholes = true;
            GeologyStore.ShowAttitudes = true;
            GeologyStore.DetailedBorehole = true;
        }

        static void Run(string reportPath, string pngPath)
        {
            Emit("===== 地质工具箱功能级验证 V3.28.1 =====");
            Emit("时间: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));

            try { SeedData(); }
            catch (Exception ex)
            {
                Check("典型数据准备（剖面/地形/2 钻孔/5 分层/1 产状）", false, ex.ToString());
                Finish(reportPath);
                return;
            }
            Check("典型数据准备（剖面/地形/2 钻孔/5 分层/1 产状）", true);

            Form dlg = null;
            try { dlg = new GeologyManagerForm(); }
            catch (Exception ex)
            {
                Check("点击「地质」→ 构造 GeologyManagerForm 无异常（原 NRE 已消除）", false, ex.ToString());
                Finish(reportPath);
                return;
            }
            Check("点击「地质」→ 构造 GeologyManagerForm 无异常（原 NRE 已消除）", true,
                "含 LoadFromStore / RefreshCounts / RecalcApparentDip / RefreshLegend / 层厚重算");

            using (dlg)
            {
                // ---- 1. 窗口标题版本（本轮修正的可见版本残留） ----
                Check("窗口标题显示 V3.28.1 且不残留 V3.26.0",
                    dlg.Text.Contains("V3.28.1") && !dlg.Text.Contains("V3.26.0"), dlg.Text);

                var grid = Field(dlg, "_gridInterval") as DataGridView;
                var table = Field(dlg, "_tableInterval") as DataTable;
                Check("分层表控件与数据表可通过反射取到", grid != null && table != null);
                if (grid == null || table == null) { Finish(reportPath); return; }

                // ---- 2. 修复点：手动建列 ----
                Check("AutoGenerateColumns=false（列对象构造期即存在，根治 NRE）",
                    !grid.AutoGenerateColumns);

                string[] expected = { "孔号", "自(m)", "至(m)", "岩性代号", "岩性名称", "品位", "层厚(m)" };
                Check("分层表列数 = 7 且与 DataTable 列数一致（无重复自动列）",
                    grid.Columns.Count == 7 && table.Columns.Count == 7,
                    "grid=" + grid.Columns.Count + " table=" + table.Columns.Count);

                bool nameOk = true, propOk = true;
                for (int i = 0; i < expected.Length; i++)
                {
                    if (i >= grid.Columns.Count || i >= table.Columns.Count) { nameOk = false; propOk = false; break; }
                    if (grid.Columns[i].Name != expected[i] || table.Columns[i].ColumnName != expected[i]) nameOk = false;
                    if (grid.Columns[i].DataPropertyName != table.Columns[i].ColumnName) propOk = false;
                }
                Check("7 列名称/顺序严格对齐 DataTable（孔号…层厚(m)）", nameOk,
                    string.Join(" | ", expected));
                Check("每列 DataPropertyName 与 DataTable 列名一致（绑定后不空列）", propOk);

                // ---- 3. 只读派生列 ----
                var thick = grid.Columns["层厚(m)"];
                Check("按名可取到「层厚(m)」列（原崩溃点 Columns[...] 不再是 null）", thick != null);
                if (thick != null)
                {
                    Check("「层厚(m)」为只读派生列 ReadOnly=true", thick.ReadOnly);
                    Check("「层厚(m)」灰底标识正确 (240,244,248)",
                        thick.DefaultCellStyle.BackColor.ToArgb() == Color.FromArgb(240, 244, 248).ToArgb(),
                        thick.DefaultCellStyle.BackColor.ToString());
                }
                bool othersEditable = true;
                foreach (DataGridViewColumn c in grid.Columns)
                    if (c.Name != "层厚(m)" && c.ReadOnly) othersEditable = false;
                Check("其余 6 列均可编辑（未被误设为只读）", othersEditable);

                // ---- 4. 数据绑定与层厚实时计算 ----
                Check("分层表 DataSource 绑定到 _tableInterval", ReferenceEquals(grid.DataSource, table));
                Check("分层数据行数 = 5（ZK1 3 段 + ZK2 2 段）", table.Rows.Count == 5,
                    "rows=" + table.Rows.Count);
                string[] wantThick = { "30.0", "30.0", "20.0", "25.0", "25.0" };
                bool thickOk = table.Rows.Count == 5;
                var gotThick = new List<string>();
                for (int i = 0; i < table.Rows.Count; i++) gotThick.Add(Convert.ToString(table.Rows[i]["层厚(m)"]));
                for (int i = 0; thickOk && i < wantThick.Length; i++)
                    if (gotThick[i] != wantThick[i]) thickOk = false;
                Check("层厚派生值逐行正确 (至−自, F1) = 30/30/20/25/25", thickOk,
                    string.Join(", ", gotThick.ToArray()));
                Emit("[INFO] 构造期 DataGridView 绑定行数 = " + grid.Rows.Count +
                     "（窗体未显示时 BindingContext 未建立，属 WinForms 正常时序；下方第 7 段在真实 Show 态复核可见行）");

                // ---- 5. 级联续接：改第 0 行「至」→ 下一行「自」自动续接 ----
                bool loading = Convert.ToBoolean(Field(dlg, "_loading"));
                bool cascade = Convert.ToBoolean(Field(dlg, "_ivCascade"));
                Check("构造结束后 _loading/_ivCascade 均已复位（不屏蔽用户编辑）",
                    !loading && !cascade);
                var onChanged = dlg.GetType().GetMethod("OnIntervalCellChanged", BF);
                Check("CellValueChanged 处理函数 OnIntervalCellChanged 存在", onChanged != null);
                if (onChanged != null && table.Rows.Count >= 2)
                {
                    table.Rows[0]["至(m)"] = "35.000";   // 等价于用户把 0~30 改成 0~35
                    int toIdx = grid.Columns["至(m)"].Index;
                    try
                    {
                        onChanged.Invoke(dlg, new object[] { grid, new DataGridViewCellEventArgs(toIdx, 0) });
                        double nextFrom = Num(table.Rows[1]["自(m)"]);
                        Check("改「至(m)」→ 同孔下一行「自(m)」级联续接为 35",
                            Math.Abs(nextFrom - 35.0) < 1e-6, "nextFrom=" + nextFrom);
                        double t0 = Num(table.Rows[0]["层厚(m)"]), t1 = Num(table.Rows[1]["层厚(m)"]);
                        Check("级联后层厚实时重算 = 35.0 / 25.0",
                            Math.Abs(t0 - 35.0) < 1e-6 && Math.Abs(t1 - 25.0) < 1e-6,
                            "thick=" + t0 + "/" + t1);
                        Check("级联结束后 _ivCascade 复位（已 finally 释放）",
                            !Convert.ToBoolean(Field(dlg, "_ivCascade")));
                    }
                    catch (Exception ex)
                    {
                        Check("级联逻辑执行不抛异常", false,
                            (ex.InnerException ?? ex).ToString());
                    }
                }

                // ---- 6. 其余三张表构造无损（自动生成列，构造期无按名取列） ----
                string[] gridNames = { "_gridCollar", "_gridAttitude", "_gridSample" };
                string[] tableNames = { "_tableCollar", "_tableAttitude", "_tableSample" };
                string[] labels = { "钻孔孔口表", "产状表", "样品表" };
                for (int i = 0; i < gridNames.Length; i++)
                {
                    var g = Field(dlg, gridNames[i]) as DataGridView;
                    var t = Field(dlg, tableNames[i]) as DataTable;
                    Check(labels[i] + " 控件/数据表存在并完成 DataSource 绑定",
                        g != null && t != null && ReferenceEquals(g.DataSource, t),
                        g != null && t != null ? "rows=" + t.Rows.Count : "null");
                }

                // ---- 7. 显示态：创建窗口句柄后，用户实际可见的行与单元格 ----
                // 构造期（无句柄）DataGridView.Rows 为空属 WinForms 正常时序；
                // 必须再验证「窗体真正显示」时数据可见，避免只证明构造不崩的假阳性。
                try
                {
                    // 必须真正 Show：DataGridView 的 Rows 由 BindingContext / CurrencyManager 填充，
                    // 仅取 Handle 而不进入显示流程，绑定上下文未建立，Rows 仍为 0（验证桩假阳性）。
                    dlg.Show();
                    Application.DoEvents();
                    Check("窗口真正显示无异常（等价用户点击「地质」后的 ShowDialog 显示态）",
                        dlg.Visible && dlg.Handle != IntPtr.Zero);
                    var tabs = Field(dlg, "_tabs") as TabControl;
                    if (tabs != null && tabs.TabPages.Count > 1)
                    {
                        tabs.SelectedIndex = 1;      // 「钻孔 / 分层」页，截图直接对应修复点
                        Application.DoEvents();
                        Check("切换到「钻孔 / 分层」页无异常且分层表可见",
                            tabs.SelectedIndex == 1 && grid.Visible,
                            "page=" + tabs.SelectedTab.Text);
                    }
                    Check("显示态分层表可见行数 = 5（用户能看到 5 段分层）",
                        grid.Rows.Count >= 5, "visibleRows=" + grid.Rows.Count);
                    Check("显示态列数仍为 7（无自动列重复追加）",
                        grid.Columns.Count == 7, "cols=" + grid.Columns.Count);
                    if (grid.Rows.Count >= 1)
                    {
                        object cell = grid.Rows[0].Cells["层厚(m)"].Value;
                        Check("首行「层厚(m)」单元格可见值 = 35.0（级联后实时重算）",
                            Math.Abs(Num(cell) - 35.0) < 1e-6, "cell=" + cell);
                        object hole = grid.Rows[0].Cells["孔号"].Value;
                        Check("首行「孔号」单元格可见值 = ZK1",
                            Convert.ToString(hole) == "ZK1", "cell=" + hole);
                    }
                }
                catch (Exception ex)
                {
                    Check("窗口显示（显示态）无异常", false, ex.ToString());
                }

                // ---- 8. 真实渲染截图（显示态图面证据，窗体仍处于 Show 状态） ----
                if (!string.IsNullOrEmpty(pngPath))
                {
                    try
                    {
                        using (var bmp = new Bitmap(dlg.Width, dlg.Height))
                        {
                            dlg.DrawToBitmap(bmp, new Rectangle(0, 0, dlg.Width, dlg.Height));
                            string dir = Path.GetDirectoryName(Path.GetFullPath(pngPath));
                            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                            bmp.Save(pngPath, System.Drawing.Imaging.ImageFormat.Png);
                        }
                        Check("地质工具箱显示态渲染截图已落盘",
                            File.Exists(pngPath) && new FileInfo(pngPath).Length > 1000, pngPath);
                    }
                    catch (Exception ex)
                    {
                        Check("地质工具箱显示态渲染截图", false, ex.Message);
                    }
                }
            }

            Emit("[INFO] 提交/归并（CommitTables → NormalizeIntervals）由主单测 N1/N2/W1 覆盖；" +
                 "本桩不调用含 MessageBox 的提交路径以免无消息泵线程挂起。");
            Finish(reportPath);
        }

        static void Finish(string reportPath)
        {
            Emit("");
            Emit("===== 结论: " + (_fail == 0 ? "PASS" : "FAIL") +
                 " (PASS=" + _pass + " FAIL=" + _fail + ") =====");
            try
            {
                string dir = Path.GetDirectoryName(Path.GetFullPath(reportPath));
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(reportPath, string.Join("\r\n", _lines.ToArray()) + "\r\n");
                Console.WriteLine("已写入: " + reportPath);
            }
            catch (Exception ex) { Console.WriteLine("报告写入失败: " + ex.Message); }
        }
    }
}
