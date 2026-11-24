using System;
using System.Collections.Generic;
using System.Windows.Forms;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using CadSectionTool.Core;
using CadSectionTool.Services;
using CadSectionTool.Utils;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(CadSectionTool.Commands.FinalCommands))]

namespace CadSectionTool.Commands
{
    /// <summary>
    /// 定稿版（用户手册 v1.0，2026-06-29 首个正式版本）的唯一命令入口。
    /// 只注册手册 6.1 定义的 8 个命令：QPPAL / QP / QPM / QPREV / QPEDIT / QPGEN / QPS / TestTrans。
    /// 所有命令共用 Services.ProfileWorkflow 这一条采集与成图链，
    /// 不再注册 QPTOOL / PM / SectionTool / QPDEBUG / QPTST 等多代遗留入口。
    /// 同时承担 IExtensionApplication 的加载与卸载生命周期。
    /// </summary>
    public class FinalCommands : IExtensionApplication
    {
        private const string VersionText = "3.0.0";
        private static UI.MainPaletteForm _mainPalette;

        public void Initialize()
        {
            try
            {
                Editor ed = AcadApp.DocumentManager.MdiActiveDocument?.Editor;
                if (ed != null)
                {
                    ed.WriteMessage("\n[剖面工具] CAD剖面工具 v" + VersionText + " 定稿版已加载");
                    ed.WriteMessage("\n[剖面工具] QPPAL 主面板 | QP 直线剖面 | QPM 折线剖面 | QPEDIT 编辑数据");
                    ed.WriteMessage("\n[剖面工具] QPGEN 生成剖面图 | QPS 参数设置 | QPREV 反转方向");
                }
            }
            catch (System.Exception ex) { Logger.Error("插件初始化提示失败", ex); }
        }

        public void Terminate()
        {
            CloseMainPalette();
            ProfileSession.Shutdown();
        }

        private static void CloseMainPalette()
        {
            try
            {
                if (_mainPalette != null && !_mainPalette.IsDisposed)
                {
                    _mainPalette.Close();
                    _mainPalette.Dispose();
                }
            }
            catch (System.Exception ex) { Logger.Error("关闭主面板失败", ex); }
            _mainPalette = null;
        }

        private static bool RequireDocument(out Document doc, out Editor ed)
        {
            if (!UI.AcadDialogHelper.TryGetActiveDocument(out doc))
            {
                UI.AcadDialogHelper.WarnNoDocument();
                ed = null;
                return false;
            }
            ed = doc.Editor;
            return true;
        }

        /// <summary>显示/激活定稿版唯一主面板（非模态）。</summary>
        [CommandMethod("QPPAL", CommandFlags.Modal)]
        public void ShowMainPalette()
        {
            Document doc; Editor ed;
            if (!RequireDocument(out doc, out ed)) return;

            try
            {
                if (_mainPalette == null || _mainPalette.IsDisposed)
                {
                    _mainPalette = new UI.MainPaletteForm();
                    _mainPalette.FormClosed += (s, e) => { _mainPalette = null; };
                    UI.AcadDialogHelper.ShowModeless(_mainPalette);
                    ed.WriteMessage("\n[剖面工具] 主面板已显示。");
                }
                else
                {
                    UI.AcadDialogHelper.Activate(_mainPalette);
                    ed.WriteMessage("\n[剖面工具] 主面板已激活。");
                }
            }
            catch (System.Exception ex) { ErrorHandler.HandleException(ex, "QPPAL 主面板"); }
        }

