using System;
using System.Collections.Generic;
using Diligent.Core;
using Evergine.Bindings.Vulkan;

namespace Diligent.RHI.Vulkan;

/// Stages CPU writes in one host-visible buffer and copies them all in one submission.
///
/// The batch owns its staging buffer and its command pool rather than borrowing the
/// device's, because it is filled and submitted on its own schedule.
public sealed unsafe class VulkanTransferBatch : ITransferBatch
{
    /// Staging starts here and doubles: large enough that a typical batch never grows, small
    /// enough not to reserve host memory a small batch will not use.
    private const ulong InitialStagingSize = 4 * 1024 * 1024;

    /// Every staged write starts on this boundary, which keeps a copy's source aligned for
    /// the formats that require it.
    private const ulong WriteAlignment = 16;

    /// A pending buffer write, recorded when the batch is submitted rather than when it is
    /// staged, so one command buffer carries them all.
    private struct BufferCopy
    {
        /// Looked up again as the copy is recorded: a buffer destroyed since is skipped.
        public BufferHandle Dst;
        public ulong DstOffset;
        public ulong StagingOffset;
        public ulong Size;
    }

    private struct TextureCopy
    {
        /// Looked up again as the copy is recorded: a texture destroyed since is skipped.
        public TextureHandle Dst;

        /// Its format, read when it was staged.
        public TextureFormat Format;
        public ulong StagingOffset;
        public uint MipLevel;
        public uint ArrayLayer;
        public Extent3D Extent;
        public TextureDataLayout Layout;
    }

    /// The device's tables, BORROWED: a handle is looked up as its copy is recorded.
    public VulkanTables? Tables;

    /// Its queue's timeline, BORROWED, which its submissions signal like the queue's own.
    public VulkanQueueTimeline? Timeline;

    /// The device's counts, BORROWED; null counts nothing.
    public DeviceCounterBlock? Counters;

    private readonly VkDevice m_device;
    private readonly VkPhysicalDevice m_physicalDevice;
    private readonly VkQueue m_queue;
    private readonly uint m_queueFamilyIndex;

    /// A begin or end that failed is logged once (ReportVkFailure).
    private bool m_recordFailureReported;

    private VkCommandPool m_commandPool = VkCommandPool.Null;
    private VkBuffer m_stagingBuffer = VkBuffer.Null;
    private VkDeviceMemory m_stagingMemory = VkDeviceMemory.Null;
    private void* m_stagingMapped;
    private ulong m_stagingOffset;
    private ulong m_stagingSize;

    private readonly List<BufferCopy> m_bufferCopies = [];
    private readonly List<TextureCopy> m_textureCopies = [];

    /// Held so Destroy can wait for work already in flight before freeing the staging memory
    /// the GPU is still reading from.
    private VulkanFence? m_asyncFence;
    private ulong m_asyncValue;

    public VulkanTransferBatch(VkDevice device, VkPhysicalDevice physicalDevice, VkQueue queue,
        uint queueFamilyIndex)
    {
        m_device = device;
        m_physicalDevice = physicalDevice;
        m_queue = queue;
        m_queueFamilyIndex = queueFamilyIndex;
    }

    public void WriteBuffer(BufferHandle dst, ulong dstOffset, ReadOnlySpan<byte> data)
    {
        VulkanBuffer? buffer = VulkanTables.LookUp(Tables, dst);
        if ((buffer == null) || data.IsEmpty)
        {
            return;
        }

        Counters?.Transfer((ulong)data.Length);

        if (EnsureStagingBuffer(m_stagingOffset + (ulong)data.Length).IsError)
        {
            return;
        }

        if (m_stagingMapped == null)
        {
            return;
        }

        data.CopyTo(new Span<byte>((byte*)m_stagingMapped + m_stagingOffset, data.Length));
        m_bufferCopies.Add(new BufferCopy
        {
            Dst = dst,
            DstOffset = dstOffset,
            StagingOffset = m_stagingOffset,
            Size = (ulong)data.Length,
        });
        m_stagingOffset = Align(m_stagingOffset + (ulong)data.Length);
    }

