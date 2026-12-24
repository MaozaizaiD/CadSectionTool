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

        // V3.41.0 · CASS 高程点采集模式控件
        private ComboBox cmbSourceMode;
        private ComboBox cmbCassCombine;
        private ComboBox cmbCassPickRule;
        private ComboBox cmbCassDensity;
        private TextBox txtCassDelta;
        private Label lblCassManual;
        private Label lblCassDerived;
        private ToolTip _cassTip;
        private CheckBox chkCassUncoded;
        private CheckBox chkCassDesensitize;
        // V3.41.3 · 设置窗是打开时的草稿副本；区分「用户在本窗改了采集源」与「外部入口改了采集源」，
        // 避免非模态设置窗点确定时把主面板刚切换的模式覆盖回旧值。
        private bool _loadingV32;
        private bool _sourceModeDirtyInForm;

        private void BuildV32Tab()
        {
            // UI 审查 M2：页名与第 5 页「采集参数（插点与缓冲）」分工明确——本页专管采集源与取点口径。
            tabV32 = new TabPage { Text = "CASS 采集源与取点", Padding = new Padding(8) };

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
            btnResetStyle = new Button { Text = CadSectionTool.Core.UiNoticeText.ResetDefaults, Location = new System.Drawing.Point(224, 26), Size = new System.Drawing.Size(100, 28) };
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
                Text = "图层同源规则：本页「网格层」与「输出图层」页的「网格线图层」指向同一角色。\n输出图层页保持出厂名称时以本页为准；一旦改成自定义名称，以输出图层页为准。",
                Location = new System.Drawing.Point(10, 392),
                Size = new System.Drawing.Size(600, 72)
            };
            tabV32.Controls.Add(lblMergeN9);

            // V3.41.2 · 采集源三档：0 等高线交点（默认，原模式）/ 1 图上 CASS 高程点 / 2 混合。
            GroupBox gCass = new GroupBox
            { Text = "采集源：等高线交点 / CASS 高程点 / 混合（默认等高线交点）", Location = new System.Drawing.Point(10, 466), Size = new System.Drawing.Size(470, 152) };
            // UI 审查 H1：先建 ToolTip，四个下拉统一挂「完整值 + 解释」通道。
            _cassTip = new ToolTip();
            Label lSrc = new Label { Text = "采集源", Location = new System.Drawing.Point(12, 20), Size = new System.Drawing.Size(56, 18) };
            cmbSourceMode = new ComboBox
            { DropDownStyle = ComboBoxStyle.DropDownList, Location = new System.Drawing.Point(70, 18), Size = new System.Drawing.Size(180, 22) };
            cmbSourceMode.Items.AddRange(new object[]
            {
                // UI 审查 H1：括号里的解释移到下方派生提示 / tooltip，收起态不再出现「（综…」。
                "0 等高线交点（默认）",
                "1 图上 CASS 高程点",
                "2 混合（等高线+CASS）"
            });
            Label lCombine = new Label { Text = "高程结合", Location = new System.Drawing.Point(256, 20), Size = new System.Drawing.Size(60, 18) };
            cmbCassCombine = new ComboBox
            { DropDownStyle = ComboBoxStyle.DropDownList, Location = new System.Drawing.Point(318, 18), Size = new System.Drawing.Size(146, 22) };
            cmbCassCombine.Items.AddRange(new object[] { "0 注记优先+Z为辅", "1 只认注记", "2 只认实体Z" });
            Label lPick = new Label { Text = "取点规则", Location = new System.Drawing.Point(12, 48), Size = new System.Drawing.Size(56, 18) };
            cmbCassPickRule = new ComboBox
            { DropDownStyle = ComboBoxStyle.DropDownList, Location = new System.Drawing.Point(70, 46), Size = new System.Drawing.Size(180, 22) };
            cmbCassPickRule.Items.AddRange(new object[] { "0 线上点", "1 按间距站位最近点", "2 指定米数范围内全部点" });
            Label lDensity = new Label { Text = "采集间距", Location = new System.Drawing.Point(256, 48), Size = new System.Drawing.Size(60, 18) };
            cmbCassDensity = new ComboBox
            { DropDownStyle = ComboBoxStyle.DropDownList, Location = new System.Drawing.Point(318, 46), Size = new System.Drawing.Size(146, 22) };
            cmbCassDensity.Items.AddRange(new object[] { "自动（按比例尺）", "CASS 习惯 20m", "手动米数" });
            lblCassDerived = new Label { Text = "", Location = new System.Drawing.Point(12, 122), Size = new System.Drawing.Size(452, 16), AutoEllipsis = true };
            // V3.41.4 · 原来这个输入框没有标签，规则 C 的用户看不到「指定米数」在哪里填。
            // 标签随「取点规则 + 采集间距」切换：规则 C 固定为范围米数，手动间距档为站位间距。
            lblCassManual = new Label { Text = "手动米数", Location = new System.Drawing.Point(256, 76), Size = new System.Drawing.Size(58, 18) };
            txtCassDelta = new TextBox { Location = new System.Drawing.Point(318, 74), Size = new System.Drawing.Size(146, 20) };
            _cassTip.SetToolTip(txtCassDelta,
                "取点规则 2：这里填「指定米数范围」；取点规则 0/1 且采集间距选「手动米数」：这里填站位间距。留空按比例尺自动派生。");
            // UI 审查 H1：展开宽度按最长项留足，收起态用 tooltip 提供完整值；
            // 括号解释分别落到下方「派生」行与 tooltip，不再靠截断文本猜含义。
            FitCassCombo(cmbSourceMode, "采集源：0 等高线交点（默认，原模式）/ 1 图上 CASS 高程点 / 2 混合（等高线+CASS，按里程桶合并、实测点优先）");
            FitCassCombo(cmbCassCombine, "高程结合：0 注记优先、实体 Z 为辅（结合模式）/ 1 只认注记 / 2 只认实体 Z");
            FitCassCombo(cmbCassPickRule, "取点规则：0 线上点 / 1 按间距站位最近点（默认，间距见下方派生值）/ 2 指定米数范围内全部点（范围米数见下方派生值）");
            FitCassCombo(cmbCassDensity, "采集间距：自动（按比例尺派生，例 1:1000→5m）/ CASS 习惯 20m / 手动米数；实际 Δ 见下方派生行");
            _cassTip.SetToolTip(lblCassDerived,
                "派生值随取点规则 / 采集间距 / 比例尺实时计算；高程结合档 0 为「注记优先、实体 Z 为辅」，自动间距按比例尺派生 Δ。");
            chkCassUncoded = new CheckBox { Text = "允许无编码点（默认关，严格 CASS）", Location = new System.Drawing.Point(12, 98), Size = new System.Drawing.Size(230, 18) };
            chkCassDesensitize = new CheckBox { Text = "脱敏导出审计 CSV", Location = new System.Drawing.Point(248, 98), Size = new System.Drawing.Size(210, 18) };
            gCass.Controls.Add(lSrc); gCass.Controls.Add(cmbSourceMode);
            gCass.Controls.Add(lCombine); gCass.Controls.Add(cmbCassCombine);
            gCass.Controls.Add(lPick); gCass.Controls.Add(cmbCassPickRule);
            gCass.Controls.Add(lDensity); gCass.Controls.Add(cmbCassDensity);
            gCass.Controls.Add(lblCassManual); gCass.Controls.Add(txtCassDelta);
            gCass.Controls.Add(lblCassDerived);
            gCass.Controls.Add(chkCassUncoded); gCass.Controls.Add(chkCassDesensitize);
            cmbSourceMode.SelectedIndexChanged += CmbSourceMode_SelectedIndexChanged;
            cmbCassDensity.SelectedIndexChanged += CmbCassDensity_SelectedIndexChanged;
            cmbCassPickRule.SelectedIndexChanged += (s, e) => RefreshCassDerived();
            txtCassDelta.TextChanged += (s, e) => RefreshCassDerived();
            tabV32.Controls.Add(gCass);
            tabControl.Controls.Add(tabV32);
        }

        /// <summary>
        /// UI 审查 H1：CASS 采集页四个下拉统一给足展开宽度，收起态由 tooltip 承载完整项文本。
        /// 固定 320px 覆盖当前最长项，避免不同 DPI / 字体下 MeasureText 结果波动导致再次截断。
        /// </summary>
        private void FitCassCombo(ComboBox cbo, string explanation)
        {
            if (cbo == null) return;
            cbo.DropDownWidth = 320;
            if (_cassTip != null) _cassTip.SetToolTip(cbo, explanation);
        }

        private void LoadV32Settings()
        {
            if (tabV32 == null) return;
            _loadingV32 = true;
            cmbUnitMode.SelectedIndex = Math.Max(0, Math.Min(3, _settings.DrawingUnitMode));
            chkIncludeBlocks.Checked = _settings.IncludeBlocks;
            chkIncludeXrefs.Checked = _settings.IncludeXrefs;
            chkUseElevationPoints.Checked = _settings.UseElevationPoints;
            chkUsePreflight.Checked = _settings.UsePreflight;
            // 采集源三档：枚举护栏回落，非法值安全落到默认 0，Hybrid=2 可正常回显。
            cmbSourceMode.SelectedIndex = CadSectionTool.Core.CassEnumGuard.SourceModeToIndex(
                CadSectionTool.Core.CassEnumGuard.SourceModeForUi(_settings.SourceMode));
            cmbCassCombine.SelectedIndex = System.Math.Max(0, System.Math.Min(2,
                (int)CadSectionTool.Core.CassEnumGuard.CombineMode(_settings.CassCombineMode)));
            cmbCassPickRule.SelectedIndex = System.Math.Max(0, System.Math.Min(2,
                (int)CadSectionTool.Core.CassEnumGuard.PickRule(_settings.CassPickRule)));
            cmbCassDensity.SelectedIndex = System.Math.Max(0, System.Math.Min(2,
                (int)CadSectionTool.Core.CassEnumGuard.DensityPreset(_settings.CassDensityPreset)));
            txtCassDelta.Text = _settings.CassManualDeltaText ?? "";
            chkCassUncoded.Checked = _settings.CassAllowUncoded;
            chkCassDesensitize.Checked = _settings.CassDesensitizeExport;
            RefreshCassDerived();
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
            _loadingV32 = false;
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
            // 采集源三档保存：本窗未改过下拉、但主面板在本窗打开期间改了模式时，外部值优先。
            int globalMode = SettingsService.Instance.Current == null
                ? 0 : SettingsService.Instance.Current.SourceMode;
            _settings.SourceMode = (!_sourceModeDirtyInForm && globalMode != _sourceModeWhenOpened)
                ? globalMode
                : (int)CadSectionTool.Core.CassEnumGuard.SourceModeFromIndex(cmbSourceMode.SelectedIndex);
            _settings.CassCombineMode = cmbCassCombine.SelectedIndex;
            _settings.CassPickRule = cmbCassPickRule.SelectedIndex;
            _settings.CassDensityPreset = cmbCassDensity.SelectedIndex;
            _settings.CassManualDeltaText = txtCassDelta.Text ?? "";
            _settings.CassAllowUncoded = chkCassUncoded.Checked;
            _settings.CassDesensitizeExport = chkCassDesensitize.Checked;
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

        private void CmbSourceMode_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (!_loadingV32) _sourceModeDirtyInForm = true;
            RefreshCassDerived();
        }

        private void CmbCassDensity_SelectedIndexChanged(object sender, EventArgs e)
        {
            RefreshCassDerived();
        }

        /// <summary>派生值回显：把间距/搜索半径/里程桶随比例尺显示出来，避免参数黑盒。</summary>
        private void RefreshCassDerived()
        {
            if (lblCassDerived == null || cmbCassDensity == null) return;
            int density = cmbCassDensity.SelectedIndex;
            int pick = cmbCassPickRule == null ? 1 : cmbCassPickRule.SelectedIndex;
            // V3.41.4 · 输入标签与可用性跟随参数组合，避免「有输入框但不知道填什么/填了也不生效」。
            if (lblCassManual != null)
                lblCassManual.Text = CadSectionTool.Core.CassStationPolicy.ManualInputLabel(pick, density);
            if (txtCassDelta != null)
            {
                bool inUse = CadSectionTool.Core.CassStationPolicy.ManualInputEnabled(pick, density);
                txtCassDelta.Enabled = inUse;
                if (_cassTip != null)
                    _cassTip.SetToolTip(txtCassDelta, inUse
                        ? "取点规则 2：这里填「指定米数范围」；规则 0/1 且采集间距选「手动米数」：这里填站位间距。留空按比例尺自动派生。"
                        : "当前取点规则与采集间距组合不使用该输入框；选规则 2 或采集间距「手动米数」后生效。");
            }
            double planScale = _settings == null ? 1000 : _settings.MapScale;
            // V3.61.0 / F07：派生 Δ 回显与执行同源走 ResolveDeltaForOptions，
            // 手动米数已钳制到 [0.5, 500] m，不再出现"界面 Δ=10000m、实际按 500m"的分叉。
            double delta = density == 1 ? 20.0
                         : density == 2 ? CadSectionTool.Core.CassStationPolicy.ResolveDeltaForOptions(
                               planScale,
                               CadSectionTool.Core.CassEnumGuard.DensityPreset(density),
                               txtCassDelta == null ? "" : txtCassDelta.Text)
                         : CadSectionTool.Core.CassStationPolicy.DefaultDeltaForPlanScale(planScale);
            double bucket = CadSectionTool.Core.CassStationPolicy.MileageBucket(delta);
            if (pick == 2)
            {
                // 规则 C：手动米数框解释为「范围米数」，与站位间距解耦；留空/非法走 4Δ 派生。
                double range = CadSectionTool.Core.CassStationPolicy.ResolveManualOrAuto(
                    txtCassDelta == null ? "" : txtCassDelta.Text,
                    CadSectionTool.Core.CassStationPolicy.RangeMeters(delta));
                lblCassDerived.Text = string.Format(
                    "派生 Δ={0:F1}m（1:{1}）范围 {2:F0}m，桶 {3:F1}m",
                    delta, planScale, range, bucket);
                _cassTip.SetToolTip(lblCassDerived, string.Format(
                    "规则 2 指定米数范围：Δ={0:F1} m（比例尺 1:{1}）→ 范围 {2:F0} m（在「范围米数」框填值，留空自动），里程桶 {3:F1} m。",
                    delta, planScale, range, bucket));
            }
            else
            {
                double radius = CadSectionTool.Core.CassStationPolicy.StationNearestRadius(delta);
                lblCassDerived.Text = string.Format(
                    "派生 Δ={0:F1}m（1:{1}）半径 {2:F0}m，桶 {3:F1}m",
                    delta, planScale, radius, bucket);
                _cassTip.SetToolTip(lblCassDerived, string.Format(
                    "站位最近点：Δ={0:F1} m（比例尺 1:{1}）→ 站位搜索半径 {2:F0} m，里程桶 {3:F1} m；间距取点规则 2 时由「范围米数」框覆盖。",
                    delta, planScale, radius, bucket));
            }
        }

        private void BtnImportTemplate_Click(object sender, EventArgs e)
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Filter = "图式模板 (*.qptpl)|*.qptpl";
                if (AcadDialogHelper.ShowSystemDialog(dlg, this) != DialogResult.OK) return;
                ProfileStyleSettings loaded;
                string msg;
                if (!ProfileTemplateService.Import(dlg.FileName, out loaded, out msg))
                {
                    AcadDialogHelper.Error(msg);
                    return;
                }
                _settings.CopyFrom(loaded);
                // R2/P1-9 · 模板是全量配置（CopyFrom 反射复制所有公共属性），
                // 只刷本页会让其余页控件仍是旧值，点确定时 SaveSettings 用旧控件值回写，
                // 导入结果被大部分撤销。必须整窗重载。
                LoadSettings();
                AcadDialogHelper.Info(CadSectionTool.Core.UiNoticeText.StyleDraftLoaded(msg));
            }
        }

        private void BtnExportTemplate_Click(object sender, EventArgs e)
        {
            SaveV32Settings();
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Filter = "图式模板 (*.qptpl)|*.qptpl";
                dlg.FileName = "剖面图式.qptpl";
                if (AcadDialogHelper.ShowSystemDialog(dlg, this) != DialogResult.OK) return;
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
            AcadDialogHelper.Info(CadSectionTool.Core.UiNoticeText.SettingsDefaultsRestored);
        }

        private void BtnPreviewStyle_Click(object sender, EventArgs e)
        {
            SaveV32Settings();
            string reason;
            bool ok = _settings.ValidateStyle(out reason);
            AcadDialogHelper.Info(
                (ok ? "图式校验通过" : "图式校验失败：" + reason) + "\n\n" +
                "样例：刻度字高 " + GetHeight("TickLabel").ToString("F2", System.Globalization.CultureInfo.InvariantCulture) +
                " / 标注字高 " + GetHeight("BoreholeLabel").ToString("F2", System.Globalization.CultureInfo.InvariantCulture) +
                " / 平峒字高 " + GetHeight("AditLabel").ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + "\n" +
                "钻孔落在「" + GetLayer("Borehole") + "」层，轴标题单位 " + _settings.UnitLabel + "\n" +
                "出图时所有 TEXT 与图层均按以上配置生成。");
        }
    }
}
