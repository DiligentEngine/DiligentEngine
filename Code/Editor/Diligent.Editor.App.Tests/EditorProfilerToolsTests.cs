using System;
using System.Globalization;
using Diligent.Core.IO;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Profiling;
using Diligent.Profiling.Capture;
using Xunit;
using Profiler = Diligent.Profiling.Profiler;

namespace Diligent.Editor.App.Tests;

/// profiler_capture over a test's own profiler and recorder: it waits for the capture, then
/// answers a summary of the file written, and says why when it cannot.
public class EditorProfilerToolsTests
{
    [Fact]
    public void RegisteredOnce()
    {
        Profiler profiler = new Profiler();
        CaptureRecorder recorder = new CaptureRecorder();
        McpServer server = new McpServer();
        EditorProfilerTools.Register(server, SeamsFor(profiler, recorder, "scratch_profiler_tool"));
        Assert.Equal(EditorProfilerTools.ProfilerToolCount, server.ToolCount);
    }

    [Fact]
    public void WaitsForTheCaptureThenAnswersItsSummary()
    {
        Profiler profiler = new Profiler();
        CaptureRecorder recorder = new CaptureRecorder();
        recorder.SetApplication("ToolProbe");
        uint draws = profiler.RegisterCounter("Draws", CounterUnit.Count);

        McpServer server = new McpServer();
        EditorProfilerTools.Register(server, SeamsFor(profiler, recorder, "scratch_profiler_tool"));

        const string Args = "{\"seconds\":0}";
        Assert.Equal(LineState.NotFinished, Pump(server, Args, out _));
        Assert.True(recorder.Capturing);
        Assert.True(profiler.Armed);

        Assert.Equal(LineState.Answered,
            PumpThroughFrames(server, Args, profiler, recorder, draws, 10.0, out Answer? got));
        Assert.NotNull(got);
        Assert.True(got.Ok, got.Error);
        Assert.False(profiler.Armed);

        JsonValue payload = got.Payload!;
        Assert.Equal(recorder.LastCapture, payload.Get("path")!.AsString());
        Assert.Contains("ToolProbe-", payload.Get("path")!.AsString(), StringComparison.Ordinal);
        Assert.EndsWith(".json", payload.Get("chromeTrace")!.AsString(), StringComparison.Ordinal);
        Assert.True(FileSystem.FileExists(payload.Get("chromeTrace")!.AsString()));
        Assert.True(payload.Get("frames")!.AsNumber() >= 1.0);

        JsonValue times = payload.Get("frameMs")!;
        Assert.True(times.Get("min")!.AsNumber(-1.0) >= 0.0);
        Assert.True(times.Get("median")!.AsNumber() <= times.Get("max")!.AsNumber());

        JsonValue scopes = payload.Get("topScopes")!;
        Assert.Equal(1, scopes.Count);
        Assert.Equal("Work", scopes.At(0)!.Get("name")!.AsString());
        Assert.Equal(payload.Get("frames")!.AsNumber(), scopes.At(0)!.Get("count")!.AsNumber());
        Assert.Equal(0, payload.Get("topGpuPasses")!.Count);
        Assert.Equal(10.0, payload.Get("counterAverages")!.Get("Draws")!.AsNumber());
    }

    [Fact]
    public void NamesACaptureAlreadyRunningAndOneThatCouldNotBeWritten()
    {
        Profiler profiler = new Profiler();
        CaptureRecorder recorder = new CaptureRecorder();
        uint draws = profiler.RegisterCounter("Draws", CounterUnit.Count);
        McpServer server = new McpServer();

        // A folder under a file cannot be made, so the capture cannot be written.
        Assert.True(FileSystem.CreateDirectory("scratch_profiler_tool"));
        Assert.True(FileSystem.WriteFile("scratch_profiler_tool/blocker", "x"u8).IsOk);
        EditorProfilerTools.Register(server,
            SeamsFor(profiler, recorder, "scratch_profiler_tool/blocker/inside"));

        // The key (or a player's flag) got there first.
        Assert.True(recorder.Start(profiler, 0.0, "scratch_profiler_tool"));
        Assert.Equal(LineState.Answered, Pump(server, "{}", out Answer? busy));
        Assert.NotNull(busy);
        Assert.False(busy.Ok);
        Assert.Contains("already running", busy.Error, StringComparison.OrdinalIgnoreCase);

        for (int frame = 0; frame < 20; frame++)
        {
            if (!recorder.Capturing)
            {
                break;
            }

            RunFrame(profiler, recorder, draws, 0.0);
        }

        Assert.False(recorder.Capturing);

        Assert.Equal(LineState.NotFinished, Pump(server, "{\"seconds\":0}", out _));
        Assert.Equal(LineState.Answered,
            PumpThroughFrames(server, "{\"seconds\":0}", profiler, recorder, draws, 0.0,
                out Answer? failed));
        Assert.NotNull(failed);
        Assert.False(failed.Ok);
        Assert.Contains("could not be written", failed.Error, StringComparison.OrdinalIgnoreCase);
    }

