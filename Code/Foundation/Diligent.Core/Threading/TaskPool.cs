using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Threading;

namespace Diligent.Core;

/// A task's work, run on a worker: what it returns is the task's result.
public delegate Result TaskWork(TaskContext context);

/// A task's completion, run in Pump on the main thread with the work's result.
public delegate void TaskDone(Result result);

/// One line a task wrote, handed out by Pump.
public delegate void TaskLogLine(TaskHandle task, string line);

/// Where a task runs. Shared runs its tasks side by side; a lane from CreateLane runs one at a
/// time.
public enum TaskLane : uint
{
    Shared = 0,
}

public enum TaskState : byte
{
    Queued,
    Running,

    /// Its work returned success.
    Done,

    /// Its work returned an error.
    Failed,

    /// Dropped before it ran, or it stopped when told.
    Cancelled,
}

/// One submitted task: its state, its progress, and how to cancel it.
///
/// The Beef reference counted it, so that the pool could hold one reference until the Pump that
/// handed it back and whoever kept it longer could take another. The collector keeps it for as
/// long as anyone holds it, so AddRef and ReleaseRef are gone from this type and from every call
/// site; a handle kept past its Pump is simply still valid.
[SuppressMessage(
    "Design",
    "CA1001:Types that own disposable fields should be disposable",
    Justification = "A handle has no single owner to dispose it: the pool hands it back at the " +
        "Pump and a caller may keep it for as long as it likes, which is exactly what the Beef's " +
        "reference count was for. Its CancellationTokenSource holds nothing to release, since " +
        "nothing here registers a callback or takes its WaitHandle, and disposing it would make " +
        "Token throw for a caller still holding the handle.")]
public sealed class TaskHandle
{
    private readonly object m_gate = new object();
    private readonly CancellationTokenSource m_cancel = new CancellationTokenSource();
    private readonly List<string> m_log = [];

    private TaskWork? m_work;
    private TaskDone? m_done;
    private Result m_result = Result.Ok;
    private int m_state = (int)TaskState.Queued;
    private float m_fraction = -1.0f;
    private string m_step = string.Empty;
    private int m_stepIndex;
    private int m_stepCount;

    internal TaskHandle(string name, TaskLane lane, TaskWork work, TaskDone? done)
    {
        Name = name;
        Lane = lane;
        m_work = work;
        m_done = done;
    }

    public string Name { get; }

    public TaskLane Lane { get; }

    public TaskState State => (TaskState)Volatile.Read(ref m_state);

    public bool IsEnded
    {
        get
        {
            TaskState state = State;
            return state is TaskState.Done or TaskState.Failed or TaskState.Cancelled;
        }
    }

    /// What its work returned; meaningful once <see cref="IsEnded"/>.
    public Result Result => m_result;

    /// How far it has got, 0 to 1, as its work last said; below 0 when it has not said.
    public float Fraction
    {
        get
        {
            lock (m_gate)
            {
                return m_fraction;
            }
        }
    }

    /// What it is doing now ("Writing Rider.glb"), or empty. A string where the Beef appended to
    /// one the caller owned, since a C# string cannot be filled.
    public string Step
    {
        get
        {
            lock (m_gate)
            {
                return m_step;
            }
        }
    }

    /// Which step it is on, 0 based, of <see cref="StepCount"/> ("3 of 12"); a count of 0 says
    /// none.
    public int StepIndex
    {
        get
        {
            lock (m_gate)
            {
                return m_stepIndex;
            }
        }
    }

    public int StepCount
    {
        get
        {
            lock (m_gate)
            {
                return m_stepCount;
            }
        }
    }

    public bool IsCancelled => m_cancel.IsCancellationRequested;

    /// Its cancel token, for work it hands on (a cook). A value, so it stays good however long it
    /// is kept, where the Beef's was a reference counted object.
    public CancellationToken Token => m_cancel.Token;

    /// Tells it to stop: dropped if it has not started, told through its token if it has. Its
    /// completion will not run. Never waits (<see cref="TaskPool.Wait"/> does).
    public void Cancel() => m_cancel.Cancel();

    internal void SetProgress(float fraction, ReadOnlySpan<char> step)
    {
        lock (m_gate)
        {
            m_fraction = fraction;
            m_step = step.ToString();
        }
    }

    internal void SetFraction(float fraction)
    {
        lock (m_gate)
        {
            m_fraction = fraction;
        }
    }

