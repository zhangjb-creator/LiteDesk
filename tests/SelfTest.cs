// LiteDesk 自测：统一快捷方式收纳模型（shortcuts 只放 .lnk、桌面实体进 storage、外部目标建 .lnk）+ 格子拖动 + 移出还原 + 动画/崩溃回归。
// 编译：csc /r:bin\LiteDesk.exe /main:LiteDesk.SelfTest /out:bin\LiteDesk.SelfTest.exe tests\SelfTest.cs
// 运行前必须设置 LITEDESK_DATA_DIR 指向临时目录，避免碰真实布局。
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;
using LiteDesk;

namespace LiteDesk
{
    public static class SelfTest
    {
        private static int _fail = 0;
        private static void Check(string name, bool ok, string detail)
        {
            Console.WriteLine((ok ? "PASS " : "FAIL ") + name + (detail == null ? "" : "  [" + detail + "]"));
            if (!ok) _fail++;
        }

        private static string LnkTarget(string lnk)
        {
            string t = Shortcut.Resolve(lnk);
            return t ?? "";
        }

        [STAThread]
        public static int Main()
        {
            string dataDir = LayoutStore.DataDir;
            Console.WriteLine("DATA_DIR=" + dataDir);
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string stamp = DateTime.Now.Ticks.ToString();
            string deskFile = Path.Combine(desktop, "LiteDeskSelfTest_" + stamp + ".txt");
            string deskFolder = Path.Combine(desktop, "LiteDeskSelfTestDir_" + stamp);
            string desktopLnk = Path.Combine(desktop, "LiteDeskSelfTestLnk_" + stamp + ".lnk");
            string otherDir = Path.Combine(Path.GetTempPath(), "litedesk-selftest-other");
            string otherFile = Path.Combine(otherDir, "报告_litedesk_" + stamp + ".pdf");
            string otherFile2 = Path.Combine(otherDir, "另一个目标_" + stamp + ".txt");

            FenceManager mgr = null;
            try
            {
                Directory.CreateDirectory(dataDir);
                Directory.CreateDirectory(otherDir);
                Directory.CreateDirectory(deskFolder);
                File.WriteAllText(Path.Combine(deskFolder, "inside.txt"), "folder test");
                File.WriteAllText(deskFile, "desktop test");
                File.WriteAllText(otherFile, "%PDF test");
                File.WriteAllText(otherFile2, "other target");
                Shortcut.Create(desktopLnk, otherFile2, "test");
                LayoutData seed = new LayoutData();
                seed.Version = 2;
                seed.Theme = "frost-black";
                BoxData a = new BoxData(); a.Id = "b-a"; a.Title = "A"; a.X = 40; a.Y = 40; a.W = 420; a.H = 320;
                BoxData b = new BoxData(); b.Id = "b-b"; b.Title = "B"; b.X = 500; b.Y = 40; b.W = 420; b.H = 320; b.Collapsed = true;
                seed.Boxes.Add(a); seed.Boxes.Add(b);
                LayoutStore.Save(seed);

                mgr = new FenceManager();
                Application.DoEvents();
                FenceWindow wa = mgr.Windows[0], wb = mgr.Windows[1];
                string poolDir = mgr.PoolDir, storageDir = mgr.StorageDir;

                // 1) 桌面文件拖入：实体进 storage，shortcuts 里放 .lnk 快捷方式，桌面原文件消失
                List<int> added = mgr.AddPaths(wa, new string[] { deskFile });
                string p1 = wa.Data.Icons.Count > 0 ? wa.Data.Icons[0] : "";
                string t1 = LnkTarget(p1);
                Check("1 桌面文件 → .lnk + storage 实体",
                    added.Count == 1 && mgr.IsPoolPath(p1) && p1.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)
                    && mgr.IsStoragePath(t1) && File.Exists(t1) && !File.Exists(deskFile),
                    "lnk=" + Path.GetFileName(p1) + " target=" + t1);

                // 1b) shortcuts 目录里全都是 .lnk
                bool allLnk = true;
                foreach (string e in Directory.GetFileSystemEntries(poolDir))
                    if (!e.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) allLnk = false;
                Check("1b shortcuts 只有 .lnk", allLnk, "entries=" + Directory.GetFileSystemEntries(poolDir).Length);

                // 1c) 桌面文件夹同样变快捷方式
                List<int> addedDir = mgr.AddPaths(wa, new string[] { deskFolder });
                string pDir = wa.Data.Icons[wa.Data.Icons.Count - 1];
                string tDir = LnkTarget(pDir);
                Check("1c 桌面文件夹 → .lnk + storage 文件夹",
                    addedDir.Count == 1 && pDir.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)
                    && mgr.IsStoragePath(tDir) && Directory.Exists(tDir) && !Directory.Exists(deskFolder)
                    && File.Exists(Path.Combine(tDir, "inside.txt")),
                    "lnk=" + Path.GetFileName(pDir) + " target=" + tDir);

