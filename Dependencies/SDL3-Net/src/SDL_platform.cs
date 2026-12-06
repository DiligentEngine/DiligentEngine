// Generated from SDL3's SDL_platform.h by generate.py. Do not edit: edit the generator.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace SDL3;


public static unsafe partial class SDL
{
    /*
     * Get the name of the platform.
     *
     * Here are the names returned for some (but not all) supported platforms:
     *
     * - "Windows"
     * - "macOS"
     * - "Linux"
     * - "iOS"
     * - "Android"
     *
     * \returns the name of the platform. If the correct platform name is not
     *          available, returns a string beginning with the text "Unknown".
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial byte* SDL_GetPlatform();
}
