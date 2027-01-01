cmake_minimum_required(VERSION 3.15)
project(zstd-c VERSION 1.6.0 LANGUAGES C)

# Static CRT on Windows, as the other bindings do: avoids needing ucrt.lib at link time.
set(CMAKE_MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>")

set(CMAKE_ARCHIVE_OUTPUT_DIRECTORY ${CMAKE_BINARY_DIR}/lib)

set(ZSTD_DIR ${CMAKE_CURRENT_SOURCE_DIR}/../zstd/lib)

# The library's common, compress and decompress sources, single threaded (PROVENANCE.md). No
# wrapper: zstd's interface is plain C over opaque contexts, so src/Zstd.cs binds it directly.
# STATIC by default, which is what the NativeAOT player, wasm and Android link. The editor's host
# is CoreCLR, which can only LOAD native code, so build-shared.sh and build-shared.ps1 pass SHARED.
set(DILIGENT_LIBRARY_TYPE STATIC CACHE STRING "STATIC to link into a binary, SHARED to load")

file(GLOB ZSTD_SOURCES ${ZSTD_DIR}/common/*.c ${ZSTD_DIR}/compress/*.c ${ZSTD_DIR}/decompress/*.c)

# The Huffman decoder's x86-64 assembly where the compiler takes GNU assembly; elsewhere the C loop.
set(ZSTD_ASSEMBLY OFF)
if(NOT MSVC AND NOT EMSCRIPTEN AND CMAKE_SYSTEM_PROCESSOR MATCHES "^(x86_64|AMD64|amd64)$")
    enable_language(ASM)
    list(APPEND ZSTD_SOURCES ${ZSTD_DIR}/decompress/huf_decompress_amd64.S)
    set(ZSTD_ASSEMBLY ON)
endif()

add_library(zstd-c ${DILIGENT_LIBRARY_TYPE} ${ZSTD_SOURCES})
target_include_directories(zstd-c PUBLIC ${ZSTD_DIR})
if(NOT ZSTD_ASSEMBLY)
    target_compile_definitions(zstd-c PRIVATE ZSTD_DISABLE_ASM)
endif()

# Linked into a binary, its symbols are hidden, so another zstd in the process (a graphics driver's,
# a browser runtime's) is never confused with this one. Loaded as a shared library it must export
# them, and a library loaded on its own cannot bind to another's.
if(DILIGENT_LIBRARY_TYPE STREQUAL "STATIC")
    # zstd.h and zstd_errors.h mark their API visibility("default"), which would win over the preset.
    target_compile_definitions(zstd-c PUBLIC ZSTDLIB_VISIBLE= ZSTDERRORLIB_VISIBLE=)
    set_target_properties(zstd-c PROPERTIES C_VISIBILITY_PRESET hidden)
endif()

# Position independent, since a consumer may end up in a shared object.
set_target_properties(zstd-c PROPERTIES POSITION_INDEPENDENT_CODE ON
                                        OUTPUT_NAME zstd-c)

# A C API with no .def file, so CMake writes one from every symbol when this is built SHARED.
set_target_properties(zstd-c PROPERTIES WINDOWS_EXPORT_ALL_SYMBOLS ON)
