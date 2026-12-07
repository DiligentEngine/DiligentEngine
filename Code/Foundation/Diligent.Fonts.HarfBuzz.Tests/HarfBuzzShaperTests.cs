using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Fonts.Bidi;
using Diligent.Fonts.DistanceField.Baker;
using Diligent.Fonts.TrueType;
using Xunit;

namespace Diligent.Fonts.HarfBuzz.Tests;

/// The HarfBuzz shaper through ITextShaper: an fi ligature is one glyph over a shared cluster of
/// two characters and hit tests to the right offsets; Arabic joins into fewer glyphs than
/// characters; wrapping keeps a ligature whole; a font with no file falls back to the basic
/// shaper; and installing it changes what a font service hands out.
///
/// In one collection, because installing the shaper, the bidi resolver or a baker touches a
/// process wide factory.
[Collection("FontRegistries")]
public sealed class HarfBuzzShaperTests
{
    [Fact]
    public void FiIsOneGlyphOverTwoCharactersAndHitsAndCaretsGoByItsCluster()
    {
        using TrueTypeFont? font = TestFonts.Load(TestFonts.Roboto);
        Assert.NotNull(font);
        using HarfBuzzTextShaper shaper = new HarfBuzzTextShaper();
        List<GlyphPosition> glyphs = [];
        Assert.True(shaper.ShapeText(font, "office", glyphs).IsOk);

        // o, f, the fi ligature, c, e: five glyphs for six characters.
        Assert.Equal(5, glyphs.Count);
        Assert.Equal(2, glyphs[2].Cluster);
        Assert.Equal(2, glyphs[2].ClusterLength);
        Assert.Equal(4, glyphs[3].Cluster);
        Assert.NotEqual(font.GetGlyphInfo('f').GlyphIndex, glyphs[2].GlyphId);
        Assert.NotEqual(font.GetGlyphInfo('i').GlyphIndex, glyphs[2].GlyphId);

        // Glyph ids are the font's; the ones a codepoint maps to match the basic shaper's.
        Assert.Equal(font.GetGlyphInfo('o').GlyphIndex, glyphs[0].GlyphId);
        Assert.True(Near(glyphs[3].X, glyphs[2].X + glyphs[2].Advance));

        // The trailing half of the ligature puts the caret after both its characters.
        GlyphPosition fi = glyphs[2];
        ReadOnlySpan<GlyphPosition> span = CollectionsMarshal.AsSpan(glyphs);
        Assert.Equal(4, shaper.HitTest(font, span, fi.X + (fi.Advance * 0.9f), 0.0f)
            .InsertionIndex);
        Assert.Equal(2, shaper.HitTest(font, span, fi.X + (fi.Advance * 0.1f), 0.0f)
            .InsertionIndex);
        Assert.True(Near(shaper.GetCursorPosition(font, span, 3), fi.X), "inside it");
    }

    [Fact]
    public void ArabicJoinsIntoFewerGlyphsAndReadsRightToLeft()
    {
        using TrueTypeFont? font = TestFonts.Load(TestFonts.DejaVuMono);
        Assert.NotNull(font);
        using HarfBuzzTextShaper shaper = new HarfBuzzTextShaper();
        List<GlyphPosition> glyphs = [];

        // salaam: seen, lam, alef, meem; lam and alef join into one glyph.
        Assert.True(shaper.ShapeText(font, "سلام", glyphs).IsOk);
        Assert.Equal(3, glyphs.Count);

        // Right to left: the first glyph drawn (leftmost) is the last character's.
        Assert.Equal(3, glyphs[0].Cluster);
        Assert.Equal(0, glyphs[^1].Cluster);

        // The joined forms are not the isolated forms a codepoint maps to.
        Assert.NotEqual(font.GetGlyphInfo(0x0633).GlyphIndex, glyphs[^1].GlyphId);
        foreach (GlyphPosition glyph in glyphs)
        {
            Assert.True(glyph.Advance > 0.0f);
        }
    }

