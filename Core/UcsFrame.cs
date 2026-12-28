using System;

namespace CadSectionTool.Core
{
    /// <summary>
    /// V369 / P2-1 · UCS→WCS 变换（I013）独立真源，从 ProfilePreflight.cs 抽离。
    /// 系统变量取出的三个向量先在这里组装成矩阵，再由 AutoCAD 侧 QpRuntime.ReadUcsFrame
    /// 统一读取后传入；体检单只读 SectionData 上的 UcsRotated/UcsOriginZ 摘要，
    /// 避免 UCS 判断在扫描器、解释器、体检单之间再次漂移。
    /// </summary>
    public sealed class UcsFrame
    {
        public double[] Origin { get; set; }
        public double[] XDir { get; set; }
        public double[] YDir { get; set; }

        public UcsFrame()
        {
            Origin = new double[] { 0, 0, 0 };
            XDir = new double[] { 1, 0, 0 };
            YDir = new double[] { 0, 1, 0 };
        }

        public static UcsFrame FromSystemVariables(object ucsOrg, object ucsXDir, object ucsYDir)
        {
            UcsFrame f = new UcsFrame();
            double[] o = AsVector(ucsOrg); if (o != null) f.Origin = o;
            double[] x = AsVector(ucsXDir); if (x != null) f.XDir = Normalize(x);
            double[] y = AsVector(ucsYDir); if (y != null) f.YDir = Normalize(y);
            return f;
        }

        private static double[] AsVector(object raw)
        {
            double[] v = raw as double[];
            if (v == null || v.Length < 3) return null;
            return new double[] { v[0], v[1], v[2] };
        }

        private static double[] Normalize(double[] v)
        {
            double n = Math.Sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]);
            if (n < 1e-12) return new double[] { 1, 0, 0 };
            return new double[] { v[0] / n, v[1] / n, v[2] / n };
        }

        public bool IsWorld()
        {
            return Math.Abs(Origin[0]) < 1e-9 && Math.Abs(Origin[1]) < 1e-9 &&
                   Math.Abs(Origin[2]) < 1e-9 &&
                   Math.Abs(XDir[0] - 1) < 1e-9 && Math.Abs(XDir[1]) < 1e-9 &&
                   Math.Abs(XDir[2]) < 1e-9 &&
                   Math.Abs(YDir[0]) < 1e-9 && Math.Abs(YDir[1] - 1) < 1e-9 && Math.Abs(YDir[2]) < 1e-9;
        }

        /// <summary>行主序 3×4 变换：前三列是 UCS 三轴在 WCS 中的方向，第四列是原点平移。</summary>
        public double[] ToWorldMatrix()
        {
            double[] x = XDir, y = YDir;
            double[] z = new double[]
            {
                x[1] * y[2] - x[2] * y[1],
                x[2] * y[0] - x[0] * y[2],
                x[0] * y[1] - x[1] * y[0]
            };
            return new double[]
            {
                x[0], y[0], z[0], Origin[0],
                x[1], y[1], z[1], Origin[1],
                x[2], y[2], z[2], Origin[2]
            };
        }

        public double[] Transform(double[] p)
        {
            if (p == null || p.Length < 3) return new double[] { 0, 0, 0 };
            double[] m = ToWorldMatrix();
            return new double[]
            {
                m[0] * p[0] + m[1] * p[1] + m[2] * p[2] + m[3],
                m[4] * p[0] + m[5] * p[1] + m[6] * p[2] + m[7],
                m[8] * p[0] + m[9] * p[1] + m[10] * p[2] + m[11]
            };
        }
    }
}
