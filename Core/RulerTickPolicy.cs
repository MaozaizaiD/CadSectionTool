using System;
using System.Globalization;

namespace CadSectionTool.Core
{
    /// <summary>
    /// V3.21.0 · 标尺刻度间隔与数字位数的纯函数策略层。
    ///
    /// 真机反馈（V3.20.x）：「精度设置」页的三项小数位只作用于导出，图面刻度永远 10 m，
    /// 用户改了没任何变化。本类把「刻度间隔下限保护」「数字位数夹紧」「刻度数字格式化」
    /// 收敛到一处，供设置窗、命令、成图器、标尺预填四处共用，杜绝「改了没反应」。
    ///
    /// 不引用 AutoCAD / WinForms，可直接链接进纯逻辑单元测试穷举。
    /// </summary>
    public static class RulerTickPolicy
    {
        /// <summary>出厂刻度间隔（米），与 RulerRange.DefaultTick 一致；任何非正 / 非有限值回落到此。</summary>
        public const double DefaultTick = 10.0;

        /// <summary>刻度数字最少小数位（整数）。</summary>
        public const int MinDigits = 0;

        /// <summary>刻度数字最多小数位；过大只会让图面数字变成一串无意义零。</summary>
        public const int MaxDigits = 4;

        /// <summary>单轴最多刻度数，防止极小间隔把图纸写爆（与 GridPlan.MaxLinesPerAxis 同量级防护）。</summary>
        public const int MaxTicks = 10000;

        /// <summary>下限保护：非有限或非正数回落出厂 10；其余原值返回。</summary>
        public static double NormalizeTick(double tick)
        {
            if (double.IsNaN(tick) || double.IsInfinity(tick) || tick <= 0) return DefaultTick;
            return tick;
        }

        /// <summary>数字位数夹紧到 [MinDigits, MaxDigits]。</summary>
        public static int NormalizeDigits(int digits)
        {
            if (digits < MinDigits) return MinDigits;
            if (digits > MaxDigits) return MaxDigits;
            return digits;
        }

        /// <summary>
        /// 刻度数字格式化：digits≤0 走原「########」整数口径（0 高程显式补 "0" 避免空白 DBText）；
        /// digits&gt;0 在整数位后补固定小数位，如 "########.0"。与成图器 DrawYTicks / DrawXTicks 同源。
        /// </summary>
        public static string FormatTick(double value, int digits)
        {
            int d = NormalizeDigits(digits);
            if (d <= 0)
                return Math.Abs(value) < 1e-9 ? "0" : value.ToString("########", CultureInfo.InvariantCulture);
            string fmt = "########." + new string('0', d);
            string result = value.ToString(fmt, CultureInfo.InvariantCulture);
            // 「#」会吞掉 0 值的前导零，例如 0.ToString("########.00") == ".00"。
            // 刻度数字绝不能写空白，前导零补回，避免 0 高程刻度变成看不见的空 DBText。
            if (result.Length == 0 || (!char.IsDigit(result[0]) && result[0] != '-'))
                result = "0" + result;
            return result;
        }
    }
}
