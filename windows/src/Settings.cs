// SPDX-FileCopyrightText: 2026 Solarity AI LLC <https://solarityai.com>
// SPDX-License-Identifier: LicenseRef-Solarity-AI-Use
// HW Widget for Windows - the saved settings and the Start with Windows shortcut.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace HwWidget
{
    public sealed class Settings
    {
        public int IntervalSec = 2;
        public bool Fahrenheit;
        public Fourth FourthMetric = Fourth.Auto;
        public int OffsetFromRight = -1;          // DIP from the taskbar's right edge; -1 = automatic
        public bool Download = true;              // the live download-rate cell
        public bool Compact;                      // Compact pill: numbers and bars without the labels
        public bool AllTaskbars = true;           // Show on every taskbar: 1 more pill on each other monitor's taskbar
        public bool Alerts = true;                // Windows notifications when CPU, memory or temperature stays high
        public int[] AlertAt = { 90 };            // CPU and memory, % used (choices in HwWidget.Alerts.UsageChoices)
        public int[] AlertTempC = { 90 };         // temperature, °C (choices in HwWidget.Alerts.TempChoices)
        public long SnoozeUntil;                  // Unix seconds; 0 = not snoozed
        public string ViewSearch = "", ViewShow = "", ViewSort = "cpu";   // the "Show all programs" window
        public Action Saved;                      // called after each save (the live reload skips the widget's own writes)

        public static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HWWidget"); } }
        internal static string FilePath { get { return Path.Combine(Dir, "settings.ini"); } }

        // True when settings.ini exists but could not be read (a scanner or a sync app held it): the widget then starts
        // with the defaults and reads the file again on the next round instead of saving the defaults over it.
        internal bool LoadFailed;

        public static Settings Load() { return Load(FilePath); }

        internal static Settings Load(string path)
        {
            // Celsius by default everywhere; Fahrenheit only when chosen in the menu.
            try { if (File.Exists(path)) return Parse(File.ReadAllLines(path)); }
            catch { Settings d = new Settings(); d.LoadFailed = true; return d; }
            return new Settings();
        }

        internal static Settings Parse(IEnumerable<string> lines) { int keys; return Parse(lines, out keys); }

        // keys: how many lines had a key=value form.
        internal static Settings Parse(IEnumerable<string> lines, out int keys)
        {
            Settings s = new Settings();
            keys = 0;
            foreach (string line in lines)
            {
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                keys++;
                string k = line.Substring(0, eq).Trim().ToLowerInvariant(), v = line.Substring(eq + 1).Trim();
                int n;
                if (k == "interval" && int.TryParse(v, out n) && (n == 1 || n == 2 || n == 5)) s.IntervalSec = n;
                else if (k == "unit") s.Fahrenheit = v.ToUpperInvariant() == "F";
                else if (k == "fourth") { string lv = v.ToLowerInvariant(); s.FourthMetric = lv == "gpu" ? Fourth.Gpu : lv == "disk" ? Fourth.Disk : Fourth.Auto; }
                else if (k == "offset" && int.TryParse(v, out n)) s.OffsetFromRight = n;
                else if (k == "download") s.Download = v.ToLowerInvariant() != "off";
                else if (k == "compact") s.Compact = v.ToLowerInvariant() == "on";
                else if (k == "all_taskbars") s.AllTaskbars = v.ToLowerInvariant() != "off";
                else if (k == "alerts") s.Alerts = v.ToLowerInvariant() != "off";
                else if (k == "alert_at") s.AlertAt = Ints(v, HwWidget.Alerts.UsageChoices);
                else if (k == "alert_temp") s.AlertTempC = Ints(v, HwWidget.Alerts.TempChoices);
                else if (k == "snooze_until") { long l; if (long.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out l) && l > 0) s.SnoozeUntil = l; }
                else if (k == "view.search") s.ViewSearch = v;
                else if (k == "view.show" && Array.IndexOf(ProcView.ShowKeys, v) >= 0) s.ViewShow = v;
                else if (k == "view.sort" && (v == "cpu" || v == "memory" || v == "gpu" || v == "read" || v == "name")) s.ViewSort = v;
            }
            return s;
        }

        // For the live reload: false when the file can't be read now (locked, half written) or has no setting in it,
        // so the caller keeps its last good settings and tries again.
        internal static bool TryRead(string path, out Settings s)
        {
            s = null;
            try
            {
                string text;
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (StreamReader r = new StreamReader(fs, Encoding.UTF8, true))
                    text = r.ReadToEnd();
                int keys;
                Settings read = Parse(text.Replace("\r", "").Split('\n'), out keys);
                if (keys == 0) return false;
                s = read;
                return true;
            }
            catch { return false; }
        }

        // Every saved value from o, in place: the menu, the window and the sampler keep using this same object.
        internal void CopyFrom(Settings o)
        {
            IntervalSec = o.IntervalSec; Fahrenheit = o.Fahrenheit; FourthMetric = o.FourthMetric; OffsetFromRight = o.OffsetFromRight;
            Download = o.Download; Compact = o.Compact; AllTaskbars = o.AllTaskbars; Alerts = o.Alerts;
            AlertAt = (int[])o.AlertAt.Clone(); AlertTempC = (int[])o.AlertTempC.Clone(); SnoozeUntil = o.SnoozeUntil;
            ViewSearch = o.ViewSearch; ViewShow = o.ViewShow; ViewSort = o.ViewSort;
        }

        // "90, 75" -> {90, 75}: only the listed choices, each once, highest first; an empty value means none.
        internal static int[] Ints(string v, int[] choices)
        {
            List<int> list = new List<int>();
            foreach (string part in v.Split(','))
            {
                int n;
                if (int.TryParse(part.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && Array.IndexOf(choices, n) >= 0 && !list.Contains(n)) list.Add(n);
            }
            list.Sort(); list.Reverse();
            return list.ToArray();
        }

        static string Join(int[] v)
        {
            string[] s = new string[v.Length];
            for (int i = 0; i < v.Length; i++) s[i] = v[i].ToString(CultureInfo.InvariantCulture);
            return string.Join(",", s);
        }

        // Every key, in the file's own order; a key missing here would be dropped by the next save.
        internal string Text()
        {
            return string.Format(CultureInfo.InvariantCulture,
                "interval={0}\r\nunit={1}\r\nfourth={2}\r\noffset={3}\r\ndownload={4}\r\ncompact={5}\r\nall_taskbars={6}\r\nalerts={7}\r\nalert_at={8}\r\nalert_temp={9}\r\nsnooze_until={10}\r\nview.search={11}\r\nview.show={12}\r\nview.sort={13}\r\n",
                IntervalSec, Fahrenheit ? "F" : "C", FourthMetric.ToString().ToLowerInvariant(), OffsetFromRight, Download ? "on" : "off",
                Compact ? "on" : "off", AllTaskbars ? "on" : "off", Alerts ? "on" : "off", Join(AlertAt), Join(AlertTempC), SnoozeUntil,
                (ViewSearch ?? "").Replace("\r", " ").Replace("\n", " ").Trim(), ViewShow, ViewSort);
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllText(FilePath, Text());
            }
            catch { return; }
            if (Saved != null) Saved();
        }

        // A shortcut in the user's Startup folder (Install.cs); installs before v1.2 used the HKCU Run key.
        public static bool StartsWithWindows
        {
            get { return Startup.Enabled; }
            set { Startup.Set(value, null); }
        }
    }

    // The live reload of settings.ini (as in the CI widget): each round compares the file's write time with the
    // last one, reads the file again on a change, and after a failed read keeps the last good settings and retries.
    internal sealed class ConfigWatch
    {
        readonly string path;
        DateTime stamp;

        public ConfigWatch(string path) { this.path = path; stamp = Stamp(path); }

        static DateTime Stamp(string p)
        {
            try { return File.Exists(p) ? File.GetLastWriteTimeUtc(p) : DateTime.MinValue; } catch { return DateTime.MinValue; }
        }

        // After the widget's own save: its own write is not a change to read back.
        public void Saved() { stamp = Stamp(path); }

        // After a failed start-up read (Settings.LoadFailed): the next round reads the file even though it is unchanged.
        public void ReadAgain() { stamp = DateTime.MaxValue; }

        // The changed file's settings; null = unchanged, deleted, or unreadable now (then read again next round).
        public Settings Check()
        {
            DateTime now = Stamp(path);
            if (now == stamp || now == DateTime.MinValue) return null;
            Settings s;
            if (!Settings.TryRead(path, out s)) { stamp = DateTime.MaxValue; return null; }
            stamp = now;
            return s;
        }
    }
}
