using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

using StbTrueType;


using static StbTrueType.StbTrueTypeNative;

namespace Diligent.Fonts.TrueType;

/// An IFont over a parsed TrueType, OpenType or collection file.
///
/// OWNS the font bytes for its whole life: stb_truetype does not copy them, it points into them,
/// so every metric read afterwards reads that buffer. Freeing it early is a use after free that
/// only shows up on the next glyph asked for.
///
/// The bytes live in UNMANAGED memory rather than a `byte[]`, which is the one thing about this
/// type that is not the Beef's shape. `stbtt_fontinfo` keeps a raw pointer into them, and the
/// collector is free to move a managed array, so a pinned array or native memory is the only way
/// the pointer stays good. Native memory is the better of the two: an array pinned for the font's
/// whole life sits in the middle of the heap and cannot be compacted around. That is what makes
/// this font `IDisposable`, which `CachedFont` already drives.
public sealed unsafe class TrueTypeFont : IFont, IDisposable
{
    /// Glyph lookup walks the font's tables, so a measured string would pay for it once per
    /// character per frame.
    private readonly Dictionary<int, GlyphInfo> m_glyphCache = [];

    private byte* m_fontData;
    private int m_fontDataSize;

    /// In unmanaged memory, NOT a field of this object. stb keeps the pointer it is given and
    /// a baker asks for it back, and a pointer taken with `fixed` over a field is pinned only
    /// for that block: returning one out of it is the very dangling pointer this type exists to
    /// avoid. Allocated beside the bytes and freed with them.
    private stbtt_fontinfo* m_fontInfo;
    private FontMetrics m_metrics = new FontMetrics();
    private float m_pixelHeight;

    /// Font units to pixels at this size.
    private float m_scale;

    private string m_familyName = string.Empty;

    /// COPIES the bytes into memory it owns. The caller keeps its own buffer.
    ///
    /// The Beef took ownership of a Beef `List` of bytes instead, and its parser handed one over and
    /// freed it again on failure. There is nothing to hand over here, so the copy happens in one
    /// place and the parser has nothing to clean up.
    public FontLoadResult Initialize(ReadOnlySpan<byte> fontData, float pixelHeight)
    {
        Release();
        m_pixelHeight = pixelHeight;

        if (fontData.IsEmpty)
        {
            return FontLoadResult.InvalidFormat;
        }

        // stb_truetype trusts every offset in the file: the header, the table directory and each
        // table's place must be inside the bytes before it reads any of them. A collection holds
        // several fonts; the first is the one meant.
        if (!SfntDirectoryFits(fontData, out uint offset))
        {
            return FontLoadResult.InvalidFormat;
        }

        m_fontData = (byte*)NativeMemory.Alloc((nuint)fontData.Length);
        m_fontDataSize = fontData.Length;
        fontData.CopyTo(new Span<byte>(m_fontData, m_fontDataSize));
        m_fontInfo = (stbtt_fontinfo*)NativeMemory.AllocZeroed(
            (nuint)sizeof(stbtt_fontinfo));

        if (stbtt_InitFont(m_fontInfo, m_fontData, (int)offset) == 0)
        {
            Release();
            return FontLoadResult.CorruptedData;
        }

        // The size is the em square, as CSS's font-size is: ascent plus descent is the font's own
        // business and runs past the em in most fonts, so scaling that to the size drew text small.
        m_scale = stbtt_ScaleForMappingEmToPixels(m_fontInfo, pixelHeight);

        int ascent = 0;
        int descent = 0;
        int lineGap = 0;
        stbtt_GetFontVMetrics(m_fontInfo, &ascent, &descent, &lineGap);
        // The CONSTRUCTOR, not an initialiser: it derives LineHeight from the three metrics
        // and the decoration metrics from the ascent, which an object initialiser would leave
        // at zero while looking complete.
        m_metrics = new FontMetrics(ascent * m_scale, descent * m_scale, lineGap * m_scale,
            pixelHeight, m_scale);

        m_familyName = ExtractFamilyName();
        return FontLoadResult.Success;
    }

    /// Whether `data` holds an sfnt font (TrueType or OpenType, or the first font of a
    /// collection) whose header and table directory fit, with every table inside the data;
    /// `fontOffset` is where that font starts. Offsets within the tables (glyph locations and the
    /// like) are stb_truetype's to read and are not checked here.
    public static bool SfntDirectoryFits(ReadOnlySpan<byte> data, out uint fontOffset)
    {
        fontOffset = 0;
        ulong size = (ulong)data.Length;
        if (size < 12)
        {
            return false;
        }

        if ((data[0] == (byte)'t') && (data[1] == (byte)'t') && (data[2] == (byte)'c')
            && (data[3] == (byte)'f'))
        {
            // A collection's font count, then its first font's offset.
            if ((size < 16) || (ReadBigEndian32(data, 8) == 0))
            {
                return false;
            }

            fontOffset = ReadBigEndian32(data, 12);
        }

        if (fontOffset + 12UL > size)
        {
            return false;
        }

        int start = (int)fontOffset;
        uint tables = ((uint)data[start + 4] << 8) | data[start + 5];
        ulong directoryEnd = fontOffset + 12UL + ((ulong)tables * 16UL);
        if ((tables == 0) || (directoryEnd > size))
        {
            return false;
        }

        for (uint t = 0; t < tables; t++)
        {
            ulong record = fontOffset + 12UL + ((ulong)t * 16UL);
            ulong tableOffset = ReadBigEndian32(data, (int)(record + 8));
            ulong tableLength = ReadBigEndian32(data, (int)(record + 12));
            if (tableOffset + tableLength > size)
            {
                return false;
            }
        }

        return true;
    }

