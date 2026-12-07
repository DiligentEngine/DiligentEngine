using System.Runtime.InteropServices;

namespace StbTrueType;

/*
 * stb_truetype.h - v1.26 - public domain, by Sean Barrett / RAD Game Tools.
 *
 * Source: https://github.com/nothings/stb
 * License: MIT or public domain, the caller's choice (stb_truetype/LICENSE).
 *
 * NO SECURITY GUARANTEE: the library does no range checking of the offsets it finds in a file,
 * so a malicious font can make it read arbitrary memory. It is for fonts the engine ships or a
 * user chose, never for a font off a network.
 *
 * Header only, so stb_truetype-c/ is the one translation unit that defines
 * STB_TRUETYPE_IMPLEMENTATION and this binds the header's own declarations.
 */

/// A private structure, declared because the font info holds six of them by value and the
/// layout has to match.
[StructLayout(LayoutKind.Sequential)]
public unsafe struct stbtt__buf
{
    public byte* data;
    public int cursor;
    public int size;
}

[StructLayout(LayoutKind.Sequential)]
public struct stbtt_bakedchar
{
    /// Coordinates of the bbox in the bitmap.
    public ushort x0;
    public ushort y0;
    public ushort x1;
    public ushort y1;

    public float xoff;
    public float yoff;
    public float xadvance;
}

[StructLayout(LayoutKind.Sequential)]
public struct stbtt_aligned_quad
{
    /// Top left.
    public float x0;
    public float y0;
    public float s0;
    public float t0;

    /// Bottom right.
    public float x1;
    public float y1;
    public float s1;
    public float t1;
}

[StructLayout(LayoutKind.Sequential)]
public struct stbtt_packedchar
{
    /// Coordinates of the bbox in the bitmap.
    public ushort x0;
    public ushort y0;
    public ushort x1;
    public ushort y1;

    public float xoff;
    public float yoff;
    public float xadvance;
    public float xoff2;
    public float yoff2;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct stbtt_pack_range
{
    public float font_size;

    /// Non-zero: the chars are continuous and this is the first codepoint.
    public int first_unicode_codepoint_in_range;

    /// Non-zero: an array of codepoints instead.
    public int* array_of_unicode_codepoints;

    public int num_chars;

    /// Output.
    public stbtt_packedchar* chardata_for_range;

    /// Do not set these; they are used internally.
    public byte h_oversample;
    public byte v_oversample;
}

/// Opaque: everything needed from PackBegin to PackEnd. Declared by layout because a caller
/// allocates one.
[StructLayout(LayoutKind.Sequential)]
public unsafe struct stbtt_pack_context
{
    public void* user_allocator_context;
    public void* pack_info;
    public int width;
    public int height;
    public int stride_in_bytes;
    public int padding;
    public int skip_missing;
    public uint h_oversample;
    public uint v_oversample;
    public byte* pixels;
    public void* nodes;
}

/// Public so a caller can declare one, but treat it as opaque.
[StructLayout(LayoutKind.Sequential)]
public unsafe struct stbtt_fontinfo
{
    public void* userdata;

    /// The .ttf file's bytes.
    public byte* data;

    /// Offset of the start of the font.
    public int fontstart;

    /// Needed for range checking.
    public int numGlyphs;

    /// Table locations as offsets from the start of the .ttf.
    public int loca;
    public int head;
    public int glyf;
    public int hhea;
    public int hmtx;
    public int kern;
    public int gpos;
    public int svg;

    /// A cmap mapping for the chosen character encoding.
    public int index_map;

    /// The format needed to map from glyph index to glyph.
    public int indexToLocFormat;

