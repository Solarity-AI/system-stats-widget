// SPDX-FileCopyrightText: 2026 Solarity AI LLC <https://solarityai.com>
// SPDX-License-Identifier: LicenseRef-Solarity-AI-Use
// HW Widget for Windows - self-test checks for the CPU temperature helper's choice of sensor (#572): the class is
// missing, it comes back, a fixed value, an old file, and the driver's data block. No check needs admin rights.
using System;
using System.Collections.Generic;

namespace HwWidget
{
    internal static partial class TestModes
    {
        static void Put(byte[] b, int at, params uint[] v) { for (int i = 0; i < v.Length; i++) BitConverter.GetBytes(v[i]).CopyTo(b, at + i * 4); }

        // 1 WNODE_ALL_DATA record at the given place with 2 instances of 68 bytes (17 fields, as the Intel driver has).
        static void PutNode(byte[] b, int at, uint next, uint flags, uint first, uint second)
        {
            Put(b, at, 256, 0, 0, next);
            Put(b, at + 44, flags, 80, 2, 0);
            if ((flags & 0x10) != 0) Put(b, at + 60, 68); else Put(b, at + 60, 80, 68, 152, 68);
            Put(b, at + 80, first); Put(b, at + 152, second);
        }

        static void HelperChecks(Action<string, bool> check)
        {
            string gone = SensorHelper.ClassWhy(0x80041010), src;
            TempTry intel = TempTry.Ok(70, "class"), block = TempTry.No(SensorHelper.BlockWhy(4200)), zone = TempTry.No("none");
            int asked = 0;
            TempSources s = new TempSources(new string[] { "Intel class", "Intel driver", "Windows zone" },
                new Func<TempTry>[] { delegate { asked++; return intel; }, delegate { return block; }, delegate { return zone; } });
            TempTry r = s.Read(0);
            check("#572 sensors: the first sensor that works is used, without a note", r.TempC == 70 && r.Source == "class" && r.Why == "");

            intel = TempTry.No(gone); block = TempTry.Ok(66, "driver");
            r = s.Read(2000);
            check("#572 sensors: with the class missing the next sensor takes over at once and the reason is kept", r.TempC == 66 && r.Source == "driver" && r.Why == "Intel class: missing (0x80041010)");
            s.Read(12000); asked = 0;
            for (long t = 14000; t < 72000; t += 2000) s.Read(t);
            int early = asked; s.Read(72000);
            check("#572 sensors: a missing class is asked for again once a minute, not every 2 s", early == 0 && asked == 1);
            intel = TempTry.Ok(71, "class");
            bool still = s.Read(130000).Source == "driver";
            r = s.Read(132000);
            check("#572 sensors: a class that comes back is used again within a minute", still && r.TempC == 71 && r.Source == "class" && r.Why == "");

            intel = TempTry.No(gone); block = TempTry.No(SensorHelper.BlockWhy(4200));
            r = s.Read(134000);
            bool quiet = double.IsNaN(r.TempC) && r.Why == "";
            r = s.Read(142000);
            check("#572 sensors: 1 missed read keeps the last value, 10 s without one names every sensor's reason",
                quiet && double.IsNaN(r.TempC) && r.Why == "Intel class: missing (0x80041010) · Intel driver: no data (4200) · Windows zone: none");
            TempSources broken = new TempSources(new string[] { "a", "b" }, new Func<TempTry>[] { delegate { throw new InvalidOperationException(); }, delegate { return TempTry.Ok(50, "b"); } });
            r = broken.Read(0);
            check("#572 sensors: a sensor that throws is only a failed sensor", r.TempC == 50 && r.Why == "a: InvalidOperationException");

            Dictionary<string, double> zones = new Dictionary<string, double>(); zones["TZ00"] = 27.85;
            ZoneMoves moves = new ZoneMoves();
            bool placeholder = double.IsNaN(SensorHelper.ZoneTry("", zones, moves.Still(zones)).TempC);
            zones["TZ00"] = 45; moves = new ZoneMoves();
            r = SensorHelper.ZoneTry("", zones, moves.Still(zones));
            bool constant = double.IsNaN(r.TempC) && r.Why == "no real sensor, only a fixed value";
            zones["TZ00"] = 46;
            check("#572 zone: a placeholder and a fixed value never count, a zone that moves does", placeholder && constant && SensorHelper.ZoneTry("", zones, moves.Still(zones)).TempC == 46);
            check("#572 Intel: sensors that all read 0 are a reason, not a value",
                SensorHelper.IntelTry("", new List<double>(new double[] { 0, 0 }), "x").Why == "no live value from 2 sensors" && SensorHelper.IntelTry("", new List<double>(new double[] { 0, 3431.5 }), "x").TempC == 70);

            byte[] b = new byte[512];
            PutNode(b, 0, 256, 0x1, 61, 3431); PutNode(b, 256, 0, 0x11, 72, 73);
            List<double> all = WmiBlock.FirstFields(b, 512);
            check("#572 driver data: 2 linked records, with and without a fixed size", all.Count == 4 && all[0] == 61 && all[1] == 3431 && all[2] == 72 && all[3] == 73);
            bool safe = WmiBlock.FirstFields(b, 100).Count == 1 && WmiBlock.FirstFields(b, 40).Count == 0 && WmiBlock.FirstFields(new byte[0], 0).Count == 0;
            Put(b, 52, 4000000000, 0, 4000000000, 4000000000); PutNode(b, 256, 0, 0x21, 72, 73);
            check("#572 driver data: a cut-off, damaged or too-small record gives no value and no error", safe && WmiBlock.FirstFields(b, 512).Count == 0);
            List<double> none;
            check("#572 driver data: an id that no driver offers gives error 4200", WmiBlock.Read(new Guid("7d1f0c52-9a3b-4d8e-8f11-2b6c5e9a0d44"), out none) == 4200 && none.Count == 0);

            long now = HelperFile.UnixMs(DateTime.UtcNow);
            string why = HelperFile.FormatWhy(now, "Intel class: missing | x\r\n");
            check("#572 helper file: a reason is never a temperature, and the card shows it",
                double.IsNaN(HelperFile.Parse(why, now, out src)) && HelperFile.Hint(true, why, now) == "No CPU temperature · Intel class: missing / x");
            string noted = HelperFile.Format(now, 66, "driver", "Intel class: missing");
            check("#572 helper file: a value from the next sensor keeps the reason beside it",
                HelperFile.Parse(noted, now, out src) == 66 && src == "driver" && HelperFile.Note(noted) == "Intel class: missing" && HelperFile.Note(HelperFile.Format(now, 66, "class")) == "");
            string old = HelperFile.Hint(true, HelperFile.Format(now - 86400000, 70, "class"), now);
            check("#572 helper file: an old file gives no value and says since when", double.IsNaN(HelperFile.Parse(HelperFile.Format(now - 86400000, 70, "class"), now, out src)) &&
                old.StartsWith("The temperature helper gave nothing since " + DateTime.Now.AddDays(-1).ToString("yyyy-MM-")) && old.EndsWith("remove it and enable it again"));
            check("#572 helper file: no helper and no file keep their own hints",
                HelperFile.Hint(false, null, now) == "Right-click and choose Enable CPU temperature" && HelperFile.Hint(true, null, now) == "Temperature helper installed, waiting for a reading" && HelperFile.Hint(true, "hello", now) == HelperFile.Hint(true, null, now));

            HwSnapshot snap = Fake("normal"); snap.CpuTempC = 66; snap.CpuTempSource = "driver"; snap.CpuTempHint = "Intel class: missing";
            string sub = Painter.CardRows(snap, false, Palette.For(true))[0].Sub;
            snap.CpuTempC = double.NaN; snap.CpuTempHint = "No CPU temperature · Intel class: missing";
            check("#572 card: the temperature row shows the failed sensor with and without a value", sub == "CPU · driver · Intel class: missing" && Painter.CardRows(snap, false, Palette.For(true))[0].Sub == snap.CpuTempHint);
        }
    }
}
