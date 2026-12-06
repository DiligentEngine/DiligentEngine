using Evergine.Bindings.Vulkan;

namespace Diligent.RHI.Vulkan;

/// Turning RHI enumerations into their Vulkan counterparts.
///
/// One place for every mapping, so a format or a blend factor is translated the same way
/// wherever it is needed and a gap is a single missing case rather than a scattered one.
///
/// Beef's switches over an enumeration needed no default arm, being exhaustive over the
/// declared values. A C# switch expression must answer for a value outside the enumeration too
/// (CS8509), so each one here ends in a `_` arm, and what it answers is Raptor's own fallback
/// rather than a guess: Raptor writes the same switches with a `return` after them.
public static class VulkanConversions
{
    // Whether the device actually has the packed 24 bit depth formats. Probed once at
    // device creation, because AMD has no X8_D24 and some drivers no D24_S8: the depth
    // mappings below fall back to the 32 bit float forms rather than failing to create.
    private static bool s_depth24S8Supported = true;
    private static bool s_depth24Supported = true;

    /// Called by the device once it has read the physical device's format properties.
    public static void SetDepthFormatSupport(bool depth24S8, bool depth24)
    {
        s_depth24S8Supported = depth24S8;
        s_depth24Supported = depth24;
    }

    public static VkFormat ToVkFormat(TextureFormat f) => f switch
    {
        TextureFormat.Undefined => VkFormat.VK_FORMAT_UNDEFINED,
        TextureFormat.R8Unorm => VkFormat.VK_FORMAT_R8_UNORM,
        TextureFormat.R8Snorm => VkFormat.VK_FORMAT_R8_SNORM,
        TextureFormat.R8Uint => VkFormat.VK_FORMAT_R8_UINT,
        TextureFormat.R8Sint => VkFormat.VK_FORMAT_R8_SINT,
        TextureFormat.R16Uint => VkFormat.VK_FORMAT_R16_UINT,
        TextureFormat.R16Sint => VkFormat.VK_FORMAT_R16_SINT,
        TextureFormat.R16Float => VkFormat.VK_FORMAT_R16_SFLOAT,
        TextureFormat.RG8Unorm => VkFormat.VK_FORMAT_R8G8_UNORM,
        TextureFormat.RG8Snorm => VkFormat.VK_FORMAT_R8G8_SNORM,
        TextureFormat.RG8Uint => VkFormat.VK_FORMAT_R8G8_UINT,
        TextureFormat.RG8Sint => VkFormat.VK_FORMAT_R8G8_SINT,
        TextureFormat.R32Uint => VkFormat.VK_FORMAT_R32_UINT,
        TextureFormat.R32Sint => VkFormat.VK_FORMAT_R32_SINT,
        TextureFormat.R32Float => VkFormat.VK_FORMAT_R32_SFLOAT,
        TextureFormat.RG16Uint => VkFormat.VK_FORMAT_R16G16_UINT,
        TextureFormat.RG16Sint => VkFormat.VK_FORMAT_R16G16_SINT,
        TextureFormat.RG16Float => VkFormat.VK_FORMAT_R16G16_SFLOAT,
        TextureFormat.RGBA8Unorm => VkFormat.VK_FORMAT_R8G8B8A8_UNORM,
        TextureFormat.RGBA8UnormSrgb => VkFormat.VK_FORMAT_R8G8B8A8_SRGB,
        TextureFormat.RGBA8Snorm => VkFormat.VK_FORMAT_R8G8B8A8_SNORM,
        TextureFormat.RGBA8Uint => VkFormat.VK_FORMAT_R8G8B8A8_UINT,
        TextureFormat.RGBA8Sint => VkFormat.VK_FORMAT_R8G8B8A8_SINT,
        TextureFormat.BGRA8Unorm => VkFormat.VK_FORMAT_B8G8R8A8_UNORM,
        TextureFormat.BGRA8UnormSrgb => VkFormat.VK_FORMAT_B8G8R8A8_SRGB,
        TextureFormat.RGB10A2Unorm => VkFormat.VK_FORMAT_A2B10G10R10_UNORM_PACK32,
        TextureFormat.RGB10A2Uint => VkFormat.VK_FORMAT_A2B10G10R10_UINT_PACK32,
        TextureFormat.RG11B10Float => VkFormat.VK_FORMAT_B10G11R11_UFLOAT_PACK32,
        TextureFormat.RGB9E5Float => VkFormat.VK_FORMAT_E5B9G9R9_UFLOAT_PACK32,
        TextureFormat.RG32Uint => VkFormat.VK_FORMAT_R32G32_UINT,
        TextureFormat.RG32Sint => VkFormat.VK_FORMAT_R32G32_SINT,
        TextureFormat.RG32Float => VkFormat.VK_FORMAT_R32G32_SFLOAT,
        TextureFormat.RGBA16Uint => VkFormat.VK_FORMAT_R16G16B16A16_UINT,
        TextureFormat.RGBA16Sint => VkFormat.VK_FORMAT_R16G16B16A16_SINT,
        TextureFormat.RGBA16Float => VkFormat.VK_FORMAT_R16G16B16A16_SFLOAT,
        TextureFormat.RGBA16Unorm => VkFormat.VK_FORMAT_R16G16B16A16_UNORM,
        TextureFormat.RGBA16Snorm => VkFormat.VK_FORMAT_R16G16B16A16_SNORM,
        TextureFormat.RGBA32Uint => VkFormat.VK_FORMAT_R32G32B32A32_UINT,
        TextureFormat.RGBA32Sint => VkFormat.VK_FORMAT_R32G32B32A32_SINT,
        TextureFormat.RGBA32Float => VkFormat.VK_FORMAT_R32G32B32A32_SFLOAT,
        TextureFormat.Depth16Unorm => VkFormat.VK_FORMAT_D16_UNORM,
        TextureFormat.Depth24Plus => s_depth24Supported
            ? VkFormat.VK_FORMAT_X8_D24_UNORM_PACK32
            : VkFormat.VK_FORMAT_D32_SFLOAT,
        TextureFormat.Depth24PlusStencil8 => s_depth24S8Supported
            ? VkFormat.VK_FORMAT_D24_UNORM_S8_UINT
            : VkFormat.VK_FORMAT_D32_SFLOAT_S8_UINT,
        TextureFormat.Depth32Float => VkFormat.VK_FORMAT_D32_SFLOAT,
        TextureFormat.Depth32FloatStencil8 => VkFormat.VK_FORMAT_D32_SFLOAT_S8_UINT,
        TextureFormat.Stencil8 => VkFormat.VK_FORMAT_S8_UINT,
        TextureFormat.BC1RGBAUnorm => VkFormat.VK_FORMAT_BC1_RGBA_UNORM_BLOCK,
        TextureFormat.BC1RGBAUnormSrgb => VkFormat.VK_FORMAT_BC1_RGBA_SRGB_BLOCK,
        TextureFormat.BC2RGBAUnorm => VkFormat.VK_FORMAT_BC2_UNORM_BLOCK,
        TextureFormat.BC2RGBAUnormSrgb => VkFormat.VK_FORMAT_BC2_SRGB_BLOCK,
        TextureFormat.BC3RGBAUnorm => VkFormat.VK_FORMAT_BC3_UNORM_BLOCK,
        TextureFormat.BC3RGBAUnormSrgb => VkFormat.VK_FORMAT_BC3_SRGB_BLOCK,
        TextureFormat.BC4RUnorm => VkFormat.VK_FORMAT_BC4_UNORM_BLOCK,
        TextureFormat.BC4RSnorm => VkFormat.VK_FORMAT_BC4_SNORM_BLOCK,
        TextureFormat.BC5RGUnorm => VkFormat.VK_FORMAT_BC5_UNORM_BLOCK,
        TextureFormat.BC5RGSnorm => VkFormat.VK_FORMAT_BC5_SNORM_BLOCK,
        TextureFormat.BC6HRGBUfloat => VkFormat.VK_FORMAT_BC6H_UFLOAT_BLOCK,
        TextureFormat.BC6HRGBFloat => VkFormat.VK_FORMAT_BC6H_SFLOAT_BLOCK,
        TextureFormat.BC7RGBAUnorm => VkFormat.VK_FORMAT_BC7_UNORM_BLOCK,
        TextureFormat.BC7RGBAUnormSrgb => VkFormat.VK_FORMAT_BC7_SRGB_BLOCK,
        TextureFormat.ASTC4x4Unorm => VkFormat.VK_FORMAT_ASTC_4x4_UNORM_BLOCK,
        TextureFormat.ASTC4x4UnormSrgb => VkFormat.VK_FORMAT_ASTC_4x4_SRGB_BLOCK,
        TextureFormat.ASTC5x5Unorm => VkFormat.VK_FORMAT_ASTC_5x5_UNORM_BLOCK,
        TextureFormat.ASTC5x5UnormSrgb => VkFormat.VK_FORMAT_ASTC_5x5_SRGB_BLOCK,
        TextureFormat.ASTC6x6Unorm => VkFormat.VK_FORMAT_ASTC_6x6_UNORM_BLOCK,
        TextureFormat.ASTC6x6UnormSrgb => VkFormat.VK_FORMAT_ASTC_6x6_SRGB_BLOCK,
        TextureFormat.ASTC8x8Unorm => VkFormat.VK_FORMAT_ASTC_8x8_UNORM_BLOCK,
        TextureFormat.ASTC8x8UnormSrgb => VkFormat.VK_FORMAT_ASTC_8x8_SRGB_BLOCK,
        _ => VkFormat.VK_FORMAT_UNDEFINED,
    };

