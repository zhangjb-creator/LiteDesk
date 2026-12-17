// 第25轮自测：① 各种来源图标统一转 .lnk（公用桌面/占用/虚拟 shell 项 CIDA/::{GUID}）② 滚轮丝滑滚动（缓动、连续小数步进、累加）。
// 编译：csc /r:bin\LiteDesk.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /main:LiteDesk.ConvScrollTest /out:bin\LiteDesk.ConvScrollTest.exe tests\ConvScrollTest.cs
// 运行前设置 LITEDESK_DATA_DIR 指向临时空目录。
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using LiteDesk;

namespace LiteDesk
{
    public static class ConvScrollTest
    {
        private static int _fail = 0;
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHParseDisplayName(string pszName, IntPtr pbc, out IntPtr ppidl, uint sfgaoIn, out uint psfgaoOut);
        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        private static void Check(string name, bool ok, string detail)
        {
            Console.WriteLine((ok ? "PASS " : "FAIL ") + name + (detail == null ? "" : "  [" + detail + "]"));
            if (!ok) _fail++;
        }

        private static byte[] PidlBytes(string shellPath)
        {
            IntPtr pidl; uint attrs;
            if (SHParseDisplayName(shellPath, IntPtr.Zero, out pidl, 0, out attrs) != 0 || pidl == IntPtr.Zero) return null;
            try
            {
                int cb = Marshal.ReadInt16(pidl);
                int total = cb + 2;
                byte[] b = new byte[total];
                Marshal.Copy(pidl, b, 0, total);
                return b;
            }
            finally { Marshal.FreeCoTaskMem(pidl); }
        }

        private static byte[] BuildCida(params string[] shellPaths)
        {
            List<byte> list = new List<byte>();
            int cidl = shellPaths.Length;
            int header = 4 + 4 * (cidl + 1);
            int parentOff = header;             // 父 PIDL = 桌面根（2 字节空 PIDL）
            byte[][] items = new byte[cidl][];
            int off = header + 2;
            for (int i = 0; i < cidl; i++)
            {
                items[i] = PidlBytes(shellPaths[i]);
                if (items[i] == null) return null;
            }
            int[] offs = new int[cidl + 1];
            offs[0] = parentOff;
            for (int i = 0; i < cidl; i++) { offs[i + 1] = off; off += items[i].Length; }
            list.AddRange(BitConverter.GetBytes(cidl));
            for (int i = 0; i <= cidl; i++) list.AddRange(BitConverter.GetBytes(offs[i]));
            list.Add(0); list.Add(0); // parent root pidl
            for (int i = 0; i < cidl; i++) list.AddRange(items[i]);
            return list.ToArray();
        }

        private static float GetScroll(FenceWindow w)
        {
            FieldInfo fi = typeof(FenceWindow).GetField("_scroll", BindingFlags.NonPublic | BindingFlags.Instance);
            return (float)fi.GetValue(w);
        }
        private static int GetMaxScroll(FenceWindow w)
        {
            MethodInfo mi = typeof(FenceWindow).GetMethod("GetGrid", BindingFlags.NonPublic | BindingFlags.Instance);
            object m = mi.Invoke(w, new object[] { w.Width, w.Height, Ui.TitleH });
            FieldInfo f = m.GetType().GetField("maxScroll");
            return (int)f.GetValue(m);
        }

