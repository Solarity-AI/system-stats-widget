// SPDX-FileCopyrightText: 2026 Solarity AI LLC <https://solarityai.com>
// SPDX-License-Identifier: LicenseRef-Solarity-AI-Use
// HW Widget for Windows - --cost: the widget's own CPU use over a real sampling run, written to a file.
// C# 5 only. It runs the sampler at the default 2 s refresh (1 s right after the card opens, as the widget does),
// draws the pill every reading and, with "card", the hover card too, and never shows a window.
using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Threading;

namespace HwWidget
{
    internal static partial class TestModes
    {
        // --cost <secs> <report> [card [workW workH scale]]: workW and workH are the work area in DIP.
        public static int Cost(string[] args)
        {
            int secs = int.Parse(args[1], CultureInfo.InvariantCulture);
            string outFile = args[2];
            bool card = args.Length >= 4 && args[3] == "card";
            float workW = args.Length >= 7 ? float.Parse(args[4], CultureInfo.InvariantCulture) : 1536;
            float workH = args.Length >= 7 ? float.Parse(args[5], CultureInfo.InvariantCulture) : 912;
            float scale = args.Length >= 7 ? float.Parse(args[6], CultureInfo.InvariantCulture) : 1.25f;
            Palette p = Palette.For(true);
            TrendHistory h = FakeTrend(false);
            Process me = Process.GetCurrentProcess();
            int samples = 0, draws = 0; double sampleMs = 0, drawMs = 0; Size cardPx = Size.Empty;
            TimeSpan cpu0, cpu1; Stopwatch wall;
            using (HwSampler smp = new HwSampler())
            {
                smp.WantProcesses = card;
                smp.Sample();
                Thread.Sleep(1000);
                me.Refresh(); cpu0 = me.TotalProcessorTime; wall = Stopwatch.StartNew();
                while (wall.Elapsed.TotalSeconds < secs)
                {
                    Stopwatch sw = Stopwatch.StartNew();
                    HwSnapshot s = smp.Sample();
                    sampleMs += sw.Elapsed.TotalMilliseconds; samples++;
                    sw.Restart();
                    using (Bitmap pill = Painter.Pill(Painter.Cells(s, false, Fourth.Auto, true, p), p, scale, false)) { }
                    if (card)
                        using (Bitmap b = CostCard(s, p, scale, h.View(FakeNow), workW, workH)) cardPx = b.Size;
                    drawMs += sw.Elapsed.TotalMilliseconds; draws++;
                    Thread.Sleep(smp.QuickResample ? 1000 : 2000);
                }
                me.Refresh(); cpu1 = me.TotalProcessorTime;
            }
            double cpuMs = (cpu1 - cpu0).TotalMilliseconds, wallMs = wall.Elapsed.TotalMilliseconds;
            string[] lines = {
                "mode " + (card ? "card open" : "card closed") + ", " + secs + " s, scale " + scale.ToString("0.##", CultureInfo.InvariantCulture) +
                    (card ? ", card " + cardPx.Width + "x" + cardPx.Height + " px" : ""),
                "readings " + samples + ", cpu " + cpuMs.ToString("0", CultureInfo.InvariantCulture) + " ms over " + wallMs.ToString("0", CultureInfo.InvariantCulture) + " ms",
                "cpu of 1 core " + (100 * cpuMs / wallMs).ToString("0.00", CultureInfo.InvariantCulture) + " %, of all " + Environment.ProcessorCount + " cores " +
                    (100 * cpuMs / wallMs / Environment.ProcessorCount).ToString("0.000", CultureInfo.InvariantCulture) + " %",
                "avg sample " + (sampleMs / Math.Max(1, samples)).ToString("0.0", CultureInfo.InvariantCulture) + " ms, avg draw " + (drawMs / Math.Max(1, draws)).ToString("0.0", CultureInfo.InvariantCulture) + " ms" };
            File.WriteAllLines(outFile, lines);
            return 0;
        }

        static Bitmap CostCard(HwSnapshot s, Palette p, float scale, TrendView tv, float workW, float workH)
        {
            return Painter.Card(s, false, p, scale, false, null, tv, workW, workH);
        }
    }
}
