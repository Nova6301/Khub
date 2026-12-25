using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Khub
{
    internal enum KmsKind { None, Work, Unknown, Fake }

    /// What Windows itself says about its activation. Khub only reads it, and can remove the address of a foreign server.
    internal class WinState
    {
        public bool Read, Active; public string Channel = "", Embedded = "", EmbeddedFor = ""; public long Minutes; public List<string> Hosts = new List<string>(); public bool Joined;
        const string Windows_ = "55c92734-d682-4d71-983e-d6ec3f16059f";

        // Public servers that hand out activations nobody paid for
        static readonly string[] Known = { "msguides.com", "digiboy.ir", "chinancce.com", "loli.beer", "loli.best", "03k.org", "lotro.cc", "cangshui.net", "ghpym.com", "moeclub.org", "teevee.asia", "library.hk", "bige0.com", "mc06.net", "shuax.com", "0t.net.cn", "wxlost.com", "luody.info", "xspace.in", "ddns.net", "zhuxiaole.org", "akams.cn", "kmspro.cn" };
        /// A server on this PC itself can only be a program that imitates one. A company or school server is normal, so an unknown one is only pointed out.
        internal static KmsKind Judge(string host, bool joined, string pc)
        {
            string h = (host ?? "").Trim().TrimEnd('.').ToLowerInvariant(); if (h == "") return KmsKind.None; h = Regex.Replace(h, @"^([^:]+):\d+$", "$1");
            if (h == "localhost" || h == "::1" || h == "0.0.0.0" || Regex.IsMatch(h, @"^127\.\d+\.\d+\.\d+$") || !joined && pc != "" && h == pc.ToLowerInvariant()) return KmsKind.Fake;
            if (Known.Any(k => h == k || h.EndsWith("." + k, StringComparison.Ordinal))) return KmsKind.Fake; return joined ? KmsKind.Work : KmsKind.Unknown;
        }
        public KmsKind Kind { get { return Hosts.Count == 0 ? KmsKind.None : Hosts.Max(h => Judge(h, Joined, Environment.MachineName)); } }
        public string Host { get { return Hosts.OrderByDescending(h => Judge(h, Joined, Environment.MachineName)).FirstOrDefault() ?? ""; } }

        static bool Volume(string c) { return c.IndexOf("GVLK", StringComparison.OrdinalIgnoreCase) >= 0 || c.IndexOf("KMS", StringComparison.OrdinalIgnoreCase) >= 0; }
        public string StateText { get { return !Read ? L.T("h_unknown") : L.T(Active ? "wa_on" : "wa_off"); } }
        public string TypeText { get { string c = Channel.ToUpperInvariant(); return c == "" ? "—" : L.T(c.Contains("EVAL") ? "wa_eval" : Volume(c) ? "wa_kms" : c.Contains("MAK") ? "wa_mak" : c.Contains("OEM") ? "wa_oem" : c.Contains("RETAIL") ? "wa_retail" : "wa_other"); } }
        public string UntilText { get { if (!Read || !Active && Minutes <= 0) return "—"; if (Minutes <= 0) return L.T("wa_forever"); long d = Math.Max(1, Minutes / 1440); return string.Format(L.T(Volume(Channel) ? "wa_renew" : "wa_ends"), d); } }

        internal static string Edition(string s)
        {
            Match m = Regex.Match(s ?? "", @"^(?:\[[^\]]*\]\s*)?(\w+)"); string e = m.Success ? m.Groups[1].Value : ""; string[,] n = { { "CoreSingleLanguage", "Home Single Language" }, { "CoreCountrySpecific", "Home China" }, { "CoreN", "Home N" }, { "Core", "Home" }, { "ProfessionalWorkstation", "Pro for Workstations" }, { "ProfessionalEducation", "Pro Education" }, { "ProfessionalN", "Pro N" }, { "Professional", "Pro" } };
            for (int i = 0; i < n.GetLength(0); i++) if (e == n[i, 0]) return "Windows " + n[i, 1]; return e == "" ? "Windows" : "Windows " + e;
        }
        internal static bool Key(string k) { return Regex.IsMatch(k ?? "", @"^[A-Z0-9]{5}(-[A-Z0-9]{5}){4}$"); }
        /// Only the last five characters, as Windows shows it
        internal static string Hidden(string k) { return "•••••-•••••-•••••-•••••-" + k.Substring(k.Length - 5); }

        static List<ManagementObject> Q(string q) { using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\cimv2", q)) return s.Get().Cast<ManagementObject>().ToList(); }
        static string T(ManagementBaseObject o, string p) { return (Convert.ToString(o[p]) ?? "").Trim(); }
        static List<ManagementObject> Products() { return Q("SELECT ID,ApplicationID,Description,ProductKeyChannel,LicenseStatus,GracePeriodRemaining,KeyManagementServiceMachine FROM SoftwareLicensingProduct WHERE PartialProductKey IS NOT NULL"); }
        static readonly object gate = new object();
        /// Windows answers with an empty list, and no error, when several programs ask at once. That must never be read as "not active".
        public static WinState Get() { lock (gate) { WinState w = null; for (int i = 0; i < 8; i++) { if (i > 0) System.Threading.Thread.Sleep(250 * i); w = Once(); if (w.Read) break; } return w; } }
        static WinState Once()
        {
            WinState w = new WinState(); bool found = false, service = false;
            try
            {
                foreach (ManagementObject o in Q("SELECT PartOfDomain FROM Win32_ComputerSystem")) using (o) w.Joined = T(o, "PartOfDomain") == "True"; w.Joined |= Azure();
                foreach (ManagementObject o in Products()) using (o)
                {
                    string h = T(o, "KeyManagementServiceMachine"); if (h != "") w.Hosts.Add(h); if (!T(o, "ApplicationID").Equals(Windows_, StringComparison.OrdinalIgnoreCase)) continue; found = true; if (w.Active) continue;
                    w.Active = Convert.ToInt32(o["LicenseStatus"]) == 1; w.Channel = T(o, "Description").IndexOf("EVAL", StringComparison.OrdinalIgnoreCase) >= 0 ? "EVAL" : T(o, "ProductKeyChannel"); w.Minutes = Convert.ToInt64(o["GracePeriodRemaining"]);
                }
                foreach (ManagementObject o in Q("SELECT KeyManagementServiceMachine,OA3xOriginalProductKey,OA3xOriginalProductKeyDescription FROM SoftwareLicensingService")) using (o) { service = true; string h = T(o, "KeyManagementServiceMachine"), k = T(o, "OA3xOriginalProductKey"); if (h != "") w.Hosts.Add(h); if (Key(k)) { w.Embedded = k; w.EmbeddedFor = Edition(T(o, "OA3xOriginalProductKeyDescription")); } }
                w.Hosts = w.Hosts.Distinct(StringComparer.OrdinalIgnoreCase).ToList(); w.Read = found && service;
            }
            catch (ManagementException e) { CrashLog.Write(e, "winstate"); } catch (System.Runtime.InteropServices.COMException e) { CrashLog.Write(e, "winstate"); } catch (UnauthorizedAccessException) { }
            return w;
        }
        /// Joined to a company or school account
        static bool Azure() { try { using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\CloudDomainJoin\JoinInfo")) return k != null && k.SubKeyCount > 0; } catch (System.Security.SecurityException) { return false; } }
        /// The same as "slmgr /ckms", for Windows and Office. Keys and activation are left as they are.
        public static bool ClearServer()
        {
            foreach (ManagementObject o in Products()) using (o) if (T(o, "KeyManagementServiceMachine") != "") { o.InvokeMethod("ClearKeyManagementServiceMachine", null); o.InvokeMethod("ClearKeyManagementServicePort", null); }
            foreach (ManagementObject o in Q("SELECT * FROM SoftwareLicensingService")) using (o) { o.InvokeMethod("ClearKeyManagementServiceMachine", null); o.InvokeMethod("ClearKeyManagementServicePort", null); }
            WinState now = Get(); return now.Read && now.Hosts.Count == 0;
        }
        public Finding Check()
        {
            if (!Read) return null; KmsKind k = Kind; if (k == KmsKind.Work || k == KmsKind.None) return new Finding { Level = 0, Title = L.T("wa_dr"), Text = L.T("wa_dr_ok") };
            return new Finding { Level = k == KmsKind.Fake ? 3 : 1, Title = L.T("wa_dr"), Text = string.Format(L.T(k == KmsKind.Fake ? "wa_dr_fake" : "wa_dr_unknown"), Host), Page = 3, Button = L.T("dr_go") };
        }
    }

    internal partial class MainWindow
    {
        WinState win; bool winKey;
        void InitWin()
        {
            Btn("WShow").Click += delegate { winKey = !winKey; ShowWin(win); };
            Btn("WCopy").Click += async delegate { try { Clipboard.SetDataObject(win.Embedded, true); } catch (System.Runtime.InteropServices.COMException) { return; } Btn("WCopy").Content = L.T("copied"); await Task.Delay(1500); Btn("WCopy").Content = L.T("wa_copy"); };
            Btn("WClear").Click += delegate { ClearWin(); };
        }
        async void LoadWin() { ShowWin(await Task.Run(() => WinState.Get())); }
        internal void ShowWin(WinState w)
        {
            win = w; Show_("WCard", w.Read); Txt("WState").Text = w.StateText; Txt("WType").Text = w.TypeText; Txt("WUntil").Text = w.UntilText;
            bool key = w.Embedded != ""; Show_("WKeyBox", key); Show_("WNoKey", !key); if (key) { Txt("WKey").Text = winKey ? w.Embedded : WinState.Hidden(w.Embedded); Txt("WKeyT").Text = Fmt("wa_key", w.EmbeddedFor); Txt("WKeyS").Text = L.T(w.Active ? "wa_key_s" : "wa_key_use"); Btn("WShow").Content = L.T(winKey ? "wa_hide" : "wa_show"); }
            KmsKind k = w.Kind; bool warn = k == KmsKind.Fake || k == KmsKind.Unknown; Show_("WWarn", warn); if (warn) { Txt("WWarnT").Text = L.T(k == KmsKind.Fake ? "wa_fake" : "wa_unknown"); Txt("WWarnS").Text = Fmt(k == KmsKind.Fake ? "wa_fake_s" : "wa_unknown_s", w.Host); Txt("WWarnI").Foreground = (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFromString(k == KmsKind.Fake ? "#E5675F" : "#E0A84A"); }
        }
        async void ClearWin()
        {
            if (win == null || win.Hosts.Count == 0) return; if (!App.Admin) { if (Ask(L.T("wa_admin"))) { Persist(); App.Restart(true); } return; }
            if (!Ask(Fmt("wa_ask", win.Host) + (win.Kind == KmsKind.Unknown ? "\n\n" + L.T("wa_ask_work") : ""))) return; string host = win.Host; Btn("WClear").IsEnabled = false; string error = null; bool ok = false;
            try { ok = await Task.Run(() => WinState.ClearServer()); } catch (ManagementException e) { error = e.Message; } catch (System.Runtime.InteropServices.COMException e) { error = e.Message; } catch (UnauthorizedAccessException e) { error = e.Message; } finally { Btn("WClear").IsEnabled = true; }
            ShowWin(await Task.Run(() => WinState.Get())); Warn(ok ? Fmt("wa_done", host) : L.T("wa_fail") + (error == null ? "" : "\n\n" + error));
        }
    }
}
