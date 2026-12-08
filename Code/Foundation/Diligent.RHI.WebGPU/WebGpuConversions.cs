using System;
using Wgpu;

namespace Diligent.RHI.WebGPU;

/// The RHI vocabulary in WebGPU's spelling.
///
/// Every mapping is total: an enum the backend does not know maps to the WebGPU Undefined
/// rather than to something plausible, so an unsupported format fails at creation instead of
/// drawing wrong.
///
/// Beef's switches over an enumeration needed no default arm, being exhaustive over the
/// declared values. A C# switch expression must answer for a value outside the enumeration too
/// (CS8509), so each one here ends in a `_` arm, and what it answers is the Beef's own fallback
/// rather than a guess: the Beef writes the same switches with an explicit `default`.
public static class WebGpuConversions
{
    /// The engine wide register space shift table, shared with Vulkan: CBV at 0, SRV at +100,
    /// UAV at +200, sampler at +300.
    ///
    /// Compact on purpose. WebGPU validates binding indices against maxBindingsPerBindGroup,
    /// which is 1000 in a browser, so the Vulkan style wide spacing does not fit. DXC bakes
    /// these into the SPIR-V, so a layout has to declare the same numbers. The cook time WGSL
    /// path emits compact bindings and bypasses shifting entirely.
    public const uint SrvBindingShift = 100;

    public const uint UavBindingShift = 200;

    public const uint SamplerBindingShift = 300;

    /// A label, BORROWED: WebGPU reads the bytes during the call and does not keep them.
    ///
    /// The bytes are the caller's and must be UTF-8. Beef handed a `StringView` straight
    /// through, its characters already being UTF-8 bytes; a C# `string` is UTF-16, so a caller
    /// converts first and owns the result for the length of the call. `WebGpuStrings.Utf8` is
    /// what the backend uses for that.
    public static unsafe WGPUStringView ToWgpuStringView(byte* utf8, int length) =>
        new WGPUStringView
        {
            data = utf8,
            length = (nuint)length,
        };

    /// Buffer usage, with the Map emulation's transport folded in.
    ///
    /// A CPU to GPU buffer shadows its uploads through WriteBuffer, so it needs CopyDst. A GPU
    /// to CPU one maps for real, and WebGPU validates MapRead as combinable with NOTHING but
    /// CopyDst, so that case REPLACES the usage rather than adding to it.
    public static WGPUBufferUsage ToWgpuBufferUsage(BufferUsage usage, MemoryLocation memory)
    {
        WGPUBufferUsage flags = WGPUBufferUsage.WGPUBufferUsage_None;

        if (usage.HasFlag(BufferUsage.CopySrc))
        {
            flags |= WGPUBufferUsage.WGPUBufferUsage_CopySrc;
        }

        if (usage.HasFlag(BufferUsage.CopyDst))
        {
            flags |= WGPUBufferUsage.WGPUBufferUsage_CopyDst;
        }

        if (usage.HasFlag(BufferUsage.Vertex))
        {
            flags |= WGPUBufferUsage.WGPUBufferUsage_Vertex;
        }

        if (usage.HasFlag(BufferUsage.Index))
        {
            flags |= WGPUBufferUsage.WGPUBufferUsage_Index;
        }

        if (usage.HasFlag(BufferUsage.Uniform))
        {
            flags |= WGPUBufferUsage.WGPUBufferUsage_Uniform;
        }

        if (usage.HasFlag(BufferUsage.Storage) || usage.HasFlag(BufferUsage.StorageRead))
        {
            flags |= WGPUBufferUsage.WGPUBufferUsage_Storage;
        }

        if (usage.HasFlag(BufferUsage.Indirect))
        {
            flags |= WGPUBufferUsage.WGPUBufferUsage_Indirect;
        }

        if (memory == MemoryLocation.CpuToGpu)
        {
            flags |= WGPUBufferUsage.WGPUBufferUsage_CopyDst;
        }
        else if (memory == MemoryLocation.GpuToCpu)
        {
            flags = WGPUBufferUsage.WGPUBufferUsage_MapRead
                | WGPUBufferUsage.WGPUBufferUsage_CopyDst;
        }

        return flags;
    }

