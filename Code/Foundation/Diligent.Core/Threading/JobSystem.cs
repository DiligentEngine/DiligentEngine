using System;
using System.Collections.Generic;
using System.Threading;

namespace Diligent.Core;

/// A stackless work-stealing job system: a fixed worker pool with per-worker deques, ParallelFor
/// fan-out, and counter-based dependencies.
///
/// No fibers. The parallelism this serves is broad data-parallel fan-out plus a few dependent
/// stages, and fibers do not translate to WASM.
///
/// The load-bearing property is CALLER PARTICIPATION: a thread that waits runs jobs itself rather
/// than blocking. That keeps the calling thread busy, keeps the main thread from blocking
/// indefinitely under WASM, and gives a correct single-threaded fallback for free when the worker
/// count is zero, since the caller then runs everything.
///
/// It is NOT the framework's thread pool or Task. Neither gives caller participation, nor a
/// stable slot per worker to index per-worker scratch with, and both decide for themselves how
/// many threads to run; this pool's whole job is that the frame owns those three things.
///
/// The pool is ordinarily constructible and passed like any other dependency. A managed
/// process-wide instance also exists, in <see cref="GlobalJobSystem"/>, for the call sites that
/// threading a pool through would cost more than it buys.
///
/// A thread with nothing to run sleeps until something it could act on happens: a job is
/// scheduled, the counter it waits on reaches zero, every job is done, or the pool stops. Nothing
/// wakes on a timer, so an idle pool costs no processor time; a pool that polled woke each worker
/// a thousand times a second, and two idle pools of nineteen held two and a half cores. A wake
/// is a generation number: a thread reads it before it looks for work and sleeps only while it is
/// unchanged, so a wake that lands between the look and the sleep is not lost.
public sealed class JobSystem : IDisposable
{
    /// Passed as the worker count to pick logical cores minus one. This is the default.
    ///
    /// A separate sentinel rather than zero, so a caller CAN ask for a pool with no workers at
    /// all. That configuration is not a curiosity: it is single-threaded WASM, and it is the one
    /// path where caller participation is load bearing rather than merely efficient. It is worth
    /// being able to name, and worth being able to test on a desktop with cores to spare, so zero
    /// means zero.
    public const int Auto = -1;

    /// The slot of the calling thread, and which pool it belongs to.
    ///
    /// Keyed on the pool, not on a bare thread-local index, which goes wrong once two pools
    /// exist: a worker of a four-worker pool submitting to a two-worker pool would index a deque
    /// that is not there. The owning pool is identified by a never-reused id rather than by
    /// reference, because the Beef's freed pool could hand its address to the next one; the id
    /// keeps that true here without depending on how the collector reuses memory.
    [ThreadStatic]
    private static int t_slotOwnerId;

    [ThreadStatic]
    private static int t_slot;

    private static int s_nextId;

    private readonly int m_id = Interlocked.Increment(ref s_nextId);
    private readonly int m_workerCount;
    private readonly List<Deque> m_deques = [];
    private readonly object m_externalLock = new object();
    private readonly List<JobItem> m_external = [];
    private readonly List<Thread> m_workers = [];
    private readonly object m_sleepLock = new object();

    private int m_pending;
    private int m_nextExternal;
    private int m_generation;
    private int m_sleepers;
    private long m_wakes;
    private volatile bool m_stop;

    /// A negative worker count picks logical cores minus one. Zero is a pool with no workers,
    /// which is valid: every wait then runs inline on the calling thread.
    public JobSystem(int workerCount = Auto)
    {
        int count = workerCount;
        if (count < 0)
        {
            count = LogicalCoreCount > 1 ? LogicalCoreCount - 1 : 0;
        }

        m_workerCount = count;

        for (int i = 0; i < count; i++)
        {
            m_deques.Add(new Deque());
        }

        for (int i = 0; i < count; i++)
        {
            int index = i;
            Thread thread = new Thread(() => WorkerLoop(index))
            {
                // So a pool nobody disposed cannot keep the process alive.
                IsBackground = true,
            };
            m_workers.Add(thread);
            thread.Start();
        }
    }

    /// The Beef asked the platform, because its corlib's processor count was a compile-time
    /// constant of 8 whatever the machine. This framework answers for the machine, and never with
    /// less than one.
    public static int LogicalCoreCount => Environment.ProcessorCount;

    public int WorkerCount => m_workerCount;

    /// The number of distinct slots a body may run on: one per worker plus one for any non-worker
    /// thread. Size per-worker scratch by this and index it with <see cref="CurrentSlot"/>.
    public int SlotCount => m_workerCount + 1;

    /// How many times a sleeping thread of this pool has woken. Nothing wakes an idle pool.
    internal long WakeCount => Interlocked.Read(ref m_wakes);

    /// The calling thread's slot: its worker index, or <see cref="WorkerCount"/> for any
    /// non-worker. Stable for the duration of a job, so it can index per-worker scratch without
    /// locking.
    public int CurrentSlot
    {
        get
        {
            int self = SelfSlot();
            return self >= 0 ? self : m_workerCount;
        }
    }

