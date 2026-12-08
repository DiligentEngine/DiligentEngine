using System;
using Diligent.Core;
using Xunit;

namespace Diligent.RHI.DX12.Tests;

/// Resource state tracking and the barrier coalescing over it.
///
/// This is the most DX12 specific thing in the backend and the easiest to get silently wrong.
/// D3D12 requires a transition's BEFORE state to match reality exactly, applies every barrier
/// in one call SIMULTANEOUSLY, and has no Vulkan style layout to fall back on. The production
/// comments make four claims, and these are the cases for them:
///
/// - a texture is tracked as ONE state until part of it moves alone, and the two modes are not
///   interchangeable;
/// - several barriers for one texture in a batch fold into a single A to C;
/// - A to B to A cancels out and emits nothing;
/// - a whole resource transition out of per subresource mode reads each real state.
///
/// Everything is checked through the DEBUG LAYER, which is what turns a wrong before state from
/// undefined behaviour into a report: the device is created WITH VALIDATION, which drains its
/// messages into the global logger on WaitIdle, and DebugLayerWatch fails the case if anything
/// came out. Without that these cases would only be saying "it did not crash", which a wrong
/// before state usually does not.
public sealed unsafe class BarrierTests
{
    /// A fresh texture is uniform, and the single state is the truth.
    [Fact]
    public void AFreshTextureIsTrackedAsOneState()
    {
        DxBackend backend = new DxBackend();
        IDevice? device = DxTestDevice.TryCreate(backend, true);
        if (device == null)
        {
            Assert.Skip("no usable Direct3D 12 adapter on this machine");
            return;
        }

        try
        {
            TextureDesc desc = new TextureDesc
            {
                Format = TextureFormat.RGBA8Unorm,
                Width = 16,
                Height = 16,
                MipLevelCount = 3,
                Usage = TextureUsage.Sampled | TextureUsage.CopyDst | TextureUsage.CopySrc,
            };

            Assert.True(device.CreateTexture(desc).TryGetValue(out TextureHandle handle));
            DxTexture? tex = DxTables.LookUp(((DxDevice)device).Tables, handle);
            Assert.NotNull(tex);

            Assert.True(tex!.HasUniformState, "a fresh texture is in one state");

            // Three mips and one layer, which is the grid the state accessors index by.
            Assert.Equal(1u, tex.StateLayerCount);
            Assert.Equal(tex.CurrentState, tex.GetSubresourceState(0, 0));
            Assert.Equal(tex.CurrentState, tex.GetSubresourceState(2, 0));

            device.DestroyTexture(ref handle);
            device.Destroy();
        }
        finally
        {
            backend.Destroy();
        }
    }

    /// Moving ONE mip promotes the tracker to per subresource mode, where the single state is a
    /// leftover; moving them all back collapses it to uniform again.
    [Fact]
    public void MovingOneMipPromotesAndMovingAllCollapses()
    {
        DxBackend backend = new DxBackend();
        IDevice? device = DxTestDevice.TryCreate(backend, true);
        if (device == null)
        {
            Assert.Skip("no usable Direct3D 12 adapter on this machine");
            return;
        }

        try
        {
            TextureDesc desc = new TextureDesc
            {
                Format = TextureFormat.RGBA8Unorm,
                Width = 16,
                Height = 16,
                MipLevelCount = 3,
                Usage = TextureUsage.Sampled | TextureUsage.CopyDst | TextureUsage.CopySrc,
            };

            Assert.True(device.CreateTexture(desc).TryGetValue(out TextureHandle handle));
            DxTexture? tex = DxTables.LookUp(((DxDevice)device).Tables, handle);
            Assert.NotNull(tex);

            Assert.True(device.CreateCommandPool(QueueType.Graphics).TryGetValue(
                out ICommandPool? pool));
            Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));

            // Mip one alone, which no single state can describe alongside the others.
            BarrierGroup oneMip = new BarrierGroup
            {
                TextureBarriers = new TextureBarrier[]
                {
                    new TextureBarrier
                    {
                        Texture = handle,
                        NewState = ResourceState.ShaderRead,
                        BaseMipLevel = 1,
                        MipLevelCount = 1,
                        BaseArrayLayer = 0,
                        ArrayLayerCount = 1,
                    },
                },
            };

