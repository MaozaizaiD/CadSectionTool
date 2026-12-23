using System;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;

namespace CadSectionTool.Core
{
    /// <summary>
    /// AutoCAD 侧进度接收器（V3.3.0）。
    /// 纯规则在 ProgressGuard，这里只把状态写到命令行并对外提供取消入口。
    /// 不使用 Application.DoEvents，也不杀线程：取消由界面按钮调用 Cancel()，
    /// 采集循环在段边界检查 Cancelled 后自然退出。
    /// </summary>
    internal sealed class QpRuntimeProgress
    {
        private readonly ProgressState _state = ProgressState.Start();
        private int _lastBucket = -1;

        public ProgressState State { get { return _state; } }
        public bool Cancelled { get { return _state.Cancelled; } }
        public int StepCount { get { return _state.StepCount; } }

        public bool Report(ProgressPhase phase, double percent)
        {
            string reason;
            if (!ProgressGuard.Report(_state, phase, percent, out reason))
            {
                CadSectionTool.Utils.Logger.Warning("进度报告被拒绝：" + reason);
                return false;
            }

            int bucket = (int)(percent / 10.0);
            if (bucket != _lastBucket)
            {
                _lastBucket = bucket;
                try
                {
                    Editor ed = Application.DocumentManager.MdiActiveDocument.Editor;
                    ed.WriteMessage("\n[剖面工具] " + phase.ToString() + " " +
                                    percent.ToString("F0", System.Globalization.CultureInfo.InvariantCulture) + "%");
                }
                catch (System.Exception ignoredEx)
                { CadSectionTool.Utils.Logger.Debug(CadSectionTool.Utils.Logger.IgnoredExceptionPrefix + ignoredEx.Message); }
            }
            return true;
        }

        public void Cancel()
        {
            ProgressGuard.Cancel(_state);
        }

        public string Finish()
        {
            Report(ProgressPhase.Draw, 90.0);
            Report(ProgressPhase.Done, 100.0);
            return "进度完成：" + _state.StepCount.ToString() + " 步";
        }

        /// <summary>异常时给可复现的最小诊断信息，不包含文件名、项目名、坐标。</summary>
        public static string Diagnose(string command, int layerCount, int entityCount)
        {
            return ProgressGuard.CrashReport(command, layerCount, entityCount,
                typeof(QpRuntimeProgress).Assembly.GetName().Version.ToString());
        }
    }
}
