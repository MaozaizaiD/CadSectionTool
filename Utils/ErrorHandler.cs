using System;
using System.Text;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using CadSectionTool.Core;

namespace CadSectionTool.Utils
{
    /// <summary>
    /// 错误处理辅助类
    /// 提供统一的异常处理和用户提示机制
    /// 支持自定义异常类型，分级展示错误信息
    /// </summary>
    public static class ErrorHandler
    {
        #region 异常处理主方法

        /// <summary>
        /// 处理异常，输出到命令行并记录日志
        /// 根据异常类型显示不同级别的用户提示
        /// </summary>
        /// <param name="ex">异常对象</param>
        /// <param name="operation">操作描述（用于定位）</param>
        public static void HandleException(Exception ex, string operation)
        {
            // 1. 记录完整日志
            Logger.Error($"{operation} 失败：{ex.Message}", ex);

            // 2. 获取编辑器，输出到命令行
            try
            {
                Document doc = Application.DocumentManager.MdiActiveDocument;
                if (doc == null) return;

                Editor ed = doc.Editor;

                // 3. 根据异常类型分级显示
                if (ex is UserCancelledException)
                {
                    // 用户取消，只显示简单提示
                    ed.WriteMessage($"\n{UiNoticeText.CommandPrefix}{ex.Message}");
                }
                else if (ex is SectionToolException)
                {
                    // 业务异常，显示用户友好消息
                    SectionToolException stEx = ex as SectionToolException;
                    ed.WriteMessage($"\n{UiNoticeText.CommandErrorPrefix}{stEx.UserMessage}");
                    ed.WriteMessage($"\n       错误代码：{stEx.ErrorCode}");

#if DEBUG
                    ed.WriteMessage($"\n\n调试信息：{ex.Message}");
                    ed.WriteMessage($"\n堆栈：{ex.StackTrace}\n");
#endif
                }
                else if (ex is System.OutOfMemoryException)
                {
                    // 内存不足（标签和建议合并为一条）
                    ed.WriteMessage("\n" + UiNoticeText.CommandErrorPrefix + "内存不足，请关闭其他程序或减小图纸规模后重试。");
                }
                else if (ex is System.IO.IOException)
                {
                    // IO错误（标签和建议合并为一条）
                    ed.WriteMessage("\n" + UiNoticeText.CommandErrorPrefix + "文件读写失败：" + ex.Message + "。请检查文件是否被占用或磁盘空间是否充足。");
                }
                else if (ex is System.UnauthorizedAccessException)
                {
                    // 权限错误（标签和建议合并为一条）
                    ed.WriteMessage("\n" + UiNoticeText.CommandErrorPrefix + "没有足够的权限执行此操作。请以管理员身份运行，或检查文件权限。");
                }
                else
                {
                    // 未知异常（消除「[错误] …失败：」两段式）
                    ed.WriteMessage("\n" + UiNoticeText.CommandErrorPrefix +
                        UiNoticeText.OperationFailed(operation, GetUserFriendlyMessage(ex)));

#if DEBUG
                    ed.WriteMessage($"\n\n异常类型：{ex.GetType().Name}");
                    ed.WriteMessage($"\n异常消息：{ex.Message}");
                    ed.WriteMessage($"\n堆栈跟踪：\n{ex.StackTrace}\n");
#endif
                }
            }
            catch (Exception outputEx)
            {
                // 连输出都失败了，只记录日志
                Logger.Error("错误输出到命令行失败：" + outputEx.Message);
            }
        }

        #endregion

        #region 用户友好消息映射

        /// <summary>
        /// 根据异常类型返回用户友好的中文提示
        /// </summary>
        private static string GetUserFriendlyMessage(Exception ex)
        {
            if (ex == null) return "未知错误。";

            string msg = ex.Message;

            // 常见CAD异常的友好提示
            if (ex is Autodesk.AutoCAD.Runtime.Exception)
            {
                Autodesk.AutoCAD.Runtime.Exception acadEx = ex as Autodesk.AutoCAD.Runtime.Exception;
                switch (acadEx.ErrorStatus)
                {
                    case Autodesk.AutoCAD.Runtime.ErrorStatus.InvalidInput:
                        return "输入参数无效，请检查输入是否正确。";
                    case Autodesk.AutoCAD.Runtime.ErrorStatus.NotOpenForWrite:
                        return "对象无法写入，请确认对象未被锁定。";
                    case Autodesk.AutoCAD.Runtime.ErrorStatus.NotOpenForRead:
                        return "对象无法读取。";
                    case Autodesk.AutoCAD.Runtime.ErrorStatus.NullObjectId:
                        return "对象ID为空，可能对象已被删除。";
                    case Autodesk.AutoCAD.Runtime.ErrorStatus.WasErased:
                        return "对象已被删除。";
                    default:
                        return $"CAD运行时错误：{msg}";
                }
            }

            // .NET常见异常
            if (ex is ArgumentNullException)
                return "内部参数为空，请重试。";
            if (ex is ArgumentOutOfRangeException)
                return "数值超出有效范围。";
            if (ex is InvalidOperationException)
                return "操作无效，当前状态不支持此操作。";
            if (ex is IndexOutOfRangeException)
                return "索引超出范围，数据可能有问题。";
            if (ex is FormatException)
                return "数据格式不正确，无法解析。";
            if (ex is OverflowException)
                return "数值溢出，请检查数据范围。";

            // 默认返回原始消息
            return msg;
        }

