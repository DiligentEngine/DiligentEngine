using Windows.Win32.Graphics.Direct3D;
using Windows.Win32.Graphics.Direct3D12;
using Windows.Win32.Graphics.Dxgi.Common;

namespace Diligent.RHI.DX12;

/// Turning RHI enumerations into their DX12 and DXGI counterparts.
///
/// One place for every mapping, so a format or a blend factor is translated the same way
/// wherever it is needed and a gap is a single missing case rather than a scattered one. The
/// Vulkan and WebGPU backends' conversions are the siblings to read this against.
///
/// Every switch keeps a `_` arm, because a C# enum variable can hold a value its type never
/// declared: Beef's exhaustive switches over a closed enumeration needed none, and the arms the
/// Beef wrote as `default` are the same arms here.
internal static class DxConversions
{
    public static DXGI_FORMAT ToDxgiFormat(TextureFormat f) => f switch
    {
        TextureFormat.Undefined => DXGI_FORMAT.DXGI_FORMAT_UNKNOWN,
        TextureFormat.R8Unorm => DXGI_FORMAT.DXGI_FORMAT_R8_UNORM,
        TextureFormat.R8Snorm => DXGI_FORMAT.DXGI_FORMAT_R8_SNORM,
        TextureFormat.R8Uint => DXGI_FORMAT.DXGI_FORMAT_R8_UINT,
        TextureFormat.R8Sint => DXGI_FORMAT.DXGI_FORMAT_R8_SINT,
        TextureFormat.R16Uint => DXGI_FORMAT.DXGI_FORMAT_R16_UINT,
        TextureFormat.R16Sint => DXGI_FORMAT.DXGI_FORMAT_R16_SINT,
        TextureFormat.R16Float => DXGI_FORMAT.DXGI_FORMAT_R16_FLOAT,
        TextureFormat.RG8Unorm => DXGI_FORMAT.DXGI_FORMAT_R8G8_UNORM,
        TextureFormat.RG8Snorm => DXGI_FORMAT.DXGI_FORMAT_R8G8_SNORM,
        TextureFormat.RG8Uint => DXGI_FORMAT.DXGI_FORMAT_R8G8_UINT,
        TextureFormat.RG8Sint => DXGI_FORMAT.DXGI_FORMAT_R8G8_SINT,
        TextureFormat.R32Uint => DXGI_FORMAT.DXGI_FORMAT_R32_UINT,
        TextureFormat.R32Sint => DXGI_FORMAT.DXGI_FORMAT_R32_SINT,
        TextureFormat.R32Float => DXGI_FORMAT.DXGI_FORMAT_R32_FLOAT,
        TextureFormat.RG16Uint => DXGI_FORMAT.DXGI_FORMAT_R16G16_UINT,
        TextureFormat.RG16Sint => DXGI_FORMAT.DXGI_FORMAT_R16G16_SINT,
        TextureFormat.RG16Float => DXGI_FORMAT.DXGI_FORMAT_R16G16_FLOAT,
        TextureFormat.RGBA8Unorm => DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_UNORM,
        TextureFormat.RGBA8UnormSrgb => DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_UNORM_SRGB,
        TextureFormat.RGBA8Snorm => DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_SNORM,
        TextureFormat.RGBA8Uint => DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_UINT,
        TextureFormat.RGBA8Sint => DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_SINT,
        TextureFormat.BGRA8Unorm => DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM,
        TextureFormat.BGRA8UnormSrgb => DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM_SRGB,
        TextureFormat.RGB10A2Unorm => DXGI_FORMAT.DXGI_FORMAT_R10G10B10A2_UNORM,
        TextureFormat.RGB10A2Uint => DXGI_FORMAT.DXGI_FORMAT_R10G10B10A2_UINT,
        TextureFormat.RG11B10Float => DXGI_FORMAT.DXGI_FORMAT_R11G11B10_FLOAT,
        TextureFormat.RGB9E5Float => DXGI_FORMAT.DXGI_FORMAT_R9G9B9E5_SHAREDEXP,
        TextureFormat.RG32Uint => DXGI_FORMAT.DXGI_FORMAT_R32G32_UINT,
        TextureFormat.RG32Sint => DXGI_FORMAT.DXGI_FORMAT_R32G32_SINT,
        TextureFormat.RG32Float => DXGI_FORMAT.DXGI_FORMAT_R32G32_FLOAT,
        TextureFormat.RGBA16Uint => DXGI_FORMAT.DXGI_FORMAT_R16G16B16A16_UINT,
        TextureFormat.RGBA16Sint => DXGI_FORMAT.DXGI_FORMAT_R16G16B16A16_SINT,
        TextureFormat.RGBA16Float => DXGI_FORMAT.DXGI_FORMAT_R16G16B16A16_FLOAT,
        TextureFormat.RGBA16Unorm => DXGI_FORMAT.DXGI_FORMAT_R16G16B16A16_UNORM,
        TextureFormat.RGBA16Snorm => DXGI_FORMAT.DXGI_FORMAT_R16G16B16A16_SNORM,
        TextureFormat.RGBA32Uint => DXGI_FORMAT.DXGI_FORMAT_R32G32B32A32_UINT,
        TextureFormat.RGBA32Sint => DXGI_FORMAT.DXGI_FORMAT_R32G32B32A32_SINT,
        TextureFormat.RGBA32Float => DXGI_FORMAT.DXGI_FORMAT_R32G32B32A32_FLOAT,
        TextureFormat.Depth16Unorm => DXGI_FORMAT.DXGI_FORMAT_D16_UNORM,
        TextureFormat.Depth24Plus => DXGI_FORMAT.DXGI_FORMAT_D24_UNORM_S8_UINT,
        TextureFormat.Depth24PlusStencil8 => DXGI_FORMAT.DXGI_FORMAT_D24_UNORM_S8_UINT,
        TextureFormat.Depth32Float => DXGI_FORMAT.DXGI_FORMAT_D32_FLOAT,
        TextureFormat.Depth32FloatStencil8 => DXGI_FORMAT.DXGI_FORMAT_D32_FLOAT_S8X24_UINT,
        TextureFormat.Stencil8 => DXGI_FORMAT.DXGI_FORMAT_R8_UINT,
        TextureFormat.BC1RGBAUnorm => DXGI_FORMAT.DXGI_FORMAT_BC1_UNORM,
        TextureFormat.BC1RGBAUnormSrgb => DXGI_FORMAT.DXGI_FORMAT_BC1_UNORM_SRGB,
        TextureFormat.BC2RGBAUnorm => DXGI_FORMAT.DXGI_FORMAT_BC2_UNORM,
        TextureFormat.BC2RGBAUnormSrgb => DXGI_FORMAT.DXGI_FORMAT_BC2_UNORM_SRGB,
        TextureFormat.BC3RGBAUnorm => DXGI_FORMAT.DXGI_FORMAT_BC3_UNORM,
        TextureFormat.BC3RGBAUnormSrgb => DXGI_FORMAT.DXGI_FORMAT_BC3_UNORM_SRGB,
        TextureFormat.BC4RUnorm => DXGI_FORMAT.DXGI_FORMAT_BC4_UNORM,
        TextureFormat.BC4RSnorm => DXGI_FORMAT.DXGI_FORMAT_BC4_SNORM,
        TextureFormat.BC5RGUnorm => DXGI_FORMAT.DXGI_FORMAT_BC5_UNORM,
        TextureFormat.BC5RGSnorm => DXGI_FORMAT.DXGI_FORMAT_BC5_SNORM,
        TextureFormat.BC6HRGBUfloat => DXGI_FORMAT.DXGI_FORMAT_BC6H_UF16,
        TextureFormat.BC6HRGBFloat => DXGI_FORMAT.DXGI_FORMAT_BC6H_SF16,
        TextureFormat.BC7RGBAUnorm => DXGI_FORMAT.DXGI_FORMAT_BC7_UNORM,
        TextureFormat.BC7RGBAUnormSrgb => DXGI_FORMAT.DXGI_FORMAT_BC7_UNORM_SRGB,

        // Every ASTC and ETC2 format lands here: DX12 has no block compression beyond BC.
        _ => DXGI_FORMAT.DXGI_FORMAT_UNKNOWN,
    };

