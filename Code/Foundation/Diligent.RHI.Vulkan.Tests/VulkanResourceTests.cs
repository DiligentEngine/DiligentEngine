using System;
using Diligent.RHI;
using Diligent.RHI.Vulkan;
using Xunit;

namespace Diligent.RHI.Vulkan.Tests;

/// Resources created on the real device.
///
/// These do not stand in for anything: a buffer here is device memory, and a mapped write
/// that reads back is proof the allocation and the mapping are right.
[Collection("Vulkan")]
public unsafe class VulkanResourceTests : IClassFixture<VulkanDeviceFixture>
{
    private readonly VulkanDeviceFixture m_fixture;

    public VulkanResourceTests(VulkanDeviceFixture fixture) => m_fixture = fixture;

    /// The device reports the MSAA counts the hardware actually has, for BOTH colour and
    /// depth.
    ///
    /// The intersection matters: a device offering 8x colour with 4x depth cannot run an 8x
    /// scene pass, and reporting the colour limit alone would fail later at texture creation
    /// instead of here. A backend that never overrode these inherits the interface default
    /// of one, which silently disables MSAA everywhere.
    [Fact]
    public void SampleCountsComeFromTheHardware()
    {
        IDevice device = m_fixture.Require();

        uint maximum = device.MaxColorDepthSampleCount;
        Assert.True(maximum >= 1, "a device always supports single sampling");
        Assert.True((maximum == 1) || (maximum == 2) || (maximum == 4),
            "the engine ceiling is 4x, so nothing above it is reported");

        Assert.True(device.SupportsSampleCount(1), "single sampling always works");

        // Not a power of two, and above the ceiling, are both refused.
        Assert.False(device.SupportsSampleCount(3));
        Assert.False(device.SupportsSampleCount(8));

        // The maximum has to agree with the per count query, or a caller that snaps to the
        // maximum would then be told the result is unsupported.
        Assert.True(device.SupportsSampleCount(maximum));

        // Any discrete GPU has 4x on both attachments, so less than that here means the
        // query is wrong rather than the hardware being unusual. This is what fails if the
        // backend stops overriding the queries and falls back to the interface default.
        Assert.True(maximum == 4, "the hardware's real 4x colour and depth is reported");
        Assert.True(device.SupportsSampleCount(2), "and 2x with it");
    }

    /// A host visible buffer is PERSISTENTLY mapped, so a write through the pointer is
    /// visible on the next map without any unmapping in between.
    [Fact]
    public void AHostVisibleBufferMapsAndRoundTrips()
    {
        IDevice device = m_fixture.Require();

        BufferDesc desc = new BufferDesc();
        desc.Label = "VulkanResourceTests.AHostVisibleBufferMapsAndRoundTrips";
        desc.Size = 1024;
        desc.Usage = BufferUsage.CopySrc | BufferUsage.CopyDst;
        desc.Memory = MemoryLocation.CpuToGpu;

        Assert.True(device.CreateBuffer(desc).TryGetValue(out BufferHandle buffer));
        Assert.Equal(1024ul, device.Describe(buffer)!.Value.Size);
        Assert.True(device.Describe(buffer)!.Value.Usage.HasFlag(BufferUsage.CopySrc));

        byte* mapped = (byte*)device.Map(buffer);
        Assert.True(mapped != null, "CpuToGpu memory is mappable");
        for (int i = 0; i < 1024; i++)
        {
            mapped[i] = (byte)(i & 0xFF);
        }

        device.Unmap(buffer);

        byte* again = (byte*)device.Map(buffer);
        Assert.True(again == mapped,
            "the mapping is persistent, so it is the same pointer");
        Assert.Equal(0, again[0]);
        Assert.Equal(255, again[255]);
        Assert.Equal((byte)(1023 & 0xFF), again[1023]);

        device.DestroyBuffer(ref buffer);
        Assert.False(buffer.IsValid);
    }

    /// Device local memory is not mappable, which is the whole reason the location exists.
    [Fact]
    public void ADeviceLocalBufferIsNotMappable()
    {
        IDevice device = m_fixture.Require();

        BufferDesc desc = new BufferDesc();
        desc.Label = "VulkanResourceTests.ADeviceLocalBufferIsNotMappable";
        desc.Size = 256;
        desc.Usage = BufferUsage.Vertex | BufferUsage.CopyDst;
        desc.Memory = MemoryLocation.GpuOnly;

        Assert.True(device.CreateBuffer(desc).TryGetValue(out BufferHandle buffer));
        Assert.True(device.Map(buffer) == null, "GpuOnly memory is never mapped");
        device.DestroyBuffer(ref buffer);
    }

