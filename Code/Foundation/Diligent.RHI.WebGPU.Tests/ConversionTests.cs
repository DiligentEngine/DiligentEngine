using System;
using System.Collections.Generic;
using System.Linq;
using Wgpu;
using Xunit;

namespace Diligent.RHI.WebGPU.Tests;

/// The conversion tables, which need no device and so are checked here rather than through a
/// draw.
///
/// The Beef has no suite for these: every one of its WebGPU cases needs a live adapter, so a
/// wrong mapping showed up as a failed creation somewhere downstream. They are pure functions
/// over enumerations, which is the easiest thing in the module to check and the easiest to get
/// quietly wrong, so they get their own cases in the port.
///
/// What is asserted is the two claims the file itself makes: that every mapping is TOTAL, so an
/// unknown value lands on a refusal or a named fallback rather than on something plausible; and
/// that the blit allowlist is an allowlist.
public sealed class ConversionTests
{
    /// Each mapping answers for every declared RHI value, and for a value outside the
    /// enumeration, without throwing. That is the "total" claim, swept rather than trusted.
    [Fact]
    public void EveryMappingAnswersForEveryValueAndForOneOutsideTheEnumeration()
    {
        // A value no RHI enumeration declares, which is what the `_` arm exists for. Beef's
        // switches were exhaustive over the declared values and needed no default; C# must
        // answer for this one too, so the fallbacks are reachable code and are checked.
        const uint Outside = 9999;

        Sweep<TextureFormat, WGPUTextureFormat>(WebGpuConversions.ToWgpuTextureFormat, Outside);
        Sweep<TextureDimension, WGPUTextureDimension>(
            WebGpuConversions.ToWgpuTextureDimension, Outside);
        Sweep<TextureViewDimension, WGPUTextureViewDimension>(
            WebGpuConversions.ToWgpuTextureViewDimension, Outside);
        Sweep<TextureAspect, WGPUTextureAspect>(WebGpuConversions.ToWgpuTextureAspect, Outside);
        Sweep<AddressMode, WGPUAddressMode>(WebGpuConversions.ToWgpuAddressMode, Outside);
        Sweep<CompareFunction, WGPUCompareFunction>(
            WebGpuConversions.ToWgpuCompareFunction, Outside);
        Sweep<PrimitiveTopology, WGPUPrimitiveTopology>(
            WebGpuConversions.ToWgpuPrimitiveTopology, Outside);
        Sweep<CullMode, WGPUCullMode>(WebGpuConversions.ToWgpuCullMode, Outside);
        Sweep<StencilOperation, WGPUStencilOperation>(
            WebGpuConversions.ToWgpuStencilOperation, Outside);
        Sweep<BlendFactor, WGPUBlendFactor>(WebGpuConversions.ToWgpuBlendFactor, Outside);
        Sweep<BlendOperation, WGPUBlendOperation>(WebGpuConversions.ToWgpuBlendOperation, Outside);
        Sweep<VertexFormat, WGPUVertexFormat>(WebGpuConversions.ToWgpuVertexFormat, Outside);
        Sweep<TextureSampleType, WGPUTextureSampleType>(
            WebGpuConversions.ToWgpuTextureSampleType, Outside);
        Sweep<LoadOp, WGPULoadOp>(WebGpuConversions.ToWgpuLoadOp, Outside);
        Sweep<PresentMode, WGPUPresentMode>(WebGpuConversions.ToWgpuPresentMode, Outside);
    }

