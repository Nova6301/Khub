using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;

namespace Khub
{
    internal partial class MainWindow
    {
        public readonly Window Window;
        readonly MacroEngine macro = new MacroEngine();
        readonly ClickerEngine clicker = new ClickerEngine();
        readonly DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(150) };
        readonly FrameworkElement[] pages;
        IntPtr hwnd;
        int tick;

        T F<T>(string name) where T : class { return (T)Window.FindName(name); }
        TextBlock Txt(string n) { return F<TextBlock>(n); }
        TextBox Box(string n) { return F<TextBox>(n); }
        Button Btn(string n) { return F<Button>(n); }
        ComboBox Cmb(string n) { return F<ComboBox>(n); }
        bool Checked(string n) { return F<ToggleButton>(n).IsChecked == true; }
        void Check(string n) { F<ToggleButton>(n).IsChecked = true; }
        static string Fmt(string key, params object[] a) { return string.Format(L.T(key), a); }
        static bool gliding;
        void Warn(string m) { Dialog.Show(Window, m, false); }
        bool Ask(string m) { return Dialog.Show(Window, m, true); }

        public MainWindow(string page)
        {
            // The window is created before Application.Run; needed so awaits return to the UI thread
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            if (!gliding) { gliding = true; Glide.Init(); } Render.Normal(); Window = (Window)XamlReader.Parse(Theme.Apply(L.Xaml(App.Resource("MainWindow.xaml"))).Replace("assembly=SELF", "assembly=" + System.Reflection.Assembly.GetExecutingAssembly().GetName().Name));
            try { Window.Icon = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location).Handle, Int32Rect.Empty, null); } catch { }
            Window.Height = Math.Min(Window.Height, SystemParameters.WorkArea.Height - 10); Window.Width = Math.Min(Window.Width, SystemParameters.WorkArea.Width - 10);
            pages = Enumerable.Range(0, 30).Select(i => F<FrameworkElement>(i == 19 ? "LDup" : "P" + i)).ToArray();

            InitNav(); InitMouse();

            Btn("AdminBtn").Visibility = App.Admin ? Visibility.Collapsed : Visibility.Visible;
            Btn("AdminBtn").Click += delegate { Persist(); App.Restart(true); };
            (L.Lang == 0 ? F<RadioButton>("LangTr") : F<RadioButton>("LangEn")).IsChecked = true;
            F<RadioButton>("LangTr").Checked += delegate { SetLang("tr"); }; F<RadioButton>("LangEn").Checked += delegate { SetLang("en"); };

            Txt("KJitT").Text = L.Pct(0);
            InitClean(); InitDesk(); if (!TestMode && !Demo) DeskLayer.Load(); InitMap(); InitLarge(); InitSound(); InitDrivers(); InitSpeed(); InitRelief(); InitApps(); InitSystem(); InitMacro(); InitClicker(); InitHotkeys(); InitTests(); InitInput(); InitSettings(); InitReport(); InitGame(); InitDup(); InitAutoClean(); InitNet(); InitTemp(); InitDoctor(); InitHeat(); InitGames(); InitPhone(); InitCard(); InitFan(); InitFoot(); InitMats(); Switch("NRgb", Opt("case_rgb", true), v => { Settings.Set("case_rgb", v ? 1 : 0); if (caseView != null) caseView.RgbOn = v; }); InitUpdate();

            Window.SourceInitialized += delegate
            {
                hwnd = new WindowInteropHelper(Window).Handle;
                int dark = Theme.Light ? 0 : 1; Native.DwmSetWindowAttribute(hwnd, 20, ref dark, 4);
                int bar = Theme.Bar; Native.DwmSetWindowAttribute(hwnd, 35, ref bar, 4); // title bar in the colour of the sidebar, Windows 11 only
                HwndSource.FromHwnd(hwnd).AddHook(WndProc);
                RegisterAll(); if (!TestMode) Native.RegisterHotKey(hwnd, 4, 0x4000 | 2 | 4, 0x76); TrayState(); StartChecks();
            };
            Window.Closing += (s, e) =>
            {
                if (!Exiting && !TestMode && Opt("tray", false)) { e.Cancel = true; Persist(); Window.Hide(); if (Settings.Int("trayhint", 0) == 0) { Settings.Set("trayhint", 1); Settings.Save(); Notify("Khub", L.T("tr_hint"), null); } TrayState(); return; }
                Shutdown();
            };
            Window.StateChanged += delegate { if (Window.WindowState == WindowState.Minimized) Render.Trim(true); }; Window.IsVisibleChanged += delegate { if (!Window.IsVisible && hwnd != IntPtr.Zero && !Exiting && !TestMode) Render.Trim(true); };
            timer.Tick += delegate { Tick(); }; timer.Start();
            int p; int.TryParse(page, out p); Go(p);
        }

        void SetLang(string l) { Settings.Set("lang", l); Persist(); App.Restart(false); }
        public void ShowPage(int n)
        {
            for (int i = 0; i < pages.Length; i++) if (i != 19) pages[i].Visibility = i == n ? Visibility.Visible : Visibility.Collapsed;
            Remember(n); trimAt = tick + 40; // six seconds after the last page change
            if (n == 24) Render.Fast(); else if (!OverlayOn) Render.Normal(); // 3D needs the graphics card; other pages look the same without it and use less memory
            Fade(pages[n]); Settings.Set("page", n); if (Demo) return;
            if (n == HomePage) LoadHome(); if (n == 14) LoadScreens();
            if (n == 0 && !cleanLoaded) ScanClean();
            if (n == 10) RefreshProcs(); if (n == 21 && !doctorDone) RunDoctor(); if (n == 22) LoadGames(); if (n == 23) LoadHeat(); if (n == 24) LoadCase(); if (n == 25) PhoneState(); if (n == 26) LoadCard(); if (n == 27) LoadFan();
            if (n == 7) LoadMap(); if (n == 8 && outs == null) LoadSound(); if (n == 9 && drivers == null) LoadDrivers();
            if (n == 2 && apps == null) LoadApps();
            if (n == 3 && sections == null) LoadSystem(); if (n == 29) LoadDesk();
            if (n == 4 && F<ItemsControl>("DDisks").ItemsSource == null) LoadDisks();
        }
        void Shutdown()
        {
            DeskLayer.Stop(); timer.Stop(); clicker.Stop(); boost.Stop(); StopTests(); trackFps = false; StopGames(); StopGame(); StopPhone(); StopFan();
            if (macro.Recording) macro.StopRecording(false);
            macro.StopPlaying(); Persist();
            for (int i = 1; i <= 4; i++) Native.UnregisterHotKey(hwnd, i);
        }

        // ================= Cleanup =================
        List<Category> cats; bool cleanLoaded, cleanBusy;

        void InitClean()
        {
            Btn("CScan").Click += delegate { ScanClean(); };
            Btn("CClean").Click += delegate { DoClean(); };
            F<ListBox>("CList").SelectionChanged += delegate { ShowFiles(); };
            Fill("CFiles", 1);
        }
        void CleanBusy(bool b, string text)
        {
            cleanBusy = b; Btn("CScan").IsEnabled = !b; Btn("CClean").IsEnabled = !b && cats != null && cats.Sum(c => c.Selected) > 0;
            F<ListBox>("CList").IsEnabled = !b; F<ListView>("CFiles").IsEnabled = !b;
            if (text != null) Txt("CInfo").Text = text;
        }
        async void ScanClean()
        {
            if (cleanBusy) return;
            cleanLoaded = true;
            if (cats == null)
            {
                cats = Cleaner.Build();
                foreach (Category c in cats) { c.On = c.DefaultOn; c.Changed = UpdateClean; }
                F<ListBox>("CList").ItemsSource = cats;
            }
            CleanBusy(true, L.T("scanning"));
            foreach (Category c in cats)
            {
                Category k = c;
                await Task.Run(() => Cleaner.Scan(k, CancellationToken.None));
                foreach (FileItem f in k.Files) f.Changed = UpdateClean;
                k.RaiseAll();
            }
            Btn("CScan").Content = L.T("rescan");
            CleanBusy(false, null); UpdateClean(); ShowFiles();
        }
        void UpdateClean()
        {
            if (cleanBusy) return;
            long s = cats.Sum(c => c.Selected);
            Txt("CSel").Text = Util.Size(s); Txt("CInfo").Text = Fmt("clean_total", Util.Size(cats.Sum(c => c.Total)));
            Btn("CClean").IsEnabled = s > 0;
        }
        void ShowFiles()
        {
            Category c = F<ListBox>("CList").SelectedItem as Category; ListView v = F<ListView>("CFiles");
            if (c == null) { v.ItemsSource = null; Txt("CDetail").Text = L.T("detail_pick"); Txt("CWhere").Visibility = Visibility.Collapsed; return; }
            v.ItemsSource = c.Bin ? null : c.Files.Take(500).ToList();
            Txt("CDetail").Text = c.Bin ? L.T("detail_bin") : c.Files.Count > 500 ? Fmt("detail_top", 500, c.Files.Count.ToString("N0")) : Fmt("detail_all", c.Files.Count);
            string where = string.Join("\n", c.Roots.Where(Directory.Exists).Take(3)); Txt("CWhere").Text = where; Txt("CWhere").Visibility = where == "" ? Visibility.Collapsed : Visibility.Visible;
        }
        async void DoClean()
        {
            if (!Ask(Fmt("clean_ask", Txt("CSel").Text))) return;
            CleanBusy(true, L.T("cleaning"));
            long freed = 0; int failed = 0; List<Category> todo = cats.Where(c => c.On).ToList();
            await Task.Run(() => { foreach (Category c in todo) Cleaner.Clean(c, ref freed, ref failed, delegate { }); });
            foreach (Category c in todo)
            {
                Category k = c;
                await Task.Run(() => Cleaner.Scan(k, CancellationToken.None));
                foreach (FileItem f in k.Files) f.Changed = UpdateClean;
                k.RaiseAll();
            }
            CleanBusy(false, null); UpdateClean(); ShowFiles();
            if (freed > 0) History.Add("clean", string.Join(", ", todo.Select(c => c.Title)) + " · " + Util.Size(freed), ""); Txt("CInfo").Text = Fmt("clean_done", Util.Size(freed)) + (failed > 0 ? " " + Fmt("clean_fail", failed.ToString("N0")) : "");
        }

        // ================= Large files =================
        CancellationTokenSource largeCts; List<FileItem> large;

        void InitLarge()
        {
            ComboBox w = Cmb("LWhere");
            w.Items.Add(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            foreach (DriveInfo d in DriveInfo.GetDrives()) if (d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable) w.Items.Add(d.Name);
            w.SelectedIndex = 0;
            Btn("LBrowse").Click += delegate
            {
                using (System.Windows.Forms.FolderBrowserDialog f = new System.Windows.Forms.FolderBrowserDialog())
                    if (f.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                    { if (!w.Items.Contains(f.SelectedPath)) w.Items.Add(f.SelectedPath); w.SelectedItem = f.SelectedPath; }
            };
            Btn("LScan").Click += delegate { if (largeCts != null) largeCts.Cancel(); else ScanLarge(); };
            Btn("LDelete").IsEnabled = false;
            Btn("LDelete").Click += delegate { DeleteLarge(); };
            Btn("LOpen").Click += delegate { FileItem f = F<ListView>("LFiles").SelectedItem as FileItem; if (f != null) Reveal(f.Path); };
            Sortable("LFiles"); Fill("LFiles", 1);
        }
        async void ScanLarge()
        {
            double mb; if (!Num("LMin", "large_min", 1, 10000000, out mb)) return;
            string root = (string)Cmb("LWhere").SelectedItem; Button b = Btn("LScan");
            largeCts = new CancellationTokenSource(); CancellationToken ct = largeCts.Token;
            b.Content = L.T("m_stop"); Btn("LDelete").IsEnabled = false;
            try
            {
                large = await Task.Run(() => Cleaner.FindLarge(root, (long)(mb * 1048576), ct,
                    n => Window.Dispatcher.BeginInvoke((Action)(() => { if (largeCts != null) Txt("LInfo").Text = Fmt("large_prog", n.ToString("N0")); }))));
            }
            finally { largeCts = null; b.Content = L.T("scan"); }
            foreach (FileItem f in large) f.Changed = UpdateLarge;
            F<ListView>("LFiles").ItemsSource = large; UpdateLarge();
        }
        void UpdateLarge()
        {
            List<FileItem> s = large.Where(f => f.On).ToList(); Btn("LDelete").IsEnabled = s.Count > 0;
            Txt("LInfo").Text = s.Count > 0 ? Fmt("large_sel", s.Count, Util.Size(s.Sum(f => f.Size))) : Fmt("large_found", large.Count, Util.Size(large.Sum(f => f.Size)));
        }
        static string Names(IEnumerable<string> paths) { List<string> l = paths.ToList(); return string.Join(", ", l.Take(3)) + (l.Count > 3 ? " +" + (l.Count - 3) : ""); }
        /// Large files are listed wherever they are, so say it when some belong to a program
        static string PartWarn(IEnumerable<string> paths) { ProgramParts p = new ProgramParts(); HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase); int n = 0; foreach (string f in paths) { if (seen.Add(Path.GetDirectoryName(f))) p.Above(f); if (p.Owns(f)) n++; } return n == 0 ? "" : "\n\n" + Fmt("large_code", n.ToString("N0")); }
        void DeleteLarge()
        {
            List<FileItem> s = large.Where(f => f.On).ToList();
            if (s.Count == 0 || !Ask(Fmt("recycle_ask", s.Count, Util.Size(s.Sum(f => f.Size))) + LinkWarn(s.Select(f => f.Path)) + PartWarn(s.Select(f => f.Path)))) return;
            Cleaner.Recycle(s.Select(f => f.Path), hwnd);
            bool left = s.Any(f => File.Exists(f.Path)); List<FileItem> gone = s.Where(f => !File.Exists(f.Path)).ToList(); if (gone.Count > 0) History.Add("delete", Names(gone.Select(f => f.Path)) + " · " + Util.Size(gone.Sum(f => f.Size)), "");
            large = large.Where(f => File.Exists(f.Path)).ToList();
            F<ListView>("LFiles").ItemsSource = large; UpdateLarge();
            if (left) Warn(L.T("recycle_fail"));
        }
        static void Reveal(string path) { Process.Start("explorer.exe", "/select,\"" + path + "\""); }

        // ================= Apps =================
        List<AppItem> apps; CancellationTokenSource appCts;

        void InitApps()
        {
            Btn("ARefresh").Click += delegate { LoadApps(); };
            Btn("ARemove").Click += delegate { RemoveApp(); };
            Btn("AOpen").Click += delegate
            {
                AppItem a = F<ListView>("AList").SelectedItem as AppItem; if (a == null) return;
                if (a.Location == null || !Directory.Exists(a.Location)) Warn(L.T("no_loc")); else Process.Start("explorer.exe", "\"" + a.Location + "\"");
            };
            Box("ASearch").TextChanged += delegate { if (apps != null) { CollectionViewSource.GetDefaultView(apps).Refresh(); AppInfo(); } };
            F<ListView>("AList").SelectionChanged += delegate { AppButtons(); };
            AppButtons(); Sortable("AList"); Fill("AList", 0);
            F<ListView>("AList").MouseDoubleClick += delegate { Btn("AOpen").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); };
            F<ListBox>("ADrives").SelectionChanged += delegate { if (apps != null) { CollectionViewSource.GetDefaultView(apps).Refresh(); AppInfo(); } };
        }
        void AppButtons() { bool s = F<ListView>("AList").SelectedItem != null; Btn("ARemove").IsEnabled = s; Btn("AOpen").IsEnabled = s; }
        bool AppMatch(object o)
        {
            AppItem a = (AppItem)o; DriveCard d = F<ListBox>("ADrives").SelectedItem as DriveCard;
            if (d != null && d.Letter != null && d.Letter != a.Drive) return false;
            string q = Box("ASearch").Text.Trim(); CompareInfo c = CultureInfo.CurrentCulture.CompareInfo;
            return q == "" || c.IndexOf(a.Name, q, CompareOptions.IgnoreCase) >= 0 || c.IndexOf(a.Publisher ?? "", q, CompareOptions.IgnoreCase) >= 0;
        }
        async void LoadApps()
        {
            if (appCts != null) appCts.Cancel();
            CancellationTokenSource my = appCts = new CancellationTokenSource();
            Txt("AInfo").Text = L.T("apps_load");
            List<AppItem> list = await Task.Run(() => Apps.List()); if (my.IsCancellationRequested) return;
            string keep = appCards == null ? null : ((DriveCard)F<ListBox>("ADrives").SelectedItem).Letter;
            apps = null; appCards = DriveCard.All(true); F<ListBox>("ADrives").ItemsSource = appCards;
            F<ListBox>("ADrives").SelectedIndex = Math.Max(0, appCards.FindIndex(c => c.Letter == keep));
            appsBusy = true; apps = list;
            ICollectionView v = CollectionViewSource.GetDefaultView(apps);
            v.Filter = AppMatch; v.SortDescriptions.Add(new SortDescription("Size", ListSortDirection.Descending));
            F<ListView>("AList").ItemsSource = v; AppInfo();
            Task icons = Task.Run(() => Apps.LoadIcons(list, my.Token));
            await Task.Run(() => Apps.Measure(list, my.Token)); await icons; if (my.IsCancellationRequested) return;
            long max = Math.Max(1, list.Max(a => a.Size)); foreach (AppItem a in list) a.Share = 100.0 * a.Size / max;
            appsBusy = false; v.Refresh(); AppInfo();
        }
        List<DriveCard> appCards; bool appsBusy;
        // Apps sharing a folder are counted once in the total
        static long Total(IEnumerable<AppItem> l) { return l.GroupBy(a => a.Location ?? a.Name + a.Version).Sum(g => g.Max(a => a.Size)); }
        void AppInfo()
        {
            foreach (DriveCard c in appCards)
            {
                DriveCard k = c; List<AppItem> l = apps.Where(a => k.Letter == null || a.Drive == k.Letter).ToList();
                c.Extra = appsBusy ? Fmt("card_busy", l.Count) : Fmt("card_apps", l.Count, Util.Size(Total(l)));
            }
            List<AppItem> shown = CollectionViewSource.GetDefaultView(apps).Cast<AppItem>().ToList();
            Txt("AInfo").Text = appsBusy ? Fmt("apps_measure", shown.Count) : Fmt("apps_done", shown.Count, Util.Size(Total(shown)));
        }
        async void RemoveApp()
        {
            AppItem a = F<ListView>("AList").SelectedItem as AppItem; if (a == null || !Ask(Fmt("apps_ask", a.Name))) return;
            Btn("ARemove").IsEnabled = false; Txt("AInfo").Text = Fmt("apps_wait", a.Name);
            try { await Task.Run(() => Apps.Remove(a)); History.Add("uninstall", a.Name + " " + a.Version, ""); }
            catch (Win32Exception e) { if (e.NativeErrorCode != 1223) Warn(e.Message); }
            catch (Exception e) { Warn(e.Message); }
            LoadApps(); AppButtons();
        }
        /// Sorts on header click; the Tag names the property to sort by.
        void Sortable(string list)
        {
            ListView v = F<ListView>(list); string last = "Size"; bool desc = true;
            v.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(delegate(object s, RoutedEventArgs e)
            {
                GridViewColumnHeader h = e.OriginalSource as GridViewColumnHeader; string t = h == null ? null : h.Tag as string;
                if (t == null || v.ItemsSource == null) return;
                desc = t == last ? !desc : t == "Size" || t == "When"; last = t;
                ICollectionView view = CollectionViewSource.GetDefaultView(v.ItemsSource);
                using (view.DeferRefresh()) { view.SortDescriptions.Clear(); view.SortDescriptions.Add(new SortDescription(t, desc ? ListSortDirection.Descending : ListSortDirection.Ascending)); }
            }));
        }

        // ================= System and disks =================
        List<Section> sections;
        void InitSystem()
        {
            InitWin();
            Btn("DRefresh").Click += delegate { LoadDisks(); };
            Btn("SCopy").IsEnabled = false;
            Box("SSearch").TextChanged += delegate { if (sections != null) foreach (Section s in sections) s.Filter(Box("SSearch").Text.Trim()); };
            Btn("SCopy").Click += async delegate
            {
                try { Clipboard.SetDataObject(SysInfo.Report(sections), true); } catch (System.Runtime.InteropServices.COMException) { return; }
                Btn("SCopy").Content = L.T("copied"); await Task.Delay(1500); Btn("SCopy").Content = L.T("copy");
            };
        }
        async void LoadSystem()
        {
            sections = new List<Section>(); LoadWin();
            List<Tile> tiles = null; Task<List<Tile>> sum = Task.Run(() => SysInfo.Summary()); Task<List<Section>> quick = Task.Run(() => SysInfo.Quick());
            tiles = await sum; F<ItemsControl>("STiles").ItemsSource = tiles;
            sections = await quick; foreach (Section s in sections) s.Open = true; ShowSections();
            Txt("SMore").Text = L.T("sys_more"); Txt("SMore").Visibility = Visibility.Visible;
            List<Section> slow = await Task.Run(() => SysInfo.Slow());
            sections = sections.Concat(slow).ToList(); ShowSections();
            Txt("SMore").Visibility = Visibility.Collapsed; Btn("SCopy").IsEnabled = true;
        }
        void ShowSections()
        {
            foreach (Section s in sections) s.Filter(Box("SSearch").Text.Trim());
            F<ItemsControl>("SList").ItemsSource = sections;
        }
        async void LoadDisks()
        {
            Btn("DRefresh").IsEnabled = false; Txt("DInfo").Visibility = Visibility.Visible;
            List<DiskItem> d = await Task.Run(() => SysInfo.Disks()); List<Volume> v = await Task.Run(() => SysInfo.Volumes());
            F<ItemsControl>("DDisks").ItemsSource = d; F<ItemsControl>("DVols").ItemsSource = v;
            Txt("DInfo").Visibility = d.Count > 0 ? Visibility.Collapsed : Visibility.Visible; if (d.Count == 0) Txt("DInfo").Text = L.T("h_unknown");
            Btn("DRefresh").IsEnabled = true;
        }

        // ================= Macro =================
        string LastMacro { get { return Path.Combine(Settings.Dir, "last.khub"); } }
        int playRepeat; bool wasPlaying;

        void InitMacro()
        {
            Box("MRepeat").Text = Settings.Get("repeat", "1"); Box("MGap").Text = Settings.Get("gap", "0");
            F<CheckBox>("MInf").IsChecked = Settings.Int("inf", 0) == 1; F<CheckBox>("MMoves").IsChecked = Settings.Int("moves", 1) == 1;
            F<CheckBox>("MInf").Click += delegate { Box("MRepeat").IsEnabled = !Checked("MInf"); };
            Box("MRepeat").IsEnabled = !Checked("MInf");
            Slider sp = F<Slider>("MSpeed");
            sp.ValueChanged += delegate { macro.Speed = SpeedOf(sp.Value); Txt("MSpeedT").Text = macro.Speed.ToString("0.##") + "x"; };
            sp.Value = Settings.Int("speed", 0) / 10.0;
            Btn("MRec").Click += delegate { ToggleRecord(true); };
            Btn("MPlay").Click += delegate { TogglePlay(); };
            Btn("MDel").Click += delegate { macro.Remove(F<ListView>("MList").SelectedItems.Cast<MacroEvent>().ToList()); RefreshMacro(); AutoSave(); };
            Btn("MSave").Click += delegate
            {
                Microsoft.Win32.SaveFileDialog d = new Microsoft.Win32.SaveFileDialog { Filter = L.T("m_filter") + "|*.khub", DefaultExt = ".khub" };
                if (d.ShowDialog(Window) == true) macro.Save(d.FileName);
            };
            Btn("MOpen").Click += delegate
            {
                Microsoft.Win32.OpenFileDialog d = new Microsoft.Win32.OpenFileDialog { Filter = L.T("m_filter") + "|*.khub" };
                if (d.ShowDialog(Window) != true) return;
                try { macro.Load(d.FileName); RefreshMacro(); AutoSave(); } catch (Exception e) { Warn(e.Message); }
            };
            try { if (File.Exists(LastMacro)) macro.Load(LastMacro); } catch { }
            RefreshMacro();
        }
        /// Slider -10..10 -> 0.1x..10x (logarithmic, 1x in the middle)
        public static double SpeedOf(double v)
        {
            double s = Math.Pow(10, v / 10);
            return s >= 3 ? Math.Round(s * 2) / 2 : s >= 1 ? Math.Round(s * 10) / 10 : Math.Round(s * 20) / 20;
        }
        void AutoSave() { try { Directory.CreateDirectory(Settings.Dir); macro.Save(LastMacro); } catch { } }
        void RefreshMacro()
        {
            F<ListView>("MList").ItemsSource = macro.Snapshot();
            bool any = macro.Count > 0; Btn("MPlay").IsEnabled = any; Btn("MSave").IsEnabled = any; Btn("MDel").IsEnabled = any;
            MacroState();
        }
        void MacroState()
        {
            TextBlock t = Txt("MState"); bool rec = macro.Recording, play = macro.Playing;
            t.Text = rec ? Fmt("m_recording", (macro.Elapsed / 1000).ToString("0.0"), macro.Count.ToString("N0"))
                : play ? (playRepeat == 0 ? Fmt("m_playing", macro.Loop) : Fmt("m_playing_of", macro.Loop, playRepeat))
                : macro.Count == 0 ? Fmt("m_empty", HkName(1)) : L.T("m_idle") + " · " + Fmt("m_info", macro.Count.ToString("N0"), (macro.Duration / 1000).ToString("0.0"));
            t.Foreground = (Brush)Window.FindResource(rec ? "Danger" : play ? "AccentText" : "Muted");
            Btn("MRec").Content = L.T(rec ? "m_stoprec" : "m_rec") + "  (" + HkName(1) + ")";
            Btn("MPlay").Content = L.T(play ? "m_stop" : "m_play") + "  (" + HkName(2) + ")";
        }
        void ToggleRecord(bool viaButton)
        {
            if (macro.Recording) { macro.StopRecording(viaButton); RefreshMacro(); AutoSave(); return; }
            clicker.Stop();
            macro.RecordMoves = Checked("MMoves"); macro.IgnoreKeys = new HashSet<int>(hk.Skip(1));
            if (!macro.StartRecording()) Warn(L.T("hook_fail"));
            F<ListView>("MList").ItemsSource = null; Btn("MPlay").IsEnabled = false; MacroState();
        }
        void TogglePlay()
        {
            if (macro.Playing) { macro.StopPlaying(); MacroState(); return; }
            if (macro.Recording) { macro.StopRecording(false); RefreshMacro(); AutoSave(); return; }
            double rep = 0, gap;
            if (!Checked("MInf") && !Num("MRepeat", "m_repeat", 1, 1000000, out rep)) return;
            if (!Num("MGap", "m_gap", 0, 86400, out gap)) return;
            playRepeat = (int)rep; macro.Play(playRepeat, gap * 1000); MacroState();
        }

        // ================= Auto clicker =================
        int clickKey; bool picking;

        void InitClicker()
        {
            clickKey = Settings.Int("ckey", 0);
            ComboBox w = Cmb("KWhat");
            for (int i = 0; i < 5; i++) w.Items.Add(L.T("mb_" + i));
            w.Items.Add(L.T("a_key")); SetKeyItem();
            w.SelectionChanged += delegate
            {
                F<FrameworkElement>("KMouse").Visibility = w.SelectedIndex == 5 ? Visibility.Collapsed : Visibility.Visible;
                Btn("KPick").Visibility = w.SelectedIndex == 5 ? Visibility.Visible : Visibility.Collapsed;
                if (w.SelectedIndex == 5 && clickKey == 0) StartPick();
            };
            w.SelectedIndex = Math.Max(0, Math.Min(clickKey == 0 ? 4 : 5, Settings.Int("cbtn", 0)));
            Btn("KPick").Visibility = w.SelectedIndex == 5 ? Visibility.Visible : Visibility.Collapsed;
            Btn("KPick").Click += delegate { StartPick(); };
            Window.PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                if (!picking) return;
                e.Handled = true; picking = false;
                clickKey = KeyInterop.VirtualKeyFromKey(e.Key == Key.System ? e.SystemKey : e.Key);
                SetKeyItem(); w.SelectedIndex = 5; Btn("KPick").Content = L.T("a_pick");
            };
            Slider cs = F<Slider>("KCpsS"); TextBox ct = Box("KCps"); bool sync = false;
            cs.ValueChanged += delegate { if (!sync) ct.Text = Math.Round(cs.Value).ToString(); };
            ct.TextChanged += delegate { double v; if (Parse(ct.Text, out v)) { sync = true; cs.Value = v; sync = false; } };
            ct.Text = Settings.Get("cps", "10");
            Slider j = F<Slider>("KJit"); j.ValueChanged += delegate { Txt("KJitT").Text = L.Pct(j.Value.ToString("0")); }; j.Value = Settings.Int("jit", 0);
            Box("KLimit").Text = Settings.Get("limit", "0");
            if (Settings.Int("dbl", 0) == 1) Check("KDouble"); if (Settings.Int("hold", 0) == 1) Check("KHold"); if (Settings.Int("fix", 0) == 1) Check("KFixed");
            Box("KX").Text = Settings.Get("x", "0"); Box("KY").Text = Settings.Get("y", "0");
            Btn("KPos").Click += async delegate
            {
                Button b = Btn("KPos"); b.IsEnabled = false;
                for (int i = 3; i > 0; i--) { b.Content = i + "…"; await Task.Delay(1000); }
                Native.Pt p; Native.GetCursorPos(out p); Box("KX").Text = p.X.ToString(); Box("KY").Text = p.Y.ToString(); Check("KFixed");
                b.Content = L.T("a_pickpos"); b.IsEnabled = true;
            };
            Btn("KStart").Click += delegate { ToggleClicker(false); };
        }
        void StartPick() { picking = true; Btn("KPick").Content = L.T("a_press"); Btn("KPick").Focus(); }
        void SetKeyItem()
        {
            ComboBox w = Cmb("KWhat"); int sel = w.SelectedIndex;
            w.Items[5] = clickKey == 0 ? L.T("a_key") : L.T("a_key") + ": " + Native.KeyName(clickKey);
            if (sel == 5) w.SelectedIndex = 5;
        }
        void ToggleClicker(bool viaHotkey)
        {
            if (clicker.Running) { clicker.Stop(); ClickState(); return; }
            ClickerOptions o = new ClickerOptions(); double cps, lim, x = 0, y = 0;
            if (!Num("KCps", "a_cps", 0.01, 500, out cps) || !Num("KLimit", "a_limit", 0, 2000000000, out lim)) return;
            o.Keyboard = Cmb("KWhat").SelectedIndex == 5; o.Code = o.Keyboard ? clickKey : Cmb("KWhat").SelectedIndex;
            if (o.Keyboard && clickKey == 0) { StartPick(); return; }
            if (o.Keyboard && hk.Contains(clickKey)) { Warn(L.T("a_same")); return; }
            o.Fixed = !o.Keyboard && Checked("KFixed");
            if (o.Fixed && (!Num("KX", "X", -100000, 100000, out x) || !Num("KY", "Y", -100000, 100000, out y))) return;
            o.Cps = cps; o.Limit = (int)lim; o.X = (int)x; o.Y = (int)y; o.Jitter = F<Slider>("KJit").Value / 100; o.Double = !o.Keyboard && Checked("KDouble");
            if (viaHotkey && Checked("KHold")) o.HoldKey = hk[3];
            clicker.Start(o); ClickState();
        }
        void ClickState()
        {
            bool r = clicker.Running; TextBlock t = Txt("KState");
            t.Text = L.T(r ? "a_run" : "a_idle") + (r || clicker.Count > 0 ? " · " + Fmt("a_count", clicker.Count.ToString("N0"), clicker.Measured.ToString("0.0")) : "");
            t.Foreground = (Brush)Window.FindResource(r ? "AccentText" : "Muted");
            Btn("KStart").Content = L.T(r ? "m_stop" : "a_start") + "  (" + HkName(3) + ")";
        }

        // ================= Hotkeys =================
        readonly int[] hk = new int[4]; // 1 record, 2 play, 3 clicker
        // F12 is reserved for the debugger by Windows, so it is not offered
        static readonly int[] HkChoices = { 0x70, 0x71, 0x72, 0x73, 0x74, 0x75, 0x76, 0x77, 0x78, 0x79, 0x7A, 0x2D, 0x24, 0x23, 0x21, 0x22, 0x13 };
        string HkName(int i) { return Native.KeyName(hk[i]); }

        void InitHotkeys()
        {
            string[] boxes = { null, "HkRec", "HkPlay", "HkClick" }; int[] def = { 0, 0x78, 0x77, 0x75 };
            for (int i = 1; i <= 3; i++)
            {
                int id = i; ComboBox b = Cmb(boxes[i]); hk[i] = Settings.Int("hk" + i, def[i]);
                foreach (int v in HkChoices) b.Items.Add(Native.KeyName(v));
                b.SelectedIndex = Array.IndexOf(HkChoices, hk[i]);
                b.SelectionChanged += delegate
                {
                    int v = HkChoices[b.SelectedIndex]; if (v == hk[id]) return;
                    if (hk.Contains(v)) { Warn(L.T("hk_same")); b.SelectedIndex = Array.IndexOf(HkChoices, hk[id]); return; }
                    hk[id] = v; if (hwnd != IntPtr.Zero) Register(id); MacroState(); ClickState();
                };
            }
            MacroState(); ClickState();
        }
        void RegisterAll() { if (TestMode) return; for (int i = 1; i <= 3; i++) Register(i); }
        void Register(int id)
        {
            Native.UnregisterHotKey(hwnd, id);
            if (!Native.RegisterHotKey(hwnd, id, 0x4000, (uint)hk[id]))
            { string n = HkName(id); Window.Dispatcher.BeginInvoke((Action)(() => Warn(Fmt("hk_fail", n))), DispatcherPriority.ApplicationIdle); }
        }
        IntPtr WndProc(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == 0x0312)
            {
                handled = true; int id = w.ToInt32();
                if (id == 1) ToggleRecord(false); else if (id == 2) TogglePlay(); else if (id == 3) ToggleClicker(true); else if (id == 4) ToggleOverlay();
            }
            return IntPtr.Zero;
        }

        // ================= Shared =================
        int trimAt;
        void Tick()
        {
            tick++; if (trimAt > 0 && tick >= trimAt && !StressRunning) { trimAt = 0; Render.Trim(false); }
            if (macro.Recording || macro.Playing || wasPlaying) MacroState();
            wasPlaying = macro.Playing; SoundTick(); TestTick();
            if (pages[6].IsVisible && !Demo) ClickState();
            if (!Demo && (pages[10].IsVisible || pages[HomePage].IsVisible) && tick % 14 == 0 && Window.WindowState != WindowState.Minimized) RefreshProcs();
            if (pages[HomePage].IsVisible && !Demo) HomeTexts();
            if (pages[25].IsVisible && !Demo && tick % 10 == 0) PhoneState();
            if (!Demo && pages[3].IsVisible && tick % 7 == 0)
            {
                double c = SysInfo.Cpu(); string ram; double r = SysInfo.Ram(out ram);
                F<ProgressBar>("SCpu").Value = c; Txt("SCpuT").Text = L.Pct(c.ToString("0")); F<ProgressBar>("SRam").Value = r; Txt("SRamT").Text = ram;
                TimeSpan u = TimeSpan.FromMilliseconds(Native.GetTickCount64()); Txt("SUp").Text = Fmt("uptime_f", (int)u.TotalDays, u.Hours, u.Minutes);
            }
        }
        static bool Parse(string s, out double v) { return double.TryParse(s.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v); }
        bool Num(string box, string label, double min, double max, out double v)
        {
            if (Parse(Box(box).Text, out v) && v >= min && v <= max) return true;
            Warn(Fmt("bad_num", (label.Length > 1 ? L.T(label) : label) + "  (" + min + " – " + max.ToString("N0") + ")")); Box(box).Focus(); return false;
        }
        void Persist()
        {
            Settings.Set("repeat", Box("MRepeat").Text); Settings.Set("gap", Box("MGap").Text); Settings.Set("inf", Checked("MInf") ? 1 : 0); Settings.Set("moves", Checked("MMoves") ? 1 : 0);
            Settings.Set("speed", (int)Math.Round(F<Slider>("MSpeed").Value * 10));
            SaveOuts(); Settings.Set("boost", (int)F<Slider>("VGain").Value);
            Settings.Set("ckey", clickKey); Settings.Set("cbtn", Cmb("KWhat").SelectedIndex); Settings.Set("cps", Box("KCps").Text); Settings.Set("jit", (int)F<Slider>("KJit").Value);
            Settings.Set("limit", Box("KLimit").Text); Settings.Set("dbl", Checked("KDouble") ? 1 : 0); Settings.Set("hold", Checked("KHold") ? 1 : 0); Settings.Set("fix", Checked("KFixed") ? 1 : 0);
            Settings.Set("x", Box("KX").Text); Settings.Set("y", Box("KY").Text);
            for (int i = 1; i <= 3; i++) Settings.Set("hk" + i, hk[i]);
            Settings.Save();
        }
    }
}
