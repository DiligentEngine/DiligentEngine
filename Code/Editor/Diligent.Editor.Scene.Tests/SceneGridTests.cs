using System.Globalization;
using Diligent.Core;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Editor.Scene.Tests;

/// The scene grid's pure parts: each plane's axes, the spacing for the camera's distance, and how
/// far the grid reaches. And the zoom readout's: the scale bar, the words for a length, and when it
/// shows.
public class SceneGridTests
{
    /// Each plane's axes are unit, at right angles, and turn into its normal.
    [Fact]
    public void EachPlanesAxesAreUnitAtRightAnglesAndTurnIntoItsNormal()
    {
        GridPlane[] planes = [GridPlane.XZ, GridPlane.XY, GridPlane.YZ];
        Float3[] normals = [new Float3(0, 1, 0), new Float3(0, 0, 1), new Float3(1, 0, 0)];
        for (int i = 0; i < 3; i++)
        {
            GridPlaneAxes axes = SceneGrid.AxesOf(planes[i]);
            Assert.True(Near(Length(axes.U), 1.0f));
            Assert.True(Near(Length(axes.V), 1.0f));
            Assert.True(Near(Dot(axes.U, axes.V), 0.0f));

            Float3 n = Cross(axes.U, axes.V);
            Assert.True(Near(n.X, normals[i].X) && Near(n.Y, normals[i].Y)
                && Near(n.Z, normals[i].Z),
                string.Create(CultureInfo.InvariantCulture, $"plane {i}"));
            Assert.True(Near(axes.Normal.X, normals[i].X) && Near(axes.Normal.Y, normals[i].Y)
                && Near(axes.Normal.Z, normals[i].Z));
        }
    }

    /// The spacing steps a decade at a time, blending across each step.
    [Fact]
    public void TheSpacingStepsADecadeAtATimeBlendingAcrossEachStep()
    {
        // 10 m up: metre cells, at the start of their decade.
        GridSpacing s = SceneGrid.SpacingFor(10.0f);
        Assert.True(Near(s.Spacing, 1.0f));
        Assert.True(Near(s.Blend, 0.0f));

        // Half way (in decades) to 100 m: still metres, half blended toward ten.
        s = SceneGrid.SpacingFor(31.6228f);
        Assert.True(Near(s.Spacing, 1.0f));
        Assert.True(Near(s.Blend, 0.5f, 1e-3f));

        // 100 m up: ten metre cells; 1 m up: ten centimetre cells.
        Assert.True(Near(SceneGrid.SpacingFor(100.0f).Spacing, 10.0f, 1e-3f));
        Assert.True(Near(SceneGrid.SpacingFor(1.0f).Spacing, 0.1f));

        // On the plane, or below it: never finer than a centimetre.
        Assert.True(Near(SceneGrid.SpacingFor(0.0f).Spacing, 0.01f));
        Assert.True(Near(SceneGrid.SpacingFor(-5.0f).Spacing, 0.01f));

        // The spacing never shrinks as the camera climbs, and the blend stays within 0..1.
        float last = 0.0f;
        for (float d = 0.05f; d < 5000.0f; d *= 1.3f)
        {
            GridSpacing step = SceneGrid.SpacingFor(d);
            Assert.True((step.Spacing >= last) && (step.Blend >= 0.0f) && (step.Blend <= 1.0f),
                string.Create(CultureInfo.InvariantCulture, $"at {d} m"));
            last = step.Spacing;
        }
    }

    /// It reaches further as the camera climbs, within the far plane.
    [Fact]
    public void ItReachesFurtherAsTheCameraClimbsWithinTheFarPlane()
    {
        Assert.True(Near(SceneGrid.FadeDistance(0.0f), 60.0f));
        Assert.True(SceneGrid.FadeDistance(10.0f) > SceneGrid.FadeDistance(1.0f));
        Assert.True(SceneGrid.FadeDistance(1.0e6f) <= 900.0f);
    }

