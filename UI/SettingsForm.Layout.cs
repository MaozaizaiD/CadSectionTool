using System;
using System.Drawing;
using System.Windows.Forms;
using CadSectionTool.Core;

namespace CadSectionTool.UI
{
    /// <summary>
    /// 设置窗体 V3.20.6 分部：界面布局可调项。
    ///
    /// 用户真机反馈「交点数据预览及操作日志窗口显示太小了，底部一大片空白，
    /// 要不你弄个什么编辑窗口，我自己来调」：本页给出三个可直接编辑的数值，
    /// 让表格与日志的基准高度、多余净高的分配比例都能由用户自己定。
    ///
    /// 只写草稿 _settings；点「确定」由 SaveSettings → SaveLayoutSettings 统一落盘，
    /// 不产生第二个设置写入口。数值下限/上限与 Core.PanelLayoutEngine 同源，
    /// 主面板 ResolveElastic 还会再夹一次，手改 settings.json 也不会出现负高度。
    /// </summary>
    public partial class SettingsForm
    {
        private TabPage tabLayout;
        private NumericUpDown numGridHeight;
        private NumericUpDown numLogHeight;
        private NumericUpDown numGridShare;
        private Label lblLayoutHint;
        private Button btnLayoutRestore;

        private void BuildLayoutTab()
        {
            tabLayout = new TabPage { Text = "界面布局", Padding = new Padding(8) };

            GroupBox g = new GroupBox
            {
                Text = "主工作台弹性区（单位：像素）",
                Location = new Point(10, 10),
                Size = new Size(720, 176)
            };

            Label l1 = new Label
            {
                Text = "交点数据预览表格基准高度",
                Location = new Point(14, 32), Size = new Size(230, 20), AutoEllipsis = true
            };
            numGridHeight = new NumericUpDown
            {
                Location = new Point(256, 30), Size = new Size(100, 24),
                Minimum = PanelLayoutEngine.HardMinGridHeight,
                Maximum = PanelLayoutEngine.MaxGridHeight,
                Increment = 10, DecimalPlaces = 0
            };
            Label u1 = new Label
            {
                Text = "px（表头 26 + 每行约 22）",
                Location = new Point(366, 32), Size = new Size(300, 20), AutoEllipsis = true
            };

            Label l2 = new Label
            {
                Text = "操作日志基准高度",
                Location = new Point(14, 66), Size = new Size(230, 20), AutoEllipsis = true
            };
            numLogHeight = new NumericUpDown
            {
                Location = new Point(256, 64), Size = new Size(100, 24),
                Minimum = PanelLayoutEngine.HardMinLogHeight,
                Maximum = PanelLayoutEngine.MaxLogHeight,
                Increment = 10, DecimalPlaces = 0
            };
            Label u2 = new Label
            {
                Text = "px（每行约 15）",
                Location = new Point(366, 66), Size = new Size(300, 20), AutoEllipsis = true
            };

            Label l3 = new Label
            {
                Text = "多余净高分给表格的比例",
                Location = new Point(14, 100), Size = new Size(230, 20), AutoEllipsis = true
            };
            numGridShare = new NumericUpDown
            {
                Location = new Point(256, 98), Size = new Size(100, 24),
                Minimum = PanelLayoutEngine.MinGridShare,
                Maximum = PanelLayoutEngine.MaxGridShare,
                Increment = 5, DecimalPlaces = 0
            };
            Label u3 = new Label
            {
                Text = "%（其余给操作日志）",
                Location = new Point(366, 100), Size = new Size(300, 20), AutoEllipsis = true
            };

            btnLayoutRestore = new Button
            {
                Text = UiNoticeText.ResetDefaults,
                Location = new Point(256, 136), Size = new Size(120, 28)
            };
            btnLayoutRestore.Click += BtnLayoutRestore_Click;

            g.Controls.Add(l1); g.Controls.Add(numGridHeight); g.Controls.Add(u1);
            g.Controls.Add(l2); g.Controls.Add(numLogHeight); g.Controls.Add(u2);
            g.Controls.Add(l3); g.Controls.Add(numGridShare); g.Controls.Add(u3);
            g.Controls.Add(btnLayoutRestore);
            tabLayout.Controls.Add(g);

            lblLayoutHint = new Label
            {
                Text = "工作台被拉高时，多出来的净高按「分配比例」自动分给表格与日志，底部不再留空白。\n"
                     + "两项只是分配基准：改小则更多空间给操作日志，改大则表格一次能看到更多行；默认窗体净高不变。\n"
                     + "点「确定」后立即生效，不必重启 AutoCAD；任何合法高度下两块都至少保留 3 行可见。",
                Location = new Point(10, 196), Size = new Size(720, 66)
            };
            tabLayout.Controls.Add(lblLayoutHint);
            tabControl.Controls.Add(tabLayout);
        }

        private void LoadLayoutSettings()
        {
            if (tabLayout == null) return;
            numGridHeight.Value = ClampNum(numGridHeight, _settings.DataGridHeight);
            numLogHeight.Value = ClampNum(numLogHeight, _settings.LogPanelHeight);
            numGridShare.Value = ClampNum(numGridShare, _settings.GridSharePercent);
        }

        private void SaveLayoutSettings()
        {
            if (tabLayout == null) return;
            _settings.DataGridHeight = (int)numGridHeight.Value;
            _settings.LogPanelHeight = (int)numLogHeight.Value;
            _settings.GridSharePercent = (int)numGridShare.Value;
        }

        private static decimal ClampNum(NumericUpDown n, int v)
        {
            if (v < n.Minimum) return n.Minimum;
            if (v > n.Maximum) return n.Maximum;
            return (decimal)v;
        }

        private void BtnLayoutRestore_Click(object sender, EventArgs e)
        {
            numGridHeight.Value = UiLayoutPolicy.DefaultGridHeight;
            numLogHeight.Value = UiLayoutPolicy.DefaultLogHeight;
            numGridShare.Value = UiLayoutPolicy.DefaultGridShare;
        }
    }
}
