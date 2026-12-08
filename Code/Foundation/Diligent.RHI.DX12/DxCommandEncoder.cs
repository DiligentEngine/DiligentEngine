using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct3D12;

namespace Diligent.RHI.DX12;

/// Recording OUTSIDE a pass: barriers, copies, queries and acceleration structure builds, and
/// the entry point to the pass encoders.
///
/// The two pass encoders are held BY THE ENCODER and handed out by reference rather than
/// allocated per pass, because a frame opens many passes and each would otherwise cost an
/// allocation. That is why beginning a pass resets their tracking rather than constructing
/// them.
///
/// Split across three files, as the Beef's 1,046 line one is three subjects: this one is the
/// pass and copy surface, DxCommandEncoder.Blit.cs the fullscreen draw D3D12 has no blit for,
/// and DxCommandEncoder.RayTracing.cs the ray tracing extension.
internal sealed unsafe partial class DxCommandEncoder : ICommandEncoder, IRayTracingEncoderExt
{
    /// The most render targets D3D12 binds at once.
    private const int MaxRenderTargets = 8;

    /// NOT owned.
    private readonly DxDevice m_device;

    /// NOT owned, the pool made it.
    private readonly ID3D12GraphicsCommandList* m_cmdList;

    /// NOT owned, the pool owns this.
    private readonly DxCommandPool m_pool;

    /// NOT owned, the device's.
    private readonly DxGpuDescriptorHeap? m_gpuSrvHeap;

    private readonly DxGpuDescriptorHeap? m_gpuSamplerHeap;

    private readonly DxRenderPassEncoder m_rpe;

    private readonly DxComputePassEncoder m_cpe;

    private readonly DxRenderPassContext m_rpeCtx;

    /// NOT owned.
    private DxRayTracingPipeline? m_currentRtPipeline;

    private bool m_descriptorHeapsSet;

    public DxCommandEncoder(DxDevice device, ID3D12GraphicsCommandList* cmdList,
        DxCommandPool pool, DxRenderPassContext rpeCtx, DxComputePassContext cpeCtx)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(pool);

        m_device = device;
        m_cmdList = cmdList;
        m_pool = pool;
        m_gpuSrvHeap = rpeCtx.GpuSrvHeap;
        m_gpuSamplerHeap = rpeCtx.GpuSamplerHeap;
        m_rpeCtx = rpeCtx;

