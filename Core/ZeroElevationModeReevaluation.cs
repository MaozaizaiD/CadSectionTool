using System;
using System.Globalization;

namespace CadSectionTool.Core
{
    /// <summary>
    /// V3.61.0 / F02：采集完成后切换「0 高程点处理」模式时，重算已采 0 值点的
    /// 点类 / 高程来源 / 点标识，使成图（pmN / dzN）、主工作台表格、预览与
    /// QPEXPORT 的「高程来源」列完全同源。
    ///
    /// 口径：
    /// 1. 仅重算「没有真实高程值」且「非实测 0.00 m」且「不是显式图层来源」的点；
    ///    有高程值点、PM_LAYER / DXD_LAYER / DZ_LAYER / ZK 等取证标记一律不动。
    /// 2. 编号从保留下来的显式 pmN / dzN 最大号之后续编，避免与显式平峒点撞号；
    ///    反复切换模式结果幂等（不依赖模式-owned 旧标签），因此可安全重复调用。
    /// 3. HasElevationValue 维持 false：成图器与预览仍以
    ///    ZeroElevationProfile.IsZeroValue 判定 0 值点去向，语义不漂移。
    ///
    /// 本文件不直接引用 AutoCAD / WinForms 类型，可链接进纯逻辑单元测试实跑。
    /// </summary>
    public static class ZeroElevationModeReevaluation
    {
        public const string AditLayerSource = "PM_LAYER";
        public const string TerrainLayerSource = "DXD_LAYER";
        public const string GeologyLayerSource = "DZ_LAYER";
        public const string BoreholeSource = "ZK";

        /// <summary>该点是否由「0 高程点处理」模式管辖。</summary>
        public static bool IsModeOwnedZeroPoint(SectionPoint p, double ucsOriginZ)
        {
            if (p == null || p.MeasuredElevation) return false;
            if (PointLabelPolicy.HasElevationValue(p.Elevation, ucsOriginZ)) return false;
            string src = p.LabelSource ?? "";
            return src != AditLayerSource &&
                   src != TerrainLayerSource &&
                   src != GeologyLayerSource &&
                   src != BoreholeSource;
        }

        /// <summary>
        /// 按目标模式重算整份剖面数据中的 0 值点，返回实际发生变更的点数。
        /// 无变更时完全不写任何字段，重复调用返回 0。
        /// </summary>
        public static int Reevaluate(SectionData data, int zeroMode, double ucsOriginZ)
        {
            if (data == null || data.Points == null) return 0;
            int mode = ZeroElevationChoice.Normalize(zeroMode);
            string tag = ZeroElevationChoice.SourceTag(mode);

            int pfi = 0, dfi = 0;
            for (int i = 0; i < data.Points.Count; i++)
            {
                SectionPoint p = data.Points[i];
                if (!IsModeOwnedZeroPoint(p, ucsOriginZ))
                    ScanReservedLabel(p, ref pfi, ref dfi);
            }

            int changed = 0;
            for (int i = 0; i < data.Points.Count; i++)
            {
                SectionPoint p = data.Points[i];
                if (!IsModeOwnedZeroPoint(p, ucsOriginZ)) continue;

                PointClassType targetClass;
                string targetLabel;
                switch (mode)
                {
                    case ZeroElevationChoice.AllGeology:
                        targetClass = PointClassType.Geology;
                        targetLabel = "dz" + (++dfi).ToString(CultureInfo.InvariantCulture);
                        break;
                    case ZeroElevationChoice.AllAdit:
                        targetClass = PointClassType.Adit;
                        targetLabel = "pm" + (++pfi).ToString(CultureInfo.InvariantCulture);
                        break;
                    case ZeroElevationChoice.AllTerrain:
                        targetClass = PointClassType.Terrain;
                        targetLabel = "";
                        break;
                    default:
                        targetClass = PointClassType.Invalid;
                        targetLabel = "";
                        break;
                }

                bool diff = p.PointClass != targetClass ||
                            !string.Equals(p.LabelSource ?? "", tag, StringComparison.Ordinal) ||
                            !string.Equals(p.PointLabel ?? "", targetLabel, StringComparison.Ordinal);
                if (!diff) continue;
                p.PointClass = targetClass;
                p.LabelSource = tag;
                p.PointLabel = targetLabel;
                changed++;
            }
            return changed;
        }

        private static void ScanReservedLabel(SectionPoint p, ref int pfi, ref int dfi)
        {
            if (p == null) return;
            string label = p.PointLabel ?? "";
            if (label.StartsWith("pm", StringComparison.OrdinalIgnoreCase))
                pfi = Math.Max(pfi, ParseTrailingNumber(label, 2));
            else if (label.StartsWith("dz", StringComparison.OrdinalIgnoreCase))
                dfi = Math.Max(dfi, ParseTrailingNumber(label, 2));
        }

        private static int ParseTrailingNumber(string label, int start)
        {
            int n;
            return label.Length > start &&
                   int.TryParse(label.Substring(start), NumberStyles.Integer,
                       CultureInfo.InvariantCulture, out n) && n > 0
                ? n : 0;
        }
    }
}
