using System;

namespace Diligent.Profiling;

/// What ProfileScope hands to a using statement. Closing the block closes the scope, if it opened
/// one: a scope begun while the profiler was unarmed opened nothing, and closing it after an Arm
/// inside must not close the thread's enclosing scope instead.
///
/// The Beef marked this Dispose `[SkipCall]`, so an uninstrumented build dropped the whole using
/// statement. C# cannot: `[Conditional]` is the counterpart, and it may not be applied to a method
/// that implements an interface member, which Dispose does. So the shipping cost of a scope is the
/// one branch on `m_began` below rather than nothing at all, and `ProfileScope` hands back a token
/// with it false in that build, which is what makes the branch fall through on its first test.
public readonly struct ProfileScopeToken : IDisposable
{
    private readonly bool m_began;

    public ProfileScopeToken(bool began) => m_began = began;

    public void Dispose()
    {
        if (m_began && GlobalProfiler.Has)
        {
            GlobalProfiler.Current!.EndScope();
        }
    }
}
