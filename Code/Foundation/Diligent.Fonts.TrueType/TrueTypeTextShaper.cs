using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.Fonts.TrueType;

/// The basic shaper: lays text out one glyph per character, with kerning and no substitutions.
/// The questions an editable text control asks of a laid out line come from ClusterTextShaper,
/// which every shaper shares.
///
/// Stateless: it holds nothing between calls and takes the font it is working with, so one
/// instance serves every font in the process.
public class TrueTypeTextShaper : ClusterTextShaper
{
    /// One glyph per character: nothing beyond what the codepoints map to.
    public override void CollectReachableGlyphs(IFont font, ReadOnlySpan<int> codepoints,
        List<int> outGlyphs)
    {
        ArgumentNullException.ThrowIfNull(outGlyphs);
        outGlyphs.Clear();
    }

    public override Result<float, FontLoadResult> ShapeText(IFont font, ReadOnlySpan<char> text,
        List<GlyphPosition> outPositions)
        => ShapeText(font, text, 0, 0, outPositions);

    /// Returns the advance WIDTH, not the end position: a caller measuring a run wants how wide
    /// it is, whatever it started from.
    public override Result<float, FontLoadResult> ShapeText(IFont font, ReadOnlySpan<char> text,
        float startX, float startY, List<GlyphPosition> outPositions)
    {
        ArgumentNullException.ThrowIfNull(outPositions);
        outPositions.Clear();
        if (font is null)
        {
            return Result<float, FontLoadResult>.Fail(FontLoadResult.Unknown);
        }

        float x = startX;
        int previous = 0;
        int cluster = 0;
        int index = 0;
        while (index < text.Length)
        {
            int codepoint = (int)TextUtil.DecodeCodepoint(text, ref index);
            GlyphInfo info = font.GetGlyphInfo(codepoint);
            if (previous != 0)
            {
                x += font.GetKerning(previous, codepoint);
            }

            outPositions.Add(new GlyphPosition
            {
                Cluster = cluster,
                GlyphId = info.GlyphIndex,
                X = x,
                Y = startY,
                Advance = info.AdvanceWidth,
                GlyphInfo = info,
            });

            x += info.AdvanceWidth;
            previous = codepoint;
            cluster++;
        }

        return Result<float, FontLoadResult>.Ok(x - startX);
    }

