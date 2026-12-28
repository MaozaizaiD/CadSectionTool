using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text;
using System.Threading;
using System.Runtime.CompilerServices;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Colors;
using CadSectionTool.Core;
using CadSectionTool.Models;

[assembly: CommandClass(typeof(CadSectionTool.Commands.SectionToolCommand))]

// 命令类所在命名空间
namespace CadSectionTool.Commands
{
    /// <summary>
    /// 剖面工具主命令类
    /// 包含所有用户可调用的CAD命令入口
    /// </summary>
    public partial class SectionToolCommand
    {
        /// <summary>
        /// 主命令：SectionTool
        /// 启动剖面工具，显示欢迎信息
        /// </summary>
        [CommandMethod("SectionTool", CommandFlags.Modal)]
        public void SectionToolMain()
        {
            ShowSectionMainForm();
        }

        /// <summary>
        /// 命令：QPREV（QuickProfileReverse）
        /// 反转当前剖面的方向
        /// </summary>
        [CommandMethod("QPREV", CommandFlags.Modal)]
        public void ReverseProfile()
        {
            Document doc;
            if (!UI.AcadDialogHelper.TryGetActiveDocument(out doc))
            {
                UI.AcadDialogHelper.WarnNoDocument();
                return;
            }
            Editor ed = doc.Editor;

            try
            {
                SectionData currentData = GetCurrentSectionData(doc);
                if (currentData == null)
                {
                    ed.WriteMessage(UiNoticeText.NoProfileLineForCommand);
                    return;
                }

                currentData.Reverse();
                SaveCurrentSectionData(doc, currentData);

                ed.WriteMessage($"\n[剖面工具] 剖面方向已反转。");
                ed.WriteMessage($"\n       原起点现变为终点，终点变为起点。");
            }
            catch (System.Exception ex)
            {
                Utils.ErrorHandler.HandleException(ex, "QPREV剖面反向");
            }
        }

        /// <summary>
        /// 命令：QPLEN（QuickProfileLength）
        /// 查询剖面线长度信息
        /// </summary>
        [CommandMethod("QPLEN", CommandFlags.Modal)]
        public void QueryProfileLength()
        {
            Document doc;
            if (!UI.AcadDialogHelper.TryGetActiveDocument(out doc))
            {
                UI.AcadDialogHelper.WarnNoDocument();
                return;
            }
            Editor ed = doc.Editor;

            try
            {
                SectionData currentData = GetCurrentSectionData(doc);
                if (currentData == null)
                {
                    ed.WriteMessage(UiNoticeText.NoProfileLineForCommand);
                    return;
                }

                ed.WriteMessage("\n[剖面工具] ===== 剖面线长度查询 =====");
                ed.WriteMessage($"\n       顶点数：{currentData.ProfileVertices.Count}");
                ed.WriteMessage($"\n       线段数：{currentData.SegmentCount}");
                ed.WriteMessage($"\n       总长度：{currentData.TotalLength:F3} 图面单位");

                if (currentData.Segments != null)
                {
                    ed.WriteMessage("\n       各段长度：");
                    for (int i = 0; i < currentData.Segments.Count; i++)
                    {
                        var seg = currentData.Segments[i];
                        ed.WriteMessage($"\n         段{i + 1}: {seg.Length:F3}");
                    }
                }

                if (currentData.PointCount > 0)
                {
                    ed.WriteMessage($"\n       交点数：{currentData.PointCount}");
                    ed.WriteMessage($"\n       采样间距：{(currentData.TotalLength / currentData.PointCount):F3}（平均）");
                }

                ed.WriteMessage("\n[剖面工具] ==========================\n");
            }
            catch (System.Exception ex)
            {
                Utils.ErrorHandler.HandleException(ex, "QPLEN长度查询");
            }
        }

        /// <summary>
        /// 命令：QPCHECK（QuickProfileCheck）
        /// 检测数值异常（高程突变、重复点等）
        /// </summary>
        [CommandMethod("QPCHECK", CommandFlags.Modal)]
        public void CheckProfileData()
        {
            Document doc;
            if (!UI.AcadDialogHelper.TryGetActiveDocument(out doc))
            {
                UI.AcadDialogHelper.WarnNoDocument();
                return;
            }
            Editor ed = doc.Editor;

            try
            {
                SectionData currentData = GetCurrentSectionData(doc);
                if (currentData == null)
                {
                    ed.WriteMessage(UiNoticeText.NoDataForCommand("QP"));
                    return;
                }

                if (currentData.PointCount == 0)
                {
                    ed.WriteMessage(UiNoticeText.CommandPrefix + UiNoticeText.NoIntersection("检测"));
                    return;
                }

                // V3.1.1：QPCHECK 不再是「只查数值异常、只有命令行输出」的孤立命令，
                // 统一走出图前同一份体检单（冻结层 / 缺测段 / 重复点 / 零高程 / UCS 偏移 +
                // 原有高程突变与点序检查），可双击定位、可导出 CSV。
                Utils.QpProfileOptions checkOptions =
                    Utils.QpProfileOptions.FromSettings(CadSectionTool.Services.SettingsService.Instance.Current);
                string csvPath;
                QpPreflightGate.ShowReport(currentData, checkOptions, out csvPath);
                if (!string.IsNullOrEmpty(csvPath))
                    ed.WriteMessage(UiNoticeText.CommandPrefix + UiNoticeText.PreflightExported(csvPath));
            }
            catch (System.Exception ex)
            {
                Utils.ErrorHandler.HandleException(ex, "QPCHECK数据检测");
            }
        }

        /// <summary>
        /// 命令：QPEDIT（QuickProfileEditor）
        /// 打开交点数据编辑窗口
        /// </summary>
        [CommandMethod("QPEDIT", CommandFlags.Modal)]
        public void EditProfileData()
        {
            Document doc;
            if (!UI.AcadDialogHelper.TryGetActiveDocument(out doc))
            {
                UI.AcadDialogHelper.WarnNoDocument();
                return;
            }
            Editor ed = doc.Editor;

            try
            {
                SectionData currentData = GetCurrentSectionData(doc);
                if (currentData == null)
                {
                    ed.WriteMessage(UiNoticeText.NoDataForCommand("QP"));
                    return;
                }

                if (currentData.PointCount == 0)
                {
                    ed.WriteMessage(UiNoticeText.CommandPrefix + UiNoticeText.NoIntersection("编辑"));
                    return;
                }

                ed.WriteMessage("\n[剖面工具] 打开数据编辑窗口...");

                // 非模态工作窗口：QPEDIT 打开期间 CAD 绘图区保持可操作。
                // 关闭回调里读结果（窗体对象关闭后属性仍可读），并显式释放资源。
                UI.ProfileDataEditorForm dlg = new UI.ProfileDataEditorForm(currentData);
                UI.AcadDialogHelper.ShowModelessSingleton(dlg, () =>
                {
                    if (dlg.DialogResult == System.Windows.Forms.DialogResult.OK && dlg.Confirmed)
                    {
                        SaveCurrentSectionData(doc, dlg.ResultData);
                        ed.WriteMessage($"\n[剖面工具] 数据已更新，当前 {dlg.ResultData.PointCount} 个交点。");
                    }
                    else
                    {
                        ed.WriteMessage(UiNoticeText.CommandPrefix + UiNoticeText.Cancelled);
                    }
                    dlg.Dispose();
                });
            }
            catch (System.Exception ex)
            {
                Utils.ErrorHandler.HandleException(ex, "QPEDIT数据编辑");
            }
        }

        [CommandMethod("QPGEN", CommandFlags.Modal)]
        public void GenerateProfileDrawing()
        {
            Document doc;
            if (!UI.AcadDialogHelper.TryGetActiveDocument(out doc))
            {
                UI.AcadDialogHelper.WarnNoDocument();
                return;
            }
            Editor ed = doc.Editor;

            try
            {
                SectionData currentData = GetCurrentSectionData(doc);
                if (currentData == null || currentData.PointCount < 2)
                {
                    ed.WriteMessage(UiNoticeText.NoDataForCommand("QP"));
                    return;
                }

                ed.WriteMessage("\n[剖面工具] ===== 生成剖面图 =====");

                // R2 · 主路径默认手动指定插入点；只有设置项显式勾选自动落点才取视图中心。
                // QPGENA 仍始终自动，作为脚本/自动化稳定入口。
                int mode = CadSectionTool.Services.SettingsService.Instance.Current.InsertPointMode;
                Point3d insertPt;
                if (CadSectionTool.Core.InsertionPointPolicy.ShouldPrompt(mode))
                {
                    PromptPointOptions ppo = new PromptPointOptions("\n请指定剖面图插入位置（左下角点）: ");
                    ppo.AllowNone = true;
                    ppo.UseBasePoint = false;
                    PromptPointResult ppr = ed.GetPoint(ppo);
                    if (ppr.Status != PromptStatus.OK)
                    {
                        ed.WriteMessage(UiNoticeText.CommandPrefix + UiNoticeText.Cancelled);
                        return;
                    }
                    insertPt = ppr.Value;
                }
                else
                {
                    // V3.51.0 · CenterPoint 是 DCS，需加回 Target 才是真实视图中心 WCS
                    // （否则 Target 非零图上自动落点偏移一个 Target）。
                    ViewTableRecord autoView = ed.GetCurrentView();
                    double wcsX, wcsY;
                    PlanViewDcs.ToWcs(autoView.CenterPoint.X, autoView.CenterPoint.Y,
                        autoView.Target.X, autoView.Target.Y, out wcsX, out wcsY);
                    insertPt = new Point3d(wcsX, wcsY, 0.0);
                    ed.WriteMessage("\n[剖面工具] 当前为自动落点：视图中心（可在更多设置切回手动）。");
                }

                DrawProfileAt(doc, ed, currentData, insertPt);
            }
            catch (System.Exception ex)
            {
                Utils.ErrorHandler.HandleException(ex, "QPGEN生成剖面图");
            }
        }

        /// <summary>
        /// P1/R2 · 非交互成图：插入点直接取当前视图中心，不进入 ed.GetPoint 提示。
        /// 自动化真机实测 / 批量脚本用这条命令，彻底消除"请指定插入位置"卡住、
        /// 需要人工补点的问题。QPGEN 默认也走同一自动口径，手动拾取由设置项显式开启。
        /// </summary>
        [CommandMethod("QPGENA", CommandFlags.Modal)]
        public void GenerateProfileDrawingAuto()
        {
            Document doc;
            if (!UI.AcadDialogHelper.TryGetActiveDocument(out doc))
            {
                UI.AcadDialogHelper.WarnNoDocument();
                return;
            }
            Editor ed = doc.Editor;
            try
            {
                SectionData currentData = GetCurrentSectionData(doc);
                if (currentData == null || currentData.PointCount < 2)
                {
                    ed.WriteMessage(UiNoticeText.NoDataForCommand("QP"));
                    return;
                }
                // V3.51.0 · CenterPoint 是 DCS，加回 Target 还原真实视图中心 WCS。
                ViewTableRecord autoView = ed.GetCurrentView();
                double wcsX, wcsY;
                PlanViewDcs.ToWcs(autoView.CenterPoint.X, autoView.CenterPoint.Y,
                    autoView.Target.X, autoView.Target.Y, out wcsX, out wcsY);
                Point3d insertPt = new Point3d(wcsX, wcsY, 0.0);
                ed.WriteMessage("\n[剖面工具] ===== 自动成图（QPGENA，插入点 = 视图中心）=====");
                DrawProfileAt(doc, ed, currentData, insertPt);
            }
            catch (System.Exception ex)
            {
                Utils.ErrorHandler.HandleException(ex, "QPGENA自动成图");
            }
        }

        /// <summary>QPGEN / QPGENA 共用的落图链路，保证两条命令出图结果同源。</summary>
        private void DrawProfileAt(Document doc, Editor ed, SectionData currentData, Point3d insertPt)
        {
            ed.WriteMessage("\n[剖面工具] 正在生成剖面图（QP 定稿链）...");
            string genMsg;
            bool success = QpProfileEngine.Draw(doc, currentData, insertPt,
                Utils.QpProfileOptions.FromSettings(CadSectionTool.Services.SettingsService.Instance.Current), out genMsg);

            ed.WriteMessage("\n[剖面工具] " + genMsg);
            if (success)
            {
                ed.WriteMessage($"\n       插入位置：({insertPt.X:F2}, {insertPt.Y:F2})");
                ed.WriteMessage($"\n       交点数量：{currentData.PointCount} 个");
                ed.WriteMessage("\n");
            }
            else
            {
                ed.WriteMessage("\n[剖面工具] 剖面图生成失败，事务已回滚。");
            }
        }

