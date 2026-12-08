using Xunit;

namespace Diligent.RHI.WebGPU.Tests;

/// A LIVE device on this machine: that one comes up at all, what it says it can do, and that
/// the factories behind it hand back real objects.
public sealed class DeviceTests
{
    [Fact]
    public void AnAdapterCreatesALiveDevice()
    {
        WebGpuBackend backend = new WebGpuBackend();
        IDevice? device = WebGpuTestDevice.TryCreate(backend);
        if (device == null)
        {
            Assert.Skip("no usable WebGPU adapter on this machine");
            return;
        }

        try
        {
            Assert.Equal(DeviceType.WebGPU, device.Type);
            Assert.False(device.IsLost(), "a device is not born lost");

            // Always 128, whichever way push constants go: SetPushConstants works through
            // native immediates or through the uniform buffer emulation, and reporting zero
            // under emulation would make a capability checking caller disable the very paths
            // the emulator exists to serve.
            Assert.Equal(128u, device.Features.MaxPushConstantSize);

            // ONE WebGPU queue behind three RHI typed views.
            Assert.NotNull(device.GetQueue(QueueType.Graphics, 0));
            Assert.NotNull(device.GetQueue(QueueType.Compute, 0));
            Assert.NotNull(device.GetQueue(QueueType.Transfer, 0));
            Assert.Equal(1u, device.GetQueueCount(QueueType.Graphics));

            // Past the first index the GRAPHICS queue answers, where the Beef returned null.
            // The C# IDevice declares GetQueue non-nullable and VulkanDevice already falls
            // back this way, so the contract is the port's, not this backend's.
            Assert.Same(device.GetQueue(QueueType.Graphics, 0),
                device.GetQueue(QueueType.Graphics, 1));

            device.WaitIdle();
            device.Destroy();

            // Idempotent: the adapter destroys it again at teardown.
            device.Destroy();
        }
        finally
        {
            backend.Destroy();
        }
    }

    /// WebGPU has no pipeline statistics, so a statistics result takes no room and reads as
    /// nought, and no GPU timestamp can be read beside the CPU's clock: a profiler syncs the
    /// two another way.
    [Fact]
    public void NoPipelineStatisticsAndNoTimestampCalibration()
    {
        WebGpuBackend backend = new WebGpuBackend();
        IDevice? device = WebGpuTestDevice.TryCreate(backend);
        if (device == null)
        {
            Assert.Skip("no usable WebGPU adapter on this machine");
            return;
        }

        try
        {
            Assert.False(device.Features.PipelineStatisticsQueries);
            Assert.False(device.Features.TimestampCalibration);
            Assert.Equal(0u, device.QueryResultSize(QueryType.PipelineStatistics));
            Assert.Equal(8u, device.QueryResultSize(QueryType.Timestamp));
            Assert.Equal(0u,
                device.DecodePipelineStatistics(default).FragmentInvocations);
            Assert.False(device.GetQueue(QueueType.Graphics)
                .CalibrateTimestamps(out _, out _));
        }
        finally
        {
            backend.Destroy();
        }
    }

    /// WebGPU guarantees ONLY 1 and 4 for the renderer's colour and depth formats. 2x needs
    /// the adapter specific format features, which are not enabled, and creating a 2 sample
    /// texture aborts the device, so callers snap 2x to 1x off this answer.
    [Fact]
    public void OnlyOneAndFourSamplesAreOffered()
    {
        WebGpuBackend backend = new WebGpuBackend();
        IDevice? device = WebGpuTestDevice.TryCreate(backend);
        if (device == null)
        {
            Assert.Skip("no usable WebGPU adapter on this machine");
            return;
        }

        try
        {
            Assert.True(device.SupportsSampleCount(1));
            Assert.True(device.SupportsSampleCount(4));
            Assert.False(device.SupportsSampleCount(2), "2x is not a WebGPU guarantee");
            Assert.False(device.SupportsSampleCount(8),
                "and 8x is not a WebGPU capability");
            Assert.Equal(4u, device.MaxColorDepthSampleCount);
        }
        finally
        {
            backend.Destroy();
        }
    }