    public static VkFormat ToVkVertexFormat(VertexFormat f) => f switch
    {
        VertexFormat.Uint8x2 => VkFormat.VK_FORMAT_R8G8_UINT,
        VertexFormat.Uint8x4 => VkFormat.VK_FORMAT_R8G8B8A8_UINT,
        VertexFormat.Sint8x2 => VkFormat.VK_FORMAT_R8G8_SINT,
        VertexFormat.Sint8x4 => VkFormat.VK_FORMAT_R8G8B8A8_SINT,
        VertexFormat.Unorm8x2 => VkFormat.VK_FORMAT_R8G8_UNORM,
        VertexFormat.Unorm8x4 => VkFormat.VK_FORMAT_R8G8B8A8_UNORM,
        VertexFormat.Snorm8x2 => VkFormat.VK_FORMAT_R8G8_SNORM,
        VertexFormat.Snorm8x4 => VkFormat.VK_FORMAT_R8G8B8A8_SNORM,
        VertexFormat.Uint16x2 => VkFormat.VK_FORMAT_R16G16_UINT,
        VertexFormat.Uint16x4 => VkFormat.VK_FORMAT_R16G16B16A16_UINT,
        VertexFormat.Sint16x2 => VkFormat.VK_FORMAT_R16G16_SINT,
        VertexFormat.Sint16x4 => VkFormat.VK_FORMAT_R16G16B16A16_SINT,
        VertexFormat.Unorm16x2 => VkFormat.VK_FORMAT_R16G16_UNORM,
        VertexFormat.Unorm16x4 => VkFormat.VK_FORMAT_R16G16B16A16_UNORM,
        VertexFormat.Snorm16x2 => VkFormat.VK_FORMAT_R16G16_SNORM,
        VertexFormat.Snorm16x4 => VkFormat.VK_FORMAT_R16G16B16A16_SNORM,
        VertexFormat.Float16x2 => VkFormat.VK_FORMAT_R16G16_SFLOAT,
        VertexFormat.Float16x4 => VkFormat.VK_FORMAT_R16G16B16A16_SFLOAT,
        VertexFormat.Float32 => VkFormat.VK_FORMAT_R32_SFLOAT,
        VertexFormat.Float32x2 => VkFormat.VK_FORMAT_R32G32_SFLOAT,
        VertexFormat.Float32x3 => VkFormat.VK_FORMAT_R32G32B32_SFLOAT,
        VertexFormat.Float32x4 => VkFormat.VK_FORMAT_R32G32B32A32_SFLOAT,
        VertexFormat.Uint32 => VkFormat.VK_FORMAT_R32_UINT,
        VertexFormat.Uint32x2 => VkFormat.VK_FORMAT_R32G32_UINT,
        VertexFormat.Uint32x3 => VkFormat.VK_FORMAT_R32G32B32_UINT,
        VertexFormat.Uint32x4 => VkFormat.VK_FORMAT_R32G32B32A32_UINT,
        VertexFormat.Sint32 => VkFormat.VK_FORMAT_R32_SINT,
        VertexFormat.Sint32x2 => VkFormat.VK_FORMAT_R32G32_SINT,
        VertexFormat.Sint32x3 => VkFormat.VK_FORMAT_R32G32B32_SINT,
        VertexFormat.Sint32x4 => VkFormat.VK_FORMAT_R32G32B32A32_SINT,
        _ => VkFormat.VK_FORMAT_UNDEFINED,
    };

