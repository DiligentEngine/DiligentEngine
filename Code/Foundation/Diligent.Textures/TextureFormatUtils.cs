using System;
using Diligent.Imaging;
using Diligent.RHI;

namespace Diligent.Textures;

/// The bridge between how an image stores its pixels and how the GPU reads them.
public static class TextureFormatUtils
{
    /// A CPU pixel format plus the colour space its data is in, to the GPU format that reads it
    /// correctly.
    ///
    /// The colour space is a PARAMETER rather than read off the image, because it is an authoring
    /// decision and not something a loader can know: the same eight bit RGBA bytes are a
    /// photograph in one asset and a normal map in the next, and picking the sRGB format for the
    /// second corrupts the vectors rather than merely shifting the look.
    public static TextureFormat Convert(PixelFormat format, ImageColorSpace colorSpace)
    {
        // Only the eight bit colour formats have an sRGB variant, so only they can take the
        // hardware decode. Everything else falls through to its linear mapping.
        if (colorSpace == ImageColorSpace.Srgb)
        {
            switch (format)
            {
                case PixelFormat.RGB8:
                case PixelFormat.RGBA8:
                    return TextureFormat.RGBA8UnormSrgb;

                case PixelFormat.BGR8:
                case PixelFormat.BGRA8:
                    return TextureFormat.BGRA8UnormSrgb;

                default:
                    break;
            }
        }

        // The throwing arm is where Beef's exhaustive switch over an enum was: it had no default,
        // so a new pixel format failed to compile here rather than silently becoming RGBA8. C#
        // cannot refuse at compile time, so a sweep over Enum.GetValues in the suite stands in
        // for that and this arm names what was missed.
        return format switch
        {
            PixelFormat.R8 => TextureFormat.R8Unorm,
            PixelFormat.RG8 => TextureFormat.RG8Unorm,

            // Three channels map to four: no GPU stores a three channel texture, so the upload
            // widens and the unused channel costs a quarter of the memory.
            PixelFormat.RGB8 or PixelFormat.RGBA8 => TextureFormat.RGBA8Unorm,
            PixelFormat.BGR8 or PixelFormat.BGRA8 => TextureFormat.BGRA8Unorm,
            PixelFormat.R16F => TextureFormat.R16Float,
            PixelFormat.RG16F => TextureFormat.RG16Float,
            PixelFormat.RGB16F or PixelFormat.RGBA16F => TextureFormat.RGBA16Float,
            PixelFormat.R32F => TextureFormat.R32Float,
            PixelFormat.RG32F => TextureFormat.RG32Float,
            PixelFormat.RGB32F or PixelFormat.RGBA32F => TextureFormat.RGBA32Float,

            // R16, the heightmap format, in the two byte unsigned container: a heightfield reads
            // the samples CPU side, and one that reaches the GPU must not be uploaded as RGBA8, a
            // four byte texel over two byte data.
            PixelFormat.R16 => TextureFormat.R16Uint,
            _ => throw new ArgumentOutOfRangeException(nameof(format), format,
                "no GPU format is mapped for this pixel format"),
        };
    }
}
