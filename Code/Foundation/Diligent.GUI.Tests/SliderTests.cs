using Diligent.Core;
using Diligent.VG;
using Xunit;

namespace Diligent.GUI.Tests;

/// Slider tests: value clamping and the change callbacks, drag-to-set, and pointer capture (a drag
/// keeps tracking after the cursor leaves the slider), keys and the wheel, Escape putting a drag
/// back, the wheel's switch, vertical and exponential; a step read from a float.
///
/// ALL ELEVEN CASES OF THE BEEF SUITE.
public class SliderTests
{
    private static bool Near(double a, double b, double epsilon = 1.2e-5) =>
        System.Math.Abs(a - b)
            < epsilon * (1.0 + System.Math.Max(System.Math.Abs(a), System.Math.Abs(b)));

    /// A new slider `w` by `h`, the last child of `root`.
    private static Slider NewSlider(Node? root, float w, float h)
    {
        Slider s = new Slider
        {
            Size = new Float2(w, h),
        };

        root?.AddChild(s);
        return s;
    }

    /// The vertices of `s` drawn in `ring`'s colour.
    private static int RingVertices(Slider s, Color ring)
    {
        VGContext canvas = new VGContext();
        s.Draw(new DrawContext(canvas));

        int ringVertices = 0;
        foreach (VGVertex v in canvas.GetBatch().Vertices)
        {
            if ((v.Color.R == ring.R) && (v.Color.G == ring.G) && (v.Color.B == ring.B))
            {
                ringVertices++;
            }
        }

        return ringVertices;
    }

    [Fact]
    public void ValueClampsToItsRangeAndSnapsToItsStepCodesValueReportsNothing()
    {
        Slider s = NewSlider(null, 0.0f, 0.0f);
        int changes = 0;
        s.SetOnValueChanged(value => changes++);
        s.SetOnValueChanging(value => changes++);

        s.Value = 0.5;
        Assert.True(Near(s.Value, 0.5));

        // Clamps to 1.
        s.Value = 2.0;
        Assert.True(Near(s.Value, 1.0));

        // Clamps to 0.
        s.Value = -1.0;
        Assert.True(Near(s.Value, 0.0));
        Assert.Equal(0, changes);

        s.Min = 10.0;
        s.Max = 20.0;
        s.Step = 2.5;

        // Into the new range.
        Assert.True(Near(s.Value, 10.0));
        s.Value = 13.9;

        // The nearest step.
        Assert.True(Near(s.Value, 15.0));
    }

