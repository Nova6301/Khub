using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime;
using System.Runtime.InteropServices;
using System.Threading;

namespace Khub
{
    internal class OutputSpec { public string Id, Name; int delay; public int Delay { get { return Volatile.Read(ref delay); } set { Volatile.Write(ref delay, value); } } }

    /// The signal path of one output: reads the ring, boosts, limits, delays. Device independent, so it can be tested alone.
    internal class SinkCore
    {
        readonly int inCh, inRate, outCh, outRate, fadeLen; double rp, env = 1, safety, low = double.MaxValue, nudge, old, skip; int seen, fade, blend; bool primed, started; readonly float[] a, a2, b, last; float[] o = new float[0]; public bool Limited; public int Drops;
        public SinkCore(int inCh, int inRate, int outCh, int outRate) { this.inCh = inCh; this.inRate = inRate; this.outCh = outCh; this.outRate = outRate; fadeLen = outRate / 300; safety = inRate * 0.005; a = new float[inCh]; a2 = new float[inCh]; b = new float[outCh]; last = new float[outCh]; }

        /// Cubic interpolation: linear would dull the highs
        void Read(float[] ring, int cap, double at, float[] to)
        {
            long f = (long)at; double t = at - f; int km = (int)(Math.Max(0, f - 1) % cap) * inCh, k0 = (int)(f % cap) * inCh, k1 = (int)((f + 1) % cap) * inCh, k2 = (int)((f + 2) % cap) * inCh;
            for (int k = 0; k < inCh; k++)
            {
                double y0 = ring[km + k], y1 = ring[k0 + k], y2 = ring[k1 + k], y3 = ring[k2 + k];
                to[k] = (float)(y1 + 0.5 * t * (y2 - y0 + t * (2 * y0 - 5 * y1 + 4 * y2 - y3 + t * (3 * (y1 - y2) + y3 - y0))));
            }
        }
        /// The result is reused by the next call.
        public float[] Process(float[] ring, int cap, long wp, int want, double gain, int delayMs)
        {
            if (o.Length != want * outCh) o = new float[want * outCh]; else Array.Clear(o, 0, o.Length);
            double ratio = (double)inRate / outRate, delay = delayMs * (double)inRate / 1000, need = Math.Min(cap * 0.8, want * ratio + safety + delay); Limited = false;
            if (!started) { rp = wp; started = true; }
            if (skip > 0) { if (primed) { old = rp; rp += skip; blend = fadeLen; } skip = 0; }
            double fill = wp - rp;
            if (fill > need + inRate * 0.03) { old = rp; rp = wp - need; if (primed && fill < cap * 0.9) blend = fadeLen; low = double.MaxValue; seen = 0; nudge = 0; } // too far behind: jump ahead with a short cross-fade
            else if (primed && fill < need - inRate * 0.06) { primed = false; } // delay was raised: wait until the buffer fills
            if (!primed)
            {
                if (wp - rp < need) { Tail(0, want); return o; }
                primed = true; fade = blend = 0; low = double.MaxValue; seen = 0; nudge = 0;
            }
            for (int i = 0; i < want; i++)
            {
                if (wp - rp < 3)
                {
                    // Ran dry although sound was flowing: keep a little more in reserve from now on
                    primed = false; Drops++; safety = Math.Min(inRate * 0.03, safety + inRate * 0.004); Tail(i, want); return o;
                }
                Read(ring, cap, rp, a); if (blend > 0) { Read(ring, cap, old, a2); float w = (float)blend / fadeLen; for (int k = 0; k < inCh; k++) a[k] += (a2[k] - a[k]) * w; old += ratio; blend--; }
                Audio.Map(a, 0, inCh, b, 0, outCh); double peak = 0; for (int k = 0; k < outCh; k++) peak = Math.Max(peak, Math.Abs(b[k] * gain));
                // Limiter: turns peaks above 0.97 down instead of clipping, then releases slowly
                double less = peak > 0.97 ? 0.97 / peak : 1; env = Math.Min(less, Math.Min(1, env + (1 - env) * 0.0003)); if (env < 0.95) Limited = true;
                double g = gain * env; if (fade < fadeLen) g *= (double)++fade / fadeLen;
                for (int k = 0; k < outCh; k++) o[i * outCh + k] = last[k] = (float)(b[k] * g);
                rp += ratio * (1 + nudge);
            }
            // Device clocks never match exactly. The lowest level of each half second shows how much is really spare; steer that to the reserve. Small steps are too slow a change of pitch to hear, a large rest is skipped
            low = Math.Min(low, wp - rp - delay); seen += want;
            if (seen >= outRate / 2) { double rest = low - safety; if (rest > inRate * 0.006) { skip = rest; rest = 0; } nudge = Math.Max(-0.001, Math.Min(0.001, rest / inRate / 3)); low = double.MaxValue; seen = 0; }
            return o;
        }
        /// Lets the last value die away instead of cutting it off, which would click
        void Tail(int from, int want) { for (int i = from; i < want; i++) for (int k = 0; k < outCh; k++) o[i * outCh + k] = last[k] *= 0.97f; }
    }

