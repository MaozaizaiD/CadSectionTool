using System;
using System.Threading;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.Windows;
using System.Windows.Input;

namespace CadSectionTool.Core
{
    /// <summary>
    /// P1 · "剖面工具" Ribbon 选项卡。
    /// 只做入口集成：按钮把命令字符串交给 AutoCAD 命令行，业务逻辑一行都不复制。
    /// 任何版本拿不到 Ribbon 控件时静默跳过，工作台 / 命令入口完全不受影响。
    /// </summary>
    public static class RibbonIntegration
    {
        private static int _installGuard;
        private static EventHandler _idleHandler;

        public static void TryInstall()
        {
            if (Interlocked.Exchange(ref _installGuard, 1) != 0) return;
            try
            {
                RibbonControl ribbon = ComponentManager.Ribbon;
                if (ribbon != null)
                {
                    Install(ribbon);
                    return;
                }
                // 加载早期 Ribbon 尚未创建：挂一次 Idle 重试，成功 / 失败都立即退订。
                _idleHandler = (s, e) =>
                {
                    try
                    {
                        RibbonControl r = ComponentManager.Ribbon;
                        if (r == null) return;
                        Install(r);
                        Application.Idle -= _idleHandler;
                        _idleHandler = null;
                    }
                    catch (Exception ex) { Utils.Logger.Debug("Ribbon 延迟安装跳过：" + ex.Message); }
                };
                Application.Idle += _idleHandler;
            }
            catch (Exception ex)
            {
                Utils.Logger.Debug("Ribbon 安装跳过：" + ex.Message);
            }
        }

        public static void Shutdown()
        {
            try
            {
                if (_idleHandler != null) Application.Idle -= _idleHandler;
            }
            catch (Exception ex) { Utils.Logger.Debug("退订 Ribbon Idle 钩子：" + ex.Message); }
            _idleHandler = null;
            Interlocked.Exchange(ref _installGuard, 0);
        }

        /// <summary>返回 true 表示本次确实新建了选项卡；已存在时不重复添加。</summary>
        public static bool Install(RibbonControl ribbon)
        {
            if (ribbon == null || !RibbonSpec.Validate()) return false;
            foreach (RibbonTab tab in ribbon.Tabs)
                if (string.Equals(tab.Id, RibbonSpec.TabId, StringComparison.OrdinalIgnoreCase)) return false;

            RibbonTab newTab = new RibbonTab();
            newTab.Id = RibbonSpec.TabId;
            newTab.Title = RibbonSpec.TabTitle;

            RibbonPanel panel = new RibbonPanel();
            RibbonPanelSource source = new RibbonPanelSource();
            source.Title = RibbonSpec.PanelTitle;
            panel.Source = source;

            foreach (RibbonItemSpec spec in RibbonSpec.Items)
            {
                RibbonButton btn = new RibbonButton();
                btn.Id = "Cmd_" + spec.Command;
                btn.Text = spec.Text;
                btn.ShowText = true;
                btn.Size = RibbonItemSize.Standard;
                btn.Description = spec.Description;
                btn.CommandHandler = new CommandHandler(spec.Command);
                source.Items.Add(btn);
            }

            newTab.Panels.Add(panel);
            ribbon.Tabs.Add(newTab);
            Utils.Logger.Info("Ribbon 选项卡已安装：" + RibbonSpec.TabTitle +
                              "（" + RibbonSpec.Items.Length + " 按钮）");
            return true;
        }

        /// <summary>RibbonButton.CommandHandler 的标准 ICommand 实现：不捕获任何窗体状态。</summary>
        private sealed class CommandHandler : ICommand
        {
            private readonly string _command;

            public CommandHandler(string command) { _command = command; }

            // 常驻可用命令：事件无需触发，显式空访问器避免 CS0067 警告。
            public event EventHandler CanExecuteChanged { add { } remove { } }

            public bool CanExecute(object parameter) { return true; }

            public void Execute(object parameter) { Send(_command); }
        }

        private static void Send(string command)
        {
            try
            {
                Document doc = Application.DocumentManager.MdiActiveDocument;
                if (doc == null) return;
                // A1 · 统一经 CommandDispatch 加 "._" 全局前缀，防用户重定义命令劫持。
                string send = CommandDispatch.NormalizeForSend(command);
                if (send.Length == 0) return;
                doc.SendStringToExecute(send + " ", true, false, false);
            }
            catch (Exception ex) { Utils.Logger.Error("Ribbon 命令下发失败：" + command, ex); }
        }
    }
}