    public static VkBufferUsageFlags ToVkBufferUsage(BufferUsage u)
    {
        VkBufferUsageFlags f = default;
        if (u.HasFlag(BufferUsage.CopySrc))
        {
            f |= VkBufferUsageFlags.VK_BUFFER_USAGE_TRANSFER_SRC_BIT;
        }

        if (u.HasFlag(BufferUsage.CopyDst))
        {
            f |= VkBufferUsageFlags.VK_BUFFER_USAGE_TRANSFER_DST_BIT;
        }

        if (u.HasFlag(BufferUsage.Vertex))
        {
            f |= VkBufferUsageFlags.VK_BUFFER_USAGE_VERTEX_BUFFER_BIT;
        }

        if (u.HasFlag(BufferUsage.Index))
        {
            f |= VkBufferUsageFlags.VK_BUFFER_USAGE_INDEX_BUFFER_BIT;
        }

        if (u.HasFlag(BufferUsage.Uniform))
        {
            f |= VkBufferUsageFlags.VK_BUFFER_USAGE_UNIFORM_BUFFER_BIT;
        }

        if (u.HasFlag(BufferUsage.Storage))
        {
            f |= VkBufferUsageFlags.VK_BUFFER_USAGE_STORAGE_BUFFER_BIT;
        }

        if (u.HasFlag(BufferUsage.StorageRead))
        {
            f |= VkBufferUsageFlags.VK_BUFFER_USAGE_STORAGE_BUFFER_BIT;
        }

        if (u.HasFlag(BufferUsage.Indirect))
        {
            f |= VkBufferUsageFlags.VK_BUFFER_USAGE_INDIRECT_BUFFER_BIT;
        }

        if (u.HasFlag(BufferUsage.AccelStructInput))
        {
            f |= VkBufferUsageFlags
                    .VK_BUFFER_USAGE_ACCELERATION_STRUCTURE_BUILD_INPUT_READ_ONLY_BIT_KHR
                | VkBufferUsageFlags.VK_BUFFER_USAGE_SHADER_DEVICE_ADDRESS_BIT;
        }

        if (u.HasFlag(BufferUsage.ShaderBindingTable))
        {
            f |= VkBufferUsageFlags.VK_BUFFER_USAGE_SHADER_BINDING_TABLE_BIT_KHR
                | VkBufferUsageFlags.VK_BUFFER_USAGE_SHADER_DEVICE_ADDRESS_BIT;
        }

        if (u.HasFlag(BufferUsage.AccelStructScratch))
        {
            f |= VkBufferUsageFlags.VK_BUFFER_USAGE_STORAGE_BUFFER_BIT
                | VkBufferUsageFlags.VK_BUFFER_USAGE_SHADER_DEVICE_ADDRESS_BIT;
        }

        return f;
    }

