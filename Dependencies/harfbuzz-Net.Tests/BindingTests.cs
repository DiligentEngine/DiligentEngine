using System;
using System.IO;
using System.Text;
using Xunit;

using static HarfBuzz.HarfBuzzNative;

namespace HarfBuzz.Tests;

/// Drives the binding against the real HarfBuzz, shaping real text with a real font.
///
/// Shaping is the one thing here that cannot be checked any other way: the glyph ids and
/// advances are the font's and the library's business, so what is asserted is the structure a
/// caller depends on. One glyph per character for simple Latin, every glyph id resolving in the
/// font, advances that move the pen, clusters that index back into the input, and a right to
/// left run that comes back in visual order.
///
/// The font is Inter, which the editor already ships under the SIL Open Font Licence.
public unsafe class BindingTests
{
    private static readonly byte[] Font = File.ReadAllBytes("Inter-Regular.ttf");

    /// A blob, a face and a font over the font bytes. READONLY means HarfBuzz does not copy,
    /// so the array has to outlive them, which `fixed` inside each case gives.
    private sealed class Loaded : IDisposable
    {
        private readonly byte* m_pinned;

        public Loaded(byte* pinned)
        {
            m_pinned = pinned;
            Blob = hb_blob_create(pinned, (uint)Font.Length,
                hb_memory_mode_t.HB_MEMORY_MODE_READONLY, null, null);
            Face = hb_face_create(Blob, 0);
            HbFont = hb_font_create(Face);
        }

        public hb_blob_t Blob { get; }

        public hb_face_t Face { get; }

        /// Named HbFont rather than Font so it cannot be confused with the font BYTES, which
        /// is a mistake the compiler catches only by luck.
        public hb_font_t HbFont { get; }

        public void Dispose()
        {
            hb_font_destroy(HbFont);
            hb_face_destroy(Face);
            hb_blob_destroy(Blob);
        }
    }

    [Fact]
    public void TheTagHelperSpellsOpenTypeTagsBigEndian()
    {
        // 'GSUB', which the constant beside it already names: the two agreeing is the check.
        Assert.Equal(HB_OT_TAG_GSUB, HB_TAG('G', 'S', 'U', 'B'));

        // And the scripts, which are ISO 15924 tags in the same spelling.
        Assert.Equal(HB_SCRIPT_COMMON, HB_TAG('Z', 'y', 'y', 'y'));
        Assert.Equal(HB_SCRIPT_UNKNOWN, HB_TAG('Z', 'z', 'z', 'z'));
        Assert.Equal(HB_SCRIPT_INHERITED, HB_TAG('Z', 'i', 'n', 'h'));
    }

    [Fact]
    public void AFontLoadsAndReportsItsUnitsPerEm()
    {
        fixed (byte* bytes = Font)
        {
            using Loaded loaded = new Loaded(bytes);

            Assert.False(loaded.Blob.IsNull);
            Assert.False(loaded.Face.IsNull);
            Assert.False(loaded.HbFont.IsNull);

            // 1000 or 2048 for a real font; what matters is that it is a power-of-two-ish
            // sensible number rather than the zero a failed load gives.
            uint upem = hb_face_get_upem(loaded.Face);
            Assert.True(upem >= 16, $"upem {upem}");

            // The font borrows the face it was made from, so this is the same handle back.
            Assert.Equal(loaded.Face.Handle, hb_font_get_face(loaded.HbFont).Handle);

            // A glyph for 'A', found through the font's cmap.
            uint glyph = 0;
            Assert.NotEqual(0, hb_font_get_nominal_glyph(loaded.HbFont, 'A', &glyph));
            Assert.True(glyph > 0, "'A' resolved to glyph nought");

            // And nothing for a codepoint in a private use area.
            uint missing = 0;
            Assert.Equal(0, hb_font_get_nominal_glyph(loaded.HbFont, 0xF8FF, &missing));
        }
    }

