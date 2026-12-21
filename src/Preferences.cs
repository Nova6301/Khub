using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Microsoft.Win32;

namespace Khub
{
    /// The dark palette lives in the XAML; the light one replaces it when the window is built.
    internal static class Theme
    {
        /// Each dark colour of the XAML with its light partner
        static readonly Dictionary<string, string> Map = new Dictionary<string, string> { { "#202020", "#F3F3F3" }, { "#272727", "#F9F9F9" }, { "#323232", "#FFFFFF" }, { "#3D3D3D", "#F1F1F1" }, { "#4A4A4A", "#CFCFCF" }, { "#1D1D1D", "#E3E3E3" }, { "#F3F3F3", "#1B1B1B" }, { "#BEBEBE", "#5C5C5C" }, { "#4CC2FF", "#0067C0" }, { "#76CFFF", "#005A9E" }, { "#062231", "#FFFFFF" }, { "#383838", "#F3F3F3" }, { "#2C4552", "#DCEBF7" }, { "#3E3E3E", "#EDEDED" }, { "#D6D6D6", "#333333" }, { "#9E9E9E", "#686868" }, { "#4D4D4D", "#E6E6E6" }, { "#5D5D5D", "#B0B0B0" }, { "#6B6B6B", "#8A8A8A" }, { "#8C8C8C", "#858585" }, { "#2A2A2A", "#EBEBEB" }, { "#2F2F2F", "#E6E6E6" } };
        public static bool Light
        {
            get
            {
                string t = Settings.Get("theme", "dark"); if (t != "system") return t == "light";
                try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")) return Convert.ToInt32(k.GetValue("AppsUseLightTheme", 0)) == 1; } catch { return false; }
            }
        }
        public static string Apply(string xaml)
        {
            if (!Light) return xaml; return System.Text.RegularExpressions.Regex.Replace(xaml, "#[0-9A-F]{6}\\b", m => { string v; return Map.TryGetValue(m.Value, out v) ? v : m.Value; });
        }
    }

