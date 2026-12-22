using System;
using System.Collections.Generic;

namespace CadSectionTool.Core
{
    /// <summary>
    /// V3.12.0：0 高程点（无高程值交点）在「地形折线」上的唯一处置口径。
    ///
    /// 修复背景：用户实测出图时，剖面线起点或终点会拖出一条直冲图框外的超长竖线/斜线。
    /// 根因有两处，且都不在采集侧：
    ///   ① 成图入口把 data.Points[0] / [last] 的原始高程直接当作折线首尾端点高程，
    ///      完全绕过 0 值点分类。若首末点恰是无高程值的 0 值点（导出数据里常见），
    ///      端点就被画到 (0 - ell) * ssy，而标尺 ell 只由有高程值点算出（约 550~640），
    ///      于是从标尺内一点直坠到 -500 多，形成超长线；反向剖面时 0 点变起点，线跑到左端。
    ///   ② 预览按「忽略」口径过滤了 0 值点，成图 ToVbaPoints 却是全量转换，
    ///      0 值点照样进 dxCol 被画成 y=0 的尖刺 —— 预览正常、出图异常。
    ///
    /// 本文件把「哪些点能进折线、折线首尾端点高程取谁」收敛成一个纯函数，
    /// 供成图链、标尺过滤、预览三处共用，杜绝各写一套口径。
    /// 四种 0 高程模式的几何口径（V3.20.4 按用户确认的口径修订）：
    ///   · 忽略 / 全按地质 / 全按平峒：0 值点只决定标注去向，一律不进折线，
    ///     这是不会把线画出标尺的做法；
    ///   · 全部作为地形点（保留高程值）：0 值点按「保留的原始高程值（0）」真实进入
    ///     地形折线 —— 用户实测原话「选择了全为地形点就应该把 0 高程值考虑进去」，
    ///     V3.20.3 的「按里程插值」把 0 当缺失值填平，等于没用上这个数值，是错的。
    ///     该档是显式选择，标尺需同步覆盖到 0（由调用方把 0 值点计入 dxdElevations），
    ///     否则会出现 V3.12.0 修过的「直坠出图框」。
    ///
    /// 不引用 AutoCAD / WinForms 类型，可直接链接进纯逻辑单元测试实跑。
    /// </summary>
    public static class ZeroElevationProfile
    {
        /// <summary>P1/B1 · 与高程采样、文字解析共用的 0 值判定容差（唯一真源）。</summary>
        public const double ZeroTolerance = ZeroElevationPolicy.ZeroValueTolerance;

        /// <summary>同里程重复点的合并容差（米）。</summary>
        public const double DuplicateDistanceTolerance = 1e-6;

        /// <summary>
        /// 「全部作为地形点（保留高程值）」的模式值。与 ZeroElevationChoice.AllTerrain /
        /// ZeroElevationPreview.ModeAllTerrain 同值；此处写成局部常量，
        /// 让最底层的折线判定不反向依赖上层口径类（该类又依赖 Utils/Models）。
        /// 单测用 ZeroElevationChoice.AllTerrain 交叉断言三者一致。
        /// </summary>
        public const int TerrainMode = 2;

        /// <summary>
        /// 该点是否「没有高程值」。数值近似 0、显式标记无值、非有限值都算。
        /// 只靠 HasElevationValue 不够：CSV 导入的点默认 true，0.00 仍需按数值识别。
        /// </summary>
        public static bool IsZeroValue(double elevation, bool hasElevationValue)
        {
            return IsZeroValue(elevation, hasElevationValue, false);
        }

        /// <summary>
        /// V3.41.5：measuredValue=true 表示高程来自实测（CASS 注记 / 实体 Z）。
        /// 实测 0.00 m 是合法数值，不再按数值近似 0 归入「无高程值点」。
        /// 非有限值仍然视为无效，即使标了实测也不允许带进折线。
        /// </summary>
        public static bool IsZeroValue(double elevation, bool hasElevationValue, bool measuredValue)
        {
            if (!hasElevationValue) return true;
            if (double.IsNaN(elevation) || double.IsInfinity(elevation)) return true;
            if (measuredValue) return false;
            return Math.Abs(elevation) <= ZeroTolerance;
        }

        /// <summary>
        /// 0 值点是否进入地形折线。只有「全部作为地形点（保留高程值）」这一档放行，
        /// 其余三档一律剔除。单独列出是为了让「模式决定是否进折线」成为可断言的显式契约。
        /// </summary>
        public static bool KeepsInProfileLine(int zeroMode, bool isZeroValuePoint)
        {
            if (!isZeroValuePoint) return true;
            return zeroMode == TerrainMode;
        }

