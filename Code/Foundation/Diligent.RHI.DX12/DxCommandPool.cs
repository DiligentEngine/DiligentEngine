using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Logging;
using Windows.Win32.Graphics.Direct3D12;

namespace Diligent.RHI.DX12;

/// One command allocator, the encoders recording into it, and the descriptor staging they
/// share.
///
/// OWNERSHIP is the job here. The pool owns its allocator, the command buffers its encoders
/// finished, the bundle encoders minted from it, and the staging. Everything it owns is given
/// up on Reset, which is only ever called once the pool's fence has been waited on, so nothing
/// the GPU is still reading is freed.
internal sealed unsafe class DxCommandPool : ICommandPool
{
    /// Owned, freed on Reset.
    private readonly List<DxCommandBuffer> m_trackedBuffers = [];

    /// Likewise.
    private readonly List<DxRenderBundleEncoder> m_trackedBundleEncoders = [];

    /// The recordings this pool began (its encoders', its bundles'): each ends at its submit,
    /// or at the pool's next Reset or its end if it is never submitted. Until then a buffer
    /// destroyed after it began waits.
    private readonly List<ulong> m_recordings = [];

    private readonly DxDescriptorStaging m_srvStaging = new DxDescriptorStaging();

    /// NOT owned.
    private DxDevice? m_device;

    /// NOT owned.
    private ID3D12Device* m_d3dDevice;

    /// Owned.
    private ID3D12CommandAllocator* m_allocator;

    private D3D12_COMMAND_LIST_TYPE m_type =
        D3D12_COMMAND_LIST_TYPE.D3D12_COMMAND_LIST_TYPE_DIRECT;

    /// Encoders created whose Finish has not run. Reset cannot be safe while any is open.
    private int m_unfinishedEncoders;

    /// The pool's bundles' one recording, open until Reset (any later command buffer may
    /// execute a bundle).
    private ulong m_bundleRecording;

    public ID3D12CommandAllocator* Handle => m_allocator;

    public DxDevice? OwnerDevice => m_device;

    public DxDescriptorStaging SrvStaging => m_srvStaging;

    public Result Initialize(DxDevice device, ID3D12Device* d3dDevice, QueueType queueType)
    {
        ArgumentNullException.ThrowIfNull(device);

        m_device = device;
        m_d3dDevice = d3dDevice;
        m_type = DxConversions.ToCommandListType(queueType);

        ID3D12CommandAllocator* allocator = null;
        Guid iid = ID3D12CommandAllocator.IID_Guid;
        if (d3dDevice->CreateCommandAllocator(m_type, &iid, (void**)&allocator).Failed)
        {
            return ErrorCode.Unknown;
        }

        m_allocator = allocator;

        // Only the SRV heap is staged. The shader visible SAMPLER heap is capped at 2048 by
        // D3D12, which cannot fit per pool staging blocks, so sampler tables are baked into it
        // once at bind group creation instead.
        m_srvStaging.Initialize(device.CpuSrvHeap, device.GpuSrvHeap, d3dDevice,
            D3D12_DESCRIPTOR_HEAP_TYPE.D3D12_DESCRIPTOR_HEAP_TYPE_CBV_SRV_UAV, 1024);

        return Result.Ok;
    }

    public Result<ICommandEncoder> CreateEncoder()
    {
        if (m_device == null)
        {
            return Result<ICommandEncoder>.Fail(ErrorCode.Unknown);
        }

        ID3D12GraphicsCommandList* cmdList = null;
        Guid iid = ID3D12GraphicsCommandList.IID_Guid;
        if (m_d3dDevice->CreateCommandList(0, m_type, m_allocator, null, &iid,
            (void**)&cmdList).Failed)
        {
            return Result<ICommandEncoder>.Fail(ErrorCode.Unknown);
        }

        DxRenderPassContext rpeCtx = default;
        rpeCtx.CmdList = cmdList;
        rpeCtx.SrvStaging = m_srvStaging;
        rpeCtx.GpuSrvHeap = m_device.GpuSrvHeap;
        rpeCtx.GpuSamplerHeap = m_device.GpuSamplerHeap;
        rpeCtx.DrawSig = m_device.DrawSignature;
        rpeCtx.DrawIndexedSig = m_device.DrawIndexedSignature;
        rpeCtx.DispatchMeshSig = m_device.DispatchMeshSignature;
        rpeCtx.Counters = m_device.CounterBlock;
        rpeCtx.Tables = m_device.Tables;

        DxComputePassContext cpeCtx = default;
        cpeCtx.CmdList = cmdList;
        cpeCtx.SrvStaging = m_srvStaging;
        cpeCtx.GpuSrvHeap = m_device.GpuSrvHeap;
        cpeCtx.GpuSamplerHeap = m_device.GpuSamplerHeap;
        cpeCtx.DispatchSig = m_device.DispatchSignature;
        cpeCtx.Counters = m_device.CounterBlock;
        cpeCtx.Tables = m_device.Tables;

        DxCommandEncoder enc = new DxCommandEncoder(m_device, cmdList, this, rpeCtx, cpeCtx)
        {
            Recording = BeginRecording(),
        };

        // Balanced by Finish closing the list.
        m_unfinishedEncoders++;
        return Result<ICommandEncoder>.Ok(enc);
    }

