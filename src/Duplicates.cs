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
        public string SetText { get { return Fmt(); } }
        string Fmt() { return string.Format(L.T("du_set"), Set); }
        public DupItem(string p, long s, DateTime w, int set) : base(p, s, w, false) { Set = set; }
    }
    internal static class Duplicates
    {
        [StructLayout(LayoutKind.Sequential)] struct Info { public uint attr, c1, c2, a1, a2, w1, w2, vol, sizeHi, sizeLo, links, idHi, idLo; }
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetFileInformationByHandle(SafeFileHandle h, out Info i);

        /// Same size, then same first 64 KB, then same content. Links to the same data are not duplicates.
        public static List<List<DupItem>> Find(string root, long min, CancellationToken ct, Action<string> progress)
        {
            string ad = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData"); Dictionary<long, List<DupItem>> bySize = new Dictionary<long, List<DupItem>>(); int n = 0;
            Util.Walk(root, d => !Skip(d, ad), (p, s, w, a) =>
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
        static bool Skip(string d, string appData) { string n = Path.GetFileName(d).ToLowerInvariant(); return n == ".git" || n == "node_modules" || n == "$recycle.bin" || d.Equals(appData, StringComparison.OrdinalIgnoreCase) || Protect.InTree(d); }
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
        public static List<DupItem> Safe(List<DupItem> all)
        {
            List<DupItem> r = new List<DupItem>();
            foreach (IGrouping<int, DupItem> g in all.GroupBy(x => x.Set))
            {
                DupItem keep = g.FirstOrDefault(x => !x.On && File.Exists(x.Path)); if (keep == null) continue; string h = Hash(keep.Path, long.MaxValue, CancellationToken.None); if (h == null) continue;
                r.AddRange(g.Where(x => x.On && Hash(x.Path, long.MaxValue, CancellationToken.None) == h));
            }
            return r;
        }
    }

    internal partial class MainWindow
    {
        List<DupItem> dups; CancellationTokenSource dupCts;
        void InitDup()
        {
            ComboBox a = Cmb("LWhere"), w = Cmb("UWhere"); foreach (object o in a.Items) w.Items.Add(o); w.SelectedIndex = 0; Btn("UDelete").IsEnabled = Btn("UPick").IsEnabled = false; Fill("UFiles", 1);
            RoutedEventHandler tab = delegate { Show_("LBig", Checked("LTab1")); Show_("LDup", Checked("LTab2")); }; F<RadioButton>("LTab1").Checked += tab; F<RadioButton>("LTab2").Checked += tab;
            Btn("UBrowse").Click += delegate { using (System.Windows.Forms.FolderBrowserDialog f = new System.Windows.Forms.FolderBrowserDialog()) if (f.ShowDialog() == System.Windows.Forms.DialogResult.OK) { if (!w.Items.Contains(f.SelectedPath)) w.Items.Add(f.SelectedPath); w.SelectedItem = f.SelectedPath; } };
            Btn("UScan").Click += delegate { if (dupCts != null) dupCts.Cancel(); else ScanDup(); }; Btn("UPick").Click += delegate { foreach (DupItem d in dups) d.On = !d.First; DupState(); }; Btn("UDelete").Click += delegate { DeleteDup(); };
            F<ListView>("UFiles").MouseDoubleClick += delegate { DupItem d = F<ListView>("UFiles").SelectedItem as DupItem; if (d != null) Reveal(d.Path); };
        }
        async void ScanDup()
        {
            double mb; if (!Num("UMin", "large_min", 0.01, 10000000, out mb)) return; string root = (string)Cmb("UWhere").SelectedItem; dupCts = new CancellationTokenSource(); CancellationToken ct = dupCts.Token; Btn("UScan").Content = L.T("m_stop"); Btn("UDelete").IsEnabled = Btn("UPick").IsEnabled = false; F<ListView>("UFiles").ItemsSource = null;
            try { List<List<DupItem>> r = await Task.Run(() => Duplicates.Find(root, (long)(mb * 1048576), ct, s => Window.Dispatcher.BeginInvoke((Action)(() => { if (dupCts != null) Txt("UInfo").Text = s; })))); dups = r.Take(1000).SelectMany(x => x).ToList(); }
            finally { dupCts = null; Btn("UScan").Content = L.T("scan"); }
            foreach (DupItem d in dups) d.Changed = DupState; F<ListView>("UFiles").ItemsSource = dups; Btn("UPick").IsEnabled = dups.Count > 0; DupState();
        }
        void DupState()
        {
            List<DupItem> s = dups.Where(x => x.On).ToList(); bool whole = dups.GroupBy(x => x.Set).Any(g => g.All(x => x.On)); Btn("UDelete").IsEnabled = s.Count > 0 && !whole;
            Txt("UInfo").Text = whole ? L.T("du_whole") : s.Count > 0 ? Fmt("large_sel", s.Count, Util.Size(s.Sum(x => x.Size))) : dups.Count == 0 ? L.T("du_none") : Fmt("du_found", dups.Select(x => x.Set).Distinct().Count(), Util.Size(dups.Where(x => !x.First).Sum(x => x.Size)));
        }
        async void DeleteDup()
        {
            List<DupItem> s = dups.Where(x => x.On).ToList(); if (!Ask(Fmt("recycle_ask", s.Count, Util.Size(s.Sum(x => x.Size))))) return; Btn("UDelete").IsEnabled = false; Txt("UInfo").Text = L.T("du_check");
            List<DupItem> ok = await Task.Run(() => Duplicates.Safe(dups)); if (ok.Count > 0) Cleaner.Recycle(ok.Select(x => x.Path), hwnd); List<DupItem> gone = ok.Where(x => !File.Exists(x.Path)).ToList(); if (gone.Count > 0) History.Add("delete", Names(gone.Select(x => x.Path)) + " · " + Util.Size(gone.Sum(x => x.Size)), "");
            dups = dups.Where(x => File.Exists(x.Path)).GroupBy(x => x.Set).Where(g => g.Count() > 1).SelectMany(g => g).ToList(); F<ListView>("UFiles").ItemsSource = dups; DupState(); if (gone.Count < s.Count) Warn(L.T("du_skip"));
        }
    }
}
