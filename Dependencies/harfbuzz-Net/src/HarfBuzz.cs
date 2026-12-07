using System;
using System.Runtime.InteropServices;

namespace HarfBuzz;

/*
 * HarfBuzz - OpenType text shaping.
 *
 * Source: https://github.com/harfbuzz/harfbuzz
 * Version: 14.5.1
 * License: "Old MIT" (harfbuzz/COPYING); the Universal Shaping Engine tables partly MIT
 * (harfbuzz/src/ms-use/COPYING).
 *
 * HarfBuzz is a C API already, so this binds it directly with no wrapper in between. It declares
 * only what the engine's shaper calls: blobs, faces and fonts over a font file in memory, a
 * buffer of UTF-32 shaped with a direction, script and language, the glyphs and positions read
 * back, and the GSUB closure the bakers use to find the glyphs a font's substitutions reach. The
 * rest of the library is there to bind when it is needed.
 *
 * Nothing above the font services sees these types: the engine's own ITextShaper is the
 * interface, and HarfBuzz one implementation of it.
 */

/// The opaque handles. Each is a `readonly struct` over a pointer rather than a raw `void*`, so
/// a face cannot be passed where a font belongs: the Beef's empty `[CRepr] struct` declarations
/// were distinct types too, and these keep that.
[StructLayout(LayoutKind.Sequential)]
public readonly struct hb_blob_t(nint handle)
{
    public readonly nint Handle = handle;

    public bool IsNull => Handle == 0;
}

[StructLayout(LayoutKind.Sequential)]
public readonly struct hb_face_t(nint handle)
{
    public readonly nint Handle = handle;

    public bool IsNull => Handle == 0;
}

[StructLayout(LayoutKind.Sequential)]
public readonly struct hb_font_t(nint handle)
{
    public readonly nint Handle = handle;

    public bool IsNull => Handle == 0;
}

[StructLayout(LayoutKind.Sequential)]
public readonly struct hb_buffer_t(nint handle)
{
    public readonly nint Handle = handle;

    public bool IsNull => Handle == 0;
}

[StructLayout(LayoutKind.Sequential)]
public readonly struct hb_set_t(nint handle)
{
    public readonly nint Handle = handle;

    public bool IsNull => Handle == 0;
}

[StructLayout(LayoutKind.Sequential)]
public readonly struct hb_unicode_funcs_t(nint handle)
{
    public readonly nint Handle = handle;

    public bool IsNull => Handle == 0;
}

/// Interned: equal languages are the same pointer, which is why it is compared by handle rather
/// than by the string it came from.
[StructLayout(LayoutKind.Sequential)]
public readonly struct hb_language_t(nint handle) : IEquatable<hb_language_t>
{
    public readonly nint Handle = handle;

    public bool IsNull => Handle == 0;

    public static bool operator ==(hb_language_t left, hb_language_t right)
        => left.Handle == right.Handle;

    public static bool operator !=(hb_language_t left, hb_language_t right)
        => left.Handle != right.Handle;

    public bool Equals(hb_language_t other) => Handle == other.Handle;

    public override bool Equals(object? obj) => obj is hb_language_t other && Equals(other);

    public override int GetHashCode() => Handle.GetHashCode();
}

public enum hb_direction_t
{
    HB_DIRECTION_INVALID = 0,
    HB_DIRECTION_LTR = 4,
    HB_DIRECTION_RTL,
    HB_DIRECTION_TTB,
    HB_DIRECTION_BTT,
}

public enum hb_memory_mode_t
{
    HB_MEMORY_MODE_DUPLICATE,

    /// The caller keeps the bytes alive and unchanged for the blob's lifetime.
    HB_MEMORY_MODE_READONLY,
    HB_MEMORY_MODE_WRITABLE,
    HB_MEMORY_MODE_READONLY_MAY_MAKE_WRITABLE,
}

public enum hb_buffer_cluster_level_t
{
    HB_BUFFER_CLUSTER_LEVEL_MONOTONE_GRAPHEMES = 0,