    /// What tells a GPU pass limited by its triangles from one limited by its pixels: summed over
    /// the capture, beside its time.
    [Fact]
    public void AGpuPassCarriesTheTrianglesAndShaderRunsItTook()
    {
        Profiler profiler = new Profiler();
        CaptureRecorder recorder = new CaptureRecorder();
        recorder.SetApplication("ToolProbe");
        uint draws = profiler.RegisterCounter("Draws", CounterUnit.Count);

        McpServer server = new McpServer();
        EditorProfilerTools.Register(server,
            SeamsFor(profiler, recorder, "scratch_profiler_tool_gpu"));

        const string Args = "{\"seconds\":0}";
        Assert.Equal(LineState.NotFinished, Pump(server, Args, out _));

        Answer? got = null;
        LineState state = LineState.NotFinished;
        for (int frame = 0; frame < 20; frame++)
        {
            RunFrame(profiler, recorder, draws, 10.0, true);
            state = Pump(server, Args, out got);
            if (state != LineState.NotFinished)
            {
                break;
            }
        }

        Assert.Equal(LineState.Answered, state);
        Assert.NotNull(got);
        Assert.True(got.Ok, got.Error);

        JsonValue passes = got.Payload!.Get("topGpuPasses")!;
        Assert.Equal(1, passes.Count);

        JsonValue cascade = passes.At(0)!;
        Assert.Equal("shadow.cascade", cascade.Get("name")!.AsString());
        double count = cascade.Get("count")!.AsNumber();
        Assert.True(count >= 1.0);
        Assert.Equal(1000.0 * count, cascade.Get("triangles")!.AsNumber());
        Assert.Equal(1500.0 * count, cascade.Get("vertexShaderRuns")!.AsNumber());
        Assert.Equal(4096.0 * count, cascade.Get("pixelShaderRuns")!.AsNumber());
    }

    private static ProfilerToolSeams SeamsFor(Profiler profiler, CaptureRecorder recorder,
        string folder) =>
        new ProfilerToolSeams
        {
            Profiler = profiler,
            Recorder = recorder,
            Folder = folder,
        };

    private static LineState Pump(McpServer server, string argumentsJson, out Answer? outAnswer)
    {
        outAnswer = null;
        string line = string.Create(CultureInfo.InvariantCulture,
            $"{{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/call\",\"params\":{{\"name\":\"profiler_capture\",\"arguments\":{argumentsJson}}}}}");

        LineState state = server.HandleLine(line, out string reply);
        if (state != LineState.Answered)
        {
            return state;
        }

        JsonValue response = JsonValue.Parse(reply);
        JsonValue result = response.Get("result")!;
        bool ok = !(result.Get("isError")?.AsBool() ?? false);
        string text = result.Get("content")!.At(0)!.Get("text")!.AsString();
        outAnswer = new Answer
        {
            Ok = ok,
            Payload = ok ? JsonValue.Parse(text) : null,
            Error = ok ? string.Empty : text,
        };

        return state;
    }

    /// One frame of the host: a scope, a counter, the frame's end and the recorder advanced;
    /// with `gpu`, a "shadow.cascade" GPU pass whose pipeline statistics are 1000 triangles,
    /// 1500 vertex shader runs and 4096 pixel shader runs.
    private static void RunFrame(Profiler profiler, CaptureRecorder recorder, uint counter,
        double value, bool gpu = false)
    {
        profiler.BeginFrame();
        ulong frame = profiler.CurrentFrameNumber;
        if (profiler.BeginScope("Work"))
        {
            profiler.EndScope();
        }

        profiler.SetCounter(counter, value);
        profiler.EndFrame();
        if (gpu)
        {
            GpuPassEvent pass = new GpuPassEvent(profiler.InternName("shadow.cascade"), 0, 0, 100,
                200)
            {
                HasCounts = true,
            };

            pass.Counts.InputPrimitives = 1000;
            pass.Counts.VertexInvocations = 1500;
            pass.Counts.FragmentInvocations = 4096;
            profiler.SubmitGpuPasses(frame, [pass]);
        }

        _ = recorder.OnFrameEnd(profiler);
    }

    /// Re-entered a frame at a time until it answers.
    private static LineState PumpThroughFrames(McpServer server, string args, Profiler profiler,
        CaptureRecorder recorder, uint counter, double value, out Answer? outAnswer)
    {
        outAnswer = null;
        LineState state = LineState.NotFinished;
        for (int frame = 0; frame < 20; frame++)
        {
            RunFrame(profiler, recorder, counter, value);
            state = Pump(server, args, out outAnswer);
            if (state != LineState.NotFinished)
            {
                break;
            }
        }

        return state;
    }
}