    public static TextureFormat FromDxgiFormat(DXGI_FORMAT f) => f switch
    {
        DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_UNORM => TextureFormat.RGBA8Unorm,
        DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_UNORM_SRGB => TextureFormat.RGBA8UnormSrgb,
        DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM => TextureFormat.BGRA8Unorm,
        DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM_SRGB => TextureFormat.BGRA8UnormSrgb,
        DXGI_FORMAT.DXGI_FORMAT_R16G16B16A16_FLOAT => TextureFormat.RGBA16Float,
        DXGI_FORMAT.DXGI_FORMAT_R10G10B10A2_UNORM => TextureFormat.RGB10A2Unorm,
        DXGI_FORMAT.DXGI_FORMAT_R32G32B32A32_FLOAT => TextureFormat.RGBA32Float,

        // Only the swap chain's candidates come back this way, which is why this is the narrow
        // half of a pair that is deliberately NOT a bijection.
        _ => TextureFormat.Undefined,
    };

    public static DXGI_FORMAT ToDxgiVertexFormat(VertexFormat f) => f switch
    {
        VertexFormat.Uint8x2 => DXGI_FORMAT.DXGI_FORMAT_R8G8_UINT,
        VertexFormat.Uint8x4 => DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_UINT,
        VertexFormat.Sint8x2 => DXGI_FORMAT.DXGI_FORMAT_R8G8_SINT,
        VertexFormat.Sint8x4 => DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_SINT,
        VertexFormat.Unorm8x2 => DXGI_FORMAT.DXGI_FORMAT_R8G8_UNORM,
        VertexFormat.Unorm8x4 => DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_UNORM,
        VertexFormat.Snorm8x2 => DXGI_FORMAT.DXGI_FORMAT_R8G8_SNORM,
        VertexFormat.Snorm8x4 => DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_SNORM,
        VertexFormat.Uint16x2 => DXGI_FORMAT.DXGI_FORMAT_R16G16_UINT,
        VertexFormat.Uint16x4 => DXGI_FORMAT.DXGI_FORMAT_R16G16B16A16_UINT,
        VertexFormat.Sint16x2 => DXGI_FORMAT.DXGI_FORMAT_R16G16_SINT,
        VertexFormat.Sint16x4 => DXGI_FORMAT.DXGI_FORMAT_R16G16B16A16_SINT,
        VertexFormat.Unorm16x2 => DXGI_FORMAT.DXGI_FORMAT_R16G16_UNORM,
        VertexFormat.Unorm16x4 => DXGI_FORMAT.DXGI_FORMAT_R16G16B16A16_UNORM,
        VertexFormat.Snorm16x2 => DXGI_FORMAT.DXGI_FORMAT_R16G16_SNORM,
        VertexFormat.Snorm16x4 => DXGI_FORMAT.DXGI_FORMAT_R16G16B16A16_SNORM,
        VertexFormat.Float16x2 => DXGI_FORMAT.DXGI_FORMAT_R16G16_FLOAT,
        VertexFormat.Float16x4 => DXGI_FORMAT.DXGI_FORMAT_R16G16B16A16_FLOAT,
        VertexFormat.Float32 => DXGI_FORMAT.DXGI_FORMAT_R32_FLOAT,
        VertexFormat.Float32x2 => DXGI_FORMAT.DXGI_FORMAT_R32G32_FLOAT,
        VertexFormat.Float32x3 => DXGI_FORMAT.DXGI_FORMAT_R32G32B32_FLOAT,
        VertexFormat.Float32x4 => DXGI_FORMAT.DXGI_FORMAT_R32G32B32A32_FLOAT,
        VertexFormat.Uint32 => DXGI_FORMAT.DXGI_FORMAT_R32_UINT,
        VertexFormat.Uint32x2 => DXGI_FORMAT.DXGI_FORMAT_R32G32_UINT,
        VertexFormat.Uint32x3 => DXGI_FORMAT.DXGI_FORMAT_R32G32B32_UINT,
        VertexFormat.Uint32x4 => DXGI_FORMAT.DXGI_FORMAT_R32G32B32A32_UINT,
        VertexFormat.Sint32 => DXGI_FORMAT.DXGI_FORMAT_R32_SINT,
        VertexFormat.Sint32x2 => DXGI_FORMAT.DXGI_FORMAT_R32G32_SINT,
        VertexFormat.Sint32x3 => DXGI_FORMAT.DXGI_FORMAT_R32G32B32_SINT,
        VertexFormat.Sint32x4 => DXGI_FORMAT.DXGI_FORMAT_R32G32B32A32_SINT,
        _ => DXGI_FORMAT.DXGI_FORMAT_UNKNOWN,
    };