    public void WriteTexture(TextureHandle dst, ReadOnlySpan<byte> data,
        TextureDataLayout layout, Extent3D extent, uint mipLevel = 0, uint arrayLayer = 0)
    {
        VulkanTexture? texture = VulkanTables.LookUp(Tables, dst);
        if ((texture == null) || data.IsEmpty)
        {
            return;
        }

        Counters?.Transfer((ulong)data.Length);

        if (EnsureStagingBuffer(m_stagingOffset + (ulong)data.Length).IsError)
        {
            return;
        }

        if (m_stagingMapped == null)
        {
            return;
        }

        data.CopyTo(new Span<byte>((byte*)m_stagingMapped + m_stagingOffset, data.Length));
        m_textureCopies.Add(new TextureCopy
        {
            Dst = dst,
            Format = texture.Desc.Format,
            StagingOffset = m_stagingOffset,
            MipLevel = mipLevel,
            ArrayLayer = arrayLayer,
            Extent = extent,
            Layout = layout,
        });
        m_stagingOffset = Align(m_stagingOffset + (ulong)data.Length);
    }

    public Result Submit()
    {
        if ((m_bufferCopies.Count == 0) && (m_textureCopies.Count == 0))
        {
            return Result.Ok;
        }

        VkCommandBuffer commandBuffer = RecordCommands();
        if (commandBuffer == VkCommandBuffer.Null)
        {
            return ErrorCode.Unknown;
        }

        // The queue's timeline: how the device knows the copies are done with their buffers.
        ulong submission = (Timeline != null) ? Timeline.Next() : 0;
        VkSemaphore timelineSemaphore =
            (submission != 0) ? Timeline!.Semaphore : VkSemaphore.Null;
        VkTimelineSemaphoreSubmitInfo timelineInfo = new VkTimelineSemaphoreSubmitInfo();
        timelineInfo.signalSemaphoreValueCount = (submission != 0) ? 1u : 0u;
        timelineInfo.pSignalSemaphoreValues = &submission;

        VkSubmitInfo submitInfo = new VkSubmitInfo();
        submitInfo.pNext = &timelineInfo;
        submitInfo.commandBufferCount = 1;
        submitInfo.pCommandBuffers = &commandBuffer;
        submitInfo.signalSemaphoreCount = (submission != 0) ? 1u : 0u;
        submitInfo.pSignalSemaphores = &timelineSemaphore;
        if (VulkanNative.vkQueueSubmit(m_queue, 1, &submitInfo, VkFence.Null)
            != VkResult.VK_SUCCESS)
        {
            if (submission != 0)
            {
                // The work is lost.
                Timeline!.SignalFromHost(m_device, submission);
            }

            return ErrorCode.Unknown;
        }

        VulkanNative.vkQueueWaitIdle(m_queue);
        ResetCommandPool();
        return Result.Ok;
    }

