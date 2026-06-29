using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows.Forms;
using CadSectionTool.Core;

namespace CadSectionTool.UI
{
    /// <summary>
    /// 交点数据编辑对话框
    /// 以表格形式展示所有交点，支持增删改查、注释、验证等功能
    /// </summary>
    public partial class ProfileDataEditorForm : Form
    {
        #region 字段

        private SectionData _originalData;   // 原始数据（用于重置）
        private SectionData _currentData;    // 当前编辑数据
        private BindingList<SectionPoint> _bindingList;

        #endregion

        #region 属性

        /// <summary>
        /// 编辑后的剖面数据
        /// </summary>
        public SectionData ResultData
        {
            get { return _currentData; }
        }

        /// <summary>
        /// 用户是否点击了确认
        /// </summary>
        public bool Confirmed { get; private set; }

        #endregion

        #region 构造函数

        /// <summary>
        /// 构造函数
        /// </summary>
        /// <param name="data">要编辑的剖面数据</param>
        public ProfileDataEditorForm(SectionData data)
        {
            InitializeComponent();

            if (data == null)
                throw new ArgumentNullException(nameof(data));

            // 保存原始数据（深拷贝，用于重置）
            _originalData = data.Clone();
            // 当前数据（深拷贝，编辑不影响原数据）
            _currentData = data.Clone();

            // 初始化UI
            InitUI();
            BindData();
        }

        #endregion

        #region 初始化

        private void InitUI()
        {
            // 窗体设置
            this.Text = "交点数据编辑";
            this.StartPosition = FormStartPosition.CenterScreen;
            this.FormBorderStyle = FormBorderStyle.SizableToolWindow;
            this.MinimumSize = new System.Drawing.Size(700, 450);
            this.Size = new System.Drawing.Size(850, 550);
            this.KeyPreview = true;
            this.KeyDown += ProfileDataEditorForm_KeyDown;
        }

        private void BindData()
        {
            // 创建绑定列表
            _bindingList = new BindingList<SectionPoint>(_currentData.Points);
            _bindingList.AllowEdit = true;
            _bindingList.AllowNew = false;
            _bindingList.AllowRemove = false; // 用按钮控制删除
            _bindingList.RaiseListChangedEvents = true;

            // 绑定到DataGridView
            dgvPoints.DataSource = _bindingList;

            // 设置列
            SetupGridColumns();

            // 更新统计信息
            UpdateStats();
        }

        private void SetupGridColumns()
        {
            // 先清空自动生成的列
            dgvPoints.AutoGenerateColumns = false;
            dgvPoints.Columns.Clear();

            // 序号列
            dgvPoints.Columns.Add(new DataGridViewTextBoxColumn
            {
                DataPropertyName = "Index",
                HeaderText = "序号",
                Width = 50,
                ReadOnly = true,
                DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleCenter }
            });

            // 距离/里程
            dgvPoints.Columns.Add(new DataGridViewTextBoxColumn
            {
                DataPropertyName = "Distance",
                HeaderText = "里程(距离)",
                Width = 100,
                DefaultCellStyle = new DataGridViewCellStyle
                {
                    Format = "F2",
                    Alignment = DataGridViewContentAlignment.MiddleRight
                }
            });

            // 高程
            dgvPoints.Columns.Add(new DataGridViewTextBoxColumn
            {
                DataPropertyName = "Elevation",
                HeaderText = "高程",
                Width = 100,
                DefaultCellStyle = new DataGridViewCellStyle
                {
                    Format = "F2",
                    Alignment = DataGridViewContentAlignment.MiddleRight
                }
            });

            // X坐标
            dgvPoints.Columns.Add(new DataGridViewTextBoxColumn
            {
                DataPropertyName = "Position.X",
                HeaderText = "X坐标",
                Width = 100,
                ReadOnly = true,
                DefaultCellStyle = new DataGridViewCellStyle
                {
                    Format = "F2",
                    Alignment = DataGridViewContentAlignment.MiddleRight
                }
            });

