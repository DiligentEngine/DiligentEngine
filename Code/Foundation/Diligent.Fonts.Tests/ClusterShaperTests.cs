using System;
using System.Collections.Generic;
using Diligent.Core;
using Xunit;
using static Diligent.Core.Math;

namespace Diligent.Fonts.Tests;

/// The helpers every shaper backend shares: hit testing, caret placement, selection rectangles,
/// and the line and run machinery underneath them.
///
/// The Beef left these to its TrueType backend's suite, a module away. They are the most intricate
/// arithmetic in Fonts and the part C# re-expressed in spans and list indices, so they are tested
/// here, where they live.
[Collection(BidiResolverGlobal.Name)]
public class ClusterShaperTests
{
    private static bool Near(float a, float b, float tolerance = 0.001f) => Abs(a - b) <= tolerance;

    /// Clicking the left half of a glyph puts the caret before its cluster, the right half after
    /// it, and a click outside the text is clamped and says it was outside.
    [Fact]
    public void HitTestingPicksTheClusterAndTheHalf()
    {
        LineShaper shaper = new LineShaper();
        StubFont font = new StubFont();
        List<GlyphPosition> positions = [];
        shaper.ShapeText(font, "abc", positions);

        ReadOnlySpan<GlyphPosition> glyphs = System.Runtime.InteropServices.CollectionsMarshal
            .AsSpan(positions);

        // The left half of the first glyph.
        HitTestResult leading = shaper.HitTest(font, glyphs, 2.0f, 0.0f);
        Assert.Equal(0, leading.CharacterIndex);
        Assert.False(leading.IsTrailingHit);
        Assert.True(leading.IsInside);
        Assert.Equal(0, leading.InsertionIndex);

        // The right half of the second.
        HitTestResult trailing = shaper.HitTest(font, glyphs, 35.0f, 0.0f);
        Assert.Equal(1, trailing.CharacterIndex);
        Assert.True(trailing.IsTrailingHit);
        Assert.Equal(2, trailing.InsertionIndex);

        // Exactly the midpoint belongs to the trailing half.
        Assert.True(shaper.HitTest(font, glyphs, 10.0f, 0.0f).IsTrailingHit);

        // Before the start: the caret goes at the start, and it was NOT inside.
        HitTestResult before = shaper.HitTest(font, glyphs, -5.0f, 0.0f);
        Assert.Equal(0, before.InsertionIndex);
        Assert.False(before.IsInside);

        // Past the end: clamped past the last cluster, and not inside either.
        HitTestResult after = shaper.HitTest(font, glyphs, 1000.0f, 0.0f);
        Assert.Equal(3, after.InsertionIndex);
        Assert.False(after.IsInside);

        // Nothing laid out at all still answers rather than throwing.
        HitTestResult nothing = shaper.HitTest(font, default, 10.0f, 0.0f);
        Assert.Equal(0, nothing.CharacterIndex);
        Assert.False(nothing.IsInside);
    }

    /// Over wrapped text the LINE is chosen first, from the y, and then the cluster within it.
    [Fact]
    public void HitTestingWrappedPicksTheLineThenTheCluster()
    {
        LineShaper shaper = new LineShaper();
        StubFont font = new StubFont();
        List<GlyphPosition> positions = [];

        // Two glyphs per line at 20 wide in a 45 wide box.
        Result<float, FontLoadResult> height =
            shaper.ShapeTextWrapped(font, "abcd", 45.0f, positions);
        Assert.True(height.IsOk);

        float lineHeight = font.Metrics.LineHeight;
        Assert.True(Near(height.Value, lineHeight * 2.0f));

        ReadOnlySpan<GlyphPosition> glyphs = System.Runtime.InteropServices.CollectionsMarshal
            .AsSpan(positions);
        Assert.Equal(4, glyphs.Length);
        Assert.Equal(0.0f, glyphs[2].X); // the third glyph wrapped
        Assert.True(Near(glyphs[2].Y, lineHeight));

        // The first line.
        Assert.Equal(1, shaper.HitTestWrapped(font, glyphs, 25.0f, 0.0f, lineHeight)
            .CharacterIndex);

        // The second, which is where the y sends it.
        HitTestResult second =
            shaper.HitTestWrapped(font, glyphs, 5.0f, lineHeight + 1.0f, lineHeight);
        Assert.Equal(2, second.CharacterIndex);
        Assert.Equal(1, second.LineIndex);

        // Below the last line: the very end, and not inside.
        HitTestResult below =
            shaper.HitTestWrapped(font, glyphs, 5.0f, lineHeight * 9.0f, lineHeight);
        Assert.Equal(4, below.InsertionIndex);
        Assert.False(below.IsInside);

        // Left of a line's first glyph, and right of its last: clamped to that line's ends.
        Assert.Equal(2, shaper
            .HitTestWrapped(font, glyphs, -50.0f, lineHeight + 1.0f, lineHeight).InsertionIndex);
        Assert.Equal(4, shaper
            .HitTestWrapped(font, glyphs, 500.0f, lineHeight + 1.0f, lineHeight).InsertionIndex);

        // A negative y is the first line rather than a negative line index.
        Assert.Equal(0, shaper.HitTestWrapped(font, glyphs, 5.0f, -100.0f, lineHeight).LineIndex);
    }

