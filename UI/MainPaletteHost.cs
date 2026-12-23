using System;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Windows;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace CadSectionTool.UI
{
    /// <summary>
    /// V3.17.0 · 主工作台的 AutoCAD 原生可停靠承载。
    ///
    /// 此前主面板用 ShowModelessDialog 独立窗体，而诊断面板用 PaletteSet，
    /// 两套呈现方式不一致：主面板会浮在 AutoCAD 之外、不参与停靠、无法自动隐藏，
    /// 关闭最后一个文档后还留在屏幕上。本宿主把 MainPaletteForm 以
    /// TopLevel=false 的子控件挂进 PaletteSet（Autodesk 社区验证的做法），
    /// 复用同一份窗体代码，不重写控件树、不改变任何业务逻辑。
    ///
    /// 承载失败（旧版本 API / 零文档 / 异常）时返回 false，
    /// 由 SectionToolCommand.ShowMainPaletteForm 自动回退到原来的独立窗体，
    /// 保证任何环境下都能打开工作台。
    /// </summary>
    internal static class MainPaletteHost
    {
        private static PaletteSet _paletteSet;
        private static MainPaletteForm _view;
        // V3.20.4：PaletteSet 的直接子控件改为 UserControl（Autodesk 官方推荐的承载方式），
        // 不再把 Form 直接 Add 进去；UserControl 原生支持主题同步要设的透明背景色。
        private static UserControl _host;
        private static bool _creationFailed;
        // C08 · 受控重试：显式命令打开时按次数/时间窗给一次机会，避免一次失败锁死本会话。
        private static int _creationFailures;
        private static long _lastCreationFailureTicks;
        private static bool _wasVisible;
        private static bool _subscribed;
        // V3.32.1 · 用户主动关闭面板后，文档事件不得再把面板弹出来。
        private static bool _userClosed;
        // 本类最后一次已知（设置或观测到）的面板可见性，用于识别用户自己的关闭/打开动作。
        private static bool _lastKnownVisible;
        // V3.49.0 · 停靠宿主创建时的系统 DPI 与 DPI 变化事件订阅/节流状态。
        private static int _createdDpi;
        private static bool _dpiSubscribed;
        private static long _lastDpiRebuildTicks;

        [DllImport("user32.dll")] private static extern int GetDpiForSystem();
        [DllImport("gdi32.dll")] private static extern int GetDeviceCaps(IntPtr hdc, int nIndex);
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        private const int LOGPIXELSY = 90;

        /// <summary>读取当前系统 DPI：优先 GetDpiForSystem，回退 GetDeviceCaps(LOGPIXELSY)。</summary>
        private static int CurrentSystemDpi()
        {
            try
            {
                int d = GetDpiForSystem();
                if (d > 0) return d;
                IntPtr dc = GetDC(IntPtr.Zero);
                if (dc == IntPtr.Zero) return 0;
                try { return GetDeviceCaps(dc, LOGPIXELSY); }
                finally { ReleaseDC(IntPtr.Zero, dc); }
            }
            catch (System.Exception ex)
            {
                CadSectionTool.Utils.Logger.Debug("读取系统 DPI 失败：" + ex.Message);
                return 0;
            }
        }

        /// <summary>总阀门：置 false 可强制回到独立窗体，重编译即生效。</summary>
        public static bool DockableEnabled = true;

        public static bool IsActive
        {
            get
            {
                return _paletteSet != null && !_paletteSet.IsDisposed &&
                       _host != null && !_host.IsDisposed &&
                       _view != null && !_view.IsDisposed;
            }
        }

        /// <summary>
        /// V3.42.7 · 统一释放宿主三件套。先隐藏再 Dispose，避免 PaletteSet 残留可见的
        /// 空白容器；每个成员独立 try-catch，任一失败不影响其余释放。
        /// 用于重建前清理半死状态（_view 已释放但 _paletteSet 仍驻留）与 Shutdown。
        /// </summary>
        private static void DisposeHostInstances()
        {
            bool stale = (_paletteSet != null || _host != null || _view != null) && !IsActive;
            if (stale)
                CadSectionTool.Utils.Logger.Info("检测到半死状态的可停靠工作台，清理后重建（避免重复面板）");

            if (_paletteSet != null && !_paletteSet.IsDisposed)
            {
                try { _paletteSet.Visible = false; }
                catch (System.Exception ex) { CadSectionTool.Utils.Logger.Debug("隐藏旧工作台面板失败：" + ex.Message); }
                try { _paletteSet.Dispose(); }
                catch (System.Exception ex) { CadSectionTool.Utils.Logger.Debug("释放旧工作台面板失败：" + ex.Message); }
            }
            if (_view != null && !_view.IsDisposed)
            {
                try { _view.Close(); }
                catch (System.Exception ex) { CadSectionTool.Utils.Logger.Debug("关闭旧工作台窗体失败：" + ex.Message); }
                try { _view.Dispose(); }
                catch (System.Exception ex) { CadSectionTool.Utils.Logger.Debug("释放旧工作台窗体失败：" + ex.Message); }
            }
            if (_host != null && !_host.IsDisposed)
            {
                try { _host.Dispose(); }
                catch (System.Exception ex) { CadSectionTool.Utils.Logger.Debug("释放旧工作台宿主失败：" + ex.Message); }
            }
            _paletteSet = null;
            _host = null;
            _view = null;
        }

        public static string ModeText
        {
            get
            {
                return CadSectionTool.Core.PaletteHostPolicy.Describe(
                    IsActive ? CadSectionTool.Core.WorkbenchHostMode.Dockable
                             : CadSectionTool.Core.WorkbenchHostMode.Standalone);
            }
        }

        private static bool Ensure()
        {
            if (IsActive) return true;
            // V3.42.7 · 先清理半死实例再创建，杜绝白色空面板残留与重复 PaletteSet。
            DisposeHostInstances();
            if (!CadSectionTool.Core.PaletteHostPolicy.UseDockable(DockableEnabled, _creationFailed))
                return false;

            try
            {
                _view = new MainPaletteForm();
                // Form 作为 PaletteSet 子控件：必须先降为子级，去掉标题栏，再填充宿主。
                _view.TopLevel = false;
                _view.FormBorderStyle = FormBorderStyle.None;
                _view.Dock = DockStyle.Fill;
                // V3.20.4：ResyncToTheme 会写一个带 Alpha 的主题底色，Form 默认拒绝；
                // 这两步让主题同步不再抛 ArgumentException。
                _view.PrepareForPaletteHost();

                _host = new UserControl
                {
                    Dock = DockStyle.Fill,
                    AutoScaleMode = AutoScaleMode.None,
                    BackColor = CadSectionTool.Core.UiDesignTokens.Surface,
                    Margin = Padding.Empty
                };
                // V3.39.1：宿主自身也不能有下限，否则子窗体的旧下限会沿 Dock 链向上传播，
                // 把 PaletteSet 的 394x804 客户区撑成窗体的 539x1048（多轮裁切根因）。
                _host.MinimumSize = Size.Empty;
                _host.Controls.Add(_view);
                // V3.39.1：PaletteSet 在面板首次显示/停靠切换后才给出最终客户区；
                // 宿主 Resize 时强制把窗体尺寸与布局锁到宿主，杜绝右侧/底部被裁。
                _host.Resize += (s, e) => _view.FitToHostClientSize(_host.ClientSize);

                _paletteSet = new PaletteSet(CadSectionTool.Core.PaletteHostPolicy.HostTitle);
                _paletteSet.Style = PaletteSetStyles.ShowCloseButton
                                  | PaletteSetStyles.ShowAutoHideButton
                                  | PaletteSetStyles.ShowPropertiesMenu;
                _paletteSet.MinimumSize = new Size(
                    CadSectionTool.Core.PaletteHostPolicy.MinWidth,
                    CadSectionTool.Core.PaletteHostPolicy.MinHeight);
                _paletteSet.DockEnabled = DockSides.Left | DockSides.Right;
                _paletteSet.Add(CadSectionTool.Core.PaletteHostPolicy.HostTab, _host);
                _view.Visible = true;
                _view.SetHostMode(ModeText);
                _paletteSet.Visible = false;
                _lastKnownVisible = false;
                _userClosed = false;
                _wasVisible = false;
                // V3.49.0 · 记录本次宿主创建时的 DPI 基线，供后续 Show() 兜底比对。
                _createdDpi = CurrentSystemDpi();

                SubscribeDocumentEvents();
                // C08 · 创建成功即清零失败计数，避免历史失败累积把面板永久锁死。
                _creationFailures = 0;
                _lastCreationFailureTicks = 0;
                return true;
            }
            catch (System.Exception ex)
            {
                CadSectionTool.Utils.Logger.Error("创建可停靠工作台失败，回退独立窗体", ex);
                DisposeHostInstances();
                // C08 · 计数 + 时间窗，供下次显式打开时受控重试。
                _creationFailures++;
                _lastCreationFailureTicks = DateTime.UtcNow.Ticks;
                _creationFailed = true;
                return false;
            }
        }

        /// <summary>
        /// V3.32.1 · 比对面板当前可见性与本类上次记录值，识别用户自己点的关闭/打开。
        /// 程序主动设置可见性时 SetPaletteVisible 已同步 _lastKnownVisible，不会被误判。
        /// </summary>
        private static void SyncUserChoice()
        {
            if (_paletteSet == null || _paletteSet.IsDisposed) return;
            bool now;
            try { now = _paletteSet.Visible; }
            catch (System.Exception ex)
            {
                CadSectionTool.Utils.Logger.Debug("读取面板可见性失败：" + ex.Message);
                return;
            }
            if (now == _lastKnownVisible) return;

            bool closed = CadSectionTool.Core.PaletteHostPolicy.IsUserClosure(now, _lastKnownVisible);
            bool reopened = CadSectionTool.Core.PaletteHostPolicy.IsUserReopen(now, _lastKnownVisible);
            _lastKnownVisible = now;
            _wasVisible = now;
            _userClosed = closed;
            CadSectionTool.Utils.Logger.Info("工作台可见性由用户改变："
                + (closed ? "主动关闭；新建/切换文档不再自动弹出" : reopened ? "主动重新打开" : "未知变化"));
        }

        /// <summary>程序设置面板可见性，同时同步基准值，避免下次事件误判为用户操作。</summary>
        private static void SetPaletteVisible(bool value)
        {
            if (_paletteSet == null || _paletteSet.IsDisposed) return;
            _lastKnownVisible = value;
            _paletteSet.Visible = value;
        }

        /// <summary>
        /// V3.49.0 · DPI 变化时重建停靠宿主（治本 + 兜底共用的重建入口）。
        /// 复现"重启 CAD 后显示正常"：让 AutoCAD 按当前 DPI 全新创建 PaletteSet，
        /// 字体仍锁 96 基准像素、AutoScaleMode=None + 固定像素布局不变，
        /// 既消除运行期切缩放后的尺度失配，又不会让字体放大撑破容器（不挤成一坨）。
        /// 保留 _userClosed / _wasVisible 语义，尊重用户主动关闭与零文档隐藏。
        /// </summary>
        private static void RebuildForDpiChange()
        {
            if (!IsActive) return;
            long now = DateTime.UtcNow.Ticks;
            long throttle = TimeSpan.FromMilliseconds(
                CadSectionTool.Core.DpiFontPolicy.RebuildThrottleMs).Ticks;
            if (_lastDpiRebuildTicks > 0 && now - _lastDpiRebuildTicks < throttle) return;
            _lastDpiRebuildTicks = now;

            bool wasVisible = _paletteSet != null && !_paletteSet.IsDisposed && _paletteSet.Visible;
            bool userClosed = _userClosed;
            bool wasVisibleMem = _wasVisible;
            try
            {
                CadSectionTool.Utils.Logger.Info("检测到系统 DPI 变化，重建停靠宿主以对齐当前缩放");
                DisposeHostInstances();
                _userClosed = userClosed;
                _wasVisible = wasVisibleMem;
                if (!Ensure()) return;
                // Ensure 会重置 _userClosed/_wasVisible 为 false，这里恢复用户关闭/记忆语义。
                _userClosed = userClosed;
                _wasVisible = wasVisibleMem;
                SetPaletteVisible(!userClosed && wasVisible);
                if (!userClosed && wasVisible)
                {
                    try { _paletteSet.Activate(0); }
                    catch (System.Exception ex) { CadSectionTool.Utils.Logger.Debug("重建后激活面板失败：" + ex.Message); }
                }
                try { _view.FitToHostClientSize(_host.ClientSize); }
                catch (System.Exception ex) { CadSectionTool.Utils.Logger.Debug("重建后同步宿主尺寸失败：" + ex.Message); }
            }
            catch (System.Exception ex)
            {
                CadSectionTool.Utils.Logger.Error("DPI 变化重建停靠宿主失败", ex);
            }
        }

        /// <summary>V3.49.0 · 显示设置/DPI 变化系统事件（治本：不等下次命令即实时重建）。</summary>
        private static void OnDisplaySettingsChanged(object sender, EventArgs e)
        {
            try
            {
                if (!IsActive) return;
                int nowDpi = CurrentSystemDpi();
                if (!CadSectionTool.Core.DpiFontPolicy.DpiChanged(_createdDpi, nowDpi)) return;
                // 系统事件可能在非 UI 线程触发，跨线程时切回控件所在线程重建。
                if (_view != null && !_view.IsDisposed && _view.InvokeRequired)
                {
                    _view.BeginInvoke(new Action(RebuildForDpiChange));
                    return;
                }
                RebuildForDpiChange();
            }
            catch (System.Exception ex)
            {
                CadSectionTool.Utils.Logger.Debug("显示设置变化处理失败：" + ex.Message);
            }
        }

        /// <summary>显示可停靠工作台；false 表示调用方应回退独立窗体。</summary>
        public static bool Show()
        {
            try
            {
                // V3.49.0 · 轻量兜底：每次命令显示前比对 DPI，变化时先重建宿主，
                // 覆盖系统事件未触发或触发时序晚于命令的场景。
                if (IsActive && CadSectionTool.Core.DpiFontPolicy.DpiChanged(
                        _createdDpi, CurrentSystemDpi()))
                    RebuildForDpiChange();

                // C08 · 显式命令打开时给受控重试机会：失败次数未达上限且距上次失败超过窗口，
                // 才清除失败标记再试一次；达到上限则保持回退独立窗体，不反复崩溃。
                if (_creationFailed && CadSectionTool.Core.PaletteHostPolicy.ShouldRetryCreation(
                        _creationFailures, 0,
                        DateTime.UtcNow.Ticks - _lastCreationFailureTicks, 0))
                {
                    _creationFailed = false;
                }
                if (!Ensure()) return false;
                SyncUserChoice();
                int docs = AcadApp.DocumentManager.Count;
                // 命令显式打开面板：清除用户关闭标记，恢复默认可随文档显示。
                _userClosed = false;
                _wasVisible = true;
                SetPaletteVisible(CadSectionTool.Core.PaletteHostPolicy.VisibleForDocument(docs, true, false));
                try { _paletteSet.Activate(0); }
                catch (System.Exception ex) { CadSectionTool.Utils.Logger.Debug("激活可停靠面板失败：" + ex.Message); }
                // V3.39.1：激活后宿主客户区才最终确定，此处补一次同步，
                // 保证首次打开看到的就是完整布局，不靠用户手动拉伸面板。
                try { _view.FitToHostClientSize(_host.ClientSize); }
                catch (System.Exception ex) { CadSectionTool.Utils.Logger.Debug("同步宿主尺寸失败：" + ex.Message); }
                return true;
            }
            catch (System.Exception ex)
            {
                CadSectionTool.Utils.Logger.Error("显示可停靠工作台失败，回退独立窗体", ex);
                _creationFailures++;
                _lastCreationFailureTicks = DateTime.UtcNow.Ticks;
                _creationFailed = true;
                return false;
            }
        }

        private static void SubscribeDocumentEvents()
        {
            if (_subscribed) return;
            DocumentCollection dm = AcadApp.DocumentManager;
            dm.DocumentBecameCurrent += OnDocumentBecameCurrent;
            dm.DocumentCreated += OnDocumentCreated;
            dm.DocumentToBeDestroyed += OnDocumentToBeDestroyed;
            _subscribed = true;
            // V3.49.0 · 治本：订阅系统显示设置变化，运行期切缩放即重建宿主。
            if (!_dpiSubscribed)
            {
                SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
                _dpiSubscribed = true;
            }
        }

        private static void UnsubscribeDocumentEvents()
        {
            if (_subscribed)
            {
                try
                {
                    DocumentCollection dm = AcadApp.DocumentManager;
                    dm.DocumentBecameCurrent -= OnDocumentBecameCurrent;
                    dm.DocumentCreated -= OnDocumentCreated;
                    dm.DocumentToBeDestroyed -= OnDocumentToBeDestroyed;
                }
                catch (System.Exception ex) { CadSectionTool.Utils.Logger.Debug("卸载文档事件失败：" + ex.Message); }
                _subscribed = false;
            }
            if (_dpiSubscribed)
            {
                try { SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged; }
                catch (System.Exception ex) { CadSectionTool.Utils.Logger.Debug("卸载显示设置事件失败：" + ex.Message); }
                _dpiSubscribed = false;
            }
        }

        private static void OnDocumentToBeDestroyed(object sender, DocumentCollectionEventArgs e)
        {
            try
            {
                if (_paletteSet == null || _paletteSet.IsDisposed) return;
                SyncUserChoice();
                // 关闭最后一个文档时先记住可见性，再隐藏；重新开图时恢复。
                // 用户已主动关闭面板时不记忆为可见，避免新窗口打开后又弹出来。
                if (AcadApp.DocumentManager.Count <= 1)
                {
                    if (!_userClosed) _wasVisible = _paletteSet.Visible;
                    SetPaletteVisible(false);
                }
            }
            catch (System.Exception ex) { CadSectionTool.Utils.Logger.Debug("零文档状态处理失败：" + ex.Message); }
        }

        private static void OnDocumentCreated(object sender, DocumentCollectionEventArgs e)
        {
            try
            {
                if (_paletteSet == null || _paletteSet.IsDisposed) return;
                SyncUserChoice();
                SetPaletteVisible(CadSectionTool.Core.PaletteHostPolicy.VisibleForDocument(
                    AcadApp.DocumentManager.Count, _wasVisible, _userClosed));
            }
            catch (System.Exception ex) { CadSectionTool.Utils.Logger.Debug("新文档恢复面板失败：" + ex.Message); }
        }

        private static void OnDocumentBecameCurrent(object sender, DocumentCollectionEventArgs e)
        {
            try
            {
                // C05 · 文档切换即同步地质作用域（覆盖用户切图但未触发任何命令的场景）。
                // 放在面板可见性逻辑之前，保证地质数据与面板状态同批切换。
                CadSectionTool.Commands.SectionToolCommand.SyncGeologyScope(e.Document);
                if (_paletteSet == null || _paletteSet.IsDisposed) return;
                SyncUserChoice();
                int docs = e.Document == null ? 0 : AcadApp.DocumentManager.Count;
                SetPaletteVisible(CadSectionTool.Core.PaletteHostPolicy.VisibleForDocument(
                    docs, _wasVisible, _userClosed));
            }
            catch (System.Exception ex) { CadSectionTool.Utils.Logger.Debug("文档切换同步面板失败：" + ex.Message); }
        }

        /// <summary>插件卸载 / AutoCAD 关闭时彻底释放，避免残留事件引用与隐藏窗口。</summary>
        public static void Shutdown()
        {
            UnsubscribeDocumentEvents();
            DisposeHostInstances();
            _wasVisible = false;
            _userClosed = false;
            _lastKnownVisible = false;
            _creationFailed = false;
            _creationFailures = 0;
            _lastCreationFailureTicks = 0;
            _createdDpi = 0;
            _lastDpiRebuildTicks = 0;
        }
    }
}
