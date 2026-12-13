#!/usr/bin/env sh
# SPDX-FileCopyrightText: 2026 Solarity AI LLC <https://solarityai.com>
# SPDX-License-Identifier: LicenseRef-Solarity-AI-Use
# Runs copies of macos/install.sh and macos/uninstall.sh with a fake build.sh, fake pkill, open and launchctl and a
# temporary HOME, and checks the hourly release check: on after a good install, off after the uninstall, and a failing
# registration only a warning. Nothing is built, started or scheduled (SOLARITY_WIDGET_UPDATE_NO_TASK), so it also
# runs in Git Bash or on Linux: sh macos/tests/install-test.sh
set -u
here=$(cd "$(dirname "$0")/.." && pwd)
tmp=$(mktemp -d); fails=0; passes=0
trap 'rm -rf "$tmp"' EXIT
check() { if printf '%s' "$2" | grep -q "$3"; then echo "PASS $1"; passes=$((passes + 1)); else echo "FAIL $1"; printf '%s\n' "$2" | sed 's/^/    /'; fails=$((fails + 1)); fi; }

repo=$tmp/repo
mkdir -p "$repo/macos" "$tmp/bin" "$tmp/home"
cp "$here/install.sh" "$here/uninstall.sh" "$repo/macos/"
cp "$here/../widget-release-update.sh" "$here/../CHANGELOG.md" "$repo/"
for t in pkill open launchctl; do printf '#!/bin/sh\nexit 0\n' > "$tmp/bin/$t"; done
# build.sh makes an app whose binary passes (or, with FAKE_SELF_TEST=1, fails) its self-test.
cat > "$repo/macos/build.sh" <<'EOF'
#!/bin/sh
d="$(cd "$(dirname "$0")" && pwd)/build/HW Widget.app/Contents/MacOS"
mkdir -p "$d"
printf '#!/bin/sh\nexit %s\n' "${FAKE_SELF_TEST:-0}" > "$d/HWWidget"
chmod +x "$d/HWWidget"
EOF
chmod +x "$tmp/bin/"* "$repo/macos/"*.sh
export SOLARITY_WIDGET_UPDATE_NO_TASK=1 SOLARITY_WIDGET_UPDATE_HOME="$tmp/updates"
upd=$tmp/updates/hw-widget
want=$(sed -n 's/^## \([0-9][0-9]*\.[0-9][0-9]*\.[0-9][0-9]*\).*/\1/p' "$here/../CHANGELOG.md" | head -n 1)
run() { HOME=$tmp/home PATH="$tmp/bin:$PATH" bash "$1" 2>&1; }

out=$(run "$repo/macos/install.sh"); rc=$?
check "a good install succeeds" "$rc" "^0$"
check "a good install turns on the hourly release check" "$out" "Hourly release check is on"
check "the release check records the CHANGELOG version $want" "$(cat "$upd/config" 2>/dev/null)" "^version=$want$"
check "the release check reinstalls with macos/install.sh" "$(cat "$upd/config" 2>/dev/null)" "^installer=macos/install.sh$"

: > "$tmp/not-a-folder"
out=$(export SOLARITY_WIDGET_UPDATE_HOME="$tmp/not-a-folder/updates"; run "$repo/macos/install.sh"); rc=$?
check "a failing release check registration is a warning" "$out" "⚠ The hourly release check could not be turned on"
check "a failing release check registration never fails the install" "$rc" "^0$"

out=$(run "$repo/macos/uninstall.sh")
check "uninstall turns the hourly release check off" "$([ -d "$upd" ] && echo kept || echo gone)" "^gone$"
out=$(run "$repo/macos/uninstall.sh"); rc=$?
check "uninstall with nothing registered is fine" "$rc $out" "^0 .*removed"

rm -rf "$tmp/updates"
out=$(export FAKE_SELF_TEST=1; run "$repo/macos/install.sh"); rc=$?
check "an install that fails its self-test fails" "$rc" "^1$"
check "an install that fails its self-test turns on no release check" "$([ -e "$upd/config" ] && echo registered || echo none)" "^none$"

# An uninstall script without the repo's updater next to it uses the copy in the state folder.
run "$repo/macos/install.sh" >/dev/null
mkdir -p "$tmp/alone/macos"; cp "$repo/macos/uninstall.sh" "$tmp/alone/macos/"
had=$([ -f "$upd/widget-release-update.sh" ] && echo yes || echo no)
run "$tmp/alone/macos/uninstall.sh" >/dev/null
check "uninstall without the repo's updater uses the state folder's copy" "$had $([ -d "$upd" ] && echo kept || echo gone)" "^yes gone$"

echo "$passes passed, $fails failed"
[ "$fails" -eq 0 ]
