using System;

namespace CadSectionTool.Core
{
    /// <summary>
    /// 高程"结合模式"裁决结果。结合 = 注记与实体 Z 按优先级互为补位，绝不取算术平均。
    /// 两者描述同一高程，不是两次独立观测。
    /// </summary>
    public sealed class CassElevationDecision
    {
        public bool HasValue;
        public double ChosenElevation;
        public int ElevationSource;      // 0=Z, 1=文字, 2=手动, 3=插值
        public string AuditCode;
        public bool PendingArbitration;  // 硬冲突未裁决
        public double ConflictDelta;     // |Et-Ez|，无冲突为 0
        public double TextValue;
        public double ZValue;
        public bool TextValid;
        public bool ZValid;

        public CassElevationDecision()
        {
            AuditCode = CassAuditCodes.NoElevationValue;
        }
    }

    /// <summary>
    /// 结合模式（CombinedTextFirst）的确定性裁决纯函数。
    /// 输入的两个来源均已由调用方解析为 double；非有限数视为无效。
    /// 一致阈 0.01 m、轻微差异阈 0.05 m、零值阈 0.01 m。
    /// </summary>
    public static class CassElevationResolver
    {
        public const double ConsistentTol = 0.01;
        public const double MinorTol = 0.05;
        public const double ZeroTolerance = 0.01;

        /// <summary>
        /// 结合模式默认裁决。hasText/hasZ 表示该来源是否"存在且被解析成功"；
        /// textValue/zValue 即使无效也会传入，由本函数做有限性与零值判定。
        /// ucsZ 用于 Z 零值判定（|Ez-ucsZ| > ZeroTolerance 才算有效 Z）。
        /// </summary>
        public static CassElevationDecision CombineTextFirst(
            bool hasText, double textValue,
            bool hasZ, double zValue, double ucsZ)
        {
            bool textValid = hasText && IsFinite(textValue);
            bool zValid = hasZ && IsFinite(zValue) && Math.Abs(zValue - ucsZ) > ZeroTolerance;

            CassElevationDecision d = new CassElevationDecision();
            d.TextValid = textValid;
            d.ZValid = zValid;
            d.TextValue = textValue;
            d.ZValue = zValue;

            // ⑥ 两者皆无效 → 无高程值，交现有 0 高程策略。
            if (!textValid && !zValid)
            {
                d.HasValue = false;
                d.ElevationSource = 0;
                d.AuditCode = CassAuditCodes.NoElevationValue;
                return d;
            }

            // ① 两者有效且一致
            if (textValid && zValid)
            {
                double delta = Math.Abs(textValue - zValue);
                d.ConflictDelta = delta;
                if (delta <= ConsistentTol)
                {
                    d.HasValue = true;
                    d.ChosenElevation = textValue;         // 采用注记
                    d.ElevationSource = 1;
                    d.AuditCode = CassAuditCodes.Consistent; // ConfirmedByZ 由调用方附加审计
                    return d;
                }
                // ④ 轻微差异：采用注记，警告不阻断
                if (delta <= MinorTol)
                {
                    d.HasValue = true;
                    d.ChosenElevation = textValue;
                    d.ElevationSource = 1;
                    d.AuditCode = CassAuditCodes.MinorDiscrepancy;
                    return d;
                }
                // ⑤ 硬冲突：候选值=注记，但待裁决
                d.HasValue = false;
                d.ElevationSource = 1;
                d.ChosenElevation = textValue;
                d.AuditCode = CassAuditCodes.ZTextConflict;
                d.PendingArbitration = true;
                return d;
            }

            // ② 注记有、Z 无效 → 采用注记
            if (textValid && !zValid)
            {
                d.HasValue = true;
                d.ChosenElevation = textValue;
                d.ElevationSource = 1;
                d.AuditCode = CassAuditCodes.ZMissingOrZero;
                return d;
            }

            // ③ 注记缺、Z 有效 → 采用 Z
            d.HasValue = true;
            d.ChosenElevation = zValue;
            d.ElevationSource = 0;
            d.AuditCode = CassAuditCodes.TextMissingUsedZ;
            return d;
        }

