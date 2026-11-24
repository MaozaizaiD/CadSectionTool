using System;
using System.Collections.Generic;
using System.Reflection;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using CadSectionTool.Models;

namespace CadSectionTool.Core
{
    /// <summary>
    /// 剖面图生成器
    /// 负责将剖面数据转换为CAD图形实体
    /// 包括：地形剖面线、坐标轴、刻度、标注、标题、比例尺等
    /// </summary>
    public class ProfileGenerator
    {
        #region 字段

        private readonly Database _db;
        private SectionData _data;
        private ProfileStyleSettings _settings;
        private Point3d _insertionPoint;

        // 计算后的尺寸
        private double _profileWidth;
        private double _profileHeight;
        private double _totalWidth;
        private double _totalHeight;

        #endregion

        #region 属性

        /// <summary>
        /// 插入点（剖面图的左下角点）
        /// </summary>
        public Point3d InsertionPoint
        {
            get { return _insertionPoint; }
            set { _insertionPoint = value; }
        }

        /// <summary>
        /// 样式设置
        /// </summary>
        public ProfileStyleSettings Settings
        {
            get { return _settings; }
            set { _settings = value; }
        }

        /// <summary>
        /// 剖面数据
        /// </summary>
        public SectionData Data
        {
            get { return _data; }
            set { _data = value; }
        }

        /// <summary>
        /// 剖面图总宽度（图面单位）
        /// </summary>
        public double TotalWidth
        {
            get { return _totalWidth; }
        }

        /// <summary>
        /// 剖面图总高度（图面单位）
        /// </summary>
        public double TotalHeight
        {
            get { return _totalHeight; }
        }

        #endregion

        #region 构造函数

        /// <summary>
        /// 构造函数
        /// </summary>
        public ProfileGenerator(Database db)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
            _settings = new ProfileStyleSettings();
            _insertionPoint = Point3d.Origin;
        }

        /// <summary>
        /// 构造函数（带参数）
        /// </summary>
        public ProfileGenerator(Database db, SectionData data, ProfileStyleSettings settings, Point3d insertionPoint)
            : this(db)
        {
            _data = data;
            _settings = settings;
            _insertionPoint = insertionPoint;
        }

        #endregion

        #region 公共方法

        /// <summary>
        /// 生成整个剖面图
        /// 所有操作在外部事务中执行
        /// </summary>
        /// <param name="tr">事务对象</param>
        /// <returns>生成的实体数量</returns>
        public int Generate(Transaction tr)
        {
            if (_data == null || _data.PointCount < 2)
                throw new InvalidOperationException("剖面数据不足，无法生成剖面图。");

            if (tr == null)
                throw new ArgumentNullException(nameof(tr));

            int entityCount = 0;

            try
            {
                // 步骤0：确保所有需要的图层存在
                EnsureLayersExist(tr);

                // 步骤1：计算剖面图尺寸
                CalculateDimensions();

                // 步骤2：绘制网格线（可选，在最底层）
                if (_settings.ShowGridLines)
                {
                    entityCount += DrawGridLines(tr);
                }

                // 步骤3：绘制坐标轴
                entityCount += DrawAxes(tr);

                // 步骤4：绘制地形剖面线
                entityCount += DrawProfileLine(tr);

                // 步骤4.1：绘制剖面线下填充（在剖面线之后、坐标轴之前）
                if (_settings.ShowFill)
                {
                    entityCount += DrawProfileFill(tr);
                }

                // 步骤5：绘制刻度和标注
                entityCount += DrawTickMarks(tr);
                entityCount += DrawTickLabels(tr);

                // 步骤6：绘制标题
                entityCount += DrawTitle(tr);

                // 步骤7：绘制关键点编号
                if (_settings.ShowKeyPointNumbers)
                {
                    entityCount += DrawKeyPointLabels(tr);
                }

                // 步骤8：绘制高程标注（在剖面线上方标注关键高程）
                if (_settings.ShowKeyPointNumbers)
                {
                    entityCount += DrawElevationAnnotations(tr);
                }

                // 步骤9：绘制里程标注（在剖面图上方）
                entityCount += DrawDistanceAnnotations(tr);

                // 步骤10：绘制比例尺（比例框）
                if (_settings.ShowScaleBar)
                {
                    entityCount += DrawScaleBar(tr);
                }

                // 步骤11：绘制方向标注
                if (_settings.ShowDirection)
                {
                    entityCount += DrawDirectionLabel(tr);
                }

                Utils.Logger.Info($"剖面图生成完成，共创建 {entityCount} 个实体。");
            }
            catch (Exception ex)
            {
                Utils.Logger.Error($"剖面图生成失败：{ex.Message}", ex);
                throw;
            }

            return entityCount;
        }

