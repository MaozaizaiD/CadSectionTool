using System;
using System.Collections.Generic;

namespace CadSectionTool.Core
{
    /// <summary>
    /// V3.40.0 / S-01 · 非模态窗口在【打开时】捕获的归属声明（CAD-free 值对象）。
    /// DocId 是稳定文档身份，Revision 是打开时的数据版本号，DisplayName 仅用于显示。
    /// 延迟确认时必须按 DocId + Revision 落账，绝不能把"当前活动文档"当提交目标。
    /// </summary>
    public sealed class DocClaim
    {
        public string DocId { get; private set; }
        public int Revision { get; private set; }
        public string DisplayName { get; private set; }

        public DocClaim(string docId, int revision, string displayName)
        {
            DocId = docId ?? SectionSession.NoDocumentKey;
            Revision = revision;
            DisplayName = displayName ?? string.Empty;
        }

        public DocClaim Clone()
        {
            return new DocClaim(DocId, Revision, DisplayName);
        }
    }

    /// <summary>V3.40.0 · 延迟提交判定结果（纯值对象）。</summary>
    public sealed class CommitDecision
    {
        /// <summary>是否把数据写入 claim 捕获的 DocId 缓存。</summary>
        public bool AllowCommit;
        /// <summary>提交成功后，是否刷新当前活动面板（仅当活动文档就是 claim 文档时）。</summary>
        public bool RefreshActivePanel;
        /// <summary>判定原因：ok / closed / stale / none。</summary>
        public string Verdict;
    }

    /// <summary>
    /// V3.40.0 / S-01 · 延迟提交归属闸门（CAD-free 纯函数，可单测）。
    ///
    /// 非模态窗口在打开时捕获 DocClaim；确认时按 claim.DocId 落账，绝不把
    /// "当前活动文档"当提交目标；仅当活动文档就是 claim 文档时才刷新面板。
    /// 源文档已关闭（claimedDocAlive=false）或数据版本已被其他窗口改动
    /// （currentRevision != claim.Revision）时拒绝提交并保留草稿。
    /// </summary>
    public static class DeferredCommit
    {
        public static CommitDecision Evaluate(
            DocClaim claim,
            string activeDocId,
            int currentRevisionOfClaimedDoc,
            bool claimedDocAlive)
        {
            if (claim == null)
                return new CommitDecision { AllowCommit = false, RefreshActivePanel = false, Verdict = "none" };

            // 源文档已关闭：拒绝提交（不落任何文档），保留草稿。
            if (!claimedDocAlive)
                return new CommitDecision { AllowCommit = false, RefreshActivePanel = false, Verdict = "closed" };

            // 版本已被其他窗口改动：拒绝覆盖新值，保留草稿。
            if (currentRevisionOfClaimedDoc != claim.Revision)
                return new CommitDecision { AllowCommit = false, RefreshActivePanel = false, Verdict = "stale" };

            // 允许提交到 claim 捕获的 DocId；只有活动文档就是它时才刷新面板。
            // 关键：RefreshActivePanel 用 claim.DocId 与 activeDocId 比较，
            // 而不是无条件刷新——这正是"切 B 后 A 确认不污染 B 面板"的判据。
            bool refresh = string.Equals(claim.DocId, activeDocId, StringComparison.OrdinalIgnoreCase);
            return new CommitDecision { AllowCommit = true, RefreshActivePanel = refresh, Verdict = "ok" };
        }
    }

    /// <summary>
    /// V3.40.0 / S-04 · 稳定文档身份注册表（CAD-free）。
    /// 命令层把 Document 实例映射为稳定的 externalHandle（不随 SaveAs 改变），
    /// 这里把 handle 映射为与显示名无关的 DocId。
    /// 同一个 handle 恒返回同一 DocId；SaveAs 改名（displayName 变化）不影响身份；
    /// 关闭时 Release 移除映射，重开同名文件得到新身份（空状态）。
    /// </summary>
    public sealed class DocumentIdentityRegistry
    {
        private readonly Dictionary<string, string> _byHandle =
            new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly object _lock = new object();
        private int _seq;

        public int Count { get { lock (_lock) { return _byHandle.Count; } } }

        public string IdFor(string externalHandle, string displayName)
        {
            if (string.IsNullOrEmpty(externalHandle))
                return SectionSession.NoDocumentKey;
            lock (_lock)
            {
                string id;
                if (_byHandle.TryGetValue(externalHandle, out id)) return id;
                _seq++;
                // 稳定 id 与显示名无关：只用自增序号 + 固定前缀，绝不嵌入 doc.Name。
                id = "DOC-" + _seq.ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
                _byHandle[externalHandle] = id;
                return id;
            }
        }

        public bool Release(string externalHandle)
        {
            if (string.IsNullOrEmpty(externalHandle)) return false;
            lock (_lock) { return _byHandle.Remove(externalHandle); }
        }

        public void Clear()
        {
            lock (_lock) { _byHandle.Clear(); }
        }
    }

    /// <summary>
    /// V3.40.0 / S-02 · 采集源切换的失效目标判定（CAD-free 纯函数）。
    /// 切源改变数据口径，所有已打开文档的旧点集都必须失效，不能只清活动文档，
    /// 否则切回旧源文档仍按新口径显示/出图/导出。
    /// </summary>
    public static class SourceInvalidation
    {
        public static List<string> InvalidateTargets(IEnumerable<string> allOpenDocIds, string activeDocId)
        {
            var result = new List<string>();
            if (allOpenDocIds == null) return result;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string id in allOpenDocIds)
            {
                if (string.IsNullOrEmpty(id)) continue;
                if (seen.Add(id)) result.Add(id);
            }
            // 活动文档即使不在列表里也保证被覆盖（防御式）。
            if (!string.IsNullOrEmpty(activeDocId) && seen.Add(activeDocId)) result.Add(activeDocId);
            return result;
        }
    }
}
