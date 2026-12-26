using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Khub
{
    internal static class Native
    {
        // ---- File scanning ----
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct FindData
        {
            public uint Attr;
            public uint CreateLo, CreateHi, AccessLo, AccessHi, WriteLo, WriteHi;
            public uint SizeHi, SizeLo, Tag, Reserved1;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string Alt;
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr FindFirstFileEx(string name, int level, out FindData data, int op, IntPtr filter, int flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool FindNextFile(IntPtr h, out FindData data);
        [DllImport("kernel32.dll")] public static extern bool FindClose(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool DeleteFile(string path);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool RemoveDirectory(string path);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool SetFileAttributes(string path, uint attr);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern uint GetFileAttributes(string path);

        // ---- Recycle bin ----
        [StructLayout(LayoutKind.Sequential)]
        public struct RBInfo { public int cb; public long Size; public long Count; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern int SHQueryRecycleBin(string root, ref RBInfo info);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern int SHEmptyRecycleBin(IntPtr hwnd, string root, uint flags);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct FileOp
        {
            public IntPtr hwnd; public uint func; public string from; public string to; public ushort flags;
            public bool aborted; public IntPtr map; public string title;
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern int SHFileOperation(ref FileOp op);

        // ---- Sending input ----
        [StructLayout(LayoutKind.Sequential)]
        public struct MouseIn { public int dx, dy; public uint data, flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)]
        public struct KeyIn { public ushort vk, scan; public uint flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Explicit)]
        public struct InputUnion { [FieldOffset(0)] public MouseIn m; [FieldOffset(0)] public KeyIn k; }
        [StructLayout(LayoutKind.Sequential)]
        public struct Input { public uint type; public InputUnion u; }
        [DllImport("user32.dll", SetLastError = true)] public static extern uint SendInput(uint n, Input[] inputs, int size);
        [DllImport("user32.dll")] public static extern int GetSystemMetrics(int i);
        [StructLayout(LayoutKind.Sequential)] public struct Pt { public int X, Y; }
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out Pt p);
        [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(Pt p);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint code, uint type);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetKeyNameText(int lParam, StringBuilder sb, int size);

        // ---- Hooks and hotkeys ----
        public delegate IntPtr HookProc(int code, IntPtr w, IntPtr l);
        [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr mod, uint thread);
        [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string name);
        [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
        [StructLayout(LayoutKind.Sequential)] public struct Msg { public IntPtr h; public uint m; public IntPtr w, l; public uint t; public Pt p; }
        [DllImport("user32.dll")] public static extern int GetMessage(out Msg m, IntPtr h, uint a, uint b);
        [DllImport("user32.dll")] public static extern bool PostThreadMessage(uint tid, uint m, IntPtr w, IntPtr l);
        [StructLayout(LayoutKind.Sequential)] public struct KbHook { public uint vk, scan, flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] public struct MsHook { public Pt pt; public uint data, flags, time; public IntPtr extra; }
        [DllImport("user32.dll", SetLastError = true)] public static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("winmm.dll")] public static extern uint timeBeginPeriod(uint ms);
        [DllImport("winmm.dll")] public static extern uint timeEndPeriod(uint ms);

        // ---- System ----
        [StructLayout(LayoutKind.Sequential)]
        public struct MemStatus { public uint len, load; public ulong total, avail, totalPage, availPage, totalVirt, availVirt, ext; }
        [DllImport("kernel32.dll")] public static extern bool GlobalMemoryStatusEx(ref MemStatus m);
        [DllImport("kernel32.dll")] public static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        [DllImport("kernel32.dll")] public static extern ulong GetTickCount64();
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool AllowSetForegroundWindow(int pid);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);

        public static readonly IntPtr Magic = new IntPtr(0x4B485542); // marks input sent by Khub

        static Input Mouse(uint flags, int dx, int dy, int data)
        {
            Input i = new Input(); i.type = 0;
            i.u.m.flags = flags; i.u.m.dx = dx; i.u.m.dy = dy; i.u.m.data = unchecked((uint)data); i.u.m.extra = Magic;
            return i;
        }
        static void Send(Input i) { SendInput(1, new Input[] { i }, Marshal.SizeOf(typeof(Input))); }

        public static void MoveTo(int x, int y)
        {
            int vx = GetSystemMetrics(76), vy = GetSystemMetrics(77), vw = GetSystemMetrics(78), vh = GetSystemMetrics(79);
            x = Math.Max(vx, Math.Min(vx + vw - 1, x)); y = Math.Max(vy, Math.Min(vy + vh - 1, y));
            // Adding half a pixel avoids a 1 px rounding shift
            int ax = (int)(((x - vx) * 65536L + 32768L) / vw), ay = (int)(((y - vy) * 65536L + 32768L) / vh);
            Send(Mouse(0x0001 | 0x8000 | 0x4000, ax, ay, 0));
        }
        // Button: 0 left, 1 right, 2 middle, 3 X1, 4 X2
        public static void Button(int b, bool down)
        {
            uint f; int data = 0;
            if (b == 0) f = down ? 0x2u : 0x4u;
            else if (b == 1) f = down ? 0x8u : 0x10u;
            else if (b == 2) f = down ? 0x20u : 0x40u;
            else { f = down ? 0x80u : 0x100u; data = b - 2; }
            Send(Mouse(f, 0, 0, data));
        }
        public static void Wheel(int delta, bool horizontal) { Send(Mouse(horizontal ? 0x1000u : 0x800u, 0, 0, delta)); }
        public static void Key(int vk, int scan, bool ext, bool down)
        {
            Input i = new Input(); i.type = 1;
            i.u.k.vk = (ushort)vk; i.u.k.scan = (ushort)(scan & 0xFF); i.u.k.extra = Magic;
            uint f = down ? 0u : 2u;
            if (ext) f |= 1;
            // Games read scan codes; Pause and NumLock share one, so they go as virtual keys
            if ((scan & 0xFF) != 0 && vk != 0x13 && vk != 0x90) f |= 8;
            i.u.k.flags = f;
            Send(i);
        }
        public static void ScanOf(int vk, out int scan, out bool ext)
        {
            uint s = MapVirtualKey((uint)vk, 4);
            scan = (int)(s & 0xFF); ext = (s >> 8) == 0xE0 || (s >> 8) == 0xE1;
        }
        public static string KeyName(int vk, int scan, bool ext)
        {
            if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x6F);
            if (vk == 0x13) return "Pause";
            StringBuilder sb = new StringBuilder(64);
            GetKeyNameText(((scan & 0xFF) << 16) | (ext ? 1 << 24 : 0), sb, 64);
            return sb.Length > 0 ? sb.ToString() : "VK " + vk;
        }
        public static string KeyName(int vk) { int s; bool e; ScanOf(vk, out s, out e); return KeyName(vk, s, e); }

        static readonly uint MyPid = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
        public static bool IsMine(IntPtr h) { uint pid; GetWindowThreadProcessId(h, out pid); return pid == MyPid; }

        /// Precise wait. Returns false when cancelled.
        public static bool WaitUntil(System.Diagnostics.Stopwatch sw, double targetMs, ManualResetEvent stop)
        {
            while (true)
            {
                double left = targetMs - sw.Elapsed.TotalMilliseconds;
                if (left <= 0) return !stop.WaitOne(0);
                if (left > 2.5) { if (stop.WaitOne((int)Math.Min(left - 1.8, 1000000))) return false; }
                else Thread.SpinWait(60);
            }
        }
    }

    public class Notify : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        public void Raise(string n) { PropertyChangedEventHandler h = PropertyChanged; if (h != null) h(this, new PropertyChangedEventArgs(n)); }
    }

    internal static class Util
    {
        public static string Size(long b)
        {
            if (b < 1024) return b + " B";
            double v = b; string[] u = { "B", "KB", "MB", "GB", "TB" }; int i = 0;
            while (v >= 1024 && i < 4) { v /= 1024; i++; }
            return v.ToString(v >= 100 || i < 2 ? "0" : "0.0") + " " + u[i];
        }
        public static string Long(string p)
        {
            if (p.StartsWith(@"\\?\")) return p;
            return p.StartsWith(@"\\") ? @"\\?\UNC\" + p.Substring(2) : @"\\?\" + p;
        }
        static long Ticks(uint hi, uint lo) { return ((long)hi << 32) | lo; }

        public delegate void FileCb(string path, long size, DateTime newestUtc, uint attr);

        /// Walks a folder. Never follows junctions or symlinks.
        public static void Walk(string root, Func<string, bool> enterDir, FileCb onFile, Action<string> onDir, CancellationToken ct)
        {
            Stack<string> st = new Stack<string>(); st.Push(root.TrimEnd('\\'));
            while (st.Count > 0)
            {
                if (ct.IsCancellationRequested) return;
                string dir = st.Pop();
                Native.FindData d;
                IntPtr h = Native.FindFirstFileEx(Long(dir) + @"\*", 1, out d, 0, IntPtr.Zero, 2);
                if (h == new IntPtr(-1)) continue;
                try
                {
                    do
                    {
                        if (d.Name == "." || d.Name == "..") continue;
                        string full = dir + "\\" + d.Name;
                        // 0x400: reparse, 0x20000000: name surrogate (junction/symlink)
                        bool link = (d.Attr & 0x400) != 0 && (d.Tag & 0x20000000) != 0;
                        if ((d.Attr & 0x10) != 0)
                        {
                            if (link || (enterDir != null && !enterDir(full))) continue;
                            if (onDir != null) onDir(full);
                            st.Push(full);
                        }
                        else if (!link)
                        {
                            long t = Math.Max(Ticks(d.CreateHi, d.CreateLo), Ticks(d.WriteHi, d.WriteLo));
                            DateTime when; try { when = DateTime.FromFileTimeUtc(t); } catch { when = DateTime.UtcNow; }
                            onFile(full, Ticks(d.SizeHi, d.SizeLo), when, d.Attr);
                        }
                    } while (Native.FindNextFile(h, out d) && !ct.IsCancellationRequested);
                }
                finally { Native.FindClose(h); }
            }
        }
        public static long DirSize(string root, CancellationToken ct)
        {
            long s = 0;
            Walk(root, null, delegate(string p, long n, DateTime w, uint a) { s += n; }, null, ct);
            return s;
        }
        public static bool IsAdmin()
        {
            return new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent())
                .IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        }
    }
}
