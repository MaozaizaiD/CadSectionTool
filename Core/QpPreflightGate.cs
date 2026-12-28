using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows.Forms;
using CadSectionTool.UI;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace CadSectionTool.Core
{
    /// <summary>
    /// 出图前体检闸门（V3.1.1）。
    /// 纯函数 ProfilePreflight 负责判定，这里负责 AutoCAD 侧的取数、显示与用户决定。
    /// 默认 UsePreflight=false：与定稿版一样不弹窗、不改出图。
    /// </summary>
    internal static class QpPreflightGate
    {
        public static PreflightReport Build(SectionData data, Utils.QpProfileOptions options)
        {
            Utils.QpProfileOptions o = options ?? Utils.QpProfileOptions.Final();
            PreflightInput input = new PreflightInput();

            if (data != null)
            {
                for (int i = 0; i < data.Points.Count; i++)
                {
                    SectionPoint p = data.Points[i];
                    input.Points.Add(new PreflightPoint
                    {
                        Distance = p.Distance,
                        Elevation = p.Elevation,
                        Handle = p.ContourHandle ?? "",
                        // SectionPoint.ElevationSource 沿用既有含义；5 表示"取不到高程"。
                        SourceKind = p.ElevationSource == 0 ? 0 : p.ElevationSource
                    });
                }
                input.SkippedLayers = new List<string>(data.SkippedLayers ?? new List<string>());
                input.UcsOriginZ = data.UcsOriginZ;
                // V369 / P2-1 · 体检单只读 SectionData 的 UCS 摘要（单一真源 UcsFrame）。
                input.UcsRotated = data.UcsRotated;
            }

            ScanStats stats = QpRuntime.LastScan;
            bool statsForActiveDoc = stats != null &&
                string.Equals(stats.DocId, CadSectionTool.Commands.SectionToolCommand.ActiveDocId(),
                    StringComparison.OrdinalIgnoreCase);
            if (statsForActiveDoc)
            {
                // V366 / P0-2 · UcsRotated 无条件注入体检单（不再只在 data==null 分支赋值），
                // 纯旋转 UCS（Z=0）也必须出非世界坐标系 Finding。
                input.UcsRotated = stats.UcsRotated;
                // B-V362-02：data 自带本文档口径时绝不覆盖，仅在 data 未提供时回退到 LastScan。
                if (data == null) input.UcsOriginZ = stats.UcsOriginZ;
                if (input.SkippedLayers.Count == 0)
                    input.SkippedLayers = new List<string>(stats.SkippedLayers);
                // V369 / P1-5 + C-P1-1 + C-P2-3 · 采集完整性事实注入体检单，
                // 与 CollectionCompleteness.Decide 同源，避免"门禁全绿仍缺项"。
                input.NestedTruncated = stats.NestedTruncated;
                input.GeometryErrorCount = stats.GeometryErrorCount;
                input.SampleFailureCount = stats.SampleFailureCount;
                input.XDataErrorCount = stats.XDataErrorCount;
            }

            input.GapFactor = o.PreflightGapFactor;
            UnitScaleResult unit = QpRuntime.ResolveUnit(o);
            input.TotalLength = data == null ? 0 : DrawingUnitScale.ToMeters(data.TotalLength, unit);
            // V3.21.0 F4：剖线长（模型单位，与里程同源），供「剖线长 vs 地面线长一致性」体检。
            input.SectionLineLength = data == null ? 0 : data.TotalLength;
            PreflightReport report = ProfilePreflight.Run(input);

            // V3.2.1：CECS 九项交付内容自检并入同一张体检单，默认关闭以免打扰定稿出图。
            if (o.UseCecsCheck)
            {
                bool hasBoreholes = false;
                if (data != null)
                    for (int i = 0; i < data.Points.Count; i++)
                        if (data.Points[i].PointClass == PointClassType.Borehole) { hasBoreholes = true; break; }
                CecsInput ci = CecsChecklist.FromData(
                    data == null ? 0 : data.PointCount,
                    o.LabelCoords, o.NoRuler, false, true, true, false, hasBoreholes, true);
                ProfilePreflight.AppendFindings(report,
                    CecsChecklist.ToFindings(CecsChecklist.Check(ci)));
            }
            return report;
        }

        /// <summary>出图前确认。返回 false 时调用方必须放弃成图，图纸零新增实体。</summary>
        public static bool Confirm(SectionData data, Utils.QpProfileOptions options, out string message)
        {
            message = "";
            Utils.QpProfileOptions o = options ?? Utils.QpProfileOptions.Final();
            // V366 / P0-1 · 采集完整性是出图硬前置：异常/取消/嵌套截断/几何求交失败
            // 一律阻断出图，无论体检弹窗开关是否打开，绝不把部分结果当完整成果绘制。
            ScanStats scan = QpRuntime.LastScan;
            bool scanForActiveDoc = scan != null &&
                string.Equals(scan.DocId, CadSectionTool.Commands.SectionToolCommand.ActiveDocId(),
                    StringComparison.OrdinalIgnoreCase);
            if (scanForActiveDoc && scan.Completeness != null && !scan.Completeness.Complete)
            {
                message = "QP 链" + scan.Completeness.Message;
                return false;
            }
            if (!o.UsePreflight) return true;

            PreflightReport report = Build(data, o);
            WriteToConsole(report);
            if (o.PreflightAutoCsv) AutoExport(report, out message);

            if (report.Findings.Count == 0)
            {
                message = "体检通过：" + report.Summary;
                return true;
            }

            try
            {
                // V3.61.0 / F01：体检单自身按钮就是唯一决策，不再二次弹 Confirm。
                // ShowWorkingDialog 以当前活动插件工作窗为 owner（与 Confirm 同源），
                // 只禁用该子窗口、CAD 绘图区保持可操作；【仍然出图】=OK、【取消出图】/Esc/关闭=Cancel，
                // 【导出 CSV】不关闭窗体；同步 bool 契约保留，取消则零新增实体。
                PreflightReportForm form = new PreflightReportForm(report);
                DialogResult r = AcadDialogHelper.ShowWorkingDialog(form);
                AcadDialogHelper.SafeClose(form);
                if (r == DialogResult.OK)
                {
                    message = "用户确认仍按当前数据出图：" + report.Summary;
                    return true;
                }
                message = "用户取消出图：" + report.Summary;
                return false;
            }
            catch (System.Exception ex)
            {
                // 托管窗体不可用时退回命令行二选一，绝不因为 UI 异常把体检跳过。
                CadSectionTool.Utils.Logger.Warning("体检单窗体不可用，改用命令行确认：" + ex.Message);
                DialogResult r = AcadDialogHelper.Confirm(UiNoticeText.PreflightFallbackConfirm(report.Summary));
                bool go = r == DialogResult.Yes;
                message = (go ? "命令行确认出图：" : "命令行取消出图：") + report.Summary;
                return go;
            }
        }

        /// <summary>QPCHECK 的"只看报告"模式：不改变任何数据，也不阻断后续命令。</summary>
        public static void ShowReport(SectionData data, Utils.QpProfileOptions options, out string csvPath)
        {
            csvPath = "";
            PreflightReport report = Build(data, options);
            WriteToConsole(report);
            try
            {
                // 非模态查看窗口：体检报告打开期间 CAD 绘图区保持可操作。
                // 非模态下无法同步回传 out csvPath；导出提示由窗体自身负责（BtnExport_Click），
                // 这里回调里补一条命令行日志，保持用户可见反馈。
                PreflightReportForm form = new PreflightReportForm(report);
                AcadDialogHelper.ShowModeless(form, () =>
                {
                    string exported = form.LastExportedPath ?? "";
                    form.Dispose();
                    if (!string.IsNullOrEmpty(exported))
                    {
                        try
                        {
                            var ed = AcadApp.DocumentManager.MdiActiveDocument.Editor;
                            ed.WriteMessage(UiNoticeText.CommandPrefix + UiNoticeText.PreflightExported(exported));
                        }
                        catch (System.Exception ignoredEx) { Utils.Logger.Debug(Utils.Logger.IgnoredExceptionPrefix + ignoredEx.Message); }
                    }
                });
                csvPath = "";
            }
            catch (System.Exception ex)
            {
                CadSectionTool.Utils.Logger.Warning("体检单窗体不可用：" + ex.Message);
            }
        }

        private static void WriteToConsole(PreflightReport report)
        {
            try
            {
                var ed = AcadApp.DocumentManager.MdiActiveDocument.Editor;
                ed.WriteMessage("\n[剖面工具] ===== 采集体检单 =====");
                ed.WriteMessage("\n  " + report.Summary);
                int shown = 0;
                for (int i = 0; i < report.Findings.Count && shown < 20; i++)
                {
                    Finding f = report.Findings[i];
                    ed.WriteMessage("\n  [" + f.LevelText + "] " + f.Code + "：" + f.Message);
                    shown++;
                }
                if (report.Findings.Count > shown)
                    ed.WriteMessage("\n  ...还有 " + (report.Findings.Count - shown) + " 条，完整清单见体检单窗口 / CSV");
                ed.WriteMessage("\n[剖面工具] ==========================\n");
            }
            catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug(CadSectionTool.Utils.Logger.IgnoredExceptionPrefix + ignoredEx.Message); }
        }

        private static void AutoExport(PreflightReport report, out string message)
        {
            message = "";
            try
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "CadSectionTool");
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, "preflight_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".csv");
                File.WriteAllText(path, report.ToCsv(), new UTF8Encoding(true));
                message = UiNoticeText.PreflightExported(path);
            }
            catch (System.Exception ex)
            {
                message = "体检单自动导出失败：" + ex.Message;
                CadSectionTool.Utils.Logger.Warning(message);
            }
        }
    }
}
