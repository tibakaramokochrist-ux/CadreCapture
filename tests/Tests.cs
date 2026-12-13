using System;
using System.IO;
using System.Runtime.Versioning;
using System.Threading;

[assembly: TargetFramework(".NETFramework,Version=v4.8")]

namespace CadreCapture
{
    static class Tests
    {
        static int failed;
        static void Check(bool ok, string what) { if (!ok) { failed++; Console.WriteLine("ECHEC " + what); } }

        static bool Inside(RectI r, RectI b) { return r.X >= b.X && r.Y >= b.Y && r.Right <= b.Right && r.Bottom <= b.Bottom; }

        static void GeometryTests()
        {
            RectI[] screens = { new RectI(0, 0, 1920, 1080), new RectI(-1280, 100, 1280, 1024) };
            double[] ratios = { 0, 9 / 16.0, 16 / 9.0, 1, 4 / 5.0, 4 / 3.0 };
            Random rnd = new Random(1);
            for (int i = 0; i < 200000; i++)
            {
                RectI b = screens[i % 2];
                double q = ratios[rnd.Next(ratios.Length)];
                RectI s = Geometry.Largest(q, b);
                double k = 0.3 + 0.7 * rnd.NextDouble();
                s = Geometry.Clean(b.X + rnd.Next(b.W), b.Y + rnd.Next(b.H), s.W * k, s.H * k, b);
                int hx = rnd.Next(-1, 2), hy = rnd.Next(-1, 2);
                if (hx == 0 && hy == 0) continue;
                RectI r = Geometry.Resize(s, hx, hy, rnd.Next(-3000, 3000), rnd.Next(-3000, 3000), q, b);
                string ctx = " s=" + s + " r=" + r + " h=" + hx + "," + hy + " q=" + q;
                Check(Inside(r, b), "dans l'écran" + ctx);
                Check(r.W % 2 == 0 && r.H % 2 == 0 && r.W >= Geometry.Min - 2 && r.H >= Geometry.Min - 2, "taille" + ctx);
                if (q > 0) Check(Math.Abs(r.W - r.H * q) <= 2 + 2 * q, "ratio" + ctx);
                else
                {
                    if (hx == 0) Check(r.W == s.W && r.X == s.X, "largeur fixe" + ctx);
                    if (hy == 0) Check(r.H == s.H && r.Y == s.Y, "hauteur fixe" + ctx);
                }
                if (hx > 0) Check(r.X == s.X || r.Right == b.Right, "bord gauche fixe" + ctx);
                if (hx < 0) Check(r.Right == s.Right || r.X == b.X, "bord droit fixe" + ctx);
                RectI a = Geometry.ApplyRatio(s, ratios[1 + rnd.Next(5)], b);
                Check(Inside(a, b), "changement de format" + ctx);
                int ax = b.X + rnd.Next(b.W), ay = b.Y + rnd.Next(b.H);
                RectI d = Geometry.FromDrag(ax, ay, b.X + rnd.Next(b.W), b.Y + rnd.Next(b.H), q, b);
                Check(d.W == 0 || d.H == 0 || Inside(d, b), "tracé" + ctx + " d=" + d);
                int mx = b.X + rnd.Next(b.W), my = b.Y + rnd.Next(b.H);
                RectI z = Geometry.Span(ax, ay, mx, my, b);
                Check((z.X == ax || z.Right == ax) && (z.Y == ay || z.Bottom == ay), "départ fixe z=" + z);
                Check((z.X == mx || z.Right == mx) && (z.Y == my || z.Bottom == my), "coin sous la souris z=" + z);
                RectI u = Geometry.Pull(s, hx, hy, mx - s.X, my - s.Y, b);
                Check(Inside(u, b) && (hx != 0 || u.X == s.X && u.W == s.W) && (hy != 0 || u.Y == s.Y && u.H == s.H), "réglage u=" + u + ctx);
                RectI v = Geometry.AtLeast(z, b);
                Check(Inside(v, b) && v.W >= Geometry.Min && v.H >= Geometry.Min, "lâcher v=" + v);
                if (failed > 10) break;
            }
            int w, h;
            Geometry.OutputSize(606, 1076, 9 / 16.0, 1080, out w, out h); Check(w == 1080 && h == 1920, "9:16 HD");
            Geometry.OutputSize(800, 450, 16 / 9.0, 1080, out w, out h); Check(w == 1920 && h == 1080, "16:9 HD");
            Geometry.OutputSize(800, 1000, 4 / 5.0, 1080, out w, out h); Check(w == 1080 && h == 1350, "4:5 HD");
            Geometry.OutputSize(1900, 32, 0, 1080, out w, out h); Check(w <= 3840 && h >= 32, "bande " + w + "x" + h);
            Geometry.OutputSize(606, 1076, 9 / 16.0, 2160, out w, out h); Check(w == 2160 && h == 3840, "9:16 4K");
            Geometry.OutputSize(1920, 800, 0, 2160, out w, out h); Check(w == 3840 && h == 1600, "bande 4K " + w + "x" + h);
            Geometry.OutputSize(500, 300, 0, 0, out w, out h); Check(w == 500 && h == 300, "taille réelle");
        }

        // Tests.exe                                  : calculs du cadre
        // Tests.exe rec x,y,w,h ow,oh fps sec sortie [rapide|haute|montage] [micro]
        static int Main(string[] a)
        {
            if (a.Length == 0)
            {
                GeometryTests();
                Console.WriteLine(failed == 0 ? "Géométrie : OK" : failed + " échecs");
                return failed;
            }
            string[] r = a[1].Split(','), s = a[2].Split(',');
            RecordOptions o = new RecordOptions();
            o.Region = new RectI(int.Parse(r[0]), int.Parse(r[1]), int.Parse(r[2]), int.Parse(r[3]));
            o.Monitor = Native.MonitorAt(o.Region.X, o.Region.Y);
            o.Screen = Native.MonitorBounds(o.Monitor, false);
            o.OutW = int.Parse(s[0]); o.OutH = int.Parse(s[1]); o.Fps = int.Parse(a[3]);
            o.Mouse = true; o.SystemSound = true; o.Mic = a.Length > 7;
            if (a.Length > 6) o.Render = a[6];
            o.Gif = a[5].EndsWith(".gif");
            Recorder.Ffmpeg = Recorder.FindFfmpeg();
            Console.WriteLine("encodeur " + Recorder.Encoder(o.High ? "copie" : "rapide") + " ; écran " + o.Screen);
            Screenshot.Save(o.Region, o.OutW, o.OutH, a[5] + ".png");
            Recorder rec = new Recorder(o, a[5]);
            rec.Start();
            for (int i = 0; i < 100 && !rec.Running && !rec.Dead; i++) Thread.Sleep(50);
            Console.WriteLine("demarre=" + rec.Running);
            Thread.Sleep((int)(double.Parse(a[4], System.Globalization.CultureInfo.InvariantCulture) * 1000));
            Console.WriteLine("resultat=" + (rec.Stop() ?? rec.Finish(null) ?? "OK") + " ; avertissement=" + (rec.Warning ?? "aucun"));
            return 0;
        }
    }
}
