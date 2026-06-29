using System;
using System.IO;
using Autodesk.AutoCAD.ApplicationServices;

namespace CadSectionTool.Utils
{
    /// <summary>
    /// 简单日志类
    /// 记录操作日志和错误信息到文件和命令行
    /// </summary>
    public static class Logger
    {
        #region 字段

        private static string _logFilePath;
        private static readonly object _lockObj = new object();
        private static bool _initialized = false;

        #endregion

        #region 属性

        /// <summary>
        /// 日志文件路径
        /// 默认在用户临时目录下
        /// </summary>
        public static string LogFilePath
        {
            get
            {
                if (string.IsNullOrEmpty(_logFilePath))
                {
                    string tempDir = Path.GetTempPath();
                    _logFilePath = Path.Combine(tempDir, "CadSectionTool.log");
                }
                return _logFilePath;
            }
            set { _logFilePath = value; }
        }

        /// <summary>
        /// 是否启用调试日志
        /// </summary>
        public static bool IsDebugEnabled
        {
            get
            {
#if DEBUG
                return true;
#else
                return false;
#endif
            }
        }

        #endregion

        #region 公共方法

        /// <summary>
        /// 记录调试信息（仅Debug版本生效）
        /// </summary>
        public static void Debug(string message)
        {
#if DEBUG
            WriteLog("DEBUG", message);
#endif
        }

        /// <summary>
        /// 记录一般信息
        /// </summary>
        public static void Info(string message)
        {
            WriteLog("INFO", message);
        }

        /// <summary>
        /// 记录警告信息
        /// </summary>
        public static void Warning(string message)
        {
            WriteLog("WARN", message);
        }

        /// <summary>
        /// 记录错误信息
        /// </summary>
        public static void Error(string message)
        {
            WriteLog("ERROR", message);
        }

        /// <summary>
        /// 记录错误信息（带异常）
        /// </summary>
        public static void Error(string message, Exception ex)
        {
            WriteLog("ERROR", $"{message}\n异常类型：{ex.GetType().Name}\n异常消息：{ex.Message}\n堆栈：{ex.StackTrace}");
        }

        #endregion

        #region 私有方法

        /// <summary>
        /// 写入日志
        /// </summary>
        private static void WriteLog(string level, string message)
        {
            try
            {
                // 初始化日志文件头（首次）
                if (!_initialized)
                {
                    lock (_lockObj)
                    {
                        if (!_initialized)
                        {
                            if (File.Exists(LogFilePath))
                            {
                                // 文件超过1MB则清空
                                FileInfo fi = new FileInfo(LogFilePath);
                                if (fi.Length > 1024 * 1024)
                                {
                                    File.Delete(LogFilePath);
                                }
                            }

                            // 写入启动标记
                            string startMsg = $"\n========== {DateTime.Now:yyyy-MM-dd HH:mm:ss} 插件启动 ==========\n";
                            File.AppendAllText(LogFilePath, startMsg);
                            _initialized = true;
                        }
                    }
                }

                // 格式化日志
                string logLine = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] [{level}] {message}\n";

                // 写入文件（加锁防止并发）
                lock (_lockObj)
                {
                    File.AppendAllText(LogFilePath, logLine);
                }
            }
            catch
            {
                // 日志写入失败，静默处理，不能因为日志影响主功能
            }
        }

        #endregion
    }
}
