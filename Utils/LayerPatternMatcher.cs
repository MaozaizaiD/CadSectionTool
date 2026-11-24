using System;
using System.Collections.Generic;

namespace CadSectionTool.Utils
{
    /// <summary>
    /// 图层名通配匹配的唯一实现。
    /// 约定：pattern 为 "*" 表示全部；"*ABC" 后缀匹配；"ABC*" 前缀匹配；"*ABC*" 包含匹配；
    /// 其余为精确匹配（大小写不敏感）。空/null 模式永不匹配。
    /// 所有会触发 Substring 负长度的边界（如单个 "*"、"**"）在此显式处理，不抛异常。
    /// </summary>
    public static class LayerPatternMatcher
    {
        /// <summary>列表中任意一个模式命中即返回 true；列表为 null 或空时返回 false。</summary>
        public static bool IsMatch(string layerName, IEnumerable<string> patterns)
        {
            if (layerName == null || patterns == null)
                return false;

            foreach (string pattern in patterns)
            {
                if (Matches(layerName, pattern))
                    return true;
            }
            return false;
        }

        /// <summary>单个模式匹配，纯函数，不依赖 CAD 运行时。</summary>
        public static bool Matches(string layerName, string pattern)
        {
            if (layerName == null)
                return false;
            if (string.IsNullOrWhiteSpace(pattern))
                return false;

            string p = pattern.Trim();
            if (p == "*")
                return true;
            if (string.Equals(p, layerName, StringComparison.OrdinalIgnoreCase))
                return true;

            bool leadingStar = p.StartsWith("*", StringComparison.Ordinal);
            bool trailingStar = p.EndsWith("*", StringComparison.Ordinal);
            string core = p.Trim('*');
            if (core.Length == 0)
                return true; // "**" 等仅由星号组成的模式视为匹配全部

            if (leadingStar && trailingStar)
                return layerName.IndexOf(core, StringComparison.OrdinalIgnoreCase) >= 0;
            if (leadingStar)
                return layerName.EndsWith(core, StringComparison.OrdinalIgnoreCase);
            if (trailingStar)
                return layerName.StartsWith(core, StringComparison.OrdinalIgnoreCase);

            // 无通配符且未精确相等
            return false;
        }
    }
}