    public stbtt__buf cff;
    public stbtt__buf charstrings;
    public stbtt__buf gsubrs;
    public stbtt__buf subrs;
    public stbtt__buf fontdicts;
    public stbtt__buf fdselect;
}

[StructLayout(LayoutKind.Sequential)]
public struct stbtt_kerningentry
{
    /// Use stbtt_FindGlyphIndex.
    public int glyph1;
    public int glyph2;
    public int advance;
}

public enum STBTT_v
{
    STBTT_vmove = 1,
    STBTT_vline,
    STBTT_vcurve,
    STBTT_vcubic,
}

[StructLayout(LayoutKind.Sequential)]
public struct stbtt_vertex
{
    public short x;
    public short y;
    public short cx;
    public short cy;
    public short cx1;
    public short cy1;
    public byte type;
    public byte padding;
}

[StructLayout(LayoutKind.Sequential)]
public unsafe struct stbtt__bitmap
{
    public int w;
    public int h;
    public int stride;
    public byte* pixels;
}

/// stb_truetype's own FALLBACK rect, which is what the library is compiled with: the stub does
/// not include stb_rect_pack.h, whose rect orders its fields differently.
///
/// The field ORDER here is load bearing and is not stb_rect_pack's. Getting it from the wrong
/// header gives a struct that compiles and packs nothing.
[StructLayout(LayoutKind.Sequential)]
public struct stbrp_rect
{
    public int x;
    public int y;
    public int id;
    public int w;
    public int h;

    /// Non-zero if the packing is valid.
    public int was_packed;
}

public enum STBTT_MACSTYLE
{
    STBTT_MACSTYLE_DONTCARE = 0,
    STBTT_MACSTYLE_BOLD = 1,
    STBTT_MACSTYLE_ITALIC = 2,
    STBTT_MACSTYLE_UNDERSCORE = 4,

    /// NOT the same as 0: this makes the bitfield be checked for zero.
    STBTT_MACSTYLE_NONE = 8,
}

public enum STBTT_PLATFORM_ID
{
    STBTT_PLATFORM_ID_UNICODE = 0,
    STBTT_PLATFORM_ID_MAC = 1,
    STBTT_PLATFORM_ID_ISO = 2,
    STBTT_PLATFORM_ID_MICROSOFT = 3,
}

public enum STBTT_UNICODE_EID
{
    STBTT_UNICODE_EID_UNICODE_1_0 = 0,
    STBTT_UNICODE_EID_UNICODE_1_1 = 1,
    STBTT_UNICODE_EID_ISO_10646 = 2,
    STBTT_UNICODE_EID_UNICODE_2_0_BMP = 3,
    STBTT_UNICODE_EID_UNICODE_2_0_FULL = 4,
}

public enum STBTT_MS_EID
{
    STBTT_MS_EID_SYMBOL = 0,
    STBTT_MS_EID_UNICODE_BMP = 1,
    STBTT_MS_EID_SHIFTJIS = 2,
    STBTT_MS_EID_UNICODE_FULL = 10,
}

public enum STBTT_MAC_EID
{
    STBTT_MAC_EID_ROMAN = 0,
    STBTT_MAC_EID_JAPANESE = 1,
    STBTT_MAC_EID_CHINESE_TRAD = 2,
    STBTT_MAC_EID_KOREAN = 3,
    STBTT_MAC_EID_ARABIC = 4,
    STBTT_MAC_EID_HEBREW = 5,
    STBTT_MAC_EID_GREEK = 6,
    STBTT_MAC_EID_RUSSIAN = 7,
}

public static unsafe partial class StbTrueTypeNative
{
    private const string LibraryName = "stb_truetype";

    /// A font size wrapped in this is a POINT size, as computed by
    /// stbtt_ScaleForMappingEmToPixels, rather than the full ascender to descender height.
    /// The Beef had a mixin; a method reads the same at the call.
    public static float STBTT_POINT_SIZE(float x) => -x;

    // ---- texture baking: the simple API ----

    /// Positive: the first unused row of the bitmap. Negative: minus the number of characters
    /// that fit. Nought: nothing fit and no rows were used.
    [LibraryImport(LibraryName)]
    public static partial int stbtt_BakeFontBitmap(byte* data, int offset, float pixel_height,
        byte* pixels, int pw, int ph, int first_char, int num_chars,
        stbtt_bakedchar* chardata);

    /// Call with char_index = 'character - first_char'. The coordinate system assumes y
    /// increases downwards, and characters extend both above and below the current position.
    [LibraryImport(LibraryName)]
    public static partial void stbtt_GetBakedQuad(stbtt_bakedchar* chardata, int pw, int ph,
        int char_index, float* xpos, float* ypos, stbtt_aligned_quad* q, int opengl_fillrule);

    /// The font's vertical metrics without creating a font first.
    [LibraryImport(LibraryName)]
    public static partial void stbtt_GetScaledFontVMetrics(byte* fontdata, int index, float size,
        float* ascent, float* descent, float* lineGap);

    // ---- texture baking: the packing API ----