    public static DXGI_FORMAT ToDxgiIndexFormat(IndexFormat f) => f switch
    {
        IndexFormat.UInt16 => DXGI_FORMAT.DXGI_FORMAT_R16_UINT,
        IndexFormat.UInt32 => DXGI_FORMAT.DXGI_FORMAT_R32_UINT,
        _ => DXGI_FORMAT.DXGI_FORMAT_UNKNOWN,
    };

    public static D3D12_COMMAND_LIST_TYPE ToCommandListType(QueueType t) => t switch
    {
        QueueType.Graphics => D3D12_COMMAND_LIST_TYPE.D3D12_COMMAND_LIST_TYPE_DIRECT,
        QueueType.Compute => D3D12_COMMAND_LIST_TYPE.D3D12_COMMAND_LIST_TYPE_COMPUTE,
        QueueType.Transfer => D3D12_COMMAND_LIST_TYPE.D3D12_COMMAND_LIST_TYPE_COPY,
        _ => D3D12_COMMAND_LIST_TYPE.D3D12_COMMAND_LIST_TYPE_DIRECT,
    };

    public static D3D12_HEAP_TYPE ToHeapType(MemoryLocation loc) => loc switch
    {
        MemoryLocation.GpuOnly => D3D12_HEAP_TYPE.D3D12_HEAP_TYPE_DEFAULT,
        MemoryLocation.CpuToGpu => D3D12_HEAP_TYPE.D3D12_HEAP_TYPE_UPLOAD,
        MemoryLocation.GpuToCpu => D3D12_HEAP_TYPE.D3D12_HEAP_TYPE_READBACK,

        // Auto means the device chooses, and DEFAULT is what it chooses: a resource with no
        // stated host access.
        MemoryLocation.Auto => D3D12_HEAP_TYPE.D3D12_HEAP_TYPE_DEFAULT,
        _ => D3D12_HEAP_TYPE.D3D12_HEAP_TYPE_DEFAULT,
    };

