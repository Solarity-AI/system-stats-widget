// SPDX-FileCopyrightText: 2026 Solarity AI LLC <https://solarityai.com>
// SPDX-License-Identifier: LicenseRef-Solarity-AI-Use
// HW Widget for Windows - the taskbar window, click card, menu and the program entry point.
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
    // ------------------------------------------------------------------ a pill on another taskbar
    // "Show on every taskbar": one more pill on each other monitor's taskbar. It shows the same values, opens the
    // same card and menu, and has no saved position of its own (only the main pill can be dragged).
    internal sealed class BarPill : LayeredForm
    {
        public IntPtr Bar;
        public new float Scale = 1f;
        public Native.RECT BarRect, Mon, Work;
        public Point Pos;
        public bool Hidden = true, Hover;
        public string DrawnKey;
    }

    // ------------------------------------------------------------------ the widget
    internal sealed class WidgetForm : LayeredForm
    {
        readonly Settings cfg = Settings.Load();
        readonly LayeredForm card = new LayeredForm();
        readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer();
        // While the card is pinned: a 50 ms check for a click outside the pills and the card, which closes it.
        readonly System.Windows.Forms.Timer outside = new System.Windows.Forms.Timer();
        bool outsideWasDown;
        DateTime menuClosed = DateTime.MinValue;
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        Thread worker;
        volatile bool stopping;
        volatile bool cardOpen;   // the sampler reads the busiest processes only while the card is open
        volatile HwSnapshot last = new HwSnapshot();
        bool dark = true, hover, pinned, hiddenForShell = true, mouseDown, dragging, inStrip, managed;
        float scale = 1f;
        string drawnKey;   // Painter.PillKey of the pill on screen
        int ticks, dragStartX, dragOrigX, trayLeft;
        Native.RECT tb, mon, work;
        Point pos;
        ContextMenuStrip menu;
        uint myPid = (uint)Process.GetCurrentProcess().Id;
        Native.WinEventProc onForeground;   // kept in a field so the GC never frees the callback
        IntPtr fgHook;
        readonly AlertTracker alerts = new AlertTracker();
        bool toastBusy;   // a notification is being handed to Windows on another thread
        readonly List<BarPill> extras = new List<BarPill>();   // pills on the other taskbars
        BarPill cardFor;   // the other-taskbar pill the card belongs to; null = the main pill
        readonly ConfigWatch watch = new ConfigWatch(Settings.FilePath);   // settings.ini edited by hand is read again
        readonly TrendHistory trend = new TrendHistory(TrendHistory.DefaultPath);   // the card's "Last 24 hours" chart
        ProcViewForm procView;   // "Show all programs"
        volatile bool viewOpen;  // the sampler reads every program only while that window is open
        readonly BeatTracker beats = new BeatTracker();   // gates the watchdog heartbeat on live readings
        bool lastWasStale;   // forces 1 redraw when readings turn stale while the sampler thread is stuck
        PowerModeChangedEventHandler onPower;

        public WidgetForm()
        {
            dark = ReadDark();
            card.Text = "HW Widget details";
            card.MouseUp += CardMouseUp;
            MouseDown += PillMouseDown; MouseMove += PillMouseMove; MouseUp += PillMouseUp;
            tick.Interval = 250; tick.Tick += OnTick;
            outside.Interval = 50; outside.Tick += OutsideTick;
            cfg.Saved = watch.Saved;
            if (cfg.LoadFailed) watch.ReadAgain();   // settings.ini was busy at start: read it next round, never save defaults over it
            trend.Load(Alerts.UnixSec(DateTime.UtcNow));
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            card.CreateControl();
            IntPtr force = card.Handle;
            worker = new Thread(SampleLoop); worker.IsBackground = true; worker.Name = "HW sampler"; worker.Start();
            // Clicking the taskbar activates it, and Windows then raises it above every topmost window, the pill
            // included. React to the activation at once instead of waiting for the next poll.
            onForeground = delegate { try { if (!stopping) BeginInvoke(new Action(KeepAboveTaskbar)); } catch { } };
            try { fgHook = Native.SetWinEventHook(Native.EVENT_SYSTEM_FOREGROUND, Native.EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, onForeground, 0, 0, Native.WINEVENT_OUTOFCONTEXT); } catch { }
            onPower = delegate(object s, PowerModeChangedEventArgs ev)
            {
                if (ev.Mode == PowerModes.Resume) { beats.OnResume(); try { if (!stopping) wake.Set(); } catch { } }
            };
            try { SystemEvents.PowerModeChanged += onPower; } catch { }
            tick.Start();
        }

        protected override void SetVisibleCore(bool value)
        {
            // The pill shows itself once it knows where the taskbar is.
            if (!IsHandleCreated) CreateHandle();
            base.SetVisibleCore(false);
        }

        void SampleLoop()
        {
            using (HwSampler smp = new HwSampler())
            {
                wake.WaitOne(1000);
                while (!stopping)
                {
                    smp.WantProcesses = cardOpen || viewOpen;
                    smp.WantAllProcesses = viewOpen;
                    bool got = false;
                    try { last = smp.Sample(); got = true; } catch { }
                    if (got) try { if (IsHandleCreated && !stopping) BeginInvoke(new Action(OnSample)); } catch { }
                    // Right after the card opens, the per-process rates need a 2nd reading: take it in 1 s.
                    wake.WaitOne(smp.QuickResample ? 1000 : cfg.IntervalSec * 1000);
                }
            }
        }

        static bool ReadDark()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    object v = k == null ? null : k.GetValue("SystemUsesLightTheme");
                    return !(v is int && (int)v == 1);
                }
            }
            catch { return true; }
        }

        HwSnapshot ShownSnapshot() { return Painter.LiveSnapshot(last, DateTime.UtcNow, cfg.IntervalSec); }

        Cell[] CurrentCells() { return Painter.Cells(last, cfg.Fahrenheit, cfg.FourthMetric, cfg.Download, Palette.For(dark), DateTime.UtcNow, cfg.IntervalSec); }

        void OnSample()
        {
            ReloadIfChanged();
            HwSnapshot s = last;
            beats.RecordSample(s.TakenUtc);
            lastWasStale = false;
            trend.Add(Alerts.UnixSec(DateTime.UtcNow), s.CpuPercent, TrendTemp(s), s.RamPercent, s.GpuPercent);
            if (ViewShown) procView.SetData(s.AllProcs);
            Redraw();
            CheckAlerts();
        }

        // The chart's temperature: the CPU's, else the GPU's (as the alerts do).
        static double TrendTemp(HwSnapshot s) { return double.IsNaN(s.CpuTempC) ? s.GpuTempC : s.CpuTempC; }

        bool ViewShown { get { return procView != null && !procView.IsDisposed && procView.Visible; } }

        // settings.ini changed on disk (edited by hand, or copied in): use it at once. A file that can't be read
        // keeps the settings in use and is read again next round. Never in the middle of a drag.
        void ReloadIfChanged()
        {
            if (mouseDown || dragging) return;
            Settings next = watch.Check();
            if (next == null) return;
            int interval = cfg.IntervalSec;
            cfg.CopyFrom(next);
            if (cfg.IntervalSec != interval) wake.Set();
            if (ViewShown) procView.ApplySettings();
            Housekeep();
        }

        // Shows the due alerts on another thread (Windows can take a moment); each result comes back to this thread.
        void CheckAlerts()
        {
            if (stopping || toastBusy) return;
            HwSnapshot s = last;
            double t = s.CpuTempC; string label = "CPU temperature";
            if (double.IsNaN(t) && !double.IsNaN(s.GpuTempC)) { t = s.GpuTempC; label = "GPU temperature"; }
            long now = Alerts.UnixSec(DateTime.UtcNow) * 1000;
            List<Alert> due = alerts.Due(s.CpuPercent, s.RamPercent, t, label, cfg, now);
            if (due.Count == 0) return;
            toastBusy = true;
            Thread th = new Thread(delegate()
            {
                foreach (Alert a in due)
                {
                    bool ok = Toast.Show(a.Title, a.Text);
                    Alert done = a;
                    try { BeginInvoke((MethodInvoker)delegate { if (ok) alerts.Shown(done, now); else alerts.Failed(done, now); }); } catch { }
                }
                try { BeginInvoke((MethodInvoker)delegate { toastBusy = false; }); } catch { }
            });
            th.IsBackground = true; th.Start();
        }

        string SnoozeNote()
        {
            if (!cfg.Alerts || !Alerts.Snoozed(cfg, Alerts.UnixSec(DateTime.UtcNow))) return null;
            return "Alerts snoozed until " + Alerts.FormatSnoozeEnd(cfg.SnoozeUntil, DateTime.Now);
        }

        void Redraw()
        {
            if (stopping) return;
            Cell[] cells = CurrentCells();
            string spoken = Painter.AccessibleText(cells);
            if (spoken != AccessibleName) { AccessibleName = spoken; Text = "HW Widget: " + spoken; }
            if (!hiddenForShell)
            {
                // A pill that would look the same in the same place is not drawn again.
                string key = Painter.PillKey(cells, Palette.For(dark), scale, hover || dragging, cfg.Compact);
                if (managed && !dragging) { SyncPlaced(); pos = Kept(Painter.PillSize(cells.Length, scale, cfg.Compact)); }   // the strip's host may have moved the pill
                if (key != drawnKey || Placed.X != pos.X || Placed.Y != pos.Y)
                {
                    using (Bitmap b = Painter.Pill(cells, Palette.For(dark), scale, hover || dragging, cfg.Compact)) Present(b, pos.X, pos.Y);
                    drawnKey = key;
                }
                if (!Native.IsWindowVisible(Handle)) ShowQuiet();
            }
            foreach (BarPill p in extras) DrawExtra(p, cells);
            if (card.Shown2) ShowCard();
        }

        void DrawExtra(BarPill p, Cell[] cells)
        {
            if (stopping || p.Hidden) return;
            string key = Painter.PillKey(cells, Palette.For(dark), p.Scale, p.Hover, cfg.Compact);
            if (key != p.DrawnKey || p.Placed.X != p.Pos.X || p.Placed.Y != p.Pos.Y)
            {
                using (Bitmap b = Painter.Pill(cells, Palette.For(dark), p.Scale, p.Hover, cfg.Compact)) p.Present(b, p.Pos.X, p.Pos.Y);
                p.DrawnKey = key;
            }
            if (!Native.IsWindowVisible(p.Handle)) p.ShowQuiet();
        }

        // The other taskbars ("Shell_SecondaryTrayWnd", 1 per extra monitor) that are on screen now.
        static List<IntPtr> SecondaryBars()
        {
            List<IntPtr> bars = new List<IntPtr>();
            IntPtr h = IntPtr.Zero;
            for (int i = 0; i < 16; i++)
            {
                h = Native.FindWindowExW(IntPtr.Zero, h, "Shell_SecondaryTrayWnd", null);
                if (h == IntPtr.Zero) break;
                if (Native.IsWindowVisible(h)) bars.Add(h);
            }
            return bars;
        }

        // One pill per other taskbar while "Show on every taskbar" is on; a pill whose taskbar went away goes with it.
        void SyncExtras()
        {
            List<IntPtr> have = new List<IntPtr>();
            foreach (BarPill p in extras) have.Add(p.Bar);
            List<IntPtr> add, remove;
            ZOrder.SyncBars(have, cfg.AllTaskbars ? SecondaryBars() : new List<IntPtr>(), out add, out remove);
            foreach (IntPtr b in remove)
            {
                BarPill p = extras.Find(delegate(BarPill x) { return x.Bar == b; });
                if (cardFor == p) { card.HideQuiet(); pinned = false; cardFor = null; }
                p.HideQuiet(); extras.Remove(p); p.Dispose();
            }
            foreach (IntPtr b in add)
            {
                BarPill p = new BarPill();
                p.Bar = b; p.Text = "HW Widget (other taskbar)";
                p.MouseUp += ExtraMouseUp;
                p.CreateControl();
                IntPtr force = p.Handle;
                extras.Add(p);
            }
        }

        void PlaceExtra(BarPill p)
        {
            Native.RECT br;
            bool hide = !Native.GetWindowRect(p.Bar, out br) || br.Width <= 0 || br.Height <= 0;
            if (!hide)
            {
                Native.MONITORINFO mi = Native.Monitor(p.Bar); p.Mon = mi.rcMonitor; p.Work = mi.rcWork; p.BarRect = br;
                uint dpi = 0; try { dpi = Native.GetDpiForWindow(p.Bar); } catch { }
                p.Scale = dpi > 0 ? dpi / 96f : 1f;
                hide = AutoHidden(br, p.Mon) || ForegroundIsFullscreen(p.Bar, p.Mon);
            }
            if (hide)
            {
                if (!p.Hidden) { p.Hidden = true; p.HideQuiet(); p.DrawnKey = null; if (cardFor == p) { card.HideQuiet(); pinned = false; cardFor = null; } }
                return;
            }
            p.Hidden = false;
            Cell[] cells = CurrentCells();
            p.Pos = ZOrder.OtherBarPoint(br, p.Work, Painter.PillSize(cells.Length, p.Scale, cfg.Compact), p.Scale, Obstacles(p.Bar, br, p.Scale));
            DrawExtra(p, cells);
        }

        // ------------------------------------------------ placement
        void OnTick(object sender, EventArgs e)
        {
            ticks++;
            SyncPlaced();
            if (beats.ShouldBeat(DateTime.UtcNow, cfg.IntervalSec)) Watchdog.Beat();   // written while readings arrive (plus start/wake grace)
            if (ticks % 4 == 0) Housekeep(); else KeepAboveTaskbar();
            HoverLogic();
            bool open = card.Shown2;
            if (open != cardOpen) { cardOpen = open; if (open) wake.Set(); }
            bool vo = ViewShown;
            if (vo != viewOpen) { viewOpen = vo; if (vo) wake.Set(); }
        }

        void Housekeep()
        {
            bool stale = Painter.IsStale(last, DateTime.UtcNow, cfg.IntervalSec);
            if (stale != lastWasStale) { lastWasStale = stale; Redraw(); }
            if (ticks % 8 == 0) { bool d = ReadDark(); if (d != dark) { dark = d; Redraw(); } }
            IntPtr tray = Native.FindWindowW("Shell_TrayWnd", null);
            // The shared widget strip at the top of the primary monitor is the bar when it exists; the taskbar,
            // which Quick Settings lifts above every always-on-top window, is only the fallback.
            IntPtr strip = SolarityWidgets.Strip.Ensure();
            Native.RECT sr = new Native.RECT();
            inStrip = strip != IntPtr.Zero && Native.GetWindowRect(strip, out sr) && sr.Width > 0 && sr.Height > 0;
            if (inStrip) tb = sr;
            // A version 2 strip host places every pill: then this widget only draws, and never moves its pill itself.
            managed = inStrip && SolarityWidgets.Strip.Managed(strip);
            if (managed) { SolarityWidgets.Strip.Join(Handle, "hw"); trayLeft = tb.Right; }   // trayLeft: the drag's right limit
            else SolarityWidgets.Strip.Leave(Handle);
            bool hide = !inStrip && (tray == IntPtr.Zero || !Native.GetWindowRect(tray, out tb));
            if (!hide)
            {
                Native.MONITORINFO mi = Native.Monitor(inStrip ? strip : tray); mon = mi.rcMonitor; work = mi.rcWork;
                float s;
                // The strip's own height gives its monitor's scale; its window may belong to another widget's process.
                if (inStrip) s = tb.Height / (float)SolarityWidgets.Strip.HeightDip;
                else { uint dpi = 0; try { dpi = Native.GetDpiForWindow(tray); } catch { } s = dpi > 0 ? dpi / 96f : 1f; }
                if (Math.Abs(s - scale) > 0.01f) { scale = s; }
                hide = (!inStrip && AutoHidden(tb, mon)) || ForegroundIsFullscreen(tray, mon);
                if (!hide && !mouseDown)
                {
                    Size sz = Painter.PillSize(CurrentCells().Length, scale, cfg.Compact);
                    pos = ZOrder.PillSpot(managed, delegate { return Kept(sz); }, delegate { return Target(tray, sz); });
                }
            }
            if (hide != hiddenForShell)
            {
                hiddenForShell = hide;
                if (hide) { HideQuiet(); drawnKey = null; if (cardFor == null) { card.HideQuiet(); pinned = false; } }
            }
            SyncExtras();
            foreach (BarPill p in extras) PlaceExtra(p);
            if (!hide)
            {
                Size sz = Painter.PillSize(CurrentCells().Length, scale, cfg.Compact);
                if (!Native.IsWindowVisible(Handle) || Placed.X != pos.X || Placed.Y != pos.Y || Placed.Width != sz.Width || Placed.Height != sz.Height) Redraw();
                else Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            }
        }

        // Puts the pill back above the taskbar when the taskbar has been raised over it (a taskbar click does that).
        // Only the taskbar counts: menus, flyouts and tooltips that open over the pill must stay on top.
        void KeepAboveTaskbar()
        {
            if (stopping) return;
            if (!hiddenForShell && Shown2) KeepAbove(Handle);
            foreach (BarPill p in extras) if (!p.Hidden && p.Shown2) KeepAbove(p.Handle);
        }

        static void KeepAbove(IntPtr pill)
        {
            Native.RECT me;
            if (!Native.GetWindowRect(pill, out me)) return;
            if (ZOrder.ShellCovers(ZOrder.Above(pill), me))
                Native.SetWindowPos(pill, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }

        // Auto-hide is 1 setting for every taskbar; a bar counts as hidden while it has slid off its monitor.
        static bool AutoHidden(Native.RECT bar, Native.RECT m)
        {
            Native.APPBARDATA ab = new Native.APPBARDATA(); ab.cbSize = Marshal.SizeOf(typeof(Native.APPBARDATA));
            long state = Native.SHAppBarMessage(4, ref ab).ToInt64();
            if ((state & 1) == 0) return false;
            return bar.Top < m.Top - 1 || bar.Bottom > m.Bottom + 1 || bar.Left < m.Left - 1 || bar.Right > m.Right + 1;
        }

        // A full-screen app in front on the monitor m (the main pill's or another taskbar's).
        bool ForegroundIsFullscreen(IntPtr tray, Native.RECT mon)
        {
            IntPtr fg = Native.GetForegroundWindow();
            if (fg == IntPtr.Zero || fg == tray || fg == Handle || fg == card.Handle) return false;
            if (procView != null && !procView.IsDisposed && fg == procView.Handle) return false;
            // Start, Search, Task View, Quick Settings and the like cover the monitor for a moment but are not apps.
            if (ZOrder.IsShellClass(Native.ClassOf(fg))) return false;
            Native.RECT r;
            if (!Native.GetWindowRect(fg, out r)) return false;
            Native.MONITORINFO fm = Native.Monitor(fg);
            if (fm.rcMonitor.Left != mon.Left || fm.rcMonitor.Top != mon.Top) return false;
            if (!ZOrder.IsFullscreen(r, mon, Native.IsZoomed(fg))) return false;
            uint pid; Native.GetWindowThreadProcessId(fg, out pid);   // only now: a process lookup costs more
            return !ZOrder.IsShellProcess(ProcessName(pid));
        }

        static string ProcessName(uint pid)
        {
            try { using (Process p = Process.GetProcessById((int)pid)) return p.ProcessName; } catch { return ""; }
        }

        // Managed: where the pill draws a bitmap of size sz, its right edge where the strip's host put it.
        Point Kept(Size sz)
        {
            int x, y;
            SolarityWidgets.Strip.Keep(Handle, sz.Width, sz.Height, out x, out y);
            return new Point(x, y);
        }

        // Managed: the host moves the pill, so hover, the card and the next draw read its live rect.
        void SyncPlaced()
        {
            if (!managed || dragging || !IsHandleCreated) return;
            Native.RECT r;
            if (Native.GetWindowRect(Handle, out r) && r.Width > 0 && r.Height > 0) Placed = new Rectangle(r.Left, r.Top, r.Width, r.Height);
        }

        Point Target(IntPtr tray, Size sz)
        {
            int w = sz.Width, h = sz.Height, gap = (int)Math.Round(6 * scale);
            if (tb.Height > tb.Width)   // vertical taskbar: float in the work area's bottom-right corner
                return new Point(work.Right - w - gap * 2, work.Bottom - h - gap * 2);

            if (inStrip) trayLeft = tb.Right;   // the strip has no notification area
            else
            {
                IntPtr notify = Native.FindWindowExW(tray, IntPtr.Zero, "TrayNotifyWnd", null);
                Native.RECT nr;
                trayLeft = notify != IntPtr.Zero && Native.GetWindowRect(notify, out nr) && nr.Left > tb.Left ? nr.Left : tb.Right - (int)(300 * scale);
            }
            // Step left past other pills (the Claude/Codex usage widgets and the like).
            return ZOrder.PillPoint(tb, trayLeft, sz, scale, cfg.OffsetFromRight, Obstacles(tray, tb, scale));
        }

        // Other widgets' small topmost windows on the bar (tb here), so the pill steps left past them.
        List<Native.RECT> Obstacles(IntPtr tray, Native.RECT tb, float scale)
        {
            List<Native.RECT> list = new List<Native.RECT>();
            uint explorerPid; Native.GetWindowThreadProcessId(tray, out explorerPid);
            Native.EnumWindowsProc cb = delegate(IntPtr h, IntPtr l)
            {
                if (!Native.IsWindowVisible(h)) return true;
                uint pid; Native.GetWindowThreadProcessId(h, out pid);
                if (pid == myPid || pid == explorerPid) return true;
                if ((Native.GetWindowLongW(h, Native.GWL_EXSTYLE) & Native.WS_EX_TOPMOST) == 0) return true;
                int cloaked; if (Native.DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
                Native.RECT r;
                if (!Native.GetWindowRect(h, out r) || r.Width <= 0 || r.Height <= 0) return true;
                if (r.Width > 700 * scale || r.Height > tb.Height + 2) return true;
                if (r.Top < tb.Top - 2 || r.Bottom > tb.Bottom + 2 || r.Right <= tb.Left || r.Left >= tb.Right) return true;
                list.Add(r);
                return true;
            };
            Native.EnumWindows(cb, IntPtr.Zero);
            GC.KeepAlive(cb);
            return list;
        }

        // ------------------------------------------------ hover card, pinning, dragging
        void HoverLogic()
        {
            if (mouseDown) return;
            Point c = Cursor.Position;
            bool inPill = !hiddenForShell && Shown2 && Placed.Contains(c);
            BarPill over = null;
            foreach (BarPill p in extras)
            {
                bool h = !p.Hidden && p.Shown2 && p.Placed.Contains(c);
                if (h) over = p;
                if (h != p.Hover) { p.Hover = h; DrawExtra(p, CurrentCells()); }
            }
            // Hover only lights the pill: the card opens and closes on a click (PillMouseUp), never on hover.
            if (inPill != hover) { hover = inPill; Redraw(); }
        }

        void ShowCard()
        {
            BarPill at = cardFor;
            if (at != null && (at.Hidden || !extras.Contains(at))) { cardFor = at = null; }
            if (at == null && hiddenForShell) return;
            Rectangle anchor = at == null ? Placed : at.Placed;
            Native.RECT tb = at == null ? this.tb : at.BarRect, mon = at == null ? this.mon : at.Mon, work = at == null ? this.work : at.Work;
            float scale = at == null ? this.scale : at.Scale;
            // A screen reader hears the card's rows, not only its name; the pill keeps its own text.
            TrendView tv = trend.View(Alerts.UnixSec(DateTime.UtcNow));
            HwSnapshot shown = ShownSnapshot();
            string spoken = Painter.CardAccessibleText(shown, cfg.Fahrenheit);
            if (Painter.HasTrend(tv)) spoken += ", last 24 hours: " + Painter.TrendPeak(tv, cfg.Fahrenheit).Replace(" · ", ", ").ToLowerInvariant();
            if (spoken != card.AccessibleName) { card.AccessibleName = spoken; card.Text = "HW Widget details: " + spoken; }
            // The card is sized from the monitor the pill is on, in DIP (all of its work area, wide and tall), so a monitor or
            // DPI change gives the new size at the next draw.
            float monW = (mon.Right - mon.Left) / scale, monH = (mon.Bottom - mon.Top) / scale;
            float workW = (work.Right - work.Left) / scale, workH = (work.Bottom - work.Top) / scale;
            using (Bitmap b = Painter.Card(shown, cfg.Fahrenheit, Palette.For(dark), scale, pinned, SnoozeNote(), tv, monW, monH, workW, workH))
            {
                int m = (int)Math.Round(Painter.CardMargin * scale), gap = 0;   // the body lands exactly on the work area
                int x = ZOrder.CardX(anchor.X + anchor.Width / 2, b.Width, m, gap, work);
                int y = tb.Height > tb.Width ? anchor.Y - b.Height + m - gap : ZOrder.CardY(tb, mon, b.Height, m, gap);
                y = ZOrder.ClampCardY(y, b.Height, m, work);
                card.Present(b, x, y);
            }
            if (!card.Shown2) card.ShowQuiet();
            if (pinned) { if (!outside.Enabled) { outsideWasDown = true; outside.Start(); } } else outside.Stop();
        }

        void OutsideTick(object sender, EventArgs e)
        {
            if (!pinned || !card.Shown2) { outside.Stop(); return; }
            // Bit 15: held now; bit 0: pressed since the last check (catches a click shorter than the 50 ms tick).
            short st = Native.GetAsyncKeyState(0x01);
            bool held = (st & 0x8000) != 0, down = held || (st & 1) != 0;
            if (down && !outsideWasDown)
            {
                List<Rectangle> inside = new List<Rectangle>();
                if (!hiddenForShell) inside.Add(Placed);
                foreach (BarPill p in extras) if (!p.Hidden) inside.Add(p.Placed);
                inside.Add(card.Placed);
                bool menuBusy = (menu != null && menu.Visible) || (DateTime.UtcNow - menuClosed).TotalMilliseconds < 400;
                if (ZOrder.ClickClosesCard(Cursor.Position, inside, menuBusy)) { card.HideQuiet(); pinned = false; cardFor = null; outside.Stop(); }
            }
            outsideWasDown = held;
        }

        void PillMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            SyncPlaced();   // managed: the host may have moved the pill since the last tick
            mouseDown = true; dragging = false;
            dragStartX = Cursor.Position.X; dragOrigX = Placed.X;
        }

        void PillMouseMove(object sender, MouseEventArgs e)
        {
            if (!mouseDown) return;
            int dx = Cursor.Position.X - dragStartX;
            if (!dragging && ZOrder.DragStarts(dx, scale, tb.Height > tb.Width))
            {
                dragging = true; card.HideQuiet(); pinned = false;
                if (managed) SolarityWidgets.Strip.Dragging(Handle, true);   // the host leaves it alone and keeps its slot
            }
            if (!dragging || tb.Height > tb.Width) return;
            int gap = (int)Math.Round(6 * scale);
            int x = Math.Max(tb.Left + gap, Math.Min(trayLeft - gap - Placed.Width, dragOrigX + dx));
            pos = new Point(x, Placed.Y);
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, x, Placed.Y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            Placed = new Rectangle(x, Placed.Y, Placed.Width, Placed.Height);
        }

        void PillMouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right) { ShowMenu(); return; }
            if (e.Button != MouseButtons.Left || !mouseDown) return;
            mouseDown = false;
            if (dragging)
            {
                dragging = false;
                // Managed: the drop point sets the pills' order (saved by the strip), not a position.
                if (managed) { SolarityWidgets.Strip.Dropped(Handle); Redraw(); return; }
                cfg.OffsetFromRight = (int)Math.Round((tb.Right - Placed.X) / scale);
                cfg.Save();
                Redraw();
                return;
            }
            // 1 click opens the card, the next click on the same pill closes it; a click on another pill moves it there.
            pinned = ZOrder.ClickOpensCard(card.Shown2, cardFor == null);
            cardFor = null;
            if (pinned) ShowCard(); else card.HideQuiet();
        }

        // A click on another taskbar's pill pins the card there; right-click opens the same menu. It never drags.
        void ExtraMouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right) { ShowMenu(); return; }
            if (e.Button != MouseButtons.Left) return;
            BarPill p = (BarPill)sender;
            pinned = ZOrder.ClickOpensCard(card.Shown2, cardFor == p);
            cardFor = p;
            if (pinned) ShowCard(); else card.HideQuiet();
        }

        void CardMouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right) { ShowMenu(); return; }
            // A left click on the card itself keeps it open; the pill or a click outside closes it.
        }

        // Like the CI widget's "Show all jobs": a normal window with search, a filter and sorting.
        void ShowAll()
        {
            if (procView == null || procView.IsDisposed) procView = new ProcViewForm(cfg, delegate { cfg.Save(); });
            procView.SetData(ShownSnapshot().AllProcs);
            procView.Show();
            if (procView.WindowState == FormWindowState.Minimized) procView.WindowState = FormWindowState.Normal;
            procView.Activate();
            card.HideQuiet(); pinned = false;
            viewOpen = true; wake.Set();
        }

        // ------------------------------------------------ menu
        ToolStripMenuItem Item(string text, bool check, EventHandler click)
        {
            ToolStripMenuItem it = new ToolStripMenuItem(text, null, click);
            it.Checked = check;
            if (dark) it.ForeColor = Color.White;
            return it;
        }

        // The menu's last 3 items: About (the repo), the maker's line (opens solarityai.com) and Exit. --render draws them too.
        internal static ToolStripItem[] AboutBlock(bool dark, EventHandler exit)
        {
            ToolStripItem[] items = {
                new ToolStripMenuItem("About (version " + AppInfo.Version + ")", null, delegate { try { Process.Start(AppInfo.HomeUrl); } catch { } }),
                new ToolStripMenuItem(AppInfo.BrandLine, null, delegate { try { Process.Start(AppInfo.SiteUrl); } catch { } }),
                new ToolStripMenuItem("Exit", null, exit)
            };
            items[1].ToolTipText = AppInfo.SiteUrl;
            if (dark) foreach (ToolStripItem it in items) it.ForeColor = Color.White;
            return items;
        }

        ToolStripMenuItem Sub(string text, params ToolStripItem[] items)
        {
            ToolStripMenuItem it = new ToolStripMenuItem(text);
            if (dark) { it.ForeColor = Color.White; it.DropDown.BackColor = Palette.Hex("#1E1E2E"); }
            it.DropDownItems.AddRange(items);
            return it;
        }

        void SetInterval(int s) { cfg.IntervalSec = s; cfg.Save(); wake.Set(); }
        void SetUnit(bool f) { cfg.Fahrenheit = f; cfg.Save(); Redraw(); }
        void SetFourth(Fourth f) { cfg.FourthMetric = f; cfg.Save(); Housekeep(); Redraw(); }
        void SetDownload(bool on) { cfg.Download = on; cfg.Save(); Housekeep(); Redraw(); }
        void SetCompact(bool on) { cfg.Compact = on; cfg.Save(); Housekeep(); Redraw(); }
        void SetAllTaskbars(bool on) { cfg.AllTaskbars = on; cfg.Save(); Housekeep(); }
        void SetAlerts(bool on) { cfg.Alerts = on; cfg.Save(); if (card.Shown2) ShowCard(); }
        void SetSnooze(string choice)
        {
            cfg.SnoozeUntil = Alerts.SnoozeUntil(choice, DateTime.Now);
            cfg.Save();
            if (card.Shown2) ShowCard();
        }

        // Like the Claude and Codex usage widgets' Snooze and Alerts menus, with this widget's own thresholds.
        ToolStripMenuItem SnoozeMenu()
        {
            bool snoozed = Alerts.Snoozed(cfg, Alerts.UnixSec(DateTime.UtcNow));
            List<ToolStripItem> items = new List<ToolStripItem>();
            items.Add(Item("For 1 hour", false, delegate { SetSnooze("1h"); }));
            items.Add(Item("Until tomorrow morning", false, delegate { SetSnooze("morning"); }));
            if (snoozed)
            {
                items.Add(new ToolStripSeparator());
                items.Add(Item("Resume alerts now", false, delegate { SetSnooze("off"); }));
            }
            ToolStripMenuItem m = Sub(snoozed ? "Snoozed until " + Alerts.FormatSnoozeEnd(cfg.SnoozeUntil, DateTime.Now) : "Snooze alerts", items.ToArray());
            m.Enabled = cfg.Alerts;
            return m;
        }

        ToolStripMenuItem AlertsMenu()
        {
            List<ToolStripItem> items = new List<ToolStripItem>();
            bool on = cfg.Alerts;
            items.Add(Item("Show alerts", on, delegate { SetAlerts(!on); }));
            items.Add(new ToolStripSeparator());
            foreach (int v in Alerts.UsageChoices)
            {
                int t = v;
                ToolStripMenuItem it = Item("At " + t + "% used (CPU, memory)", Array.IndexOf(cfg.AlertAt, t) >= 0, delegate { cfg.AlertAt = Alerts.Toggle(cfg.AlertAt, t); cfg.Save(); });
                it.Enabled = on; items.Add(it);
            }
            items.Add(new ToolStripSeparator());
            foreach (int v in Alerts.TempChoices)
            {
                int t = v;
                ToolStripMenuItem it = Item("At " + Fmt.TempLong(t, cfg.Fahrenheit) + " (temperature)", Array.IndexOf(cfg.AlertTempC, t) >= 0, delegate { cfg.AlertTempC = Alerts.Toggle(cfg.AlertTempC, t); cfg.Save(); });
                it.Enabled = on; items.Add(it);
            }
            items.Add(new ToolStripSeparator());
            items.Add(Item("Send a test alert", false, delegate { SendTestAlert(); }));
            return Sub(Alerts.MenuTitle(cfg), items.ToArray());
        }

        void SendTestAlert()
        {
            string text = Alerts.TestText(cfg);
            Thread th = new Thread(delegate()
            {
                if (Toast.Show("HW Widget alerts work", text)) return;
                try { BeginInvoke((MethodInvoker)delegate { MessageBox.Show("Windows did not accept the notification. Check that notifications are on for Windows PowerShell (Settings > System > Notifications).", "HW Widget", MessageBoxButtons.OK, MessageBoxIcon.Information); }); } catch { }
            });
            th.IsBackground = true; th.Start();
        }

        void ShowMenu()
        {
            if (menu != null) menu.Dispose();
            menu = new ContextMenuStrip();
            menu.Closed += delegate { menuClosed = DateTime.UtcNow; };
            menu.ShowImageMargin = true;
            if (dark) { menu.Renderer = new DarkMenuRenderer(); menu.BackColor = Palette.Hex("#1E1E2E"); menu.ForeColor = Color.White; }
            ToolStripMenuItem head = Item("HW Widget", false, null); head.Enabled = false;
            menu.Items.Add(head);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(Item("Refresh now", false, delegate { wake.Set(); }));
            menu.Items.Add(Item("Show all programs", false, delegate { ShowAll(); }));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(SnoozeMenu());
            menu.Items.Add(AlertsMenu());
            menu.Items.Add(Sub("Refresh every",
                Item("1 second", cfg.IntervalSec == 1, delegate { SetInterval(1); }),
                Item("2 seconds", cfg.IntervalSec == 2, delegate { SetInterval(2); }),
                Item("5 seconds", cfg.IntervalSec == 5, delegate { SetInterval(5); })));
            menu.Items.Add(Sub("Temperature unit",
                Item("Celsius (°C)", !cfg.Fahrenheit, delegate { SetUnit(false); }),
                Item("Fahrenheit (°F)", cfg.Fahrenheit, delegate { SetUnit(true); })));
            menu.Items.Add(Sub("Fourth metric",
                Item("Automatic (GPU, else disk)", cfg.FourthMetric == Fourth.Auto, delegate { SetFourth(Fourth.Auto); }),
                Item("GPU", cfg.FourthMetric == Fourth.Gpu, delegate { SetFourth(Fourth.Gpu); }),
                Item("Disk", cfg.FourthMetric == Fourth.Disk, delegate { SetFourth(Fourth.Disk); })));
            bool down = cfg.Download;
            menu.Items.Add(Item("Show download speed", down, delegate { SetDownload(!down); }));
            bool compact = cfg.Compact;
            menu.Items.Add(Item("Compact pill", compact, delegate { SetCompact(!compact); }));
            bool all = cfg.AllTaskbars;
            menu.Items.Add(Item("Show on every taskbar", all, delegate { SetAllTaskbars(!all); }));
            menu.Items.Add(new ToolStripSeparator());
            bool helper = HelperSetup.Installed;
            menu.Items.Add(Item(helper ? "Remove CPU temperature helper (admin)" : "Enable CPU temperature (admin)", false, delegate { ToggleHelper(!helper); }));
            bool auto = Settings.StartsWithWindows;
            menu.Items.Add(Item("Start with Windows", auto, delegate { Settings.StartsWithWindows = !auto; }));
            menu.Items.Add(Item("Reset position", false, delegate { cfg.OffsetFromRight = -1; cfg.Save(); Housekeep(); Redraw(); }));
            menu.Items.Add(Item("Open Task Manager", false, delegate { try { Process.Start("taskmgr.exe"); } catch { } }));
            menu.Items.Add(Item("Open data folder", false, delegate { try { Directory.CreateDirectory(Settings.Dir); Process.Start("explorer.exe", "\"" + Settings.Dir + "\""); } catch { } }));
            ToolStripMenuItem un = Item("Uninstall...", false, delegate { Uninstall(); });
            un.Enabled = Uninstaller.Find() != null;
            menu.Items.Add(un);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.AddRange(AboutBlock(dark, delegate { Quit(); }));
            if (dark) foreach (ToolStripItem it in menu.Items) if (it is ToolStripSeparator) it.ForeColor = Palette.Hex("#3A3A55");
            menu.Show(Cursor.Position);
        }

        // What happened after the admin prompt, every time: a silent success left users unsure it worked.
        internal static string HelperResultText(bool install, bool ok)
        {
            if (install && ok) return "The CPU temperature helper is installed. The pill shows the CPU temperature within a few seconds.";
            if (install) return "The CPU temperature helper was not installed: the admin prompt was declined or failed.\n\nTo try again, right-click the pill and choose Enable CPU temperature (admin), then click Yes in the Windows prompt.";
            if (ok) return "The CPU temperature helper is removed. The pill shows a temperature only while a sensor app such as LibreHardwareMonitor runs.";
            return "The CPU temperature helper was not removed: the admin prompt was declined or failed.\n\nTo try again, right-click the pill and choose Remove CPU temperature helper (admin), then click Yes in the Windows prompt.";
        }

        // 1 UAC prompt; runs off the UI thread so the pill keeps drawing while Windows asks.
        void ToggleHelper(bool install)
        {
            Thread t = new Thread(delegate()
            {
                bool ok = HelperSetup.RunElevated(install ? "--install-helper" : "--uninstall-helper");
                string msg = HelperResultText(install, ok);
                try { BeginInvoke((MethodInvoker)delegate { MessageBox.Show(msg, "HW Widget", MessageBoxButtons.OK, MessageBoxIcon.Information); }); } catch { }
                wake.Set();
            });
            t.IsBackground = true; t.Start();
        }

        // Asks first, then starts the repo's own uninstaller (it stops this widget and removes it); runs nothing else.
        void Uninstall()
        {
            string cmd = Uninstaller.Find();
            if (cmd == null) return;
            if (MessageBox.Show("Remove HW Widget from this PC?\n\nThis stops it, removes it from Windows startup and deletes its settings.", "HW Widget", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            try { Process.Start(Uninstaller.StartInfo(cmd)); }
            catch (Exception ex) { MessageBox.Show(UninstallFailedText(cmd, ex.Message), "HW Widget", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        // The uninstaller error with its next step: the same uninstaller, started by hand from its folder.
        internal static string UninstallFailedText(string cmd, string reason)
        {
            return "The uninstaller could not be started: " + reason + "\n\nTo remove HW Widget, double-click \"" + Path.GetFileName(cmd) +
                "\" in " + Path.GetDirectoryName(cmd) + ".";
        }

        void Quit()
        {
            Watchdog.ExitedByUser();
            stopping = true; wake.Set(); tick.Stop();
            if (fgHook != IntPtr.Zero) { Native.UnhookWinEvent(fgHook); fgHook = IntPtr.Zero; }
            if (onPower != null) { try { SystemEvents.PowerModeChanged -= onPower; } catch { } onPower = null; }
            try { if (worker != null) worker.Join(2000); } catch { }
            SolarityWidgets.Strip.Leave(Handle);   // the strip's host closes the gap the pill leaves
            card.HideQuiet(); HideQuiet();
            foreach (BarPill p in extras) p.HideQuiet();
            if (procView != null && !procView.IsDisposed) procView.Close();
            Application.Exit();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            stopping = true; wake.Set();
            if (onPower != null) { try { SystemEvents.PowerModeChanged -= onPower; } catch { } onPower = null; }
            if (IsHandleCreated) SolarityWidgets.Strip.Leave(Handle);
            base.OnFormClosing(e);
        }
    }

    internal static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            try { Native.SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { }
            try
            {
                string usage = TestModes.MissingTestArgument(args);
                if (usage != null) { Console.Error.WriteLine("Usage: HWWidget.exe " + usage); return 2; }
                if (args.Length >= 3 && args[0] == "--render") return TestModes.RenderSize(args[1], args[2]);   // --render <dir> <workW>x<workH>, in DIP
                if (args.Length >= 2 && args[0] == "--render") return TestModes.Render(args[1]);
                if (args.Length >= 3 && args[0] == "--probe") return TestModes.Probe(int.Parse(args[1], CultureInfo.InvariantCulture), args[2]);
                if (args.Length >= 2 && args[0] == "--selftest") return TestModes.SelfTest(args[1]);
                if (args.Length >= 3 && args[0] == "--cost") return TestModes.Cost(args);
                if (args.Length >= 1 && args[0] == "--sensor-helper") return SensorHelper.Run();
                if (args.Length >= 1 && args[0] == "--install-helper") return HelperSetup.Install();
                if (args.Length >= 1 && args[0] == "--uninstall-helper") return HelperSetup.Uninstall();
                if (args.Length >= 1 && args[0] == "--install") return SelfInstall.Install(InstallArgs.Parse(args, 1));
                if (args.Length >= 1 && args[0] == "--uninstall") return SelfInstall.Uninstall(InstallArgs.Parse(args, 1));
                if (args.Length >= 1 && args[0] == "--watchdog") return Watchdog.Run();
            }
            catch (Exception ex)
            {
                try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "hwwidget-error.txt"), ex.ToString()); } catch { }
                return 2;
            }

            bool created;
            using (Mutex single = new Mutex(true, Watchdog.MutexName, out created))
            {
                if (!created) return 0;
                Watchdog.Started();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e) { Log(e.Exception); };
                try { Application.Run(new WidgetForm()); }
                finally { try { SolarityWidgets.Strip.Close(); } catch { } }   // same UI thread that made the strip
            }
            return 0;
        }

        static void Log(Exception ex)
        {
            try
            {
                Directory.CreateDirectory(Settings.Dir);
                AppendCapped(Path.Combine(Settings.Dir, "error.log"), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + ex + "\r\n", LogCap);
            }
            catch { }
        }

        public const long LogCap = 256 * 1024;

        // Appends a line to the log; once the log passes the cap, it keeps only its newer half, so an error that
        // repeats every tick can't fill the disk.
        public static void AppendCapped(string path, string text, long cap)
        {
            FileInfo fi = new FileInfo(path);
            if (fi.Exists && fi.Length + Encoding.UTF8.GetByteCount(text) > cap)
            {
                string old = File.ReadAllText(path);
                int keep = (int)Math.Min(old.Length, cap / 2);
                string tail = old.Substring(old.Length - keep);
                int nl = tail.IndexOf('\n');
                File.WriteAllText(path, nl >= 0 ? tail.Substring(nl + 1) : "");
            }
            File.AppendAllText(path, text);
        }
    }
}
