// SPDX-FileCopyrightText: 2026 Solarity AI LLC <https://solarityai.com>
// SPDX-License-Identifier: LicenseRef-Solarity-AI-Use
// HW Widget for Windows - checks and renders for the full-screen hover card: its size rule, the top-5 lists,
// per-core CPU, drives, adapters, connections and the hottest sensors.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Threading;

namespace HwWidget
{
    internal static partial class TestModes
    {
        // The 14" laptop's and the 27" Dell's monitors and work areas in DIP: { monitor W, H, work area W, H }.
        static readonly float[][] WorkAreas = { new float[] { 1536, 960, 1536, 872 }, new float[] { 2560, 1440, 2560, 1352 } };

        static void SizeRuleChecks(Action<string, bool> check)
        {
            const float Z = Painter.CardZoom;   // the card lays out on the work area divided by this and draws this much larger
            check("size: the card is all of the work area wide, never 0",
                Painter.CardWidth(1536) == 1536 && Painter.CardWidth(2560) == 2560 && Painter.CardWidth(500) == 500 && Painter.CardWidth(0) == 1);
            TrendView tv = FakeTrend(false).View(FakeNow);
            List<Painter.Row> rows = Painter.CardRows(Fake("top"), false, Palette.For(true));
            foreach (float[] wa in WorkAreas)
            {
                Painter.CardLayout l = Painter.Layout(rows, true, false, wa[0] / Z, wa[1] / Z, wa[2] / Z, wa[3] / Z);
                string where = wa[0] + "x" + wa[1];
                int want = (int)wa[2];
                using (Bitmap b1 = Painter.Card(Fake("top"), false, Palette.For(true), 1f, false, null, tv, wa[0], wa[1], wa[2], wa[3]))
                    check("size " + where + " at 100%: the card is the work area's " + want + " px wide, the bitmap that plus its 2 x 14 px shadow margin (" + b1.Width + " px)",
                        Math.Abs(l.W * Z - want) < 0.5f && b1.Width == want + 2 * (int)Painter.CardMargin);
                foreach (string k in new string[] { "top", "hot" })
                {
                    Painter.TrackTrims();
                    using (Painter.Card(Fake(k), false, Palette.For(true), 1f, k == "hot", null, FakeTrend(k == "hot").View(FakeNow), wa[0], wa[1], wa[2], wa[3])) { }
                    List<string> cut = Painter.Trimmed; string longest = Painter.Longest;
                    Painter.Trimmed = null;
                    check("text " + where + " " + k + ": every line is drawn whole, no ellipsis (longest: \"" + longest + "\")" + (cut.Count > 0 ? " cut: " + string.Join(" | ", cut.ToArray()) : ""),
                        cut.Count == 0 && longest.Length > 0);
                }
                int wantH = (int)wa[3];
                check("size " + where + ": the card is the work area's " + wantH + " DIP tall and its content fits (" + l.ContentH + " of " + l.H + " zoomed DIP)",
                    Math.Abs(l.H * Z - wantH) < 0.5f && l.MaxH == l.H && l.ContentH <= l.H);
                foreach (float sc in new float[] { 1f, 1.5f })
                    using (Bitmap b = Painter.Card(Fake("top"), false, Palette.For(true), sc, false, null, tv, wa[0], wa[1], wa[2], wa[3]))
                        check("size " + where + " at " + (int)(sc * 100) + "%: the bitmap is the work area plus its shadow margin, scaled (" + b.Width + " x " + b.Height + ")",
                            Math.Abs(b.Width - (wa[2] + 2 * Painter.CardMargin) * sc) < 1 && Math.Abs(b.Height - (wa[3] + 2 * Painter.CardMargin) * sc) < 1);
            }
            Painter.CardLayout laptop = Painter.Layout(rows, true, false, 1536 / Z, 960 / Z, 1536 / Z, 872 / Z), dell = Painter.Layout(rows, true, false, 2560 / Z, 1440 / Z, 2560 / Z, 1352 / Z);
            Painter.CardLayout narrow = Painter.Layout(rows, true, false, 700, 912);
            check("size: 2 columns from 760 DIP (laptop and Dell), 1 column below", laptop.Columns == 2 && dell.Columns == 2 && narrow.W < 760 && narrow.Columns == 1);
            check("size: on the Dell every list shows 5, with per-core bars, drives, adapters and the chart grown into the spare height (" + dell.Plot + " DIP)",
                dell.ListCap == 5 && dell.Cores && !dell.CoreStrip && dell.Details && dell.Plot >= 90 && !dell.Compact);
            Painter.CardLayout under = Painter.Layout(rows, true, false, 2560 / Z, 1440 / Z, 2560 / Z, 1352 / Z), side = Painter.Layout(rows, true, false, 2560 / Z, 1440 / Z, 2560 / Z, 1352 / Z);
            under.ChartLeft = under.ChartRight = false; side.ChartLeft = false; side.ChartRight = true;
            check("size: on the Dell the top-5 lists sit in 2 sub-columns, and the chart goes under both columns, where it leaves less blank than under either one",
                Painter.ListCols(dell) == 2 && !dell.ChartLeft && !dell.ChartRight && Painter.ChartBlank(rows, under, false) < Painter.ChartBlank(rows, side, false));
            // 5 lines a list need a 797 DIP card on the laptop; its card is 872 / 1.1 = 793 zoomed DIP (was 768 at 80%).
            check("size: on the laptop every list shows 4, compact, with the per-core strip, drives, adapters given back and the chart beside the meters (" + laptop.Plot + " DIP)",
                laptop.ListCap == 4 && laptop.Compact && laptop.Cores && laptop.CoreStrip && laptop.Details && laptop.ChartLeft && laptop.Plot >= 90);
            List<Painter.Row> hotRows = Painter.CardRows(Fake("hot"), false, Palette.For(true));
            Painter.CardLayout hotLaptop = Painter.Layout(hotRows, true, false, 1536 / Z, 960 / Z, 1536 / Z, 872 / Z);
            List<Painter.Row> merged = Painter.ListRows(hotRows, hotLaptop);
            check("size: with 2 GPU lists the laptop merges them into 1 and still shows 4 lines in every list (" + hotLaptop.ContentH + " of " + hotLaptop.MaxH + " DIP)",
                hotLaptop.ListCap == 4 && hotLaptop.MergeGpu && hotLaptop.Plot >= 90 && hotLaptop.ContentH <= hotLaptop.MaxH && merged.Count == 6 &&
                merged[3].ListTitle == "GPU · top programs, all GPUs" && merged[3].Top[0][0] == "Blender" && merged[3].Top.Count >= 5);
            Painter.CardLayout snug = Painter.Layout(hotRows, true, true, 1536, 860);
            check("size: a shorter work area shrinks the chart and spacing and merges the GPU lists before any list goes under 5",
                snug.ListCap == 5 || (snug.Compact && snug.MergeGpu && snug.Plot >= 90 && snug.ContentH <= snug.H));
            Painter.CardLayout tiny = Painter.Layout(rows, true, true, 800, 300);
            check("size: a very short work area gives up detail step by step, down to the meters alone", tiny.ListCap == 0 && !tiny.Cores && !tiny.Details && tiny.Trend == 0 && tiny.Plot == 0);
            Painter.CardLayout tinyZ = Painter.Layout(rows, true, true, 800 / Z, 300 / Z);
            using (Bitmap tb2 = Painter.Card(Fake("top"), false, Palette.For(true), 1f, false, "Alerts snoozed until tomorrow 08:00", tv, 800, 300))
                check("size: a card too short for its content keeps its fixed size and clips the rest (" + tinyZ.ContentH + " DIP of content in " + tinyZ.H + ")",
                    tinyZ.ContentH > tinyZ.H && Math.Abs(tb2.Height - (300 + 2 * Painter.CardMargin)) <= 1);

            // The whole work area: 1536 x 872 on the laptop (1536 x 960, work area 1536 x 872) and 2560 x 1352 on the Dell
            // (2560 x 1440, work area 2560 x 1352), for short and long content alike; the spare height grows the chart, so a
            // short card's content fills it.
            check("size: all of the work area, wide and tall",
                Painter.CardWidth(1536, 1536) == 1536 && Painter.CardHeight(960, 872) == 872 && Painter.CardWidth(2560, 2560) == 2560 &&
                Painter.CardHeight(1440, 1352) == 1352 && Painter.CardHeight(960, 500) == 500);
            int[][] screens = { new int[] { 1536, 960, 1536, 872, 1536, 872 }, new int[] { 2560, 1440, 2560, 1352, 2560, 1352 } };
            foreach (int[] sw in screens)
                foreach (string k in new string[] { "normal", "hot" })
                {
                    string what = sw[0] + "x" + sw[1] + " monitor, " + (k == "normal" ? "short" : "long") + " content";
                    TrendView kv = FakeTrend(k == "hot").View(FakeNow);
                    Painter.CardLayout kl = Painter.Layout(Painter.CardRows(Fake(k), false, Palette.For(true)), true, false, sw[0] / Z, sw[1] / Z, sw[2] / Z, sw[3] / Z);
                    using (Bitmap kb = Painter.Card(Fake(k), false, Palette.For(true), 1f, false, null, kv, sw[0], sw[1], sw[2], sw[3]))
                    {
                        int m2 = 2 * (int)Painter.CardMargin;
                        check("size " + what + ": the visible card is exactly " + sw[4] + " x " + sw[5] + " (" + (kb.Width - m2) + " x " + (kb.Height - m2) + ")",
                            kb.Width - m2 == sw[4] && kb.Height - m2 == sw[5]);
                        check("size " + what + ": the spare height goes to the chart, nothing is blank under it (content " + kl.ContentH + " of " + kl.H + " DIP, chart frame " + kl.Plot + " DIP)",
                            kl.Plot >= 90 && Math.Abs(kl.ContentH - kl.H) < 0.5f);
                    }
                }
            Native.RECT work = new Native.RECT(); work.Left = 0; work.Top = 0; work.Right = 1920; work.Bottom = 1140;
            check("size: the card is kept inside the work area", ZOrder.ClampCardY(-500, 300, 14, work) == -14 && ZOrder.ClampCardY(1000, 300, 14, work) == 1140 - 300 + 14 &&
                ZOrder.ClampCardY(200, 300, 14, work) == 200 && ZOrder.ClampCardY(0, 2000, 14, work) == -14);
            check("size: a 1536 px card (1536 + 28 px on a 1920 px work area) stays inside it under a pill at either edge, centred elsewhere",
                ZOrder.CardX(1880, 1564, 14, 6, work) == 1920 - 1564 + 14 - 6 && ZOrder.CardX(30, 1564, 14, 6, work) == -14 + 6 &&
                ZOrder.CardX(960, 1564, 14, 6, work) == 960 - 782);
            Painter.TrackTrims();
            using (Painter.Card(Fake("top"), false, Palette.For(true), 1f, false, null, tv, 640, 912)) { }
            List<string> narrowCut = Painter.Trimmed;
            Painter.Trimmed = null;
            check("text: a 582 DIP card (640 / 1.1) does cut long lines, so the no-ellipsis checks above can see one (" + narrowCut.Count + " cut)", narrowCut.Count > 0);
            check("size: a wide card under a pill at the right edge stays inside the work area, centred elsewhere",
                ZOrder.CardX(1880, 1308, 14, 6, work) == 1920 - 1308 + 14 - 6 && ZOrder.CardX(960, 1308, 14, 6, work) == 960 - 654 &&
                ZOrder.CardX(30, 1308, 14, 6, work) == -14 + 6 && ZOrder.CardX(500, 2400, 14, 6, work) == -14 + 6);

            // The lists behind the card.
            Dictionary<int, int> perPid = new Dictionary<int, int>();
            perPid[0] = 90; perPid[4] = 3; perPid[100] = 20; perPid[101] = 5; perPid[200] = 9; perPid[300] = 8; perPid[400] = 7; perPid[500] = 6;
            Dictionary<int, string> names = new Dictionary<int, string>();
            names[100] = "chrome"; names[101] = "chrome"; names[200] = "Teams"; names[300] = "svchost"; names[400] = "Code"; names[500] = "OneDrive";
            TopProc[] byConn = TopList.ByConnections(perPid, delegate(int pid) { return names[pid]; }, TopList.Count);
            check("connections: the 5 programs with the most, merged by name, pid 0 skipped, pid 4 is System",
                byConn.Length == 5 && byConn[0].Name == "chrome" && byConn[0].Value == 25 && byConn[4].Name == "OneDrive" && Array.TrueForAll(byConn, delegate(TopProc t) { return t.Name != "System"; }) &&
                TopList.ByConnections(perPid, delegate(int pid) { return names[pid]; }, 10).Length == 6);
            byte[] tcp = new byte[4 + 3 * 24];
            BitConverter.GetBytes(3).CopyTo(tcp, 0);
            int[] states = { 5, 2, 5 }, pids = { 100, 100, 200 };
            for (int i = 0; i < 3; i++) { BitConverter.GetBytes(states[i]).CopyTo(tcp, 4 + i * 24); BitConverter.GetBytes(pids[i]).CopyTo(tcp, 4 + i * 24 + 20); }
            byte[] udp = new byte[4 + 2 * 12];
            BitConverter.GetBytes(2).CopyTo(udp, 0);
            BitConverter.GetBytes(7).CopyTo(udp, 4 + 8); BitConverter.GetBytes(7).CopyTo(udp, 4 + 12 + 8);
            Dictionary<int, int> counts = new Dictionary<int, int>();
            Connections.Count(tcp, tcp.Length, 24, 0, 20, counts);
            Connections.Count(udp, udp.Length, 12, -1, 8, counts);
            Connections.Count(tcp, 30, 24, 0, 20, counts);   // a cut-off table reads only its whole rows
            check("connections: established TCP rows and every UDP endpoint count per process, listening sockets don't",
                counts[100] == 2 && counts[200] == 1 && counts[7] == 2 && counts.Count == 3);
            Dictionary<int, int> live = Connections.CountByPid();
            check("connections: this PC's tables read without admin rights", live != null);

            Dictionary<string, double> temps = new Dictionary<string, double>();
            temps["CPU · Package"] = 63; temps["CPU · Core #1"] = 58; temps["CPU · Core #2"] = 71; temps["GPU · Core"] = 66; temps["Drive · SSD"] = 44;
            temps["Board · Chipset"] = 51; temps["broken"] = double.NaN;
            TopProc[] hot = TopList.Hottest(temps, TopList.Count);
            check("sensors: the 5 hottest, hottest first, unknown readings left out", hot.Length == 5 && hot[0].Name == "CPU · Core #2" && hot[1].Name == "GPU · Core" && hot[4].Name == "Board · Chipset");
            check("sensors: each named by its part", SensorNames.Label("/intelcpu/0", "Core #1") == "CPU · Core #1" && SensorNames.Label("/gpu-nvidia/0", "GPU Core") == "GPU Core" &&
                SensorNames.Label("/nvme/0", "Temperature") == "Drive · Temperature" && SensorNames.Label("/lpc/nct6798d", "Temperature #1") == "Board · Temperature #1");

            Dictionary<string, double> cores = new Dictionary<string, double>();
            cores["0,1"] = 120; cores["0,0"] = 10; cores["0,_Total"] = 50; cores["_Total"] = 50; cores["1,0"] = 5;
            double[] cs = TopList.Cores(cores);
            check("cores: per-core CPU in order, totals left out, each 0-100", cs.Length == 3 && cs[0] == 10 && cs[1] == 100 && cs[2] == 5);
            Dictionary<string, double> rx = new Dictionary<string, double>(), tx = new Dictionary<string, double>();
            rx["Intel[R] Wi-Fi 7 BE201 320MHz"] = 32000; tx["Intel[R] Wi-Fi 7 BE201 320MHz"] = 58000;
            rx["Intel[R] Wi-Fi 7 BE201 320MHz _2"] = 0; tx["Intel[R] Wi-Fi 7 BE201 320MHz _2"] = 0;
            rx["Intel[R] Wi-Fi 7 BE201 320MHz _3"] = 10; tx["Intel[R] Wi-Fi 7 BE201 320MHz _3"] = 0;
            rx["Hyper-V Virtual Ethernet Adapter"] = 900; rx["Realtek USB GbE Family Controller"] = 0; rx["Intel Ethernet I219-LM"] = 5; rx["Killer E3100"] = 1;
            List<NetAdapter> ads = HwSampler.Adapters(rx, tx);
            check("adapters: busiest first, at most 3, virtual adapters and idle driver copies left out",
                ads.Count == 3 && ads[0].Name == "Intel Wi-Fi 7 BE201 320MHz" && ads[0].DownBps == 32000 && ads[0].UpBps == 58000 && ads[1].Name == "Intel Wi-Fi 7 BE201 320MHz _3" &&
                ads[2].Name == "Intel Ethernet I219-LM" && HwSampler.IdleCopy("x _12") && !HwSampler.IdleCopy("x _a") && !HwSampler.IdleCopy("x"));
            List<string> letters = TopList.Letters("1 D: E:");
            check("drives: a disk's letters", letters.Count == 2 && letters[0] == "D:" && letters[1] == "E:" && TopList.Letters("_Total").Count == 0);

            // No pink, magenta, fuchsia or rose anywhere in the card's accents, and the list titles reach 4.5:1 in light mode.
            List<Color> accents = new List<Color> { Painter.CpuA, Painter.CpuB, Painter.RamA, Painter.RamB, Painter.GpuA, Painter.GpuB, Painter.DskA, Painter.DskB,
                Painter.NetA, Painter.NetB, Painter.HotRed, Painter.TrendTemp };
            for (int c = 20; c <= 110; c += 5) accents.Add(Painter.TempColor(c));
            bool noPink = true;
            foreach (Color a in accents) { float hue = a.GetHue(); if (hue > 285 && hue < 350 && a.GetSaturation() > 0.2) noPink = false; }
            check("palette: no pink, magenta or rose accent; the heat ramp ends in red", noPink && Painter.TempColor(110).ToArgb() == Palette.Hex("#EF4444").ToArgb());
            Palette lp = Palette.For(false);
            List<Color> titles = new List<Color>();
            foreach (Painter.Row r in Painter.CardRows(Fake("top"), false, lp))
                titles.Add(Painter.LabelTint(Color.FromArgb((r.A.R * 3 + r.B.R * 2) / 5, (r.A.G * 3 + r.B.G * 2) / 5, (r.A.B * 3 + r.B.B * 2) / 5), lp));
            double lowest = MinContrast(titles, new Color[] { lp.CardBg1, lp.CardBg2 });
            check("palette: light list titles reach 4.5:1 (lowest " + lowest.ToString("0.00", CultureInfo.InvariantCulture) + ")", lowest >= 4.5);
        }

