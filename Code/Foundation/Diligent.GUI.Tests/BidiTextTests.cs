using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Fonts;
using Diligent.Fonts.Bidi;
using Diligent.Fonts.TrueType;
using Xunit;

namespace Diligent.GUI.Tests;

/// Caret places that run against the text's own order, as a right-to-left line's do.
internal sealed class ReversedCaretPlaces : ITextCaretPlaces
{
    public int Size { get; set; }

    public bool RightToLeft { get; set; } = true;

    public bool OffsetVisually(int offset, bool upstream, int step, out int outOffset,
        out bool outUpstream)
    {
        outOffset = offset;
        outUpstream = false;
        if ((step > 0) ? (offset == 0) : (offset >= Size))
        {
            return false;
        }

        outOffset = (step > 0) ? (offset - 1) : (offset + 1);
        return true;
    }

    public bool IsRightToLeftAt(int offset) => RightToLeft;
}

/// Bidirectional text: the formatter resolves each paragraph's levels through Foundation's
/// resolver (SheenBidi installed here, as a host does), wraps in logical order, then lays each line
/// out in visual order, each piece shaped the way it reads; start and end alignment follow the
/// paragraph; a caret's x is a glyph's leading edge and a point's offset the nearest edge, both the
/// right way round in right-to-left text, with an affinity where the directions meet; Left and
/// Right step through a line's caret places in visual order; a range is a box per stretch of
/// glyphs side by side. Over DejaVu Sans Mono, which draws Arabic.
///
/// Ported from the Beef's BidiTextTests, all twelve of its cases. EVERY OFFSET IN IT WAS
/// RE-DERIVED: the Beef counted UTF-8 bytes, so its Arabic word spanned eight, and here it spans
/// four code units. The letters, the glyphs and therefore every caret place are the same, which is
/// why the step counts did not move while the offsets all did.
public class BidiTextTests
{
    /// Salaam: four letters, four code units here where the Beef counted eight bytes.
    private const string Word = "سلام";

    [Fact]
    public void ARightToLeftParagraphRunsFromTheRightItsFirstWordRightmostEachGlyphReadRightToLeft()
    {
        using TrueTypeFontService font = DejaVu();
        BidiAlgorithm.Install();
        try
        {
            // The first word is 0 to 4, a space, the second 5 to 9.
            string text = Word + " " + Word;
            TextLayout layout = Lay(text, Style(font, TextDirection.RightToLeft));

            Assert.Single(layout.Lines);
            Assert.True(layout.Lines[0].RightToLeft);
            Assert.True(LeftOf(layout, 0, 4) > LeftOf(layout, 5, 9));
            foreach (LaidOutGlyphs run in layout.GlyphRuns)
            {
                foreach (GlyphPosition g in run.Glyphs)
                {
                    Assert.True(g.RightToLeft);
                }
            }

            // Its first letter on its right.
            Assert.True(LeftOf(layout, 0, 1) > LeftOf(layout, 3, 4));
        }
        finally
        {
            BidiAlgorithm.Uninstall();
        }
    }

    [Fact]
    public void LatinInsideARightToLeftParagraphReadsLeftToRightToTheArabicsLeft()
    {
        using TrueTypeFontService font = DejaVu();
        BidiAlgorithm.Install();
        try
        {
            // Arabic 0 to 4; hello 5 to 10; world 11 to 16.
            string text = Word + " hello world";
            TextLayout layout = Lay(text, Style(font, TextDirection.RightToLeft));

            Assert.True(LeftOf(layout, 5, 10) < LeftOf(layout, 0, 4));
            Assert.True(LeftOf(layout, 5, 10) < LeftOf(layout, 11, 16));
            Assert.True(LeftOf(layout, 11, 16) < LeftOf(layout, 0, 4));
        }
        finally
        {
            BidiAlgorithm.Uninstall();
        }
    }

    [Fact]
    public void AnArabicWordInsideALeftToRightParagraphKeepsItsPlaceAndReadsRightToLeft()
    {
        using TrueTypeFontService font = DejaVu();
        BidiAlgorithm.Install();
        try
        {
            // The a is 0, the Arabic 2 to 6, the b 7.
            string text = "a " + Word + " b";
            TextLayout layout = Lay(text, Style(font, TextDirection.LeftToRight));

            Assert.False(layout.Lines[0].RightToLeft);
            Assert.True(LeftOf(layout, 0, 1) < LeftOf(layout, 2, 6));
            Assert.True(LeftOf(layout, 2, 6) < LeftOf(layout, 7, 8));
            Assert.True(LeftOf(layout, 2, 3) > LeftOf(layout, 5, 6));
        }
        finally
        {
            BidiAlgorithm.Uninstall();
        }
    }

