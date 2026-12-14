cmake_minimum_required(VERSION 3.15)

project(stb_truetype)

# STATIC by default, which is what the Beef binary, the NativeAOT player, wasm and Android all
# link. The editor's host is CoreCLR, which can only LOAD native code, so build-shared.sh and
# build-shared.ps1 pass SHARED. See PORT_STATUS decision 17.
#
# This is deliberately not BUILD_SHARED_LIBS: that reaches into a vendored subproject too, and an
# upstream built shared would give this dependency several libraries where it should have one.
set(DILIGENT_LIBRARY_TYPE STATIC CACHE STRING "STATIC to link into a binary, SHARED to load")

add_library(stb_truetype_static ${DILIGENT_LIBRARY_TYPE} stb_truetype_stub.c)

# Its maths comes from libm, which on Linux is a library of its own. An archive can leave those
# symbols for whoever links last, and the Beef binary supplied them; a shared library has no
# later link, so it names libm itself. PRIVATE, because nothing a consumer writes needs it.
if(UNIX AND NOT APPLE AND NOT EMSCRIPTEN)
    target_link_libraries(stb_truetype_static PRIVATE m)
endif()

set_property(TARGET stb_truetype_static PROPERTY
    MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>")

set_source_files_properties(stb_truetype_stub.c PROPERTIES LANGUAGE C)

set(CMAKE_C_STANDARD 11)
set(CMAKE_BUILD_TYPE RelWithDebInfo)

set_target_properties(stb_truetype_static PROPERTIES OUTPUT_NAME stb_truetype)

# A C API with no .def file, so CMake writes one from every symbol when this is built SHARED.
# Harmless for a STATIC build, which is why it is not behind a condition.
set_target_properties(stb_truetype_static PROPERTIES WINDOWS_EXPORT_ALL_SYMBOLS ON)
