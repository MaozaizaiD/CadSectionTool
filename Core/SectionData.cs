using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.Geometry;

namespace CadSectionTool.Core
{
    /// <summary>
    /// 剖面交点数据类
    /// 存储单个交点的所有信息
    /// </summary>
    public class SectionPoint
    {
        /// <summary>
        /// 序号（从1开始）
        /// </summary>
        public int Index { get; set; }

        /// <summary>
        /// 沿剖面线方向的累计距离（里程）
        /// 单位：图面单位（根据比例尺换算为实际距离）
        /// </summary>
        public double Distance { get; set; }

        /// <summary>
        /// 高程值
        /// 单位：米
        /// </summary>
        public double Elevation { get; set; }

        /// <summary>
        /// CAD坐标系中的平面位置（X, Y, Z=高程）
        /// </summary>
        public Point3d Position { get; set; }

        /// <summary>
        /// 注释/类型标记
        /// 预定义：J-建筑、L-公路、Z-钻孔、K-陡坎
        /// </summary>
        public string Annotation { get; set; }

        /// <summary>
        /// 所在等高线的图层名
        /// </summary>
        public string ContourLayer { get; set; }

        /// <summary>
        /// 高程来源
        /// 0=Z值, 1=文字识别, 2=手动输入, 3=插值
        /// </summary>
        public int ElevationSource { get; set; }

        /// <summary>
        /// 是否为关键点（最高点、最低点、拐点等）
        /// </summary>
        public bool IsKeyPoint { get; set; }

        /// <summary>
        /// 点类型（地形点/地质点/平峒点/无效点）
        /// </summary>
        public PointClassType PointClass { get; set; }

        /// <summary>
        /// V3.5.0：这个点有没有真实高程值（Z 是否明显偏离 UCS 原点）。
        /// 由采集侧的 PointLabelPolicy.HasElevationValue 给出，
        /// 成图器据此决定是否允许写 pm 标注，不再靠 label 字符串猜语义。
        /// 默认 true：手工构造 / CSV 导入的点同样是"有高程值"的地形点。
        /// </summary>
        public bool HasElevationValue { get; set; } = true;

        /// <summary>
        /// V3.41.5：高程是否为实测值（CASS 注记 / 实体 Z）。实测 0.00 m 有真实高程，
        /// 不参与「无高程值点」四档改写；等高线链默认 false，旧数据逐位不变。
        /// </summary>
        public bool MeasuredElevation { get; set; } = false;

        /// <summary>V3.5.0：标注来源标记（DXD / DZ / PM / IN），供逐实体验证与导出使用。</summary>
        public string LabelSource { get; set; } = string.Empty;

        /// <summary>
        /// 供 DataGridViewComboBoxColumn 绑定的可读写字符串。
        /// 直接把枚举绑到只有中文字符串的 ComboBox 列会触发 DataError 并显示空白。
        /// </summary>
        public string PointClassText
        {
            get
            {
                int idx = Utils.UiInteractionRules.ClassToComboIndex((int)PointClass);
                return Utils.UiInteractionRules.PointClassLabels[idx];
            }
            set
            {
                int idx = Array.IndexOf(Utils.UiInteractionRules.PointClassLabels, value);
                PointClass = (PointClassType)Utils.UiInteractionRules.ComboIndexToClass(idx);
            }
        }

        /// <summary>
        /// 点的标识/名称（如地质点编号、平峒编号等）
        /// </summary>
        public string PointLabel { get; set; }

        /// <summary>
        /// 平峒方向（左或右）
        /// </summary>
        public AditDirection AditDir { get; set; }

        /// <summary>
        /// 对应的等高线实体Handle（用于高亮定位）
        /// </summary>
        public string ContourHandle { get; set; }

        /// <summary>
        /// 等高线颜色索引（用于绘制地质点时使用原始颜色）
        /// </summary>
        public int ColorIndex { get; set; }

