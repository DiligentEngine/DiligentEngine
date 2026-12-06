using System;
using System.Collections.Generic;

namespace Diligent.Profiling;

/// A viewer's own copy of frames: the editor's panel records what the store keeps into one of
/// these, so its pause, its longer history and its selection never touch the store another viewer
/// reads (a game's overlay). Frames are copied once their GPU passes have had time to arrive
/// (`settleFrames` behind the newest), with the name, thread and counter tables they point into;
/// the oldest go when it is full. It is a source, so the views read it and a capture file is
/// written from it like any other.
public sealed class ProfileRecording : IProfileSource
{
    /// A minute at 60 frames a second.
    public const uint DefaultCapacity = 3600;

    /// Frames in flight before a frame's GPU passes land.
    public const uint SettleFrames = 4;

    /// A ring once full: m_head is the oldest.
    private readonly List<FrameRecord> m_frames = [];
    private readonly List<string> m_names = [];
    private readonly List<ThreadInfo> m_threads = [];
    private readonly List<CounterInfo> m_counters = [];

    private readonly uint m_capacity;
    private uint m_count;
    private uint m_head;
    private ulong m_next;
    private ulong m_tickFrequency = 1;
    private bool m_started;

    public ProfileRecording(uint capacity = DefaultCapacity) =>
        m_capacity = uint.Max(capacity, 1);

    public uint Capacity => m_capacity;

    public uint FrameCount => m_count;

    public ulong TickFrequency => m_tickFrequency;

    public bool HasFrames => m_count > 0;

    public ulong OldestFrame => (m_count > 0) ? At(0).FrameNumber : 0;

    public ulong NewestFrame => (m_count > 0) ? At(m_count - 1).FrameNumber : 0;

    public uint NameCount => (uint)m_names.Count;

    public ReadOnlySpan<ThreadInfo> Threads =>
        System.Runtime.InteropServices.CollectionsMarshal.AsSpan(m_threads);

    public ReadOnlySpan<CounterInfo> Counters =>
        System.Runtime.InteropServices.CollectionsMarshal.AsSpan(m_counters);

    /// Starts afresh from `source`: frames after its newest now are recorded, none before.
    public void Begin(IProfileSource source)
    {
        ArgumentNullException.ThrowIfNull(source);

        Clear();
        m_tickFrequency = source.TickFrequency;
        m_next = source.HasFrames ? (source.NewestFrame + 1) : 0;
        m_started = true;
    }

    /// Copies the frames `source` has settled since the last pull (`settleFrames` behind its
    /// newest, so their GPU passes are in; nought when stopping, taking the rest as they are).
    public void Pull(IProfileSource source, uint settleFrames = SettleFrames)
    {
        ArgumentNullException.ThrowIfNull(source);

        if (!m_started || !source.HasFrames || (source.NewestFrame < settleFrames))
        {
            return;
        }

        ulong last = source.NewestFrame - settleFrames;
        if (m_next < source.OldestFrame)
        {
            // Fell behind the store's history: what is left.
            m_next = source.OldestFrame;
        }

        if (m_next > last)
        {
            return;
        }

        SyncTables(source);
        for (ulong n = m_next; n <= last; n++)
        {
            FrameRecord? frame = source.Frame(n);
            if (frame != null)
            {
                Append(frame);
            }
        }

        m_next = last + 1;
    }

    /// Drops every frame (the tables stay: ids keep their meaning).
    public void Clear()
    {
        m_count = 0;
        m_head = 0;
    }

    public FrameRecord? Frame(ulong frameNumber)
    {
        // Frames are kept in order, mostly consecutive: looked for where it would be, else
        // searched.
        if ((m_count == 0) || (frameNumber < OldestFrame) || (frameNumber > NewestFrame))
        {
            return null;
        }

        ulong guess = frameNumber - OldestFrame;
        if ((guess < m_count) && (At((uint)guess).FrameNumber == frameNumber))
        {
            return At((uint)guess);
        }

        uint low = 0;
        uint high = m_count;
        while (low < high)
        {
            uint mid = (low + high) / 2;
            if (At(mid).FrameNumber < frameNumber)
            {
                low = mid + 1;
            }
            else
            {
                high = mid;
            }
        }

        return ((low < m_count) && (At(low).FrameNumber == frameNumber)) ? At(low) : null;
    }

    public string NameOf(uint id) => (id < (uint)m_names.Count) ? m_names[(int)id] : string.Empty;

    private FrameRecord At(uint index) => m_frames[(int)((m_head + index) % (uint)m_frames.Count)];

    /// The tables only grow in a source, so what is new is what lies past ours.
    private void SyncTables(IProfileSource source)
    {
        for (uint id = (uint)m_names.Count; id < source.NameCount; id++)
        {
            m_names.Add(source.NameOf(id));
        }

        ReadOnlySpan<ThreadInfo> threads = source.Threads;
        for (int i = m_threads.Count; i < threads.Length; i++)
        {
            ThreadInfo info = new ThreadInfo
            {
                Index = threads[i].Index,
                Name = threads[i].Name,
            };

            m_threads.Add(info);
        }

        ReadOnlySpan<CounterInfo> counters = source.Counters;
        for (int i = m_counters.Count; i < counters.Length; i++)
        {
            CounterInfo info = new CounterInfo
            {
                Name = counters[i].Name,
                Unit = counters[i].Unit,
            };

            m_counters.Add(info);
        }
    }

    /// Into the next slot, reusing its record once the ring has filled.
    private void Append(FrameRecord frame)
    {
        FrameRecord slot;
        if (m_count < (uint)m_frames.Count)
        {
            // A slot a Clear freed.
            slot = m_frames[(int)((m_head + m_count) % (uint)m_frames.Count)];
            m_count++;
        }
        else if ((uint)m_frames.Count < m_capacity)
        {
            slot = new FrameRecord();
            m_frames.Add(slot);
            m_count++;
        }
        else
        {
            slot = m_frames[(int)m_head]; // the oldest goes
            m_head = (m_head + 1) % (uint)m_frames.Count;
        }

        slot.Clear();
        slot.FrameNumber = frame.FrameNumber;
        slot.BeginTick = frame.BeginTick;
        slot.EndTick = frame.EndTick;
        slot.GpuValid = frame.GpuValid;
        foreach (ThreadFrame thread in frame.Threads)
        {
            ThreadFrame copy = new ThreadFrame
            {
                Thread = thread.Thread,
                Dropped = thread.Dropped,
            };

            copy.Scopes.AddRange(thread.Scopes);
            slot.Threads.Add(copy);
        }

        slot.Gpu.AddRange(frame.Gpu);
        slot.Counters.AddRange(frame.Counters);
    }
}
