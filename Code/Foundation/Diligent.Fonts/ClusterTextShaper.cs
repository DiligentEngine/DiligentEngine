using System;
using System.Collections.Generic;
using Diligent.Core;
using static Diligent.Core.Math;
using static Diligent.Fonts.TextUtil;

namespace Diligent.Fonts;

/// The shaper UI helpers (hit testing, caret positions, selection rectangles) over GlyphPosition
/// clusters, shared by every shaper backend. Clusters count characters, so they hold for any N to
/// M mapping a shaper makes; a backend implements only the shaping.
public abstract class ClusterTextShaper : ITextShaper
{
    /// How a run reads: from its script (Auto), or as bidi resolved it.
    protected enum RunDirection : byte
    {
        Auto,
        LeftToRight,
        RightToLeft,
    }

    /// Where a glyph's cluster starts on screen: its left, or its right in a right-to-left run.
    public static float LeadingEdge(GlyphPosition glyph) =>
        glyph.RightToLeft ? (glyph.X + glyph.Advance) : glyph.X;

    /// Where a glyph's cluster ends on screen.
    public static float TrailingEdge(GlyphPosition glyph) =>
        glyph.RightToLeft ? glyph.X : (glyph.X + glyph.Advance);

    /// Whether `x` falls in the half of the glyph its cluster ends in.
    public static bool TrailingHalf(GlyphPosition glyph, float x)
    {
        float midpoint = glyph.X + (glyph.Advance * 0.5f);
        return glyph.RightToLeft ? (x < midpoint) : (x >= midpoint);
    }

    /// One line: the text's paragraph levels from the installed bidi resolver (none: one run in
    /// the request's direction), its runs placed in visual order, each shaped by ShapeRun.
    public Result<float, FontLoadResult> Shape(ShapeRequest request,
        List<GlyphPosition> outPositions)
    {
        outPositions.Clear();
        List<uint> codepoints = [];
        List<int> offsets = [];
        DecodeWithOffsets(request.Text, codepoints, offsets);
        BidiLevels levels = new BidiLevels();
        bool resolved = ResolveLevels(request.Direction, codepoints, 0, codepoints.Count, levels);
        return ShapeLine(request, codepoints, offsets, 0, codepoints.Count,
            resolved ? levels : null, request.StartX, request.StartY, outPositions);
    }

    public abstract Result<float, FontLoadResult> ShapeText(IFont font, ReadOnlySpan<char> text,
        List<GlyphPosition> outPositions);

    public abstract Result<float, FontLoadResult> ShapeText(IFont font, ReadOnlySpan<char> text,
        float startX, float startY, List<GlyphPosition> outPositions);

    public abstract Result<float, FontLoadResult> ShapeTextWrapped(IFont font,
        ReadOnlySpan<char> text, float maxWidth, List<GlyphPosition> outPositions);

    public abstract void CollectReachableGlyphs(IFont font, ReadOnlySpan<int> codepoints,
        List<int> outGlyphs);

    // All in characters through clusters (GlyphPosition.Cluster), so they hold for any shaper's
    // N to M mapping; under the basic shaper every cluster is one character and one glyph.

    /// Which cluster a point landed on, in a single line of text.
    public HitTestResult HitTest(IFont font, ReadOnlySpan<GlyphPosition> positions, float x,
        float y)
    {
        if (positions.IsEmpty)
        {
            return new HitTestResult(0, false, false);
        }

        // Before the first character: the caret goes at the start, and it is NOT inside.
        if (x < positions[0].X)
        {
            return HitTestResult.OnCluster(positions[0], false, false);
        }

        foreach (GlyphPosition position in positions)
        {
            if ((x >= position.X) && (x < (position.X + position.Advance)))
            {
                // Past the middle means the caret belongs after this cluster, which is what makes
                // click to place feel like it went where you pointed.
                return HitTestResult.OnCluster(position, TrailingHalf(position, x), true);
            }
        }

        // Past the end: clamped to after the last cluster rather than reported as a miss with no
        // position.
        return HitTestResult.OnCluster(positions[^1], true, false);
    }

