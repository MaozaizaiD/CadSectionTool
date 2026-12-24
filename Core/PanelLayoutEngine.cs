namespace CadSectionTool.Core
{
    /// <summary>极简矩形（避免依赖 System.Drawing，便于 net10 单测直接链接编译）。</summary>
    public struct Rect
    {
        public int X, Y, W, H;
        public Rect(int x, int y, int w, int h) { X = x; Y = y; W = w; H = h; }
    }

    /// <summary>
    /// 主面板布局的 CAD-free 确定性计算集（V3.20.2 建立，V3.20.5 紧凑化）。
    /// 把原先散落在 MainPaletteForm 里、随分组宽度一变就压盖/裁切/消失的「硬编码坐标 + 锚点」，
    /// 改成可单测的纯函数。grpAction 内按钮、分组紧凑堆叠都在此计算，UI 只负责把矩形落到控件上。
    ///
    /// V3.20.5 真机反馈「界面还是太大」：把表格压到 44px、日志封顶 56px，净高 815 → 628px。
    /// V3.20.6 真机反馈「数据预览和日志太小、底部一大片空白」：根因是停靠面板被拉高后，
    /// 六个分组仍是固定高度、日志又被封顶，多余空间无人接管。本轮把 grpData 表格与
    /// grpLog 改成弹性区：以用户可调的基准高度为起点，按分配比例吃满全部剩余净高，
    /// 底部空白归零；四个非弹性分组仍保持紧贴内容。合理性由 Reasonable 纯函数判定。
    /// </summary>
    public static class PanelLayoutEngine
    {
        /// <summary>组间垂直间距。V3.20.5 由 5 提到 6，让上一组底行不压到下一组标题。</summary>
        public const int GroupInset = 6;

        // V3.20.6 弹性区常量：表格/日志的可见行数按成图器实测控件尺寸计算，
        // 全部是 CAD-free 整数，产品、探针、单测三者共用同一套口径。
        public const int DataTopPadding = 18;
        public const int DataGroupOverhead = 70;   // 表格顶 18 + 计数行 18+4 + 按钮行 22+4 + 底部 4
        public const int GridHeaderHeight = 26;
        public const int GridRowHeight = 22;
        public const int LogTitleHeight = 18;
        public const int LogPaddingV = 14;
        public const int LogLineHeight = 15;
        public const int HardMinGridHeight = 70;
        public const int HardMinLogHeight = 56;
        public const int MaxGridHeight = 400;
        public const int MaxLogHeight = 400;
        public const int MinGridShare = 20;
        public const int MaxGridShare = 80;

        /// <summary>
        /// 剖面生成步骤分组内部布局（相对分组客户区）：
        /// [0]=长按钮整行；[1][2][3]=选择/编辑/生成 三个等宽居中的按钮。
        /// 任意 contentW 下三按钮互不重叠、生成按钮完整可见（修复 V3.20.0 因 Top|Right 锚点错位导致按钮消失/压盖）。
        /// </summary>
        public static Rect[] ActionLayout(int contentW)
        {
            int pad = 8;
            int usable = contentW - 2 * pad;
            if (usable < 280) usable = 280;
            Rect pick = new Rect(pad, 12, usable, 24);
            int y = 40, gap = 8;
            int bw = (usable - 2 * gap) / 3;
            if (bw < 90) bw = 90;
            int totalW = 3 * bw + 2 * gap;
            int startX = pad + (usable - totalW) / 2;
            if (startX < pad) startX = pad;
            return new[]
            {
                pick,
                new Rect(startX, y, bw, 28),
                new Rect(startX + bw + gap, y, bw, 28),
                new Rect(startX + 2 * (bw + gap), y, bw, 28),
            };
        }

        /// <summary>
        /// 参数速调分组内部布局（相对分组客户区，顺序固定）：
        /// [0] 比例标签-纵 [1] 比例框-纵 [2] 比例标签-横 [3] 比例框-横
        /// [4] 比例标签-垂 [5] 比例框-垂
        /// [6] 比例提示（左，弹性，AutoEllipsis 截断） [7] 网格勾选 [12] 标尺自动勾选
        ///   —— 三者同在「第二行」（y2）：提示占左侧剩余宽度，网格与标尺自动按固定宽度右对齐。
        /// [8] 标尺最低标签 [9] 标尺最低框 [10] 标尺最高标签 [11] 标尺最高框
        ///   —— 仅此两对独占「第三行」（y3）；标尺自动已挪到第二行，故标最高框绝不与自动勾选压盖。
        /// [13] 有效高程回显 [14] 图名注记开关 [15] 更多设置 [16] 采集选项
        /// V3.20.5：五行行距整体收紧（行间仍保持 ≥2px 不相交），内容底由 167 降到 154。
        /// </summary>
        public static Rect[] ScaleLayout(int contentW)
        {
            int pad = 8;
            int usable = contentW - 2 * pad;
            if (usable < 280) usable = 280;
            int rightEdge = pad + usable;
            int colW = usable / 3;
            // V3.24.0：比例框原来最宽 84px，只装 4~5 位数字，框内留下大片空白。
            // 收到 60px 贴合内容，腾出的列宽还给标签（标签不再被挤到 AutoEllipsis 截断）。
            int boxW = colW - 70;
            if (boxW < 56) boxW = 56;
            if (boxW > 60) boxW = 60;
            int lblW = colW - boxW - 6;
            if (lblW < 50) lblW = 50;
            int yBox = 12, yLbl = 15;
            Rect[] r = new Rect[24];
            r[0] = new Rect(pad, yLbl, lblW, 20);
            r[1] = new Rect(pad + lblW + 2, yBox, boxW, 22);
            r[2] = new Rect(pad + colW, yLbl, lblW, 20);
            r[3] = new Rect(pad + colW + lblW + 2, yBox, boxW, 22);
            r[4] = new Rect(pad + 2 * colW, yLbl, lblW, 20);
            r[5] = new Rect(pad + 2 * colW + lblW + 2, yBox, boxW, 22);
            // 第二行（y2）：提示（左弹性）| 网格（右二）| 标尺自动（最右，固定宽 112 容纳「选线后自动带出」）。
            int y2 = 36;
            int autoW = 112;
            int autoX = rightEdge - autoW;
            r[12] = new Rect(autoX, y2, autoW, 20);
            int gridW = 64;
            int gridX = autoX - 8 - gridW;
            r[7] = new Rect(gridX, y2 - 1, gridW, 20);
            r[6] = new Rect(pad, y2, (gridX - 8) - pad, 20);
            // 第三行（y3）：标尺最低 / 最高 两对（标签 + 框）+ 有效高程回显。
            // V3.24.0：标尺框由 80 收到 60（贴合 3~4 位数字），两对整体左移压紧；
            // 原本独占第四行的「有效高程」回显挪到本行右侧空白，行尾空白被信息填满，
            // 同时省掉一整行高度，把垂直空间还给弹性表格 / 日志区。
            int y3 = 58;
            const int rulerLblW = 56;
            const int rulerBoxW = 60;
            r[8] = new Rect(pad, y3 + 2, rulerLblW, 20);
            r[9] = new Rect(pad + rulerLblW + 2, y3 - 1, rulerBoxW, 22);
            r[10] = new Rect(pad + rulerLblW + 2 + rulerBoxW + 6, y3 + 2, rulerLblW, 20);
            r[11] = new Rect(pad + rulerLblW + 2 + rulerBoxW + 6 + rulerLblW + 2,
                y3 - 1, rulerBoxW, 22);
            int rangeX = r[11].X + rulerBoxW + 8;
            int rangeW = rightEdge - rangeX;
            if (rangeW < 80) rangeW = 80;
            r[13] = new Rect(rangeX, y3 + 2, rangeW, 20);
            r[14] = new Rect(pad, 82, usable, 22);
            // V3.22.0：F1 标尺精度四项直接搬上主面板 grpScale（高程/距离标尺间隔、刻度数字小数位、自动推荐间隔），
            // 与「参数设置」解耦——主面板成为唯一写入口。V3.24.0 整体上移一行。
            int yFA = 104;
            r[17] = new Rect(pad, yFA + 3, 110, 20);          // 高程标尺间隔(m) 标签
            r[18] = new Rect(pad + 112, yFA, 64, 22);          // numRulerTickY
            r[19] = new Rect(pad + 184, yFA + 3, 110, 20);     // 距离标尺间隔(m) 标签
            r[20] = new Rect(pad + 296, yFA, 64, 22);          // numRulerTickX
            int yFB = 128;
            r[21] = new Rect(pad, yFB + 3, 110, 20);           // 刻度数字小数位 标签
            r[22] = new Rect(pad + 112, yFB, 64, 22);          // numRulerTickDigits
            r[23] = new Rect(pad + 184, yFB + 2, 184, 20);     // chkAutoTick（自动推荐间隔 1-2-5-10）
            // 两个按钮下移到 F1 块之下。
            r[15] = new Rect(pad + usable - 175, 152, 85, 24);
            r[16] = new Rect(pad + usable - 90, 152, 85, 24);
            return r;
        }

        /// <summary>0 高程分组内部布局：[0] 标签 [1] 下拉 [2] 说明。</summary>
        public static Rect[] ZeroLayout(int contentW)
        {
            int pad = 8;
            int usable = contentW - 2 * pad;
            if (usable < 280) usable = 280;
            int rightEdge = pad + usable;
            Rect[] r = new Rect[3];
            r[0] = new Rect(pad, 18, 90, 22);
            int cmbX = pad + 92;
            // V3.24.0：下拉框原来撑满整行，而最长选项只有 11 个字，右侧留下近 200px 空白。
            // 改为贴合内容（上限 190），右侧空白承载原本独占第二行的说明文字。
            // V3.28.1 全界面真实窗体渲染实测：最小面板宽度（客户区 400px）下，旧口径先把说明
            // 预留 180px，下拉被压到 120px，「全部作为平峒点（标注 PM）」被截成半句，模式读不出来。
            // 改为先保证下拉完整可读（190px），说明用剩余宽度并保留 AutoEllipsis；
            // 宽面板下下拉本来就是上限 190，说明起点不变，布局逐位不变。
            const int hintMinW = 60;
            int cmbW = usable - 92 - 8 - hintMinW;
            if (cmbW > 190) cmbW = 190;
            if (cmbW < 120) cmbW = 120;
            r[1] = new Rect(cmbX, 16, cmbW, 26);
            int hintX = cmbX + cmbW + 8;
            int hintW = rightEdge - hintX;
            if (hintW < 60) hintW = 60;
            // V3.58.0 · 400~460px 窄面板下说明文字「只定 0 值点；关键点见更多设置」
            // 在 hintW≈86px 需折成 3 行（实测 32px），旧 28px 把末行裁掉；
            // 给 36px 净高（Bottom=52 ≤ 分组 56），不增分组总高、不挤弹性区。
            r[2] = new Rect(hintX, 16, hintW, 36);
            return r;
        }

        /// <summary>
        /// 数据预览分组内部布局：[0] 表格 [1] 计数 [2..5] 预览/反向/导出/统计。
        /// V3.20.6：表格高度由 ResolveElastic 按窗体剩余净高给出；计数行与按钮行随表格下移。
        /// 分组高度 = gridH + DataGroupOverhead(70)；gridH=44 时与 V3.20.5 逐位一致（分组 114）。
        /// </summary>
        public static Rect[] DataLayout(int contentW, int gridH)
        {
            int pad = 10;
            int usable = contentW - 2 * pad;
            if (usable < 280) usable = 280;
            if (gridH < HardMinGridHeight) gridH = HardMinGridHeight;
            int countY = DataTopPadding + gridH + 4;
            int btnY = countY + 18 + 4;
            Rect[] r = new Rect[6];
            r[0] = new Rect(pad, DataTopPadding, usable, gridH);
            r[1] = new Rect(pad, countY, 150, 18);
            int btnH = 22, btnW = 60, gap = 5;
            int total = 4 * btnW + 3 * gap;
            int startX = pad + (usable - total) / 2;
            if (startX < pad) startX = pad;
            r[2] = new Rect(startX, btnY, btnW, btnH);
            r[3] = new Rect(startX + btnW + gap, btnY, btnW, btnH);
            r[4] = new Rect(startX + 2 * (btnW + gap), btnY, btnW, btnH);
            r[5] = new Rect(startX + 3 * (btnW + gap), btnY, btnW, btnH);
            return r;
        }

        /// <summary>V3.20.5 兼容重载：固定 44px 表格。</summary>
        public static Rect[] DataLayout(int contentW) { return DataLayout(contentW, 44); }

        /// <summary>
        /// 工具分组内部布局（相对分组客户区）：
        /// [0] 重置数据 [1] 使用帮助 —— 同在第一行；
        /// [2] 状态栏（QP 定稿链…）—— 独占第二行、左对齐、AutoEllipsis 截断。
        /// V3.20.5：真机截图显示「工具」标题带与按钮贴边压盖，把按钮行 12→22、
        /// 状态行 42→50，给 GroupBox 标题留出完整空间。
        /// </summary>
        public static Rect[] ToolsLayout(int contentW)
        {
            int pad = 8;
            int usable = contentW - 2 * pad;
            if (usable < 280) usable = 280;
            Rect[] r = new Rect[3];
            int row1Y = 22;
            r[0] = new Rect(pad, row1Y, 80, 24);
            r[1] = new Rect(pad + 90, row1Y, 80, 24);
            r[2] = new Rect(pad, 50, usable, 20);
            return r;
        }

        /// <summary>产品态工具按钮行 Y（真实主面板 GroupBox 内坐标）。</summary>
        public const int ToolsRowYProduct = 12;

        /// <summary>
        /// 渲染探针态工具按钮行 Y：比产品态下移 10px，给 GroupBox 标题带留完整空间
        /// （V3.20.5 真机修复口径，探针须保持 Y=22 的回归证据）。
        /// </summary>
        public const int ToolsRowYProbe = 22;

        /// <summary>
        /// V3.25.0 · 工具分组顶行按钮的统一矩形（产品 / 渲染探针 / 单测共用同一真源）。
        /// 4 个按钮等宽 80、水平间距 10、起点 X=10、高 24。
        /// 产品态行 Y=12（底边 36 与状态行顶边 42 留 6px）；探针态行 Y=22（底边 46 与
        /// 探针状态行顶边 50 留 4px）。两种态都由本函数派生，不在调用处硬编码 Y。
        /// 新增「地质」入口时只需把 count 从 3 改成 4，其余坐标自动派生。
        /// </summary>
        public static Rect[] ToolsButtonRow(int count)
        {
            return ToolsButtonRow(count, ToolsRowYProduct);
        }

        /// <summary>指定行 Y 的重载：产品用 <see cref="ToolsRowYProduct"/>，探针用 <see cref="ToolsRowYProbe"/>。</summary>
        public static Rect[] ToolsButtonRow(int count, int rowY)
        {
            int n = count < 1 ? 1 : (count > 5 ? 5 : count);
            Rect[] r = new Rect[n];
            for (int i = 0; i < n; i++)
                r[i] = new Rect(10 + i * 90, rowY, 80, 24);
            return r;
        }

        /// <summary>
        /// V3.20.5 固定口径（顺序：action, scale, zero, data, tools），保留供历史单测比对。
        /// 产品与探针自 V3.20.6 起改用 ResolveElastic。
        /// </summary>
        public static int[] GroupHeights()
        {
            return new int[] { 72, 158, 80, 114, 84 };
        }

        /// <summary>
        /// 四个非弹性分组（顺序：action, scale, zero, tools）。
        /// V3.22.0：scale 由 158 增到 210，容纳搬入的 F1 标尺精度四项。
        /// V3.24.0：空白优化——有效高程回显并入标尺行、0 高程说明并入下拉行，
        /// 各少一整行，scale 210→186、zero 80→56，省下的 48px 由 ResolveElastic
        /// 全部分给表格与日志区（底部空白仍恒为 0）。
        /// </summary>
        public static int[] FixedHeights()
        {
            return new int[] { 72, 186, 56, 84 };
        }

        /// <summary>
        /// 六个分组从顶部紧凑堆叠：间距恒为 GroupInset，grpLog 吃剩余高度。
        /// 返回每个分组的 Top（顺序：action, scale, zero, data, tools, log）。
        /// 当前口径下 tops[5] = 544，日志封顶 56，最终窗体净高约 628px。
        /// </summary>
        public static int[] GroupTops(int[] fixedHeights)
        {
            int n = fixedHeights.Length;
            int[] tops = new int[n];
            int y = GroupInset;
            for (int i = 0; i < n; i++)
            {
                tops[i] = y;
                if (i < n - 1) y = y + fixedHeights[i] + GroupInset;
            }
            return tops;
        }

        /// <summary>V3.20.6：弹性布局的确定性结果（产品 / 探针 / 单测共用）。</summary>
        public sealed class ElasticLayout
        {
            public int GridHeight;
            public int DataGroupHeight;
            public int LogGroupHeight;
            public int[] Heights = new int[6];
            public int[] Tops = new int[6];
            public int VisibleDataRows;
            public int VisibleLogRows;
            public int BottomGap;
            public int RequiredClientHeight;

            /// <summary>合理性硬判据：表格至少 3 行数据、日志至少 3 行、底部空白 ≤ 8px。</summary>
            public bool Reasonable
            {
                get { return VisibleDataRows >= 3 && VisibleLogRows >= 3 && BottomGap <= 8; }
            }
        }

        private static int ClampInt(int v, int lo, int hi)
        {
            if (v < lo) return lo;
            if (v > hi) return hi;
            return v;
        }

        /// <summary>
        /// V3.20.6：把窗体剩余净高分给「交点数据预览表格」与「操作日志」，底部空白归零。
        /// 四个固定分组紧贴内容不变；两个弹性区以用户设定的基准高度为起点，多余空间按
        /// gridSharePercent 分配；窗口偏小时按比例压缩到硬下限，绝不出现负高度。
        /// </summary>
        public static ElasticLayout ResolveElastic(int clientHeight, int statusHeight,
            int baseGridHeight, int baseLogHeight, int gridSharePercent)
        {
            ElasticLayout e = new ElasticLayout();
            int bg = ClampInt(baseGridHeight, HardMinGridHeight, MaxGridHeight);
            int bl = ClampInt(baseLogHeight, HardMinLogHeight, MaxLogHeight);
            int share = ClampInt(gridSharePercent, MinGridShare, MaxGridShare);

            int[] fx = FixedHeights();
            int fixedSum = fx[0] + fx[1] + fx[2] + fx[3];
            // 顶部 inset 1 个 + 6 组之间的 5 个 = 6 * GroupInset
            int gaps = 6 * GroupInset;
            int avail = clientHeight - statusHeight - gaps - fixedSum;

            int baseData = bg + DataGroupOverhead;
            int baseLog = bl;
            int hardData = HardMinGridHeight + DataGroupOverhead;
            int hardLog = HardMinLogHeight;
            // V3.20.7：合理布局（两块各 3 行可见）所需的最小净高，
            // 比「不出现负高度」更严格，供承载策略与自检报告使用。
            int minDataFor3Rows = DataGroupOverhead + GridHeaderHeight + 3 * GridRowHeight;
            int minLogFor3Rows = LogTitleHeight + LogPaddingV + 3 * LogLineHeight;
            e.RequiredClientHeight = statusHeight + gaps + fixedSum + minDataFor3Rows + minLogFor3Rows;

            int dataGroup, logGroup;
            if (avail >= baseData + baseLog)
            {
                int extra = avail - baseData - baseLog;
                int addData = extra * share / 100;
                dataGroup = baseData + addData;
                logGroup = baseLog + (extra - addData);
            }
            else if (avail <= hardData + hardLog)
            {
                dataGroup = hardData;
                logGroup = hardLog;
            }
            else
            {
                int room = avail - hardData - hardLog;
                int useData = room * share / 100;
                dataGroup = hardData + useData;
                logGroup = hardLog + (room - useData);
            }

            // V3.20.7 出厂分享比例可低到 20%，最小窗体高度下表格可能只剩 2 行。
            // 先把「两块各至少 3 行可见」当硬保底，从宽裕的一块借空间；借不到就维持原分配。
            // 两块总和不变，因此 BottomGap 仍恒为 0。
            if (dataGroup < minDataFor3Rows && logGroup > minLogFor3Rows)
            {
                int need = minDataFor3Rows - dataGroup;
                int canGive = logGroup - minLogFor3Rows;
                int take = need < canGive ? need : canGive;
                dataGroup += take;
                logGroup -= take;
            }
            else if (logGroup < minLogFor3Rows && dataGroup > minDataFor3Rows)
            {
                int need = minLogFor3Rows - logGroup;
                int canGive = dataGroup - minDataFor3Rows;
                int take = need < canGive ? need : canGive;
                logGroup += take;
                dataGroup -= take;
            }

            e.DataGroupHeight = dataGroup;
            e.LogGroupHeight = logGroup;
            e.GridHeight = ClampInt(dataGroup - DataGroupOverhead, HardMinGridHeight, MaxGridHeight);
            e.Heights = new int[] { fx[0], fx[1], fx[2], dataGroup, fx[3], logGroup };
            e.Tops = GroupTops(e.Heights);
            e.VisibleDataRows = (e.GridHeight - GridHeaderHeight) / GridRowHeight;
            e.VisibleLogRows = (logGroup - LogTitleHeight - LogPaddingV) / LogLineHeight;
            if (e.VisibleDataRows < 0) e.VisibleDataRows = 0;
            if (e.VisibleLogRows < 0) e.VisibleLogRows = 0;
            int used = e.Tops[5] + logGroup;
            e.BottomGap = clientHeight - statusHeight - used;
            return e;
        }
    }
}
