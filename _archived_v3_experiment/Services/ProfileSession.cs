using System.Collections.Generic;
using Autodesk.AutoCAD.ApplicationServices;
using CadSectionTool.Core;

namespace CadSectionTool.Services
{
    /// <summary>
    /// 文档级剖面数据会话：按 Document 隔离当前剖面数据。
    /// 读写加锁，并在每次访问时惰性回收已关闭文档的条目，避免静态字典长期持有
    /// 已释放的 Document / Database。该类不引用 WinForms，也不反向依赖命令层，
    /// 命令层与界面层共用同一份数据，消除跨层静态字典耦合。
    /// </summary>
    public static class ProfileSession
    {
        private static readonly Dictionary<Document, SectionData> _cache =
            new Dictionary<Document, SectionData>();
        private static readonly object _sync = new object();

        /// <summary>保存当前文档的剖面数据（覆盖同文档旧值）。</summary>
        public static void Save(Document doc, SectionData data)
        {
            if (doc == null) return;
            PurgeClosedDocuments();
            lock (_sync)
            {
                _cache[doc] = data;
            }
        }

        /// <summary>读取当前文档的剖面数据；不存在返回 null。</summary>
        public static SectionData Get(Document doc)
        {
            if (doc == null) return null;
            PurgeClosedDocuments();
            lock (_sync)
            {
                SectionData data;
                return _cache.TryGetValue(doc, out data) ? data : null;
            }
        }

        /// <summary>清除指定文档的数据（重置按钮使用）。</summary>
        public static void Clear(Document doc)
        {
            if (doc == null) return;
            lock (_sync)
            {
                _cache.Remove(doc);
            }
        }

        /// <summary>当前缓存条目数，供诊断与测试使用。</summary>
        public static int Count
        {
            get { lock (_sync) { return _cache.Count; } }
        }

        /// <summary>插件卸载时清空全部文档数据。</summary>
        public static void Shutdown()
        {
            lock (_sync) { _cache.Clear(); }
        }

        private static void PurgeClosedDocuments()
        {
            lock (_sync)
            {
                List<Document> dead = new List<Document>();
                foreach (Document key in _cache.Keys)
                {
                    if (key == null || key.IsDisposed) dead.Add(key);
                }
                foreach (Document key in dead) _cache.Remove(key);
            }
        }
    }
}
