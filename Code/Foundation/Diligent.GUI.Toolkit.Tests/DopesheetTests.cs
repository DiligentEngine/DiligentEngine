using System;
using System.Collections.Generic;
using System.Globalization;
using Diligent.Core;
using Xunit;
using static Diligent.GUI.ToolkitTests.ToolkitFixtures;

namespace Diligent.GUI.ToolkitTests;

/// A 660 by 200 dopesheet, names 160 wide, over 0 to 2 s at 250 px a second: time t on row r at
/// (160 + 250 t, 10 + 20 r). Its rows: Lamp, color, r, g, intensity, Camera, fov.
public sealed class SheetBed
{
    public SheetBed()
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
        CurveKey[] r = [CurveBed.Key(0.2f, 1.0f), CurveBed.Key(1.0f, 0.0f)];
        Add("Lamp.color.r", r);
        CurveKey[] g = [CurveBed.Key(0.2f, 0.5f), CurveBed.Key(1.4f, 0.5f)];
        Add("Lamp.color.g", g);
        CurveKey[] intensity = [CurveBed.Key(0.6f, 3.0f)];
        Add("Lamp.intensity", intensity);
        CurveKey[] fov = [CurveBed.Key(1.0f, 60.0f)];
        Add("Camera.fov", fov);
        Sheet.Source = Clip;
        Clip.SetOnCommit(Kept.Keep);
        Root.UpdateLayout();
    }

    public SceneRoot Root { get; }

    public TimeAxis Axis { get; } = new TimeAxis();

    public Dopesheet Sheet { get; } = new Dopesheet();

    public CurveSet Clip { get; } = new CurveSet();

    public KeptCurveChanges Kept { get; } = new KeptCurveChanges();

    public List<CurveChange> Commits => Kept.Changes;

    public EventDispatcher D => Root.EventDispatcher!;

    public static Float2 At(int row, float t) =>
        new Float2(160.0f + (250.0f * t), 10.0f + (20.0f * row));

    public static Float2 Shifted(Float2 at, float dx, float dy) =>
        new Float2(at.X + dx, at.Y + dy);

    public void Add(string path, ReadOnlySpan<CurveKey> keys) =>
        _ = Clip.AddCurve(new CurveInfo(path), keys);

    public void Press(Float2 at, uint modifiers = 0)
    {
        _ = D.InjectMouseMove(at, modifiers);
        _ = D.InjectMouseDown(at, MouseButton.Left, modifiers);
    }

    public void Click(Float2 at, uint modifiers = 0)
    {
        Press(at, modifiers);
        _ = D.InjectMouseUp(at, MouseButton.Left, modifiers);
    }

    public void Drag(Float2 from, Float2 to, uint modifiers = 0)
    {
        Press(from, modifiers);
        _ = D.InjectMouseMove(
            new Float2((from.X + to.X) * 0.5f, (from.Y + to.Y) * 0.5f), modifiers);
        _ = D.InjectMouseMove(to, modifiers);
        _ = D.InjectMouseUp(to, MouseButton.Left, modifiers);
    }

    public void Pause()
    {
        _ = D.InjectMouseMove(new Float2(690.0f, 290.0f));
        _ = D.InjectMouseDown(new Float2(690.0f, 290.0f), MouseButton.Left);
        _ = D.InjectMouseUp(new Float2(690.0f, 290.0f), MouseButton.Left);
    }

    public float Time(int channel, int index) => Clip.GetKeys(channel)[index].Time;
}

