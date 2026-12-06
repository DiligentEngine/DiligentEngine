using System;
using System.Globalization;
using System.Threading;
using Diligent.Core;
using Xunit;

namespace Diligent.Profiling.Tests;

/// The capture store: threads record the scopes they finish into rings of their own, the frame end
/// gathers them into a frame record that refers to nothing in the process (names are ids, threads
/// indices), and the last few seconds of records are kept. Each case builds its own profiler
/// rather than poking a shared one.
public class ProfilerTests
{
    [Fact]
    public void UnarmedNothingIsRecordedAndNothingIsKept()
    {
        Profiler p = new Profiler();
        Assert.False(p.Armed);
        p.BeginFrame();
        Assert.False(p.BeginScope("Alpha"));
        p.EndFrame();
        Assert.Null(p.LatestFrame);
        Assert.Equal(1ul, p.CurrentFrameNumber); // frames are counted anyway
        string report = p.BuildReport();
        Assert.Contains("not armed", report, StringComparison.Ordinal);
    }

    [Fact]
    public void AFrameHoldsItsThreadsScopesNestedInTicks()
    {
        Profiler p = new Profiler();
        p.Arm();
        p.BeginFrame();
        Assert.True(p.BeginScope("Outer"));
        Assert.True(p.BeginScope("Inner"));
        Assert.True(p.BeginScope("Deepest"));
        Spin();
        p.EndScope();
        p.EndScope();
        p.EndScope();
        Assert.True(p.BeginScope("Sibling"));
        p.EndScope();
        p.EndFrame();

        FrameRecord? frame = p.LatestFrame;
        Assert.NotNull(frame);
        Assert.Equal(0ul, frame.FrameNumber);
        Assert.True(frame.EndTick >= frame.BeginTick);
        Assert.Single(frame.Threads);
        ThreadFrame thread = frame.Threads[0];
        Assert.Equal(0u, thread.Dropped);

        // Recorded as they finished: the deepest first.
        Assert.Equal(4, thread.Scopes.Count);
        Assert.Equal("Deepest", p.NameOf(thread.Scopes[0].Name));
        Assert.Equal(2u, thread.Scopes[0].Depth);
        Assert.Equal("Inner", p.NameOf(thread.Scopes[1].Name));
        Assert.Equal(1u, thread.Scopes[1].Depth);
        Assert.Equal("Outer", p.NameOf(thread.Scopes[2].Name));
        Assert.Equal(0u, thread.Scopes[2].Depth);
        Assert.Equal("Sibling", p.NameOf(thread.Scopes[3].Name));
        Assert.Equal(0u, thread.Scopes[3].Depth);

        // Each lies inside its parent, and the frame holds them all.
        Assert.True(thread.Scopes[0].BeginTick >= thread.Scopes[1].BeginTick);
        Assert.True(thread.Scopes[0].EndTick <= thread.Scopes[1].EndTick);
        Assert.True(thread.Scopes[1].EndTick <= thread.Scopes[2].EndTick);
        Assert.True(thread.Scopes[0].EndTick > thread.Scopes[0].BeginTick);
        Assert.True(thread.Scopes[2].BeginTick >= frame.BeginTick);
        Assert.True(thread.Scopes[3].EndTick <= frame.EndTick);

        // A name used twice is one name.
        uint outer = thread.Scopes[2].Name;
        p.BeginFrame();
        Assert.True(p.BeginScope("Outer"));
        p.EndScope();
        p.EndFrame();
        Assert.Equal(outer, p.LatestFrame!.Threads[0].Scopes[0].Name);
    }

    /// A record refers to nothing in the process: a name is interned in the table, and a name made
    /// at run time is as good as a literal.
    ///
    /// The Beef also showed the name OUTLIVING the mutable String it came from, which it copied.
    /// A C# string is immutable, so there is nothing to outlive and nothing to copy; what is still
    /// worth holding is that a run time name interns to the same id as its literal.
    [Fact]
    public void ANameMadeAtRunTimeInternsAsALiteralDoes()
    {
        Profiler p = new Profiler();
        p.Arm();
        p.BeginFrame();
        string made = string.Create(CultureInfo.InvariantCulture, $"Pass {7}");
        Assert.True(p.BeginScope(made));
        p.EndScope();
        p.EndFrame();
        uint name = p.LatestFrame!.Threads[0].Scopes[0].Name;
        Assert.Equal("Pass 7", p.NameOf(name));
        Assert.Equal(name, p.InternName("Pass 7"));
    }