    /// Texture usage. An input attachment is read as a sampled texture here, WebGPU having no
    /// subpass input of its own.
    public static WGPUTextureUsage ToWgpuTextureUsage(TextureUsage usage)
    {
        WGPUTextureUsage flags = WGPUTextureUsage.WGPUTextureUsage_None;

        if (usage.HasFlag(TextureUsage.CopySrc))
        {
            flags |= WGPUTextureUsage.WGPUTextureUsage_CopySrc;
        }

        if (usage.HasFlag(TextureUsage.CopyDst))
        {
            flags |= WGPUTextureUsage.WGPUTextureUsage_CopyDst;
        }

        if (usage.HasFlag(TextureUsage.Sampled))
        {
            flags |= WGPUTextureUsage.WGPUTextureUsage_TextureBinding;
        }

        if (usage.HasFlag(TextureUsage.Storage))
        {
            flags |= WGPUTextureUsage.WGPUTextureUsage_StorageBinding;
        }

        if (usage.HasFlag(TextureUsage.RenderTarget) || usage.HasFlag(TextureUsage.DepthStencil))
        {
            flags |= WGPUTextureUsage.WGPUTextureUsage_RenderAttachment;
        }

        if (usage.HasFlag(TextureUsage.InputAttachment))
        {
            flags |= WGPUTextureUsage.WGPUTextureUsage_TextureBinding;
        }

        return flags;
    }

    /// The stages WebGPU actually has. The mesh and ray tracing stages have no counterpart and
    /// drop out.
    public static WGPUShaderStage ToWgpuShaderStage(ShaderStage stages)
    {
        WGPUShaderStage flags = WGPUShaderStage.WGPUShaderStage_None;

        if (stages.HasFlag(ShaderStage.Vertex))
        {
            flags |= WGPUShaderStage.WGPUShaderStage_Vertex;
        }

        if (stages.HasFlag(ShaderStage.Fragment))
        {
            flags |= WGPUShaderStage.WGPUShaderStage_Fragment;
        }

        if (stages.HasFlag(ShaderStage.Compute))
        {
            flags |= WGPUShaderStage.WGPUShaderStage_Compute;
        }

        return flags;
    }

    public static WGPUColorWriteMask ToWgpuColorWriteMask(ColorWriteMask mask)
    {
        WGPUColorWriteMask flags = WGPUColorWriteMask.WGPUColorWriteMask_None;

        if (mask.HasFlag(ColorWriteMask.Red))
        {
            flags |= WGPUColorWriteMask.WGPUColorWriteMask_Red;
        }

        if (mask.HasFlag(ColorWriteMask.Green))
        {
            flags |= WGPUColorWriteMask.WGPUColorWriteMask_Green;
        }

        if (mask.HasFlag(ColorWriteMask.Blue))
        {
            flags |= WGPUColorWriteMask.WGPUColorWriteMask_Blue;
        }

        if (mask.HasFlag(ColorWriteMask.Alpha))
        {
            flags |= WGPUColorWriteMask.WGPUColorWriteMask_Alpha;
        }

        return flags;
    }

