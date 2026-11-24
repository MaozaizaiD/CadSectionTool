using System;
using System.Globalization;

namespace CadSectionTool.Core
{
    /// <summary>
    /// V3.25.0 · 岩层产状记录（真倾角口径）。CAD-free，可脱离 AutoCAD 单测。
    /// 倾向方位角自正北顺时针 0~360°；真倾角 0~90°（0=水平，90=直立）。
    /// </summary>
    public sealed class AttitudeRecord
    {
        /// <summary>产状点编号 / 层位代号。</summary>
        public string Id { get; set; }

        /// <summary>剖面上标注位置的里程（沿剖面线累计距离）。</summary>
        public double Mileage { get; set; }

        /// <summary>剖面上标注位置的高程（米）。</summary>
        public double Elevation { get; set; }

        /// <summary>
        /// V3.26.0 · 高程留空标记：true 时高程不手填，由地形线在该里程处自动吸附。
        /// 默认 false 以保留 V3.25.0 既有数据口径；仅当管理窗里该行「高程」留空时置 true。
        /// </summary>
        public bool AutoElevation { get; set; }

        /// <summary>岩层倾向方位角（度，自正北顺时针）。</summary>
        public double DipAzimuth { get; set; }

        /// <summary>岩层真倾角（度，0~90）。</summary>
        public double TrueDip { get; set; }

        /// <summary>岩性代号 / 名称，用于分层外推与图例。可空。</summary>
        public string Lithology { get; set; }

        public AttitudeRecord()
        {
            Id = "";
            Lithology = "";
        }

        public AttitudeRecord Clone()
        {
            return new AttitudeRecord
            {
                Id = this.Id ?? "",
                Mileage = this.Mileage,
                Elevation = this.Elevation,
                AutoElevation = this.AutoElevation,
                DipAzimuth = this.DipAzimuth,
                TrueDip = this.TrueDip,
                Lithology = this.Lithology ?? ""
            };
        }
    }

    /// <summary>视倾角换算结果。所有角度单位为度。</summary>
    public sealed class ApparentDipResult
    {
        /// <summary>带符号视倾角：正=沿剖面里程增大方向下倾，负=沿里程减小方向下倾。</summary>
        public double SignedDegrees { get; set; }

        /// <summary>视倾角绝对值（图面标注用）。</summary>
        public double Degrees { get; set; }

        /// <summary>剖线方位与岩层倾向的最小夹角（0~180°）。</summary>
        public double ThetaDegrees { get; set; }

        /// <summary>夹角的余弦（换算系数），直立岩层时为 0 但结果仍按直立处理。</summary>
        public double Coefficient { get; set; }

        /// <summary>剖面坐标下地层迹线斜率 dz/ds = -tan(视倾角)。</summary>
        public double SlopeTan { get; set; }

        /// <summary>是否沿里程增大方向下倾（SignedDegrees &gt;= 0）。</summary>
        public bool DipsTowardIncreasingMileage { get; set; }

        /// <summary>是否直立（真倾角 90°）。</summary>
        public bool IsVertical { get; set; }

        /// <summary>倾向线与剖线垂直：视倾角应为 0。</summary>
        public bool IsParallelToStrike { get; set; }
    }

    /// <summary>
    /// 视倾角（apparent dip）纯函数集合：
    /// tan α' = tan α · cos θ，θ = 剖线方位角 − 岩层倾向方位角。
    ///
    /// 方位角口径：CAD 世界坐标 X 向东、Y 向北；方位角自正北顺时针量取
    /// （0°=北 +Y，90°=东 +X，180°=南 −Y，270°=西 −X）。
    /// 剖线方位由起点→终点反算，故剖面里程增大方向即剖线正向。
    ///
    /// 两条边界按地质实际而非纯数学不定式处理：
    /// ① α=0 水平层：任何剖面视倾角 0；
    /// ② α=90 直立层：任何剖面仍直立（视倾角 90），不因 cos θ=0 退化成 0；
    /// ③ θ=90°（剖线平行岩层走向）：视倾角 0，迹线水平。
    /// 所有方法确定性、无 IO、无 AutoCAD 运行时依赖。
    /// </summary>
    public static class ApparentDip
    {
        private const double Deg2Rad = Math.PI / 180.0;
        private const double Rad2Deg = 180.0 / Math.PI;
        private const double Eps = 1e-9;

