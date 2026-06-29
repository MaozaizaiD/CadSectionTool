using System;
using System.IO;
using System.Collections.Generic;
using System.Text;
using CadSectionTool.Models;
using CadSectionTool.Core;

namespace CadSectionTool.Services
{
    /// <summary>
    /// 数据导出服务
    /// 支持导出为TXT、CSV格式
    /// Excel导出使用EPPlus（可选），此处提供基础TXT/CSV实现
    /// </summary>
    public class DataExportService
    {
        #region 剖面数据导出

        /// <summary>
        /// 导出剖面点数据到TXT文件
        /// 格式：制表符分隔，方便导入其他软件
        /// </summary>
        public static bool ExportSectionPointsToTxt(List<SectionPoint> points, string filePath,
            int distPrecision = 2, int elevPrecision = 2, int coordPrecision = 2)
        {
            if (points == null || points.Count == 0)
                return false;

            try
            {
                string dir = Path.GetDirectoryName(filePath);
                if (!Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                StringBuilder sb = new StringBuilder();

                // 表头
                sb.AppendLine("序号\t距离(m)\t高程(m)\tX坐标\tY坐标\t注释");

                // 数据
                for (int i = 0; i < points.Count; i++)
                {
                    SectionPoint p = points[i];
                    sb.AppendLine(string.Format(
                        "{0}\t{1}\t{2}\t{3}\t{4}\t{5}",
                        i + 1,
                        p.Distance.ToString("F" + distPrecision),
                        p.Elevation.ToString("F" + elevPrecision),
                        p.Position.X.ToString("F" + coordPrecision),
                        p.Position.Y.ToString("F" + coordPrecision),
                        p.Annotation ?? ""));
                }

                File.WriteAllText(filePath, sb.ToString(), Encoding.UTF8);
                return true;
            }
            catch (Exception ex)
            {
                Utils.Logger.Error($"导出TXT失败：{ex.Message}", ex);
                return false;
            }
        }

        /// <summary>
        /// 导出剖面点数据到CSV文件
        /// </summary>
        public static bool ExportSectionPointsToCsv(List<SectionPoint> points, string filePath,
            int distPrecision = 2, int elevPrecision = 2, int coordPrecision = 2)
        {
            if (points == null || points.Count == 0)
                return false;

            try
            {
                string dir = Path.GetDirectoryName(filePath);
                if (!Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                StringBuilder sb = new StringBuilder();

                // 表头
                sb.AppendLine("序号,距离(m),高程(m),X坐标,Y坐标,注释");

                // 数据
                for (int i = 0; i < points.Count; i++)
                {
                    SectionPoint p = points[i];
                    // CSV格式：含逗号的字段用引号包裹
                    string anno = p.Annotation ?? "";
                    if (anno.Contains(",") || anno.Contains("\""))
                        anno = "\"" + anno.Replace("\"", "\"\"") + "\"";

                    sb.AppendLine(string.Format(
                        "{0},{1},{2},{3},{4},{5}",
                        i + 1,
                        p.Distance.ToString("F" + distPrecision),
                        p.Elevation.ToString("F" + elevPrecision),
                        p.Position.X.ToString("F" + coordPrecision),
                        p.Position.Y.ToString("F" + coordPrecision),
                        anno));
                }

                File.WriteAllText(filePath, sb.ToString(), Encoding.UTF8);
                return true;
            }
            catch (Exception ex)
            {
                Utils.Logger.Error($"导出CSV失败：{ex.Message}", ex);
                return false;
            }
        }

        #endregion

        #region 拐点坐标导出

        /// <summary>
        /// 导出剖面线拐点坐标到TXT
        /// </summary>
        public static bool ExportProfileVerticesToTxt(List<Autodesk.AutoCAD.Geometry.Point3d> vertices,
            string filePath, int coordPrecision = 2)
        {
            if (vertices == null || vertices.Count == 0)
                return false;

            try
            {
                string dir = Path.GetDirectoryName(filePath);
                if (!Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                StringBuilder sb = new StringBuilder();
                sb.AppendLine("序号\tX坐标\tY坐标\t累计距离(m)");

                double totalDist = 0;
                for (int i = 0; i < vertices.Count; i++)
                {
                    if (i > 0)
                    {
                        totalDist += vertices[i].DistanceTo(vertices[i - 1]);
                    }

                    sb.AppendLine(string.Format(
                        "{0}\t{1}\t{2}\t{3}",
                        i + 1,
                        vertices[i].X.ToString("F" + coordPrecision),
                        vertices[i].Y.ToString("F" + coordPrecision),
                        totalDist.ToString("F2")));
                }

                File.WriteAllText(filePath, sb.ToString(), Encoding.UTF8);
                return true;
            }
            catch (Exception ex)
            {
                Utils.Logger.Error($"导出拐点坐标失败：{ex.Message}", ex);
                return false;
            }
        }

        #endregion

        #region 统计信息生成

        /// <summary>
        /// 剖面数据统计信息
        /// </summary>
        public class SectionStatistics
        {
            public int PointCount;
            public double MinElevation;
            public double MaxElevation;
            public double AvgElevation;
            public double TotalDistance;
            public double ElevationDiff; // 最大高差
            public double StartElevation;
            public double EndElevation;
        }

        /// <summary>
        /// 计算剖面数据统计信息
        /// </summary>
        public static SectionStatistics CalculateStatistics(List<SectionPoint> points)
        {
            SectionStatistics stat = new SectionStatistics();

            if (points == null || points.Count == 0)
                return stat;

            stat.PointCount = points.Count;
            stat.MinElevation = double.MaxValue;
            stat.MaxElevation = double.MinValue;
            double sum = 0;

            for (int i = 0; i < points.Count; i++)
            {
                SectionPoint p = points[i];
                if (p.Elevation < stat.MinElevation) stat.MinElevation = p.Elevation;
                if (p.Elevation > stat.MaxElevation) stat.MaxElevation = p.Elevation;
                sum += p.Elevation;
            }

            stat.AvgElevation = sum / points.Count;
            stat.TotalDistance = points[points.Count - 1].Distance;
            stat.ElevationDiff = stat.MaxElevation - stat.MinElevation;
            stat.StartElevation = points[0].Elevation;
            stat.EndElevation = points[points.Count - 1].Elevation;

            return stat;
        }

        /// <summary>
        /// 生成统计报告文本
        /// </summary>
        public static string GenerateStatisticsReport(List<SectionPoint> points)
        {
            SectionStatistics s = CalculateStatistics(points);

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("===== 剖面数据统计 =====");
            sb.AppendLine($"  交点数量：{s.PointCount} 个");
            sb.AppendLine($"  总距离：{s.TotalDistance:F2} m");
            sb.AppendLine($"  最小高程：{s.MinElevation:F2} m");
            sb.AppendLine($"  最大高程：{s.MaxElevation:F2} m");
            sb.AppendLine($"  平均高程：{s.AvgElevation:F2} m");
            sb.AppendLine($"  最大高差：{s.ElevationDiff:F2} m");
            sb.AppendLine($"  起点高程：{s.StartElevation:F2} m");
            sb.AppendLine($"  终点高程：{s.EndElevation:F2} m");
            sb.AppendLine("========================");

            return sb.ToString();
        }

        #endregion
    }
}