        /// <summary>直线/已有曲线剖面：拾取实体 → 顶点 → 采集。</summary>
        [CommandMethod("QP", CommandFlags.Modal)]
        public void QuickProfile()
        {
            Document doc; Editor ed;
            if (!RequireDocument(out doc, out ed)) return;

            try
            {
                PromptEntityOptions peo = new PromptEntityOptions("\n请选择剖面线（直线 / 多段线 / 曲线）：");
                peo.SetRejectMessage("\n必须选择直线、多段线或曲线！");
                peo.AddAllowedClass(typeof(Line), true);
                peo.AddAllowedClass(typeof(Polyline), true);
                peo.AddAllowedClass(typeof(Polyline2d), true);
                peo.AddAllowedClass(typeof(Polyline3d), true);
                peo.AddAllowedClass(typeof(Arc), false);
                peo.AddAllowedClass(typeof(Circle), false);
                peo.AddAllowedClass(typeof(Spline), false);

                PromptEntityResult per = ed.GetEntity(peo);
                if (per.Status != PromptStatus.OK) return;

                List<Point3d> vertices;
                string error;
                if (!ProfileWorkflow.ExtractVertices(doc.Database, per.ObjectId,
                        SettingsService.Instance.Current.SamplePointsPerCurve,
                        out vertices, out error))
                {
                    ed.WriteMessage("\n[剖面工具] " + error);
                    return;
                }

                // 拾取点更靠近终点时反转，使里程方向符合用户视图习惯。
                if (vertices.Count >= 2)
                {
                    double toStart = per.PickedPoint.DistanceTo(vertices[0]);
                    double toEnd = per.PickedPoint.DistanceTo(vertices[vertices.Count - 1]);
                    if (toStart > toEnd) vertices.Reverse();
                }

                SectionData data;
                if (!ProfileWorkflow.Compute(doc, vertices, out data, out error))
                {
                    ed.WriteMessage("\n[剖面工具] " + error);
                    return;
                }

                ed.WriteMessage(string.Format(
                    "\n[剖面工具] 采集完成：{0} 个交点，高程 {1:F2} ~ {2:F2}；输入 QPEDIT 编辑、QPGEN 成图。",
                    data.PointCount, data.MinElevation, data.MaxElevation));
            }
            catch (System.Exception ex) { ErrorHandler.HandleException(ex, "QP 快速切剖面"); }
        }

        /// <summary>折线剖面：逐点拾取 → 采集。</summary>
        [CommandMethod("QPM", CommandFlags.Modal)]
        public void QuickProfileMulti()
        {
            Document doc; Editor ed;
            if (!RequireDocument(out doc, out ed)) return;

            try
            {
                List<Point3d> vertices = new List<Point3d>();
                PromptPointResult first = ed.GetPoint(new PromptPointOptions("\n请指定剖面线起点："));
                if (first.Status != PromptStatus.OK) return;
                vertices.Add(first.Value);

                while (true)
                {
                    PromptPointOptions next = new PromptPointOptions(
                        string.Format("\n指定下一点（回车完成 / ESC 取消）<第 {0} 点>：", vertices.Count + 1));
                    next.AllowNone = true;
                    next.UseBasePoint = true;
                    next.BasePoint = vertices[vertices.Count - 1];
                    PromptPointResult r = ed.GetPoint(next);
                    if (r.Status == PromptStatus.None || r.Status == PromptStatus.Cancel) break;
                    if (r.Status == PromptStatus.OK) vertices.Add(r.Value);
                }

                if (vertices.Count < 2)
                {
                    ed.WriteMessage("\n[剖面工具] 至少需要 2 个点才能定义剖面线。");
                    return;
                }

                SectionData data;
                string error;
                if (!ProfileWorkflow.Compute(doc, vertices, out data, out error))
                {
                    ed.WriteMessage("\n[剖面工具] " + error);
                    return;
                }

                ed.WriteMessage(string.Format(
                    "\n[剖面工具] 采集完成：{0} 个交点，高程 {1:F2} ~ {2:F2}；输入 QPEDIT 编辑、QPGEN 成图。",
                    data.PointCount, data.MinElevation, data.MaxElevation));
            }
            catch (System.Exception ex) { ErrorHandler.HandleException(ex, "QPM 折线剖面"); }
        }

        /// <summary>反转当前剖面方向。</summary>
        [CommandMethod("QPREV", CommandFlags.Modal)]
        public void ReverseProfile()
        {
            Document doc; Editor ed;
            if (!RequireDocument(out doc, out ed)) return;

            try
            {
                SectionData current = ProfileSession.Get(doc);
                if (current == null)
                {
                    ed.WriteMessage("\n[剖面工具] 当前没有剖面数据，请先用 QP 或 QPM 采集。");
                    return;
                }
                current.Reverse();
                ProfileSession.Save(doc, current);
                ed.WriteMessage("\n[剖面工具] 剖面方向已反转（原起点现为终点）。");
            }
            catch (System.Exception ex) { ErrorHandler.HandleException(ex, "QPREV 剖面反向"); }
        }