    /// Joins every worker. The Beef also freed the delegates of whatever was still queued, since
    /// it owned them; the collector takes those now.
    public void Dispose()
    {
        m_stop = true;
        Wake();

        foreach (Thread worker in m_workers)
        {
            worker.Join();
        }

        m_workers.Clear();
    }

    /// Runs work sometime on the pool, optionally signalling a counter on completion.
    ///
    /// The counter is CALLER SEEDED: this does not add to it. Seed it with the number of jobs
    /// about to be submitted against it. Adding here would read better at the call site, but it
    /// would make a pre-seeded gate impossible to express.
    public void Submit(Action work, Counter? signal = null)
    {
        ArgumentNullException.ThrowIfNull(work);
        Schedule(new JobItem(work, signal));
    }

    /// Runs work only once <paramref name="dep"/> reaches zero. If it is already zero the work is
    /// scheduled immediately.
    ///
    /// <paramref name="signal"/> is caller seeded, as in <see cref="Submit"/>.
    public void SubmitAfter(Counter dep, Action work, Counter? signal = null)
    {
        ArgumentNullException.ThrowIfNull(dep);
        ArgumentNullException.ThrowIfNull(work);

        JobItem job = new JobItem(work, signal);
        bool runNow;
        lock (dep.Gate)
        {
            runNow = dep.Value == 0;
            if (!runNow)
            {
                dep.Continuations.Add(job);
            }
        }

        if (runNow)
        {
            Schedule(job);
        }
    }

    /// Runs body(i) for i in [0, count) across the pool, blocking with caller participation until
    /// all are done. A grain size of zero picks one automatically.
    public void ParallelFor(int count, Action<int> body, int grainSize = 0)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (count == 0)
        {
            return;
        }

        int workers = m_workerCount > 0 ? m_workerCount : 1;
        int grain = grainSize;
        if (grain == 0)
        {
            // Roughly four chunks per worker, for load balancing, and never zero.
            grain = (count + (4 * workers) - 1) / (4 * workers);
            if (grain == 0)
            {
                grain = 1;
            }
        }

        int chunks = (count + grain - 1) / grain;

        Counter done = new Counter(chunks);
        for (int c = 0; c < chunks; c++)
        {
            int begin = c * grain;
            int end = begin + grain < count ? begin + grain : count;
            Submit(
                () =>
                {
                    for (int i = begin; i < end; i++)
                    {
                        body(i);
                    }
                },
                done);
        }

