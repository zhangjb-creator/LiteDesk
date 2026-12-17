using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace LiteDesk
{
    [DataContract]
    public class BoxData
    {
        [DataMember(Name = "id")] public string Id = "";
        [DataMember(Name = "title")] public string Title = "";
        [DataMember(Name = "x")] public int X;
        [DataMember(Name = "y")] public int Y;
        [DataMember(Name = "w")] public int W;
        [DataMember(Name = "h")] public int H;
        [DataMember(Name = "collapsed")] public bool Collapsed;
        [DataMember(Name = "radius")] public string Radius = "round";
        [DataMember(Name = "border")] public string Border = "";
        [DataMember(Name = "spacing")] public string Spacing = "tight";
        [DataMember(Name = "icons")] public List<string> Icons = new List<string>();
    }

    [DataContract]
    public class LayoutData
    {
        [DataMember(Name = "version")] public int Version = 2;
        [DataMember(Name = "theme")] public string Theme = "";
        [DataMember(Name = "boxes")] public List<BoxData> Boxes = new List<BoxData>();
        // 收纳池登记表：key = 池内文件完整路径（小写），value = 原位置完整路径（移出时放回原目录）
        [DataMember(Name = "pool")] public Dictionary<string, string> Pool = new Dictionary<string, string>();
    }

    /// <summary>layout.json 读写、备份、还原。位置：%APPDATA%\LiteDesk\（可用环境变量 LITEDESK_DATA_DIR 覆盖）。</summary>
    public static class LayoutStore
    {
        public static string DataDir
        {
            get
            {
                string env = Environment.GetEnvironmentVariable("LITEDESK_DATA_DIR");
                if (!string.IsNullOrEmpty(env)) return env;
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LiteDesk");
            }
        }

        public static string LayoutFile { get { return Path.Combine(DataDir, "layout.json"); } }

        public static LayoutData Load()
        {
            try
            {
                if (!File.Exists(LayoutFile)) return null;
                byte[] bytes = File.ReadAllBytes(LayoutFile);
                DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(LayoutData));
                using (MemoryStream ms = new MemoryStream(bytes))
                {
                    LayoutData d = Normalize((LayoutData)ser.ReadObject(ms));
                    if (d != null && d.Version < 2)
                    {
                        // v1 默认主题是深色(clear-dark)；升级时若还是默认值，改成跟随系统（浅色系统 = 磨砂白）
                        if (string.IsNullOrEmpty(d.Theme) || d.Theme == "clear-dark") d.Theme = Themes.SystemDefaultThemeId();
                        // v1 默认直角；升级到 v2 统一改为明显圆角（之后用户可在右键「边角」里改回直角）
                        for (int i = 0; i < d.Boxes.Count; i++) d.Boxes[i].Radius = "round";
                        d.Version = 2;
                        try { Save(d); } catch { }
                    }
                    return d;
                }
            }
            catch
            {
                return null;
            }
        }

        public static void Save(LayoutData data)
        {
            Directory.CreateDirectory(DataDir);
            DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(LayoutData));
            string tmp = LayoutFile + ".tmp";
            using (MemoryStream ms = new MemoryStream())
            {
                ser.WriteObject(ms, data);
                File.WriteAllBytes(tmp, ms.ToArray());
            }
            File.Copy(tmp, LayoutFile, true);
            try { File.Delete(tmp); } catch { }
        }

        public static string Backup(LayoutData data)
        {
            Save(data);
            string name = "layout.backup." + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json";
            string path = Path.Combine(DataDir, name);
            File.Copy(LayoutFile, path, true);
            return path;
        }

        /// <summary>把最近一份备份覆盖回 layout.json；没有备份返回 false。</summary>
        public static bool RestoreLatest()
        {
            try
            {
                if (!Directory.Exists(DataDir)) return false;
                string[] files = Directory.GetFiles(DataDir, "layout.backup.*.json");
                if (files.Length == 0) return false;
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                File.Copy(files[files.Length - 1], LayoutFile, true);
                return true;
            }
            catch { return false; }
        }

        /// <summary>旧文件/缺字段兜底（DataContract 反序列化不跑构造函数，字段可能为 null）。</summary>
        public static LayoutData Normalize(LayoutData d)
        {
            if (d == null) return null;
            if (d.Boxes == null) d.Boxes = new List<BoxData>();
            if (d.Pool == null) d.Pool = new Dictionary<string, string>();
            if (string.IsNullOrEmpty(d.Theme)) d.Theme = Themes.SystemDefaultThemeId();
            if (d.Version <= 0) d.Version = 1;
            for (int i = d.Boxes.Count - 1; i >= 0; i--)
            {
                BoxData b = d.Boxes[i];
                if (b == null) { d.Boxes.RemoveAt(i); continue; }
                if (string.IsNullOrEmpty(b.Id)) b.Id = "b-" + Guid.NewGuid().ToString("N").Substring(0, 8);
                if (b.Title == null) b.Title = "格子";
                if (b.Radius != "square") b.Radius = "round";
                if (b.Border == null) b.Border = "";
                if (b.Spacing != "normal" && b.Spacing != "loose") b.Spacing = "tight";
                if (b.Icons == null) b.Icons = new List<string>();
                if (b.W < Ui.MinW) b.W = Ui.MinW;
                if (b.H < Ui.MinH) b.H = Ui.MinH;
            }
            return d;
        }
    }
}
