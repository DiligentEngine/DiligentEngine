using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using Diligent.Core.IO;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Profiling;
using Diligent.Profiling.Capture;

namespace Diligent.Editor.App;

/// What the profiler tool drives: the process's profiler and capture recorder (a test's own), and the
/// folder captures go in.
public sealed class ProfilerToolSeams
{
    /// BORROWED, both.
    public Profiler? Profiler;

    public CaptureRecorder? Recorder;

    public string Folder = string.Empty;
}

/// profiler_capture: a capture of the next few seconds of the running editor (its pages and any
/// Play-in-editor game, one process), written as files and answered as a summary an agent can act on.
/// Only the editor host serves it: a capture needs frames to run, and the headless host runs none
/// while a call waits. Re-entered each pump while the recorder runs, then reads the written capture
/// back as a source and summarises it.
public static class EditorProfilerTools
{
    /// How many tools Register registers; a tripwire like WindowToolCount.
    public const int ProfilerToolCount = 1;

    private const double DefaultSeconds = 3.0;

    private const double MaxSeconds = 30.0;

    private const int TopCount = 10;

    /// What an agent reads first: frame times, where the time went (CPU scopes and GPU passes by
    /// total over the capture), and each counter's average. False when the file does not read back.
    public static bool Summarise(string path, JsonValue outResult, out string outError)
    {
        outError = string.Empty;
        using FileStream file = new FileStream(path, FileMode.Read);
        ProfileCapture capture = new ProfileCapture();
        if (!file.IsValid || !capture.Read(file) || !capture.HasFrames)
        {
            outError = string.Create(CultureInfo.InvariantCulture,
                $"the capture at {path} could not be read back");
            return false;
        }

        double toMs = 1000.0 / System.Math.Max(capture.TickFrequency, 1UL);
        List<double> frameMs = [];
        List<Total> scopes = [];
        List<Total> passes = [];
        ReadOnlySpan<CounterInfo> counters = capture.Counters;
        double[] counterSum = new double[counters.Length];
        int[] counterFrames = new int[counters.Length];
        for (ulong n = capture.OldestFrame; n <= capture.NewestFrame; n++)
        {
            FrameRecord? frame = capture.Frame(n);
            if (frame == null)
            {
                continue;
            }

            frameMs.Add((frame.EndTick - frame.BeginTick) * toMs);
            foreach (ThreadFrame thread in frame.Threads)
            {
                foreach (ScopeEvent scopeEvent in thread.Scopes)
                {
                    Add(scopes, capture.NameOf(scopeEvent.Name),
                        (scopeEvent.EndTick - scopeEvent.BeginTick) * toMs);
                }
            }

            foreach (GpuPassEvent pass in frame.Gpu)
            {
                AddPass(passes, capture.NameOf(pass.Name),
                    (pass.EndTick - pass.BeginTick) * toMs, pass);
            }

            foreach (CounterValue value in frame.Counters)
            {
                if (value.Counter < (uint)counters.Length)
                {
                    counterSum[value.Counter] += value.Value;
                    counterFrames[value.Counter]++;
                }
            }
        }

        frameMs.Sort();

        outResult.Set("path", JsonValue.MakeString(path));
        string jsonPath = path.EndsWith(".aeprofile", StringComparison.Ordinal)
            ? path[..^".aeprofile".Length]
            : path;
        outResult.Set("chromeTrace", JsonValue.MakeString(jsonPath + ".json"));
        outResult.Set("frames", JsonValue.MakeNumber(frameMs.Count));
        JsonValue times = JsonValue.MakeObject();
        if (frameMs.Count > 0)
        {
            times.Set("min", JsonValue.MakeNumber(frameMs[0]));
            times.Set("median", JsonValue.MakeNumber(frameMs[frameMs.Count / 2]));
            times.Set("max", JsonValue.MakeNumber(frameMs[^1]));
        }

        outResult.Set("frameMs", times);
        outResult.Set("topScopes", Top(scopes));
        outResult.Set("topGpuPasses", Top(passes));
        JsonValue averages = JsonValue.MakeObject();
        for (int i = 0; i < counters.Length; i++)
        {
            if (counterFrames[i] > 0)
            {
                averages.Set(counters[i].Name,
                    JsonValue.MakeNumber(counterSum[i] / counterFrames[i]));
            }
        }

        outResult.Set("counterAverages", averages);
        return true;
    }