    internal void SetStep(ReadOnlySpan<char> step, int index, int count)
    {
        lock (m_gate)
        {
            m_step = step.ToString();
            m_stepIndex = index;
            m_stepCount = count;
        }
    }

    internal void AddLogLine(string line)
    {
        lock (m_gate)
        {
            m_log.Add(line);
        }
    }

    /// The lines written since the last call, or null for none.
    internal List<string>? TakeLogLines()
    {
        lock (m_gate)
        {
            if (m_log.Count == 0)
            {
                return null;
            }

            List<string> lines = [.. m_log];
            m_log.Clear();
            return lines;
        }
    }

    /// The work, and never again: what its closure captured is released here, on the thread that
    /// ran it, which is what the Beef's delete of the delegate did.
    internal TaskWork? TakeWork()
    {
        TaskWork? work = m_work;
        m_work = null;
        return work;
    }

    /// Records how it ended.
    internal void Record(Result result, TaskState state)
    {
        m_result = result;
        Volatile.Write(ref m_state, (int)state);
    }

    internal void SetState(TaskState state) => Volatile.Write(ref m_state, (int)state);

    /// Runs the completion, on the pumping thread, and lets go of it: what IT captured is
    /// released there.
    internal void RunDone()
    {
        TaskDone? done = m_done;
        m_done = null;
        done?.Invoke(m_result);
    }

    /// Lets go of the completion without running it, for a task that was cancelled.
    internal void DropDone() => m_done = null;
}

/// What the work is given: its cancel token, and where it says how far it has got. Safe from the
/// worker; nothing here touches the main thread.
public sealed class TaskContext
{
    private readonly TaskHandle m_task;

    internal TaskContext(TaskHandle task)
    {
        m_task = task;
    }

    public bool IsCancelled => m_task.IsCancelled;

    public CancellationToken Token => m_task.Token;

    public void SetProgress(float fraction, ReadOnlySpan<char> step = default) =>
        m_task.SetProgress(fraction, step);

    /// How far, 0 to 1, keeping the step.
    public void SetFraction(float fraction) => m_task.SetFraction(fraction);

    /// What it does now, as step <paramref name="index"/> (0 based) of <paramref name="count"/>
    /// ("Writing Rider.glb", 3 of 12), keeping the fraction.
    public void SetStep(ReadOnlySpan<char> step, int index = 0, int count = 0) =>
        m_task.SetStep(step, index, count);

    /// A line for whoever pumps the pool (the editor's Console).
    public void Log(string line) => m_task.AddLogLine(line);
}

/// Long work off the frame, handed back on the main thread. The <see cref="JobSystem"/> is for the
/// frame's fan-out; a cook, an import read, a decode or an export runs here instead, on workers of
/// the pool's own, so it never holds a worker the frame's ParallelFor needs.
///
/// A task is a name and work (<see cref="TaskWork"/>) with an optional completion
/// (<see cref="TaskDone"/>). Submit returns its <see cref="TaskHandle"/>: its state, its progress,
/// and Cancel(). A task goes to a lane: tasks of one lane run one at a time in the order
/// submitted (a lane is a queue over the workers, not a thread), lanes run side by side, and the
/// shared lane runs its tasks side by side too.
///
/// The owner calls <see cref="Pump"/> once a frame on the main thread: it runs the completions of
/// the tasks finished since, in finishing order, and hands out their log lines. A cancelled task's
/// completion never runs, so an owner that cancels its tasks on its way out is never called back.
///
/// Cancelling is cooperative: a queued task is dropped without running; a running one sees
/// IsCancelled at its next check and returns ErrorCode.Cancelled. Cancel never waits;
/// <see cref="Wait"/> does, for the main thread that must have a task gone before it goes on.
///
/// A worker never touches what the main thread changes; it writes its result where its completion
/// reads it.
///
/// A pool of no workers (the web build, which has no threads) runs its queued tasks in Pump, one
/// at a time within a time budget, so the page draws between tasks.
///
/// The waits poll a counting semaphore with a short timeout, as the JobSystem's workers do, which
/// keeps a wake between a check and its wait from being lost.
///
/// Submit is the main thread's (or a completion's); everything else here is safe from any thread.
public sealed class TaskPool : IDisposable
{
    private readonly object m_lock = new object();

    /// A task became runnable, or the pool stops.
    private readonly SemaphoreSlim m_wake = new SemaphoreSlim(0);

    /// A task ended (<see cref="Wait"/>).
    private readonly SemaphoreSlim m_ended = new SemaphoreSlim(0);

