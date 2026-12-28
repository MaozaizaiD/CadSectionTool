using System;
using System.Drawing;
using System.Windows.Forms;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using CadSectionTool.Core;
using SysFont = System.Drawing.Font;

namespace CadSectionTool.UI
{
    public partial class EditDataForm : Form
    {
        private SectionData _sectionData;
        // V365 / C-P2-1 · 构造期不访问 CAD；_doc/_db/_ed 在 OnLoad 或首次使用时安全获取。
        private Document _doc;
        private Database _db;
        private Editor _ed;

        private int _currentIndex = 0;
        private Entity _currentContour;
        private ObjectId _helpCircle1Id;
        private ObjectId _helpCircle2Id;
        private bool _isUpdating = false;

        /// <summary>编辑结果（草稿）。只有点确定时调用方才取回。</summary>
        public SectionData ResultData { get { return _sectionData; } }

        public EditDataForm(SectionData data, ObjectId profileLineId)
        {
            // 编辑副本：取消不会改动调用方的数据。
            _sectionData = data.Clone();
            // V365 / C-P2-1 · profileLineId 为历史遗留参数，不再缓存跨命令 ObjectId。
            InitializeComponent();
            LoadPointList();
            AcadDialogHelper.ApplyUiTokens(this);
        }

        /// <summary>V365 / C-P2-1 · 无活动文档时安全返回 false，避免构造/使用期 NullReferenceException。</summary>
        private bool EnsureCadContext()
        {
            if (_doc != null && !_doc.IsDisposed && _db != null && _ed != null) return true;
            Document doc;
            if (!AcadDialogHelper.TryGetActiveDocument(out doc)) return false;
            _doc = doc;
            _db = doc.Database;
            _ed = doc.Editor;
            return true;
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            EnsureCadContext();
        }

        private System.ComponentModel.IContainer components = null;

