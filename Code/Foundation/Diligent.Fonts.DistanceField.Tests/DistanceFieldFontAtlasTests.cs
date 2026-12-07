using System.Collections.Generic;
using Xunit;

namespace Diligent.Fonts.DistanceField.Tests;

/// The runtime half: reading a distance field atlas back, with no baker in sight.
public class DistanceFieldFontAtlasTests
{
    /// The mode is what the draw path branches on to pick the distance-field shader rather than
    /// sampling coverage directly.
    [Fact]
    public void TheModeIsDistanceField()
    {
        DistanceFieldFontAtlas atlas = new DistanceFieldFontAtlas();
        Assert.Equal(AtlasMode.DistanceField, atlas.Mode);
    }

    /// The default range is not zero: a shader divides by it, and a fresh atlas that reported zero
    /// would produce a division by zero rather than an obvious mistake.
    [Fact]
    public void ThePixelRangeDefaultsToFourAndIsSettable()
    {
        DistanceFieldFontAtlas atlas = new DistanceFieldFontAtlas();
        Assert.Equal(4.0f, atlas.DistanceFieldRange);

        atlas.SetPixelRange(8.0f);
        Assert.Equal(8.0f, atlas.DistanceFieldRange);
    }

    [Fact]
    public void RegionsGoInAndComeBackOut()
    {
        DistanceFieldFontAtlas atlas = MakeAtlas(16);

        atlas.SetRegion(Cp('A'), new AtlasRegion(2, 3, 8, 10, 1.0f, -2.0f, 9.0f));

        Assert.True(atlas.Contains(Cp('A')));
        Assert.False(atlas.Contains(Cp('B')), "and nothing that was not set");

        Assert.True(atlas.TryGetRegion(Cp('A'), out AtlasRegion region));
        Assert.Equal(2, region.X);
        Assert.Equal(3, region.Y);
        Assert.Equal(8, region.Width);
        Assert.Equal(10, region.Height);
        Assert.Equal(9.0f, region.AdvanceX);

        Assert.False(atlas.TryGetRegion(Cp('B'), out AtlasRegion missing));
        Assert.True(missing.Width == 0, "and a miss leaves nothing behind");
    }

    /// The quad is placed at the cursor plus the glyph's offsets, and its texture coordinates come
    /// from the region over the atlas size.
    [Fact]
    public void AQuadStepsTheCursorAndNamesTexels()
    {
        DistanceFieldFontAtlas atlas = MakeAtlas(64);

        atlas.SetRegion(Cp('X'), new AtlasRegion(4, 4, 10, 12, 1.0f, -10.0f, 11.0f));

        float cursorX = 10.0f;
        Assert.True(atlas.GetGlyphQuad(Cp('X'), ref cursorX, 20.0f, out GlyphQuad quad));

        Assert.True(cursorX == 21.0f, "the cursor stepped by the advance");
        Assert.True(quad.X0 == 11.0f, "cursor plus the horizontal offset");
        Assert.True(quad.Y0 == 10.0f, "the baseline plus the vertical offset, which is negative");
        Assert.True(quad.X1 == 21.0f, "and the far corner is the width away");
        Assert.Equal(22.0f, quad.Y1);

        // No oversampling division here, unlike a coverage atlas: a field is one texel per pixel
        // of the cell, so the texture coordinates are the region straight over the size.
        Assert.Equal(4.0f / 64.0f, quad.U0);
        Assert.Equal(4.0f / 64.0f, quad.V0);
        Assert.Equal(14.0f / 64.0f, quad.U1);
        Assert.Equal(16.0f / 64.0f, quad.V1);
    }

