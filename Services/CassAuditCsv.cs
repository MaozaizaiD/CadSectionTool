using System;
using System.Collections.Generic;
using System.Text;
using CadSectionTool.Core;

namespace CadSectionTool.Services
{
    /// <summary>
    /// 审计 CSV 导出：公式注入防护 + 脱敏导出 + MAD 可疑高程标记。
    /// 主 CSV（QPEXPORT 7 列）完全不动，这里只写独立 *_cass_audit.csv。
    /// 全程不联网、不落云，符合"数据不出本机"约定。
    /// </summary>
    public static class CassAuditCsv
    {
        /// <summary>
        /// A5 · 文本字段净化：全部字段统一双引号包裹；危险首字符在引号内前置制表符，
        /// Excel 重存后仍保持文本语义。内嵌 CR/LF 替换为空格，双引号转义为两个双引号。
        /// </summary>
        public static string Sanitize(string text) { return CassCsvText.Sanitize(text); }

        /// <summary>Handle 只保留十六进制字符；非十六进制一律剔除（防注入且规范）。</summary>
        public static string SanitizeHandle(string handle) { return CassCsvText.SanitizeHandle(handle); }

        /// <summary>脱敏 Handle：SHA-256 前 8 位，不可逆且长度固定（兼容旧格式）。</summary>
        public static string SafeHash(string text) { return CassCsvText.SafeHash(text); }

        /// <summary>A4 · 新导出统一使用带盐哈希；盐随哈希写出，不同批次不可关联。</summary>
        public static string NewSalt() { return CassCsvText.NewSalt(); }

        /// <summary>A4 · 带盐哈希：h + 8 位盐 + 8 位摘要。</summary>
        public static string SafeHashSalted(string text, string salt) { return CassCsvText.SafeHashSalted(text, salt); }

        /// <summary>脱敏注记文字：只保留可解析数值，其余丢弃（防坐标/点号外泄）。</summary>
        public static string NumericOnly(string text) { return CassCsvText.NumericOnly(text); }

        /// <summary>脱敏坐标：按 0.001° 网格取整（约 100 m），抹去精确点位。</summary>
        public static string RoundGrid(double value) { return CassCsvText.RoundGrid(value); }

        public static string F4(double value) { return CassCsvText.F4(value); }

        public static string Build(IList<CassPointMeta> rows, bool desensitized)
        {
            return Build(rows, desensitized, null);
        }

        /// <summary>
        /// A4 · 每次导出生成一次随机盐；首行注明盐值语义，提示不同批次哈希不可关联。
        /// </summary>
        public static string Build(IList<CassPointMeta> rows, bool desensitized, string salt)
        {
            StringBuilder sb = new StringBuilder();
            if (desensitized)
                sb.Append("#脱敏盐=").Append(salt ?? "").Append("（每次导出随机；不同批次哈希不可关联）\r\n");
            sb.Append(CassPointMeta.CsvHeader).Append("\r\n");
            if (rows != null)
                for (int i = 0; i < rows.Count; i++)
                    sb.Append(rows[i].ToCsvRow(desensitized, salt)).Append("\r\n");
            return sb.ToString();
        }

        /// <summary>
        /// MAD 可疑高程标记：|E - median| > k × 1.4826 × MAD 判为可疑。
        /// 只标记不删除——调用方把标记写进 meta.SuspiciousElevation，不改 ChosenElevation。
        /// k 默认 3（稳健 z-score 常用阈值）。
        /// </summary>
        public static void MarkSuspicious(IList<CassPointMeta> rows, double k)
        {
            if (rows == null || rows.Count < 3) return;
            double factor = k > 0 ? k : 3.0;
            List<double> values = new List<double>(rows.Count);
            for (int i = 0; i < rows.Count; i++)
                if (!double.IsNaN(rows[i].ChosenElevation) && !double.IsInfinity(rows[i].ChosenElevation))
                    values.Add(rows[i].ChosenElevation);
            if (values.Count < 3) return;

            double median = Median(values);
            List<double> deviations = new List<double>(values.Count);
            for (int i = 0; i < values.Count; i++) deviations.Add(Math.Abs(values[i] - median));
            double mad = Median(deviations);
            double threshold = factor * 1.4826 * mad;
            if (threshold <= 1e-9) return; // 全部相同高程，无离群

            for (int i = 0; i < rows.Count; i++)
            {
                double e = rows[i].ChosenElevation;
                if (double.IsNaN(e) || double.IsInfinity(e)) continue;
                if (Math.Abs(e - median) > threshold)
                {
                    rows[i].SuspiciousElevation = true;
                    rows[i].AuditCode = AppendCode(rows[i].AuditCode, CassAuditCodes.SuspiciousElevation);
                }
            }
        }

        private static string AppendCode(string code, string extra)
        {
            if (string.IsNullOrEmpty(code)) return extra;
            if (code.IndexOf(extra, StringComparison.Ordinal) >= 0) return code;
            return code + "+" + extra;
        }

        private static double Median(List<double> sortedValues)
        {
            List<double> v = new List<double>(sortedValues);
            v.Sort();
            int n = v.Count;
            if (n == 0) return 0;
            if ((n & 1) == 1) return v[n / 2];
            return (v[n / 2 - 1] + v[n / 2]) / 2.0;
        }
    }
}
