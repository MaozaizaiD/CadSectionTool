using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace CadSectionTool.Services
{
    public sealed class ImportRow
    {
        public double Mileage;
        public double Elevation;
        public string BoreholeId = "";
        /// <summary>V3.6.1：点类中文名（地形 / 地质 / 平峒 / 钻孔 / 忽略）。</summary>
        public string PointClass = "";
        /// <summary>V3.6.1：高程来源（DXD / DZ_LAYER / PM_LAYER / ZERO_IGNORED / ZK 等）。</summary>
        public string ElevationSource = "";
        /// <summary>V3.6.1：该点是否为 Z≈0 的 0 值高程点（没有真实高程值）。</summary>
        public bool IsZeroElevation;
        /// <summary>V3.39.0.11：所在/采集图层名（物理来源，供溯源与往返）。旧 CSV 无此列时为空。</summary>
        public string LayerName = "";
    }

    public sealed class ImportReport
    {
        public List<ImportRow> Rows = new List<ImportRow>();
        public List<string> Errors = new List<string>();
        public int Skipped;
        public string ColumnMap = "";

        public string Summary()
        {
            return "导入 " + Rows.Count.ToString() + " 行，跳过 " + Skipped.ToString() +
                   " 行，错误 " + Errors.Count.ToString() + " 条；列映射 " + ColumnMap;
        }

        public string ToReportText()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append(Summary()).Append("\r\n");
            for (int i = 0; i < Errors.Count; i++) sb.Append("  - ").Append(Errors[i]).Append("\r\n");
            return sb.ToString();
        }
    }

    /// <summary>
    /// 勘探数据 CSV 导入（V3.4.0）。列按别名映射，不要求固定列序；
    /// 缺列、坏行都给可读报告，不静默丢数据。Parse 是纯字符串函数，可单测。
    /// </summary>
    public static class CsvImportService
    {
        private static readonly string[] MileageNames =
            { "里程", "桩号", "距离", "mileage", "chainage", "dist", "distance" };
        private static readonly string[] ElevationNames =
            { "高程", "标高", "elevation", "elev", "z", "h" };
        private static readonly string[] BoreholeNames =
            { "钻孔", "孔号", "钻孔编号", "borehole", "hole", "id", "点号" };
        // V3.6.1：三列可选取证列。FindColumn 是精确匹配，
        // 「高程来源」不会和必需列「高程」混淆；旧 3 列 CSV 缺这三列时静默按空处理。
        private static readonly string[] PointClassNames =
            { "点类", "点类型", "pointclass", "class" };
        private static readonly string[] SourceNames =
            { "高程来源", "来源标注", "labelsource", "source" };
        private static readonly string[] ZeroFlagNames =
            { "0值高程", "是否0值", "0值标记", "iszero" };
        // V3.39.0.11：可选「所在图层」列（物理来源）。旧 6 列 CSV 缺此列时静默按空处理。
        private static readonly string[] LayerNames =
            { "所在图层", "采集图层", "图层", "layer", "contourlayer" };

        public static ImportReport Parse(string text)
        {
            ImportReport report = new ImportReport();
            if (string.IsNullOrWhiteSpace(text))
            {
                report.Errors.Add("文件为空或只有空白");
                return report;
            }

            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            if (lines[0].Length > 0 && lines[0][0] == '\uFEFF') lines[0] = lines[0].Substring(1);
            string[] header = SplitCsvLine(lines[0]);
            int mi = FindColumn(header, MileageNames);
            int ei = FindColumn(header, ElevationNames);
            int bi = FindColumn(header, BoreholeNames);
            int pi = FindColumn(header, PointClassNames);
            int si = FindColumn(header, SourceNames);
            int zi = FindColumn(header, ZeroFlagNames);
            int li = FindColumn(header, LayerNames);
            if (mi < 0) report.Errors.Add("缺少必需列「里程」（接受别名：" + string.Join("/", MileageNames) + "）");
            if (ei < 0) report.Errors.Add("缺少必需列「高程」（接受别名：" + string.Join("/", ElevationNames) + "）");
            report.ColumnMap = "里程=" + (mi < 0 ? "?" : mi.ToString()) +
                               ", 高程=" + (ei < 0 ? "?" : ei.ToString()) +
                               ", 钻孔=" + (bi < 0 ? "无" : bi.ToString()) +
                               ", 点类=" + (pi < 0 ? "无" : pi.ToString()) +
                               ", 高程来源=" + (si < 0 ? "无" : si.ToString()) +
                               ", 0值标记=" + (zi < 0 ? "无" : zi.ToString()) +
                               ", 所在图层=" + (li < 0 ? "无" : li.ToString());
            if (mi < 0 || ei < 0) return report;

            for (int i = 1; i < lines.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(lines[i])) continue;
                string[] cells = SplitCsvLine(lines[i]);
                if (cells.Length <= Math.Max(mi, ei))
                {
                    report.Skipped++;
                    report.Errors.Add("第 " + (i + 1).ToString() + " 行列数不足，已跳过");
                    continue;
                }
                double mileage, elevation;
                if (!TryNumber(cells[mi], out mileage) || !TryNumber(cells[ei], out elevation))
                {
                    report.Skipped++;
                    report.Errors.Add("第 " + (i + 1).ToString() + " 行里程或高程不是数值，已跳过");
                    continue;
                }
                ImportRow row = new ImportRow { Mileage = mileage, Elevation = elevation };
                if (bi >= 0 && bi < cells.Length) row.BoreholeId = cells[bi].Trim();
                if (pi >= 0 && pi < cells.Length) row.PointClass = cells[pi].Trim();
                if (si >= 0 && si < cells.Length) row.ElevationSource = cells[si].Trim();
                if (zi >= 0 && zi < cells.Length) row.IsZeroElevation = ParseZeroFlag(cells[zi]);
                if (li >= 0 && li < cells.Length) row.LayerName = cells[li].Trim();
                report.Rows.Add(row);
            }
            return report;
        }

        public static bool TryLoad(string path, out ImportReport report, out string message)
        {
            report = new ImportReport();
            message = "";
            try
            {
                if (!File.Exists(path)) { message = "文件不存在：" + path; return false; }
                byte[] raw = File.ReadAllBytes(path);
                string text = Decode(raw);
                report = Parse(text);
                message = report.Summary();
                return report.Errors.Count == 0 || report.Rows.Count > 0;
            }
            catch (System.Exception ex)
            {
                message = "读取失败：" + ex.Message;
                return false;
            }
        }

        /// <summary>UTF-8 BOM / UTF-8 / 本地 ANSI 三种常见编码：出现替换字符时改用系统默认代码页。</summary>
        private static string Decode(byte[] raw)
        {
            // R2/P1-14 · 编码识别收敛到单一真源（UTF-16 / UTF-8 BOM / GBK）。
            return CadSectionTool.Utils.CsvTextDecoder.Decode(raw);
        }

        public static string ToCsv(IList<ImportRow> rows)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("里程,高程,钻孔编号\r\n");
            if (rows != null)
                for (int i = 0; i < rows.Count; i++)
                    sb.Append(rows[i].Mileage.ToString("F3", CultureInfo.InvariantCulture)).Append(',')
                      .Append(rows[i].Elevation.ToString("F3", CultureInfo.InvariantCulture)).Append(',')
                      .Append(Csv(rows[i].BoreholeId ?? "")).Append("\r\n");
            return sb.ToString();
        }

        /// <summary>
        /// V3.6.1：带「点类 / 高程来源 / 0值高程」三列的导出。
        /// V3.39.0.11：末尾追加可选第 7 列「所在图层」（物理溯源），
        /// 追加在末尾保证旧 6 列 CSV 仍可原样读回（Parse 按别名映射，不依赖列序）。
        /// QPEXPORT 用这个版本，用户可在点表里直接区分「高程恰好为 0 的地形点」
        /// 与「Z≈0、没有高程值而被 0 高程模式处理的点」。
        /// ToCsv 仍保留 3 列格式，供旧调用方与旧 CSV 文件使用。
        /// </summary>
        public static string ToCsvWithSources(IList<ImportRow> rows)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("里程,高程,钻孔编号,点类,高程来源,0值高程,所在图层\r\n");
            if (rows != null)
                for (int i = 0; i < rows.Count; i++)
                {
                    ImportRow r = rows[i];
                    sb.Append(r.Mileage.ToString("F3", CultureInfo.InvariantCulture)).Append(',')
                      .Append(r.Elevation.ToString("F3", CultureInfo.InvariantCulture)).Append(',')
                      .Append(Csv(r.BoreholeId ?? "")).Append(',')
                      .Append(Csv(r.PointClass ?? "")).Append(',')
                      .Append(Csv(r.ElevationSource ?? "")).Append(',')
                      .Append(r.IsZeroElevation ? "是" : "否").Append(',')
                      .Append(Csv(r.LayerName ?? "")).Append("\r\n");
                }
            return sb.ToString();
        }

        private static bool ParseZeroFlag(string raw)
        {
            string s = (raw ?? "").Trim().ToLowerInvariant();
            return s == "是" || s == "1" || s == "true" || s == "y" || s == "yes";
        }

        private static string Csv(string s)
        {
            if (s.IndexOf(',') >= 0 || s.IndexOf('"') >= 0) return "\"" + s.Replace("\"", "\"\"") + "\"";
            return s;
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

        /// <summary>支持带引号的 CSV 行；不做完整 RFC4180 解析，但能正确处理逗号在引号内的情况。</summary>
        private static string[] SplitCsvLine(string line)
        {
            List<string> cells = new List<string>();
            StringBuilder cur = new StringBuilder();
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
