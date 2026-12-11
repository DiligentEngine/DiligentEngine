using System;
using System.Collections.Generic;
using Diligent.Core;
using Xunit;
using static Diligent.GUI.ToolkitTests.ToolkitFixtures;

namespace Diligent.GUI.ToolkitTests;

/// A curve set's commits, kept (each its own copy).
public sealed class KeptCurveChanges
{
    public List<CurveChange> Changes { get; } = [];

    public void Keep(CurveChange change)
    {
        ArgumentNullException.ThrowIfNull(change);

        CurveChange copy = new CurveChange();
        foreach (CurveEdit edit in change.Curves)
        {
            CurveEdit kept = new CurveEdit
            {
                Curve = edit.Curve,
            };

            kept.Before.AddRange(edit.Before);
            kept.After.AddRange(edit.After);
            copy.Curves.Add(kept);
        }

        Changes.Add(copy);
    }
}

/// A 520 by 220 view over 0 to 1 s (500 px a second) and values -0.05 to 1.05 (200 px a unit): the
/// time t and value v at (500 t, 210 - 200 v), no key on its edge.
public sealed class CurveBed
{
    public CurveBed()
    {
        Root = NewRoot(600.0f, 300.0f);
        Root.EditLayoutStyle(s => s.AlignItems = Align.Start);
        View.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(520.0f);
            s.Height = LayoutLength.Px(220.0f);
        });

        Root.AddChild(View);
        Axis.Duration = 1.0f;
        Axis.PixelsPerSecond = 500.0f;
        View.TimeAxis = Axis;
        View.SetValueRange(-0.05f, 1.05f);
        View.Source = Curves;
        Curves.SetOnCommit(Kept.Keep);
        Root.UpdateLayout();
    }

    public SceneRoot Root { get; }

    public TimeAxis Axis { get; } = new TimeAxis();

    public CurveView View { get; } = new CurveView();

    public CurveSet Curves { get; } = new CurveSet();

    public KeptCurveChanges Kept { get; } = new KeptCurveChanges();

    public List<CurveChange> Commits => Kept.Changes;

    public EventDispatcher D => Root.EventDispatcher!;

    public static Float2 At(float t, float v) =>
        new Float2(500.0f * t, 210.0f - (200.0f * v));

    public static CurveKey Key(float time, float value,
        CurveKeyInterpolation interp = CurveKeyInterpolation.Linear,
        CurveTangentMode mode = CurveTangentMode.Broken) =>
        new CurveKey
        {
            Time = time,
            Value = value,
            Interpolation = interp,
            TangentMode = mode,
        };

    public static void Activate(Menu menu, string text)
    {
        MenuItem? item = Item(menu, text);
        if (item == null)
        {
            Assert.Fail("no such item");
            return;
        }

        _ = item.HandleActivate();
    }

    public static MenuItem? Item(Menu menu, string text)
    {
        ArgumentNullException.ThrowIfNull(menu);

        for (int i = 0; i < menu.ChildCount; i++)
        {
            if ((menu.GetChildAt(i) is MenuItem item)
                && string.Equals(item.Text, text, StringComparison.Ordinal))
            {
                return item;
            }
        }

        return null;
    }

    public void Press(Float2 at, uint modifiers = 0)
    {
        _ = D.InjectMouseMove(at, modifiers);
        _ = D.InjectMouseDown(at, MouseButton.Left, modifiers);
    }

    public void Drag(Float2 from, Float2 to, uint modifiers = 0)
    {
        Press(from, modifiers);
        _ = D.InjectMouseMove(
            new Float2((from.X + to.X) * 0.5f, (from.Y + to.Y) * 0.5f), modifiers);
        _ = D.InjectMouseMove(to, modifiers);
        _ = D.InjectMouseUp(to, MouseButton.Left, modifiers);
    }

    public void Click(Float2 at, uint modifiers = 0)
    {
        Press(at, modifiers);
        _ = D.InjectMouseUp(at, MouseButton.Left, modifiers);
    }

    /// A later press is not the second of a double.
    public void Pause()
    {
        _ = D.InjectMouseMove(new Float2(590.0f, 290.0f));
        _ = D.InjectMouseDown(new Float2(590.0f, 290.0f), MouseButton.Left);
        _ = D.InjectMouseUp(new Float2(590.0f, 290.0f), MouseButton.Left);
    }

    public ReadOnlySpan<CurveKey> Keys(int curve = 0) => Curves.GetKeys(curve);

    /// Opens the view's menu at `at` (a right press and release).
    public void RightClick(Float2 at)
    {
        _ = D.InjectMouseDown(at, MouseButton.Right);
        _ = D.InjectMouseUp(at, MouseButton.Right);
    }
}

