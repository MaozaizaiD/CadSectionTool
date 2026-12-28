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
    /// <summary>
    /// 批量切剖面服务。
    ///
    /// V3.38.0 线程模型变更：所有 CAD API / 文档缓存 / GeologyStore 静态会话访问都只允许发生在
    /// AutoCAD UI 主线程。旧实现由 ThreadPool(MTA) 直接调 Process*，虽用 DocumentLock 保护数据库，
    /// 但静态会话与模态窗体仍要求主线程。现在入口拆成两步：
    ///   PrepareXxx：在 UI 线程读取剖面线并生成 BatchJob；
    ///   BatchJob.RunOne：在 UI 线程执行一条剖面，单条完成后即返回消息循环。
    /// 旧 ProcessXxx 同步包装仍保留，供非界面调用方与兼容脚本使用；它不创建任何后台线程。
    /// </summary>
    public static class BatchProcessor
    {
        /// <summary>V3.3.0：单条失败不阻断其余任务，这里给出准确的成功/失败清单。</summary>
        public static string Summarize(System.Collections.Generic.IList<bool> results)
        {
            return CadSectionTool.Core.ProgressGuard.Aggregate(results).Summary();
        }

        #region 兼容同步入口（不创建后台线程；调用方必须在 UI 主线程）

        public static bool ProcessLayerProfiles(Document doc, string sourceLayer, double horizontalOffset, out string report)
        {
            return ProcessLayerProfiles(doc, sourceLayer, horizontalOffset, out report, null);
        }

        public static bool ProcessLayerProfiles(Document doc, string sourceLayer, double horizontalOffset, out string report, Action<int, string> progressCallback, Func<bool> shouldContinue = null)
        {
            report = string.Empty;
            BatchJob job;
            if (!PrepareLayerProfiles(doc, sourceLayer, horizontalOffset, out report, out job)) return false;
            return RunJobToEnd(job, out report, progressCallback, shouldContinue);
        }

        public static bool ProcessSelectedProfiles(Document doc, ObjectIdCollection selectedIds, double horizontalOffset, out string report, Action<int, string> progressCallback, Func<bool> shouldContinue = null)
        {
            report = string.Empty;
            BatchJob job;
            if (!PrepareSelectedProfiles(doc, selectedIds, horizontalOffset, out report, out job)) return false;
            return RunJobToEnd(job, out report, progressCallback, shouldContinue);
        }

        public static bool ProcessImportedProfiles(Document doc, List<List<Point3d>> profiles, double horizontalOffset, out string report, Action<int, string> progressCallback, Func<bool> shouldContinue = null)
        {
            report = string.Empty;
            BatchJob job;
            if (!PrepareImportedProfiles(doc, profiles, horizontalOffset, out report, out job)) return false;
            return RunJobToEnd(job, out report, progressCallback, shouldContinue);
        }

        private static bool RunJobToEnd(BatchJob job, out string report, Action<int, string> progressCallback, Func<bool> shouldContinue)
        {
            while (job != null && !job.IsFinished && (shouldContinue == null || shouldContinue()))
            {
                job.RunOne(progressCallback, shouldContinue);
            }
            bool cancelled = shouldContinue != null && !shouldContinue();
            report = job == null ? "批量任务未初始化。" : job.Finish(cancelled);
            int succeeded = job == null ? 0 : job.Succeeded;
            return succeeded > 0;
        }

        #endregion

        #region 作业准备（必须在 UI 主线程调用）

        public static bool PrepareLayerProfiles(Document doc, string sourceLayer, double horizontalOffset, out string report, out BatchJob job)
        {
            report = string.Empty;
            job = null;
            if (doc == null) { report = UiNoticeText.NoDocument; return false; }

            List<List<Point3d>> profiles;
            if (!ReadProfilesFromModelSpace(doc, sourceLayer, out profiles, out report)) return false;
            if (profiles.Count == 0) { report = "未找到符合条件的剖面线。"; return false; }
            return CreateJob(doc, profiles, horizontalOffset, out report, out job);
        }

        public static bool PrepareSelectedProfiles(Document doc, ObjectIdCollection selectedIds, double horizontalOffset, out string report, out BatchJob job)
        {
            report = string.Empty;
            job = null;
            if (doc == null) { report = UiNoticeText.NoDocument; return false; }
            if (selectedIds == null || selectedIds.Count == 0) { report = "未选择任何对象"; return false; }

            List<List<Point3d>> profiles = new List<List<Point3d>>();
            int invalid = 0;
            try
            {
                // 读取同样在主线程执行；DocumentLock 保留以兼容从其它合法上下文调用。
                using (DocumentLock dl = doc.LockDocument())
                using (Transaction tr = doc.Database.TransactionManager.StartTransaction())
                {
                    foreach (ObjectId id in selectedIds)
                    {
                        try
                        {
                            // V365 / C-P0-2 · 拒绝跨库 ObjectId，防止误读新文档同槽位实体。
                            if (id.IsNull || !id.IsValid || id.Database != doc.Database)
                            {
                                invalid++;
                                continue;
                            }
                            Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                            if (ent == null) { invalid++; continue; }

                            List<Point3d> verts = ReadVertices(ent, tr);
                            if (verts != null && verts.Count >= 2) profiles.Add(verts);
                            else invalid++;
                        }
                        catch (Exception ex)
                        {
                            invalid++;
                            Utils.Logger.Warning($"处理实体失败: {ex.Message}");
                        }
                    }
                    tr.Commit();
                }
            }
            catch (Exception ex)
            {
                report = UiNoticeText.OperationFailed("批量处理", ex.Message);
                return false;
            }

            if (profiles.Count == 0)
            {
                report = CadSectionTool.Core.BatchSelectionPolicy.InvalidSummary(invalid);
                return false;
            }
            return CreateJob(doc, profiles, horizontalOffset, out report, out job);
        }

        /// <summary>
        /// V365 / C-P0-2 · 按选择时捕获的 DocId + Handle 快照重新解析实体。
        /// 禁止跨命令缓存 ObjectId：切图或删实体后按句柄在当前库重解析，逐条失效计数并回显。
        /// </summary>
        public static bool PrepareSelectedHandles(
            Document doc, string claimedDocId, IList<string> handles,
            double horizontalOffset, out string report, out BatchJob job)
        {
            report = string.Empty;
            job = null;
            if (doc == null) { report = UiNoticeText.NoDocument; return false; }
            if (handles == null || handles.Count == 0) { report = "未选择任何对象"; return false; }

            string activeDocId = CadSectionTool.Commands.SectionToolCommand.SessionKeyOf(doc);
            if (!BatchSelectionPolicy.SameDocument(claimedDocId, activeDocId))
            {
                report = "所选剖面线来自其他图纸，请切回原图纸后重试。";
                return false;
            }

            List<List<Point3d>> profiles = new List<List<Point3d>>();
            int invalid = 0;
            try
            {
                using (DocumentLock dl = doc.LockDocument())
                using (Transaction tr = doc.Database.TransactionManager.StartTransaction())
                {
                    foreach (string h in handles)
                    {
                        ObjectId id = ObjectId.Null;
                        try
                        {
                            long raw;
                            if (!BatchSelectionPolicy.TryParseHandle(h, out raw))
                            {
                                invalid++;
                                continue;
                            }
                            id = doc.Database.GetObjectId(false, new Handle(raw), 0);
                            if (id.IsNull || !id.IsValid) { invalid++; continue; }
                            Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                            if (ent == null) { invalid++; continue; }
                            List<Point3d> verts = ReadVertices(ent, tr);
                            if (verts != null && verts.Count >= 2) profiles.Add(verts);
                            else invalid++;
                        }
                        catch (Exception ex)
                        {
                            invalid++;
                            Utils.Logger.Warning($"按句柄解析剖面线失败 Handle={h}: {ex.Message}");
                        }
                    }
                    tr.Commit();
                }
            }
            catch (Exception ex)
            {
                report = UiNoticeText.OperationFailed("批量处理", ex.Message);
                return false;
            }

            if (profiles.Count == 0)
            {
                report = CadSectionTool.Core.BatchSelectionPolicy.InvalidSummary(invalid);
                return false;
            }
            return CreateJob(doc, profiles, horizontalOffset, out report, out job);
        }

        public static bool PrepareImportedProfiles(Document doc, List<List<Point3d>> profiles, double horizontalOffset, out string report, out BatchJob job)
        {
            report = string.Empty;
            job = null;
            if (doc == null) { report = UiNoticeText.NoDocument; return false; }
            if (profiles == null || profiles.Count == 0) { report = "未导入任何剖面线"; return false; }
            return CreateJob(doc, profiles, horizontalOffset, out report, out job);
        }

        private static bool ReadProfilesFromModelSpace(Document doc, string sourceLayer, out List<List<Point3d>> profiles, out string report)
        {
            profiles = new List<List<Point3d>>();
            report = string.Empty;
            try
            {
                using (DocumentLock dl = doc.LockDocument())
                using (Transaction tr = doc.Database.TransactionManager.StartTransaction())
                {
                    BlockTable bt = tr.GetObject(doc.Database.BlockTableId, OpenMode.ForRead) as BlockTable;
                    BlockTableRecord ms = tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead) as BlockTableRecord;

                    foreach (ObjectId id in ms)
                    {
                        try
                        {
                            Entity ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                            if (ent == null) continue;
                            if (!string.IsNullOrEmpty(sourceLayer) &&
                                !string.Equals(ent.Layer, sourceLayer, StringComparison.OrdinalIgnoreCase)) continue;

                            List<Point3d> verts = ReadVertices(ent, tr);
                            if (verts != null && verts.Count >= 2) profiles.Add(verts);
                        }
                        catch (Exception ex)
                        {
                            Utils.Logger.Warning($"处理实体失败: {ex.Message}");
                        }
                    }
                    tr.Commit();
                }
                return true;
            }
            catch (Exception ex)
            {
                report = UiNoticeText.OperationFailed("批量处理", ex.Message);
                return false;
            }
        }

        private static List<Point3d> ReadVertices(Entity ent, Transaction tr)
        {
            Polyline pl = ent as Polyline;
            if (pl != null)
            {
                List<Point3d> verts = new List<Point3d>();
                for (int i = 0; i < pl.NumberOfVertices; i++) verts.Add(pl.GetPoint3dAt(i));
                return verts;
            }
            Polyline3d pl3d = ent as Polyline3d;
            if (pl3d != null)
            {
                List<Point3d> verts = new List<Point3d>();
                foreach (ObjectId vid in pl3d)
                {
                    PolylineVertex3d v = tr.GetObject(vid, OpenMode.ForRead) as PolylineVertex3d;
                    if (v != null) verts.Add(v.Position);
                }
                return verts;
            }
            Line ln = ent as Line;
            if (ln != null) return new List<Point3d> { ln.StartPoint, ln.EndPoint };
            return null;
        }

        private static bool CreateJob(Document doc, List<List<Point3d>> profiles, double horizontalOffset, out string report, out BatchJob job)
        {
            report = string.Empty;
            // V3.7.1：整批只取一次参数快照，循环内复用同一个对象。
            // 旧实现逐条 FromSettings(Current)，批量途中设置若被主面板 / 采集选项 /
            // QP 命令行任一入口写盘，前半批与后半批会用不同的 0 高程模式、图层或钻孔参数。
            CadSectionTool.Utils.QpProfileOptions snapshot =
                CadSectionTool.Utils.QpProfileOptions.FromSettings(
                    CadSectionTool.Services.SettingsService.Instance.Current);
            job = new BatchJob(doc, profiles, horizontalOffset, snapshot);
            return true;
        }

        #endregion

        /// <summary>单条批量步骤的结果，供 UI 决定是否投递下一步或收尾。</summary>
        public sealed class BatchStepOutcome
        {
            public int Index;
            public bool Success;
            public bool Skipped;
            public bool Done;
            public string Message;
        }

        /// <summary>
        /// 可单步执行的批量作业。由 PrepareXxx 创建；RunOne 必须在 UI 主线程调用，
        /// 一次只处理一条剖面并立即返回，使消息循环有机会刷新进度与响应取消。
        /// </summary>
        public sealed class BatchJob
        {
            private readonly Document _doc;
            private readonly List<List<Point3d>> _profiles;
            private readonly double _horizontalOffset;
            private readonly CadSectionTool.Utils.QpProfileOptions snapshot;
            private readonly StringBuilder sb = new StringBuilder();
            private readonly string snapshotHeader;
            private double _currentX;

            internal BatchJob(Document doc, List<List<Point3d>> profiles, double horizontalOffset,
                CadSectionTool.Utils.QpProfileOptions snapshot)
            {
                _doc = doc;
                _profiles = profiles;
                _horizontalOffset = horizontalOffset;
                this.snapshot = snapshot;
                NextIndex = CadSectionTool.Core.BatchThreadPolicy.FirstIndex(profiles.Count, false);
                snapshotHeader = CadSectionTool.Core.CollectionChoiceSnapshot.Header(snapshot);
                sb.AppendLine(snapshotHeader);
            }

            /// <summary>下一条 0 基序号；-1 表示已结束。</summary>
            public int NextIndex { get; private set; }

            public int Total { get { return _profiles.Count; } }

            public int Succeeded { get; private set; }

            public bool IsFinished { get { return CadSectionTool.Core.BatchThreadPolicy.IsFinished(NextIndex); } }

            public BatchStepOutcome RunOne(Action<int, string> progressCallback, Func<bool> shouldContinue)
            {
                int zero = NextIndex;
                if (IsFinished || (shouldContinue != null && !shouldContinue()))
                {
                    NextIndex = CadSectionTool.Core.BatchThreadPolicy.Finished;
                    return new BatchStepOutcome
                    {
                        Index = zero, Success = false, Skipped = true, Done = true,
                        Message = "已取消：剩余剖面未处理。"
                    };
                }

                int one = zero + 1;
                if (progressCallback != null)
                    progressCallback(zero, CadSectionTool.Core.BatchThreadPolicy.StepLabel(zero, Total));

                BatchStepOutcome outcome = new BatchStepOutcome { Index = zero, Success = false };

                try
                {
                    List<Point3d> verts = _profiles[zero];
                    string collectMsg;
                    // V3.7.1：全批复用同一个 snapshot，不再逐条重读设置。
                    SectionData sd = CadSectionTool.Commands.QpProfileEngine.Collect(
                        _doc, verts, ObjectId.Null, snapshot, out collectMsg, true);
                    if (sd == null)
                    {
                        outcome.Message = $"第{one}条：采集失败 - {collectMsg}";
                        AppendFailure(outcome, progressCallback);
                        Advance(zero);
                        return outcome;
                    }
                    sd.ProfileName = $"剖面{one}";

                    string countMsg = CadSectionTool.Utils.QpEngineRules.ValidatePointCount(sd.PointCount);
                    if (countMsg != "")
                    {
                        outcome.Message = $"第{one}条：{countMsg}，跳过";
                        AppendFailure(outcome, progressCallback);
                        Advance(zero);
                        return outcome;
                    }

                    Point3d insert = new Point3d(_currentX, 0, 0);
                    SectionToolCommand.SaveCurrentSectionData(_doc, sd);

                    string genMsg;
                    // R2/P2-4 · 批量静默：不弹体检单 / 预览确认（批量无人值守）。
                    Document doc = _doc;
                    if (!SectionToolCommand.GenerateProfileDirect(doc, insert, out genMsg, true))
                    {
                        outcome.Message = $"第{one}条：失败 - {genMsg}";
                        AppendFailure(outcome, progressCallback);
                        Advance(zero);
                        return outcome;
                    }

                    // QP 成图器不暴露 TotalWidth，按点里程跨度加图框刻度边距推算排版宽度。
                    double minD = double.MaxValue, maxD = double.MinValue;
                    foreach (SectionPoint p in sd.Points)
                    {
                        if (p.Distance < minD) minD = p.Distance;
                        if (p.Distance > maxD) maxD = p.Distance;
                    }
                    double totalWidth = (maxD - minD) + 60.0;
                    _currentX += totalWidth + _horizontalOffset;

                    outcome.Success = true;
                    outcome.Message = $"第{one}条：成功";
                    Succeeded++;
                    sb.AppendLine(outcome.Message);
                    if (progressCallback != null) progressCallback(zero, outcome.Message);
                }
                catch (Exception ex)
                {
                    outcome.Message = $"第{one}条：异常 - {ex.Message}";
                    sb.AppendLine(outcome.Message);
                    // 异常日志同样带参数快照，便于事后核对本批原本采用哪套设置。
                    string report = snapshotHeader + "\n" + UiNoticeText.OperationFailed("批量处理", ex.Message);
                    Utils.Logger.Error(report, ex);
                    if (progressCallback != null) progressCallback(zero, outcome.Message);
                }

                Advance(zero);
                return outcome;
            }

            private void AppendFailure(BatchStepOutcome outcome, Action<int, string> progressCallback)
            {
                outcome.Skipped = true;
                sb.AppendLine(outcome.Message);
                if (progressCallback != null) progressCallback(outcome.Index, outcome.Message);
            }

            private void Advance(int zero)
            {
                NextIndex = CadSectionTool.Core.BatchThreadPolicy.NextIndex(zero, Total, false);
            }

            /// <summary>整批结束后的报告文本；cancelled 为真时保留 V3.7.1 的取消首行。</summary>
            public string Finish(bool cancelled)
            {
                string head = cancelled
                    ? CadSectionTool.Core.BatchThreadPolicy.CancelledLine()
                    : CadSectionTool.Core.BatchThreadPolicy.SummaryLine(Succeeded, Total);
                return head + "\n" + sb.ToString();
            }
        }
    }
}