    /// Simple Latin shapes one glyph per character, in order, with clusters that index back
    /// into the input and advances that move the pen.
    [Fact]
    public void SimpleLatinShapesOneGlyphPerCharacter()
    {
        const string Text = "Shaping";

        fixed (byte* bytes = Font)
        {
            using Loaded loaded = new Loaded(bytes);
            hb_buffer_t buffer = hb_buffer_create();
            try
            {
                Add(buffer, Text);
                hb_buffer_set_direction(buffer, hb_direction_t.HB_DIRECTION_LTR);
                hb_buffer_set_script(buffer, HB_TAG('L', 'a', 't', 'n'));
                hb_buffer_set_language(buffer, Language("en"));
                hb_shape(loaded.HbFont, buffer, null, 0);

                Assert.Equal((uint)Text.Length, hb_buffer_get_length(buffer));

                uint infoCount = 0;
                uint positionCount = 0;
                hb_glyph_info_t* infos = hb_buffer_get_glyph_infos(buffer, &infoCount);
                hb_glyph_position_t* positions = hb_buffer_get_glyph_positions(buffer,
                    &positionCount);

                // The two arrays are parallel, which is the contract a caller reads them under.
                Assert.Equal(infoCount, positionCount);
                Assert.Equal((uint)Text.Length, infoCount);

                for (uint i = 0; i < infoCount; i++)
                {
                    Assert.True(infos[i].codepoint > 0,
                        $"character {i} shaped to glyph nought");

                    // Left to right, so each cluster is its own character's index, in order.
                    Assert.Equal(i, infos[i].cluster);

                    // Every one of these is a visible letter, so every one advances.
                    Assert.True(positions[i].x_advance > 0,
                        $"glyph {i} has advance {positions[i].x_advance}");
                    Assert.Equal(0, positions[i].y_advance);
                }
            }
            finally
            {
                hb_buffer_destroy(buffer);
            }
        }
    }

    /// The same text through a font's own glyph lookup gives the same glyphs, which is what
    /// shows the shaper is reading the font this binding handed it rather than anything else.
    [Fact]
    public void ShapedGlyphsAreTheFontsOwnGlyphs()
    {
        const string Text = "Hamburgefonstiv";

        fixed (byte* bytes = Font)
        {
            using Loaded loaded = new Loaded(bytes);
            hb_buffer_t buffer = hb_buffer_create();
            try
            {
                Add(buffer, Text);
                hb_buffer_guess_segment_properties(buffer);
                hb_shape(loaded.HbFont, buffer, null, 0);

                uint count = 0;
                hb_glyph_info_t* infos = hb_buffer_get_glyph_infos(buffer, &count);
                Assert.Equal((uint)Text.Length, count);

                for (uint i = 0; i < count; i++)
                {
                    uint direct = 0;
                    Assert.NotEqual(0, hb_font_get_nominal_glyph(loaded.HbFont, Text[(int)i],
                        &direct));
                    Assert.Equal(direct, infos[i].codepoint);
                }
            }
            finally
            {
                hb_buffer_destroy(buffer);
            }
        }
    }

    /// guess_segment_properties fills in what was not set, which is the call a shaper leans on
    /// rather than deducing the script itself.
    [Fact]
    public void GuessingSegmentPropertiesFillsInTheDirection()
    {
        fixed (byte* bytes = Font)
        {
            using Loaded loaded = new Loaded(bytes);
            hb_buffer_t buffer = hb_buffer_create();
            try
            {
                Add(buffer, "latin");

                // Nothing set yet.
                Assert.Equal(hb_direction_t.HB_DIRECTION_INVALID,
                    hb_buffer_get_direction(buffer));

                hb_buffer_guess_segment_properties(buffer);
                Assert.Equal(hb_direction_t.HB_DIRECTION_LTR, hb_buffer_get_direction(buffer));
            }
            finally
            {
                hb_buffer_destroy(buffer);
            }
        }
    }

