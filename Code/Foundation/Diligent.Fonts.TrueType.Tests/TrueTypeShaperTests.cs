using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using Diligent.Core;
using Xunit;

namespace Diligent.Fonts.TrueType.Tests;

/// Laying text out, and the questions an editable control asks of a laid out line.
public sealed class TrueTypeShaperTests
{
    [Fact]
    public void ShapingPlacesEveryGlyphInOrder()
    {
        using TrueTypeFont? font = TestFont.Load();
        Assert.NotNull(font);

        TrueTypeTextShaper shaper = new TrueTypeTextShaper();
        List<GlyphPosition> positions = [];

        Result<float, FontLoadResult> shaped = shaper.ShapeText(font, "Hello", positions);
        Assert.True(shaped.IsOk);
        Assert.Equal(5, positions.Count);
        Assert.Equal(0.0f, positions[0].X);
        for (int i = 1; i < positions.Count; i++)
        {
            Assert.True(positions[i].X > positions[i - 1].X,
                "each sits after the one before");
        }

        Assert.True(shaped.Value > 0);

        // The width is the ADVANCE, so it agrees with measuring the same text.
        Assert.True(System.Math.Abs(shaped.Value - font.MeasureString("Hello")) < 0.01f);
    }

    /// Shaping applies kerning when PLACING each glyph, not only when totalling the width. A
    /// shaper that kerned the cursor but placed glyphs at the unkerned position would still
    /// report the right width, and draw the text wrong.
    [Fact]
    public void ShapingPlacesGlyphsWithTheKerningApplied()
    {
        using TrueTypeFont? font = TestFont.Load();
        Assert.NotNull(font);

        float kern = font.GetKerning('L', 'T');
        Assert.True(kern < 0, "Roboto kerns this pair, so the check below means something");

        TrueTypeTextShaper shaper = new TrueTypeTextShaper();
        List<GlyphPosition> positions = [];
        Assert.True(shaper.ShapeText(font, "LT", positions).IsOk);

        Assert.Equal(2, positions.Count);
        Assert.Equal(0.0f, positions[0].X);
        Assert.True(
            System.Math.Abs(positions[1].X - (font.GetGlyphInfo('L').AdvanceWidth + kern))
                < 0.001f,
            $"the T was placed at {positions[1].X}");

        // And the wrapped path places them the same way, since it walks the text separately.
        List<GlyphPosition> wrapped = [];
        Assert.True(shaper.ShapeTextWrapped(font, "LT", 10000.0f, wrapped).IsOk);
        Assert.True(System.Math.Abs(wrapped[1].X - positions[1].X) < 0.001f,
            "both paths agree");
    }

    /// Shaping from an origin reports the same WIDTH, because a caller measuring a run wants how
    /// wide it is whatever it started from.
    [Fact]
    public void AStartPositionOffsetsWithoutChangingTheWidth()
    {
        using TrueTypeFont? font = TestFont.Load();
        Assert.NotNull(font);

        TrueTypeTextShaper shaper = new TrueTypeTextShaper();
        List<GlyphPosition> atOrigin = [];
        List<GlyphPosition> offset = [];

        Result<float, FontLoadResult> origin = shaper.ShapeText(font, "Hi", atOrigin);
        Result<float, FontLoadResult> moved =
            shaper.ShapeText(font, "Hi", 100.0f, 50.0f, offset);
        Assert.True(origin.IsOk);
        Assert.True(moved.IsOk);

        Assert.True(System.Math.Abs(origin.Value - moved.Value) < 0.001f,
            "the width did not move with it");
        Assert.True(System.Math.Abs(offset[0].X - 100.0f) < 0.001f);
        Assert.True(System.Math.Abs(offset[0].Y - 50.0f) < 0.001f);
        Assert.True(
            System.Math.Abs((offset[1].X - offset[0].X) - (atOrigin[1].X - atOrigin[0].X))
                < 0.001f);
    }

    [Fact]
    public void WrappingBreaksOnWidth()
    {
        using TrueTypeFont? font = TestFont.Load();
        Assert.NotNull(font);

        TrueTypeTextShaper shaper = new TrueTypeTextShaper();
        List<GlyphPosition> positions = [];

        float oneLine = font.MeasureString("word word word word");
        Result<float, FontLoadResult> wrapped = shaper.ShapeTextWrapped(font,
            "word word word word", oneLine * 0.4f, positions);
        Assert.True(wrapped.IsOk);

        Assert.NotEmpty(positions);
        Assert.True(wrapped.Value > font.Metrics.LineHeight, "it took more than one line");

        // Something is on a second line, which is the whole point.
        bool onASecondLine = false;
        foreach (GlyphPosition position in positions)
        {
            if (position.Y > 0.001f)
            {
                onASecondLine = true;
            }
        }

        Assert.True(onASecondLine);

        // And nothing on any line reaches past the width it was given.
        foreach (GlyphPosition position in positions)
        {
            Assert.True((position.X + position.Advance) <= (oneLine * 0.4f) + 0.5f,
                $"a glyph at {position.X} overruns the wrap width");
        }
    }

