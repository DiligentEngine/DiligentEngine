using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Diligent.Fonts.TrueType;

namespace Diligent.Fonts.Coverage.Baker;

/// Turns TrueType bytes into a pre-rasterized coverage atlas, at tooling time.
///
/// This is the tooling half of Fonts.Coverage: the rasterizer runs HERE, and the packaged game
/// loads what came out and never links stb_truetype. It lives in Foundation rather than Pipeline
/// because callers with no cook context bake with it, the editor's live font preview among them,
/// so it takes bytes and options and nothing else.
public static class FontBaker
{
    /// Bakes from raw TTF, OTF or TTC bytes.
    ///
    /// The bytes are copied by the font, which points into its own buffer for life, so the
    /// caller's span is not held past this call.
    public static Result<BakedFontData, FontLoadResult> Bake(ReadOnlySpan<byte> data,
        FontLoadOptions options)
    {
        using TrueTypeFont source = new TrueTypeFont();
        FontLoadResult initResult = source.Initialize(data, options.PixelHeight);
        if (initResult != FontLoadResult.Success)
        {
            return Result<BakedFontData, FontLoadResult>.Fail(initResult);
        }

        // The range's glyphs, and what the registered shaper's substitutions reach from them.
        List<int> reachable = [];
        TextShaperFactory.ReachableGlyphs(source, options, reachable);

        using TrueTypeFontAtlas rasterized = new TrueTypeFontAtlas();
        FontLoadResult atlasResult = rasterized.Create(source, options,
            CollectionsMarshal.AsSpan(reachable));
        if (atlasResult != FontLoadResult.Success)
        {
            return Result<BakedFontData, FontLoadResult>.Fail(atlasResult);
        }

        BakedFont baked = new BakedFont();
        baked.SetFamilyName(source.FamilyName);
        baked.SetPixelHeight(source.PixelHeight);
        baked.SetMetrics(source.Metrics);

        BakedFontAtlas bakedAtlas = new BakedFontAtlas();
        CopyPixels(rasterized, bakedAtlas);

        Float2 white = rasterized.WhitePixelUV;
        bakedAtlas.SetWhitePixelUV(white.X, white.Y);

        // The oversampling travels with the atlas: the quad arithmetic divides the span by it,
        // and a baked atlas has no packer left to ask.
        bakedAtlas.SetOversample(options.OversampleX, options.OversampleY);

        CopyGlyphs(source, rasterized, baked, bakedAtlas);
        CopyKerning(source, rasterized, baked, options);

        return Result<BakedFontData, FontLoadResult>.Ok(new BakedFontData(baked, bakedAtlas));
    }

    private static void CopyPixels(TrueTypeFontAtlas source, BakedFontAtlas target)
    {
        uint width = source.Width;
        uint height = source.Height;
        Span<byte> sourcePixels = source.PixelData;

        List<byte> copy = [];
        CollectionsMarshal.SetCount(copy, (int)width * (int)height);
        Span<byte> into = CollectionsMarshal.AsSpan(copy);
        into.Clear();
        if (!sourcePixels.IsEmpty && !into.IsEmpty)
        {
            sourcePixels[..System.Math.Min(sourcePixels.Length, into.Length)].CopyTo(into);
        }

        target.SetPixels(width, height, copy);
    }

    /// Every codepoint the range maps to keeps its glyph info and its glyph (a space too: it
    /// draws nothing but advances), and every glyph that packed its region, by glyph index; a
    /// mapped glyph with nothing to draw gets an advance-only region. A codepoint the typeface
    /// has no glyph for is absent from both tables rather than present and blank, which is what
    /// lets GlyphFor answer honestly at runtime.
    private static void CopyGlyphs(TrueTypeFont source, TrueTypeFontAtlas rasterized,
        BakedFont baked, BakedFontAtlas bakedAtlas)
    {
        foreach (KeyValuePair<int, int> pair in rasterized.CodepointGlyphs)
        {
            GlyphInfo info = source.GetGlyphInfo(pair.Key);
            baked.SetGlyph(pair.Key, info);
            bakedAtlas.SetGlyphFor(pair.Key, pair.Value);
            if (!rasterized.TryGetRegion(pair.Value, out _))
            {
                bakedAtlas.SetRegion(pair.Value,
                    new AtlasRegion(0, 0, 0, 0, 0.0f, 0.0f, info.AdvanceWidth));
            }
        }

        foreach (int glyph in rasterized.Glyphs)
        {
            if (rasterized.TryGetRegion(glyph, out AtlasRegion region))
            {
                bakedAtlas.SetRegion(glyph, region);
            }
        }
    }

    /// Every pair in the range, keeping only the non-zero ones.
    ///
    /// Quadratic, but over the baked range and at tooling time: the default ASCII range is about
    /// nine thousand lookups, and storing only what is non-zero is what keeps the baked table
    /// small enough to be worth shipping.
    private static void CopyKerning(TrueTypeFont source, TrueTypeFontAtlas rasterized,
        BakedFont baked, FontLoadOptions options)
    {
        for (int first = options.FirstCodepoint; first <= options.LastCodepoint; first++)
        {
            if (!rasterized.Contains(rasterized.GlyphFor(first)))
            {
                continue;
            }

            for (int second = options.FirstCodepoint; second <= options.LastCodepoint; second++)
            {
                if (!rasterized.Contains(rasterized.GlyphFor(second)))
                {
                    continue;
                }

                float adjustment = source.GetKerning(first, second);
                if (adjustment != 0)
                {
                    baked.SetKerning(first, second, adjustment);
                }
            }
        }
    }
}
