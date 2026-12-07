// SPDX-FileCopyrightText: 2026 Solarity AI LLC <https://solarityai.com>
// SPDX-License-Identifier: LicenseRef-Solarity-AI-Use
// HW Widget for Windows - the CPU, temperature, memory and GPU history behind the card's "Last 24 hours" chart.
// C# 5 only. 5-minute averages, kept 15 days (like the usage widgets' history.json), in history.csv.
// A row is "min,cpu,temp,ram,gpu"; rows from before memory and GPU were kept ("min,cpu,temp") still load.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace HwWidget
{
    public struct TrendPoint
    {
        public long Min;                    // Unix minutes at the start of the 5-minute bucket
        public double Cpu, Temp, Ram, Gpu;  // average CPU %, temperature °C, memory % and GPU %; NaN = not known
        public TrendPoint(long min, double cpu, double temp) : this(min, cpu, temp, double.NaN, double.NaN) { }
        public TrendPoint(long min, double cpu, double temp, double ram, double gpu) { Min = min; Cpu = cpu; Temp = temp; Ram = ram; Gpu = gpu; }

        // Series 0 CPU, 1 temperature, 2 memory, 3 GPU.
        public double Value(int series) { return series == 0 ? Cpu : series == 1 ? Temp : series == 2 ? Ram : Gpu; }
    }

    // What the card draws: the last 24 hours, their peaks and the 15-day peaks.
    public sealed class TrendView
    {
        public List<TrendPoint> Points = new List<TrendPoint>();
        public long FromMin, ToMin;
        public double PeakCpu = double.NaN, PeakTemp = double.NaN, LongPeakCpu = double.NaN, LongPeakTemp = double.NaN;
        public double PeakRam = double.NaN, PeakGpu = double.NaN;
        public int Days;   // whole days of history kept, 1 to 15
    }

    // path null = memory only (the self-test and --render never touch the real history).
    public sealed class TrendHistory
    {
        public const int BucketMin = 5, KeepDays = 15, MaxRows = KeepDays * 24 * 60 / BucketMin;   // 4,320 rows: about 120 KB on disk, 170 KB in memory
        public const int GapMin = 15;          // a longer break (sleep, widget stopped) breaks the chart's line
        public const int WindowMin = 24 * 60;  // the card shows the last 24 hours

        readonly string path;
        readonly List<TrendPoint> points = new List<TrendPoint>();
        int fileRows;   // rows in the file; it is rewritten once it holds a day more than the kept points
        long curMin = -1; double sumCpu, sumTemp, sumRam, sumGpu; int nCpu, nTemp, nRam, nGpu;

        public TrendHistory(string path) { this.path = path; }

        public static string DefaultPath { get { return Path.Combine(Settings.Dir, "history.csv"); } }
        public List<TrendPoint> Points { get { return points; } }

        public static long Bucket(long unixSec)
        {
            long m = (long)Math.Floor(unixSec / 60.0);
            return m - (((m % BucketMin) + BucketMin) % BucketMin);
        }

        // "29999995,23.4,61,58,12" ; an unknown value is left empty.
        public static string Format(TrendPoint p)
        {
            return p.Min.ToString(CultureInfo.InvariantCulture) + "," + Num(p.Cpu) + "," + Num(p.Temp) + "," + Num(p.Ram) + "," + Num(p.Gpu);
        }

        static string Num(double v) { return double.IsNaN(v) ? "" : Math.Round(v, 1).ToString("0.#", CultureInfo.InvariantCulture); }

        // A damaged or out-of-range row is skipped, never trusted.
        public static bool Parse(string line, out TrendPoint p)
        {
            p = new TrendPoint(0, double.NaN, double.NaN);
            if (string.IsNullOrEmpty(line)) return false;
            string[] f = line.Trim().Split(',');
            if (f.Length != 3 && f.Length != 5) return false;
            long min; double cpu, temp, ram = double.NaN, gpu = double.NaN;
            if (!long.TryParse(f[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out min) || min <= 0 || min % BucketMin != 0) return false;
            if (!Field(f[1], 0, 100, out cpu) || !Field(f[2], -20, 130, out temp)) return false;
            if (f.Length == 5 && (!Field(f[3], 0, 100, out ram) || !Field(f[4], 0, 100, out gpu))) return false;
            if (double.IsNaN(cpu) && double.IsNaN(temp) && double.IsNaN(ram) && double.IsNaN(gpu)) return false;
            p = new TrendPoint(min, cpu, temp, ram, gpu);
            return true;
        }

        // An empty field is unknown; a number outside lo..hi or not a number damages the row.
        static bool Field(string f, double lo, double hi, out double v)
        {
            v = double.NaN;
            if (f.Length == 0) return true;
            return double.TryParse(f, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && v >= lo && v <= hi;
        }

        // Reads the file: rows older than 15 days, from the future, out of order or damaged are dropped,
        // and the file is rewritten without them.
        public void Load(long nowSec)
        {
            points.Clear(); fileRows = 0;
            if (path == null) return;
            string[] lines;
            try { if (!File.Exists(path)) return; lines = File.ReadAllLines(path); }
            catch { return; }
            long cut = nowSec / 60 - KeepDays * 1440, future = nowSec / 60 + BucketMin;
            foreach (string l in lines)
            {
                TrendPoint p;
                if (!Parse(l, out p) || p.Min < cut || p.Min > future) continue;
                if (points.Count > 0 && points[points.Count - 1].Min >= p.Min) continue;
                points.Add(p);
            }
            if (points.Count > MaxRows) points.RemoveRange(0, points.Count - MaxRows);
            fileRows = lines.Length;
            if (fileRows != points.Count) Rewrite();
        }

        // Adds a reading; returns true when it closed a 5-minute bucket and stored its average.
        public bool Add(long unixSec, double cpu, double temp) { return Add(unixSec, cpu, temp, double.NaN, double.NaN); }

        public bool Add(long unixSec, double cpu, double temp, double ram, double gpu)
        {
            long b = Bucket(unixSec);
            bool stored = false;
            if (curMin >= 0 && b != curMin) stored = Close(unixSec);
            if (b != curMin) { curMin = b; sumCpu = sumTemp = sumRam = sumGpu = 0; nCpu = nTemp = nRam = nGpu = 0; }
            if (!double.IsNaN(cpu)) { sumCpu += cpu; nCpu++; }
            if (!double.IsNaN(temp)) { sumTemp += temp; nTemp++; }
            if (!double.IsNaN(ram)) { sumRam += ram; nRam++; }
            if (!double.IsNaN(gpu)) { sumGpu += gpu; nGpu++; }
            return stored;
        }

        static double Avg(double sum, int n) { return n > 0 ? sum / n : double.NaN; }

        TrendPoint? Current()
        {
            if (curMin < 0 || (nCpu == 0 && nTemp == 0 && nRam == 0 && nGpu == 0)) return null;
            return new TrendPoint(curMin, Avg(sumCpu, nCpu), Avg(sumTemp, nTemp), Avg(sumRam, nRam), Avg(sumGpu, nGpu));
        }

        bool Close(long nowSec)
        {
            TrendPoint? c = Current();
            if (c == null) return false;
            TrendPoint p = new TrendPoint(c.Value.Min, Math.Round(c.Value.Cpu, 1), Math.Round(c.Value.Temp, 1), Math.Round(c.Value.Ram, 1), Math.Round(c.Value.Gpu, 1));
            if (points.Count > 0 && points[points.Count - 1].Min >= p.Min) return false;   // the clock went back
            points.Add(p);
            if (path != null)
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    File.AppendAllText(path, Format(p) + "\r\n", new UTF8Encoding(false));
                    fileRows++;
                }
                catch { }
            }
            Prune(nowSec);
            return true;
        }

        // Drops points older than 15 days while running too; the file is rewritten once a day's worth is stale.
        void Prune(long nowSec)
        {
            long cut = nowSec / 60 - KeepDays * 1440;
            int drop = 0;
            while (drop < points.Count && points[drop].Min < cut) drop++;
            if (points.Count - drop > MaxRows) drop = points.Count - MaxRows;
            if (drop > 0) points.RemoveRange(0, drop);
            if (path != null && fileRows > points.Count + 24 * 60 / BucketMin) Rewrite();
        }

        public int FileRows { get { return fileRows; } }

        void Rewrite()
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                foreach (TrendPoint p in points) sb.Append(Format(p)).Append("\r\n");
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
                fileRows = points.Count;
            }
            catch { }
        }

        // The chart's data: stored buckets of the last 24 hours plus the bucket being filled.
        public TrendView View(long nowSec)
        {
            TrendView v = new TrendView();
            v.ToMin = nowSec / 60; v.FromMin = v.ToMin - WindowMin;
            List<TrendPoint> all = new List<TrendPoint>(points);
            TrendPoint? c = Current();
            if (c != null && (all.Count == 0 || all[all.Count - 1].Min < c.Value.Min)) all.Add(c.Value);
            foreach (TrendPoint p in all)
            {
                v.LongPeakCpu = Max(v.LongPeakCpu, p.Cpu); v.LongPeakTemp = Max(v.LongPeakTemp, p.Temp);
                if (p.Min + BucketMin <= v.FromMin) continue;
                v.Points.Add(p);
                v.PeakCpu = Max(v.PeakCpu, p.Cpu); v.PeakTemp = Max(v.PeakTemp, p.Temp);
                v.PeakRam = Max(v.PeakRam, p.Ram); v.PeakGpu = Max(v.PeakGpu, p.Gpu);
            }
            v.Days = all.Count == 0 ? 0 : (int)Math.Max(1, Math.Min(KeepDays, Math.Ceiling((v.ToMin - all[0].Min) / 1440.0)));
            return v;
        }

        static double Max(double a, double b) { return double.IsNaN(a) ? b : double.IsNaN(b) ? a : Math.Max(a, b); }

        // The chart's lines: 1 run of points per stretch without a gap over 15 minutes.
        public static List<List<TrendPoint>> Runs(List<TrendPoint> pts, bool temp) { return Runs(pts, temp ? 1 : 0); }

        // series: 0 CPU, 1 temperature, 2 memory, 3 GPU.
        public static List<List<TrendPoint>> Runs(List<TrendPoint> pts, int series)
        {
            List<List<TrendPoint>> runs = new List<List<TrendPoint>>();
            List<TrendPoint> cur = null;
            long prev = long.MinValue;
            foreach (TrendPoint p in pts)
            {
                double v = p.Value(series);
                if (double.IsNaN(v)) { cur = null; continue; }
                if (cur == null || p.Min - prev > GapMin) { cur = new List<TrendPoint>(); runs.Add(cur); }
                cur.Add(p); prev = p.Min;
            }
            return runs;
        }
    }
}