/// The curve view: a source's curves of Core's keys edited as gestures through it, one change each
/// (a drag previewed and committed on release, or cancelled by Escape); keys selected by a click or
/// a box, moved (sorted again as they pass, on frames, in a curve's range, Shift locking an axis),
/// their tangents set by their handles and their modes, added by a double click on a curve, set and
/// deleted from their menu; the wheel zooming and a middle drag panning.
public class CurveViewTests
{
    /// A value range of no span keeps a span its values can tell apart, and ignores NaN: a zero
    /// range at 1000 took the fixed least span, 1e-6, which float loses at 1000, and the grid's
    /// step was then zero and its loop never ended.
    [Fact]
    public void AValueRangeOfNoSpanKeepsASpanItsValuesCanTellApartAndIgnoresNaN()
    {
        CurveBed bed = new CurveBed();
        bed.View.SetValueRange(1000.0f, 1000.0f);
        Assert.True(bed.View.ValueHigh > bed.View.ValueLow);
        bed.View.SetValueRange(-50000.0f, -50000.0f);
        Assert.True(bed.View.ValueHigh > bed.View.ValueLow);
        float low = bed.View.ValueLow;
        float high = bed.View.ValueHigh;

        // NaN keeps the range the view had.
        bed.View.SetValueRange(float.NaN, 1.0f);
        Assert.True((bed.View.ValueLow == low) && (bed.View.ValueHigh == high));
    }

    [Fact]
    public void ACurveSetsEditPreviewsLiveCommitsOnceWithEachChangedCurvesKeysBeforeAndAfterOrCancels()
    {
        CurveSet set = new CurveSet();
        CurveKey[] a = [CurveBed.Key(0.0f, 0.0f), CurveBed.Key(1.0f, 1.0f)];
        _ = set.AddCurve(new CurveInfo(), a);
        _ = set.AddCurve(new CurveInfo(), a);
        KeptCurveChanges kept = new KeptCurveChanges();
        set.SetOnCommit(kept.Keep);
        List<CurveChange> commits = kept.Changes;

        CurveKey[] b = [CurveBed.Key(0.0f, 0.5f), CurveBed.Key(1.0f, 1.0f)];
        set.BeginKeysEdit();
        set.PreviewKeys(1, b);
        Assert.Equal(0.5f, set.GetKeys(1)[0].Value);
        set.CancelKeysEdit();
        Assert.Equal(0.0f, set.GetKeys(1)[0].Value);
        Assert.Empty(commits);

        set.BeginKeysEdit();
        set.PreviewKeys(1, b);
        set.PreviewKeys(1, b);
        set.CommitKeysEdit();
        Assert.Single(commits);

        // The untouched curve is not in it.
        Assert.Single(commits[0].Curves);
        Assert.Equal(1, commits[0].Curves[0].Curve);
        Assert.Equal(0.0f, commits[0].Curves[0].Before[0].Value);
        Assert.Equal(0.5f, commits[0].Curves[0].After[0].Value);

        set.Apply(commits[0], true);
        Assert.Equal(0.0f, set.GetKeys(1)[0].Value);
        set.Apply(commits[0], false);
        Assert.Equal(0.5f, set.GetKeys(1)[0].Value);

        // Nothing changed: nothing told.
        set.BeginKeysEdit();
        set.CommitKeysEdit();
        Assert.Single(commits);
    }

