using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows.Forms;
using CadSectionTool.Core;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;
using AcadDoc = Autodesk.AutoCAD.ApplicationServices.Document;
using AcadDb = Autodesk.AutoCAD.DatabaseServices;
using AcadGeom = Autodesk.AutoCAD.Geometry;

namespace CadSectionTool.UI
{
    /// <summary>
    /// 剖面点数据编辑对话框
    /// 以表格形式展示所有剖面点，支持增删改查、注释、验证等功能
    /// </summary>
    public partial class ProfileDataEditorForm : Form
    {
        #region 字段

        private SectionData _originalData;   // 原始数据（用于重置）
        private SectionData _currentData;    // 当前编辑数据
        private BindingList<SectionPoint> _bindingList;

        // V3.7.1：只记录「高程确实被改动过」的点。全表无条件重算会把采集侧
        // DXD_LAYER / DZ_LAYER / PM_LAYER 等来源取证标记全部覆盖成手工编辑标记。
        private readonly HashSet<SectionPoint> _elevationEdited = new HashSet<SectionPoint>();

        private const int ElevationColumnIndex = 2;
        // V368 / U-L1 · 与 SetupGridColumns() 列序同源，取代裸索引 3/4。
        private const int XColumnIndex = 3;
        private const int YColumnIndex = 4;
        private const int ContourLayerColumnIndex = 5;
        private const int LabelSourceColumnIndex = 8;
        private const int HasValueColumnIndex = 9;
        // V3.39.0.11：CSV 导入点无图层值时的显示占位；只改显示，不改底层 ContourLayer。
        private const string NoLayerText = "—";

        // V3.57.0 · 双击表头列排序的视图状态（只改显示行序，不改 _currentData.Points 物理顺序）。
        private List<SectionPoint> _viewPoints;
        private int _sortColumnIndex = -1;
        private PointViewSortDirection _sortDirection = PointViewSortDirection.None;

        // V365 / P0-3 · 编辑窗打开时捕获的文档归属声明；双击定位/闪烁只允许作用于本窗文档。
        private readonly DocClaim _claim;

        // V3.30.0 · 双击定位后的临时闪烁圆（内红外黄），约 1 秒后自动擦除。
        private System.Windows.Forms.Timer _flashTimer;
        private AcadDoc _flashDoc;
        private readonly System.Collections.Generic.List<AcadDb.ObjectId> _flashIds =
            new System.Collections.Generic.List<AcadDb.ObjectId>();
        private int _flashTicks;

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

        /// <summary>V3.7.1：本次会话重算过语义的剖面点数，供主面板编辑回执使用。</summary>
        public int ReevaluatedPointCount { get; private set; }

        #endregion

        #region 构造函数

        /// <summary>
        /// 构造函数
        /// </summary>
        /// <param name="data">要编辑的剖面数据</param>
        public ProfileDataEditorForm(SectionData data)
        {
            this.Font = CadSectionTool.Core.UiDesignTokens.BodyFont();
            InitializeComponent();

            if (data == null)
                throw new ArgumentNullException(nameof(data));

            // V365 / P0-3 · 捕获打开时的文档归属；离屏探针/无活动文档时退化为无归属。
            try
            {
                AcadDoc owner = null;
                if (AcadDialogHelper.TryGetActiveDocument(out owner))
                    _claim = CadSectionTool.Commands.SectionToolCommand.NewClaim(owner);
                else
                    _claim = new DocClaim(SectionSession.NoDocumentKey, 0, string.Empty);
            }
            catch (System.Exception)
            {
                _claim = new DocClaim(SectionSession.NoDocumentKey, 0, string.Empty);
            }

            // 保存原始数据（深拷贝，用于重置）
            _originalData = data.Clone();
            // 当前数据（深拷贝，编辑不影响原数据）
            _currentData = data.Clone();

            // 初始化UI
            InitUI();
            AcadDialogHelper.EnableFontScaling(this);
            AcadDialogHelper.EnableEscapeToClose(this);
            BindData();
            AcadDialogHelper.ApplyUiTokens(this);
        }

        #endregion

        #region 初始化

        private void InitUI()
        {
            // 窗体设置
            this.Text = "剖面数据编辑";
            this.StartPosition = FormStartPosition.CenterScreen;
            this.FormBorderStyle = FormBorderStyle.SizableToolWindow;
            this.MinimumSize = new System.Drawing.Size(700, 450);
            this.Size = new System.Drawing.Size(850, 550);
            this.KeyPreview = true;
            this.KeyDown += ProfileDataEditorForm_KeyDown;
        }

        private void BindData()
        {
            // 创建绑定列表（V3.57.0：视图列表与 _currentData.Points 解耦，排序只改显示行序）
            _viewPoints = SectionPointViewSort.BuildViewOrder(_currentData.Points, _sortColumnIndex, _sortDirection);
            _bindingList = new BindingList<SectionPoint>(_viewPoints);
            _bindingList.AllowEdit = true;
            _bindingList.AllowNew = false;
            _bindingList.AllowRemove = false; // 用按钮控制删除
            _bindingList.RaiseListChangedEvents = true;

            // 绑定到DataGridView
            dgvPoints.DataSource = _bindingList;

            // 设置列
            SetupGridColumns();

            // V3.30.0 · 默认显示 0 高程行；若会话里已勾选过滤则立即生效。
            ApplyZeroElevationFilter();

            // 更新统计信息
            UpdateStats();
        }

