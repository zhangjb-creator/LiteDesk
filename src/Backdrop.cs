using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LiteDesk
{
    /// <summary>
    /// 磨砂玻璃背景：读取当前系统壁纸，缩小 + 模糊后保存一张小图；
    /// 每个格子按自己在桌面上的位置从这张小图取样，铺在主题色下面，
    /// 得到与 HTML 原型 backdrop-filter: blur() 接近的「透出壁纸」效果。
    /// 不依赖亚克力/系统模糊（UpdateLayeredWindow 分层窗口无法用 DWM 模糊）。
    /// </summary>
    internal static class Backdrop
    {
        // 按主题 blur 档位预生成多张模糊图（采样 1/6 分辨率的小图，6 档足够覆盖所有主题）
        private static readonly float[] BlurSteps = new float[] { 6f, 9f, 14f, 16f, 20f, 22f };
        private static Bitmap[] _levels;
        private static Rectangle _virt;
        private static readonly object Sync = new object();

        public static bool Ready
        {
            get { lock (Sync) { return _levels != null; } }
        }

        public static void Init()
        {
            Rectangle vs = SystemInformation.VirtualScreen;
            if (vs.Width <= 0 || vs.Height <= 0) return;
            int sw = Math.Max(48, vs.Width / 6);
            int sh = Math.Max(32, vs.Height / 6);
            Bitmap baseBmp = new Bitmap(sw, sh, PixelFormat.Format32bppArgb);
            bool ok = false;
            try
            {
                string path = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    @"Microsoft\Windows\Themes\TranscodedWallpaper");
                if (File.Exists(path))
                {
                    byte[] bytes = File.ReadAllBytes(path);
                    using (MemoryStream ms = new MemoryStream(bytes))
                    using (Image img = Image.FromStream(ms))
                    {
                        float ir = (float)img.Width / img.Height;
                        float br = (float)sw / sh;
                        RectangleF src;
                        if (ir > br)
                        {
                            float nw = img.Height * br;
                            src = new RectangleF((img.Width - nw) / 2f, 0, nw, img.Height);
                        }
                        else
                        {
                            float nh = img.Width / br;
                            src = new RectangleF(0, (img.Height - nh) / 2f, img.Width, nh);
                        }
                        using (Graphics g = Graphics.FromImage(baseBmp))
                        {
                            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            g.DrawImage(img, new Rectangle(0, 0, sw, sh), src, GraphicsUnit.Pixel);
                        }
                        ok = true;
                    }
                }
            }
            catch { ok = false; }

            if (!ok)
            {
                using (Graphics g = Graphics.FromImage(baseBmp))
                using (LinearGradientBrush b = new LinearGradientBrush(
                    new Rectangle(0, 0, sw, sh),
                    Color.FromArgb(255, 66, 92, 138),
                    Color.FromArgb(255, 22, 32, 56), 45f))
                {
                    g.FillRectangle(b, 0, 0, sw, sh);
                }
            }

            // 两遍盒式模糊 ≈ 高斯的磨砂感；各 blur 档按比例缩放模糊半径（16 档即原 6+4）
            Bitmap[] built = new Bitmap[BlurSteps.Length];
            for (int i = 0; i < BlurSteps.Length; i++)
            {
                Bitmap lv = new Bitmap(baseBmp);
                int r1 = Math.Max(1, (int)Math.Round(6f * BlurSteps[i] / 16f, MidpointRounding.AwayFromZero));
                int r2 = Math.Max(1, (int)Math.Round(4f * BlurSteps[i] / 16f, MidpointRounding.AwayFromZero));
                BoxBlur(lv, r1);
                BoxBlur(lv, r2);
                built[i] = lv;
            }
            baseBmp.Dispose();

            lock (Sync)
            {
                if (_levels != null)
                {
                    for (int i = 0; i < _levels.Length; i++) { try { _levels[i].Dispose(); } catch { } }
                }
                _levels = built;
                _virt = vs;
            }
        }

        /// <summary>在 g 上、裁剪到 clip，画出 screenRect 位置对应的磨砂壁纸。</summary>
        public static bool Draw(Graphics g, GraphicsPath clip, Rectangle screenRect, float blur)
        {
            lock (Sync)
            {
                if (_levels == null) return false;
                int li = 0;
                float best = float.MaxValue;
                for (int i = 0; i < BlurSteps.Length; i++)
                {
                    float d = Math.Abs(BlurSteps[i] - blur);
                    if (d < best) { best = d; li = i; }
                }
                Bitmap small = _levels[li];
                float sx = (float)small.Width / _virt.Width;
                float sy = (float)small.Height / _virt.Height;
                RectangleF src = new RectangleF(
                    (screenRect.X - _virt.X) * sx,
                    (screenRect.Y - _virt.Y) * sy,
                    screenRect.Width * sx,
                    screenRect.Height * sy);
                float x0 = Math.Max(0f, src.X);
                float y0 = Math.Max(0f, src.Y);
                float x1 = Math.Min(small.Width, src.Right);
                float y1 = Math.Min(small.Height, src.Bottom);
                if (x1 <= x0 || y1 <= y0) return false;
                RectangleF dst = new RectangleF(
                    (x0 - src.X) / src.Width * screenRect.Width,
                    (y0 - src.Y) / src.Height * screenRect.Height,
                    (x1 - x0) / src.Width * screenRect.Width,
                    (y1 - y0) / src.Height * screenRect.Height);
                GraphicsState gs = g.Save();
                try
                {
                    g.SetClip(clip, CombineMode.Intersect);
                    g.DrawImage(small, dst, new RectangleF(x0, y0, x1 - x0, y1 - y0), GraphicsUnit.Pixel);
                }
                finally
                {
                    g.Restore(gs);
                }
                return true;
            }
        }

        private static int Clamp(int v, int lo, int hi)
        {
            return v < lo ? lo : (v > hi ? hi : v);
        }

        private static void BoxBlur(Bitmap bmp, int radius)
        {
            int w = bmp.Width, h = bmp.Height;
            int stride;
            byte[] px, tmp;
            BitmapData d = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            try
            {
                stride = d.Stride;
                px = new byte[stride * h];
                tmp = new byte[stride * h];
                Marshal.Copy(d.Scan0, px, 0, px.Length);
            }
            finally
            {
                bmp.UnlockBits(d);
            }

            int r = Math.Max(1, radius);
            int win = r * 2 + 1;
            for (int y = 0; y < h; y++)
            {
                int row = y * stride;
                for (int ch = 0; ch < 4; ch++)
                {
                    int sum = 0;
                    for (int k = -r; k <= r; k++) sum += px[row + Clamp(k, 0, w - 1) * 4 + ch];
                    for (int x = 0; x < w; x++)
                    {
                        tmp[row + x * 4 + ch] = (byte)(sum / win);
                        int addx = x + r + 1; if (addx > w - 1) addx = w - 1;
                        int subx = x - r; if (subx < 0) subx = 0;
                        sum += px[row + addx * 4 + ch] - px[row + subx * 4 + ch];
                    }
                }
            }
            for (int x = 0; x < w; x++)
            {
                for (int ch = 0; ch < 4; ch++)
                {
                    int sum = 0;
                    for (int k = -r; k <= r; k++) sum += tmp[Clamp(k, 0, h - 1) * stride + x * 4 + ch];
                    for (int y = 0; y < h; y++)
                    {
                        px[y * stride + x * 4 + ch] = (byte)(sum / win);
                        int addy = y + r + 1; if (addy > h - 1) addy = h - 1;
                        int suby = y - r; if (suby < 0) suby = 0;
                        sum += tmp[addy * stride + x * 4 + ch] - tmp[suby * stride + x * 4 + ch];
                    }
                }
            }

            d = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                Marshal.Copy(px, 0, d.Scan0, px.Length);
            }
            finally
            {
                bmp.UnlockBits(d);
            }
        }
    }
}
