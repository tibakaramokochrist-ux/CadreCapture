using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace CadreCapture
{
    /// <summary>
    /// Écran assombri avec la zone choisie en clair. Le coin saisi reste collé à la souris :
    /// la position est relue à chaque image affichée, et la carte graphique fait le dessin.
    /// La fenêtre est créée une fois puis réutilisée, pour apparaître sans attente.
    /// </summary>
    public class Overlay : Window
    {
        static readonly Brush Dim = Make(0x78, 0, 0, 0), Line = Make(0xFF, 0x16, 0xB4, 0xEE);

        RectI screen, monitor, rect;
        Func<RectI> source;          // position du cadre, demandée à chaque image
        Action<RectI?, bool> done;   // tracé terminé (null = annulé), et vrai si le format a été imposé avec Maj
        double ratio;                // format appliqué quand Maj est enfoncée
        POINT anchor;
        bool tracing, dragging;

        static Brush Make(byte a, byte r, byte g, byte b)
        {
            SolidColorBrush x = new SolidColorBrush(Color.FromArgb(a, r, g, b)); x.Freeze(); return x;
        }

        public Overlay()
        {
            Title = "CadreCapture - sélection";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Cursor = Cursors.Arrow;
            Native.MakeOverlay(this, false);
            Native.MakeGlass(this);
            Deactivated += delegate { if (tracing) Finish(null, false); };
        }

        static bool Shift { get { return (Keyboard.Modifiers & ModifierKeys.Shift) != 0; } }

        /// <summary>L'utilisateur trace une zone : un coin au clic, l'autre sous la souris.</summary>
        public void Trace(double shiftRatio, Action<RectI?, bool> whenDone)
        {
            ratio = shiftRatio;
            done = whenDone;
            tracing = true;
            Open(new RectI());
            Activate();
            Focus();
        }

        /// <summary>Suit un cadre en cours de réglage, jusqu'à StopFollowing.</summary>
        public void Follow(Func<RectI> position)
        {
            source = position;
            Open(position());
            CompositionTarget.Rendering += OnFrame;
        }

        public void StopFollowing() { CloseView(); }

        void Open(RectI r)
        {
            rect = r;
            screen = Native.VirtualScreen();
            Native.Place(this, screen);
            InvalidateVisual();
            Show();
            Native.Place(this, screen);
        }

        void CloseView()
        {
            CompositionTarget.Rendering -= OnFrame;
            source = null;
            rect = new RectI();
            Hide();
        }

        void Finish(RectI? r, bool ratioForced)
        {
            if (!tracing) return;
            tracing = dragging = false;
            ReleaseMouseCapture();
            CloseView();
            done(r, ratioForced);
        }

        void OnFrame(object sender, EventArgs e)
        {
            if (source == null) return;
            RectI r = source();
            if (r.X == rect.X && r.Y == rect.Y && r.W == rect.W && r.H == rect.H) return;
            rect = r;
            InvalidateVisual();
        }

        protected override void OnKeyDown(KeyEventArgs e) { if (e.Key == Key.Escape) Finish(null, false); }
        protected override void OnMouseRightButtonDown(MouseButtonEventArgs e) { Finish(null, false); }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { if (tracing) Grab(); }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { if (tracing && dragging) Release(); }

        void Grab()
        {
            anchor = Native.Cursor();
            monitor = Native.MonitorBounds(Native.MonitorAt(anchor.X, anchor.Y), false);
            dragging = true;
            CaptureMouse();
            source = delegate
            {
                POINT c = Native.Cursor();
                return Shift && ratio > 0 ? Geometry.FromDrag(anchor.X, anchor.Y, c.X, c.Y, ratio, monitor)
                    : Geometry.Span(anchor.X, anchor.Y, c.X, c.Y, monitor);
            };
            CompositionTarget.Rendering += OnFrame;
        }

        void Release()
        {
            RectI r = source();
            bool forced = Shift && ratio > 0;
            CompositionTarget.Rendering -= OnFrame;
            source = null;
            dragging = false;
            ReleaseMouseCapture();
            if (r.W < 5 && r.H < 5) { rect = new RectI(); InvalidateVisual(); return; } // simple clic : on continue
            Finish(Geometry.AtLeast(r, monitor), forced);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight, k = screen.W / Math.Max(1, w); // pixels par unité WPF
            if (rect.W <= 0 && rect.H <= 0) { dc.DrawRectangle(Dim, null, new Rect(0, 0, w, h)); return; }
            double l = (rect.X - screen.X) / k, t = (rect.Y - screen.Y) / k, r = l + rect.W / k, b = t + rect.H / k;
            // Quatre bandes sombres autour de la zone, qui reste telle quelle.
            dc.DrawRectangle(Dim, null, new Rect(0, 0, w, Math.Max(0, t)));
            dc.DrawRectangle(Dim, null, new Rect(0, b, w, Math.Max(0, h - b)));
            dc.DrawRectangle(Dim, null, new Rect(0, t, Math.Max(0, l), b - t));
            dc.DrawRectangle(Dim, null, new Rect(r, t, Math.Max(0, w - r), b - t));
            double p = 2 / k; // trait de 2 pixels
            dc.DrawRectangle(Line, null, new Rect(l, t, Math.Max(p, r - l), p));
            dc.DrawRectangle(Line, null, new Rect(l, Math.Max(t, b - p), Math.Max(p, r - l), p));
            dc.DrawRectangle(Line, null, new Rect(l, t, p, Math.Max(p, b - t)));
            dc.DrawRectangle(Line, null, new Rect(Math.Max(l, r - p), t, p, Math.Max(p, b - t)));
        }
    }
}
