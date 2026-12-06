using Diligent.Core;

namespace Diligent.Fonts;

/// One glyph's metrics.
[NoAlloc]
public struct GlyphInfo
{
    public int Codepoint;

    /// The font's own index for the glyph. Zero is the MISSING glyph, which every font has, so a
    /// codepoint the font does not cover still renders as a visible box rather than as nothing.
    public int GlyphIndex;

    public float AdvanceWidth;

    public float LeftSideBearing;

    /// In pixels, relative to the baseline.
    public FontRect BoundingBox;

    public bool HasBitmap;
}
