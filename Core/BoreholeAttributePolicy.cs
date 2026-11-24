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
            "孔口高程", "孔口标高", "高程", "标高", "孔深", "ELEV", "ELEVATION", "Z", "H"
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

            int elevIndex = MatchTag(tags, values, ElevationTagHints);
            double elev;
            if (elevIndex >= 0 && TryNumber(values[elevIndex], out elev))
            {
                result.CollarElevation = elev;
                result.HasCollarElevation = true;
                return result;
            }

            // 回退到原 VBA 顺序：第 1 个属性是孔口高程。
            if (count >= 2 && TryNumber(values[0], out elev))
            {
                result.CollarElevation = elev;
                result.HasCollarElevation = true;
                return result;
            }

            // 最后兜底：任意属性里第一个可解析且有限的数字，但不能把孔号当高程。
            for (int i = 0; i < count; i++)
            {
                if (i == idIndex) continue;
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
            if (tags == null) return -1;
            int count = Math.Min(tags.Count, values == null ? 0 : values.Count);
            for (int i = 0; i < count; i++)
            {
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
