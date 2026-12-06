using System.Collections.Generic;

namespace Diligent.Profiling;

/// One scope a thread finished: its name (an id into the profiler's name table), how deeply it
/// nested on that thread, and its ticks (ProfileClock).
public struct ScopeEvent
{
    public uint Name;
    public uint Depth;
    public long BeginTick;
    public long EndTick;

    public ScopeEvent(uint name, uint depth, long beginTick, long endTick)
    {
        Name = name;
        Depth = depth;
        BeginTick = beginTick;
        EndTick = endTick;
    }
}

/// What the GPU counted while a pass ran (pipeline statistics), where the device counts.
public struct GpuPassCounts
{
    public ulong InputVertices;
    public ulong InputPrimitives;
    public ulong VertexInvocations;
    public ulong ClippingPrimitives;
    public ulong FragmentInvocations;
    public ulong ComputeInvocations;
}

/// One GPU pass of a frame, its ticks already on the CPU clock.
public struct GpuPassEvent
{
    public uint Name;
    public uint Depth;

    /// Nought graphics, one async compute.
    public uint Queue;
    public long BeginTick;
    public long EndTick;

    /// The device counted pipeline statistics.
    public bool HasCounts;
    public GpuPassCounts Counts;

    public GpuPassEvent(uint name, uint depth, uint queue, long beginTick, long endTick)
    {
        Name = name;
        Depth = depth;
        Queue = queue;
        BeginTick = beginTick;
        EndTick = endTick;
        HasCounts = false;
        Counts = default;
    }
}

public enum CounterUnit : byte
{
    Count,
    Bytes,
    Milliseconds,
    Percent,
}

public struct CounterValue
{
    public uint Counter;
    public double Value;

    public CounterValue(uint counter, double value)
    {
        Counter = counter;
        Value = value;
    }
}

/// The scopes one thread finished during a frame, and how many it dropped (its ring was full).
public sealed class ThreadFrame
{
    public uint Thread;
    public uint Dropped;

    public List<ScopeEvent> Scopes { get; } = [];
}

/// One frame: when it ran, what every thread did in it, its GPU passes once they arrive (a frame
/// or two late), and its counters. Refers to nothing in the process: names are ids, threads
/// indices, so a capture file or another process reads it the same.
public sealed class FrameRecord
{
    public ulong FrameNumber;
    public long BeginTick;
    public long EndTick;
    public bool GpuValid;

    public List<ThreadFrame> Threads { get; } = [];

    public List<GpuPassEvent> Gpu { get; } = [];

    public List<CounterValue> Counters { get; } = [];

    public double Ms =>
        ProfileClock.ToMilliseconds((EndTick >= BeginTick) ? (EndTick - BeginTick) : 0);

    /// Empties it for reuse as another frame's record.
    public void Clear()
    {
        Threads.Clear();
        GpuValid = false;
        Gpu.Clear();
        Counters.Clear();
    }
}

/// A recording thread as the tables show it: its index in a record, and its name.
public sealed class ThreadInfo
{
    public uint Index;
    public string Name = string.Empty;
}

public sealed class CounterInfo
{
    public string Name = string.Empty;
    public CounterUnit Unit;
}
