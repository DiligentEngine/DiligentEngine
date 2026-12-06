using System;
using System.Globalization;
using Diligent.Core;

namespace Diligent.RHI.Validation;

/// Watches submissions: what goes in, and whether the fence bookkeeping holds up.
public sealed class ValidatedQueue : IQueue
{
    private readonly IQueue m_inner;
    private ValidatedTransferBatch? m_transferBatch;

    public ValidatedQueue(IQueue inner) => m_inner = inner;

    public IQueue Inner => m_inner;

    public QueueType QueueType => m_inner.QueueType;

    public void Submit(ReadOnlySpan<ICommandBuffer> commandBuffers)
    {
        if (!CheckBuffers(commandBuffers))
        {
            return;
        }

        m_inner.Submit(commandBuffers);
    }

    public void Submit(ReadOnlySpan<ICommandBuffer> commandBuffers, IFence signalFence,
        ulong signalValue)
    {
        if (!CheckBuffers(commandBuffers))
        {
            return;
        }

        if (signalFence == null)
        {
            ValidationLog.Error("Queue.Submit: signalFence is null");
            return;
        }

        m_inner.Submit(commandBuffers, Unwrap(signalFence, signalValue), signalValue);
    }

    public void Submit(ReadOnlySpan<ICommandBuffer> commandBuffers, ReadOnlySpan<IFence> waitFences,
        ReadOnlySpan<ulong> waitValues, IFence signalFence, ulong signalValue)
    {
        if (!CheckBuffers(commandBuffers))
        {
            return;
        }

        // The two spans are positional, so a length mismatch silently pairs a fence with the
        // wrong value or reads past the end.
        if (waitFences.Length != waitValues.Length)
        {
            ValidationLog.Error("Queue.Submit: waitFences and waitValues counts do not match");
            return;
        }

        if (signalFence == null)
        {
            ValidationLog.Error("Queue.Submit: signalFence is null");
            return;
        }

        IFence[] unwrapped = UnwrapWaits(waitFences);
        m_inner.Submit(commandBuffers, unwrapped, waitValues, Unwrap(signalFence, signalValue),
            signalValue);
    }

    /// The frame for a swap chain whose image is acquired; its wrapper hears that the frame went
    /// through here, so a present whose frame went through another submit is reported.
    public void SubmitFrame(ReadOnlySpan<ICommandBuffer> commandBuffers, ISwapChain swapChain,
        ReadOnlySpan<IFence> waitFences, ReadOnlySpan<ulong> waitValues, IFence signalFence,
        ulong signalValue)
    {
        if (!CheckBuffers(commandBuffers))
        {
            return;
        }

        ISwapChain inner = swapChain;
        if (swapChain is ValidatedSwapChain validated)
        {
            if (!validated.NoteFrameSubmitted())
            {
                ValidationLog.Error("Queue.SubmitFrame: the swap chain has no image acquired");
            }

            inner = validated.Inner;
        }

        if (waitFences.Length != waitValues.Length)
        {
            ValidationLog.Error(
                "Queue.SubmitFrame: waitFences and waitValues counts do not match");
            return;
        }

        if (signalFence == null)
        {
            ValidationLog.Error("Queue.SubmitFrame: signalFence is null");
            return;
        }

        IFence[] unwrapped = UnwrapWaits(waitFences);
        m_inner.SubmitFrame(commandBuffers, inner, unwrapped, waitValues,
            Unwrap(signalFence, signalValue), signalValue);
    }

    public void WaitIdle() => m_inner.WaitIdle();

    public Result<ITransferBatch> CreateTransferBatch()
    {
        if (m_inner.CreateTransferBatch().TryGetValue(out ITransferBatch? inner))
        {
            m_transferBatch = new ValidatedTransferBatch(inner);
            return m_transferBatch;
        }

        return ErrorCode.Unknown;
    }

    public void DestroyTransferBatch(ref ITransferBatch? batch)
    {
        if (batch is ValidatedTransferBatch validated)
        {
            ITransferBatch? inner = validated.Inner;
            m_inner.DestroyTransferBatch(ref inner);
            if (ReferenceEquals(validated, m_transferBatch))
            {
                m_transferBatch = null;
            }

            batch = null;
            return;
        }

        m_inner.DestroyTransferBatch(ref batch);
    }

    public float TimestampPeriod() => m_inner.TimestampPeriod();

    public bool CalibrateTimestamps(out ulong gpuTimestamp, out long cpuMicroseconds) =>
        m_inner.CalibrateTimestamps(out gpuTimestamp, out cpuMicroseconds);

    private static IFence[] UnwrapWaits(ReadOnlySpan<IFence> waitFences)
    {
        IFence[] unwrapped = new IFence[waitFences.Length];
        for (int i = 0; i < waitFences.Length; i++)
        {
            unwrapped[i] = (waitFences[i] is ValidatedFence validated)
                ? validated.Inner : waitFences[i];
        }

        return unwrapped;
    }

    /// A null command buffer is almost always a Finish that was never called, and a backend
    /// dereferences it without checking.
    private static bool CheckBuffers(ReadOnlySpan<ICommandBuffer> commandBuffers)
    {
        for (int i = 0; i < commandBuffers.Length; i++)
        {
            if (commandBuffers[i] == null)
            {
                ValidationLog.Error(string.Create(CultureInfo.InvariantCulture,
                    $"Queue.Submit: commandBuffer[{i}] is null"));
                return false;
            }
        }

        return true;
    }

    /// Records the signal against the wrapper's timeline and hands the inner fence down.
    private static IFence Unwrap(IFence fence, ulong signalValue)
    {
        if (fence is ValidatedFence validated)
        {
            validated.RecordSignal(signalValue);
            return validated.Inner;
        }

        return fence;
    }
}
