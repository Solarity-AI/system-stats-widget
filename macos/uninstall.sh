#!/bin/bash
# SPDX-FileCopyrightText: 2026 Solarity AI LLC <https://solarityai.com>
# SPDX-License-Identifier: LicenseRef-Solarity-AI-Use
# Stops HW Widget and removes the app, its login item and its settings.
# The hourly release check goes first, so it can't reinstall the app meanwhile: the repo's updater, else the copy
# install.sh left in its state folder. Nothing registered is fine.
updater="$(dirname "$0")/../widget-release-update.sh"
[ -f "$updater" ] || updater="${SOLARITY_WIDGET_UPDATE_HOME:-$HOME/Library/Application Support/Solarity/widget-updates}/hw-widget/widget-release-update.sh"
if [ -f "$updater" ]; then sh "$updater" --unregister --widget "HW Widget" >/dev/null 2>&1 || true; fi
# Unload the login agent first: otherwise launchd keeps the job loaded until the next logout.
launchctl bootout "gui/$(id -u)/ai.solarity.hw-widget" 2>/dev/null || true
pkill -x HWWidget 2>/dev/null || true
rm -rf "$HOME/Applications/HW Widget.app" "$HOME/Library/LaunchAgents/ai.solarity.hw-widget.plist" "$HOME/Library/Application Support/HW Widget"
echo $'\e[32m✅ HW Widget and its hourly release check removed.\e[0m'
