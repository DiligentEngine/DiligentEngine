using System;
using Diligent.Core;
using Xunit;

namespace Diligent.RHI.DX12.Tests;

/// The whole path through the backend on a real GPU: encode, submit, wait, read back.
///
/// This is the case that proves the backend works rather than merely compiles. Every layer is
/// involved: the command pool's allocator, the encoder's barriers, the render pass's render
/// target view cut out of the device's RTV heap, the queue's timeline fence, and the readback
/// heap's persistent map.
public sealed unsafe class RoundTripTests
{
    /// An EMPTY submission still carries its signal through, which is the case that catches a
    /// fence wired only to the command path.
    [Fact]
    public void AFenceSignalsThroughAnEmptySubmission()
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
            Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));
            Assert.Equal(0UL, fence!.CompletedValue());

            IQueue queue = device.GetQueue(QueueType.Graphics, 0);
            queue.Submit(default, fence, 7);

            Assert.True(fence.Wait(7, ulong.MaxValue),
                "the signal arrives with nothing submitted behind it");
            Assert.Equal(7UL, fence.CompletedValue());

            // And a value already passed answers at once rather than waiting again.
            Assert.True(fence.Wait(7, 0));
            Assert.True(fence.Wait(3, 0), "a value behind the completed one is passed too");

            device.DestroyFence(ref fence);
            device.Destroy();
        }
        finally
        {
            backend.Destroy();
        }
    }

    /// A render pass clears an offscreen target to a known colour, the target is copied into a
    /// readback buffer, and the pixels are checked on the CPU.
    [Fact]
    public void AClearSurvivesTheRoundTripToTheCpu()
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
            const uint Size = 4;

            TextureDesc targetDesc =
                TextureDesc.RenderTarget(TextureFormat.RGBA8Unorm, Size, Size);
            targetDesc.Usage = TextureUsage.RenderTarget | TextureUsage.CopySrc;
            Assert.True(device.CreateTexture(targetDesc).TryGetValue(
                out TextureHandle target));

            TextureViewDesc viewDesc = new TextureViewDesc
            {
                Format = TextureFormat.RGBA8Unorm,
            };

            Assert.True(device.CreateTextureView(target, viewDesc).TryGetValue(
                out TextureViewHandle view));

            // D3D12 wants each row of a texture copy 256 byte aligned, so the readback buffer
            // is sized by that stride rather than by the texture's own width.
            BufferDesc readbackDesc = new BufferDesc
            {
                Size = Size * 256,
                Usage = BufferUsage.CopyDst,
                Memory = MemoryLocation.GpuToCpu,
            };

            Assert.True(device.CreateBuffer(readbackDesc).TryGetValue(
                out BufferHandle readback));

            Assert.True(device.CreateCommandPool(QueueType.Graphics).TryGetValue(
                out ICommandPool? pool));
            Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));

            RenderPassDesc pass = new RenderPassDesc();
            pass.ColorAttachments.Add(new ColorAttachment
            {
                View = view,
                LoadOp = LoadOp.Clear,

                // A colour no default would produce: red, half green, no blue, opaque.
                ClearValue = new ClearColor
                {
                    R = 1.0f,
                    G = 0.5f,
                    B = 0.0f,
                    A = 1.0f,
                },
            });

            IRenderPassEncoder renderPass = encoder!.BeginRenderPass(pass);
            renderPass.End();

            // The target was created in RENDER_TARGET and the copy needs COPY_SOURCE, which
            // the barrier below states from the state the tracker holds.
            BarrierGroup toCopy = new BarrierGroup
            {
                TextureBarriers = new TextureBarrier[]
                {
                    new TextureBarrier
                    {
                        Texture = target,
                        NewState = ResourceState.CopySrc,
                    },
                },
            };

            encoder.Barrier(toCopy);

            BufferTextureCopyRegion region = new BufferTextureCopyRegion
            {
                BytesPerRow = 256,
                RowsPerImage = Size,
                TextureExtent = new Extent3D(Size, Size, 1),
            };

            encoder.CopyTextureToBuffer(target, readback, region);

            Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));
            ICommandBuffer[] submitted = [encoder.Finish()];
            device.GetQueue(QueueType.Graphics, 0).Submit(submitted, fence, 1);
            Assert.True(fence!.Wait(1, ulong.MaxValue));

            byte* pixels = (byte*)device.Map(readback);
            Assert.True(pixels != null, "a readback heap is mapped persistently");

            // Every pixel of every row, read at the 256 byte stride the copy used.
            for (uint y = 0; y < Size; y++)
            {
                for (uint x = 0; x < Size; x++)
                {
                    byte* px = pixels + (y * 256) + (x * 4);
                    Assert.Equal(255, px[0]);
                    Assert.True((px[1] >= 126) && (px[1] <= 129),
                        $"half green at ({x}, {y}) read {px[1]}");
                    Assert.Equal(0, px[2]);
                    Assert.Equal(255, px[3]);
                }
            }

            device.Unmap(readback);

            device.WaitIdle();
            Assert.False(device.IsLost());

            device.DestroyFence(ref fence);
            pool.DestroyEncoder(ref encoder);
            device.DestroyCommandPool(ref pool);
            device.DestroyBuffer(ref readback);
            device.DestroyTextureView(ref view);
            device.DestroyTexture(ref target);
            device.Destroy();
        }
        finally
        {
            backend.Destroy();
        }
    }

    /// A per frame cycle: map the last frame's readback, then submit new work touching the same
    /// buffer. A readback heap is mapped ONCE and left mapped on this backend, so Unmap is a
    /// no-op and the next submit must not be disturbed by it.
    [Fact]
    public void APerFrameMapUnmapResubmitCycleStaysValid()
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
            BufferDesc sourceDesc = new BufferDesc
            {
                Size = 64,
                Usage = BufferUsage.CopySrc | BufferUsage.CopyDst,
                Memory = MemoryLocation.CpuToGpu,
            };

            Assert.True(device.CreateBuffer(sourceDesc).TryGetValue(out BufferHandle source));

            // An upload heap is mapped persistently too, so the pointer is the same every
            // time: that is the contract Map carries on this backend.
            void* first = device.Map(source);
            void* second = device.Map(source);
            Assert.True(first != null);
            Assert.True(first == second, "an upload heap's mapping is persistent");
            new Span<byte>(first, 64).Fill(0x7E);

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
                    byte* mapped = (byte*)device.Map(readback);
                    Assert.True(mapped != null);
                    Assert.Equal(0x7E, mapped[0]);
                    Assert.Equal(0x7E, mapped[63]);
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

            // The pool recycles only once its work is done, which the idle above guarantees.
            pool!.Reset();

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
}
