using System;
using System.Collections.Generic;
using System.IO;
using Diligent.Core;
using Xunit;

namespace Diligent.Fonts.TrueType.Tests;

/// Parsing a real typeface: metrics, glyphs, kerning and measurement.
public sealed class TrueTypeFontTests
{
    /// The asset has to be findable, or every case below is skipping silently and the suite
    /// would look healthy while testing nothing.
    [Fact]
    public void TheTestFontIsPresent()
    {
        Assert.NotNull(TestFont.FindPath());
    }

    [Fact]
    public void LoadingReadsTheMetrics()
    {
        using TrueTypeFont? font = TestFont.Load();
        Assert.NotNull(font);

        Assert.Equal(32.0f, font.PixelHeight);
        Assert.Equal(TrueTypeCommon.BackendTypeId, font.BackendTypeId);

        FontMetrics metrics = font.Metrics;

        // Relations, not numbers: the numbers are Roboto's.
        Assert.True(metrics.Ascent > 0, "the ascent is above the baseline");
        Assert.True(metrics.Descent < 0,
            "and the descent below it, as the font formats have it");
        Assert.True(metrics.LineHeight > metrics.Ascent, "a line box is taller than its ascent");
        Assert.True(metrics.Scale > 0, "a zero scale would collapse every glyph");

        // Derived from the ascent and the pixel height, so a real font gets real decorations
        // without carrying them.
        Assert.True(metrics.Decorations.UnderlinePosition > 0);
        Assert.True(metrics.Decorations.UnderlineThickness >= 1.0f);
    }

    [Fact]
    public void TheFamilyNameIsReadFromTheNameTable()
    {
        using TrueTypeFont? font = TestFont.Load();
        Assert.NotNull(font);

        string name = font.FamilyName;
        Assert.NotEmpty(name);
        Assert.NotEqual("TrueType Font", name);
        Assert.Contains("Roboto", name, StringComparison.Ordinal);
    }

    [Fact]
    public void GlyphInfoIsReadAndCached()
    {
        using TrueTypeFont? font = TestFont.Load();
        Assert.NotNull(font);

        GlyphInfo a = font.GetGlyphInfo('A');
        Assert.Equal('A', a.Codepoint);
        Assert.True(a.GlyphIndex > 0, "a real glyph, not the missing one");
        Assert.True(a.AdvanceWidth > 0);
        Assert.True(a.HasBitmap, "a letter has something to draw");
        Assert.True((a.BoundingBox.Width > 0) && (a.BoundingBox.Height > 0));

        // Asked again, the cache must answer the same thing.
        GlyphInfo again = font.GetGlyphInfo('A');
        Assert.Equal(a.GlyphIndex, again.GlyphIndex);
        Assert.Equal(a.AdvanceWidth, again.AdvanceWidth);
    }

    /// A space advances and draws nothing, which is NOT the same as a glyph that failed.
    [Fact]
    public void ASpaceAdvancesWithoutABitmap()
    {
        using TrueTypeFont? font = TestFont.Load();
        Assert.NotNull(font);

        GlyphInfo space = font.GetGlyphInfo(' ');
        Assert.True(space.GlyphIndex > 0, "the font has a space");
        Assert.True(space.AdvanceWidth > 0, "and it takes up room");
        Assert.False(space.HasBitmap, "with nothing to draw");
    }

    [Fact]
    public void PrintableAsciiIsPresentAndOddCodepointsAreNot()
    {
        using TrueTypeFont? font = TestFont.Load();
        Assert.NotNull(font);

        for (int codepoint = 32; codepoint <= 126; codepoint++)
        {
            Assert.True(font.HasGlyph(codepoint), $"missing printable ASCII {codepoint}");
        }

        // Far outside anything Roboto covers.
        Assert.False(font.HasGlyph(0x10FFFD), "a private use codepoint is not in this font");

        GlyphInfo missing = font.GetGlyphInfo(0x10FFFD);
        Assert.Equal(0, missing.GlyphIndex);
        Assert.Equal(0, missing.AdvanceWidth);
    }

