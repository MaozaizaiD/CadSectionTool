using System;
using System.Diagnostics;
using System.Reflection;
using CadSectionTool.Core;

namespace CadSectionTool.Utils
{
    /// <summary>
    /// P0-2 · 打开随包 HTML 手册的本地启动器。
    /// 只走本机 file:// 地址，不访问网络；找不到手册时写日志并返回 false，不弹模态框。
    /// </summary>
    public static class HelpLauncher
    {
        /// <summary>打开主题；topic 可为命令名或 toc / cmd / faq 三个总览锚点。</summary>
        public static bool Open(string topic)
        {
            string path;
            if (!HelpTopics.TryResolveManual(Assembly.GetExecutingAssembly().Location, out path))
            {
                Logger.Warning("未找到随包帮助手册，请检查 bundle/Help/用户手册.html。");
                return false;
            }
            string url;
            if (!HelpTopics.TryBuildUrl(path, topic, out url))
            {
                Logger.Warning("帮助主题无效：" + (topic ?? "<空>"));
                return false;
            }
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(url);
                psi.UseShellExecute = true;
                Process.Start(psi);
                Logger.Info("已打开帮助：" + topic);
                return true;
            }
            catch (Exception ex)
            {
                Logger.Error("打开帮助失败：" + topic, ex);
                return false;
            }
        }
    }
}
