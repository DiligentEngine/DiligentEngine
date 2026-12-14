using System;
using Diligent.Core;
using Xunit;

namespace Diligent.Profiling.Tests;

/// The frontend instrumentation calls, and the mechanism that lets an uninstrumented build pay
/// nothing for it.
///
/// The global profiler and the job hooks are process wide, so this class runs alone.
[Collection("GlobalProfiler")]
public class GlobalProfilerTests
{
    [Fact]
    public void WithNoProfilerInstalledTheFrontendIsHarmless()
    {
        GlobalProfiler.Shutdown();
        Assert.False(GlobalProfiler.Has);

        // The whole point: a unit test or a headless tool never installs one, and the
        // instrumentation scattered through the engine still has to be callable.
        GlobalProfiler.ProfileFrameBegin();
        using (GlobalProfiler.ProfileScope("Nowhere"))
        {
        }

        GlobalProfiler.ProfileFrameEnd();
    }

    /// A token closes its scope when disposed by hand too, for a region that is not a block.
    [Fact]
    public void TheFrontendRecordsIntoTheInstalledProfiler()
    {
        Profiler profiler = new Profiler();
        profiler.Arm();
        GlobalProfiler.Init(profiler);
        try
        {
            Assert.True(GlobalProfiler.Has);
            Assert.Same(profiler, GlobalProfiler.Current);

            GlobalProfiler.ProfileFrameBegin();
            {
                ProfileScopeToken outer = GlobalProfiler.ProfileScope("Outer");
                try
                {
                    using (GlobalProfiler.ProfileScope("Inner"))
                    {
                    }
                }
                finally
                {
                    outer.Dispose();
                }
            }

            GlobalProfiler.ProfileFrameEnd();

            FrameRecord? frame = profiler.LatestFrame;
            Assert.NotNull(frame);
            Assert.Equal(2, ScopeCount(frame));
            Assert.Equal(0, DepthOf(profiler, frame, "Outer"));

            // The outer scope was closed after the inner one.
            Assert.Equal(1, DepthOf(profiler, frame, "Inner"));
        }
        finally
        {
            GlobalProfiler.Shutdown();
        }
    }

    /// A scope opened while unarmed is not closed by arming inside it: the token closes only what
    /// it opened, so the thread's nesting stays right.
    [Fact]
    public void AScopeOpenedWhileUnarmedIsNotClosedByArmingInsideIt()
    {
        Profiler profiler = new Profiler();
        GlobalProfiler.Init(profiler);
        try
        {
            GlobalProfiler.ProfileFrameBegin();
            using (GlobalProfiler.ProfileScope("Unrecorded"))
            {
                profiler.Arm();
                using (GlobalProfiler.ProfileScope("Recorded"))
                {
                }
            }

            GlobalProfiler.ProfileFrameEnd();

            FrameRecord? frame = profiler.LatestFrame;
            Assert.NotNull(frame);
            Assert.Equal(-1, DepthOf(profiler, frame, "Unrecorded"));
            Assert.Equal(0, DepthOf(profiler, frame, "Recorded"));
            Assert.Equal(1, ScopeCount(frame));

            // Where it would hurt: inside a recorded scope, the unrecorded one's close must not
            // end the parent, or what follows would land at the parent's depth, outside it.
            GlobalProfiler.ProfileFrameBegin();
            using (GlobalProfiler.ProfileScope("Parent"))
            {
                profiler.Disarm();
                using (GlobalProfiler.ProfileScope("Skipped"))
                {
                    profiler.Arm();
                }

                using (GlobalProfiler.ProfileScope("Child"))
                {
                }
            }

            GlobalProfiler.ProfileFrameEnd();
            FrameRecord? second = profiler.LatestFrame;
            Assert.NotNull(second);
            Assert.Equal(1, DepthOf(profiler, second, "Child"));
            Assert.Equal(0, DepthOf(profiler, second, "Parent"));
        }
        finally
        {
            GlobalProfiler.Shutdown();
        }
    }

