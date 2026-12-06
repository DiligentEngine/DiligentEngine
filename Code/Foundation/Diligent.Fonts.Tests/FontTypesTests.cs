using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Fonts.Tests;

/// The value types text layout is built out of.
public class FontTypesTests
{
    private static bool Near(float a, float b, float tolerance = 0.0001f) =>
        Abs(a - b) <= tolerance;

    [Fact]
    public void ARectKnowsItsBoundsAndWhatIsInsideThem()
    {
        FontRect empty = default;
        Assert.Equal(0, empty.X);
        Assert.Equal(0, empty.Y);
        Assert.Equal(0, empty.Width);
        Assert.Equal(0, empty.Height);
        Assert.True(empty.IsEmpty);

        FontRect rect = new FontRect(10, 20, 100, 50);
        Assert.False(rect.IsEmpty);
        Assert.Equal(10, rect.Left);
        Assert.Equal(20, rect.Top);
        Assert.Equal(110, rect.Right);
        Assert.Equal(70, rect.Bottom);

        Assert.True(rect.Contains(50, 40));
        Assert.True(rect.Contains(10, 20), "the top left corner is in");
        Assert.False(rect.Contains(110, 70), "the bottom right corner is NOT");
        Assert.False(rect.Contains(5, 40));
        Assert.False(rect.Contains(50, 100));

        FontRect bounds = FontRect.FromBounds(10, 20, 110, 70);
        Assert.Equal(10, bounds.X);
        Assert.Equal(20, bounds.Y);
        Assert.Equal(100, bounds.Width);
        Assert.Equal(50, bounds.Height);
    }

    /// The half open right edge is what keeps adjacent glyph boxes from both claiming a point on
    /// the boundary between them, so a click there resolves to exactly one character.
    [Fact]
    public void AdjacentRectsShareNoPoint()
    {
        FontRect left = new FontRect(0, 0, 10, 20);
        FontRect right = new FontRect(10, 0, 10, 20);

        Assert.False(left.Contains(10, 5), "the shared edge belongs to the right one");
        Assert.True(right.Contains(10, 5));
    }

    [Fact]
    public void AnAtlasRegionMapsItselfOntoATexture()
    {
        AtlasRegion empty = default;
        Assert.Equal(0, empty.Width);
        Assert.Equal(0, empty.AdvanceX);
        Assert.True(empty.IsEmpty);

        AtlasRegion region = new AtlasRegion(10, 20, 32, 48, 2.0f, -5.0f, 30.0f);
        Assert.Equal(10, region.X);
        Assert.Equal(48, region.Height);
        Assert.Equal(-5.0f, region.OffsetY);
        Assert.Equal(30.0f, region.AdvanceX);
        Assert.False(region.IsEmpty);

        AtlasRegion placed = new AtlasRegion(64, 128, 32, 48, 0, 0, 0);
        placed.GetUVs(512, 512, out float u0, out float v0, out float u1, out float v1);
        Assert.True(Near(u0, 0.125f));
        Assert.True(Near(v0, 0.25f));
        Assert.True(Near(u1, 0.1875f));
        Assert.True(Near(v1, 0.34375f));
    }

    /// A region with an advance and no pixels is whitespace, not a broken region: the cursor has
    /// to move past it even though there is nothing to draw.
    [Fact]
    public void AnAdvanceOnlyRegionIsEmptyButNotUseless()
    {
        AtlasRegion space = new AtlasRegion(0, 0, 0, 0, 0, 0, 12.0f);
        Assert.True(space.IsEmpty);
        Assert.Equal(12.0f, space.AdvanceX);
    }

    [Fact]
    public void GlyphDefaultsAndQuadDimensions()
    {
        GlyphInfo info = default;
        Assert.Equal(0, info.Codepoint);
        Assert.Equal(0, info.GlyphIndex);
        Assert.Equal(0, info.AdvanceWidth);
        Assert.Equal(0, info.LeftSideBearing);
        Assert.False(info.HasBitmap);

        GlyphQuad quad = new GlyphQuad(10, 20, 30, 50, 0, 0, 1, 1);
        Assert.Equal(20, quad.Width);
        Assert.Equal(30, quad.Height);

        GlyphQuad blank = default;
        Assert.Equal(0, blank.X0);
        Assert.Equal(0, blank.Width);
        Assert.Equal(0, blank.Height);
    }