        /// <summary>
        /// 命令：QPS（QuickProfileSettings）
        /// 剖面参数设置
        /// </summary>
        /// <summary>
        /// 命令：QPSTYLE（V3.2.0）
        /// 图式模板导入 / 导出 / 恢复默认。导出前先校验图式，导入失败不改动全局设置。
        /// </summary>
        /// <summary>
        /// 命令：QPSHEET（V3.3.1）
        /// A3 分幅排版方案 + 特殊土层图例清单 + 标注避让自检结果。
        /// 输出的是可执行的排版方案（图号连续），不直接改动图纸实体。
        /// </summary>
        /// <summary>命令：QPIMPORT（V3.4.0）导入勘探数据 CSV，列按别名映射，缺列给可读报告。</summary>
        [CommandMethod("QPIMPORT", CommandFlags.Modal)]
        public void ImportSectionCsv()
        {
            Document doc;
            if (!UI.AcadDialogHelper.TryGetActiveDocument(out doc))
            { UI.AcadDialogHelper.WarnNoDocument(); return; }
            Editor ed = doc.Editor;
            try
            {
                using (System.Windows.Forms.OpenFileDialog dlg = new System.Windows.Forms.OpenFileDialog())
                {
                    dlg.Filter = "CSV 文件 (*.csv)|*.csv";
                    if (UI.AcadDialogHelper.ShowSystemDialog(dlg, null) != System.Windows.Forms.DialogResult.OK) return;
                    Services.ImportReport report;
                    string msg;
                    if (!Services.CsvImportService.TryLoad(dlg.FileName, out report, out msg))
                    { UI.AcadDialogHelper.Error(msg); return; }
                    ed.WriteMessage("\n[剖面工具] " + report.ToReportText());
                    if (report.Rows.Count == 0) return;

                    // 第1轮修复 S1/M1（V3.39.0.6）：
                    // M1 · 导出时 QPEXPORT 写了「点类 / 高程来源 / 0值标记」三列，导入却全部丢弃、
                    //       一律降成 Terrain，导出→导入不再幂等。这里按同名列显式回填：
                    //       点类中文名用 PointClassText 的读写语义还原；0值标记还原 HasElevationValue；
                    //       高程来源字符串回填 LabelSource（供逐实体验证 / 再次导出）。
                    // S1 · 旧实现只 AddPoint、不设 ProfileVertices，AtCoords 为空 → 成图器
                    //       totalLen=0 → IsInside 把所有点判为越界 → 出空白图却 return true 报成功。
                    //       这里按里程重建一条水平「虚拟剖面线」，让 TotalLength 与点里程同口径；
                    //       长度取最大里程，末端点落在 [0,L] 闭区间内（ProfileRangePolicy 含容差）。
                    SectionData imported = new SectionData();
                    double maxMileage = 0;
                    for (int i = 0; i < report.Rows.Count; i++)
                    {
                        Services.ImportRow row = report.Rows[i];
                        double m = row.Mileage;
                        if (double.IsNaN(m) || double.IsInfinity(m)) continue;
                        if (m > maxMileage) maxMileage = m;
                        SectionPoint point = new SectionPoint
                        {
                            Distance = m,
                            Elevation = row.Elevation,
                            PointLabel = row.BoreholeId ?? "",
                            ContourHandle = "CSV:" + (i + 1).ToString()
                        };
                        // M1：点类中文名 → 枚举；空/未知回落 Terrain，避免 CSV 手写脏值把点变成「无效点」。
                        string cls = (row.PointClass ?? "").Trim();
                        if (cls.Length == 0) cls = Utils.UiInteractionRules.PointClassLabels[0];
                        point.PointClassText = cls;
                        // M1：0值高程标记还原；未带该列的旧 CSV 默认 false（=有真实高程值），与出厂默认一致。
                        point.HasElevationValue = !row.IsZeroElevation;
                        point.LabelSource = row.ElevationSource ?? "";
                        // V3.39.0.11：CSV「所在图层」列回填 ContourLayer（物理来源）。
                        // 旧 6 列 CSV 该列为空，回读后交点表显示占位「—」，不再整列空白。
                        point.ContourLayer = row.LayerName ?? "";
                        imported.AddPoint(point);
                    }
                    // S1：以最大里程构造水平剖面线，RebuildSegments 会把 TotalLength 设为同一里程，
                    // 成图器据此算出 totalLen>0，导入点全部通过 [0,L] 过滤，不再出空白图。
                    if (maxMileage > 0)
                    {
                        imported.ProfileVertices = new List<Autodesk.AutoCAD.Geometry.Point3d>
                        {
                            new Autodesk.AutoCAD.Geometry.Point3d(0, 0, 0),
                            new Autodesk.AutoCAD.Geometry.Point3d(maxMileage, 0, 0)
                        };
                    }
                    SaveCurrentSectionData(doc, imported);
                    ed.WriteMessage("\n[剖面工具] 已缓存 " + imported.PointCount.ToString() +
                                    " 个导入点，可用 QPGEN 出图或 QPEDIT 修正。");
                }
            }
            catch (System.Exception ex) { Utils.ErrorHandler.HandleException(ex, "QPIMPORT导入CSV"); }
        }

        /// <summary>命令：QPEXPORT 把当前剖面点导出为可再导入的 CSV。</summary>
        [CommandMethod("QPEXPORT", CommandFlags.Modal)]
        public void ExportSectionCsv()
        {
            Document doc;
            if (!UI.AcadDialogHelper.TryGetActiveDocument(out doc))
            { UI.AcadDialogHelper.WarnNoDocument(); return; }
            Editor ed = doc.Editor;
            try
            {
                SectionData data = GetCurrentSectionData(doc);
                if (data == null || data.PointCount == 0)
                { ed.WriteMessage(UiNoticeText.NoDataForExport); return; }
                List<Services.ImportRow> rows =
                    new List<Services.ImportRow>();
                for (int i = 0; i < data.Points.Count; i++)
                    rows.Add(new Services.ImportRow
                    {
                        Mileage = data.Points[i].Distance,
                        Elevation = data.Points[i].Elevation,
                        BoreholeId = data.Points[i].PointLabel ?? "",
                        // V3.6.1：导出三列取证列，0 值高程点与真实高程点可逐行区分。
                        PointClass = data.Points[i].PointClassText ?? "",
                        ElevationSource = data.Points[i].LabelSource ?? "",
                        IsZeroElevation = !data.Points[i].HasElevationValue,
                        // V3.39.0.11：导出物理来源图层，与导入回填形成双向往返。
                        LayerName = data.Points[i].ContourLayer ?? ""
                    });
                using (System.Windows.Forms.SaveFileDialog dlg = new System.Windows.Forms.SaveFileDialog())
                {
                    dlg.Filter = "CSV 文件 (*.csv)|*.csv";
                    dlg.FileName = "剖面数据.csv";
                    if (UI.AcadDialogHelper.ShowSystemDialog(dlg, null) != System.Windows.Forms.DialogResult.OK) return;
                    System.IO.File.WriteAllText(dlg.FileName,
                        Services.CsvImportService.ToCsvWithSources(rows), new System.Text.UTF8Encoding(true));
                    ed.WriteMessage("\n[剖面工具] 已导出 " + rows.Count.ToString() + " 行。");
                }
            }
            catch (System.Exception ex) { Utils.ErrorHandler.HandleException(ex, "QPEXPORT导出CSV"); }
        }

        /// <summary>命令：QPREBUILD 从断面图比例反算里程 / 高程，并做一次自洽误差校验。</summary>
        [CommandMethod("QPREBUILD", CommandFlags.Modal)]
        public void RebuildFromDrawing()
        {
            Document doc;
            if (!UI.AcadDialogHelper.TryGetActiveDocument(out doc))
            { UI.AcadDialogHelper.WarnNoDocument(); return; }
            Editor ed = doc.Editor;
            try
            {
                SectionData data = GetCurrentSectionData(doc);
                if (data == null || data.PointCount == 0)
                { ed.WriteMessage(UiNoticeText.NoDataForCommand("QP")); return; }
                Utils.QpProfileOptions o = Utils.QpProfileOptions.FromSettings(
                    Services.SettingsService.Instance.Current);
                List<double> xs = new List<double>();
                List<double> ys = new List<double>();
                for (int i = 0; i < data.Points.Count; i++)
                {
                    double ssx = 1000.0 / o.SectionScaleX;
                    double ssy = 1000.0 / o.SectionScaleY;
                    xs.Add(data.Points[i].Distance * ssx);
                    ys.Add((data.Points[i].Elevation - data.MinElevation) * ssy);
                }
                List<Core.BackPoint> back = Core.SectionBackSolver.SolveAll(
                    xs, ys, 0, 0, o.SectionScaleX, o.SectionScaleY, data.MinElevation);
                List<Core.BackPoint> expected = new List<Core.BackPoint>();
                for (int i = 0; i < data.Points.Count; i++)
                    expected.Add(new Core.BackPoint(data.Points[i].Distance, data.Points[i].Elevation));
                double err = Core.SectionBackSolver.MaxError(back, expected);
                ed.WriteMessage("\n[剖面工具] 反算 " + back.Count.ToString() +
                    " 点，最大误差 " + err.ToString("E3") + "（应 ≤ 1e-3）");
                if (err > 1e-3) ed.WriteMessage("\n[剖面工具] 偏差过大：请确认图面比例与插入点，图纸可能被手工缩放。");
            }
            catch (System.Exception ex) { Utils.ErrorHandler.HandleException(ex, "QPREBUILD断面反算"); }
        }

        [CommandMethod("QPSHEET", CommandFlags.Modal)]
        public void SheetLayoutCommand()
        {
            Document doc;
            if (!UI.AcadDialogHelper.TryGetActiveDocument(out doc))
            {
                UI.AcadDialogHelper.WarnNoDocument();
                return;
            }
            Editor ed = doc.Editor;
            try
            {
                PromptIntegerOptions pio = new PromptIntegerOptions("\n请输入要分幅的剖面数量 <20>: ");
                pio.AllowNone = true;
                pio.LowerLimit = 1;
                pio.UpperLimit = 200;
                PromptIntegerResult pir = ed.GetInteger(pio);
                int count = pir.Status == PromptStatus.OK ? pir.Value : 20;

                Core.SheetPlan plan = Core.SheetTools.PlanA3(count, 4);
                ed.WriteMessage("\n[剖面工具] " + plan.Summary());
                for (int i = 0; i < plan.DrawingNumbers.Count; i++)
                    ed.WriteMessage("\n  " + plan.DrawingNumbers[i] + "：第 " +
                        (i * 4 + 1).ToString() + "–" + Math.Min(count, (i + 1) * 4).ToString() + " 号剖面");

                List<string> legend = Core.SheetTools.BuildLegend(
                    new List<string> { "耕土", "素填土", "粉质黏土透镜体", "粉质黏土", "杂填土" });
                ed.WriteMessage("\n[剖面工具] 特殊土层图例（去重）：" +
                    (legend.Count == 0 ? "无" : string.Join(" / ", legend)));

                List<Core.LayoutBox> dense = new List<Core.LayoutBox>();
                for (int i = 0; i < 20; i++) dense.Add(new Core.LayoutBox(10, 10 + i, 30, 6));
                Core.LabelAvoidanceResult avoid = Core.SheetTools.AvoidLabels(
                    dense, new List<Core.LayoutBox> { new Core.LayoutBox(0, 0, 400, 12) }, 4.0, 6);
                ed.WriteMessage("\n[剖面工具] 标注避让自检：20 处密集标注，重叠 " +
                    avoid.OverlapCount.ToString() + " 处，引线 " + avoid.LeaderCount.ToString() + " 处");
            }
            catch (System.Exception ex)
            {
                Utils.ErrorHandler.HandleException(ex, "QPSHEET分幅排版");
            }
        }

        [CommandMethod("QPSTYLE", CommandFlags.Modal)]
        public void StyleTemplateCommand()
        {
            Document doc;
            if (!UI.AcadDialogHelper.TryGetActiveDocument(out doc))
            {
                UI.AcadDialogHelper.WarnNoDocument();
                return;
            }
            Editor ed = doc.Editor;
            try
            {
                PromptKeywordOptions pko = new PromptKeywordOptions(
                    "\n图式模板 [导出(E)/导入(I)/恢复默认(R)] <导出>: ");
                pko.Keywords.Add("E", "E", "导出");
                pko.Keywords.Add("I", "I", "导入");
                pko.Keywords.Add("R", "R", UiNoticeText.ResetDefaults);
                pko.AllowNone = true;
                PromptResult pr = ed.GetKeywords(pko);
                if (pr.Status == PromptStatus.Cancel) return;
                string key = pr.Status == PromptStatus.OK ? pr.StringResult : "E";

                Services.SettingsService svc = Services.SettingsService.Instance;
                if (key == "R")
                {
                    Models.ProfileStyleSettings def = new Models.ProfileStyleSettings();
                    svc.Current.TextHeights = new System.Collections.Generic.Dictionary<string, double>(def.TextHeights);
                    svc.Current.LayerMap = new System.Collections.Generic.Dictionary<string, string>(def.LayerMap);
                    svc.Current.LayerColors = new System.Collections.Generic.Dictionary<string, int>(def.LayerColors);
                    svc.Current.UnitLabel = def.UnitLabel;
                    svc.Current.UseShxTextStyle = false;
                    svc.Current.TemplateName = def.TemplateName;
                    svc.Save();
                    svc.NotifySettingsUpdated();
                    ed.WriteMessage("\n[剖面工具] 图式已恢复默认，采集设置未改动。");
                    return;
                }

                if (key == "I")
                {
                    using (System.Windows.Forms.OpenFileDialog dlg = new System.Windows.Forms.OpenFileDialog())
                    {
                        dlg.Filter = "图式模板 (*.qptpl)|*.qptpl";
                        if (UI.AcadDialogHelper.ShowSystemDialog(dlg, null) != System.Windows.Forms.DialogResult.OK) return;
                        Models.ProfileStyleSettings loaded;
                        string msg;
                        if (!Services.ProfileTemplateService.Import(dlg.FileName, out loaded, out msg))
                        {
                            UI.AcadDialogHelper.Error(msg);
                            return;
                        }
                        svc.Current.CopyFrom(loaded);
                        svc.Save();
                        svc.NotifySettingsUpdated();
                        ed.WriteMessage("\n[剖面工具] " + msg);
                    }
                    return;
                }

                using (System.Windows.Forms.SaveFileDialog dlg = new System.Windows.Forms.SaveFileDialog())
                {
                    dlg.Filter = "图式模板 (*.qptpl)|*.qptpl";
                    dlg.FileName = "剖面图式.qptpl";
                    if (UI.AcadDialogHelper.ShowSystemDialog(dlg, null) != System.Windows.Forms.DialogResult.OK) return;
                    string msg;
                    if (!Services.ProfileTemplateService.Export(dlg.FileName, svc.Current, out msg))
                    {
                        UI.AcadDialogHelper.Error(msg);
                        return;
                    }
                    ed.WriteMessage("\n[剖面工具] " + msg);
                }
            }
            catch (System.Exception ex)
            {
                Utils.ErrorHandler.HandleException(ex, "QPSTYLE图式模板");
            }
        }

