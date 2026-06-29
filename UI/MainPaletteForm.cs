using System;
using System.Collections.Generic;
using System.Windows.Forms;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using CadSectionTool.Core;
using CadSectionTool.Models;
using CadSectionTool.Services;
using CadSectionTool.Commands;

namespace CadSectionTool.UI
{
    /// <summary>
    /// 剖面工具主界面（非模态调色板风格）
    /// 整合所有功能：参数设置、数据展示、操作按钮、日志输出
    /// </summary>
    public partial class MainPaletteForm : Form
    {
        #region 字段

        private Document _doc;
        private SectionData _currentData;
        private List<SectionPoint> _currentPoints;

        #endregion

        #region 构造函数

        public MainPaletteForm()
        {
            InitializeComponent();
            InitUI();
            LoadSettingsToUI();
            Log("剖面工具已就绪。");
        }

        /// <summary>
        /// 获取当前活动文档
        /// </summary>
        private Document GetDoc()
        {
            return AcadApp.DocumentManager.MdiActiveDocument;
        }

        #endregion

        #region UI 初始化

        private void InitUI()
        {
            this.Text = "CAD剖面工具 v1.0";
            this.StartPosition = FormStartPosition.Manual;
            this.Size = new System.Drawing.Size(380, 600);
            this.TopMost = true;
            this.FormBorderStyle = FormBorderStyle.SizableToolWindow;
            this.ShowInTaskbar = false;
            this.Font = new System.Drawing.Font("微软雅黑", 9F);
        }

        private void LoadSettingsToUI()
        {
            ProfileStyleSettings s = SettingsService.Instance.Current;
            txtMapScale.Text = s.MapScale.ToString();
            txtHScale.Text = s.HorizontalScale.ToString();
            txtVScale.Text = s.VerticalScale.ToString();
            chkShowGrid.Checked = s.ShowGridLines;
            chkShowKeyPoints.Checked = s.ShowKeyPointNumbers;
        }

        #endregion

        #region 操作方法

        /// <summary>
        /// 选择剖面线并采集数据
        /// </summary>
        private void btnSelectProfile_Click(object sender, EventArgs e)
        {
            try
            {
                Document doc = GetDoc();
                if (doc == null)
                {
                    Log("错误：没有打开的文档。");
                    return;
                }

                Log("请在CAD中指定剖面线起点...");
                this.WindowState = FormWindowState.Minimized;

                // 使用异步方式执行CAD交互
                doc.Window.Focus();
                SendCommandToCAD("QP ");

                // 实际项目中可以通过回调方式获取结果
                // 这里简化处理，提示用户手动操作
                Log("提示：在CAD命令行中完成 QP 命令后，数据会更新。");
            }
            catch (Exception ex)
            {
                Log("错误：" + ex.Message);
            }
        }

        /// <summary>
        /// 编辑数据
        /// </summary>
        private void btnEditData_Click(object sender, EventArgs e)
        {
            try
            {
                Document doc = GetDoc();
                if (doc == null)
                {
                    Log("错误：没有打开的文档。");
                    return;
                }

                Log("打开数据编辑窗口...");

                // 从命令类中获取当前数据
                SectionData data = GetCurrentDataFromDoc(doc);
                if (data == null || data.PointCount == 0)
                {
                    Log("当前没有剖面数据，请先选择剖面线。");
                    return;
                }

                using (ProfileDataEditorForm form = new ProfileDataEditorForm(data))
                {
                    if (form.ShowDialog() == DialogResult.OK)
                    {
                        Log("数据编辑完成，已保存修改。");
                        RefreshDataGrid();
                    }
                    else
                    {
                        Log("已取消数据编辑。");
                    }
                }
            }
            catch (Exception ex)
            {
                Log("错误：" + ex.Message);
            }
        }

        /// <summary>
        /// 生成剖面图
        /// </summary>
        private void btnGenerate_Click(object sender, EventArgs e)
        {
            try
            {
                Document doc = GetDoc();
                if (doc == null)
                {
                    Log("错误：没有打开的文档。");
                    return;
                }

                SectionData data = GetCurrentDataFromDoc(doc);
                if (data == null || data.PointCount < 2)
                {
                    Log("当前没有足够的剖面数据（至少需要2个点）。");
                    return;
                }

                Log("请在CAD中指定剖面图插入位置...");
                this.WindowState = FormWindowState.Minimized;

                doc.Window.Focus();
                SendCommandToCAD("QPGEN ");

                Log("提示：在CAD命令行中完成 QPGEN 命令。");
            }
            catch (Exception ex)
            {
                Log("错误：" + ex.Message);
            }
        }

