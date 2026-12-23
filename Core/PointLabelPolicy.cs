using System;

namespace CadSectionTool.Core
{
    /// <summary>采集点的语义分类（与点的高程值有无直接相关）。</summary>
    public enum PointSemantic
    {
        Terrain = 0,
        Geology = 1,
        Adit = 2,
        Invalid = 3
    }

    /// <summary>
    /// 0 高程（即"没有高程值"）点的处理与 PM 标注资格的纯函数集合。
    /// 不引用任何 AutoCAD / WinForms 类型，可直接链接进纯逻辑单元测试实跑。
    ///
    /// 原 VBA ufmPM.frm:644-651 / 680-691 有四个零高程选项：
    ///   optZIngore -> "IN"、optZAllDX -> 0（地形）、optZAllDZ -> "DZ"、optZAllPM -> "PM"。
    /// C# 移植时只留了前三个，把"零高程全按平峒"丢了，改成靠按图层分支产生 PM；
    /// 再加上空图层名被当全选，结果 11 条有高程值的等高线也各拿到一个 pmN。
    /// V3.5.0 恢复第四选项，并把「PM 文字只给无高程值点」写成可断言的规则。
    /// </summary>
    public static class PointLabelPolicy
    {
        // V3.53.0 · 与 ZeroElevationPolicy.MissingValueTolerance 物理同源，
        // 消除「有没有高程值」语义两份实现/两份阈值常量的分叉风险（R3）。
        public const double ZeroTolerance = ZeroElevationPolicy.MissingValueTolerance;

        // 与 Core/SectionData.cs 的 ZeroElevationMode 数值一致；这里用常量避免纯函数层依赖 AutoCAD 类型。
        public const int ZeroModeIgnore = 0;
        public const int ZeroModeAllGeology = 1;
        public const int ZeroModeAllTerrain = 2;
        public const int ZeroModeAllAdit = 3;

        public static bool IsValidZeroMode(int mode)
        {
            return mode >= ZeroModeIgnore && mode <= ZeroModeAllAdit;
        }

        /// <summary>
        /// 原 VBA 用 `Abs(ZE - UCSZ) > 0.01` 判断"这条线有没有高程值"。
        /// 非有限高程一律当作没有高程值，不参与地形线计算。
        /// </summary>
        public static bool HasElevationValue(double elevation, double ucsZ)
        {
            return ZeroElevationPolicy.HasElevationValue(elevation, ucsZ);
        }

        /// <summary>零高程点在一次选全部交点模式下的去向。</summary>
        public static PointSemantic ResolveZero(int zeroMode)
        {
            switch (zeroMode)
            {
                case ZeroModeAllGeology: return PointSemantic.Geology;
                case ZeroModeAllTerrain: return PointSemantic.Terrain;
                case ZeroModeAllAdit: return PointSemantic.Adit;
                default: return PointSemantic.Invalid;
            }
        }

        /// <summary>
        /// 是否给这个点写 pmN / dzN 一类的序号文字。
        /// requireZeroElevation 为 true 时（默认），有高程值的点永远不写 pm。
        /// </summary>
        public static bool ShouldLabelPm(PointSemantic semantic, bool hasElevationValue,
            bool requireZeroElevation)
        {
            if (semantic != PointSemantic.Adit) return false;
            return !requireZeroElevation || !hasElevationValue;
        }

        /// <summary>供 VbaPointData.LabelSource 使用的可回显来源名，成图器不再靠字符串猜语义。</summary>
        public static string DescribeSource(PointSemantic semantic)
        {
            switch (semantic)
            {
                case PointSemantic.Terrain: return "DXD";
                case PointSemantic.Geology: return "DZ";
                case PointSemantic.Adit: return "PM";
                default: return "IN";
            }
        }
    }
}
