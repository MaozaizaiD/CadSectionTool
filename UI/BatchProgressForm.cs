using System;
using System.Windows.Forms;

namespace CadSectionTool.UI
{
    public class BatchProgressForm : Form
    {
        private ProgressBar _progress;
        private TextBox _txtLog;
        private Button _btnCancel;
        private bool _cancelRequested = false;

        public bool CancelRequested => _cancelRequested;

        public BatchProgressForm()
        {
            Initialize();
        }

        private void Initialize()
        {
            this.Text = "批量处理进度";
            this.Size = new System.Drawing.Size(600, 300);
            this.StartPosition = FormStartPosition.CenterParent;

            _progress = new ProgressBar { Left = 10, Top = 10, Width = 560, Height = 20 };
            _txtLog = new TextBox { Left = 10, Top = 40, Width = 560, Height = 200, Multiline = true, ScrollBars = ScrollBars.Vertical, ReadOnly = true };
            _btnCancel = new Button { Text = "取消", Left = 480, Top = 250, Width = 90 };
            _btnCancel.Click += (s, e) => { _cancelRequested = true; _btnCancel.Enabled = false; };

            this.Controls.Add(_progress);
            this.Controls.Add(_txtLog);
            this.Controls.Add(_btnCancel);
        }

        public void SetMax(int max)
        {
            if (max <= 0) max = 1;
            if (this.InvokeRequired)
            {
                this.BeginInvoke(new Action(() => _progress.Maximum = max));
            }
            else
            {
                _progress.Maximum = max;
            }
        }

        public void ReportProgress(int value, string message)
        {
            if (this.InvokeRequired)
            {
                this.BeginInvoke(new Action(() => {
                    _progress.Value = Math.Min(_progress.Maximum, Math.Max(0, value));
                    if (!string.IsNullOrEmpty(message))
                    {
                        _txtLog.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}\r\n");
                        _txtLog.ScrollToCaret();
                    }
                }));
            }
            else
            {
                _progress.Value = Math.Min(_progress.Maximum, Math.Max(0, value));
                if (!string.IsNullOrEmpty(message))
                {
                    _txtLog.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}\r\n");
                    _txtLog.ScrollToCaret();
                }
            }
        }
    }
}
