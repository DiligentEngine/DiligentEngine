using System;
using Diligent.RHI;
using Xunit;

namespace Diligent.RHI.Null.Tests;

/// A device's counts for the profiler, which the null backend keeps like any other: totals of what
/// was recorded since it was made, and the memory its resources hold now.
public class NullCounterTests
{
    /// A frame of known work counts what it did, a bundle each time it runs.
    [Fact]
    public void AFrameOfKnownWorkCountsWhatItDidABundleEachTimeItRuns()
    {
        using NullHost host = new NullHost();
        IDevice device = host.Device;
        ICommandPool? pool = device.CreateCommandPool(QueueType.Graphics).Value;
        Assert.NotNull(pool);
        ICommandEncoder? encoder = pool.CreateEncoder().Value;
        Assert.NotNull(encoder);

        // A bundle of two draws and a bind, recorded once.
        IRenderBundleEncoder? bundleEncoder = encoder.CreateRenderBundleEncoder(
            new RenderBundleDesc());
        Assert.NotNull(bundleEncoder);
        bundleEncoder.SetBindGroup(0, BindGroupHandle.Invalid);
        bundleEncoder.Draw(3, 1, 0, 0);
        bundleEncoder.DrawIndexed(6, 1, 0, 0, 0);
        IRenderBundle bundle = bundleEncoder.Finish();
        Assert.Equal(0ul, device.Counters().Draws); // recording a bundle draws nothing yet

        IRenderPassEncoder pass = encoder.BeginRenderPass(new RenderPassDesc());
        pass.SetPipeline(RenderPipelineHandle.Invalid);
        pass.SetBindGroup(0, BindGroupHandle.Invalid);
        pass.SetBindGroup(1, BindGroupHandle.Invalid);
        pass.Draw(3, 1, 0, 0);
        pass.DrawIndexed(36, 1, 0, 0, 0);
        pass.DrawIndirect(BufferHandle.Invalid, 0, 4, 16);

        // The bundle runs twice.
        IRenderBundle[] bundles = [bundle, bundle];
        pass.ExecuteBundles(bundles);
        pass.End();

        IComputePassEncoder compute = encoder.BeginComputePass("counts");
        compute.SetPipeline(ComputePipelineHandle.Invalid);
        compute.Dispatch(8, 8, 1);
        compute.DispatchIndirect(BufferHandle.Invalid, 0);
        compute.End();

        ITransferBatch? batch = device.GetQueue(QueueType.Graphics).CreateTransferBatch().Value;
        byte[] bytes = new byte[100];
        batch.WriteBuffer(BufferHandle.Invalid, 0, bytes);

        DeviceCounters counts = device.Counters();

        // Two direct, four indirect, the bundle's two twice.
        Assert.Equal((ulong)(2 + 4 + (2 * 2)), counts.Draws);
        Assert.Equal(1ul, counts.RenderPasses);
        Assert.Equal(1ul, counts.ComputePasses);
        Assert.Equal(2ul, counts.Dispatches);
        Assert.Equal(2ul, counts.PipelineBinds); // render and compute
        Assert.Equal(4ul, counts.BindGroupBinds); // the pass's two, the bundle's one twice
        Assert.Equal(100ul, counts.TransferBytes);

        device.GetQueue(QueueType.Graphics).DestroyTransferBatch(ref batch);
        pool.DestroyEncoder(ref encoder);
        device.DestroyCommandPool(ref pool);
        device.Destroy();
    }

    /// The memory held rises and falls with buffers and textures, render targets apart, and a
    /// texture's size counts every mip of every layer.
    [Fact]
    public void MemoryHeldRisesAndFallsWithBuffersAndTexturesRenderTargetsApart()
    {
        using NullHost host = new NullHost();
        IDevice device = host.Device;

        BufferDesc bufferDesc = new BufferDesc
        {
            Size = 1024,
        };

        BufferHandle buffer = device.CreateBuffer(bufferDesc).Value;

        TextureDesc textureDesc = new TextureDesc
        {
            Format = TextureFormat.RGBA8Unorm,
            Width = 64,
            Height = 64,
            Usage = TextureUsage.Sampled,
        };

        TextureHandle texture = device.CreateTexture(textureDesc).Value;
        TextureHandle target = device
            .CreateTexture(TextureDesc.RenderTarget(TextureFormat.RGBA8Unorm, 32, 32)).Value;

        DeviceCounters counts = device.Counters();
        Assert.Equal(1024ul, counts.BufferBytes);
        Assert.Equal(1ul, counts.Buffers);
        Assert.Equal(64ul * 64 * 4, counts.TextureBytes);
        Assert.Equal(32ul * 32 * 4, counts.RenderTargetBytes);
        Assert.Equal(2ul, counts.Textures);

        device.DestroyTexture(ref target);
        device.DestroyBuffer(ref buffer);
        counts = device.Counters();
        Assert.Equal(0ul, counts.BufferBytes);
        Assert.Equal(0ul, counts.RenderTargetBytes);
        Assert.Equal(64ul * 64 * 4, counts.TextureBytes);
        Assert.Equal(1ul, counts.Textures);
        device.DestroyTexture(ref texture);
        Assert.Equal(0ul, device.Counters().Textures);

        // Every mip, every layer: a 64x64 RGBA8 with a full chain of 7 levels, 2 layers.
        textureDesc.MipLevelCount = 7;
        textureDesc.ArrayLayerCount = 2;
        Assert.Equal((ulong)(2 * 4 * (4096 + 1024 + 256 + 64 + 16 + 4 + 1)),
            DeviceCounterBlock.EstimateTextureBytes(textureDesc));
        Assert.False(device.MemoryBudget(out _, out _), "no driver to ask");
        device.Destroy();
    }
}
