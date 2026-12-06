// Generated from SDL3's SDL_timer.h by generate.py. Do not edit: edit the generator.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace SDL3;


public static unsafe partial class SDL
{
    public const int SDL_MS_PER_SECOND = 1000;  /* 1000 */

    public const int SDL_US_PER_SECOND = 1000000;  /* 1000000 */

    public const long SDL_NS_PER_SECOND = 1000000000;  /* 1000000000LL */

    public const int SDL_NS_PER_MS = 1000000;  /* 1000000 */

    public const int SDL_NS_PER_US = 1000;  /* 1000 */

    /*
     * Get the number of milliseconds that have elapsed since the SDL library
     * initialization.
     *
     * \returns an unsigned 64‑bit integer that represents the number of
     *          milliseconds that have elapsed since the SDL library was
     *          initialized (typically via a call to SDL_Init).
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetTicksNS
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial ulong SDL_GetTicks();

    /*
     * Get the number of nanoseconds since SDL library initialization.
     *
     * \returns an unsigned 64-bit value representing the number of nanoseconds
     *          since the SDL library initialized.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial ulong SDL_GetTicksNS();

    /*
     * Get the current value of the high resolution counter.
     *
     * This function is typically used for profiling.
     *
     * The counter values are only meaningful relative to each other. Differences
     * between values can be converted to times by using
     * SDL_GetPerformanceFrequency().
     *
     * \returns the current counter value.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetPerformanceFrequency
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial ulong SDL_GetPerformanceCounter();

    /*
     * Get the count per second of the high resolution counter.
     *
     * \returns a platform-specific count per second.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_GetPerformanceCounter
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial ulong SDL_GetPerformanceFrequency();

    /*
     * Wait a specified number of milliseconds before returning.
     *
     * This function waits a specified number of milliseconds before returning. It
     * waits at least the specified time, but possibly longer due to OS
     * scheduling.
     *
     * \param ms the number of milliseconds to delay.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_DelayNS
     * \sa SDL_DelayPrecise
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_Delay(uint ms);

    /*
     * Wait a specified number of nanoseconds before returning.
     *
     * This function waits a specified number of nanoseconds before returning. It
     * waits at least the specified time, but possibly longer due to OS
     * scheduling.
     *
     * \param ns the number of nanoseconds to delay.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_Delay
     * \sa SDL_DelayPrecise
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_DelayNS(ulong ns);

    /*
     * Wait a specified number of nanoseconds before returning.
     *
     * This function waits a specified number of nanoseconds before returning. It
     * will attempt to wait as close to the requested time as possible, busy
     * waiting if necessary, but could return later due to OS scheduling.
     *
     * \param ns the number of nanoseconds to delay.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_Delay
     * \sa SDL_DelayNS
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial void SDL_DelayPrecise(ulong ns);

    /*
     * Call a callback function at a future time.
     *
     * The callback function is passed the current timer interval and the user
     * supplied parameter from the SDL_AddTimer() call and should return the next
     * timer interval. If the value returned from the callback is 0, the timer is
     * canceled and will be removed.
     *
     * The callback is run on a separate thread, and for short timeouts can
     * potentially be called before this function returns.
     *
     * Timers take into account the amount of time it took to execute the
     * callback. For example, if the callback took 250 ms to execute and returned
     * 1000 (ms), the timer would only wait another 750 ms before its next
     * iteration.
     *
     * Timing may be inexact due to OS scheduling. Be sure to note the current
     * time with SDL_GetTicksNS() or SDL_GetPerformanceCounter() in case your
     * callback needs to adjust for variances.
     *
     * \param interval the timer delay, in milliseconds, passed to `callback`.
     * \param callback the SDL_TimerCallback function to call when the specified
     *                 `interval` elapses.
     * \param userdata a pointer that is passed to `callback`.
     * \returns a timer ID or 0 on failure; call SDL_GetError() for more
     *          information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_AddTimerNS
     * \sa SDL_RemoveTimer
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_TimerID SDL_AddTimer(uint interval, delegate* unmanaged[Cdecl]<void*, SDL_TimerID, uint, uint> callback, void* userdata);

    /*
     * Call a callback function at a future time.
     *
     * The callback function is passed the current timer interval and the user
     * supplied parameter from the SDL_AddTimerNS() call and should return the
     * next timer interval. If the value returned from the callback is 0, the
     * timer is canceled and will be removed.
     *
     * The callback is run on a separate thread, and for short timeouts can
     * potentially be called before this function returns.
     *
     * Timers take into account the amount of time it took to execute the
     * callback. For example, if the callback took 250 ns to execute and returned
     * 1000 (ns), the timer would only wait another 750 ns before its next
     * iteration.
     *
     * Timing may be inexact due to OS scheduling. Be sure to note the current
     * time with SDL_GetTicksNS() or SDL_GetPerformanceCounter() in case your
     * callback needs to adjust for variances.
     *
     * \param interval the timer delay, in nanoseconds, passed to `callback`.
     * \param callback the SDL_TimerCallback function to call when the specified
     *                 `interval` elapses.
     * \param userdata a pointer that is passed to `callback`.
     * \returns a timer ID or 0 on failure; call SDL_GetError() for more
     *          information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_AddTimer
     * \sa SDL_RemoveTimer
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    public static partial SDL_TimerID SDL_AddTimerNS(ulong interval, delegate* unmanaged[Cdecl]<void*, SDL_TimerID, ulong, ulong> callback, void* userdata);

    /*
     * Remove a timer created with SDL_AddTimer().
     *
     * \param id the ID of the timer to remove.
     * \returns true on success or false on failure; call SDL_GetError() for more
     *          information.
     *
     * \threadsafety It is safe to call this function from any thread.
     *
     * \since This function is available since SDL 3.2.0.
     *
     * \sa SDL_AddTimer
     */

    [LibraryImport(LibraryName)]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    [return: MarshalAs(UnmanagedType.U1)]
    public static partial bool SDL_RemoveTimer(SDL_TimerID id);
}
