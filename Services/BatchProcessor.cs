using System;
using System.Collections.Generic;
using System.Text;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using CadSectionTool.Core;
using CadSectionTool.Models;
using CadSectionTool.Commands;
using CadSectionTool.Services;

namespace CadSectionTool.Services
{
    public static class BatchProcessor
    {
        /// <summary>V3.3.0：单条失败不阻断其余任务，这里给出准确的成功/失败清单。</summary>
        public static string Summarize(System.Collections.Generic.IList<bool> results)
        {
            return CadSectionTool.Core.ProgressGuard.Aggregate(results).Summary();
        }

        public static bool ProcessLayerProfiles(Document doc, string sourceLayer, double horizontalOffset, out string report)
        {
            return ProcessLayerProfiles(doc, sourceLayer, horizontalOffset, out report, null);
        }

        public static bool ProcessLayerProfiles(Document doc, string sourceLayer, double horizontalOffset, out string report, Action<int, string> progressCallback, Func<bool> shouldContinue = null)
        {
            report = string.Empty;
            if (doc == null) { report = "未找到活动文档"; return false; }

            Database db = doc.Database;
            List<List<Point3d>> profiles = new List<List<Point3d>>();

            try
            {
                // 后台线程访问数据库必须先取得文档锁，否则触发 eLockViolation。
                using (DocumentLock dl = doc.LockDocument())
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    BlockTable bt = tr.GetObject(db.BlockTableId, OpenMode.ForRead) as BlockTable;
                    BlockTableRecord ms = tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead) as BlockTableRecord;

                    foreach (ObjectId id in ms)
                    {
                        try
                        {
                            Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                            if (ent == null) continue;
                            if (!string.IsNullOrEmpty(sourceLayer) && !string.Equals(ent.Layer, sourceLayer, StringComparison.OrdinalIgnoreCase)) continue;

                            List<Point3d> verts = null;
                            if (ent is Polyline pl)
                            {
                                verts = new List<Point3d>();
                                for (int i = 0; i < pl.NumberOfVertices; i++) verts.Add(pl.GetPoint3dAt(i));
                            }
                            else if (ent is Polyline3d pl3d)
                            {
                                verts = new List<Point3d>();
                                foreach (ObjectId vid in pl3d)
                                {
                                    var v = tr.GetObject(vid, OpenMode.ForRead) as PolylineVertex3d;
                                    if (v != null) verts.Add(v.Position);
                                }
                            }
                            else if (ent is Line ln)
                            {
                                verts = new List<Point3d> { ln.StartPoint, ln.EndPoint };
                            }

                            if (verts != null && verts.Count >= 2)
                            {
                                profiles.Add(verts);
                            }
                        }
                        catch (Exception ex)
                        {
                            Utils.Logger.Warning($"处理实体失败: {ex.Message}");
                        }
                    }

                    tr.Commit();
                }

                if (profiles.Count == 0) { report = "未找到符合条件的剖面线。"; return false; }

