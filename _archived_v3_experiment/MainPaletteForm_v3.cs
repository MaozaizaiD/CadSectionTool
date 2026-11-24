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

        private SectionData _currentData;

        #endregion

        #region 构造函数

        public MainPaletteForm()
        {
            InitializeComponent();
            InitUI();
            LoadSettingsToUI();
            Log("剖面工具已就绪。");
            AcadDialogHelper.EnableFontScaling(this);
            AcadDialogHelper.EnableEscapeToClose(this);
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
            this.TopMost = false;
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
        /// 选择剖面线并采集数据 - 完整流程（主线程执行）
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

                Log("开始选择剖面线流程...");
                this.WindowState = FormWindowState.Minimized;

                // 1. 让用户在CAD中选择剖面线
                Autodesk.AutoCAD.EditorInput.PromptEntityOptions peo = 
                    new Autodesk.AutoCAD.EditorInput.PromptEntityOptions("\n请选择作为剖面线的直线、折线或曲线:");
                peo.SetRejectMessage("只能选择直线、折线或曲线！");
                peo.AddAllowedClass(typeof(Autodesk.AutoCAD.DatabaseServices.Line), true);
                peo.AddAllowedClass(typeof(Autodesk.AutoCAD.DatabaseServices.Polyline), true);
                peo.AddAllowedClass(typeof(Autodesk.AutoCAD.DatabaseServices.Polyline3d), true);
                peo.AddAllowedClass(typeof(Autodesk.AutoCAD.DatabaseServices.Arc), true);
                peo.AddAllowedClass(typeof(Autodesk.AutoCAD.DatabaseServices.Circle), true);
                peo.AddAllowedClass(typeof(Autodesk.AutoCAD.DatabaseServices.Spline), true);

                var per = doc.Editor.GetEntity(peo);
                
                AcadDialogHelper.RestoreAfterEditor(this);

                if (per.Status != Autodesk.AutoCAD.EditorInput.PromptStatus.OK)
                {
                    Log("用户取消了选择。");
                    return;
                }

                Log("正在读取剖面线...");

                // 2~5. 唯一业务流水线：顶点提取 → 等高线扫描 → 交点计算 → 会话保存。
                // UI 层不再直接开启事务或访问 Database，全部由 Services.ProfileWorkflow 承担。
                List<Point3d> vertices;
                string flowError;
                if (!Services.ProfileWorkflow.ExtractVertices(doc.Database, per.ObjectId,
                        Services.SettingsService.Instance.Current.SamplePointsPerCurve,
                        out vertices, out flowError))
                {
                    Log(flowError);
                    MessageBox.Show(flowError, "错误", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                SectionData sectionData;
                if (!Services.ProfileWorkflow.Compute(doc, vertices, out sectionData, out flowError))
                {
                    Log(flowError);
                    MessageBox.Show(flowError, "错误", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                SetCurrentData(sectionData);
                Log($"剖面数据采集完成！交点 {sectionData.PointCount} 个，高程范围：{sectionData.MinElevation:F2}~{sectionData.MaxElevation:F2}");
                    
                    // 7. 询问是否生成剖面图
                    var result = MessageBox.Show(
                        $"剖面数据采集完成！\n\n" +
                        $"交点数：{sectionData.PointCount}个\n" +
                        $"高程范围：{sectionData.MinElevation:F2} ~ {sectionData.MaxElevation:F2}\n\n" +
                        $"是否现在生成剖面图？",
                        "剖面数据确认",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question);

                    if (result == DialogResult.Yes)
                    {
                        // 8. 让用户选择插入点
                        this.WindowState = FormWindowState.Minimized;
                        
                        var ppo = new Autodesk.AutoCAD.EditorInput.PromptPointOptions("\n请指定剖面图插入位置（左下角点）:");
                        ppo.AllowNone = false;
                        var ppr = doc.Editor.GetPoint(ppo);
                        
                        AcadDialogHelper.RestoreAfterEditor(this);

                        if (ppr.Status == Autodesk.AutoCAD.EditorInput.PromptStatus.OK)
                        {
                            Point3d insertPt = ppr.Value;
                            using (DocumentLock dl = doc.LockDocument())
                            {
                                if (Services.ProfileWorkflow.Draw(doc, insertPt, out string genMsg))
                                {
                                    Log("剖面图生成成功！" + genMsg);
                                    MessageBox.Show("剖面图生成成功！", "成功", MessageBoxButtons.OK, MessageBoxIcon.Information);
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
                            Log("用户取消了插入点选择。");
                        }
                    }
            }
            catch (Exception ex)
            {
                try { AcadDialogHelper.RestoreAfterEditor(this); } catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug("已忽略非关键异常：" + ignoredEx.Message); }
                Log("错误：" + ex.Message);
                MessageBox.Show("处理过程中发生错误：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>
        /// 编辑数据 - 打开编辑窗口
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

                SectionData data = GetCurrentDataFromDoc(doc);
                if (data == null || data.PointCount == 0)
                {
                    Log("当前没有剖面数据，请先选择剖面线。");
                    MessageBox.Show("当前没有剖面数据。\n请先使用【选择剖面线】功能采集数据。", 
                        "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                Log("打开数据编辑窗口...");

                // 使用模态对话框显示编辑窗口
                using (ProfileDataEditorForm form = new ProfileDataEditorForm(data))
                {
                    if (AcadDialogHelper.ShowModal(form) == DialogResult.OK && form.Confirmed)
                    {
                        // 保存修改后的数据
                        Services.ProfileSession.Save(doc, form.ResultData);
                        SetCurrentData(form.ResultData);
                        Log($"数据已更新，当前 {form.ResultData.PointCount} 个交点。");
                    }
                    else
                    {
                        Log("已取消编辑，数据未修改。");
                    }
                }
            }
            catch (Exception ex)
            {
                Log("错误：" + ex.Message);
                MessageBox.Show("打开编辑窗口时发生错误：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>
        /// 生成剖面图 - 完整流程（主线程执行）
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
                    MessageBox.Show("当前没有足够的剖面数据。\n请先使用【选择剖面线】功能采集数据。", 
                        "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                Log("准备生成剖面图...");
                this.WindowState = FormWindowState.Minimized;

                Log("请在CAD中指定剖面图插入位置...");

                var ppo = new Autodesk.AutoCAD.EditorInput.PromptPointOptions("\n请指定剖面图插入位置（左下角点）:");
                ppo.AllowNone = false;
                var ppr = doc.Editor.GetPoint(ppo);

                AcadDialogHelper.RestoreAfterEditor(this);

                if (ppr.Status != Autodesk.AutoCAD.EditorInput.PromptStatus.OK)
                {
                    Log("用户取消了插入点选择。");
                    return;
                }

                Point3d insertPt = ppr.Value;
                Log($"插入点：({insertPt.X:F2}, {insertPt.Y:F2})，正在生成剖面图...");

                using (DocumentLock dl = doc.LockDocument())
                {
                    if (Services.ProfileWorkflow.Draw(doc, insertPt, out string genMsg))
                    {
                        Log("剖面图生成成功！" + genMsg);
                        MessageBox.Show("剖面图生成成功！", "成功", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    else
                    {
                        Log("生成失败：" + genMsg);
                        MessageBox.Show("生成失败：" + genMsg, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
            }
            catch (Exception ex)
            {
                try { AcadDialogHelper.RestoreAfterEditor(this); } catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug("已忽略非关键异常：" + ignoredEx.Message); }
                Log("错误：" + ex.Message);
                MessageBox.Show("生成过程中发生错误：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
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

                    // SaveFileDialog 是系统通用对话框（CommonDialog），不是自定义 Form，
                    // 必须保留原生 ShowDialog；AutoCAD 的 ShowModalDialog 只接受 Form。
                    if (dlg.ShowDialog(this) == DialogResult.OK)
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
                    if (AcadDialogHelper.ShowModal(dlg) == DialogResult.OK)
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
                var data = Services.ProfileSession.Get(doc);
                if (data != null) return data;
            }
            catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug("已忽略非关键异常：" + ignoredEx.Message); }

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


        #endregion

        #region Windows 窗体设计器代码（简化版）

        private System.ComponentModel.IContainer components = null;

        private GroupBox grpAction;
        private Button btnSelectProfile;
        private Button btnEditData;
        private Button btnGenerate;
        private Label lblStep1;
        private Label lblStep2;
        private Label lblStep3;

        private GroupBox grpScale;
        private Label lblMapScale;
        private TextBox txtMapScale;
        private Label lblHScale;
        private TextBox txtHScale;
        private Label lblVScale;
        private TextBox txtVScale;
        private CheckBox chkShowGrid;
        private CheckBox chkShowKeyPoints;
        private Button btnSettings;

        private GroupBox grpData;
        private DataGridView dataGridView;
        private Label lblPointCount;
        private Button btnPreview;
        private Button btnReverse;
        private Button btnExport;
        private Button btnStats;

        private GroupBox grpTools;
        private Button btnReset;
        private Button btnHelp;

        private GroupBox grpLog;
        private TextBox txtLog;
        private UI.PreviewForm _previewWindow;
        private EventHandler _settingsChangedHandler;

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                // 静态单例事件持有窗体引用；不反订阅会泄漏并回调已 Dispose 的窗体。
                if (_settingsChangedHandler != null)
                {
                    try { Services.SettingsService.Instance.SettingsChanged -= _settingsChangedHandler; }
                    catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug("已忽略非关键异常：" + ignoredEx.Message); }
                    _settingsChangedHandler = null;
                }
                if (components != null) components.Dispose();
            }
            base.Dispose(disposing);
        }

        private void OnGlobalSettingsChanged(object sender, EventArgs e)
        {
            AcadDialogHelper.SafeInvoke(this, () =>
            {
                var data = GetCurrentDataFromDoc(GetDoc());
                if (data != null && _previewWindow != null && !_previewWindow.IsDisposed)
                    _previewWindow.UpdateData(data);
            });
        }

        private void InitializeComponent()
        {
            this.grpAction = new System.Windows.Forms.GroupBox();
            this.btnSelectProfile = new System.Windows.Forms.Button();
            this.btnEditData = new System.Windows.Forms.Button();
            this.btnGenerate = new System.Windows.Forms.Button();
            this.lblStep1 = new System.Windows.Forms.Label();
            this.lblStep2 = new System.Windows.Forms.Label();
            this.lblStep3 = new System.Windows.Forms.Label();

            this.grpScale = new System.Windows.Forms.GroupBox();
            this.lblMapScale = new System.Windows.Forms.Label();
            this.txtMapScale = new System.Windows.Forms.TextBox();
            this.lblHScale = new System.Windows.Forms.Label();
            this.txtHScale = new System.Windows.Forms.TextBox();
            this.lblVScale = new System.Windows.Forms.Label();
            this.txtVScale = new System.Windows.Forms.TextBox();
            this.chkShowGrid = new System.Windows.Forms.CheckBox();
            this.chkShowKeyPoints = new System.Windows.Forms.CheckBox();
            this.btnSettings = new System.Windows.Forms.Button();

            this.grpData = new System.Windows.Forms.GroupBox();
            this.dataGridView = new System.Windows.Forms.DataGridView();
            this.lblPointCount = new System.Windows.Forms.Label();
            this.btnPreview = new System.Windows.Forms.Button();
            this.btnReverse = new System.Windows.Forms.Button();
            this.btnExport = new System.Windows.Forms.Button();
            this.btnStats = new System.Windows.Forms.Button();

            this.grpTools = new System.Windows.Forms.GroupBox();
            this.btnReset = new System.Windows.Forms.Button();
            this.btnHelp = new System.Windows.Forms.Button();

            this.grpLog = new System.Windows.Forms.GroupBox();
            this.txtLog = new System.Windows.Forms.TextBox();

            this.grpScale.SuspendLayout();
            this.grpData.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.dataGridView)).BeginInit();
            this.grpAction.SuspendLayout();
            this.grpTools.SuspendLayout();
            this.grpLog.SuspendLayout();
            this.SuspendLayout();

            // grpAction - 核心操作步骤（三步工作流）
            this.grpAction.Text = "剖面生成步骤";
            this.grpAction.Location = new System.Drawing.Point(5, 5);
            this.grpAction.Size = new System.Drawing.Size(370, 85);

            lblStep1.Text = "① 选择剖面线";
            lblStep1.Location = new System.Drawing.Point(15, 22);
            lblStep1.Size = new System.Drawing.Size(90, 18);
            lblStep1.ForeColor = System.Drawing.Color.Gray;
            lblStep1.Font = new System.Drawing.Font("微软雅黑", 8F);

            lblStep2.Text = "② 编辑数据";
            lblStep2.Location = new System.Drawing.Point(140, 22);
            lblStep2.Size = new System.Drawing.Size(80, 18);
            lblStep2.ForeColor = System.Drawing.Color.Gray;
            lblStep2.Font = new System.Drawing.Font("微软雅黑", 8F);

            lblStep3.Text = "③ 生成剖面";
            lblStep3.Location = new System.Drawing.Point(260, 22);
            lblStep3.Size = new System.Drawing.Size(80, 18);
            lblStep3.ForeColor = System.Drawing.Color.Gray;
            lblStep3.Font = new System.Drawing.Font("微软雅黑", 8F);

            btnSelectProfile.Text = "选择剖面线";
            btnSelectProfile.Location = new System.Drawing.Point(10, 42);
            btnSelectProfile.Size = new System.Drawing.Size(110, 32);
            btnSelectProfile.Click += new EventHandler(btnSelectProfile_Click);

            btnEditData.Text = "编辑数据";
            btnEditData.Location = new System.Drawing.Point(130, 42);
            btnEditData.Size = new System.Drawing.Size(110, 32);
            btnEditData.Click += new EventHandler(btnEditData_Click);

            btnGenerate.Text = "生成剖面";
            btnGenerate.Location = new System.Drawing.Point(250, 42);
            btnGenerate.Size = new System.Drawing.Size(110, 32);
            btnGenerate.Click += new EventHandler(btnGenerate_Click);

            this.grpAction.Controls.Add(lblStep1);
            this.grpAction.Controls.Add(lblStep2);
            this.grpAction.Controls.Add(lblStep3);
            this.grpAction.Controls.Add(btnSelectProfile);
            this.grpAction.Controls.Add(btnEditData);
            this.grpAction.Controls.Add(btnGenerate);

            // grpScale - 参数速调
            this.grpScale.Text = "参数速调";
            this.grpScale.Location = new System.Drawing.Point(5, 95);
            this.grpScale.Size = new System.Drawing.Size(370, 75);

            lblMapScale.Text = "平面图 1:";
            lblMapScale.Location = new System.Drawing.Point(10, 22);
            lblMapScale.Size = new System.Drawing.Size(55, 18);
            txtMapScale.Location = new System.Drawing.Point(65, 19);
            txtMapScale.Size = new System.Drawing.Size(45, 20);
            txtMapScale.Text = "1000";
            txtMapScale.TextChanged += (s, e) => { if (int.TryParse(txtMapScale.Text, out int v) && v > 0) { SettingsService.Instance.Current.MapScale = v; SettingsService.Instance.NotifySettingsUpdated(); } };

            lblHScale.Text = "横向 1:";
            lblHScale.Location = new System.Drawing.Point(120, 22);
            lblHScale.Size = new System.Drawing.Size(45, 18);
            txtHScale.Location = new System.Drawing.Point(165, 19);
            txtHScale.Size = new System.Drawing.Size(45, 20);
            txtHScale.Text = "1000";
            txtHScale.TextChanged += (s, e) => { if (int.TryParse(txtHScale.Text, out int v) && v > 0) { SettingsService.Instance.Current.HorizontalScale = v; SettingsService.Instance.NotifySettingsUpdated(); } };

            lblVScale.Text = "纵向 1:";
            lblVScale.Location = new System.Drawing.Point(220, 22);
            lblVScale.Size = new System.Drawing.Size(45, 18);
            txtVScale.Location = new System.Drawing.Point(265, 19);
            txtVScale.Size = new System.Drawing.Size(45, 20);
            txtVScale.Text = "200";
            txtVScale.TextChanged += (s, e) => { if (int.TryParse(txtVScale.Text, out int v) && v > 0) { SettingsService.Instance.Current.VerticalScale = v; SettingsService.Instance.NotifySettingsUpdated(); } };

            chkShowGrid.Text = "网格";
            chkShowGrid.Location = new System.Drawing.Point(10, 48);
            chkShowGrid.Size = new System.Drawing.Size(50, 18);
            chkShowGrid.CheckedChanged += (s, e) => { SettingsService.Instance.Current.ShowGridLines = chkShowGrid.Checked; SettingsService.Instance.NotifySettingsUpdated(); };

            chkShowKeyPoints.Text = "关键点";
            chkShowKeyPoints.Location = new System.Drawing.Point(65, 48);
            chkShowKeyPoints.Size = new System.Drawing.Size(60, 18);
            chkShowKeyPoints.CheckedChanged += (s, e) => { SettingsService.Instance.Current.ShowKeyPointNumbers = chkShowKeyPoints.Checked; SettingsService.Instance.NotifySettingsUpdated(); };

            btnSettings.Text = "更多设置...";
            btnSettings.Location = new System.Drawing.Point(270, 45);
            btnSettings.Size = new System.Drawing.Size(90, 24);
            btnSettings.Click += new EventHandler(btnSettings_Click);

            this.grpScale.Controls.Add(lblMapScale);
            this.grpScale.Controls.Add(txtMapScale);
            this.grpScale.Controls.Add(lblHScale);
            this.grpScale.Controls.Add(txtHScale);
            this.grpScale.Controls.Add(lblVScale);
            this.grpScale.Controls.Add(txtVScale);
            this.grpScale.Controls.Add(chkShowGrid);
            this.grpScale.Controls.Add(chkShowKeyPoints);
            this.grpScale.Controls.Add(btnSettings);

            // grpData - 数据预览
            this.grpData.Text = "交点数据预览";
            this.grpData.Location = new System.Drawing.Point(5, 175);
            this.grpData.Size = new System.Drawing.Size(370, 200);

            dataGridView.Location = new System.Drawing.Point(10, 20);
            dataGridView.Size = new System.Drawing.Size(350, 135);
            dataGridView.AllowUserToAddRows = false;
            dataGridView.AllowUserToDeleteRows = false;
            dataGridView.ReadOnly = true;
            dataGridView.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            dataGridView.MultiSelect = false;
            dataGridView.RowHeadersVisible = false;
            dataGridView.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
            dataGridView.ColumnHeadersHeight = 20;

            dataGridView.Columns.Add("colIdx", "序号");
            dataGridView.Columns.Add("colDist", "距离");
            dataGridView.Columns.Add("colElev", "高程");
            dataGridView.Columns.Add("colX", "X坐标");
            dataGridView.Columns.Add("colY", "Y坐标");
            dataGridView.Columns.Add("colAnno", "注释");

            dataGridView.Columns[0].Width = 40;
            dataGridView.Columns[1].Width = 55;
            dataGridView.Columns[2].Width = 55;
            dataGridView.Columns[3].Width = 55;
            dataGridView.Columns[4].Width = 55;
            dataGridView.Columns[5].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;

            lblPointCount.Text = "共 0 个点";
            lblPointCount.Location = new System.Drawing.Point(10, 160);
            lblPointCount.Size = new System.Drawing.Size(120, 18);
            lblPointCount.ForeColor = System.Drawing.Color.Gray;

            btnPreview.Text = "预览";
            btnPreview.Location = new System.Drawing.Point(130, 158);
            btnPreview.Size = new System.Drawing.Size(55, 22);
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

            btnReverse.Text = "反向";
            btnReverse.Location = new System.Drawing.Point(190, 158);
            btnReverse.Size = new System.Drawing.Size(55, 22);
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
                Services.ProfileSession.Save(doc, data);
                SetCurrentData(data);
                Log("已反转剖面方向。");
            };

            btnExport.Text = "导出";
            btnExport.Location = new System.Drawing.Point(250, 158);
            btnExport.Size = new System.Drawing.Size(55, 22);
            btnExport.Click += new EventHandler(btnExport_Click);

            btnStats.Text = "统计";
            btnStats.Location = new System.Drawing.Point(310, 158);
            btnStats.Size = new System.Drawing.Size(50, 22);
            btnStats.Click += new EventHandler(btnStats_Click);

            this.grpData.Controls.Add(dataGridView);
            this.grpData.Controls.Add(lblPointCount);
            this.grpData.Controls.Add(btnPreview);
            this.grpData.Controls.Add(btnReverse);
            this.grpData.Controls.Add(btnExport);
            this.grpData.Controls.Add(btnStats);

            // grpTools - 辅助工具
            this.grpTools.Text = "工具";
            this.grpTools.Location = new System.Drawing.Point(5, 380);
            this.grpTools.Size = new System.Drawing.Size(370, 45);

            btnReset.Text = "重置数据";
            btnReset.Location = new System.Drawing.Point(10, 18);
            btnReset.Size = new System.Drawing.Size(80, 22);
            btnReset.Click += new EventHandler(btnReset_Click);

            btnHelp.Text = "使用帮助";
            btnHelp.Location = new System.Drawing.Point(100, 18);
            btnHelp.Size = new System.Drawing.Size(80, 22);
            btnHelp.Click += new EventHandler(btnHelp_Click);

            this.grpTools.Controls.Add(btnReset);
            this.grpTools.Controls.Add(btnHelp);

            // grpLog - 操作日志
            this.grpLog.Text = "操作日志";
            this.grpLog.Location = new System.Drawing.Point(5, 430);
            this.grpLog.Size = new System.Drawing.Size(370, 140);

            txtLog.Location = new System.Drawing.Point(10, 20);
            txtLog.Size = new System.Drawing.Size(350, 110);
            txtLog.Multiline = true;
            txtLog.ScrollBars = ScrollBars.Vertical;
            txtLog.ReadOnly = true;
            txtLog.BackColor = System.Drawing.Color.White;
            txtLog.Font = new System.Drawing.Font("Consolas", 9F);

            this.grpLog.Controls.Add(txtLog);

            // 订阅设置变更以更新预览
            _settingsChangedHandler = OnGlobalSettingsChanged;
            Services.SettingsService.Instance.SettingsChanged += _settingsChangedHandler;

            // MainPaletteForm
            this.AutoScaleDimensions = new System.Drawing.SizeF(6F, 12F);
            this.AutoScaleMode = AutoScaleMode.Font;
            this.ClientSize = new System.Drawing.Size(380, 575);
            this.Controls.Add(grpAction);
            this.Controls.Add(grpScale);
            this.Controls.Add(grpData);
            this.Controls.Add(grpTools);
            this.Controls.Add(grpLog);
            this.Name = "MainPaletteForm";

            this.grpAction.ResumeLayout(false);
            this.grpScale.ResumeLayout(false);
            this.grpData.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)(this.dataGridView)).EndInit();
            this.grpTools.ResumeLayout(false);
            this.grpLog.ResumeLayout(false);
            this.ResumeLayout(false);
        }


        #endregion
     }
 }
