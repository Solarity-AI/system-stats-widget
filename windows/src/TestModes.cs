// SPDX-FileCopyrightText: 2026 Solarity AI LLC <https://solarityai.com>
// SPDX-License-Identifier: LicenseRef-Solarity-AI-Use
// HW Widget for Windows - command-line test modes: self-test, renders, probe.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Reflection;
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
    // ------------------------------------------------------------------ test modes (no console: each writes a file)
    internal static partial class TestModes
    {
        static HwSnapshot Fake(string kind)
        {
            HwSnapshot s = new HwSnapshot();
            s.CpuName = "Intel(R) Core(TM) i7-10850H CPU @ 2.70GHz";
            if (kind == "unknown") return s;
            bool hot = kind == "hot";
            s.CpuTempC = hot ? 93 : 61; s.CpuTempSource = "ACPI thermal zone CPUZ";
            s.CpuPercent = hot ? 96 : 23; s.CpuBusyPercent = hot ? 81 : 15; s.RamPercent = hot ? 91 : 58; s.RamUsedGB = hot ? 29.1 : 18.6; s.RamTotalGB = 31.8;
            s.DiskPercent = hot ? 99 : 4; s.NetDownBps = hot ? 48e6 : 182e3; s.NetUpBps = hot ? 2.1e6 : 21e3;
            GpuInfo g = new GpuInfo(); g.Name = "NVIDIA Quadro RTX 4000 with Max-Q Design"; g.Percent = hot ? 97 : 12; g.TempC = hot ? 86 : 51; g.MemUsedGB = hot ? 7.4 : 1.2;
            GpuInfo i = new GpuInfo(); i.Name = "Intel(R) UHD Graphics"; i.Integrated = true; i.Percent = hot ? 40 : 3; i.MemUsedGB = 0.1;
            s.Gpus = new GpuInfo[] { g, i };
            s.GpuPercent = g.Percent; s.GpuName = g.Name; s.GpuTempC = g.TempC;
            if (hot)   // a busy machine: every list full, both GPUs busy
            {
                s.TopCpu = new TopProc[] { new TopProc("Blender", 61), new TopProc("chrome", 14), new TopProc("MsMpEng", 8), new TopProc("Code", 6), new TopProc("Teams", 4) };
                s.TopRam = new TopProc[] { new TopProc("Blender", 14.2 * 1073741824), new TopProc("chrome", 6.3 * 1073741824), new TopProc("Teams", 1.6 * 1073741824),
                                           new TopProc("Code", 1.1 * 1073741824), new TopProc("MsMpEng", 520 * 1048576) };
                s.TopRead = new TopProc[] { new TopProc("Blender", 310e6), new TopProc("OneDrive", 42e6), new TopProc("MsMpEng", 18e6), new TopProc("chrome", 2.4e6), new TopProc("System", 600e3) };
                g.Top = new TopProc[] { new TopProc("Blender", 88), new TopProc("dwm", 5), new TopProc("chrome", 3), new TopProc("Teams", 1), new TopProc("Code", 1) };
                i.Top = new TopProc[] { new TopProc("chrome", 22), new TopProc("dwm", 9), new TopProc("Teams", 4), new TopProc("explorer", 2), new TopProc("Code", 1) };
                s.TopConn = new TopProc[] { new TopProc("chrome", 112), new TopProc("OneDrive", 41), new TopProc("Teams", 23), new TopProc("svchost", 14), new TopProc("Code", 3) };
                s.Sensors = new TopProc[] { new TopProc("CPU · Package", 93), new TopProc("CPU · Core #5", 92), new TopProc("GPU · Quadro RTX 4000 Max-Q", 86),
                                            new TopProc("ACPI zone CPUZ", 84), new TopProc("Drive · Samsung SSD 970", 61) };
            }
            if (kind == "warm") { s.CpuTempC = 82; s.CpuPercent = 78; s.RamPercent = 83; s.GpuPercent = 88; g.Percent = 88; }
            if (kind == "top")
            {
                s.TopCpu = new TopProc[] { new TopProc("chrome", 9.4), new TopProc("Code", 6.1), new TopProc("MsMpEng", 2.2), new TopProc("Teams", 1.8), new TopProc("explorer", 0.9) };
                s.TopRam = new TopProc[] { new TopProc("chrome", 4.1 * 1073741824), new TopProc("Teams", 1.3 * 1073741824), new TopProc("Code", 640 * 1048576),
                                           new TopProc("MsMpEng", 410 * 1048576), new TopProc("OneDrive", 220 * 1048576) };
                s.TopRead = new TopProc[] { new TopProc("OneDrive", 6.2e6), new TopProc("chrome", 140e3), new TopProc("Code", 96e3), new TopProc("MsMpEng", 41e3), new TopProc("System", 12e3) };
                g.Top = new TopProc[] { new TopProc("dwm", 7), new TopProc("chrome", 4), new TopProc("Code", 2), new TopProc("Teams", 1), new TopProc("explorer", 1) };
                i.Top = new TopProc[0];
                s.TopConn = new TopProc[] { new TopProc("chrome", 48), new TopProc("Teams", 17), new TopProc("svchost", 12), new TopProc("OneDrive", 6), new TopProc("Code", 1) };
                s.Sensors = new TopProc[] { new TopProc("GPU · Quadro RTX 4000 Max-Q", 66), new TopProc("CPU · Core #3", 64), new TopProc("CPU · Package", 63),
                                            new TopProc("ACPI zone CPUZ", 61), new TopProc("Drive · Samsung SSD 970", 44) };
                s.CorePercent = new double[16];
                for (int c = 0; c < 16; c++) s.CorePercent[c] = (c * 37) % 60 + (c == 5 ? 35 : 0);
                s.Drives = new List<DriveUse>();
                DriveUse dc = new DriveUse(); dc.Name = "C:"; dc.Label = "Windows"; dc.UsedGB = 402; dc.TotalGB = 476; dc.BusyPercent = 4; s.Drives.Add(dc);
                DriveUse dd = new DriveUse(); dd.Name = "D:"; dd.Label = "Data"; dd.UsedGB = 1720; dd.TotalGB = 1863; dd.BusyPercent = double.NaN; s.Drives.Add(dd);
                s.Adapters = new List<NetAdapter>();
                NetAdapter wifi = new NetAdapter(); wifi.Name = "Intel Wi-Fi 6 AX201"; wifi.DownBps = 176e3; wifi.UpBps = 20e3; s.Adapters.Add(wifi);
                NetAdapter eth = new NetAdapter(); eth.Name = "Intel Ethernet I219-LM"; eth.DownBps = 6e3; eth.UpBps = 1e3; s.Adapters.Add(eth);
            }
            return s;
        }

        // A test flag without its file, folder or seconds (a bare "--render") would fall through to the real widget:
        // Main returns 2 for it instead. Returns the flag's usage, or null when args are not such a short test flag.
        public static string MissingTestArgument(string[] args)
        {
            if (args == null || args.Length == 0) return null;
            switch (args[0])
            {
                case "--render": return args.Length < 2 ? "--render <dir> [<w>x<h>]" : null;
                case "--selftest": return args.Length < 2 ? "--selftest <report.txt>" : null;
                case "--probe": return args.Length < 3 ? "--probe <secs> <csv>" : null;
                case "--cost": return args.Length < 3 ? "--cost <secs> <report> [card <w> <h> <scale>]" : null;
                default: return null;
            }
        }

        // The right-click menu's last block (Open data folder ... Exit, with the maker's line), dark and light: menu-<theme>-about.png.
        static int RenderMenuEnd(string dir)
        {
            int n = 0;
            foreach (bool dark in new bool[] { true, false })
                using (ContextMenuStrip menu = new ContextMenuStrip())
                {
                    menu.ShowImageMargin = true;
                    if (dark) { menu.Renderer = new DarkMenuRenderer(); menu.BackColor = Palette.Hex("#1E1E2E"); menu.ForeColor = Color.White; }
                    ToolStripMenuItem folder = new ToolStripMenuItem("Open data folder");
                    ToolStripMenuItem un = new ToolStripMenuItem("Uninstall...");
                    if (dark) { folder.ForeColor = Color.White; un.ForeColor = Color.White; }
                    menu.Items.Add(folder);
                    menu.Items.Add(un);
                    menu.Items.Add(new ToolStripSeparator());
                    menu.Items.AddRange(WidgetForm.AboutBlock(dark, null));
                    if (dark) foreach (ToolStripItem it in menu.Items) if (it is ToolStripSeparator) it.ForeColor = Palette.Hex("#3A3A55");
                    menu.CreateControl();
                    menu.PerformLayout();
                    Size sz = menu.GetPreferredSize(Size.Empty);
                    menu.Size = sz;
                    using (Bitmap img = new Bitmap(sz.Width + 40, sz.Height + 40, PixelFormat.Format32bppArgb))
                    {
                        using (Bitmap m = new Bitmap(sz.Width, sz.Height, PixelFormat.Format32bppArgb))
                        using (Graphics g = Graphics.FromImage(img))
                        {
                            menu.DrawToBitmap(m, new Rectangle(0, 0, sz.Width, sz.Height));
                            g.Clear(dark ? Palette.Hex("#0B1026") : Palette.Hex("#DCE6F5"));
                            g.DrawImage(m, 20, 20, sz.Width, sz.Height);
                        }
                        img.Save(Path.Combine(dir, "menu-" + (dark ? "dark" : "light") + "-about.png"), ImageFormat.Png);
                        n++;
                    }
                }
            return n;
        }

        public static int Render(string dir)
        {
            Directory.CreateDirectory(dir);
            float[] scales = { 1f, 1.25f, 1.5f, 2f };
            string[] kinds = { "normal", "warm", "hot", "unknown", "top", "live", "compact", "compact-hot", "snoozed" };
            HwSnapshot live;
            using (HwSampler smp = new HwSampler())
            {
                smp.WantProcesses = true;
                smp.Sample(); Thread.Sleep(1100); live = smp.Sample();
            }
            int n = 0;
            foreach (bool dark in new bool[] { true, false })
            {
                Palette p = Palette.For(dark);
                Color bar = dark ? Palette.Hex("#1C1C1C") : Palette.Hex("#EEEEEE");
                foreach (string k in kinds)
                {
                    bool compact = k.StartsWith("compact");
                    if (k == "live") live.TakenUtc = DateTime.UtcNow;
                    HwSnapshot s = k == "live" ? live : k == "compact-hot" ? Fake("hot") : compact || k == "snoozed" ? Fake("normal") : Fake(k);
                    foreach (float sc in scales)
                    {
                        using (Bitmap pill = Painter.Pill(Painter.Cells(s, false, Fourth.Auto, true, p), p, sc, false, compact))
                        using (Bitmap canvas = new Bitmap(pill.Width + (int)(48 * sc), (int)(48 * sc), PixelFormat.Format32bppArgb))
                        {
                            using (Graphics g = Graphics.FromImage(canvas))
                            {
                                g.Clear(bar);
                                g.DrawImage(pill, (int)(24 * sc), (canvas.Height - pill.Height) / 2, pill.Width, pill.Height);
                            }
                            canvas.Save(Path.Combine(dir, string.Format(CultureInfo.InvariantCulture, "pill-{0}-{1}-{2:000}.png", dark ? "dark" : "light", k, sc * 100)), ImageFormat.Png);
                            n++;
                        }
                    }
                    using (Bitmap card = Painter.Card(s, false, p, 1.25f, k == "hot", k == "snoozed" ? "Alerts snoozed until tomorrow 08:00" : null))
                    using (Bitmap canvas = new Bitmap(card.Width + 40, card.Height + 40, PixelFormat.Format32bppArgb))
                    {
                        using (Graphics g = Graphics.FromImage(canvas))
                        {
                            using (LinearGradientBrush wall = new LinearGradientBrush(new Rectangle(0, 0, canvas.Width, canvas.Height),
                                dark ? Palette.Hex("#0B1026") : Palette.Hex("#DCE6F5"), dark ? Palette.Hex("#1A2440") : Palette.Hex("#E6EEF5"), 60f))
                                g.FillRectangle(wall, 0, 0, canvas.Width, canvas.Height);
                            g.DrawImage(card, 20, 20, card.Width, card.Height);
                        }
                        canvas.Save(Path.Combine(dir, string.Format("card-{0}-{1}-125.png", dark ? "dark" : "light", k)), ImageFormat.Png);
                        n++;
                    }
                }
            }
            n += RenderWaveThree(dir);
            n += RenderMenuEnd(dir);
            File.WriteAllText(Path.Combine(dir, "render.txt"), n + " images\r\n");
            return 0;
        }

        // WCAG 2 contrast: relative luminance of opaque colours, and the lowest ratio of any text colour on any background.
        static double Luminance(Color c)
        {
            double[] ch = { c.R / 255.0, c.G / 255.0, c.B / 255.0 };
            for (int i = 0; i < 3; i++) ch[i] = ch[i] <= 0.03928 ? ch[i] / 12.92 : Math.Pow((ch[i] + 0.055) / 1.055, 2.4);
            return 0.2126 * ch[0] + 0.7152 * ch[1] + 0.0722 * ch[2];
        }

        static double MinContrast(IEnumerable<Color> texts, Color[] backgrounds)
        {
            double min = double.MaxValue;
            foreach (Color t in texts)
                foreach (Color b in backgrounds)
                {
                    double x = Luminance(t), y = Luminance(b);
                    min = Math.Min(min, (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05));
                }
            return Math.Floor(min * 100) / 100;
        }

        static string D(double v) { return double.IsNaN(v) ? "" : v.ToString("0.##", CultureInfo.InvariantCulture); }
        internal static string Unit(double v, string unit) { return double.IsNaN(v) ? Fmt.Dash : D(v) + unit; }
        static string Q(string s) { return "\"" + (s ?? "").Replace("\"", "'") + "\""; }

        public static int Probe(int secs, string csv)
        {
            using (HwSampler smp = new HwSampler())
            using (StreamWriter w = new StreamWriter(csv, false, new UTF8Encoding(false)))
            {
                w.WriteLine("utc,sample_ms,cpu_pct,cpu_temp_c,temp_source,ram_pct,ram_used_gb,gpu_pct,gpu_name,gpu_temp_c,gpus,disk_pct,net_down_bps,net_up_bps");
                Thread.Sleep(1000);
                for (int i = 0; i < secs; i++)
                {
                    Stopwatch sw = Stopwatch.StartNew();
                    HwSnapshot s = smp.Sample();
                    sw.Stop();
                    List<string> gp = new List<string>();
                    foreach (GpuInfo g in s.Gpus) gp.Add(g.Name + " " + D(g.Percent) + "% " + Unit(g.TempC, "C") + " " + D(g.MemUsedGB) + "GB");
                    w.WriteLine(string.Join(",", new string[] {
                        s.TakenUtc.ToString("o"), sw.Elapsed.TotalMilliseconds.ToString("0.0", CultureInfo.InvariantCulture),
                        D(s.CpuPercent), D(s.CpuTempC), Q(s.CpuTempSource), D(s.RamPercent), D(s.RamUsedGB),
                        D(s.GpuPercent), Q(s.GpuName), D(s.GpuTempC), Q(string.Join(" | ", gp.ToArray())), D(s.DiskPercent), D(s.NetDownBps), D(s.NetUpBps) }));
                    w.Flush();
                    Thread.Sleep(Math.Max(0, 1000 - (int)sw.ElapsedMilliseconds));
                }
            }
            return 0;
        }

        // Wave 2 (2026-11-28): compact pill, alerts and snooze. No check shows a notification or touches the real settings.
        static void WaveTwoChecks(Action<string, bool> check)
        {
            Palette dp = Palette.For(true);
            Cell[] cells = Painter.Cells(Fake("normal"), false, Fourth.Auto, true, dp);
            Size cs = Painter.PillSize(5, 1.25f, true);
            check("compact: 5 cells 206x34 DIP -> 258x43 px at 125%, the normal pill unchanged", cs.Width == 258 && cs.Height == 43 && Painter.PillSize(5, 1.25f, false) == Painter.PillSize(5, 1.25f));
            using (Bitmap b = Painter.Pill(cells, dp, 1.25f, false, true)) check("compact: the drawn pill has the compact size", b.Size == cs);
            check("compact: a compact pill is drawn again, not taken for the normal one", Painter.PillKey(cells, dp, 1.25f, false, true) != Painter.PillKey(cells, dp, 1.25f, false));

            Settings d = Settings.Parse(new string[0]);
            check("settings: new keys default to compact off, every taskbar on, alerts on at 90% and 90 C, not snoozed",
                !d.Compact && d.AllTaskbars && d.Alerts && d.AlertAt.Length == 1 && d.AlertAt[0] == 90 && d.AlertTempC.Length == 1 && d.AlertTempC[0] == 90 && d.SnoozeUntil == 0);
            Settings w = Settings.Parse(new string[] { "compact=on", "all_taskbars=off", "alerts=off", "alert_at=75, 95,95,42", "alert_temp=", "snooze_until=1800000000" });
            Settings back = Settings.Parse(w.Text().Split(new string[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries));
            check("settings: alert thresholds keep only the choices, each once, highest first", w.AlertAt.Length == 2 && w.AlertAt[0] == 95 && w.AlertAt[1] == 75 && w.AlertTempC.Length == 0);
            check("settings: every new key survives a save and a read", back.Compact && !back.AllTaskbars && !back.Alerts && back.AlertAt.Length == 2 && back.AlertAt[0] == 95 && back.AlertTempC.Length == 0 && back.SnoozeUntil == 1800000000 &&
                back.IntervalSec == w.IntervalSec && back.Download == w.Download && back.OffsetFromRight == w.OffsetFromRight);

            // Alerts: due only after 60 s at or above the threshold, once, then again only after dropping 5 under it and 30 min.
            Settings a = Settings.Parse(new string[] { "alert_at=90,75", "alert_temp=90" });
            AlertTracker tr = new AlertTracker();
            long t0 = 1800000000000L;
            bool early = tr.Due(95, 10, 50, "CPU temperature", a, t0).Count == 0 && tr.Due(95, 10, 50, "CPU temperature", a, t0 + 59000).Count == 0;
            List<Alert> due = tr.Due(95, 10, 50, "CPU temperature", a, t0 + 60000);
            check("alerts: CPU at 95% is due after 60 s, not before", early && due.Count == 1 && due[0].Title == "HW Widget: CPU at 95%" && due[0].Text.StartsWith("Above 90% for over 1 minute"));
            check("alerts: only the highest crossed threshold is shown, the lower one goes with it", due.Count == 1 && due[0].Covers.Length == 2);
            tr.Shown(due[0], t0 + 60000);
            check("alerts: a shown alert is not shown again while the value stays high", tr.Due(95, 10, 50, "CPU temperature", a, t0 + 3600000).Count == 0);
            tr.Due(87, 10, 50, "CPU temperature", a, t0 + 3700000);
            bool notRearmed = tr.Due(95, 10, 50, "CPU temperature", a, t0 + 3800000).Count == 0 && tr.Due(95, 10, 50, "CPU temperature", a, t0 + 3860000).Count == 0;
            tr.Due(84, 10, 50, "CPU temperature", a, t0 + 3900000);
            tr.Due(95, 10, 50, "CPU temperature", a, t0 + 4000000);
            check("alerts: 87% does not re-arm a 90% alert, 84% does", notRearmed && tr.Due(95, 10, 50, "CPU temperature", a, t0 + 4060000).Count == 1);
            AlertTracker cool = new AlertTracker();
            cool.Due(92, 10, 50, "CPU temperature", a, t0);
            List<Alert> c1 = cool.Due(92, 10, 50, "CPU temperature", a, t0 + 60000);
            cool.Shown(c1[0], t0 + 60000);
            cool.Due(40, 10, 50, "CPU temperature", a, t0 + 120000);
            cool.Due(92, 10, 50, "CPU temperature", a, t0 + 180000);
            check("alerts: the same alert waits 30 minutes even after re-arming", cool.Due(92, 10, 50, "CPU temperature", a, t0 + 240000).Count == 0 && cool.Due(92, 10, 50, "CPU temperature", a, t0 + 60000 + AlertTracker.CooldownMs).Count == 1);
            AlertTracker dip = new AlertTracker();
            dip.Due(95, 10, 50, "CPU temperature", a, t0);
            dip.Due(60, 10, 50, "CPU temperature", a, t0 + 30000);
            check("alerts: a dip under the threshold restarts the 60 s", dip.Due(95, 10, 50, "CPU temperature", a, t0 + 61000).Count == 0 && dip.Due(95, 10, 50, "CPU temperature", a, t0 + 121000).Count == 1);
            AlertTracker unk = new AlertTracker();
            unk.Due(double.NaN, double.NaN, double.NaN, "CPU temperature", a, t0);
            check("alerts: unknown values never alert", unk.Due(double.NaN, double.NaN, double.NaN, "CPU temperature", a, t0 + 120000).Count == 0);
            AlertTracker mt = new AlertTracker();
            mt.Due(10, 91, 93, "CPU temperature", a, t0);
            List<Alert> both = mt.Due(10, 91, 93, "CPU temperature", a, t0 + 60000);
            check("alerts: memory and temperature have their own wording", both.Count == 2 && both[0].Title == "HW Widget: memory at 91% used" && both[1].Title == "HW Widget: CPU temperature 93°C" && both[1].Text == "Above 90°C for over 1 minute.");
            Settings af = Settings.Parse(new string[] { "alert_temp=90", "unit=F" });
            AlertTracker ft = new AlertTracker();
            ft.Due(10, 10, 93, "GPU temperature", af, t0);
            List<Alert> fd = ft.Due(10, 10, 93, "GPU temperature", af, t0 + 60000);
            check("alerts: in Fahrenheit the alert says 199°F above 194°F", fd.Count == 1 && fd[0].Title == "HW Widget: GPU temperature 199°F" && fd[0].Text.StartsWith("Above 194°F"));
            AlertTracker rt = new AlertTracker();
            rt.Due(95, 10, 50, "CPU temperature", a, t0);
            List<Alert> r1 = rt.Due(95, 10, 50, "CPU temperature", a, t0 + 60000);
            rt.Failed(r1[0], t0 + 60000);
            check("alerts: a notification Windows refused is tried again after 15 minutes", rt.Due(95, 10, 50, "CPU temperature", a, t0 + 120000).Count == 0 && rt.Due(95, 10, 50, "CPU temperature", a, t0 + 60000 + AlertTracker.RetryMs).Count == 1);

            // Snooze: due alerts wait until it ends; "off" and a far-future (damaged) value mean not snoozed.
            Settings sn = Settings.Parse(new string[] { "alert_at=90", "snooze_until=" + (t0 / 1000 + 3600).ToString(CultureInfo.InvariantCulture) });
            AlertTracker st = new AlertTracker();
            st.Due(95, 10, 50, "CPU temperature", sn, t0);
            bool held = st.Due(95, 10, 50, "CPU temperature", sn, t0 + 60000).Count == 0;
            check("snooze: an alert due while snoozed shows once the snooze ends", held && st.Due(95, 10, 50, "CPU temperature", sn, t0 + 3601000).Count == 1);
            Settings off = Settings.Parse(new string[] { "alerts=off" });
            AlertTracker ot = new AlertTracker();
            ot.Due(95, 10, 50, "CPU temperature", off, t0);
            check("alerts: Show alerts off shows nothing", ot.Due(95, 10, 50, "CPU temperature", off, t0 + 60000).Count == 0);
            Settings far = Settings.Parse(new string[] { "snooze_until=" + (t0 / 1000 + 9 * 86400).ToString(CultureInfo.InvariantCulture) });
            check("snooze: a snooze over 2 days away counts as damage, not as snoozed", !Alerts.Snoozed(far, t0 / 1000) && Alerts.Snoozed(sn, t0 / 1000) && !Alerts.Snoozed(sn, t0 / 1000 + 3600));
            DateTime evening = new DateTime(2026, 11, 28, 21, 30, 0, DateTimeKind.Local), night = new DateTime(2026, 11, 29, 2, 0, 0, DateTimeKind.Local);
            long morning = Alerts.SnoozeUntil("morning", evening), early2 = Alerts.SnoozeUntil("morning", night);
            check("snooze: 1 hour, tomorrow 08:00, the same morning before 05:00, off",
                Alerts.SnoozeUntil("1h", evening) == Alerts.UnixSec(evening.ToUniversalTime()) + 3600 && Alerts.SnoozeUntil("off", evening) == 0 &&
                Alerts.FormatSnoozeEnd(morning, evening) == "tomorrow 08:00" && Alerts.FormatSnoozeEnd(early2, night) == "today 08:00" &&
                Alerts.FormatSnoozeEnd(Alerts.SnoozeUntil("1h", evening), evening) == "today 22:30");
            check("alerts: the menu title names the thresholds", Alerts.MenuTitle(a) == "Alerts: on (75%, 90%, 90°C)" && Alerts.MenuTitle(off) == "Alerts: off" &&
                Alerts.MenuTitle(Settings.Parse(new string[] { "alert_at=", "alert_temp=" })) == "Alerts: on" && Alerts.MenuTitle(af) == "Alerts: on (90%, 194°F)");
            check("alerts: the test alert names the lowest thresholds", Alerts.TestText(a) == "You will be told when CPU or memory at 75% used or a temperature of 90°C lasts over 1 minute.");
            check("alerts: toggling a threshold adds or removes it", Alerts.Toggle(new int[] { 90 }, 75).Length == 2 && Alerts.Toggle(new int[] { 90, 75 }, 90).Length == 1 && Alerts.Toggle(new int[] { 90, 75 }, 90)[0] == 75);
            string xml = Toast.Xml("A <b> & \"c\"", "x'y");
            check("toast: the notification text is escaped and names HW Widget", xml.Contains("A &lt;b&gt; &amp; &quot;c&quot;") && xml.Contains("x&apos;y") && xml.Contains("placement=\"attribution\">HW Widget<") && xml.Contains("launch=\"" + AppInfo.HomeUrl + "\""));
            using (Bitmap plain = Painter.Card(Fake("normal"), false, dp, 1f, false))
            using (Bitmap noted = Painter.Card(Fake("normal"), false, dp, 1f, false, "Alerts snoozed until tomorrow 08:00"))
            {
                List<Painter.Row> nr = Painter.CardRows(Fake("normal"), false, dp);
                float ph = Painter.Layout(nr, false, false, 1536, 912).ContentH, nh = Painter.Layout(nr, false, true, 1536, 912).ContentH;
                check("card: a snooze line adds 24 DIP above the footer; the card keeps its fixed height", noted.Height == plain.Height && Math.Abs(nh - ph - Painter.NoteH) < 0.01f);
            }
            WatchdogChecks(check);
            EveryTaskbarChecks(check);
            StripV2Checks(check);
        }

        // TC-314/TC-315: strip version 2, the strip's host places every pill (WidgetStrip.cs). Pure helpers and a fake
        // strip window only: the self-test never joins, keeps or re-lays out a pill on the real strip.
        static void StripV2Checks(Action<string, bool> check)
        {
            SolarityWidgets.Strip.RECT strip = new SolarityWidgets.Strip.RECT(); strip.Left = 0; strip.Top = 0; strip.Right = 3840; strip.Bottom = 90;
            check("TC-314 strip v2 gap: 6 DIP is 14 px on a 90 px strip (225%) and 6 px at 100%", SolarityWidgets.Strip.Gap(90) == 14 && SolarityWidgets.Strip.Gap(40) == 6);
            int[][] at = SolarityWidgets.Strip.Pack(strip, new int[] { 200, 300, 100 }, new int[] { 72, 72, 60 });
            check("TC-314 strip v2 pack: right to left from the strip's right edge, 1 gap apart, centred vertically",
                at.Length == 3 && at[0][0] == 3626 && at[0][1] == 9 && at[1][0] == 3312 && at[1][1] == 9 && at[2][0] == 3198 && at[2][1] == 15);
            int[][] wider = SolarityWidgets.Strip.Pack(strip, new int[] { 260, 300, 100 }, new int[] { 72, 72, 60 });
            check("TC-314 strip v2 pack: a wider pill keeps its right edge and moves only the pills to its left",
                wider[0][0] + 260 == at[0][0] + 200 && wider[1][0] == at[1][0] - 60 && wider[2][0] == at[2][0] - 60);
            check("TC-314 strip v2 pack: no pills, nothing to place", SolarityWidgets.Strip.Pack(strip, new int[0], new int[0]).Length == 0);
            string[] def = SolarityWidgets.Strip.ParseOrder(null);
            check("TC-315 strip v2 order: no saved Order gives the default order, hw 7th from the right",
                string.Join(",", def) == string.Join(",", SolarityWidgets.Strip.DefaultOrder) && SolarityWidgets.Strip.Rank("hw", def) == 6);
            string[] own = SolarityWidgets.Strip.ParseOrder(" HW, ci ,,hw,claude ");
            check("TC-315 strip v2 order: a saved Order is trimmed, lower case, each id once; a missing id goes last",
                string.Join(",", own) == "hw,ci,claude" && SolarityWidgets.Strip.Rank("hw", own) == 0 && SolarityWidgets.Strip.Rank("fleet", own) == 3);
            check("TC-315 strip v4: this copy of WidgetStrip.cs is version 4", SolarityWidgets.Strip.Version == 4);
            check("TC-315 strip v4: the HW pill keeps its own size on the right; only the CI pill fills the strip", !SolarityWidgets.Strip.IsFill("hw") && SolarityWidgets.Strip.IsFill("ci"));

            // A fake strip window: only a host of version 2 or later lays the pills out.
            NativeWindow fake = new NativeWindow();
            fake.CreateHandle(new CreateParams());
            try
            {
                bool none = !SolarityWidgets.Strip.Managed(fake.Handle) && !SolarityWidgets.Strip.Managed(IntPtr.Zero);
                FakeStrip.SetPropW(fake.Handle, "SolarityLayout", new IntPtr(1));
                bool v1 = !SolarityWidgets.Strip.Managed(fake.Handle);
                FakeStrip.SetPropW(fake.Handle, "SolarityLayout", new IntPtr(2));
                bool v2 = SolarityWidgets.Strip.Managed(fake.Handle);
                FakeStrip.RemovePropW(fake.Handle, "SolarityLayout");
                check("TC-315 strip v2: a strip is managed only when its host sets SolarityLayout 2 (none or 1: the old placement)", none && v1 && v2);
            }
            finally { fake.DestroyHandle(); }

            // The placement path: managed keeps the host's spot and never runs the pill's own slot search; not managed
            // runs only the slot search (PillPoint past other pills, as before).
            int keeps = 0, slots = 0;
            Point m = ZOrder.PillSpot(true, delegate { keeps++; return new Point(3626, 9); }, delegate { slots++; return new Point(1, 1); });
            check("TC-314 strip v2 placement: managed uses Strip.Keep's spot and never its own slot code", keeps == 1 && slots == 0 && m == new Point(3626, 9));
            keeps = 0; slots = 0;
            Point u = ZOrder.PillSpot(false, delegate { keeps++; return new Point(3626, 9); }, delegate { slots++; return new Point(1, 1); });
            check("TC-314 strip v2 placement: not managed (v1 host or the taskbar) uses its own slot code, never Keep", keeps == 0 && slots == 1 && u == new Point(1, 1));
        }

        static class FakeStrip
        {
            [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
            public static extern bool SetPropW(IntPtr hWnd, string name, IntPtr data);
            [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
            public static extern IntPtr RemovePropW(IntPtr hWnd, string name);
        }

        // "Show on every taskbar": where a pill on another monitor's taskbar goes, and 1 pill per taskbar.
        static void EveryTaskbarChecks(Action<string, bool> check)
        {
            Native.RECT bar = new Native.RECT(); bar.Left = 1920; bar.Right = 4480; bar.Top = 1392; bar.Bottom = 1440;
            Native.RECT work = new Native.RECT(); work.Left = 1920; work.Right = 4480; work.Top = 0; work.Bottom = 1392;
            Size sz = Painter.PillSize(5, 1.25f);
            Point p = ZOrder.OtherBarPoint(bar, work, sz, 1.25f, new List<Native.RECT>());
            check("every taskbar: the other pill sits 200 DIP before that taskbar's right end (its clock), centred", p.X == 4480 - 250 - 8 - sz.Width && p.Y == 1392 + (48 - sz.Height) / 2);
            Native.RECT other = new Native.RECT(); other.Left = p.X + 10; other.Right = p.X + 90; other.Top = 1396; other.Bottom = 1436;
            Point q = ZOrder.OtherBarPoint(bar, work, sz, 1.25f, new List<Native.RECT> { other });
            check("every taskbar: it steps left past another widget's pill on that taskbar", q.X == other.Left - 8 - sz.Width && q.Y == p.Y);
            Native.RECT vbar = new Native.RECT(); vbar.Left = 1920; vbar.Right = 1968; vbar.Top = 0; vbar.Bottom = 1440;
            Native.RECT vwork = new Native.RECT(); vwork.Left = 1968; vwork.Right = 4480; vwork.Top = 0; vwork.Bottom = 1440;
            Point v = ZOrder.OtherBarPoint(vbar, vwork, sz, 1.25f, new List<Native.RECT>());
            check("every taskbar: on a vertical taskbar it floats in that monitor's bottom-right corner", v.X == 4480 - sz.Width - 16 && v.Y == 1440 - sz.Height - 16);
            List<IntPtr> add, remove;
            IntPtr a = new IntPtr(11), b = new IntPtr(22), c = new IntPtr(33);
            ZOrder.SyncBars(new List<IntPtr> { a, b }, new List<IntPtr> { b, c }, out add, out remove);
            bool moved = add.Count == 1 && add[0] == c && remove.Count == 1 && remove[0] == a;
            ZOrder.SyncBars(new List<IntPtr> { a, b }, new List<IntPtr>(), out add, out remove);
            check("every taskbar: 1 pill per other taskbar; a gone taskbar or the setting off removes its pill", moved && add.Count == 0 && remove.Count == 2);
        }

        // The watchdog's decision, heartbeat and task, and that a test install never touches scheduled tasks.
        static void WatchdogChecks(Action<string, bool> check)
        {
            bool st;
            check("watchdog: Start with Windows off or Exit chosen: nothing happens", Watchdog.Decide(false, false, false, 1e9, false, true, out st) == "none" && !st && Watchdog.Decide(true, true, false, 1e9, false, true, out st) == "none");
            check("watchdog: not running: start it", Watchdog.Decide(true, false, false, 0, true, false, out st) == "start" && !st);
            check("watchdog: a fresh heartbeat: nothing", Watchdog.Decide(true, false, true, 20, false, true, out st) == "none" && !st);
            check("watchdog: stale and not responding: replace", Watchdog.Decide(true, false, true, 180, false, false, out st) == "replace" && st);
            check("watchdog: stale but responding (just after sleep): only marked stale, replaced on the 2nd stale check",
                Watchdog.Decide(true, false, true, 600, true, false, out st) == "none" && st && Watchdog.Decide(true, false, true, 900, true, true, out st) == "replace");
            check("watchdog: no heartbeat file counts as stale", Watchdog.Decide(true, false, true, double.MaxValue, false, false, out st) == "replace");
            int pid; DateTime at;
            DateTime when = new DateTime(2026, 11, 28, 20, 15, 0, DateTimeKind.Utc);
            check("watchdog: the heartbeat holds the pid and UTC time, written every 20 s",
                Watchdog.BeatText(1234, when) == "1234 2026-11-28T20:15:00Z" && Watchdog.ParseBeat("1234 2026-11-28T20:15:00Z\r\n", out pid, out at) && pid == 1234 && at == when &&
                !Watchdog.ParseBeat("x 2026", out pid, out at) && !Watchdog.ParseBeat("", out pid, out at) && Watchdog.BeatTicks * 250 == 20000);
            check("watchdog: install and uninstall with --startup <folder> leave scheduled tasks alone",
                !SelfInstall.TouchesTasks(InstallArgs.Parse(new string[] { "--install", "--startup", @"C:\x", "--no-launch" }, 1)) && SelfInstall.TouchesTasks(InstallArgs.Parse(new string[] { "--install" }, 1)));
            string xml = Watchdog.TaskXml(@"C:\A & B\HWWidget.exe", "S-1-5-21-1", new DateTime(2026, 11, 28, 14, 1, 0));
            check("watchdog: the task runs --watchdog every 5 minutes as the user, also on battery, 1 at a time",
                xml.Contains("<Command>\"C:\\A &amp; B\\HWWidget.exe\"</Command><Arguments>--watchdog</Arguments>") && xml.Contains("<Interval>PT5M</Interval>") &&
                xml.Contains("<StartBoundary>2026-11-28T14:01:00</StartBoundary>") && xml.Contains("<UserId>S-1-5-21-1</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel>") &&
                xml.Contains("<DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>") && xml.Contains("<MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>"));
        }

        // #676: stale readings show dashes (with interval-aware limit), watchdog heartbeat follows live readings with
        // start/sleep grace, and WMI calls in Sampler.cs and Helper.cs have a 5 s timeout.
        static void StaleAndWatchdogChecks(Action<string, bool> check)
        {
            Palette dp = Palette.For(true);

            // 1. 16 s reading shows dashes in every cell; 5 s reading keeps its values.
            HwSnapshot stale16 = Fake("normal"); stale16.TakenUtc = DateTime.UtcNow.AddSeconds(-16);
            Cell[] staleCells = Painter.Cells(stale16, false, Fourth.Auto, true, dp);
            bool allDash = staleCells.Length == 5 && Array.TrueForAll(staleCells, delegate(Cell cell) { return cell.Value == Fmt.Dash && double.IsNaN(cell.Frac) && cell.Level == 0; });
            HwSnapshot fresh5 = Fake("normal"); fresh5.TakenUtc = DateTime.UtcNow.AddSeconds(-5);
            Cell[] freshCells = Painter.Cells(fresh5, false, Fourth.Auto, true, dp);
            bool freshKept = freshCells.Length == 5 && freshCells[0].Value == "61°" && freshCells[1].Value == "23%" && freshCells[2].Value == "58%" && freshCells[3].Value == "12%" && freshCells[4].Value == "178K";
            check("#676 stale: a 16 s reading shows dashes in every cell, a 5 s reading keeps its values", allDash && freshKept);

            // 2. Reading interval above 15 s raises the stale limit; card snapshot blanks when stale; backward clock jump over 5 s counts as stale.
            DateTime t0 = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
            HwSnapshot snap = Fake("normal"); snap.TakenUtc = t0;
            Cell[] at15 = Painter.Cells(snap, false, Fourth.Auto, true, dp, t0.AddSeconds(15), 2);
            Cell[] at16 = Painter.Cells(snap, false, Fourth.Auto, true, dp, t0.AddSeconds(16), 2);
            Cell[] longIntFresh = Painter.Cells(snap, false, Fourth.Auto, true, dp, t0.AddSeconds(20), 20);
            Cell[] longIntStale = Painter.Cells(snap, false, Fourth.Auto, true, dp, t0.AddSeconds(61), 20);
            Cell[] clockSkewOk = Painter.Cells(snap, false, Fourth.Auto, true, dp, t0.AddSeconds(-2), 2);
            Cell[] clockBackStale = Painter.Cells(snap, false, Fourth.Auto, true, dp, t0.AddSeconds(-10), 2);
            HwSnapshot cardLive = Painter.LiveSnapshot(snap, t0.AddSeconds(5), 2);
            HwSnapshot cardStale = Painter.LiveSnapshot(snap, t0.AddSeconds(16), 2);
            check("#676 stale: a reading interval above 15 s raises the limit, and a stale card snapshot blanks",
                Painter.StaleLimitSec(2) == 15 && Painter.StaleLimitSec(5) == 15 && Painter.StaleLimitSec(20) == 60 &&
                at15[1].Value == "23%" && at16[1].Value == Fmt.Dash &&
                longIntFresh[0].Value == "61°" && longIntFresh[1].Value == "23%" &&
                Array.TrueForAll(longIntStale, delegate(Cell cell) { return cell.Value == Fmt.Dash; }) &&
                clockSkewOk[1].Value == "23%" && clockBackStale[1].Value == Fmt.Dash &&
                Painter.HeaderState(cardLive) == "Live" && Painter.HeaderState(cardStale).StartsWith("Waiting") && double.IsNaN(cardStale.CpuPercent));

            // 3. Watchdog heartbeat written every 20 s while readings arrive and stops when readings stop (made-up clock).
            BeatTracker bt = new BeatTracker();
            bool b0 = bt.ShouldBeat(t0, 2);
            bt.RecordSample(t0.AddSeconds(2));
            bool b19 = bt.ShouldBeat(t0.AddSeconds(19), 2);
            bt.RecordSample(t0.AddSeconds(19));
            bool b20 = bt.ShouldBeat(t0.AddSeconds(20), 2);
            bt.RecordSample(t0.AddSeconds(39));
            bool b40 = bt.ShouldBeat(t0.AddSeconds(40), 2);
            // Readings stop after t0 + 39 s: ticks keep running, beats must stop completely.
            bool anyAfterStop = false;
            for (int sec = 50; sec <= 300; sec += 10) if (bt.ShouldBeat(t0.AddSeconds(sec), 2)) anyAfterStop = true;
            bool st1, st2;
            string wd1 = Watchdog.Decide(true, false, true, 180, true, false, out st1);
            string wd2 = Watchdog.Decide(true, false, true, 480, true, st1, out st2);
            check("#676 heartbeat: written every 20 s while readings arrive and stops when readings stop",
                b0 && !b19 && b20 && b40 && !anyAfterStop && wd1 == "none" && st1 && wd2 == "replace");

            // 4. Slow first reading after start and after sleep causes no restart, while a permanent hang after either stops beating.
            BeatTracker startBt = new BeatTracker();
            DateTime lastBeat = t0;
            bool startGrace = startBt.ShouldBeat(t0, 2);
            bool extraBeforeFirst = false;
            for (int sec = 10; sec <= 80; sec += 10) if (startBt.ShouldBeat(t0.AddSeconds(sec), 2)) extraBeforeFirst = true;
            bool startWdStale;
            string startWd = Watchdog.Decide(true, false, true, (t0.AddSeconds(80) - lastBeat).TotalSeconds, true, false, out startWdStale);
            startBt.RecordSample(t0.AddSeconds(90));
            bool resumedAfterStart = startBt.ShouldBeat(t0.AddSeconds(91), 2);

            BeatTracker sleepBt = new BeatTracker();
            sleepBt.ShouldBeat(t0, 2);
            sleepBt.RecordSample(t0.AddSeconds(38));
            sleepBt.ShouldBeat(t0.AddSeconds(40), 2);
            DateTime wakeAt = t0.AddHours(2);   // 2-hour sleep jump
            bool wakeGrace = sleepBt.ShouldBeat(wakeAt, 2);
            bool extraAfterWake = false;
            for (int sec = 10; sec <= 60; sec += 10) if (sleepBt.ShouldBeat(wakeAt.AddSeconds(sec), 2)) extraAfterWake = true;
            bool wakeWdStale;
            string wakeWd = Watchdog.Decide(true, false, true, 60, true, false, out wakeWdStale);
            sleepBt.RecordSample(wakeAt.AddSeconds(65));
            bool resumedAfterWake = sleepBt.ShouldBeat(wakeAt.AddSeconds(66), 2);
            // Short sleep (< 60 s) via OnResume also grants 1 grace beat, then stops until a reading arrives.
            sleepBt.OnResume();
            bool shortWakeGrace = sleepBt.ShouldBeat(wakeAt.AddSeconds(80), 2);
            bool hungAfterWake = false;
            for (int sec = 100; sec <= 320; sec += 20) if (sleepBt.ShouldBeat(wakeAt.AddSeconds(sec), 2)) hungAfterWake = true;
            check("#676 heartbeat: a slow first reading after start or after sleep causes no restart, and a hang stops beating",
                startGrace && !extraBeforeFirst && startWd == "none" && !startWdStale && resumedAfterStart &&
                wakeGrace && !extraAfterWake && wakeWd == "none" && !wakeWdStale && resumedAfterWake &&
                shortWakeGrace && !hungAfterWake);

            // 5. Interval above 15 s keeps beating between readings; backward clock step resumes beating once a fresh reading arrives.
            BeatTracker slowInt = new BeatTracker();
            slowInt.ShouldBeat(t0, 20);
            slowInt.RecordSample(t0.AddSeconds(2));
            bool beatAt20 = slowInt.ShouldBeat(t0.AddSeconds(20), 20);
            bool beatAt40 = slowInt.ShouldBeat(t0.AddSeconds(40), 20);
            bool stoppedAt70 = !slowInt.ShouldBeat(t0.AddSeconds(70), 20);
            DateTime back = t0.AddMinutes(-30);
            slowInt.RecordSample(back);
            bool beatAfterBack = slowInt.ShouldBeat(back.AddSeconds(1), 20);
            check("#676 heartbeat: a reading interval above 15 s and a backward clock step keep beating while readings arrive",
                beatAt20 && beatAt40 && stoppedAt70 && beatAfterBack);

            // 6. WMI calls in Sampler.cs and Helper.cs have a 5-second timeout.
            TimeSpan five = TimeSpan.FromSeconds(5);
            System.Management.ManagementScope lhmScope = LhmReader.NewScope(@"root\LibreHardwareMonitor");
            using (System.Management.ManagementObjectSearcher lhmSrch = LhmReader.NewSearcher(lhmScope))
            using (System.Management.ManagementObjectSearcher helperSrch = SensorHelper.NewSearcher("SELECT Temperature FROM EsifDeviceInformation"))
            {
                check("#676 wmi: Sampler.cs and Helper.cs WMI scopes and searchers use a 5 s timeout",
                    WmiLimits.Timeout == five && lhmScope.Path.NamespacePath == @"root\LibreHardwareMonitor" && lhmScope.Options.Timeout == five &&
                    lhmSrch.Scope.Options.Timeout == five && lhmSrch.Options.Timeout == five &&
                    helperSrch.Scope.Path.NamespacePath == @"root\wmi" && helperSrch.Scope.Options.Timeout == five && helperSrch.Options.Timeout == five &&
                    SensorHelper.ClassWhy(0x00040004) == "timed out (0x00040004)");
            }
        }

        public static int SelfTest(string outFile)
        {
            List<string> lines = new List<string>();
            int pass = 0, fail = 0;
            Action<string, bool> check = delegate(string name, bool ok) { lines.Add((ok ? "PASS " : "FAIL ") + name); if (ok) pass++; else fail++; };

            Dictionary<string, double> z = new Dictionary<string, double>();
            z[@"\_TZ.CPUZ"] = 68; z[@"\_TZ.PCHZ"] = 0.05; z[@"\_TZ.GFXZ"] = 30;
            check("zone: CPUZ beats GFXZ and a 273 K PCH zone", ZonePicker.Pick(z, null) == @"\_TZ.CPUZ");
            z = new Dictionary<string, double>(); z[@"\_TZ.TZ00"] = 27.85; z[@"\_TZ.TZ01"] = 45;
            check("zone: 3010 dK placeholder skipped", ZonePicker.Pick(z, null) == @"\_TZ.TZ01");
            z = new Dictionary<string, double>(); z[@"\_TZ.GFXZ"] = 40; z[@"\_TZ.BATZ"] = 33;
            check("zone: GPU and battery zones never used as CPU", ZonePicker.Pick(z, null) == null);
            z = new Dictionary<string, double>(); z[@"\_TZ.TZ00"] = 50; z[@"\_TZ.TZ01"] = 40;
            check("zone: flat-lined zone excluded", ZonePicker.Pick(z, new string[] { @"\_TZ.TZ00" }) == @"\_TZ.TZ01");
            z = new Dictionary<string, double>(); z[@"\_TZ.CPUZ"] = 125;
            check("zone: implausible 125 C rejected", ZonePicker.Pick(z, null) == null);
            z = new Dictionary<string, double>(); z[@"\_TZ.TZ00"] = 55; z[@"\_TZ.CPUZ"] = 50;
            check("zone: CPU-named zone preferred over a hotter generic one", ZonePicker.Pick(z, null) == @"\_TZ.CPUZ");

            check("fmt: 68 C", Fmt.Temp(68.4, false) == "68°");
            check("fmt: 20 C in F", Fmt.Temp(20, true) == "68°");
            check("fmt: unknown percent is a dash", Fmt.Pct(double.NaN) == "—");
            check("fmt: 1536 B/s", Fmt.Rate(1536) == "1.5 KB/s");
            check("fmt: 48 MB/s", Fmt.Rate(48e6) == "46 MB/s");
            check("fmt: levels", Fmt.Level(79, 80, 90) == 0 && Fmt.Level(80, 80, 90) == 1 && Fmt.Level(95, 80, 90) == 2);
            // TC-135: the colour matches the number shown, and .5 rounds up as on GNOME and macOS.
            check("TC-135 fmt: 74.6 % shows 75% in amber", Fmt.Pct(74.6) == "75%" && Fmt.Level(74.6, 75, 90) == 1);
            check("TC-135 fmt: 89.6 % RAM shows 90% in red", Fmt.Pct(89.6) == "90%" && Fmt.Level(89.6, 80, 90) == 2);
            check("TC-135 fmt: 68.5 C shows 69, 50.5 % shows 51%", Fmt.Temp(68.5, false) == "69°" && Fmt.Pct(50.5) == "51%");
            // TC-122: a maximized window over an auto-hidden taskbar is not full screen; a real full-screen one is.
            Native.RECT monR = new Native.RECT(); monR.Right = 1536; monR.Bottom = 960;
            Native.RECT maxR = new Native.RECT(); maxR.Left = -7; maxR.Top = -7; maxR.Right = 1543; maxR.Bottom = 967;
            check("TC-122 fullscreen: maximized window with auto-hide taskbar is not full screen", !ZOrder.IsFullscreen(maxR, monR, true));
            check("TC-122 fullscreen: borderless window covering the monitor is full screen", ZOrder.IsFullscreen(monR, monR, false));
            // TC-316: a pinned card closes on a click outside the pills and the card, never on one inside them or on a menu item.
            List<Rectangle> inside = new List<Rectangle> { new Rectangle(1200, 0, 260, 40), new Rectangle(300, 50, 1229, 768) };
            check("TC-316 outside click: a click on the desktop closes a pinned card", ZOrder.ClickClosesCard(new Point(100, 900), inside, false));
            check("TC-316 outside click: a click on the pill or in the card keeps it", !ZOrder.ClickClosesCard(new Point(1300, 20), inside, false) && !ZOrder.ClickClosesCard(new Point(500, 400), inside, false));
            check("TC-316 outside click: a click on a menu item never closes it", !ZOrder.ClickClosesCard(new Point(100, 900), inside, true));
            check("TC-317 click toggle: a click opens a closed card, closes it on the same pill, moves it to another pill", ZOrder.ClickOpensCard(false, true) && !ZOrder.ClickOpensCard(true, true) && ZOrder.ClickOpensCard(true, false));
            check("TC-317 click toggle: the card's footer says a click closes it", ZOrder.CloseHint.Contains("Click the pill again"));

            HwSnapshot noGpu = new HwSnapshot(); noGpu.CpuPercent = 10; noGpu.DiskPercent = 5;
            Cell[] c = Painter.Cells(noGpu, false, Fourth.Auto, false, Palette.For(true));
            check("cells: auto shows DISK without a GPU", c.Length == 4 && c[3].Label == "DISK");
            HwSnapshot gpuOnlyTemp = Fake("normal"); gpuOnlyTemp.CpuTempC = double.NaN;
            c = Painter.Cells(gpuOnlyTemp, false, Fourth.Auto, false, Palette.For(true));
            check("cells: GPU temperature fallback is labelled", c[0].Label == "GPU°" && c[3].Label == "GPU");
            check("cells: hot CPU is critical", Painter.Cells(Fake("hot"), false, Fourth.Auto, true, Palette.For(true))[1].Level == 2);

            check("esif: deg C, Kelvin and tenths of Kelvin", EsifPicker.ToCelsius(75) == 75 && EsifPicker.ToCelsius(348.15) == 75 && EsifPicker.ToCelsius(3481.5) == 75);
            check("esif: hottest live participant, zeros and placeholders skipped", EsifPicker.Pick(new double[] { 0, 61, 75, 73, 0, 3010 }) == 75);
            check("esif: no live participant is unknown", double.IsNaN(EsifPicker.Pick(new double[] { 0, 0, 200 })));
            string hs; long now = 1800000000000L;
            check("helper file: fresh reading round-trips", HelperFile.Parse(HelperFile.Format(now - 2000, 74.04, "Intel Dynamic Tuning"), now, out hs) == 74 && hs == "Intel Dynamic Tuning");
            check("helper file: stale reading ignored", double.IsNaN(HelperFile.Parse(HelperFile.Format(now - 16000, 74, "x"), now, out hs)));
            check("helper file: garbage and implausible values ignored", double.IsNaN(HelperFile.Parse("hello", now, out hs)) && double.IsNaN(HelperFile.Parse(HelperFile.Format(now, 140, "x"), now, out hs)));
            HwSnapshot hinted = Fake("normal"); hinted.CpuTempC = double.NaN; hinted.Gpus = new GpuInfo[0]; hinted.GpuTempC = double.NaN; hinted.CpuTempHint = "Right-click and choose Enable CPU temperature";
            check("cells: no temperature at all is a dash", Painter.Cells(hinted, false, Fourth.Auto, true, Palette.For(true))[0].Value == Fmt.Temp(double.NaN, false));

            HwSnapshot spoken = new HwSnapshot(); spoken.CpuTempC = 61; spoken.CpuPercent = 23; spoken.RamPercent = 58; spoken.DiskPercent = double.NaN;
            check("a11y: pill reads as text", Painter.AccessibleText(Painter.Cells(spoken, false, Fourth.Disk, false, Palette.For(true))) == "TEMP 61°, CPU 23%, RAM 58%, DISK unknown");
            spoken.NetDownBps = 1258291;
            check("a11y: download cell speaks the full rate", Painter.AccessibleText(Painter.Cells(spoken, false, Fourth.Disk, true, Palette.For(true))).EndsWith(", DOWN 1.2 MB/s"));
            c = Painter.Cells(Fake("normal"), false, Fourth.Auto, true, Palette.For(true));
            check("cells: download cell is 5th, never amber or red", c.Length == 5 && c[4].Label == "DOWN" && c[4].Level == 0 && c[4].Value == "178K");
            check("cells: download cell can be turned off", Painter.Cells(Fake("normal"), false, Fourth.Auto, false, Palette.For(true)).Length == 4);
            check("rate short: K edges", Fmt.RateShort(0) == "0K" && Fmt.RateShort(999 * 1024) == "999K" && Fmt.RateShort(999.4 * 1024) == "999K");
            check("rate short: K to M at 999.5 K", Fmt.RateShort(999.5 * 1024) == "1.0M" && Fmt.RateShort(1023 * 1024) == "1.0M" && Fmt.RateShort(1024 * 1024) == "1.0M");
            check("rate short: one decimal below 9.95 M", Fmt.RateShort(9.94 * 1048576) == "9.9M" && Fmt.RateShort(9.96 * 1048576) == "10M" && Fmt.RateShort(999 * 1048576.0) == "999M");
            check("rate short: G, negative and unknown", Fmt.RateShort(1000 * 1048576.0) == "1.0G" && Fmt.RateShort(-5) == "0K" && Fmt.RateShort(double.NaN) == Fmt.Dash);
            // QA-01: in °F the colour is judged on the °F number shown, so two readings that both show 175° look the same.
            HwSnapshot f1 = new HwSnapshot(); f1.CpuTempC = 79.4; HwSnapshot f2 = new HwSnapshot(); f2.CpuTempC = 79.6;
            Cell cf1 = Painter.Cells(f1, true, Fourth.Disk, false, Palette.For(true))[0], cf2 = Painter.Cells(f2, true, Fourth.Disk, false, Palette.For(true))[0];
            check("QA-01 fmt: 79.4 and 79.6 C both show 175° in °F and share one colour", cf1.Value == "175°" && cf2.Value == "175°" && cf1.Level == cf2.Level && cf1.Level == 0);
            HwSnapshot f3 = new HwSnapshot(); f3.CpuTempC = 79.8;
            check("QA-01 fmt: 176°F (80 C) is amber, 194°F (90 C) is red", Painter.Cells(f3, true, Fourth.Disk, false, Palette.For(true))[0].Level == 1 && Fmt.TempLevel(90, true) == 2 && Fmt.TempLevel(89.6, false) == 2 && Fmt.TempLevel(79.4, false) == 0);
            // QA-02: the card's rates and sizes roll over like the pill's: never "1000 KB/s" or "10.0".
            check("QA-02 fmt: rate rolls over at the shown value", Fmt.Rate(1023999) == "1.0 MB/s" && Fmt.Rate(999.6) == "1.0 KB/s" && Fmt.Rate(10199) == "10 KB/s" && Fmt.Rate(9.94 * 1024) == "9.9 KB/s" && Fmt.Rate(999) == "999 B/s");
            check("QA-02 fmt: 9.96 GB shows 10 GB", Fmt.GB(9.96) == "10 GB" && Fmt.GB(9.94) == "9.9 GB");
            // QA-03: on a vertical taskbar the pill can't be dragged, so a shaky click still pins the card.
            check("QA-03 drag: never starts on a vertical taskbar", !ZOrder.DragStarts(20, 1f, true) && ZOrder.DragStarts(20, 1f, false) && !ZOrder.DragStarts(4, 1f, false));
            // QA-05: error.log stays small when the same error repeats every tick.
            string logF = Path.Combine(Path.GetTempPath(), "hwwidget-selftest-log-" + Guid.NewGuid().ToString("N") + ".log");
            try
            {
                for (int i = 0; i < 400; i++) Program.AppendCapped(logF, new string('x', 99) + "\n", 8192);
                long len = new FileInfo(logF).Length;
                check("QA-05 log: capped instead of growing without limit", len <= 8192 && len > 0 && File.ReadAllText(logF).EndsWith(new string('x', 99) + "\n"));
            }
            finally { try { File.Delete(logF); } catch { } }
            // QA-10: VPN tunnels carry traffic the physical adapter already counts, so they are left out.
            Dictionary<string, double> net = new Dictionary<string, double>();
            net["Intel(R) Wi-Fi 6E AX211 160MHz"] = 1000; net["Tailscale Tunnel"] = 400; net["WireGuard Tunnel"] = 300;
            net["TAP-Windows Adapter V9"] = 200; net["Wintun Userspace Tunnel"] = 100;
            check("QA-10 net: tunnel adapters are not counted twice", HwSampler.SumNet(net) == 1000);
            // QA-11: an empty adapter list or a new GPU LUID is re-read within seconds, not after 5 minutes.
            check("QA-11 gpu: empty list or unknown LUID re-reads adapters after 10 s",
                HwSampler.AdaptersStale(TimeSpan.FromSeconds(30), true, false) && HwSampler.AdaptersStale(TimeSpan.FromSeconds(30), false, true) &&
                !HwSampler.AdaptersStale(TimeSpan.FromSeconds(30), false, false) && !HwSampler.AdaptersStale(TimeSpan.FromSeconds(5), true, true) &&
                HwSampler.AdaptersStale(TimeSpan.FromMinutes(6), false, false));
            check("probe: unknown temperature is a dash", Unit(double.NaN, "C") == "—" && Unit(51, "C") == "51C");
            string tmp = Path.GetFullPath(Path.GetTempPath()), pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            check("helper: task XML sits beside the helper exe", HelperSetup.TaskXmlPath.StartsWith(pf, StringComparison.OrdinalIgnoreCase) && !HelperSetup.TaskXmlPath.StartsWith(tmp, StringComparison.OrdinalIgnoreCase));
            string lockDir = Path.Combine(tmp, "hwwidget-selftest-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(lockDir);
            try
            {
                bool second, again, aclOk;
                using (FileStream first = SensorHelper.TryLock(lockDir))
                {
                    using (FileStream other = SensorHelper.TryLock(lockDir)) second = first != null && other == null;
                    aclOk = first != null;
                    if (first != null)
                    {
                        FileSecurity fsec = File.GetAccessControl(Path.Combine(lockDir, "helper.lock"));
                        aclOk = fsec.AreAccessRulesProtected;
                        foreach (FileSystemAccessRule rule in fsec.GetAccessRules(true, true, typeof(SecurityIdentifier)))
                        {
                            SecurityIdentifier sid = (SecurityIdentifier)rule.IdentityReference;
                            if (rule.AccessControlType == AccessControlType.Allow && !sid.IsWellKnown(WellKnownSidType.LocalSystemSid) && !sid.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid)) aclOk = false;
                        }
                    }
                }
                using (FileStream later = SensorHelper.TryLock(lockDir)) again = later != null;
                check("helper lock: a second copy cannot start, the next one can", second && again);
                check("helper lock: only SYSTEM and Administrators may open it", aclOk);
                check("helper lock: no data folder means no start", SensorHelper.TryLock(Path.Combine(lockDir, "missing")) == null);
            }
            finally { try { Directory.Delete(lockDir, true); } catch { } }

            Native.RECT pillR = new Native.RECT(); pillR.Left = 1164; pillR.Top = 1028; pillR.Right = 1404; pillR.Bottom = 1071;
            Native.RECT barR = new Native.RECT(); barR.Left = 0; barR.Top = 1020; barR.Right = 1920; barR.Bottom = 1080;
            Native.RECT menuR = new Native.RECT(); menuR.Left = 1100; menuR.Top = 700; menuR.Right = 1400; menuR.Bottom = 1060;
            Native.RECT otherBar = new Native.RECT(); otherBar.Left = 1920; otherBar.Top = 1020; otherBar.Right = 3840; otherBar.Bottom = 1080;
            List<KeyValuePair<string, Native.RECT>> above = new List<KeyValuePair<string, Native.RECT>>();
            above.Add(new KeyValuePair<string, Native.RECT>("#32768", menuR));
            check("z-order: a menu over the pill stays on top", !ZOrder.ShellCovers(above, pillR));
            above.Add(new KeyValuePair<string, Native.RECT>("Shell_SecondaryTrayWnd", otherBar));
            check("z-order: another monitor's taskbar is ignored", !ZOrder.ShellCovers(above, pillR));
            above.Add(new KeyValuePair<string, Native.RECT>("Shell_TrayWnd", barR));
            check("z-order: a taskbar raised over the pill is detected", ZOrder.ShellCovers(above, pillR));

            // Widget strip: the pill sits in the shared strip at the top of the primary monitor (pure placement only:
            // the self-test never creates the real strip, which would reserve screen space).
            Native.RECT stripMon = new Native.RECT(); stripMon.Right = 1920; stripMon.Bottom = 1080;
            SolarityWidgets.Strip.RECT sw = new SolarityWidgets.Strip.RECT(); sw.Right = 1920; sw.Bottom = 1080;
            SolarityWidgets.Strip.RECT want = SolarityWidgets.Strip.Wanted(sw, 120);
            check("strip: 40 DIP tall across the top, 50 px at 125%", want.Left == 0 && want.Top == 0 && want.Right == 1920 && want.Bottom == 50);
            Native.RECT strip = new Native.RECT(); strip.Right = 1920; strip.Bottom = 50;
            Size pill5 = Painter.PillSize(5, 1.25f);
            Point sp = ZOrder.PillPoint(strip, strip.Right, pill5, 1.25f, -1, new List<Native.RECT>());
            check("strip: the pill is right-aligned to the strip's edge, no tray area", sp.X == 1920 - 8 - pill5.Width && sp.X + pill5.Width <= 1920);
            check("strip: the pill is centred vertically inside the strip", sp.Y == (50 - pill5.Height) / 2 && sp.Y >= 0 && sp.Y + pill5.Height <= 50);
            List<Native.RECT> others = new List<Native.RECT>();
            Native.RECT o1 = new Native.RECT(); o1.Left = 1700; o1.Top = 4; o1.Right = 1912; o1.Bottom = 46; others.Add(o1);
            Native.RECT o2 = new Native.RECT(); o2.Left = 1400; o2.Top = 4; o2.Right = 1690; o2.Bottom = 46; others.Add(o2);
            Point stacked = ZOrder.PillPoint(strip, strip.Right, pill5, 1.25f, -1, others);
            check("strip: the pill stacks right to left past other pills without overlapping", stacked.X == 1400 - 8 - pill5.Width && stacked.X + pill5.Width < o2.Left);
            check("strip: the hover card opens below a strip at the top", ZOrder.CardY(strip, stripMon, 300, 10, 8) == 50 - 10 + 8);
            Native.RECT taskbar = new Native.RECT(); taskbar.Top = 1020; taskbar.Right = 1920; taskbar.Bottom = 1080;
            Point tp = ZOrder.PillPoint(taskbar, 1700, pill5, 1.25f, -1, new List<Native.RECT>());
            check("strip: without a strip the pill falls back to the taskbar, left of the tray", tp.X == 1700 - 8 - pill5.Width && tp.Y == 1020 + (60 - pill5.Height) / 2);
            check("strip: on a bottom taskbar the card still opens above it", ZOrder.CardY(taskbar, stripMon, 300, 10, 8) == 1020 - 300 + 10 - 8);
            // Quick Settings, Start and the other shell overlays are not full-screen apps (seen: XamlExplorerHostIslandWindow hid the pill).
            check("fullscreen: shell overlay classes are skipped", ZOrder.IsShellClass("XamlExplorerHostIslandWindow") && ZOrder.IsShellClass("ControlCenterWindow") &&
                ZOrder.IsShellClass("MultitaskingViewFrame") && ZOrder.IsShellClass("Shell_TrayWnd") && ZOrder.IsShellClass(SolarityWidgets.Strip.ClassName) && !ZOrder.IsShellClass("Chrome_WidgetWin_1"));
            check("fullscreen: shell processes are skipped, apps are not", ZOrder.IsShellProcess("ShellHost") && ZOrder.IsShellProcess("explorer") && ZOrder.IsShellProcess("searchhost") &&
                ZOrder.IsShellProcess("StartMenuExperienceHost") && ZOrder.IsShellProcess("SnippingTool") && ZOrder.IsShellProcess("ScreenClippingHost") && !ZOrder.IsShellProcess("vlc") && SolarityWidgets.Strip.IsScreenshotProcess("SnippingTool") && SolarityWidgets.Strip.IsScreenshotProcess("screenclippinghost") && !SolarityWidgets.Strip.IsScreenshotProcess("vlc") && !ZOrder.IsShellProcess(""));

            check("install: gate passes only a clean report", SelfInstall.GatePasses("48 passed, 0 failed") && !SelfInstall.GatePasses("47 passed, 1 failed") && !SelfInstall.GatePasses(null) && !SelfInstall.GatePasses(""));
            InstallArgs ia = InstallArgs.Parse(new string[] { "--install", "--CPU-TEMP", "--startup", @"C:\x y", "--no-launch" }, 1);
            check("install: arguments parse", ia.CpuTemp && ia.NoLaunch && !ia.KeepHelper && ia.StartupDir == @"C:\x y" && !InstallArgs.Parse(new string[] { "--install" }, 1).CpuTemp);
            check("install: startup shortcut sits in the user's Startup folder", Startup.LinkPath(null) == Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "HW Widget.lnk"));

            Size ps = Painter.PillSize(4, 1.25f);
            check("pill: 192x34 DIP -> 240x43 px at 125%", ps.Width == 240 && ps.Height == 43);
            ps = Painter.PillSize(5, 1.25f);
            check("pill: 5 cells 236x34 DIP -> 295x43 px at 125%", ps.Width == 295 && ps.Height == 43);

            // TC-223 (QA-19): the card tells a screen reader its rows, not only "HW Widget details".
            string cardSaid = Painter.CardAccessibleText(Fake("normal"), false);
            check("TC-223 a11y: the card reads its rows", cardSaid.StartsWith("Temperature 61°C (CPU, ACPI thermal zone CPUZ), CPU 23%") && cardSaid.Contains("Memory 58% (19 of 32 GB in use)") &&
                cardSaid.Contains("GPU 12% (51°C, 1.2 GB VRAM, Quadro RTX 4000 Max-Q)") && cardSaid.Contains("Disk 4%") && cardSaid.EndsWith("Network 178 KB/s download (21 KB/s upload)"));
            cardSaid = Painter.CardAccessibleText(Fake("unknown"), false);
            check("TC-223 a11y: unknown card values are read as unknown", cardSaid.Contains("CPU unknown") && cardSaid.Contains("Memory unknown") && !cardSaid.Contains(Fmt.Dash));
            // Busiest processes: copies merged by name, per-core CPU, small values dropped, biggest first.
            Dictionary<string, double> procCpu = new Dictionary<string, double>();
            procCpu["_Total"] = 800; procCpu["Idle"] = 700; procCpu["chrome"] = 40; procCpu["chrome#1"] = 24; procCpu["Code"] = 30; procCpu["svchost"] = 2; procCpu["notepad.exe"] = 16;
            TopProc[] topCpu = TopList.Top(procCpu, 3, 0.5, 8);
            check("top: copies merged, per core, _Total and Idle skipped", topCpu.Length == 3 && topCpu[0].Name == "chrome" && topCpu[0].Value == 8 && topCpu[1].Name == "Code" && topCpu[2].Name == "notepad");
            check("top: under the minimum is dropped (svchost 0.25%)", TopList.Top(procCpu, 9, 0.5, 8).Length == 3);
            check("top: a name ending in # and letters keeps them", TopList.BaseName("C#Tool") == "C#Tool" && TopList.BaseName("svchost#12") == "svchost");
            Dictionary<string, double> eng = new Dictionary<string, double>();
            eng["pid_1200_luid_0x00000000_0x0000D1B7_phys_0_eng_0_engtype_3D"] = 20; eng["pid_1200_luid_0x00000000_0x0000D1B7_phys_0_eng_0_engtype_3D#1"] = 5;
            eng["pid_1200_luid_0x00000000_0x0000D1B7_phys_0_eng_3_engtype_VideoDecode"] = 10; eng["pid_88_luid_0x00000000_0x0000D1B7_phys_0_eng_3_engtype_VideoDecode"] = 4;
            eng["pid_0_luid_0x00000000_0x0000D1B7_phys_0_eng_0_engtype_3D"] = 50; eng["pid_77_luid_0x00000000_0x0000AAAA_phys_0_eng_0_engtype_3D"] = 9;
            Dictionary<string, Dictionary<int, double>> gp = TopList.GpuByPid(eng);
            check("top gpu: per adapter and process, busiest engine, pid 0 skipped", gp.Count == 2 && gp["0x00000000_0x0000D1B7"][1200] == 25 && gp["0x00000000_0x0000D1B7"][88] == 4 &&
                !gp["0x00000000_0x0000D1B7"].ContainsKey(0) && gp["0x00000000_0x0000AAAA"][77] == 9);
            check("fmt: process memory in MB, then GB", Fmt.Bytes(640 * 1048576.0) == "640 MB" && Fmt.Bytes(999.6 * 1048576) == "1.0 GB" && Fmt.Bytes(4.1 * 1073741824) == "4.1 GB");
            List<Painter.Row> topRows = Painter.CardRows(Fake("top"), false, Palette.For(true));
            check("card: the 5 busiest programs under CPU, Memory, GPU and Disk", TopList.Count == 5 && topRows[1].Top.Count == 5 && topRows[1].Top[0][0] == "chrome" && topRows[1].Top[0][1] == "9%" &&
                topRows[2].Top.Count == 5 && topRows[2].Top[2][1] == "640 MB" && topRows[3].Top.Count == 5 && topRows[4].Top.Count == 0 && topRows[5].Top.Count == 5 && topRows[5].Top[0][1] == "5.9 MB/s" &&
                topRows[5].Sub.Contains("apps by data read"));
            check("card: the 5 programs with the most connections under Network, said honestly", topRows[6].Top.Count == 5 && topRows[6].Top[0][0] == "chrome" && topRows[6].Top[0][1] == "48 connections" &&
                topRows[6].Top[4][1] == "1 connection" && topRows[6].ListTitle == "Network · programs by open connections" && topRows[6].Sub.Contains("apps by open connections"));
            HwSnapshot noBusy = Fake("top"); noBusy.CpuBusyPercent = double.NaN;
            check("card: CPU says its busy time first, beside Utility, and only the name without it", topRows[1].Value == "23%" &&
                topRows[1].Sub == "Busy 15% · Utility counts turbo · Intel Core i7-10850H" && Painter.ShortCpu("Intel(R) Core(TM) Ultra 7 258V") == "Intel Core Ultra 7 258V" && Painter.CardRows(noBusy, false, Palette.For(true))[1].Sub == noBusy.CpuName);
            check("card: the 5 hottest sensors under Temperature", topRows[0].Top.Count == 5 && topRows[0].Top[0][0].StartsWith("GPU") && topRows[0].Top[0][1] == "66°C" && topRows[0].ListTitle == "Temperature · hottest sensors");
            check("card: per-core CPU, each drive and each adapter", topRows[1].Cores.Length == 16 && topRows[5].Details.Count == 2 && topRows[5].Details[0].Value == "402 of 476 GB used · 4% busy" &&
                topRows[5].Details[1].Value == "1720 of 1863 GB used" && topRows[6].Details.Count == 2 && topRows[6].Details[0].Value.StartsWith("↓ " + Fmt.Rate(176e3)));
            string topSaid = Painter.CardAccessibleText(Fake("top"), false);
            check("a11y: the card reads the busiest processes, hottest sensors and connections", topSaid.Contains("CPU 23% (Busy 15%, Utility counts turbo, Intel Core i7-10850H), top: chrome 9%, Code 6%, MsMpEng 2%, Teams 2%, explorer 1%") &&
                topSaid.Contains("top: OneDrive 5.9 MB/s") && topSaid.Contains("hottest: GPU") && topSaid.Contains("by connections: chrome 48 connections"));
            SizeRuleChecks(check);
            // TC-232 (QA-13): a VM's own network adapters count; the host's Hyper-V switch adapter and other virtual adapters don't.
            Dictionary<string, double> vmNet = new Dictionary<string, double>();
            vmNet["Microsoft Hyper-V Network Adapter"] = 1000; vmNet["Microsoft Hyper-V Network Adapter _2"] = 200;
            check("TC-232 net: a VM's Hyper-V network adapters count", HwSampler.SumNet(vmNet) == 1200);
            Dictionary<string, double> hostNet = new Dictionary<string, double>();
            hostNet["Intel[R] Ethernet Connection [16] I219-LM"] = 1000; hostNet["Hyper-V Virtual Ethernet Adapter"] = 1000; hostNet["Hyper-V Virtual Ethernet Adapter _2"] = 50;
            hostNet["Hyper-V Virtual Switch Extension Adapter"] = 5; hostNet["VMware Virtual Ethernet Adapter for VMnet8"] = 30; hostNet["VirtualBox Host-Only Ethernet Adapter"] = 20;
            hostNet["Microsoft Wi-Fi Direct Virtual Adapter _2"] = 10; hostNet["PANGP Virtual Ethernet Adapter"] = 400;
            check("TC-232 net: the host's Hyper-V switch adapter and other virtual adapters stay out", HwSampler.SumNet(hostNet) == 1000);
            // TC-235 (QA-20): fonts and string formats are made once, and a pill that would look the same is not drawn again.
            Palette dp = Palette.For(true);
            Cell[] frame = Painter.Cells(Fake("normal"), false, Fourth.Auto, true, dp);
            using (Bitmap first1 = Painter.Pill(frame, dp, 1.25f, false)) { }
            using (Bitmap first2 = Painter.Card(Fake("normal"), false, dp, 1.25f, false)) { }
            int fontsBefore = Painter.FontsMade, formatsBefore = Painter.FormatsMade;
            using (Bitmap next1 = Painter.Pill(frame, dp, 1.5f, true)) { }
            using (Bitmap next2 = Painter.Card(Fake("hot"), true, Palette.For(false), 2f, true)) { }
            check("TC-235 render: no new fonts or string formats after the first frame", Painter.FontsMade == fontsBefore && Painter.FormatsMade == formatsBefore);
            string key = Painter.PillKey(frame, dp, 1.25f, false);
            check("TC-235 render: an identical frame is not drawn again", key == Painter.PillKey(Painter.Cells(Fake("normal"), false, Fourth.Auto, true, dp), dp, 1.25f, false));
            Cell[] recoloured = Painter.Cells(Fake("normal"), false, Fourth.Auto, true, dp); recoloured[1].ValueColor = Color.Red;
            Cell[] longer = Painter.Cells(Fake("normal"), false, Fourth.Auto, true, dp); longer[4].Frac += 0.01;
            check("TC-235 render: a theme, DPI, hover, colour, bar or value change is drawn",
                key != Painter.PillKey(Painter.Cells(Fake("normal"), false, Fourth.Auto, true, Palette.For(false)), Palette.For(false), 1.25f, false) &&
                key != Painter.PillKey(frame, dp, 1.5f, false) && key != Painter.PillKey(frame, dp, 1.25f, true) &&
                key != Painter.PillKey(recoloured, dp, 1.25f, false) && key != Painter.PillKey(longer, dp, 1.25f, false) &&
                key != Painter.PillKey(Painter.Cells(Fake("warm"), false, Fourth.Auto, true, dp), dp, 1.25f, false));
            // TC-243 (QA-25): settings values are read in any case, like the keys.
            check("TC-243 settings: fourth=GPU and Fourth = Disk are read in any case",
                Settings.Parse(new string[] { "fourth=GPU" }).FourthMetric == Fourth.Gpu && Settings.Parse(new string[] { "FOURTH = Disk" }).FourthMetric == Fourth.Disk &&
                Settings.Parse(new string[] { "fourth=gpu" }).FourthMetric == Fourth.Gpu && Settings.Parse(new string[] { "fourth=other" }).FourthMetric == Fourth.Auto);
            Settings parsed = Settings.Parse(new string[] { "interval=5", "unit=f", "offset=12", "download=OFF", "no equals sign" });
            check("TC-243 settings: the other keys still parse", parsed.IntervalSec == 5 && parsed.Fahrenheit && parsed.OffsetFromRight == 12 && !parsed.Download && parsed.FourthMetric == Fourth.Auto);
            // TC-246 (QA-02): a self-test that stops with an exception fails the install gate (exit 3) instead of crashing.
            string gateReport = Path.Combine(tmp, "hwwidget-selftest-gate-" + Guid.NewGuid().ToString("N") + ".txt");
            try
            {
                bool gateThrew = false, gateOk = true;
                try { gateOk = SelfInstall.RunGate(delegate(string f) { throw new InvalidOperationException("self-test stopped"); }, gateReport); }
                catch { gateThrew = true; }
                check("TC-246 install: a self-test that throws fails the gate instead of crashing", !gateThrew && !gateOk);
                File.WriteAllText(gateReport, "9 passed, 0 failed");
                bool fresh = SelfInstall.RunGate(delegate(string f) { File.WriteAllLines(f, new string[] { "PASS x", "1 passed, 0 failed" }); return 0; }, gateReport);
                File.WriteAllText(gateReport, "9 passed, 0 failed");
                bool stale = SelfInstall.RunGate(delegate(string f) { return 0; }, gateReport);
                check("TC-246 install: the gate passes only a fresh clean report", fresh && !stale);
            }
            finally { try { File.Delete(gateReport); } catch { } }
            // TC-250 (QA-12): the install finds its own exe and report also in a folder named like p%41q.
            check("TC-250 install: the exe path is the real file, also in a folder with %41 in its name", File.Exists(SelfInstall.ExePath));
            // TC-259 (QA-18): every light-mode text colour reaches 4.5:1 on the pill and card backgrounds; dark mode is unchanged.
            Palette lp = Palette.For(false);
            Color[] lightBgs = { Palette.Hex("#FFFFFF"), Palette.Hex("#EEF1F8"), Palette.Hex("#F3F5FB") };
            List<Color> tints = new List<Color>();
            foreach (Color accent in new Color[] { Painter.CpuA, Painter.CpuB, Painter.RamA, Painter.RamB, Painter.GpuA, Painter.GpuB, Painter.DskA, Painter.DskB, Painter.NetA, Painter.NetB })
                tints.Add(Painter.LabelTint(accent, lp));
            foreach (Cell lc in Painter.Cells(Fake("normal"), false, Fourth.Auto, true, lp)) { tints.Add(lc.LabelColor); tints.Add(lc.ValueColor); }
            double lowest = MinContrast(tints, lightBgs);
            check("TC-259 contrast: light label tints of every accent reach 4.5:1 (lowest " + lowest.ToString("0.00", CultureInfo.InvariantCulture) + ")", lowest >= 4.5);
            List<Color> tempColours = new List<Color>();
            foreach (double tv in new double[] { double.NaN, 20, 35, 42, 50, 57, 65, 70, 75, 79, 82, 85, 90, 95, 105 })
            {
                HwSnapshot ts = new HwSnapshot(); ts.CpuTempC = tv;
                Cell tcell = Painter.Cells(ts, false, Fourth.Disk, false, lp)[0];
                tempColours.Add(tcell.LabelColor);
                if (!double.IsNaN(tv)) { tempColours.Add(tcell.ValueColor); tempColours.Add(Painter.CardRows(ts, false, lp)[0].ValueColor); }
            }
            lowest = MinContrast(tempColours, lightBgs);
            check("TC-259 contrast: light temperature colours and the unknown grey reach 4.5:1 (lowest " + lowest.ToString("0.00", CultureInfo.InvariantCulture) + ")", lowest >= 4.5);
            lowest = MinContrast(new Color[] { lp.Warn, lp.Crit, Painter.PinnedColor(lp) }, lightBgs);
            check("TC-259 contrast: light warn, crit and Pinned reach 4.5:1 (lowest " + lowest.ToString("0.00", CultureInfo.InvariantCulture) + ")", lowest >= 4.5);
            check("TC-259 contrast: dark warn and Pinned are unchanged, crit is red #FCA5A5 (no pink)", Painter.PinnedColor(dp).ToArgb() == Palette.Hex("#A78BFA").ToArgb() &&
                dp.Warn.ToArgb() == Palette.Hex("#FCD34D").ToArgb() && dp.Crit.ToArgb() == Palette.Hex("#FCA5A5").ToArgb());
            // TC-264 (QA-22): ages come from a monotonic clock, and a clock that steps back never freezes a re-read.
            check("TC-264 clock: a re-read stays due when the clock steps back", HwSampler.Due(1000, 600000, 3000) && HwSampler.Due(6000, 3000, 3000) && !HwSampler.Due(5000, 3000, 3000));
            check("TC-264 gpu: a negative adapter-list age re-reads the adapters", HwSampler.AdaptersStale(TimeSpan.FromMinutes(-30), false, false) && HwSampler.AdaptersStale(TimeSpan.FromSeconds(-1), true, false));
            // TC-265 (QA-24): NVML's device 0 stands for a GPU only when there is exactly 1 NVIDIA GPU, and a failed open is tried again.
            check("TC-265 gpu: the NVML temperature is used only with exactly 1 NVIDIA GPU",
                HwSampler.NvmlFits(new string[] { "NVIDIA Quadro RTX 4000 with Max-Q Design", "Intel(R) UHD Graphics" }) &&
                !HwSampler.NvmlFits(new string[] { "NVIDIA GeForce RTX 4090", "NVIDIA GeForce RTX 3060" }) && !HwSampler.NvmlFits(new string[] { "Intel(R) Arc(TM) Graphics" }));
            check("TC-265 gpu: a failed NVML open is tried again after 10 s, doubling up to 10 minutes",
                HwSampler.NvmlRetryMs(1) == 10000 && HwSampler.NvmlRetryMs(2) == 20000 && HwSampler.NvmlRetryMs(3) == 40000 && HwSampler.NvmlRetryMs(7) == 600000 && HwSampler.NvmlRetryMs(1000) == 600000);
            // TC-309 (QA-05): a helper install that fails after the copy leaves no helper exe, so the menu offers Enable again.
            string helperBox = Path.Combine(tmp, "hwwidget-selftest-helper-" + Guid.NewGuid().ToString("N"));
            try
            {
                string hsrc = Path.Combine(helperBox, "source.bin"), hbin = Path.Combine(helperBox, "bin"), hexe = Path.Combine(hbin, "helper.bin"), hkeep = Path.Combine(hbin, "keep.txt");
                Directory.CreateDirectory(helperBox);
                File.WriteAllText(hsrc, "x");
                bool removed = HelperSetup.CopyThen(hsrc, hbin, hexe, delegate { return 3; }) == 3 && !File.Exists(hexe) && !Directory.Exists(hbin);
                bool threw = false;
                try { HelperSetup.CopyThen(hsrc, hbin, hexe, delegate { throw new IOException("stopped"); }); }
                catch (IOException) { threw = true; }
                check("TC-309 helper: a failed install removes the copied exe and its empty folder", removed && threw && !File.Exists(hexe) && !Directory.Exists(hbin));
                Directory.CreateDirectory(hbin);
                File.WriteAllText(hkeep, "x");
                bool kept = HelperSetup.CopyThen(hsrc, hbin, hexe, delegate { return 4; }) == 4 && !File.Exists(hexe) && File.Exists(hkeep);
                check("TC-309 helper: a folder with other files stays, and a good install keeps the exe", kept && HelperSetup.CopyThen(hsrc, hbin, hexe, delegate { return 0; }) == 0 && File.Exists(hexe));
                // A reinstall that fails also removes the old scheduled task: Uninstall no longer sees a helper without its exe.
                int undone = 0;
                bool undoOnFail = HelperSetup.CopyThen(hsrc, hbin, hexe, delegate { return 6; }, delegate { undone++; }) == 6 && undone == 1;
                bool undoOnThrow = false;
                try { HelperSetup.CopyThen(hsrc, hbin, hexe, delegate { throw new IOException("stopped"); }, delegate { undone++; }); }
                catch (IOException) { undoOnThrow = undone == 2; }
                bool keptOnOk = HelperSetup.CopyThen(hsrc, hbin, hexe, delegate { return 0; }, delegate { undone++; }) == 0 && undone == 2;
                check("TC-309 helper: a failed install also removes its scheduled task, a good one keeps it", undoOnFail && undoOnThrow && keptOnOk);
            }
            finally { try { Directory.Delete(helperBox, true); } catch { } }
            // TC-310 (QA-06): a failed shortcut still asks for the helper; both failing is exit 8.
            bool asked = false, askedAnyway = false;
            int both = SelfInstall.Outcome(false, true, delegate { asked = true; return false; });
            check("TC-310 install: a failed shortcut still asks for the helper, and both failing exit 8", asked && both == 8);
            check("TC-310 install: exit codes 0, 4 and 7 as before, and no helper without --cpu-temp",
                SelfInstall.Outcome(true, false, delegate { askedAnyway = true; return false; }) == 0 && SelfInstall.Outcome(false, false, delegate { askedAnyway = true; return false; }) == 4 && !askedAnyway &&
                SelfInstall.Outcome(true, true, delegate { return true; }) == 0 && SelfInstall.Outcome(false, true, delegate { return true; }) == 4 && SelfInstall.Outcome(true, true, delegate { return false; }) == 7);
            // The menu's Uninstall item finds the uninstaller from the saved install folder or from windows\bin, else stays off.
            string unBox = Path.Combine(tmp, "hwwidget-selftest-uninst-" + Guid.NewGuid().ToString("N"));
            try
            {
                string repoBox = Path.Combine(unBox, "repo"), binBox = Path.Combine(repoBox, "windows\\bin"), setBox = Path.Combine(unBox, "settings"), emptyBox = Path.Combine(unBox, "elsewhere");
                Directory.CreateDirectory(binBox); Directory.CreateDirectory(setBox); Directory.CreateDirectory(emptyBox);
                string cmdFile = Path.Combine(repoBox, Uninstaller.CmdName);
                File.WriteAllText(cmdFile, "@echo off\r\n");
                bool none = Uninstaller.Find(setBox, emptyBox) == null;
                bool fromBin = Uninstaller.Find(setBox, binBox) == cmdFile;
                File.WriteAllText(Path.Combine(setBox, Uninstaller.SourceFile), repoBox + "\r\n");
                bool fromSaved = Uninstaller.Find(setBox, emptyBox) == cmdFile;
                File.WriteAllText(Path.Combine(setBox, Uninstaller.SourceFile), Path.Combine(unBox, "gone"));
                bool staleSaved = Uninstaller.Find(setBox, emptyBox) == null;
                ProcessStartInfo upsi = Uninstaller.StartInfo(cmdFile);
                check("TC-311 menu: Uninstall finds the uninstaller from the saved folder or windows\\bin, and is off without one",
                    none && fromBin && fromSaved && staleSaved && upsi.FileName == "cmd.exe" && upsi.Arguments.Contains(Uninstaller.CmdName) && upsi.WorkingDirectory == repoBox);
            }
            finally { try { Directory.Delete(unBox, true); } catch { } }
            check("TC-312 menu: About shows a 3-part version and the repo link", System.Text.RegularExpressions.Regex.IsMatch(AppInfo.Version, @"^\d+\.\d+\.\d+$") && AppInfo.HomeUrl.StartsWith("https://github.com/Solarity-AI/"));
            ToolStripItem[] aboutBlock = WidgetForm.AboutBlock(true, null);
            check("TC-318 menu: the About block ends with the maker's line, which opens solarityai.com, then Exit",
                aboutBlock.Length == 3 && aboutBlock[0].Text.StartsWith("About (version ") && aboutBlock[1].Text == "by Solarity AI · solarityai.com"
                && aboutBlock[1].ToolTipText == "https://solarityai.com" && AppInfo.SiteUrl == "https://solarityai.com" && aboutBlock[2].Text == "Exit");
            foreach (ToolStripItem it in aboutBlock) it.Dispose();
            Assembly exe = typeof(AppInfo).Assembly;
            FileVersionInfo fvi = FileVersionInfo.GetVersionInfo(exe.Location);
            check("TC-319 exe details: company Solarity AI LLC, a © Solarity AI LLC copyright and the app's version",
                fvi.CompanyName == "Solarity AI LLC" && fvi.LegalCopyright == "© 2026 Solarity AI LLC" && fvi.ProductName == "HW Widget"
                && fvi.FileVersion == AppInfo.Version + ".0" && fvi.ProductVersion == AppInfo.Version);
            // The CPU temperature helper's reading counts only from the installed helper's folder owned by Administrators or SYSTEM.
            SecurityIdentifier me = WindowsIdentity.GetCurrent().User;
            bool meSystem = me.IsWellKnown(WellKnownSidType.LocalSystemSid);
            string readingBox = Path.Combine(tmp, "hwwidget-selftest-reading-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(readingBox);
            try
            {
                // The folder owned by this user; a temp folder whose owner can't be set skips only those assertions.
                bool userOwned = false;
                try
                {
                    DirectorySecurity owner = Directory.GetAccessControl(readingBox, AccessControlSections.Owner);
                    owner.SetOwner(me);
                    Directory.SetAccessControl(readingBox, owner);
                    userOwned = !meSystem;
                }
                catch { }
                long nowRead = HelperFile.UnixMs(DateTime.UtcNow);
                File.WriteAllText(Path.Combine(readingBox, "cpu-temp.txt"), HelperFile.Format(nowRead, 74, "x"));
                check("helper reading: only a folder owned by Administrators or SYSTEM counts" + (userOwned ? "" : " (user-owned folder part skipped)"),
                    HelperFile.OwnerTrusted(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null)) && HelperFile.OwnerTrusted(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null)) &&
                    !HelperFile.OwnerTrusted(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null)) && !HelperFile.OwnerTrusted(null) &&
                    (!userOwned || !HelperFile.AdminOwned(readingBox)) && !HelperFile.AdminOwned(Path.Combine(readingBox, "missing")));
                string hsrc2;
                check("helper reading: only from the installed helper's admin-owned folder",
                    (!userOwned || double.IsNaN(HelperFile.ReadFrom(readingBox, true, nowRead, out hsrc2))) && double.IsNaN(HelperFile.ReadFrom(readingBox, false, nowRead, out hsrc2)));
            }
            finally { try { Directory.Delete(readingBox, true); } catch { } }

            WaveTwoChecks(check);
            WaveThreeChecks(check);
            HelperChecks(check);
            StaleAndWatchdogChecks(check);

            lines.Add(string.Format("{0} passed, {1} failed", pass, fail));
            File.WriteAllLines(outFile, lines.ToArray());
            return fail == 0 ? 0 : 1;
        }
    }
}
