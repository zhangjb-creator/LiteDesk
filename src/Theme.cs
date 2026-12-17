using System;
using System.Drawing;
using Microsoft.Win32;

namespace LiteDesk
{
    public class ThemeDef
    {
        public string Id;
        public string Name;
        public Color Bg;     // 格子底色（含透明度）
        public Color Bd;     // 默认边框色（含透明度）
        public Color Title;  // 标题文字色
        public Color Accent; // 强调色
        public float Blur;   // 磨砂壁纸取样模糊强度（px）；Backdrop 按最近档位取值
    }

    public class BorderColorDef
    {
        public string Name;
        public string Hex; // "" = 跟随主题
        public BorderColorDef(string name, string hex) { Name = name; Hex = hex; }
    }

    public static class Themes
    {
        public static readonly ThemeDef[] All = new ThemeDef[]
        {
            new ThemeDef { Id = "clear-dark", Name = "通透深色", Bg = Color.FromArgb(98, 14, 20, 34),  Bd = Color.FromArgb(80, 255, 255, 255),  Title = Color.White, Accent = Color.FromArgb(111, 178, 255), Blur = 16f },
            new ThemeDef { Id = "frost",       Name = "磨砂白",   Bg = Color.FromArgb(64, 250, 252, 255), Bd = Color.FromArgb(112, 255, 255, 255), Title = Color.White, Accent = Color.FromArgb(102, 217, 255), Blur = 16f },
            new ThemeDef { Id = "frost-black", Name = "磨砂黑",   Bg = Color.FromArgb(112, 6, 7, 11),   Bd = Color.FromArgb(62, 255, 255, 255),  Title = Color.White, Accent = Color.FromArgb(138, 180, 255), Blur = 22f },
            new ThemeDef { Id = "night",       Name = "夜间黑",   Bg = Color.FromArgb(128, 2, 4, 8),    Bd = Color.FromArgb(52, 255, 255, 255),  Title = Color.White, Accent = Color.FromArgb(154, 167, 189), Blur = 16f },
            new ThemeDef { Id = "amber",       Name = "琥珀描边", Bg = Color.FromArgb(100, 18, 14, 10), Bd = Color.FromArgb(170, 255, 178, 72), Title = Color.White, Accent = Color.FromArgb(255, 178, 72), Blur = 16f },
            // ---- 第 12 轮新增（更透明 / 更淡 / 撞色）；前 ClassicCount 套为经典主题，菜单里用分隔线隔开
            new ThemeDef { Id = "crystal",     Name = "清透镜",   Bg = Color.FromArgb(26, 255, 255, 255),  Bd = Color.FromArgb(158, 255, 255, 255), Title = Color.White, Accent = Color.FromArgb(154, 216, 255), Blur = 9f },
            new ThemeDef { Id = "ghost",       Name = "极简幽灵", Bg = Color.FromArgb(13, 255, 255, 255),  Bd = Color.FromArgb(51, 255, 255, 255),  Title = Color.White, Accent = Color.FromArgb(199, 210, 254), Blur = 6f },
            new ThemeDef { Id = "mist",        Name = "晨雾白",   Bg = Color.FromArgb(61, 238, 246, 255),  Bd = Color.FromArgb(204, 255, 255, 255), Title = Color.White, Accent = Color.White, Blur = 20f },
            new ThemeDef { Id = "sakura",      Name = "樱花透粉", Bg = Color.FromArgb(51, 255, 214, 230),  Bd = Color.FromArgb(225, 255, 159, 198), Title = Color.White, Accent = Color.FromArgb(255, 127, 182), Blur = 16f },
            new ThemeDef { Id = "mint-coral",  Name = "薄荷撞橘", Bg = Color.FromArgb(61, 10, 40, 36),     Bd = Color.FromArgb(225, 111, 240, 208), Title = Color.FromArgb(244, 255, 251), Accent = Color.FromArgb(255, 143, 107), Blur = 14f },
            new ThemeDef { Id = "violet-cyan", Name = "紫青霓虹", Bg = Color.FromArgb(66, 30, 18, 64),     Bd = Color.FromArgb(225, 179, 156, 255), Title = Color.FromArgb(245, 240, 255), Accent = Color.FromArgb(94, 230, 255), Blur = 16f },
            new ThemeDef { Id = "amber-glass", Name = "琥珀透光", Bg = Color.FromArgb(46, 48, 30, 10),     Bd = Color.FromArgb(200, 255, 182, 92),  Title = Color.FromArgb(255, 244, 226), Accent = Color.FromArgb(255, 182, 92), Blur = 14f },
            new ThemeDef { Id = "aurora-gold", Name = "极光青金", Bg = Color.FromArgb(61, 8, 38, 48),      Bd = Color.FromArgb(215, 91, 227, 220),  Title = Color.FromArgb(240, 255, 253), Accent = Color.FromArgb(255, 209, 102), Blur = 16f },
            new ThemeDef { Id = "ocean-dusk",  Name = "深海暮蓝", Bg = Color.FromArgb(66, 10, 26, 58),     Bd = Color.FromArgb(215, 127, 178, 255), Title = Color.FromArgb(234, 242, 255), Accent = Color.FromArgb(255, 184, 107), Blur = 16f }
        };

