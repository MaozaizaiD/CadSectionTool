using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using Autodesk.AutoCAD.Geometry;
using CadSectionTool.Core;

namespace CadSectionTool.UI
{
    /// <summary>
    /// 剖面预览。折线点集、标记种类、分类计数仍全部来自 CAD-free 纯函数
    /// ZeroElevationPreview（委托 ZeroElevationProfile.Build），与定稿成图逐位同源。
    ///
    /// V3.18.0 真机反馈重写呈现层：
    ///   ① 图例原先直接画在曲线右上角，与地形线、dz 标签、说明文字全部叠在一起；
    ///      本版把图例与「四种模式卡」放进右侧独立白色面板，绘图区右侧整块让出。
    ///   ② 点标注原先每个点都固定画在 terrainY-15/-21/-24，里程密集时叠成一团；
    ///      本版用 PreviewTuning.LabelLanes 按里程分配车道，同车道强制最小间距。
    ///   ③ 底部统计原先单行 30px + AutoEllipsis，长文案被省略号吃掉；本版改两行 46px。
    ///   ④ V3.20.4：按用户确认的口径，「全部作为地形点（保留高程值）」档把 0 值点
    ///      按保留的原高程 0 真实纳入地形折线（折线在这些点真实降到 0），
    ///      其余三档仍不进折线；横幅、模式卡、状态栏、成图链同步这一口径。
    /// </summary>
    public class PreviewForm : Form
    {
        /// <summary>方案 C · 两处绘图空态共用（消除精确重复）。</summary>
        public const string NoPolylineHint = "没有可进折线的有效高程点（0 值点或不足 2 点）。";

        private PictureBox _canvas;
        private SectionData _data;
        private ComboBox _cboZeroMode;
        private ZeroElevationMode _currentMode;
        private Label _lblStatus;
        private EventHandler _settingsChangedHandler;
        private bool _syncingMode;

        // V3.40.0 · 比例视图：横纵分母与成图同源，视图只存变换不存业务数据。
        private ComboBox _cboHScale;
        private ComboBox _cboVScale;
        private ToolStripLabel _lblScaleInfo;
        private PreviewScaleView _view;
        private double _viewDpi = 96.0;
        private bool _absoluteView;
        private bool _syncingScale;
        private bool _dragging;
        private int _dragLastX;
        private int _dragLastY;

        private sealed class MarkerItem
        {
            public float X;
            public float TerrainY;
            public PreviewMarkerKind Kind;
            public string Label;
            public double Elevation;
        }

        /// <summary>
        /// R2/P0-2 · 预览与成图端同口径：成果里程恒在 [0, L]。
        /// 构造函数与 UpdateData 必须共用，避免改设置/地质数据触发 UpdateData 时
        /// 缓冲带点重新进入预览（上轮 P0/A6 只在构造函数裁剪的残留）。
        /// </summary>
        private static SectionData TrimToProfile(SectionData data)
        {
            SectionData copy = data?.Clone();
            if (copy != null && copy.TotalLength > 0 && copy.Points != null)
                copy.Points.RemoveAll(p => p == null ||
                    !ProfileRangePolicy.IsInside(p.Distance, copy.TotalLength));
            return copy;
        }

        public PreviewForm(SectionData data)
        {
            _data = TrimToProfile(data);
            _currentMode = ReadModeFromSettings();
            this.Font = CadSectionTool.Core.UiDesignTokens.BodyFont();
            Initialize();
            SyncScaleCombosFromSettings();
            _settingsChangedHandler = (s, e) => SyncModeFromSettings();
            CadSectionTool.Services.SettingsService.Instance.SettingsChanged += _settingsChangedHandler;
            AcadDialogHelper.EnableFontScaling(this);
            AcadDialogHelper.EnableEscapeToClose(this);
            RenderPreview();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            CadSectionTool.Services.SettingsService.Instance.SettingsChanged -= _settingsChangedHandler;
            base.OnFormClosed(e);
        }

        private void Initialize()
        {
            this.Text = "剖面预览 · 0 高程四种处理模式";
            this.Size = new Size(1000, 580);
            this.MinimumSize = new Size(820, 480);
            this.StartPosition = FormStartPosition.CenterParent;

            ToolStrip toolStrip = new ToolStrip();
            toolStrip.Font = CadSectionTool.Core.UiDesignTokens.BodyFont();
            toolStrip.Dock = DockStyle.Top;
            toolStrip.Items.Add(new ToolStripLabel("0高程处理:"));
            _cboZeroMode = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 300,
                Font = CadSectionTool.Core.UiDesignTokens.BodyFont()
            };
            foreach (string label in ZeroElevationChoice.Labels)
                _cboZeroMode.Items.Add(label);
            _cboZeroMode.SelectedIndex = ZeroElevationChoice.ModeToIndex((int)_currentMode);
            _cboZeroMode.SelectedIndexChanged += CboZeroMode_SelectedIndexChanged;
            toolStrip.Items.Add(new ToolStripControlHost(_cboZeroMode));
            ToolStripLabel tip = new ToolStripLabel("切换立即重绘并保存；地形档 0 值点按原值 0 入折线")
            { ForeColor = CadSectionTool.Core.UiDesignTokens.TextSecondary, Overflow = ToolStripItemOverflow.Never };
            toolStrip.Items.Add(tip);
            this.Controls.Add(toolStrip);

