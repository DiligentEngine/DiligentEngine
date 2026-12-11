using System.Collections.Generic;
using Diligent.Core;
using Xunit;
using static Diligent.GUI.ToolkitTests.ToolkitFixtures;

namespace Diligent.GUI.ToolkitTests;

/// Counts what an axis tells it.
public sealed class CountingAxisClient : ITimeAxisClient
{
    public int Changes { get; set; }

    public void OnTimeAxisChanged() => Changes++;
}

/// Markers in memory: a move's changes counted, a cancel putting the marker back.
public sealed class MemoryMarkers : ITimeMarkerSource
{
    public List<TimeMarker> Markers { get; } = [];

    public float Before { get; set; }

    public int Commits { get; set; }

    public int Cancels { get; set; }

    public int Moving { get; set; }

    public override int MarkerCount => Markers.Count;

    public void Add(float time, string label) =>
        Markers.Add(new TimeMarker
        {
            Time = time,
            Label = label,
        });

    public override void GetMarker(int marker, TimeMarker outMarker)
    {
        outMarker.Time = Markers[marker].Time;
        outMarker.Label = Markers[marker].Label;
    }

    public override void BeginMarkerMove(int marker)
    {
        Moving = marker;
        Before = Markers[marker].Time;
    }

    public override void PreviewMarkerMove(int marker, float time) =>
        Markers[marker].Time = time;

    public override void CommitMarkerMove() => Commits++;

    public override void CancelMarkerMove()
    {
        Markers[Moving].Time = Before;
        Cancels++;
    }

    public void Changed() => NotifyTimeMarkersChanged();
}

/// A ruler 500 across in a root 600 by 100, on an axis of its own.
public sealed class RulerBed
{
    public RulerBed()
    {
        Root = NewRoot(600.0f, 100.0f);
        Root.EditLayoutStyle(s => s.AlignItems = Align.Start);
        Ruler.EditLayoutStyle(s => s.Width = LayoutLength.Px(500.0f));
        Root.AddChild(Ruler);
        Ruler.TimeAxis = Axis;
        Root.UpdateLayout();
    }

    public SceneRoot Root { get; }

    public TimeAxis Axis { get; } = new TimeAxis();

    public TimeRuler Ruler { get; } = new TimeRuler();

    public EventDispatcher D => Root.EventDispatcher!;
}

/// One time axis: the scale, the scroll, a frame rate and the playhead held once and told to every
/// view on it; the ruler's ticks at a step whose labels never collide, in seconds or frames; a drag
/// on it scrubbing, the wheel zooming about the pointer and a middle drag panning; a marker
/// source's markers chosen, moved and named on it.
public class TimeAxisTests
{
    [Fact]
    public void OffsetsFollowTheScaleAndTheScrollAndAZoomKeepsTheTimeUnderThePointer()
    {
        TimeAxis axis = new TimeAxis
        {
            Duration = 20.0f,
            PixelsPerSecond = 50.0f,
            Scroll = 2.0f,
        };

        CheckNear(axis.TimeToOffset(4.0f), 100.0f);
        CheckNear(axis.OffsetToTime(100.0f), 4.0f);

        axis.ZoomAbout(4.0f, 2.0f);
        CheckNear(axis.PixelsPerSecond, 100.0f);
        CheckNear(axis.TimeToOffset(4.0f), 100.0f);

        axis.Frame(5.0f, 10.0f, 250.0f);
        CheckNear(axis.Scroll, 5.0f);
        CheckNear(axis.TimeToOffset(10.0f), 250.0f);
    }

