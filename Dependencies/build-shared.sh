#!/usr/bin/env bash
# Builds each native binding as a SHARED library, for the host that cannot link an archive.
#
# The editor runs on CoreCLR, which loads native code and cannot link it, so every binding it
# calls has to exist as a .so or a .dll. The archives each binding's own build-native script
# already produces stay exactly as they are: the NativeAOT player links those directly through
# DirectPInvoke, and wasm and Android have no shared libraries at all. See PORT_STATUS decision
# 17.
#
# One shared library per dependency, named after the dependency, which is what a [LibraryImport]
# names. Where a binding wraps several archives (AngelScript over upstream angelscript, msdfgen-c
# over msdfgen-core, recastnavigation-c over five) the wrapper is the one shared library and the
# upstream goes inside it statically, the way joltc already bundles Jolt.
#
# The table below is the manifest: a dependency, the directory its CMake lives in, the target to
# build, the file that comes out, and any flags that dependency needs. The C# bindings name the
# same files, so this is the one place the set of native libraries is written down.
#
#   ./build-shared.sh                 every dependency, Release
#   ./build-shared.sh zlib-Beef       one of them
#   ./build-shared.sh --debug         Release and Debug both
#   ./build-shared.sh --clean         remove the shared build trees
#
# build-native.ps1 and build-native.sh are untouched and still build the archives. This script
# does not build for wasm or Android on purpose: neither platform has shared libraries.

set -euo pipefail
cd "$(dirname "$0")"

# dependency | cmake source dir | target | output base name | extra cmake flags
BINDINGS=(
  "AngelScript-Beef|.|angelscript_beef|angelscript_beef|"
  "astcenc-Beef|.|astcenc|astcenc|"
  "bc7enc-Beef|bc7enc-c|bc7enc-c|bc7enc-c|"
  "bcdec-Beef|bcdec-c|bcdec-c|bcdec-c|"
  "cgltf-Beef|.|cgltf_static|cgltf|"
  "cimgui-Beef|.|cimgui|cimgui|"
  "harfbuzz-Beef|.|harfbuzz_static|harfbuzz|"
  "mbedtls-Beef|mbedtls-c|mbedtls-c|mbedtls-c|"
  "meshoptimizer-Beef|.|meshoptimizer_static|meshoptimizer|"
  "miniaudio-Beef|.|miniaudio_static|miniaudio|"
  "msdfgen-Beef|msdfgen-c|msdfgen-c|msdfgen-c|"
  "recastnavigation-Beef|recastnavigation-c|recastnavigation-c|recastnavigation-c|-DBUILD_COMBINED=ON;-DBUILD_SHARED_LIBS=ON"
  "sheenbidi-Beef|.|sheenbidi_static|sheenbidi|"
  "stb_image-Beef|.|stb_image_static|stb_image|"
  "stb_truetype-Beef|.|stb_truetype_static|stb_truetype|"
  "ufbx-Beef|.|ufbx_static|ufbx|"
  "zlib-Beef|zlib-c|zlib-c|zlib-c|"
)

only=""
configs=("Release")
clean=0

for argument in "$@"; do
  case "$argument" in
    --debug) configs=("Release" "Debug") ;;
    --clean) clean=1 ;;
    -h|--help) sed -n '2,26p' "$0"; exit 0 ;;
    *) only="$argument" ;;
  esac
done

failed=()
built=0

for entry in "${BINDINGS[@]}"; do
  IFS='|' read -r dependency source target output flags <<< "$entry"

  if [ -n "$only" ] && [ "$only" != "$dependency" ]; then
    continue
  fi

  if [ ! -d "$dependency" ]; then
    echo "SKIP $dependency (no such directory)"
    continue
  fi

  if [ "$clean" = 1 ]; then
    rm -rf "$dependency/build-shared-release" "$dependency/build-shared-debug"
    echo "Cleaned $dependency"
    continue
  fi

  for config in "${configs[@]}"; do
    lower=$(echo "$config" | tr '[:upper:]' '[:lower:]')
    tree="$dependency/build-shared-$lower"
    distribution="$dependency/dist/$config-Linux64"

    echo
    echo "=== $dependency ($config, shared) ==="

    # The library type is OURS and not BUILD_SHARED_LIBS, deliberately: BUILD_SHARED_LIBS reaches
    # into a vendored subproject as well, and an upstream built shared would give this dependency
    # several libraries where it should have one.
    read -ra extra <<< "${flags//;/ }"
    cmake -S "$dependency/$source" -B "$tree" -G Ninja \
      -DCMAKE_BUILD_TYPE="$config" \
      -DDILIGENT_LIBRARY_TYPE=SHARED \
      -DCMAKE_POSITION_INDEPENDENT_CODE=ON \
      "${extra[@]+"${extra[@]}"}"

    if ! cmake --build "$tree" --target "$target"; then
      failed+=("$dependency ($config)")
      continue
    fi

    produced=$(find "$tree" -name "lib$output.so" -o -name "lib$output.so.*" | head -1)
    if [ -z "$produced" ]; then
      echo "BUILT but no lib$output.so found under $tree"
      failed+=("$dependency ($config, no output)")
      continue
    fi

    mkdir -p "$distribution"
    cp -f "$produced" "$distribution/lib$output.so"
    echo "Copied lib$output.so -> $distribution"
    built=$((built + 1))
  done
done

echo
if [ ${#failed[@]} -gt 0 ]; then
  echo "$built built, ${#failed[@]} failed:"
  for one in "${failed[@]}"; do echo "  $one"; done
  exit 1
fi

echo "$built shared libraries built."
