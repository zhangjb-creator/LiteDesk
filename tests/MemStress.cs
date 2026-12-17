// LiteDesk 短线内存压力测试：反复做「主题切换 / 悬停 / 收起展开 / 右键菜单开关 / 图标菜单 / 托盘菜单重建 / 拖动 / 增删图标」，
// 采样工作集、私有内存、GDI/USER 句柄、托管堆，判断有没有持续增长（泄漏）。
// 编译：csc /codepage:65001 /r:bin\LiteDesk.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /main:LiteDesk.MemStress /out:<临时目录>\MemStress.exe tests\MemStress.cs
// 运行前必须把 LITEDESK_DATA_DIR 设为临时目录。
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using LiteDesk;

namespace LiteDesk
{
    public static class MemStress
    {
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] private static extern uint GetGuiResources(IntPtr hProcess, uint flags);

        private const int WM_MOUSEMOVE = 0x0200;
        private const int WM_MOUSELEAVE = 0x02A3;

        private static IntPtr LP(int x, int y) { return (IntPtr)((y << 16) | (x & 0xFFFF)); }
        private static void Pump(int ms)
        {
            int end = Environment.TickCount + ms;
            while (Environment.TickCount < end) { Application.DoEvents(); Thread.Sleep(5); }
        }

        private static Process _proc;
        private static int _gdi, _user;
        private static long _ws, _priv, _heap, _handles;
        private static void Sample()
        {
            _proc.Refresh();
            _ws = _proc.WorkingSet64;
            _priv = _proc.PrivateMemorySize64;
            _handles = _proc.HandleCount;
            _gdi = (int)GetGuiResources(_proc.Handle, 0);
            _user = (int)GetGuiResources(_proc.Handle, 1);
            _heap = GC.GetTotalMemory(false);
        }
        private static void FullGc()
        {
            for (int i = 0; i < 3; i++)
            {
                GC.Collect(2, GCCollectionMode.Forced, true);
                GC.WaitForPendingFinalizers();
                Application.DoEvents();
            }
        }
        private static readonly List<string> _log = new List<string>();
        private static string Row(string tag)
        {
            string r = string.Format("{0},{1:HH:mm:ss},{2:F1},{3:F1},{4},{5},{6},{7:F1}",
                tag, DateTime.Now, _ws / 1048576.0, _priv / 1048576.0, _handles, _gdi, _user, _heap / 1048576.0);
            _log.Add(r);
            return r;
        }

        private static MethodInfo _closeAll;
        private static void CloseMenus()
        {
            try { if (_closeAll != null) _closeAll.Invoke(null, null); } catch { }
        }

