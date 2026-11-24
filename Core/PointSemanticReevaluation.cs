using System;
using System.Globalization;

namespace CadSectionTool.Core
{
    /// <summary>
    /// V3.7.1：数据编辑器里「高程数值」与「高程语义」的联动规则。
    ///
    /// 背景：SectionPoint 的 HasElevationValue / LabelSource 由采集侧一次性写入，
    /// V3.6.1 把它们摆进点表却是只读列、编辑高程后不重算。于是把 0 值点改成
    /// 真实高程后，成图器（VbaProfileGenerator.cs:210）仍按「无高程值」写 pm 文字，
    /// 主面板也仍显示「0值高程·ZERO_ADIT」，等于把用户早已点名的 PM 重复标注又放回来。
    ///
    /// 口径：以 PointLabelPolicy.HasElevationValue(elevation, 0.0) 为唯一阈值（0.01）。
    /// SectionPoint.Elevation 存的是相对 UCS 原点的值（VbaInterpreter 写入 elevation - ucsZ），
    /// 因此这里以 0.0 为基准，与采集侧完全等价。
    /// 有真实高程值 -> MANUAL_EDIT 且永不写 pm；0 值 -> 按当前 0 高程模式给 ZERO_* 来源。
    ///
    /// 本文件不引用 AutoCAD / WinForms 类型，可直接链接进纯逻辑单元测试实跑。
    /// 调用方只对「高程确实被改动的点」使用本规则，避免覆盖采集侧 DXD_LAYER /
    /// DZ_LAYER / PM_LAYER 等来源取证标记；PointClass 是用户可编辑分类，一律不改。
    /// </summary>
    public static class PointSemanticReevaluation
    {
        public const string ManualSource = "MANUAL_EDIT";
        public const double UcsOrigin = 0.0;

        /// <summary>与采集侧完全一致的「有没有真实高程值」判定。</summary>
        public static bool HasValue(double elevation)
        {
            return PointLabelPolicy.HasElevationValue(elevation, UcsOrigin);
        }

        /// <summary>
        /// 给定编辑后的高程与当前 0 高程模式，算出该点应有的语义。
        /// 非有限高程（NaN / Infinity）由 HasValue 判为无高程值，不会漏成地形点。
        /// </summary>
        public static void Reevaluate(double elevation, int zeroMode,
            out bool hasElevationValue, out string labelSource)
        {
            hasElevationValue = HasValue(elevation);
            labelSource = hasElevationValue
                ? ManualSource
                : ZeroElevationChoice.SourceTag(zeroMode);
        }

        /// <summary>与 PointLabelPolicy.ShouldLabelPm 一致：有高程值的点永不写 pm。</summary>
        public static bool CanWritePm(bool hasElevationValue)
        {
            return !hasElevationValue;
        }

        /// <summary>
        /// 0 值点被改成真实高程后，残留的 pmN 点标识应清掉，
        /// 否则 PointClassSummary 的 pm 标注数会虚高（成图器虽已不写文字，统计仍算一处）。
        /// </summary>
        public static bool ShouldClearPmLabel(bool hasElevationValue, string pointLabel)
        {
            if (!hasElevationValue) return false;
            if (string.IsNullOrEmpty(pointLabel)) return false;
            return pointLabel.StartsWith("pm", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>采集侧 0 值来源标记的识别，供日志与单测使用。</summary>
        public static bool IsZeroSource(string labelSource)
        {
            if (string.IsNullOrEmpty(labelSource)) return false;
            return labelSource.StartsWith("ZERO_", StringComparison.Ordinal) ||
                   labelSource == "IN";
        }

        /// <summary>编辑回执文案：主面板与编辑器统计共用，数字带单位含义。</summary>
        public static string ChangeText(int changedCount)
        {
            int n = changedCount < 0 ? 0 : changedCount;
            return "高程编辑联动：重算 " + n.ToString(CultureInfo.InvariantCulture) +
                   " 个交点语义（有高程值点不写 pmN，点类型保持用户选择）。";
        }
    }
}