    /// Nought on failure, one on success. The bitmap is one channel, width * height, and
    /// stride_in_bytes of nought means the rows are packed tightly.
    [LibraryImport(LibraryName)]
    public static partial int stbtt_PackBegin(stbtt_pack_context* spc, byte* pixels, int width,
        int height, int stride_in_bytes, int padding, void* alloc_context);

    [LibraryImport(LibraryName)]
    public static partial void stbtt_PackEnd(stbtt_pack_context* spc);

    [LibraryImport(LibraryName)]
    public static partial int stbtt_PackFontRange(stbtt_pack_context* spc, byte* fontdata,
        int font_index, float font_size, int first_unicode_char_in_range,
        int num_chars_in_range, stbtt_packedchar* chardata_for_range);

    /// Usually a better packed bitmap than several PackFontRange calls, and it may be called
    /// more than once between a PackBegin and a PackEnd.
    [LibraryImport(LibraryName)]
    public static partial int stbtt_PackFontRanges(stbtt_pack_context* spc, byte* fontdata,
        int font_index, stbtt_pack_range* ranges, int num_ranges);

    /// Oversampling buys subpixel positioning quality at small sizes, at
    /// h_oversample * v_oversample the storage. Set it BEFORE PackFontRangesGatherRects.
    [LibraryImport(LibraryName)]
    public static partial void stbtt_PackSetOversampling(stbtt_pack_context* spc,
        uint h_oversample, uint v_oversample);

    /// Non-zero: skip codepoints with no glyph. Nought, the default: they get the font's
    /// missing character glyph, typically an empty box.
    [LibraryImport(LibraryName)]
    public static partial void stbtt_PackSetSkipMissingCodepoints(stbtt_pack_context* spc,
        int skip);

    [LibraryImport(LibraryName)]
    public static partial void stbtt_GetPackedQuad(stbtt_packedchar* chardata, int pw, int ph,
        int char_index, float* xpos, float* ypos, stbtt_aligned_quad* q, int align_to_integer);

    /// These three in sequence are roughly PackFontRanges, for a caller that wants control over
    /// the packing of several fonts or its own data in the same texture.
    [LibraryImport(LibraryName)]
    public static partial int stbtt_PackFontRangesGatherRects(stbtt_pack_context* spc,
        stbtt_fontinfo* info, stbtt_pack_range* ranges, int num_ranges, stbrp_rect* rects);

    [LibraryImport(LibraryName)]
    public static partial void stbtt_PackFontRangesPackRects(stbtt_pack_context* spc,
        stbrp_rect* rects, int num_rects);

    [LibraryImport(LibraryName)]
    public static partial int stbtt_PackFontRangesRenderIntoRects(stbtt_pack_context* spc,
        stbtt_fontinfo* info, stbtt_pack_range* ranges, int num_ranges, stbrp_rect* rects);

    // ---- font loading ----

    /// A .ttc may hold several fonts; a .ttf holds one. Minus one on error.
    [LibraryImport(LibraryName)]
    public static partial int stbtt_GetNumberOfFonts(byte* data);

    /// The offset of the font at this index, or minus one when it is out of range.
    [LibraryImport(LibraryName)]
    public static partial int stbtt_GetFontOffsetForIndex(byte* data, int index);

    /// The caller allocates the fontinfo and this fills it out; nothing frees it, because its
    /// contents are pure value data. Nought on failure.
    [LibraryImport(LibraryName)]
    public static partial int stbtt_InitFont(stbtt_fontinfo* info, byte* data, int offset);

    // ---- character to glyph index ----

    /// For several operations on one character, find its glyph once and use the glyph forms.
    [LibraryImport(LibraryName)]
    public static partial int stbtt_FindGlyphIndex(stbtt_fontinfo* info,
        int unicode_codepoint);

    // ---- metrics ----

    [LibraryImport(LibraryName)]
    public static partial float stbtt_ScaleForPixelHeight(stbtt_fontinfo* info, float pixels);

    [LibraryImport(LibraryName)]
    public static partial float stbtt_ScaleForMappingEmToPixels(stbtt_fontinfo* info,
        float pixels);

    [LibraryImport(LibraryName)]
    public static partial void stbtt_GetFontVMetrics(stbtt_fontinfo* info, int* ascent,
        int* descent, int* lineGap);

