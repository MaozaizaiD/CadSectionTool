using System;
using System.Windows.Forms;
using CadSectionTool.Core;

namespace CadSectionTool.UI
{
    /// <summary>
    /// 设置窗体 V3.16.0 分部：图名与比例尺注记布局。
    /// V3.16.1：按用户真机截图重排为 740 宽双列，消除 GroupBox 标题 / Label /
    /// ComboBox 文案被截断；图名与高程系统改为显示「有效值」（空即出厂文案）。
    ///
    /// 用户口径：整组布局就是一个勾选项目，出厂默认不勾选；
    /// 勾选后默认「预设 0 勘测图 / 工程地质剖面式」，四套行业预设全部可切换。
    /// 页面只写草稿 _settings，点「确定」由 SaveSettings 统一落盘，
    /// 不产生第二个设置写入口（比例尺数值仍由「比例尺」页写入）。
    /// </summary>
    public partial class SettingsForm
    {
        private const string AnnotationDefaultText = "当前为出厂默认文案";
        private TabPage tabAnnotation;
        private CheckBox chkAnnotationEnabled;
        private ComboBox cmbAnnotationPreset;
        private TextBox txtChartTitle;
        private NumericUpDown numChartTitleHeight;
        private ComboBox cmbHeightStep;
        private CheckBox chkChartTitleUnderline;
        private TextBox txtProfileNumber;
        private TextBox txtElevationDatum;
        private CheckBox chkElevationDatumEnabled;
        private ComboBox cmbScaleSpecStyle;
        private ComboBox cmbNumberFormat;
        private CheckBox chkForceSeparate;
        private CheckBox chkShowExaggeration;
        private CheckBox chkStabilitySection;
        private TextBox txtScaleSpecLayer;
        private TextBox txtAnnotationAdvisory;
        private Label lblAnnotationNote;
        // V3.16.2：一键恢复出厂文案 + 当前文案状态提示。
        private Button btnRestoreDefaults;
        private Label lblRestoreHint;
        private bool _loadingAnnotation;

        private void BuildAnnotationTab()
        {
            tabAnnotation = new TabPage { Text = "图名与比例尺", Padding = new Padding(8) };

            // V3.59.0 · 容器净距：gEnable 底 82，gTitle/gScale 顶 88、底 286，
            // 与下方 s4(Label Top=292) 各留 6px 净距，消除原 80→82 的 4px 容器压盖。
            GroupBox gEnable = new GroupBox
            { Text = "注记布局总开关", Location = new System.Drawing.Point(10, 6), Size = new System.Drawing.Size(720, 76) };
            chkAnnotationEnabled = new CheckBox
            {
                Text = "启用图名与比例尺注记布局（默认不勾选，主工作台有同款开关）",
                Location = new System.Drawing.Point(12, 18),
                Size = new System.Drawing.Size(680, 22)
            };
            Label lblPreset = new Label
            { Text = "行业预设：", Location = new System.Drawing.Point(12, 46), Size = new System.Drawing.Size(70, 20) };
            cmbAnnotationPreset = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Location = new System.Drawing.Point(86, 44),
                Size = new System.Drawing.Size(620, 24)
            };
            cmbAnnotationPreset.Items.AddRange(new object[]
            {
                "0 勘测图 / 工程地质剖面（图名上、比例尺图名下）【默认】",
                "1 岩土勘察图例式（比例在图名左侧、基准线平齐）",
                "2 建筑统一标准式（比例在图名右侧、基准线平齐）",
                "3 挂图 / 国土空间规划式（图廓外上名、下比例与图解尺）",
                "9 自定义（按位置字段覆盖，兼容旧自由布局）"
            });
            gEnable.Controls.Add(chkAnnotationEnabled);
            gEnable.Controls.Add(lblPreset);
            gEnable.Controls.Add(cmbAnnotationPreset);

