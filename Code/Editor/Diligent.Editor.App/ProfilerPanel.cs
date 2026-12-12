using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Logging;
using Diligent.Editor.Core;
using Diligent.GUI;
using Diligent.Profiling;
using Diligent.Profiling.Capture;
using Diligent.Profiling.GUI;

using CorePath = Diligent.Core.IO.Path;

namespace Diligent.Editor.App;

// ProfilerPanel: the editor's Profiler, a tab in the page area that floats as any page does. It
// records the editor process, every page, viewport preview and Play-in-editor run in one frame, and
// says so: a game's own numbers come from its player (the overlay, or a capture from it opened
// here). Its frame is markup (Data/Editor/Profiler.xml); its views are Profiling.GUI's, all on one
// focus.
//
// Record starts copying the store's frames into the panel's own recording and Stop ends it, so
// stopping, the choices and a longer history than the store keeps never touch the store another
// viewer reads (a PIE game's overlay). While Live, the newest frame is chosen as it comes; a choice
// on the strip stops that, and Live brings it back (from a capture, the editor's own recording
// again). Stop on spike ends the recording at the first frame over its time, that frame chosen.
// Save writes the recording as a capture (.aeprofile and its Chrome trace JSON) to
// <user-data>/profiles; Open shows a capture from there, a player's from a Deck or a phone copied
// in.

/// What the panel records and where its captures go: the process's store and recorder (a test's
/// own), the folder (made when missing) and the picker it opens a capture through.
public sealed class ProfilerPanelSeams
{
    /// BORROWED.
    public Profiler? Store;

    /// The platform and build a saved capture names; null leaves them empty.
    public CaptureRecorder? Recorder;

    public string Folder = string.Empty;

    /// Opens a picker's request; null: Open does nothing.
    public System.Action<PickerRequest>? Pick;

    /// Tells the user how a save or an open went (the editor's toasts; `folder`, when not empty,
    /// the one a save went to, for the toast to open); null: nobody is told.
    public System.Action<NoticeKind, string, string>? Notify;
}

public sealed class ProfilerPanel : IProfileFocusClient
{
    /// Its frame, under the data root.
    public const string MarkupPath = "Editor/Profiler.xml";

    /// The budget's choices, the combo's order: 30, 60 and 120 fps, then none.
    public static readonly float[] Budgets =
        [1000.0f / 30.0f, 1000.0f / 60.0f, 1000.0f / 120.0f, 0.0f];

    /// Stop on spike's times, the combo's order.
    public static readonly float[] Spikes = [25.0f, 33.3f, 50.0f, 100.0f];

    private readonly Node? m_content;

    private readonly ProfilerPanelSeams m_seams;

    private readonly LiveProfileSource m_live;

    private readonly ProfileRecording m_recording = new ProfileRecording();

    private readonly ProfileFocus m_focus = new ProfileFocus();

    private readonly FrameAxis m_axis = new FrameAxis();

    /// A reference each, the counters' panel another.
    private readonly List<CounterPlot> m_counterPlots = [];

    // Borrowed from the content.
    private readonly FrameStrip? m_strip;

    private readonly ProfileTimeline? m_timeline;

    private readonly ScopeTable? m_table;

    private readonly ScopeDetail? m_detail;

    private readonly Panel? m_counters;

    private readonly ToolButton? m_record;

    private readonly ToolButton? m_liveButton;

    private readonly ToolButton? m_save;

    private readonly ToolButton? m_spike;

    /// Shown instead of the recording, when open.
    private ProfileCapture? m_capture;

    private string m_capturePath = string.Empty;

    private bool m_recordingNow;

    private bool m_following = true;

    private bool m_stopOnSpike;

    private float m_spikeMs = 50.0f;

    private string m_statusText = string.Empty;

