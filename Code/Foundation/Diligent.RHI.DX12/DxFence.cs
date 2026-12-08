using System;
using Diligent.Core;
using Diligent.Core.Logging;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct3D12;

namespace Diligent.RHI.DX12;

/// An ID3D12Fence, which is what the RHI's fence is.
///
/// D3D12 fences are already MONOTONIC COUNTERS rather than binary, so one object orders many
/// submissions and a waiter names the value it cares about. That is the same shape the Vulkan
/// backend gets from a timeline semaphore.
///
/// The win32 EVENT beside it is how a wait blocks: D3D12 has no wait call of its own, it
/// signals an event at a value and the caller waits on that.
internal sealed unsafe class DxFence : IFence
{
    /// What WaitForSingleObject takes for "no timeout", and what a nanosecond timeout of
    /// ulong.MaxValue means.
    private const uint Infinite = 0xFFFFFFFF;

    private ID3D12Fence* m_fence;

    private HANDLE m_event;

    public ID3D12Fence* Handle => m_fence;

    public Result Initialize(ID3D12Device* device, ulong initialValue)
    {
        ID3D12Fence* fence = null;
        Guid iid = ID3D12Fence.IID_Guid;
        HRESULT hr = device->CreateFence(initialValue,
            D3D12_FENCE_FLAGS.D3D12_FENCE_FLAG_NONE, &iid, (void**)&fence);

        if (hr.Failed)
        {
            GlobalLogger.Log(LogLevel.Error, $"DxFence: CreateFence failed (0x{(uint)hr.Value:X8})");
            return ErrorCode.Unknown;
        }

        m_fence = fence;
        m_event = PInvoke.CreateEvent(null, false, false, (PCWSTR)null);
        return Result.Ok;
    }

    public void Cleanup()
    {
        if (m_event != default)
        {
            _ = PInvoke.CloseHandle(m_event);
            m_event = default;
        }

        if (m_fence != null)
        {
            _ = m_fence->Release();
            m_fence = null;
        }
    }

    /// Enqueue a signal of `value` ON THE QUEUE, which is how the fence advances: the value
    /// lands when the GPU reaches that point in the queue, not when this returns.
    public void Signal(ID3D12CommandQueue* queue, ulong value) =>
        _ = queue->Signal(m_fence, value);

    public ulong CompletedValue() => m_fence->GetCompletedValue();

    /// Returns whether the value was reached. False is a TIMEOUT, not an error, and leaves the
    /// fence perfectly usable.
    public bool Wait(ulong value, ulong timeoutNs = ulong.MaxValue)
    {
        if (m_fence->GetCompletedValue() >= value)
        {
            return true;
        }

        _ = m_fence->SetEventOnCompletion(value, m_event);
        uint timeoutMs = (timeoutNs == ulong.MaxValue) ? Infinite : (uint)(timeoutNs / 1000000);
        return PInvoke.WaitForSingleObject(m_event, timeoutMs) == WAIT_EVENT.WAIT_OBJECT_0;
    }
}
