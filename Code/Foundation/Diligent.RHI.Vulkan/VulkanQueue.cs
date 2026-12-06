using System;
using Diligent.Core;
using Evergine.Bindings.Vulkan;

namespace Diligent.RHI.Vulkan;

/// One Vulkan queue.
///
/// Submission is always a single VkSubmitInfo: the RHI's overloads differ only in what they
/// wait on and signal, not in how the command buffers are batched.
public sealed unsafe class VulkanQueue : IQueue
{
    private readonly VkQueue m_queue;
    private readonly QueueType m_type;
    private readonly uint m_familyIndex;
    private readonly float m_timestampPeriod;
    private readonly VulkanDevice m_device;

    /// A submit that failed other than by device loss is logged once (ReportVkFailure).
    private bool m_submitFailureReported;

    /// Its own timeline, counted by the device's tracker: how the device knows when what a
    /// submission used may be freed.
    private readonly VulkanQueueTimeline m_timeline = new VulkanQueueTimeline();

    public VulkanQueue(VkQueue queue, QueueType type, uint familyIndex, float timestampPeriod,
        VulkanDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);

        m_queue = queue;
        m_type = type;
        m_familyIndex = familyIndex;
        m_timestampPeriod = timestampPeriod;
        m_device = device;
        if (m_timeline.Initialize(device.Handle, device.Tracker).IsError)
        {
            RhiLog.Error("[RHI] a Vulkan queue's timeline could not be made: what it uses is "
                + "freed only when the device goes");
        }
    }

    public VulkanQueueTimeline Timeline => m_timeline;

    /// How far its submissions have completed.
    public ulong Completed => m_timeline.Completed(m_device.Handle);

    public VkQueue Handle => m_queue;

    public uint FamilyIndex => m_familyIndex;

    public QueueType QueueType => m_type;

    /// Destroys the queue's timeline semaphore.
    ///
    /// The Beef's destructor did it. A C# finalizer must not call into the device from
    /// another thread, so the device destroys its queues explicitly: see the destructor row
    /// in PORT_STATUS.
    public void Cleanup() => m_timeline.Cleanup(m_device.Handle);

    /// Nanoseconds per timestamp tick, straight from the device's limits, which is what
    /// turns a query difference into a duration.
    public float TimestampPeriod() => m_timestampPeriod;

    /// The device holds the calibration entry point.
    public bool CalibrateTimestamps(out ulong gpuTimestamp, out long cpuMicroseconds) =>
        m_device.CalibrateTimestamps(out gpuTimestamp, out cpuMicroseconds);

    public void WaitIdle()
    {
        if (m_queue != VkQueue.Null)
        {
            VulkanNative.vkQueueWaitIdle(m_queue);
        }
    }

    /// Submits with no synchronisation of the caller's. One body for every submit, so each
    /// signals the queue's timeline.
    public void Submit(ReadOnlySpan<ICommandBuffer> commandBuffers) =>
        SubmitSignalled(commandBuffers, default, default, null, 0, VkSemaphore.Null,
            VkSemaphore.Null);

    /// Submits and signals the fence's timeline when the work completes.
    public void Submit(ReadOnlySpan<ICommandBuffer> commandBuffers, IFence signalFence,
        ulong signalValue) =>
        SubmitSignalled(commandBuffers, default, default, signalFence, signalValue,
            VkSemaphore.Null, VkSemaphore.Null);

    /// Submits after each wait fence reaches its value, then signals.
    public void Submit(ReadOnlySpan<ICommandBuffer> commandBuffers,
        ReadOnlySpan<IFence> waitFences, ReadOnlySpan<ulong> waitValues, IFence signalFence,
        ulong signalValue) =>
        SubmitSignalled(commandBuffers, waitFences, waitValues, signalFence, signalValue,
            VkSemaphore.Null, VkSemaphore.Null);

    /// The frame that renders the swap chain's acquired image: the image's acquire semaphore
    /// is waited on and its present semaphore signalled alongside the timeline value. Only
    /// this submit takes them, whatever else was submitted since the acquire.
    public void SubmitFrame(ReadOnlySpan<ICommandBuffer> commandBuffers, ISwapChain swapChain,
        ReadOnlySpan<IFence> waitFences, ReadOnlySpan<ulong> waitValues, IFence signalFence,
        ulong signalValue)
    {
        VkSemaphore acquireSemaphore = VkSemaphore.Null;
        VkSemaphore presentSemaphore = VkSemaphore.Null;
        if (swapChain is VulkanSwapChain chain)
        {
            acquireSemaphore = chain.CurrentAcquireSemaphore;
            presentSemaphore = chain.CurrentPresentSemaphore;
        }

        SubmitSignalled(commandBuffers, waitFences, waitValues, signalFence, signalValue,
            acquireSemaphore, presentSemaphore);
    }

    /// The fenced submits' one body: waits on `waitFences` (and `acquireSemaphore`, when a
    /// frame names its swap chain), signals `signalFence` (and `presentSemaphore`).
    private void SubmitSignalled(ReadOnlySpan<ICommandBuffer> commandBuffers,
        ReadOnlySpan<IFence> waitFences, ReadOnlySpan<ulong> waitValues, IFence? signalFence,
        ulong signalValue, VkSemaphore acquireSemaphore, VkSemaphore presentSemaphore)
    {
        if (commandBuffers.IsEmpty)
        {
            return;
        }

        if (waitFences.Length != waitValues.Length)
        {
            return;
        }

        VkCommandBuffer* handles = stackalloc VkCommandBuffer[commandBuffers.Length];
        int count = Unwrap(commandBuffers, handles);
        if (count == 0)
        {
            return;
        }

        bool isFrame = acquireSemaphore != VkSemaphore.Null;
        int waitCount = waitFences.Length + (isFrame ? 1 : 0);
        VkSemaphore* waitSemaphores =
            stackalloc VkSemaphore[(waitCount == 0) ? 1 : waitCount];
        ulong* values = stackalloc ulong[(waitCount == 0) ? 1 : waitCount];

        // Every fence wait is at the top of the pipe: the RHI does not express a finer
        // stage, and a broader wait is correct if pessimistic.
        VkPipelineStageFlags* stages =
            stackalloc VkPipelineStageFlags[(waitCount == 0) ? 1 : waitCount];

        int actualWaits = 0;
        for (int i = 0; i < waitFences.Length; i++)
        {
            if (waitFences[i] is VulkanFence waitFence)
            {
                waitSemaphores[actualWaits] = waitFence.Handle;
                values[actualWaits] = waitValues[i];
                stages[actualWaits] =
                    VkPipelineStageFlags.VK_PIPELINE_STAGE_TOP_OF_PIPE_BIT;
                actualWaits++;
            }
        }

        if (isFrame)
        {
            waitSemaphores[actualWaits] = acquireSemaphore;

            // A binary semaphore carries no value, so its slot is zero and ignored.
            values[actualWaits] = 0;

            // Colour attachment output, not top of pipe: everything before it can run
            // before the image has even been acquired.
            stages[actualWaits] =
                VkPipelineStageFlags.VK_PIPELINE_STAGE_COLOR_ATTACHMENT_OUTPUT_BIT;
            actualWaits++;
        }

        VkSemaphore* signalSemaphores = stackalloc VkSemaphore[3]
        {
            VkSemaphore.Null,
            VkSemaphore.Null,
            VkSemaphore.Null,
        };
        ulong* signalValues = stackalloc ulong[3] { 0, 0, 0 };
        int signalCount = 0;

        // The queue's own timeline: how the device knows when this submission's resources may
        // go.
        ulong submission = m_timeline.Next();
        if (submission != 0)
        {
            signalSemaphores[signalCount] = m_timeline.Semaphore;
            signalValues[signalCount] = submission;
            signalCount++;
        }

        // A null fence submits without the timeline signal: dropping the submit lost the
        // command buffers, and in a frame the acquire semaphore was never waited on, so the
        // next acquire with it failed.
        if (signalFence is VulkanFence fence)
        {
            signalSemaphores[signalCount] = fence.Handle;
            signalValues[signalCount] = signalValue;
            signalCount++;
        }

        if (isFrame && (presentSemaphore != VkSemaphore.Null))
        {
            // A binary semaphore carries no value, so its slot is zero and ignored.
            signalSemaphores[signalCount] = presentSemaphore;
            signalValues[signalCount] = 0;
            signalCount++;
        }

        VkTimelineSemaphoreSubmitInfo timelineInfo = new VkTimelineSemaphoreSubmitInfo();
        timelineInfo.waitSemaphoreValueCount = (uint)actualWaits;
        timelineInfo.pWaitSemaphoreValues = (actualWaits > 0) ? values : null;
        timelineInfo.signalSemaphoreValueCount = (uint)signalCount;
        timelineInfo.pSignalSemaphoreValues = (signalCount > 0) ? signalValues : null;

        VkSubmitInfo submitInfo = new VkSubmitInfo();
        submitInfo.pNext = &timelineInfo;
        submitInfo.commandBufferCount = (uint)count;
        submitInfo.pCommandBuffers = handles;
        submitInfo.waitSemaphoreCount = (uint)actualWaits;
        submitInfo.pWaitSemaphores = (actualWaits > 0) ? waitSemaphores : null;
        submitInfo.pWaitDstStageMask = (actualWaits > 0) ? stages : null;
        submitInfo.signalSemaphoreCount = (uint)signalCount;
        submitInfo.pSignalSemaphores = (signalCount > 0) ? signalSemaphores : null;

        VkResult submitted =
            VulkanNative.vkQueueSubmit(m_queue, 1, &submitInfo, VkFence.Null);
        if (submitted == VkResult.VK_ERROR_DEVICE_LOST)
        {
            m_device.MarkLost();
        }
        else if (submitted != VkResult.VK_SUCCESS)
        {
            // Out of memory: the work is lost.
            VulkanConversions.ReportVkFailure(ref m_submitFailureReported, "vkQueueSubmit",
                submitted);
        }

        if ((submitted != VkResult.VK_SUCCESS) && (submission != 0))
        {
            // The work is lost; nothing waits on it.
            m_timeline.SignalFromHost(m_device.Handle, submission);
        }

        // Its command buffers' recordings end at this submission.
        if (submission != 0)
        {
            foreach (ICommandBuffer commandBuffer in commandBuffers)
            {
                if (commandBuffer is VulkanCommandBuffer recorded)
                {
                    m_timeline.Tracker!.End(recorded.Recording, m_timeline.Slot, submission);
                    recorded.Recording = 0;
                }
            }
        }

        m_device.CollectRetired();
    }

    /// Pulls the Vulkan handles out, skipping anything that is not ours.
    private static int Unwrap(ReadOnlySpan<ICommandBuffer> commandBuffers,
        VkCommandBuffer* into)
    {
        int count = 0;
        for (int i = 0; i < commandBuffers.Length; i++)
        {
            if (commandBuffers[i] is VulkanCommandBuffer buffer)
            {
                into[count] = buffer.Handle;
                count++;
            }
        }

        return count;
    }

    public Result<ITransferBatch> CreateTransferBatch()
    {
        VulkanTransferBatch batch = new VulkanTransferBatch(m_device.Handle,
            m_device.Adapter.PhysicalDevice, m_queue, m_familyIndex);
        batch.Counters = m_device.CounterBlock;
        batch.Tables = m_device.Tables;
        batch.Timeline = m_timeline;
        return batch;
    }

    public void DestroyTransferBatch(ref ITransferBatch? batch)
    {
        if (batch is VulkanTransferBatch vulkanBatch)
        {
            vulkanBatch.Destroy();
        }

        batch = null;
    }
}
