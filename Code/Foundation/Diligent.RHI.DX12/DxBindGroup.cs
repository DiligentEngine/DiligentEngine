using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;
using Windows.Win32;
using Windows.Win32.Graphics.Direct3D12;
using Windows.Win32.Graphics.Dxgi.Common;

namespace Diligent.RHI.DX12;

/// One bind group: descriptors written into the slots its layout reserved.
///
/// A bind group is IMMUTABLE except through UpdateBindless, so its descriptors are written once
/// here and the table is bound by offset thereafter.
///
/// Samplers are treated differently from everything else. CBV/SRV/UAV descriptors live in a CPU
/// heap and are copied into the shader visible one per draw, but the shader visible SAMPLER heap
/// has a hard cap of 2048 and cannot take per draw staging, so a group's sampler table is BAKED
/// into it once at creation and bound directly. A group whose samplers are all given shares its
/// table with every group of the same ones (DxSamplerTables); one with bindless sampler ranges,
/// rewritten in place, keeps its own.
internal sealed unsafe class DxBindGroup : IBindGroup
{
    private readonly List<ulong> m_dynAddrs = [];

    /// NOT owned.
    private ID3D12Device* m_device;

    /// NOT owned.
    private DxBindGroupLayout? m_layout;

    /// None owned, all the device's.
    private DxGpuDescriptorHeap? m_cpuSrvHeap;

    private DxGpuDescriptorHeap? m_cpuSamplerHeap;

    private DxGpuDescriptorHeap? m_gpuSamplerHeap;

    /// The device's.
    private DxSamplerTables? m_samplerTables;

    /// The table is a shared one: released, not freed, and never written through this group.
    private bool m_sharedSamplers;

    // Cached so Cleanup need not reach into the layout, which may be destroyed first.
    private uint m_cachedCbvSrvUavCount;

    private uint m_cachedSamplerCount;

    /// The device's tables, BORROWED: a handle is looked up as its descriptor is written.
    public DxTables? Tables { get; set; }

    public IBindGroupLayout Layout => m_layout!;

    /// The layout it was made against, by handle (the device's LayoutOf).
    public BindGroupLayoutHandle LayoutHandle { get; private set; }

    public int CbvSrvUavOffset { get; private set; } = -1;

    public int SamplerOffset { get; private set; } = -1;

    /// Offset of this group's baked sampler table in the shader visible sampler heap.
    public int GpuSamplerOffset { get; private set; } = -1;

    public ReadOnlySpan<ulong> DynamicGpuAddresses => CollectionsMarshal.AsSpan(m_dynAddrs);

    public Result Initialize(ID3D12Device* device, BindGroupDesc d,
        DxGpuDescriptorHeap cpuSrvHeap, DxGpuDescriptorHeap cpuSamplerHeap,
        DxGpuDescriptorHeap gpuSamplerHeap, DxSamplerTables samplerTables)
    {
        m_device = device;
        m_samplerTables = samplerTables;
        LayoutHandle = d.Layout;
        m_layout = DxTables.LookUp(Tables, d.Layout);
        m_cpuSrvHeap = cpuSrvHeap;
        m_cpuSamplerHeap = cpuSamplerHeap;
        m_gpuSamplerHeap = gpuSamplerHeap;

        if (m_layout == null)
        {
            return ErrorCode.Unknown;
        }

        m_cachedCbvSrvUavCount = m_layout.CbvSrvUavCount;
        m_cachedSamplerCount = m_layout.SamplerCount;

        if (m_cachedCbvSrvUavCount > 0)
        {
            CbvSrvUavOffset = cpuSrvHeap.Allocate(m_cachedCbvSrvUavCount);
            if (CbvSrvUavOffset < 0)
            {
                return ErrorCode.Unknown;
            }
        }

        if (m_cachedSamplerCount > 0)
        {
            // Only a group with its own table takes slots in the CPU sampler heap (as big as
            // the shader visible one): the copy written there is never read, and a group
            // sharing a table taking them failed there at the 2049th group of one sampler.
            if (!AcquireSharedSamplers(d))
            {
                SamplerOffset = cpuSamplerHeap.Allocate(m_cachedSamplerCount);
                if (SamplerOffset < 0)
                {
                    return ErrorCode.Unknown;
                }

                GpuSamplerOffset = gpuSamplerHeap.Allocate(m_cachedSamplerCount);
                if (GpuSamplerOffset < 0)
                {
                    return ErrorCode.Unknown;
                }
            }
        }

        WriteDescriptors(d);
        return Result.Ok;
    }