        /// <summary>
        /// 计算剖面图的实际尺寸（图面单位）
        /// </summary>
        public void CalculateDimensions()
        {
            if (_data == null || _data.PointCount < 2)
                return;

            // 横向比例因子 = 平面图比例尺 / 剖面横向比例尺
            double hScaleFactor = (double)_settings.MapScale / _settings.HorizontalScale;
            double vScaleFactor = (double)_settings.MapScale / _settings.VerticalScale;

            // 剖面区域尺寸
            _profileWidth = _data.TotalLength * hScaleFactor;
            _profileHeight = (_data.MaxElevation - _data.MinElevation) * vScaleFactor;

            // 总尺寸（加上边距）
            _totalWidth = _settings.LeftMargin + _profileWidth + _settings.RightMargin;
            _totalHeight = _settings.BottomMargin + _profileHeight + _settings.TopMargin;
        }

        #endregion

        #region 坐标转换

        /// <summary>
        /// 剖面坐标（里程, 高程）转世界坐标（CAD图面坐标）
        /// </summary>
        /// <param name="distance">里程（实际距离）</param>
        /// <param name="elevation">高程</param>
        /// <returns>CAD世界坐标系中的点</returns>
        private Point3d ProfileToWorld(double distance, double elevation)
        {
            double hScaleFactor = (double)_settings.MapScale / _settings.HorizontalScale;
            double vScaleFactor = (double)_settings.MapScale / _settings.VerticalScale;

            double x = _insertionPoint.X + _settings.LeftMargin + distance * hScaleFactor;
            double y = _insertionPoint.Y + _settings.BottomMargin + (elevation - _data.MinElevation) * vScaleFactor;

            return new Point3d(x, y, 0);
        }

        /// <summary>
        /// 获取X轴上某里程的世界坐标
        /// </summary>
        private Point3d GetXAxisPoint(double distance)
        {
            return ProfileToWorld(distance, _data.MinElevation);
        }

        /// <summary>
        /// 获取Y轴上某高程的世界坐标
        /// </summary>
        private Point3d GetYAxisPoint(double elevation)
        {
            return ProfileToWorld(0, elevation);
        }

        #endregion

        #region 绘制方法

        /// <summary>
        /// 绘制地形剖面线
        /// </summary>
        private int DrawProfileLine(Transaction tr)
        {
            int count = 0;

            // 创建多段线
            Polyline pline = new Polyline();
            pline.SetDatabaseDefaults();
            pline.ColorIndex = _settings.ProfileLineColor;
            pline.ConstantWidth = _settings.ProfileLineWidth;

            // 尝试设置线型（若配置不存在则使用默认Continuous或忽略）
            try
            {
                ObjectId liId = GetOrDefaultLinetypeId(tr, _settings.ProfileLineLinetype);
                if (liId != ObjectId.Null)
                {
                    pline.LinetypeId = liId;
                }
            }
            catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug("已忽略非关键异常：" + ignoredEx.Message); }

            for (int i = 0; i < _data.Points.Count; i++)
            {
                SectionPoint pt = _data.Points[i];
                Point3d worldPt = ProfileToWorld(pt.Distance, pt.Elevation);
                pline.AddVertexAt(i, new Point2d(worldPt.X, worldPt.Y), 0, 0, 0);
            }

            AddEntity(tr, pline, _settings.ProfileLineLayer);
            count++;