    /// The same, over text that has been wrapped: the line is chosen first, then the cluster
    /// within it.
    public HitTestResult HitTestWrapped(IFont font, ReadOnlySpan<GlyphPosition> positions, float x,
        float y, float lineHeight)
    {
        if (positions.IsEmpty)
        {
            return new HitTestResult(0, false, false);
        }

        int targetLine = (lineHeight > 0) ? (int)(y / lineHeight) : 0;
        if (targetLine < 0)
        {
            targetLine = 0;
        }

        int lineStart = -1;
        int lineEnd = -1;
        float currentLineY = positions[0].Y;
        int currentLine = 0;

        for (int i = 0; i < positions.Length; i++)
        {
            // HALF a line of tolerance: the positions carry the y they were laid out at, and
            // comparing against an exact multiple would miss on any rounding.
            if ((i > 0) && (positions[i].Y > (currentLineY + (lineHeight * 0.5f))))
            {
                currentLine++;
                currentLineY = positions[i].Y;
            }

            if (currentLine == targetLine)
            {
                if (lineStart < 0)
                {
                    lineStart = i;
                }

                lineEnd = i;
            }
            else if (currentLine > targetLine)
            {
                break;
            }
        }

        // A click below the last line lands on no line at all, and answers the very end.
        if (lineStart < 0)
        {
            return HitTestResult.OnCluster(positions[^1], true, false, targetLine);
        }

        for (int i = lineStart; i <= lineEnd; i++)
        {
            GlyphPosition position = positions[i];
            if ((x >= position.X) && (x < (position.X + position.Advance)))
            {
                return HitTestResult.OnCluster(position, TrailingHalf(position, x), true,
                    targetLine);
            }
        }

        if (x < positions[lineStart].X)
        {
            return HitTestResult.OnCluster(positions[lineStart], false, false, targetLine);
        }

        return HitTestResult.OnCluster(positions[lineEnd], true, false, targetLine);
    }

    /// Where a caret sits before a character, whatever order the glyphs are drawn in: at the
    /// leading edge of its cluster (left, or right in a right-to-left run); inside a cluster, at
    /// the cluster's; on a character with no glyph (a line break) or past the end, at the trailing
    /// edge of the glyph logically before it.
    public float GetCursorPosition(IFont font, ReadOnlySpan<GlyphPosition> positions,
        int characterIndex)
    {
        if (positions.IsEmpty)
        {
            return 0;
        }

        int exact = -1;
        int inside = -1;
        int before = -1;
        int first = 0;
        for (int i = 0; i < positions.Length; i++)
        {
            GlyphPosition position = positions[i];
            if ((position.Cluster == characterIndex) && (exact < 0))
            {
                exact = i;
            }
            else if ((position.Cluster < characterIndex)
                && (characterIndex < position.ClusterEnd) && (inside < 0))
            {
                inside = i;
            }

            if ((position.ClusterEnd <= characterIndex)
                && ((before < 0) || (position.ClusterEnd > positions[before].ClusterEnd)))
            {
                before = i;
            }

            if (position.Cluster < positions[first].Cluster)
            {
                first = i;
            }
        }

        if (exact >= 0)
        {
            return LeadingEdge(positions[exact]);
        }

        if (inside >= 0)
        {
            return LeadingEdge(positions[inside]);
        }

        if (before >= 0)
        {
            return TrailingEdge(positions[before]);
        }

        return LeadingEdge(positions[first]);
    }