        [CommandMethod("QPS", CommandFlags.Modal)]
        public void ProfileSettings()
        {
            Document doc;
            if (!UI.AcadDialogHelper.TryGetActiveDocument(out doc))
            {
                UI.AcadDialogHelper.WarnNoDocument();
                return;
            }
            Editor ed = doc.Editor;

            try
            {
                ed.WriteMessage("\n[剖面工具] 打开参数设置...");

                UI.SettingsForm dlg = new UI.SettingsForm(doc);
                UI.AcadDialogHelper.ShowModelessSingleton(dlg, () =>
                {
                    if (dlg.DialogResult == System.Windows.Forms.DialogResult.OK)
                        ed.WriteMessage(UiNoticeText.CommandPrefix + UiNoticeText.SettingsSaved);
                    else
                        ed.WriteMessage(UiNoticeText.CommandPrefix + UiNoticeText.Cancelled);
                    dlg.Dispose();
                });
            }
            catch (System.Exception ex)
            {
                Utils.ErrorHandler.HandleException(ex, "QPS参数设置");
            }
        }

        // 主面板窗口引用（非模态）；PM 与 QPPAL 共用同一主面板实例，避免双面板各持一份会话。
        private static UI.MainPaletteForm _mainPalette;

        /// <summary>
        /// 唯一工作台入口：QPPAL 与 PM 都打开同一个 MainPaletteForm 实例。
        /// V3.11：PM（旧地质剖面板 SectionMainForm）已下线——它自带一套离散采集逻辑，
        /// 与 QP 定稿链分叉，同一条剖面线会出两张不同的图。统一到 MainPaletteForm 后，
        /// 所有入口共用同一引擎、同一会话，界面才"环环相扣"。
        /// </summary>
        // A1 · 诊断面板的按钮改为把用户带回唯一工作台，故提升为程序集内可调用的公共入口。
        private static bool _bootFingerprintLogged;

        public static void ShowMainPaletteForm(Document doc, Editor ed)
        {
            // 阶段 0/4 · 首次进入工作台输出一次运行时加载态指纹（MD5 运行时计算，
            // 不写死常量），使 CAD 内存 DLL 版本可从日志直接核对，杜绝旧 DLL 驻留误判。
            if (!_bootFingerprintLogged)
            {
                _bootFingerprintLogged = true;
                try
                {
                    string asmPath = System.Reflection.Assembly.GetExecutingAssembly().Location;
                    string cadVer = Autodesk.AutoCAD.ApplicationServices.Application.Version.ToString();
                    Utils.Logger.Info(CadSectionTool.Core.RuntimeBootFingerprint.Current(asmPath, cadVer));
                }
                catch (System.Exception ex) { Utils.Logger.Debug("启动指纹输出跳过：" + ex.Message); }
            }
            // A3 · QP / QPM / QPPAL / PM 四条入口共用此处：外部手改 settings.json 后
            // 重新执行命令即可就地刷新，不必重启 CAD。
            CadSectionTool.Services.SettingsService.Instance.ReloadIfChanged();
            // V3.17.0：主工作台优先承载于 AutoCAD 原生可停靠面板，与诊断面板一致；
            // 旧版本 API / 零文档 / 创建异常时自动回退到原来的独立非模态窗体。
            // 回退路径保持原行为，任何环境下 QP / QPPAL / PM 都能打开工作台。
            if (UI.MainPaletteHost.Show())
            {
                // V3.40.0 / S-06 · 停靠宿主重试成功后，关闭并清理首次失败时创建的
                // 独立回退窗体，避免同时存在两个 MainPaletteForm（各有 _busy/_currentData/事件订阅）。
                if (_mainPalette != null)
                {
                    try
                    {
                        if (!_mainPalette.IsDisposed) { _mainPalette.Hide(); _mainPalette.Close(); }
                        _mainPalette.Dispose();
                    }
                    catch (System.Exception ex) { Utils.Logger.Debug("关闭回退主面板失败：" + ex.Message); }
                    _mainPalette = null;
                }
                ed.WriteMessage("\n[剖面工具] 工作台已显示（" + UI.MainPaletteHost.ModeText + "）。");
                return;
            }

            if (_mainPalette == null || _mainPalette.IsDisposed)
            {
                _mainPalette = new UI.MainPaletteForm();
                _mainPalette.FormClosed += (s, e) => { _mainPalette = null; };
            }
            // 只显示或激活，不 Hide：避免互相把窗口弄丢。
            if (_mainPalette.Visible)
            {
                UI.AcadDialogHelper.Activate(_mainPalette);
                ed.WriteMessage("\n[剖面工具] 主面板已激活。");
            }
            else
            {
                UI.AcadDialogHelper.ShowModeless(_mainPalette);
                ed.WriteMessage("\n[剖面工具] 主面板已显示。");
            }
        }

        /// <summary>命令：QPPAL（QuickProfilePalette）显示/隐藏主界面面板（唯一工作台）。</summary>
        [CommandMethod("QPPAL", CommandFlags.Modal)]
        public void ShowMainPalette()
        {
            Document doc;
            if (!UI.AcadDialogHelper.TryGetActiveDocument(out doc))
            {
                UI.AcadDialogHelper.WarnNoDocument();
                return;
            }
            try { ShowMainPaletteForm(doc, doc.Editor); }
            catch (System.Exception ex) { Utils.ErrorHandler.HandleException(ex, "QPPAL主面板"); }
        }

        /// <summary>
        /// 命令：QPBATCH（批量切剖面）
        /// V3.7.1：BatchForm 此前只有定义、没有任何命令或按钮打开它，
        /// 批量参数回显与「采集选项…」按钮用户根本点不到。补一条命令把窗体真正挂上，
        /// 并按 V3.2 的约定同步登记到 PackageContents 与单测白名单。
        /// </summary>
        [CommandMethod("QPBATCH", CommandFlags.Modal)]
        public void ShowBatchForm()
        {
            Document doc;
            if (!UI.AcadDialogHelper.TryGetActiveDocument(out doc))
            {
                UI.AcadDialogHelper.WarnNoDocument();
                return;
            }

            try
            {
                // 非模态工作窗口：QPBATCH 打开期间 CAD 绘图区保持可操作。
                UI.BatchForm batchForm = new UI.BatchForm();
                UI.AcadDialogHelper.ShowModelessSingleton(batchForm, () =>
                {
                    doc.Editor.WriteMessage("\n[剖面工具] 批量切剖面已结束。");
                });
            }
            catch (System.Exception ex)
            {
                Utils.ErrorHandler.HandleException(ex, "QPBATCH批量切剖面");
            }
        }

        /// <summary>命令：PM（地质剖面工具）V3.11 起作为主面板的别名打开唯一工作台；旧 SectionMainForm 已下线。</summary>
        [CommandMethod("PM", CommandFlags.Modal)]
        public void ShowSectionMainForm()
        {
            Document doc;
            if (!UI.AcadDialogHelper.TryGetActiveDocument(out doc))
            {
                UI.AcadDialogHelper.WarnNoDocument();
                return;
            }
            try { ShowMainPaletteForm(doc, doc.Editor); }
            catch (System.Exception ex) { Utils.ErrorHandler.HandleException(ex, "PM主面板"); }
        }

        /// <summary>
        /// 测试命令：TestTransaction
        /// 演示事务管理模板的使用
        /// 用于验证项目搭建是否正确
        /// </summary>
        [CommandMethod("TestTrans", CommandFlags.Modal)]
        public void TestTransaction()
        {
            Document doc;
            if (!UI.AcadDialogHelper.TryGetActiveDocument(out doc))
            {
                UI.AcadDialogHelper.WarnNoDocument();
                return;
            }
            Editor ed = doc.Editor;
            Database db = doc.Database;

            ed.WriteMessage("\n[剖面工具] 事务测试开始...");

            // 使用事务模板执行数据库操作
            bool success = Core.TransactionHelper.ExecuteInTransaction(db, (tr, database) =>
            {
                // 示例：获取模型空间（仅读取，不修改）
                BlockTable bt = tr.GetObject(db.BlockTableId, OpenMode.ForRead) as BlockTable;
                BlockTableRecord modelSpace = tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead) as BlockTableRecord;

                int count = 0;
                foreach (ObjectId id in modelSpace)
                {
                    count++;
                }

                ed.WriteMessage($"\n[剖面工具] 当前模型空间共有 {count} 个实体。");

                // 返回true表示提交事务，false表示回滚
                return true;
            });

            if (success)
            {
                ed.WriteMessage("\n[剖面工具] 事务执行成功，已提交。");
            }
            else
            {
                ed.WriteMessage("\n[剖面工具] 事务已回滚。");
            }
        }

        #region 文档级数据存储

         // 存储当前文档的剖面数据（静态字典，按文档区分）
         // 使用线程安全锁保护
        private static Dictionary<Document, SectionData> _sectionDataCache
            = new Dictionary<Document, SectionData>();
        private static readonly object _cacheLock = new object();

        // C05 · 当前地质录入归属的文档键；换图时先存旧键再恢复新键，实现按文档隔离。
        private static string _activeGeologyKey = null;

        // V3.40.0 / S-04 · 稳定文档身份：Document 实例 → 稳定 DocId。
        // ConditionalWeakTable 以 Document 实例为弱引用键：SaveAs 后实例不变 → DocId 不变（消除脱钩），
        // 文档关闭被 GC 后条目自动回收，不依赖 Name（可变字符串）。
        // _docIdRegistry 承载分配/释放的确定性语义，行为由 CAD-free 单测覆盖。
        private sealed class DocIdHolder { public readonly string Id; public DocIdHolder(string id) { Id = id; } }
        private static readonly ConditionalWeakTable<Document, DocIdHolder> _docIds
            = new ConditionalWeakTable<Document, DocIdHolder>();
        private static readonly DocumentIdentityRegistry _docIdRegistry = new DocumentIdentityRegistry();
        private static readonly object _docIdLock = new object();

        // V3.40.0 / S-01 · 数据版本号：每次按文档落账递增，供延迟提交判定"是否已被其他窗口改动"。
        private static readonly Dictionary<string, int> _dataRevisionById =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// C05 · 地质录入的按文档隔离边界。所有缓存读写与文档切换事件都调用它；
        /// 幂等：同文档/空文档直接返回。IsolationEnabled=false 时整体 no-op（回退旧跨文档工作集口径）。
        /// 撤销令牌不跨文档恢复，换图即丢弃（与 ClearCurrentSectionData 既有策略一致）。
        /// </summary>
        public static void SyncGeologyScope(Document doc)
        {
            if (!CadSectionTool.Core.GeologyDocumentScope.IsolationEnabled) return;
            string newKey = SessionKeyOf(doc);
            if (string.IsNullOrWhiteSpace(newKey)) return;
            // 首次调用：只认领当前键，不存不恢复（避免把出厂默认态误存为某文档快照）。
            if (string.IsNullOrWhiteSpace(_activeGeologyKey))
            {
                _activeGeologyKey = newKey;
                return;
            }
            if (!CadSectionTool.Core.GeologyDocumentScope.ShouldSwitch(
                    _activeGeologyKey, newKey, true))
                return;

            // 切走：把当前静态地质录入存入旧键作用域。
            CadSectionTool.Core.GeologyDocumentScope.Save(
                _activeGeologyKey, CadSectionTool.Core.GeologyStore.CaptureScope());
            // 切入：恢复新键作用域（无快照则清空为上一条剖面的空态）。
            CadSectionTool.Core.GeologyStore.ApplyScope(
                CadSectionTool.Core.GeologyDocumentScope.Load(newKey));
            // 撤销令牌按文档生效，禁止跨图恢复。
            CadSectionTool.Core.GeologyStore.DiscardClearUndo();
            // B-V362-02：扫描统计同样按文档生效，切走时清空，避免体检单沿用上一张图的
            // UcsOriginZ / SkippedLayers / UcsRotated。
            CadSectionTool.Core.QpRuntime.LastScan = null;
            _activeGeologyKey = newKey;
            Utils.Logger.Debug("地质录入作用域已切换（键已隔离，不入日志）。");
        }

        /// <summary>
        /// 保存当前文档的剖面数据到缓存
        /// </summary>
        public static void SaveCurrentSectionData(Document doc, SectionData data)
        {
            if (doc == null) return;
            SyncGeologyScope(doc);
            PurgeClosedDocuments();

            lock (_cacheLock)
            {
                if (_sectionDataCache.ContainsKey(doc))
                {
                    _sectionDataCache[doc] = data;
                }
                else
                {
                    _sectionDataCache.Add(doc, data);
                }
                // V3.40.0 / S-01 · 每次落账递增该文档的数据版本号。
                string revKey = SessionKeyOf(doc);
                int rev;
                _dataRevisionById.TryGetValue(revKey, out rev);
                _dataRevisionById[revKey] = rev + 1;
            }
        }

        /// <summary>
        /// 获取当前文档的剖面数据
        /// </summary>
        public static SectionData GetCurrentSectionData(Document doc)
        {
            if (doc == null) return null;
            SyncGeologyScope(doc);
            PurgeClosedDocuments();

            lock (_cacheLock)
            {
                if (_sectionDataCache.ContainsKey(doc))
                {
                    return _sectionDataCache[doc];
                }
            }
            return null;
        }

        /// <summary>
        /// V3.61.0 / F02：0 高程模式在任何一处（主面板/预览窗/采集选项/设置窗/命令行/热重载）
        /// 变更后，统一重算所有已打开文档已采 0 值点的语义与 pmN/dzN 编号。
        /// 由 SettingsChanged 事件驱动，与出图、预览、QPEXPORT 读取同一份 SectionData。
        /// 纯函数幂等，无变更时返回 0，不写缓存、不触发设置事件。
        /// </summary>
        public static int ReevaluateZeroElevationForAllDocuments(int zeroMode)
        {
            PurgeClosedDocuments();
            List<SectionData> snapshot;
            lock (_cacheLock)
            {
                snapshot = new List<SectionData>(_sectionDataCache.Values);
            }
            int changed = 0;
            for (int i = 0; i < snapshot.Count; i++)
            {
                SectionData data = snapshot[i];
                if (data == null) continue;
                changed += CadSectionTool.Core.ZeroElevationModeReevaluation.Reevaluate(
                    data, zeroMode, data.UcsOriginZ);
            }
            return changed;
        }