        /// <summary>
        /// 构造函数
        /// </summary>
        public SectionPoint()
        {
            Index = 0;
            Distance = 0;
            Elevation = 0;
            Position = Point3d.Origin;
            Annotation = string.Empty;
            ContourLayer = string.Empty;
            ElevationSource = 0;
            IsKeyPoint = false;
            PointClass = PointClassType.Terrain;
            PointLabel = string.Empty;
            AditDir = AditDirection.Left;
            ContourHandle = string.Empty;
        }

        /// <summary>
        /// 带参数的构造函数
        /// </summary>
        public SectionPoint(double distance, double elevation, Point3d position)
        {
            Distance = distance;
            Elevation = elevation;
            Position = position;
            Annotation = string.Empty;
            ContourLayer = string.Empty;
        }

        /// <summary>
        /// 克隆当前对象
        /// </summary>
        public SectionPoint Clone()
        {
            return new SectionPoint
            {
                Index = this.Index,
                Distance = this.Distance,
                Elevation = this.Elevation,
                Position = this.Position,
                Annotation = this.Annotation,
                ContourLayer = this.ContourLayer,
                ElevationSource = this.ElevationSource,
                IsKeyPoint = this.IsKeyPoint,
                PointClass = this.PointClass,
                PointLabel = this.PointLabel,
                AditDir = this.AditDir,
                ContourHandle = this.ContourHandle,
                ColorIndex = this.ColorIndex,
                HasElevationValue = this.HasElevationValue,
                MeasuredElevation = this.MeasuredElevation,
                LabelSource = this.LabelSource
            };
        }

        /// <summary>
        /// 返回字符串表示
        /// </summary>
        public override string ToString()
        {
            return $"[{Index}] 距离={Distance:F2}, 高程={Elevation:F2}, 位置=({Position.X:F2},{Position.Y:F2})";
        }
    }

    /// <summary>
    /// 剖面线段类
    /// 表示折线剖面中的一段
    /// </summary>
    public class SectionSegment
    {
        /// <summary>
        /// 段起点
        /// </summary>
        public Point3d StartPoint { get; set; }

        /// <summary>
        /// 段终点
        /// </summary>
        public Point3d EndPoint { get; set; }

        /// <summary>
        /// 段长度（平面距离）
        /// </summary>
        public double Length { get; set; }

        /// <summary>
        /// 起点处的累计里程
        /// </summary>
        public double StartMileage { get; set; }

        /// <summary>
        /// 终点处的累计里程
        /// </summary>
        public double EndMileage
        {
            get { return StartMileage + Length; }
        }

        /// <summary>
        /// 段索引
        /// </summary>
        public int SegmentIndex { get; set; }

        /// <summary>
        /// 构造函数
        /// </summary>
        public SectionSegment()
        {
            StartPoint = Point3d.Origin;
            EndPoint = Point3d.Origin;
            Length = 0;
            StartMileage = 0;
            SegmentIndex = 0;
        }

        /// <summary>
        /// 用两点构造线段，自动计算长度
        /// </summary>
        public SectionSegment(Point3d start, Point3d end)
        {
            StartPoint = start;
            EndPoint = end;
            Length = start.DistanceTo(end);
            StartMileage = 0;
        }
    }

    /// <summary>
    /// 剖面数据集合类
    /// 管理完整的剖面数据，包括剖面线和所有交点
    /// </summary>
    public class SectionData
    {
        #region 字段

        private List<SectionPoint> _points;
        private List<SectionSegment> _segments;
        private List<Point3d> _profileVertices;
        private ProfileSpine _spine;

        #endregion

        #region 属性

        /// <summary>
        /// 剖面线顶点列表（原始输入）
        /// </summary>
        public List<Point3d> ProfileVertices
        {
            get { return _profileVertices; }
            set
            {
                _profileVertices = value;
                RebuildSegments();
            }
        }

