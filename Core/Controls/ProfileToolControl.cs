using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.DatabaseServices;
using CadSectionTool.Commands;
using CadSectionTool.Utils;
using CadSectionTool.Services;

namespace CadSectionTool.Core
{
    /// <summary>
    /// Palette 中的主 UI 控件：支持调用 QPTEST/QPFULLTEST、反复沙箱测试、进度、日志、取消
    /// 使用 CommandEnded 事件严格等待命令完成
    /// 并提供直接生成剖面（非交互）按钮
    /// </summary>
    public class ProfileToolControl : UserControl
    {
        private Button _btnRunQPTest;
        private Button _btnRunFullTest;
        private Button _btnGenerateDirect;
        private Button _btnSelectExisting;
        private Button _btnStartSandbox;
        private Button _btnCancel;
        private NumericUpDown _numIterations;
        private ProgressBar _progress;
        private TextBox _txtLog;
        private CheckBox _chkEchoCommands;
        private BackgroundWorker _worker;

        // 等待命令完成的超时时间（ms）
        private const int DefaultCommandTimeoutMs = 60_000;

        // 参数面板控件
        private GroupBox _grpParams;
        private NumericUpDown _numMapScale;
        private NumericUpDown _numHScale;
        private NumericUpDown _numVScale;
        private NumericUpDown _numBuffer;
        private CheckBox _chkShowGridParam;
        private Button _btnApplySettings;
        private Button _btnSaveSettings;

        // 新增控件
        private CheckBox _chkBufferPercent;
        private NumericUpDown _numSamplePoints;
        private TextBox _txtProfileLineLayer;
        private TextBox _txtTextStyle;
        private TextBox _txtProfileLinetype;

        public ProfileToolControl()
        {
            InitializeComponent();
            InitializeWorker();
            Log("剖面工具 UI 就绪。");
            LoadSettingsToUI();
        }