        /// <summary>
        /// 清理已释放文档的缓存条目。Document 关闭后其包装对象会被 Dispose，
        /// 据此惰性回收，避免静态字典长期持有已关闭的 Document / Database / SectionData。
        /// 该方法在每次读写缓存时调用，不依赖特定版本的文档事件签名。
        /// </summary>
        private static void PurgeClosedDocuments()
        {
            lock (_cacheLock)
            {
                List<Document> dead = new List<Document>();
                foreach (Document key in _sectionDataCache.Keys)
                {
                    if (key == null || key.IsDisposed) dead.Add(key);
                }
                foreach (Document key in dead) _sectionDataCache.Remove(key);
            }
        }

        /// <summary>
        /// A2 · 会话键只用于隔离，不写日志、不落盘（避免带出图纸名）。
        /// V3.40.0 / S-04：改用按 Document 实例的稳定 DocId，不再依赖可变的 doc.Name。
        /// SaveAs 改名后实例不变 → 键不变 → 会话/地质录入不再脱钩；
        /// 关闭文档后 ConditionalWeakTable 自动回收，重开同名文件得到新身份（空状态）。
        /// </summary>
        public static string SessionKeyOf(Document doc)
        {
            if (doc == null) return CadSectionTool.Core.SectionSession.NoDocumentKey;
            try
            {
                DocIdHolder holder = _docIds.GetValue(doc, d =>
                {
                    lock (_docIdLock)
                    {
                        // handle 用 Document 实例的运行时哈希（实例级稳定、与 Name 无关），
                        // 分配与显示名无关的确定性 DocId。
                        string handle = RuntimeHelpers.GetHashCode(d).ToString(
                            System.Globalization.CultureInfo.InvariantCulture);
                        return new DocIdHolder(_docIdRegistry.IdFor(handle, SafeDocName(d)));
                    }
                });
                return holder.Id;
            }
            catch (System.Exception ex)
            {
                Utils.Logger.Debug("稳定会话键回退到匿名键：" + ex.Message);
                return CadSectionTool.Core.SectionSession.NoDocumentKey;
            }
        }

        /// <summary>S-04 · 仅在需要显示时读取 doc.Name；读取失败不抛异常。</summary>
        private static string SafeDocName(Document doc)
        {
            try { return doc.Name ?? string.Empty; }
            catch { return string.Empty; }
        }

        /// <summary>V3.40.0 / S-01 · 打开非模态窗口时捕获的归属声明（只含稳定 id/版本/显示名）。</summary>
        public static DocClaim NewClaim(Document doc)
        {
            if (doc == null) return new DocClaim(SectionSession.NoDocumentKey, 0, string.Empty);
            string id = SessionKeyOf(doc);
            int rev;
            lock (_cacheLock) { _dataRevisionById.TryGetValue(id, out rev); }
            return new DocClaim(id, rev, SafeDocName(doc));
        }

        /// <summary>当前数据版本号（按 docId）。</summary>
        public static int RevisionOf(string docId)
        {
            if (string.IsNullOrEmpty(docId)) return 0;
            lock (_cacheLock)
            {
                int rev;
                return _dataRevisionById.TryGetValue(docId, out rev) ? rev : 0;
            }
        }

        /// <summary>按稳定 id 反查文档是否仍存活（在缓存中且未释放）。</summary>
        public static bool IsDocAlive(string docId)
        {
            if (string.IsNullOrEmpty(docId)) return false;
            lock (_cacheLock)
            {
                foreach (var kv in _sectionDataCache)
                    if (kv.Key != null && !kv.Key.IsDisposed &&
                        string.Equals(SessionKeyOf(kv.Key), docId, StringComparison.OrdinalIgnoreCase))
                        return true;
            }
            // 缓存里没有数据时，只要能按 id 找到活动文档也算存活。
            Document active = Application.DocumentManager.MdiActiveDocument;
            return active != null && !active.IsDisposed &&
                   string.Equals(SessionKeyOf(active), docId, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>当前活动文档稳定 id（仅用于判定，不用于提交目标）。</summary>
        public static string ActiveDocId()
        {
            return SessionKeyOf(Application.DocumentManager.MdiActiveDocument);
        }

        /// <summary>
        /// V3.40.0 / S-01 · 只判定不落账：供地质窗等"提交动作由窗体自身完成"的场景，
        /// 在点确定前校验归属文档仍是活动文档且仍存活。判定逻辑复用 DeferredCommit。
        /// </summary>
        public static CommitDecision CheckClaimForUi(DocClaim claim)
        {
            if (claim == null)
                return new CommitDecision { AllowCommit = false, RefreshActivePanel = false, Verdict = "none" };
            // 地质窗要求"打开时的文档仍是当前活动文档"才允许提交（切走即拒绝）。
            bool stillActive = string.Equals(claim.DocId, ActiveDocId(), StringComparison.OrdinalIgnoreCase);
            CommitDecision d = DeferredCommit.Evaluate(
                claim, stillActive ? claim.DocId : "<other>",
                RevisionOf(claim.DocId), IsDocAlive(claim.DocId));
            // 地质录入的 revision 由窗体内部表格维护，不随剖面数据 revision 变化；
            // 这里只拦"切图/关闭"，不因剖面数据变化拒绝地质录入。
            if (d.Verdict == "stale")
                d = new CommitDecision { AllowCommit = true, RefreshActivePanel = true, Verdict = "ok" };
            return d;
        }

        /// <summary>
        /// V3.40.0 / S-01 · 延迟提交统一入口：按 claim 捕获的文档落账，
        /// 绝不把"当前活动文档"当提交目标；判定逻辑由 CAD-free 的 DeferredCommit 提供。
        /// 返回判定结果供 UI 决定是否刷新面板/提示用户。
        /// </summary>
        public static CommitDecision CommitForDoc(DocClaim claim, SectionData data)
        {
            if (claim == null)
                return new CommitDecision { AllowCommit = false, RefreshActivePanel = false, Verdict = "none" };
            CommitDecision decision = DeferredCommit.Evaluate(
                claim, ActiveDocId(), RevisionOf(claim.DocId), IsDocAlive(claim.DocId));
            if (decision.AllowCommit)
            {
                // 按 claim 捕获的文档实例落账，不经过 GetDoc()。
                Document owner = FindDocById(claim.DocId);
                if (owner != null)
                {
                    SaveCurrentSectionData(owner, data);
                    SectionSession.MarkData(claim.DocId, data == null ? 0 : data.PointCount);
                }
                else decision = new CommitDecision { AllowCommit = false, RefreshActivePanel = false, Verdict = "closed" };
            }
            return decision;
        }

        /// <summary>按稳定 id 反查文档实例（用于按 claim 落账，不依赖当前活动文档）。</summary>
        private static Document FindDocById(string docId)
        {
            if (string.IsNullOrEmpty(docId)) return null;
            try
            {
                foreach (Document d in Application.DocumentManager)
                {
                    if (d == null || d.IsDisposed) continue;
                    if (string.Equals(SessionKeyOf(d), docId, StringComparison.OrdinalIgnoreCase))
                        return d;
                }
            }
            catch { /* 枚举过程中文档集合变化 */ }
            return null;
        }

        /// <summary>
        /// V3.40.0 / S-03 · 文档销毁时按稳定 id 清理会话/地质/缓存三处状态，
        /// 并释放 DocId 映射，保证重开同名文件从空状态开始。
        /// </summary>
        public static void OnDocumentDestroyed(Document doc)
        {
            if (doc == null) return;
            string key = SessionKeyOf(doc);
            lock (_cacheLock) { if (_sectionDataCache.ContainsKey(doc)) _sectionDataCache.Remove(doc); }
            if (!string.IsNullOrEmpty(key))
            {
                CadSectionTool.Core.SectionSession.Remove(key);
                CadSectionTool.Core.GeologyDocumentScope.Drop(key);
                lock (_docIdLock)
                {
                    string handle = RuntimeHelpers.GetHashCode(doc).ToString(
                        System.Globalization.CultureInfo.InvariantCulture);
                    _docIdRegistry.Release(handle);
                }
            }
            lock (_docIdLock)
            {
                try { _docIds.Remove(doc); } catch { /* 文档已被回收时忽略 */ }
            }
            if (string.Equals(_activeGeologyKey, key, StringComparison.OrdinalIgnoreCase))
            {
                _activeGeologyKey = null;
                CadSectionTool.Core.GeologyStore.DiscardClearUndo();
            }
        }

        /// <summary>
        /// A2 · 重置：连按文档缓存一起清掉。旧实现只清面板字段，
        /// GetCurrentDataFromDoc 仍能从静态缓存取回旧数据，「重置」等于没重置。
        /// </summary>
        public static void ClearCurrentSectionData(Document doc)
        {
            if (doc == null) return;
            lock (_cacheLock)
            {
                if (_sectionDataCache.ContainsKey(doc)) _sectionDataCache.Remove(doc);
            }
            string key = SessionKeyOf(doc);
            CadSectionTool.Core.SectionSession.Reset(key);
            // C05 · 重置当前文档：连同地质作用域一起丢弃，避免下次切回时恢复已重置的录入。
            GeologyDocumentScope.Drop(key);
            // R3 · 撤销令牌按文档生效：重置/换文档后禁止跨图恢复旧录入。
            GeologyStore.DiscardClearUndo();
        }

        /// <summary>
        /// V3.40.0 / S-02 · 采集源切换：让【全部已打开文档】的旧点集失效，
        /// 不只当前活动文档。失效目标由 CAD-free 的 SourceInvalidation 确定性给出。
        /// 返回被失效的文档数（供 UI 日志回执）。
        /// </summary>
        public static int ClearAllDocumentsForSourceChange()
        {
            var openDocs = new List<Document>();
            var ids = new List<string>();
            try
            {
                foreach (Document d in Application.DocumentManager)
                {
                    if (d == null || d.IsDisposed) continue;
                    openDocs.Add(d);
                    ids.Add(SessionKeyOf(d));
                }
            }
            catch { /* 枚举时文档集合变化 */ }

            // 确定性失效目标（去重 + 覆盖活动文档）。
            var targets = SourceInvalidation.InvalidateTargets(ids, SessionKeyOf(
                Application.DocumentManager.MdiActiveDocument));
            foreach (Document d in openDocs)
            {
                string id = SessionKeyOf(d);
                if (!targets.Contains(id)) continue;
                lock (_cacheLock) { if (_sectionDataCache.ContainsKey(d)) _sectionDataCache.Remove(d); }
                SectionSession.Reset(id);
                GeologyDocumentScope.Drop(id);
                lock (_cacheLock) { _dataRevisionById[id] = RevisionOf(id) + 1; }
            }
            _activeGeologyKey = null;
            GeologyStore.DiscardClearUndo();
            return targets.Count;
        }

        /// <summary>插件卸载：清空文档缓存、会话状态与地质/样品静态录入，并关闭所有工具窗口。</summary>
        public static void Shutdown()
        {
            lock (_cacheLock) { _sectionDataCache.Clear(); }
            // V369 / P2-2 · 卸载时清空最后一次扫描统计，避免重载后体检单沿用旧文档 UCS/截断标志。
            CadSectionTool.Core.QpRuntime.LastScan = null;
            CadSectionTool.Core.SectionSession.Clear();
            GeologyDocumentScope.ClearAll();
            _activeGeologyKey = null;
            // H4 · 地质/样品是可变静态：UNLOAD 后 LOAD 若不清，SyncGeologyScope 首次只认领键、
            // 不恢复快照，上次会话的录入会串到新会话。卸载时统一回到出厂空态。
            // GeologyStore.Clear() 只清数据（产状/钻孔/地形/方位/倾角），保留用户显示偏好。
            CadSectionTool.Core.GeologyStore.Clear();
            CadSectionTool.Core.GeologyStore.DiscardClearUndo();
            CadSectionTool.Core.SampleStore.Clear();
            CloseAllToolWindows();
        }

        public static void CloseAllToolWindows()
        {
            try
            {
                if (_mainPalette != null && !_mainPalette.IsDisposed)
                {
                    _mainPalette.Close();
                    _mainPalette.Dispose();
                }
            }
            catch (System.Exception ex) { Utils.Logger.Error("关闭主面板失败", ex); }
            _mainPalette = null;
            // H5 · 清空按类型缓存的工作窗注册表，避免静态字典持有已释放窗体。
            UI.AcadDialogHelper.ClearModelessRegistry();
            // V3.17.0：可停靠工作台由宿主单独持有，必须一并释放并反订阅文档事件。
            UI.MainPaletteHost.Shutdown();
        }

        /// <summary>
        /// 直接生成剖面图（非交互）并在事务中提交
        /// 返回 true 表示生成并提交成功，false 表示失败并返回简短说明
        /// batchSilent：批量后台线程调用时置 true，强制关闭「出图前体检单 / 预览确认」两个弹窗开关，
        /// 避免从 ThreadPool 的 MTA 线程弹模态窗体（AutoCAD 要求主线程/STA）导致死锁或崩溃。
        /// </summary>
        public static bool GenerateProfileDirect(Document doc, Point3d insertPt, out string message,
            bool batchSilent = false)
        {
            // 面板与其它非交互入口统一走 QP 定稿链的成图器。
            // 旧实现在此调用 Core.ProfileGenerator，导致面板与 QPGEN 出图不一致。
            SectionData currentData = doc == null ? null : GetCurrentSectionData(doc);
            Utils.QpProfileOptions options =
                Utils.QpProfileOptions.FromSettings(CadSectionTool.Services.SettingsService.Instance.Current);
            if (batchSilent)
            {
                // R2/P2-4 · 批量在后台线程执行，QpPreflightGate.Confirm 的 ShowModalDialog 与
                // UsePreviewConfirm 分支的 MessageBox.Show 都必须主线程/STA。批量本就无人值守，
                // 逐条弹确认也是反交互的；此处静默只影响这两个弹窗，不改数据采集与成图样式。
                options.UsePreflight = false;
                options.UsePreviewConfirm = false;
            }
            return QpProfileEngine.Draw(doc, currentData, insertPt, options, out message);
        }

        #endregion

        #region 测试辅助命令

        /// <summary>
        /// 自动生成测试等高线（非交互）。
        /// 如果 startPt 或 endPt 为 null，会基于模型空间范围自动计算。
        /// 返回 true 并通过 out message 返回成功信息；否则返回 false 并提供错误信息。
        /// </summary>
        public static bool AutoGenerateTestContours(Document doc, int count, Point3d? startPt, Point3d? endPt, out string message)
        {
            message = string.Empty;
            if (doc == null)
            {
                message = "未检测到活动文档。";
                return false;
            }

            try
            {
                Database db = doc.Database;

                // 如果未传入范围，则从模型空间计算范围
                Point3d sPt, ePt;
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    BlockTable bt = tr.GetObject(db.BlockTableId, OpenMode.ForRead) as BlockTable;
                    BlockTableRecord modelSpace = tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead) as BlockTableRecord;

                    if (!startPt.HasValue || !endPt.HasValue)
                    {
                        // 计算模型空间的包围盒
                        double minX = double.MaxValue, minY = double.MaxValue;
                        double maxX = double.MinValue, maxY = double.MinValue;
                        bool hasAny = false;
                        foreach (ObjectId id in modelSpace)
                        {
                            try
                            {
                                Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                                if (ent != null)
                                {
                                    try
                                    {
                                        Extents3d eb = ent.GeometricExtents;
                                        if (!hasAny)
                                        {
                                            minX = eb.MinPoint.X; minY = eb.MinPoint.Y;
                                            maxX = eb.MaxPoint.X; maxY = eb.MaxPoint.Y;
                                            hasAny = true;
                                        }
                                        else
                                        {
                                            if (eb.MinPoint.X < minX) minX = eb.MinPoint.X;
                                            if (eb.MinPoint.Y < minY) minY = eb.MinPoint.Y;
                                            if (eb.MaxPoint.X > maxX) maxX = eb.MaxPoint.X;
                                            if (eb.MaxPoint.Y > maxY) maxY = eb.MaxPoint.Y;
                                        }
                                    }
                                    catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug(CadSectionTool.Utils.Logger.IgnoredExceptionPrefix + ignoredEx.Message); }
                                }
                            }
                            catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug(CadSectionTool.Utils.Logger.IgnoredExceptionPrefix + ignoredEx.Message); }
                        }

                        if (hasAny)
                        {
                            sPt = new Point3d(minX, minY, 0);
                            ePt = new Point3d(maxX, maxY, 0);
                        }
                        else
                        {
                            // 随机小范围
                            sPt = new Point3d(0, 0, 0);
                            ePt = new Point3d(100, 100, 0);
                        }
                    }
                    else
                    {
                        sPt = startPt.Value;
                        ePt = endPt.Value;
                    }

                    tr.Abort();
                }

