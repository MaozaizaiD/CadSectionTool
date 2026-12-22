using System;
using System.Collections.Generic;

namespace CadSectionTool.Core
{
    /// <summary>
    /// 采集时的图层选择模式。
    /// Mixed        = 原 VBA optAccL=False：一次选全部交点 "*" + nx=100。
    /// ByLayer      = 原 VBA optAccL=True：分别按三个图层名过滤，至少有一个非空图层名。
    /// EmptyByLayer = 用户勾了按图层却没填任何图层名：原 VBA 的过滤器 8="" 选不到实体，
    ///                必须显式记为空选择集，绝不能把它悄悄当成"全选"。
    /// </summary>
    public enum LayerSelectionMode
    {
        Mixed = 0,
        ByLayer = 1,
        EmptyByLayer = 2
    }

    /// <summary>
    /// 图层选择判定的纯函数集合。不引用任何 AutoCAD / WinForms 类型，
    /// 可直接链接进纯逻辑单元测试实跑。
    ///
    /// V3.4.0 的缺陷：QpProfileOptions.Final() 设 ByLayer=true 且三个图层名为空，
    /// 而 SelectEntity 里的 `string.IsNullOrEmpty(layerName) || layerName == "*"`
    /// 把"空过滤器"和"通配全选"混为一谈，于是同一批曲线被选三次
    /// （nx=0/2/1），每条曲线同时生成 DXD + DZD + PMD 三个点。
    /// 原 VBA 里只有 "*" 才是全选；空的图层过滤器选不到任何实体。
    /// </summary>
    public static class LayerSelectionPolicy
    {
        public const string Wildcard = "*";

        public static bool IsBlank(string raw)
        {
            return string.IsNullOrWhiteSpace(raw);
        }

        public static bool IsWildcard(string raw)
        {
            return !IsBlank(raw) && string.Equals(raw.Trim(), Wildcard, StringComparison.Ordinal);
        }

        /// <summary>逗号分隔的图层名规范化：去空白、去空项、按大小写不敏感去重。</summary>
        public static string[] SplitLayers(string raw)
        {
            List<string> list = new List<string>();
            if (IsBlank(raw)) return list.ToArray();
            string[] parts = raw.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                string token = parts[i] == null ? "" : parts[i].Trim();
                if (token.Length == 0) continue;
                bool exists = false;
                for (int j = 0; j < list.Count; j++)
                {
                    if (string.Equals(list[j], token, StringComparison.OrdinalIgnoreCase))
                    {
                        exists = true;
                        break;
                    }
                }
                if (!exists) list.Add(token);
            }
            return list.ToArray();
        }

        public static bool HasAnyLayer(string raw)
        {
            return SplitLayers(raw).Length > 0;
        }

        /// <summary>按「是否按图层 + 三个图层名」判定这一次采集该走哪条选择分支。</summary>
        public static LayerSelectionMode Resolve(bool byLayer,
            string terrainLayers, string geologyLayers, string aditLayers)
        {
            if (!byLayer) return LayerSelectionMode.Mixed;
            if (!HasAnyLayer(terrainLayers) && !HasAnyLayer(geologyLayers) && !HasAnyLayer(aditLayers))
                return LayerSelectionMode.EmptyByLayer;
            return LayerSelectionMode.ByLayer;
        }

        /// <summary>
        /// 把界面里读到的图层名规范成 SelectEntity 可用的过滤器值。
        /// 返回 "" 表示「这个分支一个实体都不该选」；返回 "*" 表示不过滤全选；
        /// 其余为按图层过滤的原始串（由 SplitLayers 再拆）。
        /// legacyFallback 仅用于对照 V3.4.0 行为，默认 false。
        /// </summary>
        public static string NormalizeFilter(string raw, bool legacyFallback)
        {
            if (IsBlank(raw)) return legacyFallback ? Wildcard : "";
            if (IsWildcard(raw)) return Wildcard;
            return raw.Trim();
        }

        public static bool ShouldUseUnfilteredSelection(string normalized)
        {
            return normalized == Wildcard;
        }

        public static bool ShouldSkip(string normalized)
        {
            return string.IsNullOrEmpty(normalized);
        }
    }
}