            GroupBox gTitle = new GroupBox
            { Text = "图名（GB/T 50001-2017 字高序列）", Location = new System.Drawing.Point(10, 88), Size = new System.Drawing.Size(350, 198) };
            Label l1 = new Label { Text = "图名文字", Location = new System.Drawing.Point(12, 26), Size = new System.Drawing.Size(100, 20) };
            txtChartTitle = new TextBox { Location = new System.Drawing.Point(116, 24), Size = new System.Drawing.Size(222, 22) };
            Label l2 = new Label { Text = "图名字高 mm", Location = new System.Drawing.Point(12, 56), Size = new System.Drawing.Size(100, 20) };
            numChartTitleHeight = new NumericUpDown
            {
                Location = new System.Drawing.Point(116, 54), Size = new System.Drawing.Size(100, 22),
                Minimum = 2.5M, Maximum = 20M, DecimalPlaces = 1, Increment = 0.5M, Value = 5.0M
            };
            Label l3 = new Label { Text = "比例注记字高", Location = new System.Drawing.Point(12, 86), Size = new System.Drawing.Size(100, 20) };
            cmbHeightStep = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Location = new System.Drawing.Point(116, 84), Size = new System.Drawing.Size(222, 24)
            };
            cmbHeightStep.Items.AddRange(new object[] { "比图名小一号（默认）", "比图名小二号" });
            chkChartTitleUnderline = new CheckBox
            { Text = "图名加下划线（非强制）", Location = new System.Drawing.Point(12, 120), Size = new System.Drawing.Size(320, 22) };
            Label l4 = new Label { Text = "剖面编号（两端 A / A′）", Location = new System.Drawing.Point(12, 152), Size = new System.Drawing.Size(150, 34) };
            txtProfileNumber = new TextBox { Location = new System.Drawing.Point(164, 150), Size = new System.Drawing.Size(174, 22) };
            gTitle.Controls.Add(l1); gTitle.Controls.Add(txtChartTitle);
            gTitle.Controls.Add(l2); gTitle.Controls.Add(numChartTitleHeight);
            gTitle.Controls.Add(l3); gTitle.Controls.Add(cmbHeightStep);
            gTitle.Controls.Add(chkChartTitleUnderline);
            gTitle.Controls.Add(l4); gTitle.Controls.Add(txtProfileNumber);