        /// <summary>
        /// 导出数据
        /// </summary>
        private void btnExport_Click(object sender, EventArgs e)
        {
            try
            {
                Document doc = GetDoc();
                SectionData data = GetCurrentDataFromDoc(doc);
                if (data == null || data.Points.Count == 0)
                {
                    Log("没有可导出的数据。");
                    return;
                }

                using (SaveFileDialog dlg = new SaveFileDialog())
                {
                    dlg.Filter = "文本文件 (*.txt)|*.txt|CSV文件 (*.csv)|*.csv";
                    dlg.Title = "导出剖面数据";
                    dlg.FileName = "剖面数据.txt";

                    if (dlg.ShowDialog() == DialogResult.OK)
                    {
                        bool success = false;
                        ProfileStyleSettings s = SettingsService.Instance.Current;

                        if (dlg.FilterIndex == 1)
                        {
                            success = DataExportService.ExportSectionPointsToTxt(
                                data.Points, dlg.FileName,
                                s.DistancePrecision, s.ElevationPrecision, s.CoordinatePrecision);
                        }
                        else
                        {
                            success = DataExportService.ExportSectionPointsToCsv(
                                data.Points, dlg.FileName,
                                s.DistancePrecision, s.ElevationPrecision, s.CoordinatePrecision);
                        }

                        if (success)
                            Log("导出成功：" + dlg.FileName);
                        else
                            Log("导出失败。");
                    }
                }
            }
            catch (Exception ex)
            {
                Log("错误：" + ex.Message);
            }
        }

        /// <summary>
        /// 查看统计信息
        /// </summary>
        private void btnStats_Click(object sender, EventArgs e)
        {
            try
            {
                Document doc = GetDoc();
                SectionData data = GetCurrentDataFromDoc(doc);
                if (data == null || data.Points.Count == 0)
                {
                    Log("没有数据可统计。");
                    return;
                }

                string report = DataExportService.GenerateStatisticsReport(data.Points);
                Log(report);
            }
            catch (Exception ex)
            {
                Log("错误：" + ex.Message);
            }
        }

        /// <summary>
        /// 参数设置
        /// </summary>
        private void btnSettings_Click(object sender, EventArgs e)
        {
            try
            {
                Document doc = GetDoc();
                using (SettingsForm dlg = new SettingsForm(doc))
                {
                    if (dlg.ShowDialog() == DialogResult.OK)
                    {
                        LoadSettingsToUI();
                        Log("设置已保存。");
                    }
                }
            }
            catch (Exception ex)
            {
                Log("错误：" + ex.Message);
            }
        }

