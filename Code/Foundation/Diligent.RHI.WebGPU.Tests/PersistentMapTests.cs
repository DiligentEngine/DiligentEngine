using System;
using Xunit;

namespace Diligent.RHI.WebGPU.Tests;

/// Persistent mapping proven ON THE GPU rather than through the shadow.
///
/// The RHI's Map contract is Vulkan's: map once, hold the pointer, write per frame, never
/// Unmap. WebGPU has no such mapping, so the shadow flushes OPEN mappings before every submit,
/// and the only way to know that works is to read the bytes back.
public sealed unsafe class PersistentMapTests
{
    [Fact]
    public void WritesThroughAHeldPointerReachTheGpu()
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
            IQueue queue = device.GetQueue(QueueType.Graphics, 0);

            BufferDesc uboDesc = new BufferDesc
            {
                Size = 64,
                Usage = BufferUsage.Uniform | BufferUsage.CopySrc,
                Memory = MemoryLocation.CpuToGpu,
            };

            Assert.True(device.CreateBuffer(uboDesc).TryGetValue(out BufferHandle ubo));

            BufferDesc readbackDesc = new BufferDesc
            {
                Size = 64,
                Usage = BufferUsage.CopyDst,
                Memory = MemoryLocation.GpuToCpu,
            };

            Assert.True(device.CreateBuffer(readbackDesc).TryGetValue(
                out BufferHandle readback));

            // NEVER unmapped.
            byte* persistent = (byte*)device.Map(ubo);
            Assert.True(persistent != null);

            Assert.True(device.CreateCommandPool(QueueType.Graphics).TryGetValue(
                out ICommandPool? pool));
            Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));

            for (ulong frame = 1; frame <= 3; frame++)
            {
                byte value = (byte)(frame * 17);

                // Through the HELD pointer.
                new Span<byte>(persistent, 64).Fill(value);

                SubmitCopy(queue, pool!, fence!, ubo, readback, frame);

                byte* bytes = (byte*)device.Map(readback);
                Assert.True(bytes != null);
                Assert.Equal(value, bytes[0]);
                Assert.Equal(value, bytes[63]);
                device.Unmap(readback);
            }

            device.DestroyFence(ref fence);
            device.DestroyCommandPool(ref pool);
            device.DestroyBuffer(ref readback);
            device.DestroyBuffer(ref ubo);
            device.Destroy();
        }
        finally
        {
            backend.Destroy();
        }
    }

    /// The coherence flush SKIPS a re upload when the shadow is byte identical to the last
    /// one. On web every write crosses the wasm to JS boundary, so re uploading every open
    /// shadow on every submit would dominate the frame.
    ///
    /// BufferTests pins the skip itself. This pins that the GPU still holds the right bytes
    /// ACROSS the skipped flushes, which is the half a counter cannot show.
    [Fact]
    public void ASkippedFlushLeavesTheGpuHoldingTheRightBytes()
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
            IQueue queue = device.GetQueue(QueueType.Graphics, 0);

            BufferDesc uboDesc = new BufferDesc
            {
                Size = 64,
                Usage = BufferUsage.Uniform | BufferUsage.CopySrc,
                Memory = MemoryLocation.CpuToGpu,
            };

            Assert.True(device.CreateBuffer(uboDesc).TryGetValue(out BufferHandle ubo));
            WebGpuBuffer? wgpuUbo = ((WebGpuDevice)device).BufferOf(ubo);
            Assert.NotNull(wgpuUbo);

            BufferDesc readbackDesc = new BufferDesc
            {
                Size = 64,
                Usage = BufferUsage.CopyDst,
                Memory = MemoryLocation.GpuToCpu,
            };

            Assert.True(device.CreateBuffer(readbackDesc).TryGetValue(
                out BufferHandle readback));

            // Held open, never unmapped.
            byte* persistent = (byte*)device.Map(ubo);
            Assert.True(persistent != null);

            Assert.True(device.CreateCommandPool(QueueType.Graphics).TryGetValue(
                out ICommandPool? pool));
            Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));

            // Frame 1: the first write reaches the GPU, so exactly one upload.
            new Span<byte>(persistent, 64).Fill(0x11);
            SubmitCopy(queue, pool!, fence!, ubo, readback, 1);
            Assert.Equal(1UL, wgpuUbo.UploadCount);

            // Frames 2 to 4: the shadow is untouched, so the flush skips every time.
            SubmitCopy(queue, pool!, fence!, ubo, readback, 2);
            SubmitCopy(queue, pool!, fence!, ubo, readback, 3);
            SubmitCopy(queue, pool!, fence!, ubo, readback, 4);
            Assert.Equal(1UL, wgpuUbo.UploadCount);

            // And the GPU still holds frame 1's bytes despite those skipped flushes.
            byte* bytes = (byte*)device.Map(readback);
            Assert.True(bytes != null);
            Assert.Equal(0x11, bytes[0]);
            Assert.Equal(0x11, bytes[63]);
            device.Unmap(readback);

            // Frame 5: a real change uploads again, and the new data lands.
            new Span<byte>(persistent, 64).Fill(0x22);
            SubmitCopy(queue, pool!, fence!, ubo, readback, 5);
            Assert.Equal(2UL, wgpuUbo.UploadCount);

            bytes = (byte*)device.Map(readback);
            Assert.True(bytes != null);
            Assert.Equal(0x22, bytes[0]);
            Assert.Equal(0x22, bytes[63]);
            device.Unmap(readback);

            Assert.False(device.IsLost());

            device.DestroyFence(ref fence);
            device.DestroyCommandPool(ref pool);
            device.DestroyBuffer(ref readback);
            device.DestroyBuffer(ref ubo);
            device.Destroy();
        }
        finally
        {
            backend.Destroy();
        }
    }

    /// One submit that copies the ubo into the readback AND triggers the shadow flush.
    private static void SubmitCopy(IQueue queue, ICommandPool pool, IFence fence,
        BufferHandle ubo, BufferHandle readback, ulong frame)
    {
        Assert.True(pool.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));
        encoder!.CopyBufferToBuffer(ubo, 0, readback, 0, 64);

        ICommandBuffer[] submitted = [encoder.Finish()];
        queue.Submit(submitted, fence, frame);
        Assert.True(fence.Wait(frame, ulong.MaxValue));
        pool.DestroyEncoder(ref encoder);
    }
}