    [Fact]
    public void WrappingBreaksAfterSpacesKeepsTheLigatureWholeAndStartsLinesAtZero()
    {
        using TrueTypeFont? font = TestFonts.Load(TestFonts.Roboto, 20.0f);
        Assert.NotNull(font);
        using HarfBuzzTextShaper shaper = new HarfBuzzTextShaper();
        List<GlyphPosition> one = [];
        Assert.True(shaper.ShapeText(font, "office office", one).IsOk);
        float word = one[4].X + one[4].Advance; // "office"

        List<GlyphPosition> glyphs = [];
        Result<float, FontLoadResult> wrapped = shaper.ShapeTextWrapped(font,
            "office office\noffice", word * 1.5f, glyphs);
        Assert.True(wrapped.IsOk);

        // Three lines: the first word (and its space), the second, then the paragraph after the
        // break.
        float lineHeight = font.Metrics.LineHeight;
        Assert.True(Near(wrapped.Value, lineHeight * 3.0f), $"height {wrapped.Value}");

        int ligatures = 0;
        foreach (GlyphPosition glyph in glyphs)
        {
            if (glyph.ClusterLength == 2)
            {
                ligatures++;
            }

            Assert.True(glyph.X + glyph.Advance <= (word * 1.5f) + 0.5f);
        }

        Assert.Equal(3, ligatures);
        Assert.True(Near(glyphs[0].X, 0.0f));

        // The second "office" starts its own line at x 0, its clusters still counting from the
        // text.
        bool sawSecond = false;
        foreach (GlyphPosition glyph in glyphs)
        {
            if (glyph.Cluster == 7)
            {
                sawSecond = true;
                Assert.True(Near(glyph.X, 0.0f));
                Assert.True(Near(glyph.Y, lineHeight));
            }

            if (glyph.Cluster == 14) // after the break
            {
                Assert.True(Near(glyph.Y, lineHeight * 2.0f));
            }
        }

        Assert.True(sawSecond);
    }

    [Fact]
    public void AFontWithNoFileIsShapedByTheBasicShaper()
    {
        TableFont font = new TableFont();
        using HarfBuzzTextShaper shaper = new HarfBuzzTextShaper();
        List<GlyphPosition> glyphs = [];
        Assert.True(shaper.ShapeText(font, "fi", glyphs).IsOk);
        Assert.Equal(2, glyphs.Count);
        Assert.Equal('f' + 1000, glyphs[0].GlyphId);
        Assert.True(Near(glyphs[1].X, 7.0f));
    }

    [Fact]
    public void InstalledItIsTheShaperAFontServiceHandsOut()
    {
        string? path = TestFonts.FindPath(TestFonts.Roboto);
        Assert.NotNull(path);
        FontLoadOptions options = FontLoadOptions.Default();
        options.PixelHeight = 24.0f;

        HarfBuzzShaping.Install();
        Assert.True(HarfBuzzShaping.IsInstalled);
        try
        {
            using TrueTypeFontService service = new TrueTypeFontService();
            Assert.Equal(FontLoadResult.Success, service.LoadFont("Roboto", path, options));
            CachedFont? font = service.GetFont("Roboto", 24.0f);
            Assert.NotNull(font);
            Assert.NotNull(font.Shaper);
            List<GlyphPosition> glyphs = [];
            Assert.True(font.Shaper.ShapeText(font.Font, "fi", glyphs).IsOk);
            Assert.Single(glyphs);
        }
        finally
        {
            HarfBuzzShaping.Uninstall();
        }

        Assert.False(HarfBuzzShaping.IsInstalled);

        using TrueTypeFontService plain = new TrueTypeFontService();
        Assert.Equal(FontLoadResult.Success, plain.LoadFont("Roboto", path, options));
        CachedFont? basic = plain.GetFont("Roboto", 24.0f);
        Assert.NotNull(basic);
        List<GlyphPosition> unshaped = [];
        Assert.True(basic.Shaper!.ShapeText(basic.Font, "fi", unshaped).IsOk);
        Assert.Equal(2, unshaped.Count);
    }

    [Fact]
    public void InstallingAgainChangesNothing()
    {
        HarfBuzzShaping.Uninstall();
        int before = TextShaperFactory.Count;
        HarfBuzzShaping.Install();
        HarfBuzzShaping.Install();
        Assert.Equal(before + 1, TextShaperFactory.Count);
        HarfBuzzShaping.Uninstall();
        Assert.Equal(before, TextShaperFactory.Count);
    }