    [Fact]
    public void PressSetsValueFromTheCursorX()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);

        // handleR = 10, so the usable x is [10, 90].
        Slider s = NewSlider(root, 100.0f, 20.0f);
        EventDispatcher d = root.EventDispatcher;

        // (50 - 10) / (90 - 10) = 0.5.
        d.InjectMouseDown(new Float2(50.0f, 10.0f), MouseButton.Left);
        Assert.True(Near(s.Value, 0.5));
    }

    [Fact]
    public void DragKeepsTrackingAfterTheCursorLeavesItPointerCapture()
    {
        SceneRoot root = SceneFixtures.NewScene(300.0f, 200.0f);
        Slider s = NewSlider(root, 100.0f, 20.0f);
        EventDispatcher d = root.EventDispatcher;

        // Value 0.
        d.InjectMouseDown(new Float2(10.0f, 10.0f), MouseButton.Left);
        Assert.True(Near(s.Value, 0.0));

        // Well past the right edge of the slider: still captured, the value saturates at 1.
        d.InjectMouseMove(new Float2(250.0f, 10.0f));
        Assert.True(Near(s.Value, 1.0));

        // Back to the middle.
        d.InjectMouseMove(new Float2(50.0f, 10.0f));
        Assert.True(Near(s.Value, 0.5));

        // The release ends the drag; a later move (button up) no longer changes the value.
        d.InjectMouseUp(new Float2(50.0f, 10.0f), MouseButton.Left);
        d.InjectMouseMove(new Float2(90.0f, 10.0f));
        Assert.True(Near(s.Value, 0.5));
    }

    [Fact]
    public void HoverThenPressThenDragOffStillTracksLeaveClearsPressed()
    {
        // Regression: hovering the slider first (so a MouseLeave fires when the cursor drags off)
        // used to cancel the drag: the leave clears the node's pressed state and the move gated on
        // it. The slider's own dragging flag survives the leave.
        SceneRoot root = SceneFixtures.NewScene(300.0f, 200.0f);

        // The usable x is [10, 90].
        Slider s = NewSlider(root, 100.0f, 20.0f);
        EventDispatcher d = root.EventDispatcher;

        // Hover the slider first (what the capture-only case skipped).
        d.InjectMouseMove(new Float2(50.0f, 10.0f));
        Assert.True(s.Hovered);

        // Press, then drag off the right edge: the MouseLeave must not cancel the drag.
        d.InjectMouseDown(new Float2(50.0f, 10.0f), MouseButton.Left);
        Assert.True(Near(s.Value, 0.5));

        // Off to the right: the leave fires, then the move.
        d.InjectMouseMove(new Float2(250.0f, 10.0f));

        // The leave did happen.
        Assert.False(s.Hovered);

        // The drag kept tracking all the same.
        Assert.True(Near(s.Value, 1.0));

        // The release ends the drag.
        d.InjectMouseUp(new Float2(250.0f, 10.0f), MouseButton.Left);
        d.InjectMouseMove(new Float2(30.0f, 10.0f));

        // No longer dragging.
        Assert.True(Near(s.Value, 1.0));
    }

    [Fact]
    public void DrawsTrackFillAndHandle()
    {
        Slider s = NewSlider(null, 120.0f, 20.0f);
        s.Value = 0.5;
        Assert.True(WidgetFixtures.DrawnVertices(s) > 0);
    }

    [Fact]
    public void VisibleFocusMarksTheThumbInTheColourOfItsFocusPart()
    {
        Slider s = NewSlider(null, 120.0f, 20.0f);
        s.Value = 0.5;
        Color ring = new Color(1.0f, 0.0f, 1.0f, 1.0f);
        s.FocusColor = ring;
        Assert.Equal(0, RingVertices(s, ring));

        s.HandleFocusGained();

        // Focused after a click: no mark.
        Assert.Equal(0, RingVertices(s, ring));

        s.FocusVisible = true;

        // The ring and halo round the thumb.
        Assert.True(RingVertices(s, ring) > 0);
    }

    [Fact]
    public void RightButtonDoesNotDragTheValue()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        Slider s = NewSlider(root, 100.0f, 20.0f);
        EventDispatcher d = root.EventDispatcher;

        d.InjectMouseDown(new Float2(50.0f, 10.0f), MouseButton.Right);
        d.InjectMouseMove(new Float2(90.0f, 10.0f));

        // Unchanged: only the left button drags.
        Assert.True(Near(s.Value, 0.0));
    }

    [Fact]
    public void ADragReportsInputAsItGoesAndOneChangeOnReleaseKeysAndTheWheelStep()
    {
        SceneRoot root = SceneFixtures.NewScene(300.0f, 300.0f);

        // The usable x is [10, 90].
        Slider s = NewSlider(null, 100.0f, 20.0f);
        s.Max = 100.0;
        s.Step = 1.0;
        root.AddChild(s);

        EventDispatcher d = root.EventDispatcher;
        int inputs = 0;
        int changes = 0;
        int changeEvents = 0;
        s.SetOnValueChanging(value => inputs++);
        s.SetOnValueChanged(value => changes++);
        _ = s.AddEventListener(EventType.Changed, e => changeEvents++);

        // 25.
        d.InjectMouseDown(new Float2(30.0f, 10.0f), MouseButton.Left);

        // 50.
        d.InjectMouseMove(new Float2(50.0f, 10.0f));

        // 75.
        d.InjectMouseMove(new Float2(70.0f, 10.0f));
        Assert.True(Near(s.Value, 75.0));
        Assert.Equal(3, inputs);
        Assert.Equal(0, changes);

        d.InjectMouseUp(new Float2(70.0f, 10.0f), MouseButton.Left);
        Assert.Equal(1, changes);
        Assert.Equal(1, changeEvents);

        s.RequestFocus();

        // Its step.
        d.InjectKeyDown((uint)KeyCode.Right);
        Assert.True(Near(s.Value, 76.0));

        // A tenth of the range.
        d.InjectKeyDown((uint)KeyCode.PageDown);
        Assert.True(Near(s.Value, 66.0));

        s.Page = 25.0;
        d.InjectKeyDown((uint)KeyCode.PageUp);
        Assert.True(Near(s.Value, 91.0));
        d.InjectKeyDown((uint)KeyCode.End);
        Assert.True(Near(s.Value, 100.0));
        Assert.Equal(5, changes);

        // The wheel over it steps it; at its end it is left to what holds the slider.
        int wheelsAbove = 0;
        _ = root.AddEventListener(EventType.MouseWheel, e => wheelsAbove++);
        d.InjectMouseWheel(new Float2(50.0f, 10.0f), new Float2(0.0f, 1.0f));
        Assert.True(Near(s.Value, 100.0));

        // It could not move: the wheel went on up.
        Assert.Equal(1, wheelsAbove);

        d.InjectMouseWheel(new Float2(50.0f, 10.0f), new Float2(0.0f, -2.0f));
        Assert.True(Near(s.Value, 98.0));
        Assert.Equal(1, wheelsAbove);
    }

    [Fact]
    public void EscapeDuringADragPutsTheValueBackAndReportsItCancelledTheWheelMayBeLeftToWhatHoldsIt()
    {
        SceneRoot root = SceneFixtures.NewScene(300.0f, 300.0f);

        // The usable x is [10, 90].
        Slider s = NewSlider(null, 100.0f, 20.0f);
        s.Max = 100.0;
        s.Step = 1.0;
        s.Value = 40.0;
        root.AddChild(s);

        EventDispatcher d = root.EventDispatcher;
        int changes = 0;
        int cancels = 0;
        s.SetOnValueChanged(value => changes++);
        s.SetOnValueCancelled(() => cancels++);
        s.RequestFocus();

        // 75.
        d.InjectMouseDown(new Float2(70.0f, 10.0f), MouseButton.Left);
        Assert.True(s.IsDragging);
        Assert.True(Near(s.Value, 75.0));

        d.InjectKeyDown((uint)KeyCode.Escape);
        Assert.False(s.IsDragging);

        // As before the drag.
        Assert.True(Near(s.Value, 40.0));
        Assert.Equal(1, cancels);

        d.InjectMouseMove(new Float2(30.0f, 10.0f));
        d.InjectMouseUp(new Float2(30.0f, 10.0f), MouseButton.Left);

        // The release after it changes nothing.
        Assert.True(Near(s.Value, 40.0));
        Assert.Equal(0, changes);

        // Told not to step on the wheel (in a scrolling list), the wheel goes on to what holds it.
        s.StepsOnWheel = false;
        int wheelsAbove = 0;
        _ = root.AddEventListener(EventType.MouseWheel, e => wheelsAbove++);
        d.InjectMouseWheel(new Float2(50.0f, 10.0f), new Float2(0.0f, 1.0f));
        Assert.True(Near(s.Value, 40.0));
        Assert.Equal(1, wheelsAbove);
    }

    [Fact]
    public void VerticalGrowsUpwardExponentialSpreadsAWideRange()
    {
        SceneRoot root = SceneFixtures.NewScene(300.0f, 300.0f);
        Slider s = new Slider
        {
            OrientationName = "vertical",

            // The usable y is [10, 90].
            Size = new Float2(20.0f, 100.0f),
        };

        root.AddChild(s);
        EventDispatcher d = root.EventDispatcher;

        // A quarter down: 0.75.
        d.InjectMouseDown(new Float2(10.0f, 30.0f), MouseButton.Left);
        Assert.True(Near(s.Value, 0.75));
        d.InjectMouseUp(new Float2(10.0f, 30.0f), MouseButton.Left);

        s.RequestFocus();
        d.InjectKeyDown((uint)KeyCode.Up);
        Assert.True(Near(s.Value, 0.8));

        RangeValue hz = new RangeValue
        {
            Min = 20.0,
            Max = 20000.0,
            Exponential = true,
        };

        // The geometric middle.
        Assert.True(Near(hz.FromRatio(0.5), 632.45, 0.01));
        hz.Value = 2000.0;
        Assert.True(Near(hz.Ratio, 2.0 / 3.0, 0.01));

        RangeValue steps = new RangeValue
        {
            Step = 0.25,
        };

        Assert.Equal(2, steps.Decimals);
    }

    [Fact]
    public void AStepReadFromAFloatShowsItsOwnDecimalsAndLeavesNoErrorInTheValue()
    {
        RangeValue range = new RangeValue
        {
            Min = 0.0,
            Max = 1000.0,

            // 0.100000001: a reflected range's step.
            Step = 0.1f,
        };

        Assert.Equal(1, range.Decimals);

        // Not 12.0000001788.
        Assert.Equal(12.0, range.Constrain(12.0));
        Assert.True(Near(range.Constrain(0.6), 0.6, 1e-12));

        range.Min = -8.0;
        range.Max = 8.0;

        // Not 1.2e-07.
        Assert.Equal(0.0, range.Constrain(0.0));

        range.Step = 0.05f;
        Assert.Equal(2, range.Decimals);
        range.Step = 0.25;
        Assert.Equal(2, range.Decimals);
        range.Step = 1.0;
        Assert.Equal(0, range.Decimals);
    }
}
