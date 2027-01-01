using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Fonts.Coverage;
using Diligent.Fonts.Coverage.Baker;
using Diligent.Fonts.DistanceField;
using Diligent.Fonts.DistanceField.Baker;
using Diligent.Fonts.HarfBuzz;
using Diligent.Fonts.Resource;
using Diligent.Fonts.TrueType;
using Diligent.Pipeline.Core;

namespace Diligent.Fonts.Pipeline;

/// Bakes a font file into the cooked record and its concatenated atlas pixels.
///
/// The cooked record is FLAT PARALLEL ARRAYS, one run per entry, so the builder appends to each
/// table in step rather than pushing entry objects. The counts per entry are what let a reader walk
/// the runs back apart.
public sealed class FontAssetBuilder : IAssetBuilder
{
    /// The stream the concatenated atlas pixels travel in.
    public const string PixelStreamName = "data";

    /// The stream the font file travels in, for a shaper that reads its tables in a shipped game.
    public const string FontStreamName = "font";

    /// The bakers bake what HarfBuzz's substitutions reach. Installed here, on the thread that
    /// registers builders, not in Build: the cook builds items in parallel on job workers, and
    /// installing from each raced another worker's shaper lookup.
    public FontAssetBuilder()
    {
        HarfBuzzShaping.Install();
    }

    public Type AssetType => typeof(FontAsset);

    public Type ProductType => typeof(FontResource);

    /// Its scan reads only the asset, so the cook keeps it while the asset is unchanged.
    public bool ScanReadsOnlyTheAsset => true;

    /// Four, after a run of record changes: the oversample fields, which a baked screen quad has to
    /// divide back out; the distance field range's key; and full names for the glyph bounds. Five: a
    /// distance field atlas is sized to its glyphs, so every cooked font re-bakes at its new size.
    /// Six: FontResource 2, whose atlases key by glyph index so a shaper's glyphs can draw, every
    /// codepoint the range maps to keeping its glyph row (a space's too). Seven: the font file is
    /// kept as the product's "font" stream. Eight: the atlas also holds the glyphs HarfBuzz's
    /// substitutions reach from the range (ligatures, joined forms); the cook installs HarfBuzz
    /// itself, so every cook bakes the same glyphs whichever host runs it. Nine: a distance field
    /// cook writes the region of every glyph the atlas holds, not only those the range's codepoints
    /// map to (eight baked the ligatures and dropped them). Ten: a distance field atlas carries the
    /// true signed distance in alpha (MTSDF), what outlines, glows and soft shadows read. Eleven: a
    /// distance field bake takes the outline's nonzero fill for its signs, so a glyph whose contour
    /// crosses itself has no specks. Twelve: a font's size is its em square, as CSS's font-size is,
    /// not its ascent to descent, so every glyph bakes smaller. A product schema change bumps this in the SAME commit, because the bump IS the migration: it forces
    /// every stale cooked font to re-cook.
    public int Version => 12;

