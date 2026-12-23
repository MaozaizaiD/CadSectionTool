using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using CadSectionTool.Models;
using CadSectionTool.Services;

namespace CadSectionTool.UI
{
    /// <summary>
    /// V3.7.0 采集选项对话框：把 QP 命令行的四组交互搬到图形界面。
    ///
    /// 原 VBA ufmPM.frm 让用户自己决定：0 值点归到哪里、按图层分别选还是一次选全部交点、
    /// 三类线各自的图层名、是否连钻孔及其图块与搜索范围。V3.6.1 只在 QP 命令行恢复了
    /// 这四组交互，用户日常使用的 QPPAL 主面板一个入口都没有。
    ///
    /// 本对话框与主面板下拉、QP 命令行共用同一份 settings.json：
    /// 任一入口改动都会写回并落盘，另外两个入口下次读取即是新值。
    /// 取消不写盘：所有输入先留在控件里，点「确定」才一次性提交。
    /// </summary>
    public class CollectionOptionsForm : Form
    {
        private GroupBox grpZero;
        private ComboBox cmbZeroMode;
        private Label lblZeroHint;
        // M-4 · 0 高程同源说明的悬停提示（解释 pmN/DZ/PM 缩写，只在此处写一次）。
        private ToolTip _zeroHintTip;
        private RadioButton optMixed;
        private RadioButton optByLayer;
        private TextBox txtTerrain;
        private TextBox txtGeology;
        private TextBox txtAdit;
        private Label lblLayerHint;
        private CheckBox chkBorehole;
        private TextBox txtBlockName;
        private TextBox txtRadius;
        private Button btnOk;
        private Button btnCancel;

        public CollectionOptionsForm()
        {
            InitializeComponent();
            LoadFromSettings();
            // V3.18.0：本窗体是全工程唯一漏掉字体缩放的 Form，
            // 高 DPI 下说明文字折行而固定 Height 不涨，被 GroupBox 下边框裁掉。
            AcadDialogHelper.EnableFontScaling(this);
            AcadDialogHelper.EnableEscapeToClose(this);
            AcadDialogHelper.ApplyUiTokens(this);
        }

