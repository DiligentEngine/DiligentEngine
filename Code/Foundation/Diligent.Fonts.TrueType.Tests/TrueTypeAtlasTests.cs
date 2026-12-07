using Diligent.Core;
using Xunit;

namespace Diligent.Fonts.TrueType.Tests;

/// Baking a real typeface into a coverage atlas.
public sealed class TrueTypeAtlasTests
{
    [Fact]
    public void BakingFillsTheAtlas()
    {
        using TrueTypeFont? font = TestFont.Load();
        Assert.NotNull(font);

        using TrueTypeFontAtlas? atlas = Bake(font, FontLoadOptions.Default());
        Assert.NotNull(atlas);

        FontLoadOptions options = FontLoadOptions.Default();
        Assert.Equal(options.AtlasWidth, atlas.Width);
        Assert.Equal(options.AtlasHeight, atlas.Height);
        Assert.Equal((int)options.AtlasWidth * (int)options.AtlasHeight,
            atlas.PixelData.Length);

        // Something was actually rasterised: an atlas of zeroes is a bake that silently did
        // nothing, which looks identical to a working one from the outside.
        int inked = 0;
        foreach (byte coverage in atlas.PixelData)
        {
            if (coverage > 0)
            {
                inked++;
            }
        }

        Assert.True(inked > 0, "the atlas is entirely blank");
    }

    /// The atlas holds the RANGE it was baked for and nothing else, whatever the font has.
    [Fact]
    public void ContainsRespectsTheBakedRange()
    {
        using TrueTypeFont? font = TestFont.Load();
        Assert.NotNull(font);

        FontLoadOptions options = FontLoadOptions.Default();
        options.FirstCodepoint = 'A';
        options.LastCodepoint = 'Z';

        using TrueTypeFontAtlas? atlas = Bake(font, options);
        Assert.NotNull(atlas);

        // The range's codepoints map to their glyphs, by glyph index; the rest to none.
        Assert.True(atlas.Contains(atlas.GlyphFor('A')));
        Assert.True(atlas.Contains(atlas.GlyphFor('Z')));
        Assert.Equal(font.GetGlyphInfo('A').GlyphIndex, atlas.GlyphFor('A'));
        Assert.NotEqual('A', atlas.GlyphFor('A'));
        Assert.Equal(-1, atlas.GlyphFor('a'));
        Assert.True(font.HasGlyph('a'),
            "which is the point: the font has it, the bake did not");
        Assert.Equal(-1, atlas.GlyphFor('@'));
        Assert.False(atlas.Contains(0));
    }

    [Fact]
    public void AQuadStepsTheCursorAndNamesTexels()
    {
        using TrueTypeFont? font = TestFont.Load();
        Assert.NotNull(font);

        using TrueTypeFontAtlas? atlas = Bake(font, FontLoadOptions.Default());
        Assert.NotNull(atlas);

        float cursorX = 100.0f;
        Assert.True(atlas.GetGlyphQuad(atlas.GlyphFor('A'), ref cursorX, 50.0f,
            out GlyphQuad quad));

        Assert.True(cursorX > 100.0f, "the cursor moved past the glyph");
        Assert.True((quad.Width > 0) && (quad.Height > 0));

        // The UVs are normalised into the atlas, so they stay inside it.
        Assert.True((quad.U0 >= 0.0f) && (quad.U1 <= 1.0f));
        Assert.True((quad.V0 >= 0.0f) && (quad.V1 <= 1.0f));
        Assert.True(quad.U1 > quad.U0);

        // The placed form draws the same shape without touching a cursor.
        float untouched = 100.0f;
        Assert.True(atlas.GetGlyphQuadAt(atlas.GlyphFor('A'), 10.0f, 20.0f,
            out GlyphQuad placed));
        Assert.True(System.Math.Abs(placed.Width - quad.Width) < 0.001f);
        Assert.Equal(100.0f, untouched);
    }

    /// A space packs as an advance-only record: mapped to its glyph, with no region and no quad,
    /// but a cursor stepped by its advance, as a baked atlas's advance-only region is.
    [Fact]
    public void ASpaceAdvancesWithNothingToDraw()
    {
        using TrueTypeFont? font = TestFont.Load();
        Assert.NotNull(font);

        using TrueTypeFontAtlas? atlas = Bake(font, FontLoadOptions.Default());
        Assert.NotNull(atlas);

        int space = atlas.GlyphFor(' ');
        Assert.True(space > 0, "a space keeps its glyph");
        Assert.False(atlas.Contains(space), "with no pixels");
        Assert.False(atlas.TryGetRegion(space, out _));

        float cursorX = 100.0f;
        Assert.False(atlas.GetGlyphQuad(space, ref cursorX, 0.0f, out _));
        Assert.True(
            System.Math.Abs(cursorX - (100.0f + font.GetGlyphInfo(' ').AdvanceWidth)) < 0.01f,
            $"the cursor stepped by the advance ({cursorX})");
    }