        /// <summary>
        /// 重置
        /// </summary>
        private void btnReset_Click(object sender, EventArgs e)
        {
            if (MessageBox.Show("确定重置当前剖面数据吗？", "确认重置",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                _currentData = null;
                _currentPoints = null;
                dataGridView.Rows.Clear();
                Log("已重置所有数据。");
            }
        }

        /// <summary>
        /// 帮助
        /// </summary>
        private void btnHelp_Click(object sender, EventArgs e)
        {
            string help = "===== 剖面工具使用说明 =====\r\n" +
                          "1. 点击【选择剖面线】在CAD中拾取剖面线\r\n" +
                          "2. 程序自动采集等高线交点数据\r\n" +
                          "3. 点击【编辑数据】可修改高程值\r\n" +
                          "4. 点击【生成剖面图】在CAD中生成剖面图\r\n" +
                          "5. 支持导出TXT/CSV格式数据\r\n\r\n" +
                          "命令列表：\r\n" +
                          "  QP     - 快速切剖面（两点直线）\r\n" +
                          "  QPM    - 多段线剖面\r\n" +
                          "  QPREV  - 反转剖面方向\r\n" +
                          "  QPEDIT - 编辑剖面数据\r\n" +
                          "  QPGEN  - 生成剖面图\r\n" +
                          "  QPS    - 参数设置\r\n";

            Log(help);
        }

        #endregion

        #region 辅助方法

        /// <summary>
        /// 从文档获取当前数据
        /// 实际项目中应从命令类的共享数据获取
        /// </summary>
        private SectionData GetCurrentDataFromDoc(Document doc)
        {
            // 从命令类的静态缓存获取当前文档的剖面数据
            try
            {
                var data = CadSectionTool.Commands.SectionToolCommand.GetCurrentSectionData(doc);
                if (data != null) return data;
            }
            catch { }

            // 回退到本地缓存
            return _currentData;
        }

        /// <summary>
        /// 设置当前数据（供外部调用）
        /// </summary>
        public void SetCurrentData(SectionData data)
        {
            _currentData = data;
            RefreshDataGrid();
        }

        /// <summary>
        /// 刷新数据表格
        /// </summary>
        private void RefreshDataGrid()
        {
            dataGridView.Rows.Clear();
            if (_currentData == null) return;

            for (int i = 0; i < _currentData.PointCount; i++)
            {
                SectionPoint p = _currentData.Points[i];
                dataGridView.Rows.Add(
                    i + 1,
                    p.Distance.ToString("F2"),
                    p.Elevation.ToString("F2"),
                    p.Position.X.ToString("F2"),
                    p.Position.Y.ToString("F2"),
                    p.Annotation ?? "");
            }

            lblPointCount.Text = $"共 {_currentData.PointCount} 个点";
        }

        /// <summary>
        /// 输出日志
        /// </summary>
        private void Log(string message)
        {
            if (string.IsNullOrEmpty(message)) return;

            string timestamp = DateTime.Now.ToString("HH:mm:ss");
            txtLog.AppendText($"[{timestamp}] {message}\r\n");
            txtLog.ScrollToCaret();
        }

        private void SendCommandToCAD(string command)
        {
            Document doc = GetDoc();
            if (doc != null)
            {
                doc.SendStringToExecute(command, true, false, false);
            }
        }

        #endregion

        #region Windows 窗体设计器代码（简化版）

        private System.ComponentModel.IContainer components = null;

        private GroupBox grpScale;
        private Label lblMapScale;
        private TextBox txtMapScale;
        private Label lblHScale;
        private TextBox txtHScale;
        private Label lblVScale;
        private TextBox txtVScale;
        private CheckBox chkShowGrid;
        private CheckBox chkShowKeyPoints;

        private GroupBox grpData;
        private DataGridView dataGridView;
        private Label lblPointCount;

        private GroupBox grpAction;
        private Button btnSelectProfile;
        private Button btnEditData;
        private Button btnGenerate;
        private Button btnPreview;
        private Button btnReverse;
        private Button btnDrawNew;
        private Button btnExport;
        private Button btnBatch;
        private Button btnLoadLinetype;
        private Button btnStats;
        private Button btnSettings;
        private Button btnReset;
        private Button btnHelp;

        private GroupBox grpLog;
        private TextBox txtLog;
        private UI.PreviewForm _previewWindow;

        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
                components.Dispose();
            base.Dispose(disposing);
        }

        private void InitializeComponent()
        {
            this.grpScale = new System.Windows.Forms.GroupBox();
            this.lblMapScale = new System.Windows.Forms.Label();
            this.txtMapScale = new System.Windows.Forms.TextBox();
            this.lblHScale = new System.Windows.Forms.Label();
            this.txtHScale = new System.Windows.Forms.TextBox();
            this.lblVScale = new System.Windows.Forms.Label();
            this.txtVScale = new System.Windows.Forms.TextBox();
            this.chkShowGrid = new System.Windows.Forms.CheckBox();
            this.chkShowKeyPoints = new System.Windows.Forms.CheckBox();

            this.grpData = new System.Windows.Forms.GroupBox();
            this.dataGridView = new System.Windows.Forms.DataGridView();
            this.lblPointCount = new System.Windows.Forms.Label();

            this.grpAction = new System.Windows.Forms.GroupBox();
            this.btnSelectProfile = new System.Windows.Forms.Button();
            this.btnEditData = new System.Windows.Forms.Button();
            this.btnGenerate = new System.Windows.Forms.Button();
            this.btnPreview = new System.Windows.Forms.Button();
            this.btnReverse = new System.Windows.Forms.Button();
            this.btnDrawNew = new System.Windows.Forms.Button();
            this.btnExport = new System.Windows.Forms.Button();
            this.btnBatch = new System.Windows.Forms.Button();
            this.btnLoadLinetype = new System.Windows.Forms.Button();
            this.btnStats = new System.Windows.Forms.Button();
            this.btnSettings = new System.Windows.Forms.Button();
            this.btnReset = new System.Windows.Forms.Button();
            this.btnHelp = new System.Windows.Forms.Button();

            this.grpLog = new System.Windows.Forms.GroupBox();
            this.txtLog = new System.Windows.Forms.TextBox();

            this.grpScale.SuspendLayout();
            this.grpData.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.dataGridView)).BeginInit();
            this.grpAction.SuspendLayout();
            this.grpLog.SuspendLayout();
            this.SuspendLayout();