    /// The raw bytes, for a baker that drives stb's packer or reads the outlines itself.
    /// BORROWED: this font still owns them.
    public byte* RawData => m_fontData;

    public int RawDataSize => m_fontDataSize;

    public float Scale => m_scale;

    /// The parsed font, for a baker that needs to walk glyph outlines. BORROWED: it is freed
    /// with this font, so a caller must not hold it past the font's life.
    public stbtt_fontinfo* FontInfo => m_fontInfo;

    /// One glyph's coverage at the font's pixel height, for drawing text on the CPU (a splash
    /// shown before there is a GPU): `outCoverage` gets width x height bytes (0 to 255), and
    /// (x0, y0) is its top left relative to the pen on the baseline. False for a glyph with
    /// nothing to draw (a space).
    public bool RasterizeGlyph(int codepoint, List<byte> outCoverage, out int width,
        out int height, out int x0, out int y0)
    {
        ArgumentNullException.ThrowIfNull(outCoverage);

        stbtt_fontinfo* info = FontInfo;
        int glyph = stbtt_FindGlyphIndex(info, codepoint);
        int ix0 = 0;
        int iy0 = 0;
        int ix1 = 0;
        int iy1 = 0;
        stbtt_GetGlyphBitmapBox(info, glyph, m_scale, m_scale, &ix0, &iy0, &ix1, &iy1);
        width = ix1 - ix0;
        height = iy1 - iy0;
        x0 = ix0;
        y0 = iy0;
        if ((glyph <= 0) || (width <= 0) || (height <= 0))
        {
            return false;
        }

        CollectionsMarshal.SetCount(outCoverage, width * height);
        fixed (byte* pixels = CollectionsMarshal.AsSpan(outCoverage))
        {
            stbtt_MakeGlyphBitmap(info, pixels, width, height, width, m_scale, m_scale, glyph);
        }

        return true;
    }

    // ---- IFont ----

    public uint BackendTypeId => TrueTypeCommon.BackendTypeId;

    public string FamilyName => m_familyName;

    /// The bytes it parsed.
    public Span<byte> SourceData =>
        m_fontData is null ? default : new Span<byte>(m_fontData, m_fontDataSize);

    public FontMetrics Metrics => m_metrics;

    public float PixelHeight => m_pixelHeight;

    public GlyphInfo GetGlyphInfo(int codepoint)
    {
        if (m_glyphCache.TryGetValue(codepoint, out GlyphInfo cached))
        {
            return cached;
        }

        stbtt_fontinfo* info = FontInfo;
        GlyphInfo glyphInfo = default;
        glyphInfo.Codepoint = codepoint;
        glyphInfo.GlyphIndex = stbtt_FindGlyphIndex(info, codepoint);

        // Index zero is the missing glyph, which has no metrics worth reading.
        if (glyphInfo.GlyphIndex > 0)
        {
            int advanceWidth = 0;
            int leftSideBearing = 0;
            stbtt_GetGlyphHMetrics(info, glyphInfo.GlyphIndex, &advanceWidth, &leftSideBearing);
            glyphInfo.AdvanceWidth = advanceWidth * m_scale;
            glyphInfo.LeftSideBearing = leftSideBearing * m_scale;

            int x0 = 0;
            int y0 = 0;
            int x1 = 0;
            int y1 = 0;
            stbtt_GetGlyphBitmapBox(info, glyphInfo.GlyphIndex, m_scale, m_scale, &x0, &y0, &x1,
                &y1);
            glyphInfo.BoundingBox = new FontRect(x0, y0, x1 - x0, y1 - y0);

            // A space has an advance and an empty box, which is not the same as a glyph that
            // failed to load.
            glyphInfo.HasBitmap = ((x1 - x0) > 0) && ((y1 - y0) > 0);
        }

        // Cached whether or not it resolved: a codepoint the font lacks is asked for just as
        // often, and re-walking the tables to fail again costs the same.
        m_glyphCache[codepoint] = glyphInfo;
        return glyphInfo;
    }

    public float GetKerning(int firstCodepoint, int secondCodepoint)
        => stbtt_GetCodepointKernAdvance(FontInfo, firstCodepoint, secondCodepoint) * m_scale;

    public bool HasGlyph(int codepoint) => stbtt_FindGlyphIndex(FontInfo, codepoint) > 0;

