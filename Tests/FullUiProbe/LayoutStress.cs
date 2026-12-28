using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace FullUiProbe
{
    /// <summary>
    /// 全 UI 文本布局压力体检（离屏、只读、不抢键鼠）。
    /// 逐页逐组件用真实 GDI+ TextRenderer 测量：
    /// 1) TEXT_OVERFLOW：非自动尺寸/非省略号文本超出可用宽度；
    /// 2) VCLIP：多行文本在固定高度容器中被垂直裁切；
    /// 3) ELLIPSIS_NO_TIP：省略号截断且无 ToolTip 查看完整值；
    /// 4) CLIP_PARENT：子控件越出父容器客户区；
    /// 5) OVERLAP：同父容器叶子控件压盖；
    /// 6) READONLY_TEXT_CLIP：只读/禁用文本框文本不可见地超出可视宽度；
    /// 7) CONTAINER_OVERLAP：V3.59.0 补盲——同父容器之间（GroupBox / Panel 等）矩形压盖，
    ///    V3.58 只检叶子控件导致「参数设置 → 图名与比例尺」gEnable 与 gTitle/gScale 的 4px 重叠漏检。
    /// 覆盖默认态、长文本态（注入超长中英混排）、启用态（勾选总开关）。
    /// </summary>
    internal static class LayoutStress
    {
        private const string LongTail =
            "【超长文本布局压力测试：中文全角字符与EnglishMixed0123456789】" +
            "这是一段用于验证标签、按钮、输入框与容器在长文本状态下是否压盖、重叠、遮挡或截断的连续可读内容。";

        private static readonly List<ToolTip> Tips = new List<ToolTip>();

        private static void CollectTips(Control root)
        {
            Tips.Clear();
            try
            {
                for (Type t = root.GetType(); t != null && t != typeof(object); t = t.BaseType)
                {
                    foreach (FieldInfo fi in t.GetFields(BindingFlags.Instance |
                                                        BindingFlags.Public | BindingFlags.NonPublic))
                    {
                        if (typeof(ToolTip).IsAssignableFrom(fi.FieldType))
                        {
                            var tt = fi.GetValue(root) as ToolTip;
                            if (tt != null && !Tips.Contains(tt)) Tips.Add(tt);
                        }
                    }
                }
            }
            catch { }
        }

        private static bool HasTip(Control c)
        {
            foreach (ToolTip tt in Tips)
            {
                try
                {
                    string s = tt.GetToolTip(c);
                    if (!string.IsNullOrEmpty(s)) return true;
                }
                catch { }
            }
            return false;
        }

        private static void Collect(Control c, Action<Control> visit)
        {
            visit(c);
            foreach (Control child in c.Controls) Collect(child, visit);
        }

        private static bool VisibleInTree(Control c)
        {
            for (Control p = c; p != null; p = p.Parent)
                if (!p.Visible) return false;
            return true;
        }

        private static string Name(Control c)
        {
            string n = c.Name;
            if (string.IsNullOrEmpty(n)) n = c.GetType().Name;
            return n + "(" + c.GetType().Name + ")";
        }

        private static string Compact(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Replace("\r", " ").Replace("\n", "\\n").Replace("\t", " ");
            return s.Length > 72 ? s.Substring(0, 72) + "…" : s;
        }

        private static int TextIndent(Control c)
        {
            if (c is CheckBox || c is RadioButton) return 20;
            if (c is Button) return 8;
            if (c is GroupBox) return 16;
            return 0;
        }

        public static void Check(Form f, string tag, string phase, StringBuilder rep)
        {
            var all = new List<Control>();
            Collect(f, all.Add);
            CollectTips(f);

            int overflow = 0, vclip = 0, ellipsis = 0, clip = 0, overlap = 0, tbClip = 0, containerOverlap = 0;
            var issues = new List<string>();
            void Add(string kind, Control c, string detail)
            {
                if (issues.Count < 60)
                    issues.Add(kind + " " + tag + "/" + phase + " " + Name(c) + " " + detail);
            }

            foreach (Control c in all)
            {
                if (c == f || !VisibleInTree(c) || c.Width <= 0 || c.Height <= 0) continue;

                Control p = c.Parent;
                if (p != null)
                {
                    Rectangle b = c.Bounds;
                    if (b.Right > p.ClientSize.Width + 1 || b.Bottom > p.ClientSize.Height + 1 ||
                        b.X < -1 || b.Y < -1)
                    {
                        clip++;
                        Add("CLIP_PARENT", c,
                            "bounds=" + b.X + "," + b.Y + "," + b.Width + "," + b.Height +
                            " parent=" + p.ClientSize.Width + "x" + p.ClientSize.Height);
                    }
                }

                bool checkText = c is Label || c is Button || c is CheckBox ||
                                 c is RadioButton || c is GroupBox || c is TextBox;
                if (!checkText) continue;
                string text = c.Text ?? "";
                if (c is GroupBox && string.IsNullOrEmpty(text)) continue;

                Font font = c.Font;
                if (font == null) continue;
                int avail = c.ClientSize.Width - c.Padding.Horizontal - TextIndent(c);
                if (avail <= 0) continue;

                bool autoSize = c is Label lb && lb.AutoSize;
                bool isEllipsis = c is Label el && el.AutoEllipsis;
                int flags = TextRenderer.MeasureText(text, font).Width;
                bool multi = text.IndexOf('\n') >= 0 || text.IndexOf('\r') >= 0;
                bool wrapped = multi || (c is Label wl && wl.Height > TextRenderer.MeasureText("高", font).Height + 4);

                if (c is Label || c is Button || c is CheckBox || c is RadioButton || c is GroupBox)
                {
                    if (!autoSize && !multi && !wrapped && flags > avail + 2)
                    {
                        if (isEllipsis)
                        {
                            if (!HasTip(c)) { ellipsis++; Add("ELLIPSIS_NO_TIP", c, "need=" + flags + " avail=" + avail + " text=\"" + Compact(text) + "\""); }
                        }
                        else { overflow++; Add("TEXT_OVERFLOW", c, "need=" + flags + " avail=" + avail + " text=\"" + Compact(text) + "\""); }
                    }
                    if (!autoSize && (multi || wrapped) && c is Label)
                    {
                        Size need = TextRenderer.MeasureText(text, font,
                            new Size(Math.Max(1, avail), int.MaxValue),
                            TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
                        int availH = c.ClientSize.Height - c.Padding.Vertical;
                        if (need.Height > availH + 2)
                        {
                            vclip++;
                            Add("VCLIP", c, "needH=" + need.Height + " availH=" + availH + " text=\"" + Compact(text) + "\"");
                        }
                    }
                }
                else if (c is TextBox tb)
                {
                    if (tb.Multiline || tb.ReadOnly || !tb.Enabled)
                    {
                        if (!tb.Multiline && !string.IsNullOrEmpty(text) &&
                            TextRenderer.MeasureText(text, font).Width > avail + 2 &&
                            (tb.ReadOnly || !tb.Enabled))
                        {
                            tbClip++;
                            Add("READONLY_TEXT_CLIP", c, "need=" + flags + " avail=" + avail + " text=\"" + Compact(text) + "\"");
                        }
                    }
                }
                else if (c is ComboBox cb)
                {
                    int maxItem = 0;
                    string longest = "";
                    foreach (object o in cb.Items)
                    {
                        string s = cb.GetItemText(o);
                        int w = TextRenderer.MeasureText(s, font).Width;
                        if (w > maxItem) { maxItem = w; longest = s; }
                    }
                    if (maxItem > avail + 4 && !HasTip(c))
                    {
                        overflow++;
                        Add("COMBO_ITEM_CLIP", c,
                            "need=" + maxItem + " avail=" + avail + " item=\"" + Compact(longest) + "\"");
                    }
                }
                else if (c is Button bt && c.ClientSize.Height > 0)
                {
                    Size need = TextRenderer.MeasureText(text, font,
                        new Size(Math.Max(1, avail), int.MaxValue),
                        TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
                    if (need.Height > c.ClientSize.Height - c.Padding.Vertical + 2)
                    {
                        vclip++;
                        Add("BUTTON_VCLIP", c,
                            "needH=" + need.Height + " availH=" + c.ClientSize.Height + " text=\"" + Compact(text) + "\"");
                    }
                }
            }

            // DataGridView 列头文字是否超出列宽（列头不支持省略号，超宽直接裁字）
            foreach (DataGridView dg in all.OfType<DataGridView>())
            {
                if (!VisibleInTree(dg)) continue;
                Font hf = dg.ColumnHeadersDefaultCellStyle.Font ?? dg.Font;
                foreach (DataGridViewColumn col in dg.Columns)
                {
                    if (!col.Visible || string.IsNullOrEmpty(col.HeaderText)) continue;
                    int need = TextRenderer.MeasureText(col.HeaderText, hf).Width + 10;
                    if (need > col.Width + 2)
                    {
                        overflow++;
                        Add("GRID_HEADER_CLIP", dg, "col=" + col.Name + " need=" + need +
                            " avail=" + col.Width + " dgW=" + dg.Width +
                            " policy0=" + CadSectionTool.Core.PaletteHostPolicy.ColumnWidths(dg.Width)[0] +
                            " cols=" + string.Join(",", dg.Columns.Cast<DataGridViewColumn>().Select(x => x.Width)) +
                            " text=\"" + Compact(col.HeaderText) + "\"");
                    }
                }
            }

            // TabControl 页签标题总宽（系统按内容绘制，超宽会裁切末尾页签文字）
            foreach (TabControl tc in all.OfType<TabControl>())
            {
                if (!VisibleInTree(tc)) continue;
                int sum = 0;
                foreach (TabPage tp in tc.TabPages)
                    sum += TextRenderer.MeasureText(tp.Text, tc.Font).Width + 14;
                if (sum > tc.Width + 2)
                {
                    clip++;
                    Add("TAB_TITLE_CLIP", tc, "needW=" + sum + " availW=" + tc.Width);
                }
            }

            // 同级叶子控件压盖（排除滚动条、容器画布）
            foreach (var g in all.Where(x => x.Parent != null).GroupBy(x => x.Parent))
            {
                var leaves = g.Where(x => VisibleInTree(x) && x.Controls.Count == 0 &&
                                          !(x is PictureBox) && !(x is Panel) &&
                                          !(x is DataGridView) && x.Width > 0 && x.Height > 0).ToList();
                for (int i = 0; i < leaves.Count; i++)
                    for (int j = i + 1; j < leaves.Count; j++)
                    {
                        Rectangle inter = Rectangle.Intersect(leaves[i].Bounds, leaves[j].Bounds);
                        if (inter.Width <= 2 || inter.Height <= 2) continue;
                        int minArea = Math.Min(leaves[i].Width * leaves[i].Height,
                                               leaves[j].Width * leaves[j].Height);
                        if (minArea <= 0 || (double)inter.Width * inter.Height < 0.10 * minArea) continue;
                        overlap++;
                        Add("OVERLAP", leaves[i], "x " + Name(leaves[j]) + " area=" + inter.Width + "x" + inter.Height);
                    }
            }

            // V3.59.0 · 同级容器矩形压盖（补 V3.58 只检叶子控件的盲区）
            foreach (var g in all.Where(x => x.Parent != null).GroupBy(x => x.Parent))
            {
                var boxes = g.Where(x => VisibleInTree(x) && x.Controls.Count > 0 &&
                                         !(x is TabPage) && !(x is Form) &&
                                         x.Width > 0 && x.Height > 0).ToList();
                for (int i = 0; i < boxes.Count; i++)
                    for (int j = i + 1; j < boxes.Count; j++)
                    {
                        Rectangle inter = Rectangle.Intersect(boxes[i].Bounds, boxes[j].Bounds);
                        // 容器矩形压盖不按面积比例过滤：4px 的整条边框压盖（350x4）同样是真实缺陷。
                        if (inter.Width < 30 || inter.Height <= 2) continue;
                        containerOverlap++;
                        Add("CONTAINER_OVERLAP", boxes[i],
                            "x " + Name(boxes[j]) + " area=" + inter.Width + "x" + inter.Height);
                    }
            }

            rep.AppendLine("STRESS tag=" + tag + " phase=" + phase +
                           " overflow=" + overflow + " vclip=" + vclip +
                           " ellipsisNoTip=" + ellipsis + " clipParent=" + clip +
                           " overlap=" + overlap + " readonlyClip=" + tbClip +
                           " containerOverlap=" + containerOverlap);
            foreach (string s in issues) rep.AppendLine("  ISSUE " + s);
        }

        /// <summary>向可见可编辑 TextBox 注入长文本，返回还原动作。</summary>
        public static Action InjectLongText(Form f)
        {
            var saved = new List<Tuple<TextBox, string>>();
            var all = new List<Control>();
            Collect(f, all.Add);
            foreach (TextBox tb in all.OfType<TextBox>())
            {
                if (!VisibleInTree(tb) || tb.ReadOnly || !tb.Enabled || tb.Multiline) continue;
                saved.Add(Tuple.Create(tb, tb.Text));
                tb.Text = (tb.Text ?? "") + LongTail;
            }
            // 动态说明/状态标签注入长文本：模拟长图层名、长路径、长日志行、多提示命中
            var dynamicNames = new HashSet<string>(StringComparer.Ordinal)
            {
                "lblLogLatest", "lblZeroHint", "lblEffectiveRange", "lblScaleHint",
                "lblEngine", "lblRulerTickX", "lblRulerTickY", "lblRulerTickDigits",
                "lblMapScale", "lblHScale", "lblVScale", "lblStats", "lblCassDerived",
                "lblChoice", "lblCountPreview", "lblRestoreHint", "lblAnnotationAdvisory",
                "lblLayerHint", "lblBoreHint", "lblSearchRadius", "lblAnnotationNote"
            };
            var savedLabels = new List<Tuple<Label, string>>();
            foreach (Label lb in all.OfType<Label>())
            {
                if (!VisibleInTree(lb) || !dynamicNames.Contains(lb.Name)) continue;
                savedLabels.Add(Tuple.Create(lb, lb.Text));
                lb.Text = lb.Text + " " + LongTail;
            }
            // 触发常见动态状态：注记总开关启用、高程系统启用
            foreach (CheckBox cb in all.OfType<CheckBox>())
            {
                if (!VisibleInTree(cb)) continue;
                if (cb.Name == "chkAnnotationEnabled" || cb.Name == "chkElevationDatumEnabled")
                    if (!cb.Checked) cb.Checked = true;
            }
            return () =>
            {
                foreach (var t in saved)
                {
                    try { t.Item1.Text = t.Item2; } catch { }
                }
                foreach (var t in savedLabels)
                {
                    try { t.Item1.Text = t.Item2; } catch { }
                }
            };
        }

        /// <summary>
        /// V3.64.0 · 交互态列宽下限体检：模拟用户把每列拖到 1px，再应用列宽下限策略，
        /// 以与 GRID_HEADER_CLIP 同口径的 TextRenderer 测量验证列头不裁字；
        /// 同时做负向对照，证明「拖窄即报警」检查器有效（非假绿）。
        /// </summary>
        public static void ColumnWidthFloorCheck(Form f, string tag, StringBuilder rep,
                                                 string phase = "default")
        {
            var all = new List<Control>();
            Collect(f, all.Add);
            int grids = 0, cols = 0, violations = 0, negativeTrips = 0;
            foreach (DataGridView dg in all.OfType<DataGridView>())
            {
                if (!VisibleInTree(dg)) continue;
                grids++;
                Font hf = dg.ColumnHeadersDefaultCellStyle.Font ?? dg.Font;
                var origMode = dg.AutoSizeColumnsMode;
                var saved = new List<Tuple<DataGridViewColumn, int, int>>();
                foreach (DataGridViewColumn col in dg.Columns)
                {
                    if (!col.Visible || string.IsNullOrEmpty(col.HeaderText)) continue;
                    cols++;
                    saved.Add(Tuple.Create(col, col.Width, col.MinimumWidth));
                    int need = TextRenderer.MeasureText(col.HeaderText, hf).Width + 10;
                    // 负向对照：判据在 WinForms 最窄列宽（2px）下必须报警，证明检查器非假绿
                    if (need > 2 + 2) negativeTrips++;
                }
                // Fill 模式自动填充期间禁止改列宽，临时切 None 模拟用户拖窄。
                if (origMode == DataGridViewAutoSizeColumnsMode.Fill)
                    dg.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
                foreach (var s in saved)
                {
                    s.Item1.MinimumWidth = 2;
                    s.Item1.Width = 2;
                }
                CadSectionTool.UI.GridColumnPolicyWinForms.ApplyMinimumWidths(dg);
                foreach (var s in saved)
                {
                    DataGridViewColumn col = s.Item1;
                    int need = TextRenderer.MeasureText(col.HeaderText, hf).Width + 10;
                    int floor = CadSectionTool.UI.GridColumnPolicyWinForms.RequiredMinimumWidth(dg, col);
                    if (need > col.Width + 2 || col.MinimumWidth < floor || col.Width < floor)
                    {
                        violations++;
                        rep.AppendLine("  ISSUE GRID_FLOOR_FAIL " + tag + " " + Name(dg) +
                            " col=" + col.Name + " need=" + need + " width=" + col.Width +
                            " min=" + col.MinimumWidth + " floor=" + floor);
                    }
                }
                foreach (var s in saved)
                {
                    try
                    {
                        s.Item1.MinimumWidth = 2;
                        s.Item1.Width = s.Item2;
                        s.Item1.MinimumWidth = s.Item3;
                    }
                    catch { }
                }
                if (dg.AutoSizeColumnsMode != origMode)
                    dg.AutoSizeColumnsMode = origMode;
            }
            if (negativeTrips < cols)
            {
                violations++;
                rep.AppendLine("  ISSUE GRID_FLOOR_NEGATIVE " + tag +
                    " tripped=" + negativeTrips + " cols=" + cols);
            }
            rep.AppendLine("FLOOR tag=" + tag + " phase=" + phase +
                           " grids=" + grids + " cols=" + cols +
                           " violations=" + violations + " negativeTrips=" + negativeTrips);
        }
    }
}