    public Result SubmitAsync(IFence fence, ulong signalValue)
    {
        if ((m_bufferCopies.Count == 0) && (m_textureCopies.Count == 0))
        {
            return Result.Ok;
        }

        if (fence is not VulkanFence vulkanFence)
        {
            return ErrorCode.Unknown;
        }

        VkCommandBuffer commandBuffer = RecordCommands();
        if (commandBuffer == VkCommandBuffer.Null)
        {
            return ErrorCode.Unknown;
        }

        // The caller's fence, and the queue's timeline (how the device knows the copies are
        // done with their buffers).
        ulong submission = (Timeline != null) ? Timeline.Next() : 0;
        VkSemaphore* semaphores = stackalloc VkSemaphore[2]
        {
            vulkanFence.Handle,
            (submission != 0) ? Timeline!.Semaphore : VkSemaphore.Null,
        };
        ulong* values = stackalloc ulong[2] { signalValue, submission };
        uint signalCount = (submission != 0) ? 2u : 1u;

        VkTimelineSemaphoreSubmitInfo timelineInfo = new VkTimelineSemaphoreSubmitInfo();
        timelineInfo.signalSemaphoreValueCount = signalCount;
        timelineInfo.pSignalSemaphoreValues = values;

        VkSubmitInfo submitInfo = new VkSubmitInfo();
        submitInfo.pNext = &timelineInfo;
        submitInfo.commandBufferCount = 1;
        submitInfo.pCommandBuffers = &commandBuffer;
        submitInfo.signalSemaphoreCount = signalCount;
        submitInfo.pSignalSemaphores = semaphores;

        if (VulkanNative.vkQueueSubmit(m_queue, 1, &submitInfo, VkFence.Null)
            != VkResult.VK_SUCCESS)
        {
            // Nothing was queued: the fence will never reach the value, so nothing waits on
            // it.
            if (submission != 0)
            {
                Timeline!.SignalFromHost(m_device, submission);
            }

            ResetCommandPool();
            return ErrorCode.Unknown;
        }

        m_asyncFence = vulkanFence;
        m_asyncValue = signalValue;
        return Result.Ok;
    }

    public void Reset()
    {
        m_bufferCopies.Clear();
        m_textureCopies.Clear();
        m_stagingOffset = 0;
        ResetCommandPool();
    }

    public void Destroy()
    {
        // An async submission is still reading the staging buffer, so it has to complete
        // before any of this is freed.
        if (m_asyncFence != null)
        {
            m_asyncFence.Wait(m_asyncValue);
            m_asyncFence = null;
        }

        if (m_commandPool != VkCommandPool.Null)
        {
            VulkanNative.vkDestroyCommandPool(m_device, m_commandPool, null);
            m_commandPool = VkCommandPool.Null;
        }

        if (m_stagingMapped != null)
        {
            VulkanNative.vkUnmapMemory(m_device, m_stagingMemory);
            m_stagingMapped = null;
        }

        if (m_stagingMemory != VkDeviceMemory.Null)
        {
            VulkanNative.vkFreeMemory(m_device, m_stagingMemory, null);
            m_stagingMemory = VkDeviceMemory.Null;
        }

        if (m_stagingBuffer != VkBuffer.Null)
        {
            VulkanNative.vkDestroyBuffer(m_device, m_stagingBuffer, null);
            m_stagingBuffer = VkBuffer.Null;
        }
    }

    /// Recycles the pool's buffers rather than freeing them, so a reused batch does not
    /// allocate a command buffer per submission.
    private void ResetCommandPool()
    {
        if (m_commandPool != VkCommandPool.Null)
        {
            VulkanNative.vkResetCommandPool(m_device, m_commandPool, default);
        }
    }

    private static ulong Align(ulong offset) =>
        (offset + WriteAlignment - 1) & ~(WriteAlignment - 1);