            // grpScale - 比例尺设置
            this.grpScale.Text = "参数设置";
            this.grpScale.Location = new System.Drawing.Point(5, 5);
            this.grpScale.Size = new System.Drawing.Size(370, 100);
            this.grpScale.Controls.Add(lblMapScale);
            this.grpScale.Controls.Add(txtMapScale);
            this.grpScale.Controls.Add(lblHScale);
            this.grpScale.Controls.Add(txtHScale);
            this.grpScale.Controls.Add(lblVScale);
            this.grpScale.Controls.Add(txtVScale);
            this.grpScale.Controls.Add(chkShowGrid);
            this.grpScale.Controls.Add(chkShowKeyPoints);

            lblMapScale.Text = "平面图 1:";
            lblMapScale.Location = new System.Drawing.Point(10, 25);
            lblMapScale.Size = new System.Drawing.Size(60, 20);
            txtMapScale.Location = new System.Drawing.Point(70, 22);
            txtMapScale.Size = new System.Drawing.Size(50, 20);
            txtMapScale.Text = "1000";

            lblHScale.Text = "横向 1:";
            lblHScale.Location = new System.Drawing.Point(10, 50);
            lblHScale.Size = new System.Drawing.Size(60, 20);
            txtHScale.Location = new System.Drawing.Point(70, 47);
            txtHScale.Size = new System.Drawing.Size(50, 20);
            txtHScale.Text = "1000";

            lblVScale.Text = "纵向 1:";
            lblVScale.Location = new System.Drawing.Point(10, 75);
            lblVScale.Size = new System.Drawing.Size(60, 20);
            txtVScale.Location = new System.Drawing.Point(70, 72);
            txtVScale.Size = new System.Drawing.Size(50, 20);
            txtVScale.Text = "500";

            chkShowGrid.Text = "网格线";
            chkShowGrid.Location = new System.Drawing.Point(150, 23);
            chkShowGrid.Size = new System.Drawing.Size(80, 20);

            chkShowKeyPoints.Text = "关键点编号";
            chkShowKeyPoints.Location = new System.Drawing.Point(150, 48);
            chkShowKeyPoints.Size = new System.Drawing.Size(100, 20);

            // grpData - 数据展示
            this.grpData.Text = "数据展示";
            this.grpData.Location = new System.Drawing.Point(5, 110);
            this.grpData.Size = new System.Drawing.Size(370, 220);
            this.grpData.Controls.Add(dataGridView);
            this.grpData.Controls.Add(lblPointCount);

            dataGridView.Location = new System.Drawing.Point(10, 20);
            dataGridView.Size = new System.Drawing.Size(350, 170);
            dataGridView.AllowUserToAddRows = false;
            dataGridView.AllowUserToDeleteRows = false;
            dataGridView.ReadOnly = true;
            dataGridView.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            dataGridView.MultiSelect = false;
            dataGridView.RowHeadersVisible = false;
            dataGridView.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;

            dataGridView.Columns.Add("colIdx", "序号");
            dataGridView.Columns.Add("colDist", "距离(m)");
            dataGridView.Columns.Add("colElev", "高程(m)");
            dataGridView.Columns.Add("colX", "X坐标");
            dataGridView.Columns.Add("colY", "Y坐标");
            dataGridView.Columns.Add("colAnno", "注释");

            dataGridView.Columns[0].Width = 45;
            dataGridView.Columns[1].Width = 65;
            dataGridView.Columns[2].Width = 65;
            dataGridView.Columns[3].Width = 65;
            dataGridView.Columns[4].Width = 65;
            dataGridView.Columns[5].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;

            lblPointCount.Text = "共 0 个点";
            lblPointCount.Location = new System.Drawing.Point(10, 195);
            lblPointCount.Size = new System.Drawing.Size(200, 20);
            lblPointCount.ForeColor = System.Drawing.Color.Gray;

            // grpAction - 操作按钮
            this.grpAction.Text = "操作";
            this.grpAction.Location = new System.Drawing.Point(5, 335);
            this.grpAction.Size = new System.Drawing.Size(370, 130);

