---
name: release
description: Prepare and publish a new HW Widget version (bump the version in every port, date the CHANGELOG, tag). Use when asked to release, cut, tag or bump the version.
---

# Release a new HW Widget version

A release is 1 pull request that bumps the version, then a tag on the merged commit. The tag starts
`.github/workflows/release.yml`, which runs `sh tools/verify.sh windows`, builds the download with `tools/package.ps1`
and publishes the GitHub release with the CHANGELOG section as its notes. Never run `gh release create` yourself.

## 1. Pick the version

Read the `## Unreleased` lines in `CHANGELOG.md` and the newest tag (`git tag --sort=-v:refname | head -1`):
a new feature bumps the minor version (1.5.0 → 1.6.0), fixes only bump the patch (1.5.0 → 1.5.1).

## 2. Bump it in every place (1 commit)

| File | Line to change |
| --- | --- |
| `windows/src/Install.cs` | `public const string Version = "<new>";` (`AppInfo.Version`, shown in the menu's About item) |
| `macos/Sources/Core.swift` | `let appVersion = "<new>"` |
| `linux/gnome-extension/hwwidget@solarity.ai/metadata.json` | `"version-name": "<new>"` and `"version"` + 1 |
| `CHANGELOG.md` | `## Unreleased` becomes `## <new> (<yyyy-mm-dd>)`; add a new empty `## Unreleased` above it |
| `tools/package.ps1` | the example heading in the comment above the CHANGELOG parser |
| `.github/ISSUE_TEMPLATE/bug.yml` | the example version in the version field's description |

`git grep -nF "<old version>" -- . ':!CHANGELOG.md'` must print nothing afterwards.

## 3. Check

- `powershell -NoProfile -ExecutionPolicy Bypass -File tools/package.ps1 -Version <new>`: fails when `AppInfo.Version`, the
  newest CHANGELOG heading and `<new>` differ; on success it prints `Packaged version <new> into ...` (writes the ignored `dist/`).
- `sh tools/verify.sh` (the full Windows run takes about 7 min: give the Bash call a 600000 ms timeout or run it in the
  background).

## 4. Ship

1. The pull request under AGENTS.md's Shipping rules (`feat: release <new> (#<issue>)`), squash merged once CI is green.
2. Then tag the merged commit and push only the tag: `git fetch origin && git tag v<new> origin/main && git push origin v<new>`.
3. Watch the Release workflow (`gh run list --workflow release.yml --limit 1`), then check the release has
   `hw-widget-windows.zip` and `SHA256SUMS.txt`: `gh release view v<new>`.

Installed widgets pick the new release up through their hourly release check (`windows/widget-release-update.ps1` on Windows,
`widget-release-update.sh` on Linux and macOS).