            encoder!.Barrier(oneMip);
            Assert.False(tex!.HasUniformState,
                "one mip moved alone, so one state cannot describe the texture");

            // Mip one differs from its neighbours, which is the whole point of the mode.
            Assert.NotEqual(tex.GetSubresourceState(1, 0), tex.GetSubresourceState(0, 0));
            Assert.Equal(tex.GetSubresourceState(0, 0), tex.GetSubresourceState(2, 0));

            // And all of it back to one state collapses the tracker.
            BarrierGroup whole = new BarrierGroup
            {
                TextureBarriers = new TextureBarrier[]
                {
                    new TextureBarrier
                    {
                        Texture = handle,
                        NewState = ResourceState.CopySrc,
                    },
                },
            };

            encoder.Barrier(whole);
            Assert.True(tex.HasUniformState,
                "every subresource is in one state again, so uniform is the truth");

            _ = encoder.Finish();
            pool.Reset();

            device.DestroyCommandPool(ref pool);
            device.DestroyTexture(ref handle);
            device.Destroy();
        }
        finally
        {
            backend.Destroy();
        }
    }

    /// TWO barriers for one texture in ONE batch fold into a single A to C.
    ///
    /// This is the render graph's shape: a pass declaring both ReadDepth and ReadTexture on the
    /// same depth target produces DEPTH_WRITE to DEPTH_READ and DEPTH_READ to SHADER_READ in
    /// one group. D3D12 applies both simultaneously, so the second one's before state would not
    /// match reality, and the debug layer rejects the batch.
    [Fact]
    public void TwoBarriersForOneTextureInABatchFoldIntoOne()
    {
        using DebugLayerWatch watch = new DebugLayerWatch();
        DxBackend backend = new DxBackend();
        IDevice? device = DxTestDevice.TryCreate(backend, true);
        if (device == null)
        {
            Assert.Skip("no usable Direct3D 12 adapter on this machine");
            return;
        }

        try
        {
            TextureDesc depthDesc =
                TextureDesc.DepthBuffer(TextureFormat.Depth32Float, 16, 16);
            depthDesc.Usage = TextureUsage.DepthStencil | TextureUsage.Sampled;
            Assert.True(device.CreateTexture(depthDesc).TryGetValue(
                out TextureHandle depth));

            DxTexture? tex = DxTables.LookUp(((DxDevice)device).Tables, depth);
            Assert.NotNull(tex);

            Assert.True(device.CreateCommandPool(QueueType.Graphics).TryGetValue(
                out ICommandPool? pool));
            Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));

            // Both in ONE group, which is what makes the fold necessary.
            BarrierGroup group = new BarrierGroup
            {
                TextureBarriers = new TextureBarrier[]
                {
                    new TextureBarrier
                    {
                        Texture = depth,
                        NewState = ResourceState.DepthStencilRead,
                    },
                    new TextureBarrier
                    {
                        Texture = depth,
                        NewState = ResourceState.ShaderRead,
                    },
                },
            };

            encoder!.Barrier(group);

            // The tracker ends on the LAST state asked for, not the first.
            Assert.True(tex!.HasUniformState);
            D3D12ResourceStateIs(tex, ResourceState.ShaderRead, TextureFormat.Depth32Float);

            // Submitting is what makes the debug layer judge the batch: a mismatched before
            // state is reported there rather than at record time.
            ICommandBuffer[] submitted = [encoder.Finish()];
            Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));
            device.GetQueue(QueueType.Graphics, 0).Submit(submitted, fence, 1);
            Assert.True(fence!.Wait(1, ulong.MaxValue));

            device.WaitIdle();
            Assert.False(device.IsLost());
            watch.AssertQuiet("the folded batch was legal");

            device.DestroyFence(ref fence);
            device.DestroyCommandPool(ref pool);
            device.DestroyTexture(ref depth);
            device.Destroy();
        }
        finally
        {
            backend.Destroy();
        }
    }

    /// A to B to A in one batch cancels out, so nothing is emitted: a barrier whose before and
    /// after match is not merely wasteful, D3D12 rejects it.
    [Fact]
    public void AToBToAInOneBatchEmitsNothing()
    {
        using DebugLayerWatch watch = new DebugLayerWatch();
        DxBackend backend = new DxBackend();
        IDevice? device = DxTestDevice.TryCreate(backend, true);
        if (device == null)
        {
            Assert.Skip("no usable Direct3D 12 adapter on this machine");
            return;
        }

        try
        {
            TextureDesc desc =
                TextureDesc.RenderTarget(TextureFormat.RGBA8Unorm, 16, 16);
            desc.Usage = TextureUsage.RenderTarget | TextureUsage.Sampled
                | TextureUsage.CopySrc;
            Assert.True(device.CreateTexture(desc).TryGetValue(out TextureHandle handle));

            DxTexture? tex = DxTables.LookUp(((DxDevice)device).Tables, handle);
            Assert.NotNull(tex);

            // Where it starts: a render target is created in RENDER_TARGET.
            D3D12ResourceStateIs(tex!, ResourceState.RenderTarget, TextureFormat.RGBA8Unorm);

            Assert.True(device.CreateCommandPool(QueueType.Graphics).TryGetValue(
                out ICommandPool? pool));
            Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));

            BarnDoor(encoder!, handle);

            // Back where it started, and the batch carried no barrier at all.
            Assert.True(tex!.HasUniformState);
            D3D12ResourceStateIs(tex, ResourceState.RenderTarget, TextureFormat.RGBA8Unorm);

            ICommandBuffer[] submitted = [encoder!.Finish()];
            Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));
            device.GetQueue(QueueType.Graphics, 0).Submit(submitted, fence, 1);
            Assert.True(fence!.Wait(1, ulong.MaxValue));

            device.WaitIdle();
            Assert.False(device.IsLost());
            watch.AssertQuiet("a cancelled transition emitted nothing to be rejected");

            device.DestroyFence(ref fence);
            device.DestroyCommandPool(ref pool);
            device.DestroyTexture(ref handle);
            device.Destroy();
        }
        finally
        {
            backend.Destroy();
        }

        static void BarnDoor(ICommandEncoder encoder, TextureHandle handle)
        {
            BarrierGroup group = new BarrierGroup
            {
                TextureBarriers = new TextureBarrier[]
                {
                    new TextureBarrier
                    {
                        Texture = handle,
                        NewState = ResourceState.ShaderRead,
                    },
                    new TextureBarrier
                    {
                        Texture = handle,
                        NewState = ResourceState.RenderTarget,
                    },
                },
            };

            encoder.Barrier(group);
        }
    }

    /// A buffer's before state comes from the TRACKER, not from what the caller believes: the
    /// RHI's barrier carries an OldState, and a before state that is not the real one is a
    /// D3D12 error.
    [Fact]
    public void ABuffersBeforeStateComesFromTheTrackerNotTheCaller()
    {
        using DebugLayerWatch watch = new DebugLayerWatch();
        DxBackend backend = new DxBackend();
        IDevice? device = DxTestDevice.TryCreate(backend, true);
        if (device == null)
        {
            Assert.Skip("no usable Direct3D 12 adapter on this machine");
            return;
        }

        try
        {
            BufferDesc desc = new BufferDesc
            {
                Size = 256,
                Usage = BufferUsage.Storage | BufferUsage.CopySrc | BufferUsage.CopyDst,
                Memory = MemoryLocation.GpuOnly,
            };

            Assert.True(device.CreateBuffer(desc).TryGetValue(out BufferHandle handle));
            DxBuffer? buf = DxTables.LookUp(((DxDevice)device).Tables, handle);
            Assert.NotNull(buf);

            Assert.True(device.CreateCommandPool(QueueType.Graphics).TryGetValue(
                out ICommandPool? pool));
            Assert.True(pool!.CreateEncoder().TryGetValue(out ICommandEncoder? encoder));

            // The OldState here is DELIBERATELY WRONG: the buffer was created in COMMON, and
            // the encoder must use what it tracks rather than this.
            BarrierGroup group = new BarrierGroup
            {
                BufferBarriers = new BufferBarrier[]
                {
                    new BufferBarrier
                    {
                        Buffer = handle,
                        OldState = ResourceState.IndirectArgument,
                        NewState = ResourceState.ShaderWrite,
                    },
                },
            };

            encoder!.Barrier(group);

            ICommandBuffer[] submitted = [encoder.Finish()];
            Assert.True(device.CreateFence(0).TryGetValue(out IFence? fence));
            device.GetQueue(QueueType.Graphics, 0).Submit(submitted, fence, 1);
            Assert.True(fence!.Wait(1, ulong.MaxValue));

            device.WaitIdle();
            Assert.False(device.IsLost());
            watch.AssertQuiet("the tracked before state was used, so the barrier was legal");

            device.DestroyFence(ref fence);
            device.DestroyCommandPool(ref pool);
            device.DestroyBuffer(ref handle);
            device.Destroy();
        }
        finally
        {
            backend.Destroy();
        }
    }

    /// A UAV write state is UNORDERED_ACCESS ALONE, never mixed with read states: D3D12 refuses
    /// a write state combined with reads, and a UAV reads anyway.
    [Fact]
    public void AReadWriteStorageStateIsUnorderedAccessAlone()
    {
        // No device needed: this is the state mapping itself.
        ResourceState readWrite = ResourceState.ShaderRead | ResourceState.ShaderWrite;
        Windows.Win32.Graphics.Direct3D12.D3D12_RESOURCE_STATES mapped =
            DxCommandEncoder.ToResourceStates(readWrite);

        Assert.Equal(
            Windows.Win32.Graphics.Direct3D12.D3D12_RESOURCE_STATES
                .D3D12_RESOURCE_STATE_UNORDERED_ACCESS, mapped);

        // Read alone DOES carry both shader resource states.
        Windows.Win32.Graphics.Direct3D12.D3D12_RESOURCE_STATES readOnly =
            DxCommandEncoder.ToResourceStates(ResourceState.ShaderRead);
        Assert.True(readOnly.HasFlag(
            Windows.Win32.Graphics.Direct3D12.D3D12_RESOURCE_STATES
                .D3D12_RESOURCE_STATE_PIXEL_SHADER_RESOURCE));
        Assert.True(readOnly.HasFlag(
            Windows.Win32.Graphics.Direct3D12.D3D12_RESOURCE_STATES
                .D3D12_RESOURCE_STATE_NON_PIXEL_SHADER_RESOURCE));

        // And a DEPTH format read goes to DEPTH_READ instead, which is what the format
        // parameter exists for.
        Windows.Win32.Graphics.Direct3D12.D3D12_RESOURCE_STATES depthRead =
            DxCommandEncoder.ToResourceStates(ResourceState.ShaderRead,
                TextureFormat.Depth32Float);
        Assert.True(depthRead.HasFlag(
            Windows.Win32.Graphics.Direct3D12.D3D12_RESOURCE_STATES
                .D3D12_RESOURCE_STATE_DEPTH_READ));
        Assert.False(depthRead.HasFlag(
            Windows.Win32.Graphics.Direct3D12.D3D12_RESOURCE_STATES
                .D3D12_RESOURCE_STATE_PIXEL_SHADER_RESOURCE));

        // Undefined is COMMON, which is what a resource rests in.
        Assert.Equal(
            Windows.Win32.Graphics.Direct3D12.D3D12_RESOURCE_STATES
                .D3D12_RESOURCE_STATE_COMMON,
            DxCommandEncoder.ToResourceStates(ResourceState.Undefined));
    }

    /// The texture's tracked state equals what `state` maps to for `format`.
    private static void D3D12ResourceStateIs(DxTexture tex, ResourceState state,
        TextureFormat format) =>
        Assert.Equal(DxCommandEncoder.ToResourceStates(state, format), tex.CurrentState);
}
