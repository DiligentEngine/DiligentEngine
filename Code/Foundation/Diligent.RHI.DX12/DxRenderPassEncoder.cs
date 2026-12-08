using System;
using System.Runtime.CompilerServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct3D12;

namespace Diligent.RHI.DX12;

/// Recording inside a render pass, including the mesh shading path.
///
/// Holds the pass description because End needs it again: the end of pass timestamp and the
/// MSAA resolves are both driven from what Begin was given.
internal sealed unsafe class DxRenderPassEncoder : IRenderPassEncoder, IMeshShaderPassExt
{
    /// The most vertex buffer slots D3D12 takes, and what the Beef's fixed array was sized to.
    private const uint MaxVertexBuffers = 8;

    private readonly DxRenderPassContext m_ctx;

    /// Vertex buffer views, kept so they can be re-applied when the pipeline changes. A DX12
    /// view carries its STRIDE, and the stride comes from the pipeline, so a buffer bound
    /// before a pipeline was set went down with a stride of zero.
    private VertexBufferViews m_cachedVbs;

    private RenderPassDesc m_desc;

    /// NOT owned.
    private DxRenderPipeline? m_currentPipeline;

    /// NOT owned.
    private DxMeshPipeline? m_currentMeshPipeline;

    private uint m_cachedVbCount;

    public DxRenderPassEncoder(DxRenderPassContext ctx) => m_ctx = ctx;

    /// The last pipeline state set here, which a bundle recorded against this encoder has to
    /// replay onto the parent list.
    public ID3D12PipelineState* CurrentPso =>
        (m_currentPipeline != null) ? m_currentPipeline.Handle : null;

    public ID3D12RootSignature* CurrentRootSig
    {
        get
        {
            DxPipelineLayout? l = (m_currentPipeline != null)
                ? m_currentPipeline.PipelineLayout
                : null;
            return (l != null) ? l.Handle : null;
        }
    }

    public void Begin(RenderPassDesc desc)
    {
        m_desc = desc;
        m_currentPipeline = null;
        m_currentMeshPipeline = null;
    }

    public void SetPipeline(RenderPipelineHandle pipeline)
    {
        m_ctx.Counters?.PipelineBinds();
        DxRenderPipeline? dxPipeline = DxTables.LookUp(m_ctx.Tables, pipeline);
        if ((dxPipeline == null) || (dxPipeline.PipelineLayout == null))
        {
            return;
        }

        m_currentPipeline = dxPipeline;
        m_currentMeshPipeline = null;

        ID3D12GraphicsCommandList* cmdList = m_ctx.CmdList;
        cmdList->SetPipelineState(dxPipeline.Handle);
        cmdList->SetGraphicsRootSignature(dxPipeline.PipelineLayout.Handle);
        cmdList->IASetPrimitiveTopology(dxPipeline.Topology);

        // Re-apply the cached vertex buffers with the strides this pipeline names.
        for (uint slot = 0; slot < m_cachedVbCount; slot++)
        {
            if (m_cachedVbs[(int)slot].BufferLocation == 0)
            {
                continue;
            }

            m_cachedVbs[(int)slot].StrideInBytes = dxPipeline.GetVertexStride(slot);
            fixed (D3D12_VERTEX_BUFFER_VIEW* view = &m_cachedVbs[(int)slot])
            {
                cmdList->IASetVertexBuffers(slot, 1, view);
            }
        }
    }

