using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace Khub
{
    public class AppItem : Notify
    {
        public string Name { get; set; }
        public string Publisher { get; set; }
        public string Version { get; set; }
        public string Location { get; set; }
        public string Uninstall { get; set; }
        public string Package { get; set; }
        public string Kind { get { return Package != null ? L.T("k_store") : L.T("k_desktop"); } }
        public string IconPath;
        public bool Guessed;  // location was derived from the icon or uninstaller path
        public string Drive { get { return Location == null ? "" : Location.Substring(0, 2).ToUpperInvariant(); } }
        public string DriveText { get { return Location == null ? "?" : Drive; } }
        public string Where { get { return Location ?? L.T("loc_unknown"); } }
        public string Letter { get { return icon != null || string.IsNullOrEmpty(Name) ? "" : Name.Substring(0, 1).ToUpper(); } }
        System.Windows.Media.ImageSource icon;
        public System.Windows.Media.ImageSource Icon { get { return icon; } set { icon = value; Raise("Icon"); Raise("Letter"); } }
        double share; public double Share { get { return share; } set { share = value; Raise("Share"); } }
        long size;
        public long Size { get { return size; } set { size = value; Raise("Size"); Raise("SizeText"); } }
        public string SizeText { get { return size > 0 ? Util.Size(size) : "—"; } }
    }

    internal static class Apps
    {
        public static List<AppItem> List()
        {
            List<AppItem> r = Desktop();
            try { r.AddRange(Store()); } catch { }
            return r;
        }
        public static List<AppItem> Desktop()
        {
            List<AppItem> r = new List<AppItem>();
            const string key = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
            Read(r, RegistryHive.LocalMachine, RegistryView.Registry64, key);
            Read(r, RegistryHive.LocalMachine, RegistryView.Registry32, key);
            Read(r, RegistryHive.CurrentUser, RegistryView.Registry64, key);
            return r.GroupBy(a => a.Name + "|" + a.Version).Select(g => g.OrderByDescending(a => a.Location != null).First()).ToList();
        }
        static string S(RegistryKey k, string n) { return (Convert.ToString(k.GetValue(n)) ?? "").Trim(); }

        static void Read(List<AppItem> r, RegistryHive hive, RegistryView view, string path)
        {
            using (RegistryKey b = RegistryKey.OpenBaseKey(hive, view))
            using (RegistryKey root = b.OpenSubKey(path))
            {
                if (root == null) return;
                foreach (string n in root.GetSubKeyNames())
                {
                    try
                    {
                        using (RegistryKey k = root.OpenSubKey(n))
                        {
                            string name = S(k, "DisplayName"), un = S(k, "UninstallString");
                            if (name == "" || un == "" || S(k, "SystemComponent") == "1" || S(k, "ParentKeyName") != "") continue;
                            long est; long.TryParse(S(k, "EstimatedSize"), out est);
                            AppItem a = new AppItem { Name = name, Publisher = S(k, "Publisher"), Version = S(k, "DisplayVersion"), Uninstall = un, Size = est * 1024 };
                            a.IconPath = S(k, "DisplayIcon"); a.Location = Usable(S(k, "InstallLocation").Trim('"'));
                            if (a.Location == null) { a.Location = Guess(a.IconPath, un); a.Guessed = a.Location != null; }
                            r.Add(a);
                        }
                    }
                    catch { }
                }
            }
        }
        /// A generic install location (C:\, Program Files...) would give a wrong size, so ignore it.
        static string Usable(string p)
        {
            try
            {
                if (p == "" || !Path.IsPathRooted(p)) return null;
                p = Path.GetFullPath(p).TrimEnd('\\');
                if (p.Length < 4 || !Directory.Exists(p)) return null;
                foreach (Environment.SpecialFolder f in new Environment.SpecialFolder[] { Environment.SpecialFolder.Windows, Environment.SpecialFolder.System,
                    Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.UserProfile,
                    Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.CommonApplicationData })
                {
                    string s = Environment.GetFolderPath(f);
                    if (s.Equals(p, StringComparison.OrdinalIgnoreCase) || s.StartsWith(p + "\\", StringComparison.OrdinalIgnoreCase)) return null;
                }
                return p;
            }
            catch { return null; }
        }
        static string Guess(string icon, string uninstall)
        {
            string f, args; int i; Icons.Split(icon, out f, out i);
            string r = FolderOf(f); if (r != null || uninstall.Contains("steam://")) return r;
            Split(uninstall, out f, out args); return FolderOf(f);
        }
        static string FolderOf(string file)
        {
            try
            {
                if (file == "" || !Path.IsPathRooted(file) || !File.Exists(file)) return null;
                string d = Path.GetDirectoryName(file);
                if (d.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase)) return null;
                foreach (string bad in new string[] { "\\Package Cache\\", "InstallShield Installation Information", "\\Common Files\\" })
                    if (d.IndexOf(bad, StringComparison.OrdinalIgnoreCase) >= 0) return null;
                return Usable(d);
            }
            catch { return null; }
        }
        public static void LoadIcons(List<AppItem> apps, CancellationToken ct)
        {
            foreach (AppItem a in apps) { if (ct.IsCancellationRequested) return; System.Windows.Media.ImageSource i = Icons.For(a); if (i != null) a.Icon = i; }
        }
        static IEnumerable<AppItem> Store()
        {
            string o = PowerShell("[Console]::OutputEncoding=[Text.Encoding]::UTF8; $s=@{}; Get-StartApps | % { $i=$_.AppID.IndexOf('!'); if($i -gt 0){ $s[$_.AppID.Substring(0,$i)]=$_.Name } }; " +
                "Get-AppxPackage | ? { -not $_.IsFramework -and -not $_.NonRemovable -and $_.SignatureKind -ne 'System' -and $s[$_.PackageFamilyName] } | " +
                "% { $_.PackageFullName + '|' + $s[$_.PackageFamilyName] + '|' + $_.Version + '|' + $_.InstallLocation + '|' + $_.Publisher }");
            List<AppItem> r = new List<AppItem>();
            foreach (string line in o.Split('\n'))
            {
                string[] p = line.Trim().Split('|');
                if (p.Length < 5) continue;
                Match m = Regex.Match(p[4], "O=\"?([^\",]+)");
                if (!m.Success) m = Regex.Match(p[4], "CN=\"?([^\",]+)");
                r.Add(new AppItem { Package = p[0], Name = p[1], Version = p[2], Location = p[3] == "" ? null : p[3], Publisher = m.Groups[1].Value });
            }
            return r;
        }
        static string PowerShell(string cmd)
        {
            ProcessStartInfo si = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                "-NoProfile -NonInteractive -Command \"" + cmd + "\"");
            si.UseShellExecute = false; si.CreateNoWindow = true; si.RedirectStandardOutput = true; si.StandardOutputEncoding = Encoding.UTF8;
            using (Process p = Process.Start(si)) { string o = p.StandardOutput.ReadToEnd(); p.WaitForExit(); return o; }
        }

        public static void Measure(List<AppItem> apps, CancellationToken ct)
        {
            try
            {
                Parallel.ForEach(apps.Where(a => a.Location != null && (!a.Guessed || a.Size == 0)), new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = ct }, a =>
                {
                    long s = Util.DirSize(a.Location, ct);
                    if (s > 0 && !ct.IsCancellationRequested) a.Size = s;
                });
            }
            catch (OperationCanceledException) { }
        }

        /// Starts the app's own uninstaller and waits for it.
        public static void Remove(AppItem a)
        {
            if (a.Package != null)
            {
                if (!Regex.IsMatch(a.Package, @"^[\w\.\-~]+$")) throw new InvalidOperationException(a.Package);
                PowerShell("Remove-AppxPackage -Package '" + a.Package + "'");
                return;
            }
            string exe, args; Split(a.Uninstall, out exe, out args);
            if (Path.GetFileNameWithoutExtension(exe).Equals("msiexec", StringComparison.OrdinalIgnoreCase))
                args = Regex.Replace(args, @"/I\s*\{", "/X{", RegexOptions.IgnoreCase);
            using (Process p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true }))
                if (p != null) p.WaitForExit();
        }
        public static void Split(string cmd, out string exe, out string args)
        {
            cmd = Environment.ExpandEnvironmentVariables(cmd.Trim());
            if (cmd.StartsWith("\""))
            {
                int e = cmd.IndexOf('"', 1); if (e < 0) e = cmd.Length;
                exe = cmd.Substring(1, e - 1); args = e < cmd.Length ? cmd.Substring(e + 1).Trim() : ""; return;
            }
            // Unquoted paths with spaces: find the first .exe that really exists
            foreach (Match m in Regex.Matches(cmd, @"\.exe(?=\s|$)", RegexOptions.IgnoreCase))
            {
                string c = cmd.Substring(0, m.Index + 4);
                if (File.Exists(c)) { exe = c; args = cmd.Substring(m.Index + 4).Trim(); return; }
            }
            int i = cmd.IndexOf(' ');
            exe = i < 0 ? cmd : cmd.Substring(0, i); args = i < 0 ? "" : cmd.Substring(i + 1).Trim();
        }
    }
}
