using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LiteDesk
{
    /// <summary>菜单配色：跟随 Windows 浅色/深色应用模式（浅色 → 白底深字，深色 → 深底浅字）。</summary>
    public static class MenuColors
    {
        public static readonly bool IsLight = Themes.SystemUsesLightApps();
        public static readonly Color Bg = IsLight ? Color.FromArgb(255, 255, 255, 255) : Color.FromArgb(235, 16, 21, 32);
        public static readonly Color Fg = IsLight ? Color.FromArgb(255, 32, 38, 52) : Color.FromArgb(236, 242, 255);
        public static readonly Color Hover = IsLight ? Color.FromArgb(255, 233, 240, 251) : Color.FromArgb(70, 111, 178, 255);
        public static readonly Color Border = IsLight ? Color.FromArgb(255, 210, 216, 226) : Color.FromArgb(96, 130, 160, 205);
        public static readonly Color Sep = IsLight ? Color.FromArgb(255, 229, 233, 240) : Color.FromArgb(42, 255, 255, 255);
        public static readonly Color Disabled = IsLight ? Color.FromArgb(255, 166, 174, 188) : Color.FromArgb(118, 130, 148);
    }

    /// <summary>右键菜单的渲染器与构造辅助（浅色/深色跟随系统；带小图标与说明气泡；失焦自动收起）。</summary>
    public static class DarkMenu
    {
        public static readonly DarkMenuRenderer Renderer = new DarkMenuRenderer();
        public static Font MenuFont = new Font("Microsoft YaHei UI", 9.5f);

        public static void Style(ContextMenuStrip m)
        {
            m.Renderer = Renderer;
            m.BackColor = MenuColors.Bg;
            m.ForeColor = MenuColors.Fg;
            m.Font = MenuFont;
            m.ImageScalingSize = new Size(18, 18);
            m.ShowImageMargin = true;
            m.ShowCheckMargin = true;
            m.Padding = new Padding(3, 4, 3, 4);
            m.ShowItemToolTips = true;
        }

        private static void Prep(ToolStripItem it)
        {
            it.ForeColor = MenuColors.Fg;
            it.Font = MenuFont;
            it.Padding = new Padding(2, 2, 2, 2);
        }

        public static ToolStripMenuItem Item(string text, EventHandler onClick)
        {
            return Add(new ToolStripMenuItem(text), onClick, null, null);
        }

        public static ToolStripMenuItem Item(string text, EventHandler onClick, string iconKey, string tip)
        {
            return Add(new ToolStripMenuItem(text), onClick, iconKey, tip);
        }

        private static ToolStripMenuItem Add(ToolStripMenuItem it, EventHandler onClick, string iconKey, string tip)
        {
            Prep(it);
            if (!string.IsNullOrEmpty(iconKey)) it.Image = MenuIcons.Get(iconKey);
            if (!string.IsNullOrEmpty(tip)) it.ToolTipText = tip;
            if (onClick != null) it.Click += onClick;
            return it;
        }

        public static ToolStripMenuItem Sub(string text, string iconKey)
        {
            ToolStripMenuItem it = new ToolStripMenuItem(text);
            Prep(it);
            if (!string.IsNullOrEmpty(iconKey)) it.Image = MenuIcons.Get(iconKey);
            StyleDropDown(it.DropDown);
            return it;
        }

        private static void StyleDropDown(ToolStripDropDown dd)
        {
            dd.BackColor = MenuColors.Bg;
            dd.ForeColor = MenuColors.Fg;
            dd.Renderer = Renderer;
            dd.Font = MenuFont;
            dd.Padding = new Padding(3, 4, 3, 4);
            ToolStripDropDownMenu ddm = dd as ToolStripDropDownMenu;
            if (ddm != null)
            {
                ddm.ImageScalingSize = new Size(18, 18);
                ddm.ShowImageMargin = true;
                ddm.ShowCheckMargin = true;
                ddm.ShowItemToolTips = true;
            }
        }

        public static ToolStripSeparator Sep()
        {
            ToolStripSeparator s = new ToolStripSeparator();
            s.ForeColor = MenuColors.Sep;
            return s;
        }

        /// <summary>让菜单（含所有子菜单）在被点到外面 / 切换窗口时自动收起。</summary>
        public static void Track(ContextMenuStrip root)
        {
            MenuTracker.Track(root);
        }
    }

    public class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        public DarkMenuRenderer() : base(new DarkColorTable())
        {
            RoundedEdges = false;
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? MenuColors.Fg : MenuColors.Disabled;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (e.Item.Selected && e.Item.Enabled)
            {
                Rectangle r = new Rectangle(3, 1, e.Item.Width - 6, e.Item.Height - 3);
                using (GraphicsPath p = Gfx.RoundRect(r, 6f))
                using (SolidBrush b = new SolidBrush(MenuColors.Hover)) e.Graphics.FillPath(b, p);
            }
            else
            {
                base.OnRenderMenuItemBackground(e);
            }
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            Rectangle r = new Rectangle(10, e.Item.Height / 2, Math.Max(4, e.Item.Width - 20), 1);
            using (SolidBrush b = new SolidBrush(MenuColors.Sep)) e.Graphics.FillRectangle(b, r);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            Graphics g = e.Graphics;
            Rectangle r = e.ImageRectangle;
            float cx = r.X + r.Width / 2f;
            float cy = r.Y + r.Height / 2f;
            if (r.Width < 4 || r.Height < 4) { cx = 13f; cy = e.Item.Height / 2f; }
            using (Pen p = new Pen(MenuColors.Fg, 2f))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                p.LineJoin = LineJoin.Round;
                g.DrawLines(p, new PointF[]
                {
                    new PointF(cx - 4.5f, cy),
                    new PointF(cx - 1.5f, cy + 3f),
                    new PointF(cx + 4.5f, cy - 3.5f)
                });
            }
        }
    }

    public class DarkColorTable : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return MenuColors.Bg; } }
        public override Color MenuBorder { get { return MenuColors.Border; } }
        public override Color MenuItemBorder { get { return Color.Transparent; } }
        public override Color MenuItemSelected { get { return MenuColors.Hover; } }
        public override Color MenuItemSelectedGradientBegin { get { return MenuColors.Hover; } }
        public override Color MenuItemSelectedGradientEnd { get { return MenuColors.Hover; } }
        public override Color MenuItemPressedGradientBegin { get { return MenuColors.Hover; } }
        public override Color MenuItemPressedGradientEnd { get { return MenuColors.Hover; } }
        public override Color ImageMarginGradientBegin { get { return MenuColors.Bg; } }
        public override Color ImageMarginGradientMiddle { get { return MenuColors.Bg; } }
        public override Color ImageMarginGradientEnd { get { return MenuColors.Bg; } }
        public override Color SeparatorDark { get { return MenuColors.Sep; } }
        public override Color SeparatorLight { get { return MenuColors.Sep; } }
        public override Color ToolStripBorder { get { return MenuColors.Border; } }
    }

    /// <summary>监听菜单打开/关闭：点菜单外面任意位置、或前台窗口切到别的程序时，收起所有已打开的菜单。</summary>
    internal static class MenuTracker
    {
        private static readonly string _logPath = Environment.GetEnvironmentVariable("LITEDESK_MENU_LOG");
        private static void Dbg(string s)
        {
            if (string.IsNullOrEmpty(_logPath)) return;
            try { File.AppendAllText(_logPath, DateTime.Now.ToString("HH:mm:ss.fff ") + s + "\r\n"); } catch { }
        }
        private static readonly List<ToolStripDropDown> Open = new List<ToolStripDropDown>();
        private static readonly Timer Poll = new Timer();
        private static IntPtr _hook = IntPtr.Zero;
        private static IntPtr _fgAtOpen = IntPtr.Zero;
        private static Native.LowLevelMouseProc _hookProc;
        private const string Tagged = "litedesk-tracked";

        static MenuTracker()
        {
            Poll.Interval = 120;
            Poll.Tick += delegate { OnTick(); };
        }

        public static void Track(ToolStripDropDown root)
        {
            if (root == null) return;
            Attach(root);
            foreach (ToolStripItem it in root.Items)
            {
                ToolStripDropDownItem di = it as ToolStripDropDownItem;
                if (di != null) Track(di.DropDown);
            }
        }

        private static void Attach(ToolStripDropDown d)
        {
            if (d == null || (d.Tag as string) == Tagged) return;
            d.Tag = Tagged;
            d.Opened += delegate { AddOpen(d); };
            d.Closed += delegate { RemoveOpen(d); };
        }

        private static void AddOpen(ToolStripDropDown d)
        {
            bool wasEmpty = Open.Count == 0;
            if (!Open.Contains(d)) Open.Add(d);
            if (wasEmpty) _fgAtOpen = Native.GetForegroundWindow();
            Dbg("AddOpen h=0x" + d.Handle.ToInt64().ToString("X") + " count=" + Open.Count + " wasEmpty=" + wasEmpty
                + " fgAtOpen=0x" + _fgAtOpen.ToInt64().ToString("X") + " bounds=" + d.Bounds);
            if (wasEmpty)
            {
                Poll.Start();
                if (_hook == IntPtr.Zero)
                {
                    _hookProc = HookProc;
                    _hook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, _hookProc, Native.GetModuleHandle(null), 0);
                    if (_hook == IntPtr.Zero) _hookProc = null;
                }
            }
        }

        private static void RemoveOpen(ToolStripDropDown d)
        {
            Open.Remove(d);
            Dbg("RemoveOpen h=0x" + (d != null && d.IsHandleCreated ? d.Handle.ToInt64().ToString("X") : "0") + " count=" + Open.Count);
            if (Open.Count == 0)
            {
                Poll.Stop();
                if (_hook != IntPtr.Zero)
                {
                    Native.UnhookWindowsHookEx(_hook);
                    _hook = IntPtr.Zero;
                    _hookProc = null;
                }
            }
        }

        private static void OnTick()
        {
            if (Open.Count == 0) { Poll.Stop(); return; }
            IntPtr fg = Native.GetForegroundWindow();
            if (fg == IntPtr.Zero || fg == _fgAtOpen) return;
            // 点菜单项时前台窗口可能变成我们自己进程里的窗口（格子/托盘/菜单）：不算切换应用，不能收菜单。
            uint fgPid;
            Native.GetWindowThreadProcessId(fg, out fgPid);
            if (fgPid == (uint)System.Diagnostics.Process.GetCurrentProcess().Id) return;
            for (int i = 0; i < Open.Count; i++)
            {
                ToolStripDropDown d = Open[i];
                if (d != null && d.Visible && d.IsHandleCreated && d.Handle == fg) return;
            }
            Dbg("CloseAll from OnTick fg=0x" + fg.ToInt64().ToString("X") + " fgAtOpen=0x" + _fgAtOpen.ToInt64().ToString("X"));
            CloseAll();
        }

        private static IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                int msg = wParam.ToInt32();
                if (msg == Native.WM_LBUTTONDOWN || msg == Native.WM_RBUTTONDOWN || msg == Native.WM_MBUTTONDOWN
                    || msg == Native.WM_NCLBUTTONDOWN || msg == Native.WM_NCRBUTTONDOWN)
                {
                    Native.MSLLHOOKSTRUCT hs = (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.MSLLHOOKSTRUCT));
                    Point pt = new Point(hs.pt.X, hs.pt.Y);
                    bool inside = false;
                    for (int i = 0; i < Open.Count; i++)
                    {
                        ToolStripDropDown d = Open[i];
                        if (d != null && d.Visible && d.Bounds.Contains(pt)) { inside = true; break; }
                    }
                    Dbg("Hook msg=0x" + msg.ToString("X") + " pt=" + pt.X + "," + pt.Y + " inside=" + inside + " open=" + Open.Count);
                    if (!inside) { Dbg("CloseAll from Hook"); CloseAll(); }
                }
            }
            return Native.CallNextHookEx(_hook, nCode, wParam, lParam);
        }

        private static void CloseAll()
        {
            ToolStripDropDown[] arr = Open.ToArray();
            Dbg("CloseAll arr=" + arr.Length);
            for (int i = 0; i < arr.Length; i++)
            {
                try
                {
                    if (arr[i] != null && arr[i].Visible)
                        arr[i].Close(ToolStripDropDownCloseReason.AppClicked);
                }
                catch { }
            }
        }
    }
}
