using System;

namespace CadSectionTool.Core
{
    /// <summary>
    /// 弹窗类别。主面板（DockableWorkbench）由 PaletteSet 承载，不属于弹窗，独占列表之外。
    /// ModelessWorkDialog = 自定义工作窗体（数据编辑/预览/设置/地质/批量等），非模态，CAD 绘图区保持可操作；
    /// SystemDialog = 系统通用对话框（文件选择/颜色等），短暂模态是操作系统标准行为；
    /// ProgressOverlay = 批处理进度窗（非模态，显示后直接驱动分步任务）。
    /// </summary>
    public enum PopupKind
    {
        DockableWorkbench = 0,
        ModalDialog = 1,
        SystemDialog = 2,
        ProgressOverlay = 3
    }

    /// <summary>一次弹窗显示决策的确定性结果（CAD-free，便于单测与 UI 共用）。</summary>
    public sealed class PopupModalDecision
    {
        public PopupKind Kind { get; set; }
        public bool UseModalHost { get; set; }
        public bool LockCadDrawing { get; set; }
        public bool RestoreFocusOnClose { get; set; }
        public bool DriveAfterShown { get; set; }
        public string Reason { get; set; }
    }

    /// <summary>
    /// 弹窗窗口管理策略的唯一 CAD-free 规则集。
    ///
    /// 需求（2026-12-11 用户最终确认）：所有自定义工作窗口打开期间，CAD 绘图区必须保持
    /// 完全可操作（选择/编辑/输入/命令），像主面板一样共存；窗口关闭后 CAD 继续正常工作。
    /// 这与 AutoCAD 原生 ShowModalDialog 的"独占锁绘图区"相反，因此自定义窗体改用
    /// ShowModelessDialog 显示。
    ///
    /// 设计要点：
    /// - 自定义工作窗体（数据编辑/预览/设置/地质/批量/进度）一律用 Application.ShowModelessDialog，
    ///   窗口以 CAD 主窗口为 owner 但不禁用主框架，用户可边看窗口边操作绘图区。
    /// - 系统通用对话框（Open/SaveFileDialog/ColorDialog）保持短暂停留的系统标准模态，
    ///   并显式传 CAD 主窗口 owner，避免 owner 为子控件导致的位置/焦点异常。
    /// - 批处理进度窗非模态显示后即可直接驱动分步任务（无需依赖 Shown + 嵌套消息循环）。
    /// - 非模态窗口关闭时通过 FormClosed 回调把结果（DialogResult/属性）交还业务，
    ///   并在回调里释放窗体资源。
    ///
    /// 本类只做确定性判定；真正的 AutoCAD 托管调用在 UI/AcadDialogHelper.cs。
    /// </summary>
    public static class WindowModalPolicy
    {
        /// <summary>
        /// 是否锁住 CAD 绘图区。系统对话框短暂模态会锁住绘图区；
        /// 主面板与所有自定义工作窗口都不锁（用户要求开着窗口仍能操作 CAD）。
        /// </summary>
        public static bool MustLockCad(PopupKind kind)
        {
            return kind == PopupKind.SystemDialog;
        }

        /// <summary>
        /// 是否走 AutoCAD 托管模态宿主。只有系统对话框走模态；
        /// 自定义工作窗口与进度窗走非模态（ShowModelessDialog）。
        /// </summary>
        public static bool UseModalHost(PopupKind kind)
        {
            return kind == PopupKind.SystemDialog;
        }

        /// <summary>
        /// 进度窗改用非模态后无需依赖 Shown 事件驱动；返回 false。
        /// 保留该方法供策略判定自洽与单测。
        /// </summary>
        public static bool NeedsDriveAfterShown(PopupKind kind)
        {
            return false;
        }

        /// <summary>
        /// 自定义工作窗口关闭后不再需要抢焦点（CAD 全程可操作，焦点本来就在用户手上）。
        /// 系统对话框关闭后归还绘图区焦点是 Win32 模态的默认行为，这里返回 false 交由系统处理。
        /// </summary>
        public static bool MustRestoreFocus(PopupKind kind)
        {
            return false;
        }

        /// <summary>
        /// 系统对话框必须显式指定 CAD 主窗口作为 owner（位置/焦点一致性）。
        /// 非模态自定义窗体由 ShowModelessDialog 自行以主窗口为 owner。
        /// </summary>
        public static bool NeedsExplicitCadOwner(PopupKind kind)
        {
            return kind == PopupKind.SystemDialog;
        }

        /// <summary>
        /// 拾取/编辑类交互（模板选区、逐点拾取）在非模态工作窗口内本就可直接进行——
        /// 用户可自由操作绘图区，无需 ShowUserInteraction 让渡。返回 true 表示允许。
        /// </summary>
        public static bool AllowScopedEditorInteraction(bool insideModalDialog)
        {
            return true;
        }

        public static PopupModalDecision Decide(PopupKind kind)
        {
            bool modal = UseModalHost(kind);
            bool lockCad = MustLockCad(kind);
            return new PopupModalDecision
            {
                Kind = kind,
                UseModalHost = modal,
                LockCadDrawing = lockCad,
                RestoreFocusOnClose = MustRestoreFocus(kind),
                DriveAfterShown = NeedsDriveAfterShown(kind),
                Reason = Describe(kind)
            };
        }

        public static string Describe(PopupKind kind)
        {
            switch (kind)
            {
                case PopupKind.DockableWorkbench: return "停靠工作台，与绘图区共存，不独占";
                case PopupKind.ModalDialog: return "自定义工作窗体，ShowModelessDialog 非模态显示，绘图区保持可操作";
                case PopupKind.SystemDialog: return "系统对话框，显式传 CAD 主窗口 owner，短暂模态";
                case PopupKind.ProgressOverlay: return "进度窗，非模态显示并直接驱动分步任务";
                default: return "未知弹窗类别";
            }
        }
    }
}