        #endregion

        #region 信息提示方法

        /// <summary>
        /// 显示警告信息
        /// </summary>
        /// <param name="message">警告内容</param>
        public static void ShowWarning(string message)
        {
            Logger.Warning(message);

            try
            {
                Document doc = Application.DocumentManager.MdiActiveDocument;
                if (doc != null)
                {
                    Editor ed = doc.Editor;
                    ed.WriteMessage($"\n{UiNoticeText.CommandPrefix}{message}");
                }
            }
            catch (Exception ex)
            {
                Logger.Error("输出警告失败：" + ex.Message);
            }
        }

        /// <summary>
        /// 显示提示信息
        /// </summary>
        /// <param name="message">提示内容</param>
        public static void ShowInfo(string message)
        {
            Logger.Info(message);

            try
            {
                Document doc = Application.DocumentManager.MdiActiveDocument;
                if (doc != null)
                {
                    Editor ed = doc.Editor;
                    ed.WriteMessage($"\n{UiNoticeText.CommandPrefix}{message}");
                }
            }
            catch (Exception ex)
            {
                Logger.Error("输出信息失败：" + ex.Message);
            }
        }

        /// <summary>
        /// 显示成功信息
        /// </summary>
        public static void ShowSuccess(string message)
        {
            Logger.Info("成功：" + message);

            try
            {
                Document doc = Application.DocumentManager.MdiActiveDocument;
                if (doc != null)
                {
                    Editor ed = doc.Editor;
                    ed.WriteMessage($"\n{UiNoticeText.CommandPrefix}{message}");
                }
            }
            catch (Exception ex)
            {
                Logger.Error("输出成功信息失败：" + ex.Message);
            }
        }

        #endregion

        #region 输入验证方法

        /// <summary>
        /// 验证用户输入的点是否有效
        /// </summary>
        /// <param name="result">点拾取结果</param>
        /// <returns>true表示有效，false表示用户取消或失败</returns>
        public static bool ValidatePointResult(PromptPointResult result)
        {
            if (result == null) return false;

            switch (result.Status)
            {
                case PromptStatus.OK:
                    return true;
                case PromptStatus.Cancel:
                    Logger.Info("用户取消了点拾取。");
                    return false;
                case PromptStatus.Error:
                    Logger.Error("点拾取出错：" + result.StringResult);
                    return false;
                case PromptStatus.Keyword:
                    Logger.Info($"用户输入关键字：{result.StringResult}");
                    return false;
                case PromptStatus.None:
                    return false;
                default:
                    Logger.Info($"点拾取状态：{result.Status}");
                    return false;
            }
        }

        /// <summary>
        /// 验证实体选择结果是否有效
        /// </summary>
        /// <param name="result">选择结果</param>
        /// <returns>true表示有效，false表示用户取消或失败</returns>
        public static bool ValidateSelectionResult(PromptSelectionResult result)
        {
            if (result == null) return false;

            switch (result.Status)
            {
                case PromptStatus.OK:
                    return true;
                case PromptStatus.Cancel:
                    Logger.Info("用户取消了选择。");
                    return false;
                case PromptStatus.Error:
                    Logger.Error("选择出错。");
                    return false;
                default:
                    Logger.Info($"选择状态：{result.Status}");
                    return false;
            }
        }

        /// <summary>
        /// 验证关键字选择结果
        /// </summary>
        /// <param name="result">关键字结果</param>
        /// <returns>true表示有效选择，false表示取消</returns>
        public static bool ValidateKeywordResult(PromptResult result)
        {
            if (result == null) return false;

            switch (result.Status)
            {
                case PromptStatus.OK:
                case PromptStatus.Keyword:
                    return true;
                case PromptStatus.Cancel:
                    Logger.Info("用户取消了关键字输入。");
                    return false;
                default:
                    return false;
            }
        }

        #endregion

        #region 异常信息格式化

        /// <summary>
        /// 生成完整的错误报告字符串
        /// 用于日志记录
        /// </summary>
        public static string FormatErrorReport(Exception ex, string operation)
        {
            if (ex == null) return string.Empty;

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("========== 错误报告 ==========");
            sb.AppendLine($"操作：{operation}");
            sb.AppendLine($"时间：{DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine($"异常类型：{ex.GetType().FullName}");
            sb.AppendLine($"异常消息：{ex.Message}");

            if (ex is SectionToolException)
            {
                SectionToolException stEx = ex as SectionToolException;
                sb.AppendLine($"错误代码：{stEx.ErrorCode}");
                sb.AppendLine($"用户提示：{stEx.UserMessage}");
            }

            sb.AppendLine($"堆栈跟踪：");
            sb.AppendLine(ex.StackTrace);

            // 内部异常
            Exception inner = ex.InnerException;
            int innerLevel = 1;
            while (inner != null)
            {
                sb.AppendLine($"--- 内部异常 #{innerLevel} ---");
                sb.AppendLine($"类型：{inner.GetType().FullName}");
                sb.AppendLine($"消息：{inner.Message}");
                sb.AppendLine($"堆栈：{inner.StackTrace}");
                inner = inner.InnerException;
                innerLevel++;
            }

            sb.AppendLine("==============================");
            return sb.ToString();
        }

        #endregion
    }
}
