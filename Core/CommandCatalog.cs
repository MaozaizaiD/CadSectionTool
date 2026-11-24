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
            "QPGEN", "QPREV", "QPEDIT", "QPEXPORT", "QPIMPORT", "QPLEN",
            "QPBATCH", "QPSHEET", "QPCHECK", "QPREBUILD", "QPSTYLE", "QPS"
        };

        public static readonly string[] Diagnostic =
        {
            "QPDIAG", "QPTOOL", "QPTST", "QPTEST", "QPFULLTEST", "QPDEBUG", "TestTrans"
        };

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

        public static bool Contains(string command)
        {
            if (string.IsNullOrEmpty(command)) return false;
            foreach (string c in All)
                if (string.Equals(c, command, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public static string DailyLine()
        {
            return "日常入口：" + string.Join(" / ", Daily) +
                   "（均打开同一主工作台）；QPS 打开参数设置；QPDIAG 打开诊断面板；" +
                   "面板工具行【地质】打开产状 / 钻孔 / 分层 / 样品工具箱";
        }

        public static string HelpText()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("===== 剖面工具使用说明（按角色分组）=====\r\n");
            sb.Append("新手五步：①选线（【选择剖面线】或【逐点拾取折线】）→ ②自动采集 → " +
                      "③【预览】确认折线与 0 高程处理 → ④【生成剖面】并点取插入点 → " +
                      "⑤【编辑数据】/【导出】/【统计】做后处理\r\n");
            sb.Append("面板底部状态栏实时显示当前步骤；未选线时后处理按钮保持锁定。\r\n");
            sb.Append("完整图文步骤见插件 Help\\用户手册.html（含实例窗口截图）。\r\n\r\n");
            sb.Append("【日常】").Append(string.Join("  ", Daily)).Append("\r\n");
            sb.Append("        QP / QPM / PM / SectionTool 都是 QPPAL 主面板的别名，命令只负责打开工作台，不再在命令行选线。\r\n");
            sb.Append("【数据与出图】").Append(string.Join("  ", Data)).Append("\r\n");
            sb.Append("【诊断】").Append(string.Join("  ", Diagnostic)).Append("\r\n");
            sb.Append("        QPTOOL 为 QPDIAG 的兼容别名；诊断面板只读，参数统一在【更多设置...】中修改。\r\n\r\n");
            sb.Append("面板内可点控件：").Append(string.Join(" / ", PanelActions)).Append("。\r\n");
            sb.Append("        【地质】= 产状 / 视倾角、钻孔 / 分层、样品 / 品位、显示 / 外推 / 图例四页签；\r\n");
            sb.Append("        【0 高程点处理下拉】决定缺测点按忽略 / 地质点 / 地形点 / 平峒点中的哪一种入折线。\r\n");
            sb.Append("设置保存后状态栏会提示重新出图；出图前自动跑一次轻量体检，正常数据不弹窗。\r\n");
            return sb.ToString();
        }
    }
}
