using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Fonts;
using Diligent.Imaging;
using Xunit;

namespace Diligent.GUI.Tests;

/// The inline formatter's arithmetic, over layouts built by hand: where a caret stands, which
/// offset a point takes, how a selection falls into boxes, and the face matching a run's font goes
/// through.
///
/// NOT PORTED FROM A BEEF SUITE, and the reason is worth stating. The Beef checks this through
/// TextLayoutTests and BidiTextTests, which load Roboto through a TrueType font service and shape
/// it with HarfBuzz; both of those are ported now, under their own names, and they are the real
/// test of laying text out. This file keeps the name it was written under no longer: it is the
/// arithmetic alone, so it is TextGeometryTests, and TextLayoutTests is the Beef suite's.
///
/// What is here needs no font: the caret and selection geometry reads a layout's glyph runs,
/// whatever put them there, so a layout built by hand exercises it exactly as a laid out one
/// would, and the weight and face matching is CSS's table lookup. Both are where this code is
/// wrong if it is wrong, and neither is covered by anything else yet.
public class TextGeometryTests
{
    /// A service with a fixed set of family names and no fonts behind them, which is all the face
    /// matching asks of one.
    private sealed class NamedFamilies : IFontService
    {
        private readonly HashSet<string> m_families;

        public NamedFamilies(params string[] families) =>
            m_families = new HashSet<string>(families, StringComparer.Ordinal);

        public string DefaultFontFamily => "Roboto";

        public bool HasFamily(string familyName) => m_families.Contains(familyName);

        public CachedFont? GetFont(float pixelHeight) => null;

        public CachedFont? GetFont(string familyName, float pixelHeight) => null;

        public ImageData? GetAtlasTexture(CachedFont? font) => null;

        public ImageData? GetAtlasTexture(string familyName, float pixelHeight) => null;

        public void ReleaseFont(CachedFont? font)
        {
        }
    }

    /// One glyph run on a line, each glyph one code unit wide unless `span` says otherwise.
    private static LaidOutGlyphs Run(int line, int textStart, float x, float advance, int count,
        bool rightToLeft = false, int span = 1)
    {
        LaidOutGlyphs run = new LaidOutGlyphs
        {
            Line = line,
            Run = 0,
            X = x,
            Baseline = 10.0f,
            Width = advance * count,
            TextStart = textStart,
            TextEnd = textStart + (count * span),
        };

        for (int g = 0; g < count; g++)
        {
            // Right to left, the first glyph of the text sits furthest right.
            float at = rightToLeft ? (x + (advance * (count - 1 - g))) : (x + (advance * g));
            run.Glyphs.Add(new GlyphPosition
            {
                Cluster = g,
                X = at,
                Y = 10.0f,
                Advance = advance,
                RightToLeft = rightToLeft,
            });
            run.GlyphStart.Add(textStart + (g * span));
            run.GlyphEnd.Add(textStart + ((g + 1) * span));
        }

        return run;
    }

    private static LaidOutLine Line(int start, int end, float width, float top = 0.0f,
        bool rightToLeft = false) => new LaidOutLine
        {
            Top = top,
            Height = 20.0f,
            Baseline = top + 15.0f,
            Left = 0.0f,
            Width = width,
            Start = start,
            End = end,
            RightToLeft = rightToLeft,
        };

    [Fact]
    public void ACaretStandsAtAGlyphsLeadingEdge()
    {
        // "abcd", four glyphs ten wide from x = 0.
        TextLayout layout = new TextLayout { Text = "abcd" };
        layout.Lines.Add(Line(0, 4, 40.0f));
        layout.GlyphRuns.Add(Run(0, 0, 0.0f, 10.0f, 4));

        Assert.Equal(0.0f, layout.CaretX(0));
        Assert.Equal(10.0f, layout.CaretX(1));
        Assert.Equal(30.0f, layout.CaretX(3));

        // Past the last glyph the caret is at its trailing edge.
        Assert.Equal(40.0f, layout.CaretX(4));
    }

