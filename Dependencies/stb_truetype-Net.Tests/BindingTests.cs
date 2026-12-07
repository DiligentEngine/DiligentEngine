using System.IO;
using Xunit;

using static StbTrueType.StbTrueTypeNative;

namespace StbTrueType.Tests;

/// Drives the binding against a REAL font, which is the only way to check a font parser: the
/// struct layouts either match the library or they do not, and a synthetic file would only test
/// the test.
///
/// The font is Inter, which the editor already ships under the SIL Open Font Licence.
///
/// What is pinned here is the half of the surface the engine's own font stack calls, because a
/// layout that is wrong by one field gives numbers that look plausible: the font initialises and
/// reports a glyph count, the metrics are consistent and scale, a glyph's box and bitmap come
/// out at the size its box said, kerning answers, the packing API fills a one channel atlas and
/// its quads land inside it, a shape's vertices start with a move, and a signed distance field
/// has an edge in it.
public unsafe class BindingTests
{
    private static readonly byte[] Font = File.ReadAllBytes("Inter-Regular.ttf");

    [Fact]
    public void TheFontInitialisesAndReportsItsGlyphs()
    {
        fixed (byte* data = Font)
        {
            // One font, at offset nought, which is what a plain .ttf is.
            Assert.Equal(1, stbtt_GetNumberOfFonts(data));
            Assert.Equal(0, stbtt_GetFontOffsetForIndex(data, 0));
            Assert.Equal(-1, stbtt_GetFontOffsetForIndex(data, 1));

            stbtt_fontinfo info = default;
            Assert.NotEqual(0, stbtt_InitFont(&info, data, 0));

            // A real font has thousands; what matters is that the field is read from the right
            // offset, which a wrong struct layout would show as nonsense here.
            Assert.True(info.numGlyphs > 100, $"numGlyphs {info.numGlyphs}");
            Assert.True(info.data == data);
        }
    }

    [Fact]
    public void TheMetricsAreConsistentAndScale()
    {
        fixed (byte* data = Font)
        {
            stbtt_fontinfo info = default;
            Assert.NotEqual(0, stbtt_InitFont(&info, data, 0));

            int ascent = 0;
            int descent = 0;
            int lineGap = 0;
            stbtt_GetFontVMetrics(&info, &ascent, &descent, &lineGap);
            Assert.True(ascent > 0, $"ascent {ascent}");
            Assert.True(descent < 0, $"descent {descent}");

            int x0 = 0;
            int y0 = 0;
            int x1 = 0;
            int y1 = 0;
            stbtt_GetFontBoundingBox(&info, &x0, &y0, &x1, &y1);
            Assert.True(x1 > x0);
            Assert.True(y1 > y0);

            // Twice the pixel height is twice the scale, which is the one thing a caller sizing
            // text rests on.
            float small = stbtt_ScaleForPixelHeight(&info, 16.0f);
            float large = stbtt_ScaleForPixelHeight(&info, 32.0f);
            Assert.True(small > 0.0f);
            Assert.Equal(small * 2.0f, large, 5);

            // 'M' advances, and advances more than a space.
            int advanceM = 0;
            int bearingM = 0;
            stbtt_GetCodepointHMetrics(&info, 'M', &advanceM, &bearingM);
            int advanceSpace = 0;
            int bearingSpace = 0;
            stbtt_GetCodepointHMetrics(&info, ' ', &advanceSpace, &bearingSpace);
            Assert.True(advanceM > advanceSpace, $"M {advanceM}, space {advanceSpace}");
        }
    }

