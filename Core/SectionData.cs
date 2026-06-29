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
                IsKeyPoint = this.IsKeyPoint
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
            _points.Sort((a, b) => a.Distance.CompareTo(b.Distance));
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

            List<SectionPoint> unique = new List<SectionPoint>();
            unique.Add(_points[0]);

            for (int i = 1; i < _points.Count; i++)
            {
                if (_points[i].Distance - unique[unique.Count - 1].Distance > tolerance)
                {
                    unique.Add(_points[i]);
                }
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
            TotalLength = 0;

            if (_profileVertices == null || _profileVertices.Count < 2)
                return;

            double mileage = 0;
            for (int i = 0; i < _profileVertices.Count - 1; i++)
            {
                SectionSegment seg = new SectionSegment(
                    _profileVertices[i],
                    _profileVertices[i + 1]
                );
                seg.SegmentIndex = i;
                seg.StartMileage = mileage;
                _segments.Add(seg);
                mileage += seg.Length;
            }

            TotalLength = mileage;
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
}
