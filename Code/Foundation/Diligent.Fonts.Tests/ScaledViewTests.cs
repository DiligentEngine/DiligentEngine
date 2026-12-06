using System.Collections.Generic;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Fonts.Tests;

/// Views that present a font and its atlas at a size other than the one it was baked at. This is
/// what lets a single distance field bake serve a whole UI.
public class ScaledViewTests
{
    private static bool Near(float a, float b, float tolerance = 0.001f) => Abs(a - b) <= tolerance;

    [Fact]
    public void AFontViewScalesEverythingInScreenSpace()
    {
        StubFont baseFont = new StubFont();
        ScaledFontView view = new ScaledFontView(baseFont, 16.0f); // Half of the 32 it was baked at.

        Assert.True(Near(view.Scale, 0.5f));
        Assert.True(Near(view.PixelHeight, 16.0f));
        Assert.True(view.HasGlyph('A'));

        // Identity is not a screen space fact and passes through.
        Assert.Equal("Stub", view.FamilyName);

        FontMetrics metrics = view.Metrics;
        Assert.True(Near(metrics.Ascent, 12.0f));
        Assert.True(Near(metrics.Descent, -4.0f));
        Assert.True(Near(metrics.LineGap, 2.0f));
        Assert.True(Near(metrics.LineHeight, 18.0f), "still derived, now from scaled parts");
        Assert.True(Near(metrics.PixelHeight, 16.0f));

        GlyphInfo info = view.GetGlyphInfo('A');
        Assert.True(Near(info.AdvanceWidth, 10.0f));
        Assert.True(Near(info.LeftSideBearing, 1.0f));
        Assert.True(Near(info.BoundingBox.Width, 1.5f));
        Assert.True(Near(info.BoundingBox.Height, 2.0f));

        Assert.True(Near(view.GetKerning('A', 'A'), -0.75f), "kerning is screen space too");
        Assert.True(Near(view.MeasureString("AA"), 20.0f));
    }

    /// Laid out in the view's own space, so the kerning that separates two glyphs is the scaled
    /// kerning and not the base one.
    [Fact]
    public void AFontViewLaysOutInItsOwnSpace()
    {
        StubFont baseFont = new StubFont();
        ScaledFontView view = new ScaledFontView(baseFont, 16.0f);

        List<GlyphPosition> positions = [];
        float width = view.MeasureString("AA", positions);

        Assert.Equal(2, positions.Count);
        Assert.True(Near(positions[0].X, 0.0f));
        Assert.True(Near(positions[1].X, 9.25f), "advance 10 plus kerning -0.75");
        Assert.True(Near(width, 19.25f));

        // Each glyph covers one character, which is what a one to one layout means.
        Assert.Equal(0, positions[0].Cluster);
        Assert.Equal(1, positions[0].ClusterEnd);
        Assert.Equal(1, positions[1].Cluster);
    }

    /// A base with no size of its own cannot be divided by, and passes through at one to one
    /// rather than producing infinities.
    [Fact]
    public void AZeroSizedBaseIsNotDividedBy()
    {
        ZeroSizeFont baseFont = new ZeroSizeFont();
        ScaledFontView view = new ScaledFontView(baseFont, 16.0f);

        Assert.True(Near(view.Scale, 1.0f));
        Assert.True(Near(view.GetGlyphInfo('A').AdvanceWidth, 20.0f));
    }

    [Fact]
    public void AnAtlasViewScalesGeometryAndLeavesTheTextureAlone()
    {
        StubAtlas baseAtlas = new StubAtlas();
        ScaledFontAtlasView view = new ScaledFontAtlasView(baseAtlas, 0.5f);

        Assert.Equal(128u, view.Width);
        Assert.Equal(128u, view.Height);
        Assert.Equal(AtlasMode.DistanceField, view.Mode);
        Assert.True(Near(view.DistanceFieldRange, 4.0f));
        Assert.True(view.Contains('A'));
        Assert.True(Near(view.WhitePixelUV.X, 0.5f));

        Assert.True(view.TryGetRegion('A', out AtlasRegion region));
        Assert.Equal(10, region.X); // the texel rectangle indexes the real atlas and must not move
        Assert.Equal(30, region.Width);
        Assert.True(Near(region.OffsetX, 1.5f));
        Assert.True(Near(region.OffsetY, -12.0f));
        Assert.True(Near(region.AdvanceX, 10.0f));
    }

    [Fact]
    public void AnAtlasViewBuildsScaledQuadsWithUnscaledUVs()
    {
        StubAtlas baseAtlas = new StubAtlas();
        ScaledFontAtlasView view = new ScaledFontAtlasView(baseAtlas, 0.5f);

        float cursorX = 100.0f;
        Assert.True(view.GetGlyphQuad('A', ref cursorX, 50.0f, out GlyphQuad quad));
        Assert.True(Near(quad.X0, 101.5f), "100 plus offset 3 halved");
        Assert.True(Near(quad.Y0, 38.0f), "50 minus 24 halved");
        Assert.True(Near(quad.Width, 15.0f));
        Assert.True(Near(quad.Height, 20.0f));
        Assert.True(Near(cursorX, 110.0f), "advanced by the scaled advance");

        // The UVs index the base atlas, because the texture IS the base atlas.
        Assert.True(Near(quad.U0, 10.0f / 128.0f));
        Assert.True(Near(quad.V1, 60.0f / 128.0f));

        Assert.True(view.GetGlyphQuadAt('A', 10.0f, 10.0f, out GlyphQuad placed));
        Assert.True(Near(placed.X0, 11.5f));
        Assert.True(Near(placed.Y0, -2.0f));
    }

    /// Whitespace steps the cursor and reports nothing to draw, which is not the same as a glyph
    /// the atlas does not have.
    [Fact]
    public void WhitespaceAdvancesWithoutAQuad()
    {
        StubAtlas baseAtlas = new StubAtlas();
        ScaledFontAtlasView view = new ScaledFontAtlasView(baseAtlas, 0.5f);

        float cursorX = 100.0f;
        Assert.False(view.GetGlyphQuad(' ', ref cursorX, 50.0f, out GlyphQuad _));
        Assert.True(Near(cursorX, 106.0f), "12 halved");
        Assert.False(view.GetGlyphQuadAt(' ', 10.0f, 10.0f, out GlyphQuad _));
    }
}
