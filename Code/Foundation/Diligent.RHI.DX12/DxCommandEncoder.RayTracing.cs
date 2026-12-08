using System;
using Windows.Win32.Graphics.Direct3D12;
using Windows.Win32.Graphics.Dxgi.Common;

namespace Diligent.RHI.DX12;

/// The ray tracing extension: acceleration structure builds, the state object, and TraceRays.
///
/// Every entry point lives on ID3D12GraphicsCommandList4, so the list is queried per call and
/// the reference given straight back; the device decides whether ray tracing exists at all.
internal sealed unsafe partial class DxCommandEncoder
{
    public void BuildBottomLevelAccelStruct(AccelStructHandle dst, BufferHandle scratchBuffer,
        ulong scratchOffset, ReadOnlySpan<AccelStructGeometryTriangles> triangles,
        ReadOnlySpan<AccelStructGeometryAABBs> aabbs)
    {
        DxAccelStruct? dxAs = DxTables.LookUp(m_device.Tables, dst);
        DxBuffer? dxScratch = DxTables.LookUp(m_device.Tables, scratchBuffer);
        if ((dxAs == null) || (dxScratch == null))
        {
            return;
        }

        // Ray tracing lives on command list four, so the list is queried per call.
        ID3D12GraphicsCommandList4* cmdList4 = null;
        Guid iid = ID3D12GraphicsCommandList4.IID_Guid;
        if (m_cmdList->QueryInterface(&iid, (void**)&cmdList4).Failed || (cmdList4 == null))
        {
            return;
        }

        try
        {
            int totalGeoms = triangles.Length + aabbs.Length;
            D3D12_RAYTRACING_GEOMETRY_DESC[] geomDescs =
                new D3D12_RAYTRACING_GEOMETRY_DESC[System.Math.Max(totalGeoms, 1)];
            int idx = 0;

            foreach (AccelStructGeometryTriangles t in triangles)
            {
                geomDescs[idx] = default;
                geomDescs[idx].Type = D3D12_RAYTRACING_GEOMETRY_TYPE
                    .D3D12_RAYTRACING_GEOMETRY_TYPE_TRIANGLES;
                geomDescs[idx].Flags = ToGeometryFlags(t.Flags);

                DxBuffer? vb = DxTables.LookUp(m_device.Tables, t.VertexBuffer);
                if (vb != null)
                {
                    geomDescs[idx].Triangles.VertexBuffer.StartAddress =
                        vb.GpuAddress + t.VertexOffset;
                    geomDescs[idx].Triangles.VertexBuffer.StrideInBytes = t.VertexStride;
                    geomDescs[idx].Triangles.VertexCount = t.VertexCount;
                    geomDescs[idx].Triangles.VertexFormat =
                        DxConversions.ToDxgiVertexFormat(t.VertexFormat);
                }

                DxBuffer? ib = t.IndexBuffer.IsValid
                    ? DxTables.LookUp(m_device.Tables, t.IndexBuffer)
                    : null;

                if (ib != null)
                {
                    geomDescs[idx].Triangles.IndexBuffer = ib.GpuAddress + t.IndexOffset;
                    geomDescs[idx].Triangles.IndexCount = t.IndexCount;
                    geomDescs[idx].Triangles.IndexFormat =
                        (t.IndexFormat == IndexFormat.UInt16)
                            ? DXGI_FORMAT.DXGI_FORMAT_R16_UINT
                            : DXGI_FORMAT.DXGI_FORMAT_R32_UINT;
                }
                else
                {
                    // UNKNOWN is how non indexed geometry is spelled, not a missing value.
                    geomDescs[idx].Triangles.IndexFormat =
                        DXGI_FORMAT.DXGI_FORMAT_UNKNOWN;
                }

                if (t.TransformBuffer.IsValid)
                {
                    DxBuffer? tb = DxTables.LookUp(m_device.Tables, t.TransformBuffer);
                    if (tb != null)
                    {
                        geomDescs[idx].Triangles.Transform3x4 =
                            tb.GpuAddress + t.TransformOffset;
                    }
                }

                idx++;
            }

            foreach (AccelStructGeometryAABBs a in aabbs)
            {
                geomDescs[idx] = default;
                geomDescs[idx].Type = D3D12_RAYTRACING_GEOMETRY_TYPE
                    .D3D12_RAYTRACING_GEOMETRY_TYPE_PROCEDURAL_PRIMITIVE_AABBS;
                geomDescs[idx].Flags = ToGeometryFlags(a.Flags);

                DxBuffer? ab = DxTables.LookUp(m_device.Tables, a.AabbBuffer);
                if (ab != null)
                {
                    geomDescs[idx].AABBs.AABBs.StartAddress = ab.GpuAddress + a.Offset;
                    geomDescs[idx].AABBs.AABBs.StrideInBytes = a.Stride;
                    geomDescs[idx].AABBs.AABBCount = a.Count;
                }

                idx++;
            }

            // Pinned for the call: the build reads the descriptions through the pointer, and
            // the Beef's method scoped list was already fixed memory.
            fixed (D3D12_RAYTRACING_GEOMETRY_DESC* geoms = geomDescs)
            {
                D3D12_BUILD_RAYTRACING_ACCELERATION_STRUCTURE_DESC buildDesc = default;
                buildDesc.DestAccelerationStructureData = dxAs.DeviceAddress;
                buildDesc.ScratchAccelerationStructureData =
                    dxScratch.GpuAddress + scratchOffset;
                buildDesc.Inputs.Type = D3D12_RAYTRACING_ACCELERATION_STRUCTURE_TYPE
                    .D3D12_RAYTRACING_ACCELERATION_STRUCTURE_TYPE_BOTTOM_LEVEL;
                buildDesc.Inputs.Flags =
                    D3D12_RAYTRACING_ACCELERATION_STRUCTURE_BUILD_FLAGS
                        .D3D12_RAYTRACING_ACCELERATION_STRUCTURE_BUILD_FLAG_PREFER_FAST_TRACE;
                buildDesc.Inputs.NumDescs = (uint)totalGeoms;
                buildDesc.Inputs.DescsLayout =
                    D3D12_ELEMENTS_LAYOUT.D3D12_ELEMENTS_LAYOUT_ARRAY;
                buildDesc.Inputs.pGeometryDescs = geoms;

                cmdList4->BuildRaytracingAccelerationStructure(&buildDesc, 0, null);
            }
        }
        finally
        {
            _ = cmdList4->Release();
        }
    }

