using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32.SafeHandles;

namespace Khub
{
    internal enum LinkState { Fine, Moved, Bin, Lost, Offline }

    /// A shortcut Khub left in the place of a deleted copy
    internal class LinkRec
    {
        public string Link, Copy, Target, Hash = "", Id = "", Found = ""; public long Size, Seen; public LinkState State; public bool Part; // Part: it stands where a program looks for the file itself; Seen: when the shortcut itself was last changed
        internal string Line() { return string.Join("\t", Link, Copy, Target, Size.ToString(), Hash, Id, Seen.ToString()); }
        internal static LinkRec Parse(string l) { string[] p = l.Split('\t'); long n, w; return p.Length == 7 && p[0].EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) && p[1] != "" && p[2] != "" && long.TryParse(p[3], out n) && long.TryParse(p[6], out w) ? new LinkRec { Link = p[0], Copy = p[1], Target = p[2], Size = n, Hash = p[4], Id = p[5], Seen = w } : null; }
    }

    /// Finds a file again after it was moved or renamed on the same drive, by the number NTFS gives it
    internal static class FileId
    {
        [StructLayout(LayoutKind.Sequential)] struct Info { public uint attr, c1, c2, a1, a2, w1, w2, vol, sizeHi, sizeLo, links, idHi, idLo; }
        [StructLayout(LayoutKind.Sequential)] struct Desc { public int Size, Type; public long Id, Pad; }
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetFileInformationByHandle(SafeFileHandle h, out Info i);
        [DllImport("kernel32.dll", SetLastError = true)] static extern SafeFileHandle OpenFileById(SafeFileHandle volume, ref Desc id, uint access, uint share, IntPtr sec, uint flags);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern SafeFileHandle CreateFileW(string f, uint access, uint share, IntPtr sec, uint mode, uint flags, IntPtr t);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern uint GetFinalPathNameByHandleW(SafeFileHandle h, StringBuilder b, uint n, uint flags);
        const uint Share = 7, Folder = 0x02000000;
        static SafeFileHandle Open(string p) { return CreateFileW(Util.Long(p), 0, Share, IntPtr.Zero, 3, Folder, IntPtr.Zero); }
        static string Name(SafeFileHandle h) { StringBuilder b = new StringBuilder(32768); uint n = GetFinalPathNameByHandleW(h, b, (uint)b.Capacity, 0); if (n == 0 || n >= b.Capacity) return ""; string s = b.ToString(); return s.StartsWith(@"\\?\UNC\") ? @"\\" + s.Substring(8) : s.StartsWith(@"\\?\") ? s.Substring(4) : s; }
        public static string Of(string p) { using (SafeFileHandle h = Open(p)) { Info i; return !h.IsInvalid && GetFileInformationByHandle(h, out i) ? i.vol.ToString("X8") + ":" + (((ulong)i.idHi << 32) | i.idLo).ToString("X16") : ""; } }
        /// Where a file or folder really is, with junctions and links followed. Empty when it cannot be opened.
        public static string Real(string p) { using (SafeFileHandle h = Open(p)) return h.IsInvalid ? "" : Name(h); }
        /// The drives that are there now, by serial number
        public static Dictionary<string, string> Drives()
        {
            Dictionary<string, string> r = new Dictionary<string, string>(); foreach (DriveInfo d in DriveInfo.GetDrives()) try { if ((d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable) && d.IsReady && d.DriveFormat == "NTFS") r[Of(d.RootDirectory.FullName).Split(':')[0]] = d.RootDirectory.FullName; } catch (IOException) { } catch (UnauthorizedAccessException) { }
            return r;
        }
        public static string Find(string id, Dictionary<string, string> drives)
        {
            string[] p = id.Split(':'); string root; ulong n; if (p.Length != 2 || !drives.TryGetValue(p[0], out root) || !ulong.TryParse(p[1], System.Globalization.NumberStyles.HexNumber, null, out n)) return "";
            using (SafeFileHandle v = Open(root)) { if (v.IsInvalid) return ""; Desc d = new Desc { Size = 24, Type = 0, Id = (long)n }; using (SafeFileHandle h = OpenFileById(v, ref d, 0, Share, IntPtr.Zero, Folder)) return h.IsInvalid ? "" : Name(h); }
        }
    }

    /// The record of the shortcuts. It is Khub's own; the notes next to files are only for people and are never read back.
    internal static class Links
    {
        static readonly object gate = new object(); static readonly StringComparer Ci = StringComparer.OrdinalIgnoreCase; static List<LinkRec> all; static string from;
        static string Store { get { return Path.Combine(Settings.Dir, "links.txt"); } }
        internal static bool Notes { get { return Settings.Int("link_note", 0) == 1; } }
        static bool Same(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
        static List<LinkRec> Load()
        {
            if (all != null && from == Store) return all; from = Store; all = new List<LinkRec>();
            try { if (File.Exists(from)) all = File.ReadAllLines(from).Select(LinkRec.Parse).Where(x => x != null).ToList(); } catch (IOException e) { CrashLog.Write(e, "links"); } catch (UnauthorizedAccessException e) { CrashLog.Write(e, "links"); }
            return all;
        }
        static void Save()
        {
            try { Directory.CreateDirectory(Settings.Dir); string t = Store + ".new"; File.WriteAllLines(t, all.Select(x => x.Line())); if (File.Exists(Store)) File.Replace(t, Store, null); else File.Move(t, Store); }
            catch (IOException e) { CrashLog.Write(e, "links"); } catch (UnauthorizedAccessException e) { CrashLog.Write(e, "links"); }
        }
        static long Written(string f) { return File.GetLastWriteTimeUtc(f).Ticks; }
        public static List<LinkRec> List() { lock (gate) return Load().ToList(); }
        public static void Add(IEnumerable<LinkRec> l)
        {
            lock (gate) { List<LinkRec> add = l.ToList(); if (add.Count == 0) return; HashSet<string> now = new HashSet<string>(add.Select(x => x.Link), Ci); Load().RemoveAll(x => now.Contains(x.Link)); foreach (LinkRec r in add) { if (r.Id == "") r.Id = FileId.Of(r.Target); r.Seen = Written(r.Link); } all.AddRange(add); Save(); Note(add.Select(x => x.Target)); }
        }
        /// How many shortcuts open one of these files, or a file inside one of these folders
        public static int Count(IEnumerable<string> paths)
        {
            lock (gate) { if (Load().Count == 0) return 0; HashSet<string> p = new HashSet<string>(paths, Ci); return all.Count(x => { for (string d = x.Target; !string.IsNullOrEmpty(d); d = Path.GetDirectoryName(d)) if (p.Contains(d)) return File.Exists(x.Link); return false; }); }
        }
        /// The file these shortcuts open went away and an identical one stays: open that one instead
        public static int Follow(Dictionary<string, string> moved)
        {
            lock (gate)
            {
                int n = 0; List<string> old = new List<string>(); foreach (LinkRec r in Load()) { string to; if (moved.TryGetValue(r.Target, out to) && Point(r, to)) n++; else continue; old.Add(to); }
                if (n > 0) { Save(); Note(moved.Keys.Concat(old)); } return n;
            }
        }
        static bool Point(LinkRec r, string to) { if (!File.Exists(r.Link) || !Shortcut.Point(r.Link, to)) return false; r.Target = to; r.Id = FileId.Of(to); r.Seen = Written(r.Link); r.State = LinkState.Fine; r.Found = ""; return true; }

        static bool There(string path) { try { string root = Path.GetPathRoot(path); return !string.IsNullOrEmpty(root) && (root.StartsWith(@"\\") ? Directory.Exists(root) : new DriveInfo(root).IsReady); } catch (ArgumentException) { return false; } catch (IOException) { return false; } }
        static bool InBin(string p) { return p.IndexOf(@"\$Recycle.Bin\", StringComparison.OrdinalIgnoreCase) >= 0; }
        /// Looks at every shortcut and the file behind it. Shortcuts that are gone leave the list. Needs a shell thread.
        public static List<LinkRec> Check()
        {
            {
                List<LinkRec> list = List(); // without holding the record, so that the window never waits for a slow drive
                Dictionary<string, bool> there = new Dictionary<string, bool>(Ci); Func<string, bool> on = p => { string k = Path.GetPathRoot(p) ?? ""; bool b; if (!there.TryGetValue(k, out b)) there[k] = b = There(p); return b; };
                Dictionary<string, string> drives = null; HashSet<LinkRec> gone = new HashSet<LinkRec>(); bool changed = false; HashSet<string> notes = new HashSet<string>(Ci); ProgramParts parts = new ProgramParts();
                foreach (LinkRec r in list)
                {
                    r.Found = ""; r.Part = false; if (!on(r.Link)) { r.State = LinkState.Offline; continue; }
                    if (!File.Exists(r.Link)) { changed = true; notes.Add(r.Target); gone.Add(r); continue; }
                    // Windows corrects a shortcut by itself when it is opened after a move, and people can change it
                    long seen = Written(r.Link); string t = ""; if (seen != r.Seen) { t = Shortcut.Target(r.Link); r.Seen = seen; changed = true; } if (t != "" && !Same(t, r.Target) && File.Exists(t)) { notes.Add(r.Target); notes.Add(t); r.Target = t; r.Id = FileId.Of(t); r.Hash = ""; changed = true; }
                    if (File.Exists(Util.Long(r.Target))) { r.State = LinkState.Fine; if (!File.Exists(Util.Long(r.Copy))) { parts.Above(r.Copy); r.Part = parts.Owns(r.Copy); } long n = new FileInfo(Util.Long(r.Target)).Length; if (n != r.Size) { r.Size = n; r.Hash = ""; changed = true; } string id = FileId.Of(r.Target); if (id != r.Id) { r.Id = id; changed = true; } continue; }
                    if (!on(r.Target)) { r.State = LinkState.Offline; continue; }
                    if (drives == null) drives = FileId.Drives(); string f = FileId.Find(r.Id, drives);
                    if (f != "" && InBin(f)) r.State = LinkState.Bin; else if (f != "" && File.Exists(Util.Long(f)) && (Same(Path.GetExtension(f), Path.GetExtension(r.Target)))) { r.State = LinkState.Moved; r.Found = f; } else r.State = LinkState.Lost;
                }
                lock (gate) { if (gone.Count > 0) Load().RemoveAll(gone.Contains); if (changed) { Save(); Note(notes); } return Load().ToList(); }
            }
        }
        /// Points broken shortcuts to where their file is now. What NTFS cannot tell is looked for on all drives by content.
        public static int Repair(List<LinkRec> list, IEnumerable<string> roots, CancellationToken ct, Action<string> progress)
        {
            List<LinkRec> lost = list.Where(x => (x.State == LinkState.Lost || x.State == LinkState.Bin) && x.Hash != "").ToList();
            if (lost.Count > 0)
            {
                HashSet<long> sizes = new HashSet<long>(lost.Select(x => x.Size)); List<KeyValuePair<string, long>> maybe = new List<KeyValuePair<string, long>>(); int n = 0;
                foreach (string root in roots) Util.Walk(root, d => !Duplicates.Skip(d), (p, s, w, a) => { if ((++n & 4095) == 0) progress(string.Format(L.T("large_prog"), n.ToString("N0"))); if (sizes.Contains(s) && (a & 0x401000) == 0) maybe.Add(new KeyValuePair<string, long>(p, s)); }, null, ct);
                Dictionary<string, string> sums = new Dictionary<string, string>(Ci);
                foreach (LinkRec r in lost)
                {
                    if (ct.IsCancellationRequested) return 0; string name = Path.GetFileName(r.Target);
                    foreach (string p in maybe.Where(x => x.Value == r.Size).Select(x => x.Key).OrderBy(x => Same(Path.GetFileName(x), name) ? 0 : 1)) { string h; if (!sums.TryGetValue(p, out h)) sums[p] = h = Duplicates.Hash(p, long.MaxValue, ct) ?? ""; if (h == r.Hash) { r.Found = p; break; } }
                }
            }
            if (ct.IsCancellationRequested) return 0;
            lock (gate) { int done = 0; List<string> notes = new List<string>(); foreach (LinkRec r in list.Where(x => x.Found != "" && Load().Contains(x))) { string old = r.Target, to = r.Found; if (!Point(r, to)) continue; done++; notes.Add(old); notes.Add(to); } if (done > 0) { Save(); Note(notes); } return done; }
        }
        /// Puts a real copy back where the shortcut is, then takes the shortcut away. Returns why it did not work, or null.
        public static string Restore(LinkRec r)
        {
            string tmp = r.Copy + ".khub-new", dir = Path.GetDirectoryName(r.Copy);
            try
            {
                string real = FileId.Real(dir), src = FileId.Real(r.Target); if (real == "" || src == "") return L.T("lk_lost"); // both without detours, because Khub may run as administrator
                if (Protect.InTree(real) || Protect.InTree(src) || !Same(Path.GetDirectoryName(r.Link), dir)) return L.T("lk_blocked");
                if (File.Exists(Util.Long(r.Copy)) || Directory.Exists(Util.Long(r.Copy))) return L.T("lk_taken"); if (!File.Exists(r.Link) || !Same(Shortcut.Target(r.Link), r.Target)) return L.T("lk_changed");
                File.Copy(Util.Long(r.Target), Util.Long(tmp), false);
                if (new FileInfo(Util.Long(tmp)).Length != new FileInfo(Util.Long(r.Target)).Length) { File.Delete(Util.Long(tmp)); return L.T("lk_changed"); }
                File.Move(Util.Long(tmp), Util.Long(r.Copy)); File.Delete(r.Link); return null;
            }
            catch (IOException e) { Drop(tmp); return e.Message; } catch (UnauthorizedAccessException e) { Drop(tmp); return e.Message; }
        }
        static void Drop(string f) { try { if (File.Exists(Util.Long(f))) File.Delete(Util.Long(f)); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        public static void Forget(List<LinkRec> l) { lock (gate) { HashSet<LinkRec> s = new HashSet<LinkRec>(l); if (Load().RemoveAll(s.Contains) > 0) { Save(); Note(l.Select(x => x.Target)); } } }
        /// Shortcuts named like the ones Khub leaves ("photo.jpg.lnk" that opens a .jpg), from the version that kept no record
        public static List<LinkRec> Search(IEnumerable<string> roots, CancellationToken ct, Action<string> progress)
        {
            HashSet<string> known = new HashSet<string>(List().Select(x => x.Link), Ci); List<string> files = new List<string>(); int n = 0; List<LinkRec> r = new List<LinkRec>();
            foreach (string root in roots) Util.Walk(root, d => !Duplicates.Skip(d), (p, s, w, a) => { if ((++n & 4095) == 0) progress(string.Format(L.T("large_prog"), n.ToString("N0"))); if (p.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) && p.Length < 260 && !known.Contains(p)) files.Add(p); }, null, ct);
            foreach (string f in files)
            {
                if (ct.IsCancellationRequested) return new List<LinkRec>(); string copy = System.Text.RegularExpressions.Regex.Replace(f.Substring(0, f.Length - 4), @" \(\d+\)$", ""), ext = Path.GetExtension(copy); if (ext.Length < 2) continue;
                string t; try { t = Shortcut.Target(f); } catch (COMException) { continue; } catch (IOException) { continue; } catch (UnauthorizedAccessException) { continue; }
                if (t == "" || !Same(Path.GetExtension(t), ext) || DupFolders.Code.Contains(ext) || Directory.Exists(t)) continue; FileInfo i = new FileInfo(Util.Long(t)); r.Add(new LinkRec { Link = f, Copy = copy, Target = t, Size = i.Exists ? i.Length : 0 });
            }
            return r;
        }

        // ---------- "video.mp4.md" next to the file, when wanted ----------
        const string Mark = "<!-- Khub "; static string Sum(string s) { using (System.Security.Cryptography.SHA256 h = System.Security.Cryptography.SHA256.Create()) return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(s)), 0, 6).Replace("-", ""); }
        internal static string NoteText(string target, IEnumerable<LinkRec> l) { string b = "# " + Path.GetFileName(target) + "\r\n\r\n" + L.T("lk_note_head") + "\r\n\r\n" + string.Join("\r\n", l.Select(x => "- `" + x.Link + "`")) + "\r\n\r\n" + L.T("lk_note_foot") + "\r\n\r\n"; return b + Mark + Sum(b) + " -->\r\n"; }
        /// Written by Khub and not changed since
        static bool Ours(string f) { FileInfo i = new FileInfo(f); if ((i.Attributes & FileAttributes.ReparsePoint) != 0 || i.Length > 4 << 20) return false; string s = File.ReadAllText(f); int at = s.LastIndexOf(Mark, StringComparison.Ordinal); return at > 0 && s.Substring(at) == Mark + Sum(s.Substring(0, at)) + " -->\r\n"; }
        static void Note(IEnumerable<string> targets)
        {
            ILookup<string, LinkRec> by = null;
            foreach (string t in targets.Distinct(Ci).ToList())
            {
                string f = t + ".md"; if (f.Length >= 260) continue;
                try
                {
                    if (File.Exists(f) && !Ours(f)) continue; if (by == null) by = all.ToLookup(x => x.Target, Ci); // somebody's own file stays as it is
                    if (Notes && by[t].Any() && File.Exists(t)) { string s = NoteText(t, by[t]); if (File.Exists(f)) File.Delete(f); using (FileStream w = new FileStream(f, FileMode.CreateNew)) { byte[] b = new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(s)).ToArray(); w.Write(b, 0, b.Length); } } else if (File.Exists(f)) File.Delete(f);
                }
                catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }
        public static void NotesChanged() { lock (gate) Note(Load().Select(x => x.Target)); }
    }

    public class LinkRow : FileItem
    {
        internal LinkRec Rec; internal LinkRow(LinkRec r) : base(r.Copy, r.Size, DateTime.UtcNow, false) { Rec = r; }
        public string Target { get { return Rec.State == LinkState.Moved ? Rec.Found : Rec.Target; } }
        public string TargetName { get { return System.IO.Path.GetFileName(Target); } }
        public string TargetFolder { get { return System.IO.Path.GetDirectoryName(Target); } }
        bool Part { get { return Rec.Part && Rec.State == LinkState.Fine; } }
        public string StateText { get { return Part ? L.T("lk_s_part") : L.T(new string[] { "lk_s_ok", "lk_s_moved", "lk_s_bin", "lk_s_lost", "lk_s_off" }[(int)Rec.State]); } }
        public string Weight { get { return !Part && Rec.State == LinkState.Fine || Rec.State == LinkState.Offline ? "Normal" : "SemiBold"; } }
        public string Ink { get { return Part ? "#E8B33C" : Rec.State == LinkState.Fine ? "#6CCB5F" : Rec.State == LinkState.Offline ? "#8A8A8A" : Rec.State == LinkState.Moved ? "#E8B33C" : "#F0675C"; } }
    }

    internal partial class MainWindow
    {
        List<LinkRow> links = new List<LinkRow>(); CancellationTokenSource linkCts;
        void InitLinks()
        {
            F<RadioButton>("LTab3").Checked += async delegate { await LoadLinks(); }; CheckBox note = F<CheckBox>("KNote"); note.IsChecked = Links.Notes;
            note.Click += async delegate { Settings.Set("link_note", note.IsChecked == true ? 1 : 0); note.IsEnabled = false; try { await Task.Run((Action)Links.NotesChanged); } finally { note.IsEnabled = true; } };
            Btn("KFind").Click += delegate { if (linkCts != null) linkCts.Cancel(); else FindLinks(); }; Btn("KFix").Click += delegate { FixLinks(); }; Btn("KBack").Click += delegate { RestoreLinks(); };
            Btn("KAll").Click += delegate { bool on = links.Any(x => !x.On); foreach (LinkRow r in links) { r.Changed = null; r.On = on; r.Changed = LinkInfo; } LinkInfo(); };
            F<ListView>("KList").MouseDoubleClick += delegate { LinkRow r = F<ListView>("KList").SelectedItem as LinkRow; if (r != null) Reveal(File.Exists(r.Target) ? r.Target : r.Rec.Link); }; Fill("KList", 1); LinkInfo();
        }
        bool linksBusy;
        async Task LoadLinks()
        {
            if (linkCts != null || linksBusy) return; linksBusy = true; Txt("KInfo").Text = L.T("scanning"); List<LinkRec> l = Links.List();
            try { l = await Duplicates.OnShellThread(() => Links.Check()); } catch (Exception e) { CrashLog.Write(e, "links"); } finally { linksBusy = false; } if (linkCts == null) ShowLinks(l);
        }
        internal void ShowLinks(List<LinkRec> l)
        {
            links = l.OrderBy(x => x.State == LinkState.Fine ? x.Part ? 0 : 2 : x.State == LinkState.Offline ? 1 : 0).ThenBy(x => x.Target, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Copy, StringComparer.OrdinalIgnoreCase).Select(x => new LinkRow(x)).ToList();
            foreach (LinkRow r in links) { r.On = r.Rec.Part; r.Changed = LinkInfo; } F<ListView>("KList").ItemsSource = links; Show_("KEmpty", links.Count == 0); LinkInfo();
        }
        static bool Broken(LinkRow r) { return r.Rec.State != LinkState.Fine && r.Rec.State != LinkState.Offline; }
        void LinkInfo()
        {
            List<LinkRow> s = links.Where(x => x.On).ToList(); int bad = links.Count(Broken); bool busy = linkCts != null;
            Btn("KBack").IsEnabled = !busy && s.Any(x => x.Rec.State == LinkState.Fine); Btn("KFix").IsEnabled = !busy && (s.Count > 0 ? s.Any(Broken) : bad > 0); Btn("KAll").IsEnabled = !busy && links.Count > 0;
            if (!busy) Txt("KInfo").Text = links.Count == 0 ? "" : s.Count > 0 && s.All(x => x.Rec.Part) ? Fmt("lk_part", s.Count.ToString("N0")) : s.Count > 0 ? Fmt("large_sel", s.Count.ToString("N0"), Util.Size(s.Sum(x => x.Size))) : Fmt(bad > 0 ? "lk_count_bad" : "lk_count", links.Count.ToString("N0"), bad.ToString("N0"));
        }
        void LinkSay(string s) { Window.Dispatcher.BeginInvoke((Action)(() => { if (linkCts != null) Txt("KInfo").Text = s; })); }
        void LinkBusy(bool on) { linkCts = on ? new CancellationTokenSource() : null; Btn("KFind").Content = L.T(on ? "m_stop" : "lk_find"); F<ListView>("KList").IsEnabled = !on; LinkInfo(); }
        static List<string> FixedDrives() { return DriveInfo.GetDrives().Where(x => x.DriveType == DriveType.Fixed && x.IsReady).Select(x => x.RootDirectory.FullName).ToList(); }
        async void FindLinks()
        {
            LinkBusy(true); CancellationToken ct = linkCts.Token; List<LinkRec> r = new List<LinkRec>(); try { r = await Duplicates.OnShellThread(() => { List<LinkRec> f = Links.Search(FixedDrives(), ct, LinkSay); Links.Add(f); return f; }); } catch (Exception e) { CrashLog.Write(e, "links"); } finally { LinkBusy(false); }
            await LoadLinks(); if (!ct.IsCancellationRequested) Warn(r.Count == 0 ? L.T("lk_find_none") : Fmt("lk_find_done", r.Count.ToString("N0")));
        }
        async void FixLinks()
        {
            List<LinkRow> pick = links.Where(x => x.On && Broken(x)).ToList(); if (!links.Any(x => x.On)) pick = links.Where(Broken).ToList(); List<LinkRec> l = pick.Select(x => x.Rec).ToList(); if (l.Count == 0) return;
            LinkBusy(true); CancellationToken ct = linkCts.Token; int n = 0; try { n = await Duplicates.OnShellThread(() => Links.Repair(l, FixedDrives(), ct, LinkSay)); } catch (Exception e) { CrashLog.Write(e, "links"); } finally { LinkBusy(false); }
            await LoadLinks(); if (!ct.IsCancellationRequested) Warn((n > 0 ? Fmt("lk_fixed", n.ToString("N0")) : "") + (n > 0 && n < l.Count ? "\n\n" : "") + (n < l.Count ? Fmt("lk_unfixed", (l.Count - n).ToString("N0")) : ""));
        }
        async void RestoreLinks()
        {
            List<LinkRec> l = links.Where(x => x.On && x.Rec.State == LinkState.Fine).Select(x => x.Rec).ToList(); if (l.Count == 0) return; long size = l.Sum(x => x.Size);
            foreach (IGrouping<string, LinkRec> g in l.GroupBy(x => (Path.GetPathRoot(x.Copy) ?? "").ToUpperInvariant())) { try { if (!g.Key.StartsWith(@"\\") && new DriveInfo(g.Key).AvailableFreeSpace < g.Sum(x => x.Size) + (100L << 20)) { Warn(Fmt("lk_space", g.Key)); return; } } catch (IOException) { } catch (ArgumentException) { } }
            if (!Ask(Fmt("lk_ask", l.Count.ToString("N0"), Util.Size(size)))) return;
            LinkBusy(true); CancellationToken ct = linkCts.Token; List<LinkRec> ok = new List<LinkRec>(); List<string> bad = new List<string>();
            try { await Duplicates.OnShellThread(() => { try { for (int i = 0; i < l.Count && !ct.IsCancellationRequested; i++) { LinkSay(Fmt("lk_copying", (i + 1).ToString("N0"), l.Count.ToString("N0"))); string why = Links.Restore(l[i]); if (why == null) ok.Add(l[i]); else bad.Add(Path.GetFileName(l[i].Copy) + ": " + why); } } finally { Links.Forget(ok); } return 0; }); }
            catch (Exception e) { CrashLog.Write(e, "links"); } finally { LinkBusy(false); }
            await LoadLinks(); Warn(Fmt("lk_done", ok.Count.ToString("N0")) + (bad.Count > 0 ? "\n\n" + Fmt("lk_bad", bad.Count.ToString("N0")) + "\n" + string.Join("\n", bad.Take(5)) : ""));
        }
        /// A line for the question before deleting, when shortcuts open what would go
        static string LinkWarn(IEnumerable<string> paths) { int n = Links.Count(paths); return n == 0 ? "" : "\n\n" + string.Format(L.T("lk_warn"), n.ToString("N0")); }
    }
}