    [Fact]
    public void TheGlyphsSubstitutionsReachAreNamedAndBakersBakeThem()
    {
        using TrueTypeFont? font = TestFonts.Load(TestFonts.Roboto);
        Assert.NotNull(font);
        using HarfBuzzTextShaper shaper = new HarfBuzzTextShaper();
        List<GlyphPosition> shaped = [];
        Assert.True(shaper.ShapeText(font, "fi", shaped).IsOk);
        Assert.Single(shaped);
        int ligature = shaped[0].GlyphId;

        // Reachable from f and i: the ligature, which no codepoint maps to.
        List<int> reachable = [];
        shaper.CollectReachableGlyphs(font, (int[])['f', 'i'], reachable);
        Assert.Contains(ligature, reachable);
        Assert.DoesNotContain(font.GetGlyphInfo('f').GlyphIndex, reachable);

        // With HarfBuzz installed, a coverage atlas and a distance-field atlas both hold it.
        TrueTypeFonts.Initialize();
        DistanceFieldFonts.Initialize();
        HarfBuzzShaping.Install();
        try
        {
            FontLoadOptions options = FontLoadOptions.Default();
            options.PixelHeight = 32.0f;

            Result<IFontAtlas, FontLoadResult> coverage =
                FontAtlasBakerFactory.Bake(font, options);
            Assert.True(coverage.IsOk);
            try
            {
                Assert.True(coverage.Value.Contains(ligature));
                Assert.NotEqual(ligature, coverage.Value.GlyphFor('f'));
            }
            finally
            {
                (coverage.Value as IDisposable)?.Dispose();
            }

            FontLoadOptions distanceField = FontLoadOptions.DistanceField();
            distanceField.FirstCodepoint = 'a';
            distanceField.LastCodepoint = 'z';
            Result<IFontAtlas, FontLoadResult> field =
                FontAtlasBakerFactory.Bake(font, distanceField);
            Assert.True(field.IsOk);
            try
            {
                Assert.True(field.Value.Contains(ligature));
            }
            finally
            {
                (field.Value as IDisposable)?.Dispose();
            }
        }
        finally
        {
            HarfBuzzShaping.Uninstall();
        }

        // Without it, the basic shaper reaches nothing more, and the atlas holds only the range.
        FontLoadOptions plainOptions = FontLoadOptions.Default();
        plainOptions.PixelHeight = 32.0f;
        Result<IFontAtlas, FontLoadResult> plain =
            FontAtlasBakerFactory.Bake(font, plainOptions);
        Assert.True(plain.IsOk);
        try
        {
            Assert.False(plain.Value.Contains(ligature));
        }
        finally
        {
            (plain.Value as IDisposable)?.Dispose();
            DistanceFieldFonts.Shutdown();
            TrueTypeFonts.Shutdown();
        }
    }

    [Fact]
    public void ThroughAFontServiceEveryGlyphOfShapedTextHasItsPlaceInTheAtlas()
    {
        string? path = TestFonts.FindPath(TestFonts.Roboto);
        Assert.NotNull(path);
        FontLoadOptions options = FontLoadOptions.Default();
        options.PixelHeight = 24.0f;

        HarfBuzzShaping.Install();
        try
        {
            using TrueTypeFontService service = new TrueTypeFontService();
            Assert.Equal(FontLoadResult.Success, service.LoadFont("Roboto", path, options));
            CachedFont? font = service.GetFont("Roboto", 24.0f);
            Assert.NotNull(font);
            List<GlyphPosition> glyphs = [];
            Assert.True(font.Shaper!.ShapeText(font.Font, "office fluff", glyphs).IsOk);
            Assert.True(glyphs.Count < 12, "the ligatures shaped");

            foreach (GlyphPosition glyph in glyphs)
            {
                float cursor = 0.0f;
                bool drawn = font.Atlas.GetGlyphQuad(glyph.GlyphId, ref cursor, 0.0f, out _);

                // A space draws nothing but advances; everything else, the ligatures too, draws.
                Assert.True(drawn || (glyph.GlyphInfo.Codepoint == ' '),
                    $"glyph {glyph.GlyphId} drawable");
                Assert.True(cursor > 0.0f, "and it advances");
            }
        }
        finally
        {
            HarfBuzzShaping.Uninstall();
        }
    }

    // ---- the widened request: a font list with fallback, a direction, a script, a language ----

