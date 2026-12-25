<p align="center"><a href="https://solarityai.com"><img src="docs/assets/solarity-ai-logo.png" alt="Solarity AI" height="44"></a></p>
<p align="center"><b>by <a href="https://solarityai.com">Solarity AI</a>™</b> · Always Better.</p>

# System Stats Widget

**Live demo:** https://solarity-ai.github.io/system-stats-widget/

[![CI](https://github.com/Solarity-AI/system-stats-widget/actions/workflows/ci.yml/badge.svg)](https://github.com/Solarity-AI/system-stats-widget/actions/workflows/ci.yml)
[![Latest release](https://img.shields.io/github/v/release/Solarity-AI/system-stats-widget)](https://github.com/Solarity-AI/system-stats-widget/releases/latest)
[![License: Solarity AI Use License](https://img.shields.io/badge/license-Solarity%20AI%20Use-blue.svg)](LICENSE)
![Windows | GNOME | macOS](https://img.shields.io/badge/platforms-Windows%20%7C%20GNOME%20%7C%20macOS-555)

<!-- solarity-loc:start -->
![~11k lines of code](.github/badges/lines-of-code.svg)
<!-- solarity-loc:end -->

A small, colorful hardware pill for the Windows taskbar, the GNOME top bar and the macOS menu bar.
It shows the **temperature**, the 3 metrics that matter most (**CPU**, **memory** and **GPU**, or disk when there is no GPU) and your live **download speed**.
Open it for details: GPU temperature and memory, disk activity and upload speed.

- Built from source on your machine with the compiler your OS already has.
- **No admin or root rights**, no background service, no downloads at install time.
- **No telemetry, and the widget makes no network calls.** The download speed is read from your network adapters' byte counters, not from a speed test. Only the hourly release check (see [Install](#install)) asks github.com for a newer release.

## Start with 1 command

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File windows\tests\run.ps1 -SkipScripts
```

On a fresh clone in Windows 11, this builds the widget with Windows' own C# compiler and runs its self-test. It does not install the widget.
A good run ends with `PASS windows-core (scripts-test.ps1 skipped)`. After it, `windows\bin\HWWidget.exe --render dist\demo` draws the pill and the card in every state as PNG files.
Which claims of this page have a test: [what is proven](docs/what-is-proven.md).

## Quick start

[Download the latest release](https://github.com/Solarity-AI/system-stats-widget/releases/latest), unzip it, then in that folder:

| Platform | Install |
| --- | --- |
| Windows 11 | Double-click `Install HW Widget (Windows).cmd` |
| Linux (GNOME) | `sh linux/install.sh` |
| macOS | `./macos/install.sh` |

The pill starts right away (on GNOME, log out and back in once if the script asks) and starts with your computer from then on. Details, the optional CPU temperature helper and antivirus notes are under [Install](#install).

![Windows pill](docs/images/windows-pill.png)

![Windows pill under load](docs/images/windows-pill-hot.png)

![GNOME pill](docs/images/gnome-pill.png)

| Windows card (dark) | Windows card (light) | GNOME card |
| --- | --- | --- |
| ![Windows details card, dark theme](docs/images/windows-card-dark.png) | ![Windows details card, light theme](docs/images/windows-card-light.png) | ![GNOME details card](docs/images/gnome-card.png) |

## What it shows

| Cell | Source (no admin or root rights needed, except the opt-in Windows CPU temperature helper) | Turns amber / red at |
| --- | --- | --- |
| **TEMP** | CPU package temperature; GPU temperature (labelled `GPU°`) when the CPU has no readable sensor | 80 / 90 °C |
| **CPU** | Total processor load | 75 / 90 % |
| **RAM** | Memory in use | 80 / 90 % |
| **GPU** | Busiest graphics adapter; **DISK** (busiest drive's active time) when there is no GPU | 85 / 95 % (disk 80 / 95 %) |
| **DOWN** | Live download rate of your physical network adapters (Wi-Fi, Ethernet), local network traffic included, in KB/s, MB/s or GB/s: `178K`, `4.2M`, `46M` | Never; the bar fills on a log scale up to 1 Gbit/s |

Temperatures are in **°C** by default; switch to °F in the menu.
Turn the download cell off with **Show download speed** in the same menu.
The colour is judged on the whole number shown, so `75%` CPU is always amber.
An unknown value shows a dim dash instead of a guess.

On Windows, the details card fills the whole screen above the taskbar (the monitor's work area, with text and spacing
drawn 10% larger so it reads easily; the chart fills the spare height), in 2 columns from 760 DIP wide (a 14" laptop included). It lists the **5 busiest processes** under CPU (share of all cores),
Memory (private working set, as Task Manager shows it), each GPU (busiest engine) and Disk, the **5 hottest sensors**
and the **5 programs with the most open connections**, plus per-core CPU bars, each drive's used space and busy time and
each network adapter's speeds. On a laptop-size screen the rows get compact, the chart moves beside the meters and
the GPUs share 1 list, and every list shows 4. The CPU value is Task Manager's "% Processor Utility", which
counts turbo, so the card also shows the busy time ("Busy 37% · Utility counts turbo").
Windows has no per-process network counter without admin rights, so the Disk list ranks apps by the data they read,
which counts disk reads and network downloads together, and the Network list ranks programs by open connections
(established TCP connections and UDP endpoints); both say so.
These counters are read only while the card or the program list is open.

On Windows, the right-click menu also has:

- **Alerts**: a Windows notification when CPU or memory stays at or above 90 % (or 75 %, 95 %), or the temperature at or above 90 °C (or 80 °C, 95 °C), for over 1 minute. Each alert shows once, then again only after the value dropped 5 under the threshold and at least 30 minutes passed. **Send a test alert** checks that Windows shows them.
- **Snooze alerts**: for 1 hour or until tomorrow morning (08:00); the details card says until when.
- **Compact pill**: values and bars without the labels.
- **Show on every taskbar** (on by default): one more pill on each other monitor's taskbar, with the same card and menu.
- **Show all programs**: every program in a window you can search, filter (using the CPU, the GPU or reading data) and sort by clicking a column title; copies of a program count as 1 row.

The Windows details card also has a **Last 24 hours** chart of CPU, memory, GPU and temperature, from 5-minute averages kept for 15 days in `history.csv` in the data folder (`%LOCALAPPDATA%\HWWidget`), with the day's peak and the 15-day peak.
The settings are saved in `settings.ini` in the same folder; edit it by hand and the running widget picks up the change within 1 refresh.
The project website is in `site/`.

## Install

Get the code first: [download the latest release](https://github.com/Solarity-AI/system-stats-widget/releases/latest) and unzip it, or clone the repository.

### Windows 11

Double-click `Install HW Widget (Windows).cmd`.

It compiles the widget with the C# compiler built into Windows straight into `%LOCALAPPDATA%\Programs\HW Widget` (no SDK, no downloads, no admin rights). If Windows or an antivirus refuses that folder, it builds into `windows\bin` inside the repository folder instead; then keep that folder where it is, because the Startup shortcut points into it. The widget then runs its self-test, adds a shortcut to your Startup folder, adds the per-user scheduled task `HW Widget watchdog` and starts. Every 5 minutes the watchdog starts the widget again if it stopped, or replaces it if it hung, but never after you chose Exit or turned off Start with Windows; it logs what it did to `watchdog.log` in the data folder.
Updating is the same: run the installer again. The new build is compiled first, so a failed build leaves the running widget alone, and a build that fails its self-test is replaced by the previous version again.

Updates: the installer adds an hourly check, the task `HW Widget release update`, starting 1 hour after the install (a check missed while the PC was off or asleep runs when it is back). It installs the newest GitHub release only when it is newer than yours and its SHA-256 checksum matches; it never installs an older version. Its log is `%LOCALAPPDATA%\Solarity\widget-updates\hw-widget\update.log`. Turn it off with `powershell -ExecutionPolicy Bypass -File "$env:LOCALAPPDATA\Solarity\widget-updates\hw-widget\widget-release-update.ps1" -Unregister -Widget "HW Widget"`; running the installer again turns it back on.

Started from a terminal inside a Store app (for example the Claude desktop app), the installer would only reach that app's private copy of your user folders, so the widget would vanish when the app closes and never start at sign-in. The installer notices this and runs the install through a one-time Task Scheduler task instead, then deletes the task. `--check-sandbox` only reports which case applies.

Antivirus: older versions installed through a PowerShell script, a registry Run key and an automatic admin step, which Bitdefender's Advanced Threat Defense flagged as a dropper. The installer no longer does any of that, but the exe is still unsigned and built on your PC, so an antivirus can still block it. If yours does, add an exception for the repository folder and run the installer again: it falls back to building there. If Bitdefender stops the widget right after it starts ("Disinfection in progress"), that is Advanced Threat Defense: its exceptions only work for an exe file, not a folder, so add one for `%LOCALAPPDATA%\Programs\HW Widget\HWWidget.exe` with Advanced Threat Defense turned on.
The pill sits on the taskbar left of the tray. Click it for the details card and click it again (or anywhere outside) to close it; right-click for settings.

Sensors: Windows performance counters for CPU, memory and disk; the `GPU Engine` counters for GPU load, as Task Manager computes it; the graphics kernel (D3DKMT) for GPU names and temperature, with NVIDIA NVML as a fallback; ACPI thermal zones for the CPU temperature; and [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) or OpenHardwareMonitor when one is running.
In a 60-second measurement on a Windows 11 PC with the card closed it used 0.64 % of 1 core and at most 40.0 MB of memory. It hides itself while a full-screen app (a game, a video) is in front; a maximized window doesn't hide it.

#### No CPU temperature? Enable the helper (1 admin prompt)

Some laptops, for example Intel Core Ultra (Lunar Lake) machines, show a dash for TEMP. Their only ACPI zone is a fixed placeholder, and the real sensors (Intel Dynamic Tuning, `root\wmi:EsifDeviceInformation`) can only be read by an admin.

To fix it, right-click the pill and choose **Enable CPU temperature (admin)**. You can also run this in a terminal in the repository folder:

```powershell
& '.\Install HW Widget (Windows).cmd' --cpu-temp
```

After 1 UAC prompt, this does 3 things:

1. It copies the widget to `%ProgramFiles%\HWWidget\HWWidgetSensor.exe`, a folder only admins can write to.
2. It registers the `HW Widget CPU temperature helper` task, which runs as SYSTEM at boot.
3. Every 2 seconds the task writes the hottest live reading to `%ProgramData%\HWWidget\cpu-temp.txt`. Users can read that folder but not write to it.

The widget itself still runs without admin rights. It ignores readings older than 15 seconds.

The helper reads the Intel sensors through their Windows class first, then straight from the Intel driver (this also works when Windows has lost the class after a restart), then the ACPI zones. A sensor that fails is tried again every minute, and the details card says which sensor failed and why.

Turn the helper off from the same menu, which then reads **Remove CPU temperature helper (admin)**. `Uninstall HW Widget (Windows).cmd` also removes it.
Reinstalling the widget doesn't update an installed helper: remove it and enable it again from the menu to get the new version.

### Linux (GNOME)

```bash
sh linux/install.sh
```

The script accepts GNOME Shell 42 to 49. Its checks run in Docker, and the extension has run in a headless GNOME Shell 42.9; a run on a real desktop and in the other versions is [not proven yet](docs/what-is-proven.md#not-proven-yet).

Log out and back in once if the script asks you to.

Updates: the installer adds an hourly check, the systemd user timer `solarity-hw-widget-release-update.timer` (a crontab line where there is no systemd user session), at the minute of the install; with systemd, a check missed while the PC was off runs at the next start. It installs the newest GitHub release only when it is newer than yours, by running that release's `linux/install.sh`, which keeps your settings; it never installs an older version. Its log is `~/.local/state/solarity/widget-updates/hw-widget/update.log`. Turn it off with `sh linux/uninstall.sh`, or keep the widget and run `sh ~/.local/state/solarity/widget-updates/hw-widget/widget-release-update.sh --unregister --widget "HW Widget"`; running the installer again turns it back on. A copy installed before 1.10.0 gets the hourly check after you run its installer once more.
On GNOME 42–44 (for example Ubuntu 22.04) the script converts the extension to GNOME's older module format with `linux/legacy/convert.js`; it needs nothing extra.
On a GNOME newer than 49 the script stops with a clear message, since GNOME Shell refuses an extension that doesn't list its version.

Sensors: `/proc` for CPU, memory, disk and network (physical network adapters only, so bridges, bonds and VPNs aren't counted twice); `hwmon` and thermal zones for temperatures (Intel `coretemp`, AMD `k10temp` with the die temperature `Tdie` preferred over the fan-control `Tctl`, ARM `cpu-thermal`); `nvidia-smi` for NVIDIA GPUs, restarted if it exits; and `amdgpu` sysfs for AMD GPUs.
On laptops whose NVIDIA GPU can sleep, the widget never wakes it: a sleeping GPU shows 0 % ("asleep" in the card), and an awake one is read at most every 30 s, only after it has been awake on its own for 25 s.
Settings are saved in `~/.config/hwwidget/settings.json`.

### macOS

```bash
./macos/install.sh
```

The app is built for macOS 13 or later and checked on GitHub's macOS 15 machine; a run on a physical Mac is [not proven yet](docs/what-is-proven.md#not-proven-yet).

It needs the Command Line Tools (`xcode-select --install`), builds `HW Widget.app` into `~/Applications`, starts it and adds it to login items.

Updates: the installer adds an hourly check, the LaunchAgent `ai.solarity.hw-widget.release-update`, at the minute of the install (a check missed during sleep runs on wake). It installs the newest GitHub release only when it is newer than yours, by running that release's `macos/install.sh` (so it needs the Command Line Tools too), which keeps your settings; it never installs an older version. Its log is `~/Library/Application Support/Solarity/widget-updates/hw-widget/update.log`. Turn it off with `./macos/uninstall.sh`, or keep the app and run `sh "$HOME/Library/Application Support/Solarity/widget-updates/hw-widget/widget-release-update.sh" --unregister --widget "HW Widget"`; running the installer again turns it back on. A copy installed before 1.10.0 gets the hourly check after you run its installer once more.

If the menu bar is too full for the whole pill (on a notched MacBook, the room right of the notch), the pill drops cells from the right (download, GPU, RAM, then CPU) instead of being moved into macOS's hidden menu bar items, and grows back when room opens up. The details card always shows every metric.

Sensors: Mach host statistics (CPU, memory), IOKit (GPU load and memory, disk activity per drive), the Apple Silicon thermal sensors or the Intel SMC for temperatures, and macOS's thermal state as a fallback.
Settings are saved in `~/Library/Application Support/HW Widget/settings.json`.

## Uninstall

Each command removes the widget, its startup entry, its settings and the hourly release check. Run it from the repository folder.

| Platform | Command |
| --- | --- |
| Windows | Double-click `Uninstall HW Widget (Windows).cmd` (1 admin prompt only if the CPU temperature helper is installed) |
| Linux | `sh linux/uninstall.sh` |
| macOS | `./macos/uninstall.sh` |

## Troubleshooting

| Problem | What to do |
| --- | --- |
| TEMP shows a dash on Windows | Enable the CPU temperature helper (above), or run LibreHardwareMonitor. With the helper on, click the pill: the Temperature row says which sensor failed. If it says the helper gave nothing since a date, remove the helper and enable it again. |
| TEMP shows `GPU°` | The CPU has no readable sensor, so the GPU temperature is shown instead. |
| The pill doesn't appear on GNOME | Log out and back in once; then check `gnome-extensions info hwwidget@solarity.ai`. |
| The Windows pill disappeared | A full-screen app is in front; it comes back when you leave full screen. |
| The Windows widget misbehaves | Right-click the pill and choose Open data folder: `error.log` there holds its errors and `watchdog.log` its restarts. Attach both to an issue. |
| Something else | [Open an issue](https://github.com/Solarity-AI/system-stats-widget/issues/new) with your OS, hardware and what the pill shows. |

## Develop and test

| Platform | Command | What it checks |
| --- | --- | --- |
| Any | `sh tools/verify.sh` (`windows-core`, `windows`, `linux`, `macos-core`, `macos` or `privacy` for 1 platform) | Every check this machine can run, 1 PASS, FAIL or SKIP line per platform; `windows-core` is the 30 s loop for a change in `windows/src` |
| Windows | `windows\build.cmd`, then `windows\bin\HWWidget.exe --selftest out.txt` | 260 sensor, helper, click-toggle, install, layout, outside-click, strip-order, card-size, formatting, busiest-process, connection, hottest-sensor, full-screen, contrast, accessibility, alert, snooze, watchdog, every-taskbar, history chart, program list, settings reload, menu and exe-details checks |
| Windows | `windows\tests\scripts-test.ps1` | 77 build, install, uninstall and release-zip checks (folder names with brackets, spaces, parentheses, `&`, `^`, `%41`, `!` and non-ASCII letters; a fresh self-test report; the Startup shortcut; rollback of a build that fails its self-test or exits with any other code; the Task Scheduler install; the uninstaller's cleanup when the widget can't remove itself; the installers' exit codes; the hourly release check turned on only after a good install and off by the uninstaller; the release zip and its checksum; the release skill and workflow never start 2 racing Release runs, and a run that finds the release already made passes) |
| Windows | `windows\tests\widget-release-update-test.ps1` | 28 checks of the hourly release check against a fake release on disk: register, the hourly task it builds, up to date, install a newer release, refuse a bad or missing checksum, never downgrade, a failed installer, an installer that leaves a program running, unregister |
| Windows | `powershell -File tools\package.ps1` | Builds the release download in `dist\`: `hw-widget-windows.zip`, `SHA256SUMS.txt` and `release-notes.md`; fails when `AppInfo.Version`, the newest CHANGELOG version and the tag differ |
| Windows | `windows\bin\HWWidget.exe --render <dir> [<w>x<h>]` / `--probe <secs> <csv>` / `--cost <secs> <report> [card <w> <h> <scale>]` | PNG renders of every state, or of the details card at 100% and 150% for a w×h DIP screen (monitor and work area alike) / live sensor log / the widget's own CPU use while sampling |
| Linux | `sh linux/tests/run-docker.sh` | 141 parser, sensor-tree, nvidia-smi, clock, contrast, model and menu checks, 15 GNOME 42 module checks and 25 install and uninstall checks (the hourly release check on after a good install, off after the uninstall, a failed registration only a warning), then the 33 checks of `linux/tests/widget-release-update-test.sh`, in Docker on Debian trixie (GNOME 45+) and Ubuntu 22.04 (GNOME 42), plus PNG renders in `linux/tests/out` |
| macOS | `sh macos/tests/run-docker.sh` | 76 model, parser, settings, contrast, menu and menu-bar fit checks of the shared core, on Linux in Docker |
| Linux, macOS | `sh linux/tests/widget-release-update-test.sh widget-release-update.sh` | 33 checks of the hourly release check (`widget-release-update.sh`, the same file in every Solarity widget repo) against a fake release on disk, on any OS: register, the systemd timer and LaunchAgent it writes, up to date, install a newer release, never downgrade, a failed installer, the run lock, unregister |
| macOS | `sh macos/tests/install-test.sh` | 11 checks of `macos/install.sh` and `macos/uninstall.sh` with fake tools, on any OS: the hourly release check on after a good install, off after the uninstall, a failed registration only a warning |
| macOS | `sh macos/tests/build-test.sh` | 4 checks that `macos/build.sh` compiles for the Mac's own chip (Apple silicon, also from a Rosetta shell, or Intel), with fake build tools, on any OS |
| macOS | `HWWidget --self-test`, `--probe 10`, `--render <dir>` | The same checks, a live sensor log and PNG renders, on a Mac |

CI runs all 3 platforms on pull requests and on manual runs, each only when its folder changes (Windows also when a root installer `.cmd` changes).

## Status

| Platform | Verified |
| --- | --- |
| Windows 11 | Build, self-test and pictures pass on a Windows 11 PC, and with the installer tests on GitHub's Windows Server 2025 runner; no recorded comparison of the readings with Task Manager and `nvidia-smi`, and no recorded run on Windows 10 |
| Linux / GNOME | Tested in Docker; the GNOME 42 build loads, draws and survives 5 disable/enable cycles in a headless GNOME Shell 42.9 on a real laptop (Intel Core, NVIDIA RTX 4000 Ada); ([record](https://github.com/Solarity-AI/system-stats-widget/pull/111)); not yet seen in a live desktop session |
| macOS | Builds, self-test, live probe and renders pass on GitHub's macOS runner (a VM without temperature sensors); not yet run on a physical Mac |

Reports from real GNOME and Mac machines are welcome as [issues](https://github.com/Solarity-AI/system-stats-widget/issues).
Report security problems privately through [GitHub security advisories](https://github.com/Solarity-AI/system-stats-widget/security/advisories/new).

## License

Free to download and use, personally or inside your organization, under the [Solarity AI Use License](LICENSE). Selling, redistributing or publishing modified versions needs written permission from Solarity AI LLC.

---
Made by [Solarity AI](https://solarityai.com) · Always Better.
© 2026 Solarity AI LLC. Solarity AI™ and the Solarity AI logo are trademarks of Solarity AI LLC. Free to use under the [Solarity AI Use License](LICENSE); see [TRADEMARKS.md](TRADEMARKS.md).