        /// <summary>把任意角度归一化到 [0,360)。NaN / 无穷按 0 处理。</summary>
        public static double NormalizeAzimuth(double degrees)
        {
            if (double.IsNaN(degrees) || double.IsInfinity(degrees)) return 0.0;
            double v = degrees % 360.0;
            if (v < 0) v += 360.0;
            // 消除 -1e-15 之类的浮点负零
            if (v >= 360.0 - Eps) v = 0.0;
            return v;
        }

        /// <summary>由剖线两端平面坐标反算方位角（度，自正北顺时针）。退化成一点时返回 0。</summary>
        public static double AzimuthFromPoints(double x0, double y0, double x1, double y1)
        {
            double dx = x1 - x0;
            double dy = y1 - y0;
            if (Math.Abs(dx) < Eps && Math.Abs(dy) < Eps) return 0.0;
            return NormalizeAzimuth(Math.Atan2(dx, dy) * Rad2Deg);
        }

        /// <summary>两方位的最小夹角（0~180°）。</summary>
        public static double AngleBetween(double aDeg, double bDeg)
        {
            double c = Math.Cos((NormalizeAzimuth(aDeg) - NormalizeAzimuth(bDeg)) * Deg2Rad);
            if (c > 1) c = 1; else if (c < -1) c = -1;
            return Math.Acos(c) * Rad2Deg;
        }

        /// <summary>限幅到 [lo,hi]，非法数值取 lo。</summary>
        public static double Clamp(double v, double lo, double hi)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return lo;
            if (v < lo) return lo;
            if (v > hi) return hi;
            return v;
        }

        /// <summary>
        /// 核心换算。dipAzimuth / sectionAzimuth 自动归一化，trueDip 自动限幅到 [0,90]。
        /// 返回的 SlopeTan 即剖面坐标 (里程, 高程) 下地层迹线的斜率。
        /// </summary>
        public static ApparentDipResult Resolve(double dipAzimuth, double trueDip, double sectionAzimuth)
        {
            double azDip = NormalizeAzimuth(dipAzimuth);
            double azSec = NormalizeAzimuth(sectionAzimuth);
            double alpha = Clamp(trueDip, 0.0, 90.0);

            double thetaRad = (azSec - azDip) * Deg2Rad;
            double cosTheta = Math.Cos(thetaRad);
            if (Math.Abs(cosTheta) < Eps) cosTheta = 0.0;

            var r = new ApparentDipResult
            {
                ThetaDegrees = AngleBetween(azSec, azDip),
                Coefficient = cosTheta,
                IsVertical = alpha >= 90.0 - 1e-6,
                IsParallelToStrike = Math.Abs(Math.Abs(cosTheta)) < Eps
            };

            if (alpha <= Eps)
            {
                // 水平层
                r.SignedDegrees = 0;
                r.Degrees = 0;
                r.SlopeTan = 0;
                return r;
            }

            if (r.IsVertical)
            {
                // 直立层：迹线是竖直线，斜率数值上趋于无穷；用 ±90° 表示方向，
                // SlopeTan 给一个显式大值供绘制层裁剪（不参与数值计算路径）。
                r.SignedDegrees = cosTheta >= 0 ? 90.0 : -90.0;
                r.Degrees = 90.0;
                r.DipsTowardIncreasingMileage = r.SignedDegrees >= 0;
                r.SlopeTan = cosTheta >= 0 ? -1e9 : 1e9;
                return r;
            }

            double tanSigned = Math.Tan(alpha * Deg2Rad) * cosTheta;
            double signed = Math.Atan(tanSigned) * Rad2Deg;
            r.SignedDegrees = signed;
            r.Degrees = Math.Abs(signed);
            r.DipsTowardIncreasingMileage = signed >= 0;
            r.SlopeTan = -tanSigned;
            return r;
        }

        /// <summary>由剖线两端坐标直接换算（便捷入口）。</summary>
        public static ApparentDipResult ResolveFromSection(double dipAzimuth, double trueDip,
            double x0, double y0, double x1, double y1)
        {
            return Resolve(dipAzimuth, trueDip, AzimuthFromPoints(x0, y0, x1, y1));
        }

        /// <summary>图面标注文字，如「42.3°→」；decimal 位数限 0~4。</summary>
        public static string Format(ApparentDipResult r, int decimals)
        {
            if (r == null) return "";
            if (decimals < 0) decimals = 0;
            if (decimals > 4) decimals = 4;
            string arrow = r.DipsTowardIncreasingMileage ? "→" : "←";
            if (r.Degrees <= Eps) arrow = "—";
            return r.Degrees.ToString("F" + decimals, CultureInfo.InvariantCulture) + "°" + arrow;
        }
    }
}
