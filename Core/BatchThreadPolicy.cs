using System;

namespace CadSectionTool.Core
{
    /// <summary>
    /// V3.38.0 · 批量执行的线程亲和与分步调度规则（CAD-free 纯规则）。
    ///
    /// AutoCAD .NET API、文档缓存与 GeologyStore 静态会话都要求从 AutoCAD UI 主线程访问。
    /// 旧实现在 ThreadPool(MTA) 线程直接调用这些对象，虽加了 DocumentLock，
    /// 但静态会话仍有跨线程竞争，且模态窗体要求主线程/STA。V3.38.0 起：
    ///   1) 后台线程只允许提出批量请求，不得触碰 CAD 对象；
    ///   2) 批量作业被拆成单步，每步由 UI 线程 BeginInvoke 回投后执行；
    ///   3) 步与步之间回到消息循环，进度窗体可刷新、取消按钮可生效。
    ///
    /// 这里只放确定性判定与文案规则，不引用 AutoCAD / WinForms，便于单测直接覆盖。
    /// </summary>
    public static class BatchThreadPolicy
    {
        /// <summary>作业结束的哨兵索引。</summary>
        public const int Finished = -1;

        /// <summary>当前线程不是 UI 主线程时，必须编组回主线程。</summary>
        public static bool MustMarshalToUiThread(bool onUiThread)
        {
            return !onUiThread;
        }

        /// <summary>首步序号：无任务或已取消时返回 Finished，否则返回 0。</summary>
        public static int FirstIndex(int total, bool cancelled)
        {
            if (cancelled || total <= 0) return Finished;
            return 0;
        }

        /// <summary>下一步序号：取消、越界或末步之后返回 Finished。</summary>
        public static int NextIndex(int index, int total, bool cancelled)
        {
            if (cancelled || total <= 0 || index < 0 || index >= total) return Finished;
            int next = index + 1;
            return next >= total ? Finished : next;
        }

        /// <summary>索引是否表示作业已结束。</summary>
        public static bool IsFinished(int index)
        {
            return index < 0;
        }

        /// <summary>是否应继续投递下一步；total 一并校验，防止脏索引导致重复执行。</summary>
        public static bool ShouldStartNext(int nextIndex, int total, bool cancelled)
        {
            if (cancelled || IsFinished(nextIndex)) return false;
            return nextIndex < total;
        }

        /// <summary>步骤进度文案（0 基索引换算为 1 基显示，与 V3.37.0 一致）。</summary>
        public static string StepLabel(int index, int total)
        {
            return "正在处理第 " + (index + 1) + "/" + total + " 条";
        }

        /// <summary>正常完成时的汇总首行。</summary>
        public static string SummaryLine(int succeeded, int total)
        {
            return "批量处理完成（成功 " + succeeded + "/" + total + "）。";
        }

        /// <summary>取消时的汇总首行。</summary>
        public static string CancelledLine()
        {
            return "批量处理已取消。";
        }
    }
}
