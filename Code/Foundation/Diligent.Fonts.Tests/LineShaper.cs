using System;
using System.Collections.Generic;
using Diligent.Core;
using static Diligent.Fonts.TextUtil;

namespace Diligent.Fonts.Tests;

/// The simplest concrete shaper there is: one glyph per codepoint, from the first font of the
/// request, each 20 wide.
///
/// It exists so ClusterTextShaper's own helpers can be tested here. The Beef left them to the
/// TrueType backend's suite, which is a module away, and they are the most intricate arithmetic in
/// this one: hit testing, caret placement and selection rectangles over clusters, plus the line
/// and run machinery that C# re-expressed in spans and list indices.
public class LineShaper : ClusterTextShaper
{
    public const float Advance = 20.0f;

    /// One entry per run ShapeRun was called for: whether it was asked for right to left.
    /// RunDirection itself is protected, as the Beef's was, so this is what a test can read.
    public List<bool> RightToLeftRuns { get; } = [];

    public bool Disposed { get; protected set; }

    public override Result<float, FontLoadResult> ShapeText(IFont font, ReadOnlySpan<char> text,
        List<GlyphPosition> outPositions) => ShapeText(font, text, 0.0f, 0.0f, outPositions);

    public override Result<float, FontLoadResult> ShapeText(IFont font, ReadOnlySpan<char> text,
        float startX, float startY, List<GlyphPosition> outPositions)
    {
        outPositions.Clear();
        float x = startX;
        int cluster = 0;
        int i = 0;
        while (i < text.Length)
        {
            int codepoint = (int)DecodeCodepoint(text, ref i);
            outPositions.Add(new GlyphPosition
            {
                Cluster = cluster,
                GlyphId = codepoint,
                X = x,
                Y = startY,
                Advance = Advance,
            });

            x += Advance;
            cluster++;
        }

        return x - startX;
    }

    /// Wraps on whole glyphs, which is all a one to one shaper can do. The HEIGHT is what comes
    /// back, which is the Result's value rather than an out parameter.
    public override Result<float, FontLoadResult> ShapeTextWrapped(IFont font,
        ReadOnlySpan<char> text, float maxWidth, List<GlyphPosition> outPositions)
    {
        outPositions.Clear();
        float lineHeight = font.Metrics.LineHeight;
        float x = 0.0f;
        float y = 0.0f;
        int cluster = 0;
        int i = 0;
        while (i < text.Length)
        {
            int codepoint = (int)DecodeCodepoint(text, ref i);
            if ((x > 0.0f) && ((x + Advance) > maxWidth))
            {
                x = 0.0f;
                y += lineHeight;
            }

            outPositions.Add(new GlyphPosition
            {
                Cluster = cluster,
                GlyphId = codepoint,
                X = x,
                Y = y,
                Advance = Advance,
            });

            x += Advance;
            cluster++;
        }

        return (outPositions.Count == 0) ? 0.0f : (y + lineHeight);
    }

    /// One glyph per codepoint and nothing beyond them, which is what a one to one shaper reaches.
    public override void CollectReachableGlyphs(IFont font, ReadOnlySpan<int> codepoints,
        List<int> outGlyphs)
    {
    }

    /// Exposed so the tests can drive the protected helpers the backends use.
    public Result<float, FontLoadResult> ShapeLineFor(ShapeRequest request, List<uint> codepoints,
        List<int> offsets, int start, int end, BidiLevels? levels, float x, float y,
        List<GlyphPosition> outPositions) =>
        ShapeLine(request, codepoints, offsets, start, end, levels, x, y, outPositions);

    public static void DecodeFor(ReadOnlySpan<char> text, List<uint> outCodepoints,
        List<int> outOffsets) => DecodeWithOffsets(text, outCodepoints, outOffsets);

    public static void ItemizeFor(ReadOnlySpan<IFont> fonts, List<uint> codepoints,
        List<int> offsets, List<FontRunView> outRuns)
    {
        List<FontRun> runs = [];
        ItemizeByFont(fonts, codepoints, offsets, runs);
        outRuns.Clear();
        foreach (FontRun run in runs)
        {
            outRuns.Add(new FontRunView(run.Start, run.End, run.OffsetStart, run.OffsetEnd,
                run.Font));
        }
    }

    public static void MirrorFor(List<GlyphPosition> glyphs, int first, float startX, float width)
        => MirrorLine(glyphs, first, startX, width);

    /// Glyphs for characters [start, end), laid out from (x, y). A right-to-left run comes out in
    /// drawing order, so its LAST character is leftmost, which is what MirrorLine is for.
    protected override Result<float, FontLoadResult> ShapeRun(ShapeRequest request,
        List<uint> codepoints, List<int> offsets, int start, int end, RunDirection direction,
        float x, float y, List<GlyphPosition> outPositions)
    {
        RightToLeftRuns.Add(direction == RunDirection.RightToLeft);

        int first = outPositions.Count;
        float width = 0.0f;
        for (int i = start; i < end; i++)
        {
            outPositions.Add(new GlyphPosition
            {
                Cluster = i,
                GlyphId = (int)codepoints[i],
                X = x + width,
                Y = y,
                Advance = Advance,
                RightToLeft = direction == RunDirection.RightToLeft,
            });

            width += Advance;
        }

        if (direction == RunDirection.RightToLeft)
        {
            MirrorLine(outPositions, first, x, width);
        }

        return width;
    }

    /// What ItemizeByFont produced, out of the protected struct so a test can read it.
    public readonly struct FontRunView
    {
        public FontRunView(int start, int end, int offsetStart, int offsetEnd, byte font)
        {
            Start = start;
            End = end;
            OffsetStart = offsetStart;
            OffsetEnd = offsetEnd;
            Font = font;
        }

        public int Start { get; }

        public int End { get; }

        public int OffsetStart { get; }

        public int OffsetEnd { get; }

        public byte Font { get; }
    }
}
