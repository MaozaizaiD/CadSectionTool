using System;
using System.Drawing;
using System.Windows.Forms;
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
        private static bool _wasVisible;
        private static bool _subscribed;

        /// <summary>总阀门：置 false 可强制回到独立窗体，重编译即生效。</summary>
        public static bool DockableEnabled = true;

        public static bool IsActive
        {
            get
            {
                return _paletteSet != null && !_paletteSet.IsDisposed &&
                       _view != null && !_view.IsDisposed;
            }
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
                    BackColor = SystemColors.Control,
                    Margin = Padding.Empty
                };
                _host.Controls.Add(_view);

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

                SubscribeDocumentEvents();
                return true;
            }
            catch (System.Exception ex)
            {
                CadSectionTool.Utils.Logger.Error("创建可停靠工作台失败，回退独立窗体", ex);
                try { if (_view != null) _view.Dispose(); }
                catch (System.Exception cleanupEx) { CadSectionTool.Utils.Logger.Debug("清理工作台窗体失败：" + cleanupEx.Message); }
                try { if (_host != null) _host.Dispose(); }
                catch (System.Exception cleanupEx) { CadSectionTool.Utils.Logger.Debug("清理承载控件失败：" + cleanupEx.Message); }
                try { if (_paletteSet != null) _paletteSet.Dispose(); }
                catch (System.Exception cleanupEx) { CadSectionTool.Utils.Logger.Debug("清理可停靠面板失败：" + cleanupEx.Message); }
                _view = null;
                _host = null;
                _paletteSet = null;
                _creationFailed = true;
                return false;
            }
        }

        /// <summary>显示可停靠工作台；false 表示调用方应回退独立窗体。</summary>
        public static bool Show()
        {
            try
            {
                if (!Ensure()) return false;
                int docs = AcadApp.DocumentManager.Count;
                _paletteSet.Visible = CadSectionTool.Core.PaletteHostPolicy.VisibleForDocument(docs, true);
                _wasVisible = true;
                try { _paletteSet.Activate(0); }
                catch (System.Exception ex) { CadSectionTool.Utils.Logger.Debug("激活可停靠面板失败：" + ex.Message); }
                return true;
            }
            catch (System.Exception ex)
            {
                CadSectionTool.Utils.Logger.Error("显示可停靠工作台失败，回退独立窗体", ex);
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
        }

        private static void UnsubscribeDocumentEvents()
        {
            if (!_subscribed) return;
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

        private static void OnDocumentToBeDestroyed(object sender, DocumentCollectionEventArgs e)
        {
            try
            {
                if (_paletteSet == null || _paletteSet.IsDisposed) return;
                // 关闭最后一个文档时先记住可见性，再隐藏；重新开图时恢复。
                if (AcadApp.DocumentManager.Count <= 1)
                {
                    _wasVisible = _paletteSet.Visible;
                    _paletteSet.Visible = false;
                }
            }
            catch (System.Exception ex) { CadSectionTool.Utils.Logger.Debug("零文档状态处理失败：" + ex.Message); }
        }

        private static void OnDocumentCreated(object sender, DocumentCollectionEventArgs e)
        {
            try
            {
                if (_paletteSet == null || _paletteSet.IsDisposed) return;
                _paletteSet.Visible = CadSectionTool.Core.PaletteHostPolicy.VisibleForDocument(
                    AcadApp.DocumentManager.Count, _wasVisible);
            }
            catch (System.Exception ex) { CadSectionTool.Utils.Logger.Debug("新文档恢复面板失败：" + ex.Message); }
        }

        private static void OnDocumentBecameCurrent(object sender, DocumentCollectionEventArgs e)
        {
            try
            {
                if (_paletteSet == null || _paletteSet.IsDisposed) return;
                int docs = e.Document == null ? 0 : AcadApp.DocumentManager.Count;
                _paletteSet.Visible = CadSectionTool.Core.PaletteHostPolicy.VisibleForDocument(docs, _wasVisible);
            }
            catch (System.Exception ex) { CadSectionTool.Utils.Logger.Debug("文档切换同步面板失败：" + ex.Message); }
        }

        /// <summary>插件卸载 / AutoCAD 关闭时彻底释放，避免残留事件引用与隐藏窗口。</summary>
        public static void Shutdown()
        {
            UnsubscribeDocumentEvents();
            try
            {
                if (_paletteSet != null && !_paletteSet.IsDisposed)
                {
                    _paletteSet.Visible = false;
                    _paletteSet.Dispose();
                }
            }
            catch (System.Exception ex) { CadSectionTool.Utils.Logger.Debug("释放可停靠面板失败：" + ex.Message); }
            try
            {
                if (_view != null && !_view.IsDisposed)
                {
                    _view.Close();
                    _view.Dispose();
                }
                if (_host != null && !_host.IsDisposed) _host.Dispose();
            }
            catch (System.Exception ex) { CadSectionTool.Utils.Logger.Debug("释放工作台窗体失败：" + ex.Message); }
            _paletteSet = null;
            _host = null;
            _view = null;
            _wasVisible = false;
            _creationFailed = false;
        }
    }
}