    /// The rectangles to fill for a selection, one per line it spans, over the glyphs whose
    /// clusters fall in the character range.
    public void GetSelectionRects(IFont font, ReadOnlySpan<GlyphPosition> positions,
        SelectionRange selection, float lineHeight, List<FontRect> outRects)
    {
        outRects.Clear();
        if (positions.IsEmpty || selection.IsEmpty)
        {
            return;
        }

        int start = Min(selection.Start, selection.End);
        int end = Max(selection.Start, selection.End);
        bool open = false;
        float lineY = 0;
        float rectStartX = 0;
        float rectEndX = 0;
        foreach (GlyphPosition position in positions)
        {
            if ((position.Cluster < start) || (position.Cluster >= end))
            {
                continue;
            }

            // A change of line closes the current rectangle and starts another.
            if (open && (Abs(position.Y - lineY) > (lineHeight * 0.5f)))
            {
                if (rectEndX > rectStartX)
                {
                    outRects.Add(new FontRect(rectStartX, lineY, rectEndX - rectStartX,
                        lineHeight));
                }

                open = false;
            }

            if (!open)
            {
                open = true;
                lineY = position.Y;
                rectStartX = position.X;
            }

            rectEndX = position.X + position.Advance;
        }

        if (open && (rectEndX > rectStartX))
        {
            outRects.Add(new FontRect(rectStartX, lineY, rectEndX - rectStartX, lineHeight));
        }
    }

    /// The levels of characters [start, end), one paragraph, from the installed resolver, indexed
    /// from `start`; false with none installed.
    protected static bool ResolveLevels(TextDirection baseDirection, List<uint> codepoints,
        int start, int end, BidiLevels outLevels)
    {
        IBidiResolver? resolver = BidiResolverFactory.Resolver;
        if ((resolver is null) || (end <= start))
        {
            return false;
        }

        resolver.Resolve(CollectionsMarshalSpan(codepoints)[start..end], baseDirection, outLevels);
        return outLevels.Levels.Count == (end - start);
    }

    /// The text's codepoints, and each one's code unit offset, with one more: the text's length.
    ///
    /// The Beef's offsets were BYTES, since its strings are UTF-8 and a backend shaper wanted byte
    /// ranges. These are UTF-16 code units, which is what a C# `string` is indexed in; the
    /// codepoints themselves, and so every cluster, are unchanged.
    protected static void DecodeWithOffsets(ReadOnlySpan<char> text, List<uint> outCodepoints,
        List<int> outOffsets)
    {
        outCodepoints.Clear();
        outOffsets.Clear();
        int index = 0;
        while (index < text.Length)
        {
            outOffsets.Add(index);
            outCodepoints.Add(DecodeCodepoint(text, ref index));
        }

        outOffsets.Add(text.Length);
    }

    /// Runs by font: a character takes the first font of the list that has its glyph (the list is
    /// in order of preference); a neutral one stays in the current run's font when that has it, so
    /// runs do not split at spaces; one no font has stays in the current run.
    protected static void ItemizeByFont(ReadOnlySpan<IFont> fonts, List<uint> codepoints,
        List<int> offsets, List<FontRun> outRuns)
    {
        outRuns.Clear();
        if ((codepoints.Count == 0) || fonts.IsEmpty)
        {
            return;
        }

        FontRun run = default;
        for (int i = 0; i < codepoints.Count; i++)
        {
            int font = run.Font;
            if ((i == 0) || !IsNeutral(codepoints[i]) || !FontHas(fonts, font, codepoints[i]))
            {
                for (int candidate = 0; (candidate < fonts.Length) && (candidate < 256);
                    candidate++)
                {
                    if (FontHas(fonts, candidate, codepoints[i]))
                    {
                        font = candidate;
                        break;
                    }
                }
            }

            if (i == 0)
            {
                run.Font = (byte)font;
            }
            else if (font != run.Font)
            {
                run.End = i;
                run.OffsetEnd = offsets[i];
                outRuns.Add(run);
                run = default;
                run.Start = i;
                run.OffsetStart = offsets[i];
                run.Font = (byte)font;
            }
        }

        run.End = codepoints.Count;
        run.OffsetEnd = offsets[codepoints.Count];
        outRuns.Add(run);
    }

