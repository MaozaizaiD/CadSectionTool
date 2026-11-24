using System;

namespace CadSectionTool.Core
{
    /// <summary>图面单位换算模式。Legacy 是 V2.7.1 定稿行为，任何新开关全关时都必须回到它。</summary>
    public enum DrawingUnitMode
    {
        Legacy = 0,
        Auto = 1,
        Meter = 2,
        Millimeter = 3
    }

    /// <summary>一次单位识别的结果。Note 会原样回显到命令行，用户能看到"为什么这么换算"。</summary>
    public sealed class UnitScaleResult
    {
        /// <summary>图面长度换算为米的系数；同时作用于里程 ps。</summary>
        public double LengthFactor { get; set; }
        public bool Recognized { get; set; }
        public short InsUnits { get; set; }
        public DrawingUnitMode Mode { get; set; }
        public string Note { get; set; }

        public override string ToString()
        {
            return "INSUNITS=" + InsUnits.ToString() + ", factor=" +
                   LengthFactor.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture) +
                   ", recognized=" + Recognized.ToString();
        }
    }

    /// <summary>
    /// 图面单位 → 里程的换算。
    ///
    /// 定稿版写死 ps = planScale / 1000.0，隐含"图面 1 单位 = 1 米，图纸按 1:1000 纸面毫米出"。
    /// 在毫米图上，图面 1000 单位才是 1 米，用同一个 ps 会把里程放大 1000 倍（问题台账 I029）。
    /// 这里不猜测：单位由用户显式选 Meter / Millimeter，或选 Auto 由 INSUNITS 判定；
    /// 无法判定时一律回落 Legacy，并在 Note 里写明，绝不静默改数。
    /// </summary>
    public static class DrawingUnitScale
    {
        public const double LegacyFactor = 1.0;
        public const double MeterFactor = 1.0;
        public const double MillimeterFactor = 0.001;
        public const double CentimeterFactor = 0.01;
        public const double InchFactor = 0.0254;
        public const double FootFactor = 0.3048;

        /// <summary>INSUNITS 常见取值（AutoCAD 系统变量，0 = 未指定）。</summary>
        public const short InsUnspecified = 0;
        public const short InsInches = 1;
        public const short InsFeet = 2;
        public const short InsMillimeters = 4;
        public const short InsCentimeters = 5;
        public const short InsMeters = 6;

        public static UnitScaleResult Resolve(short insUnits, DrawingUnitMode mode)
        {
            UnitScaleResult r = new UnitScaleResult();
            r.InsUnits = insUnits;
            r.Mode = mode;
            r.LengthFactor = LegacyFactor;
            r.Recognized = false;
            r.Note = "";

            if (mode == DrawingUnitMode.Legacy)
            {
                r.Note = "沿用定稿版换算（未启用图纸单位识别）";
                return r;
            }

            if (mode == DrawingUnitMode.Meter)
            {
                r.LengthFactor = MeterFactor;
                r.Recognized = true;
                r.Note = "用户指定图面单位为米";
                return r;
            }

            if (mode == DrawingUnitMode.Millimeter)
            {
                r.LengthFactor = MillimeterFactor;
                r.Recognized = true;
                r.Note = "用户指定图面单位为毫米，里程按 1/1000 换算";
                return r;
            }

            // Auto：认不出来的编码一律回 Legacy，且必须留下提示。
            switch (insUnits)
            {
                case InsMeters:
                    r.LengthFactor = MeterFactor;
                    r.Recognized = true;
                    r.Note = "INSUNITS=6（米），里程按 1:1 换算";
                    break;
                case InsMillimeters:
                    r.LengthFactor = MillimeterFactor;
                    r.Recognized = true;
                    r.Note = "INSUNITS=4（毫米），里程按 1/1000 换算";
                    break;
                case InsCentimeters:
                    r.LengthFactor = CentimeterFactor;
                    r.Recognized = true;
                    r.Note = "INSUNITS=5（厘米），里程按 1/100 换算";
                    break;
                case InsInches:
                    r.LengthFactor = InchFactor;
                    r.Recognized = true;
                    r.Note = "INSUNITS=1（英寸），里程按 0.0254 换算";
                    break;
                case InsFeet:
                    r.LengthFactor = FootFactor;
                    r.Recognized = true;
                    r.Note = "INSUNITS=2（英尺），里程按 0.3048 换算";
                    break;
                default:
                    r.LengthFactor = LegacyFactor;
                    r.Recognized = false;
                    r.Note = "单位未识别（INSUNITS=" + insUnits.ToString() +
                             "），沿用定稿版换算；如为毫米图请在设置中显式指定毫米";
                    break;
            }
            return r;
        }

        /// <summary>求里程系数。默认模式、无法识别时与定稿版 planScale/1000.0 逐位相等。</summary>
        public static double PlanScaleFactor(double planScale, UnitScaleResult unit)
        {
            if (double.IsNaN(planScale) || double.IsInfinity(planScale) || planScale <= 0)
                planScale = 1000.0;
            double factor = unit == null ? LegacyFactor : unit.LengthFactor;
            if (double.IsNaN(factor) || double.IsInfinity(factor) || factor <= 0)
                factor = LegacyFactor;
            return planScale / 1000.0 * factor;
        }

        /// <summary>图面长度 → 米。用于体检单、缺测段阈值等与单位有关的判定。</summary>
        public static double ToMeters(double drawingLength, UnitScaleResult unit)
        {
            double factor = unit == null ? LegacyFactor : unit.LengthFactor;
            if (double.IsNaN(factor) || double.IsInfinity(factor) || factor <= 0)
                factor = LegacyFactor;
            return drawingLength * factor;
        }

        public static bool IsLegacy(UnitScaleResult unit)
        {
            return unit == null || unit.Mode == DrawingUnitMode.Legacy ||
                   Math.Abs(unit.LengthFactor - LegacyFactor) < 1e-12;
        }
    }
}
