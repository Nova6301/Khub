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
using System.Windows.Threading;

namespace Khub
{
    /// Plays generated sound on the default output.
    internal static class TonePlayer
    {
        static Thread th; static readonly ManualResetEvent stop = new ManualResetEvent(false); public static volatile string Error; public static volatile int Sides; public static double Volume = 0.5; // sides: 1 left, 2 right, 3 both
        public static bool Playing { get { return th != null && th.IsAlive; } }
        public static void Stop() { stop.Set(); if (th != null) th.Join(1500); }
        /// next(sample, rate) returns the value; left/right choose the channel.
        public static void Play(Func<long, int, double> next, double seconds, bool left, bool right)
        {
            Stop(); stop.Reset(); Error = null; Sides = (left ? 1 : 0) + (right ? 2 : 0);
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
        public static double Tone(long i, int rate, double hz) { return 0.24 * Volume * Math.Sin(2 * Math.PI * hz * i / rate); }
        /// Rising tone from 20 Hz to 20 kHz
        public static double Sweep(long i, int rate, double seconds) { double k = Math.Log(1000) / seconds, t = i / (double)rate; return 0.2 * Volume * Math.Sin(2 * Math.PI * 20 * (Math.Exp(k * t) - 1) / k); }
    }
    /// Shows the microphone level and keeps the last seconds in memory only.
    internal class MicTest
    {
        Thread th; readonly ManualResetEvent stop = new ManualResetEvent(false); public volatile bool Running; public volatile string Error; double peak; public int Rate; float[] ring = new float[0]; long n;
        public double Peak { get { return Interlocked.Exchange(ref peak, 0); } }
        /// device: null for the one Windows uses
        public void Start(string device)
        {
            if (Running) return; stop.Reset(); Error = null; Running = true; n = 0;
            th = new Thread(delegate()
            {
                IAudioClient c = null;
                try
                {
                    string id = device ?? Audio.DefaultInput(); if (id == null) throw new InvalidOperationException(L.T("it_nomic")); int ch, rate, k, f; long a, q; IntPtr p; c = Audio.Client(id, false, out ch, out rate); Rate = rate; ring = new float[rate * 5]; IAudioCaptureClient r = Audio.Service<IAudioCaptureClient>(c); c.Start();
                    while (!stop.WaitOne(10))
                    {
                        r.GetNextPacketSize(out k); while (k > 0) { r.GetBuffer(out p, out k, out f, out a, out q); float[] b = new float[k * ch]; if ((f & 2) == 0) Marshal.Copy(p, b, 0, b.Length); r.ReleaseBuffer(k); for (int i = 0; i < k; i++, n++) { float v = b[i * ch]; ring[n % ring.Length] = v; if (Math.Abs(v) > peak) peak = Math.Abs(v); } r.GetNextPacketSize(out k); }
                    }
                }
                catch (Exception e) { Error = e.Message; }
                finally { if (c != null) { try { c.Stop(); } catch { } Marshal.ReleaseComObject(c); } Running = false; }
            }); th.IsBackground = true; th.Start();
        }
        /// The newest moments, for the picture
        public float[] Wave(int points) { float[] r = ring; long m = n; int len = Rate / 12; if (r.Length == 0 || m < len) return new float[0]; float[] o = new float[points]; for (int i = 0; i < points; i++) o[i] = r[(m - len + (long)i * len / points) % r.Length]; return o; }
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
        public readonly HashSet<int> Down = new HashSet<int>(), Seen = new HashSet<int>(), Bad = new HashSet<int>(); public readonly Dictionary<int, int> Count = new Dictionary<int, int>(); readonly Dictionary<int, long> up = new Dictionary<int, long>(); public int MaxDown, Bounces; public string Last = "";
        public const int TwiceMs = 50; // a hand hardly ever lets go of a key and presses it again this fast
        public readonly System.Collections.ObjectModel.ObservableCollection<KeyPress> Log = new System.Collections.ObjectModel.ObservableCollection<KeyPress>(); public readonly Dictionary<string, int> Faulty = new Dictionary<string, int>();
        public void Key(int code, bool down, long ms, string name = "?")
        {
            if (!down) { KeyPress last = Log.LastOrDefault(x => x.Code == code); if (last != null && last.Hold < 0) last.Released(ms); Down.Remove(code); up[code] = ms; return; }
            if (Down.Contains(code)) return; // repeats of a held key
            long t; KeyPress p = new KeyPress { Code = code, Name = name, At = ms }; if (up.TryGetValue(code, out t)) p.Gap = ms - t;
            if (p.Gap >= 0 && p.Gap < TwiceMs) { p.Twice = true; Bounces++; Bad.Add(code); int n; Faulty.TryGetValue(name, out n); Faulty[name] = n + 1; }
            Log.Add(p); if (Log.Count > 300) Log.RemoveAt(0); Down.Add(code); Seen.Add(code); int all; Count.TryGetValue(code, out all); Count[code] = all + 1; MaxDown = Math.Max(MaxDown, Down.Count);
        }
        public void Reset() { Down.Clear(); Seen.Clear(); Bad.Clear(); Count.Clear(); up.Clear(); Log.Clear(); Faulty.Clear(); MaxDown = Bounces = 0; Last = ""; }
    }

