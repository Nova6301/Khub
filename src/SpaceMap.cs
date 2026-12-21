using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Khub
{
    /// Drive cards (Overview, Apps and Space usage pages)
    public class DriveCard : Notify
    {
        public string Letter { get; set; }   // "C:" or null (all)
        public string Title { get; set; }
        public string Sub { get; set; }
        public double Percent { get; set; }
        public string BarVis { get { return Letter == null ? "Collapsed" : "Visible"; } }
        public string Color { get { return Percent >= 90 ? "#E5675F" : Percent >= 75 ? "#E0A84A" : Theme.Accent; } }
        string extra; public string Extra { get { return extra; } set { extra = value; Raise("Extra"); Raise("ExtraVis"); } }
        public string ExtraVis { get { return string.IsNullOrEmpty(extra) ? "Collapsed" : "Visible"; } }
        public long Used;

        public static List<DriveCard> All(bool withAll)
        {
            List<DriveCard> r = new List<DriveCard>();
            if (withAll) r.Add(new DriveCard { Title = L.T("all_drives"), Sub = L.T("all_drives_sub") });
            foreach (DriveInfo d in DriveInfo.GetDrives())
                try
                {
                    if (d.DriveType != DriveType.Fixed && d.DriveType != DriveType.Removable || !d.IsReady) continue;
                    string l = d.Name.TrimEnd('\\'); long used = d.TotalSize - d.TotalFreeSpace;
                    r.Add(new DriveCard { Letter = l, Used = used, Percent = 100.0 * used / d.TotalSize, Title = string.Format(L.T("drive_t"), l) + (d.VolumeLabel == "" ? "" : "  " + d.VolumeLabel),
                        Sub = string.Format(L.T("drive_free"), Util.Size(d.TotalFreeSpace), Util.Size(d.TotalSize)) });
                }
                catch { }
            return r;
        }
    }

    /// One item in the folder tree
    public class Node
    {
        public string Name { get; set; }
        public long Size { get; set; }
        public long Files;
        public bool IsDir, Virtual;
        public Node Parent;
        public List<Node> Kids;
        public string Path { get { return Parent == null ? Name : Parent.Path + "\\" + Name; } }
        public bool CanOpen { get { return Kids != null && Kids.Count > 0; } }
        public string SizeText { get { return Util.Size(Size); } }
        public double Percent { get { return Parent == null || Parent.Size == 0 ? 0 : 100.0 * Size / Parent.Size; } }
        public string PercentText { get { return L.Pct(Percent.ToString(Percent < 10 ? "0.0" : "0")); } }
        public ImageSource Icon { get { return Virtual ? null : Icons.ForFile(Path, IsDir); } }
        public string Letter { get { return Virtual ? "…" : ""; } }
        public string What { get { return Virtual ? L.T("w_" + Name) : Known(Path, IsDir, Files); } }
        public string Title { get { return Virtual ? string.Format(L.T("v_" + Name), Files.ToString("N0")) : Name; } }

        static string Known(string path, bool dir, long files)
        {
            string p = path.ToLowerInvariant(), rest = p.Length > 3 ? p.Substring(3) : "";
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows).ToLowerInvariant(), user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile).ToLowerInvariant();
            string k = null;
            if (p == win) k = "windows"; else if (p == win + "\\winsxs") k = "winsxs"; else if (p.StartsWith(win + "\\")) k = "insidewin";
            else if (rest == "program files" || rest == "program files (x86)") k = "programs"; else if (rest == "programdata") k = "programdata";
            else if (rest == "users") k = "users"; else if (p == user) k = "me"; else if (rest == "$recycle.bin") k = "recycle"; else if (rest == "windows.old") k = "winold";
            else if (rest == "pagefile.sys" || rest == "swapfile.sys") k = "pagefile"; else if (rest == "hiberfil.sys") k = "hiber";
            else if (p == user + "\\appdata") k = "appdata"; else if (p == user + "\\appdata\\local\\temp") k = "temp"; else if (p == user + "\\downloads") k = "downloads";
            else if (p.EndsWith("\\steamapps") || p.EndsWith("\\steamlibrary") || p.EndsWith("\\epic games") || p.EndsWith("\\xboxgames") || p.EndsWith("\\riot games")) k = "games";
            else if (p.EndsWith("\\node_modules") || p.EndsWith("\\.cargo") || p.EndsWith("\\.rustup") || p.EndsWith("\\.gradle") || p.EndsWith("\\.nuget")) k = "dev";
            return k != null ? L.T("w_" + k) : dir ? string.Format(L.T("w_files"), files.ToString("N0")) : "";
        }
    }

    internal static class SpaceMap
    {
        const long Small = 10L << 20; // smaller files are grouped into one row

        public static Node Scan(string drive, long used, CancellationToken ct, Action<long, long> progress)
        {
            names = new System.Collections.Concurrent.ConcurrentDictionary<string, string>(); long files = 0, bytes = 0;
            Node root = Dir(drive, null, 0, ct, delegate(long n, long b)
            {
                long f = Interlocked.Add(ref files, n), t = Interlocked.Add(ref bytes, b);
                if (f / 20000 != (f - n) / 20000) progress(f, t);
            });
            // Folders that need administrator rights cannot be read; show the gap instead of hiding it
            long gap = used - root.Size;
            if (used > 0 && gap > used / 100) { root.Kids.Add(new Node { Name = "unread", Virtual = true, Size = gap, Parent = root }); root.Size += gap; root.Kids.Sort(BySize); }
            names = null; return root;
        }
        // The same folder names appear thousands of times; keep each text once
        static System.Collections.Concurrent.ConcurrentDictionary<string, string> names;
        static string Once(string s) { System.Collections.Concurrent.ConcurrentDictionary<string, string> d = names; return d == null ? s : d.GetOrAdd(s, s); }
        static int BySize(Node a, Node b) { return b.Size.CompareTo(a.Size); }

        static Node Dir(string path, Node parent, int depth, CancellationToken ct, Action<long, long> count)
        {
            Node n = new Node { Name = parent == null ? path : Once(path.Substring(path.LastIndexOf('\\') + 1)), IsDir = true, Parent = parent };
            List<Node> kids = new List<Node>(); List<string> subs = new List<string>(); long smallSize = 0, smallCount = 0, here = 0;
            Util.Walk(path, delegate(string d) { subs.Add(d); return false; }, delegate(string f, long s, DateTime w, uint a)
            {
                if ((a & 0x401000) != 0) return; // cloud-only files take no disk space
                n.Files++; here += s;
                if (s >= Small) kids.Add(new Node { Name = f.Substring(f.LastIndexOf('\\') + 1), Size = s, Files = 1, Parent = n }); else { smallSize += s; smallCount++; }
            }, null, ct);
            count(n.Files, here); n.Size = here;
            Node[] ds = new Node[subs.Count];
            // Parallel near the top so large folders do not wait for each other
            if (depth < 3 && subs.Count > 1)
                Parallel.For(0, subs.Count, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i => { if (!ct.IsCancellationRequested) ds[i] = Dir(subs[i], n, depth + 1, ct, count); });
            else for (int i = 0; i < ds.Length && !ct.IsCancellationRequested; i++) ds[i] = Dir(subs[i], n, depth + 1, ct, count);
            foreach (Node d in ds) if (d != null) { n.Size += d.Size; n.Files += d.Files; if (d.Size > 0) kids.Add(d); }
            if (smallCount > 0) kids.Add(new Node { Name = "small", Virtual = true, Size = smallSize, Files = smallCount, Parent = n });
            kids.Sort(BySize);
            if (n.Size >= 1 << 20 || parent == null) { kids.TrimExcess(); n.Kids = kids; } // contents of folders under 1 MB are not kept
            return n;
        }
    }

    internal partial class MainWindow
    {
        CancellationTokenSource mapCts; Node mapNode;

        void InitMap()
        {
            ListBox d = F<ListBox>("XDrives"); ListView v = F<ListView>("XList");
            d.SelectionChanged += delegate { DriveCard c = d.SelectedItem as DriveCard; if (c != null) ScanMap(c); };
            v.MouseDoubleClick += delegate { EnterMap(); };
            v.KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Enter) EnterMap(); else if (e.Key == Key.Back) MapUp(); else if (e.Key == Key.Delete) DeleteMap(); };
            Btn("XDelete").Click += delegate { DeleteMap(); };
            v.SelectionChanged += delegate { MapButtons(); };
            Btn("XUp").Click += delegate { MapUp(); }; Btn("XEnter").Click += delegate { EnterMap(); };
            Btn("XRefresh").Click += delegate { DriveCard c = d.SelectedItem as DriveCard; if (c != null) ScanMap(c); };
            Btn("XOpen").Click += delegate
            {
                Node n = v.SelectedItem as Node;
                if (n == null || n.Virtual) { if (mapNode != null) Launch("explorer.exe", "\"" + mapNode.Path + "\\\""); }
                else if (n.IsDir) Launch("explorer.exe", "\"" + n.Path + "\""); else Reveal(n.Path);
            };
            Fill("XList", 0); MapButtons();
        }
        static void Launch(string f, string a) { System.Diagnostics.Process.Start(f, a); }
        void LoadMap()
        {
            ListBox d = F<ListBox>("XDrives"); if (d.ItemsSource != null) return;
            List<DriveCard> cards = DriveCard.All(false); d.ItemsSource = cards;
            d.SelectedIndex = Math.Max(0, cards.FindIndex(c => Environment.SystemDirectory.StartsWith(c.Letter, StringComparison.OrdinalIgnoreCase)));
        }
        async void ScanMap(DriveCard c)
        {
            if (mapCts != null) mapCts.Cancel();
            CancellationTokenSource my = mapCts = new CancellationTokenSource();
            mapNode = null; F<ListView>("XList").ItemsSource = null; Txt("XPath").Text = c.Title; Txt("XInfo").Text = L.T("scanning"); MapButtons();
            Node root = await Task.Run(() => SpaceMap.Scan(c.Letter, c.Used, my.Token, (n, b) => Window.Dispatcher.BeginInvoke((Action)(() =>
            { if (!my.IsCancellationRequested && mapNode == null) Txt("XInfo").Text = Fmt("map_prog", n.ToString("N0"), Util.Size(b)); }))));
            if (my.IsCancellationRequested) return;
            ShowNode(root, null);
        }
        void ShowNode(Node n, Node select)
        {
            mapNode = n; ListView v = F<ListView>("XList"); v.ItemsSource = n.Kids;
            Txt("XPath").Text = n.Path.Replace("\\", "  ›  "); Txt("XInfo").Text = Fmt("map_info", Util.Size(n.Size), n.Files.ToString("N0"));
            if (select != null) { v.SelectedItem = select; v.ScrollIntoView(select); } else if (n.Kids.Count > 0) v.ScrollIntoView(n.Kids[0]);
            MapButtons();
        }
        void EnterMap() { Node n = F<ListView>("XList").SelectedItem as Node; if (n != null && n.CanOpen) ShowNode(n, null); }
        void MapUp() { if (mapNode != null && mapNode.Parent != null) ShowNode(mapNode.Parent, mapNode); }
        void MapButtons()
        {
            Node n = F<ListView>("XList").SelectedItem as Node;
            Btn("XUp").IsEnabled = mapNode != null && mapNode.Parent != null; Btn("XEnter").IsEnabled = n != null && n.CanOpen; Btn("XOpen").IsEnabled = mapNode != null; MapDeleteState();
        }

        /// Stretches one column over the free width, so no horizontal scroll bar is needed.
        void Fill(string list, int col)
        {
            ListView v = F<ListView>(list); ScrollViewer.SetHorizontalScrollBarVisibility(v, ScrollBarVisibility.Disabled);
            v.SizeChanged += delegate
            {
                GridViewColumnCollection c = ((GridView)v.View).Columns;
                c[col].Width = Math.Max(160, v.ActualWidth - 24 - c.Where((x, i) => i != col).Sum(x => x.Width));
            };
        }
    }
}
