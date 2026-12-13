using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.VisualBasic.FileIO;

namespace CadreCapture
{
    /// <summary>
    /// La poche : une languette au bord droit de l'écran. Elle se déplie sur les dernières captures,
    /// que l'on glisse dans n'importe quelle application, et se replie toute seule.
    /// </summary>
    public class Pocket : Window
    {
        const double TabWidth = 26, TabHeight = 92, PanelWidth = 344, PanelMax = 640;
        const int MaxItems = 60;

        class Item
        {
            public string File;
            public Border Box;
            public Image Picture;
        }

        readonly Settings cfg;
        readonly List<Item> items = new List<Item>();
        readonly HashSet<string> selected = new HashSet<string>();
        readonly HashSet<string> seen = new HashSet<string>();
        readonly WrapPanel grid = new WrapPanel();
        readonly TextBlock hint = new TextBlock(), badge = new TextBlock(), arrow = new TextBlock(), empty = new TextBlock();
        readonly Border tab = new Border(), panel = new Border(), badgeBox = new Border();
        readonly TranslateTransform slide = new TranslateTransform(PanelWidth, 0);
        readonly DispatcherTimer refresh = new DispatcherTimer(), leave = new DispatcherTimer();
        readonly Dictionary<string, Chip> filters = new Dictionary<string, Chip>();
        FileSystemWatcher watcher;
        string filter = "Tout";
        bool open, dragging, first = true;
        int generation;
        Point press;
        Item pressed;
        double tabPress = double.NaN, tabStart;
        bool tabMoved;

        public bool IsOpen { get { return open; } }

        public Pocket(Settings cfg)
        {
            this.cfg = cfg;
            Title = "CadreCapture - poche";
            WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true; Background = null; Topmost = true;
            ShowInTaskbar = false; ShowActivated = false;
            WindowStartupLocation = WindowStartupLocation.Manual;
            UseLayoutRounding = true;
            Build();
            Native.MakeOverlay(this, true);
            refresh.Interval = TimeSpan.FromMilliseconds(400);
            refresh.Tick += delegate { refresh.Stop(); Reload(); };
            leave.Interval = TimeSpan.FromSeconds(2.5);
            leave.Tick += delegate { leave.Stop(); if (!IsMouseOver && !dragging) Fold(); };
            MouseEnter += delegate { leave.Stop(); };
            MouseLeave += delegate { if (open) { leave.Stop(); leave.Start(); } };
            SizeChanged += delegate { Arrange_(); };
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += delegate { Dispatcher.BeginInvoke(new Action(Place)); };
        }

        /// <summary>Affiche la languette et surveille le dossier des captures.</summary>
        public void Start()
        {
            Place();
            Show();
            Place();
            Watch();
        }

        public void Watch()
        {
            if (watcher != null) watcher.Dispose();
            watcher = new FileSystemWatcher(cfg.Ready());
            FileSystemEventHandler changed = delegate { Dispatcher.BeginInvoke(new Action(delegate { refresh.Stop(); refresh.Start(); })); };
            watcher.Created += changed; watcher.Deleted += changed; watcher.Changed += changed;
            watcher.Renamed += delegate { changed(null, null); };
            watcher.EnableRaisingEvents = true;
            first = true;
            Reload();
        }

        void Place()
        {
            IntPtr m = Native.MonitorAt(0, 0); // écran principal
            RectI w = Native.MonitorBounds(m, true);
            int width = (int)Math.Ceiling((TabWidth + PanelWidth) * Native.MonitorScale(m));
            Native.Place(this, new RectI(w.Right - width, w.Y, width, w.H));
        }

        static TextBlock Dress(TextBlock t, string s, double size, Brush color)
        {
            t.Text = s; t.FontSize = size; t.Foreground = color;
            t.FontFamily = new FontFamily("Segoe UI Semibold");
            t.VerticalAlignment = VerticalAlignment.Center;
            return t;
        }