    private readonly List<Lane> m_lanes = [];

    /// Ready for a worker, in order; running; ended, for Pump.
    private readonly List<TaskHandle> m_runnable = [];
    private readonly List<TaskHandle> m_running = [];
    private readonly List<TaskHandle> m_finished = [];

    private readonly List<Thread> m_workers = [];

    private volatile bool m_stopping;

    /// <paramref name="workerCount"/> 0 runs every task in Pump on the calling thread. The
    /// workers start with the first task, so a pool nothing uses costs no threads.
    public TaskPool(int workerCount)
    {
        WorkerCount = Math.Max(workerCount, 0);
        Lane shared = new Lane("Shared"); // TaskLane.Shared, never busy
        m_lanes.Add(shared);
    }

    /// The workers for long work: the logical cores less two (the frame keeps its threads), at
    /// least one and at most four (a big cook should not flood the disk and memory); none on the
    /// web build, which has no threads.
    public static int DefaultWorkerCount
    {
        get
        {
            if (OperatingSystem.IsBrowser())
            {
                return 0;
            }

            int cores = JobSystem.LogicalCoreCount;
            int spare = cores > 2 ? cores - 2 : 1;
            return Math.Min(spare, 4);
        }
    }

    public int WorkerCount { get; }

    /// How many worker threads have actually been started. They start with the first task, so a
    /// pool nothing uses costs no threads, and this is how that is observable.
    public int StartedWorkerCount
    {
        get
        {
            lock (m_lock)
            {
                return m_workers.Count;
            }
        }
    }

    /// Tasks submitted and not yet handed back by Pump.
    public int InFlight
    {
        get
        {
            lock (m_lock)
            {
                int count = m_runnable.Count + m_running.Count + m_finished.Count;
                foreach (Lane lane in m_lanes)
                {
                    count += lane.Queued.Count;
                }

                return count;
            }
        }
    }

    /// Cancels everything: what is queued is dropped, what runs is told, and waited for. No
    /// completion runs.
    public void Dispose()
    {
        lock (m_lock)
        {
            m_stopping = true;
            foreach (TaskHandle task in m_running)
            {
                task.Cancel();
            }

            DropQueued(m_runnable);
            foreach (Lane lane in m_lanes)
            {
                DropQueued(lane.Queued);
            }
        }

        // Every worker gets a wake, so none sleeps through the stop.
        if (m_workers.Count > 0)
        {
            _ = m_wake.Release(m_workers.Count);
        }

        foreach (Thread worker in m_workers)
        {
            worker.Join();
        }

        m_workers.Clear();
        m_finished.Clear(); // their completions go unrun
        m_wake.Dispose();
        m_ended.Dispose();
    }

    /// A lane whose tasks run one at a time, in the order submitted (the editor's build lane:
    /// nothing it runs races the content databases).
    public TaskLane CreateLane(string name)
    {
        lock (m_lock)
        {
            m_lanes.Add(new Lane(name));
            return (TaskLane)(m_lanes.Count - 1);
        }
    }

    /// Queues <paramref name="work"/> on <paramref name="lane"/>; <paramref name="done"/> runs in
    /// Pump on the main thread once it has ended, unless it was cancelled. Called on the main
    /// thread (or from a completion).
    ///
    /// The Beef took ownership of both delegates and deleted each on the thread that had used it.
    /// The collector owns them; what survives of that is that each is let go of as soon as it has
    /// run, so what it captured is not held until the next Pump.
    public TaskHandle Submit(
        string name, TaskWork work, TaskDone? done = null, TaskLane lane = TaskLane.Shared)
    {
        ArgumentNullException.ThrowIfNull(work);

        TaskHandle task = new TaskHandle(name, lane, work, done);

        lock (m_lock)
        {
            // The workers start with the first task. Started under the lock, where the Beef
            // started them before taking it: a worker that comes up goes straight for the lock
            // and so waits here, and everything about this list is then the lock's.
            while (m_workers.Count < WorkerCount)
            {
                Thread thread = new Thread(WorkerLoop)
                {
                    // So a pool nobody disposed cannot keep the process alive.
                    IsBackground = true,
                };
                m_workers.Add(thread);
                thread.Start();
            }

            Debug.Assert((int)lane < m_lanes.Count, "a lane this pool never made");
            Lane queue = m_lanes[(int)lane];
            if (lane == TaskLane.Shared || !queue.Busy)
            {
                queue.Busy = lane != TaskLane.Shared;
                m_runnable.Add(task);
            }
            else
            {
                queue.Queued.Add(task); // after the one it runs now
            }
        }

        _ = m_wake.Release();
        return task;
    }

