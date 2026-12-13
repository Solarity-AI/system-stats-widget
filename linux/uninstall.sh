#!/usr/bin/env sh
# SPDX-FileCopyrightText: 2026 Solarity AI LLC <https://solarityai.com>
# SPDX-License-Identifier: LicenseRef-Solarity-AI-Use
# Disables and removes the HW Widget GNOME Shell extension and its settings.
uuid=hwwidget@solarity.ai
# The hourly release check goes first, so it can't reinstall the widget meanwhile: the repo's updater, else the copy
# install.sh left in its state folder. Nothing registered is fine.
updater="$(dirname "$0")/../widget-release-update.sh"
[ -f "$updater" ] || updater="${SOLARITY_WIDGET_UPDATE_HOME:-${XDG_STATE_HOME:-$HOME/.local/state}/solarity/widget-updates}/hw-widget/widget-release-update.sh"
if [ -f "$updater" ]; then sh "$updater" --unregister --widget "HW Widget" >/dev/null 2>&1 || true; fi
gnome-extensions disable "$uuid" 2>/dev/null || true
# install.sh may have added the uuid to the enabled list itself (when GNOME couldn't enable it yet): take it out.
list=$(gsettings get org.gnome.shell enabled-extensions 2>/dev/null || true)
case "$list" in
  *"'$uuid'"*)
    new=$(printf '%s' "$list" | sed "s/'hwwidget@solarity\.ai'//; s/\[, */[/; s/, *, */, /; s/, *\]/]/")
    [ "$new" = "[]" ] && new="@as []"
    gsettings set org.gnome.shell enabled-extensions "$new" 2>/dev/null || true ;;
esac
rm -rf "${XDG_DATA_HOME:-$HOME/.local/share}/gnome-shell/extensions/$uuid" "${XDG_CONFIG_HOME:-$HOME/.config}/hwwidget"
printf '\033[32m✅ HW Widget and its hourly release check removed.\033[0m\n'