        /// <summary>
        /// 剖面对象（线段列表）
        /// </summary>
        public List<SectionSegment> Segments
        {
            get { return _segments; }
        }

        /// <summary>
        /// 里程脊线：把剖面线抽成按弧长累计的折线，交点里程与里程→坐标反查共用。
        /// V3.8.0 引入；直线剖面线下退化为两顶点弦线，行为与原先一致。
        /// </summary>
        public ProfileSpine Spine
        {
            get { return _spine; }
        }

        /// <summary>
        /// 交点列表（按里程排序）
        /// </summary>
        public List<SectionPoint> Points
        {
            get { return _points; }
        }

        /// <summary>
        /// 剖面总水平长度
        /// </summary>
        public double TotalLength { get; private set; }

        /// <summary>
        /// 最低高程
        /// </summary>
        public double MinElevation
        {
            get
            {
                if (_points.Count == 0) return 0;
                double min = double.MaxValue;
                foreach (var p in _points)
                {
                    if (p.Elevation < min) min = p.Elevation;
                }
                return min;
            }
        }

        /// <summary>
        /// 最高高程
        /// </summary>
        public double MaxElevation
        {
            get
            {
                if (_points.Count == 0) return 0;
                double max = double.MinValue;
                foreach (var p in _points)
                {
                    if (p.Elevation > max) max = p.Elevation;
                }
                return max;
            }
        }

        /// <summary>
        /// 平均高程
        /// </summary>
        public double AverageElevation
        {
            get
            {
                if (_points.Count == 0) return 0;
                double sum = 0;
                foreach (var p in _points)
                {
                    sum += p.Elevation;
                }
                return sum / _points.Count;
            }
        }

        /// <summary>
        /// 剖面名称
        /// </summary>
        public string ProfileName { get; set; }

        /// <summary>采集时被冻结/关闭而跳过的图层；体检单据此告诉用户"点为什么少"。</summary>
        public List<string> SkippedLayers { get; set; }

        /// <summary>采集时的 UCS 原点 Z，体检单据此判断高程基准是否偏移。</summary>
        public double UcsOriginZ { get; set; }

        /// <summary>V369 / P2-1 · 采集时 UCS 是否非世界系（含纯旋转）；体检单只读此摘要。</summary>
        public bool UcsRotated { get; set; }

        /// <summary>
        /// 交点数量
        /// </summary>
        public int PointCount
        {
            get { return _points.Count; }
        }

        /// <summary>
        /// 线段数量
        /// </summary>
        public int SegmentCount
        {
            get { return _segments.Count; }
        }

        #endregion

        #region 构造函数

        /// <summary>
        /// 默认构造函数
        /// </summary>
        public SectionData()
        {
            _points = new List<SectionPoint>();
            _segments = new List<SectionSegment>();
            _profileVertices = new List<Point3d>();
            ProfileName = "A-A'剖面图";
            TotalLength = 0;
            SkippedLayers = new List<string>();
            UcsOriginZ = 0;
            UcsRotated = false;
        }

        /// <summary>
        /// 用剖面线顶点构造
        /// </summary>
        public SectionData(List<Point3d> vertices) : this()
        {
            ProfileVertices = vertices;
        }

        #endregion

        #region 公共方法

        /// <summary>
        /// 添加交点（自动排序）
        /// </summary>
        public void AddPoint(SectionPoint point)
        {
            _points.Add(point);
            SortPoints();
            UpdateIndices();
        }

        /// <summary>
        /// 批量添加交点
        /// </summary>
        public void AddPoints(IEnumerable<SectionPoint> points)
        {
            _points.AddRange(points);
            SortPoints();
            UpdateIndices();
        }

        /// <summary>
        /// 删除指定索引的交点
        /// </summary>
        public bool RemovePoint(int index)
        {
            if (index < 0 || index >= _points.Count)
                return false;

            _points.RemoveAt(index);
            UpdateIndices();
            return true;
        }

