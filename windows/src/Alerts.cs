// SPDX-FileCopyrightText: 2026 Solarity AI LLC <https://solarityai.com>
// SPDX-License-Identifier: LicenseRef-Solarity-AI-Use
// HW Widget for Windows - alerts: a Windows notification when CPU, memory or temperature stays too high, and snooze.
// The notification goes through Windows PowerShell's registered app id, as the Claude and Codex usage widgets do, so
// nothing has to be registered. The WinRT types are loaded by name, so the in-box compiler needs no extra references.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Security;

namespace HwWidget
{
    internal sealed class Alert
    {
        public string Key, Title, Text;
        public string[] Covers;   // every threshold key this alert stands for (the lower ones are marked done with it)
    }

    // Decides which alerts are due. Pure apart from its own state, with the clock passed in, so the self-test drives it.
    internal sealed class AlertTracker
    {
        public const long HoldMs = 60 * 1000;          // the value must stay at or above the threshold this long
        public const long CooldownMs = 30 * 60 * 1000; // the same alert at most every 30 minutes
        public const long RetryMs = 15 * 60 * 1000;    // Windows refused the notification: try again in 15 minutes
        public const double Rearm = 5;                 // re-armed once the value drops 5 % (or 5 °C) under the threshold

        readonly Dictionary<string, long> aboveSince = new Dictionary<string, long>();
        readonly Dictionary<string, long> sentAt = new Dictionary<string, long>();
        readonly Dictionary<string, long> retryAt = new Dictionary<string, long>();
        readonly HashSet<string> fired = new HashSet<string>();   // shown and not yet re-armed

        // cpu and ram in %, temp in °C (NaN = unknown, which never alerts); tempLabel is "CPU temperature" or "GPU temperature".
        public List<Alert> Due(double cpu, double ram, double tempC, string tempLabel, Settings cfg, long nowMs)
        {
            List<Alert> due = new List<Alert>();
            Track("cpu", cpu, cfg.AlertAt, nowMs, due, delegate(int t, double v)
            {
                return new string[] { "HW Widget: CPU at " + Fmt.Pct(v), "Above " + t + "% for over 1 minute. Open Task Manager to see which app is using it." };
            });
            Track("ram", ram, cfg.AlertAt, nowMs, due, delegate(int t, double v)
            {
                return new string[] { "HW Widget: memory at " + Fmt.Pct(v) + " used", "Above " + t + "% for over 1 minute. Closing apps you don't need frees it." };
            });
            Track("temp", tempC, cfg.AlertTempC, nowMs, due, delegate(int t, double v)
            {
                return new string[] { "HW Widget: " + tempLabel + " " + Fmt.TempLong(v, cfg.Fahrenheit), "Above " + Fmt.TempLong(t, cfg.Fahrenheit) + " for over 1 minute." };
            });
            if (!cfg.Alerts || Alerts.Snoozed(cfg, nowMs / 1000)) return new List<Alert>();   // due alerts wait until the snooze ends
            return due;
        }

        void Track(string metric, double v, int[] thresholds, long now, List<Alert> due, Func<int, double, string[]> words)
        {
            Alert best = null; int bestT = int.MinValue;
            List<string> covered = new List<string>();
            foreach (int t in thresholds)
            {
                string key = metric + ":" + t;
                double shown = double.IsNaN(v) ? double.NaN : Math.Round(v, MidpointRounding.AwayFromZero);
                if (double.IsNaN(shown) || shown < t)
                {
                    aboveSince.Remove(key);
                    if (!double.IsNaN(shown) && shown <= t - Rearm) fired.Remove(key);
                    continue;
                }
                long since;
                if (!aboveSince.TryGetValue(key, out since)) { aboveSince[key] = now; since = now; }
                if (now - since < HoldMs || fired.Contains(key)) continue;
                long last;
                if (sentAt.TryGetValue(key, out last) && now - last < CooldownMs) continue;
                long retry;
                if (retryAt.TryGetValue(key, out retry) && now < retry) continue;
                covered.Add(key);
                if (t > bestT)
                {
                    string[] w = words(t, v);
                    best = new Alert(); best.Key = key; best.Title = w[0]; best.Text = w[1]; bestT = t;
                }
            }
            if (best == null) return;
            best.Covers = covered.ToArray();
            due.Add(best);
        }

        public void Shown(Alert a, long nowMs)
        {
            foreach (string k in a.Covers) { sentAt[k] = nowMs; fired.Add(k); retryAt.Remove(k); }
        }

        public void Failed(Alert a, long nowMs)
        {
            foreach (string k in a.Covers) retryAt[k] = nowMs + RetryMs;
        }
    }

    internal static class Alerts
    {
        public static readonly int[] UsageChoices = { 75, 90, 95 };
        public static readonly int[] TempChoices = { 80, 90, 95 };
        public const long MaxSnoozeSec = 2 * 86400;   // the longest choice is under 1.5 days away; anything later is damage