    [Fact]
    public void TheScrollAndThePlayheadStayInTheClipAFrameRateSnaps()
    {
        TimeAxis axis = new TimeAxis
        {
            Duration = 4.0f,
            Scroll = -1.0f,
        };

        Assert.Equal(0.0f, axis.Scroll);
        axis.Scroll = 9.0f;
        Assert.Equal(4.0f, axis.Scroll);
        axis.Playhead = 7.0f;
        Assert.Equal(4.0f, axis.Playhead);
        axis.Duration = 2.0f;
        Assert.Equal(2.0f, axis.Scroll);
        Assert.Equal(2.0f, axis.Playhead);

        Assert.Equal(0.37f, axis.Snap(0.37f));
        axis.FrameRate = 10.0f;
        CheckNear(axis.Snap(0.37f), 0.4f);
    }

    [Fact]
    public void EveryViewOnItIsToldOfAChangeAndOneThatLeavesIsNot()
    {
        TimeAxis axis = new TimeAxis();
        CountingAxisClient a = new CountingAxisClient();
        CountingAxisClient b = new CountingAxisClient();
        axis.Join(a);
        axis.Join(b);
        axis.PixelsPerSecond = 80.0f;
        axis.Playhead = 1.0f;
        Assert.Equal(2, a.Changes);
        Assert.Equal(2, b.Changes);
        axis.Leave(a);
        axis.Scroll = 1.0f;
        Assert.Equal(2, a.Changes);
        Assert.Equal(3, b.Changes);

        // No change, no word.
        axis.Scroll = 1.0f;
        Assert.Equal(3, b.Changes);

        float played = -1.0f;
        axis.SetOnPlayheadChanged(t => played = t);
        axis.Playhead = 2.5f;
        CheckNear(played, 2.5f);
        axis.SetOnPlayheadChanged(null);
        axis.Leave(b);
    }

    [Fact]
    public void TheTickStepIsOneTwoOrFiveTimesAPowerOfTenOfSecondsOrOfFrames()
    {
        TimeAxis axis = new TimeAxis
        {
            PixelsPerSecond = 100.0f,
        };

        // 0.6 s at least.
        CheckNear(axis.TickStep(60.0f), 1.0f);
        CheckNear(axis.TickStep(100.0f), 1.0f);
        CheckNear(axis.TickStep(150.0f), 2.0f);
        axis.PixelsPerSecond = 1000.0f;
        CheckNear(axis.TickStep(60.0f), 0.1f);
        CheckNear(axis.TickStep(150.0f), 0.2f);
        CheckNear(axis.TickStep(300.0f), 0.5f);
        Assert.Equal("0.3", axis.FormatTime(0.3f, 0.1f));
        Assert.Equal("4", axis.FormatTime(4.0f, 2.0f));

        // Frames: never less than one, and labels are frame numbers.
        axis.FrameRate = 30.0f;

        // 1.8 frames at least.
        CheckNear(axis.TickStep(60.0f) * 30.0f, 2.0f);

        // Clamped, but a frame is still the least.
        axis.PixelsPerSecond = 100000.0f;
        CheckNear(axis.TickStep(1.0f) * 30.0f, 1.0f);
        Assert.Equal("15", axis.FormatTime(0.5f, 1.0f / 30.0f));
    }

    [Fact]
    public void ItsLabelledTicksAreAtLeastTheSpacingApartAndCoverWhatItShows()
    {
        RulerBed bed = new RulerBed();
        bed.Axis.Duration = 100.0f;
        bed.Axis.PixelsPerSecond = 100.0f;
        List<TimeTick> ticks = [];
        bed.Ruler.GetTicks(ticks);
        Assert.NotEmpty(ticks);
        Assert.Equal(0.0f, ticks[0].Time);
        Assert.True(ticks[0].Major);
        Assert.Equal("0", ticks[0].Label);
        float lastMajor = -1000.0f;
        int majors = 0;
        foreach (TimeTick tick in ticks)
        {
            Assert.True(tick.Offset <= (500.0f + 0.01f));
            if (!tick.Major)
            {
                continue;
            }

            Assert.True((tick.Offset - lastMajor) >= (TimeRuler.MinLabelSpacing - 0.01f));
            lastMajor = tick.Offset;
            majors++;
        }

        // 0 to 5 at 100 px a second over 500 px.
        Assert.Equal(6, majors);

        // Fifths of a second between them.
        Assert.Equal(26, ticks.Count);

        // Scrolled to 2.5 s, the first tick is the first minor one in view.
        bed.Axis.Scroll = 2.5f;
        bed.Ruler.GetTicks(ticks);
        CheckNear(ticks[0].Time, 2.6f);
        CheckNear(ticks[0].Offset, 10.0f);
    }