        private void SetupGridColumns()
        {
            // 先清空自动生成的列
            dgvPoints.AutoGenerateColumns = false;
            dgvPoints.Columns.Clear();

            // 序号列（UI 审查 M5：窄列头改 #，与 CASS 侧「剖面点」口径一致）
            dgvPoints.Columns.Add(new DataGridViewTextBoxColumn
            {
                DataPropertyName = "Index",
                HeaderText = "#",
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
                // 标准 WinForms 绑定不支持 "Position.X" 嵌套属性路径，改由 CellFormatting 提供。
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

            // V3.39.0.11：列名改「采集图层」明确物理来源语义，与「高程来源」（语义列）区分；
            // 绑定字段仍是 ContourLayer，不改数据结构。空值在 CellFormatting 里显示占位。
            dgvPoints.Columns.Add(new DataGridViewTextBoxColumn
            {
                DataPropertyName = "ContourLayer",
                HeaderText = "采集图层",
                Width = 120,
                ReadOnly = true
            });

            // 点类型：绑定字符串属性，覆盖全部 5 个枚举值（含钻孔点）。
            var typeCol = new DataGridViewComboBoxColumn
            {
                DataPropertyName = "PointClassText",
                HeaderText = "点类型",
                Width = 80
            };
            typeCol.Items.AddRange(CadSectionTool.Utils.UiInteractionRules.PointClassLabels);
            dgvPoints.Columns.Add(typeCol);

            // 点标识
            dgvPoints.Columns.Add(new DataGridViewTextBoxColumn
            {
                DataPropertyName = "PointLabel",
                HeaderText = "点标识",
                Width = 80
            });

            // V3.6.1：把「这个点的高程是从哪来的 / 是不是 0 值点」直接摆到点表里，
            // 用户不必看图面上有没有 pmN 去反推。
            // V3.7.1：这两列仍只读（语义由规则算，不允许手改），但值改由
            // CellFormatting 从 SectionPoint 实时取，编辑高程后能立刻看到新语义。
            dgvPoints.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "colLabelSource",
                DataPropertyName = "LabelSource",
                HeaderText = "高程来源",
                Width = 110,
                ReadOnly = true
            });

            dgvPoints.Columns.Add(new DataGridViewCheckBoxColumn
            {
                Name = "colHasElevationValue",
                DataPropertyName = "HasElevationValue",
                HeaderText = "有高程值",
                Width = 80,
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

            // V3.57.0 · 关闭失效的 Automatic 排序（BindingList 不支持 IBindingList.Sort），
            // 统一由列头双击驱动视图排序，SortGlyphDirection 由 ApplySortGlyphs 显式维护。
            foreach (DataGridViewColumn col in dgvPoints.Columns)
                col.SortMode = DataGridViewColumnSortMode.Programmatic;

            // SetupGridColumns 会被 BindData/RefreshGrid/重置反复调用；
            // 先反订阅再订阅，保证处理器数恒为 1。
            dgvPoints.CellFormatting -= DgvPoints_CellFormatting;
            dgvPoints.CellFormatting += DgvPoints_CellFormatting;
            // V3.29.0 · 双击剖面点行把平面图缩放定位到该点（SetupGridColumns 会重复调用，先反订阅）。
            dgvPoints.CellDoubleClick -= DgvPoints_CellDoubleClick;
            dgvPoints.CellDoubleClick += DgvPoints_CellDoubleClick;
            // V3.57.0 · 双击列头切换视图排序（升序 → 降序 → 恢复默认里程升序）。
            dgvPoints.ColumnHeaderMouseDoubleClick -= DgvPoints_ColumnHeaderMouseDoubleClick;
            dgvPoints.ColumnHeaderMouseDoubleClick += DgvPoints_ColumnHeaderMouseDoubleClick;
            // V3.64.0 · 列宽下限约束：保留用户拖宽自由，拖窄时按列头实测宽 + 内容下限挡住，
            // 避免列头文字被裁切或与相邻列遮盖。SetupGridColumns 可反复调用，策略幂等。
            GridColumnPolicyWinForms.ApplyMinimumWidths(dgvPoints);
            ApplySortGlyphs();
        }

        /// <summary>V3.57.0 · 按当前排序状态同步列头箭头（Programmatic 模式需显式维护）。</summary>
        private void ApplySortGlyphs()
        {
            for (int i = 0; i < dgvPoints.Columns.Count; i++)
            {
                dgvPoints.Columns[i].HeaderCell.SortGlyphDirection =
                    i != _sortColumnIndex || _sortDirection == PointViewSortDirection.None
                        ? SortOrder.None
                        : (_sortDirection == PointViewSortDirection.Ascending
                            ? SortOrder.Ascending : SortOrder.Descending);
            }
        }

        /// <summary>
        /// V3.57.0 · 双击列头切换视图排序：升序 → 降序 → 恢复默认里程升序。
        /// 只重排显示行序，_currentData.Points 的物理顺序不变；异常兜底不冒泡到 CAD 消息循环。
        /// </summary>
        private void DgvPoints_ColumnHeaderMouseDoubleClick(object sender, DataGridViewCellMouseEventArgs e)
        {
            try
            {
                if (e == null || e.ColumnIndex < 0 || e.ColumnIndex >= dgvPoints.Columns.Count) return;
                SectionPointViewSort.NextState(ref _sortColumnIndex, ref _sortDirection, e.ColumnIndex);
                RefreshGrid();
                Utils.Logger.Debug(UiNoticeText.SortHeaderHint + " " +
                    dgvPoints.Columns[e.ColumnIndex].HeaderText + " → " + _sortDirection);
            }
            catch (Exception ex)
            {
                Utils.Logger.Error("双击表头排序时已被拦截", ex);
            }
        }

        /// <summary>
        /// V3.29.0 · 双击表格任意单元格：在平面图按剖面点世界坐标缩放定位。
        /// V3.52.0 · 缩放依据改为局部邻域自适应 + 尊重当前视图缩放（见 PlanPointZoom.Compute），
        /// 不再是固定比例尺；宽高比跟随当前视窗，Target/DCS 换算沿用 V3.51.0。
        /// </summary>
        /// <summary>V365 / P0-3 · 双击定位/闪烁只允许作用于打开本窗时的文档。</summary>
        private bool IsOwnDocumentActive()
        {
            if (_claim == null || string.IsNullOrEmpty(_claim.DocId) ||
                _claim.DocId == SectionSession.NoDocumentKey)
                return false;
            try
            {
                AcadDoc active = AcadApp.DocumentManager.MdiActiveDocument;
                if (active == null) return false;
                return PlanNavigationGuard.Allow(_claim,
                    CadSectionTool.Commands.SectionToolCommand.SessionKeyOf(active));
            }
            catch (System.Exception ex)
            {
                Utils.Logger.Debug("校验编辑窗文档归属失败：" + ex.Message);
                return false;
            }
        }

        private void DgvPoints_CellDoubleClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0 ||
                e.RowIndex >= dgvPoints.Rows.Count) return;
            SectionPoint pt = dgvPoints.Rows[e.RowIndex].DataBoundItem as SectionPoint;
            if (pt == null) return;

            if (!IsOwnDocumentActive())
            {
                Utils.Logger.Warning("剖面点编辑双击定位已拒绝：当前活动文档与编辑窗归属文档不一致。");
                AcadDialogHelper.Info("当前图纸与剖面数据编辑窗所属图纸不一致，已取消平面图定位。");
                return;
            }

            // V3.52.0 · 读取当前平面图视窗高度与宽高比传给缩放策略：
            // 局部邻域自适应 + 当前缩放已合适时只平移不 resize，宽高比跟随当前视图。
            double currentHeight = 0.0, currentAspect = 0.0;
            try
            {
                var activeDoc = AcadApp.DocumentManager.MdiActiveDocument;
                if (activeDoc != null)
                {
                    var curView = activeDoc.Editor.GetCurrentView();
                    currentHeight = curView.Height;
                    if (curView.Height > 1e-9)
                        currentAspect = curView.Width / curView.Height;
                }
            }
            catch (Exception ex)
            {
                Utils.Logger.Debug(PlanPointZoom.FallbackLog + ex.Message);
                currentHeight = 0.0;
                currentAspect = 0.0;
            }

            PlanZoomView view = PlanPointZoom.Compute(_currentData, pt, currentHeight, currentAspect);
            if (view == null) return;

            bool ok = ApplyPlanZoom(view);
            // V3.30.0 · 定位后在剖面点处画临时同心圆并闪烁，避免缩放后找不到点。
            if (ok) StartPointFlash(view);
            Utils.Logger.Info("剖面点编辑双击定位：序号 " + pt.Index +
                "，里程 " + pt.Distance.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) +
                "，中心 (" + view.CenterX.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + ", " + view.CenterY.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) +
                ")，视窗高 " + view.Height.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + (ok ? "，已缩放+闪烁剖面点" : "，CAD 无活动文档"));
        }

        /// <summary>
        /// V3.30.0 · 在当前平面图剖面点处叠加内红外黄双圈，随后定时切换显隐并擦除。
        /// 所有实体都在事务里创建/删除，窗口关闭或再次双击会先清掉上一轮。
        /// </summary>
        private void StartPointFlash(PlanZoomView view)
        {
            StopPointFlash(true);
            if (view == null || !IsOwnDocumentActive()) return;
            AcadDoc doc = AcadApp.DocumentManager.MdiActiveDocument;
            if (doc == null) return;

            try
            {
                double r1 = PlanPointFlash.InnerRadius(view.Height);
                double r2 = PlanPointFlash.OuterRadius(view.Height);
                using (doc.LockDocument())
                using (AcadDb.Transaction tr = doc.Database.TransactionManager.StartTransaction())
                {
                    AcadDb.BlockTable bt = tr.GetObject(doc.Database.BlockTableId, AcadDb.OpenMode.ForRead)
                        as AcadDb.BlockTable;
                    if (bt == null) { tr.Commit(); return; }
                    AcadDb.BlockTableRecord ms = tr.GetObject(bt[AcadDb.BlockTableRecord.ModelSpace],
                        AcadDb.OpenMode.ForWrite) as AcadDb.BlockTableRecord;
                    if (ms == null) { tr.Commit(); return; }

                    _flashIds.Add(AppendFlashCircle(ms, tr, view.CenterX, view.CenterY,
                        r1, PlanPointFlash.InnerColorIndex, 0.8));
                    _flashIds.Add(AppendFlashCircle(ms, tr, view.CenterX, view.CenterY,
                        r2, PlanPointFlash.OuterColorIndex, 0.5));
                    tr.Commit();
                }

                _flashDoc = doc;
                _flashTicks = 0;
                if (_flashTimer == null)
                {
                    _flashTimer = new System.Windows.Forms.Timer();
                    _flashTimer.Interval = PlanPointFlash.IntervalMs;
                    _flashTimer.Tick += FlashTimer_Tick;
                }
                _flashTimer.Start();
                Utils.Logger.Info("剖面点临时闪烁圆：中心 (" + view.CenterX.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) +
                    ", " + view.CenterY.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + ")，半径 " + r1.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) +
                    "/" + r2.ToString("F2", System.Globalization.CultureInfo.InvariantCulture));
            }
            catch (Exception ex)
            {
                Utils.Logger.Error("剖面点临时闪烁圆创建失败", ex);
                StopPointFlash(true);
            }
        }

        private static AcadDb.ObjectId AppendFlashCircle(AcadDb.BlockTableRecord ms,
            AcadDb.Transaction tr, double cx, double cy, double radius, int colorIndex, double width)
        {
            AcadDb.Polyline circle = new AcadDb.Polyline();
            circle.Closed = true;
            for (int i = 0; i < 24; i++)
            {
                double angle = i * Math.PI * 2.0 / 24.0;
                circle.AddVertexAt(i, new AcadGeom.Point2d(
                    cx + radius * Math.Cos(angle), cy + radius * Math.Sin(angle)), 0, 0, 0);
            }
            circle.ConstantWidth = width;
            circle.ColorIndex = colorIndex;
            AcadDb.ObjectId id = ms.AppendEntity(circle);
            tr.AddNewlyCreatedDBObject(circle, true);
            return id;
        }

        private void FlashTimer_Tick(object sender, EventArgs e)
        {
            _flashTicks++;
            if (_flashTicks >= PlanPointFlash.BlinkTicks)
            {
                StopPointFlash(true);
                return;
            }
            try
            {
                bool visible = (_flashTicks % 2 == 1);   // 创建时可见，首拍先隐藏
                using (_flashDoc.LockDocument())
                using (AcadDb.Transaction tr = _flashDoc.Database.TransactionManager.StartTransaction())
                {
                    foreach (AcadDb.ObjectId id in _flashIds)
                    {
                        if (id.IsNull) continue;
                        AcadDb.Entity ent = tr.GetObject(id, AcadDb.OpenMode.ForWrite, false, true)
                            as AcadDb.Entity;
                        if (ent != null) ent.Visible = visible;
                    }
                    tr.Commit();
                }
            }
            catch
            {
                StopPointFlash(true);
            }
        }

        /// <summary>清除上一轮闪烁圆；erase=true 时连实体一起从图纸删除。</summary>
        private void StopPointFlash(bool erase)
        {
            if (_flashTimer != null) _flashTimer.Stop();
            try
            {
                if (erase && _flashDoc != null && _flashIds.Count > 0)
                {
                    using (_flashDoc.LockDocument())
                    using (AcadDb.Transaction tr = _flashDoc.Database.TransactionManager.StartTransaction())
                    {
                        foreach (AcadDb.ObjectId id in _flashIds)
                        {
                            if (id.IsNull) continue;
                            AcadDb.Entity ent = tr.GetObject(id, AcadDb.OpenMode.ForWrite, false, true)
                                as AcadDb.Entity;
                            if (ent != null && !ent.IsErased) ent.Erase();
                        }
                        tr.Commit();
                    }
                }
            }
            catch (Exception ex)
            {
                Utils.Logger.Debug("清理剖面点闪烁圆时被忽略：" + ex.Message);
            }
            finally
            {
                _flashIds.Clear();
                _flashDoc = null;
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            StopPointFlash(true);
            if (_flashTimer != null)
            {
                _flashTimer.Dispose();
                _flashTimer = null;
            }
            base.OnFormClosed(e);
        }

        private bool ApplyPlanZoom(PlanZoomView view)
        {
            try
            {
                if (!IsOwnDocumentActive()) return false;
                var doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc == null) return false;
                using (var dl = doc.LockDocument())
                {
                    var ed = doc.Editor;
                    var cur = ed.GetCurrentView();
                    // V3.51.0 · CenterPoint 是相对 Target 的 DCS 坐标，不是 WCS。
                    // view.CenterX/Y 是交点真实 WCS 坐标（闪烁圆也用它，正确）；
                    // 当 DWG 的 Target 非零（平移/拷贝来的地形图常见）时，
                    // 必须减 Target 再写入 CenterPoint，否则视图中心 = WCS + Target 整体跑偏。
                    double dcsX, dcsY;
                    PlanViewDcs.FromWcs(view.CenterX, view.CenterY, cur.Target.X, cur.Target.Y,
                        out dcsX, out dcsY);
                    cur.CenterPoint = new Autodesk.AutoCAD.Geometry.Point2d(dcsX, dcsY);
                    cur.Height = view.Height;
                    cur.Width = view.Width;
                    ed.SetCurrentView(cur);
                }
                return true;
            }
            catch (Exception ex)
            {
                Utils.Logger.Error("剖面点双击缩放平面图失败", ex);
                return false;
            }
        }

        private void DgvPoints_CellFormatting(object sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0) return;
            SectionPoint pt = dgvPoints.Rows[e.RowIndex].DataBoundItem as SectionPoint;
            if (pt == null) return;
            // X坐标列与 Y坐标列都是嵌套属性，统一在这里格式化（V368 改用命名常量）。
            if (e.ColumnIndex == XColumnIndex)
            {
                e.Value = pt.Position.X.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
                e.FormattingApplied = true;
            }
            else if (e.ColumnIndex == YColumnIndex)
            {
                e.Value = pt.Position.Y.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
                e.FormattingApplied = true;
            }
            // V3.7.1：SectionPoint 未实现 INotifyPropertyChanged，绑定列不会自动重读。
            // 由本事件显式提供最新值，重算后 Invalidate() 即可刷新，不必重建 DataSource。
            // V3.39.0.11：采集图层的空值显示占位。CSV 导入点没有图层列时整列空白，
            // 用户误以为功能缺失；这里只在显示层给「—」，不改 pt.ContourLayer 底层值。
            else if (e.ColumnIndex == ContourLayerColumnIndex)
            {
                string layer = (pt.ContourLayer ?? "").Trim();
                e.Value = layer.Length == 0 ? NoLayerText : layer;
                e.FormattingApplied = true;
            }
            else if (e.ColumnIndex == LabelSourceColumnIndex)
            {
                e.Value = pt.LabelSource ?? "";
                e.FormattingApplied = true;
            }
            else if (e.ColumnIndex == HasValueColumnIndex)
            {
                e.Value = pt.HasElevationValue;
                e.FormattingApplied = true;
            }
        }

        private void UpdateStats()
        {
            if (_currentData != null)
            {
                // V3.7.1：与主面板「统计」按钮用同一个 PointClassSummary 口径，
                // 编辑高程后 0 值点数与 pm 标注数即时变化，不再两处数字不一致。
                var facets = new List<CadSectionTool.Core.PointClassSummary.Facet>();
                foreach (SectionPoint p in _currentData.Points)
                {
                    facets.Add(new CadSectionTool.Core.PointClassSummary.Facet
                    {
                        PointClass = (int)p.PointClass,
                        HasElevationValue = p.HasElevationValue,
                        LabelSource = p.LabelSource ?? "",
                        PointLabel = p.PointLabel ?? ""
                    });
                }
                CadSectionTool.Core.PointClassSummary.Counts c =
                    CadSectionTool.Core.PointClassSummary.Count(facets);

                lblStats.Text = $"共 {_currentData.PointCount} 个剖面点 | " +
                                $"最小高程: {_currentData.MinElevation:F2} | " +
                                $"最大高程: {_currentData.MaxElevation:F2} | " +
                                $"平均高程: {_currentData.AverageElevation:F2} | " +
                                $"总长度: {_currentData.TotalLength:F2} | " +
                                $"0 值 {c.ZeroElevation} / pm {c.PmLabels} | " +
                                "双击行：平面图定位 | " + UiNoticeText.SortHeaderHint +
                                (HideZeroElevationRows
                                    ? $" | 0高程已隐藏 {ZeroElevationRowFilter.HiddenCount(_currentData.Points)}"
                                    : "");
            }
        }

        /// <summary>V3.30.0 · 是否隐藏高程为 0 的行；默认 false（显示）。</summary>
        private bool HideZeroElevationRows
        {
            get { return chkHideZeroElevation != null && chkHideZeroElevation.Checked; }
        }

        private void chkHideZeroElevation_CheckedChanged(object sender, EventArgs e)
        {
            // V3.31.0 · 绝不把 WinForms 异常冒泡到 AutoCAD 的消息循环：
            // 那会触发「应用程序的组件发生了未经处理的异常」并终止 CAD。
            try
            {
                ApplyZeroElevationFilter();
                UpdateStats();
            }
            catch (Exception ex)
            {
                Utils.Logger.Error("切换0高程行过滤时已被拦截", ex);
                try { UpdateStats(); }
                catch { /* 统计栏刷新失败也不能往外抛 */ }
            }
        }

        /// <summary>
        /// V3.31.0 · 只改 Row.Visible，不动数据源；排序/重置/批量改高程后重复调用即可。
        /// 关键：DataGridView 绑定 IList 时内部仍有 CurrencyManager，若把「当前行」
        /// 直接设为不可见会抛 InvalidOperationException（实测会冒泡成 CAD 未处理异常）。
        /// 因此先把 CurrentCell 脱钩，改完可见性再落到第一条可见行。
        /// </summary>
        private void ApplyZeroElevationFilter()
        {
            // 最外层兜底：任何异常都不能逃到 AutoCAD 的消息循环。
            try
            {
                bool hide = HideZeroElevationRows;
                var rows = new System.Collections.Generic.List<DataGridViewRow>();
                foreach (DataGridViewRow row in dgvPoints.Rows) rows.Add(row);

                // 记录一个过滤后仍然可见的候选行，用来恢复光标。
                DataGridViewRow fallback = null;
                foreach (DataGridViewRow row in rows)
                {
                    if (row.IsNewRow) continue;
                    SectionPoint p = row.DataBoundItem as SectionPoint;
                    if (!(hide && p != null && ZeroElevationRowFilter.IsZeroElevation(p.Elevation)))
                    {
                        fallback = row;
                        break;
                    }
                }

                try { dgvPoints.CurrentCell = null; }
                catch (Exception ex) { Utils.Logger.Debug("脱钩当前单元格：" + ex.Message); }

                foreach (DataGridViewRow row in rows)
                {
                    if (row.IsNewRow) continue;
                    SectionPoint pt = row.DataBoundItem as SectionPoint;
                    row.Visible = !(hide && pt != null && ZeroElevationRowFilter.IsZeroElevation(pt.Elevation));
                }

                if (fallback != null && fallback.Visible)
                {
                    try
                    {
                        dgvPoints.CurrentCell = fallback.Cells.Count > ElevationColumnIndex
                            ? fallback.Cells[ElevationColumnIndex] : fallback.Cells[0];
                    }
                    catch (Exception ex) { Utils.Logger.Debug("恢复当前单元格：" + ex.Message); }
                }
            }
            catch (Exception ex)
            {
                Utils.Logger.Error("0高程行过滤已被拦截（不影响数据）", ex);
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

        // V368 / U-S3 · 编辑类子窗防重入闸门，避免同类窗重复打开与回调互相覆盖。
        private readonly ChildFormReentryGuard _childFormGuard = new ChildFormReentryGuard();

        private bool TryBeginChildForm()
        {
            if (!_childFormGuard.TryBegin())
            {
                AcadDialogHelper.Info("编辑子窗已打开，请先完成或关闭后再操作。");
                return false;
            }
            return true;
        }

        private void EndChildForm()
        {
            _childFormGuard.End();
        }

        private void btnAdd_Click(object sender, EventArgs e)
        {
            if (!TryBeginChildForm()) return;
            // 在选中行上方插入剖面点（V3.57.0：按 DataBoundItem 取数据层下标，避免视图排序后错位）
            int insertIndex = _currentData.Points.Count;
            if (dgvPoints.SelectedRows.Count > 0)
            {
                SectionPoint selected = dgvPoints.SelectedRows[0].DataBoundItem as SectionPoint;
                if (selected != null)
                {
                    int dataIndex = _currentData.Points.IndexOf(selected);
                    insertIndex = dataIndex >= 0 ? dataIndex : _currentData.Points.Count;
                }
            }

            AddPointForm dlg = new AddPointForm();
            if (_currentData.Points.Count > 0)
            {
                dlg.PointDistance = _currentData.Points[Math.Min(insertIndex, _currentData.Points.Count - 1)].Distance;
            }
            AcadDialogHelper.ShowModeless(dlg, () =>
            {
                EndChildForm();
                // V3.40.0 / S-07 · 父编辑窗已关闭时，子窗确认不得再回调已释放的父窗。
                if (IsDisposed) { dlg.Dispose(); return; }
                if (dlg.DialogResult == DialogResult.OK)
                {
                    SectionPoint newPt = new SectionPoint();
                    newPt.Distance = dlg.PointDistance;
                    newPt.Elevation = dlg.PointElevation;
                    newPt.Annotation = dlg.PointAnnotation;
                    newPt.ElevationSource = 2;
                    // V3.7.1：手工录入点必须带上语义，否则主面板会显示「有高程值·无来源」。
                    MarkElevationEdited(newPt);

                    _currentData.Points.Insert(Math.Min(insertIndex, _currentData.Points.Count), newPt);
                    _currentData.SortPoints();
                    RefreshGrid();
                }
                dlg.Dispose();
            });
        }

        private void btnAppend_Click(object sender, EventArgs e)
        {
            if (!TryBeginChildForm()) return;
            // 在末尾添加剖面点
            AddPointForm dlg = new AddPointForm();
            if (_currentData.Points.Count > 0)
            {
                var last = _currentData.Points[_currentData.Points.Count - 1];
                dlg.PointDistance = last.Distance + 10;
                dlg.PointElevation = last.Elevation;
            }
            AcadDialogHelper.ShowModeless(dlg, () =>
            {
                EndChildForm();
                // V3.40.0 / S-07 · 父编辑窗已关闭时，子窗确认不得再回调已释放的父窗。
                if (IsDisposed) { dlg.Dispose(); return; }
                if (dlg.DialogResult == DialogResult.OK)
                {
                    SectionPoint newPt = new SectionPoint();
                    newPt.Distance = dlg.PointDistance;
                    newPt.Elevation = dlg.PointElevation;
                    newPt.Annotation = dlg.PointAnnotation;
                    newPt.ElevationSource = 2;
                    MarkElevationEdited(newPt);

                    _currentData.Points.Add(newPt);
                    _currentData.SortPoints();
                    RefreshGrid();
                }
                dlg.Dispose();
            });
        }

        private void btnSort_Click(object sender, EventArgs e)
        {
            // V3.61.0 / F05：按里程排序本身绝不静默删点；重复里程（差 < 0.001 m）
            // 必须先列出受影响点并由用户三选一：删除重复 / 仅排序保留 / 取消恢复原状。
            List<SectionPoint> original = new List<SectionPoint>(_currentData.Points);
            _currentData.SortPoints();

            List<SectionPoint> duplicates = new List<SectionPoint>();
            for (int i = 1; i < _currentData.Points.Count; i++)
            {
                if (Math.Abs(_currentData.Points[i].Distance - _currentData.Points[i - 1].Distance) < 0.001)
                {
                    duplicates.Add(_currentData.Points[i]);
                }
            }

            if (duplicates.Count > 0)
            {
                System.Text.StringBuilder detail = new System.Text.StringBuilder();
                int shown = Math.Min(duplicates.Count, 8);
                for (int i = 0; i < shown; i++)
                {
                    SectionPoint p = duplicates[i];
                    detail.Append("\n  · 里程 K").Append(
                        p.Distance.ToString("F3", System.Globalization.CultureInfo.InvariantCulture));
                    if (!string.IsNullOrEmpty(p.PointLabel))
                        detail.Append("（").Append(p.PointLabel).Append("）");
                }
                if (duplicates.Count > shown)
                    detail.Append("\n  ...另有 ").Append(duplicates.Count - shown).Append(" 个");

                DialogResult answer = AcadDialogHelper.ConfirmYesNoCancel(
                    UiNoticeText.DuplicatePointsConfirm(duplicates.Count, detail.ToString()));
                if (answer == DialogResult.Cancel)
                {
                    _currentData.Points.Clear();
                    _currentData.Points.AddRange(original);
                    return;
                }
                if (answer == DialogResult.Yes)
                {
                    RemovePointsFromBinding(duplicates);
                    // B-V362-03：删除重复点后必须与【删除选中】同样重排序号，避免序号列跳号。
                    for (int i = 0; i < _currentData.Points.Count; i++)
                        _currentData.Points[i].Index = i + 1;
                    AcadDialogHelper.Info(UiNoticeText.DuplicatePointsDeleted(duplicates.Count));
                }
            }

            // V3.57.0 · 物理排序后回到默认里程视图，清除列头排序状态。
            _sortColumnIndex = -1;
            _sortDirection = PointViewSortDirection.None;
            RefreshGrid();
            UpdateStats();
        }

        /// <summary>
        /// R2/P0-1 · V3.57.0 起统一从物理列表 _currentData.Points 删除，
        /// 视图列表由 RefreshGrid 重建，避免视图排序后按显示行索引删错点。
        /// </summary>
        private void RemovePointsFromBinding(IEnumerable<SectionPoint> points)
        {
            if (points == null || _currentData == null) return;
            foreach (SectionPoint pt in points)
            {
                if (pt == null) continue;
                _currentData.Points.Remove(pt);
                // V3.7.1：删掉的点不再参与确定时的兜底重算。
                _elevationEdited.Remove(pt);
            }
        }

        private void btnDelete_Click(object sender, EventArgs e)
        {
            if (dgvPoints.SelectedRows.Count == 0)
            {
                AcadDialogHelper.Info(UiNoticeText.SelectPointFirst("删除"));
                return;
            }

            int count = dgvPoints.SelectedRows.Count;
            if (AcadDialogHelper.Confirm(UiNoticeText.DeletePointsConfirm(count)) == DialogResult.Yes)
            {
                // 收集要删除的对象（从后往前删，避免索引问题）
                List<SectionPoint> toDelete = new List<SectionPoint>();
                foreach (DataGridViewRow row in dgvPoints.SelectedRows)
                {
                    SectionPoint pt = row.DataBoundItem as SectionPoint;
                    if (pt != null)
                        toDelete.Add(pt);
                }

                RemovePointsFromBinding(toDelete);

                // 更新序号（V3.57.0：按物理列表更新，视图排序时不能按显示行序改点号）
                for (int i = 0; i < _currentData.Points.Count; i++)
                {
                    _currentData.Points[i].Index = i + 1;
                }

                RefreshGrid();
                UpdateStats();
            }
        }

        private void btnReset_Click(object sender, EventArgs e)
        {
            if (AcadDialogHelper.Confirm(UiNoticeText.ResetPointsConfirm) == DialogResult.Yes)
            {
                // 恢复原始数据
                _currentData = _originalData.Clone();
                _elevationEdited.Clear();
                ReevaluatedPointCount = 0;
                _sortColumnIndex = -1;
                _sortDirection = PointViewSortDirection.None;
                BindData();
            }
        }

        private void btnValidate_Click(object sender, EventArgs e)
        {
            // 数据验证
            List<string> issues = new List<string>();

            if (_currentData.PointCount < 2)
            {
                issues.Add(UiNoticeText.Insufficient);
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
                    issues.Add($"第 {i} 点与第 {i + 1} 点高差过大（{diff:F2} m），请核查。");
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
                AcadDialogHelper.Info(UiNoticeText.ValidationOk);
            }
            else
            {
                AcadDialogHelper.Info(UiNoticeText.ValidationIssues(issues));
            }
        }

        private void btnBatch_Click(object sender, EventArgs e)
        {
            // 批量调整高程
            if (dgvPoints.SelectedRows.Count == 0)
            {
                AcadDialogHelper.Info(UiNoticeText.SelectPointFirst("批量调整"));
                return;
            }
            if (!TryBeginChildForm()) return;
            // V368 / U-F1 · 点击瞬间快照选中点，回调只操作快照，避免打开子窗后改选行改错对象。
            List<SectionPoint> batchTargets = new List<SectionPoint>();
            foreach (DataGridViewRow row in dgvPoints.SelectedRows)
            {
                SectionPoint pt = row.DataBoundItem as SectionPoint;
                if (pt != null) batchTargets.Add(pt);
            }

            BatchAdjustForm dlg = new BatchAdjustForm();
            AcadDialogHelper.ShowModeless(dlg, () =>
            {
                EndChildForm();
                // V3.40.0 / S-07 · 父编辑窗已关闭时，子窗确认不得再回调已释放的父窗。
                if (IsDisposed) { dlg.Dispose(); return; }
                if (dlg.DialogResult == DialogResult.OK)
                {
                    foreach (SectionPoint pt in batchTargets)
                    {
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
                                // V367 / C-P2-2 · 子窗确定前已拦截近零除数，此处不再静默跳过。
                                pt.Elevation /= dlg.Value;
                                break;
                            case BatchOperation.Set:
                                pt.Elevation = dlg.Value;
                                break;
                        }
                        // V3.7.1：批量调整高程后，语义必须跟着数值走。
                        MarkElevationEdited(pt);
                    }

                    RefreshGrid();
                    UpdateStats();
                }
                dlg.Dispose();
            });
        }

        private void btnCancel_Click(object sender, EventArgs e)
        {
            Confirmed = false;
            this.DialogResult = DialogResult.Cancel;
            this.Close();
        }

        private void btnOK_Click(object sender, EventArgs e)
        {
            // V3.7.1：确定前兜底重算一次，保证任何编辑路径都不漏语义联动。
            ApplyPendingReevaluation();
            Confirmed = true;
            this.DialogResult = DialogResult.OK;
            this.Close();
        }

        private void dgvPoints_CellEndEdit(object sender, DataGridViewCellEventArgs e)
        {
            // V3.7.1：高程列改过就必须重算该点的语义，否则成图器仍按旧值写 pm 文字。
            if (e.RowIndex >= 0 && e.ColumnIndex == ElevationColumnIndex &&
                e.RowIndex < dgvPoints.Rows.Count)
            {
                SectionPoint pt = dgvPoints.Rows[e.RowIndex].DataBoundItem as SectionPoint;
                if (pt != null) MarkElevationEdited(pt);
            }
            // V3.57.0 · 按高程列排序时编辑高程需重建视图序；其余列只重绘即可，无需重建绑定。
            if (_sortColumnIndex == ElevationColumnIndex &&
                _sortDirection != PointViewSortDirection.None)
            {
                RefreshGrid();
            }
            else
            {
                dgvPoints.Invalidate();
            }
            // V3.30.0 · 高程改成/改离 0 时立即进出过滤视图。
            ApplyZeroElevationFilter();
            UpdateStats();
        }

        /// <summary>
        /// V3.7.1：把「高程数值」映射回「高程语义」的唯一落点。
        /// B-V362-01：编辑为 0 值点后必须按当前 0 高程模式重算 dzN/pmN/PointClass/LabelSource，
        /// 与采集侧和模式切换侧完全同源；有真实高程值的点仅清 pmN 并保留用户分类。
        /// </summary>
        private void ReevaluateOne(SectionPoint pt)
        {
            int zeroMode = CadSectionTool.Services.SettingsService.Instance.Current.ZeroElevationMode;
            bool has;
            string source;
            CadSectionTool.Core.PointSemanticReevaluation.Reevaluate(
                pt.Elevation, zeroMode, out has, out source);
            pt.HasElevationValue = has;
            pt.LabelSource = source;
            if (has)
            {
                if (CadSectionTool.Core.PointSemanticReevaluation.ShouldClearPmLabel(has, pt.PointLabel))
                    pt.PointLabel = "";
                return;
            }
            if (_currentData != null)
                CadSectionTool.Core.ZeroElevationModeReevaluation.Reevaluate(
                    _currentData, zeroMode, CadSectionTool.Core.PointSemanticReevaluation.UcsOrigin);
        }

        private void MarkElevationEdited(SectionPoint pt)
        {
            if (pt == null) return;
            if (_elevationEdited.Add(pt)) ReevaluatedPointCount++;
            ReevaluateOne(pt);
        }

        /// <summary>确定时的幂等兜底：重算结果不变，只防止某条编辑路径漏标记。</summary>
        private void ApplyPendingReevaluation()
        {
            foreach (SectionPoint pt in _elevationEdited) ReevaluateOne(pt);
        }

        #endregion

        #region 私有方法

        private void RefreshGrid()
        {
            // V3.40.0 / S-07 · 父窗已关闭/释放时，子窗的延迟回调不得再操作已释放控件，
            // 否则抛 ObjectDisposedException 或让用户确认丢失。
            if (IsDisposed || _currentData == null) return;
            // V3.57.0 · 按当前视图排序状态重建显示行序，_currentData.Points 物理顺序不变。
            dgvPoints.DataSource = null;
            _viewPoints = SectionPointViewSort.BuildViewOrder(_currentData.Points, _sortColumnIndex, _sortDirection);
            _bindingList = new BindingList<SectionPoint>(_viewPoints);
            dgvPoints.DataSource = _bindingList;
            SetupGridColumns();
            ApplySortGlyphs();
            // V3.30.0 · 重建绑定后 Row.Visible 会复位，必须重新套用 0 高程过滤。
            ApplyZeroElevationFilter();
        }

        #endregion

        #region Windows 窗体设计器生成的代码（简化版）

        private System.ComponentModel.IContainer components = null;
        private DataGridView dgvPoints;
        private Button btnAdd;
        private Button btnAppend;
        private Button btnDelete;
        private Button btnReset;
        private Button btnValidate;
        private Button btnBatch;
        private Button btnSort;
        private CheckBox chkHideZeroElevation;
        private Label lblStats;
        private Button btnOK;
        private Button btnCancel;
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
            this.btnAppend = new System.Windows.Forms.Button();
            this.btnDelete = new System.Windows.Forms.Button();
            this.btnReset = new System.Windows.Forms.Button();
            this.btnValidate = new System.Windows.Forms.Button();
            this.btnBatch = new System.Windows.Forms.Button();
            this.btnSort = new System.Windows.Forms.Button();
            this.chkHideZeroElevation = new System.Windows.Forms.CheckBox();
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
            // V3.28.1 全界面真实窗体渲染核查：表格底色与其余界面统一为窗口底色。
            this.dgvPoints.BackgroundColor = System.Drawing.SystemColors.Window;
            this.dgvPoints.Size = new System.Drawing.Size(850, 420);
            this.dgvPoints.TabIndex = 0;
            this.dgvPoints.CellEndEdit += new System.Windows.Forms.DataGridViewCellEventHandler(this.dgvPoints_CellEndEdit);
            //
            // flowLayoutPanel1
            //
            this.flowLayoutPanel1.Controls.Add(this.btnAdd);
            this.flowLayoutPanel1.Controls.Add(this.btnAppend);
            this.flowLayoutPanel1.Controls.Add(this.btnDelete);
            this.flowLayoutPanel1.Controls.Add(this.btnSort);
            this.flowLayoutPanel1.Controls.Add(this.btnBatch);
            this.flowLayoutPanel1.Controls.Add(this.btnValidate);
            this.flowLayoutPanel1.Controls.Add(this.btnReset);
            this.flowLayoutPanel1.Controls.Add(this.chkHideZeroElevation);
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
            this.btnAdd.Text = "插入剖面点";
            this.btnAdd.UseVisualStyleBackColor = true;
            this.btnAdd.Click += new System.EventHandler(this.btnAdd_Click);
            //
            // btnAppend
            //
            this.btnAppend.Location = new System.Drawing.Point(94, 8);
            this.btnAppend.Name = "btnAppend";
            this.btnAppend.Size = new System.Drawing.Size(80, 25);
            this.btnAppend.TabIndex = 1;
            this.btnAppend.Text = "末尾添加";
            this.btnAppend.UseVisualStyleBackColor = true;
            this.btnAppend.Click += new System.EventHandler(this.btnAppend_Click);
            //
            // btnDelete
            //
            this.btnDelete.Location = new System.Drawing.Point(180, 8);
            this.btnDelete.Name = "btnDelete";
            this.btnDelete.Size = new System.Drawing.Size(80, 25);
            this.btnDelete.TabIndex = 2;
            this.btnDelete.Text = "删除选中";
            this.btnDelete.UseVisualStyleBackColor = true;
            this.btnDelete.Click += new System.EventHandler(this.btnDelete_Click);
            //
            // btnSort
            //
            this.btnSort.Location = new System.Drawing.Point(266, 8);
            this.btnSort.Name = "btnSort";
            this.btnSort.Size = new System.Drawing.Size(100, 25);
            this.btnSort.TabIndex = 3;
            this.btnSort.Text = "按里程排序";
            this.btnSort.UseVisualStyleBackColor = true;
            this.btnSort.Click += new System.EventHandler(this.btnSort_Click);
            //
            // btnBatch
            //
            this.btnBatch.Location = new System.Drawing.Point(372, 8);
            this.btnBatch.Name = "btnBatch";
            this.btnBatch.Size = new System.Drawing.Size(100, 25);
            this.btnBatch.TabIndex = 4;
            this.btnBatch.Text = "批量调整高程";
            this.btnBatch.UseVisualStyleBackColor = true;
            this.btnBatch.Click += new System.EventHandler(this.btnBatch_Click);
            //
            // btnValidate
            //
            this.btnValidate.Location = new System.Drawing.Point(478, 8);
            this.btnValidate.Name = "btnValidate";
            this.btnValidate.Size = new System.Drawing.Size(80, 25);
            this.btnValidate.TabIndex = 5;
            this.btnValidate.Text = "数据验证";
            this.btnValidate.UseVisualStyleBackColor = true;
            this.btnValidate.Click += new System.EventHandler(this.btnValidate_Click);
            //
            // btnReset
            //
            this.btnReset.Location = new System.Drawing.Point(564, 8);
            this.btnReset.Name = "btnReset";
            this.btnReset.Size = new System.Drawing.Size(80, 25);
            this.btnReset.TabIndex = 6;
            this.btnReset.Text = "重置数据";
            this.btnReset.UseVisualStyleBackColor = true;
            this.btnReset.Click += new System.EventHandler(this.btnReset_Click);
            //
            // chkHideZeroElevation
            //
            this.chkHideZeroElevation.AutoSize = true;
            this.chkHideZeroElevation.Location = new System.Drawing.Point(650, 9);
            this.chkHideZeroElevation.Margin = new System.Windows.Forms.Padding(8, 6, 0, 0);
            this.chkHideZeroElevation.Name = "chkHideZeroElevation";
            this.chkHideZeroElevation.Size = new System.Drawing.Size(126, 17);
            this.chkHideZeroElevation.TabIndex = 7;
            this.chkHideZeroElevation.Text = "不显示0高程值";
            this.chkHideZeroElevation.UseVisualStyleBackColor = true;
            // V3.30.0 · 默认不勾选：0 高程行默认显示，与既有界面一致。
            this.chkHideZeroElevation.Checked = false;
            this.chkHideZeroElevation.CheckedChanged +=
                new System.EventHandler(this.chkHideZeroElevation_CheckedChanged);
            //
            // lblStats
            //
            this.lblStats.Dock = System.Windows.Forms.DockStyle.Top;
            this.lblStats.Font = CadSectionTool.Core.UiDesignTokens.BodyFont();
            this.lblStats.Location = new System.Drawing.Point(0, 40);
            this.lblStats.Name = "lblStats";
            this.lblStats.Padding = new System.Windows.Forms.Padding(8, 4, 8, 4);
            this.lblStats.Size = new System.Drawing.Size(850, 32);
            this.lblStats.AutoEllipsis = true;
            this.lblStats.TabIndex = 2;
            this.lblStats.Text = "统计信息";
            this.lblStats.BackColor = CadSectionTool.Core.UiDesignTokens.Surface;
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
    /// 添加剖面点对话框
    /// </summary>
    public class AddPointForm : Form
    {
        public double PointDistance { get; set; }
        public double PointElevation { get; set; }
        public string PointAnnotation { get; set; }

        private TextBox txtDistance;
        private TextBox txtElevation;
        private TextBox txtAnnotation;
        private Button btnOK;
        private Button btnCancel;

        public AddPointForm()
        {
            this.Font = CadSectionTool.Core.UiDesignTokens.BodyFont();
            this.Text = "插入剖面点";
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
            btnOK = new Button { Text = "确定", Location = new System.Drawing.Point(90, 100), Size = new System.Drawing.Size(75, 25) };
            btnCancel = new Button { Text = "取消", Location = new System.Drawing.Point(175, 100), Size = new System.Drawing.Size(75, 25), DialogResult = DialogResult.Cancel };
            btnCancel.Click += (s, e) => this.Close();
            this.Controls.Add(btnOK);
            this.Controls.Add(btnCancel);

            this.AcceptButton = btnOK;
            this.CancelButton = btnCancel;

            btnOK.Click += (s, e) =>
            {
                double d, el;
                if (!CadSectionTool.Utils.UiInteractionRules.TryParseFinite(txtDistance.Text, out d) ||
                    !CadSectionTool.Utils.UiInteractionRules.TryParseFinite(txtElevation.Text, out el))
                {
                    AcadDialogHelper.Error(UiNoticeText.InvalidNumber);
                    return;
                }
                PointDistance = d;
                PointElevation = el;
                PointAnnotation = txtAnnotation.Text;
                this.DialogResult = DialogResult.OK;
                this.Close();
            };
            AcadDialogHelper.ApplyUiTokens(this);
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
            this.Font = CadSectionTool.Core.UiDesignTokens.BodyFont();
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
            btnOK = new Button { Text = "确定", Location = new System.Drawing.Point(80, 70), Size = new System.Drawing.Size(75, 25) };
            btnCancel = new Button { Text = "取消", Location = new System.Drawing.Point(160, 70), Size = new System.Drawing.Size(70, 25), DialogResult = DialogResult.Cancel };
            btnCancel.Click += (s, e) => this.Close();
            this.Controls.Add(btnOK);
            this.Controls.Add(btnCancel);

            this.AcceptButton = btnOK;
            this.CancelButton = btnCancel;

            btnOK.Click += (s, e) =>
            {
                double val;
                if (!CadSectionTool.Utils.UiInteractionRules.TryParseFinite(txtValue.Text, out val))
                {
                    AcadDialogHelper.Error(UiNoticeText.InvalidNumber);
                    return;
                }

                // V367 / C-P2-2 + U-F2 · 近零除数在子窗校验阶段直接拦截并给出可见反馈。
                if (cboOperation.SelectedIndex == 3 &&
                    !CadSectionTool.Core.BatchAdjustPolicy.IsValidDivisor(val))
                {
                    AcadDialogHelper.Error("除数不能为 0 或接近 0（|值| <= 0.0001），已取消本次批量调整。");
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
                this.DialogResult = DialogResult.OK;
                this.Close();
            };
            AcadDialogHelper.ApplyUiTokens(this);
        }
    }

    #endregion
}