    public void UpdateBindless(ReadOnlySpan<BindlessUpdateEntry> entries)
    {
        if (m_layout == null)
        {
            return;
        }

        ReadOnlySpan<DxBindingRangeInfo> ranges = m_layout.Ranges;
        foreach (BindlessUpdateEntry e in entries)
        {
            if (e.LayoutIndex >= (uint)ranges.Length)
            {
                continue;
            }

            DxBindingRangeInfo r = ranges[(int)e.LayoutIndex];

            BindGroupEntry bgEntry = default;
            bgEntry.Buffer = e.Buffer;
            bgEntry.BufferOffset = e.BufferOffset;
            bgEntry.BufferSize = e.BufferSize;
            bgEntry.TextureView = e.TextureView;
            bgEntry.Sampler = e.Sampler;

            if (r.IsSampler)
            {
                // A shared table is every group's with these samplers: rewritten in place it
                // would change them all (and WriteSampler skips it, so the update was lost).
                // The group takes a private table first.
                if (m_sharedSamplers && !MakeSamplersPrivate())
                {
                    continue;
                }

                WriteSampler(bgEntry, r, e.ArrayIndex);
            }
            else
            {
                WriteCbvSrvUav(bgEntry, r, e.ArrayIndex);
            }
        }
    }

    public void Cleanup()
    {
        if ((CbvSrvUavOffset >= 0) && (m_cachedCbvSrvUavCount > 0))
        {
            m_cpuSrvHeap?.Free((uint)CbvSrvUavOffset, m_cachedCbvSrvUavCount);
        }

        if ((SamplerOffset >= 0) && (m_cachedSamplerCount > 0))
        {
            m_cpuSamplerHeap?.Free((uint)SamplerOffset, m_cachedSamplerCount);
        }

        if ((GpuSamplerOffset >= 0) && (m_cachedSamplerCount > 0))
        {
            if (m_sharedSamplers)
            {
                m_samplerTables?.Release(GpuSamplerOffset);
            }
            else
            {
                m_gpuSamplerHeap?.Free((uint)GpuSamplerOffset, m_cachedSamplerCount);
            }
        }

        m_sharedSamplers = false;
        CbvSrvUavOffset = -1;
        SamplerOffset = -1;
        GpuSamplerOffset = -1;
    }

    /// Moves the group off its shared sampler table onto a table of its own, made from the
    /// shared one's descriptions (a shader visible heap is no copy source). False, and the
    /// group as it was, when the heaps have no room.
    private bool MakeSamplersPrivate()
    {
        if ((m_samplerTables == null) || (m_cpuSamplerHeap == null)
            || (m_gpuSamplerHeap == null))
        {
            return false;
        }

        List<D3D12_SAMPLER_DESC> descs = [];
        m_samplerTables.DescsOf(GpuSamplerOffset, descs);

        int cpu = m_cpuSamplerHeap.Allocate(m_cachedSamplerCount);
        int gpu = (cpu >= 0) ? m_gpuSamplerHeap.Allocate(m_cachedSamplerCount) : -1;
        if (gpu < 0)
        {
            if (cpu >= 0)
            {
                m_cpuSamplerHeap.Free((uint)cpu, m_cachedSamplerCount);
            }

            return false;
        }

        for (int i = 0; i < System.Math.Min(descs.Count, (int)m_cachedSamplerCount); i++)
        {
            D3D12_SAMPLER_DESC desc = descs[i];
            if ((int)desc.AddressU == 0)
            {
                // A slot the shared table left unwritten.
                continue;
            }

            m_device->CreateSampler(&desc,
                m_cpuSamplerHeap.GetCpuHandle((uint)cpu + (uint)i));
            m_device->CreateSampler(&desc,
                m_gpuSamplerHeap.GetCpuHandle((uint)gpu + (uint)i));
        }

        m_samplerTables.Release(GpuSamplerOffset);
        m_sharedSamplers = false;
        SamplerOffset = cpu;
        GpuSamplerOffset = gpu;
        return true;
    }