        [STAThread]
        public static int Main()
        {
            Console.WriteLine("DATA_DIR=" + LayoutStore.DataDir);
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string stamp = DateTime.Now.Ticks.ToString();
            string tmpDir = Path.Combine(Path.GetTempPath(), "litedesk-cs-" + stamp);
            Directory.CreateDirectory(tmpDir);
            Directory.CreateDirectory(LayoutStore.DataDir);
            string deskLnk = Path.Combine(desktop, "LiteDeskCsLnk_" + stamp + ".lnk");
            string deskTxt = Path.Combine(desktop, "LiteDeskCsTxt_" + stamp + ".txt");
            string deskUrl = Path.Combine(desktop, "LiteDeskCsUrl_" + stamp + ".url");
            string extUrl = Path.Combine(tmpDir, "外部网页_" + stamp + ".url");
            string otherTgt = Path.Combine(tmpDir, "目标_" + stamp + ".txt");
            FenceManager mgr = null;
            FileStream lock1 = null, lock2 = null;
            try
            {
                File.WriteAllText(otherTgt, "t");
                File.WriteAllText(deskTxt, "locked desktop txt");
                File.WriteAllText(deskUrl, "[InternetShortcut]\nURL=https://example.com/\n");
                File.WriteAllText(extUrl, "[InternetShortcut]\nURL=https://example.org/\n");
                Shortcut.Create(deskLnk, otherTgt, "t");

                LayoutData seed = new LayoutData();
                seed.Version = 2;
                seed.Theme = "frost-black";
                BoxData a = new BoxData(); a.Id = "b-a"; a.Title = "A"; a.X = 60; a.Y = 60; a.W = 520; a.H = 260;
                seed.Boxes.Add(a);
                LayoutStore.Save(seed);
                mgr = new FenceManager();
                Application.DoEvents();
                FenceWindow wa = mgr.Windows[0];

                // ---- 1) 桌面 .lnk 被锁（公用桌面的典型情况）：移动失败 → 复制副本进 shortcuts，原 .lnk 留在桌面，不登记 origin
                lock1 = new FileStream(deskLnk, FileMode.Open, FileAccess.Read, FileShare.Read);
                List<int> ad1 = mgr.AddPaths(wa, new string[] { deskLnk });
                string p1 = ad1.Count == 1 ? wa.Data.Icons[wa.Data.Icons.Count - 1] : "";
                Check("1 被锁桌面 .lnk → 复制为 shortcuts 内 .lnk",
                    ad1.Count == 1 && mgr.IsPoolPath(p1) && p1.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)
                    && File.Exists(p1) && File.Exists(deskLnk)
                    && !mgr.Layout.Pool.ContainsKey(Path.GetFullPath(p1).ToLowerInvariant()),
                    "pool=" + Path.GetFileName(p1) + " deskStill=" + File.Exists(deskLnk));
                lock1.Dispose(); lock1 = null;
                mgr.RemoveIcon(wa, wa.Data.Icons.Count - 1);
                Check("1b 移出：只删副本，桌面原 .lnk 还在",
                    !File.Exists(p1) && File.Exists(deskLnk),
                    "copyGone=" + !File.Exists(p1) + " desk=" + File.Exists(deskLnk));

                // ---- 2) 桌面普通文件被锁：移动失败 → shortcuts 里建指向原文件的 .lnk，原文件留在桌面
                lock2 = new FileStream(deskTxt, FileMode.Open, FileAccess.Read, FileShare.Read);
                List<int> ad2 = mgr.AddPaths(wa, new string[] { deskTxt });
                string p2 = ad2.Count == 1 ? wa.Data.Icons[wa.Data.Icons.Count - 1] : "";
                string t2 = p2.Length > 0 ? Shortcut.Resolve(p2) : "";
                Check("2 被锁桌面 txt → .lnk 指向原位、原文件不动",
                    ad2.Count == 1 && mgr.IsPoolPath(p2) && p2.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)
                    && string.Equals(t2, deskTxt, StringComparison.OrdinalIgnoreCase) && File.Exists(deskTxt),
                    "lnk=" + Path.GetFileName(p2) + " target=" + t2);
                lock2.Dispose(); lock2 = null;
                mgr.RemoveIcon(wa, wa.Data.Icons.Count - 1);
                Check("2b 移出：只删 .lnk，原文件仍保留", !File.Exists(p2) && File.Exists(deskTxt), "");

                // ---- 3) 桌面 .url：实体进 storage + .lnk；移出时 .url 回桌面
                List<int> ad3 = mgr.AddPaths(wa, new string[] { deskUrl });
                string p3 = ad3.Count == 1 ? wa.Data.Icons[wa.Data.Icons.Count - 1] : "";
                string t3 = p3.Length > 0 ? Shortcut.Resolve(p3) : "";
                Check("3 桌面 .url → .lnk + storage 实体",
                    ad3.Count == 1 && mgr.IsPoolPath(p3) && p3.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)
                    && mgr.IsStoragePath(t3) && t3.EndsWith(".url", StringComparison.OrdinalIgnoreCase)
                    && File.Exists(t3) && !File.Exists(deskUrl),
                    "lnk=" + Path.GetFileName(p3) + " target=" + t3);
                mgr.RemoveIcon(wa, wa.Data.Icons.Count - 1);
                Check("3b 移出：.url 实体回桌面", File.Exists(deskUrl) && !File.Exists(p3), "");

