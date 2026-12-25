using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;

namespace Khub
{
    internal class Release { public Version Version; public string Url, Sha256; public long Size; }

    internal static class Update
    {
        const string Api = "https://api.github.com/repos/Nova6301/Khub/releases/latest";
        const string Prefix = "https://github.com/Nova6301/Khub/releases/download/";
        public static Version Current { get { return Assembly.GetExecutingAssembly().GetName().Version; } }
        static string Exe { get { return Assembly.GetExecutingAssembly().Location; } }
        /// The installed version has an uninstaller next to it; otherwise this is the portable one.
        static bool Installed { get { return File.Exists(Path.Combine(Path.GetDirectoryName(Exe), "unins000.exe")); } }

        static WebClient Client()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            WebClient w = new WebClient(); w.Headers[HttpRequestHeader.UserAgent] = "Khub"; w.Encoding = System.Text.Encoding.UTF8; return w;
        }
        const string LatestPage = "https://github.com/Nova6301/Khub/releases/latest", Sums = "SHA256SUMS.txt";
        /// The API allows 60 questions per hour and internet address, shared with every other program.
        /// The release page and its checksum file have no such limit, so the API is only the fallback.
        public static Release Latest(bool installed)
        {
            try { Release r = FromPage(installed); if (r != null) return r; } catch (WebException) { }
            using (WebClient w = Client()) return Parse(w.DownloadString(Api), installed);
        }
        static Release FromPage(bool installed)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; HttpWebRequest q = (HttpWebRequest)WebRequest.Create(LatestPage); q.Method = "HEAD"; q.AllowAutoRedirect = false; q.UserAgent = "Khub"; q.Timeout = 15000; string to; using (WebResponse a = q.GetResponse()) to = a.Headers["Location"] ?? "";
            int i = to.LastIndexOf("/tag/v", StringComparison.Ordinal); if (i < 0) return null; string tag = to.Substring(i + 5); Version v; if (!Version.TryParse(tag.Substring(1), out v)) return null; v = new Version(v.Major, v.Minor, Math.Max(0, v.Build), 0);
            if (v <= Current) return new Release { Version = v }; // nothing to download
            using (WebClient w = Client()) return FromSums(w.DownloadString(Prefix + tag + "/" + Sums), v, tag, installed);
        }
        public static Release FromSums(string text, Version v, string tag, bool installed)
        {
            string want = installed ? "Khub-Setup.exe" : "Khub.exe";
            foreach (string l in text.Split('\n')) { string[] p = l.Trim().Split(new char[] { ' ', '*' }, StringSplitOptions.RemoveEmptyEntries); if (p.Length == 2 && p[1] == want && System.Text.RegularExpressions.Regex.IsMatch(p[0], "^[0-9a-fA-F]{64}$")) return new Release { Version = v, Url = Prefix + tag + "/" + want, Sha256 = p[0].ToLowerInvariant() }; }
            return null;
        }
        public static Release Latest() { return Latest(Installed); }

        public static Release Parse(string json, bool installed)
        {
            Dictionary<string, object> d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
            Version v; if (!Version.TryParse(Convert.ToString(d["tag_name"]).TrimStart('v'), out v)) return null;
            v = new Version(v.Major, v.Minor, Math.Max(0, v.Build), 0); string want = installed ? "Khub-Setup.exe" : "Khub.exe";
            foreach (Dictionary<string, object> a in ((IEnumerable)d["assets"]).OfType<Dictionary<string, object>>())
            {
                if (Convert.ToString(a["name"]) != want) continue;
                object dig; a.TryGetValue("digest", out dig); string url = Convert.ToString(a["browser_download_url"]), sha = Convert.ToString(dig);
                // Only accept files from Khub's own repository with a known hash
                if (!url.StartsWith(Prefix, StringComparison.Ordinal) || !sha.StartsWith("sha256:")) return null;
                return new Release { Version = v, Url = url, Sha256 = sha.Substring(7).ToLowerInvariant(), Size = Convert.ToInt64(a["size"]) };
            }
            return null;
        }
        public static string Download(Release r, string dir, Action<int> progress)
        {
            Directory.CreateDirectory(dir); string file = Path.Combine(dir, Path.GetFileName(new Uri(r.Url).LocalPath));
            using (WebClient w = Client())
            {
                w.DownloadProgressChanged += (s, e) => progress(e.ProgressPercentage);
                w.DownloadFileTaskAsync(r.Url, file).GetAwaiter().GetResult();
            }
            if (Hash(file) != r.Sha256) { File.Delete(file); throw new InvalidDataException(L.T("upd_hash")); }
            return file;
        }
        public static string Hash(string file) { using (SHA256 h = SHA256.Create()) using (FileStream s = File.OpenRead(file)) return BitConverter.ToString(h.ComputeHash(s)).Replace("-", "").ToLowerInvariant(); }

        /// Applies the download. The app must exit afterwards; the new version opens by itself.
        public static void Apply(string file, Release r)
        {
            string exe = Exe, dir = Path.GetDirectoryName(exe);
            if (Installed)
            {
                string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles); bool all = dir.StartsWith(pf, StringComparison.OrdinalIgnoreCase);
                // Keep the file open so it cannot be swapped between the check and the start
                using (FileStream hold = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    using (SHA256 h = SHA256.Create()) if (BitConverter.ToString(h.ComputeHash(hold)).Replace("-", "").ToLowerInvariant() != r.Sha256) throw new InvalidDataException(L.T("upd_hash"));
                    App.Release();
                    try { Process.Start(new ProcessStartInfo(file, "/SILENT /SUPPRESSMSGBOXES /NORESTART /RELAUNCH=1 " + (all ? "/ALLUSERS" : "/CURRENTUSER") + " /DIR=\"" + dir + "\"") { UseShellExecute = true }); }
                    catch { App.Reacquire(); throw; }
                }
                return;
            }
            Swap(exe, file, Opens); App.Release();
            try { Process.Start(new ProcessStartInfo(exe, "--restart") { UseShellExecute = true }); }
            catch { App.Reacquire(); Back(exe); throw; }
        }
        /// Puts the new version in place only after it was seen to open; the old one stays when anything goes wrong.
        internal static void Swap(string exe, string file, Func<string, bool> opens)
        {
            string old = exe + ".old", next = exe + ".new"; if (File.Exists(old)) File.Delete(old);
            try
            {
                File.Copy(file, next, true); if (!opens(next) || !File.Exists(next)) throw new IOException(L.T("upd_blocked"));
                File.Move(exe, old); // a running exe cannot be deleted, but it can be renamed
                try { File.Move(next, exe); if (!opens(exe) || !File.Exists(exe)) throw new IOException(L.T("upd_blocked")); } catch { Back(exe); throw; }
            }
            catch { try { File.Delete(next); } catch (IOException) { } catch (UnauthorizedAccessException) { } throw; }
        }
        static void Back(string exe) { string old = exe + ".old"; if (!File.Exists(old)) return; if (File.Exists(exe)) File.Delete(exe); File.Move(old, exe); }
        /// Starts the file with --check, which ends at once with 0. An antivirus that refuses the file stops it here.
        internal static bool Opens(string file)
        {
            using (Process p = Process.Start(new ProcessStartInfo(file, "--check") { UseShellExecute = false, CreateNoWindow = true })) { if (p.WaitForExit(60000)) return p.ExitCode == 0; try { p.Kill(); } catch (InvalidOperationException) { } return false; }
        }
        /// Windows' codes 225 and 226: an antivirus refused the file
        internal static bool Blocked(Exception e)
        {
            for (; e != null; e = e.InnerException) { System.ComponentModel.Win32Exception w = e as System.ComponentModel.Win32Exception; int c = w != null ? w.NativeErrorCode : e.HResult & 0xFFFF; if ((w != null || unchecked((uint)e.HResult) >> 16 == 0x8007) && (c == 225 || c == 226)) return true; }
            return false;
        }
        public static void CleanOld() { try { foreach (string d in Directory.GetDirectories(Path.GetTempPath(), "KhubUpdate_*")) if (Directory.GetCreationTimeUtc(d) < DateTime.UtcNow.AddHours(-1)) try { Directory.Delete(d, true); } catch { } } catch { } try { if (File.Exists(Exe + ".old")) File.Delete(Exe + ".old"); } catch { } }
    }

    internal partial class MainWindow
    {
        Release update; bool updating;

        void InitUpdate()
        {
            Txt("VerText").Text = Fmt("upd_ver", Update.Current.ToString(3));
            Btn("UpdBtn").Click += delegate { DoUpdate(); };
            Btn("VerBtn").Click += async delegate { if (update != null) DoUpdate(); else await CheckNow(true); };
            // Also check when returning to Khub, but not repeatedly
            Window.Activated += async delegate { if (!TestMode && Opt("autoupd", true) && lastCheck != default(DateTime) && (DateTime.UtcNow - lastCheck).TotalMinutes > 2) await CheckNow(false); };
        }
        /// Runs while Khub is open; no restart needed.
        void StartChecks() { CheckUpdate(); if (!TestMode && CrashLog.LastRunCrashed()) Notify("Khub", L.T("se_crashed"), () => { Go(SettingsPage); Check("PTab3"); }); }
        async void CheckUpdate()
        {
            if (TestMode) return;
            while (true) { if (Opt("autoupd", true)) await CheckNow(false); await Task.Delay(TimeSpan.FromMinutes(10)); }
        }
        async Task CheckNow(bool manual)
        {
            if (checking || updating) return; checking = true; lastCheck = DateTime.UtcNow;
            if (manual) { Btn("VerBtn").IsEnabled = false; Txt("VerAct").Text = L.T("upd_checking"); }
            string result;
            try
            {
                Release r = await Task.Run(() => { Update.CleanOld(); return Update.Latest(); });
                bool newer = r != null && r.Version > Update.Current; result = newer ? "" : L.T("upd_latest");
                if (newer && !updating && (update == null || r.Version > update.Version))
                {
                    update = r; Txt("UpdText").Text = Fmt("upd_ready", r.Version.ToString(3)); F<FrameworkElement>("UpdCard").Visibility = Visibility.Visible;
                    if (!Window.IsActive) Notify(Fmt("upd_ready", r.Version.ToString(3)), L.T("upd_toast"), () => DoUpdate());
                }
            }
            catch { result = L.T("upd_offline"); } // stay silent when offline during automatic checks
            checking = false;
            if (manual)
            {
                Txt("VerAct").Text = result != "" ? result : Fmt("upd_ready", update.Version.ToString(3)); await Task.Delay(2500);
                Txt("VerAct").Text = L.T("upd_check"); Btn("VerBtn").IsEnabled = !updating;
            }
        }
        bool checking; DateTime lastCheck;
        async void DoUpdate()
        {
            if (updating || update == null) return;
            updating = true; Btn("UpdBtn").IsEnabled = Btn("VerBtn").IsEnabled = false; Release r = update; Txt("UpdText").Text = Fmt("upd_down", 0);
            try
            {
                string dir = Path.Combine(Path.GetTempPath(), "KhubUpdate_" + Guid.NewGuid().ToString("N"));
                string f = await Task.Run(() => Update.Download(r, dir, p => Window.Dispatcher.BeginInvoke((Action)(() => { if (updating) Txt("UpdText").Text = Fmt("upd_down", p); }))));
                Txt("UpdText").Text = L.T("upd_apply"); Shutdown();
                Update.Apply(f, r); Exiting = true; Application.Current.Shutdown();
            }
            catch (Exception e)
            {
                updating = false; Btn("UpdBtn").IsEnabled = Btn("VerBtn").IsEnabled = true; Txt("UpdText").Text = Fmt("upd_ready", r.Version.ToString(3));
                timer.Start(); RegisterAll(); Warn(Update.Blocked(e) ? L.T("upd_blocked") : Fmt("upd_fail", e.Message));
            }
        }
        public static bool TestMode;
    }
}