    [LibraryImport(LibraryName)]
    public static partial int stbtt_GetFontVMetricsOS2(stbtt_fontinfo* info, int* typoAscent,
        int* typoDescent, int* typoLineGap);

    [LibraryImport(LibraryName)]
    public static partial void stbtt_GetFontBoundingBox(stbtt_fontinfo* info, int* x0, int* y0,
        int* x1, int* y1);

    [LibraryImport(LibraryName)]
    public static partial void stbtt_GetCodepointHMetrics(stbtt_fontinfo* info, int codepoint,
        int* advanceWidth, int* leftSideBearing);

    [LibraryImport(LibraryName)]
    public static partial int stbtt_GetCodepointKernAdvance(stbtt_fontinfo* info, int ch1,
        int ch2);

    [LibraryImport(LibraryName)]
    public static partial int stbtt_GetCodepointBox(stbtt_fontinfo* info, int codepoint, int* x0,
        int* y0, int* x1, int* y1);

    [LibraryImport(LibraryName)]
    public static partial void stbtt_GetGlyphHMetrics(stbtt_fontinfo* info, int glyph_index,
        int* advanceWidth, int* leftSideBearing);

    [LibraryImport(LibraryName)]
    public static partial int stbtt_GetGlyphKernAdvance(stbtt_fontinfo* info, int glyph1,
        int glyph2);

    [LibraryImport(LibraryName)]
    public static partial int stbtt_GetGlyphBox(stbtt_fontinfo* info, int glyph_index, int* x0,
        int* y0, int* x1, int* y1);

    [LibraryImport(LibraryName)]
    public static partial int stbtt_GetKerningTableLength(stbtt_fontinfo* info);

    [LibraryImport(LibraryName)]
    public static partial int stbtt_GetKerningTable(stbtt_fontinfo* info,
        stbtt_kerningentry* table, int table_length);

    // ---- glyph shapes ----

    [LibraryImport(LibraryName)]
    public static partial int stbtt_IsGlyphEmpty(stbtt_fontinfo* info, int glyph_index);

    [LibraryImport(LibraryName)]
    public static partial int stbtt_GetCodepointShape(stbtt_fontinfo* info,
        int unicode_codepoint, stbtt_vertex** vertices);

    [LibraryImport(LibraryName)]
    public static partial int stbtt_GetGlyphShape(stbtt_fontinfo* info, int glyph_index,
        stbtt_vertex** vertices);

    [LibraryImport(LibraryName)]
    public static partial void stbtt_FreeShape(stbtt_fontinfo* info, stbtt_vertex* vertices);

    [LibraryImport(LibraryName)]
    public static partial byte* stbtt_FindSVGDoc(stbtt_fontinfo* info, int gl);

    [LibraryImport(LibraryName)]
    public static partial int stbtt_GetCodepointSVG(stbtt_fontinfo* info,
        int unicode_codepoint, byte** svg);

    [LibraryImport(LibraryName)]
    public static partial int stbtt_GetGlyphSVG(stbtt_fontinfo* info, int gl, byte** svg);

    // ---- bitmaps ----

    [LibraryImport(LibraryName)]
    public static partial void stbtt_FreeBitmap(byte* bitmap, void* userdata);

    [LibraryImport(LibraryName)]
    public static partial byte* stbtt_GetCodepointBitmap(stbtt_fontinfo* info, float scale_x,
        float scale_y, int codepoint, int* width, int* height, int* xoff, int* yoff);

    [LibraryImport(LibraryName)]
    public static partial byte* stbtt_GetCodepointBitmapSubpixel(stbtt_fontinfo* info,
        float scale_x, float scale_y, float shift_x, float shift_y, int codepoint, int* width,
        int* height, int* xoff, int* yoff);

    [LibraryImport(LibraryName)]
    public static partial void stbtt_MakeCodepointBitmap(stbtt_fontinfo* info, byte* output,
        int out_w, int out_h, int out_stride, float scale_x, float scale_y, int codepoint);

    [LibraryImport(LibraryName)]
    public static partial void stbtt_MakeCodepointBitmapSubpixel(stbtt_fontinfo* info,
        byte* output, int out_w, int out_h, int out_stride, float scale_x, float scale_y,
        float shift_x, float shift_y, int codepoint);