            return count;
        }

        /// <summary>
        /// 绘制剖面线下填充（将地形线与X轴之间的区域填充）
        /// </summary>
        private int DrawProfileFill(Transaction tr)
        {
            int count = 0;

            if (_data.PointCount < 2)
                return count;

            try
            {
                Polyline fillPoly = new Polyline();
                fillPoly.SetDatabaseDefaults();
                fillPoly.Closed = true;

                for (int i = 0; i < _data.Points.Count; i++)
                {
                    SectionPoint pt = _data.Points[i];
                    Point3d worldPt = ProfileToWorld(pt.Distance, pt.Elevation);
                    fillPoly.AddVertexAt(i, new Point2d(worldPt.X, worldPt.Y), 0, 0, 0);
                }

                int idx = _data.Points.Count;
                for (int i = _data.Points.Count - 1; i >= 0; i--)
                {
                    SectionPoint pt = _data.Points[i];
                    Point3d worldPt = GetXAxisPoint(pt.Distance);
                    fillPoly.AddVertexAt(idx++, new Point2d(worldPt.X, worldPt.Y), 0, 0, 0);
                }

                fillPoly.ColorIndex = _settings.ProfileLineColor;
                fillPoly.Layer = _settings.ProfileLineLayer;

                AddEntity(tr, fillPoly, _settings.ProfileLineLayer);
                count++;

                using (Hatch hatch = new Hatch())
                {
                    hatch.SetDatabaseDefaults();
                    hatch.SetHatchPattern(HatchPatternType.PreDefined, "SOLID");
                    hatch.ColorIndex = _settings.ProfileLineColor;
                    hatch.Layer = _settings.ProfileLineLayer;

                    ObjectIdCollection ids = new ObjectIdCollection();
                    ids.Add(fillPoly.ObjectId);
                    hatch.AppendLoop(HatchLoopTypes.Default, ids);
                    hatch.EvaluateHatch(true);

                    AddEntity(tr, hatch, _settings.ProfileLineLayer);
                    count++;
                }
            }
            catch (Exception ex)
            {
                Utils.Logger.Warning($"绘制剖面填充时出现警告：{ex.Message}");
            }

            return count;
        }

        /// <summary>
        /// 绘制坐标轴（X轴和Y轴）
        /// </summary>
        private int DrawAxes(Transaction tr)
        {
            int count = 0;

            Point3d origin = GetXAxisPoint(0);
            Point3d xEnd = GetXAxisPoint(_data.TotalLength);
            Point3d yEnd = ProfileToWorld(0, _data.MaxElevation + (_data.MaxElevation - _data.MinElevation) * 0.05);

            // X轴
            Line xAxis = new Line(origin, xEnd);
            xAxis.SetDatabaseDefaults();
            xAxis.ColorIndex = _settings.AxisColor;
            AddEntity(tr, xAxis, _settings.AxisLayer);
            count++;

            // Y轴
            Line yAxis = new Line(origin, yEnd);
            yAxis.SetDatabaseDefaults();
            yAxis.ColorIndex = _settings.AxisColor;
            AddEntity(tr, yAxis, _settings.AxisLayer);
            count++;

            // X轴箭头（可选，简单画两条短线）
            double arrowSize = _settings.AnnotationHeight * 0.6;
            Line arrow1 = new Line(
                new Point3d(xEnd.X, xEnd.Y, 0),
                new Point3d(xEnd.X - arrowSize, xEnd.Y + arrowSize * 0.4, 0));
            Line arrow2 = new Line(
                new Point3d(xEnd.X, xEnd.Y, 0),
                new Point3d(xEnd.X - arrowSize, xEnd.Y - arrowSize * 0.4, 0));
            arrow1.ColorIndex = _settings.AxisColor;
            arrow2.ColorIndex = _settings.AxisColor;
            AddEntity(tr, arrow1, _settings.AxisLayer);
            AddEntity(tr, arrow2, _settings.AxisLayer);
            count += 2;

            // Y轴箭头
            Line arrow3 = new Line(
                new Point3d(yEnd.X, yEnd.Y, 0),
                new Point3d(yEnd.X - arrowSize * 0.4, yEnd.Y - arrowSize, 0));
            Line arrow4 = new Line(
                new Point3d(yEnd.X, yEnd.Y, 0),
                new Point3d(yEnd.X + arrowSize * 0.4, yEnd.Y - arrowSize, 0));
            arrow3.ColorIndex = _settings.AxisColor;
            arrow4.ColorIndex = _settings.AxisColor;
            AddEntity(tr, arrow3, _settings.AxisLayer);
            AddEntity(tr, arrow4, _settings.AxisLayer);
            count += 2;

            return count;
        }

        /// <summary>
        /// 绘制网格线
        /// </summary>
        private int DrawGridLines(Transaction tr)
        {
            int count = 0;

            // 获取X和Y的刻度间隔
            double xStep = CalculateNiceStep(_data.TotalLength, 10);
            double yStep = CalculateNiceStep(_data.MaxElevation - _data.MinElevation, 10);

            Point3d origin = GetXAxisPoint(0);
            Point3d xEnd = GetXAxisPoint(_data.TotalLength);

            // 获取虚线线型（如果不存在则使用默认线型）
            ObjectId dashedLinetypeId = GetLinetypeId(tr, "DASHED");

            // 纵向网格线（X方向刻度）
            double xVal = 0;
            while (xVal <= _data.TotalLength + xStep * 0.01)
            {
                Point3d pt1 = ProfileToWorld(xVal, _data.MinElevation);
                Point3d pt2 = ProfileToWorld(xVal, _data.MaxElevation);
                Line gridLine = new Line(pt1, pt2);
                gridLine.ColorIndex = _settings.GridColor;
                // 安全设置线型，避免线型不存在时 eKeyNotFound 错误
                if (dashedLinetypeId != ObjectId.Null)
                {
                    gridLine.LinetypeId = dashedLinetypeId;
                }
                AddEntity(tr, gridLine, _settings.GridLayer);
                count++;
                xVal += xStep;
            }

            // 横向网格线（Y方向刻度）
            double yVal = Math.Floor(_data.MinElevation / yStep) * yStep;
            double yMax = _data.MaxElevation + yStep;
            while (yVal <= yMax)
            {
                Point3d pt1 = ProfileToWorld(0, yVal);
                Point3d pt2 = ProfileToWorld(_data.TotalLength, yVal);
                Line gridLine = new Line(pt1, pt2);
                gridLine.ColorIndex = _settings.GridColor;
                // 安全设置线型，避免线型不存在时 eKeyNotFound 错误
                if (dashedLinetypeId != ObjectId.Null)
                {
                    gridLine.LinetypeId = dashedLinetypeId;
                }
                AddEntity(tr, gridLine, _settings.GridLayer);
                count++;
                yVal += yStep;
            }

            return count;
        }

        /// <summary>
        /// 绘制刻度线
        /// </summary>
        private int DrawTickMarks(Transaction tr)
        {
            int count = 0;
            double tickLength = _settings.AnnotationHeight * 0.3;

            // X轴刻度
            double xStep = CalculateNiceStep(_data.TotalLength, 10);
            double xVal = 0;
            while (xVal <= _data.TotalLength + xStep * 0.01)
            {
                Point3d pt = GetXAxisPoint(xVal);
                Line tick = new Line(
                    new Point3d(pt.X, pt.Y, 0),
                    new Point3d(pt.X, pt.Y - tickLength, 0));
                tick.ColorIndex = _settings.AxisColor;
                AddEntity(tr, tick, _settings.AxisLayer);
                count++;
                xVal += xStep;
            }

            // Y轴刻度
            double yStep = CalculateNiceStep(_data.MaxElevation - _data.MinElevation, 10);
            double yVal = Math.Floor(_data.MinElevation / yStep) * yStep;
            double yMax = _data.MaxElevation + yStep * 0.5;
            while (yVal <= yMax)
            {
                Point3d pt = GetYAxisPoint(yVal);
                Line tick = new Line(
                    new Point3d(pt.X, pt.Y, 0),
                    new Point3d(pt.X - tickLength, pt.Y, 0));
                tick.ColorIndex = _settings.AxisColor;
                AddEntity(tr, tick, _settings.AxisLayer);
                count++;
                yVal += yStep;
            }

            return count;
        }

        /// <summary>
        /// 绘制刻度文字
        /// </summary>
        private int DrawTickLabels(Transaction tr)
        {
            int count = 0;
            double textHeight = _settings.TickLabelHeight;

            // X轴刻度文字
            double xStep = CalculateNiceStep(_data.TotalLength, 10);
            double xVal = 0;
            while (xVal <= _data.TotalLength + xStep * 0.01)
            {
                Point3d pt = GetXAxisPoint(xVal);
                string label = xVal.ToString($"F{_settings.DistancePrecision}");

                DBText text = CreateText(tr, label,
                    new Point3d(pt.X, pt.Y - textHeight * 1.5, 0),
                    textHeight,
                    TextHorizontalMode.TextCenter,
                    TextVerticalMode.TextBottom);
                text.ColorIndex = _settings.TextColor;
                AddEntity(tr, text, _settings.TextLayer);
                count++;
                xVal += xStep;
            }

            // X轴标题（距离）
            Point3d xTitlePt = GetXAxisPoint(_data.TotalLength / 2);
            DBText xTitle = CreateText(tr, "距离 (m)",
                new Point3d(xTitlePt.X, xTitlePt.Y - textHeight * 3.0, 0),
                _settings.AnnotationHeight,
                TextHorizontalMode.TextCenter,
                TextVerticalMode.TextBottom);
            xTitle.ColorIndex = _settings.TextColor;
            AddEntity(tr, xTitle, _settings.TextLayer);
            count++;

            // Y轴刻度文字
            double yStep = CalculateNiceStep(_data.MaxElevation - _data.MinElevation, 10);
            double yVal = Math.Floor(_data.MinElevation / yStep) * yStep;
            double yMax = _data.MaxElevation + yStep * 0.5;
            while (yVal <= yMax)
            {
                Point3d pt = GetYAxisPoint(yVal);
                string label = yVal.ToString($"F{_settings.ElevationPrecision}");

                DBText yText = CreateText(tr, label,
                    new Point3d(pt.X - textHeight * 0.5, pt.Y - textHeight * 0.35, 0),
                    textHeight,
                    TextHorizontalMode.TextRight,
                    TextVerticalMode.TextVerticalMid);
                yText.ColorIndex = _settings.TextColor;
                AddEntity(tr, yText, _settings.TextLayer);
                count++;
                yVal += yStep;
            }

            // Y轴标题（高程）
            Point3d yTitlePt = ProfileToWorld(0, _data.MinElevation + (_data.MaxElevation - _data.MinElevation) / 2);
            DBText yTitle = CreateText(tr, "高程 (m)",
                new Point3d(yTitlePt.X - _settings.LeftMargin * 0.6, yTitlePt.Y, 0),
                _settings.AnnotationHeight,
                TextHorizontalMode.TextCenter,
                TextVerticalMode.TextVerticalMid);
            yTitle.Rotation = Math.PI / 2; // 旋转90度
            yTitle.ColorIndex = _settings.TextColor;
            AddEntity(tr, yTitle, _settings.TextLayer);
            count++;

            return count;
        }

        /// <summary>
        /// 绘制标题
        /// </summary>
        private int DrawTitle(Transaction tr)
        {
            int count = 0;

            // 标题位置：图幅上方居中
            double titleX = _insertionPoint.X + _totalWidth / 2;
            double titleY = _insertionPoint.Y + _totalHeight - _settings.TopMargin * 0.4;

            string titleText = string.IsNullOrEmpty(_data.ProfileName)
                ? _settings.DefaultTitle
                : _data.ProfileName;

            DBText title = CreateText(tr, titleText,
                new Point3d(titleX, titleY, 0),
                _settings.TitleHeight,
                TextHorizontalMode.TextCenter,
                TextVerticalMode.TextBottom);
            title.ColorIndex = _settings.TextColor;
            AddEntity(tr, title, _settings.TitleLayer);
            count++;

            return count;
        }

        /// <summary>
        /// 绘制关键点编号
        /// </summary>
        private int DrawKeyPointLabels(Transaction tr)
        {
            int count = 0;
            double textHeight = _settings.TickLabelHeight;

            for (int i = 0; i < _data.Points.Count; i++)
            {
                SectionPoint pt = _data.Points[i];

                // 只标注关键点或每隔一定数量标注一个
                if (!pt.IsKeyPoint && i % Math.Max(1, _data.PointCount / 20) != 0)
                    continue;

                Point3d worldPt = ProfileToWorld(pt.Distance, pt.Elevation);

                // 编号文字（在点上方）
                string label = (i + 1).ToString();
                DBText numText = CreateText(tr, label,
                    new Point3d(worldPt.X, worldPt.Y + textHeight, 0),
                    textHeight,
                    TextHorizontalMode.TextCenter,
                    TextVerticalMode.TextBottom);
                numText.ColorIndex = _settings.TextColor;
                AddEntity(tr, numText, _settings.TextLayer);
                count++;

                // 画一个小圆点标记位置
                Circle marker = new Circle(worldPt, Vector3d.ZAxis, textHeight * 0.2);
                marker.ColorIndex = _settings.ProfileLineColor;
                AddEntity(tr, marker, _settings.ProfileLineLayer);
                count++;
            }

            return count;
        }

        /// <summary>
        /// 绘制高程标注（在剖面线上方标注关键高程）
        /// </summary>
        private int DrawElevationAnnotations(Transaction tr)
        {
            int count = 0;
            double textHeight = _settings.TickLabelHeight * 0.8;
            double offset = textHeight * 2;

            for (int i = 0; i < _data.Points.Count; i++)
            {
                SectionPoint pt = _data.Points[i];

                if (!pt.IsKeyPoint && i % Math.Max(1, _data.PointCount / 15) != 0)
                    continue;

                Point3d worldPt = ProfileToWorld(pt.Distance, pt.Elevation);

                string label = pt.Elevation.ToString($"F{_settings.ElevationPrecision}");
                DBText elevText = CreateText(tr, label,
                    new Point3d(worldPt.X, worldPt.Y + offset, 0),
                    textHeight,
                    TextHorizontalMode.TextCenter,
                    TextVerticalMode.TextBottom);
                elevText.ColorIndex = _settings.TextColor;
                AddEntity(tr, elevText, _settings.TextLayer);
                count++;
            }

            return count;
        }

        /// <summary>
        /// 绘制里程标注（在剖面图上方）
        /// </summary>
        private int DrawDistanceAnnotations(Transaction tr)
        {
            int count = 0;
            double textHeight = _settings.TickLabelHeight * 0.8;
            double topOffset = (_data.MaxElevation - _data.MinElevation) * 
                ((double)_settings.MapScale / _settings.VerticalScale) * 0.05 + textHeight * 0.5;

            double xStep = CalculateNiceStep(_data.TotalLength, 8);
            double xVal = 0;
            while (xVal <= _data.TotalLength + xStep * 0.01)
            {
                Point3d pt = ProfileToWorld(xVal, _data.MaxElevation);
                string label = $"DK{xVal.ToString($"F{_settings.DistancePrecision}")}";

                DBText distText = CreateText(tr, label,
                    new Point3d(pt.X, pt.Y + topOffset, 0),
                    textHeight,
                    TextHorizontalMode.TextCenter,
                    TextVerticalMode.TextBottom);
                distText.ColorIndex = _settings.TextColor;
                AddEntity(tr, distText, _settings.TextLayer);
                count++;

                Line tick = new Line(
                    new Point3d(pt.X, pt.Y, 0),
                    new Point3d(pt.X, pt.Y + topOffset * 0.5, 0));
                tick.ColorIndex = _settings.AxisColor;
                AddEntity(tr, tick, _settings.AxisLayer);
                count++;

                xVal += xStep;
            }

            return count;
        }

        /// <summary>
        /// 绘制比例尺（比例框）
        /// </summary>
        private int DrawScaleBar(Transaction tr)
        {
            int count = 0;

            double barY = _insertionPoint.Y + _settings.BottomMargin * 0.3;
            double barX = _insertionPoint.X + _totalWidth - _settings.RightMargin - 180;
            double barWidth = 150;
            double barHeight = _settings.AnnotationHeight * 2.5;

            // 绘制比例框边框
            Point3d tl = new Point3d(barX - barWidth, barY + barHeight, 0);
            Point3d trPt = new Point3d(barX, barY + barHeight, 0);
            Point3d bl = new Point3d(barX - barWidth, barY, 0);
            Point3d br = new Point3d(barX, barY, 0);

            Line lineTop = new Line(tl, trPt);
            Line lineBottom = new Line(bl, br);
            Line lineLeft = new Line(tl, bl);
            Line lineRight = new Line(trPt, br);
            lineTop.ColorIndex = _settings.AxisColor;
            lineBottom.ColorIndex = _settings.AxisColor;
            lineLeft.ColorIndex = _settings.AxisColor;
            lineRight.ColorIndex = _settings.AxisColor;
            AddEntity(tr, lineTop, _settings.AxisLayer);
            AddEntity(tr, lineBottom, _settings.AxisLayer);
            AddEntity(tr, lineLeft, _settings.AxisLayer);
            AddEntity(tr, lineRight, _settings.AxisLayer);
            count += 4;

            // 绘制水平比例尺条
            double hBarY = barY + barHeight * 0.6;
            double hBarHeight = barHeight * 0.15;
            Polyline hBar = new Polyline();
            hBar.AddVertexAt(0, new Point2d(barX - barWidth, hBarY), 0, 0, 0);
            hBar.AddVertexAt(1, new Point2d(barX, hBarY), 0, 0, 0);
            hBar.AddVertexAt(2, new Point2d(barX, hBarY + hBarHeight), 0, 0, 0);
            hBar.AddVertexAt(3, new Point2d(barX - barWidth, hBarY + hBarHeight), 0, 0, 0);
            hBar.Closed = true;
            hBar.ColorIndex = 2; // 红色
            AddEntity(tr, hBar, _settings.AxisLayer);
            count++;

            // 绘制垂直比例尺条
            double vBarX = barX - barWidth * 0.15;
            double vBarWidth = barHeight * 0.15;
            Polyline vBar = new Polyline();
            vBar.AddVertexAt(0, new Point2d(vBarX, barY), 0, 0, 0);
            vBar.AddVertexAt(1, new Point2d(vBarX + vBarWidth, barY), 0, 0, 0);
            vBar.AddVertexAt(2, new Point2d(vBarX + vBarWidth, barY + barHeight * 0.4), 0, 0, 0);
            vBar.AddVertexAt(3, new Point2d(vBarX, barY + barHeight * 0.4), 0, 0, 0);
            vBar.Closed = true;
            vBar.ColorIndex = 5; // 蓝色
            AddEntity(tr, vBar, _settings.AxisLayer);
            count++;

            // 比例尺文字
            double textHeight = _settings.AnnotationHeight * 0.7;
            string hScaleText = $"水平 1:{_settings.HorizontalScale}";
            string vScaleText = $"垂直 1:{_settings.VerticalScale}";

            DBText hText = CreateText(tr, hScaleText,
                new Point3d(barX - barWidth / 2, hBarY - textHeight, 0),
                textHeight,
                TextHorizontalMode.TextCenter,
                TextVerticalMode.TextTop);
            hText.ColorIndex = _settings.TextColor;
            AddEntity(tr, hText, _settings.TextLayer);
            count++;

            DBText vText = CreateText(tr, vScaleText,
                new Point3d(barX - barWidth * 0.05, barY + barHeight * 0.2, 0),
                textHeight,
                TextHorizontalMode.TextLeft,
                TextVerticalMode.TextVerticalMid);
            vText.Rotation = Math.PI / 2;
            vText.ColorIndex = _settings.TextColor;
            AddEntity(tr, vText, _settings.TextLayer);
            count++;

            return count;
        }

        /// <summary>
        /// 绘制方向标注
        /// </summary>
        private int DrawDirectionLabel(Transaction tr)
        {
            int count = 0;

            if (_data.SegmentCount > 0)
            {
                string direction = Utils.GeometryHelper.GetDirectionDescription(
                    _data.Segments[0].StartPoint,
                    _data.Segments[_data.SegmentCount - 1].EndPoint);

                double dirY = _insertionPoint.Y + _totalHeight - _settings.TopMargin * 0.6;
                double dirX = _insertionPoint.X + _settings.LeftMargin;

                DBText dirText = CreateText(tr, $"剖面方向：{direction}",
                    new Point3d(dirX, dirY, 0),
                    _settings.AnnotationHeight,
                    TextHorizontalMode.TextLeft,
                    TextVerticalMode.TextBottom);
                dirText.ColorIndex = _settings.TextColor;
                AddEntity(tr, dirText, _settings.TextLayer);
                count++;
            }

            return count;
        }

        #endregion

        #region 辅助方法

        /// <summary>
        /// 计算"好看"的刻度步长
        /// 选择1, 2, 2.5, 5, 10, 20, 25, 50, 100... 这样的数字
        /// </summary>
        private double CalculateNiceStep(double range, int targetTicks)
        {
            if (range <= 0 || targetTicks <= 0) return 1;

            double rawStep = range / targetTicks;
            double magnitude = Math.Pow(10, Math.Floor(Math.Log10(rawStep)));
            double normalized = rawStep / magnitude;

            double niceNormalized;
            if (normalized < 1.5)
                niceNormalized = 1;
            else if (normalized < 3)
                niceNormalized = 2;
            else if (normalized < 7)
                niceNormalized = 5;
            else
                niceNormalized = 10;

            return niceNormalized * magnitude;
        }

        /// <summary>
        /// 创建文字对象
        /// </summary>
        private DBText CreateText(Transaction tr, string content, Point3d position, double height,
            TextHorizontalMode horzMode, TextVerticalMode vertMode)
        {
            DBText text = new DBText();
            text.SetDatabaseDefaults();
            text.TextString = content;
            text.Position = position;
            text.Height = height;
            text.HorizontalMode = horzMode;
            text.VerticalMode = vertMode;

            // 设置对齐点
            text.AlignmentPoint = position;

            // 尝试使用指定文字样式，如不存在则使用默认样式
            try
            {
                if (!string.IsNullOrEmpty(_settings.TextStyleName) && tr != null)
                {
                    TextStyleTable tst = tr.GetObject(_db.TextStyleTableId, OpenMode.ForRead) as TextStyleTable;
                    if (tst != null && tst.Has(_settings.TextStyleName))
                    {
                        text.TextStyleId = tst[_settings.TextStyleName];
                    }
                    else if (tst != null && tst.Has("Standard"))
                    {
                        text.TextStyleId = tst["Standard"];
                    }
                }
            }
            catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug("已忽略非关键异常：" + ignoredEx.Message); }

            return text;
        }

        /// <summary>
        /// 获取指定文字样式的ObjectId，若不存在则返回Standard样式或Null
        /// </summary>
        private ObjectId GetOrDefaultTextStyleId(Transaction tr, string styleName)
        {
            try
            {
                TextStyleTable tst = tr.GetObject(_db.TextStyleTableId, OpenMode.ForRead) as TextStyleTable;
                if (tst != null)
                {
                    if (!string.IsNullOrEmpty(styleName) && tst.Has(styleName)) return tst[styleName];
                    if (tst.Has("Standard")) return tst["Standard"];
                }
            }
            catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug("已忽略非关键异常：" + ignoredEx.Message); }
            return ObjectId.Null;
        }

        /// <summary>
        /// 获取线型，如果指定线型不存在，尝试返回 Continuous，否则返回 Null
        /// </summary>
        private ObjectId GetOrDefaultLinetypeId(Transaction tr, string name)
        {
            // First try to get existing
            ObjectId id = GetLinetypeId(tr, name);
            if (id != ObjectId.Null) return id;

            // Try to load common linetype files dynamically (best-effort, using reflection to support different AutoCAD versions)
            try
            {
                if (!string.IsNullOrEmpty(name))
                {
                    TryLoadLinetype(tr, name);
                    id = GetLinetypeId(tr, name);
                    if (id != ObjectId.Null) return id;
                }

                // Try common fallback names
                TryLoadLinetype(tr, "Continuous");
                id = GetLinetypeId(tr, "Continuous");
                if (id != ObjectId.Null) return id;
            }
            catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug("已忽略非关键异常：" + ignoredEx.Message); }

            // Final fallback: null
            return ObjectId.Null;
        }

        /// <summary>
        /// 尝试按名称从系统线型文件加载线型（最佳努力，使用反射调用可能存在的方法），加载成功后会让 LinetypeTable 包含该线型
        /// </summary>
        private void TryLoadLinetype(Transaction tr, string linetypeName)
        {
            if (string.IsNullOrEmpty(linetypeName) || tr == null) return;

            try
            {
                LinetypeTable lt = tr.GetObject(_db.LinetypeTableId, OpenMode.ForRead) as LinetypeTable;
                if (lt != null && lt.Has(linetypeName)) return;

                // Candidate filenames to try
                string[] candidateFiles = new string[] { "acad.lin", "acadiso.lin", "acadlt.lin" };

                MethodInfo[] methods = typeof(Database).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                foreach (var m in methods)
                {
                    string n = m.Name.ToLowerInvariant();
                    if (!(n.Contains("linetype") || n.Contains("linetype") || n.Contains("linetypefile") || n.Contains("linetype") || n.Contains("load")))
                        continue;

                    var parms = m.GetParameters();
                    try
                    {
                        if (parms.Length == 1 && parms[0].ParameterType == typeof(string))
                        {
                            // Try invoke with linetypeName (some overloads accept a name to load)
                            m.Invoke(_db, new object[] { linetypeName });
                        }
                        else if (parms.Length == 2 && parms[0].ParameterType == typeof(string) && parms[1].ParameterType == typeof(string))
                        {
                            // Try common file names
                            foreach (var f in candidateFiles)
                            {
                                try { m.Invoke(_db, new object[] { f, linetypeName }); }
                                catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug("已忽略非关键异常：" + ignoredEx.Message); }
                            }
                        }
                        else if (parms.Length == 1 && parms[0].ParameterType == typeof(ObjectId))
                        {
                            // skip
                        }
                    }
                    catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug("已忽略非关键异常：" + ignoredEx.Message); }

                    // After attempting this method, check if loaded
                    try
                    {
                        lt = tr.GetObject(_db.LinetypeTableId, OpenMode.ForRead) as LinetypeTable;
                        if (lt != null && lt.Has(linetypeName)) return;
                    }
                    catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug("已忽略非关键异常：" + ignoredEx.Message); }
                }

                // As a last attempt, try Database.LoadLineTypeFile via reflection specifically (different name variants)
                string[] methodNames = new string[] { "LoadLineTypeFile", "LoadLinetypeFile", "LoadLinetype" };
                foreach (var mn in methodNames)
                {
                    MethodInfo mi = typeof(Database).GetMethod(mn, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    if (mi == null) continue;
                    var parms = mi.GetParameters();
                    try
                    {
                        if (parms.Length == 1 && parms[0].ParameterType == typeof(string))
                        {
                            // some variants may accept a full filename
                            foreach (var f in candidateFiles)
                            {
                                try { mi.Invoke(_db, new object[] { f }); } catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug("已忽略非关键异常：" + ignoredEx.Message); }
                            }
                        }
                        else if (parms.Length == 2 && parms[0].ParameterType == typeof(string) && parms[1].ParameterType == typeof(string))
                        {
                            foreach (var f in candidateFiles)
                            {
                                try { mi.Invoke(_db, new object[] { f, linetypeName }); } catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug("已忽略非关键异常：" + ignoredEx.Message); }
                            }
                        }
                    }
                    catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug("已忽略非关键异常：" + ignoredEx.Message); }

                    try
                    {
                        lt = tr.GetObject(_db.LinetypeTableId, OpenMode.ForRead) as LinetypeTable;
                        if (lt != null && lt.Has(linetypeName)) return;
                    }
                    catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug("已忽略非关键异常：" + ignoredEx.Message); }
                }
            }
            catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug("已忽略非关键异常：" + ignoredEx.Message); }
        }

        /// <summary>
        /// 将实体添加到当前空间
        /// </summary>
        private ObjectId AddEntity(Transaction tr, Entity ent, string layer)
        {
            // 设置图层
            if (!string.IsNullOrEmpty(layer))
            {
                ent.Layer = layer;
            }

            // 获取当前空间
            BlockTableRecord currentSpace = tr.GetObject(
                _db.CurrentSpaceId,
                OpenMode.ForWrite) as BlockTableRecord;

            if (currentSpace != null)
            {
                ObjectId id = currentSpace.AppendEntity(ent);
                tr.AddNewlyCreatedDBObject(ent, true);
                return id;
            }

            return ObjectId.Null;
        }

        /// <summary>
        /// 安全获取线型 ID
        /// 如果线型不存在，返回 ObjectId.Null
        /// </summary>
        private ObjectId GetLinetypeId(Transaction tr, string linetypeName)
        {
            try
            {
                LinetypeTable lt = tr.GetObject(_db.LinetypeTableId, OpenMode.ForRead) as LinetypeTable;
                if (lt != null && lt.Has(linetypeName))
                {
                    return lt[linetypeName];
                }
            }
            catch
            {
                // 忽略异常
            }
            return ObjectId.Null;
        }

        /// <summary>
        /// 确保所有需要的图层都存在
        /// 不存在则自动创建
        /// </summary>
        private void EnsureLayersExist(Transaction tr)
        {
            try
            {
                LayerTable lt = tr.GetObject(_db.LayerTableId, OpenMode.ForWrite) as LayerTable;
                if (lt == null) return;

                // 收集所有需要的图层名
                HashSet<string> layerNames = new HashSet<string>();
                if (!string.IsNullOrEmpty(_settings.ProfileLineLayer)) layerNames.Add(_settings.ProfileLineLayer);
                if (!string.IsNullOrEmpty(_settings.AxisLayer)) layerNames.Add(_settings.AxisLayer);
                if (!string.IsNullOrEmpty(_settings.GridLayer)) layerNames.Add(_settings.GridLayer);
                if (!string.IsNullOrEmpty(_settings.TextLayer)) layerNames.Add(_settings.TextLayer);
                if (!string.IsNullOrEmpty(_settings.TitleLayer)) layerNames.Add(_settings.TitleLayer);

                foreach (string layerName in layerNames)
                {
                    if (!lt.Has(layerName))
                    {
                        LayerTableRecord ltr = new LayerTableRecord();
                        ltr.Name = layerName;
                        ltr.Color = Autodesk.AutoCAD.Colors.Color.FromColorIndex(
                            Autodesk.AutoCAD.Colors.ColorMethod.ByAci, 7); // 默认白色/黑色
                        lt.Add(ltr);
                        tr.AddNewlyCreatedDBObject(ltr, true);
                    }
                }
            }
            catch (Exception ex)
            {
                Utils.Logger.Warning($"创建图层时出现警告：{ex.Message}");
            }
        }

        #endregion
    }
}
