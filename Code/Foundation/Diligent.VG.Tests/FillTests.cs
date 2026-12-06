using Diligent.Core;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.VG.Tests;

/// How a shape is coloured: the stop ramp, the gradient parameters, and the spread methods.
public class FillTests
{
    private static readonly Rectangle UnitBounds = new Rectangle(0, 0, 1, 1);

    private static bool Near(float a, float b, float epsilon = 0.001f) => Abs(a - b) <= epsilon;

    private static bool NearColor(Color a, Color b, float epsilon = 0.001f) =>
        Near(a.R, b.R, epsilon) && Near(a.G, b.G, epsilon) && Near(a.B, b.B, epsilon)
        && Near(a.A, b.A, epsilon);

    [Fact]
    public void ASolidFillIsOneColourEverywhere()
    {
        VGSolidFill fill = new VGSolidFill(Color.Red);
        Assert.Equal(Color.Red, fill.BaseColor);
        Assert.Equal(Color.Red, fill.GetColorAt(new Float2(0, 0), UnitBounds));
        Assert.Equal(Color.Red, fill.GetColorAt(new Float2(100, -50), UnitBounds));
        Assert.False(fill.RequiresInterpolation, "nothing varies, so nothing is evaluated");
    }

    /// A solid answers the gradient questions with defaults rather than having to implement them,
    /// which is the point of the interface's defaults.
    [Fact]
    public void ASolidAnswersTheGradientQuestionsWithDefaults()
    {
        IVGFill fill = new VGSolidFill(Color.Green);
        Assert.Equal(VGGradientKind.Solid, fill.GradientKind);
        Assert.Equal(0.0f, fill.GetParameterAt(new Float2(9, 9), UnitBounds));
        Assert.Equal(Color.Green, fill.SampleRamp(0.7f)); // the ramp of a solid is itself
        Assert.Equal(VGGradientSpread.Pad, fill.Spread);
        Assert.Equal(Float2.Zero, fill.GradientCoord(new Float2(9, 9), UnitBounds));
    }

    [Fact]
    public void ThePresetSolidsAreTheColoursTheyName()
    {
        (VGSolidFill Fill, Color Expected)[] presets =
        [
            (VGSolidFill.White(), Color.White),
            (VGSolidFill.Black(), Color.Black),
            (VGSolidFill.Red(), Color.Red),
            (VGSolidFill.Green(), Color.Green),
            (VGSolidFill.Blue(), Color.Blue),
            (VGSolidFill.Transparent(), Color.Transparent),
        ];

        foreach ((VGSolidFill fill, Color expected) in presets)
        {
            Assert.Equal(expected, fill.BaseColor);
        }
    }

    // ---- stop interpolation ----

    [Fact]
    public void StopsInterpolateBetweenTheirNeighbours()
    {
        GradientStop[] stops =
            [new GradientStop(0.0f, Color.Red), new GradientStop(1.0f, Color.Blue)];

        Assert.Equal(Color.Red, ColorUtils.InterpolateStops(stops, 0.0f));
        Assert.Equal(Color.Blue, ColorUtils.InterpolateStops(stops, 1.0f));

        Color middle = ColorUtils.InterpolateStops(stops, 0.5f);
        Assert.True(NearColor(middle, new Color(0.5f, 0.0f, 0.5f, 1.0f)));
    }

    /// Outside the first and last stop the ends hold, which is what makes a ramp that does not
    /// span the whole range still usable.
    [Fact]
    public void TheEndStopsHoldOutsideTheirRange()
    {
        GradientStop[] stops =
            [new GradientStop(0.25f, Color.Red), new GradientStop(0.75f, Color.Blue)];

        Assert.Equal(Color.Red, ColorUtils.InterpolateStops(stops, 0.0f));
        Assert.Equal(Color.Red, ColorUtils.InterpolateStops(stops, 0.1f));
        Assert.Equal(Color.Blue, ColorUtils.InterpolateStops(stops, 0.9f));
        Assert.Equal(Color.Blue, ColorUtils.InterpolateStops(stops, 1.0f));

        // And the halfway point of the ramp is the halfway point BETWEEN the stops, not of the
        // parameter range.
        Assert.True(NearColor(ColorUtils.InterpolateStops(stops, 0.5f),
            new Color(0.5f, 0, 0.5f, 1)));
    }

