using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace Khub
{
    // ---- Windows Core Audio arayüzleri (yalnızca kullanılan kısımlar, sıra önemlidir) ----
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
        public static List<AudioDevice> Outputs()
        {
            List<AudioDevice> r = new List<AudioDevice>(); IMMDeviceCollection c; int n; Enum().EnumAudioEndpoints(0, 1, out c); c.GetCount(out n);
            for (int i = 0; i < n; i++)
            {
                IMMDevice d; string id; c.Item(i, out d); d.GetId(out id);
                IPropertyStore s; PropVariant v; d.OpenPropertyStore(0, out s);
                PropKey k = new PropKey { fmt = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 14 }; s.GetValue(ref k, out v);
                r.Add(new AudioDevice { Id = id, Name = v.vt == 31 ? Marshal.PtrToStringUni(v.p) : id });
            }
            return r;
        }
        public static string Default(int role)
        {
            IMMDevice d; if (Enum().GetDefaultAudioEndpoint(0, role, out d) != 0) return null;
            string id; d.GetId(out id); return id;
        }
        public static IMMDevice Open(string id) { IMMDevice d; int hr = Enum().GetDevice(id, out d); if (hr != 0) Marshal.ThrowExceptionForHR(hr); return d; }
        /// 0: genel, 1: çoklu ortam. İletişim (2) aygıtına dokunulmaz.
        public static void SetDefault(string id, int role) { ((IPolicyConfig)new PolicyConfigCom()).SetDefaultEndpoint(id, role); }
        public static IAudioEndpointVolume Volume(string id) { object o; Open(id).Activate(typeof(IAudioEndpointVolume).GUID, 23, IntPtr.Zero, out o); return (IAudioEndpointVolume)o; }

        /// Aygıtın kendi biçiminde akış açar. Windows'a stereoya çevirtmek 7.1 aygıtlarda sesi kıstığı için kanallar burada eşlenir.
        public static IAudioClient Client(string id, bool loopback, out int ch, out int rate)
        {
            object o; Open(id).Activate(typeof(IAudioClient).GUID, 23, IntPtr.Zero, out o); IAudioClient c = (IAudioClient)o;
            IntPtr f; c.GetMixFormat(out f);
            try
            {
                int tag = Marshal.ReadInt16(f, 0) & 0xFFFF; ch = Marshal.ReadInt16(f, 2); rate = Marshal.ReadInt32(f, 4);
                if (Marshal.ReadInt16(f, 14) != 32 || tag == 0xFFFE && Marshal.ReadInt16(f, 24) != 3 || tag != 0xFFFE && tag != 3) throw new NotSupportedException("format " + tag);
                c.Initialize(0, loopback ? 0x20000u : 0u, 1000000, 0, f, IntPtr.Zero);
            }
            finally { Marshal.FreeCoTaskMem(f); }
            return c;
        }
        /// Bir örneği giriş kanallarından çıkış kanallarına taşır. Stereo ses değişmeden geçer.
        public static void Map(float[] a, int ai, int inCh, float[] b, int bi, int outCh)
        {
            if (inCh == outCh) { Array.Copy(a, ai, b, bi, inCh); return; }
            float l = a[ai], r = inCh > 1 ? a[ai + 1] : l;
            if (inCh == 4) { l += 0.707f * a[ai + 2]; r += 0.707f * a[ai + 3]; }
            else if (inCh >= 6) // sıra: ön sol/sağ, orta, bas, arka sol/sağ, yan sol/sağ
            {
                float c = 0.707f * a[ai + 2]; l += c + 0.707f * a[ai + 4]; r += c + 0.707f * a[ai + 5];
                if (inCh >= 8) { l += 0.707f * a[ai + 6]; r += 0.707f * a[ai + 7]; }
            }
            for (int k = 0; k < outCh; k++) b[bi + k] = 0;
            if (outCh == 1) b[bi] = (l + r) / 2; else { b[bi] = l; b[bi + 1] = r; }
        }
        public static T Service<T>(IAudioClient c) { object o; c.GetService(typeof(T).GUID, out o); return (T)o; }

        /// Sesi taşıyacak boş çıkışı seçer: önce sanal aygıtlar, sonra monitör çıkışları.
        public static AudioDevice Carrier(List<AudioDevice> all, string target)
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
            return all.Where(d => d.Id != target && score(d) >= 0).OrderByDescending(score).FirstOrDefault();
        }

        // ---- Çökme güvencesi: varsayılan aygıt ve ses düzeyi dosyada tutulur, gerekirse geri alınır ----
        static string StateFile { get { return Path.Combine(Settings.Dir, "audio-restore.txt"); } }
        public static void SaveState(string def0, string def1, string carrier, float vol, bool mute)
        {
            Directory.CreateDirectory(Settings.Dir);
            File.WriteAllLines(StateFile, new string[] { def0, def1, carrier, vol.ToString(System.Globalization.CultureInfo.InvariantCulture), mute ? "1" : "0" });
        }
        public static void Restore()
        {
            string[] s; try { if (!File.Exists(StateFile)) return; s = File.ReadAllLines(StateFile); } catch { return; }
            if (s.Length >= 5)
            {
                // Kullanıcı bu arada aygıtı kendisi değiştirdiyse seçimine dokunma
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
        /// Ayrı süreçte çalışır: Khub beklenmedik biçimde kapanırsa ses ayarını geri alır.
        public static void Guard(int pid) { try { using (Process p = Process.GetProcessById(pid)) p.WaitForExit(); } catch (ArgumentException) { } Restore(); }
    }

    /// Taşıyıcı çıkışa giden sesi alır, yükseltir ve dinlenen aygıta verir.
    internal class Booster
    {
        double gain = 1; public double Gain { get { return Volatile.Read(ref gain); } set { Volatile.Write(ref gain, value); } }
        public volatile bool Running; public volatile string Error;
        public volatile bool Limiting;
        Thread th; readonly ManualResetEvent stop = new ManualResetEvent(false); Process guard;

        public bool Start(string target, string carrier, bool withGuard)
        {
            if (Running) return true;
            Error = null; stop.Reset();
            using (ManualResetEvent ready = new ManualResetEvent(false))
            {
                ManualResetEvent rd = ready;
                th = new Thread(delegate() { Run(target, carrier, withGuard, () => rd.Set()); }); th.IsBackground = true; th.Priority = ThreadPriority.Highest; th.SetApartmentState(ApartmentState.MTA); th.Start();
                while (!ready.WaitOne(50)) if (!th.IsAlive) break;
            }
            return Running;
        }
        public void Stop() { stop.Set(); if (th != null && th.IsAlive) th.Join(4000); }

        void Run(string target, string carrier, bool withGuard, Action ready)
        {
            IAudioClient cin = null, cout = null; Native.timeBeginPeriod(1);
            try
            {
                Audio.Restore(); // önceki çökmeden kalan varsa
                int ic, ir, ch, or; cin = Audio.Client(carrier, true, out ic, out ir); cout = Audio.Client(target, false, out ch, out or);
                IAudioCaptureClient cap = Audio.Service<IAudioCaptureClient>(cin); IAudioRenderClient ren = Audio.Service<IAudioRenderClient>(cout);
                IAudioEndpointVolume vc = Audio.Volume(carrier), vt = Audio.Volume(target); float oldVol, vol; bool oldMute; vc.GetMasterVolumeLevelScalar(out oldVol); vc.GetMute(out oldMute);
                Audio.SaveState(Audio.Default(0) ?? "", Audio.Default(1) ?? "", carrier, oldVol, oldMute);
                if (withGuard) guard = Process.Start(new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location, "--audio-guard " + Process.GetCurrentProcess().Id) { UseShellExecute = false, CreateNoWindow = true });
                // Taşıyıcı sustur: ses iki yerden birden gelmesin. Ses tuşları taşıyıcıyı değiştirir, bunu hedefe yansıtırız
                vt.GetMasterVolumeLevelScalar(out vol); vc.SetMasterVolumeLevelScalar(vol, IntPtr.Zero); vc.SetMute(true, IntPtr.Zero); vc.GetMasterVolumeLevelScalar(out vol);
                cin.Start(); cout.Start();
                Audio.SetDefault(carrier, 0); Audio.SetDefault(carrier, 1);
                Running = true; ready();

                int Cap = ir, Target = ir / 50, outTarget = or / 50; double ratio = (double)ir / or; // halka 1 sn, hedef doluluk 20 ms
                double[] mix = new double[ch]; float[] ring = new float[Cap * ch], tmp = new float[0]; long wp = 0; double rp = 0, env = 1; bool primed = false; Stopwatch poll = Stopwatch.StartNew();
                while (!stop.WaitOne(3))
                {
                    int n, flags; long a, b; IntPtr p; cap.GetNextPacketSize(out n);
                    while (n > 0)
                    {
                        cap.GetBuffer(out p, out n, out flags, out a, out b);
                        if (tmp.Length < n * ic) tmp = new float[n * ic];
                        if ((flags & 2) != 0) Array.Clear(tmp, 0, n * ic); else Marshal.Copy(p, tmp, 0, n * ic);
                        cap.ReleaseBuffer(n);
                        for (int i = 0; i < n; i++, wp++) Audio.Map(tmp, i * ic, ic, ring, (int)(wp % Cap) * ch, ch);
                        cap.GetNextPacketSize(out n);
                    }
                    if (wp - rp > Target * 5) rp = wp - Target; // çok geride kaldıysa yetiş
                    int pad; cout.GetCurrentPadding(out pad); int want = outTarget - pad;
                    if (want > 0)
                    {
                        float[] o = new float[want * ch]; bool lim = false; double g = Gain;
                        for (int i = 0; i < want; i++)
                        {
                            double fill = wp - rp;
                            if (!primed) { if (fill >= Target) primed = true; else continue; }
                            if (fill < 3) { primed = false; continue; }
                            long f = (long)rp; double t = rp - f; int km = (int)(Math.Max(0, f - 1) % Cap) * ch, k0 = (int)(f % Cap) * ch, k1 = (int)((f + 1) % Cap) * ch, k2 = (int)((f + 2) % Cap) * ch; double peak = 0;
                            for (int k = 0; k < ch; k++) { // kübik ara değer: doğrusal olan tizleri kısar
                                double y0 = ring[km + k], y1 = ring[k0 + k], y2 = ring[k1 + k], y3 = ring[k2 + k];
                                mix[k] = (y1 + 0.5 * t * (y2 - y0 + t * (2 * y0 - 5 * y1 + 4 * y2 - y3 + t * (3 * (y1 - y2) + y3 - y0)))) * g; peak = Math.Max(peak, Math.Abs(mix[k])); }
                            // Sınırlayıcı: tepe 0.97'yi aşarsa cızırtı yerine kısar, yavaşça bırakır
                            double need = peak > 0.97 ? 0.97 / peak : 1;
                            env = need < env ? need : Math.Min(1, env + (1 - env) * 0.0003); if (env < 0.95) lim = true;
                            env = Math.Min(env, need); for (int k = 0; k < ch; k++) o[i * ch + k] = (float)(mix[k] * env);
                            // İki aygıtın saati tam aynı değildir; okuma hızını binde birkaç oynatarak tamponu dengede tut
                            rp += ratio + Math.Max(-0.003, Math.Min(0.003, (fill - Target) / Target * 0.002));
                        }
                        Limiting = lim; ren.GetBuffer(want, out p); Marshal.Copy(o, 0, p, want * ch); ren.ReleaseBuffer(want, 0);
                    }
                    if (poll.ElapsedMilliseconds > 100)
                    {
                        poll.Restart(); float v; bool m; vc.GetMasterVolumeLevelScalar(out v); vc.GetMute(out m);
                        if (Math.Abs(v - vol) > 0.001) { vol = v; vt.SetMasterVolumeLevelScalar(v, IntPtr.Zero); }
                        if (!m) vc.SetMute(true, IntPtr.Zero);
                        if (Audio.Default(0) != carrier) break; // kullanıcı çıkışı değiştirdi
                    }
                }
            }
            catch (Exception e) { Error = e.Message; }
            finally
            {
                try { if (cin != null) cin.Stop(); if (cout != null) cout.Stop(); } catch { }
                Audio.Restore(); Running = false; Limiting = false; Native.timeEndPeriod(1);
                try { if (guard != null && !guard.HasExited) guard.Kill(); } catch { }
                guard = null;
                if (cin != null) Marshal.ReleaseComObject(cin); if (cout != null) Marshal.ReleaseComObject(cout);
            }
        }
    }
}
