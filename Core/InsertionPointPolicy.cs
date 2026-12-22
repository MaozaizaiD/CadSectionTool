using System;

namespace CadSectionTool.Core
{
    /// <summary>
    /// R2 · 出图插入点策略（CAD-free）。
    /// 默认手动指定：由用户在 CAD 中点选剖面图插入位置；
    /// 需要免拾取时可在【更多设置→采集参数】勾选"视图中心自动落点"。
    /// QPGENA 始终走自动落点，保留为脚本/自动化的稳定入口。
    /// </summary>
    public static class InsertionPointPolicy
    {
        public const int AutoViewCenter = 0;
        public const int ManualPick = 1;

        public static bool IsAuto(int mode)
        {
            // 未知值按出厂默认（手动）回落，避免旧配置/手改 JSON 与默认值行为不一致。
            return mode == AutoViewCenter;
        }

        public static bool ShouldPrompt(int mode)
        {
            return !IsAuto(mode);
        }

        public static int FromAuto(bool auto)
        {
            return auto ? AutoViewCenter : ManualPick;
        }

        public static string Describe(int mode)
        {
            return IsAuto(mode) ? "视图中心自动落点" : "手动指定插入点";
        }
    }
}
