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

    /// Placed as a real atlas places a glyph: its offset from the pen, its region's span, its
    /// region's UVs, and nothing drawn for an advance only region.
    public bool GetGlyphQuad(int glyphId, ref float cursorX, float cursorY, out GlyphQuad quad)
    {
        TryGetRegion(glyphId, out AtlasRegion region);
        bool drawn = GetGlyphQuadAt(glyphId, cursorX, cursorY, out quad);
        cursorX += region.AdvanceX;
        return drawn;
    }

    public bool GetGlyphQuadAt(int glyphId, float x, float y, out GlyphQuad quad)
    {
        TryGetRegion(glyphId, out AtlasRegion region);
        if (region.IsEmpty)
        {
            quad = default;
            return false;
        }

        float x0 = x + region.OffsetX;
        float y0 = y + region.OffsetY;
        region.GetUVs(Width, Height, out float u0, out float v0, out float u1, out float v1);
        quad = new GlyphQuad(x0, y0, x0 + region.Width, y0 + region.Height, u0, v0, u1, v1);
        return true;
    }
}
