using System;
using Xunit;

namespace Diligent.RHI.WebGPU.Tests;

/// The upload paths, verified by reading the bytes back off the GPU.
///
/// A transfer batch is the bulk upload path; the per frame case below is the shape a sample's
/// frame actually has, where a lingering map would fail the next submit.
///
/// It takes the shared collection: WebGpuDiagnostics counts uncaptured errors PROCESS WIDE, so
/// a suite that deliberately provokes a refusal must not run beside one that reads the count.
[Collection(SharedGlobals.Name)]
public sealed unsafe class TransferTests
{
    [Fact]
    public void ABatchUploadsBuffersAndTextures()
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
            IQueue transferQueue = device.GetQueue(QueueType.Transfer, 0);
            Assert.True(transferQueue.CreateTransferBatch().TryGetValue(
                out ITransferBatch? batch));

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

            // A texture rides the same batch: one 4x4 RGBA mip.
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
            IQueue queue = device.GetQueue(QueueType.Graphics, 0);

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
            BufferTextureCopyRegion region = new BufferTextureCopyRegion
            {
                BytesPerRow = 256,
                RowsPerImage = 4,
                TextureExtent = new Extent3D(4, 4, 1),
            };

            textureEncoder!.CopyTextureToBuffer(texture, readback, region);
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

            Assert.False(device.IsLost());

            transferQueue.DestroyTransferBatch(ref batch);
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

    /// A sample's frame shape: read back the LAST frame's results, then submit new work
    /// touching the same readback buffer. A pending or lingering map fails the submit with
    /// "buffer still mapped", which is what this catches.
    [Fact]
    public void APerFrameMapUnmapResubmitCycleStaysValid()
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
            BufferDesc sourceDesc = new BufferDesc
            {
                Size = 64,
                Usage = BufferUsage.CopySrc | BufferUsage.CopyDst,
                Memory = MemoryLocation.CpuToGpu,
            };

            Assert.True(device.CreateBuffer(sourceDesc).TryGetValue(out BufferHandle source));

            BufferDesc readbackDesc = new BufferDesc
            {
                Size = 64,
                Usage = BufferUsage.CopyDst,
                Memory = MemoryLocation.GpuToCpu,
            };

            Assert.True(device.CreateBuffer(readbackDesc).TryGetValue(
                out BufferHandle readback));

            Assert.True(device.CreateCommandPool(QueueType.Graphics).TryGetValue(
                out ICommandPool? pool));
            Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));
            IQueue queue = device.GetQueue(QueueType.Graphics, 0);

            for (ulong frame = 1; frame <= 5; frame++)
            {
                if (frame > 1)
                {
                    Assert.True(fence!.Wait(frame - 1, ulong.MaxValue));
                    void* mapped = device.Map(readback);
                    Assert.True(mapped != null);
                    device.Unmap(readback);
                }

                Assert.True(pool!.CreateEncoder().TryGetValue(
                    out ICommandEncoder? encoder));
                encoder!.CopyBufferToBuffer(source, 0, readback, 0, 64);
                ICommandBuffer[] submitted = [encoder.Finish()];
                queue.Submit(submitted, fence!, frame);
                pool.DestroyEncoder(ref encoder);
            }

            device.WaitIdle();
            Assert.False(device.IsLost(), "five frames of map, unmap and resubmit");

            device.DestroyFence(ref fence);
            device.DestroyCommandPool(ref pool);
            device.DestroyBuffer(ref readback);
            device.DestroyBuffer(ref source);
            device.Destroy();
        }
        finally
        {
            backend.Destroy();
        }
    }

    /// Snowline's first web run: a block compressed texture's mip tail (its 2x2 and 1x1 levels)
    /// was written at its size in texels, which WebGPU refuses ("copySize.width (2) is not a
    /// multiple of compressed texture format block width (4)"); every level must go up in whole
    /// blocks.
    [Fact]
    public void ACompressedTexturesWholeMipChainUploadsTheTailInWholeBlocks()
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
            // 16, 8, 4, 2, 1.
            Assert.True(UploadChain(device, TextureFormat.BC1RGBAUnorm, 16, 16, 5,
                16 * 16));
        }
        finally
        {
            backend.Destroy();
        }
    }

    /// Snowline's course pictures, 480 by 270 in BC1: WebGPU refused to make the texture ("not
    /// a multiple of the block width (4) and height (4)"). A compressed texture whose size is
    /// not whole blocks is made, and its whole mip chain uploads, with no error.
    [Fact]
    public void ACompressedTextureWhoseSizeIsNotWholeBlocksIsMadeAndUploads()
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
            // 18x10, 9x5, 4x2, 2x1, 1x1.
            Assert.True(UploadChain(device, TextureFormat.BC1RGBAUnormSrgb, 18, 10, 5,
                20 * 12));
        }
        finally
        {
            backend.Destroy();
        }
    }

    /// Makes a compressed texture and uploads every level of its chain, each as the texture
    /// resource lays it out: texel extent, block row pitch and count. True when the GPU raised
    /// no uncaptured error doing it.
    ///
    /// A shared helper where the Beef repeated the body twice: the two cases differ only in
    /// their format and extent.
    private static bool UploadChain(IDevice device, TextureFormat format, uint width,
        uint height, uint levels, int scratchBytes)
    {
        int errorsBefore = WebGpuDiagnostics.UncapturedErrorCount;
        IQueue transferQueue = device.GetQueue(QueueType.Transfer, 0);
        Assert.True(transferQueue.CreateTransferBatch().TryGetValue(
            out ITransferBatch? batch));

        TextureDesc desc = new TextureDesc
        {
            Format = format,
            Width = width,
            Height = height,
            MipLevelCount = levels,
            Usage = TextureUsage.CopyDst | TextureUsage.Sampled,
        };

        Assert.True(device.CreateTexture(desc).TryGetValue(out TextureHandle texture));

        byte[] blocks = new byte[scratchBytes];
        for (int i = 0; i < blocks.Length; i++)
        {
            blocks[i] = (byte)i;
        }

        for (uint level = 0; level < levels; level++)
        {
            uint w = Math.Max(width >> (int)level, 1);
            uint h = Math.Max(height >> (int)level, 1);

            TextureDataLayout layout = new TextureDataLayout
            {
                BytesPerRow = TextureFormats.CompressedRowPitch(format, w),
                RowsPerImage = (h + TextureFormats.BlockHeight(format) - 1)
                    / TextureFormats.BlockHeight(format),
            };

            int bytes = (int)TextureFormats.CompressedLevelBytes(format, w, h);
            batch!.WriteTexture(texture, blocks.AsSpan(0, bytes), layout,
                new Extent3D(w, h, 1), level, 0);
        }

        Assert.False(batch!.Submit().IsError);

        // The error callbacks arrive through the event pump.
        device.WaitIdle();

        Assert.Equal(errorsBefore, WebGpuDiagnostics.UncapturedErrorCount);
        Assert.False(device.IsLost());

        transferQueue.DestroyTransferBatch(ref batch);
        device.DestroyTexture(ref texture);
        device.Destroy();
        return true;
    }
}
