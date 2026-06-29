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

        #endregion

        #region 构造函数

        public SettingsForm(Document doc)
        {
            _doc = doc;
            _settings = SettingsService.Instance.Current;

            InitializeComponent();
            InitUI();
            LoadSettings();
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
            this.ClientSize = new System.Drawing.Size(520, 500);
            this.Font = new System.Drawing.Font("微软雅黑", 9F);
        }

        private void LoadSettings()
        {
            // 比例尺
            txtMapScale.Text = _settings.MapScale.ToString();
            txtHScale.Text = _settings.HorizontalScale.ToString();
            txtVScale.Text = _settings.VerticalScale.ToString();

            // 精度
            numDistPrec.Value = _settings.DistancePrecision;
            numElevPrec.Value = _settings.ElevationPrecision;
            numCoordPrec.Value = _settings.CoordinatePrecision;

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

            // 订阅控件变更以实时更新预览
            txtMapScale.TextChanged += (s, e) => { if (int.TryParse(txtMapScale.Text, out int v)) { _settings.MapScale = v; SettingsService.Instance.NotifySettingsUpdated(); } };
            txtHScale.TextChanged += (s, e) => { if (int.TryParse(txtHScale.Text, out int v)) { _settings.HorizontalScale = v; SettingsService.Instance.NotifySettingsUpdated(); } };
            txtVScale.TextChanged += (s, e) => { if (int.TryParse(txtVScale.Text, out int v)) { _settings.VerticalScale = v; SettingsService.Instance.NotifySettingsUpdated(); } };

            numDistPrec.ValueChanged += (s, e) => { _settings.DistancePrecision = (int)numDistPrec.Value; SettingsService.Instance.NotifySettingsUpdated(); };
            numElevPrec.ValueChanged += (s, e) => { _settings.ElevationPrecision = (int)numElevPrec.Value; SettingsService.Instance.NotifySettingsUpdated(); };
            numCoordPrec.ValueChanged += (s, e) => { _settings.CoordinatePrecision = (int)numCoordPrec.Value; SettingsService.Instance.NotifySettingsUpdated(); };

            txtProfileLayer.TextChanged += (s, e) => { _settings.ProfileLineLayer = txtProfileLayer.Text; SettingsService.Instance.NotifySettingsUpdated(); };
            txtAxisLayer.TextChanged += (s, e) => { _settings.AxisLayer = txtAxisLayer.Text; SettingsService.Instance.NotifySettingsUpdated(); };
            txtGridLayer.TextChanged += (s, e) => { _settings.GridLayer = txtGridLayer.Text; SettingsService.Instance.NotifySettingsUpdated(); };
            txtTextLayer.TextChanged += (s, e) => { _settings.TextLayer = txtTextLayer.Text; SettingsService.Instance.NotifySettingsUpdated(); };
            txtTitleLayer.TextChanged += (s, e) => { _settings.TitleLayer = txtTitleLayer.Text; SettingsService.Instance.NotifySettingsUpdated(); };

            chkGrid.CheckedChanged += (s, e) => { _settings.ShowGridLines = chkGrid.Checked; SettingsService.Instance.NotifySettingsUpdated(); };
            chkKeyPoints.CheckedChanged += (s, e) => { _settings.ShowKeyPointNumbers = chkKeyPoints.Checked; SettingsService.Instance.NotifySettingsUpdated(); };
            chkScaleBar.CheckedChanged += (s, e) => { _settings.ShowScaleBar = chkScaleBar.Checked; SettingsService.Instance.NotifySettingsUpdated(); };
            chkDirection.CheckedChanged += (s, e) => { _settings.ShowDirection = chkDirection.Checked; SettingsService.Instance.NotifySettingsUpdated(); };

            txtTitle.TextChanged += (s, e) => { _settings.DefaultTitle = txtTitle.Text; SettingsService.Instance.NotifySettingsUpdated(); };
        }

        private void SaveSettings()
        {
            // 比例尺
            int val;
            if (int.TryParse(txtMapScale.Text, out val)) _settings.MapScale = val;
            if (int.TryParse(txtHScale.Text, out val)) _settings.HorizontalScale = val;
            if (int.TryParse(txtVScale.Text, out val)) _settings.VerticalScale = val;

            // 精度
            _settings.DistancePrecision = (int)numDistPrec.Value;
            _settings.ElevationPrecision = (int)numElevPrec.Value;
            _settings.CoordinatePrecision = (int)numCoordPrec.Value;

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

            // 保存到文件
            SettingsService.Instance.Save();
        }

        #endregion

        #region 事件处理

        private void btnOK_Click(object sender, EventArgs e)
        {
            SaveSettings();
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
            if (MessageBox.Show("确定重置为默认设置吗？", "确认重置",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                SettingsService.Instance.Reset();
                _settings = SettingsService.Instance.Current;
                LoadSettings();
            }
        }

        private void btnImport_Click(object sender, EventArgs e)
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Filter = "配置文件 (*.json)|*.json|所有文件 (*.*)|*.*";
                dlg.Title = "导入配置";
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    if (SettingsService.Instance.ImportFromFile(dlg.FileName))
                    {
                        _settings = SettingsService.Instance.Current;
                        LoadSettings();
                        MessageBox.Show("配置导入成功！", "提示",
                            MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    else
                    {
                        MessageBox.Show("配置导入失败！", "错误",
                            MessageBoxButtons.OK, MessageBoxIcon.Error);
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
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    SaveSettings(); // 先保存当前
                    if (SettingsService.Instance.ExportToFile(dlg.FileName))
                    {
                        MessageBox.Show("配置导出成功！", "提示",
                            MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    else
                    {
                        MessageBox.Show("配置导出失败！", "错误",
                            MessageBoxButtons.OK, MessageBoxIcon.Error);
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
                        MessageBox.Show($"检测到 {layers.Count} 个图层。\n可在下方文本框中输入图层名。",
                            "图层检测", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("检测图层失败：" + ex.Message, "错误",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        #endregion

        #region Windows 窗体设计器代码（简化版）

        private System.ComponentModel.IContainer components = null;

        private TabControl tabControl;
        private TabPage tabScale;
        private TabPage tabLayers;
        private TabPage tabPrecision;
        private TabPage tabStyle;

        private Label lblMapScale;
        private TextBox txtMapScale;
        private Label lblHScale;
        private TextBox txtHScale;
        private Label lblVScale;
        private TextBox txtVScale;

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
            this.tabScale = new System.Windows.Forms.TabPage();
            this.tabLayers = new System.Windows.Forms.TabPage();
            this.tabPrecision = new System.Windows.Forms.TabPage();
            this.tabStyle = new System.Windows.Forms.TabPage();

            this.lblMapScale = new System.Windows.Forms.Label();
            this.txtMapScale = new System.Windows.Forms.TextBox();
            this.lblHScale = new System.Windows.Forms.Label();
            this.txtHScale = new System.Windows.Forms.TextBox();
            this.lblVScale = new System.Windows.Forms.Label();
            this.txtVScale = new System.Windows.Forms.TextBox();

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
            this.tabControl.Controls.Add(this.tabScale);
            this.tabControl.Controls.Add(this.tabLayers);
            this.tabControl.Controls.Add(this.tabPrecision);
            this.tabControl.Controls.Add(this.tabStyle);
            this.tabControl.Location = new System.Drawing.Point(10, 10);
            this.tabControl.Size = new System.Drawing.Size(500, 400);
            this.tabControl.Name = "tabControl";

            // tabScale - 比例尺
            this.tabScale.Text = "比例尺";
            this.tabScale.Padding = new System.Windows.Forms.Padding(10);

            Label lbl1 = new Label { Text = "平面图比例尺 1:", Location = new System.Drawing.Point(20, 20), Size = new System.Drawing.Size(120, 20) };
            txtMapScale.Location = new System.Drawing.Point(150, 18);
            txtMapScale.Size = new System.Drawing.Size(100, 20);
            txtMapScale.Name = "txtMapScale";

            Label lbl2 = new Label { Text = "剖面横向比例尺 1:", Location = new System.Drawing.Point(20, 60), Size = new System.Drawing.Size(120, 20) };
            txtHScale.Location = new System.Drawing.Point(150, 58);
            txtHScale.Size = new System.Drawing.Size(100, 20);
            txtHScale.Name = "txtHScale";

            Label lbl3 = new Label { Text = "剖面纵向比例尺 1:", Location = new System.Drawing.Point(20, 100), Size = new System.Drawing.Size(120, 20) };
            txtVScale.Location = new System.Drawing.Point(150, 98);
            txtVScale.Size = new System.Drawing.Size(100, 20);
            txtVScale.Name = "txtVScale";

            Label lblHint = new Label
            {
                Text = "提示：纵向比例尺通常比横向大（如横向1:1000，纵向1:200），\n以突出地形起伏。",
                Location = new System.Drawing.Point(20, 150),
                Size = new System.Drawing.Size(440, 40),
                ForeColor = System.Drawing.Color.Gray
            };

            this.tabScale.Controls.Add(lbl1);
            this.tabScale.Controls.Add(txtMapScale);
            this.tabScale.Controls.Add(lbl2);
            this.tabScale.Controls.Add(txtHScale);
            this.tabScale.Controls.Add(lbl3);
            this.tabScale.Controls.Add(txtVScale);
            this.tabScale.Controls.Add(lblHint);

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

            // tabStyle - 样式
            this.tabStyle.Text = "显示样式";
            this.tabStyle.Padding = new System.Windows.Forms.Padding(10);

            chkGrid.Text = "显示网格线";
            chkGrid.Location = new System.Drawing.Point(20, 20);
            chkGrid.Size = new System.Drawing.Size(200, 20);
            chkGrid.Name = "chkGrid";

            chkKeyPoints.Text = "显示关键点编号";
            chkKeyPoints.Location = new System.Drawing.Point(20, 50);
            chkKeyPoints.Size = new System.Drawing.Size(200, 20);
            chkKeyPoints.Name = "chkKeyPoints";

            chkScaleBar.Text = "显示比例尺";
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

            this.tabStyle.Controls.Add(chkGrid);
            this.tabStyle.Controls.Add(chkKeyPoints);
            this.tabStyle.Controls.Add(chkScaleBar);
            this.tabStyle.Controls.Add(chkDirection);
            this.tabStyle.Controls.Add(lblTitle);
            this.tabStyle.Controls.Add(txtTitle);

            // 底部按钮
            btnReset.Text = "重置默认";
            btnReset.Location = new System.Drawing.Point(10, 420);
            btnReset.Size = new System.Drawing.Size(90, 28);
            btnReset.Click += new EventHandler(btnReset_Click);

            btnImport.Text = "导入配置";
            btnImport.Location = new System.Drawing.Point(110, 420);
            btnImport.Size = new System.Drawing.Size(90, 28);
            btnImport.Click += new EventHandler(btnImport_Click);

            btnExport.Text = "导出配置";
            btnExport.Location = new System.Drawing.Point(210, 420);
            btnExport.Size = new System.Drawing.Size(90, 28);
            btnExport.Click += new EventHandler(btnExport_Click);

            btnCancel.Text = "取消";
            btnCancel.Location = new System.Drawing.Point(340, 420);
            btnCancel.Size = new System.Drawing.Size(80, 28);
            btnCancel.Click += new EventHandler(btnCancel_Click);

            btnOK.Text = "确定";
            btnOK.Location = new System.Drawing.Point(430, 420);
            btnOK.Size = new System.Drawing.Size(80, 28);
            btnOK.Click += new EventHandler(btnOK_Click);

            // 窗体
            this.Controls.Add(this.tabControl);
            this.Controls.Add(btnReset);
            this.Controls.Add(btnImport);
            this.Controls.Add(btnExport);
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