    [Fact]
    public void ACaretInsideALigatureTakesItsShareOfTheAdvance()
    {
        // One glyph twenty wide standing for two code units, as "fi" does.
        TextLayout layout = new TextLayout { Text = "fi" };
        layout.Lines.Add(Line(0, 2, 20.0f));
        layout.GlyphRuns.Add(Run(0, 0, 0.0f, 20.0f, 1, span: 2));

        Assert.Equal(0.0f, layout.CaretX(0));

        // Halfway through the two units it is halfway across the glyph.
        Assert.Equal(10.0f, layout.CaretX(1));
        Assert.Equal(20.0f, layout.CaretX(2));
    }

    [Fact]
    public void ARightToLeftGlyphsStartIsOnItsRight()
    {
        TextLayout layout = new TextLayout { Text = "abc" };
        layout.Lines.Add(Line(0, 3, 30.0f, rightToLeft: true));
        layout.GlyphRuns.Add(Run(0, 0, 0.0f, 10.0f, 3, rightToLeft: true));

        // The first character is at the right edge, and reading on moves left.
        Assert.Equal(30.0f, layout.CaretX(0));
        Assert.Equal(20.0f, layout.CaretX(1));
        Assert.Equal(0.0f, layout.CaretX(3));
    }

    [Fact]
    public void APointTakesTheNearestGlyphEdge()
    {
        TextLayout layout = new TextLayout { Text = "abcd" };
        layout.Lines.Add(Line(0, 4, 40.0f));
        layout.GlyphRuns.Add(Run(0, 0, 0.0f, 10.0f, 4));

        Assert.Equal(0, layout.OffsetOnLine(0, -5.0f));
        Assert.Equal(0, layout.OffsetOnLine(0, 2.0f));

        // Past the middle of a glyph the nearer edge is its trailing one.
        Assert.Equal(1, layout.OffsetOnLine(0, 8.0f));
        Assert.Equal(2, layout.OffsetOnLine(0, 19.0f));
        Assert.Equal(4, layout.OffsetOnLine(0, 100.0f));
    }

    [Fact]
    public void ThePointPicksTheLineUnderItsY()
    {
        TextLayout layout = new TextLayout { Text = "abcd" };
        layout.Lines.Add(Line(0, 2, 20.0f));
        layout.Lines.Add(Line(2, 4, 20.0f, top: 20.0f));
        layout.GlyphRuns.Add(Run(0, 0, 0.0f, 10.0f, 2));
        layout.GlyphRuns.Add(Run(1, 2, 0.0f, 10.0f, 2));

        Assert.Equal(0, layout.OffsetAt(new Float2(0.0f, 5.0f)));
        Assert.Equal(2, layout.OffsetAt(new Float2(0.0f, 25.0f)));

        // Below everything is the last line, above everything the first.
        Assert.Equal(4, layout.OffsetAt(new Float2(100.0f, 500.0f)));
        Assert.Equal(0, layout.OffsetAt(new Float2(0.0f, -50.0f)));

        Assert.Equal(0, layout.LineOf(0));
        Assert.Equal(1, layout.LineOf(3));

        // AT A WRAP the line is the one the offset STARTS, which is the second: offset 2 is both
        // the end of the first line and the start of the second, and a caret there belongs to the
        // line it begins. The first write of this case expected the first line.
        Assert.Equal(1, layout.LineOf(2));
    }