        /// <summary>打开定稿版唯一数据编辑窗体；取消不写回。</summary>
        [CommandMethod("QPEDIT", CommandFlags.Modal)]
        public void EditProfileData()
        {
            Document doc; Editor ed;
            if (!RequireDocument(out doc, out ed)) return;

            try
            {
                SectionData current = ProfileSession.Get(doc);
                if (current == null || current.PointCount == 0)
                {
                    ed.WriteMessage("\n[剖面工具] 当前没有交点数据，请先用 QP 或 QPM 采集。");
                    return;
                }

                using (UI.ProfileDataEditorForm dlg = new UI.ProfileDataEditorForm(current))
                {
                    if (UI.AcadDialogHelper.ShowModal(dlg) == DialogResult.OK && dlg.Confirmed)
                    {
                        ProfileSession.Save(doc, dlg.ResultData);
                        ed.WriteMessage("\n[剖面工具] 数据已更新，当前 " + dlg.ResultData.PointCount + " 个交点。");
                    }
                    else
                    {
                        ed.WriteMessage("\n[剖面工具] 已取消编辑，数据未修改。");
                    }
                }
            }
            catch (System.Exception ex) { ErrorHandler.HandleException(ex, "QPEDIT 数据编辑"); }
        }

        /// <summary>指定插入点并生成剖面图。</summary>
        [CommandMethod("QPGEN", CommandFlags.Modal)]
        public void GenerateProfileDrawing()
        {
            Document doc; Editor ed;
            if (!RequireDocument(out doc, out ed)) return;

            try
            {
                SectionData current = ProfileSession.Get(doc);
                if (current == null || current.PointCount < 2)
                {
                    ed.WriteMessage("\n[剖面工具] 当前没有有效的剖面数据，请先用 QP 或 QPM 采集。");
                    return;
                }

                PromptPointOptions ppo = new PromptPointOptions("\n请指定剖面图插入位置（左下角点）：");
                ppo.AllowNone = false;
                PromptPointResult ppr = ed.GetPoint(ppo);
                if (ppr.Status != PromptStatus.OK) return;

                string message;
                bool ok = ProfileWorkflow.Draw(doc, ppr.Value, out message);
                ed.WriteMessage("\n[剖面工具] " + message);
                if (!ok) Logger.Warning("QPGEN 未完成：" + message);
            }
            catch (System.Exception ex) { ErrorHandler.HandleException(ex, "QPGEN 生成剖面图"); }
        }

        /// <summary>参数设置；设置窗体使用草稿副本，取消不污染全局配置。</summary>
        [CommandMethod("QPS", CommandFlags.Modal)]
        public void ProfileSettings()
        {
            Document doc; Editor ed;
            if (!RequireDocument(out doc, out ed)) return;

            try
            {
                using (UI.SettingsForm dlg = new UI.SettingsForm(doc))
                {
                    if (UI.AcadDialogHelper.ShowModal(dlg) == DialogResult.OK)
                        ed.WriteMessage("\n[剖面工具] 设置已保存。");
                    else
                        ed.WriteMessage("\n[剖面工具] 已取消设置，配置未修改。");
                }
            }
            catch (System.Exception ex) { ErrorHandler.HandleException(ex, "QPS 参数设置"); }
        }

        /// <summary>手册 6.1 保留的加载自检命令：验证事务可正常开启与提交。</summary>
        [CommandMethod("TestTrans", CommandFlags.Modal)]
        public void TestTransaction()
        {
            Document doc; Editor ed;
            if (!RequireDocument(out doc, out ed)) return;

            try
            {
                bool ok = TransactionHelper.ExecuteInTransaction(doc.Database, (tr, database) =>
                {
                    ObjectId modelSpaceId = SymbolUtilityServices.GetBlockModelSpaceId(database);
                    return modelSpaceId != ObjectId.Null;
                });
                ed.WriteMessage("\n[剖面工具] 事务测试：" + (ok ? "通过，插件已正确加载。" : "失败。"));
            }
            catch (System.Exception ex) { ErrorHandler.HandleException(ex, "TestTrans 事务测试"); }
        }
    }
}
