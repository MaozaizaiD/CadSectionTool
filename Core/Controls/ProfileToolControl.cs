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
        private ToolTip _diagTip;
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

            // H-1 · 动作按钮区改为 FlowLayoutPanel：自动换行，不再依赖硬编码 Left/Top，
            // 面板放大/缩小时全部按钮保持可见可达。L-1：按钮用动作名，内部命令名移入 ToolTip。
            _diagTip = new ToolTip();
            FlowLayoutPanel actionBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                FlowDirection = System.Windows.Forms.FlowDirection.LeftToRight,
                WrapContents = true,
                Padding = new Padding(4, 4, 4, 0),
                Margin = Padding.Empty
            };
            _btnRunQPTest = new Button { Text = "生成测试等高线", Width = 132, Height = 30, Margin = new Padding(2) };
            _diagTip.SetToolTip(_btnRunQPTest, "对应命令 QPTEST（仅 Debug 构建注册）");
            _btnRunFullTest = new Button { Text = "完整流程自测", Width = 120, Height = 30, Margin = new Padding(2) };
            _diagTip.SetToolTip(_btnRunFullTest, "对应命令 QPFULLTEST（仅 Debug 构建注册）");
            _btnGenerateDirect = new Button { Text = "打开主面板（选线/出图）", Width = 186, Height = 30, Margin = new Padding(2) };
            _btnSelectExisting = new Button { Text = "打开主面板（已有线）", Width = 156, Height = 30, Margin = new Padding(2) };
            _btnStartSandbox = new Button { Text = "开始沙盒测试", Width = 110, Height = 30, Margin = new Padding(2) };
            _btnCancel = new Button { Text = "取消运行", Width = 90, Height = 30, Enabled = false, Margin = new Padding(2) };
            _numIterations = new NumericUpDown { Width = 76, Minimum = 1, Maximum = 10000, Value = 30, Margin = new Padding(2) };
            Label lblIter = new Label { Text = "迭代次数", Width = 64, TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(2) };
            _chkEchoCommands = new CheckBox { Text = "回显命令", Checked = true, Width = 88, Margin = new Padding(2) };

            actionBar.Controls.Add(_btnRunQPTest);
            actionBar.Controls.Add(_btnRunFullTest);
            actionBar.Controls.Add(_btnGenerateDirect);
            actionBar.Controls.Add(_btnSelectExisting);
            actionBar.Controls.Add(_btnStartSandbox);
            actionBar.Controls.Add(_btnCancel);
            actionBar.Controls.Add(lblIter);
            actionBar.Controls.Add(_numIterations);
            actionBar.Controls.Add(_chkEchoCommands);

            // 参数区：保持内部绝对坐标（每项都已在 600×140 内），容器本身改 Dock=Top，
            // 让动作栏 / 进度 / 日志按停靠顺序铺满，不再出现参数区落在 Top=360 视区外。
            // Dock=Top 时显式给足高度，容纳最后一行（采样数 Top=132 + 控件高 + 内边距）。
            _grpParams = new GroupBox { Text = "参数配置（只读 · 请在设置窗修改）", Dock = DockStyle.Top, Height = 182, Padding = new Padding(4, 4, 4, 4) };
            Label lblMap = new Label { Text = "图纸比例 (1:)", Left = 8, Top = 22, Width = 100 };
            _numMapScale = new NumericUpDown { Left = 110, Top = 18, Width = 100, Minimum = 1, Maximum = 1000000, Value = 1000 };
            Label lblH = new Label { Text = "横向比例 (1:)", Left = 220, Top = 22, Width = 100 };
            _numHScale = new NumericUpDown { Left = 320, Top = 18, Width = 100, Minimum = 1, Maximum = 1000000, Value = 1000 };
            Label lblV = new Label { Text = "纵向比例 (1:)", Left = 8, Top = 52, Width = 100 };
            _numVScale = new NumericUpDown { Left = 110, Top = 48, Width = 100, Minimum = 1, Maximum = 1000000, Value = 1000 };
            Label lblBuf = new Label { Text = "扫描缓冲(u)", Left = 220, Top = 52, Width = 100 };
            _numBuffer = new NumericUpDown { Left = 320, Top = 48, Width = 100, Minimum = 0, Maximum = 10000, Value = 10 };
            Label lblProfLayer = new Label { Text = "剖面线图层", Left = 8, Top = 82, Width = 80 };
            _txtProfileLineLayer = new TextBox { Left = 90, Top = 80, Width = 120, Text = "剖面-地形线" };
            Label lblTextStyle = new Label { Text = "文字样式", Left = 220, Top = 82, Width = 80 };
            _txtTextStyle = new TextBox { Left = 300, Top = 80, Width = 120, Text = "Standard" };
            Label lblLinetype = new Label { Text = "剖面线型", Left = 440, Top = 82, Width = 80 };
            _txtProfileLinetype = new TextBox { Left = 520, Top = 80, Width = 80, Text = "Continuous" };

            _chkShowGridParam = new CheckBox { Text = "显示网格", Left = 8, Top = 112, Width = 100 };
            _btnApplySettings = new Button { Text = "打开设置", Left = 220, Top = 108, Width = 100 };
            _btnSaveSettings = new Button { Text = "打开设置（参数）", Left = 340, Top = 108, Width = 130 };

            // 扩展控件初始化（H-1 容器化暴露的换行重叠：加宽复选框避免文字折行压到下一行）
            _chkBufferPercent = new CheckBox { Text = "缓冲值设为百分比", Width = 160, Left = 8, Top = 130 };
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

            // H-1 · 进度条与日志改 Dock：面板放大后日志区吃满剩余空间。
            _progress = new ProgressBar { Dock = DockStyle.Top, Height = 20 };
            _txtLog = new TextBox { Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Vertical };

            // Dock 停靠的 Z 序：后 Add 的先贴边。按「日志(Fill) → 进度(Top) → 参数(Top) → 按钮(Top)」
            // 反序添加，使视觉顺序为 按钮 / 参数 / 进度 / 日志，且日志填满下方剩余。
            this.Controls.Add(_txtLog);
            this.Controls.Add(_progress);
            this.Controls.Add(_grpParams);
            this.Controls.Add(actionBar);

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

            // V3.48.0 H1 · 诊断面板同属 PaletteSet 停靠态、固定像素绝对坐标布局，
            // 与主面板同构：必须关闭字体自动缩放并锁定 96 DPI 基准像素，
            // 否则 150% 缩放下 Point 字体被 GDI 放大 1.5 倍撑破固定像素控件（裁切/压盖/箭头错位）。
            this.AutoScaleMode = AutoScaleMode.None;
            CadSectionTool.UI.AcadDialogHelper.LockFontsToBaselinePixels(this);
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
            CadSectionTool.UI.AcadDialogHelper.Info(CadSectionTool.Core.UiNoticeText.DebugOnlyCommand("测试等高线命令"));
