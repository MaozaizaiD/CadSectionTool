using System;
using System.Drawing;

namespace CadSectionTool.Core
{
    /// <summary>
    /// R1 · 界面设计 token（CAD-free，纯函数）。
    /// 不引入第三方 UI 框架：字号收敛为 8/9 两档控件字号，色板六色，间距 4px 步进。
    /// 图面宋体字号属于 CAD 出图语义，不在本 token 管辖范围。
    /// </summary>
    public static class UiDesignTokens
    {
        public const string UiFontFamily = "微软雅黑";
        public const float BodyFontSize = 9F;
        public const float SecondaryFontSize = 8F;
        public const string MonoFontFamily = "Consolas";
        public const float MonoFontSize = 9F;

        public static readonly int[] SpacingSteps = { 4, 8, 12, 16 };

        // 主色板六色：中性面、画布、正文、次正文、钻孔强调色、状态警示色。
        // 钻孔洋红是用户明确要求的图面语义，保留为强调色；警示/错误共用状态色。
        public static readonly Color Surface = Color.FromArgb(250, 250, 252);
        public static readonly Color Canvas = Color.White;
        public static readonly Color TextPrimary = Color.FromArgb(47, 58, 66);
        public static readonly Color TextSecondary = Color.FromArgb(105, 105, 105);
        public static readonly Color Accent = Color.FromArgb(173, 20, 87);
        public static readonly Color Warning = Color.FromArgb(178, 34, 34);
        public static readonly Color Error = Warning;

#if !UNIT_TESTS
        public static Font BodyFont()
        {
            return new Font(UiFontFamily, BodyFontSize);
        }

        public static Font SecondaryFont()
        {
            return new Font(UiFontFamily, SecondaryFontSize);
        }

        public static Font MonoFont()
        {
            return new Font(MonoFontFamily, MonoFontSize);
        }
#endif

        public static bool IsPaletteColor(Color c)
        {
            return Same(c, Surface) || Same(c, Canvas) || Same(c, TextPrimary) ||
                   Same(c, TextSecondary) || Same(c, Accent) || Same(c, Warning);
        }

        private static bool Same(Color a, Color b)
        {
            return a.A == b.A && a.R == b.R && a.G == b.G && a.B == b.B;
        }

        private static double Luminance(Color c)
        {
            double r = Channel(c.R), g = Channel(c.G), b = Channel(c.B);
            return 0.2126 * r + 0.7152 * g + 0.0722 * b;
        }

        private static double Channel(byte value)
        {
            double s = value / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        public static double ContrastRatio(Color a, Color b)
        {
            double la = Luminance(a), lb = Luminance(b);
            double hi = Math.Max(la, lb), lo = Math.Min(la, lb);
            return (hi + 0.05) / (lo + 0.05);
        }

        public static bool IsBodyTextAccessible(Color foreground, Color background)
        {
            return ContrastRatio(foreground, background) >= 4.5;
        }

        public static bool IsSpacingStep(int px)
        {
            foreach (int s in SpacingSteps) if (s == px) return true;
            return false;
        }
    }
}