        /// <summary>
        /// 清空所有交点
        /// </summary>
        public void ClearPoints()
        {
            _points.Clear();
        }

        /// <summary>
        /// 按里程排序交点
        /// </summary>
        public void SortPoints()
        {
            // V3.1.1（I019）：只按里程排序时，同里程点的先后顺序由 List.Sort 的不稳定实现决定，
            // 同一张图两次运行可能得到不同连线，表现是剖面自交。这里补两级确定性键：
            // 里程 → 高程 → 实体 Handle，保证点序可复现，且不改变无重复里程数据的顺序。
            _points.Sort((a, b) =>
            {
                if (a == null || b == null) return 0;
                if (Math.Abs(a.Distance - b.Distance) > 1e-9) return a.Distance.CompareTo(b.Distance);
                if (Math.Abs(a.Elevation - b.Elevation) > 1e-9) return a.Elevation.CompareTo(b.Elevation);
                return string.CompareOrdinal(a.ContourHandle ?? "", b.ContourHandle ?? "");
            });
        }

        /// <summary>
        /// 反转剖面方向
        /// 所有交点的里程重新计算
        /// </summary>
        public void Reverse()
        {
            // 反转顶点顺序
            _profileVertices.Reverse();
            RebuildSegments();

            // 反转交点顺序，重新计算里程
            if (_points.Count > 0)
            {
                double total = TotalLength;
                _points.Reverse();
                for (int i = 0; i < _points.Count; i++)
                {
                    _points[i].Distance = total - _points[i].Distance;
                }
                SortPoints();
                UpdateIndices();
            }
        }

        /// <summary>
        /// 移除无效点（高程为0的点）
        /// </summary>
        /// <returns>移除的数量</returns>
        public int RemoveInvalidPoints()
        {
            int removed = _points.RemoveAll(p =>
                Math.Abs(p.Elevation) < Utils.Tolerance.Global);
            UpdateIndices();
            return removed;
        }

        /// <summary>
        /// 去除重复交点（距离太近的）
        /// </summary>
        /// <param name="tolerance">容差距离</param>
        /// <returns>移除的数量</returns>
        public int RemoveDuplicates(double tolerance)
        {
            if (_points.Count <= 1) return 0;

            // 该方法依赖按里程有序；Points 属性暴露的是内部列表，调用方可能未排序。
            SortPoints();

            List<SectionPoint> unique = new List<SectionPoint>();
            unique.Add(_points[0]);

            for (int i = 1; i < _points.Count; i++)
            {
                SectionPoint prev = unique[unique.Count - 1];
                SectionPoint cur = _points[i];
                bool tooClose = cur.Distance - prev.Distance <= tolerance;
                // 陡崖处两条不同高程的等高线可能落在同一里程，不能当成重复点删掉。
                bool sameElevation = Math.Abs(cur.Elevation - prev.Elevation) < Utils.Tolerance.ElevationEqual;

                if (tooClose && sameElevation)
                    continue;

                unique.Add(cur);
            }

            int removed = _points.Count - unique.Count;
            _points = unique;
            UpdateIndices();
            return removed;
        }

        /// <summary>
        /// 深拷贝当前数据
        /// </summary>
        public SectionData Clone()
        {
            SectionData clone = new SectionData();
            clone.ProfileName = this.ProfileName;
            clone.ProfileVertices = new List<Point3d>(this._profileVertices);
            clone.SkippedLayers = new List<string>(this.SkippedLayers ?? new List<string>());
            clone.UcsOriginZ = this.UcsOriginZ;
            clone.UcsRotated = this.UcsRotated;

            foreach (var p in this._points)
            {
                clone._points.Add(p.Clone());
            }

            return clone;
        }