    public static WGPUTextureFormat ToWgpuTextureFormat(TextureFormat format) => format switch
    {
        TextureFormat.Undefined => WGPUTextureFormat.WGPUTextureFormat_Undefined,
        TextureFormat.R8Unorm => WGPUTextureFormat.WGPUTextureFormat_R8Unorm,
        TextureFormat.R8Snorm => WGPUTextureFormat.WGPUTextureFormat_R8Snorm,
        TextureFormat.R8Uint => WGPUTextureFormat.WGPUTextureFormat_R8Uint,
        TextureFormat.R8Sint => WGPUTextureFormat.WGPUTextureFormat_R8Sint,
        TextureFormat.R16Uint => WGPUTextureFormat.WGPUTextureFormat_R16Uint,
        TextureFormat.R16Sint => WGPUTextureFormat.WGPUTextureFormat_R16Sint,
        TextureFormat.R16Float => WGPUTextureFormat.WGPUTextureFormat_R16Float,
        TextureFormat.RG8Unorm => WGPUTextureFormat.WGPUTextureFormat_RG8Unorm,
        TextureFormat.RG8Snorm => WGPUTextureFormat.WGPUTextureFormat_RG8Snorm,
        TextureFormat.RG8Uint => WGPUTextureFormat.WGPUTextureFormat_RG8Uint,
        TextureFormat.RG8Sint => WGPUTextureFormat.WGPUTextureFormat_RG8Sint,
        TextureFormat.R32Uint => WGPUTextureFormat.WGPUTextureFormat_R32Uint,
        TextureFormat.R32Sint => WGPUTextureFormat.WGPUTextureFormat_R32Sint,
        TextureFormat.R32Float => WGPUTextureFormat.WGPUTextureFormat_R32Float,
        TextureFormat.RG16Uint => WGPUTextureFormat.WGPUTextureFormat_RG16Uint,
        TextureFormat.RG16Sint => WGPUTextureFormat.WGPUTextureFormat_RG16Sint,
        TextureFormat.RG16Float => WGPUTextureFormat.WGPUTextureFormat_RG16Float,
        TextureFormat.RGBA8Unorm => WGPUTextureFormat.WGPUTextureFormat_RGBA8Unorm,
        TextureFormat.RGBA8UnormSrgb => WGPUTextureFormat.WGPUTextureFormat_RGBA8UnormSrgb,
        TextureFormat.RGBA8Snorm => WGPUTextureFormat.WGPUTextureFormat_RGBA8Snorm,
        TextureFormat.RGBA8Uint => WGPUTextureFormat.WGPUTextureFormat_RGBA8Uint,
        TextureFormat.RGBA8Sint => WGPUTextureFormat.WGPUTextureFormat_RGBA8Sint,
        TextureFormat.BGRA8Unorm => WGPUTextureFormat.WGPUTextureFormat_BGRA8Unorm,
        TextureFormat.BGRA8UnormSrgb => WGPUTextureFormat.WGPUTextureFormat_BGRA8UnormSrgb,
        TextureFormat.RGB10A2Unorm => WGPUTextureFormat.WGPUTextureFormat_RGB10A2Unorm,
        TextureFormat.RGB10A2Uint => WGPUTextureFormat.WGPUTextureFormat_RGB10A2Uint,
        TextureFormat.RG11B10Float => WGPUTextureFormat.WGPUTextureFormat_RG11B10Ufloat,
        TextureFormat.RGB9E5Float => WGPUTextureFormat.WGPUTextureFormat_RGB9E5Ufloat,
        TextureFormat.RG32Uint => WGPUTextureFormat.WGPUTextureFormat_RG32Uint,
        TextureFormat.RG32Sint => WGPUTextureFormat.WGPUTextureFormat_RG32Sint,
        TextureFormat.RG32Float => WGPUTextureFormat.WGPUTextureFormat_RG32Float,
        TextureFormat.RGBA16Uint => WGPUTextureFormat.WGPUTextureFormat_RGBA16Uint,
        TextureFormat.RGBA16Sint => WGPUTextureFormat.WGPUTextureFormat_RGBA16Sint,
        TextureFormat.RGBA16Float => WGPUTextureFormat.WGPUTextureFormat_RGBA16Float,

        // WebGPU has no 16 bit normalised formats at all, so these two are refused rather
        // than rounded to the float ones.
        TextureFormat.RGBA16Unorm => WGPUTextureFormat.WGPUTextureFormat_Undefined,
        TextureFormat.RGBA16Snorm => WGPUTextureFormat.WGPUTextureFormat_Undefined,

        TextureFormat.RGBA32Uint => WGPUTextureFormat.WGPUTextureFormat_RGBA32Uint,
        TextureFormat.RGBA32Sint => WGPUTextureFormat.WGPUTextureFormat_RGBA32Sint,
        TextureFormat.RGBA32Float => WGPUTextureFormat.WGPUTextureFormat_RGBA32Float,
        TextureFormat.Depth16Unorm => WGPUTextureFormat.WGPUTextureFormat_Depth16Unorm,
        TextureFormat.Depth24Plus => WGPUTextureFormat.WGPUTextureFormat_Depth24Plus,
        TextureFormat.Depth24PlusStencil8 =>
            WGPUTextureFormat.WGPUTextureFormat_Depth24PlusStencil8,
        TextureFormat.Depth32Float => WGPUTextureFormat.WGPUTextureFormat_Depth32Float,
        TextureFormat.Depth32FloatStencil8 =>
            WGPUTextureFormat.WGPUTextureFormat_Depth32FloatStencil8,
        TextureFormat.Stencil8 => WGPUTextureFormat.WGPUTextureFormat_Stencil8,
        TextureFormat.BC1RGBAUnorm => WGPUTextureFormat.WGPUTextureFormat_BC1RGBAUnorm,
        TextureFormat.BC1RGBAUnormSrgb => WGPUTextureFormat.WGPUTextureFormat_BC1RGBAUnormSrgb,
        TextureFormat.BC2RGBAUnorm => WGPUTextureFormat.WGPUTextureFormat_BC2RGBAUnorm,
        TextureFormat.BC2RGBAUnormSrgb => WGPUTextureFormat.WGPUTextureFormat_BC2RGBAUnormSrgb,
        TextureFormat.BC3RGBAUnorm => WGPUTextureFormat.WGPUTextureFormat_BC3RGBAUnorm,
        TextureFormat.BC3RGBAUnormSrgb => WGPUTextureFormat.WGPUTextureFormat_BC3RGBAUnormSrgb,
        TextureFormat.BC4RUnorm => WGPUTextureFormat.WGPUTextureFormat_BC4RUnorm,
        TextureFormat.BC4RSnorm => WGPUTextureFormat.WGPUTextureFormat_BC4RSnorm,
        TextureFormat.BC5RGUnorm => WGPUTextureFormat.WGPUTextureFormat_BC5RGUnorm,
        TextureFormat.BC5RGSnorm => WGPUTextureFormat.WGPUTextureFormat_BC5RGSnorm,
        TextureFormat.BC6HRGBUfloat => WGPUTextureFormat.WGPUTextureFormat_BC6HRGBUfloat,
        TextureFormat.BC6HRGBFloat => WGPUTextureFormat.WGPUTextureFormat_BC6HRGBFloat,
        TextureFormat.BC7RGBAUnorm => WGPUTextureFormat.WGPUTextureFormat_BC7RGBAUnorm,
        TextureFormat.BC7RGBAUnormSrgb => WGPUTextureFormat.WGPUTextureFormat_BC7RGBAUnormSrgb,
        TextureFormat.ASTC4x4Unorm => WGPUTextureFormat.WGPUTextureFormat_ASTC4x4Unorm,
        TextureFormat.ASTC4x4UnormSrgb => WGPUTextureFormat.WGPUTextureFormat_ASTC4x4UnormSrgb,
        TextureFormat.ASTC5x5Unorm => WGPUTextureFormat.WGPUTextureFormat_ASTC5x5Unorm,
        TextureFormat.ASTC5x5UnormSrgb => WGPUTextureFormat.WGPUTextureFormat_ASTC5x5UnormSrgb,
        TextureFormat.ASTC6x6Unorm => WGPUTextureFormat.WGPUTextureFormat_ASTC6x6Unorm,
        TextureFormat.ASTC6x6UnormSrgb => WGPUTextureFormat.WGPUTextureFormat_ASTC6x6UnormSrgb,
        TextureFormat.ASTC8x8Unorm => WGPUTextureFormat.WGPUTextureFormat_ASTC8x8Unorm,
        TextureFormat.ASTC8x8UnormSrgb => WGPUTextureFormat.WGPUTextureFormat_ASTC8x8UnormSrgb,
        _ => WGPUTextureFormat.WGPUTextureFormat_Undefined,
    };

