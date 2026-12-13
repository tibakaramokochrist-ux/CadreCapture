using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace CadreCapture
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        void EnumAudioEndpoints(int flow, int mask, out IntPtr devices);
        void GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        void Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
    }

    [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioClient
    {
        void Initialize(int share, uint flags, long duration, long period, ref WAVEFORMATEX f, IntPtr session);
        void GetBufferSize(out uint n);
        void GetStreamLatency(out long l);
        void GetCurrentPadding(out uint n);
        void IsFormatSupported(int share, IntPtr f, out IntPtr closest);
        void GetMixFormat(out IntPtr f);
        void GetDevicePeriod(out long def, out long min);
        void Start();
        void Stop();
        void Reset();
        void SetEventHandle(IntPtr h);
        void GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o);
    }

    [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioCaptureClient
    {
        void GetBuffer(out IntPtr data, out uint frames, out uint flags, out ulong devPos, out ulong qpc);
        void ReleaseBuffer(uint frames);
        void GetNextPacketSize(out uint frames);
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    struct WAVEFORMATEX
    {
        public ushort Tag, Channels; public uint Rate, BytesPerSec; public ushort Align, Bits, Extra;
    }

    /// <summary>
    /// Enregistre le son du PC ou du micro en PCM 48 kHz stéréo.
    /// Le début du fichier correspond à StartMicros ; les silences sont comblés d'après l'horloge,
    /// car Windows n'envoie rien quand aucune application ne joue de son.
    /// </summary>
    public class AudioRecorder
    {
        public const int Rate = 48000, Align = 4;
        public readonly string File;
        public double StartMicros;
        public string Error;

        readonly bool loopback;
        readonly ManualResetEvent ready = new ManualResetEvent(false);
        volatile bool stop;
        Thread thread;

        public AudioRecorder(bool loopback, string file) { this.loopback = loopback; File = file; }

        public void Start()
        {
            thread = new Thread(Run);
            thread.IsBackground = true;
            thread.Priority = ThreadPriority.AboveNormal;
            thread.SetApartmentState(ApartmentState.MTA);
            thread.Start();
            ready.WaitOne(3000);
        }

        public void Stop() { stop = true; if (thread != null) thread.Join(3000); }

        static long Qpc100ns()
        {
            return (long)(System.Diagnostics.Stopwatch.GetTimestamp() * (1e7 / System.Diagnostics.Stopwatch.Frequency));
        }

        IAudioClient OpenDevice()
        {
            IMMDevice dev; object o;
            ((IMMDeviceEnumerator)new MMDeviceEnumerator()).GetDefaultAudioEndpoint(loopback ? 0 : 1, 0, out dev);
            Guid iid = typeof(IAudioClient).GUID;
            dev.Activate(ref iid, 23, IntPtr.Zero, out o);
            return (IAudioClient)o;
        }

        void Run()
        {
            IAudioClient client = null;
            try
            {
                object o;
                WAVEFORMATEX f = new WAVEFORMATEX();
                f.Tag = 1; f.Channels = 2; f.Rate = Rate; f.Bits = 16; f.Align = Align; f.BytesPerSec = Rate * Align;
                // AUTOCONVERTPCM | SRC_DEFAULT_QUALITY (| LOOPBACK) : Windows convertit au bon format
                uint mode = 0x88000000u | (loopback ? 0x00020000u : 0u);
                if (loopback) client = AppLoopback.Open();
                if (client != null)
                {
                    try { client.Initialize(0, mode, 5000000, 0, ref f, IntPtr.Zero); }
                    catch (COMException) { client = null; }
                }
                if (client == null)
                {
                    client = OpenDevice();
                    client.Initialize(0, mode, 5000000, 0, ref f, IntPtr.Zero);
                }
                Guid iid = typeof(IAudioCaptureClient).GUID;
                client.GetService(ref iid, out o);
                IAudioCaptureClient cap = (IAudioCaptureClient)o;

                using (FileStream fs = new FileStream(File, FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 16))
                {
                    client.Start();
                    StartMicros = Native.UnixMicros();
                    long t0 = Qpc100ns(), written = 0;
                    ready.Set();
                    byte[] buf = new byte[1 << 16];
                    while (true)
                    {
                        bool last = stop;
                        uint n;
                        cap.GetNextPacketSize(out n);
                        while (n > 0)
                        {
                            IntPtr data; uint frames, flags; ulong pos, qpc;
                            cap.GetBuffer(out data, out frames, out flags, out pos, out qpc);
                            int bytes = (int)frames * Align, skip = 0;
                            if ((flags & 4) == 0) // horodatage valide
                            {
                                long expected = ((long)qpc - t0) * Rate / 10000000;
                                if (expected - written > (written == 0 ? 0 : Rate / 20)) { Silence(fs, expected - written); written = expected; }
                                else if (written == 0 && expected < 0) skip = (int)Math.Min(frames, -expected) * Align;
                            }
                            if (buf.Length < bytes) buf = new byte[bytes];
                            if ((flags & 2) != 0) Array.Clear(buf, 0, bytes);
                            else Marshal.Copy(data, buf, 0, bytes);
                            cap.ReleaseBuffer(frames);
                            fs.Write(buf, skip, bytes - skip);
                            written += (bytes - skip) / Align;
                            cap.GetNextPacketSize(out n);
                        }
                        if (last) break;
                        Thread.Sleep(10);
                    }
                    long total = (Qpc100ns() - t0) * Rate / 10000000;
                    if (total > written) Silence(fs, total - written);
                }
            }
            catch (Exception e) { Error = e.Message; }
            finally
            {
                ready.Set();
                try { if (client != null) client.Stop(); } catch (COMException) { }
            }
        }

        static void Silence(Stream s, long frames)
        {
            byte[] z = new byte[1 << 16];
            for (long left = frames * Align; left > 0; left -= z.Length) s.Write(z, 0, (int)Math.Min(left, z.Length));
        }
    }
}
