cmake_minimum_required(VERSION 3.15)
cmake_policy(SET CMP0091 NEW)
project(cimgui)

set(CMAKE_CXX_STANDARD 11)

# STATIC by default, which is what the Beef binary, the NativeAOT player, wasm and Android all
# link. The editor's host is CoreCLR, which can only LOAD native code, so build-shared.sh and
# build-shared.ps1 pass SHARED. See PORT_STATUS decision 17.
#
# This is deliberately not BUILD_SHARED_LIBS: that reaches into a vendored subproject too, and an
# upstream built shared would give this dependency several libraries where it should have one.
set(DILIGENT_LIBRARY_TYPE STATIC CACHE STRING "STATIC to link into a binary, SHARED to load")

add_library(cimgui ${DILIGENT_LIBRARY_TYPE}
    cimgui/cimgui.cpp
    cimgui/imgui/imgui.cpp
    cimgui/imgui/imgui_draw.cpp
    cimgui/imgui/imgui_demo.cpp
    cimgui/imgui/imgui_widgets.cpp
    cimgui/imgui/imgui_tables.cpp
)

target_include_directories(cimgui PUBLIC
    ${CMAKE_CURRENT_SOURCE_DIR}/cimgui
    ${CMAKE_CURRENT_SOURCE_DIR}/cimgui/imgui
)

# Static CRT (/MT for Release, /MTd for Debug)
set_property(TARGET cimgui PROPERTY
    MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>")

# Static library - no dllexport
target_compile_definitions(cimgui PUBLIC
    CIMGUI_NO_EXPORT
    IMGUI_DISABLE_OBSOLETE_FUNCTIONS=1
)

# cimconfig.h lives in cimgui/ dir, one level up from imgui/
add_definitions("-DIMGUI_USER_CONFIG=\"../cimconfig.h\"")

set_target_properties(cimgui PROPERTIES OUTPUT_NAME cimgui)

if(WIN32)
    target_link_libraries(cimgui imm32)
endif()

# A C API with no .def file, so CMake writes one from every symbol when this is built SHARED.
# Harmless for a STATIC build, which is why it is not behind a condition.
set_target_properties(cimgui PROPERTIES WINDOWS_EXPORT_ALL_SYMBOLS ON)