    [Fact]
    public void MeasuringGrowsWithTheText()
    {
        using TrueTypeFont? font = TestFont.Load();
        Assert.NotNull(font);

        Assert.Equal(0.0f, font.MeasureString(string.Empty));

        float one = font.MeasureString("A");
        float two = font.MeasureString("AA");
        Assert.True(one > 0);
        Assert.True(two > one, "two characters are wider than one");

        // Wider text is wider, which is the only relation that holds for any typeface.
        Assert.True(font.MeasureString("Hello, world") > font.MeasureString("Hello"));
    }

    [Fact]
    public void MeasuringAlsoLaysOutInOrder()
    {
        using TrueTypeFont? font = TestFont.Load();
        Assert.NotNull(font);

        List<GlyphPosition> positions = [];
        float width = font.MeasureString("Hi", positions);

        Assert.Equal(2, positions.Count);

        // Glyph ids: the font's glyph indices for the characters.
        Assert.Equal(font.GetGlyphInfo('H').GlyphIndex, positions[0].GlyphId);
        Assert.Equal(font.GetGlyphInfo('i').GlyphIndex, positions[1].GlyphId);
        Assert.True(positions[0].GlyphId > 0);
        Assert.Equal(0.0f, positions[0].X);
        Assert.True(positions[1].X > positions[0].X, "and the second after it");
        Assert.True(width > positions[1].X, "the total reaches past the last glyph's start");
    }

    /// Two sizes of the same file scale together: the metrics are the font's units times a
    /// scale, so doubling the size roughly doubles them.
    [Fact]
    public void ADifferentSizeScalesTheMetrics()
    {
        using TrueTypeFont? small = TestFont.Load(16.0f);
        using TrueTypeFont? large = TestFont.Load(32.0f);
        Assert.NotNull(small);
        Assert.NotNull(large);

        Assert.True(large.Metrics.Ascent > small.Metrics.Ascent);
        Assert.True(large.MeasureString("Hello") > small.MeasureString("Hello"));

        // Roughly, not exactly: hinting and rounding move the last fraction.
        float ratio = large.MeasureString("Hello") / small.MeasureString("Hello");
        Assert.InRange(ratio, 1.8f, 2.2f);
    }

    /// Nonsense bytes are refused rather than parsed into a font that answers rubbish.
    [Fact]
    public void GarbageIsRefused()
    {
        TrueTypeFontParser parser = new TrueTypeFontParser();

        byte[] garbage = new byte[16];
        for (int i = 0; i < garbage.Length; i++)
        {
            garbage[i] = (byte)(i * 7);
        }

        Assert.True(parser.ParseFromMemory(garbage, FontLoadOptions.Default()).IsError,
            "sixteen arbitrary bytes are not a font");

        Result<IFont, FontLoadResult> empty =
            parser.ParseFromMemory(default, FontLoadOptions.Default());
        Assert.True(empty.IsError);
        Assert.Equal(FontLoadResult.InvalidFormat, empty.Error);

        Result<IFont, FontLoadResult> absent =
            parser.ParseFromFile("no-such-font.ttf", FontLoadOptions.Default());
        Assert.True(absent.IsError);
        Assert.Equal(FontLoadResult.FileNotFound, absent.Error);
    }

    /// Kerning is READ from the font and APPLIED when measuring. Without it text is measured as
    /// if every pair sat at its plain advance, and every laid out run comes out too wide.
    [Fact]
    public void KerningIsReadAndAppliedWhenMeasuring()
    {
        using TrueTypeFont? font = TestFont.Load();
        Assert.NotNull(font);

        // Roboto kerns these; a font that did not would make this test vacuous, so the non-zero
        // check comes first.
        float kern = font.GetKerning('L', 'T');
        Assert.True(kern < 0, $"L/T should tuck together, got {kern}");
        Assert.True(font.GetKerning('P', ',') < 0);

        // A pair that does not kern still reports zero rather than something invented.
        Assert.Equal(0.0f, font.GetKerning('r', 'n'));
        Assert.Equal(0.0f, font.GetKerning('L', 0x1F600));

        // And the measurement uses it: "LT" is NARROWER than its two advances laid end to end,
        // by exactly the kerning.
        float apart = font.GetGlyphInfo('L').AdvanceWidth + font.GetGlyphInfo('T').AdvanceWidth;
        float together = font.MeasureString("LT");
        Assert.True(together < apart, "the pair tucks in");
        Assert.True(System.Math.Abs((apart + kern) - together) < 0.001f, "by exactly the kerning");

        // The laying-out overload has to apply it too, and it is a SEPARATE walk over the text
        // from the one above: the T is placed at the L's advance plus the kerning, not simply at
        // the L's advance.
        List<GlyphPosition> positions = [];
        float laidOutWidth = font.MeasureString("LT", positions);
        Assert.Equal(2, positions.Count);
        Assert.Equal(0.0f, positions[0].X);
        Assert.True(
            System.Math.Abs(positions[1].X - (font.GetGlyphInfo('L').AdvanceWidth + kern)) < 0.001f,
            $"the T sits at {positions[1].X}");
        Assert.True(System.Math.Abs(laidOutWidth - together) < 0.001f, "and both overloads agree");
    }

