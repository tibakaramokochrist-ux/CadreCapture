using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

[assembly: AssemblyTitle("CadreCapture")]
[assembly: AssemblyProduct("CadreCapture")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]
[assembly: AssemblyInformationalVersion("1.1.0")]
[assembly: TargetFramework(".NETFramework,Version=v4.8")]

namespace CadreCapture
{
    /// <summary>Relie le cadre, la barre, les raccourcis et l'enregistrement.</summary>
    public class App : Application
    {
        Settings cfg;
        FrameWindow frame;
        Overlay overlay;
        Pocket pocket;
        Toolbar bar;
        Forms.NotifyIcon tray;
        RectI region;
        double ratio;
        bool visible, barMoved, drawing, busy;
        Recorder recorder;
        Stopwatch watch;
        string output;
        DispatcherTimer timer;
        readonly SemaphoreSlim oneRender = new SemaphoreSlim(1);
        int renders;
        bool quitting;

        [STAThread]
        static void Main(string[] args)
        {
            bool first;
            using (EventWaitHandle wake = new EventWaitHandle(false, EventResetMode.AutoReset, "CadreCapture.Montrer", out first))
            {
                if (!first) { wake.Set(); return; } // déjà lancé : on réaffiche le cadre
                Native.VisibleInCaptures = Array.IndexOf(args, "--visible") >= 0;
                App app = new App();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                app.Startup += delegate { app.Begin(wake); };
                app.Run();
            }
        }

        void Begin(EventWaitHandle wake)
        {
            DispatcherUnhandledException += delegate(object s, DispatcherUnhandledExceptionEventArgs e)
            {
                e.Handled = true;
                if (bar != null) bar.Say("Erreur : " + e.Exception.Message, 12, null);
            };
            cfg = new Settings(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "CadreCapture.ini"));
            Recorder.Ffmpeg = Recorder.FindFfmpeg();
            if (Recorder.Ffmpeg != null) Task.Run(delegate { foreach (string u in new string[] { "rapide", "copie", "haute" }) Recorder.Encoder(u); });