    [Fact]
    public void ASelectionFallsIntoBoxesAndTouchingOnesMerge()
    {
        TextLayout layout = new TextLayout { Text = "abcdef" };
        layout.Lines.Add(Line(0, 6, 60.0f));

        // Two runs side by side: their boxes touch and come back as one.
        layout.GlyphRuns.Add(Run(0, 0, 0.0f, 10.0f, 3));
        layout.GlyphRuns.Add(Run(0, 3, 30.0f, 10.0f, 3));

        List<Float2> ranges = [];
        layout.RangeOnLine(0, 6, 0, ranges);
        Float2 whole = Assert.Single(ranges);
        Assert.Equal(0.0f, whole.X);
        Assert.Equal(60.0f, whole.Y);

        // Part of one glyph is its share of the advance.
        layout.RangeOnLine(0, 1, 0, ranges);
        Float2 one = Assert.Single(ranges);
        Assert.Equal(0.0f, one.X);
        Assert.Equal(10.0f, one.Y);

        // Nothing selected is no boxes at all.
        layout.RangeOnLine(2, 2, 0, ranges);
        Assert.Empty(ranges);
    }

    [Fact]
    public void ALinkIsFoundUnderAPoint()
    {
        TextLayout layout = new TextLayout();
        layout.Lines.Add(Line(0, 4, 40.0f));
        layout.Links.Add(new LaidOutBox
        {
            Rect = new Rectangle(10.0f, 0.0f, 20.0f, 20.0f),
            Run = 7,
            Line = 0,
        });

        Assert.Equal(7, layout.LinkAt(new Float2(15.0f, 10.0f)));

        // Its right and bottom edges are outside it, as a half open rectangle's are.
        Assert.Equal(-1, layout.LinkAt(new Float2(30.0f, 10.0f)));
        Assert.Equal(-1, layout.LinkAt(new Float2(5.0f, 10.0f)));
        Assert.Equal(-1, layout.LinkAt(new Float2(15.0f, 25.0f)));
    }

    [Fact]
    public void TheCaretMovesVisuallyAcrossALineAndOnToTheNext()
    {
        TextLayout layout = new TextLayout { Text = "abcd" };
        layout.Lines.Add(Line(0, 2, 20.0f));
        layout.Lines.Add(Line(2, 4, 20.0f, top: 20.0f));
        layout.GlyphRuns.Add(Run(0, 0, 0.0f, 10.0f, 2));
        layout.GlyphRuns.Add(Run(1, 2, 0.0f, 10.0f, 2));

        Assert.True(layout.OffsetVisually(0, false, 1, out int right, out _));
        Assert.Equal(1, right);

        Assert.True(layout.OffsetVisually(1, false, -1, out int left, out _));
        Assert.Equal(0, left);

        // Offset 2 begins the second line, so stepping right from it stays on that line rather
        // than wrapping: it is already past the wrap.
        Assert.True(layout.OffsetVisually(2, false, 1, out int onward, out _));
        Assert.Equal(3, onward);

        // Stepping LEFT from the start of the second line crosses to the end of the first, and
        // says upstream, which is what puts the caret after the text before it rather than
        // before the text after it.
        Assert.True(layout.OffsetVisually(2, false, -1, out int back, out bool backUp));
        Assert.Equal(2, back);
        Assert.True(backUp);

        // And past the last line's end there is nowhere further to go.
        Assert.False(layout.OffsetVisually(4, false, 1, out _, out _));

        // And there is nowhere to go before the first line's start.
        Assert.False(layout.OffsetVisually(0, false, -1, out int stuck, out bool stuckUp));
        Assert.Equal(0, stuck);
        Assert.False(stuckUp);
    }

    [Fact]
    public void TheWeightOrderIsCssFontsFour()
    {
        Span<ushort> order = stackalloc ushort[9];

        // 400 tries 400 then 500, then down, then above 500.
        TextLayoutDetail.WeightOrder(400, order);
        Assert.Equal([400, 500, 300, 200, 100, 600, 700, 800, 900], order.ToArray());

        // Below 400 goes down first, then up.
        TextLayoutDetail.WeightOrder(300, order);
        Assert.Equal([300, 200, 100, 400, 500, 600, 700, 800, 900], order.ToArray());

        // Above 500 goes up first, then down.
        TextLayoutDetail.WeightOrder(700, order);
        Assert.Equal([700, 800, 900, 600, 500, 400, 300, 200, 100], order.ToArray());
    }

