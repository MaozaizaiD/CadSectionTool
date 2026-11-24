using System.Collections.Generic;

namespace CadSectionTool.Core
{
    /// <summary>
    /// V3.23.0 · 当前剖面会话的样品集（内存态）。
    /// 简单单例，避免与已稳定的 SectionSession 流程耦合；出图与预览都从这里取样品。
    /// 后续如需随文档持久化，可在 SaveCurrentSectionData 侧补一个侧车文件。
    /// </summary>
    public static class SampleStore
    {
        /// <summary>当前样品列表（孔号/里程/高程/品位/岩性）。</summary>
        public static List<SamplePoint> Samples { get; set; } = new List<SamplePoint>();

        /// <summary>是否在图面（预览 + 生成的剖面图）叠加样品标记。默认开。</summary>
        public static bool ShowMarkers { get; set; } = true;

        public static void Clear()
        {
            Samples = new List<SamplePoint>();
        }

        public static List<SamplePoint> Clone()
        {
            var list = new List<SamplePoint>();
            if (Samples != null)
                foreach (var s in Samples) list.Add(s.Clone());
            return list;
        }
    }
}
