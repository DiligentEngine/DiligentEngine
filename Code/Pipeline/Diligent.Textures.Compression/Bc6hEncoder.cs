using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.RHI;
using static Diligent.Core.Math;

namespace Diligent.Textures.Compression;

/// The BC6H unsigned half float encoder.
///
/// IN HOUSE rather than vendored, because there is nothing to vendor: bc7enc is BC1 to BC7 and has
/// no BC6H in either direction, Basis carries one only inside its HDR transcoder, and DirectXTex's
/// is three thousand lines with a DirectXMath dependency behind it. What a radiance map needs is the
/// mode real time encoders use: MODE 11, one region, two 10 bit endpoints per channel, 4 bit
/// interpolation weights, no delta coding. The two region partitioned modes buy quality on hard
/// edges, which skies and image based lighting sources rarely have; they are the deferred step.
///
/// Every choice here follows the decoder's arithmetic, from the D3D11.3 specification's section
/// 19.5:
///
///   unquantize(q, 10 bits, unsigned): nought stays nought, 1023 saturates, else (q &lt;&lt; 6) + 32
///   interpolate(a, b, w)            : (a * (64 - w) + b * w + 32) &gt;&gt; 6, w from the 4 bit table
///   finish(v)                       : (v * 31) &gt;&gt; 6, which IS the half float's bit pattern
///
/// so the encoder works in the decoder's own 16 bit internal domain, measures error there, where
/// half bits are near logarithmic and therefore suit radiance, and only converts to the half
/// representation at the boundary.
public static class Bc6hEncoder
{
    private const int InternalMax = 0xFFFF;

    private static readonly int[] Weights4 =
        [0, 4, 9, 13, 17, 21, 26, 30, 34, 38, 43, 47, 51, 55, 60, 64];

    /// Encodes one level of tightly packed RGBA32F into BC6H unsigned, sixteen bytes per 4x4 block,
    /// appending to `outBytes`. Edge blocks clamp replicate from the border texels.
    ///
    /// Alpha is DROPPED, BC6H being an RGB format. Negatives, NaN and anything past the largest
    /// finite half clamp: a radiance map is non negative by construction, which is why the signed
    /// variant of the format stays unplumbed. `quality` runs 0 to 255 and buys endpoint refinement
    /// passes.
    public static void Encode(ReadOnlySpan<float> rgba, uint width, uint height, byte quality,
        List<byte> outBytes)
    {
        ArgumentNullException.ThrowIfNull(outBytes);

        if (rgba.IsEmpty || (width == 0) || (height == 0))
        {
            return;
        }

        uint blocksX = (width + 3) / 4;
        uint blocksY = (height + 3) / 4;
        int start = outBytes.Count;
        CollectionsMarshal.SetCount(outBytes, start
            + (int)TextureCompression.BlockCompressedSize(TextureFormat.BC6HRGBUfloat, width,
                height));
        Span<byte> output = CollectionsMarshal.AsSpan(outBytes);

        int offset = start;
        Span<float> block = stackalloc float[16 * 4];
        for (uint by = 0; by < blocksY; by++)
        {
            for (uint bx = 0; bx < blocksX; bx++)
            {
                for (uint y = 0; y < 4; y++)
                {
                    uint sy = uint.Min((by * 4) + y, height - 1);
                    for (uint x = 0; x < 4; x++)
                    {
                        uint sx = uint.Min((bx * 4) + x, width - 1);
                        int src = (int)(((sy * width) + sx) * 4);
                        int dst = (int)(((y * 4) + x) * 4);
                        block[dst + 0] = rgba[src + 0];
                        block[dst + 1] = rgba[src + 1];
                        block[dst + 2] = rgba[src + 2];
                        block[dst + 3] = rgba[src + 3];
                    }
                }

                EncodeBlockMode11(block, quality, output.Slice(offset, 16));
                offset += 16;
            }
        }
    }

    // ==================== the half float boundary ====================

