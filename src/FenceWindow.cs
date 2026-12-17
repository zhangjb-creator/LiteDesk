using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LiteDesk
{
    /// <summary>单个桌面格子：分层透明窗口 + 自绘玻璃卡片 + 拖动/缩放/对齐/标题双击收起/右键菜单。</summary>
    public class FenceWindow : Form
    {
        public BoxData Data;
        private readonly FenceManager _mgr;

        private enum Mode { None, Move, Resize, IconPending, Scroll }
        public enum HitZone { None, Title, Chev, Content, Scrollbar, N, S, E, W, NE, NW, SE, SW }

        private Mode _mode = Mode.None;
        private string _resizeDir = "";
        private Rectangle _startRect;
        private Point _downScreen;
        private int _lastDownTick;
        private int _lastDownX, _lastDownY;
        private int _lastIconIdx = -1;
        private int _lastIconTick;
        private int _hoverIcon = -1;
        private bool _chevHover;
        private bool _trackingLeave;
        private readonly ToolTip _tip = new ToolTip();
        private int _tipIdx = -1;
        private int _iconPendingIdx = -1;
        private int _draggingIdx = -1;
        // 竖向滚动（图标超过格子高度时启用）
        private float _scroll;
        private float _scrollTarget;
        private float _scrollFrom;
        private int _scrollStartTick;
        private bool _scrollAnimating;
        private const int ScrollMs = 220;
        private bool _sbHover;
        private int _sbDragOffset;

        // 动画状态：拖入后的图标 pop 动画、收起/展开的高度动画
        private const int PopMs = 280;
        private readonly HashSet<int> _popIcons = new HashSet<int>();
        private int _popStartTick;
        private System.Windows.Forms.Timer _animTimer;
        private bool _collapseAnimating;
        private int _collapseFrom, _collapseTo, _collapseStart;
        private int _animVisH;
        // 拖拽悬停高亮与插入位置
        private bool _dropHover;
        private int _dropInsert = -1;

        private Font _fontTitle, _fontMeta, _fontHint, _fontCount;
        private float _fontScale;

        // 渲染缓冲：复用同一块位图，避免每次重绘都新分配大对象进 LOH
        private Bitmap _canvas;
        private static Bitmap _sheenStrip;
        private const int SheenStripH = 256;

        [DllImport("user32.dll")]
        private static extern IntPtr SetCursor(IntPtr hCursor);
        [DllImport("user32.dll")]
        private static extern IntPtr LoadCursor(IntPtr hInstance, IntPtr lpCursorName);

        public FenceWindow(BoxData data, FenceManager mgr)
        {
            Data = data;
            _mgr = mgr;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            TopMost = false;
            BackColor = Color.Black;
            TransparencyKey = Color.Empty;
            Text = data.Title;
            AllowDrop = true;
            DragEnter += OnDragEnter;
            DragOver += OnDragOver;
            DragLeave += OnDragLeave;
            DragDrop += OnDragDrop;
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                // WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE
                cp.ExStyle |= 0x00080000 | 0x00000080 | 0x08000000;
                return cp;
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) { }

        public int VisH { get { return _animVisH > 0 ? _animVisH : (Data.Collapsed ? Ui.CollapsedH : Ui.Px(Data.H)); } }
        public int Wpx { get { return Ui.Px(Data.W); } }

        private Rectangle ChevronRect
        {
            get
            {
                int s = Ui.Px(28f);
                return new Rectangle(Wpx - Ui.Px(12f) - s, (Ui.TitleH - s) / 2, s, s);
            }
        }

        private Rectangle PxRect
        {
            get { return new Rectangle(Ui.Px(Data.X), Ui.Px(Data.Y), Wpx, VisH); }
        }

        // ---------------------------------------------------------------- 生命周期

        public void ShowFence()
        {
            if (!IsHandleCreated) CreateHandle();
            if (!Visible) Show();
            ApplyBounds();
            // 贴在桌面窗口正上方、所有普通窗口之下；Win+D 显示桌面时也能看见
            _mgr.PinToDesktop(this);
        }

        /// <summary>按当前 Data 重新渲染并通过 UpdateLayeredWindow 贴到屏幕。</summary>
        public void ApplyBounds()
        {
            if (IsDisposed || Disposing) return;
            if (!IsHandleCreated) CreateHandle();
            Rectangle r = PxRect;
            int bw = Math.Max(1, r.Width), bh = Math.Max(1, r.Height);
            if (_canvas == null || _canvas.Width != bw || _canvas.Height != bh)
            {
                if (_canvas != null) _canvas.Dispose();
                _canvas = new Bitmap(bw, bh, PixelFormat.Format32bppPArgb);
            }
            RenderInto(_canvas, r.Width, r.Height);
            Native.Present(Handle, _canvas, r.X, r.Y, r.Width, r.Height);
        }

        // ---------------------------------------------------------------- 命中测试

        private HitZone HitZoneAt(int x, int y)
        {
            int w = Wpx, vh = VisH;
            int edge = Ui.Px(7f), corner = Ui.Px(15f);
            if (!Data.Collapsed)
            {
                bool l = x < corner, r = x > w - corner, t = y < corner, b = y > vh - corner;
                bool le = x < edge, re = x > w - edge, te = y < edge, be = y > vh - edge;
                if (t && l) return HitZone.NW;
                if (t && r) return HitZone.NE;
                if (b && l) return HitZone.SW;
                if (b && r) return HitZone.SE;
                if (le) return HitZone.W;
                if (re) return HitZone.E;
                if (te) return HitZone.N;
                if (be) return HitZone.S;
            }
            if (y >= 0 && y < Ui.TitleH)
            {
                Rectangle c = ChevronRect;
                if (c.Contains(x, y)) return HitZone.Chev;
                return HitZone.Title;
            }
            if (!Data.Collapsed && y >= Ui.TitleH && y < vh)
            {
                GridMetrics gm = GetGrid(w, vh, Ui.TitleH);
                if (ScrollbarZoneHit(x, y, gm)) return HitZone.Scrollbar;
                if (IconIndexAt(x, y) >= 0) return HitZone.Content;
            }
            return HitZone.None;
        }

        private static int LoWord(IntPtr l) { return (short)((long)l & 0xFFFF); }
        private static int HiWord(IntPtr l) { return (short)(((long)l >> 16) & 0xFFFF); }

        // ---------------------------------------------------------------- 消息处理

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_NCHITTEST)
            {
                int sx = LoWord(m.LParam), sy = HiWord(m.LParam);
                Point pt = PointToClient(new Point(sx, sy));
                HitZone z = HitZoneAt(pt.X, pt.Y);
                m.Result = (IntPtr)(z == HitZone.None ? Native.HTTRANSPARENT : Native.HTCLIENT);
                return;
            }
            if (m.Msg == 0x0020) // WM_SETCURSOR
            {
                int ht = (int)((long)m.LParam & 0xFFFF);
                if (ht == Native.HTCLIENT)
                {
                    Native.POINT p;
                    if (Native.GetCursorPos(out p))
                    {
                        Point pt = PointToClient(new Point(p.X, p.Y));
                        IntPtr id = CursorIdFor(HitZoneAt(pt.X, pt.Y));
                        SetCursor(LoadCursor(IntPtr.Zero, id));
                        m.Result = (IntPtr)1;
                        return;
                    }
                }
                base.WndProc(ref m);
                return;
            }
            if (m.Msg == Native.WM_MOUSEMOVE)
            {
                OnMouseMoveMessage(LoWord(m.LParam), HiWord(m.LParam));
                base.WndProc(ref m);
                return;
            }
            if (m.Msg == Native.WM_LBUTTONDOWN)
            {
                OnLButtonDown(LoWord(m.LParam), HiWord(m.LParam));
                base.WndProc(ref m);
                return;
            }
            if (m.Msg == Native.WM_LBUTTONUP)
            {
                EndGesture();
                base.WndProc(ref m);
                return;
            }
            if (m.Msg == Native.WM_LBUTTONDBLCLK)
            {
                // 真实鼠标双击时，第二次按下到达的是 WM_LBUTTONDBLCLK（不是 WM_LBUTTONDOWN）。
                // 必须交给 OnLButtonDown 的同一入口，否则图标双击打不开、标题双击不收起。
                OnLButtonDown(LoWord(m.LParam), HiWord(m.LParam));
                base.WndProc(ref m);
                return;
            }
            if (m.Msg == 0x020A) // WM_MOUSEWHEEL
            {
                int delta = (short)(((long)m.WParam >> 16) & 0xFFFF);
                if (OnMouseWheelMessage(delta))
                {
                    m.Result = IntPtr.Zero;
                    return;
                }
                base.WndProc(ref m);
                return;
            }
            if (m.Msg == Native.WM_RBUTTONUP)
            {
                if (_mode == Mode.None)
                {
                    ShowContextMenu(Cursor.Position);
                }
                base.WndProc(ref m);
                return;
            }
            if (m.Msg == Native.WM_MOUSELEAVE)
            {
                _trackingLeave = false;
                if (_chevHover) { _chevHover = false; ApplyBounds(); }
                if (_sbHover) { _sbHover = false; ApplyBounds(); }
                if (_hoverIcon != -1) { _hoverIcon = -1; ApplyBounds(); }
                if (_tipIdx != -1) { _tipIdx = -1; _tip.Hide(this); }
                base.WndProc(ref m);
                return;
            }
            if (m.Msg == Native.WM_CAPTURECHANGED)
            {
                if (_mode != Mode.None)
                {
                    _mode = Mode.None;
                    _resizeDir = "";
                    _iconPendingIdx = -1;
                    _mgr.HideGuides();
                }
                base.WndProc(ref m);
                return;
            }
            base.WndProc(ref m);
        }

        private static IntPtr CursorIdFor(HitZone z)
        {
            int id;
            switch (z)
            {
                case HitZone.Chev: id = 32649; break;                 // IDC_HAND
                case HitZone.Content: id = 32649; break;              // IDC_HAND
                case HitZone.Title: id = 32646; break;                // IDC_SIZEALL
                case HitZone.W: case HitZone.E: id = 32644; break;    // IDC_SIZEWE
                case HitZone.N: case HitZone.S: id = 32645; break;    // IDC_SIZENS
                case HitZone.NW: case HitZone.SE: id = 32642; break;  // IDC_SIZENWSE
                case HitZone.NE: case HitZone.SW: id = 32643; break;  // IDC_SIZENESW
                default: id = 32512; break;                           // IDC_ARROW
            }
            return new IntPtr(id);
        }

        private void OnMouseMoveMessage(int x, int y)
        {
            if (_mode == Mode.None)
            {
                if (Data.Collapsed)
                {
                    bool hv = HitZoneAt(x, y) == HitZone.Chev;
                    if (hv != _chevHover) { _chevHover = hv; ApplyBounds(); }
                }
                else
                {
                    GridMetrics gm = GetGrid(Wpx, VisH, Ui.TitleH);
                    bool sbh = ScrollbarZoneHit(x, y, gm);
                    if (sbh != _sbHover) { _sbHover = sbh; ApplyBounds(); }
                    bool hv = HitZoneAt(x, y) == HitZone.Chev;
                    if (hv != _chevHover) { _chevHover = hv; ApplyBounds(); }
                    int hi = IconIndexAt(x, y);
                    if (hi != _hoverIcon) { _hoverIcon = hi; ApplyBounds(); }
                    if (hi >= 0 && hi != _tipIdx && Data.Icons != null && hi < Data.Icons.Count)
                    {
                        _tipIdx = hi;
                        _tip.Show(DisplayLabel(Data.Icons[hi]), this, x + 16, y + 18, 3000);
                    }
                    else if (hi < 0 && _tipIdx != -1)
                    {
                        _tipIdx = -1;
                        _tip.Hide(this);
                    }
                }
                if (!_trackingLeave)
                {
                    Native.TRACKMOUSEEVENT tme = new Native.TRACKMOUSEEVENT();
                    tme.cbSize = Marshal.SizeOf(typeof(Native.TRACKMOUSEEVENT));
                    tme.dwFlags = Native.TME_LEAVE;
                    tme.hwndTrack = Handle;
                    Native.TrackMouseEvent(ref tme);
                    _trackingLeave = true;
                }
                return;
            }
            if (_mode == Mode.IconPending)
            {
                Native.POINT pc;
                if (Native.GetCursorPos(out pc))
                {
                    int ddx = pc.X - _downScreen.X, ddy = pc.Y - _downScreen.Y;
                    if (Math.Abs(ddx) > Ui.Px(4f) || Math.Abs(ddy) > Ui.Px(4f))
                    {
                        int idx = _iconPendingIdx;
                        _iconPendingIdx = -1;
                        _mode = Mode.None;
                        Native.ReleaseCapture();
                        if (idx >= 0 && Data.Icons != null && idx < Data.Icons.Count)
                            BeginIconDrag(idx, Data.Icons[idx]);
                    }
                }
                return;
            }
            if (_mode == Mode.Move) DoMove();
            else if (_mode == Mode.Resize) DoResize();
            else if (_mode == Mode.Scroll) DoScrollDrag();
        }

        private void OnLButtonDown(int x, int y)
        {
            HitZone z = HitZoneAt(x, y);
            if (z == HitZone.None) return;

            if (z == HitZone.Scrollbar)
            {
                GridMetrics sm = GetGrid(Wpx, VisH, Ui.TitleH);
                int trTop, trH, bx, bw, thH, thTop;
                ScrollGeom(sm, out trTop, out trH, out bx, out bw, out thH, out thTop);
                if (x >= bx - Ui.Px(4f) && x <= bx + bw + Ui.Px(4f) && y >= thTop && y <= thTop + thH)
                {
                    _sbDragOffset = y - thTop;
                }
                else
                {
                    int dir = y < thTop ? -1 : 1;
                    _sbDragOffset = thH / 2;
                    ScrollTo(_scroll + dir * Math.Max(1, (int)(sm.viewH * 0.85f)));
                }
                _mode = Mode.Scroll;
                _tipIdx = -1;
                _tip.Hide(this);
                _chevHover = false;
                Native.SetCapture(Handle);
                return;
            }

            if (z == HitZone.Content)
            {
                int idx = IconIndexAt(x, y);
                if (idx >= 0)
                {
                    int tnow = Environment.TickCount;
                    if (idx == _lastIconIdx && tnow - _lastIconTick <= SystemInformation.DoubleClickTime)
                    {
                        _lastIconIdx = -1;
                        OpenIcon(idx);
                        return;
                    }
                    _lastIconIdx = idx;
                    _lastIconTick = tnow;
                    _iconPendingIdx = idx;
                    Native.POINT pcd;
                    if (Native.GetCursorPos(out pcd)) _downScreen = new Point(pcd.X, pcd.Y);
                    _mode = Mode.IconPending;
                    _tipIdx = -1;
                    _tip.Hide(this);
                    Native.SetCapture(Handle);
                }
                return;
            }

            if (z == HitZone.Chev)
            {
                _mgr.ToggleCollapse(this);
                return;
            }

            int now = Environment.TickCount;
            if (z == HitZone.Title && now - _lastDownTick <= SystemInformation.DoubleClickTime
                && Math.Abs(x - _lastDownX) <= Ui.Px(4f) && Math.Abs(y - _lastDownY) <= Ui.Px(4f))
            {
                _lastDownTick = 0;
                _mgr.ToggleCollapse(this);
                return;
            }
            _lastDownTick = now; _lastDownX = x; _lastDownY = y;

            Native.POINT cp;
            if (!Native.GetCursorPos(out cp)) return;
            _downScreen = new Point(cp.X, cp.Y);
            _startRect = PxRect;
            if (z == HitZone.Title)
            {
                _mode = Mode.Move;
                _resizeDir = "";
            }
            else
            {
                _mode = Mode.Resize;
                switch (z)
                {
                    case HitZone.N: _resizeDir = "n"; break;
                    case HitZone.S: _resizeDir = "s"; break;
                    case HitZone.E: _resizeDir = "e"; break;
                    case HitZone.W: _resizeDir = "w"; break;
                    case HitZone.NE: _resizeDir = "ne"; break;
                    case HitZone.NW: _resizeDir = "nw"; break;
                    case HitZone.SE: _resizeDir = "se"; break;
                    case HitZone.SW: _resizeDir = "sw"; break;
                    default: _resizeDir = ""; break;
                }
            }
            _chevHover = false;
            _mgr.HideGuides();
            Native.SetCapture(Handle);
        }

        private void DoMove()
        {
            Native.POINT cp;
            if (!Native.GetCursorPos(out cp)) return;
            int dx = cp.X - _downScreen.X, dy = cp.Y - _downScreen.Y;
            Rectangle r = _startRect;
            r.X = _startRect.X + dx;
            r.Y = _startRect.Y + dy;

            List<int> gx = new List<int>();
            List<int> gy = new List<int>();
            SnapEngine.SnapMove(ref r, _mgr.OtherRects(this), Ui.Scale, gx, gy);

            Rectangle vs = SystemInformation.VirtualScreen;
            int minX = vs.Left - r.Width + Ui.Px(80f);
            int maxX = vs.Right - Ui.Px(80f);
            if (r.X < minX) r.X = minX;
            if (r.X > maxX) r.X = maxX;
            int minY = vs.Top;
            int maxY = vs.Bottom - Ui.Px(24f);
            if (r.Y < minY) r.Y = minY;
            if (r.Y > maxY) r.Y = maxY;

            Data.X = (int)Math.Round(r.X / Ui.Scale);
            Data.Y = (int)Math.Round(r.Y / Ui.Scale);
            ApplyBounds();
            _mgr.ShowGuides(gx, gy, cp.X, cp.Y, null, Ui.Scale);
        }

        private void DoResize()
        {
            if (_resizeDir.Length == 0) return;
            Native.POINT cp;
            if (!Native.GetCursorPos(out cp)) return;
            int dx = cp.X - _downScreen.X, dy = cp.Y - _downScreen.Y;
            Rectangle r = _startRect;
            if (_resizeDir.IndexOf('e') >= 0) r.Width = Math.Max(Ui.MinW, _startRect.Width + dx);
            if (_resizeDir.IndexOf('w') >= 0)
            {
                int nw = Math.Max(Ui.MinW, _startRect.Width - dx);
                r.Width = nw;
                r.X = _startRect.Right - nw;
            }
            if (_resizeDir.IndexOf('s') >= 0) r.Height = Math.Max(Ui.MinH, _startRect.Height + dy);
            if (_resizeDir.IndexOf('n') >= 0)
            {
                int nh = Math.Max(Ui.MinH, _startRect.Height - dy);
                r.Height = nh;
                r.Y = _startRect.Bottom - nh;
            }

            List<int> gx = new List<int>();
            List<int> gy = new List<int>();
            SnapEngine.SnapResize(_resizeDir, ref r, _mgr.OtherRects(this), Ui.Scale, gx, gy);
            if (r.Width < Ui.MinW) r.Width = Ui.MinW;
            if (r.Height < Ui.MinH) r.Height = Ui.MinH;

            Rectangle vs = SystemInformation.VirtualScreen;
            if (r.X < vs.Left - r.Width + Ui.Px(80f)) r.X = vs.Left - r.Width + Ui.Px(80f);
            if (r.Y < vs.Top) r.Y = vs.Top;

            Data.X = (int)Math.Round(r.X / Ui.Scale);
            Data.Y = (int)Math.Round(r.Y / Ui.Scale);
            Data.W = Math.Max((int)Math.Round(Ui.MinW / Ui.Scale), (int)Math.Round(r.Width / Ui.Scale));
            Data.H = Math.Max((int)Math.Round(Ui.MinH / Ui.Scale), (int)Math.Round(r.Height / Ui.Scale));
            ApplyBounds();

            string hint = Data.W + " × " + Data.H;
            _mgr.ShowGuides(gx, gy, cp.X, cp.Y, hint, Ui.Scale);
        }

        private void EndGesture()
        {
            if (_mode == Mode.None) return;
            bool wasScroll = _mode == Mode.Scroll;
            _mode = Mode.None;
            _resizeDir = "";
            _iconPendingIdx = -1;
            _sbDragOffset = 0;
            _sbHover = false;
            Native.ReleaseCapture();
            _mgr.HideGuides();
            if (wasScroll) ApplyBounds();
            else _mgr.Persist();
        }

        // ---------------------------------------------------------------- 拖拽（外部拖入 + 格子间移动/拖出）

        private const string IconFormat = "LiteDeskIcon";
        private const string ShellIdFormat = "Shell IDList Array";

        private static DragDropEffects AllowedFor(IDataObject data)
        {
            if (data == null) return DragDropEffects.None;
            if (data.GetDataPresent(IconFormat)) return DragDropEffects.Move;
            if (data.GetDataPresent(DataFormats.FileDrop)) return DragDropEffects.Copy | DragDropEffects.Move;
            if (data.GetDataPresent(ShellIdFormat)) return DragDropEffects.Copy | DragDropEffects.Move;
            return DragDropEffects.None;
        }

        private void ApplyDragEffect(DragEventArgs e)
        {
            DragDropEffects want = AllowedFor(e.Data);
            if (want == DragDropEffects.None) { e.Effect = DragDropEffects.None; return; }
            e.Effect = (e.AllowedEffect & want) != 0 ? (e.AllowedEffect & want) : DragDropEffects.None;
        }

        private bool UpdateDropHover(DragEventArgs e)
        {
            if (AllowedFor(e.Data) == DragDropEffects.None)
            {
                if (_dropHover || _dropInsert >= 0) { _dropHover = false; _dropInsert = -1; ApplyBounds(); }
                return false;
            }
            Point pt = PointToClient(new Point(e.X, e.Y));
            int ins = DropIndexAt(pt.X, pt.Y);
            if (!_dropHover || ins != _dropInsert)
            {
                _dropHover = true;
                _dropInsert = ins;
                ApplyBounds();
            }
            return true;
        }

        private void OnDragEnter(object sender, DragEventArgs e)
        {
            ApplyDragEffect(e);
            if (e.Effect != DragDropEffects.None)
            {
                _tipIdx = -1; _tip.Hide(this);
                UpdateDropHover(e);
            }
        }

        private void OnDragOver(object sender, DragEventArgs e)
        {
            ApplyDragEffect(e);
            if (e.Effect != DragDropEffects.None) UpdateDropHover(e);
            else if (_dropHover) { _dropHover = false; _dropInsert = -1; ApplyBounds(); }
        }

        private void OnDragLeave(object sender, EventArgs e)
        {
            if (_dropHover || _dropInsert >= 0)
            {
                _dropHover = false;
                _dropInsert = -1;
                ApplyBounds();
            }
        }

        private void OnDragDrop(object sender, DragEventArgs e)
        {
            try
            {
                ApplyDragEffect(e);
                int ins = _dropInsert;
                _dropHover = false;
                _dropInsert = -1;
                if (e.Data == null) { ApplyBounds(); return; }
                if (e.Data.GetDataPresent(IconFormat))
                {
                    string token = e.Data.GetData(IconFormat) as string;
                    if (!string.IsNullOrEmpty(token))
                    {
                        string[] parts = token.Split(new char[] { '|' }, 3);
                        int fromIndex;
                        if (parts.Length == 3 && int.TryParse(parts[1], out fromIndex))
                        {
                            Point pt = PointToClient(new Point(e.X, e.Y));
                            int dropAt = ins >= 0 ? ins : DropIndexAt(pt.X, pt.Y);
                            _mgr.MoveIconById(parts[0], fromIndex, parts[2], this, dropAt);
                        }
                    }
                    ApplyBounds();
                    return;
                }
                if (e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                    if (files != null && files.Length > 0)
                    {
                        List<int> added = _mgr.AddPaths(this, files);
                        if (added.Count > 0) PlayDropAnimation(added);
                        else ApplyBounds();
                        return;
                    }
                }
                if (e.Data.GetDataPresent(ShellIdFormat))
                {
                    byte[] cida = ReadBinaryData(e.Data, ShellIdFormat);
                    if (cida != null && cida.Length > 0)
                    {
                        List<int> addedS = _mgr.AddShellIdList(this, cida);
                        if (addedS.Count > 0) PlayDropAnimation(addedS);
                        else ApplyBounds();
                        return;
                    }
                }
                ApplyBounds();
            }
            catch { }
        }

        private static byte[] ReadBinaryData(IDataObject data, string format)
        {
            try
            {
                object o = data.GetData(format);
                Stream s = o as Stream;
                if (s == null) return null;
                using (MemoryStream ms = new MemoryStream())
                {
                    byte[] buf = new byte[4096];
                    int n;
                    while ((n = s.Read(buf, 0, buf.Length)) > 0) ms.Write(buf, 0, n);
                    return ms.ToArray();
                }
            }
            catch { return null; }
        }

        private void BeginIconDrag(int idx, string path)
        {
            if (Data.Icons == null || idx < 0 || idx >= Data.Icons.Count) return;
            string token = Data.Id + "|" + idx.ToString() + "|" + path;
            // 拖到格子外（桌面/资源管理器）时交给系统的是真实目标：storage 里的实体直接回桌面；
            // 外部目标的快捷方式 / 桌面原本的 .lnk 就把 .lnk 本身拖出去。
            string dragFile = path;
            string tgt = _mgr.TargetOf(path);
            if (!string.IsNullOrEmpty(tgt) && _mgr.IsStoragePath(tgt) && (File.Exists(tgt) || Directory.Exists(tgt))) dragFile = tgt;
            DataObject data = new DataObject();
            data.SetData(DataFormats.FileDrop, new string[] { dragFile });
            data.SetData(IconFormat, token);
            _tipIdx = -1;
            _tip.Hide(this);
            _draggingIdx = idx;
            _dropHover = false;
            _dropInsert = -1;
            ApplyBounds();
            DragDropEffects eff = DragDropEffects.None;
            try { eff = DoDragDrop(data, DragDropEffects.Move | DragDropEffects.Copy); }
            catch { }
            _draggingIdx = -1;
            ApplyBounds();
            if (eff == DragDropEffects.Move) _mgr.AfterIconDrag(path, dragFile);
        }

        private int DropIndexAt(int x, int y)
        {
            int n = Data.Icons == null ? 0 : Data.Icons.Count;
            if (Data.Collapsed) return n;
            GridMetrics m = GetGrid(Wpx, VisH, Ui.TitleH);
            int row = (int)Math.Floor((y - m.bodyTop + _scroll) / (float)Math.Max(1, m.cellH));
            if (row < 0) row = 0;
            int col = (x - m.x0) / Math.Max(1, m.cellW);
            if (col < 0) col = 0;
            if (col >= m.cols) col = m.cols - 1;
            int idx = row * m.cols + col;
            if (idx < 0) idx = 0;
            if (idx > n) idx = n;
            return idx;
        }

        // ---------------------------------------------------------------- 竖向滚动

        private bool ScrollbarZoneHit(int x, int y, GridMetrics m)
        {
            if (Data.Collapsed || !m.scrollable) return false;
            int l = Wpx - Ui.Px(20f), r = Wpx - Ui.Px(8f);
            return x >= l && x <= r && y >= m.bodyTop && y <= VisH - Ui.Px(4f);
        }

        private void ScrollGeom(GridMetrics m, out int trackTop, out int trackH, out int barX, out int barW, out int thumbH, out int thumbTop)
        {
            trackTop = m.bodyTop + Ui.Px(2f);
            int trackBottom = VisH - Ui.Px(18f);
            trackH = Math.Max(1, trackBottom - trackTop);
            barW = Ui.Px(5f);
            barX = Wpx - Ui.Px(10f) - barW;
            float ratio = m.contentH <= m.viewH ? 1f : (float)m.viewH / m.contentH;
            thumbH = Math.Max(Ui.Px(24f), (int)Math.Round(trackH * ratio));
            if (thumbH > trackH) thumbH = trackH;
            int avail = Math.Max(0, trackH - thumbH);
            thumbTop = trackTop + (m.maxScroll <= 0 ? 0 : (int)Math.Round(avail * (_scroll / (float)m.maxScroll)));
        }

        private void ScrollTo(float s)
        {
            float old = _scroll;
            _scrollAnimating = false;
            _scroll = s;
            GridMetrics m = GetGrid(Wpx, VisH, Ui.TitleH);
            if (_scroll < 0f) _scroll = 0f;
            if (_scroll > m.maxScroll) _scroll = m.maxScroll;
            _scrollTarget = _scroll;
            if (Math.Abs(_scroll - old) > 0.01f)
            {
                _hoverIcon = -1;
                _tipIdx = -1;
                _tip.Hide(this);
                ApplyBounds();
            }
        }

        private bool OnMouseWheelMessage(int delta)
        {
            if (Data.Collapsed) return false;
            GridMetrics m = GetGrid(Wpx, VisH, Ui.TitleH);
            if (!m.scrollable) return false;
            float stepPx = (delta / 120f) * m.cellH * 2f; // 一格滚轮 = 2 行；触控板/高精度滚轮按小数连续累加
            if (stepPx == 0f) return true;
            float nt = (_scrollAnimating ? _scrollTarget : _scroll) - stepPx;
            if (nt < 0f) nt = 0f;
            if (nt > m.maxScroll) nt = m.maxScroll;
            if (_scrollAnimating && Math.Abs(nt - _scrollTarget) < 0.01f) return true;
            if (!_scrollAnimating && Math.Abs(nt - _scroll) < 0.01f) { _scroll = _scrollTarget = nt; return true; }
            _scrollFrom = _scroll;
            _scrollTarget = nt;
            _scrollStartTick = Environment.TickCount;
            _scrollAnimating = true;
            _hoverIcon = -1;
            _tipIdx = -1;
            _tip.Hide(this);
            EnsureAnimTimer();
            _animTimer.Start();
            return true;
        }

        private void DoScrollDrag()
        {
            Native.POINT cp;
            if (!Native.GetCursorPos(out cp)) return;
            Point cl = PointToClient(new Point(cp.X, cp.Y));
            GridMetrics m = GetGrid(Wpx, VisH, Ui.TitleH);
            int trTop, trH, bx, bw, thH, thTop;
            ScrollGeom(m, out trTop, out trH, out bx, out bw, out thH, out thTop);
            int avail = Math.Max(0, trH - thH);
            if (avail <= 0) return;
            int ty = cl.Y - _sbDragOffset - trTop;
            float f = ty / (float)avail;
            if (f < 0f) f = 0f;
            if (f > 1f) f = 1f;
            ScrollTo(f * m.maxScroll);
        }

        // ---------------------------------------------------------------- 动画

        private void EnsureAnimTimer()
        {
            if (_animTimer == null)
            {
                _animTimer = new System.Windows.Forms.Timer();
                _animTimer.Interval = 15;
                _animTimer.Tick += delegate { OnAnimTick(); };
            }
        }

        /// <summary>新图标落位动画：缩放 + 淡入（easeOutBack 略带回弹），错峰 40ms。</summary>
        public void PlayDropAnimation(List<int> indices)
        {
            if (indices == null || indices.Count == 0) { ApplyBounds(); return; }
            _popIcons.Clear();
            for (int i = 0; i < indices.Count && i < 16; i++) _popIcons.Add(indices[i]);
            _popStartTick = Environment.TickCount;
            EnsureAnimTimer();
            _animTimer.Start();
            ApplyBounds();
        }

        /// <summary>收起/展开的高度动画（约 200ms easeOutCubic），结束后自动落到目标高度。</summary>
        public void ToggleCollapseAnimated()
        {
            bool target = !Data.Collapsed;
            int from = VisH;
            Data.Collapsed = target;
            int to = target ? Ui.CollapsedH : Ui.Px(Data.H);
            _collapseAnimating = true;
            _collapseFrom = from;
            _collapseTo = to;
            _collapseStart = Environment.TickCount;
            _animVisH = from;
            _dropHover = false;
            _dropInsert = -1;
            EnsureAnimTimer();
            _animTimer.Start();
            ApplyBounds();
        }

        private void OnAnimTick()
        {
            if (IsDisposed || Disposing)
            {
                if (_animTimer != null) { try { _animTimer.Stop(); } catch { } }
                return;
            }
            bool busy = false;
            if (_collapseAnimating)
            {
                float t = (Environment.TickCount - _collapseStart) / 200f;
                if (t >= 1f)
                {
                    _collapseAnimating = false;
                    _animVisH = 0;
                }
                else
                {
                    if (t < 0f) t = 0f;
                    float e = 1f - (float)Math.Pow(1f - t, 3);
                    _animVisH = (int)Math.Round(_collapseFrom + (_collapseTo - _collapseFrom) * e);
                    busy = true;
                }
            }
            if (_popIcons.Count > 0)
            {
                if (Environment.TickCount - _popStartTick >= PopMs + 16 * 4) _popIcons.Clear();
                else busy = true;
            }
            if (_scrollAnimating)
            {
                float st = (Environment.TickCount - _scrollStartTick) / (float)ScrollMs;
                if (st >= 1f)
                {
                    _scroll = _scrollTarget;
                    _scrollAnimating = false;
                }
                else
                {
                    if (st < 0f) st = 0f;
                    float se = 1f - (float)Math.Pow(1f - st, 3);
                    _scroll = _scrollFrom + (_scrollTarget - _scrollFrom) * se;
                    busy = true;
                }
            }
            ApplyBounds();
            if (!busy && _animTimer != null)
            {
                _animTimer.Stop();
                if (_popIcons.Count > 0)
                {
                    _popIcons.Clear();
                    ApplyBounds();
                }
            }
        }

        // ---------------------------------------------------------------- 右键菜单

        public void ShowContextMenu(Point screenPoint)
        {
            Point lp = PointToClient(screenPoint);
            int iconIdx = IconIndexAt(lp.X, lp.Y);
            if (iconIdx >= 0 && !Data.Collapsed)
            {
                ShowIconMenu(screenPoint, iconIdx);
                return;
            }
            ContextMenuStrip menu = new ContextMenuStrip();
            DarkMenu.Style(menu);

            menu.Items.Add(DarkMenu.Item("重命名格子", delegate { _mgr.Rename(this); }, "rename", "给这个格子改名字"));
            menu.Items.Add(DarkMenu.Item("新建格子", delegate { _mgr.NewBox(screenPoint); }, "new", "在鼠标位置新建一个空白格子"));
            menu.Items.Add(DarkMenu.Item("解散该格子", delegate { _mgr.Dissolve(this); }, "dissolve", "移除这个格子；收纳的文件会放回原位置，不会删除文件"));
            menu.Items.Add(DarkMenu.Sep());
            menu.Items.Add(DarkMenu.Item(Data.Collapsed ? "展开该格子" : "收起该格子", delegate { _mgr.ToggleCollapse(this); },
                Data.Collapsed ? "expand" : "collapse", "可以双击标题栏，也可以点右上角箭头"));
            if (Data.Icons != null && Data.Icons.Count > 0)
                menu.Items.Add(DarkMenu.Item("清空格内文件", delegate { _mgr.ClearIcons(this); }, "clear", "收纳的文件放回原位置；其他位置的文件只从格子移除"));

            ToolStripMenuItem radius = DarkMenu.Sub("边角", "radius");
            ToolStripMenuItem rRound = DarkMenu.Item("圆角", delegate { _mgr.SetRadius(this, "round"); }, "radius:round", "更柔和的圆角卡片");
            rRound.Checked = Data.Radius != "square";
            ToolStripMenuItem rSquare = DarkMenu.Item("直角", delegate { _mgr.SetRadius(this, "square"); }, "radius:square", "利落的直角卡片");
            rSquare.Checked = Data.Radius == "square";
            radius.DropDownItems.Add(rRound);
            radius.DropDownItems.Add(rSquare);
            menu.Items.Add(radius);

            ToolStripMenuItem spacing = DarkMenu.Sub("图标间距", "spacing");
            string curSp = Data.Spacing ?? "tight";
            ToolStripMenuItem spT = DarkMenu.Item("紧凑", delegate { _mgr.SetSpacing(this, "tight"); }, null, "图标排得更紧，一屏放更多");
            spT.Checked = curSp == "tight";
            ToolStripMenuItem spN = DarkMenu.Item("标准", delegate { _mgr.SetSpacing(this, "normal"); }, null, "中等间距");
            spN.Checked = curSp == "normal";
            ToolStripMenuItem spL = DarkMenu.Item("宽松", delegate { _mgr.SetSpacing(this, "loose"); }, null, "留白更多，看起来更疏朗");
            spL.Checked = curSp == "loose";
            spacing.DropDownItems.Add(spT);
            spacing.DropDownItems.Add(spN);
            spacing.DropDownItems.Add(spL);
            menu.Items.Add(spacing);

            ToolStripMenuItem border = DarkMenu.Sub("边框颜色：" + Themes.BorderNameOf(Data.Border), "border");
            for (int i = 0; i < Themes.BorderPalette.Length; i++)
            {
                BorderColorDef def = Themes.BorderPalette[i];
                ToolStripMenuItem it = DarkMenu.Item(def.Name, delegate { _mgr.SetBorder(this, def.Hex); }, "bord:" + def.Hex, null);
                it.Checked = string.Equals(Data.Border ?? "", def.Hex, StringComparison.OrdinalIgnoreCase);
                border.DropDownItems.Add(it);
            }
            border.DropDownItems.Add(DarkMenu.Sep());
            ToolStripMenuItem custom = DarkMenu.Item("自定义颜色…", delegate { PickCustomColor(); }, "custom", "打开系统取色器，选任意颜色");
            border.DropDownItems.Add(custom);
            menu.Items.Add(border);

            ToolStripMenuItem theme = DarkMenu.Sub("主题", "theme");
            for (int i = 0; i < Themes.All.Length; i++)
            {
                if (i == Themes.ClassicCount) theme.DropDownItems.Add(DarkMenu.Sep());
                ThemeDef td = Themes.All[i];
                ToolStripMenuItem it = DarkMenu.Item(td.Name, delegate { _mgr.SetTheme(td.Id); }, "theme:" + td.Id, null);
                it.Checked = _mgr.ThemeId == td.Id;
                theme.DropDownItems.Add(it);
            }
            menu.Items.Add(theme);

            menu.Items.Add(DarkMenu.Sep());
            menu.Items.Add(DarkMenu.Item("一键桌面整理", delegate { _mgr.ArrangeAll(); }, "arrange", "所有格子按两列排到屏幕左上角"));
            menu.Items.Add(DarkMenu.Item("备份布局", delegate { _mgr.Backup(); }, "backup", "把当前布局另存一份"));
            ToolStripMenuItem restore = DarkMenu.Item("还原布局", delegate { _mgr.RestoreLatest(); }, "restore", "恢复到最近一次备份");
            restore.Enabled = _mgr.HasBackup;
            menu.Items.Add(restore);
            menu.Items.Add(DarkMenu.Sep());
            menu.Items.Add(DarkMenu.Item("更多（托盘菜单）", delegate { _mgr.ShowTrayMenuFrom(screenPoint); }, "more", "打开托盘菜单：显示/隐藏、新建、整理、主题、开机自启、退出"));

            DarkMenu.Track(menu);
            DisposeOnClose(menu);
            menu.Show(screenPoint);
        }

        /// <summary>菜单关闭后延迟到下一轮消息循环再释放，避免右键菜单反复创建堆积 GDI/窗口句柄。</summary>
        private static void DisposeOnClose(ContextMenuStrip menu)
        {
            menu.Closed += delegate
            {
                try
                {
                    if (menu.IsHandleCreated) menu.BeginInvoke(new MethodInvoker(delegate { try { menu.Dispose(); } catch { } }));
                    else menu.Dispose();
                }
                catch { try { menu.Dispose(); } catch { } }
            };
        }

        private void PickCustomColor()
        {
            using (ColorDialog cd = new ColorDialog())
            {
                cd.FullOpen = true;
                Color cur = Themes.ParseBorder(Data.Border, Themes.Get(_mgr.ThemeId).Bd);
                cd.Color = Color.FromArgb(255, cur.R, cur.G, cur.B);
                if (cd.ShowDialog() == DialogResult.OK)
                {
                    string hex = "#" + cd.Color.R.ToString("X2") + cd.Color.G.ToString("X2") + cd.Color.B.ToString("X2");
                    _mgr.SetBorder(this, hex);
                }
            }
        }

        // ---------------------------------------------------------------- 图标操作

        private void ShowIconMenu(Point screenPoint, int idx)
        {
            if (Data.Icons == null || idx < 0 || idx >= Data.Icons.Count) return;
            ContextMenuStrip menu = new ContextMenuStrip();
            DarkMenu.Style(menu);
            menu.Items.Add(DarkMenu.Item("打开", delegate { OpenIcon(idx); }, null, "用默认程序打开（双击图标也行）"));
            menu.Items.Add(DarkMenu.Item("从格子移出", delegate { _mgr.RemoveIcon(this, idx); }, null, "桌面收进来的实体放回桌面并删掉快捷方式；外部快捷方式只从格子移除，原文件不动"));
            DarkMenu.Track(menu);
            DisposeOnClose(menu);
            menu.Show(screenPoint);
        }

        private void OpenIcon(int idx)
        {
            if (Data.Icons == null || idx < 0 || idx >= Data.Icons.Count) return;
            string p = Data.Icons[idx];
            if (!LooksLikePath(p))
            {
                _mgr.Notify("打不开", "「" + p + "」只是示例图标，不是真实文件");
                return;
            }
            try
            {
                if (!File.Exists(p) && !Directory.Exists(p))
                {
                    _mgr.Notify("找不到文件", DisplayLabel(p) + " 的快捷方式已不在原来的位置");
                    return;
                }
                Process.Start(new ProcessStartInfo(p) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                _mgr.Notify("打不开", ex.Message);
            }
        }

        /// <summary>图标下方/悬停提示的显示名：去路径、去 .lnk/.url 后缀。</summary>
        private static string DisplayLabel(string raw)
        {
            string name = Path.GetFileName((raw ?? "").TrimEnd('\\', '/'));
            if (string.IsNullOrEmpty(name)) return raw ?? "";
            string ext = Path.GetExtension(name) ?? "";
            if (ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase) || ext.Equals(".url", StringComparison.OrdinalIgnoreCase))
                name = Path.GetFileNameWithoutExtension(name);
            return name;
        }

        // ---------------------------------------------------------------- 绘制

        private void EnsureFonts()
        {
            if (_fontTitle != null && Math.Abs(_fontScale - Ui.Scale) < 0.001f) return;
            DisposeFonts();
            _fontScale = Ui.Scale;
            _fontTitle = new Font("Microsoft YaHei UI", 11.25f * Ui.Scale, FontStyle.Bold, GraphicsUnit.Point);
            _fontMeta = new Font("Microsoft YaHei UI", 9.0f * Ui.Scale, FontStyle.Regular, GraphicsUnit.Point);
            _fontHint = new Font("Microsoft YaHei UI", 9.0f * Ui.Scale, FontStyle.Regular, GraphicsUnit.Point);
            _fontCount = new Font("Microsoft YaHei UI", 8.5f * Ui.Scale, FontStyle.Bold, GraphicsUnit.Point);
        }

        private void DisposeFonts()
        {
            if (_fontTitle != null) { _fontTitle.Dispose(); _fontTitle = null; }
            if (_fontMeta != null) { _fontMeta.Dispose(); _fontMeta = null; }
            if (_fontHint != null) { _fontHint.Dispose(); _fontHint = null; }
            if (_fontCount != null) { _fontCount.Dispose(); _fontCount = null; }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_canvas != null) { try { _canvas.Dispose(); } catch { } _canvas = null; }
                if (_animTimer != null)
                {
                    try { _animTimer.Stop(); _animTimer.Dispose(); } catch { }
                    _animTimer = null;
                }
                try { _tipIdx = -1; _tip.Dispose(); } catch { }
                DisposeFonts();
            }
            base.Dispose(disposing);
        }

        private void RenderInto(Bitmap bmp, int w, int vh)
        {
            EnsureFonts();
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.FromArgb(0, 0, 0, 0));
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                ThemeDef th = Themes.Get(_mgr.ThemeId);
                float rad;
                if (Data.Radius == "square") rad = Ui.Fx(6f);
                else rad = Ui.Fx(24f);
                if (rad * 2f > vh) rad = vh / 2f;

                RectangleF rr = new RectangleF(0.75f, 0.75f, w - 1.5f, vh - 1.5f);
                using (GraphicsPath path = Gfx.RoundRect(rr, rad))
                {
                    RectangleF bgRect = new RectangleF(0, 0, w, Math.Max(1, vh));
                    bool frosted = Backdrop.Draw(g, path, PxRect, th.Blur);
                    if (!frosted)
                    {
                        using (LinearGradientBrush lgb = new LinearGradientBrush(bgRect, Gfx.Lighten(th.Bg, 12), th.Bg, LinearGradientMode.Vertical))
                            g.FillPath(lgb, path);
                    }
                    else
                    {
                        // 磨砂壁纸之上叠主题色（半透明）
                        using (LinearGradientBrush lgb = new LinearGradientBrush(bgRect, Gfx.Lighten(th.Bg, 14), th.Bg, LinearGradientMode.Vertical))
                        {
                            GraphicsState gsT = g.Save();
                            g.SetClip(path, CombineMode.Intersect);
                            g.FillRectangle(lgb, bgRect);
                            g.Restore(gsT);
                        }
                    }

                    // 上缘玻璃高光：用位图做透明渐变，避免 GDI+ 渐变矩形边缘在画面里压出一条细线
                    int sheenH = Math.Max(1, (int)(vh * 0.42f));
                    if (_sheenStrip == null)
                    {
                        Bitmap strip0 = new Bitmap(1, SheenStripH, PixelFormat.Format32bppPArgb);
                        for (int y = 0; y < SheenStripH; y++)
                        {
                            int a = (int)Math.Round(42f * (1f - (float)y / (SheenStripH - 1)));
                            strip0.SetPixel(0, y, Color.FromArgb(Math.Max(0, a), 255, 255, 255));
                        }
                        _sheenStrip = strip0;
                    }
                    {
                        GraphicsState gs = g.Save();
                        g.SetClip(path, CombineMode.Intersect);
                        using (ImageAttributes ia = new ImageAttributes())
                        {
                            ia.SetWrapMode(WrapMode.TileFlipXY);
                            g.DrawImage(_sheenStrip,
                                new PointF[] { new PointF(0, 0), new PointF(w, 0), new PointF(0, sheenH) },
                                new RectangleF(0, 0, 1, SheenStripH), GraphicsUnit.Pixel, ia);
                        }
                        g.Restore(gs);
                    }

                    // 内描边（玻璃厚边感）
                    float inset = Ui.Fx(1.6f);
                    using (GraphicsPath ip = Gfx.RoundRect(
                        new RectangleF(rr.X + inset, rr.Y + inset, Math.Max(1f, rr.Width - inset * 2f), Math.Max(1f, rr.Height - inset * 2f)),
                        Math.Max(0f, rad - inset)))
                    using (Pen ipen = new Pen(Color.FromArgb(36, 255, 255, 255), 1f))
                        g.DrawPath(ipen, ip);

                    Color bcol = Themes.ParseBorder(Data.Border, th.Bd);
                    using (Pen pen = new Pen(bcol, 1.5f))
                    {
                        pen.LineJoin = LineJoin.Round;
                        g.DrawPath(pen, path);
                    }
                    if (_dropHover)
                    {
                        using (Pen hp = new Pen(Color.FromArgb(215, th.Accent), Ui.Fx(2.6f)))
                        {
                            hp.LineJoin = LineJoin.Round;
                            g.DrawPath(hp, path);
                        }
                    }
                }

                // ---- 标题行
                int titleH = Ui.TitleH;
                int padL = Ui.Px(14f);
                int iconS = Ui.Px(20f);
                DrawFolder(g, padL, (titleH - iconS) / 2f, iconS);

                float textX = padL + iconS + Ui.Px(9f);
                Rectangle chev = ChevronRect;
                float rightLimit = chev.X - Ui.Px(8f);

                string title = string.IsNullOrEmpty(Data.Title) ? "格子" : Data.Title;
                string meta = Data.Collapsed ? CollapsedMeta() : "";
                float metaW = 0f;
                if (meta.Length > 0)
                {
                    metaW = g.MeasureString(meta, _fontMeta).Width;
                    if (textX + metaW + Ui.Px(10f) > rightLimit) meta = "";
                }
                float titleMaxW = Math.Max(10f, rightLimit - textX - (meta.Length > 0 ? metaW + Ui.Px(8f) : 0f));

                using (StringFormat sf = new StringFormat())
                {
                    sf.Trimming = StringTrimming.EllipsisCharacter;
                    sf.FormatFlags = StringFormatFlags.NoWrap;
                    sf.Alignment = StringAlignment.Near;
                    sf.LineAlignment = StringAlignment.Center;
                    RectangleF tr = new RectangleF(textX, 0, titleMaxW, titleH);
                    using (SolidBrush sh = new SolidBrush(Color.FromArgb(150, 0, 0, 0)))
                        g.DrawString(title, _fontTitle, sh, new RectangleF(tr.X, tr.Y + Ui.Fx(1.2f), tr.Width, tr.Height), sf);
                    using (SolidBrush tb = new SolidBrush(th.Title))
                        g.DrawString(title, _fontTitle, tb, tr, sf);
                }

                if (meta.Length > 0)
                {
                    using (StringFormat sf2 = new StringFormat())
                    {
                        sf2.FormatFlags = StringFormatFlags.NoWrap;
                        sf2.Alignment = StringAlignment.Far;
                        sf2.LineAlignment = StringAlignment.Center;
                        RectangleF mr = new RectangleF(rightLimit - metaW - 2f, 0, metaW + 2f, titleH);
                        using (SolidBrush mb = new SolidBrush(Color.FromArgb(190, 196, 206, 222)))
                            g.DrawString(meta, _fontMeta, mb, mr, sf2);
                    }
                }

                // 折叠箭头按钮
                using (GraphicsPath cp = Gfx.RoundRect(new RectangleF(chev.X + 0.5f, chev.Y + 0.5f, chev.Width - 1f, chev.Height - 1f), Ui.Fx(9f)))
                {
                    using (SolidBrush b = new SolidBrush(_chevHover ? Color.FromArgb(48, 255, 255, 255) : Color.FromArgb(18, 255, 255, 255)))
                        g.FillPath(b, cp);
                    using (Pen pen = new Pen(Color.FromArgb(64, 255, 255, 255), 1f))
                        g.DrawPath(pen, cp);
                }
                float ccx = chev.X + chev.Width / 2f, ccy = chev.Y + chev.Height / 2f;
                using (Pen pen = new Pen(Color.FromArgb(238, 255, 255, 255), Ui.Fx(2f)))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    if (Data.Collapsed)
                    {
                        g.DrawLines(pen, new PointF[]
                        {
                            new PointF(ccx - Ui.Fx(3f), ccy - Ui.Fx(5f)),
                            new PointF(ccx + Ui.Fx(3f), ccy),
                            new PointF(ccx - Ui.Fx(3f), ccy + Ui.Fx(5f))
                        });
                    }
                    else
                    {
                        g.DrawLines(pen, new PointF[]
                        {
                            new PointF(ccx - Ui.Fx(5f), ccy - Ui.Fx(2.5f)),
                            new PointF(ccx, ccy + Ui.Fx(3f)),
                            new PointF(ccx + Ui.Fx(5f), ccy - Ui.Fx(2.5f))
                        });
                    }
                }

                // ---- 内容区（展开时；收起动画播放期间也画，随高度被裁掉）
                if (!Data.Collapsed || _collapseAnimating)
                {
                    if (Data.Icons == null || Data.Icons.Count == 0)
                    {
                        string hint = "把文件、文件夹或快捷方式拖进格子\n双击打开 · 拖到别的格子换位置 · 拖到桌面可移出";
                        using (StringFormat sf3 = new StringFormat())
                        {
                            sf3.Alignment = StringAlignment.Center;
                            sf3.LineAlignment = StringAlignment.Center;
                            sf3.Trimming = StringTrimming.EllipsisCharacter;
                            using (SolidBrush hb = new SolidBrush(Color.FromArgb(175, th.Title)))
                                g.DrawString(hint, _fontHint, hb, new RectangleF(Ui.Px(10f), titleH, w - Ui.Px(20f), vh - titleH), sf3);
                        }
                    }
                    else
                    {
                        DrawIconGrid(g, w, vh, titleH);
                    }
                }
            }
        }

        private string CollapsedMeta()
        {
            int n = Data.Icons == null ? 0 : Data.Icons.Count;
            if (n <= 0) return "已收起";
            return "已收起 · " + n + " 项";
        }

        private static bool LooksLikePath(string s)
        {
            return !string.IsNullOrEmpty(s) && (s.IndexOf('\\') >= 0 || s.IndexOf('/') >= 0 || (s.Length > 2 && s[1] == ':'));
        }

        private struct GridMetrics
        {
            public int pad, cols, cellW, cellH, bodyTop, box, x0, max;
            public int contentH, viewH, maxScroll;
            public bool scrollable;
        }

        private GridMetrics BuildGrid(int w, int vh, int titleH, int rightGutter)
        {
            GridMetrics m = new GridMetrics();
            string sp = Data.Spacing ?? "tight";
            float cw, ch, pd, bd;
            if (sp == "loose") { cw = 108f; ch = 92f; pd = 12f; bd = 46f; }
            else if (sp == "normal") { cw = 96f; ch = 80f; pd = 10f; bd = 44f; }
            else { cw = 86f; ch = 68f; pd = 8f; bd = 40f; }
            m.pad = Ui.Px(pd);
            m.cellW = Ui.Px(cw);
            m.cellH = Ui.Px(ch);
            m.box = Ui.Px(bd);
            int inner = Math.Max(1, w - m.pad * 2 - rightGutter);
            m.cols = Math.Max(1, inner / Math.Max(1, m.cellW));
            m.x0 = m.pad + (inner - m.cols * m.cellW) / 2;
            m.bodyTop = titleH + Ui.Px(4f);
            int rows = Math.Max(1, (vh - m.bodyTop - Ui.Px(4f)) / Math.Max(1, m.cellH));
            m.max = m.cols * rows;
            return m;
        }

        private GridMetrics GetGrid(int w, int vh, int titleH)
        {
            int n = Data.Icons == null ? 0 : Data.Icons.Count;
            GridMetrics m = BuildGrid(w, vh, titleH, 0);
            if (n > m.max) m = BuildGrid(w, vh, titleH, Ui.Px(14f));
            m.scrollable = n > m.max;
            int rowsTotal = n <= 0 ? 0 : (n + m.cols - 1) / m.cols;
            m.contentH = rowsTotal * m.cellH;
            m.viewH = Math.Max(1, vh - m.bodyTop - Ui.Px(4f));
            m.maxScroll = m.scrollable ? Math.Max(0, m.contentH - m.viewH) : 0;
            if (_scroll > m.maxScroll) { _scroll = m.maxScroll; _scrollAnimating = false; }
            if (_scroll < 0f) _scroll = 0f;
            if (_scrollTarget > m.maxScroll) _scrollTarget = m.maxScroll;
            if (_scrollTarget < 0f) _scrollTarget = 0f;
            return m;
        }

        private int IconIndexAt(int x, int y)
        {
            if (Data.Collapsed || Data.Icons == null || Data.Icons.Count == 0) return -1;
            int titleH = Ui.TitleH;
            if (y < titleH) return -1;
            int w = Wpx, vh = VisH;
            if (x < 0 || x >= w || y >= vh) return -1;
            GridMetrics m = GetGrid(w, vh, titleH);
            if (ScrollbarZoneHit(x, y, m)) return -1;
            int ry = y - m.bodyTop;
            if (ry < 0 || ry >= m.viewH) return -1;
            if (x < m.x0) return -1;
            int col = (x - m.x0) / m.cellW;
            if (col < 0 || col >= m.cols) return -1;
            int row = (int)Math.Floor((ry + _scroll) / (float)m.cellH);
            int idx = row * m.cols + col;
            if (idx < 0 || idx >= Data.Icons.Count) return -1;
            return idx;
        }

        private void DrawIconGrid(Graphics g, int w, int vh, int titleH)
        {
            GridMetrics m = GetGrid(w, vh, titleH);
            int n = Data.Icons.Count;
            ThemeDef th = Themes.Get(_mgr.ThemeId);
            int box = m.box;
            int now = Environment.TickCount;
            GraphicsState savedClip = g.Save();
            g.SetClip(new Rectangle(0, m.bodyTop, w, Math.Max(1, vh - m.bodyTop)), CombineMode.Intersect);
            using (StringFormat lsf = new StringFormat())
            {
                lsf.Alignment = StringAlignment.Center;
                lsf.Trimming = StringTrimming.EllipsisCharacter;
                lsf.FormatFlags = StringFormatFlags.NoWrap;
                for (int i = 0; i < n; i++)
                {
                    int r = i / m.cols, c = i % m.cols;
                    float cellX = m.x0 + c * m.cellW;
                    float cellY = m.bodyTop + r * m.cellH - _scroll;
                    if (cellY + m.cellH <= m.bodyTop || cellY >= vh) continue;
                    string raw = Data.Icons[i] ?? "";
                    string name = DisplayLabel(raw);
                    Bitmap icon = null;
                    if (LooksLikePath(raw))
                    {
                        if (string.IsNullOrEmpty(name)) name = raw;
                        icon = ShellIcons.Get(raw);
                    }
                    if (i == _hoverIcon && !_dropHover)
                    {
                        using (GraphicsPath hp = Gfx.RoundRect(new RectangleF(cellX + 2f, cellY + 1f, m.cellW - 4f, m.cellH - 2f), Ui.Fx(10f)))
                        using (SolidBrush hb = new SolidBrush(Color.FromArgb(34, 255, 255, 255)))
                            g.FillPath(hb, hp);
                    }
                    // 拖入落位动画：缩放（easeOutBack 略带回弹）+ 淡入
                    float scale = 1f, popMul = 1f;
                    if (_popIcons.Contains(i))
                    {
                        float pt = (now - _popStartTick) / (float)PopMs;
                        if (pt >= 1f) _popIcons.Remove(i);
                        else
                        {
                            if (pt < 0f) pt = 0f;
                            float c1 = 1.70158f, c3 = c1 + 1f;
                            float q = pt - 1f;
                            scale = 1f + c3 * q * q * q + c1 * q * q;
                            if (scale < 0.06f) scale = 0.06f;
                            popMul = Math.Min(1f, pt * 1.9f);
                        }
                    }
                    float dim = (i == _draggingIdx) ? 0.28f : 1f;
                    float aMul = popMul * dim;
                    float bx = cellX + (m.cellW - box) / 2f;
                    float by = cellY + Ui.Px(3f);
                    if (icon != null)
                    {
                        if (aMul < 0.999f || scale != 1f)
                        {
                            float bs = box * scale;
                            Rectangle dst = new Rectangle(
                                (int)Math.Round(cellX + (m.cellW - bs) / 2f),
                                (int)Math.Round(by + (box - bs) / 2f),
                                Math.Max(1, (int)Math.Round(bs)),
                                Math.Max(1, (int)Math.Round(bs)));
                            using (ImageAttributes ia = new ImageAttributes())
                            {
                                ColorMatrix cm = new ColorMatrix();
                                cm.Matrix33 = Math.Max(0f, aMul);
                                ia.SetColorMatrix(cm);
                                g.DrawImage(icon, dst, 0, 0, icon.Width, icon.Height, GraphicsUnit.Pixel, ia);
                            }
                        }
                        else
                        {
                            g.DrawImage(icon, new RectangleF(bx, by, box, box));
                        }
                    }
                    else
                    {
                        using (GraphicsPath bp = Gfx.RoundRect(new RectangleF(bx, by, box, box), Ui.Fx(10f)))
                        {
                            using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(58 * aMul), 255, 255, 255))) g.FillPath(b, bp);
                            using (Pen pen = new Pen(Color.FromArgb((int)(90 * aMul), 255, 255, 255), 1f)) g.DrawPath(pen, bp);
                        }
                        string initial = name.Length > 0 ? name.Substring(0, 1).ToUpperInvariant() : "?";
                        using (StringFormat csf = new StringFormat())
                        {
                            csf.Alignment = StringAlignment.Center;
                            csf.LineAlignment = StringAlignment.Center;
                            using (SolidBrush ib = new SolidBrush(Color.FromArgb((int)(255 * aMul), th.Accent)))
                                g.DrawString(initial, _fontTitle, ib, new RectangleF(bx, by, box, box), csf);
                        }
                    }
                    float ly = by + box + Ui.Px(2f);
                    RectangleF lr = new RectangleF(cellX + 1f, ly, m.cellW - 2f, Ui.Px(17f));
                    int la = (int)(236 * aMul);
                    if (la > 0)
                    {
                        using (SolidBrush sh = new SolidBrush(Color.FromArgb((int)(140 * aMul), 0, 0, 0)))
                            g.DrawString(name, _fontHint, sh, new RectangleF(lr.X, lr.Y + Ui.Fx(1f), lr.Width, lr.Height), lsf);
                        using (SolidBrush lb = new SolidBrush(Color.FromArgb(la, th.Title)))
                            g.DrawString(name, _fontHint, lb, lr, lsf);
                    }
                }
                // 拖拽悬停时的插入位置提示
                if (_dropHover && _dropInsert >= 0)
                {
                    int di = _dropInsert;
                    if (di > n) di = n;
                    int dr = di / m.cols, dc = di % m.cols;
                    float dx = m.x0 + dc * m.cellW;
                    float dy = m.bodyTop + dr * m.cellH - _scroll;
                    using (GraphicsPath slot = Gfx.RoundRect(new RectangleF(dx + 2f, dy + 1f, m.cellW - 4f, m.cellH - 2f), Ui.Fx(10f)))
                    using (SolidBrush sb = new SolidBrush(Color.FromArgb(36, th.Accent)))
                        g.FillPath(sb, slot);
                    using (Pen ipen = new Pen(Color.FromArgb(235, th.Accent), Ui.Fx(3f)))
                    {
                        ipen.StartCap = LineCap.Round;
                        ipen.EndCap = LineCap.Round;
                        g.DrawLine(ipen, dx + Ui.Fx(2f), dy + Ui.Px(9f), dx + Ui.Fx(2f), dy + m.cellH - Ui.Px(9f));
                    }
                }
            }
            g.Restore(savedClip);
            if (m.scrollable) DrawScrollbar(g, m, th);
        }

        private void DrawScrollbar(Graphics g, GridMetrics m, ThemeDef th)
        {
            int trackTop, trackH, barX, barW, thumbH, thumbTop;
            ScrollGeom(m, out trackTop, out trackH, out barX, out barW, out thumbH, out thumbTop);
            bool active = _mode == Mode.Scroll || _sbHover;
            float rad = barW / 2f;
            using (GraphicsPath tp = Gfx.RoundRect(new RectangleF(barX, trackTop, barW, trackH), rad))
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(30, th.Title)))
                g.FillPath(tb, tp);
            using (GraphicsPath hp = Gfx.RoundRect(new RectangleF(barX, thumbTop, barW, thumbH), rad))
            using (SolidBrush hb = new SolidBrush(Color.FromArgb(active ? 185 : 125, th.Title)))
                g.FillPath(hb, hp);
        }

        private static void DrawFolder(Graphics g, float x, float y, float s)
        {
            // 后片小标签
            using (GraphicsPath tab = Gfx.RoundRect(new RectangleF(x, y + s * 0.08f, s * 0.58f, s * 0.34f), s * 0.10f))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(255, 230, 176, 86))) g.FillPath(b, tab);
            // 前片
            RectangleF body = new RectangleF(x, y + s * 0.25f, s, s * 0.70f);
            using (GraphicsPath bp = Gfx.RoundRect(body, s * 0.14f))
            using (LinearGradientBrush lb = new LinearGradientBrush(body,
                Color.FromArgb(255, 244, 203, 106), Color.FromArgb(255, 206, 138, 44), LinearGradientMode.Vertical))
                g.FillPath(lb, bp);
            using (Pen pen = new Pen(Color.FromArgb(60, 120, 70, 10), Math.Max(1f, s * 0.055f)))
            {
                g.DrawLine(pen, x + s * 0.20f, y + s * 0.54f, x + s * 0.80f, y + s * 0.54f);
                g.DrawLine(pen, x + s * 0.20f, y + s * 0.72f, x + s * 0.80f, y + s * 0.72f);
            }
        }
    }
}
