// HW Widget for Windows - the CPU and temperature history behind the card's "Last 24 hours" chart.
// C# 5 only. 5-minute averages, kept 15 days (like the usage widgets' history.json), in history.csv.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace HwWidget
{
    public struct TrendPoint
    {
        public long Min;          // Unix minutes at the start of the 5-minute bucket
        public double Cpu, Temp;  // average CPU % and temperature °C; NaN = not known
        public TrendPoint(long min, double cpu, double temp) { Min = min; Cpu = cpu; Temp = temp; }
    }

    // What the card draws: the last 24 hours, their peaks and the 15-day peaks.
    public sealed class TrendView
    {
        public List<TrendPoint> Points = new List<TrendPoint>();
        public long FromMin, ToMin;
        public double PeakCpu = double.NaN, PeakTemp = double.NaN, LongPeakCpu = double.NaN, LongPeakTemp = double.NaN;
        public int Days;   // whole days of history kept, 1 to 15
    }

    // path null = memory only (the self-test and --render never touch the real history).
    public sealed class TrendHistory
    {
        public const int BucketMin = 5, KeepDays = 15, MaxRows = KeepDays * 24 * 60 / BucketMin;   // 4,320 rows, about 80 KB
        public const int GapMin = 15;          // a longer break (sleep, widget stopped) breaks the chart's line
        public const int WindowMin = 24 * 60;  // the card shows the last 24 hours

        readonly string path;
        readonly List<TrendPoint> points = new List<TrendPoint>();
        int fileRows;   // rows in the file; it is rewritten once it holds a day more than the kept points
        long curMin = -1; double sumCpu, sumTemp; int nCpu, nTemp;

        public TrendHistory(string path) { this.path = path; }

        public static string DefaultPath { get { return Path.Combine(Settings.Dir, "history.csv"); } }
        public List<TrendPoint> Points { get { return points; } }

        public static long Bucket(long unixSec)
        {
            long m = (long)Math.Floor(unixSec / 60.0);
            return m - (((m % BucketMin) + BucketMin) % BucketMin);
        }

        // "29999995,23.4,61" ; an unknown value is left empty.
        public static string Format(TrendPoint p)
        {
            return p.Min.ToString(CultureInfo.InvariantCulture) + "," + Num(p.Cpu) + "," + Num(p.Temp);
        }

        static string Num(double v) { return double.IsNaN(v) ? "" : Math.Round(v, 1).ToString("0.#", CultureInfo.InvariantCulture); }

        // A damaged or out-of-range row is skipped, never trusted.
        public static bool Parse(string line, out TrendPoint p)
        {
            p = new TrendPoint(0, double.NaN, double.NaN);
            if (string.IsNullOrEmpty(line)) return false;
            string[] f = line.Trim().Split(',');
            if (f.Length != 3) return false;
            long min; double cpu = double.NaN, temp = double.NaN;
            if (!long.TryParse(f[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out min) || min <= 0 || min % BucketMin != 0) return false;
            if (f[1].Length > 0 && (!double.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out cpu) || cpu < 0 || cpu > 100)) return false;
            if (f[2].Length > 0 && (!double.TryParse(f[2], NumberStyles.Float, CultureInfo.InvariantCulture, out temp) || temp < -20 || temp > 130)) return false;
            if (double.IsNaN(cpu) && double.IsNaN(temp)) return false;
            p = new TrendPoint(min, cpu, temp);
            return true;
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
        public bool Add(long unixSec, double cpu, double temp)
        {
            long b = Bucket(unixSec);
            bool stored = false;
            if (curMin >= 0 && b != curMin) stored = Close(unixSec);
            if (b != curMin) { curMin = b; sumCpu = sumTemp = 0; nCpu = nTemp = 0; }
            if (!double.IsNaN(cpu)) { sumCpu += cpu; nCpu++; }
            if (!double.IsNaN(temp)) { sumTemp += temp; nTemp++; }
            return stored;
        }

        TrendPoint? Current()
        {
            if (curMin < 0 || (nCpu == 0 && nTemp == 0)) return null;
            return new TrendPoint(curMin, nCpu > 0 ? sumCpu / nCpu : double.NaN, nTemp > 0 ? sumTemp / nTemp : double.NaN);
        }

        bool Close(long nowSec)
        {
            TrendPoint? c = Current();
            if (c == null) return false;
            TrendPoint p = new TrendPoint(c.Value.Min, Math.Round(c.Value.Cpu, 1), Math.Round(c.Value.Temp, 1));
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
            }
            v.Days = all.Count == 0 ? 0 : (int)Math.Max(1, Math.Min(KeepDays, Math.Ceiling((v.ToMin - all[0].Min) / 1440.0)));
            return v;
        }

        static double Max(double a, double b) { return double.IsNaN(a) ? b : double.IsNaN(b) ? a : Math.Max(a, b); }

        // The chart's lines: 1 run of points per stretch without a gap over 15 minutes.
        public static List<List<TrendPoint>> Runs(List<TrendPoint> pts, bool temp)
        {
            List<List<TrendPoint>> runs = new List<List<TrendPoint>>();
            List<TrendPoint> cur = null;
            long prev = long.MinValue;
            foreach (TrendPoint p in pts)
            {
                double v = temp ? p.Temp : p.Cpu;
                if (double.IsNaN(v)) { cur = null; continue; }
                if (cur == null || p.Min - prev > GapMin) { cur = new List<TrendPoint>(); runs.Add(cur); }
                cur.Add(p); prev = p.Min;
            }
            return runs;
        }
    }
}
