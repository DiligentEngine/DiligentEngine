using System;
using Diligent.Core;

namespace Diligent.Fonts;

/// A base atlas whose glyph geometry is scaled, while the texture it names is not.
///
/// The texel rectangle of a region indexes the real atlas and must not move; only the offsets and
/// the advance, which are screen space, scale. BORROWS the base.
public sealed class ScaledFontAtlasView : IFontAtlas
{
    private readonly IFontAtlas m_base;
    private readonly float m_scale;

    public ScaledFontAtlasView(IFontAtlas baseAtlas, float scale)
    {
        m_base = baseAtlas;
        m_scale = scale;
    }

    public uint Width => m_base.Width;

    public uint Height => m_base.Height;

    public Span<byte> PixelData => m_base.PixelData;

    public Float2 WhitePixelUV => m_base.WhitePixelUV;

    public AtlasMode Mode => m_base.Mode;

    public float DistanceFieldRange => m_base.DistanceFieldRange;

    public int GlyphFor(int codepoint) => m_base.GlyphFor(codepoint);

    public bool Contains(int glyphId) => m_base.Contains(glyphId);

    public bool TryGetRegion(int glyphId, out AtlasRegion region)
    {
        if (!m_base.TryGetRegion(glyphId, out region))
        {
            return false;
        }

        region.OffsetX *= m_scale;
        region.OffsetY *= m_scale;
        region.AdvanceX *= m_scale;
        return true;
    }

    public bool GetGlyphQuad(int glyphId, ref float cursorX, float cursorY, out GlyphQuad quad)
    {
        // Straight from the base, because BuildQuad applies the scale itself and a region through
        // this view's TryGetRegion would have it applied twice.
        if (!m_base.TryGetRegion(glyphId, out AtlasRegion region))
        {
            quad = default;
            return false;
        }

        // Advance only, which is whitespace: step the cursor, draw nothing.
        if (region.IsEmpty)
        {
            quad = default;
            cursorX += region.AdvanceX * m_scale;
            return false;
        }

        BuildQuad(region, cursorX, cursorY, out quad);
        cursorX += region.AdvanceX * m_scale;
        return true;
    }

    public bool GetGlyphQuadAt(int glyphId, float x, float y, out GlyphQuad quad)
    {
        if (!m_base.TryGetRegion(glyphId, out AtlasRegion region) || region.IsEmpty)
        {
            quad = default;
            return false;
        }

        BuildQuad(region, x, y, out quad);
        return true;
    }

    private void BuildQuad(AtlasRegion region, float x, float y, out GlyphQuad quad)
    {
        float x0 = x + (region.OffsetX * m_scale);
        float y0 = y + (region.OffsetY * m_scale);
        float x1 = x0 + (region.Width * m_scale);
        float y1 = y0 + (region.Height * m_scale);

        // The UVs come from the BASE dimensions: the texture is the base atlas.
        region.GetUVs(m_base.Width, m_base.Height, out float u0, out float v0, out float u1,
            out float v1);
        quad = new GlyphQuad(x0, y0, x1, y1, u0, v0, u1, v1);
    }
}
