using System;
using System.Globalization;

namespace CadSectionTool.Core
{
    /// <summary>图解比例尺的纯几何结果；成图器只按端点 / 黑白格写 Polyline 与 Solid。</summary>
    public sealed class ScaleBarResult
    {
        /// <summary>分段端点在图纸上的横坐标（mm），长度 = 段数 + 1。</summary>
        public double[] EndpointsMm { get; set; }
        /// <summary>端点读数（实地方米），不含单位；单位由 UnitLabel 单独注在尺端。</summary>
        public string[] Labels { get; set; }
        /// <summary>每段是否涂黑（黑白相间）。</summary>
        public bool[] BlackCells { get; set; }
        /// <summary>尺头 1mm 细分刻度（mm），长度 11。</summary>
        public double[] HeadTicksMm { get; set; }
        public double StepMeters { get; set; }
        public double SegmentLengthMm { get; set; }
        public double TotalLengthMm { get; set; }
        public double HeadLengthMm { get; set; }
        public double BarHeightMm { get; set; }
        public string UnitLabel { get; set; }
        public int SegmentCount { get { return BlackCells == null ? 0 : BlackCells.Length; } }
        public bool Valid { get { return SegmentCount > 0 && EndpointsMm != null && EndpointsMm.Length == SegmentCount + 1; } }

        public ScaleBarResult()
        {
            EndpointsMm = new double[0];
            Labels = new string[0];
            BlackCells = new bool[0];
            HeadTicksMm = new double[0];
            UnitLabel = "m";
            HeadLengthMm = ScaleBarGeometry.HeadLengthMm;
            BarHeightMm = ScaleBarGeometry.BarHeightMm;
        }
    }

    /// <summary>
    /// V3.16.0 · 图解比例尺几何（CAD-free 纯函数）。
    ///
    /// 几何常量来自 GB/T 43214-2023 附录 E.3.3.6：总长 10cm、尺头 1cm、黑白相间、
    /// 单位 m 单独注在尺端（G2 2.3.1）。每段图上长度 = 实地方米 × 1000 / 分母，
    /// 与成图器 ssx=1000/nx、ssy=1000/ny 同源，不另算一套比例。
    /// </summary>
    public static class ScaleBarGeometry
    {
        public const double TotalLengthMm = 100.0;
        public const double HeadLengthMm = 10.0;
        public const double BarHeightMm = 2.5;
        public const int MaxSegments = 10;

        /// <summary>取不小于 ideal 的最小 1/2/5 × 10^k；非法输入返回 0。</summary>
        public static double NiceStep(double idealMeters)
        {
            if (double.IsNaN(idealMeters) || double.IsInfinity(idealMeters) || idealMeters <= 0) return 0.0;
            double exponent = Math.Floor(Math.Log10(idealMeters));
            double[] mantissas = { 1.0, 2.0, 5.0, 10.0 };
            for (int k = 0; k < 3; k++)
            {
                double power = Math.Pow(10.0, exponent + k);
                for (int i = 0; i < mantissas.Length; i++)
                {
                    double candidate = mantissas[i] * power;
                    if (candidate >= idealMeters - 1e-12) return candidate;
                }
            }
            return 0.0;
        }

        /// <summary>
        /// 生成一把水平尺。drawnLengthMm 默认 100mm；垂向尺由调用方传入
        /// 1000/ny 换算后的分母并旋转绘制，因此同一函数覆盖样式 1 与样式 2。
        /// 非法分母 / 非有限值 / 段数不足时返回 Valid=false，成图器据此零实体。
        /// </summary>
        public static ScaleBarResult Segments(double drawnLengthMm, double denominator,
            int maxSegments = MaxSegments)
        {
            ScaleBarResult r = new ScaleBarResult();
            if (double.IsNaN(drawnLengthMm) || double.IsInfinity(drawnLengthMm) || drawnLengthMm <= 0) return r;
            if (double.IsNaN(denominator) || double.IsInfinity(denominator) || denominator <= 0) return r;
            int cap = maxSegments <= 0 ? MaxSegments : (maxSegments > MaxSegments ? MaxSegments : maxSegments);

            double totalMeters = drawnLengthMm * denominator / 1000.0;
            double step = NiceStep(totalMeters / cap);
            if (step <= 0) return r;

            int count = (int)Math.Ceiling(totalMeters / step - 1e-9);
            if (count < 1) return r;
            if (count > cap) count = cap;

            double segmentMm = step * 1000.0 / denominator;
            r.StepMeters = step;
            r.SegmentLengthMm = segmentMm;
            r.TotalLengthMm = drawnLengthMm;
            r.EndpointsMm = new double[count + 1];
            r.Labels = new string[count + 1];
            r.BlackCells = new bool[count];
            for (int i = 0; i < count; i++)
            {
                r.EndpointsMm[i] = i * segmentMm;
                r.Labels[i] = ScaleSpec.Compact(i * step);
                r.BlackCells[i] = (i % 2) == 0;
            }
            // 最后一段补齐到规定总长，读数按实际实地距离给出。
            r.EndpointsMm[count] = drawnLengthMm;
            r.Labels[count] = ScaleSpec.Compact(totalMeters);

            r.HeadTicksMm = new double[(int)HeadLengthMm + 1];
            for (int i = 0; i < r.HeadTicksMm.Length; i++) r.HeadTicksMm[i] = i;
            r.UnitLabel = "m";
            return r;
        }

        /// <summary>端点读数格式化（供成图器与单测共用，避免各写一套小数位）。</summary>
        public static string Label(double meters)
        {
            return ScaleSpec.Compact(meters);
        }

        /// <summary>尺端单位文字，例如「m」；不允许把单位写进每个读数。</summary>
        public static string Unit(double meters, double denominator)
        {
            return new ScaleBarResult().UnitLabel;
        }
    }
}