    /// A glyph drawn on the CPU (the editor's splash, before there is a GPU): its coverage fills
    /// the box the glyph info gives, ink in it, and a space has nothing to draw.
    [Fact]
    public void AGlyphRasterizesIntoItsBox()
    {
        using TrueTypeFont? font = TestFont.Load();
        Assert.NotNull(font);

        List<byte> coverage = [];
        Assert.True(font.RasterizeGlyph('H', coverage, out int width, out int height,
            out int x0, out int y0));

        FontRect bounds = font.GetGlyphInfo('H').BoundingBox;
        Assert.Equal((int)bounds.Width, width);
        Assert.Equal((int)bounds.Height, height);
        Assert.Equal((int)bounds.X, x0);
        Assert.Equal((int)bounds.Y, y0);
        Assert.True(y0 < 0, "an upper case letter stands above the baseline");
        Assert.Equal(width * height, coverage.Count);

        int inked = 0;
        foreach (byte value in coverage)
        {
            if (value == 255)
            {
                inked++;
            }
        }

        Assert.True(inked > 0, "the stems are solid");

        Assert.False(font.RasterizeGlyph(' ', coverage, out _, out _, out _, out _),
            "a space has nothing to draw");
    }

    /// The font lends the file it parsed, for a shaper that reads its tables, and a view at
    /// another size lends the same bytes.
    [Fact]
    public unsafe void AFontLendsItsFile()
    {
        string? path = TestFont.FindPath();
        Assert.NotNull(path);
        byte[] bytes = File.ReadAllBytes(path);

        using TrueTypeFont? font = TestFont.Load();
        Assert.NotNull(font);
        Assert.Equal(bytes.Length, font.SourceData.Length);
        Assert.Equal(bytes[0], font.SourceData[0]);

        // Borrows the font, so the same bytes come back out the other side.
        ScaledFontView view = new ScaledFontView(font, font.PixelHeight * 2.0f);
        fixed (byte* lent = font.SourceData)
        fixed (byte* through = view.SourceData)
        {
            Assert.True(lent == through);
        }
    }

    /// stb_truetype reads offsets from the file without checking them, so a truncated or crafted
    /// font was read past its bytes. The table directory is checked before it sees the data.
    [Fact]
    public void AFontWhoseTablesDoNotFitItsBytesIsRefused()
    {
        string? path = TestFont.FindPath();
        Assert.NotNull(path);
        byte[] whole = File.ReadAllBytes(path);

        Assert.Equal(FontLoadResult.Success, InitializeWith(whole, whole.Length));

        // The directory is there; the tables it names run past the end.
        Assert.Equal(FontLoadResult.InvalidFormat, InitializeWith(whole, whole.Length / 2));

        // Twelve bytes claiming the font's own table count.
        Assert.Equal(FontLoadResult.InvalidFormat, InitializeWith(whole, 12));

        // "ttcf", one font, at an offset far past the end.
        byte[] collection =
        [
            (byte)'t', (byte)'t', (byte)'c', (byte)'f', 0, 1, 0, 0, 0, 0, 0, 1,
            0x7F, 0xFF, 0xFF, 0xFF,
        ];
        using TrueTypeFont font = new TrueTypeFont();
        Assert.Equal(FontLoadResult.InvalidFormat, font.Initialize(collection, 16.0f));

        static FontLoadResult InitializeWith(byte[] whole, int count)
        {
            using TrueTypeFont font = new TrueTypeFont();
            return font.Initialize(whole.AsSpan(0, count), 16.0f);
        }
    }
}
