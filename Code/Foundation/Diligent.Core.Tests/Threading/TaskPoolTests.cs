namespace Diligent.Core.Tests;

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using Xunit;
using Math = Diligent.Core.Math;

/// The task pool: long work off the frame, its completions on the pumping thread; lanes one at a
/// time, the shared lane side by side; cancelling, waiting, progress and log; going away.
///
/// A handle is kept by holding it, where the Beef had to AddRef it: the collector keeps what
/// anyone holds.
///
/// The collection is shared with the job system's tests, because both install job hooks, which
/// are process-wide.
[Collection(ThreadingCollection.Name)]
public class TaskPoolTests
{
    /// Spins (yielding) until <paramref name="ready"/> holds or about two seconds pass; false on
    /// the timeout, so a broken pool fails a check instead of hanging the suite.
    private static bool Eventually(Func<bool> ready)
    {
        long started = Stopwatch.GetTimestamp();
        while (!ready())
        {
            if (Stopwatch.GetElapsedTime(started).TotalMilliseconds > 2000)
            {
                return false;
            }

            _ = Thread.Yield();
        }

        return true;
    }

    [Fact]
    public void WithNoWorkersTasksRunInPumpInOrderAndWaitRunsTheQueueUntilItsTaskEnds()
    {
        using TaskPool pool = new TaskPool(0);
        List<int> order = [];
        List<int> completed = [];

        TaskHandle first = pool.Submit(
            "first",
            context =>
            {
                order.Add(1);
                return Result.Ok;
            },
            result => completed.Add(1));

        TaskHandle second = pool.Submit(
            "second",
            context =>
            {
                order.Add(2);
                return Result.Ok;
            });

        Assert.Equal(TaskState.Queued, first.State);
        Assert.Empty(order);

        pool.Wait(second); // runs the queue here until `second` has ended
        Assert.Equal(2, order.Count);
        Assert.Equal(1, order[0]);
        Assert.Equal(TaskState.Done, second.State);
        Assert.Empty(completed);

        pool.Pump();
        Assert.Equal(1, Assert.Single(completed));

        TaskHandle third = pool.Submit("third", context => ErrorCode.NotFound);
        pool.Pump(); // runs it within the budget
        Assert.Equal(TaskState.Failed, third.State);
        Assert.True(third.Result.TryGetError(out ErrorCode error));
        Assert.Equal(ErrorCode.NotFound, error);
    }

    [Fact]
    public void ATaskCancelledBeforeItStartsIsDroppedUnrunAndItsCompletionNeverRuns()
    {
        using TaskPool pool = new TaskPool(0);
        bool ran = false;
        bool completed = false;

        TaskHandle task = pool.Submit(
            "dropped",
            context =>
            {
                ran = true;
                return Result.Ok;
            },
            result => completed = true);

        task.Cancel();
        pool.Wait(task);
        Assert.Equal(TaskState.Cancelled, task.State);
        pool.Pump();
        Assert.False(ran);
        Assert.False(completed);
    }