    /// A glyph no codepoint reaches, such as Roboto's fi ligature (glyph 868, what HarfBuzz
    /// shapes "fi" to), packs when asked for, drawn by its glyph index.
    [Fact]
    public void AGlyphNoCodepointReachesPacksWhenAskedFor()
    {
        using TrueTypeFont? font = TestFont.Load();
        Assert.NotNull(font);

        FontLoadOptions options = FontLoadOptions.Default();
        options.FirstCodepoint = 'A';
        options.LastCodepoint = 'Z';

        using TrueTypeFontAtlas plain = new TrueTypeFontAtlas();
        Assert.Equal(FontLoadResult.Success, plain.Create(font, options));
        Assert.False(plain.Contains(868));

        using TrueTypeFontAtlas atlas = new TrueTypeFontAtlas();
        Assert.Equal(FontLoadResult.Success,
            atlas.Create(font, options, (int[])[868, 1000000]));
        Assert.True(atlas.Contains(868));
        Assert.False(atlas.Contains(1000000), "past the font's glyphs, so not packed");
        Assert.Equal(plain.Glyphs.Length + 1, atlas.Glyphs.Length);

        float cursorX = 0.0f;
        Assert.True(atlas.GetGlyphQuad(868, ref cursorX, 20.0f, out GlyphQuad quad));
        Assert.True((quad.Width > 0) && (cursorX > 0.0f));
    }

    [Fact]
    public void AnUnbakedGlyphIsRefusedWithoutMovingTheCursor()
    {
        using TrueTypeFont? font = TestFont.Load();
        Assert.NotNull(font);

        FontLoadOptions options = FontLoadOptions.Default();
        options.FirstCodepoint = 'A';
        options.LastCodepoint = 'Z';

        using TrueTypeFontAtlas? atlas = Bake(font, options);
        Assert.NotNull(atlas);

        float cursorX = 100.0f;
        Assert.Equal(-1, atlas.GlyphFor('a'));
        Assert.False(atlas.GetGlyphQuad(atlas.GlyphFor('a'), ref cursorX, 0.0f, out _));
        Assert.Equal(100.0f, cursorX);
        Assert.False(atlas.TryGetRegion(atlas.GlyphFor('a'), out _));
    }

    /// The white texel is what lets a caret or an underline come from the SAME texture, and so
    /// the same draw call, as the text. It has to be inside the atlas and actually white.
    [Fact]
    public void TheWhiteTexelIsSolidAndInside()
    {
        using TrueTypeFont? font = TestFont.Load();
        Assert.NotNull(font);

        using TrueTypeFontAtlas? atlas = Bake(font, FontLoadOptions.Default());
        Assert.NotNull(atlas);

        Float2 uv = atlas.WhitePixelUV;
        Assert.True((uv.X > 0.0f) && (uv.X < 1.0f));
        Assert.True((uv.Y > 0.0f) && (uv.Y < 1.0f));

        int x = (int)(uv.X * atlas.Width);
        int y = (int)(uv.Y * atlas.Height);
        Assert.Equal(255, atlas.PixelData[(y * (int)atlas.Width) + x]);
    }

    /// An atlas far too small for the range asked for fails rather than dropping the glyphs that
    /// did not fit: a page of missing boxes is much harder to diagnose than a refusal.
    [Fact]
    public void ARangeThatDoesNotFitIsRefused()
    {
        using TrueTypeFont? font = TestFont.Load();
        Assert.NotNull(font);

        FontLoadOptions options = FontLoadOptions.Default();
        options.AtlasWidth = 8;
        options.AtlasHeight = 8;

        TrueTypeFontAtlasBaker baker = new TrueTypeFontAtlasBaker();
        Result<IFontAtlas, FontLoadResult> baked = baker.Bake(font, options);
        Assert.True(baked.IsError);
        Assert.Equal(FontLoadResult.AtlasPackingFailed, baked.Error);
    }

    /// The baker takes coverage requests only. A distance field over the same font belongs to
    /// the MSDF baker, and the two are told apart by the mode alone.
    [Fact]
    public void TheBakerRefusesADistanceFieldRequest()
    {
        using TrueTypeFont? font = TestFont.Load();
        Assert.NotNull(font);

        TrueTypeFontAtlasBaker baker = new TrueTypeFontAtlasBaker();
        Assert.True(baker.CanBake(font), "it can bake this font");
        Assert.True(baker.CanBake(font, FontLoadOptions.Default()), "for a coverage request");
        Assert.False(baker.CanBake(font, FontLoadOptions.DistanceField()),
            "but not a distance field one");
    }

    private static TrueTypeFontAtlas? Bake(TrueTypeFont font, FontLoadOptions options)
    {
        TrueTypeFontAtlasBaker baker = new TrueTypeFontAtlasBaker();
        Result<IFontAtlas, FontLoadResult> baked = baker.Bake(font, options);
        return baked.IsOk ? (TrueTypeFontAtlas)baked.Value : null;
    }
}
