using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace CadSectionTool.Core
{
    /// <summary>V3.42.0 · 一条 CSV 记录：字段数组 + 该记录在原文中的起始物理行号（1-based）。</summary>
    public sealed class CsvRecord
    {
        public string[] Fields { get; set; }
        /// <summary>记录起始行号（1-based，含引号内换行的物理行）。</summary>
        public int StartLine { get; set; }
    }

    /// <summary>
    /// V3.42.0 · 统一 RFC4180 CSV 编解码（CAD-free 纯函数，可单测）。
    /// 解析：支持引号内 CR/LF、双引号转义、未闭合引号校验、返回记录起始行号。
    /// 写入：逗号 / 引号 / CR/LF / 首尾空白均引号包裹；危险公式前缀（= + - @ TAB）前置制表符。
    /// 数值：一律 InvariantCulture，避免 de-DE 等小数逗号文化拆列。
    /// </summary>
    public static class CsvCodec
    {
        /// <summary>
        /// 解析 CSV 全文。返回记录列表；errors 收集未闭合引号等结构错误。
        /// 空行会被跳过（不产生记录）。记录起始行号按物理行计。
        /// </summary>
        public static List<CsvRecord> Parse(string text, out List<string> errors)
        {
            errors = new List<string>();
            var records = new List<CsvRecord>();
            if (string.IsNullOrEmpty(text)) return records;
            if (string.IsNullOrWhiteSpace(text))
            {
                errors.Add("文件为空或只有空白");
                return records;
            }

            string s = text;
            if (s.Length > 0 && s[0] == '\uFEFF') s = s.Substring(1);

            var fields = new List<string>();
            var cur = new StringBuilder();
            int line = 1;
            int recordStart = 1;
            bool inQuotes = false;
            bool fieldStarted = false;

            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (inQuotes)
                {
                    if (c == '"')
                    {
                        if (i + 1 < s.Length && s[i + 1] == '"')
                        {
                            cur.Append('"');
                            i++;
                        }
                        else
                        {
                            inQuotes = false;
                        }
                    }
                    else
                    {
                        cur.Append(c);
                        if (c == '\n') line++;
                    }
                    continue;
                }

                if (c == '"' && !fieldStarted && cur.Length == 0)
                {
                    inQuotes = true;
                    fieldStarted = true;
                }
                else if (c == ',')
                {
                    fields.Add(cur.ToString());
                    cur.Length = 0;
                    fieldStarted = false;
                }
                else if (c == '\r' || c == '\n')
                {
                    // 记录边界：先落地当前行（空行除外）。
                    if (fieldStarted || cur.Length > 0 || fields.Count > 0)
                    {
                        fields.Add(cur.ToString());
                        records.Add(new CsvRecord
                        {
                            Fields = fields.ToArray(),
                            StartLine = recordStart
                        });
                        fields.Clear();
                    }
                    cur.Length = 0;
                    fieldStarted = false;
                    if (c == '\r' && i + 1 < s.Length && s[i + 1] == '\n') i++;
                    line++;
                    recordStart = line;
                }
                else
                {
                    cur.Append(c);
                    fieldStarted = true;
                }
            }

            if (inQuotes)
                errors.Add("第 " + recordStart.ToString(CultureInfo.InvariantCulture) + " 行起存在未闭合引号");

            // 末行无换行符也要落地。
            if (fieldStarted || cur.Length > 0 || fields.Count > 0)
            {
                fields.Add(cur.ToString());
                records.Add(new CsvRecord
                {
                    Fields = fields.ToArray(),
                    StartLine = recordStart
                });
            }
            return records;
        }

        /// <summary>
        /// 安全写入单个文本字段：危险首字符前置制表符；含逗号/引号/CR/LF/首尾空白则引号包裹；
        /// 内嵌双引号转义为两个双引号。导入端 <see cref="Unescape"/> 去防护。
        /// </summary>
        public static string Escape(string field)
        {
            string s = field ?? "";
            if (s.Length > 0 && (s[0] == '=' || s[0] == '+' || s[0] == '-' ||
                                 s[0] == '@' || s[0] == '\t' || s[0] == '\r' || s[0] == '\n'))
                s = "\t" + s;

            bool needQuote = s.IndexOf(',') >= 0 || s.IndexOf('"') >= 0 ||
                             s.IndexOf('\r') >= 0 || s.IndexOf('\n') >= 0 ||
                             (s.Length > 0 && char.IsWhiteSpace(s[0])) ||
                             (s.Length > 0 && char.IsWhiteSpace(s[s.Length - 1]));
            if (needQuote)
                return "\"" + s.Replace("\"", "\"\"") + "\"";
            return s;
        }

        /// <summary>导入端去掉 Escape 的前置制表符防护（仅当首字符是 TAB 且后接危险首字符）。</summary>
        public static string Unescape(string field)
        {
            string s = field ?? "";
            if (s.Length >= 2 && s[0] == '\t' &&
                (s[1] == '=' || s[1] == '+' || s[1] == '-' || s[1] == '@'))
                return s.Substring(1);
            return s;
        }

        /// <summary>机器数值：固定小数位 + InvariantCulture（不受区域小数逗号影响）。</summary>
        public static string Num(double value, int decimals)
        {
            if (decimals < 0) decimals = 0;
            if (decimals > 6) decimals = 6;
            return value.ToString("F" + decimals.ToString(CultureInfo.InvariantCulture),
                                  CultureInfo.InvariantCulture);
        }
    }
}
