using System;
using Diligent.Imaging;
using Xunit;

namespace Diligent.Fonts.Tests;

/// Turning an atlas's coverage into an uploadable image.
public class FontAtlasTextureTests
{
    [Fact]
    public void CoverageBecomesWhiteWithAlpha()
    {
        CoverageAtlas atlas = new CoverageAtlas(2, 2, [0, 64, 128, 255]);

        OwnedImageData? image = FontAtlasTexture.ExpandR8ToRGBA8(atlas);
        Assert.NotNull(image);

        Assert.Equal(2u, image.Width);
        Assert.Equal(2u, image.Height);
        Assert.Equal(PixelFormat.RGBA8, image.Format);

        ReadOnlySpan<byte> pixels = image.PixelData;
        Assert.Equal(16, pixels.Length);
        for (int i = 0; i < 4; i++)
        {
            // White, so a draw can tint it any colour.
            Assert.Equal(255, pixels[(i * 4) + 0]);
            Assert.Equal(255, pixels[(i * 4) + 1]);
            Assert.Equal(255, pixels[(i * 4) + 2]);
        }

        Assert.Equal(0, pixels[3]);
        Assert.Equal(64, pixels[7]);
        Assert.Equal(128, pixels[11]);
        Assert.Equal(255, pixels[15]);
    }

    /// Nothing to expand answers null rather than an empty image, so a caller cannot upload a
    /// texture that has no glyphs in it and wonder why the text is invisible.
    [Fact]
    public void AnAtlasWithNoPixelsExpandsToNothing()
    {
        Assert.Null(FontAtlasTexture.ExpandR8ToRGBA8(null));

        CoverageAtlas zeroSized = new CoverageAtlas(0, 0, [0]);
        Assert.Null(FontAtlasTexture.ExpandR8ToRGBA8(zeroSized));
    }

    /// A buffer SHORTER than the dimensions claim is a half built atlas, and reading past its end
    /// would be the kind of corruption that shows up somewhere else entirely.
    [Fact]
    public void AShortBufferIsRefusedRatherThanOverrun()
    {
        CoverageAtlas truncated = new CoverageAtlas(4, 4, [1, 2, 3]);
        Assert.Null(FontAtlasTexture.ExpandR8ToRGBA8(truncated));
    }
}
