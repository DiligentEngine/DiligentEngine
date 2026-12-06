namespace Diligent.RHI;

/// Pixel formats for textures and render targets.
///
/// Naming follows the WebGPU and Vulkan convention: component layout, then bit depth, then type.
/// ORDER IS LOAD BEARING: the depth and compressed predicates in TextureFormats are range checks
/// over these members, so moving one silently changes what counts as a depth format. The order
/// here is the Beef's, member for member, and a test pins the brackets.
public enum TextureFormat : uint
{
    Undefined = 0,

    // 8 bit per channel.
    R8Unorm,
    R8Snorm,
    R8Uint,
    R8Sint,

    // 16 bit per channel.
    R16Uint,
    R16Sint,
    R16Float,
    RG8Unorm,
    RG8Snorm,
    RG8Uint,
    RG8Sint,

    // 32 bit per channel.
    R32Uint,
    R32Sint,
    R32Float,
    RG16Uint,
    RG16Sint,
    RG16Float,
    RGBA8Unorm,
    RGBA8UnormSrgb,
    RGBA8Snorm,
    RGBA8Uint,
    RGBA8Sint,
    BGRA8Unorm,
    BGRA8UnormSrgb,
    RGB10A2Unorm,
    RGB10A2Uint,
    RG11B10Float,
    RGB9E5Float,

    // 64 bit per channel.
    RG32Uint,
    RG32Sint,
    RG32Float,
    RGBA16Uint,
    RGBA16Sint,
    RGBA16Float,
    RGBA16Unorm,
    RGBA16Snorm,

    // 128 bit per channel.
    RGBA32Uint,
    RGBA32Sint,
    RGBA32Float,

    // Depth and stencil. The depth predicates bracket this run.
    Depth16Unorm,
    Depth24Plus,
    Depth24PlusStencil8,
    Depth32Float,
    Depth32FloatStencil8,
    Stencil8,

    // BC compressed. IsCompressed brackets from here to the last ASTC member.
    BC1RGBAUnorm,
    BC1RGBAUnormSrgb,
    BC2RGBAUnorm,
    BC2RGBAUnormSrgb,
    BC3RGBAUnorm,
    BC3RGBAUnormSrgb,
    BC4RUnorm,
    BC4RSnorm,
    BC5RGUnorm,
    BC5RGSnorm,
    BC6HRGBUfloat,
    BC6HRGBFloat,
    BC7RGBAUnorm,
    BC7RGBAUnormSrgb,

    // ASTC compressed.
    ASTC4x4Unorm,
    ASTC4x4UnormSrgb,
    ASTC5x5Unorm,
    ASTC5x5UnormSrgb,
    ASTC6x6Unorm,
    ASTC6x6UnormSrgb,
    ASTC8x8Unorm,
    ASTC8x8UnormSrgb,
}
