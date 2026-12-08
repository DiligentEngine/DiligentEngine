using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Logging;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct3D12;
using Windows.Win32.Graphics.Dxgi.Common;

namespace Diligent.RHI.DX12;

/// One shot uploads: a command list of its own, and the staging buffers feeding it.
///
/// Every write allocates an UPLOAD heap buffer, copies into it, and records a GPU copy out of
/// it. Those staging buffers cannot be released until the GPU has read them, which is what
/// separates the two submits: Submit waits on its own fence and frees them, while SubmitAsync
/// signals the caller's fence and leaves them, so the caller must wait and then call Reset.
///
/// The list, allocator, fence and every staging buffer are owned here.
internal sealed unsafe class DxTransferBatch : ITransferBatch
{
    private const uint Infinite = 0xFFFFFFFF;

    /// Owned, each released.
    private readonly List<nint> m_stagingBuffers = [];

    /// NOT owned.
    private ID3D12Device* m_device;

    /// NOT owned, the queue that made this.
    private ID3D12CommandQueue* m_queue;

    /// Owned.
    private ID3D12CommandAllocator* m_allocator;

    /// Owned.
    private ID3D12GraphicsCommandList* m_cmdList;

    /// Owned.
    private ID3D12Fence* m_fence;

    private HANDLE m_fenceEvent;

    private ulong m_fenceValue;

    private bool m_isRecording;

    /// Open from its first recorded write to its submit (or Reset, or its end): the writes name
    /// their destinations as they are recorded.
    private ulong m_recording;

    /// The device's counts, BORROWED; null counts nothing.
    public DeviceCounterBlock? Counters { get; set; }

    /// The device's buffers (its writes look their destinations up as they record). BORROWED.
    public DxTables? Tables { get; set; }

    /// The device's queue's timeline, which its submissions signal like the queue's own.
    public DxQueueTimeline? Timeline { get; set; }

    public Result Initialize(ID3D12Device* device, ID3D12CommandQueue* queue,
        QueueType queueType)
    {
        m_device = device;
        m_queue = queue;

        D3D12_COMMAND_LIST_TYPE listType = DxConversions.ToCommandListType(queueType);

        ID3D12CommandAllocator* allocator = null;
        Guid allocIid = ID3D12CommandAllocator.IID_Guid;
        HRESULT hr = device->CreateCommandAllocator(listType, &allocIid, (void**)&allocator);
        if (hr.Failed)
        {
            GlobalLogger.Log(LogLevel.Error, $"DxTransferBatch: CreateCommandAllocator failed (0x{(uint)hr.Value:X8})");
            return ErrorCode.Unknown;
        }

        m_allocator = allocator;

        ID3D12GraphicsCommandList* cmdList = null;
        Guid listIid = ID3D12GraphicsCommandList.IID_Guid;
        hr = device->CreateCommandList(0, listType, m_allocator, null, &listIid,
            (void**)&cmdList);
        if (hr.Failed)
        {
            GlobalLogger.Log(LogLevel.Error, $"DxTransferBatch: CreateCommandList failed (0x{(uint)hr.Value:X8})");
            return ErrorCode.Unknown;
        }

        m_cmdList = cmdList;

        // A new command list arrives OPEN, so it is closed until there is something to record.
        _ = m_cmdList->Close();

        ID3D12Fence* fence = null;
        Guid fenceIid = ID3D12Fence.IID_Guid;
        hr = device->CreateFence(0, D3D12_FENCE_FLAGS.D3D12_FENCE_FLAG_NONE, &fenceIid,
            (void**)&fence);
        if (hr.Failed)
        {
            GlobalLogger.Log(LogLevel.Error, $"DxTransferBatch: CreateFence failed (0x{(uint)hr.Value:X8})");
            return ErrorCode.Unknown;
        }

        m_fence = fence;
        m_fenceEvent = PInvoke.CreateEvent(null, false, false, (PCWSTR)null);
        m_fenceValue = 0;
        return Result.Ok;
    }

    public void WriteBuffer(BufferHandle dst, ulong dstOffset, ReadOnlySpan<byte> data)
    {
        DxBuffer? dxDst = DxTables.LookUp(Tables, dst);
        if ((dxDst == null) || (data.Length == 0))
        {
            return;
        }

        Counters?.Transfer((ulong)data.Length);

        EnsureRecording();

        ulong stagingSize = (ulong)data.Length;
        ID3D12Resource* staging = CreateStaging(stagingSize);
        if (staging == null)
        {
            return;
        }

        void* mapped = null;
        _ = staging->Map(0, null, &mapped);
        data.CopyTo(new Span<byte>(mapped, data.Length));
        staging->Unmap(0, null);

        m_cmdList->CopyBufferRegion(dxDst.Handle, dstOffset, staging, 0, stagingSize);
    }