    [Fact]
    public void StartAndEndFollowTheParagraphAWrappedRightToLeftParagraphStartsEachLineOnTheRight()
    {
        using TrueTypeFontService font = DejaVu();
        BidiAlgorithm.Install();
        try
        {
            // A word and its space, as the layout shapes them: Salaam's lam and alef join in one
            // glyph, so the width is measured rather than assumed.
            float word = Lay(Word + " " + Word, Style(font, TextDirection.LeftToRight))
                    .Lines[0].Width
                - Lay(Word, Style(font, TextDirection.LeftToRight)).Lines[0].Width;

            string text = Word + " " + Word + " " + Word;
            TextLayoutStyle style = Style(font, TextDirection.RightToLeft, word * 2.5f);
            style.Align = TextHAlign.Start;

            TextLayout layout = Lay(text, style);
            Assert.Equal(2, layout.Lines.Count);
            foreach (LaidOutLine line in layout.Lines)
            {
                Assert.True(TextFixtures.Near(line.Left + line.Width, word * 2.5f));
            }

            // The first line's first word on its right.
            Assert.True(LeftOf(layout, 0, 4) > LeftOf(layout, 5, 9));

            style.Align = TextHAlign.End;
            Assert.True(TextFixtures.Near(Lay(text, style).Lines[0].Left, 0.0f));

            TextLayoutStyle ltr = Style(font, TextDirection.LeftToRight, 300.0f);
            ltr.Align = TextHAlign.Start;
            Assert.True(TextFixtures.Near(Lay("hello", ltr).Lines[0].Left, 0.0f));
        }
        finally
        {
            BidiAlgorithm.Uninstall();
        }
    }

    [Fact]
    public void ACaretStandsAtAGlyphsLeadingEdgeAndAPointFindsTheNearestEdgeTheRightWayRound()
    {
        using TrueTypeFontService font = DejaVu();
        BidiAlgorithm.Install();
        try
        {
            TextLayout layout = Lay(Word, Style(font, TextDirection.RightToLeft));
            LaidOutLine line = layout.Lines[0];
            float right = line.Left + line.Width;

            // Before its first letter: the right edge. After its last: the left.
            Assert.True(TextFixtures.Near(layout.CaretX(0), right));
            Assert.True(TextFixtures.Near(layout.CaretX(4), line.Left));
            Assert.True(layout.CaretX(1) < right);
            Assert.True(layout.CaretX(1) > layout.CaretX(2));

            float y = line.Top + (line.Height * 0.5f);
            Assert.Equal(0, layout.OffsetAt(new Float2(right - 0.5f, y)));
            Assert.Equal(4, layout.OffsetAt(new Float2(line.Left + 0.5f, y)));
        }
        finally
        {
            BidiAlgorithm.Uninstall();
        }
    }

    [Fact]
    public void WithNoResolverARightToLeftParagraphKeepsItsOrderAndStartsOnTheRight()
    {
        using TrueTypeFontService font = DejaVu();
        TextLayoutStyle style = Style(font, TextDirection.RightToLeft, 300.0f);
        style.Align = TextHAlign.Start;

        TextLayout layout = Lay("ab cd", style);
        Assert.True(layout.Lines[0].RightToLeft);
        Assert.True(LeftOf(layout, 0, 2) < LeftOf(layout, 3, 5));
        Assert.True(TextFixtures.Near(layout.Lines[0].Left + layout.Lines[0].Width, 300.0f));
    }

    [Fact]
    public void LeftToRightTextLaysOutTheSameWithTheResolverInstalled()
    {
        using TrueTypeFontService font = DejaVu();
        TextLayout before = Lay("hello [b]bold[/b] world",
            Style(font, TextDirection.LeftToRight, 80.0f));

        BidiAlgorithm.Install();
        try
        {
            TextLayout after = Lay("hello [b]bold[/b] world",
                Style(font, TextDirection.LeftToRight, 80.0f));

            Assert.Equal(before.GlyphRuns.Count, after.GlyphRuns.Count);
            for (int r = 0; r < before.GlyphRuns.Count; r++)
            {
                Assert.Equal(before.GlyphRuns[r].Glyphs.Count, after.GlyphRuns[r].Glyphs.Count);
                for (int g = 0; g < before.GlyphRuns[r].Glyphs.Count; g++)
                {
                    Assert.Equal(before.GlyphRuns[r].Glyphs[g].X, after.GlyphRuns[r].Glyphs[g].X);
                }
            }
        }
        finally
        {
            BidiAlgorithm.Uninstall();
        }
    }

