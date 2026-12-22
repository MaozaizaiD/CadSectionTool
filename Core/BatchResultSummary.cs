using System;
using System.Collections.Generic;
using System.Text;

namespace CadSectionTool.Core
{
    /// <summary>
    /// C07 · 批量结果逐条摘要的确定性文本规则（CAD-free，可单测）。
    ///
    /// 输入来自 BatchJob 已产出的逐条文本（"第N条：成功/异常/失败…"）：
    /// - 成功条目折叠成一行统计；
    /// - 失败 / 异常条目逐条列出并置顶，便于结果框直接定位；
    /// - 完整原始明细仍写日志，不在结果框重复长堆栈。
    /// </summary>
    public static class BatchResultSummary
    {
        public sealed class Entry
        {
            public int Index;
            public bool Success;
            public string Message;
        }

        public static bool IsFailureLine(string line)
        {
            if (string.IsNullOrEmpty(line)) return false;
            return line.IndexOf("异常", StringComparison.Ordinal) >= 0
                || line.IndexOf("失败", StringComparison.Ordinal) >= 0
                || line.IndexOf("跳过", StringComparison.Ordinal) >= 0
                || line.IndexOf("取消", StringComparison.Ordinal) >= 0;
        }

        /// <summary>
        /// 生成结果框文本。lines 为 BatchJob.Finish() 的原始逐条行；
        /// header 是统计首行（如 "成功 8/10"），保留在最前。
        /// </summary>
        public static string Build(string header, IList<string> lines)
        {
            StringBuilder ok = new StringBuilder();
            StringBuilder bad = new StringBuilder();
            int okCount = 0, badCount = 0;
            if (lines != null)
            {
                foreach (string raw in lines)
                {
                    if (string.IsNullOrEmpty(raw)) continue;
                    if (IsFailureLine(raw))
                    {
                        badCount++;
                        bad.AppendLine("• " + raw.Trim());
                    }
                    else
                    {
                        okCount++;
                        ok.AppendLine("• " + raw.Trim());
                    }
                }
            }

            StringBuilder sb = new StringBuilder();
            sb.AppendLine(string.IsNullOrEmpty(header) ? "批量处理完成" : header.Trim());
            if (badCount > 0)
            {
                sb.AppendLine();
                sb.AppendLine("需要关注（" + badCount + " 条）：");
                sb.Append(bad);
            }
            else
            {
                sb.AppendLine();
                sb.AppendLine("无失败条目。");
            }
            sb.AppendLine();
            sb.AppendLine("成功明细（" + okCount + " 条，完整日志见文件）：");
            if (okCount > 0) sb.Append(ok); else sb.AppendLine("• （无）");
            return sb.ToString().TrimEnd();
        }

        /// <summary>失败条目数；用于判断结果框图标/标题是否需用警示色。</summary>
        public static int CountFailures(IList<string> lines)
        {
            int n = 0;
            if (lines == null) return 0;
            foreach (string line in lines) if (IsFailureLine(line)) n++;
            return n;
        }
    }
}