    /// Degenerate ramps are answered rather than faulted: these come out of importers, where a
    /// visible wrong colour is diagnosable and a crash is not.
    [Fact]
    public void ADegenerateRampStillAnswers()
    {
        Assert.Equal(Color.White, ColorUtils.InterpolateStops(default, 0.5f)); // no stops at all

        GradientStop[] single = [new GradientStop(0.5f, Color.Green)];
        Assert.Equal(Color.Green, ColorUtils.InterpolateStops(single, 0.0f));
        Assert.Equal(Color.Green, ColorUtils.InterpolateStops(single, 1.0f));
    }

    /// Two stops at the SAME offset are a hard edge, which is how a ramp states a colour band.
    /// Dividing by that zero range would be a NaN across the whole span.
    [Fact]
    public void TwoStopsAtOneOffsetAreAHardEdge()
    {
        GradientStop[] stops =
        [
            new GradientStop(0.0f, Color.Red), new GradientStop(0.5f, Color.Red),
            new GradientStop(0.5f, Color.Blue), new GradientStop(1.0f, Color.Blue),
        ];

        Assert.Equal(Color.Red, ColorUtils.InterpolateStops(stops, 0.25f));
        Assert.Equal(Color.Blue, ColorUtils.InterpolateStops(stops, 0.75f));

        Color atTheEdge = ColorUtils.InterpolateStops(stops, 0.5f);
        Assert.True((atTheEdge == Color.Red) || (atTheEdge == Color.Blue),
            "one side or the other");
    }

    // ---- spread ----

    [Fact]
    public void PadClampsAndRepeatWraps()
    {
        Assert.Equal(0.0f, ColorUtils.ApplyGradientSpread(-0.5f, VGGradientSpread.Pad));
        Assert.Equal(1.0f, ColorUtils.ApplyGradientSpread(1.5f, VGGradientSpread.Pad));
        Assert.Equal(0.3f, ColorUtils.ApplyGradientSpread(0.3f, VGGradientSpread.Pad));

        Assert.True(Near(ColorUtils.ApplyGradientSpread(1.25f, VGGradientSpread.Repeat), 0.25f));
        Assert.True(Near(ColorUtils.ApplyGradientSpread(2.75f, VGGradientSpread.Repeat), 0.75f));

        // A negative wraps forward rather than mirroring, which is what the sampler does.
        Assert.True(Near(ColorUtils.ApplyGradientSpread(-0.25f, VGGradientSpread.Repeat), 0.75f));
    }

    /// Reflect mirrors on every other period, so a ramp run back to back is continuous rather than
    /// snapping at the seam.
    [Fact]
    public void ReflectMirrorsOnAlternatePeriods()
    {
        Assert.True(Near(ColorUtils.ApplyGradientSpread(0.25f, VGGradientSpread.Reflect), 0.25f));
        Assert.True(Near(ColorUtils.ApplyGradientSpread(1.25f, VGGradientSpread.Reflect), 0.75f));
        Assert.True(Near(ColorUtils.ApplyGradientSpread(2.25f, VGGradientSpread.Reflect), 0.25f));
        Assert.True(Near(ColorUtils.ApplyGradientSpread(-0.25f, VGGradientSpread.Reflect),
            0.25f));

        // Continuous across the seam: approaching one from either side gives the same value.
        Assert.True(Near(ColorUtils.ApplyGradientSpread(0.99f, VGGradientSpread.Reflect),
            ColorUtils.ApplyGradientSpread(1.01f, VGGradientSpread.Reflect), 0.03f));
    }

