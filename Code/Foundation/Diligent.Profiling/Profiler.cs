using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using Diligent.Core;

namespace Diligent.Profiling;

/// The capture store every profiler view reads. Threads record the scopes they finish into rings
/// of their own, without a lock; at the end of each frame the frame thread gathers them into a
/// FRAME RECORD and keeps the last few seconds of records. A record refers to nothing in the
/// process (names are ids into a table, threads are indices), so the same record can be saved to a
/// capture file or sent to another process and mean the same there.
///
/// Recording costs a branch until something ARMS the profiler (a view, a capture, the P key);
/// arms are counted, so two watchers keep it on until both let go.
///
/// An ordinary object rather than a singleton, so a test can hold its own; the process wide one
/// instrumentation reaches for is installed beside it (GlobalProfiler).
///
/// Threads: any thread may record scopes and intern names. Everything else (frames, counters, GPU
/// passes, reading records and tables) belongs to the FRAME THREAD, the one calling BeginFrame.
public sealed class Profiler
{
    /// About five seconds at 60 frames a second.
    public const uint DefaultHistory = 300;

    /// Scopes a frame thread, and any other thread, can hold unread between two frame ends.
    public const uint DefaultFrameThreadRing = 65536;
    public const uint DefaultThreadRing = 16384;

    private const int FrameTimes = 64;

    /// Identity rather than the reference, so a thread's cached slot cannot be mistaken for
    /// another profiler's.
    private static int s_nextProfilerId;

    [ThreadStatic]
    private static int s_cachedOwnerId;

    [ThreadStatic]
    private static ThreadData? s_cachedLocal;

    /// Guards the thread registry, the pending names and the name lookup.
    private readonly Lock m_lock = new Lock();

    private readonly List<ThreadData> m_threads = [];
    private readonly List<string> m_pendingNames = [];
    private readonly Dictionary<string, uint> m_nameIds = new Dictionary<string, uint>(
        StringComparer.Ordinal);

    // The frame thread's view, published at frame end.
    private readonly List<string> m_names = [];
    private readonly List<ThreadInfo> m_threadInfos = [];
    private readonly List<FrameRecord> m_history = [];

    private readonly List<CounterInfo> m_counters = [];
    private readonly List<double> m_counterValues = [];
    private readonly List<bool> m_counterSet = [];

    private readonly double[] m_frameTimes = new double[FrameTimes];

    private readonly int m_id;

    private int m_armCount;
    private uint m_frameThreadRing = DefaultFrameThreadRing;
    private uint m_threadRing = DefaultThreadRing;

    private ulong m_frameNumber;
    private long m_frameBeginTick;
    private int m_frameThreadId = -1;
    private ulong m_recordedFrames;
    private ulong m_latestRecorded;

    private int m_frameTimeHead;
    private int m_frameTimeCount;

    public Profiler()
    {
        m_id = Interlocked.Increment(ref s_nextProfilerId);
        SetHistoryLength(DefaultHistory);
    }

    public bool Armed => Volatile.Read(ref m_armCount) > 0;

    /// The number the frame now running will have.
    public ulong CurrentFrameNumber => m_frameNumber;

    public uint HistoryLength => (uint)m_history.Count;

    /// The newest record, null when nothing was recorded.
    public FrameRecord? LatestFrame => (m_recordedFrames == 0) ? null : Frame(m_latestRecorded);

    /// Whether any frame was recorded; then the frames kept lie between OldestKeptFrame and
    /// LatestRecordedFrame (an unarmed frame between them has no record).
    public bool HasFrames => m_recordedFrames > 0;

    public ulong LatestRecordedFrame => m_latestRecorded;

    public ulong OldestKeptFrame
    {
        get
        {
            ulong size = (ulong)m_history.Count;
            return ((m_latestRecorded + 1) > size) ? (m_latestRecorded + 1 - size) : 0;
        }
    }

    public uint NameCount => (uint)m_names.Count;

    public ReadOnlySpan<ThreadInfo> Threads =>
        System.Runtime.InteropServices.CollectionsMarshal.AsSpan(m_threadInfos);

    public ReadOnlySpan<CounterInfo> Counters =>
        System.Runtime.InteropServices.CollectionsMarshal.AsSpan(m_counters);

    /// The mean of the last 64 frame times in milliseconds, armed or not.
    public double AverageFrameMs
    {
        get
        {
            if (m_frameTimeCount == 0)
            {
                return 0.0;
            }

            double sum = 0.0;
            for (int i = 0; i < m_frameTimeCount; i++)
            {
                sum += m_frameTimes[i];
            }

            return sum / m_frameTimeCount;
        }
    }

    // ---- arming -----------------------------------------------------------------------------

