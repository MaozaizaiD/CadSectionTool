using System;
using System.Collections.Generic;

namespace CadSectionTool.Models
{
    /// <summary>
    /// 剖面生成样式配置
    /// 控制剖面图的外观样式
    /// </summary>
    public class ProfileStyleSettings
    {
        #region 比例尺设置

        /// <summary>
        /// 平面图比例尺分母（如1000表示1:1000）
        /// </summary>
        public int MapScale { get; set; }

        /// <summary>
        /// 剖面横向比例尺分母
        /// </summary>
        public int HorizontalScale { get; set; }

        /// <summary>
        /// 剖面纵向比例尺分母
        /// </summary>
        public int VerticalScale { get; set; }

        #endregion

        #region 图层设置

        /// <summary>
        /// 剖面线图层名
        /// </summary>
        public string ProfileLineLayer { get; set; }

        /// <summary>
        /// 坐标轴图层名
        /// </summary>
        public string AxisLayer { get; set; }

        /// <summary>
        /// 网格线图层名
        /// </summary>
        public string GridLayer { get; set; }

        /// <summary>
        /// 标注文字图层名
        /// </summary>
        public string TextLayer { get; set; }

        /// <summary>
        /// 标题图层名
        /// </summary>
        public string TitleLayer { get; set; }

        #endregion

        #region 颜色设置

        /// <summary>
        /// 剖面线颜色索引（1=红, 2=黄, 3=绿, 7=白/黑）
        /// </summary>
        public int ProfileLineColor { get; set; }

        /// <summary>
        /// 坐标轴颜色索引
        /// </summary>
        public int AxisColor { get; set; }

        /// <summary>
        /// 网格线颜色索引
        /// </summary>
        public int GridColor { get; set; }

        /// <summary>
        /// 文字颜色索引
        /// </summary>
        public int TextColor { get; set; }

        #endregion

        #region 线宽设置

        /// <summary>
        /// 剖面线线宽（mm）
        /// </summary>
        public double ProfileLineWidth { get; set; }

        /// <summary>
        /// 坐标轴线宽
        /// </summary>
        public double AxisLineWidth { get; set; }

        /// <summary>
        /// 网格线宽
        /// </summary>
        public double GridLineWidth { get; set; }

        #endregion

        #region 文字设置

        /// <summary>
        /// 文字样式名
        /// </summary>
        public string TextStyleName { get; set; }

        /// <summary>
        /// 标题文字高度（图面单位）
        /// </summary>
        public double TitleHeight { get; set; }

        /// <summary>
        /// 标注文字高度
        /// </summary>
        public double AnnotationHeight { get; set; }

        /// <summary>
        /// 刻度文字高度
        /// </summary>
        public double TickLabelHeight { get; set; }

        #endregion

        #region 显示选项

        /// <summary>
        /// 是否显示网格线
        /// </summary>
        public bool ShowGridLines { get; set; }

        /// <summary>
        /// 是否显示关键点编号
        /// </summary>
        public bool ShowKeyPointNumbers { get; set; }

        /// <summary>
        /// 是否显示比例尺
        /// </summary>
        public bool ShowScaleBar { get; set; }

        /// <summary>
        /// 是否显示方位标注
        /// </summary>
        public bool ShowDirection { get; set; }

        /// <summary>
        /// 是否绘制剖面线下填充
        /// </summary>
        public bool ShowFill { get; set; }

        #endregion

        #region 边距设置

        /// <summary>
        /// 左边距（留给Y轴标注，图面单位）
        /// </summary>
        public double LeftMargin { get; set; }

        /// <summary>
        /// 右边距
        /// </summary>
        public double RightMargin { get; set; }

        /// <summary>
        /// 下边距（留给X轴标注）
        /// </summary>
        public double BottomMargin { get; set; }

        /// <summary>
        /// 上边距（留给标题）
        /// </summary>
        public double TopMargin { get; set; }

        #endregion

        #region 精度设置

        /// <summary>
        /// 里程小数位数
        /// </summary>
        public int DistancePrecision { get; set; }

        /// <summary>
        /// 高程小数位数
        /// </summary>
        public int ElevationPrecision { get; set; }

        /// <summary>
        /// 坐标小数位数
        /// </summary>
        public int CoordinatePrecision { get; set; }

        #endregion

        #region 标题设置

        /// <summary>
        /// 默认标题文本
        /// </summary>
        public string DefaultTitle { get; set; }

        #endregion

        #region 扩展设置

        /// <summary>
        /// 是否按剖面长度使用百分比作为扫描缓冲
        /// </summary>
        public bool BufferAsPercent { get; set; }

        /// <summary>
        /// 扫描缓冲百分比（例如5表示5%）
        /// </summary>
        public double BufferPercent { get; set; }

        /// <summary>
        /// 扫描缓冲（图面单位），当 BufferAsPercent 为 false 时使用
        /// </summary>
        public double ScanBufferUnits { get; set; }

        /// <summary>
        /// 曲线采样点数（用于 Arc/Spline/Circle 等）
        /// </summary>
        public int SamplePointsPerCurve { get; set; }

        /// <summary>
        /// 剖面主线的线型名（如 Continuous）
        /// </summary>
        public string ProfileLineLinetype { get; set; }

        #endregion

        #region 构造函数 - 默认值

        public ProfileStyleSettings()
        {
            // 比例尺默认值
            MapScale = 1000;
            HorizontalScale = 1000;
            VerticalScale = 200;

            // 图层默认值
            ProfileLineLayer = "剖面-地形线";
            AxisLayer = "剖面-坐标轴";
            GridLayer = "剖面-网格线";
            TextLayer = "剖面-标注文字";
            TitleLayer = "剖面-标题";

            // 颜色默认值
            ProfileLineColor = 1;    // 红
            AxisColor = 7;           // 白/黑
            GridColor = 8;           // 灰
            TextColor = 7;           // 白/黑

            // 线宽默认值
            ProfileLineWidth = 0.3;
            AxisLineWidth = 0.2;
            GridLineWidth = 0.1;

            // 文字默认值
            TextStyleName = "Standard";
            TitleHeight = 50;
            AnnotationHeight = 25;
            TickLabelHeight = 20;

            // 显示选项
            ShowGridLines = false;
            ShowKeyPointNumbers = true;
            ShowScaleBar = true;
            ShowDirection = true;
            ShowFill = false;

            // 边距默认值（图面单位，根据文字高度自动计算更合理，这里给默认值）
            LeftMargin = 120;
            RightMargin = 40;
            BottomMargin = 60;
            TopMargin = 80;

            // 精度
            DistancePrecision = 2;
            ElevationPrecision = 2;
            CoordinatePrecision = 2;

            // 标题
            DefaultTitle = "地形剖面图";

            // 扩展默认
            BufferAsPercent = false;
            BufferPercent = 5.0;
            ScanBufferUnits = 10.0;
            SamplePointsPerCurve = 40;
            ProfileLineLinetype = "Continuous";
        }

        #endregion
    }
}