    public void BuildTopLevelAccelStruct(AccelStructHandle dst, BufferHandle scratchBuffer,
        ulong scratchOffset, BufferHandle instanceBuffer, ulong instanceOffset,
        uint instanceCount)
    {
        DxAccelStruct? dxAs = DxTables.LookUp(m_device.Tables, dst);
        DxBuffer? dxScratch = DxTables.LookUp(m_device.Tables, scratchBuffer);
        DxBuffer? dxInstances = DxTables.LookUp(m_device.Tables, instanceBuffer);
        if ((dxAs == null) || (dxScratch == null) || (dxInstances == null))
        {
            return;
        }

        ID3D12GraphicsCommandList4* cmdList4 = null;
        Guid iid = ID3D12GraphicsCommandList4.IID_Guid;
        if (m_cmdList->QueryInterface(&iid, (void**)&cmdList4).Failed || (cmdList4 == null))
        {
            return;
        }

        try
        {
            D3D12_BUILD_RAYTRACING_ACCELERATION_STRUCTURE_DESC buildDesc = default;
            buildDesc.DestAccelerationStructureData = dxAs.DeviceAddress;
            buildDesc.ScratchAccelerationStructureData = dxScratch.GpuAddress + scratchOffset;
            buildDesc.Inputs.Type = D3D12_RAYTRACING_ACCELERATION_STRUCTURE_TYPE
                .D3D12_RAYTRACING_ACCELERATION_STRUCTURE_TYPE_TOP_LEVEL;
            buildDesc.Inputs.Flags = D3D12_RAYTRACING_ACCELERATION_STRUCTURE_BUILD_FLAGS
                .D3D12_RAYTRACING_ACCELERATION_STRUCTURE_BUILD_FLAG_PREFER_FAST_TRACE;
            buildDesc.Inputs.NumDescs = instanceCount;
            buildDesc.Inputs.DescsLayout =
                D3D12_ELEMENTS_LAYOUT.D3D12_ELEMENTS_LAYOUT_ARRAY;

            // The instances are read from a BUFFER here rather than from a description array.
            buildDesc.Inputs.InstanceDescs = dxInstances.GpuAddress + instanceOffset;

            cmdList4->BuildRaytracingAccelerationStructure(&buildDesc, 0, null);
        }
        finally
        {
            _ = cmdList4->Release();
        }
    }