    /// A float to an IEEE half's bit pattern, rounding to nearest even. UNSIGNED BC6H, so a
    /// negative, a NaN and negative infinity all clamp to nought, and anything past the largest
    /// finite half clamps to it.
    private static ushort FloatToHalfBits(float value)
    {
        if (float.IsNaN(value) || (value <= 0.0f))
        {
            return 0;
        }

        if (value >= 65504.0f)
        {
            return 0x7BFF;
        }

        uint bits = BitConverter.SingleToUInt32Bits(value);
        int exponent = (int)((bits >> 23) & 0xFF);
        uint mantissa = bits & 0x7FFFFF;
        int e = exponent - 127 + 15;

        if (e <= 0)
        {
            // Subnormal in half, or too small to represent at all.
            if (e < -10)
            {
                return 0;
            }

            mantissa |= 0x800000;
            int shiftBits = 14 - e;
            int shift = shiftBits;
            uint subnormal = mantissa >> shift;
            uint subRemainder = mantissa & ((1U << shift) - 1);
            uint halfway = 1U << (shift - 1);
            if ((subRemainder > halfway) || ((subRemainder == halfway) && ((subnormal & 1) != 0)))
            {
                subnormal++;
            }

            return (ushort)subnormal;
        }

        uint half = ((uint)e << 10) | (mantissa >> 13);
        uint remainder = mantissa & 0x1FFF;
        if ((remainder > 0x1000) || ((remainder == 0x1000) && ((half & 1) != 0)))
        {
            half++;
        }

        return (ushort)((half > 0x7BFF) ? 0x7BFF : half);
    }

    /// Half bits to the decoder's internal domain, which is the inverse of finish: the v for which
    /// (v * 31) >> 6 comes back as this half.
    private static int HalfToInternal(ushort half)
    {
        int v = ((half * 64) + 30) / 31;
        return (v > InternalMax) ? InternalMax : v;
    }

    private static int Unquantize10(int q)
    {
        if (q <= 0)
        {
            return 0;
        }

        return (q >= 1023) ? InternalMax : ((q << 6) + 32);
    }

    /// The nearest 10 bit endpoint for an internal value. The representable values sit at 64q + 32,
    /// so the quantisation is a plain shift.
    private static int Quantize10(int v)
    {
        if (v <= 0)
        {
            return 0;
        }

        if (v >= InternalMax)
        {
            return 1023;
        }

        int q = v >> 6;
        return (q > 1023) ? 1023 : q;
    }

    private static int Interpolate(int a, int b, int w) =>
        ((a * (64 - w)) + (b * w) + 32) >> 6;

    // ==================== the block search ====================

    private static Quantized Quantize(Endpoints ep)
    {
        Quantized q = default;
        for (int c = 0; c < 3; c++)
        {
            q.Q0[c] = Quantize10(ep.E0[c]);
            q.Q1[c] = Quantize10(ep.E1[c]);
        }

        return q;
    }

    private static Endpoints Unquantize(Quantized q)
    {
        Endpoints ep = default;
        for (int c = 0; c < 3; c++)
        {
            ep.E0[c] = Unquantize10(q.Q0[c]);
            ep.E1[c] = Unquantize10(q.Q1[c]);
        }

        return ep;
    }

    /// Each texel takes the 4 bit weight nearest its projection onto the segment from the first
    /// endpoint to the second.
    private static void AssignWeights(ReadOnlySpan<int> u, Endpoints ep, Span<byte> index)
    {
        Span<float> d = stackalloc float[3];
        float length2 = 0.0f;
        for (int c = 0; c < 3; c++)
        {
            d[c] = ep.E1[c] - ep.E0[c];
            length2 += d[c] * d[c];
        }

        for (int i = 0; i < 16; i++)
        {
            if (length2 <= 0.0f)
            {
                index[i] = 0;
                continue;
            }

            float t = 0.0f;
            for (int c = 0; c < 3; c++)
            {
                t += (u[(i * 3) + c] - ep.E0[c]) * d[c];
            }

            t /= length2;
            t = Clamp(t, 0.0f, 1.0f);
            index[i] = (byte)(int)((t * 15.0f) + 0.5f);
        }
    }

    private static ulong BlockError(ReadOnlySpan<int> u, Endpoints ep, ReadOnlySpan<byte> index)
    {
        ulong error = 0;
        for (int i = 0; i < 16; i++)
        {
            int w = Weights4[index[i]];
            for (int c = 0; c < 3; c++)
            {
                long diff = Interpolate(ep.E0[c], ep.E1[c], w) - u[(i * 3) + c];
                error += (ulong)(diff * diff);
            }
        }

        return error;
    }

