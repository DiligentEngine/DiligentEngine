using System;
using Diligent.Core;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct3D12;

namespace Diligent.RHI.DX12;

/// One command queue, and the fence it uses to answer WaitIdle.
///
/// The internal fence is SEPARATE from any the caller passes to Submit: WaitIdle has to be able
/// to block on this queue without disturbing whatever the caller is tracking, so it signals its
/// own monotonic value and waits on that.
///
/// The queue and its fence are owned here. The device that made it is not.
internal sealed unsafe class DxQueue : IQueue
{
    private const uint Infinite = 0xFFFFFFFF;

    /// Its own timeline, counted by the device's tracker: how the device knows when what a
    /// submission used may be freed.
    private readonly DxQueueTimeline m_timeline = new DxQueueTimeline();

    /// Owned, released in Cleanup.
    private ID3D12CommandQueue* m_queue;

    /// Owned, released in Cleanup.
    private ID3D12Fence* m_internalFence;

    private HANDLE m_fenceEvent;

    private ulong m_fenceValue;

    private float m_tsPeriod = 1.0f;

    /// NOT owned, the device outlives its queues.
    private DxDevice? m_device;

    /// NOT owned.
    private ID3D12Device* m_d3dDevice;

    public DxQueueTimeline Timeline => m_timeline;

    public QueueType QueueType { get; private set; } = QueueType.Graphics;

    public ID3D12CommandQueue* Handle => m_queue;

    public DxDevice? Owner => m_device;

    public Result Initialize(ID3D12Device* device, QueueType type, DxDevice owner)
    {
        ArgumentNullException.ThrowIfNull(owner);

        QueueType = type;
        m_device = owner;
        m_d3dDevice = device;

        D3D12_COMMAND_QUEUE_DESC qd = default;
        qd.Type = DxConversions.ToCommandListType(type);

        ID3D12CommandQueue* queue = null;
        Guid queueIid = ID3D12CommandQueue.IID_Guid;
        if (device->CreateCommandQueue(&qd, &queueIid, (void**)&queue).Failed)
        {
            return ErrorCode.Unknown;
        }

        m_queue = queue;

        ID3D12Fence* fence = null;
        Guid fenceIid = ID3D12Fence.IID_Guid;
        if (device->CreateFence(0, D3D12_FENCE_FLAGS.D3D12_FENCE_FLAG_NONE, &fenceIid,
            (void**)&fence).Failed)
        {
            return ErrorCode.Unknown;
        }

        m_internalFence = fence;
        m_fenceEvent = PInvoke.CreateEvent(null, false, false, (PCWSTR)null);

        if (m_timeline.Initialize(device, owner.Tracker).IsError)
        {
            Console.Error.WriteLine("[RHI] a D3D12 queue's timeline could not be made: what it uses is freed only when the device goes");
        }

        // Timestamps come back in ticks, so the period is what turns them into nanoseconds.
        ulong freq = 0;
        _ = m_queue->GetTimestampFrequency(&freq);
        m_tsPeriod = (freq > 0) ? (1e9f / freq) : 1.0f;
        return Result.Ok;
    }

    public void Submit(ReadOnlySpan<ICommandBuffer> commandBuffers)
    {
        if (commandBuffers.Length == 0)
        {
            return;
        }

        ID3D12CommandList** lists = stackalloc ID3D12CommandList*[commandBuffers.Length];
        for (int i = 0; i < commandBuffers.Length; i++)
        {
            lists[i] = (commandBuffers[i] is DxCommandBuffer dxCb)
                ? (ID3D12CommandList*)dxCb.Handle
                : null;
        }

        m_queue->ExecuteCommandLists((uint)commandBuffers.Length, lists);

        // The queue's timeline after this work; its command buffers' recordings end there.
        ulong submission = m_timeline.Signal(m_queue);
        if ((submission != 0) && (m_timeline.Tracker != null))
        {
            foreach (ICommandBuffer commandBuffer in commandBuffers)
            {
                if (commandBuffer is DxCommandBuffer recorded)
                {
                    m_timeline.Tracker.End(recorded.Recording, m_timeline.Slot, submission);
                    recorded.Recording = 0;
                }
            }
        }

        m_device?.CollectRetired();
    }