    public void SetBindGroup(uint index, BindGroupHandle group,
        ReadOnlySpan<uint> dynamicOffsets = default)
    {
        m_ctx.Counters?.BindGroupBinds();
        DxBindGroup? dxGroup = DxTables.LookUp(m_ctx.Tables, group);
        if (dxGroup == null)
        {
            return;
        }

        DxPipelineLayout? layout = GetCurrentLayout();
        if (layout == null)
        {
            return;
        }

        ID3D12GraphicsCommandList* cmdList = m_ctx.CmdList;
        DxBindGroupLayout? dxLayout = DxTables.LookUp(m_ctx.Tables, dxGroup.LayoutHandle);

        // COPY ON BIND, which is also what makes destroying a bind group safe while recording:
        // the GPU only ever references the staged copy.
        if ((dxGroup.CbvSrvUavOffset >= 0) && (dxLayout != null)
            && (dxLayout.CbvSrvUavCount > 0) && (m_ctx.SrvStaging != null)
            && (m_ctx.GpuSrvHeap != null))
        {
            int rootIdx = layout.GetCbvSrvUavRootIndex(index);
            if (rootIdx >= 0)
            {
                int stagedOffset = m_ctx.SrvStaging.CopyFrom((uint)dxGroup.CbvSrvUavOffset,
                    dxLayout.CbvSrvUavCount);
                if (stagedOffset >= 0)
                {
                    cmdList->SetGraphicsRootDescriptorTable((uint)rootIdx,
                        m_ctx.GpuSrvHeap.GetGpuHandle((uint)stagedOffset));
                }
            }
        }

        // Baked at bind group creation, so it binds directly: the 2048 cap sampler heap cannot
        // fit per draw copies.
        if ((dxGroup.GpuSamplerOffset >= 0) && (dxLayout != null)
            && (dxLayout.SamplerCount > 0) && (m_ctx.GpuSamplerHeap != null))
        {
            int rootIdx = layout.GetSamplerRootIndex(index);
            if (rootIdx >= 0)
            {
                cmdList->SetGraphicsRootDescriptorTable((uint)rootIdx,
                    m_ctx.GpuSamplerHeap.GetGpuHandle((uint)dxGroup.GpuSamplerOffset));
            }
        }

        ReadOnlySpan<ulong> dynAddrs = dxGroup.DynamicGpuAddresses;
        int dynOffsetIdx = 0;

        foreach (DynamicRootEntry entry in layout.DynamicRootEntries)
        {
            if (entry.GroupIndex != index)
            {
                continue;
            }

            if (entry.DynamicIndex >= (uint)dynAddrs.Length)
            {
                continue;
            }

            ulong gpuAddr = dynAddrs[(int)entry.DynamicIndex];
            if (dynOffsetIdx < dynamicOffsets.Length)
            {
                gpuAddr += dynamicOffsets[dynOffsetIdx];
            }

            dynOffsetIdx++;

            switch (entry.ParamType)
            {
                case D3D12_ROOT_PARAMETER_TYPE.D3D12_ROOT_PARAMETER_TYPE_CBV:
                    cmdList->SetGraphicsRootConstantBufferView((uint)entry.RootParamIndex,
                        gpuAddr);
                    break;

                case D3D12_ROOT_PARAMETER_TYPE.D3D12_ROOT_PARAMETER_TYPE_SRV:
                    cmdList->SetGraphicsRootShaderResourceView((uint)entry.RootParamIndex,
                        gpuAddr);
                    break;

                case D3D12_ROOT_PARAMETER_TYPE.D3D12_ROOT_PARAMETER_TYPE_UAV:
                    cmdList->SetGraphicsRootUnorderedAccessView((uint)entry.RootParamIndex,
                        gpuAddr);
                    break;

                default:
                    break;
            }
        }
    }

    public void SetPushConstants(ShaderStage stages, uint offset, uint size, void* data)
    {
        DxPipelineLayout? layout = GetCurrentLayout();
        if ((layout == null) || (layout.PushConstantRootIndex < 0))
        {
            return;
        }

        m_ctx.CmdList->SetGraphicsRoot32BitConstants((uint)layout.PushConstantRootIndex,
            size / 4, data, offset / 4);
    }

    public void SetVertexBuffer(uint slot, BufferHandle buffer, ulong offset = 0)
    {
        DxBuffer? dxBuf = DxTables.LookUp(m_ctx.Tables, buffer);
        if ((dxBuf == null) || (slot >= MaxVertexBuffers))
        {
            return;
        }

        uint stride = (m_currentPipeline != null)
            ? m_currentPipeline.GetVertexStride(slot)
            : 0;

        D3D12_VERTEX_BUFFER_VIEW view = default;
        view.BufferLocation = dxBuf.GpuAddress + offset;
        view.SizeInBytes = (uint)(dxBuf.Desc.Size - offset);
        view.StrideInBytes = stride;

        m_cachedVbs[(int)slot] = view;
        if (slot >= m_cachedVbCount)
        {
            m_cachedVbCount = slot + 1;
        }

        m_ctx.CmdList->IASetVertexBuffers(slot, 1, &view);
    }

    public void SetIndexBuffer(BufferHandle buffer, IndexFormat format, ulong offset = 0)
    {
        DxBuffer? dxBuf = DxTables.LookUp(m_ctx.Tables, buffer);
        if (dxBuf == null)
        {
            return;
        }

        D3D12_INDEX_BUFFER_VIEW view = default;
        view.BufferLocation = dxBuf.GpuAddress + offset;
        view.SizeInBytes = (uint)(dxBuf.Desc.Size - offset);
        view.Format = DxConversions.ToDxgiIndexFormat(format);

        m_ctx.CmdList->IASetIndexBuffer(&view);
    }

