using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;

namespace Khub
{
    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionManager2 { void GetAudioSessionControl(IntPtr id, int f, out IntPtr c); void GetSimpleAudioVolume(IntPtr id, int f, out IntPtr v); void GetSessionEnumerator(out IAudioSessionEnumerator e); }
    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionEnumerator { void GetCount(out int n); void GetSession(int i, out IAudioSessionControl2 s); }
    [ComImport, Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionControl2
    {
        void GetState(out int s); void GetDisplayName(out IntPtr p); void SetDisplayName(IntPtr p, IntPtr c); void GetIconPath(out IntPtr p); void SetIconPath(IntPtr p, IntPtr c); void GetGroupingParam(out Guid g); void SetGroupingParam(IntPtr g, IntPtr c); void Register(IntPtr n); void Unregister(IntPtr n);
        void GetSessionIdentifier(out IntPtr p); void GetSessionInstanceIdentifier(out IntPtr p); [PreserveSig] int GetProcessId(out uint pid);
    }

    /// Makes room without closing what the user has open. Programs that wait give back the memory they are not using: Windows compresses it or writes it away and
    /// brings it back when it is needed. Programs without a window also run in the energy saving way of Windows, and a few helpers of Windows and other makers that start again by themselves are closed.
    internal static class Relief
    {
        internal class Item { public int Pid; public string Path, Name; public long Ram, Cpu, Born; public double Load; public bool Window, Front, Sound; }
        internal class Result { public long Before, After, Total; public int Trimmed, Calmed; public List<string> Closed = new List<string>(); }

        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr h, out long c, out long e, out long k, out long u);
        [DllImport("psapi.dll")] static extern bool EmptyWorkingSet(IntPtr h);
        [StructLayout(LayoutKind.Sequential)] struct Throttle { public uint Version, Control, State; }
        [DllImport("kernel32.dll")] static extern bool SetProcessInformation(IntPtr process, int kind, ref Throttle t, int size);
        [DllImport("kernel32.dll")] static extern bool SetPriorityClass(IntPtr h, uint c);
        [DllImport("kernel32.dll")] static extern uint GetPriorityClass(IntPtr h);
        delegate bool EnumProc(IntPtr h, IntPtr p);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr p);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int size);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateFile(string n, uint a, uint s, IntPtr x, uint d, uint f, IntPtr t);
        [DllImport("kernel32.dll")] static extern bool DeviceIoControl(IntPtr h, uint c, byte[] i, int il, byte[] o, int ol, out int r, IntPtr ov);

        /// Helpers that nobody misses and that come back when they are wanted
        internal static readonly HashSet<string> Helpers = Set("widgets widgetservice widgetboard microsoftstartfeedprovider ccxprocess adobenotificationclient jusched jucheck skypeapp cortana gamebarpresencewriter");
        /// Must answer at once or do steady work: recorders, voice, fans and lights, wallpapers, remote control, virtual machines, terminals and what is started in them
        static readonly HashSet<string> Steady = Set("obs64 obs32 kadraj medal medalencoder streamlabs xsplit.core action bandicam amdrsserv amdrssrcext radeonsoftware nvcontainer nvidia share nvidia overlay discord teamspeak ts3client_win64 mumble zoom teams ms-teams skype kcord wallpaper32 wallpaper64 rainmeter translucenttb msiafterburner rtss fancontrol icue lghub lghub_agent razer synapse 3 nzxt cam signalrgb armourycrate steelseriesgg anydesk teamviewer parsec sunshine rustdesk vmware-vmx virtualboxvm qemu-system-x86_64 vmmem docker desktop audacity audacity4 reaper fl64 ableton live studio pro voicemeeter equalizerapo cmd powershell pwsh bash windowsterminal conhost node python python3 java javaw cargo rustc cl msbuild dotnet git ffmpeg qbittorrent utorrent khub khubtests khubmouse");
        static HashSet<string> Set(string s) { return new HashSet<string>(s.Split(' '), StringComparer.OrdinalIgnoreCase); }
        static bool IsSteady(string name) { return Steady.Contains(name) || Steady.Contains(name.Split(' ')[0]); }

        /// Every program of the user, the newest window order first. Two readings give the load.
        internal static List<Item> Look(int span)
        {
            Dictionary<int, long> first = new Dictionary<int, long>(); foreach (Item x in Read()) first[x.Pid] = x.Cpu; Stopwatch w = Stopwatch.StartNew(); Thread.Sleep(span); double ticks = 0; List<Item> l = Read(); ticks = w.Elapsed.Ticks * (double)Environment.ProcessorCount;
            foreach (Item x in l) { long o; x.Load = first.TryGetValue(x.Pid, out o) ? Math.Max(0, 100.0 * (x.Cpu - o) / ticks) : 100; }
            int own = Process.GetCurrentProcess().Id; Dictionary<int, Item> by = l.ToDictionary(x => x.Pid); HashSet<string> shown = new HashSet<string>(StringComparer.OrdinalIgnoreCase); string front = null;
            EnumWindows((h, p) =>
            {
                uint pid; int hidden; if (!IsWindowVisible(h) || GetWindowTextLength(h) == 0 || DwmGetWindowAttribute(h, 14, out hidden, 4) == 0 && hidden != 0) return true; Native.GetWindowThreadProcessId(h, out pid); Item x;
                if (pid == own || !by.TryGetValue((int)pid, out x)) return true; shown.Add(x.Path); if (front == null) front = x.Path; return true; // Khub itself is in front when the button is pressed: the next window is the one in use
            }, IntPtr.Zero);
            HashSet<int> loud = Playing(); HashSet<string> loudPath = new HashSet<string>(l.Where(x => loud.Contains(x.Pid)).Select(x => x.Path), StringComparer.OrdinalIgnoreCase);
            foreach (Item x in l) { x.Window = shown.Contains(x.Path); x.Front = x.Path.Equals(front, StringComparison.OrdinalIgnoreCase); x.Sound = loudPath.Contains(x.Path); } return l;
        }
        static List<Item> Read()
        {
            List<Item> r = new List<Item>(); foreach (Process p in Process.GetProcesses()) using (p)
                    try
                    {
                        if (p.SessionId == 0) continue; string path = Speed.PathOf(p.Id); if (path == null) continue; bool help = Helpers.Contains(p.ProcessName); if (!help && Speed.Protected(path, p.SessionId)) continue;
                        IntPtr h = OpenProcess(0x1000, false, p.Id); if (h == IntPtr.Zero) continue; long c, e, k, u; try { GetProcessTimes(h, out c, out e, out k, out u); } finally { CloseHandle(h); }
                        r.Add(new Item { Pid = p.Id, Path = path, Name = p.ProcessName, Ram = p.WorkingSet64, Cpu = k + u, Born = c });
                    }
                    catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }
            return r;
        }
        /// Programs that play or record sound at this moment
        static HashSet<int> Playing()
        {
            HashSet<int> r = new HashSet<int>(); try { foreach (AudioDevice d in Audio.Outputs().Concat(Audio.Inputs())) try
                        {
                            object o; Audio.Open(d.Id).Activate(typeof(IAudioSessionManager2).GUID, 23, IntPtr.Zero, out o); IAudioSessionEnumerator e; ((IAudioSessionManager2)o).GetSessionEnumerator(out e); int n; e.GetCount(out n);
                            for (int i = 0; i < n; i++) { IAudioSessionControl2 s; int st; uint pid; e.GetSession(i, out s); s.GetState(out st); if (st == 1 && s.GetProcessId(out pid) >= 0) r.Add((int)pid); }
                        }
                        catch (COMException) { } }
            catch (COMException) { } return r;
        }

        /// May this program give memory back? Not the one in use, not a game, and not one that is working.
        internal static bool CanTrim(Item x, bool slowDisk) { return !x.Front && !x.Sound && x.Load < 1.5 && x.Ram > 8 << 20 && !Game(x.Path) && !(slowDisk && x.Window) && !Recorder(x.Name); }
        static bool Recorder(string n) { return n.StartsWith("obs", StringComparison.OrdinalIgnoreCase) || n.Equals("kadraj", StringComparison.OrdinalIgnoreCase) || n.StartsWith("medal", StringComparison.OrdinalIgnoreCase) || n.StartsWith("vmware-vmx", StringComparison.OrdinalIgnoreCase) || n.StartsWith("wallpaper", StringComparison.OrdinalIgnoreCase) || n.StartsWith("khub", StringComparison.OrdinalIgnoreCase); }
        static bool Game(string path) { return GameWatch.InLibrary(path); }
        /// May this program run in the energy saving way? Only when it has no window at all and nothing depends on its speed.
        internal static bool CanCalm(Item x) { return !x.Window && !x.Front && !x.Sound && !Game(x.Path) && !IsSteady(x.Name); }
        internal static bool CanClose(Item x) { return Helpers.Contains(x.Name) && !x.Window && !x.Front && !x.Sound && x.Load < 1.5; }

        /// On a hard disk it takes long to bring memory back, so programs with a window keep theirs there
        internal static bool SlowDisk()
        {
            IntPtr h = CreateFile(@"\\.\" + Environment.SystemDirectory.Substring(0, 2), 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero); if (h == new IntPtr(-1)) return true;
            try { byte[] i = new byte[12], o = new byte[12]; i[0] = 7; int n; return !DeviceIoControl(h, 0x2D1400, i, 12, o, 12, out n, IntPtr.Zero) || n < 9 || o[8] != 0; } finally { CloseHandle(h); }
        }
        internal static long Used(out long total) { Native.MemStatus m = new Native.MemStatus(); m.len = (uint)Marshal.SizeOf(m); Native.GlobalMemoryStatusEx(ref m); total = (long)m.total; return (long)(m.total - m.avail); }

        class State { public long Born; public uint Was; public string Path; }
        static readonly Dictionary<int, State> calm = new Dictionary<int, State>(); static int looks; static readonly Dictionary<int, DateTime> trimmed = new Dictionary<int, DateTime>(); static readonly object gate = new object();
        internal static int Calmed { get { lock (gate) return calm.Count; } }
        /// again: minutes before the same program is asked a second time
        internal static Result Run(bool close, double again, Func<Item, bool> only = null)
        {
            lock (gate)
            {
                Result r = new Result(); r.Before = Used(out r.Total); bool slow = SlowDisk(); List<Item> l = Look(1200); if (only != null) l = l.Where(only).ToList(); DateTime now = DateTime.UtcNow; Wake(l);
                foreach (Item x in l)
                {
                    if (close && CanClose(x)) { if (End(x)) { r.Closed.Add(x.Name); continue; } }
                    DateTime last; bool due = !trimmed.TryGetValue(x.Pid, out last) || (now - last).TotalMinutes >= again;
                    if (due && CanTrim(x, slow)) { IntPtr h = OpenProcess(0x1100, false, x.Pid); if (h != IntPtr.Zero) try { if (EmptyWorkingSet(h)) { r.Trimmed++; trimmed[x.Pid] = now; } } finally { CloseHandle(h); } }
                    if (!calm.ContainsKey(x.Pid) && CanCalm(x) && Calm(x)) r.Calmed++;
                }
                foreach (int id in trimmed.Keys.Where(k => l.All(x => x.Pid != k)).ToList()) trimmed.Remove(id); r.After = Used(out r.Total); return r;
            }
        }
        static bool End(Item x) { try { using (Process p = Process.GetProcessById(x.Pid)) { if (Speed.PathOf(x.Pid) != x.Path) return false; p.Kill(); return p.WaitForExit(2000); } } catch (ArgumentException) { return false; } catch (InvalidOperationException) { return false; } catch (System.ComponentModel.Win32Exception) { return false; } }
        static bool Calm(Item x)
        {
            IntPtr h = OpenProcess(0x1200, false, x.Pid); if (h == IntPtr.Zero) return false;
            try { uint was = GetPriorityClass(h); if (was != 0x20 && was != 0x4000) return false; /* it chose its own priority */ Throttle t = new Throttle { Version = 1, Control = 5, State = 5 }; if (!SetProcessInformation(h, 4, ref t, 12)) { t.Control = t.State = 1; if (!SetProcessInformation(h, 4, ref t, 12)) return false; } SetPriorityClass(h, 0x4000); calm[x.Pid] = new State { Born = x.Born, Was = was, Path = x.Path }; return true; }
            catch (EntryPointNotFoundException) { return false; } finally { CloseHandle(h); }
        }
        static void Free(int pid, long born, uint was)
        {
            IntPtr h = OpenProcess(0x1200, false, pid); if (h == IntPtr.Zero) return;
            try { long c, e, k, u; if (!GetProcessTimes(h, out c, out e, out k, out u) || c != born) return; /* the number belongs to another program now */ Throttle t = new Throttle { Version = 1 }; SetProcessInformation(h, 4, ref t, 12); SetPriorityClass(h, was); } catch (EntryPointNotFoundException) { } finally { CloseHandle(h); }
        }
        /// A calmed program that got a window or plays sound runs normally again
        static void Wake(List<Item> l) { foreach (int id in calm.Keys.ToList()) { Item x = l.FirstOrDefault(i => i.Pid == id); if (x != null && x.Born == calm[id].Born && CanCalm(x)) continue; Let(id); } }
        static void Let(int id) { Free(id, calm[id].Born, calm[id].Was); calm.Remove(id); }
        /// Cheap look at the windows, and now and then at the sound: called every few seconds
        internal static void Watch()
        {
            if (!Monitor.TryEnter(gate)) return;
            try
            {
                if (calm.Count == 0) return; HashSet<int> up = new HashSet<int>(); EnumWindows((h, p) => { uint pid; int hidden; if (IsWindowVisible(h) && GetWindowTextLength(h) > 0 && (DwmGetWindowAttribute(h, 14, out hidden, 4) != 0 || hidden == 0)) { Native.GetWindowThreadProcessId(h, out pid); up.Add((int)pid); } return true; }, IntPtr.Zero);
                if (++looks % 4 == 0) up.UnionWith(Playing()); HashSet<string> paths = new HashSet<string>(up.Select(Speed.PathOf).Where(x => x != null), StringComparer.OrdinalIgnoreCase); foreach (int id in calm.Keys.ToList()) if (paths.Contains(calm[id].Path)) Let(id);
            }
            finally { Monitor.Exit(gate); }
        }
        internal static void Undo() { lock (gate) { foreach (int id in calm.Keys.ToList()) Let(id); } }
    }

    internal partial class MainWindow
    {
        bool relieving; DateTime reliefAt; System.Windows.Threading.DispatcherTimer reliefTimer; bool reliefLook;
        void InitRelief()
        {
            foreach (string n in new[] { "RlGo", "HRelief" }) Btn(n).Click += delegate { DoRelief(true); }; Txt("RlInfo").Text = L.T("rl_sub");
            Switch("RlAuto", Opt("relief", false), v => { Settings.Set("relief", v ? 1 : 0); Settings.Save(); reliefAt = DateTime.MinValue; });
            reliefTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(3) }; reliefTimer.Tick += delegate { ReliefTick(); }; if (!TestMode && !Demo) reliefTimer.Start(); Window.Closed += delegate { reliefTimer.Stop(); Relief.Undo(); };
        }
        /// Programs that were calmed get their speed back within seconds when they open a window. By itself it works only when three quarters of the memory are full.
        async void ReliefTick()
        {
            if (reliefLook || relieving || Exiting) return; reliefLook = true;
            try { await Task.Run(() => Relief.Watch()); long total, used = Relief.Used(out total); if (Opt("relief", false) && used > total * 0.75 && (DateTime.UtcNow - reliefAt).TotalMinutes >= 5 && !StressRunning) DoRelief(false); } catch (Exception e) { CrashLog.Write(e, "relief"); } finally { reliefLook = false; }
        }
        async void DoRelief(bool asked)
        {
            if (relieving) return; relieving = true; reliefAt = DateTime.UtcNow; if (asked) { Btn("RlGo").IsEnabled = Btn("HRelief").IsEnabled = false; Txt("RlInfo").Text = L.T("rl_work"); }
            try
            {
                Relief.Result r = await Task.Run(() => Relief.Run(true, asked ? 0 : 20)); long best = r.After, t; if (asked) Txt("RlInfo").Text = ReliefText(r, r.After);
                // Windows needs some seconds to compress and to write away what was given back
                for (int i = 0; i < 12 && asked; i++) { await Task.Delay(2000); best = Relief.Used(out t); Txt("RlInfo").Text = ReliefText(r, best); if (r.Before - best >= 50L << 20) Btn("HRelief").Content = "−" + Util.Size(r.Before - best); if (i == 0) Btn("RlGo").IsEnabled = Btn("HRelief").IsEnabled = true; }
                if (r.Closed.Count > 0) History.Add("close", string.Join(", ", r.Closed.Distinct()), "");
            }
            catch (Exception e) { CrashLog.Write(e, "relief"); Txt("RlInfo").Text = e.Message; }
            finally { relieving = false; Btn("HRelief").Content = L.T("rl_go"); Btn("RlGo").IsEnabled = Btn("HRelief").IsEnabled = true; }
        }
        internal static string ReliefText(Relief.Result r, long now)
        {
            string s = r.Before - now < 50L << 20 ? L.T("rl_none") : Fmt("rl_done", Util.Size(r.Before), Util.Size(now), L.Pct((100.0 * r.Before / r.Total).ToString("0")), L.Pct((100.0 * now / r.Total).ToString("0")));
            return s + " " + (r.Closed.Count == 0 ? L.T("rl_kept") : Fmt("rl_closed", string.Join(", ", r.Closed.Distinct()))) + (r.Calmed > 0 ? " " + Fmt("rl_calm", r.Calmed) : "");
        }
    }
}
