// 真鼠标复现：右键标题 → 点菜单项 → 检查第一次点击是否生效（复现“要点好几下”的 bug）。
// 覆盖：解散该格子 ×N、收起/展开切换 ×N、子菜单（边角→直角）×N。
// 编译：先 build.ps1，再 csc /target:exe /r:bin\LiteDesk.exe tests\MenuClickTest.cs /out:bin\LiteDesk.MenuClickTest.exe
// 运行前设置 LITEDESK_DATA_DIR 指向临时目录（不要碰真实布局）。会短暂 Win+D 显示桌面，结束后恢复。
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace LiteDesk
{
    internal static class MenuClickTest
    {
        [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] private static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
        [DllImport("user32.dll")] private static extern bool SetProcessDpiAwarenessContext(IntPtr value);
        private const uint LDOWN = 0x0002, LUP = 0x0004, RDOWN = 0x0008, RUP = 0x0010, MOVE = 0x0001;

        private static void ToggleDesktop()
        {
            try
            {
                Type t = Type.GetTypeFromProgID("Shell.Application");
                object sh = Activator.CreateInstance(t);
                t.InvokeMember("ToggleDesktop", BindingFlags.InvokeMethod, null, sh, null);
            }
            catch { }
        }

        private static void Pump(int ms)
        {
            DateTime end = DateTime.Now.AddMilliseconds(ms);
            while (DateTime.Now < end)
            {
                Application.DoEvents();
                Thread.Sleep(20);
            }
        }

        private static void ClickAt(Point c)
        {
            SetCursorPos(c.X, c.Y);
            Pump(80);
            mouse_event(MOVE, 1, 0, 0, UIntPtr.Zero); // 触发一次真实的指针移动，让菜单更新悬停项
            SetCursorPos(c.X, c.Y);
            Pump(120);
            mouse_event(LDOWN, 0, 0, 0, UIntPtr.Zero);
            Pump(50);
            mouse_event(LUP, 0, 0, 0, UIntPtr.Zero);
            Pump(450);
        }

        private static ToolStripDropDown FindRootMenu()
        {
            try
            {
                Type mt = typeof(FenceManager).Assembly.GetType("LiteDesk.MenuTracker");
                FieldInfo f = mt.GetField("Open", BindingFlags.NonPublic | BindingFlags.Static);
                IList<ToolStripDropDown> list = f.GetValue(null) as IList<ToolStripDropDown>;
                if (list == null || list.Count == 0) return null;
                for (int i = 0; i < list.Count; i++)
                {
                    Control c = list[i] as Control;
                    if (c != null && c.Visible && c.Parent == null) return list[i];
                }
                return null;
            }
            catch { return null; }
        }

        private static List<ToolStripDropDown> AllMenus()
        {
            List<ToolStripDropDown> res = new List<ToolStripDropDown>();
            try
            {
                Type mt = typeof(FenceManager).Assembly.GetType("LiteDesk.MenuTracker");
                FieldInfo f = mt.GetField("Open", BindingFlags.NonPublic | BindingFlags.Static);
                IList<ToolStripDropDown> list = f.GetValue(null) as IList<ToolStripDropDown>;
                if (list != null)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        Control c = list[i] as Control;
                        if (c != null && c.Visible) res.Add(list[i]);
                    }
                }
            }
            catch { }
            return res;
        }

        /// <summary>用 GetItemAt 按真实像素行找出文字以 prefix 开头的菜单项中心点（Item.Bounds 可能是未缩放的逻辑坐标）。</summary>
        private static bool RowCenter(ToolStripDropDown menu, string prefix, out Point screen)
        {
            screen = Point.Empty;
            ToolStripItem target = null;
            foreach (ToolStripItem it in menu.Items)
            {
                if (it.Text != null && it.Text.StartsWith(prefix)) { target = it; break; }
            }
            if (target == null) return false;
            int y0 = -1, y1 = -1;
            for (int y = 0; y < menu.Height; y++)
            {
                ToolStripItem at = menu.GetItemAt(menu.Width / 2, y);
                if (ReferenceEquals(at, target)) { if (y0 < 0) y0 = y; y1 = y; }
            }
            if (y0 < 0) return false;
            screen = menu.PointToScreen(new Point(menu.Width / 2, (y0 + y1) / 2));
            return true;
        }

        private static void RightClick(Point p)
        {
            SetCursorPos(p.X, p.Y);
            Pump(80);
            mouse_event(RDOWN, 0, 0, 0, UIntPtr.Zero);
            Pump(40);
            mouse_event(RUP, 0, 0, 0, UIntPtr.Zero);
            Pump(400);
        }

        [STAThread]
        private static int Main(string[] args)
        {
            int trials = 12;
            if (args != null && args.Length > 0) int.TryParse(args[0], out trials);
            try { SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { }
            Ui.Init();
            Application.EnableVisualStyles();
            ToggleDesktop();
            Pump(900);
            FenceManager mgr = new FenceManager();
            Pump(900);

            StringBuilder log = new StringBuilder();
            int ok = 0, fail = 0;

            // 阶段 1：解散该格子（每次新建一个格子，右键标题 → 解散）
            for (int t = 0; t < trials; t++)
            {
                mgr.NewBox(new Point(400, 400));
                Pump(350);
                if (mgr.Windows.Count == 0) { log.AppendLine("dissolve " + t + ": no window"); fail++; continue; }
                FenceWindow w = mgr.Windows[mgr.Windows.Count - 1];
                Rectangle r = w.Bounds;
                RightClick(new Point(r.Left + (int)(r.Width * 0.40f), r.Top + (int)(22 * Ui.Scale)));
                ToolStripDropDown root = FindRootMenu();
                Point c;
                if (root == null || !RowCenter(root, "解散", out c))
                {
                    log.AppendLine("dissolve " + t + ": menu/item missing");
                    fail++; try { if (root != null) root.Close(); } catch { }
                    Pump(200); mgr.Dissolve(w); Pump(200);
                    continue;
                }
                ClickAt(c);
                bool gone = w.IsDisposed || !mgr.Windows.Contains(w);
                if (gone) ok++;
                else
                {
                    fail++;
                    log.AppendLine("dissolve " + t + ": FAILED on first click");
                    try { if (root.Visible) root.Close(); } catch { }
                    Pump(200); mgr.Dissolve(w); Pump(200);
                }
            }

            // 阶段 2：收起 / 展开 切换
            mgr.NewBox(new Point(400, 400));
            Pump(350);
            FenceWindow box = mgr.Windows.Count > 0 ? mgr.Windows[mgr.Windows.Count - 1] : null;
            if (box != null)
            {
                for (int t = 0; t < trials; t++)
                {
                    bool wantCollapsed = (t % 2 == 0);
                    Rectangle r = box.Bounds;
                    RightClick(new Point(r.Left + (int)(r.Width * 0.40f), r.Top + (int)(22 * Ui.Scale)));
                    ToolStripDropDown root = FindRootMenu();
                    Point c;
                    string label = wantCollapsed ? "收起" : "展开";
                    if (root == null || !RowCenter(root, label, out c))
                    {
                        log.AppendLine("toggle " + t + ": menu/item missing");
                        fail++; try { if (root != null) root.Close(); } catch { }
                        Pump(200); continue;
                    }
                    ClickAt(c);
                    Pump(250);
                    if (box.Data.Collapsed == wantCollapsed) ok++;
                    else
                    {
                        fail++;
                        log.AppendLine("toggle " + t + ": FAILED want=" + wantCollapsed + " got=" + box.Data.Collapsed);
                        mgr.ToggleCollapse(box);
                        Pump(300);
                    }
                }
            }

            // 阶段 3：子菜单 边角 → 直角 / 圆角
            if (box != null && mgr.Windows.Contains(box))
            {
                for (int t = 0; t < trials; t++)
                {
                    bool wantSquare = (t % 2 == 0);
                    string subLabel = wantSquare ? "直角" : "圆角";
                    Rectangle r = box.Bounds;
                    RightClick(new Point(r.Left + (int)(r.Width * 0.40f), r.Top + (int)(22 * Ui.Scale)));
                    ToolStripDropDown root = FindRootMenu();
                    Point c;
                    if (root == null || !RowCenter(root, "边角", out c))
                    {
                        log.AppendLine("submenu " + t + ": root/边角 missing");
                        fail++; try { if (root != null) root.Close(); } catch { }
                        Pump(200); continue;
                    }
                    SetCursorPos(c.X, c.Y);
                    Pump(60);
                    mouse_event(MOVE, 1, 0, 0, UIntPtr.Zero);
                    SetCursorPos(c.X, c.Y);
                    Pump(450);
                    // 悬停后子菜单打开：找到含“直角”的可见下拉
                    ToolStripDropDown sub = null;
                    List<ToolStripDropDown> ms = AllMenus();
                    for (int i = 0; i < ms.Count; i++)
                    {
                        if (ms[i] == root) continue;
                        bool has = false;
                        foreach (ToolStripItem it in ms[i].Items) if (it.Text == "直角") { has = true; break; }
                        if (has) { sub = ms[i]; break; }
                    }
                    Point sc;
                    if (sub == null || !RowCenter(sub, subLabel, out sc))
                    {
                        log.AppendLine("submenu " + t + ": submenu missing (visibleMenus=" + ms.Count + ")");
                        fail++; try { if (root != null) root.Close(); } catch { }
                        Pump(200); continue;
                    }
                    ClickAt(sc);
                    string want = wantSquare ? "square" : "round";
                    if (box.Data.Radius == want) ok++;
                    else
                    {
                        fail++;
                        log.AppendLine("submenu " + t + ": FAILED want=" + want + " got=" + box.Data.Radius);
                        mgr.SetRadius(box, want);
                    }
                }
            }

            log.AppendLine("SUMMARY totalOk=" + ok + " fail=" + fail + " (trials per phase=" + trials + ")");
            File.WriteAllText(Path.Combine(Environment.GetEnvironmentVariable("TEMP") ?? ".", "litedesk-menuclick.log"), log.ToString());
            try { mgr.CloseAll(); } catch { }
            Pump(300);
            ToggleDesktop();
            Pump(400);
            Console.WriteLine(log.ToString());
            return fail == 0 ? 0 : 1;
        }
    }
}
