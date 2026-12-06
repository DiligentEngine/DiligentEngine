using System;
using System.Globalization;
using Diligent.Json;

namespace Diligent.Profiling.Capture;

/// A profile source's frames as Chrome trace JSON, the format chrome://tracing and Perfetto open:
/// a "Frames" lane with one bar a frame, a lane per thread with its scopes as complete events
/// (they nest by time), a "GPU" lane with the passes (their pipeline statistics as arguments), and
/// each counter as a counter track. Times are microseconds from the first frame's start, converted
/// by the source's tick frequency, so a capture recorded on another clock (nanoseconds, say)
/// exports the same.
public static class ChromeTrace
{
    private const double FramesLane = 0;
    private const double GpuLane = 1000000;

    /// Frames firstFrame..lastFrame of source (those it holds) as Chrome trace JSON text. title
    /// names the process (the application).
    public static string Write(IProfileSource source, ulong firstFrame, ulong lastFrame,
        string title)
    {
        ArgumentNullException.ThrowIfNull(source);

        JsonValue events = JsonValue.MakeArray();
        double frequency = ulong.Max(source.TickFrequency, 1);
        long origin = 0;
        for (ulong n = firstFrame; n <= lastFrame; n++)
        {
            FrameRecord? found = source.Frame(n);
            if (found != null)
            {
                origin = found.BeginTick;
                break;
            }
        }

        double Us(long tick) => (tick - (double)origin) * 1.0e6 / frequency;
        double LengthUs(long begin, long end) =>
            ((end >= begin) ? (end - begin) : 0) * 1.0e6 / frequency;

        // Lanes: the frames, each thread (its index + 1), the GPU.
        JsonValue process = Event("process_name", "M", 0);
        JsonValue processArgs = JsonValue.MakeObject();
        processArgs.Set("name", JsonValue.MakeString(title));
        process.Set("args", processArgs);
        events.Add(process);
        AddLane(events, FramesLane, "Frames", 0);
        foreach (ThreadInfo thread in source.Threads)
        {
            AddLane(events, thread.Index + 1.0, thread.Name, thread.Index + 1.0);
        }

        AddLane(events, GpuLane, "GPU", GpuLane);

        for (ulong n = firstFrame; n <= lastFrame; n++)
        {
            FrameRecord? frame = source.Frame(n);
            if (frame == null)
            {
                continue;
            }

            string frameName = string.Create(CultureInfo.InvariantCulture,
                $"Frame {frame.FrameNumber}");
            events.Add(Complete(frameName, FramesLane, Us(frame.BeginTick),
                LengthUs(frame.BeginTick, frame.EndTick)));

            foreach (ThreadFrame thread in frame.Threads)
            {
                foreach (ScopeEvent scopeEvent in thread.Scopes)
                {
                    events.Add(Complete(source.NameOf(scopeEvent.Name), thread.Thread + 1.0,
                        Us(scopeEvent.BeginTick),
                        LengthUs(scopeEvent.BeginTick, scopeEvent.EndTick)));
                }
            }

            foreach (GpuPassEvent pass in frame.Gpu)
            {
                JsonValue e = Complete(source.NameOf(pass.Name), GpuLane, Us(pass.BeginTick),
                    LengthUs(pass.BeginTick, pass.EndTick));
                if (pass.HasCounts)
                {
                    JsonValue args = JsonValue.MakeObject();
                    args.Set("input primitives",
                        JsonValue.MakeNumber(pass.Counts.InputPrimitives));
                    args.Set("vertex invocations",
                        JsonValue.MakeNumber(pass.Counts.VertexInvocations));
                    args.Set("fragment invocations",
                        JsonValue.MakeNumber(pass.Counts.FragmentInvocations));
                    args.Set("compute invocations",
                        JsonValue.MakeNumber(pass.Counts.ComputeInvocations));
                    e.Set("args", args);
                }

                events.Add(e);
            }

            ReadOnlySpan<CounterInfo> counters = source.Counters;
            foreach (CounterValue value in frame.Counters)
            {
                if (value.Counter >= (uint)counters.Length)
                {
                    continue;
                }

                JsonValue e = Event(counters[(int)value.Counter].Name, "C", 0);
                e.Set("ts", JsonValue.MakeNumber(Us(frame.BeginTick)));
                JsonValue args = JsonValue.MakeObject();
                args.Set("value", JsonValue.MakeNumber(value.Value));
                e.Set("args", args);
                events.Add(e);
            }
        }

        JsonValue root = JsonValue.MakeObject();
        root.Set("traceEvents", events);
        root.Set("displayTimeUnit", JsonValue.MakeString("ms"));
        return root.ToString();
    }

    private static JsonValue Event(string name, string phase, double lane)
    {
        JsonValue e = JsonValue.MakeObject();
        e.Set("name", JsonValue.MakeString(name));
        e.Set("ph", JsonValue.MakeString(phase));
        e.Set("pid", JsonValue.MakeNumber(1));
        e.Set("tid", JsonValue.MakeNumber(lane));
        return e;
    }

    /// A lane's name and its place among the lanes.
    private static void AddLane(JsonValue events, double lane, string name, double sortIndex)
    {
        JsonValue e = Event("thread_name", "M", lane);
        JsonValue args = JsonValue.MakeObject();
        args.Set("name", JsonValue.MakeString(name));
        e.Set("args", args);
        events.Add(e);

        JsonValue sort = Event("thread_sort_index", "M", lane);
        JsonValue sortArgs = JsonValue.MakeObject();
        sortArgs.Set("sort_index", JsonValue.MakeNumber(sortIndex));
        sort.Set("args", sortArgs);
        events.Add(sort);
    }

    private static JsonValue Complete(string name, double lane, double startUs,
        double durationUs)
    {
        JsonValue e = Event(name, "X", lane);
        e.Set("ts", JsonValue.MakeNumber(startUs));
        e.Set("dur", JsonValue.MakeNumber(durationUs));
        return e;
    }
}
