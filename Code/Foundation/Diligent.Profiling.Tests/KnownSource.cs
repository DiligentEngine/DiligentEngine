using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Diligent.Profiling.Tests;

/// A profile source of hand-made frames on a millisecond clock (a tick is a millisecond), so a
/// test's numbers come out exact.
internal sealed class KnownSource : IProfileSource
{
    private readonly List<string> m_names = [];
    private readonly List<ThreadInfo> m_threads = [];
    private readonly List<CounterInfo> m_counters = [];
    private readonly List<FrameRecord> m_frames = [];
    private long m_nextTick = 1000;

    public KnownSource()
    {
        ThreadInfo main = new ThreadInfo
        {
            Name = "Main",
        };

        m_threads.Add(main);
    }

    public ulong TickFrequency => 1000;

    public bool HasFrames => m_frames.Count > 0;

    public ulong OldestFrame => (m_frames.Count == 0) ? 0 : m_frames[0].FrameNumber;

    public ulong NewestFrame => (m_frames.Count == 0) ? 0 : m_frames[^1].FrameNumber;

    public uint NameCount => (uint)m_names.Count;

    public ReadOnlySpan<ThreadInfo> Threads => CollectionsMarshal.AsSpan(m_threads);

    public ReadOnlySpan<CounterInfo> Counters => CollectionsMarshal.AsSpan(m_counters);

    public static void AddScope(FrameRecord frame, uint name, uint depth, long begin, long end) =>
        frame.Threads[0].Scopes.Add(
            new ScopeEvent(name, depth, frame.BeginTick + begin, frame.BeginTick + end));

    public static void AddScopeOn(FrameRecord frame, uint thread, uint name, uint depth,
        long begin, long end)
    {
        ThreadFrame? lane = null;
        foreach (ThreadFrame t in frame.Threads)
        {
            if (t.Thread == thread)
            {
                lane = t;
            }
        }

        if (lane == null)
        {
            lane = new ThreadFrame
            {
                Thread = thread,
            };

            frame.Threads.Add(lane);
        }

        lane.Scopes.Add(new ScopeEvent(name, depth, frame.BeginTick + begin,
            frame.BeginTick + end));
    }

    public static void AddPass(FrameRecord frame, uint name, long begin, long end)
    {
        frame.Gpu.Add(new GpuPassEvent(name, 0, 0, frame.BeginTick + begin,
            frame.BeginTick + end));
        frame.GpuValid = true;
    }

    public uint Name(string name)
    {
        for (int i = 0; i < m_names.Count; i++)
        {
            if (m_names[i] == name)
            {
                return (uint)i;
            }
        }

        m_names.Add(name);
        return (uint)(m_names.Count - 1);
    }

    public uint Counter(string name, CounterUnit unit)
    {
        CounterInfo info = new CounterInfo
        {
            Name = name,
            Unit = unit,
        };

        m_counters.Add(info);
        return (uint)(m_counters.Count - 1);
    }

    /// A frame `cpuMs` long after the last; its scopes and passes added through the result.
    public FrameRecord AddFrame(long cpuMs)
    {
        FrameRecord frame = new FrameRecord
        {
            FrameNumber = (m_frames.Count == 0) ? 0 : m_frames[^1].FrameNumber + 1,
            BeginTick = m_nextTick,
            EndTick = m_nextTick + cpuMs,
        };

        m_nextTick = frame.EndTick;
        frame.Threads.Add(new ThreadFrame());
        m_frames.Add(frame);
        return frame;
    }

    /// A second thread's table entry; its scopes go in with AddScopeOn.
    public uint Thread(string name)
    {
        ThreadInfo info = new ThreadInfo
        {
            Index = (uint)m_threads.Count,
            Name = name,
        };

        m_threads.Add(info);
        return (uint)(m_threads.Count - 1);
    }

    public FrameRecord? Frame(ulong frameNumber)
    {
        foreach (FrameRecord frame in m_frames)
        {
            if (frame.FrameNumber == frameNumber)
            {
                return frame;
            }
        }

        return null;
    }

    public string NameOf(uint id) => (id < (uint)m_names.Count) ? m_names[(int)id] : string.Empty;
}
