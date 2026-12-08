using System;
using Diligent.Core;
using Xunit;

namespace Diligent.RHI.DX12.Tests;

/// The upload paths, verified by reading the bytes back off the GPU.
///
/// A transfer batch is the bulk upload path, and on this backend every write allocates an
/// UPLOAD heap staging buffer, copies into it, and records a GPU copy out. Submit waits on its
/// own fence and frees the staging; SubmitAsync leaves it to the caller. Both are checked here.
public sealed unsafe class TransferTests
{
    [Fact]
    public void ABatchUploadsBuffersAndTextures()
    {
        DxBackend backend = new DxBackend();
        IDevice? device = DxTestDevice.TryCreate(backend);
        if (device == null)
        {
            Assert.Skip("no usable Direct3D 12 adapter on this machine");
            return;
        }

        try
        {
            IQueue queue = device.GetQueue(QueueType.Graphics, 0);
            Assert.True(queue.CreateTransferBatch().TryGetValue(out ITransferBatch? batch));

            BufferDesc gpuDesc = new BufferDesc
            {
                Size = 64,
                Usage = BufferUsage.Storage | BufferUsage.CopySrc | BufferUsage.CopyDst,
                Memory = MemoryLocation.GpuOnly,
            };

            Assert.True(device.CreateBuffer(gpuDesc).TryGetValue(out BufferHandle gpuBuffer));

            byte[] pattern = new byte[64];
            for (int i = 0; i < 64; i++)
            {
                pattern[i] = (byte)(i * 3);
            }

            batch!.WriteBuffer(gpuBuffer, 0, pattern);

            // A texture rides the same batch: one 4x4 RGBA mip. Its rows are re-pitched to
            // 256 bytes in the staging copy, which is what D3D12 requires of a copy source.
            TextureDesc texDesc = new TextureDesc
            {
                Format = TextureFormat.RGBA8Unorm,
                Width = 4,
                Height = 4,
                Usage = TextureUsage.CopyDst | TextureUsage.CopySrc,
            };

            Assert.True(device.CreateTexture(texDesc).TryGetValue(out TextureHandle texture));

            byte[] texels = new byte[4 * 4 * 4];
            for (int i = 0; i < texels.Length; i++)
            {
                texels[i] = (byte)(255 - i);
            }

            TextureDataLayout layout = new TextureDataLayout
            {
                BytesPerRow = 16,
                RowsPerImage = 4,
            };

            batch.WriteTexture(texture, texels, layout, new Extent3D(4, 4, 1));
            Assert.False(batch.Submit().IsError, "the batch blocks until it has landed");

            // Read both back through the two copy paths.
            BufferDesc readDesc = new BufferDesc
            {
                Size = 4 * 256,
                Usage = BufferUsage.CopyDst,
                Memory = MemoryLocation.GpuToCpu,
            };

            Assert.True(device.CreateBuffer(readDesc).TryGetValue(out BufferHandle readback));

            Assert.True(device.CreateCommandPool(QueueType.Graphics).TryGetValue(
                out ICommandPool? pool));
            Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));

            Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));
            encoder!.CopyBufferToBuffer(gpuBuffer, 0, readback, 0, 64);
            ICommandBuffer[] first = [encoder.Finish()];
            queue.Submit(first, fence, 1);
            Assert.True(fence!.Wait(1, ulong.MaxValue));

            byte* bytes = (byte*)device.Map(readback);
            Assert.True(bytes != null);
            Assert.Equal(0, bytes[0]);
            Assert.Equal((byte)(21 * 3), bytes[21]);
            Assert.Equal((byte)(63 * 3), bytes[63]);
            device.Unmap(readback);

            Assert.True(pool.CreateEncoder().TryGetValue(
                out ICommandEncoder? textureEncoder));

            // The texture rests in COMMON after the batch, which is where the batch put it
            // back; the copy needs COPY_SOURCE and the barrier states it from the tracker.
            BarrierGroup toCopy = new BarrierGroup
            {
                TextureBarriers = new TextureBarrier[]
                {
                    new TextureBarrier
                    {
                        Texture = texture,
                        NewState = ResourceState.CopySrc,
                    },
                },
            };

            textureEncoder!.Barrier(toCopy);

            BufferTextureCopyRegion region = new BufferTextureCopyRegion
            {
                BytesPerRow = 256,
                RowsPerImage = 4,
                TextureExtent = new Extent3D(4, 4, 1),
            };

            textureEncoder.CopyTextureToBuffer(texture, readback, region);
            ICommandBuffer[] second = [textureEncoder.Finish()];
            queue.Submit(second, fence, 2);
            Assert.True(fence.Wait(2, ulong.MaxValue));

            bytes = (byte*)device.Map(readback);
            Assert.True(bytes != null);
            Assert.Equal(255, bytes[0]);
            Assert.Equal((byte)(255 - 15), bytes[15]);

            // Row 1 starts at bytesPerRow, not at 16: the copy PADS its rows.
            Assert.Equal((byte)(255 - 16), bytes[256 + 0]);
            device.Unmap(readback);

            device.WaitIdle();
            Assert.False(device.IsLost());

            queue.DestroyTransferBatch(ref batch);
            device.DestroyFence(ref fence);
            device.DestroyCommandPool(ref pool);
            device.DestroyBuffer(ref readback);
            device.DestroyTexture(ref texture);
            device.DestroyBuffer(ref gpuBuffer);
            device.Destroy();
        }
        finally
        {
            backend.Destroy();
        }
    }

    /// A WRITE PAST THE END of the caller's data is clamped rather than read.
    ///
    /// The Beef copied BytesPerRow per row out of the caller's span whatever its length, so a
    /// span shorter than RowsPerImage times BytesPerRow walked off the end of it. A C# span
    /// knows its length, so the copy is bounded by it: the rows that exist land and the rest
    /// are left as the staging buffer's zeros.
    [Fact]
    public void AShortTextureSpanIsClampedRatherThanReadPast()
    {
        DxBackend backend = new DxBackend();
        IDevice? device = DxTestDevice.TryCreate(backend);
        if (device == null)
        {
            Assert.Skip("no usable Direct3D 12 adapter on this machine");
            return;
        }

        try
        {
            IQueue queue = device.GetQueue(QueueType.Graphics, 0);
            Assert.True(queue.CreateTransferBatch().TryGetValue(out ITransferBatch? batch));

            TextureDesc texDesc = new TextureDesc
            {
                Format = TextureFormat.RGBA8Unorm,
                Width = 4,
                Height = 4,
                Usage = TextureUsage.CopyDst | TextureUsage.CopySrc,
            };

            Assert.True(device.CreateTexture(texDesc).TryGetValue(out TextureHandle texture));

            // Two rows of data for a four row upload: 32 bytes where 64 are described.
            byte[] partial = new byte[32];
            partial.AsSpan().Fill(0x3C);

            TextureDataLayout layout = new TextureDataLayout
            {
                BytesPerRow = 16,
                RowsPerImage = 4,
            };

            batch!.WriteTexture(texture, partial, layout, new Extent3D(4, 4, 1));
            Assert.False(batch.Submit().IsError,
                "a short span uploads what it has rather than faulting");

            device.WaitIdle();
            Assert.False(device.IsLost());

            queue.DestroyTransferBatch(ref batch);
            device.DestroyTexture(ref texture);
            device.Destroy();
        }
        finally
        {
            backend.Destroy();
        }
    }

    /// SubmitAsync signals the CALLER's fence and leaves its staging buffers alive, because the
    /// GPU has not read them yet. Reset is what frees them, after the caller has waited.
    [Fact]
    public void SubmitAsyncLeavesItsStagingForTheCallerToReset()
    {
        DxBackend backend = new DxBackend();
        IDevice? device = DxTestDevice.TryCreate(backend);
        if (device == null)
        {
            Assert.Skip("no usable Direct3D 12 adapter on this machine");
            return;
        }

        try
        {
            IQueue queue = device.GetQueue(QueueType.Graphics, 0);
            Assert.True(queue.CreateTransferBatch().TryGetValue(out ITransferBatch? batch));

            BufferDesc gpuDesc = new BufferDesc
            {
                Size = 128,
                Usage = BufferUsage.Storage | BufferUsage.CopyDst | BufferUsage.CopySrc,
                Memory = MemoryLocation.GpuOnly,
            };

            Assert.True(device.CreateBuffer(gpuDesc).TryGetValue(out BufferHandle gpuBuffer));

            byte[] data = new byte[128];
            data.AsSpan().Fill(0x5A);
            batch!.WriteBuffer(gpuBuffer, 0, data);

            Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));
            Assert.False(batch.SubmitAsync(fence, 9).IsError);

            // The caller waits, THEN resets: the other order frees memory the GPU is reading.
            Assert.True(fence!.Wait(9, ulong.MaxValue));
            Assert.Equal(9UL, fence.CompletedValue());
            batch.Reset();

            // And the bytes landed, which is what the staging was for.
            BufferDesc readDesc = new BufferDesc
            {
                Size = 128,
                Usage = BufferUsage.CopyDst,
                Memory = MemoryLocation.GpuToCpu,
            };

            Assert.True(device.CreateBuffer(readDesc).TryGetValue(out BufferHandle readback));
            Assert.True(device.CreateCommandPool(QueueType.Graphics).TryGetValue(
                out ICommandPool? pool));
            Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));
            encoder!.CopyBufferToBuffer(gpuBuffer, 0, readback, 0, 128);
            ICommandBuffer[] submitted = [encoder.Finish()];
            queue.Submit(submitted, fence, 10);
            Assert.True(fence.Wait(10, ulong.MaxValue));

            byte* bytes = (byte*)device.Map(readback);
            Assert.True(bytes != null);
            Assert.Equal(0x5A, bytes[0]);
            Assert.Equal(0x5A, bytes[127]);
            device.Unmap(readback);

            device.WaitIdle();
            Assert.False(device.IsLost());

            queue.DestroyTransferBatch(ref batch);
            device.DestroyFence(ref fence);
            device.DestroyCommandPool(ref pool);
            device.DestroyBuffer(ref readback);
            device.DestroyBuffer(ref gpuBuffer);
            device.Destroy();
        }
        finally
        {
            backend.Destroy();
        }
    }
}