    /// Starts recording; each Arm is undone by one Disarm.
    public void Arm() => Interlocked.Increment(ref m_armCount);

    /// Undoes one Arm; one too many does not wrap.
    public void Disarm()
    {
        int count = Volatile.Read(ref m_armCount);
        while (count > 0)
        {
            int seen = Interlocked.CompareExchange(ref m_armCount, count - 1, count);
            if (seen == count)
            {
                return;
            }

            count = seen;
        }
    }

    /// How many scopes a thread can hold between two frame ends before it drops new ones. Read
    /// when a thread first records, so set it before arming.
    public void SetRingCapacity(uint frameThread, uint otherThreads)
    {
        m_frameThreadRing = RoundUpPow2(frameThread);
        m_threadRing = RoundUpPow2(otherThreads);
    }

    // ---- scopes (any thread) ----------------------------------------------------------------

    /// Opens a scope. False when nothing was opened (unarmed); then do not EndScope. Each thread
    /// interns a name once and looks it up by content after, so a name made at run time (a pass's)
    /// works as a literal does.
    public bool BeginScope(string name)
    {
        if (!Armed)
        {
            return false;
        }

        ThreadData thread = Local();
        if (!thread.NameIds.TryGetValue(name, out uint id))
        {
            id = InternName(name);
            thread.NameIds[name] = id;
        }

        thread.Stack.Add(new OpenScope { Name = id, BeginTick = ProfileClock.Now() });
        return true;
    }

    /// Opens a scope by a name already interned (InternName), which a caller naming the same
    /// scopes every frame keeps.
    public bool BeginScope(uint name)
    {
        if (!Armed)
        {
            return false;
        }

        Local().Stack.Add(new OpenScope { Name = name, BeginTick = ProfileClock.Now() });
        return true;
    }

    /// Closes the scope this thread opened last.
    public void EndScope()
    {
        ThreadData thread = Local();
        if (thread.Stack.Count == 0)
        {
            return;
        }

        OpenScope open = thread.Stack[^1];
        thread.Stack.RemoveAt(thread.Stack.Count - 1);
        long written = Volatile.Read(ref thread.Written);
        if ((written - Volatile.Read(ref thread.Read)) >= thread.Ring.Length)
        {
            Interlocked.Increment(ref thread.Dropped);
            return;
        }

        thread.Ring[(int)(written & (thread.Ring.Length - 1))] =
            new ScopeEvent(open.Name, (uint)thread.Stack.Count, open.BeginTick,
                ProfileClock.Now());
        Volatile.Write(ref thread.Written, written + 1);
    }

    /// The id of `name`, added to the table if new. Any thread: a name another thread adds joins
    /// the table the frame thread reads at the next frame end; one the frame thread adds (a GPU
    /// pass's) joins it at once.
    public uint InternName(string name)
    {
        lock (m_lock)
        {
            if (m_nameIds.TryGetValue(name, out uint known))
            {
                return known;
            }

            uint id = (uint)(m_names.Count + m_pendingNames.Count);
            m_pendingNames.Add(name);
            m_nameIds[name] = id;
            if (Environment.CurrentManagedThreadId == Volatile.Read(ref m_frameThreadId))
            {
                PublishPendingNames();
            }

            return id;
        }
    }

    // ---- frames (the frame thread) ----------------------------------------------------------

    public void BeginFrame()
    {
        m_frameBeginTick = ProfileClock.Now();
        Volatile.Write(ref m_frameThreadId, Environment.CurrentManagedThreadId);
    }

    /// Closes the frame: gathers what every thread finished into its record (when armed),
    /// publishes new names and threads, and moves on to the next frame number.
    public void EndFrame()
    {
        long endTick = ProfileClock.Now();
        List<ThreadData> threads = [];
        lock (m_lock)
        {
            PublishPendingNames();
            foreach (ThreadData thread in m_threads)
            {
                threads.Add(thread);
                if (thread.Index >= (uint)m_threadInfos.Count)
                {
                    ThreadInfo info = new ThreadInfo
                    {
                        Index = thread.Index,
                        Name = thread.Name,
                    };

                    m_threadInfos.Add(info);
                }
            }
        }

        FrameRecord? record = null;
        if (Armed)
        {
            record = m_history[(int)(m_frameNumber % (ulong)m_history.Count)];
            record.Clear();
            record.FrameNumber = m_frameNumber;
            record.BeginTick = m_frameBeginTick;
            record.EndTick = endTick;
            m_recordedFrames++;
            m_latestRecorded = m_frameNumber;
        }

        foreach (ThreadData thread in threads)
        {
            long written = Volatile.Read(ref thread.Written);
            long read = Volatile.Read(ref thread.Read);
            int dropped = Interlocked.Exchange(ref thread.Dropped, 0);
            if ((record != null) && ((written > read) || (dropped > 0)))
            {
                ThreadFrame frame = new ThreadFrame
                {
                    Thread = thread.Index,
                    Dropped = (uint)dropped,
                };

                for (long i = read; i < written; i++)
                {
                    frame.Scopes.Add(thread.Ring[(int)(i & (thread.Ring.Length - 1))]);
                }

                record.Threads.Add(frame);
            }

            // Unarmed, what was left is let go.
            Volatile.Write(ref thread.Read, written);
        }

        if (record != null)
        {
            for (int id = 0; id < m_counterSet.Count; id++)
            {
                if (m_counterSet[id])
                {
                    record.Counters.Add(new CounterValue((uint)id, m_counterValues[id]));
                    m_counterSet[id] = false;
                }
            }
        }

        PushFrameTime(ProfileClock.ToMilliseconds(
            (endTick >= m_frameBeginTick) ? (endTick - m_frameBeginTick) : 0));
        m_frameNumber++;
    }