    /// Captures the sound sent to the carrier output, boosts it and plays it on every selected device.
    internal class Booster
    {
        class Sink { public OutputSpec Spec; public IAudioClient Client; public IAudioRenderClient Ren; public IAudioEndpointVolume Vol; public SinkCore Core; public int Ch, Rate, Target; public bool Warm; }

        // Windows gives the thread the same priority as its own sound engine, so a busy processor cannot hold it up
        [DllImport("avrt.dll", CharSet = CharSet.Unicode)] static extern IntPtr AvSetMmThreadCharacteristics(string task, ref int index);
        [DllImport("avrt.dll")] static extern bool AvRevertMmThreadCharacteristics(IntPtr h);
        [StructLayout(LayoutKind.Sequential)] struct Throttle { public uint Version, Control, State; }
        [DllImport("kernel32.dll")] static extern bool SetProcessInformation(IntPtr process, int kind, ref Throttle t, int size);
        /// Windows 11 slows down programs whose window is hidden; on: not while sound runs through Khub
        static void FullSpeed(bool on) { try { Throttle t = new Throttle { Version = 1, Control = on ? 5u : 0u }; using (Process p = Process.GetCurrentProcess()) SetProcessInformation(p.Handle, 4, ref t, 12); } catch (EntryPointNotFoundException) { } }

        double gain = 1; public double Gain { get { return Volatile.Read(ref gain); } set { Volatile.Write(ref gain, value); } }
        public volatile bool Running, Limiting; public volatile string Error, Lost; public volatile int Drops;
        Thread th; readonly ManualResetEvent stop = new ManualResetEvent(false); Process guard;

        /// mute: silence the carrier (otherwise it is audible too). takeDefault: route the system sound to the carrier.
        public bool Start(List<OutputSpec> outs, string carrier, bool mute, bool takeDefault, bool withGuard)
        {
            if (Running) return true;
            Error = Lost = null; stop.Reset();
            using (ManualResetEvent ready = new ManualResetEvent(false))
            {
                ManualResetEvent rd = ready; th = new Thread(delegate() { Run(outs, carrier, mute, takeDefault, withGuard, () => rd.Set()); });
                th.IsBackground = true; th.Priority = ThreadPriority.Highest; th.SetApartmentState(ApartmentState.MTA); th.Start();
                while (!ready.WaitOne(50)) if (!th.IsAlive) break;
            }
            return Running;
        }
        public void Stop() { stop.Set(); if (th != null && th.IsAlive) th.Join(4000); }

