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
# names. Where a binding wraps several archives (msdfgen-c over upstream msdfgen,
# over msdfgen-core, recastnavigation-c over five) the wrapper is the one shared library and the
# upstream goes inside it statically, the way joltc already bundles Jolt.
#
# The table below is the manifest: a dependency, the directory its CMake lives in, the target to
# build, the file that comes out, and any flags that dependency needs. The C# bindings name the
# same files, so this is the one place the set of native libraries is written down.
#
#   ./build-shared.sh                 every dependency, Release
#   ./build-shared.sh zlib-Net       one of them
#   ./build-shared.sh --debug         Release and Debug both
#   ./build-shared.sh --clean         remove the shared build trees
#
# build-native.ps1 and build-native.sh are untouched and still build the archives. This script
# does not build for wasm or Android on purpose: neither platform has shared libraries.

set -euo pipefail
cd "$(dirname "$0")"

# dependency | cmake source dir | target | output base name | extra cmake flags
BINDINGS=(
  "astcenc-Net|.|astcenc|astcenc|"
  "bc7enc-Net|bc7enc-c|bc7enc-c|bc7enc-c|"
  "bcdec-Net|bcdec-c|bcdec-c|bcdec-c|"
  "cgltf-Net|.|cgltf_static|cgltf|"
  "cimgui-Net|.|cimgui|cimgui|"
  "harfbuzz-Net|.|harfbuzz_static|harfbuzz|"
  "mbedtls-Net|mbedtls-c|mbedtls-c|mbedtls-c|"
  "meshoptimizer-Net|.|meshoptimizer_static|meshoptimizer|"
  "miniaudio-Net|.|miniaudio_static|miniaudio|"
  "msdfgen-Net|msdfgen-c|msdfgen-c|msdfgen-c|"
  "recastnavigation-Net|recastnavigation-c|recastnavigation-c|recastnavigation-c|-DBUILD_COMBINED=ON;-DBUILD_SHARED_LIBS=ON"
  "SDL3-Net|SDL|SDL3-shared|SDL3|-DSDL_SHARED=ON;-DSDL_STATIC=OFF;-DSDL_TEST_LIBRARY=OFF;-DSDL_TESTS=OFF;-DSDL_EXAMPLES=OFF;-DSDL_INSTALL=OFF"
  "sheenbidi-Net|.|sheenbidi_static|sheenbidi|"
  "stb_image-Net|.|stb_image_static|stb_image|"
  "stb_truetype-Net|.|stb_truetype_static|stb_truetype|"
  "ufbx-Net|.|ufbx_static|ufbx|"
  "zlib-Net|zlib-c|zlib-c|zlib-c|"
  "zstd-Net|zstd-c|zstd-c|zstd-c|"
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
