using System;
using System.Collections.Generic;
using System.Windows.Forms;
using CadSectionTool.Models;
using CadSectionTool.Services;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;

namespace CadSectionTool.UI
{
    /// <summary>
    /// 参数设置对话框
    /// 包含：比例尺设置、图层设置、精度设置、样式设置
    /// </summary>
    public partial class SettingsForm : Form
    {
        #region 字段

        private ProfileStyleSettings _settings;
        private List<string> _allLayers;
        private Document _doc;
        // 事件订阅只做一次；LoadSettings 会被重置/导入反复调用。
        private bool _eventsBound = false;
        // V3.20.4：每个页签在首次显示前量一次内容外接框，切页时按内容伸缩窗体。
        private CadSectionTool.Core.UiSize[] _preferredTabSizes;
        private bool _adaptiveReady = false;
        // V3.41.3 · 本窗打开时的采集源，用于识别「主面板在设置窗打开期间改了模式」。
        private int _sourceModeWhenOpened;
        // 方案 C · 重置草稿按钮的 ToolTip（区分对象范围，避免与「恢复默认」混淆）。
        private ToolTip _resetTip;

        #endregion

        #region 构造函数

        public SettingsForm(Document doc)
        {
            _doc = doc;
            // 草稿副本：取消时直接丢弃，绝不污染全局单例。
            _settings = SettingsService.Instance.Current.Clone();

            InitializeComponent();
            InitUI();
            BuildV32Tab();   // V3.2 分部类：CASS 采集源与取点分组
            BuildAnnotationTab(); // V3.16.0 分部类：图名与比例尺注记布局
            LoadSettings();
            _sourceModeWhenOpened = _settings == null ? 0 : _settings.SourceMode;
            // V3.16.1：主工作台新增同一个总开关，切回设置窗时把它的最新值同步进来，
            // 避免「设置窗草稿还是旧值，点确定把主面板刚勾的开关又改回去」。
            this.Activated += SettingsForm_Activated;
            // V3.20.4：设置窗不再固定 760×640 撑满屏幕；按当前页签实际内容伸缩。
            this.Shown += SettingsForm_Shown;
            this.tabControl.SelectedIndexChanged += TabControl_SelectedIndexChanged;
            AcadDialogHelper.ApplyUiTokens(this);
        }

        /// <summary>
        /// V3.41.1 · 供主面板「更多设置...」调用：直接定位到「CASS 采集源与取点」页，
        /// 采集模式、结合模式、取点规则与间距在同一页，避免详细参数藏在最底部找不到。
        /// </summary>
        public void SelectCollectionSourceTab()
        {
            if (tabControl != null && tabV32 != null) tabControl.SelectedTab = tabV32;
        }

        /// <summary>同步主面板刚改过的全局项，不重载整页，保留用户在本页尚未保存的其它输入。</summary>
        private void SettingsForm_Activated(object sender, EventArgs e)
        {
            if (chkAnnotationEnabled != null)
            {
                bool on = SettingsService.Instance.Current.AnnotationEnabled;
                _settings.AnnotationEnabled = on;
                if (chkAnnotationEnabled.Checked != on)
                {
                    _loadingAnnotation = true;
                    try
                    {
                        chkAnnotationEnabled.Checked = on;
                        SyncAnnotationControls();
                    }
                    finally { _loadingAnnotation = false; }
                }
            }

            // V3.41.3 · 主面板在非模态设置窗打开期间切换采集源时回读；用户在本窗已改下拉则以其为准。
            int globalMode = SettingsService.Instance.Current == null
                ? 0 : SettingsService.Instance.Current.SourceMode;
            if (!_sourceModeDirtyInForm && globalMode != _sourceModeWhenOpened && cmbSourceMode != null)
            {
                _sourceModeWhenOpened = globalMode;
                _settings.SourceMode = globalMode;
                int idx = CadSectionTool.Core.CassEnumGuard.SourceModeToIndex(
                    CadSectionTool.Core.CassEnumGuard.SourceModeForUi(globalMode));
                if (cmbSourceMode.SelectedIndex != idx) cmbSourceMode.SelectedIndex = idx;
            }
        }

        #endregion

        #region 初始化

        private void InitUI()
        {
            this.Text = "剖面工具 - 参数设置";
            this.StartPosition = FormStartPosition.CenterScreen;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            // V3.16.1：图名与比例尺页两列布局需要更宽的可视区，
            // 原来 520 宽会把 GroupBox 标题、Label、ComboBox 文案整片截断。
            // V3.18.0：TabPage 内多行说明与底部按钮需要更多净高，
            // 原 540 高把「图名与比例尺」页的恢复默认按钮整块裁掉。
            this.ClientSize = new System.Drawing.Size(760, 640);
            // V3.19.0：可调整大小的设置窗补最小尺寸，四个页签内容不再被压掉。
            // V3.20.4：最小尺寸必须小于「比例尺」页的自适应尺寸，否则窗体收不回来。
            this.MinimumSize = new System.Drawing.Size(460, 220);
            this.Font = CadSectionTool.Core.UiDesignTokens.BodyFont();
            AcadDialogHelper.ConfigureKeys(this, btnOK, btnCancel);
            AcadDialogHelper.EnableFontScaling(this);
            AcadDialogHelper.EnableEscapeToClose(this);
        }

        /// <summary>
        /// V3.20.4 真机反馈「『更多设置』后的窗口占比太大」：原窗固定 760×640，
        /// 默认「比例尺」页只有 3 个输入框 + 1 行提示，下面约 400px 全是空白。
        /// 本方法在首次显示（AutoScale 完成）后量出每个页签的内容外接框并缓存，
        /// 之后切页只按该页需要的最小尺寸伸缩，内容多的页仍完整、内容少的页不再空一大片。
        /// </summary>
        private void SettingsForm_Shown(object sender, EventArgs e)
        {
            CapturePreferredTabSizes();
            ApplyAdaptiveSize();
        }

        private void TabControl_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (_adaptiveReady) ApplyAdaptiveSize();
        }

