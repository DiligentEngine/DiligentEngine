namespace Diligent.Core.Tests;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using Xunit;

/// The job system: submission, dependencies, fan-out, caller participation, and the isolation of
/// two pools from each other.
///
/// Nothing asserts inside a job. The Beef's bodies did, and could: here an exception on a worker
/// thread is nobody's to catch and would take the process with it, so a body records what it saw
/// and the assertion is made on the thread that waited.
///
/// The collection is shared with every other class that installs job hooks, which are
/// process-wide: xunit runs classes in parallel, and one class's hooks would otherwise count
/// another's jobs.
[Collection(ThreadingCollection.Name)]
public class JobSystemTests
{
    [Fact]
    public void RunsEverySubmittedJob()
    {
        using JobSystem jobs = new JobSystem(4);
        int counter = 0;

        Counter done = new Counter(100);
        for (int i = 0; i < 100; i++)
        {
            jobs.Submit(() => Interlocked.Increment(ref counter), done);
        }

        jobs.Wait(done);
        Assert.Equal(100, counter);
    }

    /// A pool of zero workers is valid: the caller runs everything when it waits, which is the
    /// single-threaded fallback.
    [Fact]
    public void ZeroWorkersRunsInlineOnTheCaller()
    {
        using JobSystem jobs = new JobSystem(0);
        Assert.Equal(0, jobs.WorkerCount);

        int ran = 0;
        Counter done = new Counter(10);
        for (int i = 0; i < 10; i++)
        {
            jobs.Submit(() => ran++, done);
        }

        // Nothing has run yet: there is no worker to run it.
        Assert.Equal(0, ran);
        jobs.Wait(done);
        Assert.Equal(10, ran);
    }

    /// Zero means zero, not auto. Without this the single-threaded path is unreachable through the
    /// API, and so untestable anywhere with cores to spare.
    [Fact]
    public void AutoIsDistinctFromAnExplicitZero()
    {
        using JobSystem auto = new JobSystem(JobSystem.Auto);
        int cores = JobSystem.LogicalCoreCount;
        Assert.Equal(cores > 1 ? cores - 1 : 0, auto.WorkerCount);

        // The default argument is auto, not zero.
        using JobSystem byDefault = new JobSystem();
        Assert.Equal(auto.WorkerCount, byDefault.WorkerCount);

        using JobSystem explicitZero = new JobSystem(0);
        Assert.Equal(0, explicitZero.WorkerCount);
    }

    [Fact]
    public void WaitForAllDrainsEverything()
    {
        using JobSystem jobs = new JobSystem(3);
        int counter = 0;

        for (int i = 0; i < 50; i++)
        {
            jobs.Submit(() => Interlocked.Increment(ref counter));
        }

        jobs.WaitForAll();
        Assert.Equal(50, counter);
    }

    [Fact]
    public void ParallelForCoversTheRangeExactlyOnce()
    {
        using JobSystem jobs = new JobSystem(4);
        const int Count = 1000;
        int[] seen = new int[Count];

        jobs.ParallelFor(Count, i => seen[i]++);

        for (int i = 0; i < Count; i++)
        {
            Assert.Equal(1, seen[i]);
        }
    }

    /// A grain size larger than the range still produces one chunk covering all of it, and a
    /// grain of one produces a chunk per item.
    [Fact]
    public void ParallelForHonoursGrainSize()
    {
        using JobSystem jobs = new JobSystem(2);
        const int Count = 64;

        foreach (int grain in new[] { 1, 7, 64, 1000 })
        {
            int[] seen = new int[Count];
            jobs.ParallelFor(Count, i => seen[i]++, grain);
            for (int i = 0; i < Count; i++)
            {
                Assert.Equal(1, seen[i]);
            }
        }
    }

    [Fact]
    public void ParallelForOverAnEmptyRangeDoesNothing()
    {
        using JobSystem jobs = new JobSystem(2);
        int ran = 0;
        jobs.ParallelFor(0, i => ran++);
        Assert.Equal(0, ran);
    }

