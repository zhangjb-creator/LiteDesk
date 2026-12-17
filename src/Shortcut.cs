using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace LiteDesk
{
    /// <summary>创建 / 解析 Windows .lnk 快捷方式（IShellLinkW + IPersistFile COM，无第三方依赖）。
    /// 支持普通文件/文件夹目标，也支持虚拟 shell 项（此电脑、回收站、控制面板等，::{GUID} 或 Shell IDList Array/CIDA）。</summary>
    public static class Shortcut
    {
        [ComImport]
        [Guid("00021401-0000-0000-C000-000000000046")]
        private class ShellLinkCom { }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("000214F9-0000-0000-C000-000000000046")]
        private interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cchMaxPath, IntPtr pfd, uint fFlags);
            void GetIDList(out IntPtr ppidl);
            void SetIDList(IntPtr pidl);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cchMaxName);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cchMaxPath);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cchMaxPath);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
            void GetHotkey(out short pwHotkey);
            void SetHotkey(short wHotkey);
            void GetShowCmd(out int piShowCmd);
            void SetShowCmd(int iShowCmd);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cchIconPath, out int piIcon);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
            void Resolve(IntPtr hwnd, uint fFlags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHParseDisplayName(string pszName, IntPtr pbc, out IntPtr ppidl, uint sfgaoIn, out uint psfgaoOut);
        [DllImport("shell32.dll")]
        private static extern IntPtr ILCombine(IntPtr pidl1, IntPtr pidl2);
        [DllImport("shell32.dll")]
        private static extern void ILFree(IntPtr pidl);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHGetNameFromIDList(IntPtr pidl, int sigdnName, out IntPtr ppszName);

        /// <summary>创建指向 targetPath 的 .lnk；成功返回 true。</summary>
        public static bool Create(string shortcutPath, string targetPath, string description)
        {
            try
            {
                if (string.IsNullOrEmpty(shortcutPath) || string.IsNullOrEmpty(targetPath)) return false;
                string dir = Path.GetDirectoryName(shortcutPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                IShellLinkW link = (IShellLinkW)new ShellLinkCom();
                link.SetPath(targetPath);
                if (!string.IsNullOrEmpty(description)) link.SetDescription(description);
                IPersistFile file = (IPersistFile)link;
                file.Save(shortcutPath, false);
                return File.Exists(shortcutPath);
            }
            catch { return false; }
        }

        /// <summary>解析 .lnk 的目标路径；目标不是文件路径（虚拟 shell 项）时返回 "shell:xxx" 标记；解析不到返回 ""。</summary>
        public static string Resolve(string shortcutPath)
        {
            try
            {
                if (string.IsNullOrEmpty(shortcutPath) || !File.Exists(shortcutPath)) return "";
                IShellLinkW link = (IShellLinkW)new ShellLinkCom();
                ((IPersistFile)link).Load(shortcutPath, 0);
                StringBuilder sb = new StringBuilder(1024);
                link.GetPath(sb, sb.Capacity, IntPtr.Zero, 0);
                string p = sb.ToString();
                if (!string.IsNullOrEmpty(p)) return p;
                StringBuilder dsb = new StringBuilder(1024);
                link.GetDescription(dsb, dsb.Capacity);
                string d = dsb.ToString();
                if (!string.IsNullOrEmpty(d) && d.StartsWith("shell:", StringComparison.OrdinalIgnoreCase)) return d;
                return "";
            }
            catch { return ""; }
        }

        /// <summary>为虚拟 shell 项（如 ::{20D04FE0-...} 此电脑）在 poolDir 创建 .lnk，文件名取 shell 显示名。失败返回 ""。</summary>
        public static string CreateShellShortcut(string poolDir, string shellPath, string fallbackStem, out string displayName)
        {
            displayName = "";
            if (string.IsNullOrEmpty(shellPath) || string.IsNullOrEmpty(poolDir)) return "";
            try
            {
                Directory.CreateDirectory(poolDir);
                IntPtr pidl;
                uint attrs;
                if (SHParseDisplayName(shellPath, IntPtr.Zero, out pidl, 0, out attrs) != 0 || pidl == IntPtr.Zero) return "";
                try
                {
                    displayName = DisplayNameOf(pidl);
                    string stem = SafeFileName(displayName);
                    if (string.IsNullOrEmpty(stem)) stem = SafeFileName(fallbackStem);
                    if (string.IsNullOrEmpty(stem)) stem = "快捷方式";
                    string lnk = UniquePath(poolDir, stem + ".lnk");
                    if (!CreateFromPidl(lnk, pidl, "shell:" + shellPath)) return "";
                    return lnk;
                }
                finally { Marshal.FreeCoTaskMem(pidl); }
            }
            catch { return ""; }
        }

        /// <summary>解析 CFSTR_SHELLIDLIST（CIDA）字节流，在 poolDir 为每个项目创建 .lnk（虚拟 shell 项也能建）。
        /// 返回创建的 .lnk 路径列表；names 返回显示名。</summary>
        public static List<string> CreateFromCida(string poolDir, byte[] cida, out List<string> names)
        {
            List<string> res = new List<string>();
            names = new List<string>();
            if (cida == null || cida.Length < 8 || string.IsNullOrEmpty(poolDir)) return res;
            try
            {
                int cidl = BitConverter.ToInt32(cida, 0);
                if (cidl <= 0 || cida.Length < 4 + (cidl + 1) * 4) return res;
                Directory.CreateDirectory(poolDir);
                int parentOff = BitConverter.ToInt32(cida, 4);
                if (parentOff < 0 || parentOff >= cida.Length) return res;
                IntPtr buf = Marshal.AllocHGlobal(cida.Length);
                try
                {
                    Marshal.Copy(cida, 0, buf, cida.Length);
                    long baseAddr = buf.ToInt64();
                    IntPtr parent = new IntPtr(baseAddr + parentOff);
                    for (int i = 1; i <= cidl; i++)
                    {
                        int off = BitConverter.ToInt32(cida, 4 + i * 4);
                        if (off < 0 || off >= cida.Length) continue;
                        IntPtr item = new IntPtr(baseAddr + off);
                        IntPtr abs = ILCombine(parent, item);
                        if (abs == IntPtr.Zero) continue;
                        try
                        {
                            string name = DisplayNameOf(abs);
                            string stem = SafeFileName(name);
                            if (string.IsNullOrEmpty(stem)) stem = "快捷方式";
                            string lnk = UniquePath(poolDir, stem + ".lnk");
                            string desc = "shell:" + (string.IsNullOrEmpty(name) ? stem : name);
                            if (CreateFromPidl(lnk, abs, desc)) { res.Add(lnk); names.Add(name); }
                        }
                        finally { ILFree(abs); }
                    }
                }
                finally { Marshal.FreeHGlobal(buf); }
            }
            catch { }
            return res;
        }

        private static bool CreateFromPidl(string lnkPath, IntPtr absPidl, string description)
        {
            try
            {
                string dir = Path.GetDirectoryName(lnkPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                IShellLinkW link = (IShellLinkW)new ShellLinkCom();
                link.SetIDList(absPidl);
                if (!string.IsNullOrEmpty(description)) link.SetDescription(description);
                ((IPersistFile)link).Save(lnkPath, false);
                return File.Exists(lnkPath);
            }
            catch { return false; }
        }

        private static string DisplayNameOf(IntPtr absPidl)
        {
            try
            {
                IntPtr p;
                if (SHGetNameFromIDList(absPidl, 0, out p) == 0 && p != IntPtr.Zero)
                {
                    string s = Marshal.PtrToStringUni(p);
                    Marshal.FreeCoTaskMem(p);
                    return s ?? "";
                }
            }
            catch { }
            return "";
        }

        private static string SafeFileName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            char[] bad = Path.GetInvalidFileNameChars();
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < name.Length; i++)
            {
                char ch = name[i];
                if (Array.IndexOf(bad, ch) < 0) sb.Append(ch);
            }
            string s = sb.ToString().Trim().TrimEnd('.');
            if (s.Length == 0 || s == "." || s == "..") return "";
            if (s.Length > 80) s = s.Substring(0, 80).Trim();
            return s;
        }

        private static string UniquePath(string dir, string name)
        {
            string dst = Path.Combine(dir, name);
            if (!File.Exists(dst) && !Directory.Exists(dst)) return dst;
            string stem = Path.GetFileNameWithoutExtension(name);
            string ext = Path.GetExtension(name);
            if (string.IsNullOrEmpty(stem)) stem = name;
            int k = 2;
            while (File.Exists(Path.Combine(dir, stem + " (" + k + ")" + ext)) || Directory.Exists(Path.Combine(dir, stem + " (" + k + ")" + ext))) k++;
            return Path.Combine(dir, stem + " (" + k + ")" + ext);
        }
    }
}
