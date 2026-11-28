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

        public static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HWWidget"); } }
        static string FilePath { get { return Path.Combine(Dir, "settings.ini"); } }

        public static Settings Load()
        {
            // Celsius by default everywhere; Fahrenheit only when chosen in the menu.
            try { if (File.Exists(FilePath)) return Parse(File.ReadAllLines(FilePath)); }
            catch { }
            return new Settings();
        }

        internal static Settings Parse(IEnumerable<string> lines)
        {
            Settings s = new Settings();
            foreach (string line in lines)
            {
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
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
            }
            return s;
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
                "interval={0}\r\nunit={1}\r\nfourth={2}\r\noffset={3}\r\ndownload={4}\r\ncompact={5}\r\nall_taskbars={6}\r\nalerts={7}\r\nalert_at={8}\r\nalert_temp={9}\r\nsnooze_until={10}\r\n",
                IntervalSec, Fahrenheit ? "F" : "C", FourthMetric.ToString().ToLowerInvariant(), OffsetFromRight, Download ? "on" : "off",
                Compact ? "on" : "off", AllTaskbars ? "on" : "off", Alerts ? "on" : "off", Join(AlertAt), Join(AlertTempC), SnoozeUntil);
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllText(FilePath, Text());
            }
            catch { }
        }

        // A shortcut in the user's Startup folder (Install.cs); installs before v1.2 used the HKCU Run key.
        public static bool StartsWithWindows
        {
            get { return Startup.Enabled; }
            set { Startup.Set(value, null); }
        }
    }
}
