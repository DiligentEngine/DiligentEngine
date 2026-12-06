namespace Diligent.RHI;

/// What a format is made of, and how much room it takes.
///
/// The Beef kept these beside the enum in one file; they are their own file here, because the
/// enum's order is what they depend on and a reader who moves a member should find the range
/// checks named rather than scrolled past.
public static class TextureFormats
{
    /// The depth formats, Stencil8 excluded: it carries no depth.
    public static bool IsDepthFormat(TextureFormat f) =>
        f >= TextureFormat.Depth16Unorm && f <= TextureFormat.Depth32FloatStencil8;

    /// Any depth OR stencil format, which is the run above plus Stencil8.
    public static bool IsDepthStencil(TextureFormat f) =>
        f >= TextureFormat.Depth16Unorm && f <= TextureFormat.Stencil8;

    public static bool HasDepth(TextureFormat f) => f switch
    {
        TextureFormat.Depth16Unorm or TextureFormat.Depth24Plus
            or TextureFormat.Depth24PlusStencil8 or TextureFormat.Depth32Float
            or TextureFormat.Depth32FloatStencil8 => true,
        _ => false,
    };

    public static bool HasStencil(TextureFormat f) => f switch
    {
        TextureFormat.Depth24PlusStencil8 or TextureFormat.Depth32FloatStencil8
            or TextureFormat.Stencil8 => true,
        _ => false,
    };

    /// BC or ASTC.
    public static bool IsCompressed(TextureFormat f) =>
        f >= TextureFormat.BC1RGBAUnorm && f <= TextureFormat.ASTC8x8UnormSrgb;

    /// The sRGB variants, which decode to linear when sampled and encode back when written.
    public static bool IsSrgb(TextureFormat f) => f switch
    {
        TextureFormat.RGBA8UnormSrgb or TextureFormat.BGRA8UnormSrgb
            or TextureFormat.BC1RGBAUnormSrgb or TextureFormat.BC2RGBAUnormSrgb
            or TextureFormat.BC3RGBAUnormSrgb or TextureFormat.BC7RGBAUnormSrgb
            or TextureFormat.ASTC4x4UnormSrgb or TextureFormat.ASTC5x5UnormSrgb
            or TextureFormat.ASTC6x6UnormSrgb or TextureFormat.ASTC8x8UnormSrgb => true,
        _ => false,
    };

    /// The format's sRGB or UNORM twin (RGBA8Unorm and RGBA8UnormSrgb, the BGRA8 and BC pairs
    /// likewise): the same bytes read with or without the sRGB transfer. Undefined for a format
    /// that has none. It is the one reinterpretation every backend allows (WebGPU limits a
    /// texture's view formats to it), so it is what TextureDesc.AlternateViewFormat may name.
    public static TextureFormat SrgbTwin(TextureFormat f) => f switch
    {
        TextureFormat.RGBA8Unorm => TextureFormat.RGBA8UnormSrgb,
        TextureFormat.RGBA8UnormSrgb => TextureFormat.RGBA8Unorm,
        TextureFormat.BGRA8Unorm => TextureFormat.BGRA8UnormSrgb,
        TextureFormat.BGRA8UnormSrgb => TextureFormat.BGRA8Unorm,
        TextureFormat.BC1RGBAUnorm => TextureFormat.BC1RGBAUnormSrgb,
        TextureFormat.BC1RGBAUnormSrgb => TextureFormat.BC1RGBAUnorm,
        TextureFormat.BC2RGBAUnorm => TextureFormat.BC2RGBAUnormSrgb,
        TextureFormat.BC2RGBAUnormSrgb => TextureFormat.BC2RGBAUnorm,
        TextureFormat.BC3RGBAUnorm => TextureFormat.BC3RGBAUnormSrgb,
        TextureFormat.BC3RGBAUnormSrgb => TextureFormat.BC3RGBAUnorm,
        TextureFormat.BC7RGBAUnorm => TextureFormat.BC7RGBAUnormSrgb,
        TextureFormat.BC7RGBAUnormSrgb => TextureFormat.BC7RGBAUnorm,
        _ => TextureFormat.Undefined,
    };

    /// The floating point colour formats: they store linear values as written, and whatever shows
    /// them encodes for display.
    public static bool IsFloat(TextureFormat f) => f switch
    {
        TextureFormat.R16Float or TextureFormat.R32Float or TextureFormat.RG16Float
            or TextureFormat.RG11B10Float or TextureFormat.RG32Float
            or TextureFormat.RGBA16Float or TextureFormat.RGBA32Float => true,
        _ => false,
    };

