using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using CadSectionTool.Models;

namespace CadSectionTool.Services
{
    /// <summary>
    /// .qptpl 图式模板（V3.2.0）。
    /// 一套字高 / 图层 / 颜色配置可以导出成文件给下一个项目，导入前先校验版本与图式字段；
    /// 版本不兼容或字段损坏时明确报错，不静默套用半套配置。
    /// Build / TryParse 是纯字符串操作，可在不启动 AutoCAD 的情况下单测。
    /// </summary>
    public static class ProfileTemplateService
    {
        public const int TemplateVersion = 1;
        public const string FormatTag = "qptpl";

        public static string Build(ProfileStyleSettings settings)
        {
            if (settings == null) settings = new ProfileStyleSettings();
            string body = SettingsService.Instance.SerializePublic(settings);
            StringBuilder sb = new StringBuilder();
            sb.Append("{\r\n");
            sb.Append("  \"TemplateFormat\": \"").Append(FormatTag).Append("\",\r\n");
            sb.Append("  \"TemplateVersion\": ").Append(TemplateVersion.ToString()).Append(",\r\n");
            sb.Append("  \"TemplateName\": \"").Append(Escape(settings.TemplateName ?? "")).Append("\",\r\n");
            sb.Append("  \"Settings\": ").Append(body.Trim()).Append("\r\n");
            sb.Append("}\r\n");
            return sb.ToString();
        }

        public static bool TryParse(string text, out ProfileStyleSettings settings, out string message)
        {
            settings = null;
            message = "";
            if (string.IsNullOrWhiteSpace(text))
            {
                message = "模板内容为空";
                return false;
            }
            if (text.IndexOf("\"TemplateFormat\"", StringComparison.Ordinal) < 0 ||
                text.IndexOf("\"" + FormatTag + "\"", StringComparison.Ordinal) < 0)
            {
                message = "不是 .qptpl 图式模板（缺少格式标记）";
                return false;
            }

            Match ver = Regex.Match(text, "\"TemplateVersion\"\\s*:\\s*(\\d+)");
            if (!ver.Success)
            {
                message = "模板缺少版本号";
                return false;
            }
            int version;
            if (!int.TryParse(ver.Groups[1].Value, out version) || version > TemplateVersion)
            {
                message = "模板版本 " + ver.Groups[1].Value + " 高于当前程序支持的 " +
                          TemplateVersion.ToString() + "，请先升级程序";
                return false;
            }

            int keyPos = text.IndexOf("\"Settings\"", StringComparison.Ordinal);
            if (keyPos < 0)
            {
                message = "模板缺少 Settings 段";
                return false;
            }
            int open = text.IndexOf('{', keyPos);
            if (open < 0)
            {
                message = "Settings 段不是合法对象";
                return false;
            }
            int depth = 0;
            int close = -1;
            for (int i = open; i < text.Length; i++)
            {
                if (text[i] == '{') depth++;
                else if (text[i] == '}')
                {
                    depth--;
                    if (depth == 0) { close = i; break; }
                }
            }
            if (close <= open)
            {
                message = "Settings 段括号不完整";
                return false;
            }

            string body = text.Substring(open, close - open + 1);
            try
            {
                ProfileStyleSettings parsed = SettingsService.Instance.ParsePublic(body);
                string reason;
                if (!parsed.ValidateStyle(out reason))
                {
                    message = "模板图式校验失败：" + reason;
                    return false;
                }
                settings = parsed;
                message = "模板解析成功（版本 " + version.ToString() + "）";
                return true;
            }
            catch (System.Exception ex)
            {
                message = "模板解析异常：" + ex.Message;
                return false;
            }
        }

        public static bool Export(string path, ProfileStyleSettings settings, out string message)
        {
            message = "";
            try
            {
                string reason = "";
                if (settings == null || !settings.ValidateStyle(out reason))
                {
                    message = "导出前图式校验失败：" + reason;
                    return false;
                }
                File.WriteAllText(path, Build(settings), new UTF8Encoding(true));
                message = "图式模板已导出：" + path;
                return true;
            }
            catch (System.Exception ex)
            {
                message = CadSectionTool.Core.UiNoticeText.ExportFailedFor(ex.Message);
                return false;
            }
        }

        public static bool Import(string path, out ProfileStyleSettings settings, out string message)
        {
            settings = null;
            message = "";
            try
            {
                if (!File.Exists(path))
                {
                    message = "模板文件不存在：" + path;
                    return false;
                }
                return TryParse(File.ReadAllText(path, Encoding.UTF8), out settings, out message);
            }
            catch (System.Exception ex)
            {
                message = "读取模板失败：" + ex.Message;
                return false;
            }
        }

        private static string Escape(string s)
        {
            return (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");
        }
    }
}