        private void CapturePreferredTabSizes()
        {
            int n = tabControl.TabPages.Count;
            _preferredTabSizes = new CadSectionTool.Core.UiSize[n];
            for (int i = 0; i < n; i++)
            {
                int right = 0, bottom = 0;
                bool filled = false;
                MeasurePageContent(tabControl.TabPages[i], 0, 0, ref right, ref bottom, ref filled);
                _preferredTabSizes[i] = CadSectionTool.Core.SettingsWindowPolicy
                    .PreferredTabSize(right, bottom, filled);
            }
            _adaptiveReady = true;
        }

        /// <summary>递归量内容外接框；Dock=Fill 的分组填满页面、不参与测量，改由策略给保底尺寸。</summary>
        private static void MeasurePageContent(Control parent, int offX, int offY,
            ref int right, ref int bottom, ref bool filled)
        {
            foreach (Control c in parent.Controls)
            {
                if (c.Dock != DockStyle.None) { filled = true; continue; }
                int r = offX + c.Right;
                int b = offY + c.Bottom;
                if (r > right) right = r;
                if (b > bottom) bottom = b;
                if (c.Controls.Count > 0)
                    MeasurePageContent(c, offX + c.Left, offY + c.Top,
                        ref right, ref bottom, ref filled);
            }
        }

        private void ApplyAdaptiveSize()
        {
            int idx = tabControl.SelectedIndex;
            if (!_adaptiveReady || _preferredTabSizes == null ||
                idx < 0 || idx >= _preferredTabSizes.Length) return;
            CadSectionTool.Core.UiSize tab = _preferredTabSizes[idx];
            tabControl.Size = new System.Drawing.Size(tab.Width, tab.Height);
            // V3.28.1：按钮经 AutoScale 放大后实际高度不再是设计基准 28px，
            // 按真实高度算客户区，杜绝底部「确定 / 取消」跨出客户区被裁。
            int actualButtonHeight = Math.Max(btnOK.Height, btnCancel.Height);
            CadSectionTool.Core.UiSize client =
                CadSectionTool.Core.SettingsWindowPolicy.ClientSizeFor(tab, actualButtonHeight);
            this.ClientSize = new System.Drawing.Size(client.Width, client.Height);

            int buttonY = tabControl.Bottom + CadSectionTool.Core.SettingsWindowPolicy.ButtonGap;
            btnCancel.Location = new System.Drawing.Point(
                client.Width - btnOK.Width - btnCancel.Width - 20, buttonY);
            btnOK.Location = new System.Drawing.Point(
                client.Width - btnOK.Width - 12, buttonY);
        }

