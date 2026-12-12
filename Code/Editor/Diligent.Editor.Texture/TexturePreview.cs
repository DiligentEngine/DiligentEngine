using System;
using System.Runtime.InteropServices;
using Diligent.Imaging;

namespace Diligent.Editor.Texture;

/// A decoded source as the picture shows it, RGBA8: an RGBA8 image copied, an HDR one clamped to
/// eight bits (a faithful preview would need an exposure, which the page does not have), another
/// format converted. Null for an empty image.
public static class TexturePreview
{
    public static Imaging.Image? From(Imaging.Image source)
    {
        ArgumentNullException.ThrowIfNull(source);

        uint w = source.Width;
        uint h = source.Height;
        if ((w == 0) || (h == 0))
        {
            return null;
        }

        if (source.Format == PixelFormat.RGBA8)
        {
            return new Imaging.Image(w, h, PixelFormat.RGBA8, source.PixelData);
        }

        if (source.Format == PixelFormat.RGBA32F)
        {
            ReadOnlySpan<byte> raw = source.PixelData;
            int texels = (int)w * (int)h * 4;
            if (raw.Length < texels * sizeof(float))
            {
                return null;
            }

            ReadOnlySpan<float> input = MemoryMarshal.Cast<byte, float>(raw);
            Imaging.Image output = new Imaging.Image(w, h, PixelFormat.RGBA8);
            Span<byte> bytes = output.PixelData;
            for (int i = 0; i < texels; i++)
            {
                float c = System.Math.Clamp(input[i], 0.0f, 1.0f);
                bytes[i] = (byte)System.Math.Min((int)((c * 255.0f) + 0.5f), 255);
            }

            return output;
        }

        return source.ConvertFormat(PixelFormat.RGBA8);
    }
}