    /// Clusters in characters, in order: what GlyphPosition counts.
    HB_BUFFER_CLUSTER_LEVEL_MONOTONE_CHARACTERS = 1,
    HB_BUFFER_CLUSTER_LEVEL_CHARACTERS = 2,
    HB_BUFFER_CLUSTER_LEVEL_GRAPHEMES = 3,

    /// The same value as MONOTONE_GRAPHEMES, which the Beef needed `[AllowDuplicates]` for.
    HB_BUFFER_CLUSTER_LEVEL_DEFAULT = HB_BUFFER_CLUSTER_LEVEL_MONOTONE_GRAPHEMES,
}

/// After hb_shape, `codepoint` is the glyph index.
[StructLayout(LayoutKind.Sequential)]
public struct hb_glyph_info_t
{
    public uint codepoint;
    private uint m_mask;
    public uint cluster;
    private uint m_var1;
    private uint m_var2;
}

/// In font units unless the font's scale was set.
[StructLayout(LayoutKind.Sequential)]
public struct hb_glyph_position_t
{
    public int x_advance;
    public int y_advance;
    public int x_offset;
    public int y_offset;
    private uint m_var0;
}

[StructLayout(LayoutKind.Sequential)]
public struct hb_feature_t
{
    public uint tag;
    public uint value;
    public uint start;
    public uint end;
}

public static unsafe partial class HarfBuzzNative
{
    public const uint HB_TAG_NONE = 0;
    public const uint HB_CODEPOINT_INVALID = uint.MaxValue;
    public const uint HB_SET_VALUE_INVALID = HB_CODEPOINT_INVALID;
    public const uint HB_OT_TAG_GSUB = 0x47535542; // 'GSUB'

    public const uint HB_SCRIPT_COMMON = 0x5A797979; // 'Zyyy'
    public const uint HB_SCRIPT_INHERITED = 0x5A696E68; // 'Zinh'
    public const uint HB_SCRIPT_UNKNOWN = 0x5A7A7A7A; // 'Zzzz'
    public const uint HB_SCRIPT_INVALID = HB_TAG_NONE;

    private const string LibraryName = "harfbuzz";

    /// A null language, which is what HarfBuzz reads as "not set". Not a const, because the
    /// handle type is a struct.
    public static hb_language_t HB_LANGUAGE_INVALID => default;

    /// Four characters into a tag, big endian, which is how every OpenType tag is spelled.
    public static uint HB_TAG(char c1, char c2, char c3, char c4)
        => ((uint)(byte)c1 << 24) | ((uint)(byte)c2 << 16) | ((uint)(byte)c3 << 8) | (byte)c4;

    // ---- blobs, faces and fonts ------------------------------------------------------

    [LibraryImport(LibraryName)]
    public static partial hb_blob_t hb_blob_create(byte* data, uint length,
        hb_memory_mode_t mode, void* user_data,
        delegate* unmanaged[Cdecl]<void*, void> destroy);

    [LibraryImport(LibraryName)]
    public static partial void hb_blob_destroy(hb_blob_t blob);

    /// References the blob: it may be destroyed after.
    [LibraryImport(LibraryName)]
    public static partial hb_face_t hb_face_create(hb_blob_t blob, uint index);

    [LibraryImport(LibraryName)]
    public static partial void hb_face_destroy(hb_face_t face);

    [LibraryImport(LibraryName)]
    public static partial uint hb_face_get_upem(hb_face_t face);

    /// References the face: it may be destroyed after.
    [LibraryImport(LibraryName)]
    public static partial hb_font_t hb_font_create(hb_face_t face);

    [LibraryImport(LibraryName)]
    public static partial void hb_font_destroy(hb_font_t font);

    /// BORROWED from the font.
    [LibraryImport(LibraryName)]
    public static partial hb_face_t hb_font_get_face(hb_font_t font);

    [LibraryImport(LibraryName)]
    public static partial void hb_font_get_scale(hb_font_t font, int* x_scale, int* y_scale);

    [LibraryImport(LibraryName)]
    public static partial int hb_font_get_nominal_glyph(hb_font_t font, uint unicode,
        uint* glyph);

    // ---- buffers and shaping ---------------------------------------------------------

    [LibraryImport(LibraryName)]
    public static partial hb_buffer_t hb_buffer_create();

