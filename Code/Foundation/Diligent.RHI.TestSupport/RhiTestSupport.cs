using System;
using Diligent.RHI;

namespace Diligent.RHI.TestSupport;

/// A small, backend agnostic substrate for offscreen render tests: make a device, and read a
/// rendered colour target back into something a test can probe.
///
/// STRUCTURAL probes only. A caller asserts PROPERTIES of the pixels, which is edge coverage,
/// brightness splits, colours agreeing, and never a difference against a stored image: a golden
/// image drifts across drivers and cards and then fails for reasons that are not the code's. What
/// lives here is only the reusable plumbing; each suite keeps its own render setup and its own
/// assertions.
public static unsafe class RhiTestSupport
{
    /// A device off a backend's first adapter.
    ///
    /// Null means the test should SKIP rather than fail: a machine with no adapter, or one where
    /// device creation does not go through, is a machine that cannot answer the question, which is
    /// different from answering it wrongly.
    public static IDevice? MakeTestDevice(IBackend? backend)
    {
        if (backend == null)
        {
            return null;
        }

        ReadOnlySpan<IAdapter> adapters = backend.EnumerateAdapters();
        if (adapters.IsEmpty)
        {
            return null;
        }

        if (!adapters[0].CreateDevice(new DeviceDesc()).TryGetValue(out IDevice? device))
        {
            return null;
        }

        return device;
    }

    /// Reads back a colour target that has ALREADY been rendered and left in the copy source
    /// state.
    ///
    /// It owns a command buffer for the copy and a readable staging buffer, blocks on a fence, and
    /// unpacks the aligned rows into a tightly packed image. DECOUPLED from the render command
    /// stream, the target being a persistent texture, so a caller renders however it likes and
    /// then asks for this.
    ///
    /// An invalid image comes back on any failure, which a caller reads the same way it reads a
    /// null device.
    public static CapturedImage Readback(IDevice device, TextureHandle colorTarget, uint width,
        uint height)
    {
        ArgumentNullException.ThrowIfNull(device);

        CapturedImage image = new CapturedImage();
        if (!colorTarget.IsValid || (width == 0) || (height == 0))
        {
            return image;
        }

        // Every backend wants 256 byte rows in the buffer, whatever the image's own width is: it
        // is DX12 that REQUIRES it, the placed footprint pitch being a multiple of 256, and the
        // others are happy to be handed the same.
        uint bytesPerRow = ((width * 4) + 255) & ~255u;

        BufferDesc bufferDesc = new BufferDesc
        {
            Size = (ulong)bytesPerRow * height,
            Usage = BufferUsage.CopyDst,
            Memory = MemoryLocation.GpuToCpu,
            Label = "testsupport.readback",
        };

        if (!device.CreateBuffer(bufferDesc).TryGetValue(out BufferHandle readback))
        {
            return image;
        }

        // Where the Beef stacked `defer`s, the C# form is one try/finally per owned thing, in the
        // same order: the encoder is released only after the device has gone idle, so the copy it
        // recorded is never freed out from under a submission still in flight.
        try
        {
            IQueue? queue = device.GetQueue(QueueType.Graphics);
            if (queue == null)
            {
                return image;
            }

            if (!device.CreateCommandPool(QueueType.Graphics)
                .TryGetValue(out ICommandPool? pool))
            {
                return image;
            }

            try
            {
                if (!device.CreateFence(0).TryGetValue(out IFence? fence))
                {
                    return image;
                }

                try
                {
                    if (!pool.CreateEncoder().TryGetValue(out ICommandEncoder? encoder))
                    {
                        return image;
                    }

                    try
                    {
                        Copy(device, encoder, queue, fence, readback, colorTarget, width, height,
                            bytesPerRow, image);
                    }
                    finally
                    {
                        pool.DestroyEncoder(ref encoder);
                    }
                }
                finally
                {
                    device.DestroyFence(ref fence);
                }
            }
            finally
            {
                device.DestroyCommandPool(ref pool);
            }
        }
        finally
        {
            device.DestroyBuffer(ref readback);
        }

        return image;
    }

    private static void Copy(IDevice device, ICommandEncoder encoder, IQueue queue, IFence fence,
        BufferHandle readback, TextureHandle colorTarget, uint width, uint height,
        uint bytesPerRow, CapturedImage image)
    {
        BufferTextureCopyRegion region = new BufferTextureCopyRegion
        {
            BytesPerRow = bytesPerRow,
            RowsPerImage = height,
            TextureExtent = new Extent3D(width, height, 1),
        };

        encoder.CopyTextureToBuffer(colorTarget, readback, region);

        ICommandBuffer? commandBuffer = encoder.Finish();
        if (commandBuffer == null)
        {
            device.WaitIdle();
            return;
        }

        ICommandBuffer[] buffers = [commandBuffer];
        queue.Submit(buffers, fence, 1);
        fence.Wait(1);

        byte* mapped = (byte*)device.Map(readback);
        if (mapped != null)
        {
            image.Allocate(width, height);

            // Row by row, because the source rows are padded out to the alignment and the
            // destination's are not.
            for (uint y = 0; y < height; y++)
            {
                ReadOnlySpan<byte> source = new ReadOnlySpan<byte>(
                    mapped + ((int)y * (int)bytesPerRow), (int)width * 4);
                source.CopyTo(image.Rgba.AsSpan((int)y * (int)width * 4));
            }

            device.Unmap(readback);
            image.Valid = true;
        }

        device.WaitIdle();
    }
}
