namespace Diligent.Shaders.Tests;

using global::System.Collections.Generic;
using global::System.Threading;
using Xunit;

/// Compilers started on several threads at once, as a cook's workers start them: each must
/// find dxcompiler, not only the first to ask for it.
///
/// The Beef's version of this was Linux only and reached into the binding to call
/// DxcLibrary.Forget() between rounds, resetting the hand written dlopen so the resolve ran
/// again with every worker asking. There is no such code to reset here: the library is a
/// [LibraryImport] the runtime resolves once, on the first call, under its own lock. What
/// remains worth checking is the thing that file existed to protect, so the race is kept and
/// the reset is gone: eight compilers created at once, every one of them usable, on every
/// platform rather than one.
public class DxcLoadRaceTests
{
    private const int Threads = 8;

    private const int Rounds = 4;

    [Fact]
    public void CompilersStartedTogetherAllFindDxc()
    {
        // One ahead of the race, to find out whether this machine has a compiler at all: a
        // box with no dxcompiler must skip rather than report eight failures.
        using (ShaderCompiler probe = new ShaderCompiler())
        {
            if (!probe.Initialize().IsOk)
            {
                Assert.Skip("no DXC runtime");
            }
        }

        for (int round = 0; round < Rounds; round++)
        {
            Assert.Equal(0, RaceOneRound());
        }
    }

    /// Every worker starts its compiler at once. The GATE is the whole point: started without
    /// one, each thread finishes before the next is created and the resolve never overlaps.
    private static int RaceOneRound()
    {
        using Barrier gate = new Barrier(Threads);
        int failed = 0;

        List<Thread> threads = [];
        for (int t = 0; t < Threads; t++)
        {
            Thread thread = new Thread(() =>
            {
                gate.SignalAndWait();

                using ShaderCompiler compiler = new ShaderCompiler();
                if (!compiler.Initialize().IsOk)
                {
                    Interlocked.Increment(ref failed);
                }
            });
            threads.Add(thread);
            thread.Start();
        }

        foreach (Thread thread in threads)
        {
            thread.Join();
        }

        return Volatile.Read(ref failed);
    }
}
