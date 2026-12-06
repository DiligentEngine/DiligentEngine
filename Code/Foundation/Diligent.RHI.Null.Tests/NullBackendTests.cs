using System;
using Diligent.RHI;
using Xunit;

namespace Diligent.RHI.Null.Tests;

/// Bringing the null backend up and walking the whole create and destroy surface.
public unsafe class NullBackendTests
{
    [Fact]
    public void TheBackendEnumeratesOneAdapterAndMakesADevice()
    {
        using NullHost host = new NullHost();
        Assert.True(host.Backend.IsInitialized);

        ReadOnlySpan<IAdapter> adapters = host.Backend.EnumerateAdapters();
        Assert.Equal(1, adapters.Length);

        AdapterInfo info = new AdapterInfo();
        adapters[0].GetInfo(info);
        Assert.Equal("Null Device", info.Name);

        // Cpu so it sorts LAST: a process with a real GPU must never pick this by taking element
        // zero.
        Assert.Equal(AdapterType.Cpu, info.Type);

        IDevice device = host.Device;
        Assert.Equal(DeviceType.Null, device.Type);
        Assert.Equal(ShaderFormat.SpirV, device.PreferredShaderFormat);
        Assert.False(device.NeedsClipSpaceYFlip);
        Assert.False(device.IsLost(), "a null device cannot be lost");
    }

    /// The requested features come back on the device, so a caller reads what it asked for rather
    /// than a fixed set.
    [Fact]
    public void TheDeviceReportsTheRequestedFeatures()
    {
        using NullHost host = new NullHost();

        DeviceDesc desc = new DeviceDesc();
        desc.RequiredFeatures.MeshShaders = true;
        desc.RequiredFeatures.MaxBindGroups = 8;

        Assert.True(host.Backend.EnumerateAdapters()[0].CreateDevice(desc)
            .TryGetValue(out IDevice? device));
        Assert.True(device.Features.MeshShaders);
        Assert.Equal(8u, device.Features.MaxBindGroups);
    }

    [Fact]
    public void EveryQueueTypeResolvesAndCarriesItsType()
    {
        using NullHost host = new NullHost();
        IDevice device = host.Device;

        foreach (QueueType type in (ReadOnlySpan<QueueType>)
            [QueueType.Graphics, QueueType.Compute, QueueType.Transfer])
        {
            IQueue queue = device.GetQueue(type);
            Assert.NotNull(queue);
            Assert.Equal(type, queue.QueueType); // and knows which it is
            Assert.Equal(1u, device.GetQueueCount(type));
        }

        // Distinct objects, not one queue answering for all three.
        Assert.NotSame(device.GetQueue(QueueType.Graphics), device.GetQueue(QueueType.Compute));
        Assert.NotSame(device.GetQueue(QueueType.Compute), device.GetQueue(QueueType.Transfer));

        // One nanosecond per tick, so a difference reads as nanoseconds.
        Assert.Equal(1.0f, device.GetQueue(QueueType.Graphics).TimestampPeriod());
    }

    /// A buffer is backed by REAL memory, which is what makes the null backend worth having: an
    /// upload or readback path can be exercised end to end.
    [Fact]
    public void ABufferMapsToRealMemoryThatRoundTrips()
    {
        using NullHost host = new NullHost();
        IDevice device = host.Device;

        BufferDesc desc = new BufferDesc
        {
            Label = "NullBackendTests.ABufferMapsToRealMemoryThatRoundTrips",
            Size = 256,
            Usage = BufferUsage.Vertex | BufferUsage.CopyDst,
            Memory = MemoryLocation.CpuToGpu,
        };

        Assert.True(device.CreateBuffer(desc).TryGetValue(out BufferHandle buffer));
        Assert.Equal(256ul, device.Describe(buffer)!.Value.Size);
        Assert.True(device.Describe(buffer)!.Value.Usage.HasFlag(BufferUsage.Vertex));

        byte* mapped = (byte*)device.Map(buffer);
        Assert.True(mapped != null);
        for (int i = 0; i < 256; i++)
        {
            mapped[i] = (byte)i;
        }

        device.Unmap(buffer);

        // Mapping again sees the same storage.
        byte* again = (byte*)device.Map(buffer);
        Assert.Equal(0, again[0]);
        Assert.Equal(255, again[255]); // the writes stuck
        device.Unmap(buffer);

        device.DestroyBuffer(ref buffer);
        Assert.False(buffer.IsValid, "destroy clears the caller's handle");
    }

    /// A zero sized buffer maps to nothing rather than to a dangling pointer.
    [Fact]
    public void AnEmptyBufferMapsToNull()
    {
        using NullHost host = new NullHost();
        IDevice device = host.Device;

        Assert.True(device.CreateBuffer(new BufferDesc
        {
            Label = "NullBackendTests.AnEmptyBufferMapsToNull",
        }).TryGetValue(out BufferHandle buffer));

        Assert.True(device.Map(buffer) == null);
        device.DestroyBuffer(ref buffer);
    }

