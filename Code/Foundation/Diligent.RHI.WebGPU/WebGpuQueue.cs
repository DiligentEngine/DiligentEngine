using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Diligent.Core;
using Wgpu;

namespace Diligent.RHI.WebGPU;

/// A queue, over the device's single one.
///
/// WebGPU exposes exactly ONE queue per device. The RHI models graphics, compute and transfer
/// queues, so the device hands out three thin wrappers that all funnel into that one: correct
/// by construction, there being a single timeline, and still the shape a caller asking for a
/// specific queue type expects.
public sealed unsafe class WebGpuQueue : IQueue
{
    /// The device's tables, BORROWED: a handle is looked up as it is recorded.
    public WebGpuTables? Tables;

    /// The device's counts, BORROWED, which its transfer batches bump.
    public DeviceCounterBlock? Counters;

    /// How many command buffers go per submit. Batched and flushed when full, so a long list
    /// costs a bounded number of calls.
    private const int SubmitBatch = 16;

    private WGPUInstance* m_instance;
    private WGPUDevice* m_device;
    private WGPUQueue* m_queue;
    private QueueType m_type;

    /// BORROWED, owned by the device.
    private WebGpuBufferRegistry? m_bufferRegistry;

    private readonly List<WebGpuTransferBatch> m_batches = [];

    public QueueType QueueType => m_type;

    public WGPUQueue* Handle => m_queue;

    public void Initialize(WGPUInstance* instance, WGPUDevice* device, WGPUQueue* queue,
        QueueType type, WebGpuBufferRegistry bufferRegistry)
    {
        m_instance = instance;
        m_device = device;
        m_queue = queue;
        m_type = type;
        m_bufferRegistry = bufferRegistry;
    }

    public void Submit(ReadOnlySpan<ICommandBuffer> commandBuffers) =>
        SubmitInternal(commandBuffers);

    public void Submit(ReadOnlySpan<ICommandBuffer> commandBuffers, IFence signalFence,
        ulong signalValue)
    {
        ulong index = SubmitInternal(commandBuffers);
        NoteAndSignal(signalFence, signalValue, index);
    }

    public void Submit(ReadOnlySpan<ICommandBuffer> commandBuffers,
        ReadOnlySpan<IFence> waitFences, ReadOnlySpan<ulong> waitValues, IFence signalFence,
        ulong signalValue)
    {
        // ONE queue, one timeline: anything already submitted here is ordered before this
        // submission, so a same queue wait is satisfied by construction. A cross queue wait
        // cannot exist, there being no second queue. Waiting on the CPU deadlocks nothing but
        // costs latency, and the values are still honoured for fences an earlier submission
        // signalled.
        int count = System.Math.Min(waitFences.Length, waitValues.Length);
        for (int i = 0; i < count; i++)
        {
            if (waitFences[i] is WebGpuFence fence)
            {
                _ = fence.Wait(waitValues[i], 0);
            }
        }

        ulong index = SubmitInternal(commandBuffers);
        NoteAndSignal(signalFence, signalValue, index);
    }

    /// WebGPU orders the surface's texture against the queue itself: a frame is a fenced
    /// submit.
    public void SubmitFrame(ReadOnlySpan<ICommandBuffer> commandBuffers, ISwapChain swapChain,
        ReadOnlySpan<IFence> waitFences, ReadOnlySpan<ulong> waitValues, IFence signalFence,
        ulong signalValue) =>
        Submit(commandBuffers, waitFences, waitValues, signalFence, signalValue);

    public void WaitIdle()
    {
        // The same heap record and orphan on timeout the fence uses: a pump that gives up
        // leaves the callback registered, and it must not write through a frame that is gone
        // by the time a later ProcessEvents delivers it.
        WorkDoneRequest request = new WorkDoneRequest();
        GCHandle handle = GCHandle.Alloc(request);

        WGPUQueueWorkDoneCallbackInfo info = new WGPUQueueWorkDoneCallbackInfo
        {
            mode = WebGpuApi.CallbackMode,
            callback = &OnWorkDone,
            userdata1 = (void*)GCHandle.ToIntPtr(handle),
        };

        WgpuNative.wgpuQueueOnSubmittedWorkDone(m_queue, info);

        bool done = request.Done;
        _ = WebGpuApi.PumpUntilDevice(m_instance, m_device, ref done);

        if (!request.Done)
        {
            // The callback owns the record now.
            request.Orphaned = true;
            return;
        }

        handle.Free();
    }

    /// Releases a texture only once every submission queued SO FAR has been consumed.
    ///
    /// Fire and forget, the record owning itself. The web swapchain releases its borrowed
    /// surface texture through this: on web a submit validates ASYNCHRONOUSLY, so releasing
    /// the borrow on any fixed frame boundary races that validation.
    public void ReleaseTextureWhenConsumed(WGPUTexture* texture)
    {
        PendingTextureRelease pending = new PendingTextureRelease
        {
            Texture = (nint)texture,
        };

        WGPUQueueWorkDoneCallbackInfo info = new WGPUQueueWorkDoneCallbackInfo
        {
            mode = WebGpuApi.CallbackMode,
            callback = &OnTextureConsumed,
            userdata1 = (void*)GCHandle.ToIntPtr(GCHandle.Alloc(pending)),
        };

        WgpuNative.wgpuQueueOnSubmittedWorkDone(m_queue, info);
    }

    public Result<ITransferBatch> CreateTransferBatch()
    {
        WebGpuTransferBatch batch = new WebGpuTransferBatch();
        batch.Initialize(m_instance, m_device, m_queue);
        batch.Counters = Counters;
        batch.Tables = Tables;
        m_batches.Add(batch);
        return Result<ITransferBatch>.Ok(batch);
    }

