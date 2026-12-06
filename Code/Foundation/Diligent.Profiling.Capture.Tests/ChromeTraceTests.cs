using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core.IO;
using Diligent.Json;
using Xunit;

namespace Diligent.Profiling.Capture.Tests;

/// The Chrome trace export: a source's frames as the JSON chrome://tracing and Perfetto open, a
/// lane per thread plus the frames and the GPU, counters as counter tracks.
[Collection("ProfilingCapture")]
public unsafe class ChromeTraceTests
{
    private static void Record(Profiler p)
    {
        ArgumentNullException.ThrowIfNull(p);

        uint draws = p.RegisterCounter("Draws", CounterUnit.Count);
        p.Arm();
        for (uint f = 0; f < 2; f++)
        {
            p.BeginFrame();
            Assert.True(p.BeginScope("Update"));
            Assert.True(p.BeginScope("Physics"));
            long start = ProfileClock.Now();
            while (ProfileClock.Now() == start)
            {
            }

            p.EndScope();
            p.EndScope();
            p.SetCounter(draws, 7.0 + f);
            p.EndFrame();
        }

        long begin = p.Frame(0)!.BeginTick;

        // One millisecond.
        GpuPassEvent pass = new GpuPassEvent(p.InternName("forward"), 0, 0, begin,
            begin + (ProfileClock.TicksPerSecond / 1000));
        pass.HasCounts = true;
        pass.Counts.FragmentInvocations = 4096;
        GpuPassEvent[] passes = [pass];
        p.SubmitGpuPasses(0, passes);
    }

    [Fact]
    public void FramesALanePerThreadTheGpuLaneAndTheCounters()
    {
        Profiler p = new Profiler();
        Record(p);
        LiveProfileSource live = new LiveProfileSource(p);
        string text = ChromeTrace.Write(live, 0, 1, "Probe");
        JsonValue trace = JsonValue.Parse(text);
        Assert.True(trace.Get("traceEvents")!.IsArray);

        Assert.True(LaneNamed(trace, "Frames"));
        Assert.True(LaneNamed(trace, "GPU"));
        Assert.True(LaneNamed(trace, p.Threads[0].Name));

        // A bar for each frame, the first at zero.
        List<JsonValue> frames = Events(trace, "Frame 0", "X");
        Assert.Single(frames);
        Assert.Equal(0.0, frames[0].Get("ts")!.AsNumber(-1));
        Assert.Single(Events(trace, "Frame 1", "X"));

        // Scopes nest by time on their thread's lane.
        List<JsonValue> update = Events(trace, "Update", "X");
        List<JsonValue> physics = Events(trace, "Physics", "X");
        Assert.Equal(2, update.Count);
        Assert.Equal(2, physics.Count);
        double outerStart = update[0].Get("ts")!.AsNumber();
        double innerStart = physics[0].Get("ts")!.AsNumber();
        Assert.True(innerStart >= outerStart);
        Assert.True(innerStart + physics[0].Get("dur")!.AsNumber()
            <= outerStart + update[0].Get("dur")!.AsNumber() + 0.001);

        // The spin shows.
        Assert.True(physics[0].Get("dur")!.AsNumber() > 0);
        Assert.Equal(update[0].Get("tid")!.AsNumber(), physics[0].Get("tid")!.AsNumber());

        // The GPU pass with its counts, a millisecond long.
        List<JsonValue> forward = Events(trace, "forward", "X");
        Assert.Single(forward);
        Assert.True(double.Abs(forward[0].Get("dur")!.AsNumber() - 1000.0) < 10.0,
            string.Create(CultureInfo.InvariantCulture,
                $"{forward[0].Get("dur")!.AsNumber()} us"));
        Assert.Equal(4096.0,
            forward[0].Get("args")!.Get("fragment invocations")!.AsNumber());

        // The counter: a value each frame.
        List<JsonValue> draws = Events(trace, "Draws", "C");
        Assert.Equal(2, draws.Count);
        Assert.Equal(8.0, draws[1].Get("args")!.Get("value")!.AsNumber());
    }

    [Fact]
    public void ACaptureReadBackExportsAsTheLiveStoreDid()
    {
        Profiler p = new Profiler();
        Record(p);
        LiveProfileSource live = new LiveProfileSource(p);
        MemoryStream bytes = new MemoryStream();
        ProfileStreamWriter writer = new ProfileStreamWriter(bytes);
        StreamHeader header = new StreamHeader
        {
            TickFrequency = live.TickFrequency,
        };

        Assert.True(writer.WriteHeader(header));
        for (ulong n = 0; n <= 1; n++)
        {
            Assert.True(writer.WriteFrame(live, live.Frame(n)!));
        }

        _ = bytes.Seek(0, System.IO.SeekOrigin.Begin);
        ProfileCapture capture = new ProfileCapture();
        Assert.True(capture.Read(bytes));
        string fromCapture = ChromeTrace.Write(capture, 0, 1, "Probe");
        string fromLive = ChromeTrace.Write(live, 0, 1, "Probe");
        Assert.Equal(fromLive, fromCapture);
    }

    /// A capture on another clock (nanoseconds, say) exports in microseconds all the same.
    [Fact]
    public void ACaptureOnAnotherClockExportsInMicroseconds()
    {
        MemoryStream bytes = new MemoryStream();
        BinaryWriter w = new BinaryWriter(bytes);
        _ = w.Write(ProfileStream.Magic);
        _ = w.Write(ProfileStream.Version);
        _ = w.Write(1000000000ul);
        _ = w.WriteString("Raptor");
        _ = w.WriteString("Linux64");
        _ = w.WriteString("test");

        // One frame of 2 ms: tag, length, then the record with no threads, GPU or counters.
        MemoryStream frame = new MemoryStream();
        BinaryWriter f = new BinaryWriter(frame);
        _ = f.Write(0ul);
        _ = f.Write(5000000L);
        _ = f.Write(7000000L);
        _ = f.Write(0u);
        _ = f.Write((byte)0);
        _ = f.Write(0u);
        _ = f.Write(0u);
        _ = w.Write((byte)StreamChunk.Frame);
        _ = w.Write((uint)frame.Bytes.Length);
        _ = w.WriteBytes(frame.Bytes);

        _ = bytes.Seek(0, System.IO.SeekOrigin.Begin);
        ProfileCapture capture = new ProfileCapture();
        Assert.True(capture.Read(bytes));
        JsonValue trace = JsonValue.Parse(ChromeTrace.Write(capture, 0, 0, "Raptor"));
        List<JsonValue> frames = Events(trace, "Frame 0", "X");
        Assert.Single(frames);
        Assert.Equal(2000.0, frames[0].Get("dur")!.AsNumber());
    }

    /// The events named name with phase phase, borrowed from trace.
    private static List<JsonValue> Events(JsonValue trace, string name, string phase)
    {
        List<JsonValue> outEvents = [];
        JsonValue events = trace.Get("traceEvents")!;
        for (int i = 0; i < events.Count; i++)
        {
            JsonValue e = events.At(i)!;
            if (string.Equals(e.Get("name")?.AsString(), name, StringComparison.Ordinal)
                && string.Equals(e.Get("ph")?.AsString(), phase, StringComparison.Ordinal))
            {
                outEvents.Add(e);
            }
        }

        return outEvents;
    }

    private static bool LaneNamed(JsonValue trace, string laneName)
    {
        foreach (JsonValue e in Events(trace, "thread_name", "M"))
        {
            if (string.Equals(e.Get("args")?.Get("name")?.AsString(), laneName,
                StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