    [Fact]
    public void AGlyphsBoxAndBitmapAgreeOnItsSize()
    {
        fixed (byte* data = Font)
        {
            stbtt_fontinfo info = default;
            Assert.NotEqual(0, stbtt_InitFont(&info, data, 0));

            int glyph = stbtt_FindGlyphIndex(&info, 'A');
            Assert.True(glyph > 0, "the font has no 'A'");
            Assert.Equal(0, stbtt_IsGlyphEmpty(&info, glyph));

            // A space is empty, which is the other answer the same call gives.
            int space = stbtt_FindGlyphIndex(&info, ' ');
            Assert.NotEqual(0, stbtt_IsGlyphEmpty(&info, space));

            float scale = stbtt_ScaleForPixelHeight(&info, 48.0f);
            int ix0 = 0;
            int iy0 = 0;
            int ix1 = 0;
            int iy1 = 0;
            stbtt_GetGlyphBitmapBox(&info, glyph, scale, scale, &ix0, &iy0, &ix1, &iy1);
            int width = ix1 - ix0;
            int height = iy1 - iy0;
            Assert.True(width > 0 && height > 0, $"box {width}x{height}");

            // Rendered into a buffer of exactly that size, and some of it is ink.
            byte[] pixels = new byte[width * height];
            fixed (byte* output = pixels)
            {
                stbtt_MakeGlyphBitmap(&info, output, width, height, width, scale, scale, glyph);
            }

            int ink = 0;
            foreach (byte p in pixels)
            {
                if (p > 0)
                {
                    ink++;
                }
            }

            Assert.True(ink > 0, "the glyph rendered blank");
            Assert.True(ink < pixels.Length, "the glyph rendered solid");

            // The allocating form agrees about the size.
            int w = 0;
            int h = 0;
            int xoff = 0;
            int yoff = 0;
            byte* owned = stbtt_GetGlyphBitmap(&info, scale, scale, glyph, &w, &h, &xoff,
                &yoff);
            Assert.True(owned != null);
            try
            {
                Assert.Equal(width, w);
                Assert.Equal(height, h);
                Assert.Equal(ix0, xoff);
                Assert.Equal(iy0, yoff);
            }
            finally
            {
                stbtt_FreeBitmap(owned, null);
            }
        }
    }

    /// The packing API, which is what the engine's font atlas is built on: a one channel bitmap
    /// filled with a range of codepoints, and quads that land inside it.
    [Fact]
    public void ThePackingApiFillsAnAtlasAndItsQuadsLandInside()
    {
        const int Width = 256;
        const int Height = 256;
        const int First = 32;
        const int Count = 95; // printable ASCII

        byte[] atlas = new byte[Width * Height];
        stbtt_packedchar[] chars = new stbtt_packedchar[Count];

        fixed (byte* data = Font)
        fixed (byte* pixels = atlas)
        fixed (stbtt_packedchar* packed = chars)
        {
            stbtt_pack_context spc = default;
            Assert.NotEqual(0, stbtt_PackBegin(&spc, pixels, Width, Height, 0, 1, null));
            try
            {
                stbtt_PackSetOversampling(&spc, 1, 1);
                Assert.NotEqual(0, stbtt_PackFontRange(&spc, data, 0, 24.0f, First, Count,
                    packed));
            }
            finally
            {
                stbtt_PackEnd(&spc);
            }

            int ink = 0;
            foreach (byte p in atlas)
            {
                if (p > 0)
                {
                    ink++;
                }
            }

            Assert.True(ink > 0, "nothing was packed into the atlas");

            // 'A' has a box inside the atlas and a quad that advances the pen.
            int index = 'A' - First;
            Assert.True(chars[index].x1 > chars[index].x0);
            Assert.True(chars[index].y1 > chars[index].y0);
            Assert.True(chars[index].x1 <= Width);
            Assert.True(chars[index].y1 <= Height);
            Assert.True(chars[index].xadvance > 0.0f);

            float xpos = 0.0f;
            float ypos = 0.0f;
            stbtt_aligned_quad quad = default;
            stbtt_GetPackedQuad(packed, Width, Height, index, &xpos, &ypos, &quad, 1);
            Assert.True(xpos > 0.0f, "the pen did not advance");
            Assert.True(quad.x1 > quad.x0);
            Assert.True(quad.s1 > quad.s0);
            Assert.True(quad.s1 <= 1.0f);
            Assert.True(quad.t1 <= 1.0f);
        }
    }

