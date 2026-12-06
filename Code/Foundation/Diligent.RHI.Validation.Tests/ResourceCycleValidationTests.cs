using System;
using Diligent.Core;
using Diligent.RHI.Null;
using Xunit;

namespace Diligent.RHI.Validation.Tests;

/// The rules over things with a CYCLE: fences, swap chains, submissions and uploads. These are
/// the ones a backend punishes with a hang rather than an error.
[Collection("Validation")]
public class ResourceCycleValidationTests
{
    private static readonly byte[] Payload = [1, 2, 3, 4];

    /// A timeline only goes up. Signalling a value already passed strands waiters that were
    /// counting on the increase.
    [Fact]
    public void AFenceSignalMustIncrease()
    {
        using ValidationFixture fixture = new ValidationFixture();
        IDevice device = fixture.RequireDevice();
        Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));
        _ = fixture.Own(fence);
        IQueue queue = device.GetQueue(QueueType.Graphics);
        fixture.Messages.Clear();

        queue.Submit(default, fence, 10);
        Assert.True(fixture.Messages.Count == 0, "the first signal is fine");

        queue.Submit(default, fence, 20);
        Assert.True(fixture.Messages.Count == 0, "and so is an increase");

        queue.Submit(default, fence, 15);
        Assert.True(fixture.Messages.HasWarning("not monotonically increasing"));
    }

    /// Waiting for a value nothing will signal is a deadlock, and an off by one in a frame index
    /// is the usual way to write one.
    [Fact]
    public void WaitingBeyondWhatWasSignalledIsFlagged()
    {
        using ValidationFixture fixture = new ValidationFixture();
        IDevice device = fixture.RequireDevice();
        Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));
        _ = fixture.Own(fence);
        IQueue queue = device.GetQueue(QueueType.Graphics);
        queue.Submit(default, fence, 5);
        fixture.Messages.Clear();

        _ = fence.Wait(5);
        Assert.True(fixture.Messages.Count == 0, "waiting for what was signalled is fine");

        _ = fence.Wait(9);
        Assert.True(fixture.Messages.HasWarning("highest signalled is 5"));
    }

    [Fact]
    public void SubmissionArgumentsAreChecked()
    {
        using ValidationFixture fixture = new ValidationFixture();
        IDevice device = fixture.RequireDevice();
        IQueue queue = device.GetQueue(QueueType.Graphics);
        Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));
        _ = fixture.Own(fence);
        fixture.Messages.Clear();

        // A null command buffer is almost always a Finish that was never called.
        ICommandBuffer[] buffers = new ICommandBuffer[1];
        queue.Submit(buffers);
        Assert.True(fixture.Messages.HasError("commandBuffer[0] is null"));

        fixture.Messages.Clear();
        queue.Submit(default, null!, 1);
        Assert.True(fixture.Messages.HasError("signalFence is null"));

        // BOTH fenced overloads, not just the shorter one: the fence is what the caller waits on,
        // so a submit that cannot signal is a submit nobody can order against.
        fixture.Messages.Clear();
        queue.Submit(default, default, default, null!, 1);
        Assert.True(fixture.Messages.HasError("signalFence is null"));

        // The wait spans are POSITIONAL, so a length mismatch pairs a fence with the wrong value
        // or reads past the end.
        fixture.Messages.Clear();
        IFence[] fences = [fence, fence];
        ulong[] values = [1];
        queue.Submit(default, fences, values, fence, 1);
        Assert.True(fixture.Messages.HasError("counts do not match"));
    }

    /// Present forwards the queue the wrapper WRAPS, not the wrapper.
    ///
    /// A real backend casts the queue to its own type, so a forwarded wrapper fails that cast and
    /// presentation silently does nothing; the next acquire then blocks forever on an image that
    /// was never released. The Null backend casts nothing, which is why it records what it was
    /// given instead.
    [Fact]
    public void PresentForwardsTheUnwrappedQueue()
    {
        using ValidationFixture fixture = new ValidationFixture();
        IDevice device = fixture.RequireDevice();
        Assert.True(fixture.Backend.CreateSurface(1).TryGetValue(out ISurface? surface));

        SwapChainDesc desc = new SwapChainDesc();
        desc.Width = 64;
        desc.Height = 64;
        desc.BufferCount = 2;
        Assert.True(device.CreateSwapChain(surface, desc).TryGetValue(out ISwapChain? swapChain));

        IQueue queue = device.GetQueue(QueueType.Graphics);
        Assert.IsType<ValidatedQueue>(queue);

        _ = swapChain.AcquireNextImage();
        _ = swapChain.Present(queue);

        NullSwapChain? inner = ((ValidatedSwapChain)swapChain).Inner as NullSwapChain;
        Assert.NotNull(inner);
        Assert.NotNull(inner.LastPresentQueue);
        Assert.IsNotType<ValidatedQueue>(inner.LastPresentQueue);

        device.DestroySwapChain(ref swapChain);
    }

    /// The acquire and present semaphores were latched on the device and taken by the first
    /// fenced submit, whichever it was: a profiler's sync point or an offscreen pass took them,
    /// and the image was presented before its frame was drawn. The submit that renders the image
    /// now names it, and a present whose frame went through another submit is reported.
    [Fact]
    public void ASwapChainsFrameIsSubmittedWithSubmitFrame()
    {
        using ValidationFixture fixture = new ValidationFixture();
        IDevice device = fixture.RequireDevice();
        Assert.True(fixture.Backend.CreateSurface(1).TryGetValue(out ISurface? surface));

        SwapChainDesc desc = new SwapChainDesc();
        desc.Width = 64;
        desc.Height = 64;
        desc.BufferCount = 2;
        Assert.True(device.CreateSwapChain(surface, desc).TryGetValue(out ISwapChain? swapChain));
        Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));
        _ = fixture.Own(fence);
        IQueue queue = device.GetQueue(QueueType.Graphics);
        fixture.Messages.Clear();

        // The frame named: presented without a report.
        Assert.True(swapChain.AcquireNextImage().IsOk);
        queue.SubmitFrame(default, swapChain, fence, 1);
        Assert.True(swapChain.Present(queue).IsOk);
        Assert.Equal(0, fixture.Messages.Count);

        // A plain fenced submit does not take the image's sync: its present is reported.
        Assert.True(swapChain.AcquireNextImage().IsOk);
        queue.Submit(default, fence, 2);
        _ = swapChain.Present(queue);
        Assert.True(fixture.Messages.HasError("not submitted with Queue.SubmitFrame"));

        // A frame for a swap chain with no image acquired is reported.
        fixture.Messages.Clear();
        queue.SubmitFrame(default, swapChain, fence, 3);
        Assert.True(fixture.Messages.HasError("no image acquired"));

        device.DestroySwapChain(ref swapChain);
    }

    /// The acquire, present and resize cycle has a strict order that backends enforce with a hang.
    [Fact]
    public void TheSwapChainCycleIsChecked()
    {
        using ValidationFixture fixture = new ValidationFixture();
        IDevice device = fixture.RequireDevice();
        Assert.True(fixture.Backend.CreateSurface(1).TryGetValue(out ISurface? surface));

        SwapChainDesc desc = new SwapChainDesc();
        desc.Width = 64;
        desc.Height = 64;
        desc.BufferCount = 2;
        Assert.True(device.CreateSwapChain(surface, desc).TryGetValue(out ISwapChain? swapChain));
        IQueue queue = device.GetQueue(QueueType.Graphics);
        fixture.Messages.Clear();

        // Presenting with nothing acquired presents whatever was there last.
        _ = swapChain.Present(queue);
        Assert.True(fixture.Messages.HasWarning("no image has been acquired"));

        fixture.Messages.Clear();
        _ = swapChain.AcquireNextImage();
        Assert.Equal(0, fixture.Messages.Count);

        // Acquiring twice exhausts the chain and blocks.
        _ = swapChain.AcquireNextImage();
        Assert.True(fixture.Messages.HasWarning("already acquired"));

        // Resizing frees the back buffers, so doing it while one is held is a use after free
        // rather than merely an odd frame: an error, and refused.
        fixture.Messages.Clear();
        Assert.True(swapChain.Resize(128, 128).IsError);
        Assert.True(fixture.Messages.HasError("cannot resize while an image is acquired"));

        // No frame was submitted: reported, and not the subject here.
        _ = swapChain.Present(queue);
        fixture.Messages.Clear();
        Assert.True(swapChain.Resize(128, 128).IsOk, "after presenting, it resizes");
        Assert.Equal(0, fixture.Messages.Count);

        fixture.Messages.Clear();
        Assert.True(swapChain.Resize(0, 100).IsError);
        Assert.True(fixture.Messages.HasError("dimensions are zero"));

        device.DestroySwapChain(ref swapChain);
    }

    [Fact]
    public void TransferBatchArgumentsAndLifetimeAreChecked()
    {
        using ValidationFixture fixture = new ValidationFixture();
        IDevice device = fixture.RequireDevice();
        IQueue queue = device.GetQueue(QueueType.Transfer);
        Assert.True(queue.CreateTransferBatch().TryGetValue(out ITransferBatch? batch));
        BufferHandle buffer = fixture.MakeBuffer();
        fixture.Messages.Clear();

        batch.WriteBuffer(BufferHandle.Invalid, 0, Payload);
        Assert.True(fixture.Messages.HasError("WriteBuffer: dst is null"));

        fixture.Messages.Clear();
        batch.WriteBuffer(buffer, 0, default);
        Assert.True(fixture.Messages.HasWarning("WriteBuffer: data is empty"));

        fixture.Messages.Clear();
        batch.WriteTexture(TextureHandle.Invalid, Payload, new TextureDataLayout(),
            new Extent3D(4, 4));
        Assert.True(fixture.Messages.HasError("WriteTexture: dst is null"));

        // A zero extent writes nothing, which is a size that was never filled in.
        fixture.Messages.Clear();
        TextureHandle texture = fixture.MakeTexture();
        batch.WriteTexture(texture, Payload, new TextureDataLayout(), new Extent3D(0, 4));
        Assert.True(fixture.Messages.HasError("extent has a zero dimension"));

        fixture.Messages.Clear();
        Assert.True(batch.Submit().IsOk);
        Assert.True(fixture.Messages.HasWarning("no writes were recorded"),
            "every write so far was rejected, so there is nothing to submit");

        // A real write, then a clean submit.
        fixture.Messages.Clear();
        batch.WriteBuffer(buffer, 0, Payload);
        Assert.True(batch.Submit().IsOk);
        Assert.Equal(0, fixture.Messages.Count);

        fixture.Messages.Clear();
        batch.WriteBuffer(buffer, 0, Payload);
        Assert.True(batch.SubmitAsync(null!, 1).IsError);
        Assert.True(fixture.Messages.HasError("SubmitAsync: fence is null"));

        // Using it after it is destroyed.
        fixture.Messages.Clear();
        batch.Destroy();
        batch.Destroy();
        Assert.True(fixture.Messages.HasWarning("Destroy: already destroyed"));

        fixture.Messages.Clear();
        batch.WriteBuffer(buffer, 0, Payload);
        Assert.True(fixture.Messages.HasError("the batch is already destroyed"));

        fixture.Messages.Clear();
        Assert.True(batch.Submit().IsError);
        Assert.True(fixture.Messages.HasError("the batch is already destroyed"));
    }

    /// An upload submitted through the batch still records against the fence's timeline, so the
    /// monotonic check holds across both paths.
    [Fact]
    public void AnAsyncUploadRecordsAgainstTheFenceTimeline()
    {
        using ValidationFixture fixture = new ValidationFixture();
        IDevice device = fixture.RequireDevice();
        IQueue queue = device.GetQueue(QueueType.Transfer);
        Assert.True(queue.CreateTransferBatch().TryGetValue(out ITransferBatch? batch));
        Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));
        _ = fixture.Own(fence);
        BufferHandle buffer = fixture.MakeBuffer();
        fixture.Messages.Clear();

        batch.WriteBuffer(buffer, 0, Payload);
        Assert.True(batch.SubmitAsync(fence, 10).IsOk);
        Assert.Equal(0, fixture.Messages.Count);

        batch.WriteBuffer(buffer, 0, Payload);
        Assert.True(batch.SubmitAsync(fence, 4).IsOk);
        Assert.True(fixture.Messages.HasWarning("not monotonically increasing"),
            "the batch and the queue share one timeline");
    }

    [Fact]
    public void ANullWindowHandleIsReported()
    {
        using ValidationFixture fixture = new ValidationFixture();
        fixture.Messages.Clear();

        _ = fixture.Backend.CreateSurface(0);
        Assert.True(fixture.Messages.HasError("windowHandle is null"));

        fixture.Messages.Clear();
        _ = fixture.Backend.CreateSurface(1);
        Assert.Equal(0, fixture.Messages.Count);
    }

    /// Wrapping nothing is itself the mistake, and returning null rather than a wrapper over null
    /// means the caller finds out at once.
    [Fact]
    public void WrappingANullBackendIsRefused()
    {
        using CapturedMessages capture = new CapturedMessages();
        Assert.Null(ValidationRhi.Wrap(null));
        Assert.True(capture.HasError("the inner backend is null"));
    }

    /// The layer hands back the SAME wrappers across calls, so a caller comparing objects between
    /// frames is not misled by a fresh wrapper each time.
    [Fact]
    public void WrappersAreStableAcrossCalls()
    {
        using ValidationFixture fixture = new ValidationFixture();
        IDevice device = fixture.RequireDevice();

        ReadOnlySpan<IAdapter> first = fixture.Backend.EnumerateAdapters();
        ReadOnlySpan<IAdapter> second = fixture.Backend.EnumerateAdapters();
        Assert.Same(first[0], second[0]);

        Assert.Same(device.GetQueue(QueueType.Graphics), device.GetQueue(QueueType.Graphics));
        Assert.NotSame(device.GetQueue(QueueType.Graphics), device.GetQueue(QueueType.Compute));
    }
}
