using System;
using System.Collections.Generic;
using System.Globalization;

namespace CadSectionTool.Core
{
    /// <summary>
    /// 钻孔块属性的解析结果。HoleId 是孔号（原 VBA ZKARA(1).TextString），
    /// CollarElevation 是孔口高程（原 VBA ZKARA(0).TextString）。
    /// </summary>
    public sealed class BoreholeReadResult
    {
        public string HoleId { get; set; }
        public double CollarElevation { get; set; }
        public bool HasCollarElevation { get; set; }

        public BoreholeReadResult()
        {
            HoleId = "";
            CollarElevation = 0.0;
            HasCollarElevation = false;
        }
    }

    /// <summary>
    /// 钻孔属性块 → 孔号 / 孔口高程 的纯函数判定。
    /// 不引用任何 AutoCAD 类型，可直接链接进纯逻辑单元测试实跑。
    ///
    /// R2/P2-1 · 语义澄清（非 bug，勿"统一"）：本类服务的是 QP 采集链里的「块属性钻孔点」
    /// （VbaInterpreter → VbaPointData 分类 ZKD → VbaProfileGenerator 的 dzCol 点标注），
    /// 只解析孔号与孔口高程两项，不含孔深/分层/世界坐标投影。它与地质工具箱手工录入的
    /// 完整钻孔对象（Borehole → GeologyPlot.Build 的孔轨 + 孔口三角 +「孔号(高程)」标注）
    /// 是两条不汇合的链，图面语义差异是有意的业务区分，不是缺陷。AH2~AH4（孔深不得当孔口
    /// 高程）正是为锁定这一口径。若要合并两条链需重写 5+ 条契约单测，成本远超收益。
    ///
    /// 原 VBA ufmPM.frm 的 INCISEPL 里：
    ///   ZKARA = ZKRF.GetAttributes
    ///   ZKELMNT(1) = ZKARA(1).TextString    '孔号
    ///   ZKELMNT(2) = ZKARA(0).TextString    '孔口高程
    /// 即默认按「第 2 个属性是孔号、第 1 个属性是孔口高程」读取。
    /// V3.6.0 的 SearchBoreholes 只取了块插入点 Z，把两个属性全丢了，
    /// 于是钻孔点在剖面里既没有编号也没有孔口高程，用户无法把它和别的点区分开。
    /// 这里优先按属性标签名匹配（块内属性顺序不保证），匹配不到再回退到 VBA 的顺序。
    /// </summary>
    public static class BoreholeAttributePolicy
    {
        private static readonly string[] IdTagHints =
        {
            "孔号", "编号", "钻孔编号", "孔编号", "ID", "NO", "NAME", "BH", "HOLE"
        };

        private static readonly string[] ElevationTagHints =
        {
            // P0/A3 · "孔深"是沿孔轴距离，不是孔口绝对标高，严禁参与高程识别。
            "孔口高程", "孔口标高", "高程", "标高", "ELEV", "ELEVATION", "Z", "H"
        };

        /// <summary>孔深类标签：单独识别并从所有高程取值路径中排除。</summary>
        private static readonly string[] DepthTagHints =
        {
            "孔深", "终孔深度", "钻孔深度", "深度", "DEPTH"
        };

        public static BoreholeReadResult Read(IList<string> tags, IList<string> values)
        {
            BoreholeReadResult result = new BoreholeReadResult();
            int count = values == null ? 0 : values.Count;
            if (count == 0) return result;

            int idIndex = MatchTag(tags, values, IdTagHints);
            if (idIndex < 0)
            {
                // 原 VBA 顺序：至少两个属性时孔号取第 2 个，否则取唯一一个。
                idIndex = count >= 2 ? 1 : 0;
            }
            result.HoleId = (values[idIndex] ?? "").Trim();

            // P0/A3 · 先剔除孔深标签。英文 DEPTH 含 H，会被 ElevationTagHints 的
            // 单字母 "H" 命中，因此必须显式排除该索引，而不是只从词表里删掉"孔深"。
            int depthIndex = MatchTag(tags, values, DepthTagHints);
            int elevIndex = MatchTag(tags, values, ElevationTagHints, depthIndex);
            double elev;
            if (elevIndex >= 0 && TryNumber(values[elevIndex], out elev))
            {
                result.CollarElevation = elev;
                result.HasCollarElevation = true;
                return result;
            }

            // 回退到原 VBA 顺序：第 1 个属性是孔口高程。
            if (count >= 2 && depthIndex != 0 && TryNumber(values[0], out elev))
            {
                result.CollarElevation = elev;
                result.HasCollarElevation = true;
                return result;
            }

            // 最后兜底：任意属性里第一个可解析且有限的数字，但不能把孔号或孔深当高程。
            for (int i = 0; i < count; i++)
            {
                if (i == idIndex || i == depthIndex) continue;
                if (TryNumber(values[i], out elev))
                {
                    result.CollarElevation = elev;
                    result.HasCollarElevation = true;
                    break;
                }
            }
            return result;
        }

        /// <summary>标签名含任一提示词且对应值非空时返回该索引。</summary>
        private static int MatchTag(IList<string> tags, IList<string> values, string[] hints)
        {
            return MatchTag(tags, values, hints, -1);
        }

        /// <summary>可排除指定索引的标签匹配，用于把孔深属性从高程识别中剔除。</summary>
        private static int MatchTag(IList<string> tags, IList<string> values, string[] hints, int excluded)
        {
            if (tags == null) return -1;
            int count = Math.Min(tags.Count, values == null ? 0 : values.Count);
            for (int i = 0; i < count; i++)
            {
                if (i == excluded) continue;
                string tag = tags[i] ?? "";
                if (tag.Length == 0) continue;
                if (string.IsNullOrWhiteSpace(values[i])) continue;
                for (int h = 0; h < hints.Length; h++)
                {
                    if (tag.IndexOf(hints[h], StringComparison.OrdinalIgnoreCase) >= 0) return i;
                }
            }
            return -1;
        }

        public static bool TryNumber(string raw, out double value)
        {
            value = 0.0;
            if (string.IsNullOrWhiteSpace(raw)) return false;
            return double.TryParse(raw.Trim(), NumberStyles.Float,
                       CultureInfo.InvariantCulture, out value) &&
                   !double.IsNaN(value) && !double.IsInfinity(value);
        }
    }
}