    public static VkImageUsageFlags ToVkImageUsage(TextureUsage u)
    {
        VkImageUsageFlags f = default;
        if (u.HasFlag(TextureUsage.CopySrc))
        {
            f |= VkImageUsageFlags.VK_IMAGE_USAGE_TRANSFER_SRC_BIT;
        }

        if (u.HasFlag(TextureUsage.CopyDst))
        {
            f |= VkImageUsageFlags.VK_IMAGE_USAGE_TRANSFER_DST_BIT;
        }

        if (u.HasFlag(TextureUsage.Sampled))
        {
            f |= VkImageUsageFlags.VK_IMAGE_USAGE_SAMPLED_BIT;
        }

        if (u.HasFlag(TextureUsage.Storage))
        {
            f |= VkImageUsageFlags.VK_IMAGE_USAGE_STORAGE_BIT;
        }

        if (u.HasFlag(TextureUsage.RenderTarget))
        {
            f |= VkImageUsageFlags.VK_IMAGE_USAGE_COLOR_ATTACHMENT_BIT;
        }

        if (u.HasFlag(TextureUsage.DepthStencil))
        {
            f |= VkImageUsageFlags.VK_IMAGE_USAGE_DEPTH_STENCIL_ATTACHMENT_BIT;
        }

        if (u.HasFlag(TextureUsage.InputAttachment))
        {
            f |= VkImageUsageFlags.VK_IMAGE_USAGE_INPUT_ATTACHMENT_BIT;
        }

        return f;
    }