        /// <summary>
        /// 「保留高程值」档使用的高程：数值有限时逐位保留原值（0 值点即 0.00），
        /// NaN / Infinity 没有可保留的数值，统一回落到 0，绝不把非有限值带进折线。
        /// </summary>
        public static double RetainedElevation(double elevation)
        {
            if (double.IsNaN(elevation) || double.IsInfinity(elevation)) return 0.0;
            return elevation;
        }

        public sealed class BuildResult
        {
            /// <summary>按里程顺序保留进折线的原始点索引。</summary>
            public int[] KeptIndices = new int[0];
            /// <summary>折线左端点高程：非地形档取第一个有效点；地形档按保留原值取首点。</summary>
            public double LeftEndElevation;
            /// <summary>折线右端点高程：非地形档取最后一个有效点；地形档按保留原值取末点。</summary>
            public double RightEndElevation;
            public int DroppedZeroCount;
            public int DroppedDuplicateCount;
            /// <summary>是否至少有一个有效折线点；false 时端点取 fallback。</summary>
            public bool HasValidPoint;
        }

        /// <summary>
        /// 从原始点序列构建「干净的折线点集 + 安全端点高程」。
        /// distances/elevations/hasValues 按下标一一对应，输入应按里程升序。
        /// fallbackElevation 仅在「没有任何有效点」时用于端点，正常数据不会命中。
        /// </summary>
        public static BuildResult Build(double[] distances, double[] elevations,
            bool[] hasValues, int zeroMode, double fallbackElevation)
        {
            return Build(distances, elevations, hasValues, zeroMode, fallbackElevation, null);
        }

        /// <summary>V3.41.5：measuredValues 标记实测高程；为 null 时逐位按 false，旧调用逐位不变。</summary>
        public static BuildResult Build(double[] distances, double[] elevations,
            bool[] hasValues, int zeroMode, double fallbackElevation, bool[] measuredValues)
        {
            BuildResult r = new BuildResult();
            r.LeftEndElevation = fallbackElevation;
            r.RightEndElevation = fallbackElevation;
            if (distances == null || elevations == null) return r;

            int n = Math.Min(distances.Length, elevations.Length);
            List<int> kept = new List<int>();
            double lastKeptDistance = double.NaN;
            double lastKeptElevation = double.NaN;

            for (int i = 0; i < n; i++)
            {
                bool has = hasValues == null || i >= hasValues.Length || hasValues[i];
                bool measured = measuredValues != null && i < measuredValues.Length && measuredValues[i];
                bool isZero = IsZeroValue(elevations[i], has, measured);

                // V3.20.4：地形档保留 0 值点的原始高程值（0）进折线；其余三档剔除。
                double keptElevation = isZero ? RetainedElevation(elevations[i]) : elevations[i];
                if (!KeepsInProfileLine(zeroMode, isZero))
                {
                    r.DroppedZeroCount++;
                    continue;
                }

                // 同里程 + 同高程的重复点只保留第一个（导出数据里常有连续重复行）。
                if (kept.Count > 0 &&
                    Math.Abs(distances[i] - lastKeptDistance) <= DuplicateDistanceTolerance &&
                    Math.Abs(elevations[i] - lastKeptElevation) <= ZeroTolerance)
                {
                    r.DroppedDuplicateCount++;
                    continue;
                }

                kept.Add(i);
                lastKeptDistance = distances[i];
                lastKeptElevation = keptElevation;
            }

            r.KeptIndices = kept.ToArray();
            r.HasValidPoint = kept.Count > 0;
            if (r.HasValidPoint)
            {
                r.LeftEndElevation = RetainedElevation(elevations[kept[0]]);
                r.RightEndElevation = RetainedElevation(elevations[kept[kept.Count - 1]]);
            }
            return r;
        }

        /// <summary>
        /// 端点高程防御：若端点高程明显落在标尺区间之外（典型：首末点是 0 值点，
        /// 而标尺 ell 由有效地形点算出），回退到折线自身的首/末有效点高程。
        /// 供成图器兜底，防止任何调用入口漏改端点仍拖出超长线。
        /// </summary>
        public static double ClampEndElevation(double candidate, double neighbourElevation,
            double ell, double emt, double tick)
        {
            double lo = ell - Math.Abs(tick);
            double hi = emt + Math.Abs(tick);
            if (!double.IsNaN(candidate) && !double.IsInfinity(candidate) &&
                candidate >= lo && candidate <= hi) return candidate;
            return neighbourElevation;
        }
    }
}