        protected override void Dispose(bool disposing)
        {
            ClearHelpEntities();
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        private ListBox lstPoints;
        private GroupBox grpPointType;
        private ComboBox cmbPointType;
        private Label lblType;
        private Label lblValue;
        private TextBox txtValue;

        private GroupBox grpDirection;
        private RadioButton optLeft;
        private RadioButton optRight;

        private GroupBox grpZoom;
        private Button btnZoomIn;
        private Button btnZoomOut;
        private Button btnMove;

        private Button btnOK;
        private Button btnCancel;

        private void InitializeComponent()
        {
            this.components = new System.ComponentModel.Container();
            this.Text = "修改数据";
            this.Width = 260;
            this.Height = 560;
            this.FormBorderStyle = FormBorderStyle.FixedToolWindow;
            this.StartPosition = FormStartPosition.Manual;
            this.Font = CadSectionTool.Core.UiDesignTokens.BodyFont();

            int y = 10;

            // UI 体检 P2：列表列头 + 等宽字体，解决里程/高程贴连且字段不可辨的问题。
            Label lstHeader = new Label();
            lstHeader.Text = " # │   里程(m) │ 类型 │ 高程(m)";
            lstHeader.Font = CadSectionTool.Core.UiDesignTokens.MonoFont();
            lstHeader.Location = new Point(10, y);
            lstHeader.Size = new Size(225, 18);
            this.Controls.Add(lstHeader);
            y += 20;

            lstPoints = new ListBox();
            lstPoints.Location = new Point(10, y);
            lstPoints.Size = new Size(225, 180);
            // UI 体检 P2：等宽字体让固定宽度格式化的数字列真正对齐。
            lstPoints.Font = CadSectionTool.Core.UiDesignTokens.MonoFont();
            lstPoints.SelectedIndexChanged += new EventHandler(lstPoints_SelectedIndexChanged);
            this.Controls.Add(lstPoints);

            // 列表区总占位保持 210px（列头 20 + 列表 180 + 边距 10），后续控件坐标不变。
            y = 210;

            grpPointType = new GroupBox();
            grpPointType.Text = "点类型";
            grpPointType.Location = new Point(10, y);
            grpPointType.Size = new Size(225, 80);

            lblType = new Label();
            lblType.Text = "类型：";
            lblType.Location = new Point(10, 25);
            lblType.Size = new Size(40, 20);

            cmbPointType = new ComboBox();
            cmbPointType.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbPointType.Location = new Point(55, 22);
            cmbPointType.Size = new Size(155, 22);
            cmbPointType.Items.AddRange(CadSectionTool.Utils.UiInteractionRules.PointClassLabels);
            cmbPointType.SelectedIndexChanged += new EventHandler(cmbPointType_SelectedIndexChanged);

            lblValue = new Label();
            lblValue.Text = "数值：";
            lblValue.Location = new Point(10, 52);
            lblValue.Size = new Size(40, 20);

            txtValue = new TextBox();
            txtValue.Location = new Point(55, 50);
            txtValue.Size = new Size(155, 20);

            grpPointType.Controls.Add(lblType);
            grpPointType.Controls.Add(cmbPointType);
            grpPointType.Controls.Add(lblValue);
            grpPointType.Controls.Add(txtValue);
            this.Controls.Add(grpPointType);

            y += 90;

            grpDirection = new GroupBox();
            grpDirection.Text = "平峒方向";
            grpDirection.Location = new Point(10, y);
            grpDirection.Size = new Size(225, 50);
            grpDirection.Visible = false;

            optLeft = new RadioButton();
            optLeft.Text = "左";
            optLeft.Location = new Point(40, 20);
            optLeft.Size = new Size(50, 20);
            optLeft.Checked = true;

            optRight = new RadioButton();
            optRight.Text = "右";
            optRight.Location = new Point(120, 20);
            optRight.Size = new Size(50, 20);

            grpDirection.Controls.Add(optLeft);
            grpDirection.Controls.Add(optRight);
            this.Controls.Add(grpDirection);

            y += 60;

            grpZoom = new GroupBox();
            grpZoom.Text = "视图控制";
            grpZoom.Location = new Point(10, y);
            grpZoom.Size = new Size(225, 50);

            btnZoomIn = new Button();
            btnZoomIn.Text = "放大";
            btnZoomIn.Location = new Point(15, 20);
            btnZoomIn.Size = new Size(60, 23);
            btnZoomIn.Click += new EventHandler(btnZoomIn_Click);

            btnZoomOut = new Button();
            btnZoomOut.Text = "缩小";
            btnZoomOut.Location = new Point(85, 20);
            btnZoomOut.Size = new Size(60, 23);
            btnZoomOut.Click += new EventHandler(btnZoomOut_Click);

            btnMove = new Button();
            btnMove.Text = "平移";
            btnMove.Location = new Point(155, 20);
            btnMove.Size = new Size(60, 23);
            btnMove.Click += new EventHandler(btnMove_Click);

            grpZoom.Controls.Add(btnZoomIn);
            grpZoom.Controls.Add(btnZoomOut);
            grpZoom.Controls.Add(btnMove);
            this.Controls.Add(grpZoom);

            y += 60;

            btnOK = new Button();
            btnOK.Text = "确定";
            btnOK.Location = new Point(40, y);
            btnOK.Size = new Size(75, 30);
            btnOK.Click += new EventHandler(btnOK_Click);

            btnCancel = new Button();
            btnCancel.Text = "取消";
            btnCancel.Location = new Point(130, y);
            btnCancel.Size = new Size(75, 30);
            btnCancel.Click += new EventHandler(btnCancel_Click);

            this.Controls.Add(btnOK);
            this.Controls.Add(btnCancel);
            AcadDialogHelper.ConfigureKeys(this, btnOK, btnCancel);
            AcadDialogHelper.EnableFontScaling(this);
            AcadDialogHelper.EnableEscapeToClose(this);
        }

        private void LoadPointList()
        {
            // Setting SelectedIndex fires SelectedIndexChanged; suppress it while loading
            // so SaveCurrentPoint() cannot write a -1 enum into the first point.
            _isUpdating = true;
            try
            {
                lstPoints.Items.Clear();
                for (int i = 0; i < _sectionData.Points.Count; i++)
                {
                    var p = _sectionData.Points[i];
                    int idx = CadSectionTool.Utils.UiInteractionRules.ClassToComboIndex((int)p.PointClass);
                    string typeName = CadSectionTool.Utils.UiInteractionRules.PointClassShortLabels[idx];
                    lstPoints.Items.Add($"{i + 1,3} │{p.Distance,7:F2} │[{typeName}] │{p.Elevation,7:F2}");
                }
                if (lstPoints.Items.Count > 0) lstPoints.SelectedIndex = 0;
            }
            finally { _isUpdating = false; }

            if (lstPoints.Items.Count > 0)
            {
                _currentIndex = 0;
                var first = _sectionData.Points[0];
                cmbPointType.SelectedIndex = CadSectionTool.Utils.UiInteractionRules.ClassToComboIndex((int)first.PointClass);
                txtValue.Text = first.PointLabel ?? "";
            }
        }

        private void lstPoints_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (_isUpdating) return;
            if (lstPoints.SelectedIndex < 0) return;

            _isUpdating = true;
            try
            {
                SaveCurrentPoint();
                _currentIndex = lstPoints.SelectedIndex;
                var p = _sectionData.Points[_currentIndex];

                cmbPointType.SelectedIndex = CadSectionTool.Utils.UiInteractionRules.ClassToComboIndex((int)p.PointClass);
                txtValue.Text = p.PointLabel ?? "";

                grpDirection.Visible = (p.PointClass == PointClassType.Adit);
                if (p.PointClass == PointClassType.Adit)
                {
                    optLeft.Checked = (p.AditDir == AditDirection.Left);
                    optRight.Checked = (p.AditDir == AditDirection.Right);
                }

                HighlightCurrentPoint();
            }
            catch (Exception ex)
            {
                Utils.Logger.Error("lstPoints_SelectedIndexChanged异常", ex);
            }
            finally
            {
                _isUpdating = false;
            }
        }