    [Fact]
    public void ProgressAndLogLinesFromTheWorkReachThePumpingThread()
    {
        using TaskPool pool = new TaskPool(0);
        TaskHandle reporting = pool.Submit(
            "reporting",
            context =>
            {
                context.SetProgress(0.5f, "Halfway");
                context.Log("half done");
                return Result.Ok;
            });

        List<string> lines = [];
        pool.Pump((task, line) =>
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"{task.Name}: {line}")));

        Assert.Equal(0.5f, reporting.Fraction, 1e-6f);
        Assert.Equal("Halfway", reporting.Step);

        TaskHandle stepped = pool.Submit(
            "stepped",
            context =>
            {
                context.SetFraction(0.25f);
                context.SetStep("Writing Rider.glb", 2, 12);
                return Result.Ok;
            });

        pool.Pump();
        Assert.Equal(0.25f, stepped.Fraction, 1e-6f);
        Assert.Equal("Writing Rider.glb", stepped.Step);
        Assert.Equal(2, stepped.StepIndex);
        Assert.Equal(12, stepped.StepCount);
        Assert.Equal("reporting: half done", Assert.Single(lines));
    }

    [Fact]
    public void ACompletionMaySubmitMore()
    {
        using TaskPool pool = new TaskPool(0);
        int stage = 0;

        _ = pool.Submit(
            "one",
            context => Result.Ok,
            result =>
            {
                stage = 1;
                _ = pool.Submit("two", context => Result.Ok, next => stage = 2);
            });

        pool.Pump();
        Assert.Equal(1, stage);
        pool.Pump();
        Assert.Equal(2, stage);
    }

    [Fact]
    public void WorkRunsOnAWorkerNeverThePumpingThreadItsCompletionRunsOnThePumpingThread()
    {
        using TaskPool pool = new TaskPool(2);
        Assert.Equal(2, pool.WorkerCount);

        int main = Environment.CurrentManagedThreadId;
        int ranOn = 0;
        int completedOn = 0;

        TaskHandle task = pool.Submit(
            "off",
            context =>
            {
                Volatile.Write(ref ranOn, Environment.CurrentManagedThreadId);
                return Result.Ok;
            },
            result => completedOn = Environment.CurrentManagedThreadId);

        pool.Wait(task);
        Assert.Equal(TaskState.Done, task.State);
        Assert.NotEqual(main, Volatile.Read(ref ranOn));
        Assert.Equal(0, completedOn);
        pool.Pump();
        Assert.Equal(main, completedOn);
    }

    [Fact]
    public void ALaneRunsItsTasksOneAtATimeInOrderTheSharedLaneRunsThemSideBySide()
    {
        using TaskPool pool = new TaskPool(3);
        TaskLane lane = pool.CreateLane("build");
        object guard = new object();
        int inside = 0;
        int most = 0;
        List<int> order = [];

        TaskHandle? last = null;
        for (int i = 0; i < 6; i++)
        {
            int which = i;
            last = pool.Submit(
                "serial",
                context =>
                {
                    lock (guard)
                    {
                        inside++;
                        most = Math.Max(most, inside);
                        order.Add(which);
                    }

                    for (int spin = 0; spin < 200; spin++)
                    {
                        _ = Thread.Yield();
                    }

                    lock (guard)
                    {
                        inside--;
                    }

                    return Result.Ok;
                },
                null,
                lane);
        }

        Assert.True(pool.IsLaneBusy(lane));
        pool.Wait(last!);

        lock (guard)
        {
            Assert.Equal(1, most);
            Assert.Equal(6, order.Count);
            for (int i = 0; i < 6; i++)
            {
                Assert.Equal(i, order[i]);
            }
        }

        pool.Pump();
        Assert.False(pool.IsLaneBusy(lane));

        // Two shared tasks that each wait to see the other running: they finish only side by side.
        int arrived = 0;
        TaskHandle a = pool.Submit(
            "a",
            context =>
            {
                _ = Interlocked.Increment(ref arrived);
                return Eventually(() => Volatile.Read(ref arrived) >= 2)
                    ? Result.Ok
                    : ErrorCode.Unknown;
            });

        TaskHandle b = pool.Submit(
            "b",
            context =>
            {
                _ = Interlocked.Increment(ref arrived);
                return Eventually(() => Volatile.Read(ref arrived) >= 2)
                    ? Result.Ok
                    : ErrorCode.Unknown;
            });

        pool.Wait(a);
        pool.Wait(b);
        Assert.Equal(TaskState.Done, a.State);
        Assert.Equal(TaskState.Done, b.State);
    }

    [Fact]
    public void ARunningTaskStopsWhenCancelledOneQueuedBehindItInItsLaneIsDroppedAtOnceByWait()
    {
        using TaskPool pool = new TaskPool(1);
        TaskLane lane = pool.CreateLane("build");
        bool started = false;
        bool completed = false;

        TaskHandle running = pool.Submit(
            "long",
            context =>
            {
                Volatile.Write(ref started, true);
                while (!context.IsCancelled)
                {
                    _ = Thread.Yield();
                }

                return ErrorCode.Cancelled;
            },
            result => completed = true,
            lane);

        bool queuedRan = false;
        TaskHandle queued = pool.Submit(
            "behind",
            context =>
            {
                queuedRan = true;
                return Result.Ok;
            },
            null,
            lane);

        Assert.True(Eventually(() => Volatile.Read(ref started)));

        queued.Cancel();
        pool.Wait(queued); // dropped from its lane without waiting for the one running
        Assert.Equal(TaskState.Cancelled, queued.State);
        Assert.Equal(TaskState.Running, running.State);

        running.Cancel();
        pool.Wait(running);
        Assert.Equal(TaskState.Cancelled, running.State);
        pool.Pump();
        Assert.False(completed);
        Assert.False(queuedRan);
        Assert.False(pool.IsLaneBusy(lane));
    }

    [Fact]
    public void GoingAwayCancelsWhatRunsDropsWhatWaitsAndCallsNoCompletion()
    {
        bool started = false;
        bool sawCancel = false;
        bool completed = false;
        bool queuedRan = false;

        using (TaskPool pool = new TaskPool(1))
        {
            _ = pool.Submit(
                "long",
                context =>
                {
                    Volatile.Write(ref started, true);
                    while (!context.IsCancelled)
                    {
                        _ = Thread.Yield();
                    }

                    Volatile.Write(ref sawCancel, true);
                    return ErrorCode.Cancelled;
                },
                result => completed = true);

            _ = pool.Submit(
                "waiting",
                context =>
                {
                    queuedRan = true;
                    return Result.Ok;
                });

            Assert.True(Eventually(() => Volatile.Read(ref started)));
        }

        Assert.True(Volatile.Read(ref sawCancel));
        Assert.False(queuedRan);
        Assert.False(completed);
    }

    /// Finish waits for every task, then hands them back; InFlight counts what is not handed back
    /// yet. The workers start with the first task.
    [Fact]
    public void FinishWaitsForEveryTaskThenHandsThemBackInFlightCountsWhatIsNotHandedBackYet()
    {
        foreach (int workers in new[] { 0, 2 })
        {
            using TaskPool pool = new TaskPool(workers);
            Assert.Equal(workers, pool.WorkerCount);
            Assert.Equal(0, pool.StartedWorkerCount);

            TaskLane lane = pool.CreateLane("serial");
            int ran = 0;
            int completed = 0;

            for (int i = 0; i < 3; i++)
            {
                _ = pool.Submit(
                    "shared",
                    context =>
                    {
                        _ = Interlocked.Increment(ref ran);
                        return Result.Ok;
                    },
                    result => completed++);
            }

            for (int i = 0; i < 3; i++)
            {
                _ = pool.Submit(
                    "lane",
                    context =>
                    {
                        _ = Interlocked.Increment(ref ran);
                        return Result.Ok;
                    },
                    result => completed++,
                    lane);
            }

            Assert.Equal(6, pool.InFlight);
            Assert.Equal(workers, pool.StartedWorkerCount);

            pool.Finish();
            Assert.Equal(6, Volatile.Read(ref ran));
            Assert.Equal(6, completed);
            Assert.Equal(0, pool.InFlight);
        }
    }

    /// CancelAll drops what waits and tells what runs; Finish then waits, and no cancelled
    /// completion runs.
    [Fact]
    public void CancelAllDropsWhatWaitsAndTellsWhatRunsFinishThenWaitsAndNoCancelledCompletionRuns()
    {
        foreach (int workers in new[] { 0, 2 })
        {
            using TaskPool pool = new TaskPool(workers);
            TaskLane lane = pool.CreateLane("serial");
            bool started = false;
            int completed = 0;

            _ = pool.Submit(
                "long",
                context =>
                {
                    Volatile.Write(ref started, true);
                    while (!context.IsCancelled)
                    {
                        _ = Thread.Yield();
                    }

                    return ErrorCode.Cancelled;
                },
                result => completed++,
                lane);

            bool queuedRan = false;
            _ = pool.Submit(
                "behind",
                context =>
                {
                    queuedRan = true;
                    return Result.Ok;
                },
                result => completed++,
                lane);

            if (workers > 0)
            {
                Assert.True(Eventually(() => Volatile.Read(ref started)));
            }

            pool.CancelAll();
            pool.Finish();
            Assert.False(queuedRan);
            Assert.Equal(0, completed);
            Assert.Equal(0, pool.InFlight);
            Assert.False(pool.IsLaneBusy(lane));
        }
    }

    [Fact]
    public void TheDefaultWorkerCountLeavesTheFrameItsThreads()
    {
        int count = TaskPool.DefaultWorkerCount;
        Assert.InRange(count, 1, 4);
    }

    /// The job hooks bracket each task by its name, and end only what they opened: how the
    /// profiler shows a task, as a scope named for it, not as a nameless job.
    [Fact]
    public void TheJobHooksBracketEachTaskByItsNameAndEndOnlyWhatTheyOpened()
    {
        List<string> names = [];
        int taskEnds = 0;
        int jobBegins = 0;

        // What BeginTask answers: true opened a scope.
        bool taskAnswer = true;
        JobHooks hooks = new JobHooks(
            () =>
            {
                jobBegins++;
                return true;
            },
            () => taskEnds++,
            name =>
            {
                names.Add(name);
                return taskAnswer;
            });
        JobHooks.Set(hooks);
        try
        {
            using TaskPool pool = new TaskPool(0); // tasks run here, in Finish
            _ = pool.Submit("Content sweep", context => Result.Ok);
            _ = pool.Submit("Reading Rider.glb", context => Result.Ok);
            pool.Finish();
            Assert.Equal(["Content sweep", "Reading Rider.glb"], names);
            Assert.Equal(2, taskEnds);
            Assert.True(jobBegins == 0, "a task is not a job");

            taskAnswer = false; // a begin that opened nothing is not ended
            _ = pool.Submit("Thumbnail", context => Result.Ok);
            pool.Finish();
            Assert.Equal(3, names.Count);
            Assert.Equal(2, taskEnds);
        }
        finally
        {
            JobHooks.Set(null);
        }
    }
}