                // 执行生成逻辑（事务内）
                bool ok = Core.TransactionHelper.ExecuteInTransaction(db, (tr, database) =>
                {
                    BlockTable bt = tr.GetObject(db.BlockTableId, OpenMode.ForRead) as BlockTable;
                    BlockTableRecord modelSpace = tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite) as BlockTableRecord;

                    // 创建图层
                    LayerTable lt = tr.GetObject(db.LayerTableId, OpenMode.ForWrite) as LayerTable;
                    string testLayerName = "等高线-测试";
                    if (!lt.Has(testLayerName))
                    {
                        LayerTableRecord ltr = new LayerTableRecord();
                        ltr.Name = testLayerName;
                        ltr.Color = Autodesk.AutoCAD.Colors.Color.FromColorIndex(Autodesk.AutoCAD.Colors.ColorMethod.ByAci, 3);
                        lt.Add(ltr);
                        tr.AddNewlyCreatedDBObject(ltr, true);
                    }

                    ObjectId layerId = lt[testLayerName];

                    double minX = Math.Min(sPt.X, ePt.X);
                    double maxX = Math.Max(sPt.X, ePt.X);
                    double minY = Math.Min(sPt.Y, ePt.Y);
                    double maxY = Math.Max(sPt.Y, ePt.Y);
                    double width = maxX - minX;
                    double height = maxY - minY;

                    double elevationStep = 10.0;
                    Random rand = new Random();

                    for (int i = 0; i < count; i++)
                    {
                        double elevation = i * elevationStep;

                        // 创建随机起伏的多段线
                        Polyline pline = new Polyline();
                        int ptCount = 5 + rand.Next(5);
                        for (int j = 0; j < ptCount; j++)
                        {
                            double x = minX + (width * j / (ptCount - 1));
                            double y = minY + height * 0.3 + rand.NextDouble() * height * 0.4;
                            pline.AddVertexAt(j, new Autodesk.AutoCAD.Geometry.Point2d(x, y), 0, 0, 0);
                        }
                        pline.Elevation = elevation;
                        pline.LayerId = layerId;
                        pline.ColorIndex = 3;

                        modelSpace.AppendEntity(pline);
                        tr.AddNewlyCreatedDBObject(pline, true);
                    }

                    return true;
                });

                if (ok)
                {
                    message = $"成功生成 {count} 条测试等高线，图层：等高线-测试";
                    return true;
                }
                else
                {
                    message = "事务执行失败或回滚。";
                    return false;
                }
            }
            catch (System.Exception ex)
            {
                Utils.Logger.Error("自动生成测试等高线失败", ex);
                message = "异常: " + ex.Message;
                return false;
            }
        }

        /// <summary>
        /// 自动执行完整流程测试（非交互）：从剖面线定义（start/end）到剖面图生成
        /// 若 start/end 为空，则基于模型范围自动选择一条剖面线。
        /// </summary>
        public static bool AutoFullFlowTest(Document doc, Point3d? startPt, Point3d? endPt, out string message)
        {
            message = string.Empty;
            if (doc == null)
            {
                message = "未检测到活动文档。";
                return false;
            }

            try
            {
                Database db = doc.Database;

                // 如果未传入剖面线，自动选择模型范围中心横线
                Point3d sPt, ePt;
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    BlockTable bt = tr.GetObject(db.BlockTableId, OpenMode.ForRead) as BlockTable;
                    BlockTableRecord modelSpace = tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead) as BlockTableRecord;

                    double minXX = double.MaxValue, minYY = double.MaxValue;
                    double maxXX = double.MinValue, maxYY = double.MinValue;
                    bool any = false;
                    foreach (ObjectId id in modelSpace)
                    {
                        try
                        {
                            Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                            if (ent != null)
                            {
                                try
                                {
                                    Extents3d eb = ent.GeometricExtents;
                                    if (!any)
                                    {
                                        minXX = eb.MinPoint.X; minYY = eb.MinPoint.Y;
                                        maxXX = eb.MaxPoint.X; maxYY = eb.MaxPoint.Y;
                                        any = true;
                                    }
                                    else
                                    {
                                        if (eb.MinPoint.X < minXX) minXX = eb.MinPoint.X;
                                        if (eb.MinPoint.Y < minYY) minYY = eb.MinPoint.Y;
                                        if (eb.MaxPoint.X > maxXX) maxXX = eb.MaxPoint.X;
                                        if (eb.MaxPoint.Y > maxYY) maxYY = eb.MaxPoint.Y;
                                    }
                                }
                                catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug(CadSectionTool.Utils.Logger.IgnoredExceptionPrefix + ignoredEx.Message); }
                            }
                        }
                        catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug(CadSectionTool.Utils.Logger.IgnoredExceptionPrefix + ignoredEx.Message); }
                    }

                    if (any)
                    {
                        double midY = (minYY + maxYY) / 2.0;
                        sPt = new Point3d(minXX, midY, 0);
                        ePt = new Point3d(maxXX, midY, 0);
                    }
                    else
                    {
                        sPt = new Point3d(0, 0, 0);
                        ePt = new Point3d(100, 0, 0);
                    }

                    if (startPt.HasValue && endPt.HasValue)
                    {
                        sPt = startPt.Value;
                        ePt = endPt.Value;
                    }

                    tr.Abort();
                }

                // 扫描等高线
                ContourScanner scanner = new ContourScanner(db);
                scanner.IgnoreZeroElevation = true;

                // 使用剖面两点构造一个稍微扩展的矩形范围进行扫描
                double buf = 10.0;
                double minX = Math.Min(sPt.X, ePt.X) - buf;
                double maxX = Math.Max(sPt.X, ePt.X) + buf;
                double minY = Math.Min(sPt.Y, ePt.Y) - buf;
                double maxY = Math.Max(sPt.Y, ePt.Y) + buf;
                Extents3d scanExt = new Extents3d(new Point3d(minX, minY, -1000), new Point3d(maxX, maxY, 1000));
                List<ContourInfo> contours = scanner.ScanInExtents(scanExt);

                if (contours == null || contours.Count == 0)
                {
                    message = "未发现等高线，无法继续完整流程。";
                    return false;
                }

                // 计算交点
                SectionData sectionData = new SectionData(new System.Collections.Generic.List<Point3d> { sPt, ePt });
                IntersectionCalculator calc = new IntersectionCalculator();
                calc.RemoveZeroElevation = true;
                calc.MaxIntersectionCount = 10000;
                List<SectionPoint> points = calc.Calculate(sectionData, contours);

                if (points == null || points.Count < 2)
                {
                    message = "计算交点失败或数量不足。";
                    return false;
                }

                sectionData.ClearPoints();
                sectionData.AddPoints(points);

                // 生成剖面图，插入点使用剖面起点偏移
                Point3d insertPt = new Point3d(sPt.X, sPt.Y - 200, 0);

                // C1 · 旧 Core.ProfileGenerator 已归档，测试命令不再另起一套成图器。
                // 与面板 / QPGEN 完全共用 QP 定稿链，避免"测试通过但正式出图不一致"。
                string drawMsg;
                bool ok = QpProfileEngine.Draw(doc, sectionData, insertPt,
                    Utils.QpProfileOptions.FromSettings(
                        Services.SettingsService.Instance.Current), out drawMsg);

                if (ok)
                {
                    message = "完整流程自动测试成功（QP 定稿链），交点数=" +
                              sectionData.PointCount + "。" + drawMsg;
                    return true;
                }
                else
                {
                    message = "完整流程生成失败：" + drawMsg;
                    return false;
                }
            }
            catch (System.Exception ex)
            {
                Utils.Logger.Error("自动完整流程测试失败", ex);
                message = "异常: " + ex.Message;
                return false;
            }
        }

        // 下面两个命令会往当前图纸写入 30 条测试等高线，属于开发期自检工具。
        // Release 交付版本不注册它们，避免用户误输命令污染生产图纸。
#if DEBUG
        /// <summary>
        /// 命令：QPTEST
        /// 生成测试等高线数据（30条带高程的多段线）
        /// </summary>
        [CommandMethod("QPTEST", CommandFlags.Modal)]
        public void GenerateTestContours()
        {
            Document doc;
            if (!UI.AcadDialogHelper.TryGetActiveDocument(out doc))
            {
                UI.AcadDialogHelper.WarnNoDocument();
                return;
            }
            Editor ed = doc.Editor;

            try
            {
                ed.WriteMessage("\n[剖面工具] ===== 生成测试等高线 =====");

                // 生成30条测试等高线
                bool ok = AutoGenerateTestContours(doc, 30, null, null, out string msg);

                if (ok)
                {
                    ed.WriteMessage($"\n       {msg}");
                    ed.WriteMessage("\n       请使用 QP 或 QPFULLTEST 命令进行测试。");
                }
                else
                {
                    ed.WriteMessage($"\n       {UiNoticeText.CommandErrorPrefix}{msg}");
                }

                ed.WriteMessage("\n[剖面工具] ==========================\n");
            }
            catch (System.Exception ex)
            {
                Utils.ErrorHandler.HandleException(ex, "QPTEST生成测试数据");
            }
        }

        /// <summary>
        /// 命令：QPFULLTEST
        /// 完整流程测试：生成测试等高线 → 扫描 → 计算交点 → 生成剖面图
        /// </summary>
        [CommandMethod("QPFULLTEST", CommandFlags.Modal)]
        public void RunFullFlowTest()
        {
            Document doc;
            if (!UI.AcadDialogHelper.TryGetActiveDocument(out doc))
            {
                UI.AcadDialogHelper.WarnNoDocument();
                return;
            }
            Editor ed = doc.Editor;

            try
            {
                ed.WriteMessage("\n[剖面工具] ===== 完整流程测试 =====");

                // 1. 先生成测试等高线
                ed.WriteMessage("\n       第1步：生成测试等高线...");
                bool ok1 = AutoGenerateTestContours(doc, 30, null, null, out string msg1);
                if (!ok1)
                {
                    ed.WriteMessage($"\n       {UiNoticeText.CommandErrorPrefix}{msg1}");
                    return;
                }
                ed.WriteMessage($"\n       {msg1}");

                // 2. 执行完整流程
                ed.WriteMessage("\n       第2步：执行完整剖面生成流程...");
                bool ok2 = AutoFullFlowTest(doc, null, null, out string msg2);
                if (ok2)
                {
                    ed.WriteMessage($"\n       {msg2}");
                    ed.WriteMessage("\n[剖面工具] 完整流程测试成功！");
                }
                else
                {
                    ed.WriteMessage($"\n       {UiNoticeText.CommandErrorPrefix}{msg2}");
                }

                ed.WriteMessage("\n[剖面工具] ==========================\n");
            }
            catch (System.Exception ex)
            {
                Utils.ErrorHandler.HandleException(ex, "QPFULLTEST完整流程测试");
            }
        }