                // ---- 4) 外部 .url：原位不动，只建 .lnk 指向它
                List<int> ad4 = mgr.AddPaths(wa, new string[] { extUrl });
                string p4 = ad4.Count == 1 ? wa.Data.Icons[wa.Data.Icons.Count - 1] : "";
                string t4 = p4.Length > 0 ? Shortcut.Resolve(p4) : "";
                Check("4 外部 .url → shortcuts .lnk 指向原位",
                    ad4.Count == 1 && mgr.IsPoolPath(p4) && p4.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)
                    && string.Equals(t4, extUrl, StringComparison.OrdinalIgnoreCase) && File.Exists(extUrl),
                    "lnk=" + Path.GetFileName(p4) + " target=" + t4);
                mgr.RemoveIcon(wa, wa.Data.Icons.Count - 1);

                // ---- 5) 虚拟 shell 路径 ::{GUID}（此电脑）：生成 IDList .lnk，重复拖入去重
                const string THIS_PC = "::{20D04FE0-3AEA-1069-A2D8-08002B30309D}";
                string dn;
                string shellLnk = Shortcut.CreateShellShortcut(Path.Combine(LayoutStore.DataDir, "shortcuts-tmp"), THIS_PC, "此电脑", out dn);
                string shellT = shellLnk.Length > 0 ? Shortcut.Resolve(shellLnk) : "";
                Check("5 ::{GUID} 虚拟项 → .lnk（IDList）",
                    shellLnk.Length > 0 && shellLnk.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)
                    && shellT.StartsWith("shell:") && shellT.Contains("20D04FE0"),
                    "name=" + dn + " resolve=" + shellT);
                List<int> ad5 = mgr.AddPaths(wa, new string[] { THIS_PC });
                List<int> ad5b = mgr.AddPaths(wa, new string[] { THIS_PC });
                Check("5b ::{GUID} 进格子统一为 .lnk 且去重",
                    ad5.Count == 1 && ad5b.Count == 0 && mgr.IsPoolPath(wa.Data.Icons[wa.Data.Icons.Count - 1]),
                    "add1=" + ad5.Count + " add2=" + ad5b.Count);

                // ---- 6) Shell IDList Array（桌面“回收站”等拖拽实际给的就是 CIDA）
                const string RECYCLE = "::{645FF040-5081-101B-9F08-00AA002F954E}";
                byte[] cida = BuildCida(RECYCLE);
                List<int> ad6 = cida == null ? new List<int>() : mgr.AddShellIdList(wa, cida);
                string p6 = ad6.Count == 1 ? wa.Data.Icons[wa.Data.Icons.Count - 1] : "";
                string t6 = p6.Length > 0 ? Shortcut.Resolve(p6) : "";
                Check("6 CIDA 回收站 → shortcuts .lnk",
                    ad6.Count == 1 && mgr.IsPoolPath(p6) && p6.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)
                    && File.Exists(p6) && t6.StartsWith("shell:"),
                    "lnk=" + Path.GetFileName(p6) + " resolve=" + t6);
                List<int> ad6b = mgr.AddShellIdList(wa, cida);
                Check("6b CIDA 重复拖入去重", ad6b.Count == 0 && wa.Data.Icons.Count >= 2, "add2=" + ad6b.Count);
                bool allPoolLnk = true;
                for (int i = 0; i < wa.Data.Icons.Count; i++)
                {
                    string ic = wa.Data.Icons[i] ?? "";
                    if (!mgr.IsPoolPath(ic) || !ic.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) { allPoolLnk = false; break; }
                }
                Check("6c 格内所有条目都是 shortcuts 下的 .lnk", allPoolLnk && wa.Data.Icons.Count == 2, "icons=" + wa.Data.Icons.Count);

                // ---- 7) 滚轮丝滑滚动：单次 -120 → 缓动多帧连续小数步进，最终到目标；第二次 -120 在动画中累加
                for (int i = 0; i < 28; i++) { string f = Path.Combine(tmpDir, "文件" + i + ".txt"); File.WriteAllText(f, "x" + i); }
                // 用外部的 28 个文件把格子填满：直接加进图标列表 + 刷新（避免 28 次建 lnk 拖慢测试）
                for (int i = 0; i < 28; i++) wa.Data.Icons.Add(wa.Data.Icons[0]);
                wa.ApplyBounds();
                Application.DoEvents();
                int maxScroll = GetMaxScroll(wa);
                Check("7a 格子可滚动", maxScroll >= 150, "maxScroll=" + maxScroll + " icons=" + wa.Data.Icons.Count + " size=" + wa.Width + "x" + wa.Height);
                float start = GetScroll(wa);
                bool posted = PostMessage(wa.Handle, 0x020A, new IntPtr(unchecked((short)-120) << 16), IntPtr.Zero);
                List<float> samples = new List<float>();
                int t0 = Environment.TickCount;
                bool posted2 = false;
                while (Environment.TickCount - t0 < 60) { Application.DoEvents(); System.Threading.Thread.Sleep(8); }
                posted2 = PostMessage(wa.Handle, 0x020A, new IntPtr(unchecked((short)-120) << 16), IntPtr.Zero); // 动画进行中再来一格，累加
                while (Environment.TickCount - t0 < 700)
                {
                    Application.DoEvents();
                    float s = GetScroll(wa);
                    if (samples.Count == 0 || Math.Abs(s - samples[samples.Count - 1]) > 0.01f) samples.Add(s);
                    System.Threading.Thread.Sleep(8);
                }
                float end = GetScroll(wa);
                int distinct = samples.Count - 1;
                bool hasFraction = false;
                bool monotonic = true;
                for (int i = 0; i < samples.Count; i++)
                {
                    if (Math.Abs(samples[i] - Math.Round(samples[i])) > 0.01f) hasFraction = true;
                    if (i > 0 && samples[i] < samples[i - 1] - 0.01f) monotonic = false;
                }
                FieldInfo ft = typeof(FenceWindow).GetField("_scrollTarget", BindingFlags.NonPublic | BindingFlags.Instance);
                float target = (float)ft.GetValue(wa);
                float expectedOne = GetGridCellH(wa) * 2f;
                Check("7b 滚轮缓动：多帧连续 + 非整数步进 + 单调",
                    posted && distinct >= 5 && hasFraction && monotonic,
                    "samples=" + samples.Count + " distinct=" + distinct + " fraction=" + hasFraction + " monotonic=" + monotonic);
                Check("7c 滚轮两格后到达目标（>=2*2*行高 或到最大）",
                    posted2 && Math.Abs(end - target) < 0.5f && end >= Math.Min(maxScroll, expectedOne * 2f - 1f) && end > start + expectedOne,
                    "start=" + start + " end=" + end + " target=" + target + " oneNotch=" + expectedOne + " max=" + maxScroll);
                Console.WriteLine("  scroll samples: " + string.Join(", ", samples.ConvertAll(x => x.ToString("0.0")).ToArray()));
            }
            catch (Exception ex)
            {
                Console.WriteLine("EXCEPTION " + ex.GetType().Name + ": " + ex.Message + "\n" + ex.StackTrace);
                _fail++;
            }
            finally
            {
                try { if (lock1 != null) lock1.Dispose(); } catch { }
                try { if (lock2 != null) lock2.Dispose(); } catch { }
                try { if (File.Exists(deskLnk)) File.Delete(deskLnk); } catch { }
                try { if (File.Exists(deskTxt)) File.Delete(deskTxt); } catch { }
                try { if (File.Exists(deskUrl)) File.Delete(deskUrl); } catch { }
                try { if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true); } catch { }
            }
            Console.WriteLine(_fail == 0 ? "ALL PASS" : "FAILED " + _fail);
            return _fail == 0 ? 0 : 1;
        }

        private static float GetGridCellH(FenceWindow w)
        {
            MethodInfo mi = typeof(FenceWindow).GetMethod("GetGrid", BindingFlags.NonPublic | BindingFlags.Instance);
            object m = mi.Invoke(w, new object[] { w.Width, w.Height, Ui.TitleH });
            FieldInfo f = m.GetType().GetField("cellH");
            return (float)(int)f.GetValue(m);
        }
    }
}
