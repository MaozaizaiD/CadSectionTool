using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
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
        private List<List<Autodesk.AutoCAD.Geometry.Point3d>> _importedProfiles;

        public BatchForm()
        {
            Initialize();
        }

        private void Initialize()
        {
            this.Text = "批量切剖面";
            this.Size = new Size(360, 180);
            this.StartPosition = FormStartPosition.CenterParent;

            Label lbl = new Label { Text = "按图层批量处理（图层名）:", Left = 10, Top = 15, Width = 200 };
            txtLayer = new TextBox { Left = 10, Top = 35, Width = 220, Text = "等高线" };

            Label lblOffset = new Label { Text = "剖面图水平偏移 (单位):", Left = 10, Top = 65, Width = 200 };
            numOffset = new NumericUpDown { Left = 180, Top = 62, Width = 100, Minimum = 0, Maximum = 100000, Value = 500 };

            btnStart = new Button { Text = "开始批量处理", Left = 10, Top = 100, Width = 120 };
            btnStart.Click += BtnStart_Click;

            lblCountPreview = new Label { Text = "预览: 未计算", Left = 140, Top = 105, Width = 200 };

            btnImportCsv = new Button { Text = "导入 CSV", Left = 140, Top = 62, Width = 100 };
            btnImportCsv.Click += BtnImportCsv_Click;

            this.Controls.Add(lbl);
            this.Controls.Add(txtLayer);
            this.Controls.Add(lblOffset);
            this.Controls.Add(numOffset);
            this.Controls.Add(btnStart);
            this.Controls.Add(lblCountPreview);
            this.Controls.Add(btnImportCsv);
        }

        private void BtnImportCsv_Click(object sender, EventArgs e)
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Filter = "CSV 文件 (*.csv)|*.csv|文本文件 (*.txt)|*.txt|所有文件 (*.*)|*.*";
                if (dlg.ShowDialog() != DialogResult.OK) return;

                try
                {
                    var lines = System.IO.File.ReadAllLines(dlg.FileName);
                    var groups = new Dictionary<string, List<Autodesk.AutoCAD.Geometry.Point3d>>();
                    foreach (var raw in lines)
                    {
                        var line = raw.Trim();
                        if (string.IsNullOrEmpty(line)) continue;
                        var parts = line.Split(new char[] { ',', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                        if (parts.Length < 3) continue;
                        string gid = parts[0].Trim();
                        if (!double.TryParse(parts[1], out double x)) continue;
                        if (!double.TryParse(parts[2], out double y)) continue;
                        double z = 0;
                        if (parts.Length >= 4) double.TryParse(parts[3], out z);
                        if (!groups.ContainsKey(gid)) groups[gid] = new List<Autodesk.AutoCAD.Geometry.Point3d>();
                        groups[gid].Add(new Autodesk.AutoCAD.Geometry.Point3d(x, y, z));
                    }

                    _importedProfiles = new List<List<Autodesk.AutoCAD.Geometry.Point3d>>();
                    foreach (var kv in groups)
                    {
                        if (kv.Value.Count >= 2) _importedProfiles.Add(kv.Value);
                    }

                    lblCountPreview.Text = $"预览: 导入 {_importedProfiles.Count} 条剖面";
                }
                catch (Exception ex)
                {
                    MessageBox.Show("导入CSV失败: " + ex.Message, "错误");
                }
            }
        }

        private void BtnStart_Click(object sender, EventArgs e)
        {
            this.Enabled = false;
            try
            {
                Document doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc == null) { MessageBox.Show("未检测到活动文档。", "错误"); this.Enabled = true; return; }

                string layer = txtLayer.Text.Trim();
                double offset = (double)numOffset.Value;

                // Start batch on background thread to avoid UI blocking
                System.Threading.ThreadPool.QueueUserWorkItem(_ =>
                {
                    string report;
                    bool ok;
                    using (var progress = new UI.BatchProgressForm())
                    {
                        this.BeginInvoke(new Action(() => progress.Show(this)));

                        ok = BatchProcessor.ProcessLayerProfiles(doc, layer, offset, out report, (idx, msg) =>
                        {
                            progress.ReportProgress(idx, msg);
                        });

                        this.BeginInvoke(new Action(() => progress.Close()));
                    }

                    this.BeginInvoke(new Action(() =>
                    {
                        MessageBox.Show(report, ok ? "完成" : "错误");
                        this.DialogResult = ok ? DialogResult.OK : DialogResult.None;
                        this.Close();
                    }));
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show("启动批量处理失败: " + ex.Message, "错误");
                this.Enabled = true;
            }
        }

        private bool ProcessImportedProfiles(Document doc, List<List<Autodesk.AutoCAD.Geometry.Point3d>> profiles, double offset, out string report)
        {
            StringBuilder sb = new StringBuilder();
            int idx = 0;
            foreach (var verts in profiles)
            {
                idx++;
                SectionData sd = new SectionData(verts);
                double buf = Services.SettingsService.Instance.Current.ScanBufferUnits;
                if (Services.SettingsService.Instance.Current.BufferAsPercent)
                    buf = (Services.SettingsService.Instance.Current.BufferPercent / 100.0) * sd.TotalLength;

                Extents3d scanExt = CadSectionTool.Utils.GeometryHelper.GetExtents(verts, buf);
                ContourScanner scanner = new ContourScanner(doc.Database);
                scanner.IgnoreZeroElevation = true;
                var contours = scanner.ScanInExtents(scanExt);

                IntersectionCalculator calc = new IntersectionCalculator();
                calc.RemoveZeroElevation = true;
                calc.MaxIntersectionCount = 10000;

                var pts = calc.Calculate(sd, contours);
                sd.ClearPoints();
                sd.AddPoints(pts);

                if (sd.PointCount < 2)
                {
                    sb.AppendLine($"导入第{idx}条：交点不足，跳过。");
                    continue;
                }

                Point3d insert = new Point3d(idx * offset, 0, 0);
                SectionToolCommand.SaveCurrentSectionData(doc, sd);
                bool ok = false;
                using (DocumentLock dl = doc.LockDocument())
                {
                    ok = SectionToolCommand.GenerateProfileDirect(doc, insert, out string msg);
                    sb.AppendLine($"第{idx}条：{(ok ? "成功" : "失败 - " + msg)}");
                }
            }

            report = sb.ToString();
            return true;
        }
    }
}