    public static D3D12_RESOURCE_FLAGS ToTextureResourceFlags(TextureUsage usage)
    {
        D3D12_RESOURCE_FLAGS flags = D3D12_RESOURCE_FLAGS.D3D12_RESOURCE_FLAG_NONE;
        if (usage.HasFlag(TextureUsage.RenderTarget))
        {
            flags |= D3D12_RESOURCE_FLAGS.D3D12_RESOURCE_FLAG_ALLOW_RENDER_TARGET;
        }

        if (usage.HasFlag(TextureUsage.DepthStencil))
        {
            flags |= D3D12_RESOURCE_FLAGS.D3D12_RESOURCE_FLAG_ALLOW_DEPTH_STENCIL;
        }

        if (usage.HasFlag(TextureUsage.Storage))
        {
            flags |= D3D12_RESOURCE_FLAGS.D3D12_RESOURCE_FLAG_ALLOW_UNORDERED_ACCESS;
        }

        return flags;
    }

    public static D3D12_RESOURCE_FLAGS ToBufferResourceFlags(BufferUsage usage)
    {
        D3D12_RESOURCE_FLAGS flags = D3D12_RESOURCE_FLAGS.D3D12_RESOURCE_FLAG_NONE;
        if (usage.HasFlag(BufferUsage.Storage))
        {
            flags |= D3D12_RESOURCE_FLAGS.D3D12_RESOURCE_FLAG_ALLOW_UNORDERED_ACCESS;
        }

        // Scratch is written by the acceleration structure build, which is a UAV write.
        if (usage.HasFlag(BufferUsage.AccelStructScratch))
        {
            flags |= D3D12_RESOURCE_FLAGS.D3D12_RESOURCE_FLAG_ALLOW_UNORDERED_ACCESS;
        }

        return flags;
    }

    public static D3D12_RESOURCE_DIMENSION ToResourceDimension(TextureDimension d) => d switch
    {
        TextureDimension.Texture1D =>
            D3D12_RESOURCE_DIMENSION.D3D12_RESOURCE_DIMENSION_TEXTURE1D,
        TextureDimension.Texture2D =>
            D3D12_RESOURCE_DIMENSION.D3D12_RESOURCE_DIMENSION_TEXTURE2D,
        TextureDimension.Texture3D =>
            D3D12_RESOURCE_DIMENSION.D3D12_RESOURCE_DIMENSION_TEXTURE3D,
        _ => D3D12_RESOURCE_DIMENSION.D3D12_RESOURCE_DIMENSION_TEXTURE2D,
    };

    public static D3D12_COMPARISON_FUNC ToComparisonFunc(CompareFunction f) => f switch
    {
        CompareFunction.Never => D3D12_COMPARISON_FUNC.D3D12_COMPARISON_FUNC_NEVER,
        CompareFunction.Less => D3D12_COMPARISON_FUNC.D3D12_COMPARISON_FUNC_LESS,
        CompareFunction.Equal => D3D12_COMPARISON_FUNC.D3D12_COMPARISON_FUNC_EQUAL,
        CompareFunction.LessEqual => D3D12_COMPARISON_FUNC.D3D12_COMPARISON_FUNC_LESS_EQUAL,
        CompareFunction.Greater => D3D12_COMPARISON_FUNC.D3D12_COMPARISON_FUNC_GREATER,
        CompareFunction.NotEqual => D3D12_COMPARISON_FUNC.D3D12_COMPARISON_FUNC_NOT_EQUAL,
        CompareFunction.GreaterEqual =>
            D3D12_COMPARISON_FUNC.D3D12_COMPARISON_FUNC_GREATER_EQUAL,
        CompareFunction.Always => D3D12_COMPARISON_FUNC.D3D12_COMPARISON_FUNC_ALWAYS,
        _ => D3D12_COMPARISON_FUNC.D3D12_COMPARISON_FUNC_ALWAYS,
    };

