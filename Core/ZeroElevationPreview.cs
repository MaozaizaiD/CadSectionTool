using System;
using System.Collections.Generic;
using System.Globalization;

namespace CadSectionTool.Core
{
    /// <summary>预览里每个点的标记类型；与出图链的 0 值点去向一一对应。</summary>
    public enum PreviewMarkerKind
    {
        None = 0,
        /// <summary>有效地形点：已在折线上画红点，不再单独画标记。</summary>
        Terrain = 1,
        /// <summary>0 值点按「全部作为地形点（保留高程值）」处理：按原值 0 进折线并保留橙色原值标注。</summary>
        ZeroTerrain = 2,
        /// <summary>地质点（含 0 值点按 DZ 处理）。</summary>
        Geology = 3,
        /// <summary>平峒点（含 0 值点按 PM 处理）。</summary>
        Adit = 4,
        /// <summary>「忽略」模式下的 0 值点：预览不绘制，只在计数里体现。</summary>
        Ignored = 5
    }

    /// <summary>
    /// 预览用的 CAD-free 点投影。SectionPoint 引用了 AutoCAD 的 Point3d，
    /// 不能进纯函数层，故这里只带绘制与分类必需的五个字段。
    /// </summary>
    public sealed class PreviewPoint
    {
        public double Distance;
        public double Elevation;
        public bool HasElevationValue;
        /// <summary>V3.41.5：实测高程（CASS 注记 / 实体 Z）；0.00 m 仍是合法实测值。</summary>
        public bool MeasuredElevation;
        /// <summary>PointClassType 的数值：0 地形 / 1 地质 / 2 平峒 / 4 钻孔。</summary>
        public int PointClass;
        public string Label;
    }

    /// <summary>一次预览的完整绘制计划；UI 层只读结果，不再自行判定 0 值点。</summary>
    public sealed class PreviewPlan
    {
        /// <summary>进折线的原始点下标，由 ZeroElevationProfile.Build 给出。</summary>
        public int[] LineIndices = new int[0];
        /// <summary>需要单独画标记的原始点下标。</summary>
        public int[] MarkerIndices = new int[0];
        public PreviewMarkerKind[] MarkerKinds = new PreviewMarkerKind[0];

        public int TotalCount;
        public int ZeroCount;
        public int LineCount;
        public int TerrainCount;
        public int GeologyCount;
        public int AditCount;
        public int ZeroTerrainCount;
        public int IgnoredCount;

        /// <summary>
        /// 预览折线各点的高程。非地形模式下为 null，绘制时回退到点本身的 Elevation；
        /// 地形模式（AllTerrain）下长度 = LineIndices 长度，逐位为「保留的原始高程值」，
        /// 0 值点位置就是字面 0.00（NaN/Inf 回落 0），绝不插值改写 —— 用户选定的口径。
        /// </summary>
        public double[] LineElevations = null;

        public bool HasLine { get { return LineCount >= 2; } }

        /// <summary>底部状态栏用的分类计数；四种模式切换后数字必然不同。</summary>
        public string CountsText()
        {
            return "共 " + TotalCount.ToString(CultureInfo.InvariantCulture) +
                   " 点 · 0 值点 " + ZeroCount.ToString(CultureInfo.InvariantCulture) +
                   " · 折线 " + LineCount.ToString(CultureInfo.InvariantCulture) +
                   " · 地质 " + GeologyCount.ToString(CultureInfo.InvariantCulture) +
                   " / 平峒 " + AditCount.ToString(CultureInfo.InvariantCulture) +
                   " / 0值地形 " + ZeroTerrainCount.ToString(CultureInfo.InvariantCulture) +
                   " / 忽略 " + IgnoredCount.ToString(CultureInfo.InvariantCulture);
        }
    }

