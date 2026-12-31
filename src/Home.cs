using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Khub
{
    public class NavItem : Notify
    {
        public string Key { get; set; } public string Value { get; set; } public string Group { get; set; } internal int Page;
        /// Pages that got something new, and in which version; the label goes once the page has been opened
        internal static readonly Dictionary<int, string> Fresh = new Dictionary<int, string> { { 10, "7.4" }, { 13, "7.3" }, { 24, "5.0" }, { 25, "5.0" }, { 26, "5.0" }, { 14, "5.1" }, { 9, "5.3" }, { 27, "5.4" }, { 15, "6.3" }, { 28, "6.5" }, { 1, "6.7" }, { 3, "6.8" }, { 29, "7.2" } };
        public bool IsNew { get { string v; return Fresh.TryGetValue(Page, out v) && Settings.Get("new_" + Page, "") != v; } }
        public string NewVis { get { return IsNew ? "Visible" : "Collapsed"; } }
        internal void Seen() { string v; if (!Fresh.TryGetValue(Page, out v) || !IsNew) return; Settings.Set("new_" + Page, v); if (!MainWindow.TestMode) Settings.Save(); Raise("NewVis"); }
    }

    /// Something worth doing on this PC, with a button to the page that does it
    public class TodoItem
    {
        public string Glyph { get; set; } public string Title { get; set; } public string Sub { get; set; } public string Button { get; set; } internal int Page; internal bool First;
        public string FirstVis { get { return Button != null && First ? "Visible" : "Collapsed"; } }
        public string OtherVis { get { return Button != null && !First ? "Visible" : "Collapsed"; } }
    }

    /// Dark in-app dialog that replaces the system message box.
    internal static class Dialog
    {
        /// Windows moves a small window onto the nearest screen when its owner is off screen; tests must not appear in front of anybody
        internal static void Hide(Window w) { if (!MainWindow.TestMode) return; w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = -9000; w.Top = 100; }
        public static bool Show(Window owner, string text, bool ask)
        {
            Window w = new Window { WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ResizeMode = ResizeMode.NoResize, SizeToContent = SizeToContent.WidthAndHeight, ShowInTaskbar = false,
                Owner = owner, WindowStartupLocation = WindowStartupLocation.CenterOwner, Resources = owner.Resources, FontFamily = owner.FontFamily, FontSize = owner.FontSize, Foreground = owner.Foreground, UseLayoutRounding = true, Title = "Khub", ShowActivated = !MainWindow.TestMode };
            TextBlock t = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, LineHeight = 20 };
            Button ok = new Button { Content = L.T(ask ? "dlg_go" : "dlg_ok"), MinWidth = 110, Style = (Style)owner.FindResource("Primary"), IsDefault = !ask }, no = new Button { Content = L.T("dlg_no"), MinWidth = 110, Margin = new Thickness(0, 0, 10, 0), IsCancel = true };
            ok.Click += delegate { w.DialogResult = true; };
            StackPanel buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 22, 0, 0) }; if (ask) buttons.Children.Add(no); else ok.IsCancel = true; buttons.Children.Add(ok);
            StackPanel body = new StackPanel(); body.Children.Add(new ScrollViewer { Content = t, MaxHeight = 400, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }); body.Children.Add(buttons);
            w.Content = new Border { Width = 480, Padding = new Thickness(26), CornerRadius = new CornerRadius(14), Background = (Brush)owner.FindResource("Panel"), BorderBrush = (Brush)owner.FindResource("Line"), BorderThickness = new Thickness(1), Child = body };
            w.Loaded += delegate { (ask ? no : ok).Focus(); }; Hide(w); // the safe answer has focus
            double old = ((UIElement)owner.Content).Opacity; ((UIElement)owner.Content).Opacity = 0.45;
            try { return w.ShowDialog() == true; } finally { ((UIElement)owner.Content).Opacity = old; }
        }
    }

    internal partial class MainWindow
    {
        public static bool Demo; // sample data for screenshots, nothing is read from the PC
        static readonly int[] Order = { 11, 21, 3, 4, 9, 23, 12, 13, 18, 20, 14, 15, 17, 27, 8, 5, 6, 0, 29, 10, 7, 1, 2, 24, 26, 22, 25, 28 };
        const int HomePage = 11;

        public void Go(int page) { if (page == SettingsPage) { F<ListBox>("Nav").SelectedIndex = -1; ShowPage(page); return; } F<ListBox>("Nav").SelectedIndex = Math.Max(0, Array.IndexOf(Order, page)); }

        void InitNav()
        {
            // In the order of Order: overview, system, tests, tools, clean and speed, and the extras that are nice to have
            string[] icons = { "\uE80F", "\uE95E", "\uE7F8", "\uEDA2", "\uE90F", "\uE81C", "\uE9D9", "\uE945", "\uEC4A", "\uE774", "\uE7F4", "\uE765", "\uE7FC", "\uE9CA", "\uE995", "\uE7C8", "\uE962", "\uE74D", "\uE80A", "\uE945", "\uEB05", "\uE7C3", "\uE71D", "\uE7B8", "\uE779", "\uE9F9", "\uE8EA", "\uE950" };
            string[] keys = { "n_home", "n_doc", "n_sys", "n_disk", "n_drv", "n_hist", "n_sens", "n_stress", "n_bench", "n_net", "n_disp", "n_input", "n_over", "n_fan", "n_sound", "n_macro", "n_click", "n_clean", "n_desk", "n_speed", "n_map", "n_large", "n_apps", "n_case", "n_card", "n_game", "n_phone", "n_mats" };
            string[] groups = { "", "g_sys", "g_sys", "g_sys", "g_sys", "g_sys", "g_tests", "g_tests", "g_tests", "g_tests", "g_tests", "g_tests", "g_tools", "g_tools", "g_tools", "g_tools", "g_tools", "g_clean", "g_clean", "g_clean", "g_clean", "g_clean", "g_clean", "g_extra", "g_extra", "g_extra", "g_extra", "g_extra" };
            foreach (string g in groups.Where(x => x != "").Distinct()) NavFold.Keys[L.T(g)] = g;
            ListCollectionView v = new ListCollectionView(keys.Select((k, i) => new NavItem { Key = icons[i], Value = L.T(k), Group = groups[i] == "" ? "" : L.T(groups[i]), Page = Order[i] }).ToList());
            v.GroupDescriptions.Add(new PropertyGroupDescription("Group")); ListBox nav = F<ListBox>("Nav"); nav.ItemsSource = v; nav.SelectedIndex = -1;
            nav.SelectionChanged += delegate { NavFold.Mark(nav.SelectedItem == null ? "" : ((NavItem)nav.SelectedItem).Group); if (nav.SelectedIndex >= 0) { ShowPage(Order[nav.SelectedIndex]); ((NavItem)nav.SelectedItem).Seen(); } };
            F<ItemsControl>("HTodo").AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, new RoutedEventHandler((s, e) => { Button b = e.OriginalSource as Button; TodoItem t = b == null ? null : b.Tag as TodoItem; if (t != null) Go(t.Page); }));
            ListBox d = F<ListBox>("HDrives");
            d.SelectionChanged += delegate
            {
                DriveCard c = d.SelectedItem as DriveCard; if (c == null) return; d.SelectedIndex = -1; Go(7);
                ListBox x = F<ListBox>("XDrives"); if (x.ItemsSource != null) x.SelectedItem = x.Items.Cast<DriveCard>().FirstOrDefault(k => k.Letter == c.Letter);
            };
        }
        void Fade(FrameworkElement page)
        {
            if (!SystemParameters.ClientAreaAnimation || TestMode) return;
            CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut }; TimeSpan time = TimeSpan.FromMilliseconds(200); TranslateTransform move = new TranslateTransform(); page.RenderTransform = move;
            page.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.2, 1, time) { EasingFunction = ease }); move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, time) { EasingFunction = ease });
        }
        async void LoadHome()
        {
            F<ListBox>("HDrives").ItemsSource = DriveCard.All(false); RefreshProcs(); if (!cleanLoaded) ScanClean();
            if (homeCpu == null) { string n = null, g = null; await Task.Run(() => { SysInfo.BaseMhz(out n); g = SysInfo.MainGpu(); }); homeCpu = n ?? ""; homeGpu = g ?? ""; }
            if (F<ItemsControl>("HDisks").ItemsSource == null) F<ItemsControl>("HDisks").ItemsSource = await Task.Run(() => SysInfo.Disks());
        }
        string homeCpu, homeGpu; double gpuHeat;
        void Meters(double cpu, double ram, string ramText, double gpu)
        {
            F<ProgressBar>("QCpu").Value = cpu; F<ProgressBar>("QRam").Value = ram; F<ProgressBar>("QGpu").Value = gpu; double[] v = { cpu, ram, gpu }; string[] id = { "HCpu", "HRam", "HGpu" };
            for (int i = 0; i < 3; i++) { F<Spark>(id[i] + "S0").Push(v[i] / 100); Txt(id[i] + "T").Text = L.Pct(v[i].ToString("0")); }
            Txt("QCpuT").Text = L.Pct(cpu.ToString("0")); Txt("QGpuT").Text = L.Pct(gpu.ToString("0")); Txt("QRamT").Text = Txt("HRamS").Text = ramText; Txt("HCpuS").Text = homeCpu ?? ""; Txt("HGpuS").Text = (gpuHeat > 0 ? gpuHeat.ToString("0") + " °C · " : "") + (homeGpu ?? "");
        }
        string todoShown;
        /// Most important first. -1 means that this was never checked.
        internal static List<TodoItem> Todo(int drivers, int problems, IEnumerable<DriveCard> drives, long junk, int close)
        {
            List<TodoItem> l = new List<TodoItem>(); Action<string, string, string, string, int> add = (g, t, s, b, p) => l.Add(new TodoItem { Glyph = g, Title = t, Sub = s, Button = b, Page = p, First = l.Count == 0 });
            if (problems > 0) add("\uE7BA", Fmt("hd_problem", problems), L.T("hd_problem_s"), L.T("hd_show"), 21);
            if (drivers > 0) add("\uE90F", Fmt("hd_drv", drivers), L.T("hd_drv_s"), L.T("hd_update"), 9);
            foreach (DriveCard d in drives.Where(x => x.Letter != null && x.Percent >= 90)) add("\uEDA2", Fmt("hd_full", d.Letter), d.Sub, L.T("hd_space"), 7);
            if (junk >= 100L << 20) add("\uE74D", Fmt("hd_junk", Util.Size(junk)), L.T("hd_junk_s"), L.T("n_clean"), 0);
            if (close > 0) add("\uE945", Fmt("sp_info", close), L.T("hd_close_s"), L.T("hd_show"), 10);
            if (problems < 0) add("\uE95E", L.T("hd_scan"), L.T("hd_scan_s"), L.T("hd_scan_b"), 21);
            if (drivers < 0) add("\uE90F", L.T("hd_drvscan"), L.T("hd_drvscan_s"), L.T("hd_scan_b"), 9);
            if (l.Count == 0) add("\uE73E", L.T("hd_none"), L.T("hd_none_s"), null, 11); return l;
        }
        internal void ShowTodo(List<TodoItem> l) { string now = string.Join("|", l.Select(x => x.Title + x.Sub)); if (now == todoShown) return; todoShown = now; F<ItemsControl>("HTodo").ItemsSource = l; }
        void HomeTexts()
        {
            if (cats == null || cleanBusy || procs.Count == 0) { if (todoShown == null) ShowTodo(new List<TodoItem> { new TodoItem { Glyph = "\uE895", Title = L.T("hd_look"), Sub = "" } }); return; }
            ShowTodo(Todo(Settings.Int("drv_old", -1), Settings.Int("doc_bad", -1), (F<ListBox>("HDrives").ItemsSource as List<DriveCard>) ?? new List<DriveCard>(), cats.Sum(c => c.Selected), procs.Count(p => p.Suggested)));
        }
    }
}
