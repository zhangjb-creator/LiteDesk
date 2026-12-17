using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace LiteDesk
{
    /// <summary>格子总管：持久化、窗口生命周期、菜单动作、参考线窗口。</summary>
    public class FenceManager
    {
        public LayoutData Layout;
        public readonly List<FenceWindow> Windows = new List<FenceWindow>();
        private readonly GuideOverlay _overlay = new GuideOverlay();
        private readonly Timer _deskTimer = new Timer();

        /// <summary>托盘菜单回调（由 TrayAppContext 注入）：参数为屏幕坐标。</summary>
        public Action<Point> TrayMenuCallback;
        /// <summary>气泡通知回调（由 TrayAppContext 注入）：title, text。</summary>
        public Action<string, string> NotifyCallback;
        public Action ThemeChanged;

        public string ThemeId { get { return Layout.Theme; } }

        public FenceManager()
        {
            Layout = LayoutStore.Load();
            if (Layout == null || Layout.Boxes.Count == 0)
            {
                Layout = DefaultLayout();
                LayoutStore.Save(Layout);
            }
            MigrateToShortcuts();
            ClampToScreen();
            Backdrop.Init();
            CreateWindows();
            _deskTimer.Interval = 400;
            _deskTimer.Tick += delegate { KeepOnDesktop(); };
            _deskTimer.Start();
        }

        // ---------------------------------------------------------------- 桌面层级

        /// <summary>把单个格子放到「桌面窗口正上方、普通窗口之下」。显示桌面(Win+D)时桌面被提到最前，会自然带出格子。</summary>
        public void PinToDesktop(FenceWindow w)
        {
            if (w == null || !w.IsHandleCreated) return;
            IntPtr host = Native.FindDesktopHost();
            if (host == IntPtr.Zero) return;
            IntPtr after = Native.GetWindow(host, Native.GW_HWNDPREV);
            if (after == w.Handle) return;
            Native.SetWindowPos(w.Handle, after, 0, 0, 0, 0,
                Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER);
        }

        private bool IsFenceWindow(IntPtr h)
        {
            for (int i = 0; i < Windows.Count; i++)
                if (Windows[i].IsHandleCreated && Windows[i].Handle == h) return true;
            return false;
        }

        private void KeepOnDesktop()
        {
            IntPtr host = Native.FindDesktopHost();
            if (host == IntPtr.Zero) return;
            for (int i = 0; i < Windows.Count; i++)
            {
                FenceWindow w = Windows[i];
                if (w.IsDisposed || w.Disposing || !w.Visible || !w.IsHandleCreated) continue;
                // 若该格子已在「紧贴桌面之上」的格子串里，就不用动
                IntPtr x = Native.GetWindow(host, Native.GW_HWNDPREV);
                bool ok = false;
                int guard = 0;
                while (x != IntPtr.Zero && guard++ < 256)
                {
                    if (x == w.Handle) { ok = true; break; }
                    if (!IsFenceWindow(x)) break;
                    x = Native.GetWindow(x, Native.GW_HWNDPREV);
                }
                if (ok) continue;
                PinToDesktop(w);
            }
        }

        // ---------------------------------------------------------------- 初始化

        private static LayoutData DefaultLayout()
        {
            // 首次运行（没有 layout.json）：只在桌面上放一个空白的格子，其余由用户自己新建/整理。
            LayoutData d = new LayoutData();
            d.Version = 2;
            d.Theme = Themes.SystemDefaultThemeId();

            BoxData a = new BoxData();
            a.Id = "b-01";
            a.Title = "新建格子";
            a.X = 80; a.Y = 60; a.W = 420; a.H = 300;
            a.Icons = new List<string>();

            d.Boxes.Add(a);
            return d;
        }

        private void ClampToScreen()
        {
            Rectangle vs = SystemInformation.VirtualScreen;
            for (int i = 0; i < Layout.Boxes.Count; i++)
            {
                BoxData b = Layout.Boxes[i];
                int px = Ui.Px(b.X), py = Ui.Px(b.Y), pw = Ui.Px(b.W), ph = b.Collapsed ? Ui.CollapsedH : Ui.Px(b.H);
                Rectangle r = new Rectangle(px, py, pw, ph);
                bool visible = r.Right > vs.Left + Ui.Px(60f) && r.Left < vs.Right - Ui.Px(60f)
                            && r.Bottom > vs.Top && r.Top < vs.Bottom;
                if (!visible)
                {
                    b.X = 80 + i * 36;
                    b.Y = 60 + i * 36;
                }
            }
        }

        private void CreateWindows()
        {
            for (int i = 0; i < Layout.Boxes.Count; i++) CreateWindow(Layout.Boxes[i]);
        }

        private FenceWindow CreateWindow(BoxData b)
        {
            FenceWindow w = new FenceWindow(b, this);
            Windows.Add(w);
            w.ShowFence();
            return w;
        }

        // ---------------------------------------------------------------- 供格子窗口调用

        public List<Rectangle> OtherRects(FenceWindow self)
        {
            List<Rectangle> list = new List<Rectangle>();
            for (int i = 0; i < Windows.Count; i++)
            {
                FenceWindow w = Windows[i];
                if (w == self) continue;
                Rectangle r = new Rectangle(Ui.Px(w.Data.X), Ui.Px(w.Data.Y), w.Wpx, w.VisH);
                list.Add(r);
            }
            return list;
        }

        public void ShowGuides(List<int> xs, List<int> ys, int cursorX, int cursorY, string hint, float scale)
        {
            _overlay.Show(xs, ys, cursorX, cursorY, hint, scale);
        }

        public void HideGuides() { _overlay.HideAll(); }

        public void Persist() { LayoutStore.Save(Layout); }

        public void ShowTrayMenuFrom(Point screenPoint)
        {
            if (TrayMenuCallback != null) TrayMenuCallback(screenPoint);
        }

        public void Notify(string title, string text)
        {
            if (NotifyCallback != null) NotifyCallback(title, text);
        }

        // ---------------------------------------------------------------- 菜单动作

        public void ToggleCollapse(FenceWindow w)
        {
            w.ToggleCollapseAnimated();
            Persist();
        }

        public void Rename(FenceWindow w)
        {
            string name = InputDialog.Show("重命名格子", w.Data.Title);
            if (name == null) return;
            if (name.Length == 0) return;
            w.Data.Title = name;
            w.Text = name;
            w.ApplyBounds();
            Persist();
        }

        public void NewBox(Point? screenPt)
        {
            BoxData b = new BoxData();
            b.Id = "b-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            b.Title = "新建格子";
            b.W = 420;
            b.H = 320;
            b.Icons = new List<string>();
            if (screenPt.HasValue)
            {
                b.X = (int)Math.Round((screenPt.Value.X - Ui.Px(80f)) / Ui.Scale);
                b.Y = (int)Math.Round((screenPt.Value.Y - Ui.Px(20f)) / Ui.Scale);
            }
            else
            {
                b.X = 100 + (Layout.Boxes.Count % 5) * 32;
                b.Y = 80 + (Layout.Boxes.Count % 5) * 32;
            }
            // 防止新格子跑到屏幕外
            Rectangle vs = SystemInformation.VirtualScreen;
            int maxX = (int)Math.Round((vs.Right - vs.Left) / Ui.Scale) - b.W - 8;
            int maxY = (int)Math.Round((vs.Bottom - vs.Top) / Ui.Scale) - b.H - 8;
            if (b.X < 8) b.X = 8;
            if (b.Y < 8) b.Y = 8;
            if (b.X > maxX) b.X = Math.Max(8, maxX);
            if (b.Y > maxY) b.Y = Math.Max(8, maxY);

            Layout.Boxes.Add(b);
            CreateWindow(b);
            Persist();
        }

        public void Dissolve(FenceWindow w)
        {
            if (w == null || w.IsDisposed) return;
            if (w.Data.Icons != null)
            {
                for (int i = 0; i < w.Data.Icons.Count; i++) ReturnToOrigin(w.Data.Icons[i]);
            }
            Windows.Remove(w);
            Layout.Boxes.Remove(w.Data);
            try { w.Hide(); } catch { }
            try { w.Dispose(); } catch { }
            Persist();
        }

        public void SetTheme(string id)
        {
            Layout.Theme = id;
            for (int i = 0; i < Windows.Count; i++) Windows[i].ApplyBounds();
            Persist();
            if (ThemeChanged != null) ThemeChanged();
        }

        public void SetRadius(FenceWindow w, string radius)
        {
            w.Data.Radius = radius == "square" ? "square" : "round";
            w.ApplyBounds();
            Persist();
        }

        public void SetBorder(FenceWindow w, string hex)
        {
            w.Data.Border = hex ?? "";
            w.ApplyBounds();
            Persist();
        }

        public void SetSpacing(FenceWindow w, string spacing)
        {
            w.Data.Spacing = (spacing == "normal" || spacing == "loose") ? spacing : "tight";
            w.ApplyBounds();
            Persist();
        }

        // ---------------------------------------------------------------- 快捷方式收纳
        // 框里的每个图标永远都是 shortcuts\ 下的 .lnk 快捷方式（统一格式，不管来源/格式）：
        //   · 从桌面拖进来的真实文件/文件夹/.url/.exe/.bat/.cmd… → 实体移到 storage\ 保存，shortcuts\ 里生成指向它的 .lnk；
        //     移动失败（被占用/没权限，比如公用桌面的东西）→ 实体留在原位，.lnk 指向它；
        //   · 从外部位置（网盘同步目录、其他磁盘文件夹等）拖进来的 → 原文件原地不动，shortcuts\ 里生成指向它的 .lnk；
        //   · 桌面上原本的 .lnk 快捷方式 → 原样移进 shortcuts\ 并在 Pool 里记下原位置；
        //     移不动（公用桌面/锁住）→ 退化为复制一份 .lnk 进 shortcuts\（原桌面图标不动，移出只删副本）；
        //   · 虚拟 shell 项（此电脑、回收站、控制面板等）→ 用 Shell IDList（CIDA）或 ::{GUID} 生成 IDList 型 .lnk；
        // 移出 / 清空 / 解散：storage 里的实体放回桌面并删掉 .lnk；指向外部的只删 .lnk；桌面 .lnk 原样移回原目录。

        public string PoolDir { get { return Path.Combine(LayoutStore.DataDir, "shortcuts"); } }
        public string StorageDir { get { return Path.Combine(LayoutStore.DataDir, "storage"); } }

        public bool IsPoolPath(string p)
        {
            if (string.IsNullOrEmpty(p)) return false;
            string dir = PoolDir.TrimEnd('\\') + "\\";
            return p.StartsWith(dir, StringComparison.OrdinalIgnoreCase);
        }

        public bool IsStoragePath(string p)
        {
            if (string.IsNullOrEmpty(p)) return false;
            string dir = StorageDir.TrimEnd('\\') + "\\";
            return p.StartsWith(dir, StringComparison.OrdinalIgnoreCase);
        }

        private static string PoolKey(string p)
        {
            try { return Path.GetFullPath(p).TrimEnd('\\').ToLowerInvariant(); }
            catch { return (p ?? "").TrimEnd('\\').ToLowerInvariant(); }
        }

        private static bool Exists(string p)
        {
            return File.Exists(p) || Directory.Exists(p);
        }

        private static bool IsOnDesktop(string path)
        {
            try
            {
                string dir = Path.GetDirectoryName(path.TrimEnd('\\'));
                if (string.IsNullOrEmpty(dir)) return false;
                string d1 = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                string d2 = Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);
                string d3 = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                return string.Equals(dir, d1, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(dir, d2, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(dir, d3, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        /// <summary>图标条目的实际目标：.lnk 解析目标，其余就是自身。</summary>
        public string TargetOf(string iconPath)
        {
            if (string.IsNullOrEmpty(iconPath)) return "";
            if (iconPath.StartsWith("::", StringComparison.Ordinal)) return "shell:" + iconPath;
            if (iconPath.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                string t = Shortcut.Resolve(iconPath);
                if (!string.IsNullOrEmpty(t)) return t;
            }
            return iconPath;
        }

        private static string UniquePath(string dir, string name)
        {
            string dst = Path.Combine(dir, name);
            if (!Exists(dst)) return dst;
            string stem = Path.GetFileNameWithoutExtension(name);
            string ext = Path.GetExtension(name);
            if (string.IsNullOrEmpty(stem)) stem = name;
            int k = 2;
            while (Exists(Path.Combine(dir, stem + " (" + k + ")" + ext))) k++;
            return Path.Combine(dir, stem + " (" + k + ")" + ext);
        }

        /// <summary>把来源变为框内统一的 .lnk 快捷方式（见上方注释）。失败时返回原路径。</summary>
        private string MakeShortcut(string src, bool moveFromDesktop)
        {
            if (string.IsNullOrEmpty(src)) return src;
            try
            {
                if (IsPoolPath(src))
                {
                    if (src.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return src;
                    if (!Exists(src)) return src;
                    Directory.CreateDirectory(StorageDir);
                    string moved = UniquePath(StorageDir, Path.GetFileName(src.TrimEnd('\\')));
                    if (Directory.Exists(src)) Directory.Move(src, moved); else File.Move(src, moved);
                    string stem0 = Path.GetFileNameWithoutExtension(src.TrimEnd('\\'));
                    if (string.IsNullOrEmpty(stem0)) stem0 = Path.GetFileName(src.TrimEnd('\\'));
                    string lnk0 = UniquePath(PoolDir, stem0 + ".lnk");
                    if (Shortcut.Create(lnk0, moved, null)) return lnk0;
                    try { if (Directory.Exists(moved)) Directory.Move(moved, src); else File.Move(moved, src); } catch { }
                    return src;
                }
                Directory.CreateDirectory(PoolDir);

                // 虚拟 shell 项（桌面“此电脑/回收站/控制面板”等）：::{...}
                if (src.StartsWith("::", StringComparison.Ordinal))
                {
                    string dn;
                    string sl = Shortcut.CreateShellShortcut(PoolDir, src, "快捷方式", out dn);
                    return string.IsNullOrEmpty(sl) ? src : sl;
                }
                if (!Exists(src)) return src;

                bool isLnk = src.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase);
                string trimmed = src.TrimEnd('\\');
                string baseName = Path.GetFileName(trimmed);
                string stem = Path.GetFileNameWithoutExtension(trimmed);
                if (string.IsNullOrEmpty(stem)) stem = baseName;

                if (isLnk)
                {
                    if (moveFromDesktop && IsOnDesktop(src))
                    {
                        string dst = UniquePath(PoolDir, baseName);
                        try
                        {
                            File.Move(src, dst);
                            Layout.Pool[PoolKey(dst)] = src;
                            return dst;
                        }
                        catch { /* 公用桌面/无权限/被占用：退化为复制，原快捷方式留在桌面 */ }
                    }
                    string copied = UniquePath(PoolDir, baseName);
                    try
                    {
                        File.Copy(src, copied, true);
                        // 外部 .lnk（或公用桌面移不动被复制）：不登记 origin，移出时只删副本，原文件不动
                        return copied;
                    }
                    catch { }
                    // 连复制都不行：就建一个指向它（或它目标）的 .lnk
                    string tgt0 = Shortcut.Resolve(src);
                    string lnkFb = UniquePath(PoolDir, stem + ".lnk");
                    if (!string.IsNullOrEmpty(tgt0) && !tgt0.StartsWith("shell:", StringComparison.OrdinalIgnoreCase) && Shortcut.Create(lnkFb, tgt0, null))
                        return lnkFb;
                    lnkFb = UniquePath(PoolDir, stem + ".lnk");
                    if (Shortcut.Create(lnkFb, src, null)) return lnkFb;
                    return src;
                }

                // 普通文件 / 文件夹 / .url / .exe / .bat / .cmd ……
                string target = src;
                if (moveFromDesktop && IsOnDesktop(src))
                {
                    try
                    {
                        Directory.CreateDirectory(StorageDir);
                        string moved = UniquePath(StorageDir, baseName);
                        if (Directory.Exists(src)) Directory.Move(src, moved); else File.Move(src, moved);
                        target = moved;
                    }
                    catch { target = src; } // 占用/权限不足：实体留在原位，快捷方式指向它
                }
                string lnk = UniquePath(PoolDir, stem + ".lnk");
                if (!Shortcut.Create(lnk, target, null)) return src;
                return lnk;
            }
            catch { return src; }
        }

        private static string MoveOutTo(string src, string dstDir)
        {
            try
            {
                string name = Path.GetFileName(src.TrimEnd('\\'));
                string dst = Path.Combine(dstDir, name);
                if (Exists(dst))
                {
                    string stem = Path.GetFileNameWithoutExtension(name);
                    string ext = Path.GetExtension(name);
                    int k = 2;
                    while (Exists(Path.Combine(dstDir, stem + " (" + k + ")" + ext))) k++;
                    dst = Path.Combine(dstDir, stem + " (" + k + ")" + ext);
                }
                if (Directory.Exists(src)) Directory.Move(src, dst);
                else File.Move(src, dst);
                return dst;
            }
            catch { return null; }
        }

        /// <summary>移出单个图标：storage 实体放回桌面并删快捷方式；外部目标的只删快捷方式；桌面 .lnk 放回原目录。</summary>
        private string ReturnToOrigin(string iconPath)
        {
            if (string.IsNullOrEmpty(iconPath)) return iconPath;
            if (!IsPoolPath(iconPath)) return iconPath;
            string key = PoolKey(iconPath);
            string origin = null;
            bool hasOrigin = Layout.Pool != null && Layout.Pool.TryGetValue(key, out origin);
            string desk = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);

            if (hasOrigin && Exists(iconPath))
            {
                string originDir = null;
                try { originDir = Path.GetDirectoryName(origin.TrimEnd('\\')); } catch { }
                string dstDir = (!string.IsNullOrEmpty(originDir) && Directory.Exists(originDir)) ? originDir : desk;
                string moved = MoveOutTo(iconPath, dstDir);
                if (moved == null && !string.Equals(dstDir, desk, StringComparison.OrdinalIgnoreCase))
                    moved = MoveOutTo(iconPath, desk);
                if (moved != null)
                {
                    Layout.Pool.Remove(key);
                    return moved;
                }
                return iconPath;
            }

            if (iconPath.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                string target = Shortcut.Resolve(iconPath);
                if (!string.IsNullOrEmpty(target) && IsStoragePath(target) && Exists(target))
                {
                    string moved = MoveOutTo(target, desk);
                    if (moved == null) return iconPath;
                }
                try { File.Delete(iconPath); } catch { }
            }
            return iconPath;
        }

        /// <summary>启动时规整为统一快捷方式模型：shortcuts 里旧实体搬进 storage + 建 .lnk；外部引用路径也建 .lnk；已有 .lnk 保留。</summary>
        private void MigrateToShortcuts()
        {
            bool changed = false;
            if (Layout.Pool == null) Layout.Pool = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try { Directory.CreateDirectory(PoolDir); Directory.CreateDirectory(StorageDir); } catch { }
            string[] entries;
            try { entries = Directory.GetFileSystemEntries(PoolDir); } catch { entries = new string[0]; }
            string[] lnkBefore;
            try { lnkBefore = Directory.GetFiles(PoolDir, "*.lnk"); } catch { lnkBefore = new string[0]; }
            Dictionary<string, string> migrated = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < entries.Length; i++)
            {
                string entry = entries[i];
                string name = Path.GetFileName(entry);
                if (name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    string moved = UniquePath(StorageDir, name);
                    if (Directory.Exists(entry)) Directory.Move(entry, moved); else File.Move(entry, moved);
                    string stem = Path.GetFileNameWithoutExtension(name);
                    if (string.IsNullOrEmpty(stem)) stem = name;
                    string lnk = UniquePath(PoolDir, stem + ".lnk");
                    if (!Shortcut.Create(lnk, moved, null))
                    {
                        try { if (Directory.Exists(moved)) Directory.Move(moved, entry); else File.Move(moved, entry); } catch { }
                        continue;
                    }
                    Layout.Pool.Remove(PoolKey(entry));
                    migrated[entry] = lnk;
                    changed = true;
                }
                catch { }
            }
            // 旧收纳池里原本就有的 .lnk 都是当初从桌面收进来的快捷方式：登记原位置=桌面，这样「移出/清空」还能放回桌面。
            // （本轮刚从旧实体转出来的 .lnk 不登记：它们移出时应把 storage 里的实体放回桌面。）
            try
            {
                string deskNow = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                for (int i = 0; i < lnkBefore.Length; i++)
                {
                    string k = PoolKey(lnkBefore[i]);
                    if (!Layout.Pool.ContainsKey(k))
                    {
                        Layout.Pool[k] = Path.Combine(deskNow, Path.GetFileName(lnkBefore[i]));
                        changed = true;
                    }
                }
            }
            catch { }
            Dictionary<string, string> byTarget = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int bi = 0; bi < Layout.Boxes.Count; bi++)
            {
                List<string> icons = Layout.Boxes[bi].Icons;
                if (icons == null) continue;
                for (int j = 0; j < icons.Count; j++)
                {
                    string old = icons[j];
                    string lnk = null;
                    string mapped;
                    if (migrated.TryGetValue(old, out mapped) && Exists(mapped)) lnk = mapped;
                    else if (IsPoolPath(old) && old.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) lnk = old;
                    else
                    {
                        string target = TargetOf(old);
                        if (byTarget.TryGetValue(target, out lnk) && Exists(lnk)) { }
                        else
                        {
                            lnk = MakeShortcut(old, true);
                            if (!string.IsNullOrEmpty(lnk) && lnk.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                                byTarget[TargetOf(lnk)] = lnk;
                        }
                    }
                    if (!string.IsNullOrEmpty(lnk) && !string.Equals(lnk, old, StringComparison.OrdinalIgnoreCase))
                    {
                        icons[j] = lnk;
                        changed = true;
                    }
                    if (!string.IsNullOrEmpty(lnk) && lnk.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                    {
                        string tkey = TargetOf(lnk);
                        if (!byTarget.ContainsKey(tkey)) byTarget[tkey] = lnk;
                    }
                }
            }
            if (changed) LayoutStore.Save(Layout);
        }

        /// <summary>把拖进来的文件/文件夹加进格子（统一生成 .lnk 快捷方式）：去重、自动展开、存盘。返回新增图标的下标。</summary>
        public List<int> AddPaths(FenceWindow w, string[] paths)
        {
            List<int> added = new List<int>();
            if (w == null || paths == null || paths.Length == 0) return added;
            if (w.Data.Icons == null) w.Data.Icons = new List<string>();
            for (int i = 0; i < paths.Length; i++)
            {
                string raw = paths[i];
                if (string.IsNullOrEmpty(raw)) continue;
                string rawTarget = TargetOf(raw);
                bool dup = false;
                for (int j = 0; j < w.Data.Icons.Count; j++)
                {
                    if (string.Equals(TargetOf(w.Data.Icons[j]), rawTarget, StringComparison.OrdinalIgnoreCase)) { dup = true; break; }
                }
                if (dup) continue;
                string p = MakeShortcut(raw, true);
                for (int j = 0; j < w.Data.Icons.Count; j++)
                {
                    if (string.Equals(w.Data.Icons[j], p, StringComparison.OrdinalIgnoreCase)) { dup = true; break; }
                }
                if (dup) continue;
                w.Data.Icons.Add(p);
                added.Add(w.Data.Icons.Count - 1);
            }
            if (added.Count > 0)
            {
                if (w.Data.Collapsed) w.Data.Collapsed = false;
                w.ApplyBounds();
                Persist();
            }
            return added;
        }

        /// <summary>处理拖入的 CFSTR_SHELLIDLIST（Shell IDList Array，虚拟 shell 项：此电脑/回收站/控制面板…）：
        /// 每个项目都生成 shortcuts\ 下的 .lnk 加入格子（去重、自动展开、存盘）。返回新增图标的下标。</summary>
        public List<int> AddShellIdList(FenceWindow w, byte[] cida)
        {
            List<int> added = new List<int>();
            if (w == null || cida == null || cida.Length < 8) return added;
            if (w.Data.Icons == null) w.Data.Icons = new List<string>();
            List<string> names;
            List<string> lnks = Shortcut.CreateFromCida(PoolDir, cida, out names);
            for (int i = 0; i < lnks.Count; i++)
            {
                string lnk = lnks[i];
                if (string.IsNullOrEmpty(lnk)) continue;
                string tgt = TargetOf(lnk);
                bool dup = false;
                for (int j = 0; j < w.Data.Icons.Count; j++)
                {
                    if (string.Equals(TargetOf(w.Data.Icons[j]), tgt, StringComparison.OrdinalIgnoreCase)) { dup = true; break; }
                }
                if (dup) { try { File.Delete(lnk); } catch { } continue; }
                w.Data.Icons.Add(lnk);
                added.Add(w.Data.Icons.Count - 1);
            }
            if (added.Count > 0)
            {
                if (w.Data.Collapsed) w.Data.Collapsed = false;
                w.ApplyBounds();
                Persist();
            }
            return added;
        }

        /// <summary>清空格子：storage 的实体放回桌面并删快捷方式；外部目标只删快捷方式。</summary>
        public void ClearIcons(FenceWindow w)
        {
            if (w == null || w.Data.Icons == null || w.Data.Icons.Count == 0) return;
            for (int i = 0; i < w.Data.Icons.Count; i++) ReturnToOrigin(w.Data.Icons[i]);
            w.Data.Icons.Clear();
            w.ApplyBounds();
            Persist();
        }

        /// <summary>移除格内单个图标：收纳池里的条目放回原位置。</summary>
        public void RemoveIcon(FenceWindow w, int index)
        {
            if (w == null || w.Data.Icons == null || index < 0 || index >= w.Data.Icons.Count) return;
            ReturnToOrigin(w.Data.Icons[index]);
            w.Data.Icons.RemoveAt(index);
            w.ApplyBounds();
            Persist();
        }

        /// <summary>格子之间移动/排序图标（拖拽放下与自测共用）。</summary>
        public bool MoveIcon(FenceWindow from, int fromIndex, FenceWindow to, int insertIndex)
        {
            if (from == null || to == null || from.Data.Icons == null) return false;
            if (fromIndex < 0 || fromIndex >= from.Data.Icons.Count) return false;
            string path = from.Data.Icons[fromIndex];
            if (from == to)
            {
                int count = from.Data.Icons.Count;
                if (insertIndex < 0 || insertIndex > count) insertIndex = count;
                from.Data.Icons.RemoveAt(fromIndex);
                int target = insertIndex;
                if (target > fromIndex) target--;
                if (target < 0) target = 0;
                if (target > from.Data.Icons.Count) target = from.Data.Icons.Count;
                from.Data.Icons.Insert(target, path);
                from.ApplyBounds();
                Persist();
                return true;
            }
            from.Data.Icons.RemoveAt(fromIndex);
            if (to.Data.Icons == null) to.Data.Icons = new List<string>();
            bool dup = false;
            for (int j = 0; j < to.Data.Icons.Count; j++)
            {
                if (string.Equals(to.Data.Icons[j], path, StringComparison.OrdinalIgnoreCase)) { dup = true; break; }
            }
            int inserted = -1;
            if (!dup)
            {
                int idx = insertIndex;
                if (idx < 0 || idx > to.Data.Icons.Count) idx = to.Data.Icons.Count;
                to.Data.Icons.Insert(idx, path);
                inserted = idx;
            }
            if (to.Data.Collapsed) to.Data.Collapsed = false;
            from.ApplyBounds();
            Persist();
            if (inserted >= 0) to.PlayDropAnimation(new List<int> { inserted });
            else to.ApplyBounds();
            return true;
        }

        /// <summary>拖拽数据里的来源格子 id + 下标 + 路径，找到对应格子后移动图标。</summary>
        public bool MoveIconById(string fromBoxId, int fromIndex, string expectPath, FenceWindow to, int insertIndex)
        {
            FenceWindow from = null;
            for (int i = 0; i < Windows.Count; i++)
            {
                if (string.Equals(Windows[i].Data.Id, fromBoxId, StringComparison.OrdinalIgnoreCase)) { from = Windows[i]; break; }
            }
            if (from == null || from.Data.Icons == null) return false;
            if (fromIndex < 0 || fromIndex >= from.Data.Icons.Count ||
                !string.Equals(from.Data.Icons[fromIndex], expectPath, StringComparison.OrdinalIgnoreCase))
            {
                fromIndex = -1;
                for (int j = 0; j < from.Data.Icons.Count; j++)
                {
                    if (string.Equals(from.Data.Icons[j], expectPath, StringComparison.OrdinalIgnoreCase)) { fromIndex = j; break; }
                }
                if (fromIndex < 0) return false;
            }
            return MoveIcon(from, fromIndex, to, insertIndex);
        }

        /// <summary>从格子往外拖出结束后调用：iconPath 是格子条目（shortcuts 下的 .lnk），dragFile 是实际交给资源管理器拖走的文件。</summary>
        public void AfterIconDrag(string iconPath, string dragFile)
        {
            if (string.IsNullOrEmpty(iconPath)) iconPath = dragFile;
            if (string.IsNullOrEmpty(dragFile)) dragFile = iconPath;
            if (Exists(dragFile)) return;
            bool changed = false;
            if (IsPoolPath(iconPath))
            {
                if (!string.Equals(iconPath, dragFile, StringComparison.OrdinalIgnoreCase) && Exists(iconPath))
                {
                    try { File.Delete(iconPath); } catch { }
                    changed = true;
                }
                if (Layout.Pool != null && Layout.Pool.Remove(PoolKey(iconPath))) changed = true;
            }
            for (int i = 0; i < Windows.Count; i++)
            {
                FenceWindow w = Windows[i];
                if (w.Data.Icons == null) continue;
                int idx = -1;
                for (int j = 0; j < w.Data.Icons.Count; j++)
                {
                    if (string.Equals(w.Data.Icons[j], iconPath, StringComparison.OrdinalIgnoreCase)) { idx = j; break; }
                }
                if (idx >= 0)
                {
                    w.Data.Icons.RemoveAt(idx);
                    changed = true;
                    w.ApplyBounds();
                }
            }
            if (changed) Persist();
        }

        public void AfterIconDrag(string path)
        {
            AfterIconDrag(path, path);
        }

        public void SetRadiusAll(string radius)
        {
            for (int i = 0; i < Windows.Count; i++) Windows[i].Data.Radius = radius == "square" ? "square" : "round";
            for (int i = 0; i < Windows.Count; i++) Windows[i].ApplyBounds();
            Persist();
        }

        public void SetBorderAll(string hex)
        {
            for (int i = 0; i < Windows.Count; i++) Windows[i].Data.Border = hex ?? "";
            for (int i = 0; i < Windows.Count; i++) Windows[i].ApplyBounds();
            Persist();
        }

        /// <summary>一键桌面整理：把格子按两列网格排到屏幕左上角。</summary>
        public void ArrangeAll()
        {
            Rectangle vs = SystemInformation.VirtualScreen;
            float gap = 24f;
            float x0 = 40f, y0 = 40f;
            float colW = 420f + gap;
            float rowH = 320f + gap;
            int perRow = 2;
            int maxColsByScreen = Math.Max(1, (int)Math.Floor((vs.Width / Ui.Scale - x0 * 2f) / colW));
            if (perRow > maxColsByScreen) perRow = maxColsByScreen;
            for (int i = 0; i < Layout.Boxes.Count; i++)
            {
                BoxData b = Layout.Boxes[i];
                int col = i % perRow;
                int row = i / perRow;
                b.X = (int)Math.Round(x0 + col * colW + vs.Left / Ui.Scale);
                b.Y = (int)Math.Round(y0 + row * rowH + vs.Top / Ui.Scale);
                if (b.W > 420) b.W = 420;
                if (b.H > 320) b.H = 320;
            }
            for (int i = 0; i < Windows.Count; i++) Windows[i].ApplyBounds();
            Persist();
        }

        public bool HasBackup
        {
            get
            {
                try
                {
                    if (!Directory.Exists(LayoutStore.DataDir)) return false;
                    return Directory.GetFiles(LayoutStore.DataDir, "layout.backup.*.json").Length > 0;
                }
                catch { return false; }
            }
        }

        public void Backup()
        {
            try
            {
                string path = LayoutStore.Backup(Layout);
                Notify("布局已备份", Path.GetFileName(path));
            }
            catch (Exception ex)
            {
                Notify("备份失败", ex.Message);
            }
        }

        public void RestoreLatest()
        {
            if (!LayoutStore.RestoreLatest())
            {
                Notify("还原布局", "没有找到可用的备份");
                return;
            }
            ReloadFromDisk();
            Notify("还原布局", "已还原到最近一次备份");
        }

        public void ReloadFromDisk()
        {
            LayoutData d = LayoutStore.Load();
            if (d == null || d.Boxes.Count == 0) return;
            for (int i = 0; i < Windows.Count; i++)
            {
                try { Windows[i].Hide(); Windows[i].Dispose(); } catch { }
            }
            Windows.Clear();
            Layout = d;
            ClampToScreen();
            Backdrop.Init();
            CreateWindows();
            if (ThemeChanged != null) ThemeChanged();
        }

        // ---------------------------------------------------------------- 显示/隐藏

        public bool AllHidden
        {
            get
            {
                for (int i = 0; i < Windows.Count; i++)
                    if (Windows[i].Visible) return false;
                return true;
            }
        }

        public void ToggleAllHidden()
        {
            if (AllHidden) ShowAll();
            else HideAll();
        }

        public void HideAll()
        {
            HideGuides();
            for (int i = 0; i < Windows.Count; i++) Windows[i].Hide();
        }

        public void ShowAll()
        {
            for (int i = 0; i < Windows.Count; i++) Windows[i].ShowFence();
        }

        public void CloseAll()
        {
            try { _deskTimer.Stop(); _deskTimer.Dispose(); } catch { }
            HideGuides();
            for (int i = 0; i < Windows.Count; i++)
            {
                try { Windows[i].Hide(); Windows[i].Dispose(); } catch { }
            }
            Windows.Clear();
        }
    }
}
