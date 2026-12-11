using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using static Diligent.Core.Math;

namespace Diligent.Textures.Pipeline;

/// Building a mip chain at cook time.
///
/// The averaging happens in LINEAR space for an sRGB image's colour channels, and it has to: a half
/// black, half white checker averages to linear one half, which is about 188 in sRGB and not 128.
/// Averaging the stored bytes directly darkens every level.
public static class TextureMipChain
{
    /// The smallest level an alpha-tested texture's chain keeps, in texels across its short side.
    public const uint AlphaTestedMinMipSize = 4;

    /// Appends every level below the first to `pixels`, which already holds level nought as tightly
    /// packed RGBA8, by a two by two box clamped at an odd edge. Alpha, and everything in a linear
    /// image, averages directly.
    ///
    /// With `coverageReference` above 0 (an alpha-tested texture), color averages weighted by alpha
    /// instead, the chain stops at AlphaTestedMinMipSize, each fully clear texel then takes the
    /// color of its texel one level up (FillClearTexels), and each level's alpha is scaled to keep
    /// level nought's coverage of it (PreserveAlphaCoverage). A texture with no cutoff keeps the
    /// plain average: its alpha may not be opacity at all.
    ///
    /// Returns the TOTAL level count, the first one included.
    public static uint Append(List<byte> pixels, uint width, uint height, bool srgb,
        float coverageReference = 0.0f)
    {
        ArgumentNullException.ThrowIfNull(pixels);

        bool alphaWeighted = coverageReference > 0.0f;
        uint levels = AppendBoxChain(pixels, width, height, srgb, alphaWeighted);
        if (alphaWeighted)
        {
            FillClearTexels(pixels, width, height, levels);
            PreserveAlphaCoverage(pixels, width, height, levels, coverageReference);
        }

        return levels;
    }

    /// Gives each fully clear texel of a tight RGBA8 2D chain the color of its texel one level up,
    /// coarsest level first, so every clear texel carries its neighbourhood's visible color. A clear
    /// texel never shows, but filtering blends it into the visible texels beside it: left as the
    /// image's background, it fringes every edge with that color, close up and far.
    public static void FillClearTexels(List<byte> pixels, uint width, uint height, uint levels)
    {
        ArgumentNullException.ThrowIfNull(pixels);

        if (levels < 2)
        {
            return;
        }

        int[] offsets = new int[levels];
        uint[] widths = new uint[levels];
        uint[] heights = new uint[levels];
        int offset = 0;
        uint w = width;
        uint h = height;
        for (uint level = 0; level < levels; level++)
        {
            offsets[level] = offset;
            widths[level] = w;
            heights[level] = h;
            offset += (int)w * (int)h * 4;
            w = (w > 1) ? w / 2 : 1;
            h = (h > 1) ? h / 2 : 1;
        }

        Span<byte> all = CollectionsMarshal.AsSpan(pixels);
        for (int level = (int)levels - 2; level >= 0; level--)
        {
            uint levelWidth = widths[level];
            uint levelHeight = heights[level];
            uint parentWidth = widths[level + 1];
            uint parentHeight = heights[level + 1];
            Span<byte> texels = all[offsets[level]..];
            Span<byte> parent = all[offsets[level + 1]..];
            for (uint y = 0; y < levelHeight; y++)
            {
                uint parentY = uint.Min(y / 2, parentHeight - 1);
                for (uint x = 0; x < levelWidth; x++)
                {
                    int texel = (int)(((y * levelWidth) + x) * 4);
                    if (texels[texel + 3] != 0)
                    {
                        continue;
                    }

                    int from = (int)(((parentY * parentWidth) + uint.Min(x / 2, parentWidth - 1))
                        * 4);
                    texels[texel + 0] = parent[from + 0];
                    texels[texel + 1] = parent[from + 1];
                    texels[texel + 2] = parent[from + 2];
                }
            }
        }
    }

