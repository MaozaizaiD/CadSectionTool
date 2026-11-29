using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.Geometry;

namespace CadSectionTool.Core
{
    /// <summary>
    /// 剖面线「里程脊线」：把任意形状的剖面线（直线 / 多段线含弧段 / 圆弧 / 圆 / 椭圆 / 样条）
    /// 抽成一条按弧长累计的折线，供交点里程计算与里程→坐标反查共用。
    ///
    /// 关键不变量（向后兼容 V3.7.x）：当脊线只有两个共线顶点时，
    /// <see cref="ArcLengthAt"/> 对任意落在线上的点 p 必须等于 start 到 p 的 2D 距离，
    /// <see cref="TotalLength"/> 必须等于两顶点弦长。这样直线剖面线的里程与旧实现逐位相等。
    ///
    /// 纯几何：不引用 Autodesk.AutoCAD.DatabaseServices 或 Geometry.Curve，
    /// 仅依赖 Point3d 与平面 2D 数学，因此可脱离 AutoCAD 运行时单测，并接入
    /// net48 / net8 / 单测三套编译集合。
    /// </summary>
    public class ProfileSpine
    {
        private readonly List<Point3d> _vertices; // 沿曲线顺序排列的脊线顶点
        private readonly double[] _cum;            // _cum[i] = 起点到第 i 个顶点的累计 2D 弧长
        private readonly double[] _segLen;         // _segLen[i] = 第 i 段（vi→vi+1）的长度

        /// <summary>脊线总弧长（图面单位）。</summary>
        public double TotalLength { get; }

        /// <summary>脊线顶点数（含退化情形）。</summary>
        public int VertexCount => _vertices.Count;

        /// <summary>第 i 段（vi→vi+1）的弧长。i 越界时返回 0。</summary>
        public double SegmentLength(int i)
        {
            if (i < 0 || i >= _segLen.Length) return 0;
            return _segLen[i];
        }

        public ProfileSpine(List<Point3d> vertices)
        {
            _vertices = vertices == null ? new List<Point3d>() : new List<Point3d>(vertices);

            int n = _vertices.Count;
            _cum = new double[Math.Max(n, 1)];
            _segLen = new double[Math.Max(n - 1, 0)];

            double total = 0;
            for (int i = 1; i < n; i++)
            {
                double seg = Dist2d(_vertices[i - 1], _vertices[i]);
                _segLen[i - 1] = seg;
                total += seg;
                _cum[i] = total;
            }

            TotalLength = total;
        }

        /// <summary>
        /// 把点 p（应落在脊线上）投影到脊线，返回其累计弧长（真实里程）。
        /// p 精确落在某一脊线段上时返回该处精确弧长；偏离时取最近投影，作稳健估计。
        /// </summary>
        public double ArcLengthAt(Point3d p)
        {
            int n = _vertices.Count;
            if (n < 2) return 0;

            double bestM = 0;
            double bestDist = double.MaxValue;

            for (int i = 0; i < n - 1; i++)
            {
                Point3d a = _vertices[i];
                Point3d b = _vertices[i + 1];
                double dx = b.X - a.X;
                double dy = b.Y - a.Y;
                double len2 = dx * dx + dy * dy;

                double t = 0;
                if (len2 > 0)
                {
                    t = ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len2;
                    if (t < 0) t = 0;
                    else if (t > 1) t = 1;
                }

                double cx = a.X + t * dx;
                double cy = a.Y + t * dy;
                double d = Math.Sqrt((p.X - cx) * (p.X - cx) + (p.Y - cy) * (p.Y - cy));

                if (d < bestDist)
                {
                    bestDist = d;
                    bestM = _cum[i] + t * _segLen[i];
                }
            }

            return bestM;
        }

        /// <summary>
        /// V3.28.2 · A 方案「坐标垂足投影」：把任意平面点 p 最近点垂足投影到脊线，
        /// 返回累计弧长（里程）与带符号法向偏距（面向里程增大方向，左正右负）。
        /// 与 ArcLengthAt 共用「逐段求垂足、取最近」判据，因此里程口径逐位一致；
        /// 额外输出偏距供质量控制（QC）导出，不参与图面标签，保持 26/10 渲染基线。
        /// 端点外垂足夹到最近端点；退化脊线返回 (0,0,false)。
        /// </summary>
        public void FootprintAt(Point3d p, out double mileage, out double signedOffset, out bool projected)
        {
            mileage = 0;
            signedOffset = 0;
            projected = false;
            int n = _vertices.Count;
            if (n < 2) return;

            double bestDist = double.MaxValue;
            for (int i = 0; i < n - 1; i++)
            {
                Point3d a = _vertices[i];
                Point3d b = _vertices[i + 1];
                double dx = b.X - a.X;
                double dy = b.Y - a.Y;
                double len2 = dx * dx + dy * dy;

                double t = 0;
                if (len2 > 0)
                {
                    t = ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len2;
                    if (t < 0) t = 0;
                    else if (t > 1) t = 1;
                }

                double cx = a.X + t * dx;
                double cy = a.Y + t * dy;
                double ex = p.X - cx;
                double ey = p.Y - cy;
                double d = Math.Sqrt(ex * ex + ey * ey);

                if (d < bestDist)
                {
                    bestDist = d;
                    mileage = _cum[i] + t * _segLen[i];
                    double len = Math.Sqrt(len2);
                    // 左法向 (-dy, dx)/len：面向里程增大方向，落点偏左为正、偏右为负。
                    signedOffset = len > 0 ? (ex * (-dy) + ey * dx) / len : 0;
                    projected = true;
                }
            }
        }

