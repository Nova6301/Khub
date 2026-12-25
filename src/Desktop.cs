using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Khub
{
    internal enum DeskKind { System, Program, Game, Folder, File }

    internal class DeskItem
    {
        public string Name, Title; public DeskKind Kind; public Point Pos; public ImageSource Icon; public bool Here = true; // Here: on the screen that is arranged
        public double Hue = -1, Light;
    }

    /// The desktop as Explorer shows it. Positions are pixels from the top left corner of all screens together.
    internal class DeskState
    {
        public List<DeskItem> Items = new List<DeskItem>(); public Rect Screen, Work; public double CX = 76, CY = 102, IconSize = 48; public bool Auto, Snap, Slides, Live, Guess; // Live: another program moves the wallpaper; Guess: its picture could not be read
        public Rect Abs { get { return new Rect(Screen.X + Origin.X, Screen.Y + Origin.Y, Screen.Width, Screen.Height); } }
        public Vector Origin; public ImageSource Wall, Soft; public double Accent = 215; public string Monitor = "", WallFile = ""; public int At; public List<int> PerScreen = new List<int>(); public Color Back = Colors.Black;
    }

    internal static class DeskShell
    {
        [ComImport, Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39")] class ShellWindows { }
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsDual), Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85")]
        interface IShellWindows { int Count { get; } [return: MarshalAs(UnmanagedType.IDispatch)] object Item(object i); [return: MarshalAs(UnmanagedType.IUnknown)] object NewEnum(); void Register([MarshalAs(UnmanagedType.IDispatch)] object d, int h, int c, out int k); void RegisterPending(int t, ref object l, ref object r, int c, out int k); void Revoke(int k); void OnNavigate(int k, ref object l); void OnActivated(int k, bool a); [return: MarshalAs(UnmanagedType.IDispatch)] object FindWindowSW(ref object loc, ref object root, int cls, out int hwnd, int options); }
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("6D5140C1-7436-11CE-8034-00AA006009FA")]
        interface IServiceProvider_ { [return: MarshalAs(UnmanagedType.IUnknown)] object QueryService(ref Guid service, ref Guid riid); }
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214E2-0000-0000-C000-000000000046")]
        interface IShellBrowser { void GetWindow(out IntPtr h); void Help(bool b); void InsertMenus(IntPtr a, IntPtr b); void SetMenu(IntPtr a, IntPtr b, IntPtr c); void RemoveMenus(IntPtr a); void SetStatus(IntPtr s); void Enable(bool b); void Translate(IntPtr m, ushort id); void Browse(IntPtr p, uint f); void Stream(uint m, out IntPtr s); void Control(uint id, out IntPtr h); void Send(uint id, uint m, IntPtr w, IntPtr l, out IntPtr r); [return: MarshalAs(UnmanagedType.IUnknown)] object QueryActiveShellView(); }
        [StructLayout(LayoutKind.Sequential)] struct Pt { public int X, Y; }
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("1AF3A467-214F-4298-908E-06B03E0B39F9")]
        interface IFolderView2
        {
            void GetCurrentViewMode(out uint m); void SetCurrentViewMode(uint m); void GetFolder(ref Guid g, out IntPtr p); void Item(int i, out IntPtr pidl); void ItemCount(uint f, out int n); void Items(uint f, ref Guid g, out IntPtr p); void GetSelectionMarkedItem(out int i); void GetFocusedItem(out int i); void GetItemPosition(IntPtr pidl, out Pt p); void GetSpacing(ref Pt p); void GetDefaultSpacing(out Pt p);
            [PreserveSig] int GetAutoArrange(); void SelectItem(int i, uint f); void SelectAndPositionItems(uint n, [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] IntPtr[] pidls, [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] Pt[] pts, uint f);
            void SetGroupBy(IntPtr k, bool a); void GetGroupBy(IntPtr k, out bool a); void SetViewProperty(IntPtr p, IntPtr k, IntPtr v); void GetViewProperty(IntPtr p, IntPtr k, IntPtr v); void SetTile(IntPtr p, IntPtr s); void SetTileEx(IntPtr p, IntPtr s); void SetText(int t, IntPtr s); void SetCurrentFolderFlags(uint mask, uint flags); void GetCurrentFolderFlags(out uint flags);
            void GetSortColumnCount(out int n); void SetSortColumns(IntPtr c, int n); void GetSortColumns(IntPtr c, int n); void GetItem(int i, ref Guid g, out IntPtr p); void GetVisibleItem(int i, bool b, out int r); void GetSelectedItem(int i, out int r); void GetSelection(bool b, out IntPtr p); void GetSelectionState(IntPtr p, out uint s); void InvokeVerb(IntPtr v); void SetViewModeAndIconSize(int m, int s); void GetViewModeAndIconSize(out int m, out int s);
        }
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B")] interface IImageFactory { [PreserveSig] int GetImage(Pt size, int flags, out IntPtr bmp); }
        [DllImport("shell32.dll")] static extern int SHGetNameFromIDList(IntPtr pidl, uint form, out IntPtr name);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string n, IntPtr b, ref Guid g, [MarshalAs(UnmanagedType.Interface)] out IImageFactory f);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SystemParametersInfo(uint a, uint n, System.Text.StringBuilder s, uint f);
        [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr c);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
        [StructLayout(LayoutKind.Sequential)] struct R4 { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] struct MonInfo { public int Size; public R4 Mon, Work; public uint Flags; }
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr h, ref MonInfo m);
        [ComImport, Guid("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD")] class DesktopWallpaper { }
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B")]
        interface IDesktopWallpaper { void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string m, [MarshalAs(UnmanagedType.LPWStr)] string f); [return: MarshalAs(UnmanagedType.LPWStr)] string GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string m); [return: MarshalAs(UnmanagedType.LPWStr)] string GetMonitorDevicePathAt(uint i); uint GetMonitorDevicePathCount(); void GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string m, out R4 r); void SetBack(uint c); uint GetBack(); void SetPosition(int p); int GetPosition(); void SetSlideshow(IntPtr i); IntPtr GetSlideshow(); void SetSlideshowOptions(int o, uint t); void GetSlideshowOptions(out int o, out uint t); void Advance([MarshalAs(UnmanagedType.LPWStr)] string m, int d); int GetStatus(); }
        public static void SetWall(string monitor, string file) { ((IDesktopWallpaper)new DesktopWallpaper()).SetWallpaper(monitor, file); }
        internal static string WallNow(string monitor) { return ((IDesktopWallpaper)new DesktopWallpaper()).GetWallpaper(monitor) ?? ""; }
        /// Every screen can have its own picture
        static string WallOf(R4 at, DeskState d) { try { IDesktopWallpaper w = (IDesktopWallpaper)new DesktopWallpaper(); uint n = w.GetMonitorDevicePathCount(); for (uint i = 0; i < n; i++) { string id = w.GetMonitorDevicePathAt(i); R4 r; try { w.GetMonitorRECT(id, out r); } catch (COMException) { continue; } if (r.L == at.L && r.T == at.T) { d.Monitor = id; try { d.Slides = (w.GetStatus() & 2) != 0; } catch (COMException) { } return w.GetWallpaper(id) ?? ""; } } } catch (COMException) { } catch (InvalidCastException) { } return null; }
        delegate bool MonProc(IntPtr h, IntPtr dc, IntPtr r, IntPtr p); [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonProc f, IntPtr p);
        static List<MonInfo> Screens() { List<MonInfo> l = new List<MonInfo>(); EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (h, dc, r, p) => { MonInfo m = new MonInfo { Size = Marshal.SizeOf(typeof(MonInfo)) }; if (GetMonitorInfo(h, ref m)) l.Add(m); return true; }, IntPtr.Zero); return l.OrderByDescending(m => m.Flags & 1).ThenBy(m => m.Mon.L).ThenBy(m => m.Mon.T).ToList(); }
        const uint AutoArrange = 1, SnapToGrid = 4;

        static IFolderView2 View()
        {
            object loc = 0, none = null; int h; object w = ((IShellWindows)new ShellWindows()).FindWindowSW(ref loc, ref none, 8, out h, 1); if (w == null) throw new COMException("no desktop");
            Guid top = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837"), br = typeof(IShellBrowser).GUID; return (IFolderView2)((IShellBrowser)((IServiceProvider_)w).QueryService(ref top, ref br)).QueryActiveShellView();
        }
        static string Name(IntPtr pidl, uint form) { IntPtr s; if (SHGetNameFromIDList(pidl, form, out s) != 0) return ""; try { return Marshal.PtrToStringUni(s) ?? ""; } finally { Marshal.FreeCoTaskMem(s); } }
        static void Each(IFolderView2 v, Action<IntPtr, string> f) { int n; v.ItemCount(2, out n); for (int i = 0; i < n; i++) { IntPtr p; try { v.Item(i, out p); } catch (COMException) { break; } catch (ArgumentException) { break; } if (p == IntPtr.Zero) continue; try { f(p, Name(p, 0x80028000)); } finally { Marshal.FreeCoTaskMem(p); } } }

        /// Needs a shell thread, like everything here
        public static DeskState Read(bool pictures, int screen = -1)
        {
            IntPtr old = SetThreadDpiAwarenessContext((IntPtr)(-4));
            try
            {
                DeskState d = new DeskState(); IFolderView2 v = View(); uint fl; v.GetCurrentFolderFlags(out fl); d.Auto = (fl & AutoArrange) != 0; d.Snap = (fl & SnapToGrid) != 0; int mode, size; v.GetViewModeAndIconSize(out mode, out size); if (size > 0) d.IconSize = size; Pt sp = new Pt(); v.GetSpacing(ref sp); if (sp.X > 20) { d.CX = sp.X; d.CY = sp.Y; }
                int vx = GetSystemMetrics(76), vy = GetSystemMetrics(77); List<MonInfo> mon = Screens(); if (mon.Count == 0) throw new COMException("no screen"); Func<R4, Rect> rect = r => new Rect(r.L - vx, r.T - vy, r.R - r.L, r.B - r.T);
                Each(v, (p, n) => { Pt q; v.GetItemPosition(p, out q); d.Items.Add(new DeskItem { Name = n, Title = Name(p, 0), Pos = new Point(q.X, q.Y) }); }); Func<DeskItem, Rect, bool> on = (i, r) => r.Contains(new Point(i.Pos.X + d.IconSize / 2, i.Pos.Y + d.IconSize / 2));
                // the screen with the most icons, unless one was chosen
                d.PerScreen = mon.Select(x => d.Items.Count(i => on(i, rect(x.Mon)))).ToList(); d.At = screen >= 0 && screen < mon.Count ? screen : d.PerScreen.IndexOf(d.PerScreen.Max()); MonInfo m = mon[d.At]; d.Screen = rect(m.Mon); foreach (DeskItem i in d.Items) i.Here = on(i, d.Screen); d.Work = new Rect(m.Work.L - vx, m.Work.T - vy, m.Work.R - m.Work.L, m.Work.B - m.Work.T);
                foreach (DeskItem i in d.Items) { i.Kind = KindOf(i.Name); if (pictures) { i.Icon = Picture(i.Name, 96); Colour(i); } }
                d.Origin = new Vector(vx, vy); string wf = WallOf(m.Mon, d); d.WallFile = wf ?? ""; d.Live = DeskLayer.Live(d.Abs); if (pictures) { Wallpaper(d, DeskWall.Original(d) ?? wf); if (d.Live) { BitmapSource now = DeskLayer.Now(d.Abs); if (now != null) d.Wall = now; else d.Guess = true; } DeskPaint.Prepare(d); if (d.Live) d.Soft = null; } return d;
            }
            finally { if (old != IntPtr.Zero) SetThreadDpiAwarenessContext(old); }
        }
        /// Moves icons, never files. Explorer puts an icon on the nearest free place when the grid is on.
        public static int Place(Dictionary<string, Point> to, bool auto, bool snap)
        {
            IntPtr old = SetThreadDpiAwarenessContext((IntPtr)(-4));
            try
            {
                IFolderView2 v = View(); v.SetCurrentFolderFlags(AutoArrange | SnapToGrid, snap ? SnapToGrid : 0); int off = 0;
                for (int round = 0; round < 2; round++)
                {
                    List<IntPtr> ids = new List<IntPtr>(); List<Pt> at = new List<Pt>();
                    try
                    {
                        int n; v.ItemCount(2, out n); for (int i = 0; i < n; i++) { IntPtr p; v.Item(i, out p); Point t; if (!to.TryGetValue(Name(p, 0x80028000), out t)) { Marshal.FreeCoTaskMem(p); continue; } Pt now; v.GetItemPosition(p, out now); if (round > 0 && Math.Abs(now.X - t.X) < 20 && Math.Abs(now.Y - t.Y) < 20) { Marshal.FreeCoTaskMem(p); continue; } ids.Add(p); at.Add(new Pt { X = (int)Math.Round(t.X), Y = (int)Math.Round(t.Y) }); }
                        off = ids.Count; if (ids.Count > 0) v.SelectAndPositionItems((uint)ids.Count, ids.ToArray(), at.ToArray(), 0x80);
                    }
                    finally { foreach (IntPtr p in ids) Marshal.FreeCoTaskMem(p); }
                    if (round == 0) System.Threading.Thread.Sleep(350);
                }
                if (auto) v.SetCurrentFolderFlags(AutoArrange, AutoArrange); return off;
            }
            finally { if (old != IntPtr.Zero) SetThreadDpiAwarenessContext(old); }
        }

        static readonly Regex GameAt = new Regex(@"\\(steamapps|epic games|riot games|gog galaxy\\games|gog games|xboxgames|ubisoft game launcher\\games|ea games|origin games|battle\.net games|rockstar games|games|oyunlar|minecraft( launcher)?|roblox)\\|\\\.minecraft\\", RegexOptions.IgnoreCase), GameUrl = new Regex(@"^URL=(steam://(run|rungameid)|com\.epicgames\.launcher://apps|uplay://launch|roblox)", RegexOptions.IgnoreCase | RegexOptions.Multiline), Launcher = new Regex(@"\\(steam|epicgameslauncher|galaxyclient|upc|ubisoftconnect|eadesktop|battle\.net( launcher)?|riotclientservices|xboxpcapp)\.exe$", RegexOptions.IgnoreCase);
        internal static bool GamePath(string target) { return GameAt.IsMatch(target) && !Launcher.IsMatch(target); }
        internal static DeskKind KindOf(string name)
        {
            if (name.StartsWith("::") || name == "") return DeskKind.System; string ext = Path.GetExtension(name).ToLowerInvariant();
            try
            {
                if (ext == ".lnk") { string t = Shortcut.Target(name); if (t == "") return DeskKind.Program; if (GamePath(t)) return DeskKind.Game; if (Directory.Exists(t)) return DeskKind.Folder; string x = Path.GetExtension(t).ToLowerInvariant(); return x == ".exe" || x == ".bat" || x == ".cmd" || x == ".msc" || x == "" ? DeskKind.Program : DeskKind.File; }
                if (ext == ".url") return GameUrl.IsMatch(File.ReadAllText(name)) ? DeskKind.Game : DeskKind.Program; if (Directory.Exists(name)) return DeskKind.Folder;
            }
            catch (COMException) { return DeskKind.Program; } catch (IOException) { } catch (UnauthorizedAccessException) { } catch (ArgumentException) { }
            return ext == ".exe" ? DeskKind.Program : DeskKind.File;
        }
        static ImageSource Picture(string name, int size)
        {
            IImageFactory f; Guid g = typeof(IImageFactory).GUID; IntPtr h; if (SHCreateItemFromParsingName(name, IntPtr.Zero, ref g, out f) != 0) return null;
            try { if (f.GetImage(new Pt { X = size, Y = size }, 0, out h) != 0) return null; try { BitmapSource b = Imaging.CreateBitmapSourceFromHBitmap(h, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); b.Freeze(); return Upright(b); } finally { DeleteObject(h); } } catch (COMException) { return null; } finally { Marshal.FinalReleaseComObject(f); }
        }
        /// Windows hands out the pixels with their transparency, but WPF takes them for solid ones
        static BitmapSource Upright(BitmapSource b)
        {
            int w = b.PixelWidth, h = b.PixelHeight; byte[] p = new byte[w * h * 4]; b.CopyPixels(p, w * 4, 0); bool any = false; for (int i = 3; i < p.Length; i += 4) if (p[i] != 0) { any = true; break; } if (!any) return b;
            BitmapSource r = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, p, w * 4); r.Freeze(); return r;
        }
        internal static void Hsl(double r, double g, double b, out double h, out double s, out double l) { double mx = Math.Max(r, Math.Max(g, b)), mn = Math.Min(r, Math.Min(g, b)), d = mx - mn; l = (mx + mn) / 2; s = d < 1e-6 ? 0 : d / (1 - Math.Abs(2 * l - 1)); h = d < 1e-6 ? 0 : mx == r ? ((g - b) / d + 6) % 6 : mx == g ? (b - r) / d + 2 : (r - g) / d + 4; h *= 60; }
        static void Colour(DeskItem i)
        {
            BitmapSource b = i.Icon as BitmapSource; if (b == null) return; b = new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0); int w = b.PixelWidth, h = b.PixelHeight; byte[] p = new byte[w * h * 4]; b.CopyPixels(p, w * 4, 0); double[] bins = new double[24]; double light = 0, all = 0, strong = 0;
            for (int k = 0; k < p.Length; k += 16) { double a = p[k + 3] / 255.0; if (a < .4) continue; double hh, s, l; Hsl(p[k + 2] / 255.0, p[k + 1] / 255.0, p[k] / 255.0, out hh, out s, out l); double v = s * (1 - Math.Abs(2 * l - 1)); all += a; light += l * a; strong += v; bins[(int)(hh / 15) % 24] += v; }
            if (all == 0) return; i.Light = light / all; if (strong / all < .1) return; int best = Array.IndexOf(bins, bins.Max()); i.Hue = best * 15 + 7.5;
        }
        static void Wallpaper(DeskState d, string f)
        {
            System.Text.StringBuilder s = new System.Text.StringBuilder(520); if (f == null) { SystemParametersInfo(0x73, 520, s, 0); f = s.ToString(); } if (f != "" && !File.Exists(f)) f = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Themes\TranscodedWallpaper");
            string[] c = Convert.ToString(Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Control Panel\Colors", "Background", "") ?? "").Split(' '); byte r, g, b; if (c.Length == 3 && byte.TryParse(c[0], out r) && byte.TryParse(c[1], out g) && byte.TryParse(c[2], out b)) d.Back = Color.FromRgb(r, g, b);
            if (f == "" || !File.Exists(f)) return;
            try { BitmapImage i = new BitmapImage(); using (FileStream x = File.OpenRead(f)) { i.BeginInit(); i.CacheOption = BitmapCacheOption.OnLoad; int wide = BitmapDecoder.Create(x, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0].PixelWidth, most = (int)(d.Screen.Width * 1.25); x.Position = 0; if (wide > most) i.DecodePixelWidth = most; i.StreamSource = x; i.EndInit(); } i.Freeze(); d.Wall = i; } catch (IOException) { } catch (NotSupportedException) { } catch (FileFormatException) { } catch (UnauthorizedAccessException) { } catch (COMException) { }
        }
    }

    /// What the desktop looked like before each change, so that it can be taken back
    internal static class DeskUndo
    {
        static string Dir { get { return Path.Combine(Settings.Dir, "desktop"); } }
        static List<string> Files(string ext) { return Directory.Exists(Dir) ? Directory.GetFiles(Dir, "*." + ext).OrderByDescending(x => x, StringComparer.Ordinal).ToList() : new List<string>(); }
        static string New(string ext) { Directory.CreateDirectory(Dir); return Path.Combine(Dir, DateTime.UtcNow.Ticks.ToString("D20") + "." + ext); }
        public static bool Any { get { return Files("*").Count > 0; } }
        static readonly System.Globalization.CultureInfo C = System.Globalization.CultureInfo.InvariantCulture;
        public static void Keep(DeskState d) { File.WriteAllLines(New("icons"), new[] { (d.Auto ? "1" : "0") + "\t" + (d.Snap ? "1" : "0") + "\t" + d.Monitor + "\t" + d.WallFile + "\t" + DeskLayer.Shown(d.Monitor) + "\t" + string.Join(" ", new[] { d.Abs.X, d.Abs.Y, d.Abs.Width, d.Abs.Height }.Select(v => v.ToString(C))) }.Concat(d.Items.Select(i => i.Name + "\t" + i.Pos.X.ToString(C) + "\t" + i.Pos.Y.ToString(C)))); foreach (string f in Files("icons").Skip(20)) File.Delete(f); }
        internal static string AllText() { return string.Join("\n", Files("icons").Select(f => File.ReadLines(f).FirstOrDefault() ?? "")); }
        internal static Dictionary<string, Point> Parse(string[] l, out bool auto, out bool snap)
        {
            string[] h = l.Length == 0 ? new[] { "0", "1" } : l[0].Split('\t'); auto = h[0] == "1"; snap = h.Length < 2 || h[1] == "1"; Dictionary<string, Point> r = new Dictionary<string, Point>(); double x, y;
            foreach (string[] p in l.Skip(1).Select(s => s.Split('\t'))) if (p.Length == 3 && double.TryParse(p[1], System.Globalization.NumberStyles.Float, C, out x) && double.TryParse(p[2], System.Globalization.NumberStyles.Float, C, out y)) r[p[0]] = new Point(x, y); return r;
        }
        /// Takes the newest change back. Returns how many files could not go back, or -1 when nothing was kept.
        public static int Back()
        {
            string f = Files("*").FirstOrDefault(); if (f == null) return -1; int left = 0;
            if (f.EndsWith(".files")) { left = Tidy.Undo(File.ReadAllLines(f)); File.Delete(f); return left; }
            bool a, s; string[] l = File.ReadAllLines(f); Dictionary<string, Point> to = Parse(l, out a, out s); string[] h = l.Length == 0 ? new string[0] : l[0].Split('\t'); if (h.Length >= 4 && h[2] != "") { if (h[3] != DeskWall.Present(h[2])) DeskWall.Back(h[2], h[3]); double[] v; if (h.Length == 6 && DeskWall.Four(h[5], out v)) DeskLayer.Set(h[2], new Rect(v[0], v[1], v[2], v[3]), h[4]); } DeskShell.Place(to, a, s); File.Delete(f); return 0;
        }
        public static void KeepFiles(IEnumerable<string> lines) { File.WriteAllLines(New("files"), lines); }
    }

    /// Khub draws panels into a copy of the wallpaper. The picture the user chose is kept and used as the ground every time.
    internal static class DeskWall
    {
        static string Dir { get { return Path.Combine(Settings.Dir, "desktop", "wall"); } }
        static string Key(string monitor) { using (System.Security.Cryptography.SHA256 h = System.Security.Cryptography.SHA256.Create()) return BitConverter.ToString(h.ComputeHash(System.Text.Encoding.UTF8.GetBytes(monitor)), 0, 6).Replace("-", ""); }
        internal static bool Ours(string f) { return f != "" && f.StartsWith(Dir + "\\made-", StringComparison.OrdinalIgnoreCase); }
        static string Kept(string monitor) { return Path.Combine(Dir, "own-" + Key(monitor) + ".img"); }
        static string Path_(string monitor) { string f = Path.Combine(Dir, "own-" + Key(monitor) + ".txt"); return File.Exists(f) ? File.ReadAllText(f) : ""; }
        /// The user's own picture when the present one was made by Khub, else null
        public static string Original(DeskState d) { return !Ours(d.WallFile) ? null : File.Exists(Kept(d.Monitor)) ? Kept(d.Monitor) : ""; }
        static void Keep(DeskState d)
        {
            if (Ours(d.WallFile)) return; Directory.CreateDirectory(Dir); string f = d.WallFile, k = Kept(d.Monitor); if (f == "" || !File.Exists(f)) { string t = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Themes\TranscodedWallpaper"); if (f != "" && File.Exists(t)) File.Copy(t, k, true); else if (File.Exists(k)) File.Delete(k); } else File.Copy(f, k, true); File.WriteAllText(Path.Combine(Dir, "own-" + Key(d.Monitor) + ".txt"), d.WallFile);
        }
        /// Puts the design behind the icons, or the user's own picture back when the design draws nothing
        public static void Apply(DeskState d, DeskPlan p)
        {
            if (d.Monitor == "") return; bool draws = p.Boxes.Count > 0 || p.Dim > 0;
            if (d.Live)
            {
                string l = ""; if (draws) { Directory.CreateDirectory(DeskLayer.Dir); l = Path.Combine(DeskLayer.Dir, "sheet-" + DateTime.UtcNow.Ticks.ToString("D20") + ".png"); PngBitmapEncoder x = new PngBitmapEncoder(); x.Frames.Add(BitmapFrame.Create(DeskPaint.Sheet(d, p))); using (FileStream s = File.Create(l)) x.Save(s); } DeskLayer.Set(d.Monitor, d.Abs, l); if (Ours(d.WallFile)) Back(d.Monitor, Path_(d.Monitor)); // panels drawn earlier into the still picture behind it
                string kept = DeskUndo.AllText(); foreach (string o in Directory.Exists(DeskLayer.Dir) ? Directory.GetFiles(DeskLayer.Dir, "sheet-*.png") : new string[0]) if (o != l && kept.IndexOf(o, StringComparison.OrdinalIgnoreCase) < 0 && File.GetCreationTimeUtc(o) < DateTime.UtcNow.AddMinutes(-5)) try { File.Delete(o); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                return;
            }
            DeskLayer.Set(d.Monitor, d.Abs, ""); if (p.Boxes.Count == 0 && p.Dim <= 0) { if (Ours(d.WallFile)) Back(d.Monitor, Path_(d.Monitor)); return; }
            Keep(d); string f = Path.Combine(Dir, "made-" + DateTime.UtcNow.Ticks.ToString("D20") + ".png"); PngBitmapEncoder e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(DeskPaint.Render(d, p))); using (FileStream s = File.Create(f)) e.Save(s); DeskShell.SetWall(d.Monitor, f);
            string used = DeskUndo.AllText(); foreach (string o in Directory.GetFiles(Dir, "made-*.png").Where(x => x != f && used.IndexOf(x, StringComparison.OrdinalIgnoreCase) < 0 && File.GetCreationTimeUtc(x) < DateTime.UtcNow.AddMinutes(-5))) try { File.Delete(o); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        internal static bool Four(string s, out double[] v) { v = new double[4]; string[] p = s.Split(' '); if (p.Length != 4) return false; for (int i = 0; i < 4; i++) if (!double.TryParse(p[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v[i])) return false; return v[2] > 0 && v[3] > 0; }
        internal static string Present(string monitor) { try { return DeskShell.WallNow(monitor); } catch (COMException) { return ""; } }
        /// Shows this picture again; if it is gone, the copy Khub kept
        public static void Back(string monitor, string file) { string f = file != "" && !File.Exists(file) && File.Exists(Kept(monitor)) ? Kept(monitor) : file; DeskShell.SetWall(monitor, f); }
    }

    /// Loose files on the desktop into folders by kind. Programs, shortcuts and folders stay where they are.
    internal static class Tidy
    {
        static readonly string[][] Kinds = { new[] { "td_pic", ".jpg", ".jpeg", ".png", ".gif", ".webp", ".bmp", ".heic", ".jfif", ".tif", ".tiff" }, new[] { "td_vid", ".mp4", ".mkv", ".mov", ".avi", ".webm", ".wmv", ".m4v" }, new[] { "td_doc", ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".txt", ".odt", ".ods", ".csv", ".rtf" }, new[] { "td_mus", ".mp3", ".wav", ".flac", ".m4a", ".ogg" }, new[] { "td_zip", ".zip", ".rar", ".7z", ".tar", ".gz" } };
        internal static string Folder(string file) { string e = Path.GetExtension(file).ToLowerInvariant(); string[] k = Kinds.FirstOrDefault(x => x.Skip(1).Contains(e)); return k == null ? null : L.T(k[0]); }
        /// From where to where, for every loose file directly in this folder
        public static List<KeyValuePair<string, string>> Plan(string desk)
        {
            List<KeyValuePair<string, string>> r = new List<KeyValuePair<string, string>>(); if (!Directory.Exists(desk)) return r;
            foreach (FileInfo f in new DirectoryInfo(desk).GetFiles()) { string d = Folder(f.Name); if (d == null || (f.Attributes & (FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint) & ~FileAttributes.ReparsePoint) != 0) continue; r.Add(new KeyValuePair<string, string>(f.FullName, Path.Combine(desk, d, f.Name))); } return r;
        }
        /// Never overwrites. Returns the lines for undo: "+folder" that was made, "from \t to" for every file.
        public static List<string> Move(List<KeyValuePair<string, string>> plan)
        {
            List<string> done = new List<string>(); Dictionary<string, string> links = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, string> x in plan)
            {
                string dir = Path.GetDirectoryName(x.Value); try { if (File.Exists(x.Value) || Directory.Exists(x.Value) || File.Exists(dir)) continue; if (!Directory.Exists(dir)) { Directory.CreateDirectory(dir); done.Add("+" + dir); } File.Move(x.Key, x.Value); done.Add(x.Key + "\t" + x.Value); links[x.Key] = x.Value; } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
            if (links.Count > 0) Links.Follow(links); return done;
        }
        public static int Undo(string[] lines)
        {
            int left = 0; Dictionary<string, string> links = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string[] p in lines.Where(x => !x.StartsWith("+")).Select(x => x.Split('\t')).Where(x => x.Length == 2)) try { if (!File.Exists(p[1])) continue; if (File.Exists(p[0])) { left++; continue; } File.Move(p[1], p[0]); links[p[1]] = p[0]; } catch (IOException) { left++; } catch (UnauthorizedAccessException) { left++; }
            foreach (string d in lines.Where(x => x.StartsWith("+")).Select(x => x.Substring(1))) try { if (Directory.Exists(d) && !Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d, false); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            if (links.Count > 0) Links.Follow(links); return left;
        }
    }
}