    /// <summary>
    /// V3.16.2 · 剖面预览对「0 高程处理」四种模式的唯一判定口径（CAD-free）。
    ///
    /// 真机反馈：切换预览窗的 0 高程下拉，画面几乎看不出区别，且与真实出图对不上。
    /// 根因有三处，都在 UI 层各写一套逻辑：
    ///   ① 旧 GetFilteredPoints 用 Math.Abs(Elevation) &lt;= 0.001 判 0 值点，
    ///      忽略 HasElevationValue；出图链用 ZeroElevationProfile.IsZeroValue(e, has)，
    ///      两者对「真实 0 高程但有高程值」的点判定不同。
    ///   ② 旧实现把 0 值点按模式塞进 terrainPts 参与 DrawLines（AllTerrain 时折线直坠 0），
    ///      但当时 ZeroElevationProfile 的契约是「四种模式只决定标注去向，不改变折线几何」——
    ///      预览显示了一条出图根本不会有的尖刺。V3.20.4 按用户实测确认的口径修订：
    ///      「全部作为地形点（保留高程值）」这一档就是要把 0 高程值真实用上，
    ///      因此该档折线直降到 0 是正确结果，其余三档仍不进折线；成图链同步放行并
    ///      把 0 计入标尺区间，避免 V3.12.0 修过的「直坠出图框」。
    ///   ③ AllAdit 的平峒点既不在 terrainPts 也不在 geologyPts，预览完全不画、图例也没有，
    ///      第四项切换后画面毫无变化；Ignore 则只过滤地形类 0 值点，语义自相矛盾。
    ///
    /// 本文件把「折线点集 / 标记种类 / 分类计数」收敛成纯函数，折线点集直接委托
    /// ZeroElevationProfile.Build，保证预览与定稿成图逐位同源；模式文字由 UI 层用
    /// ZeroElevationChoice.Describe 提供，纯函数层不重复写一套字符串，也不依赖
    /// AutoCAD / WinForms，可直接链接进确定性单测。
    /// </summary>
    public static class ZeroElevationPreview
    {
        public const int ClassTerrain = 0;
        public const int ClassGeology = 1;
        public const int ClassAdit = 2;
        public const int ClassBorehole = 4;

        public const int ModeIgnore = 0;
        public const int ModeAllGeology = 1;
        public const int ModeAllTerrain = 2;
        public const int ModeAllAdit = 3;

        /// <summary>
        /// R2/P1-11 · 与 ZeroElevationChoice.Normalize 真正相同的越界回落：
        /// 出厂默认「全部作为地质点」(=1 ModeAllGeology)，不是 ModeIgnore(0)。
        /// 旧实现注释称相同却回落 0，导致同一非法设置值出图端按地质点、预览端按忽略处理。
        /// </summary>
        public static int NormalizeMode(int mode)
        {
            return (mode >= ModeIgnore && mode <= ModeAllAdit) ? mode : ModeAllGeology;
        }

        /// <summary>是否「没有高程值」的 0 值点：与出图链完全同一个纯函数。</summary>
        public static bool IsZero(PreviewPoint p)
        {
            if (p == null) return true;
            return ZeroElevationProfile.IsZeroValue(
                p.Elevation, p.HasElevationValue, p.MeasuredElevation);
        }

        /// <summary>
        /// 折线点下标。mode 传给 ZeroElevationProfile.Build：地形档放行 0 值点并保留原值，
        /// 其余三档剔除 —— 预览与成图链共用同一份判定，不另写一套。
        /// </summary>
        public static int[] LineIndicesFor(PreviewPoint[] pts, int mode)
        {
            if (pts == null || pts.Length == 0) return new int[0];
            double[] distances = new double[pts.Length];
            double[] elevations = new double[pts.Length];
            bool[] hasValues = new bool[pts.Length];
            bool[] measured = new bool[pts.Length];
            for (int i = 0; i < pts.Length; i++)
            {
                PreviewPoint p = pts[i] ?? new PreviewPoint();
                distances[i] = p.Distance;
                elevations[i] = p.Elevation;
                hasValues[i] = p.HasElevationValue;
                measured[i] = p.MeasuredElevation;
            }
            return ZeroElevationProfile.Build(distances, elevations, hasValues,
                NormalizeMode(mode), 0.0, measured).KeptIndices;
        }

        /// <summary>单个点的标记种类。0 值点按四种模式分派，非 0 值点按原始点类。</summary>
        public static PreviewMarkerKind MarkerKindFor(int mode, PreviewPoint p, bool isZeroValuePoint)
        {
            if (p == null) return PreviewMarkerKind.None;
            int m = NormalizeMode(mode);
            if (isZeroValuePoint)
            {
                switch (m)
                {
                    case ModeAllGeology: return PreviewMarkerKind.Geology;
                    case ModeAllTerrain: return PreviewMarkerKind.ZeroTerrain;
                    case ModeAllAdit: return PreviewMarkerKind.Adit;
                    default: return PreviewMarkerKind.Ignored;
                }
            }
            switch (p.PointClass)
            {
                case ClassTerrain: return PreviewMarkerKind.Terrain;
                case ClassGeology: return PreviewMarkerKind.Geology;
                case ClassAdit: return PreviewMarkerKind.Adit;
                case ClassBorehole: return PreviewMarkerKind.Geology;
                default: return PreviewMarkerKind.None;
            }
        }

