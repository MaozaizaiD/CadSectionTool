using System;
using System.Collections.Generic;
using System.Globalization;

namespace CadSectionTool.Core
{
    /// <summary>
    /// 自动高程区间与刻度序列的计算结果。
    /// Ell / Emt 是外扩对齐后的标尺上下界；Ticks 是要在左右两侧逐值写出的完整刻度序列。
    /// </summary>
    public sealed class RulerRangeResult
    {
        public double Ell { get; set; }
        public double Emt { get; set; }
        public double Tick { get; set; }
        public double[] Ticks { get; set; }
        public string IntervalText { get; set; }
        public int ValidPointCount { get; set; }
        public bool AutoTickUsed { get; set; }
        public bool Valid { get; set; }
        public bool UsedFallback { get; set; }
    }

    /// <summary>
    /// 标尺自动区间的纯函数。不引用 AutoCAD / WinForms，可直接链接进纯逻辑单元测试。
    ///
    /// 原 VBA ufmDraw.frm：
    ///   MSTLT() 只统计 Classic=DXD（有高程值的地形点）的 ZOD 求 MSTL/MSTT；
    ///   UserForm_Initialize 自动填 txtELL=(MSTL\10-1)*10、txtEMT=(MSTT\10+1)*10；
    ///   DrawRFrame() 依此在左右两侧写出完整高程刻度数值。
    /// C# 移植时直接把 SectionData.Min/MaxElevation（含 Z=0 的 INO/PM/DZ 点）传给成图器，
    /// 且 DrawYTicks 从 (ell/ty)+1 起算，于是数据 540~640 被拉到 min=0，短区间 0~20
    /// 只剩 [10,20] —— 正是用户截图里两端竖直标尺只有两个数字的现象。
    /// </summary>
    public static class RulerRange
    {
        public const double DefaultTick = 10.0;
        public const int TargetTickCount = 10;

        /// <summary>
        /// 只取「有高程值的地形点」求范围，向下 / 向上各外扩一个刻度并对齐到刻度整数倍。
        /// dxdElevations 由调用方按 PointClass=Terrain 且 HasElevationValue=true 过滤后传入。
        /// </summary>
        public static RulerRangeResult Resolve(IEnumerable<double> dxdElevations,
            double tickY, bool autoTickInterval = false)
        {
            RulerRangeResult r = new RulerRangeResult();
            r.Ticks = new double[0];
            r.IntervalText = "";
            r.Valid = false;
            r.UsedFallback = true;
            r.Tick = NormalizeTick(tickY);

            double min = double.MaxValue;
            double max = double.MinValue;
            int n = 0;
            if (dxdElevations != null)
            {
                foreach (double v in dxdElevations)
                {
                    if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                    if (v < min) min = v;
                    if (v > max) max = v;
                    n++;
                }
            }
            r.ValidPointCount = n;
            if (n == 0) return r;   // 无有效地形点：调用方回退到旧行为，不臆造区间

            double tick = r.Tick;
            if (autoTickInterval)
            {
                tick = ChooseTick(max - min, tick);
                r.AutoTickUsed = true;
            }
            r.Tick = tick;

            // \ 在原 VBA 是整数除法；这里用 Floor 保证负数与小数都向外扩，不留边界缺口。
            double ell = (Math.Floor(min / tick) - 1.0) * tick;
            double emt = (Math.Floor(max / tick) + 1.0) * tick;
            if (!IsFinite(ell) || !IsFinite(emt) || emt <= ell) return r;

            int lo = (int)Math.Floor(ell / tick) + 1;
            int hi = (int)Math.Floor((emt + tick * 1e-9) / tick);
            if (hi < lo) return r;
            // 极端输入下不允许生成超大数组把 AutoCAD 卡死。
            const int MaxTicks = 10000;
            if (hi - lo + 1 > MaxTicks) return r;

            double[] ticks = new double[hi - lo + 1];
            for (int i = 0; i < ticks.Length; i++) ticks[i] = (lo + i) * tick;

            r.Ell = ell;
            r.Emt = emt;
            r.Ticks = ticks;
            r.IntervalText = Format(ell) + "~" + Format(emt);
            r.Valid = true;
            r.UsedFallback = false;
            return r;
        }

        /// <summary>按 1-2-5-10 序列为给定跨度挑一个刻度间距（AutoTickInterval 启用时使用）。</summary>
        public static double ChooseTick(double span, double preferred)
        {
            double fallback = NormalizeTick(preferred);
            if (!IsFinite(span) || span <= 0) return fallback;
            double raw = span / TargetTickCount;
            if (raw <= 0 || !IsFinite(raw)) return fallback;
            double exponent = Math.Floor(Math.Log10(raw));
            double magnitude = Math.Pow(10.0, exponent);
            if (!IsFinite(magnitude) || magnitude <= 0) return fallback;
            double[] seq = { 1.0, 2.0, 5.0, 10.0 };
            for (int i = 0; i < seq.Length; i++)
            {
                double candidate = seq[i] * magnitude;
                if (candidate >= raw - Math.Abs(raw) * 1e-12) return candidate;
            }
            return 10.0 * magnitude;
        }

        public static double NormalizeTick(double tick)
        {
            if (!IsFinite(tick) || tick <= 0) return DefaultTick;
            return tick;
        }

        private static bool IsFinite(double v)
        {
            return !double.IsNaN(v) && !double.IsInfinity(v);
        }

        private static string Format(double v)
        {
            return Math.Round(v, 6).ToString("0.######", CultureInfo.InvariantCulture);
        }
    }
}