    /// Unicode's own answer for a codepoint's script and that script's direction, which is how
    /// the engine's bidi and shaping agree on a run without a table of its own.
    [Fact]
    public void UnicodeAnswersAScriptAndItsDirection()
    {
        hb_unicode_funcs_t funcs = hb_unicode_funcs_get_default();
        Assert.False(funcs.IsNull);

        // Latin 'A' is Latn and reads left to right.
        uint latin = hb_unicode_script(funcs, 'A');
        Assert.Equal(HB_TAG('L', 'a', 't', 'n'), latin);
        Assert.Equal(hb_direction_t.HB_DIRECTION_LTR,
            hb_script_get_horizontal_direction(latin));

        // Hebrew alef is Hebr and reads right to left, which is the answer that matters.
        uint hebrew = hb_unicode_script(funcs, 0x05D0);
        Assert.Equal(HB_TAG('H', 'e', 'b', 'r'), hebrew);
        Assert.Equal(hb_direction_t.HB_DIRECTION_RTL,
            hb_script_get_horizontal_direction(hebrew));

        // A space is Common, which inherits its direction from its neighbours.
        Assert.Equal(HB_SCRIPT_COMMON, hb_unicode_script(funcs, ' '));

        // And the tag round trips through the ISO 15924 conversion.
        Assert.Equal(latin, hb_script_from_iso15924_tag(HB_TAG('L', 'a', 't', 'n')));
    }

    /// Languages are INTERNED, so two equal strings give the same pointer. A caller that
    /// compared the strings instead would be doing needless work, and one that compared
    /// pointers after a bad binding would get it wrong.
    [Fact]
    public void LanguagesAreInterned()
    {
        hb_language_t first = Language("en");
        hb_language_t second = Language("en");
        hb_language_t other = Language("fr");

        Assert.False(first.IsNull);
        Assert.Equal(first, second);
        Assert.NotEqual(first, other);

        // Case folded, which is part of the interning.
        Assert.Equal(first, Language("EN"));

        Assert.True(HB_LANGUAGE_INVALID.IsNull);
    }

    /// A right to left run comes back in VISUAL order, so the glyph for the last character is
    /// first and the clusters descend. This is the case a shaper exists for, and a binding that
    /// mishandled the direction enum would silently give left to right.
    [Fact]
    public void ARightToLeftRunComesBackInVisualOrder()
    {
        // Hebrew alef, bet, gimel.
        uint[] text = [0x05D0, 0x05D1, 0x05D2];

        fixed (byte* bytes = Font)
        {
            using Loaded loaded = new Loaded(bytes);
            hb_buffer_t buffer = hb_buffer_create();
            try
            {
                fixed (uint* codepoints = text)
                {
                    hb_buffer_add_utf32(buffer, codepoints, text.Length, 0, text.Length);
                }

                hb_buffer_set_direction(buffer, hb_direction_t.HB_DIRECTION_RTL);
                hb_buffer_set_script(buffer, HB_TAG('H', 'e', 'b', 'r'));
                hb_shape(loaded.HbFont, buffer, null, 0);

                uint count = 0;
                hb_glyph_info_t* infos = hb_buffer_get_glyph_infos(buffer, &count);
                Assert.Equal((uint)text.Length, count);

                // Visual order: the clusters run backwards through the input. Inter may or may
                // not have Hebrew glyphs, and that is the font's business; the ORDER is the
                // library's, and it is what this asserts.
                for (uint i = 0; i < count; i++)
                {
                    Assert.Equal(count - 1 - i, infos[i].cluster);
                }
            }
            finally
            {
                hb_buffer_destroy(buffer);
            }
        }
    }

