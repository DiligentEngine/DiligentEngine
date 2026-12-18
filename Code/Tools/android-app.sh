#!/usr/bin/env bash
# Exports a game's Android app and, when asked, installs and runs it on the phone.
#
#   Usage:  Code/Tools/android-app.sh --game <project> [--preset <name>] [--install] [--run]
#                                     [--args "<flags>"]
#           e.g. Code/Tools/android-app.sh --game Data/SampleProjects/SkyHopper --run
#   Env:    SERIAL=<id>     the phone, when more than one is attached (adb -s)
#
# The export is the editor's: Diligent.Tools.Export runs the project's Android preset ("Android"
# unless --preset names another), which publishes the game's own player as libmain.so (NativeAOT for
# linux-bionic-arm64, the native libraries linked in), cooks the content with ASTC textures, and
# builds the app with the Gradle project the player's publish put beside it. The APK lands in
# Bin/android-app/<game>/. Needs ANDROID_HOME (or ~/Android/Sdk) with an NDK under its ndk/ (or
# ANDROID_NDK_HOME), a JDK 17 or later (JAVA_HOME) and the host's Diligent.Tools.Export built.
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
repo="$(cd "$here/../.." && pwd)"

install=0; run=0; game=""; preset="Android"; launch_args=""
while [[ $# -gt 0 ]]; do
  case "$1" in
    --install) install=1 ;;
    --run) install=1; run=1 ;;
    --game) game="$(cd "$2" && pwd)"; shift ;;
    --preset) preset="$2"; shift ;;
    --args) launch_args="$2"; shift ;;
    *) echo "android-app: unknown option $1" >&2; exit 2 ;;
  esac
  shift
done
[ -n "$game" ] || { sed -n '2,14p' "$0" >&2; exit 2; }

export ANDROID_HOME="${ANDROID_HOME:-$HOME/Android/Sdk}"
adb=("$ANDROID_HOME/platform-tools/adb")
[ -n "${SERIAL:-}" ] && adb+=(-s "$SERIAL")
exporter="$repo/Bin/bin/Diligent.Tools.Export/debug/Diligent.Tools.Export"
[ -x "$exporter" ] || { echo "android-app: build Diligent.Tools.Export first ($exporter)" >&2; exit 1; }

out="$repo/Bin/android-app/$(basename "$game")"
rm -rf "$out"
"$exporter" "$game" --preset "$preset" --out "$out"
apk="$(find "$out" -name '*.apk' | head -1)"
[ -n "$apk" ] || { echo "android-app: the export made no APK under $out" >&2; exit 1; }
echo "== $apk"

if [ "$install" = 1 ]; then
  "${adb[@]}" install -r "$apk"
fi
if [ "$run" = 1 ]; then
  aapt="$(ls -d "$ANDROID_HOME"/build-tools/*/aapt2 | tail -1)"
  package="$("$aapt" dump packagename "$apk")"
  "${adb[@]}" logcat -c
  "${adb[@]}" shell am start -n "$package/com.diligent.player.PlayerActivity" \
    ${launch_args:+--es args "\"$launch_args\""}
  echo "== started $package; its log is 'adb logcat -s Diligent SDL SDL/APP'"
fi
