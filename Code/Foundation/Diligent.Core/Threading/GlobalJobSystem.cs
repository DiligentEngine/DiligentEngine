namespace Diligent.Core;

/// The process-wide JobSystem.
///
/// Threading a pool through every call site that might parallelise costs more than it buys, so
/// this is a deliberate exception to passing dependencies down. The application brackets its
/// lifetime: initialise before any subsystem starts, shut down after every subsystem has torn
/// down, so it outlives its users.
///
/// Code that parallelises must tolerate its absence and fall back to serial. A unit test or
/// headless tool that never starts an application never initialises it, which is why
/// <see cref="Current"/> is nullable rather than an accessor that asserts.
///
/// JobSystem itself stays ordinarily constructible; this is only a managed instance. The Beef
/// declared these at namespace scope with a `Global` on every name, which is what C# has a static
/// class for: `InitGlobalJobSystem` is <see cref="Init"/>.
public static class GlobalJobSystem
{
    /// The global pool, or null when there is none.
    public static JobSystem? Current { get; private set; }

    public static bool Has => Current is not null;

    /// Creates the global pool, or does nothing if it already exists. The worker count is
    /// JobSystem's: negative picks logical cores minus one, zero runs everything inline.
    public static void Init(int workerCount = JobSystem.Auto) =>
        Current ??= new JobSystem(workerCount);

    /// Destroys the global pool, joining its workers. Does nothing if absent.
    public static void Shutdown()
    {
        JobSystem? jobs = Current;
        Current = null;
        jobs?.Dispose();
    }
}
