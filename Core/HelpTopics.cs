using System;
using System.IO;

namespace CadSectionTool.Core
{
    /// <summary>
    /// P0-2 · 帮助主题纯函数（CAD-free）。
    /// PackageContents.xml 的 HelpTopic、手册锚点、面板 F1 与帮助按钮共用这里的口径，
    /// 避免"命令表写了一个主题、HTML 里却没有对应锚点"的漂移。
    /// </summary>
    public static class HelpTopics
    {
        public const string ManualFileName = "用户手册.html";
        public const string ManualRelativePath = "Help/用户手册.html";
        public const string FallbackTopic = "cmd_QPPAL";

        /// <summary>命令 -> 手册锚点。大小写统一，便于 XML / HTML / C# 三处逐字核对。</summary>
        public static string Anchor(string command)
        {
            if (string.IsNullOrEmpty(command)) return FallbackTopic;
            return "cmd_" + command.ToUpperInvariant();
        }

        /// <summary>该命令是否应出现在发布帮助中（排除仅 DEBUG 注册的命令）。</summary>
        public static bool IsPublished(string command)
        {
            return CommandCatalog.Contains(command) && !CommandCatalog.IsDebugOnly(command);
        }

        /// <summary>发布命令帮助主题清单，顺序与 CommandCatalog.ReleaseVisible 一致。</summary>
        public static string[] PublishedAnchors()
        {
            string[] cmds = CommandCatalog.ReleaseVisible();
            string[] result = new string[cmds.Length];
            for (int i = 0; i < cmds.Length; i++) result[i] = Anchor(cmds[i]);
            return result;
        }

        /// <summary>面板控件名 -> 上下文帮助主题；没把握时回落到主面板主题，绝不打开空白页。</summary>
        public static string TopicForControl(string controlName)
        {
            if (string.IsNullOrEmpty(controlName)) return FallbackTopic;
            string n = controlName.ToLowerInvariant();
            // V3.61.0 / F06：主面板【预览】按钮（btnPreview）打开的是预览窗，
            // 与 QPREV（反转剖面方向）无关；含 preview 的控件统一回落到主面板主题 cmd_QPPAL。
            // QPREV 的帮助由命令行 HelpTopic 走 Anchor("QPREV") 正确进入。
            if (n.Contains("export") || n.Contains("csv")) return Anchor("QPEXPORT");
            if (n.Contains("import")) return Anchor("QPIMPORT");
            if (n.Contains("batch")) return Anchor("QPBATCH");
            if (n.Contains("geolog") || n.Contains("borehole") || n.Contains("sample")) return Anchor("QPPAL");
            if (n.Contains("settings") || n.Contains("scale") || n.Contains("ruler") || n.Contains("tuning")) return Anchor("QPS");
            if (n.Contains("diag")) return Anchor("QPDIAG");
            if (n.Contains("style")) return Anchor("QPSTYLE");
            if (n.Contains("sheet")) return Anchor("QPSHEET");
            return FallbackTopic;
        }

        /// <summary>
        /// 从已加载 DLL 反推 bundle 里的手册绝对路径。
        /// 典型布局：bundle/Contents/Resources/CadSectionTool.dll -> bundle/Help/用户手册.html。
        /// </summary>
        public static bool TryResolveManual(string assemblyLocation, out string path)
        {
            path = "";
            if (string.IsNullOrEmpty(assemblyLocation)) return false;
            try
            {
                string dir = Path.GetDirectoryName(assemblyLocation);
                if (string.IsNullOrEmpty(dir)) return false;
                DirectoryInfo d = new DirectoryInfo(dir);
                for (int i = 0; i < 4 && d != null; i++, d = d.Parent)
                {
                    string candidate = Path.Combine(d.FullName, "Help", ManualFileName);
                    if (File.Exists(candidate)) { path = candidate; return true; }
                }
                return false;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>本机文件 -> file:// URL（含主题锚点），不引入任何在线地址。</summary>
        public static bool TryBuildUrl(string manualPath, string topic, out string url)
        {
            url = "";
            try
            {
                if (string.IsNullOrEmpty(manualPath) || !File.Exists(manualPath)) return false;
                Uri uri = new Uri(Path.GetFullPath(manualPath), UriKind.Absolute);
                string anchor = IsPublished(topic) || topic == "toc" || topic == "faq" || topic == "cmd"
                    ? (topic == "toc" || topic == "faq" || topic == "cmd" ? topic : Anchor(topic))
                    : FallbackTopic;
                url = uri.AbsoluteUri + "#" + anchor;
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