    public void SetRayTracingPipeline(RayTracingPipelineHandle pipeline)
    {
        m_rpeCtx.Counters?.PipelineBinds();
        m_currentRtPipeline = DxTables.LookUp(m_device.Tables, pipeline);
        if (m_currentRtPipeline == null)
        {
            return;
        }

        EnsureDescriptorHeaps();

        ID3D12GraphicsCommandList4* cmdList4 = null;
        Guid iid = ID3D12GraphicsCommandList4.IID_Guid;
        if (m_cmdList->QueryInterface(&iid, (void**)&cmdList4).Succeeded
            && (cmdList4 != null))
        {
            cmdList4->SetPipelineState1(m_currentRtPipeline.Handle);
            _ = cmdList4->Release();
        }

        // Ray tracing binds through the COMPUTE root signature, not a third set of its own.
        DxPipelineLayout? layout = m_currentRtPipeline.PipelineLayout;
        if (layout != null)
        {
            m_cmdList->SetComputeRootSignature(layout.Handle);
        }
    }

    public void SetBindGroup(uint index, BindGroupHandle group,
        ReadOnlySpan<uint> dynamicOffsets = default)
    {
        m_rpeCtx.Counters?.BindGroupBinds();
        DxBindGroup? dxGroup = DxTables.LookUp(m_device.Tables, group);
        if ((dxGroup == null) || (m_currentRtPipeline == null))
        {
            return;
        }

        DxPipelineLayout? layout = m_currentRtPipeline.PipelineLayout;
        if (layout == null)
        {
            return;
        }

        DxBindGroupLayout? dxLayout = DxTables.LookUp(m_device.Tables, dxGroup.LayoutHandle);

        // The same three routes as the two pass encoders, through the compute root set.
        if ((dxGroup.CbvSrvUavOffset >= 0) && (dxLayout != null)
            && (dxLayout.CbvSrvUavCount > 0) && (m_gpuSrvHeap != null))
        {
            int rootIdx = layout.GetCbvSrvUavRootIndex(index);
            if (rootIdx >= 0)
            {
                int stagedOffset = m_pool.SrvStaging.CopyFrom(
                    (uint)dxGroup.CbvSrvUavOffset, dxLayout.CbvSrvUavCount);
                if (stagedOffset >= 0)
                {
                    m_cmdList->SetComputeRootDescriptorTable((uint)rootIdx,
                        m_gpuSrvHeap.GetGpuHandle((uint)stagedOffset));
                }
            }
        }

        if ((dxGroup.GpuSamplerOffset >= 0) && (dxLayout != null)
            && (dxLayout.SamplerCount > 0) && (m_gpuSamplerHeap != null))
        {
            int rootIdx = layout.GetSamplerRootIndex(index);
            if (rootIdx >= 0)
            {
                m_cmdList->SetComputeRootDescriptorTable((uint)rootIdx,
                    m_gpuSamplerHeap.GetGpuHandle((uint)dxGroup.GpuSamplerOffset));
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
                    m_cmdList->SetComputeRootConstantBufferView((uint)entry.RootParamIndex,
                        gpuAddr);
                    break;

                case D3D12_ROOT_PARAMETER_TYPE.D3D12_ROOT_PARAMETER_TYPE_SRV:
                    m_cmdList->SetComputeRootShaderResourceView((uint)entry.RootParamIndex,
                        gpuAddr);
                    break;

                case D3D12_ROOT_PARAMETER_TYPE.D3D12_ROOT_PARAMETER_TYPE_UAV:
                    m_cmdList->SetComputeRootUnorderedAccessView(
                        (uint)entry.RootParamIndex, gpuAddr);
                    break;

                default:
                    break;
            }
        }
    }