    public float MeasureString(ReadOnlySpan<char> text)
    {
        float width = 0;
        int previous = 0;
        int index = 0;
        while (index < text.Length)
        {
            int codepoint = (int)TextUtil.DecodeCodepoint(text, ref index);
            if (previous != 0)
            {
                width += GetKerning(previous, codepoint);
            }

            width += GetGlyphInfo(codepoint).AdvanceWidth;
            previous = codepoint;
        }

        return width;
    }

    public float MeasureString(ReadOnlySpan<char> text, List<GlyphPosition> outPositions)
    {
        ArgumentNullException.ThrowIfNull(outPositions);
        outPositions.Clear();

        float x = 0;
        int previous = 0;
        int cluster = 0;
        int index = 0;
        while (index < text.Length)
        {
            int codepoint = (int)TextUtil.DecodeCodepoint(text, ref index);
            GlyphInfo info = GetGlyphInfo(codepoint);
            if (previous != 0)
            {
                x += GetKerning(previous, codepoint);
            }

            outPositions.Add(new GlyphPosition
            {
                Cluster = cluster,
                GlyphId = info.GlyphIndex,
                X = x,
                Y = 0,
                Advance = info.AdvanceWidth,
                GlyphInfo = info,
            });

            x += info.AdvanceWidth;
            previous = codepoint;
            cluster++;
        }

        return x;
    }

    public void Dispose() => Release();

    private static uint ReadBigEndian32(ReadOnlySpan<byte> data, int at)
        => ((uint)data[at] << 24) | ((uint)data[at + 1] << 16) | ((uint)data[at + 2] << 8)
            | data[at + 3];

    private void Release()
    {
        // The info first: it points into the bytes, so it stops existing before they do.
        if (m_fontInfo is not null)
        {
            NativeMemory.Free(m_fontInfo);
            m_fontInfo = null;
        }

        if (m_fontData is not null)
        {
            NativeMemory.Free(m_fontData);
            m_fontData = null;
        }

        m_fontDataSize = 0;
        m_glyphCache.Clear();
    }

    /// Reads the family name from the font's name table.
    ///
    /// Tried in order: Microsoft Unicode in English, then Microsoft Unicode in the other English
    /// locales, then Macintosh Roman. A font may carry any subset of those, and one that carries
    /// none still has to be nameable, so there is a placeholder at the end rather than an empty
    /// name.
    private string ExtractFamilyName()
    {
        const int NameIdFamily = 1;
        const int PlatformMicrosoft = 3;
        const int EncodingUnicodeBmp = 1;
        const int PlatformMacintosh = 1;
        const int EncodingMacRoman = 0;

        string? name = TryReadUtf16Name(PlatformMicrosoft, EncodingUnicodeBmp, 0x0409,
            NameIdFamily);
        if (name is not null)
        {
            return name;
        }

        // The other English locales, in the order a font is likely to carry them.
        foreach (int language in (int[])[0x0809, 0x0c09, 0x1009, 0x1409, 0])
        {
            name = TryReadUtf16Name(PlatformMicrosoft, EncodingUnicodeBmp, language,
                NameIdFamily);
            if (name is not null)
            {
                return name;
            }
        }

        name = TryReadLatin1Name(PlatformMacintosh, EncodingMacRoman, 0, NameIdFamily);
        return name ?? "TrueType Font";
    }

    /// Microsoft name records are BIG ENDIAN UTF-16, whatever the host's byte order.
    private string? TryReadUtf16Name(int platformId, int encodingId, int languageId, int nameId)
    {
        int byteLength = 0;
        byte* bytes = stbtt_GetFontNameString(FontInfo, &byteLength, platformId, encodingId,
            languageId, nameId);
        if ((bytes is null) || (byteLength <= 0))
        {
            return null;
        }

        StringBuilder builder = new StringBuilder(byteLength / 2);
        int i = 0;
        while ((i + 1) < byteLength)
        {
            int unit = (bytes[i] << 8) | bytes[i + 1];
            i += 2;

            // Padding nulls appear inside these records; they are not terminators.
            if (unit == 0)
            {
                continue;
            }

            // The basic plane only. A lone surrogate passes through as its own unit value rather
            // than being dropped, which keeps a malformed name readable. A C# string is UTF-16,
            // so the unit IS the character and the Beef's UTF-8 encoding step is gone.
            builder.Append((char)unit);
        }

        return builder.Length == 0 ? null : builder.ToString();
    }

    /// A Macintosh Roman record. Latin-1 and Unicode agree on the first 256 codepoints, so each
    /// byte is its own character.
    private string? TryReadLatin1Name(int platformId, int encodingId, int languageId, int nameId)
    {
        int byteLength = 0;
        byte* bytes = stbtt_GetFontNameString(FontInfo, &byteLength, platformId, encodingId,
            languageId, nameId);
        if ((bytes is null) || (byteLength <= 0))
        {
            return null;
        }

        StringBuilder builder = new StringBuilder(byteLength);
        for (int i = 0; i < byteLength; i++)
        {
            byte value = bytes[i];
            if (value == 0)
            {
                continue;
            }

            builder.Append((char)value);
        }

        return builder.Length == 0 ? null : builder.ToString();
    }
}