    public static D3D12_TEXTURE_ADDRESS_MODE ToAddressMode(AddressMode m) => m switch
    {
        AddressMode.Repeat => D3D12_TEXTURE_ADDRESS_MODE.D3D12_TEXTURE_ADDRESS_MODE_WRAP,
        AddressMode.MirrorRepeat =>
            D3D12_TEXTURE_ADDRESS_MODE.D3D12_TEXTURE_ADDRESS_MODE_MIRROR,
        AddressMode.ClampToEdge => D3D12_TEXTURE_ADDRESS_MODE.D3D12_TEXTURE_ADDRESS_MODE_CLAMP,
        AddressMode.ClampToBorder =>
            D3D12_TEXTURE_ADDRESS_MODE.D3D12_TEXTURE_ADDRESS_MODE_BORDER,
        _ => D3D12_TEXTURE_ADDRESS_MODE.D3D12_TEXTURE_ADDRESS_MODE_WRAP,
    };

    /// D3D12_FILTER is ONE enumerator naming all three filters at once, so the eight (times two,
    /// for comparison) combinations are spelled out rather than composed.
    public static D3D12_FILTER ToFilter(FilterMode min, FilterMode mag, MipmapFilterMode mip,
        bool comparison)
    {
        bool minL = min == FilterMode.Linear;
        bool magL = mag == FilterMode.Linear;
        bool mipL = mip == MipmapFilterMode.Linear;

        if (comparison)
        {
            if (!minL && !magL && !mipL)
            {
                return D3D12_FILTER.D3D12_FILTER_COMPARISON_MIN_MAG_MIP_POINT;
            }

            if (!minL && !magL && mipL)
            {
                return D3D12_FILTER.D3D12_FILTER_COMPARISON_MIN_MAG_POINT_MIP_LINEAR;
            }

            if (!minL && magL && !mipL)
            {
                return D3D12_FILTER.D3D12_FILTER_COMPARISON_MIN_POINT_MAG_LINEAR_MIP_POINT;
            }

            if (!minL && magL && mipL)
            {
                return D3D12_FILTER.D3D12_FILTER_COMPARISON_MIN_POINT_MAG_MIP_LINEAR;
            }

            if (minL && !magL && !mipL)
            {
                return D3D12_FILTER.D3D12_FILTER_COMPARISON_MIN_LINEAR_MAG_MIP_POINT;
            }

            if (minL && !magL && mipL)
            {
                return D3D12_FILTER.D3D12_FILTER_COMPARISON_MIN_LINEAR_MAG_POINT_MIP_LINEAR;
            }

            if (minL && magL && !mipL)
            {
                return D3D12_FILTER.D3D12_FILTER_COMPARISON_MIN_MAG_LINEAR_MIP_POINT;
            }

            return D3D12_FILTER.D3D12_FILTER_COMPARISON_MIN_MAG_MIP_LINEAR;
        }

        if (!minL && !magL && !mipL)
        {
            return D3D12_FILTER.D3D12_FILTER_MIN_MAG_MIP_POINT;
        }

        if (!minL && !magL && mipL)
        {
            return D3D12_FILTER.D3D12_FILTER_MIN_MAG_POINT_MIP_LINEAR;
        }

        if (!minL && magL && !mipL)
        {
            return D3D12_FILTER.D3D12_FILTER_MIN_POINT_MAG_LINEAR_MIP_POINT;
        }

        if (!minL && magL && mipL)
        {
            return D3D12_FILTER.D3D12_FILTER_MIN_POINT_MAG_MIP_LINEAR;
        }

        if (minL && !magL && !mipL)
        {
            return D3D12_FILTER.D3D12_FILTER_MIN_LINEAR_MAG_MIP_POINT;
        }

        if (minL && !magL && mipL)
        {
            return D3D12_FILTER.D3D12_FILTER_MIN_LINEAR_MAG_POINT_MIP_LINEAR;
        }

        if (minL && magL && !mipL)
        {
            return D3D12_FILTER.D3D12_FILTER_MIN_MAG_LINEAR_MIP_POINT;
        }

        return D3D12_FILTER.D3D12_FILTER_MIN_MAG_MIP_LINEAR;
    }

    /// A depth resource is created TYPELESS so both a depth view and a shader view can be made
    /// over it; the depth format itself is only for the DSV.
    public static DXGI_FORMAT ToTypelessDepthFormat(TextureFormat f) => f switch
    {
        TextureFormat.Depth16Unorm => DXGI_FORMAT.DXGI_FORMAT_R16_TYPELESS,
        TextureFormat.Depth24Plus or TextureFormat.Depth24PlusStencil8 =>
            DXGI_FORMAT.DXGI_FORMAT_R24G8_TYPELESS,
        TextureFormat.Depth32Float => DXGI_FORMAT.DXGI_FORMAT_R32_TYPELESS,
        TextureFormat.Depth32FloatStencil8 => DXGI_FORMAT.DXGI_FORMAT_R32G8X24_TYPELESS,
        _ => ToDxgiFormat(f),
    };