    public void SetViewport(float x, float y, float width, float height,
        float minDepth = 0.0f, float maxDepth = 1.0f)
    {
        D3D12_VIEWPORT viewport = default;
        viewport.TopLeftX = x;
        viewport.TopLeftY = y;
        viewport.Width = width;
        viewport.Height = height;
        viewport.MinDepth = minDepth;
        viewport.MaxDepth = maxDepth;
        m_ctx.CmdList->RSSetViewports(1, &viewport);
    }

    public void SetScissor(int x, int y, uint width, uint height)
    {
        RECT rect = default;
        rect.left = x;
        rect.top = y;
        rect.right = x + (int)width;
        rect.bottom = y + (int)height;
        m_ctx.CmdList->RSSetScissorRects(1, &rect);
    }

    public void SetBlendConstant(float r, float g, float b, float a)
    {
        // A pinned local array rather than a stackalloc: this is called per draw, and a
        // stackalloc inside a caller's loop grows the frame per iteration (CA2014).
        float[] color = [r, g, b, a];
        fixed (float* ptr = color)
        {
            m_ctx.CmdList->OMSetBlendFactor(ptr);
        }
    }

    public void SetStencilReference(uint reference) =>
        m_ctx.CmdList->OMSetStencilRef(reference);

    public void Draw(uint vertexCount, uint instanceCount = 1, uint firstVertex = 0,
        uint firstInstance = 0)
    {
        m_ctx.Counters?.Draws();
        m_ctx.CmdList->DrawInstanced(vertexCount, instanceCount, firstVertex, firstInstance);
    }

    public void DrawIndexed(uint indexCount, uint instanceCount = 1, uint firstIndex = 0,
        int baseVertex = 0, uint firstInstance = 0)
    {
        m_ctx.Counters?.Draws();
        m_ctx.CmdList->DrawIndexedInstanced(indexCount, instanceCount, firstIndex, baseVertex,
            firstInstance);
    }

    public void DrawIndirect(BufferHandle buffer, ulong offset, uint drawCount = 1,
        uint stride = 0)
    {
        m_ctx.Counters?.Draws(drawCount);
        DxBuffer? dxBuf = DxTables.LookUp(m_ctx.Tables, buffer);
        if ((dxBuf == null) || (m_ctx.DrawSig == null))
        {
            return;
        }

        // One ExecuteIndirect PER DRAW rather than a single batched call: the signature is
        // built for one argument, so a caller supplied stride is walked here.
        // D3D12_DRAW_ARGUMENTS.
        uint actualStride = (stride > 0) ? stride : 16;
        for (uint i = 0; i < drawCount; i++)
        {
            m_ctx.CmdList->ExecuteIndirect(m_ctx.DrawSig, 1, dxBuf.Handle,
                offset + ((ulong)i * actualStride), null, 0);
        }
    }

    public void DrawIndexedIndirect(BufferHandle buffer, ulong offset, uint drawCount = 1,
        uint stride = 0)
    {
        m_ctx.Counters?.Draws(drawCount);
        DxBuffer? dxBuf = DxTables.LookUp(m_ctx.Tables, buffer);
        if ((dxBuf == null) || (m_ctx.DrawIndexedSig == null))
        {
            return;
        }

        // D3D12_DRAW_INDEXED_ARGUMENTS.
        uint actualStride = (stride > 0) ? stride : 20;
        for (uint i = 0; i < drawCount; i++)
        {
            m_ctx.CmdList->ExecuteIndirect(m_ctx.DrawIndexedSig, 1, dxBuf.Handle,
                offset + ((ulong)i * actualStride), null, 0);
        }
    }

    public void WriteTimestamp(QuerySetHandle querySet, uint index)
    {
        DxQuerySet? qs = DxTables.LookUp(m_ctx.Tables, querySet);
        if (qs != null)
        {
            m_ctx.CmdList->EndQuery(qs.Handle,
                D3D12_QUERY_TYPE.D3D12_QUERY_TYPE_TIMESTAMP, index);
        }
    }

    public void BeginOcclusionQuery(QuerySetHandle querySet, uint index)
    {
        DxQuerySet? qs = DxTables.LookUp(m_ctx.Tables, querySet);
        if (qs != null)
        {
            m_ctx.CmdList->BeginQuery(qs.Handle,
                D3D12_QUERY_TYPE.D3D12_QUERY_TYPE_OCCLUSION, index);
        }
    }

