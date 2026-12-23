using System;

namespace CadSectionTool.Core
{
    /// <summary>
    /// V3.47.0 · 高 DPI 停靠态字体尺度策略（CAD-free 纯函数）。
    ///
    /// 真机问题（用户 150% 桌面缩放反馈）：AutoCAD PaletteSet 主工作台在停靠态
    /// 必须用 AutoScaleMode=None + 固定 96 DPI 像素布局（否则窗体会被放大到超出容器被裁），
    /// 但字体若仍用 GraphicsUnit.Point，Windows GDI 会按系统 DPI 放大字高
    /// （9pt @150% = 18px），撑破 20px 高的分组标题 / 按钮 / 表格行 →
    /// 文字被裁、按钮压盖、NumericUpDown 箭头错位、列头挤压。
    ///
    /// 解决：停靠态把字体锁定为 96 DPI 基准像素（GraphicsUnit.Pixel），
    /// 使字体像素高度与固定像素布局恒定同尺度，任何系统缩放（100/125/150/200%）
    /// 都不失配。换算：pixel = point * 96 / 72（9pt→12px，8pt→10.67px）。
    /// </summary>
    public static class DpiFontPolicy
    {
        public const float BaselineDpi = 96F;
        public const float PointsPerInch = 72F;

        /// <summary>Point 字号换算为 96 DPI 基准的等效像素字号。</summary>
        public static float PointToBaselinePixel(float pointSize)
        {
            return pointSize * BaselineDpi / PointsPerInch;
        }

        /// <summary>当前 DPI 是否偏离 96 DPI 基准（>0.5 视为需要锁定）。</summary>
        public static bool NeedsFontLock(float dpi)
        {
            return Math.Abs(dpi - BaselineDpi) > 0.5F;
        }

        /// <summary>按单位决定是否换算：仅 Point 换算，已是像素则原样返回（幂等）。</summary>
        public static float LockedPixelSize(float size, bool isPoint)
        {
            return isPoint ? PointToBaselinePixel(size) : size;
        }

        /// <summary>
        /// V3.49.0 · 判断停靠宿主创建后系统 DPI 是否发生实质变化。
        /// 纯函数，供 MainPaletteHost 在 Show() 兜底比对与单测使用。
        /// 任一读数 <=0 视为未知，不触发重建，避免误判。
        /// </summary>
        public static bool DpiChanged(int baselineDpi, int currentDpi)
        {
            return baselineDpi > 0 && currentDpi > 0 && baselineDpi != currentDpi;
        }

        /// <summary>V3.49.0 · DPI 变化重建节流窗口（毫秒），防显示设置连发导致重复重建宿主。</summary>
        public const int RebuildThrottleMs = 800;
    }
}