        private void LoadSettings()
        {
            // 精度
            numDistPrec.Value = _settings.DistancePrecision;
            numElevPrec.Value = _settings.ElevationPrecision;
            numCoordPrec.Value = _settings.CoordinatePrecision;

            // V3.21.0：零高程多级回退开关（F2）。下拉项 0=关闭 / 1=启用，与 ZeroElevationStrategy 同义。
            cboZeroStrategy.SelectedIndex = (_settings.ZeroElevationStrategy == 1) ? 1 : 0;

            // 图层
            txtProfileLayer.Text = _settings.ProfileLineLayer;
            txtAxisLayer.Text = _settings.AxisLayer;
            txtGridLayer.Text = _settings.GridLayer;
            txtTextLayer.Text = _settings.TextLayer;
            txtTitleLayer.Text = _settings.TitleLayer;

            // 显示选项
            chkGrid.Checked = _settings.ShowGridLines;
            chkKeyPoints.Checked = _settings.ShowKeyPointNumbers;
            chkScaleBar.Checked = _settings.ShowScaleBar;
            chkDirection.Checked = _settings.ShowDirection;

            // 标题
            txtTitle.Text = _settings.DefaultTitle;

            // V3.33.0 · 界面缓冲值直接绑定真正生效的 ExtendDistance。
            // 旧 BufferAsPercent / BufferPercent / ScanBufferUnits 三个字段只留在配置里
            // 兼容老版本反序列化，不再驱动采集；百分比勾选框退役为只读说明。
            chkBufferPercent.Checked = false;
            chkBufferPercent.Enabled = false;
            double bufferValue = _settings.ExtendDistance;
            numBuffer.Value = (decimal)Math.Max(0.0, Math.Min(100000.0,
                double.IsNaN(bufferValue) || double.IsInfinity(bufferValue) ? 10.0 : bufferValue));
            numSamplePoints.Value = Math.Max(numSamplePoints.Minimum,
                Math.Min(numSamplePoints.Maximum, (decimal)_settings.SamplePointsPerCurve));
            txtTextStyle.Text = _settings.TextStyleName ?? "";
            txtProfileLinetype.Text = _settings.ProfileLineLinetype ?? "";
            chkAutoInsert.Checked = CadSectionTool.Core.InsertionPointPolicy.IsAuto(_settings.InsertPointMode);

            LoadV32Settings();
            LoadAnnotationSettings();

            if (!_eventsBound)
            {
                // 订阅控件变更以实时更新预览
                numDistPrec.ValueChanged += (s, e) => { _settings.DistancePrecision = (int)numDistPrec.Value; };
                numElevPrec.ValueChanged += (s, e) => { _settings.ElevationPrecision = (int)numElevPrec.Value; };
                numCoordPrec.ValueChanged += (s, e) => { _settings.CoordinatePrecision = (int)numCoordPrec.Value; };

                cboZeroStrategy.SelectedIndexChanged += (s, e) =>
                {
                    if (cboZeroStrategy.SelectedIndex >= 0)
                        _settings.ZeroElevationStrategy = cboZeroStrategy.SelectedIndex == 1 ? 1 : 0;
                };

                txtProfileLayer.TextChanged += (s, e) => { _settings.ProfileLineLayer = txtProfileLayer.Text; };
                txtAxisLayer.TextChanged += (s, e) => { _settings.AxisLayer = txtAxisLayer.Text; };
                txtGridLayer.TextChanged += (s, e) => { _settings.GridLayer = txtGridLayer.Text; };
                txtTextLayer.TextChanged += (s, e) => { _settings.TextLayer = txtTextLayer.Text; };
                txtTitleLayer.TextChanged += (s, e) => { _settings.TitleLayer = txtTitleLayer.Text; };

                chkGrid.CheckedChanged += (s, e) => { _settings.ShowGridLines = chkGrid.Checked; };
                chkKeyPoints.CheckedChanged += (s, e) => { _settings.ShowKeyPointNumbers = chkKeyPoints.Checked; };
                chkScaleBar.CheckedChanged += (s, e) => { _settings.ShowScaleBar = chkScaleBar.Checked; };
                chkDirection.CheckedChanged += (s, e) => { _settings.ShowDirection = chkDirection.Checked; };

                txtTitle.TextChanged += (s, e) => { _settings.DefaultTitle = txtTitle.Text; };

                // A1 · 采集参数与草稿双向绑定，保存时由 SaveSettings 统一提交。
                // V3.33.0 · 缓冲入口连通：此处写的值就是 QP 采集实际使用的外扩距离。
                chkBufferPercent.CheckedChanged += (s, e) => { /* 百分比模式退役，控件只读 */ };
                numBuffer.ValueChanged += (s, e) => { _settings.ExtendDistance = (double)numBuffer.Value; };
                numSamplePoints.ValueChanged += (s, e) => { _settings.SamplePointsPerCurve = (int)numSamplePoints.Value; };
                txtTextStyle.TextChanged += (s, e) => { _settings.TextStyleName = txtTextStyle.Text; };
                txtProfileLinetype.TextChanged += (s, e) => { _settings.ProfileLineLinetype = txtProfileLinetype.Text; };
                chkAutoInsert.CheckedChanged += (s, e) =>
                {
                    _settings.InsertPointMode = CadSectionTool.Core.InsertionPointPolicy.FromAuto(chkAutoInsert.Checked);
                };
                // R2/P1-8 · 扫描配置四个按钮订阅也必须只做一次；
                // 否则「重置为默认 / 导入配置」再次 LoadSettings 时订阅累加，点一次移除删两行。
                btnAddContour.Click += (s, e) =>
                {
                    if (!string.IsNullOrEmpty(txtNewLayer.Text.Trim()) && !lstContourLayers.Items.Contains(txtNewLayer.Text.Trim()))
                    {
                        lstContourLayers.Items.Add(txtNewLayer.Text.Trim());
                        txtNewLayer.Clear();
                    }
                };
                btnRemoveContour.Click += (s, e) =>
                {
                    if (lstContourLayers.SelectedIndex >= 0)
                        lstContourLayers.Items.RemoveAt(lstContourLayers.SelectedIndex);
                };
                btnAddElevation.Click += (s, e) =>
                {
                    if (!string.IsNullOrEmpty(txtNewLayer.Text.Trim()) && !lstElevationLayers.Items.Contains(txtNewLayer.Text.Trim()))
                    {
                        lstElevationLayers.Items.Add(txtNewLayer.Text.Trim());
                        txtNewLayer.Clear();
                    }
                };
                btnRemoveElevation.Click += (s, e) =>
                {
                    if (lstElevationLayers.SelectedIndex >= 0)
                        lstElevationLayers.Items.RemoveAt(lstElevationLayers.SelectedIndex);
                };
                _eventsBound = true;
            }

            // 扫描配置
            lstContourLayers.Items.Clear();
            lstElevationLayers.Items.Clear();
            lstContourLayers.Items.AddRange(_settings.ContourLayers.ToArray());
            lstElevationLayers.Items.AddRange(_settings.ElevationTextLayers.ToArray());
            txtSearchRadius.Text = _settings.ElevationTextSearchRadius.ToString(System.Globalization.CultureInfo.InvariantCulture);

        }

        private bool SaveSettings()
        {
            // 精度
            _settings.DistancePrecision = (int)numDistPrec.Value;
            _settings.ElevationPrecision = (int)numElevPrec.Value;
            _settings.CoordinatePrecision = (int)numCoordPrec.Value;

            // V3.21.0：零高程多级回退开关（F2）。
            _settings.ZeroElevationStrategy = cboZeroStrategy.SelectedIndex == 1 ? 1 : 0;

            // 图层
            _settings.ProfileLineLayer = txtProfileLayer.Text.Trim();
            _settings.AxisLayer = txtAxisLayer.Text.Trim();
            _settings.GridLayer = txtGridLayer.Text.Trim();
            _settings.TextLayer = txtTextLayer.Text.Trim();
            _settings.TitleLayer = txtTitleLayer.Text.Trim();

            // 显示选项
            _settings.ShowGridLines = chkGrid.Checked;
            _settings.ShowKeyPointNumbers = chkKeyPoints.Checked;
            _settings.ShowScaleBar = chkScaleBar.Checked;
            _settings.ShowDirection = chkDirection.Checked;

            // 标题
            _settings.DefaultTitle = txtTitle.Text.Trim();

            // A1 · 采集参数（唯一可写入口）：直接写 ExtendDistance，QP 定稿链读同一个字段。
            _settings.ExtendDistance = (double)numBuffer.Value;
            _settings.SamplePointsPerCurve = (int)numSamplePoints.Value;
            _settings.TextStyleName = txtTextStyle.Text.Trim();
            _settings.ProfileLineLinetype = txtProfileLinetype.Text.Trim();
            _settings.InsertPointMode = CadSectionTool.Core.InsertionPointPolicy.FromAuto(chkAutoInsert.Checked);

            // 扫描配置
            _settings.ContourLayers.Clear();
            foreach (var item in lstContourLayers.Items)
                _settings.ContourLayers.Add(item.ToString());
            _settings.ElevationTextLayers.Clear();
            foreach (var item in lstElevationLayers.Items)
                _settings.ElevationTextLayers.Add(item.ToString());
            if (Utils.UiInteractionRules.TryParseFinite(txtSearchRadius.Text, out double radius) && radius > 0)
                _settings.ElevationTextSearchRadius = radius;

            SaveV32Settings();
            SaveAnnotationSettings();

            // V3.40.0 / S-05 · 提交前把"外部快捷控件可写、本窗不管理"的字段从当前全局
            // 同步回草稿，避免旧草稿整份 CopyFrom 回滚主面板/预览窗刚保存的修改。
            // 这些字段由主面板快捷控件（ZeroElevationMode）与预览窗
            // （HorizontalScale/VerticalScale）在非模态设置窗打开期间直接写全局。
            var live = SettingsService.Instance.Current;
            if (live != null)
            {
                _settings.ZeroElevationMode = live.ZeroElevationMode;
                _settings.HorizontalScale = live.HorizontalScale;
                _settings.VerticalScale = live.VerticalScale;
            }

            // 只有点「确定」才把草稿提交到全局并写盘、广播刷新。
            SettingsService.Instance.Current.CopyFrom(_settings);
            bool saved = SettingsService.Instance.Save();
            if (saved) SettingsService.Instance.NotifySettingsUpdated();
            return saved;
        }