    /// Bytes per texel of an uncompressed format; zero for a block compressed one, where a texel
    /// has no independent size and BlockBytes is the question to ask.
    ///
    /// EVERY uncompressed member is listed. The table used to omit sixteen ordinary ones, the
    /// Snorm, Uint and Sint variants of R8, RG8 and RGBA8 among them, so anything sizing an upload
    /// from one of those got zero bytes. A member missing from here is a defect, not a default.
    public static uint BytesPerPixel(TextureFormat f) => f switch
    {
        TextureFormat.R8Unorm or TextureFormat.R8Snorm or TextureFormat.R8Uint
            or TextureFormat.R8Sint or TextureFormat.Stencil8 => 1,

        TextureFormat.R16Uint or TextureFormat.R16Sint or TextureFormat.R16Float
            or TextureFormat.RG8Unorm or TextureFormat.RG8Snorm or TextureFormat.RG8Uint
            or TextureFormat.RG8Sint or TextureFormat.Depth16Unorm => 2,

        TextureFormat.R32Uint or TextureFormat.R32Sint or TextureFormat.R32Float
            or TextureFormat.RG16Uint or TextureFormat.RG16Sint or TextureFormat.RG16Float
            or TextureFormat.RGBA8Unorm or TextureFormat.RGBA8UnormSrgb
            or TextureFormat.RGBA8Snorm or TextureFormat.RGBA8Uint or TextureFormat.RGBA8Sint
            or TextureFormat.BGRA8Unorm or TextureFormat.BGRA8UnormSrgb
            or TextureFormat.RGB10A2Unorm or TextureFormat.RGB10A2Uint
            or TextureFormat.RG11B10Float or TextureFormat.RGB9E5Float

            // Depth24Plus is opaque, and four is the footprint every backend allocates.
            or TextureFormat.Depth24Plus or TextureFormat.Depth24PlusStencil8
            or TextureFormat.Depth32Float => 4,

        TextureFormat.RG32Uint or TextureFormat.RG32Sint or TextureFormat.RG32Float
            or TextureFormat.RGBA16Uint or TextureFormat.RGBA16Sint
            or TextureFormat.RGBA16Float or TextureFormat.RGBA16Unorm
            or TextureFormat.RGBA16Snorm or TextureFormat.Depth32FloatStencil8 => 8,

        TextureFormat.RGBA32Uint or TextureFormat.RGBA32Sint
            or TextureFormat.RGBA32Float => 16,

        // Block compressed: size these with BlockBytes.
        _ => 0,
    };

    /// The block footprint in texels; one for an uncompressed format. BC is always four by four;
    /// ASTC varies with the format.
    public static uint BlockWidth(TextureFormat f) => f switch
    {
        TextureFormat.ASTC5x5Unorm or TextureFormat.ASTC5x5UnormSrgb => 5,
        TextureFormat.ASTC6x6Unorm or TextureFormat.ASTC6x6UnormSrgb => 6,
        TextureFormat.ASTC8x8Unorm or TextureFormat.ASTC8x8UnormSrgb => 8,

        // Every BC block, and ASTC 4x4.
        _ => IsCompressed(f) ? 4u : 1u,
    };

    /// Every supported block is square, so this is BlockWidth. It exists as its own name so call
    /// sites read correctly and a non square block later has one place to change.
    public static uint BlockHeight(TextureFormat f) => BlockWidth(f);

    /// Bytes one compressed block occupies; zero for uncompressed. BC1 and BC4 are eight, every
    /// other BC block and every ASTC block is sixteen.
    public static uint BlockBytes(TextureFormat f) => f switch
    {
        TextureFormat.BC1RGBAUnorm or TextureFormat.BC1RGBAUnormSrgb
            or TextureFormat.BC4RUnorm or TextureFormat.BC4RSnorm => 8,
        _ => IsCompressed(f) ? 16u : 0u,
    };

    /// Bytes between consecutive block ROWS of a compressed level, which is the bytesPerRow an
    /// upload wants; zero for uncompressed. The width is rounded up to whole blocks.
    public static uint CompressedRowPitch(TextureFormat f, uint width)
    {
        if (!IsCompressed(f))
        {
            return 0;
        }

        uint blockWidth = BlockWidth(f);
        return (width + blockWidth - 1) / blockWidth * BlockBytes(f);
    }

    /// Total bytes a compressed two dimensional level occupies; zero for uncompressed.
    public static ulong CompressedLevelBytes(TextureFormat f, uint width, uint height)
    {
        if (!IsCompressed(f))
        {
            return 0;
        }

        uint blockHeight = BlockHeight(f);
        return (ulong)CompressedRowPitch(f, width) * ((height + blockHeight - 1) / blockHeight);
    }
}
