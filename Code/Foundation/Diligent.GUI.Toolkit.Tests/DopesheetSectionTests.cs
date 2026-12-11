using System;
using System.Collections.Generic;
using Diligent.Core;
using Xunit;
using static Diligent.GUI.ToolkitTests.ToolkitFixtures;

namespace Diligent.GUI.ToolkitTests;

/// Channels "Actor.walk" (keys at 0.4 and 1.2) and "Actor.clips" (sections 0.2 for 0.6, "wave", and
/// 1.0 for 0.4, "bow"); rows Actor, walk, clips.
public sealed class StagedSections : ITimelineSource
{
    private readonly List<TimelineSection> m_before = [];
    private readonly List<ITimelineSourceClient> m_clients = [];

    public StagedSections()
    {
        Walk.Add(0.4f);
        Walk.Add(1.2f);
        Clips.Add(new TimelineSection(0.2f, 0.6f, "wave"));
        Clips.Add(new TimelineSection(1.0f, 0.4f, "bow"));
    }

    public List<float> Walk { get; } = [];

    public List<TimelineSection> Clips { get; } = [];

    public int Commits { get; set; }

    public int Cancels { get; set; }

    public int ChannelCount => 2;

    public string GetChannelPath(int channel) =>
        (channel == 0) ? "Actor.walk" : "Actor.clips";

    public void GetKeyTimes(int channel, List<float> outTimes)
    {
        ArgumentNullException.ThrowIfNull(outTimes);

        outTimes.Clear();
        if (channel == 0)
        {
            outTimes.AddRange(Walk);
        }
        else
        {
            // A source may list times for a section channel too (its sections' starts): the
            // dopesheet draws its bars, never keys.
            foreach (TimelineSection section in Clips)
            {
                outTimes.Add(section.Start);
            }
        }
    }

    public void BeginKeysMove()
    {
    }

    public void PreviewKeysMove(ReadOnlySpan<TimelineKeyRef> keys, float delta,
        List<TimelineKeyRef> moved) =>
        moved.Clear();

    public void CommitKeysMove()
    {
    }

    public void CancelKeysMove()
    {
    }

    public bool DeleteKeys(ReadOnlySpan<TimelineKeyRef> keys) => false;

    public bool InsertKey(int channel, float time, out TimelineKeyRef made)
    {
        made = default;
        return false;
    }

    public bool IsSectionChannel(int channel) => channel == 1;

    public void GetSections(int channel, List<TimelineSection> outSections)
    {
        ArgumentNullException.ThrowIfNull(outSections);

        outSections.Clear();
        if (channel != 1)
        {
            return;
        }

        foreach (TimelineSection section in Clips)
        {
            outSections.Add(
                new TimelineSection(section.Start, section.Length, section.Label));
        }
    }

    public void BeginSectionEdit() => Copy(Clips, m_before);

    public void PreviewSectionEdit(TimelineSectionRef section, float start, float length)
    {
        Copy(m_before, Clips);
        Clips[section.Index].Start = start;
        Clips[section.Index].Length = length;
        Notify();
    }

    public void CommitSectionEdit() => Commits++;

    public void CancelSectionEdit()
    {
        Copy(m_before, Clips);
        Cancels++;
        Notify();
    }

    public bool DeleteSection(TimelineSectionRef section)
    {
        Clips.RemoveAt(section.Index);
        Notify();
        return true;
    }

    public bool InsertSection(int channel, float time, out TimelineSectionRef made)
    {
        Clips.Add(new TimelineSection(time, 0.25f, "new"));
        made = new TimelineSectionRef(channel, Clips.Count - 1);
        Notify();
        return true;
    }

    public void AddTimelineClient(ITimelineSourceClient client) => m_clients.Add(client);

    public void RemoveTimelineClient(ITimelineSourceClient client) =>
        _ = m_clients.Remove(client);

