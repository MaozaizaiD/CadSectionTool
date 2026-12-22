using System;

namespace CadSectionTool.Core
{
    /// <summary>
    /// P1 · Ribbon 入口的 CAD-free 单一真源。
    /// 按钮只发命令字符串（SendStringToExecute），不直接调业务方法，保证
    /// Ribbon / 面板 / 命令行三条入口走同一条命令链。
    /// </summary>
    public sealed class RibbonItemSpec
    {
        public string Command { get; set; }
        public string Text { get; set; }
        public string Description { get; set; }

        public RibbonItemSpec(string command, string text, string description)
        {
            Command = command;
            Text = text;
            Description = description;
        }
    }

    public static class RibbonSpec
    {
        public const string TabId = "CadSectionTool";
        public const string TabTitle = "剖面工具";
        public const string PanelTitle = "常用";

        public static readonly RibbonItemSpec[] Items =
        {
            new RibbonItemSpec("QPPAL", "主工作台", "打开唯一主工作台（选线 / 采集 / 编辑 / 预览 / 出图）"),
            new RibbonItemSpec("QPGEN", "生成剖面", "按当前数据生成剖面图"),
            new RibbonItemSpec("QPREV", "反向", "反转当前剖面方向"),
            new RibbonItemSpec("QPEDIT", "编辑数据", "编辑剖面数据点"),
            new RibbonItemSpec("QPEXPORT", "导出", "导出剖面点 CSV"),
            new RibbonItemSpec("QPBATCH", "批量", "批量切剖面"),
            new RibbonItemSpec("QPDIAG", "诊断", "只读诊断面板"),
            new RibbonItemSpec("QPSTYLE", "图式", "图式模板导入 / 导出 / 恢复默认")
        };

        /// <summary>按钮清单是否合法：非空、命令唯一、全部为已发布命令且可点文字齐全。</summary>
        public static bool Validate()
        {
            if (Items == null || Items.Length < 6) return false;
            for (int i = 0; i < Items.Length; i++)
            {
                RibbonItemSpec it = Items[i];
                if (it == null || string.IsNullOrEmpty(it.Command) || string.IsNullOrEmpty(it.Text) ||
                    string.IsNullOrEmpty(it.Description)) return false;
                if (!CommandCatalog.Contains(it.Command) || CommandCatalog.IsDebugOnly(it.Command)) return false;
                for (int j = 0; j < i; j++)
                    if (string.Equals(Items[j].Command, it.Command, StringComparison.OrdinalIgnoreCase)) return false;
            }
            return true;
        }
    }
}
