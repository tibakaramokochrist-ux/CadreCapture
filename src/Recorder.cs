using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace CadreCapture
{
    public class RecordOptions
    {
        public RectI Region, Screen;
        public IntPtr Monitor;
        public int OutW, OutH, Fps;
        public bool Mouse, SystemSound, Mic, Gif;
        public string Render = "rapide"; // rapide, haute, montage
        public bool High { get { return Render != "rapide"; } }
    }

    /// <summary>
    /// Image par ffmpeg, son par WASAPI. En rapide, l'image est compressée en direct. En haute qualité, on garde
    /// d'abord une copie presque parfaite de l'écran, puis le rendu soigné se fait après l'arrêt.
    /// </summary>
    public class Recorder
    {
        public static string Ffmpeg;
        static readonly Dictionary<string, string> encoders = new Dictionary<string, string>();
        static readonly object probeLock = new object();

        readonly RecordOptions o;
        readonly string output, video;
        readonly List<AudioRecorder> audio = new List<AudioRecorder>();
        readonly StringBuilder log = new StringBuilder();
        Process proc;
        double firstFrameMicros, seconds;

        /// <summary>Première image reçue : l'enregistrement tourne vraiment.</summary>
        public bool Running { get { return firstFrameMicros > 0; } }
        public bool Dead { get { return proc.HasExited; } }
        public bool High { get { return o.High; } }
        public string Warning;

        public Recorder(RecordOptions o, string output)
        {
            this.o = o;
            this.output = output;
            video = output + ".tmp.mkv";
        }

        public static string FindFfmpeg()
        {
            List<string> dirs = new List<string>();
            dirs.Add(AppDomain.CurrentDomain.BaseDirectory);
            dirs.AddRange((Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'));
            string winget = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft\\WinGet");
            dirs.Add(Path.Combine(winget, "Links"));
            foreach (string d in dirs)
            {
                try
                {
                    string f = Path.Combine(d.Trim().Trim('"'), "ffmpeg.exe");
                    if (d.Trim() != "" && File.Exists(f)) return f;
                }
                catch (ArgumentException) { }
            }
            try
            {
                foreach (string d in Directory.GetDirectories(Path.Combine(winget, "Packages"), "Gyan.FFmpeg*"))
                    foreach (string f in Directory.GetFiles(d, "ffmpeg.exe", SearchOption.AllDirectories)) return f;
            }
            catch (IOException) { }
            return null;
        }

        static Process Launch(string args, StringBuilder log, Action<string> onLine)
        {
            ProcessStartInfo i = new ProcessStartInfo(Ffmpeg, args);
            i.UseShellExecute = false; i.CreateNoWindow = true;
            i.RedirectStandardError = true; i.RedirectStandardInput = true;
            i.StandardErrorEncoding = Encoding.UTF8;
            Process p = new Process();
            p.StartInfo = i;
            p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e)
            {
                if (e.Data == null) return;
                lock (log) { if (log.Length < 200000) log.AppendLine(e.Data); }
                if (onLine != null) onLine(e.Data);
            };
            p.Start();
            p.BeginErrorReadLine();
            return p;
        }

        static string RunToEnd(string args)
        {
            StringBuilder sb = new StringBuilder();
            using (Process p = Launch(args, sb, null))
            {
                p.StandardInput.Close();
                p.WaitForExit();
                return p.ExitCode == 0 ? null : "ffmpeg : " + LastLine(sb);
            }
        }

        /// <summary>Rendu long : passe après les autres programmes et annonce son avancée, de 0 à 1.</summary>
        string RunRender(string args, Action<double> progress)
        {
            StringBuilder sb = new StringBuilder();
            using (Process p = Launch("-nostats -progress pipe:2 " + args, sb, delegate(string line)
            {
                long us;
                if (progress != null && seconds > 0 && line.StartsWith("out_time_us=") && long.TryParse(line.Substring(12), out us))
                    progress(Math.Max(0, Math.Min(1, us / 1e6 / seconds)));
            }))
            {
                try { p.PriorityClass = ProcessPriorityClass.BelowNormal; }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
                p.StandardInput.Close();
                p.WaitForExit();
                return p.ExitCode == 0 ? null : "ffmpeg : " + LastLine(sb);
            }
        }

        static string LastLine(StringBuilder sb)
        {
            lock (sb)
            {
                string[] l = sb.ToString().Trim().Split('\n');
                for (int i = l.Length - 1; i >= 0; i--) // sans les lignes d'avancement
                    if (!Regex.IsMatch(l[i], @"^\w+=")) return l[i].Trim();
                return "";
            }
        }

        const string Software = "nv12|libx264 -preset fast -crf 12";
        const string Lossless = "bgr0|libx264rgb -preset ultrafast -qp 0";

        /// <summary>
        /// Premier encodeur qui marche sur ce PC, sous la forme "format de pixel|options" : la carte graphique si
        /// possible (bien plus légère), sinon le processeur. usage : rapide (en direct), copie (en direct, presque
        /// parfaite, couleurs complètes), haute (rendu final).
        /// </summary>
        public static string Encoder(string usage)
        {
            string[] candidates =
                usage == "copie" ? new string[] {
                    "yuv444p|hevc_nvenc -profile:v rext -preset p2 -rc constqp -qp 8",
                    "vuyx|hevc_qsv -low_power 1 -preset veryfast -global_quality 6",
                    Lossless } :
                usage == "haute" ? new string[] {
                    "nv12|h264_nvenc -preset p6 -rc vbr -cq 12 -b:v 0",
                    "nv12|h264_qsv -preset medium -global_quality 10",
                    "nv12|h264_amf -quality quality -rc cqp -qp_i 10 -qp_p 12",
                    Software } :
                new string[] {
                    "nv12|h264_nvenc -preset p4 -rc vbr -cq 19 -b:v 0",
                    "nv12|h264_qsv -preset veryfast -global_quality 19",
                    "nv12|h264_amf -quality balanced -rc cqp -qp_i 19 -qp_p 21",
                    "nv12|libx264 -preset veryfast -crf 18" };
            lock (probeLock)
            {
                string found;
                if (encoders.TryGetValue(usage, out found)) return found;
                foreach (string c in candidates)
                {
                    string[] f = c.Split('|');
                    found = c;
                    if (c == candidates[candidates.Length - 1] ||
                        RunToEnd("-v error -f lavfi -i color=red:s=640x360:r=30 -frames:v 10 -pix_fmt " + f[0] + " -c:v " + f[1] + " -f null -") == null) break;
                }
                return encoders[usage] = found;
            }
        }

        const string Tags = " -colorspace bt709 -color_primaries bt709 -color_trc bt709 -color_range tv";

        /// <summary>Mise à la taille et couleurs. Sans out_chroma_loc, les couleurs sont décalées d'un demi-pixel.</summary>
        static string Scale(int w, int h, string flags, string pixels)
        {
            return "scale=w=" + w + ":h=" + h + ":flags=" + flags + ":out_color_matrix=bt709:out_range=tv:out_chroma_loc=left,setsar=1,format=" + pixels +
                ",setparams=range=tv:colorspace=bt709:color_primaries=bt709:color_trc=bt709";
        }

        public void Start()
        {
            RectI r = o.Region, s = o.Screen;
            // Les cartes graphiques refusent les très petites images.
            string[] enc = (!o.High ? Encoder("rapide") : Math.Min(r.W, r.H) < 256 ? Lossless : Encoder("copie")).Split('|');
            if (o.SystemSound && !o.Gif) audio.Add(new AudioRecorder(true, output + ".pc.tmp.raw"));
            if (o.Mic && !o.Gif) audio.Add(new AudioRecorder(false, output + ".mic.tmp.raw"));
            foreach (AudioRecorder a in audio) a.Start();

            string pixels = !o.High ? Scale(o.OutW, o.OutH, "bicubic+accurate_rnd", enc[0])
                : enc[0] == "bgr0" ? "format=bgr0" : Scale(r.W, r.H, "accurate_rnd", enc[0]);
            string filter =
                "gfxcapture=hmonitor=" + (ulong)o.Monitor.ToInt64() + ":max_framerate=" + o.Fps +
                ":capture_cursor=" + (o.Mouse ? 1 : 0) +
                ":crop_left=" + (r.X - s.X) + ":crop_top=" + (r.Y - s.Y) +
                ":crop_right=" + (s.Right - r.Right) + ":crop_bottom=" + (s.Bottom - r.Bottom) +
                ",setpts='PTS-STARTPTS+0*if(eq(N,0),print(RTCTIME,32),0)'" + // heure exacte de la 1re image
                ",fps=" + o.Fps + ",hwdownload,format=bgra," + pixels + "[v]";
            string args = "-y -hide_banner -nostats -loglevel info -filter_complex \"" + filter + "\" -map [v] -c:v " + enc[1] +
                " -g " + o.Fps * 2 + (enc[0] == "bgr0" ? "" : Tags) + " -flush_packets 1 -cluster_time_limit 500 \"" + video + "\"";
            proc = Launch(args, log, delegate(string line)
            {
                if (firstFrameMicros > 0) return;
                Match m = Regex.Match(line, @"\b(1\d{15})\.\d+");
                if (m.Success) firstFrameMicros = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            });
        }

        /// <summary>Arrête la capture. Renvoie null si tout va bien, sinon l'erreur.</summary>
        public string Stop()
        {
            if (firstFrameMicros > 0) seconds = (Native.UnixMicros() - firstFrameMicros) / 1e6;
            try { proc.StandardInput.Write("q"); proc.StandardInput.Flush(); }
            catch (IOException) { }
            catch (InvalidOperationException) { }
            foreach (AudioRecorder a in audio) a.Stop();
            if (!proc.WaitForExit(4000))
            {
                // ffmpeg ne répond plus : on le coupe, le .mkv déjà écrit reste lisible.
                try { proc.Kill(); }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
            }
            proc.WaitForExit();
            if (!File.Exists(video) || new FileInfo(video).Length < 500 || firstFrameMicros == 0)
            {
                Clean();
                return "La capture n'a pas démarré. " + LastLine(log);
            }
            return null;
        }

        /// <summary>Fabrique le fichier final après Stop. Renvoie null si tout va bien, sinon l'erreur.</summary>
        public string Finish(Action<double> progress)
        {
            // Sous un nom provisoire : un fichier à moitié fait ne doit pas apparaître dans la poche.
            string part = output + ".tmp" + Path.GetExtension(output);
            string err = o.Gif ? MakeGif(part, progress) : Assemble(part, o.High ? Encoder("haute") : null, progress);
            if (err != null && o.Render == "haute" && !o.Gif && Encoder("haute") != Software)
                err = Assemble(part, Software, progress); // la carte graphique a refusé : le processeur sait tout faire
            if (err == null)
            {
                try { File.Move(part, output); }
                catch (IOException e) { err = e.Message; }
                catch (UnauthorizedAccessException e) { err = e.Message; }
            }
            if (err != null) Delete(part);
            if (err != null) return err + " La prise est gardée dans " + Path.GetFileName(video) + ".";
            Clean();
            return null;
        }

        string MakeGif(string part, Action<double> progress)
        {
            // Un GIF large devient énorme : 720 px et 15 images/s au maximum, 1080 px et 25 images/s en haute qualité.
            return RunRender("-y -v error -i \"" + video + "\" -filter_complex \"fps=" + (o.High ? 25 : 15) +
                ",scale=" + Math.Min(o.High ? 1080 : 720, o.OutW) + ":-2:flags=lanczos,split[a][b];" +
                "[a]palettegen=stats_mode=diff[p];[b][p]paletteuse=dither=" + (o.High ? "sierra2_4a" : "bayer:bayer_scale=4") + "\" \"" + part + "\"", progress);
        }

        /// <summary>Ajoute le son à l'image. encoder : null pour garder l'image telle quelle.</summary>
        string Assemble(string part, string encoder, Action<double> progress)
        {
            StringBuilder inputs = new StringBuilder("-y -v error -i \"" + video + "\"");
            int tracks = 0;
            foreach (AudioRecorder a in audio)
            {
                if (a.Error != null || !File.Exists(a.File) || new FileInfo(a.File).Length == 0)
                {
                    Warning = "Son indisponible : " + (a.Error ?? "aucune donnée");
                    continue;
                }
                double late = (firstFrameMicros - a.StartMicros) / 1e6; // le son démarre avant l'image
                inputs.Append(" -f s16le -ar 48000 -ac 2 -ss " + Math.Max(0, late).ToString("0.######", CultureInfo.InvariantCulture) +
                    " -i \"" + a.File + "\"");
                tracks++;
            }
            bool montage = o.Render == "montage";
            string filter = "", picture = " -map 0:v -c:v copy", sound = "";
            if (encoder != null)
            {
                string[] e = montage ? new string[] { "yuv422p10le", "prores_aw -profile:v 3 -vendor apl0" } : encoder.Split('|');
                filter = "[0:v]" + Scale(o.OutW, o.OutH, "lanczos+accurate_rnd+full_chroma_int+full_chroma_inp", e[0]) + "[v]";
                picture = " -map [v] -c:v " + e[1] + (montage ? "" : " -g " + o.Fps * 2) + Tags;
            }
            if (tracks == 1) sound = " -map 1:a";
            if (tracks == 2)
            {
                filter += (filter == "" ? "" : ";") + "[1:a][2:a]amix=inputs=2:normalize=0,alimiter=limit=0.97:level=0[a]";
                sound = " -map [a]";
            }
            if (tracks > 0) sound += (montage ? " -c:a pcm_s24le" : " -c:a aac -b:a " + (o.High ? "320k" : "192k")) + " -shortest";
            return RunRender(inputs + (filter == "" ? "" : " -filter_complex \"" + filter + "\"") + picture + sound +
                " -movflags +faststart \"" + part + "\"", progress);
        }

        void Clean()
        {
            foreach (AudioRecorder a in audio) Delete(a.File);
            Delete(video);
        }

        /// <summary>Première image d'une vidéo, pour l'aperçu.</summary>
        public static string Thumbnail(string file, string jpg)
        {
            return RunToEnd("-y -v error -i \"" + file + "\" -frames:v 1 -vf scale=-2:260 -update 1 \"" + jpg + "\"");
        }

        public static void Delete(string f)
        {
            try { File.Delete(f); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
