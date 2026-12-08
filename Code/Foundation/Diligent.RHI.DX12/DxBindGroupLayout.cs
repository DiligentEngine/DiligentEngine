using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Diligent.Core;

namespace Diligent.RHI.DX12;

/// The shape of one bind group, laid out as descriptor table offsets.
///
/// This is where the RHI's flat list of bindings becomes a D3D12 TABLE LAYOUT. Every binding
/// gets an offset within its group, counted separately for CBV/SRV/UAV and for samplers,
/// because those live in different heaps and are bound as different tables.
///
/// A binding with a dynamic offset takes NO table slot: it is bound as a root descriptor
/// instead, which is what makes the offset changeable without rewriting the table.
internal sealed class DxBindGroupLayout : IBindGroupLayout
{
    /// What an unbounded binding count becomes in the table. D3D12 wants a real number, so a
    /// bindless range gets a large fixed one and the group is flagged.
    private const uint BindlessTableSize = 1024 * 16;

    private readonly List<BindGroupLayoutEntry> m_entries = [];

    private readonly List<DxBindingRangeInfo> m_ranges = [];

    public ReadOnlySpan<BindGroupLayoutEntry> Entries => CollectionsMarshal.AsSpan(m_entries);

    public ReadOnlySpan<DxBindingRangeInfo> Ranges => CollectionsMarshal.AsSpan(m_ranges);

    public uint CbvSrvUavCount { get; private set; }

    public uint SamplerCount { get; private set; }

    public uint DynamicOffsetCount { get; private set; }

    public bool HasBindless { get; private set; }

    public Result Initialize(BindGroupLayoutDesc d)
    {
        uint cbvSrvUavOff = 0;
        uint sampOff = 0;

        foreach (BindGroupLayoutEntry e in d.Entries.Span)
        {
            m_entries.Add(e);

            bool sampler = DxConversions.IsSamplerBinding(e.Type);

            // An unbounded count is the bindless marker.
            uint cnt = e.Count;
            if (cnt == uint.MaxValue)
            {
                cnt = BindlessTableSize;
                HasBindless = true;
            }

            DxBindingRangeInfo r = default;
            r.Binding = e.Binding;
            r.Type = e.Type;
            r.Count = cnt;
            r.IsSampler = sampler;
            r.HasDynamicOffset = e.HasDynamicOffset;
            r.StorageBufferStride = e.StorageBufferStride;

            if (e.HasDynamicOffset)
            {
                // Bound as a root descriptor, so it occupies no table slot and advances
                // neither offset.
                r.HeapOffset = 0;
                DynamicOffsetCount++;
            }
            else if (sampler)
            {
                r.HeapOffset = sampOff;
                sampOff += cnt;
            }
            else
            {
                r.HeapOffset = cbvSrvUavOff;
                cbvSrvUavOff += cnt;
            }

            m_ranges.Add(r);
        }

        CbvSrvUavCount = cbvSrvUavOff;
        SamplerCount = sampOff;
        return Result.Ok;
    }
}