    /// The format table is the SPEC's, not the driver's, so these are a check on the backend
    /// rather than on the machine. The classes that differ from the common colour case are the
    /// ones worth pinning.
    [Fact]
    public void TheFormatTableFollowsTheSpecClasses()
    {
        WebGpuBackend backend = new WebGpuBackend();
        IDevice? device = WebGpuTestDevice.TryCreate(backend);
        if (device == null)
        {
            Assert.Skip("no usable WebGPU adapter on this machine");
            return;
        }

        try
        {
            Assert.Equal(FormatSupport.Unsupported,
                device.GetFormatSupport(TextureFormat.Undefined));

            // 16 bit norms have no core WebGPU equivalent at all.
            Assert.Equal(FormatSupport.Unsupported,
                device.GetFormatSupport(TextureFormat.RGBA16Unorm));

            // Depth is never a colour attachment.
            FormatSupport depth = device.GetFormatSupport(TextureFormat.Depth32Float);
            Assert.True(depth.HasFlag(FormatSupport.DepthStencil));
            Assert.False(depth.HasFlag(FormatSupport.ColorAttachment));

            // 32 bit float is renderable and storage, but NOT filterable in core.
            FormatSupport float32 = device.GetFormatSupport(TextureFormat.RGBA32Float);
            Assert.True(float32.HasFlag(FormatSupport.StorageTexture));
            Assert.False(float32.HasFlag(FormatSupport.LinearFilter));

            // An integer format is renderable, never blendable or filterable.
            FormatSupport integer = device.GetFormatSupport(TextureFormat.RGBA8Uint);
            Assert.True(integer.HasFlag(FormatSupport.ColorAttachment));
            Assert.False(integer.HasFlag(FormatSupport.BlendableColor));
            Assert.False(integer.HasFlag(FormatSupport.LinearFilter));

            // And the classic colour family is all four.
            FormatSupport color = device.GetFormatSupport(TextureFormat.BGRA8UnormSrgb);
            Assert.True(color.HasFlag(FormatSupport.Texture));
            Assert.True(color.HasFlag(FormatSupport.ColorAttachment));
            Assert.True(color.HasFlag(FormatSupport.BlendableColor));
            Assert.True(color.HasFlag(FormatSupport.LinearFilter));
        }
        finally
        {
            backend.Destroy();
        }
    }

    /// The factories behind the device, which is what the rest of the backend is reached
    /// through. Each one is created and destroyed back through the device that made it.
    [Fact]
    public void TheDeviceMakesAndUnmakesResources()
    {
        WebGpuBackend backend = new WebGpuBackend();
        IDevice? device = WebGpuTestDevice.TryCreate(backend);
        if (device == null)
        {
            Assert.Skip("no usable WebGPU adapter on this machine");
            return;
        }

        try
        {
            BufferDesc bufferDesc = new BufferDesc
            {
                Size = 256,
                Usage = BufferUsage.Uniform,
            };

            Assert.True(device.CreateBuffer(bufferDesc).TryGetValue(out BufferHandle buffer),
                "a uniform buffer");

            TextureDesc textureDesc =
                TextureDesc.RenderTarget(TextureFormat.RGBA8Unorm, 64, 64);
            Assert.True(device.CreateTexture(textureDesc).TryGetValue(
                out TextureHandle texture), "a render target");

            TextureViewDesc viewDesc = new TextureViewDesc
            {
                Format = TextureFormat.RGBA8Unorm,
            };

            Assert.True(device.CreateTextureView(texture, viewDesc).TryGetValue(
                out TextureViewHandle view), "and a view onto it");

            // No cache object exists in WebGPU, so creation SUCCEEDS with an empty stand in
            // rather than failing: the RHI treats caches as best effort.
            Assert.True(device.CreatePipelineCache(new PipelineCacheDesc()).TryGetValue(
                out PipelineCacheHandle cache), "an empty pipeline cache");
            Assert.Equal(0u, device.PipelineCacheDataSize(cache));

            Assert.True(device.CreateCommandPool(QueueType.Graphics).TryGetValue(
                out ICommandPool? pool), "a command pool");

            Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence), "a fence");

            device.DestroyFence(ref fence);
            device.DestroyCommandPool(ref pool);
            device.DestroyPipelineCache(ref cache);
            device.DestroyTextureView(ref view);
            device.DestroyTexture(ref texture);
            device.DestroyBuffer(ref buffer);

            Assert.Null(fence);
            Assert.False(buffer.IsValid, "and every destroy nulls what it took");

            device.Destroy();
        }
        finally
        {
            backend.Destroy();
        }
    }
}
