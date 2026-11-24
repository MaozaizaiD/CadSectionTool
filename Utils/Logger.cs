using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Autodesk.AutoCAD.ApplicationServices;

namespace CadSectionTool.Utils
{
    public enum LogLevel
    {
        Trace = 0,
        Debug = 1,
        Info = 2,
        Warning = 3,
        Error = 4,
        Fatal = 5
    }

    public static class Logger
    {
        #region 字段

        private static string _logFilePath;
        private static readonly object _lockObj = new object();
        private static bool _initialized = false;
        private static LogLevel _currentLevel = LogLevel.Debug;
        private static bool _outputToCommandLine = true;
        private static readonly Stopwatch _performanceWatch = new Stopwatch();

        // N0 · 分段计时：每段独立 Stopwatch，避免旧的单实例 _performanceWatch 在多段
        // 串联时被后续 Start 重置。纯函数格式规则放在 Core/PhaseTiming.cs。
        private static readonly Dictionary<string, Stopwatch> _phaseWatches =
            new Dictionary<string, Stopwatch>();
        private static readonly Dictionary<string, double> _phaseMs =
            new Dictionary<string, double>();
        private static readonly List<string> _phaseOrder = new List<string>();
        private static bool _phaseTimingEnabled = CadSectionTool.Core.PhaseTiming.DefaultEnabled;

        #endregion

        #region 属性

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

        public static LogLevel CurrentLevel
        {
            get { return _currentLevel; }
            set { _currentLevel = value; }
        }

        public static bool OutputToCommandLine
        {
            get { return _outputToCommandLine; }
            set { _outputToCommandLine = value; }
        }

        public static bool IsDebugEnabled
        {
            get
            {
#if DEBUG
                return _currentLevel <= LogLevel.Debug;
#else
                return false;
#endif
            }
        }

        #endregion

        #region 公共方法

        public static void Trace(string message)
        {
            if (_currentLevel > LogLevel.Trace) return;
            WriteLog("TRACE", message);
        }

        public static void Debug(string message)
        {
            if (_currentLevel > LogLevel.Debug) return;
#if DEBUG
            WriteLog("DEBUG", message);
#endif
        }

        public static void Info(string message)
        {
            if (_currentLevel > LogLevel.Info) return;
            WriteLog("INFO", message);
        }

        public static void Warning(string message)
        {
            if (_currentLevel > LogLevel.Warning) return;
            WriteLog("WARN", message);
        }

        public static void Error(string message)
        {
            if (_currentLevel > LogLevel.Error) return;
            WriteLog("ERROR", message);
        }

        public static void Error(string message, Exception ex)
        {
            if (_currentLevel > LogLevel.Error) return;
            string stackTrace = ex.StackTrace ?? "无堆栈信息";
            string innerMsg = ex.InnerException != null ? $"\n内部异常：{ex.InnerException.Message}" : "";
            WriteLog("ERROR", $"{message}\n异常类型：{ex.GetType().Name}\n异常消息：{ex.Message}{innerMsg}\n堆栈：{stackTrace}");
        }

        public static void Fatal(string message)
        {
            WriteLog("FATAL", message);
        }

        public static void Fatal(string message, Exception ex)
        {
            string stackTrace = ex.StackTrace ?? "无堆栈信息";
            string innerMsg = ex.InnerException != null ? $"\n内部异常：{ex.InnerException.Message}" : "";
            WriteLog("FATAL", $"{message}\n异常类型：{ex.GetType().Name}\n异常消息：{ex.Message}{innerMsg}\n堆栈：{stackTrace}");
        }

        public static void StartPerformanceTimer(string operationName)
        {
            _performanceWatch.Reset();
            _performanceWatch.Start();
            Info($"[{operationName}] 开始执行");
        }

        public static void StopPerformanceTimer(string operationName)
        {
            _performanceWatch.Stop();
            double ms = _performanceWatch.Elapsed.TotalMilliseconds;
            double sec = _performanceWatch.Elapsed.TotalSeconds;
            string timeStr = ms < 1000 ? $"{ms:F2}ms" : $"{sec:F2}s";
            Info($"[{operationName}] 执行完成，耗时: {timeStr}");
        }

        /// <summary>N0 回退开关：置 false 后不产生任何分段日志，回到 V3.13.0 日志形态。</summary>
        public static bool PhaseTimingEnabled
        {
            get { return _phaseTimingEnabled; }
            set { _phaseTimingEnabled = value; }
        }

