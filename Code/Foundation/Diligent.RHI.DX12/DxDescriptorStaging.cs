using System;
using System.Collections.Generic;
using Diligent.Core.Logging;
using Windows.Win32.Graphics.Direct3D12;

namespace Diligent.RHI.DX12;

/// Copies a bind group's descriptors from the CPU heap into the shader visible one.
///
/// D3D12 can only sample descriptors from a SHADER VISIBLE heap, and those are small, so a bind
/// group's descriptors live in a big CPU heap and are copied in for the frame that uses them.
/// This is the bump allocator over that copy, per command pool.
///
/// Runs are DEDUPLICATED within a cycle. A bind group is immutable after creation, so binding
/// the same group in fifty draws should cost one staged copy, not fifty.
///
/// It owns no heap. Both belong to the device; what it owns is the BLOCKS it has taken out of
/// the shader visible one, which Destroy hands back.
internal sealed unsafe class DxDescriptorStaging
{
    /// Bound on the dedup cache's linear scan; runs beyond it stage without caching.
    private const int MaxDedupEntries = 256;

    private readonly List<RetiredBlock> m_retiredBlocks = [];

    /// Dedup cache, cleared each Reset.
    private readonly List<StagedRun> m_staged = [];

    /// NOT owned, the device's.
    private DxGpuDescriptorHeap? m_cpuHeap;

    /// NOT owned, the device's.
    private DxGpuDescriptorHeap? m_gpuHeap;

    /// NOT owned.
    private ID3D12Device* m_device;

    private D3D12_DESCRIPTOR_HEAP_TYPE m_heapType =
        D3D12_DESCRIPTOR_HEAP_TYPE.D3D12_DESCRIPTOR_HEAP_TYPE_CBV_SRV_UAV;

    private int m_blockOffset = -1;

    private uint m_capacity;

    private uint m_current;

    private bool m_failLogged;

    public void Initialize(DxGpuDescriptorHeap cpuHeap, DxGpuDescriptorHeap gpuHeap,
        ID3D12Device* device, D3D12_DESCRIPTOR_HEAP_TYPE heapType, uint initialCapacity)
    {
        m_cpuHeap = cpuHeap;
        m_gpuHeap = gpuHeap;
        m_device = device;
        m_heapType = heapType;
        m_capacity = initialCapacity;
    }

    /// Copy `count` descriptors from `srcOffset` in the CPU heap into staging, and answer where
    /// they landed in the shader visible heap. -1 when the heap is exhausted.
    public int CopyFrom(uint srcOffset, uint count)
    {
        if ((count == 0) || (m_gpuHeap == null) || (m_cpuHeap == null))
        {
            return -1;
        }

        // Already staged this cycle? Bind groups are immutable, so the old copy still stands.
        foreach (StagedRun e in m_staged)
        {
            if ((e.SrcOffset == srcOffset) && (e.Count == count))
            {
                return e.StagedOffset;
            }
        }

        // The block is taken on first use rather than at construction, so a pool that never
        // binds anything costs no heap space.
        if (m_blockOffset < 0)
        {
            m_blockOffset = m_gpuHeap.Allocate(m_capacity);
            if (m_blockOffset < 0)
            {
                LogExhausted();
                return -1;
            }

            m_current = 0;
        }

        // Out of room: retire this block and take a bigger one. The retired block cannot be
        // freed yet because draws already recorded still point into it; Reset frees it once the
        // pool recycles behind a fence.
        if (m_current + count > m_capacity)
        {
            uint newCap = System.Math.Max(m_capacity * 2, m_current + count);
            int newBlock = m_gpuHeap.Allocate(newCap);
            if (newBlock < 0)
            {
                LogExhausted();
                return -1;
            }

            m_retiredBlocks.Add(new RetiredBlock
            {
                Offset = m_blockOffset,
                Capacity = m_capacity,
            });

            m_blockOffset = newBlock;
            m_capacity = newCap;
            m_current = 0;
        }

        uint dstOffset = (uint)m_blockOffset + m_current;
        m_device->CopyDescriptorsSimple(count, m_gpuHeap.GetCpuHandle(dstOffset),
            m_cpuHeap.GetCpuHandle(srcOffset), m_heapType);
        m_current += count;

        if (m_staged.Count < MaxDedupEntries)
        {
            m_staged.Add(new StagedRun
            {
                SrcOffset = srcOffset,
                Count = count,
                StagedOffset = (int)dstOffset,
            });
        }

        return (int)dstOffset;
    }

    /// Rewind. Called when the command pool resets, which is after its fence has been waited
    /// on, so everything staged is known to be finished with.
    public void Reset()
    {
        m_current = 0;

        // The prior cycle's staged copies are gone once the pool recycles.
        m_staged.Clear();
        m_failLogged = false;

        foreach (RetiredBlock b in m_retiredBlocks)
        {
            m_gpuHeap?.Free((uint)b.Offset, b.Capacity);
        }

        m_retiredBlocks.Clear();
    }

    public void Destroy()
    {
        if (m_blockOffset >= 0)
        {
            m_gpuHeap?.Free((uint)m_blockOffset, m_capacity);
            m_blockOffset = -1;
        }

        foreach (RetiredBlock b in m_retiredBlocks)
        {
            m_gpuHeap?.Free((uint)b.Offset, b.Capacity);
        }

        m_retiredBlocks.Clear();
    }

    /// A silent staging failure leaves the PREVIOUS root descriptor table bound, so draws
    /// sample stale, and later recycled, descriptors: flickering at best and a device hang at
    /// worst. Say so once per cycle, so exhaustion is never silent and never a wall of text.
    private void LogExhausted()
    {
        if (m_failLogged)
        {
            return;
        }

        m_failLogged = true;
        GlobalLogger.Log(LogLevel.Error,
            $"DxDescriptorStaging: shader visible descriptor heap exhausted (type "
                + $"{(int)m_heapType}), so bind groups will go stale this frame");
    }

    private struct RetiredBlock
    {
        public int Offset;

        public uint Capacity;
    }

    private struct StagedRun
    {
        public uint SrcOffset;

        public uint Count;

        public int StagedOffset;
    }
}
