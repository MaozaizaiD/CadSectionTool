using System;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;
using CadSectionTool.Core;

namespace CadSectionTool.UI
{
    /// <summary>
    /// 出图前体检单（V3.1.1）。用户在这里看"少点的原因"，决定继续出图或回平面图补点。
    /// 双击一行把里程复制到剪贴板，便于在交点数据编辑器里按里程定位。
    /// </summary>
    public class PreflightReportForm : Form
    {
        private readonly PreflightReport _report;
        private DataGridView _grid;
        private Label _summary;
        private Button _btnContinue;
        private Button _btnCancel;
        private Button _btnExport;

        public string LastExportedPath { get; private set; }

        /// <summary>体检单最终决策（OK=仍然出图，Cancel=取消出图）；导出 CSV 不改变该值。</summary>
        public DialogResult Decision { get { return DialogResult; } }

        public PreflightReportForm(PreflightReport report)
        {
            _report = report ?? new PreflightReport();
            this.Font = CadSectionTool.Core.UiDesignTokens.BodyFont();
            AcadDialogHelper.EnableFontScaling(this);
            BuildUi();
            LoadReport();
            AcadDialogHelper.ApplyUiTokens(this);
        }

        private void BuildUi()
        {
            Text = "采集体检单 - 出图前检查";
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(920, 520);
            MinimumSize = new Size(720, 380);
            // 不用 TopMost：AutoCAD 主窗口与面板必须保持正常层级。
            MaximizeBox = false;
            MinimizeBox = false;

            _summary = new Label
            {
                Dock = DockStyle.Top,
                Height = 42,
                Padding = new Padding(10, 8, 10, 4),
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleLeft
            };

            _grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = false,
                // V3.28.1 全界面真实窗体渲染核查：体检项少时灰底占满半屏，
                // 与主工作台表格统一为窗口底色，避免被误读为「界面未加载完」。
                BackgroundColor = System.Drawing.SystemColors.Window
            };
            _grid.Columns.Add("Level", "级别");
            _grid.Columns.Add("Mileage", "里程");
            _grid.Columns.Add("Code", "代码");
            _grid.Columns.Add("Message", "说明");
            _grid.Columns.Add("Suggestion", "建议");
            _grid.Columns["Level"].FillWeight = 8;
            _grid.Columns["Mileage"].FillWeight = 12;
            _grid.Columns["Code"].FillWeight = 16;
            _grid.Columns["Message"].FillWeight = 34;
            _grid.Columns["Suggestion"].FillWeight = 30;
            _grid.CellDoubleClick += Grid_CellDoubleClick;
            // V3.64.0 · 体检单列宽下限：Fill 权重只决定比例，下限保证列头与内容不被拖窄裁切。
            GridColumnPolicyWinForms.ApplyMinimumWidths(_grid);

            Panel buttons = new Panel { Dock = DockStyle.Bottom, Height = 52 };
            _btnExport = new Button { Text = "导出 CSV", Width = 110, Height = 30, Left = 12, Top = 11 };
            _btnExport.Click += BtnExport_Click;
            _btnCancel = new Button { Text = "取消出图", Width = 110, Height = 30, DialogResult = DialogResult.Cancel };
            _btnContinue = new Button { Text = "仍然出图", Width = 110, Height = 30, DialogResult = DialogResult.OK };
            buttons.Controls.Add(_btnExport);
            buttons.Controls.Add(_btnCancel);
            buttons.Controls.Add(_btnContinue);
            buttons.Resize += delegate
            {
                _btnContinue.Left = buttons.Width - _btnContinue.Width - 12;
                _btnCancel.Left = _btnContinue.Left - _btnCancel.Width - 8;
            };
            _btnContinue.Left = buttons.Width - 122;
            _btnCancel.Left = _btnContinue.Left - 118;

            Controls.Add(_grid);
            Controls.Add(_summary);
            Controls.Add(buttons);
            AcceptButton = _btnContinue;
            CancelButton = _btnCancel;
            AcadDialogHelper.ConfigureKeys(this, _btnContinue, _btnCancel);
        }

