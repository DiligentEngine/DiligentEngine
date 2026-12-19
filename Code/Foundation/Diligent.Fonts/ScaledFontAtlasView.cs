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
        // The base's own quad and advance at its origin, scaled: what the base does to place a
        // glyph (a coverage bake's oversampling, a field's padding) is applied once, by the base.
        float baseCursor = 0.0f;
        bool drawn = m_base.GetGlyphQuad(glyphId, ref baseCursor, 0.0f, out GlyphQuad baseQuad);
        quad = drawn ? Scaled(baseQuad, cursorX, cursorY) : default;
        cursorX += baseCursor * m_scale;
        return drawn;
    }

    public bool GetGlyphQuadAt(int glyphId, float x, float y, out GlyphQuad quad)
    {
        if (!m_base.GetGlyphQuadAt(glyphId, 0.0f, 0.0f, out GlyphQuad baseQuad))
        {
            quad = default;
            return false;
        }

        quad = Scaled(baseQuad, x, y);
        return true;
    }

    /// A quad the base placed at its origin, at this view's scale and placed at (x, y). The UVs
    /// are the base's: the texture is the base atlas.
    private GlyphQuad Scaled(GlyphQuad baseQuad, float x, float y) =>
        new GlyphQuad(x + (baseQuad.X0 * m_scale), y + (baseQuad.Y0 * m_scale),
            x + (baseQuad.X1 * m_scale), y + (baseQuad.Y1 * m_scale),
            baseQuad.U0, baseQuad.V0, baseQuad.U1, baseQuad.V1);
}
