using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Diligent.Core.IO;
using Diligent.Json;
using Xunit;
using static Diligent.Core.IO.FileSystem;
using FileMode = Diligent.Core.IO.FileMode;

namespace Diligent.Profiling.Capture.Tests;

/// The capture recorder: arms the profiler for the time asked, waits for the last frames' GPU
/// passes, then writes a profile stream file and Chrome trace JSON beside it, and lets the
/// profiler go.
///
/// Serialized with the Chrome trace cases: both drive a Profiler, whose clock and name table are
/// process wide.
[Collection("ProfilingCapture")]
public class CaptureRecorderTests
{
    [Fact]
    public void ACaptureBecomesAStreamFileAndAChromeTraceThenLetsGo()
    {
        Profiler p = new Profiler();
        CaptureRecorder recorder = new CaptureRecorder();
        recorder.SetApplication("Probe");
        recorder.SetBuild("Linux64", "test");
        Assert.Equal(string.Empty, recorder.LastCapture);
        Assert.True(recorder.Start(p, 0.0, "scratch_profile_captures/nested"));
        Assert.True(p.Armed);

        // One at a time.
        Assert.False(recorder.Start(p, 1.0, "scratch_profile_captures"));

        uint frames = 0;
        bool written = false;
        while (!written && (frames < 20))
        {
            p.BeginFrame();
            Assert.True(p.BeginScope("Work"));
            p.EndScope();
            p.EndFrame();
            written = recorder.OnFrameEnd(p);
            frames++;
        }

        Assert.True(written);
        Assert.True(frames == CaptureRecorder.GpuGraceFrames, string.Create(
            CultureInfo.InvariantCulture,
            $"{frames} frames: the time was up at once, then the grace"));
        Assert.False(p.Armed);
        Assert.False(recorder.Capturing);
        Assert.NotEqual(string.Empty, recorder.LastCapture);
        Assert.EndsWith(".aeprofile", recorder.LastCapture, StringComparison.Ordinal);

        // The stream reads back as a capture of the recorded frames, named and built as set.
        {
            FileStream file = new FileStream(recorder.LastCapture, FileMode.Read);
            try
            {
                Assert.True(file.IsValid);
                ProfileCapture capture = new ProfileCapture();
                Assert.True(capture.Read(file));
                Assert.Equal("Probe", capture.Header.Application);
                Assert.Equal("Linux64", capture.Header.Platform);
                Assert.Equal("test", capture.Header.Build);
                Assert.True(capture.FrameCount >= 1);

                // From the frame it started on.
                Assert.Equal(0ul, capture.OldestFrame);
                Assert.Equal("Work",
                    capture.NameOf(capture.Frame(capture.OldestFrame)!.Threads[0].Scopes[0].Name));
            }
            finally
            {
                file.Dispose();
            }
        }

        // The Chrome trace beside it.
        string jsonPath = recorder.LastCapture[..^".aeprofile".Length] + ".json";
        List<byte> bytes = [];
        Assert.True(ReadFile(jsonPath, bytes).IsOk);
        JsonValue trace = JsonValue.Parse(
            Encoding.UTF8.GetString(CollectionsMarshal.AsSpan(bytes)));
        Assert.True(trace.Get("traceEvents")!.IsArray);
    }

    /// The editor's panel saves what it recorded this way, as the recorder writes a capture.
    [Fact]
    public void AnySourcesFramesARecordingsTooAsTheStreamAndTheChromeTrace()
    {
        Profiler p = new Profiler();
        p.Arm();
        LiveProfileSource live = new LiveProfileSource(p);
        ProfileRecording recording = new ProfileRecording();
        recording.Begin(live);
        for (uint f = 0; f < 3; f++)
        {
            p.BeginFrame();
            Assert.True(p.BeginScope("Panel"));
            p.EndScope();
            p.EndFrame();
        }

        recording.Pull(live, 0);
        Assert.True(CreateDirectory("scratch_capture_files"));

        StreamHeader header = new StreamHeader
        {
            TickFrequency = recording.TickFrequency,
            Application = "Editor",
        };

        string path = CaptureRecorder.WriteCaptureFiles(recording, recording.OldestFrame,
            recording.NewestFrame, "scratch_capture_files/saved", header);
        Assert.Equal("scratch_capture_files/saved.aeprofile", path);
        {
            FileStream file = new FileStream(path, FileMode.Read);
            try
            {
                Assert.True(file.IsValid);
                ProfileCapture capture = new ProfileCapture();
                Assert.True(capture.Read(file));
                Assert.Equal(3, capture.FrameCount);
                Assert.Equal("Editor", capture.Header.Application);
            }
            finally
            {
                file.Dispose();
            }
        }

        Assert.True(FileExists("scratch_capture_files/saved.json"));

        // A folder that is not there: nothing written, an empty answer.
        Assert.Equal(string.Empty, CaptureRecorder.WriteCaptureFiles(recording, 0, 0,
            "scratch_no_such_folder/x/saved", header));
    }
}

/// A Profiler's clock and interned name table are process wide, so these suites never run beside
/// each other.
[CollectionDefinition("ProfilingCapture", DisableParallelization = true)]
public sealed class ProfilingCaptureCollection
{
}