    public static VkImageType ToVkImageType(TextureDimension d) => d switch
    {
        TextureDimension.Texture1D => VkImageType.VK_IMAGE_TYPE_1D,
        TextureDimension.Texture2D => VkImageType.VK_IMAGE_TYPE_2D,
        TextureDimension.Texture3D => VkImageType.VK_IMAGE_TYPE_3D,
        _ => VkImageType.VK_IMAGE_TYPE_2D,
    };

    public static VkImageViewType ToVkImageViewType(TextureViewDimension d) => d switch
    {
        TextureViewDimension.Texture1D => VkImageViewType.VK_IMAGE_VIEW_TYPE_1D,
        TextureViewDimension.Texture1DArray => VkImageViewType.VK_IMAGE_VIEW_TYPE_1D_ARRAY,
        TextureViewDimension.Texture2D => VkImageViewType.VK_IMAGE_VIEW_TYPE_2D,
        TextureViewDimension.Texture2DArray => VkImageViewType.VK_IMAGE_VIEW_TYPE_2D_ARRAY,
        TextureViewDimension.TextureCube => VkImageViewType.VK_IMAGE_VIEW_TYPE_CUBE,
        TextureViewDimension.TextureCubeArray => VkImageViewType.VK_IMAGE_VIEW_TYPE_CUBE_ARRAY,
        TextureViewDimension.Texture3D => VkImageViewType.VK_IMAGE_VIEW_TYPE_3D,
        _ => VkImageViewType.VK_IMAGE_VIEW_TYPE_2D,
    };

    public static VkFilter ToVkFilter(FilterMode m) =>
        (m == FilterMode.Nearest) ? VkFilter.VK_FILTER_NEAREST : VkFilter.VK_FILTER_LINEAR;

    public static VkSamplerMipmapMode ToVkMipmapMode(MipmapFilterMode m) =>
        (m == MipmapFilterMode.Nearest)
            ? VkSamplerMipmapMode.VK_SAMPLER_MIPMAP_MODE_NEAREST
            : VkSamplerMipmapMode.VK_SAMPLER_MIPMAP_MODE_LINEAR;

    public static VkSamplerAddressMode ToVkAddressMode(AddressMode m) => m switch
    {
        AddressMode.Repeat => VkSamplerAddressMode.VK_SAMPLER_ADDRESS_MODE_REPEAT,
        AddressMode.MirrorRepeat =>
            VkSamplerAddressMode.VK_SAMPLER_ADDRESS_MODE_MIRRORED_REPEAT,
        AddressMode.ClampToEdge => VkSamplerAddressMode.VK_SAMPLER_ADDRESS_MODE_CLAMP_TO_EDGE,
        AddressMode.ClampToBorder =>
            VkSamplerAddressMode.VK_SAMPLER_ADDRESS_MODE_CLAMP_TO_BORDER,
        _ => VkSamplerAddressMode.VK_SAMPLER_ADDRESS_MODE_REPEAT,
    };

    public static VkBorderColor ToVkBorderColor(SamplerBorderColor c) => c switch
    {
        SamplerBorderColor.TransparentBlack =>
            VkBorderColor.VK_BORDER_COLOR_FLOAT_TRANSPARENT_BLACK,
        SamplerBorderColor.OpaqueBlack => VkBorderColor.VK_BORDER_COLOR_FLOAT_OPAQUE_BLACK,
        SamplerBorderColor.OpaqueWhite => VkBorderColor.VK_BORDER_COLOR_FLOAT_OPAQUE_WHITE,
        _ => VkBorderColor.VK_BORDER_COLOR_FLOAT_TRANSPARENT_BLACK,
    };

    public static VkCompareOp ToVkCompareOp(CompareFunction f) => f switch
    {
        CompareFunction.Never => VkCompareOp.VK_COMPARE_OP_NEVER,
        CompareFunction.Less => VkCompareOp.VK_COMPARE_OP_LESS,
        CompareFunction.Equal => VkCompareOp.VK_COMPARE_OP_EQUAL,
        CompareFunction.LessEqual => VkCompareOp.VK_COMPARE_OP_LESS_OR_EQUAL,
        CompareFunction.Greater => VkCompareOp.VK_COMPARE_OP_GREATER,
        CompareFunction.NotEqual => VkCompareOp.VK_COMPARE_OP_NOT_EQUAL,
        CompareFunction.GreaterEqual => VkCompareOp.VK_COMPARE_OP_GREATER_OR_EQUAL,
        CompareFunction.Always => VkCompareOp.VK_COMPARE_OP_ALWAYS,
        _ => VkCompareOp.VK_COMPARE_OP_NEVER,
    };

