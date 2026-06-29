using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using CadSectionTool.Core;

namespace CadSectionTool.UI
{
    public class PreviewForm : Form
    {
        private PictureBox _canvas;
        private SectionData _data;

        public PreviewForm(SectionData data)
        {
            _data = data?.Clone();
            Initialize();
            RenderPreview();
        }

        private void Initialize()
        {
            this.Text = "剖面预览";
            this.Size = new Size(800, 400);
            this.StartPosition = FormStartPosition.CenterParent;

            _canvas = new PictureBox();
            _canvas.Dock = DockStyle.Fill;
            _canvas.BackColor = Color.White;
            _canvas.Paint += Canvas_Paint;

            this.Controls.Add(_canvas);
        }

        private void Canvas_Paint(object sender, PaintEventArgs e)
        {
            if (_data == null || _data.PointCount == 0)
                return;

            DrawProfile(e.Graphics, _data, _canvas.ClientRectangle);
        }

        private void RenderPreview()
        {
            _canvas.Invalidate();
        }

        public void UpdateData(SectionData data)
        {
            _data = data?.Clone();
            if (this.IsHandleCreated)
                this.BeginInvoke(new Action(() => RenderPreview()));
        }

        private void DrawProfile(Graphics g, SectionData data, Rectangle rect)
        {
            // margin
            int margin = 30;
            Rectangle drawRect = new Rectangle(rect.Left + margin, rect.Top + margin, rect.Width - margin * 2, rect.Height - margin * 2);

            // compute scales
            double minE = data.MinElevation;
            double maxE = data.MaxElevation;
            double total = Math.Max(data.TotalLength, 1.0);

            double ex = drawRect.Width / total;
            double ey = drawRect.Height / Math.Max(1e-6, (maxE - minE));

            // draw axes
            using (var penAxis = new Pen(Color.Gray, 1))
            {
                // X axis
                g.DrawLine(penAxis, drawRect.Left, drawRect.Bottom, drawRect.Right, drawRect.Bottom);
                // Y axis
                g.DrawLine(penAxis, drawRect.Left, drawRect.Top, drawRect.Left, drawRect.Bottom);
            }

            // draw polyline of elevations
            var pts = data.Points;
            if (pts.Count >= 2)
            {
                PointF[] ptsF = new PointF[pts.Count];
                for (int i = 0; i < pts.Count; i++)
                {
                    float x = (float)(drawRect.Left + pts[i].Distance * ex);
                    float y = (float)(drawRect.Bottom - (pts[i].Elevation - minE) * ey);
                    ptsF[i] = new PointF(x, y);
                }

                using (var pen = new Pen(Color.Blue, 2))
                {
                    g.DrawLines(pen, ptsF);
                }

                // fill under curve
                using (var brush = new SolidBrush(Color.FromArgb(50, Color.SkyBlue)))
                {
                    PointF[] polygon = new PointF[ptsF.Length + 2];
                    Array.Copy(ptsF, polygon, ptsF.Length);
                    polygon[ptsF.Length] = new PointF(ptsF[ptsF.Length - 1].X, drawRect.Bottom);
                    polygon[ptsF.Length + 1] = new PointF(ptsF[0].X, drawRect.Bottom);
                    g.FillPolygon(brush, polygon);
                }

                // draw points
                using (var b = new SolidBrush(Color.Red))
                {
                    foreach (var p in ptsF)
                    {
                        g.FillEllipse(b, p.X - 2, p.Y - 2, 4, 4);
                    }
                }
            }

            // draw labels
            using (var sf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Near })
            using (var font = new Font("Segoe UI", 9))
            using (var brush = new SolidBrush(Color.Black))
            {
                g.DrawString($"长度: {data.TotalLength:F2}", font, brush, drawRect.Left, drawRect.Top - 20);
                g.DrawString($"高程范围: {minE:F2} ~ {maxE:F2}", font, brush, drawRect.Left + 150, drawRect.Top - 20);
            }
        }
    }
}
