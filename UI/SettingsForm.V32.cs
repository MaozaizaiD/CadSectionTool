using System;
using System.Collections.Generic;
using System.Windows.Forms;
using CadSectionTool.Models;
using CadSectionTool.Services;

namespace CadSectionTool.UI
{
    /// <summary>
    /// 设置窗体的 V3.2 部分：采集 / 图式 / 标注 / 输出四组，每组可恢复默认、预览样例，
    /// 并支持 .qptpl 模板导入导出。用分部类隔离，避免改动原有五个页签的布局代码。
    /// </summary>
    public partial class SettingsForm
    {
        private TabPage tabV32;
        private ComboBox cmbUnitMode;
        private CheckBox chkIncludeBlocks;
        private CheckBox chkIncludeXrefs;
        private CheckBox chkUseElevationPoints;
        private CheckBox chkUsePreflight;
        private TextBox txtHeightTick;
        private TextBox txtHeightLabel;
        private TextBox txtHeightAdit;
        private TextBox txtLayerBorehole;
        private TextBox txtLayerAdit;
        private TextBox txtLayerGeology;
        private TextBox txtLayerGrid;
        private TextBox txtUnitLabel;
        private Button btnImportTemplate;
        private Button btnExportTemplate;
        private Button btnResetStyle;
        private Button btnPreviewStyle;