        private void InitializeComponent()
        {
            this.Dock = DockStyle.Fill;

            _btnRunQPTest = new Button { Text = "运行 QPTEST (单次)", Width = 160, Left = 8, Top = 8 };
            _btnRunFullTest = new Button { Text = "运行 QPFULLTEST (单次)", Width = 160, Left = 180, Top = 8 };
            _btnGenerateDirect = new Button { Text = "直接生成剖面 (不交互)", Width = 200, Left = 360, Top = 8 };
            _btnSelectExisting = new Button { Text = "选择现有线生成", Width = 160, Left = 580, Top = 8 };
            _btnStartSandbox = new Button { Text = "开始沙箱测试", Width = 160, Left = 8, Top = 44 };
            _btnCancel = new Button { Text = "取消任务", Width = 100, Left = 180, Top = 44, Enabled = false };

            // 参数组
            _grpParams = new GroupBox { Text = "剖面参数", Left = 8, Top = 360, Width = 600, Height = 140 };
            Label lblMap = new Label { Text = "图幅比例 (1:)", Left = 8, Top = 22, Width = 100 };
            _numMapScale = new NumericUpDown { Left = 110, Top = 18, Width = 100, Minimum = 1, Maximum = 1000000, Value = 1000 };
            Label lblH = new Label { Text = "横向比例 (1:)", Left = 220, Top = 22, Width = 100 };
            _numHScale = new NumericUpDown { Left = 320, Top = 18, Width = 100, Minimum = 1, Maximum = 1000000, Value = 1000 };
            Label lblV = new Label { Text = "纵向比例 (1:)", Left = 8, Top = 52, Width = 100 };
            _numVScale = new NumericUpDown { Left = 110, Top = 48, Width = 100, Minimum = 1, Maximum = 1000000, Value = 200 };
            Label lblBuf = new Label { Text = "扫描缓冲 (units)", Left = 220, Top = 52, Width = 100 };
            _numBuffer = new NumericUpDown { Left = 320, Top = 48, Width = 100, Minimum = 0, Maximum = 10000, Value = 10 };
            Label lblProfLayer = new Label { Text = "剖面线图层", Left = 8, Top = 82, Width = 80 };
            _txtProfileLineLayer = new TextBox { Left = 90, Top = 80, Width = 120, Text = "剖面-地形线" };
            Label lblTextStyle = new Label { Text = "文字样式", Left = 220, Top = 82, Width = 80 };
            _txtTextStyle = new TextBox { Left = 300, Top = 80, Width = 120, Text = "Standard" };
            Label lblLinetype = new Label { Text = "剖面线型", Left = 440, Top = 82, Width = 80 };
            _txtProfileLinetype = new TextBox { Left = 520, Top = 80, Width = 80, Text = "Continuous" };

            _chkShowGridParam = new CheckBox { Text = "显示网格", Left = 8, Top = 112, Width = 100 };
            _btnApplySettings = new Button { Text = "应用参数", Left = 220, Top = 108, Width = 100 };
            _btnSaveSettings = new Button { Text = "保存为默认", Left = 340, Top = 108, Width = 100 };

            // 新增控件初始化
            _chkBufferPercent = new CheckBox { Text = "缓冲区值为百分比", Width = 120, Left = 8, Top = 132 };
            _numSamplePoints = new NumericUpDown { Left = 360, Top = 132, Width = 80, Minimum = 1, Maximum = 1000, Value = 10 };
            var lblSamplePoints = new Label { Text = "采样点数", Left = 220, Top = 132, Width = 100 };

            _grpParams.Controls.Add(lblMap);
            _grpParams.Controls.Add(_numMapScale);
            _grpParams.Controls.Add(lblH);
            _grpParams.Controls.Add(_numHScale);
            _grpParams.Controls.Add(lblV);
            _grpParams.Controls.Add(_numVScale);
            _grpParams.Controls.Add(lblBuf);
            _grpParams.Controls.Add(_numBuffer);
            _grpParams.Controls.Add(lblProfLayer);
            _grpParams.Controls.Add(_txtProfileLineLayer);
            _grpParams.Controls.Add(lblTextStyle);
            _grpParams.Controls.Add(_txtTextStyle);
            _grpParams.Controls.Add(lblLinetype);
            _grpParams.Controls.Add(_txtProfileLinetype);
            _grpParams.Controls.Add(_chkShowGridParam);
            _grpParams.Controls.Add(_btnApplySettings);
            _grpParams.Controls.Add(_btnSaveSettings);
            _grpParams.Controls.Add(_chkBufferPercent);
            _grpParams.Controls.Add(lblSamplePoints);
            _grpParams.Controls.Add(_numSamplePoints);

            _numIterations = new NumericUpDown { Left = 360, Top = 44, Width = 80, Minimum = 1, Maximum = 10000, Value = 30 };
            var lblIter = new Label { Text = "迭代次数", Left = 360, Top = 24, Width = 80 };

            _chkEchoCommands = new CheckBox { Text = "命令回显 (Echo)", Left = 460, Top = 44, Checked = true };

            _progress = new ProgressBar { Left = 8, Top = 84, Width = 600, Height = 20 };
            _txtLog = new TextBox { Left = 8, Top = 110, Width = 600, Height = 260, Multiline = true, ScrollBars = ScrollBars.Vertical };

            this.Controls.Add(_btnRunQPTest);
            this.Controls.Add(_btnRunFullTest);
            this.Controls.Add(_btnGenerateDirect);
            this.Controls.Add(_btnSelectExisting);
            this.Controls.Add(_btnStartSandbox);
            this.Controls.Add(_btnCancel);
            this.Controls.Add(_numIterations);
            this.Controls.Add(lblIter);
            this.Controls.Add(_chkEchoCommands);
            this.Controls.Add(_progress);
            this.Controls.Add(_txtLog);
            this.Controls.Add(_grpParams);

            _btnRunQPTest.Click += BtnRunQPTest_Click;
            _btnRunFullTest.Click += BtnRunFullTest_Click;
            _btnGenerateDirect.Click += BtnGenerateDirect_Click;
            _btnSelectExisting.Click += BtnSelectExisting_Click;
            _btnApplySettings.Click += BtnApplySettings_Click;
            _btnSaveSettings.Click += BtnSaveSettings_Click;
            _btnStartSandbox.Click += BtnStartSandbox_Click;
            _btnCancel.Click += BtnCancel_Click;
        }

