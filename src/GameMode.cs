using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Khub
{
    /// Every frame of a whole session in a table of 0.1 ms steps, so hours of play need no more memory than a minute
    internal class FrameLog
    {
        readonly int[] steps = new int[5000]; double last = -1, mean; public long Frames; public double Seconds; public int Stutters; readonly object gate = new object(); readonly List<double[]> hitches = new List<double[]>();
        public void Add(double t)
        {
            lock (gate)
            {
                double d = t - last; last = t; if (d <= 0 || d > 2) { mean = 0; return; } // first frame, or a pause such as loading and switching windows
                Frames++; Seconds += d; steps[Math.Min(steps.Length - 1, (int)(d * 10000))]++;
                if (mean > 0 && d > 0.02 && d > mean * 2.5) { Stutters++; if (hitches.Count < 20000) hitches.Add(new double[] { t, d }); } else mean = mean == 0 ? d : mean * 0.95 + d * 0.05; // a hitch must not raise the level it is measured against
            }
        }
        public double Avg { get { lock (gate) return Seconds > 0 ? Frames / Seconds : 0; } }
        /// Stutters that ended before a moment, as time and length; they are handed out once
        public List<double[]> Hitches(double before) { lock (gate) { List<double[]> r = hitches.Where(x => x[0] < before).ToList(); hitches.RemoveAll(x => x[0] < before); return r; } }
        /// Rate of the slowest share of frames: 0.01 for the 1% low
        public double Low(double share)
        {
            lock (gate)
            {
                long want = Math.Max(1, (long)(Frames * share)), left = want; double time = 0; if (Frames < 100) return 0;
                for (int i = steps.Length - 1; i >= 0 && left > 0; i--) { long n = Math.Min(left, steps[i]); time += n * (i + 0.5) / 10000; left -= n; } return time > 0 ? want / time : 0;
            }
        }
    }

    /// Says in one word what holds the frame rate back
    internal static class Limit
    {
        public static readonly string[] All = { "heat", "vram", "ram", "gpu", "cpu", "cap", "none" };
        static readonly double[] Caps = { 30, 60, 72, 75, 90, 100, 120, 144, 160, 165, 170, 175, 180, 200, 240, 280, 360 };
        static double Avg(IEnumerable<HwSample> l, Func<HwSample, double> f) { return l.Select(f).Where(x => !double.IsNaN(x)).DefaultIfEmpty(double.NaN).Average(); }
        static bool Over(double v, double limit) { return !double.IsNaN(v) && v >= limit; }
        /// fps and low are 0 when they are not measured; hz is the refresh rate of the screen or 0
        public static string Find(IList<HwSample> l, double fps, double low, double hz)
        {
            if (l.Count == 0) return "none"; double gpu = Avg(l, x => x.GpuLoad), cpu = Avg(l, x => x.CpuLoad), top = Avg(l, x => x.CpuTop);
            if (Over(Avg(l, x => x.CpuTemp), 97) || Over(Avg(l, x => x.GpuHot), 107) || Over(Avg(l, x => x.GpuTemp), 88)) return "heat";
            if (Over(Avg(l, x => x.VramLoad), 96)) return "vram"; if (Over(Avg(l, x => x.RamLoad), 94)) return "ram"; if (Over(gpu, 93)) return "gpu";
            if (fps > 0 && low > fps * 0.8 && Caps.Concat(new double[] { hz, hz - 3 }).Any(c => c > 0 && Math.Abs(fps - c) <= Math.Max(1, c * 0.012))) return "cap";
            if (Over(top, 93) || Over(cpu, 90)) return "cpu"; if (fps > 0 && !double.IsNaN(gpu) && gpu < 85) return "cpu"; return "none"; // not the card and no cap: the game waits for the processor
        }
    }

    /// One finished game
    public class GameRun
    {
        public DateTime When; public int Seconds; public string Exe = ""; public double Avg, Low, Low01, CpuTemp, GpuTemp, Hot, VramTemp, GpuLoad, CpuLoad; public int Stutters; public Dictionary<string, int> Limits = new Dictionary<string, int>(); internal GameRun Before; List<Suspect> causes = new List<Suspect>(); List<Hitch> hitches = new List<Hitch>();
        /// What else ran during the stutters, and the worst ones with their time
        public List<Suspect> Causes { get { return causes; } set { causes = value; } }
        public List<Hitch> Hitches { get { return hitches; } set { hitches = value; } }
        public string CauseVis { get { return causes.Count > 0 ? "Visible" : "Collapsed"; } }
        public string Name { get; set; }
        static string N(double v) { return (double.IsNaN(v) ? 0 : v).ToString("0.#", CultureInfo.InvariantCulture); }
        static double P(string s) { double v; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : 0; }
        static string Clean(string s) { return (s ?? "").Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' '); }
        internal string Line() { return string.Join("\t", When.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture), Seconds.ToString(CultureInfo.InvariantCulture), Clean(Name), Clean(Exe), N(Avg), N(Low), N(Low01), Stutters.ToString(CultureInfo.InvariantCulture), N(CpuTemp), N(GpuTemp), N(Hot), N(VramTemp), N(CpuLoad), N(GpuLoad), string.Join(",", Limits.Select(x => x.Key + ":" + x.Value)), Suspects.Save(causes), Suspects.Save(hitches)); }
        internal static GameRun Parse(string s)
        {
            string[] a = s.Split('\t'); DateTime t; if (a.Length < 15 || !DateTime.TryParseExact(a[0], "yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out t)) return null;
            GameRun r = new GameRun { When = t, Seconds = (int)P(a[1]), Name = a[2], Exe = a[3], Avg = P(a[4]), Low = P(a[5]), Low01 = P(a[6]), Stutters = (int)P(a[7]), CpuTemp = P(a[8]), GpuTemp = P(a[9]), Hot = P(a[10]), VramTemp = P(a[11]), CpuLoad = P(a[12]), GpuLoad = P(a[13]) };
            foreach (string x in a[14].Split(',')) { string[] p = x.Split(':'); if (p.Length == 2) r.Limits[p[0]] = (int)P(p[1]); } if (a.Length >= 17) { r.causes = Suspects.ReadSuspects(a[15]); r.hitches = Suspects.ReadHitches(a[16]); } return r;
        }
        static string FilePath { get { return Path.Combine(Settings.Dir, "games.txt"); } }
        internal void Save() { try { Directory.CreateDirectory(Settings.Dir); File.AppendAllText(FilePath, Line() + Environment.NewLine); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        /// Newest first, each with the previous run of the same game
        internal static List<GameRun> All() { try { return File.Exists(FilePath) ? Link(File.ReadAllLines(FilePath).Select(Parse).Where(x => x != null)) : new List<GameRun>(); } catch (IOException) { return new List<GameRun>(); } }
        internal static List<GameRun> Link(IEnumerable<GameRun> l) { List<GameRun> r = l.OrderByDescending(x => x.When).Take(200).ToList(); for (int i = 0; i < r.Count; i++) r[i].Before = r.Skip(i + 1).FirstOrDefault(x => x.Exe == r[i].Exe && x.Avg > 0); return r; }
        internal static void Clear() { try { File.Delete(FilePath); } catch (IOException) { } }

        internal string Main { get { return Limits.Where(x => x.Key != "none").OrderByDescending(x => x.Value).Select(x => x.Key).FirstOrDefault() ?? "none"; } }
        public string WhenText { get { return When.ToString("dd.MM.yyyy HH:mm") + " · " + (Seconds >= 3600 ? string.Format(L.T("gr_hours"), Seconds / 3600, Seconds / 60 % 60) : string.Format(L.T("st_min"), Math.Max(1, Seconds / 60))); } }
        public string AvgText { get { return Avg > 0 ? Avg.ToString("0") : "—"; } }
        public string LowText { get { return Low > 0 ? Low.ToString("0") : "—"; } }
        public string StutterText { get { return Avg > 0 ? Stutters.ToString("N0") : "—"; } }
        static string T(double v) { return v > 0 ? v.ToString("0") + " °C" : "—"; }
        public string GpuText { get { return T(GpuTemp); } }
        public string GpuSub { get { return Hot > 0 ? "Hotspot " + T(Hot) : ""; } }
        public string CpuText { get { return T(CpuTemp); } }
        /// The answer to "what slows me down", and what to do about it
        public string Verdict { get { int p; Limits.TryGetValue(Main, out p); return (Main == "none" ? "" : string.Format(L.T("gl_share"), L.Pct(p), L.T("gl_" + Main)) + " ") + L.T("gd_" + Main); } }
        public string Change { get { if (Before == null || Avg <= 0) return ""; double d = 100 * (Avg - Before.Avg) / Before.Avg; return Math.Abs(d) < 3 ? L.T("gr_same") : string.Format(L.T("gr_change"), (d > 0 ? "+" : "−") + L.Pct(Math.Abs(d).ToString("0"))); } }
        public string ChangeVis { get { return Change == "" ? "Collapsed" : "Visible"; } }
    }

    /// Power plan for games; what was active before is remembered and always comes back
    internal static class GamePower
    {
        [DllImport("powrprof.dll")] static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr scheme);
        [DllImport("powrprof.dll")] static extern uint PowerSetActiveScheme(IntPtr root, ref Guid scheme);
        [DllImport("powrprof.dll")] static extern uint PowerEnumerate(IntPtr root, IntPtr scheme, IntPtr sub, uint access, uint index, byte[] buffer, ref uint size);
        [DllImport("powrprof.dll")] static extern uint PowerGetActualOverlayScheme(out Guid mode);
        [DllImport("powrprof.dll")] static extern uint PowerSetActiveOverlayScheme(Guid mode);
        [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);
        public static readonly Guid Saver = new Guid("a1841308-3541-4fab-bc81-f71556f20b4a"), High = new Guid("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c"), Balanced = new Guid("381b4222-f694-41f0-9685-ff5bb260df2e"), Best = new Guid("ded574b5-45a0-4f42-8737-46345c09c238");
        public static Guid Active() { IntPtr p; if (PowerGetActiveScheme(IntPtr.Zero, out p) != 0) return Guid.Empty; try { return (Guid)Marshal.PtrToStructure(p, typeof(Guid)); } finally { LocalFree(p); } }
        internal static bool Has(Guid g) { for (uint i = 0; ; i++) { byte[] b = new byte[16]; uint n = 16; if (PowerEnumerate(IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 16, i, b, ref n) != 0) return false; if (new Guid(b) == g) return true; } }
        /// Uses the high performance plan if this PC has it, otherwise Windows' "best performance" mode. Returns false if nothing had to change.
        public static bool Begin()
        {
            if (Settings.Get("gm_back", "") != "") return true; Guid now = Active(); if (now == Guid.Empty || now == High) return false;
            if (Has(High)) { Settings.Set("gm_back", "plan:" + now); Settings.Save(); Guid h = High; if (PowerSetActiveScheme(IntPtr.Zero, ref h) == 0) return true; Settings.Set("gm_back", ""); Settings.Save(); return false; }
            try { Guid mode; if (PowerGetActualOverlayScheme(out mode) != 0 || mode == Best) return false; Settings.Set("gm_back", "mode:" + mode); Settings.Save(); if (PowerSetActiveOverlayScheme(Best) == 0) return true; Settings.Set("gm_back", ""); Settings.Save(); } catch (EntryPointNotFoundException) { }
            return false;
        }
        /// Also runs when Khub starts, in case it was closed during a game. A plan the user picked meanwhile is left alone.
        public static void End()
        {
            string s = Settings.Get("gm_back", ""); if (s == "") return; Settings.Set("gm_back", ""); Settings.Save(); Guid g; if (s.Length < 6 || !Guid.TryParse(s.Substring(5), out g)) return;
            if (s.StartsWith("plan:")) { if (Active() == High) PowerSetActiveScheme(IntPtr.Zero, ref g); } else try { Guid now; if (PowerGetActualOverlayScheme(out now) == 0 && now == Best) PowerSetActiveOverlayScheme(g); } catch (EntryPointNotFoundException) { }
        }
    }

    /// Notices games and collects their report. Reads only; nothing is added to the game.
    internal class GameWatch
    {
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Box r);
        [StructLayout(LayoutKind.Sequential)] struct Box { public int L, T, R, B; }
        static readonly string[] Libraries = { "\\steamapps\\common\\", "\\epic games\\", "\\xboxgames\\", "\\riot games\\", "\\gog galaxy\\games\\", "\\gog games\\", "\\ubisoft game launcher\\games\\", "\\ea games\\", "\\origin games\\", "\\rockstar games\\", "\\battle.net\\", "\\overwatch", "\\world of warcraft", "\\call of duty", "\\.minecraft\\", "\\roblox\\" };
        static readonly HashSet<string> Never = new HashSet<string>("chrome msedge firefox opera brave vivaldi explorer vlc mpc-hc64 mpc-be64 potplayermini64 wmplayer video.ui netflix spotify discord obs64 powerpnt winword excel acrobat acrord32 code devenv photoshop premiere afterfx resolve blender mstsc vmconnect vmware virtualboxvm khub khubtests wallpaper32 wallpaper64 steam steamwebhelper epicgameslauncher riotclientux battle.net lockapp searchhost shellexperiencehost claude zoom teams ms-teams photos".Split(' '), StringComparer.OrdinalIgnoreCase);
        public static bool InLibrary(string path) { string p = path.ToLowerInvariant(); return Libraries.Any(p.Contains); }
        /// A program from a game library needs some work for the graphics card; any other one must also fill the screen
        public static bool IsGame(string path, bool full, double gpu) { string n = Path.GetFileNameWithoutExtension(path); if (Never.Contains(n) || path.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase)) return false; return InLibrary(path) ? gpu >= 12 : full && gpu >= 30; }

        readonly ManualResetEvent stop = new ManualResetEvent(false); Thread th; readonly FpsMonitor fps; public Action<string> Began; public Action<GameRun> Ended; public Func<bool> Wanted; public volatile string Playing; public volatile int PlayingPid;
        public GameWatch(FpsMonitor f) { fps = f; }
        public void Start() { th = new Thread(Run) { IsBackground = true, Name = "Games", Priority = ThreadPriority.BelowNormal }; th.Start(); }
        public void Stop() { stop.Set(); if (th != null) th.Join(4000); }
        static bool Full(IntPtr h) { Box r; if (!GetWindowRect(h, out r)) return false; System.Drawing.Rectangle b = System.Windows.Forms.Screen.FromHandle(h).Bounds; return r.L <= b.Left && r.T <= b.Top && r.R >= b.Right && r.B >= b.Bottom; }
        void Run()
        {
            int hits = 0, lastPid = 0;
            while (!stop.WaitOne(3000))
                try
                {
                    if (!Wanted()) { hits = 0; continue; } IntPtr h = Native.GetForegroundWindow(); uint p; Native.GetWindowThreadProcessId(h, out p); if (p == 0) { hits = 0; continue; }
                    string path = Speed.PathOf((int)p); if (path == null || Never.Contains(Path.GetFileNameWithoutExtension(path))) { hits = 0; continue; } bool full = Full(h); if (!full && !InLibrary(path)) { hits = 0; continue; }
                    if (p != lastPid) { hits = 0; lastPid = (int)p; } if (!IsGame(path, full, Speed.GpuOf((int)p))) { hits = 0; continue; } if (++hits < 3) continue; hits = 0; Follow((int)p, path);
                }
                catch (Exception e) { CrashLog.Write(e, "games"); hits = 0; if (stop.WaitOne(60000)) return; }
        }
        void Follow(int pid, string path)
        {
            string name = Path.GetFileNameWithoutExtension(path); try { string d = FileVersionInfo.GetVersionInfo(path).ProductName; if (!string.IsNullOrWhiteSpace(d) && d.Length < 60 && d.IndexOf("Unreal", StringComparison.OrdinalIgnoreCase) < 0 && d != "BootstrapPackagedGame") name = d.Trim(); } catch (IOException) { }
            GameRun r = new GameRun { When = DateTime.Now, Name = name, Exe = Path.GetFileName(path).ToLowerInvariant() }; FrameLog log = new FrameLog(); Playing = name; PlayingPid = pid; if (Began != null) Began(name); fps.Watch(pid, log); Suspects who = App.Admin ? new Suspects(pid, log) : null; if (who != null) who.Start();
            List<HwSample> near = new List<HwSample>(); Dictionary<string, int> count = new Dictionary<string, int>(); double cpu = 0, gpu = 0; int n = 0, active = 0; HwSample s = new HwSample(); int hz = Refresh();
            try
            {
                using (Process p = Process.GetProcessById(pid))
                    while (!stop.WaitOne(1000) && Wanted() && Alive(p))
                    {
                        uint front; Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out front); if (front != pid) { near.Clear(); continue; } // another window is in front: do not mix it in
                        s = SensorHub.Fast(s, true); if (who != null) who.Hardware = s; near.Add(s); if (near.Count > 5) near.RemoveAt(0); active++; Peak(r, s); if (!double.IsNaN(s.CpuLoad)) { cpu += s.CpuLoad; gpu += double.IsNaN(s.GpuLoad) ? 0 : s.GpuLoad; n++; }
                        if (near.Count == 5) { FrameView v = fps.View(pid); string w = Limit.Find(near, v.Fps, v.Low, hz); int c; count.TryGetValue(w, out c); count[w] = c + 1; }
                    }
            }
            catch (ArgumentException) { }
            finally { fps.Watch(0, null); if (who != null) who.Stop(); Playing = null; PlayingPid = 0; }
            if (who != null) who.Finish(r);
            r.Seconds = active; r.Avg = log.Avg; r.Low = log.Low(0.01); r.Low01 = log.Low(0.001); r.Stutters = log.Stutters; if (n > 0) { r.CpuLoad = cpu / n; r.GpuLoad = gpu / n; } int all = count.Values.Sum(); foreach (KeyValuePair<string, int> x in count) r.Limits[x.Key] = (int)Math.Round(100.0 * x.Value / Math.Max(1, all));
            bool keep = active >= 120; if (keep) r.Save(); if (Ended != null) Ended(keep ? r : null);
        }
        static bool Alive(Process p) { try { return !p.HasExited; } catch (System.ComponentModel.Win32Exception) { return Process.GetProcesses().Any(x => x.Id == p.Id); } catch (InvalidOperationException) { return false; } }
        internal static void Peak(GameRun r, HwSample s) { Func<double, double, double> m = (a, b) => double.IsNaN(b) ? a : Math.Max(a, b); r.CpuTemp = m(r.CpuTemp, s.CpuTemp); r.GpuTemp = m(r.GpuTemp, s.GpuTemp); r.Hot = m(r.Hot, s.GpuHot); r.VramTemp = m(r.VramTemp, s.VramTemp); }
        [DllImport("gdi32.dll")] static extern int GetDeviceCaps(IntPtr dc, int i);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        internal static int Refresh() { IntPtr dc = GetDC(IntPtr.Zero); try { return GetDeviceCaps(dc, 116); } finally { ReleaseDC(IntPtr.Zero, dc); } }
    }

    internal partial class MainWindow
    {
        GameWatch watchGames; bool trackFps;
        void InitGames()
        {
            Switch("UWatch", Opt("gm_watch", true), v => Settings.Set("gm_watch", v ? 1 : 0)); Switch("UMode", Opt("gm_mode", false), v => { Settings.Set("gm_mode", v ? 1 : 0); if (!v) GamePower.End(); });
            Show_("UAdminCard", !App.Admin); Btn("UAdmin").Click += delegate { Persist(); App.Restart(true); }; Btn("UClear").Click += delegate { if (Ask(L.T("gr_clearask"))) { GameRun.Clear(); LoadGames(); } };
            if (TestMode) return; GamePower.End(); // left over if Khub was closed during a game
            watchGames = new GameWatch(fps) { Wanted = () => Opt("gm_watch", true) || Opt("gm_mode", false) }; watchGames.Began = n => Window.Dispatcher.BeginInvoke((Action)(() => GameBegan(n))); watchGames.Ended = r => Window.Dispatcher.BeginInvoke((Action)(() => GameEnded(r))); watchGames.Start();
        }
        async void GameBegan(string name)
        {
            UseFps(true); Txt("UState").Text = Fmt("gr_now", name); if (!Opt("gm_mode", false)) return; bool power = GamePower.Begin(); List<ProcItem> l = await Task.Run(() => Speed.Snapshot()); int n = l.Count(x => x.Suggested);
            if (power) History.Add("game", Fmt("gm_on_h", name), ""); if (n > 0) Notify(L.T("gm_on_t"), Fmt("gm_close", n), () => Go(10));
        }
        void GameEnded(GameRun r)
        {
            UseFps(false); GamePower.End(); Txt("UState").Text = L.T("gr_wait"); if (r == null || !Opt("gm_watch", true)) return; LoadGames();
            Suspect top = r.Causes.FirstOrDefault(x => x.Kind != "self");
            Notify(Fmt("gr_ready", r.Name), (r.Avg > 0 ? Fmt("gr_short", r.Avg.ToString("0"), r.Low.ToString("0")) + " · " : "") + L.T("s_gpu") + " " + r.GpuText + (top == null ? "" : "\n" + Fmt("gr_culprit", top.Text)), () => Go(22));
        }
        /// The overlay and the report share one measurement; it ends when neither needs it
        void UseFps(bool on) { trackFps = on; if (!App.Admin) return; if (on) fpsTask = fpsTask.ContinueWith(t => fps.Start()); else if (overlay == null) fpsTask = fpsTask.ContinueWith(t => fps.Stop()); }
        void LoadGames() { if (!Demo) ShowGames(GameRun.All()); }
        internal void ShowGames(List<GameRun> l) { F<ItemsControl>("UList").ItemsSource = l; Show_("UEmpty", l.Count == 0); Btn("UClear").IsEnabled = l.Count > 0; if (Txt("UState").Text == "") Txt("UState").Text = L.T("gr_wait"); }
        void StopGames() { if (watchGames != null) watchGames.Stop(); GamePower.End(); }
    }
}
