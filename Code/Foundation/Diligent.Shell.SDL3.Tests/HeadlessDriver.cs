namespace Diligent.Shell.SDL3.Tests;

using System;
using System.Runtime.InteropServices;
using global::SDL3;

/// Forces SDL's headless video driver.
///
/// Without it these open a real window on whatever display is attached, which flashes on a
/// developer's screen and fails outright on a build machine that has none. Set BEFORE any
/// SDL_Init, which is why every fixture goes through here rather than constructing a shell
/// directly.
internal static unsafe class HeadlessDriver
{
    private static bool s_applied;

    public static void Apply()
    {
        if (s_applied)
        {
            return;
        }

        s_applied = true;

        // The ENVIRONMENT, not a hint: SDL reads the driver from the environment during
        // SDL_Init and a hint set beforehand does not reach that decision. Overwriting,
        // because a developer whose session already names a real driver would otherwise
        // still get a window.
        IntPtr name = Marshal.StringToCoTaskMemUTF8("SDL_VIDEODRIVER");
        IntPtr value = Marshal.StringToCoTaskMemUTF8("dummy");
        try
        {
            // Discarded by name: a failure here means the driver stays whatever the
            // session named, which the fixture's Usable check already copes with.
            _ = SDL.SDL_setenv_unsafe((byte*)name, (byte*)value, 1);
        }
        finally
        {
            Marshal.FreeCoTaskMem(name);
            Marshal.FreeCoTaskMem(value);
        }
    }
}