        private void cmbPointType_SelectedIndexChanged(object sender, EventArgs e)
        {
            PointClassType ptType = (PointClassType)CadSectionTool.Utils.UiInteractionRules.ComboIndexToClass(cmbPointType.SelectedIndex);
            grpDirection.Visible = (ptType == PointClassType.Adit);
        }

        private void SaveCurrentPoint()
        {
            if (_currentIndex < 0 || _currentIndex >= _sectionData.Points.Count) return;

            var p = _sectionData.Points[_currentIndex];
            p.PointClass = (PointClassType)CadSectionTool.Utils.UiInteractionRules.ComboIndexToClass(cmbPointType.SelectedIndex);
            p.PointLabel = txtValue.Text.Trim();

            if (p.PointClass == PointClassType.Adit)
            {
                p.AditDir = optLeft.Checked ? AditDirection.Left : AditDirection.Right;
            }

            int idx = CadSectionTool.Utils.UiInteractionRules.ClassToComboIndex((int)p.PointClass);
            string typeName = CadSectionTool.Utils.UiInteractionRules.PointClassShortLabels[idx];
            lstPoints.Items[_currentIndex] = $"{_currentIndex + 1,3} │{p.Distance,7:F2} │[{typeName}] │{p.Elevation,7:F2}";
        }

