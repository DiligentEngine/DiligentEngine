cmake_minimum_required(VERSION 3.15)

project(miniaudio)

# Two translation units: the vendored implementation, and the handle surface the Beef
# binding calls. stb_vorbis is vendored here, under stb_vorbis/, and compiled into THIS lib
# for miniaudio's Ogg backend; nothing else in the tree links it.
# STATIC by default, which is what the Beef binary, the NativeAOT player, wasm and Android all
# link. The editor's host is CoreCLR, which can only LOAD native code, so build-shared.sh and
# build-shared.ps1 pass SHARED. See PORT_STATUS decision 17.
#
# This is deliberately not BUILD_SHARED_LIBS: that reaches into a vendored subproject too, and an
# upstream built shared would give this dependency several libraries where it should have one.
set(DILIGENT_LIBRARY_TYPE STATIC CACHE STRING "STATIC to link into a binary, SHARED to load")

add_library(miniaudio_static ${DILIGENT_LIBRARY_TYPE} miniaudio_stub.c miniaudio_beef.c)

set_property(TARGET miniaudio_static PROPERTY
    MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>")

set_source_files_properties(miniaudio_stub.c PROPERTIES LANGUAGE C)
set_source_files_properties(miniaudio_beef.c PROPERTIES LANGUAGE C)

target_include_directories(miniaudio_static PRIVATE
    ${CMAKE_CURRENT_SOURCE_DIR}
    ${CMAKE_CURRENT_SOURCE_DIR}/stb_vorbis)

set(CMAKE_C_STANDARD 11)
set(CMAKE_BUILD_TYPE RelWithDebInfo)

if(UNIX AND NOT APPLE)
    find_package(Threads REQUIRED)
    target_link_libraries(miniaudio_static PUBLIC Threads::Threads ${CMAKE_DL_LIBS} m)
endif()

set_target_properties(miniaudio_static PROPERTIES OUTPUT_NAME miniaudio)

# A C API with no .def file, so CMake writes one from every symbol when this is built SHARED.
# Harmless for a STATIC build, which is why it is not behind a condition.
set_target_properties(miniaudio_static PROPERTIES WINDOWS_EXPORT_ALL_SYMBOLS ON)
