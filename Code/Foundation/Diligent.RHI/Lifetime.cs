using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Diligent.Core;

namespace Diligent.RHI;

/// When a destroyed resource may really be freed.
///
/// A resource destroyed through its handle is stale at once, but the GPU may still use it: work
/// already submitted, and work recorded before the destroy and submitted after it (a frame's
/// commands recorded, an upload that destroys a buffer submitted, then the frame's commands). So a
/// retired object waits until every recording begun before its destroy has ended (submitted or
/// discarded), and then until each queue it was submitted on has completed that submission.
/// Backends report the events: a recording's begin, its end (the queue and submission value it
/// went out at, or none), and each queue's completed value when they collect.
///
/// The Beef's free function was a static `function void(void* context, Object held)` with a
/// context pointer beside it. A C# delegate closes over its owner, so the context is gone and the
/// backend passes `held => ...`: the same arrangement HandleLabels' describers already use here.
public sealed class SubmissionTracker
{
    public const int MaxQueues = 8;

    private readonly object m_lock = new object();
    private readonly List<ulong> m_open = [];
    private readonly List<Entry> m_retired = [];

    private ulong m_next = 1;
    private int m_queueCount;
    private QueueValues m_submitted;

    /// A queue's slot, by which it reports its submissions and completions.
    public int AddQueue()
    {
        lock (m_lock)
        {
            if (m_queueCount >= MaxQueues)
            {
                // The Beef asserted, which compiles out of a release build. A queue past the
                // bound would silently share another's waits, so this throws instead: see the
                // FixedList row in PORT_STATUS.
                throw new InvalidOperationException(
                    $"SubmissionTracker: too many queues, the bound is {MaxQueues}.");
            }

            return m_queueCount++;
        }
    }

    /// A recording began (a command encoder, a render bundle, a transfer batch's staging).
    public ulong Begin()
    {
        lock (m_lock)
        {
            ulong recording = m_next++;
            m_open.Add(recording);
            return recording;
        }
    }

    /// The value queue's next submission signals. The queue takes it as it submits and ends the
    /// submission's recordings with it.
    public ulong NextSubmission(int queue)
    {
        lock (m_lock)
        {
            return ++m_submitted[queue];
        }
    }

    /// A recording ended: submitted on queue at value, or discarded (value 0). Ending one twice,
    /// or 0, does nothing.
    public void End(ulong recording, int queue = 0, ulong value = 0)
    {
        if (recording == 0)
        {
            return;
        }

        lock (m_lock)
        {
            int at = m_open.IndexOf(recording);
            if (at < 0)
            {
                return;
            }

            // RemoveAtFast: the order of the open list does not matter, only its membership.
            m_open[at] = m_open[^1];
            m_open.RemoveAt(m_open.Count - 1);

            if (value == 0)
            {
                return;
            }

            // Every object retired after this recording began waits for its submission too.
            Span<Entry> retired = CollectionsMarshal.AsSpan(m_retired);
            for (int i = 0; i < retired.Length; i++)
            {
                if (recording < retired[i].Before && retired[i].Wait[queue] < value)
                {
                    retired[i].Wait[queue] = value;
                }
            }
        }
    }

    /// Hands held over to be freed by free(held) once the GPU can no longer use it.
    public void Retire(object held, Action<object> free)
    {
        lock (m_lock)
        {
            // Everything submitted so far may use it.
            m_retired.Add(new Entry
            {
                Target = held,
                Free = free,
                Before = m_next,
                Wait = m_submitted,
            });
        }
    }

    /// Frees what is safe now; completed[q] is queue q's completed submission value, and a queue
    /// past the span's end counts as complete.
    public void Collect(ReadOnlySpan<ulong> completed)
    {
        List<Entry> ready = [];

        lock (m_lock)
        {
            ulong oldestOpen = ulong.MaxValue;
            foreach (ulong open in m_open)
            {
                oldestOpen = System.Math.Min(oldestOpen, open);
            }

            for (int i = m_retired.Count - 1; i >= 0; i--)
            {
                Entry entry = m_retired[i];
                bool done = oldestOpen >= entry.Before; // nothing begun before it still open
                for (int q = 0; done && q < MaxQueues; q++)
                {
                    ulong have = q < completed.Length ? completed[q] : ulong.MaxValue;
                    done = entry.Wait[q] <= have;
                }

                if (done)
                {
                    ready.Add(entry);
                    m_retired[i] = m_retired[^1];
                    m_retired.RemoveAt(m_retired.Count - 1);
                }
            }
        }

        // Freed outside the lock: a free may take the backend's own locks.
        foreach (Entry entry in ready)
        {
            entry.Free(entry.Target);
        }
    }

