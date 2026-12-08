using Xunit;

namespace Diligent.RHI.WebGPU.Tests;

/// A scissor reaching past the target, before it, or wholly outside it is clipped to the render
/// area, without an error.
///
/// In the browser the scene went black now and then: world space UI over a character half off
/// screen set a scissor past the target's right edge ("Scissor rect (x: 1933, ...) is not
/// contained in the render area"), WebGPU refused the whole command encoder for it, and the
/// frame never drew.
///
/// It takes the shared collection: WebGpuDiagnostics counts uncaptured errors PROCESS
/// WIDE, so a suite that deliberately provokes a refusal must not run beside one that
/// reads the count. Beef's runner was single threaded and needed none of this.
[Collection(SharedGlobals.Name)]
public sealed class ScissorTests
{
    [Fact]
    public void AScissorReachingOutsideTheRenderAreaIsClippedToItWithoutAnError()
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

            Assert.True(device
                .CreateTexture(TextureDesc.RenderTarget(TextureFormat.RGBA8Unorm, 64, 48))
                .TryGetValue(out TextureHandle target));

            TextureViewDesc viewDesc = new TextureViewDesc
            {
                Format = TextureFormat.RGBA8Unorm,
            };

            Assert.True(device.CreateTextureView(target, viewDesc).TryGetValue(
                out TextureViewHandle view));

            Assert.True(device.CreateCommandPool(QueueType.Graphics).TryGetValue(
                out ICommandPool? pool));
            Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));

            RenderPassDesc pass = new RenderPassDesc();
            pass.ColorAttachments.Add(new ColorAttachment
            {
                View = view,
                ClearValue = ClearColor.Black,
            });

            IRenderPassEncoder renderPass = encoder!.BeginRenderPass(pass);
            Assert.NotNull(renderPass);

            // Past the right edge (the browser's case).
            renderPass.SetScissor(70, 10, 0, 10);

            // Reaching over the bottom right corner.
            renderPass.SetScissor(50, 40, 30, 20);

            // Starting before the top left.
            renderPass.SetScissor(-8, -4, 16, 16);

            // Wholly outside.
            renderPass.SetScissor(100, 100, 5, 5);
            renderPass.End();

            Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));
            ICommandBuffer[] submitted = [encoder.Finish()];
            Assert.NotNull(submitted[0]);
            queue.Submit(submitted, fence, 1);
            Assert.True(fence!.Wait(1, ulong.MaxValue));

            // The error callbacks arrive through the event pump.
            device.WaitIdle();

            Assert.Equal(errorsBefore, WebGpuDiagnostics.UncapturedErrorCount);
            Assert.False(device.IsLost());

            device.DestroyFence(ref fence);
            device.DestroyCommandPool(ref pool);
            device.DestroyTextureView(ref view);
            device.DestroyTexture(ref target);
            device.Destroy();
        }
        finally
        {
            backend.Destroy();
        }
    }
}