    /// The main thread's once-a-frame call: the log lines written since (to
    /// <paramref name="log"/>, null: dropped), then the completions of the tasks ended since, in
    /// the order they ended. A pool of no workers first runs its queued tasks here, one at a time,
    /// for as long as <paramref name="budgetMs"/> allows (at least one).
    public void Pump(TaskLogLine? log = null, int budgetMs = 8)
    {
        if (WorkerCount == 0)
        {
            long started = Stopwatch.GetTimestamp();
            do
            {
                if (!RunOneInline())
                {
                    break;
                }
            }
            while (Stopwatch.GetElapsedTime(started).TotalMilliseconds < budgetMs);
        }

        List<TaskHandle> running = [];
        List<TaskHandle> finished = [];
        lock (m_lock)
        {
            running.AddRange(m_running);
            finished.AddRange(m_finished);
            m_finished.Clear();
        }

        foreach (TaskHandle task in running)
        {
            HandOutLog(task, log);
        }

        foreach (TaskHandle task in finished)
        {
            HandOutLog(task, log);
            if (!task.IsCancelled)
            {
                task.RunDone(); // may Submit more
            }
            else
            {
                task.DropDone();
            }
        }
    }

    /// Waits on the calling thread for <paramref name="task"/> to end. A task cancelled before it
    /// started ends at once; a running one ends at its next check. A pool of no workers runs the
    /// queue until it has. Its completion still runs in the next Pump (unless it was cancelled).
    public void Wait(TaskHandle task)
    {
        ArgumentNullException.ThrowIfNull(task);

        while (true)
        {
            lock (m_lock)
            {
                if (task.IsEnded)
                {
                    return;
                }

                if (task.State == TaskState.Queued && task.IsCancelled && DropIfQueued(task))
                {
                    return;
                }
            }

            if (WorkerCount != 0)
            {
                _ = m_ended.Wait(1);
                continue;
            }

            if (!RunOneInline())
            {
                return; // nothing left to run: it was never this pool's
            }
        }
    }

    /// Waits for every task to end, then pumps: the completions run here (tests; a host that must
    /// have its work done before it goes on). A pool of no workers runs them all here.
    public void Finish(TaskLogLine? log = null)
    {
        if (WorkerCount == 0)
        {
            while (RunOneInline())
            {
            }
        }
        else
        {
            while (true)
            {
                lock (m_lock)
                {
                    if (m_runnable.Count == 0 && m_running.Count == 0 && !AnyLaneQueued())
                    {
                        break;
                    }
                }

                _ = m_ended.Wait(1);
            }
        }

        Pump(log);
    }

    /// Cancels every task, queued and running: what has not started is dropped, what runs is
    /// told. Never waits; <see cref="Finish"/> then waits for those running, and runs no cancelled
    /// completion (an owner closing what the tasks use: a project, a session).
    public void CancelAll()
    {
        lock (m_lock)
        {
            foreach (TaskHandle task in m_running)
            {
                task.Cancel();
            }

            foreach (TaskHandle task in m_runnable)
            {
                task.Cancel();
            }

            foreach (Lane lane in m_lanes)
            {
                foreach (TaskHandle task in lane.Queued)
                {
                    task.Cancel();
                }
            }
        }
    }

    /// Whether <paramref name="lane"/> has a task queued or running (the editor gates project
    /// changes on its build lane).
    public bool IsLaneBusy(TaskLane lane)
    {
        lock (m_lock)
        {
            return (int)lane < m_lanes.Count && m_lanes[(int)lane].Busy;
        }
    }

    /// The task <paramref name="lane"/> runs now (null when none): what a progress view shows.
    public TaskHandle? RunningIn(TaskLane lane)
    {
        lock (m_lock)
        {
            foreach (TaskHandle task in m_running)
            {
                if (task.Lane == lane)
                {
                    return task;
                }
            }

            return null;
        }
    }

    /// Whether a lane has a task waiting behind the one it runs (m_lock held).
    private bool AnyLaneQueued()
    {
        foreach (Lane lane in m_lanes)
        {
            if (lane.Queued.Count > 0)
            {
                return true;
            }
        }

        return false;
    }

