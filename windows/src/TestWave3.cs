// SPDX-FileCopyrightText: 2026 Solarity AI LLC <https://solarityai.com>
// SPDX-License-Identifier: LicenseRef-Solarity-AI-Use
// HW Widget for Windows - self-test checks and render data for wave 3 (2026-11-28): the trend chart and its
// history, "Show all programs", and the live reload of settings.ini. No check touches the real data folder.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Text;

namespace HwWidget
{
    internal static partial class TestModes
    {
        // A fixed clock, so every run draws the same chart: 2026-11-28 15:00 UTC.
        internal const long FakeNow = 1795878000;

        // 15 days of made-up 5-minute averages: a daily rhythm, a busy hour 3 hours ago and a 2-hour sleep 9 hours ago.
        internal static TrendHistory FakeTrend(bool hot)
        {
            TrendHistory h = new TrendHistory(null);
            for (long t = FakeNow - TrendHistory.KeepDays * 86400L + 600; t <= FakeNow; t += 300)
            {
                double hours = (FakeNow - t) / 3600.0;
                if (hours > 9 && hours < 11) continue;
                double cpu = 18 + 12 * Math.Sin(t / 7200.0) + 6 * Math.Sin(t / 1300.0);
                if (hours > 2.5 && hours < 3.5) cpu = hot ? 97 : 84;
                if (hours > 200 && hours < 201) cpu = 98;
                cpu = Math.Max(1, Math.Min(100, cpu));
                double ram = 52 + 8 * Math.Sin(t / 20000.0) + (hours > 2.5 && hours < 3.5 ? 18 : 0);
                double gpu = Math.Max(0, 8 + 10 * Math.Sin(t / 5000.0) + (hours > 5 && hours < 6 ? 45 : 0));
                h.Add(t, cpu, 44 + cpu * (hot ? 0.5 : 0.32), Math.Min(100, ram), Math.Min(100, gpu));
            }
            return h;
        }

