using System.Collections.Generic;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Fonts.Coverage.Tests;

/// A font whose tables were baked ahead of time, with no rasteriser behind it.
public class BakedFontTests
{
    [Fact]
    public void MetricsRoundTrip()
    {
        BakedFont font = new BakedFont();
        font.SetFamilyName("Test Family");
        font.SetPixelHeight(24.0f);
        font.SetMetrics(new FontMetrics(20.0f, -5.0f, 2.0f, 24.0f, 0.5f));

        Assert.Equal("Test Family", font.FamilyName);
        Assert.True(Near(font.PixelHeight, 24.0f));

        FontMetrics metrics = font.Metrics;
        Assert.True(Near(metrics.Ascent, 20.0f));
        Assert.True(Near(metrics.Descent, -5.0f));
        Assert.True(Near(metrics.LineGap, 2.0f));

        // Derived, not stored.
        Assert.True(Near(metrics.LineHeight, 27.0f));
    }

    /// A codepoint the bake did not cover answers a default glyph rather than failing: it
    /// contributes no advance and nothing to draw, which is what an unbaked character should do to
    /// a line of text.
    [Fact]
    public void TheGlyphTableAnswersForWhatWasBakedAndDefaultsForTheRest()
    {
        BakedFont font = new BakedFont();
        font.SetGlyph('A', Glyph('A', 12.0f));
        font.SetGlyph('B', Glyph('B', 10.0f));

        Assert.True(font.HasGlyph('A'));
        Assert.True(font.HasGlyph('B'));
        Assert.False(font.HasGlyph('Z'));

        Assert.True(Near(font.GetGlyphInfo('A').AdvanceWidth, 12.0f));
        Assert.Equal('A', font.GetGlyphInfo('A').Codepoint);

        GlyphInfo missing = font.GetGlyphInfo('Z');
        Assert.True(Near(missing.AdvanceWidth, 0.0f));

        // The missing glyph.
        Assert.Equal(0, missing.GlyphIndex);

        // The table is readable for tooling.
        Assert.Equal(2, font.Glyphs.Count);
    }

    /// Kerning belongs to an ordered PAIR: AV and VA are different adjustments, and neither is the
    /// same as no kerning at all.
    [Fact]
    public void KerningIsPerOrderedPair()
    {
        BakedFont font = new BakedFont();
        font.SetKerning('A', 'V', -2.0f);
        font.SetKerning('V', 'A', -1.0f);

        Assert.True(Near(font.GetKerning('A', 'V'), -2.0f));

        // The other order is its own pair.
        Assert.True(Near(font.GetKerning('V', 'A'), -1.0f));

        // An unkerned pair is zero.
        Assert.True(Near(font.GetKerning('A', 'B'), 0.0f));
        Assert.Equal(2, font.Kerning.Count);
    }

    /// The packed key masks the second codepoint through unsigned. A negative one would otherwise
    /// sign extend across the whole key and collide with an unrelated pair.
    [Fact]
    public void APackedKeyDoesNotCollide()
    {
        BakedFont font = new BakedFont();
        font.SetKerning(1, -1, 5.0f);
        font.SetKerning(0, -1, 7.0f);
        font.SetKerning(1, 0, 9.0f);

        Assert.True(Near(font.GetKerning(1, -1), 5.0f));
        Assert.True(Near(font.GetKerning(0, -1), 7.0f));
        Assert.True(Near(font.GetKerning(1, 0), 9.0f));

        // Three distinct pairs, three entries.
        Assert.Equal(3, font.Kerning.Count);
    }

    [Fact]
    public void MeasuringAppliesKerning()
    {
        BakedFont font = new BakedFont();
        font.SetGlyph('A', Glyph('A', 10.0f));
        font.SetGlyph('V', Glyph('V', 10.0f));
        font.SetKerning('A', 'V', -3.0f);

        // Two advances less the kerning.
        Assert.True(Near(font.MeasureString("AV"), 17.0f));

        // The other order is unkerned here.
        Assert.True(Near(font.MeasureString("VA"), 20.0f));

        // One glyph has no pair to kern.
        Assert.True(Near(font.MeasureString("A"), 10.0f));
        Assert.True(Near(font.MeasureString(""), 0.0f));
    }

