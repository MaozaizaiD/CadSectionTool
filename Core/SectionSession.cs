using System;
using System.Collections.Generic;

namespace CadSectionTool.Core
{
    /// <summary>
    /// A2 · 按文档隔离的剖面会话状态（CAD-free）。
    ///
    /// 只保存流程状态，不保存 SectionData 实体：实体仍由
    /// SectionToolCommand 的按文档缓存持有（那里持有 CAD 对象，
    /// 不能进入纯函数层）。面板、命令层、预览入口全部读写这里的同一份状态，
    /// 取代原先散落在 MainPaletteForm 的 _currentData / _previewed / _generated。
    /// </summary>
    public sealed class SectionSessionState
    {
        public string DocumentKey { get; set; }
        public bool HasData { get; set; }
        public int PointCount { get; set; }
        public bool Previewed { get; set; }
        public bool Generated { get; set; }
        public bool Busy { get; set; }

        /// <summary>当前设置版本（由 SettingsService.Version 提供）。</summary>
        public int SettingsVersion { get; set; }

        /// <summary>最后一次成功出图时的设置版本。</summary>
        public int DrawnSettingsVersion { get; set; }

        /// <summary>B1 · 已出过图但设置又变了：图面还是旧设置，需要提示重新出图。</summary>
        public bool Stale
        {
            get { return Generated && DrawnSettingsVersion != SettingsVersion; }
        }

        public SectionSessionState Clone()
        {
            return new SectionSessionState
            {
                DocumentKey = DocumentKey,
                HasData = HasData,
                PointCount = PointCount,
                Previewed = Previewed,
                Generated = Generated,
                Busy = Busy,
                SettingsVersion = SettingsVersion,
                DrawnSettingsVersion = DrawnSettingsVersion
            };
        }
    }

    /// <summary>
    /// 会话注册表 + 状态迁移纯函数。注册表本身只含 string / bool / int，
    /// 因而可在不引用 AutoCAD 程序集的确定性单测里直接调用。
    /// </summary>
    public static class SectionSession
    {
        public const string NoDocumentKey = "<none>";
        private static readonly Dictionary<string, SectionSessionState> _map =
            new Dictionary<string, SectionSessionState>(StringComparer.OrdinalIgnoreCase);
        private static readonly object _lock = new object();

        public static string KeyFor(string documentName)
        {
            return string.IsNullOrEmpty(documentName) ? NoDocumentKey : documentName;
        }

        /// <summary>
        /// V3.41.3 · 采集源切换是否必须让已有数据失效。previous=-1 表示尚未记录基准，不误清。
        /// 采集源属于数据口径，切换后旧点集不能继续以新模式标题预览/出图/导出。
        /// </summary>
        public static bool ShouldInvalidateOnSourceChange(int previous, int current)
        {
            return previous >= 0 && current >= 0 && previous != current;
        }

        public static SectionSessionState For(string documentKey)
        {
            string key = KeyFor(documentKey);
            lock (_lock)
            {
                SectionSessionState s;
                if (!_map.TryGetValue(key, out s))
                {
                    s = new SectionSessionState { DocumentKey = key };
                    _map.Add(key, s);
                }
                return s;
            }
        }

        /// <summary>只读快照，供步骤决策与单测断言使用，避免外部改动注册表内对象。</summary>
        public static SectionSessionState Snapshot(string documentKey)
        {
            SectionSessionState s = For(documentKey);
            lock (_lock) { return s.Clone(); }
        }

        public static void MarkData(string documentKey, int pointCount)
        {
            SectionSessionState s = For(documentKey);
            lock (_lock)
            {
                s.HasData = pointCount > 0;
                s.PointCount = pointCount;
                // 新数据一律使预览 / 出图标记失效，杜绝"换了一条线还显示上一条已出图"。
                s.Previewed = false;
                s.Generated = false;
            }
        }

        /// <summary>
        /// 第1轮 S2 · 文档切回时的状态恢复。
        /// 数据实体缓存按 Document 对象长期保留，而流程状态按 key 隔离；
        /// 若切走期间会话被清、但该文档缓存仍有数据，按点数回填 HasData/PointCount。
        /// 刻意不动 Previewed/Generated/DrawnSettingsVersion：那属于"已做过什么"的流程事实，
        /// 一旦丢失不能伪恢复成已出图（宁可让用户重新预览/出图，也不误报状态、误交付旧图）。
        /// 返回 true 表示确实回填了。
        /// </summary>
        public static bool RestoreDataIfMissing(string documentKey, int pointCount)
        {
            SectionSessionState s = For(documentKey);
            lock (_lock)
            {
                if (s.HasData || pointCount <= 0) return false;
                s.HasData = true;
                s.PointCount = pointCount;
                return true;
            }
        }