    /// A glyph made the only way one should be made covers ONE character, which is what makes a
    /// caret advance past it. A `default` runs no constructor in C#, so this is the line that says
    /// the field initialiser the Beef wrote is still there.
    [Fact]
    public void AFreshGlyphCoversOneCharacter()
    {
        GlyphPosition glyph = new GlyphPosition();
        Assert.Equal(1, glyph.ClusterLength);
        Assert.Equal(1, glyph.ClusterEnd);

        glyph.Cluster = 4;
        Assert.Equal(5, glyph.ClusterEnd);
    }

    /// Line height is DERIVED, and subtracting the descent is what makes it work: the descent is
    /// negative, so a line box is ascent plus the depth below plus the gap.
    [Fact]
    public void MetricsDeriveTheirLineHeight()
    {
        FontMetrics metrics = new FontMetrics(20.0f, -5.0f, 2.0f, 24.0f, 0.5f);
        Assert.Equal(20.0f, metrics.Ascent);
        Assert.Equal(-5.0f, metrics.Descent);
        Assert.Equal(2.0f, metrics.LineGap);
        Assert.Equal(24.0f, metrics.PixelHeight);
        Assert.Equal(0.5f, metrics.Scale);
        Assert.Equal(27.0f, metrics.LineHeight); // 20 - (-5) + 2

        FontMetrics fallback = FontMetrics.Default();
        Assert.Equal(0, fallback.Ascent);
        Assert.Equal(0, fallback.LineHeight);
        Assert.Equal(1.0f, fallback.Scale); // a scale of zero would collapse every glyph
    }

    /// Derived decorations sit on opposite sides of the baseline, which is the whole point: an
    /// underline below the text and a strikethrough through it.
    [Fact]
    public void DecorationsStraddleTheBaseline()
    {
        TextDecorationMetrics byDefault = new TextDecorationMetrics();
        Assert.Equal(1, byDefault.UnderlineThickness);
        Assert.Equal(1, byDefault.StrikethroughThickness);

        TextDecorationMetrics derived = TextDecorationMetrics.FromFontMetrics(24, 32);
        Assert.True(derived.UnderlinePosition > 0, "below the baseline");
        Assert.True(derived.StrikethroughPosition < 0, "above it");
        Assert.True(derived.UnderlineThickness >= 1);
        Assert.True(derived.StrikethroughThickness >= 1);

        // At a tiny size the proportional thickness rounds away, and the floor is what keeps the
        // decoration visible at all.
        TextDecorationMetrics tiny = TextDecorationMetrics.FromFontMetrics(6, 8);
        Assert.Equal(1.0f, tiny.UnderlineThickness);
    }

    [Fact]
    public void ASelectionNormalisesAndExcludesItsEnd()
    {
        SelectionRange forwards = new SelectionRange(2, 5);
        Assert.Equal(2, forwards.Start);
        Assert.Equal(5, forwards.End);
        Assert.Equal(3, forwards.Length);

        SelectionRange backwards = new SelectionRange(5, 2);
        Assert.Equal(2, backwards.Start); // dragged backwards, same range
        Assert.Equal(5, backwards.End);

        Assert.True(new SelectionRange(3, 3).IsEmpty);
        Assert.Equal(0, new SelectionRange(3, 3).Length);
        Assert.False(new SelectionRange(2, 5).IsEmpty);

        Assert.False(forwards.Contains(1));
        Assert.True(forwards.Contains(2), "the start is in");
        Assert.True(forwards.Contains(4));
        Assert.False(forwards.Contains(5), "the end is not");

        SelectionRange fromDrag = SelectionRange.FromAnchorActive(9, 4);
        Assert.Equal(4, fromDrag.Start);
        Assert.Equal(9, fromDrag.End);
    }

