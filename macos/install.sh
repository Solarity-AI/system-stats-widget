#!/bin/bash
# SPDX-FileCopyrightText: 2026 Solarity AI LLC <https://solarityai.com>
# SPDX-License-Identifier: LicenseRef-Solarity-AI-Use
# Builds HW Widget, copies it to ~/Applications, turns on Open at Login and starts it.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
green=$'\e[32m'; yellow=$'\e[33m'; red=$'\e[31m'; off=$'\e[0m'
"$here/build.sh"
"$here/build/HW Widget.app/Contents/MacOS/HWWidget" --self-test >/dev/null || { echo "${red}❌ self-test failed${off}"; exit 1; }
pkill -x HWWidget 2>/dev/null || true
mkdir -p "$HOME/Applications"
rm -rf "$HOME/Applications/HW Widget.app"
cp -R "$here/build/HW Widget.app" "$HOME/Applications/"
app="$HOME/Applications/HW Widget.app/Contents/MacOS/HWWidget"
plist="$HOME/Library/LaunchAgents/ai.solarity.hw-widget.plist"
mkdir -p "$(dirname "$plist")"
cat > "$plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
  <key>Label</key><string>ai.solarity.hw-widget</string>
  <key>ProgramArguments</key><array><string>${app}</string></array>
  <key>RunAtLoad</key><true/>
  <key>ProcessType</key><string>Interactive</string>
</dict></plist>
PLIST
open "$HOME/Applications/HW Widget.app"
echo "${green}✅ HW Widget installed in ~/Applications and starts at login. Look for the pill in the menu bar.${off}"

# The hourly release check (widget-release-update.sh at the repo root, the same file in every Solarity widget repo):
# a newer GitHub release installs by itself. Only a good install gets here, and a failure never fails the install.
updater="$here/../widget-release-update.sh"
upd_dir="${SOLARITY_WIDGET_UPDATE_HOME:-$HOME/Library/Application Support/Solarity/widget-updates}/hw-widget"
if [ ! -f "$updater" ]; then
  echo "${yellow}⚠ The hourly release check is off: widget-release-update.sh is missing next to macos/. HW Widget works; run this installer again to update it.${off}"
elif reg=$(sh "$updater" --register --widget "HW Widget" --repo Solarity-AI/system-stats-widget --installer macos/install.sh --source-dir "$(cd "$here/.." && pwd)" 2>&1); then
  echo "${green}✅ Hourly release check is on: a newer release installs by itself. Log: $upd_dir/update.log${off}"
else
  echo "${yellow}⚠ The hourly release check could not be turned on: $(printf '%s' "$reg" | tail -n 1). HW Widget works; run this installer again to update it.${off}"
fi
