using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Windows.Win32.Graphics.Direct3D12;

namespace Diligent.RHI.DX12;

/// Shader visible sampler tables shared by the bind groups whose samplers are the same, in the
/// same order.
///
/// The shader visible sampler heap holds 2048 descriptors (a D3D12 limit) and every bind group
/// took a table of its own, so the 2049th group with a sampler failed however few distinct
/// samplers there were. Keyed by the samplers' descriptions (an address is reused once a
/// sampler is gone; a description determines the descriptor), counted, and freed with the last
/// group holding it.
internal sealed unsafe class DxSamplerTables
{
    private readonly List<Table> m_tables = [];

    /// Bind groups are made and destroyed on whichever thread records (the heap under the
    /// tables locks for the same reason), so the table list is guarded as the heap is.
    private readonly object m_gate = new object();

    /// NOT owned.
    private ID3D12Device* m_device;

    /// NOT owned, the device's.
    private DxGpuDescriptorHeap? m_heap;

    public int TableCount
    {
        get
        {
            lock (m_gate)
            {
                return m_tables.Count;
            }
        }
    }

    public void Initialize(ID3D12Device* device, DxGpuDescriptorHeap gpuSamplerHeap)
    {
        m_device = device;
        m_heap = gpuSamplerHeap;
    }

    /// The sampler descriptions of the table at `offset`, into `outDescs` (none when there is
    /// none).
    public void DescsOf(int offset, List<D3D12_SAMPLER_DESC> outDescs)
    {
        lock (m_gate)
        {
            foreach (Table table in m_tables)
            {
                if (table.Offset == offset)
                {
                    outDescs.AddRange(table.Descs);
                    return;
                }
            }
        }
    }

    /// The offset of a table holding `sources` (described by `descs`), made or shared; -1 when
    /// the heap has no room. Slots with no source (an array's unwritten tail) are left as they
    /// are.
    public int Acquire(ReadOnlySpan<D3D12_SAMPLER_DESC> descs,
        ReadOnlySpan<D3D12_CPU_DESCRIPTOR_HANDLE> sources)
    {
        lock (m_gate)
        {
            foreach (Table table in m_tables)
            {
                // Compared as BYTES, which is the Beef's MemCmp: the default equality for a
                // struct goes through reflection, and this one holds a fixed float array that
                // nothing would compare field by field anyway. Both sides are written from a
                // zeroed `default`, so the padding matches whenever the fields do.
                if ((table.Descs.Count == descs.Length)
                    && MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(table.Descs))
                        .SequenceEqual(MemoryMarshal.AsBytes(descs)))
                {
                    table.Refs++;
                    return table.Offset;
                }
            }

            if (m_heap == null)
            {
                return -1;
            }

            int offset = m_heap.Allocate((uint)descs.Length);
            if (offset < 0)
            {
                return -1;
            }

            for (int i = 0; i < sources.Length; i++)
            {
                if (sources[i].ptr != 0)
                {
                    m_device->CopyDescriptorsSimple(1,
                        m_heap.GetCpuHandle((uint)offset + (uint)i), sources[i],
                        D3D12_DESCRIPTOR_HEAP_TYPE.D3D12_DESCRIPTOR_HEAP_TYPE_SAMPLER);
                }
            }

            Table made = new Table
            {
                Offset = offset,
                Refs = 1,
            };

            made.Descs.AddRange(descs);
            m_tables.Add(made);
            return offset;
        }
    }

    public void Release(int offset)
    {
        lock (m_gate)
        {
            for (int i = 0; i < m_tables.Count; i++)
            {
                Table table = m_tables[i];
                if (table.Offset != offset)
                {
                    continue;
                }

                if (--table.Refs == 0)
                {
                    m_heap?.Free((uint)offset, (uint)table.Descs.Count);

                    // RemoveAtFast: the order of the table list carries no meaning.
                    m_tables[i] = m_tables[^1];
                    m_tables.RemoveAt(m_tables.Count - 1);
                }

                return;
            }
        }
    }

    private sealed class Table
    {
        public List<D3D12_SAMPLER_DESC> Descs { get; } = [];

        public int Offset { get; set; } = -1;

        public uint Refs { get; set; }
    }
}