    /// A caret sits at the leading edge of the cluster it is before, and at the trailing edge of
    /// the glyph logically before it once there is no cluster left.
    [Fact]
    public void TheCaretSitsAtTheEdgeOfItsCluster()
    {
        LineShaper shaper = new LineShaper();
        StubFont font = new StubFont();
        List<GlyphPosition> positions = [];
        shaper.ShapeText(font, "abc", positions);
        ReadOnlySpan<GlyphPosition> glyphs = System.Runtime.InteropServices.CollectionsMarshal
            .AsSpan(positions);

        Assert.Equal(0.0f, shaper.GetCursorPosition(font, glyphs, 0));
        Assert.Equal(20.0f, shaper.GetCursorPosition(font, glyphs, 1));
        Assert.Equal(40.0f, shaper.GetCursorPosition(font, glyphs, 2));

        // Past the end: the trailing edge of the last glyph.
        Assert.Equal(60.0f, shaper.GetCursorPosition(font, glyphs, 3));
        Assert.Equal(60.0f, shaper.GetCursorPosition(font, glyphs, 99));

        // Nothing laid out: the origin.
        Assert.Equal(0.0f, shaper.GetCursorPosition(font, default, 0));
    }

    /// Inside a cluster of several characters (a ligature) the caret goes to the cluster's own
    /// leading edge, because there is nowhere between its characters to put it.
    [Fact]
    public void ACaretInsideALigatureGoesToTheClustersEdge()
    {
        LineShaper shaper = new LineShaper();
        StubFont font = new StubFont();

        // One glyph covering characters 1 to 3.
        List<GlyphPosition> positions =
        [
            new GlyphPosition { Cluster = 0, X = 0.0f, Advance = 20.0f },
            new GlyphPosition { Cluster = 1, ClusterLength = 3, X = 20.0f, Advance = 30.0f },
            new GlyphPosition { Cluster = 4, X = 50.0f, Advance = 20.0f },
        ];

        ReadOnlySpan<GlyphPosition> glyphs = System.Runtime.InteropServices.CollectionsMarshal
            .AsSpan(positions);

        Assert.Equal(20.0f, shaper.GetCursorPosition(font, glyphs, 1));
        Assert.Equal(20.0f, shaper.GetCursorPosition(font, glyphs, 2)); // inside the ligature
        Assert.Equal(20.0f, shaper.GetCursorPosition(font, glyphs, 3));
        Assert.Equal(50.0f, shaper.GetCursorPosition(font, glyphs, 4));
    }

    /// In a right-to-left run a cluster's leading edge is on its RIGHT, and the trailing half of a
    /// glyph is its left half.
    [Fact]
    public void AnEdgeAndAHalfFollowTheRunsDirection()
    {
        GlyphPosition leftToRight = new GlyphPosition { X = 10.0f, Advance = 20.0f };
        Assert.Equal(10.0f, ClusterTextShaper.LeadingEdge(leftToRight));
        Assert.Equal(30.0f, ClusterTextShaper.TrailingEdge(leftToRight));
        Assert.False(ClusterTextShaper.TrailingHalf(leftToRight, 15.0f));
        Assert.True(ClusterTextShaper.TrailingHalf(leftToRight, 25.0f));

        GlyphPosition rightToLeft = new GlyphPosition
        {
            X = 10.0f,
            Advance = 20.0f,
            RightToLeft = true,
        };

        Assert.Equal(30.0f, ClusterTextShaper.LeadingEdge(rightToLeft));
        Assert.Equal(10.0f, ClusterTextShaper.TrailingEdge(rightToLeft));
        Assert.True(ClusterTextShaper.TrailingHalf(rightToLeft, 15.0f));
        Assert.False(ClusterTextShaper.TrailingHalf(rightToLeft, 25.0f));
    }

