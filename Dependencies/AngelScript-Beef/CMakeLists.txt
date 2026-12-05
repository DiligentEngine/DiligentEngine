# AngelScript-Beef's native build.
#
# The vendored angelscript/ and add_on/ are left as the SDK ships them, but for one fix the SDK
# made in 2.39.0: in add_on/scriptstdstring/scriptstdstring.cpp, the guard around restoring the
# locale closed before the restore, so an Android build saw a variable only declared off Android.
#
# The SDK's own CMake project builds the library, and the C shim (angelscript_beef.cpp) plus the
# add-ons it needs (string, array, and the script builder for `[metadata]`) are a second static
# target beside it. Both archives go to dist/.
#
# Everything is registered with the generic calling convention, so AS_MAX_PORTABILITY, which
# the SDK turns on by itself under Emscripten, changes nothing for the host.

cmake_minimum_required(VERSION 3.16 FATAL_ERROR)

# The static CRT, as every other native dependency and the Beef link itself (libcmtd) use;
# the SDK's own project would otherwise pick the DLL runtime and the link refuses to mix
# them. Set before project() so the SDK subdirectory inherits it.
set(CMAKE_MSVC_RUNTIME_LIBRARY "MultiThreaded$<$<CONFIG:Debug>:Debug>")

project(angelscript_beef CXX C)

set(CMAKE_CXX_STANDARD 17)
set(CMAKE_POSITION_INDEPENDENT_CODE ON)
set(BUILD_SHARED_LIBS OFF CACHE BOOL "" FORCE)
set(AS_DISABLE_INSTALL ON CACHE BOOL "" FORCE)

add_subdirectory(angelscript/projects/cmake)

# STATIC by default, which is what the Beef binary, the NativeAOT player, wasm and Android all
# link. The editor's host is CoreCLR, which can only LOAD native code, so build-shared.sh and
# build-shared.ps1 pass SHARED. See PORT_STATUS decision 17.
#
# This is deliberately not BUILD_SHARED_LIBS: that reaches into a vendored subproject too, and an
# upstream built shared would give this dependency several libraries where it should have one.
set(DILIGENT_LIBRARY_TYPE STATIC CACHE STRING "STATIC to link into a binary, SHARED to load")

add_library(angelscript_beef ${DILIGENT_LIBRARY_TYPE}
  angelscript_beef.cpp
  add_on/scriptstdstring/scriptstdstring.cpp
  add_on/scriptstdstring/scriptstdstring_utils.cpp
  add_on/scriptarray/scriptarray.cpp
  add_on/scriptbuilder/scriptbuilder.cpp)
target_include_directories(angelscript_beef
  PUBLIC ${CMAKE_CURRENT_SOURCE_DIR}
  PRIVATE ${CMAKE_CURRENT_SOURCE_DIR}/angelscript/include)
target_link_libraries(angelscript_beef PUBLIC angelscript)

# A C API with no .def file, so CMake writes one from every symbol when this is built SHARED.
# Harmless for a STATIC build, which is why it is not behind a condition.
set_target_properties(angelscript_beef PROPERTIES WINDOWS_EXPORT_ALL_SYMBOLS ON)
