using System.Diagnostics;
using Xunit;

namespace Diligent.Profiling.Tests;

/// `[Conditional]` is what makes an uninstrumented build free, so it is worth pinning down rather
/// than assuming. Without the symbol it removes the call at the CALL SITE, which means the
/// arguments are never evaluated either.
///
/// This replaces the Beef suite's SkipCallTests, which pinned `[SkipCall]` the same way. It tests
/// the compiler feature the gating relies on, not the profiler: the profiler's own frontend is
/// compiled IN for a test build, so its gated form cannot be observed from here.
///
/// Where the two differ is what they cover. `[SkipCall]` worked on a method that RETURNS a value,
/// so Beef could drop a whole `using (ProfileScope(name))` statement, factory and Dispose and all.
/// `[Conditional]` may only be applied to a void method that is not an interface implementation,
/// which rules out both halves of that: a scope's cost in a shipping build is therefore one branch
/// rather than nothing, which <see cref="ProfileScopeToken"/> says in its own words.
public class ConditionalCallTests
{
    private static int s_calls;
    private static int s_argEvals;

    [Fact]
    public void AConditionalCallCostsNothingAndNeverEvaluatesItsArguments()
    {
        s_calls = 0;
        s_argEvals = 0;

        Skipped("a literal");
        Skipped(AnArgument());

        string local = "a local";
        Skipped(local);

        Assert.Equal(0, s_calls);
        Assert.Equal(0, s_argEvals);

        // And the same method under a symbol that IS defined is called, so the test is not
        // passing because nothing works.
        Kept("a literal");
        Kept(AnArgument());
        Assert.Equal(2, s_calls);
        Assert.Equal(1, s_argEvals);
    }

    /// NOT_DEFINED_ANYWHERE is defined by no configuration, so every call to this is omitted.
    [Conditional("NOT_DEFINED_ANYWHERE")]
    private static void Skipped(string name) => s_calls++;

    /// DILIGENT_PROFILING is defined for every build but the shipping one, which a test build is.
    [Conditional("DILIGENT_PROFILING")]
    private static void Kept(string name) => s_calls++;

    private static string AnArgument()
    {
        s_argEvals++;
        return "evaluated";
    }
}