    /// Scales the alpha of each level after the first of a tight RGBA8 2D chain (`levels` levels,
    /// level nought `width` x `height`) so the share of its texels at or above `reference` (0..1, an
    /// alpha test's cutoff) is level nought's. The whole chain is built from unscaled levels first,
    /// so no level's scale feeds the next. Per level, the alpha above which that share of its texels
    /// lies (from a histogram) is scaled onto the reference.
    public static void PreserveAlphaCoverage(List<byte> pixels, uint width, uint height,
        uint levels, float reference)
    {
        ArgumentNullException.ThrowIfNull(pixels);

        uint cut = (uint)((Clamp(reference, 0.0f, 1.0f) * 255.0f) + 0.5f);
        if ((cut == 0) || (levels < 2))
        {
            // Everything passes a zero cutoff: nothing to keep.
            return;
        }

        Span<byte> all = CollectionsMarshal.AsSpan(pixels);
        Span<ulong> bins = stackalloc ulong[256];

        int count0 = (int)width * (int)height;
        Histogram(all, 0, count0, bins);
        ulong passing0 = 0;
        for (uint a = cut; a < 256; a++)
        {
            passing0 += bins[(int)a];
        }

        if ((passing0 == 0) || (passing0 == (ulong)count0))
        {
            // All or nothing passes: the box chain keeps that already.
            return;
        }

        double target = (double)passing0 / count0;
        int offset = count0 * 4;
        uint w = width;
        uint h = height;
        for (uint level = 1; level < levels; level++)
        {
            w = (w > 1) ? w / 2 : 1;
            h = (h > 1) ? h / 2 : 1;
            int count = (int)w * (int)h;
            Histogram(all, offset, count, bins);

            // The alpha above which the target share of this level's texels lies.
            ulong wanted = (ulong)((target * count) + 0.5);
            ulong seen = 0;
            uint threshold = 255;
            while ((threshold > 0) && ((seen + bins[(int)threshold]) < wanted))
            {
                seen += bins[(int)threshold];
                threshold--;
            }

            // Threshold 0 would need texels with no alpha to pass: the level keeps what it has.
            if ((threshold > 0) && (wanted > 0))
            {
                float scale = (float)cut / threshold;
                for (int i = 0; i < count; i++)
                {
                    int at = offset + (i * 4) + 3;
                    all[at] = (byte)Min(255.0f, (all[at] * scale) + 0.5f);
                }
            }

            offset += count * 4;
        }
    }

    /// One level's alpha histogram. A static method rather than the Beef's nested function: a span
    /// cannot be captured by a local one.
    private static void Histogram(ReadOnlySpan<byte> pixels, int offset, int count,
        Span<ulong> outBins)
    {
        outBins.Clear();
        for (int i = 0; i < count; i++)
        {
            outBins[pixels[offset + (i * 4) + 3]]++;
        }
    }

    private static float SrgbToLinearExact(byte value)
    {
        float c = value / 255.0f;
        return (c <= 0.04045f) ? (c / 12.92f) : MathF.Pow((c + 0.055f) / 1.055f, 2.4f);
    }

    private static byte LinearToSrgbExact(float value)
    {
        float c = Clamp(value, 0.0f, 1.0f);
        float encoded = (c <= 0.0031308f)
            ? (c * 12.92f)
            : ((1.055f * MathF.Pow(c, 1.0f / 2.4f)) - 0.055f);
        return (byte)((encoded * 255.0f) + 0.5f);
    }

