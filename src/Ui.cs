using System;

namespace LiteDesk
{
    /// <summary>界面尺寸（逻辑像素 96dpi 基准，按系统 DPI 缩放）。</summary>
    public static class Ui
    {
        public static float Scale = 1f;

        public static int Px(float dip) { return (int)Math.Round(dip * Scale); }
        public static float Fx(float dip) { return dip * Scale; }

        public static int TitleH { get { return Px(44f); } }
        public static int CollapsedH { get { return Px(44f); } }
        public static int MinW { get { return Px(170f); } }
        public static int MinH { get { return Px(90f); } }

        public static void Init()
        {
            Scale = Native.SystemScale();
            if (Scale < 0.5f || Scale > 4f) Scale = 1f;
        }
    }
}
