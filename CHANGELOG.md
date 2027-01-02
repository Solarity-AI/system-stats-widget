# Changelog

## Unreleased

## 1.12.0 (2027-01-01)

- Windows: stopped readings older than 15 seconds (or 3 refresh intervals) now show dashes, the watchdog heartbeat stops when readings stop so a hung sensor triggers a restart, and WMI sensor queries time out after 5 seconds.

## 1.11.2 (2026-12-25)

- Windows: the CPU temperature helper tries every sensor again within 10 seconds while none gives a value, for example right after a start or after sleep; in 1.11.1 this took up to 1 minute.

## 1.11.1 (2026-12-25)

- Windows: the CPU temperature helper can now read the Intel sensors straight from the Intel driver when Windows has lost their class after a restart, and it looks for a lost sensor again every minute. An installed helper gets this only after you remove it and enable it again from the menu.
- Windows: the details card says which temperature sensor failed and why, or since when the helper gave nothing, instead of "waiting for a reading".

## 1.11.0 (2026-12-24)

- The README links the live demo and gives 1 command that builds and tests the widget, and a new page lists which claims have a test. The README and the website no longer promise Windows 10, because no run on it is recorded.

## 1.10.0 (2026-12-12)

- Linux and macOS: the installer now turns on an hourly check for a newer GitHub release, which installs by itself (log: `update.log` in `~/.local/state/solarity/widget-updates/hw-widget` or `~/Library/Application Support/Solarity/widget-updates/hw-widget`; the uninstaller turns it off); a copy installed before 1.10.0 gets it after its installer runs once more.

## 1.9.0 (2026-12-11)

- Windows: the widget now checks GitHub for a newer release every hour (was once a day at 00:00), starting 1 hour after the install, and installs it; a widget installed with the daily check switches to hourly when it installs this release.

## 1.8.0 (2026-12-08)

- Windows: the card says "Waiting for the first reading…" until the first reading, the CPU alert says to click the HW pill to see which programs use it, the CPU temperature helper says whether it was installed or removed, and an empty "Show all programs" list says why and clears its filters on double-click.
- Windows: the card's 24-hour chart goes where it leaves the least blank space (under the meters, the lists or both), the top-5 lists use 2 sub-columns on the 2560 monitor, and each list line has a soft bar behind it.
- Windows: the chart has a darker inset and marks hours with no reading as "no data" instead of a blank gap.

## 1.7.0 (2026-12-07)

- Windows: the details card now fills the whole screen above the taskbar (was 80% × 80%), with 10% larger text and spacing, so it reads more easily and the chart gets more room.
- The right-click menu on Windows, the GNOME menu and the macOS menu have a "by Solarity AI · solarityai.com" line that opens the maker's website; the pill itself is unchanged. The Windows exe's Properties > Details and the macOS app's About now name Solarity AI LLC, and the macOS `--version` prints the maker on a 2nd line.

- Windows: when settings.ini is busy while the widget starts (an antivirus scan or a sync app), the widget reads it again a moment later instead of starting with the defaults and saving them over your settings.
- Windows and macOS: a test flag (`--render`, `--selftest`, `--probe`, `--cost`) without its folder, file or seconds now stops with a usage line instead of starting the real widget.
- Windows: when the uninstaller can't be started from the menu, the message names the file to double-click and its folder.
- Website: it says the card opens on a click (not on hover), names the daily release check as the widget's only network call, and its Copy button selects the command when the browser won't copy it.
- README: the Troubleshooting table points to `error.log` in the data folder, and Develop and test lists the 1 verify command `sh tools/verify.sh`.
- Linux: CPU no longer jumps to 100 % when the kernel's iowait counter goes down between 2 samples.
- Linux: memory no longer shows a negative value in containers that report more available memory than total.
- Website and README: the details card and pill pictures are fresh `--render` output, so they show the current full-screen card with its top-programs lists and 24-hour chart.

## 1.6.0 (2026-12-07)

