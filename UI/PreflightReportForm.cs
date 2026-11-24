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

        public PreflightReportForm(PreflightReport report)
        {
            _report = report ?? new PreflightReport();
            AcadDialogHelper.EnableFontScaling(this);
            BuildUi();
            LoadReport();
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
            _summary.ForeColor = _report.HasError ? Color.Firebrick : Color.FromArgb(30, 90, 40);

            _grid.Rows.Clear();
            for (int i = 0; i < _report.Findings.Count; i++)
            {
                Finding f = _report.Findings[i];
                string mileage = double.IsNaN(f.Mileage) || double.IsInfinity(f.Mileage)
                    ? "-"
                    : "K" + f.Mileage.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
                int row = _grid.Rows.Add(f.LevelText, mileage, f.Code, f.Message, f.Suggestion);
                if (f.Level == FindingLevel.Error) _grid.Rows[row].DefaultCellStyle.ForeColor = Color.Firebrick;
                else if (f.Level == FindingLevel.Warning) _grid.Rows[row].DefaultCellStyle.ForeColor = Color.DarkOrange;
            }
            if (_report.Findings.Count == 0)
                _grid.Rows.Add("提示", "-", "OK", "未发现异常", "可直接出图");
        }

        private void Grid_CellDoubleClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.RowIndex >= _report.Findings.Count) return;
            Finding f = _report.Findings[e.RowIndex];
            string text = double.IsNaN(f.Mileage) ? f.Code
                : "K" + f.Mileage.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
            try { Clipboard.SetText(text); }
            catch (System.Exception ex) { Utils.Logger.Debug("复制里程失败：" + ex.Message); }
            AcadDialogHelper.Info("已复制「" + text + "」，可在交点数据编辑器里按里程定位。\n\n" +
                                  f.Message + "\n建议：" + f.Suggestion);
        }

        private void BtnExport_Click(object sender, EventArgs e)
        {
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Filter = "CSV 文件 (*.csv)|*.csv";
                dlg.FileName = "采集体检单_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".csv";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    File.WriteAllText(dlg.FileName, _report.ToCsv(), new UTF8Encoding(true));
                    LastExportedPath = dlg.FileName;
                    AcadDialogHelper.Info("体检单已导出。");
                }
                catch (System.Exception ex)
                {
                    AcadDialogHelper.Error("导出失败：" + ex.Message);
                }
            }
        }
    }
}