    public void SetPushConstants(ShaderStage stages, uint offset, uint size, void* data)
    {
        if (m_currentRtPipeline == null)
        {
            return;
        }

        DxPipelineLayout? layout = m_currentRtPipeline.PipelineLayout;
        if ((layout == null) || (layout.PushConstantRootIndex < 0))
        {
            return;
        }

        m_cmdList->SetComputeRoot32BitConstants((uint)layout.PushConstantRootIndex, size / 4,
            data, offset / 4);
    }

    public void TraceRays(BufferHandle raygenSBT, ulong raygenOffset, ulong raygenStride,
        BufferHandle missSBT, ulong missOffset, ulong missStride, BufferHandle hitSBT,
        ulong hitOffset, ulong hitStride, uint width, uint height, uint depth = 1)
    {
        // A trace counts as a dispatch.
        m_rpeCtx.Counters?.Dispatches();

        ID3D12GraphicsCommandList4* cmdList4 = null;
        Guid iid = ID3D12GraphicsCommandList4.IID_Guid;
        if (m_cmdList->QueryInterface(&iid, (void**)&cmdList4).Failed || (cmdList4 == null))
        {
            return;
        }

        try
        {
            D3D12_DISPATCH_RAYS_DESC dispatchDesc = default;

            // The raygen record is a SINGLE record, so it carries a size and no stride.
            DxBuffer? raygen = DxTables.LookUp(m_device.Tables, raygenSBT);
            if (raygen != null)
            {
                dispatchDesc.RayGenerationShaderRecord.StartAddress =
                    raygen.GpuAddress + raygenOffset;
                dispatchDesc.RayGenerationShaderRecord.SizeInBytes = raygenStride;
            }

            if (missSBT.IsValid)
            {
                DxBuffer? miss = DxTables.LookUp(m_device.Tables, missSBT);
                if (miss != null)
                {
                    dispatchDesc.MissShaderTable.StartAddress =
                        miss.GpuAddress + missOffset;
                    dispatchDesc.MissShaderTable.StrideInBytes = missStride;

                    // One entry assumed.
                    dispatchDesc.MissShaderTable.SizeInBytes = missStride;
                }
            }

            if (hitSBT.IsValid)
            {
                DxBuffer? hit = DxTables.LookUp(m_device.Tables, hitSBT);
                if (hit != null)
                {
                    dispatchDesc.HitGroupTable.StartAddress = hit.GpuAddress + hitOffset;
                    dispatchDesc.HitGroupTable.StrideInBytes = hitStride;

                    // One entry assumed.
                    dispatchDesc.HitGroupTable.SizeInBytes = hitStride;
                }
            }

            dispatchDesc.Width = width;
            dispatchDesc.Height = height;
            dispatchDesc.Depth = depth;

            cmdList4->DispatchRays(&dispatchDesc);
        }
        finally
        {
            _ = cmdList4->Release();
        }
    }

    private static D3D12_RAYTRACING_GEOMETRY_FLAGS ToGeometryFlags(GeometryFlags flags)
    {
        D3D12_RAYTRACING_GEOMETRY_FLAGS result =
            D3D12_RAYTRACING_GEOMETRY_FLAGS.D3D12_RAYTRACING_GEOMETRY_FLAG_NONE;

        if (flags.HasFlag(GeometryFlags.Opaque))
        {
            result |= D3D12_RAYTRACING_GEOMETRY_FLAGS
                .D3D12_RAYTRACING_GEOMETRY_FLAG_OPAQUE;
        }

        if (flags.HasFlag(GeometryFlags.NoDuplicateAnyHitInvocation))
        {
            result |= D3D12_RAYTRACING_GEOMETRY_FLAGS
                .D3D12_RAYTRACING_GEOMETRY_FLAG_NO_DUPLICATE_ANYHIT_INVOCATION;
        }

        return result;
    }
}
