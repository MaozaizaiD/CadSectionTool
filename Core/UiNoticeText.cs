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