    public void WriteTexture(TextureHandle dst, ReadOnlySpan<byte> data,
        TextureDataLayout layout, Extent3D extent, uint mipLevel = 0, uint arrayLayer = 0)
    {
        DxTexture? dxTex = DxTables.LookUp(Tables, dst);
        if ((dxTex == null) || (data.Length == 0))
        {
            return;
        }

        Counters?.Transfer((ulong)data.Length);

        EnsureRecording();

        // D3D12 wants each row of a copy source 256 byte aligned, which the caller's data
        // almost never is, so the staging copy re-pitches it row by row.
        uint alignedRowPitch = (layout.BytesPerRow + 255) & ~(uint)255;
        uint rowsPerImage = (layout.RowsPerImage > 0) ? layout.RowsPerImage : extent.Height;
        ulong stagingSize = (ulong)alignedRowPitch * rowsPerImage * extent.Depth;

        ID3D12Resource* staging = CreateStaging(stagingSize);
        if (staging == null)
        {
            return;
        }

        void* mapped = null;
        _ = staging->Map(0, null, &mapped);

        Span<byte> dstSpan = new Span<byte>(mapped, (int)stagingSize);
        for (uint z = 0; z < extent.Depth; z++)
        {
            for (uint row = 0; row < rowsPerImage; row++)
            {
                int srcStart = (int)(layout.Offset
                    + (((z * rowsPerImage) + row) * layout.BytesPerRow));
                int dstStart = (int)(((z * rowsPerImage) + row) * alignedRowPitch);

                // Clamped rather than trusted: the Beef read BytesPerRow from the caller's
                // span whatever its length, so a short span walked off the end of it.
                int length = (int)System.Math.Min(layout.BytesPerRow,
                    (uint)System.Math.Max(data.Length - srcStart, 0));
                if (length <= 0)
                {
                    continue;
                }

                data.Slice(srcStart, length).CopyTo(dstSpan[dstStart..]);
            }
        }

        staging->Unmap(0, null);

        // Through the shared helper rather than an ALL_SUBRESOURCES barrier built from the
        // current state: that is only valid while the texture is uniform, and re-uploading one
        // mip of a texture that has been through mip generation, which leaves per subresource
        // tracking behind, would otherwise carry a stale before state and be rejected.
        DxTexture.TransitionWhole(m_cmdList, dxTex,
            D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COPY_DEST);

        uint subresource = mipLevel + (arrayLayer * dxTex.Desc.MipLevelCount);

        D3D12_TEXTURE_COPY_LOCATION srcLoc = default;
        srcLoc.pResource = staging;
        srcLoc.Type =
            D3D12_TEXTURE_COPY_TYPE.D3D12_TEXTURE_COPY_TYPE_PLACED_FOOTPRINT;
        srcLoc.PlacedFootprint.Offset = 0;
        srcLoc.PlacedFootprint.Footprint.Format =
            DxConversions.ToDxgiFormat(dxTex.Desc.Format);
        srcLoc.PlacedFootprint.Footprint.Width = extent.Width;
        srcLoc.PlacedFootprint.Footprint.Height = extent.Height;
        srcLoc.PlacedFootprint.Footprint.Depth = extent.Depth;
        srcLoc.PlacedFootprint.Footprint.RowPitch = alignedRowPitch;

        D3D12_TEXTURE_COPY_LOCATION dstLoc = default;
        dstLoc.pResource = dxTex.Handle;
        dstLoc.Type =
            D3D12_TEXTURE_COPY_TYPE.D3D12_TEXTURE_COPY_TYPE_SUBRESOURCE_INDEX;
        dstLoc.SubresourceIndex = subresource;

        m_cmdList->CopyTextureRegion(&dstLoc, 0, 0, 0, &srcLoc, null);

        // Back to common, which is the resting state the rest of the backend assumes.
        DxTexture.TransitionWhole(m_cmdList, dxTex,
            D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_COMMON);
    }

