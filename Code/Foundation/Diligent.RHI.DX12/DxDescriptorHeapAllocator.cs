using System;
using System.Collections.Generic;
using Diligent.Core;
using Windows.Win32.Graphics.Direct3D12;

namespace Diligent.RHI.DX12;

/// CPU descriptors in pages, with a free list over each.
///
/// D3D12 descriptors live in heaps the application sizes up front. When every page is full
/// another of the same size is made, so an allocation never fails while the device can make
/// heaps: a fixed heap handed out a zero handle when full, and the view written through it took
/// the process down. A zero handle comes back only when a new page cannot be made, and callers
/// check for it. The search RESUMES where the last allocation landed rather than restarting,
/// which keeps a page that is mostly full from costing a full scan per allocation.
///
/// The pages' heaps are COM objects owned here and released in Destroy.
internal sealed unsafe class DxDescriptorHeapAllocator
{
    private readonly List<Page> m_pages = [];

    /// Borrowed: the device outlives its heaps.
    private ID3D12Device* m_device;

    private D3D12_DESCRIPTOR_HEAP_TYPE m_type =
        D3D12_DESCRIPTOR_HEAP_TYPE.D3D12_DESCRIPTOR_HEAP_TYPE_CBV_SRV_UAV;

    private D3D12_DESCRIPTOR_HEAP_FLAGS m_flags =
        D3D12_DESCRIPTOR_HEAP_FLAGS.D3D12_DESCRIPTOR_HEAP_FLAG_NONE;

    private uint m_pageSize;

    private uint m_descriptorSize;

    private int m_currentPage;

    public uint DescriptorSize => m_descriptorSize;

    public int PageCount => m_pages.Count;

    public Result Initialize(ID3D12Device* device, D3D12_DESCRIPTOR_HEAP_TYPE type,
        uint maxCount,
        D3D12_DESCRIPTOR_HEAP_FLAGS flags =
            D3D12_DESCRIPTOR_HEAP_FLAGS.D3D12_DESCRIPTOR_HEAP_FLAG_NONE)
    {
        m_device = device;
        m_type = type;
        m_flags = flags;
        m_pageSize = maxCount;
        m_descriptorSize = device->GetDescriptorHandleIncrementSize(type);
        return AddPage() ? Result.Ok : ErrorCode.Unknown;
    }

    /// A free slot, a new page made when every page is full; a zero handle only when the device
    /// made no new heap.
    public D3D12_CPU_DESCRIPTOR_HANDLE Allocate()
    {
        for (int p = 0; p < m_pages.Count; p++)
        {
            int pageIndex = (m_currentPage + p) % m_pages.Count;
            Page page = m_pages[pageIndex];
            if (page.Count == m_pageSize)
            {
                continue;
            }

            for (uint i = 0; i < m_pageSize; i++)
            {
                uint idx = (page.SearchStart + i) % m_pageSize;
                if (page.Alive[(int)idx] != 0)
                {
                    continue;
                }

                page.Alive[(int)idx] = 1;
                page.Count++;
                page.SearchStart = (idx + 1) % m_pageSize;
                m_currentPage = pageIndex;

                D3D12_CPU_DESCRIPTOR_HANDLE h = default;
                h.ptr = page.Start.ptr + ((nuint)idx * m_descriptorSize);
                return h;
            }
        }

        if (!AddPage())
        {
            // The device made no new heap: the caller reports it.
            return default;
        }

        m_currentPage = m_pages.Count - 1;
        return Allocate();
    }

    public void Free(D3D12_CPU_DESCRIPTOR_HANDLE handle)
    {
        foreach (Page page in m_pages)
        {
            if (handle.ptr < page.Start.ptr)
            {
                continue;
            }

            nuint offset = (handle.ptr - page.Start.ptr) / m_descriptorSize;
            if (offset >= m_pageSize)
            {
                continue;
            }

            if (page.Alive[(int)offset] != 0)
            {
                page.Alive[(int)offset] = 0;
                page.Count--;
            }

            return;
        }
    }

    public void Destroy()
    {
        foreach (Page page in m_pages)
        {
            if (page.Heap != null)
            {
                _ = page.Heap->Release();
                page.Heap = null;
            }
        }

        m_pages.Clear();
    }

    private bool AddPage()
    {
        if ((m_device == null) || (m_pageSize == 0))
        {
            return false;
        }

        D3D12_DESCRIPTOR_HEAP_DESC hd = default;
        hd.Type = m_type;
        hd.NumDescriptors = m_pageSize;
        hd.Flags = m_flags;

        ID3D12DescriptorHeap* heap = null;
        Guid iid = ID3D12DescriptorHeap.IID_Guid;
        if (m_device->CreateDescriptorHeap(&hd, &iid, (void**)&heap).Failed)
        {
            return false;
        }

        Page page = new Page
        {
            Heap = heap,
            Start = heap->GetCPUDescriptorHandleForHeapStart(),
            Alive = new byte[m_pageSize],
        };

        m_pages.Add(page);
        return true;
    }

    private sealed class Page
    {
        /// Owned, released in Destroy.
        public ID3D12DescriptorHeap* Heap;

        public D3D12_CPU_DESCRIPTOR_HANDLE Start;

        /// A byte per slot rather than a bit: the Beef's own choice, and the free list is
        /// scanned far more often than it is sized.
        public byte[] Alive = [];

        public uint Count;

        public uint SearchStart;
    }
}
