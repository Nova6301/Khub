using System;
using System.Collections.Generic;
using System.IO;

namespace Khub
{
    static partial class Tests
    {
        /// An update that an antivirus stops must never leave the PC without Khub
        static void SafeUpdateTests(string tmp)
        {
            string dir = Path.Combine(tmp, "swap"); Directory.CreateDirectory(dir); string exe = Path.Combine(dir, "Khub.exe"), file = Path.Combine(dir, "download.exe");
            Func<string, Func<string, bool>, Exception> run = (what, opens) => { File.WriteAllText(exe, "old"); File.WriteAllText(file, "new"); try { Update.Swap(exe, file, opens); return null; } catch (Exception e) { return e; } };
            Func<bool> kept = () => File.ReadAllText(exe) == "old" && !File.Exists(exe + ".new") && !File.Exists(exe + ".old");
            Ok(run("good", p => true) == null && File.ReadAllText(exe) == "new" && File.ReadAllText(exe + ".old") == "old" && !File.Exists(exe + ".new"), "safe update: a version that opens takes its place");
            Exception b = run("refused", p => { throw new System.ComponentModel.Win32Exception(225); }); Ok(b != null && Update.Blocked(b) && kept(), "safe update: refused by an antivirus, the old version stays");
            Ok(run("exit", p => false) != null && kept(), "safe update: a version that does not open, the old one stays");
            Ok(run("gone", p => { File.Delete(p); return true; }) != null && kept(), "safe update: the new file vanishes, the old version stays");
            Ok(run("late", p => { if (p == exe) File.Delete(p); return true; }) != null && kept(), "safe update: removed after it was put in place, the old version comes back");
            Ok(Update.Blocked(new IOException("x", unchecked((int)0x800700E1))) && Update.Blocked(new Exception("y", new System.ComponentModel.Win32Exception(226))) && !Update.Blocked(new System.ComponentModel.Win32Exception(5)) && !Update.Blocked(new IOException("z")), "safe update: only an antivirus counts as one");
            string real = Path.GetFullPath("dist/Khub.exe"); if (File.Exists(real)) { string n = Path.Combine(dir, "Real.exe.new"); File.Copy(real, n); Ok(Update.Opens(n), "safe update: the real program answers --check"); }
        }
        static void DriverRankTests()
        {
            Func<string, DateTime, DriverItem> has = (v, d) => new DriverItem { Version = v, Raw = d }; Func<string, DateTime, CatalogHit> hit = (v, d) => new CatalogHit { Id = "abc", Version = v, Raw = d }; DateTime y68 = new DateTime(1968, 7, 17), y70 = new DateTime(1970, 1, 1);
            Ok(!Catalog.Worth(hit("10.1.7.4", y68), has("10.1.1.42", y70)), "drivers: Intel's name-only package of 1968 is not offered over one of 1970");
            Ok(Catalog.Worth(hit("10.1.7.4", y68), has("10.1.1.42", y68.AddDays(1))) && Catalog.Worth(hit("2.0", new DateTime(2026, 5, 1)), has("1.0", new DateTime(2024, 5, 1))) && Catalog.Worth(hit("2.0", y70), has("", y70)) && Catalog.Worth(hit("2.0", y70), has("1.0", DateTime.MinValue)) && !Catalog.Worth(hit("1.0", y70), has("1.0", y70)), "drivers: newer ones, missing ones and unknown dates are still offered");
            Ok(Catalog.Outcome(0) == DriverOutcome.Installed && Catalog.Outcome(3010) == DriverOutcome.Installed && Catalog.Outcome(1641) == DriverOutcome.Installed && Catalog.Outcome(259) == DriverOutcome.Kept && Catalog.Outcome(5) == DriverOutcome.Failed && Catalog.Outcome(-536870353) == DriverOutcome.Failed, "drivers: what pnputil's codes mean");
            Ok(Catalog.Limited("<span>Too many search requests. Please wait a few minutes and try again.</span>") && !Catalog.Limited("<span>We did not find any results</span>"), "drivers: Microsoft's search limit is not taken for \"up to date\"");
            Ok(Catalog.Queries(@"PCI\VEN_8086&DEV_7A23&SUBSYS_7E021462", "SYSTEM").Count == 1 && Catalog.Queries(@"PCI\VEN_10EC&DEV_8168&SUBSYS_7E021462", "NET").Count == 2 && Catalog.Queries(@"PCI\VEN_8086&DEV_15F3&SUBSYS_7E021462", "NET").Count == 2, "drivers: chipset parts are searched once, others also by board");
            DriverUpdate u = new DriverUpdate { Id = "catalog:abc", OldVer = "1.0" }; bool before = Catalog.WasKept("abc", "1.0"); Catalog.Keep(u); Catalog.Keep(u); Ok(!before && Catalog.WasKept("abc", "1.0") && !Catalog.WasKept("abc", "1.1") && Settings.Get("drv_kept", "") == "abc@1.0", "drivers: a package Windows left out is not offered again until the driver changes");
            InstallResult k = new InstallResult { Kept = 1 }, f = new InstallResult { Failed = 1 }; f.Why.Add("GMM: code"); string a = Drivers.Summary(k), c = Drivers.Summary(f); Ok(a == string.Format(L.T("drv_kept"), 1) && c.EndsWith("\n\nGMM: code") && Drivers.Summary(new InstallResult { Ok = 1 }).EndsWith(L.T("drv_nopoint")), "drivers: the message names what happened: " + a.Replace("\n", " "));
        }
    }
}
