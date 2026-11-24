using System;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using CadSectionTool.Core;

namespace CadSectionTool.Commands
{
    /// <summary>
    /// V3.12.0：QP / QPM 收敛为「唯一工作台」的别名入口。
    ///
    /// 旧实现在这两个命令里各自直接选线并采集：
    ///   · QP 另写一套曲线采样与方向判定，与主面板 ExtractProfileVertices 口径不同；
    ///   · QPM 命令行逐点拾取折线，主面板上根本没有对应入口；
    ///   · 两条链与面板各自回显设置、各自写缓存，用户实测「界面没有环环相扣」。
    ///
    /// 现在所有采集、预览、成图一律从 MainPaletteForm 发起：
    ///   · 选择已有线 / 曲线 → 面板【选择剖面线】；
    ///   · 逐点拾取折线     → 面板【未画剖面线？在图上逐点拾取折线（原 QPM）】；
    ///   · 同一份设置源、同一条定稿采集链、同一个成图入口。
    /// 本文件不再发起任何编辑器选线 / 取点交互，命令只负责把面板叫出来。
    /// </summary>
    public partial class SectionToolCommand
    {
        /// <summary>QP：打开唯一主面板，不再在命令行直接选线。</summary>
        [CommandMethod("QP", CommandFlags.Modal)]
        public void QuickProfile()
        {
            Document doc;
            if (!CadSectionTool.UI.AcadDialogHelper.TryGetActiveDocument(out doc))
            {
                CadSectionTool.UI.AcadDialogHelper.WarnNoDocument();
                return;
            }
            Editor ed = doc.Editor;
            try
            {
                ShowMainPaletteForm(doc, ed);
                ed.WriteMessage("\n[剖面工具] 请在主面板点【选择剖面线】开始；直线/多段线/圆弧/圆/椭圆/样条均在面板内拾取。");
                ed.WriteMessage("\n[剖面工具] 采集 → 预览 → 出图 → 后处理 由面板步骤链串联，命令行不再单独选线。");
            }
            catch (System.Exception ex)
            {
                Utils.ErrorHandler.HandleException(ex, "QP主面板入口");
                try { ed.WriteMessage("\n" + QpRuntimeProgress.Diagnose("QP", 0, 0)); }
                catch (System.Exception diagEx)
                { Utils.Logger.Debug("输出异常诊断失败：" + diagEx.Message); }
            }
        }

        /// <summary>QPM：打开唯一主面板，逐点拾取折线已搬到面板按钮。</summary>
        [CommandMethod("QPM", CommandFlags.Modal)]
        public void QuickProfileMulti()
        {
            Document doc;
            if (!CadSectionTool.UI.AcadDialogHelper.TryGetActiveDocument(out doc))
            {
                CadSectionTool.UI.AcadDialogHelper.WarnNoDocument();
                return;
            }
            Editor ed = doc.Editor;
            try
            {
                ShowMainPaletteForm(doc, ed);
                ed.WriteMessage("\n[剖面工具] 逐点拾取折线已搬到主面板（剖面生成步骤区第 2 个按钮），请在面板内操作。");
            }
            catch (System.Exception ex)
            {
                Utils.ErrorHandler.HandleException(ex, "QPM主面板入口");
            }
        }

        /// <summary>命令注册表自检：列出当前仍有效的命令。</summary>
        [CommandMethod("QPTST", CommandFlags.Modal)]
        public void QuickProfileTest()
        {
            try
            {
                Document doc;
                if (!CadSectionTool.UI.AcadDialogHelper.TryGetActiveDocument(out doc))
                {
                    CadSectionTool.UI.AcadDialogHelper.WarnNoDocument();
                    return;
                }
                Editor ed = doc.Editor;
                // V3.28.1：旧实现在这里写死 7 条命令并宣称「所有命令注册成功」，
                // 与 CommandCatalog 的 24 条真实注册命令对不上，排查时会被误导。
                // 改为输出同一份纯函数目录，并标注诊断命令角色。
                ed.WriteMessage("\n[剖面工具测试] ===== 命令注册测试（清单来自 CommandCatalog）=====");
                ed.WriteMessage("\n" + CommandCatalog.DailyLine());
                foreach (string c in CommandCatalog.All)
                    ed.WriteMessage("\n  " + c + (CommandCatalog.IsDiagnostic(c) ? "  [诊断]" : ""));
                ed.WriteMessage("\n[剖面工具测试] 清单共 " + CommandCatalog.All.Length +
                                " 条；与源码 CommandMethod 的一致性由离线门禁校验。");
            }
            catch (System.Exception ex)
            {
                Utils.ErrorHandler.HandleException(ex, "QPTST命令测试");
            }
        }
    }
}