    public static WGPUTextureDimension ToWgpuTextureDimension(TextureDimension dimension) =>
        dimension switch
        {
            TextureDimension.Texture1D => WGPUTextureDimension.WGPUTextureDimension_1D,
            TextureDimension.Texture2D => WGPUTextureDimension.WGPUTextureDimension_2D,
            TextureDimension.Texture3D => WGPUTextureDimension.WGPUTextureDimension_3D,
            _ => WGPUTextureDimension.WGPUTextureDimension_2D,
        };

    public static WGPUTextureViewDimension ToWgpuTextureViewDimension(
        TextureViewDimension dimension) => dimension switch
        {
            TextureViewDimension.Texture1D => WGPUTextureViewDimension.WGPUTextureViewDimension_1D,

            // WebGPU has no 1D array view, so this is refused rather than flattened.
            TextureViewDimension.Texture1DArray =>
                WGPUTextureViewDimension.WGPUTextureViewDimension_Undefined,

            TextureViewDimension.Texture2D => WGPUTextureViewDimension.WGPUTextureViewDimension_2D,
            TextureViewDimension.Texture2DArray =>
                WGPUTextureViewDimension.WGPUTextureViewDimension_2DArray,
            TextureViewDimension.TextureCube =>
                WGPUTextureViewDimension.WGPUTextureViewDimension_Cube,
            TextureViewDimension.TextureCubeArray =>
                WGPUTextureViewDimension.WGPUTextureViewDimension_CubeArray,
            TextureViewDimension.Texture3D => WGPUTextureViewDimension.WGPUTextureViewDimension_3D,
            _ => WGPUTextureViewDimension.WGPUTextureViewDimension_2D,
        };

