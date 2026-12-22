using System;
using System.Collections.Generic;

namespace CadSectionTool.Core
{
    public struct PlanarPoint
    {
        public double X;
        public double Y;
        public PlanarPoint(double x, double y) { X = x; Y = y; }
    }

    /// <summary>一个可作为高程来源的图面点（POINT 实体或块内高程点）。</summary>
    public struct ElevationPointSample
    {
        public PlanarPoint Position;
        public double Elevation;
        public string Handle;
    }

    public sealed class ProjectionResult
    {
        public double DistanceAlong;
        public double Offset;
        public int SegmentIndex;
        public bool Valid;
    }

    /// <summary>块内 / 外部参照内实体的扫描上限与开关，避免大图被放大数倍采集量拖死。</summary>
    public sealed class NestedScanPolicy
    {
        public bool IncludeBlocks { get; set; }
        public bool IncludeXrefs { get; set; }
        public bool IncludeFrozenLayers { get; set; }
        public int MaxEntities { get; set; }
        public int MaxDepth { get; set; }

        public static NestedScanPolicy Legacy()
        {
            // 定稿版行为：不看块、不看参照、不设上限（因为没有嵌套遍历）。
            return new NestedScanPolicy
            {
                IncludeBlocks = false,
                IncludeXrefs = false,
                IncludeFrozenLayers = false,
                MaxEntities = 20000,
                MaxDepth = 4
            };
        }
    }

    /// <summary>
    /// 平面几何纯函数：块变换、折线投影、线段求交。
    /// 单元测试用"炸开 vs 做成块"两种形态喂同一批线，验证交点与里程逐点相等，
    /// 不需要启动 AutoCAD。AutoCAD 侧只负责把 Matrix3d 拆成 9 个数传进来。
    /// </summary>
    public static class PlanarGeometry
    {
        /// <summary>行主序 3x3 仿射矩阵，最后一行为 (0,0,1)。</summary>
        public static double[] Identity()
        {
            return new double[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 };
        }

        public static double[] BlockMatrix(double tx, double ty, double rotation,
            double scaleX, double scaleY)
        {
            double c = Math.Cos(rotation);
            double s = Math.Sin(rotation);
            // 先缩放，再旋转，最后平移：R * S 后接 T
            return new double[]
            {
                c * scaleX, -s * scaleY, tx,
                s * scaleX,  c * scaleY, ty,
                0,           0,          1
            };
        }

        /// <summary>a 之后作用 b，即返回 b*a（与 Matrix3d.PreMultiplyBy 一致）。</summary>
        public static double[] Multiply(double[] a, double[] b)
        {
            if (a == null || b == null || a.Length < 9 || b.Length < 9) return Identity();
            double[] r = new double[9];
            for (int row = 0; row < 3; row++)
            {
                for (int col = 0; col < 3; col++)
                {
                    double sum = 0;
                    for (int k = 0; k < 3; k++) sum += b[row * 3 + k] * a[k * 3 + col];
                    r[row * 3 + col] = sum;
                }
            }
            return r;
        }

        public static PlanarPoint Transform(PlanarPoint p, double[] m)
        {
            if (m == null || m.Length < 9) return p;
            double w = m[6] * p.X + m[7] * p.Y + m[8];
            if (Math.Abs(w) < 1e-12) w = 1.0;
            return new PlanarPoint(
                (m[0] * p.X + m[1] * p.Y + m[2]) / w,
                (m[3] * p.X + m[4] * p.Y + m[5]) / w);
        }

        public static double TransformLength(double length, double[] m)
        {
            if (m == null || m.Length < 9) return length;
            double sx = Math.Sqrt(m[0] * m[0] + m[3] * m[3]);
            double sy = Math.Sqrt(m[1] * m[1] + m[4] * m[4]);
            return length * Math.Max(sx, sy);
        }

        /// <summary>把点投影到折线，给出沿线里程和垂距。用于高程点不在线上时按宽度补点（I008）。</summary>
        public static ProjectionResult ProjectToPolyline(PlanarPoint p, IList<PlanarPoint> line)
        {
            ProjectionResult result = new ProjectionResult();
            result.Valid = false;
            result.SegmentIndex = -1;
            if (line == null || line.Count < 2) return result;

            double accumulated = 0;
            double bestOffset = double.MaxValue;
            for (int i = 0; i < line.Count - 1; i++)
            {
                PlanarPoint a = line[i];
                PlanarPoint b = line[i + 1];
                double dx = b.X - a.X;
                double dy = b.Y - a.Y;
                double len2 = dx * dx + dy * dy;
                double t = 0;
                if (len2 > 1e-18)
                    t = ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len2;
                if (t < 0) t = 0;
                if (t > 1) t = 1;
                double qx = a.X + dx * t;
                double qy = a.Y + dy * t;
                double offset = Math.Sqrt((p.X - qx) * (p.X - qx) + (p.Y - qy) * (p.Y - qy));
                if (offset < bestOffset)
                {
                    bestOffset = offset;
                    double segLen = Math.Sqrt(len2);
                    result.DistanceAlong = accumulated + segLen * t;
                    result.Offset = offset;
                    result.SegmentIndex = i;
                    result.Valid = true;
                }
                accumulated += Math.Sqrt(len2);
            }
            return result;
        }