    /// How much is retired and not freed yet.
    public int RetiredCount
    {
        get
        {
            lock (m_lock)
            {
                return m_retired.Count;
            }
        }
    }

    /// The last value queue handed out.
    public ulong LastSubmission(int queue)
    {
        lock (m_lock)
        {
            return m_submitted[queue];
        }
    }

    /// Frees everything retired: the device is idle and going (teardown), or its owner knows
    /// nothing recorded is left.
    ///
    /// The Beef called this from a destructor as well. Nothing calls it for you here: a backend
    /// tearing a device down calls it, which is the only place that knows the GPU is idle.
    public void FreeAll()
    {
        List<Entry> all = [];

        lock (m_lock)
        {
            all.AddRange(m_retired);
            m_retired.Clear();
        }

        foreach (Entry entry in all)
        {
            entry.Free(entry.Target);
        }
    }

    private struct Entry
    {
        public object Target;
        public Action<object> Free;

        /// Recordings below this began before the retire.
        public ulong Before;

        /// Per queue, the submission to complete first.
        public QueueValues Wait;
    }

    /// One submission value per queue slot, inline: the Beef's `uint64[cMaxQueues]`.
    [InlineArray(MaxQueues)]
    public struct QueueValues
    {
        private ulong m_element;
    }
}