                // 2) 非桌面文件：原文件不动，只建 .lnk
                List<int> added2 = mgr.AddPaths(wa, new string[] { otherFile });
                string p2 = wa.Data.Icons[wa.Data.Icons.Count - 1];
                Check("2 非桌面文件 → .lnk 指向原位", added2.Count == 1 && File.Exists(otherFile)
                    && mgr.IsPoolPath(p2) && p2.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) && LnkTarget(p2) == otherFile,
                    "lnk=" + Path.GetFileName(p2));
                Check("2b 重复拖入去重", mgr.AddPaths(wa, new string[] { otherFile }).Count == 0, "icons=" + wa.Data.Icons.Count);

                // 2c) 桌面上已有的 .lnk：搬进 shortcuts 并登记原位置（指向另一个目标，避免被 2 的去重命中）
                List<int> added3 = mgr.AddPaths(wa, new string[] { desktopLnk });
                string p3 = wa.Data.Icons[wa.Data.Icons.Count - 1];
                Check("2c 桌面 .lnk 原样移入", added3.Count == 1 && mgr.IsPoolPath(p3) && !File.Exists(desktopLnk)
                    && p3.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)
                    && mgr.Layout.Pool.ContainsKey(p3.ToLowerInvariant()),
                    "lnk=" + Path.GetFileName(p3) + " pool=" + mgr.Layout.Pool.Count);

                // 3) 格子间拖动（Id + 下标 + 路径）：A -> B（B 原来收起，放下后自动展开）
                bool moved = mgr.MoveIconById("b-a", 0, p1, wb, 0);
                Check("3 拖到另一格", moved && wb.Data.Icons.Count == 1 && wb.Data.Icons[0] == p1 && !wa.Data.Icons.Contains(p1) && !wb.Data.Collapsed,
                    "wbIcons=" + wb.Data.Icons.Count + " collapsed=" + wb.Data.Collapsed);

                // 4) 同格内排序：B 再加一个，把第 0 个拖到末尾
                wb.Data.Icons.Add(p2);
                bool re = mgr.MoveIconById("b-b", 0, p1, wb, 2);
                Check("4 同格排序", re && wb.Data.Icons.Count == 2 && wb.Data.Icons[0] == p2 && wb.Data.Icons[1] == p1,
                    "order0=" + Path.GetFileName(wb.Data.Icons[0]));

                // 5) 错误来源 id 拒绝
                Check("5 错误来源 id 不移动", !mgr.MoveIconById("b-none", 0, p1, wa, 0) && wb.Data.Icons.Count == 2, "");

                // 6) 从 B 拖回 A
                bool back = mgr.MoveIconById("b-b", 1, p1, wa, 0);
                Check("6 拖回 A", back && wa.Data.Icons.Contains(p1) && !wb.Data.Icons.Contains(p1), "A=" + wa.Data.Icons.Count);

                // 7) 移除单个图标：storage 实体回到桌面、快捷方式删除
                int idx = wa.Data.Icons.IndexOf(p1);
                mgr.RemoveIcon(wa, idx);
                Check("7 移出：实体回桌面、快捷方式删除",
                    File.Exists(deskFile) && !File.Exists(p1) && !File.Exists(t1) && !mgr.Layout.Pool.ContainsKey(p1.ToLowerInvariant()),
                    "deskExists=" + File.Exists(deskFile) + " storageExists=" + File.Exists(t1));

                // 7b) 移除桌面原本的 .lnk：原样回到桌面
                int idx3 = wa.Data.Icons.IndexOf(p3);
                mgr.RemoveIcon(wa, idx3);
                Check("7b 桌面 .lnk 移回原位置", File.Exists(desktopLnk) && !File.Exists(p3), "deskLnk=" + File.Exists(desktopLnk));

                // 8) 清空格子：桌面文件放回桌面，外部目标文件不动、只删快捷方式
                mgr.AddPaths(wa, new string[] { deskFile });
                mgr.ClearIcons(wa);
                Check("8 清空：桌面实体回桌面、外部原文件不动",
                    File.Exists(deskFile) && File.Exists(otherFile) && wa.Data.Icons.Count == 0
                    && Directory.GetFileSystemEntries(poolDir).Length == 0
                    && mgr.Layout.Pool.Count == 0,
                    "poolFiles=" + Directory.GetFileSystemEntries(poolDir).Length + " pool=" + mgr.Layout.Pool.Count);

                // 9) 解散格子：内容放回桌面/原位
                mgr.AddPaths(wb, new string[] { deskFile });
                string poolB = wb.Data.Icons[wb.Data.Icons.Count - 1];
                mgr.Dissolve(wb);
                Check("9 解散格子放回文件", File.Exists(deskFile) && !File.Exists(poolB) && mgr.Layout.Boxes.Count == 1 && mgr.Windows.Count == 1,
                    "boxes=" + mgr.Layout.Boxes.Count);

                // 10) 拖到桌面（资源管理器把 storage 实体拖走）：条目同步清理、快捷方式删除
                mgr.AddPaths(wa, new string[] { deskFile });
                string iconC = wa.Data.Icons[wa.Data.Icons.Count - 1];
                string targetC = LnkTarget(iconC);
                string deskMoved = Path.Combine(desktop, Path.GetFileName(targetC));
                try { if (File.Exists(deskMoved)) File.Delete(deskMoved); } catch { }
                if (File.Exists(targetC)) File.Move(targetC, deskMoved);
                mgr.AfterIconDrag(iconC, targetC);
                Check("10 外部拖出后清理条目与快捷方式",
                    !wa.Data.Icons.Contains(iconC) && !File.Exists(iconC) && !mgr.Layout.Pool.ContainsKey(iconC.ToLowerInvariant()),
                    "icons=" + wa.Data.Icons.Count);

                // 11) 落位动画调用不抛异常
                bool animOk = true;
                try { wa.PlayDropAnimation(new List<int> { 0 }); Application.DoEvents(); }
                catch (Exception ex) { animOk = false; Console.WriteLine("anim ex: " + ex.Message); }
                Check("11 落位动画", animOk, "");

                // 12) 落盘：layout.json 里能看到 pool 字段与 b-a
                string json = File.ReadAllText(LayoutStore.LayoutFile);
                Check("12 layout.json 含 pool 字段", json.IndexOf("\"pool\"", StringComparison.Ordinal) >= 0 && json.IndexOf("b-a", StringComparison.Ordinal) >= 0, json.Length + " chars");

                // 13) 崩溃回归：动画（收起/落下）还在跑时立刻解散格子 → 不能抛 ObjectDisposedException
                bool crashOk = true;
                try
                {
                    mgr.NewBox(null);
                    FenceWindow nw = mgr.Windows[mgr.Windows.Count - 1];
                    mgr.AddPaths(nw, new string[] { otherFile });
                    nw.PlayDropAnimation(new List<int> { 0 });
                    nw.ToggleCollapseAnimated();
                    mgr.Dissolve(nw);
                    for (int k = 0; k < 30; k++) { Application.DoEvents(); System.Threading.Thread.Sleep(15); }
                    nw = null;
                    GC.Collect(); GC.WaitForPendingFinalizers();
                    Application.DoEvents();
                }
                catch (Exception ex2) { crashOk = false; Console.WriteLine("dissolve-anim ex: " + ex2.GetType().Name + ": " + ex2.Message); }
                Check("13 动画中解散不崩溃", crashOk, "");

                // 14) 收起/展开动画结束后高度正确、继续轮询不抛异常
                bool animRunOk = true;
                FenceWindow wa2 = mgr.Windows[0];
                bool beforeCollapsed = wa2.Data.Collapsed;
                try
                {
                    wa2.ToggleCollapseAnimated();
                    for (int k = 0; k < 30; k++) { Application.DoEvents(); System.Threading.Thread.Sleep(12); }
                }
                catch (Exception ex3) { animRunOk = false; Console.WriteLine("collapse-anim ex: " + ex3.GetType().Name + ": " + ex3.Message); }
                Check("14 收起/展开动画", animRunOk && wa2.Data.Collapsed != beforeCollapsed, "collapsed=" + wa2.Data.Collapsed);

                try { if (File.Exists(deskMoved)) File.Delete(deskMoved); } catch { }
            }
            catch (Exception ex)
            {
                Console.WriteLine("EXCEPTION " + ex.GetType().Name + ": " + ex.Message + "\n" + ex.StackTrace);
                _fail++;
            }
            finally
            {
                try { if (File.Exists(deskFile)) File.Delete(deskFile); } catch { }
                try { if (File.Exists(otherFile)) File.Delete(otherFile); } catch { }
                try { if (File.Exists(otherFile2)) File.Delete(otherFile2); } catch { }
                try { if (File.Exists(desktopLnk)) File.Delete(desktopLnk); } catch { }
                try { if (Directory.Exists(deskFolder)) Directory.Delete(deskFolder, true); } catch { }
                try { if (Directory.Exists(otherDir)) Directory.Delete(otherDir, true); } catch { }
                try { if (Directory.Exists(Path.Combine(LayoutStore.DataDir, "shortcuts"))) Directory.Delete(Path.Combine(LayoutStore.DataDir, "shortcuts"), true); } catch { }
                try { if (Directory.Exists(Path.Combine(LayoutStore.DataDir, "storage"))) Directory.Delete(Path.Combine(LayoutStore.DataDir, "storage"), true); } catch { }
            }
            Console.WriteLine(_fail == 0 ? "ALL PASS" : "FAILED " + _fail);
            return _fail == 0 ? 0 : 1;
        }
    }
}