    [LibraryImport(LibraryName)]
    public static partial void hb_buffer_destroy(hb_buffer_t buffer);

    [LibraryImport(LibraryName)]
    public static partial void hb_buffer_set_direction(hb_buffer_t buffer,
        hb_direction_t direction);

    [LibraryImport(LibraryName)]
    public static partial hb_direction_t hb_buffer_get_direction(hb_buffer_t buffer);

    [LibraryImport(LibraryName)]
    public static partial void hb_buffer_set_script(hb_buffer_t buffer, uint script);

    [LibraryImport(LibraryName)]
    public static partial void hb_buffer_set_language(hb_buffer_t buffer,
        hb_language_t language);

    /// Fills in whatever of the direction, script and language is still unset.
    [LibraryImport(LibraryName)]
    public static partial void hb_buffer_guess_segment_properties(hb_buffer_t buffer);

    [LibraryImport(LibraryName)]
    public static partial void hb_buffer_set_cluster_level(hb_buffer_t buffer,
        hb_buffer_cluster_level_t cluster_level);

    /// Adds `item_length` characters from `item_offset` of `text`; the rest is context.
    [LibraryImport(LibraryName)]
    public static partial void hb_buffer_add_utf32(hb_buffer_t buffer, uint* text,
        int text_length, uint item_offset, int item_length);

    [LibraryImport(LibraryName)]
    public static partial uint hb_buffer_get_length(hb_buffer_t buffer);

    /// BORROWED from the buffer, valid until it changes.
    [LibraryImport(LibraryName)]
    public static partial hb_glyph_info_t* hb_buffer_get_glyph_infos(hb_buffer_t buffer,
        uint* length);

    /// BORROWED from the buffer, valid until it changes.
    [LibraryImport(LibraryName)]
    public static partial hb_glyph_position_t* hb_buffer_get_glyph_positions(hb_buffer_t buffer,
        uint* length);

    [LibraryImport(LibraryName)]
    public static partial void hb_shape(hb_font_t font, hb_buffer_t buffer,
        hb_feature_t* features, uint num_features);

    // ---- scripts and languages -------------------------------------------------------

    /// `len` -1 reads to the terminating nul.
    [LibraryImport(LibraryName)]
    public static partial hb_language_t hb_language_from_string(byte* str, int len);

    [LibraryImport(LibraryName)]
    public static partial uint hb_script_from_iso15924_tag(uint tag);

    [LibraryImport(LibraryName)]
    public static partial hb_direction_t hb_script_get_horizontal_direction(uint script);

    [LibraryImport(LibraryName)]
    public static partial hb_unicode_funcs_t hb_unicode_funcs_get_default();

    [LibraryImport(LibraryName)]
    public static partial uint hb_unicode_script(hb_unicode_funcs_t ufuncs, uint unicode);

    // ---- sets and the substitution closure -------------------------------------------

    [LibraryImport(LibraryName)]
    public static partial hb_set_t hb_set_create();

    [LibraryImport(LibraryName)]
    public static partial void hb_set_destroy(hb_set_t set);

    [LibraryImport(LibraryName)]
    public static partial void hb_set_add(hb_set_t set, uint codepoint);

    [LibraryImport(LibraryName)]
    public static partial void hb_set_union(hb_set_t set, hb_set_t other);

    [LibraryImport(LibraryName)]
    public static partial void hb_set_subtract(hb_set_t set, hb_set_t other);

    /// Start from HB_SET_VALUE_INVALID; false once past the last.
    [LibraryImport(LibraryName)]
    public static partial int hb_set_next(hb_set_t set, uint* codepoint);

    /// The lookups of `table_tag` the scripts, languages and features name; null for any.
    [LibraryImport(LibraryName)]
    public static partial void hb_ot_layout_collect_lookups(hb_face_t face, uint table_tag,
        uint* scripts, uint* languages, uint* features, hb_set_t lookup_indexes);

    /// Adds to `glyphs` every glyph the lookups can substitute from those already in it.
    [LibraryImport(LibraryName)]
    public static partial void hb_ot_layout_lookups_substitute_closure(hb_face_t face,
        hb_set_t lookups, hb_set_t glyphs);
}
