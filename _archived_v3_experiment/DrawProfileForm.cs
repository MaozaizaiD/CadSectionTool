using System;
using System.Collections.Generic;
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
    public partial class DrawProfileForm : Form
    {
        #region 字段

        private SectionData _sectionData;
        private Document _doc;
        private Database _db;
        private Editor _ed;
        private List<VbaPointData> _vbaPoints;
        private double[] _profileCoords;

        private double _planScale = 1000;
        private double _vertScale = 1000;
        private double _hSpacing = 5;
        private double _vSpacing = 5;
        private Point3d? _predefinedInsertPoint = null;

        #endregion

        #region 构造函数

        public DrawProfileForm(SectionData data, double planScale)
        {
            _sectionData = data;
            _planScale = planScale;
            _doc = AcadApp.DocumentManager.MdiActiveDocument;
            _db = _doc.Database;
            _ed = _doc.Editor;

            InitializeComponent();
            InitDefaults();
        }

        public DrawProfileForm(SectionData data, double planScale, Point3d insertPoint)
        {
            _sectionData = data;
            _planScale = planScale;
            _predefinedInsertPoint = insertPoint;
            _doc = AcadApp.DocumentManager.MdiActiveDocument;
            _db = _doc.Database;
            _ed = _doc.Editor;

            InitializeComponent();
            InitDefaults();
        }

        public DrawProfileForm(SectionData data, double planScale, double elevationZoom, List<VbaPointData> vbaPoints, double[] profileCoords)
        {
            _sectionData = data;
            _planScale = planScale;
            _vertScale = planScale * elevationZoom;
            _vbaPoints = vbaPoints;
            _profileCoords = profileCoords;
            _doc = AcadApp.DocumentManager.MdiActiveDocument;
            _db = _doc.Database;
            _ed = _doc.Editor;

            InitializeComponent();
            InitDefaults();
        }

        #endregion

        #region 初始化组件

        private System.ComponentModel.IContainer components = null;

        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        private GroupBox grpScale;
        private Label lblHorzScale;
        private TextBox txtHorzScale;
        private Label lblVertScale;
        private TextBox txtVertScale;
        private Label lblZoomHint;

        private GroupBox grpElevationRange;
        private Label lblMinElev;
        private TextBox txtMinElev;
        private Label lblMaxElev;
        private TextBox txtMaxElev;
        private Label lblElevHint;

        private GroupBox grpGrid;
        private Label lblHSpacing;
        private TextBox txtHSpacing;
        private Label lblVSpacing;
        private TextBox txtVSpacing;

        private GroupBox grpOptions;
        private CheckBox chkDrawTerrain;
        private CheckBox chkDrawGeology;
        private CheckBox chkDrawAdit;
        private CheckBox chkDrawGrid;
        private CheckBox chkDrawAnnotation;

        private Button btnDraw;
        private Button btnPreview;
        private Button btnClose;

        private Label lblInfo;

        private void InitializeComponent()
        {
            this.components = new System.ComponentModel.Container();
this.Text = "绘制剖面图";
            this.Width = 360;
            this.Height = 520;
            this.FormBorderStyle = FormBorderStyle.FixedToolWindow;
            this.StartPosition = FormStartPosition.Manual;
            this.Font = new SysFont("微软雅黑", 9F);
            AcadDialogHelper.EnableFontScaling(this);
            AcadDialogHelper.EnableEscapeToClose(this);

            int y = 10;

            grpScale = new GroupBox();
            grpScale.Text = "比例设置";
            grpScale.Location = new Point(10, y);
            grpScale.Size = new Size(330, 70);

            lblHorzScale = new Label();
            lblHorzScale.Text = "水平比例 1:";
            lblHorzScale.Location = new Point(12, 20);
            lblHorzScale.Size = new Size(70, 20);

            txtHorzScale = new TextBox();
            txtHorzScale.Location = new Point(88, 18);
            txtHorzScale.Size = new Size(75, 20);

            lblVertScale = new Label();
            lblVertScale.Text = "垂直比例 1:";
            lblVertScale.Location = new Point(12, 44);
            lblVertScale.Size = new Size(70, 20);

            txtVertScale = new TextBox();
            txtVertScale.Location = new Point(88, 42);
            txtVertScale.Size = new Size(75, 20);

            lblZoomHint = new Label();
            lblZoomHint.Text = "高程放大";
            lblZoomHint.Location = new Point(175, 44);
            lblZoomHint.Size = new Size(90, 20);
            lblZoomHint.ForeColor = Color.Gray;

            grpScale.Controls.Add(lblHorzScale);
            grpScale.Controls.Add(txtHorzScale);
            grpScale.Controls.Add(lblVertScale);
            grpScale.Controls.Add(txtVertScale);
            grpScale.Controls.Add(lblZoomHint);
            this.Controls.Add(grpScale);

            y += 80;

            grpElevationRange = new GroupBox();
            grpElevationRange.Text = "高程范围";
            grpElevationRange.Location = new Point(10, y);
            grpElevationRange.Size = new Size(330, 65);

            lblMinElev = new Label();
            lblMinElev.Text = "最低高程：";
            lblMinElev.Location = new Point(12, 20);
            lblMinElev.Size = new Size(55, 20);

            txtMinElev = new TextBox();
            txtMinElev.Location = new Point(72, 18);
            txtMinElev.Size = new Size(75, 20);

            lblMaxElev = new Label();
            lblMaxElev.Text = "最高高程：";
            lblMaxElev.Location = new Point(160, 20);
            lblMaxElev.Size = new Size(55, 20);

            txtMaxElev = new TextBox();
            txtMaxElev.Location = new Point(220, 18);
            txtMaxElev.Size = new Size(55, 20);

            lblElevHint = new Label();
            lblElevHint.Text = "(米)";
            lblElevHint.Location = new Point(12, 42);
            lblElevHint.Size = new Size(300, 20);
            lblElevHint.ForeColor = Color.Gray;

            grpElevationRange.Controls.Add(lblMinElev);
            grpElevationRange.Controls.Add(txtMinElev);
            grpElevationRange.Controls.Add(lblMaxElev);
            grpElevationRange.Controls.Add(txtMaxElev);
            grpElevationRange.Controls.Add(lblElevHint);
            this.Controls.Add(grpElevationRange);

            y += 75;

            grpGrid = new GroupBox();
            grpGrid.Text = "网格设置";
            grpGrid.Location = new Point(10, y);
            grpGrid.Size = new Size(330, 65);

            lblHSpacing = new Label();
            lblHSpacing.Text = "水平间距：";
            lblHSpacing.Location = new Point(12, 20);
            lblHSpacing.Size = new Size(55, 20);

            txtHSpacing = new TextBox();
            txtHSpacing.Text = "10";
            txtHSpacing.Location = new Point(72, 18);
            txtHSpacing.Size = new Size(75, 20);

            lblVSpacing = new Label();
            lblVSpacing.Text = "垂直间距：";
            lblVSpacing.Location = new Point(160, 20);
            lblVSpacing.Size = new Size(55, 20);

            txtVSpacing = new TextBox();
            txtVSpacing.Text = "10";
            txtVSpacing.Location = new Point(220, 18);
            txtVSpacing.Size = new Size(55, 20);

            grpGrid.Controls.Add(lblHSpacing);
            grpGrid.Controls.Add(txtHSpacing);
            grpGrid.Controls.Add(lblVSpacing);
            grpGrid.Controls.Add(txtVSpacing);
            this.Controls.Add(grpGrid);

            y += 75;

            grpOptions = new GroupBox();
            grpOptions.Text = "绘图选项";
            grpOptions.Location = new Point(10, y);
            grpOptions.Size = new Size(330, 95);

            chkDrawTerrain = new CheckBox();
            chkDrawTerrain.Text = "绘制地形线";
            chkDrawTerrain.Location = new Point(12, 18);
            chkDrawTerrain.Size = new Size(120, 20);
            chkDrawTerrain.Checked = true;

            chkDrawGeology = new CheckBox();
            chkDrawGeology.Text = "绘制地质界线";
            chkDrawGeology.Location = new Point(12, 40);
            chkDrawGeology.Size = new Size(120, 20);
            chkDrawGeology.Checked = true;

            chkDrawAdit = new CheckBox();
            chkDrawAdit.Text = "绘制平峒线";
            chkDrawAdit.Location = new Point(12, 62);
            chkDrawAdit.Size = new Size(120, 20);
            chkDrawAdit.Checked = true;

            chkDrawGrid = new CheckBox();
            chkDrawGrid.Text = "绘制网格";
            chkDrawGrid.Location = new Point(165, 18);
            chkDrawGrid.Size = new Size(120, 20);
            chkDrawGrid.Checked = true;

            chkDrawAnnotation = new CheckBox();
            chkDrawAnnotation.Text = "绘制标注";
            chkDrawAnnotation.Location = new Point(165, 40);
            chkDrawAnnotation.Size = new Size(120, 20);
            chkDrawAnnotation.Checked = true;

            grpOptions.Controls.Add(chkDrawTerrain);
            grpOptions.Controls.Add(chkDrawGeology);
            grpOptions.Controls.Add(chkDrawAdit);
            grpOptions.Controls.Add(chkDrawGrid);
            grpOptions.Controls.Add(chkDrawAnnotation);
            this.Controls.Add(grpOptions);

            y += 105;

            btnDraw = new Button();
            btnDraw.Text = "绘制剖面图";
            btnDraw.Location = new Point(10, y);
            btnDraw.Size = new Size(95, 28);
            btnDraw.Click += new EventHandler(btnDraw_Click);

            btnPreview = new Button();
            btnPreview.Text = "预览";
            btnPreview.Location = new Point(115, y);
            btnPreview.Size = new Size(80, 28);
            btnPreview.Click += new EventHandler(btnPreview_Click);

            btnClose = new Button();
            btnClose.Text = "关闭";
            btnClose.Location = new Point(205, y);
            btnClose.Size = new Size(80, 28);
            btnClose.Click += new EventHandler(btnClose_Click);

            this.Controls.Add(btnDraw);
            this.Controls.Add(btnPreview);
            this.Controls.Add(btnClose);

            y += 38;

            lblInfo = new Label();
            lblInfo.Text = "";
            lblInfo.Location = new Point(10, y);
            lblInfo.Size = new Size(330, 30);
            lblInfo.ForeColor = Color.Gray;
            this.Controls.Add(lblInfo);
        }

        #endregion

        #region 私有方法

        private void InitDefaults()
        {
            txtHorzScale.Text = _planScale.ToString();
            txtVertScale.Text = _vertScale.ToString();

            if (_sectionData != null && _sectionData.PointCount > 0)
            {
                double min = double.MaxValue;
                double max = double.MinValue;
                foreach (var p in _sectionData.Points)
                {
                    if (p.PointClass != PointClassType.Invalid && Math.Abs(p.Elevation) > 0.01)
                    {
                        if (p.Elevation < min) min = p.Elevation;
                        if (p.Elevation > max) max = p.Elevation;
                    }
                }
                // V3.5.1：只读显示「自动算出的高程区间」（只取有高程值的地形点，
                // 外扩 ±1 刻度并对齐）；两个文本框仍由用户填写，作为覆盖值。
                List<double> dxdElevations = new List<double>();
                foreach (var p in _sectionData.Points)
                {
                    if (p.PointClass == PointClassType.Terrain && Math.Abs(p.Elevation) > 0.01)
                        dxdElevations.Add(p.Elevation);
                }
                RulerRangeResult autoRange = RulerRange.Resolve(dxdElevations, 10.0, false);
                lblElevHint.Text = autoRange.Valid
                    ? "自动区间 " + autoRange.IntervalText + "（可覆盖）"
                    : "(米)";

                if (min <= max)
                    {
                        double range = max - min;
                        if (range < 10)
                        {
                            min = Math.Floor(min) - 5;
                            max = Math.Ceiling(max) + 5;
                        }
                        else
                        {
                            min = Math.Floor(min - range * 0.1);
                            max = Math.Ceiling(max + range * 0.1);
                        }

                        double ty = 10;
                        if (double.TryParse(txtVSpacing.Text, out ty) && ty > 0)
                        {
                            min = Math.Floor(min / ty) * ty;
                            max = Math.Ceiling(max / ty) * ty;
                        }

                        txtMinElev.Text = min.ToString("F0");
                        txtMaxElev.Text = max.ToString("F0");
                    }
            }

            UpdateZoomInfo();

            txtHorzScale.TextChanged += new EventHandler(scale_TextChanged);
            txtVertScale.TextChanged += new EventHandler(scale_TextChanged);
        }

        private void scale_TextChanged(object sender, EventArgs e)
        {
            UpdateZoomInfo();
        }

        private void UpdateZoomInfo()
        {
            double h, v;
            if (double.TryParse(txtHorzScale.Text, out h) && double.TryParse(txtVertScale.Text, out v) && v > 0)
            {
                double zoom = h / v;
                lblZoomHint.Text = string.Format("高程x{0:G}", zoom);
            }
        }

        // 唯一的参数解析结果，绘图函数只读这里，不再二次 Parse 文本。
        private Utils.UiInteractionRules.ProfileDrawParams _drawParams;

        private bool ValidateInputs()
        {
            Utils.UiInteractionRules.ProfileDrawParams parsed;
            string error;
            if (!Utils.UiInteractionRules.TryParseProfileParams(
                    txtHorzScale.Text, txtVertScale.Text, txtMinElev.Text, txtMaxElev.Text,
                    txtHSpacing.Text, txtVSpacing.Text, out parsed, out error))
            {
                MessageBox.Show(error, "输入无效", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
            _planScale = parsed.HorizontalScale;
            _vertScale = parsed.VerticalScale;
            _hSpacing = parsed.HorizontalSpacing;
            _vSpacing = parsed.VerticalSpacing;
            _drawParams = parsed;
            return true;
        }

        private void btnDraw_Click(object sender, EventArgs e)
        {
            if (!ValidateInputs()) return;
            DrawProfileToCad();
            // 让调用方能区分「绘制成功」与「直接关闭」。
            this.DialogResult = DialogResult.OK;
        }

        private void btnPreview_Click(object sender, EventArgs e)
        {
            if (_sectionData == null || _sectionData.PointCount == 0)
            {
                MessageBox.Show("没有数据可预览！", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using (PreviewForm previewForm = new PreviewForm(_sectionData))
            {
                previewForm.StartPosition = FormStartPosition.CenterScreen;
                AcadDialogHelper.ShowModal(previewForm);
            }
        }

        private void btnClose_Click(object sender, EventArgs e)
        {
            this.DialogResult = DialogResult.Cancel;
            this.Close();
        }

        private void DrawProfileToCad()
        {
            try
            {
                

                // 只读 ValidateInputs 的解析结果：固定区域、已拒绝 NaN/Infinity 与越界值。
                double minElev = _drawParams.MinElevation;
                double maxElev = _drawParams.MaxElevation;
                double sectionScaleX = _drawParams.HorizontalScale;
                double sectionScaleY = _drawParams.VerticalScale;
                double tickX = _drawParams.HorizontalSpacing;
                double tickY = _drawParams.VerticalSpacing;

                List<VbaPointData> points = _vbaPoints;
                if (points == null)
                {
                    points = new List<VbaPointData>();
                    foreach (var p in _sectionData.Points)
                    {
                        if (p.PointClass == PointClassType.Invalid && Math.Abs(p.Elevation) < 0.01)
                        {
                            continue;
                        }

                        VbaPointData spd = new VbaPointData();
                        spd.X = p.Position.X;
                        spd.Y = p.Position.Y;
                        spd.Distance = p.Distance;
                        spd.Elevation = p.Elevation;
                        spd.ColorIndex = p.ColorIndex;
                        spd.Label = p.PointLabel;

                        switch (p.PointClass)
                        {
                            case PointClassType.Terrain:
                                spd.Classification = PointClassification.DXD;
                                break;
                            case PointClassType.Geology:
                                spd.Classification = PointClassification.DZD;
                                break;
                            case PointClassType.Adit:
                                spd.Classification = PointClassification.PMD;
                                break;
                            case PointClassType.Borehole:
                                spd.Classification = PointClassification.ZKD;
                                break;
                            case PointClassType.Invalid:
                                spd.Classification = PointClassification.INO;
                                break;
                        }

                        points.Add(spd);
                    }
                }

                double[] profileCoords = _profileCoords;
                if (profileCoords == null && _sectionData.ProfileVertices != null && _sectionData.ProfileVertices.Count > 0)
                {
                    profileCoords = new double[2 * _sectionData.ProfileVertices.Count];
                    for (int i = 0; i < _sectionData.ProfileVertices.Count; i++)
                    {
                        profileCoords[2 * i] = _sectionData.ProfileVertices[i].X;
                        profileCoords[2 * i + 1] = _sectionData.ProfileVertices[i].Y;
                    }
                }

                double leftEndElev = minElev;
                double rightEndElev = maxElev;
                foreach (var p in _sectionData.Points)
                {
                    if (p.PointClass != PointClassType.Invalid && Math.Abs(p.Elevation) > 0.01)
                    {
                        leftEndElev = p.Elevation;
                        break;
                    }
                }
                for (int i = _sectionData.Points.Count - 1; i >= 0; i--)
                {
                    var p = _sectionData.Points[i];
                    if (p.PointClass != PointClassType.Invalid && Math.Abs(p.Elevation) > 0.01)
                    {
                        rightEndElev = p.Elevation;
                        break;
                    }
                }

                PromptPointResult ppr = AcadDialogHelper.RunEditorPrompt(this, () => _ed.GetPoint("\n请指定剖面图插入点："));
                if (ppr.Status != PromptStatus.OK)
                {
                    AcadDialogHelper.RestoreAfterEditor(this);
                    return;
                }

                VbaProfileGenerator generator = new VbaProfileGenerator(_doc);
                Point3d insertPt = ppr.Value;
                double extendDistance = 0;
                var settings = Services.SettingsService.Instance.Current;
                if (settings.ExtendEnabled)
                {
                    extendDistance = settings.ExtendDistance;
                }
                generator.DrawDWG(points, profileCoords, _planScale, sectionScaleX, sectionScaleY,
                    minElev, maxElev, leftEndElev, rightEndElev, tickX, tickY, false, false, null, insertPt, extendDistance);

                AcadDialogHelper.RestoreAfterEditor(this);
                MessageBox.Show("剖面图绘制完成！", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                AcadDialogHelper.RestoreAfterEditor(this);
                MessageBox.Show("绘制出错：" + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
                Utils.Logger.Error("绘制剖面出错", ex);
            }
        }

        private void DrawGrid(BlockTableRecord ms, Transaction tr, Point3d origin,
            double width, double height, double minElev, double maxElev, double totalLen)
        {
            LayerTable lt = tr.GetObject(_db.LayerTableId, OpenMode.ForRead) as LayerTable;
            ObjectId gridLayerId = CreateLayerIfNotExists(lt, tr, "PM_GRID", 8);

            int hCount, vCount;
            if (!Utils.UiInteractionRules.TryComputeGridCounts(
                    totalLen, minElev, maxElev, _hSpacing, _vSpacing, out hCount, out vCount))
                return; // 非法参数或网格线过多时直接跳过网格，不产生溢出循环

            double hStep = width / totalLen * _hSpacing;
            double vStep = height / (maxElev - minElev) * _vSpacing;

            for (int i = 0; i <= hCount; i++)
            {
                double x = origin.X + i * hStep;
                if (x > origin.X + width + 0.001) x = origin.X + width;

                Line line = new Line(
                    new Point3d(x, origin.Y, 0),
                    new Point3d(x, origin.Y + height, 0));
                line.LayerId = gridLayerId;
                ms.AppendEntity(line);
                tr.AddNewlyCreatedDBObject(line, true);
            }

            for (int i = 0; i <= vCount; i++)
            {
                double y = origin.Y + i * vStep;
                if (y > origin.Y + height + 0.001) y = origin.Y + height;

                Line line = new Line(
                    new Point3d(origin.X, y, 0),
                    new Point3d(origin.X + width, y, 0));
                line.LayerId = gridLayerId;
                ms.AppendEntity(line);
                tr.AddNewlyCreatedDBObject(line, true);
            }

            Polyline border = new Polyline();
            border.AddVertexAt(0, new Point2d(origin.X, origin.Y), 0, 0, 0);
            border.AddVertexAt(1, new Point2d(origin.X + width, origin.Y), 0, 0, 0);
            border.LayerId = gridLayerId;
            border.ConstantWidth = 0.3;
            ms.AppendEntity(border);
            tr.AddNewlyCreatedDBObject(border, true);

            border = new Polyline();
            border.AddVertexAt(0, new Point2d(origin.X, origin.Y + height), 0, 0, 0);
            border.AddVertexAt(1, new Point2d(origin.X + width, origin.Y + height), 0, 0, 0);
            border.LayerId = gridLayerId;
            border.ConstantWidth = 0.3;
            ms.AppendEntity(border);
            tr.AddNewlyCreatedDBObject(border, true);

            border = new Polyline();
            border.AddVertexAt(0, new Point2d(origin.X, origin.Y), 0, 0, 0);
            border.AddVertexAt(1, new Point2d(origin.X, origin.Y + height), 0, 0, 0);
            border.LayerId = gridLayerId;
            border.ConstantWidth = 0.3;
            ms.AppendEntity(border);
            tr.AddNewlyCreatedDBObject(border, true);

            border = new Polyline();
            border.AddVertexAt(0, new Point2d(origin.X + width, origin.Y), 0, 0, 0);
            border.AddVertexAt(1, new Point2d(origin.X + width, origin.Y + height), 0, 0, 0);
            border.LayerId = gridLayerId;
            border.ConstantWidth = 0.3;
            ms.AppendEntity(border);
            tr.AddNewlyCreatedDBObject(border, true);
        }

        private void DrawProfileLines(BlockTableRecord ms, Transaction tr, Point3d origin,
            double width, double height, double minElev, double maxElev, double totalLen)
        {
            LayerTable lt = tr.GetObject(_db.LayerTableId, OpenMode.ForRead) as LayerTable;
            ObjectId terrainLayerId = CreateLayerIfNotExists(lt, tr, "PM_TERRAIN", 1);
            ObjectId geologyLayerId = CreateLayerIfNotExists(lt, tr, "PM_GEOLOGY", 3);
            ObjectId aditLayerId = CreateLayerIfNotExists(lt, tr, "PM_ADIT", 5);

            var terrainPoints = new List<Point2d>();
            var geologyPoints = new List<Point2d>();
            var aditPoints = new List<Point2d>();

            foreach (var p in _sectionData.Points)
            {
                if (p.Elevation < minElev || p.Elevation > maxElev) continue;

                double x = origin.X + (p.Distance / totalLen) * width;
                double y = origin.Y + ((p.Elevation - minElev) / (maxElev - minElev)) * height;

                switch (p.PointClass)
                {
                    case PointClassType.Terrain:
                        if (chkDrawTerrain.Checked) terrainPoints.Add(new Point2d(x, y));
                        break;
                    case PointClassType.Geology:
                        if (chkDrawGeology.Checked) geologyPoints.Add(new Point2d(x, y));
                        break;
                    case PointClassType.Adit:
                        if (chkDrawAdit.Checked) aditPoints.Add(new Point2d(x, y));
                        break;
                }
            }

            if (terrainPoints.Count >= 2)
            {
                Polyline pline = new Polyline();
                for (int i = 0; i < terrainPoints.Count; i++)
                {
                    pline.AddVertexAt(i, terrainPoints[i], 0, 0, 0);
                }
                pline.LayerId = terrainLayerId;
                pline.ConstantWidth = 0.25;
                ms.AppendEntity(pline);
                tr.AddNewlyCreatedDBObject(pline, true);
            }

            if (geologyPoints.Count >= 2)
            {
                Polyline pline = new Polyline();
                for (int i = 0; i < geologyPoints.Count; i++)
                {
                    pline.AddVertexAt(i, geologyPoints[i], 0, 0, 0);
                }
                pline.LayerId = geologyLayerId;
                pline.ConstantWidth = 0.2;
                ms.AppendEntity(pline);
                tr.AddNewlyCreatedDBObject(pline, true);
            }

            if (aditPoints.Count >= 1)
            {
                foreach (var pt in aditPoints)
                {
                    Circle circle = new Circle(new Point3d(pt.X, pt.Y, 0), Vector3d.ZAxis, 0.8);
                    circle.LayerId = aditLayerId;
                    ms.AppendEntity(circle);
                    tr.AddNewlyCreatedDBObject(circle, true);
                }
            }
        }

        private void DrawAnnotations(BlockTableRecord ms, Transaction tr, Point3d origin,
            double width, double height, double minElev, double maxElev, double totalLen)
        {
            LayerTable lt = tr.GetObject(_db.LayerTableId, OpenMode.ForRead) as LayerTable;
            ObjectId textLayerId = CreateLayerIfNotExists(lt, tr, "PM_TEXT", 7);

            double textHeight = 2.5;

            int vCount = (int)Math.Ceiling((maxElev - minElev) / _vSpacing);
            double vStep = height / (maxElev - minElev) * _vSpacing;

            for (int i = 0; i <= vCount; i++)
            {
                double elev = minElev + i * _vSpacing;
                double y = origin.Y + i * vStep;
                if (y > origin.Y + height + 0.001) y = origin.Y + height;

                DBText text = new DBText();
                text.Position = new Point3d(origin.X - textHeight * 3, y - textHeight * 0.35, 0);
                text.Height = textHeight;
                text.TextString = elev.ToString("F0");
                text.LayerId = textLayerId;
                text.HorizontalMode = TextHorizontalMode.TextRight;
                text.VerticalMode = TextVerticalMode.TextVerticalMid;
                text.AlignmentPoint = text.Position;
                ms.AppendEntity(text);
                tr.AddNewlyCreatedDBObject(text, true);
            }

            int hCount = (int)Math.Ceiling(totalLen / _hSpacing);
            double hStep = width / totalLen * _hSpacing;

            for (int i = 0; i <= hCount; i++)
            {
                double dist = i * _hSpacing;
                double x = origin.X + i * hStep;
                if (x > origin.X + width + 0.001) x = origin.X + width;

                DBText text = new DBText();
                text.Position = new Point3d(x, origin.Y - textHeight * 1.5, 0);
                text.Height = textHeight;
                text.TextString = dist.ToString("F0");
                text.LayerId = textLayerId;
                text.HorizontalMode = TextHorizontalMode.TextCenter;
                text.AlignmentPoint = text.Position;
                ms.AppendEntity(text);
                tr.AddNewlyCreatedDBObject(text, true);
            }

            DBText title = new DBText();
            title.Position = new Point3d(origin.X + width / 2, origin.Y + height + textHeight * 1.5, 0);
            title.Height = textHeight * 1.5;
            title.TextString = _sectionData.ProfileName;
            title.LayerId = textLayerId;
            title.HorizontalMode = TextHorizontalMode.TextCenter;
            title.AlignmentPoint = title.Position;
            ms.AppendEntity(title);
            tr.AddNewlyCreatedDBObject(title, true);
        }

        private ObjectId CreateLayerIfNotExists(LayerTable lt, Transaction tr, string layerName, short colorIndex)
        {
            if (lt.Has(layerName))
            {
                return lt[layerName];
            }

            LayerTableRecord ltr = new LayerTableRecord();
            ltr.Name = layerName;
            ltr.Color = Autodesk.AutoCAD.Colors.Color.FromColorIndex(Autodesk.AutoCAD.Colors.ColorMethod.ByAci, colorIndex);

            lt.UpgradeOpen();
            ObjectId id = lt.Add(ltr);
            tr.AddNewlyCreatedDBObject(ltr, true);

            return id;
        }

        #endregion
    }
}
