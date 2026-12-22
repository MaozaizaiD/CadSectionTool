using System;
using System.Collections.Generic;
using System.Text;

namespace CadSectionTool.Core
{
    /// <summary>
    /// B2 · 命令角色目录（CAD-free）。
    /// 旧版把 23 条全局命令平铺在帮助文本里，日常命令与测试命令混在一起；
    /// 这里把唯一清单收敛成纯函数目录，主面板帮助、加载提示、诊断面板共用同一份，
    /// 避免"帮助里写了、代码里改了"再次漂移。
    /// </summary>
    public static class CommandCatalog
    {
        public static readonly string[] Daily = { "QPPAL", "QP", "QPM", "PM", "SectionTool" };

        public static readonly string[] Data =
        {
            "QPGEN", "QPGENA", "QPREV", "QPEDIT", "QPEXPORT", "QPIMPORT", "QPLEN",
            "QPBATCH", "QPSHEET", "QPCHECK", "QPREBUILD", "QPSTYLE", "QPS"
        };

        public static readonly string[] Diagnostic =
        {
            "QPDIAG", "QPTOOL", "QPTST", "QPTEST", "QPFULLTEST", "QPDEBUG", "TestTrans"
        };

        // M6 · 仅 DEBUG 编译才注册的命令。All 仍保留全量（源码 CommandMethod 逐条一致、
        // QPTST 自检口径不变），但面向用户的帮助文本必须过滤掉它们，否则 Release 版
        // 帮助宣称 QPTEST / QPFULLTEST 有效，用户输入后却得到「未知命令」。
        public static readonly string[] DebugOnly = { "QPTEST", "QPFULLTEST" };

        public static readonly string[] All;

        static CommandCatalog()
        {
            List<string> all = new List<string>();
            all.AddRange(Daily);
            all.AddRange(Data);
            all.AddRange(Diagnostic);
            All = all.ToArray();
        }