    /// The formats WebGPU genuinely lacks map to Undefined, not to a near neighbour. That is
    /// what makes an unsupported format fail at creation rather than draw wrong, which is the
    /// whole reason the mappings are total.
    [Fact]
    public void AFormatWebGpuLacksIsRefusedRatherThanRounded()
    {
        // There are no 16 bit normalised formats in WebGPU at all.
        Assert.Equal(WGPUTextureFormat.WGPUTextureFormat_Undefined,
            WebGpuConversions.ToWgpuTextureFormat(TextureFormat.RGBA16Unorm));
        Assert.Equal(WGPUTextureFormat.WGPUTextureFormat_Undefined,
            WebGpuConversions.ToWgpuTextureFormat(TextureFormat.RGBA16Snorm));

        // And no 1D array view.
        Assert.Equal(WGPUTextureViewDimension.WGPUTextureViewDimension_Undefined,
            WebGpuConversions.ToWgpuTextureViewDimension(TextureViewDimension.Texture1DArray));

        // Undefined in means Undefined out, rather than the fallback a stray value gets.
        Assert.Equal(WGPUTextureFormat.WGPUTextureFormat_Undefined,
            WebGpuConversions.ToWgpuTextureFormat(TextureFormat.Undefined));
    }

    /// DontCare becomes Clear, WebGPU having no "whatever was there" load, and a discard store
    /// is the one that is not Store.
    [Fact]
    public void TheAttachmentOperationsCollapseOntoWhatWebGpuHas()
    {
        Assert.Equal(WGPULoadOp.WGPULoadOp_Clear, WebGpuConversions.ToWgpuLoadOp(LoadOp.DontCare));
        Assert.Equal(WGPULoadOp.WGPULoadOp_Load, WebGpuConversions.ToWgpuLoadOp(LoadOp.Load));
        Assert.Equal(WGPUStoreOp.WGPUStoreOp_Store,
            WebGpuConversions.ToWgpuStoreOp(StoreOp.Store));
        // DontCare is the only other value, and WebGPU's name for it is Discard.
        Assert.Equal(WGPUStoreOp.WGPUStoreOp_Discard,
            WebGpuConversions.ToWgpuStoreOp(StoreOp.DontCare));
    }

    /// A GPU to CPU buffer REPLACES its usage rather than adding to it, because WebGPU
    /// validates MapRead as combinable with nothing but CopyDst. Adding would be refused at
    /// creation.
    [Fact]
    public void AReadbackBufferReplacesItsUsageRatherThanAddingToIt()
    {
        WGPUBufferUsage readback = WebGpuConversions.ToWgpuBufferUsage(
            BufferUsage.CopyDst | BufferUsage.Vertex | BufferUsage.Uniform,
            MemoryLocation.GpuToCpu);

        Assert.Equal(WGPUBufferUsage.WGPUBufferUsage_MapRead
            | WGPUBufferUsage.WGPUBufferUsage_CopyDst, readback);

        // Vertex and Uniform are GONE, which is the point: they would make MapRead invalid.
        Assert.False(readback.HasFlag(WGPUBufferUsage.WGPUBufferUsage_Vertex));
        Assert.False(readback.HasFlag(WGPUBufferUsage.WGPUBufferUsage_Uniform));

        // An upload buffer ADDS CopyDst instead, its uploads going through WriteBuffer.
        WGPUBufferUsage upload = WebGpuConversions.ToWgpuBufferUsage(
            BufferUsage.Vertex, MemoryLocation.CpuToGpu);
        Assert.True(upload.HasFlag(WGPUBufferUsage.WGPUBufferUsage_Vertex));
        Assert.True(upload.HasFlag(WGPUBufferUsage.WGPUBufferUsage_CopyDst));

        // A device local buffer takes neither.
        WGPUBufferUsage local = WebGpuConversions.ToWgpuBufferUsage(
            BufferUsage.Vertex, MemoryLocation.GpuOnly);
        Assert.Equal(WGPUBufferUsage.WGPUBufferUsage_Vertex, local);
    }

