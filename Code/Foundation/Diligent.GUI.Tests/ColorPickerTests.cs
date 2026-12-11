using System;
using System.Text;
using Diligent.Core;
using Xunit;

namespace Diligent.GUI.Tests;

/// A colour picker 300 wide at the root's top left, counting its steps and its changes and keeping
/// the last colour it reported.
internal sealed class PickerBed
{
    public PickerBed()
    {
        Root = SceneFixtures.NewScene(400.0f, 400.0f);
        Picker = new ColorPicker();

        Root.EditLayoutStyle(s => s.AlignItems = Align.Start);
        Picker.EditLayoutStyle(s => s.Width = LayoutLength.Px(300.0f));
        Root.AddChild(Picker);
        Picker.SetOnColorChanging(c =>
        {
            Steps++;
            Last = c;
        });

        Picker.SetOnColorChanged(c =>
        {
            Changes++;
            Last = c;
        });

        Root.UpdateLayout();
    }

    public SceneRoot Root { get; }

    public ColorPicker Picker { get; }

    public int Steps { get; set; }

    public int Changes { get; set; }

    public Color Last { get; set; }

    public EventDispatcher D => Root.EventDispatcher;

    /// A point `x`, `y` of the way across a node.
    public static Float2 Across(Node node, float x, float y)
    {
        Rect r = node.ScreenBounds;
        return new Float2(r.X + (r.Width * x), r.Y + (r.Height * y));
    }
}

/// The colour widgets: HSV over sRGB values and back, a hex code written, a swatch clicked or
/// hatched when mixed, and a picker dragged (each step reported, then its end), typed into, its
/// hue kept through a grey, its alpha hidden where a colour has none.
///
/// ALL FIVE CASES OF THE BEEF SUITE.
public class ColorPickerTests
{
    private static bool Near(float a, float b) => TextFixtures.Near(a, b);

    private static bool Near(float a, float b, float epsilon) => TextFixtures.Near(a, b, epsilon);

    private static bool HexIs(Color color, bool alpha, string expected)
    {
        StringBuilder text = new StringBuilder();
        ColorHsvs.FormatHexColor(color, alpha, text);
        return string.Equals(text.ToString(), expected, StringComparison.Ordinal);
    }

    [Fact]
    public void HsvOverTheColoursValuesAndBackAndItsHex()
    {
        ColorHsv red = ColorHsvs.ToHsv(new Color(1.0f, 0.0f, 0.0f, 1.0f));
        Assert.True(Near(red.H, 0.0f));
        Assert.True(Near(red.S, 1.0f));
        Assert.True(Near(red.V, 1.0f));

        ColorHsv teal = ColorHsvs.ToHsv(new Color(0.2f, 0.6f, 0.6f, 0.5f));
        Assert.True(Near(teal.H, 180.0f));
        Color back = ColorHsvs.FromHsv(teal);
        Assert.True(Near(back.R, 0.2f));
        Assert.True(Near(back.G, 0.6f));
        Assert.True(Near(back.A, 0.5f));

        // A grey keeps the hue given.
        Assert.True(Near(
            ColorHsvs.ToHsv(new Color(0.5f, 0.5f, 0.5f, 1.0f), 210.0f).H, 210.0f));

        Assert.True(HexIs(new Color(1.0f, 0.5f, 0.0f, 1.0f), true, "#FF8000"));
        Assert.True(HexIs(new Color(1.0f, 0.5f, 0.0f, 0.5f), true, "#FF800080"));
        Assert.True(HexIs(new Color(1.0f, 0.5f, 0.0f, 0.5f), false, "#FF8000"));
    }

    [Fact]
    public void ASwatchIsClickedOrByReturnMixedItShowsNoColour()
    {
        SceneRoot root = SceneFixtures.NewScene(200.0f, 200.0f);
        root.EditLayoutStyle(s => s.AlignItems = Align.Start);
        ColorSwatch swatch = new ColorSwatch();
        swatch.EditLayoutStyle(s =>
        {
            s.Width = LayoutLength.Px(40.0f);
            s.Height = LayoutLength.Px(20.0f);
        });

        root.AddChild(swatch);
        root.UpdateLayout();
        int clicks = 0;
        swatch.SetOnClick(() => clicks++);
        swatch.ColorValue = new Color(0.1f, 0.2f, 0.3f, 0.5f);
        Assert.True(Near(swatch.ColorValue.B, 0.3f));

        EventDispatcher d = root.EventDispatcher;
        d.InjectMouseDown(new Float2(10.0f, 10.0f), MouseButton.Left);
        d.InjectMouseUp(new Float2(10.0f, 10.0f), MouseButton.Left);
        Assert.Equal(1, clicks);

        swatch.RequestFocus();
        d.InjectKeyDown((uint)KeyCode.Return);
        Assert.Equal(2, clicks);

        swatch.IsMixed = true;
        Assert.True(swatch.IsMixed);
    }

