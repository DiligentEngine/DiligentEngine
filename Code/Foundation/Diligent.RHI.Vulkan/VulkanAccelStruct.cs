using Diligent.Core;
using Evergine.Bindings.Vulkan;

namespace Diligent.RHI.Vulkan;

/// A ray tracing acceleration structure, and the buffer it lives in.
///
/// The structure is not an allocation of its own: it is built INTO a buffer the caller
/// sizes and owns, so this holds both and frees them together.
public sealed unsafe class VulkanAccelStruct : IAccelStruct
{
    private VkAccelerationStructureKHR m_accelStruct;
    private VkBuffer m_buffer;
    private VkDeviceMemory m_memory;
    private AccelStructType m_type = AccelStructType.BottomLevel;
    private ulong m_deviceAddress;

    public AccelStructType Type => m_type;

    /// The address a shader or a top level build refers to it by. Ray tracing structures
    /// reference each other by address rather than by handle.
    public ulong DeviceAddress => m_deviceAddress;

    public VkAccelerationStructureKHR Handle => m_accelStruct;

    public Result Initialize(VkDevice device, VulkanAdapter adapter, AccelStructDesc desc,
        ulong size)
    {
        m_type = desc.Type;

        VkBufferCreateInfo bufferInfo = new VkBufferCreateInfo();
        bufferInfo.size = size;
        bufferInfo.usage =
            VkBufferUsageFlags.VK_BUFFER_USAGE_ACCELERATION_STRUCTURE_STORAGE_BIT_KHR
            | VkBufferUsageFlags.VK_BUFFER_USAGE_SHADER_DEVICE_ADDRESS_BIT;

        VkBuffer buffer;
        if (VulkanNative.vkCreateBuffer(device, &bufferInfo, null, &buffer)
            != VkResult.VK_SUCCESS)
        {
            return ErrorCode.Unknown;
        }

        m_buffer = buffer;

        VkMemoryRequirements requirements = default;
        VulkanNative.vkGetBufferMemoryRequirements(device, m_buffer, &requirements);

        int memoryType = adapter.FindMemoryType(requirements.memoryTypeBits,
            VkMemoryPropertyFlags.VK_MEMORY_PROPERTY_DEVICE_LOCAL_BIT);
        if (memoryType < 0)
        {
            VulkanNative.vkDestroyBuffer(device, m_buffer, null);
            m_buffer = VkBuffer.Null;
            return ErrorCode.Unknown;
        }

        // The buffer is reached by address during a build, so the allocation has to permit
        // that as well as the buffer's own usage flag.
        VkMemoryAllocateFlagsInfo allocateFlags = new VkMemoryAllocateFlagsInfo();
        allocateFlags.flags = VkMemoryAllocateFlags.VK_MEMORY_ALLOCATE_DEVICE_ADDRESS_BIT;

        VkMemoryAllocateInfo allocateInfo = new VkMemoryAllocateInfo();
        allocateInfo.pNext = &allocateFlags;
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

        VkAccelerationStructureCreateInfoKHR createInfo =
            new VkAccelerationStructureCreateInfoKHR();
        createInfo.buffer = m_buffer;
        createInfo.size = size;
        createInfo.type = (desc.Type == AccelStructType.TopLevel)
            ? VkAccelerationStructureTypeKHR.VK_ACCELERATION_STRUCTURE_TYPE_TOP_LEVEL_KHR
            : VkAccelerationStructureTypeKHR.VK_ACCELERATION_STRUCTURE_TYPE_BOTTOM_LEVEL_KHR;

        VkAccelerationStructureKHR accelStruct;
        if (VulkanNative.vkCreateAccelerationStructureKHR(device, &createInfo, null,
            &accelStruct) != VkResult.VK_SUCCESS)
        {
            return ErrorCode.Unknown;
        }

        m_accelStruct = accelStruct;

        VkAccelerationStructureDeviceAddressInfoKHR addressInfo =
            new VkAccelerationStructureDeviceAddressInfoKHR();
        addressInfo.accelerationStructure = m_accelStruct;
        m_deviceAddress = VulkanNative.vkGetAccelerationStructureDeviceAddressKHR(device,
            &addressInfo);

        return Result.Ok;
    }

    public void Cleanup(VkDevice device)
    {
        if (m_accelStruct != VkAccelerationStructureKHR.Null)
        {
            VulkanNative.vkDestroyAccelerationStructureKHR(device, m_accelStruct, null);
            m_accelStruct = VkAccelerationStructureKHR.Null;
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
}
