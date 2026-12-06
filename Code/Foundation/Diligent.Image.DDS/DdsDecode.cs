using System;
using Diligent.Core;
using Diligent.Imaging;
using static Bcdec.Bcdec;

namespace Diligent.Image.DDS;

/// Decoding one DDS level to an Image: the block formats through bcdec, the uncompressed texels by
/// swizzle.
///
/// The SIGNED block formats, BC4S and BC5S, go through bcdec's float entry points, which the
/// vendored archive carries because it is built with BCDEC_BC4BC5_PRECISE: the byte entry points
/// fold a signed block's minus one through one into nought through 255 on bcdec's own terms rather
/// than this module's, and a normal map read through the wrong one is subtly wrong rather than
/// obviously so.
public static unsafe class DdsDecode
{
    /// A block decoder, filling a sixteen texel RGBA tile from one four by four block.
    private delegate void DecodeBlock(byte* block, byte* tile);

    /// Decodes one level of one layer to an Image.
    ///
    /// RGBA8 for the low dynamic range formats, with a single channel replicated to RGB and a two
    /// channel one given a reconstructed Z so it reads as a whole normal map, and RGBA32F for the
    /// float ones. The colour space follows the format.
    public static Result DecodeLevel(DdsImage dds, uint layer, uint level, Imaging.Image outImage)
    {
        ArgumentNullException.ThrowIfNull(dds);
        ArgumentNullException.ThrowIfNull(outImage);

        if ((layer >= dds.ArrayLayers) || (level >= dds.MipLevels))
        {
            return ErrorCode.OutOfRange;
        }

        Span<byte> source = dds.Level(layer, level);
        uint width = dds.LevelWidth(level);
        uint height = dds.LevelHeight(level);
        if (source.IsEmpty)
        {
            return ErrorCode.InvalidArgument;
        }

        int texels = (int)width * (int)height;

        fixed (byte* sourceAt = source)
        {
            if (DdsFormats.IsHdr(dds.Format))
            {
                return DecodeHdr(dds, width, height, texels, sourceAt, outImage);
            }

            return DecodeLdr(dds, width, height, texels, sourceAt, outImage);
        }
    }

    private static float HalfToFloat(ushort h)
    {
        uint sign = ((uint)h & 0x8000) << 16;
        uint exponent = ((uint)h >> 10) & 0x1F;
        uint mantissa = (uint)h & 0x3FF;
        uint bits;
        if (exponent == 0)
        {
            if (mantissa == 0)
            {
                // A signed zero.
                bits = sign;
            }
            else
            {
                // Subnormal, so normalise it.
                exponent = 127 - 15 + 1;
                while ((mantissa & 0x400) == 0)
                {
                    mantissa <<= 1;
                    exponent--;
                }

                mantissa &= 0x3FF;
                bits = sign | (exponent << 23) | (mantissa << 13);
            }
        }
        else if (exponent == 0x1F)
        {
            // Infinity or not a number.
            bits = sign | 0x7F800000 | (mantissa << 13);
        }
        else
        {
            bits = sign | ((exponent + 127 - 15) << 23) | (mantissa << 13);
        }

        return BitConverter.UInt32BitsToSingle(bits);
    }

    private static byte UnitToByte(float value)
    {
        float v = Core.Math.Clamp(value, 0.0f, 1.0f);
        return (byte)((v * 255.0f) + 0.5f);
    }

    /// Minus one through one onto nought through 255.
    private static byte SignedToByte(float value) => UnitToByte((value * 0.5f) + 0.5f);

    /// A two channel tangent space normal's Z, so a decoded image is a WHOLE normal map.
    private static byte ReconstructZ(byte r, byte g)
    {
        float x = ((r / 255.0f) * 2.0f) - 1.0f;
        float y = ((g / 255.0f) * 2.0f) - 1.0f;
        float zz = 1.0f - (x * x) - (y * y);
        float z = (zz > 0.0f) ? float.Sqrt(zz) : 0.0f;
        return SignedToByte(z);
    }

    private static ImageColorSpace ColorSpaceFor(DdsImage dds)
    {
        if (DdsFormats.IsSrgb(dds.Format))
        {
            return ImageColorSpace.Srgb;
        }

        if (dds.ColorSpaceKnown)
        {
            return ImageColorSpace.Linear;
        }

        // A legacy header names no colour space: a COLOUR format is sRGB by the authoring norm,
        // and a data format linear.
        switch (dds.Format)
        {
            case DdsFormat.RGBA8:
            case DdsFormat.BGRA8:
            case DdsFormat.BC1:
            case DdsFormat.BC2:
            case DdsFormat.BC3:
            case DdsFormat.BC7:
                return ImageColorSpace.Srgb;
            default:
                return ImageColorSpace.Linear;
        }
    }