    /// The two by two box chain below level nought, appended; the level count. With `alphaWeighted`,
    /// color averages weighted by alpha.
    private static uint AppendBoxChain(List<byte> pixels, uint width, uint height, bool srgb,
        bool alphaWeighted)
    {
        SrgbTables? tables = srgb ? new SrgbTables() : null;
        uint levels = 1;
        int sourceOffset = 0;
        uint sourceWidth = width;
        uint sourceHeight = height;

        while ((sourceWidth > 1) || (sourceHeight > 1))
        {
            uint destinationWidth = (sourceWidth > 1) ? sourceWidth / 2 : 1;
            uint destinationHeight = (sourceHeight > 1) ? sourceHeight / 2 : 1;

            // An alpha-tested chain stops at four texels across. A smaller level cannot hold a
            // cutoff's coverage: at 1x1 a whole card is one alpha, so every distant card passes or
            // every one fails and trees go bare. Sampling past the last level clamps to it, which
            // keeps the coverage at any distance.
            if (alphaWeighted
                && (uint.Min(destinationWidth, destinationHeight) < AlphaTestedMinMipSize))
            {
                break;
            }

            int destinationOffset = pixels.Count;
            CollectionsMarshal.SetCount(pixels,
                destinationOffset + ((int)destinationWidth * (int)destinationHeight * 4));

            Span<byte> all = CollectionsMarshal.AsSpan(pixels);
            Span<byte> source = all[sourceOffset..];
            Span<byte> destination = all[destinationOffset..];

            for (uint y = 0; y < destinationHeight; y++)
            {
                uint y0 = y * 2;

                // Clamped at an odd edge.
                uint y1 = ((y0 + 1) < sourceHeight) ? (y0 + 1) : y0;
                for (uint x = 0; x < destinationWidth; x++)
                {
                    uint x0 = x * 2;
                    uint x1 = ((x0 + 1) < sourceWidth) ? (x0 + 1) : x0;

                    int p00 = (int)(((y0 * sourceWidth) + x0) * 4);
                    int p01 = (int)(((y0 * sourceWidth) + x1) * 4);
                    int p10 = (int)(((y1 * sourceWidth) + x0) * 4);
                    int p11 = (int)(((y1 * sourceWidth) + x1) * 4);
                    int outTexel = (int)(((y * destinationWidth) + x) * 4);

                    // An alpha-tested texture's clear texels hold whatever color its image has round
                    // the shapes (often near white): a plain average pulls every smaller level
                    // toward it, so distant leaves wash out. Weighted by alpha, a level's color is
                    // its visible texels' alone.
                    uint alphaSum = (uint)source[p00 + 3] + source[p01 + 3] + source[p10 + 3]
                        + source[p11 + 3];
                    if (alphaWeighted && (alphaSum > 0))
                    {
                        float inverse = 1.0f / alphaSum;
                        for (int c = 0; c < 3; c++)
                        {
                            if (srgb)
                            {
                                float average = ((tables!.ToLinear[source[p00 + c]]
                                        * source[p00 + 3])
                                    + (tables.ToLinear[source[p01 + c]] * source[p01 + 3])
                                    + (tables.ToLinear[source[p10 + c]] * source[p10 + 3])
                                    + (tables.ToLinear[source[p11 + c]] * source[p11 + 3]))
                                    * inverse;
                                destination[outTexel + c] = tables.Encode(average);
                            }
                            else
                            {
                                float average = ((source[p00 + c] * (float)source[p00 + 3])
                                    + (source[p01 + c] * (float)source[p01 + 3])
                                    + (source[p10 + c] * (float)source[p10 + 3])
                                    + (source[p11 + c] * (float)source[p11 + 3])) * inverse;
                                destination[outTexel + c] = (byte)Min(255.0f, average + 0.5f);
                            }
                        }

                        destination[outTexel + 3] = (byte)((alphaSum + 2) / 4);
                        continue;
                    }

                    for (int c = 0; c < 4; c++)
                    {
                        if (srgb && (c < 3))
                        {
                            float average = (tables!.ToLinear[source[p00 + c]]
                                + tables.ToLinear[source[p01 + c]]
                                + tables.ToLinear[source[p10 + c]]
                                + tables.ToLinear[source[p11 + c]]) * 0.25f;
                            destination[outTexel + c] = tables.Encode(average);
                        }
                        else
                        {
                            destination[outTexel + c] = (byte)(((uint)source[p00 + c]
                                + source[p01 + c] + source[p10 + c] + source[p11 + c] + 2) / 4);
                        }
                    }
                }
            }

            sourceOffset = destinationOffset;
            sourceWidth = destinationWidth;
            sourceHeight = destinationHeight;
            levels++;
        }

        return levels;
    }

    /// The transfer functions as TABLES, built once per chain.
    ///
    /// Nine kilobytes and about eight thousand Pow calls to fill, which is nothing beside a texture,
    /// against roughly ninety million evaluations for a 4k chain: the per texel Pow was most of the
    /// sRGB mip cost. Decoding is exact, the input being eight bit; encoding quantizes linear to one
    /// part in 8191 before the exact curve, well under an sRGB code step everywhere but the first few
    /// codes, where it stays within one.
    ///
    /// Per chain rather than static, so nothing here is process wide state.
    private sealed class SrgbTables
    {
        public SrgbTables()
        {
            for (int i = 0; i < 256; i++)
            {
                ToLinear[i] = SrgbToLinearExact((byte)i);
            }

            for (int i = 0; i < 8192; i++)
            {
                m_toSrgb[i] = LinearToSrgbExact(i / 8191.0f);
            }
        }

        public float[] ToLinear { get; } = new float[256];

        private readonly byte[] m_toSrgb = new byte[8192];

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public byte Encode(float linear)
        {
            float c = Clamp(linear, 0.0f, 1.0f);
            return m_toSrgb[(int)((c * 8191.0f) + 0.5f)];
        }
    }
}