    [Fact]
    public void ADragScrubsThePlayheadOnFramesWithAFrameRate()
    {
        RulerBed bed = new RulerBed();
        bed.Axis.Duration = 4.0f;
        bed.Axis.PixelsPerSecond = 100.0f;
        bed.Axis.FrameRate = 10.0f;
        _ = bed.D.InjectMouseMove(new Float2(123.0f, 10.0f));
        _ = bed.D.InjectMouseDown(new Float2(123.0f, 10.0f), MouseButton.Left);
        CheckNear(bed.Axis.Playhead, 1.2f);
        _ = bed.D.InjectMouseMove(new Float2(257.0f, 10.0f));
        CheckNear(bed.Axis.Playhead, 2.6f);

        // Past its end: held, kept in the clip.
        _ = bed.D.InjectMouseMove(new Float2(580.0f, 40.0f));
        CheckNear(bed.Axis.Playhead, 4.0f);
        _ = bed.D.InjectMouseUp(new Float2(580.0f, 40.0f), MouseButton.Left);
        _ = bed.D.InjectMouseMove(new Float2(50.0f, 10.0f));
        CheckNear(bed.Axis.Playhead, 4.0f);
    }

    [Fact]
    public void TheWheelZoomsAboutThePointerAndAMiddleDragPans()
    {
        RulerBed bed = new RulerBed();
        bed.Axis.Duration = 60.0f;
        bed.Axis.PixelsPerSecond = 100.0f;
        bed.Axis.Scroll = 1.0f;

        // 3 s.
        float under = bed.Axis.OffsetToTime(200.0f);
        _ = bed.D.InjectMouseMove(new Float2(200.0f, 10.0f));
        _ = bed.D.InjectMouseWheel(
            new Float2(200.0f, 10.0f), new Float2(0.0f, 1.0f));
        CheckNear(bed.Axis.PixelsPerSecond, 120.0f);
        CheckNear(bed.Axis.OffsetToTime(200.0f), under);
        _ = bed.D.InjectMouseWheel(
            new Float2(200.0f, 10.0f), new Float2(0.0f, -1.0f));
        CheckNear(bed.Axis.PixelsPerSecond, 100.0f);

        _ = bed.D.InjectMouseDown(new Float2(200.0f, 10.0f), MouseButton.Middle);
        _ = bed.D.InjectMouseMove(new Float2(100.0f, 10.0f));
        CheckNear(bed.Axis.Scroll, 2.0f);
        _ = bed.D.InjectMouseUp(new Float2(100.0f, 10.0f), MouseButton.Middle);

        // Panning is not scrubbing.
        Assert.Equal(0.0f, bed.Axis.Playhead);
    }

    [Fact]
    public void ARulerThatGoesLeavesItsAxis()
    {
        TimeAxis axis = new TimeAxis();
        TimeRuler ruler = new TimeRuler
        {
            TimeAxis = axis,
        };

        Assert.Equal(1, axis.ClientCount);
        TimeAxis other = new TimeAxis();
        ruler.TimeAxis = other;
        Assert.Equal(0, axis.ClientCount);
        ruler.TimeAxis = axis;
        Assert.Equal(1, axis.ClientCount);

        // The Beef's ruler left its axis in its destructor; nothing is destroyed here, so a view
        // that is done with an axis says so.
        ruler.TimeAxis = null;
        Assert.Equal(0, axis.ClientCount);

        // Nothing left to tell.
        axis.Scroll = 1.0f;
    }

