using System.Collections.Generic;
using Wgpu;

namespace Diligent.RHI.WebGPU;

/// A timeline fence, kept on the CPU.
///
/// WebGPU has no fence object, so the RHI's timeline is emulated: a fenced submit registers a
/// work-done callback that records its value here when the GPU passes that submission, and Wait
/// pumps until the value arrives. Single threaded safe, which is exactly the web model.
///
/// CompletedValue only advances when callbacks are DELIVERED. Wait pumps; anything just
/// watching sees new values after any pump on the same instance.
public sealed unsafe class WebGpuFence : IFence
{
    /// The stand-in for a timeout: wgpu-native's timed waits are unimplemented, so the
    /// iteration guard is what bounds the wait.
    private const uint WaitSpins = 1000000;

    private readonly WGPUInstance* m_instance;
    private readonly WGPUDevice* m_device;
    private ulong m_completed;

    private ulong m_notedValue;
    private ulong m_notedIndex;
    private bool m_hasNote;

    /// Queued callbacks still pointing at this fence. BORROWED: each record is owned by the
    /// callback that will free it.
    private readonly List<WebGpuPendingSignal> m_pending = [];

    public WebGpuFence(WGPUInstance* instance, WGPUDevice* device, ulong initialValue)
    {
        m_instance = instance;
        m_device = device;
        m_completed = initialValue;
    }

    /// Registers a queued record so this fence can sever it when it is destroyed.
    public void AttachPending(WebGpuPendingSignal pending) => m_pending.Add(pending);

    /// Drops a record the callback is about to free.
    public void DetachPending(WebGpuPendingSignal pending) => m_pending.Remove(pending);

    public ulong CompletedValue() => m_completed;

    /// The queue records each fenced submission's wgpu SUBMISSION INDEX here.
    ///
    /// Values are monotonic, so the latest note supersedes for lower values too.
    public void NoteSubmission(ulong value, ulong submissionIndex)
    {
        m_notedValue = value;
        m_notedIndex = submissionIndex;
        m_hasNote = true;
    }

    public bool Wait(ulong value, ulong timeoutNs = ulong.MaxValue)
    {
        if (m_completed >= value)
        {
            return true;
        }

        // The fast path, and the reason NoteSubmission exists: polling on that exact
        // submission index returns when THAT submission retires, immune to unrelated queue
        // state. A presented frame in flight can otherwise starve a blanket poll on Wayland
        // with FIFO present. This is the ONE place a blocking poll is safe, because it is
        // waiting on something specific rather than on the queue at large.
        if (m_hasNote && (m_notedValue >= value) && (m_device != null))
        {
            WebGpuApi.NativeOnly.DevicePollUntil(m_device, ref m_notedIndex);
            SignalFromCallback(m_notedValue);
            m_hasNote = false;
            return true;
        }

        // Work-done callbacks fire on DEVICE polls, and those polls do not block here:
        // blocking on an empty queue can hang forever, which is why the fast path above is the
        // only blocking one.
        for (uint i = 0; (i < WaitSpins) && (m_completed < value); i++)
        {
            WgpuNative.wgpuInstanceProcessEvents(m_instance);
            if (m_completed >= value)
            {
                break;
            }

            if (m_device != null)
            {
                WebGpuApi.NativeOnly.DevicePoll(m_device);
            }

            // On web the callback resolves from a browser microtask that cannot run while this
            // loop spins. Without yielding, the completed value never advances and the loop
            // burns the whole guard walking event maps every frame, which was the dominant web
            // frame cost. A no-op on desktop, where the polls above deliver.
            WebGpuApi.YieldToEventLoop();
        }

        return m_completed >= value;
    }

    /// Only ever advances, callbacks being able to arrive out of order.
    public void SignalFromCallback(ulong value)
    {
        if (value > m_completed)
        {
            m_completed = value;
        }
    }

    /// Severs every undelivered work-done callback still pointing here, so the one that fires
    /// during device teardown does not write through a dead fence.
    ///
    /// Where Beef had a destructor. It MUST be called: the records outlive this object by
    /// design, and a collector that simply forgot the fence would leave them pointing at it.
    public void Destroy()
    {
        foreach (WebGpuPendingSignal pending in m_pending)
        {
            pending.Fence = null;
        }

        m_pending.Clear();
    }
}
