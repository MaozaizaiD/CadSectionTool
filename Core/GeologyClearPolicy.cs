using System;

namespace CadSectionTool.Core
{
    /// <summary>
    /// R3 · 地质录入清空策略（CAD-free）。
    /// 切换剖面线会清掉与里程绑定的录入；有内容时先提示，确认后允许一步撤销。
    /// 批量/无人值守链路传 silent=true，避免每条剖面弹窗；撤销令牌只保留最后一次。
    /// </summary>
    public static class GeologyClearPolicy
    {
        public static bool ShouldPrompt(int attitudes, int boreholes, int samples, bool silent)
        {
            if (silent) return false;
            return attitudes > 0 || boreholes > 0 || samples > 0;
        }

        public static string Prompt(int attitudes, int boreholes, int samples)
        {
            return "切换剖面线将清空上一条剖面的地质录入（产状 " + attitudes +
                   " / 钻孔 " + boreholes + " / 样品 " + samples +
                   "）。\r\n确认后仍可在【地质工具箱→钻孔/分层】点击「撤销清空」恢复一次。\r\n" +
                   "选择【否】则保留旧录入并取消本次采集。";
        }

        public static string ClearedMessage(bool undoable)
        {
            return undoable
                ? "已为新剖面线清空旧地质录入（可在地质工具箱撤销一次）。"
                : "已为新剖面线清空旧地质录入（批量静默）。";
        }

        public static string KeptMessage()
        {
            return "用户选择保留旧地质录入，已取消本次采集。";
        }
    }
}