/// The dopesheet: a timeline source's channels as rows folded by their paths' segments, a parent
/// row showing the keys under it; keys selected by a click (a parent's selecting all under it at
/// that time) or a box, moved in time through the source (on frames, kept in the clip, the
/// selection following where the source put them, Escape giving it up), deleted, inserted by a
/// double click; a CurveSet feeding a dopesheet and a curve view at once.
public class DopesheetTests
{
    [Fact]
    public void ChannelsFoldIntoRowsByTheirPathsSegmentsAClickOnANameFoldsOrOpensIt()
    {
        SheetBed bed = new SheetBed();
        List<DopesheetRow> rows = bed.Sheet.Rows;
        Assert.Equal(7, rows.Count);
        Assert.Equal("Lamp", rows[0].Path);
        Assert.True(rows[0].HasChildren);
        Assert.Equal(-1, rows[0].Channel);
        Assert.Equal("color", rows[1].Name);
        Assert.Equal(1u, rows[1].Depth);
        Assert.Equal("r", rows[2].Name);
        Assert.Equal(0, rows[2].Channel);
        Assert.Equal("Lamp.intensity", rows[4].Path);
        Assert.Equal(2, rows[4].Channel);
        Assert.Equal("Camera.fov", rows[6].Path);
        Assert.Equal(5, bed.Sheet.FindRow("Camera"));

        // "color"'s name.
        bed.Click(new Float2(40.0f, 30.0f));
        Assert.True(bed.Sheet.IsFolded("Lamp.color"));
        Assert.Equal(5, bed.Sheet.Rows.Count);
        Assert.Equal("Lamp.intensity", bed.Sheet.Rows[2].Path);
        bed.Pause();
        bed.Click(new Float2(40.0f, 30.0f));
        Assert.Equal(7, bed.Sheet.Rows.Count);
    }

    [Fact]
    public void AParentRowShowsEveryKeyUnderItKeysAtOneTimeAsOne()
    {
        SheetBed bed = new SheetBed();
        List<float> times = [];
        List<List<TimelineKeyRef>> keys = [];

        // Lamp.
        bed.Sheet.GetRowKeys(0, times, keys);
        Assert.Equal(4, times.Count);
        CheckNear(times[0], 0.2f);

        // r's and g's.
        Assert.Equal(2, keys[0].Count);
        CheckNear(times[1], 0.6f);
        CheckNear(times[3], 1.4f);

        // r.
        bed.Sheet.GetRowKeys(2, times, keys);
        Assert.Equal(2, times.Count);
        CheckNear(bed.Sheet.KeyPoint(2, 1.0f).X, 410.0f);
        CheckNear(bed.Sheet.KeyPoint(2, 1.0f).Y, 50.0f);
    }

    [Fact]
    public void AClickSelectsAKeyAParentsEveryKeyUnderItAtThatTimeShiftAddsABoxSelects()
    {
        SheetBed bed = new SheetBed();

        // r's second.
        bed.Click(SheetBed.At(2, 1.0f));
        Assert.Single(bed.Sheet.Selection);
        Assert.True(bed.Sheet.IsSelected(new TimelineKeyRef(0, 1)));
        bed.Pause();

        // Lamp at 0.2: r's and g's first.
        bed.Click(SheetBed.At(0, 0.2f));
        Assert.Equal(2, bed.Sheet.Selection.Count);
        Assert.True(bed.Sheet.IsSelected(new TimelineKeyRef(0, 0)));
        Assert.True(bed.Sheet.IsSelected(new TimelineKeyRef(1, 0)));
        bed.Pause();

        // fov's, added.
        bed.Click(SheetBed.At(6, 1.0f), Events.KeyModShift);
        Assert.Equal(3, bed.Sheet.Selection.Count);
        bed.Pause();

        // And taken away.
        bed.Click(SheetBed.At(6, 1.0f), Events.KeyModShift);
        Assert.Equal(2, bed.Sheet.Selection.Count);

        bed.Pause();

        // r..intensity, 0.8 to 1.2 s.
        bed.Drag(
            SheetBed.Shifted(SheetBed.At(2, 0.8f), 0.0f, -8.0f),
            SheetBed.Shifted(SheetBed.At(4, 1.2f), 0.0f, 8.0f));
        Assert.Single(bed.Sheet.Selection);
        Assert.True(bed.Sheet.IsSelected(new TimelineKeyRef(0, 1)));
        Assert.Empty(bed.Commits);
    }