            btnSelectProfile.Text = "选择剖面线";
            btnSelectProfile.Location = new System.Drawing.Point(10, 20);
            btnSelectProfile.Size = new System.Drawing.Size(85, 28);
            btnSelectProfile.Click += new EventHandler(btnSelectProfile_Click);

            btnEditData.Text = "编辑数据";
            btnEditData.Location = new System.Drawing.Point(100, 20);
            btnEditData.Size = new System.Drawing.Size(85, 28);
            btnEditData.Click += new EventHandler(btnEditData_Click);

            btnGenerate.Text = "生成剖面图";
            btnGenerate.Location = new System.Drawing.Point(190, 20);
            btnGenerate.Size = new System.Drawing.Size(85, 28);
            btnGenerate.Click += new EventHandler(btnGenerate_Click);

            btnPreview = new System.Windows.Forms.Button();
            btnPreview.Text = "预览";
            btnPreview.Location = new System.Drawing.Point(10, 90);
            btnPreview.Size = new System.Drawing.Size(85, 28);
            btnPreview.Click += (s, e) =>
            {
                SectionData data = GetCurrentDataFromDoc(GetDoc());
                if (data == null || data.PointCount == 0)
                {
                    Log("没有数据可预览。");
                    return;
                }

                if (_previewWindow == null || _previewWindow.IsDisposed)
                {
                    _previewWindow = new PreviewForm(data.Clone());
                    _previewWindow.Show(this);
                }
                else
                {
                    _previewWindow.UpdateData(data);
                    _previewWindow.BringToFront();
                }
            };

            btnReverse = new System.Windows.Forms.Button();
            btnReverse.Text = "反向";
            btnReverse.Location = new System.Drawing.Point(100, 90);
            btnReverse.Size = new System.Drawing.Size(85, 28);
            btnReverse.Click += (s, e) =>
            {
                var doc = GetDoc();
                var data = GetCurrentDataFromDoc(doc);
                if (data == null)
                {
                    Log("当前无剖面数据。");
                    return;
                }
                data.Reverse();
                CadSectionTool.Commands.SectionToolCommand.SaveCurrentSectionData(doc, data);
                SetCurrentData(data);
                Log("已反转剖面方向。");
            };

            btnDrawNew = new System.Windows.Forms.Button();
            btnDrawNew.Text = "绘制新剖面线";
            btnDrawNew.Location = new System.Drawing.Point(190, 90);
            btnDrawNew.Size = new System.Drawing.Size(85, 28);
            btnDrawNew.Click += (s, e) =>
            {
                StartDrawAndCapture();
            };

            btnBatch = new System.Windows.Forms.Button();
            btnBatch.Text = "批量处理";
            btnBatch.Location = new System.Drawing.Point(280, 90);
            btnBatch.Size = new System.Drawing.Size(85, 28);
            btnBatch.Click += (s, e) =>
            {
                using (var bf = new UI.BatchForm())
                {
                    if (bf.ShowDialog(this) == DialogResult.OK)
                    {
                        Log("已启动批量处理任务。");
                    }
                }
            };

            btnLoadLinetype = new System.Windows.Forms.Button();
            btnLoadLinetype.Text = "加载线型";
            btnLoadLinetype.Location = new System.Drawing.Point(280, 55);
            btnLoadLinetype.Size = new System.Drawing.Size(85, 28);
            btnLoadLinetype.Click += (s, e) =>
            {
                using (OpenFileDialog dlg = new OpenFileDialog())
                {
                    dlg.Filter = "Linetype files (*.lin)|*.lin|All files (*.*)|*.*";
                    if (dlg.ShowDialog() == DialogResult.OK)
                    {
                        string msg;
                        if (Services.LinetypeService.TryLoadFromFile(GetDoc().Database, dlg.FileName, out msg))
                            Log("线型加载请求已发出: " + msg);
                        else
                            Log("线型加载失败: " + msg);
                    }
                }
            };

            this.grpAction.Controls.Add(btnSelectProfile);
            this.grpAction.Controls.Add(btnEditData);
            this.grpAction.Controls.Add(btnGenerate);
            this.grpAction.Controls.Add(btnPreview);
            this.grpAction.Controls.Add(btnReverse);
            this.grpAction.Controls.Add(btnDrawNew);
            this.grpAction.Controls.Add(btnBatch);
            this.grpAction.Controls.Add(btnLoadLinetype);
            this.grpAction.Controls.Add(btnExport);
            this.grpAction.Controls.Add(btnStats);
            this.grpAction.Controls.Add(btnSettings);
            this.grpAction.Controls.Add(btnReset);
            this.grpAction.Controls.Add(btnHelp);