    public void DestroyEncoder(ref ICommandEncoder? encoder) => encoder = null;

    public IRenderBundleEncoder? CreateRenderBundleEncoder(RenderBundleDesc desc)
    {
        if (m_device == null)
        {
            return null;
        }

        // A bundle records into its OWN bundle type allocator and list, so the pool's primary
        // allocator is untouched and no open encoder is needed.
        ID3D12CommandAllocator* alloc = null;
        Guid allocIid = ID3D12CommandAllocator.IID_Guid;
        if (m_d3dDevice->CreateCommandAllocator(
            D3D12_COMMAND_LIST_TYPE.D3D12_COMMAND_LIST_TYPE_BUNDLE, &allocIid,
            (void**)&alloc).Failed)
        {
            return null;
        }

        ID3D12GraphicsCommandList* list = null;
        Guid listIid = ID3D12GraphicsCommandList.IID_Guid;
        if (m_d3dDevice->CreateCommandList(0,
            D3D12_COMMAND_LIST_TYPE.D3D12_COMMAND_LIST_TYPE_BUNDLE, alloc, null, &listIid,
            (void**)&list).Failed)
        {
            _ = alloc->Release();
            return null;
        }

        // A bundle's descriptor heaps must MATCH the executing list's at ExecuteBundle time,
        // and both use the device's two shader visible heaps.
        ID3D12DescriptorHeap** heaps = stackalloc ID3D12DescriptorHeap*[2];
        heaps[0] = m_device.GpuSrvHeap.Heap;
        heaps[1] = m_device.GpuSamplerHeap.Heap;
        list->SetDescriptorHeaps(2, heaps);

        DxRenderPassContext ctx = default;
        ctx.CmdList = list;
        ctx.SrvStaging = m_srvStaging;
        ctx.GpuSrvHeap = m_device.GpuSrvHeap;
        ctx.GpuSamplerHeap = m_device.GpuSamplerHeap;
        ctx.DrawSig = m_device.DrawSignature;
        ctx.DrawIndexedSig = m_device.DrawIndexedSignature;
        ctx.DispatchMeshSig = m_device.DispatchMeshSignature;
        ctx.Tables = m_device.Tables;

        if (m_bundleRecording == 0)
        {
            m_bundleRecording = BeginRecording();
        }

        DxRenderBundleEncoder enc = new DxRenderBundleEncoder(ctx, list, alloc);

        // Pool owned, freed on Reset behind the fence.
        m_trackedBundleEncoders.Add(enc);
        return enc;
    }

    public void Reset()
    {
        // The contract is that every encoder has Finished, closing its list, before Reset.
        // D3D12 cannot reset an allocator while one of its lists is recording, so say so here
        // rather than leave a cryptic driver error.
        if (m_unfinishedEncoders != 0)
        {
            GlobalLogger.Log(LogLevel.Error, $"DxCommandPool.Reset: {m_unfinishedEncoders} encoder(s) still recording, so the allocator reset will fail");
        }

        DiscardRecordings();
        ReleaseCommandBuffers();

        // Bundles minted this cycle die at the frame boundary, which the fence guards.
        ReleaseBundleEncoders();

        // The GPU is done, so the staging bump pointers can go back to the start.
        m_srvStaging.Reset();
        _ = m_allocator->Reset();
    }

    public void Cleanup()
    {
        DiscardRecordings();
        ReleaseCommandBuffers();
        ReleaseBundleEncoders();
        m_srvStaging.Destroy();

        if (m_allocator != null)
        {
            _ = m_allocator->Release();
            m_allocator = null;
        }
    }

    /// Called by an encoder's Finish, which hands its command buffer to the pool to own.
    public void TrackCommandBuffer(DxCommandBuffer cb) => m_trackedBuffers.Add(cb);

    /// Called by an encoder's Finish: its list is now closed.
    public void MarkEncoderFinished()
    {
        if (m_unfinishedEncoders > 0)
        {
            m_unfinishedEncoders--;
        }
    }

    /// A recording this pool began.
    private ulong BeginRecording()
    {
        ulong recording = m_device!.Tracker.Begin();
        m_recordings.Add(recording);
        return recording;
    }

    /// Ends every recording this pool began that nothing submitted (ending a submitted one
    /// again does nothing).
    private void DiscardRecordings()
    {
        foreach (ulong recording in m_recordings)
        {
            m_device?.Tracker.End(recording);
        }

        m_recordings.Clear();
        m_bundleRecording = 0;
    }

    private void ReleaseCommandBuffers()
    {
        foreach (DxCommandBuffer cb in m_trackedBuffers)
        {
            cb.Release();
        }

        m_trackedBuffers.Clear();
    }

    private void ReleaseBundleEncoders()
    {
        foreach (DxRenderBundleEncoder e in m_trackedBundleEncoders)
        {
            e.Cleanup();
        }

        m_trackedBundleEncoders.Clear();
    }
}