    /// Drops every task in <paramref name="queue"/> unrun, its result Cancelled (m_lock held).
    private static void DropQueued(List<TaskHandle> queue)
    {
        foreach (TaskHandle task in queue)
        {
            task.Cancel();
            task.Record(ErrorCode.Cancelled, TaskState.Cancelled);
        }

        queue.Clear();
    }

    /// The next runnable task (m_lock held): one cancelled before it started ends here, unrun, and
    /// the next is taken. Null when none is runnable.
    private TaskHandle? TakeRunnable()
    {
        while (m_runnable.Count > 0)
        {
            TaskHandle task = m_runnable[0];
            m_runnable.RemoveAt(0);
            if (task.IsCancelled)
            {
                m_running.Add(task); // End takes it from there
                End(task, ErrorCode.Cancelled);
                continue;
            }

            task.SetState(TaskState.Running);
            m_running.Add(task);
            return task;
        }

        return null;
    }

    /// Runs <paramref name="task"/>'s work on this thread, with the profiler's hooks around it, by
    /// its name.
    private static Result Run(TaskHandle task)
    {
        JobHooks? hooks = JobHooks.Current;
        bool began = hooks?.BeginTask is not null && hooks.BeginTask(task.Name);

        TaskWork? work = task.TakeWork();
        Result result = work is null ? Result.Ok : work(new TaskContext(task));

        if (began && hooks!.End is not null)
        {
            hooks.End();
        }

        return result;
    }

    /// Records how <paramref name="task"/> ended and lets its lane run its next (m_lock held).
    private void End(TaskHandle task, Result result)
    {
        TaskState state = TaskState.Done;
        if (result.TryGetError(out ErrorCode error))
        {
            state = error == ErrorCode.Cancelled ? TaskState.Cancelled : TaskState.Failed;
        }

        task.Record(result, state);
        _ = m_running.Remove(task);
        m_finished.Add(task);

        if (task.Lane != TaskLane.Shared)
        {
            Lane lane = m_lanes[(int)task.Lane];
            if (lane.Queued.Count == 0)
            {
                lane.Busy = false;
            }
            else
            {
                m_runnable.Add(lane.Queued[0]);
                lane.Queued.RemoveAt(0);
                _ = m_wake.Release();
            }
        }

        _ = m_ended.Release();
    }

    /// Ends a cancelled <paramref name="task"/> that has not started, wherever it waits (m_lock
    /// held).
    private bool DropIfQueued(TaskHandle task)
    {
        int at = m_runnable.IndexOf(task);
        if (at >= 0)
        {
            m_runnable.RemoveAt(at);
            m_running.Add(task); // End takes it from there, and its lane's next becomes runnable
            End(task, ErrorCode.Cancelled);
            return true;
        }

        foreach (Lane lane in m_lanes)
        {
            int queued = lane.Queued.IndexOf(task);
            if (queued < 0)
            {
                continue;
            }

            lane.Queued.RemoveAt(queued);
            task.Record(ErrorCode.Cancelled, TaskState.Cancelled);
            m_finished.Add(task);
            _ = m_ended.Release();
            return true;
        }

        return false;
    }

    /// A pool of no workers: runs the next runnable task here. False when none was.
    private bool RunOneInline()
    {
        TaskHandle? task;
        lock (m_lock)
        {
            task = TakeRunnable();
        }

        if (task is null)
        {
            return false;
        }

        Result result = Run(task);
        lock (m_lock)
        {
            End(task, result);
        }

        return true;
    }

    private void WorkerLoop()
    {
        ThreadNames.SetCurrent("Task worker");
        while (true)
        {
            TaskHandle? task;
            lock (m_lock)
            {
                task = TakeRunnable();
            }

            if (task is null)
            {
                if (m_stopping)
                {
                    return;
                }

                _ = m_wake.Wait(5);
                continue;
            }

            Result result = Run(task);
            lock (m_lock)
            {
                End(task, result);
            }
        }
    }

    /// <paramref name="task"/>'s log lines written since, to <paramref name="log"/> (null:
    /// dropped).
    private static void HandOutLog(TaskHandle task, TaskLogLine? log)
    {
        List<string>? lines = task.TakeLogLines();
        if (lines is null || log is null)
        {
            return;
        }

        foreach (string line in lines)
        {
            log(task, line);
        }
    }

    private sealed class Lane
    {
        public Lane(string name)
        {
            Name = name;
        }

        public string Name { get; }

        /// Behind the one it has runnable or running.
        public List<TaskHandle> Queued { get; } = [];

        /// A task of it runnable or running.
        public bool Busy { get; set; }
    }
}