        /// <summary>
        /// 获取指定里程处的高程（线性插值）
        /// </summary>
        public double? GetElevationAt(double mileage)
        {
            if (_points.Count < 2) return null;
            if (mileage < _points[0].Distance || mileage > _points[_points.Count - 1].Distance)
                return null;

            // 二分查找
            int left = 0, right = _points.Count - 1;
            while (left <= right)
            {
                int mid = (left + right) / 2;
                if (Math.Abs(_points[mid].Distance - mileage) < Utils.Tolerance.Global)
                    return _points[mid].Elevation;

                if (_points[mid].Distance < mileage)
                    left = mid + 1;
                else
                    right = mid - 1;
            }

            // 插值
            if (right < 0) right = 0;
            if (left >= _points.Count) left = _points.Count - 1;

            SectionPoint p1 = _points[right];
            SectionPoint p2 = _points[left];

            if (Math.Abs(p2.Distance - p1.Distance) < Utils.Tolerance.Global)
                return p1.Elevation;

            double ratio = (mileage - p1.Distance) / (p2.Distance - p1.Distance);
            return p1.Elevation + ratio * (p2.Elevation - p1.Elevation);
        }

        #endregion

        #region 私有方法

        /// <summary>
        /// 根据顶点重建线段列表
        /// </summary>
        private void RebuildSegments()
        {
            _segments.Clear();
            _spine = null;
            TotalLength = 0;

            if (_profileVertices == null || _profileVertices.Count < 2)
                return;

            // V3.8.0：构建里程脊线，里程按弧长累计（直线下降级为弦长，行为不变）。
            _spine = new ProfileSpine(new List<Point3d>(_profileVertices));

            double mileage = 0;
            for (int i = 0; i < _profileVertices.Count - 1; i++)
            {
                SectionSegment seg = new SectionSegment(
                    _profileVertices[i],
                    _profileVertices[i + 1]
                );
                // 用脊线弧长增量覆盖段长，使 StartMileage / EndMileage 与弧长里程严格一致。
                seg.Length = _spine.SegmentLength(i);
                seg.SegmentIndex = i;
                seg.StartMileage = mileage;
                _segments.Add(seg);
                mileage += seg.Length;
            }

            TotalLength = mileage; // == _spine.TotalLength
        }

        /// <summary>
        /// 更新交点序号
        /// </summary>
        private void UpdateIndices()
        {
            for (int i = 0; i < _points.Count; i++)
            {
                _points[i].Index = i + 1;
            }
        }

        #endregion
    }

    /// <summary>
    /// 交点类型枚举
    /// </summary>
    public enum PointClassType
    {
        /// <summary>
        /// 地形点（DXD）- 普通等高线交点
        /// </summary>
        Terrain = 0,

        /// <summary>
        /// 地质点（DZD）- 地质界线交点
        /// </summary>
        Geology = 1,

        /// <summary>
        /// 平峒点（PMD）- 平峒/坑道交点
        /// </summary>
        Adit = 2,

        /// <summary>
        /// 钻孔点（ZKD）- 钻孔位置
        /// </summary>
        Borehole = 4,

        /// <summary>
        /// 无效点（INO）- 忽略
        /// </summary>
        Invalid = 3
    }

    /// <summary>
    /// 平峒方向
    /// </summary>
    public enum AditDirection
    {
        Left = 0,
        Right = 1
    }

    /// <summary>
    /// 高程获取模式
    /// </summary>
    public enum ElevationMode
    {
        /// <summary>
        /// 按图层分别设置
        /// </summary>
        ByLayer = 0,

        /// <summary>
        /// 按Z值自动
        /// </summary>
        ByZValue = 1
    }

    /// <summary>
    /// 0高程处理方式
    /// </summary>
    public enum ZeroElevationMode
    {
        /// <summary>
        /// 忽略
        /// </summary>
        Ignore = 0,

        /// <summary>
        /// 全部作为地质点
        /// </summary>
        AllGeology = 1,

