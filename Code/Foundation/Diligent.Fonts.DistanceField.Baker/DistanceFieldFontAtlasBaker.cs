using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Fonts.TrueType;

using MsdfGen;
using StbTrueType;

using static MsdfGen.MsdfGenNative;
using static StbTrueType.StbTrueTypeNative;

namespace Diligent.Fonts.DistanceField.Baker;

/// Bakes a multi-channel distance field atlas from a TrueType font, through msdfgen.
///
/// This is the tooling half: it links msdfgen and stb_truetype, and what it produces is a
/// DistanceFieldFontAtlas that a packaged game loads without either. The result is resolution
/// independent, which is the whole reason to pay for it: one bake renders crisply at any size,
/// where a coverage atlas is sharp only near the size it was baked at.
public sealed unsafe class DistanceFieldFontAtlasBaker : IFontAtlasBaker
{
    /// The spread, in pixels of the baked cell. Four is msdfgen's usual working value: wide
    /// enough for the shader to antialias and to carry a small outline or glow, narrow enough
    /// that neighbouring strokes do not overwrite each other's field.
    private const double DefaultPixelRange = 4.0;

    /// The solid block for solid colour draws, packed as a cell like any glyph.
    private const uint WhiteBlockSize = 2;

    private static readonly string[] ExtensionList = [".ttf", ".otf", ".ttc"];

    public ReadOnlySpan<string> SupportedExtensions => ExtensionList;

    public bool SupportsExtension(ReadOnlySpan<char> fileExtension)
        => TrueTypeCommon.IsSupportedExtension(fileExtension);

    /// Always false in the one-argument form: without the options there is no atlas mode to
    /// check, and claiming a font here would take every coverage bake as well.
    public bool CanBake(IFont font) => false;

    public bool CanBake(IFont font, FontLoadOptions options)
        => (font is not null)
            && (font.BackendTypeId == TrueTypeCommon.BackendTypeId)
            && (options.AtlasMode == AtlasMode.DistanceField);

    public Result<IFontAtlas, FontLoadResult> Bake(IFont font, FontLoadOptions options)
    {
        if (!CanBake(font, options))
        {
            return Result<IFontAtlas, FontLoadResult>.Fail(FontLoadResult.UnsupportedFormat);
        }

        TrueTypeFont source = (TrueTypeFont)font;
        byte* rawData = source.RawData;
        if (rawData is null)
        {
            return Result<IFontAtlas, FontLoadResult>.Fail(FontLoadResult.InvalidFormat);
        }

        // Its OWN stbtt_fontinfo rather than the font's: this reads metrics at the bake's pixel
        // height, which need not be the height the font was parsed at.
        stbtt_fontinfo info = default;
        if (stbtt_InitFont(&info, rawData, stbtt_GetFontOffsetForIndex(rawData, 0)) == 0)
        {
            return Result<IFontAtlas, FontLoadResult>.Fail(FontLoadResult.InvalidFormat);
        }

        // The em scale, the same as the font's: the atlas's metrics are read back against it.
        float scale = stbtt_ScaleForMappingEmToPixels(&info, options.PixelHeight);
        double pixelRange = (options.DistanceFieldRange > 0.0f)
            ? options.DistanceFieldRange
            : DefaultPixelRange;

        DistanceFieldFontAtlas atlas = new DistanceFieldFontAtlas();
        atlas.SetPixelRange((float)pixelRange);

        // What the registered shaper's substitutions reach from the range, baked beside it.
        List<int> reachable = [];
        TextShaperFactory.ReachableGlyphs(font, options, reachable);
        List<GlyphWork> work = [];
        MeasureGlyphs(&info, scale, options, pixelRange, reachable, atlas, work);

        // Pack the glyph cells and, last, the white block, at the width that needs the least
        // atlas; the asset's atlas size is the most it may take. A glyph that cannot fit fails
        // the bake: dropping it would draw that character as nothing, with no word why.
        List<(uint Width, uint Height)> cells = [];
        foreach (GlyphWork item in work)
        {
            cells.Add(((uint)item.CellWidth, (uint)item.CellHeight));
        }

        cells.Add((WhiteBlockSize, WhiteBlockSize));

        ReadOnlySpan<(uint Width, uint Height)> cellSpan = CollectionsMarshal.AsSpan(cells);
        if (!AtlasSizing.ChooseWidth(cellSpan, options.AtlasWidth, options.AtlasHeight,
            out uint packWidth))
        {
            return Result<IFontAtlas, FontLoadResult>.Fail(FontLoadResult.AtlasPackingFailed);
        }

        List<(uint X, uint Y)> positions = [];
        _ = AtlasSizing.PackAll(cellSpan, packWidth, options.AtlasHeight, positions,
            out uint atlasWidth, out uint atlasHeight);

        Span<GlyphWork> placed = CollectionsMarshal.AsSpan(work);
        for (int i = 0; i < placed.Length; i++)
        {
            placed[i].PackX = positions[i].X;
            placed[i].PackY = positions[i].Y;
            placed[i].Region.X = (ushort)positions[i].X;
            placed[i].Region.Y = (ushort)positions[i].Y;
        }

        (uint X, uint Y) whiteAt = positions[^1];

        // Zeroed: fully outside every glyph.
        List<byte> pixels = [];
        CollectionsMarshal.SetCount(pixels, (int)atlasWidth * (int)atlasHeight * 4);
        CollectionsMarshal.AsSpan(pixels).Clear();

        GenerateFields(rawData, scale, pixelRange, atlasWidth, work, pixels);

        // Sequential again: only the cells that actually generated get a region, because a
        // region pointing at a cell whose field failed would draw blank texels rather than fall
        // back to nothing. No glyph in a well formed font reaches this, so it is defensive: the
        // tests cannot reach it either, and it is kept for malformed input.
        bool anyGlyphs = false;
        foreach (GlyphWork item in work)
        {
            if (!item.Generated)
            {
                continue;
            }

            atlas.SetRegion(item.Glyph, item.Region);
            anyGlyphs = true;
        }

        if (!anyGlyphs)
        {
            return Result<IFontAtlas, FontLoadResult>.Fail(FontLoadResult.NoGlyphsFound);
        }

        WriteWhiteBlock(whiteAt.X, whiteAt.Y, atlasWidth, atlasHeight, pixels, atlas);
        atlas.SetPixels(atlasWidth, atlasHeight, pixels);
        return Result<IFontAtlas, FontLoadResult>.Ok(atlas);
    }