    /// Many dependencies fanning into one continuation: it must not run until the last of them has
    /// finished, and must see all of their work.
    [Fact]
    public void SubmitAfterRunsOnlyOnceItsCounterReachesZero()
    {
        using JobSystem jobs = new JobSystem(4);
        const int Work = 200;

        int work = 0;
        int seenByFinalize = -1;
        bool finalizeRan = false;

        Counter gate = new Counter(Work);
        for (int i = 0; i < Work; i++)
        {
            jobs.Submit(() => Interlocked.Increment(ref work), gate);
        }

        jobs.SubmitAfter(
            gate,
            () =>
            {
                seenByFinalize = Volatile.Read(ref work);
                Volatile.Write(ref finalizeRan, true);
            });

        jobs.WaitForAll();

        // WaitForAll did not return before the continuation, and the continuation ran strictly
        // after every one of its dependencies.
        Assert.True(finalizeRan);
        Assert.Equal(Work, seenByFinalize);
    }

    /// The ordering itself, in the small: a continuation parked behind a held gate runs only once
    /// the job that releases the gate has finished.
    [Fact]
    public void SubmitAfterOrdersTheContinuationAfterItsDependency()
    {
        using JobSystem jobs = new JobSystem(2);
        List<char> order = [];
        object gateLock = new object();

        // One job will signal the gate, so it starts at one and B parks behind it.
        Counter gate = new Counter(1);
        Counter finished = new Counter(1);
        jobs.SubmitAfter(
            gate,
            () =>
            {
                lock (gateLock)
                {
                    order.Add('B');
                }
            },
            finished);

        // Nothing decrements the gate yet, so B must still be parked.
        Thread.Sleep(20);
        lock (gateLock)
        {
            Assert.Empty(order);
        }

        jobs.Submit(
            () =>
            {
                lock (gateLock)
                {
                    order.Add('A');
                }
            },
            gate);

        jobs.Wait(finished);
        Assert.Equal("AB", new string([.. order]));
    }

    /// A dependency that is already satisfied schedules immediately rather than waiting for a
    /// decrement that will never come.
    [Fact]
    public void SubmitAfterAnAlreadyZeroCounterRunsImmediately()
    {
        using JobSystem jobs = new JobSystem(2);
        Counter satisfied = new Counter();
        Assert.Equal(0, satisfied.Value);

        bool ran = false;
        Counter done = new Counter(1);
        jobs.SubmitAfter(satisfied, () => Volatile.Write(ref ran, true), done);
        jobs.Wait(done);
        Assert.True(ran);
    }

    /// Waiting participates: the calling thread runs jobs rather than blocking. With no workers at
    /// all this is the only way the work can complete, which is what proves it rather than merely
    /// suggesting it.
    [Fact]
    public void WaitParticipatesRatherThanBlocking()
    {
        using JobSystem jobs = new JobSystem(0);
        Counter done = new Counter(20);
        int ran = 0;

        for (int i = 0; i < 20; i++)
        {
            jobs.Submit(() => ran++, done);
        }

        Assert.Equal(0, ran);
        jobs.Wait(done);
        Assert.Equal(20, ran);
    }

    /// Nested ParallelFor must not deadlock: the outer body is itself running as a job, and its
    /// inner wait participates rather than blocking a worker that the inner chunks need.
    [Fact]
    public void NestedParallelForDoesNotDeadlock()
    {
        using JobSystem jobs = new JobSystem(2);
        const int Outer = 8;
        const int Inner = 8;
        int total = 0;

        jobs.ParallelFor(Outer, i => jobs.ParallelFor(Inner, j => Interlocked.Increment(ref total)));

        Assert.Equal(Outer * Inner, total);
    }

    [Fact]
    public void WorkerSlotsAreDistinctAndInRange()
    {
        using JobSystem jobs = new JobSystem(4);
        Assert.Equal(jobs.WorkerCount + 1, jobs.SlotCount);

        bool[] seen = new bool[jobs.SlotCount];
        int outOfRange = 0;

        jobs.ParallelFor(
            200,
            i =>
            {
                int slot = jobs.CurrentSlot;
                if (slot < 0 || slot >= seen.Length)
                {
                    _ = Interlocked.Increment(ref outOfRange);
                    return;
                }

                seen[slot] = true;
            });

        Assert.Equal(0, outOfRange);

        // The calling thread participates, so its own slot is reached too.
        Assert.Equal(jobs.WorkerCount, jobs.CurrentSlot);
        Assert.True(seen[jobs.WorkerCount]);
    }

