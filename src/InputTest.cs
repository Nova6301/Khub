using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Khub
{
    /// Plays generated sound on the default output.
    internal static class TonePlayer
    {
        static Thread th; static readonly ManualResetEvent stop = new ManualResetEvent(false); public static volatile string Error;
        public static bool Playing { get { return th != null && th.IsAlive; } }
        public static void Stop() { stop.Set(); if (th != null) th.Join(1500); }
        /// next(sample, rate) returns the value; left/right choose the channel.
        public static void Play(Func<long, int, double> next, double seconds, bool left, bool right)
        {
            Stop(); stop.Reset(); Error = null;
            th = new Thread(delegate()
            {
                IAudioClient c = null;
                try
                {
                    int ch, rate, size, pad; c = Audio.Client(Audio.Default(0), false, out ch, out rate); IAudioRenderClient r = Audio.Service<IAudioRenderClient>(c); c.GetBufferSize(out size); c.Start(); long pos = 0, total = (long)(seconds * rate), fade = rate / 50;
                    while (pos < total && !stop.WaitOne(5))
                    {
                        c.GetCurrentPadding(out pad); int n = (int)Math.Min(size - pad, total - pos); if (n <= 0) continue; float[] b = new float[n * ch]; IntPtr p;
                        for (int i = 0; i < n; i++, pos++) { float v = (float)(next(pos, rate) * Math.Min(1, Math.Min(pos, total - pos) / (double)fade)); if (left) b[i * ch] = v; if (right && ch > 1) b[i * ch + 1] = v; }
                        r.GetBuffer(n, out p); Marshal.Copy(b, 0, p, b.Length); r.ReleaseBuffer(n, 0);
                    }
                    for (int k = 0; k < 60 && !stop.WaitOne(0); k++) { c.GetCurrentPadding(out pad); if (pad == 0) break; Thread.Sleep(5); }
                }
                catch (Exception e) { Error = e.Message; }
                finally { if (c != null) { try { c.Stop(); } catch { } Marshal.ReleaseComObject(c); } }
            }); th.IsBackground = true; th.Start();
        }
        public static double Tone(long i, int rate, double hz) { return 0.12 * Math.Sin(2 * Math.PI * hz * i / rate); }
        /// Rising tone from 20 Hz to 20 kHz
        public static double Sweep(long i, int rate, double seconds) { double k = Math.Log(1000) / seconds, t = i / (double)rate; return 0.1 * Math.Sin(2 * Math.PI * 20 * (Math.Exp(k * t) - 1) / k); }
    }
    /// Shows the microphone level and keeps the last seconds in memory only.
    internal class MicTest
    {
        Thread th; readonly ManualResetEvent stop = new ManualResetEvent(false); public volatile bool Running; public volatile string Error; double peak; public int Rate; float[] ring = new float[0]; long n;
        public double Peak { get { return Interlocked.Exchange(ref peak, 0); } }
        public void Start()
        {
            if (Running) return; stop.Reset(); Error = null; Running = true; n = 0;
            th = new Thread(delegate()
            {
                IAudioClient c = null;
                try
                {
                    string id = Audio.DefaultInput(); if (id == null) throw new InvalidOperationException(L.T("it_nomic")); int ch, rate, k, f; long a, q; IntPtr p; c = Audio.Client(id, false, out ch, out rate); Rate = rate; ring = new float[rate * 5]; IAudioCaptureClient r = Audio.Service<IAudioCaptureClient>(c); c.Start();
                    while (!stop.WaitOne(10))
                    {
                        r.GetNextPacketSize(out k); while (k > 0) { r.GetBuffer(out p, out k, out f, out a, out q); float[] b = new float[k * ch]; if ((f & 2) == 0) Marshal.Copy(p, b, 0, b.Length); r.ReleaseBuffer(k); for (int i = 0; i < k; i++, n++) { float v = b[i * ch]; ring[n % ring.Length] = v; if (Math.Abs(v) > peak) peak = Math.Abs(v); } r.GetNextPacketSize(out k); }
                    }
                }
                catch (Exception e) { Error = e.Message; }
                finally { if (c != null) { try { c.Stop(); } catch { } Marshal.ReleaseComObject(c); } Running = false; }
            }); th.IsBackground = true; th.Start();
        }
        public void Stop() { stop.Set(); if (th != null) th.Join(1500); }
        public void Replay()
        {
            long len = Math.Min(n, ring.Length); if (len == 0) return; float[] copy = new float[len]; for (long i = 0; i < len; i++) copy[i] = ring[(n - len + i) % ring.Length]; int from = Rate;
            TonePlayer.Play((i, rate) => { double x = i * (double)from / rate; int k = (int)x; return k + 1 >= copy.Length ? 0 : copy[k] + (copy[k + 1] - copy[k]) * (x - k); }, len / (double)from, true, true);
        }
    }

    /// One press in the key history
    public class KeyPress : Notify
    {
        internal int Code; internal long At; internal double Gap = -1, Hold = -1;
        public string Name { get; set; }
        public bool Twice { get; set; }
        public string Sub { get { return Twice ? L.T("it_twice") + " " + Gap + " ms" : Gap >= 0 && Gap < 1000 ? Gap + " ms" : " "; } }
        public string Tip { get { return (Gap >= 0 ? string.Format(L.T("it_gap"), Gap) + "\n" : "") + (Hold >= 0 ? string.Format(L.T("it_hold"), Hold) : L.T("it_held")); } }
        internal void Released(long ms) { Hold = ms - At; Raise("Tip"); }
    }
    /// State of the keyboard test, fed by scan codes.
    internal class KeyboardState
    {
        public readonly HashSet<int> Down = new HashSet<int>(), Seen = new HashSet<int>(); readonly Dictionary<int, long> up = new Dictionary<int, long>(); public int MaxDown, Bounces; public string Last = "";
        public const int TwiceMs = 50; // a hand hardly ever lets go of a key and presses it again this fast
        public readonly System.Collections.ObjectModel.ObservableCollection<KeyPress> Log = new System.Collections.ObjectModel.ObservableCollection<KeyPress>(); public readonly Dictionary<string, int> Faulty = new Dictionary<string, int>();
        public void Key(int code, bool down, long ms, string name = "?")
        {
            if (!down) { KeyPress last = Log.LastOrDefault(x => x.Code == code); if (last != null && last.Hold < 0) last.Released(ms); Down.Remove(code); up[code] = ms; return; }
            if (Down.Contains(code)) return; // repeats of a held key
            long t; KeyPress p = new KeyPress { Code = code, Name = name, At = ms }; if (up.TryGetValue(code, out t)) p.Gap = ms - t;
            if (p.Gap >= 0 && p.Gap < TwiceMs) { p.Twice = true; Bounces++; int n; Faulty.TryGetValue(name, out n); Faulty[name] = n + 1; }
            Log.Add(p); if (Log.Count > 300) Log.RemoveAt(0); Down.Add(code); Seen.Add(code); MaxDown = Math.Max(MaxDown, Down.Count);
        }
        public void Reset() { Down.Clear(); Seen.Clear(); up.Clear(); Log.Clear(); Faulty.Clear(); MaxDown = Bounces = 0; Last = ""; }
    }

    internal partial class MainWindow
    {
        // scan code (0x100 = extended) : width, "_" = gap. ANSI/ISO hybrid with numpad
        static readonly string[] KeyRows = {
            "1:1 _1 3B:1 3C:1 3D:1 3E:1 _.5 3F:1 40:1 41:1 42:1 _.5 43:1 44:1 57:1 58:1 _.25 137:1 46:1 45:1",
            "29:1 2:1 3:1 4:1 5:1 6:1 7:1 8:1 9:1 A:1 B:1 C:1 D:1 E:2 _.25 152:1 147:1 149:1 _.25 145:1 135:1 37:1 4A:1",
            "F:1.5 10:1 11:1 12:1 13:1 14:1 15:1 16:1 17:1 18:1 19:1 1A:1 1B:1 2B:1.5 _.25 153:1 14F:1 151:1 _.25 47:1 48:1 49:1 4E:1",
            "3A:1.75 1E:1 1F:1 20:1 21:1 22:1 23:1 24:1 25:1 26:1 27:1 28:1 1C:2.25 _3.5 4B:1 4C:1 4D:1",
            "2A:1.25 56:1 2C:1 2D:1 2E:1 2F:1 30:1 31:1 32:1 33:1 34:1 35:1 36:2.75 _1.25 148:1 _1.25 4F:1 50:1 51:1 11C:1",
            "1D:1.25 15B:1.25 38:1.25 39:6.25 138:1.25 15C:1.25 15D:1.25 11D:1.25 _.25 14B:1 150:1 14D:1 _.25 52:2 53:1" };
        static readonly Dictionary<int, string> KeyNames = new Dictionary<int, string> { { 1, "Esc" }, { 0x0E, "⌫" }, { 0x0F, "Tab" }, { 0x3A, "Caps" }, { 0x1C, "Enter" }, { 0x11C, "Ent" }, { 0x2A, "Shift" }, { 0x36, "Shift" }, { 0x1D, "Ctrl" }, { 0x11D, "Ctrl" }, { 0x38, "Alt" }, { 0x138, "AltGr" }, { 0x15B, "Win" }, { 0x15C, "Win" }, { 0x15D, "Menu" }, { 0x39, "" },
            { 0x137, "PrtSc" }, { 0x46, "ScrLk" }, { 0x45, "Pause" }, { 0x145, "Num" }, { 0x152, "Ins" }, { 0x147, "Home" }, { 0x149, "PgUp" }, { 0x153, "Del" }, { 0x14F, "End" }, { 0x151, "PgDn" }, { 0x148, "↑" }, { 0x150, "↓" }, { 0x14B, "←" }, { 0x14D, "→" }, { 0x135, "/" }, { 0x37, "*" }, { 0x4A, "-" }, { 0x4E, "+" }, { 0x53, "." },
            { 0x47, "7" }, { 0x48, "8" }, { 0x49, "9" }, { 0x4B, "4" }, { 0x4C, "5" }, { 0x4D, "6" }, { 0x4F, "1" }, { 0x50, "2" }, { 0x51, "3" }, { 0x52, "0" } };
        readonly Dictionary<int, Border> keyCaps = new Dictionary<int, Border>(); readonly KeyboardState keys = new KeyboardState(); IntPtr keyHook; Native.HookProc keyProc; readonly MicTest mic = new MicTest(); double micShown;

        [StructLayout(LayoutKind.Sequential)] struct RawDevice { public ushort page, usage; public uint flags; public IntPtr h; }
        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterRawInputDevices(RawDevice[] d, uint n, uint size);
        readonly Stopwatch mouseClock = Stopwatch.StartNew(); readonly Queue<double> moves = new Queue<double>(), clicks = new Queue<double>(); double lastClick = -1, shortest = double.MaxValue; int maxHz, maxCps, fastDoubles, wheel; readonly int[] buttonCount = new int[5]; bool rawOn;

        void InitInput()
        {
            Canvas cv = F<Canvas>("IKeys"); const double U = 38; double w = 0;
            for (int r = 0; r < KeyRows.Length; r++)
            {
                double x = 0, y = r * U + (r > 0 ? 8 : 0);
                foreach (string t in KeyRows[r].Split(' '))
                {
                    if (t[0] == '_') { x += double.Parse(t.Substring(1), System.Globalization.CultureInfo.InvariantCulture) * U; continue; }
                    string[] p = t.Split(':'); int code = Convert.ToInt32(p[0], 16); double kw = double.Parse(p[1], System.Globalization.CultureInfo.InvariantCulture) * U; string name; if (!KeyNames.TryGetValue(code, out name)) name = Native.KeyName((int)Native.MapVirtualKey((uint)(code & 0xFF), 1), code & 0xFF, code > 255);
                    Border b = new Border { Width = kw - 4, Height = U - 4, CornerRadius = new CornerRadius(5), Child = new TextBlock { Text = name, FontSize = name.Length > 3 ? 10 : 12.5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
                    Canvas.SetLeft(b, x); Canvas.SetTop(b, y); cv.Children.Add(b); keyCaps[code] = b; x += kw;
                }
                w = Math.Max(w, x);
            }
            cv.Width = w; cv.Height = KeyRows.Length * U + 8; PaintKeys();
            Btn("IKeyBtn").Click += delegate { if (keyHook == IntPtr.Zero) StartKeys(); else StopKeys(); };
            F<ItemsControl>("IKeyLog").ItemsSource = keys.Log; Btn("IKeyClear").Click += delegate { keys.Reset(); PaintKeys(); };
            Window.Deactivated += delegate { keys.Down.Clear(); PaintKeys(); }; keyProc = KeyHook;
            Border m = F<Border>("IMouse"); m.PreviewMouseDown += (s, e) => MouseButtonTest(e); m.PreviewMouseWheel += (s, e) => { wheel += e.Delta / 120; e.Handled = true; };
            Btn("IMouseReset").Click += delegate { Array.Clear(buttonCount, 0, 5); clicks.Clear(); maxHz = maxCps = fastDoubles = wheel = 0; shortest = double.MaxValue; lastClick = -1; };
            Btn("IsL").Click += delegate { TonePlayer.Play((i, r) => TonePlayer.Tone(i, r, 440), 1.5, true, false); }; Btn("IsR").Click += delegate { TonePlayer.Play((i, r) => TonePlayer.Tone(i, r, 440), 1.5, false, true); };
            Btn("IsB").Click += delegate { TonePlayer.Play((i, r) => TonePlayer.Tone(i, r, 440), 1.5, true, true); }; Btn("IsS").Click += delegate { if (TonePlayer.Playing) TonePlayer.Stop(); else TonePlayer.Play((i, r) => TonePlayer.Sweep(i, r, 12), 12, true, true); };
            Btn("IMic").Click += delegate { if (mic.Running) mic.Stop(); else mic.Start(); }; Btn("IPlay").Click += delegate { mic.Stop(); mic.Replay(); };
        }
        void StartKeys() { keys.Reset(); keyHook = Native.SetWindowsHookEx(13, keyProc, Native.GetModuleHandle(null), 0); if (keyHook == IntPtr.Zero) Warn(L.T("hook_fail")); PaintKeys(); }
        void StopKeys() { if (keyHook != IntPtr.Zero) Native.UnhookWindowsHookEx(keyHook); keyHook = IntPtr.Zero; keys.Down.Clear(); PaintKeys(); }
        IntPtr KeyHook(int code, IntPtr w, IntPtr l)
        {
            // Keys are held back only while Khub is in front, so shortcuts do not get in the way of the test
            if (code >= 0 && Window.IsActive)
            {
                Native.KbHook k = (Native.KbHook)Marshal.PtrToStructure(l, typeof(Native.KbHook));
                if ((k.scan & 0x200) == 0) { int c = (int)(k.scan & 0xFF) | ((k.flags & 1) != 0 ? 0x100 : 0); if (!keyCaps.ContainsKey(c) && keyCaps.ContainsKey(c ^ 0x100)) c ^= 0x100; string name = Native.KeyName((int)k.vk, (int)k.scan, (k.flags & 1) != 0); keys.Last = name + "  (VK " + k.vk + ", SC " + (k.scan & 0xFF).ToString("X2") + ")"; keys.Key(c, (k.flags & 0x80) == 0, mouseClock.ElapsedMilliseconds, name); Window.Dispatcher.BeginInvoke((Action)PaintKeys); }
                return new IntPtr(1);
            }
            return Native.CallNextHookEx(IntPtr.Zero, code, w, l);
        }
        readonly Brush KeyIdle = new SolidColorBrush(Theme.Light ? Color.FromRgb(235, 237, 243) : Color.FromRgb(35, 40, 52)), KeySeen = new SolidColorBrush(Theme.Light ? Color.FromRgb(168, 226, 212) : Color.FromRgb(35, 92, 82)), KeyDown_ = new SolidColorBrush(Theme.Light ? Color.FromRgb(178, 168, 255) : Color.FromRgb(110, 92, 240));
        void PaintKeys()
        {
            foreach (KeyValuePair<int, Border> k in keyCaps) k.Value.Background = keys.Down.Contains(k.Key) ? KeyDown_ : keys.Seen.Contains(k.Key) ? KeySeen : KeyIdle;
            bool on = keyHook != IntPtr.Zero; Btn("IKeyBtn").Content = L.T(on ? "it_kstop" : "it_kstart"); Txt("IKeyT").Text = !on && keys.Seen.Count == 0 ? L.T("it_khint") : Fmt("it_kinfo", keys.Seen.Count(keyCaps.ContainsKey), keyCaps.Count, keys.MaxDown, keys.Bounces) + (keys.Last == "" ? "" : "\n" + keys.Last);
            Show_("IKeyHist", on || keys.Log.Count > 0); bool bad = keys.Faulty.Count > 0; TextBlock f = Txt("IKeyBad"); f.Text = bad ? Fmt("it_bad", string.Join(", ", keys.Faulty.OrderByDescending(x => x.Value).Select(x => x.Key + " ×" + x.Value))) : L.T(keys.Log.Count == 0 ? "it_wait" : "it_good"); f.Foreground = (Brush)Window.FindResource(bad ? "Danger" : "Muted"); F<ScrollViewer>("IKeyScroll").ScrollToEnd();
        }
        void MouseButtonTest(MouseButtonEventArgs e)
        {
            int b = e.ChangedButton == MouseButton.Left ? 0 : e.ChangedButton == MouseButton.Right ? 1 : e.ChangedButton == MouseButton.Middle ? 2 : e.ChangedButton == MouseButton.XButton1 ? 3 : 4; buttonCount[b]++; e.Handled = true; if (b != 0) return;
            double now = mouseClock.Elapsed.TotalMilliseconds; if (lastClick >= 0) { double d = now - lastClick; shortest = Math.Min(shortest, d); if (d < 60) fastDoubles++; } lastClick = now; clicks.Enqueue(now);
        }
        void RawMouse(bool on)
        {
            if (on == rawOn || hwnd == IntPtr.Zero) return; rawOn = on; moves.Clear();
            RegisterRawInputDevices(new RawDevice[] { new RawDevice { page = 1, usage = 2, flags = on ? 0u : 1u, h = on ? hwnd : IntPtr.Zero } }, 1, (uint)Marshal.SizeOf(typeof(RawDevice)));
        }
        void InputTick()
        {
            bool visible = pages[15].IsVisible && !Demo; RawMouse(visible && Window.IsActive); if (!visible) { if (keyHook != IntPtr.Zero) StopKeys(); if (mic.Running) mic.Stop(); return; }
            double now = mouseClock.Elapsed.TotalMilliseconds; while (clicks.Count > 0 && now - clicks.Peek() > 1000) clicks.Dequeue(); while (moves.Count > 0 && now - moves.Peek() > 500) moves.Dequeue(); int hz = moves.Count * 2; maxHz = Math.Max(maxHz, hz); maxCps = Math.Max(maxCps, clicks.Count);
            Txt("IMouseT").Text = string.Join("   ", buttonCount.Select((n, i) => L.T("mb_" + i) + ": " + n)) + "\n" + Fmt("it_minfo", wheel, clicks.Count, maxCps, hz, maxHz) + "\n" + (shortest == double.MaxValue ? "" : Fmt("it_mshort", shortest.ToString("0"))) + (fastDoubles > 0 ? " · " + Fmt("it_mfault", fastDoubles) : "");
            double p = mic.Running ? mic.Peak : 0; micShown = Math.Max(p, micShown * 0.8); F<ProgressBar>("IMicBar").Value = micShown <= 0.0001 ? 0 : Math.Max(0, Math.Min(100, 100 + 20 * Math.Log10(micShown) * 100 / 60));
            Btn("IMic").Content = L.T(mic.Running ? "m_stop" : "it_mic"); Btn("IPlay").IsEnabled = mic.Rate > 0; Btn("IsS").Content = L.T(TonePlayer.Playing ? "m_stop" : "it_sweep"); Txt("IMicT").Text = mic.Error ?? TonePlayer.Error ?? L.T("it_micnote");
        }
    }
}
