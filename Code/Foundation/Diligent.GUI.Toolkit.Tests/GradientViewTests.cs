using System;
using System.Collections.Generic;
using Diligent.Core;
using Xunit;
using static Diligent.GUI.ToolkitTests.ToolkitFixtures;

namespace Diligent.GUI.ToolkitTests;

/// A 300 px wide view at the root's corner: its strip's alpha stops on y 0 to 12, the bar on 12 to
/// 36, its colour stops on 36 to 48; time t at x = 300 t.
public sealed class GradientBed
{
    public GradientBed()
    {
        Root = NewRoot(500.0f, 400.0f);
        Root.EditLayoutStyle(s => s.AlignItems = Align.Start);
        View.EditLayoutStyle(s => s.Width = LayoutLength.Px(300.0f));
        Root.AddChild(View);
        ColorGradient value = new ColorGradient();
        value.Colors.Add(
            new GradientColorStop(0.0f, new Color(1.0f, 0.0f, 0.0f, 1.0f)));
        value.Colors.Add(
            new GradientColorStop(1.0f, new Color(0.0f, 0.0f, 1.0f, 1.0f)));
        value.Alphas.Add(new GradientAlphaStop(0.0f, 1.0f));
        value.Alphas.Add(new GradientAlphaStop(1.0f, 0.0f));
        View.Value = value;
        View.SetOnGradientChanging(v => Changing++);
        View.SetOnGradientChanged(v =>
        {
            ColorGradient copy = new ColorGradient();
            copy.Set(v);
            Changed.Add(copy);
        });

        View.SetOnGradientCancelled(() => Cancelled++);
        Root.UpdateLayout();
    }

    public SceneRoot Root { get; }

    public GradientView View { get; } = new GradientView();

    public int Changing { get; set; }

    public List<ColorGradient> Changed { get; } = [];

    public int Cancelled { get; set; }

    public EventDispatcher D => Root.EventDispatcher!;

    public ColorGradient V => View.Value;

    public static Float2 Colour(float t) => new Float2(300.0f * t, 44.0f);

    public static Float2 Alpha(float t) => new Float2(300.0f * t, 4.0f);

    public static Float2 Centre(Node node)
    {
        ArgumentNullException.ThrowIfNull(node);

        Rect r = node.ScreenBounds;
        return new Float2(r.X + (r.Width * 0.5f), r.Y + (r.Height * 0.5f));
    }

    public static Float2 Shifted(Float2 at, float dx, float dy) =>
        new Float2(at.X + dx, at.Y + dy);

    public void Frame() => Root.UpdateLayout();

    public void Press(Float2 at)
    {
        _ = D.InjectMouseMove(at);
        _ = D.InjectMouseDown(at, MouseButton.Left);
    }

    public void Drag(Float2 from, Float2 to)
    {
        Press(from);
        _ = D.InjectMouseMove(
            new Float2((from.X + to.X) * 0.5f, (from.Y + to.Y) * 0.5f));
        _ = D.InjectMouseMove(to);
        _ = D.InjectMouseUp(to, MouseButton.Left);
    }

    public void Click(Float2 at)
    {
        Press(at);
        _ = D.InjectMouseUp(at, MouseButton.Left);
    }

    public void Pause()
    {
        _ = D.InjectMouseMove(new Float2(490.0f, 390.0f));
        _ = D.InjectMouseDown(new Float2(490.0f, 390.0f), MouseButton.Left);
        _ = D.InjectMouseUp(new Float2(490.0f, 390.0f), MouseButton.Left);
    }
}

/// The gradient view: one of Core's gradients edited as a value, each gesture reported as it goes
/// and once at its end, or given up: a click adds a stop of what is there (alpha above, colour
/// below), a drag moves one (sorted again as it passes) or pulls it off (never a kind's last); the
/// picker edits a colour stop, the fields an alpha and a place, the drop-down the blend.
public class GradientViewTests
{
    [Fact]
    public void AClickOnTheStripAddsAStopOfWhatTheGradientHasThereOneChange()
    {
        GradientBed bed = new GradientBed();
        bed.Click(GradientBed.Colour(0.5f));
        Assert.Equal(3, bed.V.Colors.Count);
        CheckNear(bed.V.Colors[1].Time, 0.5f);

        // Halfway from red to blue, sRGB blended.
        CheckNear(bed.V.Colors[1].Color.R, 0.5f);
        CheckNear(bed.V.Colors[1].Color.B, 0.5f);
        Assert.Equal(1.0f, bed.V.Colors[1].Color.A);
        Assert.Equal(new GradientStopRef(false, 1), bed.View.Selected);
        Assert.Single(bed.Changed);

        bed.Pause();
        bed.Click(GradientBed.Alpha(0.25f));
        Assert.Equal(3, bed.V.Alphas.Count);
        CheckNear(bed.V.Alphas[1].Alpha, 0.75f);
        Assert.Equal(new GradientStopRef(true, 1), bed.View.Selected);
        Assert.Equal(2, bed.Changed.Count);

        // Full: nothing added.
        bed.View.MaxStops = 3;
        bed.Pause();
        bed.Click(GradientBed.Alpha(0.75f));
        Assert.Equal(3, bed.V.Alphas.Count);
        Assert.Equal(2, bed.Changed.Count);
    }