        m_rpe = new DxRenderPassEncoder(rpeCtx);
        m_cpe = new DxComputePassEncoder(cpeCtx);
    }

    /// Begun by the pool at CreateEncoder; handed to the command buffer at Finish.
    public ulong Recording { get; set; }

    public ID3D12GraphicsCommandList* CmdList => m_cmdList;

    public DxDevice OwnerDevice => m_device;

    public DxDescriptorStaging SrvStaging => m_pool.SrvStaging;

    public IRenderPassEncoder BeginRenderPass(RenderPassDesc desc)
    {
        m_rpeCtx.Counters?.RenderPass();
        EnsureDescriptorHeaps();

        DxQuerySet? beginSet = DxTables.LookUp(m_device.Tables, desc.TimestampQuerySet);
        if (beginSet != null)
        {
            m_cmdList->EndQuery(beginSet.Handle,
                D3D12_QUERY_TYPE.D3D12_QUERY_TYPE_TIMESTAMP, desc.BeginTimestampIndex);
        }

        // The render target views are packed CONTIGUOUSLY, skipping any null view, and cleared
        // in the same pass so the handles stay aligned with the count. Writing at the loop
        // index while counting separately would, on a null gap, leave a null handle inside the
        // count handed to OMSetRenderTargets.
        D3D12_CPU_DESCRIPTOR_HANDLE* rtvHandles =
            stackalloc D3D12_CPU_DESCRIPTOR_HANDLE[MaxRenderTargets];
        uint rtvCount = 0;

        // Hoisted out of the loop: a stackalloc inside one grows the frame per iteration.
        float* clearColor = stackalloc float[4];

        foreach (ColorAttachment att in desc.ColorAttachments.AsSpan())
        {
            if (rtvCount >= MaxRenderTargets)
            {
                break;
            }

            DxTextureView? dxView = DxTables.LookUp(m_device.Tables, att.View);
            if (dxView == null)
            {
                continue;
            }

            D3D12_CPU_DESCRIPTOR_HANDLE rtv = dxView.GetRtv();
            if (rtv.ptr == 0)
            {
                // Its heap had no room: drawn into as a missing view is.
                continue;
            }

            rtvHandles[rtvCount] = rtv;
            rtvCount++;

            if (att.LoadOp == LoadOp.Clear)
            {
                clearColor[0] = att.ClearValue.R;
                clearColor[1] = att.ClearValue.G;
                clearColor[2] = att.ClearValue.B;
                clearColor[3] = att.ClearValue.A;
                m_cmdList->ClearRenderTargetView(rtv, clearColor, 0, null);
            }
        }

        D3D12_CPU_DESCRIPTOR_HANDLE dsvStorage = default;
        D3D12_CPU_DESCRIPTOR_HANDLE* dsvPtr = null;
        if (desc.DepthStencilAttachment.HasValue)
        {
            DxTextureView? dxView = DxTables.LookUp(m_device.Tables,
                desc.DepthStencilAttachment.Value.View);
            if (dxView != null)
            {
                dsvStorage = dxView.GetDsv();

                // No room: no depth.
                dsvPtr = (dsvStorage.ptr != 0) ? &dsvStorage : null;
            }
        }

        m_cmdList->OMSetRenderTargets(rtvCount, rtvHandles, false, dsvPtr);

        if (desc.DepthStencilAttachment.HasValue && (dsvPtr != null))
        {
            DepthStencilAttachment dsAttach = desc.DepthStencilAttachment.Value;
            D3D12_CLEAR_FLAGS clearFlags = default;
            bool needsClear = false;

            if (dsAttach.DepthLoadOp == LoadOp.Clear)
            {
                clearFlags |= D3D12_CLEAR_FLAGS.D3D12_CLEAR_FLAG_DEPTH;
                needsClear = true;
            }

            if (dsAttach.StencilLoadOp == LoadOp.Clear)
            {
                clearFlags |= D3D12_CLEAR_FLAGS.D3D12_CLEAR_FLAG_STENCIL;
                needsClear = true;
            }

            if (needsClear)
            {
                m_cmdList->ClearDepthStencilView(*dsvPtr, clearFlags,
                    dsAttach.DepthClearValue, (byte)dsAttach.StencilClearValue, 0, null);
            }
        }

        m_rpe.Begin(desc);
        return m_rpe;
    }

    public IComputePassEncoder BeginComputePass(string? label = null)
    {
        m_rpeCtx.Counters?.ComputePass();
        EnsureDescriptorHeaps();
        m_cpe.Begin();
        return m_cpe;
    }

    public IRenderBundleEncoder? CreateRenderBundleEncoder(RenderBundleDesc desc) =>

        // Bundles are POOL scoped, owned by the pool and freed on its Reset, and creating one
        // needs no open list. The executing list's descriptor heaps are set by BeginRenderPass
        // before any ExecuteBundles.
        m_pool.CreateRenderBundleEncoder(desc);

    public void WriteTimestamp(QuerySetHandle querySet, uint index)
    {
        DxQuerySet? qs = DxTables.LookUp(m_device.Tables, querySet);
        if (qs != null)
        {
            m_cmdList->EndQuery(qs.Handle,
                D3D12_QUERY_TYPE.D3D12_QUERY_TYPE_TIMESTAMP, index);
        }
    }

    public void BeginPipelineStatisticsQuery(QuerySetHandle querySet, uint index)
    {
        DxQuerySet? qs = DxTables.LookUp(m_device.Tables, querySet);
        if (qs != null)
        {
            m_cmdList->BeginQuery(qs.Handle,
                D3D12_QUERY_TYPE.D3D12_QUERY_TYPE_PIPELINE_STATISTICS, index);
        }
    }

    public void EndPipelineStatisticsQuery(QuerySetHandle querySet, uint index)
    {
        DxQuerySet? qs = DxTables.LookUp(m_device.Tables, querySet);
        if (qs != null)
        {
            m_cmdList->EndQuery(qs.Handle,
                D3D12_QUERY_TYPE.D3D12_QUERY_TYPE_PIPELINE_STATISTICS, index);
        }
    }

    public void ResetQuerySet(QuerySetHandle querySet, uint first, uint count)
    {
        // D3D12 needs no explicit reset: a query is reset implicitly when it is written.
    }

    public void ResolveQuerySet(QuerySetHandle querySet, uint first, uint count,
        BufferHandle dst, ulong dstOffset)
    {
        DxQuerySet? qs = DxTables.LookUp(m_device.Tables, querySet);
        DxBuffer? dxDst = DxTables.LookUp(m_device.Tables, dst);
        if ((qs == null) || (dxDst == null))
        {
            return;
        }

        m_cmdList->ResolveQueryData(qs.Handle, DxQuerySet.ToDxQueryType(qs.Type), first, count,
            dxDst.Handle, dstOffset);
    }

    // PIX events would go here. Without the PIX runtime there is nothing to emit, and the
    // Vulkan backend's labels are equally absent without the debug utils extension.
    public void BeginDebugLabel(string? label, float r = 0, float g = 0, float b = 0,
        float a = 1)
    {
    }

    public void EndDebugLabel()
    {
    }

    public void InsertDebugLabel(string? label, float r = 0, float g = 0, float b = 0,
        float a = 1)
    {
    }

    public ICommandBuffer Finish()
    {
        _ = m_cmdList->Close();

        // The list is closed, so the pool may Reset safely.
        m_pool.MarkEncoderFinished();

        // The buffer is handed to the POOL to own, which frees it on Reset behind the fence.
        DxCommandBuffer cb = new DxCommandBuffer(m_cmdList)
        {
            Recording = Recording,
        };

        Recording = 0;
        m_pool.TrackCommandBuffer(cb);
        return cb;
    }

    public void Barrier(BarrierGroup group)
    {
        ReadOnlySpan<BufferBarrier> bufferBarriers = group.BufferBarriers;
        ReadOnlySpan<TextureBarrier> textureBarriers = group.TextureBarriers;
        ReadOnlySpan<MemoryBarrier> memoryBarriers = group.MemoryBarriers;

        int total = bufferBarriers.Length + textureBarriers.Length + memoryBarriers.Length;
        if (total == 0)
        {
            return;
        }

        List<D3D12_RESOURCE_BARRIER> dxBarriers = new List<D3D12_RESOURCE_BARRIER>(total);

        foreach (BufferBarrier bb in bufferBarriers)
        {
            DxBuffer? dxBuf = DxTables.LookUp(m_device.Tables, bb.Buffer);
            if (dxBuf == null)
            {
                continue;
            }

            // The state the buffer is in, as tracked: the caller's OldState is what it
            // believes, and a before-state that is not the real one is a D3D12 error (a debug
            // layer stop, undefined on a release driver).
            D3D12_RESOURCE_STATES oldState = dxBuf.CurrentState;
            D3D12_RESOURCE_STATES newState = ToResourceStates(bb.NewState);
            if (oldState == newState)
            {
                continue;
            }

            D3D12_RESOURCE_BARRIER b = default;
            b.Type = D3D12_RESOURCE_BARRIER_TYPE.D3D12_RESOURCE_BARRIER_TYPE_TRANSITION;
            b.Flags = D3D12_RESOURCE_BARRIER_FLAGS.D3D12_RESOURCE_BARRIER_FLAG_NONE;
            b.Anonymous.Transition.pResource = dxBuf.Handle;
            b.Anonymous.Transition.StateBefore = oldState;
            b.Anonymous.Transition.StateAfter = newState;
            b.Anonymous.Transition.Subresource =
                PInvoke.D3D12_RESOURCE_BARRIER_ALL_SUBRESOURCES;
            dxBuf.SetState(newState);
            dxBarriers.Add(b);
        }

        // Texture barriers are COALESCED per resource and subresource before being emitted.
        // The solver can produce several for one texture in a single batch: ParticlePass
        // declares both ReadDepth and ReadTexture on SceneDepth, giving DEPTH_WRITE to
        // DEPTH_READ and then DEPTH_READ to SHADER_READ. D3D12 applies every barrier in one
        // call SIMULTANEOUSLY, so the second one's before state would not match reality.
        // Folding A to B and B to C into a single A to C is what makes the batch legal.
        List<CoalescedEntry> coalesced = new List<CoalescedEntry>(textureBarriers.Length);

        foreach (TextureBarrier tb in textureBarriers)
        {
            DxTexture? dxTex = DxTables.LookUp(m_device.Tables, tb.Texture);
            if (dxTex == null)
            {
                continue;
            }

            D3D12_RESOURCE_STATES newState =
                ToResourceStates(tb.NewState, dxTex.Desc.Format);

            // ALL_SUBRESOURCES is legal only when every subresource really is in one state. In
            // per subresource mode the single state is a stale leftover, so the barrier would
            // carry the wrong before state; the per subresource path below reads each real
            // state instead, and collapses the tracker back to uniform on the way out.
            bool isWholeResource = (tb.MipLevelCount == uint.MaxValue)
                && (tb.ArrayLayerCount == uint.MaxValue) && dxTex.HasUniformState;

            if (isWholeResource)
            {
                D3D12_RESOURCE_STATES resolvedOldState = dxTex.CurrentState;
                if (resolvedOldState == newState)
                {
                    continue;
                }

                Fold(coalesced, dxTex.Handle,
                    PInvoke.D3D12_RESOURCE_BARRIER_ALL_SUBRESOURCES, resolvedOldState,
                    newState);

                dxTex.SetState(newState);
            }
            else
            {
                uint mipCount = dxTex.Desc.MipLevelCount;
                uint layerCount = dxTex.StateLayerCount;
                uint baseMip = tb.BaseMipLevel;

                // "The rest" (uint.MaxValue) is resolved before it is added: base + MaxValue
                // wraps to base - 1, so a barrier of the mips past the first covered none.
                uint mipEnd = (baseMip >= mipCount) ? baseMip
                    : baseMip + System.Math.Min(tb.MipLevelCount, mipCount - baseMip);
                uint baseLayer = tb.BaseArrayLayer;
                uint layerEnd = (baseLayer >= layerCount) ? baseLayer
                    : baseLayer
                        + System.Math.Min(tb.ArrayLayerCount, layerCount - baseLayer);

                for (uint layer = baseLayer; layer < layerEnd; layer++)
                {
                    for (uint mip = baseMip; mip < mipEnd; mip++)
                    {
                        D3D12_RESOURCE_STATES resolvedOldState =
                            dxTex.GetSubresourceState(mip, layer);
                        uint sub = mip + (layer * mipCount);
                        if (resolvedOldState == newState)
                        {
                            continue;
                        }

                        Fold(coalesced, dxTex.Handle, sub, resolvedOldState, newState);
                    }
                }

                dxTex.SetSubresourceState(baseMip, tb.MipLevelCount, baseLayer,
                    tb.ArrayLayerCount, newState);
            }
        }

        foreach (CoalescedEntry entry in coalesced)
        {
            if (entry.FirstBefore == entry.LastAfter)
            {
                // A to B to A, which cancelled out.
                continue;
            }

            D3D12_RESOURCE_BARRIER b = default;
            b.Type = D3D12_RESOURCE_BARRIER_TYPE.D3D12_RESOURCE_BARRIER_TYPE_TRANSITION;
            b.Flags = D3D12_RESOURCE_BARRIER_FLAGS.D3D12_RESOURCE_BARRIER_FLAG_NONE;
            b.Anonymous.Transition.pResource = (ID3D12Resource*)entry.Resource;
            b.Anonymous.Transition.StateBefore = entry.FirstBefore;
            b.Anonymous.Transition.StateAfter = entry.LastAfter;
            b.Anonymous.Transition.Subresource = entry.Subresource;
            dxBarriers.Add(b);
        }

        // A memory barrier is a global UAV barrier, which is the nearest D3D12 has.
        for (int i = 0; i < memoryBarriers.Length; i++)
        {
            D3D12_RESOURCE_BARRIER b = default;
            b.Type = D3D12_RESOURCE_BARRIER_TYPE.D3D12_RESOURCE_BARRIER_TYPE_UAV;
            b.Flags = D3D12_RESOURCE_BARRIER_FLAGS.D3D12_RESOURCE_BARRIER_FLAG_NONE;
            b.Anonymous.UAV.pResource = null;
            dxBarriers.Add(b);
        }

        if (dxBarriers.Count != 0)
        {
            fixed (D3D12_RESOURCE_BARRIER* ptr = CollectionsMarshal.AsSpan(dxBarriers))
            {
                m_cmdList->ResourceBarrier((uint)dxBarriers.Count, ptr);
            }
        }

        // Folds a transition into the entry for its subresource, so one call carries A to C
        // rather than A to B and B to C, which D3D12 would apply simultaneously.
        static void Fold(List<CoalescedEntry> into, ID3D12Resource* resource, uint subresource,
            D3D12_RESOURCE_STATES before, D3D12_RESOURCE_STATES after)
        {
            for (int i = 0; i < into.Count; i++)
            {
                CoalescedEntry entry = into[i];
                if ((entry.Resource == (nint)resource) && (entry.Subresource == subresource))
                {
                    entry.LastAfter = after;
                    into[i] = entry;
                    return;
                }
            }

            into.Add(new CoalescedEntry
            {
                Resource = (nint)resource,
                Subresource = subresource,
                FirstBefore = before,
                LastAfter = after,
            });
        }
    }

    public static D3D12_RESOURCE_STATES ToResourceStates(ResourceState state) =>
        ToResourceStates(state, TextureFormat.Undefined);

    /// The RHI's state set as D3D12's, which needs the FORMAT: a depth texture being sampled
    /// goes to DEPTH_READ rather than to the shader resource states.
    public static D3D12_RESOURCE_STATES ToResourceStates(ResourceState state,
        TextureFormat format)
    {
        if (state == ResourceState.Undefined)
        {
            return D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COMMON;
        }

        D3D12_RESOURCE_STATES result = D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COMMON;

        if (state.HasFlag(ResourceState.VertexBuffer))
        {
            result |= D3D12_RESOURCE_STATES
                .D3D12_RESOURCE_STATE_VERTEX_AND_CONSTANT_BUFFER;
        }

        if (state.HasFlag(ResourceState.IndexBuffer))
        {
            result |= D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_INDEX_BUFFER;
        }

        if (state.HasFlag(ResourceState.UniformBuffer))
        {
            result |= D3D12_RESOURCE_STATES
                .D3D12_RESOURCE_STATE_VERTEX_AND_CONSTANT_BUFFER;
        }

        // Read and written (the render graph's ReadWriteStorage) is UNORDERED_ACCESS alone: a
        // UAV reads too, and D3D12 refuses a write state mixed with read states.
        if (state.HasFlag(ResourceState.ShaderRead)
            && !state.HasFlag(ResourceState.ShaderWrite))
        {
            if (TextureFormats.IsDepthFormat(format))
            {
                result |= D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_DEPTH_READ;
            }
            else
            {
                result |= D3D12_RESOURCE_STATES
                    .D3D12_RESOURCE_STATE_NON_PIXEL_SHADER_RESOURCE;
                result |= D3D12_RESOURCE_STATES
                    .D3D12_RESOURCE_STATE_PIXEL_SHADER_RESOURCE;
            }
        }

        if (state.HasFlag(ResourceState.ShaderWrite))
        {
            result |= D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_UNORDERED_ACCESS;
        }

        if (state.HasFlag(ResourceState.RenderTarget))
        {
            result |= D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_RENDER_TARGET;
        }

        if (state.HasFlag(ResourceState.DepthStencilWrite))
        {
            result |= D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_DEPTH_WRITE;
        }

        if (state.HasFlag(ResourceState.DepthStencilRead))
        {
            result |= D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_DEPTH_READ;
        }

        if (state.HasFlag(ResourceState.IndirectArgument))
        {
            result |= D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_INDIRECT_ARGUMENT;
        }

        if (state.HasFlag(ResourceState.CopySrc))
        {
            result |= D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COPY_SOURCE;
        }

        if (state.HasFlag(ResourceState.CopyDst))
        {
            result |= D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COPY_DEST;
        }

        if (state.HasFlag(ResourceState.Present))
        {
            result |= D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_PRESENT;
        }

        if (state.HasFlag(ResourceState.General))
        {
            result |= D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COMMON;
        }

        if (state.HasFlag(ResourceState.AccelStructRead))
        {
            result |= D3D12_RESOURCE_STATES
                .D3D12_RESOURCE_STATE_RAYTRACING_ACCELERATION_STRUCTURE;
        }

        if (state.HasFlag(ResourceState.AccelStructWrite))
        {
            result |= D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_UNORDERED_ACCESS;
        }

        return result;
    }

    public void CopyBufferToBuffer(BufferHandle src, ulong srcOffset, BufferHandle dst,
        ulong dstOffset, ulong size)
    {
        DxBuffer? dxSrc = DxTables.LookUp(m_device.Tables, src);
        DxBuffer? dxDst = DxTables.LookUp(m_device.Tables, dst);
        if ((dxSrc == null) || (dxDst == null))
        {
            return;
        }

        m_cmdList->CopyBufferRegion(dxDst.Handle, dstOffset, dxSrc.Handle, srcOffset, size);
    }

    public void CopyBufferToTexture(BufferHandle src, TextureHandle dst,
        BufferTextureCopyRegion region)
    {
        DxBuffer? dxSrc = DxTables.LookUp(m_device.Tables, src);
        DxTexture? dxTex = DxTables.LookUp(m_device.Tables, dst);
        if ((dxSrc == null) || (dxTex == null))
        {
            return;
        }

        uint subresource = region.TextureMipLevel
            + (region.TextureArrayLayer * dxTex.Desc.MipLevelCount);

        // A buffer side of a texture copy is a PLACED FOOTPRINT: the buffer has no format or
        // extent of its own, so the copy names them here.
        D3D12_TEXTURE_COPY_LOCATION srcLoc = default;
        srcLoc.pResource = dxSrc.Handle;
        srcLoc.Type = D3D12_TEXTURE_COPY_TYPE.D3D12_TEXTURE_COPY_TYPE_PLACED_FOOTPRINT;
        srcLoc.PlacedFootprint.Offset = region.BufferOffset;
        srcLoc.PlacedFootprint.Footprint.Format =
            DxConversions.ToDxgiFormat(dxTex.Desc.Format);
        srcLoc.PlacedFootprint.Footprint.Width = region.TextureExtent.Width;
        srcLoc.PlacedFootprint.Footprint.Height = region.TextureExtent.Height;
        srcLoc.PlacedFootprint.Footprint.Depth = region.TextureExtent.Depth;
        srcLoc.PlacedFootprint.Footprint.RowPitch = region.BytesPerRow;

        D3D12_TEXTURE_COPY_LOCATION dstLoc = default;
        dstLoc.pResource = dxTex.Handle;
        dstLoc.Type = D3D12_TEXTURE_COPY_TYPE.D3D12_TEXTURE_COPY_TYPE_SUBRESOURCE_INDEX;
        dstLoc.SubresourceIndex = subresource;

        m_cmdList->CopyTextureRegion(&dstLoc, region.TextureOrigin.X, region.TextureOrigin.Y,
            region.TextureOrigin.Z, &srcLoc, null);
    }

    public void CopyTextureToBuffer(TextureHandle src, BufferHandle dst,
        BufferTextureCopyRegion region)
    {
        DxTexture? dxTex = DxTables.LookUp(m_device.Tables, src);
        DxBuffer? dxDst = DxTables.LookUp(m_device.Tables, dst);
        if ((dxTex == null) || (dxDst == null))
        {
            return;
        }

        uint subresource = region.TextureMipLevel
            + (region.TextureArrayLayer * dxTex.Desc.MipLevelCount);

        D3D12_TEXTURE_COPY_LOCATION srcLoc = default;
        srcLoc.pResource = dxTex.Handle;
        srcLoc.Type = D3D12_TEXTURE_COPY_TYPE.D3D12_TEXTURE_COPY_TYPE_SUBRESOURCE_INDEX;
        srcLoc.SubresourceIndex = subresource;

        D3D12_TEXTURE_COPY_LOCATION dstLoc = default;
        dstLoc.pResource = dxDst.Handle;
        dstLoc.Type = D3D12_TEXTURE_COPY_TYPE.D3D12_TEXTURE_COPY_TYPE_PLACED_FOOTPRINT;
        dstLoc.PlacedFootprint.Offset = region.BufferOffset;
        dstLoc.PlacedFootprint.Footprint.Format =
            DxConversions.ToDxgiFormat(dxTex.Desc.Format);
        dstLoc.PlacedFootprint.Footprint.Width = region.TextureExtent.Width;
        dstLoc.PlacedFootprint.Footprint.Height = region.TextureExtent.Height;
        dstLoc.PlacedFootprint.Footprint.Depth = region.TextureExtent.Depth;
        dstLoc.PlacedFootprint.Footprint.RowPitch = region.BytesPerRow;

        // The origin moves to the SOURCE BOX here, because the destination is the buffer.
        D3D12_BOX srcBox = default;
        srcBox.left = region.TextureOrigin.X;
        srcBox.top = region.TextureOrigin.Y;
        srcBox.front = region.TextureOrigin.Z;
        srcBox.right = region.TextureOrigin.X + region.TextureExtent.Width;
        srcBox.bottom = region.TextureOrigin.Y + region.TextureExtent.Height;
        srcBox.back = region.TextureOrigin.Z + region.TextureExtent.Depth;

        m_cmdList->CopyTextureRegion(&dstLoc, 0, 0, 0, &srcLoc, &srcBox);
    }

    public void CopyTextureToTexture(TextureHandle src, TextureHandle dst,
        TextureCopyRegion region)
    {
        DxTexture? dxSrc = DxTables.LookUp(m_device.Tables, src);
        DxTexture? dxDst = DxTables.LookUp(m_device.Tables, dst);
        if ((dxSrc == null) || (dxDst == null))
        {
            return;
        }

        uint srcSub = region.SrcMipLevel + (region.SrcArrayLayer * dxSrc.Desc.MipLevelCount);
        uint dstSub = region.DstMipLevel + (region.DstArrayLayer * dxDst.Desc.MipLevelCount);

        D3D12_TEXTURE_COPY_LOCATION srcLoc = default;
        srcLoc.pResource = dxSrc.Handle;
        srcLoc.Type = D3D12_TEXTURE_COPY_TYPE.D3D12_TEXTURE_COPY_TYPE_SUBRESOURCE_INDEX;
        srcLoc.SubresourceIndex = srcSub;

        D3D12_TEXTURE_COPY_LOCATION dstLoc = default;
        dstLoc.pResource = dxDst.Handle;
        dstLoc.Type = D3D12_TEXTURE_COPY_TYPE.D3D12_TEXTURE_COPY_TYPE_SUBRESOURCE_INDEX;
        dstLoc.SubresourceIndex = dstSub;

        D3D12_BOX srcBox = default;
        srcBox.left = 0;
        srcBox.top = 0;
        srcBox.front = 0;
        srcBox.right = region.Extent.Width;
        srcBox.bottom = region.Extent.Height;
        srcBox.back = region.Extent.Depth;

        m_cmdList->CopyTextureRegion(&dstLoc, 0, 0, 0, &srcLoc, &srcBox);
    }

    /// The shader visible heaps, set ONCE per list. D3D12 allows only one of each bound at a
    /// time and changing them mid list is a flush, so this is done lazily on the first pass and
    /// never again.
    private void EnsureDescriptorHeaps()
    {
        if (m_descriptorHeapsSet || (m_gpuSrvHeap == null) || (m_gpuSamplerHeap == null))
        {
            return;
        }

        m_descriptorHeapsSet = true;

        ID3D12DescriptorHeap** heaps = stackalloc ID3D12DescriptorHeap*[2];
        heaps[0] = m_gpuSrvHeap.Heap;
        heaps[1] = m_gpuSamplerHeap.Heap;
        m_cmdList->SetDescriptorHeaps(2, heaps);
    }

    /// One coalesced transition for a single subresource: where it started, where it ends.
    ///
    /// The resource is an `nint` rather than a pointer: a C# struct holding a pointer cannot
    /// live in a generic collection, and only identity is wanted here.
    private struct CoalescedEntry
    {
        public nint Resource;

        public uint Subresource;

        public D3D12_RESOURCE_STATES FirstBefore;

        public D3D12_RESOURCE_STATES LastAfter;
    }
}
