using System;
using Xunit;

namespace Diligent.RHI.WebGPU.Tests;

/// The whole path through the backend on a real GPU: encode, submit, wait, read back.
///
/// This is the case that proves the emulations actually work rather than merely compile: the
/// fence has no WebGPU object behind it, and the readback map is a real one.
public sealed unsafe class RoundTripTests
{
    /// WebGPU has no fence, so the RHI's timeline is a CPU one: a fenced submit registers a
    /// work done callback that records its value when the GPU passes that submission. An EMPTY
    /// submission still has to carry the signal through, which is the case that catches a
    /// fence wired only to the command path.
    [Fact]
    public void AFenceSignalsThroughAnEmptySubmission()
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
            Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));
            Assert.Equal(0UL, fence!.CompletedValue());

            IQueue queue = device.GetQueue(QueueType.Graphics, 0);
            queue.Submit(default, fence, 7);

            Assert.True(fence.Wait(7, 0),
                "the signal arrives with nothing submitted behind it");
            Assert.Equal(7UL, fence.CompletedValue());

            device.DestroyFence(ref fence);
            device.Destroy();
        }
        finally
        {
            backend.Destroy();
        }
    }

    /// A render pass clears an offscreen target to a known colour, the target is copied into a
    /// readback buffer, and the pixels are checked on the CPU. Everything between the encoder
    /// and the map has to be right for this to come back red.
    [Fact]
    public void AClearSurvivesTheRoundTripToTheCpu()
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
            TextureDesc targetDesc =
                TextureDesc.RenderTarget(TextureFormat.RGBA8Unorm, 4, 4);
            targetDesc.Usage = TextureUsage.RenderTarget | TextureUsage.CopySrc;
            Assert.True(device.CreateTexture(targetDesc).TryGetValue(
                out TextureHandle target));

            TextureViewDesc viewDesc = new TextureViewDesc
            {
                Format = TextureFormat.RGBA8Unorm,
            };

            Assert.True(device.CreateTextureView(target, viewDesc).TryGetValue(
                out TextureViewHandle view));

            // Four rows of 256 bytes: WebGPU aligns a texture to buffer copy's bytesPerRow to
            // 256, so the rows are PADDED and the readback is not 4x4x4 bytes packed.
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

            RenderPassDesc pass = new RenderPassDesc();
            ColorAttachment color = new ColorAttachment
            {
                View = view,
                LoadOp = LoadOp.Clear,
                StoreOp = StoreOp.Store,

                // Pure red. ClearColor has its own parameterless constructor (A defaults
                // to 1), so the fields are set rather than taking a positional constructor
                // the C# type does not have.
                ClearValue = new ClearColor { R = 1.0f, G = 0.0f, B = 0.0f, A = 1.0f },
            };

            pass.ColorAttachments.Add(color);

            IRenderPassEncoder renderPass = encoder!.BeginRenderPass(pass);
            Assert.NotNull(renderPass);
            renderPass.End();

            BufferTextureCopyRegion region = new BufferTextureCopyRegion
            {
                BytesPerRow = 256,
                RowsPerImage = 4,
                TextureExtent = new Extent3D(4, 4, 1),
            };

            encoder.CopyTextureToBuffer(target, readback, region);

            ICommandBuffer commandBuffer = encoder.Finish();
            Assert.NotNull(commandBuffer);

            Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));
            ICommandBuffer[] submitted = [commandBuffer];
            device.GetQueue(QueueType.Graphics, 0).Submit(submitted, fence, 1);
            Assert.True(fence!.Wait(1, ulong.MaxValue), "the submission retires");

            byte* pixels = (byte*)device.Map(readback);
            Assert.True(pixels != null, "a GpuToCpu buffer maps for real");
            Assert.Equal(255, pixels[0]);
            Assert.Equal(0, pixels[1]);
            Assert.Equal(0, pixels[2]);
            Assert.Equal(255, pixels[3]);

            // The last row, reached through the PADDED stride rather than through 4 * 4.
            Assert.Equal(255, pixels[(256 * 3) + 0]);
            device.Unmap(readback);

            Assert.False(device.IsLost());

            device.DestroyFence(ref fence);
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

    /// A queued work done callback may be delivered AFTER the fence it signals is gone. The
    /// detach and orphan handshake has to keep that delivery writing into live memory, and
    /// teardown has to survive signals still queued behind it.
    [Fact]
    public void DestroyingAFenceWithAPendingSignalIsSafe()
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

            // The fast path: submit, wait, which resolves the signal, destroy, then keep
            // pumping. A late callback must hit the detached record rather than the fence.
            Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));
            queue.Submit(default, fence, 1);
            Assert.True(fence!.Wait(1, ulong.MaxValue));
            device.DestroyFence(ref fence);
            queue.WaitIdle();

            // And without waiting at all: the callback may still be queued when the fence
            // goes, and more work follows it into a full teardown.
            Assert.True(device.CreateFence(0).TryGetValue(out IFence? abandoned));
            queue.Submit(default, abandoned, 1);

            // No Wait: the signal may still be queued.
            device.DestroyFence(ref abandoned);
            queue.Submit(default);
            queue.WaitIdle();

            Assert.False(device.IsLost());
            device.Destroy();
        }
        finally
        {
            backend.Destroy();
        }
    }
}