    [LibraryImport(LibraryName)]
    public static partial void stbtt_MakeCodepointBitmapSubpixelPrefilter(stbtt_fontinfo* info,
        byte* output, int out_w, int out_h, int out_stride, float scale_x, float scale_y,
        float shift_x, float shift_y, int oversample_x, int oversample_y, float* sub_x,
        float* sub_y, int codepoint);

    [LibraryImport(LibraryName)]
    public static partial void stbtt_GetCodepointBitmapBox(stbtt_fontinfo* font, int codepoint,
        float scale_x, float scale_y, int* ix0, int* iy0, int* ix1, int* iy1);

    [LibraryImport(LibraryName)]
    public static partial void stbtt_GetCodepointBitmapBoxSubpixel(stbtt_fontinfo* font,
        int codepoint, float scale_x, float scale_y, float shift_x, float shift_y, int* ix0,
        int* iy0, int* ix1, int* iy1);

    [LibraryImport(LibraryName)]
    public static partial byte* stbtt_GetGlyphBitmap(stbtt_fontinfo* info, float scale_x,
        float scale_y, int glyph, int* width, int* height, int* xoff, int* yoff);

    [LibraryImport(LibraryName)]
    public static partial byte* stbtt_GetGlyphBitmapSubpixel(stbtt_fontinfo* info, float scale_x,
        float scale_y, float shift_x, float shift_y, int glyph, int* width, int* height,
        int* xoff, int* yoff);

    [LibraryImport(LibraryName)]
    public static partial void stbtt_MakeGlyphBitmap(stbtt_fontinfo* info, byte* output,
        int out_w, int out_h, int out_stride, float scale_x, float scale_y, int glyph);

    [LibraryImport(LibraryName)]
    public static partial void stbtt_MakeGlyphBitmapSubpixel(stbtt_fontinfo* info, byte* output,
        int out_w, int out_h, int out_stride, float scale_x, float scale_y, float shift_x,
        float shift_y, int glyph);

    [LibraryImport(LibraryName)]
    public static partial void stbtt_MakeGlyphBitmapSubpixelPrefilter(stbtt_fontinfo* info,
        byte* output, int out_w, int out_h, int out_stride, float scale_x, float scale_y,
        float shift_x, float shift_y, int oversample_x, int oversample_y, float* sub_x,
        float* sub_y, int glyph);

    [LibraryImport(LibraryName)]
    public static partial void stbtt_GetGlyphBitmapBox(stbtt_fontinfo* font, int glyph,
        float scale_x, float scale_y, int* ix0, int* iy0, int* ix1, int* iy1);

    [LibraryImport(LibraryName)]
    public static partial void stbtt_GetGlyphBitmapBoxSubpixel(stbtt_fontinfo* font, int glyph,
        float scale_x, float scale_y, float shift_x, float shift_y, int* ix0, int* iy0,
        int* ix1, int* iy1);

    /// Rasterises a shape into a one channel bitmap.
    [LibraryImport(LibraryName)]
    public static partial void stbtt_Rasterize(stbtt__bitmap* result, float flatness_in_pixels,
        stbtt_vertex* vertices, int num_verts, float scale_x, float scale_y, float shift_x,
        float shift_y, int x_off, int y_off, int invert, void* userdata);

    // ---- signed distance fields ----

    [LibraryImport(LibraryName)]
    public static partial void stbtt_FreeSDF(byte* bitmap, void* userdata);

    [LibraryImport(LibraryName)]
    public static partial byte* stbtt_GetGlyphSDF(stbtt_fontinfo* info, float scale, int glyph,
        int padding, byte onedge_value, float pixel_dist_scale, int* width, int* height,
        int* xoff, int* yoff);

    [LibraryImport(LibraryName)]
    public static partial byte* stbtt_GetCodepointSDF(stbtt_fontinfo* info, float scale,
        int codepoint, int padding, byte onedge_value, float pixel_dist_scale, int* width,
        int* height, int* xoff, int* yoff);

    // ---- finding a font in a collection ----

    [LibraryImport(LibraryName)]
    public static partial int stbtt_FindMatchingFont(byte* fontdata, byte* name, int flags);

    [LibraryImport(LibraryName)]
    public static partial int stbtt_CompareUTF8toUTF16_bigendian(byte* s1, int len1, byte* s2,
        int len2);

    [LibraryImport(LibraryName)]
    public static partial byte* stbtt_GetFontNameString(stbtt_fontinfo* font, int* length,
        int platformID, int encodingID, int languageID, int nameID);
}