        private void HighlightCurrentPoint()
        {
            try
            {
                if (!EnsureCadContext()) return;
                ClearHelpEntities();

                if (_currentIndex < 0 || _currentIndex >= _sectionData.Points.Count) return;

                var p = _sectionData.Points[_currentIndex];
                if (p == null) return;

                Point3d pos = p.Position;
                // V3.53.0 · 与「剖面数据编辑」双击定位共用同一套缩放策略（R2/R3）：
                // 读取当前视窗高/宽高比，由 PlanPointZoom 按局部邻域自适应，
                // 高亮圆半径随最终视窗高联动，不再写死 20 图面单位与 3/6 半径。
                double currentHeight = 0.0, currentAspect = 0.0;
                try
                {
                    ViewTableRecord curView = _ed.GetCurrentView();
                    currentHeight = curView.Height;
                    if (curView.Height > 1e-9) currentAspect = curView.Width / curView.Height;
                }
                catch (Exception ex)
                {
                    Utils.Logger.Debug(PlanPointZoom.FallbackLog + ex.Message);
                }
                PlanZoomView zoomView = PlanPointZoom.Compute(_sectionData, p, currentHeight, currentAspect);

                using (DocumentLock dl = _doc.LockDocument())
                using (Transaction tr = _db.TransactionManager.StartTransaction())
                {
                    BlockTable bt = tr.GetObject(_db.BlockTableId, OpenMode.ForRead) as BlockTable;
                    if (bt == null) { tr.Commit(); return; }

                    BlockTableRecord ms = tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite) as BlockTableRecord;
                    if (ms == null) { tr.Commit(); return; }

                    double radius1 = zoomView == null ? 3.0 : PlanPointFlash.InnerRadius(zoomView.Height);
                    double radius2 = zoomView == null ? 6.0 : PlanPointFlash.OuterRadius(zoomView.Height);

                    try
                    {
                        Polyline helpCircle1 = new Polyline();
                        helpCircle1.Closed = true;
                        for (int i = 0; i < 16; i++)
                        {
                            double angle = i * Math.PI * 2 / 16;
                            helpCircle1.AddVertexAt(i, new Point2d(pos.X + radius1 * Math.Cos(angle), pos.Y + radius1 * Math.Sin(angle)), 0, 0, 0);
                        }
                        helpCircle1.ConstantWidth = 0.8;
                        helpCircle1.ColorIndex = 1;
                        _helpCircle1Id = ms.AppendEntity(helpCircle1);
                        tr.AddNewlyCreatedDBObject(helpCircle1, true);

                        Polyline helpCircle2 = new Polyline();
                        helpCircle2.Closed = true;
                        for (int i = 0; i < 16; i++)
                        {
                            double angle = i * Math.PI * 2 / 16;
                            helpCircle2.AddVertexAt(i, new Point2d(pos.X + radius2 * Math.Cos(angle), pos.Y + radius2 * Math.Sin(angle)), 0, 0, 0);
                        }
                        helpCircle2.ConstantWidth = 0.5;
                        helpCircle2.ColorIndex = 2;
                        _helpCircle2Id = ms.AppendEntity(helpCircle2);
                        tr.AddNewlyCreatedDBObject(helpCircle2, true);

                        if (!string.IsNullOrEmpty(p.ContourHandle) && p.ContourHandle != "0")
                        {
                            try
                            {
                                long handleVal;
                                if (long.TryParse(p.ContourHandle, System.Globalization.NumberStyles.HexNumber, null, out handleVal))
                                {
                                    Handle handle = new Handle(handleVal);
                                    ObjectId id = _db.GetObjectId(false, handle, 0);
                                    if (!id.IsNull)
                                    {
                                        _currentContour = tr.GetObject(id, OpenMode.ForRead) as Entity;
                                        if (_currentContour != null)
                                            _currentContour.Highlight();
                                    }
                                }
                            }
                            catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug(CadSectionTool.Utils.Logger.IgnoredExceptionPrefix + ignoredEx.Message); }
                        }
                    }
                    catch (Exception ex)
                    {
                        Utils.Logger.Error("HighlightCurrentPoint出错", ex);
                    }

                    tr.Commit();
                }