    [Fact]
    public void BolderAndLighterAreCssOwn()
    {
        Assert.Equal(400, TextLayoutDetail.Bolder(100));
        Assert.Equal(700, TextLayoutDetail.Bolder(400));
        Assert.Equal(900, TextLayoutDetail.Bolder(700));

        Assert.Equal(100, TextLayoutDetail.Lighter(400));
        Assert.Equal(400, TextLayoutDetail.Lighter(700));
        Assert.Equal(700, TextLayoutDetail.Lighter(900));

        // The suffix is the weight's common name, as a font file names its face.
        Assert.Equal(string.Empty, TextLayoutDetail.WeightSuffix(400));
        Assert.Equal(" Bold", TextLayoutDetail.WeightSuffix(700));
        Assert.Equal(" Light", TextLayoutDetail.WeightSuffix(300));
    }

    [Fact]
    public void AFaceIsChosenByStyleThenWeightAndWhatIsMissingIsSynthesized()
    {
        TextLayoutDetail.FaceChoice choice = new TextLayoutDetail.FaceChoice();

        // The exact face: no synthesis.
        TextLayoutDetail.ChooseFace(new NamedFamilies("Roboto", "Roboto Bold"), "Roboto", 700,
            false, choice);
        Assert.Equal("Roboto Bold", choice.Face);
        Assert.False(choice.SyntheticBold);
        Assert.False(choice.SyntheticItalic);

        // Bold asked for with only a regular face: the regular, drawn twice.
        TextLayoutDetail.ChooseFace(new NamedFamilies("Roboto"), "Roboto", 700, false, choice);
        Assert.Equal("Roboto", choice.Face);
        Assert.True(choice.SyntheticBold);
        Assert.False(choice.SyntheticItalic);

        // Italic with no italic face: slanted.
        TextLayoutDetail.ChooseFace(new NamedFamilies("Roboto"), "Roboto", 400, true, choice);
        Assert.Equal("Roboto", choice.Face);
        Assert.True(choice.SyntheticItalic);

        // An italic face of ANY weight comes before an upright one of the right weight, which is
        // what CSS asks for.
        TextLayoutDetail.ChooseFace(new NamedFamilies("Roboto", "Roboto Italic", "Roboto Bold"),
            "Roboto", 700, true, choice);
        Assert.Equal("Roboto Italic", choice.Face);
        Assert.True(choice.SyntheticBold);
        Assert.False(choice.SyntheticItalic);

        // A family the service does not have at all is asked for as it is.
        TextLayoutDetail.ChooseFace(new NamedFamilies(), "Nothing", 700, true, choice);
        Assert.Equal("Nothing", choice.Face);
        Assert.True(choice.SyntheticBold);
        Assert.True(choice.SyntheticItalic);
    }

    [Fact]
    public void CodepointsAreCountedAndIndexedInCodeUnits()
    {
        // The Beef counted UTF-8 lead bytes; this counts the chars that are not a low surrogate.
        Assert.Equal(3, TextLayoutDetail.CodepointCount("abc"));
        Assert.Equal(0, TextLayoutDetail.CodepointCount(string.Empty));

        // A clef is one codepoint and two code units.
        Assert.Equal(1, TextLayoutDetail.CodepointCount("\U0001D11E"));
        Assert.Equal(3, TextLayoutDetail.CodepointCount("a\U0001D11Eb"));

        List<int> offsets = [];
        TextLayoutDetail.CodepointOffsets("abc", 0, offsets);
        Assert.Equal([0, 1, 2, 3], offsets);

        // One more entry than codepoints, the last being the end, and a surrogate pair counts
        // once but advances two.
        TextLayoutDetail.CodepointOffsets("a\U0001D11Eb", 100, offsets);
        Assert.Equal([100, 101, 103, 104], offsets);
    }

