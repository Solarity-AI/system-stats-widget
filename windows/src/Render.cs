// SPDX-FileCopyrightText: 2026 Solarity AI LLC <https://solarityai.com>
// SPDX-License-Identifier: LicenseRef-Solarity-AI-Use
// HW Widget for Windows - drawing (GDI+). Everything is drawn in device-independent pixels, then scaled.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;

namespace HwWidget
{
    public enum Fourth { Auto, Gpu, Disk }

    public sealed class Cell
    {
        public string Label = "", Value = "—";
        public double Frac = double.NaN;      // 0..1 for the bar, NaN = empty
        public Color Bar1, Bar2, LabelColor, ValueColor;
        public int Level;                     // 0 normal, 1 warm, 2 critical
        public string Spoken;                 // what a screen reader says instead of Value, when set
    }

    public static class Fmt
    {
        public static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        public const string Dash = "—";

        public static string Temp(double c, bool f)
        {
            if (double.IsNaN(c)) return Dash;
            double v = f ? c * 9 / 5 + 32 : c;
            return R(v).ToString("0", Inv) + "°";
        }
        public static string TempLong(double c, bool f)
        {
            if (double.IsNaN(c)) return Dash;
            return Temp(c, f) + (f ? "F" : "C");
        }
        public static string Pct(double p)
        {
            if (double.IsNaN(p)) return Dash;
            return R(Math.Max(0, Math.Min(100, p))).ToString("0", Inv) + "%";
        }
        public static string Rate(double bps)
        {
            if (double.IsNaN(bps)) return Dash;
            string[] u = { "B/s", "KB/s", "MB/s", "GB/s" };
            double v = Math.Max(0, bps); int i = 0;
            // Roll over on the value shown, as RateShort does: 999.6 B/s is "1.0 KB/s", never "1000 B/s" or "10.0 KB/s".
            while (v >= 999.5 && i < u.Length - 1) { v /= 1024; i++; }
            return (v < 9.95 && i > 0 ? v.ToString("0.0", Inv) : R(v).ToString("0", Inv)) + " " + u[i];
        }
        // The pill's 4-character rate: 0K, 999K, 1.0M, 9.9M, 10M, 999M, 1.0G (1024-based, per second).
        public static string RateShort(double bps)
        {
            if (double.IsNaN(bps)) return Dash;
            string[] u = { "K", "M", "G" };
            double v = Math.Max(0, bps) / 1024; int i = 0;
            while (v >= 999.5 && i < u.Length - 1) { v /= 1024; i++; }
            if (i > 0 && v < 9.95) return v.ToString("0.0", Inv) + u[i];
            return R(v).ToString("0", Inv) + u[i];
        }
        public static string GB(double g)
        {
            if (double.IsNaN(g)) return Dash;
            return (g < 9.95 ? g.ToString("0.0", Inv) : R(g).ToString("0", Inv)) + " GB";
        }
        // A process's memory: "640 MB" under 1 GB, else "1.2 GB" (1024-based).
        public static string Bytes(double b)
        {
            if (double.IsNaN(b)) return Dash;
            double mb = Math.Max(0, b) / (1024.0 * 1024);
            if (R(mb) < 1000) return R(mb).ToString("0", Inv) + " MB";
            return GB(mb / 1024);
        }
        // Half away from zero, as GNOME and macOS show it (Math.Round alone rounds 68.5 to 68).
        static double R(double v) { return Math.Round(v, MidpointRounding.AwayFromZero); }

        // Judged on the whole number shown, so 74.6 % reads "75%" and is amber, never "75%" in white.
        public static int Level(double v, double warn, double crit)
        {
            if (double.IsNaN(v)) return 0;
            v = R(v);
            return v >= crit ? 2 : v >= warn ? 1 : 0;
        }

        // Temperature: amber at 80 °C, red at 90 °C, judged on the number shown in the chosen unit (176 / 194 °F).
        public static int TempLevel(double c, bool f)
        {
            if (double.IsNaN(c)) return 0;
            return f ? Level(c * 9 / 5 + 32, 176, 194) : Level(c, 80, 90);
        }
    }

    public sealed class Palette
    {
        public bool Dark;
        public Color Bg1, Bg2, Text, SubText, Track, Sep, Warn, Crit, CardBg1, CardBg2, Shadow, Edge;
        public int BorderAlpha;

        public static Palette For(bool dark)
        {
            Palette p = new Palette();
            p.Dark = dark;
            if (dark)
            {
                p.Bg1 = Hex("#2A2A40"); p.Bg2 = Hex("#18182A");
                p.Text = Hex("#F8FAFC"); p.SubText = Hex("#A5ABC3");
                p.Track = Color.FromArgb(36, 255, 255, 255); p.Sep = Color.FromArgb(30, 255, 255, 255);
                p.Warn = Hex("#FCD34D"); p.Crit = Hex("#FCA5A5");
                p.CardBg1 = Hex("#26263B"); p.CardBg2 = Hex("#15151F");
                p.Shadow = Color.Black; p.BorderAlpha = 175; p.Edge = Color.FromArgb(70, 0, 0, 0);
            }
            else
            {
                p.Bg1 = Hex("#FFFFFF"); p.Bg2 = Hex("#EEF1F8");
                p.Text = Hex("#111827"); p.SubText = Hex("#5B6478");
                p.Track = Color.FromArgb(46, 17, 24, 39); p.Sep = Color.FromArgb(30, 17, 24, 39);
                p.Warn = Hex("#92400E"); p.Crit = Hex("#B91C1C");   // 4.5:1 or more on every light background
                p.CardBg1 = Hex("#FFFFFF"); p.CardBg2 = Hex("#F3F5FB");
                p.Shadow = Hex("#1E293B"); p.BorderAlpha = 235; p.Edge = Color.FromArgb(34, 15, 23, 42);
            }
            return p;
        }

        public static Color Hex(string h)
        {
            h = h.TrimStart('#');
            return Color.FromArgb(int.Parse(h.Substring(0, 2), NumberStyles.HexNumber),
                                  int.Parse(h.Substring(2, 2), NumberStyles.HexNumber),
                                  int.Parse(h.Substring(4, 2), NumberStyles.HexNumber));
        }
    }

    public static class Painter
    {
        public const float PillH = 34, PillPad = 8, CellW = 44, CompactCellW = 38;   // compact: the number and bar alone

        // Metric colours: bar gradient + label tint for dark and light taskbars.
        internal static readonly Color CpuA = Palette.Hex("#38BDF8"), CpuB = Palette.Hex("#3B82F6");
        internal static readonly Color RamA = Palette.Hex("#2DD4BF"), RamB = Palette.Hex("#14B8A6");
        internal static readonly Color GpuA = Palette.Hex("#A3E635"), GpuB = Palette.Hex("#4ADE80");
        internal static readonly Color DskA = Palette.Hex("#FBBF24"), DskB = Palette.Hex("#F97316");
        internal static readonly Color NetA = Palette.Hex("#A5B4FC"), NetB = Palette.Hex("#818CF8");
        internal static readonly Color HotRed = Palette.Hex("#EF4444");   // the heat ramp's end: red, never rose or pink

        static readonly double[] RampT = { 35, 50, 65, 75, 85, 95 };
        static readonly Color[] RampC = { Palette.Hex("#22D3EE"), Palette.Hex("#34D399"), Palette.Hex("#A3E635"),
                                          Palette.Hex("#FACC15"), Palette.Hex("#FB923C"), Palette.Hex("#EF4444") };

        public static Color TempColor(double c)
        {
            if (double.IsNaN(c)) return Palette.Hex("#94A3B8");
            if (c <= RampT[0]) return RampC[0];
            for (int i = 1; i < RampT.Length; i++)
                if (c <= RampT[i]) return Lerp(RampC[i - 1], RampC[i], (c - RampT[i - 1]) / (RampT[i] - RampT[i - 1]));
            return RampC[RampC.Length - 1];
        }

