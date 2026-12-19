using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;

namespace Khub
{
    /// Runs the safe cleanup groups from Windows Task Scheduler, without a window.
    internal static class AutoClean
    {
        public const string TaskName = "Khub AutoClean";
        static int Schtasks(string args, out string output)
        {
            using (Process p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true })) { Task<string> e = p.StandardError.ReadToEndAsync(); output = p.StandardOutput.ReadToEnd(); output += e.Result; p.WaitForExit(); return p.ExitCode; }
        }
        /// how: 0 off, 1 daily, 2 weekly, 3 monthly
        public static string Xml(int how, string exe)
        {
            string start = DateTime.Today.AddHours(13).ToString("s"), days = string.Concat(Enumerable.Range(1, 12).Select(m => "<" + System.Globalization.CultureInfo.InvariantCulture.DateTimeFormat.GetMonthName(m) + "/>"));
            string when = how == 1 ? "<ScheduleByDay><DaysInterval>1</DaysInterval></ScheduleByDay>" : how == 2 ? "<ScheduleByWeek><DaysOfWeek><Sunday/></DaysOfWeek><WeeksInterval>1</WeeksInterval></ScheduleByWeek>" : "<ScheduleByMonth><DaysOfMonth><Day>1</Day></DaysOfMonth><Months>" + days + "</Months></ScheduleByMonth>";
            return "<?xml version=\"1.0\" encoding=\"UTF-16\"?><Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\"><RegistrationInfo><Description>Khub: scheduled cleanup</Description></RegistrationInfo><Triggers><CalendarTrigger><StartBoundary>" + start + "</StartBoundary>" + when + "</CalendarTrigger></Triggers>" +
                "<Principals><Principal id=\"Author\"><UserId>" + SecurityElement.Escape(System.Security.Principal.WindowsIdentity.GetCurrent().Name) + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals><Settings><DisallowStartIfOnBatteries>true</DisallowStartIfOnBatteries><StartWhenAvailable>true</StartWhenAvailable><ExecutionTimeLimit>PT30M</ExecutionTimeLimit><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy></Settings>" +
                "<Actions Context=\"Author\"><Exec><Command>" + SecurityElement.Escape(exe) + "</Command><Arguments>--autoclean</Arguments></Exec></Actions></Task>";
        }
        public static void Schedule(string name, int how)
        {
            string o; if (how == 0) { if (Exists(name) && Schtasks("/Delete /TN \"" + name + "\" /F", out o) != 0) throw new InvalidOperationException(o.Trim()); return; }
            string f = Path.Combine(Path.GetTempPath(), "khub-task-" + Guid.NewGuid().ToString("N") + ".xml");
            try { File.WriteAllText(f, Xml(how, Assembly.GetExecutingAssembly().Location), Encoding.Unicode); if (Schtasks("/Create /TN \"" + name + "\" /XML \"" + f + "\" /F", out o) != 0) throw new InvalidOperationException(o.Trim()); } finally { File.Delete(f); }
        }
        public static bool Exists(string name) { string o; return Schtasks("/Query /TN \"" + name + "\"", out o) == 0; }

        /// Only groups that are ticked by default and need no administrator rights; open browsers are left alone.
        public static List<Category> Groups(bool bin) { return Cleaner.Build().Where(c => c.DefaultOn && !c.NeedsAdmin && !c.Bin || bin && c.Bin).ToList(); }
        public static long Run(List<Category> list)
        {
            long freed = 0; int failed = 0; List<string> names = new List<string>();
            foreach (Category c in list) { Cleaner.Scan(c, CancellationToken.None); c.On = true; if (c.Running) continue; long before = freed; Cleaner.Clean(c, ref freed, ref failed, delegate { }); if (freed > before) names.Add(c.Title); }
            History.Add("auto", freed == 0 ? L.T("h_tidy") : string.Join(", ", names) + " · " + Util.Size(freed), ""); return freed;
        }
    }
    internal partial class MainWindow
    {
        void InitAutoClean()
        {
            ComboBox c = Cmb("PClean"); foreach (string k in new string[] { "ac_off", "ac_day", "ac_week", "ac_month" }) c.Items.Add(L.T(k)); int was = Math.Max(0, Math.Min(3, Settings.Int("autoclean", 0))); c.SelectedIndex = was; bool back = false;
            c.SelectionChanged += async delegate
            {
                if (back) return; int how = c.SelectedIndex; c.IsEnabled = false; string err = null; try { await Task.Run(() => AutoClean.Schedule(AutoClean.TaskName, how)); Settings.Set("autoclean", how); Settings.Save(); was = how; } catch (Exception e) { err = e.Message; }
                c.IsEnabled = true; if (err != null) { back = true; c.SelectedIndex = was; back = false; Warn(err); }
            };
            Switch("PCleanBin", Opt("autoclean_bin", false), v => Settings.Set("autoclean_bin", v ? 1 : 0));
        }
    }
}