    public void DestroyTransferBatch(ref ITransferBatch? batch)
    {
        if (batch is WebGpuTransferBatch wgpuBatch)
        {
            m_batches.Remove(wgpuBatch);
            wgpuBatch.Destroy();
        }

        batch = null;
    }

    /// WebGPU offers no way to read a GPU timestamp together with the CPU's clock
    /// (DeviceFeatures.TimestampCalibration is false); a profiler syncs the two another way.
    public bool CalibrateTimestamps(out ulong gpuTimestamp, out long cpuMicroseconds)
    {
        gpuTimestamp = 0;
        cpuMicroseconds = 0;
        return false;
    }

    public float TimestampPeriod() => WebGpuApi.NativeOnly.QueueTimestampPeriod(m_queue);

    /// Drops every batch this queue still owns, where Beef deleted its list's items.
    public void Cleanup()
    {
        foreach (WebGpuTransferBatch batch in m_batches)
        {
            batch.Destroy();
        }

        m_batches.Clear();
    }

    private ulong SubmitInternal(ReadOnlySpan<ICommandBuffer> commandBuffers)
    {
        // Persistent map coherence: every OPEN shadow flushes FIRST, those writes being queue
        // ordered so they land before this submission reads them.
        m_bufferRegistry!.FlushOutstanding();

        nint* handles = stackalloc nint[SubmitBatch];
        int count = 0;
        ulong last = 0;

        foreach (ICommandBuffer commandBuffer in commandBuffers)
        {
            if (commandBuffer is not WebGpuCommandBuffer wrapper)
            {
                continue;
            }

            // Take transfers the handle; submission is what consumes it.
            WGPUCommandBuffer* handle = wrapper.Take();
            if (handle == null)
            {
                // Already submitted, or never finished.
                continue;
            }

            if (count == SubmitBatch)
            {
                last = SubmitAndRelease(handles, count);
                count = 0;
            }

            handles[count] = (nint)handle;
            count++;
        }

        // An EMPTY submit still goes through: it is how a caller flushes the queue and gets a
        // submission index to wait on.
        if ((count > 0) || commandBuffers.IsEmpty)
        {
            last = SubmitAndRelease(handles, count);
        }

        return last;
    }

    private ulong SubmitAndRelease(nint* handles, int count)
    {
        // The indexed submit is a wgpu EXTENSION and hands back this submission's index, which
        // is what lets a fence wait on exactly this one. A browser takes the plain submit and
        // gets no index.
        ulong index = WebGpuApi.NativeOnly.SubmitForIndex(m_queue, (nuint)count,
            (WGPUCommandBuffer**)handles);

        for (int i = 0; i < count; i++)
        {
            WgpuNative.wgpuCommandBufferRelease((WGPUCommandBuffer*)handles[i]);
        }

        return index;
    }

    private void NoteAndSignal(IFence fence, ulong value, ulong index)
    {
        if (fence is not WebGpuFence wgpuFence)
        {
            return;
        }

        wgpuFence.NoteSubmission(value, index);

        // The record OUTLIVES the fence on purpose. Wait's submission index fast path resolves
        // without this callback, so it can still be queued when the fence is destroyed and
        // then fire during device teardown. Attaching lets the fence null itself out of the
        // record; the callback frees it either way.
        WebGpuPendingSignal pending = new WebGpuPendingSignal
        {
            Fence = wgpuFence,
            Value = value,
        };

        wgpuFence.AttachPending(pending);

        WGPUQueueWorkDoneCallbackInfo info = new WGPUQueueWorkDoneCallbackInfo
        {
            mode = WebGpuApi.CallbackMode,
            callback = &OnSignalled,
            userdata1 = (void*)GCHandle.ToIntPtr(GCHandle.Alloc(pending)),
        };

        WgpuNative.wgpuQueueOnSubmittedWorkDone(m_queue, info);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnWorkDone(WGPUQueueWorkDoneStatus status, WGPUStringView message,
        void* userdata1, void* userdata2)
    {
        GCHandle handle = GCHandle.FromIntPtr((nint)userdata1);
        WorkDoneRequest request = (WorkDoneRequest)handle.Target!;
        request.Done = true;

        if (request.Orphaned)
        {
            handle.Free();
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnTextureConsumed(WGPUQueueWorkDoneStatus status,
        WGPUStringView message, void* userdata1, void* userdata2)
    {
        GCHandle handle = GCHandle.FromIntPtr((nint)userdata1);
        PendingTextureRelease pending = (PendingTextureRelease)handle.Target!;
        WgpuNative.wgpuTextureRelease((WGPUTexture*)pending.Texture);
        handle.Free();
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnSignalled(WGPUQueueWorkDoneStatus status, WGPUStringView message,
        void* userdata1, void* userdata2)
    {
        GCHandle handle = GCHandle.FromIntPtr((nint)userdata1);
        WebGpuPendingSignal pending = (WebGpuPendingSignal)handle.Target!;

        // Still alive, and it detaches us on destruction.
        if (pending.Fence != null)
        {
            pending.Fence.DetachPending(pending);
            pending.Fence.SignalFromCallback(pending.Value);
        }

        handle.Free();
    }

    /// What a WaitIdle callback fills in, heap allocated for the same reason the buffer's map
    /// request is.
    private sealed class WorkDoneRequest
    {
        public bool Done;

        public bool Orphaned;
    }

    /// A texture waiting for the queue to drain before it is released.
    private sealed class PendingTextureRelease
    {
        public nint Texture;
    }
}