    /// Every thread's scopes reach the frame, under the thread's name.
    [Fact]
    public void EveryThreadsScopesReachTheFrameUnderTheThreadsName()
    {
        Profiler p = new Profiler();
        p.Arm();
        p.BeginFrame();
        Thread a = new Thread(() =>
        {
            ThreadNames.SetCurrent("Loader");
            for (int i = 0; i < 5; i++)
            {
                p.BeginScope("Load");
                p.EndScope();
            }
        });

        Thread b = new Thread(() =>
        {
            ThreadNames.SetCurrent("Mixer");
            p.BeginScope("Mix");
            p.BeginScope("Voice");
            p.EndScope();
            p.EndScope();
        });

        a.Start();
        b.Start();
        a.Join();
        b.Join();
        p.EndFrame();

        FrameRecord? frame = p.LatestFrame;
        Assert.NotNull(frame);
        ThreadFrame? loader = ThreadNamed(p, frame, "Loader");
        ThreadFrame? mixer = ThreadNamed(p, frame, "Mixer");
        Assert.NotNull(loader);
        Assert.NotNull(mixer);
        Assert.Equal(5, loader.Scopes.Count);
        Assert.Equal(2, mixer.Scopes.Count);
        Assert.Equal("Voice", p.NameOf(mixer.Scopes[0].Name));
        Assert.Equal(1u, mixer.Scopes[0].Depth);
        Assert.NotEqual(mixer.Thread, loader.Thread);
    }

    /// A scope can be opened by a name kept as an id: a render graph names the same passes every
    /// frame, so it interns once and opens by id.
    [Fact]
    public void AScopeCanBeOpenedByANameKeptAsAnId()
    {
        Profiler p = new Profiler();
        uint shadows = p.InternName("shadows");
        Assert.False(p.BeginScope(shadows), "unarmed");
        p.Arm();
        p.BeginFrame();
        Assert.True(p.BeginScope(shadows));
        p.EndScope();
        p.EndFrame();
        Assert.Equal(shadows, p.LatestFrame!.Threads[0].Scopes[0].Name);
        Assert.Equal("shadows", p.NameOf(shadows));
    }

    /// A full ring drops new scopes and says how many; the next frame has room again.
    [Fact]
    public void AFullRingDropsNewScopesAndSaysHowMany()
    {
        Profiler p = new Profiler();
        p.SetRingCapacity(4, 4);
        p.Arm();
        p.BeginFrame();
        for (int i = 0; i < 10; i++)
        {
            Assert.True(p.BeginScope("Burst"));
            p.EndScope();
        }

        p.EndFrame();
        Assert.Equal(4, p.LatestFrame!.Threads[0].Scopes.Count);
        Assert.Equal(6u, p.LatestFrame.Threads[0].Dropped);

        p.BeginFrame();
        Assert.True(p.BeginScope("Burst"));
        p.EndScope();
        p.EndFrame();
        Assert.Single(p.LatestFrame!.Threads[0].Scopes);
        Assert.Equal(0u, p.LatestFrame.Threads[0].Dropped);
    }

    /// The history keeps the last frames, each found by its number.
    [Fact]
    public void TheHistoryKeepsTheLastFramesEachFoundByItsNumber()
    {
        Profiler p = new Profiler();
        p.SetHistoryLength(3);
        p.Arm();
        for (int f = 0; f < 5; f++)
        {
            p.BeginFrame();
            Assert.True(p.BeginScope("Work"));
            p.EndScope();
            p.EndFrame();
        }

        Assert.Null(p.Frame(0));
        Assert.Null(p.Frame(1));
        Assert.NotNull(p.Frame(2));
        Assert.Equal(2ul, p.Frame(2)!.FrameNumber);
        Assert.NotNull(p.Frame(4));
        Assert.Same(p.Frame(4), p.LatestFrame);
        Assert.Null(p.Frame(5)); // not run yet
        Assert.True(p.Frame(3)!.BeginTick >= p.Frame(2)!.EndTick);
    }

    /// Arms are counted, and an unarmed frame keeps no record; scopes left in a ring when the
    /// profiler is disarmed are let go, not shown later.
    [Fact]
    public void ArmsAreCountedAndAnUnarmedFrameKeepsNoRecord()
    {
        Profiler p = new Profiler();
        p.Arm();
        p.Arm();
        p.Disarm();
        Assert.True(p.Armed);
        p.Disarm();
        Assert.False(p.Armed);
        p.Disarm(); // one too many does not wrap
        Assert.False(p.Armed);
        p.Arm();
        Assert.True(p.Armed);
        p.Disarm();

        p.Arm();
        p.BeginFrame();
        Assert.True(p.BeginScope("Before"));
        p.EndScope();
        p.Disarm();
        p.EndFrame();
        p.Arm();
        p.BeginFrame();
        p.EndFrame();
        Assert.NotNull(p.LatestFrame);
        Assert.Empty(p.LatestFrame.Threads);
    }