        /// <summary>构造一次预览的完整绘制计划。</summary>
        public static PreviewPlan Build(PreviewPoint[] pts, int mode)
        {
            PreviewPlan plan = new PreviewPlan();
            if (pts == null) return plan;
            int m = NormalizeMode(mode);
            plan.TotalCount = pts.Length;
            // 折线点集完全委托 ZeroElevationProfile.Build（与成图链同一口径）。
            // 地形档：0 值点按保留的原高程值（0.00）真实进入折线；其余三档：0 值点剔除。
            int[] baseLine = LineIndicesFor(pts, m);
            plan.LineIndices = baseLine;
            plan.LineCount = baseLine.Length;

            if (m == ModeAllTerrain)
            {
                // 逐位写回「保留的原始高程值」，绝不插值改写；NaN/Inf 统一回落 0。
                double[] retained = new double[baseLine.Length];
                for (int k = 0; k < baseLine.Length; k++)
                {
                    int i = baseLine[k];
                    retained[k] = (i >= 0 && i < pts.Length && pts[i] != null)
                        ? ZeroElevationProfile.RetainedElevation(pts[i].Elevation)
                        : 0.0;
                }
                plan.LineElevations = retained;
            }
            else
            {
                plan.LineElevations = null;
            }

            List<int> markerIndices = new List<int>();
            List<PreviewMarkerKind> kinds = new List<PreviewMarkerKind>();
            for (int i = 0; i < pts.Length; i++)
            {
                bool zero = IsZero(pts[i]);
                if (zero) plan.ZeroCount++;
                PreviewMarkerKind kind = MarkerKindFor(m, pts[i], zero);
                switch (kind)
                {
                    case PreviewMarkerKind.Terrain: plan.TerrainCount++; break;
                    case PreviewMarkerKind.Geology: plan.GeologyCount++; break;
                    case PreviewMarkerKind.Adit: plan.AditCount++; break;
                    case PreviewMarkerKind.ZeroTerrain: plan.ZeroTerrainCount++; break;
                    case PreviewMarkerKind.Ignored: plan.IgnoredCount++; break;
                }
                // 有效地形点已经由折线红点表达；忽略的 0 值点出图不绘制，预览也不画。
                if (kind == PreviewMarkerKind.None ||
                    kind == PreviewMarkerKind.Terrain ||
                    kind == PreviewMarkerKind.Ignored) continue;
                markerIndices.Add(i);
                kinds.Add(kind);
            }
            plan.MarkerIndices = markerIndices.ToArray();
            plan.MarkerKinds = kinds.ToArray();
            return plan;
        }

        /// <summary>
        /// 契约护栏（V3.20.4）：三种非地形模式（忽略/地质/平峒）的折线点集必须逐位相同
        /// 且不含任何 0 值点；地形模式必须是「全部点」的超集，并且每个折线点的高程
        /// 都逐位等于该点保留的原始高程值（0 值点即字面 0.00），证明没有插值改写。
        /// </summary>
        public static bool GeometryStableAcrossModes(PreviewPoint[] pts)
        {
            int[] baseline = LineIndicesFor(pts, ModeIgnore);
            int[] geo = LineIndicesFor(pts, ModeAllGeology);
            int[] adit = LineIndicesFor(pts, ModeAllAdit);
            if (geo.Length != baseline.Length || adit.Length != baseline.Length) return false;
            for (int i = 0; i < baseline.Length; i++)
                if (geo[i] != baseline[i] || adit[i] != baseline[i]) return false;
            foreach (int i in baseline)
                if (i >= 0 && i < pts.Length && IsZero(pts[i])) return false;

            PreviewPlan terrain = Build(pts, ModeAllTerrain);
            if (terrain.LineElevations == null) return false;
            if (terrain.LineIndices.Length != pts.Length) return false;
            if (terrain.LineElevations.Length != terrain.LineIndices.Length) return false;
            for (int k = 0; k < terrain.LineIndices.Length; k++)
            {
                int i = terrain.LineIndices[k];
                if (i < 0 || i >= pts.Length || pts[i] == null) return false;
                double retained = ZeroElevationProfile.RetainedElevation(pts[i].Elevation);
                if (Math.Abs(terrain.LineElevations[k] - retained) > 1e-9) return false;
            }
            return true;
        }
    }
}