        /// <summary>挑出落在剖面线搜索宽度内的高程点，按里程排序；同一里程只保留垂距最小的那个。</summary>
        public static List<ElevationPointSample> SelectWithinWidth(
            IList<ElevationPointSample> samples, IList<PlanarPoint> line, double width)
        {
            List<ElevationPointSample> hits = new List<ElevationPointSample>();
            if (samples == null || line == null || line.Count < 2 || double.IsNaN(width) || width <= 0)
                return hits;

            List<double> along = new List<double>();
            List<double> offsets = new List<double>();
            for (int i = 0; i < samples.Count; i++)
            {
                ProjectionResult pr = ProjectToPolyline(samples[i].Position, line);
                if (!pr.Valid || pr.Offset > width) continue;
                hits.Add(samples[i]);
                along.Add(pr.DistanceAlong);
                offsets.Add(pr.Offset);
            }

            // 稳定插入排序：里程相同时按垂距，再按 Handle 字典序，保证多次运行结果一致。
            for (int i = 1; i < hits.Count; i++)
            {
                int j = i;
                while (j > 0 && ShouldSwap(hits[j - 1], hits[j], along[j - 1], along[j],
                                            offsets[j - 1], offsets[j]))
                {
                    ElevationPointSample tp = hits[j]; hits[j] = hits[j - 1]; hits[j - 1] = tp;
                    double ta = along[j]; along[j] = along[j - 1]; along[j - 1] = ta;
                    double to = offsets[j]; offsets[j] = offsets[j - 1]; offsets[j - 1] = to;
                    j--;
                }
            }
            // V3.41.0 / G-12 · 注释承诺「同一里程只留垂距最小」，旧实现只排序不去重。
            // 排序后按里程桶去重：同里程（1e-6 容差）只保留第一个（垂距最小、Handle 字典序最小）。
            if (hits.Count > 1)
            {
                List<ElevationPointSample> dedup = new List<ElevationPointSample>(hits.Count);
                List<double> dedupAlong = new List<double>(hits.Count);
                for (int i = 0; i < hits.Count; i++)
                {
                    if (dedup.Count > 0 && Math.Abs(along[i] - dedupAlong[dedupAlong.Count - 1]) <= 1e-6)
                        continue; // 同里程已由排序保证垂距最小者在前
                    dedup.Add(hits[i]);
                    dedupAlong.Add(along[i]);
                }
                return dedup;
            }
            return hits;
        }

        private static bool ShouldSwap(ElevationPointSample a, ElevationPointSample b,
            double da, double db, double oa, double ob)
        {
            if (Math.Abs(da - db) > 1e-9) return da > db;
            if (Math.Abs(oa - ob) > 1e-9) return oa > ob;
            return string.CompareOrdinal(a.Handle ?? "", b.Handle ?? "") > 0;
        }

        /// <summary>两线段求交（含端点）。用于块内曲线与剖面线的解析夹具。</summary>
        public static bool TrySegmentIntersection(PlanarPoint a, PlanarPoint b,
            PlanarPoint c, PlanarPoint d, out PlanarPoint hit)
        {
            hit = new PlanarPoint(0, 0);
            double r_x = b.X - a.X, r_y = b.Y - a.Y;
            double s_x = d.X - c.X, s_y = d.Y - c.Y;
            double denom = r_x * s_y - r_y * s_x;
            if (Math.Abs(denom) < 1e-12) return false;
            double t = ((c.X - a.X) * s_y - (c.Y - a.Y) * s_x) / denom;
            double u = ((c.X - a.X) * r_y - (c.Y - a.Y) * r_x) / denom;
            if (t < -1e-9 || t > 1 + 1e-9 || u < -1e-9 || u > 1 + 1e-9) return false;
            hit = new PlanarPoint(a.X + t * r_x, a.Y + t * r_y);
            return true;
        }

        /// <summary>扫描上限判定：超限不静默截断，必须给出可回显的提示。</summary>
        public static bool WithinLimit(int seen, NestedScanPolicy policy, out string note)
        {
            note = "";
            if (policy == null) return true;
            int limit = policy.MaxEntities > 0 ? policy.MaxEntities : 20000;
            if (seen <= limit) return true;
            note = "嵌套实体数超过上限 " + limit.ToString() +
                   "，已停止继续遍历；可在设置中提高上限或关闭块/参照采集";
            return false;
        }
    }

    /// <summary>
    /// V3.41.0 / G-08 · 嵌套扫描计数状态机（CAD-free）。
    /// 顶层实体全量读出、不占嵌套上限；只有块/参照展开的实体受 MaxEntities 约束。
    /// 超限显式标记 Truncated 并给出可回显 Note，绝不静默当完整结果。
    /// </summary>
    public sealed class NestedScanCounter
    {
        private readonly int _limit;
        public int TopLevelCount { get; private set; }
        public int NestedCount { get; private set; }
        public bool Truncated { get; private set; }
        public string Note { get; private set; }

        public NestedScanCounter(NestedScanPolicy policy)
        {
            _limit = policy == null || policy.MaxEntities <= 0 ? 20000 : policy.MaxEntities;
            Note = "";
        }

        /// <summary>顶层实体：只累计总数，永不受嵌套上限约束。</summary>
        public void CountTopLevel() { TopLevelCount++; }

        /// <summary>嵌套实体：返回 true 表示可继续；超限返回 false 并标记截断。</summary>
        public bool CountNested()
        {
            if (Truncated) return false;
            NestedCount++;
            if (NestedCount <= _limit) return true;
            Truncated = true;
            Note = "嵌套实体数超过上限 " + _limit.ToString() +
                   "，嵌套内容可能不完整；可在设置中提高上限或关闭块/参照采集";
            return false;
        }
    }
}