    /// Wraps to a width, returning the HEIGHT the result occupies.
    ///
    /// Breaks at the last space where there is one, and REFLOWS what followed it onto the new
    /// line: the glyphs after a break were already placed, and moving them is what makes the
    /// break look like a word wrap rather than a mid word cut. Where there is no space to break
    /// at, it cuts, because a single long word still has to fit somewhere.
    ///
    /// The Beef returned the height through an out parameter beside a void result; the seam
    /// here carries it as the result's value, which is the same two facts in one return.
    public override Result<float, FontLoadResult> ShapeTextWrapped(IFont font,
        ReadOnlySpan<char> text, float maxWidth, List<GlyphPosition> outPositions)
    {
        ArgumentNullException.ThrowIfNull(outPositions);
        outPositions.Clear();
        if (font is null)
        {
            return Result<float, FontLoadResult>.Fail(FontLoadResult.Unknown);
        }

        float lineHeight = font.Metrics.LineHeight;
        float x = 0;
        float y = 0;
        int previous = 0;
        int cluster = 0;

        // Where the current line starts, so a break candidate from an earlier line is not used
        // for this one.
        int lineStart = 0;
        int lastSpace = -1;
        int index = 0;

        while (index < text.Length)
        {
            int codepoint = (int)TextUtil.DecodeCodepoint(text, ref index);

            // An explicit newline ends the line wherever it is, and clears the break candidate:
            // a space on the previous line is not one for the next.
            if (codepoint == '\n')
            {
                y += lineHeight;
                x = 0;
                previous = 0;
                lineStart = cluster + 1;
                lastSpace = -1;
                cluster++;
                continue;
            }

            // A carriage return is consumed silently, so CRLF is one break and not two.
            if (codepoint == '\r')
            {
                cluster++;
                continue;
            }

            GlyphInfo info = font.GetGlyphInfo(codepoint);
            float kern = (previous != 0) ? font.GetKerning(previous, codepoint) : 0;
            float advancedTo = x + kern + info.AdvanceWidth;

            if (codepoint == ' ')
            {
                lastSpace = outPositions.Count;
            }

            // `x > 0` guards the case where one glyph is wider than the whole line: it would
            // otherwise wrap forever, placing nothing.
            if ((advancedTo > maxWidth) && (x > 0))
            {
                if ((lastSpace >= lineStart) && (lastSpace >= 0))
                {
                    y += lineHeight;
                    float reflowX = 0;
                    int lastReflowed = 0;
                    Span<GlyphPosition> placed = CollectionsMarshal.AsSpan(outPositions);
                    for (int j = lastSpace + 1; j < placed.Length; j++)
                    {
                        placed[j].X = reflowX;
                        placed[j].Y = y;
                        reflowX += placed[j].Advance;
                        lastReflowed = placed[j].GlyphInfo.Codepoint;
                    }

                    // Whenever the loop above ran, `lastReflowed` is the glyph that was already
                    // `previous`, so this recomputes the same number. It matters only when the
                    // reflowed run was EMPTY, which is a break falling right after the space:
                    // there is then no preceding glyph on the new line and the kerning against
                    // the space is dropped rather than carried over.
                    kern = (lastReflowed != 0) ? font.GetKerning(lastReflowed, codepoint) : 0;
                    x = reflowX;
                    lineStart = lastSpace + 1;
                }
                else
                {
                    // Nowhere to break: cut here.
                    y += lineHeight;
                    x = 0;
                    kern = 0;
                    lineStart = cluster;
                }

                lastSpace = -1;
            }

            outPositions.Add(new GlyphPosition
            {
                Cluster = cluster,
                GlyphId = info.GlyphIndex,
                X = x + kern,
                Y = y,
                Advance = info.AdvanceWidth,
                GlyphInfo = info,
            });

            x += kern + info.AdvanceWidth;
            previous = codepoint;
            cluster++;
        }

        // The last line counts too, so the height is one more than the breaks taken.
        return Result<float, FontLoadResult>.Ok(y + lineHeight);
    }

    /// Each font run shaped as ShapeText does (no script or language changes what it draws); a
    /// right-to-left run is laid out mirrored, with no joining: the basic shaper's limit.
    protected override Result<float, FontLoadResult> ShapeRun(ShapeRequest request,
        List<uint> codepoints, List<int> offsets, int start, int end, RunDirection direction,
        float x, float y, List<GlyphPosition> outPositions)
    {
        ArgumentNullException.ThrowIfNull(codepoints);
        ArgumentNullException.ThrowIfNull(offsets);
        ArgumentNullException.ThrowIfNull(outPositions);

        List<uint> sub = [];
        List<int> subOffsets = [];
        for (int i = start; i < end; i++)
        {
            sub.Add(codepoints[i]);
            subOffsets.Add(offsets[i]);
        }

        subOffsets.Add(offsets[end]);

        List<FontRun> runs = [];
        ItemizeByFont(request.Fonts, sub, subOffsets, runs);

        int first = outPositions.Count;
        float startX = x;
        List<GlyphPosition> run = [];
        foreach (FontRun fontRun in runs)
        {
            IFont font = request.Fonts[fontRun.Font];
            if (font is null)
            {
                continue;
            }

            ReadOnlySpan<char> text = request.Text.Slice(fontRun.OffsetStart,
                fontRun.OffsetEnd - fontRun.OffsetStart);
            Result<float, FontLoadResult> advance = ShapeText(font, text, x, y, run);
            if (advance.IsError)
            {
                return Result<float, FontLoadResult>.Fail(advance.Error);
            }

            foreach (GlyphPosition glyph in run)
            {
                GlyphPosition moved = glyph;
                moved.Cluster += start + fontRun.Start;
                moved.Font = fontRun.Font;
                moved.RightToLeft = direction == RunDirection.RightToLeft;
                outPositions.Add(moved);
            }

            x += advance.Value;
        }

        if (direction == RunDirection.RightToLeft)
        {
            MirrorLine(outPositions, first, startX, x - startX);
        }

        return Result<float, FontLoadResult>.Ok(x - startX);
    }
}