        // --render <dir> <workW>x<workH>: the hover card at 100% and 150%, dark and light, for 1 work area given in DIP.
        public static int RenderSize(string dir, string size)
        {
            string[] wh = size.ToLowerInvariant().Split('x');
            float workW = float.Parse(wh[0], CultureInfo.InvariantCulture), workH = float.Parse(wh[1], CultureInfo.InvariantCulture);
            Directory.CreateDirectory(dir);
            HwSnapshot live;
            using (HwSampler smp = new HwSampler())
            {
                smp.WantProcesses = true;
                smp.Sample(); Thread.Sleep(1100); live = smp.Sample();
            }
            List<string> lines = new List<string>();
            foreach (bool dark in new bool[] { true, false })
                foreach (string k in new string[] { "top", "hot", "live" })
                    foreach (float sc in new float[] { 1f, 1.5f })
                    {
                        if (k == "live") live.TakenUtc = DateTime.UtcNow;
                        HwSnapshot s = k == "live" ? live : Fake(k);
                        using (Bitmap card = Painter.Card(s, false, Palette.For(dark), sc, k == "hot", null, FakeTrend(k == "hot").View(FakeNow), workW, workH))
                        {
                            string file = string.Format(CultureInfo.InvariantCulture, "card-{0}x{1}-{2}-{3}-{4:000}.png", workW, workH, dark ? "dark" : "light", k, sc * 100);
                            SaveOnWall(card, dark, Path.Combine(dir, file));
                            lines.Add(file + " " + card.Width + "x" + card.Height + " px");
                        }
                    }
            File.WriteAllLines(Path.Combine(dir, "render-" + workW + "x" + workH + ".txt"), lines.ToArray());
            return 0;
        }
    }
}