            // V3.40.0 · 第二行：横/纵比例尺选择 + 视图放大、缩小、复位、1:1 实际比例。
            // 停靠顺序上本行在 0 高程模式行之下、画布之上，不遮挡任何既有控件。
            ToolStrip scaleStrip = new ToolStrip();
            scaleStrip.Font = CadSectionTool.Core.UiDesignTokens.BodyFont();
            scaleStrip.Dock = DockStyle.Top;
            scaleStrip.Items.Add(new ToolStripLabel("横比例 1:"));
            _cboHScale = CreateScaleCombo();
            scaleStrip.Items.Add(new ToolStripControlHost(_cboHScale));
            scaleStrip.Items.Add(new ToolStripLabel("纵比例 1:"));
            _cboVScale = CreateScaleCombo();
            scaleStrip.Items.Add(new ToolStripControlHost(_cboVScale));
            scaleStrip.Items.Add(new ToolStripSeparator());
            ToolStripButton btnZoomIn = new ToolStripButton("放大")
            { DisplayStyle = ToolStripItemDisplayStyle.Text };
            btnZoomIn.Click += (s, e) => ZoomView(PreviewScalePolicy.DefaultZoomStep);
            scaleStrip.Items.Add(btnZoomIn);
            ToolStripButton btnZoomOut = new ToolStripButton("缩小")
            { DisplayStyle = ToolStripItemDisplayStyle.Text };
            btnZoomOut.Click += (s, e) => ZoomView(1.0 / PreviewScalePolicy.DefaultZoomStep);
            scaleStrip.Items.Add(btnZoomOut);
            ToolStripButton btnResetView = new ToolStripButton("默认视图")
            { DisplayStyle = ToolStripItemDisplayStyle.Text };
            btnResetView.Click += (s, e) => { _absoluteView = false; ResetView(); };
            scaleStrip.Items.Add(btnResetView);
            ToolStripButton btnAbsolute = new ToolStripButton("1:1 实际比例")
            { DisplayStyle = ToolStripItemDisplayStyle.Text };
            // V3.40.1 · 切 1:1 时以绘图区中心为锚点，中心内容不跑位（原实现原点跳回 0,0）。
            btnAbsolute.Click += (s, e) => { _absoluteView = !_absoluteView; RecenterView(); };
            scaleStrip.Items.Add(btnAbsolute);
            _lblScaleInfo = new ToolStripLabel("")
            {
                ForeColor = CadSectionTool.Core.UiDesignTokens.TextSecondary,
                Overflow = ToolStripItemOverflow.Never
            };
            scaleStrip.Items.Add(_lblScaleInfo);
            this.Controls.Add(scaleStrip);

            _canvas = new PictureBox
            {
                Dock = DockStyle.Fill,
                BackColor = CadSectionTool.Core.UiDesignTokens.Canvas,
                Font = CadSectionTool.Core.UiDesignTokens.BodyFont(),
                TabStop = true
            };
            _canvas.Paint += Canvas_Paint;
            _canvas.MouseDown += Canvas_MouseDown;
            _canvas.MouseMove += Canvas_MouseMove;
            _canvas.MouseUp += Canvas_MouseUp;
            _canvas.MouseWheel += Canvas_MouseWheel;
            this.Controls.Add(_canvas);

            _lblStatus = new Label
            {
                Dock = DockStyle.Bottom,
                Height = 46,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(10, 2, 10, 2),
                ForeColor = CadSectionTool.Core.UiDesignTokens.TextPrimary,
                BackColor = CadSectionTool.Core.UiDesignTokens.Surface,
                AutoEllipsis = false,
                Font = CadSectionTool.Core.UiDesignTokens.BodyFont()
            };
            this.Controls.Add(_lblStatus);
            AcadDialogHelper.ApplyUiTokens(this);
        }

        private static ZeroElevationMode ReadModeFromSettings()
        {
            int raw = ZeroElevationChoice.Normalize(
                CadSectionTool.Services.SettingsService.Instance.Current.ZeroElevationMode);
            return (ZeroElevationMode)raw;
        }

        private void SyncModeFromSettings()
        {
            AcadDialogHelper.SafeInvoke(this, () =>
            {
                ZeroElevationMode mode = ReadModeFromSettings();
                int idx = ZeroElevationChoice.ModeToIndex((int)mode);
                bool modeChanged = _currentMode != mode || _cboZeroMode.SelectedIndex != idx;
                if (modeChanged)
                {
                    _syncingMode = true;
                    try
                    {
                        _currentMode = mode;
                        if (_cboZeroMode.SelectedIndex != idx) _cboZeroMode.SelectedIndex = idx;
                    }
                    finally { _syncingMode = false; }
                }
                // V3.40.0：外部设置窗改了横/纵比例时，下拉回显并按新比例重建视图。
                var cur = CadSectionTool.Services.SettingsService.Instance.Current;
                int nx = PreviewScalePolicy.NormalizeDenominator(cur.HorizontalScale);
                int ny = PreviewScalePolicy.NormalizeDenominator(cur.VerticalScale);
                string hText = "1:" + nx.ToString(CultureInfo.InvariantCulture);
                string vText = "1:" + ny.ToString(CultureInfo.InvariantCulture);
                bool scaleChanged = !string.Equals(_cboHScale == null ? "" : _cboHScale.Text,
                    hText, StringComparison.Ordinal) ||
                    !string.Equals(_cboVScale == null ? "" : _cboVScale.Text,
                    vText, StringComparison.Ordinal);
                SyncScaleCombosFromSettings();
                if (scaleChanged)
                {
                    if (_absoluteView) RecenterView();
                    else ResetView();
                }
                else if (modeChanged)
                {
                    // V3.61.0 / F02：预览窗持有 Clone，外部改模式时同步重算副本语义。
                    if (_data != null)
                        ZeroElevationModeReevaluation.Reevaluate(
                            _data, (int)mode, _data.UcsOriginZ);
                    RenderPreview();
                }
            });
        }

