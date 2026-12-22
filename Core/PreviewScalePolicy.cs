using System;

namespace CadSectionTool.Core
{
    /// <summary>
    /// 预览窗比例视图的纯计算结果（CAD-free，不引用 WinForms / AutoCAD）。
    /// 坐标约定：视图坐标相对绘图区左上角，X 向右为正，Y 向上为正；
    /// 里程 m → 屏幕 X = OriginX + m * PxPerMeterX；
    /// 高程 e → 屏幕 Y = BaselineY - (e - 基准高程) * PxPerMeterY。
    /// </summary>
    public sealed class PreviewScaleView
    {
        public double PxPerMeterX { get; set; }
        public double PxPerMeterY { get; set; }
        public double OriginX { get; set; }
        public double BaselineY { get; set; }
        public double Zoom { get; set; }
        public bool IsAbsolute { get; set; }

        public bool Valid
        {
            get
            {
                return PxPerMeterX > 0 && PxPerMeterY > 0 && Zoom > 0 &&
                    !double.IsNaN(PxPerMeterX) && !double.IsInfinity(PxPerMeterX) &&
                    !double.IsNaN(PxPerMeterY) && !double.IsInfinity(PxPerMeterY) &&
                    !double.IsNaN(OriginX) && !double.IsInfinity(OriginX) &&
                    !double.IsNaN(BaselineY) && !double.IsInfinity(BaselineY);
            }
        }

        public PreviewScaleView Copy()
        {
            return new PreviewScaleView
            {
                PxPerMeterX = PxPerMeterX,
                PxPerMeterY = PxPerMeterY,
                OriginX = OriginX,
                BaselineY = BaselineY,
                Zoom = Zoom,
                IsAbsolute = IsAbsolute
            };
        }

        /// <summary>横纵显示比，必须恒等于成图端 ssy/ssx = 横分母/纵分母。</summary>
        public double RatioYToX { get { return PxPerMeterX > 0 ? PxPerMeterY / PxPerMeterX : 0.0; } }
    }

    /// <summary>
    /// 预览窗比例尺策略（CAD-free 纯函数，单测与 UI 共用唯一口径）。
    ///
    /// 与成图端同源：成图 ssx=1000/横分母、ssy=1000/纵分母（图面 mm/实地 m），
    /// 因此预览的「纵/横像素比」必须恒等于 横分母/纵分母，垂直夸大才与成图一致。
    /// 图解尺不另写一套米数：把屏幕像素按 DPI 反算成图面 mm 后交给
    /// ScaleBarGeometry.Segments，保证标识读数与画面尺寸逐位一致。
    /// </summary>
    public static class PreviewScalePolicy
    {
        /// <summary>常用比例尺分母下拉项（显示为 1:N）。</summary>
        public static readonly int[] PresetDenominators = { 100, 200, 500, 1000, 2000, 5000, 10000 };

        /// <summary>默认分母，与 ProfileStyleSettings 出厂值一致。</summary>
        public const int DefaultDenominator = 1000;

        /// <summary>屏幕标准 DPI；g.DpiX 可用时以实际值为准。</summary>
        public const double DefaultDpi = 96.0;

        public const double MinZoom = 0.1;
        public const double MaxZoom = 20.0;
        public const double DefaultZoomStep = 1.25;

        /// <summary>UI 审查 M3：适应窗口时上下 / 左右各留 10% 边距，折线不再贴边或被压到底部。</summary>
        public const double FitMarginRatio = 0.10;

        /// <summary>默认图解尺像素长度（横尺），短边不压地形线。</summary>
        public const double DefaultBarPixels = 168.0;

        public static bool IsFinite(double v)
        {
            return !double.IsNaN(v) && !double.IsInfinity(v);
        }

        public static bool IsValidDenominator(int n)
        {
            return n > 0 && n <= int.MaxValue;
        }

        public static int NormalizeDenominator(int n)
        {
            return IsValidDenominator(n) ? n : 1000;
        }

        /// <summary>垂直夸大倍数 = 横分母 / 纵分母，与成图 ssy/ssx 同值。</summary>
        public static double VerticalExaggeration(int horizontalDenominator, int verticalDenominator)
        {
            int nx = NormalizeDenominator(horizontalDenominator);
            int ny = NormalizeDenominator(verticalDenominator);
            return (double)nx / (double)ny;
        }

        private static double ClampZoom(double zoom)
        {
            if (double.IsNaN(zoom) || double.IsInfinity(zoom) || zoom <= 0) return 1.0;
            if (zoom < MinZoom) return MinZoom;
            if (zoom > MaxZoom) return MaxZoom;
            return zoom;
        }

        /// <summary>
        /// 适应窗口：在严格保持纵/横比例关系 K=Nx/Ny 的前提下整幅落入画布。
        /// pxY = pxX * K，约束 pxX*L &lt;= 0.8W 且 pxX*K*Eh &lt;= 0.8H，取两者较小值；
        /// 余下 10% 上下 / 左右边距让折线与标尺不贴边，且整幅仍垂直居中。
        /// </summary>
        public static PreviewScaleView Fit(int nx, int ny, double totalMeters, double elevSpan,
            double widthPx, double heightPx)
        {
            int h = NormalizeDenominator(nx);
            int v = NormalizeDenominator(ny);
            double k = VerticalExaggeration(h, v);
            double len = IsFinite(totalMeters) && totalMeters > 0 ? totalMeters : 1.0;
            double span = IsFinite(elevSpan) && elevSpan > 0 ? elevSpan : 1.0;
            double w = IsFinite(widthPx) && widthPx > 0 ? widthPx : 1.0;
            double hh = IsFinite(heightPx) && heightPx > 0 ? heightPx : 1.0;

            double usableW = w * (1.0 - 2.0 * FitMarginRatio);
            double usableH = hh * (1.0 - 2.0 * FitMarginRatio);
            double byWidth = usableW / len;
            double byHeight = usableH / (span * k);
            double px = Math.Min(byWidth, byHeight);
            if (!IsFinite(px) || px <= 0) px = 1.0;

            double spanX = len * px;
            double spanY = span * px * k;
            return new PreviewScaleView
            {
                PxPerMeterX = px,
                PxPerMeterY = px * k,
                // 居中：绘图范围左右 / 上下各留至少 FitMarginRatio，YZ 轴标尺不再挤在左下角。
                OriginX = (w - spanX) / 2.0,
                BaselineY = (hh + spanY) / 2.0,
                Zoom = 1.0,
                IsAbsolute = false
            };
        }