    public static WGPUTextureAspect ToWgpuTextureAspect(TextureAspect aspect) => aspect switch
    {
        TextureAspect.All => WGPUTextureAspect.WGPUTextureAspect_All,
        TextureAspect.DepthOnly => WGPUTextureAspect.WGPUTextureAspect_DepthOnly,
        TextureAspect.StencilOnly => WGPUTextureAspect.WGPUTextureAspect_StencilOnly,
        _ => WGPUTextureAspect.WGPUTextureAspect_All,
    };

    public static WGPUAddressMode ToWgpuAddressMode(AddressMode mode) => mode switch
    {
        AddressMode.Repeat => WGPUAddressMode.WGPUAddressMode_Repeat,
        AddressMode.MirrorRepeat => WGPUAddressMode.WGPUAddressMode_MirrorRepeat,
        AddressMode.ClampToEdge => WGPUAddressMode.WGPUAddressMode_ClampToEdge,
        _ => WGPUAddressMode.WGPUAddressMode_Repeat,
    };

    public static WGPUCompareFunction ToWgpuCompareFunction(CompareFunction compare) =>
        compare switch
        {
            CompareFunction.Never => WGPUCompareFunction.WGPUCompareFunction_Never,
            CompareFunction.Less => WGPUCompareFunction.WGPUCompareFunction_Less,
            CompareFunction.Equal => WGPUCompareFunction.WGPUCompareFunction_Equal,
            CompareFunction.LessEqual => WGPUCompareFunction.WGPUCompareFunction_LessEqual,
            CompareFunction.Greater => WGPUCompareFunction.WGPUCompareFunction_Greater,
            CompareFunction.NotEqual => WGPUCompareFunction.WGPUCompareFunction_NotEqual,
            CompareFunction.GreaterEqual => WGPUCompareFunction.WGPUCompareFunction_GreaterEqual,
            CompareFunction.Always => WGPUCompareFunction.WGPUCompareFunction_Always,
            _ => WGPUCompareFunction.WGPUCompareFunction_Always,
        };

    public static WGPUPrimitiveTopology ToWgpuPrimitiveTopology(PrimitiveTopology topology) =>
        topology switch
        {
            PrimitiveTopology.PointList =>
                WGPUPrimitiveTopology.WGPUPrimitiveTopology_PointList,
            PrimitiveTopology.LineList => WGPUPrimitiveTopology.WGPUPrimitiveTopology_LineList,
            PrimitiveTopology.LineStrip => WGPUPrimitiveTopology.WGPUPrimitiveTopology_LineStrip,
            PrimitiveTopology.TriangleList =>
                WGPUPrimitiveTopology.WGPUPrimitiveTopology_TriangleList,
            PrimitiveTopology.TriangleStrip =>
                WGPUPrimitiveTopology.WGPUPrimitiveTopology_TriangleStrip,
            _ => WGPUPrimitiveTopology.WGPUPrimitiveTopology_TriangleList,
        };

    public static WGPUCullMode ToWgpuCullMode(CullMode mode) => mode switch
    {
        CullMode.None => WGPUCullMode.WGPUCullMode_None,
        CullMode.Front => WGPUCullMode.WGPUCullMode_Front,
        CullMode.Back => WGPUCullMode.WGPUCullMode_Back,
        _ => WGPUCullMode.WGPUCullMode_None,
    };

    public static WGPUStencilOperation ToWgpuStencilOperation(StencilOperation op) => op switch
    {
        StencilOperation.Keep => WGPUStencilOperation.WGPUStencilOperation_Keep,
        StencilOperation.Zero => WGPUStencilOperation.WGPUStencilOperation_Zero,
        StencilOperation.Replace => WGPUStencilOperation.WGPUStencilOperation_Replace,
        StencilOperation.IncrementClamp =>
            WGPUStencilOperation.WGPUStencilOperation_IncrementClamp,
        StencilOperation.DecrementClamp =>
            WGPUStencilOperation.WGPUStencilOperation_DecrementClamp,
        StencilOperation.Invert => WGPUStencilOperation.WGPUStencilOperation_Invert,
        StencilOperation.IncrementWrap => WGPUStencilOperation.WGPUStencilOperation_IncrementWrap,
        StencilOperation.DecrementWrap => WGPUStencilOperation.WGPUStencilOperation_DecrementWrap,
        _ => WGPUStencilOperation.WGPUStencilOperation_Keep,
    };

