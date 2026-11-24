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
        // 选择结果必须保存为字段：旧实现只在局部变量里统计数量，开始处理时又要求用户重选一次。
        private ObjectIdCollection _selectedIds = new ObjectIdCollection();
        private bool _useSelected = false;
        private bool _busy = false;

        public BatchForm()
        {
            Initialize();
        }

        private void Initialize()
        {
            this.Text = "批量切剖面";
            // V3.7.1：下面多出「采集参数回显 + 采集选项」一整块，窗体相应加高。
            this.Size = new Size(380, 320);
            // V3.19.0：可调整大小的窗体必须给最小尺寸，拉小后不再压住说明与按钮。
            this.MinimumSize = new Size(380, 320);
            this.StartPosition = FormStartPosition.CenterParent;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;

            Label lbl = new Label { Text = "输入图层名（从该图层读取剖面线）:", Left = 10, Top = 15, Width = 260 };
            txtLayer = new TextBox { Left = 10, Top = 35, Width = 220, Text = "剖面线" };

            // x: 10..160 / 165..235 / 240..360 —— 三块不再互相遮挡。
            Label lblOffset = new Label { Text = "剖面图水平间距（单位）:", Left = 10, Top = 70, Width = 150, AutoEllipsis = true };
            numOffset = new NumericUpDown { Left = 165, Top = 67, Width = 70, Minimum = 0, Maximum = 100000, Value = 500 };

            btnSelectProfiles = new Button { Text = "选择剖面线", Left = 240, Top = 32, Width = 120 };
            btnSelectProfiles.Click += BtnSelectProfiles_Click;

            btnImportCsv = new Button { Text = "导入 CSV", Left = 240, Top = 67, Width = 120 };
            btnImportCsv.Click += BtnImportCsv_Click;

            lblCountPreview = new Label { Text = "预览: 未检测", Left = 10, Top = 105, Width = 350, AutoEllipsis = true, ForeColor = Color.Gray };

            lblChoice = new Label
            {
                Left = 10, Top = 130, Width = 350, Height = 56,
                AutoSize = false, AutoEllipsis = true, ForeColor = Color.DarkSlateGray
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
        }

        /// <summary>V3.7.1：与主面板、QP 命令行读同一份设置，改完立即回显。</summary>
        private void RefreshChoiceLabel()
        {
            var o = CadSectionTool.Utils.QpProfileOptions.FromSettings(
                SettingsService.Instance.Current);
            lblChoice.Text = CadSectionTool.Core.CollectionChoiceSnapshot.Describe(o);
        }

        private void BtnCollectOptions_Click(object sender, EventArgs e)
        {
            if (_busy) return;
            using (CollectionOptionsForm dlg = new CollectionOptionsForm())
            {
                if (AcadDialogHelper.ShowModal(dlg) == DialogResult.OK)
                    RefreshChoiceLabel();
            }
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

                ObjectIdCollection ids = new ObjectIdCollection();
                // 编辑器交互期间窗体保持可见，焦点由 AutoCAD 自动交还。
                PromptSelectionResult result = AcadDialogHelper.RunEditorPrompt(
                    this, () => doc.Editor.GetSelection());
                if (result.Status == PromptStatus.OK)
                {
                    foreach (ObjectId id in result.Value.GetObjectIds())
                        ids.Add(id);
                }

                AcadDialogHelper.RestoreAfterEditor(this);

                if (ids.Count > 0)
                {
                    _selectedIds = ids;
                    _useSelected = true;
                    _importedProfiles = null;
                    lblCountPreview.Text = $"预览: 已选择 {ids.Count} 个对象";
                    txtLayer.Enabled = false;
                    btnImportCsv.Enabled = false;
                }
                else
                {
                    _selectedIds = new ObjectIdCollection();
                    _useSelected = false;
                    lblCountPreview.Text = "预览: 未选择任何对象";
                    txtLayer.Enabled = true;
                    btnImportCsv.Enabled = true;
                }
            }
            catch (Exception ex)
            {
                AcadDialogHelper.RestoreAfterEditor(this);
                Utils.Logger.Error("选择剖面线失败", ex);
                MessageBox.Show("选择失败: " + ex.Message, "错误");
            }
        }

        private void BtnImportCsv_Click(object sender, EventArgs e)
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Filter = "CSV文件 (*.csv)|*.csv|文本文件 (*.txt)|*.txt|所有文件 (*.*)|*.*";
                if (dlg.ShowDialog() != DialogResult.OK) return;

                try
                {
                    var lines = System.IO.File.ReadAllLines(dlg.FileName);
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
                    lblCountPreview.Text = $"预览: 导入 {_importedProfiles.Count} 条剖面线" +
                        (skipped > 0 ? $"（跳过 {skipped} 行无效数据）" : "");
                    txtLayer.Enabled = true;
                }
                catch (Exception ex)
                {
                    MessageBox.Show("导入CSV失败: " + ex.Message, "错误");
                }
            }
        }

        private void BtnStart_Click(object sender, EventArgs e)
        {
            if (_busy) return;
            _busy = true;
            btnStart.Enabled = false;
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
                ObjectIdCollection selectedIds = _selectedIds;
                List<List<Point3d>> imported = _importedProfiles;
                bool useSelected = _useSelected;
                int totalHint = useSelected ? selectedIds.Count
                    : (imported != null ? imported.Count : 0);

                BatchProgressForm progress = new BatchProgressForm();
                progress.SetMax(totalHint);
                AcadDialogHelper.ShowModeless(progress);

                System.Threading.ThreadPool.QueueUserWorkItem(_ =>
                {
                    string report = "批量处理未完成。";
                    bool ok = false;
                    try
                    {
                        // 取消按钮与关闭进度窗体都能真正中断后续剖面。
                        Func<bool> keepGoing = () => !progress.CancelRequested && !progress.IsClosed;
                        Action<int, string> onProgress = (idx, msg) =>
                        {
                            if (!progress.IsClosed && !progress.IsDisposed)
                                progress.ReportProgress(idx, msg);
                        };

                        if (useSelected)
                            ok = BatchProcessor.ProcessSelectedProfiles(doc, selectedIds, offset, out report, onProgress, keepGoing);
                        else if (imported != null && imported.Count > 0)
                            ok = BatchProcessor.ProcessImportedProfiles(doc, imported, offset, out report, onProgress, keepGoing);
                        else
                            ok = BatchProcessor.ProcessLayerProfiles(doc, layer, offset, out report, onProgress, keepGoing);
                    }
                    catch (Exception ex)
                    {
                        report = "批量处理异常：" + ex.Message;
                        Utils.Logger.Error("批量处理后台线程异常", ex);
                    }
                    finally
                    {
                        // 窗体的 Close/Dispose 与所有控件访问统一投递回 UI 线程，
                        // 避免后台 using 提前 Dispose、UI 线程再 Close 已释放窗体。
                        string finalReport = report;
                        bool finalOk = ok;
                        AcadDialogHelper.SafeInvoke(this, () =>
                        {
                            try
                            {
                                if (!progress.IsDisposed) progress.Close();
                                progress.Dispose();
                            }
                            catch (System.Exception ignoredEx) { CadSectionTool.Utils.Logger.Debug("已忽略非关键异常：" + ignoredEx.Message); }
                            ResetBusy();
                            MessageBox.Show(finalReport, finalOk ? "成功" : "批量处理结果",
                                MessageBoxButtons.OK,
                                finalOk ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                        });
                    }
                });
            }
            catch (Exception ex)
            {
                ResetBusy();
                Utils.Logger.Error("批量处理启动失败", ex);
                MessageBox.Show("批量处理启动失败: " + ex.Message, "错误");
            }
        }

        private void ResetBusy()
        {
            _busy = false;
            if (!btnStart.IsDisposed) btnStart.Enabled = true;
        }
    }
}
