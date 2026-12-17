using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

namespace LiteDesk
{
    /// <summary>无边框分层窗口基类：内容只由 UpdateLayeredWindow 提供。</summary>
    public class LayeredForm : Form
    {
        public LayeredForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            TopMost = true;
        }

        protected virtual bool PassThrough { get { return false; } }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                // WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST
                cp.ExStyle |= 0x00080000 | 0x00000080 | 0x08000000 | 0x00000008;
                if (PassThrough) cp.ExStyle |= 0x00000020; // WS_EX_TRANSPARENT
                return cp;
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) { }
    }

    /// <summary>可穿透鼠标的参考线/尺寸提示窗口。</summary>
    public class PassLayeredForm : LayeredForm
    {
        protected override bool PassThrough { get { return true; } }
    }

    /// <summary>拖动/缩放时显示：对齐参考线（最多 4 条 2px 亮青线）+ 光标旁尺寸提示。</summary>
    public class GuideOverlay
    {
        private static readonly Color GuideColor = Color.FromArgb(236, 61, 220, 255);
        private readonly PassLayeredForm[] _lines = new PassLayeredForm[4];
        private readonly PassLayeredForm _hint = new PassLayeredForm();

        public GuideOverlay()
        {
            for (int i = 0; i < _lines.Length; i++) _lines[i] = new PassLayeredForm();
        }

        public void Show(List<int> xs, List<int> ys, int cursorX, int cursorY, string hintText, float scale)
        {
            Rectangle vs = SystemInformation.VirtualScreen;
            int idx = 0;
            for (int i = 0; i < xs.Count && idx < _lines.Length; i++)
            {
                int x = xs[i] - 1;
                if (x < vs.Left || x >= vs.Right) continue;
                ShowLine(_lines[idx++], x, vs.Top, 2, vs.Height);
            }
            for (int i = 0; i < ys.Count && idx < _lines.Length; i++)
            {
                int y = ys[i] - 1;
                if (y < vs.Top || y >= vs.Bottom) continue;
                ShowLine(_lines[idx++], vs.Left, y, vs.Width, 2);
            }
            for (; idx < _lines.Length; idx++) Hide(_lines[idx]);

            if (!string.IsNullOrEmpty(hintText)) ShowHint(cursorX, cursorY, hintText, scale);
            else Hide(_hint);
        }

        public void HideAll()
        {
            for (int i = 0; i < _lines.Length; i++) Hide(_lines[i]);
            Hide(_hint);
        }

        public void Close()
        {
            HideAll();
            for (int i = 0; i < _lines.Length; i++)
            {
                _lines[i].Hide();
                _lines[i].Dispose();
            }
            _hint.Hide();
            _hint.Dispose();
        }

        private static void Hide(LayeredForm f) { if (f.Visible) f.Hide(); }

        private static void ShowLine(LayeredForm f, int x, int y, int w, int h)
        {
            using (Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp)) { g.Clear(GuideColor); }
                if (!f.Visible) f.Show();
                Native.Present(f.Handle, bmp, x, y, w, h);
            }
        }

        private void ShowHint(int cx, int cy, string text, float scale)
        {
            using (Font f = new Font("Microsoft YaHei UI", 11f * scale * 0.75f, FontStyle.Regular, GraphicsUnit.Point))
            using (Bitmap probe = new Bitmap(4, 4))
            {
                SizeF m;
                using (Graphics pg = Graphics.FromImage(probe)) { m = pg.MeasureString(text, f); }
                int w = (int)Math.Ceiling(m.Width) + Ui.Px(22f);
                int h = Ui.Px(28f);
                Rectangle vs = SystemInformation.VirtualScreen;
                int x = Math.Min(vs.Right - w - 4, cx + Ui.Px(16f));
                int y = Math.Min(vs.Bottom - h - 4, cy + Ui.Px(18f));
                using (Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb))
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.TextRenderingHint = TextRenderingHint.AntiAlias;
                        g.Clear(Color.Transparent);
                        RectangleF r = new RectangleF(0.5f, 0.5f, w - 1f, h - 1f);
                        using (GraphicsPath p = Gfx.RoundRect(r, h / 2f))
                        using (SolidBrush b = new SolidBrush(Color.FromArgb(226, 12, 16, 26))) g.FillPath(b, p);
                        using (GraphicsPath p = Gfx.RoundRect(r, h / 2f))
                        using (Pen pen = new Pen(Color.FromArgb(72, 140, 180, 240), 1f)) g.DrawPath(pen, p);
                        using (StringFormat sf = new StringFormat())
                        {
                            sf.Alignment = StringAlignment.Center;
                            sf.LineAlignment = StringAlignment.Center;
                            using (SolidBrush tb = new SolidBrush(Color.FromArgb(240, 242, 250)))
                                g.DrawString(text, f, tb, new RectangleF(0, 0, w, h), sf);
                        }
                    }
                    if (!_hint.Visible) _hint.Show();
                    Native.Present(_hint.Handle, bmp, x, y, w, h);
                }
            }
        }
    }
}