    [Fact]
    public void ACharacterNoFontBeforeHasTakesTheNextFontInTheList()
    {
        using TrueTypeFont? roboto = TestFonts.Load(TestFonts.Roboto);
        using TrueTypeFont? dejavu = TestFonts.Load(TestFonts.DejaVuMono);
        Assert.NotNull(roboto);
        Assert.NotNull(dejavu);

        IFont[] fonts = [roboto, dejavu];
        using HarfBuzzTextShaper shaper = new HarfBuzzTextShaper();

        // Roboto has no Arabic.
        ShapeRequest request = new ShapeRequest("a سلام b", fonts);
        List<GlyphPosition> glyphs = [];
        Assert.True(shaper.Shape(request, glyphs).IsOk);

        // a and the space after it in Roboto; the Arabic in DejaVu, with the space after it (a
        // character keeps the run's font when that font has it); b in Roboto again.
        int arabic = 0;
        foreach (GlyphPosition glyph in glyphs)
        {
            bool inDejaVu = (glyph.Cluster >= 2) && (glyph.Cluster <= 6);
            Assert.Equal(inDejaVu ? 1 : 0, glyph.Font);
            if ((glyph.Cluster >= 2) && (glyph.Cluster <= 5))
            {
                arabic++;
            }
        }

        Assert.Equal(3, arabic);

        // Runs follow on, left to right; the Arabic run reads right to left inside itself.
        for (int i = 1; i < glyphs.Count; i++)
        {
            Assert.True(glyphs[i].X >= glyphs[i - 1].X);
        }

        Assert.Equal(7, glyphs[^1].Cluster);
    }

    [Fact]
    public void ARightToLeftRequestReadsRightToLeftAndALanguagePicksItsForms()
    {
        using TrueTypeFont? roboto = TestFonts.Load(TestFonts.Roboto);
        using TrueTypeFont? dejavu = TestFonts.Load(TestFonts.DejaVuMono);
        Assert.NotNull(roboto);
        Assert.NotNull(dejavu);
        using HarfBuzzTextShaper shaper = new HarfBuzzTextShaper();

        IFont[] justRoboto = [roboto];
        ShapeRequest mirrored = new ShapeRequest("abc", justRoboto)
        {
            Direction = TextDirection.RightToLeft,
        };
        List<GlyphPosition> glyphs = [];
        Assert.True(shaper.Shape(mirrored, glyphs).IsOk);
        Assert.Equal(3, glyphs.Count);
        Assert.Equal(2, glyphs[0].Cluster);
        Assert.Equal(0, glyphs[2].Cluster);

        // DejaVu draws a Serbian be differently from the Russian one.
        IFont[] justDejaVu = [dejavu];
        ShapeRequest request = new ShapeRequest("б", justDejaVu);
        List<GlyphPosition> plain = [];
        Assert.True(shaper.Shape(request, plain).IsOk);

        request.Language = "sr";
        List<GlyphPosition> serbian = [];
        Assert.True(shaper.Shape(request, serbian).IsOk);
        Assert.Single(plain);
        Assert.Single(serbian);
        Assert.NotEqual(plain[0].GlyphId, serbian[0].GlyphId);
        Assert.Equal(dejavu.GetGlyphInfo(0x0431).GlyphIndex, plain[0].GlyphId);

        // A script given outright is used for the whole text.
        request.Language = default;
        request.Script = ShapeRequest.ScriptTag("Cyrl");
        List<GlyphPosition> cyrillic = [];
        Assert.True(shaper.Shape(request, cyrillic).IsOk);
        Assert.Single(cyrillic);
    }

    [Fact]
    public void TheBasicShaperTakesTheSameRequestFallingBackByFontAndMirroring()
    {
        using TrueTypeFont? roboto = TestFonts.Load(TestFonts.Roboto);
        using TrueTypeFont? dejavu = TestFonts.Load(TestFonts.DejaVuMono);
        Assert.NotNull(roboto);
        Assert.NotNull(dejavu);

        IFont[] fonts = [roboto, dejavu];
        TrueTypeTextShaper basic = new TrueTypeTextShaper();
        ShapeRequest request = new ShapeRequest("aسb", fonts);
        List<GlyphPosition> glyphs = [];
        Assert.True(basic.Shape(request, glyphs).IsOk);
        Assert.Equal(3, glyphs.Count);
        Assert.Equal(0, glyphs[0].Font);
        Assert.Equal(1, glyphs[1].Font);
        Assert.Equal(1, glyphs[1].Cluster);
        Assert.Equal(0, glyphs[2].Font);

        request.Direction = TextDirection.RightToLeft;
        List<GlyphPosition> mirrored = [];
        Assert.True(basic.Shape(request, mirrored).IsOk);
        Assert.Equal(3, mirrored.Count);
        Assert.Equal(2, mirrored[0].Cluster);
        Assert.True(Near(mirrored[0].X, 0.0f));
        Assert.True(Near(mirrored[2].X + mirrored[2].Advance,
            glyphs[2].X + glyphs[2].Advance));
    }

