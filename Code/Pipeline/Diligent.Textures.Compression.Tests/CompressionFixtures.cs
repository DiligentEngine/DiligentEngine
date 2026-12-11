using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using AstcEnc;
using Diligent.RHI;
using static AstcEnc.AstcEncNative;
using static Bc7Enc.Bc7EncNative;
using static Bcdec.Bcdec;

namespace Diligent.Textures.Compression.Tests;

/// The images the cases encode and the decoders they measure against.
///
/// The decoders are DELIBERATELY not the module's own: the block dispatch only ever encodes, so a
/// round trip here goes out through the encoder and back through independent bit packing. A shared
/// misreading of a format cannot pass.
internal static unsafe class CompressionFixtures
{
    /// A deterministic RGBA8 image: smooth channel ramps, which compress, with enough block local
    /// variation that the encoder has real work to do.
    public static List<byte> MakeImage(uint w, uint h, bool alpha)
    {
        List<byte> pixels = [];
        CollectionsMarshal.SetCount(pixels, (int)w * (int)h * 4);
        Span<byte> span = CollectionsMarshal.AsSpan(pixels);
        for (uint y = 0; y < h; y++)
        {
            for (uint x = 0; x < w; x++)
            {
                int p = (int)(((y * w) + x) * 4);
                span[p + 0] = (byte)((x * 255) / (w - 1));
                span[p + 1] = (byte)((y * 255) / (h - 1));
                span[p + 2] = (byte)(((x + y) * 255) / (w + h - 2));
                span[p + 3] = alpha ? (byte)((x * 255) / (w - 1)) : (byte)255;
            }
        }

        return pixels;
    }

    /// Peak signal to noise ratio in decibels between two RGBA8 buffers, over the first `channels`
    /// channels. Identical buffers report a nominal ceiling rather than infinity.
    public static double Psnr(List<byte> a, List<byte> b, int pixels, int channels)
    {
        double sse = 0.0;
        for (int i = 0; i < pixels; i++)
        {
            for (int c = 0; c < channels; c++)
            {
                double d = (double)a[(i * 4) + c] - b[(i * 4) + c];
                sse += d * d;
            }
        }

        if (sse <= 0.0)
        {
            return 99.0;
        }

        double mse = sse / ((double)pixels * channels);
        return 10.0 * System.Math.Log10(255.0 * 255.0 / mse);
    }

    /// BC1 or BC7 blocks back to a tightly packed RGBA8 image.
    public static List<byte> DecodeBc(List<byte> blocks, uint w, uint h, TextureFormat format)
    {
        bc7encc_init();
        List<byte> outPixels = [];
        CollectionsMarshal.SetCount(outPixels, (int)w * (int)h * 4);
        Span<byte> pixels = CollectionsMarshal.AsSpan(outPixels);

        uint blocksX = (w + 3) / 4;
        uint blocksY = (h + 3) / 4;
        int blockBytes = (format == TextureFormat.BC1RGBAUnorm) ? 8 : 16;

        Span<byte> tile = stackalloc byte[64];
        Span<byte> source = CollectionsMarshal.AsSpan(blocks);
        for (uint gy = 0; gy < blocksY; gy++)
        {
            for (uint gx = 0; gx < blocksX; gx++)
            {
                int at = (int)(((gy * blocksX) + gx)) * blockBytes;
                fixed (byte* block = &source[at])
                fixed (byte* decoded = tile)
                {
                    if (format == TextureFormat.BC1RGBAUnorm)
                    {
                        _ = bc7encc_unpack_bc1(block, decoded, 1);
                    }
                    else
                    {
                        _ = bc7encc_unpack_bc7(block, decoded);
                    }
                }

                for (uint py = 0; py < 4; py++)
                {
                    uint sy = (gy * 4) + py;
                    if (sy >= h)
                    {
                        break;
                    }

                    for (uint px = 0; px < 4; px++)
                    {
                        uint sx = (gx * 4) + px;
                        if (sx >= w)
                        {
                            break;
                        }

                        int d = (int)(((sy * w) + sx) * 4);
                        int s = (int)(((py * 4) + px) * 4);
                        pixels[d + 0] = tile[s + 0];
                        pixels[d + 1] = tile[s + 1];
                        pixels[d + 2] = tile[s + 2];
                        pixels[d + 3] = tile[s + 3];
                    }
                }
            }
        }

        return outPixels;
    }

