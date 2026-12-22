using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Autodesk.AutoCAD.Geometry;
using CadSectionTool.Core;

namespace CadSectionTool.Services
{
    /// <summary>
    /// V3.23.0 · 样品 CSV 导入 / 导出（别名列映射，容错，纯字符串解析可单测）。
    /// 默认列：孔号, 里程, 高程, 品位, 岩性（首行表头自动识别，列序容错；里程为必需列）。
    /// V3.26.0 · 高程改为可选列：该列缺失或单元留空时置 AutoElevation=true，
    /// 由地形线在该里程处自动吸附高程；只有「非空且非数值」才判为坏行跳过。
    /// 与 CsvImportService 同风格但面向样品/品位场景，不污染既有点导入链路。
    /// </summary>
    public sealed class SampleCsvReport
    {
        public List<SamplePoint> Rows = new List<SamplePoint>();
        public List<string> Errors = new List<string>();
        public int Skipped;
        public string ColumnMap = "";
        public string Summary()
        {
            return "导入 " + Rows.Count.ToString() + " 行，跳过 " + Skipped.ToString() +
                   " 行，错误 " + Errors.Count.ToString() + " 条；列映射 " + ColumnMap;
        }
    }

    public static class SampleCsvService
    {
        private static readonly string[] HoleNames =
            { "孔号", "编号", "样品编号", "钻孔编号", "点号", "hole", "id", "bh", "borehole" };
        private static readonly string[] MileageNames =
            { "里程", "桩号", "距离", "mileage", "chainage", "dist", "distance" };
        private static readonly string[] ElevationNames =
            { "高程", "标高", "elevation", "elev", "z", "h" };
        private static readonly string[] GradeNames =
            { "品位", "grade", "au", "ag", "cu", "含量", "品位%" };
        private static readonly string[] LithologyNames =
            { "岩性", "岩石", "岩性描述", "lithology", "litho", "rock", "岩性名称" };

        public static SampleCsvReport Parse(string text)
        {
            var report = new SampleCsvReport();
            if (string.IsNullOrWhiteSpace(text))
            {
                report.Errors.Add("文件为空或只有空白");
                return report;
            }

            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            if (lines.Length > 0 && lines[0].Length > 0 && lines[0][0] == '\uFEFF')
                lines[0] = lines[0].Substring(1);

            string[] header = SplitCsvLine(lines[0]);
            int hi = FindColumn(header, HoleNames);
            int mi = FindColumn(header, MileageNames);
            int ei = FindColumn(header, ElevationNames);
            int gi = FindColumn(header, GradeNames);
            int li = FindColumn(header, LithologyNames);

            if (mi < 0) report.Errors.Add("缺少必需列「里程」（接受别名：" + string.Join("/", MileageNames) + "）");
            report.ColumnMap = "孔号=" + (hi < 0 ? "无" : hi.ToString()) +
                               ", 里程=" + (mi < 0 ? "?" : mi.ToString()) +
                               ", 高程=" + (ei < 0 ? "可选·吸附地形" : ei.ToString()) +
                               ", 品位=" + (gi < 0 ? "无" : gi.ToString()) +
                               ", 岩性=" + (li < 0 ? "无" : li.ToString());

            // 列序容错：没有表头（首行即数据）时，按默认顺序 孔号,里程,高程,品位,岩性 解析。
            bool hasHeader = (mi >= 0 || ei >= 0 || hi >= 0 || gi >= 0 || li >= 0);
            int startRow = hasHeader ? 1 : 0;
            if (!hasHeader)
            {
                hi = 0; mi = 1; ei = 2; gi = 3; li = 4;
                report.ColumnMap = "无表头·按默认序 孔号=0,里程=1,高程=2(留空吸附),品位=3,岩性=4";
            }

            if (mi < 0) return report;

            for (int i = startRow; i < lines.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(lines[i])) continue;
                string[] cells = SplitCsvLine(lines[i]);
                // P0/A1 · ToCsv 会把「分段平均品位表」追加到同一文件尾部。该表列语义
                // 与样品明细不同（里程止/平均品位/主岩性/样品数），若逐行按明细列位
                // 回导会生成伪样品。遇到分区标题即停止，只回导明细表。
                if (cells.Length > 0 &&
                    (cells[0].Trim() == "里程起" ||
                     lines[i].IndexOf("分段平均品位表", StringComparison.Ordinal) >= 0))
                    break;
                if (cells.Length <= mi)
                {
                    report.Skipped++;
                    report.Errors.Add("第 " + (i + 1).ToString() + " 行列数不足，已跳过");
                    continue;
                }
                double mileage;
                if (!TryNumber(cells[mi], out mileage))
                {
                    report.Skipped++;
                    report.Errors.Add("第 " + (i + 1).ToString() + " 行里程不是数值，已跳过");
                    continue;
                }
                // V3.26.0 · 高程列缺失或留空 → 吸附地形；填了但非数值 → 坏行跳过。
                double elevation = 0;
                bool autoElevation = true;
                if (ei >= 0 && ei < cells.Length)
                {
                    string rawE = (cells[ei] ?? "").Trim();
                    if (rawE.Length > 0)
                    {
                        if (!TryNumber(rawE, out elevation))
                        {
                            report.Skipped++;
                            report.Errors.Add("第 " + (i + 1).ToString() + " 行高程不是数值，已跳过");
                            continue;
                        }
                        autoElevation = false;
                    }
                }
                var s = new SamplePoint
                {
                    Mileage = mileage,
                    Elevation = elevation,
                    AutoElevation = autoElevation
                };
                if (hi >= 0 && hi < cells.Length) s.HoleId = cells[hi].Trim();
                if (gi >= 0 && gi < cells.Length)
                {
                    double g;
                    if (TryNumber(cells[gi], out g)) s.Grade = g;
                }
                if (li >= 0 && li < cells.Length) s.Lithology = cells[li].Trim();
                report.Rows.Add(s);
            }
            return report;
        }