        public static bool IsDiagnostic(string command)
        {
            if (string.IsNullOrEmpty(command)) return false;
            foreach (string c in Diagnostic)
                if (string.Equals(c, command, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>M6 · 该命令是否只在 DEBUG 编译中注册（Release 帮助不应列出）。</summary>
        public static bool IsDebugOnly(string command)
        {
            if (string.IsNullOrEmpty(command)) return false;
            foreach (string c in DebugOnly)
                if (string.Equals(c, command, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>M6 · 面向用户的发布口径命令清单：过滤掉仅 DEBUG 注册的命令。</summary>
        public static string[] ReleaseVisible()
        {
            System.Collections.Generic.List<string> list =
                new System.Collections.Generic.List<string>();
            foreach (string c in All)
                if (!IsDebugOnly(c)) list.Add(c);
            return list.ToArray();
        }

        /// <summary>M6 · 诊断组里发布版可见的命令（帮助文本用）。</summary>
        public static string[] DiagnosticRelease()
        {
            System.Collections.Generic.List<string> list =
                new System.Collections.Generic.List<string>();
            foreach (string c in Diagnostic)
                if (!IsDebugOnly(c)) list.Add(c);
            return list.ToArray();
        }

        /// <summary>
        /// R2 · 角色视图分层：新手视图只展示日常 5 条，诊断/测试命令不进入新手视图。
        /// 只改可见性，不增删命令字符串，保护现有脚本与肌肉记忆。
        /// </summary>
        public static bool IsNoviceVisible(string command)
        {
            if (string.IsNullOrEmpty(command)) return false;
            foreach (string c in Daily)
                if (string.Equals(c, command, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public static string ViewTier(string command)
        {
            if (IsNoviceVisible(command)) return "新手";
            if (IsDiagnostic(command)) return "专家/诊断";
            return Contains(command) ? "日常进阶" : "未知";
        }

        /// <summary>
        /// V3.28.1 · 主工作台可点控件清单（唯一真源）。
        /// 旧帮助只列了 11 个旧版动作，漏掉 V3.26.0 起唯一的地质入口「地质」、
        /// 「采集选项...」、0 高程模式与参数速调；新手照旧帮助在界面上找不到对应按钮。
        /// 面板帮助、QPTST 自检与《操作手册》都从这里取，避免再度漂移。
        /// </summary>
        public static readonly string[] PanelActions =
        {
            "选择剖面线", "未画剖面线？在图上逐点拾取折线（原 QPM）", "编辑数据", "生成剖面",
            "参数速调", "更多设置...", "采集选项...", "0 高程点处理下拉",
            "预览", "反向", "导出", "统计", "重置数据", "使用帮助", "地质"
        };

        /// <summary>P0-3 · 唯一主入口：文档、帮助与 Ribbon 只教这一条。</summary>
        public const string PrimaryCommand = "QPPAL";

        /// <summary>P0-3 · 兼容别名 -> 主命令。不删命令，只收敛对外口径。</summary>
        public static string PrimaryOf(string command)
        {
            if (string.IsNullOrEmpty(command)) return command;
            if (string.Equals(command, "QP", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(command, "QPM", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(command, "PM", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(command, "SectionTool", StringComparison.OrdinalIgnoreCase)) return "QPPAL";
            if (string.Equals(command, "QPTOOL", StringComparison.OrdinalIgnoreCase)) return "QPDIAG";
            if (string.Equals(command, "QPGENA", StringComparison.OrdinalIgnoreCase)) return "QPGEN";
            return command;
        }

        public static bool IsAlias(string command)
        {
            return !string.Equals(command, PrimaryOf(command), StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>用户可见写法：别名显示"主命令（兼容别名 X）"。</summary>
        public static string UsageName(string command)
        {
            string primary = PrimaryOf(command);
            return IsAlias(command)
                ? primary + "（兼容别名 " + command + "）"
                : command;
        }

        public static bool Contains(string command)
        {
            if (string.IsNullOrEmpty(command)) return false;
            foreach (string c in All)
                if (string.Equals(c, command, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public static string DailyLine()
        {
            return "日常入口：" + PrimaryCommand + "（唯一主入口；QP / QPM / PM / SectionTool 为兼容别名，均打开同一主工作台）；" +
                   "QPS 打开参数设置；QPDIAG 打开诊断面板；" +
                   "面板工具行【地质】打开产状 / 钻孔 / 分层 / 样品工具箱";
        }

        public static string HelpText()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("===== 剖面工具使用说明（按角色分组）=====\r\n");
            sb.Append("新手五步：①选线（【选择剖面线】或【逐点拾取折线】）→ ②自动采集 → " +
                      "③【预览】确认折线与 0 高程处理 → ④【生成剖面】手动指定插入位置 → " +
                      "⑤【编辑数据】/【导出】/【统计】做后处理\r\n");
            sb.Append("R2 角色视图：新手只记【日常】唯一主入口 QPPAL；诊断/测试命令仅在【诊断】视图出现。" +
                      "想免去拾取时到【更多设置→采集参数】勾选视图中心自动落点。\r\n");
            sb.Append("面板底部状态栏实时显示当前步骤；未选线时后处理按钮保持锁定。\r\n");
            sb.Append("完整图文步骤见插件 Help\\用户手册.html（含实例窗口截图）。\r\n\r\n");
            sb.Append("【日常】只需记住 ").Append(PrimaryCommand)
              .Append("（兼容别名：QP / QPM / PM / SectionTool），命令只负责打开工作台，不再在命令行选线。\r\n");
            sb.Append("        历史脚本仍可用 ").Append(string.Join(" / ", Daily))
              .Append("；它们全部落到同一工作台，不要在新文档里并列推荐。\r\n");
            sb.Append("【数据与出图】").Append(string.Join("  ", Data)).Append("\r\n");
            // M6 · 帮助只列发布版真实存在的命令；QPTEST / QPFULLTEST 仅 DEBUG 编译注册，不列出。
            sb.Append("【诊断】").Append(string.Join("  ", DiagnosticRelease())).Append("\r\n");
            sb.Append("        QPTOOL 为 QPDIAG 的兼容别名；诊断面板只读，参数统一在【更多设置...】中修改。\r\n\r\n");
            sb.Append("面板内可点控件：").Append(string.Join(" / ", PanelActions)).Append("。\r\n");
            sb.Append("        【地质】= 产状 / 视倾角、钻孔 / 分层、样品 / 品位、显示 / 外推 / 图例四页签；\r\n");
            sb.Append("        【0 高程点处理下拉】决定缺测点按忽略 / 地质点 / 地形点 / 平峒点中的哪一种入折线。\r\n");
            sb.Append("设置保存后状态栏会提示重新出图；出图前自动跑一次轻量体检，正常数据不弹窗。\r\n");
            return sb.ToString();
        }
    }
}