    /// The typeless family of a colour format with an sRGB or UNORM twin, so views of either
    /// twin can be made over one resource (TextureDesc.AlternateViewFormat).
    public static DXGI_FORMAT ToTypelessColorFormat(TextureFormat f) => f switch
    {
        TextureFormat.RGBA8Unorm or TextureFormat.RGBA8UnormSrgb =>
            DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_TYPELESS,
        TextureFormat.BGRA8Unorm or TextureFormat.BGRA8UnormSrgb =>
            DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_TYPELESS,
        TextureFormat.BC1RGBAUnorm or TextureFormat.BC1RGBAUnormSrgb =>
            DXGI_FORMAT.DXGI_FORMAT_BC1_TYPELESS,
        TextureFormat.BC2RGBAUnorm or TextureFormat.BC2RGBAUnormSrgb =>
            DXGI_FORMAT.DXGI_FORMAT_BC2_TYPELESS,
        TextureFormat.BC3RGBAUnorm or TextureFormat.BC3RGBAUnormSrgb =>
            DXGI_FORMAT.DXGI_FORMAT_BC3_TYPELESS,
        TextureFormat.BC7RGBAUnorm or TextureFormat.BC7RGBAUnormSrgb =>
            DXGI_FORMAT.DXGI_FORMAT_BC7_TYPELESS,
        _ => ToDxgiFormat(f),
    };

    public static DXGI_FORMAT ToDepthSrvFormat(TextureFormat f) => f switch
    {
        TextureFormat.Depth16Unorm => DXGI_FORMAT.DXGI_FORMAT_R16_UNORM,
        TextureFormat.Depth24Plus or TextureFormat.Depth24PlusStencil8 =>
            DXGI_FORMAT.DXGI_FORMAT_R24_UNORM_X8_TYPELESS,
        TextureFormat.Depth32Float => DXGI_FORMAT.DXGI_FORMAT_R32_FLOAT,
        TextureFormat.Depth32FloatStencil8 =>
            DXGI_FORMAT.DXGI_FORMAT_R32_FLOAT_X8X24_TYPELESS,
        _ => ToDxgiFormat(f),
    };

    public static DXGI_FORMAT ToStencilSrvFormat(TextureFormat f) => f switch
    {
        TextureFormat.Depth24PlusStencil8 => DXGI_FORMAT.DXGI_FORMAT_X24_TYPELESS_G8_UINT,
        TextureFormat.Depth32FloatStencil8 =>
            DXGI_FORMAT.DXGI_FORMAT_X32_TYPELESS_G8X24_UINT,
        _ => ToDxgiFormat(f),
    };

    public static D3D12_PRIMITIVE_TOPOLOGY_TYPE ToPrimitiveTopologyType(PrimitiveTopology t) =>
        t switch
        {
            PrimitiveTopology.PointList =>
                D3D12_PRIMITIVE_TOPOLOGY_TYPE.D3D12_PRIMITIVE_TOPOLOGY_TYPE_POINT,
            PrimitiveTopology.LineList or PrimitiveTopology.LineStrip =>
                D3D12_PRIMITIVE_TOPOLOGY_TYPE.D3D12_PRIMITIVE_TOPOLOGY_TYPE_LINE,
            PrimitiveTopology.TriangleList or PrimitiveTopology.TriangleStrip =>
                D3D12_PRIMITIVE_TOPOLOGY_TYPE.D3D12_PRIMITIVE_TOPOLOGY_TYPE_TRIANGLE,
            _ => D3D12_PRIMITIVE_TOPOLOGY_TYPE.D3D12_PRIMITIVE_TOPOLOGY_TYPE_TRIANGLE,
        };

    /// The PIPELINE takes a topology TYPE and the command list takes the topology itself, which
    /// is why there are two of these and a strip is distinguishable only in the second.
    public static D3D_PRIMITIVE_TOPOLOGY ToPrimitiveTopology(PrimitiveTopology t) => t switch
    {
        PrimitiveTopology.PointList => D3D_PRIMITIVE_TOPOLOGY.D3D_PRIMITIVE_TOPOLOGY_POINTLIST,
        PrimitiveTopology.LineList => D3D_PRIMITIVE_TOPOLOGY.D3D_PRIMITIVE_TOPOLOGY_LINELIST,
        PrimitiveTopology.LineStrip => D3D_PRIMITIVE_TOPOLOGY.D3D_PRIMITIVE_TOPOLOGY_LINESTRIP,
        PrimitiveTopology.TriangleList =>
            D3D_PRIMITIVE_TOPOLOGY.D3D_PRIMITIVE_TOPOLOGY_TRIANGLELIST,
        PrimitiveTopology.TriangleStrip =>
            D3D_PRIMITIVE_TOPOLOGY.D3D_PRIMITIVE_TOPOLOGY_TRIANGLESTRIP,
        _ => D3D_PRIMITIVE_TOPOLOGY.D3D_PRIMITIVE_TOPOLOGY_TRIANGLELIST,
    };