    /// A worker slot keyed on a bare thread-local index would be shared by two pools: a worker of
    /// a four-worker pool submitting into a two-worker pool would index a deque that is not there.
    /// The slot is tagged with its owning pool, so a thread is only a worker of the pool it
    /// belongs to.
    [Fact]
    public void SlotsAreIsolatedBetweenPools()
    {
        using JobSystem big = new JobSystem(4);
        using JobSystem small = new JobSystem(1);

        Counter done = new Counter(1);
        int observed = -1;

        // Run on one of big's workers, and ask small what slot we are.
        big.Submit(() => observed = small.CurrentSlot, done);
        big.Wait(done);

        // A non-worker of `small` reports small's external slot, not big's index.
        Assert.Equal(small.WorkerCount, observed);
    }

    /// The count falls when the job COMPLETES, not when it is dequeued: a job that is running but
    /// held still reads as outstanding.
    [Fact]
    public void CounterTracksOutstandingWork()
    {
        using JobSystem jobs = new JobSystem(2);
        Counter done = new Counter(1);
        Assert.Equal(1, done.Value);

        using ManualResetEventSlim gate = new ManualResetEventSlim(false);
        jobs.Submit(() => gate.Wait(10000), done);

        Thread.Sleep(20);
        Assert.Equal(1, done.Value);

        gate.Set();
        jobs.Wait(done);
        Assert.Equal(0, done.Value);
    }

    /// A thread's name is its own: each thread starts unnamed and names only itself.
    ///
    /// The Beef kept the first 31 bytes in a fixed buffer of its own; this is the framework's
    /// thread name, which a debugger and an external profiler show too, and which keeps a long
    /// name whole.
    [Fact]
    public void AThreadsNameIsItsOwnAndIsKeptWhole()
    {
        string seen = string.Empty;
        Thread thread = new Thread(() =>
        {
            seen = ThreadNames.Current;
            ThreadNames.SetCurrent("Loader");
            seen += "|" + ThreadNames.Current;
        });
        thread.Start();
        thread.Join();
        Assert.Equal("|Loader", seen);

        string? before = Thread.CurrentThread.Name;
        const string Long = "A thread with a name far longer than thirty-one bytes";
        ThreadNames.SetCurrent(Long);
        Assert.Equal(Long, ThreadNames.Current);
        ThreadNames.SetCurrent(before);
    }

    /// Job hooks bracket every job, and End runs only for what Begin opened: how the profiler
    /// shows a worker's jobs, on its thread.
    [Fact]
    public void JobHooksBracketEveryJobAndEndOnlyWhatBeginOpened()
    {
        int begins = 0;
        int ends = 0;
        bool answer = true;

        JobHooks hooks = new JobHooks(
            () =>
            {
                _ = Interlocked.Increment(ref begins);
                return Volatile.Read(ref answer);
            },
            () => Interlocked.Increment(ref ends));

        JobHooks.Set(hooks);
        try
        {
            using JobSystem jobs = new JobSystem(3);
            for (int i = 0; i < 200; i++)
            {
                jobs.Submit(() => { });
            }

            jobs.WaitForAll();
            Assert.Equal(200, begins);
            Assert.Equal(200, ends);

            // A Begin that opened nothing is not ended.
            Volatile.Write(ref answer, false);
            for (int i = 0; i < 50; i++)
            {
                jobs.Submit(() => { });
            }

            jobs.WaitForAll();
            Assert.Equal(250, begins);
            Assert.Equal(200, ends);
        }
        finally
        {
            JobHooks.Set(null);
        }

        Assert.Null(JobHooks.Current);
    }

    /// A JobSystem's workers are named by their slot, "Worker N".
    ///
    /// Work is fed until every worker has run a body, rather than once. A single ParallelFor is
    /// NOT enough: Wait makes the calling thread run jobs too, and the caller's slot is
    /// WorkerCount, which this filters out, so on a loaded machine the caller can drain every
    /// chunk before a freshly started worker is ever scheduled and nothing worker-side is seen
    /// at all. That is a flake in the test and not a fault in the naming, and it was observed
    /// once in a full battery run before the loop below replaced the single pass.
    ///
    /// The deadline is what fails if a worker genuinely never names itself, which is the bug
    /// this case is for.
    [Fact]
    public void AJobSystemsWorkersAreNamedByTheirSlot()
    {
        using JobSystem jobs = new JobSystem(3);
        object seenLock = new object();
        List<(string Name, string Expected)> seen = [];
        bool[] observed = new bool[jobs.WorkerCount];

        Stopwatch clock = Stopwatch.StartNew();
        while (Array.IndexOf(observed, false) >= 0 && clock.Elapsed < TimeSpan.FromSeconds(30))
        {
            jobs.ParallelFor(
                600,
                i =>
                {
                    int slot = jobs.CurrentSlot;
                    if (slot >= 0 && slot < jobs.WorkerCount)
                    {
                        lock (seenLock)
                        {
                            observed[slot] = true;
                            seen.Add((
                                ThreadNames.Current,
                                "Worker " + slot.ToString(CultureInfo.InvariantCulture)));
                        }
                    }
                });
        }

        // Every worker ran at least one body, so the names below are the whole set and not a
        // lucky subset of it.
        for (int slot = 0; slot < observed.Length; slot++)
        {
            Assert.True(observed[slot], $"worker {slot} never ran a body");
        }

        Assert.NotEmpty(seen);
        foreach ((string name, string expected) in seen)
        {
            Assert.Equal(expected, name);
        }
    }

