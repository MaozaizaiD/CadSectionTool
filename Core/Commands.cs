using System;
using System.Threading;
using System.Windows.Forms;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;
using Autodesk.AutoCAD.Runtime;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Windows;

[assembly: CommandClass(typeof(CadSectionTool.Core.Commands))]
// V3.17.0：显式声明扩展应用入口，AutoCAD 加载程序集时不再全类型扫描 IExtensionApplication。
[assembly: ExtensionApplication(typeof(CadSectionTool.Core.Commands))]

namespace CadSectionTool.Core
{
    public class Commands : IExtensionApplication
    {
        private static PaletteSet _palette;
        // A1 · 这是诊断面板，不是第二套日常工作台。参数与出图入口统一收敛到主面板 / 设置窗。
        private const string PaletteTitle = "剖面工具 · 诊断面板";

        // M5 · 防重复初始化：Autoloader + APPLOAD 启动组 + 手动 NETLOAD 三条加载路径
        // 可能令同一进程内的扩展入口被执行多次；用 Interlocked 保证加载提示只写一次。
        // 注意：这只能挡「二次 Initialize」，挡不住 CLR 层面的同名程序集重复加载异常
        // （那需要在部署侧保证单一加载源，已在安装脚本/清单中处理）。
        private static int _initializeGuard;

        // A2 · 进程级最后一道防线：只写日志，不吞异常、不重抛。
        // 注意：UnhandledException 无法阻止 AutoCAD 终止进程，只能保留可追溯证据。
        private static readonly UnhandledExceptionEventHandler _domainUnhandledHandler = OnDomainUnhandled;
        private static readonly ThreadExceptionEventHandler _threadExceptionHandler = OnThreadException;
        private static bool _crashHandlersAttached;

        // V3.40.0 / S-03 · 文档销毁时按稳定 DocId 清理会话/地质/缓存三处状态。
        // 事件在插件生命周期只订阅一次，退订成对；真正的清理逻辑在
        // SectionToolCommand.OnDocumentDestroyed（其判据由 CAD-free 单测覆盖）。
        private static readonly DocumentCollectionEventHandler _docDestroyedHandler = OnDocumentDestroyed;
        private static bool _docDestroyedAttached;

        private static void OnDocumentDestroyed(object sender, DocumentCollectionEventArgs e)
        {
            try
            {
                if (e == null || e.Document == null) return;
                CadSectionTool.Commands.SectionToolCommand.OnDocumentDestroyed(e.Document);
            }
            catch (System.Exception ex) { Utils.Logger.Error("文档销毁清理失败", ex); }
        }

        private static void AttachDocumentLifecycle()
        {
            if (_docDestroyedAttached) return;
            try
            {
                AcadApp.DocumentManager.DocumentToBeDestroyed += _docDestroyedHandler;
                _docDestroyedAttached = true;
            }
            catch (System.Exception ex) { Utils.Logger.Error("订阅文档销毁事件失败", ex); }
        }

        private static void DetachDocumentLifecycle()
        {
            if (!_docDestroyedAttached) return;
            try { AcadApp.DocumentManager.DocumentToBeDestroyed -= _docDestroyedHandler; }
            catch (System.Exception ex) { Utils.Logger.Error("退订文档销毁事件失败", ex); }
            finally { _docDestroyedAttached = false; }
        }

        private static void OnDomainUnhandled(object sender, UnhandledExceptionEventArgs e)
        {
            try
            {
                System.Exception ex = e != null ? e.ExceptionObject as System.Exception : null;
                Utils.Logger.Error("进程级兜底：AppDomain.UnhandledException（仅记录，不阻止退出）",
                    ex ?? new InvalidOperationException("ExceptionObject 不是 Exception"));
            }
            catch { /* 兜底处理器内不得再抛异常 */ }
        }

        private static void OnThreadException(object sender, ThreadExceptionEventArgs e)
        {
            try
            {
                Utils.Logger.Error("进程级兜底：Application.ThreadException（仅记录，不阻止后续处理）",
                    e != null ? e.Exception : new InvalidOperationException("ThreadExceptionEventArgs 为空"));
            }
            catch { /* 兜底处理器内不得再抛异常 */ }
        }

        private static void AttachCrashHandlers()
        {
            if (_crashHandlersAttached) return;
            try
            {
                AppDomain.CurrentDomain.UnhandledException += _domainUnhandledHandler;
                System.Windows.Forms.Application.ThreadException += _threadExceptionHandler;
                _crashHandlersAttached = true;
            }
            catch (System.Exception ex) { Utils.Logger.Error("安装进程级异常兜底失败", ex); }
        }

        private static void DetachCrashHandlers()
        {
            if (!_crashHandlersAttached) return;
            try
            {
                AppDomain.CurrentDomain.UnhandledException -= _domainUnhandledHandler;
                System.Windows.Forms.Application.ThreadException -= _threadExceptionHandler;
            }
            catch (System.Exception ex) { Utils.Logger.Error("卸载进程级异常兜底失败", ex); }
            finally { _crashHandlersAttached = false; }
        }