        static void SaveOnWall(Bitmap card, bool dark, string file)
        {
            using (Bitmap canvas = new Bitmap(card.Width + 40, card.Height + 40, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(canvas))
                {
                    using (System.Drawing.Drawing2D.LinearGradientBrush wall = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0, 0, canvas.Width, canvas.Height),
                        dark ? Palette.Hex("#0B1026") : Palette.Hex("#DCE6F5"), dark ? Palette.Hex("#1A2440") : Palette.Hex("#E6EEF5"), 60f))
                        g.FillRectangle(wall, 0, 0, canvas.Width, canvas.Height);
                    g.DrawImage(card, 20, 20, card.Width, card.Height);
                }
                canvas.Save(file, ImageFormat.Png);
            }
        }

        // Every control's window, as when the form is shown, so a render draws the search bar too.
        static void MakeHandles(System.Windows.Forms.Control c)
        {
            IntPtr h = c.Handle;
            foreach (System.Windows.Forms.Control k in c.Controls) MakeHandles(k);
            c.PerformLayout();
        }

        static string NewBox(string what)
        {
            string d = Path.Combine(Path.GetTempPath(), "hwwidget-selftest-" + what + "-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(d);
            return d;
        }

        static void WaveThreeChecks(Action<string, bool> check)
        {
            TrendChecks(check);
            ProcViewChecks(check);
            ReloadChecks(check);
        }

        static void TrendChecks(Action<string, bool> check)
        {
            check("trend: readings fall into 5-minute buckets", TrendHistory.Bucket(1800000000) == 30000000 && TrendHistory.Bucket(1800000299) == 30000000 && TrendHistory.Bucket(1800000300) == 30000005);
            TrendHistory m = new TrendHistory(null);
            bool open = !m.Add(1800000000, 10, 50) && !m.Add(1800000100, 30, double.NaN) && !m.Add(1800000200, double.NaN, 60);
            bool closed = m.Add(1800000300, 90, 70);
            check("trend: a bucket stores the average once it closes (unknown values left out)", open && closed && m.Points.Count == 1 && m.Points[0].Min == 30000000 && m.Points[0].Cpu == 20 && m.Points[0].Temp == 55);
            TrendPoint p;
            check("trend: a row is written and read back, an unknown temperature left empty",
                TrendHistory.Format(new TrendPoint(30000000, 23.44, double.NaN)) == "30000000,23.4,,," && TrendHistory.Parse("30000000,23.4,", out p) && p.Cpu == 23.4 && double.IsNaN(p.Temp) && double.IsNaN(p.Ram));
            check("trend: memory and GPU are kept too, and rows from before them still load",
                TrendHistory.Format(new TrendPoint(30000000, 23.44, 61, 58.04, double.NaN)) == "30000000,23.4,61,58," && TrendHistory.Parse("30000000,10,50,60,70", out p) && p.Ram == 60 && p.Gpu == 70 &&
                TrendHistory.Parse("30000000,,,60,", out p) && p.Ram == 60 && double.IsNaN(p.Cpu) && !TrendHistory.Parse("30000000,10,50,160,7", out p) && !TrendHistory.Parse("30000000,10,50,60", out p));
            TrendHistory rg = new TrendHistory(null);
            rg.Add(1800000000, 10, 50, 40, 20); rg.Add(1800000100, 30, 50, 60, double.NaN); rg.Add(1800000300, 1, 1, 1, 1);
            check("trend: memory and GPU average per 5 minutes like CPU", rg.Points.Count == 1 && rg.Points[0].Ram == 50 && rg.Points[0].Gpu == 20 && rg.Points[0].Value(2) == 50 && rg.Points[0].Value(3) == 20);
            check("trend: damaged rows are skipped",
                !TrendHistory.Parse("x,1,2", out p) && !TrendHistory.Parse("30000001,5,5", out p) && !TrendHistory.Parse("30000000,150,5", out p) &&
                !TrendHistory.Parse("30000000,,", out p) && !TrendHistory.Parse("30000000,1", out p) && !TrendHistory.Parse("", out p));

            TrendHistory f = FakeTrend(false);
            check("trend: 15 days of 5-minute averages stay within 4,320 rows", f.Points.Count <= TrendHistory.MaxRows && f.Points.Count > 4000 && f.Points[0].Min >= FakeNow / 60 - TrendHistory.KeepDays * 1440);
            TrendView v = f.View(FakeNow);
            check("trend: the card shows the last 24 hours with their peak, the 15-day peak and 15 days kept",
                v.Points.Count > 250 && v.Points.Count <= 289 && v.Points[0].Min + TrendHistory.BucketMin > v.FromMin && v.PeakCpu == 84 && v.LongPeakCpu == 98 && v.Days == 15);
            List<List<TrendPoint>> runs = TrendHistory.Runs(v.Points, false);
            check("trend: the 2-hour sleep breaks the line in 2", runs.Count == 2);
            List<float[]> nd = Painter.NoDataGaps(v, new System.Drawing.RectangleF(0, 0, 240, 100));
            check("trend: the 2-hour sleep gets 1 \"no data\" band about 2/24 of the chart wide (" + nd.Count + " band(s))",
                nd.Count == 1 && nd[0][1] - nd[0][0] > 15 && nd[0][1] - nd[0][0] < 25);
            List<TrendPoint> gaps = new List<TrendPoint> { new TrendPoint(100, 1, 1), new TrendPoint(105, 2, double.NaN), new TrendPoint(120, 3, 3), new TrendPoint(140, 4, 4) };
            check("trend: a gap over 15 minutes or an unknown value starts a new run", TrendHistory.Runs(gaps, false).Count == 2 && TrendHistory.Runs(gaps, true).Count == 3);
            check("trend: the peaks read in the chosen unit; 1 day kept has no long peak",
                Painter.TrendPeak(v, false) == "Peak 84% CPU · " + Fmt.Pct(v.PeakRam) + " RAM · " + Fmt.Pct(v.PeakGpu) + " GPU · " + Fmt.TempLong(v.PeakTemp, false) &&
                v.PeakRam >= 70 && v.PeakGpu >= 50 && Painter.TrendPeak(v, true).EndsWith("°F") && TrendHistory.Runs(v.Points, 2).Count == 2 &&
                Painter.TrendLongPeak(v, false).StartsWith("15-day peak 98% CPU · ") && Painter.TrendLongPeak(new TrendView(), false) == "");

            Palette dp = Palette.For(true);
            TrendView one = new TrendView(); one.Points.Add(new TrendPoint(30000000, 5, 50));
            using (Bitmap plain = Painter.Card(Fake("normal"), false, dp, 1f, false, null))
            using (Bitmap with = Painter.Card(Fake("normal"), false, dp, 1f, false, null, v))
            using (Bitmap single = Painter.Card(Fake("normal"), false, dp, 1f, false, null, one))
            {
                List<Painter.Row> cr = Painter.CardRows(Fake("normal"), false, dp);
                Painter.CardLayout cw = Painter.Layout(cr, true, false, 1536, 912), cn = Painter.Layout(cr, false, false, 1536, 912);
                check("card: the chart fills the card's spare height (frame " + cw.Plot + " DIP) and the card keeps its fixed height; under 2 averages it is left out",
                    with.Height == plain.Height && single.Height == plain.Height && cw.Plot >= 90 && cn.Plot == 0 && !Painter.HasTrend(null));
            }

            // The file: old, future, out-of-order and damaged rows are dropped on load and the file is rewritten.
            string box = NewBox("trend");
            try
            {
                string path = Path.Combine(box, "history.csv");
                long nowMin = FakeNow / 60 - (FakeNow / 60) % 5;
                StringBuilder sb = new StringBuilder();
                sb.Append((nowMin - 16 * 1440).ToString(CultureInfo.InvariantCulture)).Append(",5,40\r\n");   // older than 15 days
                sb.Append((nowMin - 60).ToString(CultureInfo.InvariantCulture)).Append(",10,50\r\n");
                sb.Append("garbage\r\n");
                sb.Append((nowMin - 65).ToString(CultureInfo.InvariantCulture)).Append(",11,51\r\n");        // out of order
                sb.Append((nowMin - 30).ToString(CultureInfo.InvariantCulture)).Append(",12,52\r\n");
                sb.Append((nowMin + 600).ToString(CultureInfo.InvariantCulture)).Append(",13,53\r\n");       // from the future
                File.WriteAllText(path, sb.ToString());
                TrendHistory h = new TrendHistory(path);
                h.Load(FakeNow);
                string[] after = File.ReadAllLines(path);
                check("trend: load drops old, future, out-of-order and damaged rows and rewrites the file",
                    h.Points.Count == 2 && h.Points[0].Cpu == 10 && h.Points[1].Cpu == 12 && after.Length == 2 && h.FileRows == 2);
                h.Add(FakeNow, 20, 60);
                h.Add(FakeNow + 300, 20, 60);
                check("trend: a closed bucket is appended to the file", File.ReadAllLines(path).Length == 3 && h.FileRows == 3);

                // While running: a day's worth of stale rows rewrites the file without them.
                sb = new StringBuilder();
                long start = nowMin - TrendHistory.KeepDays * 1440 + 5;
                for (long mm = start; mm <= nowMin; mm += 5) sb.Append(mm.ToString(CultureInfo.InvariantCulture)).Append(",7,47\r\n");
                File.WriteAllText(path, sb.ToString());
                TrendHistory r = new TrendHistory(path);
                r.Load(FakeNow);
                int before = r.FileRows;
                long later = FakeNow + 2 * 86400L;
                r.Add(later - 300, 9, 49);
                r.Add(later, 9, 49);
                int lines = File.ReadAllLines(path).Length;
                check("trend: while running, rows past 15 days leave memory and the file", before == TrendHistory.MaxRows && r.Points.Count < TrendHistory.MaxRows - 500 && lines == r.Points.Count && r.FileRows == lines);
            }
            finally { try { Directory.Delete(box, true); } catch { } }
        }

        internal static List<ProcRow> FakeProcs()
        {
            Dictionary<string, double> cpu = new Dictionary<string, double>(), mem = new Dictionary<string, double>(), read = new Dictionary<string, double>();
            string[] names = { "chrome", "chrome#1", "chrome#2", "Code", "Code#1", "Teams", "MsMpEng", "OneDrive", "explorer", "dwm", "svchost", "svchost#1", "svchost#2", "svchost#3", "_Total", "Idle" };
            double[] c = { 52, 20, 3, 31, 6, 4, 11, 0.4, 1.2, 9, 0.2, 0.1, 0.3, 0, 800, 600 };
            double[] mb = { 1900, 820, 310, 760, 240, 1350, 280, 120, 210, 160, 60, 40, 30, 20, 9000, 0 };
            double[] rd = { 140e3, 0, 0, 22e3, 0, 0, 1.6e6, 6.2e6, 0, 0, 0, 3e3, 0, 0, 9e6, 0 };
            for (int i = 0; i < names.Length; i++) { cpu[names[i]] = c[i]; mem[names[i]] = mb[i] * 1048576; read[names[i]] = rd[i]; }
            List<ProcRow> rows = ProcView.Merge(cpu, mem, read, 8);
            foreach (ProcRow r in rows) r.Gpu = r.Name == "dwm" ? 7 : r.Name == "chrome" ? 4 : 0;
            return rows;
        }

        static ProcRow Find(List<ProcRow> rows, string name) { return rows.Find(delegate(ProcRow r) { return r.Name == name; }); }

        static void ProcViewChecks(Action<string, bool> check)
        {
            List<ProcRow> rows = FakeProcs();
            ProcRow chrome = Find(rows, "chrome");
            check("all programs: copies merge by name, CPU is per core, _Total and Idle are left out",
                rows.Count == 8 && chrome != null && chrome.Copies == 3 && Math.Abs(chrome.Cpu - 75 / 8.0) < 1e-9 && Math.Abs(chrome.Mem - 3030 * 1048576.0) < 1 &&
                Find(rows, "_Total") == null && Find(rows, "Idle") == null && Find(rows, "svchost").Copies == 4);
            List<ProcRow> byCpu = ProcView.Apply(rows, "", "", "cpu");
            check("all programs: sorted by CPU, biggest first, by default", byCpu[0].Name == "chrome" && byCpu[1].Name == "Code" && byCpu[2].Name == "MsMpEng");
            List<ProcRow> byMem = ProcView.Apply(rows, "", "", "memory");
            List<ProcRow> byName = ProcView.Apply(rows, "", "", "name");
            check("all programs: a column title sorts by memory or by name", byMem[0].Name == "chrome" && byMem[1].Name == "Teams" && byName[0].Name == "chrome" && byName[1].Name == "Code" && byName[7].Name == "Teams");
            check("all programs: search matches every word in the name, any case", ProcView.Apply(rows, "CO", "", "cpu").Count == 1 && ProcView.Apply(rows, "s", "", "name").Count == 3 && ProcView.Apply(rows, "chrome x", "", "cpu").Count == 0);
            check("all programs: Show keeps programs using the CPU, the GPU or reading data",
                ProcView.Apply(rows, "", "cpu", "cpu").Count == 5 && ProcView.Apply(rows, "", "gpu", "cpu").Count == 2 && ProcView.Apply(rows, "", "read", "read")[0].Name == "OneDrive" && ProcView.Apply(rows, "", "read", "read").Count == 5);
            check("all programs: the count says how many are shown of how many", ProcView.Count(2, 340) == "2 of 340 programs" && ProcView.Count(1, 1) == "1 of 1 program" && ProcView.Count(1200, 1500) == "1,200 of 1,500 programs");
            check("all programs: an empty list says why and how to clear it",
                ProcView.EmptyText(0, 40, "zz", "") == "No program matches \"zz\" · double-click here to clear the filters"
                && ProcView.EmptyText(0, 40, "", "gpu").StartsWith("No program is using the GPU") && ProcView.EmptyText(0, 0, "", "") == "Reading programs…" && ProcView.EmptyText(3, 40, "", "") == "");
            check("card header waits for the first reading instead of saying Live", HwWidget.Painter.HeaderState(new HwSnapshot()).StartsWith("Waiting") && HwWidget.Painter.HeaderState(null).StartsWith("Waiting"));
            check("temperature helper: success and failure both say what happened",
                WidgetForm.HelperResultText(true, true).Contains("is installed") && WidgetForm.HelperResultText(true, false).Contains("not installed")
                && WidgetForm.HelperResultText(false, true).Contains("removed") && WidgetForm.HelperResultText(false, false).Contains("not removed"));

            Settings vs = Settings.Parse(new string[] { "view.search=chr", "view.show=gpu", "view.sort=memory" });
            Settings vb = Settings.Parse(vs.Text().Split(new string[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries));
            Settings bad = Settings.Parse(new string[] { "view.show=everything", "view.sort=size" });
            check("settings: the window's search, Show and sort survive a save; unknown values fall back",
                vb.ViewSearch == "chr" && vb.ViewShow == "gpu" && vb.ViewSort == "memory" && bad.ViewShow == "" && bad.ViewSort == "cpu" && Settings.Parse(new string[0]).ViewSort == "cpu");

            // TC-38 of the CI widget: a refresh keeps the selected row; refreshing never saves the settings.
            int saves = 0;
            using (ProcViewForm f = new ProcViewForm(Settings.Parse(new string[0]), delegate { saves++; }))
            {
                IntPtr handle = f.Handle;
                foreach (System.Windows.Forms.Control ctl in f.Controls) handle = ctl.Handle;   // the list's window, as when shown
                f.SetData(rows);
                f.SelectName("Code");
                bool picked = f.SelectedName == "Code";
                List<ProcRow> next = FakeProcs();
                Find(next, "Code").Cpu = 0.1;
                f.SetData(next);
                check("all programs: a refresh keeps the selected program and writes no settings", picked && f.SelectedName == "Code" && f.RowCount == 8 && f.CountText == "8 of 8 programs" && saves == 0);
                f.SetData(null);
                check("all programs: before the first reading the list is empty, not an error", f.RowCount == 0 && f.CountText == "0 of 0 programs");
            }
        }

        static void ReloadChecks(Action<string, bool> check)
        {
            Settings a = Settings.Parse(new string[] { "interval=5", "unit=F", "compact=on", "alert_at=75", "view.sort=gpu", "snooze_until=1800000000" });
            Settings c = new Settings();
            c.CopyFrom(a);
            check("reload: every setting is copied in place", c.Text() == a.Text());
            int keys;
            Settings.Parse(new string[] { "", "# note", "unit=F", "x" }, out keys);
            check("reload: lines without key=value are not settings", keys == 1);

            string box = NewBox("reload");
            try
            {
                string path = Path.Combine(box, "settings.ini");
                DateTime t0 = new DateTime(2026, 11, 28, 15, 0, 0, DateTimeKind.Utc);
                File.WriteAllText(path, "interval=2\r\nunit=C\r\n");
                File.SetLastWriteTimeUtc(path, t0);
                ConfigWatch w = new ConfigWatch(path);
                check("reload: an unchanged file is not read again", w.Check() == null);
                File.WriteAllText(path, "interval=5\r\nunit=F\r\n");
                File.SetLastWriteTimeUtc(path, t0.AddSeconds(10));
                Settings got = w.Check();
                check("reload: a changed file is read at once", got != null && got.IntervalSec == 5 && got.Fahrenheit && w.Check() == null);

                File.WriteAllText(path, "interval=1\r\n");
                File.SetLastWriteTimeUtc(path, t0.AddSeconds(20));
                bool held, retried;
                using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    held = w.Check() == null;
                    retried = w.Check() == null;
                }
                Settings late = w.Check();
                check("reload: a locked file keeps the last good settings and is read once it frees up", held && retried && late != null && late.IntervalSec == 1);

                File.WriteAllText(path, "");
                File.SetLastWriteTimeUtc(path, t0.AddSeconds(30));
                bool empty = w.Check() == null;
                File.WriteAllText(path, "interval=2\r\n");
                File.SetLastWriteTimeUtc(path, t0.AddSeconds(40));
                Settings fixedUp = w.Check();
                check("reload: a half-written (empty) file is skipped, the next good write is used", empty && fixedUp != null && fixedUp.IntervalSec == 2);

                File.WriteAllText(path, "interval=5\r\n");
                File.SetLastWriteTimeUtc(path, t0.AddSeconds(50));
                w.Saved();
                check("reload: the widget's own save is not read back", w.Check() == null);
                File.Delete(path);
                check("reload: a deleted file keeps the settings in use", w.Check() == null);

                // A scanner or a sync app holds settings.ini while the widget starts: the defaults are used for 1 round,
                // then the real file is read, so a later save can't write the defaults over it.
                File.WriteAllText(path, "interval=5\r\nunit=F\r\n");
                Settings atStart;
                using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) atStart = Settings.Load(path);
                ConfigWatch busy = new ConfigWatch(path);
                if (atStart.LoadFailed) busy.ReadAgain();
                Settings real = busy.Check();
                check("reload: settings.ini busy at start is read next round, not replaced by the defaults",
                    atStart.LoadFailed && atStart.IntervalSec == 2 && real != null && real.IntervalSec == 5 && real.Fahrenheit &&
                    !Settings.Load(path).LoadFailed && !Settings.Load(Path.Combine(box, "none.ini")).LoadFailed);
            }
            finally { try { Directory.Delete(box, true); } catch { } }

            check("args: a test flag without its file, folder or seconds never starts the widget",
                TestModes.MissingTestArgument(new string[] { "--render" }) != null && TestModes.MissingTestArgument(new string[] { "--selftest" }) != null &&
                TestModes.MissingTestArgument(new string[] { "--probe", "5" }) != null && TestModes.MissingTestArgument(new string[] { "--cost", "5" }) != null &&
                TestModes.MissingTestArgument(new string[] { "--render", "out" }) == null && TestModes.MissingTestArgument(new string[] { "--selftest", "r.txt" }) == null &&
                TestModes.MissingTestArgument(new string[] { "--probe", "5", "p.csv" }) == null && TestModes.MissingTestArgument(new string[0]) == null &&
                TestModes.MissingTestArgument(new string[] { "--watchdog" }) == null);
            string un = WidgetForm.UninstallFailedText(@"C:\HW Widget\Uninstall HW Widget (Windows).cmd", "Access is denied");
            check("uninstall: a failed start says which file to double-click and where",
                un.Contains("Access is denied") && un.Contains("double-click \"Uninstall HW Widget (Windows).cmd\" in C:\\HW Widget."));
        }

        // --render: the card with the chart, and the "Show all programs" window, from made-up data only.
        static int RenderWaveThree(string dir)
        {
            int n = 0;
            foreach (bool dark in new bool[] { true, false })
            {
                Palette p = Palette.For(dark);
                foreach (string k in new string[] { "trend", "trend-hot" })
                {
                    bool hot = k == "trend-hot";
                    using (Bitmap card = Painter.Card(Fake(hot ? "hot" : "normal"), false, p, 1.25f, hot, null, FakeTrend(hot).View(FakeNow)))
                    {
                        SaveOnWall(card, dark, Path.Combine(dir, string.Format("card-{0}-{1}-125.png", dark ? "dark" : "light", k)));
                        n++;
                    }
                }
            }
            using (ProcViewForm f = new ProcViewForm(Settings.Parse(new string[0]), null))
            {
                f.Size = new Size(760, 420);
                MakeHandles(f);
                f.SetData(FakeProcs());
                f.SelectName("Code");
                using (Bitmap b = new Bitmap(f.Width, f.Height, PixelFormat.Format32bppArgb))
                {
                    f.DrawToBitmap(b, new Rectangle(0, 0, f.Width, f.Height));
                    b.Save(Path.Combine(dir, "all-programs.png"), ImageFormat.Png);
                    n++;
                }
            }
            return n;
        }
    }
}
