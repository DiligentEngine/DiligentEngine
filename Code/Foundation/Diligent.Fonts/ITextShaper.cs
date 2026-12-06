using System;
using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.Fonts;

/// Turns text into positioned glyphs, and answers the questions an editable text control asks of
/// a laid out line.
public interface ITextShaper
{
    /// Shapes a request on one line: glyphs in drawing order from (StartX, StartY), each with its
    /// cluster, its glyph id and the font of the list it belongs to. Returns the advance.
    Result<float, FontLoadResult> Shape(ShapeRequest request, List<GlyphPosition> outPositions);

    /// Lays out from the origin. Returns the total advance width.
    Result<float, FontLoadResult> ShapeText(IFont font, ReadOnlySpan<char> text,
        List<GlyphPosition> outPositions);

    Result<float, FontLoadResult> ShapeText(IFont font, ReadOnlySpan<char> text, float startX,
        float startY, List<GlyphPosition> outPositions);

    /// Wraps to a width, reporting the HEIGHT the result occupies rather than its width, because
    /// the width is now the constraint and the height is the unknown.
    ///
    /// The Beef returned a `Result&lt;void, FontLoadResult&gt;` and passed the height back through
    /// an out parameter. There is no void form of a Result with a reason of its own, and no need
    /// for one: the height is what this worked out, so it is what the Result carries.
    Result<float, FontLoadResult> ShapeTextWrapped(IFont font, ReadOnlySpan<char> text,
        float maxWidth, List<GlyphPosition> outPositions);

    HitTestResult HitTest(IFont font, ReadOnlySpan<GlyphPosition> positions, float x, float y);

    HitTestResult HitTestWrapped(IFont font, ReadOnlySpan<GlyphPosition> positions, float x,
        float y, float lineHeight);

    /// Where a caret sits for a character index, which is what draws it and what arrow keys move
    /// between.
    float GetCursorPosition(IFont font, ReadOnlySpan<GlyphPosition> positions, int characterIndex);

    /// The rectangles to fill for a selection. Several, because a wrapped selection is one box per
    /// line and the middle lines run the full width.
    void GetSelectionRects(IFont font, ReadOnlySpan<GlyphPosition> positions,
        SelectionRange selection, float lineHeight, List<FontRect> outRects);

    /// The glyphs shaping text of `codepoints` can produce beyond those the codepoints map to
    /// (ligatures, joined and contextual forms), as glyph indices: what a baker adds to an atlas
    /// so the shaped text draws. None for a shaper that maps one character to one glyph.
    void CollectReachableGlyphs(IFont font, ReadOnlySpan<int> codepoints, List<int> outGlyphs);
}
