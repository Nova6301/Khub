using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Khub
{
    /// Yer kullanımı sayfasında neyin silinebileceğine karar verir.
    internal static class Protect
    {
        static string Sp(Environment.SpecialFolder f) { return Environment.GetFolderPath(f); }
        /// İçi dahil hiç dokunulmayacak klasörler
        static IEnumerable<string> Trees()
        {
            yield return Sp(Environment.SpecialFolder.Windows); yield return Sp(Environment.SpecialFolder.ProgramFiles); yield return Sp(Environment.SpecialFolder.ProgramFilesX86);
            yield return Sp(Environment.SpecialFolder.CommonApplicationData); yield return Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location);
        }
        /// Kendisi silinemeyen ama içindekiler silinebilen klasörler
        static IEnumerable<string> Roots()
        {
            string u = Sp(Environment.SpecialFolder.UserProfile); yield return u; yield return Path.GetDirectoryName(u); yield return u + @"\AppData"; yield return u + @"\AppData\LocalLow"; yield return u + @"\Downloads";
            yield return Path.GetDirectoryName(u) + @"\Public"; yield return Path.GetDirectoryName(u) + @"\Default";
            foreach (Environment.SpecialFolder f in new Environment.SpecialFolder[] { Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.DesktopDirectory,
                Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.MyPictures, Environment.SpecialFolder.MyMusic, Environment.SpecialFolder.MyVideos }) yield return Sp(f);
            string od = Environment.GetEnvironmentVariable("OneDrive"); if (!string.IsNullOrEmpty(od)) yield return od;
        }
        static bool Inside(string p, string root) { return p.Equals(root, StringComparison.OrdinalIgnoreCase) || p.StartsWith(root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase); }
        public static bool Blocked(string p)
        {
            p = p.TrimEnd('\\'); if (p.Length < 4) return true; // sürücünün kendisi
            string top = p.Substring(3).Split('\\')[0].ToLowerInvariant(); bool isTop = p.IndexOf('\\', 3) < 0;
            if (new string[] { "$recycle.bin", "system volume information", "recovery", "boot", "efi", "$winreagent", "config.msi", "documents and settings", "perflogs" }.Contains(top)) return true;
            if (isTop && (top.EndsWith(".sys") || top.StartsWith("bootmgr") || top == "bootnxt")) return true;
            // Korunan bir klasörü içinde barındıran üst klasör de silinemez
            return Trees().Where(x => !string.IsNullOrEmpty(x)).Any(t => Inside(p, t) || Inside(t, p)) || Roots().Where(x => !string.IsNullOrEmpty(x)).Any(t => Inside(t, p));
        }
        public static string Warning(List<string> paths, List<AppItem> apps)
        {
            List<string> w = new List<string>(); string ad = Sp(Environment.SpecialFolder.UserProfile) + @"\AppData", od = Environment.GetEnvironmentVariable("OneDrive");
            List<string> names = apps.Where(a => a.Location != null && paths.Any(p => Inside(a.Location, p) || Inside(p, a.Location))).Select(a => a.Name).Distinct().ToList();
            if (names.Count > 0) w.Add(string.Format(L.T("del_app"), string.Join(", ", names.Take(4)) + (names.Count > 4 ? "…" : "")));
            if (paths.Any(p => Inside(p, ad))) w.Add(L.T("del_appdata"));
            if (!string.IsNullOrEmpty(od) && paths.Any(p => Inside(p, od))) w.Add(L.T("del_onedrive"));
            return string.Join("\n\n", w);
        }
    }

    internal partial class MainWindow
    {
        // ================= Yer kullanımı: silme =================
        static bool Deletable(Node n) { return !n.Virtual && !Protect.Blocked(n.Path); }
        List<Node> MapPick() { return F<ListView>("XList").SelectedItems.Cast<Node>().ToList(); }
        void MapDeleteState()
        {
            List<Node> s = MapPick(); bool any = s.Count > 0, ok = any && s.All(Deletable);
            Btn("XDelete").IsEnabled = ok;
            if (mapNode == null) return;
            Txt("XInfo").Text = !any ? Fmt("map_info", Util.Size(mapNode.Size), mapNode.Files.ToString("N0")) : ok ? Fmt("map_sel", s.Count, Util.Size(s.Sum(n => n.Size))) : L.T("del_blocked");
        }
        async void DeleteMap()
        {
            List<Node> s = MapPick(); if (mapNode == null || s.Count == 0 || !s.All(Deletable)) return;
            Btn("XDelete").IsEnabled = false; List<string> paths = s.Select(n => n.Path).ToList(); Node at = mapNode;
            string warn = await Task.Run(() => Protect.Warning(paths, Apps.Desktop())); if (mapNode != at) return;
            string list = string.Join("\n", paths.Take(6)) + (paths.Count > 6 ? "\n…" : "");
            if (!Ask(Fmt("del_ask", list, Util.Size(s.Sum(n => n.Size))) + (warn == "" ? "" : "\n\n" + warn))) { MapDeleteState(); return; }
            Cleaner.Recycle(paths, hwnd); bool left = false;
            foreach (Node n in s)
            {
                if (File.Exists(n.Path) || Directory.Exists(n.Path)) { left = true; continue; }
                RemoveNode(n);
            }
            ShowNode(at, null); F<ListView>("XList").Items.Refresh();
            if (left) Warn(L.T("del_left")); else Txt("XInfo").Text = L.T("del_done");
        }
        public static void RemoveNode(Node n)
        {
            n.Parent.Kids.Remove(n);
            for (Node p = n.Parent; p != null; p = p.Parent) { p.Size -= n.Size; p.Files -= n.Files; if (p.Parent != null && p.Parent.Kids != null) p.Parent.Kids.Sort((a, b) => b.Size.CompareTo(a.Size)); }
        }

        // ================= Ses yükseltici =================
        readonly Booster boost = new Booster(); List<AudioDevice> outs; bool audioFill, wasBoost;

        void InitSound()
        {
            Task.Run(() => { try { Audio.Restore(); } catch { } });
            Slider s = F<Slider>("VGain"); s.ValueChanged += delegate { boost.Gain = Math.Round(s.Value) / 100; Txt("VGainT").Text = "%" + Math.Round(s.Value); };
            s.Value = Math.Max(100, Math.Min(500, Settings.Int("boost", 150))); boost.Gain = s.Value / 100; Txt("VGainT").Text = "%" + s.Value;
            foreach (int p in new int[] { 100, 150, 200, 300, 500 })
            {
                int v = p; Button b = new Button { Content = "%" + p, Margin = new Thickness(0, 0, 8, 0) }; b.Click += delegate { s.Value = v; }; F<StackPanel>("VPre").Children.Add(b);
            }
            Cmb("VOut").SelectionChanged += delegate { if (!audioFill) FillCarriers(); };
            Btn("VRefresh").Click += delegate { LoadSound(); };
            Btn("VStart").Click += async delegate
            {
                Btn("VStart").IsEnabled = false;
                if (boost.Running) await Task.Run(() => boost.Stop());
                else
                {
                    AudioDevice t = Cmb("VOut").SelectedItem as AudioDevice, c = Cmb("VVia").SelectedItem as AudioDevice;
                    if (t != null && c != null) { await Task.Run(() => boost.Start(t.Id, c.Id, !TestMode)); if (!boost.Running) Warn(Fmt("v_fail", boost.Error)); }
                }
                SoundState();
            };
        }
        void LoadSound()
        {
            if (boost.Running) { SoundState(); return; }
            audioFill = true;
            try { outs = Audio.Outputs(); string def = Audio.Default(0); Cmb("VOut").ItemsSource = outs; Cmb("VOut").SelectedItem = outs.FirstOrDefault(d => d.Id == def) ?? outs.FirstOrDefault(); }
            catch (Exception e) { outs = new List<AudioDevice>(); Warn(e.Message); }
            finally { audioFill = false; }
            FillCarriers();
        }
        void FillCarriers()
        {
            AudioDevice t = Cmb("VOut").SelectedItem as AudioDevice; if (t == null) { SoundState(); return; }
            List<AudioDevice> o = outs.Where(d => d.Id != t.Id).ToList(); Cmb("VVia").ItemsSource = o; Cmb("VVia").SelectedItem = Audio.Carrier(outs, t.Id) ?? o.FirstOrDefault(); SoundState();
        }
        void SoundState()
        {
            bool r = boost.Running, can = Cmb("VVia").SelectedItem != null; TextBlock t = Txt("VState");
            t.Text = r ? Fmt("v_on", ((AudioDevice)Cmb("VOut").SelectedItem).Name) + (boost.Limiting ? " · " + L.T("v_lim") : "") : outs == null || can ? L.T("a_idle") : L.T("v_none");
            t.Foreground = (Brush)Window.FindResource(r ? "Accent" : "Muted");
            Btn("VStart").Content = L.T(r ? "m_stop" : "a_start"); Btn("VStart").IsEnabled = r || can;
            Cmb("VOut").IsEnabled = Cmb("VVia").IsEnabled = Btn("VRefresh").IsEnabled = !r;
        }
        void SoundTick() { if (boost.Running || wasBoost) SoundState(); wasBoost = boost.Running; }

        // ================= Sürücüler =================
        List<DriverItem> drivers; List<DriverUpdate> updates; bool drvBusy;

        void InitDrivers()
        {
            Btn("GScan").Click += delegate { LoadDrivers(); };
            Btn("GInstall").Click += delegate { InstallDrivers(); };
            Btn("GSite").Click += delegate { DriverItem d = F<ListView>("GList").SelectedItem as DriverItem; if (d != null) System.Diagnostics.Process.Start(Drivers.VendorPage(d)); };
            F<ListView>("GList").SelectionChanged += delegate { Btn("GSite").IsEnabled = F<ListView>("GList").SelectedItem != null; };
            Btn("GSite").IsEnabled = false; Btn("GInstall").IsEnabled = false; Fill("GList", 0); Fill("GUpd", 1); Sortable("GList");
        }
        async void LoadDrivers()
        {
            if (drvBusy) return; drvBusy = true; Btn("GScan").IsEnabled = false; Btn("GInstall").IsEnabled = false; Txt("GInfo").Text = L.T("drv_read");
            try
            {
                drivers = await Task.Run(() => Drivers.Installed()); F<ListView>("GList").ItemsSource = Drivers.Vendor(drivers);
                Txt("GInfo").Text = L.T("drv_search"); updates = await Task.Run(() => Drivers.Search(drivers));
                foreach (DriverUpdate u in updates) u.Changed = DriverButtons;
                F<ListView>("GUpd").ItemsSource = updates; F<FrameworkElement>("GUpdCard").Visibility = updates.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                Txt("GInfo").Text = updates.Count == 0 ? L.T("drv_none") : Fmt("drv_found", updates.Count);
            }
            catch (Exception e) { Txt("GInfo").Text = Fmt("drv_err", e.Message); }
            drvBusy = false; Btn("GScan").IsEnabled = true; DriverButtons();
        }
        void DriverButtons() { Btn("GInstall").IsEnabled = !drvBusy && updates != null && updates.Any(u => u.On); }
        async void InstallDrivers()
        {
            List<DriverUpdate> pick = updates.Where(u => u.On).ToList(); if (pick.Count == 0) return;
            if (!App.Admin) { if (Ask(L.T("drv_admin"))) { Persist(); App.Restart(true); } return; }
            if (!Ask(Fmt("drv_ask", string.Join("\n", pick.Select(u => u.Title))))) return;
            drvBusy = true; Btn("GScan").IsEnabled = Btn("GInstall").IsEnabled = false; string msg;
            try
            {
                InstallResult r = await Task.Run(() => Drivers.Install(pick, s => Window.Dispatcher.BeginInvoke((Action)(() => Txt("GInfo").Text = s))));
                msg = Fmt("drv_done", r.Ok, r.Failed) + (r.Reboot ? "\n\n" + L.T("drv_reboot") : "") + (r.RestorePoint ? "" : "\n\n" + L.T("drv_nopoint"));
            }
            catch (Exception e) { msg = Fmt("drv_err", e.Message); }
            drvBusy = false; MessageBox.Show(Window, msg, "Khub"); LoadDrivers();
        }
    }
}