    [Fact]
    public void KeysAndTheCurveBetweenThemAreWhereTheAxisAndTheValueRangePutThem()
    {
        CurveBed bed = new CurveBed();
        CurveKey[] keys = [CurveBed.Key(0.2f, 0.25f), CurveBed.Key(0.8f, 0.75f)];
        _ = bed.Curves.AddCurve(new CurveInfo(), keys);
        CheckNear(bed.View.KeyPoint(0.2f, 0.25f).X, 100.0f);
        CheckNear(bed.View.KeyPoint(0.2f, 0.25f).Y, 160.0f);
        CheckNear(bed.View.TimeAtX(250.0f), 0.5f);
        CheckNear(bed.View.ValueAtY(110.0f), 0.5f);

        Float2 near = CurveBed.At(0.8f, 0.75f);
        CurveHit hit = bed.View.HitTest(new Float2(near.X + 3.0f, near.Y - 2.0f));
        Assert.Equal(CurveHitKind.Key, hit.What);
        Assert.Equal(new CurveKeyRef(0, 1), hit.Key);
        Float2 between = CurveBed.At(0.5f, 0.5f);

        // On the line between them.
        hit = bed.View.HitTest(new Float2(between.X, between.Y + 4.0f));
        Assert.Equal(CurveHitKind.Curve, hit.What);
        hit = bed.View.HitTest(CurveBed.At(0.5f, 0.9f));
        Assert.Equal(CurveHitKind.None, hit.What);

        // A locked curve is drawn, not hit.
        bed.Curves.Info(0).Locked = true;
        bed.Curves.InfoChanged();
        Assert.Equal(CurveHitKind.None, bed.View.HitTest(CurveBed.At(0.8f, 0.75f)).What);
    }

    [Fact]
    public void AClickSelectsAKeyShiftAddsOneAClickOnNothingClearsABoxSelects()
    {
        CurveBed bed = new CurveBed();
        CurveKey[] keys =
        [
            CurveBed.Key(0.1f, 0.1f),
            CurveBed.Key(0.3f, 0.2f),
            CurveBed.Key(0.6f, 0.8f),
        ];

        _ = bed.Curves.AddCurve(new CurveInfo(), keys);
        bed.Click(CurveBed.At(0.1f, 0.1f));
        Assert.Single(bed.View.Selection);
        Assert.True(bed.View.IsSelected(new CurveKeyRef(0, 0)));
        bed.Pause();
        bed.Click(CurveBed.At(0.6f, 0.8f), Events.KeyModShift);
        Assert.Equal(2, bed.View.Selection.Count);
        bed.Pause();

        // Again: taken away.
        bed.Click(CurveBed.At(0.6f, 0.8f), Events.KeyModShift);
        Assert.Single(bed.View.Selection);
        bed.Pause();

        // Nothing there.
        bed.Click(CurveBed.At(0.5f, 0.1f));
        Assert.Empty(bed.View.Selection);
        bed.Pause();

        // Around the first two.
        bed.Drag(CurveBed.At(0.05f, 0.3f), CurveBed.At(0.35f, 0.0f));
        Assert.Equal(2, bed.View.Selection.Count);
        Assert.True(bed.View.IsSelected(new CurveKeyRef(0, 0)));
        Assert.True(bed.View.IsSelected(new CurveKeyRef(0, 1)));

        // Selecting changes nothing.
        Assert.Empty(bed.Commits);
    }

    [Fact]
    public void ADragMovesTheSelectedKeysAsOneChangeSortedAgainAsTheyPassOnFramesInRange()
    {
        CurveBed bed = new CurveBed();
        CurveKey[] keys =
        [
            CurveBed.Key(0.1f, 0.1f),
            CurveBed.Key(0.3f, 0.2f),
            CurveBed.Key(0.6f, 0.8f),
        ];

        CurveInfo info = new CurveInfo
        {
            HasRange = true,
            Min = 0.0f,
            Max = 1.0f,
        };

        _ = bed.Curves.AddCurve(info, keys);

        // The first passes the second.
        bed.Drag(CurveBed.At(0.1f, 0.1f), CurveBed.At(0.4f, 0.3f));
        Assert.Single(bed.Commits);
        Assert.Equal(3, bed.Keys().Length);
        CheckNear(bed.Keys()[0].Time, 0.3f);
        CheckNear(bed.Keys()[1].Time, 0.4f);
        CheckNear(bed.Keys()[1].Value, 0.3f);

        // The selection followed it.
        Assert.True(bed.View.IsSelected(new CurveKeyRef(0, 1)));

        // On frames: the pressed key lands on one.
        bed.Axis.FrameRate = 10.0f;
        bed.Pause();
        bed.Drag(CurveBed.At(0.6f, 0.8f), CurveBed.At(0.73f, 0.8f));
        CheckNear(bed.Keys()[2].Time, 0.7f);

        // In its range.
        bed.Pause();
        bed.Drag(CurveBed.At(0.7f, 0.8f), CurveBed.At(0.7f, 1.4f));
        CheckNear(bed.Keys()[2].Value, 1.0f);
        Assert.Equal(3, bed.Commits.Count);
    }

