// SPDX-FileCopyrightText: 2026 Solarity AI LLC <https://solarityai.com>
// SPDX-License-Identifier: LicenseRef-Solarity-AI-Use
// HW Widget for Windows - watchdog: brings the widget back when it stopped or hung.
// --install registers the per-user scheduled task "HW Widget watchdog" (no admin), which runs "HWWidget.exe --watchdog"
// every 5 minutes. It changes nothing unless the widget should be running:
//   - the user chose Exit (the widget leaves an "exited-by-user" marker; the next start removes it), or
//   - Start with Windows is off  -> nothing happens.
// Otherwise it starts the widget when none is running, and replaces a widget whose heartbeat (the "heartbeat" file,
// rewritten every 20 s by the UI thread while readings arrive, plus 1 beat at start and after sleep) is stale and that
// is either not responding or was already stale on the previous check. Right after sleep the heartbeat is always old,
// so one stale check alone never replaces a healthy widget.
// Actions go to watchdog.log in the settings folder. The same rules as the Claude and Codex usage widgets' watchdog.
// C# 5 only: compiled by the in-box .NET Framework compiler (csc.exe v4.x).
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security;
using System.Security.Principal;
using System.Text;
using System.Threading;

namespace HwWidget
{
    // Decides when the UI thread writes the watchdog heartbeat: once at start, once after sleep/wake, and then every
    // 20 s only while fresh readings arrive. Pure and clock-injected so the self-test verifies it without waiting.
    internal sealed class BeatTracker
    {
        public const double IntervalSeconds = 20;
        public const double SleepGapSeconds = 60;
        DateTime lastBeatUtc = DateTime.MinValue;
        DateTime lastSampleUtc = DateTime.MinValue;
        DateTime lastTickUtc = DateTime.MinValue;
        volatile bool woke;

        // Records the UTC time of a reading that just arrived on the UI thread.
        public void RecordSample(DateTime takenUtc) { lastSampleUtc = takenUtc; }

        // Marks a resume from sleep so a slow first reading after sleep gets 1 grace beat instead of a restart.
        public void OnResume() { woke = true; }

        // True when the UI thread should write Watchdog.Beat() at nowUtc.
        public bool ShouldBeat(DateTime nowUtc, int sampleIntervalSec)
        {
            bool first = lastTickUtc == DateTime.MinValue;
            bool sleepGap = !first && (nowUtc - lastTickUtc).TotalSeconds >= SleepGapSeconds;
            lastTickUtc = nowUtc;
            bool grace = first || sleepGap || woke;
            woke = false;
            if (grace)
            {
                lastBeatUtc = nowUtc;
                return true;
            }
            bool due = lastBeatUtc == DateTime.MinValue || nowUtc < lastBeatUtc || (nowUtc - lastBeatUtc).TotalSeconds >= IntervalSeconds;
            if (!due || lastSampleUtc == DateTime.MinValue) return false;
            double age = (nowUtc - lastSampleUtc).TotalSeconds;
            if (age > Painter.StaleLimitSec(sampleIntervalSec) || age < -5.0) return false;
            lastBeatUtc = nowUtc;
            return true;
        }
    }

    internal static class Watchdog
    {
        public const string TaskName = "HW Widget watchdog";
        public const string MutexName = @"Local\HWWidget.Single";
        public const double StaleSeconds = 180;   // a heartbeat older than this counts as stale (the UI writes it every 20 s)
        public const int BeatTicks = 80;          // 80 UI ticks of 250 ms = 20 s
        public const long LogCap = 64 * 1024;

        static string Dir { get { return Settings.Dir; } }
        public static string HeartbeatPath { get { return Path.Combine(Dir, "heartbeat"); } }
        public static string MarkerPath { get { return Path.Combine(Dir, "exited-by-user"); } }
        static string StatePath { get { return Path.Combine(Dir, "watchdog-state"); } }
        static string LogPath { get { return Path.Combine(Dir, "watchdog.log"); } }

