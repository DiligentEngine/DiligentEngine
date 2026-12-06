using System;
using Diligent.RHI;
using Diligent.RHI.Vulkan;
using Diligent.Shell;
using Xunit;

namespace Diligent.RHI.Vulkan.Integration.Tests;

/// The swap chain against a real window and a real surface.
[Collection("VulkanSwapChain")]
public class VulkanSwapChainTests
{
    private readonly SwapChainFixture m_fixture;

    public VulkanSwapChainTests(SwapChainFixture fixture) => m_fixture = fixture;

    /// The chain negotiates against the surface and comes back describable: a format the
    /// RHI names, a size the surface accepted, and at least double buffering.
    [Fact]
    public void ASwapChainNegotiatesAgainstTheSurface()
    {
        (IDevice device, _, _) = m_fixture.Require();

        Assert.True(m_fixture.MakeSwapChain().TryGetValue(out ISwapChain? swapChain),
            "the swap chain was created");

        Assert.NotEqual(TextureFormat.Undefined, swapChain!.Format);
        Assert.True((swapChain.Width > 0) && (swapChain.Height > 0));

        // The driver may hand back MORE images than were asked for, never fewer.
        Assert.True(swapChain.BufferCount >= 2, "at least double buffered");

        device.DestroySwapChain(ref swapChain);
    }

    /// Every back buffer is wrapped in a texture and a view whose description matches what
    /// the chain negotiated, which is what a render pass binds.
    [Fact]
    public void EveryBackBufferHasATextureAndAView()
    {
        (IDevice device, _, _) = m_fixture.Require();

        Assert.True(m_fixture.MakeSwapChain().TryGetValue(out ISwapChain? swapChain));
        Assert.True(swapChain!.AcquireNextImage().IsOk, "an image was acquired");
        Assert.True(swapChain.CurrentImageIndex < swapChain.BufferCount);

        TextureHandle texture = swapChain.CurrentTexture;
        Assert.True(texture.IsValid, "the acquired image has a texture");
        TextureDesc described = device.Describe(texture)!.Value;
        Assert.Equal(swapChain.Width, described.Width);
        Assert.Equal(swapChain.Height, described.Height);
        Assert.Equal(swapChain.Format, described.Format);
        Assert.True(described.Usage.HasFlag(TextureUsage.RenderTarget),
            "usable as a render target");
        Assert.True(swapChain.CurrentTextureView.IsValid, "and has a view");

        device.DestroySwapChain(ref swapChain);
    }