    [Fact]
    public void ADragMovesAStopSortedAgainAsItPassesAPressThatDoesNotMoveChangesNothing()
    {
        GradientBed bed = new GradientBed();

        // Selects the first, changes nothing.
        bed.Click(GradientBed.Colour(0.0f));
        Assert.Equal(new GradientStopRef(false, 0), bed.View.Selected);
        Assert.Empty(bed.Changed);
        bed.Pause();

        // Past the other, past the end.
        bed.Drag(
            GradientBed.Colour(0.0f),
            GradientBed.Shifted(GradientBed.Colour(1.0f), 40.0f, 0.0f));
        Assert.Equal(2, bed.V.Colors.Count);
        CheckNear(bed.V.Colors[1].Time, 1.0f);

        // Red, now second.
        CheckNear(bed.V.Colors[1].Color.R, 1.0f);
        Assert.Equal(new GradientStopRef(false, 1), bed.View.Selected);
        Assert.True(bed.Changing >= 1);
        Assert.Single(bed.Changed);
    }

    [Fact]
    public void AStopPulledOffTheStripGoesBackOnItReturnsAKindsLastStaysEscapeGivesADragUp()
    {
        GradientBed bed = new GradientBed();
        bed.Press(GradientBed.Shifted(GradientBed.Alpha(1.0f), -2.0f, 0.0f));

        // Well below.
        _ = bed.D.InjectMouseMove(new Float2(280.0f, 120.0f));
        Assert.Single(bed.V.Alphas);

        // Back.
        _ = bed.D.InjectMouseMove(new Float2(280.0f, 20.0f));
        Assert.Equal(2, bed.V.Alphas.Count);
        _ = bed.D.InjectMouseMove(new Float2(280.0f, -60.0f));
        _ = bed.D.InjectMouseUp(new Float2(280.0f, -60.0f), MouseButton.Left);
        Assert.Single(bed.V.Alphas);
        Assert.Single(bed.Changed);

        bed.Pause();

        // The last alpha stop.
        bed.Press(GradientBed.Shifted(GradientBed.Alpha(0.0f), 2.0f, 0.0f));
        _ = bed.D.InjectMouseMove(new Float2(10.0f, 150.0f));
        _ = bed.D.InjectMouseUp(new Float2(10.0f, 150.0f), MouseButton.Left);
        Assert.Single(bed.V.Alphas);

        bed.Pause();
        bed.Press(GradientBed.Shifted(GradientBed.Colour(1.0f), -2.0f, 0.0f));
        _ = bed.D.InjectMouseMove(GradientBed.Colour(0.5f));
        CheckNear(bed.V.Colors[0].Time, 0.0f);
        _ = bed.D.InjectKeyDown((uint)KeyCode.Escape);
        Assert.Equal(1, bed.Cancelled);
        CheckNear(bed.V.Colors[1].Time, 1.0f);
        _ = bed.D.InjectMouseUp(GradientBed.Colour(0.5f), MouseButton.Left);
        CheckNear(bed.V.Colors[1].Time, 1.0f);

        // The last-stop attempt moved it, so it changed once.
        Assert.Equal(2, bed.Changed.Count);
    }

    [Fact]
    public void TheSelectedStopsPlaceAndAnAlphaStopsAlphaAreFieldsTheBlendADropDown()
    {
        GradientBed bed = new GradientBed();
        bed.Click(GradientBed.Shifted(GradientBed.Alpha(1.0f), -2.0f, 0.0f));
        Assert.Equal(new GradientStopRef(true, 1), bed.View.Selected);
        Assert.True(bed.View.AlphaField.Displayed);
        Assert.False(bed.View.Swatch.Displayed);
        bed.Frame();

        void Type(NumberField field, string text)
        {
            Rect r = field.ScreenBounds;
            Float2 at = new Float2(r.X + 12.0f, r.Y + (r.Height * 0.5f));
            bed.Pause();
            bed.Click(at);
            _ = bed.D.InjectText(text);
            _ = bed.D.InjectKeyDown((uint)KeyCode.Return);
        }

        Type(bed.View.AlphaField, "0.5");
        CheckNear(bed.V.Alphas[1].Alpha, 0.5f);
        Assert.Single(bed.Changed);
        Type(bed.View.TimeField, "0.4");
        CheckNear(bed.V.Alphas[1].Time, 0.4f);
        Assert.Equal(2, bed.Changed.Count);

        bed.View.InterpolationBox.SelectedIndex = 2;
        Assert.Equal(GradientInterpolation.OkLab, bed.V.Interpolation);
        Assert.Equal(3, bed.Changed.Count);

        // A colour stop shows its swatch instead.
        bed.View.Select(new GradientStopRef(false, 0));
        Assert.False(bed.View.AlphaField.Displayed);
        Assert.True(bed.View.Swatch.Displayed);

        // Showing a selection is no change.
        Assert.Equal(3, bed.Changed.Count);
    }