        private void InitializeComponent()
        {
            this.Text = "采集选项 · 0 高程 / 图层 / 钻孔";
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.StartPosition = FormStartPosition.CenterScreen;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.ShowInTaskbar = false;
            this.Font = CadSectionTool.Core.UiDesignTokens.BodyFont();
            this.ClientSize = new Size(470, 470);
            // V3.19.0：可调整大小的窗体补最小尺寸。
            this.MinimumSize = new Size(470, 470);

            // ---- 0 高程点处理 ----
            grpZero = new GroupBox();
            grpZero.Text = "0 高程点处理（无高程值的交点）";
            grpZero.Location = new Point(10, 10);
            grpZero.Size = new Size(450, 88);

            Label lblZero = new Label();
            lblZero.Text = "处理方式：";
            lblZero.Location = new Point(12, 26);
            lblZero.Size = new Size(80, 20);

            cmbZeroMode = new ComboBox();
            cmbZeroMode.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbZeroMode.Location = new Point(95, 23);
            cmbZeroMode.Size = new Size(340, 24);
            foreach (string label in CadSectionTool.Core.ZeroElevationChoice.Labels)
                cmbZeroMode.Items.Add(label);
            cmbZeroMode.SelectedIndexChanged += (s, e) => UpdateHints();

            lblZeroHint = new Label();
            lblZeroHint.Location = new Point(12, 52);
            lblZeroHint.Size = new Size(425, 30);
            lblZeroHint.ForeColor = CadSectionTool.Core.UiDesignTokens.TextPrimary;
            lblZeroHint.Font = CadSectionTool.Core.UiDesignTokens.SecondaryFont();
            lblZeroHint.AutoEllipsis = true;

            grpZero.Controls.Add(lblZero);
            grpZero.Controls.Add(cmbZeroMode);
            grpZero.Controls.Add(lblZeroHint);

            // ---- 采集方式 ----
            GroupBox grpMode = new GroupBox();
            grpMode.Text = "采集方式";
            grpMode.Location = new Point(10, 104);
            grpMode.Size = new Size(450, 52);

            optMixed = new RadioButton();
            // UI 审查 H2：「混合」专指采集源（等高线+CASS），采集方式不再共用该词。
            optMixed.Text = "一次选全部交点";
            optMixed.Location = new Point(12, 20);
            optMixed.Size = new Size(200, 22);
            optMixed.CheckedChanged += (s, e) => UpdateEnabled();

            optByLayer = new RadioButton();
            optByLayer.Text = "按图层分别采集三类线";
            optByLayer.Location = new Point(220, 20);
            optByLayer.Size = new Size(210, 22);
            optByLayer.CheckedChanged += (s, e) => UpdateEnabled();

            grpMode.Controls.Add(optMixed);
            grpMode.Controls.Add(optByLayer);

            // ---- 三个图层名 ----
            GroupBox grpLayers = new GroupBox();
            grpLayers.Text = "图层名（逗号分隔；仅按图层模式生效）";
            grpLayers.Location = new Point(10, 162);
            grpLayers.Size = new Size(450, 132);

            txtTerrain = MakeLayerRow(grpLayers, "地形线：", 0);
            txtGeology = MakeLayerRow(grpLayers, "地质界线：", 1);
            txtAdit = MakeLayerRow(grpLayers, "平峒线：", 2);

            lblLayerHint = new Label();
            // V3.18.0：原 (12,90)/(425,18) 与第三行输入框重叠 3px，
            // 折行后第二行又被 GroupBox 下边框裁切。下移 + 加高到两行容量。
            lblLayerHint.Location = new Point(12, 96);
            lblLayerHint.Size = new Size(425, 30);
            lblLayerHint.ForeColor = CadSectionTool.Core.UiDesignTokens.TextPrimary;
            lblLayerHint.Font = CadSectionTool.Core.UiDesignTokens.SecondaryFont();
            lblLayerHint.AutoEllipsis = true;
            grpLayers.Controls.Add(lblLayerHint);

            // ---- 钻孔 ----
            GroupBox grpBore = new GroupBox();
            grpBore.Text = "钻孔点";
            grpBore.Location = new Point(10, 300);
            grpBore.Size = new Size(450, 110);

            chkBorehole = new CheckBox();
            chkBorehole.Text = "采集钻孔点";
            chkBorehole.Location = new Point(12, 22);
            chkBorehole.Size = new Size(110, 22);
            chkBorehole.CheckedChanged += (s, e) => UpdateEnabled();

            Label lblBlock = new Label();
            lblBlock.Text = "图块名：";
            lblBlock.Location = new Point(135, 24);
            lblBlock.Size = new Size(60, 20);

            txtBlockName = new TextBox();
            txtBlockName.Location = new Point(195, 21);
            txtBlockName.Size = new Size(240, 22);

            Label lblRadius = new Label();
            lblRadius.Text = "搜索范围(m)：";
            lblRadius.Location = new Point(12, 56);
            lblRadius.Size = new Size(95, 20);

            txtRadius = new TextBox();
            txtRadius.Location = new Point(110, 53);
            txtRadius.Size = new Size(100, 22);

            Label lblBoreHint = new Label();
            lblBoreHint.Text = "按块属性读取孔号与孔口高程；范围只作用于本次采集窗口。";
            lblBoreHint.Location = new Point(220, 56);
            lblBoreHint.Size = new Size(215, 44);
            lblBoreHint.ForeColor = CadSectionTool.Core.UiDesignTokens.TextPrimary;
            lblBoreHint.Font = CadSectionTool.Core.UiDesignTokens.SecondaryFont();
            lblBoreHint.AutoEllipsis = true;

            grpBore.Controls.Add(chkBorehole);
            grpBore.Controls.Add(lblBlock);
            grpBore.Controls.Add(txtBlockName);
            grpBore.Controls.Add(lblRadius);
            grpBore.Controls.Add(txtRadius);
            grpBore.Controls.Add(lblBoreHint);

            btnOk = new Button();
            btnOk.Text = "确定";
            btnOk.Location = new Point(265, 420);
            btnOk.Size = new Size(90, 30);
            btnOk.Click += new EventHandler(btnOk_Click);

            btnCancel = new Button();
            btnCancel.Text = "取消";
            btnCancel.Location = new Point(365, 420);
            btnCancel.Size = new Size(90, 30);
            btnCancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };

            this.Controls.Add(grpZero);
            this.Controls.Add(grpMode);
            this.Controls.Add(grpLayers);
            // V3.19.0：四个分组横向跟随客户区，窗体拉宽后右侧不留空白。
            AnchorStyles h = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            grpZero.Anchor = h;
            grpMode.Anchor = h;
            grpLayers.Anchor = h;
            grpBore.Anchor = h;
            this.Controls.Add(grpBore);
            this.Controls.Add(btnOk);
            this.Controls.Add(btnCancel);
            this.AcceptButton = btnOk;
            this.CancelButton = btnCancel;
        }

        private TextBox MakeLayerRow(GroupBox parent, string caption, int row)
        {
            Label lbl = new Label();
            lbl.Text = caption;
            lbl.Location = new Point(12, 22 + row * 26);
            lbl.Size = new Size(80, 20);
            TextBox box = new TextBox();
            box.Location = new Point(95, 19 + row * 26);
            box.Size = new Size(340, 22);
            box.TextChanged += (s, e) => UpdateHints();
            parent.Controls.Add(lbl);
            parent.Controls.Add(box);
            return box;
        }

