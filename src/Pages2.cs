using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Khub
{
    /// Decides what may be deleted on the Space usage page.
    internal static class Protect
    {
        static string Sp(Environment.SpecialFolder f) { return Environment.GetFolderPath(f); }
        /// Folders that are off limits, contents included
        static IEnumerable<string> Trees()
        {
            yield return Sp(Environment.SpecialFolder.Windows); yield return Sp(Environment.SpecialFolder.ProgramFiles); yield return Sp(Environment.SpecialFolder.ProgramFilesX86);
            yield return Sp(Environment.SpecialFolder.CommonApplicationData); yield return Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location);
        }
        /// Folders that cannot be deleted themselves, but their contents can
        static IEnumerable<string> Roots()
        {
            string u = Sp(Environment.SpecialFolder.UserProfile); yield return u; yield return Path.GetDirectoryName(u); yield return u + @"\AppData"; yield return u + @"\AppData\LocalLow"; yield return u + @"\Downloads";
            yield return Path.GetDirectoryName(u) + @"\Public"; yield return Path.GetDirectoryName(u) + @"\Default";
            foreach (Environment.SpecialFolder f in new Environment.SpecialFolder[] { Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.DesktopDirectory,
                Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.MyPictures, Environment.SpecialFolder.MyMusic, Environment.SpecialFolder.MyVideos }) yield return Sp(f);
            string od = Environment.GetEnvironmentVariable("OneDrive"); if (!string.IsNullOrEmpty(od)) yield return od;
        }
        static bool Inside(string p, string root) { return p.Equals(root, StringComparison.OrdinalIgnoreCase) || p.StartsWith(root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase); }
        public static bool InTree(string p) { return Trees().Where(x => !string.IsNullOrEmpty(x)).Any(t => Inside(p, t)); }
        public static bool Blocked(string p)
        {
            p = p.TrimEnd('\\'); if (p.Length < 4) return true; // the drive itself
            string top = p.Substring(3).Split('\\')[0].ToLowerInvariant(); bool isTop = p.IndexOf('\\', 3) < 0;
            if (new string[] { "$recycle.bin", "system volume information", "recovery", "boot", "efi", "$winreagent", "config.msi", "documents and settings", "perflogs" }.Contains(top)) return true;
            if (isTop && (top.EndsWith(".sys") || top.StartsWith("bootmgr") || top == "bootnxt")) return true;
            // A parent of a protected folder cannot be deleted either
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

    /// One output row on the Sound page
    public class OutRow : Notify
    {
        internal readonly AudioDevice Device; internal readonly OutputSpec Spec; internal Action Changed; bool on, free = true; double vol;
        internal OutRow(AudioDevice d, bool on, int delay) { Device = d; Spec = new OutputSpec { Id = d.Id, Name = d.Name, Delay = delay }; this.on = on; Pull(); }
        public string Name { get { return Device.Name; } }
        public bool On { get { return on; } set { if (on == value) return; on = value; Raise("On"); Raise("MoreVis"); if (Changed != null) Changed(); } }
        public string MoreVis { get { return on ? "Visible" : "Collapsed"; } }
        public bool Free { get { return free; } }
        internal void Sample(double v) { vol = v; Raise("Volume"); Raise("VolumeText"); }
        internal void Lock(bool f) { if (free == f) return; free = f; Raise("Free"); }
        public double Volume
        {
            get { return vol; }
            set { if (Math.Abs(vol - value) < 0.5) return; vol = value; Raise("Volume"); Raise("VolumeText"); try { Audio.Volume(Spec.Id).SetMasterVolumeLevelScalar((float)(value / 100), IntPtr.Zero); } catch { } }
        }
        public string VolumeText { get { return L.Pct(Math.Round(vol)); } }
        public int Delay { get { return Spec.Delay; } set { Spec.Delay = value; Raise("Delay"); Raise("DelayText"); } }
        public string DelayText { get { return Spec.Delay + " ms"; } }
        /// The volume may have changed elsewhere
        internal void Pull() { try { float v; Audio.Volume(Spec.Id).GetMasterVolumeLevelScalar(out v); if (Math.Abs(v * 100 - vol) >= 0.5) { vol = v * 100; Raise("Volume"); Raise("VolumeText"); } } catch { } }
    }

    internal partial class MainWindow
    {
        // ================= Space usage: deleting =================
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
            if (!Ask(Fmt("del_ask", list, Util.Size(s.Sum(n => n.Size))) + (warn == "" ? "" : "\n\n" + warn) + LinkWarn(paths))) { MapDeleteState(); return; }
            Cleaner.Recycle(paths, hwnd); bool left = false;
            List<string> gone = s.Where(n => !File.Exists(n.Path) && !Directory.Exists(n.Path)).Select(n => n.Path).ToList(); if (gone.Count > 0) History.Add("delete", Names(gone) + " · " + Util.Size(s.Where(n => gone.Contains(n.Path)).Sum(n => n.Size)), "");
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

        // ================= Sound: boost and multiple outputs =================
        readonly Booster boost = new Booster(); List<OutRow> outs; bool wasBoost; int soundTick;

        void InitSound()
        {
            Task.Run(() => { try { Audio.Restore(); } catch { } });
            Slider s = F<Slider>("VGain"); s.ValueChanged += delegate { boost.Gain = Math.Round(s.Value) / 100; Txt("VGainT").Text = L.Pct(Math.Round(s.Value)); };
            s.Value = Math.Max(100, Math.Min(500, Settings.Int("boost", 150))); boost.Gain = s.Value / 100; Txt("VGainT").Text = L.Pct(s.Value);
            foreach (int x in new int[] { 100, 150, 200, 300, 500 })
            {
                int v = x; Button b = new Button { Content = L.Pct(x), Margin = new Thickness(0, 0, 8, 0) }; b.Click += delegate { s.Value = v; }; F<StackPanel>("VPre").Children.Add(b);
            }
            Btn("VRefresh").Click += delegate { LoadSound(); };
            Btn("VStart").Click += delegate { ToggleSound(); };
        }
        async void ToggleSound()
        {
            Btn("VStart").IsEnabled = false;
            if (boost.Running) await Task.Run(() => boost.Stop());
            else
            {
                List<OutRow> on = outs.Where(o => o.On).ToList(); AudioDevice via = Cmb("VVia").SelectedItem as AudioDevice; SaveOuts();
                if (on.Count > 0 && (via != null || on.Count > 1))
                {
                    bool guard = !TestMode; List<OutputSpec> specs = on.Select(o => o.Spec).ToList(); string def = Audio.Default(0);
                    // No spare output: the first device plays normally and the others get a copy
                    OutRow main = on.FirstOrDefault(o => o.Spec.Id == def) ?? on[0];
                    await Task.Run(() => via != null ? boost.Start(specs, via.Id, true, true, guard) : boost.Start(specs.Where(x => x != main.Spec).ToList(), main.Spec.Id, false, true, guard));
                    if (!boost.Running) Warn(Fmt("v_fail", boost.Error));
                }
            }
            SoundState();
        }
        void SaveOuts() { if (outs != null) Settings.Set("outs", string.Join("|", outs.Select(o => o.Spec.Id + "*" + (o.On ? 1 : 0) + "*" + o.Delay))); }
        void LoadSound()
        {
            if (boost.Running) { SoundState(); return; }
            SaveOuts(); Dictionary<string, string[]> old = new Dictionary<string, string[]>();
            foreach (string x in Settings.Get("outs", "").Split('|')) { string[] q = x.Split('*'); if (q.Length == 3) old[q[0]] = q; }
            try
            {
                string def = Audio.Default(0);
                outs = Audio.Outputs().Select(d =>
                {
                    string[] q; int dl = 0; bool on = d.Id == def; if (old.TryGetValue(d.Id, out q)) { int.TryParse(q[2], out dl); on |= q[1] == "1"; }
                    return new OutRow(d, on, Math.Max(0, Math.Min(400, dl)));
                }).OrderByDescending(o => o.Spec.Id == def).ToList();
            }
            catch (Exception e) { outs = new List<OutRow>(); Warn(e.Message); }
            foreach (OutRow o in outs) o.Changed = FillCarriers;
            F<ItemsControl>("VOuts").ItemsSource = outs; FillCarriers();
        }
        void FillCarriers()
        {
            List<AudioDevice> all = outs.Select(o => o.Device).ToList(); string[] on = outs.Where(o => o.On).Select(o => o.Spec.Id).ToArray();
            List<AudioDevice> free = all.Where(d => !on.Contains(d.Id)).ToList(); AudioDevice was = Cmb("VVia").SelectedItem as AudioDevice;
            Cmb("VVia").ItemsSource = free; Cmb("VVia").SelectedItem = was != null && free.Contains(was) ? was : Audio.Carrier(all, on); SoundState();
        }
        void SoundState()
        {
            bool r = boost.Running; int n = outs == null ? 0 : outs.Count(o => o.On); bool via = Cmb("VVia").SelectedItem != null, can = n > 0 && (via || n > 1); TextBlock t = Txt("VState");
            t.Text = r ? Fmt("v_on", string.Join(" + ", outs.Where(o => o.On).Select(o => o.Spec.Name))) + (boost.Limiting ? " · " + L.T("v_lim") : "") + (boost.Lost != null ? " · " + Fmt("v_lost", boost.Lost) : "")
                : outs == null ? "" : n == 0 ? L.T("v_pick") : !can ? L.T("v_none") : !via ? L.T("v_copy") : L.T("a_idle");
            t.Foreground = (Brush)Window.FindResource(r ? "AccentText" : "Muted");
            Btn("VStart").Content = L.T(r ? "m_stop" : "a_start"); Btn("VStart").IsEnabled = r || can; Cmb("VVia").IsEnabled = Btn("VRefresh").IsEnabled = !r;
            if (outs != null) foreach (OutRow o in outs) o.Lock(!r);
        }
        void SoundTick()
        {
            if (boost.Running || wasBoost) SoundState(); wasBoost = boost.Running;
            if (!Demo && pages[8].IsVisible && outs != null && ++soundTick % 7 == 0) foreach (OutRow o in outs) o.Pull();
        }

        // ================= Drivers =================
        List<DriverItem> drivers; List<DriverUpdate> updates; List<string[]> missing = new List<string[]>(); bool drvBusy; int scanned;

        void InitDrivers()
        {
            Btn("GScan").Click += delegate { LoadDrivers(); };
            Btn("GInstall").Click += delegate { InstallDrivers(); }; Btn("GAll").Click += delegate { InstallAllDrivers(); }; InitGpuDriver();
            Btn("GSite").Click += delegate { DriverItem d = F<ListView>("GList").SelectedItem as DriverItem; if (d != null) System.Diagnostics.Process.Start(Drivers.VendorPage(d)); };
            F<ListView>("GList").SelectionChanged += delegate { Btn("GSite").IsEnabled = F<ListView>("GList").SelectedItem != null; };
            Btn("GSite").IsEnabled = false; Btn("GInstall").IsEnabled = false; Fill("GList", 0); Sortable("GList");
            ToggleButton ok = F<ToggleButton>("GOkOpen"); ok.Checked += delegate { F<Fold>("GOkBody").IsOpen = true; }; ok.Unchecked += delegate { F<Fold>("GOkBody").IsOpen = false; };
            F<CheckBox>("GPickAll").Click += delegate { if (updates != null) foreach (DriverUpdate u in updates) u.On = F<CheckBox>("GPickAll").IsChecked == true; };
            F<ItemsControl>("GUpd").AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, new RoutedEventHandler((s, e) => { Button b = e.OriginalSource as Button; DriverUpdate u = b == null ? null : b.Tag as DriverUpdate; if (u != null && !drvBusy) InstallDriversNow(new List<DriverUpdate> { u }); }));
        }
        async void LoadDrivers() { await LoadDriversNow(); }
        async Task LoadDriversNow()
        {
            if (drvBusy) return; drvBusy = true; Btn("GScan").IsEnabled = Btn("GAll").IsEnabled = false; Btn("GInstall").IsEnabled = false; Txt("GInfo").Text = L.T("drv_read"); DriverHead(-1); Show_("GProg", true); F<ProgressBar>("GProg").IsIndeterminate = true; if (gpuCts == null) gpuCheck = CheckGpuDriver();
            try
            {
                drivers = await Task.Run(() => Drivers.Installed()); missing = await Task.Run(() => { try { return Drivers.Missing(); } catch (Exception) { return new List<string[]>(); } }); F<ListView>("GList").ItemsSource = Drivers.Vendor(drivers);
                Txt("GInfo").Text = L.T("drv_search"); updates = await Task.Run(() => Drivers.Search(drivers, missing));
                List<DriverItem> devs = Catalog.Devices(drivers, missing); Txt("GInfo").Text = Fmt("cat_scan", 0, devs.Count); List<DriverUpdate> wu = updates; Catalog.Unanswered = 0;
                List<DriverUpdate> more = await Task.Run(() => { try { return Catalog.Scan(devs, (a, b) => Window.Dispatcher.BeginInvoke((Action)(() => { if (a < 0) { Txt("GInfo").Text = L.T("cat_wait"); return; } Txt("GInfo").Text = Fmt("cat_scan", a, b); ProgressBar p = F<ProgressBar>("GProg"); p.IsIndeterminate = false; p.Value = 100.0 * a / Math.Max(1, b); })), CancellationToken.None); } catch (Exception e) { CrashLog.Write(e, "catalog"); return new List<DriverUpdate>(); } });
                updates = updates.Concat(more.Where(m => !wu.Any(w => w.Hw != "" && w.Hw.Equals(m.Hw, StringComparison.OrdinalIgnoreCase)))).OrderByDescending(u => u.Missing).ToList(); scanned = devs.Count;
                foreach (DriverUpdate u in updates) u.Changed = DriverButtons;
                F<ItemsControl>("GUpd").ItemsSource = updates; Show_("GUpdCard", updates.Count > 0); Txt("GUpdT").Text = Fmt("drv_old_t", updates.Count); F<CheckBox>("GPickAll").IsChecked = true;
                List<DriverItem> fine = Drivers.Vendor(drivers).Where(d => !updates.Any(u => u.Hw != "" && u.Hw.Equals(d.Hw, StringComparison.OrdinalIgnoreCase))).ToList(); F<ListView>("GList").ItemsSource = fine; Txt("GOkT").Text = Fmt("drv_ok_t", fine.Count); DriverHead(updates.Count); Settings.Set("drv_old", updates.Count);
                Txt("GInfo").Text = Fmt("cat_done", scanned) + " " + (updates.Count == 0 ? (Catalog.Unanswered > 0 ? "" : L.T("cat_none")) : Fmt("drv_found", updates.Count)) + (Catalog.Unanswered > 0 ? " " + Fmt("cat_limit", Catalog.Unanswered) : "") + (missing.Count > 0 ? " " + Fmt("drv_gaps", missing.Count) : "");
                List<string> left = missing.Where(m => !updates.Any(u => Drivers.Fits(u.Hw, m))).Select(m => m[0]).Distinct().ToList(); Txt("GNoWu").Text = left.Count == 0 ? "" : Fmt("drv_nowu", string.Join(", ", left.Take(4)) + (left.Count > 4 ? " +" + (left.Count - 4) : "")); Show_("GNoWu", left.Count > 0);
            }
            catch (Exception e) { Txt("GInfo").Text = Fmt("drv_err", e.Message); }
            drvBusy = false; Btn("GScan").IsEnabled = Btn("GAll").IsEnabled = true; Show_("GProg", false); DriverButtons();
        }
        /// The big line on top: how many drivers are old, or that all is well; -1 while looking
        void DriverHead(int old)
        {
            bool bad = old > 0; Txt("GHead").Text = old < 0 ? L.T("drv_looking") : bad ? Fmt("drv_old_h", old) : L.T(Catalog.Unanswered > 0 ? "drv_part" : "drv_all_ok"); Txt("GHead").Foreground = bad ? new SolidColorBrush(Color.FromRgb(240, 100, 90)) : (Brush)Window.FindResource("Text");
            F<System.Windows.Shapes.Ellipse>("GHeadDot").Fill = new SolidColorBrush(old < 0 ? Color.FromRgb(90, 98, 115) : bad ? Color.FromRgb(229, 80, 70) : Color.FromRgb(40, 170, 130)); Txt("GHeadIcon").Text = old < 0 ? "\uE895" : bad ? "\uE7BA" : "\uE73E";
        }
        /// One click: looks for everything, picks all of it, asks once and installs
        internal async void InstallAllDrivers()
        {
            if (drvBusy) return; if (!App.Admin) { if (Ask(L.T("drv_admin"))) { Persist(); App.Restart(true, "--drivers"); } return; }
            Go(9); await LoadDriversNow(); if (updates == null) return; await gpuCheck; bool gpu = gpuOffer != null && gpuOffer.Newer;
            if (updates.Count == 0 && !gpu) { Warn((Catalog.Unanswered > 0 ? Fmt("cat_limit", Catalog.Unanswered) + "\n\n" : "") + L.T("drv_none") + " " + L.T("gd_same") + (missing.Count > 0 ? "\n\n" + Txt("GNoWu").Text : "")); return; }
            if (updates.Count > 0) { foreach (DriverUpdate u in updates) u.On = true; await InstallDriversNow(); } if (gpu) await GpuDriverRun(false);
        }
        void DriverButtons() { Btn("GInstall").IsEnabled = !drvBusy && updates != null && updates.Any(u => u.On); }
        async void InstallDrivers() { await InstallDriversNow(); }
        Task InstallDriversNow() { return InstallDriversNow(updates.Where(u => u.On).ToList()); }
        async Task InstallDriversNow(List<DriverUpdate> pick)
        {
            if (pick.Count == 0) return;
            if (!App.Admin) { if (Ask(L.T("drv_admin"))) { Persist(); App.Restart(true); } return; }
            if (!Ask(Fmt("drv_ask", string.Join("\n", pick.Select(u => u.Title))))) return;
            drvBusy = true; Btn("GScan").IsEnabled = Btn("GInstall").IsEnabled = Btn("GAll").IsEnabled = false; string msg; int finished = 0; ProgressBar bar = F<ProgressBar>("GProg"); bar.IsIndeterminate = false; bar.Value = 2; Show_("GProg", true); foreach (DriverUpdate u in pick) u.State = L.T("drv_wait");
            Action<DriverUpdate, int> mark = (u, s) => Window.Dispatcher.BeginInvoke((Action)(() => { u.State = L.T(s == 0 ? "drv_busy" : s == 1 ? "drv_done1" : s == 3 ? "drv_kept1" : "drv_fail1"); if (s > 0) { finished++; bar.Value = 100.0 * finished / pick.Count; } }));
            try
            {
                Action<string> say = s => Window.Dispatcher.BeginInvoke((Action)(() => Txt("GInfo").Text = s)); List<DriverUpdate> fromWu = pick.Where(u => !u.Id.StartsWith("catalog:")).ToList(), fromCat = pick.Where(u => u.Id.StartsWith("catalog:")).OrderBy(u => Catalog.Restarts(u) ? 1 : 0).ToList(); SensorHub.Hold = true;
                InstallResult r = await Task.Run(() => { if (fromWu.Count > 0) return Drivers.Install(fromWu, say, mark); say(L.T("drv_point")); return new InstallResult { RestorePoint = Drivers.RestorePoint() }; });
                foreach (DriverUpdate u in fromCat) { DriverUpdate k = u; say(Fmt("drv_doing", k.Title)); mark(k, 0); bool boot = false; DriverOutcome o = await Task.Run(() => { try { return Catalog.Install(k, out boot); } catch (Exception e) { CrashLog.Write(e, "driver"); r.Why.Add(k.Title + ": " + e.Message); return DriverOutcome.Failed; } }); mark(k, o == DriverOutcome.Installed ? 1 : o == DriverOutcome.Kept ? 3 : 2); if (o == DriverOutcome.Installed) r.Ok++; else if (o == DriverOutcome.Kept) { r.Kept++; Catalog.Keep(k); } else r.Failed++; if (boot) r.Reboot = true; }
                History.Add("driver", string.Join(", ", pick.Select(u => u.Title)) + " · " + Fmt("drv_done", r.Ok, r.Failed), ""); msg = Drivers.Summary(r);
            }
            catch (Exception e) { msg = Fmt("drv_err", e.Message); }
            finally { SensorHub.Hold = false; Adl.Reset(); Nvml.Reset(); NvApi.Reset(); }
            drvBusy = false; Warn(msg); LoadDrivers();
        }
    }
}