        /// <summary>
        /// 全部作为地形点
        /// </summary>
        AllTerrain = 2,

        /// <summary>
        /// V3.5.0：全部作为平峒点（PM）。恢复原 VBA ufmPM.frm 的 optZAllPM。
        /// 只有"没有高程值"（Z≈UCS 原点）的点才会走到这个分支，
        /// 因此 PM 标注不会再落到有高程值的等高线上。
        /// </summary>
        AllAdit = 3
    }

    /// <summary>
    /// V3.29.0 · 交点双击定位的平面图视窗（纯数据，无 AutoCAD 依赖，便于单测）。
    /// </summary>
    public sealed class PlanZoomView
    {
        public double CenterX { get; set; }
        public double CenterY { get; set; }
        public double Height { get; set; }
        public double Width { get; set; }
    }

    /// <summary>
    /// V3.52.0 · 交点编辑窗双击行时，按交点世界坐标及其局部邻域给出合适的平面图缩放窗口。
    ///
    /// 旧版（V3.29.0）视窗高 = 剖面总长 × 8% 夹在 20~400、宽高比固定 1.6，
    /// 只依赖整条剖面的全局量，与「双击的是哪个点、该点周围疏密、用户当前缩放」都无关，
    /// 表现为固定比例尺。V3.52.0 改为：
    ///   1) 取目标点前后各 NeighborCount 个相邻剖面点的平面包围盒 + 边距作为聚焦范围；
    ///   2) 由聚焦范围与当前视窗宽高比算出理想视窗高度（相对剖面总长夹逼，不再写死 20/400）；
    ///   3) 若用户当前视窗高度已落在理想高度的 ±ToleranceK 倍可接受区间内，则只平移、不 resize，
    ///      尊重用户当前缩放掌控；仅当太远（点看不清）或太近（无上下文）才调整；
    ///   4) 宽高比跟随当前视窗，不强制 1.6，避免双击一次画面比例就跳变。
    /// 纯函数，不引用 AutoCAD 类型，供单测直接实跑。
    /// </summary>
    public static class PlanPointZoom
    {
        public const int NeighborCount = 2;         // 前后各取几个相邻剖面点
        public const double MarginRatio = 0.20;     // 每边留白占包围盒比例
        public const double ToleranceK = 2.0;       // 当前缩放可接受区间半宽倍数
        public const double FocusMinRatio = 0.004;  // 邻域退化时最小聚焦跨度 = 剖面总长 × 此值
        public const double HeightMaxRatio = 0.40;  // 视窗高上限 = 剖面总长 × 此值
        public const double MinAbsHeight = 10.0;    // 绝对兜底下限（防极小/退化，保证闪烁圆可见）
        public const double DefaultAspect = 1.6;    // 无当前视窗上下文时的默认宽高比
        public const string FallbackLog = "读取当前视图缩放失败，回退默认策略：";