    /// Keeps the last `frames` records (at least one); forgets the ones kept so far.
    public void SetHistoryLength(uint frames)
    {
        uint count = (frames > 0) ? frames : 1;
        m_history.Clear();
        for (uint i = 0; i < count; i++)
        {
            m_history.Add(new FrameRecord());
        }

        m_recordedFrames = 0;
    }

    /// Frame `frameNumber`'s record while it is still kept, else null.
    public FrameRecord? Frame(ulong frameNumber)
    {
        if (m_recordedFrames == 0)
        {
            return null;
        }

        FrameRecord record = m_history[(int)(frameNumber % (ulong)m_history.Count)];
        return ((record.FrameNumber == frameNumber) && (record.EndTick != 0)) ? record : null;
    }

    // ---- GPU passes (the frame thread) ------------------------------------------------------

    /// Adds GPU passes to frame `frameNumber`'s record when they arrive (each render graph of the
    /// frame sends its own); let go once the record is gone.
    public void SubmitGpuPasses(ulong frameNumber, ReadOnlySpan<GpuPassEvent> passes)
    {
        FrameRecord? record = Frame(frameNumber);
        if (record == null)
        {
            return;
        }

        foreach (GpuPassEvent pass in passes)
        {
            record.Gpu.Add(pass);
        }

        record.GpuValid = true;
    }

    // ---- counters (the frame thread) --------------------------------------------------------

    /// A counter's id, registered once under its name.
    public uint RegisterCounter(string name, CounterUnit unit)
    {
        for (int id = 0; id < m_counters.Count; id++)
        {
            if (m_counters[id].Name == name)
            {
                return (uint)id;
            }
        }

        CounterInfo info = new CounterInfo
        {
            Name = name,
            Unit = unit,
        };

        m_counters.Add(info);
        m_counterValues.Add(0.0);
        m_counterSet.Add(false);
        return (uint)(m_counters.Count - 1);
    }

    /// This frame's value of counter `id`; the frame's record takes the last one set.
    public void SetCounter(uint id, double value)
    {
        if (id < (uint)m_counterValues.Count)
        {
            m_counterValues[(int)id] = value;
            m_counterSet[(int)id] = true;
        }
    }

    // ---- tables (the frame thread; as of the last frame end) --------------------------------

    public string NameOf(uint id) => (id < (uint)m_names.Count) ? m_names[(int)id] : string.Empty;

    // ---- summaries --------------------------------------------------------------------------