                if (zoomView == null)
                    ZoomToPoint(new PlanZoomView { CenterX = pos.X, CenterY = pos.Y, Height = 20.0, Width = 30.0 });
                else
                    ZoomToPoint(zoomView);
            }
            catch (Exception ex)
            {
                Utils.Logger.Error("HighlightCurrentPoint异常", ex);
            }
        }

        private void ClearHelpEntities()
        {
            try
            {
                if (!EnsureCadContext()) return;
                using (DocumentLock dl = _doc.LockDocument())
                using (Transaction tr = _db.TransactionManager.StartTransaction())
                {
                    if (_currentContour != null)
                    {
                        if (!_currentContour.IsDisposed && !_currentContour.IsErased)
                        {
                            try
                            {
                                _currentContour.Unhighlight();
                            }
                            catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug(CadSectionTool.Utils.Logger.IgnoredExceptionPrefix + ignoredEx.Message); }
                        }
                        _currentContour = null;
                    }

                    if (!_helpCircle1Id.IsNull)
                    {
                        try
                        {
                            Entity ent = tr.GetObject(_helpCircle1Id, OpenMode.ForWrite, false, true) as Entity;
                            if (ent != null && !ent.IsErased)
                            {
                                ent.Erase();
                            }
                        }
                        catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug(CadSectionTool.Utils.Logger.IgnoredExceptionPrefix + ignoredEx.Message); }
                        _helpCircle1Id = ObjectId.Null;
                    }
                    if (!_helpCircle2Id.IsNull)
                    {
                        try
                        {
                            Entity ent = tr.GetObject(_helpCircle2Id, OpenMode.ForWrite, false, true) as Entity;
                            if (ent != null && !ent.IsErased)
                            {
                                ent.Erase();
                            }
                        }
                        catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug(CadSectionTool.Utils.Logger.IgnoredExceptionPrefix + ignoredEx.Message); }
                        _helpCircle2Id = ObjectId.Null;
                    }

                    tr.Commit();
                }
            }
            catch (Exception ex)
            {
                Utils.Logger.Error("ClearHelpEntities异常", ex);
            }
        }

        private void ZoomToPoint(PlanZoomView target)
        {
            try
            {
                if (target == null || !EnsureCadContext()) return;
                using (DocumentLock dl = _doc.LockDocument())
                {
                    // V3.51.0 · 沿用当前视图的 Target（不新建 ViewTableRecord 把 Target 清零），
                    // 并把 WCS 中心换算成 DCS 再写 CenterPoint，否则 Target 非零图上定位跑偏。
                    // V3.53.0 · 高度/宽高比由 PlanPointZoom 统一给出，不再写死 height 与 1.5。
                    ViewTableRecord view = _ed.GetCurrentView();
                    double dcsX, dcsY;
                    PlanViewDcs.FromWcs(target.CenterX, target.CenterY, view.Target.X, view.Target.Y,
                        out dcsX, out dcsY);
                    view.CenterPoint = new Point2d(dcsX, dcsY);
                    view.Height = target.Height;
                    view.Width = target.Width;
                    _ed.SetCurrentView(view);
                }
            }
            catch (Exception ex)
            {
                Utils.Logger.Error("ZoomToPoint异常", ex);
            }
        }

        private void btnZoomIn_Click(object sender, EventArgs e)
        {
            try
            {
                if (!EnsureCadContext()) return;
                ViewTableRecord view = _ed.GetCurrentView();
                view.Height = view.Height * 0.5;
                view.Width = view.Width * 0.5;
                _ed.SetCurrentView(view);
            }
            catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug(CadSectionTool.Utils.Logger.IgnoredExceptionPrefix + ignoredEx.Message); }
            lstPoints.Focus();
        }

        private void btnZoomOut_Click(object sender, EventArgs e)
        {
            try
            {
                if (!EnsureCadContext()) return;
                ViewTableRecord view = _ed.GetCurrentView();
                view.Height = view.Height * 2;
                view.Width = view.Width * 2;
                _ed.SetCurrentView(view);
            }
            catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug(CadSectionTool.Utils.Logger.IgnoredExceptionPrefix + ignoredEx.Message); }
            lstPoints.Focus();
        }

        private void btnMove_Click(object sender, EventArgs e)
        {
            try
            {
                if (!EnsureCadContext()) return;
                Point3d basePt, targetPt;
                PromptPointResult ppr1 = AcadDialogHelper.RunEditorPrompt(this, () => _ed.GetPoint("基点："));
                if (ppr1.Status != PromptStatus.OK) { AcadDialogHelper.RestoreAfterEditor(this); return; }
                basePt = ppr1.Value;

                PromptPointResult ppr2 = AcadDialogHelper.RunEditorPrompt(this, () => _ed.GetPoint("目的点："));
                if (ppr2.Status != PromptStatus.OK) { AcadDialogHelper.RestoreAfterEditor(this); return; }
                targetPt = ppr2.Value;

                ViewTableRecord view = _ed.GetCurrentView();
                Point2d newCenter = new Point2d(
                    view.CenterPoint.X + basePt.X - targetPt.X,
                    view.CenterPoint.Y + basePt.Y - targetPt.Y);
                view.CenterPoint = newCenter;
                _ed.SetCurrentView(view);

                AcadDialogHelper.RestoreAfterEditor(this);
                lstPoints.Focus();
            }
            catch (Exception ex)
            {
                AcadDialogHelper.RestoreAfterEditor(this);
                Utils.Logger.Error("平移视图失败", ex);
                AcadDialogHelper.Error(UiNoticeText.OperationFailed("平移视图", ex.Message));
            }
        }

        private void btnOK_Click(object sender, EventArgs e)
        {
            SaveCurrentPoint();
            ClearHelpEntities();
            this.DialogResult = DialogResult.OK;
            this.Close();
        }

        private void btnCancel_Click(object sender, EventArgs e)
        {
            ClearHelpEntities();
            this.DialogResult = DialogResult.Cancel;
            this.Close();
        }
    }
}