    public void Submit(ReadOnlySpan<ICommandBuffer> commandBuffers, IFence signalFence,
        ulong signalValue)
    {
        Submit(commandBuffers);
        if (signalFence is DxFence f)
        {
            _ = m_queue->Signal(f.Handle, signalValue);
        }
    }

    public void Submit(ReadOnlySpan<ICommandBuffer> commandBuffers,
        ReadOnlySpan<IFence> waitFences, ReadOnlySpan<ulong> waitValues, IFence signalFence,
        ulong signalValue)
    {
        // The waits are enqueued BEFORE the work, so they order on the GPU rather than
        // blocking here.
        int count = System.Math.Min(waitFences.Length, waitValues.Length);
        for (int i = 0; i < count; i++)
        {
            if (waitFences[i] is DxFence f)
            {
                _ = m_queue->Wait(f.Handle, waitValues[i]);
            }
        }

        Submit(commandBuffers);

        if (signalFence is DxFence signal)
        {
            _ = m_queue->Signal(signal.Handle, signalValue);
        }
    }

    /// DXGI orders the back buffer against the queue's submissions itself: a frame is a fenced
    /// submit.
    public void SubmitFrame(ReadOnlySpan<ICommandBuffer> commandBuffers, ISwapChain swapChain,
        ReadOnlySpan<IFence> waitFences, ReadOnlySpan<ulong> waitValues, IFence signalFence,
        ulong signalValue) =>
        Submit(commandBuffers, waitFences, waitValues, signalFence, signalValue);

    public void WaitIdle()
    {
        m_fenceValue++;
        _ = m_queue->Signal(m_internalFence, m_fenceValue);

        if (m_internalFence->GetCompletedValue() < m_fenceValue)
        {
            _ = m_internalFence->SetEventOnCompletion(m_fenceValue, m_fenceEvent);
            _ = PInvoke.WaitForSingleObject(m_fenceEvent, Infinite);
        }
    }

    public Result<ITransferBatch> CreateTransferBatch()
    {
        DxTransferBatch batch = new DxTransferBatch();
        if (batch.Initialize(m_d3dDevice, m_queue, QueueType).IsError)
        {
            batch.Destroy();
            return Result<ITransferBatch>.Fail(ErrorCode.Unknown);
        }

        batch.Counters = m_device?.CounterBlock;
        batch.Tables = m_device?.Tables;
        batch.Timeline = m_timeline;
        return Result<ITransferBatch>.Ok(batch);
    }

    public void DestroyTransferBatch(ref ITransferBatch? batch)
    {
        if (batch is DxTransferBatch dx)
        {
            dx.Destroy();
        }

        batch = null;
    }

    public float TimestampPeriod() => m_tsPeriod;

    /// The queue's timestamp and QueryPerformanceCounter read together, the counter turned into
    /// microseconds as the profiler's clock reads it on Windows.
    public bool CalibrateTimestamps(out ulong gpuTimestamp, out long cpuMicroseconds)
    {
        gpuTimestamp = 0;
        cpuMicroseconds = 0;

        ulong gpu = 0;
        ulong cpu = 0;
        if (m_queue->GetClockCalibration(&gpu, &cpu).Failed)
        {
            return false;
        }

        long frequency = 0;
        if (!PInvoke.QueryPerformanceFrequency(&frequency) || (frequency <= 0))
        {
            return false;
        }

        ulong perSecond = (ulong)frequency;
        gpuTimestamp = gpu;

        // Whole seconds and the remainder apart, so the product cannot overflow.
        cpuMicroseconds = (long)((cpu / perSecond * 1000000)
            + (cpu % perSecond * 1000000 / perSecond));
        return true;
    }

    public void Cleanup()
    {
        m_timeline.Cleanup();

        if (m_fenceEvent != default)
        {
            _ = PInvoke.CloseHandle(m_fenceEvent);
            m_fenceEvent = default;
        }

        if (m_internalFence != null)
        {
            _ = m_internalFence->Release();
            m_internalFence = null;
        }

        if (m_queue != null)
        {
            _ = m_queue->Release();
            m_queue = null;
        }
    }
}