            GroupBox gScale = new GroupBox
            { Text = "比例尺注记（横纵统一 / 不统一自动判定）", Location = new System.Drawing.Point(370, 88), Size = new System.Drawing.Size(350, 198) };
            Label s1 = new Label { Text = "图面表达", Location = new System.Drawing.Point(10, 26), Size = new System.Drawing.Size(90, 20) };
            cmbScaleSpecStyle = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Location = new System.Drawing.Point(104, 24), Size = new System.Drawing.Size(234, 24)
            };
            cmbScaleSpecStyle.Items.AddRange(new object[]
            {
                "0 数字比例尺文字（默认）", "1 文字＋水平图解尺", "2 文字＋横垂双图解尺"
            });
            Label s2 = new Label { Text = "数字格式", Location = new System.Drawing.Point(10, 56), Size = new System.Drawing.Size(90, 20) };
            cmbNumberFormat = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Location = new System.Drawing.Point(104, 54), Size = new System.Drawing.Size(234, 24)
            };
            cmbNumberFormat.Items.AddRange(new object[] { "0 紧凑 1:1000（默认）", "1 分组 1:1 000" });
            chkForceSeparate = new CheckBox
            { Text = "横纵相等仍分列标注", Location = new System.Drawing.Point(10, 84), Size = new System.Drawing.Size(320, 20), AutoEllipsis = true };
            chkShowExaggeration = new CheckBox
            { Text = "显示垂直放大倍数", Location = new System.Drawing.Point(10, 108), Size = new System.Drawing.Size(320, 20) };
            chkStabilitySection = new CheckBox
            { Text = "边坡 / 滑坡稳定性剖面", Location = new System.Drawing.Point(10, 134), Size = new System.Drawing.Size(320, 20), AutoEllipsis = true };
            chkElevationDatumEnabled = new CheckBox
            { Text = "高程系统", Checked = false, Location = new System.Drawing.Point(10, 166), Size = new System.Drawing.Size(90, 20) };
            txtElevationDatum = new TextBox { Location = new System.Drawing.Point(104, 164), Size = new System.Drawing.Size(234, 22) };
            gScale.Controls.Add(s1); gScale.Controls.Add(cmbScaleSpecStyle);
            gScale.Controls.Add(s2); gScale.Controls.Add(cmbNumberFormat);
            gScale.Controls.Add(chkForceSeparate);
            gScale.Controls.Add(chkShowExaggeration);
            gScale.Controls.Add(chkStabilitySection);
            gScale.Controls.Add(chkElevationDatumEnabled); gScale.Controls.Add(txtElevationDatum);

            Label s4 = new Label
            { Text = "注记图层（空则复用标注文字层）", Location = new System.Drawing.Point(10, 292), Size = new System.Drawing.Size(300, 20), AutoEllipsis = true };
            txtScaleSpecLayer = new TextBox
            { Location = new System.Drawing.Point(316, 290), Size = new System.Drawing.Size(260, 22) };
            // V371 · 比例合理性提示最多 6 条，单行串接可达 871px 超出 720px 布局宽度；
            // 改为无边框只读多行文本框，自动折行并支持滚动，完整保留规范依据，不再横向截断。
            txtAnnotationAdvisory = new TextBox
            {
                Text = ScaleAdvisory.OkText,
                Location = new System.Drawing.Point(10, 316),
                Size = new System.Drawing.Size(720, 80),
                ReadOnly = true,
                Multiline = true,
                WordWrap = true,
                BorderStyle = System.Windows.Forms.BorderStyle.None,
                BackColor = tabAnnotation.BackColor,
                ForeColor = CadSectionTool.Core.UiDesignTokens.Warning,
                ScrollBars = System.Windows.Forms.ScrollBars.Vertical,
                TabStop = false
            };
            lblAnnotationNote = new Label
            {
                Text = "留空即用默认：图名 ××××项目A-A′工程地质剖面图；高程系统 1985国家高程基准。\n" +
                       "高程系统为可勾选项目，出厂默认不勾选；勾选后（需先启用注记布局总开关）才在图上标示。\n" +
                       "历史占位值（CS / 地形剖面图 / 空）自动按出厂模板处理，也可一键恢复默认文案。\n" +
                       "依据：SL 73.3-2013 3.0.6/3.0.8、GB/T 50001-2017 6.0.2/6.0.3、GB/T 50103-2010 2.2.2、GB/T 43214-2023 E.3.3.6；\n" +
                       "「显示刻度读数」只控制底部距离数字；图名含 × 与 ′，需确认当前文字样式支持。图签 / 图例仍为 P2，未宣称完全符合规范。",
                Location = new System.Drawing.Point(10, 400),
                Size = new System.Drawing.Size(720, 100),
                ForeColor = CadSectionTool.Core.UiDesignTokens.TextSecondary
            };
            btnRestoreDefaults = new Button
            {
                Text = UiNoticeText.ResetDefaults,
                Location = new System.Drawing.Point(10, 506),
                Size = new System.Drawing.Size(210, 26)
            };
            lblRestoreHint = new Label
            {
                Text = AnnotationDefaultText,
                AutoEllipsis = true,
                Location = new System.Drawing.Point(230, 510),
                Size = new System.Drawing.Size(490, 20),
                ForeColor = CadSectionTool.Core.UiDesignTokens.TextPrimary
            };

            tabAnnotation.Controls.Add(gEnable);
            tabAnnotation.Controls.Add(gTitle);
            tabAnnotation.Controls.Add(gScale);
            tabAnnotation.Controls.Add(s4);
            tabAnnotation.Controls.Add(txtScaleSpecLayer);
            tabAnnotation.Controls.Add(txtAnnotationAdvisory);
            tabAnnotation.Controls.Add(lblAnnotationNote);
            tabAnnotation.Controls.Add(btnRestoreDefaults);
            tabAnnotation.Controls.Add(lblRestoreHint);
            tabControl.Controls.Add(tabAnnotation);

            // 每个交互控件都有事件订阅 + 值读取 + 挂载，避免「看得见、改了没反应」。
            chkAnnotationEnabled.CheckedChanged += AnnotationControlChanged;
            cmbAnnotationPreset.SelectedIndexChanged += AnnotationControlChanged;
            txtChartTitle.TextChanged += AnnotationControlChanged;
            numChartTitleHeight.ValueChanged += AnnotationControlChanged;
            cmbHeightStep.SelectedIndexChanged += AnnotationControlChanged;
            chkChartTitleUnderline.CheckedChanged += AnnotationControlChanged;
            txtProfileNumber.TextChanged += AnnotationControlChanged;
            txtElevationDatum.TextChanged += AnnotationControlChanged;
            chkElevationDatumEnabled.CheckedChanged += AnnotationControlChanged;
            cmbScaleSpecStyle.SelectedIndexChanged += AnnotationControlChanged;
            cmbNumberFormat.SelectedIndexChanged += AnnotationControlChanged;
            chkForceSeparate.CheckedChanged += AnnotationControlChanged;
            chkShowExaggeration.CheckedChanged += AnnotationControlChanged;
            chkStabilitySection.CheckedChanged += AnnotationControlChanged;
            txtScaleSpecLayer.TextChanged += AnnotationControlChanged;
            // V3.16.2：一键把两个文案填回出厂值（只改草稿，点「确定」才落盘）。
            btnRestoreDefaults.Click += BtnRestoreDefaults_Click;
        }

        /// <summary>统一变更处理：同步可用性 + 实时刷新比例合理性提示，不写全局设置。</summary>
        private void AnnotationControlChanged(object sender, EventArgs e)
        {
            if (_loadingAnnotation) return;
            SyncAnnotationControls();
            RefreshAnnotationAdvisory();
            RefreshRestoreHint();
        }

        private void BtnRestoreDefaults_Click(object sender, EventArgs e)
        {
            _loadingAnnotation = true;
            try
            {
                txtChartTitle.Text = AnnotationDefaults.ChartTitle;
                txtElevationDatum.Text = AnnotationDefaults.ElevationDatum;
            }
            finally { _loadingAnnotation = false; }
            AnnotationControlChanged(this, EventArgs.Empty);
        }

        /// <summary>让「出厂默认 / 自定义」状态可见，避免用户误以为默认值没生效。</summary>
        private void RefreshRestoreHint()
        {
            if (lblRestoreHint == null) return;
            bool isDefault = txtChartTitle.Text.Trim() == AnnotationDefaults.ChartTitle &&
                             txtElevationDatum.Text.Trim() == AnnotationDefaults.ElevationDatum;
            lblRestoreHint.Text = isDefault
                ? AnnotationDefaultText
                : "当前为自定义文案，可一键恢复默认";
        }

        private void SyncAnnotationControls()
        {
            bool on = chkAnnotationEnabled.Checked;
            cmbAnnotationPreset.Enabled = on;
            txtChartTitle.Enabled = on;
            numChartTitleHeight.Enabled = on;
            cmbHeightStep.Enabled = on;
            chkChartTitleUnderline.Enabled = on;
            txtProfileNumber.Enabled = on;
            chkElevationDatumEnabled.Enabled = on;
            txtElevationDatum.Enabled = on && chkElevationDatumEnabled.Checked;
            cmbScaleSpecStyle.Enabled = on;
            cmbNumberFormat.Enabled = on;
            chkForceSeparate.Enabled = on;
            chkShowExaggeration.Enabled = on;
            chkStabilitySection.Enabled = on;
            txtScaleSpecLayer.Enabled = on;
        }

        /// <summary>只提示不拦截：放大 >5 / >10、边坡、垂直分母、常用比例五类。</summary>
        private void RefreshAnnotationAdvisory()
        {
            if (txtAnnotationAdvisory == null) return;
            int nx = _settings == null ? 1000 : _settings.HorizontalScale;
            int ny = _settings == null ? 1000 : _settings.VerticalScale;
            bool stability = chkStabilitySection.Checked;
            string[] lines = ScaleAdvisory.Evaluate(nx, ny, stability);
            // V3.16.1：极端配置最多可同时命中 6 类提示，逐行换行会溢出 44px 提示区。
            // 改为「条数 + 分号串」，由 Label 自动折行，既不丢信息也不截断。
            txtAnnotationAdvisory.Text = lines.Length == 0
                ? ScaleAdvisory.OkText
                : ScaleAdvisory.AdvisoryHeader(lines.Length) +
                  string.Join("；", lines);
        }

        private void LoadAnnotationSettings()
        {
            if (tabAnnotation == null) return;
            _loadingAnnotation = true;
            try
            {
                chkAnnotationEnabled.Checked = _settings.AnnotationEnabled;
                int presetIndex = Array.IndexOf(AnnotationLayout.SupportedPresets, _settings.AnnotationPreset);
                cmbAnnotationPreset.SelectedIndex = presetIndex < 0 ? 0 : presetIndex;
                // V3.16.1：显示「有效值」而非原始空串，旧配置升级后也能一眼看到新出厂文案；
                // 与成图器经 Normalized() 回落的是同一个纯函数，不会出现两处不一致。
                txtChartTitle.Text = AnnotationDefaults.EffectiveTitle(
                    _settings.ChartTitle, _settings.DefaultTitle);
                decimal h = (decimal)Math.Max(2.5, Math.Min(20.0,
                    double.IsNaN(_settings.ChartTitleHeight) ? 5.0 : _settings.ChartTitleHeight));
                numChartTitleHeight.Value = Math.Max(numChartTitleHeight.Minimum,
                    Math.Min(numChartTitleHeight.Maximum, h));
                cmbHeightStep.SelectedIndex = _settings.ScaleNoteHeightStep == 2 ? 1 : 0;
                chkChartTitleUnderline.Checked = _settings.ChartTitleUnderline;
                txtProfileNumber.Text = _settings.ProfileNumber ?? "";
                txtElevationDatum.Text = AnnotationDefaults.EffectiveDatum(_settings.ElevationDatum);
                chkElevationDatumEnabled.Checked = _settings.ElevationDatumEnabled;
                cmbScaleSpecStyle.SelectedIndex = Math.Max(0, Math.Min(2, _settings.ScaleSpecStyle));
                cmbNumberFormat.SelectedIndex = _settings.ScaleNumberFormat == 1 ? 1 : 0;
                chkForceSeparate.Checked = _settings.ForceSeparate;
                chkShowExaggeration.Checked = _settings.ShowExaggeration;
                chkStabilitySection.Checked = _settings.StabilitySection;
                txtScaleSpecLayer.Text = _settings.ScaleSpecLayer ?? "";
                SyncAnnotationControls();
                RefreshAnnotationAdvisory();
                RefreshRestoreHint();
            }
            finally { _loadingAnnotation = false; }
        }

        private void SaveAnnotationSettings()
        {
            if (tabAnnotation == null) return;
            _settings.AnnotationEnabled = chkAnnotationEnabled.Checked;
            int idx = cmbAnnotationPreset.SelectedIndex;
            _settings.AnnotationPreset = (idx >= 0 && idx < AnnotationLayout.SupportedPresets.Length)
                ? AnnotationLayout.SupportedPresets[idx] : 0;
            // V3.16.2：写回「有效值」而非原始输入，让历史占位值（CS / 空 / 地形剖面图）
            // 在点「确定」时完成落盘迁移；用户自定义文字原样保留。
            _settings.ChartTitle = AnnotationDefaults.EffectiveTitle(
                txtChartTitle.Text, _settings.DefaultTitle);
            _settings.ChartTitleHeight = (double)numChartTitleHeight.Value;
            _settings.ScaleNoteHeightStep = cmbHeightStep.SelectedIndex == 1 ? 2 : 1;
            _settings.ChartTitleUnderline = chkChartTitleUnderline.Checked;
            _settings.ProfileNumber = txtProfileNumber.Text.Trim();
            _settings.ElevationDatum = AnnotationDefaults.EffectiveDatum(txtElevationDatum.Text);
            _settings.ElevationDatumEnabled = chkElevationDatumEnabled.Checked;
            _settings.ChartTitlePosition = 0;
            _settings.ScaleSpecPosition = _settings.AnnotationPreset == 3 ? 1 : 0;
            _settings.ScaleSpecStyle = Math.Max(0, Math.Min(2, cmbScaleSpecStyle.SelectedIndex));
            _settings.ScaleNumberFormat = cmbNumberFormat.SelectedIndex == 1 ? 1 : 0;
            _settings.ForceSeparate = chkForceSeparate.Checked;
            _settings.ShowExaggeration = chkShowExaggeration.Checked;
            _settings.StabilitySection = chkStabilitySection.Checked;
            _settings.ScaleSpecLayer = txtScaleSpecLayer.Text.Trim();
        }
    }
}