    public static WGPUBlendFactor ToWgpuBlendFactor(BlendFactor factor) => factor switch
    {
        BlendFactor.Zero => WGPUBlendFactor.WGPUBlendFactor_Zero,
        BlendFactor.One => WGPUBlendFactor.WGPUBlendFactor_One,
        BlendFactor.Src => WGPUBlendFactor.WGPUBlendFactor_Src,
        BlendFactor.OneMinusSrc => WGPUBlendFactor.WGPUBlendFactor_OneMinusSrc,
        BlendFactor.SrcAlpha => WGPUBlendFactor.WGPUBlendFactor_SrcAlpha,
        BlendFactor.OneMinusSrcAlpha => WGPUBlendFactor.WGPUBlendFactor_OneMinusSrcAlpha,
        BlendFactor.Dst => WGPUBlendFactor.WGPUBlendFactor_Dst,
        BlendFactor.OneMinusDst => WGPUBlendFactor.WGPUBlendFactor_OneMinusDst,
        BlendFactor.DstAlpha => WGPUBlendFactor.WGPUBlendFactor_DstAlpha,
        BlendFactor.OneMinusDstAlpha => WGPUBlendFactor.WGPUBlendFactor_OneMinusDstAlpha,
        BlendFactor.SrcAlphaSaturated => WGPUBlendFactor.WGPUBlendFactor_SrcAlphaSaturated,
        BlendFactor.Constant => WGPUBlendFactor.WGPUBlendFactor_Constant,
        BlendFactor.OneMinusConstant => WGPUBlendFactor.WGPUBlendFactor_OneMinusConstant,
        _ => WGPUBlendFactor.WGPUBlendFactor_One,
    };

    public static WGPUBlendOperation ToWgpuBlendOperation(BlendOperation op) => op switch
    {
        BlendOperation.Add => WGPUBlendOperation.WGPUBlendOperation_Add,
        BlendOperation.Subtract => WGPUBlendOperation.WGPUBlendOperation_Subtract,
        BlendOperation.ReverseSubtract => WGPUBlendOperation.WGPUBlendOperation_ReverseSubtract,
        BlendOperation.Min => WGPUBlendOperation.WGPUBlendOperation_Min,
        BlendOperation.Max => WGPUBlendOperation.WGPUBlendOperation_Max,
        _ => WGPUBlendOperation.WGPUBlendOperation_Add,
    };