    /// Grows the staging buffer to hold `required` bytes, carrying what is already staged
    /// across, because the writes that produced it have not been recorded yet.
    private Result EnsureStagingBuffer(ulong required)
    {
        if ((m_stagingBuffer != VkBuffer.Null) && (m_stagingSize >= required))
        {
            return Result.Ok;
        }

        ulong newSize = ulong.Max(required,
            ulong.Max(m_stagingSize * 2, InitialStagingSize));

        VkBufferCreateInfo createInfo = new VkBufferCreateInfo();
        createInfo.size = newSize;
        createInfo.usage = VkBufferUsageFlags.VK_BUFFER_USAGE_TRANSFER_SRC_BIT;
        createInfo.sharingMode = VkSharingMode.VK_SHARING_MODE_EXCLUSIVE;

        VkBuffer newBuffer = VkBuffer.Null;
        if (VulkanNative.vkCreateBuffer(m_device, &createInfo, null, &newBuffer)
            != VkResult.VK_SUCCESS)
        {
            return ErrorCode.Unknown;
        }

        VkMemoryRequirements memoryRequirements = default;
        VulkanNative.vkGetBufferMemoryRequirements(m_device, newBuffer, &memoryRequirements);

        int memoryType = FindHostVisibleMemoryType(memoryRequirements.memoryTypeBits);
        if (memoryType < 0)
        {
            VulkanNative.vkDestroyBuffer(m_device, newBuffer, null);
            return ErrorCode.Unknown;
        }

        VkMemoryAllocateInfo allocateInfo = new VkMemoryAllocateInfo();
        allocateInfo.allocationSize = memoryRequirements.size;
        allocateInfo.memoryTypeIndex = (uint)memoryType;

        VkDeviceMemory newMemory = VkDeviceMemory.Null;
        if (VulkanNative.vkAllocateMemory(m_device, &allocateInfo, null, &newMemory)
            != VkResult.VK_SUCCESS)
        {
            VulkanNative.vkDestroyBuffer(m_device, newBuffer, null);
            return ErrorCode.Unknown;
        }

        VulkanNative.vkBindBufferMemory(m_device, newBuffer, newMemory, 0);

        void* newMapped = null;
        VulkanNative.vkMapMemory(m_device, newMemory, 0, newSize, 0, &newMapped);

        if ((m_stagingMapped != null) && (m_stagingOffset > 0) && (newMapped != null))
        {
            Buffer.MemoryCopy(m_stagingMapped, newMapped, newSize, m_stagingOffset);
        }

        if (m_stagingMapped != null)
        {
            VulkanNative.vkUnmapMemory(m_device, m_stagingMemory);
        }

        if (m_stagingMemory != VkDeviceMemory.Null)
        {
            VulkanNative.vkFreeMemory(m_device, m_stagingMemory, null);
        }

        if (m_stagingBuffer != VkBuffer.Null)
        {
            VulkanNative.vkDestroyBuffer(m_device, m_stagingBuffer, null);
        }

        m_stagingBuffer = newBuffer;
        m_stagingMemory = newMemory;
        m_stagingMapped = newMapped;
        m_stagingSize = newSize;
        return Result.Ok;
    }

    /// Host visible AND host coherent, so a write is seen by the GPU without an explicit
    /// flush of the mapped range.
    private int FindHostVisibleMemoryType(uint typeBits)
    {
        VkPhysicalDeviceMemoryProperties properties = default;
        VulkanNative.vkGetPhysicalDeviceMemoryProperties(m_physicalDevice, &properties);

        const VkMemoryPropertyFlags wanted =
            VkMemoryPropertyFlags.VK_MEMORY_PROPERTY_HOST_VISIBLE_BIT
            | VkMemoryPropertyFlags.VK_MEMORY_PROPERTY_HOST_COHERENT_BIT;

        Span<VkMemoryType> types = properties.MemoryTypes();
        for (uint i = 0; i < properties.memoryTypeCount; i++)
        {
            if ((typeBits & (1u << (int)i)) == 0)
            {
                continue;
            }

            if ((types[(int)i].propertyFlags & wanted) == wanted)
            {
                return (int)i;
            }
        }

        return -1;
    }