    internal partial class MainWindow
    {
        // scan code (0x100 = extended) : width : height, "_" = gap; a full keyboard with numpad, in the American and the European shape
        static string[] KeyRows(bool iso)
        {
            return new string[] {
                "1:1 _1 3B:1 3C:1 3D:1 3E:1 _.5 3F:1 40:1 41:1 42:1 _.5 43:1 44:1 57:1 58:1 _.25 137:1 46:1 45:1",
                "29:1 2:1 3:1 4:1 5:1 6:1 7:1 8:1 9:1 A:1 B:1 C:1 D:1 E:2 _.25 152:1 147:1 149:1 _.25 145:1 135:1 37:1 4A:1",
                "F:1.5 10:1 11:1 12:1 13:1 14:1 15:1 16:1 17:1 18:1 19:1 1A:1 1B:1 " + (iso ? "1C:1.5:iso" : "2B:1.5") + " _.25 153:1 14F:1 151:1 _.25 47:1 48:1 49:1 4E:1:2",
                "3A:1.75 1E:1 1F:1 20:1 21:1 22:1 23:1 24:1 25:1 26:1 27:1 28:1 " + (iso ? "2B:1 _1.25" : "1C:2.25") + " _3.5 4B:1 4C:1 4D:1",
                (iso ? "2A:1.25 56:1" : "2A:2.25") + " 2C:1 2D:1 2E:1 2F:1 30:1 31:1 32:1 33:1 34:1 35:1 36:2.75 _1.25 148:1 _1.25 4F:1 50:1 51:1 11C:1:2",
                "1D:1.25 15B:1.25 38:1.25 39:6.25 138:1.25 15C:1.25 15D:1.25 11D:1.25 _.25 14B:1 150:1 14D:1 _.25 52:2 53:1" };
        }
        static readonly Dictionary<int, string> KeyNames = new Dictionary<int, string> { { 1, "Esc" }, { 0x0E, "⌫" }, { 0x0F, "Tab" }, { 0x3A, "Caps" }, { 0x1C, "Enter" }, { 0x11C, "Ent" }, { 0x2A, "Shift" }, { 0x36, "Shift" }, { 0x1D, "Ctrl" }, { 0x11D, "Ctrl" }, { 0x38, "Alt" }, { 0x138, "AltGr" }, { 0x15B, "Win" }, { 0x15C, "Win" }, { 0x15D, "Menu" }, { 0x39, "" },
            { 0x137, "PrtSc" }, { 0x46, "ScrLk" }, { 0x45, "Pause" }, { 0x145, "Num" }, { 0x152, "Ins" }, { 0x147, "Home" }, { 0x149, "PgUp" }, { 0x153, "Del" }, { 0x14F, "End" }, { 0x151, "PgDn" }, { 0x148, "↑" }, { 0x150, "↓" }, { 0x14B, "←" }, { 0x14D, "→" }, { 0x135, "/" }, { 0x37, "*" }, { 0x4A, "-" }, { 0x4E, "+" }, { 0x53, "." },
            { 0x47, "7" }, { 0x48, "8" }, { 0x49, "9" }, { 0x4B, "4" }, { 0x4C, "5" }, { 0x4D, "6" }, { 0x4F, "1" }, { 0x50, "2" }, { 0x51, "3" }, { 0x52, "0" } };
        readonly KeyboardState keys = new KeyboardState(); KeyboardView board; IntPtr keyHook; Native.HookProc keyProc; readonly MicTest mic = new MicTest(); double micShown;
        readonly Stopwatch mouseClock = Stopwatch.StartNew(); readonly MouseState mouse = new MouseState(); readonly PollRate poll = new PollRate(); readonly RawMouse raw = new RawMouse(); MouseView mouseView; DispatcherTimer inputMotion; double lastMotion; int gaugeTop = 1000;
        readonly TextBlock[] mouseCount = new TextBlock[6], mouseNote = new TextBlock[6], mouseState = new TextBlock[6]; readonly Border[] mouseCard = new Border[6];
        static string KeyLabel(int code) { string name; return KeyNames.TryGetValue(code, out name) ? name : Native.KeyName((int)Native.MapVirtualKey((uint)(code & 0xFF), 1), code & 0xFF, code > 255); }

