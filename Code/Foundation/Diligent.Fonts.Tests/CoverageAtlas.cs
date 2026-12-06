using System;
using Diligent.Core;

namespace Diligent.Fonts.Tests;

/// An atlas that is nothing but a coverage buffer, for testing the expansion to RGBA.
public sealed class CoverageAtlas : IFontAtlas
{
    private readonly uint m_width;
    private readonly uint m_height;
    private readonly byte[] m_pixels;

    public CoverageAtlas(uint width, uint height, byte[] pixels)
    {
        m_width = width;
        m_height = height;
        m_pixels = pixels;
    }

    public uint Width => m_width;

    public uint Height => m_height;

    public Span<byte> PixelData => m_pixels;

    public Float2 WhitePixelUV => default;

    /// Keyed by codepoint for now: a codepoint is its own glyph id.
    public int GlyphFor(int codepoint) => codepoint;

    public bool Contains(int glyphId) => false;

    public bool TryGetRegion(int glyphId, out AtlasRegion region)
    {
        region = default;
        return false;
    }

    public bool GetGlyphQuad(int glyphId, ref float cursorX, float cursorY, out GlyphQuad quad)
    {
        quad = default;
        return false;
    }

    public bool GetGlyphQuadAt(int glyphId, float x, float y, out GlyphQuad quad)
    {
        quad = default;
        return false;
    }
}