        void Build()
        {
            Brush dark = Chip.Make(0xFA, 0x18, 0x1A, 0x1F), edge = Chip.Make(0x40, 0xFF, 0xFF, 0xFF), gray = Chip.Make(255, 0xB8, 0xBD, 0xC7);

            // Languette
            Dress(arrow, "", 13, Brushes.White);
            arrow.FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
            TextBlock icon = Dress(new TextBlock(), "", 15, Brushes.White);
            icon.FontFamily = arrow.FontFamily;
            Dress(badge, "", 11, Brushes.White);
            badge.HorizontalAlignment = HorizontalAlignment.Center;
            badgeBox.Background = FrameWindow.Blue; badgeBox.CornerRadius = new CornerRadius(8);
            badgeBox.MinWidth = 17; badgeBox.Height = 17; badgeBox.Child = badge; badgeBox.Visibility = Visibility.Collapsed;
            StackPanel inTab = new StackPanel();
            inTab.VerticalAlignment = VerticalAlignment.Center; inTab.HorizontalAlignment = HorizontalAlignment.Center;
            arrow.Margin = new Thickness(0, 8, 0, 0); badgeBox.Margin = new Thickness(0, 6, 0, 0);
            arrow.HorizontalAlignment = HorizontalAlignment.Center;
            inTab.Children.Add(icon); inTab.Children.Add(badgeBox); inTab.Children.Add(arrow);
            tab.Width = TabWidth; tab.Height = TabHeight; tab.Child = inTab;
            tab.Background = dark; tab.BorderBrush = FrameWindow.Blue; tab.BorderThickness = new Thickness(1, 1, 0, 1);
            tab.CornerRadius = new CornerRadius(10, 0, 0, 10);
            tab.HorizontalAlignment = HorizontalAlignment.Left; tab.VerticalAlignment = VerticalAlignment.Top;
            tab.Cursor = Cursors.Hand;
            tab.MouseLeftButtonDown += delegate { tabPress = Native.Cursor().Y; tabStart = tab.Margin.Top; tabMoved = false; tab.CaptureMouse(); };
            tab.MouseMove += delegate
            {
                if (double.IsNaN(tabPress) || !tab.IsMouseCaptured) return;
                double dy = (Native.Cursor().Y - tabPress) / VisualTreeHelper.GetDpi(this).DpiScaleY;
                if (Math.Abs(dy) > 5) tabMoved = true;
                if (!tabMoved) return;
                cfg.SetQuiet("poche", (Math.Max(0, tabStart + dy) / Math.Max(1, ActualHeight - TabHeight)).ToString(CultureInfo.InvariantCulture));
                Arrange_();
            };
            tab.MouseLeftButtonUp += delegate
            {
                tab.ReleaseMouseCapture();
                tabPress = double.NaN;
                if (tabMoved) cfg.Set("poche", cfg.Get("poche", "0.45")); else Toggle();
            };

            // Tiroir
            DockPanel inside = new DockPanel();
            DockPanel head = new DockPanel();
            head.Margin = new Thickness(6, 2, 0, 8);
            Chip close = new Chip("", null, null);
            close.Click += Fold;
            DockPanel.SetDock(close, Dock.Right);
            head.Children.Add(close);
            StackPanel tabs = new StackPanel();
            tabs.Orientation = Orientation.Horizontal;
            foreach (string f in new string[] { "Tout", "Vidéos", "Photos" })
            {
                string name = f;
                Chip c = new Chip(null, f, null);
                c.Selected = f == filter;
                c.Click += delegate
                {
                    filter = name;
                    foreach (KeyValuePair<string, Chip> o in filters) o.Value.Selected = o.Key == name;
                    Reload();
                };
                filters[f] = c;
                tabs.Children.Add(c);
            }
            head.Children.Add(tabs);
            DockPanel.SetDock(head, Dock.Top);
            inside.Children.Add(head);

            DockPanel foot = new DockPanel();
            foot.Margin = new Thickness(6, 8, 0, 0);
            StackPanel actions = new StackPanel();
            actions.Orientation = Orientation.Horizontal;
            Chip copy = new Chip("", null, "Copier la sélection");
            copy.Click += CopySelection;
            Chip bin = new Chip("", null, "Mettre la sélection à la corbeille");
            bin.Click += BinSelection;
            Chip dir = new Chip("", null, "Ouvrir le dossier");
            dir.Click += delegate { Process.Start("explorer.exe", "\"" + cfg.Ready() + "\""); };
            actions.Children.Add(copy); actions.Children.Add(bin); actions.Children.Add(dir);
            DockPanel.SetDock(actions, Dock.Right);
            foot.Children.Add(actions);
            Dress(hint, "", 12, gray);
            hint.TextWrapping = TextWrapping.Wrap;
            foot.Children.Add(hint);
            DockPanel.SetDock(foot, Dock.Bottom);
            inside.Children.Add(foot);

            Dress(empty, "Tes photos et vidéos arriveront ici.", 13, gray);
            empty.HorizontalAlignment = HorizontalAlignment.Center;
            ScrollViewer scroll = new ScrollViewer();
            scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
            scroll.Content = grid;
            Grid middle = new Grid();
            middle.Children.Add(scroll); middle.Children.Add(empty);
            inside.Children.Add(middle);

            panel.Visibility = Visibility.Hidden;
            panel.Width = PanelWidth; panel.Child = inside; panel.Padding = new Thickness(8);
            panel.Background = dark; panel.BorderBrush = edge; panel.BorderThickness = new Thickness(1, 1, 0, 1);
            panel.CornerRadius = new CornerRadius(12, 0, 0, 12);
            panel.HorizontalAlignment = HorizontalAlignment.Left; panel.VerticalAlignment = VerticalAlignment.Top;

            Grid root = new Grid();
            root.ClipToBounds = true;
            root.RenderTransform = slide;
            root.Children.Add(panel); root.Children.Add(tab);
            Content = root;
        }