    /// Least squares endpoints for a fixed set of weights, being the classic two by two normal
    /// equations solved per channel. False when the weights carry no spread at all, which is every
    /// texel sitting on one endpoint.
    private static bool SolveEndpoints(ReadOnlySpan<int> u, ReadOnlySpan<byte> index,
        ref Endpoints ep)
    {
        double alpha2 = 0.0;
        double beta2 = 0.0;
        double alphaBeta = 0.0;
        Span<double> alphaX = stackalloc double[3];
        Span<double> betaX = stackalloc double[3];

        for (int i = 0; i < 16; i++)
        {
            double b = Weights4[index[i]] / 64.0;
            double a = 1.0 - b;
            alpha2 += a * a;
            beta2 += b * b;
            alphaBeta += a * b;
            for (int c = 0; c < 3; c++)
            {
                alphaX[c] += a * u[(i * 3) + c];
                betaX[c] += b * u[(i * 3) + c];
            }
        }

        double det = (alpha2 * beta2) - (alphaBeta * alphaBeta);
        if ((det < 1.0e-6) && (det > -1.0e-6))
        {
            return false;
        }

        for (int c = 0; c < 3; c++)
        {
            double e0 = ((alphaX[c] * beta2) - (betaX[c] * alphaBeta)) / det;
            double e1 = ((betaX[c] * alpha2) - (alphaX[c] * alphaBeta)) / det;
            ep.E0[c] = (int)((e0 < 0.0) ? 0.0 : ((e0 > InternalMax) ? InternalMax : e0 + 0.5));
            ep.E1[c] = (int)((e1 < 0.0) ? 0.0 : ((e1 > InternalMax) ? InternalMax : e1 + 0.5));
        }

        return true;
    }

    private static void Consider(ReadOnlySpan<int> u, Endpoints ep, ref Candidate best)
    {
        Quantized q = Quantize(ep);
        Endpoints unq = Unquantize(q);
        Span<byte> index = stackalloc byte[16];
        AssignWeights(u, unq, index);
        ulong error = BlockError(u, unq, index);
        if (error < best.Error)
        {
            best.Error = error;
            best.Q = q;
            index.CopyTo(best.Index);
        }
    }

