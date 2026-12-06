using System;
using Diligent.Core;
using Evergine.Bindings.Vulkan;

namespace Diligent.RHI.Vulkan;

/// A queue's own timeline: a timeline semaphore every submission on the queue signals with the
/// queue's next submission value (the device's SubmissionTracker hands the values out), so the
/// device knows how far the queue has completed and when a retired resource may be freed. The
/// queue's submits and its transfer batches' submits both go through it.
public sealed unsafe class VulkanQueueTimeline
{
    private VkSemaphore m_semaphore = VkSemaphore.Null;
    private SubmissionTracker? m_tracker;
    private int m_slot;

    public bool IsValid => m_semaphore != VkSemaphore.Null;

    public VkSemaphore Semaphore => m_semaphore;

    public int Slot => m_slot;

    public SubmissionTracker? Tracker => m_tracker;

    public Result Initialize(VkDevice device, SubmissionTracker tracker)
    {
        ArgumentNullException.ThrowIfNull(tracker);

        VkSemaphoreTypeCreateInfo typeInfo = new VkSemaphoreTypeCreateInfo();
        typeInfo.semaphoreType = VkSemaphoreType.VK_SEMAPHORE_TYPE_TIMELINE;
        typeInfo.initialValue = 0;

        VkSemaphoreCreateInfo createInfo = new VkSemaphoreCreateInfo();
        createInfo.pNext = &typeInfo;

        VkSemaphore semaphore;
        if (VulkanNative.vkCreateSemaphore(device, &createInfo, null, &semaphore)
            != VkResult.VK_SUCCESS)
        {
            m_semaphore = VkSemaphore.Null;
            return ErrorCode.Unknown;
        }

        m_semaphore = semaphore;
        m_tracker = tracker;
        m_slot = tracker.AddQueue();
        return Result.Ok;
    }

    public void Cleanup(VkDevice device)
    {
        if (m_semaphore != VkSemaphore.Null)
        {
            VulkanNative.vkDestroySemaphore(device, m_semaphore, null);
            m_semaphore = VkSemaphore.Null;
        }
    }

    /// The value the next submission signals; 0 without a timeline. The caller submits it at
    /// once, holding the queue as Vulkan requires, so values reach the GPU in order.
    public ulong Next() => IsValid ? m_tracker!.NextSubmission(m_slot) : 0;

    /// How far the queue has completed.
    public ulong Completed(VkDevice device)
    {
        ulong value = 0;
        if ((m_semaphore == VkSemaphore.Null)
            || (VulkanNative.vkGetSemaphoreCounterValue(device, m_semaphore, &value)
                != VkResult.VK_SUCCESS))
        {
            return 0;
        }

        return value;
    }

    /// A submission that failed signals its value from the host, so nothing waits on it for
    /// ever (its work is lost either way).
    public void SignalFromHost(VkDevice device, ulong value)
    {
        VkSemaphoreSignalInfo signalInfo = new VkSemaphoreSignalInfo();
        signalInfo.semaphore = m_semaphore;
        signalInfo.value = value;
        VulkanNative.vkSignalSemaphore(device, &signalInfo);
    }
}