        #endregion

        #region 事件处理

        private void btnOK_Click(object sender, EventArgs e)
        {
            // V3.40.0 / S-09 · 保存失败时保留窗口与草稿、明确提示，不再谎报"已保存"并关窗。
            bool saved = SaveSettings();
            if (!saved)
            {
                AcadDialogHelper.Error(CadSectionTool.Core.UiNoticeText.ConfigSaveFailed());
                return;
            }
            this.DialogResult = DialogResult.OK;
            this.Close();
        }

        private void btnCancel_Click(object sender, EventArgs e)
        {
            this.DialogResult = DialogResult.Cancel;
            this.Close();
        }

        private void btnReset_Click(object sender, EventArgs e)
        {
            if (AcadDialogHelper.Confirm(CadSectionTool.Core.UiNoticeText.ResetSettingsConfirm) == DialogResult.Yes)
            {
                // 只重置草稿，不立刻改全局设置。
                _settings = new ProfileStyleSettings();
                LoadSettings();
            }
        }

        private void btnImport_Click(object sender, EventArgs e)
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Filter = "配置文件 (*.json)|*.json|所有文件 (*.*)|*.*";
                dlg.Title = "导入配置";
                if (AcadDialogHelper.ShowSystemDialog(dlg, this) == DialogResult.OK)
                {
                    ProfileStyleSettings draft;
                    if (SettingsService.Instance.TryLoadDraft(dlg.FileName, out draft))
                    {
                        _settings = draft;
                        LoadSettings();
                        AcadDialogHelper.Info(CadSectionTool.Core.UiNoticeText.ConfigImportOk);
                    }
                    else
                    {
                        AcadDialogHelper.Error(CadSectionTool.Core.UiNoticeText.ConfigImportFailed);
                    }
                }
            }
        }

        private void btnExport_Click(object sender, EventArgs e)
        {
            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Filter = "配置文件 (*.json)|*.json|所有文件 (*.*)|*.*";
                dlg.Title = "导出配置";
                dlg.FileName = "settings.json";
                if (AcadDialogHelper.ShowSystemDialog(dlg, this) == DialogResult.OK)
                {
                    SaveSettings(); // 先保存当前
                    if (SettingsService.Instance.ExportToFile(dlg.FileName))
                    {
                        AcadDialogHelper.Info(CadSectionTool.Core.UiNoticeText.ConfigExportOk);
                    }
                    else
                    {
                        AcadDialogHelper.Error(CadSectionTool.Core.UiNoticeText.ConfigExportFailed);
                    }
                }
            }
        }

        private void btnDetectLayers_Click(object sender, EventArgs e)
        {
            // 从当前图纸检测所有图层
            try
            {
                if (_doc != null)
                {
                    using (Transaction tr = _doc.Database.TransactionManager.StartTransaction())
                    {
                        List<string> layers = new List<string>();
                        LayerTable lt = tr.GetObject(_doc.Database.LayerTableId,
                            OpenMode.ForRead) as LayerTable;
                        if (lt != null)
                        {
                            foreach (ObjectId id in lt)
                            {
                                LayerTableRecord ltr = tr.GetObject(id,
                                    OpenMode.ForRead) as LayerTableRecord;
                                if (ltr != null)
                                    layers.Add(ltr.Name);
                            }
                        }
                        tr.Commit();

                        _allLayers = layers;
                        AcadDialogHelper.Info(CadSectionTool.Core.UiNoticeText.LayersDetected(layers.Count));
                    }
                }
            }
            catch (Exception ex)
            {
                AcadDialogHelper.Error(CadSectionTool.Core.UiNoticeText.OperationFailed("检测图层", ex.Message));
            }
        }

        #endregion

        #region Windows 窗体设计器代码（简化版）

        private System.ComponentModel.IContainer components = null;

        private TabControl tabControl;
        private TabPage tabLayers;
        private TabPage tabPrecision;
        private TabPage tabStyle;
        private TabPage tabScan;
        // A1 · 原诊断面板（QPTOOL / QPDIAG）的可写参数并入设置窗，采集侧只剩这一处入口。
        private TabPage tabCollect;
        private CheckBox chkBufferPercent;
        private NumericUpDown numBuffer;
        private NumericUpDown numSamplePoints;
        private TextBox txtTextStyle;
        private TextBox txtProfileLinetype;
        // R2 · 出图插入点策略：默认手动指定，勾选后改为视图中心自动落点。
        private CheckBox chkAutoInsert;

        private ListBox lstContourLayers;
        private ListBox lstElevationLayers;
        private TextBox txtNewLayer;
        private Button btnAddContour;
        private Button btnRemoveContour;
        private Button btnAddElevation;
        private Button btnRemoveElevation;
        private TextBox txtSearchRadius;
        private Label lblSearchRadius;

        private TextBox txtProfileLayer;
        private TextBox txtAxisLayer;
        private TextBox txtGridLayer;
        private TextBox txtTextLayer;
        private TextBox txtTitleLayer;

        private NumericUpDown numDistPrec;
        private NumericUpDown numElevPrec;
        private NumericUpDown numCoordPrec;

        private CheckBox chkGrid;
        private CheckBox chkKeyPoints;
        private CheckBox chkScaleBar;
        private CheckBox chkDirection;
        private TextBox txtTitle;

        // V3.21.0：零高程多级回退开关（F2）——可见入口；默认 0（关），不改变既有 0 值四档语义。
        private ComboBox cboZeroStrategy;

        private Button btnOK;
        private Button btnCancel;
        private Button btnReset;
        private Button btnImport;
        private Button btnExport;

        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
                components.Dispose();
            base.Dispose(disposing);
        }

        private void InitializeComponent()
        {
            this.tabControl = new System.Windows.Forms.TabControl();
            this.tabLayers = new System.Windows.Forms.TabPage();
            this.tabPrecision = new System.Windows.Forms.TabPage();
            this.tabStyle = new System.Windows.Forms.TabPage();
            this.tabScan = new System.Windows.Forms.TabPage();
            this.tabCollect = new System.Windows.Forms.TabPage();

            this.chkBufferPercent = new System.Windows.Forms.CheckBox();
            this.numBuffer = new System.Windows.Forms.NumericUpDown();
            this.numSamplePoints = new System.Windows.Forms.NumericUpDown();
            this.txtTextStyle = new System.Windows.Forms.TextBox();
            this.txtProfileLinetype = new System.Windows.Forms.TextBox();
            this.chkAutoInsert = new System.Windows.Forms.CheckBox();

            this.txtProfileLayer = new System.Windows.Forms.TextBox();
            this.txtAxisLayer = new System.Windows.Forms.TextBox();
            this.txtGridLayer = new System.Windows.Forms.TextBox();
            this.txtTextLayer = new System.Windows.Forms.TextBox();
            this.txtTitleLayer = new System.Windows.Forms.TextBox();

            this.numDistPrec = new System.Windows.Forms.NumericUpDown();
            this.numElevPrec = new System.Windows.Forms.NumericUpDown();
            this.numCoordPrec = new System.Windows.Forms.NumericUpDown();

            this.chkGrid = new System.Windows.Forms.CheckBox();
            this.chkKeyPoints = new System.Windows.Forms.CheckBox();
            this.chkScaleBar = new System.Windows.Forms.CheckBox();
            this.chkDirection = new System.Windows.Forms.CheckBox();
            this.txtTitle = new System.Windows.Forms.TextBox();
            this.cboZeroStrategy = new System.Windows.Forms.ComboBox();

            this.btnOK = new System.Windows.Forms.Button();
            this.btnCancel = new System.Windows.Forms.Button();
            this.btnReset = new System.Windows.Forms.Button();
            this.btnImport = new System.Windows.Forms.Button();
            this.btnExport = new System.Windows.Forms.Button();

            this.tabControl.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.numDistPrec)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.numElevPrec)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.numCoordPrec)).BeginInit();
            this.SuspendLayout();

            // tabControl
            this.tabControl.Controls.Add(this.tabLayers);
            this.tabControl.Controls.Add(this.tabPrecision);
            this.tabControl.Controls.Add(this.tabStyle);
            this.tabControl.Controls.Add(this.tabScan);
            this.tabControl.Controls.Add(this.tabCollect);
            this.tabControl.Location = new System.Drawing.Point(10, 10);
            this.tabControl.Size = new System.Drawing.Size(740, 570);
            this.tabControl.Name = "tabControl";

            // tabLayers - 图层
            this.tabLayers.Text = "输出图层";
            this.tabLayers.Padding = new System.Windows.Forms.Padding(10);

            Label lblL1 = new Label { Text = "剖面线图层:", Location = new System.Drawing.Point(20, 20), Size = new System.Drawing.Size(100, 20) };
            txtProfileLayer.Location = new System.Drawing.Point(130, 18);
            txtProfileLayer.Size = new System.Drawing.Size(200, 20);
            txtProfileLayer.Name = "txtProfileLayer";

            Label lblL2 = new Label { Text = "坐标轴图层:", Location = new System.Drawing.Point(20, 50), Size = new System.Drawing.Size(100, 20) };
            txtAxisLayer.Location = new System.Drawing.Point(130, 48);
            txtAxisLayer.Size = new System.Drawing.Size(200, 20);
            txtAxisLayer.Name = "txtAxisLayer";

            Label lblL3 = new Label { Text = "网格线图层:", Location = new System.Drawing.Point(20, 80), Size = new System.Drawing.Size(100, 20) };
            txtGridLayer.Location = new System.Drawing.Point(130, 78);
            txtGridLayer.Size = new System.Drawing.Size(200, 20);
            txtGridLayer.Name = "txtGridLayer";

            Label lblL4 = new Label { Text = "标注文字图层:", Location = new System.Drawing.Point(20, 110), Size = new System.Drawing.Size(100, 20) };
            txtTextLayer.Location = new System.Drawing.Point(130, 108);
            txtTextLayer.Size = new System.Drawing.Size(200, 20);
            txtTextLayer.Name = "txtTextLayer";

            Label lblL5 = new Label { Text = "标题图层:", Location = new System.Drawing.Point(20, 140), Size = new System.Drawing.Size(100, 20) };
            txtTitleLayer.Location = new System.Drawing.Point(130, 138);
            txtTitleLayer.Size = new System.Drawing.Size(200, 20);
            txtTitleLayer.Name = "txtTitleLayer";

            Button btnDetect = new Button { Text = "检测当前图纸图层", Location = new System.Drawing.Point(20, 180), Size = new System.Drawing.Size(150, 25) };
            btnDetect.Click += new EventHandler(btnDetectLayers_Click);

            this.tabLayers.Controls.Add(lblL1);
            this.tabLayers.Controls.Add(txtProfileLayer);
            this.tabLayers.Controls.Add(lblL2);
            this.tabLayers.Controls.Add(txtAxisLayer);
            this.tabLayers.Controls.Add(lblL3);
            this.tabLayers.Controls.Add(txtGridLayer);
            this.tabLayers.Controls.Add(lblL4);
            this.tabLayers.Controls.Add(txtTextLayer);
            this.tabLayers.Controls.Add(lblL5);
            this.tabLayers.Controls.Add(txtTitleLayer);
            this.tabLayers.Controls.Add(btnDetect);
            // N9 · 明示：五项输出图层已桥接进 QP 定稿成图器，改后优先于「CASS 采集源与取点」页的同名角色。
            Label lblLayersN9 = new Label
            {
                Text = "以上 5 项现在直接作用于定稿成图器；改动后优先于「CASS 采集源与取点」页的同名图层角色。\n保持出厂名称时不改变图面，恢复出厂名称即取消覆盖。",
                Location = new System.Drawing.Point(20, 212),
                // M-6 · 高度 620×72 为 D5「多行说明逐项加高」护栏锁定值，保持不变防截断；
                // 仅上移 3px 贴近按钮 + 文本次级色降低视觉重量，消除「说明过重/留白」观感。
                Size = new System.Drawing.Size(620, 72),
                ForeColor = CadSectionTool.Core.UiDesignTokens.TextSecondary
            };
            this.tabLayers.Controls.Add(lblLayersN9);

            // tabPrecision - 精度
            this.tabPrecision.Text = "精度设置";
            this.tabPrecision.Padding = new System.Windows.Forms.Padding(10);

            Label lblP1 = new Label { Text = "里程小数位数:", Location = new System.Drawing.Point(20, 20), Size = new System.Drawing.Size(100, 20) };
            numDistPrec.Location = new System.Drawing.Point(130, 18);
            numDistPrec.Size = new System.Drawing.Size(80, 20);
            numDistPrec.Minimum = 0;
            numDistPrec.Maximum = 10;
            numDistPrec.Value = 2;
            numDistPrec.Name = "numDistPrec";

            Label lblP2 = new Label { Text = "高程小数位数:", Location = new System.Drawing.Point(20, 60), Size = new System.Drawing.Size(100, 20) };
            numElevPrec.Location = new System.Drawing.Point(130, 58);
            numElevPrec.Size = new System.Drawing.Size(80, 20);
            numElevPrec.Minimum = 0;
            numElevPrec.Maximum = 10;
            numElevPrec.Value = 2;
            numElevPrec.Name = "numElevPrec";

            Label lblP3 = new Label { Text = "坐标小数位数:", Location = new System.Drawing.Point(20, 100), Size = new System.Drawing.Size(100, 20) };
            numCoordPrec.Location = new System.Drawing.Point(130, 98);
            numCoordPrec.Size = new System.Drawing.Size(80, 20);
            numCoordPrec.Minimum = 0;
            numCoordPrec.Maximum = 10;
            numCoordPrec.Value = 2;
            numCoordPrec.Name = "numCoordPrec";

            this.tabPrecision.Controls.Add(lblP1);
            this.tabPrecision.Controls.Add(numDistPrec);
            this.tabPrecision.Controls.Add(lblP2);
            this.tabPrecision.Controls.Add(numElevPrec);
            this.tabPrecision.Controls.Add(lblP3);
            this.tabPrecision.Controls.Add(numCoordPrec);
            // N9 · 明示限定范围：三项精度只影响导出，不改图面数字，避免用户误判为「改了没反应」。
            Label lblPrecN9 = new Label
            {
                Text = "以上 3 项仅对导出 TXT / CSV 生效，不改变图面上的数字位数。下方 4 项为图面标尺刻度本身。",
                Location = new System.Drawing.Point(20, 140),
                Size = new System.Drawing.Size(620, 44)
            };
            this.tabPrecision.Controls.Add(lblPrecN9);

            // V3.21.0 · 标尺精度（作用于图面刻度，不是导出小数位）
            // tabStyle - 样式
            this.tabStyle.Text = "显示样式";
            this.tabStyle.Padding = new System.Windows.Forms.Padding(10);

            chkGrid.Text = "显示网格线";
            chkGrid.Location = new System.Drawing.Point(20, 20);
            chkGrid.Size = new System.Drawing.Size(200, 20);
            chkGrid.Name = "chkGrid";

            // V3.16.2：主面板短标签「关键点」按用户反馈删除，这里改成完整名称，
            // 明确它管的是整组标注（编号 + 配套线段 / 引线 / 符号），不是 0 高程分类。
            chkKeyPoints.Text = "显示关键点标注（编号 / 引线 / 符号）";
            chkKeyPoints.AutoEllipsis = true;
            chkKeyPoints.Location = new System.Drawing.Point(20, 50);
            chkKeyPoints.Size = new System.Drawing.Size(300, 20);
            chkKeyPoints.Name = "chkKeyPoints";

            // V3.16.0 · E3 语义错位修正：这个开关只控制底部距离刻度数字，
            // 不控制比例尺标注；比例尺标注在「图名与比例尺」页的总勾选里。
            chkScaleBar.Text = "显示刻度读数";
            chkScaleBar.Location = new System.Drawing.Point(20, 80);
            chkScaleBar.Size = new System.Drawing.Size(200, 20);
            chkScaleBar.Name = "chkScaleBar";

            chkDirection.Text = "显示剖面方向";
            chkDirection.Location = new System.Drawing.Point(20, 110);
            chkDirection.Size = new System.Drawing.Size(200, 20);
            chkDirection.Name = "chkDirection";

            Label lblTitle = new Label { Text = "默认标题:", Location = new System.Drawing.Point(20, 150), Size = new System.Drawing.Size(80, 20) };
            txtTitle.Location = new System.Drawing.Point(110, 148);
            txtTitle.Size = new System.Drawing.Size(200, 20);
            txtTitle.Name = "txtTitle";

            // 配置管理按钮（移到样式页底部）
            btnReset.Text = CadSectionTool.Core.UiNoticeText.ResetDefaults;
            _resetTip = new ToolTip();
            _resetTip.SetToolTip(btnReset, "仅重置本窗口草稿，点「确定」后写盘。");
            btnReset.Location = new System.Drawing.Point(20, 190);
            btnReset.Size = new System.Drawing.Size(90, 25);
            btnReset.Click += new EventHandler(btnReset_Click);

            btnImport.Text = "导入配置";
            btnImport.Location = new System.Drawing.Point(120, 190);
            btnImport.Size = new System.Drawing.Size(90, 25);
            btnImport.Click += new EventHandler(btnImport_Click);

            btnExport.Text = "导出配置";
            btnExport.Location = new System.Drawing.Point(220, 190);
            btnExport.Size = new System.Drawing.Size(90, 25);
            btnExport.Click += new EventHandler(btnExport_Click);

            this.tabStyle.Controls.Add(chkGrid);
            this.tabStyle.Controls.Add(chkKeyPoints);
            this.tabStyle.Controls.Add(chkScaleBar);
            this.tabStyle.Controls.Add(chkDirection);
            this.tabStyle.Controls.Add(lblTitle);
            this.tabStyle.Controls.Add(txtTitle);
            this.tabStyle.Controls.Add(btnReset);
            this.tabStyle.Controls.Add(btnImport);
            this.tabStyle.Controls.Add(btnExport);
            // N9 · 明示：四个显示开关与默认标题都已接进定稿成图器，并说明标题的触发条件。
            Label lblStyleN9 = new Label
            {
                Text = "4 个显示开关已作用于定稿成图器。\n网格：横向按高程刻度、纵向按距离刻度，两者与标尺同源。\n关键点：取消后编号文字与配套线段、引线、符号一并取消，地形线保留；主面板同名勾选已并入此处。\n「显示刻度读数」只控制底部距离数字，比例尺标注在「图名与比例尺」页。\n「默认标题」保持「地形剖面图」时不绘制图名；改成自定义文字后显示于图框上方。\n0 高程点处理只决定 0 值点的分类去向，与本页关键点标注开关互不影响。",
                Location = new System.Drawing.Point(20, 225),
                Size = new System.Drawing.Size(700, 132)
            };
            this.tabStyle.Controls.Add(lblStyleN9);

            // tabScan - 扫描配置
            this.tabScan.Text = "扫描配置";
            this.tabScan.Padding = new System.Windows.Forms.Padding(10);

            Label lblContour = new Label { Text = "等高线图层:", Location = new System.Drawing.Point(20, 20), Size = new System.Drawing.Size(80, 20) };
            lstContourLayers = new ListBox { Location = new System.Drawing.Point(20, 45), Size = new System.Drawing.Size(200, 120) };
            
            btnAddContour = new Button { Text = "添加", Location = new System.Drawing.Point(230, 45), Size = new System.Drawing.Size(60, 25) };
            btnRemoveContour = new Button { Text = "移除", Location = new System.Drawing.Point(300, 45), Size = new System.Drawing.Size(60, 25) };
            txtNewLayer = new TextBox { Location = new System.Drawing.Point(230, 80), Size = new System.Drawing.Size(130, 20) };

            Label lblElevation = new Label { Text = "高程文字图层:", Location = new System.Drawing.Point(20, 180), Size = new System.Drawing.Size(100, 20) };
            lstElevationLayers = new ListBox { Location = new System.Drawing.Point(20, 205), Size = new System.Drawing.Size(200, 80) };
            
            btnAddElevation = new Button { Text = "添加", Location = new System.Drawing.Point(230, 205), Size = new System.Drawing.Size(60, 25) };
            btnRemoveElevation = new Button { Text = "移除", Location = new System.Drawing.Point(300, 205), Size = new System.Drawing.Size(60, 25) };

            lblSearchRadius = new Label { Text = "高程文字搜索半径:", Location = new System.Drawing.Point(20, 300), Size = new System.Drawing.Size(120, 20), AutoEllipsis = true };
            txtSearchRadius = new TextBox { Location = new System.Drawing.Point(150, 298), Size = new System.Drawing.Size(100, 20) };

            Label lblScanHint = new Label
            {
                Text = "提示：可使用通配符 '*' 匹配多个图层，如 '等高线-*'",
                Location = new System.Drawing.Point(20, 340),
                Size = new System.Drawing.Size(440, 20),
                AutoEllipsis = true,
                ForeColor = CadSectionTool.Core.UiDesignTokens.TextSecondary
            };

            this.tabScan.Controls.Add(lblContour);
            this.tabScan.Controls.Add(lstContourLayers);
            this.tabScan.Controls.Add(btnAddContour);
            this.tabScan.Controls.Add(btnRemoveContour);
            this.tabScan.Controls.Add(txtNewLayer);
            this.tabScan.Controls.Add(lblElevation);
            this.tabScan.Controls.Add(lstElevationLayers);
            this.tabScan.Controls.Add(btnAddElevation);
            this.tabScan.Controls.Add(btnRemoveElevation);
            this.tabScan.Controls.Add(lblSearchRadius);
            this.tabScan.Controls.Add(txtSearchRadius);
            this.tabScan.Controls.Add(lblScanHint);

            // V3.21.0 · F2：零高程多级回退可见开关。默认 0（关）不改变既有 0 值四档语义；
            // 选 1 时 Z≈0 的交点依次回退 注记 → 邻近高程点 → 相邻等高线内插，来源记入体检单。
            Label lblZeroStrategy = new Label { Text = "零高程多级回退:", Location = new System.Drawing.Point(20, 375), Size = new System.Drawing.Size(120, 20) };
            cboZeroStrategy.Location = new System.Drawing.Point(150, 373);
            cboZeroStrategy.Size = new System.Drawing.Size(360, 21);
            cboZeroStrategy.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
            cboZeroStrategy.Name = "cboZeroStrategy";
            cboZeroStrategy.Items.Clear();
            cboZeroStrategy.Items.Add("关闭（定稿版三档处理）");
            cboZeroStrategy.Items.Add("启用（注记/高程点/相邻等高线内插）");
            cboZeroStrategy.SelectedIndex = 0;

            Label lblZeroHint = new Label
            {
                Text = "说明：开启后，Z≈0 的交点会尝试用附近高程注记、高程点或等高线内插补出高程；\n仅当确实取不到时才按「0 值点去向」处理。默认关闭以保证老图外观不变。",
                Location = new System.Drawing.Point(20, 400),
                Size = new System.Drawing.Size(640, 44),
                ForeColor = CadSectionTool.Core.UiDesignTokens.TextSecondary
            };
            this.tabScan.Controls.Add(lblZeroStrategy);
            this.tabScan.Controls.Add(cboZeroStrategy);
            this.tabScan.Controls.Add(lblZeroHint);

            // A1 · tabCollect：原 QPTOOL 诊断面板里"应用参数 / 保存为默认"写的 5 项
            // 采集侧参数，现在统一在这里编辑并随【确定】一起落盘。诊断面板只读。
            this.tabCollect.Text = "采集参数";
            this.tabCollect.Padding = new System.Windows.Forms.Padding(10);

            // V3.20.3：原控件直接铺在 tab 页上、仅占顶部约 1/3，下方约 290px 完全空白。
            // 改为「填满页签的 GroupBox + TableLayoutPanel」，末行（说明）按 Percent 100 拉伸，
            // 把剩余高度吸收在分组边框内，杜绝页签级大段空白。
            GroupBox grpCollect = new GroupBox
            {
                Text = "采集参数（插点与缓冲）",
                Dock = DockStyle.Fill
            };
            TableLayoutPanel tlp = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 7,
                Padding = new System.Windows.Forms.Padding(12, 8, 12, 8)
            };
            tlp.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            tlp.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            // V3.20.3：5 个字段行按等百分比高度铺开，吃满页签高度，
            // 避免字段挤在顶部、中部大片空白；末行说明按 AutoSize 落在底部。
            for (int i = 0; i < 6; i++) tlp.RowStyles.Add(new RowStyle(SizeType.Percent, 16.667F));
            tlp.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            Label lblBufMode = new Label { Text = "缓冲方式:", AutoSize = true };
            chkBufferPercent.Text = "固定图面单位（百分比模式已退役）";
            chkBufferPercent.AutoSize = true;
            chkBufferPercent.Enabled = false;
            chkBufferPercent.Name = "chkBufferPercent";

            Label lblBufValue = new Label { Text = "采集缓冲:", AutoSize = true };
            numBuffer.Minimum = 0;
            numBuffer.Maximum = 100000;
            numBuffer.DecimalPlaces = 2;
            numBuffer.Value = 10;
            numBuffer.Name = "numBuffer";

            Label lblSample = new Label { Text = "曲线采样点数:", AutoSize = true };
            numSamplePoints.Minimum = 1;
            numSamplePoints.Maximum = 1000;
            numSamplePoints.Value = 10;
            numSamplePoints.Name = "numSamplePoints";

            Label lblTextStyle = new Label { Text = "文字样式:", AutoSize = true };
            txtTextStyle.Name = "txtTextStyle";
            // V3.28.1 全界面实测：TableLayoutPanel 第二列若不拉伸输入框，
            // 默认值 "Continuous" 会被截成 "Continuol"，用户会以为线型名写错。
            txtTextStyle.Dock = DockStyle.Fill;

            Label lblLinetype = new Label { Text = "剖面线型:", AutoSize = true };
            txtProfileLinetype.Name = "txtProfileLinetype";
            txtProfileLinetype.Dock = DockStyle.Fill;

            Label lblInsert = new Label { Text = "插入点:", AutoSize = true };
            chkAutoInsert.Name = "chkAutoInsert";
            chkAutoInsert.Text = "视图中心自动落点（关闭则手动指定）";
            chkAutoInsert.AutoSize = true;

            Label lblCollectHint = new Label
            {
                Text = "插点 / 缓冲参数在此设置：生成剖面时插入点默认手动指定，按需可勾选视图中心自动落点。\n采集源、取点规则与 CASS 高程结合在「CASS 采集源与取点」页设置；诊断面板只读。",
                AutoSize = true,
                ForeColor = CadSectionTool.Core.UiDesignTokens.TextSecondary,
                Anchor = System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Left
            };

            tlp.Controls.Add(lblBufMode, 0, 0);
            tlp.Controls.Add(chkBufferPercent, 1, 0);
            tlp.Controls.Add(lblBufValue, 0, 1);
            tlp.Controls.Add(numBuffer, 1, 1);
            tlp.Controls.Add(lblSample, 0, 2);
            tlp.Controls.Add(numSamplePoints, 1, 2);
            tlp.Controls.Add(lblTextStyle, 0, 3);
            tlp.Controls.Add(txtTextStyle, 1, 3);
            tlp.Controls.Add(lblLinetype, 0, 4);
            tlp.Controls.Add(txtProfileLinetype, 1, 4);
            tlp.Controls.Add(lblInsert, 0, 5);
            tlp.Controls.Add(chkAutoInsert, 1, 5);
            tlp.SetColumnSpan(lblCollectHint, 2);
            tlp.Controls.Add(lblCollectHint, 0, 6);

            grpCollect.Controls.Add(tlp);
            this.tabCollect.Controls.Add(grpCollect);

            // 底部按钮（仅保留确定/取消）
            btnCancel.Text = "取消";
            btnCancel.Location = new System.Drawing.Point(580, 590);
            btnCancel.Size = new System.Drawing.Size(80, 28);
            btnCancel.Click += new EventHandler(btnCancel_Click);

            btnOK.Text = "确定";
            btnOK.Location = new System.Drawing.Point(670, 590);
            btnOK.Size = new System.Drawing.Size(80, 28);
            btnOK.Click += new EventHandler(btnOK_Click);

            // 窗体
            this.Controls.Add(this.tabControl);
            this.Controls.Add(btnCancel);
            this.Controls.Add(btnOK);

            this.tabControl.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)(this.numDistPrec)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.numElevPrec)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.numCoordPrec)).EndInit();
            this.ResumeLayout(false);
        }

        #endregion
    }
}