    [Fact]
    public void RightStepsThroughEveryCaretPlaceOfAMixedLineOnceLeftToRight()
    {
        using TrueTypeFontService font = DejaVu();
        BidiAlgorithm.Install();
        try
        {
            // The a is 0, the b 1, the space 2, the Arabic 3 to 7.
            string text = "ab " + Word;
            TextLayout layout = Lay(text, Style(font, TextDirection.LeftToRight));

            int offset = 0;
            bool upstream = false;
            float x = layout.CaretX(offset, upstream);
            int steps = 0;
            while (layout.OffsetVisually(offset, upstream, 1, out int next, out bool nextUpstream))
            {
                float nx = layout.CaretX(next, nextUpstream);
                Assert.True(nx > x);
                x = nx;
                offset = next;
                upstream = nextUpstream;
                Assert.True(++steps < 20);
            }

            // Three Latin edges and the space's, three inside the Arabic, then its right end. The
            // count is in caret places, so it did not change with the encoding.
            Assert.Equal(7, steps);
            Assert.True(TextFixtures.Near(x, layout.Lines[0].Width));

            // The right end is the Arabic's start.
            Assert.Equal(3, offset);

            // And back again, the same places.
            int back = 0;
            while (layout.OffsetVisually(offset, upstream, -1, out int next, out bool nextUpstream))
            {
                offset = next;
                upstream = nextUpstream;
                Assert.True(++back < 20);
            }

            Assert.Equal(7, back);
            Assert.Equal(0, offset);
        }
        finally
        {
            BidiAlgorithm.Uninstall();
        }
    }

    [Fact]
    public void APointsCaretDrawsWhereItWasFoundARangeAcrossDirectionsIsInPieces()
    {
        using TrueTypeFontService font = DejaVu();
        BidiAlgorithm.Install();
        try
        {
            string text = "ab " + Word;
            TextLayout layout = Lay(text, Style(font, TextDirection.LeftToRight));
            LaidOutLine line = layout.Lines[0];

            foreach (LaidOutGlyphs run in layout.GlyphRuns)
            {
                foreach (GlyphPosition g in run.Glyphs)
                {
                    foreach (float edge in (float[])[g.X, g.X + g.Advance])
                    {
                        int at = layout.OffsetAt(new Float2(edge, line.Top + 1.0f),
                            out bool upstream);
                        Assert.True(TextFixtures.Near(layout.CaretX(at, upstream), edge));
                    }
                }
            }

            // "ab ", then the first Arabic letter, which sits at the far right.
            List<Float2> boxes = [];
            layout.RangeOnLine(0, 4, 0, boxes);
            Assert.Equal(2, boxes.Count);
            Assert.True(TextFixtures.Near(boxes[0].X, 0.0f));
            Assert.True(TextFixtures.Near(boxes[1].Y, line.Width));

            // All of it: one box.
            layout.RangeOnLine(0, 7, 0, boxes);
            Assert.Single(boxes);
        }
        finally
        {
            BidiAlgorithm.Uninstall();
        }
    }

    [Fact]
    public void TheModelMovesLeftAndRightAcrossTheViewsCaretPlacesAndStaysAtTheirEnds()
    {
        TextEditModel model = new TextEditModel
        {
            Text = "abcd",
        };
        ReversedCaretPlaces places = new ReversedCaretPlaces
        {
            Size = 4,
        };
        model.SetCaretPlaces(places);
        model.SetCaret(1);

        // Left goes on through the text.
        Assert.True(model.Run(TextEditCommand.MoveLeft));
        Assert.Equal(2, model.Caret);

        Assert.True(model.Run(TextEditCommand.SelectRight));
        Assert.Equal(1, model.Caret);
        Assert.Equal(2, model.Anchor);

        // Nowhere further that way.
        model.SetCaret(0);
        Assert.True(model.Run(TextEditCommand.MoveRight));
        Assert.Equal(0, model.Caret);

        // Without the view, as the text is stored.
        model.SetCaretPlaces(null);
        Assert.True(model.Run(TextEditCommand.MoveRight));
        Assert.Equal(1, model.Caret);
    }

