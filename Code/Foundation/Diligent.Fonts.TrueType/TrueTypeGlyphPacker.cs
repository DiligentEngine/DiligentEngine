using System;
using System.Buffers;

using StbTrueType;

using static StbTrueType.StbTrueTypeNative;

namespace Diligent.Fonts.TrueType;

/// Packing by glyph index.
///
/// stb_truetype's pack API names glyphs by codepoint only, and a shaper's output (ligatures,
/// joined forms) has glyphs no codepoint reaches, so the atlas packs glyph indices through this
/// instead. It gathers, packs, oversamples and prefilters as `stbtt_PackFontRanges` does, so a
/// glyph packs the same whichever way it is named, with one difference: a blank glyph (a space)
/// packs as a zero-area record that still advances, not as a texel of empty atlas.
internal static unsafe class TrueTypeGlyphPacker
{
    /// Packs `glyphs` of `info` at `pixelHeight` into `context`, writing `outPacked[i]` for
    /// `glyphs[i]`. False when a glyph did not fit: the atlas ran out of room.
    public static bool Pack(stbtt_pack_context* context, stbtt_fontinfo* info, float pixelHeight,
        ReadOnlySpan<int> glyphs, stbtt_packedchar* outPacked)
    {
        if (glyphs.IsEmpty)
        {
            return true;
        }

        // The em scale, the same as the font's, so packed glyphs match its metrics.
        float scale = stbtt_ScaleForMappingEmToPixels(info, pixelHeight);
        int hOver = (int)context->h_oversample;
        int vOver = (int)context->v_oversample;
        float scaleX = scale * hOver;
        float scaleY = scale * vOver;
        int padding = context->padding;

        stbrp_rect[] rented = ArrayPool<stbrp_rect>.Shared.Rent(glyphs.Length);
        try
        {
            Span<stbrp_rect> rects = rented.AsSpan(0, glyphs.Length);
            rects.Clear();

            // Gather, as stbtt_PackFontRangesGatherRects does by codepoint.
            for (int k = 0; k < glyphs.Length; k++)
            {
                int x0 = 0;
                int y0 = 0;
                int x1 = 0;
                int y1 = 0;
                stbtt_GetGlyphBitmapBoxSubpixel(info, glyphs[k], scaleX, scaleY, 0, 0, &x0, &y0,
                    &x1, &y1);
                rects[k].id = k;
                rects[k].was_packed = 0;
                if ((x1 <= x0) || (y1 <= y0))
                {
                    // Nothing to pack, only an advance.
                    rects[k].w = 0;
                    rects[k].h = 0;
                    continue;
                }

                rects[k].w = x1 - x0 + padding + hOver - 1;
                rects[k].h = y1 - y0 + padding + vOver - 1;
            }

            fixed (stbrp_rect* first = rects)
            {
                stbtt_PackFontRangesPackRects(context, first, glyphs.Length);
            }

            // Render, as stbtt_PackFontRangesRenderIntoRects does.
            bool allPacked = true;
            float recipH = 1.0f / hOver;
            float recipV = 1.0f / vOver;
            for (int k = 0; k < glyphs.Length; k++)
            {
                ref stbrp_rect rect = ref rects[k];
                stbtt_packedchar* packed = &outPacked[k];
                int glyph = glyphs[k];
                *packed = default;

                int advance = 0;
                int leftSideBearing = 0;
                stbtt_GetGlyphHMetrics(info, glyph, &advance, &leftSideBearing);
                if ((rect.w == 0) || (rect.h == 0))
                {
                    packed->xadvance = scale * advance;
                    continue;
                }

                if (rect.was_packed == 0)
                {
                    allPacked = false;
                    continue;
                }

                rect.x += padding;
                rect.y += padding;
                rect.w -= padding;
                rect.h -= padding;

                int gx0 = 0;
                int gy0 = 0;
                int gx1 = 0;
                int gy1 = 0;
                stbtt_GetGlyphBitmapBox(info, glyph, scaleX, scaleY, &gx0, &gy0, &gx1, &gy1);

                // The bitmap, then both prefilters and the shift they leave, in one call.
                float subX = 0.0f;
                float subY = 0.0f;
                byte* target = context->pixels + rect.x + (rect.y * context->stride_in_bytes);
                stbtt_MakeGlyphBitmapSubpixelPrefilter(info, target, rect.w, rect.h,
                    context->stride_in_bytes, scaleX, scaleY, 0, 0, hOver, vOver, &subX, &subY,
                    glyph);

                packed->x0 = (ushort)rect.x;
                packed->y0 = (ushort)rect.y;
                packed->x1 = (ushort)(rect.x + rect.w);
                packed->y1 = (ushort)(rect.y + rect.h);
                packed->xadvance = scale * advance;
                packed->xoff = (gx0 * recipH) + subX;
                packed->yoff = (gy0 * recipV) + subY;
                packed->xoff2 = ((gx0 + rect.w) * recipH) + subX;
                packed->yoff2 = ((gy0 + rect.h) * recipV) + subY;
            }

            return allPacked;
        }
        finally
        {
            ArrayPool<stbrp_rect>.Shared.Return(rented);
        }
    }
}
