using System;
using System.Collections.Generic;

namespace CadSectionTool.Core
{
    /// <summary>
    /// 同里程合并：按里程桶聚合候选点。
    /// 默认 NearestOffset（桶内取垂距最小者）；可选 DistanceWeightedAverage。
    /// 全程 double，被淘汰点由调用方写入审计（MergedAtMileage），不静默丢弃。
    /// </summary>
    public static class CassMergePolicy
    {
        /// <summary>一条参与合并的取样记录。</summary>
        public sealed class Item
        {
            public double Mileage;
            public double Elevation;
            public double Offset;       // 到剖面线的垂距（米）
            public int ElevationSource; // 1=注记优先, 0=Z
            public string Handle;
            public bool TextPreferred;  // 注记来源优先（tie-break 用）
        }

        /// <summary>一条合并输出。</summary>
        public sealed class Merged
        {
            public double Mileage;
            public double Elevation;
            public int ElevationSource;
            public string WinningHandle;
            public List<Item> Dropped = new List<Item>();
            public string AuditCode;
        }

        /// <summary>按里程桶分组并各桶择一。bucket 由 CassStationPolicy.MileageBucket(Δ) 给出。</summary>
        public static List<Merged> Merge(IList<Item> items, double bucket, CassMergeStrategy kind)
        {
            List<Merged> result = new List<Merged>();
            if (items == null || items.Count == 0) return result;
            double b = bucket > 0 ? bucket : 0.1;

            // 先按里程排序（稳定：同里程按垂距、Handle）。
            List<Item> sorted = new List<Item>(items);
            sorted.Sort((a, c) =>
            {
                int cmp = a.Mileage.CompareTo(c.Mileage);
                if (cmp != 0) return cmp;
                cmp = a.Offset.CompareTo(c.Offset);
                if (cmp != 0) return cmp;
                return string.CompareOrdinal(a.Handle ?? "", c.Handle ?? "");
            });

            List<Item> current = new List<Item>();
            double bucketStart = sorted[0].Mileage;
            for (int i = 0; i < sorted.Count; i++)
            {
                Item it = sorted[i];
                if (current.Count > 0 && it.Mileage - bucketStart >= b)
                {
                    result.Add(MergeBucket(current, bucketStart, kind));
                    current = new List<Item>();
                    bucketStart = it.Mileage;
                }
                current.Add(it);
            }
            if (current.Count > 0)
                result.Add(MergeBucket(current, bucketStart, kind));
            return result;
        }

        private static Merged MergeBucket(List<Item> bucket, double startMileage, CassMergeStrategy kind)
        {
            Merged m = new Merged();
            Item winner = null;
            if (kind == CassMergeStrategy.DistanceWeightedAverage)
            {
                double sumW = 0, sumWE = 0;
                const double eps = 0.01;
                for (int i = 0; i < bucket.Count; i++)
                {
                    double w = 1.0 / Math.Max(bucket[i].Offset, eps);
                    sumW += w;
                    sumWE += w * bucket[i].Elevation;
                    if (winner == null || bucket[i].Offset < winner.Offset) winner = bucket[i];
                }
                m.Elevation = sumW > 0 ? sumWE / sumW : winner.Elevation;
                m.ElevationSource = 3; // 插值/加权
                m.AuditCode = CassAuditCodes.MergedWeighted;
            }
            else
            {
                // NearestOffset：垂距最小 → 注记来源 → Handle 字典序。
                for (int i = 0; i < bucket.Count; i++)
                {
                    Item c = bucket[i];
                    if (winner == null || Prefer(c, winner)) winner = c;
                }
                m.Elevation = winner.Elevation;
                m.ElevationSource = winner.ElevationSource;
                m.AuditCode = CassAuditCodes.MergedAtMileage;
            }
            m.Mileage = startMileage;
            m.WinningHandle = winner.Handle;
            for (int i = 0; i < bucket.Count; i++)
                if (!object.ReferenceEquals(bucket[i], winner))
                    m.Dropped.Add(bucket[i]);
            return m;
        }

        private static bool Prefer(Item c, Item current)
        {
            if (Math.Abs(c.Offset - current.Offset) > 1e-9)
                return c.Offset < current.Offset;
            if (c.TextPreferred != current.TextPreferred)
                return c.TextPreferred;
            return string.CompareOrdinal(c.Handle ?? "", current.Handle ?? "") < 0;
        }
    }
}
