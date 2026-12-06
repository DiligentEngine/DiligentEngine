using System;
using Diligent.Core;

namespace Diligent.Fonts;

/// A texture of pre-rendered glyphs, and where each one sits in it.
public interface IFontAtlas
{
    uint Width { get; }

    uint Height { get; }

    /// Single channel eight bit coverage.
    Span<byte> PixelData { get; }

    /// A texel that is solid white, so a renderer can draw untextured geometry (a caret, an
    /// underline, a selection fill) from the SAME texture and the same draw call as the text.
    /// Without one, every rule under a line of text is a state change.
    Float2 WhitePixelUV { get; }

    /// Plain coverage unless a backend says otherwise, so an atlas written before distance fields
    /// existed keeps working.
    AtlasMode Mode => AtlasMode.Coverage;

    /// How far, in texels, the distance field spreads. Zero for a coverage atlas.
    float DistanceFieldRange => 0.0f;

    // Glyphs are looked up by glyph id, what a shaper writes into GlyphPosition.GlyphId. Text
    // drawn without a shaper maps each codepoint to its glyph with GlyphFor first.

    /// The glyph this atlas draws `codepoint` with, or -1 when it has none.
    int GlyphFor(int codepoint);

    bool TryGetRegion(int glyphId, out AtlasRegion region);

    /// Builds the quad for a glyph AND steps the cursor past it, which is the whole of drawing a
    /// run of text.
    ///
    /// False means nothing to draw, not failure: whitespace has an advance and no pixels, and the
    /// cursor still moves.
    bool GetGlyphQuad(int glyphId, ref float cursorX, float cursorY, out GlyphQuad quad);

    /// The same quad at an absolute position, with no cursor to step.
    bool GetGlyphQuadAt(int glyphId, float x, float y, out GlyphQuad quad);

    bool Contains(int glyphId);
}
