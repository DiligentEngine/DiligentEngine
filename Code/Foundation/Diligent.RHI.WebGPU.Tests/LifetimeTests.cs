using System;
using Xunit;

namespace Diligent.RHI.WebGPU.Tests;

/// The backend frees a destroyed resource at once, releasing its reference: what recorded and
/// submitted work uses holds one of its own.
///
/// It takes the shared collection: WebGpuDiagnostics counts uncaptured errors PROCESS
/// WIDE, so a suite that deliberately provokes a refusal must not run beside one that
/// reads the count. Beef's runner was single threaded and needed none of this.
[Collection(SharedGlobals.Name)]
public sealed unsafe class LifetimeTests
{
    /// A texture destroyed after a copy out of it was recorded, and before that copy is
    /// submitted, is still copied whole, with no WebGPU error.
    [Fact]
    public void ATextureDestroyedAfterACopyOutOfItWasRecordedIsStillCopied()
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
            int errorsBefore = WebGpuDiagnostics.UncapturedErrorCount;
            IQueue queue = device.GetQueue(QueueType.Graphics, 0);
            Assert.True(queue.CreateTransferBatch().TryGetValue(out ITransferBatch? batch));

            TextureDesc textureDesc = new TextureDesc
            {
                Format = TextureFormat.RGBA8Unorm,
                Width = 4,
                Height = 4,
                Usage = TextureUsage.CopyDst | TextureUsage.CopySrc,
                Label = "webgpu.lifetime.texture",
            };

            Assert.True(device.CreateTexture(textureDesc).TryGetValue(
                out TextureHandle texture));

            byte[] texels = new byte[4 * 4 * 4];
            for (int i = 0; i < texels.Length; i++)
            {
                texels[i] = (byte)(i * 5);
            }

            TextureDataLayout layout = new TextureDataLayout
            {
                BytesPerRow = 16,
                RowsPerImage = 4,
            };

            batch!.WriteTexture(texture, texels, layout, new Extent3D(4, 4, 1));
            Assert.False(batch.Submit().IsError);

            BufferDesc readbackDesc = new BufferDesc
            {
                Size = 4 * 256,
                Usage = BufferUsage.CopyDst,
                Memory = MemoryLocation.GpuToCpu,
            };

            Assert.True(device.CreateBuffer(readbackDesc).TryGetValue(
                out BufferHandle readback));

            Assert.True(device.CreateCommandPool(QueueType.Graphics).TryGetValue(
                out ICommandPool? pool));
            Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));

            BufferTextureCopyRegion region = new BufferTextureCopyRegion
            {
                BytesPerRow = 256,
                RowsPerImage = 4,
                TextureExtent = new Extent3D(4, 4, 1),
            };

            encoder!.CopyTextureToBuffer(texture, readback, region);
            TextureHandle kept = texture;

            // Before the copy is even finished recording.
            device.DestroyTexture(ref texture);
            Assert.Null(device.Describe(kept));

            ICommandBuffer[] commandBuffers = [encoder.Finish()];
            Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));
            queue.Submit(commandBuffers, fence, 1);
            Assert.True(fence!.Wait(1, ulong.MaxValue));

            byte* bytes = (byte*)device.Map(readback);
            Assert.True(bytes != null);
            Assert.Equal(0, bytes[0]);
            Assert.Equal((byte)(15 * 5), bytes[15]);

            // Row 1 starts at BytesPerRow.
            Assert.Equal((byte)(16 * 5), bytes[256]);
            device.Unmap(readback);

            // The error callbacks arrive through the event pump.
            device.WaitIdle();
            Assert.Equal(errorsBefore, WebGpuDiagnostics.UncapturedErrorCount);
            Assert.False(device.IsLost());

            queue.DestroyTransferBatch(ref batch);
            device.DestroyFence(ref fence);
            pool.DestroyEncoder(ref encoder);
            device.DestroyCommandPool(ref pool);
            device.DestroyBuffer(ref readback);
            device.Destroy();
        }
        finally
        {
            backend.Destroy();
        }
    }
}