        /// <summary>All 中前 ClassicCount 套为原经典主题，其后为第 12 轮新增预设（菜单用分隔线区分）。</summary>
        public const int ClassicCount = 5;

        public static readonly BorderColorDef[] BorderPalette = new BorderColorDef[]
        {
            new BorderColorDef("跟随主题", ""),
            new BorderColorDef("冷白", "#E6EDF7"),
            new BorderColorDef("琥珀", "#FFB248"),
            new BorderColorDef("青蓝", "#5AD8FF"),
            new BorderColorDef("薄雾紫", "#B39DFF"),
            new BorderColorDef("樱花粉", "#FF9EC4"),
            new BorderColorDef("薄荷", "#5CE6B8"),
            new BorderColorDef("玫红", "#FF6B8A")
        };

        /// <summary>读 Windows「设置 → 个性化 → 颜色 → 应用模式」：true=浅色，false=深色；读不到默认浅色。</summary>
        public static bool SystemUsesLightApps()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", false))
                {
                    if (k != null)
                    {
                        object v = k.GetValue("AppsUseLightTheme");
                        if (v is int) return (int)v != 0;
                    }
                }
            }
            catch { }
            return true;
        }

        /// <summary>默认主题跟随系统浅色/深色：浅色 → 磨砂白，深色 → 磨砂黑。</summary>
        public static string SystemDefaultThemeId()
        {
            return SystemUsesLightApps() ? "frost" : "frost-black";
        }

        public static ThemeDef Get(string id)
        {
            for (int i = 0; i < All.Length; i++)
            {
                if (All[i].Id == id) return All[i];
            }
            return All[0];
        }

        public static string NameOf(string id) { return Get(id).Name; }

        public static string BorderNameOf(string hex)
        {
            if (string.IsNullOrEmpty(hex)) return "跟随主题";
            for (int i = 0; i < BorderPalette.Length; i++)
            {
                if (string.Equals(BorderPalette[i].Hex, hex, StringComparison.OrdinalIgnoreCase)) return BorderPalette[i].Name;
            }
            return hex;
        }

        /// <summary>把 #RRGGBB 解析成带透明度的颜色；不合法返回 fallback。</summary>
        public static Color ParseBorder(string hex, Color fallback)
        {
            if (string.IsNullOrEmpty(hex)) return fallback;
            try
            {
                string h = hex.Trim();
                if (h.StartsWith("#")) h = h.Substring(1);
                if (h.Length == 6)
                {
                    int r = Convert.ToInt32(h.Substring(0, 2), 16);
                    int g = Convert.ToInt32(h.Substring(2, 2), 16);
                    int b = Convert.ToInt32(h.Substring(4, 2), 16);
                    return Color.FromArgb(fallback.A < 150 ? 200 : fallback.A, r, g, b);
                }
            }
            catch { }
            return fallback;
        }
    }
}