    private VkCommandBuffer RecordCommands()
    {
        if (m_commandPool == VkCommandPool.Null)
        {
            VkCommandPoolCreateInfo poolInfo = new VkCommandPoolCreateInfo();

            // Transient: every buffer from this pool is submitted once and then reset.
            poolInfo.flags = VkCommandPoolCreateFlags.VK_COMMAND_POOL_CREATE_TRANSIENT_BIT;
            poolInfo.queueFamilyIndex = m_queueFamilyIndex;

            VkCommandPool pool;
            if (VulkanNative.vkCreateCommandPool(m_device, &poolInfo, null, &pool)
                != VkResult.VK_SUCCESS)
            {
                return VkCommandBuffer.Null;
            }

            m_commandPool = pool;
        }

        VkCommandBufferAllocateInfo allocateInfo = new VkCommandBufferAllocateInfo();
        allocateInfo.commandPool = m_commandPool;
        allocateInfo.level = VkCommandBufferLevel.VK_COMMAND_BUFFER_LEVEL_PRIMARY;
        allocateInfo.commandBufferCount = 1;

        VkCommandBuffer commandBuffer = VkCommandBuffer.Null;
        if (VulkanNative.vkAllocateCommandBuffers(m_device, &allocateInfo, &commandBuffer)
            != VkResult.VK_SUCCESS)
        {
            return VkCommandBuffer.Null;
        }

        VkCommandBufferBeginInfo beginInfo = new VkCommandBufferBeginInfo();
        beginInfo.flags =
            VkCommandBufferUsageFlags.VK_COMMAND_BUFFER_USAGE_ONE_TIME_SUBMIT_BIT;
        VkResult begun = VulkanNative.vkBeginCommandBuffer(commandBuffer, &beginInfo);
        if (begun != VkResult.VK_SUCCESS)
        {
            VulkanConversions.ReportVkFailure(ref m_recordFailureReported,
                "vkBeginCommandBuffer (uploads)", begun);
            VulkanNative.vkFreeCommandBuffers(m_device, m_commandPool, 1, &commandBuffer);
            return VkCommandBuffer.Null;
        }

        foreach (BufferCopy copy in m_bufferCopies)
        {
            VulkanBuffer? destination = VulkanTables.LookUp(Tables, copy.Dst);
            if (destination == null)
            {
                continue; // destroyed since it was staged
            }

            VkBufferCopy region = new VkBufferCopy();
            region.srcOffset = copy.StagingOffset;
            region.dstOffset = copy.DstOffset;
            region.size = copy.Size;
            VulkanNative.vkCmdCopyBuffer(commandBuffer, m_stagingBuffer, destination.Handle,
                1, &region);
        }

        foreach (TextureCopy copy in m_textureCopies)
        {
            RecordTextureCopy(commandBuffer, copy);
        }

        VkResult ended = VulkanNative.vkEndCommandBuffer(commandBuffer);
        if (ended != VkResult.VK_SUCCESS)
        {
            VulkanConversions.ReportVkFailure(ref m_recordFailureReported,
                "vkEndCommandBuffer (uploads)", ended);
            VulkanNative.vkFreeCommandBuffers(m_device, m_commandPool, 1, &commandBuffer);
            return VkCommandBuffer.Null;
        }

        return commandBuffer;
    }