        [STAThread]
        public static int Main(string[] args)
        {
            _logFile = Path.Combine(Path.GetTempPath(), "litedesk-memstress-log.txt");
            try { File.WriteAllText(_logFile, ""); } catch { }
            StreamWriter sw = new StreamWriter(_logFile, true);
            sw.AutoFlush = true;
            Console.SetOut(sw);
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
            {
                try { Console.WriteLine("UNHANDLED: " + (e.ExceptionObject == null ? "null" : e.ExceptionObject.ToString())); } catch { }
            };
            int cycles = args.Length > 0 ? int.Parse(args[0]) : 120;
            string dataDir = LayoutStore.DataDir;
            string outCsv = args.Length > 1 ? args[1] : Path.Combine(dataDir, "memstress.csv");
            Console.WriteLine("DATA_DIR=" + dataDir + " cycles=" + cycles);

            string filesDir = Path.Combine(Path.GetTempPath(), "litedesk-memstress-files-" + DateTime.Now.Ticks);
            Directory.CreateDirectory(filesDir);
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string seed = new string('x', 200);
            // 2 个格子，各 12 个真实文件（普通文件，只记路径，不移动桌面文件）
            List<string> pool = new List<string>();
            for (int i = 0; i < 24; i++)
            {
                string p = Path.Combine(filesDir, "样本文件_" + i + (i % 3 == 0 ? ".pdf" : (i % 3 == 1 ? ".txt" : ".png")));
                File.WriteAllText(p, seed);
                pool.Add(p);
            }
            string folder = Path.Combine(filesDir, "示例文件夹");
            Directory.CreateDirectory(folder);

            LayoutData seedData = new LayoutData();
            seedData.Version = 2;
            seedData.Theme = "frost-black";
            BoxData a = new BoxData(); a.Id = "ms-a"; a.Title = "压力测试 A"; a.X = 40; a.Y = 40; a.W = 460; a.H = 360;
            for (int i = 0; i < 12; i++) a.Icons.Add(pool[i]);
            a.Icons.Add(folder);
            BoxData b = new BoxData(); b.Id = "ms-b"; b.Title = "压力测试 B"; b.X = 540; b.Y = 40; b.W = 420; b.H = 330; b.Collapsed = true;
            for (int i = 12; i < 24; i++) b.Icons.Add(pool[i]);
            seedData.Boxes.Add(a); seedData.Boxes.Add(b);
            LayoutStore.Save(seedData);

            Console.WriteLine("ts,tag,time,ws_mb,priv_mb,handles,gdi,user,managed_heap_mb");
            _proc = Process.GetCurrentProcess();
            _closeAll = typeof(FenceManager).Assembly.GetType("LiteDesk.MenuTracker")
                .GetMethod("CloseAll", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            MethodInfo trayShow = typeof(TrayAppContext).GetMethod("ShowMenuAt", BindingFlags.Instance | BindingFlags.NonPublic);
            FenceManager mgr = null;
            TrayAppContext ctx = null;
            int fail = 0;
            try
            {
                mgr = new FenceManager();
                ctx = new TrayAppContext();
                Pump(300);
                FenceWindow w = mgr.Windows[0], w2 = mgr.Windows[1];
                Console.WriteLine("windows=" + mgr.Windows.Count + " w1=" + w.Width + "x" + w.Height + " w2=" + w2.Width + "x" + w2.Height);

                string[] themes = { "clear-dark", "frost", "frost-black", "night", "amber" };
                string[] spacings = { "tight", "normal", "loose" };
                string[] radii = { "round", "square" };
                int menuOpens = 0, iconMenus = 0, trayMenus = 0, hovers = 0, toggles = 0, themesW = 0, moves = 0;

                // 一次完整交互（不含菜单关闭等待，由调用方控制节奏）
                Action<int> oneRound = delegate(int iter)
                {
                    // 主题切换（触发全部格子重绘）
                    mgr.SetTheme(themes[iter % themes.Length]); themesW++;
                    // 鼠标悬停 + 离开（触发 tooltip / hover 高亮）
                    for (int k = 0; k < 6; k++)
                    {
                        int hx = 30 + (k * 61) % Math.Max(1, w.Width - 40);
                        int hy = 20 + (k * 37) % Math.Max(1, w.Height - 30);
                        SendMessage(w.Handle, WM_MOUSEMOVE, IntPtr.Zero, LP(hx, hy));
                        hovers++;
                    }
                    SendMessage(w.Handle, WM_MOUSELEAVE, IntPtr.Zero, IntPtr.Zero);
                    Pump(15);
                    // 收起/展开动画
                    mgr.ToggleCollapse(w); toggles++;
                    Pump(35);
                    // 格子右键菜单（标题处）
                    w.ShowContextMenu(new Point(w.Left + 70, w.Top + 18)); menuOpens++;
                    Pump(40);
                    CloseMenus();
                    Pump(40);
                    // 图标右键菜单
                    w.ShowContextMenu(new Point(w.Left + 60, w.Top + 110)); iconMenus++;
                    Pump(40);
                    CloseMenus();
                    Pump(40);
                    // 托盘菜单（重建菜单项并释放旧项）
                    try { trayShow.Invoke(ctx, new object[] { new Point(w.Left + 200, w.Top + 100) }); trayMenus++; } catch { }
                    Pump(40);
                    CloseMenus();
                    Pump(40);
                    // 拖动/改边角/改间距
                    w.Data.X = 40 + (iter % 7) * 6;
                    w.Data.Y = 40 + (iter % 5) * 4;
                    mgr.SetRadius(w, radii[iter % radii.Length]);
                    mgr.SetSpacing(w, spacings[iter % spacings.Length]);
                    w.ApplyBounds(); moves++;
                    // 偶尔增删一个收纳池样本（走一遍池移动/取回路径）
                    if (iter % 15 == 0)
                    {
                        string tmp = Path.Combine(filesDir, "临时_" + iter + ".txt");
                        File.WriteAllText(tmp, "t");
                        List<int> added = mgr.AddPaths(w2, new string[] { tmp });
                        Pump(30);
                        if (w2.Data.Icons.Count > 0) mgr.RemoveIcon(w2, w2.Data.Icons.Count - 1);
                        Pump(30);
                    }
                };

                // 预热（前 10 轮，让 JIT、缓存位图、字体池、图标缓存等一次性分配都就位）
                for (int i = 0; i < 10; i++) { oneRound(i); Pump(20); }
                Pump(120);
                FullGc(); Sample();
                long ws0 = _ws, priv0 = _priv, heap0 = _heap, h0 = _handles; int gdi0 = _gdi, user0 = _user;
                Console.WriteLine(Row("BASE") + ",WARMUP");

                long wsMax = 0, privMax = 0;
                for (int i = 0; i < cycles; i++)
                {
                    oneRound(i + 10);
                    Pump(20);
                    if ((i + 1) % 10 == 0 || i == cycles - 1)
                    {
                        Sample();
                        if (_ws > wsMax) wsMax = _ws;
                        if (_priv > privMax) privMax = _priv;
                        // 原始采样（不强制 GC）：观察工作集峰值与趋势
                        Console.WriteLine(Row("RAW") + ",iter=" + (i + 11));
                    }
                }
                Pump(150);
                Sample(); Console.WriteLine(Row("RAW-END") + ",before_gc");
                FullGc(); Sample();
                Console.WriteLine(Row("END") + ",after_gc");
                long ws1 = _ws, priv1 = _priv, heap1 = _heap, h1 = _handles; int gdi1 = _gdi, user1 = _user;

                double dWs = (ws1 - ws0) / 1048576.0, dPriv = (priv1 - priv0) / 1048576.0, dHeap = (heap1 - heap0) / 1048576.0;
                long dH = h1 - h0; int dGdi = gdi1 - gdi0, dUser = user1 - user0;
                Console.WriteLine(string.Format("stats rounds={0} menuOpens={1} iconMenus={2} trayMenus={3} hovers={4} toggles={5} themes={6} moves={7}",
                    cycles, menuOpens, iconMenus, trayMenus, hovers, toggles, themesW, moves));
                Console.WriteLine(string.Format("delta after GC: ws={0:+0.0;-0.0}MB priv={1:+0.0;-0.0}MB heap={2:+0.0;-0.0}MB handles={3:+0;-0} gdi={4:+0;-0} user={5:+0;-0}  peak ws={6:F1}MB priv={7:F1}MB",
                    dWs, dPriv, dHeap, dH, dGdi, dUser, wsMax / 1048576.0, privMax / 1048576.0));
                Console.WriteLine(string.Format("absolute END: ws={0:F1}MB priv={1:F1}MB heap={2:F1}MB handles={3} gdi={4} user={5}",
                    ws1 / 1048576.0, priv1 / 1048576.0, heap1 / 1048576.0, h1, gdi1, user1));

                // 判定阈值：N 轮大量交互后，GC 后各指标不应继续爬升
                Check("托管堆 GC 后增长 <= 3MB", dHeap <= 3.0, dHeap.ToString("+0.00;-0.00") + "MB");
                Check("GDI 句柄增长 <= 15", dGdi <= 15, dGdi.ToString("+0;-0"));
                Check("USER 句柄增长 <= 15", dUser <= 15, dUser.ToString("+0;-0"));
                Check("进程句柄增长 <= 60", dH <= 60, dH.ToString("+0;-0"));
                Check("工作集(GC后)增长 <= 12MB", dWs <= 12.0, dWs.ToString("+0.0;-0.0") + "MB");
                Check("私有内存(GC后)增长 <= 8MB", dPriv <= 8.0, dPriv.ToString("+0.0;-0.0") + "MB");

                // 写 CSV（含每轮采样，方便事后画趋势）
                string[] lines = _log.ToArray();
                string csv = "tag,time,ws_mb,priv_mb,handles,gdi,user,managed_heap_mb,note\r\n" + string.Join("\r\n", lines) + "\r\n";
                File.WriteAllText(outCsv, csv, System.Text.Encoding.UTF8);
                Console.WriteLine("CSV=" + outCsv + " lines=" + lines.Length);
            }
            catch (Exception ex)
            {
                Console.WriteLine("EXCEPTION: " + ex);
                fail++;
            }
            Console.WriteLine(fail == 0 ? "ALL PASS" : ("FAILED " + fail));
            return fail == 0 ? 0 : 1;
        }

        private static void Check(string name, bool ok, string detail)
        {
            Console.WriteLine((ok ? "PASS " : "FAIL ") + name + "  [" + detail + "]");
            if (!ok) _fail++;
        }
        private static int _fail;
        private static string _logFile;
        private static void L(string s)
        {
            try { Console.WriteLine(s); } catch { }
            try { if (_logFile != null) File.AppendAllText(_logFile, s + "\r\n"); } catch { }
        }
    }
}