    /// A glyph with no outline, a space above all, still carries an advance.
    ///
    /// Recording an advance-only region is what keeps the cursor-walking draw paths from
    /// rendering "hello world" as "helloworld". The coverage baker records the same for a blank
    /// glyph its packer gave only an advance; here a shape with no contours simply produces no
    /// cell.
    private static void AddAdvanceOnly(stbtt_fontinfo* info, float scale, int glyphIndex,
        DistanceFieldFontAtlas atlas)
    {
        int advanceWidth = 0;
        int leftSideBearing = 0;
        stbtt_GetGlyphHMetrics(info, glyphIndex, &advanceWidth, &leftSideBearing);
        atlas.SetRegion(glyphIndex, new AtlasRegion(0, 0, 0, 0, 0, 0, advanceWidth * scale));
    }

    /// Sequential: measures every glyph and the cell it needs. Where each cell goes is decided
    /// after, once every cell is known.
    private static void MeasureGlyphs(stbtt_fontinfo* info, float scale, FontLoadOptions options,
        double pixelRange, List<int> reachable, DistanceFieldFontAtlas atlas,
        List<GlyphWork> outWork)
    {
        // The cell holds the field's reach past the glyph's box (half the range), so an effect
        // drawn out to it is not cut at the cell's edge.
        int padding = System.Math.Max(options.Padding, (int)System.Math.Ceiling(pixelRange * 0.5));

        // The glyphs the range maps to, each once, keyed by glyph index; the range's codepoints
        // map to them for unshaped text.
        List<int> glyphs = [];
        for (int codepoint = options.FirstCodepoint; codepoint <= options.LastCodepoint;
            codepoint++)
        {
            int glyphIndex = stbtt_FindGlyphIndex(info, codepoint);
            if (glyphIndex <= 0)
            {
                continue;
            }

            atlas.SetGlyphFor(codepoint, glyphIndex);
            if (!glyphs.Contains(glyphIndex))
            {
                glyphs.Add(glyphIndex);
            }
        }

        foreach (int glyphIndex in reachable)
        {
            if ((glyphIndex > 0) && (glyphIndex < info->numGlyphs)
                && !glyphs.Contains(glyphIndex))
            {
                glyphs.Add(glyphIndex);
            }
        }

        foreach (int glyphIndex in glyphs)
        {
            int boxX0 = 0;
            int boxY0 = 0;
            int boxX1 = 0;
            int boxY1 = 0;
            if (stbtt_GetGlyphBox(info, glyphIndex, &boxX0, &boxY0, &boxX1, &boxY1) == 0)
            {
                AddAdvanceOnly(info, scale, glyphIndex, atlas);
                continue;
            }

            int pixelX0 = 0;
            int pixelY0 = 0;
            int pixelX1 = 0;
            int pixelY1 = 0;
            stbtt_GetGlyphBitmapBox(info, glyphIndex, scale, scale, &pixelX0, &pixelY0,
                &pixelX1, &pixelY1);

            int glyphWidth = pixelX1 - pixelX0;
            int glyphHeight = pixelY1 - pixelY0;
            if ((glyphWidth <= 0) || (glyphHeight <= 0))
            {
                AddAdvanceOnly(info, scale, glyphIndex, atlas);
                continue;
            }

            // The cell is the glyph plus the padding on each side, plus one texel of safety so
            // the field has somewhere to fall off before the cell edge.
            int cellWidth = glyphWidth + (padding * 2) + 2;
            int cellHeight = glyphHeight + (padding * 2) + 2;

            int advanceWidth = 0;
            int leftSideBearing = 0;
            stbtt_GetGlyphHMetrics(info, glyphIndex, &advanceWidth, &leftSideBearing);

            double scaleAsDouble = scale;

            GlyphWork item = default;
            item.Glyph = glyphIndex;
            item.CellWidth = cellWidth;
            item.CellHeight = cellHeight;

            // Map the glyph's bounding box corner onto the cell's inner corner. msdfgen projects
            // as scale * (coord + translate), so the translate is in font units and is applied
            // BEFORE the scale, hence the division.
            item.TranslateX = ((padding + 1) / scaleAsDouble) - boxX0;
            item.TranslateY = ((padding + 1) / scaleAsDouble) - boxY0;

            // The offsets are the cell's top left relative to the cursor on the baseline, in the
            // Y-down space the draw path works in. Placed (X, Y) once every cell is measured.
            item.Region = new AtlasRegion(0, 0, (ushort)cellWidth, (ushort)cellHeight,
                pixelX0 - padding - 1, pixelY0 - padding - 1, advanceWidth * scale);
            outWork.Add(item);
        }
    }