    /// Sixteen texels of RGBA32F into one sixteen byte BC6H unsigned block, mode 11.
    private static void EncodeBlockMode11(ReadOnlySpan<float> rgba, byte quality,
        Span<byte> outBlock)
    {
        Span<int> u = stackalloc int[16 * 3];
        Span<int> lo = stackalloc int[3] { InternalMax, InternalMax, InternalMax };
        Span<int> hi = stackalloc int[3];
        for (int i = 0; i < 16; i++)
        {
            for (int c = 0; c < 3; c++)
            {
                u[(i * 3) + c] = HalfToInternal(FloatToHalfBits(rgba[(i * 4) + c]));
                lo[c] = Min(lo[c], u[(i * 3) + c]);
                hi[c] = Max(hi[c], u[(i * 3) + c]);
            }
        }

        Candidate best = new Candidate();

        // 1. The bounding box diagonal, refined by least squares as many times as the quality asked
        //    for.
        Endpoints ep = default;
        for (int c = 0; c < 3; c++)
        {
            ep.E0[c] = lo[c];
            ep.E1[c] = hi[c];
        }

        // One to four.
        int passes = 1 + (quality / 64);
        Span<byte> working = stackalloc byte[16];
        for (int pass = 0; pass < passes; pass++)
        {
            Consider(u, ep, ref best);
            AssignWeights(u, ep, working);
            if (!SolveEndpoints(u, working, ref ep))
            {
                break;
            }
        }

        // 2. Flat and near flat blocks, which is most of a sky. One shared weight per texel cannot
        //    satisfy three channels whose quantisation residues differ, so instead fix EVERY weight
        //    at the table's first step, w = 4, and give each channel its own second endpoint:
        //    interpolate(a, b, 4) is 60a/64 + 4b/64, so with a = 64q + 32 and b = a + 64d the
        //    reconstruction lands on 64q + 32 + 4d, a four unit grid the 10 bit endpoints alone, on
        //    their 64 unit grid, cannot reach. Tried whenever the block's range fits inside one
        //    quantisation step, and kept only when the error agrees.
        bool narrow = true;
        for (int c = 0; c < 3; c++)
        {
            narrow = narrow && ((hi[c] - lo[c]) <= 64);
        }

        if (narrow)
        {
            Quantized flat = default;
            for (int c = 0; c < 3; c++)
            {
                int mid = (lo[c] + hi[c]) / 2;
                int q0 = Quantize10(mid);
                if (q0 == 0)
                {
                    // Keep the endpoint on the 64q + 32 grid, since q = 0 decodes to 0.
                    q0 = 1;
                }

                // Within plus or minus 32.
                int residual = mid - Unquantize10(q0);

                // The nearest four unit step.
                int d = (residual + ((residual >= 0) ? 2 : -2)) / 4;
                int q1 = Clamp(q0 + d, 1, 1022);
                flat.Q0[c] = q0;
                flat.Q1[c] = q1;
            }

            Endpoints unq = Unquantize(flat);
            for (int i = 0; i < 16; i++)
            {
                working[i] = 1;
            }

            ulong error = BlockError(u, unq, working);
            if (error < best.Error)
            {
                best.Error = error;
                best.Q = flat;
                working.CopyTo(best.Index);
            }
        }

        // 3. The anchor index, texel nought, stores only THREE bits, so its top bit has to be
        //    nought. Swapping the endpoints mirrors every weight, which the interpolation table is
        //    symmetric enough to allow.
        Quantized q = best.Q;
        Span<byte> indices = stackalloc byte[16];
        ((Span<byte>)best.Index).CopyTo(indices);
        if (indices[0] >= 8)
        {
            for (int c = 0; c < 3; c++)
            {
                (q.Q0[c], q.Q1[c]) = (q.Q1[c], q.Q0[c]);
            }

            for (int i = 0; i < 16; i++)
            {
                indices[i] = (byte)(15 - indices[i]);
            }
        }

        // 4. Pack: mode 11 in five bits, then the six 10 bit endpoint components, then the anchor's
        //    three bits and fifteen 4 bit indices, which is 128 bits exactly.
        outBlock.Clear();
        BitWriter writer = new BitWriter();
        writer.Write(outBlock, 0x03, 5);
        for (int c = 0; c < 3; c++)
        {
            writer.Write(outBlock, (uint)q.Q0[c], 10);
        }

        for (int c = 0; c < 3; c++)
        {
            writer.Write(outBlock, (uint)q.Q1[c], 10);
        }

        writer.Write(outBlock, indices[0], 3);
        for (int i = 1; i < 16; i++)
        {
            writer.Write(outBlock, indices[i], 4);
        }

        Debug.Assert(writer.Position == 128, "a BC6H block must pack to 128 bits");
    }

    [InlineArray(3)]
    private struct Channels3
    {
        private int m_value;
    }

    [InlineArray(16)]
    private struct Indices16
    {
        private byte m_value;
    }

    private struct Endpoints
    {
        public Channels3 E0;
        public Channels3 E1;
    }

    private struct Quantized
    {
        public Channels3 Q0;
        public Channels3 Q1;
    }

    private struct Candidate
    {
        public Quantized Q;

        public Indices16 Index;

        public ulong Error;

        /// The Beef initialised Error to its maximum in a field initialiser, which a C# `default`
        /// would not run: a candidate is always made with `new`.
        public Candidate()
        {
            Error = ulong.MaxValue;
        }
    }

    /// The block's 128 bits, written least significant bit first, which is BC6H's order.
    ///
    /// The Beef held the output pointer; here the span is passed to each write, so nothing outlives
    /// the block it writes into.
    private struct BitWriter
    {
        public uint Position;

        public void Write(Span<byte> output, uint value, uint bits)
        {
            for (uint i = 0; i < bits; i++)
            {
                if (((value >> (int)i) & 1) != 0)
                {
                    output[(int)((Position + i) >> 3)] |= (byte)(1 << (int)((Position + i) & 7));
                }
            }

            Position += bits;
        }
    }
}
