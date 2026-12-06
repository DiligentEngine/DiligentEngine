using System;
using Diligent.Core;
using Diligent.RHI;
using Xunit;

namespace Diligent.RHI.Null.Tests;

/// The pieces a frame loop actually drives: surface, swap chain, pool, encoder, queue and fence.
/// This is what makes the null backend worth having, so it is walked end to end.
public class NullFrameTests
{
    /// A surface is made from ANY handle, zero included: there is no windowing system to reject
    /// it, and refusing would make a headless swap chain untestable.
    [Fact]
    public void ASurfaceComesFromAnyHandle()
    {
        using NullHost host = new NullHost();

        Assert.True(host.Backend.CreateSurface(0).TryGetValue(out ISurface? surface));
        Assert.NotNull(surface);

        Assert.True(host.Backend.CreateSurface(0x1234, 0, SurfacePlatform.Win32)
            .TryGetValue(out ISurface? other));
        Assert.NotSame(surface, other); // each call makes its own
    }

    [Fact]
    public void TheSwapChainReportsWhatItWasAskedFor()
    {
        using NullHost host = new NullHost();
        IDevice device = host.Device;
        ISurface surface = host.Backend.CreateSurface(0).Value;

        SwapChainDesc desc = new SwapChainDesc
        {
            Width = 800,
            Height = 600,
            Format = TextureFormat.RGBA8Unorm,
            BufferCount = 3,
        };

        Assert.True(device.CreateSwapChain(surface, desc).TryGetValue(out ISwapChain? swapChain));
        Assert.Equal(800u, swapChain.Width);
        Assert.Equal(600u, swapChain.Height);
        Assert.Equal(TextureFormat.RGBA8Unorm, swapChain.Format);
        Assert.Equal(3u, swapChain.BufferCount);

        // The back buffer and its view exist and agree with the chain, so a pass can be built
        // against them headlessly.
        Assert.True(swapChain.CurrentTexture.IsValid);
        Assert.True(swapChain.CurrentTextureView.IsValid);
        Assert.Equal(swapChain.CurrentTexture, device.TextureOf(swapChain.CurrentTextureView));
        Assert.Equal(TextureFormat.RGBA8Unorm,
            device.Describe(swapChain.CurrentTexture)!.Value.Format);
        Assert.Equal(800u, device.Describe(swapChain.CurrentTexture)!.Value.Width);

        device.DestroySwapChain(ref swapChain);
        Assert.Null(swapChain);
    }

    /// A swap chain honours an asked-for sRGB or UNORM twin view, and only that: the Null backend
    /// carries the contract, since no test can make a windowed swap chain.
    [Fact]
    public void TheSwapChainHonoursATwinViewAndOnlyThat()
    {
        using NullHost host = new NullHost();
        IDevice device = host.Device;
        ISurface surface = host.Backend.CreateSurface(0).Value;

        SwapChainDesc desc = new SwapChainDesc
        {
            Width = 8,
            Height = 8,
            Format = TextureFormat.BGRA8UnormSrgb,
        };

        ISwapChain? plain = device.CreateSwapChain(surface, desc).Value;
        Assert.Equal(TextureFormat.Undefined, plain.AlternateViewFormat); // not asked for
        Assert.False(plain.CurrentAlternateTextureView.IsValid);
        device.DestroySwapChain(ref plain);

        desc.AlternateViewFormat = TextureFormat.BGRA8Unorm;
        ISwapChain? twin = device.CreateSwapChain(surface, desc).Value;
        Assert.True(twin.AcquireNextImage().IsOk);
        Assert.Equal(TextureFormat.BGRA8Unorm, twin.AlternateViewFormat);
        Assert.True(twin.CurrentAlternateTextureView.IsValid);
        Assert.Equal(TextureFormat.BGRA8Unorm,
            device.Describe(twin.CurrentAlternateTextureView)!.Value.Format);

        // A view of the same back buffer.
        Assert.Equal(twin.CurrentTexture, device.TextureOf(twin.CurrentAlternateTextureView));
        Assert.Equal(TextureFormat.BGRA8UnormSrgb,
            device.Describe(twin.CurrentTextureView)!.Value.Format);
        Assert.Equal(TextureFormat.BGRA8Unorm,
            device.Describe(twin.CurrentTexture)!.Value.AlternateViewFormat);
        device.DestroySwapChain(ref twin);

        desc.AlternateViewFormat = TextureFormat.RGBA16Float; // not the twin: refused quietly
        ISwapChain? wrong = device.CreateSwapChain(surface, desc).Value;
        Assert.Equal(TextureFormat.Undefined, wrong.AlternateViewFormat);
        Assert.False(wrong.CurrentAlternateTextureView.IsValid);
        device.DestroySwapChain(ref wrong);
    }

