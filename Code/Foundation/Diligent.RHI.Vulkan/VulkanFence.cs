using Diligent.Core;
using Evergine.Bindings.Vulkan;

namespace Diligent.RHI.Vulkan;

/// A timeline semaphore, which is what the RHI's fence is.
///
/// A TIMELINE rather than a binary fence, so one object orders many submissions and a
/// waiter names the value it cares about instead of needing one fence per frame in flight.
public sealed unsafe class VulkanFence : IFence
{
    private VkSemaphore m_semaphore;
    private VkDevice m_device;

    public VkSemaphore Handle => m_semaphore;

    public Result Initialize(VkDevice device, ulong initialValue)
    {
        m_device = device;

        VkSemaphoreTypeCreateInfo typeInfo = new VkSemaphoreTypeCreateInfo();
        typeInfo.semaphoreType = VkSemaphoreType.VK_SEMAPHORE_TYPE_TIMELINE;
        typeInfo.initialValue = initialValue;

        VkSemaphoreCreateInfo createInfo = new VkSemaphoreCreateInfo();
        createInfo.pNext = &typeInfo;

        VkSemaphore semaphore;
        if (VulkanNative.vkCreateSemaphore(device, &createInfo, null, &semaphore)
            != VkResult.VK_SUCCESS)
        {
            return ErrorCode.Unknown;
        }

        m_semaphore = semaphore;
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

    public ulong CompletedValue()
    {
        ulong value = 0;
        VulkanNative.vkGetSemaphoreCounterValue(m_device, m_semaphore, &value);
        return value;
    }

    /// Returns whether the value was reached. False is a TIMEOUT, not an error, and leaves
    /// the fence perfectly usable.
    public bool Wait(ulong value, ulong timeoutNs = ulong.MaxValue)
    {
        ulong target = value;
        VkSemaphore semaphore = m_semaphore;

        VkSemaphoreWaitInfo waitInfo = new VkSemaphoreWaitInfo();
        waitInfo.semaphoreCount = 1;
        waitInfo.pSemaphores = &semaphore;
        waitInfo.pValues = &target;

        return VulkanNative.vkWaitSemaphores(m_device, &waitInfo, timeoutNs)
            == VkResult.VK_SUCCESS;
    }
}