    [Fact]
    public void ShiftLocksADragToTheAxisItMovedAlongMostAndEscapeGivesItUp()
    {
        CurveBed bed = new CurveBed();
        CurveKey[] keys = [CurveBed.Key(0.2f, 0.5f), CurveBed.Key(0.8f, 0.5f)];
        _ = bed.Curves.AddCurve(new CurveInfo(), keys);
        bed.Drag(
            CurveBed.At(0.2f, 0.5f), CurveBed.At(0.4f, 0.55f), Events.KeyModShift);
        CheckNear(bed.Keys()[0].Time, 0.4f);
        CheckNear(bed.Keys()[0].Value, 0.5f);

        bed.Pause();
        bed.Press(CurveBed.At(0.8f, 0.5f));
        _ = bed.D.InjectMouseMove(CurveBed.At(0.7f, 0.2f));

        // Previewed.
        CheckNear(bed.Keys()[1].Value, 0.2f);
        _ = bed.D.InjectKeyDown((uint)KeyCode.Escape);
        CheckNear(bed.Keys()[1].Value, 0.5f);
        CheckNear(bed.Keys()[1].Time, 0.8f);
        _ = bed.D.InjectMouseUp(CurveBed.At(0.7f, 0.2f), MouseButton.Left);
        Assert.Single(bed.Commits);
    }

    [Fact]
    public void AutoAndSmoothKeysFollowAMoveAHandleSetsTheTangentAndMakesAnAutoKeySmooth()
    {
        CurveBed bed = new CurveBed();
        CurveKey[] keys =
        [
            CurveBed.Key(0.0f, 0.0f, CurveKeyInterpolation.Cubic, CurveTangentMode.Auto),
            CurveBed.Key(0.5f, 0.5f, CurveKeyInterpolation.Cubic, CurveTangentMode.Auto),
            CurveBed.Key(1.0f, 0.0f, CurveKeyInterpolation.Cubic, CurveTangentMode.Auto),
        ];

        _ = bed.Curves.AddCurve(new CurveInfo(), keys);

        // Auto: each key's slope that between its neighbours, set by the move.
        bed.Drag(CurveBed.At(1.0f, 0.0f), CurveBed.At(1.0f, 1.0f));

        // (1 - 0) / (1 - 0).
        CheckNear(bed.Keys()[1].TangentOut, 1.0f);
        Assert.Equal(CurveTangentMode.Auto, bed.Keys()[1].TangentMode);

        // The middle key selected shows both handles; its out handle dragged flat.
        bed.Pause();
        bed.Click(CurveBed.At(0.5f, 0.5f));
        Assert.True(bed.View.IsSelected(new CurveKeyRef(0, 1)));
        Float2 handle = bed.View.HandlePoint(bed.Keys()[1], true);
        Assert.Equal(CurveHitKind.TangentOut, bed.View.HitTest(handle).What);
        bed.Pause();
        bed.Click(CurveBed.At(0.5f, 0.5f));
        bed.Drag(handle, CurveBed.At(0.7f, 0.5f));
        CheckNear(bed.Keys()[1].TangentOut, 0.0f);

        // Smooth: one slope through it.
        CheckNear(bed.Keys()[1].TangentIn, 0.0f);
        Assert.Equal(CurveTangentMode.Smooth, bed.Keys()[1].TangentMode);

        // Broken: the in handle alone.
        bed.View.SetTangentMode(CurveTangentMode.Broken);
        Float2 inward = bed.View.HandlePoint(bed.Keys()[1], false);
        bed.Pause();
        bed.Click(CurveBed.At(0.5f, 0.5f));
        bed.Drag(inward, CurveBed.At(0.4f, 0.4f));

        // (0.5 - 0.4) / (0.5 - 0.4).
        CheckNear(bed.Keys()[1].TangentIn, 1.0f);
        CheckNear(bed.Keys()[1].TangentOut, 0.0f);
    }