            // grpLog - 日志
            this.grpLog.Text = "操作日志";
            this.grpLog.Location = new System.Drawing.Point(5, 470);
            this.grpLog.Size = new System.Drawing.Size(370, 100);

            txtLog.Location = new System.Drawing.Point(10, 20);
            txtLog.Size = new System.Drawing.Size(350, 75);
            txtLog.Multiline = true;
            txtLog.ScrollBars = ScrollBars.Vertical;
            txtLog.ReadOnly = true;
            txtLog.BackColor = System.Drawing.Color.White;
            txtLog.Font = new System.Drawing.Font("Consolas", 9F);

            this.grpLog.Controls.Add(txtLog);

            // 订阅设置变更以更新预览
            try
            {
                Services.SettingsService.Instance.SettingsChanged += (s, ev) =>
                {
                    var data = GetCurrentDataFromDoc(GetDoc());
                    if (data != null && _previewWindow != null && !_previewWindow.IsDisposed)
                    {
                        _previewWindow.UpdateData(data);
                    }
                };
            }
            catch { }

            // MainPaletteForm
            this.AutoScaleDimensions = new System.Drawing.SizeF(6F, 12F);
            this.AutoScaleMode = AutoScaleMode.Font;
            this.ClientSize = new System.Drawing.Size(380, 580);
            this.Controls.Add(grpScale);
            this.Controls.Add(grpData);
            this.Controls.Add(grpAction);
            this.Controls.Add(grpLog);
            this.Name = "MainPaletteForm";