    [Fact]
    public void ADoubleClickOnAColourStopOpensThePickerItsDragsPreviewClosingChangesOnceEscapeGivesUp()
    {
        GradientBed bed = new GradientBed();
        bed.Click(GradientBed.Shifted(GradientBed.Colour(0.0f), 2.0f, 0.0f));
        bed.Click(GradientBed.Shifted(GradientBed.Colour(0.0f), 2.0f, 0.0f));
        ColorPicker? picker = bed.View.Picker;
        Assert.NotNull(picker);
        CheckNear(picker!.ColorValue.R, 1.0f);
        Assert.False(picker.ShowsAlpha);
        Assert.Empty(bed.Changed);

        Rect r = picker.Plane.ScreenBounds;
        _ = bed.D.InjectMouseDown(
            new Float2(r.X + 5.0f, r.Y + (r.Height * 0.5f)), MouseButton.Left);
        _ = bed.D.InjectMouseUp(
            new Float2(r.X + 5.0f, r.Y + (r.Height * 0.5f)), MouseButton.Left);
        Assert.True(bed.Changing >= 1);
        Assert.Empty(bed.Changed);

        // Previewed.
        Assert.True(bed.V.Colors[0].Color.R < 0.9f);
        _ = bed.D.ClosePopup(bed.View.Picker!.Parent!);
        Assert.Single(bed.Changed);
        Assert.Equal(1.0f, bed.V.Colors[0].Color.A);

        Color picked = bed.V.Colors[0].Color;
        bed.Frame();
        bed.Pause();
        bed.Click(GradientBed.Centre(bed.View.Swatch));
        Assert.NotNull(bed.View.Picker);
        Rect again = bed.View.Picker!.Plane.ScreenBounds;
        _ = bed.D.InjectMouseDown(
            new Float2(again.Right - 5.0f, again.Y + 5.0f), MouseButton.Left);
        _ = bed.D.InjectMouseUp(
            new Float2(again.Right - 5.0f, again.Y + 5.0f), MouseButton.Left);
        _ = bed.D.InjectKeyDown((uint)KeyCode.Escape);
        Assert.Null(bed.View.Picker);
        Assert.Equal(1, bed.Cancelled);
        Assert.Equal(picked, bed.V.Colors[0].Color);
        Assert.Single(bed.Changed);
    }

    [Fact]
    public void DeleteTakesTheSelectedStopAwayNeverAKindsLast()
    {
        GradientBed bed = new GradientBed();
        bed.Click(GradientBed.Shifted(GradientBed.Colour(1.0f), -2.0f, 0.0f));
        _ = bed.D.InjectKeyDown((uint)KeyCode.Delete);
        Assert.Single(bed.V.Colors);
        Assert.False(bed.View.Selected.IsValid);
        bed.View.Select(new GradientStopRef(false, 0));
        Assert.False(bed.View.RemoveSelected());
        Assert.Single(bed.Changed);
    }

    // Further cases: AddStop from code, a selection past the end cleared, and the value set from
    // code reporting nothing.
    [Fact]
    public void AStopAddedFromCodeIsOneChangeAndAValueSetFromCodeReportsNothing()
    {
        GradientBed bed = new GradientBed();
        Assert.True(bed.View.AddStop(true, 0.5f));
        Assert.Equal(3, bed.V.Alphas.Count);
        CheckNear(bed.V.Alphas[1].Alpha, 0.5f);
        Assert.Equal(new GradientStopRef(true, 1), bed.View.Selected);
        Assert.Single(bed.Changed);

        // Past its kind's end: none.
        bed.View.Select(new GradientStopRef(true, 7));
        Assert.False(bed.View.Selected.IsValid);
        ColorGradient plain = new ColorGradient();
        plain.Colors.Add(
            new GradientColorStop(0.0f, new Color(0.0f, 1.0f, 0.0f, 1.0f)));
        bed.View.Value = plain;
        Assert.True(bed.V.Equals(plain));
        Assert.Single(bed.Changed);
    }
}