#endif
        }

        private void BtnRunFullTest_Click(object sender, EventArgs e)
        {
#if DEBUG
            RunSingleCommandWithWait("QPFULLTEST", DefaultCommandTimeoutMs);
#else
            CadSectionTool.UI.AcadDialogHelper.Info(CadSectionTool.Core.UiNoticeText.DebugOnlyCommand("完整流程测试"));
#endif
        }

        private void BtnStartSandbox_Click(object sender, EventArgs e)
        {
#if !DEBUG
            CadSectionTool.UI.AcadDialogHelper.Info(CadSectionTool.Core.UiNoticeText.SandboxDebugOnly);
            return;
#else
            if (_worker.IsBusy)
            {
                CadSectionTool.UI.AcadDialogHelper.Info(CadSectionTool.Core.UiNoticeText.TestAlreadyRunning);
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
                CadSectionTool.UI.AcadDialogHelper.Error(UiNoticeText.NoDocument);
                return;
            }

            Log($"准备执行命令：{command}，等待完成，超时 {timeoutMs} ms...");

            bool finished = RunCommandAndWait(doc, command, timeoutMs, _chkEchoCommands.Checked, out string resultReason);

            Log($"命令 {command} 完成状态：{(finished ? "已完成" : "未完成")}. 说明：{resultReason}");
            if (!finished)
            {
                CadSectionTool.UI.AcadDialogHelper.Info(CadSectionTool.Core.UiNoticeText.CommandTimeout(command, timeoutMs, resultReason));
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
            catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug(CadSectionTool.Utils.Logger.IgnoredExceptionPrefix + ignoredEx.Message); }
        }

        private void Worker_RunWorkerCompleted(object sender, RunWorkerCompletedEventArgs e)
        {
            if (e.Cancelled)
            {
                Log(UiNoticeText.Cancelled);
            }
            else if (e.Error != null)
            {
                Log(UiNoticeText.OperationFailed("沙盒测试", e.Error.Message));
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
                    catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug(CadSectionTool.Utils.Logger.IgnoredExceptionPrefix + ignoredEx.Message); }
                };

                try
                {
                    doc.CommandEnded += handler;

                    // A1 · 下发统一 "._" 前缀；args.GlobalCommandName 仍返回全局命令名，
                    // 所以上面的名称比对继续用原始 command，不受前缀影响。
                    string send = CommandDispatch.NormalizeForSend(command);
                    if (send.Length == 0)
                    {
                        reason = "命令为空";
                        return false;
                    }
                    doc.SendStringToExecute(send + " ", echoCommands, false, false);
                    Log($"已发送命令 '{command}'，等待 CommandEnded 事件...");

                    int waited = 0;
                    int waitStep = 100;
                    while (waited < timeoutMs)
                    {
                        if (_worker != null && _worker.CancellationPending)
                        {
                            reason = UiNoticeText.Cancelled;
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
                    try { doc.CommandEnded -= handler; } catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug(CadSectionTool.Utils.Logger.IgnoredExceptionPrefix + ignoredEx.Message); }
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
            if (doc == null) { Log(UiNoticeText.NoDocument + "无法打开主面板。"); return; }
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
            var dlg = new CadSectionTool.UI.SettingsForm(doc);
            CadSectionTool.UI.AcadDialogHelper.ShowModeless(dlg, () =>
            {
                LoadSettingsToUI();
                Log("参数请在【设置】→「采集参数」页修改；诊断面板只读。");
                dlg.Dispose();
            });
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
                // R2/P1-10 · BufferAsPercent / BufferPercent / ScanBufferUnits 均已在 V3.33.0
                // 退役为兼容字段，真正生效的采样外扩距离只有 ExtendDistance。
                // 诊断面板必须回显生效值，否则显示 10、实际用 0，误导漏采/多采判断。
                _chkBufferPercent.Checked = false;
                _numBuffer.Value = (decimal)s.ExtendDistance;
                _numSamplePoints.Value = Math.Max(_numSamplePoints.Minimum, Math.Min(_numSamplePoints.Maximum, s.SamplePointsPerCurve));
                _txtProfileLineLayer.Text = s.ProfileLineLayer;
                _txtTextStyle.Text = s.TextStyleName;
                _txtProfileLinetype.Text = s.ProfileLineLinetype;
            }
            catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug(CadSectionTool.Utils.Logger.IgnoredExceptionPrefix + ignoredEx.Message); }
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