        public void Initialize()
        {
            if (System.Threading.Interlocked.Exchange(ref _initializeGuard, 1) != 0) return;
            // A2 · 先装兜底再执行任何初始化逻辑，保证初始化期异常也能留痕。
            AttachCrashHandlers();
            // V3.40.0 / S-03 · 订阅文档销毁事件，关闭/重开同名文件从空状态开始。
            AttachDocumentLifecycle();
            // H3 · 把设置保存失败报告器接到 AutoCAD 命令行（服务层保持 CAD-free）。
            CadSectionTool.Services.SettingsService.ErrorReporter =
                msg => CadSectionTool.UI.AcadDialogHelper.Error(msg);
            try
            {
                Editor ed = AcadApp.DocumentManager.MdiActiveDocument?.Editor;
                if (ed != null)
                {
                    ed.WriteMessage("\n[剖面工具] CAD剖面工具 v3.39.0.21 已加载（v2.7 最后成果 · QP 定稿链统一版 · 单一工作台）");
                    ed.WriteMessage("\n[剖面工具] QP / QPM / QPPAL / PM / SectionTool 均打开同一主面板，共用同一条 QP 定稿采集成图链");
                    // B2 · 命令按角色分组，日常入口与诊断命令不再平铺混列。
                    ed.WriteMessage("\n[剖面工具] " + CommandCatalog.DailyLine());
                    // V3.17.0：说明新的加载方式，避免用户仍按旧习惯每次手工 NETLOAD。
                    ed.WriteMessage("\n[剖面工具] 加载方式：bundle 安装到 ApplicationPlugins 后由 AutoCAD 自动扫描，"
                        + "输入 QP / QPPAL 按需载入；主工作台为可停靠面板，可拖到左右侧并自动隐藏。");
                }
            }
            catch (System.Exception ex) { Utils.Logger.Error("插件初始化提示失败", ex); }
            // P1 · 入口集成：Ribbon 不可用时静默跳过，不影响命令与工作台。
            RibbonIntegration.TryInstall();
        }

        public void Terminate()
        {
            try
            {
                if (_palette != null && !_palette.IsDisposed)
                {
                    _palette.Visible = false;
                    _palette.Dispose();
                }
            }
            catch (System.Exception ex) { Utils.Logger.Error("卸载面板失败", ex); }
            _palette = null;
            // P1 · 退订 Ribbon 延迟安装钩子，避免卸载后仍收到 Idle 事件。
            RibbonIntegration.Shutdown();
            // V3.17.0：先释放可停靠工作台，再清理静态窗体与文档缓存。
            CadSectionTool.UI.MainPaletteHost.Shutdown();
            // 清理静态窗体、文档缓存与已关闭窗体的事件引用，避免卸载后残留窗口。
            CadSectionTool.Commands.SectionToolCommand.Shutdown();
            // V3.40.0 / S-03 · 成对退订文档销毁事件。
            DetachDocumentLifecycle();
            // A2 · 卸载时成对退订，避免重复 NETLOAD 叠加处理器。
            DetachCrashHandlers();
            // M5 · 复位初始化闸门：允许同一进程内再次 NETLOAD 后重新给出加载提示。
            System.Threading.Interlocked.Exchange(ref _initializeGuard, 0);
        }

        private static void CreatePalette()
        {
            if (_palette != null && !_palette.IsDisposed) return;

            try
            {
                _palette = new PaletteSet(PaletteTitle)
                {
                    DockEnabled = (DockSides)((int)DockSides.Left + (int)DockSides.Right),
                    Style = PaletteSetStyles.NameEditable | PaletteSetStyles.ShowPropertiesMenu,
                    // H-1 · 诊断面板内容实际排布约 760×560；显式给足初始尺寸与下限，
                    // 避免默认 300×300 让多数按钮/参数区落在可视区外不可达。
                    Size = new System.Drawing.Size(820, 620),
                    MinimumSize = new System.Drawing.Size(760, 560)
                };

                var ctl = new ProfileToolControl();
                _palette.Add("诊断", ctl);
                _palette.Visible = false;
            }
            catch (System.Exception ex) { Utils.Logger.Error("创建工具面板失败", ex); }
        }

        /// <summary>
        /// A1 · 诊断面板主命令。只读诊断信息 + 测试入口，不再提供第二套可写参数区与直接出图。
        /// </summary>
        [CommandMethod("QPDIAG", CommandFlags.Modal)]
        public static void ShowDiagnosticPalette()
        {
            ShowPaletteCore();
        }

        /// <summary>兼容别名：旧脚本 / 旧习惯输入 QPTOOL 仍可打开，但归入诊断命令组。</summary>
        [CommandMethod("QPTOOL", CommandFlags.Modal)]
        public static void ShowProfileTool()
        {
            ShowPaletteCore();
        }

        private static void ShowPaletteCore()
        {
            try
            {
                // A3 · 诊断面板入口同样刷新外部配置变更。
                CadSectionTool.Services.SettingsService.Instance.ReloadIfChanged();
                CreatePalette();
                if (_palette != null)
                {
                    _palette.Visible = true;
                    try { _palette.Activate(0); }
                    catch (System.Exception ex) { Utils.Logger.Error("激活工具面板失败", ex); }
                }
            }
            catch (System.Exception ex)
            {
                Utils.ErrorHandler.HandleException(ex, "QPDIAG 显示诊断面板");
            }
        }
    }
}
