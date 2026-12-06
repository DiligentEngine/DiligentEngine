using Diligent.Core;
using Evergine.Bindings.Vulkan;

namespace Diligent.RHI.Vulkan;

/// A Vulkan buffer and the memory behind it.
public sealed unsafe class VulkanBuffer : IBuffer
{
    private BufferDesc m_desc;
    private VkBuffer m_buffer;
    private VkDeviceMemory m_memory;

    /// The bytes the driver allocated for it (IDevice.Counters).
    private ulong m_allocationSize;

    private void* m_mapped;

    /// The device the mapping belongs to, for Map's invalidate and Unmap's flush.
    private VkDevice m_device;

    /// Mapped memory that is not coherent, so it needs Map's invalidate and Unmap's flush.
    private bool m_nonCoherent;

    public BufferDesc Desc => m_desc;

    public ulong AllocationSize => m_allocationSize;

    public VkBuffer Handle => m_buffer;

    public VkDeviceMemory Memory => m_memory;

    public Result Initialize(VkDevice device, VulkanAdapter adapter, BufferDesc desc)
    {
        m_desc = desc;

        VkBufferCreateInfo createInfo = new VkBufferCreateInfo();
        createInfo.size = desc.Size;
        createInfo.usage = VulkanConversions.ToVkBufferUsage(desc.Usage);
        createInfo.sharingMode = VkSharingMode.VK_SHARING_MODE_EXCLUSIVE;

        VkBuffer buffer;
        if (VulkanNative.vkCreateBuffer(device, &createInfo, null, &buffer)
            != VkResult.VK_SUCCESS)
        {
            return ErrorCode.Unknown;
        }

        m_buffer = buffer;

        VkMemoryRequirements requirements = default;
        VulkanNative.vkGetBufferMemoryRequirements(device, m_buffer, &requirements);

        VkMemoryPropertyFlags memoryFlags = VulkanAdapter.GetMemoryFlags(desc.Memory);
        int memoryType = -1;

        // A readback reads best from cached memory; coherent as well where the device has it,
        // so no cache maintenance is needed (Map invalidates otherwise).
        if (desc.Memory == MemoryLocation.GpuToCpu)
        {
            memoryType = adapter.FindMemoryType(requirements.memoryTypeBits,
                memoryFlags | VkMemoryPropertyFlags.VK_MEMORY_PROPERTY_HOST_COHERENT_BIT);
        }

        if (memoryType < 0)
        {
            memoryType = adapter.FindMemoryType(requirements.memoryTypeBits, memoryFlags);
        }

        // Auto asked for device local and the device has none of the right kind, so fall
        // back to host visible: Auto means "you choose", and refusing would be the one
        // answer it does not allow.
        if ((memoryType < 0) && (desc.Memory == MemoryLocation.Auto))
        {
            memoryType = adapter.FindMemoryType(requirements.memoryTypeBits,
                VkMemoryPropertyFlags.VK_MEMORY_PROPERTY_HOST_VISIBLE_BIT
                | VkMemoryPropertyFlags.VK_MEMORY_PROPERTY_HOST_COHERENT_BIT);
        }

        if (memoryType < 0)
        {
            VulkanNative.vkDestroyBuffer(device, m_buffer, null);
            m_buffer = VkBuffer.Null;
            return ErrorCode.Unknown;
        }

        // A buffer a shader or a build reaches by ADDRESS has to say so at allocation time,
        // not only at creation, or taking its address later fails.
        bool needsDeviceAddress = desc.Usage.HasFlag(BufferUsage.AccelStructInput)
            || desc.Usage.HasFlag(BufferUsage.ShaderBindingTable)
            || desc.Usage.HasFlag(BufferUsage.AccelStructScratch);

        VkMemoryAllocateFlagsInfo allocateFlags = new VkMemoryAllocateFlagsInfo();
        if (needsDeviceAddress)
        {
            allocateFlags.flags =
                VkMemoryAllocateFlags.VK_MEMORY_ALLOCATE_DEVICE_ADDRESS_BIT;
        }

        VkMemoryAllocateInfo allocateInfo = new VkMemoryAllocateInfo();
        if (needsDeviceAddress)
        {
            allocateInfo.pNext = &allocateFlags;
        }

        allocateInfo.allocationSize = requirements.size;
        allocateInfo.memoryTypeIndex = (uint)memoryType;

        VkDeviceMemory memory;
        if (VulkanNative.vkAllocateMemory(device, &allocateInfo, null, &memory)
            != VkResult.VK_SUCCESS)
        {
            VulkanNative.vkDestroyBuffer(device, m_buffer, null);
            m_buffer = VkBuffer.Null;
            return ErrorCode.Unknown;
        }

        m_memory = memory;
        VulkanNative.vkBindBufferMemory(device, m_buffer, m_memory, 0);
        m_allocationSize = requirements.size;
        m_device = device;
        m_nonCoherent = !adapter.GetMemoryTypeFlags(memoryType)
            .HasFlag(VkMemoryPropertyFlags.VK_MEMORY_PROPERTY_HOST_COHERENT_BIT);

        // Host visible memory is mapped ONCE and stays mapped for the buffer's life.
        // Mapping is not free, and a per frame uniform buffer would otherwise pay for it
        // every frame.
        if ((desc.Memory == MemoryLocation.CpuToGpu)
            || (desc.Memory == MemoryLocation.GpuToCpu))
        {
            void* mapped;
            VulkanNative.vkMapMemory(device, m_memory, 0, desc.Size, 0, &mapped);
            m_mapped = mapped;
        }

        return Result.Ok;
    }

    public void Cleanup(VkDevice device)
    {
        if (m_mapped != null)
        {
            VulkanNative.vkUnmapMemory(device, m_memory);
            m_mapped = null;
        }

        if (m_memory != VkDeviceMemory.Null)
        {
            VulkanNative.vkFreeMemory(device, m_memory, null);
            m_memory = VkDeviceMemory.Null;
        }

        if (m_buffer != VkBuffer.Null)
        {
            VulkanNative.vkDestroyBuffer(device, m_buffer, null);
            m_buffer = VkBuffer.Null;
        }
    }

    /// Null for a device local buffer, which is not mappable at all.
    ///
    /// The mapping is persistent. On memory that is not coherent (a readback's cached memory
    /// on some GPUs, Mali's among them) the CPU's cache can hold stale lines over what the GPU
    /// wrote, so Map invalidates them: a read after the GPU's work (its fence waited) sees it.
    public void* Map()
    {
        if (m_nonCoherent && (m_mapped != null))
        {
            VkMappedMemoryRange range = new VkMappedMemoryRange();
            range.memory = m_memory;
            range.offset = 0;
            range.size = VulkanNative.VK_WHOLE_SIZE;
            VulkanNative.vkInvalidateMappedMemoryRanges(m_device, 1, &range);
        }

        return m_mapped;
    }

    /// The mapping is persistent, so this does not unmap; on memory that is not coherent it
    /// flushes what the CPU wrote.
    public void Unmap()
    {
        if (m_nonCoherent && (m_mapped != null))
        {
            VkMappedMemoryRange range = new VkMappedMemoryRange();
            range.memory = m_memory;
            range.offset = 0;
            range.size = VulkanNative.VK_WHOLE_SIZE;
            VulkanNative.vkFlushMappedMemoryRanges(m_device, 1, &range);
        }
    }
}
