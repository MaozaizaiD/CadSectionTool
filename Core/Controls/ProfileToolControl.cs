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
    /// Palette中的UI控件，支持测试命令、直接生成、选择已有线等操作
    /// 使用CommandEnded事件精细等待命令完成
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

        // 参数控件
        private GroupBox _grpParams;
        private NumericUpDown _numMapScale;
        private NumericUpDown _numHScale;
        private NumericUpDown _numVScale;
        private NumericUpDown _numBuffer;
        private CheckBox _chkShowGridParam;
        private Button _btnApplySettings;
        private Button _btnSaveSettings;

        // 扩展控件
        private CheckBox _chkBufferPercent;
        private NumericUpDown _numSamplePoints;
        private TextBox _txtProfileLineLayer;
        private TextBox _txtTextStyle;
        private TextBox _txtProfileLinetype;

        public ProfileToolControl()
        {
            InitializeComponent();
            InitializeWorker();
            Log("剖面工具 UI 已加载");
            LoadSettingsToUI();
        }

        private void InitializeComponent()
        {
            this.Dock = DockStyle.Fill;

            _btnRunQPTest = new Button { Text = "运行 QPTEST (生成测试)", Width = 160, Left = 8, Top = 8 };
            _btnRunFullTest = new Button { Text = "运行 QPFULLTEST (完整)", Width = 160, Left = 180, Top = 8 };
            _btnGenerateDirect = new Button { Text = "打开主面板（选线/出图）", Width = 200, Left = 360, Top = 8 };
            _btnSelectExisting = new Button { Text = "打开主面板（已有线）", Width = 160, Left = 580, Top = 8 };
            _btnStartSandbox = new Button { Text = "开始沙盒测试", Width = 160, Left = 8, Top = 44 };
            _btnCancel = new Button { Text = "取消运行", Width = 100, Left = 180, Top = 44, Enabled = false };

            // 参数区
            _grpParams = new GroupBox { Text = "参数配置（只读 · 请在设置窗修改）", Left = 8, Top = 360, Width = 600, Height = 140 };
            Label lblMap = new Label { Text = "图纸比例 (1:)", Left = 8, Top = 22, Width = 100 };
            _numMapScale = new NumericUpDown { Left = 110, Top = 18, Width = 100, Minimum = 1, Maximum = 1000000, Value = 1000 };
            Label lblH = new Label { Text = "横向比例 (1:)", Left = 220, Top = 22, Width = 100 };
            _numHScale = new NumericUpDown { Left = 320, Top = 18, Width = 100, Minimum = 1, Maximum = 1000000, Value = 1000 };
            Label lblV = new Label { Text = "纵向比例 (1:)", Left = 8, Top = 52, Width = 100 };
            _numVScale = new NumericUpDown { Left = 110, Top = 48, Width = 100, Minimum = 1, Maximum = 1000000, Value = 1000 };
            Label lblBuf = new Label { Text = "扫描缓冲 (units)", Left = 220, Top = 52, Width = 100 };
            _numBuffer = new NumericUpDown { Left = 320, Top = 48, Width = 100, Minimum = 0, Maximum = 10000, Value = 10 };
            Label lblProfLayer = new Label { Text = "剖面线图层", Left = 8, Top = 82, Width = 80 };
            _txtProfileLineLayer = new TextBox { Left = 90, Top = 80, Width = 120, Text = "剖面-地形线" };
            Label lblTextStyle = new Label { Text = "文字样式", Left = 220, Top = 82, Width = 80 };
            _txtTextStyle = new TextBox { Left = 300, Top = 80, Width = 120, Text = "Standard" };
            Label lblLinetype = new Label { Text = "剖面线型", Left = 440, Top = 82, Width = 80 };
            _txtProfileLinetype = new TextBox { Left = 520, Top = 80, Width = 80, Text = "Continuous" };

            _chkShowGridParam = new CheckBox { Text = "显示网格", Left = 8, Top = 112, Width = 100 };
            _btnApplySettings = new Button { Text = "打开设置", Left = 220, Top = 108, Width = 100 };
            _btnSaveSettings = new Button { Text = "打开设置（参数）", Left = 340, Top = 108, Width = 100 };

            // 扩展控件初始化
            _chkBufferPercent = new CheckBox { Text = "缓冲值设为百分比", Width = 120, Left = 8, Top = 132 };
            _numSamplePoints = new NumericUpDown { Left = 360, Top = 132, Width = 80, Minimum = 1, Maximum = 1000, Value = 10 };
            var lblSamplePoints = new Label { Text = "曲线采样数", Left = 220, Top = 132, Width = 100 };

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

            _chkEchoCommands = new CheckBox { Text = "回显命令 (Echo)", Left = 460, Top = 44, Checked = true };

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
            // A1 · 参数区只读：唯一可写入口是主面板【设置】→「采集参数」。
            _numMapScale.Enabled = false;
            _numHScale.Enabled = false;
            _numVScale.Enabled = false;
            _numBuffer.Enabled = false;
            _numSamplePoints.Enabled = false;
            _txtProfileLineLayer.Enabled = false;
            _txtTextStyle.Enabled = false;
            _txtProfileLinetype.Enabled = false;
            _chkShowGridParam.Enabled = false;
            _chkBufferPercent.Enabled = false;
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
#if DEBUG
            RunSingleCommandWithWait("QPTEST", DefaultCommandTimeoutMs);
#else
            MessageBox.Show("测试等高线命令只在 Debug 构建中注册，交付版本不向当前图纸写入测试数据。",
                "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
#endif
        }

        private void BtnRunFullTest_Click(object sender, EventArgs e)
        {
#if DEBUG
            RunSingleCommandWithWait("QPFULLTEST", DefaultCommandTimeoutMs);
#else
            MessageBox.Show("完整流程测试只在 Debug 构建中可用，交付版本不向当前图纸写入测试数据。",
                "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
#endif
        }

        private void BtnStartSandbox_Click(object sender, EventArgs e)
        {
#if !DEBUG
            MessageBox.Show("沙盒循环测试依赖 Debug 构建中的 QPTEST 命令，交付版本不提供。",
                "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
#else
            if (_worker.IsBusy)
            {
                MessageBox.Show("测试正在运行中，请先取消", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            int iterations = (int)_numIterations.Value;
            _progress.Value = 0;
            _progress.Maximum = iterations;
            _btnStartSandbox.Enabled = false;
            _btnCancel.Enabled = true;
            _txtLog.Clear();
            Log($"开始沙盒测试：{iterations} 次，精细等待命令完成...");

            _worker.RunWorkerAsync(new SandboxArgs
            {
                Iterations = iterations,
                UseFullTest = false,
                EchoCommands = _chkEchoCommands.Checked,
                CommandTimeoutMs = DefaultCommandTimeoutMs
            });
#endif
        }

        private void BtnCancel_Click(object sender, EventArgs e)
        {
            if (_worker.IsBusy)
            {
                _worker.CancelAsync();
                Log("取消已发送，等待任务停止...");
                _btnCancel.Enabled = false;
            }
        }

        /// <summary>
        /// 执行命令并使用CommandEnded事件精细等待命令完成
        /// </summary>
        private void RunSingleCommandWithWait(string command, int timeoutMs)
        {
            var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
            if (doc == null)
            {
                MessageBox.Show("未检测到活动图纸文档", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            Log($"准备执行命令：{command}，等待完成，超时 {timeoutMs} ms...");

            bool finished = RunCommandAndWait(doc, command, timeoutMs, _chkEchoCommands.Checked, out string resultReason);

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
                    _worker.ReportProgress(i, $"第 {i + 1}/{iters} 次，执行 {cmd} ...");

                    var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
                    if (doc == null)
                    {
                        _worker.ReportProgress(i, "未检测到活动文档，终止测试。");
                        e.Cancel = true;
                        return;
                    }

                    bool ok = RunCommandAndWait(doc, cmd, args.CommandTimeoutMs, args.EchoCommands, out string reason);

                    _worker.ReportProgress(i + 1, $"第 {i + 1}/{iters} 次，执行 {(ok ? "成功完成" : "未完成/超时")}, 说明：{reason}");

                    if (!ok || _worker.CancellationPending)
                    {
                        e.Cancel = true;
                        return;
                    }
                }
                catch (Exception ex)
                {
                    _worker.ReportProgress(i, $"第 {i + 1}/{iters} 次发生异常：{ex.Message}");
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
            catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug("已忽略非关键异常：" + ignoredEx.Message); }
        }

        private void Worker_RunWorkerCompleted(object sender, RunWorkerCompletedEventArgs e)
        {
            if (e.Cancelled)
            {
                Log("沙盒测试已取消。");
            }
            else if (e.Error != null)
            {
                Log($"沙盒测试发生错误：{e.Error.Message}");
            }
            else
            {
                Log("沙盒测试完成。");
            }

            _btnStartSandbox.Enabled = true;
            _btnCancel.Enabled = false;
        }

        private void Log(string msg)
        {
            string line = $"[{DateTime.Now:HH:mm:ss}] {msg}";
            // 工作线程也会调用 Log；统一 marshal 到 UI 线程，避免跨线程控件访问。
            Utils.Logger.Info(msg);
            CadSectionTool.UI.AcadDialogHelper.SafeInvoke(_txtLog,
                () => _txtLog.AppendText(line + Environment.NewLine));
        }

        /// <summary>
        /// 使用Document.Editor.CommandEnded事件等待指定命令完成
        /// </summary>
        private bool RunCommandAndWait(Document doc, string command, int timeoutMs, bool echoCommands, out string reason)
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

            using (var mre = new ManualResetEventSlim(false))
            {
                bool ended = false;
                string endedCmdName = null;

                CommandEventHandler handler = (sender, args) =>
                {
                    try
                    {
                        endedCmdName = args.GlobalCommandName;
                        if (!string.IsNullOrEmpty(endedCmdName) && string.Equals(endedCmdName, command, StringComparison.OrdinalIgnoreCase))
                        {
                            ended = true;
                            mre.Set();
                        }
                    }
                    catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug("已忽略非关键异常：" + ignoredEx.Message); }
                };

                try
                {
                    doc.CommandEnded += handler;

                    doc.SendStringToExecute(command + " ", echoCommands, false, false);
                    Log($"已发送命令 '{command}'，等待 CommandEnded 事件...");

                    int waited = 0;
                    int waitStep = 100;
                    while (waited < timeoutMs)
                    {
                        if (_worker != null && _worker.CancellationPending)
                        {
                            reason = "已取消";
                            return false;
                        }

                        if (mre.Wait(waitStep))
                        {
                            break;
                        }
                        waited += waitStep;
                    }

                    if (ended)
                    {
                        reason = $"检测到命令完成：{endedCmdName}";
                        return true;
                    }
                    else
                    {
                        reason = $"超时（{timeoutMs} ms），未检测到命令完成";
                        return false;
                    }
                }
                catch (Exception ex)
                {
                    reason = $"执行异常：{ex.Message}";
                    return false;
                }
                finally
                {
                    try { doc.CommandEnded -= handler; } catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug("已忽略非关键异常：" + ignoredEx.Message); }
                }
            }
        }

        /// <summary>
        /// A1 · 出图与采集入口统一：诊断面板不再自己扫图 / 成图，
        /// 两个按钮都把用户带回 QPPAL 主面板（唯一的「选线→采集→预览→出图」工作台）。
        /// </summary>
        private void BtnGenerateDirect_Click(object sender, EventArgs e)
        {
            OpenMainPalette("直接生成");
        }

        private void BtnSelectExisting_Click(object sender, EventArgs e)
        {
            OpenMainPalette("选择已有线");
        }

        private void OpenMainPalette(string reason)
        {
            Log("A1：" + reason + " 已统一到主面板，正在打开…");
            var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
            if (doc == null) { Log("没有打开的文档，无法打开主面板。"); return; }
            CadSectionTool.Commands.SectionToolCommand.ShowMainPaletteForm(doc, doc.Editor);
        }

        /// <summary>A1 · 参数唯一可写入口是设置窗；此处只读回显，不再写全局设置或落盘。</summary>
        private void BtnApplySettings_Click(object sender, EventArgs e)
        {
            OpenSettingsWithReadOnlyEcho();
        }

        private void BtnSaveSettings_Click(object sender, EventArgs e)
        {
            OpenSettingsWithReadOnlyEcho();
        }

        private void OpenSettingsWithReadOnlyEcho()
        {
            // 读值只用于诊断回显：参数区控件已禁用，这里不写 SettingsService。
            Log("A1 诊断回显（只读）：比例 1:" + _numMapScale.Value + "/" + _numHScale.Value +
                "/" + _numVScale.Value + "，缓冲=" + _numBuffer.Value +
                (_chkBufferPercent.Checked ? "（百分比）" : "（图面单位）") +
                "，采样=" + _numSamplePoints.Value +
                "，网格=" + _chkShowGridParam.Checked +
                "，图层=" + _txtProfileLineLayer.Text +
                "，文字样式=" + _txtTextStyle.Text +
                "，线型=" + _txtProfileLinetype.Text);
            var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
            using (var dlg = new CadSectionTool.UI.SettingsForm(doc))
            {
                CadSectionTool.UI.AcadDialogHelper.ShowModal(dlg);
            }
            LoadSettingsToUI();
            Log("参数请在【设置】→「采集参数」页修改；诊断面板只读。");
        }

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
            catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug("已忽略非关键异常：" + ignoredEx.Message); }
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