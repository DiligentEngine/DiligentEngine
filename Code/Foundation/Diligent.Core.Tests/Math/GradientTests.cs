using System;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Core.Tests;

/// The gradient: colour stops and alpha stops apart, blended in sRGB values, as light, in OKLab,
/// or held; the ends clamped; no stops white and opaque.
public class GradientTests
{
    private static bool Near(float a, float b, float epsilon = 0.001f) => Abs(a - b) <= epsilon;

    [Fact]
    public void NoStopsIsWhiteAndOpaqueAndOneStopIsItsColourThroughout()
    {
        Color white = EvaluateGradient(
            ReadOnlySpan<GradientColorStop>.Empty,
            ReadOnlySpan<GradientAlphaStop>.Empty,
            GradientInterpolation.Srgb,
            0.5f);
        Assert.True(Near(white.R, 1.0f));
        Assert.True(Near(white.A, 1.0f));

        ReadOnlySpan<GradientColorStop> one =
            [new GradientColorStop(0.3f, new Color(0.2f, 0.4f, 0.6f, 0.1f))];
        Color c = EvaluateGradient(
            one, ReadOnlySpan<GradientAlphaStop>.Empty, GradientInterpolation.Srgb, 0.9f);
        Assert.True(Near(c.B, 0.6f));

        // A colour stop's own alpha is not the gradient's.
        Assert.True(Near(c.A, 1.0f));
    }

    /// sRGB values blend straight, light blends brighter, OKLab keeps both ends' hues in the
    /// middle, and Constant holds.
    [Fact]
    public void EachSpaceBlendsItsOwnWay()
    {
        ReadOnlySpan<GradientColorStop> stops =
        [
            new GradientColorStop(0.0f, new Color(1.0f, 0.0f, 0.0f)),
            new GradientColorStop(1.0f, new Color(0.0f, 0.0f, 1.0f)),
        ];
        ReadOnlySpan<GradientAlphaStop> noAlphas = ReadOnlySpan<GradientAlphaStop>.Empty;

        Color srgb = EvaluateGradient(stops, noAlphas, GradientInterpolation.Srgb, 0.5f);
        Assert.True(Near(srgb.R, 0.5f));
        Assert.True(Near(srgb.B, 0.5f));

        Color light = EvaluateGradient(stops, noAlphas, GradientInterpolation.LinearLight, 0.5f);
        Assert.True(Near(light.R, LinearToSrgb(0.5f)));   // half the light, encoded
        Assert.True(light.R > srgb.R);

        Color oklab = EvaluateGradient(stops, noAlphas, GradientInterpolation.OkLab, 0.5f);
        Assert.True(oklab.R > 0.0f);
        Assert.True(oklab.B > 0.0f);
        Assert.False(Near(oklab.R, srgb.R, 0.01f));

        Color end = EvaluateGradient(stops, noAlphas, GradientInterpolation.OkLab, 1.0f);
        Assert.True(Near(end.B, 1.0f));   // an end is its stop exactly
        Assert.True(Near(end.R, 0.0f));

        // A colour in gamut goes into OKLab and back unchanged, which a clamped end cannot show.
        ReadOnlySpan<GradientColorStop> same =
        [
            new GradientColorStop(0.0f, new Color(0.2f, 0.5f, 0.7f)),
            new GradientColorStop(1.0f, new Color(0.2f, 0.5f, 0.7f)),
        ];
        Color through = EvaluateGradient(same, noAlphas, GradientInterpolation.OkLab, 0.5f);
        Assert.True(Near(through.R, 0.2f) && Near(through.G, 0.5f) && Near(through.B, 0.7f));

        Assert.True(Near(
            EvaluateGradient(stops, noAlphas, GradientInterpolation.Constant, 0.99f).R, 1.0f));

        // Clamped before.
        Assert.True(Near(
            EvaluateGradient(stops, noAlphas, GradientInterpolation.Srgb, -1.0f).R, 1.0f));
    }

    [Fact]
    public void AlphaStopsAreApartFromTheColoursStraightBetweenAndHeldUnderConstant()
    {
        ReadOnlySpan<GradientColorStop> colors =
            [new GradientColorStop(0.0f, new Color(1.0f, 1.0f, 1.0f))];
        ReadOnlySpan<GradientAlphaStop> alphas =
        [
            new GradientAlphaStop(0.0f, 1.0f),
            new GradientAlphaStop(0.5f, 1.0f),
            new GradientAlphaStop(1.0f, 0.0f),
        ];

        Assert.True(Near(
            EvaluateGradient(colors, alphas, GradientInterpolation.Srgb, 0.25f).A, 1.0f));
        Assert.True(Near(
            EvaluateGradient(colors, alphas, GradientInterpolation.Srgb, 0.75f).A, 0.5f));
        Assert.True(Near(
            EvaluateGradient(colors, alphas, GradientInterpolation.Constant, 0.75f).A, 1.0f));
        Assert.True(Near(
            EvaluateGradient(colors, alphas, GradientInterpolation.LinearLight, 2.0f).A, 0.0f));
    }
}
