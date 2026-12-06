namespace Diligent.Image.DDS;

/// The DXGI formats a DDS may carry that the engine reads.
///
/// A legacy FourCC header maps onto the same values, DXT1 becoming BC1, DXT5 BC3, ATI2 BC5 and so
/// on, so the rest of the reader never has to know which header form it came from.
public enum DdsFormat : byte
{
    Unknown,
    R8,
    RG8,
    RGBA8,
    RGBA8Srgb,
    BGRA8,
    BGRA8Srgb,
    RGBA16F,
    RGBA32F,
    BC1,
    BC1Srgb,
    BC2,
    BC2Srgb,
    BC3,
    BC3Srgb,
    BC4,
    BC4Snorm,
    BC5,
    BC5Snorm,

    /// Unsigned half float radiance.
    BC6HUf,
    BC6HSf,
    BC7,
    BC7Srgb,
}

public static class DdsFormats
{
    public static bool IsBlockCompressed(DdsFormat format) =>
        (format >= DdsFormat.BC1) && (format <= DdsFormat.BC7Srgb);

    /// Bytes per four by four block, nought when the format is not compressed.
    public static uint BlockBytes(DdsFormat format)
    {
        switch (format)
        {
            case DdsFormat.BC1:
            case DdsFormat.BC1Srgb:
            case DdsFormat.BC4:
            case DdsFormat.BC4Snorm:
                return 8;
            default:
                return IsBlockCompressed(format) ? 16u : 0u;
        }
    }

    /// Bytes per texel, nought when the format IS compressed.
    public static uint BytesPerPixel(DdsFormat format)
    {
        switch (format)
        {
            case DdsFormat.R8:
                return 1;
            case DdsFormat.RG8:
                return 2;
            case DdsFormat.RGBA8:
            case DdsFormat.RGBA8Srgb:
            case DdsFormat.BGRA8:
            case DdsFormat.BGRA8Srgb:
                return 4;
            case DdsFormat.RGBA16F:
                return 8;
            case DdsFormat.RGBA32F:
                return 16;
            default:
                return 0;
        }
    }

    public static bool IsSrgb(DdsFormat format)
    {
        switch (format)
        {
            case DdsFormat.RGBA8Srgb:
            case DdsFormat.BGRA8Srgb:
            case DdsFormat.BC1Srgb:
            case DdsFormat.BC2Srgb:
            case DdsFormat.BC3Srgb:
            case DdsFormat.BC7Srgb:
                return true;
            default:
                return false;
        }
    }

    /// True for the float formats, BC6H and the half and float texel ones: they decode to RGBA32F
    /// and everything else to RGBA8.
    public static bool IsHdr(DdsFormat format) =>
        (format == DdsFormat.RGBA16F) || (format == DdsFormat.RGBA32F)
        || (format == DdsFormat.BC6HUf) || (format == DdsFormat.BC6HSf);

    /// The sRGB or non sRGB twin of a format where one exists, which is the same bytes under
    /// another GPU view; a format without a twin comes back unchanged.
    public static DdsFormat WithSrgb(DdsFormat format, bool srgb)
    {
        switch (format)
        {
            case DdsFormat.RGBA8:
            case DdsFormat.RGBA8Srgb:
                return srgb ? DdsFormat.RGBA8Srgb : DdsFormat.RGBA8;
            case DdsFormat.BGRA8:
            case DdsFormat.BGRA8Srgb:
                return srgb ? DdsFormat.BGRA8Srgb : DdsFormat.BGRA8;
            case DdsFormat.BC1:
            case DdsFormat.BC1Srgb:
                return srgb ? DdsFormat.BC1Srgb : DdsFormat.BC1;
            case DdsFormat.BC2:
            case DdsFormat.BC2Srgb:
                return srgb ? DdsFormat.BC2Srgb : DdsFormat.BC2;
            case DdsFormat.BC3:
            case DdsFormat.BC3Srgb:
                return srgb ? DdsFormat.BC3Srgb : DdsFormat.BC3;
            case DdsFormat.BC7:
            case DdsFormat.BC7Srgb:
                return srgb ? DdsFormat.BC7Srgb : DdsFormat.BC7;
            default:
                return format;
        }
    }

    /// The bytes one level of a given size occupies, block ceiled for a compressed format.
    public static int LevelBytes(DdsFormat format, uint width, uint height)
    {
        if (IsBlockCompressed(format))
        {
            int blocksX = ((int)width + 3) / 4;
            int blocksY = ((int)height + 3) / 4;
            return blocksX * blocksY * (int)BlockBytes(format);
        }

        return (int)width * (int)height * (int)BytesPerPixel(format);
    }
}