        private void BuildV32Tab()
        {
            tabV32 = new TabPage { Text = "图式 / 采集", Padding = new Padding(8) };

            GroupBox gCollect = new GroupBox
            { Text = "采集", Location = new System.Drawing.Point(10, 10), Size = new System.Drawing.Size(230, 164) };
            cmbUnitMode = new ComboBox
            { DropDownStyle = ComboBoxStyle.DropDownList, Location = new System.Drawing.Point(12, 24), Size = new System.Drawing.Size(200, 24) };
            cmbUnitMode.Items.AddRange(new object[] { "0 定稿版换算", "1 按 INSUNITS 自动", "2 图面单位为米", "3 图面单位为毫米" });
            chkIncludeBlocks = new CheckBox { Text = "采集块内实体", Location = new System.Drawing.Point(12, 56), Size = new System.Drawing.Size(200, 20) };
            chkIncludeXrefs = new CheckBox { Text = "采集外部参照（只读）", Location = new System.Drawing.Point(12, 80), Size = new System.Drawing.Size(200, 20), AutoEllipsis = true };
            chkUseElevationPoints = new CheckBox { Text = "高程点投影补点", Location = new System.Drawing.Point(12, 104), Size = new System.Drawing.Size(200, 20) };
            chkUsePreflight = new CheckBox { Text = "出图前显示体检单", Location = new System.Drawing.Point(12, 128), Size = new System.Drawing.Size(200, 20) };
            gCollect.Controls.Add(cmbUnitMode);
            gCollect.Controls.Add(chkIncludeBlocks);
            gCollect.Controls.Add(chkIncludeXrefs);
            gCollect.Controls.Add(chkUseElevationPoints);
            gCollect.Controls.Add(chkUsePreflight);

            GroupBox gStyle = new GroupBox
            { Text = "图式（字高）", Location = new System.Drawing.Point(250, 10), Size = new System.Drawing.Size(230, 164) };
            Label l1 = new Label { Text = "刻度字高", Location = new System.Drawing.Point(10, 26), Size = new System.Drawing.Size(90, 20) };
            txtHeightTick = new TextBox { Location = new System.Drawing.Point(110, 24), Size = new System.Drawing.Size(100, 22) };
            Label l2 = new Label { Text = "标注字高", Location = new System.Drawing.Point(10, 56), Size = new System.Drawing.Size(90, 20) };
            txtHeightLabel = new TextBox { Location = new System.Drawing.Point(110, 54), Size = new System.Drawing.Size(100, 22) };
            Label l3 = new Label { Text = "平峒字高", Location = new System.Drawing.Point(10, 86), Size = new System.Drawing.Size(90, 20) };
            txtHeightAdit = new TextBox { Location = new System.Drawing.Point(110, 84), Size = new System.Drawing.Size(100, 22) };
            Label l4 = new Label { Text = "其余 6 项字高在模板文件中配置", Location = new System.Drawing.Point(10, 116), Size = new System.Drawing.Size(210, 20), AutoEllipsis = true };
            gStyle.Controls.Add(l1); gStyle.Controls.Add(txtHeightTick);
            gStyle.Controls.Add(l2); gStyle.Controls.Add(txtHeightLabel);
            gStyle.Controls.Add(l3); gStyle.Controls.Add(txtHeightAdit);
            gStyle.Controls.Add(l4);

            GroupBox gLayer = new GroupBox
            { Text = "标注 / 图层映射", Location = new System.Drawing.Point(10, 184), Size = new System.Drawing.Size(470, 120) };
            string[] names = { "钻孔层", "平峒层", "地质层", "网格层", "单位" };
            TextBox[] boxes =
            {
                txtLayerBorehole = new TextBox(), txtLayerAdit = new TextBox(),
                txtLayerGeology = new TextBox(), txtLayerGrid = new TextBox(),
                txtUnitLabel = new TextBox()
            };
            for (int i = 0; i < boxes.Length; i++)
            {
                int col = i % 3, row = i / 3;
                Label lb = new Label
                { Text = names[i], Location = new System.Drawing.Point(12 + col * 155, 26 + row * 42), Size = new System.Drawing.Size(45, 20) };
                boxes[i].Location = new System.Drawing.Point(60 + col * 155, 24 + row * 42);
                boxes[i].Size = new System.Drawing.Size(88, 22);
                gLayer.Controls.Add(lb);
                gLayer.Controls.Add(boxes[i]);
            }

            GroupBox gOutput = new GroupBox
            { Text = "输出 / 模板", Location = new System.Drawing.Point(10, 312), Size = new System.Drawing.Size(470, 70) };
            btnImportTemplate = new Button { Text = "导入 .qptpl", Location = new System.Drawing.Point(12, 26), Size = new System.Drawing.Size(100, 28) };
            btnExportTemplate = new Button { Text = "导出 .qptpl", Location = new System.Drawing.Point(118, 26), Size = new System.Drawing.Size(100, 28) };
            btnResetStyle = new Button { Text = "恢复默认", Location = new System.Drawing.Point(224, 26), Size = new System.Drawing.Size(100, 28) };
            btnPreviewStyle = new Button { Text = "预览样例", Location = new System.Drawing.Point(330, 26), Size = new System.Drawing.Size(100, 28) };
            btnImportTemplate.Click += BtnImportTemplate_Click;
            btnExportTemplate.Click += BtnExportTemplate_Click;
            btnResetStyle.Click += BtnResetStyle_Click;
            btnPreviewStyle.Click += BtnPreviewStyle_Click;
            gOutput.Controls.Add(btnImportTemplate);
            gOutput.Controls.Add(btnExportTemplate);
            gOutput.Controls.Add(btnResetStyle);
            gOutput.Controls.Add(btnPreviewStyle);

            tabV32.Controls.Add(gCollect);
            tabV32.Controls.Add(gStyle);
            tabV32.Controls.Add(gLayer);
            tabV32.Controls.Add(gOutput);
            // N9 · 双轨样式 UI 合并口径：同一图层角色只保留一个优先规则，界面明示不再各写各的。
            Label lblMergeN9 = new Label
            {
                Text = "N9 图层同源规则：本页「网格层」与「输出图层」页的「网格线图层」指向同一角色。\n输出图层页保持出厂名称时以本页为准；一旦改成自定义名称，以输出图层页为准。",
                Location = new System.Drawing.Point(10, 392),
                Size = new System.Drawing.Size(600, 72)
            };
            tabV32.Controls.Add(lblMergeN9);
            tabControl.Controls.Add(tabV32);
        }

        private void LoadV32Settings()
        {
            if (tabV32 == null) return;
            cmbUnitMode.SelectedIndex = Math.Max(0, Math.Min(3, _settings.DrawingUnitMode));
            chkIncludeBlocks.Checked = _settings.IncludeBlocks;
            chkIncludeXrefs.Checked = _settings.IncludeXrefs;
            chkUseElevationPoints.Checked = _settings.UseElevationPoints;
            chkUsePreflight.Checked = _settings.UsePreflight;
            // V3.28.1 全界面实测：配置里的 double 带浮点尾数（2.400000000000），
            // 直接 ToString 会把字高输入框撑爆并截断。显示统一收敛到最多 3 位小数，
            // 保存时仍按 double 解析，不改变实际字高口径。
            txtHeightTick.Text = GetHeight("TickLabel").ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
            txtHeightLabel.Text = GetHeight("BoreholeLabel").ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
            txtHeightAdit.Text = GetHeight("AditLabel").ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
            txtLayerBorehole.Text = GetLayer("Borehole");
            txtLayerAdit.Text = GetLayer("Adit");
            txtLayerGeology.Text = GetLayer("Geology");
            txtLayerGrid.Text = GetLayer("Grid");
            txtUnitLabel.Text = string.IsNullOrWhiteSpace(_settings.UnitLabel) ? "m" : _settings.UnitLabel;
        }