    /// Over its frame `content` (the markup's: its parts by id); null shows nothing.
    public ProfilerPanel(ProfilerPanelSeams seams, Node? content)
    {
        ArgumentNullException.ThrowIfNull(seams);
        m_seams = seams;
        m_content = content;
        m_live = new LiveProfileSource(seams.Store!);
        m_focus.Join(this);
        if (m_content == null)
        {
            return;
        }

        m_strip = Find<FrameStrip>("profiler-strip");
        m_timeline = Find<ProfileTimeline>("profiler-timeline");
        m_table = Find<ScopeTable>("profiler-table");
        m_detail = Find<ScopeDetail>("profiler-detail");
        m_counters = Find<Panel>("profiler-counters");
        if (m_strip != null)
        {
            m_strip.Focus = m_focus;
            m_strip.Axis = m_axis;
            m_strip.SetOnFramesPicked(() => SetFollowing(false));
        }

        if (m_timeline != null)
        {
            m_timeline.Focus = m_focus;
        }

        if (m_table != null)
        {
            m_table.Focus = m_focus;
        }

        if (m_detail != null)
        {
            m_detail.Focus = m_focus;
        }

        m_record = Find<ToolButton>("profiler-record");
        m_record?.SetOnToggled(on =>
        {
            if (on)
            {
                Start();
            }
            else
            {
                Stop();
            }
        });
        m_liveButton = Find<ToolButton>("profiler-live");
        m_liveButton?.SetOnToggled(on =>
        {
            if (on)
            {
                ShowLive();
            }
            else
            {
                SetFollowing(false);
            }
        });
        Find<ToolButton>("profiler-open")?.SetOnClick(PickCapture);
        Find<ToolButton>("profiler-clear")?.SetOnClick(Clear);
        m_save = Find<ToolButton>("profiler-save");
        m_save?.SetOnClick(() => SaveRecording());
        ComboBox? budget = Find<ComboBox>("profiler-budget");
        if (budget != null)
        {
            budget.SetOnSelectionChanged(SetBudgetChoice);
            SetBudgetChoice(budget.SelectedIndex);
        }

        m_spike = Find<ToolButton>("profiler-spike");
        m_spike?.SetOnToggled(SetStopOnSpike);
        ComboBox? spike = Find<ComboBox>("profiler-spike-ms");
        if (spike != null)
        {
            spike.SetOnSelectionChanged(SetSpikeChoice);
            SetSpikeChoice(spike.SelectedIndex);
        }

        Find<Button>("profiler-longest")?.SetOnClick(ChooseLongest);
        Find<Button>("profiler-median")?.SetOnClick(ChooseMedian);
        Find<Button>("profiler-zoom-longest")?.SetOnClick(ZoomToLongest);
        Find<TextField>("profiler-filter")?.SetOnTextChanging(text =>
            m_table?.SetFilter(text));
        ShowLive();
    }

    /// Its frame.
    public Node? Content => m_content;

    public ProfileFocus Focus => m_focus;

    public FrameAxis Axis => m_axis;

    public bool IsRecording => m_recordingNow;

    public bool IsFollowing => m_following;

    public bool ViewingCapture => m_capture != null;

    public ProfileRecording Recording => m_recording;

    public string StatusText => m_statusText;

    public bool StopsOnSpike => m_stopOnSpike;

    /// The plots made for the source's counters (one each, in their order).
    public int CounterPlotCount => m_counterPlots.Count;

    /// Starts recording the editor process afresh (arming the store, counted).
    public void Start()
    {
        if (m_recordingNow)
        {
            return;
        }

        ShowLive();
        m_recording.Begin(m_live);
        m_seams.Store!.Arm();
        m_recordingNow = true;

        // Fitting again: it follows the recording from here.
        m_axis.Fit(0, 0);
        SyncToggles();
        Refresh();
    }

    /// Stops: the frames recorded stay to read and save; the store is let go.
    public void Stop()
    {
        if (!m_recordingNow)
        {
            return;
        }

        // The rest, as they are.
        m_recording.Pull(m_live, 0);
        m_seams.Store!.Disarm();
        m_recordingNow = false;
        SyncToggles();
        Refresh();
    }

    /// Drops the frames recorded; a recording goes on from the next frame (the old panel's Clear).
    /// The page shows the recording again, nothing chosen.
    public void Clear()
    {
        m_recording.Clear();
        if (m_capture != null)
        {
            m_capture = null;
            m_capturePath = string.Empty;
            SetSource(m_recording);
        }

        m_focus.SetFrames(new FrameRange());
        m_axis.Fit(0, 0);
        SetFollowing(m_recordingNow);
        Refresh();
    }

