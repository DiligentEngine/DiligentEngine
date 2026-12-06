using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Xunit;

namespace Diligent.Profiling.Tests;

/// What the views show, computed from a source of known frames: frame times and their statistics,
/// the longest scopes and passes, and the counters as text.
public class ProfileWindowTests
{
    [Fact]
    public void TheNewestFramesTimesAndStatistics()
    {
        KnownSource source = new KnownSource();
        Assert.True(ProfileWindow.LastFrames(source, 10).Empty);
        uint forward = source.Name("forward");
        foreach (long ms in (ReadOnlySpan<long>)[10, 20, 30, 40])
        {
            FrameRecord frame = source.AddFrame(ms);
            if (ms != 40) // the newest frame's GPU passes have not arrived
            {
                KnownSource.AddPass(frame, forward, 1, 1 + (ms / 2));

                // Inside the first: the span is unchanged.
                KnownSource.AddPass(frame, forward, 2, 3);
            }
        }

        FrameRange range = ProfileWindow.LastFrames(source, 3);
        Assert.False(range.Empty);
        Assert.Equal(1ul, range.First);
        Assert.Equal(3ul, range.Last);
        Assert.Equal(0ul, ProfileWindow.LastFrames(source, 100).First);

        List<FrameTime> times = [];
        ProfileWindow.CollectFrameTimes(source, range, times);
        Assert.Equal(3, times.Count);
        Assert.Equal(1ul, times[0].Frame);
        Assert.True(Near(times[0].CpuMs, 20.0));
        Assert.True(times[0].HasGpu);
        Assert.True(Near(times[0].GpuMs, 10.0));
        Assert.True(Near(times[2].CpuMs, 40.0));
        Assert.False(times[2].HasGpu);

        FrameWindowStats stats = ProfileWindow.StatsOf(CollectionsMarshal.AsSpan(times));
        Assert.Equal(3u, stats.Cpu.Count);
        Assert.True(Near(stats.Cpu.Min, 20.0));
        Assert.True(Near(stats.Cpu.Median, 30.0));
        Assert.True(Near(stats.Cpu.Max, 40.0));
        Assert.True(Near(stats.Cpu.Mean, 30.0));
        Assert.Equal(2u, stats.Gpu.Count); // only the frames whose passes arrived
        Assert.True(Near(stats.Gpu.Max, 15.0));
    }

    [Fact]
    public void ScopesRankByTheirOwnTimePassesByTheirs()
    {
        KnownSource source = new KnownSource();
        uint update = source.Name("Update");
        uint physics = source.Name("Physics");
        uint audio = source.Name("Audio");
        uint render = source.Name("Render");
        uint shadows = source.Name("shadows");
        uint forward = source.Name("forward");
        for (int f = 0; f < 2; f++)
        {
            FrameRecord frame = source.AddFrame(16);

            // In the order they end: Update (0..10) holds Physics (1..6) and Audio (6..7, 7..8).
            KnownSource.AddScope(frame, physics, 1, 1, 6);
            KnownSource.AddScope(frame, audio, 1, 6, 7);
            KnownSource.AddScope(frame, audio, 1, 7, 8);
            KnownSource.AddScope(frame, update, 0, 0, 10);
            KnownSource.AddScope(frame, render, 0, 10, 14);
            KnownSource.AddPass(frame, shadows, 0, 2);
            KnownSource.AddPass(frame, forward, 2, 9);
        }

        List<TopEntry> top = [];
        ProfileWindow.CollectTop(source, ProfileWindow.LastFrames(source, 2), TopLane.Scopes, 3,
            top);
        Assert.Equal(3, top.Count); // four names, the three longest kept
        Assert.Equal(physics, top[0].Name);
        Assert.True(Near(top[0].MsPerFrame, 5.0));
        Assert.Equal(render, top[1].Name);
        Assert.True(Near(top[1].MsPerFrame, 4.0));
        Assert.Equal(update, top[2].Name);
        Assert.True(Near(top[2].MsPerFrame, 3.0)); // 10 ms less its children's 7

        ProfileWindow.CollectTop(source, ProfileWindow.LastFrames(source, 2), TopLane.Scopes, 10,
            top);
        Assert.Equal(4, top.Count);
        Assert.Equal(audio, top[3].Name);
        Assert.True(Near(top[3].MsPerFrame, 2.0));
        Assert.True(Near(top[3].CallsPerFrame, 2.0));

        ProfileWindow.CollectTop(source, ProfileWindow.LastFrames(source, 2), TopLane.GpuPasses,
            10, top);
        Assert.Equal(2, top.Count);
        Assert.Equal(forward, top[0].Name);
        Assert.True(Near(top[0].MsPerFrame, 7.0));
        Assert.Equal(shadows, top[1].Name);
    }

    [Fact]
    public void CountersNewestValuesAndMeansAsTextInTheirUnit()
    {
        KnownSource source = new KnownSource();
        uint draws = source.Counter("Draws", CounterUnit.Count);
        uint memory = source.Counter("Texture memory", CounterUnit.Bytes);
        source.Counter("Never set", CounterUnit.Count);
        foreach (double v in (ReadOnlySpan<double>)[10.0, 20.0, 60.0])
        {
            FrameRecord frame = source.AddFrame(16);
            frame.Counters.Add(new CounterValue(draws, v));
            frame.Counters.Add(new CounterValue(memory, v * 1024.0 * 1024.0));
        }

        List<CounterReading> readings = [];
        ProfileWindow.CollectCounters(source, ProfileWindow.LastFrames(source, 10), readings);
        Assert.Equal(3, readings.Count);
        Assert.True(readings[0].Present);
        Assert.True(Near(readings[0].Latest, 60.0));
        Assert.True(Near(readings[0].Mean, 30.0));
        Assert.True(Near(readings[1].Latest, 60.0 * 1024.0 * 1024.0));
        Assert.False(readings[2].Present);

        Assert.Equal("183", ProfileWindow.FormatCounter(183.4, CounterUnit.Count));
        Assert.Equal("0.5 KiB", ProfileWindow.FormatCounter(512.0, CounterUnit.Bytes));
        Assert.Equal("3.0 MiB",
            ProfileWindow.FormatCounter(3.0 * 1024 * 1024, CounterUnit.Bytes));
        Assert.Equal("6.00 GiB",
            ProfileWindow.FormatCounter(6.0 * 1024 * 1024 * 1024, CounterUnit.Bytes));
        Assert.Equal("1.50 ms", ProfileWindow.FormatCounter(1.5, CounterUnit.Milliseconds));
        Assert.Equal("42.3%", ProfileWindow.FormatCounter(42.34, CounterUnit.Percent));
    }

    internal static bool Near(double a, double b) =>
        double.Abs(a - b) <= 1e-4 * double.Max(1.0, double.Abs(b));
}
