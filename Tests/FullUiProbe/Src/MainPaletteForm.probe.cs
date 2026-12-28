using System;
using System.Collections.Generic;
using System.Windows.Forms;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.EditorInput;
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
        /// <summary>
        /// V3.20.4 真机异常修复：PaletteSet.Add → AcMgWinformPalette.ResyncToTheme →
        /// Control.set_BackColor 抛 ArgumentException「控件不支持透明的背景色」，
        /// 导致「创建可停靠工作台失败，回退独立窗体」。
        /// 根因：AutoCAD 主题同步会给宿主控件设一个带透明度的背景色，而 Form 默认
        /// 未开启 ControlStyles.SupportsTransparentBackColor，WinForms 直接拒绝。
        /// 此处显式开启该样式并给一个不透明底色，主题同步即可正常完成。
        /// </summary>
        public void PrepareForPaletteHost()
        {
            // V3.39.1 · 真机 Win32 枚举取证（2026-12-10）：
            // 设计期 ClientSize=420x814 / AutoScaleDimensions=6x12 / AutoScaleMode=Font。
            // CAD PaletteSet 承载环境的有效字体与设计基线不一致，WinForms 在句柄创建时
            // 把窗体整体放大约 1.28 倍 → 实测 539x1048；而 PaletteSet 容器只有 394x804，
            // Dock=Fill 又受窗体自身被同步放大的 MinimumSize 约束，无法收缩。
            // 结果：右侧约 140px、底部约 244px 被容器裁掉——纵向比例尺、更多设置/采集选项、
            // 表格末列、状态栏全部不可见。这是多轮"布局修了又犯"的真正根因。
            // 停靠态尺寸由 PaletteSet 决定，这里必须关闭字体自动缩放并清空自身下限，
            // 让 Dock=Fill 真正按宿主客户区收缩；独立窗体仍保留 Font 自动缩放。
            this.AutoScaleMode = AutoScaleMode.None;
            this.MinimumSize = System.Drawing.Size.Empty;
            // V3.47.0 · 停靠态字体锁定 96 DPI 基准像素：控件坐标已固定，字体若仍用 Point
            // 会在 150% 缩放下被放大 1.5 倍撑破容器（标题裁切/按钮压盖/箭头错位/列头挤压）。
            // 必须在构造完成后（全部控件已建好）调用，独立窗体仍保留 AutoScaleMode.Font。
            AcadDialogHelper.LockFontsToBaselinePixels(this);
            this.SetStyle(ControlStyles.SupportsTransparentBackColor, true);
            this.BackColor = CadSectionTool.Core.UiDesignTokens.Surface;
        }

        /// <summary>
        /// V3.39.1 · 宿主尺寸变化时把窗体约束到宿主客户区并立即重排。
        /// 与 Dock=Fill 互为保险：即使宿主在句柄创建后才拿到最终尺寸，
        /// 也不会再出现"窗体比容器大、右侧/底部被裁"的假象。
        /// </summary>
        public void FitToHostClientSize(System.Drawing.Size hostClient)
        {
            if (IsDisposed) return;
            if (!CadSectionTool.Core.PaletteHostPolicy.NeedsHostFit(
                    hostClient.Width, hostClient.Height,
                    ClientSize.Width, ClientSize.Height,
                    MinimumSize.Width, MinimumSize.Height)) return;
            SuspendLayout();
            try
            {
                // 停靠态不保留任何自身下限；否则 Dock 会被 MinimumSize 撑住。
                MinimumSize = System.Drawing.Size.Empty;
                if (ClientSize != hostClient) ClientSize = hostClient;
                ApplyCompactLayout();
            }
            finally
            {
                ResumeLayout(true);
            }
        }

        #region 字段

        // A2 · _currentData 只是表格的显示缓存；流程真相在 SectionSession（按文档隔离），
        // 剖面实体在 SectionToolCommand 的按文档缓存。不再有游离的预览 / 出图布尔字段。
        private SectionData _currentData;
        // V3.41.3 · 上一次已生效的采集源索引；变化时必须清掉旧口径数据，禁止旧数据换标题出图。
        private int _lastSourceMode = -1;
        private bool _busy;
        private bool _captureSubscribed;
        private Label lblEngine;
        // V3.18.0 · 参数速调：标尺上下界与有效高程回显。
        private TextBox txtRulerMin;
        private TextBox txtRulerMax;
        private CheckBox chkRulerAuto;
        private Label lblEffectiveRange;
        // V3.20.0：下列标签由 InitializeComponent 内联局部变量提升为字段，
        // 以便 ApplyScaleContentLayout 在 Resize / Shown 时按实际宽度重新摆放。
        private Label lblScaleHint;
        private Label lblRulerMin;
        private Label lblRulerMax;
        private ToolStripStatusLabel stsSteps;

        private string _sessionKey = CadSectionTool.Core.SectionSession.NoDocumentKey;
        private StatusStrip stsStatus;
        private ToolStripStatusLabel stsLabel;
        private ToolStripStatusLabel stsHost;

        #endregion

        #region 构造函数

        public MainPaletteForm()
        {
            InitializeComponent();
            InitUI();
            LoadSettingsToUI();
            // V3.40.0 / S-02 · 构造后立即建立采集源基线，杜绝首次切换因 -1 基线不触发失效。
            _lastSourceMode = CadSectionTool.Core.CassEnumGuard.SourceModeToIndex(
                CadSectionTool.Core.CassEnumGuard.SourceModeForUi(
                    SettingsService.Instance.Current.SourceMode));
            // [FullUiProbe] 探针进程没有 AutoCAD 活动文档：会话键固定为空串，
            // 文档切换事件订阅跳过。其余构造步骤与控件定义逐字保持产品源码。
            _sessionKey = "";
            CadSectionTool.Core.SectionSession.SetSettingsVersion(
                _sessionKey, SettingsService.Instance.Version);
            Log("剖面工具已就绪，请先选择剖面线。");
            UpdateEngineStatus();
            RefreshStepState();
            AcadDialogHelper.EnableFontScaling(this);
            AcadDialogHelper.EnableEscapeToClose(this);
            AcadDialogHelper.ApplyUiTokens(this);
        }

        /// <summary>
        /// 获取当前活动文档
        /// </summary>
        private Document GetDoc()
        {
            // [FullUiProbe] 无 AutoCAD 进程时构造 DocumentCollection 会抛 NRE。
            // 返回 null，产品的 SessionKeyOf(null) 自行回退到 NoDocumentKey。
            return null;
        }

        /// <summary>
        /// A2 · 每次读取都校对当前文档键：即使某些 CAD 版本未触发 DocumentActivated，
        /// 也不会把 A 图的会话状态用到 B 图上。返回键只用于隔离，不写日志、不落盘。
        /// </summary>
        private string CurrentSessionKey()
        {
            string key = CadSectionTool.Commands.SectionToolCommand.SessionKeyOf(GetDoc());
            // 第1轮 S2：切图时不再 PurgeExcept。会话本就按文档 key 隔离，读写都走当前 key，
            // 不会把 A 图标记带到 B 图；purge 反而把"有缓存数据但暂未激活"的文档状态清成空，
            // 切回时数据与状态脱钩（表格有点、状态栏却提示先选线，Stale 失效可能交付旧图）。
            // 清理改到主面板的 DocumentToBeDestroyed（文档真正关闭）时进行。
            _sessionKey = key;
            CadSectionTool.Core.SectionSession.SetSettingsVersion(key, SettingsService.Instance.Version);
            return key;
        }

        private void OnDocumentActivated(object sender, DocumentCollectionEventArgs e)
        {
            if (IsDisposed) return;
            string key = CadSectionTool.Commands.SectionToolCommand.SessionKeyOf(GetDoc());
            _sessionKey = key;
            // V365 / C-P0-1 · 等待 PLINE 期间切走文档时立即退订原文档事件，防止跨文档误捕获。
            if (_captureDoc != null && e != null && !ReferenceEquals(_captureDoc, e.Document))
            {
                ReleaseCaptureSubscription();
                SetBusy(false);
                Log("已切换图纸，自动捕获等待已取消。");
            }
            // 第1轮 S2：同上，不 purge；保留该文档既有的 Previewed/Generated 流程事实。
            // 只回收无数据的空壳会话，避免条目随打开过的文档累积。
            CadSectionTool.Core.SectionSession.PruneEmptyExcept(key);
            CadSectionTool.Core.SectionSession.SetSettingsVersion(key, SettingsService.Instance.Version);
            AcadDialogHelper.SafeInvoke(this, () =>
            {
                _currentData = CadSectionTool.Commands.SectionToolCommand.GetCurrentSectionData(GetDoc());
                // 第1轮 S2：缓存按 Document 对象保留，切回时若会话标记缺失但有数据，按点数回填，
                // 恢复 HasData/PointCount；Generated/Previewed 不伪恢复，避免误报已出图状态。
                if (_currentData != null)
                    CadSectionTool.Core.SectionSession.RestoreDataIfMissing(key, _currentData.PointCount);
                RefreshDataGrid();
                Log("已切换图纸：会话状态按文档隔离。" +
                    CadSectionTool.Core.StepState.From(
                        CadSectionTool.Core.SectionSession.Snapshot(key), _busy).Hint);
            });
        }

        #endregion

        #region UI 初始化

        private void InitUI()
        {
            this.Text = "CAD剖面工具 V3.45.0（QP 定稿链 · 单一工作台）";
            this.TopMost = false;
            this.FormBorderStyle = FormBorderStyle.SizableToolWindow;
            this.ShowInTaskbar = false;
            // V3.18.0：删除此处 Size=(380,700) 与 Font 的二次设置。
            // 它把 InitializeComponent 里的 ClientSize=(460,822) 覆盖回 380 宽，
            // 六个 450 宽分组被压成 362，且 Font 变更再次触发 AutoScale 缩放，
            // 正是真机截图里按钮挤压、说明文字裁切、右侧空白的根因。
        }

        private void LoadSettingsToUI()
        {
            // V3.7.0：读入 UI 时不能把「加载旧值」当成「用户改了选择」触发写盘。
            _loadingUi = true;
            try
            {
                ProfileStyleSettings s = SettingsService.Instance.Current;
                // V3.20.5：旧配置可能被旧版「手输即取消勾选」逻辑写成 RulerRangeAuto=false。
                // 做一次性迁移，把被旧逻辑关掉的开关恢复为出厂默认勾选；迁移之后
                // 用户显式取消的选择正常保留，不再被强制打开。
                if (!s.RulerAutoMigrated)
                {
                    s.RulerAutoMigrated = true;
                    s.RulerRangeAuto = true;
                    SettingsService.Instance.Save();
                }
                RefreshScaleReadonly();
                txtRulerMin.Text = s.RulerMinElevationText ?? "";
                txtRulerMax.Text = s.RulerMaxElevationText ?? "";
                chkRulerAuto.Checked = s.RulerRangeAuto;
                UpdateRulerInputsEnabled();
                RefreshEffectiveRange();
                chkShowGrid.Checked = s.ShowGridLines;
                chkAnnotationPalette.Checked = s.AnnotationEnabled;
                if (numRulerTickY != null)
                {
                    numRulerTickY.Value = ClampRulerTickDecimal(s.RulerTickY, numRulerTickY);
                    numRulerTickX.Value = ClampRulerTickDecimal(s.RulerTickX, numRulerTickX);
                    numRulerTickDigits.Value = ClampRulerTickInt(s.RulerTickDigits, numRulerTickDigits);
                    chkAutoTick.Checked = s.AutoTickInterval;
                }
                cmbZeroMode.SelectedIndex =
                    CadSectionTool.Core.ZeroElevationChoice.ModeToIndex(s.ZeroElevationMode);
                UpdateZeroHint();
                SyncSourceModeFromSettings();
                UpdateSourceModeHint();
            }
            finally
            {
                _loadingUi = false;
            }
        }

        /// <summary>
        /// V3.16.0 · B7 双入口收敛：三个比例尺框改为只读回显，唯一写入口是设置窗「比例尺」页。
        /// 设置变更后（含设置窗确定、导入、重置）由 SettingsChanged 事件刷新，
        /// 不再出现主面板与设置窗各写一份、重启后互相覆盖的问题。
        /// </summary>
        private void RefreshScaleReadonly()
        {
            ProfileStyleSettings s = SettingsService.Instance.Current;
            if (s == null) return;
            txtMapScale.Text = s.MapScale.ToString();
            txtHScale.Text = s.HorizontalScale.ToString();
            txtVScale.Text = s.VerticalScale.ToString();
        }

        /// <summary>V3.18.0：三个比例框改为可直接编辑，回车或离开焦点即校验、写全局、落盘。</summary>
        private void CommitScale(TextBox box, string field, string label)
        {
            if (_loadingUi) return;
            int value;
            string error;
            if (!CadSectionTool.Core.QuickTuningPolicy.TryParseScale(box.Text, out value, out error))
            {
                Log(UiNoticeText.OperationFailed(label + "输入", error) + "，已恢复原值。");
                RefreshScaleReadonly();
                return;
            }
            ProfileStyleSettings s = SettingsService.Instance.Current;
            int old = field == "map" ? s.MapScale : (field == "h" ? s.HorizontalScale : s.VerticalScale);
            if (old == value)
            {
                box.Text = CadSectionTool.Core.QuickTuningPolicy.ScaleText(value);
                // U-5 · 即时保存回执：值未变也明确告知已确认，避免用户怀疑没落盘。
                ShowSaveToast("参数已保存");
                return;
            }
            if (field == "map") s.MapScale = value;
            else if (field == "h") s.HorizontalScale = value;
            else s.VerticalScale = value;
            SettingsService.Instance.Save();
            SettingsService.Instance.NotifySettingsUpdated();
            ShowSaveToast("参数已保存");
            Log(label + "已设为 1:" + value + "（重新出图生效）");
        }

        private void BindScaleBox(TextBox box, string field, string label)
        {
            box.ReadOnly = false;
            box.TabStop = true;
            box.Leave += (s, e) => CommitScale(box, field, label);
            box.KeyDown += (s, e) =>
            {
                if (e.KeyCode != Keys.Enter) return;
                e.SuppressKeyPress = true;
                CommitScale(box, field, label);
            };
        }

        /// <summary>V3.22.0：F1 标尺精度（图面刻度）提交——写全局、落盘、广播；加载/回读期间由 _loadingUi 拦截。</summary>
        private void CommitRulerTick()
        {
            if (_loadingUi) return;
            ProfileStyleSettings s = Services.SettingsService.Instance.Current;
            if (numRulerTickY != null) s.RulerTickY = (double)numRulerTickY.Value;
            if (numRulerTickX != null) s.RulerTickX = (double)numRulerTickX.Value;
            if (numRulerTickDigits != null) s.RulerTickDigits = (int)numRulerTickDigits.Value;
            if (chkAutoTick != null) s.AutoTickInterval = chkAutoTick.Checked;
            // V3.24.0 真机反馈「设置成间隔是 5 后标尺最高没有和实际进行变化」：
            // 标尺上下界是由当前 tickY 经 SuggestRulerBounds → RulerRange.Resolve 算出的，
            // 旧实现只在选线采集后带出一次；把间距从 50 改成 5 后，出图按 550~645 画刻度，
            // 两个输入框却仍停在旧间距建议的 500~650，界面值与图面实际标尺不同源。
            // 这里按新间距立即重算并刷新输入框，保证「界面所见 = 出图所得」。
            if (s.RulerRangeAuto && _currentData != null &&
                txtRulerMin != null && txtRulerMax != null)
                PrefillRulerRange(_currentData);
            Services.SettingsService.Instance.Save();
            Services.SettingsService.Instance.NotifySettingsUpdated();
            Log("标尺精度已更新，重新出图生效。");
        }

        private decimal ClampRulerTickDecimal(double v, NumericUpDown box)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) v = 10.0;
            decimal d = (decimal)v;
            if (d < box.Minimum) d = box.Minimum;
            if (d > box.Maximum) d = box.Maximum;
            return d;
        }

        private decimal ClampRulerTickInt(int v, NumericUpDown box)
        {
            decimal d = (decimal)v;
            if (d < box.Minimum) d = box.Minimum;
            if (d > box.Maximum) d = box.Maximum;
            return d;
        }

        /// <summary>
        /// 标尺上下界与自动开关：写设置、落盘、广播；非法输入只提示不落库外的值。
        /// V3.19.0：用户直接改两个输入框时自动切到手工模式，改动立刻对出图生效。
        /// </summary>
        private void CommitRulerRange(bool fromUserEdit)
        {
            if (_loadingUi || txtRulerMin == null || chkRulerAuto == null) return;
            ProfileStyleSettings s = SettingsService.Instance.Current;
            // V3.20.5 真机反馈「标尺最高最低值默认勾选、选线后自动带出」：
            // 删掉「用户手输标尺值就自动取消勾选」的旧逻辑——它让自动带出在改过一次
            // 数值之后永久失效。手输值仍即时生效，勾选状态只由用户显式点击复选框改变。
            s.RulerMinElevationText = txtRulerMin.Text.Trim();
            s.RulerMaxElevationText = txtRulerMax.Text.Trim();
            s.RulerRangeAuto = chkRulerAuto.Checked;
            CadSectionTool.Core.RulerOverride ov =
                CadSectionTool.Core.QuickTuningPolicy.ParseRuler(
                    s.RulerMinElevationText, s.RulerMaxElevationText, s.RulerRangeAuto);
            if (ov.Error.Length > 0) Log("标尺范围：" + ov.Error + "（暂按自动范围出图）");
            else if (ov.Enabled)
                Log("标尺范围已设为 " + ov.Min.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + " ~ " +
                    ov.Max.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + " m（重新出图生效）");
            else Log("标尺范围：自动按有效高程计算");
            UpdateRulerInputsEnabled();
            SettingsService.Instance.Save();
            SettingsService.Instance.NotifySettingsUpdated();
        }

        private void UpdateRulerInputsEnabled()
        {
            // V3.19.0：两个框始终可编辑。自动带出的范围只是建议值，
            // 用户看到后可直接改，不必先取消勾选。
            if (txtRulerMin != null) txtRulerMin.Enabled = true;
            if (txtRulerMax != null) txtRulerMax.Enabled = true;
        }

        /// <summary>只读回显：本次采集的有效高程最高/最低，排除无高程值的 0 值点。</summary>
        private void RefreshEffectiveRange()
        {
            if (lblEffectiveRange == null) return;
            CadSectionTool.Core.ElevationRangeResult range =
                new CadSectionTool.Core.ElevationRangeResult();
            SectionData data = _currentData;
            if (data != null && data.Points != null && data.Points.Count > 0)
            {
                double[] es = new double[data.Points.Count];
                bool[] has = new bool[data.Points.Count];
                for (int i = 0; i < data.Points.Count; i++)
                {
                    SectionPoint p = data.Points[i];
                    es[i] = p == null ? 0.0 : p.Elevation;
                    has[i] = p != null && p.HasElevationValue;
                }
                range = CadSectionTool.Core.QuickTuningPolicy.EffectiveRange(es, has);
            }
            lblEffectiveRange.Text = CadSectionTool.Core.QuickTuningPolicy.RangeText(
                range.Min, range.Max, range.Valid, 1);
        }

        /// <summary>
        /// V3.19.0：每次选线采集完成后，把「本次坡面实际使用的标尺范围」带出到
        /// 标尺最低 / 最高两个输入框，用户觉得不合适可直接改。
        /// 规则与定稿链 RulerRange.Resolve 同源；手工模式（取消自动）不覆盖用户值。
        /// </summary>
        private void PrefillRulerRange(SectionData data)
        {
            if (txtRulerMin == null || txtRulerMax == null) return;
            ProfileStyleSettings s = SettingsService.Instance.Current;
            if (!s.RulerRangeAuto) return;
            double[] es = EffectiveElevations(data);
            double[] bounds = CadSectionTool.Core.QuickTuningPolicy.SuggestRulerBounds(
                es, CadSectionTool.Core.RulerTickPolicy.NormalizeTick(s.RulerTickY), s.AutoTickInterval);
            string lo = "", hi = "";
            if (bounds.Length == 2)
            {
                lo = CadSectionTool.Core.QuickTuningPolicy.RulerBoundText(bounds[0]);
                hi = CadSectionTool.Core.QuickTuningPolicy.RulerBoundText(bounds[1]);
            }
            else if (es.Length > 0)
            {
                // V3.20.0：自动区间计算失败（如数据过窄）时，退回有效高程 min/max，
                // 保证选线后标尺框始终带出可读数值，不再静默留空。
                double mn = es[0], mx = es[0];
                for (int i = 1; i < es.Length; i++)
                {
                    if (es[i] < mn) mn = es[i];
                    if (es[i] > mx) mx = es[i];
                }
                if (mx > mn)
                {
                    lo = CadSectionTool.Core.QuickTuningPolicy.RulerBoundText(Math.Floor(mn));
                    hi = CadSectionTool.Core.QuickTuningPolicy.RulerBoundText(Math.Ceiling(mx));
                }
            }
            txtRulerMin.Text = lo;
            txtRulerMax.Text = hi;
            s.RulerMinElevationText = lo;
            s.RulerMaxElevationText = hi;
            SettingsService.Instance.Save();
            SettingsService.Instance.NotifySettingsUpdated();
            if (bounds.Length == 2)
                Log("标尺范围已按本次数据带出：" + lo + " ~ " + hi + " m（重新出图生效）");
        }

        /// <summary>按出图口径取出有效高程序列：排除无高程值点与 0 值占位点。</summary>
        private static double[] EffectiveElevations(SectionData data)
        {
            if (data == null || data.Points == null || data.Points.Count == 0)
                return new double[0];
            System.Collections.Generic.List<double> list =
                new System.Collections.Generic.List<double>();
            for (int i = 0; i < data.Points.Count; i++)
            {
                SectionPoint p = data.Points[i];
                if (p == null || !p.HasElevationValue) continue;
                if (CadSectionTool.Core.ZeroElevationProfile.IsZeroValue(
                        p.Elevation, p.HasElevationValue)) continue;
                if (double.IsNaN(p.Elevation) || double.IsInfinity(p.Elevation)) continue;
                list.Add(p.Elevation);
            }
            return list.ToArray();
        }

        /// <summary>分组宽度变化时按实际表格宽度重算 7 列，避免末列被裁。</summary>
        private void ApplyGridColumnWidths()
        {
            if (dataGridView == null || dataGridView.Columns.Count != 7) return;
            int w = dataGridView.Width < 200 ? 200 : dataGridView.Width;
            int[] widths = CadSectionTool.Core.PaletteHostPolicy.ColumnWidths(w);
            for (int i = 0; i < widths.Length && i < dataGridView.Columns.Count; i++)
                dataGridView.Columns[i].Width = widths[i];
        }

        /// <summary>下拉框下方的说明随选择变化，明确写出该模式会不会产生 pmN。</summary>
        private void UpdateZeroHint()
        {
            int mode = CadSectionTool.Core.ZeroElevationChoice.IndexToMode(cmbZeroMode.SelectedIndex);
            // V3.16.2：主面板「关键点」勾选已按用户反馈删除，在此指路，
            // 同时明示两者不是一回事：这里只决定 0 值点的分类去向。
            // V3.28.2-p2 真机实测：V3.28.1 把说明挪到下拉右侧后只有 221px，
            // 完整文案约 421px，面板上只显示半句。窄区放主结论，完整口径移到悬停提示。
            bool producesPm = CadSectionTool.Core.ZeroElevationChoice.ProducesPmLabel(mode);
            lblZeroHint.Text = producesPm
                ? "0 值点写 pmN；关键点见更多设置"
                : "只定 0 值点；关键点见更多设置";
            if (_zeroHintTip != null)
                _zeroHintTip.SetToolTip(lblZeroHint, producesPm
                    ? "0 值点写 pmN；关键点标注开关在「更多设置→显示样式」"
                    : "只决定 0 值点去向；关键点标注开关在「更多设置→显示样式」");
        }

        /// <summary>用户选择 0 高程去向：立刻写回设置并落盘，下一次采集即生效。</summary>
        private void cmbZeroMode_SelectedIndexChanged(object sender, EventArgs e)
        {
            UpdateZeroHint();
            if (_loadingUi || cmbZeroMode.SelectedIndex < 0) return;
            int mode = CadSectionTool.Core.ZeroElevationChoice.IndexToMode(cmbZeroMode.SelectedIndex);
            SettingsService.Instance.Current.ZeroElevationMode = mode;
            SettingsService.Instance.NotifySettingsUpdated();
            SettingsService.Instance.Save();
            ShowSaveToast(UiNoticeText.ParamSaved);
        }

        /// <summary>打开采集选项对话框：图层、钻孔、0 高程模式与 QP 命令行共用一份设置。</summary>
        private void btnCollectOptions_Click(object sender, EventArgs e)
        {
            try
            {
                CollectionOptionsForm dlg = new CollectionOptionsForm();
                AcadDialogHelper.ShowModeless(dlg, () =>
                {
                    if (dlg.DialogResult == DialogResult.OK)
                    {
                        LoadSettingsToUI();
                        Log(UiNoticeText.CollectSaved);
                    }
                    dlg.Dispose();
                });
            }
            catch (Exception ex)
            {
                Log(UiNoticeText.OperationFailed("采集选项", ex.Message));
                CadSectionTool.Utils.Logger.Error("主面板采集选项异常", ex);
            }
        }

        #endregion

        #region 操作方法

        /// <summary>
        /// 选择剖面线并采集数据：统一走 QP 定稿链（与 QP 命令共用同一引擎）。
        /// UI 只负责选顶点、回显状态与确认，不再直接开事务扫描等高线。
        /// </summary>
        private void btnSelectProfile_Click(object sender, EventArgs e)
        {
            Document doc = GetDoc();
            if (!CadSectionTool.Utils.QpEngineRules.CanStart(_busy, doc != null))
            {
                Log(_busy ? UiNoticeText.Busy : UiNoticeText.NoDocument);
                return;
            }

            SetBusy(true);
            try
            {
                Log("开始选择剖面线流程（QP 定稿链）...");
                // N0 · 每次流程开始清空上一张图的分段数据，避免汇总串图。
                CadSectionTool.Utils.Logger.ResetPhases();

                PromptEntityOptions peo = new PromptEntityOptions(UiNoticeText.SelectProfileLinePrompt);
                peo.SetRejectMessage("只能选择直线、折线或曲线！");
                peo.AddAllowedClass(typeof(Line), true);
                peo.AddAllowedClass(typeof(Polyline), true);
                peo.AddAllowedClass(typeof(Polyline2d), true);
                peo.AddAllowedClass(typeof(Polyline3d), true);
                peo.AddAllowedClass(typeof(Arc), true);
                peo.AddAllowedClass(typeof(Circle), true);
                peo.AddAllowedClass(typeof(Ellipse), true);
                peo.AddAllowedClass(typeof(Spline), true);

                PromptEntityResult per = AcadDialogHelper.RunEditorPrompt(this,
                    () => doc.Editor.GetEntity(peo));
                if (per.Status != PromptStatus.OK)
                {
                    Log(UiNoticeText.Cancelled);
                    return;
                }

                Log("正在读取剖面线顶点...");
                List<Point3d> vertices = ExtractProfileVertices(doc, per.ObjectId);

                // V3.12.0：原 QP 命令按拾取点靠近哪一端自动反转剖面线方向，
                // 收敛到面板时一并搬过来，避免「拾取端不同、里程方向不同」的隐性差异。
                if (vertices.Count >= 2)
                {
                    Point3d pick = per.PickedPoint;
                    if (pick.DistanceTo(vertices[0]) > pick.DistanceTo(vertices[vertices.Count - 1]))
                    {
                        vertices.Reverse();
                        Log("按拾取位置自动调整剖面方向。");
                    }
                }

                if (vertices.Count < 2)
                {
                    Log(UiNoticeText.InsufficientVertices);
                    return;
                }

                // V363 · 方案 A：无论是否发生反转，都把已确定的起点/终点、方位角与左右侧口径回显到日志。
                // 方位角与 ApparentDip 同源，起终点已由上面的拾取端定向决定，便于事后与 QPEXPORT 对账。
                Point3d startPt = vertices[0];
                Point3d endPt = vertices[vertices.Count - 1];
                double startAz = CadSectionTool.Core.ApparentDip.AzimuthFromPoints(
                    startPt.X, startPt.Y, endPt.X, endPt.Y);
                Log(UiNoticeText.ProfileDirectionChosen(
                    startPt.X, startPt.Y, endPt.X, endPt.Y, startAz));

                SectionData lineInfo = new SectionData(vertices);
                Log($"剖面线已读取：{vertices.Count} 个顶点，长度={lineInfo.TotalLength:F2}");

                // V3.7.0：采集前把当前 0 高程去向回显到日志，避免「面板选了却不知道有没有生效」。
                ProfileStyleSettings curSettings = SettingsService.Instance.Current;
                Log(CadSectionTool.Core.ZeroElevationChoice.LoggingText(curSettings.ZeroElevationMode) +
                    "；采集方式=" + (curSettings.ByLayer ? "按图层分别采集" : "一次选全部交点") +
                    "，钻孔=" + (curSettings.BoreholeEnabled ? "采集" : "不采集"));
                Log(DescribeSourceMode(curSettings));

                string collectMsg;
                CadSectionTool.Utils.Logger.StartPhase("交点采集");
                SectionData sectionData = CadSectionTool.Commands.QpProfileEngine.Collect(
                    doc, vertices, per.ObjectId,
                    CadSectionTool.Utils.QpProfileOptions.FromSettings(CadSectionTool.Services.SettingsService.Instance.Current), out collectMsg);
                CadSectionTool.Utils.Logger.StopPhase("交点采集");
                if (sectionData == null)
                {
                    Log(collectMsg);
                    return;
                }

                string countMsg = CadSectionTool.Utils.QpEngineRules.ValidatePointCount(sectionData.PointCount);
                if (countMsg != "")
                {
                    Log(countMsg);
                    return;
                }

                CadSectionTool.Commands.SectionToolCommand.SaveCurrentSectionData(doc, sectionData);
                SetCurrentData(sectionData);
                Log(UiNoticeText.GeologyCleared());
                string elevLog = BuildElevationLog(sectionData, curSettings.ZeroElevationMode);
                Log(DescribeSourceMode(curSettings) + "，" + collectMsg + " " + elevLog);

                // A3 · 采集完成不再弹模态确认打断流程；下一步只由步骤链在状态栏给出。
            }
            catch (Exception ex)
            {
                Log(UiNoticeText.OperationFailed("选线采集", ex.Message));
                CadSectionTool.Utils.Logger.Error("面板选线采集异常", ex);
            }
            finally
            {
                SetBusy(false);
            }
        }

        /// <summary>
        /// V3.12.0：原 QPM 命令「命令行逐点拾取折线」的面板内实现。
        /// 与【选择剖面线】共用同一条 QpProfileEngine.Collect 定稿链、同一份设置、
        /// 同一份数据缓存和同一个成图入口，杜绝命令行另起一套流程。
        /// </summary>
        private void btnPickPolyline_Click(object sender, EventArgs e)
        {
            Document doc = GetDoc();
            if (!CadSectionTool.Utils.QpEngineRules.CanStart(_busy, doc != null))
            {
                Log(_busy ? UiNoticeText.Busy : UiNoticeText.NoDocument);
                return;
            }

            SetBusy(true);
            try
            {
                List<Point3d> vertices = new List<Point3d>();
                Log("请在 CAD 中逐点拾取折线（回车结束 / ESC 取消）...");
                // N0 · 逐点折线是独立流程，同样清空分段数据。
                CadSectionTool.Utils.Logger.ResetPhases();

                PromptPointOptions ppoStart = new PromptPointOptions("\n请指定剖面线起点：");
                PromptPointResult pprStart = AcadDialogHelper.RunEditorPrompt(this,
                    () => doc.Editor.GetPoint(ppoStart));
                if (pprStart.Status != PromptStatus.OK)
                {
                    Log(UiNoticeText.Cancelled);
                    return;
                }
                vertices.Add(pprStart.Value);

                while (true)
                {
                    Point3d basePoint = vertices[vertices.Count - 1];
                    PromptPointOptions ppoNext = new PromptPointOptions(
                        "\n指定下一点（回车完成 / ESC 取消） <第" + (vertices.Count + 1) + "点>：");
                    ppoNext.AllowNone = true;
                    ppoNext.UseBasePoint = true;
                    ppoNext.BasePoint = basePoint;
                    PromptPointResult pprNext = AcadDialogHelper.RunEditorPrompt(this,
                        () => doc.Editor.GetPoint(ppoNext));
                    if (pprNext.Status == PromptStatus.None ||
                        pprNext.Status == PromptStatus.Cancel ||
                        pprNext.Status != PromptStatus.OK)
                    {
                        break;
                    }
                    vertices.Add(pprNext.Value);
                }

                if (vertices.Count < 2)
                {
                    Log(UiNoticeText.NeedTwoPoints);
                    return;
                }

                SectionData lineInfo = new SectionData(vertices);
                Log("折线剖面已定义：" + vertices.Count + " 个顶点，长度=" +
                    lineInfo.TotalLength.ToString("F2", System.Globalization.CultureInfo.InvariantCulture));

                string collectMsg;
                CadSectionTool.Utils.Logger.StartPhase("交点采集");
                SectionData sectionData = CadSectionTool.Commands.QpProfileEngine.Collect(
                    doc, vertices, ObjectId.Null,
                    CadSectionTool.Utils.QpProfileOptions.FromSettings(
                        CadSectionTool.Services.SettingsService.Instance.Current), out collectMsg);
                CadSectionTool.Utils.Logger.StopPhase("交点采集");
                if (sectionData == null)
                {
                    Log(collectMsg);
                    return;
                }

                string countMsg = CadSectionTool.Utils.QpEngineRules.ValidatePointCount(sectionData.PointCount);
                if (countMsg != "")
                {
                    Log(countMsg);
                    return;
                }

                CadSectionTool.Commands.SectionToolCommand.SaveCurrentSectionData(doc, sectionData);
                SetCurrentData(sectionData);
                Log(UiNoticeText.GeologyCleared());
                Log(DescribeSourceMode(SettingsService.Instance.Current) + "，" + collectMsg + " " +
                    BuildElevationLog(sectionData,
                    SettingsService.Instance.Current.ZeroElevationMode));

                // A3 · 逐点折线与选线共用同一条步骤引导，仅显示在状态栏。
            }
            catch (Exception ex)
            {
                Log(UiNoticeText.OperationFailed("逐点拾取", ex.Message));
                CadSectionTool.Utils.Logger.Error("面板逐点拾取异常", ex);
            }
            finally
            {
                SetBusy(false);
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
                    Log(UiNoticeText.NoDocument);
                    return;
                }

                SectionData data = GetCurrentDataFromDoc(doc);
                if (data == null || data.PointCount == 0)
                {
                    Log(UiNoticeText.NoIntersection("编辑数据"));
                    return;
                }

                Log("打开数据编辑窗口...");

                // V3.40.0 / S-01 · 打开时捕获归属声明（稳定 docId + 数据版本）。
                // 确认时按 claim 落账，绝不把"当前活动文档"当提交目标：
                // 切到 B 后 A 确认 → 写 A、不刷新 B；A 已关闭/版本已变 → 拒绝并保留草稿。
                CadSectionTool.Core.DocClaim claim =
                    CadSectionTool.Commands.SectionToolCommand.NewClaim(doc);
                // 非模态工作窗口：编辑窗打开期间 CAD 绘图区保持可操作。
                ProfileDataEditorForm form = new ProfileDataEditorForm(data);
                AcadDialogHelper.ShowModelessSingleton(form, () =>
                {
                    if (form.DialogResult == DialogResult.OK && form.Confirmed)
                    {
                        var decision = CadSectionTool.Commands.SectionToolCommand
                            .CommitForDoc(claim, form.ResultData);
                        if (!decision.AllowCommit)
                        {
                            Log(UiNoticeText.ClaimRejected("编辑数据"));
                            form.Dispose();
                            return;
                        }
                        // 仅当活动文档就是 claim 文档时才刷新面板，杜绝切图后污染 B 的显示。
                        if (decision.RefreshActivePanel)
                        {
                            _currentData = form.ResultData;
                            RefreshEffectiveRange();
                            PrefillRulerRange(form.ResultData);
                            RefreshDataGrid();
                        }
                        Log($"数据已更新，当前 {form.ResultData.PointCount} 个交点。");
                        // V3.7.1：编辑器 → 主面板的编辑回执。表格已由 SetCurrentData 刷新，
                        // 这里补上同一口径的分类统计与语义重算点数，形成双向闭环。
                        Log(CadSectionTool.Core.PointClassSummary.Describe(BuildFacets(form.ResultData)));
                        Log(CadSectionTool.Core.PointSemanticReevaluation.ChangeText(
                            form.ReevaluatedPointCount));
                    }
                    else
                    {
                        Log(UiNoticeText.Cancelled);
                    }
                    form.Dispose();
                });
            }
            catch (Exception ex)
            {
                Log(UiNoticeText.OperationFailed("打开编辑窗口", ex.Message));
            }
        }

        /// <summary>
        /// 生成剖面图：与 QPGEN 共用同一份数据、同一套 QP 成图器。
        /// </summary>
        private void btnGenerate_Click(object sender, EventArgs e)
        {
            Document doc = GetDoc();
            if (!CadSectionTool.Utils.QpEngineRules.CanStart(_busy, doc != null))
            {
                Log(_busy ? UiNoticeText.Busy : UiNoticeText.NoDocument);
                return;
            }

            SetBusy(true);
            try
            {
                SectionData data = GetCurrentDataFromDoc(doc);
                if (data == null || data.PointCount < 2)
                {
                    Log(UiNoticeText.NoIntersection("生成剖面"));
                    return;
                }
                Log("准备生成剖面图（QP 定稿链）...");
                GenerateFromPanel(doc);
            }
            catch (Exception ex)
            {
                Log(UiNoticeText.OperationFailed("生成剖面", ex.Message));
                CadSectionTool.Utils.Logger.Error("面板生成剖面异常", ex);
            }
            finally
            {
                SetBusy(false);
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
                    Log(UiNoticeText.NoIntersection("导出"));
                    return;
                }

                using (SaveFileDialog dlg = new SaveFileDialog())
                {
                    dlg.Filter = "文本文件 (*.txt)|*.txt|CSV文件 (*.csv)|*.csv";
                    dlg.Title = "导出剖面数据";
                    dlg.FileName = "剖面数据.txt";

                    // SaveFileDialog 是系统通用对话框（CommonDialog），不是自定义 Form，
                    // 必须保留原生 ShowDialog；AutoCAD 的 ShowModalDialog 只接受 Form。
                    if (AcadDialogHelper.ShowSystemDialog(dlg, this) == DialogResult.OK)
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
                            Log(UiNoticeText.ExportFailedFor("请检查文件是否被占用或权限。"));
                    }
                }
            }
            catch (Exception ex)
            {
                Log(UiNoticeText.OperationFailed("导出数据", ex.Message));
            }
        }

        /// <summary>
        /// V3.7.1：把 SectionData 投影成 PointClassSummary 的无依赖结构，
        /// 「统计」按钮与「编辑数据」回执共用同一口径。
        /// pm 标识取 PointLabel（成图器 VbaProfileGenerator 写 pm 文字用的字段），
        /// 不再误取 Annotation 注释列，避免 pm 标注数少算。
        /// </summary>
        private static System.Collections.Generic.List<CadSectionTool.Core.PointClassSummary.Facet>
            BuildFacets(SectionData data)
        {
            var facets = new System.Collections.Generic.List<CadSectionTool.Core.PointClassSummary.Facet>();
            if (data == null || data.Points == null) return facets;
            foreach (SectionPoint p in data.Points)
            {
                facets.Add(new CadSectionTool.Core.PointClassSummary.Facet
                {
                    PointClass = (int)p.PointClass,
                    HasElevationValue = p.HasElevationValue,
                    LabelSource = p.LabelSource ?? "",
                    PointLabel = p.PointLabel ?? ""
                });
            }
            return facets;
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
                    Log(UiNoticeText.NoIntersection("统计"));
                    return;
                }

                string report = DataExportService.GenerateStatisticsReport(data.Points);
                Log(report);
                // V3.7.0：统计里补上点分类与 0 值高程口径，和 QPEXPORT 的三列取证一致。
                // V3.7.1：与编辑回执共用 BuildFacets，两处口径不会再漂移。
                Log(CadSectionTool.Core.PointClassSummary.Describe(BuildFacets(data)));
                Log("当前 " + CadSectionTool.Core.ZeroElevationChoice.LoggingText(
                    SettingsService.Instance.Current.ZeroElevationMode));
            }
            catch (Exception ex)
            {
                Log(UiNoticeText.OperationFailed("统计", ex.Message));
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
                SettingsForm dlg = new SettingsForm(doc);
                // V3.41.1 · 从主面板进入设置窗时直接落在「CASS 采集源与取点」页，
                // 让采集模式与间距/裁决参数在同一处可见，不再让用户逐页找。
                dlg.SelectCollectionSourceTab();
                AcadDialogHelper.ShowModelessSingleton(dlg, () =>
                {
                    if (dlg.DialogResult == DialogResult.OK)
                    {
                        LoadSettingsToUI();
                        Log(UiNoticeText.SettingsSaved);
                    }
                    dlg.Dispose();
                });
            }
            catch (Exception ex)
            {
                Log(UiNoticeText.OperationFailed("打开设置", ex.Message));
            }
        }

        /// <summary>
        /// 重置
        /// </summary>
        private void btnReset_Click(object sender, EventArgs e)
        {
            if (AcadDialogHelper.Confirm(UiNoticeText.ResetDataConfirm) == DialogResult.Yes)
            {
                ClearCurrentDataCore();
                Log("已重置当前剖面数据。");
            }
        }

        /// <summary>
        /// 同时清掉面板表格、按文档实体缓存、会话流程状态与地质录入；
        /// 「重置数据」与「采集源切换」共用，避免任何入口只清表层留下旧数据。
        /// </summary>
        private void ClearCurrentDataCore()
        {
            // A2 · 重置必须同时清掉按文档缓存与会话状态；旧实现只清面板字段，
            // GetCurrentDataFromDoc 依旧能从静态缓存把旧数据取回来。
            CadSectionTool.Commands.SectionToolCommand.ClearCurrentSectionData(GetDoc());
            // V3.32.0 · 同步清空地质录入，避免再次选线后旧钻孔残留。
            GeologyStore.Clear();
            _currentData = null;
            dataGridView.Rows.Clear();
            lblPointCount.Text = "共 0 个点";
            UpdateEmptyHint();
            if (_previewWindow != null && !_previewWindow.IsDisposed)
            {
                try { _previewWindow.Close(); }
                catch (Exception ex) { CadSectionTool.Utils.Logger.Debug("关闭预览窗失败：" + ex.Message); }
            }
            _previewWindow = null;
            UpdateEngineStatus();
            RefreshStepState();
        }

        /// <summary>
        /// 帮助
        /// </summary>
        private void btnHelp_Click(object sender, EventArgs e)
        {
            // B2 · 帮助按角色分组，清单来自纯函数目录，不再与命令注册各写一份。
            Log(CadSectionTool.Core.CommandCatalog.HelpText());
            // P0-2 · 日志只做速查；真正打开随包 HTML 手册并定位到主面板主题。
            CadSectionTool.Utils.HelpLauncher.Open(CadSectionTool.Core.HelpTopics.FallbackTopic);
        }

        /// <summary>
        /// P0-2 · F1 上下文帮助：主工作台内随时可按，按当前焦点控件定位主题；
        /// 不抢占 CAD 命令行的 F1（仅在本窗体有键盘焦点时生效）。
        /// </summary>
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.F1)
            {
                string topic = CadSectionTool.Core.HelpTopics.TopicForControl(ActiveControl == null ? "" : ActiveControl.Name);
                Log("F1 帮助：" + topic);
                CadSectionTool.Utils.HelpLauncher.Open(topic);
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        #endregion

        #region 辅助方法

        /// <summary>
        /// N1 · 采集完成日志统一走「有效高程」口径。折线与标尺在 V3.12 起已排除
        /// 0 值 / 无值 / 非有限高程点，此处复用同一判定，避免日志仍打印 0.00。
        /// </summary>
        private static string BuildElevationLog(SectionData data, int zeroMode)
        {
            if (data == null || data.Points == null)
                return CadSectionTool.Core.ElevationRangeForLog.FormatDetail(null, zeroMode);
            double[] elevations = new double[data.Points.Count];
            bool[] hasValues = new bool[data.Points.Count];
            for (int i = 0; i < data.Points.Count; i++)
            {
                elevations[i] = data.Points[i].Elevation;
                hasValues[i] = data.Points[i].HasElevationValue;
            }
            CadSectionTool.Core.ElevationRangeForLog.Result r =
                CadSectionTool.Core.ElevationRangeForLog.Build(elevations, hasValues);
            return CadSectionTool.Core.ElevationRangeForLog.FormatDetail(r, zeroMode);
        }

        /// <summary>
        /// 剖面线顶点提取的唯一实现。V3.12.0 收敛到面板后统一委托 SampleCurve，
        /// 消除了曲线里程口径分叉；V3.13.0 进一步按实体类型分流：直线 / 无弧段多段线
        /// 用原生顶点，只有真曲线才按弧长采样，避免把一条直线重采样成几百段。
        /// </summary>
        private List<Point3d> ExtractProfileVertices(Document doc, ObjectId id)
        {
            // N0 · 分段计时：顶点提取是三段中的第一段，覆盖选线 / 逐点折线 / 自动捕获三个入口。
            CadSectionTool.Utils.Logger.StartPhase("顶点提取");
            List<Point3d> vertices = new List<Point3d>();
            using (Transaction tr = doc.Database.TransactionManager.StartTransaction())
            {
                Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent is Curve curve)
                {
                    // V3.13.0：只有真曲线才按弧长采样。V3.12 把 Line / 普通 Polyline
                    // 也一律交给 SampleCurve（步长 0.25 图面单位），一条 226.85 的直线
                    // 被拆成 909 段，后续每条候选曲线都要与这 909 段求交 —— 真机卡顿主因。
                    // 直线 / 无弧段多段线直接用原生顶点，几何与里程完全等价，段数下降两个数量级。
                    vertices = NeedsArcLengthSampling(ent)
                        ? CadSectionTool.Core.ProfileLineManager.SampleCurve(curve)
                        : ReadPlainVertices(tr, ent);
                }
                tr.Commit();
            }
            CadSectionTool.Utils.Logger.StopPhase("顶点提取");
            return vertices;
        }

        /// <summary>判断该实体是否真的需要按弧长重采样；普通直线段折线不需要。</summary>
        private static bool NeedsArcLengthSampling(Entity ent)
        {
            if (ent is Line) return false;
            if (ent is Polyline3d) return false;
            if (ent is Polyline pl)
            {
                for (int i = 0; i < pl.NumberOfVertices; i++)
                {
                    if (Math.Abs(pl.GetBulgeAt(i)) > 1e-9) return true;
                }
                return false;
            }
            // Arc / Circle / Ellipse / Spline / Polyline2d 仍走弧长采样，保持 V3.8 里程口径。
            return ent is Curve;
        }

        /// <summary>读取直线 / 轻多段线 / 3D 多段线的原生顶点，不做任何重采样。</summary>
        private static List<Point3d> ReadPlainVertices(Transaction tr, Entity ent)
        {
            List<Point3d> pts = new List<Point3d>();
            if (ent is Line line)
            {
                pts.Add(line.StartPoint);
                pts.Add(line.EndPoint);
            }
            else if (ent is Polyline pl)
            {
                for (int i = 0; i < pl.NumberOfVertices; i++)
                    pts.Add(pl.GetPoint3dAt(i));
            }
            else if (ent is Polyline3d pl3d)
            {
                foreach (ObjectId vid in pl3d)
                {
                    PolylineVertex3d v = tr.GetObject(vid, OpenMode.ForRead) as PolylineVertex3d;
                    if (v != null) pts.Add(v.Position);
                }
            }
            return pts;
        }

        /// <summary>按钮防重入：忙时禁用全部会触发采集/成图的入口，finally 必复位。</summary>
        private void SetBusy(bool busy)
        {
            _busy = busy;
            // A3 · 按钮可用性只由 StepState.From 一处给出，SetBusy 不再自己写一串 Enabled，
            // 避免两个来源互相覆盖（旧实现漏掉了导出 / 统计在忙时仍可点）。
            CadSectionTool.Core.SectionSession.SetBusy(CurrentSessionKey(), busy);
            lblEngine.Text = busy ? "QP 定稿链 | 正在处理…" : BuildStatusText();
            // V368 / U-S1 · 忙态统一锁定参数区与采集选项入口，避免"改了参数却没生效"。
            SetParameterControlsLocked(busy);
            RefreshStepState();
        }

        private void SetParameterControlsLocked(bool locked)
        {
            Control[] inputs =
            {
                txtMapScale, txtHScale, txtVScale, cmbZeroMode, cmbSourceMode, btnCollectOptions
            };
            for (int i = 0; i < inputs.Length; i++)
            {
                Control c = inputs[i];
                if (c != null && !c.IsDisposed) c.Enabled = !locked;
            }
        }

        private string BuildStatusText()
        {
            SectionData d = _currentData;
            bool hasData = d != null && d.PointCount > 0;
            // V3.18.0：工具分组只有 250px，长状态串必然被裁；高程范围已由
            // 参数速调的「有效高程(排除0值)」回显承担，这里只留链名与点数。
            return "QP 定稿链 | " + (hasData ? d.PointCount.ToString() + " 点" : "0 点");
        }

        private void UpdateEngineStatus()
        {
            AcadDialogHelper.SafeInvoke(this, () => { lblEngine.Text = BuildStatusText(); });
        }

        /// <summary>B3 · 把 SectionData 投影成无 CAD 依赖的数组，交给轻量体检纯函数。</summary>
        private static CadSectionTool.Core.LightPreflightResult RunLightPreflight(SectionData data)
        {
            if (data == null || data.Points == null)
                return CadSectionTool.Core.LightPreflight.Run(null, null, null);
            int n = data.Points.Count;
            double[] dist = new double[n];
            double[] elev = new double[n];
            bool[] has = new bool[n];
            for (int i = 0; i < n; i++)
            {
                dist[i] = data.Points[i].Distance;
                elev[i] = data.Points[i].Elevation;
                has[i] = data.Points[i].HasElevationValue;
            }
            return CadSectionTool.Core.LightPreflight.Run(dist, elev, has);
        }

        /// <summary>面板成图：默认手动指定插入点，勾选自动落点后才取视图中心。</summary>
        private void GenerateFromPanel(Document doc)
        {
            // B3 · 每次出图前跑一次轻量体检（纯函数、不碰 CAD、不写文件）。
            // 正常数据 Findings 为空 → 只写一行日志，零新增交互；仅阻断级问题才请求确认。
            SectionData preflightData = GetCurrentDataFromDoc(doc);
            CadSectionTool.Core.LightPreflightResult pre = RunLightPreflight(preflightData);
            Log(pre.Summary);
            if (pre.NeedsConfirm)
            {
                if (AcadDialogHelper.Confirm(
                        CadSectionTool.Core.LightPreflight.Format(pre)) != DialogResult.Yes)
                {
                    Log(UiNoticeText.CancelledByLightPreflight);
                    return;
                }
                Log("用户确认仍按当前数据出图。");
            }

            // R2 · 默认手动指定插入点；只有设置项勾选自动落点才取视图中心。
            int insertMode = CadSectionTool.Services.SettingsService.Instance.Current.InsertPointMode;
            Point3d insertPt;
            if (CadSectionTool.Core.InsertionPointPolicy.ShouldPrompt(insertMode))
            {
                Log("请在 CAD 中指定剖面图插入位置...");
                PromptPointOptions ppo = new PromptPointOptions("\n请指定剖面图插入位置（左下角点）:");
                ppo.AllowNone = false;
                PromptPointResult ppr = AcadDialogHelper.RunEditorPrompt(this,
                    () => doc.Editor.GetPoint(ppo));
                if (ppr.Status != PromptStatus.OK)
                {
                    Log(UiNoticeText.Cancelled);
                    return;
                }
                insertPt = ppr.Value;
            }
            else
            {
                // V3.51.0 · CenterPoint 是 DCS，加回 Target 还原真实视图中心 WCS。
                ViewTableRecord autoView = doc.Editor.GetCurrentView();
                double wcsX, wcsY;
                PlanViewDcs.ToWcs(autoView.CenterPoint.X, autoView.CenterPoint.Y,
                    autoView.Target.X, autoView.Target.Y, out wcsX, out wcsY);
                insertPt = new Point3d(wcsX, wcsY, 0.0);
                Log("当前为自动落点：视图中心（更多设置→采集参数可切回手动）。");
            }
            Log($"插入点：({insertPt.X:F2}, {insertPt.Y:F2})，正在生成剖面图...");
            string genMsg;
            CadSectionTool.Utils.Logger.StartPhase("成图");
            bool ok = CadSectionTool.Commands.SectionToolCommand.GenerateProfileDirect(
                doc, insertPt, out genMsg);
            CadSectionTool.Utils.Logger.StopPhase("成图");
            Log((ok ? "剖面图生成成功：" : "生成失败：") + genMsg);
            // N0 · 三段耗时与合计一次性输出，低配机可直接从日志读出瓶颈段。
            CadSectionTool.Utils.Logger.LogPhaseSummary("分段耗时");
            // V3.13.0：成功已在操作日志里回显，不再弹模态框打断连续出图；
            // 连续对比几种 0 高程模式时，每出一张都要手动关一次窗口是纯多余交互。
            if (ok)
            {
                // A2 · 出图成功后记下当时的设置版本，供 B1 判定「设置改过、图面还是旧的」。
                CadSectionTool.Core.SectionSession.MarkGenerated(CurrentSessionKey());
                RefreshStepState();
            }
        }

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
            catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug(CadSectionTool.Utils.Logger.IgnoredExceptionPrefix + ignoredEx.Message); }

            // A2 · 缓存被重置清掉后不再回退到面板旧字段，否则「重置」形同虚设。
            _currentData = null;
            return null;
        }

        /// <summary>
        /// 设置当前数据（供外部调用）：同时写按文档缓存与会话状态，保持三处同源。
        /// </summary>
        public void SetCurrentData(SectionData data)
        {
            _currentData = data;
            RefreshEffectiveRange();
            // V3.19.0：每次选线采集完成，先显示这次坡面的标尺范围，用户可再改。
            PrefillRulerRange(data);
            string key = CurrentSessionKey();
            CadSectionTool.Commands.SectionToolCommand.SaveCurrentSectionData(GetDoc(), data);
            CadSectionTool.Core.SectionSession.MarkData(key, data == null ? 0 : data.PointCount);
            RefreshDataGrid();
        }

        /// <summary>
        /// 刷新数据表格
        /// </summary>
        private void RefreshDataGrid()
        {
            dataGridView.Rows.Clear();
            UpdateEngineStatus();
            RefreshStepState();
            if (_currentData == null) return;

            for (int i = 0; i < _currentData.PointCount; i++)
            {
                SectionPoint p = _currentData.Points[i];
                int row = dataGridView.Rows.Add(
                    i + 1,
                    p.Distance.ToString("F2", System.Globalization.CultureInfo.InvariantCulture),
                    p.Elevation.ToString("F2", System.Globalization.CultureInfo.InvariantCulture),
                    p.Position.X.ToString("F2", System.Globalization.CultureInfo.InvariantCulture),
                    p.Position.Y.ToString("F2", System.Globalization.CultureInfo.InvariantCulture),
                    CadSectionTool.Core.ZeroElevationChoice.ClassText((int)p.PointClass),
                    CadSectionTool.Core.ZeroElevationChoice.PointStateText(
                        p.HasElevationValue, p.LabelSource));
                // 0 值高程（没有真实高程值）的行用浅橙底标出，与真实高程为 0 的地形点分开。
                if (!p.HasElevationValue)
                    dataGridView.Rows[row].DefaultCellStyle.BackColor =
                        System.Drawing.Color.FromArgb(255, 240, 214);
            }

            int zeroCount = 0;
            for (int i = 0; i < _currentData.PointCount; i++)
                if (!_currentData.Points[i].HasElevationValue) zeroCount++;
            lblPointCount.Text = $"共 {_currentData.PointCount} 个点 / 0 值 {zeroCount}";
            UpdateEmptyHint();
        }

        /// <summary>U-3 · 交点表空态叠加提示显隐与定位（只读展示，不改表格数据/列）。</summary>
        private void UpdateEmptyHint()
        {
            if (lblEmptyHint == null || dataGridView == null) return;
            bool empty = dataGridView.Rows.Count == 0;
            lblEmptyHint.Visible = empty;
            if (!empty) return;
            lblEmptyHint.Location = new System.Drawing.Point(
                dataGridView.Left + 4,
                dataGridView.Top + Math.Max(4, (dataGridView.Height - 40) / 2));
            lblEmptyHint.Size = new System.Drawing.Size(dataGridView.Width - 8, 40);
        }

        /// <summary>
        /// 输出日志
        /// </summary>
        private void Log(string message)
        {
            if (string.IsNullOrEmpty(message)) return;
            AcadDialogHelper.SafeInvoke(this, () =>
            {
                string timestamp = DateTime.Now.ToString("HH:mm:ss");
                txtLog.AppendText($"[{timestamp}] {message}\r\n");
                txtLog.ScrollToCaret();
                // U-7 · 同步「最新消息」摘要行：取本条全文，置于日志区顶部常显，
                // 解决日志只露出一行且行尾被裁、看不到关键引导语的问题。
                if (lblLogLatest != null)
                {
                    lblLogLatest.Text = "最新：" + message;
                    if (_logTip != null) _logTip.SetToolTip(lblLogLatest, message);
                }
            });
        }

        /// <summary>U-5 · 参数即时保存回执：状态栏短暂显示，不改 SettingsService 保存语义。</summary>
        private void ShowSaveToast(string text)
        {
            AcadDialogHelper.SafeInvoke(this, () =>
            {
                if (stsLabel == null) return;
                if (_saveToastTimer == null)
                {
                    _saveToastTimer = new System.Windows.Forms.Timer();
                    _saveToastTimer.Interval = 2200;
                    _saveToastTimer.Tick += (s, e) =>
                    {
                        // V368 / U-X2 · 关闭面板瞬间回调可能排队，执行前复查状态。
                        if (IsDisposed || _saveToastTimer == null) return;
                        _saveToastTimer.Stop();
                        RefreshStepState();
                    };
                }
                stsLabel.Text = text + "　（" + DateTime.Now.ToString("HH:mm:ss") + "）";
                stsLabel.ToolTipText = text;
                _saveToastTimer.Stop();
                _saveToastTimer.Start();
            });
        }
        /// <summary>
        /// <summary>
        /// A3 · 步骤链现在是流程控制器：五个步骤标记、九个按钮的可用性、状态栏文字
        /// 全部由 CAD-free 纯函数 StepState.From(session, busy) 一次算出，面板只负责贴控件。
        /// 旧实现把 Enabled 分散写在两处，且步骤标记只进状态栏、不参与按钮判定。
        /// </summary>
        private void RefreshStepState()
        {
            CadSectionTool.Core.SectionSessionState session =
                CadSectionTool.Core.SectionSession.Snapshot(CurrentSessionKey());
            CadSectionTool.Core.StepState st =
                CadSectionTool.Core.StepState.From(session, _busy);
            AcadDialogHelper.SafeInvoke(this, () =>
            {
                if (stsLabel == null) return;
                stsLabel.Text = st.Hint;
                stsLabel.ToolTipText = st.StatusText;
                if (stsSteps != null) stsSteps.ToolTipText = st.StatusText;
            });

            btnSelectProfile.Enabled = st.SelectEnabled;
            btnPickPolyline.Enabled = st.PickEnabled;
            btnEditData.Enabled = st.EditEnabled;
            btnPreview.Enabled = st.PreviewEnabled;
            btnExport.Enabled = st.ExportEnabled;
            btnStats.Enabled = st.StatsEnabled;
            btnReverse.Enabled = st.ReverseEnabled;
            btnGenerate.Enabled = st.GenerateEnabled;
            btnReset.Enabled = st.ResetEnabled;
        }

        #endregion

        #region Windows 窗体设计器代码（简化版）

        private System.ComponentModel.IContainer components = null;

        private GroupBox grpAction;
        private Button btnSelectProfile;
        private Button btnPickPolyline;
        private Button btnEditData;
        private Button btnGenerate;

        private GroupBox grpScale;
        private Label lblMapScale;
        private TextBox txtMapScale;
        private Label lblHScale;
        private TextBox txtHScale;
        private Label lblVScale;
        private TextBox txtVScale;
        private CheckBox chkShowGrid;
        // V3.16.2：按用户真机反馈删除主面板「关键点」勾选。它与下方的
        // 「0 高程点处理」语义不同却挨在一起，容易被当成同一个功能。
        // 关键点标注组（编号 / 引线 / 符号）的开关仍在「更多设置 → 显示样式」，
        // 对应设置字段、MarksVisible 决策与默认外观契约全部保留。
        // V3.16.1：注记总开关在主工作台的快捷入口，与设置窗同一个全局字段。
        private CheckBox chkAnnotationPalette;
        private Button btnSettings;
        private Button btnCollectOptions;
        // V3.41.1 · 采集模式快捷入口：与设置窗「CASS 采集源与取点」页的 SourceMode 同源，
        // 主面板直接可见可改，避免新模式藏在设置窗最底部而用户找不到。
        private Label lblSourceMode;
        private ComboBox cmbSourceMode;

        // V3.22.0：F1 标尺精度四项直接在主面板设置（高程/距离标尺间隔、刻度数字小数位、自动推荐间隔），
        // 不再进「参数设置」。标签 + 数值框 + 复选框。
        private Label lblRulerTickY;
        private NumericUpDown numRulerTickY;
        private Label lblRulerTickX;
        private NumericUpDown numRulerTickX;
        private Label lblRulerTickDigits;
        private NumericUpDown numRulerTickDigits;
        private CheckBox chkAutoTick;

        // V3.7.0：0 高程点处理的选择权回到 QPPAL 主面板。
        // 此前这四项只存在于 QP 命令行与另一个旧窗体 SectionMainForm，
        // 用户日常使用的主面板既看不到也改不了，等于没有这个选项。
        private GroupBox grpZero;
        private Label lblZeroMode;
        private ComboBox cmbZeroMode;
        private Label lblZeroHint;
        private ToolTip _zeroHintTip;
        private bool _loadingUi;

        private GroupBox grpData;
        private DataGridView dataGridView;
        private Label lblPointCount;
        // U-3 · 交点表空态叠加提示：0 行时覆盖在表格上，有数据时隐藏。只读叠加，不改列集合。
        private Label lblEmptyHint;
        private Button btnPreview;
        private Button btnReverse;
        private Button btnExport;
        private Button btnStats;

        private GroupBox grpTools;
        private Button btnReset;
        private Button btnHelp;
        private Button btnGeology;
        // V3.42.4 · 折叠卡已移除：参数区固定完整展示，不再提供简易/完整切换。

        private GroupBox grpLog;
        private TextBox txtLog;
        // U-7 · 日志区顶部「最新消息」摘要行：显示最后一条日志全文，解决日志只露出一行且行尾被裁的问题。
        private Label lblLogLatest;
        private ToolTip _logTip;
        // U-5 · 参数即时保存回执：保存成功后在状态栏短暂显示「参数已保存」。
        private System.Windows.Forms.Timer _saveToastTimer;
        private UI.PreviewForm _previewWindow;
        private EventHandler _settingsChangedHandler;
        // V365 / C-P0-1 · PLINE 自动捕获的文档事件订阅保存为字段，Dispose/切图时成对退订。
        private Document _captureDoc;
        private CommandEventHandler _captureCommandEndedHandler;

        /// <summary>V365 / C-P0-1 · 幂等释放 PLINE CommandEnded 订阅，避免已释放窗体被文档事件持有。</summary>
        private void ReleaseCaptureSubscription()
        {
            CommandEventHandler handler = _captureCommandEndedHandler;
            Document doc = _captureDoc;
            _captureCommandEndedHandler = null;
            _captureDoc = null;
            _captureSubscribed = false;
            if (handler == null || doc == null) return;
            try { doc.CommandEnded -= handler; }
            catch (System.Exception ex)
            {
                CadSectionTool.Utils.Logger.Debug("取消命令事件订阅失败：" + ex.Message);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ReleaseCaptureSubscription();
                // V368 / U-X2 · 释放保存提示定时器，避免关闭瞬间回调访问已释放状态栏。
                if (_saveToastTimer != null)
                {
                    _saveToastTimer.Stop();
                    _saveToastTimer.Dispose();
                    _saveToastTimer = null;
                }
                // 静态单例事件持有窗体引用；不反订阅会泄漏并回调已 Dispose 的窗体。
                if (_settingsChangedHandler != null)
                {
                    try { Services.SettingsService.Instance.SettingsChanged -= _settingsChangedHandler; }
                    catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug(CadSectionTool.Utils.Logger.IgnoredExceptionPrefix + ignoredEx.Message); }
                    _settingsChangedHandler = null;
                }
                // A2 · 反订阅文档切换事件，避免卸载后回调已 Dispose 的面板。
                try { AcadApp.DocumentManager.DocumentActivated -= OnDocumentActivated; }
                catch (System.Exception ignoredDocEx)
                { CadSectionTool.Utils.Logger.Debug(CadSectionTool.Utils.Logger.IgnoredExceptionPrefix + ignoredDocEx.Message); }
                if (components != null) components.Dispose();
            }
            base.Dispose(disposing);
        }

        private void OnGlobalSettingsChanged(object sender, EventArgs e)
        {
            // B1 · 设置版本递增后同步到当前会话；已出图的图面随即被标为需重新出图。
            string key = CurrentSessionKey();
            CadSectionTool.Core.SectionSession.SetSettingsVersion(key, SettingsService.Instance.Version);
            // V3.41.3 · 采集源改变意味着旧点集口径已失效：必须连同缓存和流程状态一起清，
            // 不能只改表头却继续用旧数据出图/导出。该方法覆盖主面板下拉、设置窗与命令行三个入口。
            int currentMode = CadSectionTool.Core.CassEnumGuard.SourceModeToIndex(
                CadSectionTool.Core.CassEnumGuard.SourceModeForUi(SettingsService.Instance.Current.SourceMode));
            bool sourceChanged = CadSectionTool.Core.SectionSession
                .ShouldInvalidateOnSourceChange(_lastSourceMode, currentMode);
            _lastSourceMode = currentMode;
            AcadDialogHelper.SafeInvoke(this, () =>
            {
                if (sourceChanged)
                {
                    // V3.40.0 / S-02 · 切源失效覆盖全部已打开文档，不只活动图；
                    // 并同步清面板表格与地质录入，杜绝"切回旧源文档仍按新口径出图"。
                    int invalidated = CadSectionTool.Commands.SectionToolCommand
                        .ClearAllDocumentsForSourceChange();
                    GeologyStore.Clear();
                    _currentData = null;
                    dataGridView.Rows.Clear();
                    Log("已清空 " + invalidated + " 张已打开图纸的旧采集数据，" + UiNoticeText.ModeChangedHint);
                }
                // V3.61.0 / F02：0 高程模式在任一处变更后，统一重算所有已打开文档
                // 已采 0 值点的语义/编号，使图面 pmN·dzN、预览、QPEXPORT 与界面同源。
                int zeroChanged = CadSectionTool.Commands.SectionToolCommand
                    .ReevaluateZeroElevationForAllDocuments(
                        SettingsService.Instance.Current.ZeroElevationMode);
                var data = GetCurrentDataFromDoc(GetDoc());
                if (data != null)
                {
                    _currentData = data;
                    if (zeroChanged > 0) RefreshDataGrid();
                    if (_previewWindow != null && !_previewWindow.IsDisposed)
                        _previewWindow.UpdateData(data);
                }
                if (zeroChanged > 0)
                    Log("0 高程模式已变更：已重算 " + zeroChanged +
                        " 个 0 值点的点类、来源与编号；出图/预览/导出同步一致。");
                RefreshScaleReadonly();
                RefreshEffectiveRange();
                SyncPaletteTogglesFromSettings();
                // V3.20.6：界面布局三项在设置窗点「确定」后立即重排主工作台，无需重启 AutoCAD。
                ApplyCompactLayout();
                RefreshStepState();
            });
        }

        /// <summary>
        /// V3.16.1 · 设置窗「确定」或全局设置变更后，把两个快捷勾选框回读到全局值。
        /// 赋值本身会触发 CheckedChanged，故用 _loadingUi 包住；值相同时不赋值，避免事件风暴。
        /// </summary>
        private void SyncPaletteTogglesFromSettings()
        {
            ProfileStyleSettings s = SettingsService.Instance.Current;
            if (s == null) return;
            _loadingUi = true;
            try
            {
                if (chkShowGrid.Checked != s.ShowGridLines) chkShowGrid.Checked = s.ShowGridLines;
                if (chkAnnotationPalette.Checked != s.AnnotationEnabled)
                    chkAnnotationPalette.Checked = s.AnnotationEnabled;
                if (numRulerTickY != null)
                {
                    numRulerTickY.Value = ClampRulerTickDecimal(s.RulerTickY, numRulerTickY);
                    numRulerTickX.Value = ClampRulerTickDecimal(s.RulerTickX, numRulerTickX);
                    numRulerTickDigits.Value = ClampRulerTickInt(s.RulerTickDigits, numRulerTickDigits);
                    chkAutoTick.Checked = s.AutoTickInterval;
                }
                SyncSourceModeFromSettings();
                UpdateSourceModeHint();
            }
            finally { _loadingUi = false; }
        }

        /// <summary>
        /// V3.41.1 · 采集模式双入口同源：设置窗/命令行改动 SourceMode 后回读主面板下拉。
        /// 用 _loadingUi 拦截事件，避免把「回读」当成「用户改了」再次写盘。
        /// </summary>
        private void SyncSourceModeFromSettings()
        {
            if (cmbSourceMode == null) return;
            ProfileStyleSettings s = SettingsService.Instance.Current;
            if (s == null) return;
            int idx = CadSectionTool.Core.CassEnumGuard.SourceModeToIndex(
                CadSectionTool.Core.CassEnumGuard.SourceModeForUi(s.SourceMode));
            if (cmbSourceMode.SelectedIndex != idx) cmbSourceMode.SelectedIndex = idx;
        }

        /// <summary>模式切换后的语义提示：表名、空态、日志一致性，避免"切了模式但界面还是交点口径"。</summary>
        private void UpdateSourceModeHint()
        {
            // V3.41.2 · 三态：0 等高线交点 / 1 CASS 高程点 / 2 混合，非法索引由枚举护栏回落默认 0。
            int mode = cmbSourceMode == null ? 0 :
                CadSectionTool.Core.CassEnumGuard.SourceModeToIndex(
                    CadSectionTool.Core.CassEnumGuard.SourceModeFromIndex(cmbSourceMode.SelectedIndex));
            if (grpData != null)
                grpData.Text = mode == 1 ? "高程点数据预览（CASS）" :
                               mode == 2 ? "高程点数据预览（混合）" : "交点数据预览";
            // V3.41.4 · 0 高程处理只作用于等高线链：CASS 模式高程来自注记/实体 Z，
            // 保留设置但禁用并明示不适用；混合模式仍作用于等高线链，保持可用。
            if (grpZero != null)
            {
                bool contourZeroUsed = mode != 1;
                grpZero.Enabled = contourZeroUsed;
                grpZero.Text = contourZeroUsed
                    ? UiNoticeText.ZeroModeGroupText
                    : UiNoticeText.ZeroModeNotApplicable;
            }
            if (lblEmptyHint != null)
            {
                lblEmptyHint.Text = UiNoticeText.EmptyHint;
                UpdateEmptyHint();
            }
        }

        private void CmbSourceMode_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (_loadingUi || cmbSourceMode == null || cmbSourceMode.SelectedIndex < 0) return;
            int mode = (int)CadSectionTool.Core.CassEnumGuard.SourceModeFromIndex(cmbSourceMode.SelectedIndex);
            ProfileStyleSettings s = SettingsService.Instance.Current;
            if (s == null || s.SourceMode == mode) { UpdateSourceModeHint(); return; }
            s.SourceMode = mode;
            SettingsService.Instance.Save();
            Log(DescribeSourceMode(s) + "，" + UiNoticeText.ModeChangedHint);
            UpdateSourceModeHint();
        }

        /// <summary>采集开始时把当前采集源与关键口径写进日志，供用户核对本次采集依据。</summary>
        private string DescribeSourceMode(ProfileStyleSettings s)
        {
            if (s == null) return "采集源：等高线交点（默认）";
            CadSectionTool.Core.SectionSourceMode src =
                CadSectionTool.Core.CassEnumGuard.SourceModeForUi(s.SourceMode);
            if (src == CadSectionTool.Core.SectionSourceMode.ContourIntersection)
                return "采集源：等高线交点（默认）";
            string rule = s.CassPickRule == 2 ? "范围内全部点" :
                          s.CassPickRule == 0 ? "线上点" : "按间距站位最近点";
            // V3.41.3 · 结合模式按实际设置回显：选了「只认注记」就不能再说「+Z为辅」。
            int combine = (int)CadSectionTool.Core.CassEnumGuard.CombineMode(s.CassCombineMode);
            string combineText = combine == 1 ? "只认注记" :
                                 combine == 2 ? "只认实体Z" :
                                 combine == 3 ? "注记优先+Z为辅（逐点裁决档未开放）" :
                                 "注记优先+Z为辅";
            if (src == CadSectionTool.Core.SectionSourceMode.Hybrid)
                return "采集源：混合（等高线交点 + CASS 高程点按里程桶合并，" + rule + "，" + combineText + "）";
            return "采集源：CASS 高程点（" + rule + "，" + combineText + "）";
        }

        /// <summary>主面板快捷勾选统一写全局、落盘、广播；加载/回读时由 _loadingUi 拦截。</summary>
        private void PaletteToggleCommit(Func<ProfileStyleSettings, bool> read,
            Action<ProfileStyleSettings, bool> write, bool value, string label)
        {
            if (_loadingUi) return;
            Services.SettingsService svc = Services.SettingsService.Instance;
            if (read(svc.Current) == value) return;
            write(svc.Current, value);
            svc.Save();
            svc.NotifySettingsUpdated();
            Log(label + (value ? "：已开启" : "：已关闭"));
        }

        private void InitializeComponent()
        {
            this.grpAction = new System.Windows.Forms.GroupBox();
            this.btnSelectProfile = new System.Windows.Forms.Button();
            this.btnPickPolyline = new System.Windows.Forms.Button();
            this.btnEditData = new System.Windows.Forms.Button();
            this.btnGenerate = new System.Windows.Forms.Button();

            this.grpScale = new System.Windows.Forms.GroupBox();
            this.lblMapScale = new System.Windows.Forms.Label();
            this.txtMapScale = new System.Windows.Forms.TextBox();
            this.lblHScale = new System.Windows.Forms.Label();
            this.txtHScale = new System.Windows.Forms.TextBox();
            this.lblVScale = new System.Windows.Forms.Label();
            this.txtVScale = new System.Windows.Forms.TextBox();
            this.chkShowGrid = new System.Windows.Forms.CheckBox();
            this.chkAnnotationPalette = new System.Windows.Forms.CheckBox();
            this.btnSettings = new System.Windows.Forms.Button();
            this.btnCollectOptions = new System.Windows.Forms.Button();
            this.lblSourceMode = new System.Windows.Forms.Label();
            this.cmbSourceMode = new System.Windows.Forms.ComboBox();
            this.lblRulerTickY = new System.Windows.Forms.Label();
            this.numRulerTickY = new System.Windows.Forms.NumericUpDown();
            this.lblRulerTickX = new System.Windows.Forms.Label();
            this.numRulerTickX = new System.Windows.Forms.NumericUpDown();
            this.lblRulerTickDigits = new System.Windows.Forms.Label();
            this.numRulerTickDigits = new System.Windows.Forms.NumericUpDown();
            this.chkAutoTick = new System.Windows.Forms.CheckBox();

            this.grpZero = new System.Windows.Forms.GroupBox();
            this.lblZeroMode = new System.Windows.Forms.Label();
            this.cmbZeroMode = new System.Windows.Forms.ComboBox();
            this.lblZeroHint = new System.Windows.Forms.Label();
            this._zeroHintTip = new System.Windows.Forms.ToolTip();

            this.grpData = new System.Windows.Forms.GroupBox();
            this.dataGridView = new System.Windows.Forms.DataGridView();
            this.lblPointCount = new System.Windows.Forms.Label();
            this.btnPreview = new System.Windows.Forms.Button();
            this.btnReverse = new System.Windows.Forms.Button();
            this.btnExport = new System.Windows.Forms.Button();
            this.btnStats = new System.Windows.Forms.Button();

            this.grpTools = new System.Windows.Forms.GroupBox();
            this.lblEngine = new System.Windows.Forms.Label();
            this.btnReset = new System.Windows.Forms.Button();
            this.btnHelp = new System.Windows.Forms.Button();
            this.btnGeology = new System.Windows.Forms.Button();

            this.grpLog = new System.Windows.Forms.GroupBox();
            this.txtLog = new System.Windows.Forms.TextBox();

            this.grpScale.SuspendLayout();
            this.grpZero.SuspendLayout();
            this.grpData.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.dataGridView)).BeginInit();
            this.grpAction.SuspendLayout();
            this.grpTools.SuspendLayout();
            this.grpLog.SuspendLayout();
            this.Font = CadSectionTool.Core.UiDesignTokens.BodyFont();
            this.SuspendLayout();

            // grpAction - 核心操作步骤（三步工作流）
            // UI 体检 H1（2026-12-21）：停靠态 Form.Text 被 AutoCAD PaletteSet 标题栏吞掉，
            // 用户加载后看不到版本号。构建号并入最顶部分组标题，停靠/独立两种承载均常驻可见。
            this.grpAction.Text = "剖面生成步骤 · V3.45.0";
            this.grpAction.Location = new System.Drawing.Point(5, 5);
            this.grpAction.Size = new System.Drawing.Size(450, 85);
            // U-6 · 主工作区标题加粗，辅助区（工具/日志）保持常规，建立分区层级。
            this.grpAction.Font = new System.Drawing.Font(this.Font, System.Drawing.FontStyle.Bold);

            // V3.11：步骤链改由底部状态栏统一呈现（5 步 + 顺序解锁），
            // 不再用 grpAction 内静态 ①②③ 标签，避免与"采集/后处理"的真实流程对不上。

            btnSelectProfile.Text = "选择剖面线";
            btnSelectProfile.Location = new System.Drawing.Point(10, 42);
            btnSelectProfile.Size = new System.Drawing.Size(140, 32);
            btnSelectProfile.Click += new EventHandler(btnSelectProfile_Click);

            btnEditData.Text = "编辑数据";
            btnEditData.Location = new System.Drawing.Point(165, 42);
            btnEditData.Size = new System.Drawing.Size(140, 32);
            btnEditData.Click += new EventHandler(btnEditData_Click);

            btnGenerate.Text = "生成剖面";
            btnGenerate.Location = new System.Drawing.Point(320, 42);
            btnGenerate.Size = new System.Drawing.Size(120, 32);
            // U-1 · 主流程终点动作做视觉强调；三按钮尺寸仍由 ApplyActionContentLayout 等宽给出，
            // 只改视觉权重（主按钮实底 + 加粗），不改事件接线。
            btnGenerate.FlatStyle = FlatStyle.Flat;
            btnGenerate.FlatAppearance.BorderSize = 1;
            btnGenerate.FlatAppearance.BorderColor = CadSectionTool.Core.UiDesignTokens.Accent;
            btnGenerate.BackColor = CadSectionTool.Core.UiDesignTokens.Accent;
            btnGenerate.ForeColor = CadSectionTool.Core.UiDesignTokens.Canvas;
            btnGenerate.Font = new System.Drawing.Font(this.Font, System.Drawing.FontStyle.Bold);
            btnGenerate.Click += new EventHandler(btnGenerate_Click);

            // V3.12.0：原 QPM 命令的「命令行逐点拾取折线」搬进主面板，
            // 占用 V3.11 移除静态步骤标签后留下的空白行，不改变任何分组尺寸。
            btnPickPolyline.Text = "未画剖面线？在图上逐点拾取折线（原 QPM）";
            btnPickPolyline.Location = new System.Drawing.Point(10, 14);
            btnPickPolyline.Size = new System.Drawing.Size(430, 24);
            btnPickPolyline.Click += new EventHandler(btnPickPolyline_Click);

            this.grpAction.Controls.Add(btnSelectProfile);
            this.grpAction.Controls.Add(btnPickPolyline);
            this.grpAction.Controls.Add(btnEditData);
            this.grpAction.Controls.Add(btnGenerate);

            // grpScale - 参数速调（V3.18.0：比例可直改 + 标尺上下界 + 有效高程回显）
            // V3.22.0：高度由 186 增至 210，容纳搬入主面板的 F1 标尺精度四项。
            this.grpScale.Text = "参数速调";
            this.grpScale.Location = new System.Drawing.Point(5, 95);
            this.grpScale.Size = new System.Drawing.Size(450, 210);

            // V3.19.0：三列标签与输入框整体加宽，高分屏下 1:1000 / 1:10000 不再被裁成 000。
            lblMapScale.Text = "平面图 1:";
            lblMapScale.Location = new System.Drawing.Point(10, 22);
            lblMapScale.Size = new System.Drawing.Size(76, 20);
            lblMapScale.AutoEllipsis = true;
            txtMapScale.Location = new System.Drawing.Point(88, 19);
            txtMapScale.Size = new System.Drawing.Size(70, 22);
            txtMapScale.Text = "1000";

            lblHScale.Text = "横向 1:";
            lblHScale.Location = new System.Drawing.Point(166, 22);
            lblHScale.Size = new System.Drawing.Size(60, 20);
            lblHScale.AutoEllipsis = true;
            txtHScale.Location = new System.Drawing.Point(226, 19);
            txtHScale.Size = new System.Drawing.Size(70, 22);
            txtHScale.Text = "1000";

            lblVScale.Text = "纵向 1:";
            lblVScale.Location = new System.Drawing.Point(304, 22);
            lblVScale.Size = new System.Drawing.Size(60, 20);
            lblVScale.AutoEllipsis = true;
            txtVScale.Location = new System.Drawing.Point(364, 19);
            txtVScale.Size = new System.Drawing.Size(70, 22);
            txtVScale.Text = "200";
            BindScaleBox(txtMapScale, "map", "平面图比例");
            BindScaleBox(txtHScale, "h", "横向比例");
            BindScaleBox(txtVScale, "v", "纵向比例");

            // V3.19.0：比例提示独占左侧，网格勾选移到最右，两者不再挤在同一列。
            chkShowGrid.Text = "网格";
            chkShowGrid.Location = new System.Drawing.Point(358, 47);
            chkShowGrid.Size = new System.Drawing.Size(86, 20);
            chkShowGrid.CheckedChanged += (s, e) =>
                PaletteToggleCommit(x => x.ShowGridLines,
                    (x, v) => x.ShowGridLines = v, chkShowGrid.Checked, "网格");

            lblScaleHint = new Label
            {
                Text = CadSectionTool.Core.QuickTuningPolicy.ScaleHint,
                Location = new System.Drawing.Point(10, 48),
                Size = new System.Drawing.Size(340, 20),
                AutoEllipsis = true,
                ForeColor = CadSectionTool.Core.UiDesignTokens.TextSecondary
            };

            lblRulerMin = new Label
            {
                Text = "标尺最低",
                Location = new System.Drawing.Point(10, 76),
                Size = new System.Drawing.Size(66, 20),
                AutoEllipsis = true
            };
            txtRulerMin = new TextBox
            {
                Location = new System.Drawing.Point(76, 73),
                Size = new System.Drawing.Size(76, 22)
            };
            lblRulerMax = new Label
            {
                Text = "标尺最高",
                Location = new System.Drawing.Point(162, 76),
                Size = new System.Drawing.Size(66, 20),
                AutoEllipsis = true
            };
            txtRulerMax = new TextBox
            {
                Location = new System.Drawing.Point(228, 73),
                Size = new System.Drawing.Size(76, 22)
            };
            chkRulerAuto = new CheckBox
            {
                Text = "选线后自动带出",
                Location = new System.Drawing.Point(314, 74),
                Size = new System.Drawing.Size(130, 20),
                Checked = true
            };
            txtRulerMin.Leave += (s, e) => CommitRulerRange(true);
            txtRulerMax.Leave += (s, e) => CommitRulerRange(true);
            txtRulerMin.KeyDown += (s, e) =>
            { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; CommitRulerRange(true); } };
            txtRulerMax.KeyDown += (s, e) =>
            { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; CommitRulerRange(true); } };
            chkRulerAuto.CheckedChanged += (s, e) =>
            {
                CommitRulerRange(false);
                if (!_loadingUi && chkRulerAuto.Checked) PrefillRulerRange(_currentData);
            };

            lblEffectiveRange = new Label
            {
                Text = "有效高程：暂无数据",
                Location = new System.Drawing.Point(258, 60),
                Size = new System.Drawing.Size(212, 20),
                AutoEllipsis = true,
                ForeColor = CadSectionTool.Core.UiDesignTokens.TextPrimary
            };

            // UI 审查 M1：400px 下长文案被 AutoEllipsis 截断，缩短显示文本并把完整含义交给 tooltip。
            chkAnnotationPalette.Text = "图名与比例尺注记（默认关）";
            chkAnnotationPalette.Location = new System.Drawing.Point(10, 82);
            chkAnnotationPalette.Size = new System.Drawing.Size(430, 22);
            chkAnnotationPalette.AutoEllipsis = true;
            chkAnnotationPalette.ForeColor = CadSectionTool.Core.UiDesignTokens.TextPrimary;
            chkAnnotationPalette.CheckedChanged += (s, e) =>
                PaletteToggleCommit(x => x.AnnotationEnabled,
                    (x, v) => x.AnnotationEnabled = v, chkAnnotationPalette.Checked,
                    "图名与比例尺注记布局");

            btnSettings.Text = "更多设置...";
            btnSettings.Location = new System.Drawing.Point(270, 154);
            btnSettings.Size = new System.Drawing.Size(85, 24);
            btnSettings.Click += new EventHandler(btnSettings_Click);

            btnCollectOptions.Text = "采集选项...";
            btnCollectOptions.Location = new System.Drawing.Point(360, 154);
            btnCollectOptions.Size = new System.Drawing.Size(85, 24);
            btnCollectOptions.Click += new EventHandler(btnCollectOptions_Click);

            // V3.41.1 · 采集模式：默认等高线交点，与设置窗同一份 SourceMode。
            // 放在按钮行左侧空白处，不占用原有任何一行，也不改 PanelLayoutEngine 的锁定布局。
            lblSourceMode.Text = "采集模式";
            lblSourceMode.Location = new System.Drawing.Point(10, 155);
            lblSourceMode.Size = new System.Drawing.Size(58, 20);
            cmbSourceMode.Items.AddRange(new object[]
            {
                "等高线交点（默认）",
                "CASS 高程点",
                "混合（等高线+CASS）"
            });
            cmbSourceMode.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbSourceMode.Location = new System.Drawing.Point(70, 152);
            cmbSourceMode.Size = new System.Drawing.Size(170, 22);
            cmbSourceMode.SelectedIndexChanged += new EventHandler(CmbSourceMode_SelectedIndexChanged);

            this.grpScale.Controls.Add(lblMapScale);
            this.grpScale.Controls.Add(txtMapScale);
            this.grpScale.Controls.Add(lblHScale);
            this.grpScale.Controls.Add(txtHScale);
            this.grpScale.Controls.Add(lblVScale);
            this.grpScale.Controls.Add(txtVScale);
            this.grpScale.Controls.Add(chkShowGrid);
            this.grpScale.Controls.Add(lblScaleHint);
            this.grpScale.Controls.Add(lblRulerMin);
            this.grpScale.Controls.Add(txtRulerMin);
            this.grpScale.Controls.Add(lblRulerMax);
            this.grpScale.Controls.Add(txtRulerMax);
            this.grpScale.Controls.Add(chkRulerAuto);
            this.grpScale.Controls.Add(lblEffectiveRange);
            this.grpScale.Controls.Add(chkAnnotationPalette);
            this.grpScale.Controls.Add(btnSettings);
            this.grpScale.Controls.Add(btnCollectOptions);
            this.grpScale.Controls.Add(lblSourceMode);
            this.grpScale.Controls.Add(cmbSourceMode);

            // V3.22.0 · F1 标尺精度：直接在主面板设置，与「参数设置」解耦（主面板成为唯一写入口）。
            lblRulerTickY.Text = "高程标尺间隔(m):";
            lblRulerTickY.AutoEllipsis = true;
            lblRulerTickX.Text = "距离标尺间隔(m):";
            lblRulerTickX.AutoEllipsis = true;
            lblRulerTickDigits.Text = "刻度数字小数位:";
            lblRulerTickDigits.AutoEllipsis = true;
            numRulerTickY.Minimum = 0.1m; numRulerTickY.Maximum = 100m;
            numRulerTickY.DecimalPlaces = 1; numRulerTickY.Increment = 0.5m; numRulerTickY.Name = "numRulerTickY";
            numRulerTickX.Minimum = 0.1m; numRulerTickX.Maximum = 100m;
            numRulerTickX.DecimalPlaces = 1; numRulerTickX.Increment = 0.5m; numRulerTickX.Name = "numRulerTickX";
            numRulerTickDigits.Minimum = 0; numRulerTickDigits.Maximum = 4;
            numRulerTickDigits.Increment = 1; numRulerTickDigits.Name = "numRulerTickDigits";
            chkAutoTick.Text = "自动推荐间隔(1-2-5-10)";
            chkAutoTick.Name = "chkAutoTick";
            numRulerTickY.ValueChanged += (s, e) => CommitRulerTick();
            numRulerTickX.ValueChanged += (s, e) => CommitRulerTick();
            numRulerTickDigits.ValueChanged += (s, e) => CommitRulerTick();
            chkAutoTick.CheckedChanged += (s, e) => { if (!_loadingUi) CommitRulerTick(); };
            this.grpScale.Controls.Add(lblRulerTickY);
            this.grpScale.Controls.Add(numRulerTickY);
            this.grpScale.Controls.Add(lblRulerTickX);
            this.grpScale.Controls.Add(numRulerTickX);
            this.grpScale.Controls.Add(lblRulerTickDigits);
            this.grpScale.Controls.Add(numRulerTickDigits);
            this.grpScale.Controls.Add(chkAutoTick);

            // grpZero - 0 高程点处理（V3.7.0：把 QP 命令行的选择权放回主面板）
            this.grpZero.Text = "0 高程点处理（无高程值的交点）";
            this.grpZero.Location = new System.Drawing.Point(5, 286);
            this.grpZero.Size = new System.Drawing.Size(450, 56);

            lblZeroMode.Text = "处理方式：";
            lblZeroMode.Location = new System.Drawing.Point(10, 25);
            lblZeroMode.Size = new System.Drawing.Size(90, 22);
            lblZeroMode.AutoEllipsis = true;

            cmbZeroMode.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbZeroMode.Location = new System.Drawing.Point(102, 16);
            cmbZeroMode.Size = new System.Drawing.Size(220, 26);
            foreach (string zeroLabel in CadSectionTool.Core.ZeroElevationChoice.Labels)
                cmbZeroMode.Items.Add(zeroLabel);
            cmbZeroMode.SelectedIndexChanged += new EventHandler(cmbZeroMode_SelectedIndexChanged);

            // 初始尺寸保留定稿口径（D7 护栏）；运行时一律由 ZeroLayout 显式覆盖为新布局。
            lblZeroHint.Location = new System.Drawing.Point(10, 52);
            lblZeroHint.Size = new System.Drawing.Size(430, 34);
            // U-8 · 说明宽度由 ZeroLayout 按父容器实际宽度给出（文案逐字不变）。
            // 保留 AutoEllipsis=true 以匹配探针「设计内截断」白名单；全文另由 _zeroHintTip
            // 悬停提供（UpdateZeroHint 内设置），窄宽不溢出、宽侧可读全，不破坏 textOverflow 审计。
            lblZeroHint.AutoEllipsis = true;
            lblZeroHint.ForeColor = CadSectionTool.Core.UiDesignTokens.TextPrimary;
            lblZeroHint.Font = CadSectionTool.Core.UiDesignTokens.SecondaryFont();

            this.grpZero.Controls.Add(lblZeroMode);
            this.grpZero.Controls.Add(cmbZeroMode);
            this.grpZero.Controls.Add(lblZeroHint);

            // grpData - 数据预览
            this.grpData.Text = "交点数据预览";
            this.grpData.Location = new System.Drawing.Point(5, 379);
            this.grpData.Size = new System.Drawing.Size(450, 200);
            this.grpData.Font = new System.Drawing.Font(this.Font, System.Drawing.FontStyle.Bold);

            // U-3 · 空态提示：覆盖在表格区域中心，0 行时可见，有交点数据时隐藏。
            // 只作叠加展示，不改 DataGridView 列集合/绑定/列宽逻辑。
            lblEmptyHint = new Label
            {
                Text = UiNoticeText.EmptyHint,
                TextAlign = System.Drawing.ContentAlignment.MiddleCenter,
                ForeColor = CadSectionTool.Core.UiDesignTokens.TextSecondary,
                BackColor = CadSectionTool.Core.UiDesignTokens.Canvas,
                AutoSize = false,
                Visible = true
            };

            dataGridView.Location = new System.Drawing.Point(10, 20);
            dataGridView.Size = new System.Drawing.Size(430, 135);
            dataGridView.AllowUserToAddRows = false;
            dataGridView.AllowUserToDeleteRows = false;
            dataGridView.ReadOnly = true;
            dataGridView.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            dataGridView.MultiSelect = false;
            dataGridView.RowHeadersVisible = false;
            dataGridView.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            dataGridView.ColumnHeadersHeight = 26;
            dataGridView.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
            dataGridView.EnableHeadersVisualStyles = false;
            dataGridView.BackgroundColor = System.Drawing.SystemColors.Window;
            dataGridView.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;

            // V3.7.0：把「点类」与「高程状态」摆进主面板预览表。
            // 高程状态列用 ZeroElevationChoice.PointStateText 同时表达
            // 「有真实高程值 / 0 值高程」和来源标记，只看 0.00 不再分不清。
            dataGridView.Columns.Add("colIdx", "#");   // UI 审查 M1：窄面板列头不再被裁成「序…」
            dataGridView.Columns.Add("colDist", "距离");
            dataGridView.Columns.Add("colElev", "高程");
            dataGridView.Columns.Add("colX", "X");
            dataGridView.Columns.Add("colY", "Y");
            dataGridView.Columns.Add("colClass", "点类");
            dataGridView.Columns.Add("colState", "高程状态");

            // V3.17.0：列宽由 CAD-free 纯函数统一分配，短列头 + 禁止换行，
            // 修复中文列头被挤成竖排；末列吃掉剩余宽度，窗体拉宽也不会断。
            dataGridView.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
            dataGridView.AllowUserToResizeColumns = false;
            // V3.18.0：列宽按实际表格宽度计算，并在分组尺寸变化时重算。
            ApplyGridColumnWidths();
            this.grpData.Resize += (s, e) => ApplyGridColumnWidths();

            lblPointCount.Text = "共 0 个点";
            lblPointCount.Location = new System.Drawing.Point(10, 160);
            lblPointCount.Size = new System.Drawing.Size(150, 18);
            lblPointCount.ForeColor = CadSectionTool.Core.UiDesignTokens.TextSecondary;

            btnPreview.Text = "预览";
            btnPreview.Location = new System.Drawing.Point(165, 158);
            btnPreview.Size = new System.Drawing.Size(60, 22);
            btnPreview.Click += (s, e) =>
            {
                SectionData data = GetCurrentDataFromDoc(GetDoc());
                if (data == null || data.PointCount == 0)
                {
                    Log("没有数据可预览。");
                    return;
                }
                // 非模态预览窗：打开期间 CAD 绘图区保持可操作；关闭回调清引用并写预览标记。
                if (_previewWindow != null && !_previewWindow.IsDisposed)
                {
                    try { _previewWindow.Close(); _previewWindow.Dispose(); }
                    catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug("关闭旧预览窗失败：" + ignoredEx.Message); }
                }
                PreviewForm preview = new PreviewForm(data.Clone());
                _previewWindow = preview;
                // V3.40.0 / S-01 · 捕获预览归属：关闭旧预览窗时只标记捕获的文档，
                // 不因切图后用 CurrentSessionKey() 把 B 误标为"已预览"。
                CadSectionTool.Core.DocClaim previewClaim =
                    CadSectionTool.Commands.SectionToolCommand.NewClaim(GetDoc());
                AcadDialogHelper.ShowModeless(preview, () =>
                {
                    if (_previewWindow == preview) _previewWindow = null;
                    // C2 · 预览标记写入会话，QpProfileEngine.Draw 的预览确认分支复用同一标记。
                    // 仅当该文档仍存活时才标记，避免关闭后回写。
                    if (CadSectionTool.Commands.SectionToolCommand.IsDocAlive(previewClaim.DocId))
                        CadSectionTool.Core.SectionSession.MarkPreviewed(previewClaim.DocId);
                    AcadDialogHelper.SafeInvoke(this, () => RefreshStepState());
                    preview.Dispose();
                });
            };

            btnReverse.Text = "反向";
            btnReverse.Location = new System.Drawing.Point(230, 158);
            btnReverse.Size = new System.Drawing.Size(60, 22);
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

            btnExport.Text = "导出";
            btnExport.Location = new System.Drawing.Point(295, 158);
            btnExport.Size = new System.Drawing.Size(60, 22);
            btnExport.Click += new EventHandler(btnExport_Click);

            btnStats.Text = "统计";
            btnStats.Location = new System.Drawing.Point(360, 158);
            btnStats.Size = new System.Drawing.Size(60, 22);
            btnStats.Click += new EventHandler(btnStats_Click);

            this.grpData.Controls.Add(dataGridView);
            this.grpData.Controls.Add(lblEmptyHint);
            this.grpData.Controls.Add(lblPointCount);
            this.grpData.Controls.Add(btnPreview);
            this.grpData.Controls.Add(btnReverse);
            this.grpData.Controls.Add(btnExport);
            this.grpData.Controls.Add(btnStats);

            // grpTools - 辅助工具
            this.grpTools.Text = "工具";
            this.grpTools.Location = new System.Drawing.Point(5, 584);
            this.grpTools.Size = new System.Drawing.Size(450, 82);

            // V3.26.0 · 样品并入地质工具箱，工具行收敛为 3 个按钮；
            // 坐标仍由同一份纯函数给出（产品 / 探针 / 单测同源）。
            var toolRow = CadSectionTool.Core.PanelLayoutEngine.ToolsButtonRow(3);
            Action<Button, CadSectionTool.Core.Rect> placeTool = (b, r) =>
            {
                b.Location = new System.Drawing.Point(r.X, r.Y);
                b.Size = new System.Drawing.Size(r.W, r.H);
            };

            btnReset.Text = "重置数据";
            placeTool(btnReset, toolRow[0]);
            btnReset.Click += new EventHandler(btnReset_Click);

            btnHelp.Text = "使用帮助";
            placeTool(btnHelp, toolRow[1]);
            btnHelp.Click += new EventHandler(btnHelp_Click);

            // V3.26.0 · 地质工具箱是产状 / 钻孔 / 分层 / 样品的唯一入口。
            btnGeology.Text = "地质";
            placeTool(btnGeology, toolRow[2]);
            btnGeology.Click += (s, e) =>
            {
                var d = GetCurrentDataFromDoc(GetDoc());
                if (d != null)
                {
                    if (d.ProfileVertices != null)
                        GeologyStore.ProfileVertices = new List<Point3d>(d.ProfileVertices);
                    // 回填地形基准，供「高程留空自动吸附」在管理窗内即时预览与告警。
                    var terrain = new List<TerrainNode>();
                    if (d.Points != null)
                        foreach (var p in d.Points)
                            if (p != null && p.HasElevationValue)
                                terrain.Add(new TerrainNode(p.Distance, p.Elevation));
                    GeologyStore.SetTerrain(terrain);
                }
                var dlg = new GeologyManagerForm();
                // 非模态工作窗口：地质工具箱打开期间 CAD 绘图区保持可操作。
                AcadDialogHelper.ShowModelessSingleton(dlg, () =>
                {
                    if (dlg.DialogResult == DialogResult.OK)
                    {
                        int layers = 0;
                        foreach (var b in GeologyStore.Boreholes)
                            layers += b.Intervals == null ? 0 : b.Intervals.Count;
                        Log("地质数据已更新：产状 " + GeologyStore.Attitudes.Count + " 条、钻孔 " +
                            GeologyStore.Boreholes.Count + " 个、分层 " + layers + " 段、样品 " +
                            SampleStore.Samples.Count + " 件。生成剖面时一并叠加。");
                        if (_previewWindow != null && !_previewWindow.IsDisposed && d != null)
                            _previewWindow.UpdateData(d);
                    }
                    dlg.Dispose();
                });
            };

            this.grpTools.Controls.Add(btnReset);
            this.grpTools.Controls.Add(btnHelp);
            this.grpTools.Controls.Add(btnGeology);

            lblEngine.Text = "QP 定稿链 | 0 点";
            lblEngine.Location = new System.Drawing.Point(10, 42);
            lblEngine.Size = new System.Drawing.Size(430, 20);
            lblEngine.AutoEllipsis = true;
            lblEngine.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            lblEngine.ForeColor = CadSectionTool.Core.UiDesignTokens.TextPrimary;
            lblEngine.Font = CadSectionTool.Core.UiDesignTokens.SecondaryFont();
            this.grpTools.Controls.Add(lblEngine);

            // grpLog - 操作日志
            // U-7 · 标题末尾加最新消息方向标识，与顶部摘要行呼应。
            this.grpLog.Text = "操作日志　↓最新";
            // V3.20.6：与 UiLayoutPolicy.LogTop / DefaultLogHeight 同源，避免首帧旧坐标闪一下。
            this.grpLog.Location = new System.Drawing.Point(
                CadSectionTool.Core.UiLayoutPolicy.GroupInset,
                CadSectionTool.Core.UiLayoutPolicy.LogTop);
            this.grpLog.Size = new System.Drawing.Size(
                CadSectionTool.Core.UiLayoutPolicy.DefaultClientWidth - 2 * CadSectionTool.Core.UiLayoutPolicy.GroupInset,
                CadSectionTool.Core.UiLayoutPolicy.DefaultLogHeight);

            // U-7 · 「最新消息」摘要行常显在日志区顶部，方向标识写进标题。
            _logTip = new ToolTip();
            lblLogLatest = new Label
            {
                Dock = System.Windows.Forms.DockStyle.Top,
                Height = 22,
                Padding = new System.Windows.Forms.Padding(8, 2, 8, 0),
                AutoSize = false,
                AutoEllipsis = true,
                Text = "最新：（暂无日志）",
                ForeColor = CadSectionTool.Core.UiDesignTokens.TextPrimary
            };

            txtLog.Dock = System.Windows.Forms.DockStyle.Fill;
            txtLog.Margin = new System.Windows.Forms.Padding(10, 4, 10, 10);
            txtLog.Multiline = true;
            txtLog.ScrollBars = ScrollBars.Vertical;
            txtLog.ReadOnly = true;
            txtLog.BackColor = CadSectionTool.Core.UiDesignTokens.Canvas;
            txtLog.Font = CadSectionTool.Core.UiDesignTokens.MonoFont();

            // Dock Z 序：txtLog(Fill) 先加、摘要行(Top) 后加，摘要行贴顶、日志吃满下方。
            this.grpLog.Controls.Add(txtLog);
            this.grpLog.Controls.Add(lblLogLatest);

            // V3.11：底部状态栏呈现 5 步链与顺序解锁状态，让流程"环环相扣"可见。
            this.stsStatus = new System.Windows.Forms.StatusStrip();
            this.stsStatus.Font = CadSectionTool.Core.UiDesignTokens.BodyFont();
            this.stsStatus.Dock = System.Windows.Forms.DockStyle.Bottom;
            this.stsStatus.SizingGrip = false;
            this.stsStatus.ShowItemToolTips = true;
            this.stsLabel = new System.Windows.Forms.ToolStripStatusLabel();
            this.stsLabel.Spring = true;
            this.stsLabel.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            this.stsLabel.Text = UiNoticeText.SelectLineFirst;
            // V3.18.0：步骤链拆成固定宽度短标签，长说明不再被单个 Spring 标签裁掉。
            this.stsSteps = new System.Windows.Forms.ToolStripStatusLabel();
            this.stsSteps.Name = "stsSteps";
            this.stsSteps.AutoSize = false;
            this.stsSteps.Width = 186;
            this.stsSteps.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // A11 步骤对齐（V3.42.1）：4 步与真实按钮一一对应，去掉"②采"虚步
            // （采集在选线时自动完成，没有独立按钮）。4 步在固定 186px 内完整呈现。
            this.stsSteps.Text = "①选线 ②编辑 ③预览 ④出图";
            this.stsHost = new System.Windows.Forms.ToolStripStatusLabel();
            this.stsHost.Name = "stsHost";
            this.stsHost.AutoSize = false;
            this.stsHost.Width = 132;
            this.stsHost.TextAlign = System.Drawing.ContentAlignment.MiddleRight;
            this.stsHost.ForeColor = CadSectionTool.Core.UiDesignTokens.TextPrimary;
            this.stsHost.Text = CadSectionTool.UI.MainPaletteHost.ModeText;
            // UI 审查 M1：状态栏两段固定宽度文本在窄面板被裁，ShowItemToolTips 已开，补齐完整值通道。
            this.stsSteps.ToolTipText = "①选线→②编辑数据→③预览→④生成剖面（导出/统计在出图后）";
            this.stsHost.ToolTipText = this.stsHost.Text;
            this.stsStatus.Items.Add(this.stsSteps);
            // UI 体检 P1：分隔符阻断「步骤链末尾 + 提示语」的视觉粘连（如「⑤后请先选剖面线」误读）。
            this.stsStatus.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            this.stsStatus.Items.Add(this.stsLabel);
            this.stsStatus.Items.Add(this.stsHost);

            // 订阅设置变更以更新预览
            _settingsChangedHandler = OnGlobalSettingsChanged;
            Services.SettingsService.Instance.SettingsChanged += _settingsChangedHandler;

            // MainPaletteForm
            this.AutoScaleDimensions = new System.Drawing.SizeF(6F, 12F);
            this.AutoScaleMode = AutoScaleMode.Font;
            // V3.19.0：默认高度收紧到贴合内容；停靠面板被拉高时由 ApplyCompactLayout
            // 把日志区拉伸填满，不再留下一大片空白。
            this.ClientSize = new System.Drawing.Size(
                CadSectionTool.Core.UiLayoutPolicy.DefaultClientWidth,
                CadSectionTool.Core.UiLayoutPolicy.DefaultClientHeight);
            this.MinimumSize = new System.Drawing.Size(
                CadSectionTool.Core.UiLayoutPolicy.MinClientWidth,
                CadSectionTool.Core.UiLayoutPolicy.MinClientHeight);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.Controls.Add(grpAction);
            this.Controls.Add(grpScale);
            this.Controls.Add(grpZero);
            this.Controls.Add(grpData);
            this.Controls.Add(grpTools);
            this.Controls.Add(grpLog);
            this.Controls.Add(this.stsStatus);
            this.Name = "MainPaletteForm";
            ApplyResponsiveAnchors();
            // V3.19.0：Anchor 在 PaletteSet 被拉伸时不总生效，改由 Resize / Shown
            // 显式按当前客户区重算六个分组宽度与日志区高度。
            this.Resize += (s, e) => ApplyCompactLayout();
            this.Shown += (s, e) => ApplyCompactLayout();
            // V3.20.4：停靠失败回退独立窗体时，AutoScaleMode=Font 会把 ClientSize 放大约 1.3 倍，
            // 而分组是未缩放的固定高度，差值全灌进日志框。日志封顶后把窗体自身收紧到内容高度。
            this.Shown += (s, e) => CompactStandaloneHeight();
            ApplyCompactLayout();
            // M-1 · 400px 下限宽度时长说明被 AutoEllipsis 截断；所有控件已实例化后挂完整文本 tooltip。
            // 不新增字号（UiDesignTokens 仅 8/9 两档），只提供悬停看全文的通道。
            _zeroHintTip.SetToolTip(lblScaleHint, CadSectionTool.Core.QuickTuningPolicy.ScaleHint);
            _zeroHintTip.SetToolTip(lblEffectiveRange, "有效高程范围：选线后自动带出当前坡面的高程上下界");
            _zeroHintTip.SetToolTip(chkAnnotationPalette, "启用图名与比例尺注记布局（默认关）：成图时额外生成图名与比例尺注记。");
            // V363 · 方案 A：选线按钮悬停即给出拾取端决定剖面左右侧的完整口径，不新增可见控件。
            _zeroHintTip.SetToolTip(btnSelectProfile, CadSectionTool.Core.UiNoticeText.SelectProfileLineToolTip);

            this.grpAction.ResumeLayout(false);
            this.grpScale.ResumeLayout(false);
            this.grpZero.ResumeLayout(false);
            this.grpData.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)(this.dataGridView)).EndInit();
            this.grpTools.ResumeLayout(false);
            this.grpLog.ResumeLayout(false);
            this.ResumeLayout(false);
        }

        /// <summary>
        /// V3.20.4：只在独立窗体首次显示时执行一次，把被 AutoScale 放大出来的多余高度收回去，
        /// 让窗体净高 = 六个分组 + 封顶后的日志 + 状态栏。停靠态由 PaletteSet 决定尺寸，不干预。
        /// </summary>
        private bool _heightCompacted;
        private void CompactStandaloneHeight()
        {
            if (_heightCompacted || !this.TopLevel || grpLog == null) return;
            _heightCompacted = true;
            // V3.20.6：AutoScaleMode=Font 会把 ClientSize 放大约 1.3 倍；弹性布局会把放大出来的
            // 净高全部分给表格与日志，独立窗体因此异常变高。首次显示时收回出厂净高再重算一次。
            // 停靠态由 PaletteSet 决定尺寸，不干预；那里拉多高，两个弹性区就吃满多高。
            int want = CadSectionTool.Core.UiLayoutPolicy.DefaultClientHeight;
            if (want >= this.ClientSize.Height) return;

            // V3.28.2 全界面真实窗体渲染实测：设计期 MinimumSize(400x810) 在 AutoScaleMode.Font
            // 下被放大成运行时 539x1048，高于本次要收紧到的净高 814。直接赋值 ClientSize 会被
            // 原生窗口的下限拒绝，但 WinForms 属性缓存仍记成 814：布局按 814 排、窗口仍是 1009，
            // 底部留下约 195px 空白、状态栏悬在窗体半空。先按运行时真实外框量出边框厚度，
            // 解除被缩放的下限，收紧净高，再用运行时像素重建下限（不再用设计期常量）。
            int chromeW = this.Width - this.ClientSize.Width;
            int chromeH = this.Height - this.ClientSize.Height;
            if (chromeW < 0 || chromeW > 90) chromeW = 16;
            if (chromeH < 15 || chromeH > 90) chromeH = 39;
            this.MinimumSize = new System.Drawing.Size(0, 0);
            this.ClientSize = new System.Drawing.Size(this.ClientSize.Width, want);
            ApplyCompactLayout();
            this.MinimumSize = new System.Drawing.Size(
                CadSectionTool.Core.UiLayoutPolicy.MinClientWidth + chromeW,
                want + chromeH);
        }

        /// <summary>
        /// V3.17.0：分组横向跟随客户区、日志区纵向跟随，
        /// 修复「窗体拉宽后右侧一大片空白」与「日志框下沿被裁」。
        /// </summary>
        private void ApplyResponsiveAnchors()
        {
            AnchorStyles h = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            grpAction.Anchor = h;
            grpScale.Anchor = h;
            grpZero.Anchor = h;
            grpData.Anchor = h;
            grpTools.Anchor = h;
            grpLog.Anchor = h | AnchorStyles.Bottom;

            btnPickPolyline.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            btnGenerate.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            // V3.20.0：分组内部控件改为 Top|Left，不再用 Left|Right，避免分组被拉伸/
            // 收窄时把输入框/下拉框压成 0 宽（真机表现为标尺框 invisible、复选框竖排）。
            // 内部坐标改由 ApplyScaleContentLayout / ApplyZeroContentLayout 显式摆放。
            chkAnnotationPalette.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            btnSettings.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnCollectOptions.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            cmbZeroMode.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            lblZeroHint.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            // V3.20.6：grpData 内全部改 Top|Left，由 DataLayout(contentW, gridH) 显式摆放。
            // 旧 Bottom 锚点会在弹性分组变高时把表格/计数/按钮一起拉到底，互相压盖。
            dataGridView.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            lblPointCount.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            btnPreview.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            btnReverse.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            btnExport.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            btnStats.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            lblEngine.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            chkRulerAuto.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            lblEffectiveRange.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            txtRulerMin.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            txtRulerMax.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        }

        /// <summary>
        /// V3.20.6：按真实客户区尺寸显式重算布局。
        /// 六个分组统一宽度；四个紧贴内容的分组保持固定，表格与日志按用户可调基准值 +
        /// 剩余净高弹性分配，底部空白归零，同时两块都保持足够可见行数。
        /// </summary>
        private void ApplyCompactLayout()
        {
            if (grpScale == null || grpLog == null) return;
            int w = CadSectionTool.Core.UiLayoutPolicy.GroupWidth(this.ClientSize.Width);
            int statusH = stsStatus != null && stsStatus.Height > 0
                ? stsStatus.Height
                : CadSectionTool.Core.UiLayoutPolicy.StatusStripHeight;
            // V3.20.6：六个分组从顶部紧凑堆叠（间距 = GroupInset），分组宽度跟随客户区。
            System.Windows.Forms.GroupBox[] groups =
            {
                grpAction, grpScale, grpZero, grpData, grpTools, grpLog
            };
            // V3.60.0 · 移除「界面布局」可调页后，弹性区采用固定出厂基准；
            // ResolveElastic 仍按此基准把窗体剩余净高吃满，底部空白归零、两块各至少 3 行可见。
            int baseGrid = CadSectionTool.Core.UiLayoutPolicy.DefaultGridHeight;
            int baseLog = CadSectionTool.Core.UiLayoutPolicy.DefaultLogHeight;
            int share = CadSectionTool.Core.UiLayoutPolicy.DefaultGridShare;
            CadSectionTool.Core.PanelLayoutEngine.ElasticLayout elastic =
                CadSectionTool.Core.PanelLayoutEngine.ResolveElastic(
                    this.ClientSize.Height, statusH, baseGrid, baseLog, share);
            for (int i = 0; i < groups.Length; i++)
            {
                System.Windows.Forms.GroupBox g = groups[i];
                if (g == null) continue;
                g.Width = w;
                g.Top = elastic.Tops[i];
                g.Height = elastic.Heights[i];
            }
            // 各组内部按实际宽度显式摆控件（取代锚点，杜绝塌陷/压盖/裁切）。
            if (grpAction != null) ApplyActionContentLayout(grpAction.ClientSize.Width);
            if (grpScale != null) ApplyScaleContentLayout(grpScale.ClientSize.Width);
            if (grpZero != null) ApplyZeroContentLayout(grpZero.ClientSize.Width);
            if (grpData != null) ApplyDataContentLayout(grpData.ClientSize.Width, elastic.GridHeight);
            if (grpTools != null) ApplyToolsContentLayout(grpTools.ClientSize.Width);
            ApplyGridColumnWidths();
        }

        /// <summary>
        /// V3.20.0：参数速调分组内部按实际宽度显式排布，取代 Left|Right 锚点。
        /// 锚点在分组被拉伸/收窄时会把输入框压成 0 宽（真机表现为标尺框 invisible、
        /// 复选框文字竖排），这里用固定坐标 + 实际宽度直接摆放，任何宽度都不再塌陷。
        /// </summary>
        /// <summary>V3.20.2：参数视调分组内部按纯函数 ScaleLayout 排布（行距收紧、内容紧贴）。</summary>
        private void ApplyScaleContentLayout(int contentW)
        {
            CadSectionTool.Core.Rect[] r = CadSectionTool.Core.PanelLayoutEngine.ScaleLayout(contentW);
            LayoutControl(lblMapScale, r[0].X, r[0].Y, r[0].W, r[0].H);
            LayoutControl(txtMapScale, r[1].X, r[1].Y, r[1].W, r[1].H);
            LayoutControl(lblHScale, r[2].X, r[2].Y, r[2].W, r[2].H);
            LayoutControl(txtHScale, r[3].X, r[3].Y, r[3].W, r[3].H);
            LayoutControl(lblVScale, r[4].X, r[4].Y, r[4].W, r[4].H);
            LayoutControl(txtVScale, r[5].X, r[5].Y, r[5].W, r[5].H);
            LayoutControl(lblScaleHint, r[6].X, r[6].Y, r[6].W, r[6].H);
            LayoutControl(chkShowGrid, r[7].X, r[7].Y, r[7].W, r[7].H);
            LayoutControl(lblRulerMin, r[8].X, r[8].Y, r[8].W, r[8].H);
            LayoutControl(txtRulerMin, r[9].X, r[9].Y, r[9].W, r[9].H);
            LayoutControl(lblRulerMax, r[10].X, r[10].Y, r[10].W, r[10].H);
            LayoutControl(txtRulerMax, r[11].X, r[11].Y, r[11].W, r[11].H);
            LayoutControl(chkRulerAuto, r[12].X, r[12].Y, r[12].W, r[12].H);
            LayoutControl(lblEffectiveRange, r[13].X, r[13].Y, r[13].W, r[13].H);
            LayoutControl(chkAnnotationPalette, r[14].X, r[14].Y, r[14].W, r[14].H);
            LayoutControl(btnSettings, r[15].X, r[15].Y, r[15].W, r[15].H);
            LayoutControl(btnCollectOptions, r[16].X, r[16].Y, r[16].W, r[16].H);
            // V3.22.0：F1 标尺精度四项（搬出「参数设置」，主面板直设）。
            LayoutControl(lblRulerTickY, r[17].X, r[17].Y, r[17].W, r[17].H);
            LayoutControl(numRulerTickY, r[18].X, r[18].Y, r[18].W, r[18].H);
            LayoutControl(lblRulerTickX, r[19].X, r[19].Y, r[19].W, r[19].H);
            LayoutControl(numRulerTickX, r[20].X, r[20].Y, r[20].W, r[20].H);
            LayoutControl(lblRulerTickDigits, r[21].X, r[21].Y, r[21].W, r[21].H);
            LayoutControl(numRulerTickDigits, r[22].X, r[22].Y, r[22].W, r[22].H);
            LayoutControl(chkAutoTick, r[23].X, r[23].Y, r[23].W, r[23].H);
            // V3.41.1 · 采集模式占用按钮行左侧原有空白，三个既有按钮位置完全不动。
            // 窄面板时按可用宽度退让：先缩下拉、再隐藏标签，始终不与「更多设置」压盖。
            int pad = 8;
            int leftAvail = r[15].X - pad - 8;
            int modeY = r[15].Y;
            if (lblSourceMode != null && cmbSourceMode != null)
            {
                if (leftAvail >= 232)
                {
                    lblSourceMode.Visible = true;
                    lblSourceMode.Text = "采集模式";
                    cmbSourceMode.Visible = true;
                    LayoutControl(lblSourceMode, pad + 2, modeY + 3, 58, 20);
                    LayoutControl(cmbSourceMode, pad + 64, modeY, 170, 22);
                }
                else if (leftAvail >= 120)
                {
                    // 停靠面板约 394px：标签缩写为「模式」，下拉框保留全宽可读文字。
                    lblSourceMode.Visible = true;
                    lblSourceMode.Text = "模式";
                    cmbSourceMode.Visible = true;
                    LayoutControl(lblSourceMode, pad, modeY + 3, 32, 20);
                    LayoutControl(cmbSourceMode, pad + 36, modeY, leftAvail - 36, 22);
                }
                else
                {
                    lblSourceMode.Visible = false;
                    cmbSourceMode.Visible = false;
                }
            }
        }

        /// <summary>V3.20.2：0 高程分组内部按纯函数 ZeroLayout 排布。</summary>
        private void ApplyZeroContentLayout(int contentW)
        {
            CadSectionTool.Core.Rect[] r = CadSectionTool.Core.PanelLayoutEngine.ZeroLayout(contentW);
            LayoutControl(lblZeroMode, r[0].X, r[0].Y, r[0].W, r[0].H);
            LayoutControl(cmbZeroMode, r[1].X, r[1].Y, r[1].W, r[1].H);
            LayoutControl(lblZeroHint, r[2].X, r[2].Y, r[2].W, r[2].H);
        }

        /// <summary>V3.20.2：工具分组内部按纯函数 ToolsLayout 排布（按钮行 + 状态行两行，根除按钮压字）。</summary>
        private void ApplyToolsContentLayout(int contentW)
        {
            CadSectionTool.Core.Rect[] r = CadSectionTool.Core.PanelLayoutEngine.ToolsLayout(contentW);
            // R2/P2-3 · 三个工具按钮统一由 ToolsButtonRow 给出，与探针 ProbeForm.cs:548 同口径。
            // 旧实现只用 r[0]/r[1] 摆 btnReset/btnHelp（Y=ToolsLayout 的 22），却漏掉 btnGeology，
            // 导致地质按钮停在初始化时的 ToolsRowYProduct(12)，与另两按钮垂直错位 10px 且压回
            // V3.20.5 已修复的 GroupBox 标题带。探针截图三按钮齐整 Y=22，故门禁一直漏检该产品态 bug。
            // 这里只改调用处，不动被 UI_LAYOUT_AUDIT / F1 / I19 锁定的 PanelLayoutEngine 常量。
            CadSectionTool.Core.Rect[] row = CadSectionTool.Core.PanelLayoutEngine.ToolsButtonRow(
                3, CadSectionTool.Core.PanelLayoutEngine.ToolsRowYProbe);
            LayoutControl(btnReset, row[0].X, row[0].Y, row[0].W, row[0].H);
            LayoutControl(btnHelp, row[1].X, row[1].Y, row[1].W, row[1].H);
            LayoutControl(btnGeology, row[2].X, row[2].Y, row[2].W, row[2].H);
            LayoutControl(lblEngine, r[2].X, r[2].Y, r[2].W, r[2].H);
        }

        /// <summary>V3.20.6：数据预览分组按纯函数 DataLayout 排布，表格高度由弹性布局给出。</summary>
        private void ApplyDataContentLayout(int contentW, int gridH)
        {
            if (dataGridView == null) return;
            CadSectionTool.Core.Rect[] r = CadSectionTool.Core.PanelLayoutEngine.DataLayout(contentW, gridH);
            LayoutControl(dataGridView, r[0].X, r[0].Y, r[0].W, r[0].H);
            if (lblPointCount != null) LayoutControl(lblPointCount, r[1].X, r[1].Y, r[1].W, r[1].H);
            if (btnPreview != null) LayoutControl(btnPreview, r[2].X, r[2].Y, r[2].W, r[2].H);
            if (btnReverse != null) LayoutControl(btnReverse, r[3].X, r[3].Y, r[3].W, r[3].H);
            if (btnExport != null) LayoutControl(btnExport, r[4].X, r[4].Y, r[4].W, r[4].H);
            if (btnStats != null) LayoutControl(btnStats, r[5].X, r[5].Y, r[5].W, r[5].H);
            ApplyGridColumnWidths();
            UpdateEmptyHint();
        }

        /// <summary>V3.20.0：按客户端坐标直接摆放控件，避免锚点塌陷。</summary>
        private static void LayoutControl(Control c, int x, int y, int w, int h)
        {
            if (c == null) return;
            c.Location = new System.Drawing.Point(x, y);
            c.Size = new System.Drawing.Size(w, h);
        }

        /// <summary>V3.20.1：剖面生成步骤分组内按钮按实际宽度显式排布（长按钮整行 + 三按钮等宽居中）。
        /// 取代原先 btnGenerate 的 Top|Right 锚点 + 静态 Left，根除「分组宽度一变按钮就压盖/消失」。</summary>
        private void ApplyActionContentLayout(int contentW)
        {
            CadSectionTool.Core.Rect[] r = CadSectionTool.Core.PanelLayoutEngine.ActionLayout(contentW);
            LayoutControl(btnPickPolyline, r[0].X, r[0].Y, r[0].W, r[0].H);
            LayoutControl(btnSelectProfile, r[1].X, r[1].Y, r[1].W, r[1].H);
            LayoutControl(btnEditData, r[2].X, r[2].Y, r[2].W, r[2].H);
            LayoutControl(btnGenerate, r[3].X, r[3].Y, r[3].W, r[3].H);
        }

        /// <summary>由可停靠宿主在创建成功后回写真实承载方式，状态栏不再显示错值。</summary>
        public void SetHostMode(string modeText)
        {
            if (stsHost != null)
            {
                stsHost.Text = modeText;
                stsHost.ToolTipText = modeText;
            }
        }



        private void SendCommandToCAD(string command)
        {
            Document doc = GetDoc();
            if (doc != null)
            {
                // A1 · 统一全局命令前缀；调用方保留原有的尾部空格约定。
                string send = CommandDispatch.NormalizeForSend(command);
                if (send.Length == 0) return;
                doc.SendStringToExecute(send, true, false, false);
            }
        }
        private void StartDrawAndCapture()
        {
            Document doc = GetDoc();
            if (doc == null)
            {
                Log(UiNoticeText.NoDocument);
                return;
            }
            if (_captureSubscribed)
            {
                Log(UiNoticeText.Busy);
                return;
            }

            try
            {
                Database db = doc.Database;
                HashSet<ObjectId> beforeIds = new HashSet<ObjectId>();
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    BlockTable bt = tr.GetObject(db.BlockTableId, OpenMode.ForRead) as BlockTable;
                    BlockTableRecord ms = tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead) as BlockTableRecord;
                    foreach (ObjectId id in ms) beforeIds.Add(id);
                    tr.Commit();
                }

                Log("请在 CAD 中使用 PLINE 绘制剖面线，完成后按 Enter 结束命令。");

                ReleaseCaptureSubscription();
                _captureCommandEndedHandler = (sender, args) =>
                {
                    string cmd = args.GlobalCommandName ?? string.Empty;
                    if (!string.Equals(cmd, "PLINE", System.StringComparison.OrdinalIgnoreCase)) return;

                    ReleaseCaptureSubscription();
                    AcadDialogHelper.SafeInvoke(this, () => SetBusy(true));

                    try
                    {
                        List<ObjectId> newIds = new List<ObjectId>();
                        using (Transaction tr = db.TransactionManager.StartTransaction())
                        {
                            BlockTable bt = tr.GetObject(db.BlockTableId, OpenMode.ForRead) as BlockTable;
                            BlockTableRecord ms = tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead) as BlockTableRecord;
                            foreach (ObjectId id in ms)
                            {
                                if (!beforeIds.Contains(id)) newIds.Add(id);
                            }
                            tr.Commit();
                        }

                        if (newIds.Count == 0)
                        {
                            AcadDialogHelper.SafeInvoke(this, () => Log("未检测到新创建的实体，请改用【选择剖面线】。"));
                            return;
                        }

                        ObjectId selectedId = ObjectId.Null;
                        using (Transaction tr = db.TransactionManager.StartTransaction())
                        {
                            foreach (ObjectId id in newIds)
                            {
                                try
                                {
                                    Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                                    if (ent is Curve) { selectedId = id; break; }
                                }
                                catch (System.Exception ex)
                                {
                                    CadSectionTool.Utils.Logger.Debug("新实体读取跳过：" + ex.Message);
                                }
                            }
                            tr.Commit();
                        }

                        if (selectedId == ObjectId.Null)
                        {
                            AcadDialogHelper.SafeInvoke(this, () => Log("新创建的实体中未发现可用曲线，请改用【选择剖面线】。"));
                            return;
                        }

                        List<Point3d> vertices = ExtractProfileVertices(doc, selectedId);
                        if (vertices.Count < 2)
                        {
                            AcadDialogHelper.SafeInvoke(this, () => Log("无法从新创建实体中提取有效剖面顶点。"));
                            return;
                        }

                        string collectMsg;
                        SectionData sectionData = CadSectionTool.Commands.QpProfileEngine.Collect(
                            doc, vertices, selectedId,
                            CadSectionTool.Utils.QpProfileOptions.FromSettings(CadSectionTool.Services.SettingsService.Instance.Current), out collectMsg);
                        string countMsg = sectionData == null
                            ? collectMsg
                            : CadSectionTool.Utils.QpEngineRules.ValidatePointCount(sectionData.PointCount);
                        if (countMsg != "")
                        {
                            AcadDialogHelper.SafeInvoke(this, () => Log(UiNoticeText.OperationFailed("自动捕获", countMsg)));
                            return;
                        }

                        CadSectionTool.Commands.SectionToolCommand.SaveCurrentSectionData(doc, sectionData);
                        AcadDialogHelper.SafeInvoke(this, () =>
                        {
                            SetCurrentData(sectionData);
                            Log(UiNoticeText.GeologyCleared());
                            Log("自动捕获完成（QP 定稿链）：" + collectMsg);

                            // 非模态预览窗：CAD 绘图区保持可操作；关闭后再询问是否生成。
                            PreviewForm pf = new PreviewForm(sectionData.Clone());
                            AcadDialogHelper.ShowModeless(pf, () =>
                            {
                                CadSectionTool.Core.SectionSession.MarkPreviewed(CurrentSessionKey());
                                pf.Dispose();
                                AcadDialogHelper.SafeInvoke(this, () =>
                                {
                                    DialogResult dlgRes = AcadDialogHelper.ConfirmYesNoCancel(
                                        UiNoticeText.GenerateOrReverseConfirm);

                                    if (dlgRes == DialogResult.Yes)
                                    {
                                        GenerateFromPanel(doc);
                                    }
                                    else if (dlgRes == DialogResult.No)
                                    {
                                        sectionData.Reverse();
                                        CadSectionTool.Commands.SectionToolCommand.SaveCurrentSectionData(doc, sectionData);
                                        SetCurrentData(sectionData);
                                        Log("已反转剖面，重新预览。");
                                        PreviewForm pf2 = new PreviewForm(sectionData.Clone());
                                        AcadDialogHelper.ShowModeless(pf2, () =>
                                        {
                                            CadSectionTool.Core.SectionSession.MarkPreviewed(CurrentSessionKey());
                                            pf2.Dispose();
                                        });
                                    }
                                    else
                                    {
                                        Log(UiNoticeText.Cancelled);
                                    }
                                });
                            });
                        });
                    }
                    catch (Exception ex)
                    {
                        AcadDialogHelper.SafeInvoke(this, () => Log(UiNoticeText.OperationFailed("自动捕获", ex.Message)));
                        CadSectionTool.Utils.Logger.Error("自动捕获异常", ex);
                    }
                    finally
                    {
                        AcadDialogHelper.SafeInvoke(this, () => SetBusy(false));
                    }
                };

                _captureDoc = doc;
                doc.CommandEnded += _captureCommandEndedHandler;
                _captureSubscribed = true;
                // A1 · 内置命令同样走全局前缀，CommandEnded 的名称比对沿用原始 "PLINE"。
                doc.SendStringToExecute(CommandDispatch.NormalizeForSend("PLINE") + " ", true, false, false);
            }
            catch (Exception ex)
            {
                ReleaseCaptureSubscription();
                Log(UiNoticeText.OperationFailed("启动绘制并捕获", ex.Message));
                CadSectionTool.Utils.Logger.Error("启动绘制捕获异常", ex);
            }
        }

        #endregion
     }
 }