    /// A selection is one rectangle per line it spans, over the glyphs whose clusters fall in the
    /// range, and the end of the range is excluded.
    [Fact]
    public void ASelectionIsOneRectanglePerLine()
    {
        LineShaper shaper = new LineShaper();
        StubFont font = new StubFont();
        List<GlyphPosition> positions = [];
        float lineHeight = font.Metrics.LineHeight;
        shaper.ShapeTextWrapped(font, "abcd", 45.0f, positions);
        ReadOnlySpan<GlyphPosition> glyphs = System.Runtime.InteropServices.CollectionsMarshal
            .AsSpan(positions);

        List<FontRect> rects = [];

        // Within one line.
        shaper.GetSelectionRects(font, glyphs, new SelectionRange(0, 2), lineHeight, rects);
        Assert.Single(rects);
        Assert.Equal(0.0f, rects[0].X);
        Assert.Equal(40.0f, rects[0].Width);
        Assert.Equal(lineHeight, rects[0].Height);

        // Across the wrap: one rectangle per line.
        shaper.GetSelectionRects(font, glyphs, new SelectionRange(1, 4), lineHeight, rects);
        Assert.Equal(2, rects.Count);
        Assert.Equal(20.0f, rects[0].X);
        Assert.Equal(20.0f, rects[0].Width);
        Assert.Equal(0.0f, rects[1].X);
        Assert.Equal(40.0f, rects[1].Width);

        // An empty selection selects nothing, and so fills nothing.
        shaper.GetSelectionRects(font, glyphs, new SelectionRange(2, 2), lineHeight, rects);
        Assert.Empty(rects);

        // Nothing laid out: nothing to fill, and the list is still cleared.
        rects.Add(default);
        shaper.GetSelectionRects(font, default, new SelectionRange(0, 2), lineHeight, rects);
        Assert.Empty(rects);
    }

    /// With no resolver installed a line is ONE run in the request's own direction, which is what
    /// keeps text drawing in a build that ships no Unicode data.
    [Fact]
    public void WithoutAResolverALineIsOneRunInTheRequestsDirection()
    {
        Assert.Null(BidiResolverFactory.Resolver);

        LineShaper shaper = new LineShaper();
        StubFont font = new StubFont();
        IFont[] fonts = [font];
        List<GlyphPosition> positions = [];

        ShapeRequest request = new ShapeRequest("abc", fonts)
        {
            Direction = TextDirection.RightToLeft,
        };

        Result<float, FontLoadResult> advance = shaper.Shape(request, positions);
        Assert.True(advance.IsOk);
        Assert.Equal(60.0f, advance.Value);
        Assert.Equal([true], shaper.RightToLeftRuns);

        // One right-to-left run, so the last character is leftmost and every glyph says so.
        Assert.Equal(3, positions.Count);
        Assert.Equal(2, positions[0].Cluster);
        Assert.Equal(0.0f, positions[0].X);
        Assert.Equal(0, positions[2].Cluster);
        Assert.Equal(40.0f, positions[2].X);
        Assert.True(positions[0].RightToLeft);
    }

    /// The levels a resolver gives are turned into visual runs, each shaped in its own direction.
    [Fact]
    public void WithAResolverEachRunIsShapedInItsOwnDirection()
    {
        LineShaper shaper = new LineShaper();
        StubFont font = new StubFont();
        IFont[] fonts = [font];
        List<GlyphPosition> positions = [];

        List<uint> codepoints = [];
        List<int> offsets = [];
        LineShaper.DecodeFor("abאב", codepoints, offsets);
        Assert.Equal([0, 1, 2, 3, 4], offsets);

        BidiLevels levels = new BidiLevels();
        levels.Levels.AddRange([0, 0, 1, 1]);

        ShapeRequest request = new ShapeRequest("abאב", fonts);
        Result<float, FontLoadResult> advance = shaper.ShapeLineFor(request, codepoints, offsets,
            0, 4, levels, 0.0f, 0.0f, positions);

        Assert.True(advance.IsOk);
        Assert.Equal(80.0f, advance.Value);
        Assert.Equal([false, true], shaper.RightToLeftRuns);

        // The left to right run first, then the right to left one reversed inside itself.
        Assert.Equal(0, positions[0].Cluster);
        Assert.Equal(1, positions[1].Cluster);
        Assert.Equal(3, positions[2].Cluster);
        Assert.Equal(40.0f, positions[2].X);
        Assert.Equal(2, positions[3].Cluster);
        Assert.Equal(60.0f, positions[3].X);
    }

