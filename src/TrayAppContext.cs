using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace LiteDesk
{
    /// <summary>托盘图标 + 菜单 + 单实例唤醒 + 开机自启。</summary>
    public class TrayAppContext : ApplicationContext
    {
        private readonly FenceManager _mgr;
        private readonly NotifyIcon _tray;
        private readonly ContextMenuStrip _menu;
        private readonly Form _invoker;
        private readonly EventWaitHandle _showEvent;
        private readonly Thread _waitThread;
        private readonly Icon _icon;
        private volatile bool _exit;

        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValue = "LiteDesk";

        public TrayAppContext()
        {
            // 隐藏消息泵：把后台线程的唤醒事件转回 UI 线程
            _invoker = new Form();
            _invoker.ShowInTaskbar = false;
            _invoker.FormBorderStyle = FormBorderStyle.None;
            _invoker.StartPosition = FormStartPosition.Manual;
            _invoker.Location = new Point(-32000, -32000);
            _invoker.Size = new Size(1, 1);
            IntPtr unused = _invoker.Handle;

            _mgr = new FenceManager();
            _mgr.NotifyCallback = delegate(string title, string text) { ShowBalloon(title, text); };
            _mgr.TrayMenuCallback = delegate(Point pt) { ShowMenuAt(pt); };

            _icon = BuildIcon();
            _tray = new NotifyIcon();
            _tray.Icon = _icon;
            _tray.Text = "LiteDesk 轻桌面 · 双击显示/隐藏";
            _tray.Visible = true;
            ShowBalloon("LiteDesk 轻桌面已启动", "双击托盘图标显示/隐藏全部格子；右键图标打开菜单");
            _tray.MouseDoubleClick += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) _mgr.ToggleAllHidden();
            };

            _menu = new ContextMenuStrip();
            DarkMenu.Style(_menu);
            _menu.Opening += delegate { RebuildMenu(); };
            _tray.ContextMenuStrip = _menu;

            _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "LiteDesk_ShowAll");
            _waitThread = new Thread(WaitLoop);
            _waitThread.IsBackground = true;
            _waitThread.Start();
        }

        private void WaitLoop()
        {
            while (!_exit)
            {
                if (_showEvent.WaitOne(400))
                {
                    try
                    {
                        _invoker.BeginInvoke((MethodInvoker)delegate { if (!_exit) _mgr.ShowAll(); });
                    }
                    catch { }
                }
            }
        }

        // ---------------------------------------------------------------- 托盘菜单

        private void RebuildMenu()
        {
            DisposeMenuItems(_menu.Items);
            _menu.Items.Add(DarkMenu.Item(_mgr.AllHidden ? "显示全部格子" : "隐藏全部格子", delegate { _mgr.ToggleAllHidden(); },
                _mgr.AllHidden ? "eye" : "hide", "也可以双击托盘图标"));
            _menu.Items.Add(DarkMenu.Item("新建格子", delegate { _mgr.NewBox(null); }, "plus", "新建一个空白格子"));
            _menu.Items.Add(DarkMenu.Item("整理全部", delegate { _mgr.ArrangeAll(); }, "grid", "所有格子按两列排到屏幕左上角"));
            _menu.Items.Add(DarkMenu.Sep());

            ToolStripMenuItem theme = DarkMenu.Sub("主题", "palette");
            for (int i = 0; i < Themes.All.Length; i++)
            {
                if (i == Themes.ClassicCount) theme.DropDownItems.Add(DarkMenu.Sep());
                ThemeDef td = Themes.All[i];
                ToolStripMenuItem it = DarkMenu.Item(td.Name, delegate { _mgr.SetTheme(td.Id); }, "theme:" + td.Id, null);
                it.Checked = _mgr.ThemeId == td.Id;
                theme.DropDownItems.Add(it);
            }
            _menu.Items.Add(theme);
            _menu.Items.Add(DarkMenu.Sep());

            ToolStripMenuItem auto = DarkMenu.Item("开机自启", delegate { ToggleAutoStart(); }, "power", "登录 Windows 后自动启动 LiteDesk");
            auto.Checked = IsAutoStart();
            _menu.Items.Add(auto);
            _menu.Items.Add(DarkMenu.Sep());
            _menu.Items.Add(DarkMenu.Item("退出", delegate { ExitApp(); }, "exit", "退出 LiteDesk（格子会隐藏，布局已保存）"));
            DarkMenu.Track(_menu);
        }

        /// <summary>清空并释放旧菜单项（含子菜单下拉），防止托盘菜单反复重建堆积控件和图标句柄。</summary>
        private static void DisposeMenuItems(ToolStripItemCollection items)
        {
            while (items.Count > 0)
            {
                ToolStripItem it = items[0];
                ToolStripDropDownItem di = it as ToolStripDropDownItem;
                items.RemoveAt(0);
                if (di != null) DisposeMenuItems(di.DropDownItems);
                try { it.Dispose(); } catch { }
            }
        }

        private void ShowMenuAt(Point pt)
        {
            RebuildMenu();
            _menu.Show(pt);
        }

        // ---------------------------------------------------------------- 气泡/自启/退出

        private void ShowBalloon(string title, string text)
        {
            try
            {
                _tray.BalloonTipTitle = title;
                _tray.BalloonTipText = text;
                _tray.ShowBalloonTip(2500);
            }
            catch { }
        }

        private static bool IsAutoStart()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, false))
                {
                    if (k == null) return false;
                    return k.GetValue(RunValue) != null;
                }
            }
            catch { return false; }
        }

        private void ToggleAutoStart()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (k == null) return;
                    if (IsAutoStart()) k.DeleteValue(RunValue, false);
                    else k.SetValue(RunValue, "\"" + Application.ExecutablePath + "\"");
                }
                ShowBalloon("轻桌面", IsAutoStart() ? "已开启开机自启" : "已关闭开机自启");
            }
            catch (Exception ex)
            {
                ShowBalloon("开机自启设置失败", ex.Message);
            }
        }

        private void ExitApp()
        {
            _exit = true;
            try { _tray.Visible = false; _tray.Dispose(); } catch { }
            try { _mgr.CloseAll(); } catch { }
            try { _showEvent.Set(); } catch { }
            try { _invoker.Dispose(); } catch { }
            try { _icon.Dispose(); } catch { }
            ExitThread();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _exit = true;
                try { _tray.Visible = false; _tray.Dispose(); } catch { }
                try { _mgr.CloseAll(); } catch { }
                try { _showEvent.Set(); } catch { }
                try { _invoker.Dispose(); } catch { }
                try { _icon.Dispose(); } catch { }
            }
            base.Dispose(disposing);
        }

        // ---------------------------------------------------------------- 图标

        private static Icon BuildIcon()
        {
            using (Bitmap bmp = new Bitmap(32, 32, PixelFormat.Format32bppPArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);
                    RectangleF r = new RectangleF(1.5f, 1.5f, 29f, 29f);
                    using (GraphicsPath p = Gfx.RoundRect(r, 8.5f))
                    {
                        using (LinearGradientBrush lb = new LinearGradientBrush(r,
                            Color.FromArgb(255, 59, 130, 246), Color.FromArgb(255, 6, 182, 212), 45f))
                            g.FillPath(lb, p);
                        // 亮白描边，让托盘小图标在深浅任务栏上都更醒目
                        using (Pen ring = new Pen(Color.FromArgb(235, 255, 255, 255), 2f))
                        {
                            ring.LineJoin = LineJoin.Round;
                            g.DrawPath(ring, p);
                        }
                    }
                    using (SolidBrush wb = new SolidBrush(Color.White))
                    {
                        using (GraphicsPath p1 = Gfx.RoundRect(new RectangleF(7, 7, 8, 8), 2.5f)) g.FillPath(wb, p1);
                        using (GraphicsPath p2 = Gfx.RoundRect(new RectangleF(17, 7, 8, 8), 2.5f)) g.FillPath(wb, p2);
                        using (GraphicsPath p3 = Gfx.RoundRect(new RectangleF(7, 17, 18, 8), 2.5f)) g.FillPath(wb, p3);
                    }
                }
                IntPtr h = bmp.GetHicon();
                try
                {
                    using (Icon tmp = Icon.FromHandle(h)) return (Icon)tmp.Clone();
                }
                finally { Native.DestroyIcon(h); }
            }
        }
    }
}
