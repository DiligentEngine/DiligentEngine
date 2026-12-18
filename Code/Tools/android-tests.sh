#!/usr/bin/env bash
# Runs the engine's test suites on an Android phone over adb.
#
#   Code/Tools/android-tests.sh [Suite ...] [--filter <name part>] [--no-build]
#           e.g. Code/Tools/android-tests.sh Diligent.VFS.Tests --filter Mount
#   Env:    SERIAL=<id>     the phone, when more than one is attached (adb -s)
#           DATA=0          skip pushing Data/
#
# A phone has no .NET runtime to load assemblies into, so each suite is published for
# linux-bionic-arm64 compiled ahead of time, as the Android player is: one executable, xunit's own
# runner linked in (Code/Directory.Build.props and .targets say what a phone's build takes). It is
# pushed to /data/local/tmp/diligent-tests and run there, from that folder, where the data root's
# walk from the working directory finds the engine's data (Data/.dataroot, Engine, Tests, Samples,
# Editor; not the sample projects) and the official plugins' packages beside it. With no suite
# named, the default list below runs. A filter runs only the test methods whose name contains it.
#
# xunit names each test by hashing it with the platform's SHA-256, which on this runtime is
# OpenSSL's, and a phone has none (its libssl is BoringSSL, which .NET cannot use): a suite aborts
# before its first test. So the runs get an OpenSSL of their own, built here once with the NDK from
# openssl.org's source (checked against its published digest) into Bin/android-tests/openssl, and
# pushed beside the suites. Only the suites load it; a game never ships one, so a run of a real
# game on the phone stays the check that the engine reaches no OpenSSL.
#
# Needs ANDROID_NDK_HOME (or an NDK under ANDROID_HOME's ndk/) and ANDROID_HOME (or ~/Android/Sdk);
# the first run needs the network, perl and make.
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
repo="$(cd "$here/../.." && pwd)"
remote="/data/local/tmp/diligent-tests"

# The suites that run on a phone when none is named: the foundation a game's player stands on.
default_suites=(
  Diligent.Core.Tests
  Diligent.Json.Tests
  Diligent.Messaging.Tests
  Diligent.VFS.Tests
  Diligent.VFS.Zip.Tests
  Diligent.Content.Tests
  Diligent.Scenes.Tests
)

suites=(); filter=""; build=1
while [[ $# -gt 0 ]]; do
  case "$1" in
    --filter) filter="$2"; shift ;;
    --no-build) build=0 ;;
    -*) echo "android-tests: unknown option $1" >&2; exit 2 ;;
    *) suites+=("$1") ;;
  esac
  shift