    /// Parallel: every glyph's field, blitted into its own cell.
    ///
    /// Safe to fan out because the packing already happened: the cells were placed with a gutter
    /// between them, so no two workers write the same byte, and each worker parses the font
    /// itself rather than sharing one stbtt_fontinfo.
    private static void GenerateFields(byte* rawData, float scale, double pixelRange,
        uint atlasWidth, List<GlyphWork> work, List<byte> pixels)
    {
        if (work.Count == 0)
        {
            return;
        }

        using JobSystem jobs = new JobSystem();
        jobs.ParallelFor(work.Count, index =>
        {
            // The spans are taken inside the body because a Span is a ref struct and cannot be
            // captured by a lambda. Neither list is resized while this runs, so each worker's
            // view is valid, and each writes only its own element and its own cell: that is
            // what the packing having already happened buys.
            //
            // Through a span rather than the list indexer, because `work[index].Generated = true`
            // would set the field on a COPY of the struct and lose it.
            Span<GlyphWork> inner = CollectionsMarshal.AsSpan(work);
            Span<byte> target = CollectionsMarshal.AsSpan(pixels);
            ref GlyphWork item = ref inner[index];

            byte[] cellPixels = new byte[item.CellWidth * item.CellHeight * 4];
            if (!GenerateGlyph(rawData, item.Glyph, item.CellWidth, item.CellHeight, scale,
                pixelRange, item.TranslateX, item.TranslateY, cellPixels))
            {
                return;
            }

            for (int row = 0; row < item.CellHeight; row++)
            {
                int sourceOffset = row * item.CellWidth * 4;
                int targetOffset = (((int)(item.PackY + (uint)row) * (int)atlasWidth)
                    + (int)item.PackX) * 4;
                cellPixels.AsSpan(sourceOffset, item.CellWidth * 4)
                    .CopyTo(target.Slice(targetOffset, item.CellWidth * 4));
            }

            item.Generated = true;
        }, 1);
    }

    /// One glyph's field, written as RGBA8 into `outPixels`. `glyphIndex` is the font's glyph
    /// index, what atlases key by.
    private static bool GenerateGlyph(byte* rawData, int glyphIndex, int width, int height,
        double scale, double pixelRange, double translateX, double translateY,
        Span<byte> outPixels)
    {
        // Its own parse per call, so this is stateless and safe to run on any worker.
        stbtt_fontinfo info = default;
        if (stbtt_InitFont(&info, rawData, stbtt_GetFontOffsetForIndex(rawData, 0)) == 0)
        {
            return false;
        }

        if ((glyphIndex <= 0) || (glyphIndex >= info.numGlyphs))
        {
            return false;
        }

        msdf_Shape shape = msdf_shape_create();
        try
        {
            return GlyphShape.Build(&info, glyphIndex, shape)
                && GenerateShape(shape, width, height, scale, pixelRange, translateX, translateY,
                    outPixels);
        }
        finally
        {
            msdf_shape_destroy(shape);
        }
    }

