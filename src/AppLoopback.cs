using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace CadreCapture
{
    [ComImport, Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IActivateAudioInterfaceAsyncOperation
    {
        void GetActivateResult(out int hr, [MarshalAs(UnmanagedType.IUnknown)] out object o);
    }

    [ComImport, Guid("41D949AB-9862-444A-80F6-C261334DA5EB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IActivateAudioInterfaceCompletionHandler
    {
        void ActivateCompleted(IActivateAudioInterfaceAsyncOperation op);
    }

    [ComImport, Guid("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAgileObject { }

    /// <summary>
    /// Son de toutes les applications, pris avant les effets du pilote audio.
    /// La boucle classique passe après ces effets, qui peuvent retarder le son de 150 ms par rapport à l'image.
    /// </summary>
    static class AppLoopback
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Params { public int Type; public uint Pid; public int Mode; }

        [StructLayout(LayoutKind.Sequential)]
        struct PropVariantBlob { public ushort Vt, R1, R2, R3; public int Size; public IntPtr Data; }

        class Handler : IActivateAudioInterfaceCompletionHandler, IAgileObject
        {
            public readonly ManualResetEvent Done = new ManualResetEvent(false);
            public void ActivateCompleted(IActivateAudioInterfaceAsyncOperation op) { Done.Set(); }
        }

        [DllImport("Mmdevapi.dll", ExactSpelling = true, PreserveSig = false)]
        static extern void ActivateAudioInterfaceAsync([MarshalAs(UnmanagedType.LPWStr)] string path, ref Guid iid,
            ref PropVariantBlob p, IActivateAudioInterfaceCompletionHandler h, out IActivateAudioInterfaceAsyncOperation op);

        /// <summary>Application à ne pas enregistrer : la nôtre, qui n'émet aucun son.</summary>
        public static uint ExcludedPid = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;

        /// <summary>Renvoie null si cette version de Windows ne sait pas le faire.</summary>
        public static IAudioClient Open()
        {
            Params a = new Params();
            a.Type = 1; a.Pid = ExcludedPid; a.Mode = 1; // boucle par processus, tout sauf ExcludedPid
            IntPtr mem = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(Params)));
            try
            {
                Marshal.StructureToPtr(a, mem, false);
                PropVariantBlob v = new PropVariantBlob();
                v.Vt = 65; v.Size = Marshal.SizeOf(typeof(Params)); v.Data = mem;
                Guid iid = typeof(IAudioClient).GUID;
                Handler h = new Handler();
                IActivateAudioInterfaceAsyncOperation op;
                ActivateAudioInterfaceAsync("VAD\\Process_Loopback", ref iid, ref v, h, out op);
                if (!h.Done.WaitOne(2000)) return null;
                int hr; object o;
                op.GetActivateResult(out hr, out o);
                return hr == 0 ? (IAudioClient)o : null;
            }
            catch (COMException) { return null; }
            catch (ArgumentException) { return null; }
            finally { Marshal.FreeHGlobal(mem); }
        }
    }
}
