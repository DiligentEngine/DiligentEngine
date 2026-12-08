using System;
using Windows.Win32.Graphics.Direct3D;
using Windows.Win32.Graphics.Direct3D12;
using Windows.Win32.Graphics.Dxgi.Common;
using Xunit;

namespace Diligent.RHI.DX12.Tests;

/// The conversion tables, which need no device and so are checked here rather than through a
/// draw.
///
/// The Beef has NO DX12 suite at all, so every case in this module is new; the WebGPU
/// backend's `ConversionTests` is the template, and these make the same two claims about the
/// same kind of file. They are pure functions over enumerations, which is the easiest thing in
/// the module to check and the easiest to get quietly wrong.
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

        Sweep<TextureFormat, DXGI_FORMAT>(DxConversions.ToDxgiFormat, Outside);
        Sweep<VertexFormat, DXGI_FORMAT>(DxConversions.ToDxgiVertexFormat, Outside);
        Sweep<IndexFormat, DXGI_FORMAT>(DxConversions.ToDxgiIndexFormat, Outside);
        Sweep<TextureFormat, DXGI_FORMAT>(DxConversions.ToTypelessDepthFormat, Outside);
        Sweep<TextureFormat, DXGI_FORMAT>(DxConversions.ToTypelessColorFormat, Outside);
        Sweep<TextureFormat, DXGI_FORMAT>(DxConversions.ToDepthSrvFormat, Outside);
        Sweep<TextureFormat, DXGI_FORMAT>(DxConversions.ToStencilSrvFormat, Outside);
        Sweep<QueueType, D3D12_COMMAND_LIST_TYPE>(DxConversions.ToCommandListType, Outside);
        Sweep<MemoryLocation, D3D12_HEAP_TYPE>(DxConversions.ToHeapType, Outside);
        Sweep<TextureDimension, D3D12_RESOURCE_DIMENSION>(
            DxConversions.ToResourceDimension, Outside);
        Sweep<CompareFunction, D3D12_COMPARISON_FUNC>(
            DxConversions.ToComparisonFunc, Outside);
        Sweep<AddressMode, D3D12_TEXTURE_ADDRESS_MODE>(DxConversions.ToAddressMode, Outside);
        Sweep<PrimitiveTopology, D3D12_PRIMITIVE_TOPOLOGY_TYPE>(
            DxConversions.ToPrimitiveTopologyType, Outside);
        Sweep<PrimitiveTopology, D3D_PRIMITIVE_TOPOLOGY>(
            DxConversions.ToPrimitiveTopology, Outside);
        Sweep<CullMode, D3D12_CULL_MODE>(DxConversions.ToCullMode, Outside);
        Sweep<FillMode, D3D12_FILL_MODE>(DxConversions.ToFillMode, Outside);
        Sweep<BlendFactor, D3D12_BLEND>(DxConversions.ToBlendFactor, Outside);
        Sweep<BlendOperation, D3D12_BLEND_OP>(DxConversions.ToBlendOp, Outside);
        Sweep<StencilOperation, D3D12_STENCIL_OP>(DxConversions.ToStencilOp, Outside);
        Sweep<BindingType, D3D12_DESCRIPTOR_RANGE_TYPE>(
            DxConversions.ToDescriptorRangeType, Outside);

        // The DXGI direction answers for every format DXGI declares, which is a far larger
        // enumeration than the RHI's and the reason this one is swept the other way round.
        foreach (DXGI_FORMAT format in Enum.GetValues<DXGI_FORMAT>())
        {
            Assert.True(Enum.IsDefined(DxConversions.FromDxgiFormat(format)),
                $"{format} maps outside TextureFormat");
            Assert.True(Enum.IsDefined(DxConversions.StripSrgb(format)),
                $"{format} strips to something outside DXGI_FORMAT");
        }
    }

    /// A format DX12 genuinely lacks maps to UNKNOWN, not to a near neighbour, which is what
    /// makes an unsupported format fail at creation rather than draw wrong.
    [Fact]
    public void AFormatDx12LacksIsRefusedRatherThanRounded()
    {
        // DX12 has no block compression beyond BC: every ASTC and ETC2 format is absent, and
        // rounding one to BC would silently decode different bits as if they were the same.
        Assert.Equal(DXGI_FORMAT.DXGI_FORMAT_UNKNOWN,
            DxConversions.ToDxgiFormat(TextureFormat.ASTC4x4Unorm));
        Assert.Equal(DXGI_FORMAT.DXGI_FORMAT_UNKNOWN,
            DxConversions.ToDxgiFormat(TextureFormat.ASTC8x8UnormSrgb));

        // And UNKNOWN is what Undefined itself gives, so a zeroed desc is refused too.
        Assert.Equal(DXGI_FORMAT.DXGI_FORMAT_UNKNOWN,
            DxConversions.ToDxgiFormat(TextureFormat.Undefined));
    }

    /// Depth is the mapping most easily got wrong, because ONE RHI format needs three
    /// different DXGI formats: typeless for the resource, a depth format for the DSV, and a
    /// colour format for a shader read. Getting these confused is a device removal, not a
    /// wrong pixel.
    [Fact]
    public void ADepthFormatIsTypelessOnTheResourceAndTypedOnItsViews()
    {
        // 32 bit float depth.
        Assert.Equal(DXGI_FORMAT.DXGI_FORMAT_R32_TYPELESS,
            DxConversions.ToTypelessDepthFormat(TextureFormat.Depth32Float));
        Assert.Equal(DXGI_FORMAT.DXGI_FORMAT_D32_FLOAT,
            DxConversions.ToDxgiFormat(TextureFormat.Depth32Float));
        Assert.Equal(DXGI_FORMAT.DXGI_FORMAT_R32_FLOAT,
            DxConversions.ToDepthSrvFormat(TextureFormat.Depth32Float));

        // 24 bit depth with stencil, whose SRV formats mask out the OTHER plane: X8 on the
        // depth read, X24 on the stencil read.
        Assert.Equal(DXGI_FORMAT.DXGI_FORMAT_R24G8_TYPELESS,
            DxConversions.ToTypelessDepthFormat(TextureFormat.Depth24PlusStencil8));
        Assert.Equal(DXGI_FORMAT.DXGI_FORMAT_D24_UNORM_S8_UINT,
            DxConversions.ToDxgiFormat(TextureFormat.Depth24PlusStencil8));
        Assert.Equal(DXGI_FORMAT.DXGI_FORMAT_R24_UNORM_X8_TYPELESS,
            DxConversions.ToDepthSrvFormat(TextureFormat.Depth24PlusStencil8));
        Assert.Equal(DXGI_FORMAT.DXGI_FORMAT_X24_TYPELESS_G8_UINT,
            DxConversions.ToStencilSrvFormat(TextureFormat.Depth24PlusStencil8));

        // Depth24Plus has no stencil of its own, but shares DX12's packed format: the only
        // 24 bit depth DX12 has IS D24_UNORM_S8_UINT, so the twins are deliberately equal.
        Assert.Equal(DxConversions.ToDxgiFormat(TextureFormat.Depth24Plus),
            DxConversions.ToDxgiFormat(TextureFormat.Depth24PlusStencil8));

        // A colour format passes through all three untouched: only depth is special cased.
        Assert.Equal(DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_UNORM,
            DxConversions.ToTypelessDepthFormat(TextureFormat.RGBA8Unorm));
        Assert.Equal(DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_UNORM,
            DxConversions.ToDepthSrvFormat(TextureFormat.RGBA8Unorm));
    }

    /// An sRGB twin and its UNORM twin must share ONE typeless family, or a texture declaring
    /// AlternateViewFormat cannot have views of both over the same resource.
    [Fact]
    public void AnSrgbTwinAndItsUnormTwinShareOneTypelessFamily()
    {
        (TextureFormat Plain, TextureFormat Srgb)[] twins =
        [
            (TextureFormat.RGBA8Unorm, TextureFormat.RGBA8UnormSrgb),
            (TextureFormat.BGRA8Unorm, TextureFormat.BGRA8UnormSrgb),
            (TextureFormat.BC1RGBAUnorm, TextureFormat.BC1RGBAUnormSrgb),
            (TextureFormat.BC2RGBAUnorm, TextureFormat.BC2RGBAUnormSrgb),
            (TextureFormat.BC3RGBAUnorm, TextureFormat.BC3RGBAUnormSrgb),
            (TextureFormat.BC7RGBAUnorm, TextureFormat.BC7RGBAUnormSrgb),
        ];

        foreach ((TextureFormat plain, TextureFormat srgb) in twins)
        {
            DXGI_FORMAT family = DxConversions.ToTypelessColorFormat(plain);
            Assert.Equal(family, DxConversions.ToTypelessColorFormat(srgb));
            Assert.NotEqual(DXGI_FORMAT.DXGI_FORMAT_UNKNOWN, family);

            // And stripping sRGB off the typed sRGB format gives the plain twin, which is what
            // a flip model swap chain needs: it refuses an sRGB back buffer format outright.
            Assert.Equal(DxConversions.ToDxgiFormat(plain),
                DxConversions.StripSrgb(DxConversions.ToDxgiFormat(srgb)));
        }

        // A format with no sRGB twin has no typeless family either: it passes through as
        // itself rather than becoming typeless for nothing.
        Assert.Equal(DXGI_FORMAT.DXGI_FORMAT_R32G32B32A32_FLOAT,
            DxConversions.ToTypelessColorFormat(TextureFormat.RGBA32Float));
        Assert.Equal(DXGI_FORMAT.DXGI_FORMAT_R32G32B32A32_FLOAT,
            DxConversions.StripSrgb(DXGI_FORMAT.DXGI_FORMAT_R32G32B32A32_FLOAT));
    }

    /// The format pair is NOT a bijection, and the narrow half is deliberate: only the swap
    /// chain's candidate formats come back from DXGI.
    [Fact]
    public void TheDxgiDirectionAnswersForTheSwapChainsCandidatesAndUndefinedOtherwise()
    {
        TextureFormat[] candidates =
        [
            TextureFormat.RGBA8Unorm,
            TextureFormat.RGBA8UnormSrgb,
            TextureFormat.BGRA8Unorm,
            TextureFormat.BGRA8UnormSrgb,
            TextureFormat.RGBA16Float,
            TextureFormat.RGB10A2Unorm,
            TextureFormat.RGBA32Float,
        ];

        foreach (TextureFormat format in candidates)
        {
            Assert.Equal(format,
                DxConversions.FromDxgiFormat(DxConversions.ToDxgiFormat(format)));
        }

        // Anything else is Undefined rather than a guess, which is why the round trip above is
        // asserted only for the candidates.
        Assert.Equal(TextureFormat.Undefined,
            DxConversions.FromDxgiFormat(DXGI_FORMAT.DXGI_FORMAT_R8_UNORM));
        Assert.Equal(TextureFormat.Undefined,
            DxConversions.FromDxgiFormat(DXGI_FORMAT.DXGI_FORMAT_UNKNOWN));
    }

    /// D3D12_FILTER names all three filters in ONE enumerator, so the mapping is a lookup over
    /// eight combinations rather than a composition, and each has a comparison twin.
    [Fact]
    public void EveryFilterCombinationHasItsOwnEnumeratorAndAComparisonTwin()
    {
        FilterMode[] modes = [FilterMode.Nearest, FilterMode.Linear];
        MipmapFilterMode[] mips = [MipmapFilterMode.Nearest, MipmapFilterMode.Linear];

        System.Collections.Generic.HashSet<D3D12_FILTER> plain = [];
        System.Collections.Generic.HashSet<D3D12_FILTER> comparison = [];

        foreach (FilterMode min in modes)
        {
            foreach (FilterMode mag in modes)
            {
                foreach (MipmapFilterMode mip in mips)
                {
                    D3D12_FILTER withoutCompare =
                        DxConversions.ToFilter(min, mag, mip, false);
                    D3D12_FILTER withCompare = DxConversions.ToFilter(min, mag, mip, true);

                    Assert.True(Enum.IsDefined(withoutCompare));
                    Assert.True(Enum.IsDefined(withCompare));
                    Assert.NotEqual(withoutCompare, withCompare);

                    Assert.True(plain.Add(withoutCompare),
                        $"min={min} mag={mag} mip={mip} repeats a filter");
                    Assert.True(comparison.Add(withCompare),
                        $"min={min} mag={mag} mip={mip} repeats a comparison filter");
                }
            }
        }

        // Eight combinations, eight distinct enumerators, twice over.
        Assert.Equal(8, plain.Count);
        Assert.Equal(8, comparison.Count);

        // The two corners, spelled out: all point and all linear.
        Assert.Equal(D3D12_FILTER.D3D12_FILTER_MIN_MAG_MIP_POINT,
            DxConversions.ToFilter(FilterMode.Nearest, FilterMode.Nearest,
                MipmapFilterMode.Nearest, false));
        Assert.Equal(D3D12_FILTER.D3D12_FILTER_COMPARISON_MIN_MAG_MIP_LINEAR,
            DxConversions.ToFilter(FilterMode.Linear, FilterMode.Linear,
                MipmapFilterMode.Linear, true));
    }

    /// Which range type a binding takes is what decides the root signature, and the read only
    /// against read write split is the reason the RHI has two storage binding types at all:
    /// DX12 cannot tell them apart from the binding otherwise.
    [Fact]
    public void AReadOnlyStorageBindingIsAnSrvAndAReadWriteOneAUav()
    {
        Assert.Equal(D3D12_DESCRIPTOR_RANGE_TYPE.D3D12_DESCRIPTOR_RANGE_TYPE_SRV,
            DxConversions.ToDescriptorRangeType(BindingType.StorageBufferReadOnly));
        Assert.Equal(D3D12_DESCRIPTOR_RANGE_TYPE.D3D12_DESCRIPTOR_RANGE_TYPE_UAV,
            DxConversions.ToDescriptorRangeType(BindingType.StorageBufferReadWrite));

        // A uniform buffer is the only CBV.
        Assert.Equal(D3D12_DESCRIPTOR_RANGE_TYPE.D3D12_DESCRIPTOR_RANGE_TYPE_CBV,
            DxConversions.ToDescriptorRangeType(BindingType.UniformBuffer));

        // An acceleration structure is read through an SRV, not a type of its own.
        Assert.Equal(D3D12_DESCRIPTOR_RANGE_TYPE.D3D12_DESCRIPTOR_RANGE_TYPE_SRV,
            DxConversions.ToDescriptorRangeType(BindingType.AccelerationStructure));

        // A read only STORAGE TEXTURE is still a UAV, unlike the buffer: DX12 has no read only
        // unordered access view, so the asymmetry with StorageBufferReadOnly is deliberate.
        Assert.Equal(D3D12_DESCRIPTOR_RANGE_TYPE.D3D12_DESCRIPTOR_RANGE_TYPE_UAV,
            DxConversions.ToDescriptorRangeType(BindingType.StorageTextureReadOnly));
    }

    /// Samplers live in a heap of their own, so IsSamplerBinding must agree exactly with which
    /// bindings map to the SAMPLER range type, or a bind group stages descriptors into the
    /// wrong heap.
    [Fact]
    public void IsSamplerBindingAgreesWithTheSamplerRangeType()
    {
        foreach (BindingType type in Enum.GetValues<BindingType>())
        {
            bool isSamplerRange =
                DxConversions.ToDescriptorRangeType(type)
                    == D3D12_DESCRIPTOR_RANGE_TYPE.D3D12_DESCRIPTOR_RANGE_TYPE_SAMPLER;

            Assert.Equal(isSamplerRange, DxConversions.IsSamplerBinding(type));
        }

        // The three it must answer yes for, named rather than inferred from the loop.
        Assert.True(DxConversions.IsSamplerBinding(BindingType.Sampler));
        Assert.True(DxConversions.IsSamplerBinding(BindingType.ComparisonSampler));
        Assert.True(DxConversions.IsSamplerBinding(BindingType.BindlessSamplers));
        Assert.False(DxConversions.IsSamplerBinding(BindingType.SampledTexture));
    }

    /// A strip shares its topology TYPE with its list but not its topology, which is why there
    /// are two mappings: the pipeline takes the type and the command list the topology.
    [Fact]
    public void AStripSharesItsTopologyTypeWithItsListButNotItsTopology()
    {
        Assert.Equal(DxConversions.ToPrimitiveTopologyType(PrimitiveTopology.TriangleList),
            DxConversions.ToPrimitiveTopologyType(PrimitiveTopology.TriangleStrip));
        Assert.Equal(DxConversions.ToPrimitiveTopologyType(PrimitiveTopology.LineList),
            DxConversions.ToPrimitiveTopologyType(PrimitiveTopology.LineStrip));

        Assert.NotEqual(DxConversions.ToPrimitiveTopology(PrimitiveTopology.TriangleList),
            DxConversions.ToPrimitiveTopology(PrimitiveTopology.TriangleStrip));
        Assert.NotEqual(DxConversions.ToPrimitiveTopology(PrimitiveTopology.LineList),
            DxConversions.ToPrimitiveTopology(PrimitiveTopology.LineStrip));

        // A point list is its own type, and the only one of the three.
        Assert.Equal(D3D12_PRIMITIVE_TOPOLOGY_TYPE.D3D12_PRIMITIVE_TOPOLOGY_TYPE_POINT,
            DxConversions.ToPrimitiveTopologyType(PrimitiveTopology.PointList));
    }

    /// A heap type is what makes a buffer host visible, so the three memory locations must land
    /// on three different heaps and Auto on a named one rather than on whatever is first.
    [Fact]
    public void EachMemoryLocationLandsOnTheHeapThatGivesItsAccess()
    {
        Assert.Equal(D3D12_HEAP_TYPE.D3D12_HEAP_TYPE_DEFAULT,
            DxConversions.ToHeapType(MemoryLocation.GpuOnly));
        Assert.Equal(D3D12_HEAP_TYPE.D3D12_HEAP_TYPE_UPLOAD,
            DxConversions.ToHeapType(MemoryLocation.CpuToGpu));
        Assert.Equal(D3D12_HEAP_TYPE.D3D12_HEAP_TYPE_READBACK,
            DxConversions.ToHeapType(MemoryLocation.GpuToCpu));

        // Auto means the device chooses, and DEFAULT is that choice: a resource with no stated
        // host access. Asserted so it cannot drift into UPLOAD, which would make every Auto
        // buffer host visible and slow without anything failing.
        Assert.Equal(D3D12_HEAP_TYPE.D3D12_HEAP_TYPE_DEFAULT,
            DxConversions.ToHeapType(MemoryLocation.Auto));
    }

    /// Resource flags are a set, not a mapping, so the cases are what each usage contributes
    /// and what the absence of a usage does not.
    [Fact]
    public void ResourceFlagsFollowTheUsagesThatNeedThem()
    {
        // Nothing asked for, nothing granted: a sampled only texture must NOT be allowed as a
        // render target, since the flag costs alignment and forbids some formats.
        Assert.Equal(D3D12_RESOURCE_FLAGS.D3D12_RESOURCE_FLAG_NONE,
            DxConversions.ToTextureResourceFlags(TextureUsage.Sampled
                | TextureUsage.CopySrc | TextureUsage.CopyDst));

        Assert.Equal(D3D12_RESOURCE_FLAGS.D3D12_RESOURCE_FLAG_ALLOW_RENDER_TARGET,
            DxConversions.ToTextureResourceFlags(TextureUsage.RenderTarget));
        Assert.Equal(D3D12_RESOURCE_FLAGS.D3D12_RESOURCE_FLAG_ALLOW_DEPTH_STENCIL,
            DxConversions.ToTextureResourceFlags(TextureUsage.DepthStencil));
        Assert.Equal(D3D12_RESOURCE_FLAGS.D3D12_RESOURCE_FLAG_ALLOW_UNORDERED_ACCESS,
            DxConversions.ToTextureResourceFlags(TextureUsage.Storage));

        // They accumulate rather than replace.
        Assert.Equal(
            D3D12_RESOURCE_FLAGS.D3D12_RESOURCE_FLAG_ALLOW_RENDER_TARGET
                | D3D12_RESOURCE_FLAGS.D3D12_RESOURCE_FLAG_ALLOW_UNORDERED_ACCESS,
            DxConversions.ToTextureResourceFlags(TextureUsage.RenderTarget
                | TextureUsage.Storage | TextureUsage.Sampled));

        // A buffer has only the one flag to grant, and BOTH usages grant it: scratch is
        // written by the acceleration structure build, which is a UAV write.
        Assert.Equal(D3D12_RESOURCE_FLAGS.D3D12_RESOURCE_FLAG_NONE,
            DxConversions.ToBufferResourceFlags(BufferUsage.Uniform | BufferUsage.Vertex));
        Assert.Equal(D3D12_RESOURCE_FLAGS.D3D12_RESOURCE_FLAG_ALLOW_UNORDERED_ACCESS,
            DxConversions.ToBufferResourceFlags(BufferUsage.Storage));
        Assert.Equal(D3D12_RESOURCE_FLAGS.D3D12_RESOURCE_FLAG_ALLOW_UNORDERED_ACCESS,
            DxConversions.ToBufferResourceFlags(BufferUsage.AccelStructScratch));
    }

    /// Each queue type takes the command list type that can do its work, and a graphics list
    /// is NOT a fallback for the others: a copy queue rejects a direct list outright.
    [Fact]
    public void EachQueueTypeTakesItsOwnCommandListType()
    {
        Assert.Equal(D3D12_COMMAND_LIST_TYPE.D3D12_COMMAND_LIST_TYPE_DIRECT,
            DxConversions.ToCommandListType(QueueType.Graphics));
        Assert.Equal(D3D12_COMMAND_LIST_TYPE.D3D12_COMMAND_LIST_TYPE_COMPUTE,
            DxConversions.ToCommandListType(QueueType.Compute));
        Assert.Equal(D3D12_COMMAND_LIST_TYPE.D3D12_COMMAND_LIST_TYPE_COPY,
            DxConversions.ToCommandListType(QueueType.Transfer));
    }

    /// Sweeps one mapping: it answers for every declared value of its source enumeration, and
    /// for a value outside it, with something the target enumeration declares.
    private static void Sweep<TEnum, TDx>(Func<TEnum, TDx> map, uint outside)
        where TEnum : struct, Enum
        where TDx : struct, Enum
    {
        foreach (TEnum value in Enum.GetValues<TEnum>())
        {
            TDx answer = map(value);
            Assert.True(Enum.IsDefined(answer),
                $"{typeof(TEnum).Name}.{value} maps outside {typeof(TDx).Name}");
        }

        TEnum stray = (TEnum)Enum.ToObject(typeof(TEnum), outside);
        Assert.True(Enum.IsDefined(map(stray)),
            $"a {typeof(TEnum).Name} outside the enumeration maps outside {typeof(TDx).Name}");
    }
}
