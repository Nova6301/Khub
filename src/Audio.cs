using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace Khub
{
    // ---- Windows Core Audio interfaces (only the used parts, order matters) ----
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumeratorCom { }
    [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")] class PolicyConfigCom { }
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        void EnumAudioEndpoints(int flow, int state, out IMMDeviceCollection c);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice d);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice d);
    }
    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection { void GetCount(out int n); void Item(int i, out IMMDevice d); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        void Activate([MarshalAs(UnmanagedType.LPStruct)] Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        void OpenPropertyStore(int access, out IPropertyStore s);
        void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        void GetState(out int s);
    }
    [StructLayout(LayoutKind.Sequential)] struct PropKey { public Guid fmt; public int pid; }
    [StructLayout(LayoutKind.Sequential)] struct PropVariant { public ushort vt, r1, r2, r3; public IntPtr p, p2; }
    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore { void GetCount(out int n); void GetAt(int i, out PropKey k); void GetValue(ref PropKey k, out PropVariant v); }
    [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioClient
    {
        void Initialize(int share, uint flags, long dur, long period, IntPtr fmt, IntPtr session);
        void GetBufferSize(out int n);
        void GetStreamLatency(out long l);
        void GetCurrentPadding(out int n);
        void IsFormatSupported(int share, IntPtr fmt, out IntPtr closest);
        void GetMixFormat(out IntPtr fmt);
        void GetDevicePeriod(out long def, out long min);
        void Start(); void Stop(); void Reset(); void SetEventHandle(IntPtr h);
        void GetService([MarshalAs(UnmanagedType.LPStruct)] Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o);
    }
    [ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioRenderClient { void GetBuffer(int n, out IntPtr p); void ReleaseBuffer(int n, int flags); }
    [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioCaptureClient
    {
        void GetBuffer(out IntPtr p, out int n, out int flags, out long pos, out long qpc);
        void ReleaseBuffer(int n);
        void GetNextPacketSize(out int n);
    }
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        void a1(); void a2(); void a3();
        void SetMasterVolumeLevel(float db, IntPtr ctx);
        void SetMasterVolumeLevelScalar(float v, IntPtr ctx);
        void GetMasterVolumeLevel(out float db);
        void GetMasterVolumeLevelScalar(out float v);
        void b1(); void b2(); void b3(); void b4();
        void SetMute([MarshalAs(UnmanagedType.Bool)] bool m, IntPtr ctx);
        void GetMute([MarshalAs(UnmanagedType.Bool)] out bool m);
    }
    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPolicyConfig
    {
        void m1(); void m2(); void m3(); void m4(); void m5(); void m6(); void m7(); void m8(); void m9(); void m10();
        void SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
    }

    internal class AudioDevice { public string Id; public string Name { get; set; } public override string ToString() { return Name; } }

    internal static class Audio
    {
        static IMMDeviceEnumerator Enum() { return (IMMDeviceEnumerator)new MMDeviceEnumeratorCom(); }
        public static List<AudioDevice> Outputs() { return Devices(0); }
        public static List<AudioDevice> Inputs() { return Devices(1); }
        static List<AudioDevice> Devices(int flow)
        {
            List<AudioDevice> r = new List<AudioDevice>(); IMMDeviceCollection c; int n; Enum().EnumAudioEndpoints(flow, 1, out c); c.GetCount(out n);
            for (int i = 0; i < n; i++)
            {
                IMMDevice d; string id; c.Item(i, out d); d.GetId(out id);
                IPropertyStore s; PropVariant v; d.OpenPropertyStore(0, out s);
                PropKey k = new PropKey { fmt = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 14 }; s.GetValue(ref k, out v);
                r.Add(new AudioDevice { Id = id, Name = v.vt == 31 ? Marshal.PtrToStringUni(v.p) : id });
            }
            return r;
        }
        public static string DefaultInput() { IMMDevice d; if (Enum().GetDefaultAudioEndpoint(1, 0, out d) != 0) return null; string id; d.GetId(out id); return id; }
        public static string Default(int role)
        {
            IMMDevice d; if (Enum().GetDefaultAudioEndpoint(0, role, out d) != 0) return null;
            string id; d.GetId(out id); return id;
        }
        public static IMMDevice Open(string id) { IMMDevice d; int hr = Enum().GetDevice(id, out d); if (hr != 0) Marshal.ThrowExceptionForHR(hr); return d; }
        /// 0: console, 1: multimedia. The communications device (2) is left alone.
        public static void SetDefault(string id, int role) { ((IPolicyConfig)new PolicyConfigCom()).SetDefaultEndpoint(id, role); }
        public static IAudioEndpointVolume Volume(string id) { object o; Open(id).Activate(typeof(IAudioEndpointVolume).GUID, 23, IntPtr.Zero, out o); return (IAudioEndpointVolume)o; }

        /// Opens a stream in the device's own format. Letting Windows convert to stereo attenuates 7.1 devices, so channels are mapped here.
        public static IAudioClient Client(string id, bool loopback, out int ch, out int rate) { return Client(id, loopback, IntPtr.Zero, out ch, out rate); }
        /// signal: event that Windows sets each time the device wants more sound
        public static IAudioClient Client(string id, bool loopback, IntPtr signal, out int ch, out int rate)
        {
            object o; Open(id).Activate(typeof(IAudioClient).GUID, 23, IntPtr.Zero, out o); IAudioClient c = (IAudioClient)o;
            IntPtr f; c.GetMixFormat(out f);
            try
            {
                int tag = Marshal.ReadInt16(f, 0) & 0xFFFF; ch = Marshal.ReadInt16(f, 2); rate = Marshal.ReadInt32(f, 4);
                if (Marshal.ReadInt16(f, 14) != 32 || tag == 0xFFFE && Marshal.ReadInt16(f, 24) != 3 || tag != 0xFFFE && tag != 3) throw new NotSupportedException("format " + tag);
                c.Initialize(0, (loopback ? 0x20000u : 0u) | (signal != IntPtr.Zero ? 0x40000u : 0u), 1000000, 0, f, IntPtr.Zero); if (signal != IntPtr.Zero) c.SetEventHandle(signal);
            }
            finally { Marshal.FreeCoTaskMem(f); }
            return c;
        }
        /// Maps one sample frame from input to output channels. Stereo passes through unchanged.
        public static void Map(float[] a, int ai, int inCh, float[] b, int bi, int outCh)
        {
            if (inCh == outCh) { Array.Copy(a, ai, b, bi, inCh); return; }
            float l = a[ai], r = inCh > 1 ? a[ai + 1] : l;
            if (inCh == 4) { l += 0.707f * a[ai + 2]; r += 0.707f * a[ai + 3]; }
            else if (inCh >= 6) // order: front left/right, center, LFE, back left/right, side left/right
            {
                float c = 0.707f * a[ai + 2]; l += c + 0.707f * a[ai + 4]; r += c + 0.707f * a[ai + 5];
                if (inCh >= 8) { l += 0.707f * a[ai + 6]; r += 0.707f * a[ai + 7]; }
            }
            for (int k = 0; k < outCh; k++) b[bi + k] = 0;
            if (outCh == 1) b[bi] = (l + r) / 2; else { b[bi] = l; b[bi + 1] = r; }
        }
        public static T Service<T>(IAudioClient c) { object o; c.GetService(typeof(T).GUID, out o); return (T)o; }

        /// Picks the spare output that carries the sound: virtual devices first, then monitor outputs.
        public static AudioDevice Carrier(List<AudioDevice> all, params string[] targets)
        {
            bool fx = Process.GetProcessesByName("FxSound").Length > 0;
            Func<AudioDevice, int> score = d =>
            {
                string n = d.Name.ToLowerInvariant();
                if (n.Contains("fxsound")) return fx ? -1 : 8;
                if (n.Contains("cable") || n.Contains("virtual") || n.Contains("steam streaming")) return 10;
                if (n.Contains("nvidia") || n.Contains("amd high definition") || n.Contains("intel(r) display") || n.Contains("hdmi")) return 6;
                return 2;
            };
            return all.Where(d => !targets.Contains(d.Id) && score(d) >= 0).OrderByDescending(score).FirstOrDefault();
        }

        // ---- Crash safety: the default device and volume are stored in a file and restored when needed ----
        static string StateFile { get { return Path.Combine(Settings.Dir, "audio-restore.txt"); } }
        static string[] memory; // still restorable in this session if the file is deleted
        public static void SaveState(string def0, string def1, string carrier, float vol, bool mute)
        {
            memory = new string[] { def0, def1, carrier, vol.ToString(System.Globalization.CultureInfo.InvariantCulture), mute ? "1" : "0" };
            Directory.CreateDirectory(Settings.Dir); File.WriteAllLines(StateFile, memory);
        }
        public static void Restore()
        {
            string[] s = memory; memory = null; if (s == null) try { if (!File.Exists(StateFile)) return; s = File.ReadAllLines(StateFile); } catch { return; }
            if (s.Length >= 5)
            {
                // Respect the choice if the user switched the device meanwhile
                for (int r = 0; r < 2; r++) try { if (Default(r) == s[2] && s[r] != "") SetDefault(s[r], r); } catch { }
                try
                {
                    IAudioEndpointVolume v = Volume(s[2]); float f;
                    if (float.TryParse(s[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out f)) v.SetMasterVolumeLevelScalar(f, IntPtr.Zero);
                    v.SetMute(s[4] == "1", IntPtr.Zero);
                }
                catch { }
            }
            try { File.Delete(StateFile); } catch { }
        }
        /// Runs in a separate process: restores the sound settings if Khub dies unexpectedly.
        public static void Guard(int pid) { try { using (Process p = Process.GetProcessById(pid)) p.WaitForExit(); } catch (ArgumentException) { } Restore(); }
    }
}
