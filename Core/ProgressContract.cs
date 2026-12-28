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
    /// V3.41.0 / G-09 · 交点去重状态机（CAD-free）。
    /// legacy 逐段法在曲线折点处，相邻两段可能各求交一次产生重复点。
    /// 只与上一次落账点比较（相邻段重复是局部现象），里程/Handle/高程三者同时相同才判重复，
    /// 避免误删同里程不同点，也避免 O(n²) 全表扫描。
    /// </summary>
    public sealed class IntersectionDedupTracker
    {
        private readonly double _tol;
        private bool _hasLast;
        private double _lastMileage;
        private string _lastHandle;
        private double _lastElevation;

        public int SkippedCount { get; private set; }

        public IntersectionDedupTracker(double tol)
        {
            _tol = tol > 0 ? tol : 1e-6;
        }

        /// <summary>返回 true 表示新点可落账；false 表示与上一重复点相同，跳过。</summary>
        public bool TryAdd(double mileage, string handle, double elevation)
        {
            if (_hasLast &&
                Math.Abs(mileage - _lastMileage) <= _tol &&
                string.Equals(handle ?? "", _lastHandle ?? "", StringComparison.Ordinal) &&
                Math.Abs(elevation - _lastElevation) <= _tol)
            {
                SkippedCount++;
                return false;
            }
            _lastMileage = mileage;
            _lastHandle = handle ?? "";
            _lastElevation = elevation;
            _hasLast = true;
            return true;
        }

        public void Reset()
        {
            _hasLast = false;
            SkippedCount = 0;
        }
    }

    /// <summary>
    /// V3.41.0 / G-15 · 采集完成状态判定结果（CAD-free）。
    /// Complete=true 才可当"采集完成"落账；否则是部分结果，必须显式提示用户。
    /// Severity：0=正常，1=部分（取消/截断），2=异常（执行出错）。
    /// </summary>
    public sealed class CollectionCompletenessDecision
    {
        public bool Complete;
        public int Severity;
        public string Message;
    }

    /// <summary>
    /// V3.41.0 / G-15 · 采集完整性决策纯函数。
    /// 把「异常 + 取消 + 嵌套截断 + 点数」四路输入映射为唯一的完成状态与回显消息，
    /// 杜绝"吞异常返回部分点却称采集完成"的 fail-open。
    /// </summary>
    public static class CollectionCompleteness
    {
        public static CollectionCompletenessDecision Decide(
            int pointCount, bool cancelled, bool hadError, bool nestedTruncated,
            int xDataErrorCount = 0, int sampleFailureCount = 0)
        {
            CollectionCompletenessDecision d = new CollectionCompletenessDecision();
            string prefix = "采集" + pointCount.ToString() + " 个点";
            // V369 / C-P1-1 + C-P2-3 · XData 读取异常与弧长采样失败均属执行级不完整，
            // 必须进入同一决策并硬阻断出图；无异常时消息与既有口径逐字一致。
            bool sourceError = xDataErrorCount > 0 || sampleFailureCount > 0;
            if (hadError || sourceError)
            {
                d.Complete = false;
                d.Severity = 2;
                string detail = "";
                if (xDataErrorCount > 0)
                    detail += "CASS XData 读取异常 " + xDataErrorCount.ToString() + " 次；";
                if (sampleFailureCount > 0)
                    detail += "剖面线弧长采样失败 " + sampleFailureCount.ToString() +
                              " 次（建议改用分段直线或圆弧）；";
                d.Message = prefix + "，但执行发生异常" +
                    (detail.Length > 0 ? "：" + detail : "") +
                    "结果不完整，请勿直接保存；建议先保存图纸副本后重试";
            }
            else if (cancelled)
            {
                d.Complete = false;
                d.Severity = 1;
                d.Message = prefix + "，但已被用户取消，结果不完整，请勿直接保存";
            }
            else if (nestedTruncated)
            {
                d.Complete = false;
                d.Severity = 1;
                d.Message = prefix + "，但嵌套实体超限被截断，结果不完整；" +
                            "可在设置中提高上限或关闭块/参照采集后重试";
            }
            else
            {
                d.Complete = true;
                d.Severity = 0;
                d.Message = prefix + "，采集完成";
            }
            return d;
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
            { reason = "进度百分比越界：" + percent.ToString("F1", System.Globalization.CultureInfo.InvariantCulture); return false; }
            if (percent + 1e-9 < state.Percent)
            { reason = "进度倒退：" + state.Percent.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + " → " + percent.ToString("F1", System.Globalization.CultureInfo.InvariantCulture); return false; }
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
