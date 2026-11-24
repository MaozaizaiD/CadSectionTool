using System;
using System.Collections.Generic;

namespace CadSectionTool.Core
{
    /// <summary>
    /// V3.26.0 · 地形高程基准（CAD-free 纯函数）。
    ///
    /// 解决的问题：产状点、钻孔孔口、样品在现实工作中都只按「里程」记录，
    /// 绝对高程往往不填（或由地形图读取）。V3.25.0 强制手填高程，用户填了与
    /// 图面窗口不一致的数值（例如 300，而剖面高程窗口是 500~650），
    /// 符号就会被画到窗口外而被裁切——这正是「视倾角算出来了却不在图上显示」的根因。
    ///
    /// 统一口径：里程 s 为主键；高程 z 可缺省，缺省时用本类按地形线线性插值吸附；
    /// 边界外夹到首/末点高程，保证任何输入都落在图面窗口附近，绝不飘出图外。
    /// </summary>
    public sealed class TerrainNode
    {
        public double Mileage { get; set; }
        public double Elevation { get; set; }

        public TerrainNode() { }

        public TerrainNode(double mileage, double elevation)
        {
            Mileage = mileage;
            Elevation = elevation;
        }

        public TerrainNode Clone() { return new TerrainNode(Mileage, Elevation); }
    }

    public static class TerrainProfile
    {
        private const double Eps = 1e-9;

        /// <summary>
        /// 归一化地形线：剔除非法数值、按里程升序、合并同里程点（保留最后一个高程）。
        /// 结果确定，可单测；返回新列表，不改动入参。
        /// </summary>
        public static List<TerrainNode> Normalize(IEnumerable<TerrainNode> src)
        {
            var list = new List<TerrainNode>();
            if (src == null) return list;
            foreach (var n in src)
            {
                if (n == null) continue;
                if (double.IsNaN(n.Mileage) || double.IsInfinity(n.Mileage)) continue;
                if (double.IsNaN(n.Elevation) || double.IsInfinity(n.Elevation)) continue;
                list.Add(new TerrainNode(n.Mileage, n.Elevation));
            }
            list.Sort((a, b) => a.Mileage.CompareTo(b.Mileage));

            var clean = new List<TerrainNode>();
            foreach (var n in list)
            {
                if (clean.Count > 0 && Math.Abs(clean[clean.Count - 1].Mileage - n.Mileage) < Eps)
                    clean[clean.Count - 1] = new TerrainNode(n.Mileage, n.Elevation);
                else
                    clean.Add(n);
            }
            return clean;
        }

        /// <summary>由「里程 / 高程」两列构造地形线，长度不一致时按较短者截断。</summary>
        public static List<TerrainNode> FromPairs(IList<double> mileages, IList<double> elevations)
        {
            var list = new List<TerrainNode>();
            if (mileages == null || elevations == null) return list;
            int n = Math.Min(mileages.Count, elevations.Count);
            for (int i = 0; i < n; i++)
                list.Add(new TerrainNode(mileages[i], elevations[i]));
            return Normalize(list);
        }

        /// <summary>
        /// 指定里程处的地形高程。窗口外夹到首/末点高程；无有效节点时返回 fallback。
        /// 这是所有「高程可缺省」地质对象的唯一吸附入口。
        /// </summary>
        public static double ElevationAt(IList<TerrainNode> nodes, double mileage, double fallback)
        {
            if (nodes == null || nodes.Count == 0) return fallback;
            if (nodes.Count == 1) return nodes[0].Elevation;
            if (double.IsNaN(mileage) || double.IsInfinity(mileage)) return fallback;
            if (mileage <= nodes[0].Mileage) return nodes[0].Elevation;
            if (mileage >= nodes[nodes.Count - 1].Mileage) return nodes[nodes.Count - 1].Elevation;

            // 二分：找到最后一个 Mileage <= mileage 的下标。
            int lo = 0, hi = nodes.Count - 1;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (nodes[mid].Mileage <= mileage) lo = mid;
                else hi = mid - 1;
            }
            var a = nodes[lo];
            var b = nodes[Math.Min(lo + 1, nodes.Count - 1)];
            double span = b.Mileage - a.Mileage;
            if (span <= Eps) return a.Elevation;
            double t = (mileage - a.Mileage) / span;
            return a.Elevation + t * (b.Elevation - a.Elevation);
        }

        /// <summary>地形高程范围（用于管理窗预览窗口兜底）。无数据时返回 false。</summary>
        public static bool Extent(IList<TerrainNode> nodes, out double minE, out double maxE)
        {
            minE = 0; maxE = 1;
            if (nodes == null || nodes.Count == 0) return false;
            minE = double.MaxValue; maxE = double.MinValue;
            foreach (var n in nodes)
            {
                if (n.Elevation < minE) minE = n.Elevation;
                if (n.Elevation > maxE) maxE = n.Elevation;
            }
            return true;
        }

        /// <summary>里程跨度（用于剖面横向窗口兜底）。</summary>
        public static double MileageSpan(IList<TerrainNode> nodes)
        {
            if (nodes == null || nodes.Count < 2) return 0;
            return nodes[nodes.Count - 1].Mileage - nodes[0].Mileage;
        }
    }
}
