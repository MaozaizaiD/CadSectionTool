using System;
using System.Globalization;
using System.Text;

namespace CadSectionTool.Core
{
    /// <summary>
    /// N0 · 分段耗时的纯函数层（CAD-free）。只负责毫秒数格式化、分段累加与汇总文案，
    /// 不持有 Stopwatch、不读配置文件、不写日志；计时器的生命周期由 Utils.Logger 管理。
    /// 这样三档格式规则与累加口径可以在不启动 AutoCAD 的单元测试里逐条断言。
    /// </summary>
    public static class PhaseTiming
    {
        /// <summary>出厂默认：开启分段计时。关闭后 Logger 不产生任何分段日志。</summary>
        public static bool DefaultEnabled { get { return true; } }

        /// <summary>
        /// 三档格式化：非法值（NaN / Infinity / 负数）归零；小于 1000 用毫秒两位小数；
        /// 大于等于 1000 换算成秒两位小数。固定使用不变文化，避免区域小数点差异。
        /// </summary>
        public static string Format(double milliseconds)
        {
            double ms = Normalize(milliseconds);
            if (ms < 1000.0)
                return ms.ToString("F2", CultureInfo.InvariantCulture) + "ms";
            return (ms / 1000.0).ToString("F2", CultureInfo.InvariantCulture) + "s";
        }

        /// <summary>分段累加：非法段按 0 处理，空序列返回 0。</summary>
        public static double Sum(double[] parts)
        {
            if (parts == null) return 0.0;
            double total = 0.0;
            for (int i = 0; i < parts.Length; i++) total += Normalize(parts[i]);
            return total;
        }

        /// <summary>
        /// 固定格式汇总：逐段「名称=耗时」，末段「合计=耗时」。段名中的等号和逗号会被
        /// 替换成下划线，保证日志可被确定性解析；段数不一致时按较短者输出。
        /// </summary>
        public static string Summary(string[] names, double[] parts)
        {
            if (names == null || parts == null) return "合计=" + Format(0.0);
            int n = Math.Min(names.Length, parts.Length);
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < n; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(Sanitize(names[i]));
                sb.Append('=');
                sb.Append(Format(parts[i]));
            }
            if (n > 0) sb.Append(", ");
            double[] used = new double[n];
            Array.Copy(parts, used, n);
            sb.Append("合计=").Append(Format(Sum(used)));
            return sb.ToString();
        }

        /// <summary>分段名去掉可能破坏日志解析的字符。</summary>
        public static string Sanitize(string name)
        {
            if (string.IsNullOrEmpty(name)) return "未命名段";
            return name.Replace('=', '_').Replace(',', '_').Replace('\r', ' ').Replace('\n', ' ');
        }

        private static double Normalize(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v) || v < 0.0) return 0.0;
            return v;
        }
    }
}
