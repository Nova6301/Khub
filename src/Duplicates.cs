using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32.SafeHandles;

namespace Khub
{
    public class DupItem : FileItem
    {
        public int Set { get; set; }
        public bool First { get; set; } // oldest copy of its set
        internal string Sum = ""; // content, known once it was compared before deleting
        internal bool? Hand; // ticked or cleared by hand, stronger than the folder's choice
        public string SetText { get { return Fmt(); } }
        string Fmt() { return string.Format(L.T("du_set"), Set); }
        public DupItem(string p, long s, DateTime w, int set) : base(p, s, w, false) { Set = set; }
    }
    internal class DupResult { public List<DupItem> Gone = new List<DupItem>(); public int Links; }
    internal static class Duplicates
    {
        [StructLayout(LayoutKind.Sequential)] struct Info { public uint attr, c1, c2, a1, a2, w1, w2, vol, sizeHi, sizeLo, links, idHi, idLo; }
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetFileInformationByHandle(SafeFileHandle h, out Info i);

        /// Same size, then same first 64 KB, then same content. Links to the same data are not duplicates.
        public static List<List<DupItem>> Find(string root, long min, CancellationToken ct, Action<string> progress) { return Find(new string[] { root }, min, ct, progress); }
        public static List<List<DupItem>> Find(IEnumerable<string> roots, long min, CancellationToken ct, Action<string> progress)
        {
            string ad = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData"); Dictionary<long, List<DupItem>> bySize = new Dictionary<long, List<DupItem>>(); int n = 0;
            foreach (string root in roots) Util.Walk(root, d => !Skip(d, ad), (p, s, w, a) =>
            {
                if ((++n & 4095) == 0) progress(string.Format(L.T("large_prog"), n.ToString("N0"))); if (s < min || (a & 0x4) != 0 || (a & 0x401000) != 0) return;
                List<DupItem> l; if (!bySize.TryGetValue(s, out l)) bySize[s] = l = new List<DupItem>(); l.Add(new DupItem(p, s, w, 0));
            }, null, ct);
            List<List<DupItem>> same = bySize.Values.Where(x => x.Count > 1).ToList(), found = new List<List<DupItem>>(); long total = same.Sum(g => g.Sum(f => f.Size)), done = 0; int set = 0;
            foreach (List<DupItem> g in same.OrderByDescending(x => x[0].Size * (x.Count - 1)))
            {
                if (ct.IsCancellationRequested) return new List<List<DupItem>>(); HashSet<string> ids = new HashSet<string>(); List<DupItem> own = g.Where(f => ids.Add(Id(f.Path) ?? f.Path)).ToList();
                foreach (IGrouping<string, DupItem> a in own.GroupBy(f => Hash(f.Path, 65536, ct)).Where(x => x.Key != null && x.Count() > 1)) foreach (IGrouping<string, DupItem> b in a.GroupBy(f => Hash(f.Path, long.MaxValue, ct)).Where(x => x.Key != null && x.Count() > 1))
                { List<DupItem> s = b.OrderBy(f => f.When).ThenBy(f => f.Path.Length).ToList(); set++; foreach (DupItem f in s) f.Set = set; s[0].First = true; found.Add(s); }
                done += g.Sum(f => f.Size); progress(string.Format(L.T("du_prog"), L.Pct(total == 0 ? 100 : 100 * done / total), found.Count));
            }
            return ct.IsCancellationRequested ? new List<List<DupItem>>() : found;
        }
        /// Folders whose copies belong to Windows or to programs
        internal static bool Skip(string d) { return Skip(d, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData")); }
        static bool Skip(string d, string appData) { string n = Path.GetFileName(d).ToLowerInvariant(); return n == ".git" || n == "node_modules" || n == "$recycle.bin" || n == "steamapps" || n == "windowsapps" || n == "system volume information" || d.Equals(appData, StringComparison.OrdinalIgnoreCase) || Protect.InTree(d); }
        static string Id(string p) { try { using (FileStream f = Open(p)) { Info i; return GetFileInformationByHandle(f.SafeFileHandle, out i) ? i.vol + ":" + i.idHi + ":" + i.idLo : null; } } catch { return null; } }
        static FileStream Open(string p) { return new FileStream(Util.Long(p), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 20, FileOptions.SequentialScan); }
        public static string Hash(string p, long max, CancellationToken ct)
        {
            try
            {
                using (FileStream f = Open(p)) using (SHA256 h = SHA256.Create())
                { byte[] b = new byte[(int)Math.Min(max, 1 << 20)]; long left = max; int r; while (left > 0 && (r = f.Read(b, 0, (int)Math.Min(b.Length, left))) > 0) { if (ct.IsCancellationRequested) return null; h.TransformBlock(b, 0, r, null, 0); left -= r; } h.TransformFinalBlock(b, 0, 0); return BitConverter.ToString(h.Hash); }
            }
            catch { return null; }
        }
        /// Returns the ticked files whose set keeps at least one untouched copy with the same content.
        public static List<DupItem> Safe(List<DupItem> all) { return Safe(all, CancellationToken.None, delegate { }).Select(x => x.Key).ToList(); }
        /// Every file that may go, with the copy that stays
        static List<KeyValuePair<DupItem, string>> Safe(List<DupItem> all, CancellationToken ct, Action<string> progress)
        {
            List<KeyValuePair<DupItem, string>> r = new List<KeyValuePair<DupItem, string>>(); List<IGrouping<int, DupItem>> sets = all.GroupBy(x => x.Set).Where(g => g.Any(x => x.On)).ToList(); long total = sets.Sum(g => g.Sum(x => x.On ? x.Size : 0)), done = 0;
            foreach (IGrouping<int, DupItem> g in sets)
            {
                if (ct.IsCancellationRequested) break; progress(string.Format(L.T("du_check"), L.Pct(total == 0 ? 100 : 100 * done / total))); done += g.Sum(x => x.On ? x.Size : 0);
                DupItem keep = g.FirstOrDefault(x => !x.On && File.Exists(Util.Long(x.Path))); if (keep == null) continue; string h = Hash(keep.Path, long.MaxValue, ct); if (h == null) continue;
                r.AddRange(g.Where(x => x.On && Hash(x.Path, long.MaxValue, ct) == h).Select(x => { x.Sum = h; return new KeyValuePair<DupItem, string>(x, keep.Path); }));
            }
            return ct.IsCancellationRequested ? new List<KeyValuePair<DupItem, string>>() : r;
        }
        internal static Func<IEnumerable<string>, IntPtr, bool> Bin = Cleaner.Recycle;
        /// Compares once more, then moves the ticked files to the recycle bin. With shortcuts, the shortcut is made first: a file without one is not touched, and the shortcut of a file that stays is taken away again.
        public static DupResult Remove(List<DupItem> all, bool link, IntPtr owner, CancellationToken ct, Action<string> progress)
        {
            DupResult r = new DupResult(); List<KeyValuePair<DupItem, string>> ok = Safe(all, ct, progress); if (ok.Count == 0) return r;
            Dictionary<DupItem, string> links = new Dictionary<DupItem, string>(); progress(L.T("du_moving"));
            try
            {
                if (link) { foreach (KeyValuePair<DupItem, string> x in ok) { string l = Shortcut.Leave(x.Key.Path, x.Value); if (l != null) links[x.Key] = l; } ok = ok.Where(x => links.ContainsKey(x.Key)).ToList(); }
                for (int i = 0; i < ok.Count && !ct.IsCancellationRequested; i += 500) { List<string> part = ok.Skip(i).Take(500).Select(x => x.Key.Path).ToList(); if (!Bin(part, owner) && part.All(File.Exists)) break; }
            }
            finally
            {
                r.Gone = ok.Select(x => x.Key).Where(x => !File.Exists(Util.Long(x.Path))).ToList();
                foreach (KeyValuePair<DupItem, string> l in links) { if (!File.Exists(Util.Long(l.Key.Path))) { r.Links++; continue; } try { File.Delete(l.Value); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
                HashSet<DupItem> gone = new HashSet<DupItem>(r.Gone); Dictionary<string, string> stays = ok.Where(x => gone.Contains(x.Key)).ToDictionary(x => x.Key.Path, x => x.Value, StringComparer.OrdinalIgnoreCase);
                Links.Follow(stays); // shortcuts that opened a file which is now gone open the one that stays
                Links.Add(r.Gone.Where(links.ContainsKey).Select(x => new LinkRec { Link = links[x], Copy = x.Path, Target = stays[x.Path], Size = x.Size, Hash = x.Sum }));
            }
            return r;
        }
        /// The shell wants a thread of its own kind; the window stays usable meanwhile
        public static Task<T> OnShellThread<T>(Func<T> f)
        {
            TaskCompletionSource<T> t = new TaskCompletionSource<T>(); Thread th = new Thread(() => { try { t.SetResult(f()); } catch (Exception e) { t.SetException(e); } }) { IsBackground = true }; th.SetApartmentState(ApartmentState.STA); th.Start(); return t.Task;
        }
    }

    internal partial class MainWindow
    {
        List<DupItem> dups = new List<DupItem>(); List<DupFolder> dupDirs = new List<DupFolder>(); CancellationTokenSource dupCts; bool dupBulk;
        void InitDup()
        {
            ComboBox a = Cmb("LWhere"), w = Cmb("UWhere"); foreach (object o in a.Items) w.Items.Add(o); w.Items.Add(L.T("du_all")); w.SelectedIndex = 0; Btn("UDelete").IsEnabled = Btn("UPick").IsEnabled = Btn("UNone").IsEnabled = false; Fill("UFiles", 1); Fill("UDirs", 0);
            RoutedEventHandler tab = delegate { Show_("LBig", Checked("LTab1")); Show_("LDup", Checked("LTab2")); Show_("LLink", Checked("LTab3")); }; F<RadioButton>("LTab1").Checked += tab; F<RadioButton>("LTab2").Checked += tab; F<RadioButton>("LTab3").Checked += tab; InitLinks();
            RoutedEventHandler view = delegate { DupView(); }; F<RadioButton>("UByDir").Checked += view; F<RadioButton>("UByFile").Checked += view;
            CheckBox link = F<CheckBox>("ULink"); link.IsChecked = Opt("dup_link", false); link.Click += delegate { Settings.Set("dup_link", link.IsChecked == true ? 1 : 0); };
            Btn("UBrowse").Click += delegate { using (System.Windows.Forms.FolderBrowserDialog f = new System.Windows.Forms.FolderBrowserDialog()) if (f.ShowDialog() == System.Windows.Forms.DialogResult.OK) { if (!w.Items.Contains(f.SelectedPath)) w.Items.Add(f.SelectedPath); w.SelectedItem = f.SelectedPath; } };
            Btn("UScan").Click += delegate { if (dupCts != null) dupCts.Cancel(); else ScanDup(); }; Btn("UDelete").Click += delegate { DeleteDup(); };
            Btn("UPick").Click += delegate { DupBulk(() => { foreach (DupFolder d in dupDirs) d.Reset(); foreach (DupItem d in dups) { d.Hand = null; d.On = !d.First; } }); };
            Btn("UNone").Click += delegate { DupBulk(() => { foreach (DupFolder d in dupDirs) d.Reset(); foreach (DupItem d in dups) { d.Hand = null; d.On = false; } }); };
            F<ListView>("UFiles").MouseDoubleClick += delegate { DupItem d = F<ListView>("UFiles").SelectedItem as DupItem; if (d != null) Reveal(d.Path); };
            F<ListView>("UDirs").MouseDoubleClick += delegate(object s, System.Windows.Input.MouseButtonEventArgs e) { DependencyObject x = e.OriginalSource as DependencyObject; while (x is System.Windows.Media.Visual && !(x is ListViewItem)) { if (x is CheckBox) return; x = System.Windows.Media.VisualTreeHelper.GetParent(x); } DupFolder d = F<ListView>("UDirs").SelectedItem as DupFolder; if (d != null && Directory.Exists(d.Path)) System.Diagnostics.Process.Start("explorer.exe", "\"" + d.Path + "\""); };
        }
        void DupView() { bool any = dups.Count > 0, dir = Checked("UByDir"); Show_("UTools", any); Show_("UDirs", dir); Show_("UFiles", !dir); }
        /// Many ticks at once, one refresh at the end
        void DupBulk(Action a) { dupBulk = true; try { a(); } finally { dupBulk = false; } DupState(); }
        internal void ShowDups(List<DupItem> found)
        {
            dups = found; dupDirs = DupFolders.Tree(dups); foreach (DupItem d in dups) { DupItem k = d; d.Changed = () => { if (dupBulk) return; k.Hand = k.On; DupState(); }; }
            foreach (DupFolder d in dupDirs) d.Chosen = c => DupBulk(() => { foreach (DupItem f in dups) if (DupFolders.Under(f.Path, c.Path)) f.Hand = null; DupFolders.Apply(dups, dupDirs); foreach (DupFolder x in dupDirs) if (x != c) x.Refresh(); });
            F<ListView>("UFiles").ItemsSource = dups; F<ListView>("UDirs").ItemsSource = dupDirs; DupView(); DupState();
        }
        async void ScanDup()
        {
            double mb; if (!Num("UMin", "large_min", 0.01, 10000000, out mb)) return; string at = (string)Cmb("UWhere").SelectedItem; List<string> roots = at == L.T("du_all") ? DriveInfo.GetDrives().Where(x => x.DriveType == DriveType.Fixed && x.IsReady).Select(x => x.RootDirectory.FullName).ToList() : new List<string> { at };
            DupBusy(true); ShowDups(new List<DupItem>()); CancellationToken ct = dupCts.Token; List<DupItem> r = new List<DupItem>();
            try { r = await Task.Run(() => Duplicates.Find(roots, (long)(mb * 1048576), ct, DupSay).Take(20000).SelectMany(x => x).ToList()); }
            finally { DupBusy(false); }
            ShowDups(r);
        }
        void DupSay(string s) { Window.Dispatcher.BeginInvoke((Action)(() => { if (dupCts != null) Txt("UInfo").Text = s; })); }
        void DupBusy(bool on) { dupCts = on ? new CancellationTokenSource() : null; Btn("UScan").Content = L.T(on ? "m_stop" : "scan"); F<ListView>("UFiles").IsEnabled = F<ListView>("UDirs").IsEnabled = !on; if (on) Btn("UDelete").IsEnabled = Btn("UPick").IsEnabled = Btn("UNone").IsEnabled = false; }
        void DupState()
        {
            if (dupBulk) return; List<DupItem> s = dups.Where(x => x.On).ToList(); bool whole = dups.GroupBy(x => x.Set).Any(g => g.All(x => x.On)); Btn("UPick").IsEnabled = dups.Count > 0; Btn("UNone").IsEnabled = s.Count > 0 || dupDirs.Any(d => d.Rule != DupRule.None); Btn("UDelete").IsEnabled = s.Count > 0 && !whole;
            Txt("UInfo").Text = whole ? L.T("du_whole") : s.Count > 0 ? Fmt("large_sel", s.Count.ToString("N0"), Util.Size(s.Sum(x => x.Size))) : dups.Count == 0 ? L.T("du_none") : Fmt("du_found", dups.Select(x => x.Set).Distinct().Count().ToString("N0"), Util.Size(dups.Where(x => !x.First).Sum(x => x.Size))) + ". " + L.T("du_tip");
        }
        async void DeleteDup()
        {
            List<DupItem> s = dups.Where(x => x.On).ToList(); bool link = F<CheckBox>("ULink").IsChecked == true; int code = s.Count(DupFolders.Program);
            if (!Ask(Fmt("du_ask", s.Count.ToString("N0"), Util.Size(s.Sum(x => x.Size))) + (link ? "\n\n" + L.T("du_ask_link") : "") + (code > 0 ? "\n\n" + Fmt("du_ask_code", code.ToString("N0")) : ""))) return;
            DupBusy(true); CancellationToken ct = dupCts.Token; DupResult r = null; IntPtr h = hwnd;
            try { r = await Duplicates.OnShellThread(() => Duplicates.Remove(dups, link, h, ct, DupSay)); }
            catch (Exception e) { CrashLog.Write(e, "duplicates"); }
            finally { DupBusy(false); }
            if (r != null && r.Gone.Count > 0) History.Add("delete", Names(r.Gone.Select(x => x.Path)) + " · " + Util.Size(r.Gone.Sum(x => x.Size)), "");
            ShowDups(dups.Where(x => File.Exists(Util.Long(x.Path))).GroupBy(x => x.Set).Where(g => g.Count() > 1).SelectMany(g => g).ToList());
            if (r == null || r.Gone.Count == 0) { if (!ct.IsCancellationRequested) Warn(L.T("du_skip")); return; }
            Warn(Fmt("du_done", r.Gone.Count.ToString("N0"), Util.Size(r.Gone.Sum(x => x.Size))) + (link ? "\n" + Fmt("du_done_link", r.Links.ToString("N0")) : "") + "\n\n" + L.T("du_bin") + (r.Gone.Count < s.Count ? "\n\n" + Fmt("du_left", (s.Count - r.Gone.Count).ToString("N0")) : ""));
        }
    }
}
