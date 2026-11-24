using System;

namespace CadSectionTool.Core
{
    /// <summary>工作台的两种承载方式。Dockable = AutoCAD 原生可停靠面板；Standalone = 独立非模态窗体。</summary>
    public enum WorkbenchHostMode
    {
        Dockable = 0,
        Standalone = 1
    }

    /// <summary>一次承载决策的确定性结果（CAD-free，便于单测与界面状态栏共用）。</summary>
    public sealed class WorkbenchHostDecision
    {
        public WorkbenchHostMode Mode { get; set; }
        public bool Visible { get; set; }
        public string Reason { get; set; }
        public string ModeText { get; set; }
    }

    /// <summary>
    /// V3.17.0 · 工作台承载与布局的唯一 CAD-free 规则集。
    ///
    /// 外部调研结论（本轮实跑检索）：
    /// - Autodesk .NET：自定义工作台应承载于 PaletteSet（可停靠 / 自动隐藏 / 位置持久化），
    ///   而不是 ShowModelessDialog 的独立顶层窗体；后者会脱离 AutoCAD 窗口、不参与停靠。
    /// - Autoloader：.bundle 放在 %APPDATA%\Autodesk\ApplicationPlugins 后由 AutoCAD 启动时扫描，
    ///   LoadOnCommandInvocation 可在首次输入命令时按需加载，无需手工 NETLOAD。
    /// - 生命周期：零文档状态必须隐藏面板，重新打开文档时按隐藏前可见性恢复。
    /// - WinForms：分组用 Anchor 跟随父容器，日志框用 Dock 填充，列头关闭换行，避免高 DPI 下裁切。
    ///
    /// 本类只做确定性判定与尺寸计算；真正的 PaletteSet 创建在 UI/MainPaletteHost.cs。
    /// </summary>
    public static class PaletteHostPolicy
    {
        public const string HostTitle = "剖面工具 · 工作台";
        public const string HostTab = "工作台";

        // V3.20.6：与主工作台弹性布局同步；停靠面板给多大高度，表格与日志就吃满多大。
        public const int MinWidth = 400;
        public const int MinHeight = 810;
        public const int DefaultWidth = 420;
        public const int DefaultHeight = 814;

        public const int GroupMargin = 5;
        public const int GroupTitleHeight = 20;
        public const int LogPadding = 8;

        /// <summary>总开关与创建结果共同决定承载方式；创建失败必须自动回退，不让用户卡在空界面。</summary>
        public static bool UseDockable(bool dockableEnabled, bool creationFailed)
        {
            return dockableEnabled && !creationFailed;
        }

        /// <summary>零文档状态一律隐藏；有文档时沿用隐藏前的可见性。</summary>
        public static bool VisibleForDocument(int documentCount, bool wasVisible)
        {
            if (documentCount <= 0) return false;
            return wasVisible;
        }

        public static WorkbenchHostDecision Decide(
            bool dockableEnabled, bool creationFailed, int documentCount, bool wasVisible)
        {
            bool dockable = UseDockable(dockableEnabled, creationFailed);
            WorkbenchHostMode mode = dockable ? WorkbenchHostMode.Dockable : WorkbenchHostMode.Standalone;
            return new WorkbenchHostDecision
            {
                Mode = mode,
                Visible = VisibleForDocument(documentCount, wasVisible),
                Reason = !dockableEnabled ? "用户关闭可停靠承载"
                       : creationFailed ? "可停靠面板创建失败，自动回退独立窗体"
                       : documentCount <= 0 ? "零文档状态，面板隐藏"
                       : "正常承载",
                ModeText = Describe(mode)
            };
        }

        public static string Describe(WorkbenchHostMode mode)
        {
            return mode == WorkbenchHostMode.Dockable ? "可停靠工作台" : "独立窗口";
        }

        /// <summary>分组宽度跟随客户区，杜绝窗体拉宽后右侧留白。</summary>
        public static int GroupWidth(int clientWidth)
        {
            int w = clientWidth - 2 * GroupMargin;
            return w < 320 ? 320 : w;
        }

        /// <summary>
        /// 预览表 7 列宽：前 6 列固定、末列吃掉剩余宽度。
        /// 与「列头禁止换行 + 短列头」配合，解决中文列头被挤成竖排。
        /// </summary>
        public static int[] ColumnWidths(int gridWidth)
        {
            int[] fixedWidths = { 40,58,58,66,66,52 };
            int sum = 0;
            for (int i = 0; i < fixedWidths.Length; i++) sum += fixedWidths[i];
            // V3.20.2：末列「高程状态」需容纳 "0值高程·来源" 等文案，保底 110px，
            // 旧值 60 在窄面板下被省略号裁掉（用户反馈的"遮盖"）。
            const int LastMin = 110;
            int last = gridWidth - sum;
            if (last < LastMin) last = LastMin;
            // 极窄宽度下固定列也放不下时，整体等比缩小固定列，保证 7 列总和 ≤ gridWidth 不溢出裁切。
            if (sum + last > gridWidth && gridWidth > 0)
            {
                int avail = gridWidth - LastMin; // 末列至少保留 110
                if (avail < sum && avail > 0)
                {
                    double scale = (double)avail / sum;
                    for (int i = 0; i < fixedWidths.Length; i++)
                        fixedWidths[i] = (int)(fixedWidths[i] * scale);
                    sum = 0;
                    foreach (int v in fixedWidths) sum += v;
                    last = gridWidth - sum;
                    if (last < LastMin) last = LastMin;
                }
            }
            int[] widths = new int[7];
            Array.Copy(fixedWidths, widths, fixedWidths.Length);
            widths[6] = last;
            return widths;
        }

        public static string[] GridHeaders()
        {
            return new string[] { "序号", "距离", "高程", "X", "Y", "点类", "高程状态" };
        }

        /// <summary>日志正文可用高度：分组高度去掉标题带与内边距，Dock=Fill 时不再越界。</summary>
        public static int LogBodyHeight(int groupHeight)
        {
            return groupHeight - GroupTitleHeight - LogPadding;
        }

        public static bool LogFits(int groupHeight, int bodyHeight)
        {
            int expected = LogBodyHeight(groupHeight);
            return expected >= 60 && bodyHeight <= expected;
        }
    }
}