    /// GPU passes join their frame's record when they arrive, a frame or two late; passes for a
    /// frame the history no longer keeps are let go.
    [Fact]
    public void GpuPassesJoinTheirFramesRecordWhenTheyArrive()
    {
        Profiler p = new Profiler();
        p.SetHistoryLength(2);
        p.Arm();
        p.BeginFrame();
        p.EndFrame(); // frame 0
        p.BeginFrame();
        p.EndFrame(); // frame 1
        Assert.False(p.Frame(0)!.GpuValid);

        uint shadow = p.InternName("shadow");
        GpuPassEvent[] passes =
        [
            new GpuPassEvent(shadow, 0, 0, 100, 250),
            new GpuPassEvent(shadow, 0, 1, 260, 300),
        ];

        p.SubmitGpuPasses(0, passes);
        Assert.True(p.Frame(0)!.GpuValid);
        Assert.Equal(2, p.Frame(0)!.Gpu.Count);
        Assert.Equal(1u, p.Frame(0)!.Gpu[1].Queue);
        Assert.Equal(250L, p.Frame(0)!.Gpu[0].EndTick);

        // Another render graph of the same frame adds its passes beside them, with its counts.
        GpuPassEvent other = new GpuPassEvent(p.InternName("preview"), 0, 0, 400, 450);
        other.HasCounts = true;
        other.Counts.InputVertices = 36;
        p.SubmitGpuPasses(0, new GpuPassEvent[] { other });
        Assert.Equal(3, p.Frame(0)!.Gpu.Count);
        Assert.True(p.Frame(0)!.Gpu[2].HasCounts);
        Assert.Equal(36ul, p.Frame(0)!.Gpu[2].Counts.InputVertices);
        Assert.False(p.Frame(0)!.Gpu[0].HasCounts);

        p.BeginFrame();
        p.EndFrame(); // frame 2 takes frame 0's slot
        p.SubmitGpuPasses(0, passes);
        Assert.False(p.Frame(2)!.GpuValid);
        Assert.Null(p.Frame(0));
    }

    /// Counters are registered once, and a frame keeps the values set in it, the last one set
    /// winning.
    [Fact]
    public void CountersAreRegisteredOnceAndAFrameKeepsTheValuesSetInIt()
    {
        Profiler p = new Profiler();
        uint draws = p.RegisterCounter("Draws", CounterUnit.Count);
        uint memory = p.RegisterCounter("Texture memory", CounterUnit.Bytes);
        Assert.Equal(draws, p.RegisterCounter("Draws", CounterUnit.Count));
        Assert.Equal(2, p.Counters.Length);
        Assert.Equal(CounterUnit.Bytes, p.Counters[(int)memory].Unit);

        p.Arm();
        p.BeginFrame();
        p.SetCounter(draws, 10.0);
        p.SetCounter(draws, 12.0);
        p.SetCounter(memory, 4096.0);
        p.EndFrame();
        Assert.Equal(2, p.LatestFrame!.Counters.Count);
        Assert.Equal(draws, p.LatestFrame.Counters[0].Counter);
        Assert.Equal(12.0, p.LatestFrame.Counters[0].Value);

        p.BeginFrame();
        p.SetCounter(memory, 8192.0);
        p.EndFrame();
        Assert.Single(p.LatestFrame!.Counters); // draws was not set this frame
        Assert.Equal(memory, p.LatestFrame.Counters[0].Counter);
    }

    /// The report shows the newest frame by thread, indented by depth, then the GPU passes.
    [Fact]
    public void TheReportShowsTheNewestFrameByThreadIndentedByDepth()
    {
        Profiler p = new Profiler();
        p.Arm();
        p.BeginFrame();
        Assert.True(p.BeginScope("Update"));
        Assert.True(p.BeginScope("Physics"));
        p.EndScope();
        p.EndScope();
        p.EndFrame();
        uint pass = p.InternName("forward");
        GpuPassEvent[] gpu = [new GpuPassEvent(pass, 0, 0, 0, 10)];
        p.SubmitGpuPasses(0, gpu);
        string report = p.BuildReport();
        Assert.Contains("=== Profile: frame 0", report, StringComparison.Ordinal);
        Assert.Contains("2 scopes", report, StringComparison.Ordinal);
        Assert.Contains("    Update: ", report, StringComparison.Ordinal);
        Assert.Contains("      Physics: ", report, StringComparison.Ordinal);
        Assert.Contains("[GPU]", report, StringComparison.Ordinal);
        Assert.Contains("    forward: ", report, StringComparison.Ordinal);

        // Update begins first, so it is listed before its child.
        Assert.True(report.IndexOf("Update", StringComparison.Ordinal)
            < report.IndexOf("Physics", StringComparison.Ordinal));
    }

    /// Busy until the tick counter moves, so a scope has a duration it can see.
    private static void Spin()
    {
        long start = ProfileClock.Now();
        while (ProfileClock.Now() == start)
        {
        }
    }

    private static ThreadFrame? ThreadNamed(Profiler p, FrameRecord frame, string name)
    {
        foreach (ThreadFrame thread in frame.Threads)
        {
            if ((thread.Thread < (uint)p.Threads.Length)
                && (p.Threads[(int)thread.Thread].Name == name))
            {
                return thread;
            }
        }

        return null;
    }
}
