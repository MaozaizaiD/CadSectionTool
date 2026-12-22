using System;

namespace CadSectionTool.Core
{
    /// <summary>
    /// P1/B1 · 「零高程」判定的唯一真源。
    ///
    /// 历史缺陷：同一个"有没有高程"语义散落五套阈值（0.01 / 0.001 / 1e-6 / 1e-9），
    /// 0.0005 的点在不同环节被不同分类，导致"进不进地形线""能不能写 pm""触发不触发
    /// 零高程回退"三者互相打架。这里把两种语义明确拆开：
    ///   - ZeroValueTolerance：纯数值 0 判定，供高程采样 / 文字解析 / 折线过滤共用；
    ///   - MissingValueTolerance：相对 UCS Z 的采集缺测判定，保留 VBA 兼容的 0.01。
    /// 非有限值一律归为"零/缺测"。CAD-free，可直接进三套编译集合与单测。
    /// </summary>
    public static class ZeroElevationPolicy
    {
        /// <summary>
        /// 折线 / 预览 / 交点表的 0 值判定容差（米）。
        /// 既有行为契约：0.0005 判为 0 值点，历史单测与界面口径均以此为准。
        /// </summary>
        public const double ZeroValueTolerance = 0.001;

        /// <summary>
        /// 高程采样 / 高程文字解析的 Z≈0 判定容差，比折线判定更严格。
        /// 两种语义各有单一常量，不是所有环节强行用同一个数。
        /// </summary>
        public const double SampleZeroTolerance = 1e-6;

        /// <summary>采集侧相对 UCS 基面的缺测判定容差，兼容原 VBA 的 0.01。</summary>
        public const double MissingValueTolerance = 0.01;

        /// <summary>是否为零高程（含 NaN / Infinity）。</summary>
        public static bool IsZeroValue(double value)
        {
            return double.IsNaN(value) || double.IsInfinity(value) ||
                   Math.Abs(value) <= ZeroValueTolerance;
        }

        /// <summary>是否可作为有效高程使用。</summary>
        public static bool IsUsable(double value)
        {
            return !IsZeroValue(value);
        }

        /// <summary>采集侧：相对 UCS 基面是否具备有效高程值。</summary>
        public static bool HasElevationValue(double elevation, double ucsZ)
        {
            if (double.IsNaN(elevation) || double.IsInfinity(elevation)) return false;
            if (double.IsNaN(ucsZ) || double.IsInfinity(ucsZ)) return false;
            return Math.Abs(elevation - ucsZ) > MissingValueTolerance;
        }
    }
}
