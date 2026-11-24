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
        /// 支持导出为TXT、CSV、Excel(XML)格式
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

                sb.AppendLine("序号,距离(m),高程(m),X坐标,Y坐标,注释");

                for (int i = 0; i < points.Count; i++)
                {
                    SectionPoint p = points[i];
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

        /// <summary>
        /// 导出剖面点数据到Excel文件（XML格式，无需额外库）
        /// </summary>
        public static bool ExportSectionPointsToExcel(List<SectionPoint> points, string filePath,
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
                sb.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
                sb.AppendLine("<?mso-application progid=\"Excel.Sheet\"?>");
                sb.AppendLine("<Workbook xmlns=\"urn:schemas-microsoft-com:office:spreadsheet\"");
                sb.AppendLine(" xmlns:o=\"urn:schemas-microsoft-com:office:office\"");
                sb.AppendLine(" xmlns:x=\"urn:schemas-microsoft-com:office:excel\"");
                sb.AppendLine(" xmlns:ss=\"urn:schemas-microsoft-com:office:spreadsheet\"");
                sb.AppendLine(" xmlns:html=\"http://www.w3.org/TR/REC-html40\">");
                
                sb.AppendLine("<Styles>");
                sb.AppendLine("<Style ss:ID=\"Header\">");
                sb.AppendLine("<Font ss:Bold=\"1\" ss:Size=\"12\"/>");
                sb.AppendLine("<Alignment ss:Horizontal=\"Center\" ss:Vertical=\"Center\"/>");
                sb.AppendLine("<Interior ss:Color=\"#CCCCCC\" ss:Pattern=\"Solid\"/>");
                sb.AppendLine("</Style>");
                sb.AppendLine("<Style ss:ID=\"Data\">");
                sb.AppendLine("<Alignment ss:Horizontal=\"Right\" ss:Vertical=\"Center\"/>");
                sb.AppendLine("</Style>");
                sb.AppendLine("<Style ss:ID=\"Center\">");
                sb.AppendLine("<Alignment ss:Horizontal=\"Center\" ss:Vertical=\"Center\"/>");
                sb.AppendLine("</Style>");
                sb.AppendLine("</Styles>");

                sb.AppendLine("<Worksheet ss:Name=\"剖面数据\">");
                sb.AppendLine("<Table>");

                sb.AppendLine("<Row>");
                sb.AppendLine("<Cell ss:StyleID=\"Header\"><Data ss:Type=\"String\">序号</Data></Cell>");
                sb.AppendLine("<Cell ss:StyleID=\"Header\"><Data ss:Type=\"String\">距离(m)</Data></Cell>");
                sb.AppendLine("<Cell ss:StyleID=\"Header\"><Data ss:Type=\"String\">高程(m)</Data></Cell>");
                sb.AppendLine("<Cell ss:StyleID=\"Header\"><Data ss:Type=\"String\">X坐标</Data></Cell>");
                sb.AppendLine("<Cell ss:StyleID=\"Header\"><Data ss:Type=\"String\">Y坐标</Data></Cell>");
                sb.AppendLine("<Cell ss:StyleID=\"Header\"><Data ss:Type=\"String\">注释</Data></Cell>");
                sb.AppendLine("</Row>");

                for (int i = 0; i < points.Count; i++)
                {
                    SectionPoint p = points[i];
                    sb.AppendLine("<Row>");
                    sb.AppendLine($"<Cell ss:StyleID=\"Center\"><Data ss:Type=\"Number\">{i + 1}</Data></Cell>");
                    sb.AppendLine($"<Cell ss:StyleID=\"Data\"><Data ss:Type=\"Number\">{p.Distance.ToString($"F{distPrecision}")}</Data></Cell>");
                    sb.AppendLine($"<Cell ss:StyleID=\"Data\"><Data ss:Type=\"Number\">{p.Elevation.ToString($"F{elevPrecision}")}</Data></Cell>");
                    sb.AppendLine($"<Cell ss:StyleID=\"Data\"><Data ss:Type=\"Number\">{p.Position.X.ToString($"F{coordPrecision}")}</Data></Cell>");
                    sb.AppendLine($"<Cell ss:StyleID=\"Data\"><Data ss:Type=\"Number\">{p.Position.Y.ToString($"F{coordPrecision}")}</Data></Cell>");
                    sb.AppendLine($"<Cell><Data ss:Type=\"String\">{EscapeXml(p.Annotation ?? "")}</Data></Cell>");
                    sb.AppendLine("</Row>");
                }

                sb.AppendLine("</Table>");
                sb.AppendLine("</Worksheet>");

                sb.AppendLine("<Worksheet ss:Name=\"统计信息\">");
                sb.AppendLine("<Table>");
                var stats = CalculateStatistics(points);
                sb.AppendLine("<Row><Cell ss:StyleID=\"Header\"><Data ss:Type=\"String\">统计项目</Data></Cell><Cell ss:StyleID=\"Header\"><Data ss:Type=\"String\">数值</Data></Cell></Row>");
                sb.AppendLine($"<Row><Cell><Data ss:Type=\"String\">交点数量</Data></Cell><Cell ss:StyleID=\"Center\"><Data ss:Type=\"Number\">{stats.PointCount}</Data></Cell></Row>");
                sb.AppendLine($"<Row><Cell><Data ss:Type=\"String\">总距离</Data></Cell><Cell ss:StyleID=\"Data\"><Data ss:Type=\"Number\">{stats.TotalDistance.ToString($"F{distPrecision}")}</Data></Cell></Row>");
                sb.AppendLine($"<Row><Cell><Data ss:Type=\"String\">最小高程</Data></Cell><Cell ss:StyleID=\"Data\"><Data ss:Type=\"Number\">{stats.MinElevation.ToString($"F{elevPrecision}")}</Data></Cell></Row>");
                sb.AppendLine($"<Row><Cell><Data ss:Type=\"String\">最大高程</Data></Cell><Cell ss:StyleID=\"Data\"><Data ss:Type=\"Number\">{stats.MaxElevation.ToString($"F{elevPrecision}")}</Data></Cell></Row>");
                sb.AppendLine($"<Row><Cell><Data ss:Type=\"String\">平均高程</Data></Cell><Cell ss:StyleID=\"Data\"><Data ss:Type=\"Number\">{stats.AvgElevation.ToString($"F{elevPrecision}")}</Data></Cell></Row>");
                sb.AppendLine($"<Row><Cell><Data ss:Type=\"String\">最大高差</Data></Cell><Cell ss:StyleID=\"Data\"><Data ss:Type=\"Number\">{stats.ElevationDiff.ToString($"F{elevPrecision}")}</Data></Cell></Row>");
                sb.AppendLine("</Table>");
                sb.AppendLine("</Worksheet>");

                sb.AppendLine("</Workbook>");

                File.WriteAllText(filePath, sb.ToString(), Encoding.UTF8);
                return true;
            }
            catch (Exception ex)
            {
                Utils.Logger.Error($"导出Excel失败：{ex.Message}", ex);
                return false;
            }
        }

        private static string EscapeXml(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            return text.Replace("&", "&amp;")
                       .Replace("<", "&lt;")
                       .Replace(">", "&gt;")
                       .Replace("\"", "&quot;")
                       .Replace("'", "&apos;");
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