    [Fact]
    public void AHandleShowsOnlyWhereACubicSegmentMeetsItsKey()
    {
        CurveKey[] keys =
        [
            CurveBed.Key(0.0f, 0.0f, CurveKeyInterpolation.Linear),
            CurveBed.Key(0.5f, 0.5f, CurveKeyInterpolation.Cubic),
            CurveBed.Key(1.0f, 0.0f),
        ];

        Assert.False(CurveView.HasHandle(keys, 0, true));

        // The linear segment arrives.
        Assert.False(CurveView.HasHandle(keys, 1, false));
        Assert.True(CurveView.HasHandle(keys, 1, true));
        Assert.True(CurveView.HasHandle(keys, 2, false));

        // The last key leaves nothing.
        Assert.False(CurveView.HasHandle(keys, 2, true));
    }

    [Fact]
    public void ADoubleClickOnACurveAddsAKeyOnItUnlessTheCurveIsFull()
    {
        CurveBed bed = new CurveBed();
        CurveKey[] keys = [CurveBed.Key(0.0f, 0.0f), CurveBed.Key(1.0f, 1.0f)];
        CurveInfo info = new CurveInfo
        {
            MaxKeys = 3,
        };

        _ = bed.Curves.AddCurve(info, keys);
        bed.Click(CurveBed.At(0.5f, 0.5f));

        // The second press.
        bed.Click(CurveBed.At(0.5f, 0.5f));
        Assert.Equal(3, bed.Keys().Length);
        CheckNear(bed.Keys()[1].Time, 0.5f);
        CheckNear(bed.Keys()[1].Value, 0.5f);

        // The segment's it split.
        Assert.Equal(CurveKeyInterpolation.Linear, bed.Keys()[1].Interpolation);
        Assert.True(bed.View.IsSelected(new CurveKeyRef(0, 1)));
        Assert.Single(bed.Commits);

        bed.Pause();
        bed.Click(CurveBed.At(0.25f, 0.25f));
        bed.Click(CurveBed.At(0.25f, 0.25f));

        // Full.
        Assert.Equal(3, bed.Keys().Length);
        Assert.Single(bed.Commits);
    }

    [Fact]
    public void AKeysMenuSetsTheSelectedKeysInterpolationAndModeCheckedWhereTheyAgreeAndDeletes()
    {
        CurveBed bed = new CurveBed();
        CurveKey[] keys =
        [
            CurveBed.Key(0.1f, 0.1f),
            CurveBed.Key(0.5f, 0.5f),
            CurveBed.Key(0.9f, 0.1f),
        ];

        _ = bed.Curves.AddCurve(new CurveInfo(), keys);
        bed.Click(CurveBed.At(0.1f, 0.1f));
        bed.Pause();
        bed.Click(CurveBed.At(0.5f, 0.5f), Events.KeyModShift);
        _ = bed.D.InjectMouseMove(CurveBed.At(0.5f, 0.5f));
        bed.RightClick(CurveBed.At(0.5f, 0.5f));
        Menu? menu = bed.View.KeyMenu;
        Assert.NotNull(menu);

        // A selected key keeps the selection.
        Assert.Equal(2, bed.View.Selection.Count);
        Assert.True(CurveBed.Item(menu!, "Linear")!.Checked);
        Assert.True(CurveBed.Item(menu!, "Broken")!.Checked);
        CurveBed.Activate(menu!, "Cubic");
        Assert.Equal(CurveKeyInterpolation.Cubic, bed.Keys()[0].Interpolation);
        Assert.Equal(CurveKeyInterpolation.Cubic, bed.Keys()[1].Interpolation);
        Assert.Equal(CurveKeyInterpolation.Linear, bed.Keys()[2].Interpolation);
        Assert.Single(bed.Commits);

        bed.View.SetTangentMode(CurveTangentMode.Flat);
        Assert.Equal(2, bed.Commits.Count);
        bed.RightClick(CurveBed.At(0.5f, 0.5f));
        menu = bed.View.KeyMenu;
        Assert.NotNull(menu);
        Assert.True(CurveBed.Item(menu!, "Flat")!.Checked);
        CurveBed.Activate(menu!, "Delete");
        Assert.Equal(1, bed.Keys().Length);
        CheckNear(bed.Keys()[0].Time, 0.9f);
        Assert.Empty(bed.View.Selection);

        // Delete on the focused view.
        bed.Click(CurveBed.At(0.9f, 0.1f));
        _ = bed.D.InjectKeyDown((uint)KeyCode.Delete);
        Assert.True(bed.Keys().IsEmpty);
        Assert.Equal(4, bed.Commits.Count);
    }