    /// Each frame: the store's newly settled frames taken while recording; Stop on spike stops at
    /// the first frame over its time.
    public void Update()
    {
        if (!m_recordingNow)
        {
            return;
        }

        uint before = m_recording.FrameCount;
        ulong newest = m_recording.NewestFrame;
        ulong next = m_recording.HasFrames ? (newest + 1) : 0;
        m_recording.Pull(m_live);
        if ((m_recording.FrameCount == before) && (m_recording.NewestFrame == newest))
        {
            return;
        }

        if (m_stopOnSpike && m_recording.HasFrames)
        {
            for (ulong n = System.Math.Max(next, m_recording.OldestFrame);
                n <= m_recording.NewestFrame; n++)
            {
                FrameRecord? frame = m_recording.Frame(n);
                if (frame == null)
                {
                    continue;
                }

                float ms = ProfileWindow.TicksToMs(frame.EndTick - frame.BeginTick,
                    m_recording.TickFrequency);
                if (ms <= m_spikeMs)
                {
                    continue;
                }

                Stop();
                SetFollowing(false);
                m_focus.SetFrame(n);
                SetStatus(string.Create(CultureInfo.InvariantCulture,
                    $"Stopped on frame {n}: {ms:F2} ms, over {m_spikeMs:F0} ms"));
                return;
            }
        }

        Refresh();
    }

    /// Writes the recording as a capture; the .aeprofile's path back (empty: nothing to save, or it
    /// could not be written, which the log says).
    public string SaveRecording()
    {
        if ((m_capture != null) || !m_recording.HasFrames)
        {
            Notify(NoticeKind.Info, "Nothing to save: record first");
            return string.Empty;
        }

        // Its parents too.
        _ = FileSystem.CreateDirectory(m_seams.Folder);
        string basePath = string.Create(CultureInfo.InvariantCulture,
            $"{m_seams.Folder}/Editor-{DateTime.Now.Ticks}");
        StreamHeader header = new StreamHeader
        {
            TickFrequency = m_recording.TickFrequency,
            Application = "Editor",
        };
        if (m_seams.Recorder != null)
        {
            header.Platform = m_seams.Recorder.Platform;
            header.Build = m_seams.Recorder.Build;
        }

        string path = CaptureRecorder.WriteCaptureFiles(m_recording, m_recording.OldestFrame,
            m_recording.NewestFrame, basePath, header);
        if (path.Length == 0)
        {
            Notify(NoticeKind.Error, string.Create(CultureInfo.InvariantCulture,
                $"Could not save the recording to {m_seams.Folder} (see the Console)"));
            return string.Empty;
        }

        Notify(NoticeKind.Success, string.Create(CultureInfo.InvariantCulture,
            $"Saved {m_recording.FrameCount} frames"), m_seams.Folder);
        GlobalLogger.Log(LogLevel.Information, $"Profiler: saved the editor's recording to {path}");
        return path;
    }

    /// Shows the capture file at `path` (recording stops), its newest frame chosen. False when it
    /// cannot be read.
    public bool OpenCapture(string path)
    {
        ProfileCapture capture = new ProfileCapture();
        using (FileStream file = new FileStream(path, FileMode.Read))
        {
            if (!file.IsValid || !capture.Read(file))
            {
                Notify(NoticeKind.Error, string.Create(CultureInfo.InvariantCulture,
                    $"Could not read {path}"));
                return false;
            }
        }

        Stop();
        m_capture = capture;
        m_capturePath = path;
        SetFollowing(false);
        SetSource(m_capture);
        if (m_capture.HasFrames)
        {
            m_focus.SetFrame(m_capture.NewestFrame);
        }

        return true;
    }

    /// The editor's own recording, following its newest frame.
    public void ShowLive()
    {
        if ((m_capture != null) || (m_focus.Source == null))
        {
            m_capture = null;
            m_capturePath = string.Empty;
            SetSource(m_recording);
        }

        SetFollowing(true);
        Refresh();
    }

    /// Follows the newest frame as it comes, or not (a choice on the strip stops it).
    public void SetFollowing(bool following)
    {
        m_following = following;
        SyncToggles();
        if (following)
        {
            Refresh();
        }
    }

    /// The budget in ms (0: none).
    public void SetBudgetChoice(int index)
    {
        int at = ((index >= 0) && (index < Budgets.Length)) ? index : 1;
        if (m_strip != null)
        {
            m_strip.BudgetMs = Budgets[at];
        }
    }