        // Pure decision: "none", "start" or "replace", plus whether this check saw a stale heartbeat.
        // heartbeatAge: seconds since the UI last wrote its heartbeat (double.MaxValue = no heartbeat).
        public static string Decide(bool startupOn, bool exitedByUser, bool running, double heartbeatAge, bool responding, bool wasStale, out bool stale)
        {
            stale = false;
            if (!startupOn || exitedByUser) return "none";
            if (!running) return "start";
            stale = heartbeatAge >= StaleSeconds;
            if (stale && (!responding || wasStale)) return "replace";
            return "none";
        }

        // "<pid> <UTC time>", for example "1234 2026-11-28T20:15:00Z".
        internal static string BeatText(int pid, DateTime utc)
        {
            return pid.ToString(CultureInfo.InvariantCulture) + " " + utc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
        }

        internal static bool ParseBeat(string text, out int pid, out DateTime utc)
        {
            pid = 0; utc = DateTime.MinValue;
            if (text == null) return false;
            string[] p = text.Trim().Split(' ');
            return p.Length == 2 && int.TryParse(p[0], NumberStyles.None, CultureInfo.InvariantCulture, out pid) && pid > 0 &&
                DateTime.TryParseExact(p[1], "yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out utc);
        }

        // Called by the widget's UI thread: at start, on resume from sleep, and every 20 s while readings arrive.
        public static void Beat()
        {
            try { Directory.CreateDirectory(Dir); File.WriteAllText(HeartbeatPath, BeatText(Process.GetCurrentProcess().Id, DateTime.UtcNow)); } catch { }
        }

        // The widget started: a later Exit sets the marker again.
        public static void Started() { try { File.Delete(MarkerPath); } catch { } }

        // The user chose Exit: the watchdog leaves the widget off until it is started again.
        public static void ExitedByUser() { try { Directory.CreateDirectory(Dir); File.WriteAllText(MarkerPath, "exit"); } catch { } }

        static bool Running()
        {
            Mutex m;
            if (!Mutex.TryOpenExisting(MutexName, out m)) return false;
            m.Dispose();   // never keep the handle: a killed widget's mutex must vanish for the new one
            return true;
        }

        static void Log(string line)
        {
            try { Program.AppendCapped(LogPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ", CultureInfo.InvariantCulture) + line + "\r\n", LogCap); } catch { }
        }

        // The widget process named in the heartbeat, only when it is this same exe.
        static Process WidgetFromBeat(int pid)
        {
            try
            {
                Process p = Process.GetProcessById(pid);
                if (p.Id != Process.GetCurrentProcess().Id && string.Equals(p.MainModule.FileName, SelfInstall.ExePath, StringComparison.OrdinalIgnoreCase)) return p;
                p.Dispose();
            }
            catch { }
            return null;
        }

        // --watchdog: one check, then exit.
        public static int Run()
        {
            try
            {
                bool running = Running();
                double age = double.MaxValue;
                int pid = 0;
                Process widget = null;
                string beat = null;
                try { if (File.Exists(HeartbeatPath)) beat = File.ReadAllText(HeartbeatPath); } catch { }
                DateTime at;
                if (ParseBeat(beat, out pid, out at)) age = Math.Max(0, (DateTime.UtcNow - at).TotalSeconds);
                bool responding = true;
                if (running && pid > 0)
                {
                    widget = WidgetFromBeat(pid);
                    if (widget != null) try { responding = widget.Responding; } catch { }
                }
                bool wasStale = File.Exists(StatePath);
                bool stale;
                string action = Decide(Startup.Enabled, File.Exists(MarkerPath), running, age, responding, wasStale, out stale);
                if (stale) { try { File.WriteAllText(StatePath, "stale"); } catch { } }
                else if (wasStale) { try { File.Delete(StatePath); } catch { } }
                if (action == "none") return 0;
                if (action == "replace")
                {
                    if (widget == null) { Log("the widget looks hung, but its heartbeat names no HW Widget process; left it alone"); return 0; }
                    try { widget.Kill(); widget.WaitForExit(5000); } catch { }
                    Log(string.Format(CultureInfo.InvariantCulture, "replaced a hung widget (pid {0}; heartbeat {1:0} s old, responding={2})", pid, age, responding));
                    try { File.Delete(StatePath); } catch { }
                    Thread.Sleep(800);
                }
                else Log("widget was not running; started it");
                ProcessStartInfo psi = new ProcessStartInfo(SelfInstall.ExePath);
                psi.UseShellExecute = false;
                psi.WorkingDirectory = Path.GetDirectoryName(SelfInstall.ExePath);
                Process.Start(psi).Dispose();
                return 0;
            }
            catch (Exception ex) { Log("watchdog error: " + ex.Message); return 1; }
        }

        static int Schtasks(string args)
        {
            ProcessStartInfo psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), args);
            psi.UseShellExecute = false; psi.CreateNoWindow = true;
            using (Process p = Process.Start(psi)) { p.WaitForExit(30000); return p.HasExited ? p.ExitCode : -1; }
        }

        // --install: the per-user task. A failure only means no watchdog; the install itself still succeeds.
        public static bool Register(string exe)
        {
            string xml = Path.Combine(Path.GetTempPath(), "hwwidget-watchdog-" + Process.GetCurrentProcess().Id + ".xml");
            try
            {
                File.WriteAllText(xml, TaskXml(exe, WindowsIdentity.GetCurrent().User.Value, DateTime.Now.AddMinutes(1)), Encoding.Unicode);
                return Schtasks("/Create /F /TN \"" + TaskName + "\" /XML \"" + xml + "\"") == 0;
            }
            catch { return false; }
            finally { try { File.Delete(xml); } catch { } }
        }

        // --uninstall: first, so the watchdog can't start the widget again while it is being removed.
        public static void Unregister()
        {
            try { Schtasks("/Delete /F /TN \"" + TaskName + "\""); } catch { }
        }

        // Every 5 minutes from 1 minute after install, also on battery, at most 1 run at a time, 2 minutes at most.
        internal static string TaskXml(string exe, string userSid, DateTime startLocal)
        {
            string e = SecurityElement.Escape(exe), u = SecurityElement.Escape(userSid);
            return "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
"<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n" +
"  <RegistrationInfo><Description>Restarts HW Widget if it stopped or hung (not after Exit or with Start with Windows off). Removed by Uninstall HW Widget (Windows).cmd.</Description></RegistrationInfo>\r\n" +
"  <Triggers><TimeTrigger><StartBoundary>" + startLocal.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture) + "</StartBoundary>" +
"<Repetition><Interval>PT5M</Interval><StopAtDurationEnd>false</StopAtDurationEnd></Repetition><Enabled>true</Enabled></TimeTrigger></Triggers>\r\n" +
"  <Principals><Principal id=\"Author\"><UserId>" + u + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>\r\n" +
"  <Settings>\r\n" +
"    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>\r\n" +
"    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>\r\n" +
"    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>\r\n" +
"    <StartWhenAvailable>true</StartWhenAvailable>\r\n" +
"    <AllowStartOnDemand>true</AllowStartOnDemand>\r\n" +
"    <Enabled>true</Enabled>\r\n" +
"    <Hidden>false</Hidden>\r\n" +
"    <ExecutionTimeLimit>PT2M</ExecutionTimeLimit>\r\n" +
"    <Priority>7</Priority>\r\n" +
"  </Settings>\r\n" +
"  <Actions Context=\"Author\"><Exec><Command>\"" + e + "\"</Command><Arguments>--watchdog</Arguments></Exec></Actions>\r\n" +
"</Task>\r\n";
        }
    }
}
