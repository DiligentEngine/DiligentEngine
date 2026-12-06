using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;

namespace Diligent.Profiling;

// What a viewer shows, whichever draws it (the editor's profiler and the in-game overlay, both on
// the GUI): the frame times, their statistics, the totals by name and the counters' readings.
// Nothing here draws.

/// One frame's times. The GPU time is the span of its passes, from the first to start to the last
/// to end; it is missing for the newest frames, whose passes have not arrived yet.
public struct FrameTime
{
    public ulong Frame;
    public float CpuMs;
    public float GpuMs;
    public bool HasGpu;
}

/// Min, median, max and mean of a set of times; Count nought when there were none.
public struct TimeStats
{
    public float Min;
    public float Median;
    public float Max;
    public float Mean;
    public uint Count;
}

/// CPU and GPU statistics over a set of frame times (the GPU's over the frames that have it).
public struct FrameWindowStats
{
    public TimeStats Cpu;
    public TimeStats Gpu;
}

/// The frames a view looks at: the last few frame numbers up to the source's newest.
public struct FrameRange
{
    public ulong First;
    public ulong Last;
    public bool Empty = true;

    public FrameRange()
    {
        First = 0;
        Last = 0;
    }
}

/// A name's time over a range of frames: every scope (or GPU pass) by that name, their total time,
/// their own time (children taken out; a pass's is its total) and their count.
public struct NameTotal
{
    public uint Name;
    public bool Gpu;
    public long TotalTicks;
    public long SelfTicks;
    public ulong Count;
}

/// Totals by name over a range, CPU scopes on every thread and GPU passes apart; Frames is how
/// many frames had a record (for the scopes; GpuFrames counts the frames whose passes landed).
public sealed class RangeTotals
{
    public uint Frames;
    public uint GpuFrames;

    public List<NameTotal> Scopes { get; } = [];

    public List<NameTotal> Passes { get; } = [];
}

/// Which events a top list ranks.
public enum TopLane : byte
{
    /// CPU scopes on every thread, by their own time (their children's taken out).
    Scopes,

    /// GPU passes, by their time.
    GpuPasses,
}

/// A name's time over a range of frames: MsPerFrame is its total over the frames with a record,
/// averaged per frame; CallsPerFrame its count, likewise.
public struct TopEntry
{
    public uint Name;
    public float MsPerFrame;
    public float CallsPerFrame;
}

/// A counter's value in the newest frame that set it, and its mean over the range.
public struct CounterReading
{
    public uint Counter;
    public double Latest;
    public double Mean;
    public bool Present;
}

/// What the views show, computed from a source and nothing drawn: the frame times of the last
/// frames, their statistics, the scopes or GPU passes that took longest over them, and the
/// counters' values. Views call these as they draw; tests call them on a source of known frames.
public static class ProfileWindow
{
    public static FrameRange LastFrames(IProfileSource source, uint count)
    {
        ArgumentNullException.ThrowIfNull(source);

        FrameRange range = new FrameRange();
        if (!source.HasFrames || (count == 0))
        {
            return range;
        }

        range.Last = source.NewestFrame;
        ulong oldest = source.OldestFrame;
        range.First = ((range.Last - oldest + 1) > count) ? (range.Last + 1 - count) : oldest;
        range.Empty = false;
        return range;
    }

    public static float TicksToMs(long ticks, ulong tickFrequency) =>
        (float)(ticks * 1000.0 / ulong.Max(tickFrequency, 1));

    /// The times of the frames in `range` that have a record, oldest first.
    public static void CollectFrameTimes(IProfileSource source, FrameRange range,
        List<FrameTime> outTimes)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(outTimes);

        outTimes.Clear();
        if (range.Empty)
        {
            return;
        }