    /// Wrapping breaks between WORDS, not through them. This is what separates word wrap from
    /// the character wrap that falls out of simply cutting at the width, and nothing above
    /// distinguishes the two: both put something on a second line.
    [Fact]
    public void WrappingBreaksBetweenWordsNotThroughThem()
    {
        using TrueTypeFont? font = TestFont.Load();
        Assert.NotNull(font);

        TrueTypeTextShaper shaper = new TrueTypeTextShaper();
        List<GlyphPosition> positions = [];

        // Room for "aaaa bbbb" but not for the "cccc" after it, so the break has to land on the
        // second space rather than partway through a word.
        const string Text = "aaaa bbbb cccc";
        float width = font.MeasureString("aaaa bbbb ") + font.MeasureString("cc");
        Assert.True(shaper.ShapeTextWrapped(font, Text, width, positions).IsOk);
        Assert.Equal(Text.Length, positions.Count);

        // Reading the codepoints back per line says where the break actually fell.
        StringBuilder firstLine = new StringBuilder();
        StringBuilder secondLine = new StringBuilder();
        float firstY = positions[0].Y;
        foreach (GlyphPosition position in positions)
        {
            StringBuilder line = position.Y == firstY ? firstLine : secondLine;
            line.Append((char)position.GlyphInfo.Codepoint);
        }

        Assert.Equal("aaaa bbbb ", firstLine.ToString());
        Assert.Equal("cccc", secondLine.ToString());
    }

    /// A newline ends the line wherever it is, whether or not the width was reached.
    [Fact]
    public void WrappingHonoursExplicitNewlines()
    {
        using TrueTypeFont? font = TestFont.Load();
        Assert.NotNull(font);

        TrueTypeTextShaper shaper = new TrueTypeTextShaper();
        List<GlyphPosition> positions = [];

        Result<float, FontLoadResult> wrapped =
            shaper.ShapeTextWrapped(font, "a\nb", 10000.0f, positions);
        Assert.True(wrapped.IsOk);

        Assert.Equal(2, positions.Count);
        Assert.Equal(0.0f, positions[0].Y);
        Assert.True(positions[1].Y > positions[0].Y, "the second is on the next line");
        Assert.True(System.Math.Abs(positions[1].X) < 0.001f,
            "and back at the left margin");
        Assert.True(wrapped.Value > font.Metrics.LineHeight);
    }

    /// A carriage return is consumed silently, so CRLF is one break rather than two.
    [Fact]
    public void ACarriageReturnDoesNotDoubleTheBreak()
    {
        using TrueTypeFont? font = TestFont.Load();
        Assert.NotNull(font);

        TrueTypeTextShaper shaper = new TrueTypeTextShaper();
        List<GlyphPosition> unix = [];
        List<GlyphPosition> windows = [];

        Result<float, FontLoadResult> unixHeight =
            shaper.ShapeTextWrapped(font, "a\nb", 10000.0f, unix);
        Result<float, FontLoadResult> windowsHeight =
            shaper.ShapeTextWrapped(font, "a\r\nb", 10000.0f, windows);
        Assert.True(unixHeight.IsOk);
        Assert.True(windowsHeight.IsOk);

        Assert.Equal(unix.Count, windows.Count);
        Assert.True(System.Math.Abs(unixHeight.Value - windowsHeight.Value) < 0.001f,
            "the same number of lines");
        Assert.True(System.Math.Abs(unix[1].Y - windows[1].Y) < 0.001f);
    }

    /// A single word wider than the whole line still has to be placed, or wrapping would loop
    /// forever emitting nothing.
    [Fact]
    public void AWordWiderThanTheLineIsStillPlaced()
    {
        using TrueTypeFont? font = TestFont.Load();
        Assert.NotNull(font);

        TrueTypeTextShaper shaper = new TrueTypeTextShaper();
        List<GlyphPosition> positions = [];

        Assert.True(shaper.ShapeTextWrapped(font, "wwwwwwww", 1.0f, positions).IsOk);
        Assert.Equal(8, positions.Count);

        // And the FIRST one is still on the first line. The guard that stops the endless wrap
        // is `x > 0`: relaxing it to `x >= 0` wraps before placing anything, which opens the
        // text with a blank line and pushes every glyph down one.
        Assert.Equal(0.0f, positions[0].Y);
        Assert.Equal(0.0f, positions[0].X);
    }

