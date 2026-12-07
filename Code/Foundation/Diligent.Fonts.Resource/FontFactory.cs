using System;
using System.Collections.Generic;
using Diligent.Content;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Diligent.Fonts.Coverage;
using Diligent.Fonts.DistanceField;
using Diligent.Imaging;
using Diligent.Resource;

namespace Diligent.Fonts.Resource;

/// Builds a cooked FontResource into a runtime Font.
///
/// DEVICE FREE on purpose: the atlases stay CPU side as images, and whichever layer draws text
/// uploads them itself. That is what lets a font bind with no graphics device at all, which the
/// headless tests and the cooking tools both depend on.
public sealed class FontFactory : IResourceFactory
{
    public ulong ProductTypeId => ResourceManager.ProductTypeIdOf<Font>();

    public Type CookedType => typeof(FontResource);

    /// The whole build is a pure function of the stored bytes: glyph tables and CPU atlas images,
    /// with no upload and nothing global touched. So it runs entirely on a worker and finalize
    /// has nothing left to do.
    public bool SupportsAsync => true;

    public object? Create(ResourceManager manager, Instance instance) => BuildFont(instance);

    public object? DecodeStage(Instance instance) => BuildFont(instance);

    public object? FinalizeStage(ResourceManager manager, object decoded) => decoded;

    /// A data stream whole: "data", the concatenated atlas payloads, or "font", the font file.
    ///
    /// An absent stream is not fatal here: the entry builder rejects an atlas slice it cannot
    /// satisfy, so a record with no pixels simply produces no entries, and a font without its
    /// file draws unshaped.
    private static byte[] ReadStream(Instance instance, string name)
    {
        IStream? stream = instance.ReadData(name);
        if (stream is null)
        {
            return [];
        }

        try
        {
            long size = stream.Size();
            if (size <= 0)
            {
                return [];
            }

            byte[] bytes = new byte[(int)size];
            return stream.Read(bytes) != bytes.Length ? [] : bytes;
        }
        finally
        {
            (stream as IDisposable)?.Dispose();
        }
    }

    /// The glyph rows map codepoints to the glyphs the regions key by; a codepoint with no glyph
    /// in the font maps to none.
    private static void MapCodepoints(FontResource record, int glyphStart, int index,
        Action<int, int> setGlyphFor)
    {
        for (int i = glyphStart; i < glyphStart + (int)record.EntryGlyphCount[index]; i++)
        {
            if (record.GlyphIndex[i] > 0)
            {
                setGlyphFor(record.GlyphCodepoint[i], record.GlyphIndex[i]);
            }
        }
    }

    private static AtlasRegion ReadRegion(FontResource record, int i)
        => new AtlasRegion(record.RegionX[i], record.RegionY[i], record.RegionWidth[i],
            record.RegionHeight[i], record.RegionOffsetX[i], record.RegionOffsetY[i],
            record.RegionAdvanceX[i]);

    private static Font? BuildFont(Instance instance)
    {
        ISerializable? stored = instance.ReadObject();
        if (stored is not FontResource record)
        {
            return null;
        }

        // A record from disk is not trusted: a truncated one would otherwise be read past the end
        // of its own tables.
        if (!record.IsWellFormed())
        {
            return null;
        }

        byte[] pixels = ReadStream(instance, "data");

        Font product = new Font();
        product.SetFamily(record.Family);

        // The font file, for a shaper; absent in a font cooked before it was kept.
        product.SetSourceData(ReadStream(instance, "font"));

        bool distanceField = record.PixelEncoding == FontResourcePixels.DistanceField;

        for (int index = 0; index < record.EntryCount; index++)
        {
            FontEntry? entry = BuildEntry(record, index, pixels, product.SourceData,
                distanceField);

            // A corrupt entry is DROPPED rather than added half built: a font size that exists
            // but has no atlas would draw nothing and look like a missing glyph.
            if (entry is not null)
            {
                product.AddEntry(entry);
            }
        }

        if (product.EntryCount == 0)
        {
            return null;
        }

        return product;
    }