    /// Takes a shared table for the group's samplers when every sampler range is a plain one
    /// and given; false leaves the group to make its own.
    private bool AcquireSharedSamplers(BindGroupDesc d)
    {
        if ((m_samplerTables == null) || (m_layout == null))
        {
            return false;
        }

        // Zeroed, and zero handles.
        D3D12_SAMPLER_DESC[] descs = new D3D12_SAMPLER_DESC[m_cachedSamplerCount];
        D3D12_CPU_DESCRIPTOR_HANDLE[] sources =
            new D3D12_CPU_DESCRIPTOR_HANDLE[m_cachedSamplerCount];

        ReadOnlySpan<BindGroupEntry> entries = d.Entries.Span;

        // Walked as WriteDescriptors walks them.
        int entryIdx = 0;
        foreach (DxBindingRangeInfo r in m_layout.Ranges)
        {
            if (r.Type == BindingType.BindlessSamplers)
            {
                // Rewritten in place by UpdateBindless: its own.
                return false;
            }

            if ((r.Type == BindingType.BindlessTextures)
                || (r.Type == BindingType.BindlessStorageBuffers)
                || (r.Type == BindingType.BindlessStorageTextures))
            {
                continue;
            }

            if (entryIdx >= entries.Length)
            {
                break;
            }

            BindGroupEntry e = entries[entryIdx++];
            if (!r.IsSampler || r.HasDynamicOffset)
            {
                continue;
            }

            DxSampler? sampler = DxTables.LookUp(Tables, e.Sampler);
            if ((sampler == null) || (r.HeapOffset >= m_cachedSamplerCount))
            {
                return false;
            }

            descs[r.HeapOffset] = sampler.D3DDesc;
            sources[r.HeapOffset] = sampler.Handle;
        }

        int offset = m_samplerTables.Acquire(descs, sources);
        if (offset < 0)
        {
            return false;
        }

        GpuSamplerOffset = offset;
        m_sharedSamplers = true;
        return true;
    }

    private void WriteDescriptors(BindGroupDesc d)
    {
        if (m_layout == null)
        {
            return;
        }

        ReadOnlySpan<DxBindingRangeInfo> ranges = m_layout.Ranges;
        ReadOnlySpan<BindGroupEntry> entries = d.Entries.Span;
        int entryIdx = 0;

        foreach (DxBindingRangeInfo r in ranges)
        {
            // A bindless range has no entry of its own; it is filled through UpdateBindless.
            if ((r.Type == BindingType.BindlessTextures)
                || (r.Type == BindingType.BindlessSamplers)
                || (r.Type == BindingType.BindlessStorageBuffers)
                || (r.Type == BindingType.BindlessStorageTextures))
            {
                continue;
            }

            if (entryIdx >= entries.Length)
            {
                break;
            }

            BindGroupEntry e = entries[entryIdx++];

            if (r.HasDynamicOffset)
            {
                // Bound as a root descriptor, so what is recorded is the ADDRESS rather than a
                // descriptor written into a table.
                DxBuffer? buf = DxTables.LookUp(Tables, e.Buffer);
                m_dynAddrs.Add((buf != null) ? buf.GpuAddress + e.BufferOffset : 0);
                continue;
            }

            if (r.IsSampler)
            {
                WriteSampler(e, r);
            }
            else
            {
                WriteCbvSrvUav(e, r);
            }
        }
    }

