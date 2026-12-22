using System;
using System.Windows.Forms;
using CadSectionTool.Utils;

namespace CadSectionTool.UI
{
    /// <summary>
    /// 批量处理进度窗体。
    /// 取消请求必须能被后台回调读取，进度必须按总数换算成 0..100 百分比。
    /// 本文件统一以 UTF-8 保存（旧版为 GBK，被编译器按 UTF-8 读取后标题与按钮是乱码）。
    /// </summary>
    public class BatchProgressForm : Form
    {
        private readonly ProgressBar _progress;
        private readonly TextBox _txtLog;
        private readonly Button _btnCancel;
        private readonly object _sync = new object();
        private bool _cancelRequested;
        private int _total;
        private bool _closed;
        private bool _firstProgressReported;

        /// <summary>后台进度回调读取此属性决定是否提前终止。</summary>
        public bool CancelRequested
        {
            get { lock (_sync) { return _cancelRequested; } }
        }

        public BatchProgressForm()
        {
            Text = "批量切剖面 - 处理进度";
            Size = new System.Drawing.Size(600, 320);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            Font = CadSectionTool.Core.UiDesignTokens.BodyFont();
            AcadDialogHelper.EnableFontScaling(this);

            _progress = new ProgressBar { Left = 10, Top = 10, Width = 560, Height = 20, Minimum = 0, Maximum = 100 };
            _txtLog = new TextBox
            {
                Left = 10, Top = 40, Width = 560, Height = 200,
                Multiline = true, ScrollBars = ScrollBars.Vertical, ReadOnly = true
            };
            // L-2 · 去掉 (&C) 访问键标记，与其他对话框口径一致（Enter/Esc 由 ConfigureKeys/EnableEscapeToClose 统一处理）。
            _btnCancel = new Button { Text = "取消", Left = 480, Top = 250, Width = 90 };
            _btnCancel.Click += BtnCancel_Click;

            // V3.19.0：进度条 / 日志 / 按钮随窗体拉伸，不留右下空白。
            _progress.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _txtLog.Anchor = AnchorStyles.Top | AnchorStyles.Left |
                             AnchorStyles.Right | AnchorStyles.Bottom;
            _btnCancel.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            Controls.Add(_progress);
            Controls.Add(_txtLog);
            Controls.Add(_btnCancel);
            CancelButton = _btnCancel;
            KeyPreview = true;
            AcadDialogHelper.EnableEscapeToClose(this);

            _progress.TabIndex = 0;
            _txtLog.TabIndex = 1;
            _btnCancel.TabIndex = 2;
            _progress.ForeColor = CadSectionTool.Core.UiDesignTokens.TextPrimary;
            AcadDialogHelper.ApplyUiTokens(this);
            // UI 审查 M4：首帧不再「空日志 + 0%」像卡死，明确告知正在准备。
            AppendLog("正在准备批量处理…");
        }

        private void BtnCancel_Click(object sender, EventArgs e)
        {
            lock (_sync)
            {
                if (_cancelRequested) return;
                _cancelRequested = true;
            }
            _btnCancel.Enabled = false;
            _btnCancel.Text = "正在取消";
            AppendLog("已请求取消，正在完成当前剖面后停止...");
        }

        /// <summary>
        /// 设置剖面总数。total &lt;= 0 表示总数未知，此时用连续滚动条表示「处理中」，
        /// 不再把第 N 条误当成 N% 造成进度条瞬间跑满。
        /// </summary>
        public void SetMax(int total)
        {
            lock (_sync) { _total = UiInteractionRules.NormalizeMaximum(total); }
            AcadDialogHelper.SafeInvoke(this, () =>
            {
                if (total > 0)
                {
                    _progress.Style = ProgressBarStyle.Blocks;
                    _progress.Maximum = 100;
                    _progress.Value = 0;
                    AppendLog("共 " + total.ToString() + " 项，等待第 1 项开始…");
                }
                else
                {
                    _progress.Style = ProgressBarStyle.Marquee;
                    _progress.MarqueeAnimationSpeed = 30;
                }
            });
        }

        /// <summary>index 为 0 基序号，由规则层换算百分比，保证钳位与总数一致。</summary>
        public void ReportProgress(int index, string message)
        {
            int total;
            lock (_sync) { total = _total; }
            int percent = UiInteractionRules.PercentDone(index, total);
            AcadDialogHelper.SafeInvoke(this, () =>
            {
                if (_progress.Style == ProgressBarStyle.Blocks)
                    _progress.Value = UiInteractionRules.ClampProgress(percent, _progress.Maximum);
                if (!_firstProgressReported)
                {
                    _firstProgressReported = true;
                    AppendLog("正在处理第 " + (index + 1).ToString() + "/" + total.ToString() + " 项…");
                }
                AppendLog(message);
            });
        }

        private void AppendLog(string message)
        {
            if (string.IsNullOrEmpty(message)) return;
            _txtLog.AppendText("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + message + "\r\n");
            _txtLog.ScrollToCaret();
        }

        /// <summary>关闭时置标记，避免后台线程继续向已释放控件投递消息。</summary>
        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            lock (_sync) { _closed = true; }
            base.OnFormClosed(e);
        }

        public bool IsClosed
        {
            get { lock (_sync) { return _closed; } }
        }
    }
}
