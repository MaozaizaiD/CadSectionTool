using System;
using System.Collections.Generic;

namespace CadSectionTool.Core
{
    /// <summary>
    /// V3.16.0 · 比例合理性提示（CAD-free 纯函数，M6）。
    ///
    /// 只输出提示码与文案，不拦截出图、不改任何几何与实体数量：
    /// 不同规范对放大倍数的限值不同（SL 73.3-2013 3.0.9 为 5 倍、
    /// G7 / G5 / B1 为 10 倍），矿区还可能有统一规定（G8 第 7 条），
    /// 工具不替用户判定工程适用性。
    /// </summary>
    public static class ScaleAdvisory
    {
        public const string Exceed5 = "exceed5";
        public const string Exceed10 = "exceed10";
        public const string Stability = "stability";
        public const string VerticalNotHundred = "vertical_not_100";
        public const string NonstandardHorizontal = "nonstandard_horizontal";
        public const string NonstandardVertical = "nonstandard_vertical";

        /// <summary>方案 C · 设置窗比例合理性标签单一真源。</summary>
        public const string OkText = "比例合理性：未发现问题（只提示，不拦截出图）";

        public static string AdvisoryHeader(int count)
        {
            return "比例合理性提示（" + count + " 项，只提示不拦截）：";
        }

        /// <summary>按固定顺序返回触发的提示码，便于穷举单测。</summary>
        public static string[] Codes(int nx, int ny, bool stabilitySection)
        {
            List<string> codes = new List<string>();
            if (!ScaleSpec.ValidDenominator(nx) || !ScaleSpec.ValidDenominator(ny)) return codes.ToArray();

            double ratio = ScaleSpec.VerticalExaggeration(nx, ny);
            if (ratio > 5.0 + 1e-12) codes.Add(Exceed5);
            if (ratio > 10.0 + 1e-12) codes.Add(Exceed10);
            if (stabilitySection && nx != ny) codes.Add(Stability);
            if (ny % 100 != 0) codes.Add(VerticalNotHundred);
            if (!ScaleSpec.IsCommonDenominator(nx)) codes.Add(NonstandardHorizontal);
            if (!ScaleSpec.IsCommonDenominator(ny)) codes.Add(NonstandardVertical);
            return codes.ToArray();
        }

        /// <summary>提示码 -> 中文说明；逐条带规范依据，不宣称强制。</summary>
        public static string Text(string code)
        {
            switch (code)
            {
                case Exceed5:
                    return "垂直放大超过 5 倍，超出 SL 73.3-2013 3.0.9 勘测图建议上限";
                case Exceed10:
                    return "水平/垂直比小于 1/10，多份规范不建议（G5 8.3.4、G7、B1）";
                case Stability:
                    return "边坡 / 滑坡稳定性分析剖面宜横纵比例一致（G5 8.3.4-3）";
                case VerticalNotHundred:
                    return "垂直比例分母宜取 100 的整数倍（G5 8.3.4-1）";
                case NonstandardHorizontal:
                    return "水平比例分母不在 GB/T 50001-2017 表 6.0.4 常用序列内";
                case NonstandardVertical:
                    return "垂直比例分母不在 GB/T 50001-2017 表 6.0.4 常用序列内";
                default:
                    return "";
            }
        }

        /// <summary>设置窗提示区与日志共用的逐行文案；无提示时返回空数组。</summary>
        public static string[] Evaluate(int nx, int ny, bool stabilitySection)
        {
            string[] codes = Codes(nx, ny, stabilitySection);
            string[] lines = new string[codes.Length];
            for (int i = 0; i < codes.Length; i++) lines[i] = Text(codes[i]);
            return lines;
        }

        /// <summary>是否存在任一提示；不改变任何几何。</summary>
        public static bool HasAny(int nx, int ny, bool stabilitySection)
        {
            return Codes(nx, ny, stabilitySection).Length > 0;
        }
    }
}
