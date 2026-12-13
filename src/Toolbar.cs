using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace CadreCapture
{
    /// <summary>Bouton plat : texte, icône, ou les deux.</summary>
    public class Chip : Border
    {
        static readonly Brush Hover = Make(0x2E, 0xFF, 0xFF, 0xFF), Press = Make(0x50, 0xFF, 0xFF, 0xFF);
        readonly TextBlock icon, text;
        readonly Brush rest;
        bool selected, off;

        public event Action Click;

        public static SolidColorBrush Make(byte a, byte r, byte g, byte b)
        {
            SolidColorBrush x = new SolidColorBrush(Color.FromArgb(a, r, g, b)); x.Freeze(); return x;
        }

        public Chip(string glyph, string label, string tip, Brush background = null)
        {
            rest = background ?? Brushes.Transparent;
            CornerRadius = new CornerRadius(7);
            Padding = new Thickness(label == null ? 8 : 10, 0, label == null ? 8 : 10, 0);
            Height = 34;
            Margin = new Thickness(1, 0, 1, 0);
            Cursor = Cursors.Hand;
            StackPanel p = new StackPanel();
            p.Orientation = Orientation.Horizontal;
            p.VerticalAlignment = VerticalAlignment.Center;
            if (glyph != null)
            {
                icon = new TextBlock();
                icon.Text = glyph; icon.FontSize = 16;
                icon.FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
                icon.VerticalAlignment = VerticalAlignment.Center;
                p.Children.Add(icon);
            }
            if (label != null)
            {
                text = new TextBlock();
                text.Text = label; text.FontSize = 13;
                text.FontFamily = new FontFamily("Segoe UI Semibold");
                text.VerticalAlignment = VerticalAlignment.Center;
                if (glyph != null) text.Margin = new Thickness(7, 0, 0, 1);
                p.Children.Add(text);
            }
            Child = p;
            if (tip != null)
            {
                ToolTip t = new ToolTip();
                t.Content = tip;
                t.Opened += delegate // l'infobulle ne doit pas apparaître sur les captures
                {
                    HwndSource s = PresentationSource.FromVisual(t) as HwndSource;
                    if (s != null) Native.Exclude(s.Handle);
                };
                ToolTip = t;
            }
            MouseEnter += delegate { Paint(); };
            MouseLeave += delegate { Paint(); };
            MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { CaptureMouse(); Paint(); e.Handled = true; };
            MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                bool hit = IsMouseCaptured && new Rect(RenderSize).Contains(e.GetPosition(this));
                ReleaseMouseCapture();
                Paint();
                e.Handled = true;
                if (hit && Click != null) Click();
            };
            Paint();
        }

        public bool Selected { set { selected = value; Paint(); } }

        /// <summary>Interrupteur : icône barrée et estompée quand c'est coupé.</summary>
        public void SetOn(bool on, string onGlyph, string offGlyph)
        {
            off = !on;
            icon.Text = on ? onGlyph : offGlyph;
            Paint();
        }

        void Paint()
        {
            Background = selected ? Brushes.White : IsMouseCaptured ? Press : IsMouseOver && rest == Brushes.Transparent ? Hover : rest;
            Opacity = rest != Brushes.Transparent && IsMouseOver ? 0.88 : 1;
            Brush f = selected ? Make(255, 0x18, 0x1A, 0x1F) : off ? Make(255, 0x8D, 0x93, 0x9E) : Brushes.White;
            if (icon != null) icon.Foreground = f;
            if (text != null) text.Foreground = f;
        }
    }

    /// <summary>La barre d'outils collée au cadre.</summary>
    public class Toolbar : Window
    {
        public static readonly string[] Formats = { "Libre", "9:16", "16:9", "1:1", "4:5", "4:3" };

        public event Action<string> Command;           // dessiner, max, photo, video, dossier, choisir, cacher
        public event Action<string, string> Setting;   // clé, valeur
        public event Action Moved;

        readonly Dictionary<string, Chip> options = new Dictionary<string, Chip>();
        readonly StackPanel idle = Row(), recording = Row(), settings = new StackPanel();
        readonly TextBlock size = Label("", 13), clock = Label("00:00", 16), status = Label("", 12.5), render = Label("", 12.5);
        readonly System.Windows.Shapes.Ellipse dot = new System.Windows.Shapes.Ellipse();
        readonly DispatcherTimer statusTimer = new DispatcherTimer();
        readonly Settings cfg;
        Action statusClick;

        public Toolbar(Settings cfg)
        {
            this.cfg = cfg;
            Title = "CadreCapture";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = null;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            SizeToContent = SizeToContent.WidthAndHeight;
            WindowStartupLocation = WindowStartupLocation.Manual;
            UseLayoutRounding = true;
            Build();
            Native.MakeOverlay(this, true);
        }

        static StackPanel Row()
        {
            StackPanel p = new StackPanel();
            p.Orientation = Orientation.Horizontal;
            return p;
        }

        static TextBlock Label(string s, double size)
        {
            TextBlock t = new TextBlock();
            t.Text = s; t.FontSize = size; t.Foreground = Brushes.White;
            t.FontFamily = new FontFamily("Segoe UI Semibold");
            t.VerticalAlignment = VerticalAlignment.Center;
            return t;
        }

        static UIElement Separator()
        {
            Border b = new Border();
            b.Width = 1; b.Height = 22; b.Margin = new Thickness(6, 0, 6, 0);
            b.Background = Chip.Make(0x38, 0xFF, 0xFF, 0xFF);
            return b;
        }

        Chip Button(string glyph, string label, string tip, string command, Brush bg = null)
        {
            Chip c = new Chip(glyph, label, tip, bg);
            c.Click += delegate { if (Command != null) Command(command); };
            return c;
        }

        /// <summary>Choix exclusifs d'un réglage : "valeur|texte|aide".</summary>
        void Choice(Panel p, string key, string def, params string[] items)
        {
            foreach (string it in items)
            {
                string[] f = it.Split('|');
                Chip c = new Chip(null, f.Length > 1 ? f[1] : f[0], f.Length > 2 ? f[2] : null);
                c.Selected = cfg.Get(key, def) == f[0];
                options[key + "=" + f[0]] = c;
                string value = f[0];
                c.Click += delegate
                {
                    Select(key, value);
                    if (Setting != null) Setting(key, value);
                };
                p.Children.Add(c);
            }
        }

        public void Select(string key, string value)
        {
            foreach (KeyValuePair<string, Chip> o in options)
                if (o.Key.StartsWith(key + "=")) o.Value.Selected = o.Key == key + "=" + value;
        }

        Chip Toggle(string key, bool def, string on, string offGlyph, string tip)
        {
            Chip c = new Chip(on, null, tip);
            bool v = cfg.On(key, def);
            c.SetOn(v, on, offGlyph);
            c.Click += delegate
            {
                v = !v;
                c.SetOn(v, on, offGlyph);
                if (Setting != null) Setting(key, v ? "1" : "0");
            };
            return c;
        }

        void SettingRow(string title, Action<Panel> fill)
        {
            StackPanel r = Row();
            r.Margin = new Thickness(10, 3, 4, 3);
            TextBlock t = Label(title, 13);
            t.Width = 112; t.Foreground = Chip.Make(255, 0xB8, 0xBD, 0xC7);
            r.Children.Add(t);
            fill(r);
            settings.Children.Add(r);
        }

        void Build()
        {
            TextBlock grip = new TextBlock();
            grip.Text = ""; grip.FontSize = 16; grip.Foreground = Chip.Make(255, 0x8D, 0x93, 0x9E);
            grip.FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
            grip.VerticalAlignment = VerticalAlignment.Center;
            grip.Margin = new Thickness(5, 0, 5, 0);
            idle.Children.Add(grip);
            idle.Children.Add(Button("", "Tracer", "Tracer une zone (Ctrl+Alt+X). Maj enfoncée : garde le dernier format choisi", "dessiner"));
            idle.Children.Add(Button("", null, "Agrandir au maximum dans ce format", "max"));
            idle.Children.Add(Separator());
            Choice(idle, "format", "9:16", Formats);
            idle.Children.Add(Separator());
            size.Width = 86; size.TextAlignment = TextAlignment.Center;
            size.Foreground = Chip.Make(255, 0xB8, 0xBD, 0xC7);
            idle.Children.Add(size);
            idle.Children.Add(Separator());
            idle.Children.Add(Button("", "Photo", "Capturer l'image (Ctrl+Alt+S)", "photo", Chip.Make(255, 0x3A, 0x3F, 0x49)));
            idle.Children.Add(Button("", "Vidéo", "Démarrer ou arrêter la vidéo (Ctrl+Alt+R)", "video", Chip.Make(255, 0xD9, 0x2D, 0x34)));
            idle.Children.Add(Separator());
            idle.Children.Add(Toggle("son", true, "", "", "Son du PC dans la vidéo"));
            idle.Children.Add(Toggle("micro", false, "", "", "Micro dans la vidéo"));
            Chip gear = new Chip("", null, "Réglages");
            gear.Click += delegate
            {
                settings.Visibility = settings.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
            };
            idle.Children.Add(gear);
            idle.Children.Add(Button("", null, "Ouvrir le dossier des captures", "dossier"));
            idle.Children.Add(Button("", null, "Cacher (Ctrl+Alt+C pour revenir)", "cacher"));

            settings.Margin = new Thickness(0, 6, 0, 4);
            settings.Visibility = Visibility.Collapsed;
            SettingRow("Image", delegate(Panel p) { Choice(p, "image", "png", "png|PNG|Qualité parfaite", "jpg|JPG|Fichier plus léger"); });
            SettingRow("Vidéo", delegate(Panel p) { Choice(p, "video", "mp4", "mp4|MP4|Pour le montage, avec le son", "gif|GIF|Boucle animée, sans son"); });
            SettingRow("Rendu", delegate(Panel p)
            {
                Choice(p, "rendu", "haute", "rapide|Rapide|Prêt tout de suite, un peu moins net. La 4K y est ramenée à la HD",
                    "haute|Haute qualité|MP4 très peu compressé. Le rendu se fait après l'arrêt, en arrière-plan",
                    "montage|Montage (ProRes)|Fichier MOV, la meilleure image pour un logiciel de montage. Très lourd : 1 à 2 Go par minute en HD");
            });
            SettingRow("Fluidité", delegate(Panel p) { Choice(p, "fps", "30", "30|30 images/s", "60|60 images/s"); });
            SettingRow("Taille", delegate(Panel p)
            {
                Choice(p, "taille", "hd", "hd|HD 1080|9:16 donne 1080 × 1920, 16:9 donne 1920 × 1080",
                    "4k|4K|9:16 donne 2160 × 3840, 16:9 donne 3840 × 2160. Couleurs plus fines, rendu plus long", "reelle|Taille réelle|Les pixels de l'écran, sans agrandir");
            });
            SettingRow("Souris en vidéo", delegate(Panel p) { Choice(p, "souris", "1", "1|Visible", "0|Cachée"); });
            SettingRow("Dossier", delegate(Panel p) { p.Children.Add(Button(null, "Changer de dossier…", null, "choisir")); });

            dot.Width = dot.Height = 12; dot.Fill = Chip.Make(255, 0xFF, 0x45, 0x4A);
            dot.Margin = new Thickness(10, 0, 9, 0); dot.VerticalAlignment = VerticalAlignment.Center;
            recording.Children.Add(dot);
            clock.MinWidth = 58;
            recording.Children.Add(clock);
            recording.Children.Add(Button("", "Arrêter", "Ctrl+Alt+R", "video", Chip.Make(255, 0xD9, 0x2D, 0x34)));
            recording.Visibility = Visibility.Collapsed;

            status.Margin = new Thickness(10, 5, 10, 4);
            status.TextWrapping = TextWrapping.Wrap; status.MaxWidth = 640;
            status.HorizontalAlignment = HorizontalAlignment.Left;
            status.Visibility = Visibility.Collapsed;
            status.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (statusClick != null) { e.Handled = true; statusClick(); }
            };
            render.Margin = new Thickness(10, 5, 10, 4);
            render.Visibility = Visibility.Collapsed;
            statusTimer.Tick += delegate { statusTimer.Stop(); status.Visibility = Visibility.Collapsed; };

            StackPanel all = new StackPanel();
            all.Children.Add(idle); all.Children.Add(recording); all.Children.Add(settings); all.Children.Add(render); all.Children.Add(status);
            Border box = new Border();
            box.Background = Chip.Make(0xF5, 0x18, 0x1A, 0x1F);
            box.BorderBrush = Chip.Make(0x40, 0xFF, 0xFF, 0xFF);
            box.BorderThickness = new Thickness(1);
            box.CornerRadius = new CornerRadius(11);
            box.Padding = new Thickness(5);
            box.Child = all;
            box.MouseLeftButtonDown += delegate
            {
                DragMove();
                if (Moved != null) Moved();
            };
            Content = box;
        }

        public void ShowSize(RectI r) { size.Text = r.W + " × " + r.H; }

        public void SetRecording(bool on)
        {
            idle.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
            recording.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            if (on) { settings.Visibility = Visibility.Collapsed; status.Visibility = Visibility.Collapsed; }
        }

        public void ShowClock(string text, bool dotOn) { clock.Text = text; dot.Opacity = dotOn ? 1 : 0.25; }

        /// <summary>Avancement du rendu en arrière-plan ; null pour l'effacer.</summary>
        public void ShowRender(string text)
        {
            render.Text = text ?? "";
            render.Visibility = text == null ? Visibility.Collapsed : Visibility.Visible;
        }

        public void Say(string message, double seconds, Action onClick)
        {
            statusClick = onClick;
            status.Text = message;
            status.Cursor = onClick == null ? null : Cursors.Hand;
            status.TextDecorations = onClick == null ? null : TextDecorations.Underline;
            status.Visibility = Visibility.Visible;
            statusTimer.Stop();
            statusTimer.Interval = TimeSpan.FromSeconds(seconds);
            statusTimer.Start();
        }
    }
}