        static Color Lerp(Color a, Color b, double t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return Color.FromArgb((int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }
        static Color Darken(Color c, double t) { return Lerp(c, Color.FromArgb(c.A, 0, 0, 0), t); }
        static Color Lighten(Color c, double t) { return Lerp(c, Color.FromArgb(c.A, 255, 255, 255), t); }
        static Color Alpha(Color c, int a) { return Color.FromArgb(Math.Max(0, Math.Min(255, a)), c.R, c.G, c.B); }

        // Light-mode text colours are darkened by half, so every one reaches 4.5:1 on the light backgrounds.
        internal static Color LabelTint(Color accent, Palette p) { return p.Dark ? Lighten(accent, 0.2) : Darken(accent, 0.5); }
        internal static Color PinnedColor(Palette p) { return p.Dark ? Palette.Hex("#A78BFA") : Palette.Hex("#6D28D9"); }
        static Color BarTone(Color c, Palette p) { return p.Dark ? c : Darken(c, 0.1); }

        static Color ValueColor(int level, Palette p) { return level == 2 ? p.Crit : level == 1 ? p.Warn : p.Text; }

        public const int StaleSeconds = 15;

        // A reading older than 15 s — or 3 reading intervals when the user sets an interval above 5 s — counts as stale,
        // so a user interval above 15 s never turns live cells to dashes between normal refreshes.
        public static int StaleLimitSec(int intervalSec)
        {
            long scaled = Math.Max(0L, (long)intervalSec) * 3L;
            return scaled > int.MaxValue ? int.MaxValue : (int)Math.Max(StaleSeconds, scaled);
        }

        // True when the snapshot is missing, older than the stale limit, or more than 5 s ahead of the clock.
        public static bool IsStale(HwSnapshot s, DateTime nowUtc, int intervalSec)
        {
            if (s == null) return true;
            double age = (nowUtc - s.TakenUtc).TotalSeconds;
            return age > StaleLimitSec(intervalSec) || age < -5.0;
        }

        // Returns s while it is fresh, else a blank snapshot (all NaN -> dashes) so stopped readings never look live.
        public static HwSnapshot LiveSnapshot(HwSnapshot s, DateTime nowUtc, int intervalSec)
        {
            if (!IsStale(s, nowUtc, intervalSec)) return s;
            HwSnapshot blank = new HwSnapshot();
            blank.TakenUtc = s == null ? nowUtc : s.TakenUtc;
            return blank;
        }

        public static bool ShowsGpu(HwSnapshot s, Fourth f)
        {
            if (f == Fourth.Gpu) return true;
            if (f == Fourth.Disk) return false;
            return s != null && s.Gpus.Length > 0 && !double.IsNaN(s.GpuPercent);
        }

        // What a screen reader announces for the pill: "TEMP 61°, CPU 23%, RAM 58%, DISK unknown".
        public static string AccessibleText(Cell[] cells)
        {
            List<string> parts = new List<string>();
            foreach (Cell c in cells) parts.Add(c.Label + " " + (c.Value == Fmt.Dash ? "unknown" : c.Spoken ?? c.Value));
            return string.Join(", ", parts.ToArray());
        }

        public static Cell[] Cells(HwSnapshot s, bool fahrenheit, Fourth fourth, bool download, Palette p)
        {
            return Cells(s, fahrenheit, fourth, download, p, DateTime.UtcNow, 2);
        }

        public static Cell[] Cells(HwSnapshot s, bool fahrenheit, Fourth fourth, bool download, Palette p, DateTime nowUtc, int intervalSec)
        {
            bool showGpu = ShowsGpu(s, fourth);
            if (IsStale(s, nowUtc, intervalSec)) s = new HwSnapshot();
            List<Cell> cells = new List<Cell>();

            // 1. temperature: CPU, else GPU (labelled so) when the machine exposes no CPU sensor.
            Cell t = new Cell();
            double tc = s.CpuTempC; t.Label = "TEMP";
            if (double.IsNaN(tc) && !double.IsNaN(s.GpuTempC)) { tc = s.GpuTempC; t.Label = "GPU°"; }
            Color tcol = TempColor(tc);
            t.Value = Fmt.Temp(tc, fahrenheit);
            t.Frac = double.IsNaN(tc) ? double.NaN : (tc - 30) / 70.0;
            t.Bar1 = BarTone(TempColor(35), p); t.Bar2 = BarTone(tcol, p);
            t.Level = Fmt.TempLevel(tc, fahrenheit);
            t.LabelColor = LabelTint(tcol, p);
            t.ValueColor = t.Level > 0 ? ValueColor(t.Level, p) : (p.Dark ? Lighten(tcol, 0.45) : Darken(tcol, 0.5));
            cells.Add(t);

            cells.Add(Metric("CPU", s.CpuPercent, 75, 90, CpuA, CpuB, p));
            cells.Add(Metric("RAM", s.RamPercent, 80, 90, RamA, RamB, p));
            if (showGpu) cells.Add(Metric("GPU", s.GpuPercent, 85, 95, GpuA, GpuB, p));
            else cells.Add(Metric("DISK", s.DiskPercent, 80, 95, DskA, DskB, p));
            if (download) cells.Add(Down(s.NetDownBps, p));
            return cells.ToArray();
        }

        // Live download rate on a log scale up to 1 Gbit/s; never amber or red, since a fast download is good news.
        public static double NetFrac(double bps)
        {
            return double.IsNaN(bps) ? double.NaN : Math.Log10(1 + Math.Max(0, bps)) / Math.Log10(1 + 125e6);
        }

        static Cell Down(double bps, Palette p)
        {
            Cell c = new Cell();
            c.Label = "DOWN"; c.Value = Fmt.RateShort(bps); c.Spoken = Fmt.Rate(bps);
            c.Frac = NetFrac(bps);
            c.Bar1 = BarTone(NetA, p); c.Bar2 = BarTone(NetB, p);
            c.LabelColor = LabelTint(Lerp(NetA, NetB, 0.4), p);
            c.ValueColor = p.Text;
            return c;
        }

        static Cell Metric(string label, double v, double warn, double crit, Color a, Color b, Palette p)
        {
            Cell c = new Cell();
            c.Label = label; c.Value = Fmt.Pct(v);
            c.Frac = double.IsNaN(v) ? double.NaN : v / 100.0;
            c.Level = Fmt.Level(v, warn, crit); c.Bar1 = BarTone(c.Level == 2 ? Palette.Hex("#F59E0B") : a, p); c.Bar2 = BarTone(c.Level == 2 ? HotRed : c.Level == 1 ? Palette.Hex("#F59E0B") : b, p);
            c.LabelColor = LabelTint(Lerp(a, b, 0.4), p);
            c.ValueColor = ValueColor(c.Level, p);
            return c;
        }

        // ------------------------------------------------------------------ shapes and text
        static GraphicsPath Round(RectangleF r, float rad)
        {
            GraphicsPath gp = new GraphicsPath();
            rad = Math.Max(0.01f, Math.Min(rad, Math.Min(r.Width, r.Height) / 2));
            float d = rad * 2;
            gp.AddArc(r.X, r.Y, d, d, 180, 90);
            gp.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            gp.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            gp.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            gp.CloseFigure();
            return gp;
        }

        static string fontName;
        static string FontName
        {
            get
            {
                if (fontName != null) return fontName;
                fontName = "Segoe UI";
                try
                {
                    using (InstalledFontCollection fc = new InstalledFontCollection())
                        foreach (FontFamily ff in fc.Families)
                            if (ff.Name == "Segoe UI Variable Display") { fontName = ff.Name; break; }
                }
                catch { }
                return fontName;
            }
        }

        // Fonts and string formats are made once and kept: fonts are sized in DIP and scaled by the Graphics
        // transform, so a DPI or theme change needs no new ones. Drawing happens on the UI thread only.
        internal static int FontsMade, FormatsMade;
        static readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();
        static Font F(float px, FontStyle st)
        {
            string key = px.ToString("R", CultureInfo.InvariantCulture) + "|" + (int)st;
            Font f;
            if (!fonts.TryGetValue(key, out f)) { f = new Font(FontName, px, st, GraphicsUnit.Pixel); fonts[key] = f; FontsMade++; }
            return f;
        }

        // Everything the pill's image depends on: the same key draws the same pixels, so the repaint can be skipped.
        internal static string PillKey(Cell[] cells, Palette p, float scale, bool hover) { return PillKey(cells, p, scale, hover, false); }

        internal static string PillKey(Cell[] cells, Palette p, float scale, bool hover, bool compact)
        {
            System.Text.StringBuilder k = new System.Text.StringBuilder();
            k.Append(p.Dark ? 'D' : 'L').Append('|').Append(scale.ToString("R", CultureInfo.InvariantCulture)).Append('|').Append(hover ? 'H' : '-').Append(compact ? 'C' : '-');
            foreach (Cell c in cells)
                k.Append('|').Append(c.Label).Append('/').Append(c.Value).Append('/').Append(double.IsNaN(c.Frac) ? "-" : c.Frac.ToString("0.000", CultureInfo.InvariantCulture))
                 .Append('/').Append(c.Level).Append('/').Append(c.Bar1.ToArgb()).Append('/').Append(c.Bar2.ToArgb())
                 .Append('/').Append(c.LabelColor.ToArgb()).Append('/').Append(c.ValueColor.ToArgb());
            return k.ToString();
        }

        static readonly StringFormat[] formats = new StringFormat[3];   // by StringAlignment: Near, Center, Far
        // Test only (null in the widget): when set, every text cut short by its box (drawn with an ellipsis) is added, and
        // Longest keeps the widest text drawn.
        internal static List<string> Trimmed;
        internal static string Longest = "";
        static float longestW;
        internal static void TrackTrims() { Trimmed = new List<string>(); Longest = ""; longestW = 0; }
        static void Text(Graphics g, string s, Font f, Color c, RectangleF r, StringAlignment h)
        {
            StringFormat sf = formats[(int)h];
            if (sf == null)
            {
                sf = new StringFormat(StringFormat.GenericTypographic);
                sf.Alignment = h; sf.LineAlignment = StringAlignment.Center;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces;
                formats[(int)h] = sf; FormatsMade++;
            }
            using (SolidBrush b = new SolidBrush(c)) g.DrawString(s, f, b, r, sf);
            if (Trimmed != null && !string.IsNullOrEmpty(s))
            {
                float full = g.MeasureString(s, f, new SizeF(100000f, 1000f), sf).Width;
                if (full > r.Width + 0.5f) Trimmed.Add(s);
                if (full > longestW) { longestW = full; Longest = s; }
            }
        }

        static void Bar(Graphics g, RectangleF r, double frac, Color a, Color b, Palette p)
        {
            using (GraphicsPath track = Round(r, r.Height / 2))
            using (SolidBrush tb = new SolidBrush(double.IsNaN(frac) ? Alpha(p.Track, p.Track.A / 2) : p.Track)) g.FillPath(tb, track);
            if (double.IsNaN(frac)) return;
            float w = (float)(r.Width * Math.Max(0, Math.Min(1, frac)));
            if (w < r.Height) w = Math.Min(r.Width, r.Height);   // a visible dot even at 0-2%
            RectangleF fr = new RectangleF(r.X, r.Y, w, r.Height);
            using (GraphicsPath fill = Round(fr, r.Height / 2))
            using (LinearGradientBrush lb = new LinearGradientBrush(new RectangleF(r.X - 0.5f, r.Y, r.Width + 1, r.Height), a, b, 0f))
                g.FillPath(lb, fill);
        }

        static Graphics Prep(Bitmap bmp, float scale)
        {
            Graphics g = Graphics.FromImage(bmp);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.ScaleTransform(scale, scale);
            return g;
        }

        static LinearGradientBrush Rainbow(RectangleF r, int alpha)
        {
            LinearGradientBrush bb = new LinearGradientBrush(new RectangleF(r.X - 1, r.Y - 1, r.Width + 2, r.Height + 2), Color.Black, Color.White, 0f);
            ColorBlend cb = new ColorBlend(7);
            cb.Colors = new Color[] { Alpha(Palette.Hex("#22D3EE"), alpha), Alpha(Palette.Hex("#38BDF8"), alpha), Alpha(Palette.Hex("#2DD4BF"), alpha), Alpha(Palette.Hex("#34D399"), alpha),
                                      Alpha(Palette.Hex("#A3E635"), alpha), Alpha(Palette.Hex("#FACC15"), alpha), Alpha(Palette.Hex("#FB923C"), alpha) };
            cb.Positions = new float[] { 0f, 0.17f, 0.34f, 0.5f, 0.67f, 0.84f, 1f };
            bb.InterpolationColors = cb;
            return bb;
        }

        public static Size PillSize(int cells, float scale) { return PillSize(cells, scale, false); }

        public static Size PillSize(int cells, float scale, bool compact)
        {
            return new Size((int)Math.Ceiling((PillPad * 2 + (compact ? CompactCellW : CellW) * cells) * scale), (int)Math.Ceiling(PillH * scale));
        }

        // ------------------------------------------------------------------ the taskbar pill
        public static Bitmap Pill(Cell[] cells, Palette p, float scale, bool hover) { return Pill(cells, p, scale, hover, false); }

        // Compact (the menu's Compact pill): each cell shows its number and bar without the label, in a narrower cell.
        public static Bitmap Pill(Cell[] cells, Palette p, float scale, bool hover, bool compact)
        {
            float CellW = compact ? CompactCellW : Painter.CellW;
            float W = PillPad * 2 + CellW * cells.Length, H = PillH;
            Size sz = PillSize(cells.Length, scale, compact);
            Bitmap bmp = new Bitmap(sz.Width, sz.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Prep(bmp, scale))
            {
                RectangleF r = new RectangleF(0.75f, 0.75f, W - 1.5f, H - 1.5f);
                using (GraphicsPath path = Round(r, r.Height / 2))
                {
                    using (LinearGradientBrush bg = new LinearGradientBrush(new RectangleF(0, 0, W, H), p.Bg1, p.Bg2, 90f)) g.FillPath(bg, path);
                    if (hover) using (SolidBrush hb = new SolidBrush(p.Dark ? Color.FromArgb(18, 255, 255, 255) : Color.FromArgb(10, 30, 41, 59))) g.FillPath(hb, path);

                    // soft inner tint of each cell's accent colour, stronger when warm/critical
                    // A fresh Graphics has no clip, so ResetClip restores it; reading g.Clip would allocate a
                    // GDI+ Region on every paint that only the finalizer frees.
                    g.SetClip(path);
                    for (int i = 0; i < cells.Length; i++)
                    {
                        Cell c = cells[i];
                        int a = c.Level == 2 ? (p.Dark ? 34 : 30) : c.Level == 1 ? (p.Dark ? 22 : 18) : (p.Dark ? 10 : 6);
                        Color tint = c.Level == 2 ? p.Crit : c.Level == 1 ? p.Warn : Lerp(c.Bar1, c.Bar2, 0.5);
                        RectangleF cr = new RectangleF(PillPad + i * CellW - (i == 0 ? PillPad : 0), 0, CellW + (i == 0 || i == cells.Length - 1 ? PillPad : 0), H);
                        using (LinearGradientBrush tb = new LinearGradientBrush(new RectangleF(cr.X, -1, cr.Width, H + 2), Alpha(tint, 0), Alpha(tint, a), 90f))
                            g.FillRectangle(tb, cr);
                    }
                    g.ResetClip();

                    // glossy top highlight
                    using (Pen hl = new Pen(p.Dark ? Color.FromArgb(28, 255, 255, 255) : Color.FromArgb(180, 255, 255, 255), 1f))
                        g.DrawArc(hl, new RectangleF(r.X + 1.2f, r.Y + 1.2f, r.Height - 2.4f, r.Height - 2.4f), 200, 70);
                    using (Pen hl = new Pen(p.Dark ? Color.FromArgb(28, 255, 255, 255) : Color.FromArgb(180, 255, 255, 255), 1f))
                        g.DrawLine(hl, r.X + r.Height / 2, r.Y + 1.2f, r.Right - r.Height / 2, r.Y + 1.2f);

                    using (Pen edge = new Pen(p.Edge, 2.2f)) g.DrawPath(edge, path);
                    using (LinearGradientBrush bb = Rainbow(r, hover ? 255 : p.BorderAlpha))
                    using (Pen pen = new Pen(bb, 1.3f)) g.DrawPath(pen, path);
                }

                Font lf = F(8.6f, FontStyle.Bold), vf = F(13f, FontStyle.Bold);   // kept by F, never disposed here
                using (Pen sep = new Pen(p.Sep, 1f))
                {
                    for (int i = 0; i < cells.Length; i++)
                    {
                        Cell c = cells[i];
                        float x = PillPad + i * CellW;
                        if (i > 0) g.DrawLine(sep, x, 9.5f, x, H - 9.5f);
                        if (!compact) Text(g, c.Label, lf, c.LabelColor, new RectangleF(x, 3.7f, CellW, 9.4f), StringAlignment.Center);
                        bool unknown = c.Value == Fmt.Dash;
                        float vy = compact ? 5.6f : 11.6f;
                        Text(g, unknown ? "\u2013" : c.Value, vf, unknown ? Alpha(p.SubText, 150) : c.ValueColor, new RectangleF(x - 2, unknown ? vy + 1 : vy, CellW + 4, 15f), StringAlignment.Center);
                        Bar(g, new RectangleF(x + (compact ? 7 : 8), compact ? 24f : 27f, CellW - (compact ? 14 : 16), 2.6f), c.Frac, c.Bar1, c.Bar2, p);
                    }
                }
            }
            return bmp;
        }

        // ------------------------------------------------------------------ the hover card
        // The whole screen: the card fills the work area of the pill's monitor, all of its width and height (the taskbar and
        // the pill stay visible for the click that closes it), the same size for short and long content: spare height makes
        // the chart taller. CardZoom: the card is laid out on the work area divided by it and drawn that much larger, so its
        // text, rows and spacing read easily on the full-screen card.
        // 2 columns from 760 DIP wide, the 14" laptop included (live meters, per-core CPU, drives, adapters and, when room
        // is short, the chart on the left; the top-5 lists on the right), 1 column below (each list beside its meter).
        public const float CardMargin = 14, TwoColumnsFrom = 760;
        // A right column at least this wide (the 2560 monitor's) holds the top-5 lists in 2 sub-columns, so a program's
        // name and its number are never 1,000 DIP apart.
        public const float ListSubColumnsFrom = 900;
        public const float CardZoom = 1.1f;
        public const float DefaultWorkW = 1536, DefaultWorkH = 912;   // the 14" laptop's work area, when none is given
        public const float Pad = 20, ColGap = 32, HeadH = 54, FootH = 34, NoteH = 24;
        // Roomy sizes (the 27" Dell), then compact ones (the laptop): meters, list lines, list headings, gaps.
        public const float MeterH = 60, SectionGap = 12, LineH = 21, ListTitleH = 26, ListGap = 12, CoresH = 60, DriveH = 31, AdapterH = 23;
        public const float MeterCH = 50, SectionCGap = 6, LineCH = 18, ListTitleCH = 21, ListCGap = 7, CoreStripH = 20, DetailCH = 19;
        // The chart: its plot frame is 132 DIP (big), then 110 and 90 DIP (never lower); title, legend, hours and peaks add 94 DIP,
        // and 44 more when it is too narrow (under 560 DIP) for the legend and the 2 peaks to share their lines.
        public const float TrendBigPlot = 132, TrendChrome = 94, TrendNarrowExtra = 44, TrendNarrowW = 560;
        public const float TrendBigH = TrendBigPlot + TrendChrome;
        // Font tiers in DIP pixels: title 20 (15 pt), section 16 (12 pt), value 20, body 15 (11.25 pt), compact rows 14 (10.5 pt).
        const float TitlePx = 20, SectionPx = 16, ValuePx = 20, BodyPx = 15, CompactPx = 14;

        internal sealed class Detail { public string Label = "", Value = ""; public double Frac = double.NaN; public Color A, B; }

        internal sealed class Row
        {
            public string Title, Sub, Value; public double Frac; public Color A, B, ValueColor, Dot;
            public List<string[]> Top = new List<string[]>();   // the list: { name, value }, biggest first
            public List<double> TopVal = new List<double>();    // the list's numbers, for its small bars
            public string ListTitle = "", ListSaid = "top";     // the list's heading (2 columns) and what a screen reader calls it
            public double[] Cores;                              // CPU: per-core bars
            public List<Detail> Details = new List<Detail>();   // Disk: drives; Network: adapters
            public bool Gpu;                                    // a GPU row: its list can merge with the other GPUs' lists
        }

        // The card's size and how much of each part fits (pure, unit-tested).
        // H: the card's fixed height (= MaxH); ContentH: what its content needs, the chart's growth included (over H only
        // when not even the last fit step fits: the rest is clipped).
        internal sealed class CardLayout
        {
            public float W, H, MaxH, ContentH; public int Columns, ListCap; public bool Cores, Details; public int Trend;   // 0 none, 1 smaller, 2 big
            public bool Compact, CoreStrip, MergeGpu, ChartLeft, ChartRight; public float Plot;   // Plot: the chart's frame height, 0 = no chart
        }

        // The card's width in DIP: all of the work area's width (monitorW no longer changes it; it stays for the callers).
        public static float CardWidth(float monitorW, float workW)
        {
            return Math.Max(1f, workW);   // 1 DIP only so a bitmap is never empty
        }
        public static float CardWidth(float workW) { return CardWidth(workW, workW); }

        // The card's height in DIP: the same rule on the monitor's and the work area's heights.
        public static float CardHeight(float monitorH, float workH) { return CardWidth(monitorH, workH); }

        // Most detail first; each step gives up a little until the card fits its height (the work area's). The chart and
        // the spacing shrink, and the GPU lists merge, before any list goes under 5 lines.
        // { list lines, compact, merge GPU lists, per-core (2 bars, 1 strip, 0 none), drives and adapters, chart frame, chart on the left }
        static readonly int[][] FitSteps = {
            new int[] { 5, 0, 0, 2, 1, 132, 0 }, new int[] { 5, 0, 0, 2, 1, 90, 0 },
            new int[] { 5, 1, 0, 1, 1, 132, 1 }, new int[] { 5, 1, 0, 1, 1, 110, 1 }, new int[] { 5, 1, 0, 1, 1, 90, 1 },
            new int[] { 5, 1, 1, 1, 1, 132, 1 }, new int[] { 5, 1, 1, 1, 1, 110, 1 }, new int[] { 5, 1, 1, 1, 1, 90, 1 },
            new int[] { 5, 1, 1, 1, 0, 90, 1 }, new int[] { 5, 1, 1, 0, 0, 90, 1 },
            new int[] { 4, 1, 1, 0, 0, 90, 1 }, new int[] { 3, 1, 1, 0, 0, 90, 1 }, new int[] { 2, 1, 1, 0, 0, 90, 1 },
            new int[] { 1, 1, 1, 0, 0, 90, 1 }, new int[] { 1, 1, 1, 0, 0, 0, 1 }, new int[] { 0, 1, 1, 0, 0, 0, 1 } };

        // A work area that is the whole monitor (tests and renders).
        internal static CardLayout Layout(List<Row> rows, bool trend, bool note, float workW, float workH)
        {
            return Layout(rows, trend, note, workW, workH, workW, workH);
        }

        // monitorW/H: the pill's monitor, workW/H: its work area, in DIP. The card is H = MaxH tall whatever its content;
        // the chart's frame grows into its column's spare height (the chart under the meters on the left, or under both
        // columns), so what is still left sits at the bottom of a column.
        internal static CardLayout Layout(List<Row> rows, bool trend, bool note, float monitorW, float monitorH, float workW, float workH)
        {
            bool lists = false;
            foreach (Row r in rows) if (r.Top.Count > 0) lists = true;
            CardLayout best = null;
            foreach (int[] st in FitSteps)
            {
                CardLayout l = new CardLayout();
                l.W = CardWidth(monitorW, workW); l.MaxH = CardHeight(monitorH, workH); l.H = l.MaxH; l.Columns = lists && l.W >= TwoColumnsFrom ? 2 : 1;
                l.ListCap = st[0]; l.Compact = st[1] == 1; l.MergeGpu = st[2] == 1;
                l.Cores = st[3] > 0; l.CoreStrip = st[3] == 1; l.Details = st[4] == 1;
                l.Plot = trend ? st[5] : 0; l.Trend = l.Plot >= TrendBigPlot ? 2 : l.Plot > 0 ? 1 : 0;
                l.ChartLeft = st[6] == 1 && l.Columns == 2;
                l.ContentH = Height(rows, l, note);
                best = l;
                if (l.ContentH <= l.MaxH) break;
            }
            // A step may have dropped the per-core strip or the drives and adapters when the lists were what did not fit:
            // give them back (cores first) when the card still fits.
            if (best.ContentH <= best.MaxH)
                for (int k = 0; k < 2; k++)
                {
                    bool cores = best.Cores, strip = best.CoreStrip, details = best.Details;
                    if (k == 0 && !best.Cores) { best.Cores = true; best.CoreStrip = best.Compact; }
                    else if (k == 1 && !best.Details) best.Details = true;
                    else continue;
                    float h = Height(rows, best, note);
                    if (h <= best.MaxH) best.ContentH = h;
                    else { best.Cores = cores; best.CoreStrip = strip; best.Details = details; }
                }
            PlaceChart(rows, best, note);
            if (best.Plot > 0 && best.ContentH < best.H)
            {
                float avail = best.H - HeadH - (note ? NoteH : 0) - FootH;
                float grow = best.ChartLeft ? avail - LeftColumnH(rows, best) : best.ChartRight ? avail - RightColumnH(rows, best) : best.H - best.ContentH;
                if (grow > 0) { best.Plot += grow; best.ContentH = Height(rows, best, note); }
            }
            return best;
        }

        // 2 columns: the chart goes where it leaves the least blank space at a column's bottom, as the card is the whole
        // work area tall and the chart grows into what is left: under both columns (the blank is the 2 columns'
        // difference), under the meters (the blank is below the lists) or under the lists (below the meters).
        internal static void PlaceChart(List<Row> rows, CardLayout l, bool note)
        {
            if (l.Columns != 2 || l.Plot <= 0 || l.ContentH > l.MaxH) return;
            bool wasLeft = l.ChartLeft;
            l.ChartLeft = l.ChartRight = false;
            int pick = -1; float least = float.MaxValue;
            for (int k = 0; k < 3; k++)
            {
                l.ChartLeft = k == 1; l.ChartRight = k == 2;
                float blank = ChartBlank(rows, l, note);
                if (Height(rows, l, note) > l.MaxH || blank >= least) continue;
                pick = k; least = blank;
            }
            if (pick < 0) { l.ChartLeft = wasLeft; l.ChartRight = false; }
            else { l.ChartLeft = pick == 1; l.ChartRight = pick == 2; }
            l.ContentH = Height(rows, l, note);
        }

        // The blank height at the bottom of the shorter column once the chart has grown into the card, for l's placement.
        internal static float ChartBlank(List<Row> rows, CardLayout l, bool note)
        {
            bool cl = l.ChartLeft, cr = l.ChartRight;
            l.ChartLeft = l.ChartRight = false;
            int[] col; float[] off;
            float left = LeftColumnH(rows, l), right = PlaceLists(ListRows(rows, l), l, out col, out off);
            l.ChartLeft = cl; l.ChartRight = cr;
            float avail = l.H - HeadH - (note ? NoteH : 0) - FootH;
            return cl ? Math.Max(0, avail - right) : cr ? Math.Max(0, avail - left) : Math.Abs(left - right);
        }

        internal static float ChartH(CardLayout l, float w) { return l.Plot <= 0 ? 0 : l.Plot + TrendChrome + (w < TrendNarrowW ? TrendNarrowExtra : 0); }
        static float ColumnW(CardLayout l) { return (l.W - Pad * 2 - ColGap) / 2; }
        internal static int ListCols(CardLayout l) { return l.Columns == 2 && ColumnW(l) >= ListSubColumnsFrom ? 2 : 1; }
        static float ListColW(CardLayout l) { return ListCols(l) == 2 ? (ColumnW(l) - ColGap) / 2 : ColumnW(l); }

        // Where each list of the right column goes: each into the shorter sub-column, in order (1 sub-column: stacked).
        // col[i], off[i]: the i-th list's sub-column and its top offset; returns the right column's height.
        internal static float PlaceLists(List<Row> lists, CardLayout l, out int[] col, out float[] off)
        {
            int cols = ListCols(l);
            float[] h = new float[cols];
            col = new int[lists.Count]; off = new float[lists.Count];
            for (int i = 0; i < lists.Count; i++)
            {
                int n = Lines(lists[i], l);
                int c = cols == 2 && h[1] < h[0] ? 1 : 0;
                col[i] = c; off[i] = h[c];
                if (n > 0) h[c] += ListHead(l) + n * Line(l) + (l.Compact ? ListCGap : ListGap);
            }
            float m = 0; foreach (float v in h) m = Math.Max(m, v);
            return m;
        }
        static float MeterHeight(CardLayout l) { return l.Compact ? MeterCH : MeterH; }
        static float Gap(CardLayout l) { return l.Compact ? SectionCGap : SectionGap; }
        static float Line(CardLayout l) { return l.Compact ? LineCH : LineH; }
        static float ListHead(CardLayout l) { return l.Compact ? ListTitleCH : ListTitleH; }

        internal static float LeftH(Row r, CardLayout l)
        {
            float h = MeterHeight(l);
            if (l.Cores && r.Cores != null && r.Cores.Length > 0) h += l.CoreStrip ? CoreStripH : CoresH;
            if (l.Details) foreach (Detail d in r.Details) h += l.Compact ? DetailCH : double.IsNaN(d.Frac) ? AdapterH : DriveH;
            return h;
        }

        internal static int Lines(Row r, CardLayout l) { return Math.Min(l.ListCap, r.Top.Count); }

        // The right column's lists: each row's, the GPUs' merged into 1 (each program at its busiest GPU) when asked.
        internal static List<Row> ListRows(List<Row> rows, CardLayout l)
        {
            List<Row> res = new List<Row>(), gpus = new List<Row>();
            foreach (Row r in rows) if (r.Gpu && r.Top.Count > 0) gpus.Add(r);
            bool merge = l.MergeGpu && gpus.Count > 1, added = false;
            foreach (Row r in rows)
            {
                if (r.Top.Count == 0) continue;
                if (!merge || !r.Gpu) { res.Add(r); continue; }
                if (added) continue;
                added = true;
                Row m = new Row(); m.Title = "GPU"; m.A = r.A; m.B = r.B; m.Gpu = true; m.ListTitle = "GPU · top programs, all GPUs";
                Dictionary<string, int> at = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                List<string[]> top = new List<string[]>(); List<double> val = new List<double>();
                foreach (Row gr in gpus)
                    for (int i = 0; i < gr.Top.Count; i++)
                    {
                        int k;
                        if (at.TryGetValue(gr.Top[i][0], out k)) { if (gr.TopVal[i] > val[k]) { val[k] = gr.TopVal[i]; top[k] = gr.Top[i]; } }
                        else { at[gr.Top[i][0]] = top.Count; top.Add(gr.Top[i]); val.Add(gr.TopVal[i]); }
                    }
                int[] order = new int[top.Count];
                for (int i = 0; i < order.Length; i++) order[i] = i;
                Array.Sort(order, delegate(int a, int b) { int c = val[b].CompareTo(val[a]); return c != 0 ? c : a.CompareTo(b); });
                foreach (int i in order) { m.Top.Add(top[i]); m.TopVal.Add(val[i]); }
                res.Add(m);
            }
            return res;
        }

        // The left column's height in 2 columns: the meters and, when it sits there, the chart.
        static float LeftColumnH(List<Row> rows, CardLayout l)
        {
            float left = 0;
            foreach (Row r in rows) left += LeftH(r, l) + Gap(l);
            if (l.ChartLeft) left += ChartH(l, ColumnW(l));
            return left;
        }

        // The right column's height in 2 columns: the lists and, when it sits there, the chart.
        static float RightColumnH(List<Row> rows, CardLayout l)
        {
            int[] col; float[] off;
            return PlaceLists(ListRows(rows, l), l, out col, out off) + (l.ChartRight ? ChartH(l, ColumnW(l)) : 0);
        }

        static float Height(List<Row> rows, CardLayout l, bool note)
        {
            float body = 0, w = l.W - Pad * 2;
            if (l.Columns == 2)
            {
                body = Math.Max(LeftColumnH(rows, l), RightColumnH(rows, l));
            }
            else
                foreach (Row r in rows) body += Math.Max(LeftH(r, l), Lines(r, l) * Line(l) + 4) + Gap(l);
            return HeadH + body + (l.ChartLeft || l.ChartRight ? 0 : ChartH(l, w)) + (note ? NoteH : 0) + FootH;
        }

        static void AddTop(Row r, TopProc[] top, Func<double, string> fmt)
        {
            if (top == null) return;
            foreach (TopProc t in top) { r.Top.Add(new string[] { t.Name, fmt(t.Value) }); r.TopVal.Add(t.Value); }
        }

        // Busy rows turn their bar amber (warm) or amber-to-red (critical), matching the pill.
        static void Heat(Row r, int level)
        {
            if (level == 2) { r.A = Palette.Hex("#F59E0B"); r.B = HotRed; }
            else if (level == 1) r.B = Palette.Hex("#F59E0B");
        }

        internal static string ShortGpu(string name)
        {
            return (name ?? "").Replace("NVIDIA ", "").Replace("(R)", "").Replace("(TM)", "").Replace(" with Max-Q Design", " Max-Q");
        }

        internal static string Connections(double n) { return n.ToString("0", Fmt.Inv) + (Math.Round(n) == 1 ? " connection" : " connections"); }

        // What a screen reader announces for the card, row by row in the pill's wording style:
        // "Temperature 61°C (CPU, ACPI thermal zone CPUZ), CPU 23% (...), ..., Network 178 KB/s download (21 KB/s upload)".
        internal static string CardAccessibleText(HwSnapshot s, bool f)
        {
            List<string> parts = new List<string>();
            foreach (Row r in CardRows(s, f, Palette.For(true)))
            {
                string value = r.Value.StartsWith("↓ ") ? r.Value.Substring(2) + " download" : r.Value;
                string sub = (r.Sub ?? "").Replace("↑ ", "").Replace(" · ", ", ");
                string said = r.Title + " " + value + (sub.Length > 0 ? " (" + sub + ")" : "");
                if (r.Top.Count > 0)
                {
                    List<string> top = new List<string>();
                    foreach (string[] t in r.Top) top.Add(t[0] + " " + t[1]);
                    said += ", " + r.ListSaid + ": " + string.Join(", ", top.ToArray());
                }
                parts.Add(said.Replace(Fmt.Dash, "unknown"));
            }
            return string.Join(", ", parts.ToArray());
        }

        // The CPU value is "% Processor Utility" (Task Manager's number), which counts turbo and can read far above the time
        // the CPU is busy. The card says the busy time first, so the ellipsis on a long CPU name never cuts it.
        internal static string CpuSub(HwSnapshot s)
        {
            if (double.IsNaN(s.CpuBusyPercent)) return s.CpuName;
            string sub = "Busy " + Fmt.Pct(s.CpuBusyPercent) + " · Utility counts turbo";
            string name = ShortCpu(s.CpuName);
            return name.Length == 0 ? sub : sub + " · " + name;
        }

        // "Intel(R) Core(TM) i7-10850H CPU @ 2.70GHz" -> "Intel Core i7-10850H": room for the busy time on a 2-column card.
        internal static string ShortCpu(string name)
        {
            string n = (name ?? "").Replace("(R)", "").Replace("(TM)", "");
            int at = n.IndexOf(" @ ", StringComparison.Ordinal);
            if (at > 0) n = n.Substring(0, at);
            if (n.EndsWith(" CPU", StringComparison.Ordinal)) n = n.Substring(0, n.Length - 4);
            while (n.Contains("  ")) n = n.Replace("  ", " ");
            return n.Trim();
        }

        internal static List<Row> CardRows(HwSnapshot s, bool f, Palette p)
        {
            List<Row> rows = new List<Row>();
            Row r;

            r = new Row(); r.Title = "Temperature";
            r.Sub = double.IsNaN(s.CpuTempC) ? (string.IsNullOrEmpty(s.CpuTempHint) ? "No CPU sensor readable without admin" : s.CpuTempHint) : (string.IsNullOrEmpty(s.CpuTempSource) ? "CPU" : "CPU · " + s.CpuTempSource) + (string.IsNullOrEmpty(s.CpuTempHint) ? "" : " · " + s.CpuTempHint);
            r.Value = Fmt.TempLong(s.CpuTempC, f);
            r.Frac = double.IsNaN(s.CpuTempC) ? double.NaN : (s.CpuTempC - 30) / 70.0;
            r.A = TempColor(35); r.B = TempColor(s.CpuTempC); r.Dot = r.B;
            int tl = Fmt.TempLevel(s.CpuTempC, f);
            r.ValueColor = tl > 0 ? ValueColor(tl, p) : (p.Dark ? Lighten(r.B, 0.35) : Darken(r.B, 0.5));
            r.ListTitle = "Temperature · hottest sensors"; r.ListSaid = "hottest";
            AddTop(r, s.Sensors, delegate(double c) { return Fmt.TempLong(c, f); });
            rows.Add(r);

            r = new Row(); r.Title = "CPU"; r.Sub = CpuSub(s); r.Value = Fmt.Pct(s.CpuPercent);
            r.Frac = s.CpuPercent / 100; r.A = CpuA; r.B = CpuB; r.ValueColor = ValueColor(Fmt.Level(s.CpuPercent, 75, 90), p); Heat(r, Fmt.Level(s.CpuPercent, 75, 90));
            r.ListTitle = "CPU · top programs";
            AddTop(r, s.TopCpu, Fmt.Pct);
            r.Cores = s.CorePercent;
            rows.Add(r);

            r = new Row(); r.Title = "Memory";
            r.Sub = double.IsNaN(s.RamUsedGB) ? "Usage unavailable" : Fmt.GB(s.RamUsedGB).Replace(" GB", "") + " of " + Fmt.GB(s.RamTotalGB) + " in use";
            r.Value = Fmt.Pct(s.RamPercent); r.Frac = s.RamPercent / 100; r.A = RamA; r.B = RamB;
            r.ValueColor = ValueColor(Fmt.Level(s.RamPercent, 80, 90), p); Heat(r, Fmt.Level(s.RamPercent, 80, 90));
            r.ListTitle = "Memory · top programs";
            AddTop(r, s.TopRam, Fmt.Bytes);
            rows.Add(r);

            foreach (GpuInfo gi in s.Gpus)
            {
                r = new Row(); r.Title = s.Gpus.Length > 1 ? (gi.Integrated ? "GPU (integrated)" : "GPU") : "GPU";
                List<string> parts = new List<string>();
                if (!double.IsNaN(gi.TempC)) parts.Add(Fmt.TempLong(gi.TempC, f));
                if (!double.IsNaN(gi.MemUsedGB) && !gi.Integrated) parts.Add(Fmt.GB(gi.MemUsedGB) + " VRAM");
                parts.Add(ShortGpu(gi.Name));
                r.Sub = string.Join(" · ", parts.ToArray());
                r.Value = Fmt.Pct(gi.Percent); r.Frac = gi.Percent / 100; r.A = GpuA; r.B = GpuB;
                r.ValueColor = ValueColor(Fmt.Level(gi.Percent, 85, 95), p); Heat(r, Fmt.Level(gi.Percent, 85, 95));
                r.ListTitle = r.Title + " · top programs"; r.Gpu = true;
                AddTop(r, gi.Top, Fmt.Pct);
                rows.Add(r);
            }

            // Windows has no per-process network counter without admin rights: the list is each app's data read,
            // which counts disk reads and network downloads together, so it sits under Disk and says so.
            bool reads = s.TopRead != null && s.TopRead.Length > 0;
            r = new Row(); r.Title = "Disk"; r.Sub = reads ? "Busiest drive · apps by data read, incl. network" : "Busiest drive, active time"; r.Value = Fmt.Pct(s.DiskPercent);
            r.ListTitle = "Disk · apps by data read, incl. network";
            AddTop(r, s.TopRead, Fmt.Rate);
            r.Frac = s.DiskPercent / 100; r.A = DskA; r.B = DskB; r.ValueColor = ValueColor(Fmt.Level(s.DiskPercent, 80, 95), p); Heat(r, Fmt.Level(s.DiskPercent, 80, 95));
            if (s.Drives != null)
                foreach (DriveUse d in s.Drives)
                {
                    Detail dd = new Detail();
                    dd.Label = d.Name + (string.IsNullOrEmpty(d.Label) ? "" : " " + d.Label);
                    dd.Value = Fmt.GB(d.UsedGB).Replace(" GB", "") + " of " + Fmt.GB(d.TotalGB) + " used" + (double.IsNaN(d.BusyPercent) ? "" : " · " + Fmt.Pct(d.BusyPercent) + " busy");
                    dd.Frac = d.TotalGB > 0 ? d.UsedGB / d.TotalGB : double.NaN;
                    if (double.IsNaN(dd.Frac)) dd.Frac = 0;
                    dd.A = DskA; dd.B = dd.Frac >= 0.9 ? HotRed : DskB;
                    r.Details.Add(dd);
                }
            rows.Add(r);

            // Per-program bytes need admin rights; open connections don't, so the list ranks programs by those and says so.
            bool conns = s.TopConn != null && s.TopConn.Length > 0;
            r = new Row(); r.Title = "Network"; r.Sub = "↑ " + Fmt.Rate(s.NetUpBps) + " upload" + (conns ? " · apps by open connections" : "");
            r.Value = "↓ " + Fmt.Rate(s.NetDownBps);
            r.Frac = NetFrac(s.NetDownBps);   // log scale to 1 Gbit/s
            r.A = NetA; r.B = NetB; r.ValueColor = p.Text;
            r.ListTitle = "Network · programs by open connections"; r.ListSaid = "by connections";
            AddTop(r, s.TopConn, Connections);
            if (s.Adapters != null)
                foreach (NetAdapter a in s.Adapters)
                {
                    Detail dd = new Detail();
                    dd.Label = a.Name; dd.Value = "↓ " + Fmt.Rate(a.DownBps) + "   ↑ " + Fmt.Rate(a.UpBps);
                    r.Details.Add(dd);
                }
            rows.Add(r);
            return rows;
        }

        // The card header's right word: "Live" once a reading exists; before the first one, what the card is waiting for
        // (its dashes would otherwise read as broken sensors).
        public static string HeaderState(HwSnapshot s)
        {
            bool none = s == null || (double.IsNaN(s.CpuPercent) && double.IsNaN(s.RamPercent));
            return none ? "Waiting for the first reading…" : "Live";
        }

        public static Bitmap Card(HwSnapshot s, bool fahrenheit, Palette p, float scale, bool pinned) { return Card(s, fahrenheit, p, scale, pinned, null, null); }
        public static Bitmap Card(HwSnapshot s, bool fahrenheit, Palette p, float scale, bool pinned, string note) { return Card(s, fahrenheit, p, scale, pinned, note, null); }
        public static Bitmap Card(HwSnapshot s, bool fahrenheit, Palette p, float scale, bool pinned, string note, TrendView trend)
        {
            return Card(s, fahrenheit, p, scale, pinned, note, trend, DefaultWorkW, DefaultWorkH);
        }

        internal static readonly Color TrendTemp = Palette.Hex("#FB923C");

        // The chart shows once 2 or more 5-minute averages exist.
        public static bool HasTrend(TrendView t) { return t != null && t.Points.Count >= 2; }

        // "Peak 87% CPU · 74% RAM · 40% GPU · 74°C" over the last 24 hours, and the same over 15 days once more than 1 day is kept.
        internal static string TrendPeak(TrendView t, bool f) { return "Peak " + Peaks(t.PeakCpu, t.PeakRam, t.PeakGpu, t.PeakTemp, f); }
        internal static string TrendLongPeak(TrendView t, bool f)
        {
            if (t.Days < 2) return "";
            return t.Days.ToString(CultureInfo.InvariantCulture) + "-day peak " + Fmt.Pct(t.LongPeakCpu) + " CPU · " + Fmt.TempLong(t.LongPeakTemp, f);
        }

        static string Peaks(double cpu, double ram, double gpu, double temp, bool f)
        {
            string s = Fmt.Pct(cpu) + " CPU";
            if (!double.IsNaN(ram)) s += " · " + Fmt.Pct(ram) + " RAM";
            if (!double.IsNaN(gpu)) s += " · " + Fmt.Pct(gpu) + " GPU";
            return s + " · " + Fmt.TempLong(temp, f);
        }

        internal static readonly string[] TrendNames = { "CPU", "temperature", "RAM", "GPU" };
        internal static Color TrendColor(int series) { return series == 0 ? CpuA : series == 1 ? TrendTemp : series == 2 ? RamA : GpuA; }

        // The card's "Last 24 hours" section: CPU %, memory %, GPU % and temperature °C on 1 shared 0-100 scale, like the
        // usage widgets' week chart (title and legend above, a framed chart with 25/50/75 gridlines, hours and peaks below).
        // plotH: the frame's height; under 560 DIP wide the legend and the 15-day peak get lines of their own.
        // The plot's x ranges with no CPU reading: between 2 runs, and before the first one (the hours before the widget ran).
        internal static List<float[]> NoDataGaps(TrendView t, RectangleF plot)
        {
            List<float[]> gaps = new List<float[]>();
            double span = Math.Max(1, t.ToMin - t.FromMin);
            Func<double, float> X = delegate(double min) { return Math.Max(plot.X, Math.Min(plot.Right, plot.X + (float)((min - t.FromMin) / span) * plot.Width)); };
            double prevEnd = t.FromMin;
            foreach (List<TrendPoint> run in TrendHistory.Runs(t.Points, 0))
            {
                double start = run[0].Min, end = run[run.Count - 1].Min + TrendHistory.BucketMin;
                if (start - prevEnd > TrendHistory.GapMin) { float a = X(prevEnd), b = X(start); if (b - a >= 2) gaps.Add(new float[] { a, b }); }
                prevEnd = end;
            }
            return gaps;
        }

        static void DrawTrend(Graphics g, float x, float y, float w, TrendView t, bool f, Palette p, float plotH)
        {
            Font sf = F(SectionPx, FontStyle.Bold), bf = F(BodyPx, FontStyle.Regular);
            bool narrow = w < TrendNarrowW;
            Text(g, "Last 24 hours", sf, p.Text, new RectangleF(x, y + 2, 200, 24), StringAlignment.Near);
            int[] legend = { 1, 3, 2, 0 };   // drawn right to left: temperature, GPU, RAM, CPU
            float lx = x + w, ly = narrow ? y + 24 : y;
            foreach (int k in legend)
            {
                if (k != 1 && !HasSeries(t, k)) continue;
                float ww = g.MeasureString(TrendNames[k], bf).Width;
                lx -= ww;
                Text(g, TrendNames[k], bf, p.SubText, new RectangleF(lx, ly + 3, ww + 2, 22), StringAlignment.Near);
                float sw = 16; lx -= sw + 6;
                using (Pen lp = new Pen(TrendColor(k), 2.6f)) g.DrawLine(lp, lx, ly + 14.5f, lx + sw, ly + 14.5f);
                lx -= 16;
            }
            RectangleF fr = new RectangleF(x, y + 32 + (narrow ? 22 : 0), w, plotH);
            using (GraphicsPath fp = Round(fr, 8))
            {
                // A dark inset under the lines (a darker plane than the card), not a lighter grey slab.
                using (SolidBrush fb = new SolidBrush(p.Dark ? Color.FromArgb(64, 0, 0, 0) : Color.FromArgb(12, 30, 41, 59))) g.FillPath(fb, fp);
                using (Pen fe = new Pen(p.Sep, 1f)) g.DrawPath(fe, fp);
            }
            RectangleF plot = new RectangleF(fr.X + 4, fr.Y + 6, fr.Width - 8, fr.Height - 12);
            using (Pen grid = new Pen(Alpha(p.Sep, p.Sep.A * 2 / 3), 1f))
            {
                grid.DashStyle = DashStyle.Dot;
                for (int q = 1; q <= 3; q++) { float gy = plot.Bottom - plot.Height * q / 4; g.DrawLine(grid, fr.X + 4, gy, fr.Right - 4, gy); }
                for (int q = 1; q <= 3; q++) { float gx = plot.X + plot.Width * q / 4; g.DrawLine(grid, gx, fr.Y + 4, gx, fr.Bottom - 4); }
            }
            double span = Math.Max(1, t.ToMin - t.FromMin);
            g.SetClip(fr);
            // Hours with no reading (the PC was off or asleep) get a hatched "no data" band, so a gap reads as a gap and
            // not as a drawing fault.
            foreach (float[] gap in NoDataGaps(t, plot))
            {
                RectangleF band = new RectangleF(gap[0], fr.Y + 1, gap[1] - gap[0], fr.Height - 2);
                using (HatchBrush hb = new HatchBrush(HatchStyle.WideUpwardDiagonal, Alpha(p.Sep, Math.Min(255, p.Sep.A * 3 / 2)), Color.Transparent)) g.FillRectangle(hb, band);
                // The label sits mid-band on a chip of the card's colour, clear of the frame and readable over the hatch.
                Font nf = F(CompactPx, FontStyle.Regular);
                float lw = g.MeasureString("no data", nf).Width;
                if (band.Width >= 16)   // a narrow band's chip overhangs it, centred
                {
                    RectangleF chip = new RectangleF(band.X + (band.Width - lw - 10) / 2, fr.Y + (fr.Height - 22) / 2, lw + 10, 22);
                    using (GraphicsPath cp = Round(chip, 6))
                    using (SolidBrush cb = new SolidBrush(p.CardBg1)) using (Pen ce = new Pen(p.Sep, 1f)) { g.FillPath(cb, cp); g.DrawPath(ce, cp); }
                    Text(g, "no data", nf, p.Text, chip, StringAlignment.Center);
                }
            }
            foreach (int k in new int[] { 1, 3, 2, 0 })   // the temperature first, CPU last on top
            {
                using (Pen lp = new Pen(TrendColor(k), k == 0 ? 2.2f : 1.8f))
                {
                    lp.LineJoin = LineJoin.Round;
                    foreach (List<TrendPoint> run in TrendHistory.Runs(t.Points, k))
                    {
                        PointF[] pts = new PointF[run.Count];
                        for (int i = 0; i < run.Count; i++)
                        {
                            double v = Math.Max(0, Math.Min(100, run[i].Value(k)));
                            float px = plot.X + (float)((run[i].Min + TrendHistory.BucketMin / 2.0 - t.FromMin) / span) * plot.Width;
                            pts[i] = new PointF(Math.Max(plot.X, Math.Min(plot.Right, px)), plot.Bottom - (float)(v / 100) * plot.Height);
                        }
                        if (pts.Length == 1) using (SolidBrush db = new SolidBrush(lp.Color)) g.FillEllipse(db, pts[0].X - 2, pts[0].Y - 2, 4, 4);
                        else g.DrawLines(lp, pts);
                    }
                }
            }
            g.ResetClip();
            float ay = fr.Bottom + 2;
            string[] hours = { "24 h ago", "18 h", "12 h", "6 h", "now" };
            for (int q = 0; q < 5; q++)
            {
                float cx = plot.X + plot.Width * q / 4;
                StringAlignment al = q == 0 ? StringAlignment.Near : q == 4 ? StringAlignment.Far : StringAlignment.Center;
                RectangleF hr = q == 0 ? new RectangleF(fr.X, ay, 120, 20) : q == 4 ? new RectangleF(fr.Right - 120, ay, 120, 20) : new RectangleF(cx - 60, ay, 120, 20);
                Text(g, hours[q], bf, p.SubText, hr, al);
            }
            float py = ay + 22;
            if (narrow)
            {
                Text(g, TrendPeak(t, f), bf, p.SubText, new RectangleF(x, py, w, 22), StringAlignment.Near);
                Text(g, TrendLongPeak(t, f), bf, p.SubText, new RectangleF(x, py + 22, w, 22), StringAlignment.Near);
            }
            else
            {
                Text(g, TrendPeak(t, f), bf, p.SubText, new RectangleF(x, py, w * 0.58f, 22), StringAlignment.Near);
                Text(g, TrendLongPeak(t, f), bf, p.SubText, new RectangleF(x + w * 0.58f, py, w * 0.42f, 22), StringAlignment.Far);
            }
        }

        static bool HasSeries(TrendView t, int k) { foreach (TrendPoint q in t.Points) if (!double.IsNaN(q.Value(k))) return true; return false; }

        // A live meter: dot, title, value on the right, sub text, bar (compact: 50 DIP high, the sub text at 14 px).
        static void DrawMeter(Graphics g, Row r, float x, float y, float w, Palette p, bool compact)
        {
            Font tf = F(SectionPx, FontStyle.Bold), vf = F(ValuePx, FontStyle.Bold), bf = F(compact ? CompactPx : BodyPx, FontStyle.Regular);
            float dy = compact ? -1 : 0;
            if (r.Dot.A > 0) using (SolidBrush sd = new SolidBrush(r.Dot)) g.FillEllipse(sd, x, y + 8 + dy, 11, 11);
            else using (LinearGradientBrush ib = new LinearGradientBrush(new RectangleF(x, y + 7 + dy, 12, 12), r.A, r.B, 45f))
                g.FillEllipse(ib, x, y + 8 + dy, 11, 11);
            float valueW = g.MeasureString(r.Value, vf).Width;
            Text(g, r.Value, vf, r.Value == Fmt.Dash ? p.SubText : r.ValueColor, new RectangleF(x + w - Math.Min(w * 0.6f, valueW + 8), y + dy, Math.Min(w * 0.6f, valueW + 8), 26), StringAlignment.Far);
            Text(g, r.Title, tf, p.Text, new RectangleF(x + 20, y + 2 + dy, w - 20 - valueW - 8, 24), StringAlignment.Near);
            Text(g, r.Sub ?? "", bf, p.SubText, new RectangleF(x + 20, y + (compact ? 23 : 27), w - 20, compact ? 19 : 21), StringAlignment.Near);
            Bar(g, new RectangleF(x + 20, y + (compact ? 43 : 50), w - 20, 5), r.Frac, r.A, r.B, p);
        }

        // Per-core CPU: 1 thin column per logical core, with the busiest named above; strip: 1 low row of columns alone.
        static void DrawCores(Graphics g, double[] cores, float x, float y, float w, Palette p, bool strip)
        {
            Font bf = F(BodyPx, FontStyle.Regular);
            double max = 0; foreach (double c in cores) max = Math.Max(max, c);
            if (!strip) Text(g, cores.Length + " logical cores · busiest " + Fmt.Pct(max), bf, p.SubText, new RectangleF(x, y + 2, w, 21), StringAlignment.Near);
            float gap = cores.Length > 48 ? 1 : 2, bh = strip ? 14 : 28, by = strip ? y + 2 : y + 26;
            float bw = Math.Max(1, (w - gap * (cores.Length - 1)) / cores.Length);
            using (SolidBrush tb = new SolidBrush(p.Track))
                for (int i = 0; i < cores.Length; i++)
                {
                    RectangleF cr = new RectangleF(x + i * (bw + gap), by, bw, bh);
                    g.FillRectangle(tb, cr);
                    float fh = (float)(bh * Math.Max(0.04, cores[i] / 100));
                    RectangleF fr = new RectangleF(cr.X, cr.Bottom - fh, bw, fh);
                    int lvl = Fmt.Level(cores[i], 75, 90);
                    Color top = lvl == 2 ? HotRed : lvl == 1 ? Palette.Hex("#F59E0B") : CpuB;
                    using (LinearGradientBrush lb = new LinearGradientBrush(new RectangleF(cr.X, by - 1, bw, bh + 2), top, CpuA, 90f)) g.FillRectangle(lb, fr);
                }
        }

        // A drive or adapter: label and value on 1 line; roomy drives add a used-space bar under it.
        static void DrawDetail(Graphics g, Detail d, float x, float y, float w, Palette p, bool compact)
        {
            Font bf = F(compact ? CompactPx : BodyPx, FontStyle.Regular);
            float th = compact ? DetailCH - 1 : 21;
            float vw = Math.Min(w * 0.66f, g.MeasureString(d.Value, bf).Width + 6);
            Text(g, d.Value, bf, p.SubText, new RectangleF(x + w - vw, y + 1, vw, th), StringAlignment.Far);
            Text(g, d.Label, bf, p.Text, new RectangleF(x, y + 1, w - vw - 8, th), StringAlignment.Near);
            if (!compact && !double.IsNaN(d.Frac)) Bar(g, new RectangleF(x, y + 23, w, 4), d.Frac, d.A, d.B, p);
        }

        // A section's meter, then (when shown) its per-core bars and its drives or adapters; returns the height used.
        static float DrawLeft(Graphics g, Row r, CardLayout l, float x, float y, float w, Palette p)
        {
            DrawMeter(g, r, x, y, w, p, l.Compact);
            float h = MeterHeight(l);
            if (l.Cores && r.Cores != null && r.Cores.Length > 0) { DrawCores(g, r.Cores, x + 20, y + h, w - 20, p, l.CoreStrip); h += l.CoreStrip ? CoreStripH : CoresH; }
            if (l.Details)
                foreach (Detail d in r.Details) { DrawDetail(g, d, x + 20, y + h, w - 20, p, l.Compact); h += l.Compact ? DetailCH : double.IsNaN(d.Frac) ? AdapterH : DriveH; }
            return h;
        }

        // A list's lines: an accent dot, the name, the value on the right and a faint bar for its share of the biggest.
        static void DrawLines(Graphics g, Row r, int n, float x, float y, float w, Palette p, bool compact)
        {
            float px = compact ? CompactPx : BodyPx, lh = compact ? LineCH : LineH;
            Font bf = F(px, FontStyle.Regular), vb = F(px, FontStyle.Bold);
            double max = 0; for (int i = 0; i < n; i++) max = Math.Max(max, r.TopVal[i]);
            Color accent = Lerp(r.A, r.B, 0.5);
            for (int i = 0; i < n; i++)
            {
                string[] t = r.Top[i];
                float ly = y + i * lh;
                float frac = max > 0 ? (float)(r.TopVal[i] / max) : 0;
                // A rounded bar behind the whole line, its share of the list's biggest number: a soft tint the text sits on,
                // so it never runs through descenders or the value.
                if (frac > 0)
                    using (GraphicsPath fp = Round(new RectangleF(x + 10, ly + 1, Math.Max(8f, (w - 10) * frac), lh - 3), 4f))
                    using (SolidBrush sb = new SolidBrush(Alpha(accent, p.Dark ? 40 : 46))) g.FillPath(sb, fp);
                using (SolidBrush db = new SolidBrush(accent)) g.FillEllipse(db, x + 1, ly + (compact ? 6 : 7), compact ? 6 : 7, compact ? 6 : 7);
                float tvW = g.MeasureString(t[1], vb).Width;
                Text(g, t[1], vb, p.Text, new RectangleF(x + w - tvW - 4, ly, tvW + 4, lh - 2), StringAlignment.Far);
                Text(g, t[0], bf, p.SubText, new RectangleF(x + 14, ly, w - 14 - tvW - 10, lh - 2), StringAlignment.Near);
            }
        }

        // note: a line above the footer, e.g. "Alerts snoozed until tomorrow 08:00"; null = none.
        // trend: the "Last 24 hours" chart above the note (or under the left column's meters); null or under 2 points = none.
        // workW, workH: a work area in DIP that is the whole monitor (tests and renders).
        public static Bitmap Card(HwSnapshot s, bool fahrenheit, Palette p, float scale, bool pinned, string note, TrendView trend, float workW, float workH)
        {
            return Card(s, fahrenheit, p, scale, pinned, note, trend, workW, workH, workW, workH);
        }

        // monitorW, monitorH: the pill's monitor, workW, workH: its work area, in DIP.
        public static Bitmap Card(HwSnapshot s, bool fahrenheit, Palette p, float scale, bool pinned, string note, TrendView trend,
                                  float monitorW, float monitorH, float workW, float workH)
        {
            List<Row> rows = CardRows(s, fahrenheit, p);
            F(TitlePx, FontStyle.Bold); F(SectionPx, FontStyle.Bold); F(ValuePx, FontStyle.Bold); F(BodyPx, FontStyle.Regular); F(BodyPx, FontStyle.Bold);   // every tier on the first frame
            F(CompactPx, FontStyle.Regular); F(CompactPx, FontStyle.Bold);
            // Laid out on the work area divided by CardZoom and drawn CardZoom larger: the body lands on the whole work area,
            // while the shadow margin (CardMargin / CardZoom zoomed DIP) stays CardMargin DIP, as the caller places it.
            const float Z = CardZoom;
            CardLayout l = Layout(rows, HasTrend(trend), !string.IsNullOrEmpty(note), monitorW / Z, monitorH / Z, workW / Z, workH / Z);
            const float M = CardMargin / Z;
            float W = l.W + M * 2, H = l.H + M * 2;
            Bitmap bmp = new Bitmap((int)Math.Ceiling(W * scale * Z - 0.01f), (int)Math.Ceiling(H * scale * Z - 0.01f), PixelFormat.Format32bppArgb);
            using (Graphics g = Prep(bmp, scale * Z))
            {
                RectangleF card = new RectangleF(M, M, l.W, l.H);
                // shadow: stacked translucent rounded rects, blended only around the card (its middle is painted over anyway)
                g.SetClip(RectangleF.Inflate(card, -18, -18), CombineMode.Exclude);
                for (int i = 10; i >= 1; i--)
                {
                    RectangleF sr = new RectangleF(card.X - i + 0.5f, card.Y - i + 3, card.Width + i * 2 - 1, card.Height + i * 2 - 3);
                    using (GraphicsPath sp = Round(sr, 16 + i))
                    using (SolidBrush sb = new SolidBrush(Alpha(p.Shadow, (p.Dark ? 14 : 22) - (int)(i * (p.Dark ? 0.9 : 1.6)))))
                        g.FillPath(sb, sp);
                }
                g.ResetClip();
                using (GraphicsPath cp = Round(card, 16))
                {
                    using (LinearGradientBrush bg = new LinearGradientBrush(card, p.CardBg1, p.CardBg2, 90f)) g.FillPath(bg, cp);
                    using (Pen edge = new Pen(p.Edge, 2.2f)) g.DrawPath(edge, cp);
                    using (LinearGradientBrush bb = Rainbow(card, p.Dark ? 160 : 200))
                    using (Pen pen = new Pen(bb, 1.4f)) g.DrawPath(pen, cp);
                }

                float x = card.X + Pad, w = card.Width - Pad * 2, y = card.Y + 14;
                Font hf = F(TitlePx, FontStyle.Bold), bf = F(BodyPx, FontStyle.Regular);   // kept by F, never disposed here
                // header: logo dot + title + pin state
                using (LinearGradientBrush db = new LinearGradientBrush(new RectangleF(x, y + 7, 15, 15), Palette.Hex("#22D3EE"), Palette.Hex("#34D399"), 45f))
                    g.FillEllipse(db, x, y + 7, 15, 15);
                Text(g, "Hardware", hf, p.Text, new RectangleF(x + 24, y, 240, 28), StringAlignment.Near);
                Text(g, HeaderState(s), bf, p.SubText, new RectangleF(x + w - 320, y + 2, 320, 26), StringAlignment.Far);
                y = card.Y + HeadH;

                float gap = Gap(l), line = Line(l), head = ListHead(l);
                // The note and the footer sit at the card's bottom edge; a card whose content does not fit even at the last
                // fit step clips its body above them.
                float footY = card.Bottom - FootH, noteY = footY - (string.IsNullOrEmpty(note) ? 0 : NoteH);
                if (l.ContentH > l.H) g.SetClip(new RectangleF(card.X, y, card.Width, Math.Max(0, noteY - y)));
                using (Pen sep = new Pen(p.Sep, 1f))
                {
                    if (l.Columns == 2)
                    {
                        float cw = ColumnW(l), rx = x + cw + ColGap, ly = y, ry = y;
                        foreach (Row r in rows) ly += DrawLeft(g, r, l, x, ly, cw, p) + gap;
                        if (l.ChartLeft && l.Plot > 0)
                        {
                            DrawTrend(g, x, ly, cw, trend, fahrenheit, p, l.Plot);
                            ly += ChartH(l, cw);
                        }
                        Font lt = F(SectionPx, FontStyle.Bold);
                        List<Row> lists = ListRows(rows, l);
                        int[] col; float[] off;
                        float lw = ListColW(l);
                        ry = y + PlaceLists(lists, l, out col, out off);
                        for (int i = 0; i < lists.Count; i++)
                        {
                            Row r = lists[i];
                            int n = Lines(r, l);
                            if (n == 0) continue;
                            float sx = rx + col[i] * (lw + ColGap), sy = y + off[i];
                            Text(g, r.ListTitle, lt, LabelTint(Lerp(r.A, r.B, 0.4), p), new RectangleF(sx, sy + (l.Compact ? -1 : 1), lw, 23), StringAlignment.Near);
                            DrawLines(g, r, n, sx, sy + head, lw, p, l.Compact);
                        }
                        if (l.ChartRight && l.Plot > 0)
                        {
                            DrawTrend(g, rx, ry, cw, trend, fahrenheit, p, l.Plot);
                            ry += ChartH(l, cw);
                        }
                        g.DrawLine(sep, x + cw + ColGap / 2, y + 4, x + cw + ColGap / 2, Math.Max(ly, ry) - gap);
                        y = Math.Max(ly, ry);
                    }
                    else
                    {
                        bool lists = false;
                        foreach (Row r in rows) if (Lines(r, l) > 0) lists = true;
                        float mw = lists ? (float)Math.Floor(w * 0.47f) : w, lx = x + mw + 24, lw = w - mw - 24;
                        for (int i = 0; i < rows.Count; i++)
                        {
                            Row r = rows[i];
                            float lh = DrawLeft(g, r, l, x, y, mw, p);
                            int n = Lines(r, l);
                            if (n > 0) DrawLines(g, r, n, lx, y + 2, lw, p, l.Compact);
                            y += Math.Max(lh, n * line + 4) + gap;
                            if (i < rows.Count - 1) g.DrawLine(sep, x + 20, y - gap / 2, x + w, y - gap / 2);
                        }
                    }
                }
                if (!l.ChartLeft && !l.ChartRight && l.Plot > 0)
                {
                    DrawTrend(g, x, y, w, trend, fahrenheit, p, l.Plot);
                    y += ChartH(l, w);
                }
                g.ResetClip();
                if (!string.IsNullOrEmpty(note))
                    Text(g, note, bf, p.Warn, new RectangleF(x, noteY + 2, w, NoteH - 2), StringAlignment.Near);
                Text(g, ZOrder.CloseHint + " · right-click for options",
                     bf, p.SubText, new RectangleF(x, footY + 4, w, FootH - 10), StringAlignment.Near);
            }
            return bmp;
        }
    }
}
