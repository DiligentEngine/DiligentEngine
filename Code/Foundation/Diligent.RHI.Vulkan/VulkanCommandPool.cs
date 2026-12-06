using System;
using System.Collections.Generic;
using Diligent.Core;
using Evergine.Bindings.Vulkan;

namespace Diligent.RHI.Vulkan;

/// The command memory for one queue family.
///
/// ONE POOL PER THREAD per queue type: a Vulkan pool is not safe to record from
/// concurrently, which is why this is a separate object rather than living on the device.
///
/// It RECYCLES handles rather than freeing them. Resetting the pool invalidates every
/// buffer it produced, so the handles go back on a free list and the next encoder takes
/// one instead of allocating.
public sealed unsafe class VulkanCommandPool : ICommandPool
{
    /// A begin that failed is logged once for every pool (ReportVkFailure).
    private static bool s_beginFailureReported;

    private VkDevice m_device;
    private VkCommandPool m_pool;
    private VulkanDevice? m_owner;
    private uint m_familyIndex;
    private QueueType m_queueType;

    /// What a render bundle inherits: the statistics flags, where the device has them.
    private VkQueryPipelineStatisticFlags m_inheritedStatistics;

    private readonly List<VkCommandBuffer> m_freeHandles = [];
    private readonly List<VulkanCommandBuffer> m_trackedBuffers = [];
    private readonly List<VulkanCommandEncoder> m_encoders = [];

    private readonly List<VkCommandBuffer> m_freeSecondaries = [];
    private readonly List<VkCommandBuffer> m_liveSecondaries = [];
    private readonly List<VulkanRenderBundleEncoder> m_bundleEncoders = [];

    /// The recordings this pool began (its encoders', its bundles'): each ends at its submit,
    /// or at the pool's next Reset or its end if it is never submitted. Until then a buffer
    /// destroyed after it began waits.
    private readonly List<ulong> m_recordings = [];

    /// The pool's bundles' recording, until Reset: a bundle may be executed by any later
    /// command buffer until then.
    private ulong m_bundleRecording;

    public VkCommandPool Handle => m_pool;

    public VkDevice Device => m_device;

    public VulkanDevice? Owner => m_owner;

    /// The queue family this pool records for. A barrier must not name a stage the
    /// family cannot execute, which is what VulkanBarrierHelper.MaskStagesForQueue uses
    /// it for.
    public QueueType QueueType => m_queueType;

    public Result Initialize(VkDevice device, VulkanAdapter adapter, QueueType queueType,
        VulkanDevice owner)
    {
        ArgumentNullException.ThrowIfNull(adapter);

        m_device = device;
        m_owner = owner;
        m_queueType = queueType;

        // A statistics query may be active around a bundle (the profiler's, per pass); Vulkan
        // then requires the bundle to inherit the query's flags, which the device can only when
        // it enabled pipelineStatisticsQuery (it enables every 1.0 feature the adapter has).
        m_inheritedStatistics = adapter.Features10.pipelineStatisticsQuery
            ? VulkanQuerySet.PipelineStatisticsFlags
            : default;

        int family = adapter.FindQueueFamily(queueType);
        if (family < 0)
        {
            return ErrorCode.Unknown;
        }

        m_familyIndex = (uint)family;

        VkCommandPoolCreateInfo createInfo = new VkCommandPoolCreateInfo();

        // Transient, because the buffers are recorded once and the pool is reset wholesale
        // rather than buffers being reset individually.
        createInfo.flags = VkCommandPoolCreateFlags.VK_COMMAND_POOL_CREATE_TRANSIENT_BIT;
        createInfo.queueFamilyIndex = m_familyIndex;

        VkCommandPool pool;
        if (VulkanNative.vkCreateCommandPool(device, &createInfo, null, &pool)
            != VkResult.VK_SUCCESS)
        {
            return ErrorCode.Unknown;
        }

        m_pool = pool;
        return Result.Ok;
    }

    /// A new encoder, already BEGUN so a caller can record straight into it.
    public Result<ICommandEncoder> CreateEncoder()
    {
        VkCommandBuffer commandBuffer = VkCommandBuffer.Null;

        if (m_freeHandles.Count > 0)
        {
            commandBuffer = m_freeHandles[^1];
            m_freeHandles.RemoveAt(m_freeHandles.Count - 1);
        }
        else
        {
            VkCommandBufferAllocateInfo allocateInfo = new VkCommandBufferAllocateInfo();
            allocateInfo.commandPool = m_pool;
            allocateInfo.level = VkCommandBufferLevel.VK_COMMAND_BUFFER_LEVEL_PRIMARY;
            allocateInfo.commandBufferCount = 1;

            VkCommandBuffer allocated;
            if (VulkanNative.vkAllocateCommandBuffers(m_device, &allocateInfo, &allocated)
                != VkResult.VK_SUCCESS)
            {
                return ErrorCode.Unknown;
            }

            commandBuffer = allocated;
        }

        VkCommandBufferBeginInfo beginInfo = new VkCommandBufferBeginInfo();

        // Recorded once and thrown away, which lets the driver skip preserving it for reuse.
        beginInfo.flags = VkCommandBufferUsageFlags.VK_COMMAND_BUFFER_USAGE_ONE_TIME_SUBMIT_BIT;
        VkResult begun = VulkanNative.vkBeginCommandBuffer(commandBuffer, &beginInfo);
        if (begun != VkResult.VK_SUCCESS)
        {
            // Not reused: a buffer whose begin failed may be invalid until its pool resets, so
            // it stays allocated in the pool and goes with it. Only a device out of memory gets
            // here.
            VulkanConversions.ReportVkFailure(ref s_beginFailureReported,
                "vkBeginCommandBuffer", begun);
            return ErrorCode.Unknown;
        }

        VulkanCommandEncoder encoder =
            new VulkanCommandEncoder(commandBuffer, m_device, this);
        encoder.Recording = BeginRecording();
        m_encoders.Add(encoder);
        return encoder;
    }