    public static WGPUVertexFormat ToWgpuVertexFormat(VertexFormat format) => format switch
    {
        VertexFormat.Uint8x2 => WGPUVertexFormat.WGPUVertexFormat_Uint8x2,
        VertexFormat.Uint8x4 => WGPUVertexFormat.WGPUVertexFormat_Uint8x4,
        VertexFormat.Sint8x2 => WGPUVertexFormat.WGPUVertexFormat_Sint8x2,
        VertexFormat.Sint8x4 => WGPUVertexFormat.WGPUVertexFormat_Sint8x4,
        VertexFormat.Unorm8x2 => WGPUVertexFormat.WGPUVertexFormat_Unorm8x2,
        VertexFormat.Unorm8x4 => WGPUVertexFormat.WGPUVertexFormat_Unorm8x4,
        VertexFormat.Snorm8x2 => WGPUVertexFormat.WGPUVertexFormat_Snorm8x2,
        VertexFormat.Snorm8x4 => WGPUVertexFormat.WGPUVertexFormat_Snorm8x4,
        VertexFormat.Uint16x2 => WGPUVertexFormat.WGPUVertexFormat_Uint16x2,
        VertexFormat.Uint16x4 => WGPUVertexFormat.WGPUVertexFormat_Uint16x4,
        VertexFormat.Sint16x2 => WGPUVertexFormat.WGPUVertexFormat_Sint16x2,
        VertexFormat.Sint16x4 => WGPUVertexFormat.WGPUVertexFormat_Sint16x4,
        VertexFormat.Unorm16x2 => WGPUVertexFormat.WGPUVertexFormat_Unorm16x2,
        VertexFormat.Unorm16x4 => WGPUVertexFormat.WGPUVertexFormat_Unorm16x4,
        VertexFormat.Snorm16x2 => WGPUVertexFormat.WGPUVertexFormat_Snorm16x2,
        VertexFormat.Snorm16x4 => WGPUVertexFormat.WGPUVertexFormat_Snorm16x4,
        VertexFormat.Float16x2 => WGPUVertexFormat.WGPUVertexFormat_Float16x2,
        VertexFormat.Float16x4 => WGPUVertexFormat.WGPUVertexFormat_Float16x4,
        VertexFormat.Float32 => WGPUVertexFormat.WGPUVertexFormat_Float32,
        VertexFormat.Float32x2 => WGPUVertexFormat.WGPUVertexFormat_Float32x2,
        VertexFormat.Float32x3 => WGPUVertexFormat.WGPUVertexFormat_Float32x3,
        VertexFormat.Float32x4 => WGPUVertexFormat.WGPUVertexFormat_Float32x4,
        VertexFormat.Uint32 => WGPUVertexFormat.WGPUVertexFormat_Uint32,
        VertexFormat.Uint32x2 => WGPUVertexFormat.WGPUVertexFormat_Uint32x2,
        VertexFormat.Uint32x3 => WGPUVertexFormat.WGPUVertexFormat_Uint32x3,
        VertexFormat.Uint32x4 => WGPUVertexFormat.WGPUVertexFormat_Uint32x4,
        VertexFormat.Sint32 => WGPUVertexFormat.WGPUVertexFormat_Sint32,
        VertexFormat.Sint32x2 => WGPUVertexFormat.WGPUVertexFormat_Sint32x2,
        VertexFormat.Sint32x3 => WGPUVertexFormat.WGPUVertexFormat_Sint32x3,
        VertexFormat.Sint32x4 => WGPUVertexFormat.WGPUVertexFormat_Sint32x4,
        _ => WGPUVertexFormat.WGPUVertexFormat_Float32,
    };

    public static WGPUTextureSampleType ToWgpuTextureSampleType(TextureSampleType type) =>
        type switch
        {
            TextureSampleType.Float => WGPUTextureSampleType.WGPUTextureSampleType_Float,
            TextureSampleType.UnfilterableFloat =>
                WGPUTextureSampleType.WGPUTextureSampleType_UnfilterableFloat,
            TextureSampleType.Depth => WGPUTextureSampleType.WGPUTextureSampleType_Depth,
            TextureSampleType.Uint => WGPUTextureSampleType.WGPUTextureSampleType_Uint,
            TextureSampleType.Sint => WGPUTextureSampleType.WGPUTextureSampleType_Sint,
            _ => WGPUTextureSampleType.WGPUTextureSampleType_Float,
        };

    /// DontCare becomes Clear, WebGPU having no "whatever was there" load.
    public static WGPULoadOp ToWgpuLoadOp(LoadOp op) => op switch
    {
        LoadOp.Load => WGPULoadOp.WGPULoadOp_Load,
        LoadOp.Clear => WGPULoadOp.WGPULoadOp_Clear,
        LoadOp.DontCare => WGPULoadOp.WGPULoadOp_Clear,
        _ => WGPULoadOp.WGPULoadOp_Clear,
    };

    public static WGPUPresentMode ToWgpuPresentMode(PresentMode mode) => mode switch
    {
        PresentMode.Immediate => WGPUPresentMode.WGPUPresentMode_Immediate,
        PresentMode.Mailbox => WGPUPresentMode.WGPUPresentMode_Mailbox,
        PresentMode.Fifo => WGPUPresentMode.WGPUPresentMode_Fifo,
        PresentMode.FifoRelaxed => WGPUPresentMode.WGPUPresentMode_FifoRelaxed,
        _ => WGPUPresentMode.WGPUPresentMode_Fifo,
    };

    // The two-way ones. Each names the ONE value that is not the default, so a new enum member
    // lands on the default rather than silently on the named one.

    public static WGPUFilterMode ToWgpuFilterMode(FilterMode filter) =>
        (filter == FilterMode.Nearest)
            ? WGPUFilterMode.WGPUFilterMode_Nearest
            : WGPUFilterMode.WGPUFilterMode_Linear;

