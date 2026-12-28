using System;

namespace CadSectionTool.Core
{
    /// <summary>
    /// V367 / C-P2-2 + U-F2 · 批量高程除数校验（CAD-free 纯函数）。
    /// 近零除数在子窗确定前拦截，杜绝回调里静默跳过导致"点了确定却没变化"。
    /// </summary>
    public static class BatchAdjustPolicy
    {
        public const double DivisorFloor = 0.0001;

        public static bool IsValidDivisor(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value) &&
                   Math.Abs(value) > DivisorFloor;
        }
    }
}