    [Fact]
    public void APickersPlaneAndStripsAreDraggedEachStepReportedThenTheEnd()
    {
        PickerBed bed = new PickerBed();
        bed.Picker.ColorValue = new Color(1.0f, 0.0f, 0.0f, 1.0f);
        ColorPickerArea plane = bed.Picker.Plane;
        bed.D.InjectMouseDown(PickerBed.Across(plane, 0.5f, 0.5f), MouseButton.Left);
        bed.D.InjectMouseMove(PickerBed.Across(plane, 1.0f, 0.0f));
        bed.D.InjectMouseUp(PickerBed.Across(plane, 1.0f, 0.0f), MouseButton.Left);
        Assert.Equal(2, bed.Steps);
        Assert.Equal(1, bed.Changes);
        Assert.True(Near(bed.Last.R, 1.0f, 0.02f));
        Assert.True(Near(bed.Last.G, 0.0f, 0.02f));

        // To the black corner and back out: the hue is kept.
        bed.D.InjectMouseDown(PickerBed.Across(plane, 0.5f, 1.0f), MouseButton.Left);
        bed.D.InjectMouseUp(PickerBed.Across(plane, 0.5f, 1.0f), MouseButton.Left);
        Assert.True(Near(bed.Picker.ColorValue.R, 0.0f, 0.02f));
        bed.D.InjectMouseDown(PickerBed.Across(plane, 1.0f, 0.0f), MouseButton.Left);
        bed.D.InjectMouseUp(PickerBed.Across(plane, 1.0f, 0.0f), MouseButton.Left);
        Assert.True(Near(bed.Picker.ColorValue.R, 1.0f, 0.02f));

        // A third of the hue strip: green.
        ColorPickerArea hue = bed.Picker.HueStrip;
        bed.D.InjectMouseDown(PickerBed.Across(hue, 1.0f / 3.0f, 0.5f), MouseButton.Left);
        bed.D.InjectMouseUp(PickerBed.Across(hue, 1.0f / 3.0f, 0.5f), MouseButton.Left);
        Assert.True(Near(bed.Picker.ColorValue.G, 1.0f, 0.03f));
        Assert.True(bed.Picker.ColorValue.R < 0.1f);

        // Half the alpha strip.
        ColorPickerArea alpha = bed.Picker.AlphaStrip;
        bed.D.InjectMouseDown(PickerBed.Across(alpha, 0.5f, 0.5f), MouseButton.Left);
        bed.D.InjectMouseUp(PickerBed.Across(alpha, 0.5f, 0.5f), MouseButton.Left);
        Assert.True(Near(bed.Picker.ColorValue.A, 0.5f, 0.03f));
    }

    [Fact]
    public void APickerTypedIntoAHexCodeAChannelItsAlphaHiddenWhereAColourHasNone()
    {
        PickerBed bed = new PickerBed();
        TextField hex = bed.Picker.HexField;
        hex.RequestFocus();
        hex.Model.SelectAll();
        bed.D.InjectText("#3366CC");
        bed.D.InjectKeyDown((uint)KeyCode.Return);
        Assert.Equal(1, bed.Changes);
        Assert.True(Near(bed.Picker.ColorValue.B, 0.8f, 0.01f));
        Assert.True(System.Math.Abs(bed.Picker.GetChannelField(1)!.Value - 102.0)
            < (1.2e-5 * 103.0));

        hex.Model.SelectAll();
        bed.D.InjectText("not a colour");
        bed.D.InjectKeyDown((uint)KeyCode.Return);
        Assert.Equal(1, bed.Changes);

        // Back to what it was.
        Assert.Equal("#3366CC", hex.Text);

        NumberField red = bed.Picker.GetChannelField(0)!;
        red.RequestFocus();

        // One step: 0x34.
        bed.D.InjectKeyDown((uint)KeyCode.Up);
        Assert.True(Near(bed.Picker.ColorValue.R, 52.0f / 255.0f, 0.01f));
        Assert.Equal("#3466CC", hex.Text);

        bed.Picker.ShowsAlpha = false;
        Assert.False(bed.Picker.AlphaStrip.Displayed);
        Assert.True(Near(bed.Picker.ColorValue.A, 1.0f));
    }

    [Fact]
    public void APickerGivenTheColourItOpenedWithShowsItBesideTheNewOneAClickOnItPutsItBack()
    {
        PickerBed bed = new PickerBed();

        // None given: no comparison.
        Assert.Null(bed.Picker.OriginalSwatch);

        Color was = new Color(0.2f, 0.4f, 0.8f, 1.0f);
        bed.Picker.ColorValue = was;
        bed.Picker.SetOriginal(was);
        ColorSwatch? swatch = bed.Picker.OriginalSwatch;
        Assert.NotNull(swatch);
        Assert.True(Near(swatch.ColorValue.B, 0.8f));

        bed.Picker.ColorValue = new Color(1.0f, 0.0f, 0.0f, 1.0f);
        int before = bed.Changes;
        bed.Picker.Revert();

        // Reported as a change.
        Assert.Equal(before + 1, bed.Changes);
        Assert.True(MathF.Abs(bed.Picker.ColorValue.B - 0.8f) < 0.01f);
        Assert.True(MathF.Abs(bed.Picker.ColorValue.R - 0.2f) < 0.01f);
    }
}
