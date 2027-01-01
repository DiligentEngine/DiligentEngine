using System;
using Diligent.Core;
using Diligent.Fonts.TrueType;
using Xunit;

namespace Diligent.Fonts.Coverage.Baker.Tests;

/// Baking a real typeface into the pair a packaged game ships.
public sealed class FontBakerTests
{
    [Fact]
    public void BakingProducesGlyphsMetricsAndRegions()
    {
        byte[]? bytes = TestFontBytes.Read();
        Assert.NotNull(bytes);

        Result<BakedFontData, FontLoadResult> result =
            FontBaker.Bake(bytes, FontLoadOptions.Default());
        Assert.True(result.IsOk);
        BakedFontData baked = result.Value;

        Assert.NotNull(baked.Font);
        Assert.NotNull(baked.Atlas);
        Assert.NotEmpty(baked.Font.FamilyName);

        Assert.True(baked.Font.Metrics.Ascent > 0);
        Assert.True(baked.Font.Metrics.Descent < 0, "descent is below the baseline");
        Assert.True(baked.Font.Metrics.LineHeight > 0);
        Assert.Equal(FontLoadOptions.Default().PixelHeight, baked.Font.PixelHeight);

        foreach (int codepoint in (int[])['A', 'z', '0'])
        {
            Assert.True(baked.Font.HasGlyph(codepoint), $"font has {codepoint}");
            Assert.True(baked.Atlas.Contains(baked.Atlas.GlyphFor(codepoint)),
                $"atlas has {codepoint}");
        }

        // A space keeps its glyph (it advances) but has nothing to draw.
        Assert.True(baked.Font.GetGlyphInfo(' ').AdvanceWidth > 0);
        Assert.True(baked.Atlas.TryGetRegion(baked.Atlas.GlyphFor(' '),
            out AtlasRegion space));
        Assert.True(space.IsEmpty);
        Assert.True(space.AdvanceX > 0);

        Assert.True(baked.Font.GetGlyphInfo('A').AdvanceWidth > 0);
    }

    /// The atlas comes out at the size that was ASKED for, not at whatever the packer chose,
    /// because the texture it will become is allocated against that number.
    [Fact]
    public void TheAtlasMatchesTheRequestedDimensions()
    {
        byte[]? bytes = TestFontBytes.Read();
        Assert.NotNull(bytes);

        FontLoadOptions options = FontLoadOptions.Default();
        options.AtlasWidth = 256;
        options.AtlasHeight = 256;
        // Small enough that the range fits with room: the size is the em, and the capitals of an
        // em of the default 32 px run out of room in an atlas this size.
        options.PixelHeight = 24.0f;
        options.FirstCodepoint = 'A';
        options.LastCodepoint = 'Z';

        Result<BakedFontData, FontLoadResult> result = FontBaker.Bake(bytes, options);
        Assert.True(result.IsOk);
        BakedFontData baked = result.Value;
        Assert.NotNull(baked.Atlas);
        Assert.NotNull(baked.Font);

        Assert.Equal((uint)256, baked.Atlas.Width);
        Assert.Equal((uint)256, baked.Atlas.Height);
        Assert.Equal(256 * 256, baked.Atlas.PixelData.Length);

        // And only the requested range was baked.
        Assert.True(baked.Atlas.Contains(baked.Atlas.GlyphFor('A')));
        Assert.True(baked.Atlas.Contains(baked.Atlas.GlyphFor('Z')));
        Assert.Equal(-1, baked.Atlas.GlyphFor('a'));
        Assert.False(baked.Font.HasGlyph('a'), "and not in the glyph table either");
    }

    [Fact]
    public void GarbageBytesAreRefused()
    {
        byte[] junk = new byte[256];
        Array.Fill(junk, (byte)0xAB);

        Assert.True(FontBaker.Bake(junk, FontLoadOptions.Default()).IsError);
        Assert.True(FontBaker.Bake(default, FontLoadOptions.Default()).IsError,
            "and nothing at all");
    }

    /// Detach moves both out and the holder lets go: this is how a bake gets handed to a
    /// FontResource that outlives it.
    ///
    /// The Beef's point was that deleting the holder afterwards must not free what was taken.
    /// Nothing is freed here, so what is left to check is that the holder really let go and that
    /// both halves still read.
    [Fact]
    public void DetachMovesBothOutAndTheHolderStopsOwningThem()
    {
        byte[]? bytes = TestFontBytes.Read();
        Assert.NotNull(bytes);

        Result<BakedFontData, FontLoadResult> result =
            FontBaker.Bake(bytes, FontLoadOptions.Default());
        Assert.True(result.IsOk);
        BakedFontData baked = result.Value;

        baked.Detach(out BakedFont? font, out BakedFontAtlas? atlas);
        Assert.NotNull(font);
        Assert.NotNull(atlas);
        Assert.Null(baked.Font);
        Assert.Null(baked.Atlas);

        // Still usable, which is the point: reading through them after the holder let go.
        Assert.True(font.HasGlyph('A'));
        Assert.True(atlas.Contains(atlas.GlyphFor('A')));
    }

    /// The baked pair reproduces what the rasterizer measured. A bake that dropped the kerning
    /// or the oversampling would still pass every check above, and lay text out differently from
    /// the font it came from.
    [Fact]
    public void TheBakedPairMeasuresTheSameAsWhatItWasBakedFrom()
    {
        byte[]? bytes = TestFontBytes.Read();
        Assert.NotNull(bytes);

        FontLoadOptions options = FontLoadOptions.Default();
        options.OversampleX = 3;
        options.OversampleY = 1;

        Result<BakedFontData, FontLoadResult> result = FontBaker.Bake(bytes, options);
        Assert.True(result.IsOk);
        BakedFontData baked = result.Value;
        Assert.NotNull(baked.Font);
        Assert.NotNull(baked.Atlas);

        using TrueTypeFont source = new TrueTypeFont();
        Assert.Equal(FontLoadResult.Success, source.Initialize(bytes, options.PixelHeight));

        Assert.True(
            System.Math.Abs(baked.Font.MeasureString("AVATAR Waltz")
                - source.MeasureString("AVATAR Waltz")) < 0.001f,
            "same advances and same kerning");

        // Kerning specifically: this pair kerns in Roboto, and a bake that skipped the kerning
        // table would measure the two glyphs as simply adjacent.
        Assert.Equal(source.GetKerning('A', 'V'), baked.Font.GetKerning('A', 'V'));

        Assert.Equal(3.0f, baked.Atlas.OversampleX);
        Assert.Equal(1.0f, baked.Atlas.OversampleY);
    }

    /// The white texel survives the bake, because the vector renderer draws solid fills by
    /// sampling it out of the font atlas rather than binding a second texture.
    [Fact]
    public void TheWhiteTexelSurvivesTheBake()
    {
        byte[]? bytes = TestFontBytes.Read();
        Assert.NotNull(bytes);

        Result<BakedFontData, FontLoadResult> result =
            FontBaker.Bake(bytes, FontLoadOptions.Default());
        Assert.True(result.IsOk);
        BakedFontData baked = result.Value;
        Assert.NotNull(baked.Atlas);

        Float2 uv = baked.Atlas.WhitePixelUV;
        Assert.True((uv.X > 0) && (uv.X < 1));
        Assert.True((uv.Y > 0) && (uv.Y < 1));

        uint x = (uint)(uv.X * baked.Atlas.Width);
        uint y = (uint)(uv.Y * baked.Atlas.Height);
        Assert.Equal(255, baked.Atlas.PixelData[(int)((y * baked.Atlas.Width) + x)]);
    }
}
