namespace CadSectionTool.Utils
{
    /// <summary>
    /// 几何容差常量类
    /// 所有几何比较都应使用这里定义的容差，避免浮点误差
    /// </summary>
    public static class Tolerance
    {
        /// <summary>
        /// 全局容差（图面单位，默认1e-6）
        /// 用于一般的几何比较
        /// </summary>
        public const double Global = 1e-6;

        /// <summary>
        /// 点相等判断容差（1e-4）
        /// 判断两个点是否重合
        /// </summary>
        public const double PointEqual = 1e-4;

        /// <summary>
        /// 求交运算容差（1e-6）
        /// Curve.IntersectWith 使用的容差
        /// </summary>
        public const double Intersection = 1e-6;

        /// <summary>
        /// 里程相等容差（米级，0.001）
        /// 判断两个交点是否在同一里程位置
        /// </summary>
        public const double MileageEqual = 0.001;

        /// <summary>
        /// 高程相等容差（米级，0.001）
        /// 判断高程是否相等
        /// </summary>
        public const double ElevationEqual = 0.001;

        /// <summary>
        /// 文字搜索半径倍数
        /// 用于等高线附近高程文字的搜索范围
        /// 乘以文字高度得到实际半径
        /// </summary>
        public const double TextSearchFactor = 5.0;

        /// <summary>
        /// 默认文字搜索半径（图面单位）
        /// </summary>
        public const double DefaultTextSearchRadius = 200.0;

        /// <summary>
        /// 空间筛选缓冲距离（图面单位）
        /// 用于剖面线范围扫描等高线时，向外扩展一点距离
        /// </summary>
        public const double SpatialFilterBuffer = 50.0;
    }
}
