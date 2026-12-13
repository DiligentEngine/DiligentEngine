cmake_minimum_required(VERSION 3.15)

project(harfbuzz LANGUAGES CXX)

# HarfBuzz from its own amalgamation, with no FreeType, glib, ICU, Graphite or platform
# shaper: its built-in Unicode data and OpenType shaping. The trim is in harfbuzz/README.md.
# STATIC by default, which is what the Beef binary, the NativeAOT player, wasm and Android all
# link. The editor's host is CoreCLR, which can only LOAD native code, so build-shared.sh and
# build-shared.ps1 pass SHARED. See PORT_STATUS decision 17.
#
# This is deliberately not BUILD_SHARED_LIBS: that reaches into a vendored subproject too, and an
# upstream built shared would give this dependency several libraries where it should have one.
set(DILIGENT_LIBRARY_TYPE STATIC CACHE STRING "STATIC to link into a binary, SHARED to load")

add_library(harfbuzz_static ${DILIGENT_LIBRARY_TYPE} harfbuzz/src/harfbuzz.cc)

target_include_directories(harfbuzz_static PUBLIC harfbuzz/src)

set(CMAKE_CXX_STANDARD 11)
set(CMAKE_CXX_STANDARD_REQUIRED ON)

# Static CRT on Windows, matching the other bindings: avoids needing ucrt.lib at link time.
set_property(TARGET harfbuzz_static PROPERTY
    MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>")

set_target_properties(harfbuzz_static PROPERTIES OUTPUT_NAME harfbuzz)

# A C API with no .def file, so CMake writes one from every symbol when this is built SHARED.
# Harmless for a STATIC build, which is why it is not behind a condition.
set_target_properties(harfbuzz_static PROPERTIES WINDOWS_EXPORT_ALL_SYMBOLS ON)