    private void RecordTextureCopy(VkCommandBuffer commandBuffer, TextureCopy copy)
    {
        VulkanTexture? texture = VulkanTables.LookUp(Tables, copy.Dst);
        if (texture == null)
        {
            return; // destroyed since it was staged
        }

        VkImageAspectFlags aspect =
            VulkanConversions.GetAspectMask(texture.Desc.Format);

        VkImageSubresourceRange range = new VkImageSubresourceRange();
        range.aspectMask = aspect;
        range.baseMipLevel = copy.MipLevel;
        range.levelCount = 1;
        range.baseArrayLayer = copy.ArrayLayer;
        range.layerCount = 1;

        // From the layout the image is tracked in, not UNDEFINED: a copy into part of a
        // subresource keeps the rest, and an image the GPU has used waits for that use.
        VkImageLayout oldLayout = texture.GetSubresourceLayout(copy.MipLevel, copy.ArrayLayer);
        bool fresh = oldLayout == VkImageLayout.VK_IMAGE_LAYOUT_UNDEFINED;
        VkImageMemoryBarrier before = new VkImageMemoryBarrier();
        before.srcAccessMask = fresh
            ? VkAccessFlags.VK_ACCESS_NONE
            : VkAccessFlags.VK_ACCESS_MEMORY_WRITE_BIT;
        before.dstAccessMask = VkAccessFlags.VK_ACCESS_TRANSFER_WRITE_BIT;
        before.oldLayout = oldLayout;
        before.newLayout = VkImageLayout.VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL;
        before.srcQueueFamilyIndex = VulkanNative.VK_QUEUE_FAMILY_IGNORED;
        before.dstQueueFamilyIndex = VulkanNative.VK_QUEUE_FAMILY_IGNORED;
        before.image = texture.Handle;
        before.subresourceRange = range;
        VulkanNative.vkCmdPipelineBarrier(commandBuffer,
            fresh
                ? VkPipelineStageFlags.VK_PIPELINE_STAGE_TOP_OF_PIPE_BIT
                : VkPipelineStageFlags.VK_PIPELINE_STAGE_ALL_COMMANDS_BIT,
            VkPipelineStageFlags.VK_PIPELINE_STAGE_TRANSFER_BIT, default, 0, null, 0, null,
            1, &before);

        VkBufferImageCopy region = new VkBufferImageCopy();

        // The layout's offset is where the image starts WITHIN the staged bytes, on top of
        // where the staging allocation itself begins.
        region.bufferOffset = copy.StagingOffset + copy.Layout.Offset;

        // In TEXELS, not bytes, and zero means tightly packed to the copy extent.
        region.bufferRowLength = RowLengthInTexels(copy);
        region.bufferImageHeight = HasTexelStride(copy.Format)
            ? copy.Layout.RowsPerImage
            : 0;
        region.imageSubresource.aspectMask = aspect;
        region.imageSubresource.mipLevel = copy.MipLevel;
        region.imageSubresource.baseArrayLayer = copy.ArrayLayer;
        region.imageSubresource.layerCount = 1;
        region.imageExtent = new VkExtent3D
        {
            width = copy.Extent.Width,
            height = copy.Extent.Height,
            depth = copy.Extent.Depth,
        };
        VulkanNative.vkCmdCopyBufferToImage(commandBuffer, m_stagingBuffer, texture.Handle,
            VkImageLayout.VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL, 1, &region);

        VkImageMemoryBarrier after = before;
        after.srcAccessMask = VkAccessFlags.VK_ACCESS_TRANSFER_WRITE_BIT;
        after.dstAccessMask = VkAccessFlags.VK_ACCESS_SHADER_READ_BIT;
        after.oldLayout = VkImageLayout.VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL;
        after.newLayout = VkImageLayout.VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL;

        // Any stage may read it next (a vertex or compute shader as well as a fragment one),
        // and the batch may run on a family without graphics stages: ALL_COMMANDS is valid on
        // every one.
        VulkanNative.vkCmdPipelineBarrier(commandBuffer,
            VkPipelineStageFlags.VK_PIPELINE_STAGE_TRANSFER_BIT,
            VkPipelineStageFlags.VK_PIPELINE_STAGE_ALL_COMMANDS_BIT, default, 0, null, 0,
            null, 1, &after);

        // The batch leaves every uploaded subresource readable by a shader, so the tracked
        // layout has to say so or the next barrier transitions from the wrong one.
        texture.SetSubresourceLayout(copy.MipLevel, 1, copy.ArrayLayer, 1,
            VkImageLayout.VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL);
    }

    /// Converts the layout's byte stride to the texel stride Vulkan wants.
    ///
    /// Zero means tightly packed, which is the answer in two cases: the caller gave no
    /// stride, and the format is block compressed. A compressed format has no bytes per
    /// PIXEL to divide by, and its data is uploaded tightly packed per level, which is the
    /// same rule the command encoder's buffer to texture copy applies.
    private static uint RowLengthInTexels(TextureCopy copy)
    {
        if (copy.Layout.BytesPerRow == 0)
        {
            return 0;
        }

        if (!HasTexelStride(copy.Format))
        {
            return 0;
        }

        return copy.Layout.BytesPerRow / TextureFormats.BytesPerPixel(copy.Format);
    }

    /// Whether a stride in this format can be expressed in texels at all.
    private static bool HasTexelStride(TextureFormat format) =>
        TextureFormats.BytesPerPixel(format) > 0;
}
