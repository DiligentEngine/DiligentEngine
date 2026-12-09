using System;
using Diligent.Core;
using Diligent.Imaging;
using Diligent.VG;
using Xunit;

namespace Diligent.GUI.Tests;

/// The image drawable, which is image content: an Image widget's picture, or an icon. A node's own
/// look is its box. Its tint state, its intrinsic size and the geometry it draws, with no GPU: a
/// VGContext tessellates into a CPU vertex batch.
///
/// All three of the Beef's ImageDrawableTests cases.
public class ImageDrawableTests
{
    private static bool Near(float a, float b, float epsilon = 1.2e-5f) =>
        MathF.Abs(a - b) < epsilon * (1.0f + MathF.Max(MathF.Abs(a), MathF.Abs(b)));

    /// A tiny 2 by 2 RGBA image, owning its pixels.
    private static OwnedImageData MakeImage()
    {
        byte[] pixels =
        [
            255, 0, 0, 255,
            0, 255, 0, 255,
            0, 0, 255, 255,
            255, 255, 255, 255,
        ];

        return new OwnedImageData(2, 2, PixelFormat.RGBA8, pixels);
    }

    [Fact]
    public void ItsTintColourAndAlpha()
    {
        ImageDrawable d = new ImageDrawable();

        // White: drawn as it is.
        Assert.True(Near(d.Color.R, 1.0f));

        d.Color = Color.Blue;
        Assert.True(Near(d.Color.B, 1.0f));

        d.Alpha = 0.5f;
        Assert.True(Near(d.Alpha, 0.5f));
        Assert.True(Near(d.Color.A, 0.5f));
    }

    [Fact]
    public void NoImageHasNoIntrinsicSizeAndDrawsNothing()
    {
        ImageDrawable d = new ImageDrawable();
        Assert.False(d.IntrinsicSize.HasValue);

        VGContext ctx = new VGContext();
        DrawContext dc = new DrawContext(ctx);
        d.Draw(dc, new Rect(0.0f, 0.0f, 10.0f, 10.0f));
        Assert.Empty(ctx.GetBatch().Vertices);
    }

    [Fact]
    public void AnImagesIntrinsicSizeAndTheGeometryItDraws()
    {
        OwnedImageData img = MakeImage();
        ImageDrawable d = new ImageDrawable(img);

        Assert.True(d.IntrinsicSize.HasValue);
        Assert.True(Near(d.IntrinsicSize!.Value.X, 2.0f));
        Assert.True(Near(d.IntrinsicSize.Value.Y, 2.0f));

        VGContext ctx = new VGContext();
        DrawContext dc = new DrawContext(ctx);
        d.Draw(dc, new Rect(0.0f, 0.0f, 32.0f, 32.0f));
        Assert.NotEmpty(ctx.GetBatch().Vertices);
    }

    /// Not the Beef's. ImageDrawable carries its OWN Tint beside the base's Color, and only Tint
    /// reaches what it draws; the Beef's three cases never touch it, so this pins which is which
    /// before a widget starts relying on one of them.
    [Fact]
    public void ItsOwnTintIsBesideTheBasesColour()
    {
        OwnedImageData img = MakeImage();
        ImageDrawable d = new ImageDrawable(img, Color.Red);

        // The constructor sets the tint; the base's colour stays white.
        Assert.Equal(Color.Red, d.Tint);
        Assert.Equal(Color.White, d.Color);

        d.Color = Color.Blue;
        Assert.Equal(Color.Red, d.Tint);

        // DrawTinted multiplies the tint by what it is given, so a black tint draws nothing of the
        // image's colour and still draws its geometry.
        VGContext ctx = new VGContext();
        DrawContext dc = new DrawContext(ctx);
        d.DrawTinted(dc, new Rect(0.0f, 0.0f, 32.0f, 32.0f), Color.White);
        Assert.NotEmpty(ctx.GetBatch().Vertices);
    }
}