    private static void Copy(List<TimelineSection> from, List<TimelineSection> to)
    {
        to.Clear();
        foreach (TimelineSection section in from)
        {
            to.Add(new TimelineSection(section.Start, section.Length, section.Label));
        }
    }

    private void Notify()
    {
        foreach (ITimelineSourceClient client in m_clients)
        {
            client.OnTimelineChanged();
        }
    }
}

/// A 660 by 200 dopesheet, names 160 wide, over 0 to 2 s at 250 px a second (time t on row r at
/// (160 + 250 t, 10 + 20 r)), showing the staged sections.
public sealed class SectionBed
{
    public SectionBed()
    {
        Root = NewRoot(700.0f, 300.0f);
        Root.EditLayoutStyle(s => s.AlignItems = Align.Start);
        Sheet.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(660.0f);
            s.Height = LayoutLength.Px(200.0f);
        });

        Root.AddChild(Sheet);
        Axis.Duration = 2.0f;
        Axis.PixelsPerSecond = 250.0f;
        Sheet.TimeAxis = Axis;
        Sheet.Source = Source;
        Root.UpdateLayout();
    }

    public SceneRoot Root { get; }

    public TimeAxis Axis { get; } = new TimeAxis();

    public Dopesheet Sheet { get; } = new Dopesheet();

    public StagedSections Source { get; } = new StagedSections();

    public EventDispatcher D => Root.EventDispatcher!;

    public static Float2 At(int row, float t) =>
        new Float2(160.0f + (250.0f * t), 10.0f + (20.0f * row));

    public void Click(Float2 at)
    {
        _ = D.InjectMouseMove(at);
        _ = D.InjectMouseDown(at, MouseButton.Left);
        _ = D.InjectMouseUp(at, MouseButton.Left);
    }

    public void Drag(Float2 from, Float2 to)
    {
        _ = D.InjectMouseMove(from);
        _ = D.InjectMouseDown(from, MouseButton.Left);
        _ = D.InjectMouseMove(new Float2((from.X + to.X) * 0.5f, from.Y));
        _ = D.InjectMouseMove(to);
        _ = D.InjectMouseUp(to, MouseButton.Left);
    }
}

/// The dopesheet's section rows: a channel that holds sections shows them as bars on its row,
/// beside rows of keys under the same parent. A click selects a bar (and lets go of the keys), a
/// drag on its body moves it and a drag on an end trims it, on frames and in the clip, previewed
/// through the source and committed once; Escape gives it up, Delete removes it.
public class DopesheetSectionTests
{
    [Fact]
    public void ASectionChannelIsARowOfBarsBesideRowsOfKeysAParentSummarizesKeysOnly()
    {
        SectionBed bed = new SectionBed();
        List<DopesheetRow> rows = bed.Sheet.Rows;
        Assert.Equal(3, rows.Count);
        Assert.Equal("clips", rows[2].Name);
        List<float> times = [];
        List<List<TimelineKeyRef>> keys = [];

        // Actor: the walk's keys, not the clips' starts.
        bed.Sheet.GetRowKeys(0, times, keys);
        Assert.Equal(2, times.Count);
        bed.Sheet.GetRowKeys(2, times, keys);
        Assert.Empty(times);
        Rect bar = bed.Sheet.SectionBar(
            2, bed.Source.Clips[0].Start, bed.Source.Clips[0].Length);
        Assert.True(IsNear(bar.X, SectionBed.At(2, 0.2f).X));

        // 0.6 s.
        Assert.True(IsNear(bar.Width, 150.0f));
    }

