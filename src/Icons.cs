using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Khub
{
    internal static class Icons
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern uint PrivateExtractIcons(string file, int index, int cx, int cy, IntPtr[] icons, uint[] ids, uint n, uint flags);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct FileInfoW
        {
            public IntPtr hIcon; public int iIcon; public uint attr;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string type;
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SHGetFileInfo(string path, uint attr, ref FileInfoW info, uint size, uint flags);

        static ImageSource FromHandle(IntPtr h)
        {
            if (h == IntPtr.Zero) return null;
            try { BitmapSource b = Imaging.CreateBitmapSourceFromHIcon(h, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); b.Freeze(); return b; }
            catch { return null; }
            finally { DestroyIcon(h); }
        }
        static ImageSource Extract(string file, int index)
        {
            if (!File.Exists(file)) return null;
            IntPtr[] h = new IntPtr[1]; uint[] id = new uint[1];
            uint n = PrivateExtractIcons(file, index, 48, 48, h, id, 1, 0);
            return n == 0 || n == 0xFFFFFFFF ? null : FromHandle(h[0]);
        }
        /// "C:\x\app.exe,0" biçimini ayırır.
        public static void Split(string s, out string file, out int index)
        {
            s = Environment.ExpandEnvironmentVariables((s ?? "").Trim()); index = 0;
            Match m = Regex.Match(s, @"^(.*?),\s*(-?\d+)$");
            if (m.Success) { s = m.Groups[1].Value; int.TryParse(m.Groups[2].Value, out index); }
            file = s.Trim().Trim('"');
        }

        public static ImageSource For(AppItem a)
        {
            try
            {
                if (a.Package != null) return Store(a.Location);
                string f; int i; Split(a.IconPath, out f, out i);
                ImageSource r = f == "" ? null : Extract(f, i) ?? Extract(f, 0);
                if (r != null || a.Location == null) return r;
                // Simge bildirilmemişse klasördeki en büyük programın simgesi
                foreach (FileInfo e in new DirectoryInfo(a.Location).GetFiles("*.exe").Where(x => !x.Name.StartsWith("unins", StringComparison.OrdinalIgnoreCase)).OrderByDescending(x => x.Length).Take(3))
                    if ((r = Extract(e.FullName, 0)) != null) return r;
            }
            catch { }
            return null;
        }
        static ImageSource Store(string dir)
        {
            if (dir == null) return null;
            string xml = File.ReadAllText(Path.Combine(dir, "AppxManifest.xml"));
            Match m = Regex.Match(xml, "Square44x44Logo=\"([^\"]+)\""); if (!m.Success) m = Regex.Match(xml, "<Logo>([^<]+)</Logo>");
            if (!m.Success) return null;
            string logo = Path.Combine(dir, m.Groups[1].Value), name = Path.GetFileNameWithoutExtension(logo);
            // Dosyalar "Logo.targetsize-48_altform-unplated.png" ya da "Logo.scale-200.png" gibi adlarla durur
            string best = Directory.GetFiles(Path.GetDirectoryName(logo), name + "*.png")
                .Where(f => f.IndexOf("contrast-", StringComparison.OrdinalIgnoreCase) < 0 && f.IndexOf("lightunplated", StringComparison.OrdinalIgnoreCase) < 0)
                .OrderByDescending(f => Score(Path.GetFileName(f).ToLowerInvariant())).FirstOrDefault();
            if (best == null) return null;
            BitmapImage b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.DecodePixelWidth = 48; b.UriSource = new Uri(best); b.EndInit(); b.Freeze();
            return b;
        }
        static int Score(string f)
        {
            int s = f.Contains("unplated") ? 5 : 0;
            if (f.Contains("targetsize-48")) s += 60; else if (f.Contains("targetsize-64")) s += 55; else if (f.Contains("targetsize-256")) s += 50; else if (f.Contains("scale-200")) s += 45;
            else if (f.Contains("scale-400")) s += 40; else if (f.Contains("scale-")) s += 30; else if (f.Contains("targetsize-32")) s += 25; else if (!f.Contains("targetsize")) s += 28;
            return s;
        }

        static readonly Dictionary<string, ImageSource> cache = new Dictionary<string, ImageSource>();
        /// Dosya türüne göre Windows simgesi (yalnızca arayüz iş parçacığından çağrılır).
        public static ImageSource ForFile(string path, bool dir)
        {
            string ext = dir ? "<dir>" : Path.GetExtension(path).ToLowerInvariant(); bool own = ext == ".exe" || ext == ".ico";
            string key = own ? path : ext; ImageSource r;
            if (cache.TryGetValue(key, out r)) return r;
            FileInfoW i = new FileInfoW();
            SHGetFileInfo(own ? path : dir ? "klasor" : "x" + ext, dir ? 0x10u : 0x80u, ref i, (uint)Marshal.SizeOf(i), own ? 0x100u : 0x110u);
            return cache[key] = FromHandle(i.hIcon);
        }
    }
}
