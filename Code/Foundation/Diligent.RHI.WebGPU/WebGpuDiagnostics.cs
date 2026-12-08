using System.Threading;

namespace Diligent.RHI.WebGPU;

/// What the WebGPU devices have reported, for code that has to know rather than read the
/// console: a test that a sequence of calls raises no validation error, say.
public static class WebGpuDiagnostics
{
    private static int s_uncapturedErrors;

    /// Every uncaptured error any device has raised since the process started (each is also
    /// written to the console as it arrives). A test reads it before and after.
    ///
    /// Volatile.Read where Beef said Interlocked.Load: .NET has no Interlocked read for an
    /// int, and a volatile read of one is already atomic on every architecture it runs on.
    public static int UncapturedErrorCount => Volatile.Read(ref s_uncapturedErrors);

    public static void RecordUncapturedError() => Interlocked.Increment(ref s_uncapturedErrors);
}