    [Fact]
    public void AClampedRightToLeftParagraphEndsItsLastLinesEllipsisOnTheLeft()
    {
        using TrueTypeFontService font = DejaVu();
        BidiAlgorithm.Install();
        try
        {
            string text = string.Concat(System.Linq.Enumerable.Repeat(Word + " ", 6));
            TextLayoutStyle style = Style(font, TextDirection.RightToLeft, 120.0f);
            style.MaxLines = 1;
            style.Overflow = TextOverflow.Ellipsis;

            TextLayout layout = Lay(text, style);
            Assert.True(layout.Clamped);

            LaidOutGlyphs? ellipsis = null;
            float textLeft = 1.0e9f;
            foreach (LaidOutGlyphs run in layout.GlyphRuns)
            {
                if (run.Run < 0)
                {
                    ellipsis = run;
                }
                else
                {
                    foreach (GlyphPosition g in run.Glyphs)
                    {
                        textLeft = MathF.Min(textLeft, g.X);
                    }
                }
            }

            Assert.NotNull(ellipsis);

            // The end of a right-to-left line is its left.
            Assert.True(ellipsis.X < textLeft);
        }
        finally
        {
            BidiAlgorithm.Uninstall();
        }
    }

    [Fact]
    public void InARightToLeftParagraphAWordToTheLeftIsTheNextOneAndLeftCollapsesASelectionToItsEnd()
    {
        TextEditModel model = new TextEditModel
        {
            Text = "one two three",
        };
        ReversedCaretPlaces places = new ReversedCaretPlaces
        {
            Size = 13,
        };
        model.SetCaretPlaces(places);

        // Before "two".
        model.SetCaret(4);
        Assert.True(model.Run(TextEditCommand.MoveWordLeft));

        // On through the text: past "two".
        Assert.True(model.Caret > 4);

        int past = model.Caret;
        Assert.True(model.Run(TextEditCommand.MoveWordRight));
        Assert.True(model.Caret < past);

        model.SetCaret(4);
        Assert.True(model.Run(TextEditCommand.SelectWordLeft));
        Assert.Equal(4, model.Anchor);
        Assert.True(model.Run(TextEditCommand.MoveLeft));
        Assert.Equal(model.Anchor, model.Caret);

        // The selection's left end is its logical end.
        Assert.True(model.Caret > 4);

        // Deletes keep to the text's order: backward is backward. The caret is after "two".
        model.SetCaret(7);
        Assert.True(model.Run(TextEditCommand.DeleteWordBackward));
        Assert.Equal("one  three", model.Text);

        // Left to right, as before.
        places.RightToLeft = false;
        model.Text = "one two";
        model.SetCaret(4);
        Assert.True(model.Run(TextEditCommand.MoveWordLeft));
        Assert.Equal(0, model.Caret);
    }

    private static TrueTypeFontService DejaVu()
    {
        TrueTypeFontService service = new TrueTypeFontService();
        TextFixtures.Load(service, "DejaVu", TextFixtures.DejaVuMono);
        return service;
    }

    private static TextLayoutStyle Style(TrueTypeFontService font, TextDirection direction,
        float maxWidth = 0.0f)
    {
        TextLayoutStyle style = new TextLayoutStyle
        {
            Font = font.GetFont("DejaVu", 16.0f),
            Family = "DejaVu",
            Size = 16.0f,
            MaxWidth = maxWidth,
            Direction = direction,
        };
        return style;
    }

    private static TextLayout Lay(ReadOnlySpan<char> markup, TextLayoutStyle style)
    {
        TextDocument document = new TextDocument();
        TextMarkup.Parse(markup, document);
        return TextLayout.LayOutText(document, style, new TextLayout());
    }

    /// The left edge of the glyphs drawing [start, end) of the plain text.
    private static float LeftOf(TextLayout layout, int start, int end)
    {
        float left = 1.0e9f;
        foreach (LaidOutGlyphs run in layout.GlyphRuns)
        {
            for (int g = 0; g < run.Glyphs.Count; g++)
            {
                if ((run.GlyphStart[g] >= start) && (run.GlyphEnd[g] <= end))
                {
                    left = MathF.Min(left, run.Glyphs[g].X);
                }
            }
        }

        return left;
    }
}