    /// Every job a job system runs shows as a "Job" scope on the lane of the thread that ran it, a
    /// worker's or the waiting caller's, with its own scopes nested inside.
    [Fact]
    public void AJobSystemsJobsShowOnTheirThreadsLanesWithTheirScopesInside()
    {
        Profiler profiler = new Profiler();
        profiler.Arm();
        GlobalProfiler.Init(profiler);
        try
        {
            GlobalProfiler.ProfileFrameBegin();
            using (JobSystem jobs = new JobSystem(2))
            {
                for (int i = 0; i < 40; i++)
                {
                    jobs.Submit(() =>
                    {
                        using (GlobalProfiler.ProfileScope("Inside a job"))
                        {
                            Spin();
                        }
                    });
                }

                jobs.WaitForAll();
            }

            GlobalProfiler.ProfileFrameEnd();

            FrameRecord? frame = profiler.LatestFrame;
            Assert.NotNull(frame);
            int jobScopes = 0;
            int insideScopes = 0;
            foreach (ThreadFrame thread in frame.Threads)
            {
                string lane = profiler.Threads[(int)thread.Thread].Name;
                foreach (ScopeEvent recorded in thread.Scopes)
                {
                    if (profiler.NameOf(recorded.Name) == "Job")
                    {
                        jobScopes++;
                        Assert.Equal(0u, recorded.Depth);
                        Assert.True(lane.StartsWith("Worker ", StringComparison.Ordinal)
                            || lane.StartsWith("Thread ", StringComparison.Ordinal)
                            || (lane == ThreadNames.Current), lane);
                    }

                    if (profiler.NameOf(recorded.Name) == "Inside a job")
                    {
                        insideScopes++;
                        Assert.Equal(1u, recorded.Depth);
                    }
                }
            }

            Assert.Equal(40, jobScopes);
            Assert.Equal(40, insideScopes);

            // Shutting the profiler down takes the hooks with it.
            GlobalProfiler.Shutdown();
            Assert.Null(JobHooks.Current);
        }
        finally
        {
            GlobalProfiler.Shutdown();
        }
    }

    /// Every task a task pool runs shows as a scope named for it on the lane of the worker that ran
    /// it, with its own scopes nested inside, and none as a nameless "Job".
    [Fact]
    public void ATaskPoolsTasksShowOnTheirWorkersLanesByTheirNames()
    {
        Profiler profiler = new Profiler();
        profiler.Arm();
        GlobalProfiler.Init(profiler);
        try
        {
            GlobalProfiler.ProfileFrameBegin();
            using (TaskPool tasks = new TaskPool(2))
            {
                for (int i = 0; i < 6; i++)
                {
                    _ = tasks.Submit("Content sweep", context =>
                    {
                        using (GlobalProfiler.ProfileScope("Inside a task"))
                        {
                            Spin();
                        }

                        return Result.Ok;
                    });
                }

                tasks.Finish();
            }

            GlobalProfiler.ProfileFrameEnd();

            FrameRecord? frame = profiler.LatestFrame;
            Assert.NotNull(frame);
            int taskScopes = 0;
            int insideScopes = 0;
            int jobScopes = 0;
            foreach (ThreadFrame thread in frame.Threads)
            {
                foreach (ScopeEvent recorded in thread.Scopes)
                {
                    string name = profiler.NameOf(recorded.Name);
                    if (name == "Content sweep")
                    {
                        taskScopes++;
                        Assert.Equal(0u, recorded.Depth);
                    }

                    if (name == "Inside a task")
                    {
                        insideScopes++;
                        Assert.Equal(1u, recorded.Depth);
                    }

                    if (name == "Job")
                    {
                        jobScopes++;
                    }
                }
            }

            Assert.Equal(6, taskScopes);
            Assert.Equal(6, insideScopes);
            Assert.Equal(0, jobScopes);
        }
        finally
        {
            GlobalProfiler.Shutdown();
        }
    }