done
[[ ${#suites[@]} -eq 0 ]] && suites=("${default_suites[@]}")

export ANDROID_HOME="${ANDROID_HOME:-$HOME/Android/Sdk}"
if [[ -z "${ANDROID_NDK_HOME:-}" ]]; then
  ANDROID_NDK_HOME="$(find "$ANDROID_HOME/ndk" -mindepth 1 -maxdepth 1 -type d 2>/dev/null | sort | tail -1)"
fi
export ANDROID_NDK_HOME
[[ -d "$ANDROID_NDK_HOME/toolchains" ]] || { echo "android-tests: set ANDROID_NDK_HOME to the Android NDK" >&2; exit 2; }
adb=("$ANDROID_HOME/platform-tools/adb")
[[ -n "${SERIAL:-}" ]] && adb+=(-s "$SERIAL")
[[ "$("${adb[@]}" get-state 2>/dev/null || true)" == "device" ]] || { echo "android-tests: no phone attached (adb devices)" >&2; exit 2; }

staged="$repo/Bin/android-tests"
mkdir -p "$staged"

# OpenSSL for the suites (see above): the 3.5 long-term release, for API 33, the app's floor.
openssl_version="3.5.10"
openssl_sha256="809c73022dfbda5dc7c6c6908cb838d59cbbace61c02f4e6b5cbf0b3c456ca03"
openssl="$staged/openssl"
if [[ ! -f "$openssl/libssl.so" || ! -f "$openssl/libcrypto.so" ]]; then
  echo "== building OpenSSL $openssl_version for the phone"
  source_dir="$staged/openssl-source"
  rm -rf "$source_dir" && mkdir -p "$source_dir"
  tarball="$source_dir/openssl-$openssl_version.tar.gz"
  curl -fsSL -o "$tarball" \
    "https://github.com/openssl/openssl/releases/download/openssl-$openssl_version/openssl-$openssl_version.tar.gz"
  echo "$openssl_sha256  $tarball" | sha256sum -c --quiet - \
    || { echo "android-tests: OpenSSL's source does not match its published digest" >&2; exit 1; }
  tar -xzf "$tarball" -C "$source_dir"
  (
    cd "$source_dir/openssl-$openssl_version"
    export ANDROID_NDK_ROOT="$ANDROID_NDK_HOME"
    export PATH="$ANDROID_NDK_HOME/toolchains/llvm/prebuilt/linux-x86_64/bin:$PATH"
    ./Configure android-arm64 -D__ANDROID_API__=33 shared no-tests no-docs > "$staged/openssl.build.log" 2>&1
    make -j4 build_libs >> "$staged/openssl.build.log" 2>&1
  ) || { echo "android-tests: OpenSSL did not build (see $staged/openssl.build.log)" >&2; exit 1; }
  mkdir -p "$openssl"
  cp "$source_dir/openssl-$openssl_version/libssl.so" "$source_dir/openssl-$openssl_version/libcrypto.so" "$openssl/"
  rm -rf "$source_dir"
fi

"${adb[@]}" shell mkdir -p "$remote/openssl"
"${adb[@]}" push --sync "$openssl/libssl.so" "$openssl/libcrypto.so" "$remote/openssl/" > /dev/null 2>&1
if [[ "${DATA:-1}" != "0" ]]; then
  "${adb[@]}" shell mkdir -p "$remote/Data"
  for part in .dataroot Engine Tests Samples Editor; do
    "${adb[@]}" push --sync "$repo/Data/$part" "$remote/Data/" > /dev/null 2>&1
  done
  # The official plugins' data files live in their packages beside Data/, as in the checkout:
  # each package's Data/ and manifest.
  for package in "$repo"/Code/Plugins/*/; do
    [[ -d "$package/Data" ]] || continue
    name=$(basename "$package")
    "${adb[@]}" shell mkdir -p "$remote/Code/Plugins/$name" > /dev/null
    "${adb[@]}" push --sync "$package/Data" "$package/Plugin.xml" "$remote/Code/Plugins/$name/" > /dev/null 2>&1
  done
fi

failed=()
for suite in "${suites[@]}"; do
  out="$staged/$suite"
  if [[ "$build" == 1 ]]; then
    project="$(find "$repo/Code" "$repo/Dependencies" -name "$suite.csproj" | head -1)"
    [[ -n "$project" ]] || { echo "== $suite: no such suite" >&2; failed+=("$suite"); continue; }
    echo "== building $suite"
    rm -rf "$out"
    if ! dotnet publish "$project" -r linux-bionic-arm64 -c Release -m:4 -o "$out" > "$staged/$suite.build.log" 2>&1; then
      echo "== $suite: not built (see $staged/$suite.build.log)" >&2
      failed+=("$suite")
      continue
    fi
  fi
  [[ -x "$out/$suite" ]] || { echo "== $suite: not built" >&2; failed+=("$suite"); continue; }
  "${adb[@]}" push --sync "$out/$suite" "$out/xunit.runner.json" "$remote/" > /dev/null 2>&1
  echo "== $suite"
  args="-noColor"
  [[ -n "$filter" ]] && args="$args -method '*$filter*'"
  if ! "${adb[@]}" shell "cd $remote && LD_LIBRARY_PATH=$remote/openssl ./$suite $args"; then
    failed+=("$suite")
  fi
done

echo
if [[ ${#failed[@]} -eq 0 ]]; then
  echo "all ${#suites[@]} suite(s) passed"
else
  echo "${#failed[@]} of ${#suites[@]} suite(s) failed: ${failed[*]}"
  exit 1
fi
