using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.EditorInput;
using CadSectionTool.Services;
using CadSectionTool.Core;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;
using System.Text;
using CadSectionTool.Commands;

namespace CadSectionTool.UI
{
    public class BatchForm : Form
    {
        private TextBox txtLayer;
        private Button btnStart;
        private NumericUpDown numOffset;
        private Label lblCountPreview;
        private Button btnImportCsv;
        private Button btnSelectProfiles;
        // V3.7.1：批量入口也要看得见、改得动本批将使用的采集选择权。
        private Label lblChoice;
        private Button btnCollectOptions;
        private List<List<Point3d>> _importedProfiles;
        // V365 / C-P0-2 · 选择结果以 DocId + Handle 快照保存，禁止跨命令缓存 ObjectId。
        private string _selectedDocId = string.Empty;
        private List<string> _selectedHandles = new List<string>();
        private bool _useSelected = false;
        private bool _busy = false;

        public BatchForm()
        {
            Initialize();
        }

        private void Initialize()
        {
            // R1 · 控件字体统一走设计 token，消除默认 Microsoft YaHei UI 字号分叉。
            this.Font = CadSectionTool.Core.UiDesignTokens.BodyFont();
            this.Text = "批量切剖面";
            // V3.7.1：下面多出「采集参数回显 + 采集选项」一整块，窗体相应加高。
            this.Size = new Size(380, 320);
            // V3.19.0：可调整大小的窗体必须给最小尺寸，拉小后不再压住说明与按钮。
            this.MinimumSize = new Size(380, 320);
            this.StartPosition = FormStartPosition.CenterParent;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;

            // V3.58.0 · AutoSize Label 实测高约 24px，Top=15 时下沿压到 txtLayer(Top=35) 4px；
            // 固定 18px 高并上移，留出 5px 净距，彻底消除标签压盖输入框。
            Label lbl = new Label { Text = "输入图层名（从该图层读取剖面线）:", Left = 10, Top = 12, Width = 260, Height = 18, AutoSize = false };
            txtLayer = new TextBox { Left = 10, Top = 35, Width = 220, Text = "剖面线" };

            // x: 10..160 / 165..235 / 240..360 —— 三块不再互相遮挡。
            Label lblOffset = new Label { Text = "剖面图水平间距（单位）:", Left = 10, Top = 70, Width = 150, AutoEllipsis = true };
            numOffset = new NumericUpDown { Left = 165, Top = 67, Width = 70, Minimum = 0, Maximum = 100000, Value = 500 };

            btnSelectProfiles = new Button { Text = "选择剖面线", Left = 240, Top = 32, Width = 120 };
            btnSelectProfiles.Click += BtnSelectProfiles_Click;

            btnImportCsv = new Button { Text = "导入 CSV", Left = 240, Top = 67, Width = 120 };
            btnImportCsv.Click += BtnImportCsv_Click;

            lblCountPreview = new Label { Text = "预览：未检测", Left = 10, Top = 105, Width = 350, AutoEllipsis = true, ForeColor = CadSectionTool.Core.UiDesignTokens.TextSecondary };

            lblChoice = new Label
            {
                Left = 10, Top = 130, Width = 350, Height = 56,
                AutoSize = false, AutoEllipsis = true, ForeColor = CadSectionTool.Core.UiDesignTokens.TextPrimary
            };

            btnCollectOptions = new Button { Text = "采集选项…", Left = 240, Top = 192, Width = 120, Height = 25 };
            btnCollectOptions.Click += BtnCollectOptions_Click;

            btnStart = new Button { Text = "开始批量处理", Left = 10, Top = 232, Width = 350 };
            btnStart.Click += BtnStart_Click;

            this.Controls.Add(lbl);
            this.Controls.Add(txtLayer);
            this.Controls.Add(lblOffset);
            this.Controls.Add(numOffset);
            this.Controls.Add(btnSelectProfiles);
            this.Controls.Add(btnImportCsv);
            this.Controls.Add(lblCountPreview);
            this.Controls.Add(lblChoice);
            this.Controls.Add(btnCollectOptions);
            this.Controls.Add(btnStart);

            txtLayer.TabIndex = 0;
            numOffset.TabIndex = 1;
            btnSelectProfiles.TabIndex = 2;
            btnImportCsv.TabIndex = 3;
            btnCollectOptions.TabIndex = 4;
            btnStart.TabIndex = 5;
            this.AcceptButton = btnStart;
            AcadDialogHelper.ConfigureKeys(this, btnStart, null);
            AcadDialogHelper.EnableFontScaling(this);
            AcadDialogHelper.EnableEscapeToClose(this);
            RefreshChoiceLabel();
            // V3.41.3 · 非模态批量窗打开期间，主面板/设置窗仍可改采集源；
            // 回显必须跟全局设置同步，否则用户看到旧模式、实际按新模式执行。
            SettingsService.Instance.SettingsChanged += OnGlobalSettingsChanged;
            this.FormClosed += (s, e) => SettingsService.Instance.SettingsChanged -= OnGlobalSettingsChanged;
            AcadDialogHelper.ApplyUiTokens(this);
        }