    public static VkPrimitiveTopology ToVkTopology(PrimitiveTopology t) => t switch
    {
        PrimitiveTopology.PointList => VkPrimitiveTopology.VK_PRIMITIVE_TOPOLOGY_POINT_LIST,
        PrimitiveTopology.LineList => VkPrimitiveTopology.VK_PRIMITIVE_TOPOLOGY_LINE_LIST,
        PrimitiveTopology.LineStrip => VkPrimitiveTopology.VK_PRIMITIVE_TOPOLOGY_LINE_STRIP,
        PrimitiveTopology.TriangleList =>
            VkPrimitiveTopology.VK_PRIMITIVE_TOPOLOGY_TRIANGLE_LIST,
        PrimitiveTopology.TriangleStrip =>
            VkPrimitiveTopology.VK_PRIMITIVE_TOPOLOGY_TRIANGLE_STRIP,
        _ => VkPrimitiveTopology.VK_PRIMITIVE_TOPOLOGY_TRIANGLE_LIST,
    };

    public static VkFrontFace ToVkFrontFace(FrontFace f) =>
        (f == FrontFace.CCW)
            ? VkFrontFace.VK_FRONT_FACE_COUNTER_CLOCKWISE
            : VkFrontFace.VK_FRONT_FACE_CLOCKWISE;

    public static VkCullModeFlags ToVkCullMode(CullMode m) => m switch
    {
        CullMode.None => VkCullModeFlags.VK_CULL_MODE_NONE,
        CullMode.Front => VkCullModeFlags.VK_CULL_MODE_FRONT_BIT,
        CullMode.Back => VkCullModeFlags.VK_CULL_MODE_BACK_BIT,
        _ => VkCullModeFlags.VK_CULL_MODE_NONE,
    };

    public static VkPolygonMode ToVkPolygonMode(FillMode m) =>
        (m == FillMode.Solid)
            ? VkPolygonMode.VK_POLYGON_MODE_FILL
            : VkPolygonMode.VK_POLYGON_MODE_LINE;

    public static VkBlendFactor ToVkBlendFactor(BlendFactor f) => f switch
    {
        BlendFactor.Zero => VkBlendFactor.VK_BLEND_FACTOR_ZERO,
        BlendFactor.One => VkBlendFactor.VK_BLEND_FACTOR_ONE,
        BlendFactor.Src => VkBlendFactor.VK_BLEND_FACTOR_SRC_COLOR,
        BlendFactor.OneMinusSrc => VkBlendFactor.VK_BLEND_FACTOR_ONE_MINUS_SRC_COLOR,
        BlendFactor.SrcAlpha => VkBlendFactor.VK_BLEND_FACTOR_SRC_ALPHA,
        BlendFactor.OneMinusSrcAlpha => VkBlendFactor.VK_BLEND_FACTOR_ONE_MINUS_SRC_ALPHA,
        BlendFactor.Dst => VkBlendFactor.VK_BLEND_FACTOR_DST_COLOR,
        BlendFactor.OneMinusDst => VkBlendFactor.VK_BLEND_FACTOR_ONE_MINUS_DST_COLOR,
        BlendFactor.DstAlpha => VkBlendFactor.VK_BLEND_FACTOR_DST_ALPHA,
        BlendFactor.OneMinusDstAlpha => VkBlendFactor.VK_BLEND_FACTOR_ONE_MINUS_DST_ALPHA,
        BlendFactor.SrcAlphaSaturated => VkBlendFactor.VK_BLEND_FACTOR_SRC_ALPHA_SATURATE,
        BlendFactor.Constant => VkBlendFactor.VK_BLEND_FACTOR_CONSTANT_COLOR,
        BlendFactor.OneMinusConstant =>
            VkBlendFactor.VK_BLEND_FACTOR_ONE_MINUS_CONSTANT_COLOR,
        _ => VkBlendFactor.VK_BLEND_FACTOR_ZERO,
    };

