using System;
using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace CadreCapture
{
    /// <summary>Fiche en bas à droite après chaque capture : aperçu, nom, dossier, et de quoi la retrouver.</summary>
    public class ResultCard : Window
    {
        static ResultCard current;
        readonly DispatcherTimer timer = new DispatcherTimer();
        readonly RectI work;
        readonly double scale;

        public static void Reveal(string file) { Process.Start("explorer.exe", "/select,\"" + file + "\""); }

        public static void Present(string file, string title, IntPtr monitor)
        {
            if (current != null) current.Close();
            current = new ResultCard(file, title, monitor);
            current.Show();
        }

        static TextBlock Line(string s, double size, Brush color)
        {
            TextBlock t = new TextBlock();
            t.Text = s; t.FontSize = size; t.Foreground = color;
            t.FontFamily = new FontFamily("Segoe UI Semibold");
            t.TextTrimming = TextTrimming.CharacterEllipsis;
            t.Margin = new Thickness(0, 0, 0, 2);
            return t;
        }

        ResultCard(string file, string title, IntPtr monitor)
        {
            work = Native.MonitorBounds(monitor, true);
            scale = Native.MonitorScale(monitor);
            Title = "CadreCapture - fiche";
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

            Brush gray = Chip.Make(255, 0xB8, 0xBD, 0xC7);
            Image image = new Image();
            image.MaxWidth = 150; image.MaxHeight = 130;
            Border thumb = new Border();
            thumb.Width = 150; thumb.Height = 130;
            thumb.Background = Chip.Make(255, 0x0E, 0x0F, 0x12);
            thumb.CornerRadius = new CornerRadius(7);
            thumb.Cursor = Cursors.Hand;
            thumb.Child = image;
            // Clic : ouvrir. Glisser : déposer dans une application.
            Point press = new Point();
            bool down = false;
            thumb.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { down = true; press = e.GetPosition(this); };
            thumb.MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (!down || e.LeftButton != MouseButtonState.Pressed || !FileDrag.Far(press, e.GetPosition(this))) return;
                down = false;
                timer.Stop();
                if (FileDrag.Start(thumb, new string[] { file }, image.Source, null)) Close();
                else timer.Start();
            };
            thumb.MouseLeftButtonUp += delegate { if (down) Process.Start(file); down = false; };

            StackPanel text = new StackPanel();
            text.Width = 290; text.Margin = new Thickness(14, 2, 0, 0);
            DockPanel head = new DockPanel();
            Chip close = new Chip("", null, null);
            close.Click += Close;
            DockPanel.SetDock(close, Dock.Right);
            head.Children.Add(close);
            TextBlock h = Line(title, 15, Brushes.White);
            h.VerticalAlignment = VerticalAlignment.Center;
            head.Children.Add(h);
            text.Children.Add(head);
            text.Children.Add(Line(Path.GetFileName(file), 12.5, gray));
            string folder = Path.GetDirectoryName(file);
            text.Children.Add(Line("Dans : " + Path.GetFileName(Path.GetDirectoryName(folder)) + "  ›  " + Path.GetFileName(folder), 12.5, gray));

            StackPanel buttons = new StackPanel();
            buttons.Orientation = Orientation.Horizontal;
            buttons.Margin = new Thickness(-1, 8, 0, 0);
            Brush strong = Chip.Make(255, 0x3A, 0x3F, 0x49);
            Chip open = new Chip(null, "Ouvrir", null, FrameWindow.Blue);
            open.Click += delegate { Process.Start(file); };
            Chip where = new Chip(null, "Voir le dossier", null, strong);
            where.Click += delegate { Reveal(file); };
            Chip copy = new Chip(null, "Copier", null, strong);
            copy.Click += delegate
            {
                StringCollection c = new StringCollection();
                c.Add(file);
                try { Clipboard.SetFileDropList(c); h.Text = "Copié, colle-le où tu veux"; }
                catch (COMException) { h.Text = "Presse-papiers occupé, réessaie"; }
            };
            buttons.Children.Add(open); buttons.Children.Add(where); buttons.Children.Add(copy);
            text.Children.Add(buttons);

            StackPanel row = new StackPanel();
            row.Orientation = Orientation.Horizontal;
            row.Children.Add(thumb); row.Children.Add(text);
            Border box = new Border();
            box.Background = Chip.Make(0xFA, 0x18, 0x1A, 0x1F);
            box.BorderBrush = FrameWindow.Blue;
            box.BorderThickness = new Thickness(1);
            box.CornerRadius = new CornerRadius(12);
            box.Padding = new Thickness(10);
            box.Child = row;
            Content = box;

            Native.MakeOverlay(this, true);
            Native.Move(this, work.Right, work.Bottom); // hors de vue jusqu'à ce que sa taille soit connue
            SizeChanged += delegate { Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(Dock_)); };
            timer.Interval = TimeSpan.FromSeconds(12);
            timer.Tick += delegate { Close(); };
            timer.Start();
            MouseEnter += delegate { timer.Stop(); };
            MouseLeave += delegate { timer.Start(); };
            Closed += delegate { timer.Stop(); if (current == this) current = null; };
            LoadThumbnail(file, image);
        }

        void Dock_()
        {
            if (!IsLoaded) return;
            RectI r = Native.WindowRect(this);
            int gap = (int)(16 * scale);
            Native.Move(this, work.Right - r.W - gap, work.Bottom - r.H - gap);
        }

        static async void LoadThumbnail(string file, Image target) { target.Source = await Thumbs.Load(file); }
    }
}