    /// In a right-to-left run a cluster starts at its right edge: the caret before the first
    /// character is at the right end, the caret at the end at the left, and a hit on a glyph's
    /// right half lands before its cluster.
    [Fact]
    public void CaretsAndHitsReadARightToLeftRunFromTheRight()
    {
        using TrueTypeFont? dejavu = TestFonts.Load(TestFonts.DejaVuMono);
        Assert.NotNull(dejavu);

        IFont[] fonts = [dejavu];
        ShapeRequest request = new ShapeRequest("سلام", fonts)
        {
            Direction = TextDirection.RightToLeft,
        };
        using HarfBuzzTextShaper shaper = new HarfBuzzTextShaper();
        List<GlyphPosition> glyphs = [];
        Assert.True(shaper.Shape(request, glyphs).IsOk);
        Assert.Equal(3, glyphs.Count);
        foreach (GlyphPosition glyph in glyphs)
        {
            Assert.True(glyph.RightToLeft);
        }

        ReadOnlySpan<GlyphPosition> span = CollectionsMarshal.AsSpan(glyphs);
        GlyphPosition seen = glyphs[^1]; // the first character, drawn rightmost
        Assert.Equal(0, seen.Cluster);
        Assert.True(Near(shaper.GetCursorPosition(dejavu, span, 0), seen.X + seen.Advance),
            "the start, at the right");
        Assert.True(Near(shaper.GetCursorPosition(dejavu, span, 4), glyphs[0].X),
            "the end, at the left");
        Assert.Equal(0, shaper.HitTest(dejavu, span, seen.X + (seen.Advance * 0.9f), 0.0f)
            .InsertionIndex);
        Assert.Equal(1, shaper.HitTest(dejavu, span, seen.X + (seen.Advance * 0.1f), 0.0f)
            .InsertionIndex);
    }

    // ---- bidi: a right-to-left paragraph with Latin inside lays out, hit tests and wraps in
    // visual order ----

    [Fact]
    public void TheResolverGivesArabicOddLevelsAndFindsAParagraphsDirection()
    {
        IBidiResolver resolver = BidiAlgorithm.Resolver;
        BidiLevels levels = new BidiLevels();
        uint[] leftToRight = ['a', 'b', ' ', 0x0633, 0x0644, ' ', 'c'];
        resolver.Resolve(leftToRight, TextDirection.Auto, levels);
        Assert.Equal(7, levels.Levels.Count);
        Assert.Equal(0, levels.ParagraphLevel);
        Assert.Equal(0, levels.Levels[0]);
        Assert.Equal(1, levels.Levels[3]);
        Assert.Equal(1, levels.Levels[4]);
        Assert.Equal(0, levels.Levels[6]);

        uint[] rightToLeft = [0x0633, ' ', 'a', 'b', 0x0644];
        resolver.Resolve(rightToLeft, TextDirection.Auto, levels);
        Assert.Equal(1, levels.ParagraphLevel);
        Assert.Equal(2, levels.Levels[2]);
    }

    [Fact]
    public void ARightToLeftParagraphWithLatinInsideReadsRightToLeftAndHitTests()
    {
        using TrueTypeFont? font = TestFonts.Load(TestFonts.DejaVuMono);
        Assert.NotNull(font);
        BidiAlgorithm.Install();
        try
        {
            using HarfBuzzTextShaper shaper = new HarfBuzzTextShaper();
            List<GlyphPosition> glyphs = [];

            // salaam, a space, then "world": an Arabic paragraph.
            Assert.True(shaper.ShapeText(font, "سلام world", glyphs).IsOk);

            float arabicLeft = 1e9f;
            float latinRight = -1e9f;
            float right = 0;
            int seen = -1;
            float wx = 0;
            float dx = 0;
            for (int i = 0; i < glyphs.Count; i++)
            {
                GlyphPosition glyph = glyphs[i];
                if (glyph.Cluster <= 3)
                {
                    arabicLeft = System.Math.Min(arabicLeft, glyph.X);
                    Assert.True(glyph.RightToLeft);
                }

                if (glyph.Cluster >= 5)
                {
                    latinRight = System.Math.Max(latinRight, glyph.X + glyph.Advance);
                }

                if (glyph.Cluster == 0)
                {
                    seen = i;
                }

                if (glyph.Cluster == 5)
                {
                    wx = glyph.X;
                }

                if (glyph.Cluster == 9)
                {
                    dx = glyph.X;
                }

                right = System.Math.Max(right, glyph.X + glyph.Advance);
            }

            Assert.True(latinRight <= arabicLeft + 0.01f,
                "the Latin on the left, the Arabic on the right");
            Assert.True(seen >= 0);
            GlyphPosition first = glyphs[seen];
            Assert.True(Near(first.X + first.Advance, right), "the first character rightmost");
            Assert.True(wx < dx, "world reads left to right inside");

            // The caret before the paragraph is at its right edge; a hit on the right half of
            // its first character puts the caret before it, on the left half after it.
            ReadOnlySpan<GlyphPosition> span = CollectionsMarshal.AsSpan(glyphs);
            Assert.True(Near(shaper.GetCursorPosition(font, span, 0), right));
            Assert.Equal(0, shaper.HitTest(font, span, first.X + (first.Advance * 0.9f), 0.0f)
                .InsertionIndex);
            Assert.Equal(1, shaper.HitTest(font, span, first.X + (first.Advance * 0.1f), 0.0f)
                .InsertionIndex);
        }
        finally
        {
            BidiAlgorithm.Uninstall();
        }
    }