    // ---- linear ----

    [Fact]
    public void ALinearParameterIsTheProjectionOntoItsLine()
    {
        VGLinearGradientFill fill = new VGLinearGradientFill(new Float2(0, 0),
            new Float2(10, 0));
        fill.AddStop(0.0f, Color.Red);
        fill.AddStop(1.0f, Color.Blue);

        Assert.True(Near(fill.GetParameterAt(new Float2(0, 0), UnitBounds), 0.0f));
        Assert.True(Near(fill.GetParameterAt(new Float2(5, 0), UnitBounds), 0.5f));
        Assert.True(Near(fill.GetParameterAt(new Float2(10, 0), UnitBounds), 1.0f));

        // Off axis projects onto the line, so a point beside the midpoint is still a half.
        Assert.True(Near(fill.GetParameterAt(new Float2(5, 99), UnitBounds), 0.5f));

        // And past the end it keeps going, which is what the spread is then applied to.
        Assert.True(Near(fill.GetParameterAt(new Float2(20, 0), UnitBounds), 2.0f));

        Assert.Equal(VGGradientKind.Linear, fill.GradientKind);
        Assert.True(fill.RequiresInterpolation);
        Assert.Equal(Color.Red, fill.BaseColor); // the first stop
    }

    /// A gradient whose endpoints coincide has no direction, so it is one colour rather than a
    /// division by zero.
    [Fact]
    public void ADegenerateLinearIsOneColour()
    {
        VGLinearGradientFill fill = new VGLinearGradientFill(new Float2(4, 4), new Float2(4, 4));
        fill.AddStop(0.0f, Color.Red);
        fill.AddStop(1.0f, Color.Blue);

        Assert.Equal(0.0f, fill.GetParameterAt(new Float2(99, 99), UnitBounds));
        Assert.Equal(Color.Red, fill.GetColorAt(new Float2(99, 99), UnitBounds));
    }

    /// The spread is applied on the way to a colour, so a repeating gradient tiles.
    [Fact]
    public void ALinearAppliesItsSpread()
    {
        VGLinearGradientFill fill = new VGLinearGradientFill(new Float2(0, 0),
            new Float2(10, 0));
        fill.AddStop(0.0f, Color.Red);
        fill.AddStop(1.0f, Color.Blue);

        Assert.Equal(Color.Blue, fill.GetColorAt(new Float2(20, 0), UnitBounds));

        fill.Spread = VGGradientSpread.Repeat;
        Assert.True(NearColor(fill.GetColorAt(new Float2(15, 0), UnitBounds),
            new Color(0.5f, 0, 0.5f, 1)), "one and a half tiles back to the middle");
    }

    [Fact]
    public void AGradientWithNoStopsIsWhite()
    {
        VGLinearGradientFill fill = new VGLinearGradientFill(new Float2(0, 0), new Float2(1, 0));
        Assert.Equal(Color.White, fill.BaseColor);
        Assert.Equal(Color.White, fill.GetColorAt(new Float2(0.5f, 0), UnitBounds));
    }

    // ---- radial ----

    [Fact]
    public void ARadialParameterIsDistanceOverRadius()
    {
        VGRadialGradientFill fill = new VGRadialGradientFill(new Float2(10, 10), 5.0f);
        fill.AddStop(0.0f, Color.Red);
        fill.AddStop(1.0f, Color.Blue);

        Assert.True(Near(fill.GetParameterAt(new Float2(10, 10), UnitBounds), 0.0f));
        Assert.True(Near(fill.GetParameterAt(new Float2(15, 10), UnitBounds), 1.0f));
        Assert.True(Near(fill.GetParameterAt(new Float2(10, 12.5f), UnitBounds), 0.5f));

        // Symmetric in every direction, which is what makes it radial.
        Assert.True(Near(fill.GetParameterAt(new Float2(5, 10), UnitBounds), 1.0f));

        Assert.Equal(VGGradientKind.Radial, fill.GradientKind);
    }

