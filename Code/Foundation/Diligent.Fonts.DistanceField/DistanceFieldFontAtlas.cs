using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.Fonts.DistanceField;

/// A multi-channel distance field atlas: RGBA8 linear pixels plus a region per glyph.
///
/// Pure data, with no msdfgen anywhere near it. That is the point of the split: the baker links
/// msdfgen and runs at tooling time, and a packaged game loads THIS from a cooked asset and links
/// nothing. The pixels are linear rather than sRGB because they hold distances, not colour, and
/// gamma would bend them.
public sealed class DistanceFieldFontAtlas : IFontAtlas
{
    /// Glyph index to region.
    private readonly Dictionary<int, AtlasRegion> m_regions = [];

    /// Codepoint to glyph index, for unshaped text.
    private readonly Dictionary<int, int> m_codepointGlyphs = [];

    private List<byte> m_pixels = [];
    private uint m_width;
    private uint m_height;
    private float m_pixelRange = 4.0f;
    private float m_whitePixelU;
    private float m_whitePixelV;

    public uint Width => m_width;

    public uint Height => m_height;

    public Span<byte> PixelData => CollectionsMarshal.AsSpan(m_pixels);

    public Float2 WhitePixelUV => new Float2(m_whitePixelU, m_whitePixelV);

    public AtlasMode Mode => AtlasMode.DistanceField;

    public float DistanceFieldRange => m_pixelRange;

    /// By glyph index.
    public IReadOnlyDictionary<int, AtlasRegion> Regions => m_regions;

    public IReadOnlyDictionary<int, int> CodepointGlyphs => m_codepointGlyphs;

    /// Adopts takenPixels, which is RGBA8 and so four bytes per texel.
    ///
    /// The Beef deleted the list it replaced; here the old one is simply dropped.
    public void SetPixels(uint width, uint height, List<byte> takenPixels)
    {
        m_width = width;
        m_height = height;
        if (!ReferenceEquals(takenPixels, m_pixels))
        {
            m_pixels = takenPixels;
        }
    }

    /// A glyph's region, by glyph index.
    public void SetRegion(int glyphId, AtlasRegion region) => m_regions[glyphId] = region;

    /// The glyph a codepoint draws with, for unshaped text.
    public void SetGlyphFor(int codepoint, int glyphId) => m_codepointGlyphs[codepoint] = glyphId;

    public void SetWhitePixelUV(float u, float v)
    {
        m_whitePixelU = u;
        m_whitePixelV = v;
    }

    /// The spread, in PIXELS of the atlas the field was rendered at. The shader divides by it to
    /// turn the stored distance back into a screen-space edge, so it has to travel with the pixels.
    public void SetPixelRange(float pixelRange) => m_pixelRange = pixelRange;

    public int GlyphFor(int codepoint) =>
        m_codepointGlyphs.TryGetValue(codepoint, out int glyph) ? glyph : -1;

    public bool Contains(int glyphId) => m_regions.ContainsKey(glyphId);

    public bool TryGetRegion(int glyphId, out AtlasRegion region) =>
        m_regions.TryGetValue(glyphId, out region);

    public bool GetGlyphQuad(int glyphId, ref float cursorX, float cursorY, out GlyphQuad quad)
    {
        quad = default;
        if (!m_regions.TryGetValue(glyphId, out AtlasRegion region))
        {
            return false;
        }

        return BuildQuad(region, cursorX, cursorY, true, ref cursorX, out quad);
    }

    public bool GetGlyphQuadAt(int glyphId, float x, float y, out GlyphQuad quad)
    {
        quad = default;
        if (!m_regions.TryGetValue(glyphId, out AtlasRegion region))
        {
            return false;
        }

        float ignored = x;
        return BuildQuad(region, x, y, false, ref ignored, out quad);
    }

    /// No oversampling division here, unlike the coverage atlas: a distance field is rendered at
    /// one texel per pixel of the cell and read back through its range, so there is no supersampled
    /// grid to collapse.
    private bool BuildQuad(AtlasRegion region, float x, float y, bool advance, ref float cursorX,
        out GlyphQuad quad)
    {
        quad = default;

        // Whitespace carries an advance and nothing to draw. Stepping the cursor anyway is what
        // keeps "hello world" from rendering as "helloworld".
        if (region.IsEmpty)
        {
            if (advance)
            {
                cursorX = x + region.AdvanceX;
            }

            return false;
        }

        float invW = 1.0f / m_width;
        float invH = 1.0f / m_height;

        float x0 = x + region.OffsetX;
        float y0 = y + region.OffsetY;
        float x1 = x0 + region.Width;
        float y1 = y0 + region.Height;

        float u0 = region.X * invW;
        float v0 = region.Y * invH;
        float u1 = (region.X + region.Width) * invW;
        float v1 = (region.Y + region.Height) * invH;

        quad = new GlyphQuad(x0, y0, x1, y1, u0, v0, u1, v1);

        if (advance)
        {
            cursorX = x + region.AdvanceX;
        }

        return true;
    }
}
