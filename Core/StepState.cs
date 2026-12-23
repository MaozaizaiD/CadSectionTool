using System;
using System.Text;

namespace CadSectionTool.Core
{
    public enum StepMark { Done, Current, Available, Locked }

    /// <summary>
    /// A3 · 步骤链的唯一决策结果（CAD-free）。
    /// 旧实现把按钮 Enabled 分散写在 RefreshStepState 与 SetBusy 两处，
    /// 且步骤标记只进状态栏、不参与按钮判定 —— 步骤链是"显示层"而不是流程控制器。
    /// 现在全部由 From(session, busy) 一次算出，面板只负责把结果贴到控件上。
    /// </summary>
    public sealed class StepState
    {
        public const string StaleSuffix = " | 设置已变更，建议重新出图";

        public StepMark SelectLine { get; set; }
        public StepMark Collect { get; set; }
        public StepMark Preview { get; set; }
        public StepMark Draw { get; set; }
        public StepMark PostProcess { get; set; }

        public bool SelectEnabled { get; set; }
        public bool PickEnabled { get; set; }
        public bool EditEnabled { get; set; }
        public bool PreviewEnabled { get; set; }
        public bool ExportEnabled { get; set; }
        public bool StatsEnabled { get; set; }
        public bool ReverseEnabled { get; set; }
        public bool GenerateEnabled { get; set; }
        public bool ResetEnabled { get; set; }

        public string StatusText { get; set; }
        public string Hint { get; set; }
        public bool Stale { get; set; }
        public bool HasData { get; set; }
        public int PointCount { get; set; }

        /// <summary>唯一的按钮 / 步骤判定入口。</summary>
        public static StepState From(SectionSessionState s, bool busy)
        {
            SectionSessionState state = s ?? new SectionSessionState();
            bool hasData = state.HasData && state.PointCount >= 2;
            bool stale = state.Stale;

            StepState st = new StepState();
            st.HasData = hasData;
            st.PointCount = state.PointCount;
            st.Stale = stale;

            // ①选线 ②采集 ③预览 ④出图 ⑤后处理
            st.SelectLine = hasData ? StepMark.Done : StepMark.Current;
            st.Collect = hasData ? StepMark.Done : StepMark.Locked;
            st.Preview = state.Previewed ? StepMark.Done : (hasData ? StepMark.Current : StepMark.Locked);
            st.Draw = state.Generated && !stale
                ? StepMark.Done
                : (hasData ? (state.Previewed ? StepMark.Current : StepMark.Available) : StepMark.Locked);
            st.PostProcess = hasData
                ? (state.Generated ? StepMark.Done : StepMark.Available)
                : StepMark.Locked;

            // 未选线时所有后处理按钮全锁；忙时所有操作按钮全锁（含导出/统计，旧实现漏了）。
            st.SelectEnabled = !busy;
            st.PickEnabled = !busy;
            st.EditEnabled = !busy && hasData;
            st.PreviewEnabled = !busy && hasData;
            st.ExportEnabled = !busy && hasData;
            st.StatsEnabled = !busy && hasData;
            st.ReverseEnabled = !busy && hasData;
            // 预览是推荐步骤，不是硬性门槛：熟练用户仍可一步出图，
            // 但状态栏会把 ③预览 明确标为"当前"，形成可见引导而非模态打断。
            st.GenerateEnabled = !busy && hasData;
            st.ResetEnabled = !busy;

            st.StatusText = BuildStatusText(st);
            st.Hint = SectionSession.Guidance(state);
            return st;
        }

        private static string BuildStatusText(StepState st)
        {
            // A11 步骤对齐（V3.42.1）：展示层收敛为 4 步，与面板真实按钮一一对应。
            // ①选线（含自动采集，Collect 并入）②编辑（数据编辑，hasData 后可用）
            // ③预览 ④出图（含后处理导出/统计，PostProcess 并入）。
            // 内部 5 个 StepMark 字段仍保留，按钮可用性判定逻辑不变，仅展示合并。
            StepMark edit = st.HasData ? (st.Draw == StepMark.Done ? StepMark.Done : StepMark.Available) : StepMark.Locked;
            StringBuilder sb = new StringBuilder();
            sb.Append("步骤 ");
            sb.Append(MarkStep("①选线", st.SelectLine)).Append(' ');
            sb.Append(MarkStep("②编辑", edit)).Append(' ');
            sb.Append(MarkStep("③预览", st.Preview)).Append(' ');
            sb.Append(MarkStep("④出图", st.Draw));
            sb.Append("  |  ");
            sb.Append(st.HasData ? "已采 " + st.PointCount + " 点" : UiNoticeText.SelectLineFirst);
            if (st.Stale) sb.Append(StaleSuffix);
            return sb.ToString();
        }

        public static string MarkStep(string label, StepMark m)
        {
            switch (m)
            {
                case StepMark.Done: return label + "✓";
                case StepMark.Current: return label + "▶";
                case StepMark.Available: return label + "○";
                default: return label + "·";
            }
        }
    }
}