    [Fact]
    public void TexturesAndViewsCarryTheirDescriptors()
    {
        using NullHost host = new NullHost();
        IDevice device = host.Device;

        TextureDesc textureDesc = TextureDesc.RenderTarget(TextureFormat.RGBA8Unorm, 320, 240);
        textureDesc.Label = "NullBackendTests.TexturesAndViewsCarryTheirDescriptors";
        Assert.True(device.CreateTexture(textureDesc).TryGetValue(out TextureHandle texture));
        Assert.Equal(320u, device.Describe(texture)!.Value.Width);
        Assert.Equal(TextureFormat.RGBA8Unorm, device.Describe(texture)!.Value.Format);

        TextureViewDesc viewDesc = new TextureViewDesc
        {
            Label = "NullBackendTests.TexturesAndViewsCarryTheirDescriptors",
            Format = TextureFormat.RGBA8Unorm,
        };

        Assert.True(device.CreateTextureView(texture, viewDesc)
            .TryGetValue(out TextureViewHandle view));
        Assert.Equal(texture, device.TextureOf(view)); // the view remembers what it views
        Assert.Equal(TextureFormat.RGBA8Unorm, device.Describe(view)!.Value.Format);

        device.DestroyTextureView(ref view);
        device.DestroyTexture(ref texture);
        Assert.False(view.IsValid);
        Assert.False(texture.IsValid);
    }

    [Fact]
    public void TheRestOfTheCreationSurfaceRoundTrips()
    {
        const string Label = "NullBackendTests.TheRestOfTheCreationSurfaceRoundTrips";
        using NullHost host = new NullHost();
        IDevice device = host.Device;

        Assert.True(device.CreateSampler(new SamplerDesc { Label = Label })
            .TryGetValue(out SamplerHandle sampler));
        Assert.Equal(FilterMode.Linear, device.Describe(sampler)!.Value.MinFilter);
        device.DestroySampler(ref sampler);

        Assert.True(device.CreateShaderModule(new ShaderModuleDesc { Label = Label })
            .TryGetValue(out ShaderModuleHandle module));
        device.DestroyShaderModule(ref module);

        Assert.True(device.CreateBindGroupLayout(new BindGroupLayoutDesc { Label = Label })
            .TryGetValue(out BindGroupLayoutHandle layout));
        Assert.True(device.LayoutEntries(layout).IsEmpty);

        Assert.True(device.CreateBindGroup(new BindGroupDesc { Layout = layout, Label = Label })
            .TryGetValue(out BindGroupHandle group));
        Assert.Equal(layout, device.LayoutOf(group));
        device.DestroyBindGroup(ref group);
        device.DestroyBindGroupLayout(ref layout);

        Assert.True(device.CreatePipelineLayout(new PipelineLayoutDesc { Label = Label })
            .TryGetValue(out PipelineLayoutHandle pipelineLayout));

        Assert.True(device.CreatePipelineCache(new PipelineCacheDesc { Label = Label })
            .TryGetValue(out PipelineCacheHandle cache));
        Assert.Equal(0u, device.PipelineCacheDataSize(cache));
        Assert.True(device.PipelineCacheData(cache, default).IsOk,
            "writing nothing matches the zero size");
        device.DestroyPipelineCache(ref cache);

        RenderPipelineDesc renderDesc = new RenderPipelineDesc
        {
            Label = Label,
            Layout = pipelineLayout,
        };

        Assert.True(device.CreateRenderPipeline(renderDesc)
            .TryGetValue(out RenderPipelineHandle renderPipeline));
        Assert.True(renderPipeline.IsValid);
        device.DestroyRenderPipeline(ref renderPipeline);

        ComputePipelineDesc computeDesc = new ComputePipelineDesc
        {
            Label = Label,
            Layout = pipelineLayout,
        };

        Assert.True(device.CreateComputePipeline(computeDesc)
            .TryGetValue(out ComputePipelineHandle computePipeline));
        Assert.True(computePipeline.IsValid);
        device.DestroyComputePipeline(ref computePipeline);

        device.DestroyPipelineLayout(ref pipelineLayout);

        QuerySetDesc querySetDesc = new QuerySetDesc
        {
            Label = Label,
            Type = QueryType.Occlusion,
            Count = 16,
        };

        Assert.True(device.CreateQuerySet(querySetDesc).TryGetValue(out QuerySetHandle querySet));
        Assert.Equal(QueryType.Occlusion, device.Describe(querySet)!.Value.Type);
        Assert.Equal(16u, device.Describe(querySet)!.Value.Count);
        device.DestroyQuerySet(ref querySet);

        device.WaitIdle();
    }

    [Fact]
    public void FormatSupportIsHonestAboutWhatItClaims()
    {
        using NullHost host = new NullHost();
        IDevice device = host.Device;

        FormatSupport support = device.GetFormatSupport(TextureFormat.RGBA8Unorm);
        Assert.True(support.HasFlag(FormatSupport.Texture));
        Assert.True(support.HasFlag(FormatSupport.ColorAttachment));

        // NOT everything: a caller asking about storage images gets an honest no rather than a yes
        // it cannot rely on.
        Assert.False(support.HasFlag(FormatSupport.StorageTexture));

        // MSAA is refused by default, which is the safe answer for a backend that does not
        // implement the query.
        Assert.Equal(1u, device.MaxColorDepthSampleCount);
        Assert.True(device.SupportsSampleCount(1));
        Assert.False(device.SupportsSampleCount(4));
    }
}