        ulong frequency = source.TickFrequency;
        for (ulong n = range.First; n <= range.Last; n++)
        {
            FrameRecord? frame = source.Frame(n);
            if (frame == null)
            {
                continue;
            }

            FrameTime time = default;
            time.Frame = n;
            time.CpuMs = TicksToMs(frame.EndTick - frame.BeginTick, frequency);
            if (frame.GpuValid && (frame.Gpu.Count > 0))
            {
                long begin = frame.Gpu[0].BeginTick;
                long end = frame.Gpu[0].EndTick;
                foreach (GpuPassEvent pass in frame.Gpu)
                {
                    begin = long.Min(begin, pass.BeginTick);
                    end = long.Max(end, pass.EndTick);
                }

                time.GpuMs = TicksToMs(end - begin, frequency);
                time.HasGpu = true;
            }

            outTimes.Add(time);
        }
    }

    /// The statistics of `values` (sorted in place).
    public static TimeStats StatsOf(List<float> values)
    {
        ArgumentNullException.ThrowIfNull(values);

        TimeStats stats = default;
        if (values.Count == 0)
        {
            return stats;
        }

        values.Sort();
        double sum = 0.0;
        foreach (float v in values)
        {
            sum += v;
        }

        stats.Min = values[0];
        stats.Median = values[values.Count / 2];
        stats.Max = values[^1];
        stats.Mean = (float)(sum / values.Count);
        stats.Count = (uint)values.Count;
        return stats;
    }

    public static FrameWindowStats StatsOf(ReadOnlySpan<FrameTime> times)
    {
        List<float> cpu = [];
        List<float> gpu = [];
        foreach (FrameTime t in times)
        {
            cpu.Add(t.CpuMs);
            if (t.HasGpu)
            {
                gpu.Add(t.GpuMs);
            }
        }

        FrameWindowStats stats = default;
        stats.Cpu = StatsOf(cpu);
        stats.Gpu = StatsOf(gpu);
        return stats;
    }

    public static void CollectTotals(IProfileSource source, FrameRange range,
        RangeTotals outTotals)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(outTotals);

        outTotals.Scopes.Clear();
        outTotals.Passes.Clear();
        outTotals.Frames = 0;
        outTotals.GpuFrames = 0;
        if (range.Empty)
        {
            return;
        }

        List<int> scopeAt = []; // by name id: its index in Scopes, or -1
        List<int> passAt = [];
        List<long> childTicks = []; // per depth: the time the scopes ended below it took

        for (ulong n = range.First; n <= range.Last; n++)
        {
            FrameRecord? frame = source.Frame(n);
            if (frame == null)
            {
                continue;
            }

            outTotals.Frames++;

            // A thread's scopes are in the order they ended, so a scope's children come before it:
            // what ended one level deeper since the last scope at its depth is its children.
            foreach (ThreadFrame thread in frame.Threads)
            {
                childTicks.Clear();
                foreach (ScopeEvent scopeEvent in thread.Scopes)
                {
                    int depth = (int)scopeEvent.Depth;
                    while (childTicks.Count < depth + 2)
                    {
                        childTicks.Add(0);
                    }

                    long duration = scopeEvent.EndTick - scopeEvent.BeginTick;
                    long children = long.Min(childTicks[depth + 1], duration);
                    childTicks[depth + 1] = 0;
                    childTicks[depth] += duration;
                    int index = Entry(outTotals.Scopes, scopeAt, scopeEvent.Name, false);

                    // Through a span, because a List's indexer hands back a copy of a struct
                    // element; Beef's returned a reference.
                    Span<NameTotal> scopes = CollectionsMarshal.AsSpan(outTotals.Scopes);
                    scopes[index].TotalTicks += duration;
                    scopes[index].SelfTicks += duration - children;
                    scopes[index].Count++;
                }
            }

            if (frame.GpuValid)
            {
                outTotals.GpuFrames++;
                foreach (GpuPassEvent pass in frame.Gpu)
                {
                    int index = Entry(outTotals.Passes, passAt, pass.Name, true);
                    long duration = pass.EndTick - pass.BeginTick;
                    Span<NameTotal> passes = CollectionsMarshal.AsSpan(outTotals.Passes);
                    passes[index].TotalTicks += duration;
                    passes[index].SelfTicks += duration;
                    passes[index].Count++;
                }
            }
        }

        static int Entry(List<NameTotal> list, List<int> at, uint name, bool gpu)
        {
            while ((uint)at.Count <= name)
            {
                at.Add(-1);
            }

            if (at[(int)name] < 0)
            {
                at[(int)name] = list.Count;
                NameTotal total = default;
                total.Name = name;
                total.Gpu = gpu;
                list.Add(total);
            }

            return at[(int)name];
        }
    }

    /// The `count` names that took longest over `range` (scopes by their own time), longest first.
    public static void CollectTop(IProfileSource source, FrameRange range, TopLane lane,
        uint count, List<TopEntry> outTop)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(outTop);

        outTop.Clear();
        RangeTotals totals = new RangeTotals();
        CollectTotals(source, range, totals);
        bool gpu = lane == TopLane.GpuPasses;
        uint frames = gpu ? totals.GpuFrames : totals.Frames;
        if (frames == 0)
        {
            return;
        }

        ulong frequency = source.TickFrequency;
        foreach (NameTotal total in gpu ? totals.Passes : totals.Scopes)
        {
            TopEntry entry = default;
            entry.Name = total.Name;
            entry.MsPerFrame = TicksToMs(total.SelfTicks, frequency) / frames;
            entry.CallsPerFrame = (float)total.Count / frames;

            // Inserted in order, longest first (the earlier name first on a tie), keeping `count`.
            int at = outTop.Count;
            while ((at > 0) && (outTop[at - 1].MsPerFrame < entry.MsPerFrame))
            {
                at--;
            }

            if (at >= (int)count)
            {
                continue;
            }

            outTop.Insert(at, entry);
            if (outTop.Count > (int)count)
            {
                outTop.RemoveAt(outTop.Count - 1);
            }
        }
    }

    /// One reading per registered counter, in registration order.
    public static void CollectCounters(IProfileSource source, FrameRange range,
        List<CounterReading> outReadings)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(outReadings);

        outReadings.Clear();
        int counters = source.Counters.Length;
        for (int i = 0; i < counters; i++)
        {
            CounterReading reading = default;
            reading.Counter = (uint)i;
            outReadings.Add(reading);
        }

        if (range.Empty)
        {
            return;
        }

        double[] sums = new double[counters];
        uint[] seen = new uint[counters];
        for (ulong n = range.First; n <= range.Last; n++)
        {
            FrameRecord? frame = source.Frame(n);
            if (frame == null)
            {
                continue;
            }

            foreach (CounterValue value in frame.Counters)
            {
                if (value.Counter < (uint)counters)
                {
                    sums[(int)value.Counter] += value.Value;
                    seen[(int)value.Counter]++;

                    // Frames run oldest first.
                    Span<CounterReading> readings = CollectionsMarshal.AsSpan(outReadings);
                    readings[(int)value.Counter].Latest = value.Value;
                }
            }
        }

        Span<CounterReading> all = CollectionsMarshal.AsSpan(outReadings);
        for (int i = 0; i < counters; i++)
        {
            all[i].Present = seen[i] > 0;
            all[i].Mean = (seen[i] > 0) ? (sums[i] / seen[i]) : 0.0;
        }
    }

    /// A counter's value as text in its unit: a count whole, bytes in KiB, MiB or GiB, times in
    /// ms, a percentage with its sign.
    public static string FormatCounter(double value, CounterUnit unit)
    {
        const double KiB = 1024.0;
        return unit switch
        {
            CounterUnit.Bytes => (value >= KiB * KiB * KiB)
                ? string.Create(CultureInfo.InvariantCulture,
                    $"{value / (KiB * KiB * KiB):F2} GiB")
                : (value >= KiB * KiB)
                    ? string.Create(CultureInfo.InvariantCulture,
                        $"{value / (KiB * KiB):F1} MiB")
                    : string.Create(CultureInfo.InvariantCulture, $"{value / KiB:F1} KiB"),
            CounterUnit.Milliseconds =>
                string.Create(CultureInfo.InvariantCulture, $"{value:F2} ms"),
            CounterUnit.Percent => string.Create(CultureInfo.InvariantCulture, $"{value:F1}%"),
            CounterUnit.Count => string.Create(CultureInfo.InvariantCulture,
                $"{(long)(value + ((value < 0.0) ? -0.5 : 0.5))}"),
            _ => throw new ArgumentOutOfRangeException(nameof(unit), unit,
                "no text form is named for this counter unit"),
        };
    }
}