    /// A display that presents turned (a phone held away from its natural orientation): a swap
    /// chain that asks to pre-rotate is made in the display's orientation, its images the window
    /// turned, and says how to turn the picture; one that does not ask is drawn as the window
    /// stands.
    [Fact]
    public void ASwapChainAskedToPreRotateTakesTheDisplaysTurn()
    {
        using NullHost host = new NullHost();
        IDevice device = host.Device;
        host.Null.DisplayTurn = ContentRotation.Quarter;
        ISurface surface = host.Backend.CreateSurface(0).Value;

        SwapChainDesc desc = new SwapChainDesc
        {
            Width = 2400,
            Height = 1080,
        };

        ISwapChain? plain = device.CreateSwapChain(surface, desc).Value;
        Assert.Equal(ContentRotation.None, plain.PreRotation);
        Assert.Equal(2400u, plain.Width);
        device.DestroySwapChain(ref plain);

        desc.PreRotate = true;
        ISwapChain? turned = device.CreateSwapChain(surface, desc).Value;
        Assert.Equal(ContentRotation.Quarter, turned.PreRotation);
        Assert.Equal(1080u, turned.Width);
        Assert.Equal(2400u, turned.Height);

        // The phone held upright: still the window turned.
        Assert.True(turned.Resize(1080, 2400).IsOk);
        Assert.Equal(2400u, turned.Width);
        Assert.Equal(1080u, turned.Height);
        device.DestroySwapChain(ref turned);
    }

    /// The acquired index CYCLES. A caller keying per frame resources on it is exercised properly,
    /// and one that assumed it never moved is caught here rather than on hardware.
    [Fact]
    public void AcquiringCyclesThroughTheBackBuffers()
    {
        using NullHost host = new NullHost();
        IDevice device = host.Device;
        ISurface surface = host.Backend.CreateSurface(0).Value;

        SwapChainDesc desc = new SwapChainDesc
        {
            Width = 64,
            Height = 64,
            BufferCount = 3,
        };

        ISwapChain? swapChain = device.CreateSwapChain(surface, desc).Value;

        uint[] seen = new uint[3];
        for (int i = 0; i < 3; i++)
        {
            Assert.True(swapChain.AcquireNextImage().IsOk);
            seen[i] = swapChain.CurrentImageIndex;
            Assert.True(seen[i] < 3, "the index stays within the buffer count");
        }

        Assert.NotEqual(seen[1], seen[0]); // it actually advances
        Assert.NotEqual(seen[2], seen[1]);

        // And it wraps rather than running away.
        Assert.True(swapChain.AcquireNextImage().IsOk);
        Assert.Equal(seen[0], swapChain.CurrentImageIndex);

        Assert.True(swapChain.Present(device.GetQueue(QueueType.Graphics)).IsOk);

        Assert.True(swapChain.Resize(1280, 720).IsOk);
        Assert.Equal(1280u, swapChain.Width);
        Assert.Equal(720u, swapChain.Height);

        device.DestroySwapChain(ref swapChain);
    }

    /// A descriptor asking for no buffers still yields a usable chain rather than dividing by zero
    /// on the first acquire.
    [Fact]
    public void AZeroBufferCountIsClampedNotDividedBy()
    {
        using NullHost host = new NullHost();
        IDevice device = host.Device;
        ISurface surface = host.Backend.CreateSurface(0).Value;

        SwapChainDesc desc = new SwapChainDesc
        {
            BufferCount = 0,
        };

        ISwapChain? swapChain = device.CreateSwapChain(surface, desc).Value;
        Assert.True(swapChain.BufferCount >= 1);
        Assert.True(swapChain.AcquireNextImage().IsOk);
        Assert.Equal(0u, swapChain.CurrentImageIndex);
        device.DestroySwapChain(ref swapChain);
    }