    public static VkBlendOp ToVkBlendOp(BlendOperation o) => o switch
    {
        BlendOperation.Add => VkBlendOp.VK_BLEND_OP_ADD,
        BlendOperation.Subtract => VkBlendOp.VK_BLEND_OP_SUBTRACT,
        BlendOperation.ReverseSubtract => VkBlendOp.VK_BLEND_OP_REVERSE_SUBTRACT,
        BlendOperation.Min => VkBlendOp.VK_BLEND_OP_MIN,
        BlendOperation.Max => VkBlendOp.VK_BLEND_OP_MAX,
        _ => VkBlendOp.VK_BLEND_OP_ADD,
    };

    public static VkStencilOp ToVkStencilOp(StencilOperation o) => o switch
    {
        StencilOperation.Keep => VkStencilOp.VK_STENCIL_OP_KEEP,
        StencilOperation.Zero => VkStencilOp.VK_STENCIL_OP_ZERO,
        StencilOperation.Replace => VkStencilOp.VK_STENCIL_OP_REPLACE,
        StencilOperation.IncrementClamp => VkStencilOp.VK_STENCIL_OP_INCREMENT_AND_CLAMP,
        StencilOperation.DecrementClamp => VkStencilOp.VK_STENCIL_OP_DECREMENT_AND_CLAMP,
        StencilOperation.Invert => VkStencilOp.VK_STENCIL_OP_INVERT,
        StencilOperation.IncrementWrap => VkStencilOp.VK_STENCIL_OP_INCREMENT_AND_WRAP,
        StencilOperation.DecrementWrap => VkStencilOp.VK_STENCIL_OP_DECREMENT_AND_WRAP,
        _ => VkStencilOp.VK_STENCIL_OP_KEEP,
    };

    /// Raptor's fallback here is CLEAR, not the Load the enumeration starts with: an attachment
    /// whose load op is not understood is cleared rather than read, so nothing undefined is
    /// sampled from it.
    public static VkAttachmentLoadOp ToVkLoadOp(LoadOp o) => o switch
    {
        LoadOp.Load => VkAttachmentLoadOp.VK_ATTACHMENT_LOAD_OP_LOAD,
        LoadOp.Clear => VkAttachmentLoadOp.VK_ATTACHMENT_LOAD_OP_CLEAR,
        LoadOp.DontCare => VkAttachmentLoadOp.VK_ATTACHMENT_LOAD_OP_DONT_CARE,
        _ => VkAttachmentLoadOp.VK_ATTACHMENT_LOAD_OP_CLEAR,
    };

    public static VkAttachmentStoreOp ToVkStoreOp(StoreOp o) =>
        (o == StoreOp.Store)
            ? VkAttachmentStoreOp.VK_ATTACHMENT_STORE_OP_STORE
            : VkAttachmentStoreOp.VK_ATTACHMENT_STORE_OP_DONT_CARE;

    public static VkIndexType ToVkIndexType(IndexFormat f) =>
        (f == IndexFormat.UInt16)
            ? VkIndexType.VK_INDEX_TYPE_UINT16
            : VkIndexType.VK_INDEX_TYPE_UINT32;

    /// Raptor's fallback is FIFO, the one present mode Vulkan always has.
    public static VkPresentModeKHR ToVkPresentMode(PresentMode m) => m switch
    {
        PresentMode.Immediate => VkPresentModeKHR.VK_PRESENT_MODE_IMMEDIATE_KHR,
        PresentMode.Mailbox => VkPresentModeKHR.VK_PRESENT_MODE_MAILBOX_KHR,
        PresentMode.Fifo => VkPresentModeKHR.VK_PRESENT_MODE_FIFO_KHR,
        PresentMode.FifoRelaxed => VkPresentModeKHR.VK_PRESENT_MODE_FIFO_RELAXED_KHR,
        _ => VkPresentModeKHR.VK_PRESENT_MODE_FIFO_KHR,
    };

    public static VkImageAspectFlags GetAspectMask(TextureFormat f)
    {
        if (TextureFormats.IsDepthStencil(f))
        {
            VkImageAspectFlags a = default;
            if (TextureFormats.HasDepth(f))
            {
                a |= VkImageAspectFlags.VK_IMAGE_ASPECT_DEPTH_BIT;
            }

            if (TextureFormats.HasStencil(f))
            {
                a |= VkImageAspectFlags.VK_IMAGE_ASPECT_STENCIL_BIT;
            }

            return a;
        }

        return VkImageAspectFlags.VK_IMAGE_ASPECT_COLOR_BIT;
    }