    [Fact]
    public void AParagraphsDirectionIsItsFirstStrongCharacters()
    {
        // Latin letters read left to right.
        Assert.Equal(0, TextLayoutDetail.FirstStrongDirection(['a', 'b']));

        // Hebrew and Arabic read right to left.
        Assert.Equal(1, TextLayoutDetail.FirstStrongDirection([0x05D0]));
        Assert.Equal(1, TextLayoutDetail.FirstStrongDirection([0x0627]));

        // Digits, spaces and punctuation are not strong, so the first letter after them decides.
        Assert.Equal(1, TextLayoutDetail.FirstStrongDirection(['1', ' ', '!', 0x05D0]));
        Assert.Equal(0, TextLayoutDetail.FirstStrongDirection(['1', ' ', 'a', 0x05D0]));

        // Nothing strong at all: the node's way decides instead, which is what -1 says.
        Assert.Equal(-1, TextLayoutDetail.FirstStrongDirection(['1', '2', ' ']));
        Assert.Equal(-1, TextLayoutDetail.FirstStrongDirection([]));
    }

    [Fact]
    public void AStyleCopiesDeeplyAndALayoutCopiesItsRuns()
    {
        TextLayoutStyle style = new TextLayoutStyle
        {
            Family = "Roboto",
            Size = 24.0f,
            MaxWidth = 100.0f,
            Overflow = TextOverflow.EllipsisMiddle,
        };
        style.Selection.FallbackFamilies = "Noto Sans";
        style.Selection.Weight = 700;

        TextLayoutStyle copy = new TextLayoutStyle();
        copy.Set(style);
        Assert.Equal("Roboto", copy.Family);
        Assert.Equal(24.0f, copy.Size);
        Assert.Equal(TextOverflow.EllipsisMiddle, copy.Overflow);

        // The selection is copied into, not shared: it is the style's own object.
        Assert.Equal("Noto Sans", copy.Selection.FallbackFamilies);
        Assert.Equal(700, copy.Selection.Weight);
        Assert.NotSame(style.Selection, copy.Selection);

        TextLayout layout = new TextLayout { Text = "ab", Width = 20.0f };
        layout.Lines.Add(Line(0, 2, 20.0f));
        layout.GlyphRuns.Add(Run(0, 0, 0.0f, 10.0f, 2));

        TextLayout layoutCopy = new TextLayout();
        layoutCopy.Set(layout);
        Assert.Equal("ab", layoutCopy.Text);
        Assert.Equal(20.0f, layoutCopy.Width);
        Assert.Single(layoutCopy.Lines);

        // Its glyph runs are copies, so changing one does not reach the other.
        LaidOutGlyphs copied = Assert.Single(layoutCopy.GlyphRuns);
        Assert.NotSame(layout.GlyphRuns[0], copied);
        Assert.Equal(2, copied.Glyphs.Count);
        copied.X = 99.0f;
        Assert.Equal(0.0f, layout.GlyphRuns[0].X);
    }

    [Fact]
    public void AFontSelectionKnowsWhenItChoosesNothing()
    {
        FontSelection plain = new FontSelection();
        Assert.True(plain.IsDefault);

        Assert.False(new FontSelection { Weight = 700 }.IsDefault);
        Assert.False(new FontSelection { Italic = true }.IsDefault);
        Assert.False(new FontSelection { FallbackFamilies = "Noto" }.IsDefault);

        // Two that choose the same things are equal, and one that differs is not.
        FontSelection a = new FontSelection { FallbackFamilies = "Noto", Weight = 700 };
        FontSelection b = new FontSelection { FallbackFamilies = "Noto", Weight = 700 };
        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.NotEqual(a, new FontSelection { FallbackFamilies = "Noto", Weight = 400 });
    }
}
