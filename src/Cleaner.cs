using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace Khub
{
    public class FileItem : Notify
    {
        bool on;
        public string Path { get; set; }
        public long Size { get; set; }
        public DateTime When { get; set; }
        public Action Changed;
        public bool On { get { return on; } set { if (on == value) return; on = value; Raise("On"); if (Changed != null) Changed(); } }
        public string SizeText { get { return Util.Size(Size); } }
        public string Name { get { return System.IO.Path.GetFileName(Path); } }
        public string Folder { get { return System.IO.Path.GetDirectoryName(Path); } }
        public System.Windows.Media.ImageSource Icon { get { return Icons.ForFile(Path, false); } }
        public string WhenText { get { return When.ToLocalTime().ToString("dd.MM.yyyy"); } }
        public FileItem(string p, long s, DateTime w, bool sel) { Path = p; Size = s; When = w; on = sel; }
    }

    public class Category : Notify
    {
        public string Id;
        public List<string> Roots = new List<string>();
        public string Pattern;          // only files starting with this prefix
        public double MinAgeHours;
        public bool NeedsAdmin, Bin, DefaultOn, PruneDirs;
        public string Proc;             // skipped while this program runs
        public List<FileItem> Files = new List<FileItem>();
        public long BinSize, BinCount; internal HashSet<string> Busy;
        public Action Changed;
        bool on;

        public string Title { get { return L.T("c_" + Id); } }
        public string Desc
        {
            get
            {
                if (NeedsAdmin && !App.Admin) return L.T("need_admin");
                if (Running) return L.T("close_first");
                return L.T("d_" + Id);
            }
        }
        public bool Running { get; set; }
        public bool Enabled { get { return (!NeedsAdmin || App.Admin) && !Running; } }
        public bool On { get { return on && Enabled; } set { on = value; Raise("On"); if (Changed != null) Changed(); } }
        public long Total { get { return Bin ? BinSize : Files.Sum(f => f.Size); } }
        public long Selected { get { return !On ? 0 : Bin ? BinSize : Files.Where(f => f.On).Sum(f => f.Size); } }
        public string SizeText { get { return Util.Size(Total); } }
        public string CountText { get { return (Bin ? BinCount : Files.Count).ToString("N0") + " " + L.T("files"); } }
        public void RaiseAll() { Raise("On"); Raise("Enabled"); Raise("SizeText"); Raise("CountText"); Raise("Desc"); }
    }

    internal static class Cleaner
    {
        static string Env(Environment.SpecialFolder f) { return Environment.GetFolderPath(f); }

        public static List<Category> Build()
        {
            string local = Env(Environment.SpecialFolder.LocalApplicationData), roam = Env(Environment.SpecialFolder.ApplicationData);
            string win = Env(Environment.SpecialFolder.Windows), pd = Env(Environment.SpecialFolder.CommonApplicationData);
            List<Category> r = new List<Category>();
            Add(r, "temp", true, 24, false, null, local + @"\Temp").PruneDirs = true;
            Category bin = Add(r, "bin", false, 0, false, null); bin.Bin = true;
            Add(r, "chrome", true, 0, false, "chrome", Chromium(local + @"\Google\Chrome\User Data"));
            Add(r, "edge", true, 0, false, "msedge", Chromium(local + @"\Microsoft\Edge\User Data"));
            Add(r, "brave", true, 0, false, "brave", Chromium(local + @"\BraveSoftware\Brave-Browser\User Data"));
            Add(r, "opera", true, 0, false, "opera", Chromium(local + @"\Opera Software\Opera Stable")
                .Concat(Chromium(local + @"\Opera Software\Opera GX Stable")).ToArray());
            Add(r, "firefox", true, 0, false, "firefox", Subs(local + @"\Mozilla\Firefox\Profiles").Select(p => p + @"\cache2").ToArray());
            Add(r, "discord", true, 0, false, "Discord", CacheDirs(roam + @"\discord"));
            Add(r, "wer", true, 0, false, null, local + @"\CrashDumps", local + @"\Microsoft\Windows\WER\ReportArchive",
                local + @"\Microsoft\Windows\WER\ReportQueue");
            Add(r, "shader", false, 0, false, null, local + @"\D3DSCache", local + @"\NVIDIA\DXCache", local + @"\NVIDIA\GLCache",
                local + @"\AMD\DxCache", local + @"\AMD\DxcCache");
            Add(r, "thumb", false, 0, false, null, local + @"\Microsoft\Windows\Explorer").Pattern = "thumbcache_";
            Add(r, "wintemp", true, 24, true, null, win + @"\Temp").PruneDirs = true;
            Add(r, "update", true, 72, true, null, win + @"\SoftwareDistribution\Download").PruneDirs = true;
            Add(r, "dumps", false, 0, true, null, win + @"\Minidump", win + @"\LiveKernelReports",
                pd + @"\Microsoft\Windows\WER\ReportArchive", pd + @"\Microsoft\Windows\WER\ReportQueue");
            Add(r, "logs", true, 168, true, null, win + @"\Logs\CBS");
            // Keep programs that are not on this PC out of the list
            return r.Where(c => c.Bin || c.NeedsAdmin || c.Roots.Any(Directory.Exists)).ToList();
        }
        static Category Add(List<Category> l, string id, bool def, double age, bool admin, string proc, params string[] roots)
        {
            Category c = new Category { Id = id, DefaultOn = def, MinAgeHours = age, NeedsAdmin = admin, Proc = proc };
            c.Roots.AddRange(roots); l.Add(c); return c;
        }
        static string[] Subs(string d) { try { return Directory.GetDirectories(d); } catch { return new string[0]; } }
        static string[] CacheDirs(string p) { return new string[] { p + @"\Cache", p + @"\Code Cache", p + @"\GPUCache" }; }
        static string[] Chromium(string root)
        {
            return new string[] { root }.Concat(Subs(root).Where(p =>
            {
                string n = Path.GetFileName(p);
                return n == "Default" || n.StartsWith("Profile ");
            })).SelectMany(CacheDirs).ToArray();
        }

        public static void Scan(Category c, CancellationToken ct)
        {
            List<FileItem> found = new List<FileItem>(); c.BinSize = c.BinCount = 0;
            c.Running = c.Proc != null && IsRunning(c.Proc);
            if (c.Bin)
            {
                Native.RBInfo i = new Native.RBInfo(); i.cb = System.Runtime.InteropServices.Marshal.SizeOf(i);
                if (Native.SHQueryRecycleBin(null, ref i) == 0) { c.BinSize = i.Size; c.BinCount = i.Count; }
                return;
            }
            DateTime limit = DateTime.UtcNow.AddHours(-c.MinAgeHours);
            foreach (string root in c.Roots)
            {
                if (IsLink(root)) continue;
                Util.Walk(root, c.Pattern != null ? (Func<string, bool>)(d => false) : null, delegate(string p, long s, DateTime w, uint a)
                {
                    if (c.MinAgeHours > 0 && w > limit) return;
                    if (c.Pattern != null && !Path.GetFileName(p).StartsWith(c.Pattern, StringComparison.OrdinalIgnoreCase)) return;
                    found.Add(new FileItem(p, s, w, true));
                }, null, ct);
            }
            if (c.PruneDirs) { HashSet<string> busy = Busy(c.Roots, found); if (busy.Count > 0) found.RemoveAll(f => busy.Contains(Top(c.Roots, f.Path) ?? "")); c.Busy = busy; }
            found.Sort((x, y) => y.Size.CompareTo(x.Size));
            c.Files = found;
        }
        /// The folder directly in the temporary folder that a file lies in, null when it lies there loose
        static string Top(List<string> roots, string p) { foreach (string r in roots) if (p.StartsWith(r + "\\", StringComparison.OrdinalIgnoreCase)) { int i = p.IndexOf('\\', r.Length + 1); return i < 0 ? null : p.Substring(0, i); } return null; }
        /// Some programs unpack themselves into the temporary folder and run from there, for days if need be. Folders with a program or library in use stay whole.
        internal static HashSet<string> Busy(List<string> roots, List<FileItem> files)
        {
            HashSet<string> r = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (FileItem f in files)
            {
                string e = Path.GetExtension(f.Path).ToLowerInvariant(); if (e != ".exe" && e != ".dll" && e != ".pyd" && e != ".node") continue; string t = Top(roots, f.Path); if (t == null || r.Contains(t)) continue;
                using (Microsoft.Win32.SafeHandles.SafeFileHandle h = Native.CreateFile(Util.Long(f.Path), 0x40000000, 7, IntPtr.Zero, 3, 0, IntPtr.Zero)) if (h.IsInvalid && System.Runtime.InteropServices.Marshal.GetLastWin32Error() == 32) r.Add(t); // asked for, never written to
            }
            return r;
        }
        static bool IsRunning(string name)
        {
            Process[] ps = Process.GetProcessesByName(name);
            foreach (Process p in ps) p.Dispose();
            return ps.Length > 0;
        }
        static bool IsLink(string p)
        {
            uint a = Native.GetFileAttributes(p);
            return a == 0xFFFFFFFF || (a & 0x400) != 0;
        }

        public static void Clean(Category c, ref long freed, ref int failed, Action<long> progress)
        {
            if (c.Proc != null && IsRunning(c.Proc)) { failed += c.Files.Count(f => f.On); return; }
            if (c.Bin)
            {
                if (c.BinCount > 0 && Native.SHEmptyRecycleBin(IntPtr.Zero, null, 7) == 0) freed += c.BinSize;
                return;
            }
            foreach (FileItem f in c.Files)
            {
                if (!f.On) continue;
                string p = Util.Long(f.Path);
                uint a = Native.GetFileAttributes(p);
                if (a == 0xFFFFFFFF) continue;
                if ((a & 1) != 0) Native.SetFileAttributes(p, 0x80);
                if (Native.DeleteFile(p)) { freed += f.Size; progress(freed); } else failed++;
            }
            if (!c.PruneDirs) return;
            DateTime limit = DateTime.UtcNow.AddHours(-c.MinAgeHours);
            foreach (string root in c.Roots)
            {
                if (IsLink(root)) continue;
                List<string> dirs = new List<string>();
                Util.Walk(root, null, delegate { }, dirs.Add, CancellationToken.None);
                // Deepest first: RemoveDirectory only removes empty folders
                for (int i = dirs.Count - 1; i >= 0; i--)
                    try { if ((c.Busy == null || !c.Busy.Contains(dirs[i]) && !c.Busy.Contains(Top(c.Roots, dirs[i]) ?? "")) && Directory.GetCreationTimeUtc(dirs[i]) < limit) Native.RemoveDirectory(Util.Long(dirs[i])); } catch { }
            }
        }

        // ---- Large files ----
        public static List<FileItem> FindLarge(string root, long min, CancellationToken ct, Action<int> progress)
        {
            HashSet<string> skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            skip.Add(Env(Environment.SpecialFolder.Windows));
            skip.Add(Env(Environment.SpecialFolder.ProgramFiles));
            skip.Add(Env(Environment.SpecialFolder.ProgramFilesX86));
            skip.Add(Env(Environment.SpecialFolder.CommonApplicationData));
            List<FileItem> r = new List<FileItem>(); int n = 0;
            Util.Walk(root, delegate(string d)
            {
                if (skip.Contains(d)) return false;
                string name = Path.GetFileName(d);
                return !name.Equals("$Recycle.Bin", StringComparison.OrdinalIgnoreCase) && name != "System Volume Information" && name != "Recovery";
            }, delegate(string p, long s, DateTime w, uint a)
            {
                if ((++n & 4095) == 0) progress(n);
                // Skip system files (pagefile etc.) and cloud files that take no disk space
                if (s < min || (a & 0x4) != 0 || (a & 0x401000) != 0) return;
                r.Add(new FileItem(p, s, w, false));
            }, null, ct);
            return r.OrderByDescending(f => f.Size).Take(1000).ToList();
        }
        public static bool Recycle(IEnumerable<string> paths, IntPtr owner)
        {
            Native.FileOp op = new Native.FileOp();
            op.hwnd = owner; op.func = 3; op.from = string.Join("\0", paths) + "\0\0";
            op.flags = 0x40 | 0x10 | 0x4000; // allow undo, no confirmation, warn before a permanent delete
            return Native.SHFileOperation(ref op) == 0 && !op.aborted;
        }
    }
}