- Windows: an update no longer fails with "it is still in use" on a busy PC: the installer keeps stopping the old widget and retries the swap for up to 30 seconds.
- Windows: the details card opens only when you click the pill and closes when you click it again (or click anywhere outside); pointing at the pill no longer opens it.

## 1.5.0 (2026-12-05)

- Windows: the installer now adds a daily check at 00:00 (task "HW Widget release update") that installs a newer GitHub release when there is one, after checking its SHA-256 checksum; it never installs an older version, and the uninstaller removes it.
- Windows: the installer now exits with code 0 only when the install worked and 1 when it failed, also when it runs through Task Scheduler from inside an app.
- Windows: the top strip is now version 4: the CI pill sits at its left edge and stretches to fill the free space, while this pill keeps its own size on the right.
- Windows: a pinned hover card now closes when you click anywhere outside the pills and the card, like the Machines widget's.
- Windows: a screenshot also no longer hides the top strip, which took every pill on it away for 1–2 s (the strip is now version 3).
- Windows: taking a screenshot (Win+Shift+S or Print Screen) no longer hides the pill for 1–2 s: the Snipping Tool overlay is no longer mistaken for a full-screen app.
- Windows: on the top strip the strip's host now places every widget's pill in 1 fixed order, so the pill no longer hops left and right or overlaps another pill when a window or pill changes; dragging it there changes the order.
- Windows: the hover card is a fixed 80% × 80% of the monitor (1229 × 768 DIP on a 14" laptop, 2048 × 1152 on a 27" screen), kept inside the work area; the chart grows into the spare height, the footer sits at the bottom, and content that does not fit is clipped, never drawn past the edge.
- Windows: the hover card is now 80% of the screen wide (exactly 80% of the work area, was half with a 600 DIP minimum), so long lines get more room and the laptop's chart is bigger.
- Windows: the hover card shows the CPU's busy time beside its value ("Busy 37% · Utility counts turbo"), since the value counts turbo and can read well above it.

## 1.4.0 (2026-11-28)