    public static VkSampleCountFlags ToVkSampleCount(uint c) => c switch
    {
        1 => VkSampleCountFlags.VK_SAMPLE_COUNT_1_BIT,
        2 => VkSampleCountFlags.VK_SAMPLE_COUNT_2_BIT,
        4 => VkSampleCountFlags.VK_SAMPLE_COUNT_4_BIT,
        8 => VkSampleCountFlags.VK_SAMPLE_COUNT_8_BIT,
        16 => VkSampleCountFlags.VK_SAMPLE_COUNT_16_BIT,
        32 => VkSampleCountFlags.VK_SAMPLE_COUNT_32_BIT,
        64 => VkSampleCountFlags.VK_SAMPLE_COUNT_64_BIT,
        _ => VkSampleCountFlags.VK_SAMPLE_COUNT_1_BIT,
    };

    public static VkColorComponentFlags ToVkColorWriteMask(ColorWriteMask m)
    {
        VkColorComponentFlags f = default;
        if (m.HasFlag(ColorWriteMask.Red))
        {
            f |= VkColorComponentFlags.VK_COLOR_COMPONENT_R_BIT;
        }

        if (m.HasFlag(ColorWriteMask.Green))
        {
            f |= VkColorComponentFlags.VK_COLOR_COMPONENT_G_BIT;
        }

        if (m.HasFlag(ColorWriteMask.Blue))
        {
            f |= VkColorComponentFlags.VK_COLOR_COMPONENT_B_BIT;
        }

        if (m.HasFlag(ColorWriteMask.Alpha))
        {
            f |= VkColorComponentFlags.VK_COLOR_COMPONENT_A_BIT;
        }

        return f;
    }

    public static VkShaderStageFlags ToVkShaderStageFlags(ShaderStage s)
    {
        VkShaderStageFlags f = default;
        if (s.HasFlag(ShaderStage.Vertex))
        {
            f |= VkShaderStageFlags.VK_SHADER_STAGE_VERTEX_BIT;
        }

        if (s.HasFlag(ShaderStage.Fragment))
        {
            f |= VkShaderStageFlags.VK_SHADER_STAGE_FRAGMENT_BIT;
        }

        if (s.HasFlag(ShaderStage.Compute))
        {
            f |= VkShaderStageFlags.VK_SHADER_STAGE_COMPUTE_BIT;
        }

        if (s.HasFlag(ShaderStage.Mesh))
        {
            f |= VkShaderStageFlags.VK_SHADER_STAGE_MESH_BIT_EXT;
        }

        if (s.HasFlag(ShaderStage.Task))
        {
            f |= VkShaderStageFlags.VK_SHADER_STAGE_TASK_BIT_EXT;
        }

        if (s.HasFlag(ShaderStage.RayGen))
        {
            f |= VkShaderStageFlags.VK_SHADER_STAGE_RAYGEN_BIT_KHR;
        }

        if (s.HasFlag(ShaderStage.ClosestHit))
        {
            f |= VkShaderStageFlags.VK_SHADER_STAGE_CLOSEST_HIT_BIT_KHR;
        }

        if (s.HasFlag(ShaderStage.Miss))
        {
            f |= VkShaderStageFlags.VK_SHADER_STAGE_MISS_BIT_KHR;
        }

        if (s.HasFlag(ShaderStage.AnyHit))
        {
            f |= VkShaderStageFlags.VK_SHADER_STAGE_ANY_HIT_BIT_KHR;
        }

        if (s.HasFlag(ShaderStage.Intersection))
        {
            f |= VkShaderStageFlags.VK_SHADER_STAGE_INTERSECTION_BIT_KHR;
        }

        if (s.HasFlag(ShaderStage.Callable))
        {
            f |= VkShaderStageFlags.VK_SHADER_STAGE_CALLABLE_BIT_KHR;
        }

        return f;
    }

    /// Logs a Vulkan call that failed, the first time at its call site: `reported` is the site's
    /// own flag, since the same failure would otherwise repeat every frame. True when this call
    /// said it, false when the site had already.
    ///
    /// The Beef wrote the line to standard error directly. It goes through RhiLog here, which is
    /// what Raptor does (LogErrorf) and what the rest of the RHI already does, so a test can read
    /// what a backend reported instead of watching the console.
    public static bool ReportVkFailure(ref bool reported, string what, VkResult result)
    {
        if (reported)
        {
            return false;
        }

        reported = true;
        RhiLog.Error($"[RHI] Vulkan: {what} failed ({result})");
        return true;
    }
}