        /// <summary>V3.61.0 / F04：批量运行期间锁定的采集参数快照描述，防止窗口回显与执行快照脱钩。</summary>
        private string _lockedChoiceText;

        private void OnGlobalSettingsChanged(object sender, EventArgs e)
        {
            if (lblChoice == null || lblChoice.IsDisposed) return;
            if (_busy)
            {
                // V3.61.0 / F04：本批按启动时快照执行，期间外部改参只影响下一批，
                // 回显保持锁定快照，不跟着实时变化误导用户。
                CadSectionTool.Utils.Logger.Info(
                    "批量运行中采集参数已锁定为启动快照；本次变更仅对下一批生效。");
            }
            AcadDialogHelper.SafeInvoke(this, () => RefreshChoiceLabel());
        }

        /// <summary>V3.7.1：与主面板、QP 命令行读同一份设置，改完立即回显；批量运行期间锁定为启动快照。</summary>
        private void RefreshChoiceLabel()
        {
            if (lblChoice == null || lblChoice.IsDisposed) return;
            if (_busy && !string.IsNullOrEmpty(_lockedChoiceText))
            {
                lblChoice.Text = _lockedChoiceText + "（本批已锁定）";
                return;
            }
            var o = CadSectionTool.Utils.QpProfileOptions.FromSettings(
                SettingsService.Instance.Current);
            lblChoice.Text = CadSectionTool.Core.CollectionChoiceSnapshot.Describe(o);
        }

        private void BtnCollectOptions_Click(object sender, EventArgs e)
        {
            if (_busy) return;
            CollectionOptionsForm dlg = new CollectionOptionsForm();
            AcadDialogHelper.ShowModeless(dlg, () =>
            {
                if (dlg.DialogResult == DialogResult.OK)
                    RefreshChoiceLabel();
                dlg.Dispose();
            });
        }

        private void BtnSelectProfiles_Click(object sender, EventArgs e)
        {
            if (_busy) return;
            try
            {
                Document doc;
                if (!AcadDialogHelper.TryGetActiveDocument(out doc))
                {
                    AcadDialogHelper.WarnNoDocument();
                    return;
                }

                List<string> handles = new List<string>();
                // 编辑器交互期间窗体保持可见，焦点由 AutoCAD 自动交还。
                PromptSelectionResult result = AcadDialogHelper.RunEditorPrompt(
                    this, () => doc.Editor.GetSelection());
                if (result.Status == PromptStatus.OK)
                {
                    foreach (ObjectId id in result.Value.GetObjectIds())
                    {
                        try
                        {
                            string h = id.Handle.ToString();
                            if (!string.IsNullOrEmpty(h)) handles.Add(h);
                        }
                        catch (System.Exception ex)
                        {
                            Utils.Logger.Debug("读取剖面线句柄失败：" + ex.Message);
                        }
                    }
                }

                AcadDialogHelper.RestoreAfterEditor(this);

                if (handles.Count > 0)
                {
                    _selectedDocId = CadSectionTool.Commands.SectionToolCommand.SessionKeyOf(doc);
                    _selectedHandles = handles;
                    _useSelected = true;
                    _importedProfiles = null;
                    lblCountPreview.Text = $"预览：已选择 {handles.Count} 条剖面线";
                    txtLayer.Enabled = false;
                    btnImportCsv.Enabled = false;
                }
                else
                {
                    _selectedDocId = string.Empty;
                    _selectedHandles = new List<string>();
                    _useSelected = false;
                    lblCountPreview.Text = "预览：未选择任何剖面线";
                    txtLayer.Enabled = true;
                    btnImportCsv.Enabled = true;
                }
            }
            catch (Exception ex)
            {
                AcadDialogHelper.RestoreAfterEditor(this);
                Utils.Logger.Error("选择剖面线失败", ex);
                AcadDialogHelper.Error(UiNoticeText.OperationFailed("选择剖面线", ex.Message));
            }
        }