        private void InitializeWorker()
        {
            _worker = new BackgroundWorker
            {
                WorkerReportsProgress = true,
                WorkerSupportsCancellation = true
            };
            _worker.DoWork += Worker_DoWork;
            _worker.ProgressChanged += Worker_ProgressChanged;
            _worker.RunWorkerCompleted += Worker_RunWorkerCompleted;
        }

        private void BtnRunQPTest_Click(object sender, EventArgs e)
        {
            RunSingleCommandWithWait("QPTEST", DefaultCommandTimeoutMs);
        }

        private void BtnRunFullTest_Click(object sender, EventArgs e)
        {
            RunSingleCommandWithWait("QPFULLTEST", DefaultCommandTimeoutMs);
        }

        private void BtnStartSandbox_Click(object sender, EventArgs e)
        {
            if (_worker.IsBusy)
            {
                MessageBox.Show("已有任务在运行，请先取消。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            int iterations = (int)_numIterations.Value;
            _progress.Value = 0;
            _progress.Maximum = iterations;
            _btnStartSandbox.Enabled = false;
            _btnCancel.Enabled = true;
            _txtLog.Clear();
            Log($"开始沙箱测试：{iterations} 次（严格等待命令完成）。");

            _worker.RunWorkerAsync(new SandboxArgs
            {
                Iterations = iterations,
                UseFullTest = false,
                EchoCommands = _chkEchoCommands.Checked,
                CommandTimeoutMs = DefaultCommandTimeoutMs
            });
        }

        private void BtnCancel_Click(object sender, EventArgs e)
        {
            if (_worker.IsBusy)
            {
                _worker.CancelAsync();
                Log("取消请求已发送，等待任务停止...");
                _btnCancel.Enabled = false;
            }
        }

        /// <summary>
        /// 发送命令并使用 CommandEnded 事件严格等待命令完成
        /// </summary>
        private void RunSingleCommandWithWait(string command, int timeoutMs)
        {
            var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
            if (doc == null)
            {
                MessageBox.Show("未检测到活动图形文档。", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            Log($"准备执行命令：{command}（等待完成，超时 {timeoutMs} ms）");

            bool finished = RunCommandAndWait(doc, command, timeoutMs, out string resultReason);

            Log($"命令 {command} 完成状态：{(finished ? "已完成" : "未完成")}. 说明：{resultReason}");
            if (!finished)
            {
                MessageBox.Show($"命令 {command} 未在 {timeoutMs}ms 内完成：{resultReason}", "超时/错误", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void Worker_DoWork(object sender, DoWorkEventArgs e)
        {
            var args = e.Argument as SandboxArgs;
            int iters = args?.Iterations ?? 1;
            for (int i = 0; i < iters; i++)
            {
                if (_worker.CancellationPending)
                {
                    e.Cancel = true;
                    return;
                }

                string cmd = args.UseFullTest ? "QPFULLTEST" : "QPTEST";
                try
                {
                    _worker.ReportProgress(i, $"第 {i + 1}/{iters} 次：发送 {cmd} ...");

                    var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
                    if (doc == null)
                    {
                        _worker.ReportProgress(i, "未检测到活动文档，终止测试。");
                        e.Cancel = true;
                        return;
                    }

                    bool ok = RunCommandAndWait(doc, cmd, args.CommandTimeoutMs, out string reason);

                    _worker.ReportProgress(i + 1, $"第 {i + 1}/{iters} 次：命令 {(ok ? "成功完成" : "未完成/超时")}, 说明：{reason}");

                    if (!ok && _worker.CancellationPending)
                    {
                        e.Cancel = true;
                        return;
                    }
                }
                catch (Exception ex)
                {
                    _worker.ReportProgress(i, $"第 {i + 1}/{iters} 次出现异常：{ex.Message}");
                }
            }
        }

        private void Worker_ProgressChanged(object sender, ProgressChangedEventArgs e)
        {
            try
            {
                int pr = Math.Min(_progress.Maximum, Math.Max(0, e.ProgressPercentage));
                if (pr > 0) _progress.Value = pr;
                if (e.UserState is string msg)
                {
                    Log(msg);
                }
            }
            catch { }
        }

        private void Worker_RunWorkerCompleted(object sender, RunWorkerCompletedEventArgs e)
        {
            if (e.Cancelled)
            {
                Log("沙箱测试已取消。");
            }
            else if (e.Error != null)
            {
                Log($"沙箱测试发生错误：{e.Error.Message}");
            }
            else
            {
                Log("沙箱测试完成。");
            }

            _btnStartSandbox.Enabled = true;
            _btnCancel.Enabled = false;
        }

        private void Log(string msg)
        {
            try
            {
                string line = $"[{DateTime.Now:HH:mm:ss}] {msg}";
                // 本地 UI
                _txtLog.AppendText(line + Environment.NewLine);
                // 同步记录到项目日志
                Utils.Logger.Info(msg);
            }
            catch { }
        }

        /// <summary>
        /// 使用 Document.Editor.CommandEnded 事件等待指定命令结束。
        /// 返回 true 表示在超时内检测到命令结束，false 表示超时或被取消。
        /// out reason 包含结束/超时/取消的简短说明。
        /// </summary>
        private bool RunCommandAndWait(Document doc, string command, int timeoutMs, out string reason)
        {
            if (doc == null)
            {
                reason = "Document 为 null";
                return false;
            }

            var editor = doc.Editor;
            if (editor == null)
            {
                reason = "Editor 为 null";
                return false;
            }

            // 使用 ManualResetEventSlim 在当前线程等待
            using (var mre = new ManualResetEventSlim(false))
            {
                bool ended = false;
                string endedCmdName = null;

                // 使用 Document.CommandEnded 来监听命令结束
                CommandEventHandler handler = (sender, args) =>
                {
                    try
                    {
                        endedCmdName = args.GlobalCommandName;
                        // 全局命令名可能与我们发送的名称一致（忽略大小写）
                        if (!string.IsNullOrEmpty(endedCmdName) && string.Equals(endedCmdName, command, StringComparison.OrdinalIgnoreCase))
                        {
                            ended = true;
                            mre.Set();
                        }
                    }
                    catch { }
                };

                try
                {
                    // 订阅事件
                    doc.CommandEnded += handler;

                    // 发送命令（末尾空格或回车确保命令进入队列）
                    doc.SendStringToExecute(command + " ", _chkEchoCommands.Checked, false, false);
                    Log($"已发送命令 '{command}'，等待 CommandEnded 事件...");

                    int waited = 0;
                    int waitStep = 100; // ms
                    while (waited < timeoutMs)
                    {
                        // 如果调用者请求取消（BackgroundWorker），中止等待
                        if (_worker != null && _worker.CancellationPending)
                        {
                            reason = "已取消";
                            return false;
                        }

                        // 等待短时间，避免阻塞过长
                        if (mre.Wait(waitStep))
                        {
                            break;
                        }
                        waited += waitStep;
                    }

                    if (ended)
                    {
                        reason = $"检测到命令结束：{endedCmdName}";
                        return true;
                    }
                    else
                    {
                        reason = $"超时（{timeoutMs} ms）未检测到命令结束";
                        return false;
                    }
                }
                catch (Exception ex)
                {
                    reason = $"运行异常：{ex.Message}";
                    return false;
                }
                finally
                {
                    try
                    {
                        // 取消订阅以免泄露
                        doc.CommandEnded -= handler;
                    }
                    catch { }
                }
            }
        }

        private void BtnGenerateDirect_Click(object sender, EventArgs e)
        {
            try
            {
                var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
                if (doc == null)
                {
                    MessageBox.Show("未检测到活动图形文档。", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }

                var ed = doc.Editor;
                // 让用户在图形窗口选择插入点
                PromptPointOptions ppo = new PromptPointOptions("\n请指定剖面图插入位置（左下角点）:");
                PromptPointResult ppr = ed.GetPoint(ppo);
                if (ppr.Status != PromptStatus.OK)
                {
                    Log("用户取消了插入点选择。");
                    return;
                }

                Point3d insertPt = ppr.Value;

                Log($"开始直接生成剖面：插入点=({insertPt.X:F2},{insertPt.Y:F2})...");

                // 使用文档锁保证对数据库的安全访问
                using (DocumentLock dl = doc.LockDocument())
                {
                    bool ok = SectionToolCommand.GenerateProfileDirect(doc, insertPt, out string msg);
                    if (ok)
                    {
                        Log("直接生成成功：" + msg);
                        try { doc.Editor.Regen(); } catch { }
                    }
                    else
                    {
                        Log("直接生成失败：" + msg);
                        MessageBox.Show("生成失败：" + msg, "错误", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                }
            }
            catch (Exception ex)
            {
                Log("直接生成异常：" + ex.Message);
            }
        }

        private void BtnSelectExisting_Click(object sender, EventArgs e)
        {
            try
            {
                var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
                if (doc == null)
                {
                    MessageBox.Show("未检测到活动图形文档。", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }

                var ed = doc.Editor;

                PromptEntityOptions peo = new PromptEntityOptions("\n请选择一条线或多段线作为剖面线:");
                peo.SetRejectMessage("只能选择 Line、Polyline、Polyline3d、Arc、Circle 或 Spline。\n");
                peo.AddAllowedClass(typeof(Line), true);
                peo.AddAllowedClass(typeof(Polyline), true);
                peo.AddAllowedClass(typeof(Polyline3d), true);
                peo.AddAllowedClass(typeof(Arc), true);
                peo.AddAllowedClass(typeof(Circle), true);
                peo.AddAllowedClass(typeof(Spline), true);

                PromptEntityResult per = ed.GetEntity(peo);
                if (per.Status != PromptStatus.OK)
                {
                    Log("用户未选择实体或已取消。");
                    return;
                }

                List<Point3d> vertices = new List<Point3d>();
                Database db = doc.Database;

                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    Entity ent = tr.GetObject(per.ObjectId, OpenMode.ForRead) as Entity;

                    // 提取顶点或按采样生成顶点
                    int sampleCount = SettingsService.Instance.Current.SamplePointsPerCurve;

                    if (ent is Line line)
                    {
                        vertices.Add(line.StartPoint);
                        vertices.Add(line.EndPoint);
                    }
                    else if (ent is Polyline pline)
                    {
                        vertices = CadSectionTool.Utils.GeometryHelper.GetPolylineVertices(pline);
                    }
                    else if (ent is Polyline3d pl3d)
                    {
                        foreach (ObjectId vid in pl3d)
                        {
                            var v = tr.GetObject(vid, OpenMode.ForRead) as PolylineVertex3d;
                            if (v != null) vertices.Add(v.Position);
                        }
                    }
                    else if (ent is Arc arc)
                    {
                        int n = Math.Max(2, sampleCount);
                        double start = arc.StartAngle;
                        double end = arc.EndAngle;
                        double delta = end - start;
                        if (delta <= 0) delta += Math.PI * 2;
                        for (int i = 0; i < n; i++)
                        {
                            double ang = start + delta * i / (n - 1);
                            double x = arc.Center.X + arc.Radius * Math.Cos(ang);
                            double y = arc.Center.Y + arc.Radius * Math.Sin(ang);
                            vertices.Add(new Point3d(x, y, arc.Center.Z));
                        }
                    }
                    else if (ent is Circle cir)
                    {
                        int n = Math.Max(4, sampleCount);
                        for (int i = 0; i < n; i++)
                        {
                            double ang = 2 * Math.PI * i / n;
                            double x = cir.Center.X + cir.Radius * Math.Cos(ang);
                            double y = cir.Center.Y + cir.Radius * Math.Sin(ang);
                            vertices.Add(new Point3d(x, y, cir.Center.Z));
                        }
                    }
                    else if (ent is Spline spline)
                    {
                        int n = Math.Max(4, sampleCount);
                        double start = spline.StartParam;
                        double end = spline.EndParam;
                        for (int i = 0; i < n; i++)
                        {
                            double p = start + (end - start) * i / (n - 1);
                            try { vertices.Add(spline.GetPointAtParameter(p)); } catch { }
                        }
                    }
                    else if (ent is Curve curve)
                    {
                        // 通用曲线采样
                        int n = Math.Max(4, sampleCount);
                        double start = curve.StartParam;
                        double end = curve.EndParam;
                        for (int i = 0; i < n; i++)
                        {
                            double p = start + (end - start) * i / (n - 1);
                            try { vertices.Add(curve.GetPointAtParameter(p)); } catch { }
                        }
                    }
                    else
                    {
                        Log("选中的实体类型不受支持。仅支持 Line、Polyline、Polyline3d、Arc、Circle、Spline。");
                        tr.Abort();
                        return;
                    }

                    tr.Commit();
                }

                if (vertices == null || vertices.Count < 2)
                {
                    MessageBox.Show("选定实体顶点不足，无法生成剖面。", "错误", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                // 构建剖面数据并扫描等高线
                SectionData sectionData = new SectionData(vertices);
                Log($"已定义剖面线：顶点数={sectionData.ProfileVertices.Count}, 总长度={sectionData.TotalLength:F2}");

                // 计算扫描缓冲
                var s = SettingsService.Instance.Current;
                double buf = s.BufferAsPercent ? (s.BufferPercent / 100.0) * sectionData.TotalLength : s.ScanBufferUnits;

                Extents3d scanExt = CadSectionTool.Utils.GeometryHelper.GetExtents(vertices, buf);
                ContourScanner scanner = new ContourScanner(db);
                scanner.IgnoreZeroElevation = true;
                var contours = scanner.ScanInExtents(scanExt);

                Log($"扫描到等高线: 总计={scanner.TotalScannedCount}, 有效={scanner.ValidCount}, 无高程={scanner.NoElevationCount}");

                if (contours == null || contours.Count == 0)
                {
                    MessageBox.Show("未发现等高线，无法生成剖面。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                IntersectionCalculator calc = new IntersectionCalculator();
                calc.RemoveZeroElevation = true;
                calc.MaxIntersectionCount = 10000;

                List<SectionPoint> points = calc.Calculate(sectionData, contours);
                sectionData.ClearPoints();
                sectionData.AddPoints(points);

                Log($"计算交点完成：有效交点={sectionData.PointCount}");

                if (sectionData.PointCount < 2)
                {
                    MessageBox.Show("交点不足2个，无法生成剖面。", "错误", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                // 保存到命令缓存
                CadSectionTool.Commands.SectionToolCommand.SaveCurrentSectionData(doc, sectionData);

                // 让用户选择插入点（可取消，使用默认）
                PromptPointOptions ppo = new PromptPointOptions("\n请选择剖面图插入位置，或按 Enter 使用默认位置:");
                ppo.AllowNone = true;
                PromptPointResult ppr = doc.Editor.GetPoint(ppo);
                Point3d insertPt;
                if (ppr.Status == PromptStatus.OK)
                {
                    insertPt = ppr.Value;
                }
                else
                {
                    // 默认插入点：起点下方一定偏移
                    insertPt = new Point3d(vertices[0].X, vertices[0].Y - 200.0, 0);
                }

                Log($"准备生成剖面，插入点=({insertPt.X:F2},{insertPt.Y:F2})");

                // 获取样式设置
                var settings = SettingsService.Instance.Current;

                // 用事务生成剖面图
                using (DocumentLock dl = doc.LockDocument())
                {
                    bool success = Core.TransactionHelper.ExecuteInTransaction(db, (tr, database) =>
                    {
                        ProfileGenerator gen = new ProfileGenerator(db, sectionData, settings, insertPt);
                        gen.Generate(tr);
                        return true;
                    });

                    if (success)
                    {
                        Log("剖面图生成成功。请检查图形。完成后可在面板或命令行查看日志。");
                        try { doc.Editor.Regen(); } catch { }
                    }
                    else
                    {
                        MessageBox.Show("剖面图生成失败，事务已回滚。请查看日志。", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        Log("剖面图生成失败，事务已回滚。");
                    }
                }
            }
            catch (System.Exception ex)
            {
                Log("选择现有线生成过程出错：" + ex.Message);
            }
        }

        private void BtnApplySettings_Click(object sender, EventArgs e)
        {
            try
            {
                var s = Services.SettingsService.Instance.Current;
                s.MapScale = (int)_numMapScale.Value;
                s.HorizontalScale = (int)_numHScale.Value;
                s.VerticalScale = (int)_numVScale.Value;
                s.ShowGridLines = _chkShowGridParam.Checked;
                // buffer value
                s.BufferAsPercent = _chkBufferPercent.Checked;
                if (s.BufferAsPercent)
                    s.BufferPercent = (double)_numBuffer.Value;
                else
                    s.ScanBufferUnits = (double)_numBuffer.Value;

                // sample points
                s.SamplePointsPerCurve = (int)_numSamplePoints.Value;

                // style settings
                s.ProfileLineLayer = _txtProfileLineLayer.Text;
                s.TextLayer = s.TextLayer; // keep existing text layer
                s.TextStyleName = _txtTextStyle.Text;
                s.ProfileLineLinetype = _txtProfileLinetype.Text;

                Log("参数已应用到当前会话。");
            }
            catch (System.Exception ex)
            {
                Log("应用参数失败：" + ex.Message);
            }
        }

        private void BtnSaveSettings_Click(object sender, EventArgs e)
        {
            try
            {
                var s = Services.SettingsService.Instance.Current;
                s.MapScale = (int)_numMapScale.Value;
                s.HorizontalScale = (int)_numHScale.Value;
                s.VerticalScale = (int)_numVScale.Value;
                s.ShowGridLines = _chkShowGridParam.Checked;
                s.BufferAsPercent = _chkBufferPercent.Checked;
                if (s.BufferAsPercent)
                    s.BufferPercent = (double)_numBuffer.Value;
                else
                    s.ScanBufferUnits = (double)_numBuffer.Value;
                s.SamplePointsPerCurve = (int)_numSamplePoints.Value;
                s.ProfileLineLayer = _txtProfileLineLayer.Text;
                s.TextStyleName = _txtTextStyle.Text;
                s.ProfileLineLinetype = _txtProfileLinetype.Text;

                bool ok = Services.SettingsService.Instance.Save();
                if (ok) Log("参数已保存为默认设置。");
                else Log("保存参数失败。");
            }
            catch (System.Exception ex)
            {
                Log("保存参数失败：" + ex.Message);
            }
        }

        // 在控件创建后可调用此方法加载当前配置到UI
        private void LoadSettingsToUI()
        {
            try
            {
                var s = Services.SettingsService.Instance.Current;
                if (s == null) return;
                _numMapScale.Value = Math.Max(_numMapScale.Minimum, Math.Min(_numMapScale.Maximum, s.MapScale));
                _numHScale.Value = Math.Max(_numHScale.Minimum, Math.Min(_numHScale.Maximum, s.HorizontalScale));
                _numVScale.Value = Math.Max(_numVScale.Minimum, Math.Min(_numVScale.Maximum, s.VerticalScale));
                _chkShowGridParam.Checked = s.ShowGridLines;
                // buffer
                _chkBufferPercent.Checked = s.BufferAsPercent;
                if (s.BufferAsPercent)
                    _numBuffer.Value = (decimal)s.BufferPercent;
                else
                    _numBuffer.Value = (decimal)s.ScanBufferUnits;
                _numSamplePoints.Value = Math.Max(_numSamplePoints.Minimum, Math.Min(_numSamplePoints.Maximum, s.SamplePointsPerCurve));
                _txtProfileLineLayer.Text = s.ProfileLineLayer;
                _txtTextStyle.Text = s.TextStyleName;
                _txtProfileLinetype.Text = s.ProfileLineLinetype;
            }
            catch { }
        }

        private class SandboxArgs
        {
            public int Iterations { get; set; }
            public bool UseFullTest { get; set; }
            public bool EchoCommands { get; set; }
            public int CommandTimeoutMs { get; set; }
        }
    }
}
