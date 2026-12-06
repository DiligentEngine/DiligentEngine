using Diligent.Core;
using Xunit;

namespace Diligent.VG.Tests;

/// The geometry and stroke style descriptors.
public class StyleTests
{
    [Fact]
    public void AStrokeDefaultsToAHairlineMiter()
    {
        StrokeStyle style = new StrokeStyle();
        Assert.Equal(1.0f, style.Width);
        Assert.Equal(VGLineCap.Butt, style.Cap);
        Assert.Equal(VGLineJoin.Miter, style.Join);
        Assert.Equal(4.0f, style.MiterLimit); // past which a miter becomes a bevel
        Assert.Equal(0.0f, style.DashOffset);
    }

    [Fact]
    public void AStrokeCanBeStatedByWidthAlone()
    {
        StrokeStyle style = new StrokeStyle(6.0f);
        Assert.Equal(6.0f, style.Width);
        Assert.Equal(VGLineCap.Butt, style.Cap); // and the rest keep their defaults
        Assert.Equal(4.0f, style.MiterLimit);

        StrokeStyle full = new StrokeStyle(2.0f, VGLineCap.Round, VGLineJoin.Bevel, 8.0f);
        Assert.Equal(VGLineCap.Round, full.Cap);
        Assert.Equal(VGLineJoin.Bevel, full.Join);
        Assert.Equal(8.0f, full.MiterLimit);
    }

    [Fact]
    public void CornerRadiiReportUniformAndZero()
    {
        CornerRadii none = default;
        Assert.True(none.IsZero);
        Assert.True(none.IsUniform, "all zero is all the same");

        CornerRadii uniform = new CornerRadii(4.0f);
        Assert.True(uniform.IsUniform);
        Assert.False(uniform.IsZero);
        Assert.Equal(4.0f, uniform.TopLeft);
        Assert.Equal(4.0f, uniform.BottomLeft);

        // Clockwise from the top left, which is the order everything states them in.
        CornerRadii varied = new CornerRadii(1.0f, 2.0f, 3.0f, 4.0f);
        Assert.False(varied.IsUniform);
        Assert.False(varied.IsZero);
        Assert.Equal(1.0f, varied.TopLeft);
        Assert.Equal(2.0f, varied.TopRight);
        Assert.Equal(3.0f, varied.BottomRight);
        Assert.Equal(4.0f, varied.BottomLeft);
    }

    /// One non zero corner is enough to make it not uniform, which is what decides whether the
    /// shape builder takes its fast path.
    [Fact]
    public void OneDifferentCornerBreaksUniformity()
    {
        CornerRadii almost = new CornerRadii(4.0f, 4.0f, 4.0f, 2.0f);
        Assert.False(almost.IsUniform);
        Assert.False(new CornerRadii(0, 0, 0, 1.0f).IsZero);
    }

    /// The radii, widths and colours are compared as UI properties, which is what the equality is
    /// for: a new value against the old one, to decide whether anything has to be redrawn.
    [Fact]
    public void TheBoxDescriptorsCompareByValue()
    {
        Assert.Equal(new CornerRadii(1, 2, 3, 4), new CornerRadii(1, 2, 3, 4));
        Assert.NotEqual(new CornerRadii(1, 2, 3, 4), new CornerRadii(1, 2, 3, 5));
        Assert.Equal(new CornerRadii(1, 2, 3, 4).GetHashCode(),
            new CornerRadii(1, 2, 3, 4).GetHashCode());

        Assert.Equal(new BorderWidths(2.0f), new BorderWidths(2, 2, 2, 2));
        Assert.True(new BorderWidths(2.0f) == new BorderWidths(2, 2, 2, 2));
        Assert.True(new BorderWidths(2.0f) != new BorderWidths(2, 2, 2, 3));
        Assert.True(default(BorderWidths).IsZero);
        Assert.False(new BorderWidths(0, 0, 0, 1).IsZero);

        Assert.Equal(new BorderColors(Color.Red), new BorderColors(Color.Red, Color.Red,
            Color.Red, Color.Red));
        Assert.True(new BorderColors(Color.Red).IsUniform);
        Assert.False(new BorderColors(Color.Red, Color.Blue, Color.Red, Color.Red).IsUniform);
        Assert.True(default(BorderColors).IsTransparent);
        Assert.False(new BorderColors(Color.Red).IsTransparent);
    }

    /// Clockwise from the TOP for a border, as CSS states them, where the radii start at the top
    /// left. Getting the two orders confused rotates a box's borders by one side.
    [Fact]
    public void BordersAreStatedClockwiseFromTheTop()
    {
        BorderWidths widths = new BorderWidths(1, 2, 3, 4);
        Assert.Equal(1.0f, widths.Top);
        Assert.Equal(2.0f, widths.Right);
        Assert.Equal(3.0f, widths.Bottom);
        Assert.Equal(4.0f, widths.Left);

        BorderColors colors = new BorderColors(Color.Red, Color.Green, Color.Blue,
            Color.White);
        Assert.Equal(Color.Red, colors.Top);
        Assert.Equal(Color.Green, colors.Right);
        Assert.Equal(Color.Blue, colors.Bottom);
        Assert.Equal(Color.White, colors.Left);
    }

    /// A gradient stop defaults to white rather than to transparent black, so a stop list built
    /// by offset alone draws something visible.
    [Fact]
    public void AGradientStopDefaultsToWhite()
    {
        GradientStop stop = new GradientStop();
        Assert.Equal(0.0f, stop.Offset);
        Assert.Equal(Color.White, stop.Color);

        GradientStop stated = new GradientStop(0.5f, Color.Red);
        Assert.Equal(0.5f, stated.Offset);
        Assert.Equal(Color.Red, stated.Color);
    }
}
