// Generated from SDL3's SDL_power.h by generate.py. Do not edit: edit the generator.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace SDL3;

/*
 * The basic state for the system's power supply.
 *
 * These are results returned by SDL_GetPowerInfo().
 *
 * \since This enum is available since SDL 3.2.0.
 */
public enum SDL_PowerState
{
    SDL_POWERSTATE_ERROR = -1,  /* -1 */
    SDL_POWERSTATE_UNKNOWN = 0,
    SDL_POWERSTATE_ON_BATTERY = 1,
    SDL_POWERSTATE_NO_BATTERY = 2,
    SDL_POWERSTATE_CHARGING = 3,
    SDL_POWERSTATE_CHARGED = 4,
}

public static unsafe partial class SDL
{
    /*
     * Get the current power supply details.
     *
     * You should never take a battery status as absolute truth. Batteries
     * (especially failing batteries) are delicate hardware, and the values
     * reported here are best estimates based on what that hardware reports. It's
     * not uncommon for older batteries to lose stored power much faster than it
     * reports, or completely drain when reporting it has 20 percent left, etc.
     *
     * Battery status can change at any time; if you are concerned with power
     * state, you should call this function frequently, and perhaps ignore changes
     * until they seem to be stable for a few seconds.
     *
     * It's possible a platform can only report battery percentage or time left
     * but not both.
     *
     * On some platforms, retrieving power supply details might be expensive. If
     * you want to display continuous status you could call this function every
     * minute or so.
     *
     * \param seconds a pointer filled in with the seconds of battery life left,
     *                or NULL to ignore. This will be filled in with -1 if we
     *                can't determine a value or there is no battery.
     * \param percent a pointer filled in with the percentage of battery life
     *                left, between 0 and 100, or NULL to ignore. This will be
     *                filled in with -1 when we can't determine a value or there
     *                is no battery.
     * \returns the current battery state or `SDL_POWERSTATE_ERROR` on failure;
     *          call SDL_GetError() for more information.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_PowerState SDL_GetPowerInfo(int* seconds, int* percent);
}
