using System;

namespace CadSectionTool.Core
{
    /// <summary>
    /// C06 · 日志滚动的确定性判据（CAD-free，可单测）。
    ///
    /// 约束：滚动只在超过阈值时发生，检查按写入行数节流（每 CheckIntervalLines 行查一次），
    /// 避免每行 Stat 文件造成 IO 抖动；单次 R2/F03 烟测日志量远低于 5MB，不触发滚动，
    /// 因此既有按 offset 只读本次日志的判据不受影响。
    /// </summary>
    public static class LogRotationPolicy
    {
        /// <summary>默认阈值 5MB，与旧版初始化检查一致。</summary>
        public const long DefaultMaxBytes = 5L * 1024L * 1024L;

        /// <summary>每写入多少行检查一次文件大小，避免逐行 IO；单测可注入。</summary>
        public const int DefaultCheckIntervalLines = 128;

        /// <summary>保留的滚动备份后缀；只保留最近一份，防止无限堆积。</summary>
        public const string BackupSuffix = ".log.1";

        public static long NormalizeMaxBytes(long configured)
        {
            return configured <= 0 ? DefaultMaxBytes : configured;
        }

        public static int NormalizeInterval(int configured)
        {
            return configured <= 0 ? DefaultCheckIntervalLines : configured;
        }

        /// <summary>是否应在本次检查触发滚动：严格大于阈值才滚，等于不滚。</summary>
        public static bool ShouldRotate(long currentBytes, long maxBytes)
        {
            long limit = NormalizeMaxBytes(maxBytes);
            return currentBytes > limit;
        }

        /// <summary>节流判据：第 counter 行写入后是否到了检查点（counter 从 1 起）。</summary>
        public static bool IsCheckDue(int linesSinceCheck, int interval)
        {
            int step = NormalizeInterval(interval);
            return linesSinceCheck >= step;
        }

        public static string BackupPathFor(string logPath)
        {
            return string.IsNullOrEmpty(logPath) ? logPath : logPath + BackupSuffix;
        }
    }
}