    [Fact]
    public void ADragMovesTheSelectedKeysInTimeAsOneChangeOnFramesKeptInTheClipTheSelectionFollows()
    {
        SheetBed bed = new SheetBed();

        // r's and g's first.
        bed.Click(SheetBed.At(0, 0.2f));
        bed.Pause();

        // Past r's second.
        bed.Drag(
            SheetBed.At(0, 0.2f), SheetBed.Shifted(SheetBed.At(0, 1.2f), 0.0f, 15.0f));
        Assert.Single(bed.Commits);

        // r: the moved key passed its second, now 1.0 then 1.2.
        CheckNear(bed.Time(0, 0), 1.0f);
        CheckNear(bed.Time(0, 1), 1.2f);

        // g: 1.2 then 1.4.
        CheckNear(bed.Time(1, 0), 1.2f);

        // r's moved key, now second.
        Assert.True(bed.Sheet.IsSelected(new TimelineKeyRef(0, 1)));
        Assert.True(bed.Sheet.IsSelected(new TimelineKeyRef(1, 0)));

        // On frames, and never past the clip's end.
        bed.Axis.FrameRate = 10.0f;
        bed.Pause();
        bed.Drag(SheetBed.At(3, 1.2f), SheetBed.At(3, 1.33f));
        CheckNear(bed.Time(1, 0), 1.3f);
        CheckNear(bed.Time(0, 1), 1.3f);
        bed.Pause();

        // Far right: the selected keys stop at 2 s.
        bed.Drag(SheetBed.At(3, 1.3f), new Float2(690.0f, 70.0f));
        Assert.True(bed.Time(1, 1) <= (2.0f + 1e-4f));
        CheckNear(bed.Time(1, 1), 2.0f);
        Assert.Equal(3, bed.Commits.Count);
    }

    [Fact]
    public void EscapeGivesAMoveUpDeleteRemovesADoubleClickOnAChannelsRowInsertsAKeyThere()
    {
        SheetBed bed = new SheetBed();

        // intensity's.
        bed.Press(SheetBed.At(4, 0.6f));
        _ = bed.D.InjectMouseMove(SheetBed.At(4, 0.9f));

        // Previewed.
        CheckNear(bed.Time(2, 0), 0.9f);
        _ = bed.D.InjectKeyDown((uint)KeyCode.Escape);
        CheckNear(bed.Time(2, 0), 0.6f);
        _ = bed.D.InjectMouseUp(SheetBed.At(4, 0.9f), MouseButton.Left);
        Assert.Empty(bed.Commits);
        Assert.True(bed.Sheet.IsSelected(new TimelineKeyRef(2, 0)));

        _ = bed.D.InjectKeyDown((uint)KeyCode.Delete);
        Assert.True(bed.Clip.GetKeys(2).IsEmpty);
        Assert.Single(bed.Commits);

        bed.Pause();
        bed.Click(SheetBed.At(2, 0.6f));

        // r at 0.6: on the line from 1 to 0.
        bed.Click(SheetBed.At(2, 0.6f));
        Assert.Equal(3, bed.Clip.GetKeys(0).Length);
        CheckNear(bed.Clip.GetKeys(0)[1].Time, 0.6f);
        CheckNear(bed.Clip.GetKeys(0)[1].Value, 0.5f);
        Assert.True(bed.Sheet.IsSelected(new TimelineKeyRef(0, 1)));
        Assert.Equal(2, bed.Commits.Count);

        bed.Pause();

        // A parent's row inserts nothing.
        bed.Click(SheetBed.At(0, 1.7f));
        bed.Click(SheetBed.At(0, 1.7f));
        Assert.Equal(2, bed.Commits.Count);
    }