    /// Destroys one encoder.
    ///
    /// The encoder is owned HERE rather than by the pool's reset, because a caller is
    /// allowed to reset the pool and then destroy an encoder it still holds, which is what
    /// the samples do. A reset that freed encoders would leave that call reading freed
    /// memory. The command BUFFER behind it stays the pool's and comes back on reset.
    public void DestroyEncoder(ref ICommandEncoder? encoder)
    {
        if (encoder is VulkanCommandEncoder vulkanEncoder)
        {
            m_encoders.Remove(vulkanEncoder);
        }

        encoder = null;
    }

    /// Recycles everything the pool produced.
    ///
    /// Only safe once the GPU has finished the pool's last submission, which the caller
    /// establishes with a fence. Nothing here checks it: DX12 cannot reset an allocator
    /// whose list is still recording, and Vulkan cannot reset a pool whose buffers are
    /// still executing.
    public void Reset()
    {
        DiscardRecordings();
        foreach (VulkanCommandBuffer buffer in m_trackedBuffers)
        {
            m_freeHandles.Add(buffer.Handle);
        }

        m_trackedBuffers.Clear();

        // Encoders are NOT freed here. A caller may reset and then destroy an encoder it
        // still holds, and freeing them here would make that a use after free.

        // Each bundle encoder frees the bundle it produced, so a bundle outlives its
        // encoder but not the pool's next reset.
        m_bundleEncoders.Clear();

        foreach (VkCommandBuffer secondary in m_liveSecondaries)
        {
            m_freeSecondaries.Add(secondary);
        }

        m_liveSecondaries.Clear();

        VulkanNative.vkResetCommandPool(m_device, m_pool, default);
    }

    /// Registers a finished buffer so its handle comes back on reset.
    public void TrackCommandBuffer(VulkanCommandBuffer buffer) => m_trackedBuffers.Add(buffer);

    /// A SECONDARY command buffer for a bundle, recycled the same way.
    public VkCommandBuffer AcquireSecondary()
    {
        VkCommandBuffer commandBuffer = VkCommandBuffer.Null;

        if (m_freeSecondaries.Count > 0)
        {
            commandBuffer = m_freeSecondaries[^1];
            m_freeSecondaries.RemoveAt(m_freeSecondaries.Count - 1);
        }
        else
        {
            VkCommandBufferAllocateInfo allocateInfo = new VkCommandBufferAllocateInfo();
            allocateInfo.commandPool = m_pool;
            allocateInfo.level = VkCommandBufferLevel.VK_COMMAND_BUFFER_LEVEL_SECONDARY;
            allocateInfo.commandBufferCount = 1;

            VkCommandBuffer allocated;
            if (VulkanNative.vkAllocateCommandBuffers(m_device, &allocateInfo, &allocated)
                != VkResult.VK_SUCCESS)
            {
                return VkCommandBuffer.Null;
            }

            commandBuffer = allocated;
        }

        m_liveSecondaries.Add(commandBuffer);
        return commandBuffer;
    }

    /// Begins a bundle, declaring the attachment signature it may later be replayed into.
    public IRenderBundleEncoder? CreateRenderBundleEncoder(RenderBundleDesc desc)
    {
        VkCommandBuffer secondary = AcquireSecondary();
        if (secondary == VkCommandBuffer.Null)
        {
            return null;
        }

        if (m_bundleRecording == 0)
        {
            m_bundleRecording = BeginRecording();
        }

        VulkanRenderBundleEncoder encoder = new VulkanRenderBundleEncoder();
        encoder.Tables = m_owner?.Tables;
        if (encoder.Initialize(m_device, secondary, desc, m_inheritedStatistics).IsError)
        {
            return null;
        }

        m_bundleEncoders.Add(encoder);
        return encoder;
    }

    /// A recording this pool began; 0 without a device to count it.
    private ulong BeginRecording()
    {
        if (m_owner == null)
        {
            return 0;
        }

        ulong recording = m_owner.Tracker.Begin();
        m_recordings.Add(recording);
        return recording;
    }

    /// Ends every recording this pool began that nothing submitted (a submitted one is ended
    /// already, and ending it again does nothing).
    private void DiscardRecordings()
    {
        if (m_owner != null)
        {
            foreach (ulong recording in m_recordings)
            {
                m_owner.Tracker.End(recording);
            }
        }

        m_recordings.Clear();
        m_bundleRecording = 0;
    }

    /// Ends the pool's recordings and destroys the pool.
    ///
    /// The Beef also `delete`d its encoders, its tracked buffers and its bundle encoders here.
    /// None of them owns anything unmanaged of its own: a command buffer handle belongs to the
    /// pool and goes with it, so clearing the lists is all that is left and the collector takes
    /// the objects.
    public void Cleanup()
    {
        DiscardRecordings();
        m_trackedBuffers.Clear();
        m_encoders.Clear();
        m_bundleEncoders.Clear();
        m_freeHandles.Clear();
        m_freeSecondaries.Clear();
        m_liveSecondaries.Clear();

        if (m_pool != VkCommandPool.Null)
        {
            VulkanNative.vkDestroyCommandPool(m_device, m_pool, null);
            m_pool = VkCommandPool.Null;
        }
    }
}