    /// The newest record as text (the P key): its time, then each thread's scopes in the order
    /// they began, indented by depth, then the GPU passes.
    public string BuildReport()
    {
        StringBuilder outReport = new StringBuilder();
        FrameRecord? frame = LatestFrame;
        if (frame == null)
        {
            outReport.Append(Armed
                ? "=== Profile: no frame recorded yet ===\n"
                : "=== Profile: not armed ===\n");
            return outReport.ToString();
        }

        int scopes = 0;
        foreach (ThreadFrame thread in frame.Threads)
        {
            scopes += thread.Scopes.Count;
        }

        outReport.Append(CultureInfo.InvariantCulture,
            $"=== Profile: frame {frame.FrameNumber}  {frame.Ms:F3} ms (avg {AverageFrameMs:F3} ms)  {scopes} scopes ===\n");
        foreach (ThreadFrame thread in frame.Threads)
        {
            string threadName = (thread.Thread < (uint)m_threadInfos.Count)
                ? m_threadInfos[(int)thread.Thread].Name
                : "?";
            outReport.Append(CultureInfo.InvariantCulture, $"  [{threadName}]");
            if (thread.Dropped > 0)
            {
                outReport.Append(CultureInfo.InvariantCulture, $" ({thread.Dropped} dropped)");
            }

            outReport.Append('\n');

            // Parents begin before their children; scopes are recorded as they finish, children
            // first, so a tick shared with the parent is broken by depth.
            List<int> order = [];
            for (int i = 0; i < thread.Scopes.Count; i++)
            {
                order.Add(i);
            }

            order.Sort((a, b) =>
            {
                ScopeEvent left = thread.Scopes[a];
                ScopeEvent right = thread.Scopes[b];
                if (left.BeginTick != right.BeginTick)
                {
                    return left.BeginTick.CompareTo(right.BeginTick);
                }

                return left.Depth.CompareTo(right.Depth);
            });

            foreach (int index in order)
            {
                ScopeEvent recorded = thread.Scopes[index];
                outReport.Append("    ");
                for (uint d = 0; d < recorded.Depth; d++)
                {
                    outReport.Append("  ");
                }

                double ms = ProfileClock.ToMilliseconds(recorded.EndTick - recorded.BeginTick);
                outReport.Append(CultureInfo.InvariantCulture,
                    $"{NameOf(recorded.Name)}: {ms:F3} ms\n");
            }
        }

        if (frame.GpuValid)
        {
            outReport.Append("  [GPU]\n");
            foreach (GpuPassEvent pass in frame.Gpu)
            {
                double ms = ProfileClock.ToMilliseconds(pass.EndTick - pass.BeginTick);
                outReport.Append(CultureInfo.InvariantCulture,
                    $"    {NameOf(pass.Name)}: {ms:F3} ms\n");
            }
        }

        return outReport.ToString();
    }

    // ---- internals --------------------------------------------------------------------------

    private static uint RoundUpPow2(uint value)
    {
        uint result = 1;
        while ((result < value) && (result < (1U << 30)))
        {
            result <<= 1;
        }

        return result;
    }

    /// The calling thread's data for THIS profiler: a per thread cache of the last profiler it
    /// recorded into, else found or made under the lock.
    private ThreadData Local()
    {
        if ((s_cachedOwnerId == m_id) && (s_cachedLocal != null))
        {
            return s_cachedLocal;
        }

        int threadId = Environment.CurrentManagedThreadId;
        ThreadData? found = null;
        lock (m_lock)
        {
            foreach (ThreadData thread in m_threads)
            {
                if (thread.ThreadId == threadId)
                {
                    found = thread;
                    break;
                }
            }

            if (found == null)
            {
                found = new ThreadData
                {
                    Index = (uint)m_threads.Count,
                    ThreadId = threadId,
                };

                string named = ThreadNames.Current;
                found.Name = (named.Length == 0)
                    ? string.Create(CultureInfo.InvariantCulture, $"Thread {found.Index}")
                    : named;
                found.Ring = new ScopeEvent[(threadId == Volatile.Read(ref m_frameThreadId))
                    ? m_frameThreadRing
                    : m_threadRing];
                m_threads.Add(found);
            }
        }

        s_cachedOwnerId = m_id;
        s_cachedLocal = found;
        return found;
    }

    /// Under the lock, on the frame thread: pending names join the table it reads, in id order.
    private void PublishPendingNames()
    {
        foreach (string name in m_pendingNames)
        {
            m_names.Add(name);
        }

        m_pendingNames.Clear();
    }

    private void PushFrameTime(double ms)
    {
        m_frameTimes[m_frameTimeHead] = ms;
        m_frameTimeHead = (m_frameTimeHead + 1) % FrameTimes;
        if (m_frameTimeCount < FrameTimes)
        {
            m_frameTimeCount++;
        }
    }

    private struct OpenScope
    {
        public uint Name;
        public long BeginTick;
    }

    /// One recording thread. The ring is single producer (its thread), single consumer (the frame
    /// thread at frame end): Written and Read count events ever, and the ring indexes them modulo
    /// its power of two size.
    ///
    /// Written, Read and Dropped are plain fields read and written through Volatile and
    /// Interlocked, because C# has no `volatile` on a field an Interlocked call may also take by
    /// `ref`.
    private sealed class ThreadData
    {
        public uint Index;
        public int ThreadId;
        public string Name = string.Empty;
        public ScopeEvent[] Ring = [];
        public long Written;
        public long Read;
        public int Dropped;

        /// The open scopes: its thread only.
        public List<OpenScope> Stack { get; } = [];

        /// Names it has interned, by content: its thread only.
        public Dictionary<string, uint> NameIds { get; } =
            new Dictionary<string, uint>(StringComparer.Ordinal);
    }
}