    /// Both storage spellings reach WebGPU's one storage usage, and an input attachment is read
    /// as a sampled texture, WebGPU having no subpass input.
    [Fact]
    public void TheUsagesWebGpuMergesAreMerged()
    {
        Assert.True(WebGpuConversions.ToWgpuBufferUsage(BufferUsage.StorageRead,
            MemoryLocation.GpuOnly).HasFlag(WGPUBufferUsage.WGPUBufferUsage_Storage));
        Assert.True(WebGpuConversions.ToWgpuBufferUsage(BufferUsage.Storage,
            MemoryLocation.GpuOnly).HasFlag(WGPUBufferUsage.WGPUBufferUsage_Storage));

        Assert.True(WebGpuConversions.ToWgpuTextureUsage(TextureUsage.InputAttachment)
            .HasFlag(WGPUTextureUsage.WGPUTextureUsage_TextureBinding));

        // A depth target and a colour target both want RenderAttachment.
        Assert.True(WebGpuConversions.ToWgpuTextureUsage(TextureUsage.DepthStencil)
            .HasFlag(WGPUTextureUsage.WGPUTextureUsage_RenderAttachment));
        Assert.True(WebGpuConversions.ToWgpuTextureUsage(TextureUsage.RenderTarget)
            .HasFlag(WGPUTextureUsage.WGPUTextureUsage_RenderAttachment));
    }

    /// The stages WebGPU does not have drop out rather than landing on a stage it does, which
    /// would bind a mesh shader's resources to the vertex stage.
    [Fact]
    public void AStageWebGpuLacksDropsOut()
    {
        Assert.Equal(WGPUShaderStage.WGPUShaderStage_None,
            WebGpuConversions.ToWgpuShaderStage(ShaderStage.Mesh));

        Assert.Equal(WGPUShaderStage.WGPUShaderStage_Vertex
            | WGPUShaderStage.WGPUShaderStage_Fragment,
            WebGpuConversions.ToWgpuShaderStage(ShaderStage.Vertex | ShaderStage.Fragment));

        // A mix keeps what WebGPU has and silently loses the rest, which is what the backend
        // wants: the binding is still visible where it can be.
        Assert.Equal(WGPUShaderStage.WGPUShaderStage_Compute,
            WebGpuConversions.ToWgpuShaderStage(ShaderStage.Compute | ShaderStage.Mesh));
    }

    /// The register space shift table, which DXC bakes into the SPIR-V: a layout has to declare
    /// the same numbers or nothing binds.
    ///
    /// A read only storage buffer is a StructuredBuffer in HLSL, which is an SRV, so it shifts
    /// with the sampled textures and NOT with the writable ones. That is the one a reader gets
    /// wrong.
    [Fact]
    public void TheBindingShiftFollowsHlslRegisterClasses()
    {
        Assert.Equal(3u, WebGpuConversions.ShiftedBinding(BindingType.UniformBuffer, 3));

        Assert.Equal(103u, WebGpuConversions.ShiftedBinding(BindingType.SampledTexture, 3));
        Assert.Equal(103u,
            WebGpuConversions.ShiftedBinding(BindingType.StorageBufferReadOnly, 3));

        Assert.Equal(203u,
            WebGpuConversions.ShiftedBinding(BindingType.StorageBufferReadWrite, 3));
        Assert.Equal(203u,
            WebGpuConversions.ShiftedBinding(BindingType.StorageTextureReadOnly, 3));
        Assert.Equal(203u,
            WebGpuConversions.ShiftedBinding(BindingType.StorageTextureReadWrite, 3));

        Assert.Equal(303u, WebGpuConversions.ShiftedBinding(BindingType.Sampler, 3));
        Assert.Equal(303u, WebGpuConversions.ShiftedBinding(BindingType.ComparisonSampler, 3));

        // Bindless and acceleration structures never reach a WebGPU layout, so they are not
        // shifted at all rather than shifted somewhere arbitrary.
        Assert.Equal(3u, WebGpuConversions.ShiftedBinding(BindingType.BindlessTextures, 3));
        Assert.Equal(3u, WebGpuConversions.ShiftedBinding(BindingType.AccelerationStructure, 3));

        // The shifts stay inside maxBindingsPerBindGroup, which is 1000 in a browser. That is
        // why they are 100 apart rather than Vulkan's wide spacing.
        Assert.True(WebGpuConversions.SamplerBindingShift < 1000);
        Assert.Equal(100u, WebGpuConversions.SrvBindingShift);
        Assert.Equal(200u, WebGpuConversions.UavBindingShift);
        Assert.Equal(300u, WebGpuConversions.SamplerBindingShift);
    }

