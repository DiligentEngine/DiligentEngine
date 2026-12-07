using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;

using StbTrueType;


using static StbTrueType.StbTrueTypeNative;

namespace Diligent.Fonts.TrueType;

/// An atlas rasterised by stb_truetype's packer, keyed by glyph index: the glyphs a codepoint
/// range maps to, and any further glyphs asked for (what a shaper's substitutions reach), packed
/// through TrueTypeGlyphPacker, with the range's codepoint to glyph map for unshaped text.
///
/// Holds stb's own packed-character table rather than converting it to AtlasRegions, because stb
/// computes the quad itself and its correction for oversampling is the one thing here that is
/// easy to get subtly wrong.
public sealed unsafe class TrueTypeFontAtlas : IFontAtlas, IDisposable
{
    /// Glyph indices, in packing order.
    private readonly List<int> m_glyphs = [];

    /// Glyph index to its slot in m_glyphs.
    private readonly Dictionary<int, int> m_glyphSlots = [];

    /// Codepoint to glyph index, the range's.
    private readonly Dictionary<int, int> m_codepointGlyphs = [];

    private byte[] m_pixels = [];

    /// Parallel to m_glyphs, and in UNMANAGED memory because stbtt_GetPackedQuad takes the table
    /// by pointer and indexes into it. A managed array would have to be pinned for every quad,
    /// and this is read once per glyph per frame.
    private stbtt_packedchar* m_packed;
    private int m_packedCount;

    private uint m_width;
    private uint m_height;
    private int m_firstCodepoint;
    private int m_lastCodepoint;
    private float m_whitePixelU;
    private float m_whitePixelV;

    /// Rasterises the glyphs of the requested codepoint range, plus `extraGlyphs` (glyph indices
    /// no codepoint reaches), into a new atlas.
    ///
    /// Every glyph is packed in ONE call: stb's packer places glyphs by shelf, and feeding it
    /// everything at once is what lets it choose a tight arrangement. A set too large for the
    /// atlas fails rather than silently dropping the glyphs that did not fit, because a page of
    /// missing boxes is much harder to diagnose than a refusal.
    public FontLoadResult Create(TrueTypeFont font, FontLoadOptions options,
        ReadOnlySpan<int> extraGlyphs = default)
    {
        ArgumentNullException.ThrowIfNull(font);

        if (font.RawData is null)
        {
            return FontLoadResult.InvalidFormat;
        }

        m_width = options.AtlasWidth;
        m_height = options.AtlasHeight;
        m_firstCodepoint = options.FirstCodepoint;
        m_lastCodepoint = options.LastCodepoint;
        if ((m_width == 0) || (m_height == 0) || (options.CharacterCount <= 0))
        {
            return FontLoadResult.AtlasPackingFailed;
        }

        m_pixels = new byte[(int)m_width * (int)m_height];
        m_glyphs.Clear();
        m_glyphSlots.Clear();
        m_codepointGlyphs.Clear();

        // The range's glyphs (a codepoint the font lacks maps to none), then the extras, each
        // once.
        stbtt_fontinfo* info = font.FontInfo;
        for (int codepoint = m_firstCodepoint; codepoint <= m_lastCodepoint; codepoint++)
        {
            int glyph = stbtt_FindGlyphIndex(info, codepoint);
            if (glyph <= 0)
            {
                continue;
            }

            m_codepointGlyphs[codepoint] = glyph;
            AddGlyph(glyph);
        }

        foreach (int glyph in extraGlyphs)
        {
            if ((glyph > 0) && (glyph < info->numGlyphs))
            {
                AddGlyph(glyph);
            }
        }

        ReleasePacked();
        m_packedCount = m_glyphs.Count;
        if (m_packedCount > 0)
        {
            m_packed = (stbtt_packedchar*)NativeMemory.AllocZeroed(
                (nuint)m_packedCount, (nuint)sizeof(stbtt_packedchar));
        }

        fixed (byte* pixels = m_pixels)
        {
            stbtt_pack_context packContext = default;
            if (stbtt_PackBegin(&packContext, pixels, (int)m_width, (int)m_height, 0,
                options.Padding, null) == 0)
            {
                return FontLoadResult.AtlasPackingFailed;
            }

            stbtt_PackSetOversampling(&packContext, options.OversampleX, options.OversampleY);

            bool packed = TrueTypeGlyphPacker.Pack(&packContext, info, options.PixelHeight,
                CollectionsMarshal.AsSpan(m_glyphs), m_packed);

            // PackEnd on BOTH paths: it frees the packer's own nodes, and skipping it on the
            // failure path leaks them exactly when something has already gone wrong.
            stbtt_PackEnd(&packContext);
            if (!packed)
            {
                return FontLoadResult.AtlasPackingFailed;
            }
        }

        WriteWhiteTexel();
        return FontLoadResult.Success;
    }

