using System;
using System.Collections.Generic;
using Diligent.Core;
using Windows.Win32.Graphics.Direct3D12;

namespace Diligent.RHI.DX12;

/// A descriptor heap that hands out CONTIGUOUS BLOCKS, with a free list and coalescing.
///
/// Different from DxDescriptorHeapAllocator, which hands out single slots: a bind group needs
/// its descriptors adjacent, because a descriptor table is named by one handle and a count.
///
/// THREAD SAFE, and that is not decoration. Per pool descriptor staging calls this concurrently
/// while render bundles are recorded on job system workers. An unsynchronised bump or free list
/// hands two workers overlapping blocks, which corrupts live shader visible descriptors and
/// hangs the GPU.
internal sealed unsafe class DxGpuDescriptorHeap
{
    private readonly List<FreeBlock> m_freeBlocks = [];

    /// Guards m_nextFree and m_freeBlocks. A plain object where the Beef held a `Monitor`:
    /// C#'s `lock` takes any reference, so there is nothing to construct or delete.
    private readonly object m_gate = new object();

    /// Owned, released in Destroy.
    private ID3D12DescriptorHeap* m_heap;

    private D3D12_CPU_DESCRIPTOR_HANDLE m_cpuStart;

    private D3D12_GPU_DESCRIPTOR_HANDLE m_gpuStart;

    private uint m_incrementSize;

    private uint m_capacity;

    private uint m_nextFree;

    public ID3D12DescriptorHeap* Heap => m_heap;

    public uint IncrementSize => m_incrementSize;

    public Result Initialize(ID3D12Device* device, D3D12_DESCRIPTOR_HEAP_TYPE type,
        uint capacity, bool shaderVisible = true)
    {
        m_capacity = capacity;

        D3D12_DESCRIPTOR_HEAP_DESC hd = default;
        hd.Type = type;
        hd.NumDescriptors = capacity;
        hd.Flags = shaderVisible
            ? D3D12_DESCRIPTOR_HEAP_FLAGS.D3D12_DESCRIPTOR_HEAP_FLAG_SHADER_VISIBLE
            : D3D12_DESCRIPTOR_HEAP_FLAGS.D3D12_DESCRIPTOR_HEAP_FLAG_NONE;

        ID3D12DescriptorHeap* heap = null;
        Guid iid = ID3D12DescriptorHeap.IID_Guid;
        if (device->CreateDescriptorHeap(&hd, &iid, (void**)&heap).Failed)
        {
            return ErrorCode.Unknown;
        }

        m_heap = heap;
        m_cpuStart = m_heap->GetCPUDescriptorHandleForHeapStart();

        // Only a shader visible heap has a GPU handle; asking a CPU one is invalid.
        if (shaderVisible)
        {
            m_gpuStart = m_heap->GetGPUDescriptorHandleForHeapStart();
        }

        m_incrementSize = device->GetDescriptorHandleIncrementSize(type);
        return Result.Ok;
    }

    /// A contiguous block of `count` descriptors, or -1 when the heap cannot fit one.
    public int Allocate(uint count)
    {
        if (count == 0)
        {
            return -1;
        }

        lock (m_gate)
        {
            // First fit from the free list.
            for (int i = 0; i < m_freeBlocks.Count; i++)
            {
                FreeBlock b = m_freeBlocks[i];
                if (b.Count < count)
                {
                    continue;
                }

                uint off = b.Offset;
                if (b.Count == count)
                {
                    m_freeBlocks.RemoveAt(i);
                }
                else
                {
                    m_freeBlocks[i] = new FreeBlock
                    {
                        Offset = b.Offset + count,
                        Count = b.Count - count,
                    };
                }

                return (int)off;
            }

            // Otherwise bump.
            if (m_nextFree + count <= m_capacity)
            {
                uint off = m_nextFree;
                m_nextFree += count;
                return (int)off;
            }

            return -1;
        }
    }

    /// Give a block back, coalescing with any neighbour so the heap does not fragment into
    /// blocks too small to reuse.
    public void Free(uint offset, uint count)
    {
        if (count == 0)
        {
            return;
        }

        lock (m_gate)
        {
            uint mergedOffset = offset;
            uint mergedCount = count;

            for (int i = 0; i < m_freeBlocks.Count;)
            {
                if (m_freeBlocks[i].Offset + m_freeBlocks[i].Count == mergedOffset)
                {
                    mergedOffset = m_freeBlocks[i].Offset;
                    mergedCount += m_freeBlocks[i].Count;
                    m_freeBlocks.RemoveAt(i);
                }
                else if (mergedOffset + mergedCount == m_freeBlocks[i].Offset)
                {
                    mergedCount += m_freeBlocks[i].Count;
                    m_freeBlocks.RemoveAt(i);
                }
                else
                {
                    i++;
                }
            }

            // Touching the bump pointer? Give it straight back rather than listing it.
            if (mergedOffset + mergedCount == m_nextFree)
            {
                m_nextFree = mergedOffset;
            }
            else
            {
                m_freeBlocks.Add(new FreeBlock
                {
                    Offset = mergedOffset,
                    Count = mergedCount,
                });
            }
        }
    }

    public D3D12_CPU_DESCRIPTOR_HANDLE GetCpuHandle(uint offset)
    {
        D3D12_CPU_DESCRIPTOR_HANDLE h = default;
        h.ptr = m_cpuStart.ptr + ((nuint)offset * m_incrementSize);
        return h;
    }

    public D3D12_GPU_DESCRIPTOR_HANDLE GetGpuHandle(uint offset)
    {
        D3D12_GPU_DESCRIPTOR_HANDLE h = default;
        h.ptr = m_gpuStart.ptr + ((ulong)offset * m_incrementSize);
        return h;
    }

    public void Destroy()
    {
        if (m_heap != null)
        {
            _ = m_heap->Release();
            m_heap = null;
        }

        m_freeBlocks.Clear();
    }

    private struct FreeBlock
    {
        public uint Offset;

        public uint Count;
    }
}