    [Fact]
    public void AWrappedRightToLeftParagraphReordersEachLine()
    {
        using TrueTypeFont? font = TestFonts.Load(TestFonts.DejaVuMono, 20.0f);
        Assert.NotNull(font);
        BidiAlgorithm.Install();
        try
        {
            using HarfBuzzTextShaper shaper = new HarfBuzzTextShaper();

            // Three Arabic words; a width that holds two.
            List<GlyphPosition> one = [];
            Assert.True(shaper.ShapeText(font, "سلام ", one).IsOk);
            float word = 0;
            foreach (GlyphPosition glyph in one)
            {
                word += glyph.Advance;
            }

            List<GlyphPosition> glyphs = [];
            Result<float, FontLoadResult> wrapped = shaper.ShapeTextWrapped(font,
                "سلام سلام سلام",
                word * 2.2f, glyphs);
            Assert.True(wrapped.IsOk);

            float lineHeight = font.Metrics.LineHeight;
            Assert.True(Near(wrapped.Value, lineHeight * 2.0f), $"height {wrapped.Value}");

            // The first word (clusters 0 to 3) is on the first line, to the right of the second.
            float firstLeft = 1e9f;
            float secondRight = -1e9f;
            foreach (GlyphPosition glyph in glyphs)
            {
                if (glyph.Cluster <= 3)
                {
                    Assert.True(Near(glyph.Y, 0.0f));
                    firstLeft = System.Math.Min(firstLeft, glyph.X);
                }

                if ((glyph.Cluster >= 5) && (glyph.Cluster <= 8))
                {
                    Assert.True(Near(glyph.Y, 0.0f));
                    secondRight = System.Math.Max(secondRight, glyph.X + glyph.Advance);
                }

                if (glyph.Cluster >= 10)
                {
                    Assert.True(Near(glyph.Y, lineHeight));
                }
            }

            Assert.True(secondRight <= firstLeft + 0.01f);
        }
        finally
        {
            BidiAlgorithm.Uninstall();
        }
    }

    private static bool Near(float a, float b, float epsilon = 0.01f)
        => System.Math.Abs(a - b) <= epsilon;

    /// A hand-built font: no source data, one glyph per character, glyph id from its table.
    private sealed class TableFont : IFont
    {
        public string FamilyName => "Table";

        public Span<byte> SourceData => default;

        public FontMetrics Metrics => new FontMetrics(10.0f, -3.0f, 0.0f, 13.0f, 1.0f);

        public float PixelHeight => 13.0f;

        public GlyphInfo GetGlyphInfo(int codepoint) => new GlyphInfo
        {
            Codepoint = codepoint,
            GlyphIndex = codepoint + 1000,
            AdvanceWidth = 7.0f,
        };

        public float GetKerning(int firstCodepoint, int secondCodepoint) => 0.0f;

        public bool HasGlyph(int codepoint) => true;

        public float MeasureString(ReadOnlySpan<char> text) => 7.0f * text.Length;

        public float MeasureString(ReadOnlySpan<char> text, List<GlyphPosition> outPositions)
        {
            outPositions.Clear();
            return MeasureString(text);
        }
    }
}

/// The font factories are process global, so everything that touches them runs in one collection
/// rather than in parallel.
[CollectionDefinition("FontRegistries", DisableParallelization = true)]
public sealed class FontRegistriesCollection;