    public Result Submit()
    {
        if (!m_isRecording)
        {
            return Result.Ok;
        }

        _ = m_cmdList->Close();
        m_isRecording = false;

        ID3D12CommandList* list = (ID3D12CommandList*)m_cmdList;
        m_queue->ExecuteCommandLists(1, &list);
        Submitted();

        // Waits here, which is what makes it safe to free the staging buffers below.
        m_fenceValue++;
        _ = m_queue->Signal(m_fence, m_fenceValue);
        if (m_fence->GetCompletedValue() < m_fenceValue)
        {
            _ = m_fence->SetEventOnCompletion(m_fenceValue, m_fenceEvent);
            _ = PInvoke.WaitForSingleObject(m_fenceEvent, Infinite);
        }

        ReleaseStagingBuffers();
        return Result.Ok;
    }

    public Result SubmitAsync(IFence fence, ulong signalValue)
    {
        if (!m_isRecording)
        {
            return Result.Ok;
        }

        _ = m_cmdList->Close();
        m_isRecording = false;

        ID3D12CommandList* list = (ID3D12CommandList*)m_cmdList;
        m_queue->ExecuteCommandLists(1, &list);
        Submitted();

        if (fence is DxFence dxFence)
        {
            _ = m_queue->Signal(dxFence.Handle, signalValue);
        }

        // The staging buffers STAY, because the GPU has not read them yet. The caller waits on
        // the fence and then calls Reset.
        return Result.Ok;
    }

    public void Reset()
    {
        DiscardRecording();
        ReleaseStagingBuffers();
    }

    public void Destroy()
    {
        DiscardRecording();
        ReleaseStagingBuffers();

        if (m_fenceEvent != default)
        {
            _ = PInvoke.CloseHandle(m_fenceEvent);
            m_fenceEvent = default;
        }

        if (m_fence != null)
        {
            _ = m_fence->Release();
            m_fence = null;
        }

        if (m_cmdList != null)
        {
            _ = m_cmdList->Release();
            m_cmdList = null;
        }

        if (m_allocator != null)
        {
            _ = m_allocator->Release();
            m_allocator = null;
        }
    }

    /// An upload heap buffer of `size`, already tracked for release. Null on failure.
    private ID3D12Resource* CreateStaging(ulong size)
    {
        D3D12_HEAP_PROPERTIES heapProps = default;
        heapProps.Type = D3D12_HEAP_TYPE.D3D12_HEAP_TYPE_UPLOAD;

        D3D12_RESOURCE_DESC rd = default;
        rd.Dimension = D3D12_RESOURCE_DIMENSION.D3D12_RESOURCE_DIMENSION_BUFFER;
        rd.Width = size;
        rd.Height = 1;
        rd.DepthOrArraySize = 1;
        rd.MipLevels = 1;
        rd.Format = DXGI_FORMAT.DXGI_FORMAT_UNKNOWN;
        rd.SampleDesc.Count = 1;
        rd.SampleDesc.Quality = 0;
        rd.Layout = D3D12_TEXTURE_LAYOUT.D3D12_TEXTURE_LAYOUT_ROW_MAJOR;
        rd.Flags = D3D12_RESOURCE_FLAGS.D3D12_RESOURCE_FLAG_NONE;

        ID3D12Resource* staging = null;
        Guid iid = ID3D12Resource.IID_Guid;
        if (m_device->CreateCommittedResource(&heapProps,
            D3D12_HEAP_FLAGS.D3D12_HEAP_FLAG_NONE, &rd,
            D3D12_RESOURCE_STATES.D3D12_RESOURCE_STATE_GENERIC_READ, null, &iid,
            (void**)&staging).Failed)
        {
            return null;
        }

        m_stagingBuffers.Add((nint)staging);
        return staging;
    }

    /// The queue's timeline signalled after the batch's work, and its recording ended there.
    private void Submitted()
    {
        if (Timeline == null)
        {
            return;
        }

        ulong value = Timeline.Signal(m_queue);
        if ((Timeline.Tracker != null) && (value != 0))
        {
            Timeline.Tracker.End(m_recording, Timeline.Slot, value);
        }

        m_recording = 0;
    }

    private void DiscardRecording()
    {
        Timeline?.Tracker?.End(m_recording);
        m_recording = 0;
    }

    private void EnsureRecording()
    {
        if ((m_recording == 0) && (Timeline?.Tracker != null))
        {
            m_recording = Timeline.Tracker.Begin();
        }

        if (!m_isRecording)
        {
            _ = m_allocator->Reset();
            _ = m_cmdList->Reset(m_allocator, null);
            m_isRecording = true;
        }
    }

    private void ReleaseStagingBuffers()
    {
        foreach (nint s in m_stagingBuffers)
        {
            _ = ((ID3D12Resource*)s)->Release();
        }

        m_stagingBuffers.Clear();
    }
}
