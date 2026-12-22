using System;
using System.Security.Cryptography;
using System.Text;

namespace CadSectionTool.Core
{
    /// <summary>
    /// 审计 CSV 文本净化纯函数（CAD-free）。
    /// 公式注入防护 / Handle 十六进制化 / 脱敏哈希与坐标粗网格。
    /// </summary>
    public static class CassCsvText
    {
        /// <summary>
        /// A5 · CSV 字段统一双引号包裹；危险首字符（= + - @ TAB CR）在引号内前置制表符，
        /// 避免 Excel 重存后丢掉单引号又把内容当公式执行。内嵌换行替换空格，双引号转义。
        /// </summary>
        public static string Sanitize(string text)
        {
            if (string.IsNullOrEmpty(text)) return "\"\"";
            string s = text.Replace("\r", " ").Replace("\n", " ");
            if (s.Length > 0 && (s[0] == '=' || s[0] == '+' || s[0] == '-' || s[0] == '@' ||
                                s[0] == '\t' || s[0] == '\r'))
                s = "\t" + s;
            s = s.Replace("\"", "\"\"");
            return "\"" + s + "\"";
        }

        /// <summary>只保留十六进制字符（Handle 规范化 + 防注入）。</summary>
        public static string SanitizeHandle(string handle)
        {
            if (string.IsNullOrEmpty(handle)) return "";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < handle.Length; i++)
                if (Uri.IsHexDigit(handle[i])) sb.Append(handle[i]);
            return sb.ToString();
        }

        /// <summary>SHA-256 前 4 字节转 8 位小写十六进制，前缀 h，共 9 字符。</summary>
        public static string SafeHash(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            try
            {
                using (SHA256 sha = SHA256.Create())
                {
                    byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(text));
                    StringBuilder sb = new StringBuilder();
                    for (int i = 0; i < 4; i++) sb.Append(hash[i].ToString("x2"));
                    return "h" + sb.ToString();
                }
            }
            catch { return "h00000000"; }
        }

        /// <summary>A4 · 每次导出生成一次 4 字节随机盐（8 位小写十六进制）。</summary>
        public static string NewSalt()
        {
            try
            {
                byte[] bytes = new byte[4];
                using (RandomNumberGenerator rng = RandomNumberGenerator.Create())
                {
                    rng.GetBytes(bytes);
                }
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < bytes.Length; i++) sb.Append(bytes[i].ToString("x2"));
                return sb.ToString();
            }
            catch { return "00000000"; }
        }

        /// <summary>
        /// A4 · 带盐哈希：返回 h + 8 位盐 + 8 位摘要。同一原文在不同批次产生不同哈希，
        /// 无法用有限坐标值域的彩虹表反推；盐随哈希一起写出，便于同批次内比对。
        /// </summary>
        public static string SafeHashSalted(string text, string salt)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string s = string.IsNullOrEmpty(salt) ? text : salt + "|" + text;
            string prefix = "h" + (salt ?? "");
            try
            {
                using (SHA256 sha = SHA256.Create())
                {
                    byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(s));
                    StringBuilder sb = new StringBuilder(prefix);
                    for (int i = 0; i < 4; i++) sb.Append(hash[i].ToString("x2"));
                    return sb.ToString();
                }
            }
            catch { return prefix + "00000000"; }
        }

        /// <summary>
        /// 脱敏注记文字：从任意文本中提取首个数值，保留负号与一个小数点。
        /// 负号只有在紧跟数字时才算数值符号；正号统一去掉，避免 CSV 首字符成为公式标记。
        /// 例："H=-12.3m" → "-12.3"；"1.2.3" → "1.2"；"abc" → ""。
        /// </summary>
        public static string NumericOnly(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            int start = -1;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c >= '0' && c <= '9') { start = i; break; }
                if ((c == '-' || c == '+') && i + 1 < text.Length &&
                    text[i + 1] >= '0' && text[i + 1] <= '9') { start = i; break; }
            }
            if (start < 0) return "";
            StringBuilder sb = new StringBuilder();
            if (text[start] == '-') sb.Append('-');
            int i2 = start + ((text[start] == '-' || text[start] == '+') ? 1 : 0);
            bool dot = false;
            for (; i2 < text.Length; i2++)
            {
                char c = text[i2];
                if (c >= '0' && c <= '9') sb.Append(c);
                else if (c == '.' && !dot) { sb.Append(c); dot = true; }
                else break;
            }
            if (sb.Length == 0 || (sb.Length == 1 && sb[0] == '-')) return "";
            return sb.ToString();
        }

        /// <summary>
        /// 旧脱敏坐标：按 0.001 图面单位网格取整（保留旧行为与旧 CSV 兼容）。
        /// 注意：图面单位若为米，此网格仅毫米级，不构成有效脱敏；新导出请用 <see cref="RoundGridMeters"/>。
        /// </summary>
        public static string RoundGrid(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return "";
            double grid = 0.001;
            double rounded = Math.Round(value / grid) * grid;
            return rounded.ToString("F3", System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// V3.42.0/I-09 · 米制坐标脱敏：按明确的粗网格（默认 10m）取整，返回整数米字符串。
        /// 对本项目的 CGCS2000 第36带坐标（东坐标 365xxxxxx 米）直接按米取整，
        /// 误差上限为半个网格，可从网格参数推算，不再把图面单位误当经纬度。
        /// </summary>
        public static string RoundGridMeters(double value, double gridMeters = 10.0)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return "";
            if (gridMeters <= 0 || double.IsNaN(gridMeters) || double.IsInfinity(gridMeters)) gridMeters = 10.0;
            double rounded = Math.Round(value / gridMeters) * gridMeters;
            return Math.Round(rounded).ToString("F0", System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// V3.42.0/I-09 · 强匿名假名：HMAC-SHA256（盐作密钥）全 32 字节，64 位十六进制。
        /// 与仅取前 4 字节、明文拼盐的 <see cref="SafeHashSalted"/> 不同，适合需要匿名化保证的场景；
        /// 盐不随摘要明文写出时应另行保存，避免泄漏。
        /// </summary>
        public static string StrongPseudonym(string text, string salt)
        {
            if (string.IsNullOrEmpty(text)) return "";
            try
            {
                byte[] key = Encoding.UTF8.GetBytes(string.IsNullOrEmpty(salt) ? "cadpm" : salt);
                using (var hmac = new HMACSHA256(key))
                {
                    byte[] hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(text));
                    StringBuilder sb = new StringBuilder(64);
                    for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
                    return sb.ToString();
                }
            }
            catch { return new string('0', 64); }
        }

        public static string F4(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return "";
            return value.ToString("F4", System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