        /// <summary>
        /// 1:1 实际比例：按屏幕 DPI 把 1:N 的图面 mm 直接映射成像素。
        /// 1:1000 时 1 m = 1000/1000 mm = 1 mm ≈ 3.78 px（96 DPI）。
        /// </summary>
        public static PreviewScaleView Absolute(int nx, int ny, double dpi)
        {
            int h = NormalizeDenominator(nx);
            int v = NormalizeDenominator(ny);
            double d = IsFinite(dpi) && dpi > 0 ? dpi : DefaultDpi;
            double pxPerMm = d / 25.4;
            return new PreviewScaleView
            {
                PxPerMeterX = (1000.0 / h) * pxPerMm,
                PxPerMeterY = (1000.0 / v) * pxPerMm,
                OriginX = 0,
                BaselineY = 0,
                Zoom = 1.0,
                IsAbsolute = true
            };
        }

        /// <summary>
        /// V3.40.1 · 视图重锚：把目标视图按旧视图在屏幕锚点处的模型坐标重新定位，
        /// 使锚点下的里程与高程在「适应窗口 ↔ 1:1 实际比例」切换前后保持不动。
        /// 高程以绘图区基准线为零点，切换前后基准高程不变，故可直接复用相对米数。
        /// </summary>
        public static PreviewScaleView Reanchor(PreviewScaleView target, PreviewScaleView previous,
            double anchorX, double anchorY)
        {
            PreviewScaleView v = target == null ? new PreviewScaleView() : target.Copy();
            if (!v.Valid || previous == null || !previous.Valid) return v;
            double ax = IsFinite(anchorX) ? anchorX : 0.0;
            double ay = IsFinite(anchorY) ? anchorY : 0.0;
            double metersX = (ax - previous.OriginX) / previous.PxPerMeterX;
            double metersY = (previous.BaselineY - ay) / previous.PxPerMeterY;
            v.OriginX = ax - metersX * v.PxPerMeterX;
            v.BaselineY = ay + metersY * v.PxPerMeterY;
            return v;
        }

        /// <summary>等比缩放，横纵同倍率，比例关系不变；锚点屏幕坐标保持不动。</summary>
        public static PreviewScaleView Zoom(PreviewScaleView view, double factor,
            double anchorX, double anchorY)
        {
            PreviewScaleView v = view == null ? new PreviewScaleView() : view.Copy();
            if (!v.Valid) return v;
            double oldZoom = ClampZoom(v.Zoom);
            double target = ClampZoom(oldZoom * factor);
            double f = target / oldZoom;
            double ox = IsFinite(anchorX) ? anchorX : 0.0;
            double oy = IsFinite(anchorY) ? anchorY : 0.0;
            v.OriginX = ox - (ox - v.OriginX) * f;
            v.BaselineY = oy + (v.BaselineY - oy) * f;
            v.PxPerMeterX *= f;
            v.PxPerMeterY *= f;
            v.Zoom = target;
            return v;
        }

        /// <summary>平移：只改原点，绝不改比例或缩放倍率。</summary>
        public static PreviewScaleView Pan(PreviewScaleView view, double dx, double dy)
        {
            PreviewScaleView v = view == null ? new PreviewScaleView() : view.Copy();
            if (!v.Valid) return v;
            if (IsFinite(dx)) v.OriginX += dx;
            if (IsFinite(dy)) v.BaselineY += dy;
            return v;
        }

        /// <summary>
        /// 生成图解尺：由当前 px/米 与 DPI 反算图面分母，复用成图端同一 Segments。
        /// 返回的端点像素 = 端点读数(米) × pxPerMeter，故缩放后读数与画面严格一致。
        /// </summary>
        public static ScaleBarResult Bar(double barPixels, double pxPerMeter, double dpi)
        {
            if (!IsFinite(barPixels) || barPixels <= 0 ||
                !IsFinite(pxPerMeter) || pxPerMeter <= 0 ||
                !IsFinite(dpi) || dpi <= 0)
                return new ScaleBarResult();

            double mmPerPixel = 25.4 / dpi;
            double drawnMm = barPixels * mmPerPixel;
            double mmPerMeter = pxPerMeter * mmPerPixel;
            double denominator = 1000.0 / mmPerMeter;
            if (!IsFinite(denominator) || denominator <= 0) return new ScaleBarResult();
            return ScaleBarGeometry.Segments(drawnMm, denominator);
        }

        /// <summary>
        /// 图解尺某端点对应的屏幕像素偏移，供渲染与单测共用。
        /// 用 EndpointsMm（含补齐的末段）反算，末段也能逐位对上画面尺寸。
        /// </summary>
        public static double BarEndpointPixels(ScaleBarResult bar, int index, double dpi)
        {
            if (bar == null || !bar.Valid || index < 0 || index >= bar.EndpointsMm.Length ||
                !IsFinite(dpi) || dpi <= 0)
                return 0.0;
            return bar.EndpointsMm[index] * dpi / 25.4;
        }
    }
}