#endif

        /// <summary>
        /// 命令：QPDEBUG
        /// 只读诊断命令，Release 版本保留，便于现场核查等高线高程解析结果。
        /// 验证当前图形中的等高线数据（检查高程、图层等信息）
        /// </summary>
        [CommandMethod("QPDEBUG", CommandFlags.Modal)]
        public void DebugContours()
        {
            Document doc;
            if (!UI.AcadDialogHelper.TryGetActiveDocument(out doc))
            {
                UI.AcadDialogHelper.WarnNoDocument();
                return;
            }
            Editor ed = doc.Editor;
            Database db = doc.Database;

            try
            {
                // P0-3 · 多选项命令走 AutoCAD Keywords 自动展开；直接回车仍保持原「汇总」行为。
                PromptKeywordOptions pko = new PromptKeywordOptions(
                    "\n诊断范围 [汇总(S)/明细(D)/CASS(C)] <汇总>: ");
                pko.Keywords.Add("S", "S", "汇总");
                pko.Keywords.Add("D", "D", "明细");
                pko.Keywords.Add("C", "C", "CASS 高程点识别");
                pko.AllowNone = true;
                PromptResult pr = ed.GetKeywords(pko);
                if (pr.Status == PromptStatus.Cancel) return;
                string scope = pr.Status == PromptStatus.OK ? pr.StringResult : "S";

                if (scope == "C") { DebugCassRecognition(doc, ed); return; }

                ed.WriteMessage("\n[剖面工具] ===== 等高线数据验证（" +
                    (scope == "D" ? "明细" : "汇总") + "）=====");

                ContourScanner scanner = new ContourScanner(db);
                scanner.IgnoreZeroElevation = false; // 不忽略零高程，以便诊断

                // 扫描全图
                Extents3d fullExtents = new Extents3d(
                    new Point3d(-1e10, -1e10, -1e10),
                    new Point3d(1e10, 1e10, 1e10));
                List<ContourInfo> contours = scanner.ScanInExtents(fullExtents);

                ed.WriteMessage($"\n       扫描结果：");
                ed.WriteMessage($"\n         总扫描数：{scanner.TotalScannedCount}");
                ed.WriteMessage($"\n         有效等高线：{scanner.ValidCount}");
                ed.WriteMessage($"\n         无高程曲线：{scanner.NoElevationCount}");

                if (contours.Count > 0)
                {
                    ed.WriteMessage("\n       " + (scope == "D" ? "全部" : "前10条") + "等高线信息：");
                    int showCount = scope == "D" ? contours.Count : Math.Min(10, contours.Count);
                    for (int i = 0; i < showCount; i++)
                    {
                        var c = contours[i];
                        ed.WriteMessage($"\n         {i + 1}. 图层={c.LayerName}, 高程={c.Elevation:F2}");
                    }

                    // 统计高程分布
                    var elevGroups = contours.GroupBy(c => (int)((c.Elevation ?? 0) / 10) * 10);
                    ed.WriteMessage("\n       高程分布统计：");
                    foreach (var g in elevGroups.OrderBy(x => x.Key).Take(10))
                    {
                        ed.WriteMessage($"\n         {g.Key:F0}~{g.Key + 10:F0}m: {g.Count()} 条");
                    }
                }
                else
                {
                    ed.WriteMessage("\n       未找到任何等高线！");
                    ed.WriteMessage("\n       请检查：");
                    ed.WriteMessage("\n         1. 图形中是否存在Polyline或Line实体");
                    ed.WriteMessage("\n         2. 等高线是否有Elevation/Z值");
                    // R2/P1-18 · QPTEST 只在 DEBUG 编译，Release 用户输入必然"未知命令"。
                    ed.WriteMessage("\n         3. 用 QPDIAG 诊断面板查看扫描配置与图层匹配");
                }

                ed.WriteMessage("\n[剖面工具] ==========================\n");
            }
            catch (System.Exception ex)
            {
                Utils.ErrorHandler.HandleException(ex, "QPDEBUG等高线验证");
            }
        }

        /// <summary>
        /// P2 · CASS 真图识别验收入口：只读扫描当前图，输出识别统计与脱敏审计 CSV。
        /// 不采点、不成图、不改图纸；专门用来关闭"真实 CASS DWG 识别未验收"挂账。
        /// </summary>
        private static void DebugCassRecognition(Document doc, Editor ed)
        {
            try
            {
                Utils.QpProfileOptions opts = Utils.QpProfileOptions.FromSettings(
                    Services.SettingsService.Instance.Current);
                double k = QpRuntime.ResolveUnit(opts).LengthFactor;
                var reader = new Services.CassPointReader(new Services.CassPointReader.Options(), k);
                var raw = reader.Scan(doc.Database, null);
                int high = 0, withText = 0, withZ = 0, conflict = 0;
                foreach (var p in raw)
                {
                    if (string.Equals(p.Confidence, "High", StringComparison.OrdinalIgnoreCase)) high++;
                    if (p.HasText) withText++;
                    if (p.HasZ) withZ++;
                    if (!string.IsNullOrEmpty(p.AuditCode) &&
                        p.AuditCode == CadSectionTool.Core.CassAuditCodes.ZTextConflict) conflict++;
                }
                // P2-4（2026-12-21 发布审核）：审计 CSV 复用既有 CassDesensitizeExport 开关。
                // 脱敏开启时图面坐标改为不可逆哈希、注记只留数值，避免外发 CSV 带出客户坐标与地名。
                bool desens = opts.CassDesensitizeExport;
                string csv = Path.Combine(Path.GetTempPath(), "CadSectionTool_CassRecognition.csv");
                // A4 · 每次导出一个新盐；盐随哈希一起写出，同批次可比对、跨批次不可关联。
                string exportSalt = desens ? Core.CassCsvText.NewSalt() : "";
                var sb = new StringBuilder();
                if (desens)
                    sb.Append("#脱敏盐=").Append(exportSalt).Append("（每次导出随机；不同批次哈希不可关联）\n");
                sb.Append("图层,块名,编码,匹配级别,置信度,审计码," +
                    (desens ? "图面X哈希,图面Y哈希" : "图面X,图面Y") + ",实体Z,注记文字\n");
                foreach (var p in raw)
                {
                    string x = Core.CassCsvText.F4(p.Position.X);
                    string y = Core.CassCsvText.F4(p.Position.Y);
                    string ann = Core.CassCsvText.Sanitize(p.AnnotationText);
                    if (desens)
                    {
                        x = Core.CassCsvText.SafeHashSalted(x, exportSalt);
                        y = Core.CassCsvText.SafeHashSalted(y, exportSalt);
                        ann = Core.CassCsvText.NumericOnly(p.AnnotationText);
                    }
                    sb.Append(Core.CassCsvText.Sanitize(p.Layer)).Append(',')
                      .Append(Core.CassCsvText.Sanitize(p.BlockName)).Append(',')
                      .Append(Core.CassCsvText.Sanitize(p.XDataCode)).Append(',')
                      .Append(p.MatchLevel).Append(',')
                      .Append(Core.CassCsvText.Sanitize(p.Confidence)).Append(',')
                      .Append(Core.CassCsvText.Sanitize(p.AuditCode)).Append(',')
                      .Append(x).Append(',')
                      .Append(y).Append(',')
                      .Append(Core.CassCsvText.F4(p.EntityZ)).Append(',')
                      .Append(ann).Append('\n');
                }
                File.WriteAllText(csv, sb.ToString(), new UTF8Encoding(true));
                ed.WriteMessage("\n[剖面工具] ===== CASS 只读识别验收 =====");
                ed.WriteMessage("\n       识别点：" + raw.Count + "；高置信：" + high +
                                "；有注记：" + withText + "；有实体 Z：" + withZ +
                                "；硬冲突：" + conflict + "；扫描异常：" + reader.AnomalyCount);
                ed.WriteMessage("\n       审计明细：" + csv);
                ed.WriteMessage("\n       坐标脱敏：" + (desens ? "开（坐标哈希 / 注记仅数值）" : "关（含原始坐标，请勿外发）"));
            }
            catch (System.Exception ex)
            {
                Utils.ErrorHandler.HandleException(ex, "QPDEBUG CASS识别验收");
            }
        }

        #endregion
    }

    /// <summary>
    /// QP 定稿链的唯一业务流水线：
    /// 采集（VbaInterpreter.ExecuteInciSepL）→ SectionData 文档缓存 → 成图（VbaProfileGenerator.DrawDWG）。
    ///
    /// V2.7.1 里 QP / QPM / QPGEN 与 QPPAL 主面板各自持有一套采集与成图实现，
    /// 同一条剖面线会出两张不同的图；本引擎把两侧统一到用户确认的 QP 最后定稿链。
    /// 参数由 Utils.QpProfileOptions 单点提供，点分类由 Utils.QpPointClassMap 显式映射，
    /// 不再使用数值强转，也不再由 UI 层直接开事务扫描等高线。
    /// </summary>
    internal static class QpProfileEngine
    {
        /// <summary>按 QP 定稿规则采集交点；失败返回 null 并给出可回显的原因。</summary>
        public static SectionData Collect(Document doc, List<Point3d> vertices, ObjectId lineId,
            Utils.QpProfileOptions options, out string message, bool batchSilent = false)
        {
            message = "";
            if (doc == null) { message = "未检测到活动文档。"; return null; }
            if (vertices == null || vertices.Count < 2) { message = "剖面线顶点不足 2 个。"; return null; }

            options = options ?? Utils.QpProfileOptions.Final();
            string reason;
            if (!options.Validate(out reason)) { message = UiNoticeText.InvalidQpParams(reason); return null; }

            // V3.41.0 · 新模式：图上 CASS 高程点采集。原模式（SourceMode=0）完全不走这里。
            CadSectionTool.Core.SectionSourceMode sourceMode =
                (CadSectionTool.Core.SectionSourceMode)options.SourceMode;
            if (sourceMode == CadSectionTool.Core.SectionSourceMode.CassElevationPoints)
                return CollectFromCass(doc, vertices, options, out message, batchSilent);
            // V3.41.2 · 混合模式：等高线交点 + CASS 高程点按里程桶合并，避免双计。
            if (sourceMode == CadSectionTool.Core.SectionSourceMode.Hybrid)
                return CollectFromHybrid(doc, vertices, lineId, options, out message, batchSilent);

            // V3.32.0 · 每选中一条新剖面线，地质录入（钻孔/分层、产状、样品、地形基准）
            // 都是相对于该线的里程数据，必须整批清空；否则切换后旧钻孔会串到新剖面。
            // R3：有录入时先提示并保留一次撤销令牌；批量静默链路不弹窗但仍保留令牌。
            // 显示开关与标注颜色属于用户偏好，GeologyStore.Clear() 不会动它们。
            int attCount = GeologyStore.Attitudes == null ? 0 : GeologyStore.Attitudes.Count;
            int holeCount = GeologyStore.Boreholes == null ? 0 : GeologyStore.Boreholes.Count;
            int sampleCount = SampleStore.Samples == null ? 0 : SampleStore.Samples.Count;
            if (GeologyClearPolicy.ShouldPrompt(attCount, holeCount, sampleCount, batchSilent) &&
                UI.AcadDialogHelper.Confirm(
                    GeologyClearPolicy.Prompt(attCount, holeCount, sampleCount)) !=
                System.Windows.Forms.DialogResult.Yes)
            {
                message = GeologyClearPolicy.KeptMessage();
                Utils.Logger.Info(message);
                return null;
            }
            GeologyStore.CaptureClearUndo();
            GeologyStore.Clear();
            Utils.Logger.Info(GeologyClearPolicy.ClearedMessage(true));

            string rawMsg;
            List<VbaPointData> vbaPoints = CollectVbaPoints(doc, vertices, lineId, options, out rawMsg);
            if (vbaPoints == null) { message = rawMsg; return null; }

            SectionData data = new SectionData(vertices);
            foreach (VbaPointData vp in vbaPoints)
            {
                SectionPoint sp = new SectionPoint
                {
                    Distance = vp.Distance,
                    Elevation = vp.Elevation,
                    Position = new Point3d(vp.X, vp.Y, vp.Elevation),
                    PointClass = (PointClassType)Utils.QpPointClassMap.FromVba((int)vp.Classification),
                    ColorIndex = vp.ColorIndex,
                    PointLabel = vp.Label ?? "",
                    ContourHandle = vp.Handle ?? "",
                    AditDir = (AditDirection)vp.Lor,
                    HasElevationValue = vp.HasElevationValue,
                    MeasuredElevation = vp.MeasuredElevation,
                    LabelSource = vp.LabelSource ?? ""
                };
                data.AddPoint(sp);
            }

            // V3.1.1：把采集时的图面状态（冻结层、UCS 偏移）随数据一起带走，
            // 体检单才能解释"点为什么少"，而不是只报"点少了"。
            ScanStats stats = QpRuntime.LastScan;
            if (stats != null)
            {
                data.SkippedLayers = new List<string>(stats.SkippedLayers);
                data.UcsOriginZ = stats.UcsOriginZ;
                data.UcsRotated = stats.UcsRotated;
            }

            // 会话标记：界面与外部调用据此判断数据来自哪条链，避免静默混用。
            data.ProfileName = Utils.QpEngineRules.EngineName;
            // V3.41.0 / G-15：透传采集链的完整性判定消息（异常/取消/截断不再称"采集完成"）。
            message = rawMsg;
            return data;
        }

        /// <summary>
        /// V3.41.0 · CASS 高程点模式采集：复用现有 VbaPointData→SectionData 组装口径，
        /// 出图外观零改动（点类 DXD / LabelSource=DXD / 无标注 / 颜色 0）。
        /// 审计 CSV 独立写到剖面线同目录，主 CSV 7 列不变。
        /// </summary>
        private static SectionData CollectFromCass(Document doc, List<Point3d> vertices,
            Utils.QpProfileOptions options, out string message, bool batchSilent)
        {
            message = "";
            // 与等高线模式一致：先清地质录入（里程系随剖面线变化）。
            int attCount = GeologyStore.Attitudes == null ? 0 : GeologyStore.Attitudes.Count;
            int holeCount = GeologyStore.Boreholes == null ? 0 : GeologyStore.Boreholes.Count;
            int sampleCount = SampleStore.Samples == null ? 0 : SampleStore.Samples.Count;
            if (GeologyClearPolicy.ShouldPrompt(attCount, holeCount, sampleCount, batchSilent) &&
                UI.AcadDialogHelper.Confirm(
                    GeologyClearPolicy.Prompt(attCount, holeCount, sampleCount)) !=
                System.Windows.Forms.DialogResult.Yes)
            {
                message = GeologyClearPolicy.KeptMessage();
                return null;
            }
            GeologyStore.CaptureClearUndo();
            GeologyStore.Clear();

            Services.CassProfileCollector.Result cr =
                Services.CassProfileCollector.Collect(doc, vertices, options);
            // V369 / C-P1-1 · CASS 链的 XData 异常进入同一完整性决策与出图硬闸门，
            // 不再只在日志里留痕而让残缺点集落账。
            ScanStats cassScan = QpRuntime.LastScan;
            if (cassScan == null) { cassScan = new ScanStats(); QpRuntime.LastScan = cassScan; }
            cassScan.DocId = SectionToolCommand.ActiveDocId();
            cassScan.SkippedLayers = new List<string>();
            cassScan.GeometryErrorCount = 0;
            cassScan.SampleFailureCount = 0;
            cassScan.XDataErrorCount = cr.XDataErrorCount;
            CollectionCompletenessDecision cassCompleteness = CollectionCompleteness.Decide(
                cr.Points.Count, false, !cr.Ok, false, cr.XDataErrorCount, 0);
            cassScan.Completeness = cassCompleteness;
            message = cr.Message;
            if (!cassCompleteness.Complete)
            {
                message += "；QP 链" + cassCompleteness.Message;
                Utils.Logger.Warning(message);
                return null;
            }
            if (!cr.Ok || cr.Points.Count == 0) return null;

            SectionData data = new SectionData(vertices);
            UcsFrame cassUcs = QpRuntime.ReadUcsFrame();
            cassScan.UcsOriginZ = cassUcs.Origin[2];
            cassScan.UcsRotated = !cassUcs.IsWorld();
            data.SkippedLayers = new List<string>(cassScan.SkippedLayers);
            data.UcsOriginZ = cassScan.UcsOriginZ;
            data.UcsRotated = cassScan.UcsRotated;
            foreach (VbaPointData vp in cr.Points)
            {
                SectionPoint sp = new SectionPoint
                {
                    Distance = vp.Distance,
                    Elevation = vp.Elevation,
                    Position = new Point3d(vp.X, vp.Y, vp.Elevation),
                    PointClass = (PointClassType)Utils.QpPointClassMap.FromVba((int)vp.Classification),
                    ColorIndex = vp.ColorIndex,
                    PointLabel = vp.Label ?? "",
                    ContourHandle = vp.Handle ?? "",
                    ContourLayer = "GCD",
                    AditDir = (AditDirection)vp.Lor,
                    HasElevationValue = vp.HasElevationValue,
                    MeasuredElevation = vp.MeasuredElevation,
                    LabelSource = vp.LabelSource ?? ""
                };
                data.AddPoint(sp);
            }
            data.ProfileName = Utils.QpEngineRules.EngineName;

            // 审计 CSV：写到文档同目录（只读图纸，CSV 属旁落文件，不修改 DWG）。
            try
            {
                string dir = System.IO.Path.GetDirectoryName(doc.Name);
                if (string.IsNullOrEmpty(dir)) dir = System.Environment.GetFolderPath(System.Environment.SpecialFolder.MyDocuments);
                string auditPath = System.IO.Path.Combine(dir,
                    System.IO.Path.GetFileNameWithoutExtension(doc.Name) + "_cass_audit.csv");
                Services.CassProfileCollector.WriteAuditCsv(cr, auditPath, options.CassDesensitizeExport);
                message += " 审计：" + auditPath;
            }
            catch (System.Exception ex)
            {
                Utils.Logger.Debug("审计 CSV 写入跳过：" + ex.Message);
            }
            return data;
        }

        /// <summary>
        /// V3.41.2 · 混合模式采集：等高线交点链 + CASS 高程点链都跑，
        /// 在里程桶层合并（CASS 实测点优先、等高线地形点补位、非地形点全保留），
        /// 再复用原有 VbaPointData→SectionData 组装与出图链，外观零改动。
        /// 主 CSV 7 列不变；审计 CSV 只记录 CASS 来源的点。
        /// </summary>
        private static SectionData CollectFromHybrid(Document doc, List<Point3d> vertices,
            ObjectId lineId, Utils.QpProfileOptions options, out string message, bool batchSilent)
        {
            message = "";
            // 与另两模式一致：先清地质录入（里程系随剖面线变化），且只清一次。
            int attCount = GeologyStore.Attitudes == null ? 0 : GeologyStore.Attitudes.Count;
            int holeCount = GeologyStore.Boreholes == null ? 0 : GeologyStore.Boreholes.Count;
            int sampleCount = SampleStore.Samples == null ? 0 : SampleStore.Samples.Count;
            if (GeologyClearPolicy.ShouldPrompt(attCount, holeCount, sampleCount, batchSilent) &&
                UI.AcadDialogHelper.Confirm(
                    GeologyClearPolicy.Prompt(attCount, holeCount, sampleCount)) !=
                System.Windows.Forms.DialogResult.Yes)
            {
                message = GeologyClearPolicy.KeptMessage();
                return null;
            }
            GeologyStore.CaptureClearUndo();
            GeologyStore.Clear();
            Utils.Logger.Info(GeologyClearPolicy.ClearedMessage(true));

            // ① 等高线交点链（地形/地质/平峒/钻孔/无效点）
            string contourMsg;
            List<VbaPointData> contour = CollectVbaPoints(doc, vertices, lineId, options, out contourMsg);
            if (contour == null) { message = contourMsg; return null; }

            // ② CASS 高程点链（只产出地形点，实测注记优先）
            Services.CassProfileCollector.Result cass =
                Services.CassProfileCollector.Collect(doc, vertices, options);
            if (!cass.Ok) { message = "混合模式：CASS 链失败（" + cass.Message + "），仅用等高线交点。"; }

            // ③ 里程桶合并（CAD-free 纯函数）
            // V3.41.0 / G-13 · 必须用实际解析 Δ（含手动/CASS20m），与 sampler/collector 同口径。
            double hybridDelta = CadSectionTool.Core.CassStationPolicy.ResolveDeltaForOptions(
                options.PlanScale,
                (CadSectionTool.Core.CassDensityPreset)options.CassDensityPreset,
                options.CassManualDeltaText ?? "");
            double bucket = CadSectionTool.Core.CassStationPolicy.MileageBucket(hybridDelta);
            List<CadSectionTool.Core.CassHybridMerge.Point> a = new List<CadSectionTool.Core.CassHybridMerge.Point>(contour.Count);
            foreach (VbaPointData vp in contour)
                a.Add(new CadSectionTool.Core.CassHybridMerge.Point
                {
                    Mileage = vp.Distance, Elevation = vp.Elevation, X = vp.X, Y = vp.Y,
                    VbaClass = (int)vp.Classification, Handle = vp.Handle ?? "",
                    Label = vp.Label ?? "", LabelSource = vp.LabelSource ?? "",
                    ColorIndex = vp.ColorIndex, Lor = vp.Lor,
                    HasElevationValue = vp.HasElevationValue,
                    MeasuredElevation = vp.MeasuredElevation, FromCass = false
                });
            List<CadSectionTool.Core.CassHybridMerge.Point> b = new List<CadSectionTool.Core.CassHybridMerge.Point>();
            if (cass.Ok)
            {
                foreach (VbaPointData vp in cass.Points)
                    b.Add(new CadSectionTool.Core.CassHybridMerge.Point
                    {
                        Mileage = vp.Distance, Elevation = vp.Elevation, X = vp.X, Y = vp.Y,
                        VbaClass = (int)vp.Classification, Handle = vp.Handle ?? "",
                        Label = vp.Label ?? "", LabelSource = vp.LabelSource ?? "",
                        ColorIndex = vp.ColorIndex, Lor = vp.Lor,
                        HasElevationValue = vp.HasElevationValue,
                        MeasuredElevation = vp.MeasuredElevation, FromCass = true
                    });
            }
            CadSectionTool.Core.CassHybridMerge.Stats hstats;
            List<CadSectionTool.Core.CassHybridMerge.Point> merged =
                CadSectionTool.Core.CassHybridMerge.Merge(a, b, bucket, out hstats);

            // ④ 组 SectionData（出图链逐点等价）
            SectionData data = new SectionData(vertices);
            foreach (CadSectionTool.Core.CassHybridMerge.Point hp in merged)
            {
                SectionPoint sp = new SectionPoint
                {
                    Distance = hp.Mileage,
                    Elevation = hp.Elevation,
                    Position = new Point3d(hp.X, hp.Y, hp.Elevation),
                    PointClass = (PointClassType)Utils.QpPointClassMap.FromVba(hp.VbaClass),
                    ColorIndex = hp.ColorIndex,
                    PointLabel = hp.Label,
                    ContourHandle = hp.Handle,
                    AditDir = (AditDirection)hp.Lor,
                    HasElevationValue = hp.HasElevationValue,
                    MeasuredElevation = hp.MeasuredElevation,
                    LabelSource = hp.LabelSource
                };
                if (hp.FromCass) sp.ContourLayer = "GCD";
                data.AddPoint(sp);
            }
            ScanStats stats = QpRuntime.LastScan;
            if (stats != null)
            {
                data.SkippedLayers = new List<string>(stats.SkippedLayers);
                data.UcsOriginZ = stats.UcsOriginZ;
                data.UcsRotated = stats.UcsRotated;
            }
            data.ProfileName = Utils.QpEngineRules.EngineName;

            // ⑤ 审计 CSV：只记录 CASS 来源点（等高线点沿用主 CSV 溯源，不重复写审计）。
            try
            {
                if (cass.Ok)
                {
                    string dir = System.IO.Path.GetDirectoryName(doc.Name);
                    if (string.IsNullOrEmpty(dir)) dir = System.Environment.GetFolderPath(System.Environment.SpecialFolder.MyDocuments);
                    string auditPath = System.IO.Path.Combine(dir,
                        System.IO.Path.GetFileNameWithoutExtension(doc.Name) + "_cass_audit.csv");
                    Services.CassProfileCollector.WriteAuditCsv(cass, auditPath, options.CassDesensitizeExport);
                    message += " 审计：" + auditPath;
                }
            }
            catch (System.Exception ex)
            {
                Utils.Logger.Debug("混合模式审计 CSV 写入跳过：" + ex.Message);
            }

            // V3.41.3 · 保留 CASS 链失败原因与审计路径，不能被完成摘要整体覆盖。
            string summary = "混合采集完成：" + data.PointCount + " 点（等高线 " + hstats.ContourInput +
                             " + CASS " + hstats.CassInput + "，同里程合并去点 " +
                             hstats.ContourTerrainSuppressed + "）。";
            message = string.IsNullOrEmpty(message) ? summary : message + " " + summary;
            return data;
        }

        /// <summary>
        /// 只做 QP 定稿链的原始交点采集，返回 VBA 点模型。
        /// 供保留自身点分类展示语义的旧面板复用，避免它们再各自 new VbaInterpreter。
        /// </summary>
        public static List<VbaPointData> CollectVbaPoints(Document doc, List<Point3d> vertices,
            ObjectId lineId, Utils.QpProfileOptions options, out string message)
        {
            message = "";
            if (doc == null) { message = "未检测到活动文档。"; return null; }
            if (vertices == null || vertices.Count < 2) { message = "剖面线顶点不足 2 个。"; return null; }

            options = options ?? Utils.QpProfileOptions.Final();
            string reason;
            if (!options.Validate(out reason)) { message = UiNoticeText.InvalidQpParams(reason); return null; }

            VbaInterpreter interpreter = new VbaInterpreter(doc);
            // V3.1：把采集开关与图纸单位识别结果一起交给解释器，默认 null/全关即定稿行为。
            interpreter.Options = options;
            QpRuntimeProgress progress = new QpRuntimeProgress();
            interpreter.Progress = progress;
            interpreter.ProfileVerticesXYZ = ToCoordsXYZ(vertices);
            List<VbaPointData> points = interpreter.ExecuteInciSepL(
                ToCoords(vertices), lineId, options.PlanScale, options.ElevationZoom,
                options.ExtendDistance, options.ExtendOption, options.ByLayer,
                options.TerrainLayers, options.GeologyLayers, options.AditLayers,
                (ZeroElevationMode)options.ZeroElevationMode);
            progress.Finish();
            // V3.41.0 / G-15：异常/取消/嵌套截断统一走完整性决策，不再一律称"采集完成"。
            // V366 / P0-1：Complete=false 必须硬阻断（返回 null），交给出图闸门与调用方拒绝落账。
            // V369 / C-P1-1 + C-P2-3：XData 异常与弧长采样失败一并进入决策。
            bool nestedTruncated = QpRuntime.LastScan != null && QpRuntime.LastScan.NestedTruncated;
            int xDataErrors = QpRuntime.LastScan != null ? QpRuntime.LastScan.XDataErrorCount : 0;
            int sampleFailures = QpRuntime.LastScan != null ? QpRuntime.LastScan.SampleFailureCount : 0;
            CadSectionTool.Core.CollectionCompletenessDecision completeness =
                CadSectionTool.Core.CollectionCompleteness.Decide(
                    points == null ? 0 : points.Count, progress.Cancelled, interpreter.LastHadError,
                    nestedTruncated, xDataErrors, sampleFailures);
            if (QpRuntime.LastScan != null) QpRuntime.LastScan.Completeness = completeness;
            message = "QP 链" + completeness.Message;
            if (!completeness.Complete) return null;
            return points;
        }

        /// <summary>把 SectionData 按 QP 定稿成图器绘制；成图器内部自行加锁与开事务。</summary>
        public static bool Draw(Document doc, SectionData data, Point3d insertPt,
            Utils.QpProfileOptions options, out string message)
        {
            message = "";
            if (doc == null) { message = "未检测到活动文档。"; return false; }

            string countReason = Utils.QpEngineRules.ValidatePointCount(data == null ? 0 : data.PointCount);
            if (countReason != "") { message = countReason; return false; }

            options = options ?? Utils.QpProfileOptions.Final();
            string reason;
            if (!options.Validate(out reason)) { message = UiNoticeText.InvalidQpParams(reason); return false; }

            // V3.1.1：出图前必经体检闸门。取消时直接返回，不开事务、不 AppendEntity，
            // 因此图纸零新增实体；体检本身是纯函数，确认继续时出图结果逐点不变。
            string preflightMsg;
            if (!QpPreflightGate.Confirm(data, options, out preflightMsg))
            {
                message = preflightMsg;
                return false;
            }

            // V3.2.1：采集 → 预览 → 确认 → 成图。取消时同样不开事务，图纸零新增实体。
            if (options.UsePreviewConfirm)
            {
                // C2 · 预览状态由会话统一持有：主面板 / 自动捕获已经预览过同一份数据时，
                // 这里不再重复开窗，两个入口共享同一个 Previewed 标记。
                string sessionKey = SectionToolCommand.SessionKeyOf(doc);
                bool alreadyPreviewed =
                    CadSectionTool.Core.SectionSession.Snapshot(sessionKey).Previewed;
                if (alreadyPreviewed)
                {
                    Utils.Logger.Info("会话已预览，跳过重复预览确认（C2 预览入口统一）");
                }
                else
                {
                    // 2026-12-12 底层修复：预览窗改为非模态显示（ShowModelessDialog），
                    // 打开期间 CAD 绘图区保持完全可操作。确认改用 AcadDialogHelper.Confirm，
                    // 它以当前活动工作窗口（即预览窗）为 owner，只禁用该预览窗、不锁绘图区。
                    // 同步 bool 契约保留：Confirm 返回后决定"取消则零新增实体"，Draw 不提前返回。
                    UI.PreviewForm preview = new UI.PreviewForm(data);
                    UI.AcadDialogHelper.ShowModeless(preview);
                    System.Windows.Forms.DialogResult answer = UI.AcadDialogHelper.Confirm(
                        CadSectionTool.Core.UiNoticeText.PreviewConfirm(data.PointCount));
                    // V3.40.0 / S-08 · 只有"确认通过"才标记已预览；点「否」不得置位，
                    // 否则下次命中 alreadyPreviewed 直接跳过确认、把取消当通过。
                    if (answer != System.Windows.Forms.DialogResult.Yes)
                    {
                        message = "用户取消预览确认，未生成剖面图（图纸零新增实体）";
                        UI.AcadDialogHelper.SafeClose(preview);
                        return false;
                    }
                    CadSectionTool.Core.SectionSession.MarkPreviewed(sessionKey);
                    UI.AcadDialogHelper.SafeClose(preview);
                }
            }

            // V3.12.0：折线点集与端点高程统一由 ZeroElevationProfile 纯函数给出。
            // 旧实现直接取 data.Points[0] / [last] 的原始高程当折线首尾端点，
            // 绕过 0 值点分类：终点是 0 值点时右端点被画到 (0-ell)*ssy，拖出超长竖线；
            // 反向剖面后 0 值点变起点，超长线跑到左端。这是用户实测「起点/终点异常点」的根因。
            int zeroMode = CadSectionTool.Core.ZeroElevationChoice.Normalize(options.ZeroElevationMode);
            CadSectionTool.Core.ZeroElevationProfile.BuildResult line =
                BuildCleanProfileLine(data, zeroMode);
            List<VbaPointData> pts = ToVbaPoints(data, zeroMode, line);
            double[] coords = ToCoords(data.ProfileVertices);
            double leftEndElev = line.LeftEndElevation;
            double rightEndElev = line.RightEndElevation;

            try
            {
                VbaProfileGenerator generator = new VbaProfileGenerator(doc);
                // 里程换算必须与采集侧同源，否则毫米图会出现"点距对了、图框不对"。
                generator.Unit = QpRuntime.ResolveUnit(options);
                generator.Style = CadSectionTool.Services.SettingsService.Instance.Current;
                // N9 · 把面板显示选项桥接进定稿成图器。null（旧 Final() 路径）时
                // 成图器逐位按 V3.13.0 行为出图；默认设置时同样不新增任何实体。
                generator.DisplayOptions = options.Display;
                // V3.5.0：同一个 PM 点默认只保留一处主标；下方小框文字可开关。
                generator.ShowAditAuxLabel = options.ShowAditAuxLabel;
                // V3.5.1：标尺区间只取「有高程值的地形点」，不再让 Z=0 的 PM/INO 点
                // 把最低高程拉到 0；区间外扩 ±1 刻度并对齐，成图器按 Ticks[] 逐值写出。
                // V3.20.4 例外：地形档的 0 值点是真实 DXD 折线点（原值 0），
                // 必须把它们计入标尺，否则图面会被拉出图框 —— 这正是用户选定该档的代价。
                bool keepZeroTerrain = zeroMode == CadSectionTool.Core.ZeroElevationChoice.AllTerrain;
                generator.KeepZeroTerrainElevation = keepZeroTerrain;
                List<double> dxdElevations = new List<double>();
                foreach (SectionPoint sp in data.Points)
                {
                    // V3.12.0：只认「有真实高程值」的地形点。导入 / 手工数据里
                    // HasElevationValue 默认 true，数值却是 0.00，旧口径会把它们算进标尺。
                    bool zero = CadSectionTool.Core.ZeroElevationProfile.IsZeroValue(
                        sp.Elevation, sp.HasElevationValue);
                    if (zero)
                    {
                        if (keepZeroTerrain)
                            dxdElevations.Add(CadSectionTool.Core.ZeroElevationProfile
                                .RetainedElevation(sp.Elevation));
                        continue;
                    }
                    if (sp.PointClass == PointClassType.Terrain)
                        dxdElevations.Add(sp.Elevation);
                }
                generator.Ruler = options.UseLegacyRulerRange
                    ? null
                    : RulerRange.Resolve(dxdElevations, options.TickY, options.AutoTickInterval);
                // V3.18.0 · 参数速调里的手工标尺上下界覆盖自动区间。
                // 解析失败只写日志、不拦截出图；与「有效高程（排除 0 值）」回显同源设置。
                RulerOverride rulerOverride = QuickTuningPolicy.ParseRuler(
                    options.RulerMinElevationText, options.RulerMaxElevationText,
                    options.RulerRangeAuto);
                if (rulerOverride.Enabled)
                    generator.Ruler = QuickTuningPolicy.BuildRuler(
                        rulerOverride.Min, rulerOverride.Max, options.TickY);
                else if (rulerOverride.Error.Length > 0)
                    Utils.Logger.Warning("标尺上下界未生效：" + rulerOverride.Error);
                // V3.6.0 / N2：PM 与 DZ 标签进入同一个版面池，统一避让后写 DBText。
                generator.UseStructuredLabelLane = options.UseStructuredLabelLane;
                // V3.26.0 · 样品已并入地质图层（GeologyStore.Snapshot 统一读取 SampleStore），
                // 不再单独注入成图器，避免同一批样品在 CAD 图面上出现双份标记。
                generator.Samples = new List<SamplePoint>();
                // V3.26.0 · 回填地形基准线（里程, 高程），供高程留空的产状/钻孔/样品吸附。
                // R3 · 与预览窗共用唯一快照入口，保证图面与预览取数同源。
                // 该方法同时回填地形与剖线顶点，供地质工具箱反算剖线方位角。
                generator.Geology = GeologyStore.SnapshotFor(data);
                bool drawn = generator.DrawDWG(pts, coords,
                    options.PlanScale, options.SectionScaleX, options.SectionScaleY,
                    data.MinElevation, data.MaxElevation, leftEndElev, rightEndElev,
                    options.TickX, options.TickY, options.LabelCoords, options.NoRuler,
                    null, insertPt, options.DrawExtendDistance, options.TickDigits);
                // P0/A9 · DrawDWG 早退时不得再报成功。
                if (!drawn)
                {
                    message = "成图失败：无有效交点或比例参数无效，未生成任何实体。";
                    return false;
                }
                message = "QP 定稿链成图完成，共 " + data.PointCount + " 个交点。";
                return true;
            }
            catch (System.Exception ex)
            {
                Utils.Logger.Error("QP 链成图异常", ex);
                message = "成图异常：" + ex.Message;
                return false;
            }
        }

        /// <summary>显式分类映射，替代旧实现里按数值直接转换点分类枚举的写法。</summary>
        public static List<VbaPointData> ToVbaPoints(SectionData data)
        {
            int mode = CadSectionTool.Core.ZeroElevationChoice.DefaultMode;
            return ToVbaPoints(data, mode, BuildCleanProfileLine(data, mode));
        }

        /// <summary>
        /// V3.12.0：把 SectionData 投影进 ZeroElevationProfile 纯函数，得到
        /// 「干净的折线点索引 + 绝不取 0 值点的首尾端点高程」。
        /// </summary>
        private static CadSectionTool.Core.ZeroElevationProfile.BuildResult BuildCleanProfileLine(
            SectionData data, int zeroMode)
        {
            // 折线只由「有真实高程值的地形点」构成（与成图器 dxCol、标尺 dxdElevations 完全同口径）。
            // 若把地质点 / 平峒点也算进候选，端点高程可能取自一个根本不在折线上的点，
            // 即使落在标尺内，端点连线仍会斜出去。这是端点异常的第二重保险。
            List<SectionPoint> terrain = new List<SectionPoint>();
            if (data != null && data.Points != null)
            {
                foreach (SectionPoint p in data.Points)
                {
                    if (p.PointClass == PointClassType.Terrain) terrain.Add(p);
                }
            }

            int n = terrain.Count;
            double[] distances = new double[n];
            double[] elevations = new double[n];
            bool[] hasValues = new bool[n];
            bool[] measuredValues = new bool[n];
            double fallback = 0.0;
            for (int i = 0; i < n; i++)
            {
                distances[i] = terrain[i].Distance;
                elevations[i] = terrain[i].Elevation;
                hasValues[i] = terrain[i].HasElevationValue;
                measuredValues[i] = terrain[i].MeasuredElevation;
            }
            // 无任何有效点时端点回退到有效地形点的最小高程（而非 0），避免整张图塌到原点。
            foreach (double e in elevations)
            {
                if (!CadSectionTool.Core.ZeroElevationProfile.IsZeroValue(e, true))
                { fallback = e; break; }
            }
            return CadSectionTool.Core.ZeroElevationProfile.Build(
                distances, elevations, hasValues, zeroMode, fallback, measuredValues);
        }

        /// <summary>
        /// 成图投影（V3.20.4 按用户确认口径修订）：非地形三档的 0 值点不进地形折线（dxCol），
        /// 只按模式决定标注去向；「全部作为地形点（保留高程值）」档则把 0 值点按保留的
        /// 原高程 0 作为 DXD 折线点真实画出，与预览逐位同源。调用方同步把 0 计入标尺区间，
        /// 因此不会出现 V3.12.0 修过的「端点直坠出图框」。
        /// </summary>
        public static List<VbaPointData> ToVbaPoints(SectionData data, int zeroMode,
            CadSectionTool.Core.ZeroElevationProfile.BuildResult line)
        {
            List<VbaPointData> list = new List<VbaPointData>();
            if (data == null || data.Points == null) return list;
            int mode = CadSectionTool.Core.ZeroElevationChoice.Normalize(zeroMode);
            if (line == null) line = BuildCleanProfileLine(data, mode);

            foreach (SectionPoint sp in data.Points)
            {
                int vbaClass = Utils.QpPointClassMap.ToVba((int)sp.PointClass);
                bool isZero = CadSectionTool.Core.ZeroElevationProfile.IsZeroValue(
                    sp.Elevation, sp.HasElevationValue, sp.MeasuredElevation);
                double drawElevation = sp.Elevation;
                if (isZero)
                {
                    // V3.20.4：地形档把 0 值点当 DXD 折线点，按保留的原高程值（0）真实画出；
                    // 其余三档仍按 DZ / PM / 忽略处理，不进折线。
                    if (mode == CadSectionTool.Core.ZeroElevationChoice.AllGeology)
                        vbaClass = (int)PointClassification.DZD;
                    else if (mode == CadSectionTool.Core.ZeroElevationChoice.AllAdit)
                        vbaClass = (int)PointClassification.PMD;
                    else if (mode == CadSectionTool.Core.ZeroElevationChoice.AllTerrain)
                    {
                        vbaClass = (int)PointClassification.DXD;
                        drawElevation = CadSectionTool.Core.ZeroElevationProfile
                            .RetainedElevation(sp.Elevation);
                    }
                    else
                        vbaClass = (int)PointClassification.INO;
                }
                list.Add(new VbaPointData
                {
                    X = sp.Position.X,
                    Y = sp.Position.Y,
                    Distance = sp.Distance,
                    Classification = (PointClassification)vbaClass,
                    Elevation = drawElevation,
                    ColorIndex = sp.ColorIndex,
                    Label = sp.PointLabel ?? "",
                    Lor = (int)sp.AditDir,
                    Handle = sp.ContourHandle ?? "",
                    HasElevationValue = sp.HasElevationValue,
                    LabelSource = sp.LabelSource ?? ""
                });
            }
            return list;
        }

        public static double[] ToCoords(List<Point3d> vertices)
        {
            if (vertices == null) return new double[0];
            double[] coords = new double[vertices.Count * 2];
            for (int i = 0; i < vertices.Count; i++)
            {
                coords[i * 2] = vertices[i].X;
                coords[i * 2 + 1] = vertices[i].Y;
            }
            return coords;
        }

        /// <summary>V369 / C-P0-3：把剖面线顶点展平为 x,y,z 交替数组，供沿程 Z 轴显式记录每段 Z。</summary>
        public static double[] ToCoordsXYZ(List<Point3d> vertices)
        {
            if (vertices == null) return new double[0];
            double[] coords = new double[vertices.Count * 3];
            for (int i = 0; i < vertices.Count; i++)
            {
                coords[i * 3] = vertices[i].X;
                coords[i * 3 + 1] = vertices[i].Y;
                coords[i * 3 + 2] = vertices[i].Z;
            }
            return coords;
        }
    }
}