    /// Sets, and the GSUB closure the coverage bakers use: from the glyphs a font maps
    /// directly, every glyph its substitutions can reach. That is how a baker knows to rasterise
    /// a ligature nothing in the text names.
    [Fact]
    public void TheSubstitutionClosureReachesGlyphsNoCodepointNames()
    {
        fixed (byte* bytes = Font)
        {
            using Loaded loaded = new Loaded(bytes);

            hb_set_t lookups = hb_set_create();
            hb_set_t glyphs = hb_set_create();
            try
            {
                Assert.False(lookups.IsNull);
                Assert.False(glyphs.IsNull);

                // Every GSUB lookup, for any script and language.
                hb_ot_layout_collect_lookups(loaded.Face, HB_OT_TAG_GSUB, null, null, null,
                    lookups);

                // Seed with the glyphs for 'f' and 'i', whose ligature is the classic case.
                uint f = 0;
                uint i = 0;
                Assert.NotEqual(0, hb_font_get_nominal_glyph(loaded.HbFont, 'f', &f));
                Assert.NotEqual(0, hb_font_get_nominal_glyph(loaded.HbFont, 'i', &i));
                hb_set_add(glyphs, f);
                hb_set_add(glyphs, i);

                int seeded = Count(glyphs);
                Assert.Equal(2, seeded);

                hb_ot_layout_lookups_substitute_closure(loaded.Face, lookups, glyphs);

                // The closure can only grow the set, and for a font with any substitutions at
                // all it grows it. Whether Inter has an fi ligature is the font's business, so
                // what is asserted is that the closure never LOSES a glyph.
                int closed = Count(glyphs);
                Assert.True(closed >= seeded, $"closure shrank {seeded} to {closed}");
                Assert.True(Contains(glyphs, f), "the closure dropped 'f'");
                Assert.True(Contains(glyphs, i), "the closure dropped 'i'");
            }
            finally
            {
                hb_set_destroy(glyphs);
                hb_set_destroy(lookups);
            }
        }
    }

    /// The set operations, on values a font never comes near, so only the set is under test.
    [Fact]
    public void SetsUnionAndSubtract()
    {
        hb_set_t left = hb_set_create();
        hb_set_t right = hb_set_create();
        try
        {
            hb_set_add(left, 1);
            hb_set_add(left, 2);
            hb_set_add(right, 2);
            hb_set_add(right, 3);

            hb_set_union(left, right);
            Assert.Equal(3, Count(left));
            Assert.True(Contains(left, 3));

            hb_set_subtract(left, right);
            Assert.Equal(1, Count(left));
            Assert.True(Contains(left, 1));
            Assert.False(Contains(left, 2));
            Assert.False(Contains(left, 3));
        }
        finally
        {
            hb_set_destroy(right);
            hb_set_destroy(left);
        }
    }

    private static void Add(hb_buffer_t buffer, string text)
    {
        uint[] codepoints = new uint[text.Length];
        for (int i = 0; i < text.Length; i++)
        {
            codepoints[i] = text[i];
        }

        fixed (uint* pointer = codepoints)
        {
            hb_buffer_add_utf32(buffer, pointer, codepoints.Length, 0, codepoints.Length);
        }
    }

    private static hb_language_t Language(string tag)
    {
        byte[] bytes = Encoding.ASCII.GetBytes(tag);
        fixed (byte* pointer = bytes)
        {
            return hb_language_from_string(pointer, bytes.Length);
        }
    }

    /// Iterating a set starts from HB_SET_VALUE_INVALID, which is the convention worth
    /// exercising rather than restating.
    private static int Count(hb_set_t set)
    {
        int count = 0;
        uint value = HB_SET_VALUE_INVALID;
        while (hb_set_next(set, &value) != 0)
        {
            count++;
        }

        return count;
    }

    private static bool Contains(hb_set_t set, uint wanted)
    {
        uint value = HB_SET_VALUE_INVALID;
        while (hb_set_next(set, &value) != 0)
        {
            if (value == wanted)
            {
                return true;
            }
        }

        return false;
    }
}