    private void WriteCbvSrvUav(BindGroupEntry e, DxBindingRangeInfo r, uint arrayIdx = 0)
    {
        if (m_cpuSrvHeap == null)
        {
            return;
        }

        uint off = (uint)CbvSrvUavOffset + r.HeapOffset + arrayIdx;
        D3D12_CPU_DESCRIPTOR_HANDLE dest = m_cpuSrvHeap.GetCpuHandle(off);

        switch (r.Type)
        {
            case BindingType.UniformBuffer:
            {
                DxBuffer? buf = DxTables.LookUp(Tables, e.Buffer);
                if (buf == null)
                {
                    break;
                }

                D3D12_CONSTANT_BUFFER_VIEW_DESC cbv = default;
                cbv.BufferLocation = buf.GpuAddress + e.BufferOffset;
                ulong sz = (e.BufferSize > 0) ? e.BufferSize : buf.Desc.Size;
                cbv.SizeInBytes = (uint)((sz + 255) & ~(ulong)255);
                m_device->CreateConstantBufferView(&cbv, dest);
                break;
            }

            case BindingType.StorageBufferReadOnly:
            {
                DxBuffer? buf = DxTables.LookUp(Tables, e.Buffer);
                if (buf == null)
                {
                    break;
                }

                ulong sz = (e.BufferSize > 0) ? e.BufferSize : buf.Desc.Size;

                D3D12_SHADER_RESOURCE_VIEW_DESC srv = default;
                srv.ViewDimension = D3D12_SRV_DIMENSION.D3D12_SRV_DIMENSION_BUFFER;
                srv.Shader4ComponentMapping =
                    PInvoke.D3D12_DEFAULT_SHADER_4_COMPONENT_MAPPING;

                // A stride makes it STRUCTURED; without one it is a raw byte address buffer,
                // which is what an unsized storage buffer becomes.
                if (r.StorageBufferStride > 0)
                {
                    srv.Format = DXGI_FORMAT.DXGI_FORMAT_UNKNOWN;
                    srv.Buffer.FirstElement = e.BufferOffset / r.StorageBufferStride;
                    srv.Buffer.NumElements = (uint)(sz / r.StorageBufferStride);
                    srv.Buffer.StructureByteStride = r.StorageBufferStride;
                }
                else
                {
                    srv.Format = DXGI_FORMAT.DXGI_FORMAT_R32_TYPELESS;
                    srv.Buffer.FirstElement = e.BufferOffset / 4;
                    srv.Buffer.NumElements = (uint)(sz / 4);
                    srv.Buffer.Flags = D3D12_BUFFER_SRV_FLAGS.D3D12_BUFFER_SRV_FLAG_RAW;
                }

                m_device->CreateShaderResourceView(buf.Handle, &srv, dest);
                break;
            }

            case BindingType.StorageBufferReadWrite:
            {
                DxBuffer? buf = DxTables.LookUp(Tables, e.Buffer);
                if (buf == null)
                {
                    break;
                }

                ulong sz = (e.BufferSize > 0) ? e.BufferSize : buf.Desc.Size;

                D3D12_UNORDERED_ACCESS_VIEW_DESC uav = default;
                uav.ViewDimension = D3D12_UAV_DIMENSION.D3D12_UAV_DIMENSION_BUFFER;

                if (r.StorageBufferStride > 0)
                {
                    uav.Format = DXGI_FORMAT.DXGI_FORMAT_UNKNOWN;
                    uav.Buffer.FirstElement = e.BufferOffset / r.StorageBufferStride;
                    uav.Buffer.NumElements = (uint)(sz / r.StorageBufferStride);
                    uav.Buffer.StructureByteStride = r.StorageBufferStride;
                }
                else
                {
                    uav.Format = DXGI_FORMAT.DXGI_FORMAT_R32_TYPELESS;
                    uav.Buffer.FirstElement = e.BufferOffset / 4;
                    uav.Buffer.NumElements = (uint)(sz / 4);
                    uav.Buffer.Flags = D3D12_BUFFER_UAV_FLAGS.D3D12_BUFFER_UAV_FLAG_RAW;
                }

                m_device->CreateUnorderedAccessView(buf.Handle, null, &uav, dest);
                break;
            }

            case BindingType.SampledTexture:
            case BindingType.BindlessTextures:
            {
                // A view whose descriptor heap had no room has a zero handle: no copy source
                // (copying from it is invalid and can remove the device), so the slot is left.
                DxTextureView? v = DxTables.LookUp(Tables, e.TextureView);
                if ((v != null) && (v.GetSrv().ptr != 0))
                {
                    m_device->CopyDescriptorsSimple(1, dest, v.GetSrv(),
                        D3D12_DESCRIPTOR_HEAP_TYPE
                            .D3D12_DESCRIPTOR_HEAP_TYPE_CBV_SRV_UAV);
                }

                break;
            }

            case BindingType.StorageTextureReadOnly:
            case BindingType.StorageTextureReadWrite:
            case BindingType.BindlessStorageTextures:
            {
                DxTextureView? v = DxTables.LookUp(Tables, e.TextureView);
                if ((v != null) && (v.GetUav().ptr != 0))
                {
                    m_device->CopyDescriptorsSimple(1, dest, v.GetUav(),
                        D3D12_DESCRIPTOR_HEAP_TYPE
                            .D3D12_DESCRIPTOR_HEAP_TYPE_CBV_SRV_UAV);
                }

                break;
            }

            case BindingType.AccelerationStructure:
            {
                DxAccelStruct? dxAs = DxTables.LookUp(Tables, e.AccelStruct);
                if (dxAs == null)
                {
                    break;
                }

                // An acceleration structure SRV names no resource: the address IS the view.
                D3D12_SHADER_RESOURCE_VIEW_DESC asSrv = default;
                asSrv.Format = DXGI_FORMAT.DXGI_FORMAT_UNKNOWN;
                asSrv.ViewDimension = D3D12_SRV_DIMENSION
                    .D3D12_SRV_DIMENSION_RAYTRACING_ACCELERATION_STRUCTURE;
                asSrv.Shader4ComponentMapping =
                    PInvoke.D3D12_DEFAULT_SHADER_4_COMPONENT_MAPPING;
                asSrv.RaytracingAccelerationStructure.Location = dxAs.DeviceAddress;
                m_device->CreateShaderResourceView(null, &asSrv, dest);
                break;
            }

            default:
                break;
        }
    }

    private void WriteSampler(BindGroupEntry e, DxBindingRangeInfo r, uint arrayIdx = 0)
    {
        DxSampler? s = DxTables.LookUp(Tables, e.Sampler);
        if ((s == null) || m_sharedSamplers || (m_cpuSamplerHeap == null)
            || (m_gpuSamplerHeap == null))
        {
            // A shared table was written when it was made.
            return;
        }

        uint off = (uint)SamplerOffset + r.HeapOffset + arrayIdx;
        m_device->CopyDescriptorsSimple(1, m_cpuSamplerHeap.GetCpuHandle(off), s.Handle,
            D3D12_DESCRIPTOR_HEAP_TYPE.D3D12_DESCRIPTOR_HEAP_TYPE_SAMPLER);

        // And mirror it into the baked shader visible table, which SetBindGroup binds directly
        // rather than staging per draw.
        uint gpuOff = (uint)GpuSamplerOffset + r.HeapOffset + arrayIdx;
        m_device->CopyDescriptorsSimple(1, m_gpuSamplerHeap.GetCpuHandle(gpuOff), s.Handle,
            D3D12_DESCRIPTOR_HEAP_TYPE.D3D12_DESCRIPTOR_HEAP_TYPE_SAMPLER);
    }
}