    [Fact]
    public void HitTestingFindsTheCharacterAndItsHalf()
    {
        using TrueTypeFont? font = TestFont.Load();
        Assert.NotNull(font);

        TrueTypeTextShaper shaper = new TrueTypeTextShaper();
        List<GlyphPosition> positions = [];
        _ = shaper.ShapeText(font, "Hello", positions);
        ReadOnlySpan<GlyphPosition> span = CollectionsMarshal.AsSpan(positions);

        // The leading half of the second character.
        GlyphPosition second = positions[1];
        HitTestResult leading = shaper.HitTest(font, span,
            second.X + (second.Advance * 0.25f), 0);
        Assert.Equal(1, leading.CharacterIndex);
        Assert.True(leading.IsInside);
        Assert.False(leading.IsTrailingHit);
        Assert.Equal(1, leading.InsertionIndex);

        // And the trailing half.
        HitTestResult trailing = shaper.HitTest(font, span,
            second.X + (second.Advance * 0.75f), 0);
        Assert.Equal(1, trailing.CharacterIndex);
        Assert.True(trailing.IsTrailingHit);
        Assert.Equal(2, trailing.InsertionIndex);
    }

    /// Outside the text the hit is CLAMPED and reported as not inside, so a caller can tell a
    /// click on a character from a click past the end.
    [Fact]
    public void HitTestingClampsOutsideTheText()
    {
        using TrueTypeFont? font = TestFont.Load();
        Assert.NotNull(font);

        TrueTypeTextShaper shaper = new TrueTypeTextShaper();
        List<GlyphPosition> positions = [];
        _ = shaper.ShapeText(font, "Hello", positions);
        ReadOnlySpan<GlyphPosition> span = CollectionsMarshal.AsSpan(positions);

        HitTestResult before = shaper.HitTest(font, span, -50.0f, 0);
        Assert.Equal(0, before.CharacterIndex);
        Assert.False(before.IsInside);
        Assert.Equal(0, before.InsertionIndex);

        HitTestResult after = shaper.HitTest(font, span, 100000.0f, 0);
        Assert.Equal(4, after.CharacterIndex);
        Assert.False(after.IsInside);
        Assert.Equal(5, after.InsertionIndex);
    }

    [Fact]
    public void HitTestingEmptyTextIsHarmless()
    {
        using TrueTypeFont? font = TestFont.Load();
        Assert.NotNull(font);

        TrueTypeTextShaper shaper = new TrueTypeTextShaper();
        HitTestResult result = shaper.HitTest(font, default, 10.0f, 0);
        Assert.Equal(0, result.CharacterIndex);
        Assert.False(result.IsInside);
    }

    /// An index past the end answers the far side of the last character, which is where the
    /// caret goes at the end of a line.
    [Fact]
    public void TheCursorSitsAtTheStartTheEndAndBetween()
    {
        using TrueTypeFont? font = TestFont.Load();
        Assert.NotNull(font);

        TrueTypeTextShaper shaper = new TrueTypeTextShaper();
        List<GlyphPosition> positions = [];
        _ = shaper.ShapeText(font, "Hello", positions);
        ReadOnlySpan<GlyphPosition> span = CollectionsMarshal.AsSpan(positions);

        Assert.Equal(positions[0].X, shaper.GetCursorPosition(font, span, 0));
        Assert.Equal(positions[0].X, shaper.GetCursorPosition(font, span, -5));
        Assert.Equal(positions[2].X, shaper.GetCursorPosition(font, span, 2));

        GlyphPosition last = positions[^1];
        Assert.Equal(last.X + last.Advance, shaper.GetCursorPosition(font, span, 5));
        Assert.Equal(last.X + last.Advance, shaper.GetCursorPosition(font, span, 99));

        Assert.Equal(0.0f, shaper.GetCursorPosition(font, default, 0));
    }