        public static bool TryLoad(string path, out SampleCsvReport report, out string message)
        {
            report = new SampleCsvReport();
            message = "";
            try
            {
                if (!File.Exists(path)) { message = "文件不存在：" + path; return false; }
                byte[] raw = File.ReadAllBytes(path);
                report = Parse(Decode(raw));
                message = report.Summary();
                return report.Rows.Count > 0;
            }
            catch (Exception ex)
            {
                message = "读取失败：" + ex.Message;
                return false;
            }
        }

        /// <summary>导出样品明细 + 分段平均品位表（带表头，UTF-8 BOM 便于 Excel 打开）。</summary>
        public static string ToCsv(IList<SamplePoint> samples, ProfileSpine spine)
        {
            var sb = new StringBuilder();
            sb.Append("孔号,里程,高程,品位,岩性\r\n");
            if (samples != null)
            {
                var projected = SampleProjection.ProjectAll(spine, samples);
                foreach (var p in projected)
                {
                    sb.Append(Csv(p.HoleId ?? "")).Append(',')
                      .Append(p.Mileage.ToString("F3", CultureInfo.InvariantCulture)).Append(',')
                      // V3.26.0 · 吸附地形的样品导出留空高程，回导时仍保持吸附语义。
                      .Append((p.Source != null && p.Source.AutoElevation)
                          ? "" : p.Elevation.ToString("F3", CultureInfo.InvariantCulture)).Append(',')
                      .Append(SampleProjection.FormatGrade(p.Grade, 3)).Append(',')
                      .Append(Csv(p.Lithology ?? "")).Append("\r\n");
                }
            }
            sb.Append("\r\n");
            sb.Append("分段平均品位表（相邻样品间）\r\n");
            sb.Append("里程起,里程止,平均品位,主岩性,样品数\r\n");
            if (samples != null && spine != null)
            {
                var projected = SampleProjection.ProjectAll(spine, samples);
                var segs = SampleProjection.SegmentAverageGrade(projected);
                foreach (var seg in segs)
                {
                    sb.Append(seg.MileageStart.ToString("F3", CultureInfo.InvariantCulture)).Append(',')
                      .Append(seg.MileageEnd.ToString("F3", CultureInfo.InvariantCulture)).Append(',')
                      .Append(SampleProjection.FormatGrade(seg.AverageGrade, 3)).Append(',')
                      .Append(Csv(seg.DominantLithology ?? "")).Append(',')
                      .Append(seg.SampleCount.ToString()).Append("\r\n");
                }
            }
            return sb.ToString();
        }

        private static string Decode(byte[] raw)
        {
            // R2/P1-14 · 编码识别收敛到单一真源（UTF-16 / UTF-8 BOM / GBK）。
            return CadSectionTool.Utils.CsvTextDecoder.Decode(raw);
        }

        private static string Csv(string s)
        {
            if (s != null && (s.IndexOf(',') >= 0 || s.IndexOf('"') >= 0))
                return "\"" + s.Replace("\"", "\"\"") + "\"";
            return s ?? "";
        }

        private static bool TryNumber(string raw, out double value)
        {
            return double.TryParse((raw ?? "").Trim(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out value) &&
                !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static int FindColumn(string[] header, string[] names)
        {
            for (int c = 0; c < header.Length; c++)
            {
                string cell = (header[c] ?? "").Trim().Trim('"').ToLowerInvariant();
                for (int n = 0; n < names.Length; n++)
                    if (cell == names[n]) return c;
            }
            return -1;
        }

        private static string[] SplitCsvLine(string line)
        {
            var cells = new List<string>();
            var cur = new StringBuilder();
            bool quoted = false;
            for (int i = 0; i < line.Length; i++)
            {
                char ch = line[i];
                if (ch == '"')
                {
                    if (quoted && i + 1 < line.Length && line[i + 1] == '"') { cur.Append('"'); i++; }
                    else quoted = !quoted;
                }
                else if (ch == ',' && !quoted) { cells.Add(cur.ToString()); cur.Length = 0; }
                else cur.Append(ch);
            }
            cells.Add(cur.ToString());
            return cells.ToArray();
        }
    }
}