        private void LoadReport()
        {
            _summary.Text = _report.Summary +
                (_report.HasError ? "　（存在错误，建议回平面图修正后重切）" : "　（无阻断项，可直接出图）");
            // M-2 方案 A：不动六色板，用字重区分严重度。Error 摘要加粗，Warning/正常保持常规。
            _summary.ForeColor = _report.HasError ? CadSectionTool.Core.UiDesignTokens.Warning : CadSectionTool.Core.UiDesignTokens.TextPrimary;
            _summary.Font = _report.HasError
                ? new Font(this.Font, FontStyle.Bold)
                : new Font(this.Font, FontStyle.Regular);

            _grid.Rows.Clear();
            for (int i = 0; i < _report.Findings.Count; i++)
            {
                Finding f = _report.Findings[i];
                string mileage = double.IsNaN(f.Mileage) || double.IsInfinity(f.Mileage)
                    ? "-"
                    : "K" + f.Mileage.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
                int row = _grid.Rows.Add(f.LevelText, mileage, f.Code, f.Message, f.Suggestion);
                // M-2 方案 A：Error 用加粗 + 警示文字色，Warning 常规字重 + 次正文色。
                // 二者在不动六色板、不改 ContrastRatio 断言的前提下可一眼区分。
                if (f.Level == FindingLevel.Error)
                {
                    _grid.Rows[row].DefaultCellStyle.ForeColor = CadSectionTool.Core.UiDesignTokens.Warning;
                    _grid.Rows[row].DefaultCellStyle.Font = new Font(_grid.Font, FontStyle.Bold);
                    _grid.Rows[row].Cells["Level"].Style.BackColor = CadSectionTool.Core.UiDesignTokens.Warning;
                    _grid.Rows[row].Cells["Level"].Style.ForeColor = CadSectionTool.Core.UiDesignTokens.Canvas;
                }
                else if (f.Level == FindingLevel.Warning)
                {
                    _grid.Rows[row].DefaultCellStyle.ForeColor = CadSectionTool.Core.UiDesignTokens.TextSecondary;
                }
            }
            if (_report.Findings.Count == 0)
                _grid.Rows.Add("提示", "-", "OK", UiNoticeText.SummaryOkText, "可直接出图");

            // H-2 · 有阻断错误时默认动作为「取消出图」并禁用「仍然出图」，
            // 防止一次 Enter 带错出图；仅 Warning 时维持原默认继续，行为与现状一致。
            _btnContinue.Enabled = !_report.HasError;
            if (_report.HasError)
                AcadDialogHelper.ConfigureKeys(this, _btnCancel, _btnCancel);
        }

        private void Grid_CellDoubleClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.RowIndex >= _report.Findings.Count) return;
            Finding f = _report.Findings[e.RowIndex];
            string text = double.IsNaN(f.Mileage) ? f.Code
                : "K" + f.Mileage.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
            try { Clipboard.SetText(text); }
            catch (System.Exception ex) { Utils.Logger.Debug(UiNoticeText.OperationFailed("复制里程", ex.Message)); }
            AcadDialogHelper.Info(UiNoticeText.PreviewMileageCopied(text, f.Message + "\n建议：" + f.Suggestion));
        }

        private void BtnExport_Click(object sender, EventArgs e)
        {
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Filter = "CSV 文件 (*.csv)|*.csv";
                dlg.FileName = "采集体检单_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".csv";
                if (AcadDialogHelper.ShowSystemDialog(dlg, this) != DialogResult.OK) return;
                try
                {
                    File.WriteAllText(dlg.FileName, _report.ToCsv(), new UTF8Encoding(true));
                    LastExportedPath = dlg.FileName;
                    AcadDialogHelper.Info(UiNoticeText.PreflightExported(dlg.FileName));
                }
                catch (System.Exception ex)
                {
                    AcadDialogHelper.Error(UiNoticeText.ExportFailedFor(ex.Message));
                }
            }
        }
    }
}