    internal static class AutoStart
    {
        const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run", Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        static string Exe { get { return Assembly.GetExecutingAssembly().Location; } }
        static string Command { get { return "\"" + Exe + "\" --tray"; } }
        const string TaskName = "Khub Start";
        /// The "always as administrator" setting, on unless switched off
        public static bool Elevated { get { return Settings.Int("always_admin", 1) == 1; } }
        static int Schtasks(string a) { try { using (Process p = Process.Start(new ProcessStartInfo("schtasks.exe", a) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true })) { p.StandardOutput.ReadToEnd(); p.WaitForExit(15000); return p.ExitCode; } } catch (System.ComponentModel.Win32Exception) { return -1; } }
        /// Starting as administrator with Windows has to go through Task Scheduler; the Run key would ask every time
        public static bool TaskOn { get { return Schtasks("/query /tn \"" + TaskName + "\"") == 0; } }
        internal static string TaskXml(string user, string exe)
        {
            Func<string, string> x = System.Security.SecurityElement.Escape;
            return "<?xml version=\"1.0\" encoding=\"UTF-16\"?><Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\"><RegistrationInfo><Description>Khub</Description></RegistrationInfo><Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + x(user) + "</UserId><Delay>PT10S</Delay></LogonTrigger></Triggers>" +
                "<Principals><Principal id=\"Author\"><UserId>" + x(user) + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>" +
                "<Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>7</Priority><StartWhenAvailable>false</StartWhenAvailable></Settings>" +
                "<Actions Context=\"Author\"><Exec><Command>" + x(exe) + "</Command><Arguments>--tray</Arguments></Exec></Actions></Task>";
        }
        static bool MakeTask()
        {
            string f = Path.Combine(Path.GetTempPath(), "khub-start.xml"); try { File.WriteAllText(f, TaskXml(System.Security.Principal.WindowsIdentity.GetCurrent().Name, Exe), System.Text.Encoding.Unicode); return Schtasks("/create /tn \"" + TaskName + "\" /xml \"" + f + "\" /f") == 0; } catch (IOException) { return false; } finally { try { File.Delete(f); } catch (IOException) { } }
        }
        public static bool On
        {
            get
            {
                if (TaskOn) return true;
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(Run)) if (k == null || k.GetValue("Khub") == null) return false;
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(Approved)) { byte[] v = k == null ? null : k.GetValue("Khub") as byte[]; return v == null || v.Length == 0 || (v[0] & 1) == 0; } // switched off in Task Manager
            }
        }
        public static void Set(bool on)
        {
            if (on && App.Admin && Elevated && MakeTask()) { using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Run)) k.DeleteValue("Khub", false); return; }
            if (App.Admin && TaskOn) Schtasks("/delete /tn \"" + TaskName + "\" /f");
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Run)) if (on) k.SetValue("Khub", Command); else k.DeleteValue("Khub", false);
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(Approved, true)) if (k != null) k.DeleteValue("Khub", false);
        }
        /// The portable version may have been moved.
        public static void Repair()
        {
            try
            {
                bool run; using (RegistryKey k = Registry.CurrentUser.OpenSubKey(Run)) run = k != null && k.GetValue("Khub") != null;
                if (run && App.Admin && Elevated) { Set(true); return; } // moves to the task, so Windows does not ask at every start
                if (run) { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(Run, true)) if (Convert.ToString(k.GetValue("Khub")) != Command) k.SetValue("Khub", Command); }
                else if (App.Admin && TaskOn) MakeTask(); // the portable copy may have moved
            }
            catch { }
        }
    }

    /// What Khub changed on this PC, newest first. Startup changes can be undone.
    public class HistoryItem
    {
        public DateTime When; public string Type, Undo = "";
        public string Text { get; set; }
        public string WhenText { get { return When.ToString("dd.MM.yyyy HH:mm"); } }
        public string TypeText { get { return L.T("hy_" + Type); } }
        public string UndoVis { get { return Undo.StartsWith("startup|") ? "Visible" : "Collapsed"; } }
    }
    internal static class History
    {
        static readonly object gate = new object(); static string File_ { get { return Path.Combine(Settings.Dir, "history.txt"); } }
        static string Clean(string s) { return (s ?? "").Replace('\t', ' ').Replace("\r", "").Replace("\n", " · "); }
        public static void Add(string type, string text, string undo)
        {
            lock (gate) try
                {
                    Directory.CreateDirectory(Settings.Dir); List<string> l = File.Exists(File_) ? File.ReadAllLines(File_).ToList() : new List<string>();
                    l.Add(DateTime.Now.ToString("s") + "\t" + type + "\t" + Clean(text) + "\t" + Clean(undo)); if (l.Count > 500) l.RemoveRange(0, l.Count - 500); File.WriteAllLines(File_, l);
                }
                catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        public static List<HistoryItem> Read()
        {
            List<HistoryItem> r = new List<HistoryItem>();
            lock (gate) try { if (File.Exists(File_)) foreach (string x in File.ReadAllLines(File_)) { string[] p = x.Split('\t'); DateTime d; if (p.Length == 4 && DateTime.TryParseExact(p[0], "s", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) r.Add(new HistoryItem { When = d, Type = p[1], Text = p[2], Undo = p[3] }); } } catch (IOException) { }
            r.Reverse(); return r;
        }
        public static void Clear() { lock (gate) try { File.Delete(File_); } catch (IOException) { } }
        public static void Startup_(StartItem i, bool on) { Add("startup", i.Name + ": " + L.T(on ? "yes" : "no"), string.Join("|", "startup", i.Machine ? "1" : "0", i.Approved, i.Key, i.Name, on ? "0" : "1")); }
        /// Puts a startup entry back to the state before the change.
        public static bool Undo(HistoryItem h)
        {
            string[] p = h.Undo.Split('|'); if (p.Length != 6 || p[0] != "startup") return false;
            StartItem i = new StartItem { Machine = p[1] == "1", Approved = p[2], Key = p[3], Name = p[4] }; bool to = p[5] == "1"; if (!Startup.Set(i, to)) return false; Startup_(i, to); return true;
        }
    }

    /// Crash reports stay on this PC. The user name is removed from paths.
    internal static class CrashLog
    {
        public static string Dir { get { return Path.Combine(Settings.Dir, "logs"); } }
        public static int Count { get { try { return Directory.Exists(Dir) ? Directory.GetFiles(Dir, "crash-*.txt").Length : 0; } catch { return 0; } } }
        public static string Hide(string s) { string u = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); return s == null ? "" : s.Replace(u, "%USERPROFILE%").Replace(Environment.MachineName, "PC"); }
        public static string Write(Exception e, string where)
        {
            try
            {
                Directory.CreateDirectory(Dir); foreach (string old in Directory.GetFiles(Dir, "crash-*.txt").OrderByDescending(x => x).Skip(19)) File.Delete(old);
                string f = Path.Combine(Dir, "crash-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".txt");
                File.WriteAllText(f, "Khub " + Update.Current.ToString(3) + "\r\nWindows " + Environment.OSVersion.Version + ", admin " + App.Admin + ", " + where + "\r\n" + DateTime.Now.ToString("s") + "\r\n\r\n" + Hide(e == null ? "?" : e.ToString())); return f;
            }
            catch { return null; }
        }
        public static void Hook()
        {
            AppDomain.CurrentDomain.UnhandledException += (s, e) => { Write(e.ExceptionObject as Exception, "fatal"); try { File.WriteAllText(Path.Combine(Dir, "fatal"), ""); } catch { } };
            TaskScheduler.UnobservedTaskException += (s, e) => { Write(e.Exception, "task"); e.SetObserved(); };
        }
        /// True once after a crash that closed Khub
        public static bool LastRunCrashed() { string f = Path.Combine(Dir, "fatal"); try { if (!File.Exists(f)) return false; File.Delete(f); return true; } catch { return false; } }
    }

    internal partial class MainWindow
    {
        const int SettingsPage = 16; public static bool Exiting; System.Windows.Forms.NotifyIcon tray; Action trayClick; System.Windows.Threading.DispatcherTimer watch;
        static bool Opt(string k, bool def) { return Settings.Int(k, def ? 1 : 0) == 1; }

        void InitSettings()
        {
            Btn("SetBtn").Click += delegate { Go(SettingsPage); };
            Switch("PAuto", AutoStart.On, v => { try { AutoStart.Set(v); } catch (Exception e) { Warn(e.Message); } });
            Switch("PAdmin", AutoStart.Elevated, v => { Settings.Set("always_admin", v ? 1 : 0); Settings.Save(); try { if (AutoStart.On) AutoStart.Set(true); } catch (Exception) { } if (v && !App.Admin && Ask(L.T("se_admin_now"))) { Persist(); App.Restart(true); } });
            Switch("PTray", Opt("tray", false), v => { Settings.Set("tray", v ? 1 : 0); TrayState(); }); Switch("PUpd", Opt("autoupd", true), v => Settings.Set("autoupd", v ? 1 : 0)); Switch("PAlDisk", Opt("al_disk", true), v => Settings.Set("al_disk", v ? 1 : 0)); Switch("PAlHealth", Opt("al_health", true), v => Settings.Set("al_health", v ? 1 : 0)); Switch("PAlGpu", Opt("al_gpu", true), v => Settings.Set("al_gpu", v ? 1 : 0));
            string[] themes = { "dark", "light", "system" }; string[] ids = { "PDark", "PLight", "PSys" }; int cur = Math.Max(0, Array.IndexOf(themes, Settings.Get("theme", "dark")));
            for (int i = 0; i < 3; i++) { int n = i; RadioButton b = F<RadioButton>(ids[i]); b.IsChecked = i == cur; b.Checked += delegate { Settings.Set("theme", themes[n]); Persist(); App.Restart(false); }; }
            // Hotkeys are shown here as well; both lists stay in step
            string[] from = { "HkRec", "HkPlay", "HkClick" }, to = { "PHk1", "PHk2", "PHk3" };
            for (int i = 0; i < 3; i++) { ComboBox a = Cmb(from[i]), b = Cmb(to[i]); foreach (object x in a.Items) b.Items.Add(x); b.SelectedIndex = a.SelectedIndex; a.SelectionChanged += delegate { b.SelectedIndex = a.SelectedIndex; }; b.SelectionChanged += delegate { a.SelectedIndex = b.SelectedIndex; b.SelectedIndex = a.SelectedIndex; }; }
            RoutedEventHandler tab = delegate { Show_("PGen", Checked("PTab1")); Show_("PHist", Checked("PTab2")); Show_("PAbout", Checked("PTab3")); if (Checked("PTab2")) LoadHistory(); if (Checked("PTab3")) Txt("PCrash").Text = Fmt("se_crashes", CrashLog.Count); };
            foreach (string t in new string[] { "PTab1", "PTab2", "PTab3" }) F<RadioButton>(t).Checked += tab;
            F<ItemsControl>("PList").AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((s, e) => { Button b = e.OriginalSource as Button; HistoryItem h = b == null ? null : b.DataContext as HistoryItem; if (h == null) return; if (History.Undo(h)) LoadHistory(); else Warn(L.T("hy_fail")); }));
            Btn("PClear").Click += delegate { if (Ask(L.T("hy_clearask"))) { History.Clear(); LoadHistory(); } };
            Btn("PLogs").Click += delegate { Directory.CreateDirectory(CrashLog.Dir); Launch("explorer.exe", "\"" + CrashLog.Dir + "\""); }; Btn("PGit").Click += delegate { Process_("https://github.com/Nova6301/Khub"); }; Btn("PIssue").Click += delegate { Process_("https://github.com/Nova6301/Khub/issues/new"); };
            Txt("PVer").Text = "Khub " + Update.Current.ToString(3); TrayState();
            watch = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(20) }; if (!TestMode) { watch.Tick += delegate { Watch(); }; watch.Start(); }
        }
        static void Process_(string url) { Process.Start(url); }
        void Show_(string n, bool on) { F<FrameworkElement>(n).Visibility = on ? Visibility.Visible : Visibility.Collapsed; }
        void Switch(string name, bool on, Action<bool> set) { CheckBox c = F<CheckBox>(name); c.IsChecked = on; c.Click += delegate { set(c.IsChecked == true); Settings.Save(); }; }
        void LoadHistory() { List<HistoryItem> l = History.Read(); F<ItemsControl>("PList").ItemsSource = l.Take(200).ToList(); Show_("PEmpty", l.Count == 0); Btn("PClear").IsEnabled = l.Count > 0; }

        // ---- Tray ----
        public void Reveal() { Window.Show(); if (Window.WindowState == WindowState.Minimized) Window.WindowState = WindowState.Normal; Window.Activate(); }
        public void StartHidden() { new System.Windows.Interop.WindowInteropHelper(Window).EnsureHandle(); }
        void Quit() { Exiting = true; Window.Close(); }
        System.Windows.Forms.NotifyIcon Tray()
        {
            if (tray != null) return tray;
            tray = new System.Windows.Forms.NotifyIcon { Text = "Khub" }; try { tray.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location); } catch { tray.Icon = System.Drawing.SystemIcons.Application; }
            System.Windows.Forms.ContextMenuStrip m = new System.Windows.Forms.ContextMenuStrip(); m.Items.Add(L.T("tr_open"), null, delegate { Reveal(); }); m.Items.Add(L.T("upd_check"), null, async delegate { Reveal(); await CheckNow(true); }); m.Items.Add("-"); m.Items.Add(L.T("tr_exit"), null, delegate { Quit(); });
            tray.ContextMenuStrip = m; tray.MouseClick += (s, e) => { if (e.Button == System.Windows.Forms.MouseButtons.Left) Reveal(); }; tray.BalloonTipClicked += delegate { Reveal(); if (trayClick != null) trayClick(); };
            Window.Activated += delegate { TrayState(); }; Window.Closed += delegate { tray.Dispose(); }; return tray;
        }
        void TrayState() { if (TestMode) return; bool on = Opt("tray", false) || !Window.IsVisible && hwnd != IntPtr.Zero; if (on) Tray().Visible = true; else if (tray != null) tray.Visible = false; }
        void Notify(string title, string text, Action click) { if (TestMode) return; try { trayClick = click; Tray().Visible = true; tray.ShowBalloonTip(10000, title, text, System.Windows.Forms.ToolTipIcon.None); } catch { } }

        // ---- Alerts ----
        DateTime diskCheck, gpuWarned; bool healthChecked, watching;
        /// At most one reminder per drive and week
        public static bool Due(string key, DateTime now, int days) { DateTime d; if (DateTime.TryParseExact(Settings.Get(key, ""), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) && (now - d).TotalDays < days) return false; Settings.Set(key, now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)); return true; }
        async void Watch()
        {
            if (watching) return; watching = true;
            try
            {
                if (Opt("al_disk", true) && (DateTime.UtcNow - diskCheck).TotalMinutes > 30)
                {
                    diskCheck = DateTime.UtcNow; foreach (DriveInfo d in DriveInfo.GetDrives()) if (d.DriveType == DriveType.Fixed && d.IsReady && d.TotalFreeSpace < d.TotalSize / 10 && Due("seen_disk_" + d.Name[0], DateTime.Now, 7)) { Settings.Save(); Notify(Fmt("al_disk_t", d.Name.TrimEnd('\\')), Fmt("al_disk_s", Util.Size(d.TotalFreeSpace)), () => Go(7)); break; }
                }
                if (Opt("al_health", true) && !healthChecked)
                {
                    healthChecked = true; List<DiskItem> l = await Task.Run(() => SysInfo.Disks());
                    foreach (DiskItem d in l.Where(x => x.Level > 0)) if (Due("seen_health_" + d.Name.Replace("=", ""), DateTime.Now, 7)) { Settings.Save(); Notify(Fmt("al_health_t", d.Name), d.Health, () => Go(4)); break; }
                }
                if (Opt("al_gpu", true) && (DateTime.UtcNow - gpuWarned).TotalMinutes > 15)
                {
                    double t = polling ? 0 : await Task.Run(() => SensorHub.GpuTempOnly()); if (t >= 90) { gpuWarned = DateTime.UtcNow; Notify(Fmt("al_gpu_t", t.ToString("0")), L.T("al_gpu_s"), () => Go(12)); }
                }
            }
            catch (Exception e) { CrashLog.Write(e, "watch"); }
            finally { watching = false; }
        }
    }
}