    private static FontEntry? BuildEntry(FontResource record, int index, byte[] pixels,
        byte[] sourceData, bool distanceField)
    {
        float pixelHeight = record.EntryPixelHeight[index];

        BakedFont font = new BakedFont();
        font.SetFamilyName(record.Family);
        font.SetSourceData(sourceData);
        font.SetPixelHeight(pixelHeight);
        font.SetMetrics(new FontMetrics(record.EntryAscent[index], record.EntryDescent[index],
            record.EntryLineGap[index], pixelHeight, record.EntryScale[index]));

        int glyphStart = FontResource.SliceStart(record.EntryGlyphCount, index);
        for (int i = glyphStart; i < glyphStart + (int)record.EntryGlyphCount[index]; i++)
        {
            GlyphInfo info = default;
            info.Codepoint = record.GlyphCodepoint[i];
            info.GlyphIndex = record.GlyphIndex[i];
            info.AdvanceWidth = record.GlyphAdvanceWidth[i];
            info.LeftSideBearing = record.GlyphLeftSideBearing[i];
            info.BoundingBox = new FontRect(record.GlyphBoundsX[i], record.GlyphBoundsY[i],
                record.GlyphBoundsWidth[i], record.GlyphBoundsHeight[i]);
            info.HasBitmap = record.GlyphHasBitmap[i];
            font.SetGlyph(info.Codepoint, info);
        }

        int kerningStart = FontResource.SliceStart(record.EntryKerningCount, index);
        for (int i = kerningStart; i < kerningStart + (int)record.EntryKerningCount[index]; i++)
        {
            font.SetKerning(record.KerningFirst[i], record.KerningSecond[i],
                record.KerningAmount[i]);
        }

        // This entry's slice of the shared pixel stream.
        ulong offset = record.EntryPixelOffset[index];
        ulong bytes = record.EntryPixelBytes[index];
        List<byte> slice = [];
        if ((bytes > 0) && ((offset + bytes) <= (ulong)pixels.Length))
        {
            slice.AddRange(pixels.AsSpan((int)offset, (int)bytes));
        }

        FontEntry result = new FontEntry
        {
            PixelHeight = pixelHeight,
            Font = font,
        };

        uint width = record.EntryAtlasWidth[index];
        uint height = record.EntryAtlasHeight[index];
        int regionStart = FontResource.SliceStart(record.EntryRegionCount, index);
        int regionEnd = regionStart + (int)record.EntryRegionCount[index];

        if (distanceField)
        {
            DistanceFieldFontAtlas atlas = new DistanceFieldFontAtlas();
            atlas.SetPixelRange(record.EntryDistanceFieldRange[index]);
            atlas.SetWhitePixelUV(record.EntryWhitePixelU[index],
                record.EntryWhitePixelV[index]);
            for (int i = regionStart; i < regionEnd; i++)
            {
                atlas.SetRegion(record.RegionGlyph[i], ReadRegion(record, i));
            }

            MapCodepoints(record, glyphStart, index, atlas.SetGlyphFor);

            // Already RGBA8, and LINEAR: these are distances, and gamma decoding them would bend
            // the field.
            result.AtlasImage = new OwnedImageData(width, height, PixelFormat.RGBA8,
                slice.ToArray(), ImageColorSpace.Linear);
            atlas.SetPixels(width, height, slice);
            result.Atlas = atlas;
        }
        else
        {
            BakedFontAtlas atlas = new BakedFontAtlas();
            atlas.SetWhitePixelUV(record.EntryWhitePixelU[index],
                record.EntryWhitePixelV[index]);
            atlas.SetOversample(record.EntryOversampleX[index], record.EntryOversampleY[index]);
            for (int i = regionStart; i < regionEnd; i++)
            {
                atlas.SetRegion(record.RegionGlyph[i], ReadRegion(record, i));
            }

            MapCodepoints(record, glyphStart, index, atlas.SetGlyphFor);
            atlas.SetPixels(width, height, slice);
            result.Atlas = atlas;

            // One byte of coverage per texel expands to RGBA8, the same expansion the TrueType
            // service performs, so a renderer sees one format either way.
            result.AtlasImage = FontAtlasTexture.ExpandR8ToRGBA8(atlas);
        }

        if (result.AtlasImage is null)
        {
            return null;
        }

        return result;
    }
}
