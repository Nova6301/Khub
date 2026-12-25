using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Khub
{
    /// With a moving wallpaper (Wallpaper Engine and others) nothing drawn into the picture would be seen. Then the panels are a still, see-through
    /// window between that wallpaper and the icons. It has a thread of its own that does nothing but wait, because Explorer shares its input with it.
    internal static class DeskLayer
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowExW(IntPtr p, IntPtr a, string c, string t);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint c);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint p);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassNameW(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out R4 r);
        [DllImport("user32.dll")] static extern int MapWindowPoints(IntPtr a, IntPtr b, ref R4 r, int n);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int g, uint f);
        [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint f);
        [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr c);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeoutW(IntPtr h, uint m, IntPtr w, IntPtr l, uint f, uint t, out IntPtr r);
        [StructLayout(LayoutKind.Sequential)] struct R4 { public int L, T, R, B; } [StructLayout(LayoutKind.Sequential)] struct Pt { public int X, Y; }

        // DirectComposition, the way moving wallpapers draw as well. Windows does not show the older kind of see-through window at this place.
        [DllImport("d3d11.dll")] static extern int D3D11CreateDevice(IntPtr a, int type, IntPtr s, uint flags, IntPtr levels, uint n, uint sdk, out IntPtr dev, out int level, out IntPtr ctx);
        [DllImport("dcomp.dll")] static extern int DCompositionCreateDevice(IntPtr dxgi, ref Guid iid, out IntPtr dev);
        [StructLayout(LayoutKind.Sequential)] struct Box { public uint L, T, F, R, B, K; }
        delegate int DVoid(IntPtr t); delegate int DSet(IntPtr t, IntPtr a); delegate int DGet(IntPtr t, out IntPtr r); delegate int DTarget(IntPtr t, IntPtr h, int top, out IntPtr r); delegate int DSurface(IntPtr t, uint w, uint h, int format, int alpha, out IntPtr r); delegate int DBegin(IntPtr t, IntPtr rect, ref Guid g, out IntPtr o, out Pt at); delegate void DUpdate(IntPtr t, IntPtr res, uint sub, ref Box b, IntPtr data, uint row, uint depth);
        static T Call<T>(IntPtr o, int i) { return (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(o), i * IntPtr.Size), typeof(T)); }
        static IntPtr dev, ctx, comp; // drawn by the processor: one still picture does not need the graphics card's driver in memory
        static void Device()
        {
            if (comp != IntPtr.Zero) return; int l; IntPtr dx; Marshal.ThrowExceptionForHR(D3D11CreateDevice(IntPtr.Zero, 5, IntPtr.Zero, 0x20, IntPtr.Zero, 0, 7, out dev, out l, out ctx)); Guid a = new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c"), b = new Guid("C37EA93A-E7AA-450D-B16F-9746CB0407F3"); Marshal.ThrowExceptionForHR(Marshal.QueryInterface(dev, ref a, out dx)); try { Marshal.ThrowExceptionForHR(DCompositionCreateDevice(dx, ref b, out comp)); } finally { Marshal.Release(dx); }
        }
        /// Hands the picture to Windows, which keeps it on the window from then on
        static void Paint(Pane p, BitmapSource b)
        {
            Device(); int w = b.PixelWidth, h = b.PixelHeight; IntPtr surface, tex; Pt at; Marshal.ThrowExceptionForHR(Call<DTarget>(comp, 6)(comp, p.Handle, 1, out p.Target)); Marshal.ThrowExceptionForHR(Call<DGet>(comp, 7)(comp, out p.Visual)); Marshal.ThrowExceptionForHR(Call<DSurface>(comp, 8)(comp, (uint)w, (uint)h, 87, 1, out surface));
            try
            {
                Guid t = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c"); Marshal.ThrowExceptionForHR(Call<DBegin>(surface, 3)(surface, IntPtr.Zero, ref t, out tex, out at)); IntPtr mem = Marshal.AllocHGlobal(w * h * 4);
                try { b.CopyPixels(Int32Rect.Empty, mem, w * h * 4, w * 4); Box x = new Box { L = (uint)at.X, T = (uint)at.Y, R = (uint)(at.X + w), B = (uint)(at.Y + h), K = 1 }; Call<DUpdate>(ctx, 48)(ctx, tex, 0, ref x, mem, (uint)(w * 4), 0); } finally { Marshal.FreeHGlobal(mem); Marshal.Release(tex); Marshal.ThrowExceptionForHR(Call<DVoid>(surface, 4)(surface)); }
                Marshal.ThrowExceptionForHR(Call<DSet>(p.Visual, 15)(p.Visual, surface)); Marshal.ThrowExceptionForHR(Call<DSet>(p.Target, 3)(p.Target, p.Visual)); Marshal.ThrowExceptionForHR(Call<DVoid>(comp, 3)(comp));
            }
            finally { Marshal.Release(surface); }
        }
        static void Reset() { foreach (IntPtr i in new[] { comp, ctx, dev }) if (i != IntPtr.Zero) Marshal.Release(i); comp = ctx = dev = IntPtr.Zero; }

        static string Class(IntPtr h) { StringBuilder s = new StringBuilder(120); GetClassNameW(h, s, 120); return s.ToString(); }
        static uint Owner(IntPtr h) { uint p; GetWindowThreadProcessId(h, out p); return p; }
        /// The window that carries moving wallpapers: inside Progman since Windows 11 24H2, before that next to the one with the icons
        static IntPtr Host()
        {
            IntPtr g = FindWindowExW(IntPtr.Zero, IntPtr.Zero, "Progman", null); for (IntPtr w = IntPtr.Zero; (w = FindWindowExW(g, w, "WorkerW", null)) != IntPtr.Zero; ) if (IsWindowVisible(w)) return w;
            bool icons = false; for (IntPtr w = GetWindow(g, 0); w != IntPtr.Zero; w = GetWindow(w, 2)) { string c = Class(w); if (c != "WorkerW" && c != "Progman") continue; if (FindWindowExW(w, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero) icons = true; else if (icons && c == "WorkerW" && IsWindowVisible(w)) return w; } return IntPtr.Zero;
        }
        static List<IntPtr> Moving(IntPtr host) { List<IntPtr> l = new List<IntPtr>(); if (host == IntPtr.Zero) return l; uint me = (uint)Process.GetCurrentProcess().Id, shell = Owner(host); for (IntPtr c = GetWindow(host, 5); c != IntPtr.Zero; c = GetWindow(c, 2)) { uint p = Owner(c); if (p != me && p != shell && IsWindowVisible(c)) l.Add(c); } return l; }
        /// Another program shows a wallpaper on this screen. Screen coordinates.
        public static bool Live(Rect screen) { return Over(screen).Count > 0; }
        static List<IntPtr> Over(Rect s) { return Moving(Host()).Where(h => { R4 r; if (!GetWindowRect(h, out r) || r.R <= r.L || r.B <= r.T) return false; Rect a = Rect.Intersect(new Rect(r.L, r.T, r.R - r.L, r.B - r.T), s); return !a.IsEmpty && a.Width * a.Height > s.Width * s.Height * .5; }).ToList(); }
        /// What it shows at this moment. A screen that cannot be read takes the picture of a copy on another screen; null when there is none.
        public static BitmapSource Now(Rect screen)
        {
            foreach (IntPtr h in Over(screen).Concat(Moving(Host()).Where(x => Class(x) == "WPECloneView")).Distinct())
            {
                R4 r; if (!GetWindowRect(h, out r)) continue; int w = r.R - r.L, g = r.B - r.T; if (w < 50 || g < 50 || w > 20000 || g > 20000) continue;
                using (System.Drawing.Bitmap b = new System.Drawing.Bitmap(w, g, System.Drawing.Imaging.PixelFormat.Format32bppRgb))
                {
                    using (System.Drawing.Graphics x = System.Drawing.Graphics.FromImage(b)) { IntPtr dc = x.GetHdc(); try { if (!PrintWindow(h, dc, 2)) continue; } finally { x.ReleaseHdc(dc); } }
                    bool any = false; for (int i = 1; i < 20 && !any; i++) for (int k = 1; k < 20; k++) { System.Drawing.Color c = b.GetPixel(w * i / 20, g * k / 20); if (c.R + c.G + c.B > 12) { any = true; break; } } if (!any) continue;
                    System.Drawing.Imaging.BitmapData d = b.LockBits(new System.Drawing.Rectangle(0, 0, w, g), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppRgb); try { BitmapSource s = BitmapSource.Create(w, g, 96, 96, PixelFormats.Bgr32, null, d.Scan0, d.Stride * g, d.Stride); s.Freeze(); return s; } finally { b.UnlockBits(d); }
                }
            }
            return null;
        }

        // ---------- what is shown ----------
        class Sheet { public string Monitor, File; public Rect At; public Pane Pane; }
        class Pane : System.Windows.Forms.NativeWindow { public IntPtr Host, Target, Visual; public void Gone() { if (Handle != IntPtr.Zero) DestroyHandle(); foreach (IntPtr i in new[] { Visual, Target }) if (i != IntPtr.Zero) Marshal.Release(i); Visual = Target = IntPtr.Zero; } protected override void WndProc(ref System.Windows.Forms.Message m) { if (m.Msg == 0x84) { m.Result = (IntPtr)(-1); return; } base.WndProc(ref m); } }
        static readonly object gate = new object(); static readonly Dictionary<string, Sheet> sheets = new Dictionary<string, Sheet>(); static Thread thread; static System.Windows.Forms.Control inbox; static int waited;
        internal static string Dir { get { return Path.Combine(Settings.Dir, "desktop", "layer"); } }
        static string Index { get { return Path.Combine(Dir, "shown.txt"); } }
        public static bool Any { get { lock (gate) return sheets.Count > 0; } }
        public static string Shown(string monitor) { lock (gate) { Sheet s; return sheets.TryGetValue(monitor, out s) ? s.File : ""; } }
        /// Panels for one screen, or none when the file is empty
        public static void Set(string monitor, Rect at, string file, bool keep = true)
        {
            lock (gate) { Sheet old; if (sheets.TryGetValue(monitor, out old)) { sheets.Remove(monitor); Close(old); } if (file != "" && File.Exists(file)) sheets[monitor] = new Sheet { Monitor = monitor, File = file, At = at }; if (keep) Save(); } if (Any) Start(); Look();
        }
        static void Save() { System.Globalization.CultureInfo c = System.Globalization.CultureInfo.InvariantCulture; Directory.CreateDirectory(Dir); File.WriteAllLines(Index, sheets.Values.Select(s => string.Join("\t", s.Monitor, s.At.X.ToString(c), s.At.Y.ToString(c), s.At.Width.ToString(c), s.At.Height.ToString(c), s.File))); }
        public static void Load()
        {
            try { if (!File.Exists(Index)) return; lock (gate) foreach (string[] p in File.ReadAllLines(Index).Select(x => x.Split('\t')).Where(x => x.Length == 6)) { double[] v = new double[4]; bool ok = true; for (int i = 0; i < 4; i++) ok &= double.TryParse(p[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v[i]); if (ok && v[2] > 0 && v[3] > 0 && p[5].StartsWith(Dir, StringComparison.OrdinalIgnoreCase) && File.Exists(p[5])) sheets[p[0]] = new Sheet { Monitor = p[0], At = new Rect(v[0], v[1], v[2], v[3]), File = p[5] }; } } catch (IOException e) { CrashLog.Write(e, "layer"); return; } catch (UnauthorizedAccessException) { return; }
            if (Any) Start();
        }
        /// As if Khub had been started again. For the tests.
        internal static void Again() { Stop(); lock (gate) sheets.Clear(); Load(); Look(); }
        static void Start()
        {
            lock (gate) { if (thread != null) return; ManualResetEvent ready = new ManualResetEvent(false); thread = new Thread(() => { SetThreadDpiAwarenessContext((IntPtr)(-4)); inbox = new System.Windows.Forms.Control(); IntPtr h = inbox.Handle; System.Windows.Forms.Timer t = new System.Windows.Forms.Timer { Interval = 2000 }; t.Tick += delegate { Tick(); }; t.Start(); ready.Set(); System.Windows.Forms.Application.Run(); }) { IsBackground = true, Name = "desktop layer" }; thread.SetApartmentState(ApartmentState.STA); thread.Start(); ready.WaitOne(5000); }
        }
        static void Look() { System.Windows.Forms.Control c = inbox; if (c != null) try { c.BeginInvoke((Action)Tick); } catch (InvalidOperationException) { } }
        static void Close(Sheet s) { Pane p = s.Pane; s.Pane = null; System.Windows.Forms.Control c = inbox; if (p != null && c != null) try { c.BeginInvoke((Action)p.Gone); } catch (InvalidOperationException) { } }
        public static void Stop() { List<Sheet> l; lock (gate) l = sheets.Values.ToList(); foreach (Sheet s in l) Close(s); }

        /// Every two seconds: is each pane still there, in the right place and above the moving wallpaper? Explorer or the other program may have been restarted.
        static void Tick()
        {
            try
            {
                List<Sheet> l; lock (gate) l = sheets.Values.ToList(); if (l.Count == 0) return; IntPtr host = Host();
                if (host == IntPtr.Zero) { if (++waited == 5) { IntPtr r, g = FindWindowExW(IntPtr.Zero, IntPtr.Zero, "Progman", null); if (g != IntPtr.Zero) SendMessageTimeoutW(g, 0x052C, (IntPtr)0xD, (IntPtr)1, 2, 1000, out r); } return; } waited = 0;
                foreach (Sheet s in l) { if (s.Pane != null && (!IsWindow(s.Pane.Handle) || s.Pane.Host != host)) { s.Pane.Gone(); s.Pane = null; } if (s.Pane == null) Open(s, host); else if (Below(s.Pane.Handle)) SetWindowPos(s.Pane.Handle, IntPtr.Zero, 0, 0, 0, 0, 0x13); }
            }
            catch (COMException e) { Failed(e); } catch (System.ComponentModel.Win32Exception e) { Failed(e); } catch (DllNotFoundException e) { Failed(e); } catch (IOException e) { Failed(e); } catch (NotSupportedException e) { Failed(e); }
        }
        /// A restarted graphics driver or Explorer can make one try fail; after five in a row it is given up until Khub starts again
        static void Failed(Exception e) { if (++failed < 5) return; CrashLog.Write(e, "layer"); lock (gate) sheets.Clear(); }
        static int failed;
        static bool Below(IntPtr h) { uint me = Owner(h); for (IntPtr c = GetWindow(h, 3); c != IntPtr.Zero; c = GetWindow(c, 3)) if (Owner(c) != me && IsWindowVisible(c)) return true; return false; }
        static void Open(Sheet s, IntPtr host)
        {
            BitmapSource b; using (FileStream f = File.OpenRead(s.File)) b = new FormatConvertedBitmap(BitmapFrame.Create(f, BitmapCreateOptions.None, BitmapCacheOption.OnLoad), PixelFormats.Pbgra32, null, 0); int w = b.PixelWidth, h = b.PixelHeight; R4 r = new R4 { L = (int)s.At.X, T = (int)s.At.Y, R = (int)s.At.Right, B = (int)s.At.Bottom }; MapWindowPoints(IntPtr.Zero, host, ref r, 2);
            Pane p = new Pane { Host = host }; p.CreateHandle(new System.Windows.Forms.CreateParams { Parent = host, X = Math.Min(r.L, r.R), Y = r.T, Width = w, Height = h, Style = unchecked((int)0x50000000), ExStyle = 0x08280020 }); // child, visible; layered without a surface of its own, never active, no mouse
            try { Paint(p, b); } catch (COMException) { p.Gone(); Reset(); throw; } SetWindowPos(p.Handle, IntPtr.Zero, 0, 0, 0, 0, 0x53); s.Pane = p; failed = 0;
        }
        /// The desktop with wallpaper, panels and icons, without the windows in front of it. For the tests.
        internal static System.Drawing.Bitmap Picture() { IntPtr g = FindWindowExW(IntPtr.Zero, IntPtr.Zero, "Progman", null); R4 r; GetWindowRect(g, out r); System.Drawing.Bitmap b = new System.Drawing.Bitmap(r.R - r.L, r.B - r.T); using (System.Drawing.Graphics x = System.Drawing.Graphics.FromImage(b)) { IntPtr dc = x.GetHdc(); try { PrintWindow(g, dc, 2); } finally { x.ReleaseHdc(dc); } } return b; }
        /// Is it really on the desktop? For the tests and after applying.
        internal static bool Up(string monitor) { lock (gate) { Sheet s; return sheets.TryGetValue(monitor, out s) && s.Pane != null && IsWindow(s.Pane.Handle) && IsWindowVisible(s.Pane.Handle) && !Below(s.Pane.Handle); } }
    }
}