        /// <summary>Place la languette à sa hauteur, et le tiroir en face sans sortir de l'écran.</summary>
        void Arrange_()
        {
            double h = ActualHeight, y;
            if (h < TabHeight) return;
            if (!double.TryParse(cfg.Get("poche", "0.45"), NumberStyles.Float, CultureInfo.InvariantCulture, out y)) y = 0.45;
            y = Math.Max(0, Math.Min(1, y)) * (h - TabHeight);
            tab.Margin = new Thickness(0, y, 0, 0);
            panel.Height = Math.Min(PanelMax, h - 24);
            double top = Math.Max(12, Math.Min(h - 12 - panel.Height, y + TabHeight / 2 - panel.Height / 2));
            panel.Margin = new Thickness(TabWidth, top, 0, 0);
        }

        public void Toggle() { if (open) Fold(); else Unfold(); }

        public void Unfold()
        {
            if (open) return;
            open = true;
            Native.Place(this, Native.WindowRect(this)); // repasse au-dessus des autres
            foreach (Item i in items) seen.Add(i.File);
            UpdateBadge();
            Slide(0);
            leave.Stop(); leave.Interval = TimeSpan.FromSeconds(IsMouseOver ? 2.5 : 6); leave.Start();
        }

        public void Fold()
        {
            if (!open) return;
            open = false;
            leave.Stop(); leave.Interval = TimeSpan.FromSeconds(2.5);
            Slide(PanelWidth);
        }

        void Slide(double to)
        {
            arrow.Text = to == 0 ? "" : "";
            DoubleAnimation a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(190));
            a.EasingFunction = new CubicEase();
            // Repliée, seule la languette reste : le tiroir ne doit laisser aucun trait au bord de l'écran.
            panel.Visibility = Visibility.Visible;
            a.Completed += delegate { if (!open) panel.Visibility = Visibility.Hidden; };
            slide.BeginAnimation(TranslateTransform.XProperty, a);
        }