    [Fact]
    public void AClickSelectsABarAndLetsGoOfKeysABodyDragMovesItOnFramesInTheClip()
    {
        SectionBed bed = new SectionBed();
        TimelineKeyRef[] walkKey = [new TimelineKeyRef(0, 0)];
        bed.Sheet.SetSelection(walkKey);

        // The wave's middle.
        bed.Click(SectionBed.At(2, 0.5f));
        Assert.True(bed.Sheet.HasSelectedSection);
        Assert.Equal(0, bed.Sheet.SelectedSection.Index);
        Assert.Empty(bed.Sheet.Selection);
        Assert.Equal(0, bed.Source.Commits);

        bed.Axis.FrameRate = 10.0f;
        bed.Drag(SectionBed.At(2, 0.5f), SectionBed.At(2, 0.83f));
        Assert.Equal(1, bed.Source.Commits);
        Assert.True(
            IsNear(bed.Source.Clips[0].Start, 0.5f), "0.2 + 0.33 on a frame");
        Assert.True(
            IsNear(bed.Source.Clips[0].Length, 0.6f), "a move keeps its length");

        // Far right: it stops at the end.
        bed.Drag(
            SectionBed.At(2, 0.8f),
            new Float2(690.0f, SectionBed.At(2, 0.0f).Y));
        Assert.True(
            IsNear(bed.Source.Clips[0].Start + bed.Source.Clips[0].Length, 2.0f));
    }

    [Fact]
    public void ADragOnAnEndTrimsItTheOtherEndStayingEscapeCancelsDeleteRemoves()
    {
        SectionBed bed = new SectionBed();
        bed.Axis.FrameRate = 10.0f;
        Float2 startEdge = SectionBed.At(2, 0.2f);

        // The wave's start.
        bed.Drag(
            new Float2(startEdge.X + 1.0f, startEdge.Y), SectionBed.At(2, 0.4f));
        Assert.True(IsNear(bed.Source.Clips[0].Start, 0.4f));
        Assert.True(
            IsNear(bed.Source.Clips[0].Length, 0.4f), "its end stays at 0.8");
        Float2 endEdge = SectionBed.At(2, 0.8f);

        // Its end.
        bed.Drag(new Float2(endEdge.X - 1.0f, endEdge.Y), SectionBed.At(2, 0.9f));
        Assert.True(IsNear(bed.Source.Clips[0].Start, 0.4f));
        Assert.True(IsNear(bed.Source.Clips[0].Length, 0.5f));
        Assert.Equal(2, bed.Source.Commits);

        _ = bed.D.InjectMouseMove(SectionBed.At(2, 1.2f));

        // The bow.
        _ = bed.D.InjectMouseDown(SectionBed.At(2, 1.2f), MouseButton.Left);
        _ = bed.D.InjectMouseMove(SectionBed.At(2, 1.5f));
        Assert.True(IsNear(bed.Source.Clips[1].Start, 1.3f), "previewed");
        _ = bed.D.InjectKeyDown((uint)KeyCode.Escape);
        Assert.True(IsNear(bed.Source.Clips[1].Start, 1.0f));
        Assert.Equal(1, bed.Source.Cancels);
        _ = bed.D.InjectMouseUp(SectionBed.At(2, 1.5f), MouseButton.Left);
        Assert.Equal(2, bed.Source.Commits);

        Assert.True(bed.Sheet.HasSelectedSection);
        _ = bed.D.InjectKeyDown((uint)KeyCode.Delete);
        Assert.Single(bed.Source.Clips);
        Assert.Equal("wave", bed.Source.Clips[0].Label);
        Assert.False(bed.Sheet.HasSelectedSection);
    }

    [Fact]
    public void ADoubleClickOnASectionRowsEmptySpaceAddsOneThereChosen()
    {
        SectionBed bed = new SectionBed();
        bed.Axis.FrameRate = 10.0f;
        bed.Click(SectionBed.At(2, 1.63f));
        bed.Click(SectionBed.At(2, 1.63f));
        Assert.Equal(3, bed.Source.Clips.Count);
        Assert.True(IsNear(bed.Source.Clips[2].Start, 1.6f), "on a frame");
        Assert.True(bed.Sheet.HasSelectedSection);
        Assert.Equal(2, bed.Sheet.SelectedSection.Index);
    }

    private static bool IsNear(float a, float b) => System.Math.Abs(a - b) < 1e-3f;
}
