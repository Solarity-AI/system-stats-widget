// SPDX-FileCopyrightText: 2026 Solarity AI LLC <https://solarityai.com>
// SPDX-License-Identifier: LicenseRef-Solarity-AI-Use
// HW Widget for Windows - z-order checks: is the pill covered, is a full-screen app in front.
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
    // Which windows sit above the pill in the z-order, and whether the taskbar is one of those covering it.
    internal static class ZOrder
    {
        // A press turns into a drag once the cursor moves more than 4 DIP sideways. On a vertical taskbar the pill
        // can't move, so a shaky click stays a click (it pins the card) and no offset gets saved.
        public static bool DragStarts(int dx, float scale, bool verticalBar)
        {
            return !verticalBar && Math.Abs(dx) > 4 * scale;
        }

        // The card opens and closes on a click only, never on hover (owner request 2026-12-06); its footer says how.
        public const string CloseHint = "Click the pill again or anywhere outside to close";

        // A left click on a pill: true when the card is open afterwards. It opens a closed card, moves an open card to
        // another pill, and closes the card when it is already open on this pill.
        public static bool ClickOpensCard(bool cardShown, bool sameOwner) { return !cardShown || !sameOwner; }

        // A pinned card closes on a left click anywhere but the pills and the card (as the Machines widget's does). A
        // click on a menu item lands outside them too, so none counts while the menu is open or just closed (menuBusy).
        public static bool ClickClosesCard(Point at, List<Rectangle> inside, bool menuBusy)
        {
            if (menuBusy) return false;
            foreach (Rectangle r in inside) if (r.Width > 0 && r.Contains(at)) return false;
            return true;
        }

        // A window in front counts as full screen when it covers the whole monitor and isn't merely maximized:
        // a maximized window overhangs the monitor by its border on every side once the taskbar auto-hides.
        public static bool IsFullscreen(Native.RECT win, Native.RECT mon, bool zoomed)
        {
            if (zoomed) return false;
            return win.Left <= mon.Left && win.Top <= mon.Top && win.Right >= mon.Right && win.Bottom >= mon.Bottom;
        }

        public static List<KeyValuePair<string, Native.RECT>> Above(IntPtr hwnd)
        {
            List<KeyValuePair<string, Native.RECT>> list = new List<KeyValuePair<string, Native.RECT>>();
            int seen = 0;
            for (IntPtr h = Native.GetWindow(hwnd, Native.GW_HWNDPREV); h != IntPtr.Zero && ++seen < 512; h = Native.GetWindow(h, Native.GW_HWNDPREV))
            {
                if (!Native.IsWindowVisible(h)) continue;
                Native.RECT r;
                if (Native.GetWindowRect(h, out r)) list.Add(new KeyValuePair<string, Native.RECT>(Native.ClassOf(h), r));
            }
            return list;
        }

        public static bool ShellCovers(List<KeyValuePair<string, Native.RECT>> above, Native.RECT me)
        {
            foreach (KeyValuePair<string, Native.RECT> w in above)
            {
                if (w.Key != "Shell_TrayWnd" && w.Key != "Shell_SecondaryTrayWnd") continue;
                Native.RECT r = w.Value;
                if (r.Left < me.Right && r.Right > me.Left && r.Top < me.Bottom && r.Bottom > me.Top) return true;
            }
            return false;
        }

        // Shell surfaces that cover the whole monitor for a moment (Start, Search, Task View, Alt+Tab, Quick Settings,
        // the notification center, taskbar thumbnails) but are not full-screen apps: the pill stays visible. The same
        // lists as the PowerShell usage widget, plus Quick Settings' ControlCenterWindow.
        static readonly string[] ShellClasses = { "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd",
            "MultitaskingViewFrame", "XamlExplorerHostIslandWindow", "TaskListThumbnailWnd", "ForegroundStaging",
            "Windows.UI.Input.InputSite.WindowClass", "NotifyIconOverflowWindow", "TopLevelWindowForOverflowXamlIsland",
            "ControlCenterWindow", SolarityWidgets.Strip.ClassName };
        static readonly string[] ShellProcesses = { "explorer", "StartMenuExperienceHost", "SearchHost", "SearchApp",
            "ShellExperienceHost", "ShellHost", "TextInputHost" };

        public static bool IsShellClass(string cls) { return Array.IndexOf(ShellClasses, cls) >= 0; }

        public static bool IsShellProcess(string process)
        {
            foreach (string p in ShellProcesses) if (string.Equals(p, process, StringComparison.OrdinalIgnoreCase)) return true;
            // Screenshot overlays (Win+Shift+S, Print Screen) cover the monitor while you pick an area: not a full-screen
            // app. Their names live in the shared strip, so the pill and the strip skip the same ones.
            return SolarityWidgets.Strip.IsScreenshotProcess(process);
        }

        // Strip version 2: while the strip's host lays the pills out (managed), the pill keeps the spot the host gave it
        // (kept) and its own slot search (slot: PillPoint past the obstacles) never runs; otherwise it places itself.
        public static Point PillSpot(bool managed, Func<Point> kept, Func<Point> slot)
        {
            return managed ? kept() : slot();
        }

        // Where the pill goes on a horizontal bar (the taskbar or the widget strip): right-aligned before rightLimit
        // (the notification area on the taskbar, the bar's own right edge in the strip), or at the saved offset,
        // centred vertically, then stepped left past other pills so none overlap.
        public static Point PillPoint(Native.RECT bar, int rightLimit, Size sz, float scale, int offsetFromRight, List<Native.RECT> obstacles)
        {
            int w = sz.Width, h = sz.Height, gap = (int)Math.Round(6 * scale);
            int y = bar.Top + (bar.Height - h) / 2;
            int maxX = rightLimit - gap - w, minX = bar.Left + gap;
            int x = offsetFromRight >= 0 ? bar.Right - (int)Math.Round(offsetFromRight * scale) : maxX;
            x = Math.Max(minX, Math.Min(maxX, x));
            for (int iter = 0; iter < 12; iter++)
            {
                bool moved = false;
                foreach (Native.RECT o in obstacles)
                    if (x < o.Right + gap && x + w > o.Left - gap) { x = o.Left - gap - w; moved = true; }
                if (!moved) break;
            }
            return new Point(Math.Max(minX, x), y);
        }

        // A pill on another taskbar: those keep their clock at the right end, so it sits 200 DIP before that end (as
        // the Claude and Codex usage widgets do), stepped left past other pills; on a vertical bar it floats in the
        // work area's bottom-right corner like the main pill.
        public static Point OtherBarPoint(Native.RECT bar, Native.RECT work, Size sz, float scale, List<Native.RECT> obstacles)
        {
            int gap = (int)Math.Round(6 * scale);
            if (bar.Height > bar.Width) return new Point(work.Right - sz.Width - gap * 2, work.Bottom - sz.Height - gap * 2);
            return PillPoint(bar, bar.Right - (int)Math.Round(200 * scale), sz, scale, -1, obstacles);
        }

        // Which other-taskbar pills to add and which to remove so there is exactly 1 per wanted taskbar.
        public static void SyncBars(List<IntPtr> have, List<IntPtr> want, out List<IntPtr> add, out List<IntPtr> remove)
        {
            add = new List<IntPtr>(); remove = new List<IntPtr>();
            foreach (IntPtr h in have) if (!want.Contains(h)) remove.Add(h);
            foreach (IntPtr w in want) if (!have.Contains(w) && !add.Contains(w)) add.Add(w);
        }

        // The hover card's top on a horizontal bar: above a bar in the lower half of the monitor, below one at the top.
        public static int CardY(Native.RECT bar, Native.RECT mon, int cardHeight, int margin, int gap)
        {
            bool bottomBar = bar.Top > mon.Top + (mon.Bottom - mon.Top) / 2;
            return bottomBar ? bar.Top - cardHeight + margin - gap : bar.Bottom - margin + gap;
        }

        // The card's left edge: centred on the pill, its visible part kept inside the work area (the left edge wins when
        // the card is wider than the work area).
        public static int CardX(int pillCentre, int cardWidth, int margin, int gap, Native.RECT work)
        {
            int x = pillCentre - cardWidth / 2;
            return Math.Max(work.Left - margin + gap, Math.Min(work.Right - cardWidth + margin - gap, x));
        }

        // Keeps the card's visible part (the bitmap less its shadow margin) inside the work area.
        public static int ClampCardY(int y, int cardHeight, int margin, Native.RECT work)
        {
            int top = work.Top - margin, bottom = work.Bottom - cardHeight + margin;
            return bottom < top ? top : Math.Max(top, Math.Min(bottom, y));
        }
    }
}