        List<string> Files()
        {
            List<FileInfo> all = new List<FileInfo>();
            DirectoryInfo d = new DirectoryInfo(cfg.Folder);
            if (d.Exists)
                foreach (FileInfo f in d.GetFiles())
                {
                    string e = f.Extension.ToLowerInvariant();
                    bool video = e == ".mp4" || e == ".mov" || e == ".gif", photo = e == ".png" || e == ".jpg";
                    if (f.Name.Contains(".tmp.") || !(video || photo)) continue;
                    if (filter == "Vidéos" && !video || filter == "Photos" && !photo) continue;
                    all.Add(f);
                }
            all.Sort(delegate(FileInfo a, FileInfo b) { return b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc); });
            List<string> names = new List<string>();
            for (int i = 0; i < all.Count && i < MaxItems; i++) names.Add(all[i].FullName);
            return names;
        }

        async void Reload()
        {
            int mine = ++generation;
            List<string> files;
            try { files = Files(); }
            catch (IOException) { return; }
            catch (UnauthorizedAccessException) { return; }
            items.Clear(); grid.Children.Clear();
            selected.RemoveWhere(delegate(string f) { return !files.Contains(f); });
            foreach (string f in files)
            {
                if (first || open) seen.Add(f);
                Item i = MakeItem(f);
                items.Add(i);
                grid.Children.Add(i.Box);
            }
            first = false;
            empty.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            UpdateHint(); UpdateBadge();
            foreach (Item i in items.ToArray())
            {
                ImageSource s = await Thumbs.Load(i.File);
                if (mine != generation) return;
                i.Picture.Source = s;
            }
        }

        Item MakeItem(string file)
        {
            Item it = new Item();
            it.File = file;
            it.Picture = new Image();
            it.Picture.Height = 92; it.Picture.MaxWidth = 144;
            Grid g = new Grid();
            g.Height = 92;
            g.Children.Add(it.Picture);
            if (Thumbs.IsVideo(file))
            {
                Border play = new Border();
                play.Width = play.Height = 30; play.CornerRadius = new CornerRadius(15);
                play.Background = Chip.Make(0xB0, 0, 0, 0);
                TextBlock p = Dress(new TextBlock(), file.EndsWith(".gif") ? "GIF" : "", file.EndsWith(".gif") ? 10 : 13, Brushes.White);
                if (!file.EndsWith(".gif")) p.FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
                p.HorizontalAlignment = HorizontalAlignment.Center;
                play.Child = p;
                g.Children.Add(play);
            }
            StackPanel s = new StackPanel();
            s.Children.Add(g);
            TextBlock when = Dress(new TextBlock(), File.GetLastWriteTime(file).ToString("dd/MM  HH:mm"), 11.5, Chip.Make(255, 0xB8, 0xBD, 0xC7));
            when.HorizontalAlignment = HorizontalAlignment.Center; when.Margin = new Thickness(0, 4, 0, 3);
            s.Children.Add(when);
            it.Box = new Border();
            it.Box.Width = 152; it.Box.Margin = new Thickness(4); it.Box.Padding = new Thickness(2);
            it.Box.CornerRadius = new CornerRadius(8); it.Box.BorderThickness = new Thickness(2);
            it.Box.Background = Chip.Make(255, 0x0E, 0x0F, 0x12);
            it.Box.Cursor = Cursors.Hand; it.Box.Child = s;
            Paint(it);
            it.Box.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e)
            {
                if (e.ClickCount == 2) { pressed = null; Process.Start(file); return; }
                pressed = it; press = e.GetPosition(this);
            };
            it.Box.MouseMove += delegate(object o, MouseEventArgs e)
            {
                if (pressed != it || e.LeftButton != MouseButtonState.Pressed || !FileDrag.Far(press, e.GetPosition(this))) return;
                pressed = null;
                DragOut(it);
            };
            it.Box.MouseLeftButtonUp += delegate
            {
                if (pressed != it) return;
                pressed = null;
                if (!selected.Remove(file)) selected.Add(file);
                Paint(it); UpdateHint();
            };
            return it;
        }

        void Paint(Item i) { i.Box.BorderBrush = selected.Contains(i.File) ? FrameWindow.Blue : Brushes.Transparent; }

        /// <summary>Fichiers à emporter : toute la sélection si l'on part d'un élément sélectionné.</summary>
        List<string> Load_(Item it)
        {
            List<string> l = new List<string>();
            if (!selected.Contains(it.File)) { l.Add(it.File); return l; }
            foreach (Item i in items) if (selected.Contains(i.File)) l.Add(i.File);
            return l;
        }

        void DragOut(Item it)
        {
            dragging = true;
            RectI me = Native.WindowRect(this);
            double k = VisualTreeHelper.GetDpi(this).DpiScaleX;
            bool dropped = false;
            try
            {
                dropped = FileDrag.Start(it.Box, Load_(it), it.Picture.Source, delegate(POINT c)
                {
                    // Dès que la souris sort du tiroir, il se replie pour libérer l'application derrière.
                    if (c.X < me.X + TabWidth * k) Fold();
                });
            }
            finally { dragging = false; }
            if (!dropped) return;
            foreach (Item i in items) if (selected.Remove(i.File)) Paint(i);
            UpdateHint();
            Fold();
        }

        void UpdateHint()
        {
            hint.Text = selected.Count == 0 ? "Glisse une capture dans ton application. Clique pour en choisir plusieurs."
                : selected.Count == 1 ? "1 choisie" : selected.Count + " choisies, glisse-les ensemble";
        }

        void UpdateBadge()
        {
            int n = 0;
            foreach (Item i in items) if (!seen.Contains(i.File)) n++;
            badge.Text = n > 9 ? "9+" : n.ToString();
            badgeBox.Visibility = n > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        void CopySelection()
        {
            StringCollection c = new StringCollection();
            foreach (string f in selected) c.Add(f);
            if (c.Count == 0) { hint.Text = "Clique d'abord sur une capture."; return; }
            try { Clipboard.SetFileDropList(c); hint.Text = "Copié, colle-le où tu veux"; }
            catch (COMException) { hint.Text = "Presse-papiers occupé, réessaie"; }
        }

        void BinSelection()
        {
            if (selected.Count == 0) { hint.Text = "Clique d'abord sur une capture."; return; }
            foreach (string f in new List<string>(selected))
            {
                try { FileSystem.DeleteFile(f, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin); }
                catch (IOException) { hint.Text = "Fichier utilisé par une autre application"; }
                catch (OperationCanceledException) { }
            }
        }
    }
}
