using System.Diagnostics;
using Diligent.Core;

namespace Diligent.Profiling;

/// The process wide profiler, and the frontend that instrumentation actually calls.
///
/// The same exception the logger makes: threading a profiler through every subsystem that might
/// want to time something costs more than it buys. Ownership still flows down, and code must
/// tolerate its absence, since a unit test or a headless tool never installs one.
///
/// Profiling is compiled into every build but the shipping one, which is what the
/// DILIGENT_PROFILING constant says: the frame hooks are `[Conditional]` on it, so without it the
/// compiler omits the call AND its arguments at the call site, which is what Beef's `[SkipCall]`
/// did. A scope is bracketed with using:
///
///     using (GlobalProfiler.ProfileScope("Render"))
///     {
///         ...
///     }
///
/// That form is not quite free in a shipping build, for the reason
/// <see cref="ProfileScopeToken"/> gives: it costs one branch rather than nothing.
///
/// A static CLASS, where the Beef declared these at namespace scope: C# has no free functions, so
/// `InitGlobalProfiler` is `Init`, `HasGlobalProfiler()` is `Has` and `GlobalProfiler()` is
/// `Current`.
public static class GlobalProfiler
{
    /// The job system's hooks: every job a JobSystem runs shows as a "Job" scope on its worker's
    /// lane, and every task a TaskPool runs as a scope named for the task ("Content sweep"), under
    /// which their own scopes nest.
    private static readonly JobHooks ProfilerJobHooks = new JobHooks(
        () => (s_profiler != null) && s_profiler.BeginScope("Job"),
        () => s_profiler?.EndScope(),
        (name) => (s_profiler != null) && s_profiler.BeginScope(name));

    private static Profiler? s_profiler;

    public static bool Has => s_profiler != null;

    public static Profiler? Current => s_profiler;

    /// Installs the global profiler, replacing any previous one; every job system's jobs show in
    /// it from then on.
    ///
    /// No `owns` flag, which the Beef needed so Shutdown could `delete` what it had been given:
    /// the collector owns the profiler here, and it holds no unmanaged resource to release.
    public static void Init(Profiler? profiler)
    {
        Shutdown();
        s_profiler = profiler;
        if (profiler != null)
        {
            JobHooks.Set(ProfilerJobHooks);
        }
    }

    public static void Shutdown()
    {
        if (JobHooks.Current == ProfilerJobHooks)
        {
            JobHooks.Set(null);
        }

        s_profiler = null;
    }

    [Conditional("DILIGENT_PROFILING")]
    public static void ProfileFrameBegin() => s_profiler?.BeginFrame();

    [Conditional("DILIGENT_PROFILING")]
    public static void ProfileFrameEnd() => s_profiler?.EndFrame();

    /// Opens a scope that the token closes; it closes only what it opened, so arming or disarming
    /// inside it leaves the thread's nesting balanced.
    public static ProfileScopeToken ProfileScope(string name)
    {
#if DILIGENT_PROFILING
        return new ProfileScopeToken((s_profiler != null) && s_profiler.BeginScope(name));
#else
        // Nothing was opened, so the token's Dispose falls through on its first test.
        return default;
#endif
    }
}