        public static PlanZoomView Compute(SectionData data, SectionPoint point,
            double currentHeight = 0.0, double currentAspect = 0.0)
        {
            if (data == null || point == null) return null;

            double span = Math.Abs(data.TotalLength);
            var pts = data.Points;
            if (pts != null && pts.Count >= 2)
            {
                Point3d a = pts[0].Position;
                Point3d b = pts[pts.Count - 1].Position;
                double dx = b.X - a.X;
                double dy = b.Y - a.Y;
                span = Math.Max(span, Math.Sqrt(dx * dx + dy * dy));
            }
            if (double.IsNaN(span) || double.IsInfinity(span) || span <= 0)
                span = MinAbsHeight / FocusMinRatio;

            // V3.56.0 · 没有世界坐标（或坐标非有限）的数据：剖面图按里程当 X 画，双击定位到里程处。
            // 非有限坐标必须在此拦截，否则 NaN 会通过 Math.Max(NaN, focusMin) 污染整个视窗。
            double rawX = point.Position.X;
            double rawY = point.Position.Y;
            bool xyFinite = IsFinite(rawX) && IsFinite(rawY);
            bool noWorldXY = !xyFinite ||
                             (Math.Abs(rawX) < 1e-9 && Math.Abs(rawY) < 1e-9);
            double centerX = noWorldXY ? point.Distance : rawX;
            double centerY = noWorldXY ? 0.0 : rawY;
            if (!IsFinite(centerX) || !IsFinite(centerY)) return null;

            // 1) 局部邻域包围盒（与中心同口径：老数据用里程当 X）
            double minX = centerX, maxX = centerX, minY = centerY, maxY = centerY;
            int idx = FindPointIndex(pts, point);
            if (idx >= 0 && pts != null)
            {
                int lo = Math.Max(0, idx - NeighborCount);
                int hi = Math.Min(pts.Count - 1, idx + NeighborCount);
                for (int i = lo; i <= hi; i++)
                {
                    SectionPoint q = pts[i];
                    if (q == null) continue;
                    double qx = noWorldXY ? q.Distance : q.Position.X;
                    double qy = noWorldXY ? 0.0 : q.Position.Y;
                    if (!IsFinite(qx) || !IsFinite(qy)) continue;
                    if (qx < minX) minX = qx;
                    if (qx > maxX) maxX = qx;
                    if (qy < minY) minY = qy;
                    if (qy > maxY) maxY = qy;
                }
            }

            // 2) 聚焦范围 + 边距（包围盒退化时由 focusMin 兜底）
            double focusMin = Math.Max(span * FocusMinRatio, MinAbsHeight);
            double boxW = Math.Max(maxX - minX, focusMin);
            double boxH = Math.Max(maxY - minY, focusMin);
            double margin = 1.0 + 2.0 * MarginRatio;
            double focusW = boxW * margin;
            double focusH = boxH * margin;

            // 3) 宽高比跟随当前视窗；理想视窗高度须同时容纳邻域的宽与高
            double aspect = IsPositiveFinite(currentAspect) ? currentAspect : DefaultAspect;
            double idealH = Math.Max(focusH, focusW / aspect);

            // 4) 相对剖面总长夹逼（不再写死 20/400，让尺度随图自适应）
            double minH = focusMin;
            double maxH = Math.Max(span * HeightMaxRatio, minH);
            idealH = Math.Min(maxH, Math.Max(minH, idealH));

            // 5) 尊重当前缩放：已落在可接受区间内则只平移、不改缩放
            double height = idealH;
            if (IsPositiveFinite(currentHeight) &&
                currentHeight >= idealH / ToleranceK &&
                currentHeight <= idealH * ToleranceK)
            {
                height = Math.Min(maxH, Math.Max(minH, currentHeight));
            }

            double width = height * aspect;
            if (!IsPositiveFinite(height) || !IsPositiveFinite(width)) return null;

            return new PlanZoomView
            {
                CenterX = centerX,
                CenterY = centerY,
                Height = height,
                Width = width
            };
        }

        private static bool IsFinite(double v)
        {
            return !double.IsNaN(v) && !double.IsInfinity(v);
        }

        private static bool IsPositiveFinite(double v)
        {
            return v > 0 && !double.IsNaN(v) && !double.IsInfinity(v);
        }

        private static int FindPointIndex(List<SectionPoint> pts, SectionPoint point)
        {
            if (pts == null || point == null) return -1;
            for (int i = 0; i < pts.Count; i++)
            {
                if (ReferenceEquals(pts[i], point)) return i;
            }
            // 绑定源非原对象引用时，按里程 + 序号回退匹配
            for (int i = 0; i < pts.Count; i++)
            {
                SectionPoint q = pts[i];
                if (q != null && Math.Abs(q.Distance - point.Distance) < 1e-6 &&
                    q.Index == point.Index) return i;
            }
            return -1;
        }
    }

