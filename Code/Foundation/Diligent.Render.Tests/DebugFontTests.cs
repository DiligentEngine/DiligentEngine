using System.Collections.Generic;
using Diligent.Core;
using Xunit;

using static Diligent.Core.Math;

namespace Diligent.Render.Tests;

/// The embedded bitmap font.
public sealed class DebugFontTests
{
    [Fact]
    public void TheAtlasIsExactlyItsDeclaredSize()
    {
        List<byte> pixels = [];
        DebugFont.GenerateTextureData(pixels);
        Assert.Equal(DebugFont.TextureWidth * DebugFont.TextureHeight, pixels.Count);
    }

    [Fact]
    public void SpaceIsBlankAndACapitalIsNot()
    {
        List<byte> pixels = [];
        DebugFont.GenerateTextureData(pixels);

        // Space is the first glyph, at the atlas's own origin.
        for (int row = 0; row < DebugFont.CharHeight; row++)
        {
            for (int col = 0; col < DebugFont.CharWidth; col++)
            {
                Assert.Equal(0, pixels[(row * DebugFont.TextureWidth) + col]);
            }
        }

        int lit = 0;
        int index = 'A' - DebugFont.FirstChar;
        int baseX = (index % DebugFont.CharsPerRow) * DebugFont.CharWidth;
        int baseY = (index / DebugFont.CharsPerRow) * DebugFont.CharHeight;
        for (int row = 0; row < DebugFont.CharHeight; row++)
        {
            for (int col = 0; col < DebugFont.CharWidth; col++)
            {
                if (pixels[((baseY + row) * DebugFont.TextureWidth) + baseX + col] != 0)
                {
                    lit++;
                }
            }
        }

        Assert.True(lit > 0);
    }

    [Fact]
    public void EveryPixelIsFullyOnOrFullyOff()
    {
        List<byte> pixels = [];
        DebugFont.GenerateTextureData(pixels);
        foreach (byte pixel in pixels)
        {
            Assert.True((pixel == 0) || (pixel == 255));
        }
    }

    /// The block after the last glyph is what a filled rectangle samples, so it has to be solid
    /// rather than whatever the initial clear left.
    [Fact]
    public void TheSolidBlockIsSolid()
    {
        List<byte> pixels = [];
        DebugFont.GenerateTextureData(pixels);

        Float4 uv = DebugFont.SolidBlockUV;
        int x = (int)(uv.X * DebugFont.TextureWidth);
        int y = (int)(uv.Y * DebugFont.TextureHeight);

        for (int row = 0; row < DebugFont.CharHeight; row++)
        {
            for (int col = 0; col < DebugFont.CharWidth; col++)
            {
                Assert.Equal(255, pixels[((y + row) * DebugFont.TextureWidth) + x + col]);
            }
        }
    }

    [Fact]
    public void ThePrintableRangeMapsAndTheRestDoesNot()
    {
        Assert.True(DebugFont.TryGetCharUV(' ', out Float4 space));
        Assert.Equal(0.0f, space.X);
        Assert.Equal(0.0f, space.Y);

        Assert.True(DebugFont.TryGetCharUV('~', out Float4 tilde));
        Assert.True(tilde.Z <= 1.0f);
        Assert.True(tilde.W <= 1.0f);

        Assert.False(DebugFont.TryGetCharUV('\n', out Float4 control));
        Assert.Equal(new Float4(0, 0, 0, 0), control);
    }

    /// One cell wide and one tall, so a glyph never bleeds into its neighbour.
    [Fact]
    public void ACellIsExactlyOneGlyphAcross()
    {
        Assert.True(DebugFont.TryGetCharUV('A', out Float4 uv));
        float width = (uv.Z - uv.X) * DebugFont.TextureWidth;
        float height = (uv.W - uv.Y) * DebugFont.TextureHeight;
        Assert.True(Abs(width - DebugFont.CharWidth) < 0.001f);
        Assert.True(Abs(height - DebugFont.CharHeight) < 0.001f);
    }

    /// The sixteenth character wraps onto the next row, which is what the atlas's height depends
    /// on.
    [Fact]
    public void TheSeventeenthGlyphStartsTheSecondRow()
    {
        Assert.True(DebugFont.TryGetCharUV((char)(DebugFont.FirstChar + 15), out Float4 last));
        Assert.True(DebugFont.TryGetCharUV((char)(DebugFont.FirstChar + 16), out Float4 wrapped));
        Assert.Equal(0.0f, last.Y);
        Assert.Equal(0.0f, wrapped.X);
        Assert.True(wrapped.Y > 0.0f);
    }
}