    [Fact]
    public void SelectionRectsCoverExactlyWhatIsSelected()
    {
        using TrueTypeFont? font = TestFont.Load();
        Assert.NotNull(font);

        TrueTypeTextShaper shaper = new TrueTypeTextShaper();
        List<GlyphPosition> positions = [];
        _ = shaper.ShapeText(font, "Hello", positions);
        ReadOnlySpan<GlyphPosition> span = CollectionsMarshal.AsSpan(positions);

        List<FontRect> rects = [];
        shaper.GetSelectionRects(font, span, new SelectionRange(1, 3), 20.0f, rects);

        Assert.Single(rects);
        Assert.True(System.Math.Abs(rects[0].X - positions[1].X) < 0.001f,
            "starting at the first selected");
        GlyphPosition lastSelected = positions[2];
        Assert.True(
            System.Math.Abs(rects[0].Right - (lastSelected.X + lastSelected.Advance)) < 0.001f,
            "and ending past the last, which is half open");
        Assert.True(System.Math.Abs(rects[0].Height - 20.0f) < 0.001f);

        // An empty selection has nothing to fill.
        rects.Clear();
        shaper.GetSelectionRects(font, span, new SelectionRange(2, 2), 20.0f, rects);
        Assert.Empty(rects);

        // A selection reaching past the text is clamped rather than reading past the end.
        rects.Clear();
        shaper.GetSelectionRects(font, span, new SelectionRange(0, 999), 20.0f, rects);
        Assert.Single(rects);
        Assert.True(
            System.Math.Abs(rects[0].Right - (positions[4].X + positions[4].Advance)) < 0.001f);
    }

    /// A wrapped selection is one rectangle per line: the middle of a three line selection is
    /// not one box from the first character to the last.
    [Fact]
    public void AWrappedSelectionIsOneRectPerLine()
    {
        using TrueTypeFont? font = TestFont.Load();
        Assert.NotNull(font);

        TrueTypeTextShaper shaper = new TrueTypeTextShaper();
        List<GlyphPosition> positions = [];
        float width = font.MeasureString("word word word") * 0.4f;
        _ = shaper.ShapeTextWrapped(font, "word word word", width, positions);

        List<FontRect> rects = [];
        shaper.GetSelectionRects(font, CollectionsMarshal.AsSpan(positions),
            new SelectionRange(0, positions.Count), font.Metrics.LineHeight, rects);

        Assert.True(rects.Count >= 2, $"got {rects.Count} rects for wrapped text");
        for (int i = 1; i < rects.Count; i++)
        {
            Assert.True(rects[i].Y > rects[i - 1].Y, "each rectangle is on a later line");
        }
    }

    // ---- Clusters: the UI helpers work in characters through GlyphPosition.Cluster, written
    // down here under the one to one stb shaper before a shaper can map characters to glyphs any
    // other way.

    /// Clusters count CHARACTERS, not code units, and a line break has no glyph.
    ///
    /// The Beef said "not bytes", because its strings were UTF-8 and e acute took two of them
    /// while the euro sign took three. A C# string is UTF-16, so both are one code unit here and
    /// the distinction the case is making is the same one: a cluster counts characters.
    [Fact]
    public void ClustersCountCharactersNotCodeUnitsAndALineBreakHasNoGlyph()
    {
        using TrueTypeFont? font = TestFont.Load();
        Assert.NotNull(font);
        TrueTypeTextShaper shaper = new TrueTypeTextShaper();

        // a, e acute, the euro sign, b.
        List<GlyphPosition> positions = [];
        Assert.True(shaper.ShapeText(font, "aé€b", positions).IsOk);
        Assert.Equal(4, positions.Count);
        for (int i = 0; i < 4; i++)
        {
            Assert.Equal(i, positions[i].Cluster);
            Assert.Equal(1, positions[i].ClusterLength);
            Assert.Equal(0.0f, positions[i].XOffset);
        }

        Assert.Equal(font.GetGlyphInfo(0xE9).GlyphIndex, positions[1].GlyphId);
        Assert.Equal(font.GetGlyphInfo(0x20AC).GlyphIndex, positions[2].GlyphId);

        // "ab\ncd" wrapped: the break is character 2 and draws nothing.
        List<GlyphPosition> lines = [];
        Assert.True(shaper.ShapeTextWrapped(font, "ab\ncd", 1000.0f, lines).IsOk);
        Assert.Equal(4, lines.Count);
        Assert.Equal(1, lines[1].Cluster);
        Assert.Equal(3, lines[2].Cluster);
        Assert.True(lines[2].Y > lines[1].Y);
    }