                return GenerateProfiles(doc, profiles, horizontalOffset, out report, progressCallback, shouldContinue);
            }
            catch (Exception ex)
            {
                report = "批量处理异常：" + ex.Message;
                return false;
            }
        }

        public static bool ProcessSelectedProfiles(Document doc, ObjectIdCollection selectedIds, double horizontalOffset, out string report, Action<int, string> progressCallback, Func<bool> shouldContinue = null)
        {
            report = string.Empty;
            if (doc == null) { report = "未找到活动文档"; return false; }
            if (selectedIds == null || selectedIds.Count == 0) { report = "未选择任何对象"; return false; }

            Database db = doc.Database;
            List<List<Point3d>> profiles = new List<List<Point3d>>();

            try
            {
                // 后台线程访问数据库必须先取得文档锁，否则触发 eLockViolation。
                using (DocumentLock dl = doc.LockDocument())
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    foreach (ObjectId id in selectedIds)
                    {
                        try
                        {
                            Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                            if (ent == null) continue;

                            List<Point3d> verts = null;
                            if (ent is Polyline pl)
                            {
                                verts = new List<Point3d>();
                                for (int i = 0; i < pl.NumberOfVertices; i++) verts.Add(pl.GetPoint3dAt(i));
                            }
                            else if (ent is Polyline3d pl3d)
                            {
                                verts = new List<Point3d>();
                                foreach (ObjectId vid in pl3d)
                                {
                                    var v = tr.GetObject(vid, OpenMode.ForRead) as PolylineVertex3d;
                                    if (v != null) verts.Add(v.Position);
                                }
                            }
                            else if (ent is Line ln)
                            {
                                verts = new List<Point3d> { ln.StartPoint, ln.EndPoint };
                            }

                            if (verts != null && verts.Count >= 2)
                            {
                                profiles.Add(verts);
                            }
                        }
                        catch (Exception ex)
                        {
                            Utils.Logger.Warning($"处理实体失败: {ex.Message}");
                        }
                    }

                    tr.Commit();
                }

                if (profiles.Count == 0) { report = "未找到有效的剖面线对象。"; return false; }

                return GenerateProfiles(doc, profiles, horizontalOffset, out report, progressCallback, shouldContinue);
            }
            catch (Exception ex)
            {
                report = "批量处理异常：" + ex.Message;
                return false;
            }
        }

        public static bool ProcessImportedProfiles(Document doc, List<List<Point3d>> profiles, double horizontalOffset, out string report, Action<int, string> progressCallback, Func<bool> shouldContinue = null)
        {
            report = string.Empty;
            if (doc == null) { report = "未找到活动文档"; return false; }
            if (profiles == null || profiles.Count == 0) { report = "未导入任何剖面线"; return false; }

            return GenerateProfiles(doc, profiles, horizontalOffset, out report, progressCallback, shouldContinue);
        }

        private static bool GenerateProfiles(Document doc, List<List<Point3d>> profiles, double horizontalOffset, out string report, Action<int, string> progressCallback, Func<bool> shouldContinue)
        {
            report = string.Empty;

            // V3.7.1：整批只取一次参数快照，循环内复用同一个对象。
            // 旧实现逐条 FromSettings(Current)，批量途中设置若被主面板 / 采集选项 /
            // QP 命令行任一入口写盘，前半批与后半批会用不同的 0 高程模式、图层或钻孔参数。
            CadSectionTool.Utils.QpProfileOptions snapshot =
                CadSectionTool.Utils.QpProfileOptions.FromSettings(
                    CadSectionTool.Services.SettingsService.Instance.Current);
            string snapshotHeader = CadSectionTool.Core.CollectionChoiceSnapshot.Header(snapshot);

            try
            {
                int idx = 0;
                StringBuilder sb = new StringBuilder();
                int total = profiles.Count;
                double currentX = 0;
                sb.AppendLine(snapshotHeader);

                foreach (var verts in profiles)
                {
                    // 取消按钮必须真的能中断循环；逐条检查，已提交的前面几条保留。
                    if (shouldContinue != null && !shouldContinue())
                    {
                        sb.AppendLine("已取消：剩余剖面未处理。");
                        report = "批量处理已取消。\n" + sb.ToString();
                        return false;
                    }

                    if (progressCallback != null)
                        progressCallback(idx, $"正在处理第 {idx + 1}/{total} 条");

                    idx++;
                    // 批量同样只走 QP 定稿链，避免「批量出图」与「单条出图」样式不一致。
                    string collectMsg;
                    // V3.7.1：全批复用同一个 snapshot，不再逐条重读设置。
                    SectionData sd = CadSectionTool.Commands.QpProfileEngine.Collect(
                        doc, verts, ObjectId.Null, snapshot, out collectMsg);
                    if (sd == null)
                    {
                        sb.AppendLine($"第{idx}条：采集失败 - {collectMsg}");
                        if (progressCallback != null)
                            progressCallback(idx, $"第{idx}条：采集失败");
                        continue;
                    }
                    sd.ProfileName = $"剖面{idx}";

                    string countMsg = CadSectionTool.Utils.QpEngineRules.ValidatePointCount(sd.PointCount);
                    if (countMsg != "")
                    {
                        sb.AppendLine($"第{idx}条：{countMsg}，跳过");
                        if (progressCallback != null)
                            progressCallback(idx, $"第{idx}条：{countMsg}，跳过");
                        continue;
                    }

                    Point3d insert = new Point3d(currentX, 0, 0);
                    SectionToolCommand.SaveCurrentSectionData(doc, sd);

                    string genMsg;
                    if (!SectionToolCommand.GenerateProfileDirect(doc, insert, out genMsg))
                    {
                        sb.AppendLine($"第{idx}条：失败 - {genMsg}");
                        if (progressCallback != null)
                            progressCallback(idx, $"第{idx}条：失败");
                        continue;
                    }

                    // QP 成图器不暴露 TotalWidth，按点里程跨度加图框刻度边距推算排版宽度。
                    double minD = double.MaxValue, maxD = double.MinValue;
                    foreach (SectionPoint p in sd.Points)
                    {
                        if (p.Distance < minD) minD = p.Distance;
                        if (p.Distance > maxD) maxD = p.Distance;
                    }
                    double totalWidth = (maxD - minD) + 60.0;
                    currentX += totalWidth + horizontalOffset;

                    sb.AppendLine($"第{idx}条：成功");
                    if (progressCallback != null)
                        progressCallback(idx, $"第{idx}条：成功");
                }

                report = "批量处理完成。\n" + sb.ToString();
                return true;
            }
            catch (Exception ex)
            {
                // 异常路径也保留参数快照，事后能查到本批本来打算用哪套设置。
                report = snapshotHeader + "\n批量处理异常：" + ex.Message;
                return false;
            }
        }
    }
}
