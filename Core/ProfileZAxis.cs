using System;
using System.Collections.Generic;

namespace CadSectionTool.Core
{
    /// <summary>
    /// V369 / C-P0-3 · 剖面线沿程 Z 轴（CAD-free 纯函数真源）。
    /// 显式记录每段剖面线的 (X, Y, Z)，把「探测剖线自身的高程基准」从单值 Elevation
    /// 假设升级为按 XY 投影的逐段线性插值；实际交点高程仍走 CurveElevationSampler.At
    /// 的独立语义，保持 V367 已锁定的「几何求交基准与高程语义分离」取舍。
    /// </summary>
    public static class ProfileZAxis
    {
        public const double DefaultTolerance = 1e-6;

        /// <summary>把 Point3d 顶点列表展平为 x,y,z 交替数组（调用方负责在 CAD 侧转换）。</summary>
        public static double[] Flatten(IList<double[]> xyzVertices)
        {
            if (xyzVertices == null || xyzVertices.Count < 2) return new double[0];
            double[] flat = new double[xyzVertices.Count * 3];
            for (int i = 0; i < xyzVertices.Count; i++)
            {
                double[] v = xyzVertices[i];
                if (v == null || v.Length < 3) return new double[0];
                flat[i * 3] = v[0];
                flat[i * 3 + 1] = v[1];
                flat[i * 3 + 2] = v[2];
            }
            return flat;
        }

        /// <summary>剖面线沿程 Z 是否真的有变化（全 0 或全等值返回 false，保证黄金路径逐位不变）。</summary>
        public static bool HasVariableZ(double[] xyz, double tolerance = DefaultTolerance)
        {
            if (xyz == null || xyz.Length < 6 || xyz.Length % 3 != 0) return false;
            double tol = tolerance > 0 ? tolerance : DefaultTolerance;
            double first = xyz[2];
            if (double.IsNaN(first) || double.IsInfinity(first)) return false;
            // x,y,z 交替数组：第 0 个顶点的 Z 在下标 2，后续顶点从 5 开始步长 3。
            for (int i = 5; i < xyz.Length; i += 3)
            {
                double z = xyz[i];
                if (double.IsNaN(z) || double.IsInfinity(z)) return false;
                if (Math.Abs(z - first) > tol) return true;
            }
            return false;
        }

        /// <summary>取探测线段中点在剖面线各段上的线性插值 Z；无变化或无效时回退 fallbackZ。</summary>
        public static double SampleMidZ(double[] xyz, double x0, double y0, double x1, double y1,
            double fallbackZ = 0.0)
        {
            return SampleAt(xyz, (x0 + x1) * 0.5, (y0 + y1) * 0.5, fallbackZ);
        }

        /// <summary>按 XY 投影找最近剖面线段，返回该点的线性插值 Z；无有效投影时回退 fallbackZ。</summary>
        public static double SampleAt(double[] xyz, double x, double y, double fallbackZ = 0.0)
        {
            if (!HasVariableZ(xyz)) return fallbackZ;
            if (double.IsNaN(x) || double.IsNaN(y) || double.IsInfinity(x) || double.IsInfinity(y))
                return fallbackZ;

            double bestDist2 = double.MaxValue;
            double bestZ = fallbackZ;
            bool found = false;
            int segCount = xyz.Length / 3 - 1;
            for (int i = 0; i < segCount; i++)
            {
                int a = i * 3, b = (i + 1) * 3;
                double ax = xyz[a], ay = xyz[a + 1], az = xyz[a + 2];
                double bx = xyz[b], by = xyz[b + 1], bz = xyz[b + 2];
                double dx = bx - ax, dy = by - ay;
                double len2 = dx * dx + dy * dy;
                double t = 0.0;
                if (len2 > 1e-18)
                {
                    t = ((x - ax) * dx + (y - ay) * dy) / len2;
                    if (t < 0.0) t = 0.0;
                    else if (t > 1.0) t = 1.0;
                }
                double px = ax + dx * t, py = ay + dy * t;
                double ex = x - px, ey = y - py;
                double d2 = ex * ex + ey * ey;
                if (!found || d2 < bestDist2)
                {
                    found = true;
                    bestDist2 = d2;
                    bestZ = az + (bz - az) * t;
                }
            }
            return found ? bestZ : fallbackZ;
        }
    }
}
