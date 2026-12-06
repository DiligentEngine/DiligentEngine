using System;
using System.Runtime.InteropServices;

namespace Evergine.Bindings.Vulkan
{
	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBaseOutStructure
	{
		public VkStructureType sType;
		public VkBaseOutStructure* pNext;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBaseInStructure
	{
		public VkStructureType sType;
		public VkBaseInStructure* pNext;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkOffset2D
	{
		public int x;
		public int y;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkOffset3D
	{
		public int x;
		public int y;
		public int z;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkExtent2D
	{
		public uint width;
		public uint height;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkExtent3D
	{
		public uint width;
		public uint height;
		public uint depth;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkViewport
	{
		public float x;
		public float y;
		public float width;
		public float height;
		public float minDepth;
		public float maxDepth;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkRect2D
	{
		public VkOffset2D offset;
		public VkExtent2D extent;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkClearRect
	{
		public VkRect2D rect;
		public uint baseArrayLayer;
		public uint layerCount;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkComponentMapping
	{
		public VkComponentSwizzle r;
		public VkComponentSwizzle g;
		public VkComponentSwizzle b;
		public VkComponentSwizzle a;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceProperties
	{
		public uint apiVersion;
		public uint driverVersion;
		public uint vendorID;
		public uint deviceID;
		public VkPhysicalDeviceType deviceType;
		public fixed byte deviceName[(int)VulkanNative.VK_MAX_PHYSICAL_DEVICE_NAME_SIZE];
		public fixed byte pipelineCacheUUID[(int)VulkanNative.VK_UUID_SIZE];
		public VkPhysicalDeviceLimits limits;
		public VkPhysicalDeviceSparseProperties sparseProperties;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkExtensionProperties
	{
		public fixed byte extensionName[(int)VulkanNative.VK_MAX_EXTENSION_NAME_SIZE];
		public uint specVersion;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkLayerProperties
	{
		public fixed byte layerName[(int)VulkanNative.VK_MAX_EXTENSION_NAME_SIZE];
		public uint specVersion;
		public uint implementationVersion;
		public fixed byte description[(int)VulkanNative.VK_MAX_DESCRIPTION_SIZE];
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkApplicationInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_APPLICATION_INFO;
		public void* pNext;
		public byte* pApplicationName;
		public uint applicationVersion;
		public byte* pEngineName;
		public uint engineVersion;
		public uint apiVersion;

		public VkApplicationInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAllocationCallbacks
	{
		public void* pUserData;
		public IntPtr pfnAllocation;
		public IntPtr pfnReallocation;
		public IntPtr pfnFree;
		public IntPtr pfnInternalAllocation;
		public IntPtr pfnInternalFree;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDeviceQueueCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEVICE_QUEUE_CREATE_INFO;
		public void* pNext;
		public VkDeviceQueueCreateFlags flags;
		public uint queueFamilyIndex;
		public uint queueCount;
		public float* pQueuePriorities;

		public VkDeviceQueueCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDeviceCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEVICE_CREATE_INFO;
		public void* pNext;
		public uint flags;
		public uint queueCreateInfoCount;
		public VkDeviceQueueCreateInfo* pQueueCreateInfos;
		public uint enabledLayerCount;
		public byte** ppEnabledLayerNames;
		public uint enabledExtensionCount;
		public byte** ppEnabledExtensionNames;
		public VkPhysicalDeviceFeatures* pEnabledFeatures;

		public VkDeviceCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkInstanceCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_INSTANCE_CREATE_INFO;
		public void* pNext;
		public VkInstanceCreateFlags flags;
		public VkApplicationInfo* pApplicationInfo;
		public uint enabledLayerCount;
		public byte** ppEnabledLayerNames;
		public uint enabledExtensionCount;
		public byte** ppEnabledExtensionNames;

		public VkInstanceCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkQueueFamilyProperties
	{
		public VkQueueFlags queueFlags;
		public uint queueCount;
		public uint timestampValidBits;
		public VkExtent3D minImageTransferGranularity;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceMemoryProperties
	{
		public uint memoryTypeCount;
		public VkMemoryType memoryTypes_0;
		public VkMemoryType memoryTypes_1;
		public VkMemoryType memoryTypes_2;
		public VkMemoryType memoryTypes_3;
		public VkMemoryType memoryTypes_4;
		public VkMemoryType memoryTypes_5;
		public VkMemoryType memoryTypes_6;
		public VkMemoryType memoryTypes_7;
		public VkMemoryType memoryTypes_8;
		public VkMemoryType memoryTypes_9;
		public VkMemoryType memoryTypes_10;
		public VkMemoryType memoryTypes_11;
		public VkMemoryType memoryTypes_12;
		public VkMemoryType memoryTypes_13;
		public VkMemoryType memoryTypes_14;
		public VkMemoryType memoryTypes_15;
		public VkMemoryType memoryTypes_16;
		public VkMemoryType memoryTypes_17;
		public VkMemoryType memoryTypes_18;
		public VkMemoryType memoryTypes_19;
		public VkMemoryType memoryTypes_20;
		public VkMemoryType memoryTypes_21;
		public VkMemoryType memoryTypes_22;
		public VkMemoryType memoryTypes_23;
		public VkMemoryType memoryTypes_24;
		public VkMemoryType memoryTypes_25;
		public VkMemoryType memoryTypes_26;
		public VkMemoryType memoryTypes_27;
		public VkMemoryType memoryTypes_28;
		public VkMemoryType memoryTypes_29;
		public VkMemoryType memoryTypes_30;
		public VkMemoryType memoryTypes_31;
		public uint memoryHeapCount;
		public VkMemoryHeap memoryHeaps_0;
		public VkMemoryHeap memoryHeaps_1;
		public VkMemoryHeap memoryHeaps_2;
		public VkMemoryHeap memoryHeaps_3;
		public VkMemoryHeap memoryHeaps_4;
		public VkMemoryHeap memoryHeaps_5;
		public VkMemoryHeap memoryHeaps_6;
		public VkMemoryHeap memoryHeaps_7;
		public VkMemoryHeap memoryHeaps_8;
		public VkMemoryHeap memoryHeaps_9;
		public VkMemoryHeap memoryHeaps_10;
		public VkMemoryHeap memoryHeaps_11;
		public VkMemoryHeap memoryHeaps_12;
		public VkMemoryHeap memoryHeaps_13;
		public VkMemoryHeap memoryHeaps_14;
		public VkMemoryHeap memoryHeaps_15;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMemoryAllocateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_MEMORY_ALLOCATE_INFO;
		public void* pNext;
		public ulong allocationSize;
		public uint memoryTypeIndex;

		public VkMemoryAllocateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMemoryRequirements
	{
		public ulong size;
		public ulong alignment;
		public uint memoryTypeBits;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSparseImageFormatProperties
	{
		public VkImageAspectFlags aspectMask;
		public VkExtent3D imageGranularity;
		public VkSparseImageFormatFlags flags;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSparseImageMemoryRequirements
	{
		public VkSparseImageFormatProperties formatProperties;
		public uint imageMipTailFirstLod;
		public ulong imageMipTailSize;
		public ulong imageMipTailOffset;
		public ulong imageMipTailStride;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMemoryType
	{
		public VkMemoryPropertyFlags propertyFlags;
		public uint heapIndex;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMemoryHeap
	{
		public ulong size;
		public VkMemoryHeapFlags flags;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMappedMemoryRange
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_MAPPED_MEMORY_RANGE;
		public void* pNext;
		public VkDeviceMemory memory;
		public ulong offset;
		public ulong size;

		public VkMappedMemoryRange()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkFormatProperties
	{
		public VkFormatFeatureFlags linearTilingFeatures;
		public VkFormatFeatureFlags optimalTilingFeatures;
		public VkFormatFeatureFlags bufferFeatures;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageFormatProperties
	{
		public VkExtent3D maxExtent;
		public uint maxMipLevels;
		public uint maxArrayLayers;
		public VkSampleCountFlags sampleCounts;
		public ulong maxResourceSize;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDescriptorBufferInfo
	{
		public VkBuffer buffer;
		public ulong offset;
		public ulong range;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDescriptorImageInfo
	{
		public VkSampler sampler;
		public VkImageView imageView;
		public VkImageLayout imageLayout;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkWriteDescriptorSet
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_WRITE_DESCRIPTOR_SET;
		public void* pNext;
		public VkDescriptorSet dstSet;
		public uint dstBinding;
		public uint dstArrayElement;
		public uint descriptorCount;
		public VkDescriptorType descriptorType;
		public VkDescriptorImageInfo* pImageInfo;
		public VkDescriptorBufferInfo* pBufferInfo;
		public VkBufferView* pTexelBufferView;

		public VkWriteDescriptorSet()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCopyDescriptorSet
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_COPY_DESCRIPTOR_SET;
		public void* pNext;
		public VkDescriptorSet srcSet;
		public uint srcBinding;
		public uint srcArrayElement;
		public VkDescriptorSet dstSet;
		public uint dstBinding;
		public uint dstArrayElement;
		public uint descriptorCount;

		public VkCopyDescriptorSet()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBufferUsageFlags2CreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_BUFFER_USAGE_FLAGS_2_CREATE_INFO;
		public void* pNext;
		public ulong usage;

		public VkBufferUsageFlags2CreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBufferCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_BUFFER_CREATE_INFO;
		public void* pNext;
		public VkBufferCreateFlags flags;
		public ulong size;
		public VkBufferUsageFlags usage;
		public VkSharingMode sharingMode;
		public uint queueFamilyIndexCount;
		public uint* pQueueFamilyIndices;

		public VkBufferCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBufferViewCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_BUFFER_VIEW_CREATE_INFO;
		public void* pNext;
		public uint flags;
		public VkBuffer buffer;
		public VkFormat format;
		public ulong offset;
		public ulong range;

		public VkBufferViewCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageSubresource
	{
		public VkImageAspectFlags aspectMask;
		public uint mipLevel;
		public uint arrayLayer;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageSubresourceLayers
	{
		public VkImageAspectFlags aspectMask;
		public uint mipLevel;
		public uint baseArrayLayer;
		public uint layerCount;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageSubresourceRange
	{
		public VkImageAspectFlags aspectMask;
		public uint baseMipLevel;
		public uint levelCount;
		public uint baseArrayLayer;
		public uint layerCount;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMemoryBarrier
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_MEMORY_BARRIER;
		public void* pNext;
		public VkAccessFlags srcAccessMask;
		public VkAccessFlags dstAccessMask;

		public VkMemoryBarrier()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBufferMemoryBarrier
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_BUFFER_MEMORY_BARRIER;
		public void* pNext;
		public VkAccessFlags srcAccessMask;
		public VkAccessFlags dstAccessMask;
		public uint srcQueueFamilyIndex;
		public uint dstQueueFamilyIndex;
		public VkBuffer buffer;
		public ulong offset;
		public ulong size;

		public VkBufferMemoryBarrier()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageMemoryBarrier
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMAGE_MEMORY_BARRIER;
		public void* pNext;
		public VkAccessFlags srcAccessMask;
		public VkAccessFlags dstAccessMask;
		public VkImageLayout oldLayout;
		public VkImageLayout newLayout;
		public uint srcQueueFamilyIndex;
		public uint dstQueueFamilyIndex;
		public VkImage image;
		public VkImageSubresourceRange subresourceRange;

		public VkImageMemoryBarrier()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMAGE_CREATE_INFO;
		public void* pNext;
		public VkImageCreateFlags flags;
		public VkImageType imageType;
		public VkFormat format;
		public VkExtent3D extent;
		public uint mipLevels;
		public uint arrayLayers;
		public VkSampleCountFlags samples;
		public VkImageTiling tiling;
		public VkImageUsageFlags usage;
		public VkSharingMode sharingMode;
		public uint queueFamilyIndexCount;
		public uint* pQueueFamilyIndices;
		public VkImageLayout initialLayout;

		public VkImageCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageCreateFlags2CreateInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMAGE_CREATE_FLAGS_2_CREATE_INFO_KHR;
		public void* pNext;
		public ulong flags;

		public VkImageCreateFlags2CreateInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageUsageFlags2CreateInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMAGE_USAGE_FLAGS_2_CREATE_INFO_KHR;
		public void* pNext;
		public ulong usage;

		public VkImageUsageFlags2CreateInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSubresourceLayout
	{
		public ulong offset;
		public ulong size;
		public ulong rowPitch;
		public ulong arrayPitch;
		public ulong depthPitch;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageViewCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMAGE_VIEW_CREATE_INFO;
		public void* pNext;
		public VkImageViewCreateFlags flags;
		public VkImage image;
		public VkImageViewType viewType;
		public VkFormat format;
		public VkComponentMapping components;
		public VkImageSubresourceRange subresourceRange;

		public VkImageViewCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBufferCopy
	{
		public ulong srcOffset;
		public ulong dstOffset;
		public ulong size;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSparseMemoryBind
	{
		public ulong resourceOffset;
		public ulong size;
		public VkDeviceMemory memory;
		public ulong memoryOffset;
		public VkSparseMemoryBindFlags flags;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSparseImageMemoryBind
	{
		public VkImageSubresource subresource;
		public VkOffset3D offset;
		public VkExtent3D extent;
		public VkDeviceMemory memory;
		public ulong memoryOffset;
		public VkSparseMemoryBindFlags flags;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSparseBufferMemoryBindInfo
	{
		public VkBuffer buffer;
		public uint bindCount;
		public VkSparseMemoryBind* pBinds;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSparseImageOpaqueMemoryBindInfo
	{
		public VkImage image;
		public uint bindCount;
		public VkSparseMemoryBind* pBinds;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSparseImageMemoryBindInfo
	{
		public VkImage image;
		public uint bindCount;
		public VkSparseImageMemoryBind* pBinds;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBindSparseInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_BIND_SPARSE_INFO;
		public void* pNext;
		public uint waitSemaphoreCount;
		public VkSemaphore* pWaitSemaphores;
		public uint bufferBindCount;
		public VkSparseBufferMemoryBindInfo* pBufferBinds;
		public uint imageOpaqueBindCount;
		public VkSparseImageOpaqueMemoryBindInfo* pImageOpaqueBinds;
		public uint imageBindCount;
		public VkSparseImageMemoryBindInfo* pImageBinds;
		public uint signalSemaphoreCount;
		public VkSemaphore* pSignalSemaphores;

		public VkBindSparseInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageCopy
	{
		public VkImageSubresourceLayers srcSubresource;
		public VkOffset3D srcOffset;
		public VkImageSubresourceLayers dstSubresource;
		public VkOffset3D dstOffset;
		public VkExtent3D extent;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageBlit
	{
		public VkImageSubresourceLayers srcSubresource;
		public VkOffset3D srcOffsets_0;
		public VkOffset3D srcOffsets_1;
		public VkImageSubresourceLayers dstSubresource;
		public VkOffset3D dstOffsets_0;
		public VkOffset3D dstOffsets_1;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBufferImageCopy
	{
		public ulong bufferOffset;
		public uint bufferRowLength;
		public uint bufferImageHeight;
		public VkImageSubresourceLayers imageSubresource;
		public VkOffset3D imageOffset;
		public VkExtent3D imageExtent;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkStridedDeviceAddressRangeKHR
	{
		public ulong address;
		public ulong size;
		public ulong stride;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCopyMemoryIndirectCommandKHR
	{
		public ulong srcAddress;
		public ulong dstAddress;
		public ulong size;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCopyMemoryIndirectInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_COPY_MEMORY_INDIRECT_INFO_KHR;
		public void* pNext;
		public VkAddressCopyFlagsKHR srcCopyFlags;
		public VkAddressCopyFlagsKHR dstCopyFlags;
		public uint copyCount;
		public VkStridedDeviceAddressRangeKHR copyAddressRange;

		public VkCopyMemoryIndirectInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCopyMemoryToImageIndirectCommandKHR
	{
		public ulong srcAddress;
		public uint bufferRowLength;
		public uint bufferImageHeight;
		public VkImageSubresourceLayers imageSubresource;
		public VkOffset3D imageOffset;
		public VkExtent3D imageExtent;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCopyMemoryToImageIndirectInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_COPY_MEMORY_TO_IMAGE_INDIRECT_INFO_KHR;
		public void* pNext;
		public VkAddressCopyFlagsKHR srcCopyFlags;
		public uint copyCount;
		public VkStridedDeviceAddressRangeKHR copyAddressRange;
		public VkImage dstImage;
		public VkImageLayout dstImageLayout;
		public VkImageSubresourceLayers* pImageSubresources;

		public VkCopyMemoryToImageIndirectInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageResolve
	{
		public VkImageSubresourceLayers srcSubresource;
		public VkOffset3D srcOffset;
		public VkImageSubresourceLayers dstSubresource;
		public VkOffset3D dstOffset;
		public VkExtent3D extent;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkShaderModuleCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SHADER_MODULE_CREATE_INFO;
		public void* pNext;
		public uint flags;
		public UIntPtr codeSize;
		public uint* pCode;

		public VkShaderModuleCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDescriptorSetLayoutBinding
	{
		public uint binding;
		public VkDescriptorType descriptorType;
		public uint descriptorCount;
		public VkShaderStageFlags stageFlags;
		public VkSampler* pImmutableSamplers;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDescriptorSetLayoutCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DESCRIPTOR_SET_LAYOUT_CREATE_INFO;
		public void* pNext;
		public VkDescriptorSetLayoutCreateFlags flags;
		public uint bindingCount;
		public VkDescriptorSetLayoutBinding* pBindings;

		public VkDescriptorSetLayoutCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDescriptorPoolSize
	{
		public VkDescriptorType type;
		public uint descriptorCount;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDescriptorPoolCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DESCRIPTOR_POOL_CREATE_INFO;
		public void* pNext;
		public VkDescriptorPoolCreateFlags flags;
		public uint maxSets;
		public uint poolSizeCount;
		public VkDescriptorPoolSize* pPoolSizes;

		public VkDescriptorPoolCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDescriptorSetAllocateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DESCRIPTOR_SET_ALLOCATE_INFO;
		public void* pNext;
		public VkDescriptorPool descriptorPool;
		public uint descriptorSetCount;
		public VkDescriptorSetLayout* pSetLayouts;

		public VkDescriptorSetAllocateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSpecializationMapEntry
	{
		public uint constantID;
		public uint offset;
		public UIntPtr size;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSpecializationInfo
	{
		public uint mapEntryCount;
		public VkSpecializationMapEntry* pMapEntries;
		public UIntPtr dataSize;
		public void* pData;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineShaderStageCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_SHADER_STAGE_CREATE_INFO;
		public void* pNext;
		public VkPipelineShaderStageCreateFlags flags;
		public VkShaderStageFlags stage;
		public VkShaderModule module;
		public byte* pName;
		public VkSpecializationInfo* pSpecializationInfo;

		public VkPipelineShaderStageCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkComputePipelineCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_COMPUTE_PIPELINE_CREATE_INFO;
		public void* pNext;
		public VkPipelineCreateFlags flags;
		public VkPipelineShaderStageCreateInfo stage;
		public VkPipelineLayout layout;
		public VkPipeline basePipelineHandle;
		public int basePipelineIndex;

		public VkComputePipelineCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkComputePipelineIndirectBufferInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_COMPUTE_PIPELINE_INDIRECT_BUFFER_INFO_NV;
		public void* pNext;
		public ulong deviceAddress;
		public ulong size;
		public ulong pipelineDeviceAddressCaptureReplay;

		public VkComputePipelineIndirectBufferInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineCreateFlags2CreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_CREATE_FLAGS_2_CREATE_INFO;
		public void* pNext;
		public ulong flags;

		public VkPipelineCreateFlags2CreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVertexInputBindingDescription
	{
		public uint binding;
		public uint stride;
		public VkVertexInputRate inputRate;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVertexInputAttributeDescription
	{
		public uint location;
		public uint binding;
		public VkFormat format;
		public uint offset;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineVertexInputStateCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_VERTEX_INPUT_STATE_CREATE_INFO;
		public void* pNext;
		public uint flags;
		public uint vertexBindingDescriptionCount;
		public VkVertexInputBindingDescription* pVertexBindingDescriptions;
		public uint vertexAttributeDescriptionCount;
		public VkVertexInputAttributeDescription* pVertexAttributeDescriptions;

		public VkPipelineVertexInputStateCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineInputAssemblyStateCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_INPUT_ASSEMBLY_STATE_CREATE_INFO;
		public void* pNext;
		public uint flags;
		public VkPrimitiveTopology topology;
		public VkBool32 primitiveRestartEnable;

		public VkPipelineInputAssemblyStateCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineTessellationStateCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_TESSELLATION_STATE_CREATE_INFO;
		public void* pNext;
		public uint flags;
		public uint patchControlPoints;

		public VkPipelineTessellationStateCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineViewportStateCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_VIEWPORT_STATE_CREATE_INFO;
		public void* pNext;
		public uint flags;
		public uint viewportCount;
		public VkViewport* pViewports;
		public uint scissorCount;
		public VkRect2D* pScissors;

		public VkPipelineViewportStateCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineRasterizationStateCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_RASTERIZATION_STATE_CREATE_INFO;
		public void* pNext;
		public uint flags;
		public VkBool32 depthClampEnable;
		public VkBool32 rasterizerDiscardEnable;
		public VkPolygonMode polygonMode;
		public VkCullModeFlags cullMode;
		public VkFrontFace frontFace;
		public VkBool32 depthBiasEnable;
		public float depthBiasConstantFactor;
		public float depthBiasClamp;
		public float depthBiasSlopeFactor;
		public float lineWidth;

		public VkPipelineRasterizationStateCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineMultisampleStateCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_MULTISAMPLE_STATE_CREATE_INFO;
		public void* pNext;
		public uint flags;
		public VkSampleCountFlags rasterizationSamples;
		public VkBool32 sampleShadingEnable;
		public float minSampleShading;
		public uint* pSampleMask;
		public VkBool32 alphaToCoverageEnable;
		public VkBool32 alphaToOneEnable;

		public VkPipelineMultisampleStateCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineColorBlendAttachmentState
	{
		public VkBool32 blendEnable;
		public VkBlendFactor srcColorBlendFactor;
		public VkBlendFactor dstColorBlendFactor;
		public VkBlendOp colorBlendOp;
		public VkBlendFactor srcAlphaBlendFactor;
		public VkBlendFactor dstAlphaBlendFactor;
		public VkBlendOp alphaBlendOp;
		public VkColorComponentFlags colorWriteMask;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineColorBlendStateCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_COLOR_BLEND_STATE_CREATE_INFO;
		public void* pNext;
		public VkPipelineColorBlendStateCreateFlags flags;
		public VkBool32 logicOpEnable;
		public VkLogicOp logicOp;
		public uint attachmentCount;
		public VkPipelineColorBlendAttachmentState* pAttachments;
		public float blendConstants_0;
		public float blendConstants_1;
		public float blendConstants_2;
		public float blendConstants_3;

		public VkPipelineColorBlendStateCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineDynamicStateCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_DYNAMIC_STATE_CREATE_INFO;
		public void* pNext;
		public uint flags;
		public uint dynamicStateCount;
		public VkDynamicState* pDynamicStates;

		public VkPipelineDynamicStateCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkStencilOpState
	{
		public VkStencilOp failOp;
		public VkStencilOp passOp;
		public VkStencilOp depthFailOp;
		public VkCompareOp compareOp;
		public uint compareMask;
		public uint writeMask;
		public uint reference;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineDepthStencilStateCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_DEPTH_STENCIL_STATE_CREATE_INFO;
		public void* pNext;
		public VkPipelineDepthStencilStateCreateFlags flags;
		public VkBool32 depthTestEnable;
		public VkBool32 depthWriteEnable;
		public VkCompareOp depthCompareOp;
		public VkBool32 depthBoundsTestEnable;
		public VkBool32 stencilTestEnable;
		public VkStencilOpState front;
		public VkStencilOpState back;
		public float minDepthBounds;
		public float maxDepthBounds;

		public VkPipelineDepthStencilStateCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkGraphicsPipelineCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_GRAPHICS_PIPELINE_CREATE_INFO;
		public void* pNext;
		public VkPipelineCreateFlags flags;
		public uint stageCount;
		public VkPipelineShaderStageCreateInfo* pStages;
		public VkPipelineVertexInputStateCreateInfo* pVertexInputState;
		public VkPipelineInputAssemblyStateCreateInfo* pInputAssemblyState;
		public VkPipelineTessellationStateCreateInfo* pTessellationState;
		public VkPipelineViewportStateCreateInfo* pViewportState;
		public VkPipelineRasterizationStateCreateInfo* pRasterizationState;
		public VkPipelineMultisampleStateCreateInfo* pMultisampleState;
		public VkPipelineDepthStencilStateCreateInfo* pDepthStencilState;
		public VkPipelineColorBlendStateCreateInfo* pColorBlendState;
		public VkPipelineDynamicStateCreateInfo* pDynamicState;
		public VkPipelineLayout layout;
		public VkRenderPass renderPass;
		public uint subpass;
		public VkPipeline basePipelineHandle;
		public int basePipelineIndex;

		public VkGraphicsPipelineCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineCacheCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_CACHE_CREATE_INFO;
		public void* pNext;
		public VkPipelineCacheCreateFlags flags;
		public UIntPtr initialDataSize;
		public void* pInitialData;

		public VkPipelineCacheCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineCacheHeaderVersionOne
	{
		public uint headerSize;
		public VkPipelineCacheHeaderVersion headerVersion;
		public uint vendorID;
		public uint deviceID;
		public fixed byte pipelineCacheUUID[(int)VulkanNative.VK_UUID_SIZE];
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineCacheStageValidationIndexEntry
	{
		public ulong codeSize;
		public ulong codeOffset;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineCacheSafetyCriticalIndexEntry
	{
		public fixed byte pipelineIdentifier[(int)VulkanNative.VK_UUID_SIZE];
		public ulong pipelineMemorySize;
		public ulong jsonSize;
		public ulong jsonOffset;
		public uint stageIndexCount;
		public uint stageIndexStride;
		public ulong stageIndexOffset;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineCacheHeaderVersionSafetyCriticalOne
	{
		public VkPipelineCacheHeaderVersionOne headerVersionOne;
		public VkPipelineCacheValidationVersion validationVersion;
		public uint implementationData;
		public uint pipelineIndexCount;
		public uint pipelineIndexStride;
		public ulong pipelineIndexOffset;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineCacheHeaderVersionDataGraphQCOM
	{
		public uint headerSize;
		public VkPipelineCacheHeaderVersion headerVersion;
		public VkDataGraphModelCacheTypeQCOM cacheType;
		public uint cacheVersion;
		public fixed uint toolchainVersion[(int)VulkanNative.VK_DATA_GRAPH_MODEL_TOOLCHAIN_VERSION_LENGTH_QCOM];
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPushConstantRange
	{
		public VkShaderStageFlags stageFlags;
		public uint offset;
		public uint size;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineBinaryCreateInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_BINARY_CREATE_INFO_KHR;
		public void* pNext;
		public VkPipelineBinaryKeysAndDataKHR* pKeysAndDataInfo;
		public VkPipeline pipeline;
		public VkPipelineCreateInfoKHR* pPipelineCreateInfo;

		public VkPipelineBinaryCreateInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineBinaryHandlesInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_BINARY_HANDLES_INFO_KHR;
		public void* pNext;
		public uint pipelineBinaryCount;
		public VkPipelineBinaryKHR* pPipelineBinaries;

		public VkPipelineBinaryHandlesInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineBinaryDataKHR
	{
		public UIntPtr dataSize;
		public void* pData;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineBinaryKeysAndDataKHR
	{
		public uint binaryCount;
		public VkPipelineBinaryKeyKHR* pPipelineBinaryKeys;
		public VkPipelineBinaryDataKHR* pPipelineBinaryData;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineBinaryKeyKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_BINARY_KEY_KHR;
		public void* pNext;
		public uint keySize;
		public fixed byte key[(int)VulkanNative.VK_MAX_PIPELINE_BINARY_KEY_SIZE_KHR];

		public VkPipelineBinaryKeyKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineBinaryInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_BINARY_INFO_KHR;
		public void* pNext;
		public uint binaryCount;
		public VkPipelineBinaryKHR* pPipelineBinaries;

		public VkPipelineBinaryInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkReleaseCapturedPipelineDataInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_RELEASE_CAPTURED_PIPELINE_DATA_INFO_KHR;
		public void* pNext;
		public VkPipeline pipeline;

		public VkReleaseCapturedPipelineDataInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineBinaryDataInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_BINARY_DATA_INFO_KHR;
		public void* pNext;
		public VkPipelineBinaryKHR pipelineBinary;

		public VkPipelineBinaryDataInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineCreateInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_CREATE_INFO_KHR;
		public void* pNext;

		public VkPipelineCreateInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineLayoutCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_LAYOUT_CREATE_INFO;
		public void* pNext;
		public VkPipelineLayoutCreateFlags flags;
		public uint setLayoutCount;
		public VkDescriptorSetLayout* pSetLayouts;
		public uint pushConstantRangeCount;
		public VkPushConstantRange* pPushConstantRanges;

		public VkPipelineLayoutCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSamplerCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SAMPLER_CREATE_INFO;
		public void* pNext;
		public VkSamplerCreateFlags flags;
		public VkFilter magFilter;
		public VkFilter minFilter;
		public VkSamplerMipmapMode mipmapMode;
		public VkSamplerAddressMode addressModeU;
		public VkSamplerAddressMode addressModeV;
		public VkSamplerAddressMode addressModeW;
		public float mipLodBias;
		public VkBool32 anisotropyEnable;
		public float maxAnisotropy;
		public VkBool32 compareEnable;
		public VkCompareOp compareOp;
		public float minLod;
		public float maxLod;
		public VkBorderColor borderColor;
		public VkBool32 unnormalizedCoordinates;

		public VkSamplerCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCommandPoolCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_COMMAND_POOL_CREATE_INFO;
		public void* pNext;
		public VkCommandPoolCreateFlags flags;
		public uint queueFamilyIndex;

		public VkCommandPoolCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCommandBufferAllocateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_COMMAND_BUFFER_ALLOCATE_INFO;
		public void* pNext;
		public VkCommandPool commandPool;
		public VkCommandBufferLevel level;
		public uint commandBufferCount;

		public VkCommandBufferAllocateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCommandBufferInheritanceInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_COMMAND_BUFFER_INHERITANCE_INFO;
		public void* pNext;
		public VkRenderPass renderPass;
		public uint subpass;
		public VkFramebuffer framebuffer;
		public VkBool32 occlusionQueryEnable;
		public VkQueryControlFlags queryFlags;
		public VkQueryPipelineStatisticFlags pipelineStatistics;

		public VkCommandBufferInheritanceInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCommandBufferBeginInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_COMMAND_BUFFER_BEGIN_INFO;
		public void* pNext;
		public VkCommandBufferUsageFlags flags;
		public VkCommandBufferInheritanceInfo* pInheritanceInfo;

		public VkCommandBufferBeginInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkRenderPassBeginInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_RENDER_PASS_BEGIN_INFO;
		public void* pNext;
		public VkRenderPass renderPass;
		public VkFramebuffer framebuffer;
		public VkRect2D renderArea;
		public uint clearValueCount;
		public VkClearValue* pClearValues;

		public VkRenderPassBeginInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkClearDepthStencilValue
	{
		public float depth;
		public uint stencil;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkClearAttachment
	{
		public VkImageAspectFlags aspectMask;
		public uint colorAttachment;
		public VkClearValue clearValue;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAttachmentDescription
	{
		public VkAttachmentDescriptionFlags flags;
		public VkFormat format;
		public VkSampleCountFlags samples;
		public VkAttachmentLoadOp loadOp;
		public VkAttachmentStoreOp storeOp;
		public VkAttachmentLoadOp stencilLoadOp;
		public VkAttachmentStoreOp stencilStoreOp;
		public VkImageLayout initialLayout;
		public VkImageLayout finalLayout;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAttachmentReference
	{
		public uint attachment;
		public VkImageLayout layout;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSubpassDescription
	{
		public VkSubpassDescriptionFlags flags;
		public VkPipelineBindPoint pipelineBindPoint;
		public uint inputAttachmentCount;
		public VkAttachmentReference* pInputAttachments;
		public uint colorAttachmentCount;
		public VkAttachmentReference* pColorAttachments;
		public VkAttachmentReference* pResolveAttachments;
		public VkAttachmentReference* pDepthStencilAttachment;
		public uint preserveAttachmentCount;
		public uint* pPreserveAttachments;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSubpassDependency
	{
		public uint srcSubpass;
		public uint dstSubpass;
		public VkPipelineStageFlags srcStageMask;
		public VkPipelineStageFlags dstStageMask;
		public VkAccessFlags srcAccessMask;
		public VkAccessFlags dstAccessMask;
		public VkDependencyFlags dependencyFlags;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkRenderPassCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_RENDER_PASS_CREATE_INFO;
		public void* pNext;
		public VkRenderPassCreateFlags flags;
		public uint attachmentCount;
		public VkAttachmentDescription* pAttachments;
		public uint subpassCount;
		public VkSubpassDescription* pSubpasses;
		public uint dependencyCount;
		public VkSubpassDependency* pDependencies;

		public VkRenderPassCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkEventCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_EVENT_CREATE_INFO;
		public void* pNext;
		public VkEventCreateFlags flags;

		public VkEventCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkFenceCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_FENCE_CREATE_INFO;
		public void* pNext;
		public VkFenceCreateFlags flags;

		public VkFenceCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceFeatures
	{
		public VkBool32 robustBufferAccess;
		public VkBool32 fullDrawIndexUint32;
		public VkBool32 imageCubeArray;
		public VkBool32 independentBlend;
		public VkBool32 geometryShader;
		public VkBool32 tessellationShader;
		public VkBool32 sampleRateShading;
		public VkBool32 dualSrcBlend;
		public VkBool32 logicOp;
		public VkBool32 multiDrawIndirect;
		public VkBool32 drawIndirectFirstInstance;
		public VkBool32 depthClamp;
		public VkBool32 depthBiasClamp;
		public VkBool32 fillModeNonSolid;
		public VkBool32 depthBounds;
		public VkBool32 wideLines;
		public VkBool32 largePoints;
		public VkBool32 alphaToOne;
		public VkBool32 multiViewport;
		public VkBool32 samplerAnisotropy;
		public VkBool32 textureCompressionETC2;
		public VkBool32 textureCompressionASTC_LDR;
		public VkBool32 textureCompressionBC;
		public VkBool32 occlusionQueryPrecise;
		public VkBool32 pipelineStatisticsQuery;
		public VkBool32 vertexPipelineStoresAndAtomics;
		public VkBool32 fragmentStoresAndAtomics;
		public VkBool32 shaderTessellationAndGeometryPointSize;
		public VkBool32 shaderImageGatherExtended;
		public VkBool32 shaderStorageImageExtendedFormats;
		public VkBool32 shaderStorageImageMultisample;
		public VkBool32 shaderStorageImageReadWithoutFormat;
		public VkBool32 shaderStorageImageWriteWithoutFormat;
		public VkBool32 shaderUniformBufferArrayDynamicIndexing;
		public VkBool32 shaderSampledImageArrayDynamicIndexing;
		public VkBool32 shaderStorageBufferArrayDynamicIndexing;
		public VkBool32 shaderStorageImageArrayDynamicIndexing;
		public VkBool32 shaderClipDistance;
		public VkBool32 shaderCullDistance;
		public VkBool32 shaderFloat64;
		public VkBool32 shaderInt64;
		public VkBool32 shaderInt16;
		public VkBool32 shaderResourceResidency;
		public VkBool32 shaderResourceMinLod;
		public VkBool32 sparseBinding;
		public VkBool32 sparseResidencyBuffer;
		public VkBool32 sparseResidencyImage2D;
		public VkBool32 sparseResidencyImage3D;
		public VkBool32 sparseResidency2Samples;
		public VkBool32 sparseResidency4Samples;
		public VkBool32 sparseResidency8Samples;
		public VkBool32 sparseResidency16Samples;
		public VkBool32 sparseResidencyAliased;
		public VkBool32 variableMultisampleRate;
		public VkBool32 inheritedQueries;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceSparseProperties
	{
		public VkBool32 residencyStandard2DBlockShape;
		public VkBool32 residencyStandard2DMultisampleBlockShape;
		public VkBool32 residencyStandard3DBlockShape;
		public VkBool32 residencyAlignedMipSize;
		public VkBool32 residencyNonResidentStrict;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceLimits
	{
		public uint maxImageDimension1D;
		public uint maxImageDimension2D;
		public uint maxImageDimension3D;
		public uint maxImageDimensionCube;
		public uint maxImageArrayLayers;
		public uint maxTexelBufferElements;
		public uint maxUniformBufferRange;
		public uint maxStorageBufferRange;
		public uint maxPushConstantsSize;
		public uint maxMemoryAllocationCount;
		public uint maxSamplerAllocationCount;
		public ulong bufferImageGranularity;
		public ulong sparseAddressSpaceSize;
		public uint maxBoundDescriptorSets;
		public uint maxPerStageDescriptorSamplers;
		public uint maxPerStageDescriptorUniformBuffers;
		public uint maxPerStageDescriptorStorageBuffers;
		public uint maxPerStageDescriptorSampledImages;
		public uint maxPerStageDescriptorStorageImages;
		public uint maxPerStageDescriptorInputAttachments;
		public uint maxPerStageResources;
		public uint maxDescriptorSetSamplers;
		public uint maxDescriptorSetUniformBuffers;
		public uint maxDescriptorSetUniformBuffersDynamic;
		public uint maxDescriptorSetStorageBuffers;
		public uint maxDescriptorSetStorageBuffersDynamic;
		public uint maxDescriptorSetSampledImages;
		public uint maxDescriptorSetStorageImages;
		public uint maxDescriptorSetInputAttachments;
		public uint maxVertexInputAttributes;
		public uint maxVertexInputBindings;
		public uint maxVertexInputAttributeOffset;
		public uint maxVertexInputBindingStride;
		public uint maxVertexOutputComponents;
		public uint maxTessellationGenerationLevel;
		public uint maxTessellationPatchSize;
		public uint maxTessellationControlPerVertexInputComponents;
		public uint maxTessellationControlPerVertexOutputComponents;
		public uint maxTessellationControlPerPatchOutputComponents;
		public uint maxTessellationControlTotalOutputComponents;
		public uint maxTessellationEvaluationInputComponents;
		public uint maxTessellationEvaluationOutputComponents;
		public uint maxGeometryShaderInvocations;
		public uint maxGeometryInputComponents;
		public uint maxGeometryOutputComponents;
		public uint maxGeometryOutputVertices;
		public uint maxGeometryTotalOutputComponents;
		public uint maxFragmentInputComponents;
		public uint maxFragmentOutputAttachments;
		public uint maxFragmentDualSrcAttachments;
		public uint maxFragmentCombinedOutputResources;
		public uint maxComputeSharedMemorySize;
		public uint maxComputeWorkGroupCount_0;
		public uint maxComputeWorkGroupCount_1;
		public uint maxComputeWorkGroupCount_2;
		public uint maxComputeWorkGroupInvocations;
		public uint maxComputeWorkGroupSize_0;
		public uint maxComputeWorkGroupSize_1;
		public uint maxComputeWorkGroupSize_2;
		public uint subPixelPrecisionBits;
		public uint subTexelPrecisionBits;
		public uint mipmapPrecisionBits;
		public uint maxDrawIndexedIndexValue;
		public uint maxDrawIndirectCount;
		public float maxSamplerLodBias;
		public float maxSamplerAnisotropy;
		public uint maxViewports;
		public uint maxViewportDimensions_0;
		public uint maxViewportDimensions_1;
		public float viewportBoundsRange_0;
		public float viewportBoundsRange_1;
		public uint viewportSubPixelBits;
		public UIntPtr minMemoryMapAlignment;
		public ulong minTexelBufferOffsetAlignment;
		public ulong minUniformBufferOffsetAlignment;
		public ulong minStorageBufferOffsetAlignment;
		public int minTexelOffset;
		public uint maxTexelOffset;
		public int minTexelGatherOffset;
		public uint maxTexelGatherOffset;
		public float minInterpolationOffset;
		public float maxInterpolationOffset;
		public uint subPixelInterpolationOffsetBits;
		public uint maxFramebufferWidth;
		public uint maxFramebufferHeight;
		public uint maxFramebufferLayers;
		public VkSampleCountFlags framebufferColorSampleCounts;
		public VkSampleCountFlags framebufferDepthSampleCounts;
		public VkSampleCountFlags framebufferStencilSampleCounts;
		public VkSampleCountFlags framebufferNoAttachmentsSampleCounts;
		public uint maxColorAttachments;
		public VkSampleCountFlags sampledImageColorSampleCounts;
		public VkSampleCountFlags sampledImageIntegerSampleCounts;
		public VkSampleCountFlags sampledImageDepthSampleCounts;
		public VkSampleCountFlags sampledImageStencilSampleCounts;
		public VkSampleCountFlags storageImageSampleCounts;
		public uint maxSampleMaskWords;
		public VkBool32 timestampComputeAndGraphics;
		public float timestampPeriod;
		public uint maxClipDistances;
		public uint maxCullDistances;
		public uint maxCombinedClipAndCullDistances;
		public uint discreteQueuePriorities;
		public float pointSizeRange_0;
		public float pointSizeRange_1;
		public float lineWidthRange_0;
		public float lineWidthRange_1;
		public float pointSizeGranularity;
		public float lineWidthGranularity;
		public VkBool32 strictLines;
		public VkBool32 standardSampleLocations;
		public ulong optimalBufferCopyOffsetAlignment;
		public ulong optimalBufferCopyRowPitchAlignment;
		public ulong nonCoherentAtomSize;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSemaphoreCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SEMAPHORE_CREATE_INFO;
		public void* pNext;
		public uint flags;

		public VkSemaphoreCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkQueryPoolCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_QUERY_POOL_CREATE_INFO;
		public void* pNext;
		public VkQueryPoolCreateFlags flags;
		public VkQueryType queryType;
		public uint queryCount;
		public VkQueryPipelineStatisticFlags pipelineStatistics;

		public VkQueryPoolCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkFramebufferCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_FRAMEBUFFER_CREATE_INFO;
		public void* pNext;
		public VkFramebufferCreateFlags flags;
		public VkRenderPass renderPass;
		public uint attachmentCount;
		public VkImageView* pAttachments;
		public uint width;
		public uint height;
		public uint layers;

		public VkFramebufferCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDrawIndirectCommand
	{
		public uint vertexCount;
		public uint instanceCount;
		public uint firstVertex;
		public uint firstInstance;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDrawIndexedIndirectCommand
	{
		public uint indexCount;
		public uint instanceCount;
		public uint firstIndex;
		public int vertexOffset;
		public uint firstInstance;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDispatchIndirectCommand
	{
		public uint x;
		public uint y;
		public uint z;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMultiDrawInfoEXT
	{
		public uint firstVertex;
		public uint vertexCount;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMultiDrawIndexedInfoEXT
	{
		public uint firstIndex;
		public uint indexCount;
		public int vertexOffset;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSubmitInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SUBMIT_INFO;
		public void* pNext;
		public uint waitSemaphoreCount;
		public VkSemaphore* pWaitSemaphores;
		public VkPipelineStageFlags* pWaitDstStageMask;
		public uint commandBufferCount;
		public VkCommandBuffer* pCommandBuffers;
		public uint signalSemaphoreCount;
		public VkSemaphore* pSignalSemaphores;

		public VkSubmitInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDisplayPropertiesKHR
	{
		public VkDisplayKHR display;
		public byte* displayName;
		public VkExtent2D physicalDimensions;
		public VkExtent2D physicalResolution;
		public VkSurfaceTransformFlagsKHR supportedTransforms;
		public VkBool32 planeReorderPossible;
		public VkBool32 persistentContent;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDisplayPlanePropertiesKHR
	{
		public VkDisplayKHR currentDisplay;
		public uint currentStackIndex;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDisplayModeParametersKHR
	{
		public VkExtent2D visibleRegion;
		public uint refreshRate;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDisplayModePropertiesKHR
	{
		public VkDisplayModeKHR displayMode;
		public VkDisplayModeParametersKHR parameters;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDisplayModeCreateInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DISPLAY_MODE_CREATE_INFO_KHR;
		public void* pNext;
		public uint flags;
		public VkDisplayModeParametersKHR parameters;

		public VkDisplayModeCreateInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDisplayPlaneCapabilitiesKHR
	{
		public VkDisplayPlaneAlphaFlagsKHR supportedAlpha;
		public VkOffset2D minSrcPosition;
		public VkOffset2D maxSrcPosition;
		public VkExtent2D minSrcExtent;
		public VkExtent2D maxSrcExtent;
		public VkOffset2D minDstPosition;
		public VkOffset2D maxDstPosition;
		public VkExtent2D minDstExtent;
		public VkExtent2D maxDstExtent;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDisplaySurfaceCreateInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DISPLAY_SURFACE_CREATE_INFO_KHR;
		public void* pNext;
		public uint flags;
		public VkDisplayModeKHR displayMode;
		public uint planeIndex;
		public uint planeStackIndex;
		public VkSurfaceTransformFlagsKHR transform;
		public float globalAlpha;
		public VkDisplayPlaneAlphaFlagsKHR alphaMode;
		public VkExtent2D imageExtent;

		public VkDisplaySurfaceCreateInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDisplaySurfaceStereoCreateInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DISPLAY_SURFACE_STEREO_CREATE_INFO_NV;
		public void* pNext;
		public VkDisplaySurfaceStereoTypeNV stereoType;

		public VkDisplaySurfaceStereoCreateInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDisplayPresentInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DISPLAY_PRESENT_INFO_KHR;
		public void* pNext;
		public VkRect2D srcRect;
		public VkRect2D dstRect;
		public VkBool32 persistent;

		public VkDisplayPresentInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSurfaceCapabilitiesKHR
	{
		public uint minImageCount;
		public uint maxImageCount;
		public VkExtent2D currentExtent;
		public VkExtent2D minImageExtent;
		public VkExtent2D maxImageExtent;
		public uint maxImageArrayLayers;
		public VkSurfaceTransformFlagsKHR supportedTransforms;
		public VkSurfaceTransformFlagsKHR currentTransform;
		public VkCompositeAlphaFlagsKHR supportedCompositeAlpha;
		public VkImageUsageFlags supportedUsageFlags;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAndroidSurfaceCreateInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_ANDROID_SURFACE_CREATE_INFO_KHR;
		public void* pNext;
		public uint flags;
		public IntPtr window;

		public VkAndroidSurfaceCreateInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkViSurfaceCreateInfoNN
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VI_SURFACE_CREATE_INFO_NN;
		public void* pNext;
		public uint flags;
		public void* window;

		public VkViSurfaceCreateInfoNN()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkWaylandSurfaceCreateInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_WAYLAND_SURFACE_CREATE_INFO_KHR;
		public void* pNext;
		public uint flags;
		public IntPtr display;
		public IntPtr surface;

		public VkWaylandSurfaceCreateInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkUbmSurfaceCreateInfoSEC
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_UBM_SURFACE_CREATE_INFO_SEC;
		public void* pNext;
		public uint flags;
		public IntPtr device;
		public IntPtr surface;

		public VkUbmSurfaceCreateInfoSEC()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkWin32SurfaceCreateInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_WIN32_SURFACE_CREATE_INFO_KHR;
		public void* pNext;
		public uint flags;
		public IntPtr hinstance;
		public IntPtr hwnd;

		public VkWin32SurfaceCreateInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkXlibSurfaceCreateInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_XLIB_SURFACE_CREATE_INFO_KHR;
		public void* pNext;
		public uint flags;
		public IntPtr dpy;
		public IntPtr window;

		public VkXlibSurfaceCreateInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkXcbSurfaceCreateInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_XCB_SURFACE_CREATE_INFO_KHR;
		public void* pNext;
		public uint flags;
		public IntPtr connection;
		public IntPtr window;

		public VkXcbSurfaceCreateInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDirectFBSurfaceCreateInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DIRECTFB_SURFACE_CREATE_INFO_EXT;
		public void* pNext;
		public uint flags;
		public IntPtr dfb;
		public IntPtr surface;

		public VkDirectFBSurfaceCreateInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImagePipeSurfaceCreateInfoFUCHSIA
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMAGEPIPE_SURFACE_CREATE_INFO_FUCHSIA;
		public void* pNext;
		public uint flags;
		public IntPtr imagePipeHandle;

		public VkImagePipeSurfaceCreateInfoFUCHSIA()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkStreamDescriptorSurfaceCreateInfoGGP
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_STREAM_DESCRIPTOR_SURFACE_CREATE_INFO_GGP;
		public void* pNext;
		public uint flags;
		public IntPtr streamDescriptor;

		public VkStreamDescriptorSurfaceCreateInfoGGP()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkScreenSurfaceCreateInfoQNX
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SCREEN_SURFACE_CREATE_INFO_QNX;
		public void* pNext;
		public uint flags;
		public IntPtr context;
		public IntPtr window;

		public VkScreenSurfaceCreateInfoQNX()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSurfaceFormatKHR
	{
		public VkFormat format;
		public VkColorSpaceKHR colorSpace;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSwapchainCreateInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SWAPCHAIN_CREATE_INFO_KHR;
		public void* pNext;
		public VkSwapchainCreateFlagsKHR flags;
		public VkSurfaceKHR surface;
		public uint minImageCount;
		public VkFormat imageFormat;
		public VkColorSpaceKHR imageColorSpace;
		public VkExtent2D imageExtent;
		public uint imageArrayLayers;
		public VkImageUsageFlags imageUsage;
		public VkSharingMode imageSharingMode;
		public uint queueFamilyIndexCount;
		public uint* pQueueFamilyIndices;
		public VkSurfaceTransformFlagsKHR preTransform;
		public VkCompositeAlphaFlagsKHR compositeAlpha;
		public VkPresentModeKHR presentMode;
		public VkBool32 clipped;
		public VkSwapchainKHR oldSwapchain;

		public VkSwapchainCreateInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPresentInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PRESENT_INFO_KHR;
		public void* pNext;
		public uint waitSemaphoreCount;
		public VkSemaphore* pWaitSemaphores;
		public uint swapchainCount;
		public VkSwapchainKHR* pSwapchains;
		public uint* pImageIndices;
		public VkResult* pResults;

		public VkPresentInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDebugReportCallbackCreateInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEBUG_REPORT_CALLBACK_CREATE_INFO_EXT;
		public void* pNext;
		public VkDebugReportFlagsEXT flags;
		public IntPtr pfnCallback;
		public void* pUserData;

		public VkDebugReportCallbackCreateInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkValidationFlagsEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VALIDATION_FLAGS_EXT;
		public void* pNext;
		public uint disabledValidationCheckCount;
		public VkValidationCheckEXT* pDisabledValidationChecks;

		public VkValidationFlagsEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkValidationFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VALIDATION_FEATURES_EXT;
		public void* pNext;
		public uint enabledValidationFeatureCount;
		public VkValidationFeatureEnableEXT* pEnabledValidationFeatures;
		public uint disabledValidationFeatureCount;
		public VkValidationFeatureDisableEXT* pDisabledValidationFeatures;

		public VkValidationFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkLayerSettingsCreateInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_LAYER_SETTINGS_CREATE_INFO_EXT;
		public void* pNext;
		public uint settingCount;
		public VkLayerSettingEXT* pSettings;

		public VkLayerSettingsCreateInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkLayerSettingEXT
	{
		public byte* pLayerName;
		public byte* pSettingName;
		public VkLayerSettingTypeEXT type;
		public uint valueCount;
		public void* pValues;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkApplicationParametersEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_APPLICATION_PARAMETERS_EXT;
		public void* pNext;
		public uint vendorID;
		public uint deviceID;
		public uint key;
		public ulong value;

		public VkApplicationParametersEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineRasterizationStateRasterizationOrderAMD
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_RASTERIZATION_STATE_RASTERIZATION_ORDER_AMD;
		public void* pNext;
		public VkRasterizationOrderAMD rasterizationOrder;

		public VkPipelineRasterizationStateRasterizationOrderAMD()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDebugMarkerObjectNameInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEBUG_MARKER_OBJECT_NAME_INFO_EXT;
		public void* pNext;
		public VkDebugReportObjectTypeEXT objectType;
		public ulong vkObject;
		public byte* pObjectName;

		public VkDebugMarkerObjectNameInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDebugMarkerObjectTagInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEBUG_MARKER_OBJECT_TAG_INFO_EXT;
		public void* pNext;
		public VkDebugReportObjectTypeEXT objectType;
		public ulong vkObject;
		public ulong tagName;
		public UIntPtr tagSize;
		public void* pTag;

		public VkDebugMarkerObjectTagInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDebugMarkerMarkerInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEBUG_MARKER_MARKER_INFO_EXT;
		public void* pNext;
		public byte* pMarkerName;
		public float color_0;
		public float color_1;
		public float color_2;
		public float color_3;

		public VkDebugMarkerMarkerInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDedicatedAllocationImageCreateInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEDICATED_ALLOCATION_IMAGE_CREATE_INFO_NV;
		public void* pNext;
		public VkBool32 dedicatedAllocation;

		public VkDedicatedAllocationImageCreateInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDedicatedAllocationBufferCreateInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEDICATED_ALLOCATION_BUFFER_CREATE_INFO_NV;
		public void* pNext;
		public VkBool32 dedicatedAllocation;

		public VkDedicatedAllocationBufferCreateInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDedicatedAllocationMemoryAllocateInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEDICATED_ALLOCATION_MEMORY_ALLOCATE_INFO_NV;
		public void* pNext;
		public VkImage image;
		public VkBuffer buffer;

		public VkDedicatedAllocationMemoryAllocateInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkExternalImageFormatPropertiesNV
	{
		public VkImageFormatProperties imageFormatProperties;
		public VkExternalMemoryFeatureFlagsNV externalMemoryFeatures;
		public VkExternalMemoryHandleTypeFlagsNV exportFromImportedHandleTypes;
		public VkExternalMemoryHandleTypeFlagsNV compatibleHandleTypes;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkExternalMemoryImageCreateInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_EXTERNAL_MEMORY_IMAGE_CREATE_INFO_NV;
		public void* pNext;
		public VkExternalMemoryHandleTypeFlagsNV handleTypes;

		public VkExternalMemoryImageCreateInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkExportMemoryAllocateInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_EXPORT_MEMORY_ALLOCATE_INFO_NV;
		public void* pNext;
		public VkExternalMemoryHandleTypeFlagsNV handleTypes;

		public VkExportMemoryAllocateInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImportMemoryWin32HandleInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMPORT_MEMORY_WIN32_HANDLE_INFO_NV;
		public void* pNext;
		public VkExternalMemoryHandleTypeFlagsNV handleType;
		public IntPtr handle;

		public VkImportMemoryWin32HandleInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkExportMemoryWin32HandleInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_EXPORT_MEMORY_WIN32_HANDLE_INFO_NV;
		public void* pNext;
		public IntPtr pAttributes;
		public IntPtr dwAccess;

		public VkExportMemoryWin32HandleInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkExportMemorySciBufInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_EXPORT_MEMORY_SCI_BUF_INFO_NV;
		public void* pNext;
		public IntPtr pAttributes;

		public VkExportMemorySciBufInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImportMemorySciBufInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMPORT_MEMORY_SCI_BUF_INFO_NV;
		public void* pNext;
		public VkExternalMemoryHandleTypeFlags handleType;
		public IntPtr handle;

		public VkImportMemorySciBufInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMemoryGetSciBufInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_MEMORY_GET_SCI_BUF_INFO_NV;
		public void* pNext;
		public VkDeviceMemory memory;
		public VkExternalMemoryHandleTypeFlags handleType;

		public VkMemoryGetSciBufInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMemorySciBufPropertiesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_MEMORY_SCI_BUF_PROPERTIES_NV;
		public void* pNext;
		public uint memoryTypeBits;

		public VkMemorySciBufPropertiesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceExternalMemorySciBufFeaturesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_EXTERNAL_MEMORY_SCI_BUF_FEATURES_NV;
		public void* pNext;
		public VkBool32 sciBufImport;
		public VkBool32 sciBufExport;

		public VkPhysicalDeviceExternalMemorySciBufFeaturesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkWin32KeyedMutexAcquireReleaseInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_WIN32_KEYED_MUTEX_ACQUIRE_RELEASE_INFO_NV;
		public void* pNext;
		public uint acquireCount;
		public VkDeviceMemory* pAcquireSyncs;
		public ulong* pAcquireKeys;
		public uint* pAcquireTimeoutMilliseconds;
		public uint releaseCount;
		public VkDeviceMemory* pReleaseSyncs;
		public ulong* pReleaseKeys;

		public VkWin32KeyedMutexAcquireReleaseInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceDeviceGeneratedCommandsFeaturesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DEVICE_GENERATED_COMMANDS_FEATURES_NV;
		public void* pNext;
		public VkBool32 deviceGeneratedCommands;

		public VkPhysicalDeviceDeviceGeneratedCommandsFeaturesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPushConstantBankInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PUSH_CONSTANT_BANK_INFO_NV;
		public void* pNext;
		public uint bank;

		public VkPushConstantBankInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDevicePushConstantBankFeaturesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PUSH_CONSTANT_BANK_FEATURES_NV;
		public void* pNext;
		public VkBool32 pushConstantBank;

		public VkPhysicalDevicePushConstantBankFeaturesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDevicePushConstantBankPropertiesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PUSH_CONSTANT_BANK_PROPERTIES_NV;
		public void* pNext;
		public uint maxGraphicsPushConstantBanks;
		public uint maxComputePushConstantBanks;
		public uint maxGraphicsPushDataBanks;
		public uint maxComputePushDataBanks;

		public VkPhysicalDevicePushConstantBankPropertiesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceDeviceGeneratedCommandsComputeFeaturesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DEVICE_GENERATED_COMMANDS_COMPUTE_FEATURES_NV;
		public void* pNext;
		public VkBool32 deviceGeneratedCompute;
		public VkBool32 deviceGeneratedComputePipelines;
		public VkBool32 deviceGeneratedComputeCaptureReplay;

		public VkPhysicalDeviceDeviceGeneratedCommandsComputeFeaturesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDevicePrivateDataCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEVICE_PRIVATE_DATA_CREATE_INFO;
		public void* pNext;
		public uint privateDataSlotRequestCount;

		public VkDevicePrivateDataCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPrivateDataSlotCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PRIVATE_DATA_SLOT_CREATE_INFO;
		public void* pNext;
		public VkPrivateDataSlotCreateFlags flags;

		public VkPrivateDataSlotCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDevicePrivateDataFeatures
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PRIVATE_DATA_FEATURES;
		public void* pNext;
		public VkBool32 privateData;

		public VkPhysicalDevicePrivateDataFeatures()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDevicePrivateDataBaseHandleFeaturesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PRIVATE_DATA_BASE_HANDLE_FEATURES_NV;
		public void* pNext;
		public VkBool32 privateDataBaseHandle;

		public VkPhysicalDevicePrivateDataBaseHandleFeaturesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceDeviceGeneratedCommandsPropertiesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DEVICE_GENERATED_COMMANDS_PROPERTIES_NV;
		public void* pNext;
		public uint maxGraphicsShaderGroupCount;
		public uint maxIndirectSequenceCount;
		public uint maxIndirectCommandsTokenCount;
		public uint maxIndirectCommandsStreamCount;
		public uint maxIndirectCommandsTokenOffset;
		public uint maxIndirectCommandsStreamStride;
		public uint minSequencesCountBufferOffsetAlignment;
		public uint minSequencesIndexBufferOffsetAlignment;
		public uint minIndirectCommandsBufferOffsetAlignment;

		public VkPhysicalDeviceDeviceGeneratedCommandsPropertiesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceClusterAccelerationStructureFeaturesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_CLUSTER_ACCELERATION_STRUCTURE_FEATURES_NV;
		public void* pNext;
		public VkBool32 clusterAccelerationStructure;

		public VkPhysicalDeviceClusterAccelerationStructureFeaturesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceClusterAccelerationStructurePropertiesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_CLUSTER_ACCELERATION_STRUCTURE_PROPERTIES_NV;
		public void* pNext;
		public uint maxVerticesPerCluster;
		public uint maxTrianglesPerCluster;
		public uint clusterScratchByteAlignment;
		public uint clusterByteAlignment;
		public uint clusterTemplateByteAlignment;
		public uint clusterBottomLevelByteAlignment;
		public uint clusterTemplateBoundsByteAlignment;
		public uint maxClusterGeometryIndex;

		public VkPhysicalDeviceClusterAccelerationStructurePropertiesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkStridedDeviceAddressNV
	{
		public ulong startAddress;
		public ulong strideInBytes;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkRayTracingPipelineClusterAccelerationStructureCreateInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_RAY_TRACING_PIPELINE_CLUSTER_ACCELERATION_STRUCTURE_CREATE_INFO_NV;
		public void* pNext;
		public VkBool32 allowClusterAccelerationStructure;

		public VkRayTracingPipelineClusterAccelerationStructureCreateInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Explicit)]
	public unsafe partial struct VkClusterAccelerationStructureGeometryIndexAndGeometryFlagsNV
	{
		[FieldOffset(0)]
		public uint geometryIndex;
		[FieldOffset(3)]
		public uint reserved;
		[FieldOffset(3)]
		public uint geometryFlags;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkClusterAccelerationStructureMoveObjectsInfoNV
	{
		public ulong srcAccelerationStructure;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkClusterAccelerationStructureBuildClustersBottomLevelInfoNV
	{
		public uint clusterReferencesCount;
		public uint clusterReferencesStride;
		public ulong clusterReferences;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkClusterAccelerationStructureGetTemplateIndicesInfoNV
	{
		public ulong clusterTemplateAddress;
	}

	[StructLayout(LayoutKind.Explicit)]
	public unsafe partial struct VkClusterAccelerationStructureBuildTriangleClusterInfoNV
	{
		[FieldOffset(0)]
		public uint clusterID;
		[FieldOffset(4)]
		public VkClusterAccelerationStructureClusterFlagsNV clusterFlags;
		[FieldOffset(8)]
		public uint triangleCount;
		[FieldOffset(9)]
		public uint vertexCount;
		[FieldOffset(10)]
		public uint positionTruncateBitCount;
		[FieldOffset(10)]
		public uint indexType;
		[FieldOffset(10)]
		public uint opacityMicromapIndexType;
		[FieldOffset(10)]
		public VkClusterAccelerationStructureGeometryIndexAndGeometryFlagsNV baseGeometryIndexAndGeometryFlags;
		[FieldOffset(13)]
		public ushort indexBufferStride;
		[FieldOffset(15)]
		public ushort vertexBufferStride;
		[FieldOffset(17)]
		public ushort geometryIndexAndFlagsBufferStride;
		[FieldOffset(19)]
		public ushort opacityMicromapIndexBufferStride;
		[FieldOffset(21)]
		public ulong indexBuffer;
		[FieldOffset(25)]
		public ulong vertexBuffer;
		[FieldOffset(29)]
		public ulong geometryIndexAndFlagsBuffer;
		[FieldOffset(33)]
		public ulong opacityMicromapArray;
		[FieldOffset(37)]
		public ulong opacityMicromapIndexBuffer;
	}

	[StructLayout(LayoutKind.Explicit)]
	public unsafe partial struct VkClusterAccelerationStructureBuildTriangleClusterTemplateInfoNV
	{
		[FieldOffset(0)]
		public uint clusterID;
		[FieldOffset(4)]
		public VkClusterAccelerationStructureClusterFlagsNV clusterFlags;
		[FieldOffset(8)]
		public uint triangleCount;
		[FieldOffset(9)]
		public uint vertexCount;
		[FieldOffset(10)]
		public uint positionTruncateBitCount;
		[FieldOffset(10)]
		public uint indexType;
		[FieldOffset(10)]
		public uint opacityMicromapIndexType;
		[FieldOffset(10)]
		public VkClusterAccelerationStructureGeometryIndexAndGeometryFlagsNV baseGeometryIndexAndGeometryFlags;
		[FieldOffset(13)]
		public ushort indexBufferStride;
		[FieldOffset(15)]
		public ushort vertexBufferStride;
		[FieldOffset(17)]
		public ushort geometryIndexAndFlagsBufferStride;
		[FieldOffset(19)]
		public ushort opacityMicromapIndexBufferStride;
		[FieldOffset(21)]
		public ulong indexBuffer;
		[FieldOffset(25)]
		public ulong vertexBuffer;
		[FieldOffset(29)]
		public ulong geometryIndexAndFlagsBuffer;
		[FieldOffset(33)]
		public ulong opacityMicromapArray;
		[FieldOffset(37)]
		public ulong opacityMicromapIndexBuffer;
		[FieldOffset(41)]
		public ulong instantiationBoundingBoxLimit;
	}

	[StructLayout(LayoutKind.Explicit)]
	public unsafe partial struct VkClusterAccelerationStructureInstantiateClusterInfoNV
	{
		[FieldOffset(0)]
		public uint clusterIdOffset;
		[FieldOffset(4)]
		public uint geometryIndexOffset;
		[FieldOffset(7)]
		public uint reserved;
		[FieldOffset(8)]
		public ulong clusterTemplateAddress;
		[FieldOffset(12)]
		public VkStridedDeviceAddressNV vertexBuffer;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkClusterAccelerationStructureClustersBottomLevelInputNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_CLUSTER_ACCELERATION_STRUCTURE_CLUSTERS_BOTTOM_LEVEL_INPUT_NV;
		public void* pNext;
		public uint maxTotalClusterCount;
		public uint maxClusterCountPerAccelerationStructure;

		public VkClusterAccelerationStructureClustersBottomLevelInputNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkClusterAccelerationStructureTriangleClusterInputNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_CLUSTER_ACCELERATION_STRUCTURE_TRIANGLE_CLUSTER_INPUT_NV;
		public void* pNext;
		public VkFormat vertexFormat;
		public uint maxGeometryIndexValue;
		public uint maxClusterUniqueGeometryCount;
		public uint maxClusterTriangleCount;
		public uint maxClusterVertexCount;
		public uint maxTotalTriangleCount;
		public uint maxTotalVertexCount;
		public uint minPositionTruncateBitCount;

		public VkClusterAccelerationStructureTriangleClusterInputNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkClusterAccelerationStructureMoveObjectsInputNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_CLUSTER_ACCELERATION_STRUCTURE_MOVE_OBJECTS_INPUT_NV;
		public void* pNext;
		public VkClusterAccelerationStructureTypeNV type;
		public VkBool32 noMoveOverlap;
		public ulong maxMovedBytes;

		public VkClusterAccelerationStructureMoveObjectsInputNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkClusterAccelerationStructureInputInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_CLUSTER_ACCELERATION_STRUCTURE_INPUT_INFO_NV;
		public void* pNext;
		public uint maxAccelerationStructureCount;
		public VkBuildAccelerationStructureFlagsKHR flags;
		public VkClusterAccelerationStructureOpTypeNV opType;
		public VkClusterAccelerationStructureOpModeNV opMode;
		public VkClusterAccelerationStructureOpInputNV opInput;

		public VkClusterAccelerationStructureInputInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkClusterAccelerationStructureCommandsInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_CLUSTER_ACCELERATION_STRUCTURE_COMMANDS_INFO_NV;
		public void* pNext;
		public VkClusterAccelerationStructureInputInfoNV input;
		public ulong dstImplicitData;
		public ulong scratchData;
		public VkStridedDeviceAddressRegionKHR dstAddressesArray;
		public VkStridedDeviceAddressRegionKHR dstSizesArray;
		public VkStridedDeviceAddressRegionKHR srcInfosArray;
		public ulong srcInfosCount;
		public VkClusterAccelerationStructureAddressResolutionFlagsNV addressResolutionFlags;

		public VkClusterAccelerationStructureCommandsInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceMultiDrawPropertiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MULTI_DRAW_PROPERTIES_EXT;
		public void* pNext;
		public uint maxMultiDrawCount;

		public VkPhysicalDeviceMultiDrawPropertiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkGraphicsShaderGroupCreateInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_GRAPHICS_SHADER_GROUP_CREATE_INFO_NV;
		public void* pNext;
		public uint stageCount;
		public VkPipelineShaderStageCreateInfo* pStages;
		public VkPipelineVertexInputStateCreateInfo* pVertexInputState;
		public VkPipelineTessellationStateCreateInfo* pTessellationState;

		public VkGraphicsShaderGroupCreateInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkGraphicsPipelineShaderGroupsCreateInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_GRAPHICS_PIPELINE_SHADER_GROUPS_CREATE_INFO_NV;
		public void* pNext;
		public uint groupCount;
		public VkGraphicsShaderGroupCreateInfoNV* pGroups;
		public uint pipelineCount;
		public VkPipeline* pPipelines;

		public VkGraphicsPipelineShaderGroupsCreateInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBindShaderGroupIndirectCommandNV
	{
		public uint groupIndex;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBindIndexBufferIndirectCommandNV
	{
		public ulong bufferAddress;
		public uint size;
		public VkIndexType indexType;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBindVertexBufferIndirectCommandNV
	{
		public ulong bufferAddress;
		public uint size;
		public uint stride;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSetStateFlagsIndirectCommandNV
	{
		public uint data;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkIndirectCommandsStreamNV
	{
		public VkBuffer buffer;
		public ulong offset;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkIndirectCommandsLayoutTokenNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_INDIRECT_COMMANDS_LAYOUT_TOKEN_NV;
		public void* pNext;
		public VkIndirectCommandsTokenTypeNV tokenType;
		public uint stream;
		public uint offset;
		public uint vertexBindingUnit;
		public VkBool32 vertexDynamicStride;
		public VkPipelineLayout pushconstantPipelineLayout;
		public VkShaderStageFlags pushconstantShaderStageFlags;
		public uint pushconstantOffset;
		public uint pushconstantSize;
		public VkIndirectStateFlagsNV indirectStateFlags;
		public uint indexTypeCount;
		public VkIndexType* pIndexTypes;
		public uint* pIndexTypeValues;

		public VkIndirectCommandsLayoutTokenNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkIndirectCommandsLayoutCreateInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_INDIRECT_COMMANDS_LAYOUT_CREATE_INFO_NV;
		public void* pNext;
		public VkIndirectCommandsLayoutUsageFlagsNV flags;
		public VkPipelineBindPoint pipelineBindPoint;
		public uint tokenCount;
		public VkIndirectCommandsLayoutTokenNV* pTokens;
		public uint streamCount;
		public uint* pStreamStrides;

		public VkIndirectCommandsLayoutCreateInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkGeneratedCommandsInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_GENERATED_COMMANDS_INFO_NV;
		public void* pNext;
		public VkPipelineBindPoint pipelineBindPoint;
		public VkPipeline pipeline;
		public VkIndirectCommandsLayoutNV indirectCommandsLayout;
		public uint streamCount;
		public VkIndirectCommandsStreamNV* pStreams;
		public uint sequencesCount;
		public VkBuffer preprocessBuffer;
		public ulong preprocessOffset;
		public ulong preprocessSize;
		public VkBuffer sequencesCountBuffer;
		public ulong sequencesCountOffset;
		public VkBuffer sequencesIndexBuffer;
		public ulong sequencesIndexOffset;

		public VkGeneratedCommandsInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkGeneratedCommandsMemoryRequirementsInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_GENERATED_COMMANDS_MEMORY_REQUIREMENTS_INFO_NV;
		public void* pNext;
		public VkPipelineBindPoint pipelineBindPoint;
		public VkPipeline pipeline;
		public VkIndirectCommandsLayoutNV indirectCommandsLayout;
		public uint maxSequencesCount;

		public VkGeneratedCommandsMemoryRequirementsInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineIndirectDeviceAddressInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_INDIRECT_DEVICE_ADDRESS_INFO_NV;
		public void* pNext;
		public VkPipelineBindPoint pipelineBindPoint;
		public VkPipeline pipeline;

		public VkPipelineIndirectDeviceAddressInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBindPipelineIndirectCommandNV
	{
		public ulong pipelineAddress;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceFeatures2
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_FEATURES_2;
		public void* pNext;
		public VkPhysicalDeviceFeatures features;

		public VkPhysicalDeviceFeatures2()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceProperties2
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PROPERTIES_2;
		public void* pNext;
		public VkPhysicalDeviceProperties properties;

		public VkPhysicalDeviceProperties2()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkFormatProperties2
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_FORMAT_PROPERTIES_2;
		public void* pNext;
		public VkFormatProperties formatProperties;

		public VkFormatProperties2()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageFormatProperties2
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMAGE_FORMAT_PROPERTIES_2;
		public void* pNext;
		public VkImageFormatProperties imageFormatProperties;

		public VkImageFormatProperties2()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceImageFormatInfo2
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_IMAGE_FORMAT_INFO_2;
		public void* pNext;
		public VkFormat format;
		public VkImageType type;
		public VkImageTiling tiling;
		public VkImageUsageFlags usage;
		public VkImageCreateFlags flags;

		public VkPhysicalDeviceImageFormatInfo2()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkQueueFamilyProperties2
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_QUEUE_FAMILY_PROPERTIES_2;
		public void* pNext;
		public VkQueueFamilyProperties queueFamilyProperties;

		public VkQueueFamilyProperties2()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceMemoryProperties2
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MEMORY_PROPERTIES_2;
		public void* pNext;
		public VkPhysicalDeviceMemoryProperties memoryProperties;

		public VkPhysicalDeviceMemoryProperties2()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSparseImageFormatProperties2
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SPARSE_IMAGE_FORMAT_PROPERTIES_2;
		public void* pNext;
		public VkSparseImageFormatProperties properties;

		public VkSparseImageFormatProperties2()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceSparseImageFormatInfo2
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SPARSE_IMAGE_FORMAT_INFO_2;
		public void* pNext;
		public VkFormat format;
		public VkImageType type;
		public VkSampleCountFlags samples;
		public VkImageUsageFlags usage;
		public VkImageTiling tiling;

		public VkPhysicalDeviceSparseImageFormatInfo2()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDevicePushDescriptorProperties
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PUSH_DESCRIPTOR_PROPERTIES;
		public void* pNext;
		public uint maxPushDescriptors;

		public VkPhysicalDevicePushDescriptorProperties()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkConformanceVersion
	{
		public byte major;
		public byte minor;
		public byte subminor;
		public byte patch;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceDriverProperties
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DRIVER_PROPERTIES;
		public void* pNext;
		public VkDriverId driverID;
		public fixed byte driverName[(int)VulkanNative.VK_MAX_DRIVER_NAME_SIZE];
		public fixed byte driverInfo[(int)VulkanNative.VK_MAX_DRIVER_INFO_SIZE];
		public VkConformanceVersion conformanceVersion;

		public VkPhysicalDeviceDriverProperties()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPresentRegionsKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PRESENT_REGIONS_KHR;
		public void* pNext;
		public uint swapchainCount;
		public VkPresentRegionKHR* pRegions;

		public VkPresentRegionsKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPresentRegionKHR
	{
		public uint rectangleCount;
		public VkRectLayerKHR* pRectangles;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkRectLayerKHR
	{
		public VkOffset2D offset;
		public VkExtent2D extent;
		public uint layer;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceVariablePointersFeatures
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VARIABLE_POINTERS_FEATURES;
		public void* pNext;
		public VkBool32 variablePointersStorageBuffer;
		public VkBool32 variablePointers;

		public VkPhysicalDeviceVariablePointersFeatures()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkExternalMemoryProperties
	{
		public VkExternalMemoryFeatureFlags externalMemoryFeatures;
		public VkExternalMemoryHandleTypeFlags exportFromImportedHandleTypes;
		public VkExternalMemoryHandleTypeFlags compatibleHandleTypes;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceExternalImageFormatInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_EXTERNAL_IMAGE_FORMAT_INFO;
		public void* pNext;
		public VkExternalMemoryHandleTypeFlags handleType;

		public VkPhysicalDeviceExternalImageFormatInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkExternalImageFormatProperties
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_EXTERNAL_IMAGE_FORMAT_PROPERTIES;
		public void* pNext;
		public VkExternalMemoryProperties externalMemoryProperties;

		public VkExternalImageFormatProperties()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceExternalBufferInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_EXTERNAL_BUFFER_INFO;
		public void* pNext;
		public VkBufferCreateFlags flags;
		public VkBufferUsageFlags usage;
		public VkExternalMemoryHandleTypeFlags handleType;

		public VkPhysicalDeviceExternalBufferInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkExternalBufferProperties
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_EXTERNAL_BUFFER_PROPERTIES;
		public void* pNext;
		public VkExternalMemoryProperties externalMemoryProperties;

		public VkExternalBufferProperties()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceIDProperties
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_ID_PROPERTIES;
		public void* pNext;
		public fixed byte deviceUUID[(int)VulkanNative.VK_UUID_SIZE];
		public fixed byte driverUUID[(int)VulkanNative.VK_UUID_SIZE];
		public fixed byte deviceLUID[(int)VulkanNative.VK_LUID_SIZE];
		public uint deviceNodeMask;
		public VkBool32 deviceLUIDValid;

		public VkPhysicalDeviceIDProperties()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkExternalMemoryImageCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_EXTERNAL_MEMORY_IMAGE_CREATE_INFO;
		public void* pNext;
		public VkExternalMemoryHandleTypeFlags handleTypes;

		public VkExternalMemoryImageCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkExternalMemoryBufferCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_EXTERNAL_MEMORY_BUFFER_CREATE_INFO;
		public void* pNext;
		public VkExternalMemoryHandleTypeFlags handleTypes;

		public VkExternalMemoryBufferCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkExportMemoryAllocateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_EXPORT_MEMORY_ALLOCATE_INFO;
		public void* pNext;
		public VkExternalMemoryHandleTypeFlags handleTypes;

		public VkExportMemoryAllocateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImportMemoryWin32HandleInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMPORT_MEMORY_WIN32_HANDLE_INFO_KHR;
		public void* pNext;
		public VkExternalMemoryHandleTypeFlags handleType;
		public IntPtr handle;
		public IntPtr name;

		public VkImportMemoryWin32HandleInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkExportMemoryWin32HandleInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_EXPORT_MEMORY_WIN32_HANDLE_INFO_KHR;
		public void* pNext;
		public IntPtr pAttributes;
		public IntPtr dwAccess;
		public IntPtr name;

		public VkExportMemoryWin32HandleInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImportMemoryZirconHandleInfoFUCHSIA
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMPORT_MEMORY_ZIRCON_HANDLE_INFO_FUCHSIA;
		public void* pNext;
		public VkExternalMemoryHandleTypeFlags handleType;
		public IntPtr handle;

		public VkImportMemoryZirconHandleInfoFUCHSIA()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMemoryZirconHandlePropertiesFUCHSIA
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_MEMORY_ZIRCON_HANDLE_PROPERTIES_FUCHSIA;
		public void* pNext;
		public uint memoryTypeBits;

		public VkMemoryZirconHandlePropertiesFUCHSIA()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMemoryGetZirconHandleInfoFUCHSIA
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_MEMORY_GET_ZIRCON_HANDLE_INFO_FUCHSIA;
		public void* pNext;
		public VkDeviceMemory memory;
		public VkExternalMemoryHandleTypeFlags handleType;

		public VkMemoryGetZirconHandleInfoFUCHSIA()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMemoryWin32HandlePropertiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_MEMORY_WIN32_HANDLE_PROPERTIES_KHR;
		public void* pNext;
		public uint memoryTypeBits;

		public VkMemoryWin32HandlePropertiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMemoryGetWin32HandleInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_MEMORY_GET_WIN32_HANDLE_INFO_KHR;
		public void* pNext;
		public VkDeviceMemory memory;
		public VkExternalMemoryHandleTypeFlags handleType;

		public VkMemoryGetWin32HandleInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImportMemoryFdInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMPORT_MEMORY_FD_INFO_KHR;
		public void* pNext;
		public VkExternalMemoryHandleTypeFlags handleType;
		public int fd;

		public VkImportMemoryFdInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMemoryFdPropertiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_MEMORY_FD_PROPERTIES_KHR;
		public void* pNext;
		public uint memoryTypeBits;

		public VkMemoryFdPropertiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMemoryGetFdInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_MEMORY_GET_FD_INFO_KHR;
		public void* pNext;
		public VkDeviceMemory memory;
		public VkExternalMemoryHandleTypeFlags handleType;

		public VkMemoryGetFdInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkWin32KeyedMutexAcquireReleaseInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_WIN32_KEYED_MUTEX_ACQUIRE_RELEASE_INFO_KHR;
		public void* pNext;
		public uint acquireCount;
		public VkDeviceMemory* pAcquireSyncs;
		public ulong* pAcquireKeys;
		public uint* pAcquireTimeouts;
		public uint releaseCount;
		public VkDeviceMemory* pReleaseSyncs;
		public ulong* pReleaseKeys;

		public VkWin32KeyedMutexAcquireReleaseInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImportMemoryMetalHandleInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMPORT_MEMORY_METAL_HANDLE_INFO_EXT;
		public void* pNext;
		public VkExternalMemoryHandleTypeFlags handleType;
		public void* handle;

		public VkImportMemoryMetalHandleInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMemoryMetalHandlePropertiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_MEMORY_METAL_HANDLE_PROPERTIES_EXT;
		public void* pNext;
		public uint memoryTypeBits;

		public VkMemoryMetalHandlePropertiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMemoryGetMetalHandleInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_MEMORY_GET_METAL_HANDLE_INFO_EXT;
		public void* pNext;
		public VkDeviceMemory memory;
		public VkExternalMemoryHandleTypeFlags handleType;

		public VkMemoryGetMetalHandleInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceExternalSemaphoreInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_EXTERNAL_SEMAPHORE_INFO;
		public void* pNext;
		public VkExternalSemaphoreHandleTypeFlags handleType;

		public VkPhysicalDeviceExternalSemaphoreInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkExternalSemaphoreProperties
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_EXTERNAL_SEMAPHORE_PROPERTIES;
		public void* pNext;
		public VkExternalSemaphoreHandleTypeFlags exportFromImportedHandleTypes;
		public VkExternalSemaphoreHandleTypeFlags compatibleHandleTypes;
		public VkExternalSemaphoreFeatureFlags externalSemaphoreFeatures;

		public VkExternalSemaphoreProperties()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkExportSemaphoreCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_EXPORT_SEMAPHORE_CREATE_INFO;
		public void* pNext;
		public VkExternalSemaphoreHandleTypeFlags handleTypes;

		public VkExportSemaphoreCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImportSemaphoreWin32HandleInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMPORT_SEMAPHORE_WIN32_HANDLE_INFO_KHR;
		public void* pNext;
		public VkSemaphore semaphore;
		public VkSemaphoreImportFlags flags;
		public VkExternalSemaphoreHandleTypeFlags handleType;
		public IntPtr handle;
		public IntPtr name;

		public VkImportSemaphoreWin32HandleInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkExportSemaphoreWin32HandleInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_EXPORT_SEMAPHORE_WIN32_HANDLE_INFO_KHR;
		public void* pNext;
		public IntPtr pAttributes;
		public IntPtr dwAccess;
		public IntPtr name;

		public VkExportSemaphoreWin32HandleInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkD3D12FenceSubmitInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_D3D12_FENCE_SUBMIT_INFO_KHR;
		public void* pNext;
		public uint waitSemaphoreValuesCount;
		public ulong* pWaitSemaphoreValues;
		public uint signalSemaphoreValuesCount;
		public ulong* pSignalSemaphoreValues;

		public VkD3D12FenceSubmitInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSemaphoreGetWin32HandleInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SEMAPHORE_GET_WIN32_HANDLE_INFO_KHR;
		public void* pNext;
		public VkSemaphore semaphore;
		public VkExternalSemaphoreHandleTypeFlags handleType;

		public VkSemaphoreGetWin32HandleInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImportSemaphoreFdInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMPORT_SEMAPHORE_FD_INFO_KHR;
		public void* pNext;
		public VkSemaphore semaphore;
		public VkSemaphoreImportFlags flags;
		public VkExternalSemaphoreHandleTypeFlags handleType;
		public int fd;

		public VkImportSemaphoreFdInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSemaphoreGetFdInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SEMAPHORE_GET_FD_INFO_KHR;
		public void* pNext;
		public VkSemaphore semaphore;
		public VkExternalSemaphoreHandleTypeFlags handleType;

		public VkSemaphoreGetFdInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImportSemaphoreZirconHandleInfoFUCHSIA
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMPORT_SEMAPHORE_ZIRCON_HANDLE_INFO_FUCHSIA;
		public void* pNext;
		public VkSemaphore semaphore;
		public VkSemaphoreImportFlags flags;
		public VkExternalSemaphoreHandleTypeFlags handleType;
		public IntPtr zirconHandle;

		public VkImportSemaphoreZirconHandleInfoFUCHSIA()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSemaphoreGetZirconHandleInfoFUCHSIA
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SEMAPHORE_GET_ZIRCON_HANDLE_INFO_FUCHSIA;
		public void* pNext;
		public VkSemaphore semaphore;
		public VkExternalSemaphoreHandleTypeFlags handleType;

		public VkSemaphoreGetZirconHandleInfoFUCHSIA()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceExternalFenceInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_EXTERNAL_FENCE_INFO;
		public void* pNext;
		public VkExternalFenceHandleTypeFlags handleType;

		public VkPhysicalDeviceExternalFenceInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkExternalFenceProperties
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_EXTERNAL_FENCE_PROPERTIES;
		public void* pNext;
		public VkExternalFenceHandleTypeFlags exportFromImportedHandleTypes;
		public VkExternalFenceHandleTypeFlags compatibleHandleTypes;
		public VkExternalFenceFeatureFlags externalFenceFeatures;

		public VkExternalFenceProperties()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkExportFenceCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_EXPORT_FENCE_CREATE_INFO;
		public void* pNext;
		public VkExternalFenceHandleTypeFlags handleTypes;

		public VkExportFenceCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImportFenceWin32HandleInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMPORT_FENCE_WIN32_HANDLE_INFO_KHR;
		public void* pNext;
		public VkFence fence;
		public VkFenceImportFlags flags;
		public VkExternalFenceHandleTypeFlags handleType;
		public IntPtr handle;
		public IntPtr name;

		public VkImportFenceWin32HandleInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkExportFenceWin32HandleInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_EXPORT_FENCE_WIN32_HANDLE_INFO_KHR;
		public void* pNext;
		public IntPtr pAttributes;
		public IntPtr dwAccess;
		public IntPtr name;

		public VkExportFenceWin32HandleInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkFenceGetWin32HandleInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_FENCE_GET_WIN32_HANDLE_INFO_KHR;
		public void* pNext;
		public VkFence fence;
		public VkExternalFenceHandleTypeFlags handleType;

		public VkFenceGetWin32HandleInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImportFenceFdInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMPORT_FENCE_FD_INFO_KHR;
		public void* pNext;
		public VkFence fence;
		public VkFenceImportFlags flags;
		public VkExternalFenceHandleTypeFlags handleType;
		public int fd;

		public VkImportFenceFdInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkFenceGetFdInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_FENCE_GET_FD_INFO_KHR;
		public void* pNext;
		public VkFence fence;
		public VkExternalFenceHandleTypeFlags handleType;

		public VkFenceGetFdInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkExportFenceSciSyncInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_EXPORT_FENCE_SCI_SYNC_INFO_NV;
		public void* pNext;
		public IntPtr pAttributes;

		public VkExportFenceSciSyncInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImportFenceSciSyncInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMPORT_FENCE_SCI_SYNC_INFO_NV;
		public void* pNext;
		public VkFence fence;
		public VkExternalFenceHandleTypeFlags handleType;
		public void* handle;

		public VkImportFenceSciSyncInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkFenceGetSciSyncInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_FENCE_GET_SCI_SYNC_INFO_NV;
		public void* pNext;
		public VkFence fence;
		public VkExternalFenceHandleTypeFlags handleType;

		public VkFenceGetSciSyncInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkExportSemaphoreSciSyncInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_EXPORT_SEMAPHORE_SCI_SYNC_INFO_NV;
		public void* pNext;
		public IntPtr pAttributes;

		public VkExportSemaphoreSciSyncInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImportSemaphoreSciSyncInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMPORT_SEMAPHORE_SCI_SYNC_INFO_NV;
		public void* pNext;
		public VkSemaphore semaphore;
		public VkExternalSemaphoreHandleTypeFlags handleType;
		public void* handle;

		public VkImportSemaphoreSciSyncInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSemaphoreGetSciSyncInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SEMAPHORE_GET_SCI_SYNC_INFO_NV;
		public void* pNext;
		public VkSemaphore semaphore;
		public VkExternalSemaphoreHandleTypeFlags handleType;

		public VkSemaphoreGetSciSyncInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSciSyncAttributesInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SCI_SYNC_ATTRIBUTES_INFO_NV;
		public void* pNext;
		public VkSciSyncClientTypeNV clientType;
		public VkSciSyncPrimitiveTypeNV primitiveType;

		public VkSciSyncAttributesInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceExternalSciSyncFeaturesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_EXTERNAL_SCI_SYNC_FEATURES_NV;
		public void* pNext;
		public VkBool32 sciSyncFence;
		public VkBool32 sciSyncSemaphore;
		public VkBool32 sciSyncImport;
		public VkBool32 sciSyncExport;

		public VkPhysicalDeviceExternalSciSyncFeaturesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceExternalSciSync2FeaturesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_EXTERNAL_SCI_SYNC_2_FEATURES_NV;
		public void* pNext;
		public VkBool32 sciSyncFence;
		public VkBool32 sciSyncSemaphore2;
		public VkBool32 sciSyncImport;
		public VkBool32 sciSyncExport;

		public VkPhysicalDeviceExternalSciSync2FeaturesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSemaphoreSciSyncPoolCreateInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SEMAPHORE_SCI_SYNC_POOL_CREATE_INFO_NV;
		public void* pNext;
		public IntPtr handle;

		public VkSemaphoreSciSyncPoolCreateInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSemaphoreSciSyncCreateInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SEMAPHORE_SCI_SYNC_CREATE_INFO_NV;
		public void* pNext;
		public VkSemaphoreSciSyncPoolNV semaphorePool;
		public IntPtr pFence;

		public VkSemaphoreSciSyncCreateInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDeviceSemaphoreSciSyncPoolReservationCreateInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEVICE_SEMAPHORE_SCI_SYNC_POOL_RESERVATION_CREATE_INFO_NV;
		public void* pNext;
		public uint semaphoreSciSyncPoolRequestCount;

		public VkDeviceSemaphoreSciSyncPoolReservationCreateInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceMultiviewFeatures
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MULTIVIEW_FEATURES;
		public void* pNext;
		public VkBool32 multiview;
		public VkBool32 multiviewGeometryShader;
		public VkBool32 multiviewTessellationShader;

		public VkPhysicalDeviceMultiviewFeatures()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceMultiviewProperties
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MULTIVIEW_PROPERTIES;
		public void* pNext;
		public uint maxMultiviewViewCount;
		public uint maxMultiviewInstanceIndex;

		public VkPhysicalDeviceMultiviewProperties()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkRenderPassMultiviewCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_RENDER_PASS_MULTIVIEW_CREATE_INFO;
		public void* pNext;
		public uint subpassCount;
		public uint* pViewMasks;
		public uint dependencyCount;
		public int* pViewOffsets;
		public uint correlationMaskCount;
		public uint* pCorrelationMasks;

		public VkRenderPassMultiviewCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSurfaceCapabilities2EXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SURFACE_CAPABILITIES_2_EXT;
		public void* pNext;
		public uint minImageCount;
		public uint maxImageCount;
		public VkExtent2D currentExtent;
		public VkExtent2D minImageExtent;
		public VkExtent2D maxImageExtent;
		public uint maxImageArrayLayers;
		public VkSurfaceTransformFlagsKHR supportedTransforms;
		public VkSurfaceTransformFlagsKHR currentTransform;
		public VkCompositeAlphaFlagsKHR supportedCompositeAlpha;
		public VkImageUsageFlags supportedUsageFlags;
		public VkSurfaceCounterFlagsEXT supportedSurfaceCounters;

		public VkSurfaceCapabilities2EXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDisplayPowerInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DISPLAY_POWER_INFO_EXT;
		public void* pNext;
		public VkDisplayPowerStateEXT powerState;

		public VkDisplayPowerInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDeviceEventInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEVICE_EVENT_INFO_EXT;
		public void* pNext;
		public VkDeviceEventTypeEXT deviceEvent;

		public VkDeviceEventInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDisplayEventInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DISPLAY_EVENT_INFO_EXT;
		public void* pNext;
		public VkDisplayEventTypeEXT displayEvent;

		public VkDisplayEventInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSwapchainCounterCreateInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SWAPCHAIN_COUNTER_CREATE_INFO_EXT;
		public void* pNext;
		public VkSurfaceCounterFlagsEXT surfaceCounters;

		public VkSwapchainCounterCreateInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceGroupProperties
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_GROUP_PROPERTIES;
		public void* pNext;
		public uint physicalDeviceCount;
		public VkPhysicalDevice physicalDevices_0;
		public VkPhysicalDevice physicalDevices_1;
		public VkPhysicalDevice physicalDevices_2;
		public VkPhysicalDevice physicalDevices_3;
		public VkPhysicalDevice physicalDevices_4;
		public VkPhysicalDevice physicalDevices_5;
		public VkPhysicalDevice physicalDevices_6;
		public VkPhysicalDevice physicalDevices_7;
		public VkPhysicalDevice physicalDevices_8;
		public VkPhysicalDevice physicalDevices_9;
		public VkPhysicalDevice physicalDevices_10;
		public VkPhysicalDevice physicalDevices_11;
		public VkPhysicalDevice physicalDevices_12;
		public VkPhysicalDevice physicalDevices_13;
		public VkPhysicalDevice physicalDevices_14;
		public VkPhysicalDevice physicalDevices_15;
		public VkPhysicalDevice physicalDevices_16;
		public VkPhysicalDevice physicalDevices_17;
		public VkPhysicalDevice physicalDevices_18;
		public VkPhysicalDevice physicalDevices_19;
		public VkPhysicalDevice physicalDevices_20;
		public VkPhysicalDevice physicalDevices_21;
		public VkPhysicalDevice physicalDevices_22;
		public VkPhysicalDevice physicalDevices_23;
		public VkPhysicalDevice physicalDevices_24;
		public VkPhysicalDevice physicalDevices_25;
		public VkPhysicalDevice physicalDevices_26;
		public VkPhysicalDevice physicalDevices_27;
		public VkPhysicalDevice physicalDevices_28;
		public VkPhysicalDevice physicalDevices_29;
		public VkPhysicalDevice physicalDevices_30;
		public VkPhysicalDevice physicalDevices_31;
		public VkBool32 subsetAllocation;

		public VkPhysicalDeviceGroupProperties()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMemoryAllocateFlagsInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_MEMORY_ALLOCATE_FLAGS_INFO;
		public void* pNext;
		public VkMemoryAllocateFlags flags;
		public uint deviceMask;

		public VkMemoryAllocateFlagsInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBindBufferMemoryInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_BIND_BUFFER_MEMORY_INFO;
		public void* pNext;
		public VkBuffer buffer;
		public VkDeviceMemory memory;
		public ulong memoryOffset;

		public VkBindBufferMemoryInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBindBufferMemoryDeviceGroupInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_BIND_BUFFER_MEMORY_DEVICE_GROUP_INFO;
		public void* pNext;
		public uint deviceIndexCount;
		public uint* pDeviceIndices;

		public VkBindBufferMemoryDeviceGroupInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBindImageMemoryInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_BIND_IMAGE_MEMORY_INFO;
		public void* pNext;
		public VkImage image;
		public VkDeviceMemory memory;
		public ulong memoryOffset;

		public VkBindImageMemoryInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBindImageMemoryDeviceGroupInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_BIND_IMAGE_MEMORY_DEVICE_GROUP_INFO;
		public void* pNext;
		public uint deviceIndexCount;
		public uint* pDeviceIndices;
		public uint splitInstanceBindRegionCount;
		public VkRect2D* pSplitInstanceBindRegions;

		public VkBindImageMemoryDeviceGroupInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDeviceGroupRenderPassBeginInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEVICE_GROUP_RENDER_PASS_BEGIN_INFO;
		public void* pNext;
		public uint deviceMask;
		public uint deviceRenderAreaCount;
		public VkRect2D* pDeviceRenderAreas;

		public VkDeviceGroupRenderPassBeginInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDeviceGroupCommandBufferBeginInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEVICE_GROUP_COMMAND_BUFFER_BEGIN_INFO;
		public void* pNext;
		public uint deviceMask;

		public VkDeviceGroupCommandBufferBeginInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDeviceGroupSubmitInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEVICE_GROUP_SUBMIT_INFO;
		public void* pNext;
		public uint waitSemaphoreCount;
		public uint* pWaitSemaphoreDeviceIndices;
		public uint commandBufferCount;
		public uint* pCommandBufferDeviceMasks;
		public uint signalSemaphoreCount;
		public uint* pSignalSemaphoreDeviceIndices;

		public VkDeviceGroupSubmitInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDeviceGroupBindSparseInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEVICE_GROUP_BIND_SPARSE_INFO;
		public void* pNext;
		public uint resourceDeviceIndex;
		public uint memoryDeviceIndex;

		public VkDeviceGroupBindSparseInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDeviceGroupPresentCapabilitiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEVICE_GROUP_PRESENT_CAPABILITIES_KHR;
		public void* pNext;
		public fixed uint presentMask[(int)VulkanNative.VK_MAX_DEVICE_GROUP_SIZE];
		public VkDeviceGroupPresentModeFlagsKHR modes;

		public VkDeviceGroupPresentCapabilitiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageSwapchainCreateInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMAGE_SWAPCHAIN_CREATE_INFO_KHR;
		public void* pNext;
		public VkSwapchainKHR swapchain;

		public VkImageSwapchainCreateInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBindImageMemorySwapchainInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_BIND_IMAGE_MEMORY_SWAPCHAIN_INFO_KHR;
		public void* pNext;
		public VkSwapchainKHR swapchain;
		public uint imageIndex;

		public VkBindImageMemorySwapchainInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAcquireNextImageInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_ACQUIRE_NEXT_IMAGE_INFO_KHR;
		public void* pNext;
		public VkSwapchainKHR swapchain;
		public ulong timeout;
		public VkSemaphore semaphore;
		public VkFence fence;
		public uint deviceMask;

		public VkAcquireNextImageInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDeviceGroupPresentInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEVICE_GROUP_PRESENT_INFO_KHR;
		public void* pNext;
		public uint swapchainCount;
		public uint* pDeviceMasks;
		public VkDeviceGroupPresentModeFlagsKHR mode;

		public VkDeviceGroupPresentInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDeviceGroupDeviceCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEVICE_GROUP_DEVICE_CREATE_INFO;
		public void* pNext;
		public uint physicalDeviceCount;
		public VkPhysicalDevice* pPhysicalDevices;

		public VkDeviceGroupDeviceCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDeviceGroupSwapchainCreateInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEVICE_GROUP_SWAPCHAIN_CREATE_INFO_KHR;
		public void* pNext;
		public VkDeviceGroupPresentModeFlagsKHR modes;

		public VkDeviceGroupSwapchainCreateInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDescriptorUpdateTemplateEntry
	{
		public uint dstBinding;
		public uint dstArrayElement;
		public uint descriptorCount;
		public VkDescriptorType descriptorType;
		public UIntPtr offset;
		public UIntPtr stride;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDescriptorUpdateTemplateCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DESCRIPTOR_UPDATE_TEMPLATE_CREATE_INFO;
		public void* pNext;
		public uint flags;
		public uint descriptorUpdateEntryCount;
		public VkDescriptorUpdateTemplateEntry* pDescriptorUpdateEntries;
		public VkDescriptorUpdateTemplateType templateType;
		public VkDescriptorSetLayout descriptorSetLayout;
		public VkPipelineBindPoint pipelineBindPoint;
		public VkPipelineLayout pipelineLayout;
		public uint set;

		public VkDescriptorUpdateTemplateCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkXYColorEXT
	{
		public float x;
		public float y;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDevicePresentIdFeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PRESENT_ID_FEATURES_KHR;
		public void* pNext;
		public VkBool32 presentId;

		public VkPhysicalDevicePresentIdFeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPresentIdKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PRESENT_ID_KHR;
		public void* pNext;
		public uint swapchainCount;
		public ulong* pPresentIds;

		public VkPresentIdKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDevicePresentId2FeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PRESENT_ID_2_FEATURES_KHR;
		public void* pNext;
		public VkBool32 presentId2;

		public VkPhysicalDevicePresentId2FeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPresentId2KHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PRESENT_ID_2_KHR;
		public void* pNext;
		public uint swapchainCount;
		public ulong* pPresentIds;

		public VkPresentId2KHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPresentWait2InfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PRESENT_WAIT_2_INFO_KHR;
		public void* pNext;
		public ulong presentId;
		public ulong timeout;

		public VkPresentWait2InfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDevicePresentWaitFeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PRESENT_WAIT_FEATURES_KHR;
		public void* pNext;
		public VkBool32 presentWait;

		public VkPhysicalDevicePresentWaitFeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDevicePresentWait2FeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PRESENT_WAIT_2_FEATURES_KHR;
		public void* pNext;
		public VkBool32 presentWait2;

		public VkPhysicalDevicePresentWait2FeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDevicePresentTimingFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PRESENT_TIMING_FEATURES_EXT;
		public void* pNext;
		public VkBool32 presentTiming;
		public VkBool32 presentAtAbsoluteTime;
		public VkBool32 presentAtRelativeTime;

		public VkPhysicalDevicePresentTimingFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPresentTimingSurfaceCapabilitiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PRESENT_TIMING_SURFACE_CAPABILITIES_EXT;
		public void* pNext;
		public VkBool32 presentTimingSupported;
		public VkBool32 presentAtAbsoluteTimeSupported;
		public VkBool32 presentAtRelativeTimeSupported;
		public VkPresentStageFlagsEXT presentStageQueries;

		public VkPresentTimingSurfaceCapabilitiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSwapchainTimingPropertiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SWAPCHAIN_TIMING_PROPERTIES_EXT;
		public void* pNext;
		public ulong refreshDuration;
		public ulong refreshInterval;

		public VkSwapchainTimingPropertiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSwapchainTimeDomainPropertiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SWAPCHAIN_TIME_DOMAIN_PROPERTIES_EXT;
		public void* pNext;
		public uint timeDomainCount;
		public VkTimeDomainKHR* pTimeDomains;
		public ulong* pTimeDomainIds;

		public VkSwapchainTimeDomainPropertiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPresentStageTimeEXT
	{
		public VkPresentStageFlagsEXT stage;
		public ulong time;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPastPresentationTimingInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PAST_PRESENTATION_TIMING_INFO_EXT;
		public void* pNext;
		public VkPastPresentationTimingFlagsEXT flags;
		public VkSwapchainKHR swapchain;

		public VkPastPresentationTimingInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPastPresentationTimingPropertiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PAST_PRESENTATION_TIMING_PROPERTIES_EXT;
		public void* pNext;
		public ulong timingPropertiesCounter;
		public ulong timeDomainsCounter;
		public uint presentationTimingCount;
		public VkPastPresentationTimingEXT* pPresentationTimings;

		public VkPastPresentationTimingPropertiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPastPresentationTimingEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PAST_PRESENTATION_TIMING_EXT;
		public void* pNext;
		public ulong presentId;
		public ulong targetTime;
		public uint presentStageCount;
		public VkPresentStageTimeEXT* pPresentStages;
		public VkTimeDomainKHR timeDomain;
		public ulong timeDomainId;
		public VkBool32 reportComplete;

		public VkPastPresentationTimingEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPresentTimingsInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PRESENT_TIMINGS_INFO_EXT;
		public void* pNext;
		public uint swapchainCount;
		public VkPresentTimingInfoEXT* pTimingInfos;

		public VkPresentTimingsInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPresentTimingInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PRESENT_TIMING_INFO_EXT;
		public void* pNext;
		public VkPresentTimingInfoFlagsEXT flags;
		public ulong targetTime;
		public ulong timeDomainId;
		public VkPresentStageFlagsEXT presentStageQueries;
		public VkPresentStageFlagsEXT targetTimeDomainPresentStage;

		public VkPresentTimingInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSwapchainCalibratedTimestampInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SWAPCHAIN_CALIBRATED_TIMESTAMP_INFO_EXT;
		public void* pNext;
		public VkSwapchainKHR swapchain;
		public VkPresentStageFlagsEXT presentStage;
		public ulong timeDomainId;

		public VkSwapchainCalibratedTimestampInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkHdrMetadataEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_HDR_METADATA_EXT;
		public void* pNext;
		public VkXYColorEXT displayPrimaryRed;
		public VkXYColorEXT displayPrimaryGreen;
		public VkXYColorEXT displayPrimaryBlue;
		public VkXYColorEXT whitePoint;
		public float maxLuminance;
		public float minLuminance;
		public float maxContentLightLevel;
		public float maxFrameAverageLightLevel;

		public VkHdrMetadataEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkHdrVividDynamicMetadataHUAWEI
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_HDR_VIVID_DYNAMIC_METADATA_HUAWEI;
		public void* pNext;
		public UIntPtr dynamicMetadataSize;
		public void* pDynamicMetadata;

		public VkHdrVividDynamicMetadataHUAWEI()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkHdrSmpteSt209450GOOGLE
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_HDR_SMPTE_ST_209450_GOOGLE;
		public void* pNext;
		public UIntPtr metadataSize;
		public void* pMetadata;
		public VkHdrSmpteSt209450PowerPreferenceGOOGLE powerPreference;

		public VkHdrSmpteSt209450GOOGLE()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSurfaceCapabilitiesHdrSmpteSt209450GOOGLE
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SURFACE_CAPABILITIES_HDR_SMPTE_ST_209450_GOOGLE;
		public void* pNext;
		public VkBool32 hdrSmpteSt209450Supported;

		public VkSurfaceCapabilitiesHdrSmpteSt209450GOOGLE()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDisplayNativeHdrSurfaceCapabilitiesAMD
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DISPLAY_NATIVE_HDR_SURFACE_CAPABILITIES_AMD;
		public void* pNext;
		public VkBool32 localDimmingSupport;

		public VkDisplayNativeHdrSurfaceCapabilitiesAMD()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSwapchainDisplayNativeHdrCreateInfoAMD
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SWAPCHAIN_DISPLAY_NATIVE_HDR_CREATE_INFO_AMD;
		public void* pNext;
		public VkBool32 localDimmingEnable;

		public VkSwapchainDisplayNativeHdrCreateInfoAMD()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkRefreshCycleDurationGOOGLE
	{
		public ulong refreshDuration;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPastPresentationTimingGOOGLE
	{
		public uint presentID;
		public ulong desiredPresentTime;
		public ulong actualPresentTime;
		public ulong earliestPresentTime;
		public ulong presentMargin;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPresentTimesInfoGOOGLE
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PRESENT_TIMES_INFO_GOOGLE;
		public void* pNext;
		public uint swapchainCount;
		public VkPresentTimeGOOGLE* pTimes;

		public VkPresentTimesInfoGOOGLE()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPresentTimeGOOGLE
	{
		public uint presentID;
		public ulong desiredPresentTime;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkIOSSurfaceCreateInfoMVK
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IOS_SURFACE_CREATE_INFO_MVK;
		public void* pNext;
		public uint flags;
		public void* pView;

		public VkIOSSurfaceCreateInfoMVK()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMacOSSurfaceCreateInfoMVK
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_MACOS_SURFACE_CREATE_INFO_MVK;
		public void* pNext;
		public uint flags;
		public void* pView;

		public VkMacOSSurfaceCreateInfoMVK()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMetalSurfaceCreateInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_METAL_SURFACE_CREATE_INFO_EXT;
		public void* pNext;
		public uint flags;
		public IntPtr pLayer;

		public VkMetalSurfaceCreateInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkViewportWScalingNV
	{
		public float xcoeff;
		public float ycoeff;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineViewportWScalingStateCreateInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_VIEWPORT_W_SCALING_STATE_CREATE_INFO_NV;
		public void* pNext;
		public VkBool32 viewportWScalingEnable;
		public uint viewportCount;
		public VkViewportWScalingNV* pViewportWScalings;

		public VkPipelineViewportWScalingStateCreateInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkViewportSwizzleNV
	{
		public VkViewportCoordinateSwizzleNV x;
		public VkViewportCoordinateSwizzleNV y;
		public VkViewportCoordinateSwizzleNV z;
		public VkViewportCoordinateSwizzleNV w;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineViewportSwizzleStateCreateInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_VIEWPORT_SWIZZLE_STATE_CREATE_INFO_NV;
		public void* pNext;
		public uint flags;
		public uint viewportCount;
		public VkViewportSwizzleNV* pViewportSwizzles;

		public VkPipelineViewportSwizzleStateCreateInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceDiscardRectanglePropertiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DISCARD_RECTANGLE_PROPERTIES_EXT;
		public void* pNext;
		public uint maxDiscardRectangles;

		public VkPhysicalDeviceDiscardRectanglePropertiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineDiscardRectangleStateCreateInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_DISCARD_RECTANGLE_STATE_CREATE_INFO_EXT;
		public void* pNext;
		public uint flags;
		public VkDiscardRectangleModeEXT discardRectangleMode;
		public uint discardRectangleCount;
		public VkRect2D* pDiscardRectangles;

		public VkPipelineDiscardRectangleStateCreateInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceMultiviewPerViewAttributesPropertiesNVX
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MULTIVIEW_PER_VIEW_ATTRIBUTES_PROPERTIES_NVX;
		public void* pNext;
		public VkBool32 perViewPositionAllComponents;

		public VkPhysicalDeviceMultiviewPerViewAttributesPropertiesNVX()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkInputAttachmentAspectReference
	{
		public uint subpass;
		public uint inputAttachmentIndex;
		public VkImageAspectFlags aspectMask;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkRenderPassInputAttachmentAspectCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_RENDER_PASS_INPUT_ATTACHMENT_ASPECT_CREATE_INFO;
		public void* pNext;
		public uint aspectReferenceCount;
		public VkInputAttachmentAspectReference* pAspectReferences;

		public VkRenderPassInputAttachmentAspectCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceSurfaceInfo2KHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SURFACE_INFO_2_KHR;
		public void* pNext;
		public VkSurfaceKHR surface;

		public VkPhysicalDeviceSurfaceInfo2KHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSurfaceCapabilities2KHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SURFACE_CAPABILITIES_2_KHR;
		public void* pNext;
		public VkSurfaceCapabilitiesKHR surfaceCapabilities;

		public VkSurfaceCapabilities2KHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSurfaceFormat2KHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SURFACE_FORMAT_2_KHR;
		public void* pNext;
		public VkSurfaceFormatKHR surfaceFormat;

		public VkSurfaceFormat2KHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDisplayProperties2KHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DISPLAY_PROPERTIES_2_KHR;
		public void* pNext;
		public VkDisplayPropertiesKHR displayProperties;

		public VkDisplayProperties2KHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDisplayPlaneProperties2KHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DISPLAY_PLANE_PROPERTIES_2_KHR;
		public void* pNext;
		public VkDisplayPlanePropertiesKHR displayPlaneProperties;

		public VkDisplayPlaneProperties2KHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDisplayModeProperties2KHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DISPLAY_MODE_PROPERTIES_2_KHR;
		public void* pNext;
		public VkDisplayModePropertiesKHR displayModeProperties;

		public VkDisplayModeProperties2KHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDisplayModeStereoPropertiesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DISPLAY_MODE_STEREO_PROPERTIES_NV;
		public void* pNext;
		public VkBool32 hdmi3DSupported;

		public VkDisplayModeStereoPropertiesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDisplayPlaneInfo2KHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DISPLAY_PLANE_INFO_2_KHR;
		public void* pNext;
		public VkDisplayModeKHR mode;
		public uint planeIndex;

		public VkDisplayPlaneInfo2KHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDisplayPlaneCapabilities2KHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DISPLAY_PLANE_CAPABILITIES_2_KHR;
		public void* pNext;
		public VkDisplayPlaneCapabilitiesKHR capabilities;

		public VkDisplayPlaneCapabilities2KHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSharedPresentSurfaceCapabilitiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SHARED_PRESENT_SURFACE_CAPABILITIES_KHR;
		public void* pNext;
		public VkImageUsageFlags sharedPresentSupportedUsageFlags;

		public VkSharedPresentSurfaceCapabilitiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSwapchainFlagsSurfaceCapabilitiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SWAPCHAIN_FLAGS_SURFACE_CAPABILITIES_EXT;
		public void* pNext;
		public VkSwapchainCreateFlagsKHR swapchainSupportedFlags;

		public VkSwapchainFlagsSurfaceCapabilitiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSharedPresentSurfaceCapabilities2KHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SHARED_PRESENT_SURFACE_CAPABILITIES_2_KHR;
		public void* pNext;
		public ulong sharedPresentSupportedUsageFlags;

		public VkSharedPresentSurfaceCapabilities2KHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDevice16BitStorageFeatures
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_16BIT_STORAGE_FEATURES;
		public void* pNext;
		public VkBool32 storageBuffer16BitAccess;
		public VkBool32 uniformAndStorageBuffer16BitAccess;
		public VkBool32 storagePushConstant16;
		public VkBool32 storageInputOutput16;

		public VkPhysicalDevice16BitStorageFeatures()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceSubgroupProperties
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SUBGROUP_PROPERTIES;
		public void* pNext;
		public uint subgroupSize;
		public VkShaderStageFlags supportedStages;
		public VkSubgroupFeatureFlags supportedOperations;
		public VkBool32 quadOperationsInAllStages;

		public VkPhysicalDeviceSubgroupProperties()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderSubgroupExtendedTypesFeatures
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_SUBGROUP_EXTENDED_TYPES_FEATURES;
		public void* pNext;
		public VkBool32 shaderSubgroupExtendedTypes;

		public VkPhysicalDeviceShaderSubgroupExtendedTypesFeatures()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBufferMemoryRequirementsInfo2
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_BUFFER_MEMORY_REQUIREMENTS_INFO_2;
		public void* pNext;
		public VkBuffer buffer;

		public VkBufferMemoryRequirementsInfo2()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDeviceBufferMemoryRequirements
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEVICE_BUFFER_MEMORY_REQUIREMENTS;
		public void* pNext;
		public VkBufferCreateInfo* pCreateInfo;

		public VkDeviceBufferMemoryRequirements()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageMemoryRequirementsInfo2
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMAGE_MEMORY_REQUIREMENTS_INFO_2;
		public void* pNext;
		public VkImage image;

		public VkImageMemoryRequirementsInfo2()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageSparseMemoryRequirementsInfo2
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMAGE_SPARSE_MEMORY_REQUIREMENTS_INFO_2;
		public void* pNext;
		public VkImage image;

		public VkImageSparseMemoryRequirementsInfo2()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDeviceImageMemoryRequirements
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEVICE_IMAGE_MEMORY_REQUIREMENTS;
		public void* pNext;
		public VkImageCreateInfo* pCreateInfo;
		public VkImageAspectFlags planeAspect;

		public VkDeviceImageMemoryRequirements()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMemoryRequirements2
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_MEMORY_REQUIREMENTS_2;
		public void* pNext;
		public VkMemoryRequirements memoryRequirements;

		public VkMemoryRequirements2()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSparseImageMemoryRequirements2
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SPARSE_IMAGE_MEMORY_REQUIREMENTS_2;
		public void* pNext;
		public VkSparseImageMemoryRequirements memoryRequirements;

		public VkSparseImageMemoryRequirements2()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDevicePointClippingProperties
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_POINT_CLIPPING_PROPERTIES;
		public void* pNext;
		public VkPointClippingBehavior pointClippingBehavior;

		public VkPhysicalDevicePointClippingProperties()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMemoryDedicatedRequirements
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_MEMORY_DEDICATED_REQUIREMENTS;
		public void* pNext;
		public VkBool32 prefersDedicatedAllocation;
		public VkBool32 requiresDedicatedAllocation;

		public VkMemoryDedicatedRequirements()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMemoryDedicatedAllocateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_MEMORY_DEDICATED_ALLOCATE_INFO;
		public void* pNext;
		public VkImage image;
		public VkBuffer buffer;

		public VkMemoryDedicatedAllocateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageViewUsageCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMAGE_VIEW_USAGE_CREATE_INFO;
		public void* pNext;
		public VkImageUsageFlags usage;

		public VkImageViewUsageCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageViewUsage2CreateInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMAGE_VIEW_USAGE_2_CREATE_INFO_KHR;
		public void* pNext;
		public ulong usage;

		public VkImageViewUsage2CreateInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageViewSlicedCreateInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMAGE_VIEW_SLICED_CREATE_INFO_EXT;
		public void* pNext;
		public uint sliceOffset;
		public uint sliceCount;

		public VkImageViewSlicedCreateInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineTessellationDomainOriginStateCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_TESSELLATION_DOMAIN_ORIGIN_STATE_CREATE_INFO;
		public void* pNext;
		public VkTessellationDomainOrigin domainOrigin;

		public VkPipelineTessellationDomainOriginStateCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSamplerYcbcrConversionInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SAMPLER_YCBCR_CONVERSION_INFO;
		public void* pNext;
		public VkSamplerYcbcrConversion conversion;

		public VkSamplerYcbcrConversionInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSamplerYcbcrConversionCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SAMPLER_YCBCR_CONVERSION_CREATE_INFO;
		public void* pNext;
		public VkFormat format;
		public VkSamplerYcbcrModelConversion ycbcrModel;
		public VkSamplerYcbcrRange ycbcrRange;
		public VkComponentMapping components;
		public VkChromaLocation xChromaOffset;
		public VkChromaLocation yChromaOffset;
		public VkFilter chromaFilter;
		public VkBool32 forceExplicitReconstruction;

		public VkSamplerYcbcrConversionCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBindImagePlaneMemoryInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_BIND_IMAGE_PLANE_MEMORY_INFO;
		public void* pNext;
		public VkImageAspectFlags planeAspect;

		public VkBindImagePlaneMemoryInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImagePlaneMemoryRequirementsInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMAGE_PLANE_MEMORY_REQUIREMENTS_INFO;
		public void* pNext;
		public VkImageAspectFlags planeAspect;

		public VkImagePlaneMemoryRequirementsInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceSamplerYcbcrConversionFeatures
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SAMPLER_YCBCR_CONVERSION_FEATURES;
		public void* pNext;
		public VkBool32 samplerYcbcrConversion;

		public VkPhysicalDeviceSamplerYcbcrConversionFeatures()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSamplerYcbcrConversionImageFormatProperties
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SAMPLER_YCBCR_CONVERSION_IMAGE_FORMAT_PROPERTIES;
		public void* pNext;
		public uint combinedImageSamplerDescriptorCount;

		public VkSamplerYcbcrConversionImageFormatProperties()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkTextureLODGatherFormatPropertiesAMD
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_TEXTURE_LOD_GATHER_FORMAT_PROPERTIES_AMD;
		public void* pNext;
		public VkBool32 supportsTextureGatherLODBiasAMD;

		public VkTextureLODGatherFormatPropertiesAMD()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkConditionalRenderingBeginInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_CONDITIONAL_RENDERING_BEGIN_INFO_EXT;
		public void* pNext;
		public VkBuffer buffer;
		public ulong offset;
		public VkConditionalRenderingFlagsEXT flags;

		public VkConditionalRenderingBeginInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkProtectedSubmitInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PROTECTED_SUBMIT_INFO;
		public void* pNext;
		public VkBool32 protectedSubmit;

		public VkProtectedSubmitInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceProtectedMemoryFeatures
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PROTECTED_MEMORY_FEATURES;
		public void* pNext;
		public VkBool32 protectedMemory;

		public VkPhysicalDeviceProtectedMemoryFeatures()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceProtectedMemoryProperties
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PROTECTED_MEMORY_PROPERTIES;
		public void* pNext;
		public VkBool32 protectedNoFault;

		public VkPhysicalDeviceProtectedMemoryProperties()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDeviceQueueInfo2
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEVICE_QUEUE_INFO_2;
		public void* pNext;
		public VkDeviceQueueCreateFlags flags;
		public uint queueFamilyIndex;
		public uint queueIndex;

		public VkDeviceQueueInfo2()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineCoverageToColorStateCreateInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_COVERAGE_TO_COLOR_STATE_CREATE_INFO_NV;
		public void* pNext;
		public uint flags;
		public VkBool32 coverageToColorEnable;
		public uint coverageToColorLocation;

		public VkPipelineCoverageToColorStateCreateInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceSamplerFilterMinmaxProperties
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SAMPLER_FILTER_MINMAX_PROPERTIES;
		public void* pNext;
		public VkBool32 filterMinmaxSingleComponentFormats;
		public VkBool32 filterMinmaxImageComponentMapping;

		public VkPhysicalDeviceSamplerFilterMinmaxProperties()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSampleLocationEXT
	{
		public float x;
		public float y;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSampleLocationsInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SAMPLE_LOCATIONS_INFO_EXT;
		public void* pNext;
		public VkSampleCountFlags sampleLocationsPerPixel;
		public VkExtent2D sampleLocationGridSize;
		public uint sampleLocationsCount;
		public VkSampleLocationEXT* pSampleLocations;

		public VkSampleLocationsInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAttachmentSampleLocationsEXT
	{
		public uint attachmentIndex;
		public VkSampleLocationsInfoEXT sampleLocationsInfo;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSubpassSampleLocationsEXT
	{
		public uint subpassIndex;
		public VkSampleLocationsInfoEXT sampleLocationsInfo;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkRenderPassSampleLocationsBeginInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_RENDER_PASS_SAMPLE_LOCATIONS_BEGIN_INFO_EXT;
		public void* pNext;
		public uint attachmentInitialSampleLocationsCount;
		public VkAttachmentSampleLocationsEXT* pAttachmentInitialSampleLocations;
		public uint postSubpassSampleLocationsCount;
		public VkSubpassSampleLocationsEXT* pPostSubpassSampleLocations;

		public VkRenderPassSampleLocationsBeginInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineSampleLocationsStateCreateInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_SAMPLE_LOCATIONS_STATE_CREATE_INFO_EXT;
		public void* pNext;
		public VkBool32 sampleLocationsEnable;
		public VkSampleLocationsInfoEXT sampleLocationsInfo;

		public VkPipelineSampleLocationsStateCreateInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceSampleLocationsPropertiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SAMPLE_LOCATIONS_PROPERTIES_EXT;
		public void* pNext;
		public VkSampleCountFlags sampleLocationSampleCounts;
		public VkExtent2D maxSampleLocationGridSize;
		public float sampleLocationCoordinateRange_0;
		public float sampleLocationCoordinateRange_1;
		public uint sampleLocationSubPixelBits;
		public VkBool32 variableSampleLocations;

		public VkPhysicalDeviceSampleLocationsPropertiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMultisamplePropertiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_MULTISAMPLE_PROPERTIES_EXT;
		public void* pNext;
		public VkExtent2D maxSampleLocationGridSize;

		public VkMultisamplePropertiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSamplerReductionModeCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SAMPLER_REDUCTION_MODE_CREATE_INFO;
		public void* pNext;
		public VkSamplerReductionMode reductionMode;

		public VkSamplerReductionModeCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceBlendOperationAdvancedFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_BLEND_OPERATION_ADVANCED_FEATURES_EXT;
		public void* pNext;
		public VkBool32 advancedBlendCoherentOperations;

		public VkPhysicalDeviceBlendOperationAdvancedFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceMultiDrawFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MULTI_DRAW_FEATURES_EXT;
		public void* pNext;
		public VkBool32 multiDraw;

		public VkPhysicalDeviceMultiDrawFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceBlendOperationAdvancedPropertiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_BLEND_OPERATION_ADVANCED_PROPERTIES_EXT;
		public void* pNext;
		public uint advancedBlendMaxColorAttachments;
		public VkBool32 advancedBlendIndependentBlend;
		public VkBool32 advancedBlendNonPremultipliedSrcColor;
		public VkBool32 advancedBlendNonPremultipliedDstColor;
		public VkBool32 advancedBlendCorrelatedOverlap;
		public VkBool32 advancedBlendAllOperations;

		public VkPhysicalDeviceBlendOperationAdvancedPropertiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineColorBlendAdvancedStateCreateInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_COLOR_BLEND_ADVANCED_STATE_CREATE_INFO_EXT;
		public void* pNext;
		public VkBool32 srcPremultiplied;
		public VkBool32 dstPremultiplied;
		public VkBlendOverlapEXT blendOverlap;

		public VkPipelineColorBlendAdvancedStateCreateInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceInlineUniformBlockFeatures
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_INLINE_UNIFORM_BLOCK_FEATURES;
		public void* pNext;
		public VkBool32 inlineUniformBlock;
		public VkBool32 descriptorBindingInlineUniformBlockUpdateAfterBind;

		public VkPhysicalDeviceInlineUniformBlockFeatures()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceInlineUniformBlockProperties
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_INLINE_UNIFORM_BLOCK_PROPERTIES;
		public void* pNext;
		public uint maxInlineUniformBlockSize;
		public uint maxPerStageDescriptorInlineUniformBlocks;
		public uint maxPerStageDescriptorUpdateAfterBindInlineUniformBlocks;
		public uint maxDescriptorSetInlineUniformBlocks;
		public uint maxDescriptorSetUpdateAfterBindInlineUniformBlocks;

		public VkPhysicalDeviceInlineUniformBlockProperties()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkWriteDescriptorSetInlineUniformBlock
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_WRITE_DESCRIPTOR_SET_INLINE_UNIFORM_BLOCK;
		public void* pNext;
		public uint dataSize;
		public void* pData;

		public VkWriteDescriptorSetInlineUniformBlock()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDescriptorPoolInlineUniformBlockCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DESCRIPTOR_POOL_INLINE_UNIFORM_BLOCK_CREATE_INFO;
		public void* pNext;
		public uint maxInlineUniformBlockBindings;

		public VkDescriptorPoolInlineUniformBlockCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineCoverageModulationStateCreateInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_COVERAGE_MODULATION_STATE_CREATE_INFO_NV;
		public void* pNext;
		public uint flags;
		public VkCoverageModulationModeNV coverageModulationMode;
		public VkBool32 coverageModulationTableEnable;
		public uint coverageModulationTableCount;
		public float* pCoverageModulationTable;

		public VkPipelineCoverageModulationStateCreateInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageFormatListCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMAGE_FORMAT_LIST_CREATE_INFO;
		public void* pNext;
		public uint viewFormatCount;
		public VkFormat* pViewFormats;

		public VkImageFormatListCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkValidationCacheCreateInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VALIDATION_CACHE_CREATE_INFO_EXT;
		public void* pNext;
		public uint flags;
		public UIntPtr initialDataSize;
		public void* pInitialData;

		public VkValidationCacheCreateInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkShaderModuleValidationCacheCreateInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SHADER_MODULE_VALIDATION_CACHE_CREATE_INFO_EXT;
		public void* pNext;
		public VkValidationCacheEXT validationCache;

		public VkShaderModuleValidationCacheCreateInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceMaintenance3Properties
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MAINTENANCE_3_PROPERTIES;
		public void* pNext;
		public uint maxPerSetDescriptors;
		public ulong maxMemoryAllocationSize;

		public VkPhysicalDeviceMaintenance3Properties()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceMaintenance4Features
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MAINTENANCE_4_FEATURES;
		public void* pNext;
		public VkBool32 maintenance4;

		public VkPhysicalDeviceMaintenance4Features()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceMaintenance4Properties
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MAINTENANCE_4_PROPERTIES;
		public void* pNext;
		public ulong maxBufferSize;

		public VkPhysicalDeviceMaintenance4Properties()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceMaintenance5Features
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MAINTENANCE_5_FEATURES;
		public void* pNext;
		public VkBool32 maintenance5;

		public VkPhysicalDeviceMaintenance5Features()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceMaintenance5Properties
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MAINTENANCE_5_PROPERTIES;
		public void* pNext;
		public VkBool32 earlyFragmentMultisampleCoverageAfterSampleCounting;
		public VkBool32 earlyFragmentSampleMaskTestBeforeSampleCounting;
		public VkBool32 depthStencilSwizzleOneSupport;
		public VkBool32 polygonModePointSize;
		public VkBool32 nonStrictSinglePixelWideLinesUseParallelogram;
		public VkBool32 nonStrictWideLinesUseParallelogram;

		public VkPhysicalDeviceMaintenance5Properties()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceMaintenance6Features
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MAINTENANCE_6_FEATURES;
		public void* pNext;
		public VkBool32 maintenance6;

		public VkPhysicalDeviceMaintenance6Features()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceMaintenance6Properties
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MAINTENANCE_6_PROPERTIES;
		public void* pNext;
		public VkBool32 blockTexelViewCompatibleMultipleLayers;
		public uint maxCombinedImageSamplerDescriptorCount;
		public VkBool32 fragmentShadingRateClampCombinerInputs;

		public VkPhysicalDeviceMaintenance6Properties()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceMaintenance7FeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MAINTENANCE_7_FEATURES_KHR;
		public void* pNext;
		public VkBool32 maintenance7;

		public VkPhysicalDeviceMaintenance7FeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceMaintenance7PropertiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MAINTENANCE_7_PROPERTIES_KHR;
		public void* pNext;
		public VkBool32 robustFragmentShadingRateAttachmentAccess;
		public VkBool32 separateDepthStencilAttachmentAccess;
		public uint maxDescriptorSetTotalUniformBuffersDynamic;
		public uint maxDescriptorSetTotalStorageBuffersDynamic;
		public uint maxDescriptorSetTotalBuffersDynamic;
		public uint maxDescriptorSetUpdateAfterBindTotalUniformBuffersDynamic;
		public uint maxDescriptorSetUpdateAfterBindTotalStorageBuffersDynamic;
		public uint maxDescriptorSetUpdateAfterBindTotalBuffersDynamic;

		public VkPhysicalDeviceMaintenance7PropertiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceLayeredApiPropertiesListKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_LAYERED_API_PROPERTIES_LIST_KHR;
		public void* pNext;
		public uint layeredApiCount;
		public VkPhysicalDeviceLayeredApiPropertiesKHR* pLayeredApis;

		public VkPhysicalDeviceLayeredApiPropertiesListKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceLayeredApiPropertiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_LAYERED_API_PROPERTIES_KHR;
		public void* pNext;
		public uint vendorID;
		public uint deviceID;
		public VkPhysicalDeviceLayeredApiKHR layeredAPI;
		public fixed byte deviceName[(int)VulkanNative.VK_MAX_PHYSICAL_DEVICE_NAME_SIZE];

		public VkPhysicalDeviceLayeredApiPropertiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceLayeredApiVulkanPropertiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_LAYERED_API_VULKAN_PROPERTIES_KHR;
		public void* pNext;
		public VkPhysicalDeviceProperties2 properties;

		public VkPhysicalDeviceLayeredApiVulkanPropertiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceMaintenance8FeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MAINTENANCE_8_FEATURES_KHR;
		public void* pNext;
		public VkBool32 maintenance8;

		public VkPhysicalDeviceMaintenance8FeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceMaintenance9FeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MAINTENANCE_9_FEATURES_KHR;
		public void* pNext;
		public VkBool32 maintenance9;

		public VkPhysicalDeviceMaintenance9FeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceMaintenance9PropertiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MAINTENANCE_9_PROPERTIES_KHR;
		public void* pNext;
		public VkBool32 image2DViewOf3DSparse;
		public VkDefaultVertexAttributeValueKHR defaultVertexAttributeValue;

		public VkPhysicalDeviceMaintenance9PropertiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceMaintenance11FeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MAINTENANCE_11_FEATURES_KHR;
		public void* pNext;
		public VkBool32 maintenance11;

		public VkPhysicalDeviceMaintenance11FeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceMaintenance10PropertiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MAINTENANCE_10_PROPERTIES_KHR;
		public void* pNext;
		public VkBool32 rgba4OpaqueBlackSwizzled;
		public VkBool32 resolveSrgbFormatAppliesTransferFunction;
		public VkBool32 resolveSrgbFormatSupportsTransferFunctionControl;

		public VkPhysicalDeviceMaintenance10PropertiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceMaintenance10FeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MAINTENANCE_10_FEATURES_KHR;
		public void* pNext;
		public VkBool32 maintenance10;

		public VkPhysicalDeviceMaintenance10FeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceMaintenance12PropertiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MAINTENANCE_12_PROPERTIES_KHR;
		public void* pNext;
		public uint maxInputAttachmentIndex;

		public VkPhysicalDeviceMaintenance12PropertiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceMaintenance12FeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MAINTENANCE_12_FEATURES_KHR;
		public void* pNext;
		public VkBool32 maintenance12;

		public VkPhysicalDeviceMaintenance12FeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkQueueFamilyOwnershipTransferPropertiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_QUEUE_FAMILY_OWNERSHIP_TRANSFER_PROPERTIES_KHR;
		public void* pNext;
		public uint optimalImageTransferToQueueFamilies;

		public VkQueueFamilyOwnershipTransferPropertiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkQueueFamilyOptimalImageTransferGranularityPropertiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_QUEUE_FAMILY_OPTIMAL_IMAGE_TRANSFER_GRANULARITY_PROPERTIES_KHR;
		public void* pNext;
		public VkExtent3D optimalImageTransferGranularity;

		public VkQueueFamilyOptimalImageTransferGranularityPropertiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkRenderingAreaInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_RENDERING_AREA_INFO;
		public void* pNext;
		public uint viewMask;
		public uint colorAttachmentCount;
		public VkFormat* pColorAttachmentFormats;
		public VkFormat depthAttachmentFormat;
		public VkFormat stencilAttachmentFormat;

		public VkRenderingAreaInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDescriptorSetLayoutSupport
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DESCRIPTOR_SET_LAYOUT_SUPPORT;
		public void* pNext;
		public VkBool32 supported;

		public VkDescriptorSetLayoutSupport()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderDrawParametersFeatures
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_DRAW_PARAMETERS_FEATURES;
		public void* pNext;
		public VkBool32 shaderDrawParameters;

		public VkPhysicalDeviceShaderDrawParametersFeatures()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderFloat16Int8Features
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_FLOAT16_INT8_FEATURES;
		public void* pNext;
		public VkBool32 shaderFloat16;
		public VkBool32 shaderInt8;

		public VkPhysicalDeviceShaderFloat16Int8Features()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceFloatControlsProperties
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_FLOAT_CONTROLS_PROPERTIES;
		public void* pNext;
		public VkShaderFloatControlsIndependence denormBehaviorIndependence;
		public VkShaderFloatControlsIndependence roundingModeIndependence;
		public VkBool32 shaderSignedZeroInfNanPreserveFloat16;
		public VkBool32 shaderSignedZeroInfNanPreserveFloat32;
		public VkBool32 shaderSignedZeroInfNanPreserveFloat64;
		public VkBool32 shaderDenormPreserveFloat16;
		public VkBool32 shaderDenormPreserveFloat32;
		public VkBool32 shaderDenormPreserveFloat64;
		public VkBool32 shaderDenormFlushToZeroFloat16;
		public VkBool32 shaderDenormFlushToZeroFloat32;
		public VkBool32 shaderDenormFlushToZeroFloat64;
		public VkBool32 shaderRoundingModeRTEFloat16;
		public VkBool32 shaderRoundingModeRTEFloat32;
		public VkBool32 shaderRoundingModeRTEFloat64;
		public VkBool32 shaderRoundingModeRTZFloat16;
		public VkBool32 shaderRoundingModeRTZFloat32;
		public VkBool32 shaderRoundingModeRTZFloat64;

		public VkPhysicalDeviceFloatControlsProperties()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceHostQueryResetFeatures
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_HOST_QUERY_RESET_FEATURES;
		public void* pNext;
		public VkBool32 hostQueryReset;

		public VkPhysicalDeviceHostQueryResetFeatures()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkNativeBufferUsage2ANDROID
	{
		public ulong consumer;
		public ulong producer;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkNativeBufferANDROID
	{
		public VkStructureType sType;
		public void* pNext;
		public void* handle;
		public int stride;
		public int format;
		public int usage;
		public VkNativeBufferUsage2ANDROID usage2;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSwapchainImageCreateInfoANDROID
	{
		public VkStructureType sType;
		public void* pNext;
		public VkSwapchainImageUsageFlagsANDROID usage;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDevicePresentationPropertiesANDROID
	{
		public VkStructureType sType;
		public void* pNext;
		public VkBool32 sharedImage;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkShaderResourceUsageAMD
	{
		public uint numUsedVgprs;
		public uint numUsedSgprs;
		public uint ldsSizePerLocalWorkGroup;
		public UIntPtr ldsUsageSizeInBytes;
		public UIntPtr scratchMemUsageInBytes;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkShaderStatisticsInfoAMD
	{
		public VkShaderStageFlags shaderStageMask;
		public VkShaderResourceUsageAMD resourceUsage;
		public uint numPhysicalVgprs;
		public uint numPhysicalSgprs;
		public uint numAvailableVgprs;
		public uint numAvailableSgprs;
		public uint computeWorkGroupSize_0;
		public uint computeWorkGroupSize_1;
		public uint computeWorkGroupSize_2;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceElapsedTimerQueryFeaturesQCOM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_ELAPSED_TIMER_QUERY_FEATURES_QCOM;
		public void* pNext;
		public VkBool32 elapsedTimerQuery;

		public VkPhysicalDeviceElapsedTimerQueryFeaturesQCOM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDeviceQueueGlobalPriorityCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEVICE_QUEUE_GLOBAL_PRIORITY_CREATE_INFO;
		public void* pNext;
		public VkQueueGlobalPriority globalPriority;

		public VkDeviceQueueGlobalPriorityCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceGlobalPriorityQueryFeatures
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_GLOBAL_PRIORITY_QUERY_FEATURES;
		public void* pNext;
		public VkBool32 globalPriorityQuery;

		public VkPhysicalDeviceGlobalPriorityQueryFeatures()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkQueueFamilyGlobalPriorityProperties
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_QUEUE_FAMILY_GLOBAL_PRIORITY_PROPERTIES;
		public void* pNext;
		public uint priorityCount;
		public VkQueueGlobalPriority priorities_0;
		public VkQueueGlobalPriority priorities_1;
		public VkQueueGlobalPriority priorities_2;
		public VkQueueGlobalPriority priorities_3;
		public VkQueueGlobalPriority priorities_4;
		public VkQueueGlobalPriority priorities_5;
		public VkQueueGlobalPriority priorities_6;
		public VkQueueGlobalPriority priorities_7;
		public VkQueueGlobalPriority priorities_8;
		public VkQueueGlobalPriority priorities_9;
		public VkQueueGlobalPriority priorities_10;
		public VkQueueGlobalPriority priorities_11;
		public VkQueueGlobalPriority priorities_12;
		public VkQueueGlobalPriority priorities_13;
		public VkQueueGlobalPriority priorities_14;
		public VkQueueGlobalPriority priorities_15;

		public VkQueueFamilyGlobalPriorityProperties()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDebugUtilsObjectNameInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEBUG_UTILS_OBJECT_NAME_INFO_EXT;
		public void* pNext;
		public VkObjectType objectType;
		public ulong objectHandle;
		public byte* pObjectName;

		public VkDebugUtilsObjectNameInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDebugUtilsObjectTagInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEBUG_UTILS_OBJECT_TAG_INFO_EXT;
		public void* pNext;
		public VkObjectType objectType;
		public ulong objectHandle;
		public ulong tagName;
		public UIntPtr tagSize;
		public void* pTag;

		public VkDebugUtilsObjectTagInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDebugUtilsLabelEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEBUG_UTILS_LABEL_EXT;
		public void* pNext;
		public byte* pLabelName;
		public float color_0;
		public float color_1;
		public float color_2;
		public float color_3;

		public VkDebugUtilsLabelEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDebugUtilsMessengerCreateInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEBUG_UTILS_MESSENGER_CREATE_INFO_EXT;
		public void* pNext;
		public uint flags;
		public VkDebugUtilsMessageSeverityFlagsEXT messageSeverity;
		public VkDebugUtilsMessageTypeFlagsEXT messageType;
		public IntPtr pfnUserCallback;
		public void* pUserData;

		public VkDebugUtilsMessengerCreateInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDebugUtilsMessengerCallbackDataEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEBUG_UTILS_MESSENGER_CALLBACK_DATA_EXT;
		public void* pNext;
		public uint flags;
		public byte* pMessageIdName;
		public int messageIdNumber;
		public byte* pMessage;
		public uint queueLabelCount;
		public VkDebugUtilsLabelEXT* pQueueLabels;
		public uint cmdBufLabelCount;
		public VkDebugUtilsLabelEXT* pCmdBufLabels;
		public uint objectCount;
		public VkDebugUtilsObjectNameInfoEXT* pObjects;

		public VkDebugUtilsMessengerCallbackDataEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceDeviceMemoryReportFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DEVICE_MEMORY_REPORT_FEATURES_EXT;
		public void* pNext;
		public VkBool32 deviceMemoryReport;

		public VkPhysicalDeviceDeviceMemoryReportFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDeviceDeviceMemoryReportCreateInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEVICE_DEVICE_MEMORY_REPORT_CREATE_INFO_EXT;
		public void* pNext;
		public uint flags;
		public IntPtr pfnUserCallback;
		public void* pUserData;

		public VkDeviceDeviceMemoryReportCreateInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDeviceMemoryReportCallbackDataEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEVICE_MEMORY_REPORT_CALLBACK_DATA_EXT;
		public void* pNext;
		public uint flags;
		public VkDeviceMemoryReportEventTypeEXT type;
		public ulong memoryObjectId;
		public ulong size;
		public VkObjectType objectType;
		public ulong objectHandle;
		public uint heapIndex;

		public VkDeviceMemoryReportCallbackDataEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImportMemoryHostPointerInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMPORT_MEMORY_HOST_POINTER_INFO_EXT;
		public void* pNext;
		public VkExternalMemoryHandleTypeFlags handleType;
		public void* pHostPointer;

		public VkImportMemoryHostPointerInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMemoryHostPointerPropertiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_MEMORY_HOST_POINTER_PROPERTIES_EXT;
		public void* pNext;
		public uint memoryTypeBits;

		public VkMemoryHostPointerPropertiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceExternalMemoryHostPropertiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_EXTERNAL_MEMORY_HOST_PROPERTIES_EXT;
		public void* pNext;
		public ulong minImportedHostPointerAlignment;

		public VkPhysicalDeviceExternalMemoryHostPropertiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceConservativeRasterizationPropertiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_CONSERVATIVE_RASTERIZATION_PROPERTIES_EXT;
		public void* pNext;
		public float primitiveOverestimationSize;
		public float maxExtraPrimitiveOverestimationSize;
		public float extraPrimitiveOverestimationSizeGranularity;
		public VkBool32 primitiveUnderestimation;
		public VkBool32 conservativePointAndLineRasterization;
		public VkBool32 degenerateTrianglesRasterized;
		public VkBool32 degenerateLinesRasterized;
		public VkBool32 fullyCoveredFragmentShaderInputVariable;
		public VkBool32 conservativeRasterizationPostDepthCoverage;

		public VkPhysicalDeviceConservativeRasterizationPropertiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCalibratedTimestampInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_CALIBRATED_TIMESTAMP_INFO_KHR;
		public void* pNext;
		public VkTimeDomainKHR timeDomain;

		public VkCalibratedTimestampInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderCorePropertiesAMD
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_CORE_PROPERTIES_AMD;
		public void* pNext;
		public uint shaderEngineCount;
		public uint shaderArraysPerEngineCount;
		public uint computeUnitsPerShaderArray;
		public uint simdPerComputeUnit;
		public uint wavefrontsPerSimd;
		public uint wavefrontSize;
		public uint sgprsPerSimd;
		public uint minSgprAllocation;
		public uint maxSgprAllocation;
		public uint sgprAllocationGranularity;
		public uint vgprsPerSimd;
		public uint minVgprAllocation;
		public uint maxVgprAllocation;
		public uint vgprAllocationGranularity;

		public VkPhysicalDeviceShaderCorePropertiesAMD()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderCoreProperties2AMD
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_CORE_PROPERTIES_2_AMD;
		public void* pNext;
		public VkShaderCorePropertiesFlagsAMD shaderCoreFeatures;
		public uint activeComputeUnitCount;

		public VkPhysicalDeviceShaderCoreProperties2AMD()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineRasterizationConservativeStateCreateInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_RASTERIZATION_CONSERVATIVE_STATE_CREATE_INFO_EXT;
		public void* pNext;
		public uint flags;
		public VkConservativeRasterizationModeEXT conservativeRasterizationMode;
		public float extraPrimitiveOverestimationSize;

		public VkPipelineRasterizationConservativeStateCreateInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceDescriptorIndexingFeatures
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DESCRIPTOR_INDEXING_FEATURES;
		public void* pNext;
		public VkBool32 shaderInputAttachmentArrayDynamicIndexing;
		public VkBool32 shaderUniformTexelBufferArrayDynamicIndexing;
		public VkBool32 shaderStorageTexelBufferArrayDynamicIndexing;
		public VkBool32 shaderUniformBufferArrayNonUniformIndexing;
		public VkBool32 shaderSampledImageArrayNonUniformIndexing;
		public VkBool32 shaderStorageBufferArrayNonUniformIndexing;
		public VkBool32 shaderStorageImageArrayNonUniformIndexing;
		public VkBool32 shaderInputAttachmentArrayNonUniformIndexing;
		public VkBool32 shaderUniformTexelBufferArrayNonUniformIndexing;
		public VkBool32 shaderStorageTexelBufferArrayNonUniformIndexing;
		public VkBool32 descriptorBindingUniformBufferUpdateAfterBind;
		public VkBool32 descriptorBindingSampledImageUpdateAfterBind;
		public VkBool32 descriptorBindingStorageImageUpdateAfterBind;
		public VkBool32 descriptorBindingStorageBufferUpdateAfterBind;
		public VkBool32 descriptorBindingUniformTexelBufferUpdateAfterBind;
		public VkBool32 descriptorBindingStorageTexelBufferUpdateAfterBind;
		public VkBool32 descriptorBindingUpdateUnusedWhilePending;
		public VkBool32 descriptorBindingPartiallyBound;
		public VkBool32 descriptorBindingVariableDescriptorCount;
		public VkBool32 runtimeDescriptorArray;

		public VkPhysicalDeviceDescriptorIndexingFeatures()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceDescriptorIndexingProperties
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DESCRIPTOR_INDEXING_PROPERTIES;
		public void* pNext;
		public uint maxUpdateAfterBindDescriptorsInAllPools;
		public VkBool32 shaderUniformBufferArrayNonUniformIndexingNative;
		public VkBool32 shaderSampledImageArrayNonUniformIndexingNative;
		public VkBool32 shaderStorageBufferArrayNonUniformIndexingNative;
		public VkBool32 shaderStorageImageArrayNonUniformIndexingNative;
		public VkBool32 shaderInputAttachmentArrayNonUniformIndexingNative;
		public VkBool32 robustBufferAccessUpdateAfterBind;
		public VkBool32 quadDivergentImplicitLod;
		public uint maxPerStageDescriptorUpdateAfterBindSamplers;
		public uint maxPerStageDescriptorUpdateAfterBindUniformBuffers;
		public uint maxPerStageDescriptorUpdateAfterBindStorageBuffers;
		public uint maxPerStageDescriptorUpdateAfterBindSampledImages;
		public uint maxPerStageDescriptorUpdateAfterBindStorageImages;
		public uint maxPerStageDescriptorUpdateAfterBindInputAttachments;
		public uint maxPerStageUpdateAfterBindResources;
		public uint maxDescriptorSetUpdateAfterBindSamplers;
		public uint maxDescriptorSetUpdateAfterBindUniformBuffers;
		public uint maxDescriptorSetUpdateAfterBindUniformBuffersDynamic;
		public uint maxDescriptorSetUpdateAfterBindStorageBuffers;
		public uint maxDescriptorSetUpdateAfterBindStorageBuffersDynamic;
		public uint maxDescriptorSetUpdateAfterBindSampledImages;
		public uint maxDescriptorSetUpdateAfterBindStorageImages;
		public uint maxDescriptorSetUpdateAfterBindInputAttachments;

		public VkPhysicalDeviceDescriptorIndexingProperties()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDescriptorSetLayoutBindingFlagsCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DESCRIPTOR_SET_LAYOUT_BINDING_FLAGS_CREATE_INFO;
		public void* pNext;
		public uint bindingCount;
		public VkDescriptorBindingFlags* pBindingFlags;

		public VkDescriptorSetLayoutBindingFlagsCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDescriptorSetVariableDescriptorCountAllocateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DESCRIPTOR_SET_VARIABLE_DESCRIPTOR_COUNT_ALLOCATE_INFO;
		public void* pNext;
		public uint descriptorSetCount;
		public uint* pDescriptorCounts;

		public VkDescriptorSetVariableDescriptorCountAllocateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDescriptorSetVariableDescriptorCountLayoutSupport
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DESCRIPTOR_SET_VARIABLE_DESCRIPTOR_COUNT_LAYOUT_SUPPORT;
		public void* pNext;
		public uint maxVariableDescriptorCount;

		public VkDescriptorSetVariableDescriptorCountLayoutSupport()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAttachmentDescription2
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_ATTACHMENT_DESCRIPTION_2;
		public void* pNext;
		public VkAttachmentDescriptionFlags flags;
		public VkFormat format;
		public VkSampleCountFlags samples;
		public VkAttachmentLoadOp loadOp;
		public VkAttachmentStoreOp storeOp;
		public VkAttachmentLoadOp stencilLoadOp;
		public VkAttachmentStoreOp stencilStoreOp;
		public VkImageLayout initialLayout;
		public VkImageLayout finalLayout;

		public VkAttachmentDescription2()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAttachmentReference2
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_ATTACHMENT_REFERENCE_2;
		public void* pNext;
		public uint attachment;
		public VkImageLayout layout;
		public VkImageAspectFlags aspectMask;

		public VkAttachmentReference2()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSubpassDescription2
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SUBPASS_DESCRIPTION_2;
		public void* pNext;
		public VkSubpassDescriptionFlags flags;
		public VkPipelineBindPoint pipelineBindPoint;
		public uint viewMask;
		public uint inputAttachmentCount;
		public VkAttachmentReference2* pInputAttachments;
		public uint colorAttachmentCount;
		public VkAttachmentReference2* pColorAttachments;
		public VkAttachmentReference2* pResolveAttachments;
		public VkAttachmentReference2* pDepthStencilAttachment;
		public uint preserveAttachmentCount;
		public uint* pPreserveAttachments;

		public VkSubpassDescription2()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSubpassDependency2
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SUBPASS_DEPENDENCY_2;
		public void* pNext;
		public uint srcSubpass;
		public uint dstSubpass;
		public VkPipelineStageFlags srcStageMask;
		public VkPipelineStageFlags dstStageMask;
		public VkAccessFlags srcAccessMask;
		public VkAccessFlags dstAccessMask;
		public VkDependencyFlags dependencyFlags;
		public int viewOffset;

		public VkSubpassDependency2()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkRenderPassCreateInfo2
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_RENDER_PASS_CREATE_INFO_2;
		public void* pNext;
		public VkRenderPassCreateFlags flags;
		public uint attachmentCount;
		public VkAttachmentDescription2* pAttachments;
		public uint subpassCount;
		public VkSubpassDescription2* pSubpasses;
		public uint dependencyCount;
		public VkSubpassDependency2* pDependencies;
		public uint correlatedViewMaskCount;
		public uint* pCorrelatedViewMasks;

		public VkRenderPassCreateInfo2()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSubpassBeginInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SUBPASS_BEGIN_INFO;
		public void* pNext;
		public VkSubpassContents contents;

		public VkSubpassBeginInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSubpassEndInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SUBPASS_END_INFO;
		public void* pNext;

		public VkSubpassEndInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceTimelineSemaphoreFeatures
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_TIMELINE_SEMAPHORE_FEATURES;
		public void* pNext;
		public VkBool32 timelineSemaphore;

		public VkPhysicalDeviceTimelineSemaphoreFeatures()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceTimelineSemaphoreProperties
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_TIMELINE_SEMAPHORE_PROPERTIES;
		public void* pNext;
		public ulong maxTimelineSemaphoreValueDifference;

		public VkPhysicalDeviceTimelineSemaphoreProperties()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSemaphoreTypeCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SEMAPHORE_TYPE_CREATE_INFO;
		public void* pNext;
		public VkSemaphoreType semaphoreType;
		public ulong initialValue;

		public VkSemaphoreTypeCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkTimelineSemaphoreSubmitInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_TIMELINE_SEMAPHORE_SUBMIT_INFO;
		public void* pNext;
		public uint waitSemaphoreValueCount;
		public ulong* pWaitSemaphoreValues;
		public uint signalSemaphoreValueCount;
		public ulong* pSignalSemaphoreValues;

		public VkTimelineSemaphoreSubmitInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSemaphoreWaitInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SEMAPHORE_WAIT_INFO;
		public void* pNext;
		public VkSemaphoreWaitFlags flags;
		public uint semaphoreCount;
		public VkSemaphore* pSemaphores;
		public ulong* pValues;

		public VkSemaphoreWaitInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSemaphoreSignalInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SEMAPHORE_SIGNAL_INFO;
		public void* pNext;
		public VkSemaphore semaphore;
		public ulong value;

		public VkSemaphoreSignalInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVertexInputBindingDivisorDescription
	{
		public uint binding;
		public uint divisor;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineVertexInputDivisorStateCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_VERTEX_INPUT_DIVISOR_STATE_CREATE_INFO;
		public void* pNext;
		public uint vertexBindingDivisorCount;
		public VkVertexInputBindingDivisorDescription* pVertexBindingDivisors;

		public VkPipelineVertexInputDivisorStateCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceVertexAttributeDivisorPropertiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VERTEX_ATTRIBUTE_DIVISOR_PROPERTIES_EXT;
		public void* pNext;
		public uint maxVertexAttribDivisor;

		public VkPhysicalDeviceVertexAttributeDivisorPropertiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceVertexAttributeDivisorProperties
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VERTEX_ATTRIBUTE_DIVISOR_PROPERTIES;
		public void* pNext;
		public uint maxVertexAttribDivisor;
		public VkBool32 supportsNonZeroFirstInstance;

		public VkPhysicalDeviceVertexAttributeDivisorProperties()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDevicePCIBusInfoPropertiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PCI_BUS_INFO_PROPERTIES_EXT;
		public void* pNext;
		public uint pciDomain;
		public uint pciBus;
		public uint pciDevice;
		public uint pciFunction;

		public VkPhysicalDevicePCIBusInfoPropertiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImportAndroidHardwareBufferInfoANDROID
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMPORT_ANDROID_HARDWARE_BUFFER_INFO_ANDROID;
		public void* pNext;
		public IntPtr buffer;

		public VkImportAndroidHardwareBufferInfoANDROID()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAndroidHardwareBufferUsageANDROID
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_ANDROID_HARDWARE_BUFFER_USAGE_ANDROID;
		public void* pNext;
		public ulong androidHardwareBufferUsage;

		public VkAndroidHardwareBufferUsageANDROID()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAndroidHardwareBufferPropertiesANDROID
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_ANDROID_HARDWARE_BUFFER_PROPERTIES_ANDROID;
		public void* pNext;
		public ulong allocationSize;
		public uint memoryTypeBits;

		public VkAndroidHardwareBufferPropertiesANDROID()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMemoryGetAndroidHardwareBufferInfoANDROID
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_MEMORY_GET_ANDROID_HARDWARE_BUFFER_INFO_ANDROID;
		public void* pNext;
		public VkDeviceMemory memory;

		public VkMemoryGetAndroidHardwareBufferInfoANDROID()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAndroidHardwareBufferFormatPropertiesANDROID
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_ANDROID_HARDWARE_BUFFER_FORMAT_PROPERTIES_ANDROID;
		public void* pNext;
		public VkFormat format;
		public ulong externalFormat;
		public VkFormatFeatureFlags formatFeatures;
		public VkComponentMapping samplerYcbcrConversionComponents;
		public VkSamplerYcbcrModelConversion suggestedYcbcrModel;
		public VkSamplerYcbcrRange suggestedYcbcrRange;
		public VkChromaLocation suggestedXChromaOffset;
		public VkChromaLocation suggestedYChromaOffset;

		public VkAndroidHardwareBufferFormatPropertiesANDROID()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCommandBufferInheritanceConditionalRenderingInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_COMMAND_BUFFER_INHERITANCE_CONDITIONAL_RENDERING_INFO_EXT;
		public void* pNext;
		public VkBool32 conditionalRenderingEnable;

		public VkCommandBufferInheritanceConditionalRenderingInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkExternalFormatANDROID
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_EXTERNAL_FORMAT_ANDROID;
		public void* pNext;
		public ulong externalFormat;

		public VkExternalFormatANDROID()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDevice8BitStorageFeatures
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_8BIT_STORAGE_FEATURES;
		public void* pNext;
		public VkBool32 storageBuffer8BitAccess;
		public VkBool32 uniformAndStorageBuffer8BitAccess;
		public VkBool32 storagePushConstant8;

		public VkPhysicalDevice8BitStorageFeatures()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceConditionalRenderingFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_CONDITIONAL_RENDERING_FEATURES_EXT;
		public void* pNext;
		public VkBool32 conditionalRendering;
		public VkBool32 inheritedConditionalRendering;

		public VkPhysicalDeviceConditionalRenderingFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceVulkanMemoryModelFeatures
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VULKAN_MEMORY_MODEL_FEATURES;
		public void* pNext;
		public VkBool32 vulkanMemoryModel;
		public VkBool32 vulkanMemoryModelDeviceScope;
		public VkBool32 vulkanMemoryModelAvailabilityVisibilityChains;

		public VkPhysicalDeviceVulkanMemoryModelFeatures()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderAtomicInt64Features
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_ATOMIC_INT64_FEATURES;
		public void* pNext;
		public VkBool32 shaderBufferInt64Atomics;
		public VkBool32 shaderSharedInt64Atomics;

		public VkPhysicalDeviceShaderAtomicInt64Features()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderAtomicFloatFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_ATOMIC_FLOAT_FEATURES_EXT;
		public void* pNext;
		public VkBool32 shaderBufferFloat32Atomics;
		public VkBool32 shaderBufferFloat32AtomicAdd;
		public VkBool32 shaderBufferFloat64Atomics;
		public VkBool32 shaderBufferFloat64AtomicAdd;
		public VkBool32 shaderSharedFloat32Atomics;
		public VkBool32 shaderSharedFloat32AtomicAdd;
		public VkBool32 shaderSharedFloat64Atomics;
		public VkBool32 shaderSharedFloat64AtomicAdd;
		public VkBool32 shaderImageFloat32Atomics;
		public VkBool32 shaderImageFloat32AtomicAdd;
		public VkBool32 sparseImageFloat32Atomics;
		public VkBool32 sparseImageFloat32AtomicAdd;

		public VkPhysicalDeviceShaderAtomicFloatFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderAtomicFloat2FeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_ATOMIC_FLOAT_2_FEATURES_EXT;
		public void* pNext;
		public VkBool32 shaderBufferFloat16Atomics;
		public VkBool32 shaderBufferFloat16AtomicAdd;
		public VkBool32 shaderBufferFloat16AtomicMinMax;
		public VkBool32 shaderBufferFloat32AtomicMinMax;
		public VkBool32 shaderBufferFloat64AtomicMinMax;
		public VkBool32 shaderSharedFloat16Atomics;
		public VkBool32 shaderSharedFloat16AtomicAdd;
		public VkBool32 shaderSharedFloat16AtomicMinMax;
		public VkBool32 shaderSharedFloat32AtomicMinMax;
		public VkBool32 shaderSharedFloat64AtomicMinMax;
		public VkBool32 shaderImageFloat32AtomicMinMax;
		public VkBool32 sparseImageFloat32AtomicMinMax;

		public VkPhysicalDeviceShaderAtomicFloat2FeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceVertexAttributeDivisorFeatures
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VERTEX_ATTRIBUTE_DIVISOR_FEATURES;
		public void* pNext;
		public VkBool32 vertexAttributeInstanceRateDivisor;
		public VkBool32 vertexAttributeInstanceRateZeroDivisor;

		public VkPhysicalDeviceVertexAttributeDivisorFeatures()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkQueueFamilyCheckpointPropertiesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_QUEUE_FAMILY_CHECKPOINT_PROPERTIES_NV;
		public void* pNext;
		public VkPipelineStageFlags checkpointExecutionStageMask;

		public VkQueueFamilyCheckpointPropertiesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCheckpointDataNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_CHECKPOINT_DATA_NV;
		public void* pNext;
		public VkPipelineStageFlags stage;
		public void* pCheckpointMarker;

		public VkCheckpointDataNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceDepthStencilResolveProperties
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DEPTH_STENCIL_RESOLVE_PROPERTIES;
		public void* pNext;
		public VkResolveModeFlags supportedDepthResolveModes;
		public VkResolveModeFlags supportedStencilResolveModes;
		public VkBool32 independentResolveNone;
		public VkBool32 independentResolve;

		public VkPhysicalDeviceDepthStencilResolveProperties()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSubpassDescriptionDepthStencilResolve
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SUBPASS_DESCRIPTION_DEPTH_STENCIL_RESOLVE;
		public void* pNext;
		public VkResolveModeFlags depthResolveMode;
		public VkResolveModeFlags stencilResolveMode;
		public VkAttachmentReference2* pDepthStencilResolveAttachment;

		public VkSubpassDescriptionDepthStencilResolve()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageViewASTCDecodeModeEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMAGE_VIEW_ASTC_DECODE_MODE_EXT;
		public void* pNext;
		public VkFormat decodeMode;

		public VkImageViewASTCDecodeModeEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceASTCDecodeFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_ASTC_DECODE_FEATURES_EXT;
		public void* pNext;
		public VkBool32 decodeModeSharedExponent;

		public VkPhysicalDeviceASTCDecodeFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceTransformFeedbackFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_TRANSFORM_FEEDBACK_FEATURES_EXT;
		public void* pNext;
		public VkBool32 transformFeedback;
		public VkBool32 geometryStreams;

		public VkPhysicalDeviceTransformFeedbackFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceTransformFeedbackPropertiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_TRANSFORM_FEEDBACK_PROPERTIES_EXT;
		public void* pNext;
		public uint maxTransformFeedbackStreams;
		public uint maxTransformFeedbackBuffers;
		public ulong maxTransformFeedbackBufferSize;
		public uint maxTransformFeedbackStreamDataSize;
		public uint maxTransformFeedbackBufferDataSize;
		public uint maxTransformFeedbackBufferDataStride;
		public VkBool32 transformFeedbackQueries;
		public VkBool32 transformFeedbackStreamsLinesTriangles;
		public VkBool32 transformFeedbackRasterizationStreamSelect;
		public VkBool32 transformFeedbackDraw;

		public VkPhysicalDeviceTransformFeedbackPropertiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineRasterizationStateStreamCreateInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_RASTERIZATION_STATE_STREAM_CREATE_INFO_EXT;
		public void* pNext;
		public uint flags;
		public uint rasterizationStream;

		public VkPipelineRasterizationStateStreamCreateInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceRepresentativeFragmentTestFeaturesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_REPRESENTATIVE_FRAGMENT_TEST_FEATURES_NV;
		public void* pNext;
		public VkBool32 representativeFragmentTest;

		public VkPhysicalDeviceRepresentativeFragmentTestFeaturesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineRepresentativeFragmentTestStateCreateInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_REPRESENTATIVE_FRAGMENT_TEST_STATE_CREATE_INFO_NV;
		public void* pNext;
		public VkBool32 representativeFragmentTestEnable;

		public VkPipelineRepresentativeFragmentTestStateCreateInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceExclusiveScissorFeaturesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_EXCLUSIVE_SCISSOR_FEATURES_NV;
		public void* pNext;
		public VkBool32 exclusiveScissor;

		public VkPhysicalDeviceExclusiveScissorFeaturesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineViewportExclusiveScissorStateCreateInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_VIEWPORT_EXCLUSIVE_SCISSOR_STATE_CREATE_INFO_NV;
		public void* pNext;
		public uint exclusiveScissorCount;
		public VkRect2D* pExclusiveScissors;

		public VkPipelineViewportExclusiveScissorStateCreateInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceCornerSampledImageFeaturesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_CORNER_SAMPLED_IMAGE_FEATURES_NV;
		public void* pNext;
		public VkBool32 cornerSampledImage;

		public VkPhysicalDeviceCornerSampledImageFeaturesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceComputeShaderDerivativesFeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_COMPUTE_SHADER_DERIVATIVES_FEATURES_KHR;
		public void* pNext;
		public VkBool32 computeDerivativeGroupQuads;
		public VkBool32 computeDerivativeGroupLinear;

		public VkPhysicalDeviceComputeShaderDerivativesFeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceComputeShaderDerivativesPropertiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_COMPUTE_SHADER_DERIVATIVES_PROPERTIES_KHR;
		public void* pNext;
		public VkBool32 meshAndTaskShaderDerivatives;

		public VkPhysicalDeviceComputeShaderDerivativesPropertiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderImageFootprintFeaturesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_IMAGE_FOOTPRINT_FEATURES_NV;
		public void* pNext;
		public VkBool32 imageFootprint;

		public VkPhysicalDeviceShaderImageFootprintFeaturesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceDedicatedAllocationImageAliasingFeaturesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DEDICATED_ALLOCATION_IMAGE_ALIASING_FEATURES_NV;
		public void* pNext;
		public VkBool32 dedicatedAllocationImageAliasing;

		public VkPhysicalDeviceDedicatedAllocationImageAliasingFeaturesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceCopyMemoryIndirectFeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_COPY_MEMORY_INDIRECT_FEATURES_KHR;
		public void* pNext;
		public VkBool32 indirectMemoryCopy;
		public VkBool32 indirectMemoryToImageCopy;

		public VkPhysicalDeviceCopyMemoryIndirectFeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceCopyMemoryIndirectFeaturesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_COPY_MEMORY_INDIRECT_FEATURES_NV;
		public void* pNext;
		public VkBool32 indirectCopy;

		public VkPhysicalDeviceCopyMemoryIndirectFeaturesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceCopyMemoryIndirectPropertiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_COPY_MEMORY_INDIRECT_PROPERTIES_KHR;
		public void* pNext;
		public VkQueueFlags supportedQueues;

		public VkPhysicalDeviceCopyMemoryIndirectPropertiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceMemoryDecompressionFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MEMORY_DECOMPRESSION_FEATURES_EXT;
		public void* pNext;
		public VkBool32 memoryDecompression;

		public VkPhysicalDeviceMemoryDecompressionFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceMemoryDecompressionPropertiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MEMORY_DECOMPRESSION_PROPERTIES_EXT;
		public void* pNext;
		public ulong decompressionMethods;
		public ulong maxDecompressionIndirectCount;

		public VkPhysicalDeviceMemoryDecompressionPropertiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkShadingRatePaletteNV
	{
		public uint shadingRatePaletteEntryCount;
		public VkShadingRatePaletteEntryNV* pShadingRatePaletteEntries;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineViewportShadingRateImageStateCreateInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_VIEWPORT_SHADING_RATE_IMAGE_STATE_CREATE_INFO_NV;
		public void* pNext;
		public VkBool32 shadingRateImageEnable;
		public uint viewportCount;
		public VkShadingRatePaletteNV* pShadingRatePalettes;

		public VkPipelineViewportShadingRateImageStateCreateInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShadingRateImageFeaturesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADING_RATE_IMAGE_FEATURES_NV;
		public void* pNext;
		public VkBool32 shadingRateImage;
		public VkBool32 shadingRateCoarseSampleOrder;

		public VkPhysicalDeviceShadingRateImageFeaturesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShadingRateImagePropertiesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADING_RATE_IMAGE_PROPERTIES_NV;
		public void* pNext;
		public VkExtent2D shadingRateTexelSize;
		public uint shadingRatePaletteSize;
		public uint shadingRateMaxCoarseSamples;

		public VkPhysicalDeviceShadingRateImagePropertiesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceInvocationMaskFeaturesHUAWEI
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_INVOCATION_MASK_FEATURES_HUAWEI;
		public void* pNext;
		public VkBool32 invocationMask;

		public VkPhysicalDeviceInvocationMaskFeaturesHUAWEI()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCoarseSampleLocationNV
	{
		public uint pixelX;
		public uint pixelY;
		public uint sample;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCoarseSampleOrderCustomNV
	{
		public VkShadingRatePaletteEntryNV shadingRate;
		public uint sampleCount;
		public uint sampleLocationCount;
		public VkCoarseSampleLocationNV* pSampleLocations;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineViewportCoarseSampleOrderStateCreateInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_VIEWPORT_COARSE_SAMPLE_ORDER_STATE_CREATE_INFO_NV;
		public void* pNext;
		public VkCoarseSampleOrderTypeNV sampleOrderType;
		public uint customSampleOrderCount;
		public VkCoarseSampleOrderCustomNV* pCustomSampleOrders;

		public VkPipelineViewportCoarseSampleOrderStateCreateInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceMeshShaderFeaturesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MESH_SHADER_FEATURES_NV;
		public void* pNext;
		public VkBool32 taskShader;
		public VkBool32 meshShader;

		public VkPhysicalDeviceMeshShaderFeaturesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceMeshShaderPropertiesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MESH_SHADER_PROPERTIES_NV;
		public void* pNext;
		public uint maxDrawMeshTasksCount;
		public uint maxTaskWorkGroupInvocations;
		public uint maxTaskWorkGroupSize_0;
		public uint maxTaskWorkGroupSize_1;
		public uint maxTaskWorkGroupSize_2;
		public uint maxTaskTotalMemorySize;
		public uint maxTaskOutputCount;
		public uint maxMeshWorkGroupInvocations;
		public uint maxMeshWorkGroupSize_0;
		public uint maxMeshWorkGroupSize_1;
		public uint maxMeshWorkGroupSize_2;
		public uint maxMeshTotalMemorySize;
		public uint maxMeshOutputVertices;
		public uint maxMeshOutputPrimitives;
		public uint maxMeshMultiviewViewCount;
		public uint meshOutputPerVertexGranularity;
		public uint meshOutputPerPrimitiveGranularity;

		public VkPhysicalDeviceMeshShaderPropertiesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDrawMeshTasksIndirectCommandNV
	{
		public uint taskCount;
		public uint firstTask;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceMeshShaderFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MESH_SHADER_FEATURES_EXT;
		public void* pNext;
		public VkBool32 taskShader;
		public VkBool32 meshShader;
		public VkBool32 multiviewMeshShader;
		public VkBool32 primitiveFragmentShadingRateMeshShader;
		public VkBool32 meshShaderQueries;

		public VkPhysicalDeviceMeshShaderFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceMeshShaderPropertiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MESH_SHADER_PROPERTIES_EXT;
		public void* pNext;
		public uint maxTaskWorkGroupTotalCount;
		public uint maxTaskWorkGroupCount_0;
		public uint maxTaskWorkGroupCount_1;
		public uint maxTaskWorkGroupCount_2;
		public uint maxTaskWorkGroupInvocations;
		public uint maxTaskWorkGroupSize_0;
		public uint maxTaskWorkGroupSize_1;
		public uint maxTaskWorkGroupSize_2;
		public uint maxTaskPayloadSize;
		public uint maxTaskSharedMemorySize;
		public uint maxTaskPayloadAndSharedMemorySize;
		public uint maxMeshWorkGroupTotalCount;
		public uint maxMeshWorkGroupCount_0;
		public uint maxMeshWorkGroupCount_1;
		public uint maxMeshWorkGroupCount_2;
		public uint maxMeshWorkGroupInvocations;
		public uint maxMeshWorkGroupSize_0;
		public uint maxMeshWorkGroupSize_1;
		public uint maxMeshWorkGroupSize_2;
		public uint maxMeshSharedMemorySize;
		public uint maxMeshPayloadAndSharedMemorySize;
		public uint maxMeshOutputMemorySize;
		public uint maxMeshPayloadAndOutputMemorySize;
		public uint maxMeshOutputComponents;
		public uint maxMeshOutputVertices;
		public uint maxMeshOutputPrimitives;
		public uint maxMeshOutputLayers;
		public uint maxMeshMultiviewViewCount;
		public uint meshOutputPerVertexGranularity;
		public uint meshOutputPerPrimitiveGranularity;
		public uint maxPreferredTaskWorkGroupInvocations;
		public uint maxPreferredMeshWorkGroupInvocations;
		public VkBool32 prefersLocalInvocationVertexOutput;
		public VkBool32 prefersLocalInvocationPrimitiveOutput;
		public VkBool32 prefersCompactVertexOutput;
		public VkBool32 prefersCompactPrimitiveOutput;

		public VkPhysicalDeviceMeshShaderPropertiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDrawMeshTasksIndirectCommandEXT
	{
		public uint groupCountX;
		public uint groupCountY;
		public uint groupCountZ;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkRayTracingShaderGroupCreateInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_RAY_TRACING_SHADER_GROUP_CREATE_INFO_NV;
		public void* pNext;
		public VkRayTracingShaderGroupTypeKHR type;
		public uint generalShader;
		public uint closestHitShader;
		public uint anyHitShader;
		public uint intersectionShader;

		public VkRayTracingShaderGroupCreateInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkRayTracingShaderGroupCreateInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_RAY_TRACING_SHADER_GROUP_CREATE_INFO_KHR;
		public void* pNext;
		public VkRayTracingShaderGroupTypeKHR type;
		public uint generalShader;
		public uint closestHitShader;
		public uint anyHitShader;
		public uint intersectionShader;
		public void* pShaderGroupCaptureReplayHandle;

		public VkRayTracingShaderGroupCreateInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkRayTracingPipelineCreateInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_RAY_TRACING_PIPELINE_CREATE_INFO_NV;
		public void* pNext;
		public VkPipelineCreateFlags flags;
		public uint stageCount;
		public VkPipelineShaderStageCreateInfo* pStages;
		public uint groupCount;
		public VkRayTracingShaderGroupCreateInfoNV* pGroups;
		public uint maxRecursionDepth;
		public VkPipelineLayout layout;
		public VkPipeline basePipelineHandle;
		public int basePipelineIndex;

		public VkRayTracingPipelineCreateInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkRayTracingPipelineCreateInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_RAY_TRACING_PIPELINE_CREATE_INFO_KHR;
		public void* pNext;
		public VkPipelineCreateFlags flags;
		public uint stageCount;
		public VkPipelineShaderStageCreateInfo* pStages;
		public uint groupCount;
		public VkRayTracingShaderGroupCreateInfoKHR* pGroups;
		public uint maxPipelineRayRecursionDepth;
		public VkPipelineLibraryCreateInfoKHR* pLibraryInfo;
		public VkRayTracingPipelineInterfaceCreateInfoKHR* pLibraryInterface;
		public VkPipelineDynamicStateCreateInfo* pDynamicState;
		public VkPipelineLayout layout;
		public VkPipeline basePipelineHandle;
		public int basePipelineIndex;

		public VkRayTracingPipelineCreateInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkGeometryTrianglesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_GEOMETRY_TRIANGLES_NV;
		public void* pNext;
		public VkBuffer vertexData;
		public ulong vertexOffset;
		public uint vertexCount;
		public ulong vertexStride;
		public VkFormat vertexFormat;
		public VkBuffer indexData;
		public ulong indexOffset;
		public uint indexCount;
		public VkIndexType indexType;
		public VkBuffer transformData;
		public ulong transformOffset;

		public VkGeometryTrianglesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkGeometryAABBNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_GEOMETRY_AABB_NV;
		public void* pNext;
		public VkBuffer aabbData;
		public uint numAABBs;
		public uint stride;
		public ulong offset;

		public VkGeometryAABBNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkGeometryDataNV
	{
		public VkGeometryTrianglesNV triangles;
		public VkGeometryAABBNV aabbs;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkGeometryNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_GEOMETRY_NV;
		public void* pNext;
		public VkGeometryTypeKHR geometryType;
		public VkGeometryDataNV geometry;
		public VkGeometryFlagsKHR flags;

		public VkGeometryNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAccelerationStructureInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_ACCELERATION_STRUCTURE_INFO_NV;
		public void* pNext;
		public VkAccelerationStructureTypeKHR type;
		public VkBuildAccelerationStructureFlagsKHR flags;
		public uint instanceCount;
		public uint geometryCount;
		public VkGeometryNV* pGeometries;

		public VkAccelerationStructureInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAccelerationStructureCreateInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_ACCELERATION_STRUCTURE_CREATE_INFO_NV;
		public void* pNext;
		public ulong compactedSize;
		public VkAccelerationStructureInfoNV info;

		public VkAccelerationStructureCreateInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBindAccelerationStructureMemoryInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_BIND_ACCELERATION_STRUCTURE_MEMORY_INFO_NV;
		public void* pNext;
		public VkAccelerationStructureNV accelerationStructure;
		public VkDeviceMemory memory;
		public ulong memoryOffset;
		public uint deviceIndexCount;
		public uint* pDeviceIndices;

		public VkBindAccelerationStructureMemoryInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkWriteDescriptorSetAccelerationStructureKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_WRITE_DESCRIPTOR_SET_ACCELERATION_STRUCTURE_KHR;
		public void* pNext;
		public uint accelerationStructureCount;
		public VkAccelerationStructureKHR* pAccelerationStructures;

		public VkWriteDescriptorSetAccelerationStructureKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkWriteDescriptorSetAccelerationStructureNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_WRITE_DESCRIPTOR_SET_ACCELERATION_STRUCTURE_NV;
		public void* pNext;
		public uint accelerationStructureCount;
		public VkAccelerationStructureNV* pAccelerationStructures;

		public VkWriteDescriptorSetAccelerationStructureNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAccelerationStructureMemoryRequirementsInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_ACCELERATION_STRUCTURE_MEMORY_REQUIREMENTS_INFO_NV;
		public void* pNext;
		public VkAccelerationStructureMemoryRequirementsTypeNV type;
		public VkAccelerationStructureNV accelerationStructure;

		public VkAccelerationStructureMemoryRequirementsInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceAccelerationStructureFeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_ACCELERATION_STRUCTURE_FEATURES_KHR;
		public void* pNext;
		public VkBool32 accelerationStructure;
		public VkBool32 accelerationStructureCaptureReplay;
		public VkBool32 accelerationStructureIndirectBuild;
		public VkBool32 accelerationStructureHostCommands;
		public VkBool32 descriptorBindingAccelerationStructureUpdateAfterBind;

		public VkPhysicalDeviceAccelerationStructureFeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceRayTracingPipelineFeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_RAY_TRACING_PIPELINE_FEATURES_KHR;
		public void* pNext;
		public VkBool32 rayTracingPipeline;
		public VkBool32 rayTracingPipelineShaderGroupHandleCaptureReplay;
		public VkBool32 rayTracingPipelineShaderGroupHandleCaptureReplayMixed;
		public VkBool32 rayTracingPipelineTraceRaysIndirect;
		public VkBool32 rayTraversalPrimitiveCulling;

		public VkPhysicalDeviceRayTracingPipelineFeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceRayQueryFeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_RAY_QUERY_FEATURES_KHR;
		public void* pNext;
		public VkBool32 rayQuery;

		public VkPhysicalDeviceRayQueryFeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceAccelerationStructurePropertiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_ACCELERATION_STRUCTURE_PROPERTIES_KHR;
		public void* pNext;
		public ulong maxGeometryCount;
		public ulong maxInstanceCount;
		public ulong maxPrimitiveCount;
		public uint maxPerStageDescriptorAccelerationStructures;
		public uint maxPerStageDescriptorUpdateAfterBindAccelerationStructures;
		public uint maxDescriptorSetAccelerationStructures;
		public uint maxDescriptorSetUpdateAfterBindAccelerationStructures;
		public uint minAccelerationStructureScratchOffsetAlignment;

		public VkPhysicalDeviceAccelerationStructurePropertiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceRayTracingPipelinePropertiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_RAY_TRACING_PIPELINE_PROPERTIES_KHR;
		public void* pNext;
		public uint shaderGroupHandleSize;
		public uint maxRayRecursionDepth;
		public uint maxShaderGroupStride;
		public uint shaderGroupBaseAlignment;
		public uint shaderGroupHandleCaptureReplaySize;
		public uint maxRayDispatchInvocationCount;
		public uint shaderGroupHandleAlignment;
		public uint maxRayHitAttributeSize;

		public VkPhysicalDeviceRayTracingPipelinePropertiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceRayTracingPropertiesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_RAY_TRACING_PROPERTIES_NV;
		public void* pNext;
		public uint shaderGroupHandleSize;
		public uint maxRecursionDepth;
		public uint maxShaderGroupStride;
		public uint shaderGroupBaseAlignment;
		public ulong maxGeometryCount;
		public ulong maxInstanceCount;
		public ulong maxTriangleCount;
		public uint maxDescriptorSetAccelerationStructures;

		public VkPhysicalDeviceRayTracingPropertiesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkStridedDeviceAddressRegionKHR
	{
		public ulong deviceAddress;
		public ulong stride;
		public ulong size;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkTraceRaysIndirectCommandKHR
	{
		public uint width;
		public uint height;
		public uint depth;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkTraceRaysIndirectCommand2KHR
	{
		public ulong raygenShaderRecordAddress;
		public ulong raygenShaderRecordSize;
		public ulong missShaderBindingTableAddress;
		public ulong missShaderBindingTableSize;
		public ulong missShaderBindingTableStride;
		public ulong hitShaderBindingTableAddress;
		public ulong hitShaderBindingTableSize;
		public ulong hitShaderBindingTableStride;
		public ulong callableShaderBindingTableAddress;
		public ulong callableShaderBindingTableSize;
		public ulong callableShaderBindingTableStride;
		public uint width;
		public uint height;
		public uint depth;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceRayTracingMaintenance1FeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_RAY_TRACING_MAINTENANCE_1_FEATURES_KHR;
		public void* pNext;
		public VkBool32 rayTracingMaintenance1;
		public VkBool32 rayTracingPipelineTraceRaysIndirect2;

		public VkPhysicalDeviceRayTracingMaintenance1FeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDrmFormatModifierPropertiesListEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DRM_FORMAT_MODIFIER_PROPERTIES_LIST_EXT;
		public void* pNext;
		public uint drmFormatModifierCount;
		public VkDrmFormatModifierPropertiesEXT* pDrmFormatModifierProperties;

		public VkDrmFormatModifierPropertiesListEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDrmFormatModifierPropertiesEXT
	{
		public ulong drmFormatModifier;
		public uint drmFormatModifierPlaneCount;
		public VkFormatFeatureFlags drmFormatModifierTilingFeatures;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceImageDrmFormatModifierInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_IMAGE_DRM_FORMAT_MODIFIER_INFO_EXT;
		public void* pNext;
		public ulong drmFormatModifier;
		public VkSharingMode sharingMode;
		public uint queueFamilyIndexCount;
		public uint* pQueueFamilyIndices;

		public VkPhysicalDeviceImageDrmFormatModifierInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageDrmFormatModifierListCreateInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMAGE_DRM_FORMAT_MODIFIER_LIST_CREATE_INFO_EXT;
		public void* pNext;
		public uint drmFormatModifierCount;
		public ulong* pDrmFormatModifiers;

		public VkImageDrmFormatModifierListCreateInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageDrmFormatModifierExplicitCreateInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMAGE_DRM_FORMAT_MODIFIER_EXPLICIT_CREATE_INFO_EXT;
		public void* pNext;
		public ulong drmFormatModifier;
		public uint drmFormatModifierPlaneCount;
		public VkSubresourceLayout* pPlaneLayouts;

		public VkImageDrmFormatModifierExplicitCreateInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageDrmFormatModifierPropertiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMAGE_DRM_FORMAT_MODIFIER_PROPERTIES_EXT;
		public void* pNext;
		public ulong drmFormatModifier;

		public VkImageDrmFormatModifierPropertiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageStencilUsageCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMAGE_STENCIL_USAGE_CREATE_INFO;
		public void* pNext;
		public VkImageUsageFlags stencilUsage;

		public VkImageStencilUsageCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageStencilUsage2CreateInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMAGE_STENCIL_USAGE_2_CREATE_INFO_KHR;
		public void* pNext;
		public ulong stencilUsage;

		public VkImageStencilUsage2CreateInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDeviceMemoryOverallocationCreateInfoAMD
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEVICE_MEMORY_OVERALLOCATION_CREATE_INFO_AMD;
		public void* pNext;
		public VkMemoryOverallocationBehaviorAMD overallocationBehavior;

		public VkDeviceMemoryOverallocationCreateInfoAMD()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceFragmentDensityMapFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_FRAGMENT_DENSITY_MAP_FEATURES_EXT;
		public void* pNext;
		public VkBool32 fragmentDensityMap;
		public VkBool32 fragmentDensityMapDynamic;
		public VkBool32 fragmentDensityMapNonSubsampledImages;

		public VkPhysicalDeviceFragmentDensityMapFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceFragmentDensityMap2FeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_FRAGMENT_DENSITY_MAP_2_FEATURES_EXT;
		public void* pNext;
		public VkBool32 fragmentDensityMapDeferred;

		public VkPhysicalDeviceFragmentDensityMap2FeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceFragmentDensityMapOffsetFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_FRAGMENT_DENSITY_MAP_OFFSET_FEATURES_EXT;
		public void* pNext;
		public VkBool32 fragmentDensityMapOffset;

		public VkPhysicalDeviceFragmentDensityMapOffsetFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceFragmentDensityMapPropertiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_FRAGMENT_DENSITY_MAP_PROPERTIES_EXT;
		public void* pNext;
		public VkExtent2D minFragmentDensityTexelSize;
		public VkExtent2D maxFragmentDensityTexelSize;
		public VkBool32 fragmentDensityInvocations;

		public VkPhysicalDeviceFragmentDensityMapPropertiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceFragmentDensityMap2PropertiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_FRAGMENT_DENSITY_MAP_2_PROPERTIES_EXT;
		public void* pNext;
		public VkBool32 subsampledLoads;
		public VkBool32 subsampledCoarseReconstructionEarlyAccess;
		public uint maxSubsampledArrayLayers;
		public uint maxDescriptorSetSubsampledSamplers;

		public VkPhysicalDeviceFragmentDensityMap2PropertiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceFragmentDensityMapOffsetPropertiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_FRAGMENT_DENSITY_MAP_OFFSET_PROPERTIES_EXT;
		public void* pNext;
		public VkExtent2D fragmentDensityOffsetGranularity;

		public VkPhysicalDeviceFragmentDensityMapOffsetPropertiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkRenderPassFragmentDensityMapCreateInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_RENDER_PASS_FRAGMENT_DENSITY_MAP_CREATE_INFO_EXT;
		public void* pNext;
		public VkAttachmentReference fragmentDensityMapAttachment;

		public VkRenderPassFragmentDensityMapCreateInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkRenderPassFragmentDensityMapOffsetEndInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_RENDER_PASS_FRAGMENT_DENSITY_MAP_OFFSET_END_INFO_EXT;
		public void* pNext;
		public uint fragmentDensityOffsetCount;
		public VkOffset2D* pFragmentDensityOffsets;

		public VkRenderPassFragmentDensityMapOffsetEndInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceScalarBlockLayoutFeatures
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SCALAR_BLOCK_LAYOUT_FEATURES;
		public void* pNext;
		public VkBool32 scalarBlockLayout;

		public VkPhysicalDeviceScalarBlockLayoutFeatures()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSurfaceProtectedCapabilitiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SURFACE_PROTECTED_CAPABILITIES_KHR;
		public void* pNext;
		public VkBool32 supportsProtected;

		public VkSurfaceProtectedCapabilitiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceUniformBufferStandardLayoutFeatures
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_UNIFORM_BUFFER_STANDARD_LAYOUT_FEATURES;
		public void* pNext;
		public VkBool32 uniformBufferStandardLayout;

		public VkPhysicalDeviceUniformBufferStandardLayoutFeatures()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceDepthClipEnableFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DEPTH_CLIP_ENABLE_FEATURES_EXT;
		public void* pNext;
		public VkBool32 depthClipEnable;

		public VkPhysicalDeviceDepthClipEnableFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineRasterizationDepthClipStateCreateInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_RASTERIZATION_DEPTH_CLIP_STATE_CREATE_INFO_EXT;
		public void* pNext;
		public uint flags;
		public VkBool32 depthClipEnable;

		public VkPipelineRasterizationDepthClipStateCreateInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceMemoryBudgetPropertiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MEMORY_BUDGET_PROPERTIES_EXT;
		public void* pNext;
		public fixed ulong heapBudget[(int)VulkanNative.VK_MAX_MEMORY_HEAPS];
		public fixed ulong heapUsage[(int)VulkanNative.VK_MAX_MEMORY_HEAPS];

		public VkPhysicalDeviceMemoryBudgetPropertiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceMemoryPriorityFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MEMORY_PRIORITY_FEATURES_EXT;
		public void* pNext;
		public VkBool32 memoryPriority;

		public VkPhysicalDeviceMemoryPriorityFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMemoryPriorityAllocateInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_MEMORY_PRIORITY_ALLOCATE_INFO_EXT;
		public void* pNext;
		public float priority;

		public VkMemoryPriorityAllocateInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDevicePageableDeviceLocalMemoryFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PAGEABLE_DEVICE_LOCAL_MEMORY_FEATURES_EXT;
		public void* pNext;
		public VkBool32 pageableDeviceLocalMemory;

		public VkPhysicalDevicePageableDeviceLocalMemoryFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceBufferDeviceAddressFeatures
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_BUFFER_DEVICE_ADDRESS_FEATURES;
		public void* pNext;
		public VkBool32 bufferDeviceAddress;
		public VkBool32 bufferDeviceAddressCaptureReplay;
		public VkBool32 bufferDeviceAddressMultiDevice;

		public VkPhysicalDeviceBufferDeviceAddressFeatures()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceBufferDeviceAddressFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_BUFFER_DEVICE_ADDRESS_FEATURES_EXT;
		public void* pNext;
		public VkBool32 bufferDeviceAddress;
		public VkBool32 bufferDeviceAddressCaptureReplay;
		public VkBool32 bufferDeviceAddressMultiDevice;

		public VkPhysicalDeviceBufferDeviceAddressFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBufferDeviceAddressInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_BUFFER_DEVICE_ADDRESS_INFO;
		public void* pNext;
		public VkBuffer buffer;

		public VkBufferDeviceAddressInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBufferOpaqueCaptureAddressCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_BUFFER_OPAQUE_CAPTURE_ADDRESS_CREATE_INFO;
		public void* pNext;
		public ulong opaqueCaptureAddress;

		public VkBufferOpaqueCaptureAddressCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBufferDeviceAddressCreateInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_BUFFER_DEVICE_ADDRESS_CREATE_INFO_EXT;
		public void* pNext;
		public ulong deviceAddress;

		public VkBufferDeviceAddressCreateInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceImageViewImageFormatInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_IMAGE_VIEW_IMAGE_FORMAT_INFO_EXT;
		public void* pNext;
		public VkImageViewType imageViewType;

		public VkPhysicalDeviceImageViewImageFormatInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkFilterCubicImageViewImageFormatPropertiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_FILTER_CUBIC_IMAGE_VIEW_IMAGE_FORMAT_PROPERTIES_EXT;
		public void* pNext;
		public VkBool32 filterCubic;
		public VkBool32 filterCubicMinmax;

		public VkFilterCubicImageViewImageFormatPropertiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceImagelessFramebufferFeatures
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_IMAGELESS_FRAMEBUFFER_FEATURES;
		public void* pNext;
		public VkBool32 imagelessFramebuffer;

		public VkPhysicalDeviceImagelessFramebufferFeatures()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkFramebufferAttachmentsCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_FRAMEBUFFER_ATTACHMENTS_CREATE_INFO;
		public void* pNext;
		public uint attachmentImageInfoCount;
		public VkFramebufferAttachmentImageInfo* pAttachmentImageInfos;

		public VkFramebufferAttachmentsCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkFramebufferAttachmentImageInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_FRAMEBUFFER_ATTACHMENT_IMAGE_INFO;
		public void* pNext;
		public VkImageCreateFlags flags;
		public VkImageUsageFlags usage;
		public uint width;
		public uint height;
		public uint layerCount;
		public uint viewFormatCount;
		public VkFormat* pViewFormats;

		public VkFramebufferAttachmentImageInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkRenderPassAttachmentBeginInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_RENDER_PASS_ATTACHMENT_BEGIN_INFO;
		public void* pNext;
		public uint attachmentCount;
		public VkImageView* pAttachments;

		public VkRenderPassAttachmentBeginInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceTextureCompressionASTCHDRFeatures
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_TEXTURE_COMPRESSION_ASTC_HDR_FEATURES;
		public void* pNext;
		public VkBool32 textureCompressionASTC_HDR;

		public VkPhysicalDeviceTextureCompressionASTCHDRFeatures()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceCooperativeMatrixFeaturesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_COOPERATIVE_MATRIX_FEATURES_NV;
		public void* pNext;
		public VkBool32 cooperativeMatrix;
		public VkBool32 cooperativeMatrixRobustBufferAccess;

		public VkPhysicalDeviceCooperativeMatrixFeaturesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceCooperativeMatrixPropertiesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_COOPERATIVE_MATRIX_PROPERTIES_NV;
		public void* pNext;
		public VkShaderStageFlags cooperativeMatrixSupportedStages;

		public VkPhysicalDeviceCooperativeMatrixPropertiesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCooperativeMatrixPropertiesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_COOPERATIVE_MATRIX_PROPERTIES_NV;
		public void* pNext;
		public uint MSize;
		public uint NSize;
		public uint KSize;
		public VkComponentTypeKHR AType;
		public VkComponentTypeKHR BType;
		public VkComponentTypeKHR CType;
		public VkComponentTypeKHR DType;
		public VkScopeKHR scope;

		public VkCooperativeMatrixPropertiesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceYcbcrImageArraysFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_YCBCR_IMAGE_ARRAYS_FEATURES_EXT;
		public void* pNext;
		public VkBool32 ycbcrImageArrays;

		public VkPhysicalDeviceYcbcrImageArraysFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageViewHandleInfoNVX
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMAGE_VIEW_HANDLE_INFO_NVX;
		public void* pNext;
		public VkImageView imageView;
		public VkDescriptorType descriptorType;
		public VkSampler sampler;

		public VkImageViewHandleInfoNVX()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageViewAddressPropertiesNVX
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMAGE_VIEW_ADDRESS_PROPERTIES_NVX;
		public void* pNext;
		public ulong deviceAddress;
		public ulong size;

		public VkImageViewAddressPropertiesNVX()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPresentFrameTokenGGP
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PRESENT_FRAME_TOKEN_GGP;
		public void* pNext;
		public IntPtr frameToken;

		public VkPresentFrameTokenGGP()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineCreationFeedback
	{
		public VkPipelineCreationFeedbackFlags flags;
		public ulong duration;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineCreationFeedbackCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_CREATION_FEEDBACK_CREATE_INFO;
		public void* pNext;
		public VkPipelineCreationFeedback* pPipelineCreationFeedback;
		public uint pipelineStageCreationFeedbackCount;
		public VkPipelineCreationFeedback* pPipelineStageCreationFeedbacks;

		public VkPipelineCreationFeedbackCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSurfaceFullScreenExclusiveInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SURFACE_FULL_SCREEN_EXCLUSIVE_INFO_EXT;
		public void* pNext;
		public VkFullScreenExclusiveEXT fullScreenExclusive;

		public VkSurfaceFullScreenExclusiveInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSurfaceFullScreenExclusiveWin32InfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SURFACE_FULL_SCREEN_EXCLUSIVE_WIN32_INFO_EXT;
		public void* pNext;
		public IntPtr hmonitor;

		public VkSurfaceFullScreenExclusiveWin32InfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSurfaceCapabilitiesFullScreenExclusiveEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SURFACE_CAPABILITIES_FULL_SCREEN_EXCLUSIVE_EXT;
		public void* pNext;
		public VkBool32 fullScreenExclusiveSupported;

		public VkSurfaceCapabilitiesFullScreenExclusiveEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDevicePresentBarrierFeaturesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PRESENT_BARRIER_FEATURES_NV;
		public void* pNext;
		public VkBool32 presentBarrier;

		public VkPhysicalDevicePresentBarrierFeaturesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSurfaceCapabilitiesPresentBarrierNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SURFACE_CAPABILITIES_PRESENT_BARRIER_NV;
		public void* pNext;
		public VkBool32 presentBarrierSupported;

		public VkSurfaceCapabilitiesPresentBarrierNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSwapchainPresentBarrierCreateInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SWAPCHAIN_PRESENT_BARRIER_CREATE_INFO_NV;
		public void* pNext;
		public VkBool32 presentBarrierEnable;

		public VkSwapchainPresentBarrierCreateInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDevicePerformanceQueryFeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PERFORMANCE_QUERY_FEATURES_KHR;
		public void* pNext;
		public VkBool32 performanceCounterQueryPools;
		public VkBool32 performanceCounterMultipleQueryPools;

		public VkPhysicalDevicePerformanceQueryFeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDevicePerformanceQueryPropertiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PERFORMANCE_QUERY_PROPERTIES_KHR;
		public void* pNext;
		public VkBool32 allowCommandBufferQueryCopies;

		public VkPhysicalDevicePerformanceQueryPropertiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPerformanceCounterKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PERFORMANCE_COUNTER_KHR;
		public void* pNext;
		public VkPerformanceCounterUnitKHR unit;
		public VkPerformanceCounterScopeKHR scope;
		public VkPerformanceCounterStorageKHR storage;
		public fixed byte uuid[(int)VulkanNative.VK_UUID_SIZE];

		public VkPerformanceCounterKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPerformanceCounterDescriptionKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PERFORMANCE_COUNTER_DESCRIPTION_KHR;
		public void* pNext;
		public VkPerformanceCounterDescriptionFlagsKHR flags;
		public fixed byte name[(int)VulkanNative.VK_MAX_DESCRIPTION_SIZE];
		public fixed byte category[(int)VulkanNative.VK_MAX_DESCRIPTION_SIZE];
		public fixed byte description[(int)VulkanNative.VK_MAX_DESCRIPTION_SIZE];

		public VkPerformanceCounterDescriptionKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkQueryPoolPerformanceCreateInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_QUERY_POOL_PERFORMANCE_CREATE_INFO_KHR;
		public void* pNext;
		public uint queueFamilyIndex;
		public uint counterIndexCount;
		public uint* pCounterIndices;

		public VkQueryPoolPerformanceCreateInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAcquireProfilingLockInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_ACQUIRE_PROFILING_LOCK_INFO_KHR;
		public void* pNext;
		public VkAcquireProfilingLockFlagsKHR flags;
		public ulong timeout;

		public VkAcquireProfilingLockInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPerformanceQuerySubmitInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PERFORMANCE_QUERY_SUBMIT_INFO_KHR;
		public void* pNext;
		public uint counterPassIndex;

		public VkPerformanceQuerySubmitInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPerformanceQueryReservationInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PERFORMANCE_QUERY_RESERVATION_INFO_KHR;
		public void* pNext;
		public uint maxPerformanceQueriesPerPool;

		public VkPerformanceQueryReservationInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkHeadlessSurfaceCreateInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_HEADLESS_SURFACE_CREATE_INFO_EXT;
		public void* pNext;
		public uint flags;

		public VkHeadlessSurfaceCreateInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceCoverageReductionModeFeaturesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_COVERAGE_REDUCTION_MODE_FEATURES_NV;
		public void* pNext;
		public VkBool32 coverageReductionMode;

		public VkPhysicalDeviceCoverageReductionModeFeaturesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineCoverageReductionStateCreateInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_COVERAGE_REDUCTION_STATE_CREATE_INFO_NV;
		public void* pNext;
		public uint flags;
		public VkCoverageReductionModeNV coverageReductionMode;

		public VkPipelineCoverageReductionStateCreateInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkFramebufferMixedSamplesCombinationNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_FRAMEBUFFER_MIXED_SAMPLES_COMBINATION_NV;
		public void* pNext;
		public VkCoverageReductionModeNV coverageReductionMode;
		public VkSampleCountFlags rasterizationSamples;
		public VkSampleCountFlags depthStencilSamples;
		public VkSampleCountFlags colorSamples;

		public VkFramebufferMixedSamplesCombinationNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderIntegerFunctions2FeaturesINTEL
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_INTEGER_FUNCTIONS_2_FEATURES_INTEL;
		public void* pNext;
		public VkBool32 shaderIntegerFunctions2;

		public VkPhysicalDeviceShaderIntegerFunctions2FeaturesINTEL()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPerformanceValueINTEL
	{
		public VkPerformanceValueTypeINTEL type;
		public VkPerformanceValueDataINTEL data;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkInitializePerformanceApiInfoINTEL
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_INITIALIZE_PERFORMANCE_API_INFO_INTEL;
		public void* pNext;
		public void* pUserData;

		public VkInitializePerformanceApiInfoINTEL()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkQueryPoolPerformanceQueryCreateInfoINTEL
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_QUERY_POOL_PERFORMANCE_QUERY_CREATE_INFO_INTEL;
		public void* pNext;
		public VkQueryPoolSamplingModeINTEL performanceCountersSampling;

		public VkQueryPoolPerformanceQueryCreateInfoINTEL()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPerformanceMarkerInfoINTEL
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PERFORMANCE_MARKER_INFO_INTEL;
		public void* pNext;
		public ulong marker;

		public VkPerformanceMarkerInfoINTEL()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPerformanceStreamMarkerInfoINTEL
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PERFORMANCE_STREAM_MARKER_INFO_INTEL;
		public void* pNext;
		public uint marker;

		public VkPerformanceStreamMarkerInfoINTEL()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPerformanceOverrideInfoINTEL
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PERFORMANCE_OVERRIDE_INFO_INTEL;
		public void* pNext;
		public VkPerformanceOverrideTypeINTEL type;
		public VkBool32 enable;
		public ulong parameter;

		public VkPerformanceOverrideInfoINTEL()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPerformanceConfigurationAcquireInfoINTEL
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PERFORMANCE_CONFIGURATION_ACQUIRE_INFO_INTEL;
		public void* pNext;
		public VkPerformanceConfigurationTypeINTEL type;

		public VkPerformanceConfigurationAcquireInfoINTEL()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderClockFeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_CLOCK_FEATURES_KHR;
		public void* pNext;
		public VkBool32 shaderSubgroupClock;
		public VkBool32 shaderDeviceClock;

		public VkPhysicalDeviceShaderClockFeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceIndexTypeUint8Features
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_INDEX_TYPE_UINT8_FEATURES;
		public void* pNext;
		public VkBool32 indexTypeUint8;

		public VkPhysicalDeviceIndexTypeUint8Features()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderSMBuiltinsPropertiesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_SM_BUILTINS_PROPERTIES_NV;
		public void* pNext;
		public uint shaderSMCount;
		public uint shaderWarpsPerSM;

		public VkPhysicalDeviceShaderSMBuiltinsPropertiesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderSMBuiltinsFeaturesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_SM_BUILTINS_FEATURES_NV;
		public void* pNext;
		public VkBool32 shaderSMBuiltins;

		public VkPhysicalDeviceShaderSMBuiltinsFeaturesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceFragmentShaderInterlockFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_FRAGMENT_SHADER_INTERLOCK_FEATURES_EXT;
		public void* pNext;
		public VkBool32 fragmentShaderSampleInterlock;
		public VkBool32 fragmentShaderPixelInterlock;
		public VkBool32 fragmentShaderShadingRateInterlock;

		public VkPhysicalDeviceFragmentShaderInterlockFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceSeparateDepthStencilLayoutsFeatures
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SEPARATE_DEPTH_STENCIL_LAYOUTS_FEATURES;
		public void* pNext;
		public VkBool32 separateDepthStencilLayouts;

		public VkPhysicalDeviceSeparateDepthStencilLayoutsFeatures()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAttachmentReferenceStencilLayout
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_ATTACHMENT_REFERENCE_STENCIL_LAYOUT;
		public void* pNext;
		public VkImageLayout stencilLayout;

		public VkAttachmentReferenceStencilLayout()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDevicePrimitiveTopologyListRestartFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PRIMITIVE_TOPOLOGY_LIST_RESTART_FEATURES_EXT;
		public void* pNext;
		public VkBool32 primitiveTopologyListRestart;
		public VkBool32 primitiveTopologyPatchListRestart;

		public VkPhysicalDevicePrimitiveTopologyListRestartFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAttachmentDescriptionStencilLayout
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_ATTACHMENT_DESCRIPTION_STENCIL_LAYOUT;
		public void* pNext;
		public VkImageLayout stencilInitialLayout;
		public VkImageLayout stencilFinalLayout;

		public VkAttachmentDescriptionStencilLayout()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDevicePipelineExecutablePropertiesFeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PIPELINE_EXECUTABLE_PROPERTIES_FEATURES_KHR;
		public void* pNext;
		public VkBool32 pipelineExecutableInfo;

		public VkPhysicalDevicePipelineExecutablePropertiesFeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_INFO_KHR;
		public void* pNext;
		public VkPipeline pipeline;

		public VkPipelineInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineExecutablePropertiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_EXECUTABLE_PROPERTIES_KHR;
		public void* pNext;
		public VkShaderStageFlags stages;
		public fixed byte name[(int)VulkanNative.VK_MAX_DESCRIPTION_SIZE];
		public fixed byte description[(int)VulkanNative.VK_MAX_DESCRIPTION_SIZE];
		public uint subgroupSize;

		public VkPipelineExecutablePropertiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineExecutableInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_EXECUTABLE_INFO_KHR;
		public void* pNext;
		public VkPipeline pipeline;
		public uint executableIndex;

		public VkPipelineExecutableInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineExecutableStatisticKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_EXECUTABLE_STATISTIC_KHR;
		public void* pNext;
		public fixed byte name[(int)VulkanNative.VK_MAX_DESCRIPTION_SIZE];
		public fixed byte description[(int)VulkanNative.VK_MAX_DESCRIPTION_SIZE];
		public VkPipelineExecutableStatisticFormatKHR format;
		public VkPipelineExecutableStatisticValueKHR value;

		public VkPipelineExecutableStatisticKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineExecutableInternalRepresentationKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_EXECUTABLE_INTERNAL_REPRESENTATION_KHR;
		public void* pNext;
		public fixed byte name[(int)VulkanNative.VK_MAX_DESCRIPTION_SIZE];
		public fixed byte description[(int)VulkanNative.VK_MAX_DESCRIPTION_SIZE];
		public VkBool32 isText;
		public UIntPtr dataSize;
		public void* pData;

		public VkPipelineExecutableInternalRepresentationKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderDemoteToHelperInvocationFeatures
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_DEMOTE_TO_HELPER_INVOCATION_FEATURES;
		public void* pNext;
		public VkBool32 shaderDemoteToHelperInvocation;

		public VkPhysicalDeviceShaderDemoteToHelperInvocationFeatures()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceTexelBufferAlignmentFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_TEXEL_BUFFER_ALIGNMENT_FEATURES_EXT;
		public void* pNext;
		public VkBool32 texelBufferAlignment;

		public VkPhysicalDeviceTexelBufferAlignmentFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceTexelBufferAlignmentProperties
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_TEXEL_BUFFER_ALIGNMENT_PROPERTIES;
		public void* pNext;
		public ulong storageTexelBufferOffsetAlignmentBytes;
		public VkBool32 storageTexelBufferOffsetSingleTexelAlignment;
		public ulong uniformTexelBufferOffsetAlignmentBytes;
		public VkBool32 uniformTexelBufferOffsetSingleTexelAlignment;

		public VkPhysicalDeviceTexelBufferAlignmentProperties()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceSubgroupSizeControlFeatures
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SUBGROUP_SIZE_CONTROL_FEATURES;
		public void* pNext;
		public VkBool32 subgroupSizeControl;
		public VkBool32 computeFullSubgroups;

		public VkPhysicalDeviceSubgroupSizeControlFeatures()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceSubgroupSizeControlProperties
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SUBGROUP_SIZE_CONTROL_PROPERTIES;
		public void* pNext;
		public uint minSubgroupSize;
		public uint maxSubgroupSize;
		public uint maxComputeWorkgroupSubgroups;
		public VkShaderStageFlags requiredSubgroupSizeStages;

		public VkPhysicalDeviceSubgroupSizeControlProperties()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineShaderStageRequiredSubgroupSizeCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_SHADER_STAGE_REQUIRED_SUBGROUP_SIZE_CREATE_INFO;
		public void* pNext;
		public uint requiredSubgroupSize;

		public VkPipelineShaderStageRequiredSubgroupSizeCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSubpassShadingPipelineCreateInfoHUAWEI
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SUBPASS_SHADING_PIPELINE_CREATE_INFO_HUAWEI;
		public void* pNext;
		public VkRenderPass renderPass;
		public uint subpass;

		public VkSubpassShadingPipelineCreateInfoHUAWEI()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceSubpassShadingPropertiesHUAWEI
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SUBPASS_SHADING_PROPERTIES_HUAWEI;
		public void* pNext;
		public uint maxSubpassShadingWorkgroupSizeAspectRatio;

		public VkPhysicalDeviceSubpassShadingPropertiesHUAWEI()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceClusterCullingShaderPropertiesHUAWEI
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_CLUSTER_CULLING_SHADER_PROPERTIES_HUAWEI;
		public void* pNext;
		public uint maxWorkGroupCount_0;
		public uint maxWorkGroupCount_1;
		public uint maxWorkGroupCount_2;
		public uint maxWorkGroupSize_0;
		public uint maxWorkGroupSize_1;
		public uint maxWorkGroupSize_2;
		public uint maxOutputClusterCount;
		public ulong indirectBufferOffsetAlignment;

		public VkPhysicalDeviceClusterCullingShaderPropertiesHUAWEI()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMemoryOpaqueCaptureAddressAllocateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_MEMORY_OPAQUE_CAPTURE_ADDRESS_ALLOCATE_INFO;
		public void* pNext;
		public ulong opaqueCaptureAddress;

		public VkMemoryOpaqueCaptureAddressAllocateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDeviceMemoryOpaqueCaptureAddressInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEVICE_MEMORY_OPAQUE_CAPTURE_ADDRESS_INFO;
		public void* pNext;
		public VkDeviceMemory memory;

		public VkDeviceMemoryOpaqueCaptureAddressInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceLineRasterizationFeatures
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_LINE_RASTERIZATION_FEATURES;
		public void* pNext;
		public VkBool32 rectangularLines;
		public VkBool32 bresenhamLines;
		public VkBool32 smoothLines;
		public VkBool32 stippledRectangularLines;
		public VkBool32 stippledBresenhamLines;
		public VkBool32 stippledSmoothLines;

		public VkPhysicalDeviceLineRasterizationFeatures()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceLineRasterizationProperties
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_LINE_RASTERIZATION_PROPERTIES;
		public void* pNext;
		public uint lineSubPixelPrecisionBits;

		public VkPhysicalDeviceLineRasterizationProperties()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineRasterizationLineStateCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_RASTERIZATION_LINE_STATE_CREATE_INFO;
		public void* pNext;
		public VkLineRasterizationMode lineRasterizationMode;
		public VkBool32 stippledLineEnable;
		public uint lineStippleFactor;
		public ushort lineStipplePattern;

		public VkPipelineRasterizationLineStateCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDevicePipelineCreationCacheControlFeatures
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PIPELINE_CREATION_CACHE_CONTROL_FEATURES;
		public void* pNext;
		public VkBool32 pipelineCreationCacheControl;

		public VkPhysicalDevicePipelineCreationCacheControlFeatures()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceVulkan11Features
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VULKAN_1_1_FEATURES;
		public void* pNext;
		public VkBool32 storageBuffer16BitAccess;
		public VkBool32 uniformAndStorageBuffer16BitAccess;
		public VkBool32 storagePushConstant16;
		public VkBool32 storageInputOutput16;
		public VkBool32 multiview;
		public VkBool32 multiviewGeometryShader;
		public VkBool32 multiviewTessellationShader;
		public VkBool32 variablePointersStorageBuffer;
		public VkBool32 variablePointers;
		public VkBool32 protectedMemory;
		public VkBool32 samplerYcbcrConversion;
		public VkBool32 shaderDrawParameters;

		public VkPhysicalDeviceVulkan11Features()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceVulkan11Properties
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VULKAN_1_1_PROPERTIES;
		public void* pNext;
		public fixed byte deviceUUID[(int)VulkanNative.VK_UUID_SIZE];
		public fixed byte driverUUID[(int)VulkanNative.VK_UUID_SIZE];
		public fixed byte deviceLUID[(int)VulkanNative.VK_LUID_SIZE];
		public uint deviceNodeMask;
		public VkBool32 deviceLUIDValid;
		public uint subgroupSize;
		public VkShaderStageFlags subgroupSupportedStages;
		public VkSubgroupFeatureFlags subgroupSupportedOperations;
		public VkBool32 subgroupQuadOperationsInAllStages;
		public VkPointClippingBehavior pointClippingBehavior;
		public uint maxMultiviewViewCount;
		public uint maxMultiviewInstanceIndex;
		public VkBool32 protectedNoFault;
		public uint maxPerSetDescriptors;
		public ulong maxMemoryAllocationSize;

		public VkPhysicalDeviceVulkan11Properties()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceVulkan12Features
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VULKAN_1_2_FEATURES;
		public void* pNext;
		public VkBool32 samplerMirrorClampToEdge;
		public VkBool32 drawIndirectCount;
		public VkBool32 storageBuffer8BitAccess;
		public VkBool32 uniformAndStorageBuffer8BitAccess;
		public VkBool32 storagePushConstant8;
		public VkBool32 shaderBufferInt64Atomics;
		public VkBool32 shaderSharedInt64Atomics;
		public VkBool32 shaderFloat16;
		public VkBool32 shaderInt8;
		public VkBool32 descriptorIndexing;
		public VkBool32 shaderInputAttachmentArrayDynamicIndexing;
		public VkBool32 shaderUniformTexelBufferArrayDynamicIndexing;
		public VkBool32 shaderStorageTexelBufferArrayDynamicIndexing;
		public VkBool32 shaderUniformBufferArrayNonUniformIndexing;
		public VkBool32 shaderSampledImageArrayNonUniformIndexing;
		public VkBool32 shaderStorageBufferArrayNonUniformIndexing;
		public VkBool32 shaderStorageImageArrayNonUniformIndexing;
		public VkBool32 shaderInputAttachmentArrayNonUniformIndexing;
		public VkBool32 shaderUniformTexelBufferArrayNonUniformIndexing;
		public VkBool32 shaderStorageTexelBufferArrayNonUniformIndexing;
		public VkBool32 descriptorBindingUniformBufferUpdateAfterBind;
		public VkBool32 descriptorBindingSampledImageUpdateAfterBind;
		public VkBool32 descriptorBindingStorageImageUpdateAfterBind;
		public VkBool32 descriptorBindingStorageBufferUpdateAfterBind;
		public VkBool32 descriptorBindingUniformTexelBufferUpdateAfterBind;
		public VkBool32 descriptorBindingStorageTexelBufferUpdateAfterBind;
		public VkBool32 descriptorBindingUpdateUnusedWhilePending;
		public VkBool32 descriptorBindingPartiallyBound;
		public VkBool32 descriptorBindingVariableDescriptorCount;
		public VkBool32 runtimeDescriptorArray;
		public VkBool32 samplerFilterMinmax;
		public VkBool32 scalarBlockLayout;
		public VkBool32 imagelessFramebuffer;
		public VkBool32 uniformBufferStandardLayout;
		public VkBool32 shaderSubgroupExtendedTypes;
		public VkBool32 separateDepthStencilLayouts;
		public VkBool32 hostQueryReset;
		public VkBool32 timelineSemaphore;
		public VkBool32 bufferDeviceAddress;
		public VkBool32 bufferDeviceAddressCaptureReplay;
		public VkBool32 bufferDeviceAddressMultiDevice;
		public VkBool32 vulkanMemoryModel;
		public VkBool32 vulkanMemoryModelDeviceScope;
		public VkBool32 vulkanMemoryModelAvailabilityVisibilityChains;
		public VkBool32 shaderOutputViewportIndex;
		public VkBool32 shaderOutputLayer;
		public VkBool32 subgroupBroadcastDynamicId;

		public VkPhysicalDeviceVulkan12Features()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceVulkan12Properties
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VULKAN_1_2_PROPERTIES;
		public void* pNext;
		public VkDriverId driverID;
		public fixed byte driverName[(int)VulkanNative.VK_MAX_DRIVER_NAME_SIZE];
		public fixed byte driverInfo[(int)VulkanNative.VK_MAX_DRIVER_INFO_SIZE];
		public VkConformanceVersion conformanceVersion;
		public VkShaderFloatControlsIndependence denormBehaviorIndependence;
		public VkShaderFloatControlsIndependence roundingModeIndependence;
		public VkBool32 shaderSignedZeroInfNanPreserveFloat16;
		public VkBool32 shaderSignedZeroInfNanPreserveFloat32;
		public VkBool32 shaderSignedZeroInfNanPreserveFloat64;
		public VkBool32 shaderDenormPreserveFloat16;
		public VkBool32 shaderDenormPreserveFloat32;
		public VkBool32 shaderDenormPreserveFloat64;
		public VkBool32 shaderDenormFlushToZeroFloat16;
		public VkBool32 shaderDenormFlushToZeroFloat32;
		public VkBool32 shaderDenormFlushToZeroFloat64;
		public VkBool32 shaderRoundingModeRTEFloat16;
		public VkBool32 shaderRoundingModeRTEFloat32;
		public VkBool32 shaderRoundingModeRTEFloat64;
		public VkBool32 shaderRoundingModeRTZFloat16;
		public VkBool32 shaderRoundingModeRTZFloat32;
		public VkBool32 shaderRoundingModeRTZFloat64;
		public uint maxUpdateAfterBindDescriptorsInAllPools;
		public VkBool32 shaderUniformBufferArrayNonUniformIndexingNative;
		public VkBool32 shaderSampledImageArrayNonUniformIndexingNative;
		public VkBool32 shaderStorageBufferArrayNonUniformIndexingNative;
		public VkBool32 shaderStorageImageArrayNonUniformIndexingNative;
		public VkBool32 shaderInputAttachmentArrayNonUniformIndexingNative;
		public VkBool32 robustBufferAccessUpdateAfterBind;
		public VkBool32 quadDivergentImplicitLod;
		public uint maxPerStageDescriptorUpdateAfterBindSamplers;
		public uint maxPerStageDescriptorUpdateAfterBindUniformBuffers;
		public uint maxPerStageDescriptorUpdateAfterBindStorageBuffers;
		public uint maxPerStageDescriptorUpdateAfterBindSampledImages;
		public uint maxPerStageDescriptorUpdateAfterBindStorageImages;
		public uint maxPerStageDescriptorUpdateAfterBindInputAttachments;
		public uint maxPerStageUpdateAfterBindResources;
		public uint maxDescriptorSetUpdateAfterBindSamplers;
		public uint maxDescriptorSetUpdateAfterBindUniformBuffers;
		public uint maxDescriptorSetUpdateAfterBindUniformBuffersDynamic;
		public uint maxDescriptorSetUpdateAfterBindStorageBuffers;
		public uint maxDescriptorSetUpdateAfterBindStorageBuffersDynamic;
		public uint maxDescriptorSetUpdateAfterBindSampledImages;
		public uint maxDescriptorSetUpdateAfterBindStorageImages;
		public uint maxDescriptorSetUpdateAfterBindInputAttachments;
		public VkResolveModeFlags supportedDepthResolveModes;
		public VkResolveModeFlags supportedStencilResolveModes;
		public VkBool32 independentResolveNone;
		public VkBool32 independentResolve;
		public VkBool32 filterMinmaxSingleComponentFormats;
		public VkBool32 filterMinmaxImageComponentMapping;
		public ulong maxTimelineSemaphoreValueDifference;
		public VkSampleCountFlags framebufferIntegerColorSampleCounts;

		public VkPhysicalDeviceVulkan12Properties()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceVulkan13Features
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VULKAN_1_3_FEATURES;
		public void* pNext;
		public VkBool32 robustImageAccess;
		public VkBool32 inlineUniformBlock;
		public VkBool32 descriptorBindingInlineUniformBlockUpdateAfterBind;
		public VkBool32 pipelineCreationCacheControl;
		public VkBool32 privateData;
		public VkBool32 shaderDemoteToHelperInvocation;
		public VkBool32 shaderTerminateInvocation;
		public VkBool32 subgroupSizeControl;
		public VkBool32 computeFullSubgroups;
		public VkBool32 synchronization2;
		public VkBool32 textureCompressionASTC_HDR;
		public VkBool32 shaderZeroInitializeWorkgroupMemory;
		public VkBool32 dynamicRendering;
		public VkBool32 shaderIntegerDotProduct;
		public VkBool32 maintenance4;

		public VkPhysicalDeviceVulkan13Features()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceVulkan13Properties
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VULKAN_1_3_PROPERTIES;
		public void* pNext;
		public uint minSubgroupSize;
		public uint maxSubgroupSize;
		public uint maxComputeWorkgroupSubgroups;
		public VkShaderStageFlags requiredSubgroupSizeStages;
		public uint maxInlineUniformBlockSize;
		public uint maxPerStageDescriptorInlineUniformBlocks;
		public uint maxPerStageDescriptorUpdateAfterBindInlineUniformBlocks;
		public uint maxDescriptorSetInlineUniformBlocks;
		public uint maxDescriptorSetUpdateAfterBindInlineUniformBlocks;
		public uint maxInlineUniformTotalSize;
		public VkBool32 integerDotProduct8BitUnsignedAccelerated;
		public VkBool32 integerDotProduct8BitSignedAccelerated;
		public VkBool32 integerDotProduct8BitMixedSignednessAccelerated;
		public VkBool32 integerDotProduct4x8BitPackedUnsignedAccelerated;
		public VkBool32 integerDotProduct4x8BitPackedSignedAccelerated;
		public VkBool32 integerDotProduct4x8BitPackedMixedSignednessAccelerated;
		public VkBool32 integerDotProduct16BitUnsignedAccelerated;
		public VkBool32 integerDotProduct16BitSignedAccelerated;
		public VkBool32 integerDotProduct16BitMixedSignednessAccelerated;
		public VkBool32 integerDotProduct32BitUnsignedAccelerated;
		public VkBool32 integerDotProduct32BitSignedAccelerated;
		public VkBool32 integerDotProduct32BitMixedSignednessAccelerated;
		public VkBool32 integerDotProduct64BitUnsignedAccelerated;
		public VkBool32 integerDotProduct64BitSignedAccelerated;
		public VkBool32 integerDotProduct64BitMixedSignednessAccelerated;
		public VkBool32 integerDotProductAccumulatingSaturating8BitUnsignedAccelerated;
		public VkBool32 integerDotProductAccumulatingSaturating8BitSignedAccelerated;
		public VkBool32 integerDotProductAccumulatingSaturating8BitMixedSignednessAccelerated;
		public VkBool32 integerDotProductAccumulatingSaturating4x8BitPackedUnsignedAccelerated;
		public VkBool32 integerDotProductAccumulatingSaturating4x8BitPackedSignedAccelerated;
		public VkBool32 integerDotProductAccumulatingSaturating4x8BitPackedMixedSignednessAccelerated;
		public VkBool32 integerDotProductAccumulatingSaturating16BitUnsignedAccelerated;
		public VkBool32 integerDotProductAccumulatingSaturating16BitSignedAccelerated;
		public VkBool32 integerDotProductAccumulatingSaturating16BitMixedSignednessAccelerated;
		public VkBool32 integerDotProductAccumulatingSaturating32BitUnsignedAccelerated;
		public VkBool32 integerDotProductAccumulatingSaturating32BitSignedAccelerated;
		public VkBool32 integerDotProductAccumulatingSaturating32BitMixedSignednessAccelerated;
		public VkBool32 integerDotProductAccumulatingSaturating64BitUnsignedAccelerated;
		public VkBool32 integerDotProductAccumulatingSaturating64BitSignedAccelerated;
		public VkBool32 integerDotProductAccumulatingSaturating64BitMixedSignednessAccelerated;
		public ulong storageTexelBufferOffsetAlignmentBytes;
		public VkBool32 storageTexelBufferOffsetSingleTexelAlignment;
		public ulong uniformTexelBufferOffsetAlignmentBytes;
		public VkBool32 uniformTexelBufferOffsetSingleTexelAlignment;
		public ulong maxBufferSize;

		public VkPhysicalDeviceVulkan13Properties()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceVulkan14Features
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VULKAN_1_4_FEATURES;
		public void* pNext;
		public VkBool32 globalPriorityQuery;
		public VkBool32 shaderSubgroupRotate;
		public VkBool32 shaderSubgroupRotateClustered;
		public VkBool32 shaderFloatControls2;
		public VkBool32 shaderExpectAssume;
		public VkBool32 rectangularLines;
		public VkBool32 bresenhamLines;
		public VkBool32 smoothLines;
		public VkBool32 stippledRectangularLines;
		public VkBool32 stippledBresenhamLines;
		public VkBool32 stippledSmoothLines;
		public VkBool32 vertexAttributeInstanceRateDivisor;
		public VkBool32 vertexAttributeInstanceRateZeroDivisor;
		public VkBool32 indexTypeUint8;
		public VkBool32 dynamicRenderingLocalRead;
		public VkBool32 maintenance5;
		public VkBool32 maintenance6;
		public VkBool32 pipelineProtectedAccess;
		public VkBool32 pipelineRobustness;
		public VkBool32 hostImageCopy;
		public VkBool32 pushDescriptor;

		public VkPhysicalDeviceVulkan14Features()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceVulkan14Properties
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VULKAN_1_4_PROPERTIES;
		public void* pNext;
		public uint lineSubPixelPrecisionBits;
		public uint maxVertexAttribDivisor;
		public VkBool32 supportsNonZeroFirstInstance;
		public uint maxPushDescriptors;
		public VkBool32 dynamicRenderingLocalReadDepthStencilAttachments;
		public VkBool32 dynamicRenderingLocalReadMultisampledAttachments;
		public VkBool32 earlyFragmentMultisampleCoverageAfterSampleCounting;
		public VkBool32 earlyFragmentSampleMaskTestBeforeSampleCounting;
		public VkBool32 depthStencilSwizzleOneSupport;
		public VkBool32 polygonModePointSize;
		public VkBool32 nonStrictSinglePixelWideLinesUseParallelogram;
		public VkBool32 nonStrictWideLinesUseParallelogram;
		public VkBool32 blockTexelViewCompatibleMultipleLayers;
		public uint maxCombinedImageSamplerDescriptorCount;
		public VkBool32 fragmentShadingRateClampCombinerInputs;
		public VkPipelineRobustnessBufferBehavior defaultRobustnessStorageBuffers;
		public VkPipelineRobustnessBufferBehavior defaultRobustnessUniformBuffers;
		public VkPipelineRobustnessBufferBehavior defaultRobustnessVertexInputs;
		public VkPipelineRobustnessImageBehavior defaultRobustnessImages;
		public uint copySrcLayoutCount;
		public VkImageLayout* pCopySrcLayouts;
		public uint copyDstLayoutCount;
		public VkImageLayout* pCopyDstLayouts;
		public fixed byte optimalTilingLayoutUUID[(int)VulkanNative.VK_UUID_SIZE];
		public VkBool32 identicalMemoryTypeRequirements;

		public VkPhysicalDeviceVulkan14Properties()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineCompilerControlCreateInfoAMD
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_COMPILER_CONTROL_CREATE_INFO_AMD;
		public void* pNext;
		public VkPipelineCompilerControlFlagsAMD compilerControlFlags;

		public VkPipelineCompilerControlCreateInfoAMD()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceCoherentMemoryFeaturesAMD
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_COHERENT_MEMORY_FEATURES_AMD;
		public void* pNext;
		public VkBool32 deviceCoherentMemory;

		public VkPhysicalDeviceCoherentMemoryFeaturesAMD()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkGpaPerfBlockPropertiesAMD
	{
		public VkGpaPerfBlockAMD blockType;
		public uint flags;
		public uint instanceCount;
		public uint maxEventID;
		public uint maxGlobalOnlyCounters;
		public uint maxGlobalSharedCounters;
		public uint maxStreamingCounters;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceGpaFeaturesAMD
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_GPA_FEATURES_AMD;
		public void* pNext;
		public VkBool32 perfCounters;
		public VkBool32 streamingPerfCounters;
		public VkBool32 sqThreadTracing;
		public VkBool32 clockModes;

		public VkPhysicalDeviceGpaFeaturesAMD()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceGpaPropertiesAMD
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_GPA_PROPERTIES_AMD;
		public void* pNext;
		public uint flags;
		public ulong maxSqttSeBufferSize;
		public uint shaderEngineCount;
		public uint perfBlockCount;
		public VkGpaPerfBlockPropertiesAMD* pPerfBlocks;

		public VkPhysicalDeviceGpaPropertiesAMD()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceGpaProperties2AMD
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_GPA_PROPERTIES_2_AMD;
		public void* pNext;
		public uint revisionId;

		public VkPhysicalDeviceGpaProperties2AMD()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkGpaPerfCounterAMD
	{
		public VkGpaPerfBlockAMD blockType;
		public uint blockInstance;
		public uint eventID;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkGpaSampleBeginInfoAMD
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_GPA_SAMPLE_BEGIN_INFO_AMD;
		public void* pNext;
		public VkGpaSampleTypeAMD sampleType;
		public VkBool32 sampleInternalOperations;
		public VkBool32 cacheFlushOnCounterCollection;
		public VkBool32 sqShaderMaskEnable;
		public VkGpaSqShaderStageFlagsAMD sqShaderMask;
		public uint perfCounterCount;
		public VkGpaPerfCounterAMD* pPerfCounters;
		public uint streamingPerfTraceSampleInterval;
		public ulong perfCounterDeviceMemoryLimit;
		public VkBool32 sqThreadTraceEnable;
		public VkBool32 sqThreadTraceSuppressInstructionTokens;
		public ulong sqThreadTraceDeviceMemoryLimit;
		public VkPipelineStageFlags timingPreSample;
		public VkPipelineStageFlags timingPostSample;

		public VkGpaSampleBeginInfoAMD()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkGpaDeviceClockModeInfoAMD
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_GPA_DEVICE_CLOCK_MODE_INFO_AMD;
		public void* pNext;
		public VkGpaDeviceClockModeAMD clockMode;
		public float memoryClockRatioToPeak;
		public float engineClockRatioToPeak;

		public VkGpaDeviceClockModeInfoAMD()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkGpaDeviceGetClockInfoAMD
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_GPA_DEVICE_GET_CLOCK_INFO_AMD;
		public void* pNext;
		public float memoryClockRatioToPeak;
		public float engineClockRatioToPeak;
		public uint memoryClockFrequency;
		public uint engineClockFrequency;

		public VkGpaDeviceGetClockInfoAMD()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkGpaSessionCreateInfoAMD
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_GPA_SESSION_CREATE_INFO_AMD;
		public void* pNext;
		public VkGpaSessionAMD secondaryCopySource;

		public VkGpaSessionCreateInfoAMD()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkFaultData
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_FAULT_DATA;
		public void* pNext;
		public VkFaultLevel faultLevel;
		public VkFaultType faultType;

		public VkFaultData()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkFaultCallbackInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_FAULT_CALLBACK_INFO;
		public void* pNext;
		public uint faultCount;
		public VkFaultData* pFaults;
		public IntPtr pfnFaultCallback;

		public VkFaultCallbackInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceToolProperties
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_TOOL_PROPERTIES;
		public void* pNext;
		public fixed byte name[(int)VulkanNative.VK_MAX_EXTENSION_NAME_SIZE];
		public fixed byte version[(int)VulkanNative.VK_MAX_EXTENSION_NAME_SIZE];
		public VkToolPurposeFlags purposes;
		public fixed byte description[(int)VulkanNative.VK_MAX_DESCRIPTION_SIZE];
		public fixed byte layer[(int)VulkanNative.VK_MAX_EXTENSION_NAME_SIZE];

		public VkPhysicalDeviceToolProperties()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSamplerCustomBorderColorCreateInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SAMPLER_CUSTOM_BORDER_COLOR_CREATE_INFO_EXT;
		public void* pNext;
		public VkClearColorValue customBorderColor;
		public VkFormat format;

		public VkSamplerCustomBorderColorCreateInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceCustomBorderColorPropertiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_CUSTOM_BORDER_COLOR_PROPERTIES_EXT;
		public void* pNext;
		public uint maxCustomBorderColorSamplers;

		public VkPhysicalDeviceCustomBorderColorPropertiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceCustomBorderColorFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_CUSTOM_BORDER_COLOR_FEATURES_EXT;
		public void* pNext;
		public VkBool32 customBorderColors;
		public VkBool32 customBorderColorWithoutFormat;

		public VkPhysicalDeviceCustomBorderColorFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSamplerBorderColorComponentMappingCreateInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SAMPLER_BORDER_COLOR_COMPONENT_MAPPING_CREATE_INFO_EXT;
		public void* pNext;
		public VkComponentMapping components;
		public VkBool32 srgb;

		public VkSamplerBorderColorComponentMappingCreateInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceBorderColorSwizzleFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_BORDER_COLOR_SWIZZLE_FEATURES_EXT;
		public void* pNext;
		public VkBool32 borderColorSwizzle;
		public VkBool32 borderColorSwizzleFromImage;

		public VkPhysicalDeviceBorderColorSwizzleFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAccelerationStructureGeometryTrianglesDataKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_ACCELERATION_STRUCTURE_GEOMETRY_TRIANGLES_DATA_KHR;
		public void* pNext;
		public VkFormat vertexFormat;
		public VkDeviceOrHostAddressConstKHR vertexData;
		public ulong vertexStride;
		public uint maxVertex;
		public VkIndexType indexType;
		public VkDeviceOrHostAddressConstKHR indexData;
		public VkDeviceOrHostAddressConstKHR transformData;

		public VkAccelerationStructureGeometryTrianglesDataKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAccelerationStructureGeometryAabbsDataKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_ACCELERATION_STRUCTURE_GEOMETRY_AABBS_DATA_KHR;
		public void* pNext;
		public VkDeviceOrHostAddressConstKHR data;
		public ulong stride;

		public VkAccelerationStructureGeometryAabbsDataKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAccelerationStructureGeometryInstancesDataKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_ACCELERATION_STRUCTURE_GEOMETRY_INSTANCES_DATA_KHR;
		public void* pNext;
		public VkBool32 arrayOfPointers;
		public VkDeviceOrHostAddressConstKHR data;

		public VkAccelerationStructureGeometryInstancesDataKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAccelerationStructureGeometryLinearSweptSpheresDataNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_ACCELERATION_STRUCTURE_GEOMETRY_LINEAR_SWEPT_SPHERES_DATA_NV;
		public void* pNext;
		public VkFormat vertexFormat;
		public VkDeviceOrHostAddressConstKHR vertexData;
		public ulong vertexStride;
		public VkFormat radiusFormat;
		public VkDeviceOrHostAddressConstKHR radiusData;
		public ulong radiusStride;
		public VkIndexType indexType;
		public VkDeviceOrHostAddressConstKHR indexData;
		public ulong indexStride;
		public VkRayTracingLssIndexingModeNV indexingMode;
		public VkRayTracingLssPrimitiveEndCapsModeNV endCapsMode;

		public VkAccelerationStructureGeometryLinearSweptSpheresDataNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAccelerationStructureGeometrySpheresDataNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_ACCELERATION_STRUCTURE_GEOMETRY_SPHERES_DATA_NV;
		public void* pNext;
		public VkFormat vertexFormat;
		public VkDeviceOrHostAddressConstKHR vertexData;
		public ulong vertexStride;
		public VkFormat radiusFormat;
		public VkDeviceOrHostAddressConstKHR radiusData;
		public ulong radiusStride;
		public VkIndexType indexType;
		public VkDeviceOrHostAddressConstKHR indexData;
		public ulong indexStride;

		public VkAccelerationStructureGeometrySpheresDataNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAccelerationStructureGeometryKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_ACCELERATION_STRUCTURE_GEOMETRY_KHR;
		public void* pNext;
		public VkGeometryTypeKHR geometryType;
		public VkAccelerationStructureGeometryDataKHR geometry;
		public VkGeometryFlagsKHR flags;

		public VkAccelerationStructureGeometryKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAccelerationStructureBuildGeometryInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_ACCELERATION_STRUCTURE_BUILD_GEOMETRY_INFO_KHR;
		public void* pNext;
		public VkAccelerationStructureTypeKHR type;
		public VkBuildAccelerationStructureFlagsKHR flags;
		public VkBuildAccelerationStructureModeKHR mode;
		public VkAccelerationStructureKHR srcAccelerationStructure;
		public VkAccelerationStructureKHR dstAccelerationStructure;
		public uint geometryCount;
		public VkAccelerationStructureGeometryKHR* pGeometries;
		public VkAccelerationStructureGeometryKHR** ppGeometries;
		public VkDeviceOrHostAddressKHR scratchData;

		public VkAccelerationStructureBuildGeometryInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAccelerationStructureBuildRangeInfoKHR
	{
		public uint primitiveCount;
		public uint primitiveOffset;
		public uint firstVertex;
		public uint transformOffset;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAccelerationStructureCreateInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_ACCELERATION_STRUCTURE_CREATE_INFO_KHR;
		public void* pNext;
		public VkAccelerationStructureCreateFlagsKHR createFlags;
		public VkBuffer buffer;
		public ulong offset;
		public ulong size;
		public VkAccelerationStructureTypeKHR type;
		public ulong deviceAddress;

		public VkAccelerationStructureCreateInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAabbPositionsKHR
	{
		public float minX;
		public float minY;
		public float minZ;
		public float maxX;
		public float maxY;
		public float maxZ;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkTransformMatrixKHR
	{
		public float matrix_0;
		public float matrix_1;
		public float matrix_2;
		public float matrix_3;
		public float matrix_4;
		public float matrix_5;
		public float matrix_6;
		public float matrix_7;
		public float matrix_8;
		public float matrix_9;
		public float matrix_10;
		public float matrix_11;
	}

	[StructLayout(LayoutKind.Explicit)]
	public unsafe partial struct VkAccelerationStructureInstanceKHR
	{
		[FieldOffset(0)]
		public VkTransformMatrixKHR transform;
		[FieldOffset(48)]
		public uint instanceCustomIndex;
		[FieldOffset(51)]
		public uint mask;
		[FieldOffset(52)]
		public uint instanceShaderBindingTableRecordOffset;
		[FieldOffset(55)]
		public VkGeometryInstanceFlagsKHR flags;
		[FieldOffset(56)]
		public ulong accelerationStructureReference;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAccelerationStructureDeviceAddressInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_ACCELERATION_STRUCTURE_DEVICE_ADDRESS_INFO_KHR;
		public void* pNext;
		public VkAccelerationStructureKHR accelerationStructure;

		public VkAccelerationStructureDeviceAddressInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAccelerationStructureVersionInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_ACCELERATION_STRUCTURE_VERSION_INFO_KHR;
		public void* pNext;
		public byte* pVersionData;

		public VkAccelerationStructureVersionInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCopyAccelerationStructureInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_COPY_ACCELERATION_STRUCTURE_INFO_KHR;
		public void* pNext;
		public VkAccelerationStructureKHR src;
		public VkAccelerationStructureKHR dst;
		public VkCopyAccelerationStructureModeKHR mode;

		public VkCopyAccelerationStructureInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCopyAccelerationStructureToMemoryInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_COPY_ACCELERATION_STRUCTURE_TO_MEMORY_INFO_KHR;
		public void* pNext;
		public VkAccelerationStructureKHR src;
		public VkDeviceOrHostAddressKHR dst;
		public VkCopyAccelerationStructureModeKHR mode;

		public VkCopyAccelerationStructureToMemoryInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCopyMemoryToAccelerationStructureInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_COPY_MEMORY_TO_ACCELERATION_STRUCTURE_INFO_KHR;
		public void* pNext;
		public VkDeviceOrHostAddressConstKHR src;
		public VkAccelerationStructureKHR dst;
		public VkCopyAccelerationStructureModeKHR mode;

		public VkCopyMemoryToAccelerationStructureInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkRayTracingPipelineInterfaceCreateInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_RAY_TRACING_PIPELINE_INTERFACE_CREATE_INFO_KHR;
		public void* pNext;
		public uint maxPipelineRayPayloadSize;
		public uint maxPipelineRayHitAttributeSize;

		public VkRayTracingPipelineInterfaceCreateInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineLibraryCreateInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_LIBRARY_CREATE_INFO_KHR;
		public void* pNext;
		public uint libraryCount;
		public VkPipeline* pLibraries;

		public VkPipelineLibraryCreateInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkRefreshObjectKHR
	{
		public VkObjectType objectType;
		public ulong objectHandle;
		public VkRefreshObjectFlagsKHR flags;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkRefreshObjectListKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_REFRESH_OBJECT_LIST_KHR;
		public void* pNext;
		public uint objectCount;
		public VkRefreshObjectKHR* pObjects;

		public VkRefreshObjectListKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceExtendedDynamicStateFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_EXTENDED_DYNAMIC_STATE_FEATURES_EXT;
		public void* pNext;
		public VkBool32 extendedDynamicState;

		public VkPhysicalDeviceExtendedDynamicStateFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceExtendedDynamicState2FeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_EXTENDED_DYNAMIC_STATE_2_FEATURES_EXT;
		public void* pNext;
		public VkBool32 extendedDynamicState2;
		public VkBool32 extendedDynamicState2LogicOp;
		public VkBool32 extendedDynamicState2PatchControlPoints;

		public VkPhysicalDeviceExtendedDynamicState2FeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceExtendedDynamicState3FeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_EXTENDED_DYNAMIC_STATE_3_FEATURES_EXT;
		public void* pNext;
		public VkBool32 extendedDynamicState3TessellationDomainOrigin;
		public VkBool32 extendedDynamicState3DepthClampEnable;
		public VkBool32 extendedDynamicState3PolygonMode;
		public VkBool32 extendedDynamicState3RasterizationSamples;
		public VkBool32 extendedDynamicState3SampleMask;
		public VkBool32 extendedDynamicState3AlphaToCoverageEnable;
		public VkBool32 extendedDynamicState3AlphaToOneEnable;
		public VkBool32 extendedDynamicState3LogicOpEnable;
		public VkBool32 extendedDynamicState3ColorBlendEnable;
		public VkBool32 extendedDynamicState3ColorBlendEquation;
		public VkBool32 extendedDynamicState3ColorWriteMask;
		public VkBool32 extendedDynamicState3RasterizationStream;
		public VkBool32 extendedDynamicState3ConservativeRasterizationMode;
		public VkBool32 extendedDynamicState3ExtraPrimitiveOverestimationSize;
		public VkBool32 extendedDynamicState3DepthClipEnable;
		public VkBool32 extendedDynamicState3SampleLocationsEnable;
		public VkBool32 extendedDynamicState3ColorBlendAdvanced;
		public VkBool32 extendedDynamicState3ProvokingVertexMode;
		public VkBool32 extendedDynamicState3LineRasterizationMode;
		public VkBool32 extendedDynamicState3LineStippleEnable;
		public VkBool32 extendedDynamicState3DepthClipNegativeOneToOne;
		public VkBool32 extendedDynamicState3ViewportWScalingEnable;
		public VkBool32 extendedDynamicState3ViewportSwizzle;
		public VkBool32 extendedDynamicState3CoverageToColorEnable;
		public VkBool32 extendedDynamicState3CoverageToColorLocation;
		public VkBool32 extendedDynamicState3CoverageModulationMode;
		public VkBool32 extendedDynamicState3CoverageModulationTableEnable;
		public VkBool32 extendedDynamicState3CoverageModulationTable;
		public VkBool32 extendedDynamicState3CoverageReductionMode;
		public VkBool32 extendedDynamicState3RepresentativeFragmentTestEnable;
		public VkBool32 extendedDynamicState3ShadingRateImageEnable;

		public VkPhysicalDeviceExtendedDynamicState3FeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceExtendedDynamicState3PropertiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_EXTENDED_DYNAMIC_STATE_3_PROPERTIES_EXT;
		public void* pNext;
		public VkBool32 dynamicPrimitiveTopologyUnrestricted;

		public VkPhysicalDeviceExtendedDynamicState3PropertiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceExtendedFlagsFeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_EXTENDED_FLAGS_FEATURES_KHR;
		public void* pNext;
		public VkBool32 extendedFlags;

		public VkPhysicalDeviceExtendedFlagsFeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkColorBlendEquationEXT
	{
		public VkBlendFactor srcColorBlendFactor;
		public VkBlendFactor dstColorBlendFactor;
		public VkBlendOp colorBlendOp;
		public VkBlendFactor srcAlphaBlendFactor;
		public VkBlendFactor dstAlphaBlendFactor;
		public VkBlendOp alphaBlendOp;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkColorBlendAdvancedEXT
	{
		public VkBlendOp advancedBlendOp;
		public VkBool32 srcPremultiplied;
		public VkBool32 dstPremultiplied;
		public VkBlendOverlapEXT blendOverlap;
		public VkBool32 clampResults;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkRenderPassTransformBeginInfoQCOM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_RENDER_PASS_TRANSFORM_BEGIN_INFO_QCOM;
		public void* pNext;
		public VkSurfaceTransformFlagsKHR transform;

		public VkRenderPassTransformBeginInfoQCOM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCopyCommandTransformInfoQCOM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_COPY_COMMAND_TRANSFORM_INFO_QCOM;
		public void* pNext;
		public VkSurfaceTransformFlagsKHR transform;

		public VkCopyCommandTransformInfoQCOM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCommandBufferInheritanceRenderPassTransformInfoQCOM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_COMMAND_BUFFER_INHERITANCE_RENDER_PASS_TRANSFORM_INFO_QCOM;
		public void* pNext;
		public VkSurfaceTransformFlagsKHR transform;
		public VkRect2D renderArea;

		public VkCommandBufferInheritanceRenderPassTransformInfoQCOM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDevicePartitionedAccelerationStructureFeaturesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PARTITIONED_ACCELERATION_STRUCTURE_FEATURES_NV;
		public void* pNext;
		public VkBool32 partitionedAccelerationStructure;

		public VkPhysicalDevicePartitionedAccelerationStructureFeaturesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDevicePartitionedAccelerationStructurePropertiesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PARTITIONED_ACCELERATION_STRUCTURE_PROPERTIES_NV;
		public void* pNext;
		public uint maxPartitionCount;

		public VkPhysicalDevicePartitionedAccelerationStructurePropertiesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBuildPartitionedAccelerationStructureIndirectCommandNV
	{
		public VkPartitionedAccelerationStructureOpTypeNV opType;
		public uint argCount;
		public VkStridedDeviceAddressNV argData;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPartitionedAccelerationStructureFlagsNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PARTITIONED_ACCELERATION_STRUCTURE_FLAGS_NV;
		public void* pNext;
		public VkBool32 enablePartitionTranslation;

		public VkPartitionedAccelerationStructureFlagsNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPartitionedAccelerationStructureWriteInstanceDataNV
	{
		public VkTransformMatrixKHR transform;
		public float explicitAABB_0;
		public float explicitAABB_1;
		public float explicitAABB_2;
		public float explicitAABB_3;
		public float explicitAABB_4;
		public float explicitAABB_5;
		public uint instanceID;
		public uint instanceMask;
		public uint instanceContributionToHitGroupIndex;
		public VkPartitionedAccelerationStructureInstanceFlagsNV instanceFlags;
		public uint instanceIndex;
		public uint partitionIndex;
		public ulong accelerationStructure;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPartitionedAccelerationStructureUpdateInstanceDataNV
	{
		public uint instanceIndex;
		public uint instanceContributionToHitGroupIndex;
		public ulong accelerationStructure;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPartitionedAccelerationStructureWritePartitionTranslationDataNV
	{
		public uint partitionIndex;
		public float partitionTranslation_0;
		public float partitionTranslation_1;
		public float partitionTranslation_2;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkWriteDescriptorSetPartitionedAccelerationStructureNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_WRITE_DESCRIPTOR_SET_PARTITIONED_ACCELERATION_STRUCTURE_NV;
		public void* pNext;
		public uint accelerationStructureCount;
		public ulong* pAccelerationStructures;

		public VkWriteDescriptorSetPartitionedAccelerationStructureNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPartitionedAccelerationStructureInstancesInputNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PARTITIONED_ACCELERATION_STRUCTURE_INSTANCES_INPUT_NV;
		public void* pNext;
		public VkBuildAccelerationStructureFlagsKHR flags;
		public uint instanceCount;
		public uint maxInstancePerPartitionCount;
		public uint partitionCount;
		public uint maxInstanceInGlobalPartitionCount;

		public VkPartitionedAccelerationStructureInstancesInputNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBuildPartitionedAccelerationStructureInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_BUILD_PARTITIONED_ACCELERATION_STRUCTURE_INFO_NV;
		public void* pNext;
		public VkPartitionedAccelerationStructureInstancesInputNV input;
		public ulong srcAccelerationStructureData;
		public ulong dstAccelerationStructureData;
		public ulong scratchData;
		public ulong srcInfos;
		public ulong srcInfosCount;

		public VkBuildPartitionedAccelerationStructureInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceDiagnosticsConfigFeaturesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DIAGNOSTICS_CONFIG_FEATURES_NV;
		public void* pNext;
		public VkBool32 diagnosticsConfig;

		public VkPhysicalDeviceDiagnosticsConfigFeaturesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDeviceDiagnosticsConfigCreateInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEVICE_DIAGNOSTICS_CONFIG_CREATE_INFO_NV;
		public void* pNext;
		public VkDeviceDiagnosticsConfigFlagsNV flags;

		public VkDeviceDiagnosticsConfigCreateInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineOfflineCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_OFFLINE_CREATE_INFO;
		public void* pNext;
		public fixed byte pipelineIdentifier[(int)VulkanNative.VK_UUID_SIZE];
		public VkPipelineMatchControl matchControl;
		public ulong poolEntrySize;

		public VkPipelineOfflineCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceZeroInitializeWorkgroupMemoryFeatures
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_ZERO_INITIALIZE_WORKGROUP_MEMORY_FEATURES;
		public void* pNext;
		public VkBool32 shaderZeroInitializeWorkgroupMemory;

		public VkPhysicalDeviceZeroInitializeWorkgroupMemoryFeatures()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderSubgroupUniformControlFlowFeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_SUBGROUP_UNIFORM_CONTROL_FLOW_FEATURES_KHR;
		public void* pNext;
		public VkBool32 shaderSubgroupUniformControlFlow;

		public VkPhysicalDeviceShaderSubgroupUniformControlFlowFeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceRobustness2FeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_ROBUSTNESS_2_FEATURES_KHR;
		public void* pNext;
		public VkBool32 robustBufferAccess2;
		public VkBool32 robustImageAccess2;
		public VkBool32 nullDescriptor;

		public VkPhysicalDeviceRobustness2FeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceRobustness2PropertiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_ROBUSTNESS_2_PROPERTIES_KHR;
		public void* pNext;
		public ulong robustStorageBufferAccessSizeAlignment;
		public ulong robustUniformBufferAccessSizeAlignment;

		public VkPhysicalDeviceRobustness2PropertiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceImageRobustnessFeatures
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_IMAGE_ROBUSTNESS_FEATURES;
		public void* pNext;
		public VkBool32 robustImageAccess;

		public VkPhysicalDeviceImageRobustnessFeatures()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceWorkgroupMemoryExplicitLayoutFeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_WORKGROUP_MEMORY_EXPLICIT_LAYOUT_FEATURES_KHR;
		public void* pNext;
		public VkBool32 workgroupMemoryExplicitLayout;
		public VkBool32 workgroupMemoryExplicitLayoutScalarBlockLayout;
		public VkBool32 workgroupMemoryExplicitLayout8BitAccess;
		public VkBool32 workgroupMemoryExplicitLayout16BitAccess;

		public VkPhysicalDeviceWorkgroupMemoryExplicitLayoutFeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDevicePortabilitySubsetFeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PORTABILITY_SUBSET_FEATURES_KHR;
		public void* pNext;
		public VkBool32 constantAlphaColorBlendFactors;
		public VkBool32 events;
		public VkBool32 imageViewFormatReinterpretation;
		public VkBool32 imageViewFormatSwizzle;
		public VkBool32 imageView2DOn3DImage;
		public VkBool32 multisampleArrayImage;
		public VkBool32 mutableComparisonSamplers;
		public VkBool32 pointPolygons;
		public VkBool32 samplerMipLodBias;
		public VkBool32 separateStencilMaskRef;
		public VkBool32 shaderSampleRateInterpolationFunctions;
		public VkBool32 tessellationIsolines;
		public VkBool32 tessellationPointMode;
		public VkBool32 triangleFans;
		public VkBool32 vertexAttributeAccessBeyondStride;

		public VkPhysicalDevicePortabilitySubsetFeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDevicePortabilitySubsetPropertiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PORTABILITY_SUBSET_PROPERTIES_KHR;
		public void* pNext;
		public uint minVertexInputBindingStrideAlignment;

		public VkPhysicalDevicePortabilitySubsetPropertiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDevice4444FormatsFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_4444_FORMATS_FEATURES_EXT;
		public void* pNext;
		public VkBool32 formatA4R4G4B4;
		public VkBool32 formatA4B4G4R4;

		public VkPhysicalDevice4444FormatsFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceSubpassShadingFeaturesHUAWEI
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SUBPASS_SHADING_FEATURES_HUAWEI;
		public void* pNext;
		public VkBool32 subpassShading;

		public VkPhysicalDeviceSubpassShadingFeaturesHUAWEI()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceClusterCullingShaderFeaturesHUAWEI
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_CLUSTER_CULLING_SHADER_FEATURES_HUAWEI;
		public void* pNext;
		public VkBool32 clustercullingShader;
		public VkBool32 multiviewClusterCullingShader;

		public VkPhysicalDeviceClusterCullingShaderFeaturesHUAWEI()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceClusterCullingShaderVrsFeaturesHUAWEI
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_CLUSTER_CULLING_SHADER_VRS_FEATURES_HUAWEI;
		public void* pNext;
		public VkBool32 clusterShadingRate;

		public VkPhysicalDeviceClusterCullingShaderVrsFeaturesHUAWEI()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBufferCopy2
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_BUFFER_COPY_2;
		public void* pNext;
		public ulong srcOffset;
		public ulong dstOffset;
		public ulong size;

		public VkBufferCopy2()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageCopy2
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMAGE_COPY_2;
		public void* pNext;
		public VkImageSubresourceLayers srcSubresource;
		public VkOffset3D srcOffset;
		public VkImageSubresourceLayers dstSubresource;
		public VkOffset3D dstOffset;
		public VkExtent3D extent;

		public VkImageCopy2()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageBlit2
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMAGE_BLIT_2;
		public void* pNext;
		public VkImageSubresourceLayers srcSubresource;
		public VkOffset3D srcOffsets_0;
		public VkOffset3D srcOffsets_1;
		public VkImageSubresourceLayers dstSubresource;
		public VkOffset3D dstOffsets_0;
		public VkOffset3D dstOffsets_1;

		public VkImageBlit2()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBufferImageCopy2
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_BUFFER_IMAGE_COPY_2;
		public void* pNext;
		public ulong bufferOffset;
		public uint bufferRowLength;
		public uint bufferImageHeight;
		public VkImageSubresourceLayers imageSubresource;
		public VkOffset3D imageOffset;
		public VkExtent3D imageExtent;

		public VkBufferImageCopy2()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageResolve2
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMAGE_RESOLVE_2;
		public void* pNext;
		public VkImageSubresourceLayers srcSubresource;
		public VkOffset3D srcOffset;
		public VkImageSubresourceLayers dstSubresource;
		public VkOffset3D dstOffset;
		public VkExtent3D extent;

		public VkImageResolve2()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCopyBufferInfo2
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_COPY_BUFFER_INFO_2;
		public void* pNext;
		public VkBuffer srcBuffer;
		public VkBuffer dstBuffer;
		public uint regionCount;
		public VkBufferCopy2* pRegions;

		public VkCopyBufferInfo2()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCopyImageInfo2
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_COPY_IMAGE_INFO_2;
		public void* pNext;
		public VkImage srcImage;
		public VkImageLayout srcImageLayout;
		public VkImage dstImage;
		public VkImageLayout dstImageLayout;
		public uint regionCount;
		public VkImageCopy2* pRegions;

		public VkCopyImageInfo2()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBlitImageInfo2
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_BLIT_IMAGE_INFO_2;
		public void* pNext;
		public VkImage srcImage;
		public VkImageLayout srcImageLayout;
		public VkImage dstImage;
		public VkImageLayout dstImageLayout;
		public uint regionCount;
		public VkImageBlit2* pRegions;
		public VkFilter filter;

		public VkBlitImageInfo2()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCopyBufferToImageInfo2
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_COPY_BUFFER_TO_IMAGE_INFO_2;
		public void* pNext;
		public VkBuffer srcBuffer;
		public VkImage dstImage;
		public VkImageLayout dstImageLayout;
		public uint regionCount;
		public VkBufferImageCopy2* pRegions;

		public VkCopyBufferToImageInfo2()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCopyImageToBufferInfo2
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_COPY_IMAGE_TO_BUFFER_INFO_2;
		public void* pNext;
		public VkImage srcImage;
		public VkImageLayout srcImageLayout;
		public VkBuffer dstBuffer;
		public uint regionCount;
		public VkBufferImageCopy2* pRegions;

		public VkCopyImageToBufferInfo2()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkResolveImageInfo2
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_RESOLVE_IMAGE_INFO_2;
		public void* pNext;
		public VkImage srcImage;
		public VkImageLayout srcImageLayout;
		public VkImage dstImage;
		public VkImageLayout dstImageLayout;
		public uint regionCount;
		public VkImageResolve2* pRegions;

		public VkResolveImageInfo2()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderImageAtomicInt64FeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_IMAGE_ATOMIC_INT64_FEATURES_EXT;
		public void* pNext;
		public VkBool32 shaderImageInt64Atomics;
		public VkBool32 sparseImageInt64Atomics;

		public VkPhysicalDeviceShaderImageAtomicInt64FeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkFragmentShadingRateAttachmentInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_FRAGMENT_SHADING_RATE_ATTACHMENT_INFO_KHR;
		public void* pNext;
		public VkAttachmentReference2* pFragmentShadingRateAttachment;
		public VkExtent2D shadingRateAttachmentTexelSize;

		public VkFragmentShadingRateAttachmentInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineFragmentShadingRateStateCreateInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_FRAGMENT_SHADING_RATE_STATE_CREATE_INFO_KHR;
		public void* pNext;
		public VkExtent2D fragmentSize;
		public VkFragmentShadingRateCombinerOpKHR combinerOps_0;
		public VkFragmentShadingRateCombinerOpKHR combinerOps_1;

		public VkPipelineFragmentShadingRateStateCreateInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceFragmentShadingRateFeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_FRAGMENT_SHADING_RATE_FEATURES_KHR;
		public void* pNext;
		public VkBool32 pipelineFragmentShadingRate;
		public VkBool32 primitiveFragmentShadingRate;
		public VkBool32 attachmentFragmentShadingRate;

		public VkPhysicalDeviceFragmentShadingRateFeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceFragmentShadingRatePropertiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_FRAGMENT_SHADING_RATE_PROPERTIES_KHR;
		public void* pNext;
		public VkExtent2D minFragmentShadingRateAttachmentTexelSize;
		public VkExtent2D maxFragmentShadingRateAttachmentTexelSize;
		public uint maxFragmentShadingRateAttachmentTexelSizeAspectRatio;
		public VkBool32 primitiveFragmentShadingRateWithMultipleViewports;
		public VkBool32 layeredShadingRateAttachments;
		public VkBool32 fragmentShadingRateNonTrivialCombinerOps;
		public VkExtent2D maxFragmentSize;
		public uint maxFragmentSizeAspectRatio;
		public uint maxFragmentShadingRateCoverageSamples;
		public VkSampleCountFlags maxFragmentShadingRateRasterizationSamples;
		public VkBool32 fragmentShadingRateWithShaderDepthStencilWrites;
		public VkBool32 fragmentShadingRateWithSampleMask;
		public VkBool32 fragmentShadingRateWithShaderSampleMask;
		public VkBool32 fragmentShadingRateWithConservativeRasterization;
		public VkBool32 fragmentShadingRateWithFragmentShaderInterlock;
		public VkBool32 fragmentShadingRateWithCustomSampleLocations;
		public VkBool32 fragmentShadingRateStrictMultiplyCombiner;

		public VkPhysicalDeviceFragmentShadingRatePropertiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceFragmentShadingRateKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_FRAGMENT_SHADING_RATE_KHR;
		public void* pNext;
		public VkSampleCountFlags sampleCounts;
		public VkExtent2D fragmentSize;

		public VkPhysicalDeviceFragmentShadingRateKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderTerminateInvocationFeatures
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_TERMINATE_INVOCATION_FEATURES;
		public void* pNext;
		public VkBool32 shaderTerminateInvocation;

		public VkPhysicalDeviceShaderTerminateInvocationFeatures()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceFragmentShadingRateEnumsFeaturesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_FRAGMENT_SHADING_RATE_ENUMS_FEATURES_NV;
		public void* pNext;
		public VkBool32 fragmentShadingRateEnums;
		public VkBool32 supersampleFragmentShadingRates;
		public VkBool32 noInvocationFragmentShadingRates;

		public VkPhysicalDeviceFragmentShadingRateEnumsFeaturesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceFragmentShadingRateEnumsPropertiesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_FRAGMENT_SHADING_RATE_ENUMS_PROPERTIES_NV;
		public void* pNext;
		public VkSampleCountFlags maxFragmentShadingRateInvocationCount;

		public VkPhysicalDeviceFragmentShadingRateEnumsPropertiesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineFragmentShadingRateEnumStateCreateInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_FRAGMENT_SHADING_RATE_ENUM_STATE_CREATE_INFO_NV;
		public void* pNext;
		public VkFragmentShadingRateTypeNV shadingRateType;
		public VkFragmentShadingRateNV shadingRate;
		public VkFragmentShadingRateCombinerOpKHR combinerOps_0;
		public VkFragmentShadingRateCombinerOpKHR combinerOps_1;

		public VkPipelineFragmentShadingRateEnumStateCreateInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAccelerationStructureBuildSizesInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_ACCELERATION_STRUCTURE_BUILD_SIZES_INFO_KHR;
		public void* pNext;
		public ulong accelerationStructureSize;
		public ulong updateScratchSize;
		public ulong buildScratchSize;

		public VkAccelerationStructureBuildSizesInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceImage2DViewOf3DFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_IMAGE_2D_VIEW_OF_3D_FEATURES_EXT;
		public void* pNext;
		public VkBool32 image2DViewOf3D;
		public VkBool32 sampler2DViewOf3D;

		public VkPhysicalDeviceImage2DViewOf3DFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceImageSlicedViewOf3DFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_IMAGE_SLICED_VIEW_OF_3D_FEATURES_EXT;
		public void* pNext;
		public VkBool32 imageSlicedViewOf3D;

		public VkPhysicalDeviceImageSlicedViewOf3DFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceAttachmentFeedbackLoopDynamicStateFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_ATTACHMENT_FEEDBACK_LOOP_DYNAMIC_STATE_FEATURES_EXT;
		public void* pNext;
		public VkBool32 attachmentFeedbackLoopDynamicState;

		public VkPhysicalDeviceAttachmentFeedbackLoopDynamicStateFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceLegacyVertexAttributesFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_LEGACY_VERTEX_ATTRIBUTES_FEATURES_EXT;
		public void* pNext;
		public VkBool32 legacyVertexAttributes;

		public VkPhysicalDeviceLegacyVertexAttributesFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceLegacyVertexAttributesPropertiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_LEGACY_VERTEX_ATTRIBUTES_PROPERTIES_EXT;
		public void* pNext;
		public VkBool32 nativeUnalignedPerformance;

		public VkPhysicalDeviceLegacyVertexAttributesPropertiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceMutableDescriptorTypeFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MUTABLE_DESCRIPTOR_TYPE_FEATURES_EXT;
		public void* pNext;
		public VkBool32 mutableDescriptorType;

		public VkPhysicalDeviceMutableDescriptorTypeFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMutableDescriptorTypeListEXT
	{
		public uint descriptorTypeCount;
		public VkDescriptorType* pDescriptorTypes;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMutableDescriptorTypeCreateInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_MUTABLE_DESCRIPTOR_TYPE_CREATE_INFO_EXT;
		public void* pNext;
		public uint mutableDescriptorTypeListCount;
		public VkMutableDescriptorTypeListEXT* pMutableDescriptorTypeLists;

		public VkMutableDescriptorTypeCreateInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceDepthClipControlFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DEPTH_CLIP_CONTROL_FEATURES_EXT;
		public void* pNext;
		public VkBool32 depthClipControl;

		public VkPhysicalDeviceDepthClipControlFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceZeroInitializeDeviceMemoryFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_ZERO_INITIALIZE_DEVICE_MEMORY_FEATURES_EXT;
		public void* pNext;
		public VkBool32 zeroInitializeDeviceMemory;

		public VkPhysicalDeviceZeroInitializeDeviceMemoryFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBeginCustomResolveInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_BEGIN_CUSTOM_RESOLVE_INFO_EXT;
		public void* pNext;

		public VkBeginCustomResolveInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceCustomResolveFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_CUSTOM_RESOLVE_FEATURES_EXT;
		public void* pNext;
		public VkBool32 customResolve;

		public VkPhysicalDeviceCustomResolveFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCustomResolveCreateInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_CUSTOM_RESOLVE_CREATE_INFO_EXT;
		public void* pNext;
		public VkBool32 customResolve;
		public uint colorAttachmentCount;
		public VkFormat* pColorAttachmentFormats;
		public VkFormat depthAttachmentFormat;
		public VkFormat stencilAttachmentFormat;

		public VkCustomResolveCreateInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceDeviceGeneratedCommandsFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DEVICE_GENERATED_COMMANDS_FEATURES_EXT;
		public void* pNext;
		public VkBool32 deviceGeneratedCommands;
		public VkBool32 dynamicGeneratedPipelineLayout;

		public VkPhysicalDeviceDeviceGeneratedCommandsFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceDeviceGeneratedCommandsPropertiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DEVICE_GENERATED_COMMANDS_PROPERTIES_EXT;
		public void* pNext;
		public uint maxIndirectPipelineCount;
		public uint maxIndirectShaderObjectCount;
		public uint maxIndirectSequenceCount;
		public uint maxIndirectCommandsTokenCount;
		public uint maxIndirectCommandsTokenOffset;
		public uint maxIndirectCommandsIndirectStride;
		public VkIndirectCommandsInputModeFlagsEXT supportedIndirectCommandsInputModes;
		public VkShaderStageFlags supportedIndirectCommandsShaderStages;
		public VkShaderStageFlags supportedIndirectCommandsShaderStagesPipelineBinding;
		public VkShaderStageFlags supportedIndirectCommandsShaderStagesShaderBinding;
		public VkBool32 deviceGeneratedCommandsTransformFeedback;
		public VkBool32 deviceGeneratedCommandsMultiDrawIndirectCount;

		public VkPhysicalDeviceDeviceGeneratedCommandsPropertiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkGeneratedCommandsPipelineInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_GENERATED_COMMANDS_PIPELINE_INFO_EXT;
		public void* pNext;
		public VkPipeline pipeline;

		public VkGeneratedCommandsPipelineInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkGeneratedCommandsShaderInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_GENERATED_COMMANDS_SHADER_INFO_EXT;
		public void* pNext;
		public uint shaderCount;
		public VkShaderEXT* pShaders;

		public VkGeneratedCommandsShaderInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkGeneratedCommandsMemoryRequirementsInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_GENERATED_COMMANDS_MEMORY_REQUIREMENTS_INFO_EXT;
		public void* pNext;
		public VkIndirectExecutionSetEXT indirectExecutionSet;
		public VkIndirectCommandsLayoutEXT indirectCommandsLayout;
		public uint maxSequenceCount;
		public uint maxDrawCount;

		public VkGeneratedCommandsMemoryRequirementsInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkIndirectExecutionSetPipelineInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_INDIRECT_EXECUTION_SET_PIPELINE_INFO_EXT;
		public void* pNext;
		public VkPipeline initialPipeline;
		public uint maxPipelineCount;

		public VkIndirectExecutionSetPipelineInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkIndirectExecutionSetShaderLayoutInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_INDIRECT_EXECUTION_SET_SHADER_LAYOUT_INFO_EXT;
		public void* pNext;
		public uint setLayoutCount;
		public VkDescriptorSetLayout* pSetLayouts;

		public VkIndirectExecutionSetShaderLayoutInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkIndirectExecutionSetShaderInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_INDIRECT_EXECUTION_SET_SHADER_INFO_EXT;
		public void* pNext;
		public uint shaderCount;
		public VkShaderEXT* pInitialShaders;
		public VkIndirectExecutionSetShaderLayoutInfoEXT* pSetLayoutInfos;
		public uint maxShaderCount;
		public uint pushConstantRangeCount;
		public VkPushConstantRange* pPushConstantRanges;

		public VkIndirectExecutionSetShaderInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkIndirectExecutionSetCreateInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_INDIRECT_EXECUTION_SET_CREATE_INFO_EXT;
		public void* pNext;
		public VkIndirectExecutionSetInfoTypeEXT type;
		public VkIndirectExecutionSetInfoEXT info;

		public VkIndirectExecutionSetCreateInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkGeneratedCommandsInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_GENERATED_COMMANDS_INFO_EXT;
		public void* pNext;
		public VkShaderStageFlags shaderStages;
		public VkIndirectExecutionSetEXT indirectExecutionSet;
		public VkIndirectCommandsLayoutEXT indirectCommandsLayout;
		public ulong indirectAddress;
		public ulong indirectAddressSize;
		public ulong preprocessAddress;
		public ulong preprocessSize;
		public uint maxSequenceCount;
		public ulong sequenceCountAddress;
		public uint maxDrawCount;

		public VkGeneratedCommandsInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkWriteIndirectExecutionSetPipelineEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_WRITE_INDIRECT_EXECUTION_SET_PIPELINE_EXT;
		public void* pNext;
		public uint index;
		public VkPipeline pipeline;

		public VkWriteIndirectExecutionSetPipelineEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkWriteIndirectExecutionSetShaderEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_WRITE_INDIRECT_EXECUTION_SET_SHADER_EXT;
		public void* pNext;
		public uint index;
		public VkShaderEXT shader;

		public VkWriteIndirectExecutionSetShaderEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkIndirectCommandsLayoutCreateInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_INDIRECT_COMMANDS_LAYOUT_CREATE_INFO_EXT;
		public void* pNext;
		public VkIndirectCommandsLayoutUsageFlagsEXT flags;
		public VkShaderStageFlags shaderStages;
		public uint indirectStride;
		public VkPipelineLayout pipelineLayout;
		public uint tokenCount;
		public VkIndirectCommandsLayoutTokenEXT* pTokens;

		public VkIndirectCommandsLayoutCreateInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkIndirectCommandsLayoutTokenEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_INDIRECT_COMMANDS_LAYOUT_TOKEN_EXT;
		public void* pNext;
		public VkIndirectCommandsTokenTypeEXT type;
		public VkIndirectCommandsTokenDataEXT data;
		public uint offset;

		public VkIndirectCommandsLayoutTokenEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDrawIndirectCountIndirectCommandEXT
	{
		public ulong bufferAddress;
		public uint stride;
		public uint commandCount;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkIndirectCommandsVertexBufferTokenEXT
	{
		public uint vertexBindingUnit;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBindVertexBufferIndirectCommandEXT
	{
		public ulong bufferAddress;
		public uint size;
		public uint stride;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkIndirectCommandsIndexBufferTokenEXT
	{
		public VkIndirectCommandsInputModeFlagsEXT mode;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBindIndexBufferIndirectCommandEXT
	{
		public ulong bufferAddress;
		public uint size;
		public VkIndexType indexType;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkIndirectCommandsPushConstantTokenEXT
	{
		public VkPushConstantRange updateRange;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkIndirectCommandsExecutionSetTokenEXT
	{
		public VkIndirectExecutionSetInfoTypeEXT type;
		public VkShaderStageFlags shaderStages;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineViewportDepthClipControlCreateInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_VIEWPORT_DEPTH_CLIP_CONTROL_CREATE_INFO_EXT;
		public void* pNext;
		public VkBool32 negativeOneToOne;

		public VkPipelineViewportDepthClipControlCreateInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceDepthClampControlFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DEPTH_CLAMP_CONTROL_FEATURES_EXT;
		public void* pNext;
		public VkBool32 depthClampControl;

		public VkPhysicalDeviceDepthClampControlFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineViewportDepthClampControlCreateInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_VIEWPORT_DEPTH_CLAMP_CONTROL_CREATE_INFO_EXT;
		public void* pNext;
		public VkDepthClampModeEXT depthClampMode;
		public VkDepthClampRangeEXT* pDepthClampRange;

		public VkPipelineViewportDepthClampControlCreateInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceVertexInputDynamicStateFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VERTEX_INPUT_DYNAMIC_STATE_FEATURES_EXT;
		public void* pNext;
		public VkBool32 vertexInputDynamicState;

		public VkPhysicalDeviceVertexInputDynamicStateFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceExternalMemoryRDMAFeaturesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_EXTERNAL_MEMORY_RDMA_FEATURES_NV;
		public void* pNext;
		public VkBool32 externalMemoryRDMA;

		public VkPhysicalDeviceExternalMemoryRDMAFeaturesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderRelaxedExtendedInstructionFeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_RELAXED_EXTENDED_INSTRUCTION_FEATURES_KHR;
		public void* pNext;
		public VkBool32 shaderRelaxedExtendedInstruction;

		public VkPhysicalDeviceShaderRelaxedExtendedInstructionFeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVertexInputBindingDescription2EXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VERTEX_INPUT_BINDING_DESCRIPTION_2_EXT;
		public void* pNext;
		public uint binding;
		public uint stride;
		public VkVertexInputRate inputRate;
		public uint divisor;

		public VkVertexInputBindingDescription2EXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVertexInputAttributeDescription2EXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VERTEX_INPUT_ATTRIBUTE_DESCRIPTION_2_EXT;
		public void* pNext;
		public uint location;
		public uint binding;
		public VkFormat format;
		public uint offset;

		public VkVertexInputAttributeDescription2EXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceColorWriteEnableFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_COLOR_WRITE_ENABLE_FEATURES_EXT;
		public void* pNext;
		public VkBool32 colorWriteEnable;

		public VkPhysicalDeviceColorWriteEnableFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineColorWriteCreateInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_COLOR_WRITE_CREATE_INFO_EXT;
		public void* pNext;
		public uint attachmentCount;
		public VkBool32* pColorWriteEnables;

		public VkPipelineColorWriteCreateInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMemoryBarrier2
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_MEMORY_BARRIER_2;
		public void* pNext;
		public ulong srcStageMask;
		public ulong srcAccessMask;
		public ulong dstStageMask;
		public ulong dstAccessMask;

		public VkMemoryBarrier2()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageMemoryBarrier2
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMAGE_MEMORY_BARRIER_2;
		public void* pNext;
		public ulong srcStageMask;
		public ulong srcAccessMask;
		public ulong dstStageMask;
		public ulong dstAccessMask;
		public VkImageLayout oldLayout;
		public VkImageLayout newLayout;
		public uint srcQueueFamilyIndex;
		public uint dstQueueFamilyIndex;
		public VkImage image;
		public VkImageSubresourceRange subresourceRange;

		public VkImageMemoryBarrier2()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBufferMemoryBarrier2
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_BUFFER_MEMORY_BARRIER_2;
		public void* pNext;
		public ulong srcStageMask;
		public ulong srcAccessMask;
		public ulong dstStageMask;
		public ulong dstAccessMask;
		public uint srcQueueFamilyIndex;
		public uint dstQueueFamilyIndex;
		public VkBuffer buffer;
		public ulong offset;
		public ulong size;

		public VkBufferMemoryBarrier2()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMemoryBarrierAccessFlags3KHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_MEMORY_BARRIER_ACCESS_FLAGS_3_KHR;
		public void* pNext;
		public ulong srcAccessMask3;
		public ulong dstAccessMask3;

		public VkMemoryBarrierAccessFlags3KHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDependencyInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEPENDENCY_INFO;
		public void* pNext;
		public VkDependencyFlags dependencyFlags;
		public uint memoryBarrierCount;
		public VkMemoryBarrier2* pMemoryBarriers;
		public uint bufferMemoryBarrierCount;
		public VkBufferMemoryBarrier2* pBufferMemoryBarriers;
		public uint imageMemoryBarrierCount;
		public VkImageMemoryBarrier2* pImageMemoryBarriers;

		public VkDependencyInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSemaphoreSubmitInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SEMAPHORE_SUBMIT_INFO;
		public void* pNext;
		public VkSemaphore semaphore;
		public ulong value;
		public ulong stageMask;
		public uint deviceIndex;

		public VkSemaphoreSubmitInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCommandBufferSubmitInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_COMMAND_BUFFER_SUBMIT_INFO;
		public void* pNext;
		public VkCommandBuffer commandBuffer;
		public uint deviceMask;

		public VkCommandBufferSubmitInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSubmitInfo2
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SUBMIT_INFO_2;
		public void* pNext;
		public VkSubmitFlags flags;
		public uint waitSemaphoreInfoCount;
		public VkSemaphoreSubmitInfo* pWaitSemaphoreInfos;
		public uint commandBufferInfoCount;
		public VkCommandBufferSubmitInfo* pCommandBufferInfos;
		public uint signalSemaphoreInfoCount;
		public VkSemaphoreSubmitInfo* pSignalSemaphoreInfos;

		public VkSubmitInfo2()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkQueueFamilyCheckpointProperties2NV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_QUEUE_FAMILY_CHECKPOINT_PROPERTIES_2_NV;
		public void* pNext;
		public ulong checkpointExecutionStageMask;

		public VkQueueFamilyCheckpointProperties2NV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCheckpointData2NV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_CHECKPOINT_DATA_2_NV;
		public void* pNext;
		public ulong stage;
		public void* pCheckpointMarker;

		public VkCheckpointData2NV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceSynchronization2Features
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SYNCHRONIZATION_2_FEATURES;
		public void* pNext;
		public VkBool32 synchronization2;

		public VkPhysicalDeviceSynchronization2Features()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceUnifiedImageLayoutsFeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_UNIFIED_IMAGE_LAYOUTS_FEATURES_KHR;
		public void* pNext;
		public VkBool32 unifiedImageLayouts;
		public VkBool32 unifiedImageLayoutsVideo;

		public VkPhysicalDeviceUnifiedImageLayoutsFeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceHostImageCopyFeatures
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_HOST_IMAGE_COPY_FEATURES;
		public void* pNext;
		public VkBool32 hostImageCopy;

		public VkPhysicalDeviceHostImageCopyFeatures()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceHostImageCopyProperties
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_HOST_IMAGE_COPY_PROPERTIES;
		public void* pNext;
		public uint copySrcLayoutCount;
		public VkImageLayout* pCopySrcLayouts;
		public uint copyDstLayoutCount;
		public VkImageLayout* pCopyDstLayouts;
		public fixed byte optimalTilingLayoutUUID[(int)VulkanNative.VK_UUID_SIZE];
		public VkBool32 identicalMemoryTypeRequirements;

		public VkPhysicalDeviceHostImageCopyProperties()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMemoryToImageCopy
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_MEMORY_TO_IMAGE_COPY;
		public void* pNext;
		public void* pHostPointer;
		public uint memoryRowLength;
		public uint memoryImageHeight;
		public VkImageSubresourceLayers imageSubresource;
		public VkOffset3D imageOffset;
		public VkExtent3D imageExtent;

		public VkMemoryToImageCopy()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageToMemoryCopy
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMAGE_TO_MEMORY_COPY;
		public void* pNext;
		public void* pHostPointer;
		public uint memoryRowLength;
		public uint memoryImageHeight;
		public VkImageSubresourceLayers imageSubresource;
		public VkOffset3D imageOffset;
		public VkExtent3D imageExtent;

		public VkImageToMemoryCopy()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCopyMemoryToImageInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_COPY_MEMORY_TO_IMAGE_INFO;
		public void* pNext;
		public VkHostImageCopyFlags flags;
		public VkImage dstImage;
		public VkImageLayout dstImageLayout;
		public uint regionCount;
		public VkMemoryToImageCopy* pRegions;

		public VkCopyMemoryToImageInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCopyImageToMemoryInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_COPY_IMAGE_TO_MEMORY_INFO;
		public void* pNext;
		public VkHostImageCopyFlags flags;
		public VkImage srcImage;
		public VkImageLayout srcImageLayout;
		public uint regionCount;
		public VkImageToMemoryCopy* pRegions;

		public VkCopyImageToMemoryInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCopyImageToImageInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_COPY_IMAGE_TO_IMAGE_INFO;
		public void* pNext;
		public VkHostImageCopyFlags flags;
		public VkImage srcImage;
		public VkImageLayout srcImageLayout;
		public VkImage dstImage;
		public VkImageLayout dstImageLayout;
		public uint regionCount;
		public VkImageCopy2* pRegions;

		public VkCopyImageToImageInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkHostImageLayoutTransitionInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_HOST_IMAGE_LAYOUT_TRANSITION_INFO;
		public void* pNext;
		public VkImage image;
		public VkImageLayout oldLayout;
		public VkImageLayout newLayout;
		public VkImageSubresourceRange subresourceRange;

		public VkHostImageLayoutTransitionInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSubresourceHostMemcpySize
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SUBRESOURCE_HOST_MEMCPY_SIZE;
		public void* pNext;
		public ulong size;

		public VkSubresourceHostMemcpySize()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkHostImageCopyDevicePerformanceQuery
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_HOST_IMAGE_COPY_DEVICE_PERFORMANCE_QUERY;
		public void* pNext;
		public VkBool32 optimalDeviceAccess;
		public VkBool32 identicalMemoryLayout;

		public VkHostImageCopyDevicePerformanceQuery()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceVulkanSC10Properties
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VULKAN_SC_1_0_PROPERTIES;
		public void* pNext;
		public VkBool32 deviceNoDynamicHostAllocations;
		public VkBool32 deviceDestroyFreesMemory;
		public VkBool32 commandPoolMultipleCommandBuffersRecording;
		public VkBool32 commandPoolResetCommandBuffer;
		public VkBool32 commandBufferSimultaneousUse;
		public VkBool32 secondaryCommandBufferNullOrImagelessFramebuffer;
		public VkBool32 recycleDescriptorSetMemory;
		public VkBool32 recyclePipelineMemory;
		public uint maxRenderPassSubpasses;
		public uint maxRenderPassDependencies;
		public uint maxSubpassInputAttachments;
		public uint maxSubpassPreserveAttachments;
		public uint maxFramebufferAttachments;
		public uint maxDescriptorSetLayoutBindings;
		public uint maxQueryFaultCount;
		public uint maxCallbackFaultCount;
		public uint maxCommandPoolCommandBuffers;
		public ulong maxCommandBufferSize;

		public VkPhysicalDeviceVulkanSC10Properties()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelinePoolSize
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_POOL_SIZE;
		public void* pNext;
		public ulong poolEntrySize;
		public uint poolEntryCount;

		public VkPipelinePoolSize()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDeviceObjectReservationCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEVICE_OBJECT_RESERVATION_CREATE_INFO;
		public void* pNext;
		public uint pipelineCacheCreateInfoCount;
		public VkPipelineCacheCreateInfo* pPipelineCacheCreateInfos;
		public uint pipelinePoolSizeCount;
		public VkPipelinePoolSize* pPipelinePoolSizes;
		public uint semaphoreRequestCount;
		public uint commandBufferRequestCount;
		public uint fenceRequestCount;
		public uint deviceMemoryRequestCount;
		public uint bufferRequestCount;
		public uint imageRequestCount;
		public uint eventRequestCount;
		public uint queryPoolRequestCount;
		public uint bufferViewRequestCount;
		public uint imageViewRequestCount;
		public uint layeredImageViewRequestCount;
		public uint pipelineCacheRequestCount;
		public uint pipelineLayoutRequestCount;
		public uint renderPassRequestCount;
		public uint graphicsPipelineRequestCount;
		public uint computePipelineRequestCount;
		public uint descriptorSetLayoutRequestCount;
		public uint samplerRequestCount;
		public uint descriptorPoolRequestCount;
		public uint descriptorSetRequestCount;
		public uint framebufferRequestCount;
		public uint commandPoolRequestCount;
		public uint samplerYcbcrConversionRequestCount;
		public uint surfaceRequestCount;
		public uint swapchainRequestCount;
		public uint displayModeRequestCount;
		public uint subpassDescriptionRequestCount;
		public uint attachmentDescriptionRequestCount;
		public uint descriptorSetLayoutBindingRequestCount;
		public uint descriptorSetLayoutBindingLimit;
		public uint maxImageViewMipLevels;
		public uint maxImageViewArrayLayers;
		public uint maxLayeredImageViewMipLevels;
		public uint maxOcclusionQueriesPerPool;
		public uint maxPipelineStatisticsQueriesPerPool;
		public uint maxTimestampQueriesPerPool;
		public uint maxImmutableSamplersPerDescriptorSetLayout;

		public VkDeviceObjectReservationCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCommandPoolMemoryReservationCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_COMMAND_POOL_MEMORY_RESERVATION_CREATE_INFO;
		public void* pNext;
		public ulong commandPoolReservedSize;
		public uint commandPoolMaxCommandBuffers;

		public VkCommandPoolMemoryReservationCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCommandPoolMemoryConsumption
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_COMMAND_POOL_MEMORY_CONSUMPTION;
		public void* pNext;
		public ulong commandPoolAllocated;
		public ulong commandPoolReservedSize;
		public ulong commandBufferAllocated;

		public VkCommandPoolMemoryConsumption()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceVulkanSC10Features
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VULKAN_SC_1_0_FEATURES;
		public void* pNext;
		public VkBool32 shaderAtomicInstructions;

		public VkPhysicalDeviceVulkanSC10Features()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDevicePrimitivesGeneratedQueryFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PRIMITIVES_GENERATED_QUERY_FEATURES_EXT;
		public void* pNext;
		public VkBool32 primitivesGeneratedQuery;
		public VkBool32 primitivesGeneratedQueryWithRasterizerDiscard;
		public VkBool32 primitivesGeneratedQueryWithNonZeroStreams;

		public VkPhysicalDevicePrimitivesGeneratedQueryFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceLegacyDitheringFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_LEGACY_DITHERING_FEATURES_EXT;
		public void* pNext;
		public VkBool32 legacyDithering;

		public VkPhysicalDeviceLegacyDitheringFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceMultisampledRenderToSingleSampledFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MULTISAMPLED_RENDER_TO_SINGLE_SAMPLED_FEATURES_EXT;
		public void* pNext;
		public VkBool32 multisampledRenderToSingleSampled;

		public VkPhysicalDeviceMultisampledRenderToSingleSampledFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSurfaceCapabilitiesPresentId2KHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SURFACE_CAPABILITIES_PRESENT_ID_2_KHR;
		public void* pNext;
		public VkBool32 presentId2Supported;

		public VkSurfaceCapabilitiesPresentId2KHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSurfaceCapabilitiesPresentWait2KHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SURFACE_CAPABILITIES_PRESENT_WAIT_2_KHR;
		public void* pNext;
		public VkBool32 presentWait2Supported;

		public VkSurfaceCapabilitiesPresentWait2KHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSubpassResolvePerformanceQueryEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SUBPASS_RESOLVE_PERFORMANCE_QUERY_EXT;
		public void* pNext;
		public VkBool32 optimal;

		public VkSubpassResolvePerformanceQueryEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMultisampledRenderToSingleSampledInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_MULTISAMPLED_RENDER_TO_SINGLE_SAMPLED_INFO_EXT;
		public void* pNext;
		public VkBool32 multisampledRenderToSingleSampledEnable;
		public VkSampleCountFlags rasterizationSamples;

		public VkMultisampledRenderToSingleSampledInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceMultisampledRenderToSwapchainFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MULTISAMPLED_RENDER_TO_SWAPCHAIN_FEATURES_EXT;
		public void* pNext;
		public VkBool32 multisampledRenderToSwapchain;

		public VkPhysicalDeviceMultisampledRenderToSwapchainFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDevicePipelineProtectedAccessFeatures
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PIPELINE_PROTECTED_ACCESS_FEATURES;
		public void* pNext;
		public VkBool32 pipelineProtectedAccess;

		public VkPhysicalDevicePipelineProtectedAccessFeatures()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkQueueFamilyVideoPropertiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_QUEUE_FAMILY_VIDEO_PROPERTIES_KHR;
		public void* pNext;
		public VkVideoCodecOperationFlagsKHR videoCodecOperations;

		public VkQueueFamilyVideoPropertiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkQueueFamilyQueryResultStatusPropertiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_QUEUE_FAMILY_QUERY_RESULT_STATUS_PROPERTIES_KHR;
		public void* pNext;
		public VkBool32 queryResultStatusSupport;

		public VkQueueFamilyQueryResultStatusPropertiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoProfileListInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_PROFILE_LIST_INFO_KHR;
		public void* pNext;
		public uint profileCount;
		public VkVideoProfileInfoKHR* pProfiles;

		public VkVideoProfileListInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceVideoFormatInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VIDEO_FORMAT_INFO_KHR;
		public void* pNext;
		public VkImageUsageFlags imageUsage;

		public VkPhysicalDeviceVideoFormatInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoFormatPropertiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_FORMAT_PROPERTIES_KHR;
		public void* pNext;
		public VkFormat format;
		public VkComponentMapping componentMapping;
		public VkImageCreateFlags imageCreateFlags;
		public VkImageType imageType;
		public VkImageTiling imageTiling;
		public VkImageUsageFlags imageUsageFlags;

		public VkVideoFormatPropertiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeQuantizationMapCapabilitiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_QUANTIZATION_MAP_CAPABILITIES_KHR;
		public void* pNext;
		public VkExtent2D maxQuantizationMapExtent;

		public VkVideoEncodeQuantizationMapCapabilitiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeH264QuantizationMapCapabilitiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_H264_QUANTIZATION_MAP_CAPABILITIES_KHR;
		public void* pNext;
		public int minQpDelta;
		public int maxQpDelta;

		public VkVideoEncodeH264QuantizationMapCapabilitiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeH265QuantizationMapCapabilitiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_H265_QUANTIZATION_MAP_CAPABILITIES_KHR;
		public void* pNext;
		public int minQpDelta;
		public int maxQpDelta;

		public VkVideoEncodeH265QuantizationMapCapabilitiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeAV1QuantizationMapCapabilitiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_AV1_QUANTIZATION_MAP_CAPABILITIES_KHR;
		public void* pNext;
		public int minQIndexDelta;
		public int maxQIndexDelta;

		public VkVideoEncodeAV1QuantizationMapCapabilitiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoFormatQuantizationMapPropertiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_FORMAT_QUANTIZATION_MAP_PROPERTIES_KHR;
		public void* pNext;
		public VkExtent2D quantizationMapTexelSize;

		public VkVideoFormatQuantizationMapPropertiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoFormatH265QuantizationMapPropertiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_FORMAT_H265_QUANTIZATION_MAP_PROPERTIES_KHR;
		public void* pNext;
		public VkVideoEncodeH265CtbSizeFlagsKHR compatibleCtbSizes;

		public VkVideoFormatH265QuantizationMapPropertiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoFormatAV1QuantizationMapPropertiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_FORMAT_AV1_QUANTIZATION_MAP_PROPERTIES_KHR;
		public void* pNext;
		public VkVideoEncodeAV1SuperblockSizeFlagsKHR compatibleSuperblockSizes;

		public VkVideoFormatAV1QuantizationMapPropertiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoProfileInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_PROFILE_INFO_KHR;
		public void* pNext;
		public VkVideoCodecOperationFlagsKHR videoCodecOperation;
		public VkVideoChromaSubsamplingFlagsKHR chromaSubsampling;
		public VkVideoComponentBitDepthFlagsKHR lumaBitDepth;
		public VkVideoComponentBitDepthFlagsKHR chromaBitDepth;

		public VkVideoProfileInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoCapabilitiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_CAPABILITIES_KHR;
		public void* pNext;
		public VkVideoCapabilityFlagsKHR flags;
		public ulong minBitstreamBufferOffsetAlignment;
		public ulong minBitstreamBufferSizeAlignment;
		public VkExtent2D pictureAccessGranularity;
		public VkExtent2D minCodedExtent;
		public VkExtent2D maxCodedExtent;
		public uint maxDpbSlots;
		public uint maxActiveReferencePictures;
		public VkExtensionProperties stdHeaderVersion;

		public VkVideoCapabilitiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoSessionMemoryRequirementsKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_SESSION_MEMORY_REQUIREMENTS_KHR;
		public void* pNext;
		public uint memoryBindIndex;
		public VkMemoryRequirements memoryRequirements;

		public VkVideoSessionMemoryRequirementsKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBindVideoSessionMemoryInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_BIND_VIDEO_SESSION_MEMORY_INFO_KHR;
		public void* pNext;
		public uint memoryBindIndex;
		public VkDeviceMemory memory;
		public ulong memoryOffset;
		public ulong memorySize;

		public VkBindVideoSessionMemoryInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoPictureResourceInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_PICTURE_RESOURCE_INFO_KHR;
		public void* pNext;
		public VkOffset2D codedOffset;
		public VkExtent2D codedExtent;
		public uint baseArrayLayer;
		public VkImageView imageViewBinding;

		public VkVideoPictureResourceInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoReferenceSlotInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_REFERENCE_SLOT_INFO_KHR;
		public void* pNext;
		public int slotIndex;
		public VkVideoPictureResourceInfoKHR* pPictureResource;

		public VkVideoReferenceSlotInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoDecodeCapabilitiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_DECODE_CAPABILITIES_KHR;
		public void* pNext;
		public VkVideoDecodeCapabilityFlagsKHR flags;

		public VkVideoDecodeCapabilitiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoDecodeUsageInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_DECODE_USAGE_INFO_KHR;
		public void* pNext;
		public VkVideoDecodeUsageFlagsKHR videoUsageHints;

		public VkVideoDecodeUsageInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoDecodeInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_DECODE_INFO_KHR;
		public void* pNext;
		public uint flags;
		public VkBuffer srcBuffer;
		public ulong srcBufferOffset;
		public ulong srcBufferRange;
		public VkVideoPictureResourceInfoKHR dstPictureResource;
		public VkVideoReferenceSlotInfoKHR* pSetupReferenceSlot;
		public uint referenceSlotCount;
		public VkVideoReferenceSlotInfoKHR* pReferenceSlots;

		public VkVideoDecodeInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceVideoMaintenance1FeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VIDEO_MAINTENANCE_1_FEATURES_KHR;
		public void* pNext;
		public VkBool32 videoMaintenance1;

		public VkPhysicalDeviceVideoMaintenance1FeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceVideoMaintenance2FeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VIDEO_MAINTENANCE_2_FEATURES_KHR;
		public void* pNext;
		public VkBool32 videoMaintenance2;

		public VkPhysicalDeviceVideoMaintenance2FeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoInlineQueryInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_INLINE_QUERY_INFO_KHR;
		public void* pNext;
		public VkQueryPool queryPool;
		public uint firstQuery;
		public uint queryCount;

		public VkVideoInlineQueryInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoDecodeH264ProfileInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_DECODE_H264_PROFILE_INFO_KHR;
		public void* pNext;
		public IntPtr stdProfileIdc;
		public VkVideoDecodeH264PictureLayoutFlagsKHR pictureLayout;

		public VkVideoDecodeH264ProfileInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoDecodeH264CapabilitiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_DECODE_H264_CAPABILITIES_KHR;
		public void* pNext;
		public IntPtr maxLevelIdc;
		public VkOffset2D fieldOffsetGranularity;

		public VkVideoDecodeH264CapabilitiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoDecodeH264SessionParametersAddInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_DECODE_H264_SESSION_PARAMETERS_ADD_INFO_KHR;
		public void* pNext;
		public uint stdSPSCount;
		public IntPtr pStdSPSs;
		public uint stdPPSCount;
		public IntPtr pStdPPSs;

		public VkVideoDecodeH264SessionParametersAddInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoDecodeH264SessionParametersCreateInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_DECODE_H264_SESSION_PARAMETERS_CREATE_INFO_KHR;
		public void* pNext;
		public uint maxStdSPSCount;
		public uint maxStdPPSCount;
		public VkVideoDecodeH264SessionParametersAddInfoKHR* pParametersAddInfo;

		public VkVideoDecodeH264SessionParametersCreateInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoDecodeH264InlineSessionParametersInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_DECODE_H264_INLINE_SESSION_PARAMETERS_INFO_KHR;
		public void* pNext;
		public IntPtr pStdSPS;
		public IntPtr pStdPPS;

		public VkVideoDecodeH264InlineSessionParametersInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoDecodeH264PictureInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_DECODE_H264_PICTURE_INFO_KHR;
		public void* pNext;
		public IntPtr pStdPictureInfo;
		public uint sliceCount;
		public uint* pSliceOffsets;

		public VkVideoDecodeH264PictureInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoDecodeH264DpbSlotInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_DECODE_H264_DPB_SLOT_INFO_KHR;
		public void* pNext;
		public IntPtr pStdReferenceInfo;

		public VkVideoDecodeH264DpbSlotInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoDecodeH265ProfileInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_DECODE_H265_PROFILE_INFO_KHR;
		public void* pNext;
		public IntPtr stdProfileIdc;

		public VkVideoDecodeH265ProfileInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoDecodeH265CapabilitiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_DECODE_H265_CAPABILITIES_KHR;
		public void* pNext;
		public IntPtr maxLevelIdc;

		public VkVideoDecodeH265CapabilitiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoDecodeH265SessionParametersAddInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_DECODE_H265_SESSION_PARAMETERS_ADD_INFO_KHR;
		public void* pNext;
		public uint stdVPSCount;
		public IntPtr pStdVPSs;
		public uint stdSPSCount;
		public IntPtr pStdSPSs;
		public uint stdPPSCount;
		public IntPtr pStdPPSs;

		public VkVideoDecodeH265SessionParametersAddInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoDecodeH265SessionParametersCreateInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_DECODE_H265_SESSION_PARAMETERS_CREATE_INFO_KHR;
		public void* pNext;
		public uint maxStdVPSCount;
		public uint maxStdSPSCount;
		public uint maxStdPPSCount;
		public VkVideoDecodeH265SessionParametersAddInfoKHR* pParametersAddInfo;

		public VkVideoDecodeH265SessionParametersCreateInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoDecodeH265InlineSessionParametersInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_DECODE_H265_INLINE_SESSION_PARAMETERS_INFO_KHR;
		public void* pNext;
		public IntPtr pStdVPS;
		public IntPtr pStdSPS;
		public IntPtr pStdPPS;

		public VkVideoDecodeH265InlineSessionParametersInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoDecodeH265PictureInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_DECODE_H265_PICTURE_INFO_KHR;
		public void* pNext;
		public IntPtr pStdPictureInfo;
		public uint sliceSegmentCount;
		public uint* pSliceSegmentOffsets;

		public VkVideoDecodeH265PictureInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoDecodeH265DpbSlotInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_DECODE_H265_DPB_SLOT_INFO_KHR;
		public void* pNext;
		public IntPtr pStdReferenceInfo;

		public VkVideoDecodeH265DpbSlotInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceVideoDecodeVP9FeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VIDEO_DECODE_VP9_FEATURES_KHR;
		public void* pNext;
		public VkBool32 videoDecodeVP9;

		public VkPhysicalDeviceVideoDecodeVP9FeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoDecodeVP9ProfileInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_DECODE_VP9_PROFILE_INFO_KHR;
		public void* pNext;
		public IntPtr stdProfile;

		public VkVideoDecodeVP9ProfileInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoDecodeVP9CapabilitiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_DECODE_VP9_CAPABILITIES_KHR;
		public void* pNext;
		public IntPtr maxLevel;

		public VkVideoDecodeVP9CapabilitiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoDecodeVP9PictureInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_DECODE_VP9_PICTURE_INFO_KHR;
		public void* pNext;
		public IntPtr pStdPictureInfo;
		public fixed int referenceNameSlotIndices[(int)VulkanNative.VK_MAX_VIDEO_VP9_REFERENCES_PER_FRAME_KHR];
		public uint uncompressedHeaderOffset;
		public uint compressedHeaderOffset;
		public uint tilesOffset;

		public VkVideoDecodeVP9PictureInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoDecodeAV1ProfileInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_DECODE_AV1_PROFILE_INFO_KHR;
		public void* pNext;
		public IntPtr stdProfile;
		public VkBool32 filmGrainSupport;

		public VkVideoDecodeAV1ProfileInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoDecodeAV1CapabilitiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_DECODE_AV1_CAPABILITIES_KHR;
		public void* pNext;
		public IntPtr maxLevel;

		public VkVideoDecodeAV1CapabilitiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoDecodeAV1SessionParametersCreateInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_DECODE_AV1_SESSION_PARAMETERS_CREATE_INFO_KHR;
		public void* pNext;
		public IntPtr pStdSequenceHeader;

		public VkVideoDecodeAV1SessionParametersCreateInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoDecodeAV1InlineSessionParametersInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_DECODE_AV1_INLINE_SESSION_PARAMETERS_INFO_KHR;
		public void* pNext;
		public IntPtr pStdSequenceHeader;

		public VkVideoDecodeAV1InlineSessionParametersInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoDecodeAV1PictureInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_DECODE_AV1_PICTURE_INFO_KHR;
		public void* pNext;
		public IntPtr pStdPictureInfo;
		public fixed int referenceNameSlotIndices[(int)VulkanNative.VK_MAX_VIDEO_AV1_REFERENCES_PER_FRAME_KHR];
		public uint frameHeaderOffset;
		public uint tileCount;
		public uint* pTileOffsets;
		public uint* pTileSizes;

		public VkVideoDecodeAV1PictureInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoDecodeAV1DpbSlotInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_DECODE_AV1_DPB_SLOT_INFO_KHR;
		public void* pNext;
		public IntPtr pStdReferenceInfo;

		public VkVideoDecodeAV1DpbSlotInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoSessionCreateInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_SESSION_CREATE_INFO_KHR;
		public void* pNext;
		public uint queueFamilyIndex;
		public VkVideoSessionCreateFlagsKHR flags;
		public VkVideoProfileInfoKHR* pVideoProfile;
		public VkFormat pictureFormat;
		public VkExtent2D maxCodedExtent;
		public VkFormat referencePictureFormat;
		public uint maxDpbSlots;
		public uint maxActiveReferencePictures;
		public VkExtensionProperties* pStdHeaderVersion;

		public VkVideoSessionCreateInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoSessionParametersCreateInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_SESSION_PARAMETERS_CREATE_INFO_KHR;
		public void* pNext;
		public VkVideoSessionParametersCreateFlagsKHR flags;
		public VkVideoSessionParametersKHR videoSessionParametersTemplate;
		public VkVideoSessionKHR videoSession;

		public VkVideoSessionParametersCreateInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoSessionParametersUpdateInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_SESSION_PARAMETERS_UPDATE_INFO_KHR;
		public void* pNext;
		public uint updateSequenceCount;

		public VkVideoSessionParametersUpdateInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeSessionParametersGetInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_SESSION_PARAMETERS_GET_INFO_KHR;
		public void* pNext;
		public VkVideoSessionParametersKHR videoSessionParameters;

		public VkVideoEncodeSessionParametersGetInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeSessionParametersFeedbackInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_SESSION_PARAMETERS_FEEDBACK_INFO_KHR;
		public void* pNext;
		public VkBool32 hasOverrides;

		public VkVideoEncodeSessionParametersFeedbackInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoBeginCodingInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_BEGIN_CODING_INFO_KHR;
		public void* pNext;
		public uint flags;
		public VkVideoSessionKHR videoSession;
		public VkVideoSessionParametersKHR videoSessionParameters;
		public uint referenceSlotCount;
		public VkVideoReferenceSlotInfoKHR* pReferenceSlots;

		public VkVideoBeginCodingInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEndCodingInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_END_CODING_INFO_KHR;
		public void* pNext;
		public uint flags;

		public VkVideoEndCodingInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoCodingControlInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_CODING_CONTROL_INFO_KHR;
		public void* pNext;
		public VkVideoCodingControlFlagsKHR flags;

		public VkVideoCodingControlInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeUsageInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_USAGE_INFO_KHR;
		public void* pNext;
		public VkVideoEncodeUsageFlagsKHR videoUsageHints;
		public VkVideoEncodeContentFlagsKHR videoContentHints;
		public VkVideoEncodeTuningModeKHR tuningMode;

		public VkVideoEncodeUsageInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_INFO_KHR;
		public void* pNext;
		public VkVideoEncodeFlagsKHR flags;
		public VkBuffer dstBuffer;
		public ulong dstBufferOffset;
		public ulong dstBufferRange;
		public VkVideoPictureResourceInfoKHR srcPictureResource;
		public VkVideoReferenceSlotInfoKHR* pSetupReferenceSlot;
		public uint referenceSlotCount;
		public VkVideoReferenceSlotInfoKHR* pReferenceSlots;
		public uint precedingExternallyEncodedBytes;

		public VkVideoEncodeInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeQuantizationMapInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_QUANTIZATION_MAP_INFO_KHR;
		public void* pNext;
		public VkImageView quantizationMap;
		public VkExtent2D quantizationMapExtent;

		public VkVideoEncodeQuantizationMapInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeQuantizationMapSessionParametersCreateInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_QUANTIZATION_MAP_SESSION_PARAMETERS_CREATE_INFO_KHR;
		public void* pNext;
		public VkExtent2D quantizationMapTexelSize;

		public VkVideoEncodeQuantizationMapSessionParametersCreateInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceVideoEncodeQuantizationMapFeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VIDEO_ENCODE_QUANTIZATION_MAP_FEATURES_KHR;
		public void* pNext;
		public VkBool32 videoEncodeQuantizationMap;

		public VkPhysicalDeviceVideoEncodeQuantizationMapFeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkQueryPoolVideoEncodeFeedbackCreateInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_QUERY_POOL_VIDEO_ENCODE_FEEDBACK_CREATE_INFO_KHR;
		public void* pNext;
		public VkVideoEncodeFeedbackFlagsKHR encodeFeedbackFlags;

		public VkQueryPoolVideoEncodeFeedbackCreateInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeQualityLevelInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_QUALITY_LEVEL_INFO_KHR;
		public void* pNext;
		public uint qualityLevel;

		public VkVideoEncodeQualityLevelInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceVideoEncodeQualityLevelInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VIDEO_ENCODE_QUALITY_LEVEL_INFO_KHR;
		public void* pNext;
		public VkVideoProfileInfoKHR* pVideoProfile;
		public uint qualityLevel;

		public VkPhysicalDeviceVideoEncodeQualityLevelInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeQualityLevelPropertiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_QUALITY_LEVEL_PROPERTIES_KHR;
		public void* pNext;
		public VkVideoEncodeRateControlModeFlagsKHR preferredRateControlMode;
		public uint preferredRateControlLayerCount;

		public VkVideoEncodeQualityLevelPropertiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeRateControlInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_RATE_CONTROL_INFO_KHR;
		public void* pNext;
		public uint flags;
		public VkVideoEncodeRateControlModeFlagsKHR rateControlMode;
		public uint layerCount;
		public VkVideoEncodeRateControlLayerInfoKHR* pLayers;
		public uint virtualBufferSizeInMs;
		public uint initialVirtualBufferSizeInMs;

		public VkVideoEncodeRateControlInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeRateControlLayerInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_RATE_CONTROL_LAYER_INFO_KHR;
		public void* pNext;
		public ulong averageBitrate;
		public ulong maxBitrate;
		public uint frameRateNumerator;
		public uint frameRateDenominator;

		public VkVideoEncodeRateControlLayerInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeCapabilitiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_CAPABILITIES_KHR;
		public void* pNext;
		public VkVideoEncodeCapabilityFlagsKHR flags;
		public VkVideoEncodeRateControlModeFlagsKHR rateControlModes;
		public uint maxRateControlLayers;
		public ulong maxBitrate;
		public uint maxQualityLevels;
		public VkExtent2D encodeInputPictureGranularity;
		public VkVideoEncodeFeedbackFlagsKHR supportedEncodeFeedbackFlags;

		public VkVideoEncodeCapabilitiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceVideoEncodeFeedback2FeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VIDEO_ENCODE_FEEDBACK_2_FEATURES_KHR;
		public void* pNext;
		public VkBool32 videoEncodeFeedback2;

		public VkPhysicalDeviceVideoEncodeFeedback2FeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeFeedback2CapabilitiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_FEEDBACK_2_CAPABILITIES_KHR;
		public void* pNext;
		public uint maxPerPartitionFeedbackEntries;
		public VkVideoEncodePerPartitionFeedbackFlagsKHR supportedPerPartitionEncodeFeedbackFlags;

		public VkVideoEncodeFeedback2CapabilitiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkQueryPoolVideoEncodePerPartitionFeedbackCreateInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_QUERY_POOL_VIDEO_ENCODE_PER_PARTITION_FEEDBACK_CREATE_INFO_KHR;
		public void* pNext;
		public uint maxPerPartitionFeedbackEntries;
		public VkVideoEncodePerPartitionFeedbackFlagsKHR perPartitionEncodeFeedbackFlags;

		public VkQueryPoolVideoEncodePerPartitionFeedbackCreateInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeH264CapabilitiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_H264_CAPABILITIES_KHR;
		public void* pNext;
		public VkVideoEncodeH264CapabilityFlagsKHR flags;
		public IntPtr maxLevelIdc;
		public uint maxSliceCount;
		public uint maxPPictureL0ReferenceCount;
		public uint maxBPictureL0ReferenceCount;
		public uint maxL1ReferenceCount;
		public uint maxTemporalLayerCount;
		public VkBool32 expectDyadicTemporalLayerPattern;
		public int minQp;
		public int maxQp;
		public VkBool32 prefersGopRemainingFrames;
		public VkBool32 requiresGopRemainingFrames;
		public VkVideoEncodeH264StdFlagsKHR stdSyntaxFlags;

		public VkVideoEncodeH264CapabilitiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeH264QualityLevelPropertiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_H264_QUALITY_LEVEL_PROPERTIES_KHR;
		public void* pNext;
		public VkVideoEncodeH264RateControlFlagsKHR preferredRateControlFlags;
		public uint preferredGopFrameCount;
		public uint preferredIdrPeriod;
		public uint preferredConsecutiveBFrameCount;
		public uint preferredTemporalLayerCount;
		public VkVideoEncodeH264QpKHR preferredConstantQp;
		public uint preferredMaxL0ReferenceCount;
		public uint preferredMaxL1ReferenceCount;
		public VkBool32 preferredStdEntropyCodingModeFlag;

		public VkVideoEncodeH264QualityLevelPropertiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeH264SessionCreateInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_H264_SESSION_CREATE_INFO_KHR;
		public void* pNext;
		public VkBool32 useMaxLevelIdc;
		public IntPtr maxLevelIdc;

		public VkVideoEncodeH264SessionCreateInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeH264SessionParametersAddInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_H264_SESSION_PARAMETERS_ADD_INFO_KHR;
		public void* pNext;
		public uint stdSPSCount;
		public IntPtr pStdSPSs;
		public uint stdPPSCount;
		public IntPtr pStdPPSs;

		public VkVideoEncodeH264SessionParametersAddInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeH264SessionParametersCreateInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_H264_SESSION_PARAMETERS_CREATE_INFO_KHR;
		public void* pNext;
		public uint maxStdSPSCount;
		public uint maxStdPPSCount;
		public VkVideoEncodeH264SessionParametersAddInfoKHR* pParametersAddInfo;

		public VkVideoEncodeH264SessionParametersCreateInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeH264SessionParametersGetInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_H264_SESSION_PARAMETERS_GET_INFO_KHR;
		public void* pNext;
		public VkBool32 writeStdSPS;
		public VkBool32 writeStdPPS;
		public uint stdSPSId;
		public uint stdPPSId;

		public VkVideoEncodeH264SessionParametersGetInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeH264SessionParametersFeedbackInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_H264_SESSION_PARAMETERS_FEEDBACK_INFO_KHR;
		public void* pNext;
		public VkBool32 hasStdSPSOverrides;
		public VkBool32 hasStdPPSOverrides;

		public VkVideoEncodeH264SessionParametersFeedbackInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeH264DpbSlotInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_H264_DPB_SLOT_INFO_KHR;
		public void* pNext;
		public IntPtr pStdReferenceInfo;

		public VkVideoEncodeH264DpbSlotInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeH264PictureInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_H264_PICTURE_INFO_KHR;
		public void* pNext;
		public uint naluSliceEntryCount;
		public VkVideoEncodeH264NaluSliceInfoKHR* pNaluSliceEntries;
		public IntPtr pStdPictureInfo;
		public VkBool32 generatePrefixNalu;

		public VkVideoEncodeH264PictureInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeH264ProfileInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_H264_PROFILE_INFO_KHR;
		public void* pNext;
		public IntPtr stdProfileIdc;

		public VkVideoEncodeH264ProfileInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeH264NaluSliceInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_H264_NALU_SLICE_INFO_KHR;
		public void* pNext;
		public int constantQp;
		public IntPtr pStdSliceHeader;

		public VkVideoEncodeH264NaluSliceInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeH264RateControlInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_H264_RATE_CONTROL_INFO_KHR;
		public void* pNext;
		public VkVideoEncodeH264RateControlFlagsKHR flags;
		public uint gopFrameCount;
		public uint idrPeriod;
		public uint consecutiveBFrameCount;
		public uint temporalLayerCount;

		public VkVideoEncodeH264RateControlInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeH264QpKHR
	{
		public int qpI;
		public int qpP;
		public int qpB;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeH264FrameSizeKHR
	{
		public uint frameISize;
		public uint framePSize;
		public uint frameBSize;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeH264GopRemainingFrameInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_H264_GOP_REMAINING_FRAME_INFO_KHR;
		public void* pNext;
		public VkBool32 useGopRemainingFrames;
		public uint gopRemainingI;
		public uint gopRemainingP;
		public uint gopRemainingB;

		public VkVideoEncodeH264GopRemainingFrameInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeH264RateControlLayerInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_H264_RATE_CONTROL_LAYER_INFO_KHR;
		public void* pNext;
		public VkBool32 useMinQp;
		public VkVideoEncodeH264QpKHR minQp;
		public VkBool32 useMaxQp;
		public VkVideoEncodeH264QpKHR maxQp;
		public VkBool32 useMaxFrameSize;
		public VkVideoEncodeH264FrameSizeKHR maxFrameSize;

		public VkVideoEncodeH264RateControlLayerInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeH265CapabilitiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_H265_CAPABILITIES_KHR;
		public void* pNext;
		public VkVideoEncodeH265CapabilityFlagsKHR flags;
		public IntPtr maxLevelIdc;
		public uint maxSliceSegmentCount;
		public VkExtent2D maxTiles;
		public VkVideoEncodeH265CtbSizeFlagsKHR ctbSizes;
		public VkVideoEncodeH265TransformBlockSizeFlagsKHR transformBlockSizes;
		public uint maxPPictureL0ReferenceCount;
		public uint maxBPictureL0ReferenceCount;
		public uint maxL1ReferenceCount;
		public uint maxSubLayerCount;
		public VkBool32 expectDyadicTemporalSubLayerPattern;
		public int minQp;
		public int maxQp;
		public VkBool32 prefersGopRemainingFrames;
		public VkBool32 requiresGopRemainingFrames;
		public VkVideoEncodeH265StdFlagsKHR stdSyntaxFlags;

		public VkVideoEncodeH265CapabilitiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeH265QualityLevelPropertiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_H265_QUALITY_LEVEL_PROPERTIES_KHR;
		public void* pNext;
		public VkVideoEncodeH265RateControlFlagsKHR preferredRateControlFlags;
		public uint preferredGopFrameCount;
		public uint preferredIdrPeriod;
		public uint preferredConsecutiveBFrameCount;
		public uint preferredSubLayerCount;
		public VkVideoEncodeH265QpKHR preferredConstantQp;
		public uint preferredMaxL0ReferenceCount;
		public uint preferredMaxL1ReferenceCount;

		public VkVideoEncodeH265QualityLevelPropertiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeH265SessionCreateInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_H265_SESSION_CREATE_INFO_KHR;
		public void* pNext;
		public VkBool32 useMaxLevelIdc;
		public IntPtr maxLevelIdc;

		public VkVideoEncodeH265SessionCreateInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeH265SessionParametersAddInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_H265_SESSION_PARAMETERS_ADD_INFO_KHR;
		public void* pNext;
		public uint stdVPSCount;
		public IntPtr pStdVPSs;
		public uint stdSPSCount;
		public IntPtr pStdSPSs;
		public uint stdPPSCount;
		public IntPtr pStdPPSs;

		public VkVideoEncodeH265SessionParametersAddInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeH265SessionParametersCreateInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_H265_SESSION_PARAMETERS_CREATE_INFO_KHR;
		public void* pNext;
		public uint maxStdVPSCount;
		public uint maxStdSPSCount;
		public uint maxStdPPSCount;
		public VkVideoEncodeH265SessionParametersAddInfoKHR* pParametersAddInfo;

		public VkVideoEncodeH265SessionParametersCreateInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeH265SessionParametersGetInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_H265_SESSION_PARAMETERS_GET_INFO_KHR;
		public void* pNext;
		public VkBool32 writeStdVPS;
		public VkBool32 writeStdSPS;
		public VkBool32 writeStdPPS;
		public uint stdVPSId;
		public uint stdSPSId;
		public uint stdPPSId;

		public VkVideoEncodeH265SessionParametersGetInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeH265SessionParametersFeedbackInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_H265_SESSION_PARAMETERS_FEEDBACK_INFO_KHR;
		public void* pNext;
		public VkBool32 hasStdVPSOverrides;
		public VkBool32 hasStdSPSOverrides;
		public VkBool32 hasStdPPSOverrides;

		public VkVideoEncodeH265SessionParametersFeedbackInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeH265PictureInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_H265_PICTURE_INFO_KHR;
		public void* pNext;
		public uint naluSliceSegmentEntryCount;
		public VkVideoEncodeH265NaluSliceSegmentInfoKHR* pNaluSliceSegmentEntries;
		public IntPtr pStdPictureInfo;

		public VkVideoEncodeH265PictureInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeH265NaluSliceSegmentInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_H265_NALU_SLICE_SEGMENT_INFO_KHR;
		public void* pNext;
		public int constantQp;
		public IntPtr pStdSliceSegmentHeader;

		public VkVideoEncodeH265NaluSliceSegmentInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeH265RateControlInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_H265_RATE_CONTROL_INFO_KHR;
		public void* pNext;
		public VkVideoEncodeH265RateControlFlagsKHR flags;
		public uint gopFrameCount;
		public uint idrPeriod;
		public uint consecutiveBFrameCount;
		public uint subLayerCount;

		public VkVideoEncodeH265RateControlInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeH265QpKHR
	{
		public int qpI;
		public int qpP;
		public int qpB;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeH265FrameSizeKHR
	{
		public uint frameISize;
		public uint framePSize;
		public uint frameBSize;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeH265GopRemainingFrameInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_H265_GOP_REMAINING_FRAME_INFO_KHR;
		public void* pNext;
		public VkBool32 useGopRemainingFrames;
		public uint gopRemainingI;
		public uint gopRemainingP;
		public uint gopRemainingB;

		public VkVideoEncodeH265GopRemainingFrameInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeH265RateControlLayerInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_H265_RATE_CONTROL_LAYER_INFO_KHR;
		public void* pNext;
		public VkBool32 useMinQp;
		public VkVideoEncodeH265QpKHR minQp;
		public VkBool32 useMaxQp;
		public VkVideoEncodeH265QpKHR maxQp;
		public VkBool32 useMaxFrameSize;
		public VkVideoEncodeH265FrameSizeKHR maxFrameSize;

		public VkVideoEncodeH265RateControlLayerInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeH265ProfileInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_H265_PROFILE_INFO_KHR;
		public void* pNext;
		public IntPtr stdProfileIdc;

		public VkVideoEncodeH265ProfileInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeH265DpbSlotInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_H265_DPB_SLOT_INFO_KHR;
		public void* pNext;
		public IntPtr pStdReferenceInfo;

		public VkVideoEncodeH265DpbSlotInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeAV1CapabilitiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_AV1_CAPABILITIES_KHR;
		public void* pNext;
		public VkVideoEncodeAV1CapabilityFlagsKHR flags;
		public IntPtr maxLevel;
		public VkExtent2D codedPictureAlignment;
		public VkExtent2D maxTiles;
		public VkExtent2D minTileSize;
		public VkExtent2D maxTileSize;
		public VkVideoEncodeAV1SuperblockSizeFlagsKHR superblockSizes;
		public uint maxSingleReferenceCount;
		public uint singleReferenceNameMask;
		public uint maxUnidirectionalCompoundReferenceCount;
		public uint maxUnidirectionalCompoundGroup1ReferenceCount;
		public uint unidirectionalCompoundReferenceNameMask;
		public uint maxBidirectionalCompoundReferenceCount;
		public uint maxBidirectionalCompoundGroup1ReferenceCount;
		public uint maxBidirectionalCompoundGroup2ReferenceCount;
		public uint bidirectionalCompoundReferenceNameMask;
		public uint maxTemporalLayerCount;
		public uint maxSpatialLayerCount;
		public uint maxOperatingPoints;
		public uint minQIndex;
		public uint maxQIndex;
		public VkBool32 prefersGopRemainingFrames;
		public VkBool32 requiresGopRemainingFrames;
		public VkVideoEncodeAV1StdFlagsKHR stdSyntaxFlags;

		public VkVideoEncodeAV1CapabilitiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeAV1QualityLevelPropertiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_AV1_QUALITY_LEVEL_PROPERTIES_KHR;
		public void* pNext;
		public VkVideoEncodeAV1RateControlFlagsKHR preferredRateControlFlags;
		public uint preferredGopFrameCount;
		public uint preferredKeyFramePeriod;
		public uint preferredConsecutiveBipredictiveFrameCount;
		public uint preferredTemporalLayerCount;
		public VkVideoEncodeAV1QIndexKHR preferredConstantQIndex;
		public uint preferredMaxSingleReferenceCount;
		public uint preferredSingleReferenceNameMask;
		public uint preferredMaxUnidirectionalCompoundReferenceCount;
		public uint preferredMaxUnidirectionalCompoundGroup1ReferenceCount;
		public uint preferredUnidirectionalCompoundReferenceNameMask;
		public uint preferredMaxBidirectionalCompoundReferenceCount;
		public uint preferredMaxBidirectionalCompoundGroup1ReferenceCount;
		public uint preferredMaxBidirectionalCompoundGroup2ReferenceCount;
		public uint preferredBidirectionalCompoundReferenceNameMask;

		public VkVideoEncodeAV1QualityLevelPropertiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceVideoEncodeAV1FeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VIDEO_ENCODE_AV1_FEATURES_KHR;
		public void* pNext;
		public VkBool32 videoEncodeAV1;

		public VkPhysicalDeviceVideoEncodeAV1FeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeAV1SessionCreateInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_AV1_SESSION_CREATE_INFO_KHR;
		public void* pNext;
		public VkBool32 useMaxLevel;
		public IntPtr maxLevel;

		public VkVideoEncodeAV1SessionCreateInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeAV1SessionParametersCreateInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_AV1_SESSION_PARAMETERS_CREATE_INFO_KHR;
		public void* pNext;
		public IntPtr pStdSequenceHeader;
		public IntPtr pStdDecoderModelInfo;
		public uint stdOperatingPointCount;
		public IntPtr pStdOperatingPoints;

		public VkVideoEncodeAV1SessionParametersCreateInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeAV1DpbSlotInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_AV1_DPB_SLOT_INFO_KHR;
		public void* pNext;
		public IntPtr pStdReferenceInfo;

		public VkVideoEncodeAV1DpbSlotInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeAV1PictureInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_AV1_PICTURE_INFO_KHR;
		public void* pNext;
		public VkVideoEncodeAV1PredictionModeKHR predictionMode;
		public VkVideoEncodeAV1RateControlGroupKHR rateControlGroup;
		public uint constantQIndex;
		public IntPtr pStdPictureInfo;
		public fixed int referenceNameSlotIndices[(int)VulkanNative.VK_MAX_VIDEO_AV1_REFERENCES_PER_FRAME_KHR];
		public VkBool32 primaryReferenceCdfOnly;
		public VkBool32 generateObuExtensionHeader;

		public VkVideoEncodeAV1PictureInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeAV1ProfileInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_AV1_PROFILE_INFO_KHR;
		public void* pNext;
		public IntPtr stdProfile;

		public VkVideoEncodeAV1ProfileInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeAV1RateControlInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_AV1_RATE_CONTROL_INFO_KHR;
		public void* pNext;
		public VkVideoEncodeAV1RateControlFlagsKHR flags;
		public uint gopFrameCount;
		public uint keyFramePeriod;
		public uint consecutiveBipredictiveFrameCount;
		public uint temporalLayerCount;

		public VkVideoEncodeAV1RateControlInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeAV1QIndexKHR
	{
		public uint intraQIndex;
		public uint predictiveQIndex;
		public uint bipredictiveQIndex;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeAV1FrameSizeKHR
	{
		public uint intraFrameSize;
		public uint predictiveFrameSize;
		public uint bipredictiveFrameSize;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeAV1GopRemainingFrameInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_AV1_GOP_REMAINING_FRAME_INFO_KHR;
		public void* pNext;
		public VkBool32 useGopRemainingFrames;
		public uint gopRemainingIntra;
		public uint gopRemainingPredictive;
		public uint gopRemainingBipredictive;

		public VkVideoEncodeAV1GopRemainingFrameInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeAV1RateControlLayerInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_AV1_RATE_CONTROL_LAYER_INFO_KHR;
		public void* pNext;
		public VkBool32 useMinQIndex;
		public VkVideoEncodeAV1QIndexKHR minQIndex;
		public VkBool32 useMaxQIndex;
		public VkVideoEncodeAV1QIndexKHR maxQIndex;
		public VkBool32 useMaxFrameSize;
		public VkVideoEncodeAV1FrameSizeKHR maxFrameSize;

		public VkVideoEncodeAV1RateControlLayerInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceInheritedViewportScissorFeaturesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_INHERITED_VIEWPORT_SCISSOR_FEATURES_NV;
		public void* pNext;
		public VkBool32 inheritedViewportScissor2D;

		public VkPhysicalDeviceInheritedViewportScissorFeaturesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCommandBufferInheritanceViewportScissorInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_COMMAND_BUFFER_INHERITANCE_VIEWPORT_SCISSOR_INFO_NV;
		public void* pNext;
		public VkBool32 viewportScissor2D;
		public uint viewportDepthCount;
		public VkViewport* pViewportDepths;

		public VkCommandBufferInheritanceViewportScissorInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceYcbcr2Plane444FormatsFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_YCBCR_2_PLANE_444_FORMATS_FEATURES_EXT;
		public void* pNext;
		public VkBool32 ycbcr2plane444Formats;

		public VkPhysicalDeviceYcbcr2Plane444FormatsFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceProvokingVertexFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PROVOKING_VERTEX_FEATURES_EXT;
		public void* pNext;
		public VkBool32 provokingVertexLast;
		public VkBool32 transformFeedbackPreservesProvokingVertex;

		public VkPhysicalDeviceProvokingVertexFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceProvokingVertexPropertiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PROVOKING_VERTEX_PROPERTIES_EXT;
		public void* pNext;
		public VkBool32 provokingVertexModePerPipeline;
		public VkBool32 transformFeedbackPreservesTriangleFanProvokingVertex;

		public VkPhysicalDeviceProvokingVertexPropertiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineRasterizationProvokingVertexStateCreateInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_RASTERIZATION_PROVOKING_VERTEX_STATE_CREATE_INFO_EXT;
		public void* pNext;
		public VkProvokingVertexModeEXT provokingVertexMode;

		public VkPipelineRasterizationProvokingVertexStateCreateInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeIntraRefreshCapabilitiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_INTRA_REFRESH_CAPABILITIES_KHR;
		public void* pNext;
		public VkVideoEncodeIntraRefreshModeFlagsKHR intraRefreshModes;
		public uint maxIntraRefreshCycleDuration;
		public uint maxIntraRefreshActiveReferencePictures;
		public VkBool32 partitionIndependentIntraRefreshRegions;
		public VkBool32 nonRectangularIntraRefreshRegions;

		public VkVideoEncodeIntraRefreshCapabilitiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeSessionIntraRefreshCreateInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_SESSION_INTRA_REFRESH_CREATE_INFO_KHR;
		public void* pNext;
		public VkVideoEncodeIntraRefreshModeFlagsKHR intraRefreshMode;

		public VkVideoEncodeSessionIntraRefreshCreateInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeIntraRefreshInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_INTRA_REFRESH_INFO_KHR;
		public void* pNext;
		public uint intraRefreshCycleDuration;
		public uint intraRefreshIndex;

		public VkVideoEncodeIntraRefreshInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoReferenceIntraRefreshInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_REFERENCE_INTRA_REFRESH_INFO_KHR;
		public void* pNext;
		public uint dirtyIntraRefreshRegions;

		public VkVideoReferenceIntraRefreshInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceVideoEncodeIntraRefreshFeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VIDEO_ENCODE_INTRA_REFRESH_FEATURES_KHR;
		public void* pNext;
		public VkBool32 videoEncodeIntraRefresh;

		public VkPhysicalDeviceVideoEncodeIntraRefreshFeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCuModuleCreateInfoNVX
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_CU_MODULE_CREATE_INFO_NVX;
		public void* pNext;
		public UIntPtr dataSize;
		public void* pData;

		public VkCuModuleCreateInfoNVX()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCuModuleTexturingModeCreateInfoNVX
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_CU_MODULE_TEXTURING_MODE_CREATE_INFO_NVX;
		public void* pNext;
		public VkBool32 use64bitTexturing;

		public VkCuModuleTexturingModeCreateInfoNVX()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCuFunctionCreateInfoNVX
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_CU_FUNCTION_CREATE_INFO_NVX;
		public void* pNext;
		public VkCuModuleNVX module;
		public byte* pName;

		public VkCuFunctionCreateInfoNVX()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCuLaunchInfoNVX
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_CU_LAUNCH_INFO_NVX;
		public void* pNext;
		public VkCuFunctionNVX function;
		public uint gridDimX;
		public uint gridDimY;
		public uint gridDimZ;
		public uint blockDimX;
		public uint blockDimY;
		public uint blockDimZ;
		public uint sharedMemBytes;
		public UIntPtr paramCount;
		public void* pParams;
		public UIntPtr extraCount;
		public void* pExtras;

		public VkCuLaunchInfoNVX()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceDescriptorBufferFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DESCRIPTOR_BUFFER_FEATURES_EXT;
		public void* pNext;
		public VkBool32 descriptorBuffer;
		public VkBool32 descriptorBufferCaptureReplay;
		public VkBool32 descriptorBufferImageLayoutIgnored;
		public VkBool32 descriptorBufferPushDescriptors;

		public VkPhysicalDeviceDescriptorBufferFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceDescriptorBufferPropertiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DESCRIPTOR_BUFFER_PROPERTIES_EXT;
		public void* pNext;
		public VkBool32 combinedImageSamplerDescriptorSingleArray;
		public VkBool32 bufferlessPushDescriptors;
		public VkBool32 allowSamplerImageViewPostSubmitCreation;
		public ulong descriptorBufferOffsetAlignment;
		public uint maxDescriptorBufferBindings;
		public uint maxResourceDescriptorBufferBindings;
		public uint maxSamplerDescriptorBufferBindings;
		public uint maxEmbeddedImmutableSamplerBindings;
		public uint maxEmbeddedImmutableSamplers;
		public UIntPtr bufferCaptureReplayDescriptorDataSize;
		public UIntPtr imageCaptureReplayDescriptorDataSize;
		public UIntPtr imageViewCaptureReplayDescriptorDataSize;
		public UIntPtr samplerCaptureReplayDescriptorDataSize;
		public UIntPtr accelerationStructureCaptureReplayDescriptorDataSize;
		public UIntPtr samplerDescriptorSize;
		public UIntPtr combinedImageSamplerDescriptorSize;
		public UIntPtr sampledImageDescriptorSize;
		public UIntPtr storageImageDescriptorSize;
		public UIntPtr uniformTexelBufferDescriptorSize;
		public UIntPtr robustUniformTexelBufferDescriptorSize;
		public UIntPtr storageTexelBufferDescriptorSize;
		public UIntPtr robustStorageTexelBufferDescriptorSize;
		public UIntPtr uniformBufferDescriptorSize;
		public UIntPtr robustUniformBufferDescriptorSize;
		public UIntPtr storageBufferDescriptorSize;
		public UIntPtr robustStorageBufferDescriptorSize;
		public UIntPtr inputAttachmentDescriptorSize;
		public UIntPtr accelerationStructureDescriptorSize;
		public ulong maxSamplerDescriptorBufferRange;
		public ulong maxResourceDescriptorBufferRange;
		public ulong samplerDescriptorBufferAddressSpaceSize;
		public ulong resourceDescriptorBufferAddressSpaceSize;
		public ulong descriptorBufferAddressSpaceSize;

		public VkPhysicalDeviceDescriptorBufferPropertiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceDescriptorBufferDensityMapPropertiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DESCRIPTOR_BUFFER_DENSITY_MAP_PROPERTIES_EXT;
		public void* pNext;
		public UIntPtr combinedImageSamplerDensityMapDescriptorSize;

		public VkPhysicalDeviceDescriptorBufferDensityMapPropertiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDescriptorAddressInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DESCRIPTOR_ADDRESS_INFO_EXT;
		public void* pNext;
		public ulong address;
		public ulong range;
		public VkFormat format;

		public VkDescriptorAddressInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDescriptorBufferBindingInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DESCRIPTOR_BUFFER_BINDING_INFO_EXT;
		public void* pNext;
		public ulong address;
		public VkBufferUsageFlags usage;

		public VkDescriptorBufferBindingInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDescriptorBufferBindingPushDescriptorBufferHandleEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DESCRIPTOR_BUFFER_BINDING_PUSH_DESCRIPTOR_BUFFER_HANDLE_EXT;
		public void* pNext;
		public VkBuffer buffer;

		public VkDescriptorBufferBindingPushDescriptorBufferHandleEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDescriptorGetInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DESCRIPTOR_GET_INFO_EXT;
		public void* pNext;
		public VkDescriptorType type;
		public VkDescriptorDataEXT data;

		public VkDescriptorGetInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBufferCaptureDescriptorDataInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_BUFFER_CAPTURE_DESCRIPTOR_DATA_INFO_EXT;
		public void* pNext;
		public VkBuffer buffer;

		public VkBufferCaptureDescriptorDataInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageCaptureDescriptorDataInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMAGE_CAPTURE_DESCRIPTOR_DATA_INFO_EXT;
		public void* pNext;
		public VkImage image;

		public VkImageCaptureDescriptorDataInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageViewCaptureDescriptorDataInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMAGE_VIEW_CAPTURE_DESCRIPTOR_DATA_INFO_EXT;
		public void* pNext;
		public VkImageView imageView;

		public VkImageViewCaptureDescriptorDataInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSamplerCaptureDescriptorDataInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SAMPLER_CAPTURE_DESCRIPTOR_DATA_INFO_EXT;
		public void* pNext;
		public VkSampler sampler;

		public VkSamplerCaptureDescriptorDataInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAccelerationStructureCaptureDescriptorDataInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_ACCELERATION_STRUCTURE_CAPTURE_DESCRIPTOR_DATA_INFO_EXT;
		public void* pNext;
		public VkAccelerationStructureKHR accelerationStructure;
		public VkAccelerationStructureNV accelerationStructureNV;

		public VkAccelerationStructureCaptureDescriptorDataInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkOpaqueCaptureDescriptorDataCreateInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_OPAQUE_CAPTURE_DESCRIPTOR_DATA_CREATE_INFO_EXT;
		public void* pNext;
		public void* opaqueCaptureDescriptorData;

		public VkOpaqueCaptureDescriptorDataCreateInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderIntegerDotProductFeatures
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_INTEGER_DOT_PRODUCT_FEATURES;
		public void* pNext;
		public VkBool32 shaderIntegerDotProduct;

		public VkPhysicalDeviceShaderIntegerDotProductFeatures()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderIntegerDotProductProperties
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_INTEGER_DOT_PRODUCT_PROPERTIES;
		public void* pNext;
		public VkBool32 integerDotProduct8BitUnsignedAccelerated;
		public VkBool32 integerDotProduct8BitSignedAccelerated;
		public VkBool32 integerDotProduct8BitMixedSignednessAccelerated;
		public VkBool32 integerDotProduct4x8BitPackedUnsignedAccelerated;
		public VkBool32 integerDotProduct4x8BitPackedSignedAccelerated;
		public VkBool32 integerDotProduct4x8BitPackedMixedSignednessAccelerated;
		public VkBool32 integerDotProduct16BitUnsignedAccelerated;
		public VkBool32 integerDotProduct16BitSignedAccelerated;
		public VkBool32 integerDotProduct16BitMixedSignednessAccelerated;
		public VkBool32 integerDotProduct32BitUnsignedAccelerated;
		public VkBool32 integerDotProduct32BitSignedAccelerated;
		public VkBool32 integerDotProduct32BitMixedSignednessAccelerated;
		public VkBool32 integerDotProduct64BitUnsignedAccelerated;
		public VkBool32 integerDotProduct64BitSignedAccelerated;
		public VkBool32 integerDotProduct64BitMixedSignednessAccelerated;
		public VkBool32 integerDotProductAccumulatingSaturating8BitUnsignedAccelerated;
		public VkBool32 integerDotProductAccumulatingSaturating8BitSignedAccelerated;
		public VkBool32 integerDotProductAccumulatingSaturating8BitMixedSignednessAccelerated;
		public VkBool32 integerDotProductAccumulatingSaturating4x8BitPackedUnsignedAccelerated;
		public VkBool32 integerDotProductAccumulatingSaturating4x8BitPackedSignedAccelerated;
		public VkBool32 integerDotProductAccumulatingSaturating4x8BitPackedMixedSignednessAccelerated;
		public VkBool32 integerDotProductAccumulatingSaturating16BitUnsignedAccelerated;
		public VkBool32 integerDotProductAccumulatingSaturating16BitSignedAccelerated;
		public VkBool32 integerDotProductAccumulatingSaturating16BitMixedSignednessAccelerated;
		public VkBool32 integerDotProductAccumulatingSaturating32BitUnsignedAccelerated;
		public VkBool32 integerDotProductAccumulatingSaturating32BitSignedAccelerated;
		public VkBool32 integerDotProductAccumulatingSaturating32BitMixedSignednessAccelerated;
		public VkBool32 integerDotProductAccumulatingSaturating64BitUnsignedAccelerated;
		public VkBool32 integerDotProductAccumulatingSaturating64BitSignedAccelerated;
		public VkBool32 integerDotProductAccumulatingSaturating64BitMixedSignednessAccelerated;

		public VkPhysicalDeviceShaderIntegerDotProductProperties()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceDrmPropertiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DRM_PROPERTIES_EXT;
		public void* pNext;
		public VkBool32 hasPrimary;
		public VkBool32 hasRender;
		public long primaryMajor;
		public long primaryMinor;
		public long renderMajor;
		public long renderMinor;

		public VkPhysicalDeviceDrmPropertiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceFragmentShaderBarycentricFeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_FRAGMENT_SHADER_BARYCENTRIC_FEATURES_KHR;
		public void* pNext;
		public VkBool32 fragmentShaderBarycentric;

		public VkPhysicalDeviceFragmentShaderBarycentricFeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceFragmentShaderBarycentricPropertiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_FRAGMENT_SHADER_BARYCENTRIC_PROPERTIES_KHR;
		public void* pNext;
		public VkBool32 triStripVertexOrderIndependentOfProvokingVertex;

		public VkPhysicalDeviceFragmentShaderBarycentricPropertiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderFmaFeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_FMA_FEATURES_KHR;
		public void* pNext;
		public VkBool32 shaderFmaFloat16;
		public VkBool32 shaderFmaFloat32;
		public VkBool32 shaderFmaFloat64;

		public VkPhysicalDeviceShaderFmaFeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceRayTracingMotionBlurFeaturesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_RAY_TRACING_MOTION_BLUR_FEATURES_NV;
		public void* pNext;
		public VkBool32 rayTracingMotionBlur;
		public VkBool32 rayTracingMotionBlurPipelineTraceRaysIndirect;

		public VkPhysicalDeviceRayTracingMotionBlurFeaturesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceRayTracingValidationFeaturesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_RAY_TRACING_VALIDATION_FEATURES_NV;
		public void* pNext;
		public VkBool32 rayTracingValidation;

		public VkPhysicalDeviceRayTracingValidationFeaturesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceRayTracingLinearSweptSpheresFeaturesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_RAY_TRACING_LINEAR_SWEPT_SPHERES_FEATURES_NV;
		public void* pNext;
		public VkBool32 spheres;
		public VkBool32 linearSweptSpheres;

		public VkPhysicalDeviceRayTracingLinearSweptSpheresFeaturesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAccelerationStructureGeometryMotionTrianglesDataNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_ACCELERATION_STRUCTURE_GEOMETRY_MOTION_TRIANGLES_DATA_NV;
		public void* pNext;
		public VkDeviceOrHostAddressConstKHR vertexData;

		public VkAccelerationStructureGeometryMotionTrianglesDataNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAccelerationStructureMotionInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_ACCELERATION_STRUCTURE_MOTION_INFO_NV;
		public void* pNext;
		public uint maxInstances;
		public uint flags;

		public VkAccelerationStructureMotionInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSRTDataNV
	{
		public float sx;
		public float a;
		public float b;
		public float pvx;
		public float sy;
		public float c;
		public float pvy;
		public float sz;
		public float pvz;
		public float qx;
		public float qy;
		public float qz;
		public float qw;
		public float tx;
		public float ty;
		public float tz;
	}

	[StructLayout(LayoutKind.Explicit)]
	public unsafe partial struct VkAccelerationStructureSRTMotionInstanceNV
	{
		[FieldOffset(0)]
		public VkSRTDataNV transformT0;
		[FieldOffset(64)]
		public VkSRTDataNV transformT1;
		[FieldOffset(128)]
		public uint instanceCustomIndex;
		[FieldOffset(131)]
		public uint mask;
		[FieldOffset(132)]
		public uint instanceShaderBindingTableRecordOffset;
		[FieldOffset(135)]
		public VkGeometryInstanceFlagsKHR flags;
		[FieldOffset(136)]
		public ulong accelerationStructureReference;
	}

	[StructLayout(LayoutKind.Explicit)]
	public unsafe partial struct VkAccelerationStructureMatrixMotionInstanceNV
	{
		[FieldOffset(0)]
		public VkTransformMatrixKHR transformT0;
		[FieldOffset(48)]
		public VkTransformMatrixKHR transformT1;
		[FieldOffset(96)]
		public uint instanceCustomIndex;
		[FieldOffset(99)]
		public uint mask;
		[FieldOffset(100)]
		public uint instanceShaderBindingTableRecordOffset;
		[FieldOffset(103)]
		public VkGeometryInstanceFlagsKHR flags;
		[FieldOffset(104)]
		public ulong accelerationStructureReference;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAccelerationStructureMotionInstanceNV
	{
		public VkAccelerationStructureMotionInstanceTypeNV type;
		public uint flags;
		public VkAccelerationStructureMotionInstanceDataNV data;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMemoryGetRemoteAddressInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_MEMORY_GET_REMOTE_ADDRESS_INFO_NV;
		public void* pNext;
		public VkDeviceMemory memory;
		public VkExternalMemoryHandleTypeFlags handleType;

		public VkMemoryGetRemoteAddressInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImportMemoryBufferCollectionFUCHSIA
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMPORT_MEMORY_BUFFER_COLLECTION_FUCHSIA;
		public void* pNext;
		public VkBufferCollectionFUCHSIA collection;
		public uint index;

		public VkImportMemoryBufferCollectionFUCHSIA()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBufferCollectionImageCreateInfoFUCHSIA
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_BUFFER_COLLECTION_IMAGE_CREATE_INFO_FUCHSIA;
		public void* pNext;
		public VkBufferCollectionFUCHSIA collection;
		public uint index;

		public VkBufferCollectionImageCreateInfoFUCHSIA()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBufferCollectionBufferCreateInfoFUCHSIA
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_BUFFER_COLLECTION_BUFFER_CREATE_INFO_FUCHSIA;
		public void* pNext;
		public VkBufferCollectionFUCHSIA collection;
		public uint index;

		public VkBufferCollectionBufferCreateInfoFUCHSIA()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBufferCollectionCreateInfoFUCHSIA
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_BUFFER_COLLECTION_CREATE_INFO_FUCHSIA;
		public void* pNext;
		public IntPtr collectionToken;

		public VkBufferCollectionCreateInfoFUCHSIA()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBufferCollectionPropertiesFUCHSIA
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_BUFFER_COLLECTION_PROPERTIES_FUCHSIA;
		public void* pNext;
		public uint memoryTypeBits;
		public uint bufferCount;
		public uint createInfoIndex;
		public ulong sysmemPixelFormat;
		public VkFormatFeatureFlags formatFeatures;
		public VkSysmemColorSpaceFUCHSIA sysmemColorSpaceIndex;
		public VkComponentMapping samplerYcbcrConversionComponents;
		public VkSamplerYcbcrModelConversion suggestedYcbcrModel;
		public VkSamplerYcbcrRange suggestedYcbcrRange;
		public VkChromaLocation suggestedXChromaOffset;
		public VkChromaLocation suggestedYChromaOffset;

		public VkBufferCollectionPropertiesFUCHSIA()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBufferConstraintsInfoFUCHSIA
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_BUFFER_CONSTRAINTS_INFO_FUCHSIA;
		public void* pNext;
		public VkBufferCreateInfo createInfo;
		public VkFormatFeatureFlags requiredFormatFeatures;
		public VkBufferCollectionConstraintsInfoFUCHSIA bufferCollectionConstraints;

		public VkBufferConstraintsInfoFUCHSIA()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSysmemColorSpaceFUCHSIA
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SYSMEM_COLOR_SPACE_FUCHSIA;
		public void* pNext;
		public uint colorSpace;

		public VkSysmemColorSpaceFUCHSIA()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageFormatConstraintsInfoFUCHSIA
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMAGE_FORMAT_CONSTRAINTS_INFO_FUCHSIA;
		public void* pNext;
		public VkImageCreateInfo imageCreateInfo;
		public VkFormatFeatureFlags requiredFormatFeatures;
		public uint flags;
		public ulong sysmemPixelFormat;
		public uint colorSpaceCount;
		public VkSysmemColorSpaceFUCHSIA* pColorSpaces;

		public VkImageFormatConstraintsInfoFUCHSIA()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageConstraintsInfoFUCHSIA
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMAGE_CONSTRAINTS_INFO_FUCHSIA;
		public void* pNext;
		public uint formatConstraintsCount;
		public VkImageFormatConstraintsInfoFUCHSIA* pFormatConstraints;
		public VkBufferCollectionConstraintsInfoFUCHSIA bufferCollectionConstraints;
		public VkImageConstraintsInfoFlagsFUCHSIA flags;

		public VkImageConstraintsInfoFUCHSIA()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBufferCollectionConstraintsInfoFUCHSIA
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_BUFFER_COLLECTION_CONSTRAINTS_INFO_FUCHSIA;
		public void* pNext;
		public uint minBufferCount;
		public uint maxBufferCount;
		public uint minBufferCountForCamping;
		public uint minBufferCountForDedicatedSlack;
		public uint minBufferCountForSharedSlack;

		public VkBufferCollectionConstraintsInfoFUCHSIA()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCudaModuleCreateInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_CUDA_MODULE_CREATE_INFO_NV;
		public void* pNext;
		public UIntPtr dataSize;
		public void* pData;

		public VkCudaModuleCreateInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCudaFunctionCreateInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_CUDA_FUNCTION_CREATE_INFO_NV;
		public void* pNext;
		public VkCudaModuleNV module;
		public byte* pName;

		public VkCudaFunctionCreateInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCudaLaunchInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_CUDA_LAUNCH_INFO_NV;
		public void* pNext;
		public VkCudaFunctionNV function;
		public uint gridDimX;
		public uint gridDimY;
		public uint gridDimZ;
		public uint blockDimX;
		public uint blockDimY;
		public uint blockDimZ;
		public uint sharedMemBytes;
		public UIntPtr paramCount;
		public void* pParams;
		public UIntPtr extraCount;
		public void* pExtras;

		public VkCudaLaunchInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceRGBA10X6FormatsFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_RGBA10X6_FORMATS_FEATURES_EXT;
		public void* pNext;
		public VkBool32 formatRgba10x6WithoutYCbCrSampler;

		public VkPhysicalDeviceRGBA10X6FormatsFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkFormatProperties3
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_FORMAT_PROPERTIES_3;
		public void* pNext;
		public ulong linearTilingFeatures;
		public ulong optimalTilingFeatures;
		public ulong bufferFeatures;

		public VkFormatProperties3()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkFormatProperties4KHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_FORMAT_PROPERTIES_4_KHR;
		public void* pNext;
		public ulong linearTilingFeatures;
		public ulong optimalTilingFeatures;
		public ulong bufferFeatures;

		public VkFormatProperties4KHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDrmFormatModifierPropertiesList2EXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DRM_FORMAT_MODIFIER_PROPERTIES_LIST_2_EXT;
		public void* pNext;
		public uint drmFormatModifierCount;
		public VkDrmFormatModifierProperties2EXT* pDrmFormatModifierProperties;

		public VkDrmFormatModifierPropertiesList2EXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDrmFormatModifierProperties2EXT
	{
		public ulong drmFormatModifier;
		public uint drmFormatModifierPlaneCount;
		public ulong drmFormatModifierTilingFeatures;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAndroidHardwareBufferFormatProperties2ANDROID
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_ANDROID_HARDWARE_BUFFER_FORMAT_PROPERTIES_2_ANDROID;
		public void* pNext;
		public VkFormat format;
		public ulong externalFormat;
		public ulong formatFeatures;
		public VkComponentMapping samplerYcbcrConversionComponents;
		public VkSamplerYcbcrModelConversion suggestedYcbcrModel;
		public VkSamplerYcbcrRange suggestedYcbcrRange;
		public VkChromaLocation suggestedXChromaOffset;
		public VkChromaLocation suggestedYChromaOffset;

		public VkAndroidHardwareBufferFormatProperties2ANDROID()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineRenderingCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_RENDERING_CREATE_INFO;
		public void* pNext;
		public uint viewMask;
		public uint colorAttachmentCount;
		public VkFormat* pColorAttachmentFormats;
		public VkFormat depthAttachmentFormat;
		public VkFormat stencilAttachmentFormat;

		public VkPipelineRenderingCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkRenderingInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_RENDERING_INFO;
		public void* pNext;
		public VkRenderingFlags flags;
		public VkRect2D renderArea;
		public uint layerCount;
		public uint viewMask;
		public uint colorAttachmentCount;
		public VkRenderingAttachmentInfo* pColorAttachments;
		public VkRenderingAttachmentInfo* pDepthAttachment;
		public VkRenderingAttachmentInfo* pStencilAttachment;

		public VkRenderingInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkRenderingEndInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_RENDERING_END_INFO_KHR;
		public void* pNext;

		public VkRenderingEndInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkRenderingAttachmentInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_RENDERING_ATTACHMENT_INFO;
		public void* pNext;
		public VkImageView imageView;
		public VkImageLayout imageLayout;
		public VkResolveModeFlags resolveMode;
		public VkImageView resolveImageView;
		public VkImageLayout resolveImageLayout;
		public VkAttachmentLoadOp loadOp;
		public VkAttachmentStoreOp storeOp;
		public VkClearValue clearValue;

		public VkRenderingAttachmentInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkRenderingFragmentShadingRateAttachmentInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_RENDERING_FRAGMENT_SHADING_RATE_ATTACHMENT_INFO_KHR;
		public void* pNext;
		public VkImageView imageView;
		public VkImageLayout imageLayout;
		public VkExtent2D shadingRateAttachmentTexelSize;

		public VkRenderingFragmentShadingRateAttachmentInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkRenderingFragmentDensityMapAttachmentInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_RENDERING_FRAGMENT_DENSITY_MAP_ATTACHMENT_INFO_EXT;
		public void* pNext;
		public VkImageView imageView;
		public VkImageLayout imageLayout;

		public VkRenderingFragmentDensityMapAttachmentInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceDynamicRenderingFeatures
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DYNAMIC_RENDERING_FEATURES;
		public void* pNext;
		public VkBool32 dynamicRendering;

		public VkPhysicalDeviceDynamicRenderingFeatures()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCommandBufferInheritanceRenderingInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_COMMAND_BUFFER_INHERITANCE_RENDERING_INFO;
		public void* pNext;
		public VkRenderingFlags flags;
		public uint viewMask;
		public uint colorAttachmentCount;
		public VkFormat* pColorAttachmentFormats;
		public VkFormat depthAttachmentFormat;
		public VkFormat stencilAttachmentFormat;
		public VkSampleCountFlags rasterizationSamples;

		public VkCommandBufferInheritanceRenderingInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAttachmentSampleCountInfoAMD
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_ATTACHMENT_SAMPLE_COUNT_INFO_AMD;
		public void* pNext;
		public uint colorAttachmentCount;
		public VkSampleCountFlags* pColorAttachmentSamples;
		public VkSampleCountFlags depthStencilAttachmentSamples;

		public VkAttachmentSampleCountInfoAMD()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMultiviewPerViewAttributesInfoNVX
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_MULTIVIEW_PER_VIEW_ATTRIBUTES_INFO_NVX;
		public void* pNext;
		public VkBool32 perViewAttributes;
		public VkBool32 perViewAttributesPositionXOnly;

		public VkMultiviewPerViewAttributesInfoNVX()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceImageViewMinLodFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_IMAGE_VIEW_MIN_LOD_FEATURES_EXT;
		public void* pNext;
		public VkBool32 minLod;

		public VkPhysicalDeviceImageViewMinLodFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageViewMinLodCreateInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMAGE_VIEW_MIN_LOD_CREATE_INFO_EXT;
		public void* pNext;
		public float minLod;

		public VkImageViewMinLodCreateInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceRasterizationOrderAttachmentAccessFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_RASTERIZATION_ORDER_ATTACHMENT_ACCESS_FEATURES_EXT;
		public void* pNext;
		public VkBool32 rasterizationOrderColorAttachmentAccess;
		public VkBool32 rasterizationOrderDepthAttachmentAccess;
		public VkBool32 rasterizationOrderStencilAttachmentAccess;

		public VkPhysicalDeviceRasterizationOrderAttachmentAccessFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceLinearColorAttachmentFeaturesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_LINEAR_COLOR_ATTACHMENT_FEATURES_NV;
		public void* pNext;
		public VkBool32 linearColorAttachment;

		public VkPhysicalDeviceLinearColorAttachmentFeaturesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceGraphicsPipelineLibraryFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_GRAPHICS_PIPELINE_LIBRARY_FEATURES_EXT;
		public void* pNext;
		public VkBool32 graphicsPipelineLibrary;

		public VkPhysicalDeviceGraphicsPipelineLibraryFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDevicePipelineBinaryFeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PIPELINE_BINARY_FEATURES_KHR;
		public void* pNext;
		public VkBool32 pipelineBinaries;

		public VkPhysicalDevicePipelineBinaryFeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDevicePipelineBinaryInternalCacheControlKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEVICE_PIPELINE_BINARY_INTERNAL_CACHE_CONTROL_KHR;
		public void* pNext;
		public VkBool32 disableInternalCache;

		public VkDevicePipelineBinaryInternalCacheControlKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDevicePipelineBinaryPropertiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PIPELINE_BINARY_PROPERTIES_KHR;
		public void* pNext;
		public VkBool32 pipelineBinaryInternalCache;
		public VkBool32 pipelineBinaryInternalCacheControl;
		public VkBool32 pipelineBinaryPrefersInternalCache;
		public VkBool32 pipelineBinaryPrecompiledInternalCache;
		public VkBool32 pipelineBinaryCompressedData;

		public VkPhysicalDevicePipelineBinaryPropertiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceGraphicsPipelineLibraryPropertiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_GRAPHICS_PIPELINE_LIBRARY_PROPERTIES_EXT;
		public void* pNext;
		public VkBool32 graphicsPipelineLibraryFastLinking;
		public VkBool32 graphicsPipelineLibraryIndependentInterpolationDecoration;

		public VkPhysicalDeviceGraphicsPipelineLibraryPropertiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkGraphicsPipelineLibraryCreateInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_GRAPHICS_PIPELINE_LIBRARY_CREATE_INFO_EXT;
		public void* pNext;
		public VkGraphicsPipelineLibraryFlagsEXT flags;

		public VkGraphicsPipelineLibraryCreateInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceDataGraphNeuralAcceleratorStatisticsFeaturesARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DATA_GRAPH_NEURAL_ACCELERATOR_STATISTICS_FEATURES_ARM;
		public void* pNext;
		public VkBool32 dataGraphNeuralAcceleratorStatistics;

		public VkPhysicalDeviceDataGraphNeuralAcceleratorStatisticsFeaturesARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDataGraphPipelineNeuralStatisticsCreateInfoARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DATA_GRAPH_PIPELINE_NEURAL_STATISTICS_CREATE_INFO_ARM;
		public void* pNext;
		public VkBool32 allowNeuralStatistics;

		public VkDataGraphPipelineNeuralStatisticsCreateInfoARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDataGraphPipelineSessionNeuralStatisticsCreateInfoARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DATA_GRAPH_PIPELINE_SESSION_NEURAL_STATISTICS_CREATE_INFO_ARM;
		public void* pNext;
		public VkNeuralAcceleratorStatisticsModeARM mode;

		public VkDataGraphPipelineSessionNeuralStatisticsCreateInfoARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkTensorExplicitTilingFormatPropertiesARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_TENSOR_EXPLICIT_TILING_FORMAT_PROPERTIES_ARM;
		public void* pNext;
		public ulong brick16TilingTensorFeatures;
		public ulong brick8TilingTensorFeatures;
		public ulong brick4TilingTensorFeatures;
		public ulong blockUTilingTensorFeatures;
		public ulong blockU64kTilingTensorFeatures;

		public VkTensorExplicitTilingFormatPropertiesARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkTensorRollingBackingCreateInfoARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_TENSOR_ROLLING_BACKING_CREATE_INFO_ARM;
		public void* pNext;
		public fixed uint wraps[(int)VulkanNative.VK_MAX_TENSOR_CREATE_INFO_ROLLING_BACKING_WRAP_COUNT_ARM];

		public VkTensorRollingBackingCreateInfoARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceDescriptorSetHostMappingFeaturesVALVE
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DESCRIPTOR_SET_HOST_MAPPING_FEATURES_VALVE;
		public void* pNext;
		public VkBool32 descriptorSetHostMapping;

		public VkPhysicalDeviceDescriptorSetHostMappingFeaturesVALVE()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDescriptorSetBindingReferenceVALVE
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DESCRIPTOR_SET_BINDING_REFERENCE_VALVE;
		public void* pNext;
		public VkDescriptorSetLayout descriptorSetLayout;
		public uint binding;

		public VkDescriptorSetBindingReferenceVALVE()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDescriptorSetLayoutHostMappingInfoVALVE
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DESCRIPTOR_SET_LAYOUT_HOST_MAPPING_INFO_VALVE;
		public void* pNext;
		public UIntPtr descriptorOffset;
		public uint descriptorSize;

		public VkDescriptorSetLayoutHostMappingInfoVALVE()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceNestedCommandBufferFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_NESTED_COMMAND_BUFFER_FEATURES_EXT;
		public void* pNext;
		public VkBool32 nestedCommandBuffer;
		public VkBool32 nestedCommandBufferRendering;
		public VkBool32 nestedCommandBufferSimultaneousUse;

		public VkPhysicalDeviceNestedCommandBufferFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceNestedCommandBufferPropertiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_NESTED_COMMAND_BUFFER_PROPERTIES_EXT;
		public void* pNext;
		public uint maxCommandBufferNestingLevel;

		public VkPhysicalDeviceNestedCommandBufferPropertiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderModuleIdentifierFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_MODULE_IDENTIFIER_FEATURES_EXT;
		public void* pNext;
		public VkBool32 shaderModuleIdentifier;

		public VkPhysicalDeviceShaderModuleIdentifierFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderModuleIdentifierPropertiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_MODULE_IDENTIFIER_PROPERTIES_EXT;
		public void* pNext;
		public fixed byte shaderModuleIdentifierAlgorithmUUID[(int)VulkanNative.VK_UUID_SIZE];

		public VkPhysicalDeviceShaderModuleIdentifierPropertiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineShaderStageModuleIdentifierCreateInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_SHADER_STAGE_MODULE_IDENTIFIER_CREATE_INFO_EXT;
		public void* pNext;
		public uint identifierSize;
		public byte* pIdentifier;

		public VkPipelineShaderStageModuleIdentifierCreateInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkShaderModuleIdentifierEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SHADER_MODULE_IDENTIFIER_EXT;
		public void* pNext;
		public uint identifierSize;
		public fixed byte identifier[(int)VulkanNative.VK_MAX_SHADER_MODULE_IDENTIFIER_SIZE_EXT];

		public VkShaderModuleIdentifierEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageCompressionControlEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMAGE_COMPRESSION_CONTROL_EXT;
		public void* pNext;
		public VkImageCompressionFlagsEXT flags;
		public uint compressionControlPlaneCount;
		public VkImageCompressionFixedRateFlagsEXT* pFixedRateFlags;

		public VkImageCompressionControlEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceImageCompressionControlFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_IMAGE_COMPRESSION_CONTROL_FEATURES_EXT;
		public void* pNext;
		public VkBool32 imageCompressionControl;

		public VkPhysicalDeviceImageCompressionControlFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageCompressionPropertiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMAGE_COMPRESSION_PROPERTIES_EXT;
		public void* pNext;
		public VkImageCompressionFlagsEXT imageCompressionFlags;
		public VkImageCompressionFixedRateFlagsEXT imageCompressionFixedRateFlags;

		public VkImageCompressionPropertiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceImageCompressionControlSwapchainFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_IMAGE_COMPRESSION_CONTROL_SWAPCHAIN_FEATURES_EXT;
		public void* pNext;
		public VkBool32 imageCompressionControlSwapchain;

		public VkPhysicalDeviceImageCompressionControlSwapchainFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageSubresource2
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMAGE_SUBRESOURCE_2;
		public void* pNext;
		public VkImageSubresource imageSubresource;

		public VkImageSubresource2()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSubresourceLayout2
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SUBRESOURCE_LAYOUT_2;
		public void* pNext;
		public VkSubresourceLayout subresourceLayout;

		public VkSubresourceLayout2()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkRenderPassCreationControlEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_RENDER_PASS_CREATION_CONTROL_EXT;
		public void* pNext;
		public VkBool32 disallowMerging;

		public VkRenderPassCreationControlEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkRenderPassCreationFeedbackInfoEXT
	{
		public uint postMergeSubpassCount;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkRenderPassCreationFeedbackCreateInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_RENDER_PASS_CREATION_FEEDBACK_CREATE_INFO_EXT;
		public void* pNext;
		public VkRenderPassCreationFeedbackInfoEXT* pRenderPassFeedback;

		public VkRenderPassCreationFeedbackCreateInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkRenderPassSubpassFeedbackInfoEXT
	{
		public VkSubpassMergeStatusEXT subpassMergeStatus;
		public fixed byte description[(int)VulkanNative.VK_MAX_DESCRIPTION_SIZE];
		public uint postMergeIndex;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkRenderPassSubpassFeedbackCreateInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_RENDER_PASS_SUBPASS_FEEDBACK_CREATE_INFO_EXT;
		public void* pNext;
		public VkRenderPassSubpassFeedbackInfoEXT* pSubpassFeedback;

		public VkRenderPassSubpassFeedbackCreateInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceSubpassMergeFeedbackFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SUBPASS_MERGE_FEEDBACK_FEATURES_EXT;
		public void* pNext;
		public VkBool32 subpassMergeFeedback;

		public VkPhysicalDeviceSubpassMergeFeedbackFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMicromapBuildInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_MICROMAP_BUILD_INFO_EXT;
		public void* pNext;
		public VkMicromapTypeEXT type;
		public VkBuildMicromapFlagsEXT flags;
		public VkBuildMicromapModeEXT mode;
		public VkMicromapEXT dstMicromap;
		public uint usageCountsCount;
		public VkMicromapUsageEXT* pUsageCounts;
		public VkMicromapUsageEXT** ppUsageCounts;
		public VkDeviceOrHostAddressConstKHR data;
		public VkDeviceOrHostAddressKHR scratchData;
		public VkDeviceOrHostAddressConstKHR triangleArray;
		public ulong triangleArrayStride;

		public VkMicromapBuildInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAccelerationStructureGeometryMicromapDataKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_ACCELERATION_STRUCTURE_GEOMETRY_MICROMAP_DATA_KHR;
		public void* pNext;
		public uint usageCountsCount;
		public VkMicromapUsageKHR* pUsageCounts;
		public VkMicromapUsageKHR** ppUsageCounts;
		public ulong data;
		public ulong triangleArray;
		public ulong triangleArrayStride;

		public VkAccelerationStructureGeometryMicromapDataKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMicromapCreateInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_MICROMAP_CREATE_INFO_EXT;
		public void* pNext;
		public VkMicromapCreateFlagsEXT createFlags;
		public VkBuffer buffer;
		public ulong offset;
		public ulong size;
		public VkMicromapTypeEXT type;
		public ulong deviceAddress;

		public VkMicromapCreateInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMicromapVersionInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_MICROMAP_VERSION_INFO_EXT;
		public void* pNext;
		public byte* pVersionData;

		public VkMicromapVersionInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCopyMicromapInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_COPY_MICROMAP_INFO_EXT;
		public void* pNext;
		public VkMicromapEXT src;
		public VkMicromapEXT dst;
		public VkCopyMicromapModeEXT mode;

		public VkCopyMicromapInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCopyMicromapToMemoryInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_COPY_MICROMAP_TO_MEMORY_INFO_EXT;
		public void* pNext;
		public VkMicromapEXT src;
		public VkDeviceOrHostAddressKHR dst;
		public VkCopyMicromapModeEXT mode;

		public VkCopyMicromapToMemoryInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCopyMemoryToMicromapInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_COPY_MEMORY_TO_MICROMAP_INFO_EXT;
		public void* pNext;
		public VkDeviceOrHostAddressConstKHR src;
		public VkMicromapEXT dst;
		public VkCopyMicromapModeEXT mode;

		public VkCopyMemoryToMicromapInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMicromapBuildSizesInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_MICROMAP_BUILD_SIZES_INFO_EXT;
		public void* pNext;
		public ulong micromapSize;
		public ulong buildScratchSize;
		public VkBool32 discardable;

		public VkMicromapBuildSizesInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMicromapUsageKHR
	{
		public uint count;
		public uint subdivisionLevel;
		public VkOpacityMicromapFormatKHR format;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMicromapUsageEXT
	{
		public uint count;
		public uint subdivisionLevel;
		public uint format;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMicromapTriangleKHR
	{
		public uint dataOffset;
		public ushort subdivisionLevel;
		public ushort format;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceOpacityMicromapFeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_OPACITY_MICROMAP_FEATURES_KHR;
		public void* pNext;
		public VkBool32 micromap;

		public VkPhysicalDeviceOpacityMicromapFeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceOpacityMicromapFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_OPACITY_MICROMAP_FEATURES_EXT;
		public void* pNext;
		public VkBool32 micromap;
		public VkBool32 micromapCaptureReplay;
		public VkBool32 micromapHostCommands;

		public VkPhysicalDeviceOpacityMicromapFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceOpacityMicromapPropertiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_OPACITY_MICROMAP_PROPERTIES_KHR;
		public void* pNext;
		public uint maxOpacity2StateSubdivisionLevel;
		public uint maxOpacity4StateSubdivisionLevel;
		public uint maxOpacityLossy4StateSubdivisionLevel;
		public ulong maxMicromapTriangles;

		public VkPhysicalDeviceOpacityMicromapPropertiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceOpacityMicromapPropertiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_OPACITY_MICROMAP_PROPERTIES_EXT;
		public void* pNext;
		public uint maxOpacity2StateSubdivisionLevel;
		public uint maxOpacity4StateSubdivisionLevel;

		public VkPhysicalDeviceOpacityMicromapPropertiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAccelerationStructureTrianglesOpacityMicromapKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_ACCELERATION_STRUCTURE_TRIANGLES_OPACITY_MICROMAP_KHR;
		public void* pNext;
		public VkIndexType indexType;
		public ulong indexBuffer;
		public ulong indexStride;
		public uint baseTriangle;
		public VkAccelerationStructureKHR micromap;

		public VkAccelerationStructureTrianglesOpacityMicromapKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAccelerationStructureTrianglesOpacityMicromapEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_ACCELERATION_STRUCTURE_TRIANGLES_OPACITY_MICROMAP_EXT;
		public void* pNext;
		public VkIndexType indexType;
		public VkDeviceOrHostAddressConstKHR indexBuffer;
		public ulong indexStride;
		public uint baseTriangle;
		public uint usageCountsCount;
		public VkMicromapUsageEXT* pUsageCounts;
		public VkMicromapUsageEXT** ppUsageCounts;
		public VkMicromapEXT micromap;

		public VkAccelerationStructureTrianglesOpacityMicromapEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceDisplacementMicromapFeaturesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DISPLACEMENT_MICROMAP_FEATURES_NV;
		public void* pNext;
		public VkBool32 displacementMicromap;

		public VkPhysicalDeviceDisplacementMicromapFeaturesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceDisplacementMicromapPropertiesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DISPLACEMENT_MICROMAP_PROPERTIES_NV;
		public void* pNext;
		public uint maxDisplacementMicromapSubdivisionLevel;

		public VkPhysicalDeviceDisplacementMicromapPropertiesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAccelerationStructureTrianglesDisplacementMicromapNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_ACCELERATION_STRUCTURE_TRIANGLES_DISPLACEMENT_MICROMAP_NV;
		public void* pNext;
		public VkFormat displacementBiasAndScaleFormat;
		public VkFormat displacementVectorFormat;
		public VkDeviceOrHostAddressConstKHR displacementBiasAndScaleBuffer;
		public ulong displacementBiasAndScaleStride;
		public VkDeviceOrHostAddressConstKHR displacementVectorBuffer;
		public ulong displacementVectorStride;
		public VkDeviceOrHostAddressConstKHR displacedMicromapPrimitiveFlags;
		public ulong displacedMicromapPrimitiveFlagsStride;
		public VkIndexType indexType;
		public VkDeviceOrHostAddressConstKHR indexBuffer;
		public ulong indexStride;
		public uint baseTriangle;
		public uint usageCountsCount;
		public VkMicromapUsageEXT* pUsageCounts;
		public VkMicromapUsageEXT** ppUsageCounts;
		public VkMicromapEXT micromap;

		public VkAccelerationStructureTrianglesDisplacementMicromapNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelinePropertiesIdentifierEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_PROPERTIES_IDENTIFIER_EXT;
		public void* pNext;
		public fixed byte pipelineIdentifier[(int)VulkanNative.VK_UUID_SIZE];

		public VkPipelinePropertiesIdentifierEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDevicePipelinePropertiesFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PIPELINE_PROPERTIES_FEATURES_EXT;
		public void* pNext;
		public VkBool32 pipelinePropertiesIdentifier;

		public VkPhysicalDevicePipelinePropertiesFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderEarlyAndLateFragmentTestsFeaturesAMD
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_EARLY_AND_LATE_FRAGMENT_TESTS_FEATURES_AMD;
		public void* pNext;
		public VkBool32 shaderEarlyAndLateFragmentTests;

		public VkPhysicalDeviceShaderEarlyAndLateFragmentTestsFeaturesAMD()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkExternalMemoryAcquireUnmodifiedEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_EXTERNAL_MEMORY_ACQUIRE_UNMODIFIED_EXT;
		public void* pNext;
		public VkBool32 acquireUnmodifiedMemory;

		public VkExternalMemoryAcquireUnmodifiedEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkExportMetalObjectCreateInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_EXPORT_METAL_OBJECT_CREATE_INFO_EXT;
		public void* pNext;
		public VkExportMetalObjectTypeFlagsEXT exportObjectType;

		public VkExportMetalObjectCreateInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkExportMetalObjectsInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_EXPORT_METAL_OBJECTS_INFO_EXT;
		public void* pNext;

		public VkExportMetalObjectsInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkExportMetalDeviceInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_EXPORT_METAL_DEVICE_INFO_EXT;
		public void* pNext;
		public IntPtr mtlDevice;

		public VkExportMetalDeviceInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkExportMetalCommandQueueInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_EXPORT_METAL_COMMAND_QUEUE_INFO_EXT;
		public void* pNext;
		public VkQueue queue;
		public IntPtr mtlCommandQueue;

		public VkExportMetalCommandQueueInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkExportMetalBufferInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_EXPORT_METAL_BUFFER_INFO_EXT;
		public void* pNext;
		public VkDeviceMemory memory;
		public IntPtr mtlBuffer;

		public VkExportMetalBufferInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImportMetalBufferInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMPORT_METAL_BUFFER_INFO_EXT;
		public void* pNext;
		public IntPtr mtlBuffer;

		public VkImportMetalBufferInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkExportMetalTextureInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_EXPORT_METAL_TEXTURE_INFO_EXT;
		public void* pNext;
		public VkImage image;
		public VkImageView imageView;
		public VkBufferView bufferView;
		public VkImageAspectFlags plane;
		public IntPtr mtlTexture;

		public VkExportMetalTextureInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImportMetalTextureInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMPORT_METAL_TEXTURE_INFO_EXT;
		public void* pNext;
		public VkImageAspectFlags plane;
		public IntPtr mtlTexture;

		public VkImportMetalTextureInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkExportMetalIOSurfaceInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_EXPORT_METAL_IO_SURFACE_INFO_EXT;
		public void* pNext;
		public VkImage image;
		public IntPtr ioSurface;

		public VkExportMetalIOSurfaceInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImportMetalIOSurfaceInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMPORT_METAL_IO_SURFACE_INFO_EXT;
		public void* pNext;
		public IntPtr ioSurface;

		public VkImportMetalIOSurfaceInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkExportMetalSharedEventInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_EXPORT_METAL_SHARED_EVENT_INFO_EXT;
		public void* pNext;
		public VkSemaphore semaphore;
		public VkEvent vkEvent;
		public IntPtr mtlSharedEvent;

		public VkExportMetalSharedEventInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImportMetalSharedEventInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMPORT_METAL_SHARED_EVENT_INFO_EXT;
		public void* pNext;
		public IntPtr mtlSharedEvent;

		public VkImportMetalSharedEventInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceNonSeamlessCubeMapFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_NON_SEAMLESS_CUBE_MAP_FEATURES_EXT;
		public void* pNext;
		public VkBool32 nonSeamlessCubeMap;

		public VkPhysicalDeviceNonSeamlessCubeMapFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDevicePipelineRobustnessFeatures
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PIPELINE_ROBUSTNESS_FEATURES;
		public void* pNext;
		public VkBool32 pipelineRobustness;

		public VkPhysicalDevicePipelineRobustnessFeatures()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineRobustnessCreateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_ROBUSTNESS_CREATE_INFO;
		public void* pNext;
		public VkPipelineRobustnessBufferBehavior storageBuffers;
		public VkPipelineRobustnessBufferBehavior uniformBuffers;
		public VkPipelineRobustnessBufferBehavior vertexInputs;
		public VkPipelineRobustnessImageBehavior images;

		public VkPipelineRobustnessCreateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDevicePipelineRobustnessProperties
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PIPELINE_ROBUSTNESS_PROPERTIES;
		public void* pNext;
		public VkPipelineRobustnessBufferBehavior defaultRobustnessStorageBuffers;
		public VkPipelineRobustnessBufferBehavior defaultRobustnessUniformBuffers;
		public VkPipelineRobustnessBufferBehavior defaultRobustnessVertexInputs;
		public VkPipelineRobustnessImageBehavior defaultRobustnessImages;

		public VkPhysicalDevicePipelineRobustnessProperties()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageViewSampleWeightCreateInfoQCOM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMAGE_VIEW_SAMPLE_WEIGHT_CREATE_INFO_QCOM;
		public void* pNext;
		public VkOffset2D filterCenter;
		public VkExtent2D filterSize;
		public uint numPhases;

		public VkImageViewSampleWeightCreateInfoQCOM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderMultipleWaitQueuesFeaturesQCOM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_MULTIPLE_WAIT_QUEUES_FEATURES_QCOM;
		public void* pNext;
		public VkBool32 shaderMultipleWaitQueues;

		public VkPhysicalDeviceShaderMultipleWaitQueuesFeaturesQCOM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderMultipleWaitQueuesPropertiesQCOM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_MULTIPLE_WAIT_QUEUES_PROPERTIES_QCOM;
		public void* pNext;
		public uint maxShaderWaitQueues;

		public VkPhysicalDeviceShaderMultipleWaitQueuesPropertiesQCOM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceImageProcessingFeaturesQCOM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_IMAGE_PROCESSING_FEATURES_QCOM;
		public void* pNext;
		public VkBool32 textureSampleWeighted;
		public VkBool32 textureBoxFilter;
		public VkBool32 textureBlockMatch;

		public VkPhysicalDeviceImageProcessingFeaturesQCOM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceImageProcessingPropertiesQCOM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_IMAGE_PROCESSING_PROPERTIES_QCOM;
		public void* pNext;
		public uint maxWeightFilterPhases;
		public VkExtent2D maxWeightFilterDimension;
		public VkExtent2D maxBlockMatchRegion;
		public VkExtent2D maxBoxFilterBlockSize;

		public VkPhysicalDeviceImageProcessingPropertiesQCOM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceTilePropertiesFeaturesQCOM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_TILE_PROPERTIES_FEATURES_QCOM;
		public void* pNext;
		public VkBool32 tileProperties;

		public VkPhysicalDeviceTilePropertiesFeaturesQCOM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkTilePropertiesQCOM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_TILE_PROPERTIES_QCOM;
		public void* pNext;
		public VkExtent3D tileSize;
		public VkExtent2D apronSize;
		public VkOffset2D origin;

		public VkTilePropertiesQCOM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkTileMemoryBindInfoQCOM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_TILE_MEMORY_BIND_INFO_QCOM;
		public void* pNext;
		public VkDeviceMemory memory;

		public VkTileMemoryBindInfoQCOM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceAmigoProfilingFeaturesSEC
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_AMIGO_PROFILING_FEATURES_SEC;
		public void* pNext;
		public VkBool32 amigoProfiling;

		public VkPhysicalDeviceAmigoProfilingFeaturesSEC()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAmigoProfilingSubmitInfoSEC
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_AMIGO_PROFILING_SUBMIT_INFO_SEC;
		public void* pNext;
		public ulong firstDrawTimestamp;
		public ulong swapBufferTimestamp;

		public VkAmigoProfilingSubmitInfoSEC()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceAttachmentFeedbackLoopLayoutFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_ATTACHMENT_FEEDBACK_LOOP_LAYOUT_FEATURES_EXT;
		public void* pNext;
		public VkBool32 attachmentFeedbackLoopLayout;

		public VkPhysicalDeviceAttachmentFeedbackLoopLayoutFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAttachmentFeedbackLoopInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_ATTACHMENT_FEEDBACK_LOOP_INFO_EXT;
		public void* pNext;
		public VkBool32 feedbackLoopEnable;

		public VkAttachmentFeedbackLoopInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceAddressBindingReportFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_ADDRESS_BINDING_REPORT_FEATURES_EXT;
		public void* pNext;
		public VkBool32 reportAddressBinding;

		public VkPhysicalDeviceAddressBindingReportFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkRenderingAttachmentFlagsInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_RENDERING_ATTACHMENT_FLAGS_INFO_KHR;
		public void* pNext;
		public VkRenderingAttachmentFlagsKHR flags;

		public VkRenderingAttachmentFlagsInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkResolveImageModeInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_RESOLVE_IMAGE_MODE_INFO_KHR;
		public void* pNext;
		public VkResolveImageFlagsKHR flags;
		public VkResolveModeFlags resolveMode;
		public VkResolveModeFlags stencilResolveMode;

		public VkResolveImageModeInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDeviceAddressBindingCallbackDataEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEVICE_ADDRESS_BINDING_CALLBACK_DATA_EXT;
		public void* pNext;
		public VkDeviceAddressBindingFlagsEXT flags;
		public ulong baseAddress;
		public ulong size;
		public VkDeviceAddressBindingTypeEXT bindingType;

		public VkDeviceAddressBindingCallbackDataEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceOpticalFlowFeaturesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_OPTICAL_FLOW_FEATURES_NV;
		public void* pNext;
		public VkBool32 opticalFlow;

		public VkPhysicalDeviceOpticalFlowFeaturesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceOpticalFlowPropertiesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_OPTICAL_FLOW_PROPERTIES_NV;
		public void* pNext;
		public VkOpticalFlowGridSizeFlagsNV supportedOutputGridSizes;
		public VkOpticalFlowGridSizeFlagsNV supportedHintGridSizes;
		public VkBool32 hintSupported;
		public VkBool32 costSupported;
		public VkBool32 bidirectionalFlowSupported;
		public VkBool32 globalFlowSupported;
		public uint minWidth;
		public uint minHeight;
		public uint maxWidth;
		public uint maxHeight;
		public uint maxNumRegionsOfInterest;

		public VkPhysicalDeviceOpticalFlowPropertiesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkOpticalFlowImageFormatInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_OPTICAL_FLOW_IMAGE_FORMAT_INFO_NV;
		public void* pNext;
		public VkOpticalFlowUsageFlagsNV usage;

		public VkOpticalFlowImageFormatInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkOpticalFlowImageFormatPropertiesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_OPTICAL_FLOW_IMAGE_FORMAT_PROPERTIES_NV;
		public void* pNext;
		public VkFormat format;

		public VkOpticalFlowImageFormatPropertiesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkOpticalFlowSessionCreateInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_OPTICAL_FLOW_SESSION_CREATE_INFO_NV;
		public void* pNext;
		public uint width;
		public uint height;
		public VkFormat imageFormat;
		public VkFormat flowVectorFormat;
		public VkFormat costFormat;
		public VkOpticalFlowGridSizeFlagsNV outputGridSize;
		public VkOpticalFlowGridSizeFlagsNV hintGridSize;
		public VkOpticalFlowPerformanceLevelNV performanceLevel;
		public VkOpticalFlowSessionCreateFlagsNV flags;

		public VkOpticalFlowSessionCreateInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkOpticalFlowSessionCreatePrivateDataInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_OPTICAL_FLOW_SESSION_CREATE_PRIVATE_DATA_INFO_NV;
		public void* pNext;
		public uint id;
		public uint size;
		public void* pPrivateData;

		public VkOpticalFlowSessionCreatePrivateDataInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkOpticalFlowExecuteInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_OPTICAL_FLOW_EXECUTE_INFO_NV;
		public void* pNext;
		public VkOpticalFlowExecuteFlagsNV flags;
		public uint regionCount;
		public VkRect2D* pRegions;

		public VkOpticalFlowExecuteInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceFaultFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_FAULT_FEATURES_EXT;
		public void* pNext;
		public VkBool32 deviceFault;
		public VkBool32 deviceFaultVendorBinary;

		public VkPhysicalDeviceFaultFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDeviceFaultAddressInfoKHR
	{
		public VkDeviceFaultAddressTypeKHR addressType;
		public ulong reportedAddress;
		public ulong addressPrecision;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDeviceFaultVendorInfoKHR
	{
		public fixed byte description[(int)VulkanNative.VK_MAX_DESCRIPTION_SIZE];
		public ulong vendorFaultCode;
		public ulong vendorFaultData;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDeviceFaultInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEVICE_FAULT_INFO_KHR;
		public void* pNext;
		public VkDeviceFaultFlagsKHR flags;
		public ulong groupId;
		public fixed byte description[(int)VulkanNative.VK_MAX_DESCRIPTION_SIZE];
		public VkDeviceFaultAddressInfoKHR faultAddressInfo;
		public VkDeviceFaultAddressInfoKHR instructionAddressInfo;
		public VkDeviceFaultVendorInfoKHR vendorInfo;

		public VkDeviceFaultInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDeviceFaultDebugInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEVICE_FAULT_DEBUG_INFO_KHR;
		public void* pNext;
		public uint vendorBinarySize;
		public void* pVendorBinaryData;

		public VkDeviceFaultDebugInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDeviceFaultCountsEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEVICE_FAULT_COUNTS_EXT;
		public void* pNext;
		public uint addressInfoCount;
		public uint vendorInfoCount;
		public ulong vendorBinarySize;

		public VkDeviceFaultCountsEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDeviceFaultInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEVICE_FAULT_INFO_EXT;
		public void* pNext;
		public fixed byte description[(int)VulkanNative.VK_MAX_DESCRIPTION_SIZE];
		public VkDeviceFaultAddressInfoKHR* pAddressInfos;
		public VkDeviceFaultVendorInfoKHR* pVendorInfos;
		public void* pVendorBinaryData;

		public VkDeviceFaultInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDeviceFaultVendorBinaryHeaderVersionOneKHR
	{
		public uint headerSize;
		public VkDeviceFaultVendorBinaryHeaderVersionKHR headerVersion;
		public uint vendorID;
		public uint deviceID;
		public uint driverVersion;
		public fixed byte pipelineCacheUUID[(int)VulkanNative.VK_UUID_SIZE];
		public uint applicationNameOffset;
		public uint applicationVersion;
		public uint engineNameOffset;
		public uint engineVersion;
		public uint apiVersion;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceFaultFeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_FAULT_FEATURES_KHR;
		public void* pNext;
		public VkBool32 deviceFault;
		public VkBool32 deviceFaultVendorBinary;
		public VkBool32 deviceFaultReportMasked;
		public VkBool32 deviceFaultDeviceLostOnMasked;

		public VkPhysicalDeviceFaultFeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceFaultPropertiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_FAULT_PROPERTIES_KHR;
		public void* pNext;
		public uint maxDeviceFaultCount;

		public VkPhysicalDeviceFaultPropertiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDevicePipelineLibraryGroupHandlesFeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PIPELINE_LIBRARY_GROUP_HANDLES_FEATURES_KHR;
		public void* pNext;
		public VkBool32 pipelineLibraryGroupHandles;

		public VkPhysicalDevicePipelineLibraryGroupHandlesFeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDepthBiasInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEPTH_BIAS_INFO_EXT;
		public void* pNext;
		public float depthBiasConstantFactor;
		public float depthBiasClamp;
		public float depthBiasSlopeFactor;

		public VkDepthBiasInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDepthBiasRepresentationInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEPTH_BIAS_REPRESENTATION_INFO_EXT;
		public void* pNext;
		public VkDepthBiasRepresentationEXT depthBiasRepresentation;
		public VkBool32 depthBiasExact;

		public VkDepthBiasRepresentationInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDecompressMemoryRegionNV
	{
		public ulong srcAddress;
		public ulong dstAddress;
		public ulong compressedSize;
		public ulong decompressedSize;
		public ulong decompressionMethod;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDecompressMemoryRegionEXT
	{
		public ulong srcAddress;
		public ulong dstAddress;
		public ulong compressedSize;
		public ulong decompressedSize;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDecompressMemoryInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DECOMPRESS_MEMORY_INFO_EXT;
		public void* pNext;
		public ulong decompressionMethod;
		public uint regionCount;
		public VkDecompressMemoryRegionEXT* pRegions;

		public VkDecompressMemoryInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderCoreBuiltinsPropertiesARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_CORE_BUILTINS_PROPERTIES_ARM;
		public void* pNext;
		public ulong shaderCoreMask;
		public uint shaderCoreCount;
		public uint shaderWarpsPerCore;

		public VkPhysicalDeviceShaderCoreBuiltinsPropertiesARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderCoreBuiltinsFeaturesARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_CORE_BUILTINS_FEATURES_ARM;
		public void* pNext;
		public VkBool32 shaderCoreBuiltins;

		public VkPhysicalDeviceShaderCoreBuiltinsFeaturesARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkFrameBoundaryEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_FRAME_BOUNDARY_EXT;
		public void* pNext;
		public VkFrameBoundaryFlagsEXT flags;
		public ulong frameID;
		public uint imageCount;
		public VkImage* pImages;
		public uint bufferCount;
		public VkBuffer* pBuffers;
		public ulong tagName;
		public UIntPtr tagSize;
		public void* pTag;

		public VkFrameBoundaryEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceFrameBoundaryFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_FRAME_BOUNDARY_FEATURES_EXT;
		public void* pNext;
		public VkBool32 frameBoundary;

		public VkPhysicalDeviceFrameBoundaryFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceDynamicRenderingUnusedAttachmentsFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DYNAMIC_RENDERING_UNUSED_ATTACHMENTS_FEATURES_EXT;
		public void* pNext;
		public VkBool32 dynamicRenderingUnusedAttachments;

		public VkPhysicalDeviceDynamicRenderingUnusedAttachmentsFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceInternallySynchronizedQueuesFeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_INTERNALLY_SYNCHRONIZED_QUEUES_FEATURES_KHR;
		public void* pNext;
		public VkBool32 internallySynchronizedQueues;

		public VkPhysicalDeviceInternallySynchronizedQueuesFeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSurfacePresentModeKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SURFACE_PRESENT_MODE_KHR;
		public void* pNext;
		public VkPresentModeKHR presentMode;

		public VkSurfacePresentModeKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSurfacePresentScalingCapabilitiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SURFACE_PRESENT_SCALING_CAPABILITIES_KHR;
		public void* pNext;
		public VkPresentScalingFlagsKHR supportedPresentScaling;
		public VkPresentGravityFlagsKHR supportedPresentGravityX;
		public VkPresentGravityFlagsKHR supportedPresentGravityY;
		public VkExtent2D minScaledImageExtent;
		public VkExtent2D maxScaledImageExtent;

		public VkSurfacePresentScalingCapabilitiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSurfacePresentModeCompatibilityKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SURFACE_PRESENT_MODE_COMPATIBILITY_KHR;
		public void* pNext;
		public uint presentModeCount;
		public VkPresentModeKHR* pPresentModes;

		public VkSurfacePresentModeCompatibilityKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceSwapchainMaintenance1FeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SWAPCHAIN_MAINTENANCE_1_FEATURES_KHR;
		public void* pNext;
		public VkBool32 swapchainMaintenance1;

		public VkPhysicalDeviceSwapchainMaintenance1FeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSwapchainPresentFenceInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SWAPCHAIN_PRESENT_FENCE_INFO_KHR;
		public void* pNext;
		public uint swapchainCount;
		public VkFence* pFences;

		public VkSwapchainPresentFenceInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSwapchainPresentModesCreateInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SWAPCHAIN_PRESENT_MODES_CREATE_INFO_KHR;
		public void* pNext;
		public uint presentModeCount;
		public VkPresentModeKHR* pPresentModes;

		public VkSwapchainPresentModesCreateInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSwapchainPresentModeInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SWAPCHAIN_PRESENT_MODE_INFO_KHR;
		public void* pNext;
		public uint swapchainCount;
		public VkPresentModeKHR* pPresentModes;

		public VkSwapchainPresentModeInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSwapchainPresentScalingCreateInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SWAPCHAIN_PRESENT_SCALING_CREATE_INFO_KHR;
		public void* pNext;
		public VkPresentScalingFlagsKHR scalingBehavior;
		public VkPresentGravityFlagsKHR presentGravityX;
		public VkPresentGravityFlagsKHR presentGravityY;

		public VkSwapchainPresentScalingCreateInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkReleaseSwapchainImagesInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_RELEASE_SWAPCHAIN_IMAGES_INFO_KHR;
		public void* pNext;
		public VkSwapchainKHR swapchain;
		public uint imageIndexCount;
		public uint* pImageIndices;

		public VkReleaseSwapchainImagesInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceDepthBiasControlFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DEPTH_BIAS_CONTROL_FEATURES_EXT;
		public void* pNext;
		public VkBool32 depthBiasControl;
		public VkBool32 leastRepresentableValueForceUnormRepresentation;
		public VkBool32 floatRepresentation;
		public VkBool32 depthBiasExact;

		public VkPhysicalDeviceDepthBiasControlFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceRayTracingInvocationReorderFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_RAY_TRACING_INVOCATION_REORDER_FEATURES_EXT;
		public void* pNext;
		public VkBool32 rayTracingInvocationReorder;

		public VkPhysicalDeviceRayTracingInvocationReorderFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceRayTracingInvocationReorderFeaturesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_RAY_TRACING_INVOCATION_REORDER_FEATURES_NV;
		public void* pNext;
		public VkBool32 rayTracingInvocationReorder;

		public VkPhysicalDeviceRayTracingInvocationReorderFeaturesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceRayTracingInvocationReorderPropertiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_RAY_TRACING_INVOCATION_REORDER_PROPERTIES_EXT;
		public void* pNext;
		public VkRayTracingInvocationReorderModeEXT rayTracingInvocationReorderReorderingHint;
		public uint maxShaderBindingTableRecordIndex;

		public VkPhysicalDeviceRayTracingInvocationReorderPropertiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceRayTracingInvocationReorderPropertiesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_RAY_TRACING_INVOCATION_REORDER_PROPERTIES_NV;
		public void* pNext;
		public VkRayTracingInvocationReorderModeEXT rayTracingInvocationReorderReorderingHint;

		public VkPhysicalDeviceRayTracingInvocationReorderPropertiesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceExtendedSparseAddressSpaceFeaturesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_EXTENDED_SPARSE_ADDRESS_SPACE_FEATURES_NV;
		public void* pNext;
		public VkBool32 extendedSparseAddressSpace;

		public VkPhysicalDeviceExtendedSparseAddressSpaceFeaturesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceExtendedSparseAddressSpacePropertiesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_EXTENDED_SPARSE_ADDRESS_SPACE_PROPERTIES_NV;
		public void* pNext;
		public ulong extendedSparseAddressSpaceSize;
		public VkImageUsageFlags extendedSparseImageUsageFlags;
		public VkBufferUsageFlags extendedSparseBufferUsageFlags;

		public VkPhysicalDeviceExtendedSparseAddressSpacePropertiesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDirectDriverLoadingInfoLUNARG
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DIRECT_DRIVER_LOADING_INFO_LUNARG;
		public void* pNext;
		public uint flags;
		public IntPtr pfnGetInstanceProcAddr;

		public VkDirectDriverLoadingInfoLUNARG()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDirectDriverLoadingListLUNARG
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DIRECT_DRIVER_LOADING_LIST_LUNARG;
		public void* pNext;
		public VkDirectDriverLoadingModeLUNARG mode;
		public uint driverCount;
		public VkDirectDriverLoadingInfoLUNARG* pDrivers;

		public VkDirectDriverLoadingListLUNARG()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceMultiviewPerViewViewportsFeaturesQCOM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MULTIVIEW_PER_VIEW_VIEWPORTS_FEATURES_QCOM;
		public void* pNext;
		public VkBool32 multiviewPerViewViewports;

		public VkPhysicalDeviceMultiviewPerViewViewportsFeaturesQCOM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceRayTracingPositionFetchFeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_RAY_TRACING_POSITION_FETCH_FEATURES_KHR;
		public void* pNext;
		public VkBool32 rayTracingPositionFetch;

		public VkPhysicalDeviceRayTracingPositionFetchFeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDeviceImageSubresourceInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEVICE_IMAGE_SUBRESOURCE_INFO;
		public void* pNext;
		public VkImageCreateInfo* pCreateInfo;
		public VkImageSubresource2* pSubresource;

		public VkDeviceImageSubresourceInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderCorePropertiesARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_CORE_PROPERTIES_ARM;
		public void* pNext;
		public uint pixelRate;
		public uint texelRate;
		public uint fmaRate;

		public VkPhysicalDeviceShaderCorePropertiesARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceMultiviewPerViewRenderAreasFeaturesQCOM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MULTIVIEW_PER_VIEW_RENDER_AREAS_FEATURES_QCOM;
		public void* pNext;
		public VkBool32 multiviewPerViewRenderAreas;

		public VkPhysicalDeviceMultiviewPerViewRenderAreasFeaturesQCOM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMultiviewPerViewRenderAreasRenderPassBeginInfoQCOM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_MULTIVIEW_PER_VIEW_RENDER_AREAS_RENDER_PASS_BEGIN_INFO_QCOM;
		public void* pNext;
		public uint perViewRenderAreaCount;
		public VkRect2D* pPerViewRenderAreas;

		public VkMultiviewPerViewRenderAreasRenderPassBeginInfoQCOM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkQueryLowLatencySupportNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_QUERY_LOW_LATENCY_SUPPORT_NV;
		public void* pNext;
		public void* pQueriedLowLatencyData;

		public VkQueryLowLatencySupportNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMemoryMapInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_MEMORY_MAP_INFO;
		public void* pNext;
		public VkMemoryMapFlags flags;
		public VkDeviceMemory memory;
		public ulong offset;
		public ulong size;

		public VkMemoryMapInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMemoryUnmapInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_MEMORY_UNMAP_INFO;
		public void* pNext;
		public VkMemoryUnmapFlags flags;
		public VkDeviceMemory memory;

		public VkMemoryUnmapInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderObjectFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_OBJECT_FEATURES_EXT;
		public void* pNext;
		public VkBool32 shaderObject;

		public VkPhysicalDeviceShaderObjectFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderObjectPropertiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_OBJECT_PROPERTIES_EXT;
		public void* pNext;
		public fixed byte shaderBinaryUUID[(int)VulkanNative.VK_UUID_SIZE];
		public uint shaderBinaryVersion;

		public VkPhysicalDeviceShaderObjectPropertiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkShaderCreateInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SHADER_CREATE_INFO_EXT;
		public void* pNext;
		public VkShaderCreateFlagsEXT flags;
		public VkShaderStageFlags stage;
		public VkShaderStageFlags nextStage;
		public VkShaderCodeTypeEXT codeType;
		public UIntPtr codeSize;
		public void* pCode;
		public byte* pName;
		public uint setLayoutCount;
		public VkDescriptorSetLayout* pSetLayouts;
		public uint pushConstantRangeCount;
		public VkPushConstantRange* pPushConstantRanges;
		public VkSpecializationInfo* pSpecializationInfo;

		public VkShaderCreateInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderTileImageFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_TILE_IMAGE_FEATURES_EXT;
		public void* pNext;
		public VkBool32 shaderTileImageColorReadAccess;
		public VkBool32 shaderTileImageDepthReadAccess;
		public VkBool32 shaderTileImageStencilReadAccess;

		public VkPhysicalDeviceShaderTileImageFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderTileImagePropertiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_TILE_IMAGE_PROPERTIES_EXT;
		public void* pNext;
		public VkBool32 shaderTileImageCoherentReadAccelerated;
		public VkBool32 shaderTileImageReadSampleFromPixelRateInvocation;
		public VkBool32 shaderTileImageReadFromHelperInvocation;

		public VkPhysicalDeviceShaderTileImagePropertiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImportScreenBufferInfoQNX
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMPORT_SCREEN_BUFFER_INFO_QNX;
		public void* pNext;
		public IntPtr buffer;

		public VkImportScreenBufferInfoQNX()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkScreenBufferPropertiesQNX
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SCREEN_BUFFER_PROPERTIES_QNX;
		public void* pNext;
		public ulong allocationSize;
		public uint memoryTypeBits;

		public VkScreenBufferPropertiesQNX()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkScreenBufferFormatPropertiesQNX
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SCREEN_BUFFER_FORMAT_PROPERTIES_QNX;
		public void* pNext;
		public VkFormat format;
		public ulong externalFormat;
		public ulong screenUsage;
		public VkFormatFeatureFlags formatFeatures;
		public VkComponentMapping samplerYcbcrConversionComponents;
		public VkSamplerYcbcrModelConversion suggestedYcbcrModel;
		public VkSamplerYcbcrRange suggestedYcbcrRange;
		public VkChromaLocation suggestedXChromaOffset;
		public VkChromaLocation suggestedYChromaOffset;

		public VkScreenBufferFormatPropertiesQNX()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkExternalFormatQNX
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_EXTERNAL_FORMAT_QNX;
		public void* pNext;
		public ulong externalFormat;

		public VkExternalFormatQNX()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceExternalMemoryScreenBufferFeaturesQNX
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_EXTERNAL_MEMORY_SCREEN_BUFFER_FEATURES_QNX;
		public void* pNext;
		public VkBool32 screenBufferImport;

		public VkPhysicalDeviceExternalMemoryScreenBufferFeaturesQNX()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceCooperativeMatrixFeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_COOPERATIVE_MATRIX_FEATURES_KHR;
		public void* pNext;
		public VkBool32 cooperativeMatrix;
		public VkBool32 cooperativeMatrixRobustBufferAccess;

		public VkPhysicalDeviceCooperativeMatrixFeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCooperativeMatrixPropertiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_COOPERATIVE_MATRIX_PROPERTIES_KHR;
		public void* pNext;
		public uint MSize;
		public uint NSize;
		public uint KSize;
		public VkComponentTypeKHR AType;
		public VkComponentTypeKHR BType;
		public VkComponentTypeKHR CType;
		public VkComponentTypeKHR ResultType;
		public VkBool32 saturatingAccumulation;
		public VkScopeKHR scope;

		public VkCooperativeMatrixPropertiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceCooperativeMatrixInfo2EXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_COOPERATIVE_MATRIX_INFO_2_EXT;
		public void* pNext;
		public VkScopeKHR scope;
		public uint invocations;
		public uint subgroupSize;
		public VkCooperativeMatrixFlagsEXT flags;

		public VkPhysicalDeviceCooperativeMatrixInfo2EXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCooperativeMatrixProperties2EXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_COOPERATIVE_MATRIX_PROPERTIES_2_EXT;
		public void* pNext;
		public uint MGranularity;
		public uint NGranularity;
		public uint KGranularity;
		public VkComponentTypeKHR AType;
		public VkComponentTypeKHR BType;
		public VkComponentTypeKHR CType;
		public VkComponentTypeKHR ResultType;

		public VkCooperativeMatrixProperties2EXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceCooperativeMatrixPropertiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_COOPERATIVE_MATRIX_PROPERTIES_KHR;
		public void* pNext;
		public VkShaderStageFlags cooperativeMatrixSupportedStages;

		public VkPhysicalDeviceCooperativeMatrixPropertiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceCooperativeMatrixConversionFeaturesQCOM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_COOPERATIVE_MATRIX_CONVERSION_FEATURES_QCOM;
		public void* pNext;
		public VkBool32 cooperativeMatrixConversion;

		public VkPhysicalDeviceCooperativeMatrixConversionFeaturesQCOM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderEnqueuePropertiesAMDX
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_ENQUEUE_PROPERTIES_AMDX;
		public void* pNext;
		public uint maxExecutionGraphDepth;
		public uint maxExecutionGraphShaderOutputNodes;
		public uint maxExecutionGraphShaderPayloadSize;
		public uint maxExecutionGraphShaderPayloadCount;
		public uint executionGraphDispatchAddressAlignment;
		public uint maxExecutionGraphWorkgroupCount_0;
		public uint maxExecutionGraphWorkgroupCount_1;
		public uint maxExecutionGraphWorkgroupCount_2;
		public uint maxExecutionGraphWorkgroups;

		public VkPhysicalDeviceShaderEnqueuePropertiesAMDX()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderEnqueueFeaturesAMDX
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_ENQUEUE_FEATURES_AMDX;
		public void* pNext;
		public VkBool32 shaderEnqueue;
		public VkBool32 shaderMeshEnqueue;

		public VkPhysicalDeviceShaderEnqueueFeaturesAMDX()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkExecutionGraphPipelineCreateInfoAMDX
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_EXECUTION_GRAPH_PIPELINE_CREATE_INFO_AMDX;
		public void* pNext;
		public VkPipelineCreateFlags flags;
		public uint stageCount;
		public VkPipelineShaderStageCreateInfo* pStages;
		public VkPipelineLibraryCreateInfoKHR* pLibraryInfo;
		public VkPipelineLayout layout;
		public VkPipeline basePipelineHandle;
		public int basePipelineIndex;

		public VkExecutionGraphPipelineCreateInfoAMDX()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineShaderStageNodeCreateInfoAMDX
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_SHADER_STAGE_NODE_CREATE_INFO_AMDX;
		public void* pNext;
		public byte* pName;
		public uint index;

		public VkPipelineShaderStageNodeCreateInfoAMDX()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkExecutionGraphPipelineScratchSizeAMDX
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_EXECUTION_GRAPH_PIPELINE_SCRATCH_SIZE_AMDX;
		public void* pNext;
		public ulong minSize;
		public ulong maxSize;
		public ulong sizeGranularity;

		public VkExecutionGraphPipelineScratchSizeAMDX()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDispatchGraphInfoAMDX
	{
		public uint nodeIndex;
		public uint payloadCount;
		public VkDeviceOrHostAddressConstAMDX payloads;
		public ulong payloadStride;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDispatchGraphCountInfoAMDX
	{
		public uint count;
		public VkDeviceOrHostAddressConstAMDX infos;
		public ulong stride;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceAntiLagFeaturesAMD
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_ANTI_LAG_FEATURES_AMD;
		public void* pNext;
		public VkBool32 antiLag;

		public VkPhysicalDeviceAntiLagFeaturesAMD()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAntiLagDataAMD
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_ANTI_LAG_DATA_AMD;
		public void* pNext;
		public VkAntiLagModeAMD mode;
		public uint maxFPS;
		public VkAntiLagPresentationInfoAMD* pPresentationInfo;

		public VkAntiLagDataAMD()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAntiLagPresentationInfoAMD
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_ANTI_LAG_PRESENTATION_INFO_AMD;
		public void* pNext;
		public VkAntiLagStageAMD stage;
		public ulong frameIndex;

		public VkAntiLagPresentationInfoAMD()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBindMemoryStatus
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_BIND_MEMORY_STATUS;
		public void* pNext;
		public VkResult* pResult;

		public VkBindMemoryStatus()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceTileMemoryHeapFeaturesQCOM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_TILE_MEMORY_HEAP_FEATURES_QCOM;
		public void* pNext;
		public VkBool32 tileMemoryHeap;

		public VkPhysicalDeviceTileMemoryHeapFeaturesQCOM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceTileMemoryHeapPropertiesQCOM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_TILE_MEMORY_HEAP_PROPERTIES_QCOM;
		public void* pNext;
		public VkBool32 queueSubmitBoundary;
		public VkBool32 tileBufferTransfers;

		public VkPhysicalDeviceTileMemoryHeapPropertiesQCOM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkTileMemorySizeInfoQCOM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_TILE_MEMORY_SIZE_INFO_QCOM;
		public void* pNext;
		public ulong size;

		public VkTileMemorySizeInfoQCOM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkTileMemoryRequirementsQCOM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_TILE_MEMORY_REQUIREMENTS_QCOM;
		public void* pNext;
		public ulong size;
		public ulong alignment;

		public VkTileMemoryRequirementsQCOM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBindDescriptorSetsInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_BIND_DESCRIPTOR_SETS_INFO;
		public void* pNext;
		public VkShaderStageFlags stageFlags;
		public VkPipelineLayout layout;
		public uint firstSet;
		public uint descriptorSetCount;
		public VkDescriptorSet* pDescriptorSets;
		public uint dynamicOffsetCount;
		public uint* pDynamicOffsets;

		public VkBindDescriptorSetsInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPushConstantsInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PUSH_CONSTANTS_INFO;
		public void* pNext;
		public VkPipelineLayout layout;
		public VkShaderStageFlags stageFlags;
		public uint offset;
		public uint size;
		public void* pValues;

		public VkPushConstantsInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPushDescriptorSetInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PUSH_DESCRIPTOR_SET_INFO;
		public void* pNext;
		public VkShaderStageFlags stageFlags;
		public VkPipelineLayout layout;
		public uint set;
		public uint descriptorWriteCount;
		public VkWriteDescriptorSet* pDescriptorWrites;

		public VkPushDescriptorSetInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPushDescriptorSetWithTemplateInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PUSH_DESCRIPTOR_SET_WITH_TEMPLATE_INFO;
		public void* pNext;
		public VkDescriptorUpdateTemplate descriptorUpdateTemplate;
		public VkPipelineLayout layout;
		public uint set;
		public void* pData;

		public VkPushDescriptorSetWithTemplateInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSetDescriptorBufferOffsetsInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SET_DESCRIPTOR_BUFFER_OFFSETS_INFO_EXT;
		public void* pNext;
		public VkShaderStageFlags stageFlags;
		public VkPipelineLayout layout;
		public uint firstSet;
		public uint setCount;
		public uint* pBufferIndices;
		public ulong* pOffsets;

		public VkSetDescriptorBufferOffsetsInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBindDescriptorBufferEmbeddedSamplersInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_BIND_DESCRIPTOR_BUFFER_EMBEDDED_SAMPLERS_INFO_EXT;
		public void* pNext;
		public VkShaderStageFlags stageFlags;
		public VkPipelineLayout layout;
		public uint set;

		public VkBindDescriptorBufferEmbeddedSamplersInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceCubicClampFeaturesQCOM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_CUBIC_CLAMP_FEATURES_QCOM;
		public void* pNext;
		public VkBool32 cubicRangeClamp;

		public VkPhysicalDeviceCubicClampFeaturesQCOM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceYcbcrDegammaFeaturesQCOM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_YCBCR_DEGAMMA_FEATURES_QCOM;
		public void* pNext;
		public VkBool32 ycbcrDegamma;

		public VkPhysicalDeviceYcbcrDegammaFeaturesQCOM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSamplerYcbcrConversionYcbcrDegammaCreateInfoQCOM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SAMPLER_YCBCR_CONVERSION_YCBCR_DEGAMMA_CREATE_INFO_QCOM;
		public void* pNext;
		public VkBool32 enableYDegamma;
		public VkBool32 enableCbCrDegamma;

		public VkSamplerYcbcrConversionYcbcrDegammaCreateInfoQCOM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceCubicWeightsFeaturesQCOM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_CUBIC_WEIGHTS_FEATURES_QCOM;
		public void* pNext;
		public VkBool32 selectableCubicWeights;

		public VkPhysicalDeviceCubicWeightsFeaturesQCOM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSamplerCubicWeightsCreateInfoQCOM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SAMPLER_CUBIC_WEIGHTS_CREATE_INFO_QCOM;
		public void* pNext;
		public VkCubicFilterWeightsQCOM cubicWeights;

		public VkSamplerCubicWeightsCreateInfoQCOM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBlitImageCubicWeightsInfoQCOM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_BLIT_IMAGE_CUBIC_WEIGHTS_INFO_QCOM;
		public void* pNext;
		public VkCubicFilterWeightsQCOM cubicWeights;

		public VkBlitImageCubicWeightsInfoQCOM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceImageProcessing2FeaturesQCOM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_IMAGE_PROCESSING_2_FEATURES_QCOM;
		public void* pNext;
		public VkBool32 textureBlockMatch2;

		public VkPhysicalDeviceImageProcessing2FeaturesQCOM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceImageProcessing2PropertiesQCOM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_IMAGE_PROCESSING_2_PROPERTIES_QCOM;
		public void* pNext;
		public VkExtent2D maxBlockMatchWindow;

		public VkPhysicalDeviceImageProcessing2PropertiesQCOM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSamplerBlockMatchWindowCreateInfoQCOM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SAMPLER_BLOCK_MATCH_WINDOW_CREATE_INFO_QCOM;
		public void* pNext;
		public VkExtent2D windowExtent;
		public VkBlockMatchWindowCompareModeQCOM windowCompareMode;

		public VkSamplerBlockMatchWindowCreateInfoQCOM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceImageProcessing3FeaturesQCOM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_IMAGE_PROCESSING_3_FEATURES_QCOM;
		public void* pNext;
		public VkBool32 imageGatherLinear;
		public VkBool32 imageGatherExtendedModes;
		public VkBool32 blockMatchExtendedClampToEdge;

		public VkPhysicalDeviceImageProcessing3FeaturesQCOM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceDescriptorPoolOverallocationFeaturesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DESCRIPTOR_POOL_OVERALLOCATION_FEATURES_NV;
		public void* pNext;
		public VkBool32 descriptorPoolOverallocation;

		public VkPhysicalDeviceDescriptorPoolOverallocationFeaturesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceLayeredDriverPropertiesMSFT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_LAYERED_DRIVER_PROPERTIES_MSFT;
		public void* pNext;
		public VkLayeredDriverUnderlyingApiMSFT underlyingAPI;

		public VkPhysicalDeviceLayeredDriverPropertiesMSFT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDevicePerStageDescriptorSetFeaturesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PER_STAGE_DESCRIPTOR_SET_FEATURES_NV;
		public void* pNext;
		public VkBool32 perStageDescriptorSet;
		public VkBool32 dynamicPipelineLayout;

		public VkPhysicalDevicePerStageDescriptorSetFeaturesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceExternalFormatResolveFeaturesANDROID
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_EXTERNAL_FORMAT_RESOLVE_FEATURES_ANDROID;
		public void* pNext;
		public VkBool32 externalFormatResolve;

		public VkPhysicalDeviceExternalFormatResolveFeaturesANDROID()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceExternalFormatResolvePropertiesANDROID
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_EXTERNAL_FORMAT_RESOLVE_PROPERTIES_ANDROID;
		public void* pNext;
		public VkBool32 nullColorAttachmentWithExternalFormatResolve;
		public VkChromaLocation externalFormatResolveChromaOffsetX;
		public VkChromaLocation externalFormatResolveChromaOffsetY;

		public VkPhysicalDeviceExternalFormatResolvePropertiesANDROID()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAndroidHardwareBufferFormatResolvePropertiesANDROID
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_ANDROID_HARDWARE_BUFFER_FORMAT_RESOLVE_PROPERTIES_ANDROID;
		public void* pNext;
		public VkFormat colorAttachmentFormat;

		public VkAndroidHardwareBufferFormatResolvePropertiesANDROID()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkLatencySleepModeInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_LATENCY_SLEEP_MODE_INFO_NV;
		public void* pNext;
		public VkBool32 lowLatencyMode;
		public VkBool32 lowLatencyBoost;
		public uint minimumIntervalUs;

		public VkLatencySleepModeInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkLatencySleepInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_LATENCY_SLEEP_INFO_NV;
		public void* pNext;
		public VkSemaphore signalSemaphore;
		public ulong value;

		public VkLatencySleepInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSetLatencyMarkerInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SET_LATENCY_MARKER_INFO_NV;
		public void* pNext;
		public ulong presentID;
		public VkLatencyMarkerNV marker;

		public VkSetLatencyMarkerInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkGetLatencyMarkerInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_GET_LATENCY_MARKER_INFO_NV;
		public void* pNext;
		public uint timingCount;
		public VkLatencyTimingsFrameReportNV* pTimings;

		public VkGetLatencyMarkerInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkLatencyTimingsFrameReportNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_LATENCY_TIMINGS_FRAME_REPORT_NV;
		public void* pNext;
		public ulong presentID;
		public ulong inputSampleTimeUs;
		public ulong simStartTimeUs;
		public ulong simEndTimeUs;
		public ulong renderSubmitStartTimeUs;
		public ulong renderSubmitEndTimeUs;
		public ulong presentStartTimeUs;
		public ulong presentEndTimeUs;
		public ulong driverStartTimeUs;
		public ulong driverEndTimeUs;
		public ulong osRenderQueueStartTimeUs;
		public ulong osRenderQueueEndTimeUs;
		public ulong gpuRenderStartTimeUs;
		public ulong gpuRenderEndTimeUs;

		public VkLatencyTimingsFrameReportNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkOutOfBandQueueTypeInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_OUT_OF_BAND_QUEUE_TYPE_INFO_NV;
		public void* pNext;
		public VkOutOfBandQueueTypeNV queueType;

		public VkOutOfBandQueueTypeInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkLatencySubmissionPresentIdNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_LATENCY_SUBMISSION_PRESENT_ID_NV;
		public void* pNext;
		public ulong presentID;

		public VkLatencySubmissionPresentIdNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSwapchainLatencyCreateInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SWAPCHAIN_LATENCY_CREATE_INFO_NV;
		public void* pNext;
		public VkBool32 latencyModeEnable;

		public VkSwapchainLatencyCreateInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkLatencySurfaceCapabilitiesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_LATENCY_SURFACE_CAPABILITIES_NV;
		public void* pNext;
		public uint presentModeCount;
		public VkPresentModeKHR* pPresentModes;

		public VkLatencySurfaceCapabilitiesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceCudaKernelLaunchFeaturesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_CUDA_KERNEL_LAUNCH_FEATURES_NV;
		public void* pNext;
		public VkBool32 cudaKernelLaunchFeatures;

		public VkPhysicalDeviceCudaKernelLaunchFeaturesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceCudaKernelLaunchPropertiesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_CUDA_KERNEL_LAUNCH_PROPERTIES_NV;
		public void* pNext;
		public uint computeCapabilityMinor;
		public uint computeCapabilityMajor;

		public VkPhysicalDeviceCudaKernelLaunchPropertiesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDeviceQueueShaderCoreControlCreateInfoARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEVICE_QUEUE_SHADER_CORE_CONTROL_CREATE_INFO_ARM;
		public void* pNext;
		public uint shaderCoreCount;

		public VkDeviceQueueShaderCoreControlCreateInfoARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceSchedulingControlsFeaturesARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SCHEDULING_CONTROLS_FEATURES_ARM;
		public void* pNext;
		public VkBool32 schedulingControls;

		public VkPhysicalDeviceSchedulingControlsFeaturesARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceSchedulingControlsPropertiesARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SCHEDULING_CONTROLS_PROPERTIES_ARM;
		public void* pNext;
		public ulong schedulingControlsFlags;

		public VkPhysicalDeviceSchedulingControlsPropertiesARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceSchedulingControlsDispatchParametersPropertiesARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SCHEDULING_CONTROLS_DISPATCH_PARAMETERS_PROPERTIES_ARM;
		public void* pNext;
		public uint schedulingControlsMaxWarpsCount;
		public uint schedulingControlsMaxQueuedBatchesCount;
		public uint schedulingControlsMaxWorkGroupBatchSize;

		public VkPhysicalDeviceSchedulingControlsDispatchParametersPropertiesARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDispatchParametersARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DISPATCH_PARAMETERS_ARM;
		public void* pNext;
		public uint workGroupBatchSize;
		public uint maxQueuedWorkGroupBatches;
		public uint maxWarpsPerShaderCore;

		public VkDispatchParametersARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceRelaxedLineRasterizationFeaturesIMG
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_RELAXED_LINE_RASTERIZATION_FEATURES_IMG;
		public void* pNext;
		public VkBool32 relaxedLineRasterization;

		public VkPhysicalDeviceRelaxedLineRasterizationFeaturesIMG()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceRenderPassStripedFeaturesARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_RENDER_PASS_STRIPED_FEATURES_ARM;
		public void* pNext;
		public VkBool32 renderPassStriped;

		public VkPhysicalDeviceRenderPassStripedFeaturesARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceRenderPassStripedPropertiesARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_RENDER_PASS_STRIPED_PROPERTIES_ARM;
		public void* pNext;
		public VkExtent2D renderPassStripeGranularity;
		public uint maxRenderPassStripes;

		public VkPhysicalDeviceRenderPassStripedPropertiesARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkRenderPassStripeInfoARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_RENDER_PASS_STRIPE_INFO_ARM;
		public void* pNext;
		public VkRect2D stripeArea;

		public VkRenderPassStripeInfoARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkRenderPassStripeBeginInfoARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_RENDER_PASS_STRIPE_BEGIN_INFO_ARM;
		public void* pNext;
		public uint stripeInfoCount;
		public VkRenderPassStripeInfoARM* pStripeInfos;

		public VkRenderPassStripeBeginInfoARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkRenderPassStripeSubmitInfoARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_RENDER_PASS_STRIPE_SUBMIT_INFO_ARM;
		public void* pNext;
		public uint stripeSemaphoreInfoCount;
		public VkSemaphoreSubmitInfo* pStripeSemaphoreInfos;

		public VkRenderPassStripeSubmitInfoARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDevicePipelineOpacityMicromapFeaturesARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PIPELINE_OPACITY_MICROMAP_FEATURES_ARM;
		public void* pNext;
		public VkBool32 pipelineOpacityMicromap;

		public VkPhysicalDevicePipelineOpacityMicromapFeaturesARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderMaximalReconvergenceFeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_MAXIMAL_RECONVERGENCE_FEATURES_KHR;
		public void* pNext;
		public VkBool32 shaderMaximalReconvergence;

		public VkPhysicalDeviceShaderMaximalReconvergenceFeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderSubgroupRotateFeatures
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_SUBGROUP_ROTATE_FEATURES;
		public void* pNext;
		public VkBool32 shaderSubgroupRotate;
		public VkBool32 shaderSubgroupRotateClustered;

		public VkPhysicalDeviceShaderSubgroupRotateFeatures()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderExpectAssumeFeatures
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_EXPECT_ASSUME_FEATURES;
		public void* pNext;
		public VkBool32 shaderExpectAssume;

		public VkPhysicalDeviceShaderExpectAssumeFeatures()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderFloatControls2Features
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_FLOAT_CONTROLS_2_FEATURES;
		public void* pNext;
		public VkBool32 shaderFloatControls2;

		public VkPhysicalDeviceShaderFloatControls2Features()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceDynamicRenderingLocalReadFeatures
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DYNAMIC_RENDERING_LOCAL_READ_FEATURES;
		public void* pNext;
		public VkBool32 dynamicRenderingLocalRead;

		public VkPhysicalDeviceDynamicRenderingLocalReadFeatures()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkRenderingAttachmentLocationInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_RENDERING_ATTACHMENT_LOCATION_INFO;
		public void* pNext;
		public uint colorAttachmentCount;
		public uint* pColorAttachmentLocations;

		public VkRenderingAttachmentLocationInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkRenderingInputAttachmentIndexInfo
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_RENDERING_INPUT_ATTACHMENT_INDEX_INFO;
		public void* pNext;
		public uint colorAttachmentCount;
		public uint* pColorAttachmentInputIndices;
		public uint* pDepthInputAttachmentIndex;
		public uint* pStencilInputAttachmentIndex;

		public VkRenderingInputAttachmentIndexInfo()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderQuadControlFeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_QUAD_CONTROL_FEATURES_KHR;
		public void* pNext;
		public VkBool32 shaderQuadControl;

		public VkPhysicalDeviceShaderQuadControlFeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderAtomicFloat16VectorFeaturesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_ATOMIC_FLOAT16_VECTOR_FEATURES_NV;
		public void* pNext;
		public VkBool32 shaderFloat16VectorAtomics;

		public VkPhysicalDeviceShaderAtomicFloat16VectorFeaturesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceMapMemoryPlacedFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MAP_MEMORY_PLACED_FEATURES_EXT;
		public void* pNext;
		public VkBool32 memoryMapPlaced;
		public VkBool32 memoryMapRangePlaced;
		public VkBool32 memoryUnmapReserve;

		public VkPhysicalDeviceMapMemoryPlacedFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceMapMemoryPlacedPropertiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MAP_MEMORY_PLACED_PROPERTIES_EXT;
		public void* pNext;
		public ulong minPlacedMemoryMapAlignment;

		public VkPhysicalDeviceMapMemoryPlacedPropertiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMemoryMapPlacedInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_MEMORY_MAP_PLACED_INFO_EXT;
		public void* pNext;
		public void* pPlacedAddress;

		public VkMemoryMapPlacedInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderBfloat16FeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_BFLOAT16_FEATURES_KHR;
		public void* pNext;
		public VkBool32 shaderBFloat16Type;
		public VkBool32 shaderBFloat16DotProduct;
		public VkBool32 shaderBFloat16CooperativeMatrix;

		public VkPhysicalDeviceShaderBfloat16FeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceRawAccessChainsFeaturesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_RAW_ACCESS_CHAINS_FEATURES_NV;
		public void* pNext;
		public VkBool32 shaderRawAccessChains;

		public VkPhysicalDeviceRawAccessChainsFeaturesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceCommandBufferInheritanceFeaturesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_COMMAND_BUFFER_INHERITANCE_FEATURES_NV;
		public void* pNext;
		public VkBool32 commandBufferInheritance;

		public VkPhysicalDeviceCommandBufferInheritanceFeaturesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceImageAlignmentControlFeaturesMESA
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_IMAGE_ALIGNMENT_CONTROL_FEATURES_MESA;
		public void* pNext;
		public VkBool32 imageAlignmentControl;

		public VkPhysicalDeviceImageAlignmentControlFeaturesMESA()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceImageAlignmentControlPropertiesMESA
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_IMAGE_ALIGNMENT_CONTROL_PROPERTIES_MESA;
		public void* pNext;
		public uint supportedImageAlignmentMask;

		public VkPhysicalDeviceImageAlignmentControlPropertiesMESA()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageAlignmentControlCreateInfoMESA
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMAGE_ALIGNMENT_CONTROL_CREATE_INFO_MESA;
		public void* pNext;
		public uint maximumRequestedAlignment;

		public VkImageAlignmentControlCreateInfoMESA()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderReplicatedCompositesFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_REPLICATED_COMPOSITES_FEATURES_EXT;
		public void* pNext;
		public VkBool32 shaderReplicatedComposites;

		public VkPhysicalDeviceShaderReplicatedCompositesFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDevicePresentModeFifoLatestReadyFeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PRESENT_MODE_FIFO_LATEST_READY_FEATURES_KHR;
		public void* pNext;
		public VkBool32 presentModeFifoLatestReady;

		public VkPhysicalDevicePresentModeFifoLatestReadyFeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDepthClampRangeEXT
	{
		public float minDepthClamp;
		public float maxDepthClamp;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceCooperativeMatrix2FeaturesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_COOPERATIVE_MATRIX_2_FEATURES_NV;
		public void* pNext;
		public VkBool32 cooperativeMatrixWorkgroupScope;
		public VkBool32 cooperativeMatrixFlexibleDimensions;
		public VkBool32 cooperativeMatrixReductions;
		public VkBool32 cooperativeMatrixConversions;
		public VkBool32 cooperativeMatrixPerElementOperations;
		public VkBool32 cooperativeMatrixTensorAddressing;
		public VkBool32 cooperativeMatrixBlockLoads;

		public VkPhysicalDeviceCooperativeMatrix2FeaturesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceCooperativeMatrix2PropertiesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_COOPERATIVE_MATRIX_2_PROPERTIES_NV;
		public void* pNext;
		public uint cooperativeMatrixWorkgroupScopeMaxWorkgroupSize;
		public uint cooperativeMatrixFlexibleDimensionsMaxDimension;
		public uint cooperativeMatrixWorkgroupScopeReservedSharedMemory;

		public VkPhysicalDeviceCooperativeMatrix2PropertiesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCooperativeMatrixFlexibleDimensionsPropertiesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_COOPERATIVE_MATRIX_FLEXIBLE_DIMENSIONS_PROPERTIES_NV;
		public void* pNext;
		public uint MGranularity;
		public uint NGranularity;
		public uint KGranularity;
		public VkComponentTypeKHR AType;
		public VkComponentTypeKHR BType;
		public VkComponentTypeKHR CType;
		public VkComponentTypeKHR ResultType;
		public VkBool32 saturatingAccumulation;
		public VkScopeKHR scope;
		public uint workgroupInvocations;

		public VkCooperativeMatrixFlexibleDimensionsPropertiesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceCooperativeMatrixDecodeVectorFeaturesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_COOPERATIVE_MATRIX_DECODE_VECTOR_FEATURES_NV;
		public void* pNext;
		public VkBool32 cooperativeMatrixDecodeVector;

		public VkPhysicalDeviceCooperativeMatrixDecodeVectorFeaturesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceHdrVividFeaturesHUAWEI
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_HDR_VIVID_FEATURES_HUAWEI;
		public void* pNext;
		public VkBool32 hdrVivid;

		public VkPhysicalDeviceHdrVividFeaturesHUAWEI()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceHdrSmpteSt209450FeaturesGOOGLE
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_HDR_SMPTE_ST_209450_FEATURES_GOOGLE;
		public void* pNext;
		public VkBool32 hdrSmpteSt209450;

		public VkPhysicalDeviceHdrSmpteSt209450FeaturesGOOGLE()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceVertexAttributeRobustnessFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VERTEX_ATTRIBUTE_ROBUSTNESS_FEATURES_EXT;
		public void* pNext;
		public VkBool32 vertexAttributeRobustness;

		public VkPhysicalDeviceVertexAttributeRobustnessFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceDenseGeometryFormatFeaturesAMDX
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DENSE_GEOMETRY_FORMAT_FEATURES_AMDX;
		public void* pNext;
		public VkBool32 denseGeometryFormat;

		public VkPhysicalDeviceDenseGeometryFormatFeaturesAMDX()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAccelerationStructureDenseGeometryFormatTrianglesDataAMDX
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_ACCELERATION_STRUCTURE_DENSE_GEOMETRY_FORMAT_TRIANGLES_DATA_AMDX;
		public void* pNext;
		public VkDeviceOrHostAddressConstKHR compressedData;
		public ulong dataSize;
		public uint numTriangles;
		public uint numVertices;
		public uint maxPrimitiveIndex;
		public uint maxGeometryIndex;
		public VkCompressedTriangleFormatAMDX format;

		public VkAccelerationStructureDenseGeometryFormatTrianglesDataAMDX()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceDepthClampZeroOneFeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DEPTH_CLAMP_ZERO_ONE_FEATURES_KHR;
		public void* pNext;
		public VkBool32 depthClampZeroOne;

		public VkPhysicalDeviceDepthClampZeroOneFeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceCooperativeVectorFeaturesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_COOPERATIVE_VECTOR_FEATURES_NV;
		public void* pNext;
		public VkBool32 cooperativeVector;
		public VkBool32 cooperativeVectorTraining;

		public VkPhysicalDeviceCooperativeVectorFeaturesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCooperativeVectorPropertiesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_COOPERATIVE_VECTOR_PROPERTIES_NV;
		public void* pNext;
		public VkComponentTypeKHR inputType;
		public VkComponentTypeKHR inputInterpretation;
		public VkComponentTypeKHR matrixInterpretation;
		public VkComponentTypeKHR biasInterpretation;
		public VkComponentTypeKHR resultType;
		public VkBool32 transpose;

		public VkCooperativeVectorPropertiesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceCooperativeVectorPropertiesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_COOPERATIVE_VECTOR_PROPERTIES_NV;
		public void* pNext;
		public VkShaderStageFlags cooperativeVectorSupportedStages;
		public VkBool32 cooperativeVectorTrainingFloat16Accumulation;
		public VkBool32 cooperativeVectorTrainingFloat32Accumulation;
		public uint maxCooperativeVectorComponents;

		public VkPhysicalDeviceCooperativeVectorPropertiesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkConvertCooperativeVectorMatrixInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_CONVERT_COOPERATIVE_VECTOR_MATRIX_INFO_NV;
		public void* pNext;
		public UIntPtr srcSize;
		public VkDeviceOrHostAddressConstKHR srcData;
		public UIntPtr* pDstSize;
		public VkDeviceOrHostAddressKHR dstData;
		public VkComponentTypeKHR srcComponentType;
		public VkComponentTypeKHR dstComponentType;
		public uint numRows;
		public uint numColumns;
		public VkCooperativeVectorMatrixLayoutNV srcLayout;
		public UIntPtr srcStride;
		public VkCooperativeVectorMatrixLayoutNV dstLayout;
		public UIntPtr dstStride;

		public VkConvertCooperativeVectorMatrixInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceTileShadingFeaturesQCOM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_TILE_SHADING_FEATURES_QCOM;
		public void* pNext;
		public VkBool32 tileShading;
		public VkBool32 tileShadingFragmentStage;
		public VkBool32 tileShadingColorAttachments;
		public VkBool32 tileShadingDepthAttachments;
		public VkBool32 tileShadingStencilAttachments;
		public VkBool32 tileShadingInputAttachments;
		public VkBool32 tileShadingSampledAttachments;
		public VkBool32 tileShadingPerTileDraw;
		public VkBool32 tileShadingPerTileDispatch;
		public VkBool32 tileShadingDispatchTile;
		public VkBool32 tileShadingApron;
		public VkBool32 tileShadingAnisotropicApron;
		public VkBool32 tileShadingAtomicOps;
		public VkBool32 tileShadingImageProcessing;

		public VkPhysicalDeviceTileShadingFeaturesQCOM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceTileShadingPropertiesQCOM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_TILE_SHADING_PROPERTIES_QCOM;
		public void* pNext;
		public uint maxApronSize;
		public VkBool32 preferNonCoherent;
		public VkExtent2D tileGranularity;
		public VkExtent2D maxTileShadingRate;

		public VkPhysicalDeviceTileShadingPropertiesQCOM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkRenderPassTileShadingCreateInfoQCOM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_RENDER_PASS_TILE_SHADING_CREATE_INFO_QCOM;
		public void* pNext;
		public VkTileShadingRenderPassFlagsQCOM flags;
		public VkExtent2D tileApronSize;

		public VkRenderPassTileShadingCreateInfoQCOM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPerTileBeginInfoQCOM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PER_TILE_BEGIN_INFO_QCOM;
		public void* pNext;

		public VkPerTileBeginInfoQCOM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPerTileEndInfoQCOM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PER_TILE_END_INFO_QCOM;
		public void* pNext;

		public VkPerTileEndInfoQCOM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDispatchTileInfoQCOM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DISPATCH_TILE_INFO_QCOM;
		public void* pNext;

		public VkDispatchTileInfoQCOM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceFragmentDensityMapLayeredPropertiesVALVE
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_FRAGMENT_DENSITY_MAP_LAYERED_PROPERTIES_VALVE;
		public void* pNext;
		public uint maxFragmentDensityMapLayers;

		public VkPhysicalDeviceFragmentDensityMapLayeredPropertiesVALVE()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceFragmentDensityMapLayeredFeaturesVALVE
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_FRAGMENT_DENSITY_MAP_LAYERED_FEATURES_VALVE;
		public void* pNext;
		public VkBool32 fragmentDensityMapLayered;

		public VkPhysicalDeviceFragmentDensityMapLayeredFeaturesVALVE()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPipelineFragmentDensityMapLayeredCreateInfoVALVE
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PIPELINE_FRAGMENT_DENSITY_MAP_LAYERED_CREATE_INFO_VALVE;
		public void* pNext;
		public uint maxFragmentDensityMapLayers;

		public VkPipelineFragmentDensityMapLayeredCreateInfoVALVE()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSetPresentConfigNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SET_PRESENT_CONFIG_NV;
		public void* pNext;
		public uint numFramesPerBatch;
		public uint presentConfigFeedback;

		public VkSetPresentConfigNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDevicePresentMeteringFeaturesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PRESENT_METERING_FEATURES_NV;
		public void* pNext;
		public VkBool32 presentMetering;

		public VkPhysicalDevicePresentMeteringFeaturesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkExternalComputeQueueDeviceCreateInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_EXTERNAL_COMPUTE_QUEUE_DEVICE_CREATE_INFO_NV;
		public void* pNext;
		public uint reservedExternalQueues;

		public VkExternalComputeQueueDeviceCreateInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkExternalComputeQueueCreateInfoNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_EXTERNAL_COMPUTE_QUEUE_CREATE_INFO_NV;
		public void* pNext;
		public VkQueue preferredQueue;

		public VkExternalComputeQueueCreateInfoNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkExternalComputeQueueDataParamsNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_EXTERNAL_COMPUTE_QUEUE_DATA_PARAMS_NV;
		public void* pNext;
		public uint deviceIndex;

		public VkExternalComputeQueueDataParamsNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceExternalComputeQueuePropertiesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_EXTERNAL_COMPUTE_QUEUE_PROPERTIES_NV;
		public void* pNext;
		public uint externalDataSize;
		public uint maxExternalQueues;

		public VkPhysicalDeviceExternalComputeQueuePropertiesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderUniformBufferUnsizedArrayFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_UNIFORM_BUFFER_UNSIZED_ARRAY_FEATURES_EXT;
		public void* pNext;
		public VkBool32 shaderUniformBufferUnsizedArray;

		public VkPhysicalDeviceShaderUniformBufferUnsizedArrayFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderMixedFloatDotProductFeaturesVALVE
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_MIXED_FLOAT_DOT_PRODUCT_FEATURES_VALVE;
		public void* pNext;
		public VkBool32 shaderMixedFloatDotProductFloat16AccFloat32;
		public VkBool32 shaderMixedFloatDotProductFloat16AccFloat16;
		public VkBool32 shaderMixedFloatDotProductBFloat16Acc;
		public VkBool32 shaderMixedFloatDotProductFloat8AccFloat32;

		public VkPhysicalDeviceShaderMixedFloatDotProductFeaturesVALVE()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDevicePrimitiveRestartIndexFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PRIMITIVE_RESTART_INDEX_FEATURES_EXT;
		public void* pNext;
		public VkBool32 primitiveRestartIndex;

		public VkPhysicalDevicePrimitiveRestartIndexFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceFormatPackFeaturesARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_FORMAT_PACK_FEATURES_ARM;
		public void* pNext;
		public VkBool32 formatPack;

		public VkPhysicalDeviceFormatPackFeaturesARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceThrottleHintFeaturesSEC
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_THROTTLE_HINT_FEATURES_SEC;
		public void* pNext;
		public VkBool32 throttleHint;

		public VkPhysicalDeviceThrottleHintFeaturesSEC()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkThrottleHintSubmitInfoSEC
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_THROTTLE_HINT_SUBMIT_INFO_SEC;
		public void* pNext;
		public VkThrottleHintTypeSEC throttleHint;

		public VkThrottleHintSubmitInfoSEC()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkTensorDescriptionARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_TENSOR_DESCRIPTION_ARM;
		public void* pNext;
		public VkTensorTilingARM tiling;
		public VkFormat format;
		public uint dimensionCount;
		public long* pDimensions;
		public long* pStrides;
		public ulong usage;

		public VkTensorDescriptionARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkTensorCreateInfoARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_TENSOR_CREATE_INFO_ARM;
		public void* pNext;
		public ulong flags;
		public VkTensorDescriptionARM* pDescription;
		public VkSharingMode sharingMode;
		public uint queueFamilyIndexCount;
		public uint* pQueueFamilyIndices;

		public VkTensorCreateInfoARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkTensorViewCreateInfoARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_TENSOR_VIEW_CREATE_INFO_ARM;
		public void* pNext;
		public ulong flags;
		public VkTensorARM tensor;
		public VkFormat format;

		public VkTensorViewCreateInfoARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkTensorMemoryRequirementsInfoARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_TENSOR_MEMORY_REQUIREMENTS_INFO_ARM;
		public void* pNext;
		public VkTensorARM tensor;

		public VkTensorMemoryRequirementsInfoARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBindTensorMemoryInfoARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_BIND_TENSOR_MEMORY_INFO_ARM;
		public void* pNext;
		public VkTensorARM tensor;
		public VkDeviceMemory memory;
		public ulong memoryOffset;

		public VkBindTensorMemoryInfoARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkWriteDescriptorSetTensorARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_WRITE_DESCRIPTOR_SET_TENSOR_ARM;
		public void* pNext;
		public uint tensorViewCount;
		public VkTensorViewARM* pTensorViews;

		public VkWriteDescriptorSetTensorARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkTensorFormatPropertiesARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_TENSOR_FORMAT_PROPERTIES_ARM;
		public void* pNext;
		public ulong optimalTilingTensorFeatures;
		public ulong linearTilingTensorFeatures;

		public VkTensorFormatPropertiesARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceTensorPropertiesARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_TENSOR_PROPERTIES_ARM;
		public void* pNext;
		public uint maxTensorDimensionCount;
		public ulong maxTensorElements;
		public ulong maxPerDimensionTensorElements;
		public long maxTensorStride;
		public ulong maxTensorSize;
		public uint maxTensorShaderAccessArrayLength;
		public uint maxTensorShaderAccessSize;
		public uint maxDescriptorSetStorageTensors;
		public uint maxPerStageDescriptorSetStorageTensors;
		public uint maxDescriptorSetUpdateAfterBindStorageTensors;
		public uint maxPerStageDescriptorUpdateAfterBindStorageTensors;
		public VkBool32 shaderStorageTensorArrayNonUniformIndexingNative;
		public VkShaderStageFlags shaderTensorSupportedStages;

		public VkPhysicalDeviceTensorPropertiesARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkTensorMemoryBarrierARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_TENSOR_MEMORY_BARRIER_ARM;
		public void* pNext;
		public ulong srcStageMask;
		public ulong srcAccessMask;
		public ulong dstStageMask;
		public ulong dstAccessMask;
		public uint srcQueueFamilyIndex;
		public uint dstQueueFamilyIndex;
		public VkTensorARM tensor;

		public VkTensorMemoryBarrierARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkTensorDependencyInfoARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_TENSOR_DEPENDENCY_INFO_ARM;
		public void* pNext;
		public uint tensorMemoryBarrierCount;
		public VkTensorMemoryBarrierARM* pTensorMemoryBarriers;

		public VkTensorDependencyInfoARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceTensorFeaturesARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_TENSOR_FEATURES_ARM;
		public void* pNext;
		public VkBool32 tensorNonPacked;
		public VkBool32 shaderTensorAccess;
		public VkBool32 shaderStorageTensorArrayDynamicIndexing;
		public VkBool32 shaderStorageTensorArrayNonUniformIndexing;
		public VkBool32 descriptorBindingStorageTensorUpdateAfterBind;
		public VkBool32 tensors;

		public VkPhysicalDeviceTensorFeaturesARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDeviceTensorMemoryRequirementsARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEVICE_TENSOR_MEMORY_REQUIREMENTS_ARM;
		public void* pNext;
		public VkTensorCreateInfoARM* pCreateInfo;

		public VkDeviceTensorMemoryRequirementsARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCopyTensorInfoARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_COPY_TENSOR_INFO_ARM;
		public void* pNext;
		public VkTensorARM srcTensor;
		public VkTensorARM dstTensor;
		public uint regionCount;
		public VkTensorCopyARM* pRegions;

		public VkCopyTensorInfoARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkTensorCopyARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_TENSOR_COPY_ARM;
		public void* pNext;
		public uint dimensionCount;
		public ulong* pSrcOffset;
		public ulong* pDstOffset;
		public ulong* pExtent;

		public VkTensorCopyARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMemoryDedicatedAllocateInfoTensorARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_MEMORY_DEDICATED_ALLOCATE_INFO_TENSOR_ARM;
		public void* pNext;
		public VkTensorARM tensor;

		public VkMemoryDedicatedAllocateInfoTensorARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceDescriptorBufferTensorPropertiesARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DESCRIPTOR_BUFFER_TENSOR_PROPERTIES_ARM;
		public void* pNext;
		public UIntPtr tensorCaptureReplayDescriptorDataSize;
		public UIntPtr tensorViewCaptureReplayDescriptorDataSize;
		public UIntPtr tensorDescriptorSize;

		public VkPhysicalDeviceDescriptorBufferTensorPropertiesARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceDescriptorBufferTensorFeaturesARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DESCRIPTOR_BUFFER_TENSOR_FEATURES_ARM;
		public void* pNext;
		public VkBool32 descriptorBufferTensorDescriptors;

		public VkPhysicalDeviceDescriptorBufferTensorFeaturesARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkTensorCaptureDescriptorDataInfoARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_TENSOR_CAPTURE_DESCRIPTOR_DATA_INFO_ARM;
		public void* pNext;
		public VkTensorARM tensor;

		public VkTensorCaptureDescriptorDataInfoARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkTensorViewCaptureDescriptorDataInfoARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_TENSOR_VIEW_CAPTURE_DESCRIPTOR_DATA_INFO_ARM;
		public void* pNext;
		public VkTensorViewARM tensorView;

		public VkTensorViewCaptureDescriptorDataInfoARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDescriptorGetTensorInfoARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DESCRIPTOR_GET_TENSOR_INFO_ARM;
		public void* pNext;
		public VkTensorViewARM tensorView;

		public VkDescriptorGetTensorInfoARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkFrameBoundaryTensorsARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_FRAME_BOUNDARY_TENSORS_ARM;
		public void* pNext;
		public uint tensorCount;
		public VkTensorARM* pTensors;

		public VkFrameBoundaryTensorsARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceExternalTensorInfoARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_EXTERNAL_TENSOR_INFO_ARM;
		public void* pNext;
		public ulong flags;
		public VkTensorDescriptionARM* pDescription;
		public VkExternalMemoryHandleTypeFlags handleType;

		public VkPhysicalDeviceExternalTensorInfoARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkExternalTensorPropertiesARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_EXTERNAL_TENSOR_PROPERTIES_ARM;
		public void* pNext;
		public VkExternalMemoryProperties externalMemoryProperties;

		public VkExternalTensorPropertiesARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkExternalMemoryTensorCreateInfoARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_EXTERNAL_MEMORY_TENSOR_CREATE_INFO_ARM;
		public void* pNext;
		public VkExternalMemoryHandleTypeFlags handleTypes;

		public VkExternalMemoryTensorCreateInfoARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderFloat8FeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_FLOAT8_FEATURES_EXT;
		public void* pNext;
		public VkBool32 shaderFloat8;
		public VkBool32 shaderFloat8CooperativeMatrix;

		public VkPhysicalDeviceShaderFloat8FeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSurfaceCreateInfoOHOS
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SURFACE_CREATE_INFO_OHOS;
		public void* pNext;
		public uint flags;
		public IntPtr window;

		public VkSurfaceCreateInfoOHOS()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceDataGraphFeaturesARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DATA_GRAPH_FEATURES_ARM;
		public void* pNext;
		public VkBool32 dataGraph;
		public VkBool32 dataGraphUpdateAfterBind;
		public VkBool32 dataGraphSpecializationConstants;
		public VkBool32 dataGraphDescriptorBuffer;
		public VkBool32 dataGraphShaderModule;

		public VkPhysicalDeviceDataGraphFeaturesARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDataGraphPipelineConstantTensorSemiStructuredSparsityInfoARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DATA_GRAPH_PIPELINE_CONSTANT_TENSOR_SEMI_STRUCTURED_SPARSITY_INFO_ARM;
		public void* pNext;
		public uint dimension;
		public uint zeroCount;
		public uint groupSize;

		public VkDataGraphPipelineConstantTensorSemiStructuredSparsityInfoARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDataGraphPipelineConstantARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DATA_GRAPH_PIPELINE_CONSTANT_ARM;
		public void* pNext;
		public uint id;
		public void* pConstantData;

		public VkDataGraphPipelineConstantARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDataGraphPipelineResourceInfoARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DATA_GRAPH_PIPELINE_RESOURCE_INFO_ARM;
		public void* pNext;
		public uint descriptorSet;
		public uint binding;
		public uint arrayElement;

		public VkDataGraphPipelineResourceInfoARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDataGraphPipelineResourceInfoImageLayoutARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DATA_GRAPH_PIPELINE_RESOURCE_INFO_IMAGE_LAYOUT_ARM;
		public void* pNext;
		public VkImageLayout layout;

		public VkDataGraphPipelineResourceInfoImageLayoutARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDataGraphPipelineCompilerControlCreateInfoARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DATA_GRAPH_PIPELINE_COMPILER_CONTROL_CREATE_INFO_ARM;
		public void* pNext;
		public byte* pVendorOptions;

		public VkDataGraphPipelineCompilerControlCreateInfoARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDataGraphPipelineCreateInfoARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DATA_GRAPH_PIPELINE_CREATE_INFO_ARM;
		public void* pNext;
		public ulong flags;
		public VkPipelineLayout layout;
		public uint resourceInfoCount;
		public VkDataGraphPipelineResourceInfoARM* pResourceInfos;

		public VkDataGraphPipelineCreateInfoARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDataGraphPipelineShaderModuleCreateInfoARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DATA_GRAPH_PIPELINE_SHADER_MODULE_CREATE_INFO_ARM;
		public void* pNext;
		public VkShaderModule module;
		public byte* pName;
		public VkSpecializationInfo* pSpecializationInfo;
		public uint constantCount;
		public VkDataGraphPipelineConstantARM* pConstants;

		public VkDataGraphPipelineShaderModuleCreateInfoARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDataGraphPipelineSessionCreateInfoARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DATA_GRAPH_PIPELINE_SESSION_CREATE_INFO_ARM;
		public void* pNext;
		public ulong flags;
		public VkPipeline dataGraphPipeline;

		public VkDataGraphPipelineSessionCreateInfoARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDataGraphPipelineSessionBindPointRequirementsInfoARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DATA_GRAPH_PIPELINE_SESSION_BIND_POINT_REQUIREMENTS_INFO_ARM;
		public void* pNext;
		public VkDataGraphPipelineSessionARM session;

		public VkDataGraphPipelineSessionBindPointRequirementsInfoARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDataGraphPipelineSessionBindPointRequirementARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DATA_GRAPH_PIPELINE_SESSION_BIND_POINT_REQUIREMENT_ARM;
		public void* pNext;
		public VkDataGraphPipelineSessionBindPointARM bindPoint;
		public VkDataGraphPipelineSessionBindPointTypeARM bindPointType;
		public uint numObjects;

		public VkDataGraphPipelineSessionBindPointRequirementARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDataGraphPipelineSessionMemoryRequirementsInfoARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DATA_GRAPH_PIPELINE_SESSION_MEMORY_REQUIREMENTS_INFO_ARM;
		public void* pNext;
		public VkDataGraphPipelineSessionARM session;
		public VkDataGraphPipelineSessionBindPointARM bindPoint;
		public uint objectIndex;

		public VkDataGraphPipelineSessionMemoryRequirementsInfoARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBindDataGraphPipelineSessionMemoryInfoARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_BIND_DATA_GRAPH_PIPELINE_SESSION_MEMORY_INFO_ARM;
		public void* pNext;
		public VkDataGraphPipelineSessionARM session;
		public VkDataGraphPipelineSessionBindPointARM bindPoint;
		public uint objectIndex;
		public VkDeviceMemory memory;
		public ulong memoryOffset;

		public VkBindDataGraphPipelineSessionMemoryInfoARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDataGraphPipelineInfoARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DATA_GRAPH_PIPELINE_INFO_ARM;
		public void* pNext;
		public VkPipeline dataGraphPipeline;

		public VkDataGraphPipelineInfoARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDataGraphPipelinePropertyQueryResultARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DATA_GRAPH_PIPELINE_PROPERTY_QUERY_RESULT_ARM;
		public void* pNext;
		public VkDataGraphPipelinePropertyARM property;
		public VkBool32 isText;
		public UIntPtr dataSize;
		public void* pData;

		public VkDataGraphPipelinePropertyQueryResultARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDataGraphPipelineIdentifierCreateInfoARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DATA_GRAPH_PIPELINE_IDENTIFIER_CREATE_INFO_ARM;
		public void* pNext;
		public uint identifierSize;
		public byte* pIdentifier;

		public VkDataGraphPipelineIdentifierCreateInfoARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDataGraphPipelineDispatchInfoARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DATA_GRAPH_PIPELINE_DISPATCH_INFO_ARM;
		public void* pNext;
		public ulong flags;

		public VkDataGraphPipelineDispatchInfoARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceDataGraphProcessingEngineARM
	{
		public VkPhysicalDeviceDataGraphProcessingEngineTypeARM type;
		public VkBool32 isForeign;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceDataGraphOperationSupportARM
	{
		public VkPhysicalDeviceDataGraphOperationTypeARM operationType;
		public fixed byte name[(int)VulkanNative.VK_MAX_PHYSICAL_DEVICE_DATA_GRAPH_OPERATION_SET_NAME_SIZE_ARM];
		public uint version;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkQueueFamilyDataGraphPropertiesARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_QUEUE_FAMILY_DATA_GRAPH_PROPERTIES_ARM;
		public void* pNext;
		public VkPhysicalDeviceDataGraphProcessingEngineARM engine;
		public VkPhysicalDeviceDataGraphOperationSupportARM operation;

		public VkQueueFamilyDataGraphPropertiesARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceQueueFamilyDataGraphProcessingEngineInfoARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_QUEUE_FAMILY_DATA_GRAPH_PROCESSING_ENGINE_INFO_ARM;
		public void* pNext;
		public uint queueFamilyIndex;
		public VkPhysicalDeviceDataGraphProcessingEngineTypeARM engineType;

		public VkPhysicalDeviceQueueFamilyDataGraphProcessingEngineInfoARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkQueueFamilyDataGraphProcessingEnginePropertiesARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_QUEUE_FAMILY_DATA_GRAPH_PROCESSING_ENGINE_PROPERTIES_ARM;
		public void* pNext;
		public VkExternalSemaphoreHandleTypeFlags foreignSemaphoreHandleTypes;
		public VkExternalMemoryHandleTypeFlags foreignMemoryHandleTypes;

		public VkQueueFamilyDataGraphProcessingEnginePropertiesARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDataGraphProcessingEngineCreateInfoARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DATA_GRAPH_PROCESSING_ENGINE_CREATE_INFO_ARM;
		public void* pNext;
		public uint processingEngineCount;
		public VkPhysicalDeviceDataGraphProcessingEngineARM* pProcessingEngines;

		public VkDataGraphProcessingEngineCreateInfoARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDevicePipelineCacheIncrementalModeFeaturesSEC
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PIPELINE_CACHE_INCREMENTAL_MODE_FEATURES_SEC;
		public void* pNext;
		public VkBool32 pipelineCacheIncrementalMode;

		public VkPhysicalDevicePipelineCacheIncrementalModeFeaturesSEC()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDataGraphPipelineBuiltinModelCreateInfoQCOM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DATA_GRAPH_PIPELINE_BUILTIN_MODEL_CREATE_INFO_QCOM;
		public void* pNext;
		public VkPhysicalDeviceDataGraphOperationSupportARM* pOperation;

		public VkDataGraphPipelineBuiltinModelCreateInfoQCOM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceDataGraphModelFeaturesQCOM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DATA_GRAPH_MODEL_FEATURES_QCOM;
		public void* pNext;
		public VkBool32 dataGraphModel;

		public VkPhysicalDeviceDataGraphModelFeaturesQCOM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderUntypedPointersFeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_UNTYPED_POINTERS_FEATURES_KHR;
		public void* pNext;
		public VkBool32 shaderUntypedPointers;

		public VkPhysicalDeviceShaderUntypedPointersFeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkNativeBufferOHOS
	{
		public VkStructureType sType;
		public void* pNext;
		public IntPtr handle;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSwapchainImageCreateInfoOHOS
	{
		public VkStructureType sType;
		public void* pNext;
		public VkSwapchainImageUsageFlagsOHOS usage;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDevicePresentationPropertiesOHOS
	{
		public VkStructureType sType;
		public void* pNext;
		public VkBool32 sharedImage;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceVideoEncodeRgbConversionFeaturesVALVE
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VIDEO_ENCODE_RGB_CONVERSION_FEATURES_VALVE;
		public void* pNext;
		public VkBool32 videoEncodeRgbConversion;

		public VkPhysicalDeviceVideoEncodeRgbConversionFeaturesVALVE()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeRgbConversionCapabilitiesVALVE
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_RGB_CONVERSION_CAPABILITIES_VALVE;
		public void* pNext;
		public VkVideoEncodeRgbModelConversionFlagsVALVE rgbModels;
		public VkVideoEncodeRgbRangeCompressionFlagsVALVE rgbRanges;
		public VkVideoEncodeRgbChromaOffsetFlagsVALVE xChromaOffsets;
		public VkVideoEncodeRgbChromaOffsetFlagsVALVE yChromaOffsets;

		public VkVideoEncodeRgbConversionCapabilitiesVALVE()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeProfileRgbConversionInfoVALVE
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_PROFILE_RGB_CONVERSION_INFO_VALVE;
		public void* pNext;
		public VkBool32 performEncodeRgbConversion;

		public VkVideoEncodeProfileRgbConversionInfoVALVE()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkVideoEncodeSessionRgbConversionCreateInfoVALVE
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_VIDEO_ENCODE_SESSION_RGB_CONVERSION_CREATE_INFO_VALVE;
		public void* pNext;
		public VkVideoEncodeRgbModelConversionFlagsVALVE rgbModel;
		public VkVideoEncodeRgbRangeCompressionFlagsVALVE rgbRange;
		public VkVideoEncodeRgbChromaOffsetFlagsVALVE xChromaOffset;
		public VkVideoEncodeRgbChromaOffsetFlagsVALVE yChromaOffset;

		public VkVideoEncodeSessionRgbConversionCreateInfoVALVE()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShader64BitIndexingFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_64_BIT_INDEXING_FEATURES_EXT;
		public void* pNext;
		public VkBool32 shader64BitIndexing;

		public VkPhysicalDeviceShader64BitIndexingFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkNativeBufferUsageOHOS
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_NATIVE_BUFFER_USAGE_OHOS;
		public void* pNext;
		public ulong OHOSNativeBufferUsage;

		public VkNativeBufferUsageOHOS()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkNativeBufferPropertiesOHOS
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_NATIVE_BUFFER_PROPERTIES_OHOS;
		public void* pNext;
		public ulong allocationSize;
		public uint memoryTypeBits;

		public VkNativeBufferPropertiesOHOS()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkNativeBufferFormatPropertiesOHOS
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_NATIVE_BUFFER_FORMAT_PROPERTIES_OHOS;
		public void* pNext;
		public VkFormat format;
		public ulong externalFormat;
		public VkFormatFeatureFlags formatFeatures;
		public VkComponentMapping samplerYcbcrConversionComponents;
		public VkSamplerYcbcrModelConversion suggestedYcbcrModel;
		public VkSamplerYcbcrRange suggestedYcbcrRange;
		public VkChromaLocation suggestedXChromaOffset;
		public VkChromaLocation suggestedYChromaOffset;

		public VkNativeBufferFormatPropertiesOHOS()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImportNativeBufferInfoOHOS
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMPORT_NATIVE_BUFFER_INFO_OHOS;
		public void* pNext;
		public IntPtr buffer;

		public VkImportNativeBufferInfoOHOS()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMemoryGetNativeBufferInfoOHOS
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_MEMORY_GET_NATIVE_BUFFER_INFO_OHOS;
		public void* pNext;
		public VkDeviceMemory memory;

		public VkMemoryGetNativeBufferInfoOHOS()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkExternalFormatOHOS
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_EXTERNAL_FORMAT_OHOS;
		public void* pNext;
		public ulong externalFormat;

		public VkExternalFormatOHOS()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPerfHintInfoQCOM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PERF_HINT_INFO_QCOM;
		public void* pNext;
		public VkPerfHintTypeQCOM type;
		public uint scale;

		public VkPerfHintInfoQCOM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceQueuePerfHintFeaturesQCOM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_QUEUE_PERF_HINT_FEATURES_QCOM;
		public void* pNext;
		public VkBool32 queuePerfHint;

		public VkPhysicalDeviceQueuePerfHintFeaturesQCOM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceQueuePerfHintPropertiesQCOM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_QUEUE_PERF_HINT_PROPERTIES_QCOM;
		public void* pNext;
		public VkQueueFlags supportedQueues;

		public VkPhysicalDeviceQueuePerfHintPropertiesQCOM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDevicePerformanceCountersByRegionFeaturesARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PERFORMANCE_COUNTERS_BY_REGION_FEATURES_ARM;
		public void* pNext;
		public VkBool32 performanceCountersByRegion;

		public VkPhysicalDevicePerformanceCountersByRegionFeaturesARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDevicePerformanceCountersByRegionPropertiesARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PERFORMANCE_COUNTERS_BY_REGION_PROPERTIES_ARM;
		public void* pNext;
		public uint maxPerRegionPerformanceCounters;
		public VkExtent2D performanceCounterRegionSize;
		public uint rowStrideAlignment;
		public uint regionAlignment;
		public VkBool32 identityTransformOrder;

		public VkPhysicalDevicePerformanceCountersByRegionPropertiesARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPerformanceCounterARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PERFORMANCE_COUNTER_ARM;
		public void* pNext;
		public uint counterID;

		public VkPerformanceCounterARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPerformanceCounterDescriptionARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PERFORMANCE_COUNTER_DESCRIPTION_ARM;
		public void* pNext;
		public uint flags;
		public fixed byte name[(int)VulkanNative.VK_MAX_DESCRIPTION_SIZE];

		public VkPerformanceCounterDescriptionARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkRenderPassPerformanceCountersByRegionBeginInfoARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_RENDER_PASS_PERFORMANCE_COUNTERS_BY_REGION_BEGIN_INFO_ARM;
		public void* pNext;
		public uint counterAddressCount;
		public ulong* pCounterAddresses;
		public VkBool32 serializeRegions;
		public uint counterIndexCount;
		public uint* pCounterIndices;

		public VkRenderPassPerformanceCountersByRegionBeginInfoARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkComputeOccupancyPriorityParametersNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_COMPUTE_OCCUPANCY_PRIORITY_PARAMETERS_NV;
		public void* pNext;
		public float occupancyPriority;
		public float occupancyThrottling;

		public VkComputeOccupancyPriorityParametersNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceComputeOccupancyPriorityFeaturesNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_COMPUTE_OCCUPANCY_PRIORITY_FEATURES_NV;
		public void* pNext;
		public VkBool32 computeOccupancyPriority;

		public VkPhysicalDeviceComputeOccupancyPriorityFeaturesNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderLongVectorFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_LONG_VECTOR_FEATURES_EXT;
		public void* pNext;
		public VkBool32 longVector;

		public VkPhysicalDeviceShaderLongVectorFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderLongVectorPropertiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_LONG_VECTOR_PROPERTIES_EXT;
		public void* pNext;
		public uint maxVectorComponents;

		public VkPhysicalDeviceShaderLongVectorPropertiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceTextureCompressionASTC3DFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_TEXTURE_COMPRESSION_ASTC_3D_FEATURES_EXT;
		public void* pNext;
		public VkBool32 textureCompressionASTC_3D;

		public VkPhysicalDeviceTextureCompressionASTC3DFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderSubgroupPartitionedFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_SUBGROUP_PARTITIONED_FEATURES_EXT;
		public void* pNext;
		public VkBool32 shaderSubgroupPartitioned;

		public VkPhysicalDeviceShaderSubgroupPartitionedFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkHostAddressRangeEXT
	{
		public void* address;
		public UIntPtr size;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkHostAddressRangeConstEXT
	{
		public void* address;
		public UIntPtr size;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkTexelBufferDescriptorInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_TEXEL_BUFFER_DESCRIPTOR_INFO_EXT;
		public void* pNext;
		public VkFormat format;
		public VkDeviceAddressRangeKHR addressRange;

		public VkTexelBufferDescriptorInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageDescriptorInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMAGE_DESCRIPTOR_INFO_EXT;
		public void* pNext;
		public VkImageViewCreateInfo* pView;
		public VkImageLayout layout;

		public VkImageDescriptorInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkResourceDescriptorInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_RESOURCE_DESCRIPTOR_INFO_EXT;
		public void* pNext;
		public VkDescriptorType type;
		public VkResourceDescriptorDataEXT data;

		public VkResourceDescriptorInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBindHeapInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_BIND_HEAP_INFO_EXT;
		public void* pNext;
		public VkDeviceAddressRangeKHR heapRange;
		public ulong reservedRangeOffset;
		public ulong reservedRangeSize;

		public VkBindHeapInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPushDataInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PUSH_DATA_INFO_EXT;
		public void* pNext;
		public uint offset;
		public VkHostAddressRangeConstEXT data;

		public VkPushDataInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDescriptorMappingSourceConstantOffsetEXT
	{
		public uint heapOffset;
		public uint heapArrayStride;
		public VkSamplerCreateInfo* pEmbeddedSampler;
		public uint samplerHeapOffset;
		public uint samplerHeapArrayStride;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDescriptorMappingSourcePushIndexEXT
	{
		public uint heapOffset;
		public uint pushOffset;
		public uint heapIndexStride;
		public uint heapArrayStride;
		public VkSamplerCreateInfo* pEmbeddedSampler;
		public VkBool32 useCombinedImageSamplerIndex;
		public uint samplerHeapOffset;
		public uint samplerPushOffset;
		public uint samplerHeapIndexStride;
		public uint samplerHeapArrayStride;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDescriptorMappingSourceIndirectIndexEXT
	{
		public uint heapOffset;
		public uint pushOffset;
		public uint addressOffset;
		public uint heapIndexStride;
		public uint heapArrayStride;
		public VkSamplerCreateInfo* pEmbeddedSampler;
		public VkBool32 useCombinedImageSamplerIndex;
		public uint samplerHeapOffset;
		public uint samplerPushOffset;
		public uint samplerAddressOffset;
		public uint samplerHeapIndexStride;
		public uint samplerHeapArrayStride;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDescriptorMappingSourceIndirectIndexArrayEXT
	{
		public uint heapOffset;
		public uint pushOffset;
		public uint addressOffset;
		public uint heapIndexStride;
		public VkSamplerCreateInfo* pEmbeddedSampler;
		public VkBool32 useCombinedImageSamplerIndex;
		public uint samplerHeapOffset;
		public uint samplerPushOffset;
		public uint samplerAddressOffset;
		public uint samplerHeapIndexStride;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDescriptorMappingSourceHeapDataEXT
	{
		public uint heapOffset;
		public uint pushOffset;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDescriptorMappingSourceShaderRecordIndexEXT
	{
		public uint heapOffset;
		public uint shaderRecordOffset;
		public uint heapIndexStride;
		public uint heapArrayStride;
		public VkSamplerCreateInfo* pEmbeddedSampler;
		public VkBool32 useCombinedImageSamplerIndex;
		public uint samplerHeapOffset;
		public uint samplerShaderRecordOffset;
		public uint samplerHeapIndexStride;
		public uint samplerHeapArrayStride;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDescriptorMappingSourceIndirectAddressEXT
	{
		public uint pushOffset;
		public uint addressOffset;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDescriptorSetAndBindingMappingEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DESCRIPTOR_SET_AND_BINDING_MAPPING_EXT;
		public void* pNext;
		public uint descriptorSet;
		public uint firstBinding;
		public uint bindingCount;
		public VkSpirvResourceTypeFlagsEXT resourceMask;
		public VkDescriptorMappingSourceEXT source;
		public VkDescriptorMappingSourceDataEXT sourceData;

		public VkDescriptorSetAndBindingMappingEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkShaderDescriptorSetAndBindingMappingInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SHADER_DESCRIPTOR_SET_AND_BINDING_MAPPING_INFO_EXT;
		public void* pNext;
		public uint mappingCount;
		public VkDescriptorSetAndBindingMappingEXT* pMappings;

		public VkShaderDescriptorSetAndBindingMappingInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSamplerCustomBorderColorIndexCreateInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SAMPLER_CUSTOM_BORDER_COLOR_INDEX_CREATE_INFO_EXT;
		public void* pNext;
		public uint index;

		public VkSamplerCustomBorderColorIndexCreateInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkOpaqueCaptureDataCreateInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_OPAQUE_CAPTURE_DATA_CREATE_INFO_EXT;
		public void* pNext;
		public VkHostAddressRangeConstEXT* pData;

		public VkOpaqueCaptureDataCreateInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkIndirectCommandsLayoutPushDataTokenNV
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_INDIRECT_COMMANDS_LAYOUT_PUSH_DATA_TOKEN_NV;
		public void* pNext;
		public uint pushDataOffset;
		public uint pushDataSize;

		public VkIndirectCommandsLayoutPushDataTokenNV()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkSubsampledImageFormatPropertiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SUBSAMPLED_IMAGE_FORMAT_PROPERTIES_EXT;
		public void* pNext;
		public uint subsampledImageDescriptorCount;

		public VkSubsampledImageFormatPropertiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderSplitBarrierFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_SPLIT_BARRIER_FEATURES_EXT;
		public void* pNext;
		public VkBool32 shaderSplitBarrier;

		public VkPhysicalDeviceShaderSplitBarrierFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderSplitBarrierPropertiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_SPLIT_BARRIER_PROPERTIES_EXT;
		public void* pNext;
		public uint splitBarrierReservedSharedMemory;

		public VkPhysicalDeviceShaderSplitBarrierPropertiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceDescriptorHeapFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DESCRIPTOR_HEAP_FEATURES_EXT;
		public void* pNext;
		public VkBool32 descriptorHeap;
		public VkBool32 descriptorHeapCaptureReplay;

		public VkPhysicalDeviceDescriptorHeapFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceDescriptorHeapPropertiesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DESCRIPTOR_HEAP_PROPERTIES_EXT;
		public void* pNext;
		public ulong samplerHeapAlignment;
		public ulong resourceHeapAlignment;
		public ulong maxSamplerHeapSize;
		public ulong maxResourceHeapSize;
		public ulong minSamplerHeapReservedRange;
		public ulong minSamplerHeapReservedRangeWithEmbedded;
		public ulong minResourceHeapReservedRange;
		public ulong samplerDescriptorSize;
		public ulong imageDescriptorSize;
		public ulong bufferDescriptorSize;
		public ulong samplerDescriptorAlignment;
		public ulong imageDescriptorAlignment;
		public ulong bufferDescriptorAlignment;
		public ulong maxPushDataSize;
		public UIntPtr imageCaptureReplayOpaqueDataSize;
		public uint maxDescriptorHeapEmbeddedSamplers;
		public uint samplerYcbcrConversionCount;
		public VkBool32 sparseDescriptorHeaps;
		public VkBool32 protectedDescriptorHeaps;

		public VkPhysicalDeviceDescriptorHeapPropertiesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCommandBufferInheritanceDescriptorHeapInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_COMMAND_BUFFER_INHERITANCE_DESCRIPTOR_HEAP_INFO_EXT;
		public void* pNext;
		public VkBindHeapInfoEXT* pSamplerHeapBindInfo;
		public VkBindHeapInfoEXT* pResourceHeapBindInfo;

		public VkCommandBufferInheritanceDescriptorHeapInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceDescriptorHeapTensorPropertiesARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DESCRIPTOR_HEAP_TENSOR_PROPERTIES_ARM;
		public void* pNext;
		public ulong tensorDescriptorSize;
		public ulong tensorDescriptorAlignment;
		public UIntPtr tensorCaptureReplayOpaqueDataSize;

		public VkPhysicalDeviceDescriptorHeapTensorPropertiesARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderInstrumentationFeaturesARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_INSTRUMENTATION_FEATURES_ARM;
		public void* pNext;
		public VkBool32 shaderInstrumentation;

		public VkPhysicalDeviceShaderInstrumentationFeaturesARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderInstrumentationPropertiesARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_INSTRUMENTATION_PROPERTIES_ARM;
		public void* pNext;
		public uint numMetrics;
		public VkBool32 perBasicBlockGranularity;

		public VkPhysicalDeviceShaderInstrumentationPropertiesARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkShaderInstrumentationCreateInfoARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SHADER_INSTRUMENTATION_CREATE_INFO_ARM;
		public void* pNext;

		public VkShaderInstrumentationCreateInfoARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkShaderInstrumentationMetricDescriptionARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_SHADER_INSTRUMENTATION_METRIC_DESCRIPTION_ARM;
		public void* pNext;
		public fixed byte name[(int)VulkanNative.VK_MAX_DESCRIPTION_SIZE];
		public fixed byte description[(int)VulkanNative.VK_MAX_DESCRIPTION_SIZE];

		public VkShaderInstrumentationMetricDescriptionARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkShaderInstrumentationMetricDataHeaderARM
	{
		public uint resultIndex;
		public uint resultSubIndex;
		public VkShaderStageFlags stages;
		public uint basicBlockIndex;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDeviceAddressRangeKHR
	{
		public ulong address;
		public ulong size;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDeviceMemoryCopyKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEVICE_MEMORY_COPY_KHR;
		public void* pNext;
		public VkDeviceAddressRangeKHR srcRange;
		public VkAddressCommandFlagsKHR srcFlags;
		public VkDeviceAddressRangeKHR dstRange;
		public VkAddressCommandFlagsKHR dstFlags;

		public VkDeviceMemoryCopyKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCopyDeviceMemoryInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_COPY_DEVICE_MEMORY_INFO_KHR;
		public void* pNext;
		public uint regionCount;
		public VkDeviceMemoryCopyKHR* pRegions;

		public VkCopyDeviceMemoryInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDeviceMemoryImageCopyKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEVICE_MEMORY_IMAGE_COPY_KHR;
		public void* pNext;
		public VkDeviceAddressRangeKHR addressRange;
		public VkAddressCommandFlagsKHR addressFlags;
		public uint addressRowLength;
		public uint addressImageHeight;
		public VkImageSubresourceLayers imageSubresource;
		public VkImageLayout imageLayout;
		public VkOffset3D imageOffset;
		public VkExtent3D imageExtent;

		public VkDeviceMemoryImageCopyKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkCopyDeviceMemoryImageInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_COPY_DEVICE_MEMORY_IMAGE_INFO_KHR;
		public void* pNext;
		public VkImage image;
		public uint regionCount;
		public VkDeviceMemoryImageCopyKHR* pRegions;

		public VkCopyDeviceMemoryImageInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMemoryRangeBarriersInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_MEMORY_RANGE_BARRIERS_INFO_KHR;
		public void* pNext;
		public uint memoryRangeBarrierCount;
		public VkMemoryRangeBarrierKHR* pMemoryRangeBarriers;

		public VkMemoryRangeBarriersInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMemoryRangeBarrierKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_MEMORY_RANGE_BARRIER_KHR;
		public void* pNext;
		public ulong srcStageMask;
		public ulong srcAccessMask;
		public ulong dstStageMask;
		public ulong dstAccessMask;
		public uint srcQueueFamilyIndex;
		public uint dstQueueFamilyIndex;
		public VkDeviceAddressRangeKHR addressRange;
		public VkAddressCommandFlagsKHR addressFlags;

		public VkMemoryRangeBarrierKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceDeviceAddressCommandsFeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DEVICE_ADDRESS_COMMANDS_FEATURES_KHR;
		public void* pNext;
		public VkBool32 deviceAddressCommands;

		public VkPhysicalDeviceDeviceAddressCommandsFeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceVertexAddressBindingUnrestrictedFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VERTEX_ADDRESS_BINDING_UNRESTRICTED_FEATURES_EXT;
		public void* pNext;
		public VkBool32 vertexAddressBindingUnrestricted;

		public VkPhysicalDeviceVertexAddressBindingUnrestrictedFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkConditionalRenderingBeginInfo2EXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_CONDITIONAL_RENDERING_BEGIN_INFO_2_EXT;
		public void* pNext;
		public VkDeviceAddressRangeKHR addressRange;
		public VkAddressCommandFlagsKHR addressFlags;
		public VkConditionalRenderingFlagsEXT flags;

		public VkConditionalRenderingBeginInfo2EXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkAccelerationStructureCreateInfo2KHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_ACCELERATION_STRUCTURE_CREATE_INFO_2_KHR;
		public void* pNext;
		public VkAccelerationStructureCreateFlagsKHR createFlags;
		public VkDeviceAddressRangeKHR addressRange;
		public VkAddressCommandFlagsKHR addressFlags;
		public VkAccelerationStructureTypeKHR type;

		public VkAccelerationStructureCreateInfo2KHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBindIndexBuffer3InfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_BIND_INDEX_BUFFER_3_INFO_KHR;
		public void* pNext;
		public VkDeviceAddressRangeKHR addressRange;
		public VkAddressCommandFlagsKHR addressFlags;
		public VkIndexType indexType;

		public VkBindIndexBuffer3InfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBindVertexBuffer3InfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_BIND_VERTEX_BUFFER_3_INFO_KHR;
		public void* pNext;
		public VkBool32 setStride;
		public VkStridedDeviceAddressRangeKHR addressRange;
		public VkAddressCommandFlagsKHR addressFlags;

		public VkBindVertexBuffer3InfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDrawIndirect2InfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DRAW_INDIRECT_2_INFO_KHR;
		public void* pNext;
		public VkStridedDeviceAddressRangeKHR addressRange;
		public VkAddressCommandFlagsKHR addressFlags;
		public uint drawCount;

		public VkDrawIndirect2InfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDrawIndirectCount2InfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DRAW_INDIRECT_COUNT_2_INFO_KHR;
		public void* pNext;
		public VkStridedDeviceAddressRangeKHR addressRange;
		public VkAddressCommandFlagsKHR addressFlags;
		public VkDeviceAddressRangeKHR countAddressRange;
		public VkAddressCommandFlagsKHR countAddressFlags;
		public uint maxDrawCount;

		public VkDrawIndirectCount2InfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDispatchIndirect2InfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DISPATCH_INDIRECT_2_INFO_KHR;
		public void* pNext;
		public VkDeviceAddressRangeKHR addressRange;
		public VkAddressCommandFlagsKHR addressFlags;

		public VkDispatchIndirect2InfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBindTransformFeedbackBuffer2InfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_BIND_TRANSFORM_FEEDBACK_BUFFER_2_INFO_EXT;
		public void* pNext;
		public VkDeviceAddressRangeKHR addressRange;
		public VkAddressCommandFlagsKHR addressFlags;

		public VkBindTransformFeedbackBuffer2InfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkMemoryMarkerInfoAMD
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_MEMORY_MARKER_INFO_AMD;
		public void* pNext;
		public ulong stage;
		public VkDeviceAddressRangeKHR dstRange;
		public VkAddressCommandFlagsKHR dstFlags;
		public uint marker;

		public VkMemoryMarkerInfoAMD()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderConstantDataFeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_CONSTANT_DATA_FEATURES_KHR;
		public void* pNext;
		public VkBool32 shaderConstantData;

		public VkPhysicalDeviceShaderConstantDataFeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderAbortFeaturesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_ABORT_FEATURES_KHR;
		public void* pNext;
		public VkBool32 shaderAbort;

		public VkPhysicalDeviceShaderAbortFeaturesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderAbortPropertiesKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_ABORT_PROPERTIES_KHR;
		public void* pNext;
		public ulong maxShaderAbortMessageSize;

		public VkPhysicalDeviceShaderAbortPropertiesKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDeviceFaultShaderAbortMessageInfoKHR
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DEVICE_FAULT_SHADER_ABORT_MESSAGE_INFO_KHR;
		public void* pNext;
		public ulong messageDataSize;
		public void* pMessageData;

		public VkDeviceFaultShaderAbortMessageInfoKHR()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDataGraphTOSANameQualityARM
	{
		public fixed byte name[(int)VulkanNative.VK_MAX_DATA_GRAPH_TOSA_NAME_SIZE_ARM];
		public VkDataGraphTOSAQualityFlagsARM qualityFlags;
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkQueueFamilyDataGraphTOSAPropertiesARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_QUEUE_FAMILY_DATA_GRAPH_TOSA_PROPERTIES_ARM;
		public void* pNext;
		public uint profileCount;
		public VkDataGraphTOSANameQualityARM* pProfiles;
		public uint extensionCount;
		public VkDataGraphTOSANameQualityARM* pExtensions;
		public VkDataGraphTOSALevelARM level;

		public VkQueueFamilyDataGraphTOSAPropertiesARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDataGraphPipelineSingleNodeConnectionARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DATA_GRAPH_PIPELINE_SINGLE_NODE_CONNECTION_ARM;
		public void* pNext;
		public uint set;
		public uint binding;
		public VkDataGraphPipelineNodeConnectionTypeARM connection;

		public VkDataGraphPipelineSingleNodeConnectionARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceDataGraphOpticalFlowFeaturesARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DATA_GRAPH_OPTICAL_FLOW_FEATURES_ARM;
		public void* pNext;
		public VkBool32 dataGraphOpticalFlow;

		public VkPhysicalDeviceDataGraphOpticalFlowFeaturesARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkQueueFamilyDataGraphOpticalFlowPropertiesARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_QUEUE_FAMILY_DATA_GRAPH_OPTICAL_FLOW_PROPERTIES_ARM;
		public void* pNext;
		public VkDataGraphOpticalFlowGridSizeFlagsARM supportedOutputGridSizes;
		public VkDataGraphOpticalFlowGridSizeFlagsARM supportedHintGridSizes;
		public VkBool32 hintSupported;
		public VkBool32 costSupported;
		public uint minWidth;
		public uint minHeight;
		public uint maxWidth;
		public uint maxHeight;

		public VkQueueFamilyDataGraphOpticalFlowPropertiesARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDataGraphOpticalFlowImageFormatInfoARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DATA_GRAPH_OPTICAL_FLOW_IMAGE_FORMAT_INFO_ARM;
		public void* pNext;
		public VkDataGraphOpticalFlowImageUsageFlagsARM usage;

		public VkDataGraphOpticalFlowImageFormatInfoARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDataGraphOpticalFlowImageFormatPropertiesARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DATA_GRAPH_OPTICAL_FLOW_IMAGE_FORMAT_PROPERTIES_ARM;
		public void* pNext;
		public VkFormat format;

		public VkDataGraphOpticalFlowImageFormatPropertiesARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDataGraphPipelineSingleNodeCreateInfoARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DATA_GRAPH_PIPELINE_SINGLE_NODE_CREATE_INFO_ARM;
		public void* pNext;
		public VkDataGraphPipelineNodeTypeARM nodeType;
		public uint connectionCount;
		public VkDataGraphPipelineSingleNodeConnectionARM* pConnections;

		public VkDataGraphPipelineSingleNodeCreateInfoARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDataGraphPipelineOpticalFlowCreateInfoARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DATA_GRAPH_PIPELINE_OPTICAL_FLOW_CREATE_INFO_ARM;
		public void* pNext;
		public uint width;
		public uint height;
		public VkFormat imageFormat;
		public VkFormat flowVectorFormat;
		public VkFormat costFormat;
		public VkDataGraphOpticalFlowGridSizeFlagsARM outputGridSize;
		public VkDataGraphOpticalFlowGridSizeFlagsARM hintGridSize;
		public VkDataGraphOpticalFlowPerformanceLevelARM performanceLevel;
		public VkDataGraphOpticalFlowCreateFlagsARM flags;

		public VkDataGraphPipelineOpticalFlowCreateInfoARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkDataGraphPipelineOpticalFlowDispatchInfoARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_DATA_GRAPH_PIPELINE_OPTICAL_FLOW_DISPATCH_INFO_ARM;
		public void* pNext;
		public VkDataGraphOpticalFlowExecuteFlagsARM flags;
		public uint meanFlowL1NormHint;

		public VkDataGraphPipelineOpticalFlowDispatchInfoARM()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceMultiLevelAccelerationStructureFeaturesAMDX
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_MULTI_LEVEL_ACCELERATION_STRUCTURE_FEATURES_AMDX;
		public void* pNext;
		public VkBool32 multiLevelAccelerationStructure;

		public VkPhysicalDeviceMultiLevelAccelerationStructureFeaturesAMDX()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceImageTilingControlFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_IMAGE_TILING_CONTROL_FEATURES_EXT;
		public void* pNext;
		public VkBool32 imageTilingControl;

		public VkPhysicalDeviceImageTilingControlFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkImageTilingControlCreateInfoEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_IMAGE_TILING_CONTROL_CREATE_INFO_EXT;
		public void* pNext;
		public VkImageTilingControlEXT tilingControl;

		public VkImageTilingControlCreateInfoEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceShaderOCPMicroscalingTypesFeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SHADER_OCP_MICROSCALING_TYPES_FEATURES_EXT;
		public void* pNext;
		public VkBool32 shaderFloat4;
		public VkBool32 shaderFloat6;
		public VkBool32 shaderFloat8UnsignedE8M0;
		public VkBool32 shaderMXInt8;

		public VkPhysicalDeviceShaderOCPMicroscalingTypesFeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceCooperativeMatrixMaintenance1FeaturesEXT
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_COOPERATIVE_MATRIX_MAINTENANCE_1_FEATURES_EXT;
		public void* pNext;
		public VkBool32 cooperativeMatrixProperties2;
		public VkBool32 cooperativeMatrixReductions;
		public VkBool32 cooperativeMatrixConversions;
		public VkBool32 cooperativeMatrixPerElementOperations;
		public VkBool32 cooperativeMatrixGetCoordinate;

		public VkPhysicalDeviceCooperativeMatrixMaintenance1FeaturesEXT()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceBufferDeviceAddressAllocationAlignmentFeaturesVALVE
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_BUFFER_DEVICE_ADDRESS_ALLOCATION_ALIGNMENT_FEATURES_VALVE;
		public void* pNext;
		public VkBool32 bufferDeviceAddressAllocationAlignment;

		public VkPhysicalDeviceBufferDeviceAddressAllocationAlignmentFeaturesVALVE()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceBufferDeviceAddressAllocationAlignmentPropertiesVALVE
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_BUFFER_DEVICE_ADDRESS_ALLOCATION_ALIGNMENT_PROPERTIES_VALVE;
		public void* pNext;
		public uint maxBufferDeviceAddressAllocationAlignment;

		public VkPhysicalDeviceBufferDeviceAddressAllocationAlignmentPropertiesVALVE()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkBufferDeviceAddressAlignmentAllocateInfoVALVE
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_BUFFER_DEVICE_ADDRESS_ALIGNMENT_ALLOCATE_INFO_VALVE;
		public void* pNext;
		public uint alignment;

		public VkBufferDeviceAddressAlignmentAllocateInfoVALVE()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceInfoPropertiesINTEL
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_INFO_PROPERTIES_INTEL;
		public void* pNext;
		public uint deviceIpVersionArch;
		public uint deviceIpVersionRelease;
		public uint deviceIpVersionRevision;

		public VkPhysicalDeviceInfoPropertiesINTEL()
		{
		}
	}

	[StructLayout(LayoutKind.Sequential)]
	public unsafe partial struct VkPhysicalDeviceCooperativeMatrixLayoutsFeaturesARM
	{
		public VkStructureType sType = VkStructureType.VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_COOPERATIVE_MATRIX_LAYOUTS_FEATURES_ARM;
		public void* pNext;
		public VkBool32 cooperativeMatrixArmLayouts;

		public VkPhysicalDeviceCooperativeMatrixLayoutsFeaturesARM()
		{
		}
	}

}

