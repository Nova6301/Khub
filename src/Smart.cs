using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Khub
{
    /// The disk's own SMART log and the health percentage derived from it.
    internal class SmartInfo
    {
        public double Health = -1;                      // -1: unknown
        public List<string> Reasons = new List<string>();
        public long Temp = -1, Hours = -1, Cycles = -1, Written = -1; // Written: bytes
        public long Realloc = -1, Pending = -1, Uncorrectable = -1, Crc = -1, Wear = -1, MediaErrors = -1, Unsafe = -1, Spare = -1;
        public bool Nvme;
    }

    internal static class Smart
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[] input, int inLen, byte[] output, int outLen, out int ret, IntPtr ov);

        public static SmartInfo Read(int disk, bool nvme, bool ssd)
        {
            try
            {
                // The NVMe log is a plain query; the ATA SMART command needs read/write access (administrator)
                using (SafeFileHandle h = CreateFile(@"\\.\PhysicalDrive" + disk, nvme ? 0u : 0xC0000000u, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
                {
                    if (!h.IsInvalid) { SmartInfo r = nvme ? ReadNvme(h) : ReadAta(h, ssd); if (r != null) return r; }
                }
                if (!nvme) return null;
                using (SafeFileHandle h = CreateFile(@"\\.\PhysicalDrive" + disk, 0xC0000000u, 3, IntPtr.Zero, 3, 0, IntPtr.Zero)) return h.IsInvalid ? null : ReadNvme(h);
            }
            catch { return null; }
        }
        static void Put(byte[] b, int at, uint v) { BitConverter.GetBytes(v).CopyTo(b, at); }

        static SmartInfo ReadNvme(SafeFileHandle h)
        {
            byte[] b = new byte[8 + 40 + 512]; int n;
            Put(b, 0, 50); Put(b, 4, 0);               // StorageDeviceProtocolSpecificProperty
            Put(b, 8, 3); Put(b, 12, 2); Put(b, 16, 2); // NVMe, log page, health (02h)
            Put(b, 24, 40); Put(b, 28, 512);
            if (!DeviceIoControl(h, 0x2D1400, b, b.Length, b, b.Length, out n, IntPtr.Zero) || n < b.Length) return null;
            byte[] log = new byte[512]; Array.Copy(b, 48, log, 0, 512);
            return ParseNvme(log);
        }
        static SmartInfo ReadAta(SafeFileHandle h, bool ssd)
        {
            byte[] v = Ata(h, 0xD0), t = Ata(h, 0xD1);
            return v == null ? null : ParseAta(v, t, ssd);
        }
        static byte[] Ata(SafeFileHandle h, byte feature)
        {
            byte[] i = new byte[33], o = new byte[16 + 512]; int n; Put(i, 0, 512);
            i[4] = feature; i[5] = 1; i[6] = 1; i[7] = 0x4F; i[8] = 0xC2; i[9] = 0xA0; i[10] = 0xB0;
            if (!DeviceIoControl(h, 0x7C088, i, i.Length, o, o.Length, out n, IntPtr.Zero) || n < o.Length) return null;
            byte[] r = new byte[512]; Array.Copy(o, 16, r, 0, 512); return r;
        }

        public static SmartInfo ParseNvme(byte[] d)
        {
            if (d.All(x => x == 0)) return null;
            SmartInfo s = new SmartInfo { Nvme = true, Temp = BitConverter.ToUInt16(d, 1) - 273, Spare = d[3], Wear = d[5] };
            s.Written = (long)Math.Min((double)long.MaxValue, BitConverter.ToUInt64(d, 48) * 512000.0); // unit: 1000 blocks of 512 bytes
            s.Cycles = BitConverter.ToInt64(d, 112); s.Hours = BitConverter.ToInt64(d, 128); s.Unsafe = BitConverter.ToInt64(d, 144); s.MediaErrors = BitConverter.ToInt64(d, 160);
            double h = Math.Max(0, 100 - s.Wear);
            if (s.Wear > 0) s.Reasons.Add(string.Format(L.T("why_wear"), s.Wear));
            if (s.MediaErrors > 0) { h *= 1 - Penalty(s.MediaErrors, 1, 60); s.Reasons.Add(string.Format(L.T("why_media"), s.MediaErrors)); }
            if (d[3] < d[4]) { h = Math.Min(h, 10); s.Reasons.Add(L.T("why_spare")); }
            if ((d[0] & 0x0C) != 0) { h = Math.Min(h, 5); s.Reasons.Add(L.T("why_crit")); }
            s.Health = h; return s;
        }
        public static SmartInfo ParseAta(byte[] d, byte[] thr, bool ssd)
        {
            SmartInfo s = new SmartInfo(); Dictionary<int, long> raw = new Dictionary<int, long>(); Dictionary<int, int> val = new Dictionary<int, int>(); bool failing = false;
            Dictionary<int, int> limits = new Dictionary<int, int>();
            if (thr != null) for (int i = 2; i < 362; i += 12) if (thr[i] != 0) limits[thr[i]] = thr[i + 1];
            for (int i = 2; i < 362; i += 12)
            {
                int id = d[i]; if (id == 0) continue;
                long r = 0; for (int k = 5; k >= 0; k--) r = (r << 8) | d[i + 5 + k];
                raw[id] = r; val[id] = d[i + 3]; int lim;
                // Bit 0: failure predictor. At or below the threshold the disk considers itself failing
                if ((d[i + 1] & 1) != 0 && limits.TryGetValue(id, out lim) && lim > 0 && d[i + 3] <= lim) failing = true;
            }
            if (raw.Count == 0) return null;
            Func<int, long> get = id => { long r; return raw.TryGetValue(id, out r) ? r : -1; };
            // Some vendors put other counters in the high bytes; the low 32 bits (8 for temperature) matter
            Func<int, long> low = id => { long r = get(id); return r < 0 ? -1 : r & 0xFFFFFFFF; };
            s.Realloc = low(5); s.Pending = low(197); s.Uncorrectable = low(198); s.Crc = low(199); s.Hours = low(9); s.Cycles = low(12);
            long t = get(194) >= 0 ? get(194) : get(190); if (t >= 0) s.Temp = t & 0xFF;
            if (get(241) > 0 && ssd && get(241) < 1L << 40) s.Written = get(241) * 512;

            double h = 100;
            if (ssd)
                foreach (int id in new int[] { 231, 233, 202, 177, 173, 169 })
                { int v; if (val.TryGetValue(id, out v) && v > 0 && v <= 100) { h = v; s.Wear = 100 - v; if (v < 100) s.Reasons.Add(string.Format(L.T("why_wear"), 100 - v)); break; } }
            if (s.Realloc > 0) { h *= 1 - Penalty(s.Realloc, ssd ? 0.2 : 0.6, 60); s.Reasons.Add(string.Format(L.T("why_realloc"), s.Realloc)); }
            long bad = Math.Max(s.Pending, s.Uncorrectable); // the same sectors appear in both counters
            if (bad > 0) { h *= 1 - Penalty(bad, 1.2, 70); s.Reasons.Add(string.Format(L.T("why_pending"), bad)); }
            if (!ssd && low(10) > 0) { h *= 1 - Penalty(low(10) & 0xFFFF, 3, 40); s.Reasons.Add(L.T("why_spin")); }
            if (failing) { h = Math.Min(h, 10); s.Reasons.Add(L.T("why_thr")); }
            s.Health = h; return s;
        }
        static double Penalty(long count, double each, double max) { return Math.Min(max, 1 + count * each) / 100; }
    }
}