    public Result Build(Asset asset, AssetBuildContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        FontAsset authored = (FontAsset)asset;
        if ((context.Output == null) || (authored.FileName.Value.Length == 0))
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        List<byte> fontBytes = [];
        Result read = AssetSource.ReadBytes(context, authored.FileName.Value, fontBytes);
        if (!read.IsOk)
        {
            return read;
        }

        FontResource record = new FontResource
        {
            // An explicit family wins; a bake fills an empty one.
            Family = authored.Family,
            Pixels = (uint)((authored.Mode == FontBakeMode.DistanceField)
                ? FontResourcePixels.DistanceField
                : FontResourcePixels.Coverage),
        };

        List<byte> pixels = [];

        if (authored.Mode == FontBakeMode.DistanceField)
        {
            Result baked = BakeDistanceField(authored, fontBytes, record, pixels);
            if (!baked.IsOk)
            {
                return baked;
            }
        }
        else
        {
            foreach (float size in authored.Sizes)
            {
                Result baked = BakeCoverage(authored, fontBytes, size, record, pixels);
                if (!baked.IsOk)
                {
                    return baked;
                }
            }
        }

        if (record.EntryPixelHeight.Count == 0)
        {
            // No size produced an atlas.
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        Result written = context.Output.WriteObject(record);
        if (!written.IsOk)
        {
            return written;
        }

        Result pixelsWritten = context.Output.WriteData(PixelStreamName,
            CollectionsMarshal.AsSpan(pixels));
        if (!pixelsWritten.IsOk)
        {
            return pixelsWritten;
        }

        return context.Output.WriteData(FontStreamName, CollectionsMarshal.AsSpan(fontBytes));
    }

    private static FontLoadOptions OptionsFor(FontAsset asset, float pixelHeight,
        bool distanceField)
    {
        FontLoadOptions options = distanceField
            ? FontLoadOptions.DistanceField()
            : FontLoadOptions.Default();
        options.PixelHeight = pixelHeight;
        options.FirstCodepoint = asset.FirstCodepoint;
        options.LastCodepoint = asset.LastCodepoint;
        options.AtlasWidth = asset.AtlasWidth;
        options.AtlasHeight = asset.AtlasHeight;
        if (distanceField)
        {
            options.DistanceFieldRange = asset.DistanceFieldRange;
        }

        return options;
    }

    /// The per entry header, whose metrics come from the parsed font.
    private static void AppendEntryHeader(IFont font, float pixelHeight, FontResource record)
    {
        FontMetrics metrics = font.Metrics;
        record.EntryPixelHeight.Add(pixelHeight);
        record.EntryAscent.Add(metrics.Ascent);
        record.EntryDescent.Add(metrics.Descent);
        record.EntryLineGap.Add(metrics.LineGap);
        record.EntryScale.Add(metrics.Scale);
    }

    private static void AppendGlyph(FontResource record, int codepoint, GlyphInfo info)
    {
        record.GlyphCodepoint.Add(codepoint);
        record.GlyphIndex.Add(info.GlyphIndex);
        record.GlyphAdvanceWidth.Add(info.AdvanceWidth);
        record.GlyphLeftSideBearing.Add(info.LeftSideBearing);
        record.GlyphBoundsX.Add(info.BoundingBox.X);
        record.GlyphBoundsY.Add(info.BoundingBox.Y);
        record.GlyphBoundsWidth.Add(info.BoundingBox.Width);
        record.GlyphBoundsHeight.Add(info.BoundingBox.Height);
        record.GlyphHasBitmap.Add(info.HasBitmap);
    }

    private static void AppendRegion(FontResource record, int glyphId, AtlasRegion region)
    {
        record.RegionGlyph.Add(glyphId);
        record.RegionX.Add(region.X);
        record.RegionY.Add(region.Y);
        record.RegionWidth.Add(region.Width);
        record.RegionHeight.Add(region.Height);
        record.RegionOffsetX.Add(region.OffsetX);
        record.RegionOffsetY.Add(region.OffsetY);
        record.RegionAdvanceX.Add(region.AdvanceX);
    }

    private static void AppendPixels(ReadOnlySpan<byte> source, FontResource record,
        List<byte> pixels)
    {
        record.EntryPixelOffset.Add((ulong)pixels.Count);
        record.EntryPixelBytes.Add((ulong)source.Length);
        if (!source.IsEmpty)
        {
            foreach (byte b in source)
            {
                pixels.Add(b);
            }
        }
    }

    /// One coverage size, through the baker the runtime importer already uses.
    private static Result BakeCoverage(FontAsset asset, List<byte> fontBytes, float size,
        FontResource record, List<byte> pixels)
    {
        Result<BakedFontData, FontLoadResult> baked =
            FontBaker.Bake(CollectionsMarshal.AsSpan(fontBytes),
                OptionsFor(asset, size, false));
        if (!baked.IsOk)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        BakedFontData data = baked.Value;
        BakedFont font = data.Font!;
        BakedFontAtlas atlas = data.Atlas!;

        AppendEntryHeader(font, size, record);
        if (record.Family.Length == 0)
        {
            record.Family = font.FamilyName;
        }

        foreach (KeyValuePair<int, GlyphInfo> pair in font.Glyphs)
        {
            AppendGlyph(record, pair.Key, pair.Value);
        }

        record.EntryGlyphCount.Add((uint)font.Glyphs.Count);

        foreach (KeyValuePair<long, float> pair in font.Kerning)
        {
            record.KerningFirst.Add((int)(pair.Key >> 32));
            record.KerningSecond.Add((int)(uint)pair.Key);
            record.KerningAmount.Add(pair.Value);
        }

        record.EntryKerningCount.Add((uint)font.Kerning.Count);

        foreach (KeyValuePair<int, AtlasRegion> pair in atlas.Regions)
        {
            AppendRegion(record, pair.Key, pair.Value);
        }

        record.EntryRegionCount.Add((uint)atlas.Regions.Count);

        record.EntryAtlasWidth.Add(atlas.Width);
        record.EntryAtlasHeight.Add(atlas.Height);
        Float2 white = atlas.WhitePixelUV;
        record.EntryWhitePixelU.Add(white.X);
        record.EntryWhitePixelV.Add(white.Y);
        record.EntryOversampleX.Add(atlas.OversampleX);
        record.EntryOversampleY.Add(atlas.OversampleY);
        record.EntryDistanceFieldRange.Add(0.0f);

        AppendPixels(atlas.PixelData, record, pixels);
        return Result.Ok;
    }

    /// The single distance field bake.
    private static Result BakeDistanceField(FontAsset asset, List<byte> fontBytes,
        FontResource record, List<byte> pixels)
    {
        // Idempotent baker registration.
        DistanceFieldFonts.Initialize();

        FontLoadOptions options = OptionsFor(asset, asset.DistanceFieldSize, true);
        using TrueTypeFont font = new TrueTypeFont();
        if (font.Initialize(CollectionsMarshal.AsSpan(fontBytes),
                options.PixelHeight) != FontLoadResult.Success)
        {
            return Result.Fail(ErrorCode.InvalidArgument);
        }

        Result<IFontAtlas, FontLoadResult> baked = FontAtlasBakerFactory.Bake(font, options);
        if (!baked.IsOk)
        {
            // No distance field baker registered.
            return Result.Fail(ErrorCode.NotSupported);
        }

        IFontAtlas atlas = baked.Value;

        AppendEntryHeader(font, asset.DistanceFieldSize, record);
        if (record.Family.Length == 0)
        {
            record.Family = font.FamilyName;
        }

        // Every codepoint the atlas maps keeps its glyph row, and every glyph the atlas holds its
        // region: those the codepoints map to and those a shaper's substitutions reach (a ligature,
        // which no codepoint maps to, is drawn from its region alone).
        uint glyphCount = 0;
        for (int codepoint = asset.FirstCodepoint; codepoint <= asset.LastCodepoint; codepoint++)
        {
            if (atlas.GlyphFor(codepoint) < 0)
            {
                continue;
            }

            AppendGlyph(record, codepoint, font.GetGlyphInfo(codepoint));
            glyphCount++;
        }

        // In glyph order, so a cook is byte-stable.
        DistanceFieldFontAtlas field = (DistanceFieldFontAtlas)atlas;
        List<int> glyphs = [.. field.Regions.Keys];
        glyphs.Sort();
        foreach (int glyph in glyphs)
        {
            AppendRegion(record, glyph, field.Regions[glyph]);
        }

        uint regionCount = (uint)glyphs.Count;
        record.EntryGlyphCount.Add(glyphCount);
        record.EntryRegionCount.Add(regionCount);

        uint kerningCount = 0;
        for (int first = asset.FirstCodepoint; first <= asset.LastCodepoint; first++)
        {
            if (!atlas.Contains(atlas.GlyphFor(first)))
            {
                continue;
            }

            for (int second = asset.FirstCodepoint; second <= asset.LastCodepoint; second++)
            {
                if (!atlas.Contains(atlas.GlyphFor(second)))
                {
                    continue;
                }

                float adjustment = font.GetKerning(first, second);
                if (adjustment == 0.0f)
                {
                    continue;
                }

                record.KerningFirst.Add(first);
                record.KerningSecond.Add(second);
                record.KerningAmount.Add(adjustment);
                kerningCount++;
            }
        }

        record.EntryKerningCount.Add(kerningCount);

        record.EntryAtlasWidth.Add(atlas.Width);
        record.EntryAtlasHeight.Add(atlas.Height);
        Float2 white = atlas.WhitePixelUV;
        record.EntryWhitePixelU.Add(white.X);
        record.EntryWhitePixelV.Add(white.Y);
        record.EntryOversampleX.Add(1.0f);
        record.EntryOversampleY.Add(1.0f);
        record.EntryDistanceFieldRange.Add(atlas.DistanceFieldRange);

        AppendPixels(atlas.PixelData, record, pixels);
        return Result.Ok;
    }
}
