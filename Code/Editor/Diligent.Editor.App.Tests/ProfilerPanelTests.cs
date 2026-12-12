using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Editor.Core;
using Diligent.GUI;
using Diligent.Profiling;
using Diligent.Profiling.Capture;
using Diligent.Profiling.GUI;
using Xunit;
using Panel = Diligent.GUI.Panel;
using Profiler = Diligent.Profiling.Profiler;

namespace Diligent.Editor.App.Tests;

/// The editor's Profiler page over its markup (Data/Editor/Profiler.xml), on a case's own store:
/// Record arms it and copies settled frames into the page's recording, following the newest until
/// a frame is chosen, Live following again; Stop lets the store go and keeps the frames; another
/// viewer's arm and the store's history are left alone; Stop on spike ends the recording at the
/// first frame over its time; a plot per counter; Longest and Median; Save writes a capture that
/// Open shows, and Live goes back; Clear drops the frames, a recording going on.
public class ProfilerPanelTests
{
    [Fact]
    public void ItsViewsOnOneFocusFromItsMarkup()
    {
        Bed bed = new Bed();
        FrameStrip? strip = bed.Find<FrameStrip>("profiler-strip");
        ProfileTimeline? timeline = bed.Find<ProfileTimeline>("profiler-timeline");
        ScopeTable? table = bed.Find<ScopeTable>("profiler-table");
        ScopeDetail? detail = bed.Find<ScopeDetail>("profiler-detail");
        Assert.NotNull(strip);
        Assert.NotNull(timeline);
        Assert.NotNull(table);
        Assert.NotNull(detail);
        Assert.Same(bed.Panel.Focus, strip.Focus);
        Assert.Same(bed.Panel.Focus, timeline.Focus);
        Assert.Same(bed.Panel.Focus, table.Focus);
        Assert.Same(bed.Panel.Focus, detail.Focus);
        Assert.Same(bed.Panel.Axis, strip.Axis);

        // The markup's 60 fps.
        Assert.True(System.Math.Abs(strip.BudgetMs - (1000.0f / 60.0f)) < 0.001f);
        bed.Panel.SetBudgetChoice(3);
        Assert.Equal(0.0f, strip.BudgetMs);

        // It says what it shows: the whole process.
        Assert.Contains("Play-in-editor", bed.Panel.StatusText,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RecordCopiesSettledFramesAndFollowsTheNewestStopKeepsThem()
    {
        Bed bed = new Bed();
        Assert.False(bed.Panel.IsRecording);
        Assert.False(bed.Store.Armed);

        // Another viewer (a PIE game's overlay) already watching.
        bed.Store.Arm();
        RunFrames(bed.Store, 3);
        bed.Panel.Start();
        Assert.True(bed.Panel.IsRecording);
        Assert.True(bed.Find<ToolButton>("profiler-record")!.Checked);

        // Frames 3..12.
        RunFrames(bed.Store, 10);
        bed.Panel.Update();
        Assert.Equal(3ul, bed.Panel.Recording.OldestFrame);
        Assert.Equal(12ul - ProfileRecording.SettleFrames, bed.Panel.Recording.NewestFrame);

        // Following: the newest settled frame is the one chosen, in every view.
        Assert.True(bed.Panel.IsFollowing);
        Assert.True(bed.Find<ToolButton>("profiler-live")!.Checked);
        Assert.Equal(bed.Panel.Recording.NewestFrame, bed.Panel.Focus.Frames.First);

        // Main, Editor.Frame.
        Assert.Equal(2, bed.Find<ScopeTable>("profiler-table")!.Rows.Count);
        Assert.Contains("Recording", bed.Panel.StatusText, StringComparison.OrdinalIgnoreCase);

        // A chosen frame stops the following; Live brings it back.
        bed.Panel.SetFollowing(false);
        bed.Panel.Focus.SetFrame(4);
        RunFrames(bed.Store, 3);
        bed.Panel.Update();
        Assert.Equal(4ul, bed.Panel.Focus.Frames.First);
        Assert.False(bed.Find<ToolButton>("profiler-live")!.Checked);
        bed.Panel.ShowLive();
        Assert.Equal(bed.Panel.Recording.NewestFrame, bed.Panel.Focus.Frames.First);

        bed.Panel.Stop();
        Assert.False(bed.Panel.IsRecording);
        Assert.False(bed.Find<ToolButton>("profiler-record")!.Checked);

        // The rest taken as they were.
        Assert.Equal(15ul, bed.Panel.Recording.NewestFrame);

        // The other viewer's arm is still held; the store's history untouched.
        Assert.True(bed.Store.Armed);
        bed.Store.Disarm();
        Assert.False(bed.Store.Armed);
        Assert.Equal(0ul, bed.Store.OldestKeptFrame);

        // Stopped: nothing more.
        RunFrames(bed.Store, 2);
        bed.Panel.Update();
        Assert.Equal(15ul, bed.Panel.Recording.NewestFrame);
    }

    [Fact]
    public void StopOnSpikeEndsTheRecordingAtTheFirstFrameOverItsTime()
    {
        Bed bed = new Bed();

        // 25 ms.
        bed.Panel.SetSpikeChoice(0);
        bed.Panel.SetStopOnSpike(true);
        Assert.True(bed.Find<ToolButton>("profiler-spike")!.Checked);
        bed.Panel.Start();
        RunFrames(bed.Store, 2);

        // Frame 2: the spike.
        RunFrames(bed.Store, 1, 40.0);
        RunFrames(bed.Store, 4);
        bed.Panel.Update();
        Assert.False(bed.Panel.IsRecording);
        Assert.False(bed.Panel.IsFollowing);
        Assert.Equal(2ul, bed.Panel.Focus.Frames.First);
        Assert.Contains("Stopped on frame 2", bed.Panel.StatusText,
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void APlotPerCounterLongestAndMedianChooseFrames()
    {
        Bed bed = new Bed();
        uint draws = bed.Store.RegisterCounter("Draw calls", CounterUnit.Count);
        bed.Panel.Start();
        for (uint f = 0; f < 6; f++)
        {
            bed.Store.SetCounter(draws, f);
            RunFrames(bed.Store, 1, (f == 3) ? 12.0 : 0.0);
        }

        bed.Panel.Stop();
        Assert.Equal(1, bed.Panel.CounterPlotCount);
        Assert.Equal(1, bed.Find<Panel>("profiler-counters")!.ChildCount);
        bed.Panel.ChooseLongest();
        Assert.Equal(3ul, bed.Panel.Focus.Frames.First);
        Assert.False(bed.Panel.IsFollowing);
        bed.Panel.ChooseMedian();
        Assert.NotEqual(3ul, bed.Panel.Focus.Frames.First);
    }

    [Fact]
    public void SaveWritesACaptureOpenShowsItLiveGoesBack()
    {
        Bed bed = new Bed();
        bed.Recorder.SetBuild("Linux64", "test-build");

        // Nothing recorded yet.
        Assert.Equal(string.Empty, bed.Panel.SaveRecording());
        Assert.Single(bed.Notices);
        Assert.Equal("Info|Nothing to save: record first|", bed.Notices[0]);

        bed.Panel.Start();
        RunFrames(bed.Store, 8);
        bed.Panel.Stop();

        string path = bed.Panel.SaveRecording();
        Assert.NotEqual(string.Empty, path);
        Assert.EndsWith(".aeprofile", path, StringComparison.Ordinal);
        Assert.Contains("scratch_profiler_panel/Editor-", path.Replace('\\', '/'),
            StringComparison.Ordinal);

        // Told once, with the folder to open; the bar's label still says what is shown.
        Assert.Equal(2, bed.Notices.Count);
        Assert.Equal("Success|Saved 8 frames|scratch_profiler_panel", bed.Notices[1]);
        Assert.Contains("The editor process: 8 frames", bed.Panel.StatusText,
            StringComparison.OrdinalIgnoreCase);

        Assert.True(bed.Panel.OpenCapture(path));
        Assert.True(bed.Panel.ViewingCapture);

        IProfileSource? shown = bed.Panel.Focus.Source;
        Assert.NotNull(shown);
        Assert.NotSame(bed.Panel.Recording, shown);
        Assert.Equal(bed.Panel.Recording.NewestFrame, shown.NewestFrame);

        // The newest frame shown.
        Assert.Equal(shown.NewestFrame, bed.Panel.Focus.Frames.First);
        Assert.Contains("test-build", bed.Panel.StatusText, StringComparison.OrdinalIgnoreCase);

        // A capture is already a file.
        Assert.Equal(string.Empty, bed.Panel.SaveRecording());

        bed.Panel.ShowLive();
        Assert.False(bed.Panel.ViewingCapture);
        Assert.Same(bed.Panel.Recording, bed.Panel.Focus.Source);

        Assert.False(bed.Panel.OpenCapture("scratch_profiler_panel/not-there.aeprofile"));
        Assert.StartsWith("Error|Could not read", bed.Notices[^1], StringComparison.Ordinal);
        Assert.False(bed.Panel.ViewingCapture);
    }

    [Fact]
    public void RecordingWhileClosingLetsTheStoreGo()
    {
        Profiler store = new Profiler();
        CaptureRecorder recorder = new CaptureRecorder();

        ProfilerPanel panel = new ProfilerPanel(new ProfilerPanelSeams
        {
            Store = store,
            Recorder = recorder,
            Folder = "scratch_profiler_panel",
        },
            LoadPage());

        panel.Start();
        Assert.True(store.Armed);

        // What the Beef's destructor did: the panel lets the store go when it is detached.
        panel.Detach();
        Assert.False(store.Armed);
    }

    [Fact]
    public void ClearDropsTheFramesRecordedARecordingGoesOnFromTheNext()
    {
        Bed bed = new Bed();
        bed.Panel.Start();
        RunFrames(bed.Store, 10);
        bed.Panel.Update();
        Assert.True(bed.Panel.Recording.HasFrames);
        Assert.True(bed.Find<ToolButton>("profiler-clear")!.HandleActivate());
        Assert.False(bed.Panel.Recording.HasFrames);
        Assert.True(bed.Panel.IsRecording);
        Assert.True(bed.Panel.Focus.Frames.Empty);

        RunFrames(bed.Store, 8);
        bed.Panel.Update();
        Assert.True(bed.Panel.Recording.HasFrames);

        // None it had: the next to settle on.
        Assert.Equal(6ul, bed.Panel.Recording.OldestFrame);
        Assert.True(bed.Panel.IsFollowing);

        bed.Panel.Stop();
        bed.Panel.Clear();
        Assert.False(bed.Panel.Recording.HasFrames);
        Assert.False(bed.Panel.IsRecording);
    }

    private static Node? LoadPage()
    {
        ProfilerViews.RegisterProfilerElements();
        return MarkupFixtures.LoadMarkup(ProfilerPanel.MarkupPath);
    }

    /// `count` frames of `ms` each (a busy wait, so a spike is a real one).
    private static void RunFrames(Profiler p, uint count, double ms = 0.0)
    {
        for (uint f = 0; f < count; f++)
        {
            p.BeginFrame();
            if (p.BeginScope("Editor.Frame"))
            {
                if (ms > 0.0)
                {
                    long until = ProfileClock.Now()
                        + (long)(ms / 1000.0 * ProfileClock.TicksPerSecond);
                    while (ProfileClock.Now() < until)
                    {
                    }
                }

                p.EndScope();
            }

            p.EndFrame();
        }
    }

    private sealed class Bed
    {
        internal Bed()
        {
            Panel = new ProfilerPanel(new ProfilerPanelSeams
            {
                Store = Store,
                Recorder = Recorder,
                Folder = "scratch_profiler_panel",
                Notify = (kind, message, folder) => Notices.Add(
                    string.Create(CultureInfo.InvariantCulture, $"{kind}|{message}|{folder}")),
            },
                LoadPage());

            Assert.NotNull(Panel.Content);
        }

        internal Profiler Store { get; } = new Profiler();

        internal CaptureRecorder Recorder { get; } = new CaptureRecorder();

        internal ProfilerPanel Panel { get; }

        /// What the panel told the user, in order: "kind|message|folder".
        internal List<string> Notices { get; } = [];

        internal T? Find<T>(string id)
            where T : Node => Panel.Content!.FindElement(id) as T;
    }
}
