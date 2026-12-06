using Diligent.Core.IO;
using Xunit;
using SeekOrigin = System.IO.SeekOrigin;

namespace Diligent.Profiling.Tests;

/// A viewer's own copy of frames: the frames after it began, once their GPU passes have had time
/// to land, with the tables they lean on; the oldest dropped when full; a source like any other,
/// so it saves as a capture. The store it copies from is left alone.
public class ProfileRecordingTests
{
    [Fact]
    public void FramesAfterItBeganOnceSettledWithTheirTables()
    {
        Profiler p = new Profiler();
        p.Arm();
        RunFrames(p, 3); // before it began: not recorded
        LiveProfileSource live = new LiveProfileSource(p);
        ProfileRecording recording = new ProfileRecording();
        Assert.False(recording.HasFrames);
        recording.Begin(live);
        Assert.Equal(live.TickFrequency, recording.TickFrequency);

        RunFrames(p, 6, 5); // frames 3..8; frame 5 interns a new name

        // A GPU pass for frame 4 arrives late, as a pass does; the recording waits for it.
        long begin = p.Frame(4)!.BeginTick;
        GpuPassEvent pass = new GpuPassEvent(p.InternName("forward"), 0, 0, begin, begin + 10);
        p.SubmitGpuPasses(4, new GpuPassEvent[] { pass });

        recording.Pull(live); // settled: up to 8 - 4 = frame 4
        Assert.True(recording.HasFrames);
        Assert.Equal(3ul, recording.OldestFrame);
        Assert.Equal(4ul, recording.NewestFrame);
        Assert.NotNull(recording.Frame(4));
        Assert.True(recording.Frame(4)!.GpuValid);
        Assert.Single(recording.Frame(4)!.Gpu);
        Assert.Equal("forward", recording.NameOf(recording.Frame(4)!.Gpu[0].Name));
        Assert.Null(recording.Frame(2)); // before it began

        recording.Pull(live, 0); // stopping: the rest as they are
        Assert.Equal(8ul, recording.NewestFrame);
        Assert.Equal(6u, recording.FrameCount);
        FrameRecord? late = recording.Frame(5);
        Assert.NotNull(late);
        Assert.Single(late.Threads);
        Assert.Single(late.Threads[0].Scopes);
        Assert.Equal("Late", recording.NameOf(late.Threads[0].Scopes[0].Name));
        Assert.Equal(live.Threads.Length, recording.Threads.Length);

        // A second pull with nothing new copies nothing twice.
        recording.Pull(live, 0);
        Assert.Equal(6u, recording.FrameCount);

        // The store it copies from is untouched: its history is all still there.
        Assert.Equal(0ul, live.OldestFrame);
        Assert.Equal(8ul, live.NewestFrame);
    }

    [Fact]
    public void FullItDropsTheOldestClearedItStartsAgain()
    {
        Profiler p = new Profiler();
        p.Arm();
        LiveProfileSource live = new LiveProfileSource(p);
        ProfileRecording recording = new ProfileRecording(4);
        recording.Begin(live);
        RunFrames(p, 10);
        recording.Pull(live, 0);
        Assert.Equal(4u, recording.FrameCount);
        Assert.Equal(6ul, recording.OldestFrame);
        Assert.Equal(9ul, recording.NewestFrame);
        for (ulong n = 6; n <= 9; n++)
        {
            Assert.NotNull(recording.Frame(n));
            Assert.Equal(n, recording.Frame(n)!.FrameNumber);
        }

        Assert.Null(recording.Frame(5));

        recording.Begin(live); // afresh: only what comes next
        Assert.False(recording.HasFrames);
        RunFrames(p, 2);
        recording.Pull(live, 0);
        Assert.Equal(10ul, recording.OldestFrame);
        Assert.Equal(11ul, recording.NewestFrame);
        Assert.NotNull(recording.Frame(10));
        Assert.Equal(10ul, recording.Frame(10)!.FrameNumber);
    }

    [Fact]
    public void SavesAsACaptureThatReadsBackFrameForFrame()
    {
        Profiler p = new Profiler();
        p.Arm();
        LiveProfileSource live = new LiveProfileSource(p);
        ProfileRecording recording = new ProfileRecording();
        recording.Begin(live);
        RunFrames(p, 5, 2);
        recording.Pull(live, 0);

        MemoryStream bytes = new MemoryStream();
        ProfileStreamWriter writer = new ProfileStreamWriter(bytes);
        StreamHeader header = new StreamHeader
        {
            TickFrequency = recording.TickFrequency,
            Application = "Editor",
        };

        Assert.True(writer.WriteHeader(header));
        for (ulong n = recording.OldestFrame; n <= recording.NewestFrame; n++)
        {
            Assert.True(writer.WriteFrame(recording, recording.Frame(n)!));
        }

        bytes.Seek(0, SeekOrigin.Begin);
        ProfileCapture capture = new ProfileCapture();
        Assert.True(capture.Read(bytes));
        Assert.Equal(5, capture.FrameCount);
        Assert.Equal(recording.OldestFrame, capture.OldestFrame);
        FrameRecord? frame = capture.Frame(2);
        Assert.NotNull(frame);
        Assert.Equal("Late", capture.NameOf(frame.Threads[0].Scopes[0].Name));
        Assert.Equal(recording.Frame(2)!.EndTick - recording.Frame(2)!.BeginTick,
            frame.EndTick - frame.BeginTick);
    }

    /// `count` frames, each an Update scope (a new name on the frame numbered `lateNameAt`).
    private static void RunFrames(Profiler p, uint count, ulong lateNameAt = ulong.MaxValue)
    {
        for (uint f = 0; f < count; f++)
        {
            p.BeginFrame();
            Assert.True(p.BeginScope((p.CurrentFrameNumber == lateNameAt) ? "Late" : "Update"));
            p.EndScope();
            p.EndFrame();
        }
    }
}