    /// Mirroring lays a left to right line out right to left over the same width, in drawing
    /// order, which is how a one-direction shaper serves a right-to-left run.
    [Fact]
    public void MirroringReversesALineOverItsOwnWidth()
    {
        List<GlyphPosition> glyphs =
        [
            new GlyphPosition { Cluster = 0, X = 100.0f, Advance = 20.0f },
            new GlyphPosition { Cluster = 1, X = 120.0f, Advance = 20.0f },
            new GlyphPosition { Cluster = 2, X = 140.0f, Advance = 20.0f },
        ];

        LineShaper.MirrorFor(glyphs, 0, 100.0f, 60.0f);

        // Drawing order, so the last character comes first and sits leftmost.
        Assert.Equal(2, glyphs[0].Cluster);
        Assert.Equal(100.0f, glyphs[0].X);
        Assert.Equal(1, glyphs[1].Cluster);
        Assert.Equal(120.0f, glyphs[1].X);
        Assert.Equal(0, glyphs[2].Cluster);
        Assert.Equal(140.0f, glyphs[2].X);
    }

    /// Mirroring from an offset leaves the glyphs before it alone, which is what shaping a second
    /// run on the same line needs.
    [Fact]
    public void MirroringFromAnOffsetLeavesTheEarlierGlyphsAlone()
    {
        List<GlyphPosition> glyphs =
        [
            new GlyphPosition { Cluster = 9, X = 0.0f, Advance = 20.0f },
            new GlyphPosition { Cluster = 0, X = 20.0f, Advance = 20.0f },
            new GlyphPosition { Cluster = 1, X = 40.0f, Advance = 20.0f },
        ];

        LineShaper.MirrorFor(glyphs, 1, 20.0f, 40.0f);

        Assert.Equal(9, glyphs[0].Cluster);
        Assert.Equal(0.0f, glyphs[0].X);
        Assert.Equal(1, glyphs[1].Cluster);
        Assert.Equal(20.0f, glyphs[1].X);
        Assert.Equal(0, glyphs[2].Cluster);
        Assert.Equal(40.0f, glyphs[2].X);
    }

    /// A character takes the first font of the list that has its glyph; a space stays in the run
    /// around it when that run's font has it, so runs do not split at every space.
    [Fact]
    public void RunsSplitWhereTheFontChangesAndNotAtSpaces()
    {
        CoveringFont latin = new CoveringFont(c => c < 0x500);
        CoveringFont hebrew = new CoveringFont(c => (c >= 0x590) && (c <= 0x5FF));
        IFont[] fonts = [latin, hebrew];

        List<uint> codepoints = [];
        List<int> offsets = [];
        LineShaper.DecodeFor("ab אב", codepoints, offsets);

        List<LineShaper.FontRunView> runs = [];
        LineShaper.ItemizeFor(fonts, codepoints, offsets, runs);

        Assert.Equal(2, runs.Count);
        Assert.Equal(0, runs[0].Start);
        Assert.Equal(3, runs[0].End); // "ab " stays together: the space is neutral
        Assert.Equal(0, runs[0].Font);
        Assert.Equal(3, runs[1].Start);
        Assert.Equal(5, runs[1].End);
        Assert.Equal(1, runs[1].Font);

        // The offsets a run carries are the code unit range of its characters.
        Assert.Equal(0, runs[0].OffsetStart);
        Assert.Equal(3, runs[0].OffsetEnd);
        Assert.Equal(5, runs[1].OffsetEnd);
    }

    /// A character no font in the list has stays in the run it is in, rather than starting one of
    /// its own for a font that cannot draw it either.
    [Fact]
    public void ACharacterNoFontHasStaysInTheRunItIsIn()
    {
        CoveringFont latin = new CoveringFont(c => c < 0x80);
        IFont[] fonts = [latin];

        List<uint> codepoints = [];
        List<int> offsets = [];
        LineShaper.DecodeFor("aאb", codepoints, offsets);

        List<LineShaper.FontRunView> runs = [];
        LineShaper.ItemizeFor(fonts, codepoints, offsets, runs);

        Assert.Single(runs);
        Assert.Equal(0, runs[0].Start);
        Assert.Equal(3, runs[0].End);

        // No text, or no fonts, is no run at all.
        List<uint> none = [];
        List<int> noOffsets = [0];
        LineShaper.ItemizeFor(fonts, none, noOffsets, runs);
        Assert.Empty(runs);
        LineShaper.ItemizeFor(default, codepoints, offsets, runs);
        Assert.Empty(runs);
    }

    /// A font that covers whatever a predicate says, so itemisation can be driven without a real
    /// typeface.
    private sealed class CoveringFont : StubFont
    {
        private readonly Func<uint, bool> m_covers;

        public CoveringFont(Func<uint, bool> covers) => m_covers = covers;

        public override bool HasGlyph(int codepoint) => m_covers((uint)codepoint);
    }
}