            // Y坐标（注意：嵌套属性绑定需要用CellFormatting事件）
            var yCol = new DataGridViewTextBoxColumn
            {
                HeaderText = "Y坐标",
                Width = 100,
                ReadOnly = true,
                DefaultCellStyle = new DataGridViewCellStyle
                {
                    Format = "F2",
                    Alignment = DataGridViewContentAlignment.MiddleRight
                }
            };
            dgvPoints.Columns.Add(yCol);

            // 图层
            dgvPoints.Columns.Add(new DataGridViewTextBoxColumn
            {
                DataPropertyName = "ContourLayer",
                HeaderText = "所在图层",
                Width = 120,
                ReadOnly = true
            });

            // 注释
            dgvPoints.Columns.Add(new DataGridViewTextBoxColumn
            {
                DataPropertyName = "Annotation",
                HeaderText = "注释",
                Width = 100
            });

            // 关键点标记
            var keyCol = new DataGridViewCheckBoxColumn
            {
                DataPropertyName = "IsKeyPoint",
                HeaderText = "关键点",
                Width = 60
            };
            dgvPoints.Columns.Add(keyCol);

            // 处理Y坐标显示（因为Position是嵌套对象）
            dgvPoints.CellFormatting += DgvPoints_CellFormatting;
        }

        private void DgvPoints_CellFormatting(object sender, DataGridViewCellFormattingEventArgs e)
        {
            // Y坐标列（索引4）
            if (e.ColumnIndex == 4 && e.RowIndex >= 0)
            {
                SectionPoint pt = dgvPoints.Rows[e.RowIndex].DataBoundItem as SectionPoint;
                if (pt != null)
                {
                    e.Value = pt.Position.Y.ToString("F2");
                    e.FormattingApplied = true;
                }
            }
        }

        private void UpdateStats()
        {
            if (_currentData != null)
            {
                lblStats.Text = $"共 {_currentData.PointCount} 个交点 | " +
                                $"最小高程: {_currentData.MinElevation:F2} | " +
                                $"最大高程: {_currentData.MaxElevation:F2} | " +
                                $"平均高程: {_currentData.AverageElevation:F2} | " +
                                $"总长度: {_currentData.TotalLength:F2}";
            }
        }

        #endregion

        #region 事件处理

        private void ProfileDataEditorForm_KeyDown(object sender, KeyEventArgs e)
        {
            // Delete键删除选中行
            if (e.KeyCode == Keys.Delete)
            {
                btnDelete.PerformClick();
                e.Handled = true;
            }
            // Enter键切换到编辑模式（默认行为）
            // ESC关闭窗口
            if (e.KeyCode == Keys.Escape)
            {
                this.DialogResult = DialogResult.Cancel;
                this.Close();
            }
        }

        private void btnAdd_Click(object sender, EventArgs e)
        {
            // 添加交点（在选中行上方插入）
            if (dgvPoints.SelectedRows.Count == 0)
            {
                MessageBox.Show("请先选择一行，再插入交点。", "提示",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            int selectedIndex = dgvPoints.SelectedRows[0].Index;

            // 使用简单的输入框（实际项目中可做更复杂的对话框）
            using (AddPointForm dlg = new AddPointForm())
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    SectionPoint newPt = new SectionPoint();
                    newPt.Distance = dlg.PointDistance;
                    newPt.Elevation = dlg.PointElevation;
                    newPt.Annotation = dlg.PointAnnotation;
                    newPt.ElevationSource = 2; // 手动输入

                    // 插入到列表中
                    _bindingList.Insert(selectedIndex, newPt);

                    // 重新排序并更新序号
                    _currentData.SortPoints();
                    RefreshGrid();
                }
            }
        }