            ratio = ParseRatio(cfg.Get("format", "9:16"));
            overlay = new Overlay();
            frame = new FrameWindow(overlay);
            frame.Ratio = ratio;
            frame.Changed += delegate(RectI r) { SetRegion(r, true); };
            bar = new Toolbar(cfg);
            bar.Command += OnCommand;
            bar.Setting += OnSetting;
            bar.Moved += delegate { barMoved = true; };
            // Différé : la fenêtre Windows prend sa nouvelle taille juste après cet événement.
            bar.SizeChanged += delegate { Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate { if (!barMoved) Dock(); })); };

            timer = new DispatcherTimer();
            timer.Interval = TimeSpan.FromMilliseconds(100);
            timer.Tick += delegate { Tick(); };

            SetRegion(LoadRegion(), true);
            BuildTray();
            pocket = new Pocket(cfg);
            pocket.Start();
            bool keys = Hotkeys();
            SetVisible(true);
            if (!keys) bar.Say("Un raccourci Ctrl+Alt est déjà pris par un autre logiciel. Les boutons marchent quand même.", 8, null);
            ThreadPool.RegisterWaitForSingleObject(wake, delegate { Dispatcher.BeginInvoke(new Action(delegate { SetVisible(true); })); }, null, -1, false);
        }

        static double ParseRatio(string f)
        {
            string[] p = f.Split(':');
            return p.Length == 2 ? double.Parse(p[0], CultureInfo.InvariantCulture) / double.Parse(p[1], CultureInfo.InvariantCulture) : 0;
        }

        static IntPtr MonitorOf(RectI r) { return Native.MonitorAt(r.X + r.W / 2, r.Y + r.H / 2); }

        RectI LoadRegion()
        {
            string[] p = cfg.Get("cadre", "").Split(',');
            int x, y, w, h;
            if (p.Length == 4 && int.TryParse(p[0], out x) && int.TryParse(p[1], out y) && int.TryParse(p[2], out w) && int.TryParse(p[3], out h)
                && w >= Geometry.Min && h >= Geometry.Min)
            {
                RectI r = new RectI(x, y, w, h);
                RectI b = Native.MonitorBounds(MonitorOf(r), false);
                if (w <= b.W && h <= b.H) return Geometry.Clean(x, y, w, h, b);
            }
            POINT c = Native.Cursor();
            RectI m = Native.MonitorBounds(Native.MonitorAt(c.X, c.Y), false);
            RectI big = Geometry.Largest(ratio, m);
            return Geometry.Clean(m.X + (m.W - big.W * 0.7) / 2, m.Y + (m.H - big.H * 0.7) / 2, big.W * 0.7, big.H * 0.7, m);
        }

        void SetRegion(RectI r, bool save)
        {
            region = r;
            barMoved = false;
            frame.SetRegion(r);
            bar.ShowSize(r);
            Dock();
            if (save) cfg.Set("cadre", r.ToString());
        }

        /// <summary>Barre sous le cadre, sinon au-dessus, sinon à l'intérieur.</summary>
        void Dock()
        {
            IntPtr m = MonitorOf(region);
            RectI work = Native.MonitorBounds(m, true), t = Native.WindowRect(bar);
            int gap = (int)(16 * Native.MonitorScale(m));
            int x = region.X + (region.W - t.W) / 2, y = region.Bottom + gap;
            if (y + t.H > work.Bottom) y = region.Y - gap - t.H;
            if (y < work.Y) y = Math.Min(region.Bottom, work.Bottom) - gap - t.H;
            x = Math.Max(work.X, Math.Min(x, work.Right - t.W));
            Native.Move(bar, x, Math.Max(work.Y, y));
        }

        void SetVisible(bool on)
        {
            visible = on;
            if (on)
            {
                frame.Show(); bar.Show();
                SetRegion(region, false);
            }
            else { frame.Hide(); bar.Hide(); }
        }

        void Toggle() { if (recorder == null && !drawing) SetVisible(!visible); }

        void OnSetting(string key, string value)
        {
            cfg.Set(key, value);
            if (key != "format") return;
            if (value != "Libre") cfg.Set("dernier", value);
            ratio = ParseRatio(value);
            frame.Ratio = ratio;
            SetRegion(Geometry.ApplyRatio(region, ratio, Native.MonitorBounds(MonitorOf(region), false)), true);
        }

        void OnCommand(string c)
        {
            switch (c)
            {
                case "dessiner": Draw(); break;
                case "max": SetRegion(Geometry.Largest(ratio, Native.MonitorBounds(MonitorOf(region), false)), true); break;
                case "photo": Photo(); break;
                case "video": Video(); break;
                case "cacher": SetVisible(false); break;
                case "dossier":
                    Process.Start("explorer.exe", "\"" + cfg.Ready() + "\"");
                    break;
                case "choisir":
                    using (Forms.FolderBrowserDialog d = new Forms.FolderBrowserDialog())
                    {
                        d.Description = "Où enregistrer les captures ?";
                        d.SelectedPath = cfg.Folder;
                        if (d.ShowDialog() != Forms.DialogResult.OK) break;
                        cfg.Set("dossier", d.SelectedPath);
                        cfg.Ready();
                        bool refused = cfg.Refused != null;
                        string where = cfg.Refused;
                        pocket.Watch();
                        cfg.Refused = refused ? where : null;
                        if (cfg.Refused == null) bar.Say("Les captures iront dans " + cfg.Folder, 6, null);
                        else WarnRefused();
                    }
                    break;
            }
        }

        void WarnRefused()
        {
            bar.Say("Windows protège le dossier « " + Path.GetFileName(cfg.Refused) + " » et refuse l'écriture. Les captures vont dans " + cfg.Folder, 12, null);
        }

        void Draw()
        {
            if (drawing || recorder != null) return;
            drawing = true;
            bool before = visible;
            SetVisible(false);
            // Tracé libre, collé à la souris ; Maj impose le dernier format choisi dans la barre.
            string shape = cfg.Get("format", "9:16") != "Libre" ? cfg.Get("format", "9:16") : cfg.Get("dernier", "9:16");
            overlay.Trace(ParseRatio(shape), delegate(RectI? r, bool forced)
            {
                drawing = false;
                if (r.HasValue)
                {
                    string f = forced ? shape : "Libre";
                    bar.Select("format", f);
                    OnSetting("format", f);
                }
                if (r.HasValue) SetRegion(r.Value, true);
                SetVisible(before || r.HasValue); // annulé : on revient à l'état d'avant
            });
        }

        int SmallSide(bool allow4K)
        {
            string t = cfg.Get("taille", "hd");
            return t == "reelle" ? 0 : t == "4k" && allow4K ? 2160 : 1080;
        }

        /// <summary>La haute qualité écrit environ 1 Go par minute pendant la prise : il faut de la marge.</summary>
        static bool DiskLow(string folder)
        {
            try { return new DriveInfo(Path.GetPathRoot(folder)).AvailableFreeSpace < 5L << 30; }
            catch (ArgumentException) { return false; } // dossier réseau
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        void Photo()
        {
            if (drawing) return;
            if (!visible) { SetVisible(true); return; }
            int w, h;
            Geometry.OutputSize(region.W, region.H, ratio, SmallSide(true), out w, out h);
            string f = cfg.NewFile("Image", "." + cfg.Get("image", "png"));
            Screenshot.Save(region, w, h, f);
            bool copied = false;
            try
            {
                BitmapImage b = new BitmapImage();
                b.BeginInit();
                b.CacheOption = BitmapCacheOption.OnLoad;
                b.UriSource = new Uri(f);
                b.EndInit();
                Clipboard.SetImage(b);
                copied = true;
            }
            catch (COMException) { } // presse-papiers occupé par un autre logiciel
            ResultCard.Present(f, copied ? "Image enregistrée et copiée" : "Image enregistrée", MonitorOf(region));
            if (cfg.Refused != null && recorder == null) WarnRefused();
        }

        async void Video()
        {
            if (busy || drawing) return;
            if (recorder != null) { await StopVideo(); return; }
            if (!visible) { SetVisible(true); return; }
            if (Recorder.Ffmpeg == null)
            {
                bar.Say("La vidéo a besoin de ffmpeg. Installe-le avec « winget install Gyan.FFmpeg », ou pose ffmpeg.exe à côté de CadreCapture.", 15, null);
                return;
            }
            busy = true;
            RecordOptions o = new RecordOptions();
            o.Region = region;
            o.Monitor = MonitorOf(region);
            o.Screen = Native.MonitorBounds(o.Monitor, false);
            o.Fps = int.Parse(cfg.Get("fps", "30"));
            o.Gif = cfg.Get("video", "mp4") == "gif";
            o.Mouse = cfg.On("souris", true);
            o.SystemSound = cfg.On("son", true);
            o.Mic = cfg.On("micro", false);
            o.Render = cfg.Get("rendu", "haute");
            Geometry.OutputSize(region.W, region.H, ratio, SmallSide(o.High), out o.OutW, out o.OutH);
            try { output = cfg.NewFile("Video", o.Gif ? ".gif" : o.Render == "montage" ? ".mov" : ".mp4"); }
            catch { busy = false; throw; }
            if (o.High && DiskLow(cfg.Folder))
            {
                busy = false;
                bar.Say("Il reste moins de 5 Go sur ce disque, trop peu pour la haute qualité. Fais de la place, ou choisis le rendu Rapide dans les réglages.", 15, null);
                return;
            }
            Recorder r = new Recorder(o, output);
            frame.SetRecording(true);
            bar.SetRecording(true);
            bar.ShowClock("Prêt…", false);
            try { await Task.Run(delegate { r.Start(); }); }
            catch (Exception e)
            {
                frame.SetRecording(false); bar.SetRecording(false);
                busy = false;
                bar.Say("La vidéo n'a pas démarré : " + e.Message, 12, null);
                return;
            }
            recorder = r;
            watch = null;
            busy = false;
            timer.Start();
        }

        void Tick()
        {
            if (recorder == null) return;
            if (busy) { bar.ShowClock("Fin…", DateTime.Now.Millisecond < 500); return; }
            if (recorder.Dead) { Task t = StopVideo(); return; }
            if (!recorder.Running) return;
            if (watch == null) watch = Stopwatch.StartNew();
            TimeSpan e = watch.Elapsed;
            bar.ShowClock(e.ToString(e.TotalHours >= 1 ? "h\\:mm\\:ss" : "mm\\:ss"), e.Milliseconds < 600);
        }

        async Task StopVideo()
        {
            busy = true;
            bar.ShowClock("Fin…", false);
            Recorder r = recorder;
            string f = output, error;
            try { error = await Task.Run<string>(delegate { return r.Stop() ?? (r.High ? null : r.Finish(null)); }); }
            catch (Exception e) { error = e.Message; }
            timer.Stop();
            recorder = null;
            busy = false;
            frame.SetRecording(false);
            bar.SetRecording(false);
            if (error == null && r.High) { Task t = Render(r, f); }
            else Finished(r, f, error);
        }

        void Finished(Recorder r, string f, string error)
        {
            if (error != null) { bar.Say("Problème : " + error, 15, null); return; }
            ResultCard.Present(f, f.EndsWith(".gif") ? "GIF enregistré" : "Vidéo enregistrée", MonitorOf(region));
            if (r.Warning != null) bar.Say(r.Warning, 10, null);
        }

        /// <summary>Rendu haute qualité en arrière-plan, un à la fois ; l'outil reste utilisable.</summary>
        async Task Render(Recorder r, string f)
        {
            renders++;
            ShowRender(0);
            await oneRender.WaitAsync();
            string error;
            try
            {
                IProgress<double> p = new Progress<double>(ShowRender);
                error = await Task.Run<string>(delegate { return r.Finish(p.Report); });
            }
            catch (Exception e) { error = e.Message; }
            oneRender.Release();
            renders--;
            if (renders == 0) { bar.ShowRender(null); tray.Text = "CadreCapture"; }
            Finished(r, f, error);
            if (error != null) quitting = false; // on reste ouvert pour que le message soit lu
            if (quitting && renders == 0 && recorder == null) Quit();
        }

        void ShowRender(double done)
        {
            if (renders == 0) return; // dernière annonce arrivée après la fin
            string t = "Rendu haute qualité : " + (int)(done * 100) + " %" + (renders > 1 ? " (encore " + (renders - 1) + " après)" : "");
            bar.ShowRender(t);
            tray.Text = "CadreCapture - " + t;
        }

        void Quit() { tray.Visible = false; Shutdown(); }

        bool Hotkeys()
        {
            IntPtr h = Native.Handle(bar);
            HwndSource.FromHwnd(h).AddHook(delegate(IntPtr w, int msg, IntPtr wp, IntPtr lp, ref bool handled)
            {
                if (msg != 0x0312) return IntPtr.Zero;
                handled = true;
                int id = wp.ToInt32();
                if (id == 1) Photo(); else if (id == 2) Video(); else if (id == 3) Toggle(); else if (id == 4) Draw(); else if (id == 5) pocket.Toggle();
                return IntPtr.Zero;
            });
            const uint mods = 0x4003; // Ctrl + Alt, sans répétition
            bool ok = Native.RegisterHotKey(h, 1, mods, 'S');
            ok &= Native.RegisterHotKey(h, 2, mods, 'R');
            ok &= Native.RegisterHotKey(h, 3, mods, 'C');
            ok &= Native.RegisterHotKey(h, 4, mods, 'X');
            ok &= Native.RegisterHotKey(h, 5, mods, 'P');
            return ok;
        }

        void BuildTray()
        {
            tray = new Forms.NotifyIcon();
            tray.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
            tray.Text = "CadreCapture";
            tray.MouseClick += delegate(object s, Forms.MouseEventArgs e) { if (e.Button == Forms.MouseButtons.Left) Toggle(); };
            Forms.ContextMenuStrip m = new Forms.ContextMenuStrip();
            m.Items.Add("Tracer une zone (Ctrl+Alt+X)", null, delegate { Draw(); });
            m.Items.Add("Ouvrir la poche (Ctrl+Alt+P)", null, delegate { pocket.Unfold(); });
            m.Items.Add("Afficher / cacher (Ctrl+Alt+C)", null, delegate { Toggle(); });
            m.Items.Add("Ouvrir le dossier des captures", null, delegate { OnCommand("dossier"); });
            m.Items.Add("Quitter", null, async delegate
            {
                if (busy) return;
                if (recorder != null) await StopVideo();
                if (renders == 0) { Quit(); return; }
                quitting = true;
                SetVisible(true);
                bar.Say("Un rendu est en cours. CadreCapture se fermera tout seul juste après.", 12, null);
            });
            tray.ContextMenuStrip = m;
            tray.Visible = true;
        }
    }
}