        void Run(List<OutputSpec> outs, string carrier, bool mute, bool takeDefault, bool withGuard, Action ready)
        {
            IAudioClient cin = null, idle = null; List<Sink> sinks = new List<Sink>(); Native.timeBeginPeriod(1); FullSpeed(true); bool saved = false; Drops = 0; int task = 0; IntPtr pro = IntPtr.Zero;
            GCLatencyMode gc = GCSettings.LatencyMode; AutoResetEvent tick = new AutoResetEvent(false), end = new AutoResetEvent(false); Thread watch = null; IntPtr sig = tick.SafeWaitHandle.DangerousGetHandle();
            try
            {
                int ic, ir; cin = Audio.Client(carrier, true, out ic, out ir); IAudioCaptureClient cap = Audio.Service<IAudioCaptureClient>(cin);
                foreach (OutputSpec s in outs)
                {
                    int ch, rate; IAudioClient c = Audio.Client(s.Id, false, sig, out ch, out rate);
                    sinks.Add(new Sink { Spec = s, Client = c, Ren = Audio.Service<IAudioRenderClient>(c), Vol = Audio.Volume(s.Id), Core = new SinkCore(ic, ir, ch, rate), Ch = ch, Rate = rate, Target = rate * 3 / 200 });
                }
                // A silent stream keeps the carrier awake: the capture then never pauses between two sounds
                int kc, kr, room; idle = Audio.Client(carrier, false, sig, out kc, out kr); IAudioRenderClient hush = Audio.Service<IAudioRenderClient>(idle); idle.GetBufferSize(out room);
                IAudioEndpointVolume vc = Audio.Volume(carrier); float vol; vc.GetMasterVolumeLevelScalar(out vol);
                if (takeDefault)
                {
                    Audio.Restore(); // leftovers of an earlier crash
                    float oldVol; bool oldMute; vc.GetMasterVolumeLevelScalar(out oldVol); vc.GetMute(out oldMute);
                    Audio.SaveState(Audio.Default(0) ?? "", Audio.Default(1) ?? "", carrier, oldVol, oldMute); saved = true;
                    if (withGuard) guard = Process.Start(new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location, "--audio-guard " + Process.GetCurrentProcess().Id) { UseShellExecute = false, CreateNoWindow = true });
                    if (mute) { sinks[0].Vol.GetMasterVolumeLevelScalar(out vol); vc.SetMasterVolumeLevelScalar(vol, IntPtr.Zero); vc.SetMute(true, IntPtr.Zero); vc.GetMasterVolumeLevelScalar(out vol); }
                }
                try { GCSettings.LatencyMode = GCLatencyMode.SustainedLowLatency; } catch (InvalidOperationException) { }
                try { pro = AvSetMmThreadCharacteristics("Pro Audio", ref task); } catch (DllNotFoundException) { }
                cin.Start(); idle.Start(); foreach (Sink s in sinks) s.Client.Start();
                if (takeDefault) { Audio.SetDefault(carrier, 0); Audio.SetDefault(carrier, 1); }
                Running = true; ready();

                if (takeDefault) { watch = new Thread(() => Watch(sinks.ToArray(), carrier, vc, vol, mute, end)) { IsBackground = true }; watch.SetApartmentState(ApartmentState.MTA); watch.Start(); }

                int size = ir; float[] ring = new float[size * ic], tmp = new float[ir / 10 * ic]; long wp = 0; WaitHandle[] wake = { stop, tick }; // 1 s ring
                while (WaitHandle.WaitAny(wake, 5) != 0)
                {
                    int n, flags, pad; long x, y; IntPtr p; cap.GetNextPacketSize(out n);
                    while (n > 0)
                    {
                        cap.GetBuffer(out p, out n, out flags, out x, out y); if (tmp.Length < n * ic) tmp = new float[n * ic];
                        if ((flags & 2) != 0) Array.Clear(tmp, 0, n * ic); else Marshal.Copy(p, tmp, 0, n * ic);
                        cap.ReleaseBuffer(n); for (int i = 0; i < n; i++, wp++) Array.Copy(tmp, i * ic, ring, (int)(wp % size) * ic, ic);
                        cap.GetNextPacketSize(out n);
                    }
                    idle.GetCurrentPadding(out pad); if (room > pad) { hush.GetBuffer(room - pad, out p); hush.ReleaseBuffer(room - pad, 2); }
                    bool lim = false; int drops = 0;
                    for (int i = sinks.Count - 1; i >= 0; i--)
                    {
                        Sink s = sinks[i];
                        try
                        {
                            s.Client.GetCurrentPadding(out pad); if (pad == 0 && s.Warm) { s.Core.Drops++; s.Target = Math.Min(s.Rate / 25, s.Target + s.Rate / 200); } // the device ran empty: hand it more at a time
                            int want = s.Target - pad; drops += s.Core.Drops; if (want < s.Rate / 500) { lim |= s.Core.Limited; continue; }
                            float[] o = s.Core.Process(ring, size, wp, want, Gain, s.Spec.Delay); lim |= s.Core.Limited;
                            s.Ren.GetBuffer(want, out p); Marshal.Copy(o, 0, p, want * s.Ch); s.Ren.ReleaseBuffer(want, 0); s.Warm = true;
                        }
                        catch (COMException) { sinks.RemoveAt(i); Lost = s.Spec.Name; } // a removed device must not silence the others
                    }
                    if (sinks.Count == 0) { Error = Lost; break; }
                    Limiting = lim; Drops = drops;
                }
            }
            catch (Exception e) { Error = e.Message; }
            finally
            {
                end.Set(); if (watch != null) watch.Join(2000); if (pro != IntPtr.Zero) AvRevertMmThreadCharacteristics(pro); try { GCSettings.LatencyMode = gc; } catch (InvalidOperationException) { } FullSpeed(false);
                try { if (cin != null) cin.Stop(); if (idle != null) idle.Stop(); } catch { }
                foreach (Sink s in sinks) { try { s.Client.Stop(); } catch { } Marshal.ReleaseComObject(s.Client); }
                if (saved) Audio.Restore(); Running = false; Limiting = false; Native.timeEndPeriod(1);
                try { if (guard != null && !guard.HasExited) guard.Kill(); } catch { }
                guard = null; if (cin != null) Marshal.ReleaseComObject(cin); if (idle != null) Marshal.ReleaseComObject(idle); GC.KeepAlive(tick);
            }
        }

        /// Follows the volume keys and the default output. These calls can be slow, so they stay out of the sound thread.
        void Watch(Sink[] sinks, string carrier, IAudioEndpointVolume vc, float vol, bool mute, WaitHandle end)
        {
            while (!end.WaitOne(100))
                try
                {
                    if (mute)
                    {
                        // Volume keys change the carrier; mirror that to all devices while keeping their balance
                        float v; bool m; vc.GetMasterVolumeLevelScalar(out v); vc.GetMute(out m);
                        if (Math.Abs(v - vol) > 0.001)
                        {
                            foreach (Sink s in sinks) try { float c; s.Vol.GetMasterVolumeLevelScalar(out c); s.Vol.SetMasterVolumeLevelScalar(vol < 0.01f || c < 0.01f ? v : Math.Max(0, Math.Min(1, c * v / vol)), IntPtr.Zero); } catch (COMException) { }
                            vol = v;
                        }
                        if (!m) vc.SetMute(true, IntPtr.Zero);
                    }
                    if (Audio.Default(0) != carrier) { stop.Set(); return; } // the user switched the output
                }
                catch (COMException e) { Error = e.Message; stop.Set(); return; } // the carrier is gone
        }
    }
}