        private void BtnImportCsv_Click(object sender, EventArgs e)
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Filter = "CSV文件 (*.csv)|*.csv|文本文件 (*.txt)|*.txt|所有文件 (*.*)|*.*";
                if (AcadDialogHelper.ShowSystemDialog(dlg, this) != DialogResult.OK) return;

                try
                {
                    // V3.48.0 E3 · 统一走 CsvTextDecoder（UTF-16/UTF-8 BOM/UTF-8/GBK 自动识别），
                    // 避免 File.ReadAllLines 默认 UTF-8 把中文 Windows GBK 分组 ID 解成乱码。
                    string csvText = CadSectionTool.Utils.CsvTextDecoder.Decode(
                        System.IO.File.ReadAllBytes(dlg.FileName));
                    var lines = csvText.Replace("\r\n", "\n").Replace('\r', '\n')
                                       .Split(new[] { '\n' }, StringSplitOptions.None);
                    var groups = new Dictionary<string, List<Point3d>>();
                    int skipped = 0;
                    foreach (var raw in lines)
                    {
                        var line = raw.Trim();
                        if (string.IsNullOrEmpty(line)) continue;
                        string gid;
                        double x, y, z;
                        // 固定区域解析，拒绝 NaN/Infinity 与本地化小数分隔符；跳过行数可见。
                        if (!CadSectionTool.Utils.UiInteractionRules.TryParseCsvPoint(line, out gid, out x, out y, out z))
                        {
                            skipped++;
                            continue;
                        }
                        if (!groups.ContainsKey(gid)) groups[gid] = new List<Point3d>();
                        groups[gid].Add(new Point3d(x, y, z));
                    }

                    _importedProfiles = new List<List<Point3d>>();
                    foreach (var kv in groups)
                    {
                        if (kv.Value.Count >= 2) _importedProfiles.Add(kv.Value);
                    }

                    _useSelected = false;
                    lblCountPreview.Text = $"预览：导入 {_importedProfiles.Count} 条剖面线" +
                        (skipped > 0 ? $"（跳过 {skipped} 行无效数据）" : "");
                    txtLayer.Enabled = true;
                }
                catch (Exception ex)
                {
                    AcadDialogHelper.Error(UiNoticeText.OperationFailed("导入 CSV", ex.Message));
                }
            }
        }

        // V3.38.0：批量作业与进度窗体都由 UI 主线程持有；分步 BeginInvoke 执行，
        // 任何 CAD API / 静态会话都不再从 ThreadPool(MTA) 线程触碰。
        private BatchProcessor.BatchJob _job;
        private BatchProgressForm _progress;

        private void BtnStart_Click(object sender, EventArgs e)
        {
            if (_busy) return;
            // V3.61.0 / F04：启动瞬间锁定采集参数快照描述，与 BatchJob.snapshot 同源。
            _lockedChoiceText = CadSectionTool.Core.CollectionChoiceSnapshot.Describe(
                CadSectionTool.Utils.QpProfileOptions.FromSettings(
                    SettingsService.Instance.Current));
            _busy = true;
            btnStart.Enabled = false;
            RefreshChoiceLabel();
            try
            {
                Document doc;
                if (!AcadDialogHelper.TryGetActiveDocument(out doc))
                {
                    AcadDialogHelper.WarnNoDocument();
                    ResetBusy();
                    return;
                }

                string layer = txtLayer.Text.Trim();
                double offset = (double)numOffset.Value;
                // V3.7.1：批量启动时把本批参数写进日志，与报告首行可对照。
                Utils.Logger.Info("批量开始：" +
                    CadSectionTool.Core.CollectionChoiceSnapshot.Describe(
                        CadSectionTool.Utils.QpProfileOptions.FromSettings(
                            SettingsService.Instance.Current)));
                string selectedDocId = _selectedDocId;
                List<string> selectedHandles = _selectedHandles;
                List<List<Point3d>> imported = _importedProfiles;
                bool useSelected = _useSelected;
                int totalHint = useSelected ? selectedHandles.Count
                    : (imported != null ? imported.Count : 0);

                BatchProgressForm progress = new BatchProgressForm();
                progress.SetMax(totalHint);
                _progress = progress;

                // 非模态工作窗口：批处理期间绘图区保持可操作。
                // ShowModeless 不阻塞，窗口显示后可直接执行 Prepare + 分步启动；
                // 分步调度通过 BeginInvoke 投递回 UI 消息队列，与窗口消息循环共存。
                EventHandler startWork = (s2, e2) =>
                {
                    try
                    {
                        // Prepare 阶段读数据库，同样固定在 UI 主线程；作业创建后按条分步执行。
                        string report;
                        BatchProcessor.BatchJob job;
                        bool prepared;
                        if (useSelected)
                            prepared = BatchProcessor.PrepareSelectedHandles(doc, selectedDocId, selectedHandles, offset, out report, out job);
                        else if (imported != null && imported.Count > 0)
                            prepared = BatchProcessor.PrepareImportedProfiles(doc, imported, offset, out report, out job);
                        else
                            prepared = BatchProcessor.PrepareLayerProfiles(doc, layer, offset, out report, out job);

                        if (!prepared || job == null)
                        {
                            FinishBatch(false, string.IsNullOrEmpty(report) ? "批量任务尚未初始化，请先选择剖面线或导入 CSV。" : report);
                            return;
                        }

                        _job = job;
                        Utils.Logger.Info("批量执行固定在 AutoCAD UI 主线程，线程ID=" +
                            System.Threading.Thread.CurrentThread.ManagedThreadId +
                            "（V3.45.0 分步调度，总计 " + job.Total + " 条）");
                        QueueNextBatchStep();
                    }
                    catch (Exception ex)
                    {
                        Utils.Logger.Error("批量处理启动失败", ex);
                        FinishBatch(false, UiNoticeText.OperationFailed("批量处理启动", ex.Message));
                    }
                };
                AcadDialogHelper.ShowModeless(progress);
                // 非模态下立即启动；BatchCancelled 会在每步检查 IsClosed/CancelRequested。
                startWork(this, EventArgs.Empty);
            }
            catch (Exception ex)
            {
                Utils.Logger.Error("批量处理启动失败", ex);
                FinishBatch(false, UiNoticeText.OperationFailed("批量处理启动", ex.Message));
            }
        }

        /// <summary>把下一条剖面投递回 UI 消息循环：步与步之间进度条可刷新、取消按钮可响应。</summary>
        private void QueueNextBatchStep()
        {
            if (_job == null) return;
            BatchProgressForm progress = _progress;
            bool cancelled = BatchCancelled(progress);
            if (cancelled)
            {
                FinishBatch(false, _job.Finish(true));
                return;
            }
            if (!IsHandleCreated)
            {
                FinishBatch(false, _job.Finish(false) + "\n[剖面工具] 批量窗口句柄无效，已停止。");
                return;
            }
            BeginInvoke(new Action(RunNextBatchStep));
        }

        /// <summary>单步执行；二次校验线程亲和性，任何非 UI 线程命中都会重新投递。</summary>
        private void RunNextBatchStep()
        {
            bool onUiThread = !InvokeRequired;
            if (BatchThreadPolicy.MustMarshalToUiThread(onUiThread))
            {
                BeginInvoke(new Action(RunNextBatchStep));
                return;
            }
            if (_job == null) return;

            BatchProgressForm progress = _progress;
            bool cancelled = BatchCancelled(progress);
            if (cancelled)
            {
                FinishBatch(false, _job.Finish(true));
                return;
            }

            try
            {
                Func<bool> keepGoing = () => !BatchCancelled(progress);
                Action<int, string> onProgress = (idx, msg) =>
                {
                    if (!progress.IsClosed && !progress.IsDisposed) progress.ReportProgress(idx, msg);
                };

                BatchProcessor.BatchStepOutcome outcome = _job.RunOne(onProgress, keepGoing);
                bool nowCancelled = BatchCancelled(progress);
                if (!BatchThreadPolicy.ShouldStartNext(_job.NextIndex, _job.Total, nowCancelled) || outcome.Done)
                {
                    // 全部剖面已跑完时不再标成"取消"，避免末条完成后点取消收到误导报告。
                    bool reportCancelled = nowCancelled && !_job.IsFinished;
                    FinishBatch(_job.Succeeded > 0, _job.Finish(reportCancelled));
                    return;
                }
                QueueNextBatchStep();
            }
            catch (Exception ex)
            {
                Utils.Logger.Error("批量主线程步骤异常", ex);
                FinishBatch(false, _job.Finish(false));
            }
        }

        private static bool BatchCancelled(BatchProgressForm progress)
        {
            return progress == null || progress.CancelRequested || progress.IsClosed;
        }

        /// <summary>收尾统一在 UI 线程完成：关闭进度窗体、恢复按钮状态、回显最终报告。</summary>
        private void FinishBatch(bool ok, string report)
        {
            BatchProgressForm progress = _progress;
            BatchProcessor.BatchJob job = _job;
            _progress = null;
            _job = null;
            if (progress != null)
            {
                try
                {
                    if (!progress.IsDisposed) progress.Close();
                    progress.Dispose();
                }
                catch (System.Exception ignoredEx)
                {
                    CadSectionTool.Utils.Logger.Debug(CadSectionTool.Utils.Logger.IgnoredExceptionPrefix + ignoredEx.Message);
                }
            }
            ResetBusy();
            string finalReport = report ?? (job == null ? "批量处理未完成。" : job.Finish(false));
            // C07 · 结果框按「失败置顶 + 成功折叠」重排，完整逐条明细仍保留在日志文件。
            string shown = BatchResultSummaryForDialog(finalReport, ok);
            // 标题保持对外稳定口径（R2/F03 烟测按标题精确匹配清理模态框），
            // 失败信息放在正文，不改标题，避免破坏自动化契约。
            // 2026-12-12 底层修复：批量结果写命令行，不弹模态框锁 CAD。
            AcadDialogHelper.Info(CadSectionTool.Core.UiNoticeText.BatchFinished(ok, shown));
        }

        /// <summary>
        /// C07 · 把 BatchJob.Finish() 的报告拆成"统计首行 + 逐条明细"，
        /// 交给 BatchResultSummary 重排。原始报告（完整明细）仍写入日志，不在结果框重复长堆栈。
        /// </summary>
        private static string BatchResultSummaryForDialog(string report, bool ok)
        {
            if (string.IsNullOrEmpty(report)) return ok ? "批量处理完成。" : "批量处理未完成。";
            string[] raw = report.Replace("\r\n", "\n").Split('\n');
            string header = raw.Length > 0 ? raw[0] : (ok ? "批量处理完成" : "批量处理结果");
            var lines = new List<string>();
            for (int i = 1; i < raw.Length; i++) lines.Add(raw[i]);
            return BatchResultSummary.Build(header, lines);
        }

        private static int CountFailuresForDialog(string report)
        {
            if (string.IsNullOrEmpty(report)) return 0;
            string[] raw = report.Replace("\r\n", "\n").Split('\n');
            var lines = new List<string>();
            for (int i = 1; i < raw.Length; i++) lines.Add(raw[i]);
            return BatchResultSummary.CountFailures(lines);
        }

        private void ResetBusy()
        {
            _busy = false;
            _lockedChoiceText = "";
            if (!btnStart.IsDisposed) btnStart.Enabled = true;
            RefreshChoiceLabel();
        }
    }
}
