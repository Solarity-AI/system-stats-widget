# What is proven

Each claim of the README and the [website](https://solarity-ai.github.io/system-stats-widget/), with its proof. The start command of the README runs the Windows self-test, whose named checks are quoted here. [GitHub Actions](https://github.com/Solarity-AI/system-stats-widget/actions/workflows/ci.yml) runs the checks of a platform for each pull request that changes its files.

| Claim | Proof | State |
| --- | --- | --- |
| 1 command builds the widget and tests it on a fresh clone | `windows/tests/run.ps1 -SkipScripts`: exit code 0, last line "PASS windows-core (scripts-test.ps1 skipped)" | proven |
| The pill shows temperature, CPU, memory, GPU or disk, and the download speed | Self-test: "cells: auto shows DISK without a GPU", "cells: GPU temperature fallback is labelled", "cells: download cell is 5th, never amber or red" | proven |
| Colors follow the whole number shown, and an unknown value is a dash | Self-test: "fmt: 74.6 % shows 75% in amber", "fmt: 89.6 % RAM shows 90% in red", "fmt: unknown percent is a dash" | proven |
| The card lists the busiest programs, the hottest sensors and the programs with the most connections: 5 in each list, 4 on a laptop screen | Self-test: "card: the 5 busiest programs under CPU, Memory, GPU and Disk", "card: the 5 hottest sensors under Temperature", "size: on the laptop every list shows 4" | proven |
| The counters of single programs are read only while the card or the list is open | `windows/src/App.cs`: `WantProcesses = cardOpen \|\| viewOpen`, the only line of the running widget that turns them on | proven |
| Search, filter and sort in "Show all programs", with 1 row for the copies of a program | Self-test: "top: copies merged, per core, _Total and Idle skipped", "all programs: search matches every word in the name, any case", "all programs: a column title sorts by memory or by name" | proven |
| The chart covers 24 hours, with 15 days kept | Self-test: "trend: the card shows the last 24 hours with their peak, the 15-day peak and 15 days kept" | proven |
| An alert shows after more than 1 minute, once, and can be snoozed | Self-test: "alerts: CPU at 95% is due after 60 s, not before", "alerts: a shown alert is not shown again while the value stays high", "snooze: 1 hour, tomorrow 08:00, the same morning before 05:00, off" | proven |
| It hides behind a full-screen app, not behind a maximized window | Self-test: "fullscreen: borderless window covering the monitor is full screen", "fullscreen: maximized window with auto-hide taskbar is not full screen" | proven |
| It starts with Windows | Self-test: "install: startup shortcut sits in the user's Startup folder"; `windows/tests/scripts-test.ps1`: "install: Startup shortcut points at the exe" | proven |
| Light and dark themes, a sharp pill at each display scale, a compact pill | Self-test: "TC-235 render: a theme, DPI, hover, colour, bar or value change is drawn", "compact: the drawn pill has the compact size"; `windows/app.manifest` asks for `PerMonitorV2` | proven |
| 1 pill on each taskbar | Self-test: "every taskbar: 1 pill per other taskbar; a gone taskbar or the setting off removes its pill" | proven |
| No administrator rights | `windows/app.manifest` asks for `asInvoker`; self-test: "connections: this PC's tables read without admin rights" | proven |
| The widget has no network code | `git grep -nE "WebRequest\|HttpClient\|WebClient\|TcpClient\|UdpClient\|System\.Net\|Soup\|XMLHttpRequest\|URLSession\|NWConnection" -- windows/src linux/gnome-extension macos/Sources`: 0 lines | proven |
| Nothing is downloaded during the installation | `git grep -nE "Invoke-WebRequest\|DownloadFile\|curl \|wget \|bitsadmin" -- "Install HW Widget (Windows).cmd" windows/build.cmd windows/src linux/install.sh macos/install.sh macos/build.sh`: 0 lines | proven |
| A build that fails its self-test is replaced by the version before | `windows/tests/scripts-test.ps1`: "installer: the old exe is kept until the self-test passes", "installer: a failed self-test puts the old exe back" | proven |
| The hourly check never installs an older release, and on Windows only one with the right checksum | `windows/tests/widget-release-update-test.ps1`: "an older release is never installed", "a wrong checksum installs nothing"; `linux/tests/widget-release-update-test.sh`: "an older release never installs" | proven |
| It uses 0.64 % of 1 core and at most 40.0 MB of memory with the card closed | `HWWidget.exe --cost 60 report.txt` on a Windows 11 PC with 12 logical cores on 2026-12-22, with the working set of the process read each second. With the card open the same measurement gave 12.61 % of 1 core and at most 54.6 MB | proven |
| A sleeping NVIDIA GPU stays asleep on Linux | `linux/tests/run.js`: "nvidia sleep: a sleeping GPU shows 0 % and "asleep"", "nvidia sleep: no query in the first 25 s awake" | proven |
| The Linux script takes GNOME Shell 42 to 49 and refuses other versions | `linux/tests/install-test.sh`: "GNOME 41 is refused", "GNOME 42 converts the extension", "GNOME 46 gets the ES-module source", "TC-124 GNOME newer than metadata is refused" | proven |
| The extension loads and draws in a headless GNOME Shell 42.9 | [Pull request 111](https://github.com/Solarity-AI/system-stats-widget/pull/111): 5 disable and enable cycles without an error | proven |
| Free to use | [LICENSE](../LICENSE), section 1 | proven |

## Not proven yet

| Claim | What is missing | State |
| --- | --- | --- |
| The readings equal those of Task Manager and `nvidia-smi` | A recorded side-by-side reading. The README no longer says so | not proven |
| It works on Windows 10 | A recorded run there. The README and the website no longer promise it | not proven |
| It works on a real GNOME desktop, in every version from 42 to 49 | A recorded run in each version with a screen. The checks run in Docker, and 42.9 ran headless | not proven |
| It works on a real Mac, from macOS 13 on | A recorded run on a Mac. The checks run on GitHub's macOS 15 machine, which has no temperature sensors | not proven |
| How long the installation takes | A measured time, so the website no longer names 1 | not proven |