    public void EndOcclusionQuery(QuerySetHandle querySet, uint index)
    {
        DxQuerySet? qs = DxTables.LookUp(m_ctx.Tables, querySet);
        if (qs != null)
        {
            m_ctx.CmdList->EndQuery(qs.Handle,
                D3D12_QUERY_TYPE.D3D12_QUERY_TYPE_OCCLUSION, index);
        }
    }

    // ---- mesh shading ----

    public void SetMeshPipeline(MeshPipelineHandle pipeline)
    {
        m_ctx.Counters?.PipelineBinds();
        DxMeshPipeline? dxPipeline = DxTables.LookUp(m_ctx.Tables, pipeline);
        if ((dxPipeline == null) || (dxPipeline.PipelineLayout == null))
        {
            return;
        }

        m_currentMeshPipeline = dxPipeline;

        // The two are mutually exclusive.
        m_currentPipeline = null;

        m_ctx.CmdList->SetPipelineState(dxPipeline.Handle);
        m_ctx.CmdList->SetGraphicsRootSignature(dxPipeline.PipelineLayout.Handle);
    }

    public void DrawMeshTasks(uint groupCountX, uint groupCountY = 1, uint groupCountZ = 1)
    {
        m_ctx.Counters?.Draws();

        // DispatchMesh is only on ID3D12GraphicsCommandList6, so the list is queried per call
        // and the reference given straight back.
        ID3D12GraphicsCommandList6* cmdList6 = null;
        Guid iid = ID3D12GraphicsCommandList6.IID_Guid;
        if (m_ctx.CmdList->QueryInterface(&iid, (void**)&cmdList6).Succeeded
            && (cmdList6 != null))
        {
            cmdList6->DispatchMesh(groupCountX, groupCountY, groupCountZ);
            _ = cmdList6->Release();
        }
    }

    public void DrawMeshTasksIndirect(BufferHandle buffer, ulong offset, uint drawCount = 1,
        uint stride = 0)
    {
        m_ctx.Counters?.Draws(drawCount);
        DxBuffer? dxBuf = DxTables.LookUp(m_ctx.Tables, buffer);
        if ((dxBuf == null) || (m_ctx.DispatchMeshSig == null))
        {
            return;
        }

        // D3D12_DISPATCH_MESH_ARGUMENTS.
        uint actualStride = (stride > 0) ? stride : 12;
        for (uint i = 0; i < drawCount; i++)
        {
            m_ctx.CmdList->ExecuteIndirect(m_ctx.DispatchMeshSig, 1, dxBuf.Handle,
                offset + ((ulong)i * actualStride), null, 0);
        }
    }

    public void DrawMeshTasksIndirectCount(BufferHandle buffer, ulong offset,
        BufferHandle countBuffer, ulong countOffset, uint maxDrawCount, uint stride)
    {
        // The count is on the GPU: at most this many.
        m_ctx.Counters?.Draws(maxDrawCount);

        DxBuffer? dxBuf = DxTables.LookUp(m_ctx.Tables, buffer);
        DxBuffer? dxCountBuf = DxTables.LookUp(m_ctx.Tables, countBuffer);
        if ((dxBuf == null) || (dxCountBuf == null) || (m_ctx.DispatchMeshSig == null))
        {
            return;
        }

        // A count buffer is what ExecuteIndirect takes natively, so this one IS a single call.
        m_ctx.CmdList->ExecuteIndirect(m_ctx.DispatchMeshSig, maxDrawCount, dxBuf.Handle,
            offset, dxCountBuf.Handle, countOffset);
    }

    public void ExecuteBundles(ReadOnlySpan<IRenderBundle> bundles)
    {
        foreach (IRenderBundle b in bundles)
        {
            if (b is not DxRenderBundle dxBundle)
            {
                continue;
            }

            // A bundle's recorded work counts each time it runs.
            if (m_ctx.Counters != null)
            {
                dxBundle.Counts.AddTo(m_ctx.Counters);
            }

            // D3D12 requires the PARENT list to carry the same root signature and pipeline
            // state before a bundle runs; a bundle does not carry its own.
            if (dxBundle.RootSig != null)
            {
                m_ctx.CmdList->SetGraphicsRootSignature(dxBundle.RootSig);
            }

            if (dxBundle.Pso != null)
            {
                m_ctx.CmdList->SetPipelineState(dxBundle.Pso);
            }

            m_ctx.CmdList->ExecuteBundle(dxBundle.Handle);
        }
    }