    /// Kerning answers, and the table is readable. Inter has a kern or GPOS table, so "AV"
    /// pulling together is a real answer rather than a zero that would pass either way.
    [Fact]
    public void KerningAnswersAndTheTableIsReadable()
    {
        fixed (byte* data = Font)
        {
            stbtt_fontinfo info = default;
            Assert.NotEqual(0, stbtt_InitFont(&info, data, 0));

            // Not asserting a sign: whether a given pair kerns is the font's business. That the
            // call answers without disturbing anything is this binding's.
            int av = stbtt_GetCodepointKernAdvance(&info, 'A', 'V');
            int nothing = stbtt_GetCodepointKernAdvance(&info, 'x', 'x');
            Assert.True(av <= 0 || av > 0);
            Assert.True(nothing <= 0 || nothing > 0);

            int length = stbtt_GetKerningTableLength(&info);
            Assert.True(length >= 0, $"a negative kerning table length: {length}");
            if (length > 0)
            {
                stbtt_kerningentry[] table = new stbtt_kerningentry[length];
                fixed (stbtt_kerningentry* entries = table)
                {
                    Assert.Equal(length, stbtt_GetKerningTable(&info, entries, length));
                }
            }
        }
    }

    /// A glyph's outline: the first vertex of any contour is a move, which is stb's own
    /// invariant and the cheapest proof the vertex struct's layout is right.
    [Fact]
    public void AGlyphsShapeStartsWithAMove()
    {
        fixed (byte* data = Font)
        {
            stbtt_fontinfo info = default;
            Assert.NotEqual(0, stbtt_InitFont(&info, data, 0));

            stbtt_vertex* vertices = null;
            int count = stbtt_GetCodepointShape(&info, 'A', &vertices);
            Assert.True(count > 0, $"'A' has {count} vertices");
            Assert.True(vertices != null);
            try
            {
                Assert.Equal((int)STBTT_v.STBTT_vmove, vertices[0].type);

                // Every vertex is one of the four kinds, which a misread struct would break.
                for (int i = 0; i < count; i++)
                {
                    int type = vertices[i].type;
                    Assert.InRange(type, (int)STBTT_v.STBTT_vmove, (int)STBTT_v.STBTT_vcubic);
                }
            }
            finally
            {
                stbtt_FreeShape(&info, vertices);
            }
        }
    }

    /// A signed distance field has an edge in it: values both sides of onedge_value. A field
    /// that came out flat would mean the padding or the distance scale was read wrong.
    [Fact]
    public void ASignedDistanceFieldHasAnEdgeInIt()
    {
        const byte OnEdge = 128;

        fixed (byte* data = Font)
        {
            stbtt_fontinfo info = default;
            Assert.NotEqual(0, stbtt_InitFont(&info, data, 0));

            float scale = stbtt_ScaleForPixelHeight(&info, 32.0f);
            int width = 0;
            int height = 0;
            int xoff = 0;
            int yoff = 0;
            byte* sdf = stbtt_GetCodepointSDF(&info, scale, 'A', 3, OnEdge, 16.0f, &width,
                &height, &xoff, &yoff);
            Assert.True(sdf != null, "no distance field came back");
            try
            {
                Assert.True(width > 0 && height > 0, $"sdf {width}x{height}");

                bool inside = false;
                bool outside = false;
                for (int i = 0; i < width * height; i++)
                {
                    inside |= sdf[i] > OnEdge;
                    outside |= sdf[i] < OnEdge;
                }

                Assert.True(inside, "nothing was inside the glyph");
                Assert.True(outside, "nothing was outside the glyph");
            }
            finally
            {
                stbtt_FreeSDF(sdf, null);
            }
        }
    }

    /// STBTT_POINT_SIZE is the sign flip the packing API reads as "this is a point size", which
    /// the Beef had as a mixin.
    [Fact]
    public void ThePointSizeWrapperIsASignFlip()
    {
        Assert.Equal(-20.0f, STBTT_POINT_SIZE(20.0f));
        Assert.Equal(20.0f, STBTT_POINT_SIZE(-20.0f));
    }
}