- Windows: the hover card is now about half the screen: half the work area wide (600 DIP or more), up to 90% of its height, with 2 columns from 760 DIP wide (a 14" laptop included) and larger text (title 15 pt, body 11 pt).
- Windows: the card lists the top 5 programs (was 3) for CPU, memory, each GPU and disk, on a laptop-size screen too (compact rows, the chart beside the meters, the GPUs in 1 list).
- Windows: new Network list of the 5 programs with the most open connections, and each network adapter's download and upload speed.
- Windows: new Temperature list of the 5 hottest sensors the PC exposes without admin rights (CPU, cores, GPU, drives with the hardware monitor).
- Windows: per-core CPU bars and each drive's used space and busy time in the card.
- Windows: a bigger "Last 24 hours" chart with CPU, memory, GPU and temperature; `history.csv` now also keeps memory and GPU, and older files still load.
- All platforms: no more pink: memory is teal, network is indigo, and the heat colours and the dark theme's critical text end in red.

## 1.3.0 (2026-11-28)

Windows right-click menu:

- New "Refresh now": reads the sensors again at once instead of waiting for the next refresh.
- New "Open data folder": opens the folder with the saved settings.
- New "Uninstall...": asks first, then runs `Uninstall HW Widget (Windows).cmd` from the folder you installed from; it is greyed out when that file can't be found.
- New "About (version 1.3.0)": opens the project page.

Windows widget:

- Alerts: a Windows notification when CPU or memory stays at or above 90 % (75 % and 95 % also selectable), or the temperature at or above 90 °C (80 °C and 95 °C also selectable), for over 1 minute; set them in the new "Alerts" menu, with "Send a test alert".
- Snooze alerts for 1 hour or until tomorrow morning; the hover card says until when.
- A watchdog: the install adds the per-user scheduled task "HW Widget watchdog", which restarts a widget that stopped or hung every 5 minutes, but never after Exit or with Start with Windows off. Uninstalling removes it.
- New "Show on every taskbar" (on by default): one more pill on each other monitor's taskbar, with the same card and menu.
- New "Compact pill": values and bars without the labels, for a narrower pill.
- A "Last 24 hours" chart in the hover card: CPU and temperature from 5-minute averages kept for 15 days in `history.csv` in the data folder, with the day's peak and the 15-day peak.
- New "Show all programs": every program in a window you can search, filter (using the CPU, the GPU or reading data) and sort by any column.
- `settings.ini` edited by hand now takes effect while the widget runs, within 1 refresh.
- A project website in `site/` for GitHub Pages.
- Releases: `tools\package.ps1` builds `hw-widget-windows.zip`, its `SHA256SUMS.txt` and the release notes for a tagged release.

## 1.2.5 (2026-11-25)

- The Windows pill now sits in the shared top widget strip with the Claude, Codex and Machines widgets (#398).
- Agent-ready repo basics, license and Dependabot settings (#400, #402).

## 1.2.4 (2026-11-22)

- 26 bugs fixed from the 2026-11-21 deep QA bug hunt (#317, PR #396).
- 12 bugs fixed from the 2026-11-21 QA bug hunt (#212, PR #213).
- 10 improvements from the 2026-11-21 top10-mix pass (#210, PR #211).

## 1.2.3 (2026-11-21)

- The widget opens the HKCU Run key for writing only when the pre-v1.2 value exists (#198).
- README: Bitdefender Advanced Threat Defense exceptions must name the exe file, not a folder.
- macOS: the pill trims itself instead of vanishing when the menu bar is full (#195).

## 1.2.2 (2026-11-21)

- The Windows installer builds into `%LOCALAPPDATA%\Programs\HW Widget`. If Windows or an antivirus refuses it, it builds into `windows\bin` in the repository folder instead (#194).
- A failed build leaves the running widget alone, and an install started from a Store-app terminal runs through a one-time Task Scheduler task (#192).

## 1.2.1 (2026-11-21)

- Windows: the installer retries the build once when the exe is locked, explains an "Access is denied" error (an antivirus blocking the file) and reports the real exit code (#190, #191).

## 1.2.0 (2026-11-21)

Windows installer without PowerShell (#188, #189).

- `Install HW Widget (Windows).cmd` compiles the widget with the in-box C# compiler; the widget then self-tests, adds a shortcut to your Startup folder and starts. No PowerShell, no registry Run key, no admin rights.
- The CPU temperature helper installs only when you ask for it (`--cpu-temp` or the menu).
- New `Uninstall HW Widget (Windows).cmd`.
- An already installed helper keeps its old version; remove it and enable it again from the menu to update it.

## 1.1.0 (2026-11-21)

- New DOWN cell on Windows, GNOME and macOS (#187): the live download rate of your physical network adapters, e.g. `178K`, `4.2M`, `46M`, with a log-scale bar up to 1 Gbit/s.
- It is read from the adapters' byte counters, not a speed test: the widget still makes no network calls.
- Screen readers announce the full rate, e.g. "DOWN 1.2 MB/s".
- On by default; turn it off with "Show download speed" in the menu.

## 1.0.0 (2026-11-20)

First release: a small, colorful hardware pill for the Windows taskbar, the GNOME top bar and the macOS menu bar, with 16 bugs fixed after a full QA pass (#167).

- Temperature, CPU, memory and GPU in the pill; GPU temperature and memory, disk activity and network speed in the details card.
- AMD Ryzen on Linux shows the die temperature (Tdie) instead of Tctl.
- Linux network speed counts physical adapters only (no double counting of bridges, bonds or containers).
- Linux NVIDIA GPU comes back after `nvidia-smi` exits, without waking a sleeping laptop GPU.
- The Linux installer refuses a GNOME version it doesn't support, and reports a needed log-out correctly.
- Windows: the pill stays visible over a maximized window with an auto-hide taskbar; builds from folders with `[` or `]` in the name.
- macOS: no false spikes after counter wraps or restarts, partial settings files keep their values, signing errors are reported.
- Every platform: the pill's number and colour always agree.
