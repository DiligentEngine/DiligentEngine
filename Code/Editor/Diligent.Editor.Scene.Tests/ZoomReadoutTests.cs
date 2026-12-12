using Xunit;

namespace Diligent.Editor.Scene.Tests;

/// The zoom readout's pure parts: the scale bar's round length and its pixels at the focus, the
/// words for a length, and when the readout shows (held, then fading).
public class ZoomReadoutTests
{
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
            Assert.True(b.Pixels <= (120.0f + 1e-3f),
                $"at {distance} m the bar is {b.Pixels} px");
            Assert.True(b.Pixels >= ((120.0f * 0.4f) - 1e-3f),
                $"at {distance} m the bar is {b.Pixels} px");
        }

        // A degenerate view has no bar.
        Assert.Equal(0.0f, ZoomReadout.ScaleBarAt(0.0f, FovY, 1000.0f).Metres);
        Assert.Equal(0.0f, ZoomReadout.ScaleBarAt(10.0f, FovY, 0.0f).Metres);
    }

    /// A length reads in millimetres, centimetres, metres or kilometres.
    [Fact]
    public void ALengthReadsInTheUnitThatFitsIt()
    {
        static void Check(float metres, string expected)
        {
            string text = ZoomReadout.FormatMetres(metres);
            Assert.True(text == expected, $"{metres} m read as '{text}', not '{expected}'");
        }

        Check(0.005f, "5 mm");
        Check(0.05f, "5 cm");
        Check(0.5f, "50 cm");
        Check(1.0f, "1 m");
        Check(2.5f, "2.5 m");
        Check(12.4f, "12 m");
        Check(500.0f, "500 m");
        Check(1200.0f, "1.2 km");
        Check(2000.0f, "2 km");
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
        System.Math.Abs(a - b) <= (tolerance * System.Math.Max(1.0f, System.Math.Abs(b)));
}