    /// Stop on spike's time.
    public void SetSpikeChoice(int index)
    {
        int at = ((index >= 0) && (index < Spikes.Length)) ? index : 2;
        m_spikeMs = Spikes[at];
    }

    public void SetStopOnSpike(bool on)
    {
        m_stopOnSpike = on;
        if ((m_spike != null) && (m_spike.Checked != on))
        {
            m_spike.Checked = on;
        }
    }

    /// The longest frame held, chosen.
    public void ChooseLongest()
    {
        if (m_focus.Source != null)
        {
            ChooseFrame(ProfileFrames.LongestFrame(m_focus.Source,
                ProfileFrames.AllFrames(m_focus.Source)));
        }
    }

    /// The median frame held, chosen.
    public void ChooseMedian()
    {
        if (m_focus.Source != null)
        {
            ChooseFrame(ProfileFrames.MedianFrame(m_focus.Source,
                ProfileFrames.AllFrames(m_focus.Source)));
        }
    }

    /// The chosen scope's longest call in the frames chosen, on the timeline.
    public void ZoomToLongest()
    {
        if ((m_detail != null) && (m_timeline != null)
            && m_detail.LongestCall(out long begin, out long end))
        {
            m_timeline.ZoomTo(begin, end);
        }
    }

    public void OnProfileSourceChanged()
    {
    }

    public void OnProfileFramesChanged() => UpdateFrameText();

    public void OnProfileChoiceChanged() => UpdateScopeNote();

    /// What the Beef's destructor did: the store let go while it is armed, and the focus left.
    public void Detach()
    {
        if (m_recordingNow)
        {
            m_seams.Store!.Disarm();
            m_recordingNow = false;
        }

        m_focus.Leave(this);
        m_focus.SetSource(null);
    }

    /// The frame's part with this id, as a T; null when it has none.
    private T? Find<T>(string id)
        where T : Node => m_content?.FindElement(id) as T;

    private void SetSource(IProfileSource source)
    {
        // Every frame of the new source, following it as it grows.
        m_axis.Fit(0, 0);
        m_focus.SetSource(source);
        SyncCounters();
        if (m_save != null)
        {
            m_save.Enabled = m_capture == null;
        }

        UpdateStatus();
    }

    // New frames: every view reads them again; while following, the newest is chosen.
    private void Refresh()
    {
        m_focus.SourceGrew();
        SyncCounters();
        IProfileSource? source = m_focus.Source;
        if (m_following && (source != null) && source.HasFrames)
        {
            m_focus.SetFrame(source.NewestFrame);
        }

        UpdateStatus();
        UpdateFrameText();
    }

    private void ChooseFrame(FrameRange frame)
    {
        if (frame.Empty)
        {
            return;
        }

        SetFollowing(false);
        m_focus.SetFrames(frame);
    }

    // A plot per counter the source has, under the strip.
    private void SyncCounters()
    {
        IProfileSource? source = m_focus.Source;
        int wanted = (source != null) ? source.Counters.Length : 0;
        if ((m_counters == null) || (wanted == m_counterPlots.Count))
        {
            return;
        }

        while (m_counterPlots.Count > wanted)
        {
            CounterPlot plot = m_counterPlots[^1];
            m_counterPlots.RemoveAt(m_counterPlots.Count - 1);
            plot.RemoveFromParent();
        }

        while (m_counterPlots.Count < wanted)
        {
            CounterPlot plot = new CounterPlot
            {
                Focus = m_focus,
                Axis = m_axis,
                Counter = (uint)m_counterPlots.Count,
            };
            plot.SetOnFramesPicked(() => SetFollowing(false));
            m_counters.AddChild(plot);
            m_counterPlots.Add(plot);
        }
    }

    private void SyncToggles()
    {
        if ((m_record != null) && (m_record.Checked != m_recordingNow))
        {
            // Fires Start or Stop, which return at once.
            m_record.Checked = m_recordingNow;
        }

        bool live = m_following && (m_capture == null);
        if ((m_liveButton != null) && (m_liveButton.Checked != live))
        {
            m_liveButton.Checked = live;
        }
    }

