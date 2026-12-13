using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CadreCapture
{
    /// <summary>Aperçus des captures, gardés en mémoire.</summary>
    public static class Thumbs
    {
        static readonly Dictionary<string, ImageSource> cache = new Dictionary<string, ImageSource>();

        public static bool IsVideo(string file) { return file.EndsWith(".mp4") || file.EndsWith(".mov") || file.EndsWith(".gif"); }

        /// <summary>Renvoie null si l'aperçu n'est pas possible.</summary>
        public static async Task<ImageSource> Load(string file)
        {
            string tmp = null;
            try
            {
                string key = file + "|" + File.GetLastWriteTimeUtc(file).Ticks;
                ImageSource known;
                if (cache.TryGetValue(key, out known)) return known;
                string source = file;
                if (IsVideo(file))
                {
                    tmp = Path.Combine(Path.GetTempPath(), "cadrecapture-" + Guid.NewGuid().ToString("N") + ".jpg");
                    if (Recorder.Ffmpeg == null || await Task.Run<string>(delegate { return Recorder.Thumbnail(file, tmp); }) != null) return null;
                    source = tmp;
                }
                ImageSource image = await Task.Run<ImageSource>(delegate
                {
                    BitmapImage b = new BitmapImage();
                    b.BeginInit();
                    b.CacheOption = BitmapCacheOption.OnLoad;
                    b.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                    b.DecodePixelHeight = 260;
                    b.UriSource = new Uri(source);
                    b.EndInit();
                    b.Freeze();
                    return b;
                });
                cache[key] = image;
                return image;
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (NotSupportedException) { return null; }
            finally { if (tmp != null) Recorder.Delete(tmp); }
        }
    }

    /// <summary>Glisser des fichiers vers une autre application, avec un aperçu sous la souris.</summary>
    public static class FileDrag
    {
        class Ghost : Window
        {
            public Ghost(ImageSource image, int count)
            {
                Title = "CadreCapture - glisser";
                WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
                AllowsTransparency = true; Background = null; Topmost = true;
                ShowInTaskbar = false; ShowActivated = false; IsHitTestVisible = false;
                SizeToContent = SizeToContent.WidthAndHeight;
                WindowStartupLocation = WindowStartupLocation.Manual;
                Image i = new Image();
                i.Source = image; i.MaxWidth = 120; i.MaxHeight = 90;
                Grid g = new Grid();
                g.Children.Add(i);
                if (count > 1 || image == null)
                {
                    TextBlock n = new TextBlock();
                    n.Text = count > 1 ? count + " fichiers" : "Fichier";
                    n.Foreground = Brushes.White; n.Background = FrameWindow.Blue;
                    n.Padding = new Thickness(7, 2, 7, 3); n.FontFamily = new FontFamily("Segoe UI Semibold");
                    n.HorizontalAlignment = HorizontalAlignment.Right; n.VerticalAlignment = VerticalAlignment.Top;
                    g.Children.Add(n);
                }
                Border b = new Border();
                b.BorderBrush = FrameWindow.Blue; b.BorderThickness = new Thickness(2); b.Child = g; b.Opacity = 0.85;
                Content = b;
                Native.MakeOverlay(this, true);
                Native.ClickThrough(this, true); // le fichier doit tomber dans l'application en dessous
            }
        }

        /// <summary>Bloque jusqu'au dépôt. moved est appelé à chaque mouvement de la souris.</summary>
        public static bool Start(UIElement from, IList<string> files, ImageSource image, Action<POINT> moved)
        {
            StringCollection list = new StringCollection();
            foreach (string f in files) if (File.Exists(f)) list.Add(f);
            if (list.Count == 0) return false;
            DataObject data = new DataObject();
            data.SetFileDropList(list);
            Ghost ghost = new Ghost(image, list.Count);
            QueryContinueDragEventHandler follow = delegate
            {
                POINT c = Native.Cursor();
                Native.Move(ghost, c.X + 18, c.Y + 18);
                if (moved != null) moved(c);
            };
            POINT p = Native.Cursor();
            Native.Move(ghost, p.X + 18, p.Y + 18);
            ghost.Show();
            from.QueryContinueDrag += follow;
            try { return DragDrop.DoDragDrop(from, data, DragDropEffects.Copy) != DragDropEffects.None; } // copie : l'original reste dans la poche
            finally { from.QueryContinueDrag -= follow; ghost.Close(); }
        }

        /// <summary>Distance à partir de laquelle un clic devient un glisser.</summary>
        public static bool Far(Point a, Point b)
        {
            return Math.Abs(a.X - b.X) > SystemParameters.MinimumHorizontalDragDistance
                || Math.Abs(a.Y - b.Y) > SystemParameters.MinimumVerticalDragDistance;
        }
    }
}