    /// The bar is the longest round length within its target pixels.
    [Fact]
    public void TheScaleBarIsTheLongestRoundLengthWithinItsTarget()
    {
        // At 60 degrees the view is 2 tan(30) d tall: at 10 m over 1000 px, 1.1547 cm a pixel.
        const float FovY = 1.0471976f;
        float metresPerPixel = 2.0f * 10.0f * System.MathF.Tan(0.5f * FovY) / 1000.0f;
        ScaleBar bar = ZoomReadout.ScaleBarAt(10.0f, FovY, 1000.0f, 120.0f);

        // 120 px is 1.39 m there: the bar is 1 m (2 m would not fit), spanning 86.6 px.
        Assert.True(Near(bar.Metres, 1.0f));
        Assert.True(Near(bar.Pixels, 1.0f / metresPerPixel));
        Assert.True(bar.Pixels <= 120.0f);

        // Steps 1, 2, 5 through the decades as the focus moves out.
        Assert.True(Near(ZoomReadout.ScaleBarAt(20.0f, FovY, 1000.0f).Metres, 2.0f));
        Assert.True(Near(ZoomReadout.ScaleBarAt(40.0f, FovY, 1000.0f).Metres, 5.0f));
        Assert.True(Near(ZoomReadout.ScaleBarAt(100.0f, FovY, 1000.0f).Metres, 10.0f));
        Assert.True(Near(ZoomReadout.ScaleBarAt(0.5f, FovY, 1000.0f).Metres, 0.05f));

        // Every bar fits its target and is more than 0.4 of it (1, 2, 5 steps are at most 2.5
        // apart).
        for (float distance = 0.05f; distance < 5000.0f; distance *= 1.37f)
        {
            ScaleBar b = ZoomReadout.ScaleBarAt(distance, FovY, 900.0f, 120.0f);
            Assert.True(b.Pixels <= (120.0f + 1e-3f), string.Create(
                CultureInfo.InvariantCulture, $"at {distance} m the bar is {b.Pixels} px"));
            Assert.True(b.Pixels >= ((120.0f * 0.4f) - 1e-3f), string.Create(
                CultureInfo.InvariantCulture, $"at {distance} m the bar is {b.Pixels} px"));
        }

        // A degenerate view has no bar.
        Assert.Equal(0.0f, ZoomReadout.ScaleBarAt(0.0f, FovY, 1000.0f).Metres);
        Assert.Equal(0.0f, ZoomReadout.ScaleBarAt(10.0f, FovY, 0.0f).Metres);
    }

    /// A length reads in millimetres, centimetres, metres or kilometres.
    [Fact]
    public void ALengthReadsInTheUnitThatFitsIt()
    {
        Assert.Equal("5 mm", ZoomReadout.FormatMetres(0.005f));
        Assert.Equal("5 cm", ZoomReadout.FormatMetres(0.05f));
        Assert.Equal("50 cm", ZoomReadout.FormatMetres(0.5f));
        Assert.Equal("1 m", ZoomReadout.FormatMetres(1.0f));
        Assert.Equal("2.5 m", ZoomReadout.FormatMetres(2.5f));
        Assert.Equal("12 m", ZoomReadout.FormatMetres(12.4f));
        Assert.Equal("500 m", ZoomReadout.FormatMetres(500.0f));
        Assert.Equal("1.2 km", ZoomReadout.FormatMetres(1200.0f));
        Assert.Equal("2 km", ZoomReadout.FormatMetres(2000.0f));
    }

    /// Shown whole after a zoom, fading once the zoom stops, then gone.
    [Fact]
    public void ShownWholeAfterAZoomThenFadingThenGone()
    {
        ZoomReadout readout = new ZoomReadout();
        Assert.Equal(0.0f, readout.Opacity);

        readout.Zoomed();
        Assert.Equal(1.0f, readout.Opacity);
        readout.Advance(ZoomReadout.HoldSeconds * 0.9f);
        Assert.Equal(1.0f, readout.Opacity);

        // Another notch holds it again from the start.
        readout.Zoomed();
        readout.Advance(ZoomReadout.HoldSeconds * 0.9f);
        Assert.Equal(1.0f, readout.Opacity);

        // Half way through the fade, half there.
        readout.Advance((ZoomReadout.HoldSeconds * 0.1f) + (ZoomReadout.FadeSeconds * 0.5f));
        Assert.True(System.Math.Abs(readout.Opacity - 0.5f) < 0.01f);

        readout.Advance(ZoomReadout.FadeSeconds);
        Assert.Equal(0.0f, readout.Opacity);
    }

    private static bool Near(float a, float b, float tolerance = 1e-4f) =>
        System.Math.Abs(a - b) <= tolerance;
}