/// The objects a backend's handles of one type name, with the label each was made with. Add stores
/// an object and names it; Get answers it, or null for a stale handle, which it reports once per
/// handle with the label the object had (Find answers without reporting); Retire makes the handle
/// stale at once and gives the object to the tracker, which frees it with free when the GPU is
/// done with it. The table registers itself with Core's handle labels, so a debugger shows a
/// handle's label (HandleLabels.DebugHandleLabel).
public sealed class ResourceTable<TTag, TImpl> : IDisposable
    where TImpl : class
{
    /// How many destroyed objects' labels a table remembers.
    public const int DestroyedLabels = 64;

    /// How many stale handles a table remembers having reported.
    public const int ReportedKept = 256;

    // Add, Retire, labels and reports; Get takes none (the pool's lookups are lock free).
    private readonly object m_lock = new object();
    private readonly HandlePool<TTag, Entry> m_pool = new HandlePool<TTag, Entry>();
    private readonly SubmissionTracker m_tracker;
    private readonly Action<object> m_free;
    private readonly string m_noun;
    private readonly Destroyed[] m_destroyed = new Destroyed[DestroyedLabels];
    private readonly List<ulong> m_reported = []; // handles already reported stale

    private int m_destroyedCursor;
    private int m_reportedCursor;

    /// noun names the handle type in reports and to debuggers ("Buffer").
    public ResourceTable(SubmissionTracker tracker, Action<object> free, string noun)
    {
        m_tracker = tracker;
        m_free = free;
        m_noun = noun;

        HandleLabels.Register(m_noun, m_pool.PoolId, DescribeForDebugger);
    }

    /// Frees every object still in the table and makes its handles stale: the device is idle and
    /// going. A backend whose objects need the native device to free them calls it before the
    /// native device goes.
    public void FreeAll()
    {
        List<Handle<TTag>> live = [];

        lock (m_lock)
        {
            m_pool.ForEach((handle, value) => live.Add(handle));
        }

        foreach (Handle<TTag> handle in live)
        {
            Handle<TTag> copy = handle;
            TImpl? held = Take(ref copy);
            if (held is not null)
            {
                m_free(held);
            }
        }
    }

    /// Unregisters the table's debugger describer, frees what is left and drops the pool. The
    /// Beef's destructor did this and deleted the kept labels as well; the labels are the
    /// collector's now, so what is left is the registration, which is global state and has to be
    /// given back, and the pool, which holds unmanaged storage.
    public void Dispose()
    {
        HandleLabels.Unregister(m_noun, m_pool.PoolId);
        FreeAll();
        m_pool.Dispose();
    }

    /// Names held, keeping its label.
    public Handle<TTag> Add(TImpl held, string? label = null)
    {
        Entry entry = default;
        entry.Object = held;
        entry.Label = string.IsNullOrEmpty(label) ? null : label;

        lock (m_lock)
        {
            return m_pool.Allocate(entry);
        }
    }

    /// Names made; when the table is full, frees it through the table's free function and fails.
    public Result<Handle<TTag>> AddOrFree(TImpl made, string? label = null)
    {
        Handle<TTag> handle = Add(made, label);
        if (!handle.IsValid)
        {
            m_free(made);
            return ErrorCode.OutOfMemory;
        }

        return handle;
    }

    /// The object handle names; null for a stale or invalid one. A stale handle (once assigned,
    /// since destroyed or another device's) is reported, once per handle.
    public TImpl? Get(Handle<TTag> handle)
    {
        if (m_pool.TryGet(handle, out Entry entry))
        {
            return entry.Object;
        }

        if (handle.IsValid)
        {
            ReportStale(handle);
        }

        return null;
    }

    /// As Get, without reporting a stale handle: for a question that expects one (is it live?).
    public TImpl? Find(Handle<TTag> handle) =>
        m_pool.TryGet(handle, out Entry entry) ? entry.Object : null;

    /// The label the object was made with; for a stale handle, the label it had when it was
    /// destroyed (the last DestroyedLabels are kept), else empty.
    public string GetLabel(Handle<TTag> handle)
    {
        lock (m_lock)
        {
            if (m_pool.TryGet(handle, out Entry entry))
            {
                return entry.Label ?? string.Empty;
            }

            return DestroyedLabelOf(handle) ?? string.Empty;
        }
    }

    /// Stale at once; freed when the GPU is done. False for a handle that is not live (reported as
    /// a stale use), and the caller's copy is made invalid either way.
    public bool Retire(ref Handle<TTag> handle)
    {
        Handle<TTag> named = handle;
        TImpl? held = Take(ref handle);
        if (held is null)
        {
            if (named.IsValid)
            {
                ReportStale(named);
            }

            return false;
        }

        m_tracker.Retire(held, m_free);
        return true;
    }

    /// Takes an object the table does not own back out of it at once, without retiring it (a swap
    /// chain's own textures, which go with the swap chain): the handle is stale, and the object is
    /// the caller's again. Null for a handle that is not live.
    public TImpl? Remove(ref Handle<TTag> handle) => Take(ref handle);

    public uint Count => m_pool.Count;

    /// Out of the pool: the handle goes stale, its label is kept a while.
    private TImpl? Take(ref Handle<TTag> handle)
    {
        Entry entry = default;

        lock (m_lock)
        {
            if (m_pool.Free(handle, out entry))
            {
                ref Destroyed slot = ref m_destroyed[m_destroyedCursor];
                m_destroyedCursor = (m_destroyedCursor + 1) % DestroyedLabels;
                slot.Key = handle.Key;
                slot.Label = entry.Label;
            }
        }

        handle = Handle<TTag>.Invalid;
        return entry.Object;
    }

    /// Under the lock.
    private string? DestroyedLabelOf(Handle<TTag> handle)
    {
        _ = FindDestroyed(handle, out string? label);
        return label;
    }

    /// Whether handle is among the last DestroyedLabels destroyed, and the label it had then:
    /// null when it was made without one.
    private bool FindDestroyed(Handle<TTag> handle, out string? label)
    {
        label = null;
        foreach (Destroyed destroyed in m_destroyed)
        {
            if (destroyed.Key == handle.Key && destroyed.Key != 0)
            {
                label = destroyed.Label;
                return true;
            }
        }

        return false;
    }

    private void ReportStale(Handle<TTag> handle)
    {
        StringBuilder line = new StringBuilder();

        lock (m_lock)
        {
            if (m_reported.Contains(handle.Key))
            {
                return; // once per handle
            }

            if (m_reported.Count < ReportedKept)
            {
                m_reported.Add(handle.Key);
            }
            else
            {
                m_reported[m_reportedCursor] = handle.Key;
                m_reportedCursor = (m_reportedCursor + 1) % ReportedKept;
            }

            _ = line.Append($"[RHI] stale {m_noun} handle used (slot {handle.Index}, count ")
                .Append($"{handle.Count}, pool {handle.PoolId})");

            if (FindDestroyed(handle, out string? destroyed))
            {
                // Destroyed a moment ago: by the label it had, or as having none.
                _ = line.Append(", last created as '")
                    .Append(destroyed ?? "(no label)")
                    .Append('\'');
            }
            else
            {
                _ = line.Append(": destroyed long ago, or another device's");
            }
        }

        RhiLog.Error(line.ToString());
    }

    /// The Beef passed a static function and this object as a context pointer, because a Beef
    /// function pointer carries no state. A closure carries it here.
    private void DescribeForDebugger(uint index, uint generation, StringBuilder outText)
    {
        Handle<TTag> handle = new Handle<TTag>(index, generation);

        lock (m_lock)
        {
            bool live = m_pool.TryGet(handle, out Entry entry);
            string? label = live ? entry.Label : DestroyedLabelOf(handle);

            if (live)
            {
                _ = outText.Append('\'').Append(label ?? string.Empty).Append('\'');
            }
            else if (label is not null)
            {
                _ = outText.Append($"stale (was '{label}')");
            }
            else
            {
                _ = outText.Append("stale");
            }
        }
    }

    private struct Entry
    {
        public TImpl Object;

        /// Null when made without one.
        public string? Label;
    }

    private struct Destroyed
    {
        public ulong Key;
        public string? Label;
    }
}