    /// Hit tests, carets and selections across a line break go by cluster.
    [Fact]
    public void HitTestsCaretsAndSelectionsAcrossALineBreakGoByCluster()
    {
        using TrueTypeFont? font = TestFont.Load();
        Assert.NotNull(font);
        TrueTypeTextShaper shaper = new TrueTypeTextShaper();
        List<GlyphPosition> lines = [];
        Assert.True(shaper.ShapeTextWrapped(font, "ab\ncd", 1000.0f, lines).IsOk);

        ReadOnlySpan<GlyphPosition> span = CollectionsMarshal.AsSpan(lines);
        float lineHeight = font.Metrics.LineHeight;
        GlyphPosition b = lines[1];
        GlyphPosition c = lines[2];

        // The trailing half of b puts the caret before the break; the leading half of c after it.
        Assert.Equal(2, shaper.HitTestWrapped(font, span, b.X + (b.Advance * 0.9f),
            0.1f * lineHeight, lineHeight).InsertionIndex);
        Assert.Equal(3, shaper.HitTestWrapped(font, span, c.X + (c.Advance * 0.1f),
            1.1f * lineHeight, lineHeight).InsertionIndex);

        // Past the end of the first line: before the break.
        Assert.Equal(2, shaper.HitTestWrapped(font, span, 900.0f, 0.1f * lineHeight,
            lineHeight).InsertionIndex);

        // The caret before the break sits at b's end; after it, at c's start.
        Assert.True(
            System.Math.Abs(shaper.GetCursorPosition(font, span, 2) - (b.X + b.Advance))
                < 0.001f);
        Assert.True(System.Math.Abs(shaper.GetCursorPosition(font, span, 3) - c.X) < 0.001f);

        // Characters 1 to 4 (b, the break, c): one rectangle on each line.
        List<FontRect> rects = [];
        shaper.GetSelectionRects(font, span, new SelectionRange(1, 4), lineHeight, rects);
        Assert.Equal(2, rects.Count);
        Assert.True(System.Math.Abs(rects[0].X - b.X) < 0.001f);
        Assert.True(System.Math.Abs(rects[0].Width - b.Advance) < 0.001f);
        Assert.True(System.Math.Abs(rects[1].X - c.X) < 0.001f);
    }

    /// A cluster of several characters, or of several glyphs, is one caret stop: what a real
    /// shaper may produce for "x", a two character ligature, and a base with its mark.
    [Fact]
    public void AClusterOfSeveralCharactersOrGlyphsIsOneCaretStop()
    {
        using TrueTypeFont? font = TestFont.Load();
        Assert.NotNull(font);
        TrueTypeTextShaper shaper = new TrueTypeTextShaper();

        // Glyph 0 is character 0; glyph 1 covers characters 1 and 2; glyphs 2 and 3 share
        // characters 3 and 4.
        List<GlyphPosition> positions = [];
        Glyph(0, 1, 0.0f, 10.0f);
        Glyph(1, 2, 10.0f, 20.0f);
        Glyph(3, 2, 30.0f, 10.0f);
        Glyph(3, 2, 40.0f, 0.0f); // the mark: placed by its offsets, no advance

        ReadOnlySpan<GlyphPosition> span = CollectionsMarshal.AsSpan(positions);

        // The trailing half of the ligature puts the caret after both its characters.
        Assert.Equal(3, shaper.HitTest(font, span, 25.0f, 0.0f).InsertionIndex);
        Assert.Equal(1, shaper.HitTest(font, span, 12.0f, 0.0f).InsertionIndex);

        // Past the end: after the last cluster, both its characters.
        Assert.Equal(5, shaper.HitTest(font, span, 500.0f, 0.0f).InsertionIndex);

        // A caret inside a cluster stands at the cluster's start; after the last one, at the end.
        Assert.Equal(10.0f, shaper.GetCursorPosition(font, span, 2));
        Assert.Equal(30.0f, shaper.GetCursorPosition(font, span, 3));
        Assert.Equal(30.0f, shaper.GetCursorPosition(font, span, 4));
        Assert.Equal(40.0f, shaper.GetCursorPosition(font, span, 5));

        // Selecting the ligature's first character selects its glyph.
        List<FontRect> rects = [];
        shaper.GetSelectionRects(font, span, new SelectionRange(1, 2), 10.0f, rects);
        Assert.Single(rects);
        Assert.Equal(10.0f, rects[0].X);
        Assert.Equal(20.0f, rects[0].Width);

        void Glyph(int cluster, int length, float x, float advance)
            => positions.Add(new GlyphPosition
            {
                Cluster = cluster,
                ClusterLength = length,
                X = x,
                Advance = advance,
            });
    }
}
