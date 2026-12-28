using System;

namespace CadSectionTool.Core
{
    /// <summary>
    /// V3.64.0 · 全产品 DataGridView 列宽下限的单一 CAD-free 真源。
    /// 与 FullUiProbe/LayoutStress.cs 的 GRID_HEADER_CLIP 完全同口径：
    /// 列头文字实测宽度 + HeaderPadding，并与内容下限、绝对下限取最大值。
    /// 字体测量依赖 WinForms，故由 UI/GridColumnPolicyWinForms.cs 提供薄适配，
    /// 本文件保持纯逻辑（不引用 AutoCAD / WinForms），供单元测试直接断言。
    /// </summary>
    public static class GridColumnPolicy
    {
        /// <summary>列头左右内边距与裁切判据余量，与 LayoutStress.cs 的 +10 一致。</summary>
        public const int HeaderPadding = 10;

        /// <summary>任何可见列的绝对下限，避免复选框/排序箭头列被压成不可读。</summary>
        public const int AbsoluteFloor = 46;

        public static int MinHeaderWidth(int measuredHeaderTextWidth)
        {
            int need = measuredHeaderTextWidth + HeaderPadding;
            return need < AbsoluteFloor ? AbsoluteFloor : need;
        }

        /// <summary>按列头语义给出内容下限（像素，96 DPI 基线像素口径）。</summary>
        public static int ContentMinimumWidth(string headerText)
        {
            switch (headerText ?? "")
            {
                case "#": return 36;
                case "点类": return 42;
                case "高程状态": return 110;
                case "X坐标":
                case "Y坐标": return 96;
                case "采集图层": return 96;
                case "高程来源": return 112;
                case "高程(留空吸附)": return 116;
                case "孔口高程(留空吸附)": return 126;
                case "投影方式(选填)":
                case "分层续接(选填)": return 102;
                case "X(东)选填":
                case "Y(北)选填": return 92;
                case "倾向方位角": return 92;
                case "岩性名称":
                case "岩性代号": return 84;
                case "里程(距离)": return 86;
                case "说明":
                case "建议": return 84;
                default: return AbsoluteFloor;
            }
        }

        public static int EffectiveMinimumWidth(int measuredHeaderTextWidth, string headerText)
        {
            int byHeader = MinHeaderWidth(measuredHeaderTextWidth);
            int byContent = ContentMinimumWidth(headerText);
            return byHeader > byContent ? byHeader : byContent;
        }

        public static int ClampWidth(int currentWidth, int minimumWidth)
        {
            return currentWidth < minimumWidth ? minimumWidth : currentWidth;
        }

        public static bool Satisfies(int columnWidth, int measuredHeaderTextWidth, string headerText)
        {
            return columnWidth >= EffectiveMinimumWidth(measuredHeaderTextWidth, headerText);
        }
    }
}
