using System;
using Diligent.Core;
using Windows.Win32.Graphics.Direct3D12;

namespace Diligent.RHI.DX12;

/// A queue's own timeline: a fence every submission on the queue signals with the queue's next
/// submission value (the device's SubmissionTracker hands the values out), so the device knows
/// how far the queue has completed and when a retired resource may be freed. The queue's
/// submits and its transfer batches' submits both go through it.
internal sealed unsafe class DxQueueTimeline
{
    /// Owned, released in Cleanup.
    private ID3D12Fence* m_fence;

    public bool IsValid => m_fence != null;

    public int Slot { get; private set; }

    public SubmissionTracker? Tracker { get; private set; }

    /// How far the queue has completed.
    public ulong Completed => (m_fence != null) ? m_fence->GetCompletedValue() : 0;

    public Result Initialize(ID3D12Device* device, SubmissionTracker tracker)
    {
        ID3D12Fence* fence = null;
        Guid iid = ID3D12Fence.IID_Guid;
        if (device->CreateFence(0, D3D12_FENCE_FLAGS.D3D12_FENCE_FLAG_NONE, &iid,
            (void**)&fence).Failed)
        {
            m_fence = null;
            return ErrorCode.Unknown;
        }

        m_fence = fence;
        Tracker = tracker;
        Slot = tracker.AddQueue();
        return Result.Ok;
    }

    public void Cleanup()
    {
        if (m_fence != null)
        {
            _ = m_fence->Release();
            m_fence = null;
        }
    }

    /// Takes the queue's next value and signals it on `queue` after the work just executed
    /// there; 0 when the timeline is not made.
    public ulong Signal(ID3D12CommandQueue* queue)
    {
        if ((m_fence == null) || (Tracker == null))
        {
            return 0;
        }

        ulong value = Tracker.NextSubmission(Slot);
        if (queue->Signal(m_fence, value).Failed)
        {
            // From the CPU: nothing waits on it for ever.
            _ = m_fence->Signal(value);
        }

        return value;
    }
}
