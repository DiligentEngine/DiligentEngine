using System;
using Windows.Win32.Graphics.Direct3D12;

namespace Diligent.RHI.DX12;

/// Recording inside a compute pass.
///
/// D3D12 has no pass object for compute, so this is a recording MODE over the command encoder's
/// list rather than something the driver knows about. It exists to keep the compute root
/// bindings, which are a separate set from the graphics ones, off the render path.
internal sealed unsafe class DxComputePassEncoder : IComputePassEncoder
{
    private readonly DxComputePassContext m_ctx;

    /// NOT owned.
    private DxComputePipeline? m_currentPipeline;

    public DxComputePassEncoder(DxComputePassContext ctx) => m_ctx = ctx;

    public void Begin() => m_currentPipeline = null;

    public void SetPipeline(ComputePipelineHandle pipeline)
    {
        m_ctx.Counters?.PipelineBinds();
        DxComputePipeline? dxPipeline = DxTables.LookUp(m_ctx.Tables, pipeline);
        if ((dxPipeline == null) || (dxPipeline.PipelineLayout == null))
        {
            return;
        }

        m_currentPipeline = dxPipeline;
        m_ctx.CmdList->SetPipelineState(dxPipeline.Handle);
        m_ctx.CmdList->SetComputeRootSignature(dxPipeline.PipelineLayout.Handle);
    }

    public void SetBindGroup(uint index, BindGroupHandle group,
        ReadOnlySpan<uint> dynamicOffsets = default)
    {
        m_ctx.Counters?.BindGroupBinds();
        DxBindGroup? dxGroup = DxTables.LookUp(m_ctx.Tables, group);
        if ((dxGroup == null) || (m_currentPipeline == null))
        {
            return;
        }

        DxPipelineLayout? layout = m_currentPipeline.PipelineLayout;
        if (layout == null)
        {
            return;
        }

        ID3D12GraphicsCommandList* cmdList = m_ctx.CmdList;
        DxBindGroupLayout? dxLayout = DxTables.LookUp(m_ctx.Tables, dxGroup.LayoutHandle);

        // COPY ON BIND: the group's descriptors live in a CPU heap, so they are staged into
        // the shader visible one and the table is bound at the staged offset.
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
                    cmdList->SetComputeRootDescriptorTable((uint)rootIdx,
                        m_ctx.GpuSrvHeap.GetGpuHandle((uint)stagedOffset));
                }
            }
        }

        // The sampler table was baked into the shader visible heap when the group was made, so
        // it binds directly with no staging.
        if ((dxGroup.GpuSamplerOffset >= 0) && (dxLayout != null)
            && (dxLayout.SamplerCount > 0) && (m_ctx.GpuSamplerHeap != null))
        {
            int rootIdx = layout.GetSamplerRootIndex(index);
            if (rootIdx >= 0)
            {
                cmdList->SetComputeRootDescriptorTable((uint)rootIdx,
                    m_ctx.GpuSamplerHeap.GetGpuHandle((uint)dxGroup.GpuSamplerOffset));
            }
        }

        // Dynamic offsets are root descriptors, so they take a GPU ADDRESS rather than a table
        // slot and are never staged.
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
                    cmdList->SetComputeRootConstantBufferView((uint)entry.RootParamIndex,
                        gpuAddr);
                    break;

                case D3D12_ROOT_PARAMETER_TYPE.D3D12_ROOT_PARAMETER_TYPE_SRV:
                    cmdList->SetComputeRootShaderResourceView((uint)entry.RootParamIndex,
                        gpuAddr);
                    break;

                case D3D12_ROOT_PARAMETER_TYPE.D3D12_ROOT_PARAMETER_TYPE_UAV:
                    cmdList->SetComputeRootUnorderedAccessView((uint)entry.RootParamIndex,
                        gpuAddr);
                    break;

                default:
                    break;
            }
        }
    }

    public void SetPushConstants(ShaderStage stages, uint offset, uint size, void* data)
    {
        if (m_currentPipeline == null)
        {
            return;
        }

        DxPipelineLayout? layout = m_currentPipeline.PipelineLayout;
        if ((layout == null) || (layout.PushConstantRootIndex < 0))
        {
            return;
        }

        // Both offset and size are in BYTES here and in 32 bit words there.
        m_ctx.CmdList->SetComputeRoot32BitConstants((uint)layout.PushConstantRootIndex,
            size / 4, data, offset / 4);
    }

    public void Dispatch(uint x, uint y = 1, uint z = 1)
    {
        m_ctx.Counters?.Dispatches();
        m_ctx.CmdList->Dispatch(x, y, z);
    }

    public void DispatchIndirect(BufferHandle buffer, ulong offset)
    {
        m_ctx.Counters?.Dispatches();
        DxBuffer? dxBuf = DxTables.LookUp(m_ctx.Tables, buffer);
        if ((dxBuf == null) || (m_ctx.DispatchSig == null))
        {
            return;
        }

        m_ctx.CmdList->ExecuteIndirect(m_ctx.DispatchSig, 1, dxBuf.Handle, offset, null, 0);
    }

    public void ComputeBarrier()
    {
        // A null resource makes this a GLOBAL UAV barrier: every unordered access completes
        // before any that follow.
        D3D12_RESOURCE_BARRIER barrier = default;
        barrier.Type = D3D12_RESOURCE_BARRIER_TYPE.D3D12_RESOURCE_BARRIER_TYPE_UAV;
        barrier.Flags = D3D12_RESOURCE_BARRIER_FLAGS.D3D12_RESOURCE_BARRIER_FLAG_NONE;
        barrier.Anonymous.UAV.pResource = null;
        m_ctx.CmdList->ResourceBarrier(1, &barrier);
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

    public void End() => m_currentPipeline = null;
}
