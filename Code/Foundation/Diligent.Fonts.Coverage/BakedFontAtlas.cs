using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.Fonts.Coverage;

/// An atlas of pre-rasterised eight bit coverage, with a region per glyph.
public sealed class BakedFontAtlas : IFontAtlas
{
    /// Glyph index to region.
    private readonly Dictionary<int, AtlasRegion> m_regions = [];

    /// Codepoint to glyph index, for unshaped text.
    private readonly Dictionary<int, int> m_codepointGlyphs = [];

    private List<byte> m_pixels = [];
    private uint m_width;
    private uint m_height;
    private float m_oversampleX = 1.0f;
    private float m_oversampleY = 1.0f;
    private float m_whitePixelU;
    private float m_whitePixelV;

    public float OversampleX => m_oversampleX;

    public float OversampleY => m_oversampleY;

    public uint Width => m_width;

    public uint Height => m_height;

    /// A span over the held buffer rather than a copy, which is what the Beef's
    /// `Span(mPixels.Ptr, mPixels.Count)` was. An empty list gives an empty span, so the Beef's
    /// `IsEmpty` guard has no counterpart to write.
    public Span<byte> PixelData => CollectionsMarshal.AsSpan(m_pixels);

    public Float2 WhitePixelUV => new Float2(m_whitePixelU, m_whitePixelV);

    /// By glyph index.
    public Dictionary<int, AtlasRegion> Regions => m_regions;

    public Dictionary<int, int> CodepointGlyphs => m_codepointGlyphs;

    /// The oversampling the BAKE used.
    ///
    /// A packer rasterises glyph bitmaps at oversample times the logical size, for better
    /// filtering, while the offsets and advances it records stay logical. So a screen quad has to
    /// divide the raw region span back down; not doing so draws every glyph at twice its size,
    /// overlapping its neighbours, while the cursor still steps by the logical advance. One means
    /// no oversampling.
    public void SetOversample(float x, float y)
    {
        m_oversampleX = (x > 0.0f) ? x : 1.0f;
        m_oversampleY = (y > 0.0f) ? y : 1.0f;
    }

    /// Empties the regions and the pixels in place, for the same reason BakedFont does.
    public void ClearForReload()
    {
        m_regions.Clear();
        m_codepointGlyphs.Clear();
        m_pixels.Clear();
        m_width = 0;
        m_height = 0;
        m_whitePixelU = 0;
        m_whitePixelV = 0;
    }

    /// TAKES the buffer, replacing whatever was held. The caller must not touch it afterwards: an
    /// atlas is a megabyte or two and copying one per bake is worth avoiding.
    public void SetPixels(uint width, uint height, List<byte> takenPixels)
    {
        m_width = width;
        m_height = height;

        // Where the Beef deleted the list it was holding. The one dropped here is collected, so
        // taking the buffer is the assignment alone; what it still means is that the CALLER must
        // not keep writing through the list it handed over.
        m_pixels = takenPixels;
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

    // ---- IFontAtlas ----

    public bool TryGetRegion(int glyphId, out AtlasRegion region) =>
        m_regions.TryGetValue(glyphId, out region);

    public int GlyphFor(int codepoint) =>
        m_codepointGlyphs.TryGetValue(codepoint, out int glyph) ? glyph : -1;

    public bool Contains(int glyphId) => m_regions.ContainsKey(glyphId);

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

        // Its own cursor, thrown away: this placement is absolute and must not move the caller's.
        float ignored = x;
        return BuildQuad(region, x, y, false, ref ignored, out quad);
    }

    private bool BuildQuad(AtlasRegion region, float x, float y, bool advance, ref float cursorX,
        out GlyphQuad quad)
    {
        quad = default;

        // Advance only, which is whitespace: step the cursor, draw nothing.
        if (region.IsEmpty)
        {
            if (advance)
            {
                cursorX = x + region.AdvanceX;
            }

            return false;
        }

        float inverseWidth = 1.0f / m_width;
        float inverseHeight = 1.0f / m_height;

        // The offsets and the advance are LOGICAL; the region's width and height are raw atlas
        // pixels, so only the span is divided by the oversampling.
        float x0 = x + region.OffsetX;
        float y0 = y + region.OffsetY;
        float x1 = x0 + (region.Width / m_oversampleX);
        float y1 = y0 + (region.Height / m_oversampleY);

        float u0 = region.X * inverseWidth;
        float v0 = region.Y * inverseHeight;
        float u1 = (region.X + region.Width) * inverseWidth;
        float v1 = (region.Y + region.Height) * inverseHeight;

        quad = new GlyphQuad(x0, y0, x1, y1, u0, v0, u1, v1);

        if (advance)
        {
            cursorX = x + region.AdvanceX;
        }

        return true;
    }
}
