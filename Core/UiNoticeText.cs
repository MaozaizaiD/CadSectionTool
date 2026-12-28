namespace CadSectionTool.Core
{
    /// <summary>
    /// 方案 C · 界面提醒文案唯一真源（CAD-free，不引用任何 AutoCAD 类型）。
    /// 通道前缀由通道统一附加，本类只存裸文案；跨界面共用提醒必须先写入本类。
    /// </summary>
    public static class UiNoticeText
    {
        // 通道前缀与对话框标题（全产品仅此两套命令行前缀）
        public const string CommandPrefix = "[剖面工具] ";
        public const string CommandErrorPrefix = "[剖面工具] 错误：";
        public const string DialogTitle = "剖面工具";
        public const string LogLatestPrefix = "最新：";

        // 通用（S2 / S5 / S7）
        public const string NoDocument = "当前没有打开的图形，请先新建或打开一张图纸。";
        public const string Busy = "正在处理上一次操作，请稍候。";
        public const string Cancelled = "已取消操作，数据未修改。";
        public const string ExportFailed = "导出失败：{0}";
        public const string ImportFailed = "导入失败：{0}";

        public static string ExportFailedFor(string detail)
        {
            return "导出失败：" + detail;
        }

        public static string ImportFailedFor(string detail)
        {
            return "导入失败：" + detail;
        }

        /// <summary>裸操作失败文案，不带「错误：」，前缀由通道负责。</summary>
        public static string OperationFailed(string op, string detail)
        {
            return op + "失败：" + detail;
        }

        // S1 · 无数据 / 请先选线（模板化，消除同义异写）
        public static string NoIntersection(string action)
        {
            return "没有交点数据，请先点击【选择剖面线】采集后再" + action + "。";
        }

        public const string EmptyHint = "暂无交点数据，请先选择剖面线";
        public const string SelectLineFirst = "请先选剖面线";
        public const string NeedTwoPoints = "至少需要 2 个点才能定义剖面线。";
        public const string InsufficientVertices = "剖面线顶点不足，无法生成剖面。";
        public const string Insufficient = "剖面点不足 2 个，无法生成剖面图。";
        public const string ModeChangedHint = "请重新点击【选择剖面线】采集。";
        public const string InvalidNumber = "请输入有效的数字。";
        public const string NoSampleToExport = "没有可导出的样品数据，请先录入样品。";
        public const string PromptStartPoint = "\n请指定剖面线起点: ";
        public const string EmptyLayerNames =
            "三个图层名均为空，本次未选择任何实体；请填写图层名，或改用一次选全部交点（默认）。";

        public static string SelectPointFirst(string action)
        {
            return "请先选择要" + action + "的剖面点。";
        }

        // 命令行入口的同源缺失数据提示
        public const string NoProfileLineForCommand =
            "\n[剖面工具] 当前没有定义剖面线，请先用 QP 或 QPM 命令定义。";

        public static string NoDataForCommand(string command)
        {
            return "\n[剖面工具] 当前没有剖面数据，请先用 " + command + " 命令生成。";
        }

        public const string NoDataForExport =
            "\n[剖面工具] 当前没有剖面数据，请先用 QP 或 QPIMPORT 导入。";

        public static string InvalidQpParams(string detail)
        {
            return "QP 参数无效：" + detail;
        }

        // S3 · 保存回执
        public const string ParamSaved = "参数已保存";
        public const string SettingsSaved = "设置已保存。";
        public const string CollectSaved = "采集选项已保存。";

        // S4 · 重置（按对象区分）
        public const string ResetDataConfirm = "确定重置当前剖面数据吗？";
        public const string ResetSettingsConfirm = "确定重置为默认设置吗？";
        public const string ResetPointsConfirm = "确定重置为原始数据吗？所有修改将丢失。";
        public const string ResetDefaults = "恢复默认";

        // 采集 / 地质 / 导入导出回执
        public static string GeologyCleared()
        {
            return "已按新剖面线清空上一条剖面的地质录入（钻孔/分层、产状、样品、地形基准）。";
        }

        public const string ZeroModeGroupText = "0 高程点处理（无高程值的交点）";
        public const string ZeroModeNotApplicable = "0 高程点处理（CASS 模式不适用）";
        public const string VisibilityWarningSuffix = "），出图时不可见";
        public const string SummaryOkText = "未发现异常";

        public static string ImportRejected(string summary)
        {
            return "导入未执行（文件含错误行，为避免部分修改已整批拒绝）：" + summary;
        }

        public static string ImportCompletedWithSkips(string summary)
        {
            return "导入完成（有跳过）：" + summary;
        }

        public static string ExportedTo(string path)
        {
            return "已导出：" + path;
        }

        public static string PreflightExported(string path)
        {
            return "体检单已导出：" + path;
        }

        /// <summary>归属拒绝：打开窗口后切换图纸或原图纸已关闭，保留草稿不落账。</summary>
        public static string ClaimRejected(string objectName)
        {
            return objectName + "未保存：打开本窗口后已切换图纸或原图纸已关闭，请切回原图纸后重新打开并确认。";
        }

        /// <summary>V3.57.0 · 剖面点编辑表双击表头列排序提示（统计栏与调试日志共用）。</summary>
        public const string SortHeaderHint = "双击表头：列排序";

        // V362 / 阶段 4 · 固定字面量真源补齐：消除 UI 弹窗散落字面量（R2 / S2）。
        public static string DebugOnlyCommand(string command)
        {
            return command + "只在 Debug 构建中注册，交付版本不向当前图纸写入测试数据。";
        }

        public const string TestAlreadyRunning = "测试正在运行中，请先点击【取消运行】。";

        public static string CommandTimeout(string command, int timeoutMs, string reason)
        {
            return "命令 " + command + " 未在 " + timeoutMs + "ms 内完成：" + reason;
        }

        public static string PreflightFallbackConfirm(string summary)
        {
            return summary + "\n\n确定仍按当前数据出图吗？";
        }

        public const string LightPreflightConfirmSuffix = "\n\n仍然生成剖面图？";

        public static string BatchFinished(bool ok, string shown)
        {
            return (ok ? "批量完成：" : "批量处理结果：") + shown;
        }

        public const string NoGeologyUndo = "没有可撤销的地质录入清空操作。";

        public static string GeologyUndoRestored(int count)
        {
            return "已恢复 " + count + " 条地质录入（产状 / 钻孔 / 样品）。";
        }

        public static string GeologyCommitResult(bool hasErrors, string body)
        {
            return (hasErrors ? "解析警告（" : "提交结果（") + body.TrimEnd() + "）。";
        }

        public const string SandboxDebugOnly = "沙盒循环测试依赖 Debug 构建中的 QPTEST 命令，交付版本不提供。";

        public static string PreviewMileageCopied(string text, string hint)
        {
            return "已复制里程 " + text + "，可在「剖面数据编辑」窗按里程定位。\n\n" + hint;
        }

        public static string DuplicatePointsConfirm(int count, string detail)
        {
            return "检测到 " + count + " 个重复剖面点（相邻里程差 < 0.001 m）：" +
                   detail + "\n\n" +
                   "【是】仅排序并删除这些重复点；\n" +
                   "【否】仅排序，保留全部点；\n" +
                   "【取消】放弃本次排序，恢复原顺序。";
        }

        public static string DuplicatePointsDeleted(int count)
        {
            return "已按确认删除 " + count + " 个重复剖面点。";
        }

        public static string DeletePointsConfirm(int count)
        {
            return "确定删除选中的 " + count + " 个剖面点吗？";
        }

        public const string ValidationOk = "数据验证通过，未发现异常。";

        public static string ValidationIssues(System.Collections.Generic.List<string> issues)
        {
            return "数据验证发现以下问题：\n\n" + string.Join("\n", issues.ToArray());
        }

        public const string SettingsDefaultsRestored = "图式已恢复默认，点「确定」后生效。";

        public static string ConfigSaveFailed(string detail)
        {
            return "设置保存失败（配置文件写入被拒绝）。\n" + detail;
        }

        public const string ConfigImportOk = "配置导入成功。";
        public const string ConfigImportFailed = "配置导入失败。";
        public const string ConfigExportOk = "配置导出成功。";
        public const string ConfigExportFailed = "配置导出失败。";

        public static string LayersDetected(int count)
        {
            return "检测到 " + count + " 个图层。可在下方文本框中输入图层名。";
        }

        public const string GenerateOrReverseConfirm =
            "是否生成剖面图？\n[是] 直接生成  [否] 反向剖面并重新预览  [取消] 放弃";

        public const string CancelledByLightPreflight =
            "已取消出图：轻量体检发现阻断项，图纸零新增实体。";

        public const string ConfigSaveFailedDetail =
            "本次修改未写入磁盘，请检查文件权限或稍后重试；窗口保持打开以保留草稿。";

        public static string ConfigSaveFailed()
        {
            return "设置保存失败（配置文件写入被拒绝）。\n" + ConfigSaveFailedDetail;
        }

        public static string StyleDraftLoaded(string msg)
        {
            return msg + "\n已载入图式草稿，点「确定」后生效。";
        }

        public static string PreviewConfirm(int pointCount)
        {
            return "已显示剖面预览（" + pointCount + " 点）。确定按预览生成剖面图吗？";
        }

        // V363 · 选线拾取端与剖面左右侧口径（方案 A，单一真源）
        public const string SelectProfileLinePrompt =
            "\n请选择作为剖面线的直线、折线或曲线（点靠近哪端，哪端为起点/剖面左端）：";

        public const string SelectProfileLineToolTip =
            "点靠近哪一端，哪一端即为起点（剖面左端、里程 0），另一端为终点（剖面右端、里程 L）。" +
            "整条地形/地质折线、A→A′ 编号、起终点高程、剖线方位角，以及钻孔「面向里程增大方向左正右负」的偏距口径均随之确定。" +
            "方向不符合预期时，执行 QPREV 或点击【反向】互换。";

        // V369 / C-P2-3 · 弧长采样失败不再静默压成首尾弦。
        public static string ProfileSampleFailed(string reason)
        {
            return "剖面线弧长采样失败（" + (reason ?? "未知原因") +
                "），已拒绝把首尾弦当真实脊线；请改用分段直线或圆弧后重新选择。";
        }

        public static string ProfileDirectionChosen(double startX, double startY,
            double endX, double endY, double azimuthDeg)
        {
            System.Globalization.CultureInfo inv = System.Globalization.CultureInfo.InvariantCulture;
            return "剖面方向已确定：起点(" + startX.ToString("F2", inv) + "," + startY.ToString("F2", inv) +
                ") → 终点(" + endX.ToString("F2", inv) + "," + endY.ToString("F2", inv) +
                ")，方位角 " + azimuthDeg.ToString("F1", inv) +
                "°；左端=起点/里程 0，右端=终点/里程 L，左侧偏距为正、右侧为负；如需互换执行 QPREV。";
        }
    }

    /// <summary>三类 CSV 导入服务共用的统计文案片段（CAD-free）。</summary>
    public static class CsvImportText
    {
        public const string RowsSkipped = " 行，跳过 ";
        public const string RowsError = " 行，错误 ";
        public const string FileNotFound = "文件不存在：";
        public const string ReadFailed = "读取失败：";
    }
}