        /// <summary>清空上一次出图的分段数据。每次剖面流程开始时调用一次。</summary>
        public static void ResetPhases()
        {
            lock (_lockObj)
            {
                _phaseWatches.Clear();
                _phaseMs.Clear();
                _phaseOrder.Clear();
            }
        }

        /// <summary>开始一个命名分段；同名分段重开时覆盖，不重复计入顺序表。</summary>
        public static void StartPhase(string name)
        {
            if (!_phaseTimingEnabled) return;
            string key = CadSectionTool.Core.PhaseTiming.Sanitize(name);
            lock (_lockObj)
            {
                if (!_phaseOrder.Contains(key)) _phaseOrder.Add(key);
                Stopwatch w = new Stopwatch();
                w.Start();
                _phaseWatches[key] = w;
            }
        }

        /// <summary>结束一个命名分段，返回毫秒数；未开始的分段返回 0。</summary>
        public static double StopPhase(string name)
        {
            if (!_phaseTimingEnabled) return 0.0;
            string key = CadSectionTool.Core.PhaseTiming.Sanitize(name);
            double ms = 0.0;
            lock (_lockObj)
            {
                Stopwatch w;
                if (_phaseWatches.TryGetValue(key, out w))
                {
                    w.Stop();
                    ms = w.Elapsed.TotalMilliseconds;
                    _phaseMs[key] = ms;
                    _phaseWatches.Remove(key);
                }
            }
            Info($"[{key}] 耗时 {CadSectionTool.Core.PhaseTiming.Format(ms)}");
            return ms;
        }

        /// <summary>按固定顺序输出三段耗时与合计，返回汇总文案。</summary>
        public static string LogPhaseSummary(string title)
        {
            if (!_phaseTimingEnabled) return "";
            string[] names;
            double[] parts;
            lock (_lockObj)
            {
                names = _phaseOrder.ToArray();
                parts = new double[names.Length];
                for (int i = 0; i < names.Length; i++)
                {
                    double v;
                    parts[i] = _phaseMs.TryGetValue(names[i], out v) ? v : 0.0;
                }
            }
            string summary = CadSectionTool.Core.PhaseTiming.Summary(names, parts);
            Info("[" + title + "] " + summary);
            return summary;
        }

        public static void LogKeyPath(string message)
        {
            WriteLog("KEYPATH", $"===== {message} =====");
        }

        public static void LogSectionStart(string sectionName)
        {
            WriteLog("SECTION", $"---------- {sectionName} 开始 ----------");
        }

        public static void LogSectionEnd(string sectionName)
        {
            WriteLog("SECTION", $"---------- {sectionName} 结束 ----------");
        }

        #endregion

        #region 私有方法

        private static void WriteLog(string level, string message)
        {
            try
            {
                if (!_initialized)
                {
                    lock (_lockObj)
                    {
                        if (!_initialized)
                        {
                            if (File.Exists(LogFilePath))
                            {
                                FileInfo fi = new FileInfo(LogFilePath);
                                if (fi.Length > 5 * 1024 * 1024)
                                {
                                    string backupPath = LogFilePath + ".bak";
                                    if (File.Exists(backupPath))
                                        File.Delete(backupPath);
                                    File.Move(LogFilePath, backupPath);
                                }
                            }

                            string startMsg = $"\n========== {DateTime.Now:yyyy-MM-dd HH:mm:ss} 插件启动 ==========\n";
                            startMsg += $"日志级别: {_currentLevel}\n";
                            startMsg += $"命令行输出: {_outputToCommandLine}\n";
                            startMsg += $"------------------------\n";
                            File.AppendAllText(LogFilePath, startMsg);
                            _initialized = true;
                        }
                    }
                }

                string logLine = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] [{level}] {message}\n";

                lock (_lockObj)
                {
                    File.AppendAllText(LogFilePath, logLine);
                }

                if (_outputToCommandLine && (level == "ERROR" || level == "FATAL"))
                {
                    try
                    {
                        Document doc = Application.DocumentManager.MdiActiveDocument;
                        if (doc != null)
                        {
                            doc.Editor.WriteMessage($"\n[CadSectionTool {level}] {message}\n");
                        }
                    }
                    catch { /* 日志通道自身失败时不得再调用日志，避免递归 */ }
                }
            }
            catch { /* 日志通道自身失败时不得再调用日志，避免递归 */ }
        }

        #endregion
    }
}
