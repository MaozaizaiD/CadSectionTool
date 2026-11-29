using System;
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

        public void Initialize()
        {
            try
            {
                Editor ed = AcadApp.DocumentManager.MdiActiveDocument?.Editor;
                if (ed != null)
                {
                    ed.WriteMessage("\n[剖面工具] CAD剖面工具 v3.28.2 已加载（v2.7 最后成果 · QP 定稿链统一版 · 单一工作台）");
                    ed.WriteMessage("\n[剖面工具] QP / QPM / QPPAL / PM / SectionTool 均打开同一主面板，共用同一条 QP 定稿采集成图链");
                    // B2 · 命令按角色分组，日常入口与诊断命令不再平铺混列。
                    ed.WriteMessage("\n[剖面工具] " + CommandCatalog.DailyLine());
                    // V3.17.0：说明新的加载方式，避免用户仍按旧习惯每次手工 NETLOAD。
                    ed.WriteMessage("\n[剖面工具] 加载方式：bundle 安装到 ApplicationPlugins 后由 AutoCAD 自动扫描，"
                        + "输入 QP / QPPAL 按需载入；主工作台为可停靠面板，可拖到左右侧并自动隐藏。");
                }
            }
            catch (System.Exception ex) { Utils.Logger.Error("插件初始化提示失败", ex); }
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
            // V3.17.0：先释放可停靠工作台，再清理静态窗体与文档缓存。
            CadSectionTool.UI.MainPaletteHost.Shutdown();
            // 清理静态窗体、文档缓存与已关闭窗体的事件引用，避免卸载后残留窗口。
            CadSectionTool.Commands.SectionToolCommand.Shutdown();
        }

        private static void CreatePalette()
        {
            if (_palette != null && !_palette.IsDisposed) return;

            try
            {
                _palette = new PaletteSet(PaletteTitle)
                {
                    DockEnabled = (DockSides)((int)DockSides.Left + (int)DockSides.Right),
                    Style = PaletteSetStyles.NameEditable | PaletteSetStyles.ShowPropertiesMenu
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
