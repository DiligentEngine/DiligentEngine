using System;
using Diligent.Core;
using Diligent.RHI;

namespace Diligent.RHI.Null;

/// A queue that completes work the instant it is submitted.
///
/// Signalling the fence in Submit is the important part: a caller that submits and then waits is
/// the normal shape, and a queue that never signalled would hang every headless test rather than
/// running them.
public sealed class NullQueue : IQueue
{
    private readonly NullTransferBatch m_transferBatch = new NullTransferBatch();

    /// The device's, BORROWED: a submission ends its command buffers' recordings there at this
    /// queue's next value, which is complete at once, then the device frees what is safe.
    private NullDevice? m_device;
    private SubmissionTracker? m_tracker;
    private int m_slot;

    public QueueType QueueType { get; private set; } = QueueType.Graphics;

    /// `counters` is the device's, BORROWED: the transfer batch counts its bytes there.
    public void Initialize(QueueType queueType, DeviceCounterBlock counters)
    {
        QueueType = queueType;
        m_transferBatch.Counters = counters;
    }

    public void Track(NullDevice device, SubmissionTracker tracker, int slot)
    {
        m_device = device;
        m_tracker = tracker;
        m_slot = slot;
    }

    public void Submit(ReadOnlySpan<ICommandBuffer> commandBuffers) => Submitted(commandBuffers);

    public void Submit(ReadOnlySpan<ICommandBuffer> commandBuffers, IFence signalFence,
        ulong signalValue)
    {
        Submitted(commandBuffers);
        if (signalFence is NullFence fence)
        {
            fence.Signal(signalValue);
        }
    }

    /// The waits are ignored rather than honoured: nothing here runs asynchronously, so everything
    /// they could wait for has already happened.
    public void Submit(ReadOnlySpan<ICommandBuffer> commandBuffers,
        ReadOnlySpan<IFence> waitFences, ReadOnlySpan<ulong> waitValues, IFence signalFence,
        ulong signalValue)
    {
        Submitted(commandBuffers);
        if (signalFence is NullFence fence)
        {
            fence.Signal(signalValue);
        }
    }

    /// Nothing to order against a surface that does not exist: a frame is a fenced submit.
    public void SubmitFrame(ReadOnlySpan<ICommandBuffer> commandBuffers, ISwapChain swapChain,
        ReadOnlySpan<IFence> waitFences, ReadOnlySpan<ulong> waitValues, IFence signalFence,
        ulong signalValue) =>
        Submit(commandBuffers, waitFences, waitValues, signalFence, signalValue);

    public void WaitIdle()
    {
    }

    public Result<ITransferBatch> CreateTransferBatch() =>
        Result<ITransferBatch>.Ok(m_transferBatch);

    /// The queue owns the batch, so this only releases the caller's handle.
    public void DestroyTransferBatch(ref ITransferBatch? batch) => batch = null;

    /// One nanosecond per tick, so a timestamp difference reads directly as nanoseconds.
    public float TimestampPeriod() => 1.0f;

    /// No GPU, so no clock to read.
    public bool CalibrateTimestamps(out ulong gpuTimestamp, out long cpuMicroseconds)
    {
        gpuTimestamp = 0;
        cpuMicroseconds = 0;
        return false;
    }

    /// The submission completes as it is made (there is no GPU): its command buffers' recordings
    /// end at this queue's next value, and what nothing can use any more is freed.
    private void Submitted(ReadOnlySpan<ICommandBuffer> commandBuffers)
    {
        if (m_tracker == null)
        {
            return;
        }

        ulong value = m_tracker.NextSubmission(m_slot);
        foreach (ICommandBuffer commandBuffer in commandBuffers)
        {
            if (commandBuffer is NullCommandBuffer recorded)
            {
                m_tracker.End(recorded.Recording, m_slot, value);
                recorded.Recording = 0;
            }
        }

        m_device?.CollectRetired();
    }
}