    [Fact]
    public void TheWheelOverTheNamesScrollsTheRowsOverTheKeysZoomsACurveViewOnTheSameClipFollows()
    {
        SheetBed bed = new SheetBed();
        CurveKey[] extra = [CurveBed.Key(0.5f, 0.0f)];
        for (int i = 0; i < 10; i++)
        {
            bed.Add("Extra.value", extra);
        }

        // Ten more channels, renamed apart: a row each under Extra.
        bed.Clip.Info(4).Name = "Extra.a";
        for (int c = 5; c < 14; c++)
        {
            bed.Clip.Info(c).Name = string.Create(
                CultureInfo.InvariantCulture, $"Extra.v{c}");
        }

        bed.Clip.InfoChanged();
        Assert.True(bed.Sheet.Rows.Count > 10);
        _ = bed.D.InjectMouseMove(new Float2(50.0f, 100.0f));
        _ = bed.D.InjectMouseWheel(
            new Float2(50.0f, 100.0f), new Float2(0.0f, -1.0f));
        CheckNear(bed.Sheet.RowScroll, 60.0f);
        _ = bed.D.InjectMouseWheel(
            new Float2(50.0f, 100.0f), new Float2(0.0f, 5.0f));
        Assert.Equal(0.0f, bed.Sheet.RowScroll);

        _ = bed.D.InjectMouseWheel(SheetBed.At(0, 1.0f), new Float2(0.0f, 1.0f));
        CheckNear(bed.Axis.PixelsPerSecond, 300.0f);
        CheckNear(bed.Sheet.TimeAtX(410.0f), 1.0f);

        // A curve view over the same clip: a move in the dopesheet is a move it shows.
        CurveView view = new CurveView
        {
            TimeAxis = bed.Axis,
            Source = bed.Clip,
        };

        bed.Axis.PixelsPerSecond = 250.0f;
        bed.Axis.Scroll = 0.0f;

        // fov's.
        bed.Click(SheetBed.At(6, 1.0f));
        bed.Pause();
        bed.Drag(SheetBed.At(6, 1.0f), SheetBed.At(6, 0.5f));
        CheckNear(view.Source!.GetKeys(3)[0].Time, 0.5f);
        view.Source = null;
    }

    [Fact]
    public void TheTimelineViewsAreElementsMarkupPlacesADopesheetsNamesColumnSetThere()
    {
        Node? made = Load(
            "<Panel><TimeRuler/><Dopesheet label-width=\"120\"/><CurveView/><GradientView/>"
            + "</Panel>");
        Assert.NotNull(made);
        Assert.Equal(4, made!.ChildCount);
        Assert.IsType<TimeRuler>(made.GetChildAt(0));
        Dopesheet? sheet = made.GetChildAt(1) as Dopesheet;
        Assert.NotNull(sheet);
        CheckNear(sheet!.LabelWidth, 120.0f);
        Assert.IsType<CurveView>(made.GetChildAt(2));
        Assert.IsType<GradientView>(made.GetChildAt(3));
    }

    [Fact]
    public void RightToLeftItsNamesAreAtTheRightAndItsKeysStartAtTheLeftTimeStillLeftToRight()
    {
        SheetBed bed = new SheetBed();
        bed.Root.SetLayoutDirection(Node.LayoutDirection.RightToLeft);
        bed.Root.UpdateLayout();
        Rect names = bed.Sheet.NamesBounds;
        Rect box = bed.Sheet.ContentBounds;
        CheckNear(names.Right, box.Right);
        CheckNear(names.Width, 160.0f);
        CheckNear(bed.Sheet.KeysLeft, box.X);
        CheckNear(bed.Sheet.KeyPoint(2, 1.0f).X, box.X + 250.0f);
        CheckNear(bed.Sheet.TimeAtX(box.X + 250.0f), 1.0f);

        // A click on a name at the right folds its row.
        Rect at = bed.Sheet.ScreenBounds;
        bed.Click(new Float2(at.Right - 40.0f, at.Y + 30.0f));
        Assert.True(bed.Sheet.IsFolded("Lamp.color"));
    }

    // Further cases: a fold set from code, kept when the channels are read again.
    [Fact]
    public void AFoldSetFromCodeHoldsWhenTheChannelsChange()
    {
        SheetBed bed = new SheetBed();
        bed.Sheet.SetFolded("Lamp", true);

        // Lamp, Camera, fov.
        Assert.Equal(3, bed.Sheet.Rows.Count);
        CurveKey[] one = [CurveBed.Key(0.1f, 0.0f)];
        bed.Add("Lamp.range", one);
        Assert.Equal(3, bed.Sheet.Rows.Count);
        Assert.True(bed.Sheet.Rows[0].Folded);
        bed.Sheet.SetFolded("Lamp", false);
        Assert.Equal(5, bed.Sheet.FindRow("Lamp.range"));
    }
}
