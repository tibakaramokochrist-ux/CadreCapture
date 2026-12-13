using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace CadreCapture
{
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }

    public static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }

        [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(POINT p, uint flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO i);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr m, int type, out uint x, out uint y);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint flags);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr h, uint a);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
        [StructLayout(LayoutKind.Sequential)] struct MARGINS { public int L, R, T, B; }
        [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref MARGINS m);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);

        /// <summary>Fenêtre transparente dessinée par la carte graphique, sans bordure, coins ronds ni animation.</summary>
        public static void MakeGlass(Window w)
        {
            IntPtr h = Handle(w);
            HwndSource.FromHwnd(h).CompositionTarget.BackgroundColor = System.Windows.Media.Colors.Transparent;
            MARGINS m = new MARGINS(); m.L = m.R = m.T = m.B = -1;
            DwmExtendFrameIntoClientArea(h, ref m);
            int noAnimation = 1, square = 1, noBorder = unchecked((int)0xFFFFFFFE);
            DwmSetWindowAttribute(h, 3, ref noAnimation, 4);
            DwmSetWindowAttribute(h, 33, ref square, 4);
            DwmSetWindowAttribute(h, 34, ref noBorder, 4);
        }

        [DllImport("kernel32.dll")] static extern void GetSystemTimePreciseAsFileTime(out long t);

        const int GWL_EXSTYLE = -20;
        const int WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;

        /// <summary>Vrai seulement pour les tests : laisse l'outil visible sur les captures.</summary>
        public static bool VisibleInCaptures;

        /// <summary>Position simulée de la souris, pour les tests uniquement.</summary>
        public static Func<POINT> FakeCursor;

        public static POINT Cursor()
        {
            if (FakeCursor != null) return FakeCursor();
            POINT p; GetCursorPos(out p); return p;
        }

        public static IntPtr MonitorAt(int x, int y)
        {
            POINT p; p.X = x; p.Y = y;
            return MonitorFromPoint(p, 2);
        }

        static RectI ToRectI(RECT r) { return new RectI(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top); }

        public static RectI MonitorBounds(IntPtr m, bool workArea)
        {
            MONITORINFO i = new MONITORINFO();
            i.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
            GetMonitorInfo(m, ref i);
            return ToRectI(workArea ? i.rcWork : i.rcMonitor);
        }

        public static double MonitorScale(IntPtr m)
        {
            uint x, y;
            return GetDpiForMonitor(m, 0, out x, out y) == 0 ? x / 96.0 : 1.0;
        }

        public static RectI VirtualScreen()
        {
            return new RectI(GetSystemMetrics(76), GetSystemMetrics(77), GetSystemMetrics(78), GetSystemMetrics(79));
        }

        public static IntPtr Handle(Window w) { return new WindowInteropHelper(w).EnsureHandle(); }

        /// <summary>Place la fenêtre au-dessus de tout, sans lui donner le focus.</summary>
        public static void Place(Window w, RectI r)
        {
            SetWindowPos(Handle(w), new IntPtr(-1), r.X, r.Y, r.W, r.H, 0x0010);
        }

        public static void Move(Window w, int x, int y)
        {
            SetWindowPos(Handle(w), new IntPtr(-1), x, y, 0, 0, 0x0011);
        }

        public static RectI WindowRect(Window w) { RECT r; GetWindowRect(Handle(w), out r); return ToRectI(r); }

        /// <summary>L'outil n'apparaît ni dans Alt+Tab ni sur les captures.</summary>
        public static void MakeOverlay(Window w, bool noActivate)
        {
            IntPtr h = Handle(w);
            SetWindowLong(h, GWL_EXSTYLE, GetWindowLong(h, GWL_EXSTYLE) | WS_EX_TOOLWINDOW | (noActivate ? WS_EX_NOACTIVATE : 0));
            Exclude(h);
        }

        public static void Exclude(IntPtr h) { if (!VisibleInCaptures) SetWindowDisplayAffinity(h, 0x11); }

        public static void ClickThrough(Window w, bool on)
        {
            IntPtr h = Handle(w);
            int s = GetWindowLong(h, GWL_EXSTYLE);
            SetWindowLong(h, GWL_EXSTYLE, on ? s | WS_EX_TRANSPARENT : s & ~WS_EX_TRANSPARENT);
        }

        /// <summary>Heure précise en microsecondes Unix, comme RTCTIME de ffmpeg.</summary>
        public static double UnixMicros()
        {
            long t; GetSystemTimePreciseAsFileTime(out t);
            return (t - 116444736000000000L) / 10.0;
        }
    }
}
