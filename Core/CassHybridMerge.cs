using System;
using System.Collections.Generic;

namespace CadSectionTool.Core
{
    /// <summary>
    /// 混合采集源（Hybrid=2）的里程桶合并纯函数，CAD-free，可直接进单测。
    ///
    /// 输入两批已经统一到 VbaPointData 语义的轻量点：
    ///   ① 等高线交点链（含地形 DXD / 地质 DZD / 平峒 PMD / 钻孔 ZKD / 无效 INO）
    ///   ② CASS 高程点链（只产出地形 DXD，实测注记优先）
    ///
    /// 合并规则（对应 V0.2「统一走同一套里程桶合并，避免双计」）：
    ///   1) CASS 点全部保留；
    ///   2) 等高线链的非地形点全部保留——CASS 链不产出这些，丢掉会破坏出图外观；
    ///   3) 等高线链的地形点作补位：其里程桶内若已有 CASS 地形点则丢弃（避免双计），否则保留；
    ///   4) 结果按里程升序稳定排序，点类 / 标注来源 / 颜色 / Lor / 高程有无逐字保留。
    ///
    /// 不修改任何输入对象，不引用 AutoCAD / WinForms 类型。
    /// </summary>
    public static class CassHybridMerge
    {
        /// <summary>VbaInterpreter.PointClassification.DXD 的数值。</summary>
        public const int VbaTerrain = 0;

        public sealed class Point
        {
            public double Mileage;
            public double Elevation;
            public double X;
            public double Y;
            public int VbaClass;
            public string Handle = "";
            public string Label = "";
            public string LabelSource = "";
            public int ColorIndex;
            public int Lor;
            public bool HasElevationValue = true;
            /// <summary>V3.41.5：CASS 链点携带实测标记，合并后仍须保留以免 0.00 m 被误判。</summary>
            public bool MeasuredElevation = false;
            public bool FromCass;
        }

        public sealed class Stats
        {
            public int ContourInput;
            public int CassInput;
            public int NonTerrainKept;
            public int ContourTerrainSuppressed;
            public int ContourTerrainKept;
            public int Output;
        }

        /// <summary>
        /// 合并两批点。bucketMeters 为同里程合并桶宽，非法/≤0 时回落到 0.5 m。
        /// </summary>
        public static List<Point> Merge(IList<Point> contour, IList<Point> cass,
            double bucketMeters, out Stats stats)
        {
            stats = new Stats();
            List<Point> result = new List<Point>();
            double bucket = bucketMeters > 0 && !double.IsNaN(bucketMeters) && !double.IsInfinity(bucketMeters)
                ? bucketMeters : 0.5;

            if (cass != null)
            {
                for (int i = 0; i < cass.Count; i++)
                {
                    Point p = cass[i];
                    if (p == null) continue;
                    result.Add(p);
                    stats.CassInput++;
                }
            }

            // 被 CASS 地形点占用的里程桶（CASS 是实测，优先于等高线插值）
            HashSet<long> cassTerrainBuckets = new HashSet<long>();
            for (int i = 0; i < result.Count; i++)
            {
                if (result[i].VbaClass == VbaTerrain)
                    cassTerrainBuckets.Add(BucketOf(result[i].Mileage, bucket));
            }

            if (contour != null)
            {
                for (int i = 0; i < contour.Count; i++)
                {
                    Point p = contour[i];
                    if (p == null) continue;
                    stats.ContourInput++;

                    // 非地形点（地质/平峒/钻孔/无效）与 CASS 不冲突，全部保留
                    if (p.VbaClass != VbaTerrain)
                    {
                        result.Add(p);
                        stats.NonTerrainKept++;
                        continue;
                    }

                    // 地形点补位：同桶已有 CASS 实测点则丢弃，避免双计
                    if (cassTerrainBuckets.Contains(BucketOf(p.Mileage, bucket)))
                    {
                        stats.ContourTerrainSuppressed++;
                        continue;
                    }
                    result.Add(p);
                    stats.ContourTerrainKept++;
                }
            }

            // 稳定排序：里程升序；相同里程保持加入顺序（CASS 在前，等高线在后）
            List<Entry> entries = new List<Entry>(result.Count);
            for (int i = 0; i < result.Count; i++) entries.Add(new Entry(result[i], i));
            entries.Sort(CompareEntry);
            List<Point> ordered = new List<Point>(entries.Count);
            for (int i = 0; i < entries.Count; i++) ordered.Add(entries[i].Point);
            stats.Output = ordered.Count;
            return ordered;
        }

        private static long BucketOf(double mileage, double bucket)
        {
            double m = double.IsNaN(mileage) || double.IsInfinity(mileage) || mileage < 0 ? 0 : mileage;
            return (long)Math.Floor(m / bucket);
        }

        private sealed class Entry
        {
            public readonly Point Point;
            public readonly int Order;
            public Entry(Point p, int order) { Point = p; Order = order; }
        }

        private static int CompareEntry(Entry a, Entry b)
        {
            int c = a.Point.Mileage.CompareTo(b.Point.Mileage);
            return c != 0 ? c : a.Order.CompareTo(b.Order);
        }
    }
}