    private void UpdateStatus()
    {
        string text;
        if (m_capture != null)
        {
            StreamHeader header = m_capture.Header;
            text = string.Create(CultureInfo.InvariantCulture,
                $"{m_capturePath}: {m_capture.FrameCount} frames of {header.Application} ({header.Platform} {header.Build})");
        }
        else if (m_recordingNow)
        {
            text = string.Create(CultureInfo.InvariantCulture,
                $"Recording the editor process: {m_recording.FrameCount} frames");
        }
        else if (m_recording.HasFrames)
        {
            text = string.Create(CultureInfo.InvariantCulture,
                $"The editor process: {m_recording.FrameCount} frames");
        }
        else
        {
            text =
                "The editor process (every page, preview and Play-in-editor run): Record to start";
        }

        SetStatus(text);
    }

    // How a save or an open went, said once (a toast), not left in the bar: the bar's label says
    // what is shown, and stays short.
    private void Notify(NoticeKind kind, string message, string folder = "") =>
        m_seams.Notify?.Invoke(kind, message, folder);

    private void SetStatus(string text)
    {
        m_statusText = text;
        Label? label = Find<Label>("profiler-source");
        if (label != null)
        {
            label.Text = m_statusText;
        }
    }

    // The strip's bar: the frames chosen and their times.
    private void UpdateFrameText()
    {
        IProfileSource? source = m_focus.Source;
        FrameRange frames = m_focus.Frames;
        string frame = string.Empty;
        string times = string.Empty;
        if ((source != null) && !frames.Empty)
        {
            frame = (frames.First == frames.Last)
                ? string.Create(CultureInfo.InvariantCulture, $"Frame {frames.First}")
                : string.Create(CultureInfo.InvariantCulture,
                    $"Frames {frames.First} to {frames.Last}");
            List<FrameTime> collected = [];
            ProfileWindow.CollectFrameTimes(source, frames, collected);
            if (collected.Count == 1)
            {
                times = collected[0].HasGpu
                    ? string.Create(CultureInfo.InvariantCulture,
                        $"CPU {collected[0].CpuMs:F2} ms   GPU {collected[0].GpuMs:F2} ms")
                    : string.Create(CultureInfo.InvariantCulture,
                        $"CPU {collected[0].CpuMs:F2} ms");
            }
            else if (collected.Count > 0)
            {
                FrameWindowStats stats = ProfileWindow.StatsOf(
                    System.Runtime.InteropServices.CollectionsMarshal.AsSpan(collected));
                times = string.Create(CultureInfo.InvariantCulture,
                    $"CPU mean {stats.Cpu.Mean:F2}   median {stats.Cpu.Median:F2}   max {stats.Cpu.Max:F2} ms");
            }
        }

        Label? frameLabel = Find<Label>("profiler-frame");
        if (frameLabel != null)
        {
            frameLabel.Text = frame;
        }

        Label? timesLabel = Find<Label>("profiler-frame-times");
        if (timesLabel != null)
        {
            timesLabel.Text = times;
        }

        UpdateScopeNote();
    }

    // The table's bar: what it covers.
    private void UpdateScopeNote()
    {
        Label? note = Find<Label>("profiler-scope-note");
        if (note == null)
        {
            return;
        }

        IProfileSource? source = m_focus.Source;
        FrameRange frames = m_focus.Frames;
        StringBuilder text = new StringBuilder();
        if ((source != null) && !frames.Empty)
        {
            _ = (frames.First == frames.Last)
                ? text.Append(CultureInfo.InvariantCulture, $"Frame {frames.First}")
                : text.Append(CultureInfo.InvariantCulture,
                    $"Frames {frames.First} to {frames.Last}");
            MarkedSpan span = m_focus.Span;
            if (span.Any)
            {
                _ = text.Append(CultureInfo.InvariantCulture,
                    $", a span of {ProfileWindow.TicksToMs(span.EndTick - span.BeginTick, source.TickFrequency):F2} ms");
            }
        }

        note.Text = text.ToString();
    }

    private void PickCapture()
    {
        if (m_seams.Pick == null)
        {
            return;
        }

        _ = FileSystem.CreateDirectory(m_seams.Folder);
        PickerRequest request = PathPicker.Request(m_seams.Folder, [".aeprofile"]);
        string folder = m_seams.Folder;
        request.OnPicked = picked => OpenCapture(CorePath.Join(folder, picked));
        m_seams.Pick(request);
    }
}