        void InitInput()
        {
            board = F<KeyboardView>("IKeys"); mouseView = F<MouseView>("IMouseView"); ComboBox shape = Cmb("IShape"); shape.Items.Add(L.T("it_iso")); shape.Items.Add(L.T("it_ansi")); int lang = System.Windows.Forms.InputLanguage.CurrentInputLanguage.Culture.LCID;
            shape.SelectedIndex = Math.Max(0, Math.Min(1, Settings.Int("kb_shape", lang == 0x409 ? 1 : 0))); shape.SelectionChanged += delegate { Settings.Set("kb_shape", shape.SelectedIndex); board.Build(KeyRows(shape.SelectedIndex == 0), KeyLabel); PaintKeys(); }; board.Build(KeyRows(shape.SelectedIndex == 0), KeyLabel); PaintKeys();
            Btn("IKeyBtn").Click += delegate { if (keyHook == IntPtr.Zero) StartKeys(); else StopKeys(); };
            F<ItemsControl>("IKeyLog").ItemsSource = keys.Log; Btn("IKeyClear").Click += delegate { keys.Reset(); PaintKeys(); };
            Window.Deactivated += delegate { keys.Down.Clear(); PaintKeys(); }; keyProc = KeyHook;
            RoutedEventHandler tab = delegate { Show_("IMousePage", Checked("ITab1")); Show_("IKeyPage", Checked("ITab2")); Show_("ISoundPage", Checked("ITab3")); if (Checked("ITab3")) FillMics(); if (!Checked("ITab2") && keyHook != IntPtr.Zero) StopKeys(); if (!Checked("ITab3") && mic.Running) mic.Stop(); }; foreach (string t in new string[] { "ITab1", "ITab2", "ITab3" }) F<RadioButton>(t).Checked += tab;
            // One card for each button and one for the wheel, in the order they lie on the mouse
            int[] order = { 0, 2, 1, 4, 3, 5 }; for (int k = 0; k < 6; k++)
            {
                int b = order[k]; StackPanel p = new StackPanel(); TextBlock name = new TextBlock { Text = L.T(b == 5 ? "it_wheel" : "mb_" + b), FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis }; TextBlock n = mouseCount[b] = new TextBlock { FontSize = 26, FontWeight = FontWeights.SemiBold }, note = mouseNote[b] = new TextBlock { Style = (Style)Window.FindResource("Dim"), FontSize = 12 }, st = mouseState[b] = new TextBlock { FontSize = 12.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 7, 0, 0) };
                foreach (TextBlock t in new[] { name, n, note, st }) p.Children.Add(t); mouseCard[b] = new Border { Child = p, Padding = new Thickness(13, 10, 8, 11), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1.5), Margin = new Thickness(k % 3 == 0 ? 0 : 4, k < 3 ? 0 : 8, k % 3 == 2 ? 0 : 4, 0), Background = (Brush)Window.FindResource("Raised") }; F<Panel>("IMouseCards").Children.Add(mouseCard[b]);
            }
            Border m = F<Border>("IMouse"); m.PreviewMouseDown += (s, e) => { MousePress(ButtonIndex(e.ChangedButton)); e.Handled = true; }; Window.PreviewMouseUp += (s, e) => MouseRelease(ButtonIndex(e.ChangedButton)); m.PreviewMouseWheel += (s, e) => { MouseTurn(e.Delta / 120.0); e.Handled = true; };
            Btn("IMouseReset").Click += delegate { mouse.Reset(); PaintMouse(); }; Btn("IRateReset").Click += delegate { poll.Reset(); gaugeTop = 1000; PaintRate(); };
            Action<string, int, double> tone = (box, side, sec) => Btn(box).Click += delegate { if (TonePlayer.Playing && TonePlayer.Sides == side) TonePlayer.Stop(); else TonePlayer.Play((i, r) => TonePlayer.Tone(i, r, 440), sec, (side & 1) != 0, (side & 2) != 0); }; tone("IsL", 1, 3); tone("IsR", 2, 3); tone("IsB", 3, 3);
            Btn("IsS").Click += delegate { if (TonePlayer.Playing) TonePlayer.Stop(); else TonePlayer.Play((i, r) => TonePlayer.Sweep(i, r, 12), 12, true, true); }; Slider vol = F<Slider>("IsVol"); vol.ValueChanged += delegate { TonePlayer.Volume = vol.Value / 100; };
            Btn("IMic").Click += delegate { if (mic.Running) mic.Stop(); else { FillMics(); mic.Start(MicId); } }; ComboBox mics = Cmb("IMics"); mics.DropDownOpened += delegate { FillMics(); }; mics.SelectionChanged += delegate { if (micFill || mics.SelectedItem == null) return; Settings.Set("mic", MicId ?? ""); if (mic.Running) { mic.Stop(); mic.Start(MicId); } }; Btn("IPlay").Click += delegate { mic.Stop(); mic.Replay(); };
            inputMotion = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(15) }; inputMotion.Tick += delegate { double now = mouseClock.Elapsed.TotalSeconds; InputMotion(Math.Min(0.1, now - lastMotion)); lastMotion = now; }; PaintMouse(); PaintRate();
        }
        bool micFill; string MicId { get { AudioDevice d = Cmb("IMics").SelectedItem as AudioDevice; return d == null ? null : d.Id; } }
        /// Microphones that are plugged in now, below the one Windows uses; a remembered one that is gone falls back to it
        void FillMics()
        {
            List<AudioDevice> l; string normal = null; try { l = Audio.Inputs(); normal = Audio.DefaultInput(); } catch (Exception) { l = new List<AudioDevice>(); }
            ShowMics(l, normal, Settings.Get("mic", ""));
        }
        internal void ShowMics(List<AudioDevice> l, string normal, string chosen)
        {
            AudioDevice def = l.FirstOrDefault(d => d.Id == normal); List<AudioDevice> all = new List<AudioDevice> { new AudioDevice { Name = l.Count == 0 ? L.T("it_nomic") : L.T("it_micdef") + (def == null ? "" : ": " + def.Name) } }; all.AddRange(l);
            ComboBox c = Cmb("IMics"); micFill = true; try { c.ItemsSource = all; c.SelectedItem = all.FirstOrDefault(d => d.Id == chosen) ?? all[0]; c.IsEnabled = l.Count > 0; } finally { micFill = false; }
        }
        void StartKeys() { keys.Reset(); keyHook = Native.SetWindowsHookEx(13, keyProc, Native.GetModuleHandle(null), 0); if (keyHook == IntPtr.Zero) Warn(L.T("hook_fail")); PaintKeys(); }
        void StopKeys() { if (keyHook != IntPtr.Zero) Native.UnhookWindowsHookEx(keyHook); keyHook = IntPtr.Zero; keys.Down.Clear(); PaintKeys(); }
        IntPtr KeyHook(int code, IntPtr w, IntPtr l)
        {
            // Keys are held back only while Khub is in front, so shortcuts do not get in the way of the test
            if (code >= 0 && Window.IsActive)
            {
                Native.KbHook k = (Native.KbHook)Marshal.PtrToStructure(l, typeof(Native.KbHook));
                if ((k.scan & 0x200) == 0) { int c = (int)(k.scan & 0xFF) | ((k.flags & 1) != 0 ? 0x100 : 0); if (!board.Has(c) && board.Has(c ^ 0x100)) c ^= 0x100; string name = Native.KeyName((int)k.vk, (int)k.scan, (k.flags & 1) != 0); keys.Last = name + "  (VK " + k.vk + ", SC " + (k.scan & 0xFF).ToString("X2") + ")"; keys.Key(c, (k.flags & 0x80) == 0, mouseClock.ElapsedMilliseconds, name); Window.Dispatcher.BeginInvoke((Action)PaintKeys); }
                return new IntPtr(1);
            }
            return Native.CallNextHookEx(IntPtr.Zero, code, w, l);
        }
        internal KeyboardState Keys { get { return keys; } }
        internal void PaintKeys()
        {
            board.Show(keys); bool on = keyHook != IntPtr.Zero; Btn("IKeyBtn").Content = L.T(on ? "it_kstop" : "it_kstart"); int seen = keys.Seen.Count(board.Has);
            Txt("IKeyT").Text = on && keys.Last != "" ? keys.Last : L.T("it_khint"); Txt("IkSeen").Text = seen + " / " + board.Count; F<ProgressBar>("IkBar").Value = board.Count == 0 ? 0 : 100.0 * seen / board.Count; Txt("IkMax").Text = keys.MaxDown.ToString(); Txt("IkTwice").Text = keys.Bounces.ToString(); KeyPress held = keys.Log.LastOrDefault(x => x.Hold >= 0); Txt("IkHold").Text = held == null ? "—" : held.Hold + " ms";
            Txt("IkTwice").Foreground = (Brush)Window.FindResource(keys.Bounces > 0 ? "Danger" : "Text"); Show_("IKeyHist", on || keys.Log.Count > 0); bool bad = keys.Faulty.Count > 0; TextBlock f = Txt("IKeyBad"); f.Text = bad ? Fmt("it_bad", string.Join(", ", keys.Faulty.OrderByDescending(x => x.Value).Select(x => x.Key + " ×" + x.Value))) : L.T(keys.Log.Count == 0 ? "it_wait" : "it_good"); f.Foreground = (Brush)Window.FindResource(bad ? "Danger" : "Muted"); F<ScrollViewer>("IKeyScroll").ScrollToEnd();
        }
        static int ButtonIndex(MouseButton b) { return b == MouseButton.Left ? 0 : b == MouseButton.Right ? 1 : b == MouseButton.Middle ? 2 : b == MouseButton.XButton1 ? 3 : 4; }
        static bool Held(int b) { MouseButtonState s = b == 0 ? Mouse.LeftButton : b == 1 ? Mouse.RightButton : b == 2 ? Mouse.MiddleButton : b == 3 ? Mouse.XButton1 : Mouse.XButton2; return s == MouseButtonState.Pressed; }
        internal void MousePress(int b) { mouse.Press(b, mouseClock.Elapsed.TotalMilliseconds); mouseView.Set(b, true); PaintMouse(); }
        internal void MouseRelease(int b) { if (!mouse.Down[b]) return; mouse.Down[b] = false; mouseView.Set(b, false); PaintMouse(); }
        internal void MouseTurn(double notches) { if (notches > 0) mouse.WheelUp += Math.Max(1, (int)notches); else mouse.WheelDown += Math.Max(1, (int)-notches); mouseView.Turn(notches); PaintMouse(); }
        void PaintMouse()
        {
            Brush accent = (Brush)Window.FindResource("Accent"), edge = (Brush)Window.FindResource("Line"), danger = (Brush)Window.FindResource("Danger"), muted = (Brush)Window.FindResource("Muted"), good = Ink.Solid(Theme.Light ? Color.FromRgb(14, 122, 88) : Color.FromRgb(74, 214, 160));
            for (int b = 0; b < 6; b++)
            {
                bool wheel = b == 5; int n = wheel ? mouse.WheelUp + mouse.WheelDown : mouse.Count[b], bad = wheel ? 0 : mouse.Twice[b]; bool ok = wheel ? mouse.WheelUp > 0 && mouse.WheelDown > 0 : n > 0;
                mouseCount[b].Text = n.ToString(); mouseNote[b].Text = wheel ? "↑ " + mouse.WheelUp + "   ↓ " + mouse.WheelDown : Fmt("it_dbl", bad); mouseState[b].Text = L.T(bad > 0 ? "it_faulty" : ok ? "it_works" : wheel && n > 0 ? "it_other" : "it_untried"); mouseState[b].Foreground = bad > 0 ? danger : ok ? good : muted; mouseCard[b].BorderBrush = !wheel && mouse.Down[b] ? accent : bad > 0 ? danger : edge;
            }
            Txt("IMouseT").Text = Fmt("it_cps", mouse.Cps(mouseClock.Elapsed.TotalMilliseconds), mouse.BestCps) + (mouse.Shortest < 5000 ? "   ·   " + Fmt("it_mshort", mouse.Shortest.ToString("0")) : "");
        }
        internal PollRate Poll { get { return poll; } } internal double InputClock { get { return mouseClock.Elapsed.TotalMilliseconds; } }
        internal void PaintRate()
        {
            PollView v = poll.Read(mouseClock.Elapsed.TotalMilliseconds); while (gaugeTop < 8000 && (v.Best > gaugeTop * 1.15 || v.Usual > gaugeTop)) gaugeTop *= 2; F<RateGauge>("IRate").Set(v.Now, gaugeTop); F<RateGraph>("IRateGraph").Set(v, gaugeTop);
            Txt("IrUsual").Text = v.Usual > 0 ? v.Usual + " Hz" : "—"; Txt("IrBest").Text = v.Best > 0 ? v.Best + " Hz" : "—"; Txt("IrAvg").Text = v.Average > 0 ? v.Average.ToString("0") + " Hz" : "—"; Txt("IrSteady").Text = v.Usual > 0 ? L.Pct(v.Steady.ToString("0")) : "—"; Txt("IrGap").Text = v.Usual > 0 ? Fmt("it_every", (1000.0 / v.Usual).ToString("0.###")) : L.T("it_rhint");
        }
        /// Moves the drawings on; everything that is still costs nothing
        internal void InputMotion(double dt)
        {
            if (Checked("ITab1")) { for (int b = 0; b < 5; b++) if (mouse.Down[b] && !TestMode && !Held(b)) MouseRelease(b); mouseView.Step(dt); F<RateGauge>("IRate").Step(dt); }
            else if (Checked("ITab2")) board.Step(dt);
            else { bool on = TonePlayer.Playing; int side = on ? TonePlayer.Sides : 0; WaveView l = F<WaveView>("IwL"), r = F<WaveView>("IwR"); l.Play((side & 1) != 0); r.Play((side & 2) != 0); l.Step(dt); r.Step(dt); HeadsetView head = F<HeadsetView>("IHeadset"); if (!TestMode) head.Set((side & 1) != 0, (side & 2) != 0, mic.Running ? F<ProgressBar>("IMicBar").Value / 100 : 0); head.Step(dt); if (mic.Running) F<WaveView>("IwM").Real(mic.Wave(121)); }
        }
        void InputTick()
        {
            bool visible = pages[15].IsVisible && !Demo, move = visible && Checked("ITab1") && Window.IsActive && !TestMode; if (move) raw.Start(() => poll.Add(mouseClock.Elapsed.TotalMilliseconds)); else raw.Stop(); if (inputMotion.IsEnabled != visible) { lastMotion = mouseClock.Elapsed.TotalSeconds; inputMotion.IsEnabled = visible; }
            if (!visible) { if (keyHook != IntPtr.Zero) StopKeys(); if (mic.Running) mic.Stop(); return; }
            if (Checked("ITab1")) { PaintMouse(); if (!TestMode) PaintRate(); return; } if (!Checked("ITab3")) return;
            double p = mic.Running ? mic.Peak : 0; micShown = Math.Max(p, micShown * 0.8); F<ProgressBar>("IMicBar").Value = micShown <= 0.0001 ? 0 : Math.Max(0, Math.Min(100, 100 + 20 * Math.Log10(micShown) * 100 / 60)); int side = TonePlayer.Playing ? TonePlayer.Sides : 0;
            Btn("IMic").Content = L.T(mic.Running ? "m_stop" : "it_mic"); Btn("IPlay").IsEnabled = mic.Rate > 0; Btn("IsL").Content = L.T(side == 1 ? "m_stop" : "it_left"); Btn("IsR").Content = L.T(side == 2 ? "m_stop" : "it_right"); Txt("IMicT").Text = mic.Error ?? TonePlayer.Error ?? L.T("it_micnote");
        }
    }
}
