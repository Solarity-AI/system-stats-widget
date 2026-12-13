#!/usr/bin/env sh
# SPDX-FileCopyrightText: 2026 Solarity AI LLC <https://solarityai.com>
# SPDX-License-Identifier: LicenseRef-Solarity-AI-Use
# The repo's 1 verify command: sh tools/verify.sh [privacy|windows|windows-core|linux|macos|macos-core ...]
# With no argument it runs every platform check this machine can run; CI calls it with 1 platform per job.
#   privacy       tools/privacy-check.sh: no tokens, user folders or private names in tracked files (runs anywhere)
#   windows       windows/tests/run.ps1: build, --selftest, widget-release-update-test.ps1, scripts-test.ps1 (needs Windows)
#   windows-core  windows/tests/run.ps1 -SkipScripts: build and --selftest only, the fast loop for windows/src (needs Windows)
#   linux         linux/tests/run-docker.sh: GNOME extension and install tests, then the release updater's test, in Docker
#   macos-core    macos/tests/build-test.sh (macos/build.sh's target, fake tools), the macOS install tests, then
#                 macos/tests/run-docker.sh: the shared Swift core's self-test in Docker
#   macos         the macOS install tests, then macos/build.sh, the app's --self-test and a 6 s live probe (needs a Mac)
# The macOS install tests: macos/tests/install-test.sh (install.sh and uninstall.sh with fake tools) and
# linux/tests/widget-release-update-test.sh on the root widget-release-update.sh (the hourly release check, any OS).
# Prints PASS, FAIL or SKIP per platform and exits non-zero when any check fails.
# The passing checks' own "PASS <name>" lines are counted, not printed (a Windows run has about 330 of them), so the
# output shows only failures, warnings and totals; VERIFY_VERBOSE=1 prints every line.
set -u
root=$(cd "$(dirname "$0")/.." && pwd)
cd "$root" || exit 1
os=$(uname -s)
is_windows() { case "$os" in MINGW*|MSYS*|CYGWIN*) return 0;; *) return 1;; esac; }
# A Docker Desktop that is installed but not answering makes `docker info` wait forever: give it 15 s where a timeout
# command exists (macOS has none by default). The answer is kept, so the probe runs at most once.
docker_state=
has_docker() {
  if [ -z "$docker_state" ]; then
    docker_state=no
    if command -v docker >/dev/null 2>&1; then
      if command -v timeout >/dev/null 2>&1; then
        timeout 15 docker info >/dev/null 2>&1 && docker_state=yes
      else
        docker info >/dev/null 2>&1 && docker_state=yes
      fi
    fi
  fi
  [ "$docker_state" = yes ]
}
no_docker="Docker not found or not answering within 15 s"
if [ $# -eq 0 ]; then
  set -- privacy
  if is_windows; then set -- "$@" windows; else echo "SKIP windows (needs Windows)"; fi
  if [ "$os" = Darwin ]; then set -- "$@" macos; else echo "SKIP macos (needs a Mac)"; fi
  if has_docker; then set -- "$@" linux macos-core; else echo "SKIP linux, macos-core ($no_docker)"; fi
fi
macos_install_tests() {
  sh macos/tests/install-test.sh && sh linux/tests/widget-release-update-test.sh widget-release-update.sh
}
run_platform() {
  case "$1" in
    privacy) sh tools/privacy-check.sh ;;
    windows) powershell -NoProfile -ExecutionPolicy Bypass -File windows/tests/run.ps1 ;;
    windows-core) powershell -NoProfile -ExecutionPolicy Bypass -File windows/tests/run.ps1 -SkipScripts ;;
    linux) if has_docker; then sh linux/tests/run-docker.sh; else echo "$no_docker"; false; fi ;;
    macos-core) sh macos/tests/build-test.sh && macos_install_tests || return 1
      if has_docker; then sh macos/tests/run-docker.sh; else echo "$no_docker"; false; fi ;;
    macos)
      bin="macos/build/HW Widget.app/Contents/MacOS/HWWidget"
      macos_install_tests && ./macos/build.sh && "$bin" --self-test && "$bin" --probe 6 ;;
    *) echo "unknown platform: $1"; false ;;
  esac
}
fails=0
for p in "$@"; do
  echo "== $p"
  if [ "${VERIFY_VERBOSE:-0}" = 1 ]; then
    run_platform "$p"; rc=$?
  else
    # sh has no pipefail: the platform's exit code goes through a temp file, and awk (unlike grep -v) exits 0 even
    # when it drops every line.
    rc_file=$(mktemp) || exit 1
    { run_platform "$p" 2>&1; echo $? > "$rc_file"; } |
      awk '/^PASS /{n++; next} {print; fflush()} END{if (n) printf "(%d passing checks not shown: VERIFY_VERBOSE=1 shows them)\n", n}'
    rc=$(cat "$rc_file"); rm -f "$rc_file"
    [ -n "$rc" ] || rc=1
  fi
  if [ "$rc" -eq 0 ]; then echo "PASS $p"; else echo "FAIL $p"; fails=$((fails + 1)); fi
done
[ "$fails" -eq 0 ]