    /// <summary>
    /// V3.51.0 · AutoCAD ViewTableRecord.CenterPoint（DCS 坐标）与 WCS 视图中心的换算。
    ///
    /// 背景：CenterPoint 是相对视图目标点 Target（WCS）的偏移，即 DCS = WCS - Target，
    /// 因此 AutoCAD 真实视图中心（VIEWCTR）= CenterPoint + Target。
    /// 绝大多数新建 DWG 的 Target=(0,0,0)，此时 DCS 与 WCS 重合，直接把 WCS 写进
    /// CenterPoint 恰好正确；但凡经平移/缩放/从别图拷贝来的地形图，Target 常为非零
    /// （实测某 CASS 地形图 Target 达数十万 / 数百万量级），若仍把 WCS 交点坐标直接写进
    /// CenterPoint，实际视图中心就变成 WCS + Target，整体偏移一个 Target 量级，
    /// 双击定位、自动落点全部跑偏——而 Target=0 的图恰好正常，掩盖了这个缺陷。
    ///
    /// 口径（平面视图、UCS=WCS、VIEWDIR=0,0,1 时精确成立；本项目全部为 WCS 平面采集）：
    ///   CenterPoint(DCS) = WCS - Target
    ///   WCS = CenterPoint(DCS) + Target
    /// 不引用 AutoCAD 类型，供单测直接实跑。
    /// </summary>
    public static class PlanViewDcs
    {
        public static void FromWcs(double wcsX, double wcsY, double targetX, double targetY,
            out double dcsX, out double dcsY)
        {
            dcsX = wcsX - targetX;
            dcsY = wcsY - targetY;
        }

        public static void ToWcs(double dcsX, double dcsY, double targetX, double targetY,
            out double wcsX, out double wcsY)
        {
            wcsX = dcsX + targetX;
            wcsY = dcsY + targetY;
        }
    }

    /// <summary>
    /// V3.30.0 · 交点编辑窗双击定位时的临时闪烁圆参数（纯数据，便于单测）。
    /// 半径按当前平面图视窗高度取比例，短剖面也不会小到看不见。
    /// 内红外黄双圈沿用「修改数据」窗的既有视觉口径。
    /// </summary>
    public static class PlanPointFlash
    {
        public const int InnerColorIndex = 1;   // 红
        public const int OuterColorIndex = 2;   // 黄
        public const double InnerRatio = 0.015;
        public const double OuterRatio = 0.030;
        public const double MinInnerRadius = 0.8;
        public const int BlinkTicks = 6;        // 3 次亮灭循环
        public const int IntervalMs = 180;      // 每次 180ms，总时长约 1.08s

        public static double InnerRadius(double viewHeight)
        {
            double h = double.IsNaN(viewHeight) || double.IsInfinity(viewHeight) || viewHeight <= 0
                ? 20.0 : viewHeight;
            return Math.Max(MinInnerRadius, h * InnerRatio);
        }

        public static double OuterRadius(double viewHeight)
        {
            return InnerRadius(viewHeight) * (OuterRatio / InnerRatio);
        }
    }

    /// <summary>
    /// V3.30.0 · 交点编辑窗「不显示0高程值」过滤口径。
    /// 按高程数值判定（不是 HasElevationValue 语义），因为 DXD 来源的 0 值点
    /// 在表里也显示 0.00，用户要求的是把这类行一起隐藏；默认不隐藏。
    /// </summary>
    public static class ZeroElevationRowFilter
    {
        public const double Epsilon = 1e-9;

        public static bool IsZeroElevation(double elevation)
        {
            return Math.Abs(elevation) < Epsilon;
        }

        public static int HiddenCount(IEnumerable<SectionPoint> points)
        {
            int n = 0;
            if (points == null) return 0;
            foreach (SectionPoint p in points)
                if (p != null && IsZeroElevation(p.Elevation)) n++;
            return n;
        }
    }
}