        private double GetHeight(string role)
        {
            double v;
            if (_settings.TextHeights != null && _settings.TextHeights.TryGetValue(role, out v) && v > 0) return v;
            return new ProfileStyleSettings().TextHeights[role];
        }

        private string GetLayer(string role)
        {
            string v;
            if (_settings.LayerMap != null && _settings.LayerMap.TryGetValue(role, out v)) return v;
            return new ProfileStyleSettings().LayerMap[role];
        }

        private void SaveV32Settings()
        {
            if (tabV32 == null) return;
            _settings.DrawingUnitMode = cmbUnitMode.SelectedIndex;
            _settings.IncludeBlocks = chkIncludeBlocks.Checked;
            _settings.IncludeXrefs = chkIncludeXrefs.Checked;
            _settings.UseElevationPoints = chkUseElevationPoints.Checked;
            _settings.UsePreflight = chkUsePreflight.Checked;
            SetHeight("TickLabel", txtHeightTick.Text);
            SetHeight("BoreholeLabel", txtHeightLabel.Text);
            SetHeight("AditLabel", txtHeightAdit.Text);
            SetLayer("Borehole", txtLayerBorehole.Text);
            SetLayer("Adit", txtLayerAdit.Text);
            SetLayer("Geology", txtLayerGeology.Text);
            SetLayer("Grid", txtLayerGrid.Text);
            _settings.UnitLabel = string.IsNullOrWhiteSpace(txtUnitLabel.Text) ? "m" : txtUnitLabel.Text.Trim();
        }

        private void SetHeight(string role, string raw)
        {
            double v;
            if (!double.TryParse(raw, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out v) || v <= 0) return;
            if (_settings.TextHeights == null) _settings.TextHeights = new Dictionary<string, double>();
            _settings.TextHeights[role] = v;
        }

        private void SetLayer(string role, string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return;
            if (_settings.LayerMap == null) _settings.LayerMap = new Dictionary<string, string>();
            _settings.LayerMap[role] = raw.Trim();
        }

        private void BtnImportTemplate_Click(object sender, EventArgs e)
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Filter = "图式模板 (*.qptpl)|*.qptpl";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                ProfileStyleSettings loaded;
                string msg;
                if (!ProfileTemplateService.Import(dlg.FileName, out loaded, out msg))
                {
                    AcadDialogHelper.Error(msg);
                    return;
                }
                _settings.CopyFrom(loaded);
                LoadV32Settings();
                AcadDialogHelper.Info(msg + "\n已载入草稿，点「确定」后生效。");
            }
        }

        private void BtnExportTemplate_Click(object sender, EventArgs e)
        {
            SaveV32Settings();
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Filter = "图式模板 (*.qptpl)|*.qptpl";
                dlg.FileName = "剖面图式.qptpl";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                string msg;
                if (ProfileTemplateService.Export(dlg.FileName, _settings, out msg)) AcadDialogHelper.Info(msg);
                else AcadDialogHelper.Error(msg);
            }
        }

        private void BtnResetStyle_Click(object sender, EventArgs e)
        {
            ProfileStyleSettings def = new ProfileStyleSettings();
            _settings.TextHeights = new Dictionary<string, double>(def.TextHeights);
            _settings.LayerMap = new Dictionary<string, string>(def.LayerMap);
            _settings.LayerColors = new Dictionary<string, int>(def.LayerColors);
            _settings.UnitLabel = def.UnitLabel;
            _settings.UseShxTextStyle = false;
            _settings.TemplateName = def.TemplateName;
            LoadV32Settings();
            AcadDialogHelper.Info("图式已恢复默认，点「确定」后写盘。");
        }

        private void BtnPreviewStyle_Click(object sender, EventArgs e)
        {
            SaveV32Settings();
            string reason;
            bool ok = _settings.ValidateStyle(out reason);
            AcadDialogHelper.Info(
                (ok ? "图式校验通过" : "图式校验失败：" + reason) + "\n\n" +
                "样例：刻度字高 " + GetHeight("TickLabel").ToString("F2") +
                " / 标注字高 " + GetHeight("BoreholeLabel").ToString("F2") +
                " / 平峒字高 " + GetHeight("AditLabel").ToString("F2") + "\n" +
                "钻孔落在「" + GetLayer("Borehole") + "」层，轴标题单位 " + _settings.UnitLabel + "\n" +
                "出图时所有 TEXT 与图层均按以上配置生成。");
        }
    }
}