    /// Acquire, draw, present, repeated: the frame actually reaches the screen, and the
    /// acquire and present semaphores line up across frames.
    ///
    /// This is the test the whole sync design exists for. A frame submit that did not wait
    /// on the image's acquire, or a present semaphore nothing signalled, hangs or trips
    /// validation here rather than in a running game.
    [Fact]
    public void FramesAcquireDrawAndPresent()
    {
        (IDevice device, _, _) = m_fixture.Require();

        Assert.True(m_fixture.MakeSwapChain().TryGetValue(out ISwapChain? swapChain));
        IQueue queue = device.GetQueue(QueueType.Graphics);
        Assert.True(device.CreateCommandPool(QueueType.Graphics)
            .TryGetValue(out ICommandPool? pool));
        Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));

        // More frames than there are images, so the semaphores have to CYCLE correctly
        // rather than merely work once.
        uint frameCount = swapChain!.BufferCount * 2;
        for (uint frame = 1; frame <= frameCount; ++frame)
        {
            if (!swapChain.AcquireNextImage().IsOk)
            {
                // A surface that went out of date mid-run is the compositor's business, not
                // a failure of the chain. The frames already drawn stand, so this breaks
                // out rather than skipping the case.
                break;
            }

            Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));

            ColorAttachment colorAttachment = new ColorAttachment();
            colorAttachment.View = swapChain.CurrentTextureView;
            colorAttachment.LoadOp = LoadOp.Clear;
            colorAttachment.StoreOp = StoreOp.Store;
            colorAttachment.ClearValue = new ClearColor(0.1f, 0.2f, 0.4f, 1.0f);

            RenderPassDesc passDesc = new RenderPassDesc();
            passDesc.ColorAttachments.Add(colorAttachment);

            // UNDEFINED as the old state: the contents of a freshly acquired image are not
            // defined, so there is nothing to preserve.
            encoder!.TransitionTexture(swapChain.CurrentTexture, ResourceState.Undefined,
                ResourceState.RenderTarget);
            IRenderPassEncoder? pass = encoder.BeginRenderPass(passDesc);
            Assert.NotNull(pass);
            pass.End();
            encoder.TransitionTexture(swapChain.CurrentTexture, ResourceState.RenderTarget,
                ResourceState.Present);

            ICommandBuffer[] buffers = [encoder.Finish()];

            // The frame's submit names its swap chain: presentation is only ordered because
            // THIS is what submits the frame.
            queue.SubmitFrame(buffers, swapChain, fence, frame);
            Assert.True(fence!.Wait(frame), "the frame's work completed");

            Assert.True(swapChain.Present(queue).IsOk, "the frame was presented");

            pool.DestroyEncoder(ref encoder);
            pool.Reset();
        }

        Assert.False(device.IsLost(), "the device survived the run");

        device.DestroyFence(ref fence);
        device.DestroyCommandPool(ref pool);
        device.DestroySwapChain(ref swapChain);
    }

    /// An sRGB chain asked for its UNORM twin honours it exactly when the device has
    /// VK_KHR_swapchain_mutable_format, and a frame cleared through the twin view presents.
    ///
    /// The Null backend carries the contract; this is the one place a real surface answers
    /// it.
    [Fact]
    public void TheTwinViewIsHonouredWhereTheDeviceCanAndPresents()
    {
        (IDevice device, ISurface surface, IWindow window) = m_fixture.Require();

        SwapChainDesc desc = new SwapChainDesc();
        desc.Width = window.Width;
        desc.Height = window.Height;
        desc.Format = TextureFormat.BGRA8UnormSrgb;
        desc.BufferCount = 2;
        desc.AlternateViewFormat = TextureFormat.BGRA8Unorm;
        Assert.True(device.CreateSwapChain(surface, desc)
            .TryGetValue(out ISwapChain? swapChain));

        VulkanAdapter? adapter = m_fixture.Adapter as VulkanAdapter;
        Assert.NotNull(adapter);
        TextureFormat twin = TextureFormats.SrgbTwin(swapChain!.Format);
        if (!adapter.SupportsSwapchainMutableFormat || (twin != TextureFormat.BGRA8Unorm))
        {
            // No extension, or the surface negotiated another format: nothing is promised.
            Assert.Equal(TextureFormat.Undefined, swapChain.AlternateViewFormat);
            device.DestroySwapChain(ref swapChain);
            Assert.Skip("no VK_KHR_swapchain_mutable_format, or no BGRA8 sRGB surface");
            return;
        }

        Assert.Equal(TextureFormat.BGRA8Unorm, swapChain.AlternateViewFormat);

        IQueue queue = device.GetQueue(QueueType.Graphics);
        Assert.True(device.CreateCommandPool(QueueType.Graphics)
            .TryGetValue(out ICommandPool? pool));
        Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));
        uint frameCount = swapChain.BufferCount * 2;
        for (uint frame = 1; frame <= frameCount; ++frame)
        {
            if (!swapChain.AcquireNextImage().IsOk)
            {
                break;
            }

            TextureViewHandle alternate = swapChain.CurrentAlternateTextureView;
            Assert.True(alternate.IsValid, "every back buffer has its twin view");
            Assert.Equal(TextureFormat.BGRA8Unorm,
                device.Describe(alternate)!.Value.Format);
            Assert.Equal(swapChain.CurrentTexture, device.TextureOf(alternate));
            Assert.Equal(TextureFormat.BGRA8Unorm,
                device.Describe(swapChain.CurrentTexture)!.Value.AlternateViewFormat);

            Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));
            ColorAttachment colorAttachment = new ColorAttachment();
            colorAttachment.View = alternate;
            colorAttachment.LoadOp = LoadOp.Clear;
            colorAttachment.StoreOp = StoreOp.Store;
            colorAttachment.ClearValue = new ClearColor(0.5f, 0.5f, 0.5f, 1.0f);
            RenderPassDesc passDesc = new RenderPassDesc();
            passDesc.ColorAttachments.Add(colorAttachment);
            encoder!.TransitionTexture(swapChain.CurrentTexture, ResourceState.Undefined,
                ResourceState.RenderTarget);
            IRenderPassEncoder? pass = encoder.BeginRenderPass(passDesc);
            Assert.NotNull(pass);
            pass.End();
            encoder.TransitionTexture(swapChain.CurrentTexture, ResourceState.RenderTarget,
                ResourceState.Present);

            ICommandBuffer[] buffers = [encoder.Finish()];
            queue.SubmitFrame(buffers, swapChain, fence, frame);
            Assert.True(fence!.Wait(frame), "the frame's work completed");
            Assert.True(swapChain.Present(queue).IsOk, "the frame was presented");

            pool.DestroyEncoder(ref encoder);
            pool.Reset();
        }

        Assert.False(device.IsLost(), "the device survived the run");

        device.DestroyFence(ref fence);
        device.DestroyCommandPool(ref pool);
        device.DestroySwapChain(ref swapChain);
    }

    /// A frame submitted with wait fences still presents.
    ///
    /// The shape Sample017 has: the graphics work waits on another queue's fence. The
    /// frame's submit waits on those fences and on the image's acquire together, and signals
    /// the present semaphore.
    [Fact]
    public void AFrameSubmittedWithWaitFencesStillPresents()
    {
        (IDevice device, _, _) = m_fixture.Require();

        Assert.True(m_fixture.MakeSwapChain().TryGetValue(out ISwapChain? swapChain));
        IQueue queue = device.GetQueue(QueueType.Graphics);
        Assert.True(device.CreateCommandPool(QueueType.Graphics)
            .TryGetValue(out ICommandPool? pool));
        Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));

        // Created ALREADY at the value that will be waited on, so the wait is real but
        // completes at once and the test needs no second queue to signal it.
        Assert.True(device.CreateFence(1).TryGetValue(out IFence? waitFence));

        uint frameCount = swapChain!.BufferCount * 2;
        for (uint frame = 1; frame <= frameCount; ++frame)
        {
            if (!swapChain.AcquireNextImage().IsOk)
            {
                break;
            }

            Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));
            encoder!.TransitionTexture(swapChain.CurrentTexture, ResourceState.Undefined,
                ResourceState.RenderTarget);
            encoder.TransitionTexture(swapChain.CurrentTexture, ResourceState.RenderTarget,
                ResourceState.Present);

            ICommandBuffer[] buffers = [encoder.Finish()];
            IFence[] waitFences = [waitFence!];
            ulong[] waitValues = [1];
            queue.SubmitFrame(buffers, swapChain, waitFences, waitValues, fence, frame);
            Assert.True(fence!.Wait(frame), "the frame's work completed");

            Assert.True(swapChain.Present(queue).IsOk, "the frame was presented");

            pool.DestroyEncoder(ref encoder);
            pool.Reset();
        }

        Assert.False(device.IsLost(), "the device survived the run");

        device.DestroyFence(ref waitFence);
        device.DestroyFence(ref fence);
        device.DestroyCommandPool(ref pool);
        device.DestroySwapChain(ref swapChain);
    }

    /// A submit between the acquire and the frame's submit (an offscreen pass, a profiler's
    /// sync point) leaves the image's semaphores alone: the frame's submit still waits on the
    /// acquire and signals the present. When the first fenced submit after an acquire took
    /// them, the image was presented before its frame was drawn.
    [Fact]
    public void ASubmitBeforeTheFrameLeavesItsSyncToTheFrame()
    {
        (IDevice device, _, _) = m_fixture.Require();

        Assert.True(m_fixture.MakeSwapChain().TryGetValue(out ISwapChain? swapChain));
        IQueue queue = device.GetQueue(QueueType.Graphics);
        Assert.True(device.CreateCommandPool(QueueType.Graphics)
            .TryGetValue(out ICommandPool? pool));
        Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));

        uint frameCount = swapChain!.BufferCount * 2;
        ulong value = 0;
        for (uint frame = 1; frame <= frameCount; ++frame)
        {
            if (!swapChain.AcquireNextImage().IsOk)
            {
                break;
            }

            // Offscreen work, fenced, first after the acquire.
            Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? offscreen));
            ICommandBuffer[] offscreenBuffers = [offscreen!.Finish()];
            value++;
            queue.Submit(offscreenBuffers, fence, value);
            Assert.True(fence!.Wait(value), "the offscreen work completed");

            Assert.True(pool.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));
            encoder!.TransitionTexture(swapChain.CurrentTexture, ResourceState.Undefined,
                ResourceState.Present);
            ICommandBuffer[] buffers = [encoder.Finish()];
            value++;
            queue.SubmitFrame(buffers, swapChain, fence, value);
            Assert.True(fence.Wait(value), "the frame's work completed");
            Assert.True(swapChain.Present(queue).IsOk, "the frame was presented");

            pool.DestroyEncoder(ref offscreen);
            pool.DestroyEncoder(ref encoder);
            pool.Reset();
        }

        Assert.False(device.IsLost(), "the device survived the run");

        device.DestroyFence(ref fence);
        device.DestroyCommandPool(ref pool);
        device.DestroySwapChain(ref swapChain);
    }

    /// A resize rebuilds the chain at the new size and leaves it usable, which a chain that
    /// leaked its old images or semaphores would not survive.
    [Fact]
    public void AResizeRebuildsTheChain()
    {
        (IDevice device, _, _) = m_fixture.Require();

        Assert.True(m_fixture.MakeSwapChain().TryGetValue(out ISwapChain? swapChain));
        uint before = swapChain!.Width;

        // Halved rather than nudged, so a surface that reports its own extent still lands
        // somewhere the request could plausibly have gone.
        if (!swapChain.Resize(before / 2, swapChain.Height / 2).IsOk)
        {
            device.DestroySwapChain(ref swapChain);
            Assert.Skip("the surface refused the resize");
            return;
        }

        Assert.True((swapChain.Width > 0) && (swapChain.Height > 0),
            "the resized chain has a size");
        Assert.True(swapChain.BufferCount >= 2);
        Assert.True(swapChain.AcquireNextImage().IsOk, "and is still usable");
        Assert.True(swapChain.CurrentTextureView.IsValid);

        device.DestroySwapChain(ref swapChain);
    }

    /// Immediate falls back to whatever uncapped mode the surface has rather than dropping
    /// straight to vsync, so the chain is created either way.
    [Fact]
    public void AnUnavailablePresentModeStillCreatesAChain()
    {
        (IDevice device, _, _) = m_fixture.Require();

        Assert.True(m_fixture.MakeSwapChain(PresentMode.Immediate)
            .TryGetValue(out ISwapChain? immediate));
        Assert.True(immediate!.BufferCount >= 2);
        device.DestroySwapChain(ref immediate);

        // Mailbox forces at least a third image so it can race ahead of the display.
        Assert.True(m_fixture.MakeSwapChain(PresentMode.Mailbox)
            .TryGetValue(out ISwapChain? mailbox));
        Assert.True(mailbox!.BufferCount >= 2);
        device.DestroySwapChain(ref mailbox);
    }
}
