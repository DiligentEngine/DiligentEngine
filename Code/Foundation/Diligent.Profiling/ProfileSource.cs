using System;

namespace Diligent.Profiling;

/// What every profiler view reads: frames by number and the tables their ids point into. Today a
/// source is the live store in this process or a capture read from a file (ProfileCapture); later
/// it is a running player over the network, and no view changes for it.
public interface IProfileSource
{
    /// Ticks a second of the clock the frames' ticks are on (the recording process's).
    ulong TickFrequency { get; }

    /// Whether it holds any frame; then they lie between OldestFrame and NewestFrame, a number in
    /// between possibly without a record (Frame answers null).
    bool HasFrames { get; }

    ulong OldestFrame { get; }

    ulong NewestFrame { get; }

    uint NameCount { get; }

    ReadOnlySpan<ThreadInfo> Threads { get; }

    ReadOnlySpan<CounterInfo> Counters { get; }

    FrameRecord? Frame(ulong frameNumber);

    string NameOf(uint id);
}

/// The store in this process, read on its frame thread.
public sealed class LiveProfileSource : IProfileSource
{
    private readonly Profiler m_profiler;

    /// The profiler is borrowed and must outlive the source.
    public LiveProfileSource(Profiler profiler) => m_profiler = profiler;

    public ulong TickFrequency => (ulong)ProfileClock.TicksPerSecond;

    public bool HasFrames => m_profiler.HasFrames;

    public ulong OldestFrame => m_profiler.OldestKeptFrame;

    public ulong NewestFrame => m_profiler.LatestRecordedFrame;

    public uint NameCount => m_profiler.NameCount;

    public ReadOnlySpan<ThreadInfo> Threads => m_profiler.Threads;

    public ReadOnlySpan<CounterInfo> Counters => m_profiler.Counters;

    public FrameRecord? Frame(ulong frameNumber) => m_profiler.Frame(frameNumber);

    public string NameOf(uint id) => m_profiler.NameOf(id);
}
