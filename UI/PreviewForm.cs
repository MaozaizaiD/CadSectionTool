using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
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
        private PictureBox _canvas;
        private SectionData _data;
        private ComboBox _cboZeroMode;
        private ZeroElevationMode _currentMode;
        private Label _lblStatus;
        private EventHandler _settingsChangedHandler;
        private bool _syncingMode;

        private sealed class MarkerItem
        {
            public float X;
            public float TerrainY;
            public PreviewMarkerKind Kind;
            public string Label;
            public double Elevation;
        }

        public PreviewForm(SectionData data)
        {
            _data = data?.Clone();
            _currentMode = ReadModeFromSettings();
            Initialize();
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
            toolStrip.Dock = DockStyle.Top;
            toolStrip.Items.Add(new ToolStripLabel("0高程处理:"));
            _cboZeroMode = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 300
            };
            foreach (string label in ZeroElevationChoice.Labels)
                _cboZeroMode.Items.Add(label);
            _cboZeroMode.SelectedIndex = ZeroElevationChoice.ModeToIndex((int)_currentMode);
            _cboZeroMode.SelectedIndexChanged += CboZeroMode_SelectedIndexChanged;
            toolStrip.Items.Add(new ToolStripControlHost(_cboZeroMode));
            ToolStripLabel tip = new ToolStripLabel("切换立即重绘并保存；地形档 0 值点按原值 0 入折线")
            { ForeColor = Color.Gray, Overflow = ToolStripItemOverflow.Never };
            toolStrip.Items.Add(tip);
            this.Controls.Add(toolStrip);

            _canvas = new PictureBox
            {
                Dock = DockStyle.Fill,
                BackColor = Color.White
            };
            _canvas.Paint += Canvas_Paint;
            this.Controls.Add(_canvas);

            _lblStatus = new Label
            {
                Dock = DockStyle.Bottom,
                Height = 46,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(10, 2, 10, 2),
                ForeColor = Color.DarkSlateGray,
                BackColor = Color.FromArgb(244, 248, 251),
                AutoEllipsis = false,
                Font = new Font("微软雅黑", 8.5F)
            };
            this.Controls.Add(_lblStatus);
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
                if (_currentMode == mode && _cboZeroMode.SelectedIndex == idx) return;
                _syncingMode = true;
                try
                {
                    _currentMode = mode;
                    if (_cboZeroMode.SelectedIndex != idx) _cboZeroMode.SelectedIndex = idx;
                }
                finally { _syncingMode = false; }
                RenderPreview();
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
            RenderPreview();
        }

        private void Canvas_Paint(object sender, PaintEventArgs e)
        {
            e.Graphics.Clear(Color.White);
            Rectangle rect = _canvas.ClientRectangle;
            DrawBanner(e.Graphics, rect);
            DrawModePanel(e.Graphics, rect);
            if (_data == null || _data.PointCount == 0)
            {
                DrawCenteredHint(e.Graphics, DrawingRect(rect), "没有交点数据");
                return;
            }
            DrawProfile(e.Graphics, _data, rect);
        }

        private void RenderPreview()
        {
            UpdateStatus();
            _canvas.Invalidate();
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
                if (lo <= hi) range = "高程 " + lo.ToString("F0") + "~" + hi.ToString("F0") + " m";
            }
            string[] lines = PreviewTuning.StatusLines(
                ZeroElevationChoice.Describe((int)_currentMode), range, plan.CountsText(),
                (int)_currentMode);
            _lblStatus.Text = lines[0] + "\n" + lines[1];
        }

        public void UpdateData(SectionData data)
        {
            SectionData snapshot = data?.Clone();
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
                RenderPreview();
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
            using (var font = new Font("微软雅黑", 9.5F, FontStyle.Bold))
            using (var brush = new SolidBrush(accent))
                g.DrawString(PreviewTuning.BannerText((int)_currentMode), font, brush,
                    rect.Left + 18, rect.Top + 8);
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
            using (var titleFont = new Font("微软雅黑", 9F, FontStyle.Bold))
            using (var font = new Font("微软雅黑", 8.5F))
            using (var small = new Font("微软雅黑", 8F))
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
                    "没有可进折线的有效高程点（全是 0 值点或数据不足 2 点）");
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

            double actualMinE = elevations.Min();
            double actualMaxE = elevations.Max();
            double total = Math.Max(distances.Max(), 1.0);
            if (actualMaxE == actualMinE) actualMaxE = actualMinE + 1;
            double range = actualMaxE - actualMinE;
            double padding = range * 0.15;
            double minE = Math.Floor(actualMinE - padding);
            double maxE = Math.Ceiling(actualMaxE + padding);
            if (maxE <= minE) maxE = minE + 1;

            double ex = drawRect.Width / total;
            double ey = drawRect.Height / (maxE - minE);

            using (var penAxis = new Pen(Color.Gray, 1))
            {
                g.DrawLine(penAxis, drawRect.Left, drawRect.Bottom, drawRect.Right, drawRect.Bottom);
                g.DrawLine(penAxis, drawRect.Left, drawRect.Top, drawRect.Left, drawRect.Bottom);
            }

            PointF[] linePts = new PointF[n];
            for (int i = 0; i < n; i++)
            {
                float x = (float)(drawRect.Left + distances[i] * ex);
                float y = (float)(drawRect.Bottom - (elevations[i] - minE) * ey);
                linePts[i] = new PointF(x, y);
            }

            using (var brush = new SolidBrush(Color.FromArgb(50, Color.SkyBlue)))
            {
                PointF[] polygon = new PointF[linePts.Length + 2];
                Array.Copy(linePts, polygon, linePts.Length);
                polygon[linePts.Length] = new PointF(linePts[linePts.Length - 1].X, drawRect.Bottom);
                polygon[linePts.Length + 1] = new PointF(linePts[0].X, drawRect.Bottom);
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
                float x = (float)(drawRect.Left + p.Distance * ex);
                float terrainY = FindTerrainY(distances, linePts, p.Distance);
                if (terrainY == float.MinValue) terrainY = drawRect.Bottom;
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
            DrawGeology(g, data, drawRect, ex, ey, minE, maxE);
        }

        /// <summary>
        /// V3.25.0 · 预览窗地质叠加层：几何全部来自 <see cref="GeologyPlot"/> 的剖面坐标指令，
        /// 这里只做 (里程,高程) → 屏幕像素 的映射，与成图器同一套几何真源。
        /// </summary>
        private void DrawGeology(Graphics g, SectionData data, Rectangle drawRect,
            double ex, double ey, double minE, double maxE)
        {
            if (GeologyStore.IsEmpty()) return;
            var verts = new List<Point3d>(data.ProfileVertices);
            var spine = new ProfileSpine(verts);
            double sMax = ex > 0 ? drawRect.Width / ex : 0;
            if (sMax <= 0) sMax = spine.TotalLength;
            if (sMax <= 0) return;

            // V3.26.0 · 地形线由当前 SectionData 直接给出（同源回填供管理窗/成图器使用）；
            // 符号尺寸按「期望 34 屏幕像素 / 横向比例」反算，保证任何比例尺下都看得见。
            var terrain = TerrainFrom(data);
            GeologyStore.SetTerrain(terrain);
            var snap = GeologyStore.Snapshot(verts);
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

            Func<double, float> X = delegate(double s) { return (float)(drawRect.Left + s * ex); };
            Func<double, float> Y = delegate(double e) { return (float)(drawRect.Bottom - (e - minE) * ey); };
            float unit = (float)(sym * ex);
            if (unit < 8f) unit = 8f;
            var lines = new List<PlotLine>(plot.Lines);
            lines.Sort((a, b) => a.Layer.CompareTo(b.Layer));
            var dots = new List<PlotDot>(plot.Dots);
            dots.Sort((a, b) => a.Layer.CompareTo(b.Layer));

            using (var font = new Font("微软雅黑", 8F))
            using (var small = new Font("微软雅黑", 7F))
            using (var big = new Font("微软雅黑", 9F, FontStyle.Bold))
            {
                foreach (var ln in lines)
                {
                    float width = ln.Weight >= 3 ? 3.5f : (ln.Weight == 2 ? 2f : 1f);
                    using (var pen = new Pen(GeologyRgb(ln.ColorIndex), width))
                    {
                        if (ln.Dashed) pen.DashStyle = DashStyle.Dash;
                        g.DrawLine(pen, X(ln.S1), Y(ln.E1), X(ln.S2), Y(ln.E2));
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
                    if (string.IsNullOrEmpty(lab.Text)) continue;
                    // V3.26.0 · 偏移由指令里的 Dx/Dy（符号单位）统一给出，避让已在纯函数里做完。
                    float tx = X(lab.S) + (float)(lab.Dx * unit);
                    float ty = Y(lab.E) - (float)(lab.Dy * unit);
                    Font f = lab.Size >= 2 ? big : (lab.Size == 1 ? font : small);
                    using (var bg = new SolidBrush(Color.FromArgb(210, Color.White)))
                    {
                        SizeF sz = g.MeasureString(lab.Text, f);
                        g.FillRectangle(bg, tx - 1, ty - 1, sz.Width + 2, sz.Height + 1);
                    }
                    using (var brush = new SolidBrush(GeologyRgb(lab.ColorIndex)))
                        g.DrawString(lab.Text, f, brush, tx, ty);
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
                    text = "0值 " + m.Elevation.ToString("F2");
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
            using (var font = new Font("微软雅黑", 8F))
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

        private static float FindTerrainY(double[] distances, PointF[] linePts, double distance)
        {
            float[] ys = new float[linePts.Length];
            for (int i = 0; i < linePts.Length; i++) ys[i] = linePts[i].Y;
            return CadSectionTool.Utils.UiInteractionRules.SafeTerrainY(
                distances, ys, distance, float.MinValue);
        }

        private static void DrawCenteredHint(Graphics g, Rectangle rect, string text)
        {
            using (var font = new Font("微软雅黑", 10F))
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
