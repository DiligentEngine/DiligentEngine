using System.Threading;

namespace Diligent.Core;

/// The calling thread's name ("Main", "Worker 3"), for the profiler's lanes and anything else
/// that shows threads. Each thread names only itself.
///
/// The Beef kept the first 31 bytes in a fixed per-thread buffer, so that naming a thread
/// allocated nothing. This is the framework's own thread name instead: it allocates the one
/// string, which happens once per thread, and in exchange the name is what a debugger's thread
/// list and an external profiler show as well. The 31-byte cut goes with the buffer.
public static class ThreadNames
{
    /// Names the calling thread.
    public static void SetCurrent(string? name) => Thread.CurrentThread.Name = name;

    /// The calling thread's name: empty until it is named.
    public static string Current => Thread.CurrentThread.Name ?? string.Empty;
}