    /// Decodes every four by four block, filling a sixteen texel RGBA tile, and copies the in
    /// bounds texels of each tile into the destination.
    private static void DecodeBlocks(byte* source, uint blockBytes, uint width, uint height,
        byte* destination, DecodeBlock decodeBlock)
    {
        uint blocksX = (width + 3) / 4;
        uint blocksY = (height + 3) / 4;
        byte* tile = stackalloc byte[4 * 4 * 4];
        for (uint by = 0; by < blocksY; by++)
        {
            for (uint bx = 0; bx < blocksX; bx++)
            {
                decodeBlock(source + (((((int)by * (int)blocksX) + (int)bx)) * (int)blockBytes),
                    tile);
                for (uint y = 0; y < 4; y++)
                {
                    uint py = (by * 4) + y;
                    if (py >= height)
                    {
                        break;
                    }

                    for (uint x = 0; x < 4; x++)
                    {
                        uint px = (bx * 4) + x;
                        if (px >= width)
                        {
                            break;
                        }

                        Buffer.MemoryCopy(tile + ((((int)y * 4) + (int)x) * 4),
                            destination + (((((int)py * (int)width) + (int)px)) * 4), 4, 4);
                    }
                }
            }
        }
    }

    private static Result DecodeHdr(DdsImage dds, uint width, uint height, int texels,
        byte* source, Imaging.Image outImage)
    {
        outImage.ReplaceData(width, height, PixelFormat.RGBA32F, default);
        fixed (byte* pixels = outImage.PixelData)
        {
            float* destination = (float*)pixels;
            switch (dds.Format)
            {
                case DdsFormat.RGBA32F:
                    Buffer.MemoryCopy(source, destination, texels * 16, texels * 16);
                    break;

                case DdsFormat.RGBA16F:
                    ushort* halves = (ushort*)source;
                    for (int i = 0; i < texels * 4; i++)
                    {
                        destination[i] = HalfToFloat(halves[i]);
                    }

                    break;

                case DdsFormat.BC6HUf:
                case DdsFormat.BC6HSf:
                    int isSigned = (dds.Format == DdsFormat.BC6HSf) ? 1 : 0;
                    uint blocksX = (width + 3) / 4;
                    uint blocksY = (height + 3) / 4;
                    float* tile = stackalloc float[4 * 4 * 3];
                    for (uint by = 0; by < blocksY; by++)
                    {
                        for (uint bx = 0; bx < blocksX; bx++)
                        {
                            bcdec_bc6h_float(
                                source + (((((int)by * (int)blocksX) + (int)bx)) * 16),
                                tile, 4 * 3, isSigned);
                            for (uint y = 0; y < 4; y++)
                            {
                                if (((by * 4) + y) >= height)
                                {
                                    break;
                                }

                                for (uint x = 0; x < 4; x++)
                                {
                                    if (((bx * 4) + x) >= width)
                                    {
                                        break;
                                    }

                                    float* p = destination
                                        + ((((int)((by * 4) + y) * (int)width)
                                            + (int)((bx * 4) + x)) * 4);
                                    p[0] = tile[((((int)y * 4) + (int)x) * 3) + 0];
                                    p[1] = tile[((((int)y * 4) + (int)x) * 3) + 1];
                                    p[2] = tile[((((int)y * 4) + (int)x) * 3) + 2];
                                    p[3] = 1.0f;
                                }
                            }
                        }
                    }

                    break;

                default:
                    return ErrorCode.NotSupported;
            }
        }

        outImage.SetColorSpace(ImageColorSpace.Linear);
        return Result.Ok;
    }