    [Fact]
    public void MeasuringAlsoLaysOut()
    {
        BakedFont font = new BakedFont();
        GlyphInfo a = Glyph('A', 10.0f);

        // The font's glyph ids, not the codepoints.
        a.GlyphIndex = 36;
        GlyphInfo v = Glyph('V', 10.0f);
        v.GlyphIndex = 57;
        font.SetGlyph('A', a);
        font.SetGlyph('V', v);
        font.SetKerning('A', 'V', -3.0f);

        List<GlyphPosition> positions = [];
        float width = font.MeasureString("AV", positions);

        Assert.Equal(2, positions.Count);
        Assert.True(Near(positions[0].X, 0.0f));

        // The second sits after the advance and the kerning.
        Assert.True(Near(positions[1].X, 7.0f));

        // The glyph each draws with.
        Assert.Equal(36, positions[0].GlyphId);
        Assert.Equal(57, positions[1].GlyphId);
        Assert.True(Near(positions[0].Advance, 10.0f));

        // And the total agrees with the measurement.
        Assert.True(Near(width, 17.0f));
    }

    /// Text whose codepoints are not one unit each advances the index correctly, so the positions
    /// report offsets into the caller's string.
    ///
    /// The Beef walked UTF-8 and used the euro sign, which is three BYTES. A C# string is UTF-16,
    /// where the euro is a single char and proves nothing, so the case that carries the Beef's
    /// point here is a codepoint above the BMP: one scalar, two chars. The euro stays as well,
    /// since it is the character the Beef's case named.
    [Fact]
    public void MeasuringWalksMultiUnitCodepoints()
    {
        BakedFont font = new BakedFont();

        // The euro sign, three bytes in UTF-8 and one char in UTF-16.
        GlyphInfo euro = Glyph(0x20AC, 8.0f);
        euro.GlyphIndex = 200;

        // A musical symbol above the BMP: one scalar, a surrogate PAIR in UTF-16.
        GlyphInfo clef = Glyph(0x1D11E, 6.0f);
        clef.GlyphIndex = 300;
        GlyphInfo a = Glyph('A', 10.0f);
        a.GlyphIndex = 36;
        font.SetGlyph(0x20AC, euro);
        font.SetGlyph(0x1D11E, clef);
        font.SetGlyph('A', a);

        List<GlyphPosition> positions = [];
        float width = font.MeasureString("€A", positions);

        // Two glyphs, not four bytes' worth.
        Assert.Equal(2, positions.Count);
        Assert.Equal(200, positions[0].GlyphId);
        Assert.Equal(36, positions[1].GlyphId);
        Assert.True(Near(width, 18.0f));

        // And the surrogate pair is ONE glyph, not two: a per-char walk would read each half as
        // its own unbaked codepoint and measure nothing at all.
        List<GlyphPosition> wide = [];
        float wideWidth = font.MeasureString("\U0001D11EA", wide);
        Assert.Equal(2, wide.Count);
        Assert.Equal(300, wide[0].GlyphId);
        Assert.Equal(36, wide[1].GlyphId);
        Assert.True(Near(wideWidth, 16.0f));

        // The cluster of the second glyph is its index in glyphs, as the Beef's was.
        Assert.Equal(1, wide[1].Cluster);
    }

    /// A hot reload refills the SAME object, because a CachedFont, a shaper and every proxy hold
    /// it; replacing it would mean finding them all.
    [Fact]
    public void ClearForReloadEmptiesInPlace()
    {
        BakedFont font = new BakedFont();
        font.SetFamilyName("Before");
        font.SetPixelHeight(32.0f);
        font.SetGlyph('A', Glyph('A', 10.0f));
        font.SetKerning('A', 'V', -2.0f);
        font.SetMetrics(new FontMetrics(20.0f, -5.0f, 2.0f, 32.0f, 1.0f));

        font.ClearForReload();

        Assert.Empty(font.FamilyName);
        Assert.True(Near(font.PixelHeight, 0.0f));
        Assert.False(font.HasGlyph('A'));
        Assert.True(Near(font.GetKerning('A', 'V'), 0.0f));

        // Back to the default metrics, not zeroed.
        Assert.True(Near(font.Metrics.Scale, 1.0f));

        // And it takes a fresh bake.
        font.SetFamilyName("After");
        font.SetGlyph('B', Glyph('B', 5.0f));
        Assert.Equal("After", font.FamilyName);
        Assert.True(font.HasGlyph('B'));
    }

    internal static bool Near(float a, float b, float tolerance = 0.001f) =>
        Abs(a - b) <= tolerance;

    private static GlyphInfo Glyph(int codepoint, float advance)
    {
        GlyphInfo info = new GlyphInfo
        {
            Codepoint = codepoint,
            GlyphIndex = 1,
            AdvanceWidth = advance,
        };

        return info;
    }
}
