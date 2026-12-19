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
        /// Setup ile kurulduysa yanında kaldırıcı vardır; yoksa tek dosyalık sürümdür.
        static bool Installed { get { return File.Exists(Path.Combine(Path.GetDirectoryName(Exe), "unins000.exe")); } }

        static WebClient Client()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            WebClient w = new WebClient(); w.Headers[HttpRequestHeader.UserAgent] = "Khub"; w.Encoding = System.Text.Encoding.UTF8; return w;
        }
        public static Release Latest(bool installed) { using (WebClient w = Client()) return Parse(w.DownloadString(Api), installed); }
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
                // Yalnızca Khub'ın kendi deposundan ve özeti bilinen dosya kabul edilir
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

        /// İndirilen dosyayı uygular. Dönünce program kapanmalıdır; yeni sürüm kendiliğinden açılır.
        public static void Apply(string file, Release r)
        {
            string exe = Exe, dir = Path.GetDirectoryName(exe);
            if (Installed)
            {
                string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles); bool all = dir.StartsWith(pf, StringComparison.OrdinalIgnoreCase);
                // Dosya açık tutulur: denetimden sonra çalışana kadar değiştirilemez
                using (FileStream hold = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    using (SHA256 h = SHA256.Create()) if (BitConverter.ToString(h.ComputeHash(hold)).Replace("-", "").ToLowerInvariant() != r.Sha256) throw new InvalidDataException(L.T("upd_hash"));
                    App.Release();
                    try { Process.Start(new ProcessStartInfo(file, "/SILENT /SUPPRESSMSGBOXES /NORESTART /RELAUNCH=1 " + (all ? "/ALLUSERS" : "/CURRENTUSER") + " /DIR=\"" + dir + "\"") { UseShellExecute = true }); }
                    catch { App.Reacquire(); throw; }
                }
                return;
            }
            // Çalışan exe silinemez ama yeniden adlandırılabilir
            string old = exe + ".old"; if (File.Exists(old)) File.Delete(old);
            string next = exe + ".new"; File.Copy(file, next, true);
            File.Move(exe, old);
            try { File.Move(next, exe); } catch { File.Move(old, exe); throw; }
            App.Release(); Process.Start(new ProcessStartInfo(exe, "--restart") { UseShellExecute = true });
        }
        public static void CleanOld() { try { if (File.Exists(Exe + ".old")) File.Delete(Exe + ".old"); } catch { } }
    }

    internal partial class MainWindow
    {
        Release update; bool updating;

        void InitUpdate()
        {
            Txt("VerText").Text = "Khub " + Update.Current.ToString(3);
            Btn("UpdBtn").Click += delegate { DoUpdate(); };
            Window.Loaded += delegate { CheckUpdate(); };
        }
        async void CheckUpdate()
        {
            if (TestMode) return;
            while (true)
            {
                try
                {
                    Release r = await Task.Run(() => { Update.CleanOld(); return Update.Latest(); });
                    if (r != null && r.Version > Update.Current && !updating) { update = r; Txt("UpdText").Text = Fmt("upd_ready", r.Version.ToString(3)); F<FrameworkElement>("UpdCard").Visibility = Visibility.Visible; }
                }
                catch { } // internet yoksa sessizce geç
                await Task.Delay(TimeSpan.FromHours(6));
            }
        }
        async void DoUpdate()
        {
            if (updating || update == null) return;
            updating = true; Btn("UpdBtn").IsEnabled = false; Release r = update;
            try
            {
                string dir = Path.Combine(Path.GetTempPath(), "KhubUpdate_" + Guid.NewGuid().ToString("N"));
                string f = await Task.Run(() => Update.Download(r, dir, p => Window.Dispatcher.BeginInvoke((Action)(() => { if (updating) Txt("UpdText").Text = Fmt("upd_down", p); }))));
                Txt("UpdText").Text = L.T("upd_apply"); Shutdown();
                Update.Apply(f, r); Application.Current.Shutdown();
            }
            catch (Exception e)
            {
                updating = false; Btn("UpdBtn").IsEnabled = true; Txt("UpdText").Text = Fmt("upd_ready", r.Version.ToString(3));
                timer.Start(); RegisterAll(); Warn(Fmt("upd_fail", e.Message));
            }
        }
        public static bool TestMode;
    }
}
