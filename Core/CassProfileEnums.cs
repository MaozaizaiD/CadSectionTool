using System;

namespace CadSectionTool.Core
{
    /// <summary>
    /// 剖面采集源模式。本类型只描述"数据从哪来"，不改变出图链路。
    /// 缺省/缺键/非法值一律回落 ContourIntersection(0)，保证旧 settings.json 不改也能照常启动。
    /// </summary>
    public enum SectionSourceMode
    {
        /// <summary>默认：现有等高线交点模式，一个字节都不改。</summary>
        ContourIntersection = 0,
        /// <summary>本次新增：图面 CASS 高程点模式，仅显式选择后生效。</summary>
        CassElevationPoints = 1,
        /// <summary>V3.41.2：混合模式，等高线交点 + CASS 高程点按里程桶合并，第三档可选。</summary>
        Hybrid = 2
    }

    /// <summary>
    /// 结合模式：注记与实体 Z 按优先级互为补位，绝不取算术平均。
    /// 两者描述同一高程，不是两次独立观测。
    /// </summary>
    public enum CassElevationCombineMode
    {
        /// <summary>默认：注记优先 + Z 为辅（结合模式）。</summary>
        CombinedTextFirst = 0,
        /// <summary>只认注记；无注记即无高程。</summary>
        AnnotationOnly = 1,
        /// <summary>只认实体 Z。</summary>
        EntityZOnly = 2,
        /// <summary>全部冲突逐点裁决，不提供批量默认。</summary>
        ManualArbitration = 3
    }

    /// <summary>取点规则。</summary>
    public enum CassPickRule
    {
        /// <summary>规则 A：与剖面线相交（垂距 ≤ 线上容差）。</summary>
        OnLine = 0,
        /// <summary>规则 B（新模式默认）：按间距站位取最近点。</summary>
        StationNearest = 1,
        /// <summary>规则 C：指定米数范围内全部点。</summary>
        WithinRange = 2
    }

    /// <summary>采集间距预设。</summary>
    public enum CassDensityPreset
    {
        /// <summary>按平面图比例尺自动（1:1000 → 5 m），默认。</summary>
        Auto = 0,
        /// <summary>CASS 习惯固定 20 m。</summary>
        Cass20m = 1,
        /// <summary>手动输入米数，UserDeltaMeters 生效。</summary>
        Manual = 2
    }

    /// <summary>同里程合并策略。</summary>
    public enum CassMergeStrategy
    {
        /// <summary>默认：桶内取垂距最小者。</summary>
        NearestOffset = 0,
        /// <summary>可选：按垂距倒数加权平均。</summary>
        DistanceWeightedAverage = 1
    }

    /// <summary>缺测填空策略（默认关）。</summary>
    public enum CassFillMode
    {
        None = 0,
        LinearAlongLine = 1,
        Idw = 2
    }

    /// <summary>冲突批量裁决动作。</summary>
    public enum CassArbitration
    {
        /// <summary>默认推荐：采用注记。</summary>
        UseText = 0,
        /// <summary>采用实体 Z。</summary>
        UseZ = 1,
        /// <summary>排除该点，不写入剖面。</summary>
        Exclude = 2
    }

    /// <summary>审计码常量（写入 CassPointMeta.AuditCode，不改主 CSV）。</summary>
    public static class CassAuditCodes
    {
        public const string Consistent = "Consistent";
        public const string ConfirmedByZ = "ConfirmedByZ";
        public const string ZMissingOrZero = "ZMissingOrZero";
        public const string TextMissingUsedZ = "TextMissingUsedZ";
        public const string MinorDiscrepancy = "MinorDiscrepancy";
        public const string ZTextConflict = "ZTextConflict";
        public const string NoElevationValue = "NoElevationValue";
        public const string PointNumberMisreadAsElevation = "PointNumberMisreadAsElevation";
        public const string AmbiguousAnnotation = "AmbiguousAnnotation";
        public const string NoPointInStationRadius = "NoPointInStationRadius";
        public const string OutsideStationRadius = "OutsideStationRadius";
        public const string AmbiguousNearest = "AmbiguousNearest";
        public const string ReusedAtStations = "ReusedAtStations";
        public const string MergedAtMileage = "MergedAtMileage";
        public const string MergedWeighted = "MergedWeighted";
        public const string SuspiciousElevation = "SuspiciousElevation";
        public const string HandleSanitized = "HandleSanitized";
        public const string OutsideProfileExtent = "OutsideProfileExtent";
        public const string AmbiguousProjection = "AmbiguousProjection";
    }

    /// <summary>把设置里的整数安全映射为枚举；缺键/非法值一律回落默认 0。</summary>
    public static class CassEnumGuard
    {
        public static SectionSourceMode SourceMode(int raw)
        {
            int v = raw;
            if (v < (int)SectionSourceMode.ContourIntersection || v > (int)SectionSourceMode.Hybrid)
                v = (int)SectionSourceMode.ContourIntersection;
            return (SectionSourceMode)v;
        }

        public static CassElevationCombineMode CombineMode(int raw)
        {
            int v = raw;
            if (v < (int)CassElevationCombineMode.CombinedTextFirst || v > (int)CassElevationCombineMode.ManualArbitration)
                v = (int)CassElevationCombineMode.CombinedTextFirst;
            return (CassElevationCombineMode)v;
        }

        public static CassPickRule PickRule(int raw)
        {
            int v = raw;
            if (v < (int)CassPickRule.OnLine || v > (int)CassPickRule.WithinRange)
                v = (int)CassPickRule.StationNearest;
            return (CassPickRule)v;
        }

        public static CassDensityPreset DensityPreset(int raw)
        {
            int v = raw;
            if (v < (int)CassDensityPreset.Auto || v > (int)CassDensityPreset.Manual)
                v = (int)CassDensityPreset.Auto;
            return (CassDensityPreset)v;
        }

        /// <summary>V3.41.2 起 Hybrid 为合法第三档：UI 直接映射 0/1/2，仅越界/非法回落默认 0。</summary>
        public static SectionSourceMode SourceModeForUi(int raw)
        {
            return SourceMode(raw);
        }

        /// <summary>把模式枚举映射为 UI 下拉索引 0/1/2（供三档下拉共用）。</summary>
        public static int SourceModeToIndex(SectionSourceMode mode)
        {
            switch (mode)
            {
                case SectionSourceMode.CassElevationPoints: return 1;
                case SectionSourceMode.Hybrid: return 2;
                default: return 0;
            }
        }

        /// <summary>UI 下拉索引 0/1/2 反映射为模式枚举，非法回落默认 0。</summary>
        public static SectionSourceMode SourceModeFromIndex(int index)
        {
            return SourceMode(index);
        }
    }
}
