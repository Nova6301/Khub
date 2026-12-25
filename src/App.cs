using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;

[assembly: AssemblyTitle("Khub")]
[assembly: AssemblyProduct("Khub")]
[assembly: AssemblyDescription("PC cleanup, system info, sound, macro and auto clicker")]
[assembly: AssemblyCompany("Klydo")]
[assembly: AssemblyCopyright("MIT License, github.com/Nova6301/Khub")]
[assembly: AssemblyVersion("6.5.1.0")]
[assembly: AssemblyFileVersion("6.5.1.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]
[assembly: System.Runtime.InteropServices.ComVisible(false)]
[assembly: ThemeInfo(ResourceDictionaryLocation.None, ResourceDictionaryLocation.None)]

namespace Khub
{
    /// UI texts: strings.txt holds "key|Turkish|English"
    internal static class L
    {
        static readonly Dictionary<string, string[]> d = new Dictionary<string, string[]>();
        public static int Lang; // 0 Turkish, 1 English
        static L()
        {
            foreach (string line in App.Resource("strings.txt").Split('\n'))
            {
                string[] p = line.TrimEnd('\r').Split('|');
                if (p.Length == 3) d[p[0]] = new string[] { p[1].Replace("\\n", "\n"), p[2].Replace("\\n", "\n") };
            }
        }
        public static string T(string k) { string[] v; return d.TryGetValue(k, out v) ? v[Lang] : "[" + k + "]"; }
        /// Turkish writes %18, English writes 18%
        public static string Pct(object v) { return Lang == 0 ? "%" + v : v + "%"; }
        public static string Xaml(string x) { return Regex.Replace(x, @"\{\{(\w+)\}\}", m => SecurityElement.Escape(T(m.Groups[1].Value))); }
    }

    internal static class Settings
    {
        public static string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Khub");
        static readonly Dictionary<string, string> d = new Dictionary<string, string>();
        public static void Load()
        {
            try
            {
                foreach (string l in File.ReadAllLines(Path.Combine(Dir, "settings.txt")))
                { int i = l.IndexOf('='); if (i > 0) d[l.Substring(0, i)] = l.Substring(i + 1); }
            }
            catch { }
        }
        public static string Get(string k, string def) { string v; lock (d) return d.TryGetValue(k, out v) ? v : def; }
        public static int Int(string k, int def) { int v; return int.TryParse(Get(k, ""), out v) ? v : def; }
        public static void Set(string k, object v) { lock (d) d[k] = Convert.ToString(v); }
        public static void Save()
        {
            try { Directory.CreateDirectory(Dir); string[] all; lock (d) { all = d.Select(p => p.Key + "=" + p.Value).ToArray(); File.WriteAllLines(Path.Combine(Dir, "settings.txt"), all); } } catch { }
        }
    }

    internal static class App
    {
        public static bool Admin = Util.IsAdmin();
        static Mutex mutex;

        public static string Resource(string name)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            using (StreamReader r = new StreamReader(s, Encoding.UTF8)) return r.ReadToEnd();
        }
        public static void LoadSettings()
        {
            Settings.Load();
            string sys = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "tr" ? "tr" : "en";
            L.Lang = Settings.Get("lang", sys) == "tr" ? 0 : 1;
            System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo(L.Lang == 0 ? "tr-TR" : "en-US");
        }

        static bool Acquire(int ms)
        {
            // An instance running as administrator may refuse access; that also means Khub is running
            try { mutex = new Mutex(false, "KhubSingleInstance"); } catch (UnauthorizedAccessException) { mutex = null; return false; }
            try { if (mutex.WaitOne(ms)) return true; } catch (AbandonedMutexException) { return true; }
            mutex.Dispose(); mutex = null; return false;
        }
        static EventWaitHandle showEvent;
        static void ShowOther()
        {
            try { using (EventWaitHandle e = EventWaitHandle.OpenExisting("KhubShow", System.Security.AccessControl.EventWaitHandleRights.Modify)) { Process[] all = Process.GetProcessesByName("Khub"); foreach (Process p in all) Native.AllowSetForegroundWindow(p.Id); e.Set(); return; } }
            catch (WaitHandleCannotBeOpenedException) { } catch (UnauthorizedAccessException) { }
        }
        /// A second start, also without administrator rights, brings the running window forward.
        static void ListenForShow(MainWindow w)
        {
            System.Security.AccessControl.EventWaitHandleSecurity sec = new System.Security.AccessControl.EventWaitHandleSecurity(); sec.AddAccessRule(new System.Security.AccessControl.EventWaitHandleAccessRule(System.Security.Principal.WindowsIdentity.GetCurrent().User, System.Security.AccessControl.EventWaitHandleRights.FullControl, System.Security.AccessControl.AccessControlType.Allow));
            bool made; showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "KhubShow", out made, sec); Thread t = new Thread(delegate() { while (true) { showEvent.WaitOne(); w.Window.Dispatcher.BeginInvoke((Action)w.Reveal); } }) { IsBackground = true }; t.Start();
        }

        [STAThread]
        public static int Main(string[] args)
        {
            int guard; if (args.Length >= 2 && args[0] == "--audio-guard" && int.TryParse(args[1], out guard)) { if (args.Length > 2) Settings.Dir = args[2]; Audio.Guard(guard); return 0; }
            if (args.Contains("--check")) return 0; // an update asks whether this version can open at all
            LoadSettings(); CrashLog.Hook();
            if (args.Contains("--install-temp")) { try { CpuTemp.Install(); return 0; } catch (Exception e) { CrashLog.Write(e, "temp"); return 1; } } // started by the installer
            if (args.Contains("--autoclean")) { AutoClean.Run(AutoClean.Groups(Settings.Int("autoclean_bin", 0) == 1)); return 0; }
            // Always as administrator, if chosen: asks Windows once; when declined Khub opens normally
            if (!Admin && AutoStart.Elevated && !args.Contains("--asked"))
                try { Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, string.Join(" ", args.Concat(new string[] { "--asked" }).Select(a => a.Contains(" ") ? "\"" + a + "\"" : a))) { UseShellExecute = true, Verb = "runas" }); return 0; }
                catch (System.ComponentModel.Win32Exception) { }
            if (!Acquire(args.Contains("--restart") || args.Contains("--asked") ? 6000 : 0)) { ShowOther(); return 0; }
            Application app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; MainWindow main = null;
            app.DispatcherUnhandledException += (s, e) =>
            {
                e.Handled = true; CrashLog.Write(e.Exception, "ui"); string m = string.Format(L.T("se_error"), e.Exception.Message);
                try { Dialog.Show(main.Window, m, false); } catch { MessageBox.Show(m, "Khub", MessageBoxButton.OK, MessageBoxImage.Error); }
            };
            app.SessionEnding += delegate { MainWindow.Exiting = true; };
            main = new MainWindow(args.Contains("--restart") ? Settings.Get("page", "11") : "11"); main.Window.Closed += delegate { app.Shutdown(); }; System.Threading.Tasks.Task.Run(() => AutoStart.Repair()); ListenForShow(main);
            if (args.Contains("--tray")) main.StartHidden(); else main.Window.Show(); if (Admin && args.Contains("--cputemp")) main.SetupTemp(true); if (Admin && args.Contains("--drivers")) main.InstallAllDrivers();
            app.Run(); return 0;
        }

        public static void Release() { mutex.ReleaseMutex(); mutex.Dispose(); }
        public static void Reacquire() { Acquire(2000); }

        /// Reopens the app after a language change or to run as administrator.
        public static void Restart(bool elevate, string extra = "")
        {
            mutex.ReleaseMutex();
            try
            {
                ProcessStartInfo si = new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, ("--restart " + extra).Trim()) { UseShellExecute = true };
                if (elevate) si.Verb = "runas";
                Process.Start(si);
                MainWindow.Exiting = true; Application.Current.Shutdown();
            }
            catch (System.ComponentModel.Win32Exception) { mutex.WaitOne(0); } // the permission prompt was declined
        }
    }
}