    /// The coordinate handed to the shader is the offset over the radius. The shader takes its
    /// LENGTH, so the two have to agree with the CPU parameter.
    [Fact]
    public void TheRadialCoordinateLengthIsTheParameter()
    {
        VGRadialGradientFill fill = new VGRadialGradientFill(new Float2(10, 10), 5.0f);

        Float2[] points =
            [new Float2(15, 10), new Float2(10, 15), new Float2(13, 14), new Float2(7, 8)];

        foreach (Float2 point in points)
        {
            Float2 coord = fill.GradientCoord(point, UnitBounds);
            Assert.True(Near(Length(coord), fill.GetParameterAt(point, UnitBounds)),
                "the shader's length must be the CPU's parameter");
        }
    }

    /// A zero radius is one colour rather than a division by zero, and the coordinate falls back
    /// to a radius of one so the shader still gets something finite.
    [Fact]
    public void ADegenerateRadialIsOneColour()
    {
        VGRadialGradientFill fill = new VGRadialGradientFill(new Float2(0, 0), 0.0f);
        fill.AddStop(0.0f, Color.Red);
        fill.AddStop(1.0f, Color.Blue);

        Assert.Equal(0.0f, fill.GetParameterAt(new Float2(9, 9), UnitBounds));
        Assert.Equal(Color.Red, fill.GetColorAt(new Float2(9, 9), UnitBounds));
        Assert.Equal(new Float2(3, 4), fill.GradientCoord(new Float2(3, 4), UnitBounds));
    }

    // ---- conic ----

    [Fact]
    public void AConicParameterIsTheAngleOverAFullTurn()
    {
        VGConicGradientFill fill = new VGConicGradientFill(new Float2(0, 0));

        Assert.True(Near(fill.GetParameterAt(new Float2(1, 0), UnitBounds), 0.0f));
        Assert.True(Near(fill.GetParameterAt(new Float2(0, 1), UnitBounds), 0.25f));
        Assert.True(Near(fill.GetParameterAt(new Float2(-1, 0), UnitBounds), 0.5f));
        Assert.True(Near(fill.GetParameterAt(new Float2(0, -1), UnitBounds), 0.75f));

        Assert.Equal(VGGradientKind.Conic, fill.GradientKind);
    }

    /// The start angle rotates where the ramp begins, and the parameter stays inside one turn
    /// whichever way that pushes it.
    [Fact]
    public void TheStartAngleRotatesTheRamp()
    {
        VGConicGradientFill fill = new VGConicGradientFill(new Float2(0, 0), HalfPi);

        Assert.True(Near(fill.GetParameterAt(new Float2(0, 1), UnitBounds), 0.0f),
            "the start angle");
        Assert.True(Near(fill.GetParameterAt(new Float2(-1, 0), UnitBounds), 0.25f));

        // A point BEFORE the start wraps forward rather than going negative.
        Assert.True(Near(fill.GetParameterAt(new Float2(1, 0), UnitBounds), 0.75f));
    }

    /// The coordinate handed to the shader is rotated back by the start angle, so the shader's own
    /// angle measurement starts where the fill says it does.
    [Fact]
    public void TheConicCoordinateAngleIsTheParameter()
    {
        VGConicGradientFill fill = new VGConicGradientFill(new Float2(2, 3), 0.7f);

        Float2[] points =
            [new Float2(5, 3), new Float2(2, 8), new Float2(0, 1), new Float2(4, 6)];

        foreach (Float2 point in points)
        {
            Float2 coord = fill.GradientCoord(point, UnitBounds);
            float angle = Atan2(coord.Y, coord.X);
            while (angle < 0.0f)
            {
                angle += TwoPi;
            }

            Assert.True(Near(angle / TwoPi, fill.GetParameterAt(point, UnitBounds)),
                "the shader's angle must be the CPU's parameter");
        }
    }
}
