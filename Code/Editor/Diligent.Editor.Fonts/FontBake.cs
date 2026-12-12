using System;
using System.Collections.Generic;
using Diligent.Core.IO;
using Diligent.Fonts;
using Diligent.Fonts.Coverage.Baker;
using Diligent.Fonts.TrueType;
using Diligent.Imaging;

namespace Diligent.Editor.Fonts;

/// The preview bake itself, off any thread: reads the source and bakes a coverage atlas (expanded
/// to RGBA8) or a distance field one (its median decoded to alpha so it reads as glyphs rather than
/// a field).
public static class FontBake
{
    public static void Run(FontBakeRequest request, FontBakeOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(outcome);

        outcome.Generation = request.Generation;
        outcome.Size = request.Size;
        if (!request.Valid)
        {
            return;
        }

        List<byte> bytes = [];
        if (FileSystem.ReadFile(request.Path, bytes).IsError)
        {
            return;
        }

        FontLoadOptions options = request.DistanceField
            ? FontLoadOptions.DistanceField()
            : FontLoadOptions.Default();
        options.PixelHeight = request.Size;
        options.FirstCodepoint = request.FirstCodepoint;
        options.LastCodepoint = request.LastCodepoint;
        options.AtlasWidth = request.AtlasWidth;
        options.AtlasHeight = request.AtlasHeight;
        if (request.DistanceField)
        {
            options.DistanceFieldRange = request.DistanceFieldRange;
            BakeDistanceField([.. bytes], options, outcome);
        }
        else
        {
            BakeCoverage([.. bytes], options, outcome);
        }
    }

    private static void BakeCoverage(byte[] bytes, FontLoadOptions options,
        FontBakeOutcome outcome)
    {
        if (!FontBaker.Bake(bytes, options).TryGetValue(out BakedFontData? data))
        {
            return;
        }

        outcome.Glyphs = CountGlyphs(data!.Atlas!, options);
        outcome.Image = FontAtlasTexture.ExpandR8ToRGBA8(data.Atlas);
    }

    private static void BakeDistanceField(byte[] bytes, FontLoadOptions options,
        FontBakeOutcome outcome)
    {
        TrueTypeFont font = new TrueTypeFont();
        if (font.Initialize(bytes, options.PixelHeight) != FontLoadResult.Success)
        {
            return;
        }

        if (!FontAtlasBakerFactory.Bake(font, options).TryGetValue(out IFontAtlas? atlas))
        {
            return;
        }

        outcome.Glyphs = CountGlyphs(atlas!, options);

        Span<byte> field = atlas!.PixelData;
        byte[] decoded = new byte[field.Length];
        for (int px = 0; (px + 3) < field.Length; px += 4)
        {
            byte r = field[px];
            byte g = field[px + 1];
            byte b = field[px + 2];
            byte med = System.Math.Max(System.Math.Min(r, g),
                System.Math.Min(System.Math.Max(r, g), b));
            int alpha = System.Math.Clamp((med - 112) * 8, 0, 255);
            decoded[px] = 255;
            decoded[px + 1] = 255;
            decoded[px + 2] = 255;
            decoded[px + 3] = (byte)alpha;
        }

        outcome.Image = new OwnedImageData(atlas.Width, atlas.Height, PixelFormat.RGBA8, decoded,
            ImageColorSpace.Linear);
    }

    private static int CountGlyphs(IFontAtlas atlas, FontLoadOptions options)
    {
        int glyphs = 0;
        for (int cp = options.FirstCodepoint; cp <= options.LastCodepoint; cp++)
        {
            if (atlas.Contains(atlas.GlyphFor(cp)))
            {
                glyphs++;
            }
        }

        return glyphs;
    }
}