    /// A worker whose last look for work came up empty returned on the stop without looking again:
    /// a job submitted in between was never run. The window is small, so the shutdown is repeated,
    /// with one worker (a second would drain what the first left).
    /// An idle pool sleeps until there is work: none of its threads wakes on a timer. A pool that
    /// polled woke every worker a thousand times a second, and two idle editor pools held two
    /// and a half cores.
    [Fact]
    public void AnIdlePoolDoesNotWake()
    {
        using JobSystem jobs = new JobSystem(4);
        Counter warm = new Counter(1);
        jobs.Submit(() => { }, warm);
        jobs.Wait(warm);
        Thread.Sleep(100); // every worker asleep

        long before = jobs.WakeCount;
        Thread.Sleep(300);
        Assert.Equal(before, jobs.WakeCount);

        Counter done = new Counter(1);
        jobs.Submit(() => { }, done);
        jobs.Wait(done);

        // The caller may have run the job itself; the workers still wake to look, a moment later.
        Assert.True(SpinWait.SpinUntil(() => jobs.WakeCount > before, 5000));
    }

    /// A caller whose remaining jobs run on the workers sleeps, and wakes when its counter reaches
    /// zero.
    [Fact]
    public void AWaitWhoseJobsRunElsewhereReturnsWhenTheyEnd()
    {
        using JobSystem jobs = new JobSystem(2);
        using ManualResetEventSlim started = new ManualResetEventSlim();
        Counter done = new Counter(1);
        int ran = 0;
        jobs.Submit(
            () =>
            {
                started.Set();
                Thread.Sleep(200);
                Interlocked.Increment(ref ran);
            },
            done);
        Assert.True(started.Wait(5000, TestContext.Current.CancellationToken));

        jobs.Wait(done);
        Assert.Equal(1, ran);
    }

    /// A wait on one pool for a counter that another pool's jobs bring to zero returns: the
    /// counter wakes the pool that waits on it, not only the pool that ran its last job.
    [Fact]
    public void AWaitReturnsWhenAnotherPoolEndsItsCounter()
    {
        using JobSystem runner = new JobSystem(1);
        using JobSystem waiter = new JobSystem(1);
        Counter done = new Counter(1);
        runner.Submit(() => Thread.Sleep(200), done);

        Stopwatch watch = Stopwatch.StartNew();
        waiter.Wait(done);
        Assert.Equal(0, done.Value);
        Assert.True(watch.ElapsedMilliseconds < 5000);
    }

    /// WaitForAll sleeps while the last jobs run on the workers, and returns when they end.
    [Fact]
    public void WaitForAllReturnsWhenTheLastJobEnds()
    {
        using JobSystem jobs = new JobSystem(2);
        int ran = 0;
        for (int i = 0; i < 4; i++)
        {
            jobs.Submit(() =>
            {
                Thread.Sleep(50);
                Interlocked.Increment(ref ran);
            });
        }

        jobs.WaitForAll();
        Assert.Equal(4, ran);
    }

    [Fact]
    public void RunsEveryJobSubmittedBeforeItIsDisposed()
    {
        for (int round = 0; round < 2000; round++)
        {
            int ran = 0;
            JobSystem jobs = new JobSystem(1);
            if (round % 4 == 1)
            {
                Thread.Sleep(1); // the worker asleep; otherwise still starting, or looking
            }

            for (int i = 0; i < 4; i++)
            {
                jobs.Submit(() => Interlocked.Increment(ref ran));
            }

            jobs.Dispose(); // at once: no Wait
            Assert.Equal(4, ran);
        }
    }
}

/// The classes that touch process-wide threading state, so xunit runs them one at a time.
[CollectionDefinition(Name)]
public sealed class ThreadingCollection
{
    public const string Name = "Global threading state";
}