    private static Result DecodeLdr(DdsImage dds, uint width, uint height, int texels,
        byte* source, Imaging.Image outImage)
    {
        outImage.ReplaceData(width, height, PixelFormat.RGBA8, default);
        fixed (byte* destination = outImage.PixelData)
        {
            switch (dds.Format)
            {
                case DdsFormat.RGBA8:
                case DdsFormat.RGBA8Srgb:
                    Buffer.MemoryCopy(source, destination, texels * 4, texels * 4);
                    break;

                case DdsFormat.BGRA8:
                case DdsFormat.BGRA8Srgb:
                    for (int i = 0; i < texels; i++)
                    {
                        destination[(i * 4) + 0] = source[(i * 4) + 2];
                        destination[(i * 4) + 1] = source[(i * 4) + 1];
                        destination[(i * 4) + 2] = source[(i * 4) + 0];
                        destination[(i * 4) + 3] = source[(i * 4) + 3];
                    }

                    break;

                case DdsFormat.R8:
                    for (int i = 0; i < texels; i++)
                    {
                        destination[(i * 4) + 0] = source[i];
                        destination[(i * 4) + 1] = source[i];
                        destination[(i * 4) + 2] = source[i];
                        destination[(i * 4) + 3] = 255;
                    }

                    break;

                case DdsFormat.RG8:
                    for (int i = 0; i < texels; i++)
                    {
                        destination[(i * 4) + 0] = source[(i * 2) + 0];
                        destination[(i * 4) + 1] = source[(i * 2) + 1];
                        destination[(i * 4) + 2] =
                            ReconstructZ(source[(i * 2) + 0], source[(i * 2) + 1]);
                        destination[(i * 4) + 3] = 255;
                    }

                    break;

                case DdsFormat.BC1:
                case DdsFormat.BC1Srgb:
                    DecodeBlocks(source, 8, width, height, destination,
                        (block, tile) => bcdec_bc1(block, tile, 4 * 4));
                    break;

                case DdsFormat.BC2:
                case DdsFormat.BC2Srgb:
                    DecodeBlocks(source, 16, width, height, destination,
                        (block, tile) => bcdec_bc2(block, tile, 4 * 4));
                    break;

                case DdsFormat.BC3:
                case DdsFormat.BC3Srgb:
                    DecodeBlocks(source, 16, width, height, destination,
                        (block, tile) => bcdec_bc3(block, tile, 4 * 4));
                    break;

                case DdsFormat.BC7:
                case DdsFormat.BC7Srgb:
                    DecodeBlocks(source, 16, width, height, destination,
                        (block, tile) => bcdec_bc7(block, tile, 4 * 4));
                    break;

                case DdsFormat.BC4:
                case DdsFormat.BC4Snorm:
                {
                    bool isSigned = dds.Format == DdsFormat.BC4Snorm;
                    DecodeBlocks(source, 8, width, height, destination, (block, tile) =>
                    {
                        byte* values = stackalloc byte[16];
                        if (isSigned)
                        {
                            float* signedValues = stackalloc float[16];
                            bcdec_bc4_float(block, signedValues, 4, 1);
                            for (int i = 0; i < 16; i++)
                            {
                                values[i] = SignedToByte(signedValues[i]);
                            }
                        }
                        else
                        {
                            bcdec_bc4(block, values, 4, 0);
                        }

                        for (int i = 0; i < 16; i++)
                        {
                            tile[(i * 4) + 0] = values[i];
                            tile[(i * 4) + 1] = values[i];
                            tile[(i * 4) + 2] = values[i];
                            tile[(i * 4) + 3] = 255;
                        }
                    });

                    break;
                }

                case DdsFormat.BC5:
                case DdsFormat.BC5Snorm:
                {
                    bool isSigned = dds.Format == DdsFormat.BC5Snorm;
                    DecodeBlocks(source, 16, width, height, destination, (block, tile) =>
                    {
                        byte* pairs = stackalloc byte[32];
                        if (isSigned)
                        {
                            float* signedPairs = stackalloc float[32];
                            bcdec_bc5_float(block, signedPairs, 4 * 2, 1);
                            for (int i = 0; i < 32; i++)
                            {
                                pairs[i] = SignedToByte(signedPairs[i]);
                            }
                        }
                        else
                        {
                            bcdec_bc5(block, pairs, 4 * 2, 0);
                        }

                        for (int i = 0; i < 16; i++)
                        {
                            tile[(i * 4) + 0] = pairs[(i * 2) + 0];
                            tile[(i * 4) + 1] = pairs[(i * 2) + 1];
                            tile[(i * 4) + 2] =
                                ReconstructZ(pairs[(i * 2) + 0], pairs[(i * 2) + 1]);
                            tile[(i * 4) + 3] = 255;
                        }
                    });

                    break;
                }

                default:
                    return ErrorCode.NotSupported;
            }
        }

        outImage.SetColorSpace(ColorSpaceFor(dds));
        return Result.Ok;
    }
}
