using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace LiteDesk
{
    /// <summary>用 shell32 SHGetFileInfo 取真实文件/文件夹图标，带缓存（拖进格子的文件用）。</summary>
    internal static class ShellIcons
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SHFILEINFO
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SHGetFileInfo(string pszPath, uint dwFileAttributes, out SHFILEINFO psfi, uint cbFileInfo, uint uFlags);

        private const uint SHGFI_ICON = 0x100;
        private const uint SHGFI_LARGEICON = 0x0;
        private const uint SHGFI_USEFILEATTRIBUTES = 0x10;
        private const uint FILE_ATTRIBUTE_DIRECTORY = 0x10;
        private const uint FILE_ATTRIBUTE_NORMAL = 0x80;
        private const int IconPx = 48;

        private static readonly Dictionary<string, Bitmap> Cache = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        private static readonly List<string> Order = new List<string>();

        /// <summary>返回 48×48 图标位图（内部缓存）；拿不到返回 null。</summary>
        public static Bitmap Get(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            string key = path;
            lock (Cache)
            {
                Bitmap cached;
                if (Cache.TryGetValue(key, out cached)) return cached;
            }
            Bitmap bmp = Load(path);
            if (bmp == null) return null;
            lock (Cache)
            {
                Cache[key] = bmp;
                Order.Add(key);
                while (Order.Count > 200)
                {
                    string old = Order[0];
                    Order.RemoveAt(0);
                    Bitmap ob;
                    if (Cache.TryGetValue(old, out ob)) { Cache.Remove(old); try { ob.Dispose(); } catch { } }
                }
            }
            return bmp;
        }

        private static Bitmap Load(string path)
        {
            try
            {
                SHFILEINFO sfi;
                uint flags = SHGFI_ICON | SHGFI_LARGEICON;
                uint attr = 0;
                bool exists = File.Exists(path) || Directory.Exists(path);
                if (!exists)
                {
                    flags |= SHGFI_USEFILEATTRIBUTES;
                    attr = FILE_ATTRIBUTE_NORMAL;
                }
                IntPtr r = SHGetFileInfo(path, attr, out sfi, (uint)Marshal.SizeOf(typeof(SHFILEINFO)), flags);
                if (r == IntPtr.Zero || sfi.hIcon == IntPtr.Zero) return null;
                try
                {
                    using (Icon ic = Icon.FromHandle(sfi.hIcon))
                    {
                        Bitmap b = new Bitmap(IconPx, IconPx, PixelFormat.Format32bppPArgb);
                        using (Graphics g = Graphics.FromImage(b))
                        {
                            g.SmoothingMode = SmoothingMode.AntiAlias;
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.Clear(Color.Transparent);
                            g.DrawIcon(ic, new Rectangle(0, 0, IconPx, IconPx));
                        }
                        return b;
                    }
                }
                finally { Native.DestroyIcon(sfi.hIcon); }
            }
            catch { return null; }
        }
    }
}
