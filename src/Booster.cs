using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace Khub
{
    internal class OutputSpec { public string Id, Name; int delay; public int Delay { get { return Volatile.Read(ref delay); } set { Volatile.Write(ref delay, value); } } }

    /// The signal path of one output: reads the ring, boosts, limits, delays. Device independent, so it can be tested alone.
    internal class SinkCore
    {
        readonly int inCh, inRate, outCh, outRate; double rp, env = 1; bool primed, started; readonly double[] mix; readonly float[] a, b; public bool Limited;
        public SinkCore(int inCh, int inRate, int outCh, int outRate) { this.inCh = inCh; this.inRate = inRate; this.outCh = outCh; this.outRate = outRate; mix = new double[inCh]; a = new float[inCh]; b = new float[outCh]; }

        public float[] Process(float[] ring, int cap, long wp, int want, double gain, int delayMs)
        {
            float[] o = new float[want * outCh]; int basis = inRate / 50; double target = basis + delayMs * (double)inRate / 1000, ratio = (double)inRate / outRate; Limited = false;
            if (!started) { rp = wp; started = true; }
            if (wp - rp > target + basis * 4) rp = wp - target;         // catch up when too far behind
            if (primed && wp - rp < target - basis * 3) primed = false; // delay was raised: wait until the buffer fills
            for (int i = 0; i < want; i++)
            {
                double fill = wp - rp;
                if (!primed) { if (fill >= target) primed = true; else break; }
                if (fill < 3) { primed = false; break; }
                long f = (long)rp; double t = rp - f; int km = (int)(Math.Max(0, f - 1) % cap) * inCh, k0 = (int)(f % cap) * inCh, k1 = (int)((f + 1) % cap) * inCh, k2 = (int)((f + 2) % cap) * inCh;
                for (int k = 0; k < inCh; k++)
                {
                    // Cubic interpolation: linear would dull the highs
                    double y0 = ring[km + k], y1 = ring[k0 + k], y2 = ring[k1 + k], y3 = ring[k2 + k];
                    a[k] = (float)(y1 + 0.5 * t * (y2 - y0 + t * (2 * y0 - 5 * y1 + 4 * y2 - y3 + t * (3 * (y1 - y2) + y3 - y0))));
                }
                Audio.Map(a, 0, inCh, b, 0, outCh); double peak = 0; for (int k = 0; k < outCh; k++) peak = Math.Max(peak, Math.Abs(b[k] * gain));
                // Limiter: turns peaks above 0.97 down instead of clipping, then releases slowly
                double need = peak > 0.97 ? 0.97 / peak : 1; env = Math.Min(need, Math.Min(1, env + (1 - env) * 0.0003)); if (env < 0.95) Limited = true;
                for (int k = 0; k < outCh; k++) o[i * outCh + k] = (float)(b[k] * gain * env);
                // Device clocks never match exactly; nudge the read speed by up to 0.3% to keep the buffer steady
                rp += ratio * (1 + Math.Max(-0.003, Math.Min(0.003, (fill - target) / basis * 0.002)));
            }
            return o;
        }
    }

    /// Captures the sound sent to the carrier output, boosts it and plays it on every selected device.
    internal class Booster
    {
        class Sink { public OutputSpec Spec; public IAudioClient Client; public IAudioRenderClient Ren; public IAudioEndpointVolume Vol; public SinkCore Core; public int Ch, Target; }
        double gain = 1; public double Gain { get { return Volatile.Read(ref gain); } set { Volatile.Write(ref gain, value); } }
        public volatile bool Running, Limiting; public volatile string Error, Lost;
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
            IAudioClient cin = null; List<Sink> sinks = new List<Sink>(); Native.timeBeginPeriod(1); bool saved = false;
            try
            {
                int ic, ir; cin = Audio.Client(carrier, true, out ic, out ir); IAudioCaptureClient cap = Audio.Service<IAudioCaptureClient>(cin);
                foreach (OutputSpec s in outs)
                {
                    int ch, rate; IAudioClient c = Audio.Client(s.Id, false, out ch, out rate);
                    sinks.Add(new Sink { Spec = s, Client = c, Ren = Audio.Service<IAudioRenderClient>(c), Vol = Audio.Volume(s.Id), Core = new SinkCore(ic, ir, ch, rate), Ch = ch, Target = rate / 50 });
                }
                IAudioEndpointVolume vc = Audio.Volume(carrier); float vol; vc.GetMasterVolumeLevelScalar(out vol);
                if (takeDefault)
                {
                    Audio.Restore(); // leftovers of an earlier crash
                    float oldVol; bool oldMute; vc.GetMasterVolumeLevelScalar(out oldVol); vc.GetMute(out oldMute);
                    Audio.SaveState(Audio.Default(0) ?? "", Audio.Default(1) ?? "", carrier, oldVol, oldMute); saved = true;
                    if (withGuard) guard = Process.Start(new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location, "--audio-guard " + Process.GetCurrentProcess().Id) { UseShellExecute = false, CreateNoWindow = true });
                    if (mute) { sinks[0].Vol.GetMasterVolumeLevelScalar(out vol); vc.SetMasterVolumeLevelScalar(vol, IntPtr.Zero); vc.SetMute(true, IntPtr.Zero); vc.GetMasterVolumeLevelScalar(out vol); }
                }
                cin.Start(); foreach (Sink s in sinks) s.Client.Start();
                if (takeDefault) { Audio.SetDefault(carrier, 0); Audio.SetDefault(carrier, 1); }
                Running = true; ready();

                int size = ir; float[] ring = new float[size * ic], tmp = new float[0]; long wp = 0; Stopwatch poll = Stopwatch.StartNew(); // 1 s ring
                while (!stop.WaitOne(3))
                {
                    int n, flags; long x, y; IntPtr p; cap.GetNextPacketSize(out n);
                    while (n > 0)
                    {
                        cap.GetBuffer(out p, out n, out flags, out x, out y); if (tmp.Length < n * ic) tmp = new float[n * ic];
                        if ((flags & 2) != 0) Array.Clear(tmp, 0, n * ic); else Marshal.Copy(p, tmp, 0, n * ic);
                        cap.ReleaseBuffer(n); for (int i = 0; i < n; i++, wp++) Array.Copy(tmp, i * ic, ring, (int)(wp % size) * ic, ic);
                        cap.GetNextPacketSize(out n);
                    }
                    bool lim = false;
                    for (int i = sinks.Count - 1; i >= 0; i--)
                    {
                        Sink s = sinks[i];
                        try
                        {
                            int pad; s.Client.GetCurrentPadding(out pad); int want = s.Target - pad; if (want <= 0) { lim |= s.Core.Limited; continue; }
                            float[] o = s.Core.Process(ring, size, wp, want, Gain, s.Spec.Delay); lim |= s.Core.Limited;
                            s.Ren.GetBuffer(want, out p); Marshal.Copy(o, 0, p, want * s.Ch); s.Ren.ReleaseBuffer(want, 0);
                        }
                        catch (COMException) { sinks.RemoveAt(i); Lost = s.Spec.Name; } // a removed device must not silence the others
                    }
                    if (sinks.Count == 0) { Error = Lost; break; }
                    Limiting = lim;
                    if (takeDefault && poll.ElapsedMilliseconds > 100)
                    {
                        poll.Restart();
                        if (mute)
                        {
                            // Volume keys change the carrier; mirror that to all devices while keeping their balance
                            float v; bool m; vc.GetMasterVolumeLevelScalar(out v); vc.GetMute(out m);
                            if (Math.Abs(v - vol) > 0.001)
                            {
                                foreach (Sink s in sinks) { float c; s.Vol.GetMasterVolumeLevelScalar(out c); s.Vol.SetMasterVolumeLevelScalar(vol < 0.01f || c < 0.01f ? v : Math.Max(0, Math.Min(1, c * v / vol)), IntPtr.Zero); }
                                vol = v;
                            }
                            if (!m) vc.SetMute(true, IntPtr.Zero);
                        }
                        if (Audio.Default(0) != carrier) break; // the user switched the output
                    }
                }
            }
            catch (Exception e) { Error = e.Message; }
            finally
            {
                try { if (cin != null) cin.Stop(); } catch { }
                foreach (Sink s in sinks) { try { s.Client.Stop(); } catch { } Marshal.ReleaseComObject(s.Client); }
                if (saved) Audio.Restore(); Running = false; Limiting = false; Native.timeEndPeriod(1);
                try { if (guard != null && !guard.HasExited) guard.Kill(); } catch { }
                guard = null; if (cin != null) Marshal.ReleaseComObject(cin);
            }
        }
    }
}
