using System;

namespace CadSectionTool.Core
{
    /// <summary>
    /// V365 / P0-3 · 非模态编辑窗的平面图定位归属闸门（CAD-free 纯函数）。
    /// 打开窗体时捕获 DocClaim；双击定位/闪烁前必须核对活动文档仍是 claim 文档。
    /// </summary>
    public static class PlanNavigationGuard
    {
        public static bool Allow(DocClaim claim, string activeDocId)
        {
            if (claim == null || string.IsNullOrEmpty(claim.DocId) ||
                string.Equals(claim.DocId, SectionSession.NoDocumentKey, StringComparison.OrdinalIgnoreCase))
                return false;
            if (string.IsNullOrEmpty(activeDocId)) return false;
            return string.Equals(claim.DocId, activeDocId, StringComparison.OrdinalIgnoreCase);
        }
    }
}
