using System;
using System.Globalization;

namespace CadSectionTool.Core
{
    /// <summary>
    /// V365 / C-P0-2 · 批量选择 DocId + Handle 快照的纯函数口径（CAD-free）。
    /// 选择时只记稳定 DocId 与十六进制句柄，执行前重解析并显式统计失效条目。
    /// </summary>
    public static class BatchSelectionPolicy
    {
        public static bool SameDocument(string claimedDocId, string activeDocId)
        {
            if (string.IsNullOrEmpty(claimedDocId)) return true;
            return !string.IsNullOrEmpty(activeDocId) &&
                   string.Equals(claimedDocId, activeDocId, StringComparison.OrdinalIgnoreCase);
        }

        public static bool TryParseHandle(string hex, out long raw)
        {
            raw = 0;
            if (string.IsNullOrEmpty(hex)) return false;
            return long.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out raw);
        }

        public static string InvalidSummary(int invalid)
        {
            return invalid > 0
                ? "未找到有效的剖面线对象（失效 " +
                  invalid.ToString(CultureInfo.InvariantCulture) +
                  " 条：可能已删除或跨图纸）。"
                : "未找到有效的剖面线对象。";
        }
    }
}