    public static D3D12_CULL_MODE ToCullMode(CullMode m) => m switch
    {
        CullMode.None => D3D12_CULL_MODE.D3D12_CULL_MODE_NONE,
        CullMode.Front => D3D12_CULL_MODE.D3D12_CULL_MODE_FRONT,
        CullMode.Back => D3D12_CULL_MODE.D3D12_CULL_MODE_BACK,
        _ => D3D12_CULL_MODE.D3D12_CULL_MODE_NONE,
    };

    public static D3D12_FILL_MODE ToFillMode(FillMode m) => m switch
    {
        FillMode.Solid => D3D12_FILL_MODE.D3D12_FILL_MODE_SOLID,
        FillMode.Wireframe => D3D12_FILL_MODE.D3D12_FILL_MODE_WIREFRAME,
        _ => D3D12_FILL_MODE.D3D12_FILL_MODE_SOLID,
    };

    public static D3D12_BLEND ToBlendFactor(BlendFactor f) => f switch
    {
        BlendFactor.Zero => D3D12_BLEND.D3D12_BLEND_ZERO,
        BlendFactor.One => D3D12_BLEND.D3D12_BLEND_ONE,
        BlendFactor.Src => D3D12_BLEND.D3D12_BLEND_SRC_COLOR,
        BlendFactor.OneMinusSrc => D3D12_BLEND.D3D12_BLEND_INV_SRC_COLOR,
        BlendFactor.SrcAlpha => D3D12_BLEND.D3D12_BLEND_SRC_ALPHA,
        BlendFactor.OneMinusSrcAlpha => D3D12_BLEND.D3D12_BLEND_INV_SRC_ALPHA,
        BlendFactor.Dst => D3D12_BLEND.D3D12_BLEND_DEST_COLOR,
        BlendFactor.OneMinusDst => D3D12_BLEND.D3D12_BLEND_INV_DEST_COLOR,
        BlendFactor.DstAlpha => D3D12_BLEND.D3D12_BLEND_DEST_ALPHA,
        BlendFactor.OneMinusDstAlpha => D3D12_BLEND.D3D12_BLEND_INV_DEST_ALPHA,
        BlendFactor.SrcAlphaSaturated => D3D12_BLEND.D3D12_BLEND_SRC_ALPHA_SAT,
        BlendFactor.Constant => D3D12_BLEND.D3D12_BLEND_BLEND_FACTOR,
        BlendFactor.OneMinusConstant => D3D12_BLEND.D3D12_BLEND_INV_BLEND_FACTOR,
        _ => D3D12_BLEND.D3D12_BLEND_ONE,
    };

    public static D3D12_BLEND_OP ToBlendOp(BlendOperation op) => op switch
    {
        BlendOperation.Add => D3D12_BLEND_OP.D3D12_BLEND_OP_ADD,
        BlendOperation.Subtract => D3D12_BLEND_OP.D3D12_BLEND_OP_SUBTRACT,
        BlendOperation.ReverseSubtract => D3D12_BLEND_OP.D3D12_BLEND_OP_REV_SUBTRACT,
        BlendOperation.Min => D3D12_BLEND_OP.D3D12_BLEND_OP_MIN,
        BlendOperation.Max => D3D12_BLEND_OP.D3D12_BLEND_OP_MAX,
        _ => D3D12_BLEND_OP.D3D12_BLEND_OP_ADD,
    };

    public static D3D12_STENCIL_OP ToStencilOp(StencilOperation op) => op switch
    {
        StencilOperation.Keep => D3D12_STENCIL_OP.D3D12_STENCIL_OP_KEEP,
        StencilOperation.Zero => D3D12_STENCIL_OP.D3D12_STENCIL_OP_ZERO,
        StencilOperation.Replace => D3D12_STENCIL_OP.D3D12_STENCIL_OP_REPLACE,
        StencilOperation.IncrementClamp => D3D12_STENCIL_OP.D3D12_STENCIL_OP_INCR_SAT,
        StencilOperation.DecrementClamp => D3D12_STENCIL_OP.D3D12_STENCIL_OP_DECR_SAT,
        StencilOperation.Invert => D3D12_STENCIL_OP.D3D12_STENCIL_OP_INVERT,
        StencilOperation.IncrementWrap => D3D12_STENCIL_OP.D3D12_STENCIL_OP_INCR,
        StencilOperation.DecrementWrap => D3D12_STENCIL_OP.D3D12_STENCIL_OP_DECR,
        _ => D3D12_STENCIL_OP.D3D12_STENCIL_OP_KEEP,
    };