    /// Clicking the right half of a character puts the caret AFTER it, which is what makes click
    /// to place feel like it went where you pointed.
    [Fact]
    public void ATrailingHitInsertsAfterTheCharacter()
    {
        Assert.Equal(5, new HitTestResult(5, false, true).InsertionIndex);
        Assert.Equal(6, new HitTestResult(5, true, true).InsertionIndex);

        // On a cluster of three characters (a ligature): trailing goes past all three.
        GlyphPosition ligature = new GlyphPosition
        {
            Cluster = 5,
            ClusterLength = 3,
        };

        Assert.Equal(8, ligature.ClusterEnd);
        Assert.Equal(5, HitTestResult.OnCluster(ligature, false, true).InsertionIndex);
        Assert.Equal(8, HitTestResult.OnCluster(ligature, true, true).InsertionIndex);
    }

    [Fact]
    public void TheLoadOptionPresetsAreCoherent()
    {
        FontLoadOptions standard = FontLoadOptions.Default();
        Assert.True(standard.PixelHeight > 0);
        Assert.True(standard.FirstCodepoint >= 32);
        Assert.True(standard.LastCodepoint >= standard.FirstCodepoint);
        Assert.True(IsPowerOfTwo(standard.AtlasWidth));
        Assert.True(IsPowerOfTwo(standard.AtlasHeight));
        Assert.True(standard.OversampleX >= 1);
        Assert.Equal(95, standard.CharacterCount); // 32 to 126 inclusive
        Assert.Equal(AtlasMode.Coverage, standard.AtlasMode);

        FontLoadOptions extended = FontLoadOptions.ExtendedLatin();
        Assert.True(extended.LastCodepoint >= 255);
        Assert.True(extended.AtlasWidth >= 512, "a wider range needs a bigger atlas");

        FontLoadOptions small = FontLoadOptions.Small();
        Assert.Equal(16.0f, small.PixelHeight);
        Assert.Equal(256u, small.AtlasWidth);

        FontLoadOptions large = FontLoadOptions.Large();
        Assert.Equal(64.0f, large.PixelHeight);
        Assert.True(large.AtlasWidth >= 1024);

        // A distance field is analytic, so oversampling it buys nothing and the padding has to
        // hold the spread instead.
        FontLoadOptions df = FontLoadOptions.DistanceField();
        Assert.Equal(AtlasMode.DistanceField, df.AtlasMode);
        Assert.Equal(1, df.OversampleX);
        Assert.Equal(1, df.OversampleY);
        Assert.True(df.Padding > FontLoadOptions.Default().Padding);
    }

    /// Sizes arrive from layout arithmetic, so the same size reached two ways can differ in the
    /// last bit. Comparing exactly would bake the same font twice.
    [Fact]
    public void CacheKeysCompareSizesWithTolerance()
    {
        // Separate instances on purpose, so the comparison is of CONTENT and not of identity.
        string path = new string("fonts/Roboto.ttf");
        string other = new string("fonts/Roboto.ttf");
        string elsewhere = new string("fonts/Other.ttf");

        Assert.Equal(new FontCacheKey(other, 16.0f), new FontCacheKey(path, 16.0f));
        Assert.Equal(new FontCacheKey(other, 16.0002f), new FontCacheKey(path, 16.0f));
        Assert.NotEqual(new FontCacheKey(other, 16.5f), new FontCacheKey(path, 16.0f));
        Assert.NotEqual(new FontCacheKey(elsewhere, 16.0f), new FontCacheKey(path, 16.0f));

        // Equal keys must hash together or a dictionary never finds them.
        Assert.Equal(new FontCacheKey(other, 16.0f).GetHashCode(),
            new FontCacheKey(path, 16.0f).GetHashCode());

        // A key with no path at all is its own thing, and compares against one that has a path.
        Assert.NotEqual(new FontCacheKey(path, 16.0f), new FontCacheKey(null, 16.0f));
        Assert.Equal(new FontCacheKey(null, 16.0f), new FontCacheKey(null, 16.0f));
    }

    /// A tag is the four letters' bytes, big end first, which is how every font format writes one.
    [Fact]
    public void AScriptTagIsItsFourLetters()
    {
        Assert.Equal(0x41726162u, ShapeRequest.ScriptTag("Arab"));
        Assert.Equal(0x4C61746Eu, ShapeRequest.ScriptTag("Latn"));
        Assert.Equal(0u, ShapeRequest.ScriptTag("Lat")); // not four letters, so no tag
        Assert.Equal(0u, ShapeRequest.ScriptTag(""));
    }

    private static bool IsPowerOfTwo(uint v) => (v > 0) && ((v & (v - 1)) == 0);
}
