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
    }

    /// <summary>Image par ffmpeg, son par WASAPI, puis assemblage synchronisé à l'arrêt.</summary>
    public class Recorder
    {
        public static string Ffmpeg;
        static string encoder;
        static readonly object probeLock = new object();

        readonly RecordOptions o;
        readonly string output, video;
        readonly List<AudioRecorder> audio = new List<AudioRecorder>();
        readonly StringBuilder log = new StringBuilder();
        Process proc;
        double firstFrameMicros;

        /// <summary>Première image reçue : l'enregistrement tourne vraiment.</summary>
        public bool Running { get { return firstFrameMicros > 0; } }
        public bool Dead { get { return proc.HasExited; } }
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

        static string LastLine(StringBuilder sb)
        {
            lock (sb)
            {
                string[] l = sb.ToString().Trim().Split('\n');
                return l[l.Length - 1].Trim();
            }
        }

        /// <summary>Encodeur de la carte graphique s'il marche (bien plus léger), sinon le processeur.</summary>
        public static string Encoder()
        {
            lock (probeLock)
            {
                if (encoder != null) return encoder;
                string[] candidates = {
                    "h264_nvenc -preset p4 -rc vbr -cq 19 -b:v 0",
                    "h264_qsv -preset veryfast -global_quality 19",
                    "h264_amf -quality balanced -rc cqp -qp_i 19 -qp_p 21" };
                foreach (string c in candidates)
                    if (RunToEnd("-v error -f lavfi -i color=red:s=640x360:r=30 -frames:v 10 -pix_fmt nv12 -c:v " + c + " -f null -") == null)
                        return encoder = c;
                return encoder = "libx264 -preset veryfast -crf 18";
            }
        }

        public void Start()
        {
            string enc = Encoder();
            if (o.SystemSound && !o.Gif) audio.Add(new AudioRecorder(true, output + ".pc.tmp.raw"));
            if (o.Mic && !o.Gif) audio.Add(new AudioRecorder(false, output + ".mic.tmp.raw"));
            foreach (AudioRecorder a in audio) a.Start();

            RectI r = o.Region, s = o.Screen;
            string scale = o.OutW == r.W && o.OutH == r.H ? "" : "w=" + o.OutW + ":h=" + o.OutH + ":flags=bicubic:";
            string filter =
                "gfxcapture=hmonitor=" + (ulong)o.Monitor.ToInt64() + ":max_framerate=" + o.Fps +
                ":capture_cursor=" + (o.Mouse ? 1 : 0) +
                ":crop_left=" + (r.X - s.X) + ":crop_top=" + (r.Y - s.Y) +
                ":crop_right=" + (s.Right - r.Right) + ":crop_bottom=" + (s.Bottom - r.Bottom) +
                ",setpts='PTS-STARTPTS+0*if(eq(N,0),print(RTCTIME,32),0)'" + // heure exacte de la 1re image
                ",fps=" + o.Fps + ",hwdownload,format=bgra,scale=" + scale +
                "out_color_matrix=bt709:out_range=tv,setsar=1,format=nv12[v]";
            string args = "-y -hide_banner -nostats -loglevel info -filter_complex \"" + filter + "\" -map [v] -c:v " + enc +
                " -g " + o.Fps * 2 + " -colorspace bt709 -color_primaries bt709 -color_trc bt709 -color_range tv -flush_packets 1 -cluster_time_limit 500 \"" + video + "\"";
            proc = Launch(args, log, delegate(string line)
            {
                if (firstFrameMicros > 0) return;
                Match m = Regex.Match(line, @"\b(1\d{15})\.\d+");
                if (m.Success) firstFrameMicros = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            });
        }

        /// <summary>Arrête et assemble. Renvoie null si tout va bien, sinon l'erreur.</summary>
        public string Stop()
        {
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
            string err = o.Gif ? MakeGif() : Mux();
            if (err != null) return err + " La prise est gardée dans " + Path.GetFileName(video) + ".";
            Clean();
            return null;
        }

        string MakeGif()
        {
            // Un GIF large devient énorme : 720 px et 15 images/s au maximum.
            return RunToEnd("-y -v error -i \"" + video + "\" -filter_complex \"fps=15,scale='min(720,iw)':-2:flags=lanczos,split[a][b];" +
                "[a]palettegen=stats_mode=diff[p];[b][p]paletteuse=dither=bayer:bayer_scale=4\" \"" + output + "\"");
        }

        string Mux()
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
            string map = " -map 0:v";
            if (tracks == 1) map += " -map 1:a";
            if (tracks == 2)
                map = " -filter_complex \"[1:a][2:a]amix=inputs=2:normalize=0,alimiter=limit=0.97:level=0[a]\"" + map + " -map [a]";
            if (tracks > 0) map += " -c:a aac -b:a 192k -shortest";
            return RunToEnd(inputs + map + " -c:v copy -movflags +faststart \"" + output + "\"");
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
