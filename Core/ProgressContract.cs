using System;
using System.Collections.Generic;
using System.Text;

namespace CadSectionTool.Core
{
    public enum ProgressPhase
    {
        Scan = 0,
        Intersect = 1,
        Sort = 2,
        Draw = 3,
        Done = 4
    }

    public sealed class ProgressState
    {
        public double Percent;
        public ProgressPhase Phase;
        public bool Cancelled;
        public int StepCount;

        public static ProgressState Start()
        {
            return new ProgressState { Percent = 0, Phase = ProgressPhase.Scan, Cancelled = false, StepCount = 0 };
        }
    }

    public sealed class BatchOutcome
    {
        public List<int> FailedIndexes = new List<int>();
        public int Succeeded;
        public int Failed;
        public int Total;

        public string Summary()
        {
            return "批量 " + Total.ToString() + " 条：成功 " + Succeeded.ToString() +
                   " / 失败 " + Failed.ToString() +
                   (FailedIndexes.Count > 0 ? "，失败序号 " + string.Join(",", FailedIndexes.ConvertAll(x => x.ToString())) : "");
        }
    }

    /// <summary>
    /// 长命令进度 / 取消 / 批量的纯逻辑契约（V3.3.0）。
    /// 这些规则不依赖 AutoCAD：进度必须单调不减、阶段只能前进、取消后立即停止；
    /// AutoCAD 侧只负责把状态显示到命令行 / ProgressMeter。
    /// </summary>
    public static class ProgressGuard
    {
        /// <summary>报告一次进度；非法（倒退、阶段回跳、已取消）返回 false 并给出原因。</summary>
        public static bool Report(ProgressState state, ProgressPhase phase, double percent, out string reason)
        {
            reason = "";
            if (state == null) { reason = "进度状态为空"; return false; }
            if (state.Cancelled) { reason = "任务已取消，忽略后续进度"; return false; }
            if (double.IsNaN(percent) || double.IsInfinity(percent) || percent < 0 || percent > 100)
            { reason = "进度百分比越界：" + percent.ToString("F1"); return false; }
            if (percent + 1e-9 < state.Percent)
            { reason = "进度倒退：" + state.Percent.ToString("F1") + " → " + percent.ToString("F1"); return false; }
            if ((int)phase < (int)state.Phase)
            { reason = "阶段回跳：" + state.Phase.ToString() + " → " + phase.ToString(); return false; }
            if ((int)phase > (int)state.Phase + 1)
            { reason = "阶段跳变：" + state.Phase.ToString() + " → " + phase.ToString(); return false; }

            state.Percent = percent;
            state.Phase = phase;
            state.StepCount++;
            return true;
        }

        public static void Cancel(ProgressState state)
        {
            if (state != null) state.Cancelled = true;
        }

        /// <summary>把 N 条任务的成败汇总成失败清单；单条失败不阻断其余任务。</summary>
        public static BatchOutcome Aggregate(IList<bool> results)
        {
            BatchOutcome o = new BatchOutcome();
            if (results == null) return o;
            o.Total = results.Count;
            for (int i = 0; i < results.Count; i++)
            {
                if (results[i]) o.Succeeded++;
                else { o.Failed++; o.FailedIndexes.Add(i + 1); }
            }
            return o;
        }

        /// <summary>崩溃/异常时可复现的最小信息；不含文件名、项目名、坐标等业务数据。</summary>
        public static string CrashReport(string command, int layerCount, int entityCount, string version)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("[剖面工具] 命令异常诊断\r\n");
            sb.Append("  命令：").Append(command ?? "").Append("\r\n");
            sb.Append("  版本：").Append(version ?? "").Append("\r\n");
            sb.Append("  图层数：").Append(layerCount.ToString()).Append("\r\n");
            sb.Append("  实体数：").Append(entityCount.ToString()).Append("\r\n");
            sb.Append("  时间：").Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")).Append("\r\n");
            sb.Append("  建议：先保存图纸副本，再用较小范围重试；如仍复现请连同以上四项反馈。");
            return sb.ToString();
        }
    }
}
