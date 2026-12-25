# System Stats Widget, by Solarity AI™
Built and maintained by Solarity AI LLC (https://solarityai.com). © 2026 Solarity AI LLC. Free to use under the Solarity AI Use License (LICENSE).

## Rules for AI agents

Verify: `sh tools/verify.sh` (runs every platform check this machine can run; CI runs `sh tools/verify.sh <platform>`,
1 platform per job, only when that platform's files change). Run it exactly as written, with no redirect, pipe or `$?`
(those need a permission prompt): it already prints only failures, warnings and a PASS or FAIL line per platform
(`VERIFY_VERBOSE=1` prints every check). The full Windows run takes 6–8 min: give the Bash call a 600000 ms timeout or run
it in the background.

HW Widget: a small hardware pill (temperature, CPU, memory, GPU or disk, download speed) for the Windows taskbar, the GNOME
top bar and the macOS menu bar. Built from source on the user's machine; no admin rights, no telemetry, and the widget makes no
network calls (only the hourly release check asks GitHub for a newer release).

## Commands

The no-argument run prints `SKIP <platform> (<reason>)` for each check this machine can't run; Docker counts as missing
when `docker info` doesn't answer within 15 s.

- `sh tools/verify.sh privacy`: `tools/privacy-check.sh`, no tokens, user folders or private names in tracked files, in about
  1 s on any OS; the no-argument run starts with it. `CIW_PRIVATE_WORDS="a|b|c"` adds a scan for private names.
- `sh tools/verify.sh windows-core`: build with `windows/build.ps1`, then the self-test, in about 30 s: the fast loop for a
  change in `windows/src`. Needs Windows.
- `sh tools/verify.sh windows`: `windows/tests/run.ps1` = the same, then `windows/tests/widget-release-update-test.ps1`
  (about 2 min) and `windows/tests/scripts-test.ps1` (about 4 min; scratch folders only, never the real Startup folder or
  registry). Run it for a change to the installers or `windows/*.cmd`/`*.ps1`.
- Both Windows runs fail when a suite's number of checks differs from its row in README's "Develop and test" table: a new
  check updates that count in the same change.
- `sh tools/verify.sh linux`: `linux/tests/run-docker.sh`, the GNOME extension and install tests, then
  `linux/tests/widget-release-update-test.sh` on the root `widget-release-update.sh`, in Docker (Debian trixie and Ubuntu 22.04).
- `sh tools/verify.sh macos-core`: `macos/tests/build-test.sh` (any OS, about 5 s), the macOS install tests, then
  `macos/tests/run-docker.sh`, the shared Swift core's self-test in Docker. The macOS install tests (any OS, about 1 min in Git Bash) are
  `macos/tests/install-test.sh` and `linux/tests/widget-release-update-test.sh widget-release-update.sh`.
- `sh tools/verify.sh macos`: the macOS install tests, then `macos/build.sh`, the app's `--self-test` and `--probe 6`. Needs a Mac.
- After a build, `windows/bin/HWWidget.exe --selftest <report.txt>` and `windows/bin/HWWidget.exe --render <dir>` (PNG
  renders of every state); on a Mac `"macos/build/HW Widget.app/Contents/MacOS/HWWidget" --render <dir>`. Always pass the
  file or folder: without it the exe starts the real widget.
- `powershell -NoProfile -ExecutionPolicy Bypass -File tools/package.ps1`: builds the release zip in the ignored `dist/` and
  fails when `AppInfo.Version` and the newest CHANGELOG heading differ.

## Layout

- `windows/src/*.cs`: the Windows app (`Sampler.cs` reads sensors, `Processes.cs` ranks the busiest processes for the details
  card, `Render.cs` formats and draws, `TestModes.cs` holds the self-test checks and `--render`, with more checks in
  `TestHover.cs`, `TestWave3.cs` and `TestHelper.cs`). `Helper.cs` is the admin-only CPU temperature helper. It is C# 5 only, built by
  the in-box .NET Framework `csc.exe` through `windows/build.cmd`: no `?.`, `$"..."`, `nameof` or expression-bodied members.
- `linux/gnome-extension/hwwidget@solarity.ai/`: the GNOME extension (`sensors.js`, `model.js`, `render.js`).
- `linux/tests/run.js`: the GNOME extension's checks; `linux/tests/install-test.sh` tests the install and uninstall scripts;
  `linux/legacy/convert.js` converts the extension for GNOME 42–44, tested by `linux/tests/legacy-test.js`.
- `macos/Sources/`: the macOS app (`Sampler.swift` reads sensors, `App.swift` draws, `Core.swift` is the shared logic and its
  self-test checks, which `macos/tests/main.swift` runs in Docker); `macos/tests/build-test.sh` checks `macos/build.sh`,
  `macos/tests/install-test.sh` checks `macos/install.sh` and `macos/uninstall.sh` with fake tools.
- `site/`: the GitHub Pages site, published by `.github/workflows/pages.yml` on every push to main that changes it.
  `docs/images/`: the README's pictures. `DESIGN.md`: the pill's and card's design rules.
- The same behaviour exists in all 3 ports: sampling is `Sampler.cs` / `sensors.js` / `Sampler.swift`; formatting and the
  pill's cells are `Render.cs` / `model.js` / `Core.swift`; drawing is `Render.cs` / `render.js` / `App.swift`. A change to
  one usually needs its 2 counterparts, a check in each port, and the check counts in README's "Develop and test" table.
- Root `Install HW Widget (Windows).cmd` and `Uninstall HW Widget (Windows).cmd`: tested by `windows/tests/scripts-test.ps1`.
- `windows/widget-release-update.ps1`: the hourly release check (the installer runs `-Register` after a good install, the
  uninstaller `-Unregister`), tested by `windows/tests/widget-release-update-test.ps1`. It is the same file in every Solarity
  widget repo: never change only this copy.
- `widget-release-update.sh` (repo root): the same hourly release check for Linux and macOS (a systemd user timer or a
  crontab line, or a LaunchAgent). `linux/install.sh` and `macos/install.sh` run `--register` after a good install (a
  failure is only a warning), the uninstall scripts `--unregister`; a newer release's source archive is unpacked and its
  installer runs. Tested by `linux/tests/widget-release-update-test.sh` (33 checks). Both files are the same in every
  Solarity widget repo: never change only these copies. Tests set `SOLARITY_WIDGET_UPDATE_NO_TASK=1` and
  `SOLARITY_WIDGET_UPDATE_HOME` so no real schedule or state folder is touched.

## Changelog

- Every user-visible change adds 1 line under `## Unreleased` in `CHANGELOG.md` (plain words, 1 line per change). A release
  turns that heading into `## <version> (<date>)`, matching the GitHub release.
- The Windows version is `AppInfo.Version` in `windows/src/Install.cs` (shown in the menu's About item): bump it with a release.
- A release follows `.claude/skills/release/SKILL.md`: the version lives in 6 places, and merging the version bump publishes it (never push the tag yourself).

## Rules

- `windows/src/WidgetStrip.cs` is the shared top strip, the same file as `shared/WidgetStrip.cs` in
  `Solarity-AI/pantheon-ai-weekly-usage-widgets` and in a third, private widget repo: change all 3 copies together, or not at all.
- Line endings come from `.gitattributes`: `.cs`, `.ps1` and `.cmd` are CRLF; `.sh`, `.js` and `.swift` are LF. Keep them.
- Do not run the installers or uninstallers (`*.cmd` at the root, `linux/install.sh`, `macos/install.sh`, the uninstall
  scripts): they install into the user's session.
- No new dependencies and no network calls in the widget.
- Data pages: a page whose list or table can grow past about 20 items ships with every data operation that fits its data: search, filters, sorting, grouping, paging or "show more", a count ("12 of 340"), bulk actions and filter state kept in the address; check this whenever such a page is built or changed.

## Shipping

- 1 issue per piece of work, then a branch `feat/<issue>-<slug>` or `fix/<issue>-<slug>`.
- Commit subjects `feat: … (#<issue>)` or `fix: … (#<issue>)`; the pull request body says `Fixes #<issue>`.
- Squash merge once CI is green.

## Work tracking

Every piece of this repo's work is a GitHub issue in this repo, and every issue lives in exactly 1 of its 2 projects; no other repo's work goes there.

- **[System Stats Widget · Product](https://github.com/orgs/Solarity-AI/projects/140)**: Epic → Feature → User Story → Task or Bug. **[System Stats Widget · Testing](https://github.com/orgs/Solarity-AI/projects/141)**: Test Plan → Test Suite → Test Case, and Test Plan → Test Run → Test Execution. Each project's README explains its fields and views.
- Type is the org issue type, and every title starts with it ("Bug - Login fails"; a job on Chariot adds it within 15 min). Priority, Severity, Effort, Start date and Target date are org issue fields; Status, Area, Worked by, Hours and Week are project fields.
- Code: `node ~/.local/bin/ai-ship.mjs` files the issue, branch and PR. Work outside the repo for this product (servers, cloud, configs) is still filed here as an issue and closed with what was done.
- Set Priority (Urgent, High, Medium, Low, Later) and a parent on every new issue; an issue with neither lands in the 📥 Inbox view.