        /// <summary>第1轮 S2 · 文档关闭时移除会话条目，替代切换时的 PurgeExcept 清理，避免长期累积。</summary>
        public static bool Remove(string documentKey)
        {
            string key = KeyFor(documentKey);
            lock (_lock) { return _map.Remove(key); }
        }

        /// <summary>
        /// 第1轮 S2 · 按需清理：只移除"既非活动文档、又没有数据"的空壳会话。
        /// 与 PurgeExcept 的区别：有数据的文档会话一律保留（切回时状态不脱钩），
        /// 只有真正空置的条目才回收，避免随打开过的文档数无限累积。
        /// 返回实际移除数。
        /// </summary>
        public static int PruneEmptyExcept(string activeDocumentKey)
        {
            string keep = KeyFor(activeDocumentKey);
            lock (_lock)
            {
                List<string> dead = new List<string>();
                foreach (var kv in _map)
                {
                    if (string.Equals(kv.Key, keep, StringComparison.OrdinalIgnoreCase)) continue;
                    if (!kv.Value.HasData) dead.Add(kv.Key);
                }
                foreach (string k in dead) _map.Remove(k);
                return dead.Count;
            }
        }

        public static void MarkPreviewed(string documentKey)
        {
            SectionSessionState s = For(documentKey);
            lock (_lock) { s.Previewed = true; }
        }

        public static void MarkGenerated(string documentKey)
        {
            SectionSessionState s = For(documentKey);
            lock (_lock)
            {
                s.Generated = true;
                s.DrawnSettingsVersion = s.SettingsVersion;
            }
        }

        public static void SetSettingsVersion(string documentKey, int version)
        {
            SectionSessionState s = For(documentKey);
            lock (_lock) { s.SettingsVersion = version; }
        }

        public static void SetBusy(string documentKey, bool busy)
        {
            SectionSessionState s = For(documentKey);
            lock (_lock) { s.Busy = busy; }
        }

        /// <summary>重置：清数据、清标记、解除忙；保留设置版本（设置本身没被重置）。</summary>
        public static void Reset(string documentKey)
        {
            SectionSessionState s = For(documentKey);
            lock (_lock)
            {
                s.HasData = false;
                s.PointCount = 0;
                s.Previewed = false;
                s.Generated = false;
                s.Busy = false;
                s.DrawnSettingsVersion = s.SettingsVersion;
            }
        }

        /// <summary>文档切换：只保留当前活动文档的会话，避免切回旧图时把上张图的标记带过来。</summary>
        public static int PurgeExcept(string activeDocumentKey)
        {
            string keep = KeyFor(activeDocumentKey);
            lock (_lock)
            {
                List<string> dead = new List<string>();
                foreach (string k in _map.Keys)
                    if (!string.Equals(k, keep, StringComparison.OrdinalIgnoreCase)) dead.Add(k);
                foreach (string k in dead) _map.Remove(k);
                return dead.Count;
            }
        }

        public static int Count
        {
            get { lock (_lock) { return _map.Count; } }
        }

        public static void Clear()
        {
            lock (_lock) { _map.Clear(); }
        }

        /// <summary>下一步该做什么：由会话状态唯一推导，不再靠弹模态框追问用户。</summary>
        public static string Guidance(SectionSessionState s)
        {
            if (s == null) return "下一步：选择剖面线或逐点拾取折线";
            if (!s.HasData || s.PointCount < 2) return "下一步：选择剖面线或逐点拾取折线";
            // V3.28.1：引导文案必须写面板上真实存在的按钮名。旧文案曾多写一个「图」字，
            // 而按钮文字是「生成剖面」，新手照状态栏找按钮时会对不上。
            if (s.Stale) return "设置已变更，当前图面仍是旧设置；建议点击【生成剖面】重新出图";
            if (!s.Previewed) return "采集完成，下一步：点击【预览】确认形态，或直接【生成剖面】";
            if (!s.Generated) return "预览完成，下一步：点击【生成剖面】";
            return "已出图，可继续编辑数据 / 导出 / 反向 / 重新出图";
        }

        public static string StaleText(SectionSessionState s)
        {
            if (s == null || !s.Stale) return "";
            return StepState.StaleSuffix;
        }
    }
}
