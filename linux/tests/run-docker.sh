#!/usr/bin/env sh
# SPDX-FileCopyrightText: 2026 Solarity AI LLC <https://solarityai.com>
# SPDX-License-Identifier: LicenseRef-Solarity-AI-Use
# Runs the Linux tests in Docker (no GNOME needed) on 2 GJS versions: Debian trixie (GNOME 45+) and
# Ubuntu 22.04 (GNOME 42), then the shared release updater's test (widget-release-update-test.sh) on their sh (dash).
# PNG renders land in linux/tests/out/. The repo root is mounted too (/repo): install.sh registers the root's
# widget-release-update.sh with the root's CHANGELOG.md version.
set -eu
here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../.." && pwd)
# Git Bash on Windows: hand Docker C:/... paths and stop MSYS from rewriting /src.
if command -v cygpath >/dev/null 2>&1; then here=$(cygpath -m "$here"); root=$(cygpath -m "$root"); export MSYS_NO_PATHCONV=1; fi
for base in debian:trixie-slim ubuntu:22.04; do
  tag=hwwidget-linux-test:$(echo "$base" | tr ':' '-')
  echo "== $base"
  docker build -q --build-arg BASE="$base" -t "$tag" "$here" >/dev/null
  docker run --rm -v "$here/..:/src" -v "$root:/repo" "$tag" sh -c 'gjs -m /src/tests/run.js /src/tests/out && gjs /src/tests/legacy-test.js && sh /repo/linux/tests/install-test.sh && sh /repo/linux/tests/widget-release-update-test.sh /repo/widget-release-update.sh'
done
