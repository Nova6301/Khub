using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace Khub
{
    /// What to do with the copies in a folder and everything below it, unless a folder further down has its own choice
    internal enum DupRule { None, Clean, Keep, Skip }

    /// A folder that holds copies, one row of the folder view
    public class DupFolder : Notify
    {
        internal DupRule Rule; internal DupFolder Up; internal Action<DupFolder> Chosen;
        public string Path { get; set; }
        public string Name { get; set; }
        public string Also { get; set; }
        public int Depth { get; set; }
        public int Count { get; set; }
        public long Size { get; set; }
        public string SizeText { get { return Util.Size(Size); } }
        public string CountText { get { return Count.ToString("N0"); } }
        public System.Windows.Thickness Indent { get { return new System.Windows.Thickness(Math.Min(Depth, 6) * 22, 0, 0, 0); } }
        public string AlsoVis { get { return string.IsNullOrEmpty(Also) ? "Collapsed" : "Visible"; } }
        /// The folder's own choice, else the one of the folder above it, so that the ticks always show what will happen
        internal DupRule Now { get { return Rule != DupRule.None ? Rule : Up == null ? DupRule.None : Up.Now; } }
        public bool Clean { get { return Now == DupRule.Clean; } set { Pick(DupRule.Clean, value); } }
        public bool Keep { get { return Now == DupRule.Keep; } set { Pick(DupRule.Keep, value); } }
        void Pick(DupRule r, bool on) { if ((Now == r) == on) return; DupRule above = Up == null ? DupRule.None : Up.Now; Rule = on ? (above == r ? DupRule.None : r) : above == DupRule.None ? DupRule.None : DupRule.Skip; Refresh(); if (Chosen != null) Chosen(this); }
        internal void Refresh() { Raise("Clean"); Raise("Keep"); }
        internal void Reset() { Rule = DupRule.None; Refresh(); }
    }

    internal static class DupFolders
    {
        static IEnumerable<string> Up(string dir) { while (!string.IsNullOrEmpty(dir)) { yield return dir; dir = System.IO.Path.GetDirectoryName(dir); } }

        /// Folders that hold copies themselves or join several that do, as a tree with the largest saving first
        public static List<DupFolder> Tree(List<DupItem> files)
        {
            StringComparer ci = StringComparer.OrdinalIgnoreCase; Dictionary<int, int> total = files.GroupBy(f => f.Set).ToDictionary(g => g.Key, g => g.Count());
            Dictionary<string, Dictionary<int, int>> sets = new Dictionary<string, Dictionary<int, int>>(ci); Dictionary<int, long> size = new Dictionary<int, long>(); HashSet<string> direct = new HashSet<string>(ci);
            foreach (DupItem f in files) { size[f.Set] = f.Size; direct.Add(f.Folder); foreach (string d in Up(f.Folder)) { Dictionary<int, int> s; if (!sets.TryGetValue(d, out s)) sets[d] = s = new Dictionary<int, int>(); int n; s.TryGetValue(f.Set, out n); s[f.Set] = n + 1; } }
            Dictionary<string, List<string>> kids = new Dictionary<string, List<string>>(ci); List<string> tops = new List<string>();
            foreach (string d in sets.Keys) { string p = System.IO.Path.GetDirectoryName(d); if (string.IsNullOrEmpty(p)) { tops.Add(d); continue; } List<string> k; if (!kids.TryGetValue(p, out k)) kids[p] = k = new List<string>(); k.Add(d); }
            // What a cleaned folder gives back: everything that also lies elsewhere, and all but one of what lies only here
            Func<string, long> saves = d => sets[d].Sum(s => size[s.Key] * (s.Value == total[s.Key] ? s.Value - 1 : s.Value));
            Dictionary<string, string> also = Twins(files); List<DupFolder> r = new List<DupFolder>(); Stack<KeyValuePair<string, DupFolder>> open = new Stack<KeyValuePair<string, DupFolder>>();
            foreach (string d in tops.OrderBy(saves)) open.Push(new KeyValuePair<string, DupFolder>(d, null));
            while (open.Count > 0)
            {
                KeyValuePair<string, DupFolder> at = open.Pop(); string d = at.Key; DupFolder up = at.Value; List<string> k; if (!kids.TryGetValue(d, out k)) k = new List<string>();
                if (direct.Contains(d) || k.Count > 1)
                {
                    string twin; also.TryGetValue(d, out twin); DupFolder row = new DupFolder { Path = d, Up = up, Name = up == null ? d : d.Substring(up.Path.Length).TrimStart('\\'), Depth = up == null ? 0 : up.Depth + 1, Count = sets[d].Values.Sum(), Size = saves(d), Also = twin == null ? "" : string.Format(L.T("df_also"), twin) };
                    r.Add(row); up = row;
                }
                foreach (string x in k.OrderBy(saves)) open.Push(new KeyValuePair<string, DupFolder>(x, up));
            }
            return r;
        }
        /// For every folder, the other folder that shares the most files with it
        static Dictionary<string, string> Twins(List<DupItem> files)
        {
            Dictionary<string, Dictionary<string, int>> pairs = new Dictionary<string, Dictionary<string, int>>(StringComparer.OrdinalIgnoreCase);
            foreach (IGrouping<int, DupItem> g in files.GroupBy(f => f.Set))
            {
                List<string> d = g.Select(f => f.Folder).Distinct(StringComparer.OrdinalIgnoreCase).Take(20).ToList();
                foreach (string a in d) foreach (string b in d) if (!ReferenceEquals(a, b)) { Dictionary<string, int> m; if (!pairs.TryGetValue(a, out m)) pairs[a] = m = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase); int n; m.TryGetValue(b, out n); m[b] = n + 1; }
            }
            return pairs.ToDictionary(p => p.Key, p => { KeyValuePair<string, int> best = p.Value.OrderByDescending(x => x.Value).ThenBy(x => x.Key.Length).First(); return best.Key + " (" + best.Value.ToString("N0") + ")"; }, StringComparer.OrdinalIgnoreCase);
        }
        internal static bool Under(string path, string folder) { return path.StartsWith(folder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase); }

        /// Turns the folder choices into ticks. The nearest folder decides; a tick made by hand wins; every set keeps at least one file.
        public static void Apply(List<DupItem> files, IEnumerable<DupFolder> folders)
        {
            Dictionary<string, DupRule> rules = folders.Where(f => f.Rule != DupRule.None).ToDictionary(f => f.Path, f => f.Rule, StringComparer.OrdinalIgnoreCase); Dictionary<string, DupRule> known = new Dictionary<string, DupRule>(StringComparer.OrdinalIgnoreCase);
            Func<string, DupRule> rule = dir => { DupRule r; if (known.TryGetValue(dir, out r)) return r; foreach (string d in Up(dir)) if (rules.TryGetValue(d, out r)) break; return known[dir] = r; };
            foreach (IGrouping<int, DupItem> g in files.GroupBy(f => f.Set))
            {
                List<KeyValuePair<DupItem, DupRule>> s = g.Select(f => new KeyValuePair<DupItem, DupRule>(f, rule(f.Folder))).ToList(); bool kept = s.Any(x => x.Value == DupRule.Keep);
                foreach (KeyValuePair<DupItem, DupRule> x in s) x.Key.On = x.Key.Hand ?? (x.Value == DupRule.Clean || kept && x.Value == DupRule.None);
                if (g.All(f => f.On)) (g.Where(f => f.Hand == null).OrderByDescending(f => f.First).FirstOrDefault() ?? g.First()).On = false;
            }
        }
        internal static readonly HashSet<string> Code = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".exe", ".dll", ".sys", ".msi", ".ocx", ".drv", ".pak", ".jar", ".so" };
        /// Files a program may need where they are
        internal static bool Program(DupItem f) { return Code.Contains(System.IO.Path.GetExtension(f.Path)); }
    }

    /// Windows shortcuts (.lnk)
    internal static class Shortcut
    {
        [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class ShellLink { }
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
        interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder f, int n, IntPtr d, uint flags); void GetIDList(out IntPtr p); void SetIDList(IntPtr p);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder s, int n); void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string s);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder s, int n); void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string s);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder s, int n); void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string s);
            void GetHotkey(out short k); void SetHotkey(short k); void GetShowCmd(out int c); void SetShowCmd(int c);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] System.Text.StringBuilder s, int n, out int i); void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string s, int i);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string s, uint r); void Resolve(IntPtr h, uint flags); void SetPath([MarshalAs(UnmanagedType.LPWStr)] string s);
        }
        /// Puts "name.ext.lnk" next to the file, pointing to the copy that stays. Null when Windows cannot make it, for example because a path is too long.
        public static string Leave(string file, string target)
        {
            string l = file + ".lnk"; for (int i = 2; File.Exists(l); i++) l = file + " (" + i + ").lnk"; if (l.Length >= 260 || target.Length >= 260) return null;
            object o = null;
            try { o = new ShellLink(); IShellLinkW s = (IShellLinkW)o; s.SetPath(target); s.SetWorkingDirectory(Path.GetDirectoryName(target)); ((IPersistFile)o).Save(l, false); if (string.Equals(Target(l), target, StringComparison.OrdinalIgnoreCase)) return l; File.Delete(l); return null; }
            catch (COMException) { return null; } catch (IOException) { return null; } catch (UnauthorizedAccessException) { return null; } catch (ArgumentException) { return null; }
            finally { if (o != null) Marshal.FinalReleaseComObject(o); }
        }
        /// Changes what a shortcut opens. The new one is made next to it first, so a failure leaves the old one.
        public static bool Point(string link, string target)
        {
            string t = Leave(link.Substring(0, link.Length - 4) + ".khub-new", target); if (t == null) return false;
            try { File.Delete(link); File.Move(t, link); return true; } catch (IOException) { } catch (UnauthorizedAccessException) { }
            if (File.Exists(link)) try { File.Delete(t); } catch (IOException) { } catch (UnauthorizedAccessException) { } return false;
        }
        public static string Target(string link)
        {
            object o = new ShellLink(); try { ((IPersistFile)o).Load(link, 0); System.Text.StringBuilder b = new System.Text.StringBuilder(1024); ((IShellLinkW)o).GetPath(b, b.Capacity, IntPtr.Zero, 4); return b.ToString(); } finally { Marshal.FinalReleaseComObject(o); }
        }
    }
}