        /// <summary>
        /// 对硬冲突点施加批量/逐点裁决。仅对 PendingArbitration=true 的点生效。
        /// 返回裁决后的新决策（不改入参）。
        /// </summary>
        public static CassElevationDecision ApplyArbitration(
            CassElevationDecision input, CassArbitration arbitration)
        {
            if (input == null) return new CassElevationDecision();
            if (!input.PendingArbitration) return Clone(input);

            CassElevationDecision d = Clone(input);
            d.PendingArbitration = false;
            switch (arbitration)
            {
                case CassArbitration.UseZ:
                    d.HasValue = d.ZValid;
                    d.ChosenElevation = d.ZValue;
                    d.ElevationSource = 0;
                    break;
                case CassArbitration.Exclude:
                    d.HasValue = false;
                    d.ElevationSource = 0;
                    break;
                case CassArbitration.UseText:
                default:
                    d.HasValue = d.TextValid;
                    d.ChosenElevation = d.TextValue;
                    d.ElevationSource = 1;
                    break;
            }
            return d;
        }

        /// <summary>AnnotationOnly：只认注记。</summary>
        public static CassElevationDecision AnnotationOnly(
            bool hasText, double textValue)
        {
            CassElevationDecision d = new CassElevationDecision();
            d.TextValid = hasText && IsFinite(textValue);
            d.ZValid = false;
            d.TextValue = textValue;
            if (!d.TextValid)
            {
                d.HasValue = false;
                d.ElevationSource = 1;
                d.AuditCode = CassAuditCodes.NoElevationValue;
                return d;
            }
            d.HasValue = true;
            d.ChosenElevation = textValue;
            d.ElevationSource = 1;
            d.AuditCode = CassAuditCodes.Consistent;
            return d;
        }

        /// <summary>EntityZOnly：只认实体 Z（同样做零值判定）。</summary>
        public static CassElevationDecision EntityZOnly(
            bool hasZ, double zValue, double ucsZ)
        {
            CassElevationDecision d = new CassElevationDecision();
            d.TextValid = false;
            d.ZValid = hasZ && IsFinite(zValue) && Math.Abs(zValue - ucsZ) > ZeroTolerance;
            d.ZValue = zValue;
            if (!d.ZValid)
            {
                d.HasValue = false;
                d.ElevationSource = 0;
                d.AuditCode = CassAuditCodes.NoElevationValue;
                return d;
            }
            d.HasValue = true;
            d.ChosenElevation = zValue;
            d.ElevationSource = 0;
            d.AuditCode = CassAuditCodes.TextMissingUsedZ;
            return d;
        }

        /// <summary>按模式分发。ManualArbitration 与 CombinedTextFirst 同流程，只是不提供批量默认。</summary>
        public static CassElevationDecision Resolve(CassElevationCombineMode mode,
            bool hasText, double textValue, bool hasZ, double zValue, double ucsZ)
        {
            switch (mode)
            {
                case CassElevationCombineMode.AnnotationOnly:
                    return AnnotationOnly(hasText, textValue);
                case CassElevationCombineMode.EntityZOnly:
                    return EntityZOnly(hasZ, zValue, ucsZ);
                case CassElevationCombineMode.CombinedTextFirst:
                case CassElevationCombineMode.ManualArbitration:
                default:
                    return CombineTextFirst(hasText, textValue, hasZ, zValue, ucsZ);
            }
        }

        private static bool IsFinite(double v)
        {
            return !double.IsNaN(v) && !double.IsInfinity(v);
        }

        private static CassElevationDecision Clone(CassElevationDecision s)
        {
            return new CassElevationDecision
            {
                HasValue = s.HasValue,
                ChosenElevation = s.ChosenElevation,
                ElevationSource = s.ElevationSource,
                AuditCode = s.AuditCode,
                PendingArbitration = s.PendingArbitration,
                ConflictDelta = s.ConflictDelta,
                TextValue = s.TextValue,
                ZValue = s.ZValue,
                TextValid = s.TextValid,
                ZValid = s.ZValid
            };
        }
    }
}