    [Fact]
    public void TheMenuOverNothingFramesEveryCurveOrTheSelection()
    {
        CurveBed bed = new CurveBed();
        CurveKey[] keys = [CurveBed.Key(0.2f, 2.0f), CurveBed.Key(0.6f, 4.0f)];
        _ = bed.Curves.AddCurve(new CurveInfo(), keys);
        bed.Axis.Duration = 10.0f;
        _ = bed.D.InjectMouseMove(new Float2(400.0f, 20.0f));
        bed.RightClick(new Float2(400.0f, 20.0f));
        Menu? menu = bed.View.KeyMenu;
        Assert.NotNull(menu);
        Assert.False(CurveBed.Item(menu!, "Frame selection")!.Enabled);
        CurveBed.Activate(menu!, "Frame all");

        // Both keys inside, with a margin.
        Assert.True(bed.View.ValueLow < 2.0f);
        Assert.True(bed.View.ValueHigh > 4.0f);
        Assert.True(bed.View.ValueHigh < 4.5f);
        Float2 first = bed.View.KeyPoint(0.2f, 2.0f);
        Float2 last = bed.View.KeyPoint(0.6f, 4.0f);
        Assert.True(first.X > 0.0f);
        Assert.True(last.X < 520.0f);
        Assert.True((last.X - first.X) > 400.0f);

        // The selection alone: its one key in the middle.
        CurveKeyRef[] second = [new CurveKeyRef(0, 1)];
        bed.View.SetSelection(second);
        bed.View.FrameSelection();
        CheckNear(bed.View.KeyPoint(0.6f, 4.0f).X, 260.0f, 0.02);
        CheckNear(bed.View.KeyPoint(0.6f, 4.0f).Y, 110.0f, 0.02);
    }

    [Fact]
    public void TheWheelZoomsAboutThePointerCtrlOnlyTimeAndShiftOnlyValueAMiddleDragPans()
    {
        CurveBed bed = new CurveBed();
        bed.Axis.Duration = 10.0f;
        bed.Axis.Scroll = 0.0f;

        // 0.5 s, 0.5.
        Float2 at = new Float2(250.0f, 110.0f);
        _ = bed.D.InjectMouseMove(at);
        _ = bed.D.InjectMouseWheel(at, new Float2(0.0f, 1.0f));
        CheckNear(bed.Axis.PixelsPerSecond, 600.0f);
        CheckNear(bed.View.TimeAtX(250.0f), 0.5f);
        CheckNear(bed.View.ValueAtY(110.0f), 0.5f);
        CheckNear(bed.View.ValueHigh - bed.View.ValueLow, 1.1f / 1.2f);

        // Time only.
        _ = bed.D.InjectMouseWheel(
            at, new Float2(0.0f, -1.0f), Events.KeyModCtrl);
        CheckNear(bed.Axis.PixelsPerSecond, 500.0f);
        CheckNear(bed.View.ValueHigh - bed.View.ValueLow, 1.1f / 1.2f);

        // Value only.
        _ = bed.D.InjectMouseWheel(
            at, new Float2(0.0f, -1.0f), Events.KeyModShift);
        CheckNear(bed.Axis.PixelsPerSecond, 500.0f);
        CheckNear(bed.View.ValueHigh - bed.View.ValueLow, 1.1f);

        float low = bed.View.ValueLow;
        bed.Axis.Scroll = 1.0f;
        _ = bed.D.InjectMouseDown(at, MouseButton.Middle);
        _ = bed.D.InjectMouseMove(new Float2(at.X - 100.0f, at.Y + 40.0f));
        _ = bed.D.InjectMouseUp(
            new Float2(at.X - 100.0f, at.Y + 40.0f), MouseButton.Middle);
        CheckNear(bed.Axis.Scroll, 1.2f);

        // Dragged down 40 px: the values move up.
        CheckNear(bed.View.ValueLow, low + 0.2f);
    }