    public void SetWhitePixelUV(float u, float v)
    {
        m_whitePixelU = u;
        m_whitePixelV = v;
    }

    public int FirstCodepoint => m_firstCodepoint;

    public int LastCodepoint => m_lastCodepoint;

    /// The glyphs packed, in packing order, and the codepoint to glyph map, for bakers that copy
    /// this atlas into their own.
    public ReadOnlySpan<int> Glyphs => CollectionsMarshal.AsSpan(m_glyphs);

    public IReadOnlyDictionary<int, int> CodepointGlyphs => m_codepointGlyphs;

    // ---- IFontAtlas ----

    public uint Width => m_width;

    public uint Height => m_height;

    public Span<byte> PixelData => m_pixels;

    public Float2 WhitePixelUV => new Float2(m_whitePixelU, m_whitePixelV);

    public int GlyphFor(int codepoint)
        => m_codepointGlyphs.TryGetValue(codepoint, out int glyph) ? glyph : -1;

    /// A glyph with pixels. A blank one (a space) packed only its advance, so it is not here.
    public bool Contains(int glyphId)
    {
        if (!m_glyphSlots.TryGetValue(glyphId, out int slot))
        {
            return false;
        }

        stbtt_packedchar packed = m_packed[slot];
        return (packed.x1 > packed.x0) && (packed.y1 > packed.y0);
    }

    public bool TryGetRegion(int glyphId, out AtlasRegion region)
    {
        region = default;
        if (!Contains(glyphId))
        {
            return false;
        }

        stbtt_packedchar packed = m_packed[m_glyphSlots[glyphId]];
        region = new AtlasRegion(packed.x0, packed.y0, (ushort)(packed.x1 - packed.x0),
            (ushort)(packed.y1 - packed.y0), packed.xoff, packed.yoff, packed.xadvance);
        return true;
    }

    public bool GetGlyphQuad(int glyphId, ref float cursorX, float cursorY, out GlyphQuad quad)
    {
        quad = default;
        if (!m_glyphSlots.TryGetValue(glyphId, out int slot))
        {
            return false;
        }

        // stb steps the cursor and applies the oversampling correction itself, which is why the
        // packed table is kept rather than flattened into regions.
        float y = cursorY;
        stbtt_aligned_quad aligned = default;
        fixed (float* cursor = &cursorX)
        {
            stbtt_GetPackedQuad(m_packed, (int)m_width, (int)m_height, slot, cursor, &y,
                &aligned, 0);
        }

        // A blank glyph (a space) packed as a zero-area record: the cursor has stepped past its
        // advance and there is nothing to draw.
        if ((aligned.x1 <= aligned.x0) || (aligned.y1 <= aligned.y0))
        {
            return false;
        }

        quad = new GlyphQuad(aligned.x0, aligned.y0, aligned.x1, aligned.y1, aligned.s0,
            aligned.t0, aligned.s1, aligned.t1);
        return true;
    }

    public bool GetGlyphQuadAt(int glyphId, float x, float y, out GlyphQuad quad)
    {
        // Its own cursor, discarded: this placement is absolute.
        float cursorX = x;
        return GetGlyphQuad(glyphId, ref cursorX, y, out quad);
    }

    public void Dispose() => ReleasePacked();

    private void AddGlyph(int glyph)
    {
        if (m_glyphSlots.ContainsKey(glyph))
        {
            return;
        }

        m_glyphSlots[glyph] = m_glyphs.Count;
        m_glyphs.Add(glyph);
    }

    /// A solid two by two block in the bottom right corner.
    ///
    /// Two by two rather than one, and sampled at its centre, so a linear filter lands fully
    /// inside it: a single texel would blend with its blank neighbours and the "white" would come
    /// out grey. This is what lets a caret, an underline or a selection fill be drawn from the
    /// same texture, and so the same draw call, as the text.
    private void WriteWhiteTexel()
    {
        if ((m_width < 2) || (m_height < 2))
        {
            return;
        }

        uint x = m_width - 2;
        uint y = m_height - 2;
        m_pixels[(y * m_width) + x] = 255;
        m_pixels[(y * m_width) + x + 1] = 255;
        m_pixels[((y + 1) * m_width) + x] = 255;
        m_pixels[((y + 1) * m_width) + x + 1] = 255;

        m_whitePixelU = (x + 0.5f) / m_width;
        m_whitePixelV = (y + 0.5f) / m_height;
    }

    private void ReleasePacked()
    {
        if (m_packed is not null)
        {
            NativeMemory.Free(m_packed);
            m_packed = null;
        }

        m_packedCount = 0;
    }
}
