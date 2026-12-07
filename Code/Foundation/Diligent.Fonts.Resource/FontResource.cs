using System.Collections.Generic;
using Diligent.Core.Serialization;

namespace Diligent.Fonts.Resource;

/// The cooked font record: a family, a pixel encoding, and one ENTRY per baked size.
///
/// The tables are FLATTENED into parallel lists of primitives rather than stored as lists of
/// structs, which is what the counted array path can describe. Each entry names how many glyph,
/// kerning and region rows are its own, and those rows sit in entry order, so entry `i` reads the
/// slice that follows the sum of the counts before it.
///
/// The atlas pixels are NOT here. They live concatenated in the resource's "data" stream and each
/// entry records its offset and length, so loading one size does not deserialize every other
/// size's texture.
///
/// 2: regions key by glyph index (RegionGlyph), the codepoint to glyph map coming from the glyph
/// rows, so a shaper's glyphs can draw. Re-cooked by the builder's bump.
[Serialized(2)]
public sealed partial class FontResource
{
    public string Family = string.Empty;

    /// A FontResourcePixels. Stored as its underlying type because that is what a cooked record
    /// should carry: a value it does not recognise must not become a valid enum.
    public uint Pixels;

    // ---- one row per entry, which is one baked pixel size ----

    public List<float> EntryPixelHeight = [];
    public List<float> EntryAscent = [];
    public List<float> EntryDescent = [];
    public List<float> EntryLineGap = [];
    public List<float> EntryScale = [];

    public List<uint> EntryAtlasWidth = [];
    public List<uint> EntryAtlasHeight = [];
    public List<float> EntryWhitePixelU = [];
    public List<float> EntryWhitePixelV = [];

    /// DistanceField only, and ignored for coverage.
    public List<float> EntryDistanceFieldRange = [];

    /// The oversampling the atlas was PACKED at. Region spans are raw atlas texels at this
    /// multiple of the logical glyph size, and the runtime atlas divides screen quads back down
    /// by it. A record that lost this draws every glyph oversized.
    public List<float> EntryOversampleX = [];
    public List<float> EntryOversampleY = [];

    /// Where this entry's atlas sits in the "data" stream.
    public List<ulong> EntryPixelOffset = [];
    public List<ulong> EntryPixelBytes = [];

    /// How many rows of each flattened table below belong to this entry.
    public List<uint> EntryGlyphCount = [];
    public List<uint> EntryKerningCount = [];
    public List<uint> EntryRegionCount = [];

    // ---- the flattened glyph table ----

    public List<int> GlyphCodepoint = [];
    public List<int> GlyphIndex = [];
    public List<float> GlyphAdvanceWidth = [];
    public List<float> GlyphLeftSideBearing = [];
    public List<float> GlyphBoundsX = [];
    public List<float> GlyphBoundsY = [];
    public List<float> GlyphBoundsWidth = [];
    public List<float> GlyphBoundsHeight = [];
    public List<bool> GlyphHasBitmap = [];

    // ---- the flattened kerning table ----

    public List<int> KerningFirst = [];
    public List<int> KerningSecond = [];
    public List<float> KerningAmount = [];

    // ---- the flattened region table, by glyph index ----

    public List<int> RegionGlyph = [];
    public List<ushort> RegionX = [];
    public List<ushort> RegionY = [];
    public List<ushort> RegionWidth = [];
    public List<ushort> RegionHeight = [];
    public List<float> RegionOffsetX = [];
    public List<float> RegionOffsetY = [];
    public List<float> RegionAdvanceX = [];

    public int EntryCount => EntryPixelHeight.Count;

    public FontResourcePixels PixelEncoding =>
        (Pixels == 1) ? FontResourcePixels.DistanceField : FontResourcePixels.Coverage;

    /// Where entry `index`'s slice of a flattened table starts, being the sum of every earlier
    /// entry's count.
    public static int SliceStart(List<uint> counts, int index)
    {
        int start = 0;
        for (int i = 0; i < index; i++)
        {
            if (i >= counts.Count)
            {
                break;
            }

            start += (int)counts[i];
        }

        return start;
    }

    /// Whether every table is long enough for the counts the entries claim.
    ///
    /// A cooked record is data from disk, so a truncated or hand edited one must be REFUSED
    /// rather than read past the end of a list.
    public bool IsWellFormed()
    {
        int count = EntryCount;
        if ((EntryAscent.Count != count) || (EntryDescent.Count != count)
            || (EntryLineGap.Count != count) || (EntryScale.Count != count)
            || (EntryAtlasWidth.Count != count) || (EntryAtlasHeight.Count != count)
            || (EntryWhitePixelU.Count != count) || (EntryWhitePixelV.Count != count)
            || (EntryDistanceFieldRange.Count != count)
            || (EntryOversampleX.Count != count) || (EntryOversampleY.Count != count)
            || (EntryPixelOffset.Count != count) || (EntryPixelBytes.Count != count)
            || (EntryGlyphCount.Count != count) || (EntryKerningCount.Count != count)
            || (EntryRegionCount.Count != count))
        {
            return false;
        }

        int glyphs = 0;
        int kerning = 0;
        int regions = 0;
        for (int i = 0; i < count; i++)
        {
            glyphs += (int)EntryGlyphCount[i];
            kerning += (int)EntryKerningCount[i];
            regions += (int)EntryRegionCount[i];
        }

        if ((GlyphCodepoint.Count != glyphs) || (GlyphIndex.Count != glyphs)
            || (GlyphAdvanceWidth.Count != glyphs) || (GlyphLeftSideBearing.Count != glyphs)
            || (GlyphBoundsX.Count != glyphs) || (GlyphBoundsY.Count != glyphs)
            || (GlyphBoundsWidth.Count != glyphs) || (GlyphBoundsHeight.Count != glyphs)
            || (GlyphHasBitmap.Count != glyphs))
        {
            return false;
        }

        if ((KerningFirst.Count != kerning) || (KerningSecond.Count != kerning)
            || (KerningAmount.Count != kerning))
        {
            return false;
        }

        if ((RegionGlyph.Count != regions) || (RegionX.Count != regions)
            || (RegionY.Count != regions) || (RegionWidth.Count != regions)
            || (RegionHeight.Count != regions) || (RegionOffsetX.Count != regions)
            || (RegionOffsetY.Count != regions) || (RegionAdvanceX.Count != regions))
        {
            return false;
        }

        return true;
    }
}