    public void End()
    {
        DxQuerySet? timestampSet = DxTables.LookUp(m_ctx.Tables, m_desc.TimestampQuerySet);
        if (timestampSet != null)
        {
            m_ctx.CmdList->EndQuery(timestampSet.Handle,
                D3D12_QUERY_TYPE.D3D12_QUERY_TYPE_TIMESTAMP, m_desc.EndTimestampIndex);
        }

        // Hoisted out of the loop below: a stackalloc inside one grows the frame per
        // iteration, which is what CA2014 is about.
        D3D12_RESOURCE_BARRIER* barrierStorage = stackalloc D3D12_RESOURCE_BARRIER[2];

        // MSAA resolve, which D3D12 does as an explicit copy rather than as part of the pass.
        foreach (ColorAttachment ca in m_desc.ColorAttachments.AsSpan())
        {
            DxTextureView? srcView = DxTables.LookUp(m_ctx.Tables, ca.View);
            DxTextureView? dstView = DxTables.LookUp(m_ctx.Tables, ca.ResolveTarget);
            if ((srcView == null) || (dstView == null))
            {
                continue;
            }

            DxTexture? srcTex = DxTables.LookUp(m_ctx.Tables, srcView.Texture);
            DxTexture? dstTex = DxTables.LookUp(m_ctx.Tables, dstView.Texture);
            if ((srcTex == null) || (dstTex == null))
            {
                continue;
            }

            TextureFormat format = srcView.Format;
            if (format == TextureFormat.Undefined)
            {
                format = srcTex.Desc.Format;
            }

            D3D12_RESOURCE_BARRIER* barriers = barrierStorage;
            barriers[0] = default;
            barriers[1] = default;

            barriers[0].Type =
                D3D12_RESOURCE_BARRIER_TYPE.D3D12_RESOURCE_BARRIER_TYPE_TRANSITION;
            barriers[0].Anonymous.Transition.pResource = srcTex.Handle;
            barriers[0].Anonymous.Transition.StateBefore =
                D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_RENDER_TARGET;
            barriers[0].Anonymous.Transition.StateAfter =
                D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_RESOLVE_SOURCE;
            barriers[0].Anonymous.Transition.Subresource =
                PInvoke.D3D12_RESOURCE_BARRIER_ALL_SUBRESOURCES;

            barriers[1].Type =
                D3D12_RESOURCE_BARRIER_TYPE.D3D12_RESOURCE_BARRIER_TYPE_TRANSITION;
            barriers[1].Anonymous.Transition.pResource = dstTex.Handle;
            barriers[1].Anonymous.Transition.StateBefore =
                D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_RENDER_TARGET;
            barriers[1].Anonymous.Transition.StateAfter =
                D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_RESOLVE_DEST;
            barriers[1].Anonymous.Transition.Subresource =
                PInvoke.D3D12_RESOURCE_BARRIER_ALL_SUBRESOURCES;

            m_ctx.CmdList->ResourceBarrier(2, barriers);

            m_ctx.CmdList->ResolveSubresource(dstTex.Handle, 0, srcTex.Handle, 0,
                DxConversions.ToDxgiFormat(format));

            // And straight back, so the pass leaves both where it found them.
            barriers[0].Anonymous.Transition.StateBefore =
                D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_RESOLVE_SOURCE;
            barriers[0].Anonymous.Transition.StateAfter =
                D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_RENDER_TARGET;
            barriers[1].Anonymous.Transition.StateBefore =
                D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_RESOLVE_DEST;
            barriers[1].Anonymous.Transition.StateAfter =
                D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_RENDER_TARGET;
            m_ctx.CmdList->ResourceBarrier(2, barriers);
        }

        m_currentPipeline = null;
        m_currentMeshPipeline = null;
    }

    private DxPipelineLayout? GetCurrentLayout()
    {
        if (m_currentPipeline != null)
        {
            return m_currentPipeline.PipelineLayout;
        }

        return (m_currentMeshPipeline != null) ? m_currentMeshPipeline.PipelineLayout : null;
    }

    /// Beef wrote `D3D12_VERTEX_BUFFER_VIEW[8]`, and an [InlineArray] is the same storage.
    [InlineArray((int)MaxVertexBuffers)]
    private struct VertexBufferViews
    {
        private D3D12_VERTEX_BUFFER_VIEW m_element0;
    }
}