        public static long UnixSec(DateTime utc) { return (long)(utc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds; }

        public static bool Snoozed(Settings s, long nowSec)
        {
            return s.SnoozeUntil > nowSec && s.SnoozeUntil <= nowSec + MaxSnoozeSec;
        }

        // When a snooze ends: "1h", "morning" (08:00 local, tomorrow unless it is still before 05:00) or "off" (0).
        public static long SnoozeUntil(string choice, DateTime nowLocal)
        {
            if (choice == "1h") return UnixSec(nowLocal.ToUniversalTime()) + 3600;
            if (choice == "morning")
            {
                DateTime day = nowLocal.Hour < 5 ? nowLocal.Date : nowLocal.Date.AddDays(1);
                return UnixSec(DateTime.SpecifyKind(day.AddHours(8), DateTimeKind.Local).ToUniversalTime());
            }
            return 0;
        }

        // "today 21:30", "tomorrow 08:00", "Wed 19:00" (24-hour).
        public static string FormatSnoozeEnd(long unixSec, DateTime nowLocal)
        {
            DateTime l = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(unixSec).ToLocalTime();
            string hm = l.ToString("HH:mm", CultureInfo.InvariantCulture);
            if (l.Date == nowLocal.Date) return "today " + hm;
            if (l.Date == nowLocal.Date.AddDays(1)) return "tomorrow " + hm;
            return l.ToString("ddd HH:mm", CultureInfo.InvariantCulture);
        }

        // The Alerts menu's title: "Alerts: on (90%, 90°C)", "Alerts: on" with no threshold, "Alerts: off".
        public static string MenuTitle(Settings s)
        {
            if (!s.Alerts) return "Alerts: off";
            List<string> parts = new List<string>();
            foreach (int t in Ascending(s.AlertAt)) parts.Add(t + "%");
            foreach (int t in Ascending(s.AlertTempC)) parts.Add(Fmt.TempLong(t, s.Fahrenheit));
            return parts.Count == 0 ? "Alerts: on" : "Alerts: on (" + string.Join(", ", parts.ToArray()) + ")";
        }

        static int[] Ascending(int[] v) { int[] c = (int[])v.Clone(); Array.Sort(c); return c; }

        // What the test alert says it will tell.
        public static string TestText(Settings s)
        {
            List<string> parts = new List<string>();
            if (s.AlertAt.Length > 0) parts.Add("CPU or memory at " + Ascending(s.AlertAt)[0] + "% used");
            if (s.AlertTempC.Length > 0) parts.Add("a temperature of " + Fmt.TempLong(Ascending(s.AlertTempC)[0], s.Fahrenheit));
            if (parts.Count == 0) return "You will be told at no threshold.";
            return "You will be told when " + string.Join(" or ", parts.ToArray()) + " lasts over 1 minute.";
        }

        public static int[] Toggle(int[] cur, int v)
        {
            List<int> l = new List<int>(cur);
            if (l.Contains(v)) l.Remove(v); else l.Add(v);
            l.Sort(); l.Reverse();
            return l.ToArray();
        }
    }

    // A Windows notification through Windows PowerShell's registered app id (no registration needed).
    internal static class Toast
    {
        public const string AppId = @"{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\WindowsPowerShell\v1.0\powershell.exe";

        // Clicking the notification opens the project page; the attribution line names the widget (the app shown is PowerShell).
        internal static string Xml(string title, string text)
        {
            return "<toast activationType=\"protocol\" launch=\"" + SecurityElement.Escape(AppInfo.HomeUrl) + "\"><visual><binding template=\"ToastGeneric\">" +
                "<text>" + SecurityElement.Escape(title) + "</text><text>" + SecurityElement.Escape(text) + "</text>" +
                "<text placement=\"attribution\">HW Widget</text></binding></visual></toast>";
        }

        static Type WinRt(string name, string assembly)
        {
            return Type.GetType(name + ", " + assembly + ", ContentType=WindowsRuntime", true);
        }

        // True when Windows took the notification; false (and nothing thrown) when it refused or WinRT is missing.
        public static bool Show(string title, string text)
        {
            try
            {
                Type mgr = WinRt("Windows.UI.Notifications.ToastNotificationManager", "Windows.UI.Notifications");
                Type doc = WinRt("Windows.Data.Xml.Dom.XmlDocument", "Windows.Data.Xml.Dom.XmlDocument");
                Type note = WinRt("Windows.UI.Notifications.ToastNotification", "Windows.UI.Notifications");
                object x = Activator.CreateInstance(doc);
                doc.GetMethod("LoadXml", new Type[] { typeof(string) }).Invoke(x, new object[] { Xml(title, text) });
                object t = Activator.CreateInstance(note, new object[] { x });
                object n = mgr.GetMethod("CreateToastNotifier", new Type[] { typeof(string) }).Invoke(null, new object[] { AppId });
                n.GetType().GetMethod("Show").Invoke(n, new object[] { t });
                return true;
            }
            catch { return false; }
        }
    }
}