    /// The blit allowlist is an ALLOWLIST, which is the bug it was written to fix: as an
    /// exclusion list it forgot ASTC and the 8 bit snorm formats, so a mip chained texture in
    /// one of those had RenderAttachment widened onto it and failed at creation.
    ///
    /// Every format it admits must also be one WebGPU has, or the allowlist would admit a
    /// format that cannot even be created.
    [Fact]
    public void TheBlitAllowlistAdmitsOnlyRenderableColourFormats()
    {
        List<TextureFormat> admitted = Enum.GetValues<TextureFormat>()
            .Where(WebGpuConversions.IsBlitCapableFormat).ToList();

        Assert.NotEmpty(admitted);

        foreach (TextureFormat format in admitted)
        {
            // Admitted, so WebGPU must have it.
            Assert.NotEqual(WGPUTextureFormat.WGPUTextureFormat_Undefined,
                WebGpuConversions.ToWgpuTextureFormat(format));
        }

        // What must NOT be admitted, named rather than left to the sweep: the block formats a
        // render pass cannot target, the depth formats, and the two the exclusion list missed.
        foreach (TextureFormat refused in (TextureFormat[])[
            TextureFormat.Undefined,
            TextureFormat.BC1RGBAUnorm,
            TextureFormat.BC7RGBAUnormSrgb,
            TextureFormat.ASTC4x4Unorm,
            TextureFormat.ASTC8x8UnormSrgb,
            TextureFormat.R8Snorm,
            TextureFormat.RG8Snorm,
            TextureFormat.RGBA8Snorm,
            TextureFormat.RGBA16Unorm,
            TextureFormat.RGB9E5Float,
            TextureFormat.RG11B10Float,
            TextureFormat.Depth32Float,
            TextureFormat.Depth24PlusStencil8,
            TextureFormat.Stencil8])
        {
            Assert.False(WebGpuConversions.IsBlitCapableFormat(refused),
                $"{refused} is not a renderable colour format and must not be blit capable");
        }
    }

    /// The version word is read from the library rather than from a constant, so this is the
    /// one place the spelling is checked.
    [Fact]
    public void TheLabelViewCarriesThePointerAndLengthItWasGiven()
    {
        ReadOnlySpan<byte> utf8 = "forward.depth"u8;
        unsafe
        {
            fixed (byte* first = utf8)
            {
                WGPUStringView view = WebGpuConversions.ToWgpuStringView(first, utf8.Length);
                Assert.True(view.data == first);
                Assert.Equal((nuint)13, view.length);
            }
        }
    }

    /// Calls `map` with every declared value of `TEnum` and with one outside it, and asserts
    /// each answer is a declared value of the WebGPU enumeration.
    ///
    /// An answer outside the WebGPU enumeration would be a mapping that built its result rather
    /// than naming one, which is how a fallback ends up as a plausible wrong value.
    private static void Sweep<TEnum, TWgpu>(Func<TEnum, TWgpu> map, uint outside)
        where TEnum : struct, Enum
        where TWgpu : struct, Enum
    {
        foreach (TEnum value in Enum.GetValues<TEnum>())
        {
            TWgpu answer = map(value);
            Assert.True(Enum.IsDefined(answer),
                $"{typeof(TEnum).Name}.{value} maps outside {typeof(TWgpu).Name}");
        }

        TEnum stray = (TEnum)Enum.ToObject(typeof(TEnum), outside);
        Assert.True(Enum.IsDefined(map(stray)),
            $"a {typeof(TEnum).Name} outside the enumeration maps outside {typeof(TWgpu).Name}");
    }
}