    public static WGPUMipmapFilterMode ToWgpuMipmapFilterMode(MipmapFilterMode filter) =>
        (filter == MipmapFilterMode.Nearest)
            ? WGPUMipmapFilterMode.WGPUMipmapFilterMode_Nearest
            : WGPUMipmapFilterMode.WGPUMipmapFilterMode_Linear;

    public static WGPUFrontFace ToWgpuFrontFace(FrontFace face) =>
        (face == FrontFace.CCW) ? WGPUFrontFace.WGPUFrontFace_CCW : WGPUFrontFace.WGPUFrontFace_CW;

    public static WGPUVertexStepMode ToWgpuVertexStepMode(VertexStepMode mode) =>
        (mode == VertexStepMode.Instance)
            ? WGPUVertexStepMode.WGPUVertexStepMode_Instance
            : WGPUVertexStepMode.WGPUVertexStepMode_Vertex;

    public static WGPUStoreOp ToWgpuStoreOp(StoreOp op) =>
        (op == StoreOp.Store) ? WGPUStoreOp.WGPUStoreOp_Store : WGPUStoreOp.WGPUStoreOp_Discard;

    /// Where a binding actually lands, once the register space shift is applied.
    ///
    /// HLSL's register classes are what the shift encodes: a constant buffer stays put, an SRV
    /// moves up by a hundred, a UAV by two, a sampler by three. A StructuredBuffer is an SRV in
    /// HLSL terms, which is why a read only storage buffer shifts with the sampled textures
    /// rather than with the writable ones.
    ///
    /// DXC bakes these into the SPIR-V, so a layout has to declare the same numbers.
    public static uint ShiftedBinding(BindingType type, uint binding) => type switch
    {
        BindingType.UniformBuffer => binding,
        BindingType.SampledTexture or BindingType.StorageBufferReadOnly =>
            binding + SrvBindingShift,
        BindingType.StorageTextureReadOnly or BindingType.StorageTextureReadWrite
            or BindingType.StorageBufferReadWrite => binding + UavBindingShift,
        BindingType.Sampler or BindingType.ComparisonSampler => binding + SamplerBindingShift,

        // Bindless and acceleration structure bindings never reach a WebGPU layout.
        _ => binding,
    };

    /// Whether the internal blit pass can RENDER to this format, which decides whether a mip
    /// chain can be generated into it.
    ///
    /// WebGPU has no image blit, so mips are generated by drawing, and that needs a 2D colour
    /// target. This is the ALLOWLIST of WebGPU's renderable colour formats, spelled that way on
    /// purpose: as an exclusion list it forgot ASTC and the 8 bit snorm formats, so a mip
    /// chained texture in one of those had RenderAttachment widened onto it and failed at
    /// creation. A format this does not name is not blit capable.
    public static bool IsBlitCapableFormat(TextureFormat format) => format switch
    {
        TextureFormat.R8Unorm or TextureFormat.R8Uint or TextureFormat.R8Sint
            or TextureFormat.R16Uint or TextureFormat.R16Sint or TextureFormat.R16Float
            or TextureFormat.RG8Unorm or TextureFormat.RG8Uint or TextureFormat.RG8Sint
            or TextureFormat.R32Uint or TextureFormat.R32Sint or TextureFormat.R32Float
            or TextureFormat.RG16Uint or TextureFormat.RG16Sint or TextureFormat.RG16Float
            or TextureFormat.RGBA8Unorm or TextureFormat.RGBA8UnormSrgb
            or TextureFormat.RGBA8Uint or TextureFormat.RGBA8Sint
            or TextureFormat.BGRA8Unorm or TextureFormat.BGRA8UnormSrgb
            or TextureFormat.RGB10A2Unorm or TextureFormat.RGB10A2Uint
            or TextureFormat.RG32Uint or TextureFormat.RG32Sint or TextureFormat.RG32Float
            or TextureFormat.RGBA16Uint or TextureFormat.RGBA16Sint or TextureFormat.RGBA16Float
            or TextureFormat.RGBA32Uint or TextureFormat.RGBA32Sint
            or TextureFormat.RGBA32Float => true,

        // Depth and stencil, every BC and ASTC block format, the 8 bit snorm trio, RGBA16Unorm
        // and Snorm, RGB9E5 and RG11B10, which are feature gated, and Undefined.
        _ => false,
    };
}
