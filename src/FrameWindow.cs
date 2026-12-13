using System;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace CadreCapture
{
    /// <summary>Le cadre posé sur les autres applications. L'intérieur laisse passer les clics.</summary>
    public class FrameWindow : Window
    {
        const double Pad = 14;          // marge autour du cadre, pour les poignées
        const double HitHalf = 7;       // demi-largeur de la zone saisissable des bords
        const double Corner = 24;
        const double DiscRadius = 24;

        /// <summary>L'utilisateur a fini de déplacer ou de redimensionner le cadre.</summary>
        public event Action<RectI> Changed;
        readonly Overlay overlay;
        public double Ratio;

        RectI region;
        bool recording, dragging, moving;
        int hx, hy;
        POINT startMouse;
        RectI startRegion;

        static readonly Brush Catch = Frozen(Color.FromArgb(1, 0, 0, 0)); // invisible, mais reçoit la souris
        static readonly Brush Panel = Frozen(Color.FromArgb(0xD0, 0x18, 0x1A, 0x1F));
        public static readonly Brush Blue = Frozen(Color.FromRgb(0x1E, 0x9B, 0xD7));
        static readonly Brush Red = Frozen(Color.FromRgb(0xFF, 0x45, 0x4A));
        static readonly Brush Shadow = Frozen(Color.FromArgb(0x90, 0, 0, 0));

        static Brush Frozen(Color c) { SolidColorBrush b = new SolidColorBrush(c); b.Freeze(); return b; }

        public FrameWindow(Overlay overlay)
        {
            this.overlay = overlay;
            Title = "CadreCapture - cadre";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = null;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Native.MakeOverlay(this, true);
            DpiChanged += delegate { Dispatcher.BeginInvoke(new Action(delegate { SetRegion(region); })); };
        }

        public void SetRegion(RectI r)
        {
            region = r;
            double s = Native.MonitorScale(Native.MonitorAt(r.X + r.W / 2, r.Y + r.H / 2));
            int p = (int)Math.Round(Pad * s);
            Native.Place(this, new RectI(r.X - p, r.Y - p, r.W + 2 * p, r.H + 2 * p));
            InvalidateVisual();
        }

        public void SetRecording(bool on)
        {
            recording = on;
            Native.ClickThrough(this, on);
            InvalidateVisual();
        }

        /// <summary>Sur un tout petit cadre, le rond central cacherait tout.</summary>
        bool HasDisc { get { return Math.Min(ActualWidth, ActualHeight) - 2 * Pad >= 80; } }

        Point Center { get { return new Point(ActualWidth / 2, ActualHeight / 2); } }

        bool Zone(Point p, out int zx, out int zy, out bool move)
        {
            zx = zy = 0;
            move = HasDisc && (p - Center).Length <= DiscRadius;
            if (move) return true;
            double l = p.X - Pad, t = p.Y - Pad, r = ActualWidth - Pad - p.X, b = ActualHeight - Pad - p.Y;
            bool onV = Math.Abs(l) <= HitHalf || Math.Abs(r) <= HitHalf, onH = Math.Abs(t) <= HitHalf || Math.Abs(b) <= HitHalf;
            if (!onV && !onH) return false;
            double cx = Math.Min(Corner, (l + r) / 3), cy = Math.Min(Corner, (t + b) / 3);
            if (l < cx || onV && l < r) zx = -1; else if (r < cx || onV) zx = 1;
            if (t < cy || onH && t < b) zy = -1; else if (b < cy || onH) zy = 1;
            return true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (dragging) return;
            int zx, zy; bool move;
            if (!Zone(e.GetPosition(this), out zx, out zy, out move)) Cursor = Cursors.Arrow;
            else if (move) Cursor = Cursors.SizeAll;
            else if (zx == 0) Cursor = Cursors.SizeNS;
            else if (zy == 0) Cursor = Cursors.SizeWE;
            else Cursor = zx == zy ? Cursors.SizeNWSE : Cursors.SizeNESW;
        }

        RectI Compute()
        {
            POINT m = Native.Cursor();
            int dx = m.X - startMouse.X, dy = m.Y - startMouse.Y;
            if (moving)
                return Geometry.Clean(startRegion.X + dx, startRegion.Y + dy, startRegion.W, startRegion.H,
                    Native.MonitorBounds(Native.MonitorAt(m.X, m.Y), false));
            IntPtr mon = Native.MonitorAt(startRegion.X + startRegion.W / 2, startRegion.Y + startRegion.H / 2);
            RectI b = Native.MonitorBounds(mon, false);
            return Ratio > 0 ? Geometry.Resize(startRegion, hx, hy, dx, dy, Ratio, b) : Geometry.Pull(startRegion, hx, hy, dx, dy, b);
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if (recording || !Zone(e.GetPosition(this), out hx, out hy, out moving)) return;
            startMouse = Native.Cursor();
            startRegion = region;
            dragging = CaptureMouse();
            if (!dragging) return;
            overlay.Follow(Compute); // pendant le geste, c'est le voile qui montre la zone
            Opacity = 0;
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { ReleaseMouseCapture(); }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            if (!dragging) return;
            RectI r = Compute();
            dragging = false;
            if (Changed != null) Changed(Geometry.AtLeast(r, Native.MonitorBounds(Native.MonitorAt(r.X + r.W / 2, r.Y + r.H / 2), false)));
            Opacity = 1;
            overlay.StopFollowing();
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w < 2 * Pad + 10 || h < 2 * Pad + 10) return;
            Rect r = new Rect(Pad, Pad, w - 2 * Pad, h - 2 * Pad);
            Rect line = r; line.Inflate(1, 1); // trait juste à l'extérieur de la zone capturée
            dc.DrawRectangle(null, new Pen(Shadow, 4), line);
            dc.DrawRectangle(null, new Pen(recording ? Red : Blue, 2), line);
            if (recording) return;

            dc.DrawRectangle(null, new Pen(Catch, HitHalf * 2), r);

            Pen back = new Pen(Shadow, 7), bar = new Pen(Brushes.White, 5);
            foreach (Pen p in new Pen[] { back, bar })
            {
                p.StartLineCap = p.EndLineCap = PenLineCap.Round;
                p.LineJoin = PenLineJoin.Round;
                for (int sx = 0; sx < 2; sx++)
                    for (int sy = 0; sy < 2; sy++)
                    {
                        Point c = new Point(sx == 0 ? r.Left : r.Right, sy == 0 ? r.Top : r.Bottom);
                        int ix = sx == 0 ? 1 : -1, iy = sy == 0 ? 1 : -1;
                        dc.DrawLine(p, c, new Point(c.X + ix * Math.Min(20, r.Width / 3), c.Y));
                        dc.DrawLine(p, c, new Point(c.X, c.Y + iy * Math.Min(20, r.Height / 3)));
                    }
                if (!HasDisc) continue;
                double mx = r.Left + r.Width / 2, my = r.Top + r.Height / 2;
                dc.DrawLine(p, new Point(mx - 10, r.Top), new Point(mx + 10, r.Top));
                dc.DrawLine(p, new Point(mx - 10, r.Bottom), new Point(mx + 10, r.Bottom));
                dc.DrawLine(p, new Point(r.Left, my - 10), new Point(r.Left, my + 10));
                dc.DrawLine(p, new Point(r.Right, my - 10), new Point(r.Right, my + 10));
            }

            if (!HasDisc) return;
            dc.DrawEllipse(Panel, new Pen(Brushes.White, 1.5), Center, DiscRadius, DiscRadius);
            FormattedText icon = Text("", "Segoe Fluent Icons, Segoe MDL2 Assets", 20);
            dc.DrawText(icon, new Point(Center.X - icon.Width / 2, Center.Y - icon.Height / 2));
        }

        FormattedText Text(string s, string font, double size)
        {
            return new FormattedText(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(font), size,
                Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        }
    }
}
