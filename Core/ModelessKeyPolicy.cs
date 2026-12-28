namespace CadSectionTool.Core
{
    /// <summary>
    /// V365 / P0-4 · 非模态单例窗体的复合键（CAD-free 纯函数）。
    /// 键由稳定 DocId 与窗体类型名组成，保证不同文档的同类型窗体互不抢占。
    /// </summary>
    public static class ModelessKeyPolicy
    {
        public const string NoDocumentBucket = "<none>";

        public static string Build(string docId, string formTypeName)
        {
            string bucket = string.IsNullOrEmpty(docId) ? NoDocumentBucket : docId;
            string type = formTypeName ?? string.Empty;
            return bucket + "|" + type;
        }

        public static bool SameBucket(string key, string docId, string formTypeName)
        {
            return string.Equals(key, Build(docId, formTypeName), System.StringComparison.Ordinal);
        }
    }
}