        private void CboZeroMode_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (_syncingMode || _cboZeroMode.SelectedIndex < 0) return;
            _currentMode = (ZeroElevationMode)ZeroElevationChoice.IndexToMode(
                _cboZeroMode.SelectedIndex);
            var svc = CadSectionTool.Services.SettingsService.Instance;
            svc.Current.ZeroElevationMode = (int)_currentMode;
            svc.Save();
            svc.NotifySettingsUpdated();
            // V3.61.0 / F02：本窗下拉直接改模式时同步重算预览副本，避免仍显示旧 dzN/pmN。
            if (_data != null)
                ZeroElevationModeReevaluation.Reevaluate(_data, (int)_currentMode, _data.UcsOriginZ);
            RenderPreview();
        }

        private void Canvas_Paint(object sender, PaintEventArgs e)
        {
            e.Graphics.Clear(Color.White);
            Rectangle rect = _canvas.ClientRectangle;
            double dpi = e.Graphics.DpiX > 0 ? e.Graphics.DpiX : 96.0;
            if (Math.Abs(dpi - _viewDpi) > 0.01)
            {
                _viewDpi = dpi;
                ComputeView();
            }
            else EnsureView();

            DrawBanner(e.Graphics, rect);
            DrawModePanel(e.Graphics, rect);
            if (_data == null || _data.PointCount == 0)
            {
                DrawCenteredHint(e.Graphics, DrawingRect(rect), UiNoticeText.EmptyHint);
                DrawScaleBars(e.Graphics, DrawingRect(rect));
                return;
            }
            DrawProfile(e.Graphics, _data, rect);
            DrawScaleBars(e.Graphics, DrawingRect(rect));
        }

        private void RenderPreview()
        {
            UpdateStatus();
            _canvas.Invalidate();
        }

        // ---------- V3.40.0 · 比例尺与视图交互 ----------

        private ComboBox CreateScaleCombo()
        {
            ComboBox cbo = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDown,
                Width = 84,
                Font = CadSectionTool.Core.UiDesignTokens.BodyFont()
            };
            foreach (int n in PreviewScalePolicy.PresetDenominators)
                cbo.Items.Add("1:" + n.ToString(CultureInfo.InvariantCulture));
            cbo.SelectedIndexChanged += ScaleCombo_Changed;
            cbo.Validated += ScaleCombo_Changed;
            cbo.KeyPress += (s, e) => { if (e.KeyChar == (char)13) ApplyScaleFromCombos(); };
            return cbo;
        }

        private void ScaleCombo_Changed(object sender, EventArgs e)
        {
            ApplyScaleFromCombos();
        }

        private static int ParseScaleText(string text)
        {
            string s = (text ?? "").Trim();
            if (s.StartsWith("1:", StringComparison.Ordinal)) s = s.Substring(2).Trim();
            else if (s.StartsWith("1：")) s = s.Substring(2).Trim();
            int value;
            return CadSectionTool.Utils.UiInteractionRules.TryParseScaleInt(s, out value) ? value : 0;
        }

        private static void SetScaleText(ComboBox cbo, int denominator)
        {
            if (cbo == null) return;
            string text = "1:" + PreviewScalePolicy.NormalizeDenominator(denominator)
                .ToString(CultureInfo.InvariantCulture);
            if (!string.Equals(cbo.Text, text, StringComparison.Ordinal)) cbo.Text = text;
        }

        private void ApplyScaleFromCombos()
        {
            if (_syncingScale) return;
            int nx = ParseScaleText(_cboHScale == null ? "" : _cboHScale.Text);
            int ny = ParseScaleText(_cboVScale == null ? "" : _cboVScale.Text);
            if (nx <= 0 || ny <= 0)
            {
                if (_lblScaleInfo != null)
                    _lblScaleInfo.Text = "比例格式无效，请输入 1:1000 这类正整数分母。";
                return;
            }
            var svc = CadSectionTool.Services.SettingsService.Instance;
            if (svc.Current.HorizontalScale == nx && svc.Current.VerticalScale == ny) return;
            svc.Current.HorizontalScale = nx;
            svc.Current.VerticalScale = ny;
            svc.Save();
            svc.NotifySettingsUpdated();
            // V3.40.1 · 在 1:1 下改比例也要保住中心内容，不能跳回原点。
            if (_absoluteView) RecenterView();
            else ResetView();
        }

        private void SyncScaleCombosFromSettings()
        {
            _syncingScale = true;
            try
            {
                var cur = CadSectionTool.Services.SettingsService.Instance.Current;
                SetScaleText(_cboHScale, cur.HorizontalScale);
                SetScaleText(_cboVScale, cur.VerticalScale);
            }
            finally { _syncingScale = false; }
        }

        /// <summary>
        /// UI 审查 M3：fit 与折线绘制共用同一套高程范围 / 总里程。
        /// 原来 ComputeView 用「全部点原始高程」，DrawProfile 却用「带 15% padding 的绘制高程」，
        /// 两套口径让折线在画布里偏移；这里把绘制范围抽成唯一来源，初次渲染与「适应窗口」都走它。
        /// </summary>
        private bool TryDrawRange(out double minE, out double maxE, out double totalDistance)
        {
            minE = 0.0;
            maxE = 1.0;
            totalDistance = 1.0;
            PreviewPlan plan = BuildPlan();
            if (!plan.HasLine || _data == null || _data.Points == null) return false;
            double lo = double.MaxValue, hi = double.MinValue, last = 0.0;
            for (int k = 0; k < plan.LineCount; k++)
            {
                int i = plan.LineIndices[k];
                if (i < 0 || i >= _data.Points.Count) continue;
                SectionPoint p = _data.Points[i];
                if (p == null) continue;
                double v = (plan.LineElevations != null && k < plan.LineElevations.Length)
                    ? plan.LineElevations[k] : p.Elevation;
                if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                if (v < lo) lo = v;
                if (v > hi) hi = v;
                if (p.Distance > last) last = p.Distance;
            }
            if (lo > hi) return false;
            double range = hi > lo ? hi - lo : 1.0;
            double padding = range * 0.15;
            minE = Math.Floor(lo - padding);
            maxE = Math.Ceiling(hi + padding);
            if (maxE <= minE) maxE = minE + 1.0;
            totalDistance = Math.Max(last, 1.0);
            return true;
        }

        private void ComputeView(bool keepCenter = false)
        {
            var s = CadSectionTool.Services.SettingsService.Instance.Current;
            int nx = PreviewScalePolicy.NormalizeDenominator(s.HorizontalScale);
            int ny = PreviewScalePolicy.NormalizeDenominator(s.VerticalScale);
            Rectangle client = _canvas == null ? new Rectangle(0, 0, 800, 400) : _canvas.ClientRectangle;
            Rectangle drawRect = DrawingRect(client);
            double len = 1.0, span = 1.0;
            double minE, maxE;
            if (TryDrawRange(out minE, out maxE, out len)) span = maxE - minE;
            double w = Math.Max(120.0, (double)drawRect.Width);
            double h = Math.Max(100.0, (double)drawRect.Height);
            PreviewScaleView next = _absoluteView
                ? PreviewScalePolicy.Absolute(nx, ny, _viewDpi)
                : PreviewScalePolicy.Fit(nx, ny, len, span, w, h);
            // V3.40.1 · 只有切到 1:1（或在 1:1 下改比例）才重锚；
            // 「默认视图」保持整幅居中的复位语义，不受旧视图影响。
            if (keepCenter && _absoluteView && _view != null && _view.Valid)
                next = PreviewScalePolicy.Reanchor(next, _view,
                    drawRect.Width / 2.0, drawRect.Height / 2.0);
            _view = next;
            UpdateScaleInfo(nx, ny);
        }

        private void UpdateScaleInfo(int nx, int ny)
        {
            if (_lblScaleInfo == null) return;
            double k = PreviewScalePolicy.VerticalExaggeration(nx, ny);
            string mode = _absoluteView ? "1:1 实际比例" : "适应窗口";
            double zoom = _view == null ? 1.0 : _view.Zoom;
            _lblScaleInfo.Text = string.Format(CultureInfo.InvariantCulture,
                "横 1:{0} / 纵 1:{1} · 垂直放大 {2:0.##}× · {3} · 视图 {4:0.##}%",
                nx, ny, k, mode, zoom * 100.0);
        }

        private void EnsureView()
        {
            if (_view == null || !_view.Valid) ComputeView();
        }

        private void ResetView()
        {
            ComputeView();
            RenderPreview();
        }

        /// <summary>V3.40.1 · 以绘图区中心为锚点重建视图，供 1:1 切换与 1:1 下改比例使用。</summary>
        private void RecenterView()
        {
            ComputeView(true);
            RenderPreview();
        }

        private void ZoomView(double factor)
        {
            EnsureView();
            Rectangle drawRect = DrawingRect(_canvas == null
                ? new Rectangle(0, 0, 800, 400) : _canvas.ClientRectangle);
            _view = PreviewScalePolicy.Zoom(_view, factor,
                drawRect.Width / 2.0, drawRect.Height / 2.0);
            var s = CadSectionTool.Services.SettingsService.Instance.Current;
            UpdateScaleInfo(PreviewScalePolicy.NormalizeDenominator(s.HorizontalScale),
                PreviewScalePolicy.NormalizeDenominator(s.VerticalScale));
            RenderPreview();
        }

        private void Canvas_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            EnsureView();
            _dragging = true;
            _dragLastX = e.X;
            _dragLastY = e.Y;
            _canvas.Capture = true;
            _canvas.Focus();
        }

        private void Canvas_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_dragging || _view == null) return;
            double dx = e.X - _dragLastX;
            double dy = e.Y - _dragLastY;
            _dragLastX = e.X;
            _dragLastY = e.Y;
            _view = PreviewScalePolicy.Pan(_view, dx, dy);
            _canvas.Invalidate();
        }

        private void Canvas_MouseUp(object sender, MouseEventArgs e)
        {
            if (!_dragging) return;
            _dragging = false;
            _canvas.Capture = false;
        }

        private void Canvas_MouseWheel(object sender, MouseEventArgs e)
        {
            EnsureView();
            Rectangle drawRect = DrawingRect(_canvas.ClientRectangle);
            double factor = e.Delta > 0
                ? PreviewScalePolicy.DefaultZoomStep
                : 1.0 / PreviewScalePolicy.DefaultZoomStep;
            _view = PreviewScalePolicy.Zoom(_view, factor,
                e.X - drawRect.Left, e.Y - drawRect.Top);
            var s = CadSectionTool.Services.SettingsService.Instance.Current;
            UpdateScaleInfo(PreviewScalePolicy.NormalizeDenominator(s.HorizontalScale),
                PreviewScalePolicy.NormalizeDenominator(s.VerticalScale));
            RenderPreview();
        }

        private void UpdateStatus()
        {
            if (_lblStatus == null) return;
            PreviewPlan plan = BuildPlan();
            string range = "";
            if (plan.HasLine && _data != null)
            {
                // V3.20.4：范围取自「实际绘制用的高程数组」，与折线逐位同源，
                // 不再出现「状态栏写 0~640、画面却按插值 555~640 画」的自相矛盾。
                double[] drawn = plan.LineElevations;
                double lo = double.MaxValue, hi = double.MinValue;
                for (int k = 0; k < plan.LineIndices.Length; k++)
                {
                    int i = plan.LineIndices[k];
                    if (i < 0 || i >= _data.Points.Count) continue;
                    double v = (drawn != null && k < drawn.Length)
                        ? drawn[k]
                        : ZeroElevationProfile.RetainedElevation(_data.Points[i].Elevation);
                    if (v < lo) lo = v;
                    if (v > hi) hi = v;
                }
                if (lo <= hi) range = "高程 " + lo.ToString("F0", System.Globalization.CultureInfo.InvariantCulture) + "~" + hi.ToString("F0", System.Globalization.CultureInfo.InvariantCulture) + " m";
            }
            string[] lines = PreviewTuning.StatusLines(
                ZeroElevationChoice.Describe((int)_currentMode), range, plan.CountsText(),
                (int)_currentMode);
            _lblStatus.Text = lines[0] + "\n" + lines[1];
        }

        public void UpdateData(SectionData data)
        {
            SectionData snapshot = TrimToProfile(data);
            AcadDialogHelper.SafeInvoke(this, () =>
            {
                _data = snapshot;
                ZeroElevationMode mode = ReadModeFromSettings();
                if (mode != _currentMode)
                {
                    _syncingMode = true;
                    try
                    {
                        _currentMode = mode;
                        int idx = ZeroElevationChoice.ModeToIndex((int)mode);
                        if (_cboZeroMode.SelectedIndex != idx) _cboZeroMode.SelectedIndex = idx;
                    }
                    finally { _syncingMode = false; }
                }
                // V3.40.0：数据变了，适应窗口视图的覆盖范围必须重算；
                // 缩放/平移状态不跨数据集沿用，避免新数据显示在画布外。
                ResetView();
            });
        }

        private PreviewPlan BuildPlan()
        {
            PreviewPlan empty = new PreviewPlan();
            if (_data == null || _data.Points == null || _data.Points.Count == 0) return empty;
            PreviewPoint[] pts = new PreviewPoint[_data.Points.Count];
            for (int i = 0; i < _data.Points.Count; i++)
            {
                SectionPoint p = _data.Points[i];
                if (p == null) { pts[i] = new PreviewPoint(); continue; }
                pts[i] = new PreviewPoint
                {
                    Distance = p.Distance,
                    Elevation = p.Elevation,
                    HasElevationValue = p.HasElevationValue,
                    MeasuredElevation = p.MeasuredElevation,
                    PointClass = (int)p.PointClass,
                    Label = p.PointLabel
                };
            }
            return ZeroElevationPreview.Build(pts, (int)_currentMode);
        }

        private static Rectangle DrawingRect(Rectangle rect)
        {
            int margin = 40;
            int panelW = PreviewTuning.LegendPanelWidth;
            int bannerH = PreviewTuning.BannerHeight;
            int w = rect.Width - margin * 2 - panelW - 18;
            int h = rect.Height - bannerH - margin - 26;
            if (w < 120) w = 120;
            if (h < 100) h = 100;
            return new Rectangle(rect.Left + margin, rect.Top + bannerH + 16, w, h);
        }

        private void DrawBanner(Graphics g, Rectangle rect)
        {
            int h = PreviewTuning.BannerHeight;
            Color accent = AccentColor(PreviewTuning.ModeColorKey((int)_currentMode));
            using (var bg = new SolidBrush(Color.FromArgb(246, 249, 252)))
                g.FillRectangle(bg, new Rectangle(rect.Left, rect.Top, rect.Width, h));
            using (var bar = new SolidBrush(accent))
                g.FillRectangle(bar, new Rectangle(rect.Left, rect.Top, 6, h));
            using (var line = new Pen(Color.FromArgb(220, 228, 236)))
                g.DrawLine(line, rect.Left, rect.Top + h - 1, rect.Right, rect.Top + h - 1);
            using (var font = PxFont("微软雅黑", 9.5F, FontStyle.Bold))
            using (var brush = new SolidBrush(accent))
                g.DrawString(PreviewTuning.BannerText((int)_currentMode), font, brush,
                    rect.Left + 18, rect.Top + 8);
        }

        /// <summary>
        /// V3.48.0 H4 · 离屏位图 GDI 绘图字体显式锁定 96 DPI 基准像素（GraphicsUnit.Pixel）。
        /// 预览绘制在固定 96 DPI 的 Bitmap 上，100% 下与 Point 字号逐像素一致；
        /// 显式 Pixel 单位消除字体换算随宿主 DPI 漂移的歧义，与停靠态字体锁定策略同源。
        /// </summary>
        private static Font PxFont(string family, float pointSize, FontStyle style = FontStyle.Regular)
        {
            return new Font(family,
                CadSectionTool.Core.DpiFontPolicy.PointToBaselinePixel(pointSize), style,
                GraphicsUnit.Pixel);
        }

        private static Color AccentColor(string key)
        {
            switch (key)
            {
                case "green": return Color.FromArgb(24, 128, 72);
                case "orange": return Color.FromArgb(196, 96, 8);
                case "purple": return Color.FromArgb(112, 48, 160);
                case "gray": return Color.FromArgb(90, 100, 112);
                default: return Color.Black;
            }
        }

        /// <summary>右侧独立面板：四种模式卡 + 图例，互不压盖、不压曲线。</summary>
        private void DrawModePanel(Graphics g, Rectangle rect)
        {
            int w = PreviewTuning.LegendPanelWidth;
            int top = rect.Top + PreviewTuning.BannerHeight + 8;
            int h = rect.Height - PreviewTuning.BannerHeight - 24;
            if (h < 180) h = 180;
            Rectangle panel = new Rectangle(rect.Right - w - 8, top, w, h);
            using (var bg = new SolidBrush(Color.White))
            using (var border = new Pen(Color.FromArgb(206, 216, 228)))
            {
                g.FillRectangle(bg, panel);
                g.DrawRectangle(border, panel);
            }

            int x = panel.Left + 10;
            int y = panel.Top + 8;
            using (var titleFont = PxFont("微软雅黑", 9F, FontStyle.Bold))
            using (var font = PxFont("微软雅黑", 8.5F))
            using (var small = PxFont("微软雅黑", 8F))
            using (var dark = new SolidBrush(Color.FromArgb(40, 52, 66)))
            using (var gray = new SolidBrush(Color.FromArgb(110, 122, 136)))
            {
                g.DrawString("0 高程处理模式", titleFont, dark, x, y);
                y += 24;
                string[] modes = { "① 忽略（不标注）", "② 全部作为地质点 DZ",
                                   "③ 地形点·保留高程值", "④ 全部作为平峒点 PM" };
                int selected = ZeroElevationPreview.NormalizeMode((int)_currentMode);
                for (int i = 0; i < modes.Length; i++)
                {
                    if (i == selected)
                    {
                        using (var hi = new SolidBrush(Color.FromArgb(232, 242, 252)))
                            g.FillRectangle(hi, new Rectangle(panel.Left + 5, y - 2, w - 10, 20));
                        using (var mark = new SolidBrush(AccentColor(
                            PreviewTuning.ModeColorKey((int)_currentMode))))
                            g.FillRectangle(mark, new Rectangle(panel.Left + 5, y - 2, 3, 20));
                    }
                    g.DrawString(modes[i], small, i == selected ? dark : gray, x + 4, y);
                    y += 22;
                }
                y += 4;
                using (var sep = new Pen(Color.FromArgb(224, 232, 240)))
                    g.DrawLine(sep, panel.Left + 8, y, panel.Right - 8, y);
                y += 8;
                g.DrawString("图例", titleFont, dark, x, y);
                y += 22;
                string[] rows = PreviewTuning.LegendRows();
                Color[] colors = { Color.Blue, Color.Red, Color.Green, Color.Purple, Color.DarkOrange };
                for (int i = 0; i < rows.Length; i++)
                {
                    using (var b = new SolidBrush(colors[i]))
                        g.FillRectangle(b, new Rectangle(x, y + 4, 10, 4));
                    g.DrawString(rows[i], small, dark, x + 16, y);
                    y += 20;
                }
                y += 6;
                using (var sep = new Pen(Color.FromArgb(224, 232, 240)))
                    g.DrawLine(sep, panel.Left + 8, y, panel.Right - 8, y);
                y += 8;
                g.DrawString("橙色空心点 = 0 值点保留数值，", small, gray, x, y);
                y += 16;
                if (selected == ZeroElevationPreview.ModeAllTerrain)
                {
                    g.DrawString("地形档按保留原值 0 真实入折线；", small, gray, x, y);
                    y += 16;
                    g.DrawString("其余三档只改标注、不进折线。", small, gray, x, y);
                }
                else
                {
                    g.DrawString("本档 0 值点不进折线；", small, gray, x, y);
                    y += 16;
                    g.DrawString("只改变标注去向，不改几何。", small, gray, x, y);
                }
            }
        }

        private void DrawProfile(Graphics g, SectionData data, Rectangle rect)
        {
            Rectangle drawRect = DrawingRect(rect);
            PreviewPlan plan = BuildPlan();
            if (!plan.HasLine)
            {
                DrawCenteredHint(g, drawRect,
                    NoPolylineHint);
                return;
            }

            int n = plan.LineCount;
            double[] distances = new double[n];
            double[] elevations = new double[n];
            // 地形档为逐位「保留原始高程值」数组（0 值点即字面 0.00）；其余档为 null，回退点本身高程。
            double[] lineElev = plan.LineElevations;
            for (int i = 0; i < n; i++)
            {
                SectionPoint p = data.Points[plan.LineIndices[i]];
                distances[i] = p.Distance;
                elevations[i] = (lineElev != null && i < lineElev.Length)
                    ? lineElev[i]
                    : p.Elevation;
            }

            double total = Math.Max(distances.Max(), 1.0);
            // UI 审查 M3：与 ComputeView 共用同一套绘制范围，fit 与折线不再各算一套。
            double minE, maxE, unusedLen;
            if (!TryDrawRange(out minE, out maxE, out unusedLen))
            {
                DrawCenteredHint(g, drawRect, NoPolylineHint);
                return;
            }

            // V3.40.0 · 比例尺同源：横/纵像素比恒等于 横分母/纵分母（成图 ssy/ssx），
            // 默认 fit 适应窗口，1:1 实际比例按 DPI 映射；缩放/平移只改视图不改比例关系。
            EnsureView();
            double ex = _view.PxPerMeterX;
            double ey = _view.PxPerMeterY;
            float originX = (float)(drawRect.Left + _view.OriginX);
            float baselineY = (float)(drawRect.Top + _view.BaselineY);

            using (var penAxis = new Pen(Color.Gray, 1))
            {
                g.DrawLine(penAxis, originX, baselineY,
                    originX + (float)(total * ex), baselineY);
                g.DrawLine(penAxis, originX, baselineY,
                    originX, baselineY - (float)((maxE - minE) * ey));
            }

            PointF[] linePts = new PointF[n];
            for (int i = 0; i < n; i++)
            {
                float x = (float)(originX + distances[i] * ex);
                float y = (float)(baselineY - (elevations[i] - minE) * ey);
                linePts[i] = new PointF(x, y);
            }

            using (var brush = new SolidBrush(Color.FromArgb(50, Color.SkyBlue)))
            {
                PointF[] polygon = new PointF[linePts.Length + 2];
                Array.Copy(linePts, polygon, linePts.Length);
                polygon[linePts.Length] = new PointF(linePts[linePts.Length - 1].X, baselineY);
                polygon[linePts.Length + 1] = new PointF(linePts[0].X, baselineY);
                g.FillPolygon(brush, polygon);
            }
            using (var pen = new Pen(Color.Blue, 2))
                g.DrawLines(pen, linePts);
            using (var b = new SolidBrush(Color.Red))
                foreach (var p in linePts)
                    g.FillEllipse(b, p.X - 2, p.Y - 2, 4, 4);

            // V3.18.0：先收集全部标记，再按里程分配标注车道，避免密集点堆成一团。
            List<MarkerItem> items = new List<MarkerItem>();
            for (int k = 0; k < plan.MarkerIndices.Length; k++)
            {
                int idx = plan.MarkerIndices[k];
                if (idx < 0 || idx >= data.Points.Count) continue;
                SectionPoint p = data.Points[idx];
                if (p == null) continue;
                float x = (float)(originX + p.Distance * ex);
                float terrainY = FindTerrainY(distances, linePts, p.Distance);
                if (terrainY == float.MinValue) terrainY = baselineY;
                items.Add(new MarkerItem
                {
                    X = x,
                    TerrainY = terrainY,
                    Kind = plan.MarkerKinds[k],
                    Label = p.PointLabel,
                    Elevation = p.Elevation
                });
            }
            double[] xs = new double[items.Count];
            for (int i = 0; i < items.Count; i++) xs[i] = items[i].X;
            int[] lanes = PreviewTuning.LabelLanes(xs, PreviewTuning.LabelMinGap,
                PreviewTuning.MaxLabelLanes);
            for (int i = 0; i < items.Count; i++)
                DrawMarker(g, drawRect, items[i], lanes[i]);

            // V3.26.0 · 样品已并入地质图层统一出指令，不再单独画一遍（避免双份标记）。
            // 产状 / 钻孔 / 分层 / 样品 / 图例全部由 GeologyPlot 一次编译，与成图器同源。
            DrawGeology(g, data, drawRect, originX, baselineY, ex, ey, minE, maxE);
        }

        /// <summary>
        /// V3.25.0 · 预览窗地质叠加层：几何全部来自 <see cref="GeologyPlot"/> 的剖面坐标指令，
        /// 这里只做 (里程,高程) → 屏幕像素 的映射，与成图器同一套几何真源。
        /// </summary>
        private void DrawGeology(Graphics g, SectionData data, Rectangle drawRect,
            float originX, float baselineY, double ex, double ey, double minE, double maxE)
        {
            if (GeologyStore.IsEmpty()) return;
            var verts = new List<Point3d>(data.ProfileVertices);
            var spine = new ProfileSpine(verts);
            double sMax = ex > 0 ? drawRect.Width / ex : 0;
            if (sMax <= 0) sMax = spine.TotalLength;
            if (sMax <= 0) return;

            // V3.26.0 · 地形线由当前 SectionData 直接给出（同源回填供管理窗/成图器使用）；
            // 符号尺寸按「期望 34 屏幕像素 / 横向比例」反算，保证任何比例尺下都看得见。
            // R3 · 与成图端共用唯一快照入口：同一 SectionData → 同一地形/顶点 → 同一快照。
            var snap = GeologyStore.SnapshotFor(data, verts);
            var terrain = snap.Terrain;
            double sym = ex > 1e-9 ? snap.SymbolPixels / ex : sMax * 0.025;
            var ctx = new GeologyPlotContext
            {
                SMin = 0, SMax = sMax, MinE = minE, MaxE = maxE,
                SymbolMeters = sym, Spine = spine,
                SectionLength = spine.TotalLength,
                TerrainOverride = terrain,
                LegendPosition = snap.LegendPosition,
                DetailedBorehole = snap.DetailedBorehole
            };
            var plot = GeologyPlot.Build(snap, ctx);
            if (plot.IsEmpty()) return;

            Func<double, float> X = delegate(double s) { return (float)(originX + s * ex); };
            Func<double, float> Y = delegate(double e) { return (float)(baselineY - (e - minE) * ey); };
            float unit = (float)(sym * ex);
            if (unit < 8f) unit = 8f;
            // V3.28.6 · 图面绝对单位 → 预览像素。与 AbsHeight 换算同源（2.0 字高 = 8px → 4px/单位）。
            const float FigPx = 4.0f;
            var lines = new List<PlotLine>(plot.Lines);
            lines.Sort((a, b) => a.Layer.CompareTo(b.Layer));
            var dots = new List<PlotDot>(plot.Dots);
            dots.Sort((a, b) => a.Layer.CompareTo(b.Layer));

            // V3.28.8 · 预览端图面文字与 CAD 统一为宋体（UI 控件字体仍用微软雅黑）。
            using (var font = PxFont("宋体", 8F))
            using (var small = PxFont("宋体", 7F))
            using (var big = PxFont("宋体", 9F, FontStyle.Bold))
            {
                foreach (var ln in lines)
                {
                    if (ln.Hidden) continue;   // V3.28.5 · 隐藏色带锚点不预览
                    float width = ln.Weight >= 3 ? 3.5f : (ln.Weight == 2 ? 2f : 1f);
                    using (var pen = new Pen(GeologyRgb(ln.ColorIndex), width))
                    {
                        if (ln.Dashed) pen.DashStyle = DashStyle.Dash;
                        float lx1 = ln.UseFigOffset ? X(ln.S1) + (float)(ln.FigDx1 * FigPx) : X(ln.S1);
                        float ly1 = ln.UseFigOffset ? Y(ln.E1) - (float)(ln.FigDy1 * FigPx) : Y(ln.E1);
                        float lx2 = ln.UseFigOffset ? X(ln.S2) + (float)(ln.FigDx2 * FigPx) : X(ln.S2);
                        float ly2 = ln.UseFigOffset ? Y(ln.E2) - (float)(ln.FigDy2 * FigPx) : Y(ln.E2);
                        g.DrawLine(pen, lx1, ly1, lx2, ly2);
                    }
                }
                foreach (var dot in dots)
                {
                    float r = (float)(dot.Radius * ex);
                    if (r < 2f) r = 2f;
                    else if (r > 8f) r = 8f;
                    using (var brush = new SolidBrush(GeologyRgb(dot.ColorIndex)))
                        g.FillEllipse(brush, X(dot.S) - r, Y(dot.E) - r, r * 2, r * 2);
                }
                foreach (var lab in plot.Labels)
                {
                    if (string.IsNullOrEmpty(lab.Text) || lab.Hidden) continue;
                    // V3.28.6 · v8 钻孔标签走 FigDx/FigDy（图面绝对单位），其它标注仍走 Dx/Dy×符号单位。
                    float tx = lab.UseFigOffset ? X(lab.S) + (float)(lab.FigDx * FigPx)
                                                : X(lab.S) + (float)(lab.Dx * unit);
                    float ty = lab.UseFigOffset ? Y(lab.E) - (float)(lab.FigDy * FigPx)
                                                : Y(lab.E) - (float)(lab.Dy * unit);
                    Font f = lab.Size >= 2 ? big : (lab.Size == 1 ? font : small);
                    if (lab.AbsHeight > 0)
                    {
                        float px = Math.Max(7f, (float)(lab.AbsHeight / 2.0 * 8.0));
                        // V3.28.6 · 与 CAD v8 标签统一为宋体（原微软雅黑导致两端字形不一致）。
                        // V3.48.0 H4 · px 在 100% 下等价于原 Point 字号，显式转 96 DPI 基准像素避免随 DPI 漂移。
                        f = new Font("宋体",
                            CadSectionTool.Core.DpiFontPolicy.PointToBaselinePixel(px), GraphicsUnit.Pixel);
                    }
                    using (var bg = new SolidBrush(Color.FromArgb(210, Color.White)))
                    {
                        SizeF sz = g.MeasureString(lab.Text, f);
                        float bx = tx;
                        if (lab.HAlign == 1) bx = tx - sz.Width / 2f;
                        else if (lab.HAlign == 2) bx = tx - sz.Width;
                        float by = lab.VCenter ? ty - sz.Height / 2f : ty;
                        g.FillRectangle(bg, bx - 1, by - 1, sz.Width + 2, sz.Height + 1);
                    }
                    // V3.28.7 · v8 钻孔标签按配置色上色（默认洋红），与 CAD ByColor 一致；其它标注仍按地层色。
                    using (var brush = new SolidBrush(GeologyRgb(lab.ColorIndex)))
                    {
                        float dx = tx;
                        if (lab.HAlign == 1) dx = tx - g.MeasureString(lab.Text, f).Width / 2f;
                        else if (lab.HAlign == 2) dx = tx - g.MeasureString(lab.Text, f).Width;
                        float dy = lab.VCenter ? ty - g.MeasureString(lab.Text, f).Height / 2f : ty;
                        g.DrawString(lab.Text, f, brush, dx, dy);
                    }
                    if (lab.AbsHeight > 0) f.Dispose();
                }

                int rows = Math.Min(10, plot.Legend.Count);
                if (rows > 0 && plot.LegendPosition != GeologyLegendPosition.None)
                {
                    float lx = plot.LegendPosition == GeologyLegendPosition.TopRight
                        ? drawRect.Right - 226 : drawRect.Left + 10;
                    float ly = drawRect.Top + 8;
                    using (var bg = new SolidBrush(Color.FromArgb(230, Color.White)))
                        g.FillRectangle(bg, lx - 4, ly - 4, 216, rows * 15 + 8);
                    for (int i = 0; i < rows; i++)
                    {
                        var it = plot.Legend[i];
                        using (var brush = new SolidBrush(GeologyRgb(it.ColorIndex)))
                        {
                            g.FillRectangle(brush, lx, ly + i * 15 + 2, 10, 10);
                            g.DrawString((it.Code ?? "") + "  " + (it.Name ?? ""), small, brush,
                                lx + 14, ly + i * 15);
                        }
                    }
                }
            }
        }

        /// <summary>V3.26.0 · 由当前剖面交点构造地形基准线（里程, 高程），供高程缺省吸附。</summary>
        private static List<TerrainNode> TerrainFrom(SectionData data)
        {
            var list = new List<TerrainNode>();
            if (data == null || data.Points == null) return list;
            foreach (var p in data.Points)
                if (p != null && p.HasElevationValue)
                    list.Add(new TerrainNode(p.Distance, p.Elevation));
            return TerrainProfile.Normalize(list);
        }

        /// <summary>CAD 颜色索引 → GDI 颜色（与成图器同一张色板）。</summary>
        private static Color GeologyRgb(int colorIndex)
        {
            int v = StratigraphyPlot.ToRgb(colorIndex);
            return Color.FromArgb((v >> 16) & 0xFF, (v >> 8) & 0xFF, v & 0xFF);
        }

        // V3.26.0 · 样品已并入地质图层指令集（GeologyPlot.Build），
        // 此处不再保留 V3.23.0 的独立样品绘制实现，避免日后误调用造成双份绘制。
        private static void DrawMarker(Graphics g, Rectangle drawRect, MarkerItem m, int lane)
        {
            Color color = Color.Green;
            string text = m.Label ?? "";
            switch (m.Kind)
            {
                case PreviewMarkerKind.Geology:
                    color = Color.FromArgb(24, 128, 72);
                    if (text.Length == 0) text = "dz";
                    break;
                case PreviewMarkerKind.Adit:
                    color = Color.FromArgb(112, 48, 160);
                    if (text.Length == 0) text = "pm";
                    break;
                case PreviewMarkerKind.ZeroTerrain:
                    color = Color.FromArgb(196, 96, 8);
                    // 「保留高程值」模式把被保留的数值直接写出来，这是本模式独有的可见差异。
                    text = "0值 " + m.Elevation.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
                    break;
                default:
                    return;
            }

            float labelY = m.TerrainY - (22 + lane * 18);
            if (labelY < drawRect.Top + 10) labelY = drawRect.Top + 10;
            using (var pen = new Pen(color, 1.2f))
            {
                if (m.Kind == PreviewMarkerKind.Adit || m.Kind == PreviewMarkerKind.ZeroTerrain)
                    pen.DashStyle = DashStyle.Dot;
                g.DrawLine(pen, m.X, m.TerrainY, m.X, labelY);
            }
            using (var brush = new SolidBrush(color))
            {
                if (m.Kind == PreviewMarkerKind.ZeroTerrain)
                {
                    using (var circle = new Pen(color, 1.4f))
                        g.DrawEllipse(circle, m.X - 4, m.TerrainY - 4, 8, 8);
                }
                else if (m.Kind == PreviewMarkerKind.Adit)
                    g.FillRectangle(brush, m.X - 3, m.TerrainY - 3, 6, 6);
                else
                    g.FillEllipse(brush, m.X - 3, m.TerrainY - 3, 6, 6);
            }
            if (string.IsNullOrEmpty(text)) return;
            using (var font = PxFont("微软雅黑", 8F))
            using (var brush = new SolidBrush(color))
            using (var bg = new SolidBrush(Color.FromArgb(238, Color.White)))
            {
                SizeF size = g.MeasureString(text, font);
                float tx = m.X + 5;
                // V3.20.4：允许标签用绘图区右侧到独立面板之间的空隙，避免密集尾簇
                // 一律向左翻折后与左边相邻标签压盖；只有仍放不下才翻折。
                float rightLimit = drawRect.Right + PreviewTuning.LabelRightSlack;
                // 越界时右对齐到可用空隙末端，绝不向左翻折压到同车道相邻标签。
                if (tx + size.Width > rightLimit) tx = rightLimit - size.Width;
                g.FillRectangle(bg, new RectangleF(tx - 1, labelY - 9, size.Width + 2, size.Height));
                g.DrawString(text, font, brush, tx, labelY - 9);
            }
        }

        /// <summary>
        /// V3.40.0 · 图解比例尺：端点像素由当前视图的 px/米 反算（成图端同一 Segments），
        /// 因此任何缩放/平移后尺条读数都与画面尺寸逐位一致。
        /// </summary>
        private void DrawScaleBars(Graphics g, Rectangle drawRect)
        {
            if (_view == null || !_view.Valid) return;
            var s = CadSectionTool.Services.SettingsService.Instance.Current;
            int nx = PreviewScalePolicy.NormalizeDenominator(s.HorizontalScale);
            int ny = PreviewScalePolicy.NormalizeDenominator(s.VerticalScale);
            double dpi = _viewDpi;
            const float barPx = 160f;
            const float vertPx = 90f;
            ScaleBarResult hb = PreviewScalePolicy.Bar(barPx, _view.PxPerMeterX, dpi);
            ScaleBarResult vb = PreviewScalePolicy.Bar(vertPx, _view.PxPerMeterY, dpi);
            if (!hb.Valid || !vb.Valid) return;

            float baseX = drawRect.Left + 40f;
            float baseY = drawRect.Bottom - 20f;
            float vertX = baseX - 26f;
            // V3.40.2 · 用户明确要求标尺背景全透明：不画任何面板底色或边框，
            // 尺条与读数直接叠在画面上，既遮不住地形线，也不会出现"白框切断读数"。

            using (var font = PxFont("宋体", 7.5F))
            using (var text = new SolidBrush(Color.FromArgb(40, 52, 66)))
            using (var black = new SolidBrush(Color.FromArgb(40, 52, 66)))
            using (var white = new SolidBrush(Color.White))
            using (var border = new Pen(Color.FromArgb(120, 132, 146), 1f))
            {
                double k = PreviewScalePolicy.VerticalExaggeration(nx, ny);
                g.DrawString("水平 1:" + nx.ToString(CultureInfo.InvariantCulture), font, text,
                    baseX, baseY - 30f);
                g.DrawString("垂直 1:" + ny.ToString(CultureInfo.InvariantCulture) +
                    "  (垂直放大 " + k.ToString("0.##", CultureInfo.InvariantCulture) + "×)",
                    font, text, baseX, baseY - 16f);

                for (int i = 0; i < hb.SegmentCount; i++)
                {
                    float x1 = baseX + (float)PreviewScalePolicy.BarEndpointPixels(hb, i, dpi);
                    float x2 = baseX + (float)PreviewScalePolicy.BarEndpointPixels(hb, i + 1, dpi);
                    if (x2 <= x1) continue;
                    g.FillRectangle(hb.BlackCells[i] ? black : white, x1, baseY, x2 - x1, 6f);
                    g.DrawRectangle(border, x1, baseY, x2 - x1, 6f);
                }
                for (int i = 0; i <= hb.SegmentCount; i++)
                {
                    float x = baseX + (float)PreviewScalePolicy.BarEndpointPixels(hb, i, dpi);
                    SizeF sz = g.MeasureString(hb.Labels[i], font);
                    g.DrawString(hb.Labels[i], font, text, x - sz.Width / 2f, baseY + 7f);
                }
                g.DrawString("m", font, text, baseX + barPx + 3f, baseY + 7f);

                for (int i = 0; i < vb.SegmentCount; i++)
                {
                    float y2 = baseY + 6f - (float)PreviewScalePolicy.BarEndpointPixels(vb, i + 1, dpi);
                    float y1 = baseY + 6f - (float)PreviewScalePolicy.BarEndpointPixels(vb, i, dpi);
                    if (y1 <= y2) continue;
                    g.FillRectangle(vb.BlackCells[i] ? black : white, vertX, y2, 8f, y1 - y2);
                    g.DrawRectangle(border, vertX, y2, 8f, y1 - y2);
                }
                for (int i = 0; i <= vb.SegmentCount; i++)
                {
                    float y = baseY + 6f - (float)PreviewScalePolicy.BarEndpointPixels(vb, i, dpi);
                    SizeF sz = g.MeasureString(vb.Labels[i], font);
                    g.DrawString(vb.Labels[i], font, text, vertX - sz.Width - 3f, y - sz.Height / 2f);
                }
            }
        }

        private static float FindTerrainY(double[] distances, PointF[] linePts, double distance)
        {
            float[] ys = new float[linePts.Length];
            for (int i = 0; i < linePts.Length; i++) ys[i] = linePts[i].Y;
            return CadSectionTool.Utils.UiInteractionRules.SafeTerrainY(
                distances, ys, distance, float.MinValue);
        }

        private static void DrawCenteredHint(Graphics g, Rectangle rect, string text)
        {
            using (var font = PxFont("微软雅黑", 10F))
            using (var brush = new SolidBrush(Color.DimGray))
            using (var sf = new StringFormat
            { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.DrawString(text, font, brush,
                    new RectangleF(rect.Left, rect.Top, rect.Width, rect.Height), sf);
            }
        }
    }
}
