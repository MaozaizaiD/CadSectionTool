using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.Geometry;

namespace CadSectionTool.Core
{
    /// <summary>
    /// C05 · 地质录入的「按文档作用域」状态载体（纯数据，CAD-free）。
    /// 只承载与具体剖线绑定的录入：产状、钻孔、样品、地形、剖线顶点、方位角与外推产状；
    /// 显示开关 / 标注颜色 / 图例位置 / 符号像素属于用户偏好，不进作用域（与 GeologyStore.Clear 口径一致）。
    /// </summary>
    public sealed class GeologyScopeState
    {
        public List<AttitudeRecord> Attitudes = new List<AttitudeRecord>();
        public List<Borehole> Boreholes = new List<Borehole>();
        public List<SamplePoint> Samples = new List<SamplePoint>();
        public bool ShowSamples;
        public List<TerrainNode> Terrain = new List<TerrainNode>();
        public List<Point3d> ProfileVertices = new List<Point3d>();
        public double? SectionAzimuth;
        public double StrataDipAzimuth;
        public double StrataTrueDip;

        /// <summary>一步撤销令牌是否随本作用域保存；撤销载荷由 GeologyStore 侧保管。</summary>
        public bool HasClearUndo;
    }

    /// <summary>
    /// C05 · 文档隔离的确定性规则层（CAD-free，可单测）。
    ///
    /// 设计约束：GeologyStore / SampleStore 的静态属性签名是全项目唯一读写口
    /// （调用点 91+55+8+6…），不改成实例属性；本类只做「键 → 状态快照」的确定性存取，
    /// 真正的 Capture/Apply（读写静态属性）放在 GeologyStore 侧，避免循环依赖。
    ///
    /// 回退开关：IsolationEnabled=false 时所有存取为 no-op，行为等同旧版「跨文档工作集」。
    /// </summary>
    public static class GeologyDocumentScope
    {
        private static readonly Dictionary<string, GeologyScopeState> _scopes =
            new Dictionary<string, GeologyScopeState>(StringComparer.OrdinalIgnoreCase);
        private static readonly object _lock = new object();

        /// <summary>默认开启文档隔离；置 false 回退到旧版跨文档工作集口径。</summary>
        public static bool IsolationEnabled = true;

        public static string NormalizeKey(string documentKey)
        {
            return SectionSession.KeyFor(documentKey);
        }

        public static int ScopeCount
        {
            get { lock (_lock) { return _scopes.Count; } }
        }

        public static bool Contains(string documentKey)
        {
            lock (_lock) { return _scopes.ContainsKey(NormalizeKey(documentKey)); }
        }

        /// <summary>存入一份快照（深拷贝由调用方负责）；同键覆盖，隔离关闭时不存。</summary>
        public static void Save(string documentKey, GeologyScopeState state)
        {
            if (!IsolationEnabled) return;
            string key = NormalizeKey(documentKey);
            lock (_lock)
            {
                _scopes[key] = state ?? new GeologyScopeState();
            }
        }

        /// <summary>取出快照引用（调用方负责深拷贝后再写静态属性）；无记录或隔离关闭返回 null。</summary>
        public static GeologyScopeState Load(string documentKey)
        {
            if (!IsolationEnabled) return null;
            string key = NormalizeKey(documentKey);
            lock (_lock)
            {
                GeologyScopeState s;
                return _scopes.TryGetValue(key, out s) ? s : null;
            }
        }

        /// <summary>丢弃某文档的作用域数据（文档销毁时调用）。</summary>
        public static void Drop(string documentKey)
        {
            string key = NormalizeKey(documentKey);
            lock (_lock)
            {
                if (_scopes.ContainsKey(key)) _scopes.Remove(key);
            }
        }

        public static void ClearAll()
        {
            lock (_lock) { _scopes.Clear(); }
        }

        /// <summary>
        /// 切文档判据：仅当隔离开启、键有效且两键不同时才需要 Save/Restore。
        /// 抽成纯函数便于单测覆盖"同键不切、空键不切、关闭不切"。
        /// </summary>
        public static bool ShouldSwitch(string leavingKey, string enteringKey, bool enabled)
        {
            if (!enabled) return false;
            // 原始键为空/空白即视为无文档，不切换（NormalizeKey 会把它们转成 <none>，
            // 必须在归一化前判定，否则空键与真实键会被误判为"不同文档"）。
            if (string.IsNullOrWhiteSpace(leavingKey) || string.IsNullOrWhiteSpace(enteringKey)) return false;
            string a = NormalizeKey(leavingKey);
            string b = NormalizeKey(enteringKey);
            return !string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }
    }
}
