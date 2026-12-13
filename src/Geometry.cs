using System;

namespace CadreCapture
{
    /// <summary>Rectangle en pixels physiques de l'écran.</summary>
    public struct RectI
    {
        public int X, Y, W, H;
        public RectI(int x, int y, int w, int h) { X = x; Y = y; W = w; H = h; }
        public int Right { get { return X + W; } }
        public int Bottom { get { return Y + H; } }
        public override string ToString() { return X + "," + Y + "," + W + "," + H; }
    }

    /// <summary>Calculs du cadre. ratio = largeur / hauteur ; 0 = format libre.</summary>
    public static class Geometry
    {
        public const int Min = 32;

        static int Even(double v) { return (int)Math.Floor(v / 2 + 0.001) * 2; }
        static double Clamp(double v, double lo, double hi) { return Math.Max(lo, Math.Min(hi, v)); }

        /// <summary>Ramène la taille dans [Min ; max] en gardant le ratio.</summary>
        static void Fit(ref double w, ref double h, double maxW, double maxH, double ratio)
        {
            if (ratio <= 0)
            {
                w = Clamp(w, Min, Math.Max(Min, maxW));
                h = Clamp(h, Min, Math.Max(Min, maxH));
                return;
            }
            double minW = Math.Max(Min, Min * ratio);
            w = Math.Max(minW, Math.Min(w, Math.Min(maxW, maxH * ratio)));
            h = w / ratio;
        }

        /// <summary>Rend les dimensions paires et garde le cadre dans l'écran.</summary>
        public static RectI Clean(double x, double y, double w, double h, RectI b)
        {
            int wi = Math.Min(Even(Math.Round(w)), Even(b.W)), hi = Math.Min(Even(Math.Round(h)), Even(b.H));
            int xi = (int)Clamp(Math.Round(x), b.X, b.Right - wi);
            int yi = (int)Clamp(Math.Round(y), b.Y, b.Bottom - hi);
            return new RectI(xi, yi, wi, hi);
        }

        /// <summary>Zone entre un point fixe et la souris, au pixel près, dans n'importe quel sens.</summary>
        public static RectI Span(int ax, int ay, int cx, int cy, RectI b)
        {
            cx = (int)Clamp(cx, b.X, b.Right); cy = (int)Clamp(cy, b.Y, b.Bottom);
            return new RectI(Math.Min(ax, cx), Math.Min(ay, cy), Math.Abs(cx - ax), Math.Abs(cy - ay));
        }

        /// <summary>Réglage libre par un bord ou un coin : il suit la souris et peut passer de l'autre côté.</summary>
        public static RectI Pull(RectI s, int hx, int hy, int dx, int dy, RectI b)
        {
            int ax = hx < 0 ? s.Right : s.X, ay = hy < 0 ? s.Bottom : s.Y;
            int cx = hx < 0 ? s.X + dx : hx > 0 ? s.Right + dx : s.Right;
            int cy = hy < 0 ? s.Y + dy : hy > 0 ? s.Bottom + dy : s.Bottom;
            return Span(ax, ay, cx, cy, b);
        }

        /// <summary>Zone lâchée : dimensions paires et assez grandes pour être enregistrées.</summary>
        public static RectI AtLeast(RectI r, RectI b) { return Clean(r.X, r.Y, Math.Max(Min, r.W), Math.Max(Min, r.H), b); }

        /// <summary>Redimensionne depuis une poignée (hx, hy valent -1, 0 ou 1) ; le côté opposé ne bouge pas.</summary>
        public static RectI Resize(RectI s, int hx, int hy, int dx, int dy, double ratio, RectI b)
        {
            double w = s.W + hx * dx, h = s.H + hy * dy;
            double cx = s.X + s.W / 2.0, cy = s.Y + s.H / 2.0;
            double maxW = hx > 0 ? b.Right - s.X : hx < 0 ? s.Right - b.X : 2 * Math.Min(cx - b.X, b.Right - cx);
            double maxH = hy > 0 ? b.Bottom - s.Y : hy < 0 ? s.Bottom - b.Y : 2 * Math.Min(cy - b.Y, b.Bottom - cy);
            if (ratio > 0)
            {
                if (hx != 0 && hy != 0) w = Math.Max(w, h * ratio);
                else if (hy != 0) w = h * ratio;
            }
            else
            {
                if (hx == 0) maxW = s.W;
                if (hy == 0) maxH = s.H;
            }
            Fit(ref w, ref h, maxW, maxH, ratio);
            int wi = Even(Math.Round(w)), hi = Even(Math.Round(h));
            double x = hx > 0 ? s.X : hx < 0 ? s.Right - wi : cx - wi / 2.0;
            double y = hy > 0 ? s.Y : hy < 0 ? s.Bottom - hi : cy - hi / 2.0;
            return Clean(x, y, wi, hi, b);
        }

        /// <summary>Cadre tracé à la souris du point a au point c.</summary>
        public static RectI FromDrag(int ax, int ay, int cx, int cy, double ratio, RectI b)
        {
            int sx = cx >= ax ? 1 : -1, sy = cy >= ay ? 1 : -1;
            double w = Math.Abs(cx - ax), h = Math.Abs(cy - ay);
            double maxW = sx > 0 ? b.Right - ax : ax - b.X, maxH = sy > 0 ? b.Bottom - ay : ay - b.Y;
            if (ratio > 0)
            {
                w = Math.Min(Math.Max(w, h * ratio), Math.Min(maxW, maxH * ratio));
                h = w / ratio;
            }
            else { w = Math.Min(w, maxW); h = Math.Min(h, maxH); }
            int wi = Even(Math.Round(w)), hi = Even(Math.Round(h));
            return new RectI(sx > 0 ? ax : ax - wi, sy > 0 ? ay : ay - hi, wi, hi);
        }

        /// <summary>Change de format en gardant le centre et la surface du cadre.</summary>
        public static RectI ApplyRatio(RectI r, double ratio, RectI b)
        {
            if (ratio <= 0) return r;
            double w = Math.Sqrt((double)r.W * r.H * ratio), h = w / ratio;
            Fit(ref w, ref h, b.W, b.H, ratio);
            return Clean(r.X + r.W / 2.0 - w / 2, r.Y + r.H / 2.0 - h / 2, w, h, b);
        }

        /// <summary>Plus grand cadre possible dans l'écran, centré.</summary>
        public static RectI Largest(double ratio, RectI b)
        {
            double w = b.W, h = b.H;
            Fit(ref w, ref h, b.W, b.H, ratio);
            return Clean(b.X + (b.W - w) / 2, b.Y + (b.H - h) / 2, w, h, b);
        }

        /// <summary>Taille du fichier : petit côté à small px (1080 ou 2160), ou réelle si small vaut 0.</summary>
        public static void OutputSize(int w, int h, double ratio, int small, out int ow, out int oh)
        {
            ow = w; oh = h;
            if (small == 0) return;
            double r = ratio > 0 ? ratio : (double)w / h;
            if (r >= 1) { oh = small; ow = (int)Math.Round(small * r / 2) * 2; }
            else { ow = small; oh = (int)Math.Round(small / r / 2) * 2; }
            int big = Math.Max(ow, oh);
            if (big <= 3840) return;
            // Bande très allongée : on limite le grand côté, sinon la vidéo serait illisible.
            double k = Math.Max(1, 3840.0 / Math.Max(w, h));
            ow = Even(w * k); oh = Even(h * k);
        }
    }
}
