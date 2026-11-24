using System;
using System.Globalization;

namespace CadSectionTool.Core
{
    /// <summary>横纵比例关系：统一 / 不统一 / 无效。对应 GB/T 50103-2010 2.2.2、GB/T 50001-2017 6.0.5。</summary>
    public enum ScaleMode
    {
        Invalid = 0,
        Uniform = 1,
        Separate = 2
    }

    /// <summary>比例尺文字的纯计算结果；成图器只负责按 Lines 逐行落 DBText。</summary>
    public sealed class ScaleSpecResult
    {
        public ScaleMode Mode { get; set; }
        public int HorizontalDenominator { get; set; }
        public int VerticalDenominator { get; set; }
        public string[] Lines { get; set; }
        public double Exaggeration { get; set; }
        public string ExaggerationText { get; set; }

        public bool Valid { get { return Mode != ScaleMode.Invalid; } }
        public int LineCount { get { return Lines == null ? 0 : Lines.Length; } }

        public ScaleSpecResult()
        {
            Mode = ScaleMode.Invalid;
            Lines = new string[0];
            ExaggerationText = "";
        }
    }

    /// <summary>
    /// V3.16.0 · 比例尺类型判定、规范术语文字、字高序列（CAD-free 纯函数）。
    ///
    /// 文字口径来自方案 2.0 的 M2：比例符号固定 ASCII 冒号 + 阿拉伯数字（GB/T 50001-2017 6.0.2）；
    /// 横纵不统一时必须分列「水平比例尺 / 垂直比例尺」两个分母（G6 6.2.6、G5 8.3.3）；
    /// 不允许写出「1:0」或全角冒号 / 全角空格。
    /// </summary>
    public static class ScaleSpec
    {
        /// <summary>GB/T 50001-2017 5.0.3 的字高序列（图纸毫米），按 √2 递增取整。</summary>
        public static readonly double[] HeightSequence =
        {
            2.5, 3.5, 5.0, 7.0, 10.0, 14.0, 20.0
        };

        public const double MinHeight = 2.5;

        public static bool ValidDenominator(int n)
        {
            return n > 0;
        }

        /// <summary>自动按 nx==ny 判定；ForceSeparate 用于矿区统一要求分列标注。</summary>
        public static ScaleMode Classify(int nx, int ny, bool forceSeparate)
        {
            if (!ValidDenominator(nx) || !ValidDenominator(ny)) return ScaleMode.Invalid;
            if (nx == ny && !forceSeparate) return ScaleMode.Uniform;
            return ScaleMode.Separate;
        }

        /// <summary>垂直放大倍数 = 水平分母 / 垂直分母；非法输入返回 0。</summary>
        public static double VerticalExaggeration(int nx, int ny)
        {
            if (!ValidDenominator(nx) || !ValidDenominator(ny)) return 0.0;
            return (double)nx / (double)ny;
        }

        /// <summary>0=紧凑 1:1000；1=分组 1:1 000（G4 形式）；分隔符一律 ASCII 空格。</summary>
        public static string Number(int denominator, int format)
        {
            if (!ValidDenominator(denominator)) return "";
            string digits = denominator.ToString(CultureInfo.InvariantCulture);
            if (format == 1 && digits.Length > 3)
            {
                System.Text.StringBuilder sb = new System.Text.StringBuilder();
                int lead = digits.Length % 3;
                if (lead == 0) lead = 3;
                sb.Append(digits, 0, lead);
                for (int i = lead; i < digits.Length; i += 3)
                {
                    sb.Append(' ');
                    sb.Append(digits, i, 3);
                }
                digits = sb.ToString();
            }
            return "1:" + digits;
        }

        /// <summary>最多两位小数，去掉无意义的末尾 0（5.00 -> 5、2.50 -> 2.5）。</summary>
        public static string Compact(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return "";
            return value.ToString("0.00", CultureInfo.InvariantCulture)
                .TrimEnd('0').TrimEnd('.');
        }

        /// <summary>
        /// 生成规范文字。Uniform 一行；Separate 两行且分列两个分母；Invalid 零行。
        /// showExaggeration 为 true 时第二行追加「（垂直放大 N 倍）」。
        /// </summary>
        public static ScaleSpecResult Build(int nx, int ny, bool forceSeparate,
            int numberFormat, bool showExaggeration)
        {
            ScaleSpecResult r = new ScaleSpecResult();
            r.HorizontalDenominator = nx;
            r.VerticalDenominator = ny;
            r.Mode = Classify(nx, ny, forceSeparate);
            if (r.Mode == ScaleMode.Invalid) return r;

            if (r.Mode == ScaleMode.Uniform)
            {
                r.Exaggeration = 1.0;
                r.Lines = new string[] { "比例尺 " + Number(nx, numberFormat) };
                return r;
            }

            r.Exaggeration = VerticalExaggeration(nx, ny);
            r.ExaggerationText = showExaggeration
                ? "（垂直放大 " + Compact(r.Exaggeration) + " 倍）" : "";
            r.Lines = new string[]
            {
                "水平比例尺 " + Number(nx, numberFormat),
                "垂直比例尺 " + Number(ny, numberFormat) + r.ExaggerationText
            };
            return r;
        }

        /// <summary>把任意字高规整到 G1 序列（取不小于给定值的最小序列值）。</summary>
        public static double NormalizeHeight(double h)
        {
            if (double.IsNaN(h) || double.IsInfinity(h)) return MinHeight;
            for (int i = 0; i < HeightSequence.Length; i++)
                if (h <= HeightSequence[i] + 1e-9) return HeightSequence[i];
            return HeightSequence[HeightSequence.Length - 1];
        }

        /// <summary>比例注记比图名小 step 号（1 或 2 号），下限 2.5mm。</summary>
        public static double PrevSize(double titleHeight, int step)
        {
            double h = NormalizeHeight(titleHeight);
            int index = Array.IndexOf(HeightSequence, h);
            if (index < 0) return MinHeight;
            int s = step < 1 ? 1 : (step > 2 ? 2 : step);
            index -= s;
            if (index < 0) index = 0;
            return HeightSequence[index];
        }

        /// <summary>常用比例分母判定：n = 1/2/5 × 10^k（G1 表 6.0.4）。</summary>
        public static bool IsCommonDenominator(int n)
        {
            if (n <= 0) return false;
            int rest = n;
            while (rest % 10 == 0) rest /= 10;
            return rest == 1 || rest == 2 || rest == 5;
        }
    }
}