    /// A read only storage buffer is an SRV and a read write one a UAV, which is the whole
    /// reason the RHI splits the two: DX12 cannot tell them apart from the binding alone.
    public static D3D12_DESCRIPTOR_RANGE_TYPE ToDescriptorRangeType(BindingType t) => t switch
    {
        BindingType.UniformBuffer =>
            D3D12_DESCRIPTOR_RANGE_TYPE.D3D12_DESCRIPTOR_RANGE_TYPE_CBV,
        BindingType.StorageBufferReadOnly =>
            D3D12_DESCRIPTOR_RANGE_TYPE.D3D12_DESCRIPTOR_RANGE_TYPE_SRV,
        BindingType.StorageBufferReadWrite =>
            D3D12_DESCRIPTOR_RANGE_TYPE.D3D12_DESCRIPTOR_RANGE_TYPE_UAV,
        BindingType.SampledTexture =>
            D3D12_DESCRIPTOR_RANGE_TYPE.D3D12_DESCRIPTOR_RANGE_TYPE_SRV,
        BindingType.StorageTextureReadOnly =>
            D3D12_DESCRIPTOR_RANGE_TYPE.D3D12_DESCRIPTOR_RANGE_TYPE_UAV,
        BindingType.StorageTextureReadWrite =>
            D3D12_DESCRIPTOR_RANGE_TYPE.D3D12_DESCRIPTOR_RANGE_TYPE_UAV,
        BindingType.Sampler =>
            D3D12_DESCRIPTOR_RANGE_TYPE.D3D12_DESCRIPTOR_RANGE_TYPE_SAMPLER,
        BindingType.ComparisonSampler =>
            D3D12_DESCRIPTOR_RANGE_TYPE.D3D12_DESCRIPTOR_RANGE_TYPE_SAMPLER,
        BindingType.BindlessTextures =>
            D3D12_DESCRIPTOR_RANGE_TYPE.D3D12_DESCRIPTOR_RANGE_TYPE_SRV,
        BindingType.BindlessSamplers =>
            D3D12_DESCRIPTOR_RANGE_TYPE.D3D12_DESCRIPTOR_RANGE_TYPE_SAMPLER,
        BindingType.BindlessStorageBuffers =>
            D3D12_DESCRIPTOR_RANGE_TYPE.D3D12_DESCRIPTOR_RANGE_TYPE_UAV,
        BindingType.BindlessStorageTextures =>
            D3D12_DESCRIPTOR_RANGE_TYPE.D3D12_DESCRIPTOR_RANGE_TYPE_UAV,
        BindingType.AccelerationStructure =>
            D3D12_DESCRIPTOR_RANGE_TYPE.D3D12_DESCRIPTOR_RANGE_TYPE_SRV,
        _ => D3D12_DESCRIPTOR_RANGE_TYPE.D3D12_DESCRIPTOR_RANGE_TYPE_SRV,
    };

    /// Samplers live in a heap of their own in DX12, so which bindings are samplers decides
    /// which heap a bind group's descriptors are staged into.
    public static bool IsSamplerBinding(BindingType t) =>
        (t == BindingType.Sampler) || (t == BindingType.ComparisonSampler)
            || (t == BindingType.BindlessSamplers);

    /// Strips sRGB from a DXGI format (needed for DXGI flip model swap chains).
    public static DXGI_FORMAT StripSrgb(DXGI_FORMAT f) => f switch
    {
        DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_UNORM_SRGB =>
            DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_UNORM,
        DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM_SRGB =>
            DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM,
        DXGI_FORMAT.DXGI_FORMAT_BC1_UNORM_SRGB => DXGI_FORMAT.DXGI_FORMAT_BC1_UNORM,
        DXGI_FORMAT.DXGI_FORMAT_BC2_UNORM_SRGB => DXGI_FORMAT.DXGI_FORMAT_BC2_UNORM,
        DXGI_FORMAT.DXGI_FORMAT_BC3_UNORM_SRGB => DXGI_FORMAT.DXGI_FORMAT_BC3_UNORM,
        DXGI_FORMAT.DXGI_FORMAT_BC7_UNORM_SRGB => DXGI_FORMAT.DXGI_FORMAT_BC7_UNORM,
        _ => f,
    };
}
