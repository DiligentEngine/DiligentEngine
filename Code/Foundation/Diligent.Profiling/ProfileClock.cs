using System.Diagnostics;

namespace Diligent.Profiling;

/// The profiler's time base: a monotonic counter in microseconds, ABSOLUTE, so a GPU's calibrated
/// timestamps (IQueue.CalibrateTimestamps) land on it.
///
/// Microseconds rather than nanoseconds, because that is the finest thing the framework exposes
/// portably. It is enough for frame scopes, but it does mean a short scope can measure zero and
/// that a parent and its first child routinely share a start tick, which is why the report orders
/// by depth as well as by time.
///
/// One implementation, where the Beef had two: its Stopwatch counted from its own first call on
/// Windows, so it declared QueryPerformanceCounter itself to get an absolute count. .NET's
/// Stopwatch.GetTimestamp IS QueryPerformanceCounter on Windows and CLOCK_MONOTONIC on POSIX, so
/// the platform split and the two P/Invokes go.
public static class ProfileClock
{
    public const long TicksPerSecond = 1000000;

    public static long Now()
    {
        long count = Stopwatch.GetTimestamp();
        long frequency = Stopwatch.Frequency;

        // Whole seconds and the remainder apart, so the product cannot overflow.
        return ((count / frequency) * TicksPerSecond)
            + ((count % frequency) * TicksPerSecond / frequency);
    }

    public static double ToMilliseconds(long ticks) => ticks / 1000.0;
}
