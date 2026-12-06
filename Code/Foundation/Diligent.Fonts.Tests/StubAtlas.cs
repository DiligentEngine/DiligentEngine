using System;
using Diligent.Core;

namespace Diligent.Fonts.Tests;

/// A 128 by 128 distance field atlas with one region, plus an advance only region for the space,
/// so the whitespace path can be told apart from a failure.
public sealed class StubAtlas : IFontAtlas
{
    public uint Width => 128;

    public uint Height => 128;

    public Span<byte> PixelData => default;

    public Float2 WhitePixelUV => new Float2(0.5f, 0.5f);

    public AtlasMode Mode => AtlasMode.DistanceField;

    public float DistanceFieldRange => 4.0f;

    /// Keyed by codepoint for now: a codepoint is its own glyph id.
    public int GlyphFor(int codepoint) => codepoint;

    public bool Contains(int glyphId) => true;

    public bool TryGetRegion(int glyphId, out AtlasRegion region)
    {
        if (glyphId == ' ')
        {
            // Advance only: something to step past, nothing to draw.
            region = new AtlasRegion(0, 0, 0, 0, 0.0f, 0.0f, 12.0f);
            return true;
        }

        region = new AtlasRegion(10, 20, 30, 40, 3.0f, -24.0f, 20.0f);
        return true;
    }

    public bool GetGlyphQuad(int glyphId, ref float cursorX, float cursorY, out GlyphQuad quad)
    {
        TryGetRegion(glyphId, out AtlasRegion region);
        GetGlyphQuadAt(glyphId, cursorX + region.OffsetX, cursorY + region.OffsetY, out quad);
        cursorX += region.AdvanceX;
        return true;
    }

    public bool GetGlyphQuadAt(int glyphId, float x, float y, out GlyphQuad quad)
    {
        quad = new GlyphQuad(x, y, x + 30.0f, y + 40.0f, 0, 0, 1, 1);
        return true;
    }
}
