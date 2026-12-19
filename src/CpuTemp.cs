using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Khub
{
    /// Optional CPU temperature through PawnIO, a signed open source driver the user installs. Khub only reads.
    internal static class CpuTemp
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibraryEx(string f, IntPtr h, uint flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi)] static extern IntPtr GetProcAddress(IntPtr h, string n);
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentThread();
        [DllImport("kernel32.dll")] static extern UIntPtr SetThreadAffinityMask(IntPtr t, UIntPtr m);
        delegate int DOpen(out IntPtr h); delegate int DLoad(IntPtr h, byte[] b, IntPtr n); delegate int DExec(IntPtr h, [MarshalAs(UnmanagedType.LPStr)] string name, ulong[] i, IntPtr ni, ulong[] o, IntPtr no, out IntPtr ret); delegate int DClose(IntPtr h);
        // Pinned releases; the driver additionally checks the signature of the module itself
        const string Url = "https://github.com/namazso/PawnIO.Modules/releases/download/0.2.12/release_0_2_12.zip", Sha = "09698897ce19b92f1043a2e322cfcf0b1fe823e0b576971b178a65244fb0af9d";
        const string SetupUrl = "https://github.com/namazso/PawnIO.Setup/releases/download/2.2.0/PawnIO_setup.exe", SetupSha = "1f519a22e47187f70a1379a48ca604981c4fcf694f4e65b734aaa74a9fba3032";
        static IntPtr handle; static DExec exec; static bool intel, tried; static double tjMax; static readonly object gate = new object(); public static string Error;

        static string Lib { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"PawnIO\PawnIOLib.dll"); } }
        static string Dir { get { return Path.Combine(Settings.Dir, "pawnio"); } }
        static bool IsIntel { get { return (Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER") ?? "").Contains("GenuineIntel"); } }
        static string Module { get { return Path.Combine(Dir, IsIntel ? "IntelMSR.bin" : "AMDFamily17.bin"); } }
        public static bool DriverInstalled { get { return File.Exists(Lib); } }
        public static bool ModuleReady { get { return File.Exists(Module); } }
        public static bool Active { get { return handle != IntPtr.Zero; } }

        /// Installs what is missing; needs administrator rights
        public static void Install()
        {
            if (!DriverInstalled)
            {
                string dir = Path.Combine(Path.GetTempPath(), "KhubUpdate_" + Guid.NewGuid().ToString("N")), file = Path.Combine(dir, "PawnIO_setup.exe"); Directory.CreateDirectory(dir);
                try
                {
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; using (WebClient w = new WebClient()) { w.Headers[HttpRequestHeader.UserAgent] = "Khub"; w.DownloadFile(SetupUrl, file); }
                    // Keep the file open so it cannot be swapped between the check and the start
                    using (FileStream hold = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
                    {
                        using (SHA256 h = SHA256.Create()) if (BitConverter.ToString(h.ComputeHash(hold)).Replace("-", "").ToLowerInvariant() != SetupSha) throw new InvalidDataException(L.T("upd_hash"));
                        using (System.Diagnostics.Process p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file, "-install -silent") { UseShellExecute = false })) if (!p.WaitForExit(90000)) throw new TimeoutException("PawnIO_setup");
                    }
                    if (!DriverInstalled) throw new FileNotFoundException("PawnIOLib.dll");
                }
                finally { try { Directory.Delete(dir, true); } catch { } }
            }
            if (!ModuleReady) Download(); lock (gate) { tried = false; Error = null; }
        }
        public static void Download()
        {
            Directory.CreateDirectory(Dir); string zip = Path.Combine(Dir, "modules.zip");
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; using (WebClient w = new WebClient()) { w.Headers[HttpRequestHeader.UserAgent] = "Khub"; w.DownloadFile(Url, zip); }
                if (Update.Hash(zip) != Sha) throw new InvalidDataException(L.T("upd_hash"));
                using (ZipArchive z = ZipFile.OpenRead(zip)) foreach (string n in new string[] { "IntelMSR.bin", "AMDFamily17.bin" }) { ZipArchiveEntry e = z.Entries.FirstOrDefault(x => x.Name.Equals(n, StringComparison.OrdinalIgnoreCase)); if (e == null) throw new InvalidDataException(n); e.ExtractToFile(Path.Combine(Dir, n), true); }
            }
            finally { try { File.Delete(zip); } catch { } }
            lock (gate) tried = false;
        }
        static bool Open()
        {
            if (handle != IntPtr.Zero) return true; if (tried || !App.Admin || !DriverInstalled || !ModuleReady) return false; tried = true;
            try
            {
                IntPtr lib = LoadLibraryEx(Lib, IntPtr.Zero, 0x1100); if (lib == IntPtr.Zero) { Error = "PawnIOLib " + Marshal.GetLastWin32Error(); return false; }
                Func<string, Type, Delegate> f = (n, t) => Marshal.GetDelegateForFunctionPointer(GetProcAddress(lib, n), t); DOpen open = (DOpen)f("pawnio_open", typeof(DOpen)); DLoad load = (DLoad)f("pawnio_load", typeof(DLoad)); exec = (DExec)f("pawnio_execute", typeof(DExec)); DClose close = (DClose)f("pawnio_close", typeof(DClose));
                IntPtr h; int hr = open(out h); if (hr < 0) { Error = "open 0x" + hr.ToString("X8"); return false; } byte[] b = File.ReadAllBytes(Module); hr = load(h, b, new IntPtr(b.Length)); if (hr < 0) { close(h); Error = "load 0x" + hr.ToString("X8"); return false; }
                intel = IsIntel; handle = h; ulong v; if (intel) tjMax = Call("ioctl_read_msr", 0x1A2, out v) && (v >> 16 & 0xFF) > 50 ? v >> 16 & 0xFF : 100; return true;
            }
            catch (Exception e) { Error = e.Message; return false; }
        }
        static bool Call(string name, ulong reg, out ulong value) { ulong[] o = new ulong[1]; IntPtr n; int hr = exec(handle, name, new ulong[] { reg }, new IntPtr(1), o, new IntPtr(1), out n); value = o[0]; if (hr < 0) Error = name + " 0x" + hr.ToString("X8"); return hr >= 0; }
        // Intel: distance to the limit in bits 22..16. AMD Zen: bits 31..21 in steps of 0.125 degrees, with an optional offset of 49
        public static double FromIntel(ulong v, double tj) { return tj - (v >> 16 & 0x7F); }
        public static double FromAmd(ulong v) { double t = (v >> 21 & 0x7FF) * 0.125; return (v & 0x80000) != 0 || (v & 0x30000) == 0x30000 ? t - 49 : t; }

        /// Package temperature and, on Intel, the temperature of every thread's core. Empty when not available.
        public static List<double> Read()
        {
            List<double> r = new List<double>();
            lock (gate)
            {
                if (!Open()) return r; ulong v;
                if (!intel) { if (Call("ioctl_read_smn", 0x59800, out v) && v != 0) { double t = FromAmd(v); if (t > 0 && t < 130) r.Add(t); } return r; }
                if (!Call("ioctl_read_msr", 0x1B1, out v)) return r; if (v == 0) { Error = "no sensor"; return r; }/* virtual machines answer with zero */ double p = FromIntel(v, tjMax); if (p <= 0 || p > 130) return r; r.Add(p); UIntPtr old = UIntPtr.Zero;
                try { for (int i = 0; i < Math.Min(64, Environment.ProcessorCount); i++) { UIntPtr o = SetThreadAffinityMask(GetCurrentThread(), new UIntPtr(1UL << i)); if (o == UIntPtr.Zero) continue; if (old == UIntPtr.Zero) old = o; if (Call("ioctl_read_msr", 0x19C, out v) && (v & 0x80000000) != 0) r.Add(FromIntel(v, tjMax)); else r.Add(double.NaN); } }
                finally { if (old != UIntPtr.Zero) SetThreadAffinityMask(GetCurrentThread(), old); }
                return r;
            }
        }
    }
}