        /// <summary>
        /// 给定累计弧长 m，返回脊线上对应的世界坐标点（里程→坐标反查，供预览/平峒定位）。
        /// m 越界时夹到端点。
        /// </summary>
        public Point3d PointAtMileage(double m)
        {
            int n = _vertices.Count;
            if (n == 0) return Point3d.Origin;
            if (n == 1) return _vertices[0];

            if (m <= 0) return _vertices[0];
            if (m >= TotalLength) return _vertices[n - 1];

            // 找到 m 落入的脊线段
            int seg = 0;
            for (int i = 0; i < n - 1; i++)
            {
                if (m <= _cum[i + 1] || i == n - 2)
                {
                    seg = i;
                    break;
                }
            }

            double segTotal = _segLen[seg];
            double t = segTotal > 0 ? (m - _cum[seg]) / segTotal : 0;
            if (t < 0) t = 0; else if (t > 1) t = 1;

            Point3d a = _vertices[seg];
            Point3d b = _vertices[seg + 1];
            return new Point3d(
                a.X + t * (b.X - a.X),
                a.Y + t * (b.Y - a.Y),
                a.Z + t * (b.Z - a.Z));
        }

        /// <summary>平面 2D 距离（忽略 Z），与旧实现 Utils.GeometryHelper.Distance2d 口径一致。</summary>
        private static double Dist2d(Point3d a, Point3d b)
        {
            double dx = a.X - b.X;
            double dy = a.Y - b.Y;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>
        /// 沿脊线构造一条「走廊」闭合多边形：把脊线按 <paramref name="halfWidth"/> 在左右两侧各外扩，
        /// 左带前向 + 右带后向拼接成闭合环（共 2·N 个点）。用于一次性围栏选择——
        /// 取代 VbaInterpreter 里逐段细矩形选择，使圆弧/曲线剖面线只做一次整图围栏选择。
        ///
        /// 纯 2D 数学，仅依赖 <see cref="Point3d"/>，不引用 DatabaseServices / WinForms，可 headless 单测。
        /// 退化（顶点不足 2 / halfWidth≤0 / 零长段）时退回空列表，调用方应保留逐段兜底。
        /// </summary>
        public static List<Point3d> BuildCorridorPolygon(List<Point3d> spineVerts, double halfWidth)
        {
            List<Point3d> result = new List<Point3d>();
            if (spineVerts == null || spineVerts.Count < 2 || halfWidth <= 0)
                return result;

            int n = spineVerts.Count;

            // 逐段左法向（指向脊线左侧的单位法向）。
            var leftNormal = new List<Point3d>(n - 1);
            for (int i = 0; i < n - 1; i++)
            {
                double dx = spineVerts[i + 1].X - spineVerts[i].X;
                double dy = spineVerts[i + 1].Y - spineVerts[i].Y;
                double len = Math.Sqrt(dx * dx + dy * dy);
                if (len > 1e-12)
                {
                    leftNormal.Add(new Point3d(-dy / len, dx / len, 0));
                }
                else
                {
                    leftNormal.Add(new Point3d(0, 0, 0)); // 零长段：法向退化，端点处用相邻段法向平均兜底
                }
            }

            // 每个顶点处的法向 = 相邻段左法向平均（端点用单侧）。
            var vertNormal = new List<Point3d>(n);
            for (int i = 0; i < n; i++)
            {
                Point3d a, b;
                if (i == 0) { a = leftNormal[0]; b = leftNormal[0]; }
                else if (i == n - 1) { a = leftNormal[n - 2]; b = leftNormal[n - 2]; }
                else { a = leftNormal[i - 1]; b = leftNormal[i]; }

                double nx = a.X + b.X;
                double ny = a.Y + b.Y;
                double nl = Math.Sqrt(nx * nx + ny * ny);
                if (nl > 1e-12) vertNormal.Add(new Point3d(nx / nl, ny / nl, 0));
                else vertNormal.Add(new Point3d(0, 0, 0));
            }

            // 左带前向 + 右带后向，闭合环。
            var leftPts = new List<Point3d>(n);
            var rightPts = new List<Point3d>(n);
            for (int i = 0; i < n; i++)
            {
                double nx = vertNormal[i].X;
                double ny = vertNormal[i].Y;
                if (nx == 0 && ny == 0)
                {
                    // 法向退化：退化为脊线本身（无外扩），仍保证几何不穿插。
                    leftPts.Add(spineVerts[i]);
                    rightPts.Add(spineVerts[i]);
                }
                else
                {
                    leftPts.Add(new Point3d(
                        spineVerts[i].X + nx * halfWidth,
                        spineVerts[i].Y + ny * halfWidth,
                        spineVerts[i].Z));
                    rightPts.Add(new Point3d(
                        spineVerts[i].X - nx * halfWidth,
                        spineVerts[i].Y - ny * halfWidth,
                        spineVerts[i].Z));
                }
            }

            for (int i = 0; i < n; i++) result.Add(leftPts[i]);
            for (int i = n - 1; i >= 0; i--) result.Add(rightPts[i]);
            return result;
        }
    }
}