        private void LoadFromSettings()
        {
            ProfileStyleSettings s = SettingsService.Instance.Current;
            // V3.41.4 · 与主面板同源：CASS 单独模式下高程来自注记/实体 Z，0 高程交点处理不适用。
            bool contourZeroUsed = CadSectionTool.Core.CassEnumGuard.SourceModeForUi(s.SourceMode)
                != CadSectionTool.Core.SectionSourceMode.CassElevationPoints;
            if (grpZero != null)
            {
                grpZero.Enabled = contourZeroUsed;
                grpZero.Text = contourZeroUsed
                    ? CadSectionTool.Core.UiNoticeText.ZeroModeGroupText
                    : CadSectionTool.Core.UiNoticeText.ZeroModeNotApplicable;
            }
            cmbZeroMode.SelectedIndex =
                CadSectionTool.Core.ZeroElevationChoice.ModeToIndex(s.ZeroElevationMode);
            optMixed.Checked = !s.ByLayer;
            optByLayer.Checked = s.ByLayer;
            txtTerrain.Text = s.TerrainLayers ?? "";
            txtGeology.Text = s.GeologyLayers ?? "";
            txtAdit.Text = s.AditLayers ?? "";
            chkBorehole.Checked = s.BoreholeEnabled;
            txtBlockName.Text = s.BoreholeBlockName ?? "";
            txtRadius.Text = s.BoreholeSearchRadius.ToString("G", CultureInfo.InvariantCulture);
            UpdateEnabled();
            UpdateHints();
        }

        private void UpdateEnabled()
        {
            bool byLayer = optByLayer != null && optByLayer.Checked;
            if (txtTerrain != null) txtTerrain.Enabled = byLayer;
            if (txtGeology != null) txtGeology.Enabled = byLayer;
            if (txtAdit != null) txtAdit.Enabled = byLayer;
            bool bore = chkBorehole != null && chkBorehole.Checked;
            if (txtBlockName != null) txtBlockName.Enabled = bore;
            if (txtRadius != null) txtRadius.Enabled = bore;
            UpdateHints();
        }

        private void UpdateHints()
        {
            if (lblZeroHint == null || cmbZeroMode == null) return;
            int mode = CadSectionTool.Core.ZeroElevationChoice.IndexToMode(cmbZeroMode.SelectedIndex);
            // M-4 · 与主面板【0 高程点处理】共用同一份 LoggingText 描述，并标明同源、同步生效；
            // pmN / DZ / PM 缩写只在此处 tooltip 解释一次，不在两处各写半句。
            lblZeroHint.Text = CadSectionTool.Core.ZeroElevationChoice.LoggingText(mode)
                + "（与主面板【0 高程点处理】为同一设置，修改同步生效）";
            if (_zeroHintTip == null) _zeroHintTip = new ToolTip();
            _zeroHintTip.SetToolTip(lblZeroHint,
                "pmN = 按里程编号的 0 值点；DZ = 地质点；PM = 剖面点。");
            if (lblLayerHint != null)
                lblLayerHint.Text = CadSectionTool.Core.ZeroElevationChoice.LayerHint(
                    optByLayer != null && optByLayer.Checked,
                    txtTerrain == null ? "" : txtTerrain.Text,
                    txtGeology == null ? "" : txtGeology.Text,
                    txtAdit == null ? "" : txtAdit.Text);
        }

        private void btnOk_Click(object sender, EventArgs e)
        {
            double radius;
            string error;
            if (!CadSectionTool.Core.ZeroElevationChoice.ValidateBorehole(
                    chkBorehole.Checked, txtBlockName.Text, txtRadius.Text, out radius, out error))
            {
                AcadDialogHelper.Info(CadSectionTool.Core.UiNoticeText.OperationFailed("采集选项校验", error));
                return;
            }

            // 与 QP 命令行写回的是同一组 8 个字段，顺序与 QPCommands_Simple.cs:182-189 一致。
            ProfileStyleSettings s = SettingsService.Instance.Current;
            s.ZeroElevationMode =
                CadSectionTool.Core.ZeroElevationChoice.IndexToMode(cmbZeroMode.SelectedIndex);
            s.ByLayer = optByLayer.Checked;
            s.TerrainLayers = txtTerrain.Text.Trim();
            s.GeologyLayers = txtGeology.Text.Trim();
            s.AditLayers = txtAdit.Text.Trim();
            s.BoreholeEnabled = chkBorehole.Checked;
            s.BoreholeBlockName = txtBlockName.Text.Trim();
            s.BoreholeSearchRadius = radius;
            SettingsService.Instance.NotifySettingsUpdated();
            SettingsService.Instance.Save();

            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