    [Fact]
    public void AnUndoThatTakesKeysAwayTakesThemFromTheSelection()
    {
        CurveBed bed = new CurveBed();
        CurveKey[] keys = [CurveBed.Key(0.0f, 0.0f), CurveBed.Key(1.0f, 1.0f)];
        _ = bed.Curves.AddCurve(new CurveInfo(), keys);
        bed.Click(CurveBed.At(0.5f, 0.5f));
        bed.Click(CurveBed.At(0.5f, 0.5f));
        Assert.True(bed.View.IsSelected(new CurveKeyRef(0, 1)));
        bed.Pause();
        bed.Click(CurveBed.At(1.0f, 1.0f));
        Assert.True(bed.View.IsSelected(new CurveKeyRef(0, 2)));
        bed.Curves.Apply(bed.Commits[0], true);
        Assert.Equal(2, bed.Keys().Length);
        Assert.Empty(bed.View.Selection);
    }

    [Fact]
    public void AShiftClickOnAKeyJustSelectedTakesItAwayThoughItComesAsADoubleClick()
    {
        CurveBed bed = new CurveBed();
        CurveKey[] keys = [CurveBed.Key(0.2f, 0.2f), CurveBed.Key(0.8f, 0.8f)];
        _ = bed.Curves.AddCurve(new CurveInfo(), keys);
        bed.Click(CurveBed.At(0.2f, 0.2f));
        Assert.True(bed.View.IsSelected(new CurveKeyRef(0, 0)));

        // The second press, near in time and place.
        bed.Click(CurveBed.At(0.2f, 0.2f), Events.KeyModShift);
        Assert.False(bed.View.IsSelected(new CurveKeyRef(0, 0)));

        // And back.
        bed.Click(CurveBed.At(0.2f, 0.2f), Events.KeyModShift);
        Assert.True(bed.View.IsSelected(new CurveKeyRef(0, 0)));

        // Nothing added.
        Assert.Equal(2, bed.Keys().Length);
    }

    // Further cases: a curve set as a timeline: its curves the channels by their names, a key
    // inserted on the curve and keys moved past each other, the moved ones followed.
    [Fact]
    public void ACurveSetIsATimelineItsCurvesTheChannelsAKeyInsertedAndKeysMoved()
    {
        CurveSet set = new CurveSet();
        CurveKey[] a = [CurveBed.Key(0.0f, 0.0f), CurveBed.Key(1.0f, 2.0f)];
        _ = set.AddCurve(new CurveInfo("Lamp.size"), a);
        Assert.Equal(1, set.ChannelCount);
        Assert.Equal("Lamp.size", set.GetChannelPath(0));
        Assert.True(set.InsertKey(0, 0.5f, out TimelineKeyRef made));
        Assert.Equal(new TimelineKeyRef(0, 1), made);

        // On the curve.
        CheckNear(set.GetKeys(0)[1].Value, 1.0f);

        // The segment's it split.
        Assert.Equal(CurveKeyInterpolation.Linear, set.GetKeys(0)[1].Interpolation);

        set.BeginKeysMove();
        TimelineKeyRef[] first = [new TimelineKeyRef(0, 0)];
        List<TimelineKeyRef> moved = [];
        set.PreviewKeysMove(first, 0.75f, moved);
        Assert.Single(moved);

        // Past the inserted key.
        Assert.Equal(new TimelineKeyRef(0, 1), moved[0]);
        set.CommitKeysMove();
        List<float> times = [];
        set.GetKeyTimes(0, times);
        Assert.Equal(3, times.Count);
        CheckNear(times[0], 0.5f);
        CheckNear(times[1], 0.75f);
    }
}
