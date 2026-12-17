using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace LiteDesk
{
    /// <summary>右键菜单/托盘菜单的 18×18 小图标（彩色圆角底板 + 白色线条图形），全部 GDI+ 现画并缓存。</summary>
    internal static class MenuIcons
    {
        private static readonly Dictionary<string, Bitmap> Cache = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);

        private static readonly Color Purple = Color.FromArgb(124, 92, 255);
        private static readonly Color Green = Color.FromArgb(34, 199, 126);
        private static readonly Color Orange = Color.FromArgb(245, 165, 36);
        private static readonly Color Blue = Color.FromArgb(61, 139, 255);
        private static readonly Color AmberT = Color.FromArgb(255, 178, 72);
        private static readonly Color Gold = Color.FromArgb(245, 158, 11);
        private static readonly Color Slate = Color.FromArgb(100, 116, 139);
        private static readonly Color Red = Color.FromArgb(239, 68, 68);

        public static Image Get(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            lock (Cache)
            {
                Bitmap b;
                if (Cache.TryGetValue(key, out b)) return b;
                b = Make(key);
                Cache[key] = b;
                return b;
            }
        }

        private static Bitmap Make(string key)
        {
            Bitmap bmp = new Bitmap(18, 18, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);
                if (key.StartsWith("bord:")) { DrawBorderSwatch(g, key.Substring(5)); return bmp; }
                if (key.StartsWith("theme:")) { DrawThemeSwatch(g, key.Substring(6)); return bmp; }
                if (key.StartsWith("radius:")) { DrawRadiusSwatch(g, key.Substring(7)); return bmp; }
                DrawGlyph(g, key);
            }
            return bmp;
        }

        // ------------------------------------------------------------ 描边色块 / 主题预览 / 边角预览

        private static void DrawBorderSwatch(Graphics g, string hex)
        {
            bool follow = string.IsNullOrEmpty(hex);
            Color c;
            if (follow)
            {
                ThemeDef th = Themes.Get(Themes.SystemDefaultThemeId());
                c = Color.FromArgb(255, th.Bd.R, th.Bd.G, th.Bd.B);
            }
            else
            {
                Color p = Themes.ParseBorder(hex, Color.Gray);
                c = Color.FromArgb(255, p.R, p.G, p.B);
            }
            using (SolidBrush b = new SolidBrush(c)) g.FillEllipse(b, 2f, 2f, 14f, 14f);
            using (Pen p = new Pen(MenuColors.IsLight ? Color.FromArgb(255, 186, 194, 208) : Color.FromArgb(150, 255, 255, 255), 1.2f))
                g.DrawEllipse(p, 2f, 2f, 14f, 14f);
            if (follow)
            {
                using (Pen p2 = new Pen(Color.FromArgb(160, 60, 70, 90), 1.6f)) g.DrawEllipse(p2, 5.5f, 5.5f, 7f, 7f);
            }
        }

        private static void DrawThemeSwatch(Graphics g, string id)
        {
            ThemeDef td = Themes.Get(id);
            RectangleF r = new RectangleF(1f, 1f, 16f, 16f);
            using (GraphicsPath p = Gfx.RoundRect(r, 4f))
            {
                using (LinearGradientBrush wp = new LinearGradientBrush(r,
                    Color.FromArgb(255, 56, 98, 168), Color.FromArgb(255, 24, 44, 86), 45f)) g.FillPath(wp, p);
                int a = Math.Max(40, Math.Min(255, td.Bg.A + 80));
                using (SolidBrush b = new SolidBrush(Color.FromArgb(a, td.Bg.R, td.Bg.G, td.Bg.B))) g.FillPath(b, p);
                using (Pen pen = new Pen(Color.FromArgb(255, td.Bd.R, td.Bd.G, td.Bd.B), 1.5f))
                {
                    pen.LineJoin = LineJoin.Round;
                    g.DrawPath(pen, p);
                }
            }
        }

        private static void DrawRadiusSwatch(Graphics g, string radius)
        {
            float rad = radius == "square" ? 1.5f : 4.5f;
            using (GraphicsPath p = Gfx.RoundRect(new RectangleF(3f, 3f, 12f, 12f), rad))
            {
                using (SolidBrush b = new SolidBrush(MenuColors.IsLight ? Color.FromArgb(255, 230, 239, 252) : Color.FromArgb(70, 255, 255, 255)))
                    g.FillPath(b, p);
                using (Pen pen = new Pen(Color.FromArgb(255, 61, 139, 255), 1.8f))
                {
                    pen.LineJoin = LineJoin.Round;
                    g.DrawPath(pen, p);
                }
            }
        }

        // ------------------------------------------------------------ 彩色底板 + 白色图形

        private static void DrawTile(Graphics g, Color c)
        {
            RectangleF r = new RectangleF(1f, 1f, 16f, 16f);
            using (GraphicsPath p = Gfx.RoundRect(r, 5f))
            using (LinearGradientBrush lb = new LinearGradientBrush(r, Gfx.Lighten(c, 22), c, LinearGradientMode.Vertical))
                g.FillPath(lb, p);
        }

        private static Pen WP(float w)
        {
            Pen p = new Pen(Color.White, w);
            p.StartCap = LineCap.Round;
            p.EndCap = LineCap.Round;
            p.LineJoin = LineJoin.Round;
            return p;
        }

        private static void DrawGlyph(Graphics g, string key)
        {
            switch (key)
            {
                case "rename":
                    DrawTile(g, Purple);
                    using (Pen p = WP(1.8f))
                    {
                        g.DrawLine(p, 6.2f, 11.8f, 12.2f, 5.8f);
                        g.DrawLine(p, 5.2f, 12.8f, 7.2f, 12.3f);
                    }
                    break;
                case "new":
                case "plus":
                    DrawTile(g, Green);
                    using (Pen p = WP(1.9f))
                    {
                        g.DrawLine(p, 9f, 5.2f, 9f, 12.8f);
                        g.DrawLine(p, 5.2f, 9f, 12.8f, 9f);
                    }
                    break;
                case "dissolve":
                    DrawTile(g, Orange);
                    using (Pen p = WP(1.9f)) g.DrawLine(p, 5.2f, 9f, 12.8f, 9f);
                    break;
                case "collapse":
                    DrawTile(g, Purple);
                    using (Pen p = WP(1.8f))
                        g.DrawLines(p, new PointF[] { new PointF(6f, 7.3f), new PointF(9f, 10.3f), new PointF(12f, 7.3f) });
                    break;
                case "expand":
                    DrawTile(g, Purple);
                    using (Pen p = WP(1.8f))
                        g.DrawLines(p, new PointF[] { new PointF(7.3f, 6f), new PointF(10.3f, 9f), new PointF(7.3f, 12f) });
                    break;
                case "radius":
                    DrawTile(g, Blue);
                    using (GraphicsPath pth = Gfx.RoundRect(new RectangleF(4.5f, 4.5f, 9f, 9f), 2.6f))
                    using (Pen p = WP(1.6f)) g.DrawPath(p, pth);
                    break;
                case "border":
                    DrawTile(g, AmberT);
                    using (Pen p = WP(1.7f)) g.DrawEllipse(p, 4.6f, 4.6f, 8.8f, 8.8f);
                    break;
                case "theme":
                case "palette":
                    DrawTile(g, Gold);
                    using (SolidBrush b = new SolidBrush(Color.White))
                    {
                        g.FillEllipse(b, 5.1f, 8.3f, 2.6f, 2.6f);
                        g.FillEllipse(b, 7.7f, 5.3f, 2.6f, 2.6f);
                        g.FillEllipse(b, 10.3f, 8.3f, 2.6f, 2.6f);
                    }
                    break;
                case "arrange":
                case "grid":
                    DrawTile(g, Green);
                    using (SolidBrush b = new SolidBrush(Color.White))
                    {
                        g.FillRectangle(b, 5f, 5f, 3.4f, 3.4f);
                        g.FillRectangle(b, 9.6f, 5f, 3.4f, 3.4f);
                        g.FillRectangle(b, 5f, 9.6f, 3.4f, 3.4f);
                        g.FillRectangle(b, 9.6f, 9.6f, 3.4f, 3.4f);
                    }
                    break;
                case "backup":
                    DrawTile(g, Slate);
                    using (Pen p = WP(1.7f))
                    {
                        g.DrawLine(p, 9f, 5f, 9f, 10.4f);
                        g.DrawLines(p, new PointF[] { new PointF(6.6f, 8.2f), new PointF(9f, 10.6f), new PointF(11.4f, 8.2f) });
                        g.DrawLine(p, 5.6f, 12.6f, 12.4f, 12.6f);
                    }
                    break;
                case "restore":
                    DrawTile(g, Slate);
                    using (Pen p = WP(1.7f))
                    {
                        g.DrawLine(p, 12.2f, 9f, 6.2f, 9f);
                        g.DrawLines(p, new PointF[] { new PointF(8.4f, 6.6f), new PointF(6f, 9f), new PointF(8.4f, 11.4f) });
                    }
                    break;
                case "more":
                    DrawTile(g, Slate);
                    using (SolidBrush b = new SolidBrush(Color.White))
                    {
                        g.FillEllipse(b, 4.6f, 7.8f, 2.4f, 2.4f);
                        g.FillEllipse(b, 7.8f, 7.8f, 2.4f, 2.4f);
                        g.FillEllipse(b, 11.0f, 7.8f, 2.4f, 2.4f);
                    }
                    break;
                case "eye":
                    DrawTile(g, Blue);
                    using (Pen p = WP(1.5f))
                    {
                        g.DrawEllipse(p, 4.6f, 6.4f, 8.8f, 5.2f);
                    }
                    using (SolidBrush b = new SolidBrush(Color.White)) g.FillEllipse(b, 7.9f, 7.9f, 2.2f, 2.2f);
                    break;
                case "hide":
                    DrawTile(g, Blue);
                    using (Pen p = WP(1.5f))
                    {
                        g.DrawEllipse(p, 4.6f, 6.4f, 8.8f, 5.2f);
                        g.DrawLine(p, 5.4f, 12.8f, 12.6f, 5.2f);
                    }
                    break;
                case "power":
                    DrawTile(g, Red);
                    using (Pen p = WP(1.7f))
                    {
                        g.DrawArc(p, 5.4f, 5.6f, 7.2f, 7.2f, -60f, 300f);
                        g.DrawLine(p, 9f, 4.4f, 9f, 8.4f);
                    }
                    break;
                case "exit":
                case "clear":
                    DrawTile(g, Red);
                    using (Pen p = WP(1.9f))
                    {
                        g.DrawLine(p, 6.2f, 6.2f, 11.8f, 11.8f);
                        g.DrawLine(p, 11.8f, 6.2f, 6.2f, 11.8f);
                    }
                    break;
                case "custom":
                    DrawTile(g, Purple);
                    using (Pen p = WP(1.9f)) g.DrawLine(p, 6.4f, 11.6f, 11.4f, 6.6f);
                    using (SolidBrush b = new SolidBrush(Color.White)) g.FillEllipse(b, 10.2f, 5.0f, 3.0f, 3.0f);
                    break;
                default:
                    DrawTile(g, Slate);
                    break;
            }
        }
    }
}