    /// ASTC 4x4 blocks back to RGBA8, through astcenc's own decoder. Empty on any error.
    public static List<byte> DecodeAstc(List<byte> blocks, uint w, uint h, bool srgb)
    {
        List<byte> outPixels = [];

        AstcConfig config = default;
        AstcProfile profile = srgb ? AstcProfile.LdrSrgb : AstcProfile.Ldr;
        if (astcenc_config_init(profile, 4, 4, 1, ASTCENC_PRE_MEDIUM, 0, &config)
            != AstcError.Success)
        {
            return outPixels;
        }

        void* context = null;
        if (astcenc_context_alloc(&config, 1, &context, null) != AstcError.Success)
        {
            return outPixels;
        }

        try
        {
            CollectionsMarshal.SetCount(outPixels, (int)w * (int)h * 4);
            bool ok;
            fixed (byte* destination = CollectionsMarshal.AsSpan(outPixels))
            fixed (byte* data = CollectionsMarshal.AsSpan(blocks))
            {
                void* slice = destination;
                AstcImage image = new AstcImage
                {
                    DimX = w,
                    DimY = h,
                    DimZ = 1,
                    DataType = AstcType.U8,
                    Data = &slice,
                };
                AstcSwizzle swizzle = AstcSwizzle.Identity;
                ok = astcenc_decompress_image(context, data, (nuint)blocks.Count, &image,
                    &swizzle, 0) == AstcError.Success;
            }

            if (!ok)
            {
                outPixels.Clear();
            }
        }
        finally
        {
            astcenc_context_free(context);
        }

        return outPixels;
    }

    /// BC6H unsigned blocks back to tightly packed RGB floats, three per texel rather than four,
    /// BC6H having no alpha.
    public static List<float> DecodeBc6h(List<byte> blocks, uint w, uint h)
    {
        List<float> outPixels = [];
        CollectionsMarshal.SetCount(outPixels, (int)w * (int)h * 3);
        Span<float> pixels = CollectionsMarshal.AsSpan(outPixels);

        uint blocksX = (w + 3) / 4;
        uint blocksY = (h + 3) / 4;
        int offset = 0;
        Span<float> tile = stackalloc float[16 * 3];
        Span<byte> source = CollectionsMarshal.AsSpan(blocks);
        for (uint y = 0; y < blocksY; y++)
        {
            for (uint x = 0; x < blocksX; x++)
            {
                fixed (byte* block = &source[offset])
                fixed (float* decoded = tile)
                {
                    bcdec_bc6h_float(block, decoded, 4 * 3, 0);
                }

                offset += 16;
                for (uint ty = 0; ty < 4; ty++)
                {
                    for (uint tx = 0; tx < 4; tx++)
                    {
                        uint px = (x * 4) + tx;
                        uint py = (y * 4) + ty;
                        if ((px >= w) || (py >= h))
                        {
                            continue;
                        }

                        int s = (int)(((ty * 4) + tx) * 3);
                        int d = (int)(((py * w) + px) * 3);
                        pixels[d + 0] = tile[s + 0];
                        pixels[d + 1] = tile[s + 1];
                        pixels[d + 2] = tile[s + 2];
                    }
                }
            }
        }

        return outPixels;
    }

    /// The worst RELATIVE error between an RGBA32F source and an RGB decode. Relative rather than
    /// absolute because radiance spans decades: an absolute bound would be meaningless at one end of
    /// the range and unreachable at the other.
    public static float MaxRelativeError(List<float> rgba, List<float> rgb, uint w, uint h)
    {
        float worst = 0.0f;
        for (int i = 0; i < (int)w * (int)h; i++)
        {
            for (int c = 0; c < 3; c++)
            {
                float a = rgba[(i * 4) + c];
                float b = rgb[(i * 3) + c];
                float denominator = (a > 1.0e-3f) ? a : 1.0e-3f;
                float relative = System.Math.Abs(a - b) / denominator;
                if (relative > worst)
                {
                    worst = relative;
                }
            }
        }

        return worst;
    }
}
