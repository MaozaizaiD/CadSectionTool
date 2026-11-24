using System;
using System.Collections.Generic;
using System.Linq;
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
                    ed.WriteMessage("\n[剖面工具] 当前没有定义剖面线，请先用 QP 或 QPM 命令定义。");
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
                    ed.WriteMessage("\n[剖面工具] 当前没有定义剖面线，请先用 QP 或 QPM 命令定义。");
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
                    ed.WriteMessage("\n[剖面工具] 当前没有剖面数据，请先用 QP 命令生成。");
                    return;
                }

                if (currentData.PointCount == 0)
                {
                    ed.WriteMessage("\n[剖面工具] 当前没有交点数据，无法检测。");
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
                    ed.WriteMessage("\n[剖面工具] 体检单已导出：" + csvPath);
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
                    ed.WriteMessage("\n[剖面工具] 当前没有剖面数据，请先用 QP 命令生成。");
                    return;
                }

                if (currentData.PointCount == 0)
                {
                    ed.WriteMessage("\n[剖面工具] 当前没有交点数据，无法编辑。");
                    return;
                }

                ed.WriteMessage("\n[剖面工具] 打开数据编辑窗口...");

                // 使用模态对话框显示编辑窗口
                // 注意：AutoCAD插件中ShowDialog会阻塞CAD，这是预期行为
                using (UI.ProfileDataEditorForm dlg = new UI.ProfileDataEditorForm(currentData))
                {
                    if (UI.AcadDialogHelper.ShowModal(dlg) == System.Windows.Forms.DialogResult.OK && dlg.Confirmed)
                    {
                        // 保存修改后的数据
                        SaveCurrentSectionData(doc, dlg.ResultData);
                        ed.WriteMessage($"\n[剖面工具] 数据已更新，当前 {dlg.ResultData.PointCount} 个交点。");
                    }
                    else
                    {
                        ed.WriteMessage("\n[剖面工具] 已取消编辑，数据未修改。");
                    }
                }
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
            Database db = doc.Database;

            try
            {
                SectionData currentData = GetCurrentSectionData(doc);
                if (currentData == null || currentData.PointCount < 2)
                {
                    ed.WriteMessage("\n[剖面工具] 当前没有有效的剖面数据，请先用 QP 命令生成。");
                    return;
                }

                ed.WriteMessage("\n[剖面工具] ===== 生成剖面图 =====");

                PromptPointOptions ppo = new PromptPointOptions("\n请指定剖面图插入位置（左下角点）: ");
                ppo.AllowNone = true;
                ppo.UseBasePoint = false;

                PromptPointResult ppr = ed.GetPoint(ppo);
                if (ppr.Status != PromptStatus.OK)
                {
                    ed.WriteMessage("\n[剖面工具] 已取消。");
                    return;
                }

                Point3d insertPt = ppr.Value;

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
            catch (System.Exception ex)
            {
                Utils.ErrorHandler.HandleException(ex, "QPGEN生成剖面图");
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
                    if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
                    Services.ImportReport report;
                    string msg;
                    if (!Services.CsvImportService.TryLoad(dlg.FileName, out report, out msg))
                    { UI.AcadDialogHelper.Error(msg); return; }
                    ed.WriteMessage("\n[剖面工具] " + report.ToReportText());
                    if (report.Rows.Count == 0) return;

                    SectionData imported = new SectionData();
                    for (int i = 0; i < report.Rows.Count; i++)
                    {
                        Services.ImportRow row = report.Rows[i];
                        imported.AddPoint(new SectionPoint
                        {
                            Distance = row.Mileage,
                            Elevation = row.Elevation,
                            PointClass = PointClassType.Terrain,
                            PointLabel = row.BoreholeId ?? "",
                            ContourHandle = "CSV:" + (i + 1).ToString()
                        });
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
                { ed.WriteMessage("\n[剖面工具] 当前没有剖面数据，请先用 QP 或 QPIMPORT。"); return; }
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
                        IsZeroElevation = !data.Points[i].HasElevationValue
                    });
                using (System.Windows.Forms.SaveFileDialog dlg = new System.Windows.Forms.SaveFileDialog())
                {
                    dlg.Filter = "CSV 文件 (*.csv)|*.csv";
                    dlg.FileName = "剖面数据.csv";
                    if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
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
                { ed.WriteMessage("\n[剖面工具] 当前没有剖面数据。"); return; }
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
                pko.Keywords.Add("R", "R", "恢复默认");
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
                    ed.WriteMessage("\n[剖面工具] 图式已恢复默认（采集设置未改动）。");
                    return;
                }

                if (key == "I")
                {
                    using (System.Windows.Forms.OpenFileDialog dlg = new System.Windows.Forms.OpenFileDialog())
                    {
                        dlg.Filter = "图式模板 (*.qptpl)|*.qptpl";
                        if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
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
                    if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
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

                using (UI.SettingsForm dlg = new UI.SettingsForm(doc))
                {
                    if (UI.AcadDialogHelper.ShowModal(dlg) == System.Windows.Forms.DialogResult.OK)
                    {
                        ed.WriteMessage("\n[剖面工具] 设置已保存。");
                    }
                    else
                    {
                        ed.WriteMessage("\n[剖面工具] 已取消设置。");
                    }
                }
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
        public static void ShowMainPaletteForm(Document doc, Editor ed)
        {
            // V3.17.0：主工作台优先承载于 AutoCAD 原生可停靠面板，与诊断面板一致；
            // 旧版本 API / 零文档 / 创建异常时自动回退到原来的独立非模态窗体。
            // 回退路径保持原行为，任何环境下 QP / QPPAL / PM 都能打开工作台。
            if (UI.MainPaletteHost.Show())
            {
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
                using (UI.BatchForm form = new UI.BatchForm())
                {
                    UI.AcadDialogHelper.ShowModal(form);
                }
                doc.Editor.WriteMessage("\n[剖面工具] 批量切剖面已结束。");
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

        /// <summary>
        /// 保存当前文档的剖面数据到缓存
        /// </summary>
        public static void SaveCurrentSectionData(Document doc, SectionData data)
        {
            if (doc == null) return;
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
            }
        }

        /// <summary>
        /// 获取当前文档的剖面数据
        /// </summary>
        public static SectionData GetCurrentSectionData(Document doc)
        {
            if (doc == null) return null;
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

        /// <summary>A2 · 会话键只用于隔离，不写日志、不落盘（避免带出图纸名）。</summary>
        public static string SessionKeyOf(Document doc)
        {
            if (doc == null) return CadSectionTool.Core.SectionSession.NoDocumentKey;
            try { return CadSectionTool.Core.SectionSession.KeyFor(doc.Name); }
            catch (System.Exception ex)
            {
                Utils.Logger.Debug("会话键回退到匿名键：" + ex.Message);
                return CadSectionTool.Core.SectionSession.NoDocumentKey;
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
            CadSectionTool.Core.SectionSession.Reset(SessionKeyOf(doc));
        }

        /// <summary>插件卸载：清空文档缓存、会话状态并关闭所有工具窗口。</summary>
        public static void Shutdown()
        {
            lock (_cacheLock) { _sectionDataCache.Clear(); }
            CadSectionTool.Core.SectionSession.Clear();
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
            // V3.17.0：可停靠工作台由宿主单独持有，必须一并释放并反订阅文档事件。
            UI.MainPaletteHost.Shutdown();
        }

        /// <summary>
        /// 直接生成剖面图（非交互）并在事务中提交
        /// 返回 true 表示生成并提交成功，false 表示失败并返回简短说明
        /// </summary>
        public static bool GenerateProfileDirect(Document doc, Point3d insertPt, out string message)
        {
            // 面板与其它非交互入口统一走 QP 定稿链的成图器。
            // 旧实现在此调用 Core.ProfileGenerator，导致面板与 QPGEN 出图不一致。
            SectionData currentData = doc == null ? null : GetCurrentSectionData(doc);
            return QpProfileEngine.Draw(doc, currentData, insertPt,
                Utils.QpProfileOptions.FromSettings(CadSectionTool.Services.SettingsService.Instance.Current), out message);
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
                                    catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug("已忽略非关键异常：" + ignoredEx.Message); }
                                }
                            }
                            catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug("已忽略非关键异常：" + ignoredEx.Message); }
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
                                catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug("已忽略非关键异常：" + ignoredEx.Message); }
                            }
                        }
                        catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug("已忽略非关键异常：" + ignoredEx.Message); }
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
                    ed.WriteMessage($"\n       错误：{msg}");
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
                    ed.WriteMessage($"\n       错误：{msg1}");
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
                    ed.WriteMessage($"\n       错误：{msg2}");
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
                ed.WriteMessage("\n[剖面工具] ===== 等高线数据验证 =====");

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
                    ed.WriteMessage("\n       前10条等高线信息：");
                    int showCount = Math.Min(10, contours.Count);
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
                    ed.WriteMessage("\n         3. 或使用 QPTEST 命令生成测试数据");
                }

                ed.WriteMessage("\n[剖面工具] ==========================\n");
            }
            catch (System.Exception ex)
            {
                Utils.ErrorHandler.HandleException(ex, "QPDEBUG等高线验证");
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
            Utils.QpProfileOptions options, out string message)
        {
            message = "";
            if (doc == null) { message = "未检测到活动文档。"; return null; }
            if (vertices == null || vertices.Count < 2) { message = "剖面线顶点不足 2 个。"; return null; }

            options = options ?? Utils.QpProfileOptions.Final();
            string reason;
            if (!options.Validate(out reason)) { message = "QP 参数无效：" + reason; return null; }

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
            }

            // 会话标记：界面与外部调用据此判断数据来自哪条链，避免静默混用。
            data.ProfileName = Utils.QpEngineRules.EngineName;
            message = "QP 链采集完成：" + data.PointCount + " 个交点。";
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
            if (!options.Validate(out reason)) { message = "QP 参数无效：" + reason; return null; }

            VbaInterpreter interpreter = new VbaInterpreter(doc);
            // V3.1：把采集开关与图纸单位识别结果一起交给解释器，默认 null/全关即定稿行为。
            interpreter.Options = options;
            QpRuntimeProgress progress = new QpRuntimeProgress();
            interpreter.Progress = progress;
            List<VbaPointData> points = interpreter.ExecuteInciSepL(
                ToCoords(vertices), lineId, options.PlanScale, options.ElevationZoom,
                options.ExtendDistance, options.ExtendOption, options.ByLayer,
                options.TerrainLayers, options.GeologyLayers, options.AditLayers,
                (ZeroElevationMode)options.ZeroElevationMode);
            progress.Finish();
            message = "QP 链采集完成：" + points.Count + " 个交点。" +
                      (progress.Cancelled ? "（已取消，结果可能不完整）" : "");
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
            if (!options.Validate(out reason)) { message = "QP 参数无效：" + reason; return false; }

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
                    using (UI.PreviewForm preview = new UI.PreviewForm(data))
                    {
                        UI.AcadDialogHelper.ShowModeless(preview);
                        System.Windows.Forms.DialogResult answer = UI.AcadDialogHelper.Confirm(
                            "已显示剖面预览（" + data.PointCount + " 点）。是否按预览生成剖面图？");
                        try { preview.Close(); }
                        catch (System.Exception ex) { Utils.Logger.Debug("关闭预览窗体失败：" + ex.Message); }
                        CadSectionTool.Core.SectionSession.MarkPreviewed(sessionKey);
                        if (answer != System.Windows.Forms.DialogResult.Yes)
                        {
                            message = "用户取消预览确认，未生成剖面图（图纸零新增实体）";
                            return false;
                        }
                    }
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
                var terrain = new List<TerrainNode>();
                if (data.Points != null)
                    foreach (var p in data.Points)
                        if (p != null && p.HasElevationValue)
                            terrain.Add(new TerrainNode(p.Distance, p.Elevation));
                GeologyStore.SetTerrain(terrain);
                // V3.25.0 · 地质图层：把当前会话快照注入成图器，并把剖线顶点回填给
                // 地质工具箱用于自动反算剖线方位角。预览窗读同一份 GeologyStore。
                List<Point3d> geoVerts = data.ProfileVertices == null
                    ? new List<Point3d>() : new List<Point3d>(data.ProfileVertices);
                GeologyStore.ProfileVertices = geoVerts;
                generator.Geology = GeologyStore.Snapshot(geoVerts);
                generator.DrawDWG(pts, coords,
                    options.PlanScale, options.SectionScaleX, options.SectionScaleY,
                    data.MinElevation, data.MaxElevation, leftEndElev, rightEndElev,
                    options.TickX, options.TickY, options.LabelCoords, options.NoRuler,
                    null, insertPt, options.DrawExtendDistance, options.TickDigits);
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
            double fallback = 0.0;
            for (int i = 0; i < n; i++)
            {
                distances[i] = terrain[i].Distance;
                elevations[i] = terrain[i].Elevation;
                hasValues[i] = terrain[i].HasElevationValue;
            }
            // 无任何有效点时端点回退到有效地形点的最小高程（而非 0），避免整张图塌到原点。
            foreach (double e in elevations)
            {
                if (!CadSectionTool.Core.ZeroElevationProfile.IsZeroValue(e, true))
                { fallback = e; break; }
            }
            return CadSectionTool.Core.ZeroElevationProfile.Build(
                distances, elevations, hasValues, zeroMode, fallback);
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
                    sp.Elevation, sp.HasElevationValue);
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
    }
}