    /// Lays glyphs laid out left to right from `startX` out right to left over the same width, in
    /// drawing order: a right-to-left request to a shaper that only goes left to right.
    protected static void MirrorLine(List<GlyphPosition> glyphs, int first, float startX,
        float width)
    {
        Span<GlyphPosition> span = System.Runtime.InteropServices.CollectionsMarshal
            .AsSpan(glyphs);
        for (int i = first; i < span.Length; i++)
        {
            span[i].X = startX + width - (span[i].X - startX) - span[i].Advance;
        }

        for (int a = first, b = span.Length; (a + 1) < b; a++, b--)
        {
            (span[a], span[b - 1]) = (span[b - 1], span[a]);
        }
    }

    /// Shapes characters [start, end) of the request's text as one run, appending its glyphs from
    /// (x, y) in drawing order (a right-to-left run's last character first), each glyph marked
    /// RightToLeft when it reads so. Returns the run's advance.
    protected abstract Result<float, FontLoadResult> ShapeRun(ShapeRequest request,
        List<uint> codepoints, List<int> offsets, int start, int end, RunDirection direction,
        float x, float y, List<GlyphPosition> outPositions);

    /// Characters [start, end) laid out on one line from (x, y): with levels (indexed from
    /// `levelBase`), in the visual order of their runs; without, as one run in the request's
    /// direction.
    protected Result<float, FontLoadResult> ShapeLine(ShapeRequest request, List<uint> codepoints,
        List<int> offsets, int start, int end, BidiLevels? levels, float x, float y,
        List<GlyphPosition> outPositions, int levelBase = 0)
    {
        if (levels is null)
        {
            RunDirection direction = request.Direction switch
            {
                TextDirection.LeftToRight => RunDirection.LeftToRight,
                TextDirection.RightToLeft => RunDirection.RightToLeft,
                _ => RunDirection.Auto,
            };

            return ShapeRun(request, codepoints, offsets, start, end, direction, x, y,
                outPositions);
        }

        List<BidiRun> runs = [];
        BidiReorder.ReorderLine(levels, CollectionsMarshalSpan(codepoints)[levelBase..],
            start - levelBase, end - levelBase, runs);

        float startX = x;
        foreach (BidiRun run in runs)
        {
            Result<float, FontLoadResult> advance = ShapeRun(request, codepoints, offsets,
                levelBase + run.Start, levelBase + run.End,
                run.RightToLeft ? RunDirection.RightToLeft : RunDirection.LeftToRight, x, y,
                outPositions);

            if (advance.TryGetError(out FontLoadResult error))
            {
                return error;
            }

            x += advance.Value;
        }

        return x - startX;
    }

    /// A space, a tab, a no-break space, or ASCII digits and punctuation: a character that stays
    /// in the run around it when that run's font has it, so runs do not split at spaces.
    private static bool IsNeutral(uint codepoint) =>
        (codepoint == ' ') || (codepoint == '\t') || (codepoint == 0xA0)
        || ((codepoint >= 0x21) && (codepoint <= 0x40))
        || ((codepoint >= 0x5B) && (codepoint <= 0x60))
        || ((codepoint >= 0x7B) && (codepoint <= 0x7E));

    private static bool FontHas(ReadOnlySpan<IFont> fonts, int font, uint codepoint) =>
        (fonts[font] is not null) && fonts[font].HasGlyph((int)codepoint);

    /// The Beef passed `codepoints.Ptr` into a span. The C# counterpart is the list's own backing
    /// span, which is what lets a subrange be handed to the resolver without copying it.
    private static ReadOnlySpan<uint> CollectionsMarshalSpan(List<uint> codepoints) =>
        System.Runtime.InteropServices.CollectionsMarshal.AsSpan(codepoints);

    /// Characters [Start, End) shaped in one font of the request's list, and their code unit
    /// range.
    protected struct FontRun
    {
        public int Start;
        public int End;
        public int OffsetStart;
        public int OffsetEnd;
        public byte Font;
    }
}
