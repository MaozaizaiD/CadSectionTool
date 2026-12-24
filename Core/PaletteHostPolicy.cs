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

        // C08 · 受控重试：一次失败不再永久锁死本会话，但重试必须有上限，避免反复崩溃。
        public const int DefaultMaxCreationRetries = 3;
        public const long DefaultRetryWindowTicks = 30 * TimeSpan.TicksPerSecond;

        /// <summary>
        /// 显式打开工作台（QPPAL）时是否允许清除失败标记再试一次。
        /// - failures 已达上限：不再重试（返回 false）；
        /// - 两次尝试间隔小于窗口：不重试，避免连续命令风暴；
        /// - 否则允许重试。纯函数，便于单测覆盖三种分支。
        /// </summary>
        public static bool ShouldRetryCreation(int failures, int maxRetries, long elapsedTicks, long windowTicks)
        {
            int max = maxRetries > 0 ? maxRetries : DefaultMaxCreationRetries;
            long window = windowTicks > 0 ? windowTicks : DefaultRetryWindowTicks;
            // failures<=0：从未失败（首次创建），无需重试等待，直接允许。
            if (failures <= 0) return true;
            if (failures >= max) return false;
            if (elapsedTicks < 0) return false;
            return elapsedTicks >= window;
        }

        /// <summary>
        /// V3.39.1 · 停靠态尺寸同步判据（CAD-free）。
        /// 只要窗体实际客户区与宿主客户区不一致，或窗体自身下限大于宿主客户区，
        /// 就必须强制收缩重排——否则 Dock=Fill 会把宿主撑大，右侧/底部被容器裁掉。
        /// 真机取证：AutoScaleMode.Font 把 420x814 放大成 539x1048，
        /// 宿主只有 394x804，判据两项同时命中。
        /// </summary>
        public static bool NeedsHostFit(int hostW, int hostH, int viewW, int viewH,
            int viewMinW, int viewMinH)
        {
            if (hostW < 240 || hostH < 300) return false;
            if (Math.Abs(hostW - viewW) > 1 || Math.Abs(hostH - viewH) > 1) return true;
            return viewMinW > hostW || viewMinH > hostH;
        }


        /// <summary>零文档状态一律隐藏；有文档时沿用隐藏前的可见性。</summary>
        public static bool VisibleForDocument(int documentCount, bool wasVisible)
        {
            return VisibleForDocument(documentCount, wasVisible, false);
        }

        /// <summary>
        /// V3.32.1 · 用户主动关闭面板是显式意图，优先级高于「有文档就恢复」。
        /// 只有零文档自动隐藏（非用户关闭）才在重新开图时恢复可见。
        /// </summary>
        public static bool VisibleForDocument(int documentCount, bool wasVisible, bool userClosed)
        {
            if (documentCount <= 0) return false;
            if (userClosed) return false;
            return wasVisible;
        }

        /// <summary>可见性由真变假且并非程序设置，判为用户主动关闭。</summary>
        public static bool IsUserClosure(bool observedVisible, bool lastKnownVisible)
        {
            return !observedVisible && lastKnownVisible;
        }

        /// <summary>可见性由假变真且并非程序设置，判为用户主动重新打开。</summary>
        public static bool IsUserReopen(bool observedVisible, bool lastKnownVisible)
        {
            return observedVisible && !lastKnownVisible;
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
                    // V3.58.0 · 400px 窄面板实测：等比缩放把第 6 列「点类」压到 37px，
                    // 列头真实需 42px 被裁。从首列/距离/高程三列（列头仅需 34px，保底 36px）
                    // 借宽度，保持 6 列总和不变、末列仍 ≥110px。
                    const int ClassMin = 42;
                    if (fixedWidths[5] < ClassMin)
                    {
                        int deficit = ClassMin - fixedWidths[5];
                        fixedWidths[5] = ClassMin;
                        sum += deficit;
                        foreach (int d in new[] { 0, 1, 2 })
                        {
                            if (deficit <= 0) break;
                            int spare = Math.Max(0, fixedWidths[d] - 36);
                            int take = Math.Min(deficit, spare);
                            fixedWidths[d] -= take;
                            sum -= take;
                            deficit -= take;
                        }
                    }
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
