using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;

namespace Khub
{
    /// The battery of a laptop: how much it still holds compared with new
    internal class BatteryInfo
    {
        public long Design, Full, Now; public int Cycles = -1; public double Charge = double.NaN; public bool Charging, Plugged;
        /// Full charge today against the capacity it was made with
        public double Health { get { return Design > 0 && Full > 0 ? Math.Min(100, 100.0 * Full / Design) : double.NaN; } }
        public string HealthText { get { return double.IsNaN(Health) ? "—" : L.Pct(Health.ToString("0")); } }
        public int Level { get { return double.IsNaN(Health) ? 0 : Health < 50 ? 3 : Health < 70 ? 2 : 0; } }
        public string Verdict { get { return double.IsNaN(Health) ? L.T("bt_unknown") : L.T(Health >= 80 ? "bt_good" : Health >= 70 ? "bt_ok" : Health >= 50 ? "bt_worn" : "bt_bad"); } }
        static string Wh(long mwh) { return mwh > 0 ? (mwh / 1000.0).ToString("0.0") + " Wh" : "—"; }
        public List<Row> Rows()
        {
            Func<string, string, Row> r = (k, v) => new Row { Key = L.T(k), Value = v };
            List<Row> l = new List<Row> { r("bt_health", HealthText + " · " + Verdict), r("bt_charge", double.IsNaN(Charge) ? "—" : L.Pct(Charge.ToString("0")) + (Charging ? " · " + L.T("bt_charging") : Plugged ? " · " + L.T("bt_plugged") : "")), r("bt_full", Wh(Full)), r("bt_design", Wh(Design)) };
            if (Cycles >= 0) l.Add(r("bt_cycles", Cycles.ToString("N0"))); return l;
        }
    }

    /// Tells a laptop from a desktop by itself: the case type the PC reports, and a real battery
    internal static class Portable
    {
        [StructLayout(LayoutKind.Sequential)] struct PowerStatus { public byte AcLine, Flag, Percent, Saver; public int Life, Full; }
        [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out PowerStatus s);
        // Portable, laptop, notebook, hand held, docking station, sub notebook, convertible, detachable, tablet; and plain desktop cases
        static readonly int[] Mobile = { 8, 9, 10, 11, 12, 14, 30, 31, 32 }, Fixed = { 3, 4, 5, 6, 7, 13, 15, 16, 17, 23, 24, 35, 36 };
        /// A battery alone is not enough: a desktop on a USB UPS also reports one
        internal static bool IsLaptop(int[] chassis, bool battery) { return battery && (chassis.Any(Mobile.Contains) || !chassis.Any(Fixed.Contains)); }
        static bool? known;
        public static bool Laptop
        {
            get
            {
                if (known.HasValue) return known.Value; bool battery = false; PowerStatus s; if (GetSystemPowerStatus(out s)) battery = s.Flag != 128 && s.Flag != 255;
                List<int> c = new List<int>(); try { using (ManagementObjectSearcher q = new ManagementObjectSearcher("SELECT ChassisTypes FROM Win32_SystemEnclosure")) foreach (ManagementObject o in q.Get()) { ushort[] t = o["ChassisTypes"] as ushort[]; if (t != null) c.AddRange(t.Select(x => (int)x)); } } catch (ManagementException) { }
                known = IsLaptop(c.ToArray(), battery); return known.Value;
            }
        }
        static long Num(ManagementObject o, string k) { try { return Convert.ToInt64(o[k]); } catch (Exception) { return 0; } }
        static IEnumerable<ManagementObject> Wmi(string q) { try { using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\WMI", q)) return s.Get().Cast<ManagementObject>().ToList(); } catch (ManagementException) { return new ManagementObject[0]; } catch (UnauthorizedAccessException) { return new ManagementObject[0]; } }
        /// Null on a desktop. The capacities come from the battery's own chip, through Windows.
        public static BatteryInfo Battery()
        {
            if (!Laptop) return null; BatteryInfo b = new BatteryInfo();
            b.Design = Wmi("SELECT DesignedCapacity FROM BatteryStaticData").Sum(o => Num(o, "DesignedCapacity")); b.Full = Wmi("SELECT FullChargedCapacity FROM BatteryFullChargedCapacity").Sum(o => Num(o, "FullChargedCapacity"));
            List<ManagementObject> cyc = Wmi("SELECT CycleCount FROM BatteryCycleCount").ToList(); if (cyc.Count > 0) b.Cycles = (int)cyc.Max(o => Num(o, "CycleCount"));
            foreach (ManagementObject o in Wmi("SELECT RemainingCapacity,Charging,PowerOnline FROM BatteryStatus")) { b.Now += Num(o, "RemainingCapacity"); try { b.Charging |= (bool)o["Charging"]; b.Plugged |= (bool)o["PowerOnline"]; } catch (Exception) { } }
            PowerStatus s; if (GetSystemPowerStatus(out s)) { if (s.Percent <= 100) b.Charge = s.Percent; b.Plugged |= s.AcLine == 1; }
            if (b.Cycles == 0 && b.Design > 0) b.Cycles = -1; // many batteries do not count, and say 0
            return b;
        }
    }
}
