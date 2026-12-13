using System;

namespace Terrain;

/// The pixel work the palette cook needs: a resize onto the common slice size, and the halving
/// that builds each slice's mip chain.
public static class TerrainImageOps
{
    /// Bilinearly resizes an RGBA8 image onto the destination extent.
    public static void ResizeRgba8Bilinear(ReadOnlySpan<byte> source, uint sourceWidth,
        uint sourceHeight, Span<byte> destination, uint destinationWidth,
        uint destinationHeight)
    {
        if (source.IsEmpty || (sourceWidth == 0) || (sourceHeight == 0)
            || (destinationWidth == 0) || (destinationHeight == 0))
        {
            return;
        }

        for (uint y = 0; y < destinationHeight; y++)
        {
            float v = (destinationHeight > 1)
                ? (float)y / (destinationHeight - 1) * (sourceHeight - 1)
                : 0.0f;
            uint y0 = (uint)v;
            uint y1 = System.Math.Min(y0 + 1, sourceHeight - 1);
            float fy = v - y0;

            for (uint x = 0; x < destinationWidth; x++)
            {
                float u = (destinationWidth > 1)
                    ? (float)x / (destinationWidth - 1) * (sourceWidth - 1)
                    : 0.0f;
                uint x0 = (uint)u;
                uint x1 = System.Math.Min(x0 + 1, sourceWidth - 1);
                float fx = u - x0;

                for (int c = 0; c < 4; c++)
                {
                    float p00 = source[(int)(((y0 * sourceWidth) + x0) * 4) + c];
                    float p01 = source[(int)(((y0 * sourceWidth) + x1) * 4) + c];
                    float p10 = source[(int)(((y1 * sourceWidth) + x0) * 4) + c];
                    float p11 = source[(int)(((y1 * sourceWidth) + x1) * 4) + c];
                    float top = p00 + ((p01 - p00) * fx);
                    float bottom = p10 + ((p11 - p10) * fx);
                    destination[(int)(((y * destinationWidth) + x) * 4) + c] =
                        (byte)(top + ((bottom - top) * fy) + 0.5f);
                }
            }
        }
    }

    /// Halves a LINEAR level by a plain box filter, which is what a normal map, an occlusion
    /// and roughness map, a height map and a coverage mask all want.
    public static uint BoxHalveRgba8(ReadOnlySpan<byte> source, uint dimension,
        Span<byte> destination)
    {
        uint half = (dimension > 1) ? (dimension / 2) : 1;
        for (uint y = 0; y < half; y++)
        {
            uint sy0 = System.Math.Min(y * 2, dimension - 1);
            uint sy1 = System.Math.Min((y * 2) + 1, dimension - 1);
            for (uint x = 0; x < half; x++)
            {
                uint sx0 = System.Math.Min(x * 2, dimension - 1);
                uint sx1 = System.Math.Min((x * 2) + 1, dimension - 1);
                for (int c = 0; c < 4; c++)
                {
                    uint sum = (uint)source[(int)(((sy0 * dimension) + sx0) * 4) + c]
                        + source[(int)(((sy0 * dimension) + sx1) * 4) + c]
                        + source[(int)(((sy1 * dimension) + sx0) * 4) + c]
                        + source[(int)(((sy1 * dimension) + sx1) * 4) + c];
                    destination[(int)(((y * half) + x) * 4) + c] = (byte)((sum + 2) / 4);
                }
            }
        }

        return half;
    }

    /// Halves an sRGB ENCODED level, averaging the colour channels in LINEAR space.
    ///
    /// Averaging the stored bytes directly darkens every level: a half black, half white
    /// checker has to average to about 188, not 128. Alpha is linear already and averages as
    /// it stands. Only the albedo array needs this; the rest are linear data.
    public static uint BoxHalveRgba8SrgbAware(ReadOnlySpan<byte> source, uint dimension,
        Span<byte> destination)
    {
        uint half = (dimension > 1) ? (dimension / 2) : 1;
        for (uint y = 0; y < half; y++)
        {
            uint sy0 = System.Math.Min(y * 2, dimension - 1);
            uint sy1 = System.Math.Min((y * 2) + 1, dimension - 1);
            for (uint x = 0; x < half; x++)
            {
                uint sx0 = System.Math.Min(x * 2, dimension - 1);
                uint sx1 = System.Math.Min((x * 2) + 1, dimension - 1);
                uint[] at =
                [
                    ((sy0 * dimension) + sx0) * 4,
                    ((sy0 * dimension) + sx1) * 4,
                    ((sy1 * dimension) + sx0) * 4,
                    ((sy1 * dimension) + sx1) * 4,
                ];

                for (int c = 0; c < 3; c++)
                {
                    float average = (SrgbToLinear(source[(int)at[0] + c])
                        + SrgbToLinear(source[(int)at[1] + c])
                        + SrgbToLinear(source[(int)at[2] + c])
                        + SrgbToLinear(source[(int)at[3] + c])) * 0.25f;
                    destination[(int)(((y * half) + x) * 4) + c] = LinearToSrgb(average);
                }

                uint alpha = (uint)source[(int)at[0] + 3] + source[(int)at[1] + 3]
                    + source[(int)at[2] + 3] + source[(int)at[3] + 3];
                destination[(int)(((y * half) + x) * 4) + 3] = (byte)((alpha + 2) / 4);
            }
        }

        return half;
    }

    private static float SrgbToLinear(byte value)
    {
        float c = value / 255.0f;
        return (c <= 0.04045f)
            ? (c / 12.92f)
            : System.MathF.Pow((c + 0.055f) / 1.055f, 2.4f);
    }

    private static byte LinearToSrgb(float value)
    {
        float encoded = (value <= 0.0031308f)
            ? (value * 12.92f)
            : ((1.055f * System.MathF.Pow(value, 1.0f / 2.4f)) - 0.055f);
        return (byte)System.Math.Clamp((encoded * 255.0f) + 0.5f, 0.0f, 255.0f);
    }
}