        Wait(done);
    }

    /// Runs jobs until the counter reaches zero. The calling thread is a worker for the duration.
    ///
    /// The Beef ended with a fence: it took the counter's lock, so that a caller destroying the
    /// counter right after this returned could not free it underneath the thread that had just
    /// driven the count to zero inside that lock. Nothing can free it here, so the fence is gone.
    public void Wait(Counter counter)
    {
        ArgumentNullException.ThrowIfNull(counter);

        while (counter.Value != 0)
        {
            int generation = Volatile.Read(ref m_generation);
            if (RunOneJob())
            {
                continue;
            }

            // Nothing to run: the rest is running elsewhere. The counter wakes this pool when it
            // reaches zero, whichever pool ran its last job.
            lock (counter.Gate)
            {
                if (counter.Count == 0)
                {
                    return;
                }

                if (!counter.Waiters.Contains(this))
                {
                    counter.Waiters.Add(this);
                }
            }

            Sleep(generation);
        }
    }

    /// Runs jobs until every submitted job has completed.
    public void WaitForAll()
    {
        while (Volatile.Read(ref m_pending) != 0)
        {
            int generation = Volatile.Read(ref m_generation);
            if (RunOneJob())
            {
                continue;
            }

            if (Volatile.Read(ref m_pending) == 0)
            {
                return;
            }

            Sleep(generation);
        }
    }

    /// This thread's worker index within THIS pool, or -1 if it is not one of its workers.
    private int SelfSlot() => t_slotOwnerId == m_id ? t_slot : -1;

    private void Schedule(JobItem job)
    {
        _ = Interlocked.Increment(ref m_pending);

        if (m_workerCount == 0)
        {
            // No workers: park on the external list, which a waiting caller drains.
            lock (m_externalLock)
            {
                m_external.Add(job);
            }

            Wake();
            return;
        }

        int self = SelfSlot();
        int target = self >= 0
            ? self
            : (int)((uint)Interlocked.Increment(ref m_nextExternal) % (uint)m_workerCount);

        Deque deque = m_deques[target];
        lock (deque.Lock)
        {
            deque.Items.Add(job);
        }

        Wake();
    }

    /// Wakes every thread of this pool that sleeps, to look again.
    ///
    /// The generation is raised before the sleepers are read, and a sleeper is counted before it
    /// reads the generation, both with full fences: either this sees the sleeper and pulses it, or
    /// the sleeper sees the new generation and does not sleep.
    private void Wake()
    {
        _ = Interlocked.Increment(ref m_generation);
        if (Volatile.Read(ref m_sleepers) == 0)
        {
            return;
        }

        lock (m_sleepLock)
        {
            Monitor.PulseAll(m_sleepLock);
        }
    }

    /// Sleeps until the generation moves on from <paramref name="generation"/>, read before the
    /// caller last looked for work.
    private void Sleep(int generation)
    {
        lock (m_sleepLock)
        {
            _ = Interlocked.Increment(ref m_sleepers);
            try
            {
                while (Volatile.Read(ref m_generation) == generation)
                {
                    _ = Monitor.Wait(m_sleepLock);
                }
            }
            finally
            {
                _ = Interlocked.Decrement(ref m_sleepers);
            }
        }

        _ = Interlocked.Increment(ref m_wakes);
    }

    /// Runs one job if there is one: own deque last-in-first-out, else steal oldest-first from the
    /// others, else the external list.
    private bool RunOneJob()
    {
        if (!TryGetJob(out JobItem job))
        {
            return false;
        }

        RunJob(job);
        return true;
    }

    private bool TryGetJob(out JobItem outJob)
    {
        outJob = default;
        int self = SelfSlot();

        // Own deque, last in first out, which is the cache-friendly end.
        if (self >= 0)
        {
            Deque own = m_deques[self];
            lock (own.Lock)
            {
                if (own.Items.Count > 0)
                {
                    outJob = own.Items[^1];
                    own.Items.RemoveAt(own.Items.Count - 1);
                    return true;
                }
            }
        }

        // Steal from the others, oldest first: the least contended end.
        for (int k = 0; k < m_workerCount; k++)
        {
            if (self >= 0 && k == self)
            {
                continue;
            }

            Deque other = m_deques[k];
            lock (other.Lock)
            {
                if (other.Items.Count > 0)
                {
                    outJob = other.Items[0];
                    other.Items.RemoveAt(0);
                    return true;
                }
            }
        }

        // Non-worker submissions, and the zero-worker fallback.
        lock (m_externalLock)
        {
            if (m_external.Count > 0)
            {
                outJob = m_external[0];
                m_external.RemoveAt(0);
                return true;
            }
        }

        return false;
    }

    private void RunJob(JobItem job)
    {
        JobHooks? hooks = JobHooks.Current;
        bool began = hooks?.Begin is not null && hooks.Begin();
        job.Work();
        if (began && hooks!.End is not null)
        {
            hooks.End();
        }

        // The completion signal is handled BEFORE this job leaves m_pending, because a
        // continuation joins m_pending before its predecessor leaves it. Otherwise m_pending could
        // momentarily read zero while a dependent is still to come, and WaitForAll would return
        // early.
        if (job.Signal is Counter signal)
        {
            List<JobItem>? ready = null;
            List<JobSystem>? waiters = null;

            // Decremented inside the lock, as the Beef did, so that the one-to-zero transition and
            // the continuations it releases are one step: a continuation added by another thread
            // either lands before that transition and is released here, or sees a zero counter
            // and schedules itself.
            lock (signal.Gate)
            {
                if (Interlocked.Decrement(ref signal.Count) == 0)
                {
                    if (signal.Continuations.Count > 0)
                    {
                        ready = [.. signal.Continuations];
                        signal.Continuations.Clear();
                    }

                    if (signal.Waiters.Count > 0)
                    {
                        waiters = [.. signal.Waiters];
                        signal.Waiters.Clear();
                    }
                }
            }

            if (ready is not null)
            {
                foreach (JobItem continuation in ready)
                {
                    Schedule(continuation);
                }
            }

            if (waiters is not null)
            {
                foreach (JobSystem waiter in waiters)
                {
                    waiter.Wake();
                }
            }
        }

        if (Interlocked.Decrement(ref m_pending) == 0)
        {
            Wake(); // a WaitForAll
        }
    }

    private void WorkerLoop(int index)
    {
        t_slotOwnerId = m_id;
        t_slot = index;
        ThreadNames.SetCurrent($"Worker {index}");

        while (true)
        {
            int generation = Volatile.Read(ref m_generation);
            if (RunOneJob())
            {
                continue;
            }

            // Stopping: a job submitted before the stop is still run, and once a worker has seen
            // the stop it never sleeps again, so the stop's one wake reaches every worker.
            if (m_stop)
            {
                if (!HasAnyWork())
                {
                    return;
                }

                continue;
            }

            Sleep(generation);
        }
    }

    private bool HasAnyWork()
    {
        for (int k = 0; k < m_workerCount; k++)
        {
            Deque deque = m_deques[k];
            lock (deque.Lock)
            {
                if (deque.Items.Count > 0)
                {
                    return true;
                }
            }
        }

        lock (m_externalLock)
        {
            return m_external.Count > 0;
        }
    }

    private sealed class Deque
    {
        public object Lock { get; } = new object();

        public List<JobItem> Items { get; } = [];
    }
}