    /// A fence STARTS at the value it was created with and only ever moves forward.
    [Fact]
    public void AFenceStartsSignalledAndNeverGoesBackwards()
    {
        using NullHost host = new NullHost();
        IDevice device = host.Device;

        Assert.True(device.CreateFence(5).TryGetValue(out IFence? fence));
        Assert.Equal(5ul, fence.CompletedValue()); // created at the value asked for

        // Waiting succeeds at once and carries the counter forward: there is no GPU to be behind,
        // and a fence that never signalled would hang every headless loop.
        Assert.True(fence.Wait(10));
        Assert.Equal(10ul, fence.CompletedValue());

        // Waiting for something already passed does not rewind it.
        Assert.True(fence.Wait(3));
        Assert.Equal(10ul, fence.CompletedValue()); // monotonic

        device.DestroyFence(ref fence);
        Assert.Null(fence);
    }

    /// Submitting with a fence completes the work immediately, which is what lets a submit then
    /// wait loop make progress.
    [Fact]
    public void SubmittingSignalsTheFence()
    {
        using NullHost host = new NullHost();
        IDevice device = host.Device;
        IQueue queue = device.GetQueue(QueueType.Graphics);

        Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));
        Assert.Equal(0ul, fence.CompletedValue());

        queue.Submit(default, fence, 7);
        Assert.Equal(7ul, fence.CompletedValue()); // done by the time Submit returns

        // The full form signals too, and its waits are moot because nothing runs later.
        queue.Submit(default, default, default, fence, 9);
        Assert.Equal(9ul, fence.CompletedValue());

        queue.WaitIdle();
        device.DestroyFence(ref fence);
    }

    /// The pool owns its encoder: every request hands back the same one, and destroying releases
    /// the caller's handle without freeing it.
    [Fact]
    public void ThePoolOwnsItsEncoder()
    {
        using NullHost host = new NullHost();
        IDevice device = host.Device;

        Assert.True(device.CreateCommandPool(QueueType.Graphics)
            .TryGetValue(out ICommandPool? pool));
        Assert.True(pool.CreateEncoder().TryGetValue(out ICommandEncoder? first));
        Assert.True(pool.CreateEncoder().TryGetValue(out ICommandEncoder? second));
        Assert.Same(second, first); // a stub keeps no per encoder state to separate

        pool.DestroyEncoder(ref first);
        Assert.Null(first); // the caller's handle is released

        // The pool is still usable afterwards, which it would not be had it been freed.
        Assert.True(pool.CreateEncoder().TryGetValue(out ICommandEncoder? third));
        Assert.Same(second, third);

        pool.Reset();
        device.DestroyCommandPool(ref pool);
        Assert.Null(pool);
    }

    /// A whole recording pass: begin, record into both pass kinds and a bundle, finish, and
    /// submit. Nothing is checked beyond it running, which is the point of a null backend.
    [Fact]
    public void AFullRecordingWalkRunsThrough()
    {
        using NullHost host = new NullHost();
        IDevice device = host.Device;

        Assert.True(device.CreateCommandPool(QueueType.Graphics)
            .TryGetValue(out ICommandPool? pool));
        Assert.True(pool.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));

        IRenderPassEncoder renderPass = encoder.BeginRenderPass(new RenderPassDesc());
        Assert.NotNull(renderPass);
        renderPass.SetViewport(0, 0, 64, 64);
        renderPass.SetScissor(0, 0, 64, 64);
        renderPass.Draw(3);
        renderPass.End();

        IComputePassEncoder computePass = encoder.BeginComputePass();
        Assert.NotNull(computePass);
        computePass.Dispatch(1);
        computePass.ComputeBarrier();
        computePass.End();

        IRenderBundleEncoder? bundleEncoder =
            encoder.CreateRenderBundleEncoder(new RenderBundleDesc());
        Assert.NotNull(bundleEncoder);
        bundleEncoder.Draw(3);
        IRenderBundle bundle = bundleEncoder.Finish();
        Assert.NotNull(bundle); // the bundle belongs to the pool, not to us

        // The pool's own bundle encoder is the encoder's, since both come from one pool.
        Assert.Same(bundleEncoder, pool.CreateRenderBundleEncoder(new RenderBundleDesc()));

        encoder.BeginDebugLabel("frame", 0.0f, 0.0f, 0.0f, 1.0f);
        encoder.EndDebugLabel();

        ICommandBuffer commandBuffer = encoder.Finish();
        Assert.NotNull(commandBuffer);

        ICommandBuffer[] buffers = [commandBuffer];
        device.GetQueue(QueueType.Graphics).Submit(buffers);

        device.DestroyCommandPool(ref pool);
    }

    /// The transfer batch belongs to the QUEUE, and its async submit signals at once so a caller
    /// waiting on an upload is not left hanging.
    [Fact]
    public void TheTransferBatchBelongsToTheQueueAndCompletesAtOnce()
    {
        using NullHost host = new NullHost();
        IDevice device = host.Device;
        IQueue queue = device.GetQueue(QueueType.Transfer);

        Assert.True(queue.CreateTransferBatch().TryGetValue(out ITransferBatch? batch));
        Assert.True(queue.CreateTransferBatch().TryGetValue(out ITransferBatch? same));
        Assert.Same(same, batch); // the queue owns one

        Assert.True(device.CreateBuffer(new BufferDesc
        {
            Label = "NullFrameTests.TheTransferBatchBelongsToTheQueueAndCompletesAtOnce",
        }).TryGetValue(out BufferHandle buffer));

        byte[] bytes = [1, 2, 3, 4];
        batch.WriteBuffer(buffer, 0, bytes);
        Assert.True(batch.Submit().IsOk);

        Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));
        Assert.True(batch.SubmitAsync(fence, 4).IsOk);
        Assert.Equal(4ul, fence.CompletedValue()); // the upload is already done

        batch.Reset();
        queue.DestroyTransferBatch(ref batch);
        Assert.Null(batch); // only the caller's handle went

        device.DestroyFence(ref fence);
        device.DestroyBuffer(ref buffer);
    }

    /// The extension seams are reachable by CASTING, and the null backend implements both so a
    /// mesh shader or ray tracing path can be exercised where no hardware does it.
    [Fact]
    public void TheExtensionSeamsAreReachableByCasting()
    {
        using NullHost host = new NullHost();
        IDevice device = host.Device;

        Assert.True(device.CreateCommandPool(QueueType.Graphics)
            .TryGetValue(out ICommandPool? pool));
        Assert.True(pool.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));

        IRayTracingEncoderExt? rayTracing = encoder as IRayTracingEncoderExt;
        Assert.NotNull(rayTracing); // the null encoder offers ray tracing
        rayTracing.TraceRays(BufferHandle.Invalid, 0, 0, BufferHandle.Invalid, 0, 0,
            BufferHandle.Invalid, 0, 0, 8, 8, 1);

        IRenderPassEncoder renderPass = encoder.BeginRenderPass(new RenderPassDesc());
        IMeshShaderPassExt? meshShaders = renderPass as IMeshShaderPassExt;
        Assert.NotNull(meshShaders); // and the pass encoder offers mesh shaders
        meshShaders.DrawMeshTasks(1);
        renderPass.End();

        // And the device creates the matching objects rather than refusing, unlike the interface
        // defaults.
        Assert.True(device.CreateMeshPipeline(new MeshPipelineDesc())
            .TryGetValue(out MeshPipelineHandle meshPipeline));
        device.DestroyMeshPipeline(ref meshPipeline);

        AccelStructDesc accelDesc = new AccelStructDesc
        {
            Type = AccelStructType.TopLevel,
        };

        Assert.True(device.CreateAccelStruct(accelDesc)
            .TryGetValue(out AccelStructHandle accelStruct));
        Assert.True(accelStruct.IsValid);

        // And addresses nothing, having no memory.
        Assert.Equal(0ul, device.DeviceAddress(accelStruct));
        device.DestroyAccelStruct(ref accelStruct);

        Assert.True(device.CreateRayTracingPipeline(new RayTracingPipelineDesc())
            .TryGetValue(out RayTracingPipelineHandle rtPipeline));
        byte[] handles = new byte[64];
        Assert.True(device.GetShaderGroupHandles(rtPipeline, 0, 2, handles).IsOk);
        Assert.Equal(0, handles[0]); // zeroed, addressing nothing
        Assert.True(device.ShaderGroupHandleSize > 0); // the sizing arithmetic still works
        device.DestroyRayTracingPipeline(ref rtPipeline);

        pool.DestroyEncoder(ref encoder);
        device.DestroyCommandPool(ref pool);
    }
}