    /// The field of `shape`, an outline in font units, Y up, written as RGBA8 into `outPixels`:
    /// GenerateGlyph's work once it has the glyph's outline. The shape is normalized and coloured
    /// here; the caller still owns it.
    internal static bool GenerateShape(msdf_Shape shape, int width, int height, double scale,
        double pixelRange, double translateX, double translateY, Span<byte> outPixels)
    {
        // The outline is Y-up in its native winding, which is what msdfgen expects: setting
        // the inverse flag here would swap inside for outside and fill the whole cell.
        msdf_shape_set_inverse_y_axis(shape, 0);
        msdf_shape_normalize(shape);
        msdf_edge_coloring_by_distance(shape, 3.0, 0);

        // MTSDF: the multi-channel field in RGB, sharp corners for the glyph itself, and the
        // true signed distance in alpha, round off the edge: what outlines, glows and soft
        // shadows read, where the median of three channels would keep corners square.
        msdf_Bitmap bitmap = msdf_bitmap_create(width, height, 4);
        try
        {
            // The range is in SHAPE units, not pixels, so the pixel spread is divided by the
            // scale that takes shape units to pixels.
            double shapeRange = pixelRange / scale;
            msdf_Transform transform = new msdf_Transform(scale, scale, translateX,
                translateY, shapeRange);
            // msdfgen's own order for a shape it has not resolved: its overlap support
            // covers separate contours only, so a contour that crosses itself (a font's r or
            // n can) leaves specks of the wrong sign. The field is generated with no error
            // correction, a scanline pass then sets each pixel's sign from the outline's
            // nonzero fill, as the coverage bake fills it, and error correction runs last,
            // over the corrected field.
            msdf_Config generate = msdf_Config.Default;
            generate.ErrorCorrectionMode = msdf_ErrorCorrectionMode.Disabled;
            msdf_Config correct = msdf_Config.Default;
            correct.DistanceCheckMode = msdf_DistanceCheckMode.Never;
            if ((msdf_generate_mtsdf(bitmap, shape, &transform, &generate) == 0)
                || (msdf_distance_sign_correction(bitmap, shape, &transform,
                    msdf_FillRule.Nonzero) == 0)
                || (msdf_error_correction(bitmap, shape, &transform, &correct) == 0))
            {
                return false;
            }

            float* data = msdf_bitmap_data(bitmap);
            if (data is null)
            {
                return false;
            }

            // msdfgen's bitmap is Y-up, with row zero at the BOTTOM. The atlas and the draw
            // path are top-down, so the rows are flipped on the way out. This is also what
            // lands a descender near the bottom of its cell instead of clipping it off the
            // top.
            for (int y = 0; y < height; y++)
            {
                int sourceRow = height - 1 - y;
                for (int x = 0; x < width; x++)
                {
                    int source = ((sourceRow * width) + x) * 4;
                    int target = ((y * width) + x) * 4;
                    outPixels[target + 0] = ToByte(data[source + 0]);
                    outPixels[target + 1] = ToByte(data[source + 1]);
                    outPixels[target + 2] = ToByte(data[source + 2]);
                    outPixels[target + 3] = ToByte(data[source + 3]); // the true distance
                }
            }

            return true;
        }
        finally
        {
            msdf_bitmap_destroy(bitmap);
        }
    }

    /// msdfgen works in floats around 0.5 for the edge, and can run outside zero to one.
    private static byte ToByte(float value)
    {
        float scaled = (value * 255.0f) + 0.5f;
        if (scaled <= 0)
        {
            return 0;
        }

        return scaled >= 255.0f ? (byte)255 : (byte)scaled;
    }

    /// A two by two solid block in the cell packed for it, for solid fills.
    ///
    /// The vector renderer draws untextured geometry by sampling this rather than binding a
    /// second texture, so it has to survive into every atlas. Two by two, sampled at the centre,
    /// so bilinear filtering cannot pull in a neighbouring texel.
    private static void WriteWhiteBlock(uint blockX, uint blockY, uint atlasWidth,
        uint atlasHeight, List<byte> pixels, DistanceFieldFontAtlas atlas)
    {
        for (uint dy = 0; dy < WhiteBlockSize; dy++)
        {
            for (uint dx = 0; dx < WhiteBlockSize; dx++)
            {
                int index = (((int)(blockY + dy) * (int)atlasWidth) + (int)(blockX + dx)) * 4;
                pixels[index + 0] = 255;
                pixels[index + 1] = 255;
                pixels[index + 2] = 255;
                pixels[index + 3] = 255;
            }
        }

        atlas.SetWhitePixelUV((blockX + 0.5f) / atlasWidth,
            (blockY + 0.5f) / atlasHeight);
    }
}