    /// A readback buffer is mappable too, and takes CACHED memory rather than coherent
    /// because the CPU reads it.
    [Fact]
    public void AReadbackBufferIsMappable()
    {
        IDevice device = m_fixture.Require();

        BufferDesc desc = new BufferDesc();
        desc.Label = "VulkanResourceTests.AReadbackBufferIsMappable";
        desc.Size = 512;
        desc.Usage = BufferUsage.CopyDst;
        desc.Memory = MemoryLocation.GpuToCpu;

        Assert.True(device.CreateBuffer(desc).TryGetValue(out BufferHandle buffer));
        Assert.True(device.Map(buffer) != null);
        device.DestroyBuffer(ref buffer);
    }

    [Fact]
    public void TexturesAndViewsAreCreatedOnTheDevice()
    {
        IDevice device = m_fixture.Require();

        int before = VulkanTexture.LiveAllocations;

        TextureDesc desc = TextureDesc.RenderTarget(TextureFormat.RGBA8Unorm, 256, 128);
        desc.Label = "VulkanResourceTests.TexturesAndViewsAreCreatedOnTheDevice";
        desc.MipLevelCount = 4;
        Assert.True(device.CreateTexture(desc).TryGetValue(out TextureHandle texture));
        Assert.Equal(256u, device.Describe(texture)!.Value.Width);
        Assert.Equal(before + 1, VulkanTexture.LiveAllocations);

        // A view of mip zero sees the whole texture.
        TextureViewDesc fullDesc = new TextureViewDesc();
        fullDesc.Label = "VulkanResourceTests.TexturesAndViewsAreCreatedOnTheDevice";
        Assert.True(device.CreateTextureView(texture, fullDesc)
            .TryGetValue(out TextureViewHandle full));
        Assert.Equal(texture, device.TextureOf(full));
        VulkanTextureView? asVulkan =
            VulkanTables.LookUp(((VulkanDevice)device).Tables, full);
        Assert.NotNull(asVulkan);
        Assert.Equal(256u, asVulkan.Width);
        Assert.Equal(128u, asVulkan.Height);

        // A view of mip two is a QUARTER the size in each axis. The render area comes from
        // these, so a stale mip zero size would overrun the attachment and fault the GPU.
        TextureViewDesc mipDesc = new TextureViewDesc();
        mipDesc.Label = "VulkanResourceTests.TexturesAndViewsAreCreatedOnTheDevice";
        mipDesc.BaseMipLevel = 2;
        mipDesc.MipLevelCount = 1;
        Assert.True(device.CreateTextureView(texture, mipDesc)
            .TryGetValue(out TextureViewHandle mip));
        VulkanTextureView? mipView =
            VulkanTables.LookUp(((VulkanDevice)device).Tables, mip);
        Assert.NotNull(mipView);
        Assert.Equal(64u, mipView.Width);
        Assert.Equal(32u, mipView.Height);

        // Handles never repeat, even across views of the same texture.
        Assert.NotEqual(full, mip);

        device.DestroyTextureView(ref mip);
        device.DestroyTextureView(ref full);
        device.DestroyTexture(ref texture);
        Assert.Equal(before, VulkanTexture.LiveAllocations);
    }

    /// A depth texture is created with whatever format the probe settled on, which is the
    /// point of the fallback: an unsupported packed format becomes the 32 bit one rather
    /// than failing.
    [Theory]
    [InlineData(TextureFormat.Depth32Float)]
    [InlineData(TextureFormat.Depth24PlusStencil8)]
    [InlineData(TextureFormat.Depth24Plus)]
    public void ADepthTextureIsCreatedWhicheverFormatTheDeviceHas(TextureFormat format)
    {
        IDevice device = m_fixture.Require();

        TextureDesc desc = TextureDesc.DepthBuffer(format, 128, 128);
        desc.Label = "VulkanResourceTests.ADepthTextureIsCreatedWhicheverFormatTheDeviceHas";
        Assert.True(device.CreateTexture(desc).TryGetValue(out TextureHandle texture),
            $"{format} creates a depth buffer");

        TextureViewDesc viewDesc = new TextureViewDesc();
        viewDesc.Label =
            "VulkanResourceTests.ADepthTextureIsCreatedWhicheverFormatTheDeviceHas";
        viewDesc.Aspect = TextureAspect.DepthOnly;
        Assert.True(device.CreateTextureView(texture, viewDesc)
            .TryGetValue(out TextureViewHandle view), $"{format} views its depth aspect");

        device.DestroyTextureView(ref view);
        device.DestroyTexture(ref texture);
    }