            this.grpScale.ResumeLayout(false);
            this.grpData.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)(this.dataGridView)).EndInit();
            this.grpAction.ResumeLayout(false);
            this.grpLog.ResumeLayout(false);
            this.ResumeLayout(false);
        }

        /// <summary>
        /// 启动绘制剖面线并自动捕获新创建的实体作为剖面线
        /// </summary>
        private void StartDrawAndCapture()
        {
            Document doc = GetDoc();
            if (doc == null)
            {
                Log("未检测到文档。");
                return;
            }

            try
            {
                Database db = doc.Database;

                // 记录绘制前的模型空间实体集合
                HashSet<ObjectId> beforeIds = new HashSet<ObjectId>();
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    BlockTable bt = tr.GetObject(db.BlockTableId, OpenMode.ForRead) as BlockTable;
                    BlockTableRecord ms = tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead) as BlockTableRecord;
                    foreach (ObjectId id in ms)
                        beforeIds.Add(id);
                    tr.Commit();
                }

                Log("请在CAD中使用 PLINE 绘制剖面线，完成后按 Enter 结束命令。程序将在结束后自动捕获新创建的实体。");

                // 订阅 CommandEnded 以检测 PLINE 结束
                CommandEventHandler handler = null;
                handler = (sender, args) =>
                {
                    try
                    {
                        string cmd = args.GlobalCommandName ?? string.Empty;
                        if (!string.Equals(cmd, "PLINE", System.StringComparison.OrdinalIgnoreCase))
                            return;

                        // 取消订阅
                        try { doc.CommandEnded -= handler; } catch { }

                        // 在事务中比较模型空间差集
                        List<ObjectId> newIds = new List<ObjectId>();
                        using (Transaction tr = db.TransactionManager.StartTransaction())
                        {
                            BlockTable bt = tr.GetObject(db.BlockTableId, OpenMode.ForRead) as BlockTable;
                            BlockTableRecord ms = tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead) as BlockTableRecord;
                            foreach (ObjectId id in ms)
                            {
                                if (!beforeIds.Contains(id))
                                {
                                    newIds.Add(id);
                                }
                            }
                            tr.Commit();
                        }

                        if (newIds.Count == 0)
                        {
                            this.Invoke(new Action(() => Log("未检测到新创建的实体，请手动选择剖面线。")));
                            return;
                        }

                        // 选择第一个符合条件的曲线实体作为剖面线（优先Polyline/Polyline3d/Line/Arc/Circle/Spline）
                        ObjectId selectedId = ObjectId.Null;
                        using (Transaction tr = db.TransactionManager.StartTransaction())
                        {
                            foreach (ObjectId id in newIds)
                            {
                                try
                                {
                                    Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                                    if (ent == null) continue;
                                    string cls = ent.GetType().Name;
                                    if (ent is Polyline || ent is Polyline3d || ent is Line || ent is Arc || ent is Circle || ent is Spline || ent is Curve)
                                    {
                                        selectedId = id;
                                        break;
                                    }
                                }
                                catch { }
                            }
                            tr.Commit();
                        }

                        if (selectedId == ObjectId.Null)
                        {
                            this.Invoke(new Action(() => Log("新创建的实体中未发现可用曲线，请手动选择。")));
                            return;
                        }

                        // 提取顶点/采样并生成 SectionData（在UI线程调用后处理结果）
                        SectionData sectionData = null;
                        using (Transaction tr = db.TransactionManager.StartTransaction())
                        {
                            Entity ent = tr.GetObject(selectedId, OpenMode.ForRead) as Entity;
                            List<Point3d> vertices = new List<Point3d>();
                            int sample = SettingsService.Instance.Current.SamplePointsPerCurve;

                            if (ent is Polyline pl)
                            {
                                for (int i = 0; i < pl.NumberOfVertices; i++)
                                    vertices.Add(pl.GetPoint3dAt(i));
                            }
                            else if (ent is Polyline3d pl3d)
                            {
                                foreach (ObjectId vid in pl3d)
                                {
                                    var v = tr.GetObject(vid, OpenMode.ForRead) as PolylineVertex3d;
                                    if (v != null) vertices.Add(v.Position);
                                }
                            }
                            else if (ent is Line ln)
                            {
                                vertices.Add(ln.StartPoint);
                                vertices.Add(ln.EndPoint);
                            }
                            else if (ent is Arc arc)
                            {
                                int n = Math.Max(2, sample);
                                double start = arc.StartAngle;
                                double end = arc.EndAngle;
                                double delta = end - start;
                                if (delta <= 0) delta += Math.PI * 2;
                                for (int i = 0; i < n; i++)
                                {
                                    double ang = start + delta * i / (n - 1);
                                    double x = arc.Center.X + arc.Radius * Math.Cos(ang);
                                    double y = arc.Center.Y + arc.Radius * Math.Sin(ang);
                                    vertices.Add(new Point3d(x, y, arc.Center.Z));
                                }
                            }
                            else if (ent is Circle cir)
                            {
                                int n = Math.Max(4, sample);
                                for (int i = 0; i < n; i++)
                                {
                                    double ang = 2 * Math.PI * i / n;
                                    double x = cir.Center.X + cir.Radius * Math.Cos(ang);
                                    double y = cir.Center.Y + cir.Radius * Math.Sin(ang);
                                    vertices.Add(new Point3d(x, y, cir.Center.Z));
                                }
                            }
                            else if (ent is Spline spline)
                            {
                                int n = Math.Max(4, sample);
                                double st = spline.StartParam;
                                double edp = spline.EndParam;
                                for (int i = 0; i < n; i++)
                                {
                                    double p = st + (edp - st) * i / (n - 1);
                                    try { vertices.Add(spline.GetPointAtParameter(p)); } catch { }
                                }
                            }
                            else if (ent is Curve curve)
                            {
                                int n = Math.Max(4, sample);
                                double st = curve.StartParam;
                                double edp = curve.EndParam;
                                for (int i = 0; i < n; i++)
                                {
                                    double p = st + (edp - st) * i / (n - 1);
                                    try { vertices.Add(curve.GetPointAtParameter(p)); } catch { }
                                }
                            }

                            if (vertices.Count >= 2)
                            {
                                sectionData = new SectionData(vertices);
                            }

                            tr.Commit();
                        }

                        if (sectionData == null)
                        {
                            this.Invoke(new Action(() => Log("无法从新创建实体中提取有效剖面顶点。")));
                            return;
                        }

                        // 扫描等高线并计算交点 - 在后台线程或UI线程均可，但更新UI需Invoke
                        this.Invoke(new Action(() => Log($"剖面线已创建：顶点数={sectionData.ProfileVertices.Count}, 长度={sectionData.TotalLength:F2}")));

                        // 计算 buffer
                        var s = SettingsService.Instance.Current;
                        double buf = s.BufferAsPercent ? (s.BufferPercent / 100.0) * sectionData.TotalLength : s.ScanBufferUnits;
                        Extents3d scanExt = CadSectionTool.Utils.GeometryHelper.GetExtents(sectionData.ProfileVertices, buf);

                        ContourScanner scanner = new ContourScanner(db);
                        scanner.IgnoreZeroElevation = true;
                        List<ContourInfo> contours = null;
                        using (Transaction tr = db.TransactionManager.StartTransaction())
                        {
                            contours = scanner.ScanInExtents(scanExt);
                            tr.Commit();
                        }

                        if (contours == null || contours.Count == 0)
                        {
                            this.Invoke(new Action(() => MessageBox.Show("未发现等高线，无法生成剖面。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning)));
                            return;
                        }

                        IntersectionCalculator calc = new IntersectionCalculator();
                        calc.RemoveZeroElevation = true;
                        calc.MaxIntersectionCount = 10000;

                        List<SectionPoint> points = calc.Calculate(sectionData, contours);
                        sectionData.ClearPoints();
                        sectionData.AddPoints(points);

                        if (sectionData.PointCount < 2)
                        {
                            this.Invoke(new Action(() => MessageBox.Show("交点不足2个，无法生成剖面。", "错误", MessageBoxButtons.OK, MessageBoxIcon.Warning)));
                            return;
                        }

                        // 保存并显示预览
                        CadSectionTool.Commands.SectionToolCommand.SaveCurrentSectionData(doc, sectionData);
                        this.Invoke(new Action(() =>
                        {
                            SetCurrentData(sectionData);
                            Log($"自动捕获并计算完成：交点={sectionData.PointCount}");

                            // 自动打开预览
                            using (var pf = new UI.PreviewForm(sectionData.Clone()))
                            {
                                pf.ShowDialog(this);
                            }

                            // After preview, ask user to confirm generation, reverse or cancel
                            var dlgRes = MessageBox.Show(
                                "是否要生成剖面图？\n[是] 直接生成  [否] 反向剖面并重新预览  [取消] 放弃",
                                "确认生成",
                                MessageBoxButtons.YesNoCancel,
                                MessageBoxIcon.Question);

                            if (dlgRes == DialogResult.Yes)
                            {
                                // Prompt user for insertion point in CAD
                                try
                                {
                                    this.WindowState = FormWindowState.Minimized;
                                    doc.Window.Focus();

                                    var ppo = new Autodesk.AutoCAD.EditorInput.PromptPointOptions("\n请指定剖面图插入位置（左下角点）:");
                                    ppo.AllowNone = false;
                                    var ppr = doc.Editor.GetPoint(ppo);

                                    this.WindowState = FormWindowState.Normal;

                                    if (ppr.Status == Autodesk.AutoCAD.EditorInput.PromptStatus.OK)
                                    {
                                        Point3d insertPt = ppr.Value;
                                        using (DocumentLock dl = doc.LockDocument())
                                        {
                                            if (SectionToolCommand.GenerateProfileDirect(doc, insertPt, out string genMsg))
                                            {
                                                Log("生成成功：" + genMsg);
                                            }
                                            else
                                            {
                                                Log("生成失败：" + genMsg);
                                                MessageBox.Show("生成失败：" + genMsg, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                                            }
                                        }
                                    }
                                    else
                                    {
                                        this.WindowState = FormWindowState.Normal;
                                        Log("用户取消了插入点选择，未生成剖面。");
                                    }
                                }
                                catch (Exception ex)
                                {
                                    try { this.WindowState = FormWindowState.Normal; } catch { }
                                    Log("生成流程出错：" + ex.Message);
                                }
                            }
                            else if (dlgRes == DialogResult.No)
                            {
                                // Reverse and re-preview
                                sectionData.Reverse();
                                CadSectionTool.Commands.SectionToolCommand.SaveCurrentSectionData(doc, sectionData);
                                this.Invoke(new Action(() =>
                                {
                                    SetCurrentData(sectionData);
                                    Log("已反转剖面，重新预览。");
                                    using (var pf2 = new UI.PreviewForm(sectionData.Clone()))
                                    {
                                        pf2.ShowDialog(this);
                                    }
                                }));
                            }
                            else
                            {
                                // Cancel - do nothing
                                this.Invoke(new Action(() => Log("用户取消生成操作。")));
                            }
                         }));
                     }
                     catch (Exception ex)
                     {
                         try { doc.CommandEnded -= handler; } catch { }
                         this.Invoke(new Action(() => Log("自动捕获时发生错误：" + ex.Message)));
                     }
                 };

                 // 订阅并发送 PLINE 命令
                 doc.CommandEnded += handler;
                 doc.SendStringToExecute("PLINE ", true, false, false);
             }
             catch (Exception ex)
             {
                 Log("启动绘制并捕获失败：" + ex.Message);
             }
         }

        #endregion
     }
 }
