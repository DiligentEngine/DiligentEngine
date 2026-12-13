cmake_minimum_required(VERSION 3.15)

project(meshoptimizer LANGUAGES CXX)

# The vendored subset only: index and vertex optimisation, simplification, and the
# analyzers. No codecs, clusterizer, meshlets or stripifier. A binding must declare only
# what these translation units define, or the first call to anything else is a link error.
# STATIC by default, which is what the Beef binary, the NativeAOT player, wasm and Android all
# link. The editor's host is CoreCLR, which can only LOAD native code, so build-shared.sh and
# build-shared.ps1 pass SHARED. See PORT_STATUS decision 17.
#
# This is deliberately not BUILD_SHARED_LIBS: that reaches into a vendored subproject too, and an
# upstream built shared would give this dependency several libraries where it should have one.
set(DILIGENT_LIBRARY_TYPE STATIC CACHE STRING "STATIC to link into a binary, SHARED to load")

add_library(meshoptimizer_static ${DILIGENT_LIBRARY_TYPE}
    meshoptimizer/allocator.cpp
    meshoptimizer/indexgenerator.cpp
    meshoptimizer/indexanalyzer.cpp
    meshoptimizer/rasterizer.cpp
    meshoptimizer/vcacheoptimizer.cpp
    meshoptimizer/overdrawoptimizer.cpp
    meshoptimizer/vfetchoptimizer.cpp
    meshoptimizer/simplifier.cpp)

target_include_directories(meshoptimizer_static PUBLIC meshoptimizer)

set(CMAKE_CXX_STANDARD 11)
set(CMAKE_CXX_STANDARD_REQUIRED ON)

# Static CRT on Windows, matching the other bindings: avoids needing ucrt.lib at link time.
set_property(TARGET meshoptimizer_static PROPERTY
    MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>")

set_target_properties(meshoptimizer_static PROPERTIES OUTPUT_NAME meshoptimizer)

# A C API with no .def file, so CMake writes one from every symbol when this is built SHARED.
# Harmless for a STATIC build, which is why it is not behind a condition.
set_target_properties(meshoptimizer_static PROPERTIES WINDOWS_EXPORT_ALL_SYMBOLS ON)