    public static void Register(McpServer server, ProfilerToolSeams seams)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(seams);
        SchemaBuilder schema = new SchemaBuilder();
        _ = schema.Number("seconds", "How long to capture (default 3, at most 30).");
        server.RegisterTool("profiler_capture",
            "Capture the next few seconds of the running editor (its pages and any Play-in-editor game) with the profiler, and answer a summary: frame times (min, median, max), the CPU scopes and GPU passes that took longest over the capture (each GPU pass with the triangles, vertex and pixel shader runs it took over the capture, where the device counts them), and each counter's average (draws, passes, GPU memory). The capture is written as a .aeprofile (the profile stream) and Chrome trace JSON beside it (Perfetto, chrome://tracing); both paths are in the answer. The call lasts the capture plus a few frames.",
            schema.Build(), ToolAnnotations.ReadOnly,
            (ToolCall call, JsonValue arguments, JsonValue outResult, out string outError) =>
                CaptureCall(seams, call, arguments, outResult, out outError));
    }

    private static void Add(List<Total> totals, string name, double ms)
    {
        foreach (Total total in totals)
        {
            if (total.Name == name)
            {
                total.Ms += ms;
                total.Count++;
                return;
            }
        }

        totals.Add(new Total
        {
            Name = name,
            Ms = ms,
            Count = 1,
        });
    }

    private static void AddPass(List<Total> totals, string name, double ms, GpuPassEvent pass)
    {
        Add(totals, name, ms);
        if (!pass.HasCounts)
        {
            return;
        }

        foreach (Total total in totals)
        {
            if (total.Name == name)
            {
                total.HasCounts = true;
                total.Triangles += pass.Counts.InputPrimitives;
                total.VertexShaderRuns += pass.Counts.VertexInvocations;
                total.PixelShaderRuns += pass.Counts.FragmentInvocations;
                return;
            }
        }
    }

    /// The longest by total first, the first TopCount of them.
    private static JsonValue Top(List<Total> totals)
    {
        totals.Sort((a, b) => b.Ms.CompareTo(a.Ms));
        JsonValue output = JsonValue.MakeArray();
        for (int i = 0; i < System.Math.Min(totals.Count, TopCount); i++)
        {
            JsonValue row = JsonValue.MakeObject();
            row.Set("name", JsonValue.MakeString(totals[i].Name));
            row.Set("totalMs", JsonValue.MakeNumber(totals[i].Ms));
            row.Set("count", JsonValue.MakeNumber(totals[i].Count));
            if (totals[i].HasCounts)
            {
                row.Set("triangles", JsonValue.MakeNumber(totals[i].Triangles));
                row.Set("vertexShaderRuns",
                    JsonValue.MakeNumber(totals[i].VertexShaderRuns));
                row.Set("pixelShaderRuns", JsonValue.MakeNumber(totals[i].PixelShaderRuns));
            }

            output.Add(row);
        }

        return output;
    }

    private static ToolOutcome CaptureCall(ProfilerToolSeams seams, ToolCall call,
        JsonValue arguments, JsonValue outResult, out string outError)
    {
        outError = string.Empty;
        CaptureRecorder recorder = seams.Recorder!;
        if (call.State is CaptureWait wait)
        {
            // Re-entered: this call, one pump later.
            if (recorder.Capturing)
            {
                if (wait.Clock.Elapsed.TotalSeconds > ((wait.Seconds * 4.0) + 30.0))
                {
                    outError =
                        "the capture did not finish (the editor stopped running frames?)";
                    return ToolOutcome.Failed;
                }

                return ToolOutcome.NotFinished;
            }

            if (recorder.LastCapture == wait.Previous)
            {
                outError = "the capture could not be written (log_read says why)";
                return ToolOutcome.Failed;
            }

            return Summarise(recorder.LastCapture, outResult, out outError)
                ? ToolOutcome.Answered
                : ToolOutcome.Failed;
        }

#if !DILIGENT_PROFILING
        // The Beef wrote `#if SHIPPING` here; this build defines DILIGENT_PROFILING everywhere but
        // the shipping configuration, which is the same line drawn from the other side.
        outError = "the profiler is compiled out of this build (ShippingRelease)";
        return ToolOutcome.Failed;
#else
        if (recorder.Capturing)
        {
            outError = "a capture is already running; call again when it has finished";
            return ToolOutcome.Failed;
        }

        double seconds = DefaultSeconds;
        JsonValue? given = arguments?.Get("seconds");
        if (given != null)
        {
            seconds = given.AsNumber(DefaultSeconds);
        }

        seconds = System.Math.Clamp(seconds, 0.0, MaxSeconds);
        CaptureWait started = new CaptureWait
        {
            Seconds = seconds,
            Previous = recorder.LastCapture,
        };
        started.Clock.Start();
        if (!recorder.Start(seams.Profiler!, seconds, seams.Folder))
        {
            outError = "the capture could not start";
            return ToolOutcome.Failed;
        }

        call.State = started;
        return ToolOutcome.NotFinished;
#endif
    }

    /// One capture in flight, the call's state.
    private sealed class CaptureWait
    {
        public double Seconds;

        /// The recorder's last capture before this one.
        public string Previous = string.Empty;

        public Stopwatch Clock { get; } = new Stopwatch();
    }

    private sealed class Total
    {
        public string Name = string.Empty;

        public double Ms;

        public int Count;

        /// A GPU pass's pipeline statistics, summed over the capture, where the device counts them:
        /// what tells a pass limited by its triangles from one limited by its pixels.
        public bool HasCounts;

        public ulong Triangles;

        public ulong VertexShaderRuns;

        public ulong PixelShaderRuns;
    }
}