    /// Placing at a point rather than walking a cursor gives the same quad and moves nothing.
    [Fact]
    public void PlacingAtAPointLeavesTheCursorAlone()
    {
        DistanceFieldFontAtlas atlas = MakeAtlas(64);

        atlas.SetRegion(Cp('X'), new AtlasRegion(4, 4, 10, 12, 1.0f, -10.0f, 11.0f));

        float cursorX = 10.0f;
        Assert.True(atlas.GetGlyphQuad(Cp('X'), ref cursorX, 20.0f, out GlyphQuad walked));
        Assert.True(atlas.GetGlyphQuadAt(Cp('X'), 10.0f, 20.0f, out GlyphQuad placed));

        Assert.Equal(walked.X0, placed.X0);
        Assert.Equal(walked.Y0, placed.Y0);
        Assert.Equal(walked.U0, placed.U0);
        Assert.Equal(walked.V1, placed.V1);
    }

    /// Whitespace advances and draws nothing. Without the advance, cursor-walking draw paths
    /// render "hello world" as "helloworld".
    [Fact]
    public void AnAdvanceOnlyRegionStepsTheCursorWithoutAQuad()
    {
        DistanceFieldFontAtlas atlas = MakeAtlas(64);

        atlas.SetRegion(Cp(' '), new AtlasRegion(0, 0, 0, 0, 0, 0, 13.0f));

        float cursorX = 10.0f;
        Assert.False(atlas.GetGlyphQuad(Cp(' '), ref cursorX, 20.0f, out GlyphQuad quad));
        Assert.True(cursorX == 23.0f, "advanced despite drawing nothing");

        Assert.False(atlas.GetGlyphQuadAt(Cp(' '), 10.0f, 20.0f, out GlyphQuad placed));
    }

    /// A codepoint that was never baked refuses without moving the cursor, so a missing glyph
    /// leaves a gap rather than silently shifting the rest of the line.
    [Fact]
    public void AnUnbakedGlyphIsRefusedWithoutMovingTheCursor()
    {
        DistanceFieldFontAtlas atlas = MakeAtlas(64);

        float cursorX = 10.0f;
        Assert.False(atlas.GetGlyphQuad(Cp('Z'), ref cursorX, 20.0f, out GlyphQuad quad));
        Assert.True(cursorX == 10.0f, "nothing moved");
    }

    /// The pixels are RGBA8, so four bytes per texel, and replacing them drops the old set.
    [Fact]
    public void PixelsAreFourBytesPerTexelAndReplaceable()
    {
        DistanceFieldFontAtlas atlas = new DistanceFieldFontAtlas();
        Assert.True(atlas.PixelData.IsEmpty, "nothing until it is given some");

        atlas.SetPixels(8, 8, Zeroes(8 * 8 * 4));
        Assert.Equal(8u, atlas.Width);
        Assert.Equal(8 * 8 * 4, atlas.PixelData.Length);

        atlas.SetPixels(16, 16, Zeroes(16 * 16 * 4));
        Assert.Equal(16u, atlas.Width);
        Assert.Equal(16 * 16 * 4, atlas.PixelData.Length);
    }

    [Fact]
    public void TheWhitePixelIsWhereItWasPut()
    {
        DistanceFieldFontAtlas atlas = new DistanceFieldFontAtlas();
        atlas.SetWhitePixelUV(0.25f, 0.75f);
        Assert.Equal(0.25f, atlas.WhitePixelUV.X);
        Assert.Equal(0.75f, atlas.WhitePixelUV.Y);
    }

    private static int Cp(char c) => c;

    /// The Beef's `List.Resize`, which has no C# counterpart for growing a list of zeroes.
    private static List<byte> Zeroes(int count)
    {
        List<byte> bytes = new List<byte>(count);
        for (int i = 0; i < count; i++)
        {
            bytes.Add(0);
        }

        return bytes;
    }

    /// An atlas of size square with nothing in it, ready to have regions set on it.
    private static DistanceFieldFontAtlas MakeAtlas(uint size = 64)
    {
        DistanceFieldFontAtlas atlas = new DistanceFieldFontAtlas();
        atlas.SetPixels(size, size, Zeroes((int)size * (int)size * 4));
        return atlas;
    }
}
