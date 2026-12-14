using System;
using System.Threading;

namespace Diligent.Core;

/// Called around every job any JobSystem runs, and every task a TaskPool runs, on the thread running
/// it: how a profiler shows a worker's work without Core knowing the profiler, which sits above it.
/// A job has Begin, a task BeginTask with its name; each answers whether it opened anything, and End
/// runs only when it did. Installed once by whoever wants them; none installed, or a null begin,
/// calls nothing.
public sealed class JobHooks
{
    private static JobHooks? s_current;

    public JobHooks(Func<bool>? begin, Action? end, Func<string, bool>? beginTask = null)
    {
        Begin = begin;
        End = end;
        BeginTask = beginTask;
    }

    /// Delegates where the Beef had `function` pointers, which carry no state; a delegate closes
    /// over the profiler that installed it.
    public Func<bool>? Begin { get; }

    public Action? End { get; }

    /// A task's begin, given the task's name.
    public Func<string, bool>? BeginTask { get; }

    public static JobHooks? Current => Volatile.Read(ref s_current);

    /// Installs <paramref name="hooks"/> for every JobSystem, or none with null. BORROWED: they
    /// must outlive every JobSystem that may run a job while they are installed.
    public static void Set(JobHooks? hooks) => Volatile.Write(ref s_current, hooks);
}
