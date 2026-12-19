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
[assembly: AssemblyVersion("1.4.0.0")]
[assembly: AssemblyFileVersion("1.4.0.0")]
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
        public static string Get(string k, string def) { string v; return d.TryGetValue(k, out v) ? v : def; }
        public static int Int(string k, int def) { int v; return int.TryParse(Get(k, ""), out v) ? v : def; }
        public static void Set(string k, object v) { d[k] = Convert.ToString(v); }
        public static void Save()
        {
            try { Directory.CreateDirectory(Dir); File.WriteAllLines(Path.Combine(Dir, "settings.txt"), d.Select(p => p.Key + "=" + p.Value)); } catch { }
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
            mutex = new Mutex(false, "KhubSingleInstance");
            try { if (mutex.WaitOne(ms)) return true; } catch (AbandonedMutexException) { return true; }
            mutex.Dispose(); mutex = null; return false;
        }

        [STAThread]
        public static int Main(string[] args)
        {
            int guard; if (args.Length >= 2 && args[0] == "--audio-guard" && int.TryParse(args[1], out guard)) { if (args.Length > 2) Settings.Dir = args[2]; Audio.Guard(guard); return 0; }
            LoadSettings();
            if (!Acquire(args.Contains("--restart") ? 6000 : 0))
            {
                foreach (Process p in Process.GetProcessesByName("Khub"))
                    if (p.Id != Process.GetCurrentProcess().Id && p.MainWindowHandle != IntPtr.Zero)
                    { Native.ShowWindow(p.MainWindowHandle, 9); Native.SetForegroundWindow(p.MainWindowHandle); }
                return 0;
            }
            Application app = new Application();
            app.DispatcherUnhandledException += (s, e) =>
            {
                e.Handled = true;
                MessageBox.Show(e.Exception.Message, "Khub", MessageBoxButton.OK, MessageBoxImage.Error);
            };
            app.Run(new MainWindow(args.Contains("--restart") ? Settings.Get("page", "11") : "11").Window);
            return 0;
        }

        public static void Release() { mutex.ReleaseMutex(); mutex.Dispose(); }
        public static void Reacquire() { Acquire(2000); }

        /// Reopens the app after a language change or to run as administrator.
        public static void Restart(bool elevate)
        {
            mutex.ReleaseMutex();
            try
            {
                ProcessStartInfo si = new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "--restart") { UseShellExecute = true };
                if (elevate) si.Verb = "runas";
                Process.Start(si);
                Application.Current.Shutdown();
            }
            catch (System.ComponentModel.Win32Exception) { mutex.WaitOne(0); } // the permission prompt was declined
        }
    }
}