    /// Six layers on a 2D texture makes it cube compatible, which has to be declared at
    /// creation for the cube view to be possible at all.
    [Fact]
    public void ASixLayerTextureViewsAsACube()
    {
        IDevice device = m_fixture.Require();

        TextureDesc desc = TextureDesc.RenderTarget(TextureFormat.RGBA8Unorm, 64, 64);
        desc.Label = "VulkanResourceTests.ASixLayerTextureViewsAsACube";
        desc.ArrayLayerCount = 6;
        Assert.True(device.CreateTexture(desc).TryGetValue(out TextureHandle texture));

        TextureViewDesc viewDesc = new TextureViewDesc();
        viewDesc.Label = "VulkanResourceTests.ASixLayerTextureViewsAsACube";
        viewDesc.Dimension = TextureViewDimension.TextureCube;
        viewDesc.ArrayLayerCount = 6;
        Assert.True(device.CreateTextureView(texture, viewDesc)
            .TryGetValue(out TextureViewHandle cube),
            "the cube compatible flag was set at creation");

        device.DestroyTextureView(ref cube);
        device.DestroyTexture(ref texture);
    }

    [Fact]
    public void SamplersCoverTheOrdinaryAndComparisonCases()
    {
        IDevice device = m_fixture.Require();

        SamplerDesc trilinearDesc = new SamplerDesc();
        trilinearDesc.Label =
            "VulkanResourceTests.SamplersCoverTheOrdinaryAndComparisonCases";
        Assert.True(device.CreateSampler(trilinearDesc)
            .TryGetValue(out SamplerHandle trilinear));
        Assert.Equal(FilterMode.Linear, device.Describe(trilinear)!.Value.MinFilter);
        device.DestroySampler(ref trilinear);

        // A comparison sampler, which is what shadow filtering binds.
        SamplerDesc shadow = new SamplerDesc();
        shadow.Label = "VulkanResourceTests.SamplersCoverTheOrdinaryAndComparisonCases";
        shadow.Compare = CompareFunction.LessEqual;
        shadow.AddressU = AddressMode.ClampToEdge;
        shadow.AddressV = AddressMode.ClampToEdge;
        Assert.True(device.CreateSampler(shadow).TryGetValue(out SamplerHandle comparison));
        Assert.True(device.Describe(comparison)!.Value.Compare.HasValue);
        device.DestroySampler(ref comparison);

        // And an anisotropic one, which the device must report support for.
        SamplerDesc aniso = new SamplerDesc();
        aniso.Label = "VulkanResourceTests.SamplersCoverTheOrdinaryAndComparisonCases";
        aniso.MaxAnisotropy = 4;
        Assert.True(device.CreateSampler(aniso).TryGetValue(out SamplerHandle anisotropic));
        device.DestroySampler(ref anisotropic);
    }

    /// The fence is a TIMELINE semaphore, so it starts at the value it was created with and
    /// a wait for something already passed returns at once.
    [Fact]
    public void AFenceIsATimelineThatStartsWhereItWasTold()
    {
        IDevice device = m_fixture.Require();

        Assert.True(device.CreateFence(7).TryGetValue(out IFence? fence));
        Assert.Equal(7ul, fence!.CompletedValue());

        Assert.True(fence.Wait(7, 0), "a value already reached returns immediately");

        // Nothing will signal 99, so a wait with no timeout budget reports the timeout
        // rather than blocking.
        Assert.False(fence.Wait(99, 0),
            "and an unreached value times out rather than hanging");
        Assert.Equal(7ul, fence.CompletedValue());

        device.DestroyFence(ref fence);
    }

    [Theory]
    [InlineData(QueryType.Timestamp)]
    [InlineData(QueryType.Occlusion)]
    [InlineData(QueryType.PipelineStatistics)]
    public void QuerySetsAreCreatedForEachKind(QueryType type)
    {
        IDevice device = m_fixture.Require();

        QuerySetDesc desc = new QuerySetDesc();
        desc.Label = "VulkanResourceTests.QuerySetsAreCreatedForEachKind";
        desc.Type = type;
        desc.Count = 8;
        Assert.True(device.CreateQuerySet(desc).TryGetValue(out QuerySetHandle querySet),
            $"a {type} pool is created");
        Assert.Equal(type, device.Describe(querySet)!.Value.Type);
        Assert.Equal(8u, device.Describe(querySet)!.Value.Count);
        device.DestroyQuerySet(ref querySet);
    }

    /// SPIR-V is read as 32 bit words, so an empty blob is refused rather than handed to
    /// the driver.
    [Fact]
    public void AnEmptyShaderModuleIsRefused()
    {
        IDevice device = m_fixture.Require();

        ShaderModuleDesc desc = new ShaderModuleDesc();
        desc.Label = "VulkanResourceTests.AnEmptyShaderModuleIsRefused";
        Assert.True(device.CreateShaderModule(desc).IsError);
    }
}
