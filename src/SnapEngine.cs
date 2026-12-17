using System;
using System.Collections.Generic;
using System.Drawing;

namespace LiteDesk
{
    /// <summary>对齐吸附：阈值 7 DIP；命中时把移动/缩放后的矩形吸附过去并输出参考线坐标。</summary>
    public static class SnapEngine
    {
        public const float ThresholdDip = 7f;

        public static void SnapMove(ref Rectangle r, List<Rectangle> others, float scale, List<int> guideX, List<int> guideY)
        {
            int thr = (int)Math.Round(ThresholdDip * scale);
            if (others.Count == 0) return;

            // X 轴：左/中/右 对齐
            int[] mvX = new int[] { r.Left, r.Left + r.Width / 2, r.Right };
            int best = thr + 1, shift = 0, guide = 0;
            for (int k = 0; k < others.Count; k++)
            {
                Rectangle o = others[k];
                int[] cd = new int[] { o.Left, o.Left + o.Width / 2, o.Right };
                for (int i = 0; i < 3; i++)
                {
                    for (int j = 0; j < 3; j++)
                    {
                        int d = cd[j] - mvX[i];
                        int ad = Math.Abs(d);
                        if (ad <= thr && ad < best) { best = ad; shift = d; guide = cd[j]; }
                    }
                }
            }
            if (best <= thr)
            {
                r.X += shift;
                if (!guideX.Contains(guide)) guideX.Add(guide);
            }

            // Y 轴：上/中/下 对齐
            int[] mvY = new int[] { r.Top, r.Top + r.Height / 2, r.Bottom };
            best = thr + 1; shift = 0; guide = 0;
            for (int k = 0; k < others.Count; k++)
            {
                Rectangle o = others[k];
                int[] cd = new int[] { o.Top, o.Top + o.Height / 2, o.Bottom };
                for (int i = 0; i < 3; i++)
                {
                    for (int j = 0; j < 3; j++)
                    {
                        int d = cd[j] - mvY[i];
                        int ad = Math.Abs(d);
                        if (ad <= thr && ad < best) { best = ad; shift = d; guide = cd[j]; }
                    }
                }
            }
            if (best <= thr)
            {
                r.Y += shift;
                if (!guideY.Contains(guide)) guideY.Add(guide);
            }
        }

        public static void SnapResize(string dir, ref Rectangle r, List<Rectangle> others, float scale, List<int> guideX, List<int> guideY)
        {
            int thr = (int)Math.Round(ThresholdDip * scale);
            if (others.Count == 0) return;
            int minW = Ui.MinW, minH = Ui.MinH;

            if (dir.IndexOf('e') >= 0 || dir.IndexOf('w') >= 0)
            {
                bool east = dir.IndexOf('e') >= 0;
                int edge = east ? r.Right : r.Left;
                int best = thr + 1, guide = 0;
                for (int k = 0; k < others.Count; k++)
                {
                    Rectangle o = others[k];
                    int[] cd = new int[] { o.Left, o.Left + o.Width / 2, o.Right };
                    for (int j = 0; j < 3; j++)
                    {
                        int d = Math.Abs(cd[j] - edge);
                        if (d <= thr && d < best) { best = d; guide = cd[j]; }
                    }
                }
                if (best <= thr)
                {
                    if (east)
                    {
                        if (guide - r.Left >= minW) { r.Width = guide - r.Left; if (!guideX.Contains(guide)) guideX.Add(guide); }
                    }
                    else
                    {
                        if (r.Right - guide >= minW) { int right = r.Right; r.X = guide; r.Width = right - guide; if (!guideX.Contains(guide)) guideX.Add(guide); }
                    }
                }
            }

            if (dir.IndexOf('s') >= 0 || dir.IndexOf('n') >= 0)
            {
                bool south = dir.IndexOf('s') >= 0;
                int edge = south ? r.Bottom : r.Top;
                int best = thr + 1, guide = 0;
                for (int k = 0; k < others.Count; k++)
                {
                    Rectangle o = others[k];
                    int[] cd = new int[] { o.Top, o.Top + o.Height / 2, o.Bottom };
                    for (int j = 0; j < 3; j++)
                    {
                        int d = Math.Abs(cd[j] - edge);
                        if (d <= thr && d < best) { best = d; guide = cd[j]; }
                    }
                }
                if (best <= thr)
                {
                    if (south)
                    {
                        if (guide - r.Top >= minH) { r.Height = guide - r.Top; if (!guideY.Contains(guide)) guideY.Add(guide); }
                    }
                    else
                    {
                        if (r.Bottom - guide >= minH) { int bottom = r.Bottom; r.Y = guide; r.Height = bottom - guide; if (!guideY.Contains(guide)) guideY.Add(guide); }
                    }
                }
            }
        }
    }
}