        private void btnDelete_Click(object sender, EventArgs e)
        {
            if (dgvPoints.SelectedRows.Count == 0)
            {
                MessageBox.Show("请先选择要删除的交点。", "提示",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            int count = dgvPoints.SelectedRows.Count;
            if (MessageBox.Show($"确定删除选中的 {count} 个交点吗？", "确认删除",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                // 收集要删除的对象（从后往前删，避免索引问题）
                List<SectionPoint> toDelete = new List<SectionPoint>();
                foreach (DataGridViewRow row in dgvPoints.SelectedRows)
                {
                    SectionPoint pt = row.DataBoundItem as SectionPoint;
                    if (pt != null)
                        toDelete.Add(pt);
                }

                foreach (SectionPoint pt in toDelete)
                {
                    _bindingList.Remove(pt);
                }

                // 更新序号
                for (int i = 0; i < _bindingList.Count; i++)
                {
                    _bindingList[i].Index = i + 1;
                }

                RefreshGrid();
                UpdateStats();
            }
        }

        private void btnReset_Click(object sender, EventArgs e)
        {
            if (MessageBox.Show("确定重置为原始数据吗？所有修改将丢失。", "确认重置",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                // 恢复原始数据
                _currentData = _originalData.Clone();
                BindData();
            }
        }

        private void btnValidate_Click(object sender, EventArgs e)
        {
            // 数据验证
            List<string> issues = new List<string>();

            if (_currentData.PointCount < 2)
            {
                issues.Add("交点数量不足2个，无法生成剖面图。");
            }

            // 检查高程异常（相邻点高差过大）
            double threshold = 50; // 默认50米
            for (int i = 1; i < _currentData.Points.Count; i++)
            {
                double diff = Math.Abs(
                    _currentData.Points[i].Elevation -
                    _currentData.Points[i - 1].Elevation);
                if (diff > threshold)
                {
                    issues.Add($"第 {i} 点与第 {i + 1} 点高程差过大（{diff:F2}m），请核查。");
                }
            }

            // 检查里程是否有序
            for (int i = 1; i < _currentData.Points.Count; i++)
            {
                if (_currentData.Points[i].Distance <= _currentData.Points[i - 1].Distance)
                {
                    issues.Add($"第 {i + 1} 点里程小于等于前一点，数据顺序异常。");
                    break;
                }
            }

            if (issues.Count == 0)
            {
                MessageBox.Show("数据验证通过，未发现异常。", "验证结果",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else
            {
                MessageBox.Show("数据验证发现以下问题：\n\n" + string.Join("\n", issues),
                    "验证结果", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void btnBatch_Click(object sender, EventArgs e)
        {
            // 批量调整高程
            if (dgvPoints.SelectedRows.Count == 0)
            {
                MessageBox.Show("请先选择要调整的交点。", "提示",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using (BatchAdjustForm dlg = new BatchAdjustForm())
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    foreach (DataGridViewRow row in dgvPoints.SelectedRows)
                    {
                        SectionPoint pt = row.DataBoundItem as SectionPoint;
                        if (pt == null) continue;

                        switch (dlg.Operation)
                        {
                            case BatchOperation.Add:
                                pt.Elevation += dlg.Value;
                                break;
                            case BatchOperation.Subtract:
                                pt.Elevation -= dlg.Value;
                                break;
                            case BatchOperation.Multiply:
                                pt.Elevation *= dlg.Value;
                                break;
                            case BatchOperation.Divide:
                                if (Math.Abs(dlg.Value) > 0.0001)
                                    pt.Elevation /= dlg.Value;
                                break;
                            case BatchOperation.Set:
                                pt.Elevation = dlg.Value;
                                break;
                        }
                    }

                    RefreshGrid();
                    UpdateStats();
                }
            }
        }

        private void btnCancel_Click(object sender, EventArgs e)
        {
            Confirmed = false;
            this.DialogResult = DialogResult.Cancel;
            this.Close();
        }

        private void btnOK_Click(object sender, EventArgs e)
        {
            // 保存修改
            Confirmed = true;
            this.DialogResult = DialogResult.OK;
            this.Close();
        }

        private void dgvPoints_CellEndEdit(object sender, DataGridViewCellEventArgs e)
        {
            // 单元格编辑结束后，更新统计
            UpdateStats();
        }

        #endregion

        #region 私有方法

        private void RefreshGrid()
        {
            // 重置绑定以刷新显示
            dgvPoints.DataSource = null;
            _bindingList = new BindingList<SectionPoint>(_currentData.Points);
            dgvPoints.DataSource = _bindingList;
            SetupGridColumns();
        }

        #endregion

        #region Windows 窗体设计器生成的代码（简化版）

        private System.ComponentModel.IContainer components = null;
        private DataGridView dgvPoints;
        private Button btnAdd;
        private Button btnDelete;
        private Button btnReset;
        private Button btnValidate;
        private Button btnBatch;
        private Label lblStats;
        private Button btnOK;
        private Button btnCancel;
        private TableLayoutPanel tableLayoutPanel1;
        private FlowLayoutPanel flowLayoutPanel1;
        private Panel panelBottom;

        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        private void InitializeComponent()
        {
            this.dgvPoints = new System.Windows.Forms.DataGridView();
            this.btnAdd = new System.Windows.Forms.Button();
            this.btnDelete = new System.Windows.Forms.Button();
            this.btnReset = new System.Windows.Forms.Button();
            this.btnValidate = new System.Windows.Forms.Button();
            this.btnBatch = new System.Windows.Forms.Button();
            this.lblStats = new System.Windows.Forms.Label();
            this.btnOK = new System.Windows.Forms.Button();
            this.btnCancel = new System.Windows.Forms.Button();
            this.flowLayoutPanel1 = new System.Windows.Forms.FlowLayoutPanel();
            this.panelBottom = new System.Windows.Forms.Panel();
            ((System.ComponentModel.ISupportInitialize)(this.dgvPoints)).BeginInit();
            this.flowLayoutPanel1.SuspendLayout();
            this.panelBottom.SuspendLayout();
            this.SuspendLayout();
            //
            // dgvPoints
            //
            this.dgvPoints.AllowUserToAddRows = false;
            this.dgvPoints.AllowUserToDeleteRows = false;
            this.dgvPoints.AllowUserToResizeRows = false;
            this.dgvPoints.Dock = System.Windows.Forms.DockStyle.Fill;
            this.dgvPoints.Location = new System.Drawing.Point(0, 0);
            this.dgvPoints.MultiSelect = true;
            this.dgvPoints.Name = "dgvPoints";
            this.dgvPoints.RowHeadersVisible = false;
            this.dgvPoints.SelectionMode = System.Windows.Forms.DataGridViewSelectionMode.FullRowSelect;
            this.dgvPoints.Size = new System.Drawing.Size(850, 420);
            this.dgvPoints.TabIndex = 0;
            this.dgvPoints.CellEndEdit += new System.Windows.Forms.DataGridViewCellEventHandler(this.dgvPoints_CellEndEdit);
            //
            // flowLayoutPanel1
            //
            this.flowLayoutPanel1.Controls.Add(this.btnAdd);
            this.flowLayoutPanel1.Controls.Add(this.btnDelete);
            this.flowLayoutPanel1.Controls.Add(this.btnBatch);
            this.flowLayoutPanel1.Controls.Add(this.btnValidate);
            this.flowLayoutPanel1.Controls.Add(this.btnReset);
            this.flowLayoutPanel1.Dock = System.Windows.Forms.DockStyle.Top;
            this.flowLayoutPanel1.Location = new System.Drawing.Point(0, 0);
            this.flowLayoutPanel1.Name = "flowLayoutPanel1";
            this.flowLayoutPanel1.Padding = new System.Windows.Forms.Padding(5);
            this.flowLayoutPanel1.Size = new System.Drawing.Size(850, 40);
            this.flowLayoutPanel1.TabIndex = 1;
            //
            // btnAdd
            //
            this.btnAdd.Location = new System.Drawing.Point(8, 8);
            this.btnAdd.Name = "btnAdd";
            this.btnAdd.Size = new System.Drawing.Size(80, 25);
            this.btnAdd.TabIndex = 0;
            this.btnAdd.Text = "插入交点";
            this.btnAdd.UseVisualStyleBackColor = true;
            this.btnAdd.Click += new System.EventHandler(this.btnAdd_Click);
            //
            // btnDelete
            //
            this.btnDelete.Location = new System.Drawing.Point(94, 8);
            this.btnDelete.Name = "btnDelete";
            this.btnDelete.Size = new System.Drawing.Size(80, 25);
            this.btnDelete.TabIndex = 1;
            this.btnDelete.Text = "删除选中";
            this.btnDelete.UseVisualStyleBackColor = true;
            this.btnDelete.Click += new System.EventHandler(this.btnDelete_Click);
            //
            // btnBatch
            //
            this.btnBatch.Location = new System.Drawing.Point(180, 8);
            this.btnBatch.Name = "btnBatch";
            this.btnBatch.Size = new System.Drawing.Size(100, 25);
            this.btnBatch.TabIndex = 2;
            this.btnBatch.Text = "批量调整高程";
            this.btnBatch.UseVisualStyleBackColor = true;
            this.btnBatch.Click += new System.EventHandler(this.btnBatch_Click);
            //
            // btnValidate
            //
            this.btnValidate.Location = new System.Drawing.Point(286, 8);
            this.btnValidate.Name = "btnValidate";
            this.btnValidate.Size = new System.Drawing.Size(80, 25);
            this.btnValidate.TabIndex = 3;
            this.btnValidate.Text = "数据验证";
            this.btnValidate.UseVisualStyleBackColor = true;
            this.btnValidate.Click += new System.EventHandler(this.btnValidate_Click);
            //
            // btnReset
            //
            this.btnReset.Location = new System.Drawing.Point(372, 8);
            this.btnReset.Name = "btnReset";
            this.btnReset.Size = new System.Drawing.Size(80, 25);
            this.btnReset.TabIndex = 4;
            this.btnReset.Text = "重置数据";
            this.btnReset.UseVisualStyleBackColor = true;
            this.btnReset.Click += new System.EventHandler(this.btnReset_Click);
            //
            // lblStats
            //
            this.lblStats.Dock = System.Windows.Forms.DockStyle.Top;
            this.lblStats.Font = new System.Drawing.Font("微软雅黑", 9F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point);
            this.lblStats.Location = new System.Drawing.Point(0, 40);
            this.lblStats.Name = "lblStats";
            this.lblStats.Padding = new System.Windows.Forms.Padding(8, 4, 8, 4);
            this.lblStats.Size = new System.Drawing.Size(850, 25);
            this.lblStats.TabIndex = 2;
            this.lblStats.Text = "统计信息";
            this.lblStats.BackColor = System.Drawing.SystemColors.Info;
            //
            // panelBottom
            //
            this.panelBottom.Controls.Add(this.btnOK);
            this.panelBottom.Controls.Add(this.btnCancel);
            this.panelBottom.Dock = System.Windows.Forms.DockStyle.Bottom;
            this.panelBottom.Location = new System.Drawing.Point(0, 470);
            this.panelBottom.Name = "panelBottom";
            this.panelBottom.Size = new System.Drawing.Size(850, 40);
            this.panelBottom.TabIndex = 3;
            //
            // btnOK
            //
            this.btnOK.Anchor = ((System.Windows.Forms.AnchorStyles)((System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Right)));
            this.btnOK.DialogResult = System.Windows.Forms.DialogResult.OK;
            this.btnOK.Location = new System.Drawing.Point(670, 8);
            this.btnOK.Name = "btnOK";
            this.btnOK.Size = new System.Drawing.Size(80, 25);
            this.btnOK.TabIndex = 0;
            this.btnOK.Text = "确认";
            this.btnOK.UseVisualStyleBackColor = true;
            this.btnOK.Click += new System.EventHandler(this.btnOK_Click);
            //
            // btnCancel
            //
            this.btnCancel.Anchor = ((System.Windows.Forms.AnchorStyles)((System.Windows.Forms.AnchorStyles.Bottom | System.Windows.Forms.AnchorStyles.Right)));
            this.btnCancel.DialogResult = System.Windows.Forms.DialogResult.Cancel;
            this.btnCancel.Location = new System.Drawing.Point(756, 8);
            this.btnCancel.Name = "btnCancel";
            this.btnCancel.Size = new System.Drawing.Size(80, 25);
            this.btnCancel.TabIndex = 1;
            this.btnCancel.Text = "取消";
            this.btnCancel.UseVisualStyleBackColor = true;
            this.btnCancel.Click += new System.EventHandler(this.btnCancel_Click);
            //
            // ProfileDataEditorForm
            //
            this.AutoScaleDimensions = new System.Drawing.SizeF(6F, 12F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.ClientSize = new System.Drawing.Size(850, 510);
            this.Controls.Add(this.dgvPoints);
            this.Controls.Add(this.lblStats);
            this.Controls.Add(this.flowLayoutPanel1);
            this.Controls.Add(this.panelBottom);
            this.Name = "ProfileDataEditorForm";
            ((System.ComponentModel.ISupportInitialize)(this.dgvPoints)).EndInit();
            this.flowLayoutPanel1.ResumeLayout(false);
            this.panelBottom.ResumeLayout(false);
            this.ResumeLayout(false);
        }

        #endregion
    }

    #region 辅助对话框

    /// <summary>
    /// 添加交点对话框
    /// </summary>
    public class AddPointForm : Form
    {
        public double PointDistance { get; private set; }
        public double PointElevation { get; private set; }
        public string PointAnnotation { get; private set; }

        private TextBox txtDistance;
        private TextBox txtElevation;
        private TextBox txtAnnotation;
        private Button btnOK;
        private Button btnCancel;

        public AddPointForm()
        {
            this.Text = "插入交点";
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.StartPosition = FormStartPosition.CenterParent;
            this.ClientSize = new System.Drawing.Size(280, 130);
            this.MaximizeBox = false;
            this.MinimizeBox = false;

            // 里程
            Label lbl1 = new Label { Text = "里程:", Location = new System.Drawing.Point(20, 15), Size = new System.Drawing.Size(60, 20) };
            txtDistance = new TextBox { Location = new System.Drawing.Point(90, 12), Size = new System.Drawing.Size(160, 20), Text = "0" };
            this.Controls.Add(lbl1);
            this.Controls.Add(txtDistance);

            // 高程
            Label lbl2 = new Label { Text = "高程:", Location = new System.Drawing.Point(20, 45), Size = new System.Drawing.Size(60, 20) };
            txtElevation = new TextBox { Location = new System.Drawing.Point(90, 42), Size = new System.Drawing.Size(160, 20), Text = "0" };
            this.Controls.Add(lbl2);
            this.Controls.Add(txtElevation);

            // 注释
            Label lbl3 = new Label { Text = "注释:", Location = new System.Drawing.Point(20, 75), Size = new System.Drawing.Size(60, 20) };
            txtAnnotation = new TextBox { Location = new System.Drawing.Point(90, 72), Size = new System.Drawing.Size(160, 20) };
            this.Controls.Add(lbl3);
            this.Controls.Add(txtAnnotation);

            // 按钮
            btnOK = new Button { Text = "确定", Location = new System.Drawing.Point(90, 100), Size = new System.Drawing.Size(75, 25), DialogResult = DialogResult.OK };
            btnCancel = new Button { Text = "取消", Location = new System.Drawing.Point(175, 100), Size = new System.Drawing.Size(75, 25), DialogResult = DialogResult.Cancel };
            this.Controls.Add(btnOK);
            this.Controls.Add(btnCancel);

            this.AcceptButton = btnOK;
            this.CancelButton = btnCancel;

            btnOK.Click += (s, e) =>
            {
                double d, el;
                if (!double.TryParse(txtDistance.Text, out d) ||
                    !double.TryParse(txtElevation.Text, out el))
                {
                    MessageBox.Show("请输入有效的数字。", "输入错误",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                    this.DialogResult = DialogResult.None;
                    return;
                }
                PointDistance = d;
                PointElevation = el;
                PointAnnotation = txtAnnotation.Text;
            };
        }
    }

    /// <summary>
    /// 批量调整操作类型
    /// </summary>
    public enum BatchOperation
    {
        Add,        // 加
        Subtract,   // 减
        Multiply,   // 乘
        Divide,     // 除
        Set         // 设置为
    }

    /// <summary>
    /// 批量调整高程对话框
    /// </summary>
    public class BatchAdjustForm : Form
    {
        public BatchOperation Operation { get; private set; }
        public double Value { get; private set; }

        private ComboBox cboOperation;
        private TextBox txtValue;
        private Button btnOK;
        private Button btnCancel;

        public BatchAdjustForm()
        {
            this.Text = "批量调整高程";
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.StartPosition = FormStartPosition.CenterParent;
            this.ClientSize = new System.Drawing.Size(260, 100);
            this.MaximizeBox = false;
            this.MinimizeBox = false;

            // 操作类型
            Label lbl1 = new Label { Text = "操作:", Location = new System.Drawing.Point(20, 15), Size = new System.Drawing.Size(50, 20) };
            cboOperation = new ComboBox
            {
                Location = new System.Drawing.Point(80, 12),
                Size = new System.Drawing.Size(150, 20),
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            cboOperation.Items.AddRange(new string[] { "加 (+)", "减 (-)", "乘 (×)", "除 (÷)", "设置为" });
            cboOperation.SelectedIndex = 0;
            this.Controls.Add(lbl1);
            this.Controls.Add(cboOperation);

            // 数值
            Label lbl2 = new Label { Text = "数值:", Location = new System.Drawing.Point(20, 45), Size = new System.Drawing.Size(50, 20) };
            txtValue = new TextBox { Location = new System.Drawing.Point(80, 42), Size = new System.Drawing.Size(150, 20), Text = "1" };
            this.Controls.Add(lbl2);
            this.Controls.Add(txtValue);

            // 按钮
            btnOK = new Button { Text = "确定", Location = new System.Drawing.Point(80, 70), Size = new System.Drawing.Size(75, 25), DialogResult = DialogResult.OK };
            btnCancel = new Button { Text = "取消", Location = new System.Drawing.Point(160, 70), Size = new System.Drawing.Size(70, 25), DialogResult = DialogResult.Cancel };
            this.Controls.Add(btnOK);
            this.Controls.Add(btnCancel);

            this.AcceptButton = btnOK;
            this.CancelButton = btnCancel;

            btnOK.Click += (s, e) =>
            {
                double val;
                if (!double.TryParse(txtValue.Text, out val))
                {
                    MessageBox.Show("请输入有效的数字。", "输入错误",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                    this.DialogResult = DialogResult.None;
                    return;
                }

                Value = val;
                switch (cboOperation.SelectedIndex)
                {
                    case 0: Operation = BatchOperation.Add; break;
                    case 1: Operation = BatchOperation.Subtract; break;
                    case 2: Operation = BatchOperation.Multiply; break;
                    case 3: Operation = BatchOperation.Divide; break;
                    case 4: Operation = BatchOperation.Set; break;
                }
            };
        }
    }

    #endregion
}