    /// The form instrumentation should actually use. Leaving the block closes the scope, so the
    /// nesting follows the braces rather than a Dispose that has to be remembered.
    [Fact]
    public void UsingBracketsAScopeWithItsBlock()
    {
        Profiler profiler = new Profiler();
        profiler.Arm();
        GlobalProfiler.Init(profiler);
        try
        {
            GlobalProfiler.ProfileFrameBegin();
            using (GlobalProfiler.ProfileScope("Outer"))
            {
                using (GlobalProfiler.ProfileScope("Inner"))
                {
                }

                // Closed with the inner block, so this is a sibling and not a child.
                using (GlobalProfiler.ProfileScope("Sibling"))
                {
                }
            }

            GlobalProfiler.ProfileFrameEnd();

            FrameRecord? frame = profiler.LatestFrame;
            Assert.NotNull(frame);
            Assert.Equal(3, ScopeCount(frame));
            Assert.Equal(0, DepthOf(profiler, frame, "Outer"));
            Assert.Equal(1, DepthOf(profiler, frame, "Inner"));
            Assert.Equal(1, DepthOf(profiler, frame, "Sibling"));
        }
        finally
        {
            GlobalProfiler.Shutdown();
        }
    }

    /// An early return still closes the scope, which is the reason to prefer using over a matched
    /// pair of calls.
    [Fact]
    public void UsingClosesTheScopeOnAnEarlyReturn()
    {
        Profiler profiler = new Profiler();
        profiler.Arm();
        GlobalProfiler.Init(profiler);
        try
        {
            GlobalProfiler.ProfileFrameBegin();
            ReturnsEarly();
            using (GlobalProfiler.ProfileScope("After"))
            {
            }

            GlobalProfiler.ProfileFrameEnd();

            FrameRecord? frame = profiler.LatestFrame;
            Assert.NotNull(frame);
            Assert.Equal(2, ScopeCount(frame));

            // The abandoned scope was closed, not left open.
            Assert.Equal(0, DepthOf(profiler, frame, "After"));
        }
        finally
        {
            GlobalProfiler.Shutdown();
        }
    }

    /// Installing replaces, and Shutdown leaves nothing installed.
    ///
    /// The Beef's case also checked that an OWNED profiler was deleted and a borrowed one left
    /// alone. There is no ownership here: the collector owns the profiler and it holds no
    /// unmanaged resource, so Init takes no `owns` flag and what is left is that installing
    /// replaces and the previous one keeps working.
    [Fact]
    public void InstallingReplacesAndShutdownLeavesNothingInstalled()
    {
        Profiler first = new Profiler();
        GlobalProfiler.Init(first);

        Profiler second = new Profiler();
        GlobalProfiler.Init(second);
        Assert.NotSame(first, GlobalProfiler.Current);
        Assert.Same(second, GlobalProfiler.Current);

        GlobalProfiler.Shutdown();
        Assert.False(GlobalProfiler.Has);
        Assert.Null(GlobalProfiler.Current);

        // The one it replaced still works: nothing took it away.
        first.BeginFrame();
        first.EndFrame();
    }

    /// Busy until the tick counter moves, so a scope has a duration it can see.
    private static void Spin()
    {
        long start = ProfileClock.Now();
        while (ProfileClock.Now() == start)
        {
        }
    }

    private static void ReturnsEarly()
    {
        using (GlobalProfiler.ProfileScope("Abandoned"))
        {
            return;
        }
    }

    private static int ScopeCount(FrameRecord frame)
    {
        int count = 0;
        foreach (ThreadFrame thread in frame.Threads)
        {
            count += thread.Scopes.Count;
        }

        return count;
    }

    private static int DepthOf(Profiler profiler, FrameRecord frame, string name)
    {
        foreach (ThreadFrame thread in frame.Threads)
        {
            foreach (ScopeEvent recorded in thread.Scopes)
            {
                if (profiler.NameOf(recorded.Name) == name)
                {
                    return (int)recorded.Depth;
                }
            }
        }

        return -1;
    }
}