    [Fact]
    public void AClickChoosesAMarkerADragMovesItAsOneChangeEscapeGivesTheMoveUp()
    {
        RulerBed bed = new RulerBed();
        bed.Axis.Duration = 4.0f;
        bed.Axis.PixelsPerSecond = 100.0f;
        bed.Axis.FrameRate = 10.0f;
        MemoryMarkers markers = new MemoryMarkers();
        markers.Add(1.0f, "Footstep");
        markers.Add(3.0f, "Land");
        bed.Ruler.MarkerSource = markers;
        int told = -2;
        bed.Ruler.SetOnMarkerChosen(marker => told = marker);

        // Pressed near it: chosen, the playhead left where it was.
        _ = bed.D.InjectMouseMove(new Float2(303.0f, 10.0f));

        // In frames, as the ruler labels.
        Assert.Equal("Land at 30", bed.Ruler.TooltipText);
        _ = bed.D.InjectMouseDown(new Float2(303.0f, 10.0f), MouseButton.Left);
        Assert.Equal(1, bed.Ruler.ChosenMarker);
        Assert.Equal(1, told);
        _ = bed.D.InjectMouseUp(new Float2(303.0f, 10.0f), MouseButton.Left);
        Assert.Equal(0.0f, bed.Axis.Playhead);
        Assert.Equal(0, markers.Commits);

        // Dragged: on frames, one change.
        _ = bed.D.InjectMouseDown(new Float2(100.0f, 10.0f), MouseButton.Left);
        Assert.Equal(0, bed.Ruler.ChosenMarker);
        _ = bed.D.InjectMouseMove(new Float2(152.0f, 10.0f));
        CheckNear(markers.Markers[0].Time, 1.5f);
        _ = bed.D.InjectMouseMove(new Float2(177.0f, 10.0f));
        CheckNear(markers.Markers[0].Time, 1.8f);
        _ = bed.D.InjectMouseUp(new Float2(177.0f, 10.0f), MouseButton.Left);
        Assert.Equal(1, markers.Commits);
        Assert.Equal(0.0f, bed.Axis.Playhead);

        // Escape: back where it was, nothing committed.
        _ = bed.D.InjectMouseDown(new Float2(180.0f, 10.0f), MouseButton.Left);
        _ = bed.D.InjectMouseMove(new Float2(260.0f, 10.0f));
        CheckNear(markers.Markers[0].Time, 2.6f);
        _ = bed.D.InjectKeyDown((uint)KeyCode.Escape);
        CheckNear(markers.Markers[0].Time, 1.8f);
        Assert.Equal(1, markers.Cancels);
        _ = bed.D.InjectMouseUp(new Float2(260.0f, 10.0f), MouseButton.Left);
        Assert.Equal(1, markers.Commits);

        // Away from every marker, a press scrubs as before.
        _ = bed.D.InjectMouseDown(new Float2(50.0f, 10.0f), MouseButton.Left);
        CheckNear(bed.Axis.Playhead, 0.5f);
        _ = bed.D.InjectMouseUp(new Float2(50.0f, 10.0f), MouseButton.Left);
        Assert.Equal(0, bed.Ruler.ChosenMarker);

        // The chosen marker gone: none chosen, told.
        markers.Markers.Clear();
        markers.Changed();
        Assert.Equal(-1, bed.Ruler.ChosenMarker);
        Assert.Equal(-1, told);
        bed.Ruler.MarkerSource = null;
    }

    // Further cases: a value to the decimals of its step, rounded half away from zero (a step of
    // 0.25 is one decimal: its tenfold, 2.5, ends the count).
    [Fact]
    public void AValueIsFormattedToTheDecimalsOfItsStep()
    {
        Assert.Equal("1.3", Toolkit.FormatStepped(1.25f, 0.25f));
        Assert.Equal("8", Toolkit.FormatStepped(7.6f, 5.0f));
        Assert.Equal("-0.5", Toolkit.FormatStepped(-0.54f, 0.1f));
    }
}
