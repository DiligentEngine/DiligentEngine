using System;
using System.Runtime.InteropServices;

namespace Evergine.Bindings.Vulkan
{
	public static unsafe partial class VulkanNative
	{
		private static delegate* unmanaged[Cdecl]<VkInstanceCreateInfo*, VkAllocationCallbacks*, VkInstance*, VkResult> vkCreateInstance_ptr;
		public static VkResult vkCreateInstance(VkInstanceCreateInfo* pCreateInfo, VkAllocationCallbacks* pAllocator, VkInstance* pInstance)
			=> vkCreateInstance_ptr(pCreateInfo, pAllocator, pInstance);

		private static delegate* unmanaged[Cdecl]<VkInstance, VkAllocationCallbacks*, void> vkDestroyInstance_ptr;
		public static void vkDestroyInstance(VkInstance instance, VkAllocationCallbacks* pAllocator)
			=> vkDestroyInstance_ptr(instance, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkInstance, uint*, VkPhysicalDevice*, VkResult> vkEnumeratePhysicalDevices_ptr;
		public static VkResult vkEnumeratePhysicalDevices(VkInstance instance, uint* pPhysicalDeviceCount, VkPhysicalDevice* pPhysicalDevices)
			=> vkEnumeratePhysicalDevices_ptr(instance, pPhysicalDeviceCount, pPhysicalDevices);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceFeatures*, void> vkGetPhysicalDeviceFeatures_ptr;
		public static void vkGetPhysicalDeviceFeatures(VkPhysicalDevice physicalDevice, VkPhysicalDeviceFeatures* pFeatures)
			=> vkGetPhysicalDeviceFeatures_ptr(physicalDevice, pFeatures);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkFormat, VkFormatProperties*, void> vkGetPhysicalDeviceFormatProperties_ptr;
		public static void vkGetPhysicalDeviceFormatProperties(VkPhysicalDevice physicalDevice, VkFormat format, VkFormatProperties* pFormatProperties)
			=> vkGetPhysicalDeviceFormatProperties_ptr(physicalDevice, format, pFormatProperties);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkFormat, VkImageType, VkImageTiling, VkImageUsageFlags, VkImageCreateFlags, VkImageFormatProperties*, VkResult> vkGetPhysicalDeviceImageFormatProperties_ptr;
		public static VkResult vkGetPhysicalDeviceImageFormatProperties(VkPhysicalDevice physicalDevice, VkFormat format, VkImageType type, VkImageTiling tiling, VkImageUsageFlags usage, VkImageCreateFlags flags, VkImageFormatProperties* pImageFormatProperties)
			=> vkGetPhysicalDeviceImageFormatProperties_ptr(physicalDevice, format, type, tiling, usage, flags, pImageFormatProperties);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceProperties*, void> vkGetPhysicalDeviceProperties_ptr;
		public static void vkGetPhysicalDeviceProperties(VkPhysicalDevice physicalDevice, VkPhysicalDeviceProperties* pProperties)
			=> vkGetPhysicalDeviceProperties_ptr(physicalDevice, pProperties);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint*, VkQueueFamilyProperties*, void> vkGetPhysicalDeviceQueueFamilyProperties_ptr;
		public static void vkGetPhysicalDeviceQueueFamilyProperties(VkPhysicalDevice physicalDevice, uint* pQueueFamilyPropertyCount, VkQueueFamilyProperties* pQueueFamilyProperties)
			=> vkGetPhysicalDeviceQueueFamilyProperties_ptr(physicalDevice, pQueueFamilyPropertyCount, pQueueFamilyProperties);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceMemoryProperties*, void> vkGetPhysicalDeviceMemoryProperties_ptr;
		public static void vkGetPhysicalDeviceMemoryProperties(VkPhysicalDevice physicalDevice, VkPhysicalDeviceMemoryProperties* pMemoryProperties)
			=> vkGetPhysicalDeviceMemoryProperties_ptr(physicalDevice, pMemoryProperties);

		private static delegate* unmanaged[Cdecl]<VkInstance, byte*, IntPtr> vkGetInstanceProcAddr_ptr;
		public static IntPtr vkGetInstanceProcAddr(VkInstance instance, byte* pName)
			=> vkGetInstanceProcAddr_ptr(instance, pName);

		private static delegate* unmanaged[Cdecl]<VkDevice, byte*, IntPtr> vkGetDeviceProcAddr_ptr;
		public static IntPtr vkGetDeviceProcAddr(VkDevice device, byte* pName)
			=> vkGetDeviceProcAddr_ptr(device, pName);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkDeviceCreateInfo*, VkAllocationCallbacks*, VkDevice*, VkResult> vkCreateDevice_ptr;
		public static VkResult vkCreateDevice(VkPhysicalDevice physicalDevice, VkDeviceCreateInfo* pCreateInfo, VkAllocationCallbacks* pAllocator, VkDevice* pDevice)
			=> vkCreateDevice_ptr(physicalDevice, pCreateInfo, pAllocator, pDevice);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkAllocationCallbacks*, void> vkDestroyDevice_ptr;
		public static void vkDestroyDevice(VkDevice device, VkAllocationCallbacks* pAllocator)
			=> vkDestroyDevice_ptr(device, pAllocator);

		private static delegate* unmanaged[Cdecl]<byte*, uint*, VkExtensionProperties*, VkResult> vkEnumerateInstanceExtensionProperties_ptr;
		public static VkResult vkEnumerateInstanceExtensionProperties(byte* pLayerName, uint* pPropertyCount, VkExtensionProperties* pProperties)
			=> vkEnumerateInstanceExtensionProperties_ptr(pLayerName, pPropertyCount, pProperties);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, byte*, uint*, VkExtensionProperties*, VkResult> vkEnumerateDeviceExtensionProperties_ptr;
		public static VkResult vkEnumerateDeviceExtensionProperties(VkPhysicalDevice physicalDevice, byte* pLayerName, uint* pPropertyCount, VkExtensionProperties* pProperties)
			=> vkEnumerateDeviceExtensionProperties_ptr(physicalDevice, pLayerName, pPropertyCount, pProperties);

		private static delegate* unmanaged[Cdecl]<uint*, VkLayerProperties*, VkResult> vkEnumerateInstanceLayerProperties_ptr;
		public static VkResult vkEnumerateInstanceLayerProperties(uint* pPropertyCount, VkLayerProperties* pProperties)
			=> vkEnumerateInstanceLayerProperties_ptr(pPropertyCount, pProperties);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint*, VkLayerProperties*, VkResult> vkEnumerateDeviceLayerProperties_ptr;
		public static VkResult vkEnumerateDeviceLayerProperties(VkPhysicalDevice physicalDevice, uint* pPropertyCount, VkLayerProperties* pProperties)
			=> vkEnumerateDeviceLayerProperties_ptr(physicalDevice, pPropertyCount, pProperties);

		private static delegate* unmanaged[Cdecl]<VkDevice, uint, uint, VkQueue*, void> vkGetDeviceQueue_ptr;
		public static void vkGetDeviceQueue(VkDevice device, uint queueFamilyIndex, uint queueIndex, VkQueue* pQueue)
			=> vkGetDeviceQueue_ptr(device, queueFamilyIndex, queueIndex, pQueue);

		private static delegate* unmanaged[Cdecl]<VkQueue, uint, VkSubmitInfo*, VkFence, VkResult> vkQueueSubmit_ptr;
		public static VkResult vkQueueSubmit(VkQueue queue, uint submitCount, VkSubmitInfo* pSubmits, VkFence fence)
			=> vkQueueSubmit_ptr(queue, submitCount, pSubmits, fence);

		private static delegate* unmanaged[Cdecl]<VkQueue, VkResult> vkQueueWaitIdle_ptr;
		public static VkResult vkQueueWaitIdle(VkQueue queue)
			=> vkQueueWaitIdle_ptr(queue);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkResult> vkDeviceWaitIdle_ptr;
		public static VkResult vkDeviceWaitIdle(VkDevice device)
			=> vkDeviceWaitIdle_ptr(device);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkMemoryAllocateInfo*, VkAllocationCallbacks*, VkDeviceMemory*, VkResult> vkAllocateMemory_ptr;
		public static VkResult vkAllocateMemory(VkDevice device, VkMemoryAllocateInfo* pAllocateInfo, VkAllocationCallbacks* pAllocator, VkDeviceMemory* pMemory)
			=> vkAllocateMemory_ptr(device, pAllocateInfo, pAllocator, pMemory);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDeviceMemory, VkAllocationCallbacks*, void> vkFreeMemory_ptr;
		public static void vkFreeMemory(VkDevice device, VkDeviceMemory memory, VkAllocationCallbacks* pAllocator)
			=> vkFreeMemory_ptr(device, memory, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDeviceMemory, ulong, ulong, VkMemoryMapFlags, void**, VkResult> vkMapMemory_ptr;
		public static VkResult vkMapMemory(VkDevice device, VkDeviceMemory memory, ulong offset, ulong size, VkMemoryMapFlags flags, void** ppData)
			=> vkMapMemory_ptr(device, memory, offset, size, flags, ppData);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDeviceMemory, void> vkUnmapMemory_ptr;
		public static void vkUnmapMemory(VkDevice device, VkDeviceMemory memory)
			=> vkUnmapMemory_ptr(device, memory);

		private static delegate* unmanaged[Cdecl]<VkDevice, uint, VkMappedMemoryRange*, VkResult> vkFlushMappedMemoryRanges_ptr;
		public static VkResult vkFlushMappedMemoryRanges(VkDevice device, uint memoryRangeCount, VkMappedMemoryRange* pMemoryRanges)
			=> vkFlushMappedMemoryRanges_ptr(device, memoryRangeCount, pMemoryRanges);

		private static delegate* unmanaged[Cdecl]<VkDevice, uint, VkMappedMemoryRange*, VkResult> vkInvalidateMappedMemoryRanges_ptr;
		public static VkResult vkInvalidateMappedMemoryRanges(VkDevice device, uint memoryRangeCount, VkMappedMemoryRange* pMemoryRanges)
			=> vkInvalidateMappedMemoryRanges_ptr(device, memoryRangeCount, pMemoryRanges);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDeviceMemory, ulong*, void> vkGetDeviceMemoryCommitment_ptr;
		public static void vkGetDeviceMemoryCommitment(VkDevice device, VkDeviceMemory memory, ulong* pCommittedMemoryInBytes)
			=> vkGetDeviceMemoryCommitment_ptr(device, memory, pCommittedMemoryInBytes);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkBuffer, VkDeviceMemory, ulong, VkResult> vkBindBufferMemory_ptr;
		public static VkResult vkBindBufferMemory(VkDevice device, VkBuffer buffer, VkDeviceMemory memory, ulong memoryOffset)
			=> vkBindBufferMemory_ptr(device, buffer, memory, memoryOffset);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkImage, VkDeviceMemory, ulong, VkResult> vkBindImageMemory_ptr;
		public static VkResult vkBindImageMemory(VkDevice device, VkImage image, VkDeviceMemory memory, ulong memoryOffset)
			=> vkBindImageMemory_ptr(device, image, memory, memoryOffset);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkBuffer, VkMemoryRequirements*, void> vkGetBufferMemoryRequirements_ptr;
		public static void vkGetBufferMemoryRequirements(VkDevice device, VkBuffer buffer, VkMemoryRequirements* pMemoryRequirements)
			=> vkGetBufferMemoryRequirements_ptr(device, buffer, pMemoryRequirements);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkImage, VkMemoryRequirements*, void> vkGetImageMemoryRequirements_ptr;
		public static void vkGetImageMemoryRequirements(VkDevice device, VkImage image, VkMemoryRequirements* pMemoryRequirements)
			=> vkGetImageMemoryRequirements_ptr(device, image, pMemoryRequirements);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkImage, uint*, VkSparseImageMemoryRequirements*, void> vkGetImageSparseMemoryRequirements_ptr;
		public static void vkGetImageSparseMemoryRequirements(VkDevice device, VkImage image, uint* pSparseMemoryRequirementCount, VkSparseImageMemoryRequirements* pSparseMemoryRequirements)
			=> vkGetImageSparseMemoryRequirements_ptr(device, image, pSparseMemoryRequirementCount, pSparseMemoryRequirements);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkFormat, VkImageType, VkSampleCountFlags, VkImageUsageFlags, VkImageTiling, uint*, VkSparseImageFormatProperties*, void> vkGetPhysicalDeviceSparseImageFormatProperties_ptr;
		public static void vkGetPhysicalDeviceSparseImageFormatProperties(VkPhysicalDevice physicalDevice, VkFormat format, VkImageType type, VkSampleCountFlags samples, VkImageUsageFlags usage, VkImageTiling tiling, uint* pPropertyCount, VkSparseImageFormatProperties* pProperties)
			=> vkGetPhysicalDeviceSparseImageFormatProperties_ptr(physicalDevice, format, type, samples, usage, tiling, pPropertyCount, pProperties);

		private static delegate* unmanaged[Cdecl]<VkQueue, uint, VkBindSparseInfo*, VkFence, VkResult> vkQueueBindSparse_ptr;
		public static VkResult vkQueueBindSparse(VkQueue queue, uint bindInfoCount, VkBindSparseInfo* pBindInfo, VkFence fence)
			=> vkQueueBindSparse_ptr(queue, bindInfoCount, pBindInfo, fence);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkFenceCreateInfo*, VkAllocationCallbacks*, VkFence*, VkResult> vkCreateFence_ptr;
		public static VkResult vkCreateFence(VkDevice device, VkFenceCreateInfo* pCreateInfo, VkAllocationCallbacks* pAllocator, VkFence* pFence)
			=> vkCreateFence_ptr(device, pCreateInfo, pAllocator, pFence);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkFence, VkAllocationCallbacks*, void> vkDestroyFence_ptr;
		public static void vkDestroyFence(VkDevice device, VkFence fence, VkAllocationCallbacks* pAllocator)
			=> vkDestroyFence_ptr(device, fence, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkDevice, uint, VkFence*, VkResult> vkResetFences_ptr;
		public static VkResult vkResetFences(VkDevice device, uint fenceCount, VkFence* pFences)
			=> vkResetFences_ptr(device, fenceCount, pFences);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkFence, VkResult> vkGetFenceStatus_ptr;
		public static VkResult vkGetFenceStatus(VkDevice device, VkFence fence)
			=> vkGetFenceStatus_ptr(device, fence);

		private static delegate* unmanaged[Cdecl]<VkDevice, uint, VkFence*, VkBool32, ulong, VkResult> vkWaitForFences_ptr;
		public static VkResult vkWaitForFences(VkDevice device, uint fenceCount, VkFence* pFences, VkBool32 waitAll, ulong timeout)
			=> vkWaitForFences_ptr(device, fenceCount, pFences, waitAll, timeout);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkSemaphoreCreateInfo*, VkAllocationCallbacks*, VkSemaphore*, VkResult> vkCreateSemaphore_ptr;
		public static VkResult vkCreateSemaphore(VkDevice device, VkSemaphoreCreateInfo* pCreateInfo, VkAllocationCallbacks* pAllocator, VkSemaphore* pSemaphore)
			=> vkCreateSemaphore_ptr(device, pCreateInfo, pAllocator, pSemaphore);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkSemaphore, VkAllocationCallbacks*, void> vkDestroySemaphore_ptr;
		public static void vkDestroySemaphore(VkDevice device, VkSemaphore semaphore, VkAllocationCallbacks* pAllocator)
			=> vkDestroySemaphore_ptr(device, semaphore, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkQueryPoolCreateInfo*, VkAllocationCallbacks*, VkQueryPool*, VkResult> vkCreateQueryPool_ptr;
		public static VkResult vkCreateQueryPool(VkDevice device, VkQueryPoolCreateInfo* pCreateInfo, VkAllocationCallbacks* pAllocator, VkQueryPool* pQueryPool)
			=> vkCreateQueryPool_ptr(device, pCreateInfo, pAllocator, pQueryPool);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkQueryPool, VkAllocationCallbacks*, void> vkDestroyQueryPool_ptr;
		public static void vkDestroyQueryPool(VkDevice device, VkQueryPool queryPool, VkAllocationCallbacks* pAllocator)
			=> vkDestroyQueryPool_ptr(device, queryPool, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkQueryPool, uint, uint, UIntPtr, void*, ulong, VkQueryResultFlags, VkResult> vkGetQueryPoolResults_ptr;
		public static VkResult vkGetQueryPoolResults(VkDevice device, VkQueryPool queryPool, uint firstQuery, uint queryCount, UIntPtr dataSize, void* pData, ulong stride, VkQueryResultFlags flags)
			=> vkGetQueryPoolResults_ptr(device, queryPool, firstQuery, queryCount, dataSize, pData, stride, flags);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkBufferCreateInfo*, VkAllocationCallbacks*, VkBuffer*, VkResult> vkCreateBuffer_ptr;
		public static VkResult vkCreateBuffer(VkDevice device, VkBufferCreateInfo* pCreateInfo, VkAllocationCallbacks* pAllocator, VkBuffer* pBuffer)
			=> vkCreateBuffer_ptr(device, pCreateInfo, pAllocator, pBuffer);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkBuffer, VkAllocationCallbacks*, void> vkDestroyBuffer_ptr;
		public static void vkDestroyBuffer(VkDevice device, VkBuffer buffer, VkAllocationCallbacks* pAllocator)
			=> vkDestroyBuffer_ptr(device, buffer, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkImageCreateInfo*, VkAllocationCallbacks*, VkImage*, VkResult> vkCreateImage_ptr;
		public static VkResult vkCreateImage(VkDevice device, VkImageCreateInfo* pCreateInfo, VkAllocationCallbacks* pAllocator, VkImage* pImage)
			=> vkCreateImage_ptr(device, pCreateInfo, pAllocator, pImage);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkImage, VkAllocationCallbacks*, void> vkDestroyImage_ptr;
		public static void vkDestroyImage(VkDevice device, VkImage image, VkAllocationCallbacks* pAllocator)
			=> vkDestroyImage_ptr(device, image, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkImage, VkImageSubresource*, VkSubresourceLayout*, void> vkGetImageSubresourceLayout_ptr;
		public static void vkGetImageSubresourceLayout(VkDevice device, VkImage image, VkImageSubresource* pSubresource, VkSubresourceLayout* pLayout)
			=> vkGetImageSubresourceLayout_ptr(device, image, pSubresource, pLayout);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkImageViewCreateInfo*, VkAllocationCallbacks*, VkImageView*, VkResult> vkCreateImageView_ptr;
		public static VkResult vkCreateImageView(VkDevice device, VkImageViewCreateInfo* pCreateInfo, VkAllocationCallbacks* pAllocator, VkImageView* pView)
			=> vkCreateImageView_ptr(device, pCreateInfo, pAllocator, pView);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkImageView, VkAllocationCallbacks*, void> vkDestroyImageView_ptr;
		public static void vkDestroyImageView(VkDevice device, VkImageView imageView, VkAllocationCallbacks* pAllocator)
			=> vkDestroyImageView_ptr(device, imageView, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkCommandPoolCreateInfo*, VkAllocationCallbacks*, VkCommandPool*, VkResult> vkCreateCommandPool_ptr;
		public static VkResult vkCreateCommandPool(VkDevice device, VkCommandPoolCreateInfo* pCreateInfo, VkAllocationCallbacks* pAllocator, VkCommandPool* pCommandPool)
			=> vkCreateCommandPool_ptr(device, pCreateInfo, pAllocator, pCommandPool);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkCommandPool, VkAllocationCallbacks*, void> vkDestroyCommandPool_ptr;
		public static void vkDestroyCommandPool(VkDevice device, VkCommandPool commandPool, VkAllocationCallbacks* pAllocator)
			=> vkDestroyCommandPool_ptr(device, commandPool, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkCommandPool, VkCommandPoolResetFlags, VkResult> vkResetCommandPool_ptr;
		public static VkResult vkResetCommandPool(VkDevice device, VkCommandPool commandPool, VkCommandPoolResetFlags flags)
			=> vkResetCommandPool_ptr(device, commandPool, flags);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkCommandBufferAllocateInfo*, VkCommandBuffer*, VkResult> vkAllocateCommandBuffers_ptr;
		public static VkResult vkAllocateCommandBuffers(VkDevice device, VkCommandBufferAllocateInfo* pAllocateInfo, VkCommandBuffer* pCommandBuffers)
			=> vkAllocateCommandBuffers_ptr(device, pAllocateInfo, pCommandBuffers);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkCommandPool, uint, VkCommandBuffer*, void> vkFreeCommandBuffers_ptr;
		public static void vkFreeCommandBuffers(VkDevice device, VkCommandPool commandPool, uint commandBufferCount, VkCommandBuffer* pCommandBuffers)
			=> vkFreeCommandBuffers_ptr(device, commandPool, commandBufferCount, pCommandBuffers);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCommandBufferBeginInfo*, VkResult> vkBeginCommandBuffer_ptr;
		public static VkResult vkBeginCommandBuffer(VkCommandBuffer commandBuffer, VkCommandBufferBeginInfo* pBeginInfo)
			=> vkBeginCommandBuffer_ptr(commandBuffer, pBeginInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkResult> vkEndCommandBuffer_ptr;
		public static VkResult vkEndCommandBuffer(VkCommandBuffer commandBuffer)
			=> vkEndCommandBuffer_ptr(commandBuffer);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCommandBufferResetFlags, VkResult> vkResetCommandBuffer_ptr;
		public static VkResult vkResetCommandBuffer(VkCommandBuffer commandBuffer, VkCommandBufferResetFlags flags)
			=> vkResetCommandBuffer_ptr(commandBuffer, flags);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuffer, VkBuffer, uint, VkBufferCopy*, void> vkCmdCopyBuffer_ptr;
		public static void vkCmdCopyBuffer(VkCommandBuffer commandBuffer, VkBuffer srcBuffer, VkBuffer dstBuffer, uint regionCount, VkBufferCopy* pRegions)
			=> vkCmdCopyBuffer_ptr(commandBuffer, srcBuffer, dstBuffer, regionCount, pRegions);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkImage, VkImageLayout, VkImage, VkImageLayout, uint, VkImageCopy*, void> vkCmdCopyImage_ptr;
		public static void vkCmdCopyImage(VkCommandBuffer commandBuffer, VkImage srcImage, VkImageLayout srcImageLayout, VkImage dstImage, VkImageLayout dstImageLayout, uint regionCount, VkImageCopy* pRegions)
			=> vkCmdCopyImage_ptr(commandBuffer, srcImage, srcImageLayout, dstImage, dstImageLayout, regionCount, pRegions);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuffer, VkImage, VkImageLayout, uint, VkBufferImageCopy*, void> vkCmdCopyBufferToImage_ptr;
		public static void vkCmdCopyBufferToImage(VkCommandBuffer commandBuffer, VkBuffer srcBuffer, VkImage dstImage, VkImageLayout dstImageLayout, uint regionCount, VkBufferImageCopy* pRegions)
			=> vkCmdCopyBufferToImage_ptr(commandBuffer, srcBuffer, dstImage, dstImageLayout, regionCount, pRegions);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkImage, VkImageLayout, VkBuffer, uint, VkBufferImageCopy*, void> vkCmdCopyImageToBuffer_ptr;
		public static void vkCmdCopyImageToBuffer(VkCommandBuffer commandBuffer, VkImage srcImage, VkImageLayout srcImageLayout, VkBuffer dstBuffer, uint regionCount, VkBufferImageCopy* pRegions)
			=> vkCmdCopyImageToBuffer_ptr(commandBuffer, srcImage, srcImageLayout, dstBuffer, regionCount, pRegions);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuffer, ulong, ulong, void*, void> vkCmdUpdateBuffer_ptr;
		public static void vkCmdUpdateBuffer(VkCommandBuffer commandBuffer, VkBuffer dstBuffer, ulong dstOffset, ulong dataSize, void* pData)
			=> vkCmdUpdateBuffer_ptr(commandBuffer, dstBuffer, dstOffset, dataSize, pData);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuffer, ulong, ulong, uint, void> vkCmdFillBuffer_ptr;
		public static void vkCmdFillBuffer(VkCommandBuffer commandBuffer, VkBuffer dstBuffer, ulong dstOffset, ulong size, uint data)
			=> vkCmdFillBuffer_ptr(commandBuffer, dstBuffer, dstOffset, size, data);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPipelineStageFlags, VkPipelineStageFlags, VkDependencyFlags, uint, VkMemoryBarrier*, uint, VkBufferMemoryBarrier*, uint, VkImageMemoryBarrier*, void> vkCmdPipelineBarrier_ptr;
		public static void vkCmdPipelineBarrier(VkCommandBuffer commandBuffer, VkPipelineStageFlags srcStageMask, VkPipelineStageFlags dstStageMask, VkDependencyFlags dependencyFlags, uint memoryBarrierCount, VkMemoryBarrier* pMemoryBarriers, uint bufferMemoryBarrierCount, VkBufferMemoryBarrier* pBufferMemoryBarriers, uint imageMemoryBarrierCount, VkImageMemoryBarrier* pImageMemoryBarriers)
			=> vkCmdPipelineBarrier_ptr(commandBuffer, srcStageMask, dstStageMask, dependencyFlags, memoryBarrierCount, pMemoryBarriers, bufferMemoryBarrierCount, pBufferMemoryBarriers, imageMemoryBarrierCount, pImageMemoryBarriers);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkQueryPool, uint, VkQueryControlFlags, void> vkCmdBeginQuery_ptr;
		public static void vkCmdBeginQuery(VkCommandBuffer commandBuffer, VkQueryPool queryPool, uint query, VkQueryControlFlags flags)
			=> vkCmdBeginQuery_ptr(commandBuffer, queryPool, query, flags);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkQueryPool, uint, void> vkCmdEndQuery_ptr;
		public static void vkCmdEndQuery(VkCommandBuffer commandBuffer, VkQueryPool queryPool, uint query)
			=> vkCmdEndQuery_ptr(commandBuffer, queryPool, query);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkQueryPool, uint, uint, void> vkCmdResetQueryPool_ptr;
		public static void vkCmdResetQueryPool(VkCommandBuffer commandBuffer, VkQueryPool queryPool, uint firstQuery, uint queryCount)
			=> vkCmdResetQueryPool_ptr(commandBuffer, queryPool, firstQuery, queryCount);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPipelineStageFlags, VkQueryPool, uint, void> vkCmdWriteTimestamp_ptr;
		public static void vkCmdWriteTimestamp(VkCommandBuffer commandBuffer, VkPipelineStageFlags pipelineStage, VkQueryPool queryPool, uint query)
			=> vkCmdWriteTimestamp_ptr(commandBuffer, pipelineStage, queryPool, query);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkQueryPool, uint, uint, VkBuffer, ulong, ulong, VkQueryResultFlags, void> vkCmdCopyQueryPoolResults_ptr;
		public static void vkCmdCopyQueryPoolResults(VkCommandBuffer commandBuffer, VkQueryPool queryPool, uint firstQuery, uint queryCount, VkBuffer dstBuffer, ulong dstOffset, ulong stride, VkQueryResultFlags flags)
			=> vkCmdCopyQueryPoolResults_ptr(commandBuffer, queryPool, firstQuery, queryCount, dstBuffer, dstOffset, stride, flags);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkCommandBuffer*, void> vkCmdExecuteCommands_ptr;
		public static void vkCmdExecuteCommands(VkCommandBuffer commandBuffer, uint commandBufferCount, VkCommandBuffer* pCommandBuffers)
			=> vkCmdExecuteCommands_ptr(commandBuffer, commandBufferCount, pCommandBuffers);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkEventCreateInfo*, VkAllocationCallbacks*, VkEvent*, VkResult> vkCreateEvent_ptr;
		public static VkResult vkCreateEvent(VkDevice device, VkEventCreateInfo* pCreateInfo, VkAllocationCallbacks* pAllocator, VkEvent* pEvent)
			=> vkCreateEvent_ptr(device, pCreateInfo, pAllocator, pEvent);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkEvent, VkAllocationCallbacks*, void> vkDestroyEvent_ptr;
		public static void vkDestroyEvent(VkDevice device, VkEvent vkEvent, VkAllocationCallbacks* pAllocator)
			=> vkDestroyEvent_ptr(device, vkEvent, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkEvent, VkResult> vkGetEventStatus_ptr;
		public static VkResult vkGetEventStatus(VkDevice device, VkEvent vkEvent)
			=> vkGetEventStatus_ptr(device, vkEvent);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkEvent, VkResult> vkSetEvent_ptr;
		public static VkResult vkSetEvent(VkDevice device, VkEvent vkEvent)
			=> vkSetEvent_ptr(device, vkEvent);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkEvent, VkResult> vkResetEvent_ptr;
		public static VkResult vkResetEvent(VkDevice device, VkEvent vkEvent)
			=> vkResetEvent_ptr(device, vkEvent);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkBufferViewCreateInfo*, VkAllocationCallbacks*, VkBufferView*, VkResult> vkCreateBufferView_ptr;
		public static VkResult vkCreateBufferView(VkDevice device, VkBufferViewCreateInfo* pCreateInfo, VkAllocationCallbacks* pAllocator, VkBufferView* pView)
			=> vkCreateBufferView_ptr(device, pCreateInfo, pAllocator, pView);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkBufferView, VkAllocationCallbacks*, void> vkDestroyBufferView_ptr;
		public static void vkDestroyBufferView(VkDevice device, VkBufferView bufferView, VkAllocationCallbacks* pAllocator)
			=> vkDestroyBufferView_ptr(device, bufferView, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkShaderModuleCreateInfo*, VkAllocationCallbacks*, VkShaderModule*, VkResult> vkCreateShaderModule_ptr;
		public static VkResult vkCreateShaderModule(VkDevice device, VkShaderModuleCreateInfo* pCreateInfo, VkAllocationCallbacks* pAllocator, VkShaderModule* pShaderModule)
			=> vkCreateShaderModule_ptr(device, pCreateInfo, pAllocator, pShaderModule);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkShaderModule, VkAllocationCallbacks*, void> vkDestroyShaderModule_ptr;
		public static void vkDestroyShaderModule(VkDevice device, VkShaderModule shaderModule, VkAllocationCallbacks* pAllocator)
			=> vkDestroyShaderModule_ptr(device, shaderModule, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkPipelineCacheCreateInfo*, VkAllocationCallbacks*, VkPipelineCache*, VkResult> vkCreatePipelineCache_ptr;
		public static VkResult vkCreatePipelineCache(VkDevice device, VkPipelineCacheCreateInfo* pCreateInfo, VkAllocationCallbacks* pAllocator, VkPipelineCache* pPipelineCache)
			=> vkCreatePipelineCache_ptr(device, pCreateInfo, pAllocator, pPipelineCache);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkPipelineCache, VkAllocationCallbacks*, void> vkDestroyPipelineCache_ptr;
		public static void vkDestroyPipelineCache(VkDevice device, VkPipelineCache pipelineCache, VkAllocationCallbacks* pAllocator)
			=> vkDestroyPipelineCache_ptr(device, pipelineCache, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkPipelineCache, UIntPtr*, void*, VkResult> vkGetPipelineCacheData_ptr;
		public static VkResult vkGetPipelineCacheData(VkDevice device, VkPipelineCache pipelineCache, UIntPtr* pDataSize, void* pData)
			=> vkGetPipelineCacheData_ptr(device, pipelineCache, pDataSize, pData);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkPipelineCache, uint, VkPipelineCache*, VkResult> vkMergePipelineCaches_ptr;
		public static VkResult vkMergePipelineCaches(VkDevice device, VkPipelineCache dstCache, uint srcCacheCount, VkPipelineCache* pSrcCaches)
			=> vkMergePipelineCaches_ptr(device, dstCache, srcCacheCount, pSrcCaches);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkPipelineCache, uint, VkComputePipelineCreateInfo*, VkAllocationCallbacks*, VkPipeline*, VkResult> vkCreateComputePipelines_ptr;
		public static VkResult vkCreateComputePipelines(VkDevice device, VkPipelineCache pipelineCache, uint createInfoCount, VkComputePipelineCreateInfo* pCreateInfos, VkAllocationCallbacks* pAllocator, VkPipeline* pPipelines)
			=> vkCreateComputePipelines_ptr(device, pipelineCache, createInfoCount, pCreateInfos, pAllocator, pPipelines);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkPipeline, VkAllocationCallbacks*, void> vkDestroyPipeline_ptr;
		public static void vkDestroyPipeline(VkDevice device, VkPipeline pipeline, VkAllocationCallbacks* pAllocator)
			=> vkDestroyPipeline_ptr(device, pipeline, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkPipelineLayoutCreateInfo*, VkAllocationCallbacks*, VkPipelineLayout*, VkResult> vkCreatePipelineLayout_ptr;
		public static VkResult vkCreatePipelineLayout(VkDevice device, VkPipelineLayoutCreateInfo* pCreateInfo, VkAllocationCallbacks* pAllocator, VkPipelineLayout* pPipelineLayout)
			=> vkCreatePipelineLayout_ptr(device, pCreateInfo, pAllocator, pPipelineLayout);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkPipelineLayout, VkAllocationCallbacks*, void> vkDestroyPipelineLayout_ptr;
		public static void vkDestroyPipelineLayout(VkDevice device, VkPipelineLayout pipelineLayout, VkAllocationCallbacks* pAllocator)
			=> vkDestroyPipelineLayout_ptr(device, pipelineLayout, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkSamplerCreateInfo*, VkAllocationCallbacks*, VkSampler*, VkResult> vkCreateSampler_ptr;
		public static VkResult vkCreateSampler(VkDevice device, VkSamplerCreateInfo* pCreateInfo, VkAllocationCallbacks* pAllocator, VkSampler* pSampler)
			=> vkCreateSampler_ptr(device, pCreateInfo, pAllocator, pSampler);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkSampler, VkAllocationCallbacks*, void> vkDestroySampler_ptr;
		public static void vkDestroySampler(VkDevice device, VkSampler sampler, VkAllocationCallbacks* pAllocator)
			=> vkDestroySampler_ptr(device, sampler, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDescriptorSetLayoutCreateInfo*, VkAllocationCallbacks*, VkDescriptorSetLayout*, VkResult> vkCreateDescriptorSetLayout_ptr;
		public static VkResult vkCreateDescriptorSetLayout(VkDevice device, VkDescriptorSetLayoutCreateInfo* pCreateInfo, VkAllocationCallbacks* pAllocator, VkDescriptorSetLayout* pSetLayout)
			=> vkCreateDescriptorSetLayout_ptr(device, pCreateInfo, pAllocator, pSetLayout);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDescriptorSetLayout, VkAllocationCallbacks*, void> vkDestroyDescriptorSetLayout_ptr;
		public static void vkDestroyDescriptorSetLayout(VkDevice device, VkDescriptorSetLayout descriptorSetLayout, VkAllocationCallbacks* pAllocator)
			=> vkDestroyDescriptorSetLayout_ptr(device, descriptorSetLayout, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDescriptorPoolCreateInfo*, VkAllocationCallbacks*, VkDescriptorPool*, VkResult> vkCreateDescriptorPool_ptr;
		public static VkResult vkCreateDescriptorPool(VkDevice device, VkDescriptorPoolCreateInfo* pCreateInfo, VkAllocationCallbacks* pAllocator, VkDescriptorPool* pDescriptorPool)
			=> vkCreateDescriptorPool_ptr(device, pCreateInfo, pAllocator, pDescriptorPool);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDescriptorPool, VkAllocationCallbacks*, void> vkDestroyDescriptorPool_ptr;
		public static void vkDestroyDescriptorPool(VkDevice device, VkDescriptorPool descriptorPool, VkAllocationCallbacks* pAllocator)
			=> vkDestroyDescriptorPool_ptr(device, descriptorPool, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDescriptorPool, uint, VkResult> vkResetDescriptorPool_ptr;
		public static VkResult vkResetDescriptorPool(VkDevice device, VkDescriptorPool descriptorPool, uint flags)
			=> vkResetDescriptorPool_ptr(device, descriptorPool, flags);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDescriptorSetAllocateInfo*, VkDescriptorSet*, VkResult> vkAllocateDescriptorSets_ptr;
		public static VkResult vkAllocateDescriptorSets(VkDevice device, VkDescriptorSetAllocateInfo* pAllocateInfo, VkDescriptorSet* pDescriptorSets)
			=> vkAllocateDescriptorSets_ptr(device, pAllocateInfo, pDescriptorSets);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDescriptorPool, uint, VkDescriptorSet*, VkResult> vkFreeDescriptorSets_ptr;
		public static VkResult vkFreeDescriptorSets(VkDevice device, VkDescriptorPool descriptorPool, uint descriptorSetCount, VkDescriptorSet* pDescriptorSets)
			=> vkFreeDescriptorSets_ptr(device, descriptorPool, descriptorSetCount, pDescriptorSets);

		private static delegate* unmanaged[Cdecl]<VkDevice, uint, VkWriteDescriptorSet*, uint, VkCopyDescriptorSet*, void> vkUpdateDescriptorSets_ptr;
		public static void vkUpdateDescriptorSets(VkDevice device, uint descriptorWriteCount, VkWriteDescriptorSet* pDescriptorWrites, uint descriptorCopyCount, VkCopyDescriptorSet* pDescriptorCopies)
			=> vkUpdateDescriptorSets_ptr(device, descriptorWriteCount, pDescriptorWrites, descriptorCopyCount, pDescriptorCopies);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPipelineBindPoint, VkPipeline, void> vkCmdBindPipeline_ptr;
		public static void vkCmdBindPipeline(VkCommandBuffer commandBuffer, VkPipelineBindPoint pipelineBindPoint, VkPipeline pipeline)
			=> vkCmdBindPipeline_ptr(commandBuffer, pipelineBindPoint, pipeline);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPipelineBindPoint, VkPipelineLayout, uint, uint, VkDescriptorSet*, uint, uint*, void> vkCmdBindDescriptorSets_ptr;
		public static void vkCmdBindDescriptorSets(VkCommandBuffer commandBuffer, VkPipelineBindPoint pipelineBindPoint, VkPipelineLayout layout, uint firstSet, uint descriptorSetCount, VkDescriptorSet* pDescriptorSets, uint dynamicOffsetCount, uint* pDynamicOffsets)
			=> vkCmdBindDescriptorSets_ptr(commandBuffer, pipelineBindPoint, layout, firstSet, descriptorSetCount, pDescriptorSets, dynamicOffsetCount, pDynamicOffsets);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkImage, VkImageLayout, VkClearColorValue*, uint, VkImageSubresourceRange*, void> vkCmdClearColorImage_ptr;
		public static void vkCmdClearColorImage(VkCommandBuffer commandBuffer, VkImage image, VkImageLayout imageLayout, VkClearColorValue* pColor, uint rangeCount, VkImageSubresourceRange* pRanges)
			=> vkCmdClearColorImage_ptr(commandBuffer, image, imageLayout, pColor, rangeCount, pRanges);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, uint, void> vkCmdDispatch_ptr;
		public static void vkCmdDispatch(VkCommandBuffer commandBuffer, uint groupCountX, uint groupCountY, uint groupCountZ)
			=> vkCmdDispatch_ptr(commandBuffer, groupCountX, groupCountY, groupCountZ);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuffer, ulong, void> vkCmdDispatchIndirect_ptr;
		public static void vkCmdDispatchIndirect(VkCommandBuffer commandBuffer, VkBuffer buffer, ulong offset)
			=> vkCmdDispatchIndirect_ptr(commandBuffer, buffer, offset);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkEvent, VkPipelineStageFlags, void> vkCmdSetEvent_ptr;
		public static void vkCmdSetEvent(VkCommandBuffer commandBuffer, VkEvent vkEvent, VkPipelineStageFlags stageMask)
			=> vkCmdSetEvent_ptr(commandBuffer, vkEvent, stageMask);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkEvent, VkPipelineStageFlags, void> vkCmdResetEvent_ptr;
		public static void vkCmdResetEvent(VkCommandBuffer commandBuffer, VkEvent vkEvent, VkPipelineStageFlags stageMask)
			=> vkCmdResetEvent_ptr(commandBuffer, vkEvent, stageMask);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkEvent*, VkPipelineStageFlags, VkPipelineStageFlags, uint, VkMemoryBarrier*, uint, VkBufferMemoryBarrier*, uint, VkImageMemoryBarrier*, void> vkCmdWaitEvents_ptr;
		public static void vkCmdWaitEvents(VkCommandBuffer commandBuffer, uint eventCount, VkEvent* pEvents, VkPipelineStageFlags srcStageMask, VkPipelineStageFlags dstStageMask, uint memoryBarrierCount, VkMemoryBarrier* pMemoryBarriers, uint bufferMemoryBarrierCount, VkBufferMemoryBarrier* pBufferMemoryBarriers, uint imageMemoryBarrierCount, VkImageMemoryBarrier* pImageMemoryBarriers)
			=> vkCmdWaitEvents_ptr(commandBuffer, eventCount, pEvents, srcStageMask, dstStageMask, memoryBarrierCount, pMemoryBarriers, bufferMemoryBarrierCount, pBufferMemoryBarriers, imageMemoryBarrierCount, pImageMemoryBarriers);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPipelineLayout, VkShaderStageFlags, uint, uint, void*, void> vkCmdPushConstants_ptr;
		public static void vkCmdPushConstants(VkCommandBuffer commandBuffer, VkPipelineLayout layout, VkShaderStageFlags stageFlags, uint offset, uint size, void* pValues)
			=> vkCmdPushConstants_ptr(commandBuffer, layout, stageFlags, offset, size, pValues);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkPipelineCache, uint, VkGraphicsPipelineCreateInfo*, VkAllocationCallbacks*, VkPipeline*, VkResult> vkCreateGraphicsPipelines_ptr;
		public static VkResult vkCreateGraphicsPipelines(VkDevice device, VkPipelineCache pipelineCache, uint createInfoCount, VkGraphicsPipelineCreateInfo* pCreateInfos, VkAllocationCallbacks* pAllocator, VkPipeline* pPipelines)
			=> vkCreateGraphicsPipelines_ptr(device, pipelineCache, createInfoCount, pCreateInfos, pAllocator, pPipelines);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkFramebufferCreateInfo*, VkAllocationCallbacks*, VkFramebuffer*, VkResult> vkCreateFramebuffer_ptr;
		public static VkResult vkCreateFramebuffer(VkDevice device, VkFramebufferCreateInfo* pCreateInfo, VkAllocationCallbacks* pAllocator, VkFramebuffer* pFramebuffer)
			=> vkCreateFramebuffer_ptr(device, pCreateInfo, pAllocator, pFramebuffer);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkFramebuffer, VkAllocationCallbacks*, void> vkDestroyFramebuffer_ptr;
		public static void vkDestroyFramebuffer(VkDevice device, VkFramebuffer framebuffer, VkAllocationCallbacks* pAllocator)
			=> vkDestroyFramebuffer_ptr(device, framebuffer, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkRenderPassCreateInfo*, VkAllocationCallbacks*, VkRenderPass*, VkResult> vkCreateRenderPass_ptr;
		public static VkResult vkCreateRenderPass(VkDevice device, VkRenderPassCreateInfo* pCreateInfo, VkAllocationCallbacks* pAllocator, VkRenderPass* pRenderPass)
			=> vkCreateRenderPass_ptr(device, pCreateInfo, pAllocator, pRenderPass);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkRenderPass, VkAllocationCallbacks*, void> vkDestroyRenderPass_ptr;
		public static void vkDestroyRenderPass(VkDevice device, VkRenderPass renderPass, VkAllocationCallbacks* pAllocator)
			=> vkDestroyRenderPass_ptr(device, renderPass, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkRenderPass, VkExtent2D*, void> vkGetRenderAreaGranularity_ptr;
		public static void vkGetRenderAreaGranularity(VkDevice device, VkRenderPass renderPass, VkExtent2D* pGranularity)
			=> vkGetRenderAreaGranularity_ptr(device, renderPass, pGranularity);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkViewport*, void> vkCmdSetViewport_ptr;
		public static void vkCmdSetViewport(VkCommandBuffer commandBuffer, uint firstViewport, uint viewportCount, VkViewport* pViewports)
			=> vkCmdSetViewport_ptr(commandBuffer, firstViewport, viewportCount, pViewports);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkRect2D*, void> vkCmdSetScissor_ptr;
		public static void vkCmdSetScissor(VkCommandBuffer commandBuffer, uint firstScissor, uint scissorCount, VkRect2D* pScissors)
			=> vkCmdSetScissor_ptr(commandBuffer, firstScissor, scissorCount, pScissors);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, float, void> vkCmdSetLineWidth_ptr;
		public static void vkCmdSetLineWidth(VkCommandBuffer commandBuffer, float lineWidth)
			=> vkCmdSetLineWidth_ptr(commandBuffer, lineWidth);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, float, float, float, void> vkCmdSetDepthBias_ptr;
		public static void vkCmdSetDepthBias(VkCommandBuffer commandBuffer, float depthBiasConstantFactor, float depthBiasClamp, float depthBiasSlopeFactor)
			=> vkCmdSetDepthBias_ptr(commandBuffer, depthBiasConstantFactor, depthBiasClamp, depthBiasSlopeFactor);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, float*, void> vkCmdSetBlendConstants_ptr;
		public static void vkCmdSetBlendConstants(VkCommandBuffer commandBuffer, float* blendConstants)
			=> vkCmdSetBlendConstants_ptr(commandBuffer, blendConstants);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, float, float, void> vkCmdSetDepthBounds_ptr;
		public static void vkCmdSetDepthBounds(VkCommandBuffer commandBuffer, float minDepthBounds, float maxDepthBounds)
			=> vkCmdSetDepthBounds_ptr(commandBuffer, minDepthBounds, maxDepthBounds);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkStencilFaceFlags, uint, void> vkCmdSetStencilCompareMask_ptr;
		public static void vkCmdSetStencilCompareMask(VkCommandBuffer commandBuffer, VkStencilFaceFlags faceMask, uint compareMask)
			=> vkCmdSetStencilCompareMask_ptr(commandBuffer, faceMask, compareMask);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkStencilFaceFlags, uint, void> vkCmdSetStencilWriteMask_ptr;
		public static void vkCmdSetStencilWriteMask(VkCommandBuffer commandBuffer, VkStencilFaceFlags faceMask, uint writeMask)
			=> vkCmdSetStencilWriteMask_ptr(commandBuffer, faceMask, writeMask);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkStencilFaceFlags, uint, void> vkCmdSetStencilReference_ptr;
		public static void vkCmdSetStencilReference(VkCommandBuffer commandBuffer, VkStencilFaceFlags faceMask, uint reference)
			=> vkCmdSetStencilReference_ptr(commandBuffer, faceMask, reference);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuffer, ulong, VkIndexType, void> vkCmdBindIndexBuffer_ptr;
		public static void vkCmdBindIndexBuffer(VkCommandBuffer commandBuffer, VkBuffer buffer, ulong offset, VkIndexType indexType)
			=> vkCmdBindIndexBuffer_ptr(commandBuffer, buffer, offset, indexType);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkBuffer*, ulong*, void> vkCmdBindVertexBuffers_ptr;
		public static void vkCmdBindVertexBuffers(VkCommandBuffer commandBuffer, uint firstBinding, uint bindingCount, VkBuffer* pBuffers, ulong* pOffsets)
			=> vkCmdBindVertexBuffers_ptr(commandBuffer, firstBinding, bindingCount, pBuffers, pOffsets);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, uint, uint, void> vkCmdDraw_ptr;
		public static void vkCmdDraw(VkCommandBuffer commandBuffer, uint vertexCount, uint instanceCount, uint firstVertex, uint firstInstance)
			=> vkCmdDraw_ptr(commandBuffer, vertexCount, instanceCount, firstVertex, firstInstance);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, uint, int, uint, void> vkCmdDrawIndexed_ptr;
		public static void vkCmdDrawIndexed(VkCommandBuffer commandBuffer, uint indexCount, uint instanceCount, uint firstIndex, int vertexOffset, uint firstInstance)
			=> vkCmdDrawIndexed_ptr(commandBuffer, indexCount, instanceCount, firstIndex, vertexOffset, firstInstance);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuffer, ulong, uint, uint, void> vkCmdDrawIndirect_ptr;
		public static void vkCmdDrawIndirect(VkCommandBuffer commandBuffer, VkBuffer buffer, ulong offset, uint drawCount, uint stride)
			=> vkCmdDrawIndirect_ptr(commandBuffer, buffer, offset, drawCount, stride);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuffer, ulong, uint, uint, void> vkCmdDrawIndexedIndirect_ptr;
		public static void vkCmdDrawIndexedIndirect(VkCommandBuffer commandBuffer, VkBuffer buffer, ulong offset, uint drawCount, uint stride)
			=> vkCmdDrawIndexedIndirect_ptr(commandBuffer, buffer, offset, drawCount, stride);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkImage, VkImageLayout, VkImage, VkImageLayout, uint, VkImageBlit*, VkFilter, void> vkCmdBlitImage_ptr;
		public static void vkCmdBlitImage(VkCommandBuffer commandBuffer, VkImage srcImage, VkImageLayout srcImageLayout, VkImage dstImage, VkImageLayout dstImageLayout, uint regionCount, VkImageBlit* pRegions, VkFilter filter)
			=> vkCmdBlitImage_ptr(commandBuffer, srcImage, srcImageLayout, dstImage, dstImageLayout, regionCount, pRegions, filter);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkImage, VkImageLayout, VkClearDepthStencilValue*, uint, VkImageSubresourceRange*, void> vkCmdClearDepthStencilImage_ptr;
		public static void vkCmdClearDepthStencilImage(VkCommandBuffer commandBuffer, VkImage image, VkImageLayout imageLayout, VkClearDepthStencilValue* pDepthStencil, uint rangeCount, VkImageSubresourceRange* pRanges)
			=> vkCmdClearDepthStencilImage_ptr(commandBuffer, image, imageLayout, pDepthStencil, rangeCount, pRanges);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkClearAttachment*, uint, VkClearRect*, void> vkCmdClearAttachments_ptr;
		public static void vkCmdClearAttachments(VkCommandBuffer commandBuffer, uint attachmentCount, VkClearAttachment* pAttachments, uint rectCount, VkClearRect* pRects)
			=> vkCmdClearAttachments_ptr(commandBuffer, attachmentCount, pAttachments, rectCount, pRects);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkImage, VkImageLayout, VkImage, VkImageLayout, uint, VkImageResolve*, void> vkCmdResolveImage_ptr;
		public static void vkCmdResolveImage(VkCommandBuffer commandBuffer, VkImage srcImage, VkImageLayout srcImageLayout, VkImage dstImage, VkImageLayout dstImageLayout, uint regionCount, VkImageResolve* pRegions)
			=> vkCmdResolveImage_ptr(commandBuffer, srcImage, srcImageLayout, dstImage, dstImageLayout, regionCount, pRegions);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkRenderPassBeginInfo*, VkSubpassContents, void> vkCmdBeginRenderPass_ptr;
		public static void vkCmdBeginRenderPass(VkCommandBuffer commandBuffer, VkRenderPassBeginInfo* pRenderPassBegin, VkSubpassContents contents)
			=> vkCmdBeginRenderPass_ptr(commandBuffer, pRenderPassBegin, contents);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkSubpassContents, void> vkCmdNextSubpass_ptr;
		public static void vkCmdNextSubpass(VkCommandBuffer commandBuffer, VkSubpassContents contents)
			=> vkCmdNextSubpass_ptr(commandBuffer, contents);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, void> vkCmdEndRenderPass_ptr;
		public static void vkCmdEndRenderPass(VkCommandBuffer commandBuffer)
			=> vkCmdEndRenderPass_ptr(commandBuffer);

		private static delegate* unmanaged[Cdecl]<uint*, VkResult> vkEnumerateInstanceVersion_ptr;
		public static VkResult vkEnumerateInstanceVersion(uint* pApiVersion)
			=> vkEnumerateInstanceVersion_ptr(pApiVersion);

		private static delegate* unmanaged[Cdecl]<VkDevice, uint, VkBindBufferMemoryInfo*, VkResult> vkBindBufferMemory2_ptr;
		public static VkResult vkBindBufferMemory2(VkDevice device, uint bindInfoCount, VkBindBufferMemoryInfo* pBindInfos)
			=> vkBindBufferMemory2_ptr(device, bindInfoCount, pBindInfos);

		private static delegate* unmanaged[Cdecl]<VkDevice, uint, VkBindImageMemoryInfo*, VkResult> vkBindImageMemory2_ptr;
		public static VkResult vkBindImageMemory2(VkDevice device, uint bindInfoCount, VkBindImageMemoryInfo* pBindInfos)
			=> vkBindImageMemory2_ptr(device, bindInfoCount, pBindInfos);

		private static delegate* unmanaged[Cdecl]<VkDevice, uint, uint, uint, VkPeerMemoryFeatureFlags*, void> vkGetDeviceGroupPeerMemoryFeatures_ptr;
		public static void vkGetDeviceGroupPeerMemoryFeatures(VkDevice device, uint heapIndex, uint localDeviceIndex, uint remoteDeviceIndex, VkPeerMemoryFeatureFlags* pPeerMemoryFeatures)
			=> vkGetDeviceGroupPeerMemoryFeatures_ptr(device, heapIndex, localDeviceIndex, remoteDeviceIndex, pPeerMemoryFeatures);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, void> vkCmdSetDeviceMask_ptr;
		public static void vkCmdSetDeviceMask(VkCommandBuffer commandBuffer, uint deviceMask)
			=> vkCmdSetDeviceMask_ptr(commandBuffer, deviceMask);

		private static delegate* unmanaged[Cdecl]<VkInstance, uint*, VkPhysicalDeviceGroupProperties*, VkResult> vkEnumeratePhysicalDeviceGroups_ptr;
		public static VkResult vkEnumeratePhysicalDeviceGroups(VkInstance instance, uint* pPhysicalDeviceGroupCount, VkPhysicalDeviceGroupProperties* pPhysicalDeviceGroupProperties)
			=> vkEnumeratePhysicalDeviceGroups_ptr(instance, pPhysicalDeviceGroupCount, pPhysicalDeviceGroupProperties);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkImageMemoryRequirementsInfo2*, VkMemoryRequirements2*, void> vkGetImageMemoryRequirements2_ptr;
		public static void vkGetImageMemoryRequirements2(VkDevice device, VkImageMemoryRequirementsInfo2* pInfo, VkMemoryRequirements2* pMemoryRequirements)
			=> vkGetImageMemoryRequirements2_ptr(device, pInfo, pMemoryRequirements);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkBufferMemoryRequirementsInfo2*, VkMemoryRequirements2*, void> vkGetBufferMemoryRequirements2_ptr;
		public static void vkGetBufferMemoryRequirements2(VkDevice device, VkBufferMemoryRequirementsInfo2* pInfo, VkMemoryRequirements2* pMemoryRequirements)
			=> vkGetBufferMemoryRequirements2_ptr(device, pInfo, pMemoryRequirements);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkImageSparseMemoryRequirementsInfo2*, uint*, VkSparseImageMemoryRequirements2*, void> vkGetImageSparseMemoryRequirements2_ptr;
		public static void vkGetImageSparseMemoryRequirements2(VkDevice device, VkImageSparseMemoryRequirementsInfo2* pInfo, uint* pSparseMemoryRequirementCount, VkSparseImageMemoryRequirements2* pSparseMemoryRequirements)
			=> vkGetImageSparseMemoryRequirements2_ptr(device, pInfo, pSparseMemoryRequirementCount, pSparseMemoryRequirements);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceFeatures2*, void> vkGetPhysicalDeviceFeatures2_ptr;
		public static void vkGetPhysicalDeviceFeatures2(VkPhysicalDevice physicalDevice, VkPhysicalDeviceFeatures2* pFeatures)
			=> vkGetPhysicalDeviceFeatures2_ptr(physicalDevice, pFeatures);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceProperties2*, void> vkGetPhysicalDeviceProperties2_ptr;
		public static void vkGetPhysicalDeviceProperties2(VkPhysicalDevice physicalDevice, VkPhysicalDeviceProperties2* pProperties)
			=> vkGetPhysicalDeviceProperties2_ptr(physicalDevice, pProperties);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkFormat, VkFormatProperties2*, void> vkGetPhysicalDeviceFormatProperties2_ptr;
		public static void vkGetPhysicalDeviceFormatProperties2(VkPhysicalDevice physicalDevice, VkFormat format, VkFormatProperties2* pFormatProperties)
			=> vkGetPhysicalDeviceFormatProperties2_ptr(physicalDevice, format, pFormatProperties);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceImageFormatInfo2*, VkImageFormatProperties2*, VkResult> vkGetPhysicalDeviceImageFormatProperties2_ptr;
		public static VkResult vkGetPhysicalDeviceImageFormatProperties2(VkPhysicalDevice physicalDevice, VkPhysicalDeviceImageFormatInfo2* pImageFormatInfo, VkImageFormatProperties2* pImageFormatProperties)
			=> vkGetPhysicalDeviceImageFormatProperties2_ptr(physicalDevice, pImageFormatInfo, pImageFormatProperties);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint*, VkQueueFamilyProperties2*, void> vkGetPhysicalDeviceQueueFamilyProperties2_ptr;
		public static void vkGetPhysicalDeviceQueueFamilyProperties2(VkPhysicalDevice physicalDevice, uint* pQueueFamilyPropertyCount, VkQueueFamilyProperties2* pQueueFamilyProperties)
			=> vkGetPhysicalDeviceQueueFamilyProperties2_ptr(physicalDevice, pQueueFamilyPropertyCount, pQueueFamilyProperties);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceMemoryProperties2*, void> vkGetPhysicalDeviceMemoryProperties2_ptr;
		public static void vkGetPhysicalDeviceMemoryProperties2(VkPhysicalDevice physicalDevice, VkPhysicalDeviceMemoryProperties2* pMemoryProperties)
			=> vkGetPhysicalDeviceMemoryProperties2_ptr(physicalDevice, pMemoryProperties);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceSparseImageFormatInfo2*, uint*, VkSparseImageFormatProperties2*, void> vkGetPhysicalDeviceSparseImageFormatProperties2_ptr;
		public static void vkGetPhysicalDeviceSparseImageFormatProperties2(VkPhysicalDevice physicalDevice, VkPhysicalDeviceSparseImageFormatInfo2* pFormatInfo, uint* pPropertyCount, VkSparseImageFormatProperties2* pProperties)
			=> vkGetPhysicalDeviceSparseImageFormatProperties2_ptr(physicalDevice, pFormatInfo, pPropertyCount, pProperties);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkCommandPool, uint, void> vkTrimCommandPool_ptr;
		public static void vkTrimCommandPool(VkDevice device, VkCommandPool commandPool, uint flags)
			=> vkTrimCommandPool_ptr(device, commandPool, flags);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDeviceQueueInfo2*, VkQueue*, void> vkGetDeviceQueue2_ptr;
		public static void vkGetDeviceQueue2(VkDevice device, VkDeviceQueueInfo2* pQueueInfo, VkQueue* pQueue)
			=> vkGetDeviceQueue2_ptr(device, pQueueInfo, pQueue);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceExternalBufferInfo*, VkExternalBufferProperties*, void> vkGetPhysicalDeviceExternalBufferProperties_ptr;
		public static void vkGetPhysicalDeviceExternalBufferProperties(VkPhysicalDevice physicalDevice, VkPhysicalDeviceExternalBufferInfo* pExternalBufferInfo, VkExternalBufferProperties* pExternalBufferProperties)
			=> vkGetPhysicalDeviceExternalBufferProperties_ptr(physicalDevice, pExternalBufferInfo, pExternalBufferProperties);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceExternalFenceInfo*, VkExternalFenceProperties*, void> vkGetPhysicalDeviceExternalFenceProperties_ptr;
		public static void vkGetPhysicalDeviceExternalFenceProperties(VkPhysicalDevice physicalDevice, VkPhysicalDeviceExternalFenceInfo* pExternalFenceInfo, VkExternalFenceProperties* pExternalFenceProperties)
			=> vkGetPhysicalDeviceExternalFenceProperties_ptr(physicalDevice, pExternalFenceInfo, pExternalFenceProperties);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceExternalSemaphoreInfo*, VkExternalSemaphoreProperties*, void> vkGetPhysicalDeviceExternalSemaphoreProperties_ptr;
		public static void vkGetPhysicalDeviceExternalSemaphoreProperties(VkPhysicalDevice physicalDevice, VkPhysicalDeviceExternalSemaphoreInfo* pExternalSemaphoreInfo, VkExternalSemaphoreProperties* pExternalSemaphoreProperties)
			=> vkGetPhysicalDeviceExternalSemaphoreProperties_ptr(physicalDevice, pExternalSemaphoreInfo, pExternalSemaphoreProperties);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, uint, uint, uint, uint, void> vkCmdDispatchBase_ptr;
		public static void vkCmdDispatchBase(VkCommandBuffer commandBuffer, uint baseGroupX, uint baseGroupY, uint baseGroupZ, uint groupCountX, uint groupCountY, uint groupCountZ)
			=> vkCmdDispatchBase_ptr(commandBuffer, baseGroupX, baseGroupY, baseGroupZ, groupCountX, groupCountY, groupCountZ);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDescriptorUpdateTemplateCreateInfo*, VkAllocationCallbacks*, VkDescriptorUpdateTemplate*, VkResult> vkCreateDescriptorUpdateTemplate_ptr;
		public static VkResult vkCreateDescriptorUpdateTemplate(VkDevice device, VkDescriptorUpdateTemplateCreateInfo* pCreateInfo, VkAllocationCallbacks* pAllocator, VkDescriptorUpdateTemplate* pDescriptorUpdateTemplate)
			=> vkCreateDescriptorUpdateTemplate_ptr(device, pCreateInfo, pAllocator, pDescriptorUpdateTemplate);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDescriptorUpdateTemplate, VkAllocationCallbacks*, void> vkDestroyDescriptorUpdateTemplate_ptr;
		public static void vkDestroyDescriptorUpdateTemplate(VkDevice device, VkDescriptorUpdateTemplate descriptorUpdateTemplate, VkAllocationCallbacks* pAllocator)
			=> vkDestroyDescriptorUpdateTemplate_ptr(device, descriptorUpdateTemplate, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDescriptorSet, VkDescriptorUpdateTemplate, void*, void> vkUpdateDescriptorSetWithTemplate_ptr;
		public static void vkUpdateDescriptorSetWithTemplate(VkDevice device, VkDescriptorSet descriptorSet, VkDescriptorUpdateTemplate descriptorUpdateTemplate, void* pData)
			=> vkUpdateDescriptorSetWithTemplate_ptr(device, descriptorSet, descriptorUpdateTemplate, pData);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDescriptorSetLayoutCreateInfo*, VkDescriptorSetLayoutSupport*, void> vkGetDescriptorSetLayoutSupport_ptr;
		public static void vkGetDescriptorSetLayoutSupport(VkDevice device, VkDescriptorSetLayoutCreateInfo* pCreateInfo, VkDescriptorSetLayoutSupport* pSupport)
			=> vkGetDescriptorSetLayoutSupport_ptr(device, pCreateInfo, pSupport);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkSamplerYcbcrConversionCreateInfo*, VkAllocationCallbacks*, VkSamplerYcbcrConversion*, VkResult> vkCreateSamplerYcbcrConversion_ptr;
		public static VkResult vkCreateSamplerYcbcrConversion(VkDevice device, VkSamplerYcbcrConversionCreateInfo* pCreateInfo, VkAllocationCallbacks* pAllocator, VkSamplerYcbcrConversion* pYcbcrConversion)
			=> vkCreateSamplerYcbcrConversion_ptr(device, pCreateInfo, pAllocator, pYcbcrConversion);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkSamplerYcbcrConversion, VkAllocationCallbacks*, void> vkDestroySamplerYcbcrConversion_ptr;
		public static void vkDestroySamplerYcbcrConversion(VkDevice device, VkSamplerYcbcrConversion ycbcrConversion, VkAllocationCallbacks* pAllocator)
			=> vkDestroySamplerYcbcrConversion_ptr(device, ycbcrConversion, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkQueryPool, uint, uint, void> vkResetQueryPool_ptr;
		public static void vkResetQueryPool(VkDevice device, VkQueryPool queryPool, uint firstQuery, uint queryCount)
			=> vkResetQueryPool_ptr(device, queryPool, firstQuery, queryCount);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkSemaphore, ulong*, VkResult> vkGetSemaphoreCounterValue_ptr;
		public static VkResult vkGetSemaphoreCounterValue(VkDevice device, VkSemaphore semaphore, ulong* pValue)
			=> vkGetSemaphoreCounterValue_ptr(device, semaphore, pValue);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkSemaphoreWaitInfo*, ulong, VkResult> vkWaitSemaphores_ptr;
		public static VkResult vkWaitSemaphores(VkDevice device, VkSemaphoreWaitInfo* pWaitInfo, ulong timeout)
			=> vkWaitSemaphores_ptr(device, pWaitInfo, timeout);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkSemaphoreSignalInfo*, VkResult> vkSignalSemaphore_ptr;
		public static VkResult vkSignalSemaphore(VkDevice device, VkSemaphoreSignalInfo* pSignalInfo)
			=> vkSignalSemaphore_ptr(device, pSignalInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkBufferDeviceAddressInfo*, ulong> vkGetBufferDeviceAddress_ptr;
		public static ulong vkGetBufferDeviceAddress(VkDevice device, VkBufferDeviceAddressInfo* pInfo)
			=> vkGetBufferDeviceAddress_ptr(device, pInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkBufferDeviceAddressInfo*, ulong> vkGetBufferOpaqueCaptureAddress_ptr;
		public static ulong vkGetBufferOpaqueCaptureAddress(VkDevice device, VkBufferDeviceAddressInfo* pInfo)
			=> vkGetBufferOpaqueCaptureAddress_ptr(device, pInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDeviceMemoryOpaqueCaptureAddressInfo*, ulong> vkGetDeviceMemoryOpaqueCaptureAddress_ptr;
		public static ulong vkGetDeviceMemoryOpaqueCaptureAddress(VkDevice device, VkDeviceMemoryOpaqueCaptureAddressInfo* pInfo)
			=> vkGetDeviceMemoryOpaqueCaptureAddress_ptr(device, pInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuffer, ulong, VkBuffer, ulong, uint, uint, void> vkCmdDrawIndirectCount_ptr;
		public static void vkCmdDrawIndirectCount(VkCommandBuffer commandBuffer, VkBuffer buffer, ulong offset, VkBuffer countBuffer, ulong countBufferOffset, uint maxDrawCount, uint stride)
			=> vkCmdDrawIndirectCount_ptr(commandBuffer, buffer, offset, countBuffer, countBufferOffset, maxDrawCount, stride);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuffer, ulong, VkBuffer, ulong, uint, uint, void> vkCmdDrawIndexedIndirectCount_ptr;
		public static void vkCmdDrawIndexedIndirectCount(VkCommandBuffer commandBuffer, VkBuffer buffer, ulong offset, VkBuffer countBuffer, ulong countBufferOffset, uint maxDrawCount, uint stride)
			=> vkCmdDrawIndexedIndirectCount_ptr(commandBuffer, buffer, offset, countBuffer, countBufferOffset, maxDrawCount, stride);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkRenderPassCreateInfo2*, VkAllocationCallbacks*, VkRenderPass*, VkResult> vkCreateRenderPass2_ptr;
		public static VkResult vkCreateRenderPass2(VkDevice device, VkRenderPassCreateInfo2* pCreateInfo, VkAllocationCallbacks* pAllocator, VkRenderPass* pRenderPass)
			=> vkCreateRenderPass2_ptr(device, pCreateInfo, pAllocator, pRenderPass);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkRenderPassBeginInfo*, VkSubpassBeginInfo*, void> vkCmdBeginRenderPass2_ptr;
		public static void vkCmdBeginRenderPass2(VkCommandBuffer commandBuffer, VkRenderPassBeginInfo* pRenderPassBegin, VkSubpassBeginInfo* pSubpassBeginInfo)
			=> vkCmdBeginRenderPass2_ptr(commandBuffer, pRenderPassBegin, pSubpassBeginInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkSubpassBeginInfo*, VkSubpassEndInfo*, void> vkCmdNextSubpass2_ptr;
		public static void vkCmdNextSubpass2(VkCommandBuffer commandBuffer, VkSubpassBeginInfo* pSubpassBeginInfo, VkSubpassEndInfo* pSubpassEndInfo)
			=> vkCmdNextSubpass2_ptr(commandBuffer, pSubpassBeginInfo, pSubpassEndInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkSubpassEndInfo*, void> vkCmdEndRenderPass2_ptr;
		public static void vkCmdEndRenderPass2(VkCommandBuffer commandBuffer, VkSubpassEndInfo* pSubpassEndInfo)
			=> vkCmdEndRenderPass2_ptr(commandBuffer, pSubpassEndInfo);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint*, VkPhysicalDeviceToolProperties*, VkResult> vkGetPhysicalDeviceToolProperties_ptr;
		public static VkResult vkGetPhysicalDeviceToolProperties(VkPhysicalDevice physicalDevice, uint* pToolCount, VkPhysicalDeviceToolProperties* pToolProperties)
			=> vkGetPhysicalDeviceToolProperties_ptr(physicalDevice, pToolCount, pToolProperties);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkPrivateDataSlotCreateInfo*, VkAllocationCallbacks*, VkPrivateDataSlot*, VkResult> vkCreatePrivateDataSlot_ptr;
		public static VkResult vkCreatePrivateDataSlot(VkDevice device, VkPrivateDataSlotCreateInfo* pCreateInfo, VkAllocationCallbacks* pAllocator, VkPrivateDataSlot* pPrivateDataSlot)
			=> vkCreatePrivateDataSlot_ptr(device, pCreateInfo, pAllocator, pPrivateDataSlot);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkPrivateDataSlot, VkAllocationCallbacks*, void> vkDestroyPrivateDataSlot_ptr;
		public static void vkDestroyPrivateDataSlot(VkDevice device, VkPrivateDataSlot privateDataSlot, VkAllocationCallbacks* pAllocator)
			=> vkDestroyPrivateDataSlot_ptr(device, privateDataSlot, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkObjectType, ulong, VkPrivateDataSlot, ulong, VkResult> vkSetPrivateData_ptr;
		public static VkResult vkSetPrivateData(VkDevice device, VkObjectType objectType, ulong objectHandle, VkPrivateDataSlot privateDataSlot, ulong data)
			=> vkSetPrivateData_ptr(device, objectType, objectHandle, privateDataSlot, data);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkObjectType, ulong, VkPrivateDataSlot, ulong*, void> vkGetPrivateData_ptr;
		public static void vkGetPrivateData(VkDevice device, VkObjectType objectType, ulong objectHandle, VkPrivateDataSlot privateDataSlot, ulong* pData)
			=> vkGetPrivateData_ptr(device, objectType, objectHandle, privateDataSlot, pData);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDependencyInfo*, void> vkCmdPipelineBarrier2_ptr;
		public static void vkCmdPipelineBarrier2(VkCommandBuffer commandBuffer, VkDependencyInfo* pDependencyInfo)
			=> vkCmdPipelineBarrier2_ptr(commandBuffer, pDependencyInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, ulong, VkQueryPool, uint, void> vkCmdWriteTimestamp2_ptr;
		public static void vkCmdWriteTimestamp2(VkCommandBuffer commandBuffer, ulong stage, VkQueryPool queryPool, uint query)
			=> vkCmdWriteTimestamp2_ptr(commandBuffer, stage, queryPool, query);

		private static delegate* unmanaged[Cdecl]<VkQueue, uint, VkSubmitInfo2*, VkFence, VkResult> vkQueueSubmit2_ptr;
		public static VkResult vkQueueSubmit2(VkQueue queue, uint submitCount, VkSubmitInfo2* pSubmits, VkFence fence)
			=> vkQueueSubmit2_ptr(queue, submitCount, pSubmits, fence);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCopyBufferInfo2*, void> vkCmdCopyBuffer2_ptr;
		public static void vkCmdCopyBuffer2(VkCommandBuffer commandBuffer, VkCopyBufferInfo2* pCopyBufferInfo)
			=> vkCmdCopyBuffer2_ptr(commandBuffer, pCopyBufferInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCopyImageInfo2*, void> vkCmdCopyImage2_ptr;
		public static void vkCmdCopyImage2(VkCommandBuffer commandBuffer, VkCopyImageInfo2* pCopyImageInfo)
			=> vkCmdCopyImage2_ptr(commandBuffer, pCopyImageInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCopyBufferToImageInfo2*, void> vkCmdCopyBufferToImage2_ptr;
		public static void vkCmdCopyBufferToImage2(VkCommandBuffer commandBuffer, VkCopyBufferToImageInfo2* pCopyBufferToImageInfo)
			=> vkCmdCopyBufferToImage2_ptr(commandBuffer, pCopyBufferToImageInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCopyImageToBufferInfo2*, void> vkCmdCopyImageToBuffer2_ptr;
		public static void vkCmdCopyImageToBuffer2(VkCommandBuffer commandBuffer, VkCopyImageToBufferInfo2* pCopyImageToBufferInfo)
			=> vkCmdCopyImageToBuffer2_ptr(commandBuffer, pCopyImageToBufferInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDeviceBufferMemoryRequirements*, VkMemoryRequirements2*, void> vkGetDeviceBufferMemoryRequirements_ptr;
		public static void vkGetDeviceBufferMemoryRequirements(VkDevice device, VkDeviceBufferMemoryRequirements* pInfo, VkMemoryRequirements2* pMemoryRequirements)
			=> vkGetDeviceBufferMemoryRequirements_ptr(device, pInfo, pMemoryRequirements);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDeviceImageMemoryRequirements*, VkMemoryRequirements2*, void> vkGetDeviceImageMemoryRequirements_ptr;
		public static void vkGetDeviceImageMemoryRequirements(VkDevice device, VkDeviceImageMemoryRequirements* pInfo, VkMemoryRequirements2* pMemoryRequirements)
			=> vkGetDeviceImageMemoryRequirements_ptr(device, pInfo, pMemoryRequirements);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDeviceImageMemoryRequirements*, uint*, VkSparseImageMemoryRequirements2*, void> vkGetDeviceImageSparseMemoryRequirements_ptr;
		public static void vkGetDeviceImageSparseMemoryRequirements(VkDevice device, VkDeviceImageMemoryRequirements* pInfo, uint* pSparseMemoryRequirementCount, VkSparseImageMemoryRequirements2* pSparseMemoryRequirements)
			=> vkGetDeviceImageSparseMemoryRequirements_ptr(device, pInfo, pSparseMemoryRequirementCount, pSparseMemoryRequirements);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkEvent, VkDependencyInfo*, void> vkCmdSetEvent2_ptr;
		public static void vkCmdSetEvent2(VkCommandBuffer commandBuffer, VkEvent vkEvent, VkDependencyInfo* pDependencyInfo)
			=> vkCmdSetEvent2_ptr(commandBuffer, vkEvent, pDependencyInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkEvent, ulong, void> vkCmdResetEvent2_ptr;
		public static void vkCmdResetEvent2(VkCommandBuffer commandBuffer, VkEvent vkEvent, ulong stageMask)
			=> vkCmdResetEvent2_ptr(commandBuffer, vkEvent, stageMask);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkEvent*, VkDependencyInfo*, void> vkCmdWaitEvents2_ptr;
		public static void vkCmdWaitEvents2(VkCommandBuffer commandBuffer, uint eventCount, VkEvent* pEvents, VkDependencyInfo* pDependencyInfos)
			=> vkCmdWaitEvents2_ptr(commandBuffer, eventCount, pEvents, pDependencyInfos);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBlitImageInfo2*, void> vkCmdBlitImage2_ptr;
		public static void vkCmdBlitImage2(VkCommandBuffer commandBuffer, VkBlitImageInfo2* pBlitImageInfo)
			=> vkCmdBlitImage2_ptr(commandBuffer, pBlitImageInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkResolveImageInfo2*, void> vkCmdResolveImage2_ptr;
		public static void vkCmdResolveImage2(VkCommandBuffer commandBuffer, VkResolveImageInfo2* pResolveImageInfo)
			=> vkCmdResolveImage2_ptr(commandBuffer, pResolveImageInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkRenderingInfo*, void> vkCmdBeginRendering_ptr;
		public static void vkCmdBeginRendering(VkCommandBuffer commandBuffer, VkRenderingInfo* pRenderingInfo)
			=> vkCmdBeginRendering_ptr(commandBuffer, pRenderingInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, void> vkCmdEndRendering_ptr;
		public static void vkCmdEndRendering(VkCommandBuffer commandBuffer)
			=> vkCmdEndRendering_ptr(commandBuffer);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCullModeFlags, void> vkCmdSetCullMode_ptr;
		public static void vkCmdSetCullMode(VkCommandBuffer commandBuffer, VkCullModeFlags cullMode)
			=> vkCmdSetCullMode_ptr(commandBuffer, cullMode);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkFrontFace, void> vkCmdSetFrontFace_ptr;
		public static void vkCmdSetFrontFace(VkCommandBuffer commandBuffer, VkFrontFace frontFace)
			=> vkCmdSetFrontFace_ptr(commandBuffer, frontFace);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPrimitiveTopology, void> vkCmdSetPrimitiveTopology_ptr;
		public static void vkCmdSetPrimitiveTopology(VkCommandBuffer commandBuffer, VkPrimitiveTopology primitiveTopology)
			=> vkCmdSetPrimitiveTopology_ptr(commandBuffer, primitiveTopology);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkViewport*, void> vkCmdSetViewportWithCount_ptr;
		public static void vkCmdSetViewportWithCount(VkCommandBuffer commandBuffer, uint viewportCount, VkViewport* pViewports)
			=> vkCmdSetViewportWithCount_ptr(commandBuffer, viewportCount, pViewports);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkRect2D*, void> vkCmdSetScissorWithCount_ptr;
		public static void vkCmdSetScissorWithCount(VkCommandBuffer commandBuffer, uint scissorCount, VkRect2D* pScissors)
			=> vkCmdSetScissorWithCount_ptr(commandBuffer, scissorCount, pScissors);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkBuffer*, ulong*, ulong*, ulong*, void> vkCmdBindVertexBuffers2_ptr;
		public static void vkCmdBindVertexBuffers2(VkCommandBuffer commandBuffer, uint firstBinding, uint bindingCount, VkBuffer* pBuffers, ulong* pOffsets, ulong* pSizes, ulong* pStrides)
			=> vkCmdBindVertexBuffers2_ptr(commandBuffer, firstBinding, bindingCount, pBuffers, pOffsets, pSizes, pStrides);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void> vkCmdSetDepthTestEnable_ptr;
		public static void vkCmdSetDepthTestEnable(VkCommandBuffer commandBuffer, VkBool32 depthTestEnable)
			=> vkCmdSetDepthTestEnable_ptr(commandBuffer, depthTestEnable);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void> vkCmdSetDepthWriteEnable_ptr;
		public static void vkCmdSetDepthWriteEnable(VkCommandBuffer commandBuffer, VkBool32 depthWriteEnable)
			=> vkCmdSetDepthWriteEnable_ptr(commandBuffer, depthWriteEnable);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCompareOp, void> vkCmdSetDepthCompareOp_ptr;
		public static void vkCmdSetDepthCompareOp(VkCommandBuffer commandBuffer, VkCompareOp depthCompareOp)
			=> vkCmdSetDepthCompareOp_ptr(commandBuffer, depthCompareOp);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void> vkCmdSetDepthBoundsTestEnable_ptr;
		public static void vkCmdSetDepthBoundsTestEnable(VkCommandBuffer commandBuffer, VkBool32 depthBoundsTestEnable)
			=> vkCmdSetDepthBoundsTestEnable_ptr(commandBuffer, depthBoundsTestEnable);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void> vkCmdSetStencilTestEnable_ptr;
		public static void vkCmdSetStencilTestEnable(VkCommandBuffer commandBuffer, VkBool32 stencilTestEnable)
			=> vkCmdSetStencilTestEnable_ptr(commandBuffer, stencilTestEnable);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkStencilFaceFlags, VkStencilOp, VkStencilOp, VkStencilOp, VkCompareOp, void> vkCmdSetStencilOp_ptr;
		public static void vkCmdSetStencilOp(VkCommandBuffer commandBuffer, VkStencilFaceFlags faceMask, VkStencilOp failOp, VkStencilOp passOp, VkStencilOp depthFailOp, VkCompareOp compareOp)
			=> vkCmdSetStencilOp_ptr(commandBuffer, faceMask, failOp, passOp, depthFailOp, compareOp);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void> vkCmdSetRasterizerDiscardEnable_ptr;
		public static void vkCmdSetRasterizerDiscardEnable(VkCommandBuffer commandBuffer, VkBool32 rasterizerDiscardEnable)
			=> vkCmdSetRasterizerDiscardEnable_ptr(commandBuffer, rasterizerDiscardEnable);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void> vkCmdSetDepthBiasEnable_ptr;
		public static void vkCmdSetDepthBiasEnable(VkCommandBuffer commandBuffer, VkBool32 depthBiasEnable)
			=> vkCmdSetDepthBiasEnable_ptr(commandBuffer, depthBiasEnable);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void> vkCmdSetPrimitiveRestartEnable_ptr;
		public static void vkCmdSetPrimitiveRestartEnable(VkCommandBuffer commandBuffer, VkBool32 primitiveRestartEnable)
			=> vkCmdSetPrimitiveRestartEnable_ptr(commandBuffer, primitiveRestartEnable);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkMemoryMapInfo*, void**, VkResult> vkMapMemory2_ptr;
		public static VkResult vkMapMemory2(VkDevice device, VkMemoryMapInfo* pMemoryMapInfo, void** ppData)
			=> vkMapMemory2_ptr(device, pMemoryMapInfo, ppData);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkMemoryUnmapInfo*, VkResult> vkUnmapMemory2_ptr;
		public static VkResult vkUnmapMemory2(VkDevice device, VkMemoryUnmapInfo* pMemoryUnmapInfo)
			=> vkUnmapMemory2_ptr(device, pMemoryUnmapInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDeviceImageSubresourceInfo*, VkSubresourceLayout2*, void> vkGetDeviceImageSubresourceLayout_ptr;
		public static void vkGetDeviceImageSubresourceLayout(VkDevice device, VkDeviceImageSubresourceInfo* pInfo, VkSubresourceLayout2* pLayout)
			=> vkGetDeviceImageSubresourceLayout_ptr(device, pInfo, pLayout);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkImage, VkImageSubresource2*, VkSubresourceLayout2*, void> vkGetImageSubresourceLayout2_ptr;
		public static void vkGetImageSubresourceLayout2(VkDevice device, VkImage image, VkImageSubresource2* pSubresource, VkSubresourceLayout2* pLayout)
			=> vkGetImageSubresourceLayout2_ptr(device, image, pSubresource, pLayout);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkCopyMemoryToImageInfo*, VkResult> vkCopyMemoryToImage_ptr;
		public static VkResult vkCopyMemoryToImage(VkDevice device, VkCopyMemoryToImageInfo* pCopyMemoryToImageInfo)
			=> vkCopyMemoryToImage_ptr(device, pCopyMemoryToImageInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkCopyImageToMemoryInfo*, VkResult> vkCopyImageToMemory_ptr;
		public static VkResult vkCopyImageToMemory(VkDevice device, VkCopyImageToMemoryInfo* pCopyImageToMemoryInfo)
			=> vkCopyImageToMemory_ptr(device, pCopyImageToMemoryInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkCopyImageToImageInfo*, VkResult> vkCopyImageToImage_ptr;
		public static VkResult vkCopyImageToImage(VkDevice device, VkCopyImageToImageInfo* pCopyImageToImageInfo)
			=> vkCopyImageToImage_ptr(device, pCopyImageToImageInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, uint, VkHostImageLayoutTransitionInfo*, VkResult> vkTransitionImageLayout_ptr;
		public static VkResult vkTransitionImageLayout(VkDevice device, uint transitionCount, VkHostImageLayoutTransitionInfo* pTransitions)
			=> vkTransitionImageLayout_ptr(device, transitionCount, pTransitions);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPipelineBindPoint, VkPipelineLayout, uint, uint, VkWriteDescriptorSet*, void> vkCmdPushDescriptorSet_ptr;
		public static void vkCmdPushDescriptorSet(VkCommandBuffer commandBuffer, VkPipelineBindPoint pipelineBindPoint, VkPipelineLayout layout, uint set, uint descriptorWriteCount, VkWriteDescriptorSet* pDescriptorWrites)
			=> vkCmdPushDescriptorSet_ptr(commandBuffer, pipelineBindPoint, layout, set, descriptorWriteCount, pDescriptorWrites);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDescriptorUpdateTemplate, VkPipelineLayout, uint, void*, void> vkCmdPushDescriptorSetWithTemplate_ptr;
		public static void vkCmdPushDescriptorSetWithTemplate(VkCommandBuffer commandBuffer, VkDescriptorUpdateTemplate descriptorUpdateTemplate, VkPipelineLayout layout, uint set, void* pData)
			=> vkCmdPushDescriptorSetWithTemplate_ptr(commandBuffer, descriptorUpdateTemplate, layout, set, pData);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBindDescriptorSetsInfo*, void> vkCmdBindDescriptorSets2_ptr;
		public static void vkCmdBindDescriptorSets2(VkCommandBuffer commandBuffer, VkBindDescriptorSetsInfo* pBindDescriptorSetsInfo)
			=> vkCmdBindDescriptorSets2_ptr(commandBuffer, pBindDescriptorSetsInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPushConstantsInfo*, void> vkCmdPushConstants2_ptr;
		public static void vkCmdPushConstants2(VkCommandBuffer commandBuffer, VkPushConstantsInfo* pPushConstantsInfo)
			=> vkCmdPushConstants2_ptr(commandBuffer, pPushConstantsInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPushDescriptorSetInfo*, void> vkCmdPushDescriptorSet2_ptr;
		public static void vkCmdPushDescriptorSet2(VkCommandBuffer commandBuffer, VkPushDescriptorSetInfo* pPushDescriptorSetInfo)
			=> vkCmdPushDescriptorSet2_ptr(commandBuffer, pPushDescriptorSetInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPushDescriptorSetWithTemplateInfo*, void> vkCmdPushDescriptorSetWithTemplate2_ptr;
		public static void vkCmdPushDescriptorSetWithTemplate2(VkCommandBuffer commandBuffer, VkPushDescriptorSetWithTemplateInfo* pPushDescriptorSetWithTemplateInfo)
			=> vkCmdPushDescriptorSetWithTemplate2_ptr(commandBuffer, pPushDescriptorSetWithTemplateInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, ushort, void> vkCmdSetLineStipple_ptr;
		public static void vkCmdSetLineStipple(VkCommandBuffer commandBuffer, uint lineStippleFactor, ushort lineStipplePattern)
			=> vkCmdSetLineStipple_ptr(commandBuffer, lineStippleFactor, lineStipplePattern);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuffer, ulong, ulong, VkIndexType, void> vkCmdBindIndexBuffer2_ptr;
		public static void vkCmdBindIndexBuffer2(VkCommandBuffer commandBuffer, VkBuffer buffer, ulong offset, ulong size, VkIndexType indexType)
			=> vkCmdBindIndexBuffer2_ptr(commandBuffer, buffer, offset, size, indexType);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkRenderingAreaInfo*, VkExtent2D*, void> vkGetRenderingAreaGranularity_ptr;
		public static void vkGetRenderingAreaGranularity(VkDevice device, VkRenderingAreaInfo* pRenderingAreaInfo, VkExtent2D* pGranularity)
			=> vkGetRenderingAreaGranularity_ptr(device, pRenderingAreaInfo, pGranularity);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkRenderingAttachmentLocationInfo*, void> vkCmdSetRenderingAttachmentLocations_ptr;
		public static void vkCmdSetRenderingAttachmentLocations(VkCommandBuffer commandBuffer, VkRenderingAttachmentLocationInfo* pLocationInfo)
			=> vkCmdSetRenderingAttachmentLocations_ptr(commandBuffer, pLocationInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkRenderingInputAttachmentIndexInfo*, void> vkCmdSetRenderingInputAttachmentIndices_ptr;
		public static void vkCmdSetRenderingInputAttachmentIndices(VkCommandBuffer commandBuffer, VkRenderingInputAttachmentIndexInfo* pInputAttachmentIndexInfo)
			=> vkCmdSetRenderingInputAttachmentIndices_ptr(commandBuffer, pInputAttachmentIndexInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkCommandPool, VkCommandBuffer, VkCommandPoolMemoryConsumption*, void> vkGetCommandPoolMemoryConsumption_ptr;
		public static void vkGetCommandPoolMemoryConsumption(VkDevice device, VkCommandPool commandPool, VkCommandBuffer commandBuffer, VkCommandPoolMemoryConsumption* pConsumption)
			=> vkGetCommandPoolMemoryConsumption_ptr(device, commandPool, commandBuffer, pConsumption);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkFaultQueryBehavior, VkBool32*, uint*, VkFaultData*, VkResult> vkGetFaultData_ptr;
		public static VkResult vkGetFaultData(VkDevice device, VkFaultQueryBehavior faultQueryBehavior, VkBool32* pUnrecordedFaults, uint* pFaultCount, VkFaultData* pFaults)
			=> vkGetFaultData_ptr(device, faultQueryBehavior, pUnrecordedFaults, pFaultCount, pFaults);

		private static delegate* unmanaged[Cdecl]<VkInstance, VkSurfaceKHR, VkAllocationCallbacks*, void> vkDestroySurfaceKHR_ptr;
		public static void vkDestroySurfaceKHR(VkInstance instance, VkSurfaceKHR surface, VkAllocationCallbacks* pAllocator)
			=> vkDestroySurfaceKHR_ptr(instance, surface, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint, VkSurfaceKHR, VkBool32*, VkResult> vkGetPhysicalDeviceSurfaceSupportKHR_ptr;
		public static VkResult vkGetPhysicalDeviceSurfaceSupportKHR(VkPhysicalDevice physicalDevice, uint queueFamilyIndex, VkSurfaceKHR surface, VkBool32* pSupported)
			=> vkGetPhysicalDeviceSurfaceSupportKHR_ptr(physicalDevice, queueFamilyIndex, surface, pSupported);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkSurfaceKHR, VkSurfaceCapabilitiesKHR*, VkResult> vkGetPhysicalDeviceSurfaceCapabilitiesKHR_ptr;
		public static VkResult vkGetPhysicalDeviceSurfaceCapabilitiesKHR(VkPhysicalDevice physicalDevice, VkSurfaceKHR surface, VkSurfaceCapabilitiesKHR* pSurfaceCapabilities)
			=> vkGetPhysicalDeviceSurfaceCapabilitiesKHR_ptr(physicalDevice, surface, pSurfaceCapabilities);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkSurfaceKHR, uint*, VkSurfaceFormatKHR*, VkResult> vkGetPhysicalDeviceSurfaceFormatsKHR_ptr;
		public static VkResult vkGetPhysicalDeviceSurfaceFormatsKHR(VkPhysicalDevice physicalDevice, VkSurfaceKHR surface, uint* pSurfaceFormatCount, VkSurfaceFormatKHR* pSurfaceFormats)
			=> vkGetPhysicalDeviceSurfaceFormatsKHR_ptr(physicalDevice, surface, pSurfaceFormatCount, pSurfaceFormats);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkSurfaceKHR, uint*, VkPresentModeKHR*, VkResult> vkGetPhysicalDeviceSurfacePresentModesKHR_ptr;
		public static VkResult vkGetPhysicalDeviceSurfacePresentModesKHR(VkPhysicalDevice physicalDevice, VkSurfaceKHR surface, uint* pPresentModeCount, VkPresentModeKHR* pPresentModes)
			=> vkGetPhysicalDeviceSurfacePresentModesKHR_ptr(physicalDevice, surface, pPresentModeCount, pPresentModes);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkSwapchainCreateInfoKHR*, VkAllocationCallbacks*, VkSwapchainKHR*, VkResult> vkCreateSwapchainKHR_ptr;
		public static VkResult vkCreateSwapchainKHR(VkDevice device, VkSwapchainCreateInfoKHR* pCreateInfo, VkAllocationCallbacks* pAllocator, VkSwapchainKHR* pSwapchain)
			=> vkCreateSwapchainKHR_ptr(device, pCreateInfo, pAllocator, pSwapchain);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkSwapchainKHR, VkAllocationCallbacks*, void> vkDestroySwapchainKHR_ptr;
		public static void vkDestroySwapchainKHR(VkDevice device, VkSwapchainKHR swapchain, VkAllocationCallbacks* pAllocator)
			=> vkDestroySwapchainKHR_ptr(device, swapchain, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkSwapchainKHR, uint*, VkImage*, VkResult> vkGetSwapchainImagesKHR_ptr;
		public static VkResult vkGetSwapchainImagesKHR(VkDevice device, VkSwapchainKHR swapchain, uint* pSwapchainImageCount, VkImage* pSwapchainImages)
			=> vkGetSwapchainImagesKHR_ptr(device, swapchain, pSwapchainImageCount, pSwapchainImages);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkSwapchainKHR, ulong, VkSemaphore, VkFence, uint*, VkResult> vkAcquireNextImageKHR_ptr;
		public static VkResult vkAcquireNextImageKHR(VkDevice device, VkSwapchainKHR swapchain, ulong timeout, VkSemaphore semaphore, VkFence fence, uint* pImageIndex)
			=> vkAcquireNextImageKHR_ptr(device, swapchain, timeout, semaphore, fence, pImageIndex);

		private static delegate* unmanaged[Cdecl]<VkQueue, VkPresentInfoKHR*, VkResult> vkQueuePresentKHR_ptr;
		public static VkResult vkQueuePresentKHR(VkQueue queue, VkPresentInfoKHR* pPresentInfo)
			=> vkQueuePresentKHR_ptr(queue, pPresentInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDeviceGroupPresentCapabilitiesKHR*, VkResult> vkGetDeviceGroupPresentCapabilitiesKHR_ptr;
		public static VkResult vkGetDeviceGroupPresentCapabilitiesKHR(VkDevice device, VkDeviceGroupPresentCapabilitiesKHR* pDeviceGroupPresentCapabilities)
			=> vkGetDeviceGroupPresentCapabilitiesKHR_ptr(device, pDeviceGroupPresentCapabilities);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkSurfaceKHR, VkDeviceGroupPresentModeFlagsKHR*, VkResult> vkGetDeviceGroupSurfacePresentModesKHR_ptr;
		public static VkResult vkGetDeviceGroupSurfacePresentModesKHR(VkDevice device, VkSurfaceKHR surface, VkDeviceGroupPresentModeFlagsKHR* pModes)
			=> vkGetDeviceGroupSurfacePresentModesKHR_ptr(device, surface, pModes);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkSurfaceKHR, uint*, VkRect2D*, VkResult> vkGetPhysicalDevicePresentRectanglesKHR_ptr;
		public static VkResult vkGetPhysicalDevicePresentRectanglesKHR(VkPhysicalDevice physicalDevice, VkSurfaceKHR surface, uint* pRectCount, VkRect2D* pRects)
			=> vkGetPhysicalDevicePresentRectanglesKHR_ptr(physicalDevice, surface, pRectCount, pRects);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkAcquireNextImageInfoKHR*, uint*, VkResult> vkAcquireNextImage2KHR_ptr;
		public static VkResult vkAcquireNextImage2KHR(VkDevice device, VkAcquireNextImageInfoKHR* pAcquireInfo, uint* pImageIndex)
			=> vkAcquireNextImage2KHR_ptr(device, pAcquireInfo, pImageIndex);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint*, VkDisplayPropertiesKHR*, VkResult> vkGetPhysicalDeviceDisplayPropertiesKHR_ptr;
		public static VkResult vkGetPhysicalDeviceDisplayPropertiesKHR(VkPhysicalDevice physicalDevice, uint* pPropertyCount, VkDisplayPropertiesKHR* pProperties)
			=> vkGetPhysicalDeviceDisplayPropertiesKHR_ptr(physicalDevice, pPropertyCount, pProperties);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint*, VkDisplayPlanePropertiesKHR*, VkResult> vkGetPhysicalDeviceDisplayPlanePropertiesKHR_ptr;
		public static VkResult vkGetPhysicalDeviceDisplayPlanePropertiesKHR(VkPhysicalDevice physicalDevice, uint* pPropertyCount, VkDisplayPlanePropertiesKHR* pProperties)
			=> vkGetPhysicalDeviceDisplayPlanePropertiesKHR_ptr(physicalDevice, pPropertyCount, pProperties);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint, uint*, VkDisplayKHR*, VkResult> vkGetDisplayPlaneSupportedDisplaysKHR_ptr;
		public static VkResult vkGetDisplayPlaneSupportedDisplaysKHR(VkPhysicalDevice physicalDevice, uint planeIndex, uint* pDisplayCount, VkDisplayKHR* pDisplays)
			=> vkGetDisplayPlaneSupportedDisplaysKHR_ptr(physicalDevice, planeIndex, pDisplayCount, pDisplays);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkDisplayKHR, uint*, VkDisplayModePropertiesKHR*, VkResult> vkGetDisplayModePropertiesKHR_ptr;
		public static VkResult vkGetDisplayModePropertiesKHR(VkPhysicalDevice physicalDevice, VkDisplayKHR display, uint* pPropertyCount, VkDisplayModePropertiesKHR* pProperties)
			=> vkGetDisplayModePropertiesKHR_ptr(physicalDevice, display, pPropertyCount, pProperties);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkDisplayKHR, VkDisplayModeCreateInfoKHR*, VkAllocationCallbacks*, VkDisplayModeKHR*, VkResult> vkCreateDisplayModeKHR_ptr;
		public static VkResult vkCreateDisplayModeKHR(VkPhysicalDevice physicalDevice, VkDisplayKHR display, VkDisplayModeCreateInfoKHR* pCreateInfo, VkAllocationCallbacks* pAllocator, VkDisplayModeKHR* pMode)
			=> vkCreateDisplayModeKHR_ptr(physicalDevice, display, pCreateInfo, pAllocator, pMode);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkDisplayModeKHR, uint, VkDisplayPlaneCapabilitiesKHR*, VkResult> vkGetDisplayPlaneCapabilitiesKHR_ptr;
		public static VkResult vkGetDisplayPlaneCapabilitiesKHR(VkPhysicalDevice physicalDevice, VkDisplayModeKHR mode, uint planeIndex, VkDisplayPlaneCapabilitiesKHR* pCapabilities)
			=> vkGetDisplayPlaneCapabilitiesKHR_ptr(physicalDevice, mode, planeIndex, pCapabilities);

		private static delegate* unmanaged[Cdecl]<VkInstance, VkDisplaySurfaceCreateInfoKHR*, VkAllocationCallbacks*, VkSurfaceKHR*, VkResult> vkCreateDisplayPlaneSurfaceKHR_ptr;
		public static VkResult vkCreateDisplayPlaneSurfaceKHR(VkInstance instance, VkDisplaySurfaceCreateInfoKHR* pCreateInfo, VkAllocationCallbacks* pAllocator, VkSurfaceKHR* pSurface)
			=> vkCreateDisplayPlaneSurfaceKHR_ptr(instance, pCreateInfo, pAllocator, pSurface);

		private static delegate* unmanaged[Cdecl]<VkDevice, uint, VkSwapchainCreateInfoKHR*, VkAllocationCallbacks*, VkSwapchainKHR*, VkResult> vkCreateSharedSwapchainsKHR_ptr;
		public static VkResult vkCreateSharedSwapchainsKHR(VkDevice device, uint swapchainCount, VkSwapchainCreateInfoKHR* pCreateInfos, VkAllocationCallbacks* pAllocator, VkSwapchainKHR* pSwapchains)
			=> vkCreateSharedSwapchainsKHR_ptr(device, swapchainCount, pCreateInfos, pAllocator, pSwapchains);

		private static delegate* unmanaged[Cdecl]<VkInstance, VkXlibSurfaceCreateInfoKHR*, VkAllocationCallbacks*, VkSurfaceKHR*, VkResult> vkCreateXlibSurfaceKHR_ptr;
		public static VkResult vkCreateXlibSurfaceKHR(VkInstance instance, VkXlibSurfaceCreateInfoKHR* pCreateInfo, VkAllocationCallbacks* pAllocator, VkSurfaceKHR* pSurface)
			=> vkCreateXlibSurfaceKHR_ptr(instance, pCreateInfo, pAllocator, pSurface);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint, IntPtr, IntPtr, VkBool32> vkGetPhysicalDeviceXlibPresentationSupportKHR_ptr;
		public static VkBool32 vkGetPhysicalDeviceXlibPresentationSupportKHR(VkPhysicalDevice physicalDevice, uint queueFamilyIndex, IntPtr dpy, IntPtr visualID)
			=> vkGetPhysicalDeviceXlibPresentationSupportKHR_ptr(physicalDevice, queueFamilyIndex, dpy, visualID);

		private static delegate* unmanaged[Cdecl]<VkInstance, VkXcbSurfaceCreateInfoKHR*, VkAllocationCallbacks*, VkSurfaceKHR*, VkResult> vkCreateXcbSurfaceKHR_ptr;
		public static VkResult vkCreateXcbSurfaceKHR(VkInstance instance, VkXcbSurfaceCreateInfoKHR* pCreateInfo, VkAllocationCallbacks* pAllocator, VkSurfaceKHR* pSurface)
			=> vkCreateXcbSurfaceKHR_ptr(instance, pCreateInfo, pAllocator, pSurface);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint, IntPtr, IntPtr, VkBool32> vkGetPhysicalDeviceXcbPresentationSupportKHR_ptr;
		public static VkBool32 vkGetPhysicalDeviceXcbPresentationSupportKHR(VkPhysicalDevice physicalDevice, uint queueFamilyIndex, IntPtr connection, IntPtr visual_id)
			=> vkGetPhysicalDeviceXcbPresentationSupportKHR_ptr(physicalDevice, queueFamilyIndex, connection, visual_id);

		private static delegate* unmanaged[Cdecl]<VkInstance, VkWaylandSurfaceCreateInfoKHR*, VkAllocationCallbacks*, VkSurfaceKHR*, VkResult> vkCreateWaylandSurfaceKHR_ptr;
		public static VkResult vkCreateWaylandSurfaceKHR(VkInstance instance, VkWaylandSurfaceCreateInfoKHR* pCreateInfo, VkAllocationCallbacks* pAllocator, VkSurfaceKHR* pSurface)
			=> vkCreateWaylandSurfaceKHR_ptr(instance, pCreateInfo, pAllocator, pSurface);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint, IntPtr, VkBool32> vkGetPhysicalDeviceWaylandPresentationSupportKHR_ptr;
		public static VkBool32 vkGetPhysicalDeviceWaylandPresentationSupportKHR(VkPhysicalDevice physicalDevice, uint queueFamilyIndex, IntPtr display)
			=> vkGetPhysicalDeviceWaylandPresentationSupportKHR_ptr(physicalDevice, queueFamilyIndex, display);

		private static delegate* unmanaged[Cdecl]<VkInstance, VkAndroidSurfaceCreateInfoKHR*, VkAllocationCallbacks*, VkSurfaceKHR*, VkResult> vkCreateAndroidSurfaceKHR_ptr;
		public static VkResult vkCreateAndroidSurfaceKHR(VkInstance instance, VkAndroidSurfaceCreateInfoKHR* pCreateInfo, VkAllocationCallbacks* pAllocator, VkSurfaceKHR* pSurface)
			=> vkCreateAndroidSurfaceKHR_ptr(instance, pCreateInfo, pAllocator, pSurface);

		private static delegate* unmanaged[Cdecl]<VkInstance, VkWin32SurfaceCreateInfoKHR*, VkAllocationCallbacks*, VkSurfaceKHR*, VkResult> vkCreateWin32SurfaceKHR_ptr;
		public static VkResult vkCreateWin32SurfaceKHR(VkInstance instance, VkWin32SurfaceCreateInfoKHR* pCreateInfo, VkAllocationCallbacks* pAllocator, VkSurfaceKHR* pSurface)
			=> vkCreateWin32SurfaceKHR_ptr(instance, pCreateInfo, pAllocator, pSurface);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint, VkBool32> vkGetPhysicalDeviceWin32PresentationSupportKHR_ptr;
		public static VkBool32 vkGetPhysicalDeviceWin32PresentationSupportKHR(VkPhysicalDevice physicalDevice, uint queueFamilyIndex)
			=> vkGetPhysicalDeviceWin32PresentationSupportKHR_ptr(physicalDevice, queueFamilyIndex);

		private static delegate* unmanaged[Cdecl]<VkInstance, VkDebugReportCallbackCreateInfoEXT*, VkAllocationCallbacks*, VkDebugReportCallbackEXT*, VkResult> vkCreateDebugReportCallbackEXT_ptr;
		public static VkResult vkCreateDebugReportCallbackEXT(VkInstance instance, VkDebugReportCallbackCreateInfoEXT* pCreateInfo, VkAllocationCallbacks* pAllocator, VkDebugReportCallbackEXT* pCallback)
			=> vkCreateDebugReportCallbackEXT_ptr(instance, pCreateInfo, pAllocator, pCallback);

		private static delegate* unmanaged[Cdecl]<VkInstance, VkDebugReportCallbackEXT, VkAllocationCallbacks*, void> vkDestroyDebugReportCallbackEXT_ptr;
		public static void vkDestroyDebugReportCallbackEXT(VkInstance instance, VkDebugReportCallbackEXT callback, VkAllocationCallbacks* pAllocator)
			=> vkDestroyDebugReportCallbackEXT_ptr(instance, callback, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkInstance, VkDebugReportFlagsEXT, VkDebugReportObjectTypeEXT, ulong, UIntPtr, int, byte*, byte*, void> vkDebugReportMessageEXT_ptr;
		public static void vkDebugReportMessageEXT(VkInstance instance, VkDebugReportFlagsEXT flags, VkDebugReportObjectTypeEXT objectType, ulong vkObject, UIntPtr location, int messageCode, byte* pLayerPrefix, byte* pMessage)
			=> vkDebugReportMessageEXT_ptr(instance, flags, objectType, vkObject, location, messageCode, pLayerPrefix, pMessage);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDebugMarkerObjectTagInfoEXT*, VkResult> vkDebugMarkerSetObjectTagEXT_ptr;
		public static VkResult vkDebugMarkerSetObjectTagEXT(VkDevice device, VkDebugMarkerObjectTagInfoEXT* pTagInfo)
			=> vkDebugMarkerSetObjectTagEXT_ptr(device, pTagInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDebugMarkerObjectNameInfoEXT*, VkResult> vkDebugMarkerSetObjectNameEXT_ptr;
		public static VkResult vkDebugMarkerSetObjectNameEXT(VkDevice device, VkDebugMarkerObjectNameInfoEXT* pNameInfo)
			=> vkDebugMarkerSetObjectNameEXT_ptr(device, pNameInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDebugMarkerMarkerInfoEXT*, void> vkCmdDebugMarkerBeginEXT_ptr;
		public static void vkCmdDebugMarkerBeginEXT(VkCommandBuffer commandBuffer, VkDebugMarkerMarkerInfoEXT* pMarkerInfo)
			=> vkCmdDebugMarkerBeginEXT_ptr(commandBuffer, pMarkerInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, void> vkCmdDebugMarkerEndEXT_ptr;
		public static void vkCmdDebugMarkerEndEXT(VkCommandBuffer commandBuffer)
			=> vkCmdDebugMarkerEndEXT_ptr(commandBuffer);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDebugMarkerMarkerInfoEXT*, void> vkCmdDebugMarkerInsertEXT_ptr;
		public static void vkCmdDebugMarkerInsertEXT(VkCommandBuffer commandBuffer, VkDebugMarkerMarkerInfoEXT* pMarkerInfo)
			=> vkCmdDebugMarkerInsertEXT_ptr(commandBuffer, pMarkerInfo);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkVideoProfileInfoKHR*, VkVideoCapabilitiesKHR*, VkResult> vkGetPhysicalDeviceVideoCapabilitiesKHR_ptr;
		public static VkResult vkGetPhysicalDeviceVideoCapabilitiesKHR(VkPhysicalDevice physicalDevice, VkVideoProfileInfoKHR* pVideoProfile, VkVideoCapabilitiesKHR* pCapabilities)
			=> vkGetPhysicalDeviceVideoCapabilitiesKHR_ptr(physicalDevice, pVideoProfile, pCapabilities);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceVideoFormatInfoKHR*, uint*, VkVideoFormatPropertiesKHR*, VkResult> vkGetPhysicalDeviceVideoFormatPropertiesKHR_ptr;
		public static VkResult vkGetPhysicalDeviceVideoFormatPropertiesKHR(VkPhysicalDevice physicalDevice, VkPhysicalDeviceVideoFormatInfoKHR* pVideoFormatInfo, uint* pVideoFormatPropertyCount, VkVideoFormatPropertiesKHR* pVideoFormatProperties)
			=> vkGetPhysicalDeviceVideoFormatPropertiesKHR_ptr(physicalDevice, pVideoFormatInfo, pVideoFormatPropertyCount, pVideoFormatProperties);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkVideoSessionCreateInfoKHR*, VkAllocationCallbacks*, VkVideoSessionKHR*, VkResult> vkCreateVideoSessionKHR_ptr;
		public static VkResult vkCreateVideoSessionKHR(VkDevice device, VkVideoSessionCreateInfoKHR* pCreateInfo, VkAllocationCallbacks* pAllocator, VkVideoSessionKHR* pVideoSession)
			=> vkCreateVideoSessionKHR_ptr(device, pCreateInfo, pAllocator, pVideoSession);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkVideoSessionKHR, VkAllocationCallbacks*, void> vkDestroyVideoSessionKHR_ptr;
		public static void vkDestroyVideoSessionKHR(VkDevice device, VkVideoSessionKHR videoSession, VkAllocationCallbacks* pAllocator)
			=> vkDestroyVideoSessionKHR_ptr(device, videoSession, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkVideoSessionKHR, uint*, VkVideoSessionMemoryRequirementsKHR*, VkResult> vkGetVideoSessionMemoryRequirementsKHR_ptr;
		public static VkResult vkGetVideoSessionMemoryRequirementsKHR(VkDevice device, VkVideoSessionKHR videoSession, uint* pMemoryRequirementsCount, VkVideoSessionMemoryRequirementsKHR* pMemoryRequirements)
			=> vkGetVideoSessionMemoryRequirementsKHR_ptr(device, videoSession, pMemoryRequirementsCount, pMemoryRequirements);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkVideoSessionKHR, uint, VkBindVideoSessionMemoryInfoKHR*, VkResult> vkBindVideoSessionMemoryKHR_ptr;
		public static VkResult vkBindVideoSessionMemoryKHR(VkDevice device, VkVideoSessionKHR videoSession, uint bindSessionMemoryInfoCount, VkBindVideoSessionMemoryInfoKHR* pBindSessionMemoryInfos)
			=> vkBindVideoSessionMemoryKHR_ptr(device, videoSession, bindSessionMemoryInfoCount, pBindSessionMemoryInfos);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkVideoSessionParametersCreateInfoKHR*, VkAllocationCallbacks*, VkVideoSessionParametersKHR*, VkResult> vkCreateVideoSessionParametersKHR_ptr;
		public static VkResult vkCreateVideoSessionParametersKHR(VkDevice device, VkVideoSessionParametersCreateInfoKHR* pCreateInfo, VkAllocationCallbacks* pAllocator, VkVideoSessionParametersKHR* pVideoSessionParameters)
			=> vkCreateVideoSessionParametersKHR_ptr(device, pCreateInfo, pAllocator, pVideoSessionParameters);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkVideoSessionParametersKHR, VkVideoSessionParametersUpdateInfoKHR*, VkResult> vkUpdateVideoSessionParametersKHR_ptr;
		public static VkResult vkUpdateVideoSessionParametersKHR(VkDevice device, VkVideoSessionParametersKHR videoSessionParameters, VkVideoSessionParametersUpdateInfoKHR* pUpdateInfo)
			=> vkUpdateVideoSessionParametersKHR_ptr(device, videoSessionParameters, pUpdateInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkVideoSessionParametersKHR, VkAllocationCallbacks*, void> vkDestroyVideoSessionParametersKHR_ptr;
		public static void vkDestroyVideoSessionParametersKHR(VkDevice device, VkVideoSessionParametersKHR videoSessionParameters, VkAllocationCallbacks* pAllocator)
			=> vkDestroyVideoSessionParametersKHR_ptr(device, videoSessionParameters, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkVideoBeginCodingInfoKHR*, void> vkCmdBeginVideoCodingKHR_ptr;
		public static void vkCmdBeginVideoCodingKHR(VkCommandBuffer commandBuffer, VkVideoBeginCodingInfoKHR* pBeginInfo)
			=> vkCmdBeginVideoCodingKHR_ptr(commandBuffer, pBeginInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkVideoEndCodingInfoKHR*, void> vkCmdEndVideoCodingKHR_ptr;
		public static void vkCmdEndVideoCodingKHR(VkCommandBuffer commandBuffer, VkVideoEndCodingInfoKHR* pEndCodingInfo)
			=> vkCmdEndVideoCodingKHR_ptr(commandBuffer, pEndCodingInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkVideoCodingControlInfoKHR*, void> vkCmdControlVideoCodingKHR_ptr;
		public static void vkCmdControlVideoCodingKHR(VkCommandBuffer commandBuffer, VkVideoCodingControlInfoKHR* pCodingControlInfo)
			=> vkCmdControlVideoCodingKHR_ptr(commandBuffer, pCodingControlInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkVideoDecodeInfoKHR*, void> vkCmdDecodeVideoKHR_ptr;
		public static void vkCmdDecodeVideoKHR(VkCommandBuffer commandBuffer, VkVideoDecodeInfoKHR* pDecodeInfo)
			=> vkCmdDecodeVideoKHR_ptr(commandBuffer, pDecodeInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkBuffer*, ulong*, ulong*, void> vkCmdBindTransformFeedbackBuffersEXT_ptr;
		public static void vkCmdBindTransformFeedbackBuffersEXT(VkCommandBuffer commandBuffer, uint firstBinding, uint bindingCount, VkBuffer* pBuffers, ulong* pOffsets, ulong* pSizes)
			=> vkCmdBindTransformFeedbackBuffersEXT_ptr(commandBuffer, firstBinding, bindingCount, pBuffers, pOffsets, pSizes);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkBuffer*, ulong*, void> vkCmdBeginTransformFeedbackEXT_ptr;
		public static void vkCmdBeginTransformFeedbackEXT(VkCommandBuffer commandBuffer, uint firstCounterBuffer, uint counterBufferCount, VkBuffer* pCounterBuffers, ulong* pCounterBufferOffsets)
			=> vkCmdBeginTransformFeedbackEXT_ptr(commandBuffer, firstCounterBuffer, counterBufferCount, pCounterBuffers, pCounterBufferOffsets);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkBuffer*, ulong*, void> vkCmdEndTransformFeedbackEXT_ptr;
		public static void vkCmdEndTransformFeedbackEXT(VkCommandBuffer commandBuffer, uint firstCounterBuffer, uint counterBufferCount, VkBuffer* pCounterBuffers, ulong* pCounterBufferOffsets)
			=> vkCmdEndTransformFeedbackEXT_ptr(commandBuffer, firstCounterBuffer, counterBufferCount, pCounterBuffers, pCounterBufferOffsets);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkQueryPool, uint, VkQueryControlFlags, uint, void> vkCmdBeginQueryIndexedEXT_ptr;
		public static void vkCmdBeginQueryIndexedEXT(VkCommandBuffer commandBuffer, VkQueryPool queryPool, uint query, VkQueryControlFlags flags, uint index)
			=> vkCmdBeginQueryIndexedEXT_ptr(commandBuffer, queryPool, query, flags, index);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkQueryPool, uint, uint, void> vkCmdEndQueryIndexedEXT_ptr;
		public static void vkCmdEndQueryIndexedEXT(VkCommandBuffer commandBuffer, VkQueryPool queryPool, uint query, uint index)
			=> vkCmdEndQueryIndexedEXT_ptr(commandBuffer, queryPool, query, index);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkBuffer, ulong, uint, uint, void> vkCmdDrawIndirectByteCountEXT_ptr;
		public static void vkCmdDrawIndirectByteCountEXT(VkCommandBuffer commandBuffer, uint instanceCount, uint firstInstance, VkBuffer counterBuffer, ulong counterBufferOffset, uint counterOffset, uint vertexStride)
			=> vkCmdDrawIndirectByteCountEXT_ptr(commandBuffer, instanceCount, firstInstance, counterBuffer, counterBufferOffset, counterOffset, vertexStride);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkCuModuleCreateInfoNVX*, VkAllocationCallbacks*, VkCuModuleNVX*, VkResult> vkCreateCuModuleNVX_ptr;
		public static VkResult vkCreateCuModuleNVX(VkDevice device, VkCuModuleCreateInfoNVX* pCreateInfo, VkAllocationCallbacks* pAllocator, VkCuModuleNVX* pModule)
			=> vkCreateCuModuleNVX_ptr(device, pCreateInfo, pAllocator, pModule);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkCuFunctionCreateInfoNVX*, VkAllocationCallbacks*, VkCuFunctionNVX*, VkResult> vkCreateCuFunctionNVX_ptr;
		public static VkResult vkCreateCuFunctionNVX(VkDevice device, VkCuFunctionCreateInfoNVX* pCreateInfo, VkAllocationCallbacks* pAllocator, VkCuFunctionNVX* pFunction)
			=> vkCreateCuFunctionNVX_ptr(device, pCreateInfo, pAllocator, pFunction);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkCuModuleNVX, VkAllocationCallbacks*, void> vkDestroyCuModuleNVX_ptr;
		public static void vkDestroyCuModuleNVX(VkDevice device, VkCuModuleNVX module, VkAllocationCallbacks* pAllocator)
			=> vkDestroyCuModuleNVX_ptr(device, module, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkCuFunctionNVX, VkAllocationCallbacks*, void> vkDestroyCuFunctionNVX_ptr;
		public static void vkDestroyCuFunctionNVX(VkDevice device, VkCuFunctionNVX function, VkAllocationCallbacks* pAllocator)
			=> vkDestroyCuFunctionNVX_ptr(device, function, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCuLaunchInfoNVX*, void> vkCmdCuLaunchKernelNVX_ptr;
		public static void vkCmdCuLaunchKernelNVX(VkCommandBuffer commandBuffer, VkCuLaunchInfoNVX* pLaunchInfo)
			=> vkCmdCuLaunchKernelNVX_ptr(commandBuffer, pLaunchInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkImageViewHandleInfoNVX*, uint> vkGetImageViewHandleNVX_ptr;
		public static uint vkGetImageViewHandleNVX(VkDevice device, VkImageViewHandleInfoNVX* pInfo)
			=> vkGetImageViewHandleNVX_ptr(device, pInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkImageViewHandleInfoNVX*, ulong> vkGetImageViewHandle64NVX_ptr;
		public static ulong vkGetImageViewHandle64NVX(VkDevice device, VkImageViewHandleInfoNVX* pInfo)
			=> vkGetImageViewHandle64NVX_ptr(device, pInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkImageView, VkImageViewAddressPropertiesNVX*, VkResult> vkGetImageViewAddressNVX_ptr;
		public static VkResult vkGetImageViewAddressNVX(VkDevice device, VkImageView imageView, VkImageViewAddressPropertiesNVX* pProperties)
			=> vkGetImageViewAddressNVX_ptr(device, imageView, pProperties);

		private static delegate* unmanaged[Cdecl]<VkDevice, ulong, ulong, ulong> vkGetDeviceCombinedImageSamplerIndexNVX_ptr;
		public static ulong vkGetDeviceCombinedImageSamplerIndexNVX(VkDevice device, ulong imageViewIndex, ulong samplerIndex)
			=> vkGetDeviceCombinedImageSamplerIndexNVX_ptr(device, imageViewIndex, samplerIndex);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkPipeline, VkShaderStageFlags, VkShaderInfoTypeAMD, UIntPtr*, void*, VkResult> vkGetShaderInfoAMD_ptr;
		public static VkResult vkGetShaderInfoAMD(VkDevice device, VkPipeline pipeline, VkShaderStageFlags shaderStage, VkShaderInfoTypeAMD infoType, UIntPtr* pInfoSize, void* pInfo)
			=> vkGetShaderInfoAMD_ptr(device, pipeline, shaderStage, infoType, pInfoSize, pInfo);

		private static delegate* unmanaged[Cdecl]<VkInstance, VkStreamDescriptorSurfaceCreateInfoGGP*, VkAllocationCallbacks*, VkSurfaceKHR*, VkResult> vkCreateStreamDescriptorSurfaceGGP_ptr;
		public static VkResult vkCreateStreamDescriptorSurfaceGGP(VkInstance instance, VkStreamDescriptorSurfaceCreateInfoGGP* pCreateInfo, VkAllocationCallbacks* pAllocator, VkSurfaceKHR* pSurface)
			=> vkCreateStreamDescriptorSurfaceGGP_ptr(instance, pCreateInfo, pAllocator, pSurface);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkFormat, VkImageType, VkImageTiling, VkImageUsageFlags, VkImageCreateFlags, VkExternalMemoryHandleTypeFlagsNV, VkExternalImageFormatPropertiesNV*, VkResult> vkGetPhysicalDeviceExternalImageFormatPropertiesNV_ptr;
		public static VkResult vkGetPhysicalDeviceExternalImageFormatPropertiesNV(VkPhysicalDevice physicalDevice, VkFormat format, VkImageType type, VkImageTiling tiling, VkImageUsageFlags usage, VkImageCreateFlags flags, VkExternalMemoryHandleTypeFlagsNV externalHandleType, VkExternalImageFormatPropertiesNV* pExternalImageFormatProperties)
			=> vkGetPhysicalDeviceExternalImageFormatPropertiesNV_ptr(physicalDevice, format, type, tiling, usage, flags, externalHandleType, pExternalImageFormatProperties);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDeviceMemory, VkExternalMemoryHandleTypeFlagsNV, IntPtr, VkResult> vkGetMemoryWin32HandleNV_ptr;
		public static VkResult vkGetMemoryWin32HandleNV(VkDevice device, VkDeviceMemory memory, VkExternalMemoryHandleTypeFlagsNV handleType, IntPtr pHandle)
			=> vkGetMemoryWin32HandleNV_ptr(device, memory, handleType, pHandle);

		private static delegate* unmanaged[Cdecl]<VkInstance, VkViSurfaceCreateInfoNN*, VkAllocationCallbacks*, VkSurfaceKHR*, VkResult> vkCreateViSurfaceNN_ptr;
		public static VkResult vkCreateViSurfaceNN(VkInstance instance, VkViSurfaceCreateInfoNN* pCreateInfo, VkAllocationCallbacks* pAllocator, VkSurfaceKHR* pSurface)
			=> vkCreateViSurfaceNN_ptr(instance, pCreateInfo, pAllocator, pSurface);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkMemoryGetWin32HandleInfoKHR*, IntPtr, VkResult> vkGetMemoryWin32HandleKHR_ptr;
		public static VkResult vkGetMemoryWin32HandleKHR(VkDevice device, VkMemoryGetWin32HandleInfoKHR* pGetWin32HandleInfo, IntPtr pHandle)
			=> vkGetMemoryWin32HandleKHR_ptr(device, pGetWin32HandleInfo, pHandle);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkExternalMemoryHandleTypeFlags, IntPtr, VkMemoryWin32HandlePropertiesKHR*, VkResult> vkGetMemoryWin32HandlePropertiesKHR_ptr;
		public static VkResult vkGetMemoryWin32HandlePropertiesKHR(VkDevice device, VkExternalMemoryHandleTypeFlags handleType, IntPtr handle, VkMemoryWin32HandlePropertiesKHR* pMemoryWin32HandleProperties)
			=> vkGetMemoryWin32HandlePropertiesKHR_ptr(device, handleType, handle, pMemoryWin32HandleProperties);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkMemoryGetFdInfoKHR*, int*, VkResult> vkGetMemoryFdKHR_ptr;
		public static VkResult vkGetMemoryFdKHR(VkDevice device, VkMemoryGetFdInfoKHR* pGetFdInfo, int* pFd)
			=> vkGetMemoryFdKHR_ptr(device, pGetFdInfo, pFd);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkExternalMemoryHandleTypeFlags, int, VkMemoryFdPropertiesKHR*, VkResult> vkGetMemoryFdPropertiesKHR_ptr;
		public static VkResult vkGetMemoryFdPropertiesKHR(VkDevice device, VkExternalMemoryHandleTypeFlags handleType, int fd, VkMemoryFdPropertiesKHR* pMemoryFdProperties)
			=> vkGetMemoryFdPropertiesKHR_ptr(device, handleType, fd, pMemoryFdProperties);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkImportSemaphoreWin32HandleInfoKHR*, VkResult> vkImportSemaphoreWin32HandleKHR_ptr;
		public static VkResult vkImportSemaphoreWin32HandleKHR(VkDevice device, VkImportSemaphoreWin32HandleInfoKHR* pImportSemaphoreWin32HandleInfo)
			=> vkImportSemaphoreWin32HandleKHR_ptr(device, pImportSemaphoreWin32HandleInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkSemaphoreGetWin32HandleInfoKHR*, IntPtr, VkResult> vkGetSemaphoreWin32HandleKHR_ptr;
		public static VkResult vkGetSemaphoreWin32HandleKHR(VkDevice device, VkSemaphoreGetWin32HandleInfoKHR* pGetWin32HandleInfo, IntPtr pHandle)
			=> vkGetSemaphoreWin32HandleKHR_ptr(device, pGetWin32HandleInfo, pHandle);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkImportSemaphoreFdInfoKHR*, VkResult> vkImportSemaphoreFdKHR_ptr;
		public static VkResult vkImportSemaphoreFdKHR(VkDevice device, VkImportSemaphoreFdInfoKHR* pImportSemaphoreFdInfo)
			=> vkImportSemaphoreFdKHR_ptr(device, pImportSemaphoreFdInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkSemaphoreGetFdInfoKHR*, int*, VkResult> vkGetSemaphoreFdKHR_ptr;
		public static VkResult vkGetSemaphoreFdKHR(VkDevice device, VkSemaphoreGetFdInfoKHR* pGetFdInfo, int* pFd)
			=> vkGetSemaphoreFdKHR_ptr(device, pGetFdInfo, pFd);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkConditionalRenderingBeginInfoEXT*, void> vkCmdBeginConditionalRenderingEXT_ptr;
		public static void vkCmdBeginConditionalRenderingEXT(VkCommandBuffer commandBuffer, VkConditionalRenderingBeginInfoEXT* pConditionalRenderingBegin)
			=> vkCmdBeginConditionalRenderingEXT_ptr(commandBuffer, pConditionalRenderingBegin);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, void> vkCmdEndConditionalRenderingEXT_ptr;
		public static void vkCmdEndConditionalRenderingEXT(VkCommandBuffer commandBuffer)
			=> vkCmdEndConditionalRenderingEXT_ptr(commandBuffer);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkViewportWScalingNV*, void> vkCmdSetViewportWScalingNV_ptr;
		public static void vkCmdSetViewportWScalingNV(VkCommandBuffer commandBuffer, uint firstViewport, uint viewportCount, VkViewportWScalingNV* pViewportWScalings)
			=> vkCmdSetViewportWScalingNV_ptr(commandBuffer, firstViewport, viewportCount, pViewportWScalings);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkDisplayKHR, VkResult> vkReleaseDisplayEXT_ptr;
		public static VkResult vkReleaseDisplayEXT(VkPhysicalDevice physicalDevice, VkDisplayKHR display)
			=> vkReleaseDisplayEXT_ptr(physicalDevice, display);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, IntPtr, VkDisplayKHR, VkResult> vkAcquireXlibDisplayEXT_ptr;
		public static VkResult vkAcquireXlibDisplayEXT(VkPhysicalDevice physicalDevice, IntPtr dpy, VkDisplayKHR display)
			=> vkAcquireXlibDisplayEXT_ptr(physicalDevice, dpy, display);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, IntPtr, IntPtr, VkDisplayKHR*, VkResult> vkGetRandROutputDisplayEXT_ptr;
		public static VkResult vkGetRandROutputDisplayEXT(VkPhysicalDevice physicalDevice, IntPtr dpy, IntPtr rrOutput, VkDisplayKHR* pDisplay)
			=> vkGetRandROutputDisplayEXT_ptr(physicalDevice, dpy, rrOutput, pDisplay);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkSurfaceKHR, VkSurfaceCapabilities2EXT*, VkResult> vkGetPhysicalDeviceSurfaceCapabilities2EXT_ptr;
		public static VkResult vkGetPhysicalDeviceSurfaceCapabilities2EXT(VkPhysicalDevice physicalDevice, VkSurfaceKHR surface, VkSurfaceCapabilities2EXT* pSurfaceCapabilities)
			=> vkGetPhysicalDeviceSurfaceCapabilities2EXT_ptr(physicalDevice, surface, pSurfaceCapabilities);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDisplayKHR, VkDisplayPowerInfoEXT*, VkResult> vkDisplayPowerControlEXT_ptr;
		public static VkResult vkDisplayPowerControlEXT(VkDevice device, VkDisplayKHR display, VkDisplayPowerInfoEXT* pDisplayPowerInfo)
			=> vkDisplayPowerControlEXT_ptr(device, display, pDisplayPowerInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDeviceEventInfoEXT*, VkAllocationCallbacks*, VkFence*, VkResult> vkRegisterDeviceEventEXT_ptr;
		public static VkResult vkRegisterDeviceEventEXT(VkDevice device, VkDeviceEventInfoEXT* pDeviceEventInfo, VkAllocationCallbacks* pAllocator, VkFence* pFence)
			=> vkRegisterDeviceEventEXT_ptr(device, pDeviceEventInfo, pAllocator, pFence);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDisplayKHR, VkDisplayEventInfoEXT*, VkAllocationCallbacks*, VkFence*, VkResult> vkRegisterDisplayEventEXT_ptr;
		public static VkResult vkRegisterDisplayEventEXT(VkDevice device, VkDisplayKHR display, VkDisplayEventInfoEXT* pDisplayEventInfo, VkAllocationCallbacks* pAllocator, VkFence* pFence)
			=> vkRegisterDisplayEventEXT_ptr(device, display, pDisplayEventInfo, pAllocator, pFence);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkSwapchainKHR, VkSurfaceCounterFlagsEXT, ulong*, VkResult> vkGetSwapchainCounterEXT_ptr;
		public static VkResult vkGetSwapchainCounterEXT(VkDevice device, VkSwapchainKHR swapchain, VkSurfaceCounterFlagsEXT counter, ulong* pCounterValue)
			=> vkGetSwapchainCounterEXT_ptr(device, swapchain, counter, pCounterValue);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkSwapchainKHR, VkRefreshCycleDurationGOOGLE*, VkResult> vkGetRefreshCycleDurationGOOGLE_ptr;
		public static VkResult vkGetRefreshCycleDurationGOOGLE(VkDevice device, VkSwapchainKHR swapchain, VkRefreshCycleDurationGOOGLE* pDisplayTimingProperties)
			=> vkGetRefreshCycleDurationGOOGLE_ptr(device, swapchain, pDisplayTimingProperties);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkSwapchainKHR, uint*, VkPastPresentationTimingGOOGLE*, VkResult> vkGetPastPresentationTimingGOOGLE_ptr;
		public static VkResult vkGetPastPresentationTimingGOOGLE(VkDevice device, VkSwapchainKHR swapchain, uint* pPresentationTimingCount, VkPastPresentationTimingGOOGLE* pPresentationTimings)
			=> vkGetPastPresentationTimingGOOGLE_ptr(device, swapchain, pPresentationTimingCount, pPresentationTimings);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkRect2D*, void> vkCmdSetDiscardRectangleEXT_ptr;
		public static void vkCmdSetDiscardRectangleEXT(VkCommandBuffer commandBuffer, uint firstDiscardRectangle, uint discardRectangleCount, VkRect2D* pDiscardRectangles)
			=> vkCmdSetDiscardRectangleEXT_ptr(commandBuffer, firstDiscardRectangle, discardRectangleCount, pDiscardRectangles);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void> vkCmdSetDiscardRectangleEnableEXT_ptr;
		public static void vkCmdSetDiscardRectangleEnableEXT(VkCommandBuffer commandBuffer, VkBool32 discardRectangleEnable)
			=> vkCmdSetDiscardRectangleEnableEXT_ptr(commandBuffer, discardRectangleEnable);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDiscardRectangleModeEXT, void> vkCmdSetDiscardRectangleModeEXT_ptr;
		public static void vkCmdSetDiscardRectangleModeEXT(VkCommandBuffer commandBuffer, VkDiscardRectangleModeEXT discardRectangleMode)
			=> vkCmdSetDiscardRectangleModeEXT_ptr(commandBuffer, discardRectangleMode);

		private static delegate* unmanaged[Cdecl]<VkDevice, uint, VkSwapchainKHR*, VkHdrMetadataEXT*, void> vkSetHdrMetadataEXT_ptr;
		public static void vkSetHdrMetadataEXT(VkDevice device, uint swapchainCount, VkSwapchainKHR* pSwapchains, VkHdrMetadataEXT* pMetadata)
			=> vkSetHdrMetadataEXT_ptr(device, swapchainCount, pSwapchains, pMetadata);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkSwapchainKHR, VkResult> vkGetSwapchainStatusKHR_ptr;
		public static VkResult vkGetSwapchainStatusKHR(VkDevice device, VkSwapchainKHR swapchain)
			=> vkGetSwapchainStatusKHR_ptr(device, swapchain);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkImportFenceWin32HandleInfoKHR*, VkResult> vkImportFenceWin32HandleKHR_ptr;
		public static VkResult vkImportFenceWin32HandleKHR(VkDevice device, VkImportFenceWin32HandleInfoKHR* pImportFenceWin32HandleInfo)
			=> vkImportFenceWin32HandleKHR_ptr(device, pImportFenceWin32HandleInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkFenceGetWin32HandleInfoKHR*, IntPtr, VkResult> vkGetFenceWin32HandleKHR_ptr;
		public static VkResult vkGetFenceWin32HandleKHR(VkDevice device, VkFenceGetWin32HandleInfoKHR* pGetWin32HandleInfo, IntPtr pHandle)
			=> vkGetFenceWin32HandleKHR_ptr(device, pGetWin32HandleInfo, pHandle);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkImportFenceFdInfoKHR*, VkResult> vkImportFenceFdKHR_ptr;
		public static VkResult vkImportFenceFdKHR(VkDevice device, VkImportFenceFdInfoKHR* pImportFenceFdInfo)
			=> vkImportFenceFdKHR_ptr(device, pImportFenceFdInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkFenceGetFdInfoKHR*, int*, VkResult> vkGetFenceFdKHR_ptr;
		public static VkResult vkGetFenceFdKHR(VkDevice device, VkFenceGetFdInfoKHR* pGetFdInfo, int* pFd)
			=> vkGetFenceFdKHR_ptr(device, pGetFdInfo, pFd);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint, uint*, VkPerformanceCounterKHR*, VkPerformanceCounterDescriptionKHR*, VkResult> vkEnumeratePhysicalDeviceQueueFamilyPerformanceQueryCountersKHR_ptr;
		public static VkResult vkEnumeratePhysicalDeviceQueueFamilyPerformanceQueryCountersKHR(VkPhysicalDevice physicalDevice, uint queueFamilyIndex, uint* pCounterCount, VkPerformanceCounterKHR* pCounters, VkPerformanceCounterDescriptionKHR* pCounterDescriptions)
			=> vkEnumeratePhysicalDeviceQueueFamilyPerformanceQueryCountersKHR_ptr(physicalDevice, queueFamilyIndex, pCounterCount, pCounters, pCounterDescriptions);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkQueryPoolPerformanceCreateInfoKHR*, uint*, void> vkGetPhysicalDeviceQueueFamilyPerformanceQueryPassesKHR_ptr;
		public static void vkGetPhysicalDeviceQueueFamilyPerformanceQueryPassesKHR(VkPhysicalDevice physicalDevice, VkQueryPoolPerformanceCreateInfoKHR* pPerformanceQueryCreateInfo, uint* pNumPasses)
			=> vkGetPhysicalDeviceQueueFamilyPerformanceQueryPassesKHR_ptr(physicalDevice, pPerformanceQueryCreateInfo, pNumPasses);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkAcquireProfilingLockInfoKHR*, VkResult> vkAcquireProfilingLockKHR_ptr;
		public static VkResult vkAcquireProfilingLockKHR(VkDevice device, VkAcquireProfilingLockInfoKHR* pInfo)
			=> vkAcquireProfilingLockKHR_ptr(device, pInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, void> vkReleaseProfilingLockKHR_ptr;
		public static void vkReleaseProfilingLockKHR(VkDevice device)
			=> vkReleaseProfilingLockKHR_ptr(device);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceSurfaceInfo2KHR*, VkSurfaceCapabilities2KHR*, VkResult> vkGetPhysicalDeviceSurfaceCapabilities2KHR_ptr;
		public static VkResult vkGetPhysicalDeviceSurfaceCapabilities2KHR(VkPhysicalDevice physicalDevice, VkPhysicalDeviceSurfaceInfo2KHR* pSurfaceInfo, VkSurfaceCapabilities2KHR* pSurfaceCapabilities)
			=> vkGetPhysicalDeviceSurfaceCapabilities2KHR_ptr(physicalDevice, pSurfaceInfo, pSurfaceCapabilities);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceSurfaceInfo2KHR*, uint*, VkSurfaceFormat2KHR*, VkResult> vkGetPhysicalDeviceSurfaceFormats2KHR_ptr;
		public static VkResult vkGetPhysicalDeviceSurfaceFormats2KHR(VkPhysicalDevice physicalDevice, VkPhysicalDeviceSurfaceInfo2KHR* pSurfaceInfo, uint* pSurfaceFormatCount, VkSurfaceFormat2KHR* pSurfaceFormats)
			=> vkGetPhysicalDeviceSurfaceFormats2KHR_ptr(physicalDevice, pSurfaceInfo, pSurfaceFormatCount, pSurfaceFormats);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint*, VkDisplayProperties2KHR*, VkResult> vkGetPhysicalDeviceDisplayProperties2KHR_ptr;
		public static VkResult vkGetPhysicalDeviceDisplayProperties2KHR(VkPhysicalDevice physicalDevice, uint* pPropertyCount, VkDisplayProperties2KHR* pProperties)
			=> vkGetPhysicalDeviceDisplayProperties2KHR_ptr(physicalDevice, pPropertyCount, pProperties);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint*, VkDisplayPlaneProperties2KHR*, VkResult> vkGetPhysicalDeviceDisplayPlaneProperties2KHR_ptr;
		public static VkResult vkGetPhysicalDeviceDisplayPlaneProperties2KHR(VkPhysicalDevice physicalDevice, uint* pPropertyCount, VkDisplayPlaneProperties2KHR* pProperties)
			=> vkGetPhysicalDeviceDisplayPlaneProperties2KHR_ptr(physicalDevice, pPropertyCount, pProperties);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkDisplayKHR, uint*, VkDisplayModeProperties2KHR*, VkResult> vkGetDisplayModeProperties2KHR_ptr;
		public static VkResult vkGetDisplayModeProperties2KHR(VkPhysicalDevice physicalDevice, VkDisplayKHR display, uint* pPropertyCount, VkDisplayModeProperties2KHR* pProperties)
			=> vkGetDisplayModeProperties2KHR_ptr(physicalDevice, display, pPropertyCount, pProperties);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkDisplayPlaneInfo2KHR*, VkDisplayPlaneCapabilities2KHR*, VkResult> vkGetDisplayPlaneCapabilities2KHR_ptr;
		public static VkResult vkGetDisplayPlaneCapabilities2KHR(VkPhysicalDevice physicalDevice, VkDisplayPlaneInfo2KHR* pDisplayPlaneInfo, VkDisplayPlaneCapabilities2KHR* pCapabilities)
			=> vkGetDisplayPlaneCapabilities2KHR_ptr(physicalDevice, pDisplayPlaneInfo, pCapabilities);

		private static delegate* unmanaged[Cdecl]<VkInstance, VkIOSSurfaceCreateInfoMVK*, VkAllocationCallbacks*, VkSurfaceKHR*, VkResult> vkCreateIOSSurfaceMVK_ptr;
		public static VkResult vkCreateIOSSurfaceMVK(VkInstance instance, VkIOSSurfaceCreateInfoMVK* pCreateInfo, VkAllocationCallbacks* pAllocator, VkSurfaceKHR* pSurface)
			=> vkCreateIOSSurfaceMVK_ptr(instance, pCreateInfo, pAllocator, pSurface);

		private static delegate* unmanaged[Cdecl]<VkInstance, VkMacOSSurfaceCreateInfoMVK*, VkAllocationCallbacks*, VkSurfaceKHR*, VkResult> vkCreateMacOSSurfaceMVK_ptr;
		public static VkResult vkCreateMacOSSurfaceMVK(VkInstance instance, VkMacOSSurfaceCreateInfoMVK* pCreateInfo, VkAllocationCallbacks* pAllocator, VkSurfaceKHR* pSurface)
			=> vkCreateMacOSSurfaceMVK_ptr(instance, pCreateInfo, pAllocator, pSurface);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDebugUtilsObjectNameInfoEXT*, VkResult> vkSetDebugUtilsObjectNameEXT_ptr;
		public static VkResult vkSetDebugUtilsObjectNameEXT(VkDevice device, VkDebugUtilsObjectNameInfoEXT* pNameInfo)
			=> vkSetDebugUtilsObjectNameEXT_ptr(device, pNameInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDebugUtilsObjectTagInfoEXT*, VkResult> vkSetDebugUtilsObjectTagEXT_ptr;
		public static VkResult vkSetDebugUtilsObjectTagEXT(VkDevice device, VkDebugUtilsObjectTagInfoEXT* pTagInfo)
			=> vkSetDebugUtilsObjectTagEXT_ptr(device, pTagInfo);

		private static delegate* unmanaged[Cdecl]<VkQueue, VkDebugUtilsLabelEXT*, void> vkQueueBeginDebugUtilsLabelEXT_ptr;
		public static void vkQueueBeginDebugUtilsLabelEXT(VkQueue queue, VkDebugUtilsLabelEXT* pLabelInfo)
			=> vkQueueBeginDebugUtilsLabelEXT_ptr(queue, pLabelInfo);

		private static delegate* unmanaged[Cdecl]<VkQueue, void> vkQueueEndDebugUtilsLabelEXT_ptr;
		public static void vkQueueEndDebugUtilsLabelEXT(VkQueue queue)
			=> vkQueueEndDebugUtilsLabelEXT_ptr(queue);

		private static delegate* unmanaged[Cdecl]<VkQueue, VkDebugUtilsLabelEXT*, void> vkQueueInsertDebugUtilsLabelEXT_ptr;
		public static void vkQueueInsertDebugUtilsLabelEXT(VkQueue queue, VkDebugUtilsLabelEXT* pLabelInfo)
			=> vkQueueInsertDebugUtilsLabelEXT_ptr(queue, pLabelInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDebugUtilsLabelEXT*, void> vkCmdBeginDebugUtilsLabelEXT_ptr;
		public static void vkCmdBeginDebugUtilsLabelEXT(VkCommandBuffer commandBuffer, VkDebugUtilsLabelEXT* pLabelInfo)
			=> vkCmdBeginDebugUtilsLabelEXT_ptr(commandBuffer, pLabelInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, void> vkCmdEndDebugUtilsLabelEXT_ptr;
		public static void vkCmdEndDebugUtilsLabelEXT(VkCommandBuffer commandBuffer)
			=> vkCmdEndDebugUtilsLabelEXT_ptr(commandBuffer);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDebugUtilsLabelEXT*, void> vkCmdInsertDebugUtilsLabelEXT_ptr;
		public static void vkCmdInsertDebugUtilsLabelEXT(VkCommandBuffer commandBuffer, VkDebugUtilsLabelEXT* pLabelInfo)
			=> vkCmdInsertDebugUtilsLabelEXT_ptr(commandBuffer, pLabelInfo);

		private static delegate* unmanaged[Cdecl]<VkInstance, VkDebugUtilsMessengerCreateInfoEXT*, VkAllocationCallbacks*, VkDebugUtilsMessengerEXT*, VkResult> vkCreateDebugUtilsMessengerEXT_ptr;
		public static VkResult vkCreateDebugUtilsMessengerEXT(VkInstance instance, VkDebugUtilsMessengerCreateInfoEXT* pCreateInfo, VkAllocationCallbacks* pAllocator, VkDebugUtilsMessengerEXT* pMessenger)
			=> vkCreateDebugUtilsMessengerEXT_ptr(instance, pCreateInfo, pAllocator, pMessenger);

		private static delegate* unmanaged[Cdecl]<VkInstance, VkDebugUtilsMessengerEXT, VkAllocationCallbacks*, void> vkDestroyDebugUtilsMessengerEXT_ptr;
		public static void vkDestroyDebugUtilsMessengerEXT(VkInstance instance, VkDebugUtilsMessengerEXT messenger, VkAllocationCallbacks* pAllocator)
			=> vkDestroyDebugUtilsMessengerEXT_ptr(instance, messenger, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkInstance, VkDebugUtilsMessageSeverityFlagsEXT, VkDebugUtilsMessageTypeFlagsEXT, VkDebugUtilsMessengerCallbackDataEXT*, void> vkSubmitDebugUtilsMessageEXT_ptr;
		public static void vkSubmitDebugUtilsMessageEXT(VkInstance instance, VkDebugUtilsMessageSeverityFlagsEXT messageSeverity, VkDebugUtilsMessageTypeFlagsEXT messageTypes, VkDebugUtilsMessengerCallbackDataEXT* pCallbackData)
			=> vkSubmitDebugUtilsMessageEXT_ptr(instance, messageSeverity, messageTypes, pCallbackData);

		private static delegate* unmanaged[Cdecl]<VkDevice, IntPtr, VkAndroidHardwareBufferPropertiesANDROID*, VkResult> vkGetAndroidHardwareBufferPropertiesANDROID_ptr;
		public static VkResult vkGetAndroidHardwareBufferPropertiesANDROID(VkDevice device, IntPtr buffer, VkAndroidHardwareBufferPropertiesANDROID* pProperties)
			=> vkGetAndroidHardwareBufferPropertiesANDROID_ptr(device, buffer, pProperties);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkMemoryGetAndroidHardwareBufferInfoANDROID*, IntPtr, VkResult> vkGetMemoryAndroidHardwareBufferANDROID_ptr;
		public static VkResult vkGetMemoryAndroidHardwareBufferANDROID(VkDevice device, VkMemoryGetAndroidHardwareBufferInfoANDROID* pInfo, IntPtr pBuffer)
			=> vkGetMemoryAndroidHardwareBufferANDROID_ptr(device, pInfo, pBuffer);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkGpaSessionCreateInfoAMD*, VkAllocationCallbacks*, VkGpaSessionAMD*, VkResult> vkCreateGpaSessionAMD_ptr;
		public static VkResult vkCreateGpaSessionAMD(VkDevice device, VkGpaSessionCreateInfoAMD* pCreateInfo, VkAllocationCallbacks* pAllocator, VkGpaSessionAMD* pGpaSession)
			=> vkCreateGpaSessionAMD_ptr(device, pCreateInfo, pAllocator, pGpaSession);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkGpaSessionAMD, VkAllocationCallbacks*, void> vkDestroyGpaSessionAMD_ptr;
		public static void vkDestroyGpaSessionAMD(VkDevice device, VkGpaSessionAMD gpaSession, VkAllocationCallbacks* pAllocator)
			=> vkDestroyGpaSessionAMD_ptr(device, gpaSession, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkGpaDeviceClockModeInfoAMD*, VkResult> vkSetGpaDeviceClockModeAMD_ptr;
		public static VkResult vkSetGpaDeviceClockModeAMD(VkDevice device, VkGpaDeviceClockModeInfoAMD* pInfo)
			=> vkSetGpaDeviceClockModeAMD_ptr(device, pInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkGpaDeviceGetClockInfoAMD*, VkResult> vkGetGpaDeviceClockInfoAMD_ptr;
		public static VkResult vkGetGpaDeviceClockInfoAMD(VkDevice device, VkGpaDeviceGetClockInfoAMD* pInfo)
			=> vkGetGpaDeviceClockInfoAMD_ptr(device, pInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkGpaSessionAMD, VkResult> vkCmdBeginGpaSessionAMD_ptr;
		public static VkResult vkCmdBeginGpaSessionAMD(VkCommandBuffer commandBuffer, VkGpaSessionAMD gpaSession)
			=> vkCmdBeginGpaSessionAMD_ptr(commandBuffer, gpaSession);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkGpaSessionAMD, VkResult> vkCmdEndGpaSessionAMD_ptr;
		public static VkResult vkCmdEndGpaSessionAMD(VkCommandBuffer commandBuffer, VkGpaSessionAMD gpaSession)
			=> vkCmdEndGpaSessionAMD_ptr(commandBuffer, gpaSession);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkGpaSessionAMD, VkGpaSampleBeginInfoAMD*, uint*, VkResult> vkCmdBeginGpaSampleAMD_ptr;
		public static VkResult vkCmdBeginGpaSampleAMD(VkCommandBuffer commandBuffer, VkGpaSessionAMD gpaSession, VkGpaSampleBeginInfoAMD* pGpaSampleBeginInfo, uint* pSampleID)
			=> vkCmdBeginGpaSampleAMD_ptr(commandBuffer, gpaSession, pGpaSampleBeginInfo, pSampleID);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkGpaSessionAMD, uint, void> vkCmdEndGpaSampleAMD_ptr;
		public static void vkCmdEndGpaSampleAMD(VkCommandBuffer commandBuffer, VkGpaSessionAMD gpaSession, uint sampleID)
			=> vkCmdEndGpaSampleAMD_ptr(commandBuffer, gpaSession, sampleID);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkGpaSessionAMD, VkResult> vkGetGpaSessionStatusAMD_ptr;
		public static VkResult vkGetGpaSessionStatusAMD(VkDevice device, VkGpaSessionAMD gpaSession)
			=> vkGetGpaSessionStatusAMD_ptr(device, gpaSession);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkGpaSessionAMD, uint, UIntPtr*, void*, VkResult> vkGetGpaSessionResultsAMD_ptr;
		public static VkResult vkGetGpaSessionResultsAMD(VkDevice device, VkGpaSessionAMD gpaSession, uint sampleID, UIntPtr* pSizeInBytes, void* pData)
			=> vkGetGpaSessionResultsAMD_ptr(device, gpaSession, sampleID, pSizeInBytes, pData);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkGpaSessionAMD, VkResult> vkResetGpaSessionAMD_ptr;
		public static VkResult vkResetGpaSessionAMD(VkDevice device, VkGpaSessionAMD gpaSession)
			=> vkResetGpaSessionAMD_ptr(device, gpaSession);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkGpaSessionAMD, void> vkCmdCopyGpaSessionResultsAMD_ptr;
		public static void vkCmdCopyGpaSessionResultsAMD(VkCommandBuffer commandBuffer, VkGpaSessionAMD gpaSession)
			=> vkCmdCopyGpaSessionResultsAMD_ptr(commandBuffer, gpaSession);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkPipelineCache, uint, VkExecutionGraphPipelineCreateInfoAMDX*, VkAllocationCallbacks*, VkPipeline*, VkResult> vkCreateExecutionGraphPipelinesAMDX_ptr;
		public static VkResult vkCreateExecutionGraphPipelinesAMDX(VkDevice device, VkPipelineCache pipelineCache, uint createInfoCount, VkExecutionGraphPipelineCreateInfoAMDX* pCreateInfos, VkAllocationCallbacks* pAllocator, VkPipeline* pPipelines)
			=> vkCreateExecutionGraphPipelinesAMDX_ptr(device, pipelineCache, createInfoCount, pCreateInfos, pAllocator, pPipelines);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkPipeline, VkExecutionGraphPipelineScratchSizeAMDX*, VkResult> vkGetExecutionGraphPipelineScratchSizeAMDX_ptr;
		public static VkResult vkGetExecutionGraphPipelineScratchSizeAMDX(VkDevice device, VkPipeline executionGraph, VkExecutionGraphPipelineScratchSizeAMDX* pSizeInfo)
			=> vkGetExecutionGraphPipelineScratchSizeAMDX_ptr(device, executionGraph, pSizeInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkPipeline, VkPipelineShaderStageNodeCreateInfoAMDX*, uint*, VkResult> vkGetExecutionGraphPipelineNodeIndexAMDX_ptr;
		public static VkResult vkGetExecutionGraphPipelineNodeIndexAMDX(VkDevice device, VkPipeline executionGraph, VkPipelineShaderStageNodeCreateInfoAMDX* pNodeInfo, uint* pNodeIndex)
			=> vkGetExecutionGraphPipelineNodeIndexAMDX_ptr(device, executionGraph, pNodeInfo, pNodeIndex);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPipeline, ulong, ulong, void> vkCmdInitializeGraphScratchMemoryAMDX_ptr;
		public static void vkCmdInitializeGraphScratchMemoryAMDX(VkCommandBuffer commandBuffer, VkPipeline executionGraph, ulong scratch, ulong scratchSize)
			=> vkCmdInitializeGraphScratchMemoryAMDX_ptr(commandBuffer, executionGraph, scratch, scratchSize);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, ulong, ulong, VkDispatchGraphCountInfoAMDX*, void> vkCmdDispatchGraphAMDX_ptr;
		public static void vkCmdDispatchGraphAMDX(VkCommandBuffer commandBuffer, ulong scratch, ulong scratchSize, VkDispatchGraphCountInfoAMDX* pCountInfo)
			=> vkCmdDispatchGraphAMDX_ptr(commandBuffer, scratch, scratchSize, pCountInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, ulong, ulong, VkDispatchGraphCountInfoAMDX*, void> vkCmdDispatchGraphIndirectAMDX_ptr;
		public static void vkCmdDispatchGraphIndirectAMDX(VkCommandBuffer commandBuffer, ulong scratch, ulong scratchSize, VkDispatchGraphCountInfoAMDX* pCountInfo)
			=> vkCmdDispatchGraphIndirectAMDX_ptr(commandBuffer, scratch, scratchSize, pCountInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, ulong, ulong, ulong, void> vkCmdDispatchGraphIndirectCountAMDX_ptr;
		public static void vkCmdDispatchGraphIndirectCountAMDX(VkCommandBuffer commandBuffer, ulong scratch, ulong scratchSize, ulong countInfo)
			=> vkCmdDispatchGraphIndirectCountAMDX_ptr(commandBuffer, scratch, scratchSize, countInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, uint, VkSamplerCreateInfo*, VkHostAddressRangeEXT*, VkResult> vkWriteSamplerDescriptorsEXT_ptr;
		public static VkResult vkWriteSamplerDescriptorsEXT(VkDevice device, uint samplerCount, VkSamplerCreateInfo* pSamplers, VkHostAddressRangeEXT* pDescriptors)
			=> vkWriteSamplerDescriptorsEXT_ptr(device, samplerCount, pSamplers, pDescriptors);

		private static delegate* unmanaged[Cdecl]<VkDevice, uint, VkResourceDescriptorInfoEXT*, VkHostAddressRangeEXT*, VkResult> vkWriteResourceDescriptorsEXT_ptr;
		public static VkResult vkWriteResourceDescriptorsEXT(VkDevice device, uint resourceCount, VkResourceDescriptorInfoEXT* pResources, VkHostAddressRangeEXT* pDescriptors)
			=> vkWriteResourceDescriptorsEXT_ptr(device, resourceCount, pResources, pDescriptors);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBindHeapInfoEXT*, void> vkCmdBindSamplerHeapEXT_ptr;
		public static void vkCmdBindSamplerHeapEXT(VkCommandBuffer commandBuffer, VkBindHeapInfoEXT* pBindInfo)
			=> vkCmdBindSamplerHeapEXT_ptr(commandBuffer, pBindInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBindHeapInfoEXT*, void> vkCmdBindResourceHeapEXT_ptr;
		public static void vkCmdBindResourceHeapEXT(VkCommandBuffer commandBuffer, VkBindHeapInfoEXT* pBindInfo)
			=> vkCmdBindResourceHeapEXT_ptr(commandBuffer, pBindInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPushDataInfoEXT*, void> vkCmdPushDataEXT_ptr;
		public static void vkCmdPushDataEXT(VkCommandBuffer commandBuffer, VkPushDataInfoEXT* pPushDataInfo)
			=> vkCmdPushDataEXT_ptr(commandBuffer, pPushDataInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, uint, VkImage*, VkHostAddressRangeEXT*, VkResult> vkGetImageOpaqueCaptureDataEXT_ptr;
		public static VkResult vkGetImageOpaqueCaptureDataEXT(VkDevice device, uint imageCount, VkImage* pImages, VkHostAddressRangeEXT* pDatas)
			=> vkGetImageOpaqueCaptureDataEXT_ptr(device, imageCount, pImages, pDatas);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkDescriptorType, ulong> vkGetPhysicalDeviceDescriptorSizeEXT_ptr;
		public static ulong vkGetPhysicalDeviceDescriptorSizeEXT(VkPhysicalDevice physicalDevice, VkDescriptorType descriptorType)
			=> vkGetPhysicalDeviceDescriptorSizeEXT_ptr(physicalDevice, descriptorType);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkSamplerCustomBorderColorCreateInfoEXT*, VkBool32, uint*, VkResult> vkRegisterCustomBorderColorEXT_ptr;
		public static VkResult vkRegisterCustomBorderColorEXT(VkDevice device, VkSamplerCustomBorderColorCreateInfoEXT* pBorderColor, VkBool32 requestIndex, uint* pIndex)
			=> vkRegisterCustomBorderColorEXT_ptr(device, pBorderColor, requestIndex, pIndex);

		private static delegate* unmanaged[Cdecl]<VkDevice, uint, void> vkUnregisterCustomBorderColorEXT_ptr;
		public static void vkUnregisterCustomBorderColorEXT(VkDevice device, uint index)
			=> vkUnregisterCustomBorderColorEXT_ptr(device, index);

		private static delegate* unmanaged[Cdecl]<VkDevice, uint, VkTensorARM*, VkHostAddressRangeEXT*, VkResult> vkGetTensorOpaqueCaptureDataARM_ptr;
		public static VkResult vkGetTensorOpaqueCaptureDataARM(VkDevice device, uint tensorCount, VkTensorARM* pTensors, VkHostAddressRangeEXT* pDatas)
			=> vkGetTensorOpaqueCaptureDataARM_ptr(device, tensorCount, pTensors, pDatas);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkSampleLocationsInfoEXT*, void> vkCmdSetSampleLocationsEXT_ptr;
		public static void vkCmdSetSampleLocationsEXT(VkCommandBuffer commandBuffer, VkSampleLocationsInfoEXT* pSampleLocationsInfo)
			=> vkCmdSetSampleLocationsEXT_ptr(commandBuffer, pSampleLocationsInfo);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkSampleCountFlags, VkMultisamplePropertiesEXT*, void> vkGetPhysicalDeviceMultisamplePropertiesEXT_ptr;
		public static void vkGetPhysicalDeviceMultisamplePropertiesEXT(VkPhysicalDevice physicalDevice, VkSampleCountFlags samples, VkMultisamplePropertiesEXT* pMultisampleProperties)
			=> vkGetPhysicalDeviceMultisamplePropertiesEXT_ptr(physicalDevice, samples, pMultisampleProperties);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkAccelerationStructureCreateInfoKHR*, VkAllocationCallbacks*, VkAccelerationStructureKHR*, VkResult> vkCreateAccelerationStructureKHR_ptr;
		public static VkResult vkCreateAccelerationStructureKHR(VkDevice device, VkAccelerationStructureCreateInfoKHR* pCreateInfo, VkAllocationCallbacks* pAllocator, VkAccelerationStructureKHR* pAccelerationStructure)
			=> vkCreateAccelerationStructureKHR_ptr(device, pCreateInfo, pAllocator, pAccelerationStructure);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkAccelerationStructureKHR, VkAllocationCallbacks*, void> vkDestroyAccelerationStructureKHR_ptr;
		public static void vkDestroyAccelerationStructureKHR(VkDevice device, VkAccelerationStructureKHR accelerationStructure, VkAllocationCallbacks* pAllocator)
			=> vkDestroyAccelerationStructureKHR_ptr(device, accelerationStructure, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkAccelerationStructureBuildGeometryInfoKHR*, VkAccelerationStructureBuildRangeInfoKHR**, void> vkCmdBuildAccelerationStructuresKHR_ptr;
		public static void vkCmdBuildAccelerationStructuresKHR(VkCommandBuffer commandBuffer, uint infoCount, VkAccelerationStructureBuildGeometryInfoKHR* pInfos, VkAccelerationStructureBuildRangeInfoKHR** ppBuildRangeInfos)
			=> vkCmdBuildAccelerationStructuresKHR_ptr(commandBuffer, infoCount, pInfos, ppBuildRangeInfos);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkAccelerationStructureBuildGeometryInfoKHR*, ulong*, uint*, uint**, void> vkCmdBuildAccelerationStructuresIndirectKHR_ptr;
		public static void vkCmdBuildAccelerationStructuresIndirectKHR(VkCommandBuffer commandBuffer, uint infoCount, VkAccelerationStructureBuildGeometryInfoKHR* pInfos, ulong* pIndirectDeviceAddresses, uint* pIndirectStrides, uint** ppMaxPrimitiveCounts)
			=> vkCmdBuildAccelerationStructuresIndirectKHR_ptr(commandBuffer, infoCount, pInfos, pIndirectDeviceAddresses, pIndirectStrides, ppMaxPrimitiveCounts);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDeferredOperationKHR, uint, VkAccelerationStructureBuildGeometryInfoKHR*, VkAccelerationStructureBuildRangeInfoKHR**, VkResult> vkBuildAccelerationStructuresKHR_ptr;
		public static VkResult vkBuildAccelerationStructuresKHR(VkDevice device, VkDeferredOperationKHR deferredOperation, uint infoCount, VkAccelerationStructureBuildGeometryInfoKHR* pInfos, VkAccelerationStructureBuildRangeInfoKHR** ppBuildRangeInfos)
			=> vkBuildAccelerationStructuresKHR_ptr(device, deferredOperation, infoCount, pInfos, ppBuildRangeInfos);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDeferredOperationKHR, VkCopyAccelerationStructureInfoKHR*, VkResult> vkCopyAccelerationStructureKHR_ptr;
		public static VkResult vkCopyAccelerationStructureKHR(VkDevice device, VkDeferredOperationKHR deferredOperation, VkCopyAccelerationStructureInfoKHR* pInfo)
			=> vkCopyAccelerationStructureKHR_ptr(device, deferredOperation, pInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDeferredOperationKHR, VkCopyAccelerationStructureToMemoryInfoKHR*, VkResult> vkCopyAccelerationStructureToMemoryKHR_ptr;
		public static VkResult vkCopyAccelerationStructureToMemoryKHR(VkDevice device, VkDeferredOperationKHR deferredOperation, VkCopyAccelerationStructureToMemoryInfoKHR* pInfo)
			=> vkCopyAccelerationStructureToMemoryKHR_ptr(device, deferredOperation, pInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDeferredOperationKHR, VkCopyMemoryToAccelerationStructureInfoKHR*, VkResult> vkCopyMemoryToAccelerationStructureKHR_ptr;
		public static VkResult vkCopyMemoryToAccelerationStructureKHR(VkDevice device, VkDeferredOperationKHR deferredOperation, VkCopyMemoryToAccelerationStructureInfoKHR* pInfo)
			=> vkCopyMemoryToAccelerationStructureKHR_ptr(device, deferredOperation, pInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, uint, VkAccelerationStructureKHR*, VkQueryType, UIntPtr, void*, UIntPtr, VkResult> vkWriteAccelerationStructuresPropertiesKHR_ptr;
		public static VkResult vkWriteAccelerationStructuresPropertiesKHR(VkDevice device, uint accelerationStructureCount, VkAccelerationStructureKHR* pAccelerationStructures, VkQueryType queryType, UIntPtr dataSize, void* pData, UIntPtr stride)
			=> vkWriteAccelerationStructuresPropertiesKHR_ptr(device, accelerationStructureCount, pAccelerationStructures, queryType, dataSize, pData, stride);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCopyAccelerationStructureInfoKHR*, void> vkCmdCopyAccelerationStructureKHR_ptr;
		public static void vkCmdCopyAccelerationStructureKHR(VkCommandBuffer commandBuffer, VkCopyAccelerationStructureInfoKHR* pInfo)
			=> vkCmdCopyAccelerationStructureKHR_ptr(commandBuffer, pInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCopyAccelerationStructureToMemoryInfoKHR*, void> vkCmdCopyAccelerationStructureToMemoryKHR_ptr;
		public static void vkCmdCopyAccelerationStructureToMemoryKHR(VkCommandBuffer commandBuffer, VkCopyAccelerationStructureToMemoryInfoKHR* pInfo)
			=> vkCmdCopyAccelerationStructureToMemoryKHR_ptr(commandBuffer, pInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCopyMemoryToAccelerationStructureInfoKHR*, void> vkCmdCopyMemoryToAccelerationStructureKHR_ptr;
		public static void vkCmdCopyMemoryToAccelerationStructureKHR(VkCommandBuffer commandBuffer, VkCopyMemoryToAccelerationStructureInfoKHR* pInfo)
			=> vkCmdCopyMemoryToAccelerationStructureKHR_ptr(commandBuffer, pInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkAccelerationStructureDeviceAddressInfoKHR*, ulong> vkGetAccelerationStructureDeviceAddressKHR_ptr;
		public static ulong vkGetAccelerationStructureDeviceAddressKHR(VkDevice device, VkAccelerationStructureDeviceAddressInfoKHR* pInfo)
			=> vkGetAccelerationStructureDeviceAddressKHR_ptr(device, pInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkAccelerationStructureKHR*, VkQueryType, VkQueryPool, uint, void> vkCmdWriteAccelerationStructuresPropertiesKHR_ptr;
		public static void vkCmdWriteAccelerationStructuresPropertiesKHR(VkCommandBuffer commandBuffer, uint accelerationStructureCount, VkAccelerationStructureKHR* pAccelerationStructures, VkQueryType queryType, VkQueryPool queryPool, uint firstQuery)
			=> vkCmdWriteAccelerationStructuresPropertiesKHR_ptr(commandBuffer, accelerationStructureCount, pAccelerationStructures, queryType, queryPool, firstQuery);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkAccelerationStructureVersionInfoKHR*, VkAccelerationStructureCompatibilityKHR*, void> vkGetDeviceAccelerationStructureCompatibilityKHR_ptr;
		public static void vkGetDeviceAccelerationStructureCompatibilityKHR(VkDevice device, VkAccelerationStructureVersionInfoKHR* pVersionInfo, VkAccelerationStructureCompatibilityKHR* pCompatibility)
			=> vkGetDeviceAccelerationStructureCompatibilityKHR_ptr(device, pVersionInfo, pCompatibility);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkAccelerationStructureBuildTypeKHR, VkAccelerationStructureBuildGeometryInfoKHR*, uint*, VkAccelerationStructureBuildSizesInfoKHR*, void> vkGetAccelerationStructureBuildSizesKHR_ptr;
		public static void vkGetAccelerationStructureBuildSizesKHR(VkDevice device, VkAccelerationStructureBuildTypeKHR buildType, VkAccelerationStructureBuildGeometryInfoKHR* pBuildInfo, uint* pMaxPrimitiveCounts, VkAccelerationStructureBuildSizesInfoKHR* pSizeInfo)
			=> vkGetAccelerationStructureBuildSizesKHR_ptr(device, buildType, pBuildInfo, pMaxPrimitiveCounts, pSizeInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkStridedDeviceAddressRegionKHR*, VkStridedDeviceAddressRegionKHR*, VkStridedDeviceAddressRegionKHR*, VkStridedDeviceAddressRegionKHR*, uint, uint, uint, void> vkCmdTraceRaysKHR_ptr;
		public static void vkCmdTraceRaysKHR(VkCommandBuffer commandBuffer, VkStridedDeviceAddressRegionKHR* pRaygenShaderBindingTable, VkStridedDeviceAddressRegionKHR* pMissShaderBindingTable, VkStridedDeviceAddressRegionKHR* pHitShaderBindingTable, VkStridedDeviceAddressRegionKHR* pCallableShaderBindingTable, uint width, uint height, uint depth)
			=> vkCmdTraceRaysKHR_ptr(commandBuffer, pRaygenShaderBindingTable, pMissShaderBindingTable, pHitShaderBindingTable, pCallableShaderBindingTable, width, height, depth);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDeferredOperationKHR, VkPipelineCache, uint, VkRayTracingPipelineCreateInfoKHR*, VkAllocationCallbacks*, VkPipeline*, VkResult> vkCreateRayTracingPipelinesKHR_ptr;
		public static VkResult vkCreateRayTracingPipelinesKHR(VkDevice device, VkDeferredOperationKHR deferredOperation, VkPipelineCache pipelineCache, uint createInfoCount, VkRayTracingPipelineCreateInfoKHR* pCreateInfos, VkAllocationCallbacks* pAllocator, VkPipeline* pPipelines)
			=> vkCreateRayTracingPipelinesKHR_ptr(device, deferredOperation, pipelineCache, createInfoCount, pCreateInfos, pAllocator, pPipelines);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkPipeline, uint, uint, UIntPtr, void*, VkResult> vkGetRayTracingShaderGroupHandlesKHR_ptr;
		public static VkResult vkGetRayTracingShaderGroupHandlesKHR(VkDevice device, VkPipeline pipeline, uint firstGroup, uint groupCount, UIntPtr dataSize, void* pData)
			=> vkGetRayTracingShaderGroupHandlesKHR_ptr(device, pipeline, firstGroup, groupCount, dataSize, pData);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkPipeline, uint, uint, UIntPtr, void*, VkResult> vkGetRayTracingCaptureReplayShaderGroupHandlesKHR_ptr;
		public static VkResult vkGetRayTracingCaptureReplayShaderGroupHandlesKHR(VkDevice device, VkPipeline pipeline, uint firstGroup, uint groupCount, UIntPtr dataSize, void* pData)
			=> vkGetRayTracingCaptureReplayShaderGroupHandlesKHR_ptr(device, pipeline, firstGroup, groupCount, dataSize, pData);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkStridedDeviceAddressRegionKHR*, VkStridedDeviceAddressRegionKHR*, VkStridedDeviceAddressRegionKHR*, VkStridedDeviceAddressRegionKHR*, ulong, void> vkCmdTraceRaysIndirectKHR_ptr;
		public static void vkCmdTraceRaysIndirectKHR(VkCommandBuffer commandBuffer, VkStridedDeviceAddressRegionKHR* pRaygenShaderBindingTable, VkStridedDeviceAddressRegionKHR* pMissShaderBindingTable, VkStridedDeviceAddressRegionKHR* pHitShaderBindingTable, VkStridedDeviceAddressRegionKHR* pCallableShaderBindingTable, ulong indirectDeviceAddress)
			=> vkCmdTraceRaysIndirectKHR_ptr(commandBuffer, pRaygenShaderBindingTable, pMissShaderBindingTable, pHitShaderBindingTable, pCallableShaderBindingTable, indirectDeviceAddress);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkPipeline, uint, VkShaderGroupShaderKHR, ulong> vkGetRayTracingShaderGroupStackSizeKHR_ptr;
		public static ulong vkGetRayTracingShaderGroupStackSizeKHR(VkDevice device, VkPipeline pipeline, uint group, VkShaderGroupShaderKHR groupShader)
			=> vkGetRayTracingShaderGroupStackSizeKHR_ptr(device, pipeline, group, groupShader);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, void> vkCmdSetRayTracingPipelineStackSizeKHR_ptr;
		public static void vkCmdSetRayTracingPipelineStackSizeKHR(VkCommandBuffer commandBuffer, uint pipelineStackSize)
			=> vkCmdSetRayTracingPipelineStackSizeKHR_ptr(commandBuffer, pipelineStackSize);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkImage, VkImageDrmFormatModifierPropertiesEXT*, VkResult> vkGetImageDrmFormatModifierPropertiesEXT_ptr;
		public static VkResult vkGetImageDrmFormatModifierPropertiesEXT(VkDevice device, VkImage image, VkImageDrmFormatModifierPropertiesEXT* pProperties)
			=> vkGetImageDrmFormatModifierPropertiesEXT_ptr(device, image, pProperties);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkValidationCacheCreateInfoEXT*, VkAllocationCallbacks*, VkValidationCacheEXT*, VkResult> vkCreateValidationCacheEXT_ptr;
		public static VkResult vkCreateValidationCacheEXT(VkDevice device, VkValidationCacheCreateInfoEXT* pCreateInfo, VkAllocationCallbacks* pAllocator, VkValidationCacheEXT* pValidationCache)
			=> vkCreateValidationCacheEXT_ptr(device, pCreateInfo, pAllocator, pValidationCache);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkValidationCacheEXT, VkAllocationCallbacks*, void> vkDestroyValidationCacheEXT_ptr;
		public static void vkDestroyValidationCacheEXT(VkDevice device, VkValidationCacheEXT validationCache, VkAllocationCallbacks* pAllocator)
			=> vkDestroyValidationCacheEXT_ptr(device, validationCache, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkValidationCacheEXT, uint, VkValidationCacheEXT*, VkResult> vkMergeValidationCachesEXT_ptr;
		public static VkResult vkMergeValidationCachesEXT(VkDevice device, VkValidationCacheEXT dstCache, uint srcCacheCount, VkValidationCacheEXT* pSrcCaches)
			=> vkMergeValidationCachesEXT_ptr(device, dstCache, srcCacheCount, pSrcCaches);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkValidationCacheEXT, UIntPtr*, void*, VkResult> vkGetValidationCacheDataEXT_ptr;
		public static VkResult vkGetValidationCacheDataEXT(VkDevice device, VkValidationCacheEXT validationCache, UIntPtr* pDataSize, void* pData)
			=> vkGetValidationCacheDataEXT_ptr(device, validationCache, pDataSize, pData);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkImageView, VkImageLayout, void> vkCmdBindShadingRateImageNV_ptr;
		public static void vkCmdBindShadingRateImageNV(VkCommandBuffer commandBuffer, VkImageView imageView, VkImageLayout imageLayout)
			=> vkCmdBindShadingRateImageNV_ptr(commandBuffer, imageView, imageLayout);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkShadingRatePaletteNV*, void> vkCmdSetViewportShadingRatePaletteNV_ptr;
		public static void vkCmdSetViewportShadingRatePaletteNV(VkCommandBuffer commandBuffer, uint firstViewport, uint viewportCount, VkShadingRatePaletteNV* pShadingRatePalettes)
			=> vkCmdSetViewportShadingRatePaletteNV_ptr(commandBuffer, firstViewport, viewportCount, pShadingRatePalettes);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCoarseSampleOrderTypeNV, uint, VkCoarseSampleOrderCustomNV*, void> vkCmdSetCoarseSampleOrderNV_ptr;
		public static void vkCmdSetCoarseSampleOrderNV(VkCommandBuffer commandBuffer, VkCoarseSampleOrderTypeNV sampleOrderType, uint customSampleOrderCount, VkCoarseSampleOrderCustomNV* pCustomSampleOrders)
			=> vkCmdSetCoarseSampleOrderNV_ptr(commandBuffer, sampleOrderType, customSampleOrderCount, pCustomSampleOrders);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkAccelerationStructureCreateInfoNV*, VkAllocationCallbacks*, VkAccelerationStructureNV*, VkResult> vkCreateAccelerationStructureNV_ptr;
		public static VkResult vkCreateAccelerationStructureNV(VkDevice device, VkAccelerationStructureCreateInfoNV* pCreateInfo, VkAllocationCallbacks* pAllocator, VkAccelerationStructureNV* pAccelerationStructure)
			=> vkCreateAccelerationStructureNV_ptr(device, pCreateInfo, pAllocator, pAccelerationStructure);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkAccelerationStructureNV, VkAllocationCallbacks*, void> vkDestroyAccelerationStructureNV_ptr;
		public static void vkDestroyAccelerationStructureNV(VkDevice device, VkAccelerationStructureNV accelerationStructure, VkAllocationCallbacks* pAllocator)
			=> vkDestroyAccelerationStructureNV_ptr(device, accelerationStructure, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkAccelerationStructureMemoryRequirementsInfoNV*, VkMemoryRequirements2*, void> vkGetAccelerationStructureMemoryRequirementsNV_ptr;
		public static void vkGetAccelerationStructureMemoryRequirementsNV(VkDevice device, VkAccelerationStructureMemoryRequirementsInfoNV* pInfo, VkMemoryRequirements2* pMemoryRequirements)
			=> vkGetAccelerationStructureMemoryRequirementsNV_ptr(device, pInfo, pMemoryRequirements);

		private static delegate* unmanaged[Cdecl]<VkDevice, uint, VkBindAccelerationStructureMemoryInfoNV*, VkResult> vkBindAccelerationStructureMemoryNV_ptr;
		public static VkResult vkBindAccelerationStructureMemoryNV(VkDevice device, uint bindInfoCount, VkBindAccelerationStructureMemoryInfoNV* pBindInfos)
			=> vkBindAccelerationStructureMemoryNV_ptr(device, bindInfoCount, pBindInfos);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkAccelerationStructureInfoNV*, VkBuffer, ulong, VkBool32, VkAccelerationStructureNV, VkAccelerationStructureNV, VkBuffer, ulong, void> vkCmdBuildAccelerationStructureNV_ptr;
		public static void vkCmdBuildAccelerationStructureNV(VkCommandBuffer commandBuffer, VkAccelerationStructureInfoNV* pInfo, VkBuffer instanceData, ulong instanceOffset, VkBool32 update, VkAccelerationStructureNV dst, VkAccelerationStructureNV src, VkBuffer scratch, ulong scratchOffset)
			=> vkCmdBuildAccelerationStructureNV_ptr(commandBuffer, pInfo, instanceData, instanceOffset, update, dst, src, scratch, scratchOffset);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkAccelerationStructureNV, VkAccelerationStructureNV, VkCopyAccelerationStructureModeKHR, void> vkCmdCopyAccelerationStructureNV_ptr;
		public static void vkCmdCopyAccelerationStructureNV(VkCommandBuffer commandBuffer, VkAccelerationStructureNV dst, VkAccelerationStructureNV src, VkCopyAccelerationStructureModeKHR mode)
			=> vkCmdCopyAccelerationStructureNV_ptr(commandBuffer, dst, src, mode);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuffer, ulong, VkBuffer, ulong, ulong, VkBuffer, ulong, ulong, VkBuffer, ulong, ulong, uint, uint, uint, void> vkCmdTraceRaysNV_ptr;
		public static void vkCmdTraceRaysNV(VkCommandBuffer commandBuffer, VkBuffer raygenShaderBindingTableBuffer, ulong raygenShaderBindingOffset, VkBuffer missShaderBindingTableBuffer, ulong missShaderBindingOffset, ulong missShaderBindingStride, VkBuffer hitShaderBindingTableBuffer, ulong hitShaderBindingOffset, ulong hitShaderBindingStride, VkBuffer callableShaderBindingTableBuffer, ulong callableShaderBindingOffset, ulong callableShaderBindingStride, uint width, uint height, uint depth)
			=> vkCmdTraceRaysNV_ptr(commandBuffer, raygenShaderBindingTableBuffer, raygenShaderBindingOffset, missShaderBindingTableBuffer, missShaderBindingOffset, missShaderBindingStride, hitShaderBindingTableBuffer, hitShaderBindingOffset, hitShaderBindingStride, callableShaderBindingTableBuffer, callableShaderBindingOffset, callableShaderBindingStride, width, height, depth);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkPipelineCache, uint, VkRayTracingPipelineCreateInfoNV*, VkAllocationCallbacks*, VkPipeline*, VkResult> vkCreateRayTracingPipelinesNV_ptr;
		public static VkResult vkCreateRayTracingPipelinesNV(VkDevice device, VkPipelineCache pipelineCache, uint createInfoCount, VkRayTracingPipelineCreateInfoNV* pCreateInfos, VkAllocationCallbacks* pAllocator, VkPipeline* pPipelines)
			=> vkCreateRayTracingPipelinesNV_ptr(device, pipelineCache, createInfoCount, pCreateInfos, pAllocator, pPipelines);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkAccelerationStructureNV, UIntPtr, void*, VkResult> vkGetAccelerationStructureHandleNV_ptr;
		public static VkResult vkGetAccelerationStructureHandleNV(VkDevice device, VkAccelerationStructureNV accelerationStructure, UIntPtr dataSize, void* pData)
			=> vkGetAccelerationStructureHandleNV_ptr(device, accelerationStructure, dataSize, pData);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkAccelerationStructureNV*, VkQueryType, VkQueryPool, uint, void> vkCmdWriteAccelerationStructuresPropertiesNV_ptr;
		public static void vkCmdWriteAccelerationStructuresPropertiesNV(VkCommandBuffer commandBuffer, uint accelerationStructureCount, VkAccelerationStructureNV* pAccelerationStructures, VkQueryType queryType, VkQueryPool queryPool, uint firstQuery)
			=> vkCmdWriteAccelerationStructuresPropertiesNV_ptr(commandBuffer, accelerationStructureCount, pAccelerationStructures, queryType, queryPool, firstQuery);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkPipeline, uint, VkResult> vkCompileDeferredNV_ptr;
		public static VkResult vkCompileDeferredNV(VkDevice device, VkPipeline pipeline, uint shader)
			=> vkCompileDeferredNV_ptr(device, pipeline, shader);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkExternalMemoryHandleTypeFlags, void*, VkMemoryHostPointerPropertiesEXT*, VkResult> vkGetMemoryHostPointerPropertiesEXT_ptr;
		public static VkResult vkGetMemoryHostPointerPropertiesEXT(VkDevice device, VkExternalMemoryHandleTypeFlags handleType, void* pHostPointer, VkMemoryHostPointerPropertiesEXT* pMemoryHostPointerProperties)
			=> vkGetMemoryHostPointerPropertiesEXT_ptr(device, handleType, pHostPointer, pMemoryHostPointerProperties);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPipelineStageFlags, VkBuffer, ulong, uint, void> vkCmdWriteBufferMarkerAMD_ptr;
		public static void vkCmdWriteBufferMarkerAMD(VkCommandBuffer commandBuffer, VkPipelineStageFlags pipelineStage, VkBuffer dstBuffer, ulong dstOffset, uint marker)
			=> vkCmdWriteBufferMarkerAMD_ptr(commandBuffer, pipelineStage, dstBuffer, dstOffset, marker);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, ulong, VkBuffer, ulong, uint, void> vkCmdWriteBufferMarker2AMD_ptr;
		public static void vkCmdWriteBufferMarker2AMD(VkCommandBuffer commandBuffer, ulong stage, VkBuffer dstBuffer, ulong dstOffset, uint marker)
			=> vkCmdWriteBufferMarker2AMD_ptr(commandBuffer, stage, dstBuffer, dstOffset, marker);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint*, VkTimeDomainKHR*, VkResult> vkGetPhysicalDeviceCalibrateableTimeDomainsKHR_ptr;
		public static VkResult vkGetPhysicalDeviceCalibrateableTimeDomainsKHR(VkPhysicalDevice physicalDevice, uint* pTimeDomainCount, VkTimeDomainKHR* pTimeDomains)
			=> vkGetPhysicalDeviceCalibrateableTimeDomainsKHR_ptr(physicalDevice, pTimeDomainCount, pTimeDomains);

		private static delegate* unmanaged[Cdecl]<VkDevice, uint, VkCalibratedTimestampInfoKHR*, ulong*, ulong*, VkResult> vkGetCalibratedTimestampsKHR_ptr;
		public static VkResult vkGetCalibratedTimestampsKHR(VkDevice device, uint timestampCount, VkCalibratedTimestampInfoKHR* pTimestampInfos, ulong* pTimestamps, ulong* pMaxDeviation)
			=> vkGetCalibratedTimestampsKHR_ptr(device, timestampCount, pTimestampInfos, pTimestamps, pMaxDeviation);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, void> vkCmdDrawMeshTasksNV_ptr;
		public static void vkCmdDrawMeshTasksNV(VkCommandBuffer commandBuffer, uint taskCount, uint firstTask)
			=> vkCmdDrawMeshTasksNV_ptr(commandBuffer, taskCount, firstTask);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuffer, ulong, uint, uint, void> vkCmdDrawMeshTasksIndirectNV_ptr;
		public static void vkCmdDrawMeshTasksIndirectNV(VkCommandBuffer commandBuffer, VkBuffer buffer, ulong offset, uint drawCount, uint stride)
			=> vkCmdDrawMeshTasksIndirectNV_ptr(commandBuffer, buffer, offset, drawCount, stride);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuffer, ulong, VkBuffer, ulong, uint, uint, void> vkCmdDrawMeshTasksIndirectCountNV_ptr;
		public static void vkCmdDrawMeshTasksIndirectCountNV(VkCommandBuffer commandBuffer, VkBuffer buffer, ulong offset, VkBuffer countBuffer, ulong countBufferOffset, uint maxDrawCount, uint stride)
			=> vkCmdDrawMeshTasksIndirectCountNV_ptr(commandBuffer, buffer, offset, countBuffer, countBufferOffset, maxDrawCount, stride);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkBool32*, void> vkCmdSetExclusiveScissorEnableNV_ptr;
		public static void vkCmdSetExclusiveScissorEnableNV(VkCommandBuffer commandBuffer, uint firstExclusiveScissor, uint exclusiveScissorCount, VkBool32* pExclusiveScissorEnables)
			=> vkCmdSetExclusiveScissorEnableNV_ptr(commandBuffer, firstExclusiveScissor, exclusiveScissorCount, pExclusiveScissorEnables);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkRect2D*, void> vkCmdSetExclusiveScissorNV_ptr;
		public static void vkCmdSetExclusiveScissorNV(VkCommandBuffer commandBuffer, uint firstExclusiveScissor, uint exclusiveScissorCount, VkRect2D* pExclusiveScissors)
			=> vkCmdSetExclusiveScissorNV_ptr(commandBuffer, firstExclusiveScissor, exclusiveScissorCount, pExclusiveScissors);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, void*, void> vkCmdSetCheckpointNV_ptr;
		public static void vkCmdSetCheckpointNV(VkCommandBuffer commandBuffer, void* pCheckpointMarker)
			=> vkCmdSetCheckpointNV_ptr(commandBuffer, pCheckpointMarker);

		private static delegate* unmanaged[Cdecl]<VkQueue, uint*, VkCheckpointDataNV*, void> vkGetQueueCheckpointDataNV_ptr;
		public static void vkGetQueueCheckpointDataNV(VkQueue queue, uint* pCheckpointDataCount, VkCheckpointDataNV* pCheckpointData)
			=> vkGetQueueCheckpointDataNV_ptr(queue, pCheckpointDataCount, pCheckpointData);

		private static delegate* unmanaged[Cdecl]<VkQueue, uint*, VkCheckpointData2NV*, void> vkGetQueueCheckpointData2NV_ptr;
		public static void vkGetQueueCheckpointData2NV(VkQueue queue, uint* pCheckpointDataCount, VkCheckpointData2NV* pCheckpointData)
			=> vkGetQueueCheckpointData2NV_ptr(queue, pCheckpointDataCount, pCheckpointData);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkSwapchainKHR, uint, VkResult> vkSetSwapchainPresentTimingQueueSizeEXT_ptr;
		public static VkResult vkSetSwapchainPresentTimingQueueSizeEXT(VkDevice device, VkSwapchainKHR swapchain, uint size)
			=> vkSetSwapchainPresentTimingQueueSizeEXT_ptr(device, swapchain, size);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkSwapchainKHR, VkSwapchainTimingPropertiesEXT*, ulong*, VkResult> vkGetSwapchainTimingPropertiesEXT_ptr;
		public static VkResult vkGetSwapchainTimingPropertiesEXT(VkDevice device, VkSwapchainKHR swapchain, VkSwapchainTimingPropertiesEXT* pSwapchainTimingProperties, ulong* pSwapchainTimingPropertiesCounter)
			=> vkGetSwapchainTimingPropertiesEXT_ptr(device, swapchain, pSwapchainTimingProperties, pSwapchainTimingPropertiesCounter);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkSwapchainKHR, VkSwapchainTimeDomainPropertiesEXT*, ulong*, VkResult> vkGetSwapchainTimeDomainPropertiesEXT_ptr;
		public static VkResult vkGetSwapchainTimeDomainPropertiesEXT(VkDevice device, VkSwapchainKHR swapchain, VkSwapchainTimeDomainPropertiesEXT* pSwapchainTimeDomainProperties, ulong* pTimeDomainsCounter)
			=> vkGetSwapchainTimeDomainPropertiesEXT_ptr(device, swapchain, pSwapchainTimeDomainProperties, pTimeDomainsCounter);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkPastPresentationTimingInfoEXT*, VkPastPresentationTimingPropertiesEXT*, VkResult> vkGetPastPresentationTimingEXT_ptr;
		public static VkResult vkGetPastPresentationTimingEXT(VkDevice device, VkPastPresentationTimingInfoEXT* pPastPresentationTimingInfo, VkPastPresentationTimingPropertiesEXT* pPastPresentationTimingProperties)
			=> vkGetPastPresentationTimingEXT_ptr(device, pPastPresentationTimingInfo, pPastPresentationTimingProperties);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkInitializePerformanceApiInfoINTEL*, VkResult> vkInitializePerformanceApiINTEL_ptr;
		public static VkResult vkInitializePerformanceApiINTEL(VkDevice device, VkInitializePerformanceApiInfoINTEL* pInitializeInfo)
			=> vkInitializePerformanceApiINTEL_ptr(device, pInitializeInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, void> vkUninitializePerformanceApiINTEL_ptr;
		public static void vkUninitializePerformanceApiINTEL(VkDevice device)
			=> vkUninitializePerformanceApiINTEL_ptr(device);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPerformanceMarkerInfoINTEL*, VkResult> vkCmdSetPerformanceMarkerINTEL_ptr;
		public static VkResult vkCmdSetPerformanceMarkerINTEL(VkCommandBuffer commandBuffer, VkPerformanceMarkerInfoINTEL* pMarkerInfo)
			=> vkCmdSetPerformanceMarkerINTEL_ptr(commandBuffer, pMarkerInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPerformanceStreamMarkerInfoINTEL*, VkResult> vkCmdSetPerformanceStreamMarkerINTEL_ptr;
		public static VkResult vkCmdSetPerformanceStreamMarkerINTEL(VkCommandBuffer commandBuffer, VkPerformanceStreamMarkerInfoINTEL* pMarkerInfo)
			=> vkCmdSetPerformanceStreamMarkerINTEL_ptr(commandBuffer, pMarkerInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPerformanceOverrideInfoINTEL*, VkResult> vkCmdSetPerformanceOverrideINTEL_ptr;
		public static VkResult vkCmdSetPerformanceOverrideINTEL(VkCommandBuffer commandBuffer, VkPerformanceOverrideInfoINTEL* pOverrideInfo)
			=> vkCmdSetPerformanceOverrideINTEL_ptr(commandBuffer, pOverrideInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkPerformanceConfigurationAcquireInfoINTEL*, VkPerformanceConfigurationINTEL*, VkResult> vkAcquirePerformanceConfigurationINTEL_ptr;
		public static VkResult vkAcquirePerformanceConfigurationINTEL(VkDevice device, VkPerformanceConfigurationAcquireInfoINTEL* pAcquireInfo, VkPerformanceConfigurationINTEL* pConfiguration)
			=> vkAcquirePerformanceConfigurationINTEL_ptr(device, pAcquireInfo, pConfiguration);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkPerformanceConfigurationINTEL, VkResult> vkReleasePerformanceConfigurationINTEL_ptr;
		public static VkResult vkReleasePerformanceConfigurationINTEL(VkDevice device, VkPerformanceConfigurationINTEL configuration)
			=> vkReleasePerformanceConfigurationINTEL_ptr(device, configuration);

		private static delegate* unmanaged[Cdecl]<VkQueue, VkPerformanceConfigurationINTEL, VkResult> vkQueueSetPerformanceConfigurationINTEL_ptr;
		public static VkResult vkQueueSetPerformanceConfigurationINTEL(VkQueue queue, VkPerformanceConfigurationINTEL configuration)
			=> vkQueueSetPerformanceConfigurationINTEL_ptr(queue, configuration);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkPerformanceParameterTypeINTEL, VkPerformanceValueINTEL*, VkResult> vkGetPerformanceParameterINTEL_ptr;
		public static VkResult vkGetPerformanceParameterINTEL(VkDevice device, VkPerformanceParameterTypeINTEL parameter, VkPerformanceValueINTEL* pValue)
			=> vkGetPerformanceParameterINTEL_ptr(device, parameter, pValue);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkSwapchainKHR, VkBool32, void> vkSetLocalDimmingAMD_ptr;
		public static void vkSetLocalDimmingAMD(VkDevice device, VkSwapchainKHR swapChain, VkBool32 localDimmingEnable)
			=> vkSetLocalDimmingAMD_ptr(device, swapChain, localDimmingEnable);

		private static delegate* unmanaged[Cdecl]<VkInstance, VkImagePipeSurfaceCreateInfoFUCHSIA*, VkAllocationCallbacks*, VkSurfaceKHR*, VkResult> vkCreateImagePipeSurfaceFUCHSIA_ptr;
		public static VkResult vkCreateImagePipeSurfaceFUCHSIA(VkInstance instance, VkImagePipeSurfaceCreateInfoFUCHSIA* pCreateInfo, VkAllocationCallbacks* pAllocator, VkSurfaceKHR* pSurface)
			=> vkCreateImagePipeSurfaceFUCHSIA_ptr(instance, pCreateInfo, pAllocator, pSurface);

		private static delegate* unmanaged[Cdecl]<VkInstance, VkMetalSurfaceCreateInfoEXT*, VkAllocationCallbacks*, VkSurfaceKHR*, VkResult> vkCreateMetalSurfaceEXT_ptr;
		public static VkResult vkCreateMetalSurfaceEXT(VkInstance instance, VkMetalSurfaceCreateInfoEXT* pCreateInfo, VkAllocationCallbacks* pAllocator, VkSurfaceKHR* pSurface)
			=> vkCreateMetalSurfaceEXT_ptr(instance, pCreateInfo, pAllocator, pSurface);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint*, VkPhysicalDeviceFragmentShadingRateKHR*, VkResult> vkGetPhysicalDeviceFragmentShadingRatesKHR_ptr;
		public static VkResult vkGetPhysicalDeviceFragmentShadingRatesKHR(VkPhysicalDevice physicalDevice, uint* pFragmentShadingRateCount, VkPhysicalDeviceFragmentShadingRateKHR* pFragmentShadingRates)
			=> vkGetPhysicalDeviceFragmentShadingRatesKHR_ptr(physicalDevice, pFragmentShadingRateCount, pFragmentShadingRates);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkExtent2D*, VkFragmentShadingRateCombinerOpKHR*, void> vkCmdSetFragmentShadingRateKHR_ptr;
		public static void vkCmdSetFragmentShadingRateKHR(VkCommandBuffer commandBuffer, VkExtent2D* pFragmentSize, VkFragmentShadingRateCombinerOpKHR* combinerOps)
			=> vkCmdSetFragmentShadingRateKHR_ptr(commandBuffer, pFragmentSize, combinerOps);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkSwapchainKHR, ulong, ulong, VkResult> vkWaitForPresentKHR_ptr;
		public static VkResult vkWaitForPresentKHR(VkDevice device, VkSwapchainKHR swapchain, ulong presentId, ulong timeout)
			=> vkWaitForPresentKHR_ptr(device, swapchain, presentId, timeout);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint*, VkCooperativeMatrixPropertiesNV*, VkResult> vkGetPhysicalDeviceCooperativeMatrixPropertiesNV_ptr;
		public static VkResult vkGetPhysicalDeviceCooperativeMatrixPropertiesNV(VkPhysicalDevice physicalDevice, uint* pPropertyCount, VkCooperativeMatrixPropertiesNV* pProperties)
			=> vkGetPhysicalDeviceCooperativeMatrixPropertiesNV_ptr(physicalDevice, pPropertyCount, pProperties);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint*, VkFramebufferMixedSamplesCombinationNV*, VkResult> vkGetPhysicalDeviceSupportedFramebufferMixedSamplesCombinationsNV_ptr;
		public static VkResult vkGetPhysicalDeviceSupportedFramebufferMixedSamplesCombinationsNV(VkPhysicalDevice physicalDevice, uint* pCombinationCount, VkFramebufferMixedSamplesCombinationNV* pCombinations)
			=> vkGetPhysicalDeviceSupportedFramebufferMixedSamplesCombinationsNV_ptr(physicalDevice, pCombinationCount, pCombinations);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceSurfaceInfo2KHR*, uint*, VkPresentModeKHR*, VkResult> vkGetPhysicalDeviceSurfacePresentModes2EXT_ptr;
		public static VkResult vkGetPhysicalDeviceSurfacePresentModes2EXT(VkPhysicalDevice physicalDevice, VkPhysicalDeviceSurfaceInfo2KHR* pSurfaceInfo, uint* pPresentModeCount, VkPresentModeKHR* pPresentModes)
			=> vkGetPhysicalDeviceSurfacePresentModes2EXT_ptr(physicalDevice, pSurfaceInfo, pPresentModeCount, pPresentModes);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkSwapchainKHR, VkResult> vkAcquireFullScreenExclusiveModeEXT_ptr;
		public static VkResult vkAcquireFullScreenExclusiveModeEXT(VkDevice device, VkSwapchainKHR swapchain)
			=> vkAcquireFullScreenExclusiveModeEXT_ptr(device, swapchain);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkSwapchainKHR, VkResult> vkReleaseFullScreenExclusiveModeEXT_ptr;
		public static VkResult vkReleaseFullScreenExclusiveModeEXT(VkDevice device, VkSwapchainKHR swapchain)
			=> vkReleaseFullScreenExclusiveModeEXT_ptr(device, swapchain);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkPhysicalDeviceSurfaceInfo2KHR*, VkDeviceGroupPresentModeFlagsKHR*, VkResult> vkGetDeviceGroupSurfacePresentModes2EXT_ptr;
		public static VkResult vkGetDeviceGroupSurfacePresentModes2EXT(VkDevice device, VkPhysicalDeviceSurfaceInfo2KHR* pSurfaceInfo, VkDeviceGroupPresentModeFlagsKHR* pModes)
			=> vkGetDeviceGroupSurfacePresentModes2EXT_ptr(device, pSurfaceInfo, pModes);

		private static delegate* unmanaged[Cdecl]<VkInstance, VkHeadlessSurfaceCreateInfoEXT*, VkAllocationCallbacks*, VkSurfaceKHR*, VkResult> vkCreateHeadlessSurfaceEXT_ptr;
		public static VkResult vkCreateHeadlessSurfaceEXT(VkInstance instance, VkHeadlessSurfaceCreateInfoEXT* pCreateInfo, VkAllocationCallbacks* pAllocator, VkSurfaceKHR* pSurface)
			=> vkCreateHeadlessSurfaceEXT_ptr(instance, pCreateInfo, pAllocator, pSurface);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkAllocationCallbacks*, VkDeferredOperationKHR*, VkResult> vkCreateDeferredOperationKHR_ptr;
		public static VkResult vkCreateDeferredOperationKHR(VkDevice device, VkAllocationCallbacks* pAllocator, VkDeferredOperationKHR* pDeferredOperation)
			=> vkCreateDeferredOperationKHR_ptr(device, pAllocator, pDeferredOperation);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDeferredOperationKHR, VkAllocationCallbacks*, void> vkDestroyDeferredOperationKHR_ptr;
		public static void vkDestroyDeferredOperationKHR(VkDevice device, VkDeferredOperationKHR operation, VkAllocationCallbacks* pAllocator)
			=> vkDestroyDeferredOperationKHR_ptr(device, operation, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDeferredOperationKHR, uint> vkGetDeferredOperationMaxConcurrencyKHR_ptr;
		public static uint vkGetDeferredOperationMaxConcurrencyKHR(VkDevice device, VkDeferredOperationKHR operation)
			=> vkGetDeferredOperationMaxConcurrencyKHR_ptr(device, operation);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDeferredOperationKHR, VkResult> vkGetDeferredOperationResultKHR_ptr;
		public static VkResult vkGetDeferredOperationResultKHR(VkDevice device, VkDeferredOperationKHR operation)
			=> vkGetDeferredOperationResultKHR_ptr(device, operation);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDeferredOperationKHR, VkResult> vkDeferredOperationJoinKHR_ptr;
		public static VkResult vkDeferredOperationJoinKHR(VkDevice device, VkDeferredOperationKHR operation)
			=> vkDeferredOperationJoinKHR_ptr(device, operation);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkPipelineInfoKHR*, uint*, VkPipelineExecutablePropertiesKHR*, VkResult> vkGetPipelineExecutablePropertiesKHR_ptr;
		public static VkResult vkGetPipelineExecutablePropertiesKHR(VkDevice device, VkPipelineInfoKHR* pPipelineInfo, uint* pExecutableCount, VkPipelineExecutablePropertiesKHR* pProperties)
			=> vkGetPipelineExecutablePropertiesKHR_ptr(device, pPipelineInfo, pExecutableCount, pProperties);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkPipelineExecutableInfoKHR*, uint*, VkPipelineExecutableStatisticKHR*, VkResult> vkGetPipelineExecutableStatisticsKHR_ptr;
		public static VkResult vkGetPipelineExecutableStatisticsKHR(VkDevice device, VkPipelineExecutableInfoKHR* pExecutableInfo, uint* pStatisticCount, VkPipelineExecutableStatisticKHR* pStatistics)
			=> vkGetPipelineExecutableStatisticsKHR_ptr(device, pExecutableInfo, pStatisticCount, pStatistics);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkPipelineExecutableInfoKHR*, uint*, VkPipelineExecutableInternalRepresentationKHR*, VkResult> vkGetPipelineExecutableInternalRepresentationsKHR_ptr;
		public static VkResult vkGetPipelineExecutableInternalRepresentationsKHR(VkDevice device, VkPipelineExecutableInfoKHR* pExecutableInfo, uint* pInternalRepresentationCount, VkPipelineExecutableInternalRepresentationKHR* pInternalRepresentations)
			=> vkGetPipelineExecutableInternalRepresentationsKHR_ptr(device, pExecutableInfo, pInternalRepresentationCount, pInternalRepresentations);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkReleaseSwapchainImagesInfoKHR*, VkResult> vkReleaseSwapchainImagesKHR_ptr;
		public static VkResult vkReleaseSwapchainImagesKHR(VkDevice device, VkReleaseSwapchainImagesInfoKHR* pReleaseInfo)
			=> vkReleaseSwapchainImagesKHR_ptr(device, pReleaseInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkGeneratedCommandsMemoryRequirementsInfoNV*, VkMemoryRequirements2*, void> vkGetGeneratedCommandsMemoryRequirementsNV_ptr;
		public static void vkGetGeneratedCommandsMemoryRequirementsNV(VkDevice device, VkGeneratedCommandsMemoryRequirementsInfoNV* pInfo, VkMemoryRequirements2* pMemoryRequirements)
			=> vkGetGeneratedCommandsMemoryRequirementsNV_ptr(device, pInfo, pMemoryRequirements);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkGeneratedCommandsInfoNV*, void> vkCmdPreprocessGeneratedCommandsNV_ptr;
		public static void vkCmdPreprocessGeneratedCommandsNV(VkCommandBuffer commandBuffer, VkGeneratedCommandsInfoNV* pGeneratedCommandsInfo)
			=> vkCmdPreprocessGeneratedCommandsNV_ptr(commandBuffer, pGeneratedCommandsInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, VkGeneratedCommandsInfoNV*, void> vkCmdExecuteGeneratedCommandsNV_ptr;
		public static void vkCmdExecuteGeneratedCommandsNV(VkCommandBuffer commandBuffer, VkBool32 isPreprocessed, VkGeneratedCommandsInfoNV* pGeneratedCommandsInfo)
			=> vkCmdExecuteGeneratedCommandsNV_ptr(commandBuffer, isPreprocessed, pGeneratedCommandsInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPipelineBindPoint, VkPipeline, uint, void> vkCmdBindPipelineShaderGroupNV_ptr;
		public static void vkCmdBindPipelineShaderGroupNV(VkCommandBuffer commandBuffer, VkPipelineBindPoint pipelineBindPoint, VkPipeline pipeline, uint groupIndex)
			=> vkCmdBindPipelineShaderGroupNV_ptr(commandBuffer, pipelineBindPoint, pipeline, groupIndex);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkIndirectCommandsLayoutCreateInfoNV*, VkAllocationCallbacks*, VkIndirectCommandsLayoutNV*, VkResult> vkCreateIndirectCommandsLayoutNV_ptr;
		public static VkResult vkCreateIndirectCommandsLayoutNV(VkDevice device, VkIndirectCommandsLayoutCreateInfoNV* pCreateInfo, VkAllocationCallbacks* pAllocator, VkIndirectCommandsLayoutNV* pIndirectCommandsLayout)
			=> vkCreateIndirectCommandsLayoutNV_ptr(device, pCreateInfo, pAllocator, pIndirectCommandsLayout);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkIndirectCommandsLayoutNV, VkAllocationCallbacks*, void> vkDestroyIndirectCommandsLayoutNV_ptr;
		public static void vkDestroyIndirectCommandsLayoutNV(VkDevice device, VkIndirectCommandsLayoutNV indirectCommandsLayout, VkAllocationCallbacks* pAllocator)
			=> vkDestroyIndirectCommandsLayoutNV_ptr(device, indirectCommandsLayout, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDepthBiasInfoEXT*, void> vkCmdSetDepthBias2EXT_ptr;
		public static void vkCmdSetDepthBias2EXT(VkCommandBuffer commandBuffer, VkDepthBiasInfoEXT* pDepthBiasInfo)
			=> vkCmdSetDepthBias2EXT_ptr(commandBuffer, pDepthBiasInfo);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, int, VkDisplayKHR, VkResult> vkAcquireDrmDisplayEXT_ptr;
		public static VkResult vkAcquireDrmDisplayEXT(VkPhysicalDevice physicalDevice, int drmFd, VkDisplayKHR display)
			=> vkAcquireDrmDisplayEXT_ptr(physicalDevice, drmFd, display);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, int, uint, VkDisplayKHR*, VkResult> vkGetDrmDisplayEXT_ptr;
		public static VkResult vkGetDrmDisplayEXT(VkPhysicalDevice physicalDevice, int drmFd, uint connectorId, VkDisplayKHR* display)
			=> vkGetDrmDisplayEXT_ptr(physicalDevice, drmFd, connectorId, display);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceVideoEncodeQualityLevelInfoKHR*, VkVideoEncodeQualityLevelPropertiesKHR*, VkResult> vkGetPhysicalDeviceVideoEncodeQualityLevelPropertiesKHR_ptr;
		public static VkResult vkGetPhysicalDeviceVideoEncodeQualityLevelPropertiesKHR(VkPhysicalDevice physicalDevice, VkPhysicalDeviceVideoEncodeQualityLevelInfoKHR* pQualityLevelInfo, VkVideoEncodeQualityLevelPropertiesKHR* pQualityLevelProperties)
			=> vkGetPhysicalDeviceVideoEncodeQualityLevelPropertiesKHR_ptr(physicalDevice, pQualityLevelInfo, pQualityLevelProperties);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkVideoEncodeSessionParametersGetInfoKHR*, VkVideoEncodeSessionParametersFeedbackInfoKHR*, UIntPtr*, void*, VkResult> vkGetEncodedVideoSessionParametersKHR_ptr;
		public static VkResult vkGetEncodedVideoSessionParametersKHR(VkDevice device, VkVideoEncodeSessionParametersGetInfoKHR* pVideoSessionParametersInfo, VkVideoEncodeSessionParametersFeedbackInfoKHR* pFeedbackInfo, UIntPtr* pDataSize, void* pData)
			=> vkGetEncodedVideoSessionParametersKHR_ptr(device, pVideoSessionParametersInfo, pFeedbackInfo, pDataSize, pData);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkVideoEncodeInfoKHR*, void> vkCmdEncodeVideoKHR_ptr;
		public static void vkCmdEncodeVideoKHR(VkCommandBuffer commandBuffer, VkVideoEncodeInfoKHR* pEncodeInfo)
			=> vkCmdEncodeVideoKHR_ptr(commandBuffer, pEncodeInfo);

		private static delegate* unmanaged[Cdecl]<VkQueue, VkPerfHintInfoQCOM*, VkResult> vkQueueSetPerfHintQCOM_ptr;
		public static VkResult vkQueueSetPerfHintQCOM(VkQueue queue, VkPerfHintInfoQCOM* pPerfHintInfo)
			=> vkQueueSetPerfHintQCOM_ptr(queue, pPerfHintInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkCudaModuleCreateInfoNV*, VkAllocationCallbacks*, VkCudaModuleNV*, VkResult> vkCreateCudaModuleNV_ptr;
		public static VkResult vkCreateCudaModuleNV(VkDevice device, VkCudaModuleCreateInfoNV* pCreateInfo, VkAllocationCallbacks* pAllocator, VkCudaModuleNV* pModule)
			=> vkCreateCudaModuleNV_ptr(device, pCreateInfo, pAllocator, pModule);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkCudaModuleNV, UIntPtr*, void*, VkResult> vkGetCudaModuleCacheNV_ptr;
		public static VkResult vkGetCudaModuleCacheNV(VkDevice device, VkCudaModuleNV module, UIntPtr* pCacheSize, void* pCacheData)
			=> vkGetCudaModuleCacheNV_ptr(device, module, pCacheSize, pCacheData);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkCudaFunctionCreateInfoNV*, VkAllocationCallbacks*, VkCudaFunctionNV*, VkResult> vkCreateCudaFunctionNV_ptr;
		public static VkResult vkCreateCudaFunctionNV(VkDevice device, VkCudaFunctionCreateInfoNV* pCreateInfo, VkAllocationCallbacks* pAllocator, VkCudaFunctionNV* pFunction)
			=> vkCreateCudaFunctionNV_ptr(device, pCreateInfo, pAllocator, pFunction);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkCudaModuleNV, VkAllocationCallbacks*, void> vkDestroyCudaModuleNV_ptr;
		public static void vkDestroyCudaModuleNV(VkDevice device, VkCudaModuleNV module, VkAllocationCallbacks* pAllocator)
			=> vkDestroyCudaModuleNV_ptr(device, module, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkCudaFunctionNV, VkAllocationCallbacks*, void> vkDestroyCudaFunctionNV_ptr;
		public static void vkDestroyCudaFunctionNV(VkDevice device, VkCudaFunctionNV function, VkAllocationCallbacks* pAllocator)
			=> vkDestroyCudaFunctionNV_ptr(device, function, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCudaLaunchInfoNV*, void> vkCmdCudaLaunchKernelNV_ptr;
		public static void vkCmdCudaLaunchKernelNV(VkCommandBuffer commandBuffer, VkCudaLaunchInfoNV* pLaunchInfo)
			=> vkCmdCudaLaunchKernelNV_ptr(commandBuffer, pLaunchInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkRefreshObjectListKHR*, void> vkCmdRefreshObjectsKHR_ptr;
		public static void vkCmdRefreshObjectsKHR(VkCommandBuffer commandBuffer, VkRefreshObjectListKHR* pRefreshObjects)
			=> vkCmdRefreshObjectsKHR_ptr(commandBuffer, pRefreshObjects);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint*, VkObjectType*, VkResult> vkGetPhysicalDeviceRefreshableObjectTypesKHR_ptr;
		public static VkResult vkGetPhysicalDeviceRefreshableObjectTypesKHR(VkPhysicalDevice physicalDevice, uint* pRefreshableObjectTypeCount, VkObjectType* pRefreshableObjectTypes)
			=> vkGetPhysicalDeviceRefreshableObjectTypesKHR_ptr(physicalDevice, pRefreshableObjectTypeCount, pRefreshableObjectTypes);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDispatchTileInfoQCOM*, void> vkCmdDispatchTileQCOM_ptr;
		public static void vkCmdDispatchTileQCOM(VkCommandBuffer commandBuffer, VkDispatchTileInfoQCOM* pDispatchTileInfo)
			=> vkCmdDispatchTileQCOM_ptr(commandBuffer, pDispatchTileInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPerTileBeginInfoQCOM*, void> vkCmdBeginPerTileExecutionQCOM_ptr;
		public static void vkCmdBeginPerTileExecutionQCOM(VkCommandBuffer commandBuffer, VkPerTileBeginInfoQCOM* pPerTileBeginInfo)
			=> vkCmdBeginPerTileExecutionQCOM_ptr(commandBuffer, pPerTileBeginInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPerTileEndInfoQCOM*, void> vkCmdEndPerTileExecutionQCOM_ptr;
		public static void vkCmdEndPerTileExecutionQCOM(VkCommandBuffer commandBuffer, VkPerTileEndInfoQCOM* pPerTileEndInfo)
			=> vkCmdEndPerTileExecutionQCOM_ptr(commandBuffer, pPerTileEndInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkBool32, VkBool32, uint, void> vkSetLatencySleepModeLegacyNV_ptr;
		public static void vkSetLatencySleepModeLegacyNV(VkDevice device, VkBool32 lowLatencyMode, VkBool32 lowLatencyBoost, uint minimumIntervalUs)
			=> vkSetLatencySleepModeLegacyNV_ptr(device, lowLatencyMode, lowLatencyBoost, minimumIntervalUs);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkSemaphore, ulong, void> vkLatencySleepLegacyNV_ptr;
		public static void vkLatencySleepLegacyNV(VkDevice device, VkSemaphore signalSemaphore, ulong value)
			=> vkLatencySleepLegacyNV_ptr(device, signalSemaphore, value);

		private static delegate* unmanaged[Cdecl]<VkDevice, ulong, uint, void> vkSetLatencyMarkerLegacyNV_ptr;
		public static void vkSetLatencyMarkerLegacyNV(VkDevice device, ulong frameID, uint marker)
			=> vkSetLatencyMarkerLegacyNV_ptr(device, frameID, marker);

		private static delegate* unmanaged[Cdecl]<VkDevice, void*, void> vkGetLatencyTimingsLegacyNV_ptr;
		public static void vkGetLatencyTimingsLegacyNV(VkDevice device, void* pTimings)
			=> vkGetLatencyTimingsLegacyNV_ptr(device, pTimings);

		private static delegate* unmanaged[Cdecl]<VkQueue, uint, void> vkQueueNotifyOutOfBandLegacyNV_ptr;
		public static void vkQueueNotifyOutOfBandLegacyNV(VkQueue queue, uint queueType)
			=> vkQueueNotifyOutOfBandLegacyNV_ptr(queue, queueType);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkBool32*, void> vkGetSleepStatusLegacyNV_ptr;
		public static void vkGetSleepStatusLegacyNV(VkDevice device, VkBool32* pLowLatencyMode)
			=> vkGetSleepStatusLegacyNV_ptr(device, pLowLatencyMode);

		private static delegate* unmanaged[Cdecl]<VkDevice, void> vkShutdownLatencyDeviceLegacyNV_ptr;
		public static void vkShutdownLatencyDeviceLegacyNV(VkDevice device)
			=> vkShutdownLatencyDeviceLegacyNV_ptr(device);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkExportMetalObjectsInfoEXT*, void> vkExportMetalObjectsEXT_ptr;
		public static void vkExportMetalObjectsEXT(VkDevice device, VkExportMetalObjectsInfoEXT* pMetalObjectsInfo)
			=> vkExportMetalObjectsEXT_ptr(device, pMetalObjectsInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDescriptorSetLayout, ulong*, void> vkGetDescriptorSetLayoutSizeEXT_ptr;
		public static void vkGetDescriptorSetLayoutSizeEXT(VkDevice device, VkDescriptorSetLayout layout, ulong* pLayoutSizeInBytes)
			=> vkGetDescriptorSetLayoutSizeEXT_ptr(device, layout, pLayoutSizeInBytes);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDescriptorSetLayout, uint, ulong*, void> vkGetDescriptorSetLayoutBindingOffsetEXT_ptr;
		public static void vkGetDescriptorSetLayoutBindingOffsetEXT(VkDevice device, VkDescriptorSetLayout layout, uint binding, ulong* pOffset)
			=> vkGetDescriptorSetLayoutBindingOffsetEXT_ptr(device, layout, binding, pOffset);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDescriptorGetInfoEXT*, UIntPtr, void*, void> vkGetDescriptorEXT_ptr;
		public static void vkGetDescriptorEXT(VkDevice device, VkDescriptorGetInfoEXT* pDescriptorInfo, UIntPtr dataSize, void* pDescriptor)
			=> vkGetDescriptorEXT_ptr(device, pDescriptorInfo, dataSize, pDescriptor);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkDescriptorBufferBindingInfoEXT*, void> vkCmdBindDescriptorBuffersEXT_ptr;
		public static void vkCmdBindDescriptorBuffersEXT(VkCommandBuffer commandBuffer, uint bufferCount, VkDescriptorBufferBindingInfoEXT* pBindingInfos)
			=> vkCmdBindDescriptorBuffersEXT_ptr(commandBuffer, bufferCount, pBindingInfos);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPipelineBindPoint, VkPipelineLayout, uint, uint, uint*, ulong*, void> vkCmdSetDescriptorBufferOffsetsEXT_ptr;
		public static void vkCmdSetDescriptorBufferOffsetsEXT(VkCommandBuffer commandBuffer, VkPipelineBindPoint pipelineBindPoint, VkPipelineLayout layout, uint firstSet, uint setCount, uint* pBufferIndices, ulong* pOffsets)
			=> vkCmdSetDescriptorBufferOffsetsEXT_ptr(commandBuffer, pipelineBindPoint, layout, firstSet, setCount, pBufferIndices, pOffsets);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPipelineBindPoint, VkPipelineLayout, uint, void> vkCmdBindDescriptorBufferEmbeddedSamplersEXT_ptr;
		public static void vkCmdBindDescriptorBufferEmbeddedSamplersEXT(VkCommandBuffer commandBuffer, VkPipelineBindPoint pipelineBindPoint, VkPipelineLayout layout, uint set)
			=> vkCmdBindDescriptorBufferEmbeddedSamplersEXT_ptr(commandBuffer, pipelineBindPoint, layout, set);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkBufferCaptureDescriptorDataInfoEXT*, void*, VkResult> vkGetBufferOpaqueCaptureDescriptorDataEXT_ptr;
		public static VkResult vkGetBufferOpaqueCaptureDescriptorDataEXT(VkDevice device, VkBufferCaptureDescriptorDataInfoEXT* pInfo, void* pData)
			=> vkGetBufferOpaqueCaptureDescriptorDataEXT_ptr(device, pInfo, pData);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkImageCaptureDescriptorDataInfoEXT*, void*, VkResult> vkGetImageOpaqueCaptureDescriptorDataEXT_ptr;
		public static VkResult vkGetImageOpaqueCaptureDescriptorDataEXT(VkDevice device, VkImageCaptureDescriptorDataInfoEXT* pInfo, void* pData)
			=> vkGetImageOpaqueCaptureDescriptorDataEXT_ptr(device, pInfo, pData);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkImageViewCaptureDescriptorDataInfoEXT*, void*, VkResult> vkGetImageViewOpaqueCaptureDescriptorDataEXT_ptr;
		public static VkResult vkGetImageViewOpaqueCaptureDescriptorDataEXT(VkDevice device, VkImageViewCaptureDescriptorDataInfoEXT* pInfo, void* pData)
			=> vkGetImageViewOpaqueCaptureDescriptorDataEXT_ptr(device, pInfo, pData);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkSamplerCaptureDescriptorDataInfoEXT*, void*, VkResult> vkGetSamplerOpaqueCaptureDescriptorDataEXT_ptr;
		public static VkResult vkGetSamplerOpaqueCaptureDescriptorDataEXT(VkDevice device, VkSamplerCaptureDescriptorDataInfoEXT* pInfo, void* pData)
			=> vkGetSamplerOpaqueCaptureDescriptorDataEXT_ptr(device, pInfo, pData);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkAccelerationStructureCaptureDescriptorDataInfoEXT*, void*, VkResult> vkGetAccelerationStructureOpaqueCaptureDescriptorDataEXT_ptr;
		public static VkResult vkGetAccelerationStructureOpaqueCaptureDescriptorDataEXT(VkDevice device, VkAccelerationStructureCaptureDescriptorDataInfoEXT* pInfo, void* pData)
			=> vkGetAccelerationStructureOpaqueCaptureDescriptorDataEXT_ptr(device, pInfo, pData);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBindIndexBuffer3InfoKHR*, void> vkCmdBindIndexBuffer3KHR_ptr;
		public static void vkCmdBindIndexBuffer3KHR(VkCommandBuffer commandBuffer, VkBindIndexBuffer3InfoKHR* pInfo)
			=> vkCmdBindIndexBuffer3KHR_ptr(commandBuffer, pInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkBindVertexBuffer3InfoKHR*, void> vkCmdBindVertexBuffers3KHR_ptr;
		public static void vkCmdBindVertexBuffers3KHR(VkCommandBuffer commandBuffer, uint firstBinding, uint bindingCount, VkBindVertexBuffer3InfoKHR* pBindingInfos)
			=> vkCmdBindVertexBuffers3KHR_ptr(commandBuffer, firstBinding, bindingCount, pBindingInfos);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDrawIndirect2InfoKHR*, void> vkCmdDrawIndirect2KHR_ptr;
		public static void vkCmdDrawIndirect2KHR(VkCommandBuffer commandBuffer, VkDrawIndirect2InfoKHR* pInfo)
			=> vkCmdDrawIndirect2KHR_ptr(commandBuffer, pInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDrawIndirect2InfoKHR*, void> vkCmdDrawIndexedIndirect2KHR_ptr;
		public static void vkCmdDrawIndexedIndirect2KHR(VkCommandBuffer commandBuffer, VkDrawIndirect2InfoKHR* pInfo)
			=> vkCmdDrawIndexedIndirect2KHR_ptr(commandBuffer, pInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDispatchIndirect2InfoKHR*, void> vkCmdDispatchIndirect2KHR_ptr;
		public static void vkCmdDispatchIndirect2KHR(VkCommandBuffer commandBuffer, VkDispatchIndirect2InfoKHR* pInfo)
			=> vkCmdDispatchIndirect2KHR_ptr(commandBuffer, pInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCopyDeviceMemoryInfoKHR*, void> vkCmdCopyMemoryKHR_ptr;
		public static void vkCmdCopyMemoryKHR(VkCommandBuffer commandBuffer, VkCopyDeviceMemoryInfoKHR* pCopyMemoryInfo)
			=> vkCmdCopyMemoryKHR_ptr(commandBuffer, pCopyMemoryInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCopyDeviceMemoryImageInfoKHR*, void> vkCmdCopyMemoryToImageKHR_ptr;
		public static void vkCmdCopyMemoryToImageKHR(VkCommandBuffer commandBuffer, VkCopyDeviceMemoryImageInfoKHR* pCopyMemoryInfo)
			=> vkCmdCopyMemoryToImageKHR_ptr(commandBuffer, pCopyMemoryInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCopyDeviceMemoryImageInfoKHR*, void> vkCmdCopyImageToMemoryKHR_ptr;
		public static void vkCmdCopyImageToMemoryKHR(VkCommandBuffer commandBuffer, VkCopyDeviceMemoryImageInfoKHR* pCopyMemoryInfo)
			=> vkCmdCopyImageToMemoryKHR_ptr(commandBuffer, pCopyMemoryInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDeviceAddressRangeKHR*, VkAddressCommandFlagsKHR, ulong, void*, void> vkCmdUpdateMemoryKHR_ptr;
		public static void vkCmdUpdateMemoryKHR(VkCommandBuffer commandBuffer, VkDeviceAddressRangeKHR* pDstRange, VkAddressCommandFlagsKHR dstFlags, ulong dataSize, void* pData)
			=> vkCmdUpdateMemoryKHR_ptr(commandBuffer, pDstRange, dstFlags, dataSize, pData);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDeviceAddressRangeKHR*, VkAddressCommandFlagsKHR, uint, void> vkCmdFillMemoryKHR_ptr;
		public static void vkCmdFillMemoryKHR(VkCommandBuffer commandBuffer, VkDeviceAddressRangeKHR* pDstRange, VkAddressCommandFlagsKHR dstFlags, uint data)
			=> vkCmdFillMemoryKHR_ptr(commandBuffer, pDstRange, dstFlags, data);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkQueryPool, uint, uint, VkStridedDeviceAddressRangeKHR*, VkAddressCommandFlagsKHR, VkQueryResultFlags, void> vkCmdCopyQueryPoolResultsToMemoryKHR_ptr;
		public static void vkCmdCopyQueryPoolResultsToMemoryKHR(VkCommandBuffer commandBuffer, VkQueryPool queryPool, uint firstQuery, uint queryCount, VkStridedDeviceAddressRangeKHR* pDstRange, VkAddressCommandFlagsKHR dstFlags, VkQueryResultFlags queryResultFlags)
			=> vkCmdCopyQueryPoolResultsToMemoryKHR_ptr(commandBuffer, queryPool, firstQuery, queryCount, pDstRange, dstFlags, queryResultFlags);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDrawIndirectCount2InfoKHR*, void> vkCmdDrawIndirectCount2KHR_ptr;
		public static void vkCmdDrawIndirectCount2KHR(VkCommandBuffer commandBuffer, VkDrawIndirectCount2InfoKHR* pInfo)
			=> vkCmdDrawIndirectCount2KHR_ptr(commandBuffer, pInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDrawIndirectCount2InfoKHR*, void> vkCmdDrawIndexedIndirectCount2KHR_ptr;
		public static void vkCmdDrawIndexedIndirectCount2KHR(VkCommandBuffer commandBuffer, VkDrawIndirectCount2InfoKHR* pInfo)
			=> vkCmdDrawIndexedIndirectCount2KHR_ptr(commandBuffer, pInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkConditionalRenderingBeginInfo2EXT*, void> vkCmdBeginConditionalRendering2EXT_ptr;
		public static void vkCmdBeginConditionalRendering2EXT(VkCommandBuffer commandBuffer, VkConditionalRenderingBeginInfo2EXT* pConditionalRenderingBegin)
			=> vkCmdBeginConditionalRendering2EXT_ptr(commandBuffer, pConditionalRenderingBegin);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkBindTransformFeedbackBuffer2InfoEXT*, void> vkCmdBindTransformFeedbackBuffers2EXT_ptr;
		public static void vkCmdBindTransformFeedbackBuffers2EXT(VkCommandBuffer commandBuffer, uint firstBinding, uint bindingCount, VkBindTransformFeedbackBuffer2InfoEXT* pBindingInfos)
			=> vkCmdBindTransformFeedbackBuffers2EXT_ptr(commandBuffer, firstBinding, bindingCount, pBindingInfos);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkBindTransformFeedbackBuffer2InfoEXT*, void> vkCmdBeginTransformFeedback2EXT_ptr;
		public static void vkCmdBeginTransformFeedback2EXT(VkCommandBuffer commandBuffer, uint firstCounterRange, uint counterRangeCount, VkBindTransformFeedbackBuffer2InfoEXT* pCounterInfos)
			=> vkCmdBeginTransformFeedback2EXT_ptr(commandBuffer, firstCounterRange, counterRangeCount, pCounterInfos);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkBindTransformFeedbackBuffer2InfoEXT*, void> vkCmdEndTransformFeedback2EXT_ptr;
		public static void vkCmdEndTransformFeedback2EXT(VkCommandBuffer commandBuffer, uint firstCounterRange, uint counterRangeCount, VkBindTransformFeedbackBuffer2InfoEXT* pCounterInfos)
			=> vkCmdEndTransformFeedback2EXT_ptr(commandBuffer, firstCounterRange, counterRangeCount, pCounterInfos);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkBindTransformFeedbackBuffer2InfoEXT*, uint, uint, void> vkCmdDrawIndirectByteCount2EXT_ptr;
		public static void vkCmdDrawIndirectByteCount2EXT(VkCommandBuffer commandBuffer, uint instanceCount, uint firstInstance, VkBindTransformFeedbackBuffer2InfoEXT* pCounterInfo, uint counterOffset, uint vertexStride)
			=> vkCmdDrawIndirectByteCount2EXT_ptr(commandBuffer, instanceCount, firstInstance, pCounterInfo, counterOffset, vertexStride);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDrawIndirect2InfoKHR*, void> vkCmdDrawMeshTasksIndirect2EXT_ptr;
		public static void vkCmdDrawMeshTasksIndirect2EXT(VkCommandBuffer commandBuffer, VkDrawIndirect2InfoKHR* pInfo)
			=> vkCmdDrawMeshTasksIndirect2EXT_ptr(commandBuffer, pInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDrawIndirectCount2InfoKHR*, void> vkCmdDrawMeshTasksIndirectCount2EXT_ptr;
		public static void vkCmdDrawMeshTasksIndirectCount2EXT(VkCommandBuffer commandBuffer, VkDrawIndirectCount2InfoKHR* pInfo)
			=> vkCmdDrawMeshTasksIndirectCount2EXT_ptr(commandBuffer, pInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkMemoryMarkerInfoAMD*, void> vkCmdWriteMarkerToMemoryAMD_ptr;
		public static void vkCmdWriteMarkerToMemoryAMD(VkCommandBuffer commandBuffer, VkMemoryMarkerInfoAMD* pInfo)
			=> vkCmdWriteMarkerToMemoryAMD_ptr(commandBuffer, pInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkAccelerationStructureCreateInfo2KHR*, VkAllocationCallbacks*, VkAccelerationStructureKHR*, VkResult> vkCreateAccelerationStructure2KHR_ptr;
		public static VkResult vkCreateAccelerationStructure2KHR(VkDevice device, VkAccelerationStructureCreateInfo2KHR* pCreateInfo, VkAllocationCallbacks* pAllocator, VkAccelerationStructureKHR* pAccelerationStructure)
			=> vkCreateAccelerationStructure2KHR_ptr(device, pCreateInfo, pAllocator, pAccelerationStructure);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkFragmentShadingRateNV, VkFragmentShadingRateCombinerOpKHR*, void> vkCmdSetFragmentShadingRateEnumNV_ptr;
		public static void vkCmdSetFragmentShadingRateEnumNV(VkCommandBuffer commandBuffer, VkFragmentShadingRateNV shadingRate, VkFragmentShadingRateCombinerOpKHR* combinerOps)
			=> vkCmdSetFragmentShadingRateEnumNV_ptr(commandBuffer, shadingRate, combinerOps);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, uint, void> vkCmdDrawMeshTasksEXT_ptr;
		public static void vkCmdDrawMeshTasksEXT(VkCommandBuffer commandBuffer, uint groupCountX, uint groupCountY, uint groupCountZ)
			=> vkCmdDrawMeshTasksEXT_ptr(commandBuffer, groupCountX, groupCountY, groupCountZ);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuffer, ulong, uint, uint, void> vkCmdDrawMeshTasksIndirectEXT_ptr;
		public static void vkCmdDrawMeshTasksIndirectEXT(VkCommandBuffer commandBuffer, VkBuffer buffer, ulong offset, uint drawCount, uint stride)
			=> vkCmdDrawMeshTasksIndirectEXT_ptr(commandBuffer, buffer, offset, drawCount, stride);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuffer, ulong, VkBuffer, ulong, uint, uint, void> vkCmdDrawMeshTasksIndirectCountEXT_ptr;
		public static void vkCmdDrawMeshTasksIndirectCountEXT(VkCommandBuffer commandBuffer, VkBuffer buffer, ulong offset, VkBuffer countBuffer, ulong countBufferOffset, uint maxDrawCount, uint stride)
			=> vkCmdDrawMeshTasksIndirectCountEXT_ptr(commandBuffer, buffer, offset, countBuffer, countBufferOffset, maxDrawCount, stride);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDeviceFaultCountsEXT*, VkDeviceFaultInfoEXT*, VkResult> vkGetDeviceFaultInfoEXT_ptr;
		public static VkResult vkGetDeviceFaultInfoEXT(VkDevice device, VkDeviceFaultCountsEXT* pFaultCounts, VkDeviceFaultInfoEXT* pFaultInfo)
			=> vkGetDeviceFaultInfoEXT_ptr(device, pFaultCounts, pFaultInfo);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkDisplayKHR, VkResult> vkAcquireWinrtDisplayNV_ptr;
		public static VkResult vkAcquireWinrtDisplayNV(VkPhysicalDevice physicalDevice, VkDisplayKHR display)
			=> vkAcquireWinrtDisplayNV_ptr(physicalDevice, display);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint, VkDisplayKHR*, VkResult> vkGetWinrtDisplayNV_ptr;
		public static VkResult vkGetWinrtDisplayNV(VkPhysicalDevice physicalDevice, uint deviceRelativeId, VkDisplayKHR* pDisplay)
			=> vkGetWinrtDisplayNV_ptr(physicalDevice, deviceRelativeId, pDisplay);

		private static delegate* unmanaged[Cdecl]<VkInstance, VkDirectFBSurfaceCreateInfoEXT*, VkAllocationCallbacks*, VkSurfaceKHR*, VkResult> vkCreateDirectFBSurfaceEXT_ptr;
		public static VkResult vkCreateDirectFBSurfaceEXT(VkInstance instance, VkDirectFBSurfaceCreateInfoEXT* pCreateInfo, VkAllocationCallbacks* pAllocator, VkSurfaceKHR* pSurface)
			=> vkCreateDirectFBSurfaceEXT_ptr(instance, pCreateInfo, pAllocator, pSurface);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint, IntPtr, VkBool32> vkGetPhysicalDeviceDirectFBPresentationSupportEXT_ptr;
		public static VkBool32 vkGetPhysicalDeviceDirectFBPresentationSupportEXT(VkPhysicalDevice physicalDevice, uint queueFamilyIndex, IntPtr dfb)
			=> vkGetPhysicalDeviceDirectFBPresentationSupportEXT_ptr(physicalDevice, queueFamilyIndex, dfb);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkVertexInputBindingDescription2EXT*, uint, VkVertexInputAttributeDescription2EXT*, void> vkCmdSetVertexInputEXT_ptr;
		public static void vkCmdSetVertexInputEXT(VkCommandBuffer commandBuffer, uint vertexBindingDescriptionCount, VkVertexInputBindingDescription2EXT* pVertexBindingDescriptions, uint vertexAttributeDescriptionCount, VkVertexInputAttributeDescription2EXT* pVertexAttributeDescriptions)
			=> vkCmdSetVertexInputEXT_ptr(commandBuffer, vertexBindingDescriptionCount, pVertexBindingDescriptions, vertexAttributeDescriptionCount, pVertexAttributeDescriptions);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkMemoryGetZirconHandleInfoFUCHSIA*, IntPtr, VkResult> vkGetMemoryZirconHandleFUCHSIA_ptr;
		public static VkResult vkGetMemoryZirconHandleFUCHSIA(VkDevice device, VkMemoryGetZirconHandleInfoFUCHSIA* pGetZirconHandleInfo, IntPtr pZirconHandle)
			=> vkGetMemoryZirconHandleFUCHSIA_ptr(device, pGetZirconHandleInfo, pZirconHandle);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkExternalMemoryHandleTypeFlags, IntPtr, VkMemoryZirconHandlePropertiesFUCHSIA*, VkResult> vkGetMemoryZirconHandlePropertiesFUCHSIA_ptr;
		public static VkResult vkGetMemoryZirconHandlePropertiesFUCHSIA(VkDevice device, VkExternalMemoryHandleTypeFlags handleType, IntPtr zirconHandle, VkMemoryZirconHandlePropertiesFUCHSIA* pMemoryZirconHandleProperties)
			=> vkGetMemoryZirconHandlePropertiesFUCHSIA_ptr(device, handleType, zirconHandle, pMemoryZirconHandleProperties);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkImportSemaphoreZirconHandleInfoFUCHSIA*, VkResult> vkImportSemaphoreZirconHandleFUCHSIA_ptr;
		public static VkResult vkImportSemaphoreZirconHandleFUCHSIA(VkDevice device, VkImportSemaphoreZirconHandleInfoFUCHSIA* pImportSemaphoreZirconHandleInfo)
			=> vkImportSemaphoreZirconHandleFUCHSIA_ptr(device, pImportSemaphoreZirconHandleInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkSemaphoreGetZirconHandleInfoFUCHSIA*, IntPtr, VkResult> vkGetSemaphoreZirconHandleFUCHSIA_ptr;
		public static VkResult vkGetSemaphoreZirconHandleFUCHSIA(VkDevice device, VkSemaphoreGetZirconHandleInfoFUCHSIA* pGetZirconHandleInfo, IntPtr pZirconHandle)
			=> vkGetSemaphoreZirconHandleFUCHSIA_ptr(device, pGetZirconHandleInfo, pZirconHandle);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkBufferCollectionCreateInfoFUCHSIA*, VkAllocationCallbacks*, VkBufferCollectionFUCHSIA*, VkResult> vkCreateBufferCollectionFUCHSIA_ptr;
		public static VkResult vkCreateBufferCollectionFUCHSIA(VkDevice device, VkBufferCollectionCreateInfoFUCHSIA* pCreateInfo, VkAllocationCallbacks* pAllocator, VkBufferCollectionFUCHSIA* pCollection)
			=> vkCreateBufferCollectionFUCHSIA_ptr(device, pCreateInfo, pAllocator, pCollection);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkBufferCollectionFUCHSIA, VkImageConstraintsInfoFUCHSIA*, VkResult> vkSetBufferCollectionImageConstraintsFUCHSIA_ptr;
		public static VkResult vkSetBufferCollectionImageConstraintsFUCHSIA(VkDevice device, VkBufferCollectionFUCHSIA collection, VkImageConstraintsInfoFUCHSIA* pImageConstraintsInfo)
			=> vkSetBufferCollectionImageConstraintsFUCHSIA_ptr(device, collection, pImageConstraintsInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkBufferCollectionFUCHSIA, VkBufferConstraintsInfoFUCHSIA*, VkResult> vkSetBufferCollectionBufferConstraintsFUCHSIA_ptr;
		public static VkResult vkSetBufferCollectionBufferConstraintsFUCHSIA(VkDevice device, VkBufferCollectionFUCHSIA collection, VkBufferConstraintsInfoFUCHSIA* pBufferConstraintsInfo)
			=> vkSetBufferCollectionBufferConstraintsFUCHSIA_ptr(device, collection, pBufferConstraintsInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkBufferCollectionFUCHSIA, VkAllocationCallbacks*, void> vkDestroyBufferCollectionFUCHSIA_ptr;
		public static void vkDestroyBufferCollectionFUCHSIA(VkDevice device, VkBufferCollectionFUCHSIA collection, VkAllocationCallbacks* pAllocator)
			=> vkDestroyBufferCollectionFUCHSIA_ptr(device, collection, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkBufferCollectionFUCHSIA, VkBufferCollectionPropertiesFUCHSIA*, VkResult> vkGetBufferCollectionPropertiesFUCHSIA_ptr;
		public static VkResult vkGetBufferCollectionPropertiesFUCHSIA(VkDevice device, VkBufferCollectionFUCHSIA collection, VkBufferCollectionPropertiesFUCHSIA* pProperties)
			=> vkGetBufferCollectionPropertiesFUCHSIA_ptr(device, collection, pProperties);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkRenderPass, VkExtent2D*, VkResult> vkGetDeviceSubpassShadingMaxWorkgroupSizeHUAWEI_ptr;
		public static VkResult vkGetDeviceSubpassShadingMaxWorkgroupSizeHUAWEI(VkDevice device, VkRenderPass renderpass, VkExtent2D* pMaxWorkgroupSize)
			=> vkGetDeviceSubpassShadingMaxWorkgroupSizeHUAWEI_ptr(device, renderpass, pMaxWorkgroupSize);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, void> vkCmdSubpassShadingHUAWEI_ptr;
		public static void vkCmdSubpassShadingHUAWEI(VkCommandBuffer commandBuffer)
			=> vkCmdSubpassShadingHUAWEI_ptr(commandBuffer);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkImageView, VkImageLayout, void> vkCmdBindInvocationMaskHUAWEI_ptr;
		public static void vkCmdBindInvocationMaskHUAWEI(VkCommandBuffer commandBuffer, VkImageView imageView, VkImageLayout imageLayout)
			=> vkCmdBindInvocationMaskHUAWEI_ptr(commandBuffer, imageView, imageLayout);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkMemoryGetRemoteAddressInfoNV*, void*, VkResult> vkGetMemoryRemoteAddressNV_ptr;
		public static VkResult vkGetMemoryRemoteAddressNV(VkDevice device, VkMemoryGetRemoteAddressInfoNV* pMemoryGetRemoteAddressInfo, void* pAddress)
			=> vkGetMemoryRemoteAddressNV_ptr(device, pMemoryGetRemoteAddressInfo, pAddress);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkPipelineInfoKHR*, VkBaseOutStructure*, VkResult> vkGetPipelinePropertiesEXT_ptr;
		public static VkResult vkGetPipelinePropertiesEXT(VkDevice device, VkPipelineInfoKHR* pPipelineInfo, VkBaseOutStructure* pPipelineProperties)
			=> vkGetPipelinePropertiesEXT_ptr(device, pPipelineInfo, pPipelineProperties);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkFenceGetSciSyncInfoNV*, void*, VkResult> vkGetFenceSciSyncFenceNV_ptr;
		public static VkResult vkGetFenceSciSyncFenceNV(VkDevice device, VkFenceGetSciSyncInfoNV* pGetSciSyncHandleInfo, void* pHandle)
			=> vkGetFenceSciSyncFenceNV_ptr(device, pGetSciSyncHandleInfo, pHandle);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkFenceGetSciSyncInfoNV*, void*, VkResult> vkGetFenceSciSyncObjNV_ptr;
		public static VkResult vkGetFenceSciSyncObjNV(VkDevice device, VkFenceGetSciSyncInfoNV* pGetSciSyncHandleInfo, void* pHandle)
			=> vkGetFenceSciSyncObjNV_ptr(device, pGetSciSyncHandleInfo, pHandle);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkImportFenceSciSyncInfoNV*, VkResult> vkImportFenceSciSyncFenceNV_ptr;
		public static VkResult vkImportFenceSciSyncFenceNV(VkDevice device, VkImportFenceSciSyncInfoNV* pImportFenceSciSyncInfo)
			=> vkImportFenceSciSyncFenceNV_ptr(device, pImportFenceSciSyncInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkImportFenceSciSyncInfoNV*, VkResult> vkImportFenceSciSyncObjNV_ptr;
		public static VkResult vkImportFenceSciSyncObjNV(VkDevice device, VkImportFenceSciSyncInfoNV* pImportFenceSciSyncInfo)
			=> vkImportFenceSciSyncObjNV_ptr(device, pImportFenceSciSyncInfo);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkSciSyncAttributesInfoNV*, IntPtr, VkResult> vkGetPhysicalDeviceSciSyncAttributesNV_ptr;
		public static VkResult vkGetPhysicalDeviceSciSyncAttributesNV(VkPhysicalDevice physicalDevice, VkSciSyncAttributesInfoNV* pSciSyncAttributesInfo, IntPtr pAttributes)
			=> vkGetPhysicalDeviceSciSyncAttributesNV_ptr(physicalDevice, pSciSyncAttributesInfo, pAttributes);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkSemaphoreGetSciSyncInfoNV*, void*, VkResult> vkGetSemaphoreSciSyncObjNV_ptr;
		public static VkResult vkGetSemaphoreSciSyncObjNV(VkDevice device, VkSemaphoreGetSciSyncInfoNV* pGetSciSyncInfo, void* pHandle)
			=> vkGetSemaphoreSciSyncObjNV_ptr(device, pGetSciSyncInfo, pHandle);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkImportSemaphoreSciSyncInfoNV*, VkResult> vkImportSemaphoreSciSyncObjNV_ptr;
		public static VkResult vkImportSemaphoreSciSyncObjNV(VkDevice device, VkImportSemaphoreSciSyncInfoNV* pImportSemaphoreSciSyncInfo)
			=> vkImportSemaphoreSciSyncObjNV_ptr(device, pImportSemaphoreSciSyncInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkMemoryGetSciBufInfoNV*, IntPtr, VkResult> vkGetMemorySciBufNV_ptr;
		public static VkResult vkGetMemorySciBufNV(VkDevice device, VkMemoryGetSciBufInfoNV* pGetSciBufInfo, IntPtr pHandle)
			=> vkGetMemorySciBufNV_ptr(device, pGetSciBufInfo, pHandle);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkExternalMemoryHandleTypeFlags, IntPtr, VkMemorySciBufPropertiesNV*, VkResult> vkGetPhysicalDeviceExternalMemorySciBufPropertiesNV_ptr;
		public static VkResult vkGetPhysicalDeviceExternalMemorySciBufPropertiesNV(VkPhysicalDevice physicalDevice, VkExternalMemoryHandleTypeFlags handleType, IntPtr handle, VkMemorySciBufPropertiesNV* pMemorySciBufProperties)
			=> vkGetPhysicalDeviceExternalMemorySciBufPropertiesNV_ptr(physicalDevice, handleType, handle, pMemorySciBufProperties);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, IntPtr, VkResult> vkGetPhysicalDeviceSciBufAttributesNV_ptr;
		public static VkResult vkGetPhysicalDeviceSciBufAttributesNV(VkPhysicalDevice physicalDevice, IntPtr pAttributes)
			=> vkGetPhysicalDeviceSciBufAttributesNV_ptr(physicalDevice, pAttributes);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, void> vkCmdSetPatchControlPointsEXT_ptr;
		public static void vkCmdSetPatchControlPointsEXT(VkCommandBuffer commandBuffer, uint patchControlPoints)
			=> vkCmdSetPatchControlPointsEXT_ptr(commandBuffer, patchControlPoints);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkLogicOp, void> vkCmdSetLogicOpEXT_ptr;
		public static void vkCmdSetLogicOpEXT(VkCommandBuffer commandBuffer, VkLogicOp logicOp)
			=> vkCmdSetLogicOpEXT_ptr(commandBuffer, logicOp);

		private static delegate* unmanaged[Cdecl]<VkInstance, VkScreenSurfaceCreateInfoQNX*, VkAllocationCallbacks*, VkSurfaceKHR*, VkResult> vkCreateScreenSurfaceQNX_ptr;
		public static VkResult vkCreateScreenSurfaceQNX(VkInstance instance, VkScreenSurfaceCreateInfoQNX* pCreateInfo, VkAllocationCallbacks* pAllocator, VkSurfaceKHR* pSurface)
			=> vkCreateScreenSurfaceQNX_ptr(instance, pCreateInfo, pAllocator, pSurface);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint, IntPtr, VkBool32> vkGetPhysicalDeviceScreenPresentationSupportQNX_ptr;
		public static VkBool32 vkGetPhysicalDeviceScreenPresentationSupportQNX(VkPhysicalDevice physicalDevice, uint queueFamilyIndex, IntPtr window)
			=> vkGetPhysicalDeviceScreenPresentationSupportQNX_ptr(physicalDevice, queueFamilyIndex, window);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkBool32*, void> vkCmdSetColorWriteEnableEXT_ptr;
		public static void vkCmdSetColorWriteEnableEXT(VkCommandBuffer commandBuffer, uint attachmentCount, VkBool32* pColorWriteEnables)
			=> vkCmdSetColorWriteEnableEXT_ptr(commandBuffer, attachmentCount, pColorWriteEnables);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, ulong, void> vkCmdTraceRaysIndirect2KHR_ptr;
		public static void vkCmdTraceRaysIndirect2KHR(VkCommandBuffer commandBuffer, ulong indirectDeviceAddress)
			=> vkCmdTraceRaysIndirect2KHR_ptr(commandBuffer, indirectDeviceAddress);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkMultiDrawInfoEXT*, uint, uint, uint, void> vkCmdDrawMultiEXT_ptr;
		public static void vkCmdDrawMultiEXT(VkCommandBuffer commandBuffer, uint drawCount, VkMultiDrawInfoEXT* pVertexInfo, uint instanceCount, uint firstInstance, uint stride)
			=> vkCmdDrawMultiEXT_ptr(commandBuffer, drawCount, pVertexInfo, instanceCount, firstInstance, stride);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkMultiDrawIndexedInfoEXT*, uint, uint, uint, int*, void> vkCmdDrawMultiIndexedEXT_ptr;
		public static void vkCmdDrawMultiIndexedEXT(VkCommandBuffer commandBuffer, uint drawCount, VkMultiDrawIndexedInfoEXT* pIndexInfo, uint instanceCount, uint firstInstance, uint stride, int* pVertexOffset)
			=> vkCmdDrawMultiIndexedEXT_ptr(commandBuffer, drawCount, pIndexInfo, instanceCount, firstInstance, stride, pVertexOffset);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkMicromapCreateInfoEXT*, VkAllocationCallbacks*, VkMicromapEXT*, VkResult> vkCreateMicromapEXT_ptr;
		public static VkResult vkCreateMicromapEXT(VkDevice device, VkMicromapCreateInfoEXT* pCreateInfo, VkAllocationCallbacks* pAllocator, VkMicromapEXT* pMicromap)
			=> vkCreateMicromapEXT_ptr(device, pCreateInfo, pAllocator, pMicromap);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkMicromapEXT, VkAllocationCallbacks*, void> vkDestroyMicromapEXT_ptr;
		public static void vkDestroyMicromapEXT(VkDevice device, VkMicromapEXT micromap, VkAllocationCallbacks* pAllocator)
			=> vkDestroyMicromapEXT_ptr(device, micromap, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkMicromapBuildInfoEXT*, void> vkCmdBuildMicromapsEXT_ptr;
		public static void vkCmdBuildMicromapsEXT(VkCommandBuffer commandBuffer, uint infoCount, VkMicromapBuildInfoEXT* pInfos)
			=> vkCmdBuildMicromapsEXT_ptr(commandBuffer, infoCount, pInfos);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDeferredOperationKHR, uint, VkMicromapBuildInfoEXT*, VkResult> vkBuildMicromapsEXT_ptr;
		public static VkResult vkBuildMicromapsEXT(VkDevice device, VkDeferredOperationKHR deferredOperation, uint infoCount, VkMicromapBuildInfoEXT* pInfos)
			=> vkBuildMicromapsEXT_ptr(device, deferredOperation, infoCount, pInfos);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDeferredOperationKHR, VkCopyMicromapInfoEXT*, VkResult> vkCopyMicromapEXT_ptr;
		public static VkResult vkCopyMicromapEXT(VkDevice device, VkDeferredOperationKHR deferredOperation, VkCopyMicromapInfoEXT* pInfo)
			=> vkCopyMicromapEXT_ptr(device, deferredOperation, pInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDeferredOperationKHR, VkCopyMicromapToMemoryInfoEXT*, VkResult> vkCopyMicromapToMemoryEXT_ptr;
		public static VkResult vkCopyMicromapToMemoryEXT(VkDevice device, VkDeferredOperationKHR deferredOperation, VkCopyMicromapToMemoryInfoEXT* pInfo)
			=> vkCopyMicromapToMemoryEXT_ptr(device, deferredOperation, pInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDeferredOperationKHR, VkCopyMemoryToMicromapInfoEXT*, VkResult> vkCopyMemoryToMicromapEXT_ptr;
		public static VkResult vkCopyMemoryToMicromapEXT(VkDevice device, VkDeferredOperationKHR deferredOperation, VkCopyMemoryToMicromapInfoEXT* pInfo)
			=> vkCopyMemoryToMicromapEXT_ptr(device, deferredOperation, pInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, uint, VkMicromapEXT*, VkQueryType, UIntPtr, void*, UIntPtr, VkResult> vkWriteMicromapsPropertiesEXT_ptr;
		public static VkResult vkWriteMicromapsPropertiesEXT(VkDevice device, uint micromapCount, VkMicromapEXT* pMicromaps, VkQueryType queryType, UIntPtr dataSize, void* pData, UIntPtr stride)
			=> vkWriteMicromapsPropertiesEXT_ptr(device, micromapCount, pMicromaps, queryType, dataSize, pData, stride);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCopyMicromapInfoEXT*, void> vkCmdCopyMicromapEXT_ptr;
		public static void vkCmdCopyMicromapEXT(VkCommandBuffer commandBuffer, VkCopyMicromapInfoEXT* pInfo)
			=> vkCmdCopyMicromapEXT_ptr(commandBuffer, pInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCopyMicromapToMemoryInfoEXT*, void> vkCmdCopyMicromapToMemoryEXT_ptr;
		public static void vkCmdCopyMicromapToMemoryEXT(VkCommandBuffer commandBuffer, VkCopyMicromapToMemoryInfoEXT* pInfo)
			=> vkCmdCopyMicromapToMemoryEXT_ptr(commandBuffer, pInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCopyMemoryToMicromapInfoEXT*, void> vkCmdCopyMemoryToMicromapEXT_ptr;
		public static void vkCmdCopyMemoryToMicromapEXT(VkCommandBuffer commandBuffer, VkCopyMemoryToMicromapInfoEXT* pInfo)
			=> vkCmdCopyMemoryToMicromapEXT_ptr(commandBuffer, pInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkMicromapEXT*, VkQueryType, VkQueryPool, uint, void> vkCmdWriteMicromapsPropertiesEXT_ptr;
		public static void vkCmdWriteMicromapsPropertiesEXT(VkCommandBuffer commandBuffer, uint micromapCount, VkMicromapEXT* pMicromaps, VkQueryType queryType, VkQueryPool queryPool, uint firstQuery)
			=> vkCmdWriteMicromapsPropertiesEXT_ptr(commandBuffer, micromapCount, pMicromaps, queryType, queryPool, firstQuery);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkMicromapVersionInfoEXT*, VkAccelerationStructureCompatibilityKHR*, void> vkGetDeviceMicromapCompatibilityEXT_ptr;
		public static void vkGetDeviceMicromapCompatibilityEXT(VkDevice device, VkMicromapVersionInfoEXT* pVersionInfo, VkAccelerationStructureCompatibilityKHR* pCompatibility)
			=> vkGetDeviceMicromapCompatibilityEXT_ptr(device, pVersionInfo, pCompatibility);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkAccelerationStructureBuildTypeKHR, VkMicromapBuildInfoEXT*, VkMicromapBuildSizesInfoEXT*, void> vkGetMicromapBuildSizesEXT_ptr;
		public static void vkGetMicromapBuildSizesEXT(VkDevice device, VkAccelerationStructureBuildTypeKHR buildType, VkMicromapBuildInfoEXT* pBuildInfo, VkMicromapBuildSizesInfoEXT* pSizeInfo)
			=> vkGetMicromapBuildSizesEXT_ptr(device, buildType, pBuildInfo, pSizeInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, uint, void> vkCmdDrawClusterHUAWEI_ptr;
		public static void vkCmdDrawClusterHUAWEI(VkCommandBuffer commandBuffer, uint groupCountX, uint groupCountY, uint groupCountZ)
			=> vkCmdDrawClusterHUAWEI_ptr(commandBuffer, groupCountX, groupCountY, groupCountZ);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuffer, ulong, void> vkCmdDrawClusterIndirectHUAWEI_ptr;
		public static void vkCmdDrawClusterIndirectHUAWEI(VkCommandBuffer commandBuffer, VkBuffer buffer, ulong offset)
			=> vkCmdDrawClusterIndirectHUAWEI_ptr(commandBuffer, buffer, offset);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDeviceMemory, float, void> vkSetDeviceMemoryPriorityEXT_ptr;
		public static void vkSetDeviceMemoryPriorityEXT(VkDevice device, VkDeviceMemory memory, float priority)
			=> vkSetDeviceMemoryPriorityEXT_ptr(device, memory, priority);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDispatchParametersARM*, void> vkCmdSetDispatchParametersARM_ptr;
		public static void vkCmdSetDispatchParametersARM(VkCommandBuffer commandBuffer, VkDispatchParametersARM* pDispatchParameters)
			=> vkCmdSetDispatchParametersARM_ptr(commandBuffer, pDispatchParameters);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDescriptorSetBindingReferenceVALVE*, VkDescriptorSetLayoutHostMappingInfoVALVE*, void> vkGetDescriptorSetLayoutHostMappingInfoVALVE_ptr;
		public static void vkGetDescriptorSetLayoutHostMappingInfoVALVE(VkDevice device, VkDescriptorSetBindingReferenceVALVE* pBindingReference, VkDescriptorSetLayoutHostMappingInfoVALVE* pHostMapping)
			=> vkGetDescriptorSetLayoutHostMappingInfoVALVE_ptr(device, pBindingReference, pHostMapping);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDescriptorSet, void**, void> vkGetDescriptorSetHostMappingVALVE_ptr;
		public static void vkGetDescriptorSetHostMappingVALVE(VkDevice device, VkDescriptorSet descriptorSet, void** ppData)
			=> vkGetDescriptorSetHostMappingVALVE_ptr(device, descriptorSet, ppData);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, ulong, uint, uint, void> vkCmdCopyMemoryIndirectNV_ptr;
		public static void vkCmdCopyMemoryIndirectNV(VkCommandBuffer commandBuffer, ulong copyBufferAddress, uint copyCount, uint stride)
			=> vkCmdCopyMemoryIndirectNV_ptr(commandBuffer, copyBufferAddress, copyCount, stride);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, ulong, uint, uint, VkImage, VkImageLayout, VkImageSubresourceLayers*, void> vkCmdCopyMemoryToImageIndirectNV_ptr;
		public static void vkCmdCopyMemoryToImageIndirectNV(VkCommandBuffer commandBuffer, ulong copyBufferAddress, uint copyCount, uint stride, VkImage dstImage, VkImageLayout dstImageLayout, VkImageSubresourceLayers* pImageSubresources)
			=> vkCmdCopyMemoryToImageIndirectNV_ptr(commandBuffer, copyBufferAddress, copyCount, stride, dstImage, dstImageLayout, pImageSubresources);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkDecompressMemoryRegionNV*, void> vkCmdDecompressMemoryNV_ptr;
		public static void vkCmdDecompressMemoryNV(VkCommandBuffer commandBuffer, uint decompressRegionCount, VkDecompressMemoryRegionNV* pDecompressMemoryRegions)
			=> vkCmdDecompressMemoryNV_ptr(commandBuffer, decompressRegionCount, pDecompressMemoryRegions);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, ulong, ulong, uint, void> vkCmdDecompressMemoryIndirectCountNV_ptr;
		public static void vkCmdDecompressMemoryIndirectCountNV(VkCommandBuffer commandBuffer, ulong indirectCommandsAddress, ulong indirectCommandsCountAddress, uint stride)
			=> vkCmdDecompressMemoryIndirectCountNV_ptr(commandBuffer, indirectCommandsAddress, indirectCommandsCountAddress, stride);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkComputePipelineCreateInfo*, VkMemoryRequirements2*, void> vkGetPipelineIndirectMemoryRequirementsNV_ptr;
		public static void vkGetPipelineIndirectMemoryRequirementsNV(VkDevice device, VkComputePipelineCreateInfo* pCreateInfo, VkMemoryRequirements2* pMemoryRequirements)
			=> vkGetPipelineIndirectMemoryRequirementsNV_ptr(device, pCreateInfo, pMemoryRequirements);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPipelineBindPoint, VkPipeline, void> vkCmdUpdatePipelineIndirectBufferNV_ptr;
		public static void vkCmdUpdatePipelineIndirectBufferNV(VkCommandBuffer commandBuffer, VkPipelineBindPoint pipelineBindPoint, VkPipeline pipeline)
			=> vkCmdUpdatePipelineIndirectBufferNV_ptr(commandBuffer, pipelineBindPoint, pipeline);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkPipelineIndirectDeviceAddressInfoNV*, ulong> vkGetPipelineIndirectDeviceAddressNV_ptr;
		public static ulong vkGetPipelineIndirectDeviceAddressNV(VkDevice device, VkPipelineIndirectDeviceAddressInfoNV* pInfo)
			=> vkGetPipelineIndirectDeviceAddressNV_ptr(device, pInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, IntPtr, VkNativeBufferPropertiesOHOS*, VkResult> vkGetNativeBufferPropertiesOHOS_ptr;
		public static VkResult vkGetNativeBufferPropertiesOHOS(VkDevice device, IntPtr buffer, VkNativeBufferPropertiesOHOS* pProperties)
			=> vkGetNativeBufferPropertiesOHOS_ptr(device, buffer, pProperties);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkMemoryGetNativeBufferInfoOHOS*, IntPtr, VkResult> vkGetMemoryNativeBufferOHOS_ptr;
		public static VkResult vkGetMemoryNativeBufferOHOS(VkDevice device, VkMemoryGetNativeBufferInfoOHOS* pInfo, IntPtr pBuffer)
			=> vkGetMemoryNativeBufferOHOS_ptr(device, pInfo, pBuffer);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void> vkCmdSetDepthClampEnableEXT_ptr;
		public static void vkCmdSetDepthClampEnableEXT(VkCommandBuffer commandBuffer, VkBool32 depthClampEnable)
			=> vkCmdSetDepthClampEnableEXT_ptr(commandBuffer, depthClampEnable);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPolygonMode, void> vkCmdSetPolygonModeEXT_ptr;
		public static void vkCmdSetPolygonModeEXT(VkCommandBuffer commandBuffer, VkPolygonMode polygonMode)
			=> vkCmdSetPolygonModeEXT_ptr(commandBuffer, polygonMode);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkSampleCountFlags, void> vkCmdSetRasterizationSamplesEXT_ptr;
		public static void vkCmdSetRasterizationSamplesEXT(VkCommandBuffer commandBuffer, VkSampleCountFlags rasterizationSamples)
			=> vkCmdSetRasterizationSamplesEXT_ptr(commandBuffer, rasterizationSamples);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkSampleCountFlags, uint*, void> vkCmdSetSampleMaskEXT_ptr;
		public static void vkCmdSetSampleMaskEXT(VkCommandBuffer commandBuffer, VkSampleCountFlags samples, uint* pSampleMask)
			=> vkCmdSetSampleMaskEXT_ptr(commandBuffer, samples, pSampleMask);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void> vkCmdSetAlphaToCoverageEnableEXT_ptr;
		public static void vkCmdSetAlphaToCoverageEnableEXT(VkCommandBuffer commandBuffer, VkBool32 alphaToCoverageEnable)
			=> vkCmdSetAlphaToCoverageEnableEXT_ptr(commandBuffer, alphaToCoverageEnable);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void> vkCmdSetAlphaToOneEnableEXT_ptr;
		public static void vkCmdSetAlphaToOneEnableEXT(VkCommandBuffer commandBuffer, VkBool32 alphaToOneEnable)
			=> vkCmdSetAlphaToOneEnableEXT_ptr(commandBuffer, alphaToOneEnable);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void> vkCmdSetLogicOpEnableEXT_ptr;
		public static void vkCmdSetLogicOpEnableEXT(VkCommandBuffer commandBuffer, VkBool32 logicOpEnable)
			=> vkCmdSetLogicOpEnableEXT_ptr(commandBuffer, logicOpEnable);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkBool32*, void> vkCmdSetColorBlendEnableEXT_ptr;
		public static void vkCmdSetColorBlendEnableEXT(VkCommandBuffer commandBuffer, uint firstAttachment, uint attachmentCount, VkBool32* pColorBlendEnables)
			=> vkCmdSetColorBlendEnableEXT_ptr(commandBuffer, firstAttachment, attachmentCount, pColorBlendEnables);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkColorBlendEquationEXT*, void> vkCmdSetColorBlendEquationEXT_ptr;
		public static void vkCmdSetColorBlendEquationEXT(VkCommandBuffer commandBuffer, uint firstAttachment, uint attachmentCount, VkColorBlendEquationEXT* pColorBlendEquations)
			=> vkCmdSetColorBlendEquationEXT_ptr(commandBuffer, firstAttachment, attachmentCount, pColorBlendEquations);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkColorComponentFlags*, void> vkCmdSetColorWriteMaskEXT_ptr;
		public static void vkCmdSetColorWriteMaskEXT(VkCommandBuffer commandBuffer, uint firstAttachment, uint attachmentCount, VkColorComponentFlags* pColorWriteMasks)
			=> vkCmdSetColorWriteMaskEXT_ptr(commandBuffer, firstAttachment, attachmentCount, pColorWriteMasks);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkTessellationDomainOrigin, void> vkCmdSetTessellationDomainOriginEXT_ptr;
		public static void vkCmdSetTessellationDomainOriginEXT(VkCommandBuffer commandBuffer, VkTessellationDomainOrigin domainOrigin)
			=> vkCmdSetTessellationDomainOriginEXT_ptr(commandBuffer, domainOrigin);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, void> vkCmdSetRasterizationStreamEXT_ptr;
		public static void vkCmdSetRasterizationStreamEXT(VkCommandBuffer commandBuffer, uint rasterizationStream)
			=> vkCmdSetRasterizationStreamEXT_ptr(commandBuffer, rasterizationStream);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkConservativeRasterizationModeEXT, void> vkCmdSetConservativeRasterizationModeEXT_ptr;
		public static void vkCmdSetConservativeRasterizationModeEXT(VkCommandBuffer commandBuffer, VkConservativeRasterizationModeEXT conservativeRasterizationMode)
			=> vkCmdSetConservativeRasterizationModeEXT_ptr(commandBuffer, conservativeRasterizationMode);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, float, void> vkCmdSetExtraPrimitiveOverestimationSizeEXT_ptr;
		public static void vkCmdSetExtraPrimitiveOverestimationSizeEXT(VkCommandBuffer commandBuffer, float extraPrimitiveOverestimationSize)
			=> vkCmdSetExtraPrimitiveOverestimationSizeEXT_ptr(commandBuffer, extraPrimitiveOverestimationSize);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void> vkCmdSetDepthClipEnableEXT_ptr;
		public static void vkCmdSetDepthClipEnableEXT(VkCommandBuffer commandBuffer, VkBool32 depthClipEnable)
			=> vkCmdSetDepthClipEnableEXT_ptr(commandBuffer, depthClipEnable);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void> vkCmdSetSampleLocationsEnableEXT_ptr;
		public static void vkCmdSetSampleLocationsEnableEXT(VkCommandBuffer commandBuffer, VkBool32 sampleLocationsEnable)
			=> vkCmdSetSampleLocationsEnableEXT_ptr(commandBuffer, sampleLocationsEnable);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkColorBlendAdvancedEXT*, void> vkCmdSetColorBlendAdvancedEXT_ptr;
		public static void vkCmdSetColorBlendAdvancedEXT(VkCommandBuffer commandBuffer, uint firstAttachment, uint attachmentCount, VkColorBlendAdvancedEXT* pColorBlendAdvanced)
			=> vkCmdSetColorBlendAdvancedEXT_ptr(commandBuffer, firstAttachment, attachmentCount, pColorBlendAdvanced);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkProvokingVertexModeEXT, void> vkCmdSetProvokingVertexModeEXT_ptr;
		public static void vkCmdSetProvokingVertexModeEXT(VkCommandBuffer commandBuffer, VkProvokingVertexModeEXT provokingVertexMode)
			=> vkCmdSetProvokingVertexModeEXT_ptr(commandBuffer, provokingVertexMode);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkLineRasterizationMode, void> vkCmdSetLineRasterizationModeEXT_ptr;
		public static void vkCmdSetLineRasterizationModeEXT(VkCommandBuffer commandBuffer, VkLineRasterizationMode lineRasterizationMode)
			=> vkCmdSetLineRasterizationModeEXT_ptr(commandBuffer, lineRasterizationMode);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void> vkCmdSetLineStippleEnableEXT_ptr;
		public static void vkCmdSetLineStippleEnableEXT(VkCommandBuffer commandBuffer, VkBool32 stippledLineEnable)
			=> vkCmdSetLineStippleEnableEXT_ptr(commandBuffer, stippledLineEnable);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void> vkCmdSetDepthClipNegativeOneToOneEXT_ptr;
		public static void vkCmdSetDepthClipNegativeOneToOneEXT(VkCommandBuffer commandBuffer, VkBool32 negativeOneToOne)
			=> vkCmdSetDepthClipNegativeOneToOneEXT_ptr(commandBuffer, negativeOneToOne);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void> vkCmdSetViewportWScalingEnableNV_ptr;
		public static void vkCmdSetViewportWScalingEnableNV(VkCommandBuffer commandBuffer, VkBool32 viewportWScalingEnable)
			=> vkCmdSetViewportWScalingEnableNV_ptr(commandBuffer, viewportWScalingEnable);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkViewportSwizzleNV*, void> vkCmdSetViewportSwizzleNV_ptr;
		public static void vkCmdSetViewportSwizzleNV(VkCommandBuffer commandBuffer, uint firstViewport, uint viewportCount, VkViewportSwizzleNV* pViewportSwizzles)
			=> vkCmdSetViewportSwizzleNV_ptr(commandBuffer, firstViewport, viewportCount, pViewportSwizzles);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void> vkCmdSetCoverageToColorEnableNV_ptr;
		public static void vkCmdSetCoverageToColorEnableNV(VkCommandBuffer commandBuffer, VkBool32 coverageToColorEnable)
			=> vkCmdSetCoverageToColorEnableNV_ptr(commandBuffer, coverageToColorEnable);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, void> vkCmdSetCoverageToColorLocationNV_ptr;
		public static void vkCmdSetCoverageToColorLocationNV(VkCommandBuffer commandBuffer, uint coverageToColorLocation)
			=> vkCmdSetCoverageToColorLocationNV_ptr(commandBuffer, coverageToColorLocation);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCoverageModulationModeNV, void> vkCmdSetCoverageModulationModeNV_ptr;
		public static void vkCmdSetCoverageModulationModeNV(VkCommandBuffer commandBuffer, VkCoverageModulationModeNV coverageModulationMode)
			=> vkCmdSetCoverageModulationModeNV_ptr(commandBuffer, coverageModulationMode);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void> vkCmdSetCoverageModulationTableEnableNV_ptr;
		public static void vkCmdSetCoverageModulationTableEnableNV(VkCommandBuffer commandBuffer, VkBool32 coverageModulationTableEnable)
			=> vkCmdSetCoverageModulationTableEnableNV_ptr(commandBuffer, coverageModulationTableEnable);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, float*, void> vkCmdSetCoverageModulationTableNV_ptr;
		public static void vkCmdSetCoverageModulationTableNV(VkCommandBuffer commandBuffer, uint coverageModulationTableCount, float* pCoverageModulationTable)
			=> vkCmdSetCoverageModulationTableNV_ptr(commandBuffer, coverageModulationTableCount, pCoverageModulationTable);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void> vkCmdSetShadingRateImageEnableNV_ptr;
		public static void vkCmdSetShadingRateImageEnableNV(VkCommandBuffer commandBuffer, VkBool32 shadingRateImageEnable)
			=> vkCmdSetShadingRateImageEnableNV_ptr(commandBuffer, shadingRateImageEnable);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void> vkCmdSetRepresentativeFragmentTestEnableNV_ptr;
		public static void vkCmdSetRepresentativeFragmentTestEnableNV(VkCommandBuffer commandBuffer, VkBool32 representativeFragmentTestEnable)
			=> vkCmdSetRepresentativeFragmentTestEnableNV_ptr(commandBuffer, representativeFragmentTestEnable);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCoverageReductionModeNV, void> vkCmdSetCoverageReductionModeNV_ptr;
		public static void vkCmdSetCoverageReductionModeNV(VkCommandBuffer commandBuffer, VkCoverageReductionModeNV coverageReductionMode)
			=> vkCmdSetCoverageReductionModeNV_ptr(commandBuffer, coverageReductionMode);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkTensorCreateInfoARM*, VkAllocationCallbacks*, VkTensorARM*, VkResult> vkCreateTensorARM_ptr;
		public static VkResult vkCreateTensorARM(VkDevice device, VkTensorCreateInfoARM* pCreateInfo, VkAllocationCallbacks* pAllocator, VkTensorARM* pTensor)
			=> vkCreateTensorARM_ptr(device, pCreateInfo, pAllocator, pTensor);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkTensorARM, VkAllocationCallbacks*, void> vkDestroyTensorARM_ptr;
		public static void vkDestroyTensorARM(VkDevice device, VkTensorARM tensor, VkAllocationCallbacks* pAllocator)
			=> vkDestroyTensorARM_ptr(device, tensor, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkTensorViewCreateInfoARM*, VkAllocationCallbacks*, VkTensorViewARM*, VkResult> vkCreateTensorViewARM_ptr;
		public static VkResult vkCreateTensorViewARM(VkDevice device, VkTensorViewCreateInfoARM* pCreateInfo, VkAllocationCallbacks* pAllocator, VkTensorViewARM* pView)
			=> vkCreateTensorViewARM_ptr(device, pCreateInfo, pAllocator, pView);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkTensorViewARM, VkAllocationCallbacks*, void> vkDestroyTensorViewARM_ptr;
		public static void vkDestroyTensorViewARM(VkDevice device, VkTensorViewARM tensorView, VkAllocationCallbacks* pAllocator)
			=> vkDestroyTensorViewARM_ptr(device, tensorView, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkTensorMemoryRequirementsInfoARM*, VkMemoryRequirements2*, void> vkGetTensorMemoryRequirementsARM_ptr;
		public static void vkGetTensorMemoryRequirementsARM(VkDevice device, VkTensorMemoryRequirementsInfoARM* pInfo, VkMemoryRequirements2* pMemoryRequirements)
			=> vkGetTensorMemoryRequirementsARM_ptr(device, pInfo, pMemoryRequirements);

		private static delegate* unmanaged[Cdecl]<VkDevice, uint, VkBindTensorMemoryInfoARM*, VkResult> vkBindTensorMemoryARM_ptr;
		public static VkResult vkBindTensorMemoryARM(VkDevice device, uint bindInfoCount, VkBindTensorMemoryInfoARM* pBindInfos)
			=> vkBindTensorMemoryARM_ptr(device, bindInfoCount, pBindInfos);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDeviceTensorMemoryRequirementsARM*, VkMemoryRequirements2*, void> vkGetDeviceTensorMemoryRequirementsARM_ptr;
		public static void vkGetDeviceTensorMemoryRequirementsARM(VkDevice device, VkDeviceTensorMemoryRequirementsARM* pInfo, VkMemoryRequirements2* pMemoryRequirements)
			=> vkGetDeviceTensorMemoryRequirementsARM_ptr(device, pInfo, pMemoryRequirements);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCopyTensorInfoARM*, void> vkCmdCopyTensorARM_ptr;
		public static void vkCmdCopyTensorARM(VkCommandBuffer commandBuffer, VkCopyTensorInfoARM* pCopyTensorInfo)
			=> vkCmdCopyTensorARM_ptr(commandBuffer, pCopyTensorInfo);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceExternalTensorInfoARM*, VkExternalTensorPropertiesARM*, void> vkGetPhysicalDeviceExternalTensorPropertiesARM_ptr;
		public static void vkGetPhysicalDeviceExternalTensorPropertiesARM(VkPhysicalDevice physicalDevice, VkPhysicalDeviceExternalTensorInfoARM* pExternalTensorInfo, VkExternalTensorPropertiesARM* pExternalTensorProperties)
			=> vkGetPhysicalDeviceExternalTensorPropertiesARM_ptr(physicalDevice, pExternalTensorInfo, pExternalTensorProperties);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkTensorCaptureDescriptorDataInfoARM*, void*, VkResult> vkGetTensorOpaqueCaptureDescriptorDataARM_ptr;
		public static VkResult vkGetTensorOpaqueCaptureDescriptorDataARM(VkDevice device, VkTensorCaptureDescriptorDataInfoARM* pInfo, void* pData)
			=> vkGetTensorOpaqueCaptureDescriptorDataARM_ptr(device, pInfo, pData);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkTensorViewCaptureDescriptorDataInfoARM*, void*, VkResult> vkGetTensorViewOpaqueCaptureDescriptorDataARM_ptr;
		public static VkResult vkGetTensorViewOpaqueCaptureDescriptorDataARM(VkDevice device, VkTensorViewCaptureDescriptorDataInfoARM* pInfo, void* pData)
			=> vkGetTensorViewOpaqueCaptureDescriptorDataARM_ptr(device, pInfo, pData);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkShaderModule, VkShaderModuleIdentifierEXT*, void> vkGetShaderModuleIdentifierEXT_ptr;
		public static void vkGetShaderModuleIdentifierEXT(VkDevice device, VkShaderModule shaderModule, VkShaderModuleIdentifierEXT* pIdentifier)
			=> vkGetShaderModuleIdentifierEXT_ptr(device, shaderModule, pIdentifier);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkShaderModuleCreateInfo*, VkShaderModuleIdentifierEXT*, void> vkGetShaderModuleCreateInfoIdentifierEXT_ptr;
		public static void vkGetShaderModuleCreateInfoIdentifierEXT(VkDevice device, VkShaderModuleCreateInfo* pCreateInfo, VkShaderModuleIdentifierEXT* pIdentifier)
			=> vkGetShaderModuleCreateInfoIdentifierEXT_ptr(device, pCreateInfo, pIdentifier);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkOpticalFlowImageFormatInfoNV*, uint*, VkOpticalFlowImageFormatPropertiesNV*, VkResult> vkGetPhysicalDeviceOpticalFlowImageFormatsNV_ptr;
		public static VkResult vkGetPhysicalDeviceOpticalFlowImageFormatsNV(VkPhysicalDevice physicalDevice, VkOpticalFlowImageFormatInfoNV* pOpticalFlowImageFormatInfo, uint* pFormatCount, VkOpticalFlowImageFormatPropertiesNV* pImageFormatProperties)
			=> vkGetPhysicalDeviceOpticalFlowImageFormatsNV_ptr(physicalDevice, pOpticalFlowImageFormatInfo, pFormatCount, pImageFormatProperties);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkOpticalFlowSessionCreateInfoNV*, VkAllocationCallbacks*, VkOpticalFlowSessionNV*, VkResult> vkCreateOpticalFlowSessionNV_ptr;
		public static VkResult vkCreateOpticalFlowSessionNV(VkDevice device, VkOpticalFlowSessionCreateInfoNV* pCreateInfo, VkAllocationCallbacks* pAllocator, VkOpticalFlowSessionNV* pSession)
			=> vkCreateOpticalFlowSessionNV_ptr(device, pCreateInfo, pAllocator, pSession);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkOpticalFlowSessionNV, VkAllocationCallbacks*, void> vkDestroyOpticalFlowSessionNV_ptr;
		public static void vkDestroyOpticalFlowSessionNV(VkDevice device, VkOpticalFlowSessionNV session, VkAllocationCallbacks* pAllocator)
			=> vkDestroyOpticalFlowSessionNV_ptr(device, session, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkOpticalFlowSessionNV, VkOpticalFlowSessionBindingPointNV, VkImageView, VkImageLayout, VkResult> vkBindOpticalFlowSessionImageNV_ptr;
		public static VkResult vkBindOpticalFlowSessionImageNV(VkDevice device, VkOpticalFlowSessionNV session, VkOpticalFlowSessionBindingPointNV bindingPoint, VkImageView view, VkImageLayout layout)
			=> vkBindOpticalFlowSessionImageNV_ptr(device, session, bindingPoint, view, layout);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkOpticalFlowSessionNV, VkOpticalFlowExecuteInfoNV*, void> vkCmdOpticalFlowExecuteNV_ptr;
		public static void vkCmdOpticalFlowExecuteNV(VkCommandBuffer commandBuffer, VkOpticalFlowSessionNV session, VkOpticalFlowExecuteInfoNV* pExecuteInfo)
			=> vkCmdOpticalFlowExecuteNV_ptr(commandBuffer, session, pExecuteInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkAntiLagDataAMD*, void> vkAntiLagUpdateAMD_ptr;
		public static void vkAntiLagUpdateAMD(VkDevice device, VkAntiLagDataAMD* pData)
			=> vkAntiLagUpdateAMD_ptr(device, pData);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkSwapchainKHR, VkPresentWait2InfoKHR*, VkResult> vkWaitForPresent2KHR_ptr;
		public static VkResult vkWaitForPresent2KHR(VkDevice device, VkSwapchainKHR swapchain, VkPresentWait2InfoKHR* pPresentWait2Info)
			=> vkWaitForPresent2KHR_ptr(device, swapchain, pPresentWait2Info);

		private static delegate* unmanaged[Cdecl]<VkDevice, uint, VkShaderCreateInfoEXT*, VkAllocationCallbacks*, VkShaderEXT*, VkResult> vkCreateShadersEXT_ptr;
		public static VkResult vkCreateShadersEXT(VkDevice device, uint createInfoCount, VkShaderCreateInfoEXT* pCreateInfos, VkAllocationCallbacks* pAllocator, VkShaderEXT* pShaders)
			=> vkCreateShadersEXT_ptr(device, createInfoCount, pCreateInfos, pAllocator, pShaders);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkShaderEXT, VkAllocationCallbacks*, void> vkDestroyShaderEXT_ptr;
		public static void vkDestroyShaderEXT(VkDevice device, VkShaderEXT shader, VkAllocationCallbacks* pAllocator)
			=> vkDestroyShaderEXT_ptr(device, shader, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkShaderEXT, UIntPtr*, void*, VkResult> vkGetShaderBinaryDataEXT_ptr;
		public static VkResult vkGetShaderBinaryDataEXT(VkDevice device, VkShaderEXT shader, UIntPtr* pDataSize, void* pData)
			=> vkGetShaderBinaryDataEXT_ptr(device, shader, pDataSize, pData);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkShaderStageFlags*, VkShaderEXT*, void> vkCmdBindShadersEXT_ptr;
		public static void vkCmdBindShadersEXT(VkCommandBuffer commandBuffer, uint stageCount, VkShaderStageFlags* pStages, VkShaderEXT* pShaders)
			=> vkCmdBindShadersEXT_ptr(commandBuffer, stageCount, pStages, pShaders);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDepthClampModeEXT, VkDepthClampRangeEXT*, void> vkCmdSetDepthClampRangeEXT_ptr;
		public static void vkCmdSetDepthClampRangeEXT(VkCommandBuffer commandBuffer, VkDepthClampModeEXT depthClampMode, VkDepthClampRangeEXT* pDepthClampRange)
			=> vkCmdSetDepthClampRangeEXT_ptr(commandBuffer, depthClampMode, pDepthClampRange);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkPipelineBinaryCreateInfoKHR*, VkAllocationCallbacks*, VkPipelineBinaryHandlesInfoKHR*, VkResult> vkCreatePipelineBinariesKHR_ptr;
		public static VkResult vkCreatePipelineBinariesKHR(VkDevice device, VkPipelineBinaryCreateInfoKHR* pCreateInfo, VkAllocationCallbacks* pAllocator, VkPipelineBinaryHandlesInfoKHR* pBinaries)
			=> vkCreatePipelineBinariesKHR_ptr(device, pCreateInfo, pAllocator, pBinaries);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkPipelineBinaryKHR, VkAllocationCallbacks*, void> vkDestroyPipelineBinaryKHR_ptr;
		public static void vkDestroyPipelineBinaryKHR(VkDevice device, VkPipelineBinaryKHR pipelineBinary, VkAllocationCallbacks* pAllocator)
			=> vkDestroyPipelineBinaryKHR_ptr(device, pipelineBinary, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkPipelineCreateInfoKHR*, VkPipelineBinaryKeyKHR*, VkResult> vkGetPipelineKeyKHR_ptr;
		public static VkResult vkGetPipelineKeyKHR(VkDevice device, VkPipelineCreateInfoKHR* pPipelineCreateInfo, VkPipelineBinaryKeyKHR* pPipelineKey)
			=> vkGetPipelineKeyKHR_ptr(device, pPipelineCreateInfo, pPipelineKey);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkPipelineBinaryDataInfoKHR*, VkPipelineBinaryKeyKHR*, UIntPtr*, void*, VkResult> vkGetPipelineBinaryDataKHR_ptr;
		public static VkResult vkGetPipelineBinaryDataKHR(VkDevice device, VkPipelineBinaryDataInfoKHR* pInfo, VkPipelineBinaryKeyKHR* pPipelineBinaryKey, UIntPtr* pPipelineBinaryDataSize, void* pPipelineBinaryData)
			=> vkGetPipelineBinaryDataKHR_ptr(device, pInfo, pPipelineBinaryKey, pPipelineBinaryDataSize, pPipelineBinaryData);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkReleaseCapturedPipelineDataInfoKHR*, VkAllocationCallbacks*, VkResult> vkReleaseCapturedPipelineDataKHR_ptr;
		public static VkResult vkReleaseCapturedPipelineDataKHR(VkDevice device, VkReleaseCapturedPipelineDataInfoKHR* pInfo, VkAllocationCallbacks* pAllocator)
			=> vkReleaseCapturedPipelineDataKHR_ptr(device, pInfo, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkFramebuffer, uint*, VkTilePropertiesQCOM*, VkResult> vkGetFramebufferTilePropertiesQCOM_ptr;
		public static VkResult vkGetFramebufferTilePropertiesQCOM(VkDevice device, VkFramebuffer framebuffer, uint* pPropertiesCount, VkTilePropertiesQCOM* pProperties)
			=> vkGetFramebufferTilePropertiesQCOM_ptr(device, framebuffer, pPropertiesCount, pProperties);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkRenderingInfo*, VkTilePropertiesQCOM*, VkResult> vkGetDynamicRenderingTilePropertiesQCOM_ptr;
		public static VkResult vkGetDynamicRenderingTilePropertiesQCOM(VkDevice device, VkRenderingInfo* pRenderingInfo, VkTilePropertiesQCOM* pProperties)
			=> vkGetDynamicRenderingTilePropertiesQCOM_ptr(device, pRenderingInfo, pProperties);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkSemaphoreSciSyncPoolCreateInfoNV*, VkAllocationCallbacks*, VkSemaphoreSciSyncPoolNV*, VkResult> vkCreateSemaphoreSciSyncPoolNV_ptr;
		public static VkResult vkCreateSemaphoreSciSyncPoolNV(VkDevice device, VkSemaphoreSciSyncPoolCreateInfoNV* pCreateInfo, VkAllocationCallbacks* pAllocator, VkSemaphoreSciSyncPoolNV* pSemaphorePool)
			=> vkCreateSemaphoreSciSyncPoolNV_ptr(device, pCreateInfo, pAllocator, pSemaphorePool);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkSemaphoreSciSyncPoolNV, VkAllocationCallbacks*, void> vkDestroySemaphoreSciSyncPoolNV_ptr;
		public static void vkDestroySemaphoreSciSyncPoolNV(VkDevice device, VkSemaphoreSciSyncPoolNV semaphorePool, VkAllocationCallbacks* pAllocator)
			=> vkDestroySemaphoreSciSyncPoolNV_ptr(device, semaphorePool, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint*, VkCooperativeVectorPropertiesNV*, VkResult> vkGetPhysicalDeviceCooperativeVectorPropertiesNV_ptr;
		public static VkResult vkGetPhysicalDeviceCooperativeVectorPropertiesNV(VkPhysicalDevice physicalDevice, uint* pPropertyCount, VkCooperativeVectorPropertiesNV* pProperties)
			=> vkGetPhysicalDeviceCooperativeVectorPropertiesNV_ptr(physicalDevice, pPropertyCount, pProperties);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkConvertCooperativeVectorMatrixInfoNV*, VkResult> vkConvertCooperativeVectorMatrixNV_ptr;
		public static VkResult vkConvertCooperativeVectorMatrixNV(VkDevice device, VkConvertCooperativeVectorMatrixInfoNV* pInfo)
			=> vkConvertCooperativeVectorMatrixNV_ptr(device, pInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkConvertCooperativeVectorMatrixInfoNV*, void> vkCmdConvertCooperativeVectorMatrixNV_ptr;
		public static void vkCmdConvertCooperativeVectorMatrixNV(VkCommandBuffer commandBuffer, uint infoCount, VkConvertCooperativeVectorMatrixInfoNV* pInfos)
			=> vkCmdConvertCooperativeVectorMatrixNV_ptr(commandBuffer, infoCount, pInfos);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkSwapchainKHR, VkLatencySleepModeInfoNV*, VkResult> vkSetLatencySleepModeNV_ptr;
		public static VkResult vkSetLatencySleepModeNV(VkDevice device, VkSwapchainKHR swapchain, VkLatencySleepModeInfoNV* pSleepModeInfo)
			=> vkSetLatencySleepModeNV_ptr(device, swapchain, pSleepModeInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkSwapchainKHR, VkLatencySleepInfoNV*, VkResult> vkLatencySleepNV_ptr;
		public static VkResult vkLatencySleepNV(VkDevice device, VkSwapchainKHR swapchain, VkLatencySleepInfoNV* pSleepInfo)
			=> vkLatencySleepNV_ptr(device, swapchain, pSleepInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkSwapchainKHR, VkSetLatencyMarkerInfoNV*, void> vkSetLatencyMarkerNV_ptr;
		public static void vkSetLatencyMarkerNV(VkDevice device, VkSwapchainKHR swapchain, VkSetLatencyMarkerInfoNV* pLatencyMarkerInfo)
			=> vkSetLatencyMarkerNV_ptr(device, swapchain, pLatencyMarkerInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkSwapchainKHR, VkGetLatencyMarkerInfoNV*, void> vkGetLatencyTimingsNV_ptr;
		public static void vkGetLatencyTimingsNV(VkDevice device, VkSwapchainKHR swapchain, VkGetLatencyMarkerInfoNV* pLatencyMarkerInfo)
			=> vkGetLatencyTimingsNV_ptr(device, swapchain, pLatencyMarkerInfo);

		private static delegate* unmanaged[Cdecl]<VkQueue, VkOutOfBandQueueTypeInfoNV*, void> vkQueueNotifyOutOfBandNV_ptr;
		public static void vkQueueNotifyOutOfBandNV(VkQueue queue, VkOutOfBandQueueTypeInfoNV* pQueueTypeInfo)
			=> vkQueueNotifyOutOfBandNV_ptr(queue, pQueueTypeInfo);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint*, VkCooperativeMatrixPropertiesKHR*, VkResult> vkGetPhysicalDeviceCooperativeMatrixPropertiesKHR_ptr;
		public static VkResult vkGetPhysicalDeviceCooperativeMatrixPropertiesKHR(VkPhysicalDevice physicalDevice, uint* pPropertyCount, VkCooperativeMatrixPropertiesKHR* pProperties)
			=> vkGetPhysicalDeviceCooperativeMatrixPropertiesKHR_ptr(physicalDevice, pPropertyCount, pProperties);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDeferredOperationKHR, VkPipelineCache, uint, VkDataGraphPipelineCreateInfoARM*, VkAllocationCallbacks*, VkPipeline*, VkResult> vkCreateDataGraphPipelinesARM_ptr;
		public static VkResult vkCreateDataGraphPipelinesARM(VkDevice device, VkDeferredOperationKHR deferredOperation, VkPipelineCache pipelineCache, uint createInfoCount, VkDataGraphPipelineCreateInfoARM* pCreateInfos, VkAllocationCallbacks* pAllocator, VkPipeline* pPipelines)
			=> vkCreateDataGraphPipelinesARM_ptr(device, deferredOperation, pipelineCache, createInfoCount, pCreateInfos, pAllocator, pPipelines);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDataGraphPipelineSessionCreateInfoARM*, VkAllocationCallbacks*, VkDataGraphPipelineSessionARM*, VkResult> vkCreateDataGraphPipelineSessionARM_ptr;
		public static VkResult vkCreateDataGraphPipelineSessionARM(VkDevice device, VkDataGraphPipelineSessionCreateInfoARM* pCreateInfo, VkAllocationCallbacks* pAllocator, VkDataGraphPipelineSessionARM* pSession)
			=> vkCreateDataGraphPipelineSessionARM_ptr(device, pCreateInfo, pAllocator, pSession);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDataGraphPipelineSessionBindPointRequirementsInfoARM*, uint*, VkDataGraphPipelineSessionBindPointRequirementARM*, VkResult> vkGetDataGraphPipelineSessionBindPointRequirementsARM_ptr;
		public static VkResult vkGetDataGraphPipelineSessionBindPointRequirementsARM(VkDevice device, VkDataGraphPipelineSessionBindPointRequirementsInfoARM* pInfo, uint* pBindPointRequirementCount, VkDataGraphPipelineSessionBindPointRequirementARM* pBindPointRequirements)
			=> vkGetDataGraphPipelineSessionBindPointRequirementsARM_ptr(device, pInfo, pBindPointRequirementCount, pBindPointRequirements);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDataGraphPipelineSessionMemoryRequirementsInfoARM*, VkMemoryRequirements2*, void> vkGetDataGraphPipelineSessionMemoryRequirementsARM_ptr;
		public static void vkGetDataGraphPipelineSessionMemoryRequirementsARM(VkDevice device, VkDataGraphPipelineSessionMemoryRequirementsInfoARM* pInfo, VkMemoryRequirements2* pMemoryRequirements)
			=> vkGetDataGraphPipelineSessionMemoryRequirementsARM_ptr(device, pInfo, pMemoryRequirements);

		private static delegate* unmanaged[Cdecl]<VkDevice, uint, VkBindDataGraphPipelineSessionMemoryInfoARM*, VkResult> vkBindDataGraphPipelineSessionMemoryARM_ptr;
		public static VkResult vkBindDataGraphPipelineSessionMemoryARM(VkDevice device, uint bindInfoCount, VkBindDataGraphPipelineSessionMemoryInfoARM* pBindInfos)
			=> vkBindDataGraphPipelineSessionMemoryARM_ptr(device, bindInfoCount, pBindInfos);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDataGraphPipelineSessionARM, VkAllocationCallbacks*, void> vkDestroyDataGraphPipelineSessionARM_ptr;
		public static void vkDestroyDataGraphPipelineSessionARM(VkDevice device, VkDataGraphPipelineSessionARM session, VkAllocationCallbacks* pAllocator)
			=> vkDestroyDataGraphPipelineSessionARM_ptr(device, session, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDataGraphPipelineSessionARM, VkDataGraphPipelineDispatchInfoARM*, void> vkCmdDispatchDataGraphARM_ptr;
		public static void vkCmdDispatchDataGraphARM(VkCommandBuffer commandBuffer, VkDataGraphPipelineSessionARM session, VkDataGraphPipelineDispatchInfoARM* pInfo)
			=> vkCmdDispatchDataGraphARM_ptr(commandBuffer, session, pInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDataGraphPipelineInfoARM*, uint*, VkDataGraphPipelinePropertyARM*, VkResult> vkGetDataGraphPipelineAvailablePropertiesARM_ptr;
		public static VkResult vkGetDataGraphPipelineAvailablePropertiesARM(VkDevice device, VkDataGraphPipelineInfoARM* pPipelineInfo, uint* pPropertiesCount, VkDataGraphPipelinePropertyARM* pProperties)
			=> vkGetDataGraphPipelineAvailablePropertiesARM_ptr(device, pPipelineInfo, pPropertiesCount, pProperties);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDataGraphPipelineInfoARM*, uint, VkDataGraphPipelinePropertyQueryResultARM*, VkResult> vkGetDataGraphPipelinePropertiesARM_ptr;
		public static VkResult vkGetDataGraphPipelinePropertiesARM(VkDevice device, VkDataGraphPipelineInfoARM* pPipelineInfo, uint propertiesCount, VkDataGraphPipelinePropertyQueryResultARM* pProperties)
			=> vkGetDataGraphPipelinePropertiesARM_ptr(device, pPipelineInfo, propertiesCount, pProperties);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint, uint*, VkQueueFamilyDataGraphPropertiesARM*, VkResult> vkGetPhysicalDeviceQueueFamilyDataGraphPropertiesARM_ptr;
		public static VkResult vkGetPhysicalDeviceQueueFamilyDataGraphPropertiesARM(VkPhysicalDevice physicalDevice, uint queueFamilyIndex, uint* pQueueFamilyDataGraphPropertyCount, VkQueueFamilyDataGraphPropertiesARM* pQueueFamilyDataGraphProperties)
			=> vkGetPhysicalDeviceQueueFamilyDataGraphPropertiesARM_ptr(physicalDevice, queueFamilyIndex, pQueueFamilyDataGraphPropertyCount, pQueueFamilyDataGraphProperties);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceQueueFamilyDataGraphProcessingEngineInfoARM*, VkQueueFamilyDataGraphProcessingEnginePropertiesARM*, void> vkGetPhysicalDeviceQueueFamilyDataGraphProcessingEnginePropertiesARM_ptr;
		public static void vkGetPhysicalDeviceQueueFamilyDataGraphProcessingEnginePropertiesARM(VkPhysicalDevice physicalDevice, VkPhysicalDeviceQueueFamilyDataGraphProcessingEngineInfoARM* pQueueFamilyDataGraphProcessingEngineInfo, VkQueueFamilyDataGraphProcessingEnginePropertiesARM* pQueueFamilyDataGraphProcessingEngineProperties)
			=> vkGetPhysicalDeviceQueueFamilyDataGraphProcessingEnginePropertiesARM_ptr(physicalDevice, pQueueFamilyDataGraphProcessingEngineInfo, pQueueFamilyDataGraphProcessingEngineProperties);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint, VkQueueFamilyDataGraphPropertiesARM*, VkBaseOutStructure*, VkResult> vkGetPhysicalDeviceQueueFamilyDataGraphEngineOperationPropertiesARM_ptr;
		public static VkResult vkGetPhysicalDeviceQueueFamilyDataGraphEngineOperationPropertiesARM(VkPhysicalDevice physicalDevice, uint queueFamilyIndex, VkQueueFamilyDataGraphPropertiesARM* pQueueFamilyDataGraphProperties, VkBaseOutStructure* pProperties)
			=> vkGetPhysicalDeviceQueueFamilyDataGraphEngineOperationPropertiesARM_ptr(physicalDevice, queueFamilyIndex, pQueueFamilyDataGraphProperties, pProperties);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkImageAspectFlags, void> vkCmdSetAttachmentFeedbackLoopEnableEXT_ptr;
		public static void vkCmdSetAttachmentFeedbackLoopEnableEXT(VkCommandBuffer commandBuffer, VkImageAspectFlags aspectMask)
			=> vkCmdSetAttachmentFeedbackLoopEnableEXT_ptr(commandBuffer, aspectMask);

		private static delegate* unmanaged[Cdecl]<VkDevice, IntPtr, VkScreenBufferPropertiesQNX*, VkResult> vkGetScreenBufferPropertiesQNX_ptr;
		public static VkResult vkGetScreenBufferPropertiesQNX(VkDevice device, IntPtr buffer, VkScreenBufferPropertiesQNX* pProperties)
			=> vkGetScreenBufferPropertiesQNX_ptr(device, buffer, pProperties);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkSetDescriptorBufferOffsetsInfoEXT*, void> vkCmdSetDescriptorBufferOffsets2EXT_ptr;
		public static void vkCmdSetDescriptorBufferOffsets2EXT(VkCommandBuffer commandBuffer, VkSetDescriptorBufferOffsetsInfoEXT* pSetDescriptorBufferOffsetsInfo)
			=> vkCmdSetDescriptorBufferOffsets2EXT_ptr(commandBuffer, pSetDescriptorBufferOffsetsInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBindDescriptorBufferEmbeddedSamplersInfoEXT*, void> vkCmdBindDescriptorBufferEmbeddedSamplers2EXT_ptr;
		public static void vkCmdBindDescriptorBufferEmbeddedSamplers2EXT(VkCommandBuffer commandBuffer, VkBindDescriptorBufferEmbeddedSamplersInfoEXT* pBindDescriptorBufferEmbeddedSamplersInfo)
			=> vkCmdBindDescriptorBufferEmbeddedSamplers2EXT_ptr(commandBuffer, pBindDescriptorBufferEmbeddedSamplersInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkTileMemoryBindInfoQCOM*, void> vkCmdBindTileMemoryQCOM_ptr;
		public static void vkCmdBindTileMemoryQCOM(VkCommandBuffer commandBuffer, VkTileMemoryBindInfoQCOM* pTileMemoryBindInfo)
			=> vkCmdBindTileMemoryQCOM_ptr(commandBuffer, pTileMemoryBindInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCopyMemoryIndirectInfoKHR*, void> vkCmdCopyMemoryIndirectKHR_ptr;
		public static void vkCmdCopyMemoryIndirectKHR(VkCommandBuffer commandBuffer, VkCopyMemoryIndirectInfoKHR* pCopyMemoryIndirectInfo)
			=> vkCmdCopyMemoryIndirectKHR_ptr(commandBuffer, pCopyMemoryIndirectInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCopyMemoryToImageIndirectInfoKHR*, void> vkCmdCopyMemoryToImageIndirectKHR_ptr;
		public static void vkCmdCopyMemoryToImageIndirectKHR(VkCommandBuffer commandBuffer, VkCopyMemoryToImageIndirectInfoKHR* pCopyMemoryToImageIndirectInfo)
			=> vkCmdCopyMemoryToImageIndirectKHR_ptr(commandBuffer, pCopyMemoryToImageIndirectInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDecompressMemoryInfoEXT*, void> vkCmdDecompressMemoryEXT_ptr;
		public static void vkCmdDecompressMemoryEXT(VkCommandBuffer commandBuffer, VkDecompressMemoryInfoEXT* pDecompressMemoryInfoEXT)
			=> vkCmdDecompressMemoryEXT_ptr(commandBuffer, pDecompressMemoryInfoEXT);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, ulong, ulong, ulong, uint, uint, void> vkCmdDecompressMemoryIndirectCountEXT_ptr;
		public static void vkCmdDecompressMemoryIndirectCountEXT(VkCommandBuffer commandBuffer, ulong decompressionMethod, ulong indirectCommandsAddress, ulong indirectCommandsCountAddress, uint maxDecompressionCount, uint stride)
			=> vkCmdDecompressMemoryIndirectCountEXT_ptr(commandBuffer, decompressionMethod, indirectCommandsAddress, indirectCommandsCountAddress, maxDecompressionCount, stride);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkExternalComputeQueueCreateInfoNV*, VkAllocationCallbacks*, VkExternalComputeQueueNV*, VkResult> vkCreateExternalComputeQueueNV_ptr;
		public static VkResult vkCreateExternalComputeQueueNV(VkDevice device, VkExternalComputeQueueCreateInfoNV* pCreateInfo, VkAllocationCallbacks* pAllocator, VkExternalComputeQueueNV* pExternalQueue)
			=> vkCreateExternalComputeQueueNV_ptr(device, pCreateInfo, pAllocator, pExternalQueue);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkExternalComputeQueueNV, VkAllocationCallbacks*, void> vkDestroyExternalComputeQueueNV_ptr;
		public static void vkDestroyExternalComputeQueueNV(VkDevice device, VkExternalComputeQueueNV externalQueue, VkAllocationCallbacks* pAllocator)
			=> vkDestroyExternalComputeQueueNV_ptr(device, externalQueue, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkExternalComputeQueueNV, VkExternalComputeQueueDataParamsNV*, void*, void> vkGetExternalComputeQueueDataNV_ptr;
		public static void vkGetExternalComputeQueueDataNV(VkExternalComputeQueueNV externalQueue, VkExternalComputeQueueDataParamsNV* vkParams, void* pData)
			=> vkGetExternalComputeQueueDataNV_ptr(externalQueue, vkParams, pData);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkClusterAccelerationStructureInputInfoNV*, VkAccelerationStructureBuildSizesInfoKHR*, void> vkGetClusterAccelerationStructureBuildSizesNV_ptr;
		public static void vkGetClusterAccelerationStructureBuildSizesNV(VkDevice device, VkClusterAccelerationStructureInputInfoNV* pInfo, VkAccelerationStructureBuildSizesInfoKHR* pSizeInfo)
			=> vkGetClusterAccelerationStructureBuildSizesNV_ptr(device, pInfo, pSizeInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkClusterAccelerationStructureCommandsInfoNV*, void> vkCmdBuildClusterAccelerationStructureIndirectNV_ptr;
		public static void vkCmdBuildClusterAccelerationStructureIndirectNV(VkCommandBuffer commandBuffer, VkClusterAccelerationStructureCommandsInfoNV* pCommandInfos)
			=> vkCmdBuildClusterAccelerationStructureIndirectNV_ptr(commandBuffer, pCommandInfos);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkPartitionedAccelerationStructureInstancesInputNV*, VkAccelerationStructureBuildSizesInfoKHR*, void> vkGetPartitionedAccelerationStructuresBuildSizesNV_ptr;
		public static void vkGetPartitionedAccelerationStructuresBuildSizesNV(VkDevice device, VkPartitionedAccelerationStructureInstancesInputNV* pInfo, VkAccelerationStructureBuildSizesInfoKHR* pSizeInfo)
			=> vkGetPartitionedAccelerationStructuresBuildSizesNV_ptr(device, pInfo, pSizeInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuildPartitionedAccelerationStructureInfoNV*, void> vkCmdBuildPartitionedAccelerationStructuresNV_ptr;
		public static void vkCmdBuildPartitionedAccelerationStructuresNV(VkCommandBuffer commandBuffer, VkBuildPartitionedAccelerationStructureInfoNV* pBuildInfo)
			=> vkCmdBuildPartitionedAccelerationStructuresNV_ptr(commandBuffer, pBuildInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkGeneratedCommandsMemoryRequirementsInfoEXT*, VkMemoryRequirements2*, void> vkGetGeneratedCommandsMemoryRequirementsEXT_ptr;
		public static void vkGetGeneratedCommandsMemoryRequirementsEXT(VkDevice device, VkGeneratedCommandsMemoryRequirementsInfoEXT* pInfo, VkMemoryRequirements2* pMemoryRequirements)
			=> vkGetGeneratedCommandsMemoryRequirementsEXT_ptr(device, pInfo, pMemoryRequirements);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkGeneratedCommandsInfoEXT*, VkCommandBuffer, void> vkCmdPreprocessGeneratedCommandsEXT_ptr;
		public static void vkCmdPreprocessGeneratedCommandsEXT(VkCommandBuffer commandBuffer, VkGeneratedCommandsInfoEXT* pGeneratedCommandsInfo, VkCommandBuffer stateCommandBuffer)
			=> vkCmdPreprocessGeneratedCommandsEXT_ptr(commandBuffer, pGeneratedCommandsInfo, stateCommandBuffer);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, VkGeneratedCommandsInfoEXT*, void> vkCmdExecuteGeneratedCommandsEXT_ptr;
		public static void vkCmdExecuteGeneratedCommandsEXT(VkCommandBuffer commandBuffer, VkBool32 isPreprocessed, VkGeneratedCommandsInfoEXT* pGeneratedCommandsInfo)
			=> vkCmdExecuteGeneratedCommandsEXT_ptr(commandBuffer, isPreprocessed, pGeneratedCommandsInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkIndirectCommandsLayoutCreateInfoEXT*, VkAllocationCallbacks*, VkIndirectCommandsLayoutEXT*, VkResult> vkCreateIndirectCommandsLayoutEXT_ptr;
		public static VkResult vkCreateIndirectCommandsLayoutEXT(VkDevice device, VkIndirectCommandsLayoutCreateInfoEXT* pCreateInfo, VkAllocationCallbacks* pAllocator, VkIndirectCommandsLayoutEXT* pIndirectCommandsLayout)
			=> vkCreateIndirectCommandsLayoutEXT_ptr(device, pCreateInfo, pAllocator, pIndirectCommandsLayout);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkIndirectCommandsLayoutEXT, VkAllocationCallbacks*, void> vkDestroyIndirectCommandsLayoutEXT_ptr;
		public static void vkDestroyIndirectCommandsLayoutEXT(VkDevice device, VkIndirectCommandsLayoutEXT indirectCommandsLayout, VkAllocationCallbacks* pAllocator)
			=> vkDestroyIndirectCommandsLayoutEXT_ptr(device, indirectCommandsLayout, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkIndirectExecutionSetCreateInfoEXT*, VkAllocationCallbacks*, VkIndirectExecutionSetEXT*, VkResult> vkCreateIndirectExecutionSetEXT_ptr;
		public static VkResult vkCreateIndirectExecutionSetEXT(VkDevice device, VkIndirectExecutionSetCreateInfoEXT* pCreateInfo, VkAllocationCallbacks* pAllocator, VkIndirectExecutionSetEXT* pIndirectExecutionSet)
			=> vkCreateIndirectExecutionSetEXT_ptr(device, pCreateInfo, pAllocator, pIndirectExecutionSet);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkIndirectExecutionSetEXT, VkAllocationCallbacks*, void> vkDestroyIndirectExecutionSetEXT_ptr;
		public static void vkDestroyIndirectExecutionSetEXT(VkDevice device, VkIndirectExecutionSetEXT indirectExecutionSet, VkAllocationCallbacks* pAllocator)
			=> vkDestroyIndirectExecutionSetEXT_ptr(device, indirectExecutionSet, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkIndirectExecutionSetEXT, uint, VkWriteIndirectExecutionSetPipelineEXT*, void> vkUpdateIndirectExecutionSetPipelineEXT_ptr;
		public static void vkUpdateIndirectExecutionSetPipelineEXT(VkDevice device, VkIndirectExecutionSetEXT indirectExecutionSet, uint executionSetWriteCount, VkWriteIndirectExecutionSetPipelineEXT* pExecutionSetWrites)
			=> vkUpdateIndirectExecutionSetPipelineEXT_ptr(device, indirectExecutionSet, executionSetWriteCount, pExecutionSetWrites);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkIndirectExecutionSetEXT, uint, VkWriteIndirectExecutionSetShaderEXT*, void> vkUpdateIndirectExecutionSetShaderEXT_ptr;
		public static void vkUpdateIndirectExecutionSetShaderEXT(VkDevice device, VkIndirectExecutionSetEXT indirectExecutionSet, uint executionSetWriteCount, VkWriteIndirectExecutionSetShaderEXT* pExecutionSetWrites)
			=> vkUpdateIndirectExecutionSetShaderEXT_ptr(device, indirectExecutionSet, executionSetWriteCount, pExecutionSetWrites);

		private static delegate* unmanaged[Cdecl]<VkDevice, ulong, uint*, VkDeviceFaultInfoKHR*, VkResult> vkGetDeviceFaultReportsKHR_ptr;
		public static VkResult vkGetDeviceFaultReportsKHR(VkDevice device, ulong timeout, uint* pFaultCounts, VkDeviceFaultInfoKHR* pFaultInfo)
			=> vkGetDeviceFaultReportsKHR_ptr(device, timeout, pFaultCounts, pFaultInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDeviceFaultDebugInfoKHR*, VkResult> vkGetDeviceFaultDebugInfoKHR_ptr;
		public static VkResult vkGetDeviceFaultDebugInfoKHR(VkDevice device, VkDeviceFaultDebugInfoKHR* pDebugInfo)
			=> vkGetDeviceFaultDebugInfoKHR_ptr(device, pDebugInfo);

		private static delegate* unmanaged[Cdecl]<VkInstance, VkSurfaceCreateInfoOHOS*, VkAllocationCallbacks*, VkSurfaceKHR*, VkResult> vkCreateSurfaceOHOS_ptr;
		public static VkResult vkCreateSurfaceOHOS(VkInstance instance, VkSurfaceCreateInfoOHOS* pCreateInfo, VkAllocationCallbacks* pAllocator, VkSurfaceKHR* pSurface)
			=> vkCreateSurfaceOHOS_ptr(instance, pCreateInfo, pAllocator, pSurface);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint*, VkCooperativeMatrixFlexibleDimensionsPropertiesNV*, VkResult> vkGetPhysicalDeviceCooperativeMatrixFlexibleDimensionsPropertiesNV_ptr;
		public static VkResult vkGetPhysicalDeviceCooperativeMatrixFlexibleDimensionsPropertiesNV(VkPhysicalDevice physicalDevice, uint* pPropertyCount, VkCooperativeMatrixFlexibleDimensionsPropertiesNV* pProperties)
			=> vkGetPhysicalDeviceCooperativeMatrixFlexibleDimensionsPropertiesNV_ptr(physicalDevice, pPropertyCount, pProperties);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkMemoryGetMetalHandleInfoEXT*, void**, VkResult> vkGetMemoryMetalHandleEXT_ptr;
		public static VkResult vkGetMemoryMetalHandleEXT(VkDevice device, VkMemoryGetMetalHandleInfoEXT* pGetMetalHandleInfo, void** pHandle)
			=> vkGetMemoryMetalHandleEXT_ptr(device, pGetMetalHandleInfo, pHandle);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkExternalMemoryHandleTypeFlags, void*, VkMemoryMetalHandlePropertiesEXT*, VkResult> vkGetMemoryMetalHandlePropertiesEXT_ptr;
		public static VkResult vkGetMemoryMetalHandlePropertiesEXT(VkDevice device, VkExternalMemoryHandleTypeFlags handleType, void* pHandle, VkMemoryMetalHandlePropertiesEXT* pMemoryMetalHandleProperties)
			=> vkGetMemoryMetalHandlePropertiesEXT_ptr(device, handleType, pHandle, pMemoryMetalHandleProperties);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint, uint*, VkPerformanceCounterARM*, VkPerformanceCounterDescriptionARM*, VkResult> vkEnumeratePhysicalDeviceQueueFamilyPerformanceCountersByRegionARM_ptr;
		public static VkResult vkEnumeratePhysicalDeviceQueueFamilyPerformanceCountersByRegionARM(VkPhysicalDevice physicalDevice, uint queueFamilyIndex, uint* pCounterCount, VkPerformanceCounterARM* pCounters, VkPerformanceCounterDescriptionARM* pCounterDescriptions)
			=> vkEnumeratePhysicalDeviceQueueFamilyPerformanceCountersByRegionARM_ptr(physicalDevice, queueFamilyIndex, pCounterCount, pCounters, pCounterDescriptions);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint*, VkShaderInstrumentationMetricDescriptionARM*, VkResult> vkEnumeratePhysicalDeviceShaderInstrumentationMetricsARM_ptr;
		public static VkResult vkEnumeratePhysicalDeviceShaderInstrumentationMetricsARM(VkPhysicalDevice physicalDevice, uint* pDescriptionCount, VkShaderInstrumentationMetricDescriptionARM* pDescriptions)
			=> vkEnumeratePhysicalDeviceShaderInstrumentationMetricsARM_ptr(physicalDevice, pDescriptionCount, pDescriptions);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkShaderInstrumentationCreateInfoARM*, VkAllocationCallbacks*, VkShaderInstrumentationARM*, VkResult> vkCreateShaderInstrumentationARM_ptr;
		public static VkResult vkCreateShaderInstrumentationARM(VkDevice device, VkShaderInstrumentationCreateInfoARM* pCreateInfo, VkAllocationCallbacks* pAllocator, VkShaderInstrumentationARM* pInstrumentation)
			=> vkCreateShaderInstrumentationARM_ptr(device, pCreateInfo, pAllocator, pInstrumentation);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkShaderInstrumentationARM, VkAllocationCallbacks*, void> vkDestroyShaderInstrumentationARM_ptr;
		public static void vkDestroyShaderInstrumentationARM(VkDevice device, VkShaderInstrumentationARM instrumentation, VkAllocationCallbacks* pAllocator)
			=> vkDestroyShaderInstrumentationARM_ptr(device, instrumentation, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkShaderInstrumentationARM, void> vkCmdBeginShaderInstrumentationARM_ptr;
		public static void vkCmdBeginShaderInstrumentationARM(VkCommandBuffer commandBuffer, VkShaderInstrumentationARM instrumentation)
			=> vkCmdBeginShaderInstrumentationARM_ptr(commandBuffer, instrumentation);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, void> vkCmdEndShaderInstrumentationARM_ptr;
		public static void vkCmdEndShaderInstrumentationARM(VkCommandBuffer commandBuffer)
			=> vkCmdEndShaderInstrumentationARM_ptr(commandBuffer);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkShaderInstrumentationARM, uint*, void*, uint, VkResult> vkGetShaderInstrumentationValuesARM_ptr;
		public static VkResult vkGetShaderInstrumentationValuesARM(VkDevice device, VkShaderInstrumentationARM instrumentation, uint* pMetricBlockCount, void* pMetricValues, uint flags)
			=> vkGetShaderInstrumentationValuesARM_ptr(device, instrumentation, pMetricBlockCount, pMetricValues, flags);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkShaderInstrumentationARM, void> vkClearShaderInstrumentationMetricsARM_ptr;
		public static void vkClearShaderInstrumentationMetricsARM(VkDevice device, VkShaderInstrumentationARM instrumentation)
			=> vkClearShaderInstrumentationMetricsARM_ptr(device, instrumentation);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkRenderingEndInfoKHR*, void> vkCmdEndRendering2KHR_ptr;
		public static void vkCmdEndRendering2KHR(VkCommandBuffer commandBuffer, VkRenderingEndInfoKHR* pRenderingEndInfo)
			=> vkCmdEndRendering2KHR_ptr(commandBuffer, pRenderingEndInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBeginCustomResolveInfoEXT*, void> vkCmdBeginCustomResolveEXT_ptr;
		public static void vkCmdBeginCustomResolveEXT(VkCommandBuffer commandBuffer, VkBeginCustomResolveInfoEXT* pBeginCustomResolveInfo)
			=> vkCmdBeginCustomResolveEXT_ptr(commandBuffer, pBeginCustomResolveInfo);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint, VkQueueFamilyDataGraphPropertiesARM*, VkDataGraphOpticalFlowImageFormatInfoARM*, uint*, VkDataGraphOpticalFlowImageFormatPropertiesARM*, VkResult> vkGetPhysicalDeviceQueueFamilyDataGraphOpticalFlowImageFormatsARM_ptr;
		public static VkResult vkGetPhysicalDeviceQueueFamilyDataGraphOpticalFlowImageFormatsARM(VkPhysicalDevice physicalDevice, uint queueFamilyIndex, VkQueueFamilyDataGraphPropertiesARM* pQueueFamilyDataGraphProperties, VkDataGraphOpticalFlowImageFormatInfoARM* pOpticalFlowImageFormatInfo, uint* pFormatCount, VkDataGraphOpticalFlowImageFormatPropertiesARM* pImageFormatProperties)
			=> vkGetPhysicalDeviceQueueFamilyDataGraphOpticalFlowImageFormatsARM_ptr(physicalDevice, queueFamilyIndex, pQueueFamilyDataGraphProperties, pOpticalFlowImageFormatInfo, pFormatCount, pImageFormatProperties);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkComputeOccupancyPriorityParametersNV*, void> vkCmdSetComputeOccupancyPriorityNV_ptr;
		public static void vkCmdSetComputeOccupancyPriorityNV(VkCommandBuffer commandBuffer, VkComputeOccupancyPriorityParametersNV* pParameters)
			=> vkCmdSetComputeOccupancyPriorityNV_ptr(commandBuffer, pParameters);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceCooperativeMatrixInfo2EXT*, uint*, VkCooperativeMatrixProperties2EXT*, VkResult> vkGetPhysicalDeviceCooperativeMatrixProperties2EXT_ptr;
		public static VkResult vkGetPhysicalDeviceCooperativeMatrixProperties2EXT(VkPhysicalDevice physicalDevice, VkPhysicalDeviceCooperativeMatrixInfo2EXT* pCooperativeMatrixInfo, uint* pPropertyCount, VkCooperativeMatrixProperties2EXT* pProperties)
			=> vkGetPhysicalDeviceCooperativeMatrixProperties2EXT_ptr(physicalDevice, pCooperativeMatrixInfo, pPropertyCount, pProperties);

		private static delegate* unmanaged[Cdecl]<VkInstance, VkUbmSurfaceCreateInfoSEC*, VkAllocationCallbacks*, VkSurfaceKHR*, VkResult> vkCreateUbmSurfaceSEC_ptr;
		public static VkResult vkCreateUbmSurfaceSEC(VkInstance instance, VkUbmSurfaceCreateInfoSEC* pCreateInfo, VkAllocationCallbacks* pAllocator, VkSurfaceKHR* pSurface)
			=> vkCreateUbmSurfaceSEC_ptr(instance, pCreateInfo, pAllocator, pSurface);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint, IntPtr, VkBool32> vkGetPhysicalDeviceUbmPresentationSupportSEC_ptr;
		public static VkBool32 vkGetPhysicalDeviceUbmPresentationSupportSEC(VkPhysicalDevice physicalDevice, uint queueFamilyIndex, IntPtr device)
			=> vkGetPhysicalDeviceUbmPresentationSupportSEC_ptr(physicalDevice, queueFamilyIndex, device);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, IntPtr, void> vkGetPhysicalDeviceInternalHandleNV_ptr;
		public static void vkGetPhysicalDeviceInternalHandleNV(VkPhysicalDevice physicalDevice, IntPtr pHandle)
			=> vkGetPhysicalDeviceInternalHandleNV_ptr(physicalDevice, pHandle);

		private static delegate* unmanaged[Cdecl]<VkDevice, IntPtr, void> vkGetDeviceInternalHandleNV_ptr;
		public static void vkGetDeviceInternalHandleNV(VkDevice device, IntPtr pHandle)
			=> vkGetDeviceInternalHandleNV_ptr(device, pHandle);

		private static delegate* unmanaged[Cdecl]<VkQueue, IntPtr, void> vkGetQueueInternalHandleNV_ptr;
		public static void vkGetQueueInternalHandleNV(VkQueue queue, IntPtr pHandle)
			=> vkGetQueueInternalHandleNV_ptr(queue, pHandle);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, IntPtr, void> vkGetCommandBufferInternalHandleNV_ptr;
		public static void vkGetCommandBufferInternalHandleNV(VkCommandBuffer commandBuffer, IntPtr pHandle)
			=> vkGetCommandBufferInternalHandleNV_ptr(commandBuffer, pHandle);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, void> vkCmdSetPrimitiveRestartIndexEXT_ptr;
		public static void vkCmdSetPrimitiveRestartIndexEXT(VkCommandBuffer commandBuffer, uint primitiveRestartIndex)
			=> vkCmdSetPrimitiveRestartIndexEXT_ptr(commandBuffer, primitiveRestartIndex);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuffer, ulong, VkBuffer, ulong, uint, uint, void> vkCmdDrawIndirectCountAMD_ptr;
		public static void vkCmdDrawIndirectCountAMD(VkCommandBuffer commandBuffer, VkBuffer buffer, ulong offset, VkBuffer countBuffer, ulong countBufferOffset, uint maxDrawCount, uint stride)
			=> vkCmdDrawIndirectCountAMD_ptr(commandBuffer, buffer, offset, countBuffer, countBufferOffset, maxDrawCount, stride);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuffer, ulong, VkBuffer, ulong, uint, uint, void> vkCmdDrawIndexedIndirectCountAMD_ptr;
		public static void vkCmdDrawIndexedIndirectCountAMD(VkCommandBuffer commandBuffer, VkBuffer buffer, ulong offset, VkBuffer countBuffer, ulong countBufferOffset, uint maxDrawCount, uint stride)
			=> vkCmdDrawIndexedIndirectCountAMD_ptr(commandBuffer, buffer, offset, countBuffer, countBufferOffset, maxDrawCount, stride);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkRenderingInfo*, void> vkCmdBeginRenderingKHR_ptr;
		public static void vkCmdBeginRenderingKHR(VkCommandBuffer commandBuffer, VkRenderingInfo* pRenderingInfo)
			=> vkCmdBeginRenderingKHR_ptr(commandBuffer, pRenderingInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, void> vkCmdEndRenderingKHR_ptr;
		public static void vkCmdEndRenderingKHR(VkCommandBuffer commandBuffer)
			=> vkCmdEndRenderingKHR_ptr(commandBuffer);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceFeatures2*, void> vkGetPhysicalDeviceFeatures2KHR_ptr;
		public static void vkGetPhysicalDeviceFeatures2KHR(VkPhysicalDevice physicalDevice, VkPhysicalDeviceFeatures2* pFeatures)
			=> vkGetPhysicalDeviceFeatures2KHR_ptr(physicalDevice, pFeatures);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceProperties2*, void> vkGetPhysicalDeviceProperties2KHR_ptr;
		public static void vkGetPhysicalDeviceProperties2KHR(VkPhysicalDevice physicalDevice, VkPhysicalDeviceProperties2* pProperties)
			=> vkGetPhysicalDeviceProperties2KHR_ptr(physicalDevice, pProperties);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkFormat, VkFormatProperties2*, void> vkGetPhysicalDeviceFormatProperties2KHR_ptr;
		public static void vkGetPhysicalDeviceFormatProperties2KHR(VkPhysicalDevice physicalDevice, VkFormat format, VkFormatProperties2* pFormatProperties)
			=> vkGetPhysicalDeviceFormatProperties2KHR_ptr(physicalDevice, format, pFormatProperties);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceImageFormatInfo2*, VkImageFormatProperties2*, VkResult> vkGetPhysicalDeviceImageFormatProperties2KHR_ptr;
		public static VkResult vkGetPhysicalDeviceImageFormatProperties2KHR(VkPhysicalDevice physicalDevice, VkPhysicalDeviceImageFormatInfo2* pImageFormatInfo, VkImageFormatProperties2* pImageFormatProperties)
			=> vkGetPhysicalDeviceImageFormatProperties2KHR_ptr(physicalDevice, pImageFormatInfo, pImageFormatProperties);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint*, VkQueueFamilyProperties2*, void> vkGetPhysicalDeviceQueueFamilyProperties2KHR_ptr;
		public static void vkGetPhysicalDeviceQueueFamilyProperties2KHR(VkPhysicalDevice physicalDevice, uint* pQueueFamilyPropertyCount, VkQueueFamilyProperties2* pQueueFamilyProperties)
			=> vkGetPhysicalDeviceQueueFamilyProperties2KHR_ptr(physicalDevice, pQueueFamilyPropertyCount, pQueueFamilyProperties);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceMemoryProperties2*, void> vkGetPhysicalDeviceMemoryProperties2KHR_ptr;
		public static void vkGetPhysicalDeviceMemoryProperties2KHR(VkPhysicalDevice physicalDevice, VkPhysicalDeviceMemoryProperties2* pMemoryProperties)
			=> vkGetPhysicalDeviceMemoryProperties2KHR_ptr(physicalDevice, pMemoryProperties);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceSparseImageFormatInfo2*, uint*, VkSparseImageFormatProperties2*, void> vkGetPhysicalDeviceSparseImageFormatProperties2KHR_ptr;
		public static void vkGetPhysicalDeviceSparseImageFormatProperties2KHR(VkPhysicalDevice physicalDevice, VkPhysicalDeviceSparseImageFormatInfo2* pFormatInfo, uint* pPropertyCount, VkSparseImageFormatProperties2* pProperties)
			=> vkGetPhysicalDeviceSparseImageFormatProperties2KHR_ptr(physicalDevice, pFormatInfo, pPropertyCount, pProperties);

		private static delegate* unmanaged[Cdecl]<VkDevice, uint, uint, uint, VkPeerMemoryFeatureFlags*, void> vkGetDeviceGroupPeerMemoryFeaturesKHR_ptr;
		public static void vkGetDeviceGroupPeerMemoryFeaturesKHR(VkDevice device, uint heapIndex, uint localDeviceIndex, uint remoteDeviceIndex, VkPeerMemoryFeatureFlags* pPeerMemoryFeatures)
			=> vkGetDeviceGroupPeerMemoryFeaturesKHR_ptr(device, heapIndex, localDeviceIndex, remoteDeviceIndex, pPeerMemoryFeatures);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, void> vkCmdSetDeviceMaskKHR_ptr;
		public static void vkCmdSetDeviceMaskKHR(VkCommandBuffer commandBuffer, uint deviceMask)
			=> vkCmdSetDeviceMaskKHR_ptr(commandBuffer, deviceMask);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, uint, uint, uint, uint, void> vkCmdDispatchBaseKHR_ptr;
		public static void vkCmdDispatchBaseKHR(VkCommandBuffer commandBuffer, uint baseGroupX, uint baseGroupY, uint baseGroupZ, uint groupCountX, uint groupCountY, uint groupCountZ)
			=> vkCmdDispatchBaseKHR_ptr(commandBuffer, baseGroupX, baseGroupY, baseGroupZ, groupCountX, groupCountY, groupCountZ);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkCommandPool, uint, void> vkTrimCommandPoolKHR_ptr;
		public static void vkTrimCommandPoolKHR(VkDevice device, VkCommandPool commandPool, uint flags)
			=> vkTrimCommandPoolKHR_ptr(device, commandPool, flags);

		private static delegate* unmanaged[Cdecl]<VkInstance, uint*, VkPhysicalDeviceGroupProperties*, VkResult> vkEnumeratePhysicalDeviceGroupsKHR_ptr;
		public static VkResult vkEnumeratePhysicalDeviceGroupsKHR(VkInstance instance, uint* pPhysicalDeviceGroupCount, VkPhysicalDeviceGroupProperties* pPhysicalDeviceGroupProperties)
			=> vkEnumeratePhysicalDeviceGroupsKHR_ptr(instance, pPhysicalDeviceGroupCount, pPhysicalDeviceGroupProperties);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceExternalBufferInfo*, VkExternalBufferProperties*, void> vkGetPhysicalDeviceExternalBufferPropertiesKHR_ptr;
		public static void vkGetPhysicalDeviceExternalBufferPropertiesKHR(VkPhysicalDevice physicalDevice, VkPhysicalDeviceExternalBufferInfo* pExternalBufferInfo, VkExternalBufferProperties* pExternalBufferProperties)
			=> vkGetPhysicalDeviceExternalBufferPropertiesKHR_ptr(physicalDevice, pExternalBufferInfo, pExternalBufferProperties);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceExternalSemaphoreInfo*, VkExternalSemaphoreProperties*, void> vkGetPhysicalDeviceExternalSemaphorePropertiesKHR_ptr;
		public static void vkGetPhysicalDeviceExternalSemaphorePropertiesKHR(VkPhysicalDevice physicalDevice, VkPhysicalDeviceExternalSemaphoreInfo* pExternalSemaphoreInfo, VkExternalSemaphoreProperties* pExternalSemaphoreProperties)
			=> vkGetPhysicalDeviceExternalSemaphorePropertiesKHR_ptr(physicalDevice, pExternalSemaphoreInfo, pExternalSemaphoreProperties);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPipelineBindPoint, VkPipelineLayout, uint, uint, VkWriteDescriptorSet*, void> vkCmdPushDescriptorSetKHR_ptr;
		public static void vkCmdPushDescriptorSetKHR(VkCommandBuffer commandBuffer, VkPipelineBindPoint pipelineBindPoint, VkPipelineLayout layout, uint set, uint descriptorWriteCount, VkWriteDescriptorSet* pDescriptorWrites)
			=> vkCmdPushDescriptorSetKHR_ptr(commandBuffer, pipelineBindPoint, layout, set, descriptorWriteCount, pDescriptorWrites);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDescriptorUpdateTemplate, VkPipelineLayout, uint, void*, void> vkCmdPushDescriptorSetWithTemplateKHR_ptr;
		public static void vkCmdPushDescriptorSetWithTemplateKHR(VkCommandBuffer commandBuffer, VkDescriptorUpdateTemplate descriptorUpdateTemplate, VkPipelineLayout layout, uint set, void* pData)
			=> vkCmdPushDescriptorSetWithTemplateKHR_ptr(commandBuffer, descriptorUpdateTemplate, layout, set, pData);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDescriptorUpdateTemplateCreateInfo*, VkAllocationCallbacks*, VkDescriptorUpdateTemplate*, VkResult> vkCreateDescriptorUpdateTemplateKHR_ptr;
		public static VkResult vkCreateDescriptorUpdateTemplateKHR(VkDevice device, VkDescriptorUpdateTemplateCreateInfo* pCreateInfo, VkAllocationCallbacks* pAllocator, VkDescriptorUpdateTemplate* pDescriptorUpdateTemplate)
			=> vkCreateDescriptorUpdateTemplateKHR_ptr(device, pCreateInfo, pAllocator, pDescriptorUpdateTemplate);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDescriptorUpdateTemplate, VkAllocationCallbacks*, void> vkDestroyDescriptorUpdateTemplateKHR_ptr;
		public static void vkDestroyDescriptorUpdateTemplateKHR(VkDevice device, VkDescriptorUpdateTemplate descriptorUpdateTemplate, VkAllocationCallbacks* pAllocator)
			=> vkDestroyDescriptorUpdateTemplateKHR_ptr(device, descriptorUpdateTemplate, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDescriptorSet, VkDescriptorUpdateTemplate, void*, void> vkUpdateDescriptorSetWithTemplateKHR_ptr;
		public static void vkUpdateDescriptorSetWithTemplateKHR(VkDevice device, VkDescriptorSet descriptorSet, VkDescriptorUpdateTemplate descriptorUpdateTemplate, void* pData)
			=> vkUpdateDescriptorSetWithTemplateKHR_ptr(device, descriptorSet, descriptorUpdateTemplate, pData);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkRenderPassCreateInfo2*, VkAllocationCallbacks*, VkRenderPass*, VkResult> vkCreateRenderPass2KHR_ptr;
		public static VkResult vkCreateRenderPass2KHR(VkDevice device, VkRenderPassCreateInfo2* pCreateInfo, VkAllocationCallbacks* pAllocator, VkRenderPass* pRenderPass)
			=> vkCreateRenderPass2KHR_ptr(device, pCreateInfo, pAllocator, pRenderPass);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkRenderPassBeginInfo*, VkSubpassBeginInfo*, void> vkCmdBeginRenderPass2KHR_ptr;
		public static void vkCmdBeginRenderPass2KHR(VkCommandBuffer commandBuffer, VkRenderPassBeginInfo* pRenderPassBegin, VkSubpassBeginInfo* pSubpassBeginInfo)
			=> vkCmdBeginRenderPass2KHR_ptr(commandBuffer, pRenderPassBegin, pSubpassBeginInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkSubpassBeginInfo*, VkSubpassEndInfo*, void> vkCmdNextSubpass2KHR_ptr;
		public static void vkCmdNextSubpass2KHR(VkCommandBuffer commandBuffer, VkSubpassBeginInfo* pSubpassBeginInfo, VkSubpassEndInfo* pSubpassEndInfo)
			=> vkCmdNextSubpass2KHR_ptr(commandBuffer, pSubpassBeginInfo, pSubpassEndInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkSubpassEndInfo*, void> vkCmdEndRenderPass2KHR_ptr;
		public static void vkCmdEndRenderPass2KHR(VkCommandBuffer commandBuffer, VkSubpassEndInfo* pSubpassEndInfo)
			=> vkCmdEndRenderPass2KHR_ptr(commandBuffer, pSubpassEndInfo);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceExternalFenceInfo*, VkExternalFenceProperties*, void> vkGetPhysicalDeviceExternalFencePropertiesKHR_ptr;
		public static void vkGetPhysicalDeviceExternalFencePropertiesKHR(VkPhysicalDevice physicalDevice, VkPhysicalDeviceExternalFenceInfo* pExternalFenceInfo, VkExternalFenceProperties* pExternalFenceProperties)
			=> vkGetPhysicalDeviceExternalFencePropertiesKHR_ptr(physicalDevice, pExternalFenceInfo, pExternalFenceProperties);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkImageMemoryRequirementsInfo2*, VkMemoryRequirements2*, void> vkGetImageMemoryRequirements2KHR_ptr;
		public static void vkGetImageMemoryRequirements2KHR(VkDevice device, VkImageMemoryRequirementsInfo2* pInfo, VkMemoryRequirements2* pMemoryRequirements)
			=> vkGetImageMemoryRequirements2KHR_ptr(device, pInfo, pMemoryRequirements);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkBufferMemoryRequirementsInfo2*, VkMemoryRequirements2*, void> vkGetBufferMemoryRequirements2KHR_ptr;
		public static void vkGetBufferMemoryRequirements2KHR(VkDevice device, VkBufferMemoryRequirementsInfo2* pInfo, VkMemoryRequirements2* pMemoryRequirements)
			=> vkGetBufferMemoryRequirements2KHR_ptr(device, pInfo, pMemoryRequirements);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkImageSparseMemoryRequirementsInfo2*, uint*, VkSparseImageMemoryRequirements2*, void> vkGetImageSparseMemoryRequirements2KHR_ptr;
		public static void vkGetImageSparseMemoryRequirements2KHR(VkDevice device, VkImageSparseMemoryRequirementsInfo2* pInfo, uint* pSparseMemoryRequirementCount, VkSparseImageMemoryRequirements2* pSparseMemoryRequirements)
			=> vkGetImageSparseMemoryRequirements2KHR_ptr(device, pInfo, pSparseMemoryRequirementCount, pSparseMemoryRequirements);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkSamplerYcbcrConversionCreateInfo*, VkAllocationCallbacks*, VkSamplerYcbcrConversion*, VkResult> vkCreateSamplerYcbcrConversionKHR_ptr;
		public static VkResult vkCreateSamplerYcbcrConversionKHR(VkDevice device, VkSamplerYcbcrConversionCreateInfo* pCreateInfo, VkAllocationCallbacks* pAllocator, VkSamplerYcbcrConversion* pYcbcrConversion)
			=> vkCreateSamplerYcbcrConversionKHR_ptr(device, pCreateInfo, pAllocator, pYcbcrConversion);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkSamplerYcbcrConversion, VkAllocationCallbacks*, void> vkDestroySamplerYcbcrConversionKHR_ptr;
		public static void vkDestroySamplerYcbcrConversionKHR(VkDevice device, VkSamplerYcbcrConversion ycbcrConversion, VkAllocationCallbacks* pAllocator)
			=> vkDestroySamplerYcbcrConversionKHR_ptr(device, ycbcrConversion, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkDevice, uint, VkBindBufferMemoryInfo*, VkResult> vkBindBufferMemory2KHR_ptr;
		public static VkResult vkBindBufferMemory2KHR(VkDevice device, uint bindInfoCount, VkBindBufferMemoryInfo* pBindInfos)
			=> vkBindBufferMemory2KHR_ptr(device, bindInfoCount, pBindInfos);

		private static delegate* unmanaged[Cdecl]<VkDevice, uint, VkBindImageMemoryInfo*, VkResult> vkBindImageMemory2KHR_ptr;
		public static VkResult vkBindImageMemory2KHR(VkDevice device, uint bindInfoCount, VkBindImageMemoryInfo* pBindInfos)
			=> vkBindImageMemory2KHR_ptr(device, bindInfoCount, pBindInfos);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkPipeline, uint, uint, UIntPtr, void*, VkResult> vkGetRayTracingShaderGroupHandlesNV_ptr;
		public static VkResult vkGetRayTracingShaderGroupHandlesNV(VkDevice device, VkPipeline pipeline, uint firstGroup, uint groupCount, UIntPtr dataSize, void* pData)
			=> vkGetRayTracingShaderGroupHandlesNV_ptr(device, pipeline, firstGroup, groupCount, dataSize, pData);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDescriptorSetLayoutCreateInfo*, VkDescriptorSetLayoutSupport*, void> vkGetDescriptorSetLayoutSupportKHR_ptr;
		public static void vkGetDescriptorSetLayoutSupportKHR(VkDevice device, VkDescriptorSetLayoutCreateInfo* pCreateInfo, VkDescriptorSetLayoutSupport* pSupport)
			=> vkGetDescriptorSetLayoutSupportKHR_ptr(device, pCreateInfo, pSupport);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuffer, ulong, VkBuffer, ulong, uint, uint, void> vkCmdDrawIndirectCountKHR_ptr;
		public static void vkCmdDrawIndirectCountKHR(VkCommandBuffer commandBuffer, VkBuffer buffer, ulong offset, VkBuffer countBuffer, ulong countBufferOffset, uint maxDrawCount, uint stride)
			=> vkCmdDrawIndirectCountKHR_ptr(commandBuffer, buffer, offset, countBuffer, countBufferOffset, maxDrawCount, stride);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuffer, ulong, VkBuffer, ulong, uint, uint, void> vkCmdDrawIndexedIndirectCountKHR_ptr;
		public static void vkCmdDrawIndexedIndirectCountKHR(VkCommandBuffer commandBuffer, VkBuffer buffer, ulong offset, VkBuffer countBuffer, ulong countBufferOffset, uint maxDrawCount, uint stride)
			=> vkCmdDrawIndexedIndirectCountKHR_ptr(commandBuffer, buffer, offset, countBuffer, countBufferOffset, maxDrawCount, stride);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint*, VkTimeDomainKHR*, VkResult> vkGetPhysicalDeviceCalibrateableTimeDomainsEXT_ptr;
		public static VkResult vkGetPhysicalDeviceCalibrateableTimeDomainsEXT(VkPhysicalDevice physicalDevice, uint* pTimeDomainCount, VkTimeDomainKHR* pTimeDomains)
			=> vkGetPhysicalDeviceCalibrateableTimeDomainsEXT_ptr(physicalDevice, pTimeDomainCount, pTimeDomains);

		private static delegate* unmanaged[Cdecl]<VkDevice, uint, VkCalibratedTimestampInfoKHR*, ulong*, ulong*, VkResult> vkGetCalibratedTimestampsEXT_ptr;
		public static VkResult vkGetCalibratedTimestampsEXT(VkDevice device, uint timestampCount, VkCalibratedTimestampInfoKHR* pTimestampInfos, ulong* pTimestamps, ulong* pMaxDeviation)
			=> vkGetCalibratedTimestampsEXT_ptr(device, timestampCount, pTimestampInfos, pTimestamps, pMaxDeviation);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkSemaphore, ulong*, VkResult> vkGetSemaphoreCounterValueKHR_ptr;
		public static VkResult vkGetSemaphoreCounterValueKHR(VkDevice device, VkSemaphore semaphore, ulong* pValue)
			=> vkGetSemaphoreCounterValueKHR_ptr(device, semaphore, pValue);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkSemaphoreWaitInfo*, ulong, VkResult> vkWaitSemaphoresKHR_ptr;
		public static VkResult vkWaitSemaphoresKHR(VkDevice device, VkSemaphoreWaitInfo* pWaitInfo, ulong timeout)
			=> vkWaitSemaphoresKHR_ptr(device, pWaitInfo, timeout);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkSemaphoreSignalInfo*, VkResult> vkSignalSemaphoreKHR_ptr;
		public static VkResult vkSignalSemaphoreKHR(VkDevice device, VkSemaphoreSignalInfo* pSignalInfo)
			=> vkSignalSemaphoreKHR_ptr(device, pSignalInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkRenderingAttachmentLocationInfo*, void> vkCmdSetRenderingAttachmentLocationsKHR_ptr;
		public static void vkCmdSetRenderingAttachmentLocationsKHR(VkCommandBuffer commandBuffer, VkRenderingAttachmentLocationInfo* pLocationInfo)
			=> vkCmdSetRenderingAttachmentLocationsKHR_ptr(commandBuffer, pLocationInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkRenderingInputAttachmentIndexInfo*, void> vkCmdSetRenderingInputAttachmentIndicesKHR_ptr;
		public static void vkCmdSetRenderingInputAttachmentIndicesKHR(VkCommandBuffer commandBuffer, VkRenderingInputAttachmentIndexInfo* pInputAttachmentIndexInfo)
			=> vkCmdSetRenderingInputAttachmentIndicesKHR_ptr(commandBuffer, pInputAttachmentIndexInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkBufferDeviceAddressInfo*, ulong> vkGetBufferDeviceAddressEXT_ptr;
		public static ulong vkGetBufferDeviceAddressEXT(VkDevice device, VkBufferDeviceAddressInfo* pInfo)
			=> vkGetBufferDeviceAddressEXT_ptr(device, pInfo);

		private static delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint*, VkPhysicalDeviceToolProperties*, VkResult> vkGetPhysicalDeviceToolPropertiesEXT_ptr;
		public static VkResult vkGetPhysicalDeviceToolPropertiesEXT(VkPhysicalDevice physicalDevice, uint* pToolCount, VkPhysicalDeviceToolProperties* pToolProperties)
			=> vkGetPhysicalDeviceToolPropertiesEXT_ptr(physicalDevice, pToolCount, pToolProperties);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkBufferDeviceAddressInfo*, ulong> vkGetBufferDeviceAddressKHR_ptr;
		public static ulong vkGetBufferDeviceAddressKHR(VkDevice device, VkBufferDeviceAddressInfo* pInfo)
			=> vkGetBufferDeviceAddressKHR_ptr(device, pInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkBufferDeviceAddressInfo*, ulong> vkGetBufferOpaqueCaptureAddressKHR_ptr;
		public static ulong vkGetBufferOpaqueCaptureAddressKHR(VkDevice device, VkBufferDeviceAddressInfo* pInfo)
			=> vkGetBufferOpaqueCaptureAddressKHR_ptr(device, pInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDeviceMemoryOpaqueCaptureAddressInfo*, ulong> vkGetDeviceMemoryOpaqueCaptureAddressKHR_ptr;
		public static ulong vkGetDeviceMemoryOpaqueCaptureAddressKHR(VkDevice device, VkDeviceMemoryOpaqueCaptureAddressInfo* pInfo)
			=> vkGetDeviceMemoryOpaqueCaptureAddressKHR_ptr(device, pInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, ushort, void> vkCmdSetLineStippleEXT_ptr;
		public static void vkCmdSetLineStippleEXT(VkCommandBuffer commandBuffer, uint lineStippleFactor, ushort lineStipplePattern)
			=> vkCmdSetLineStippleEXT_ptr(commandBuffer, lineStippleFactor, lineStipplePattern);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkQueryPool, uint, uint, void> vkResetQueryPoolEXT_ptr;
		public static void vkResetQueryPoolEXT(VkDevice device, VkQueryPool queryPool, uint firstQuery, uint queryCount)
			=> vkResetQueryPoolEXT_ptr(device, queryPool, firstQuery, queryCount);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCullModeFlags, void> vkCmdSetCullModeEXT_ptr;
		public static void vkCmdSetCullModeEXT(VkCommandBuffer commandBuffer, VkCullModeFlags cullMode)
			=> vkCmdSetCullModeEXT_ptr(commandBuffer, cullMode);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkFrontFace, void> vkCmdSetFrontFaceEXT_ptr;
		public static void vkCmdSetFrontFaceEXT(VkCommandBuffer commandBuffer, VkFrontFace frontFace)
			=> vkCmdSetFrontFaceEXT_ptr(commandBuffer, frontFace);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPrimitiveTopology, void> vkCmdSetPrimitiveTopologyEXT_ptr;
		public static void vkCmdSetPrimitiveTopologyEXT(VkCommandBuffer commandBuffer, VkPrimitiveTopology primitiveTopology)
			=> vkCmdSetPrimitiveTopologyEXT_ptr(commandBuffer, primitiveTopology);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkViewport*, void> vkCmdSetViewportWithCountEXT_ptr;
		public static void vkCmdSetViewportWithCountEXT(VkCommandBuffer commandBuffer, uint viewportCount, VkViewport* pViewports)
			=> vkCmdSetViewportWithCountEXT_ptr(commandBuffer, viewportCount, pViewports);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkRect2D*, void> vkCmdSetScissorWithCountEXT_ptr;
		public static void vkCmdSetScissorWithCountEXT(VkCommandBuffer commandBuffer, uint scissorCount, VkRect2D* pScissors)
			=> vkCmdSetScissorWithCountEXT_ptr(commandBuffer, scissorCount, pScissors);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkBuffer*, ulong*, ulong*, ulong*, void> vkCmdBindVertexBuffers2EXT_ptr;
		public static void vkCmdBindVertexBuffers2EXT(VkCommandBuffer commandBuffer, uint firstBinding, uint bindingCount, VkBuffer* pBuffers, ulong* pOffsets, ulong* pSizes, ulong* pStrides)
			=> vkCmdBindVertexBuffers2EXT_ptr(commandBuffer, firstBinding, bindingCount, pBuffers, pOffsets, pSizes, pStrides);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void> vkCmdSetDepthTestEnableEXT_ptr;
		public static void vkCmdSetDepthTestEnableEXT(VkCommandBuffer commandBuffer, VkBool32 depthTestEnable)
			=> vkCmdSetDepthTestEnableEXT_ptr(commandBuffer, depthTestEnable);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void> vkCmdSetDepthWriteEnableEXT_ptr;
		public static void vkCmdSetDepthWriteEnableEXT(VkCommandBuffer commandBuffer, VkBool32 depthWriteEnable)
			=> vkCmdSetDepthWriteEnableEXT_ptr(commandBuffer, depthWriteEnable);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCompareOp, void> vkCmdSetDepthCompareOpEXT_ptr;
		public static void vkCmdSetDepthCompareOpEXT(VkCommandBuffer commandBuffer, VkCompareOp depthCompareOp)
			=> vkCmdSetDepthCompareOpEXT_ptr(commandBuffer, depthCompareOp);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void> vkCmdSetDepthBoundsTestEnableEXT_ptr;
		public static void vkCmdSetDepthBoundsTestEnableEXT(VkCommandBuffer commandBuffer, VkBool32 depthBoundsTestEnable)
			=> vkCmdSetDepthBoundsTestEnableEXT_ptr(commandBuffer, depthBoundsTestEnable);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void> vkCmdSetStencilTestEnableEXT_ptr;
		public static void vkCmdSetStencilTestEnableEXT(VkCommandBuffer commandBuffer, VkBool32 stencilTestEnable)
			=> vkCmdSetStencilTestEnableEXT_ptr(commandBuffer, stencilTestEnable);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkStencilFaceFlags, VkStencilOp, VkStencilOp, VkStencilOp, VkCompareOp, void> vkCmdSetStencilOpEXT_ptr;
		public static void vkCmdSetStencilOpEXT(VkCommandBuffer commandBuffer, VkStencilFaceFlags faceMask, VkStencilOp failOp, VkStencilOp passOp, VkStencilOp depthFailOp, VkCompareOp compareOp)
			=> vkCmdSetStencilOpEXT_ptr(commandBuffer, faceMask, failOp, passOp, depthFailOp, compareOp);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkCopyMemoryToImageInfo*, VkResult> vkCopyMemoryToImageEXT_ptr;
		public static VkResult vkCopyMemoryToImageEXT(VkDevice device, VkCopyMemoryToImageInfo* pCopyMemoryToImageInfo)
			=> vkCopyMemoryToImageEXT_ptr(device, pCopyMemoryToImageInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkCopyImageToMemoryInfo*, VkResult> vkCopyImageToMemoryEXT_ptr;
		public static VkResult vkCopyImageToMemoryEXT(VkDevice device, VkCopyImageToMemoryInfo* pCopyImageToMemoryInfo)
			=> vkCopyImageToMemoryEXT_ptr(device, pCopyImageToMemoryInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkCopyImageToImageInfo*, VkResult> vkCopyImageToImageEXT_ptr;
		public static VkResult vkCopyImageToImageEXT(VkDevice device, VkCopyImageToImageInfo* pCopyImageToImageInfo)
			=> vkCopyImageToImageEXT_ptr(device, pCopyImageToImageInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, uint, VkHostImageLayoutTransitionInfo*, VkResult> vkTransitionImageLayoutEXT_ptr;
		public static VkResult vkTransitionImageLayoutEXT(VkDevice device, uint transitionCount, VkHostImageLayoutTransitionInfo* pTransitions)
			=> vkTransitionImageLayoutEXT_ptr(device, transitionCount, pTransitions);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkImage, VkImageSubresource2*, VkSubresourceLayout2*, void> vkGetImageSubresourceLayout2EXT_ptr;
		public static void vkGetImageSubresourceLayout2EXT(VkDevice device, VkImage image, VkImageSubresource2* pSubresource, VkSubresourceLayout2* pLayout)
			=> vkGetImageSubresourceLayout2EXT_ptr(device, image, pSubresource, pLayout);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkMemoryMapInfo*, void**, VkResult> vkMapMemory2KHR_ptr;
		public static VkResult vkMapMemory2KHR(VkDevice device, VkMemoryMapInfo* pMemoryMapInfo, void** ppData)
			=> vkMapMemory2KHR_ptr(device, pMemoryMapInfo, ppData);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkMemoryUnmapInfo*, VkResult> vkUnmapMemory2KHR_ptr;
		public static VkResult vkUnmapMemory2KHR(VkDevice device, VkMemoryUnmapInfo* pMemoryUnmapInfo)
			=> vkUnmapMemory2KHR_ptr(device, pMemoryUnmapInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkReleaseSwapchainImagesInfoKHR*, VkResult> vkReleaseSwapchainImagesEXT_ptr;
		public static VkResult vkReleaseSwapchainImagesEXT(VkDevice device, VkReleaseSwapchainImagesInfoKHR* pReleaseInfo)
			=> vkReleaseSwapchainImagesEXT_ptr(device, pReleaseInfo);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkPrivateDataSlotCreateInfo*, VkAllocationCallbacks*, VkPrivateDataSlot*, VkResult> vkCreatePrivateDataSlotEXT_ptr;
		public static VkResult vkCreatePrivateDataSlotEXT(VkDevice device, VkPrivateDataSlotCreateInfo* pCreateInfo, VkAllocationCallbacks* pAllocator, VkPrivateDataSlot* pPrivateDataSlot)
			=> vkCreatePrivateDataSlotEXT_ptr(device, pCreateInfo, pAllocator, pPrivateDataSlot);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkPrivateDataSlot, VkAllocationCallbacks*, void> vkDestroyPrivateDataSlotEXT_ptr;
		public static void vkDestroyPrivateDataSlotEXT(VkDevice device, VkPrivateDataSlot privateDataSlot, VkAllocationCallbacks* pAllocator)
			=> vkDestroyPrivateDataSlotEXT_ptr(device, privateDataSlot, pAllocator);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkObjectType, ulong, VkPrivateDataSlot, ulong, VkResult> vkSetPrivateDataEXT_ptr;
		public static VkResult vkSetPrivateDataEXT(VkDevice device, VkObjectType objectType, ulong objectHandle, VkPrivateDataSlot privateDataSlot, ulong data)
			=> vkSetPrivateDataEXT_ptr(device, objectType, objectHandle, privateDataSlot, data);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkObjectType, ulong, VkPrivateDataSlot, ulong*, void> vkGetPrivateDataEXT_ptr;
		public static void vkGetPrivateDataEXT(VkDevice device, VkObjectType objectType, ulong objectHandle, VkPrivateDataSlot privateDataSlot, ulong* pData)
			=> vkGetPrivateDataEXT_ptr(device, objectType, objectHandle, privateDataSlot, pData);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkEvent, VkDependencyInfo*, void> vkCmdSetEvent2KHR_ptr;
		public static void vkCmdSetEvent2KHR(VkCommandBuffer commandBuffer, VkEvent vkEvent, VkDependencyInfo* pDependencyInfo)
			=> vkCmdSetEvent2KHR_ptr(commandBuffer, vkEvent, pDependencyInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkEvent, ulong, void> vkCmdResetEvent2KHR_ptr;
		public static void vkCmdResetEvent2KHR(VkCommandBuffer commandBuffer, VkEvent vkEvent, ulong stageMask)
			=> vkCmdResetEvent2KHR_ptr(commandBuffer, vkEvent, stageMask);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkEvent*, VkDependencyInfo*, void> vkCmdWaitEvents2KHR_ptr;
		public static void vkCmdWaitEvents2KHR(VkCommandBuffer commandBuffer, uint eventCount, VkEvent* pEvents, VkDependencyInfo* pDependencyInfos)
			=> vkCmdWaitEvents2KHR_ptr(commandBuffer, eventCount, pEvents, pDependencyInfos);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDependencyInfo*, void> vkCmdPipelineBarrier2KHR_ptr;
		public static void vkCmdPipelineBarrier2KHR(VkCommandBuffer commandBuffer, VkDependencyInfo* pDependencyInfo)
			=> vkCmdPipelineBarrier2KHR_ptr(commandBuffer, pDependencyInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, ulong, VkQueryPool, uint, void> vkCmdWriteTimestamp2KHR_ptr;
		public static void vkCmdWriteTimestamp2KHR(VkCommandBuffer commandBuffer, ulong stage, VkQueryPool queryPool, uint query)
			=> vkCmdWriteTimestamp2KHR_ptr(commandBuffer, stage, queryPool, query);

		private static delegate* unmanaged[Cdecl]<VkQueue, uint, VkSubmitInfo2*, VkFence, VkResult> vkQueueSubmit2KHR_ptr;
		public static VkResult vkQueueSubmit2KHR(VkQueue queue, uint submitCount, VkSubmitInfo2* pSubmits, VkFence fence)
			=> vkQueueSubmit2KHR_ptr(queue, submitCount, pSubmits, fence);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCopyBufferInfo2*, void> vkCmdCopyBuffer2KHR_ptr;
		public static void vkCmdCopyBuffer2KHR(VkCommandBuffer commandBuffer, VkCopyBufferInfo2* pCopyBufferInfo)
			=> vkCmdCopyBuffer2KHR_ptr(commandBuffer, pCopyBufferInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCopyImageInfo2*, void> vkCmdCopyImage2KHR_ptr;
		public static void vkCmdCopyImage2KHR(VkCommandBuffer commandBuffer, VkCopyImageInfo2* pCopyImageInfo)
			=> vkCmdCopyImage2KHR_ptr(commandBuffer, pCopyImageInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCopyBufferToImageInfo2*, void> vkCmdCopyBufferToImage2KHR_ptr;
		public static void vkCmdCopyBufferToImage2KHR(VkCommandBuffer commandBuffer, VkCopyBufferToImageInfo2* pCopyBufferToImageInfo)
			=> vkCmdCopyBufferToImage2KHR_ptr(commandBuffer, pCopyBufferToImageInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCopyImageToBufferInfo2*, void> vkCmdCopyImageToBuffer2KHR_ptr;
		public static void vkCmdCopyImageToBuffer2KHR(VkCommandBuffer commandBuffer, VkCopyImageToBufferInfo2* pCopyImageToBufferInfo)
			=> vkCmdCopyImageToBuffer2KHR_ptr(commandBuffer, pCopyImageToBufferInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBlitImageInfo2*, void> vkCmdBlitImage2KHR_ptr;
		public static void vkCmdBlitImage2KHR(VkCommandBuffer commandBuffer, VkBlitImageInfo2* pBlitImageInfo)
			=> vkCmdBlitImage2KHR_ptr(commandBuffer, pBlitImageInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkResolveImageInfo2*, void> vkCmdResolveImage2KHR_ptr;
		public static void vkCmdResolveImage2KHR(VkCommandBuffer commandBuffer, VkResolveImageInfo2* pResolveImageInfo)
			=> vkCmdResolveImage2KHR_ptr(commandBuffer, pResolveImageInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void> vkCmdSetRasterizerDiscardEnableEXT_ptr;
		public static void vkCmdSetRasterizerDiscardEnableEXT(VkCommandBuffer commandBuffer, VkBool32 rasterizerDiscardEnable)
			=> vkCmdSetRasterizerDiscardEnableEXT_ptr(commandBuffer, rasterizerDiscardEnable);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void> vkCmdSetDepthBiasEnableEXT_ptr;
		public static void vkCmdSetDepthBiasEnableEXT(VkCommandBuffer commandBuffer, VkBool32 depthBiasEnable)
			=> vkCmdSetDepthBiasEnableEXT_ptr(commandBuffer, depthBiasEnable);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void> vkCmdSetPrimitiveRestartEnableEXT_ptr;
		public static void vkCmdSetPrimitiveRestartEnableEXT(VkCommandBuffer commandBuffer, VkBool32 primitiveRestartEnable)
			=> vkCmdSetPrimitiveRestartEnableEXT_ptr(commandBuffer, primitiveRestartEnable);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDeviceBufferMemoryRequirements*, VkMemoryRequirements2*, void> vkGetDeviceBufferMemoryRequirementsKHR_ptr;
		public static void vkGetDeviceBufferMemoryRequirementsKHR(VkDevice device, VkDeviceBufferMemoryRequirements* pInfo, VkMemoryRequirements2* pMemoryRequirements)
			=> vkGetDeviceBufferMemoryRequirementsKHR_ptr(device, pInfo, pMemoryRequirements);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDeviceImageMemoryRequirements*, VkMemoryRequirements2*, void> vkGetDeviceImageMemoryRequirementsKHR_ptr;
		public static void vkGetDeviceImageMemoryRequirementsKHR(VkDevice device, VkDeviceImageMemoryRequirements* pInfo, VkMemoryRequirements2* pMemoryRequirements)
			=> vkGetDeviceImageMemoryRequirementsKHR_ptr(device, pInfo, pMemoryRequirements);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDeviceImageMemoryRequirements*, uint*, VkSparseImageMemoryRequirements2*, void> vkGetDeviceImageSparseMemoryRequirementsKHR_ptr;
		public static void vkGetDeviceImageSparseMemoryRequirementsKHR(VkDevice device, VkDeviceImageMemoryRequirements* pInfo, uint* pSparseMemoryRequirementCount, VkSparseImageMemoryRequirements2* pSparseMemoryRequirements)
			=> vkGetDeviceImageSparseMemoryRequirementsKHR_ptr(device, pInfo, pSparseMemoryRequirementCount, pSparseMemoryRequirements);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuffer, ulong, ulong, VkIndexType, void> vkCmdBindIndexBuffer2KHR_ptr;
		public static void vkCmdBindIndexBuffer2KHR(VkCommandBuffer commandBuffer, VkBuffer buffer, ulong offset, ulong size, VkIndexType indexType)
			=> vkCmdBindIndexBuffer2KHR_ptr(commandBuffer, buffer, offset, size, indexType);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkRenderingAreaInfo*, VkExtent2D*, void> vkGetRenderingAreaGranularityKHR_ptr;
		public static void vkGetRenderingAreaGranularityKHR(VkDevice device, VkRenderingAreaInfo* pRenderingAreaInfo, VkExtent2D* pGranularity)
			=> vkGetRenderingAreaGranularityKHR_ptr(device, pRenderingAreaInfo, pGranularity);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkDeviceImageSubresourceInfo*, VkSubresourceLayout2*, void> vkGetDeviceImageSubresourceLayoutKHR_ptr;
		public static void vkGetDeviceImageSubresourceLayoutKHR(VkDevice device, VkDeviceImageSubresourceInfo* pInfo, VkSubresourceLayout2* pLayout)
			=> vkGetDeviceImageSubresourceLayoutKHR_ptr(device, pInfo, pLayout);

		private static delegate* unmanaged[Cdecl]<VkDevice, VkImage, VkImageSubresource2*, VkSubresourceLayout2*, void> vkGetImageSubresourceLayout2KHR_ptr;
		public static void vkGetImageSubresourceLayout2KHR(VkDevice device, VkImage image, VkImageSubresource2* pSubresource, VkSubresourceLayout2* pLayout)
			=> vkGetImageSubresourceLayout2KHR_ptr(device, image, pSubresource, pLayout);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, ushort, void> vkCmdSetLineStippleKHR_ptr;
		public static void vkCmdSetLineStippleKHR(VkCommandBuffer commandBuffer, uint lineStippleFactor, ushort lineStipplePattern)
			=> vkCmdSetLineStippleKHR_ptr(commandBuffer, lineStippleFactor, lineStipplePattern);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBindDescriptorSetsInfo*, void> vkCmdBindDescriptorSets2KHR_ptr;
		public static void vkCmdBindDescriptorSets2KHR(VkCommandBuffer commandBuffer, VkBindDescriptorSetsInfo* pBindDescriptorSetsInfo)
			=> vkCmdBindDescriptorSets2KHR_ptr(commandBuffer, pBindDescriptorSetsInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPushConstantsInfo*, void> vkCmdPushConstants2KHR_ptr;
		public static void vkCmdPushConstants2KHR(VkCommandBuffer commandBuffer, VkPushConstantsInfo* pPushConstantsInfo)
			=> vkCmdPushConstants2KHR_ptr(commandBuffer, pPushConstantsInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPushDescriptorSetInfo*, void> vkCmdPushDescriptorSet2KHR_ptr;
		public static void vkCmdPushDescriptorSet2KHR(VkCommandBuffer commandBuffer, VkPushDescriptorSetInfo* pPushDescriptorSetInfo)
			=> vkCmdPushDescriptorSet2KHR_ptr(commandBuffer, pPushDescriptorSetInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPushDescriptorSetWithTemplateInfo*, void> vkCmdPushDescriptorSetWithTemplate2KHR_ptr;
		public static void vkCmdPushDescriptorSetWithTemplate2KHR(VkCommandBuffer commandBuffer, VkPushDescriptorSetWithTemplateInfo* pPushDescriptorSetWithTemplateInfo)
			=> vkCmdPushDescriptorSetWithTemplate2KHR_ptr(commandBuffer, pPushDescriptorSetWithTemplateInfo);

		private static delegate* unmanaged[Cdecl]<VkCommandBuffer, VkRenderingEndInfoKHR*, void> vkCmdEndRendering2EXT_ptr;
		public static void vkCmdEndRendering2EXT(VkCommandBuffer commandBuffer, VkRenderingEndInfoKHR* pRenderingEndInfo)
			=> vkCmdEndRendering2EXT_ptr(commandBuffer, pRenderingEndInfo);

		public static void LoadFunctionPointers(VkInstance instance = default)
		{
			if (instance != default)
			{
				NativeLib.instance = instance;
			}

			NativeLib.Missing.Clear();

			vkCreateInstance_ptr = (delegate* unmanaged[Cdecl]<VkInstanceCreateInfo*, VkAllocationCallbacks*, VkInstance*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateInstance");
			vkDestroyInstance_ptr = (delegate* unmanaged[Cdecl]<VkInstance, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyInstance");
			vkEnumeratePhysicalDevices_ptr = (delegate* unmanaged[Cdecl]<VkInstance, uint*, VkPhysicalDevice*, VkResult>)NativeLib.LoadFunctionPointer("vkEnumeratePhysicalDevices");
			vkGetPhysicalDeviceFeatures_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceFeatures*, void>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceFeatures");
			vkGetPhysicalDeviceFormatProperties_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkFormat, VkFormatProperties*, void>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceFormatProperties");
			vkGetPhysicalDeviceImageFormatProperties_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkFormat, VkImageType, VkImageTiling, VkImageUsageFlags, VkImageCreateFlags, VkImageFormatProperties*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceImageFormatProperties");
			vkGetPhysicalDeviceProperties_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceProperties*, void>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceProperties");
			vkGetPhysicalDeviceQueueFamilyProperties_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint*, VkQueueFamilyProperties*, void>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceQueueFamilyProperties");
			vkGetPhysicalDeviceMemoryProperties_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceMemoryProperties*, void>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceMemoryProperties");
			vkGetInstanceProcAddr_ptr = (delegate* unmanaged[Cdecl]<VkInstance, byte*, IntPtr>)NativeLib.LoadFunctionPointer("vkGetInstanceProcAddr");
			vkGetDeviceProcAddr_ptr = (delegate* unmanaged[Cdecl]<VkDevice, byte*, IntPtr>)NativeLib.LoadFunctionPointer("vkGetDeviceProcAddr");
			vkCreateDevice_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkDeviceCreateInfo*, VkAllocationCallbacks*, VkDevice*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateDevice");
			vkDestroyDevice_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyDevice");
			vkEnumerateInstanceExtensionProperties_ptr = (delegate* unmanaged[Cdecl]<byte*, uint*, VkExtensionProperties*, VkResult>)NativeLib.LoadFunctionPointer("vkEnumerateInstanceExtensionProperties");
			vkEnumerateDeviceExtensionProperties_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, byte*, uint*, VkExtensionProperties*, VkResult>)NativeLib.LoadFunctionPointer("vkEnumerateDeviceExtensionProperties");
			vkEnumerateInstanceLayerProperties_ptr = (delegate* unmanaged[Cdecl]<uint*, VkLayerProperties*, VkResult>)NativeLib.LoadFunctionPointer("vkEnumerateInstanceLayerProperties");
			vkEnumerateDeviceLayerProperties_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint*, VkLayerProperties*, VkResult>)NativeLib.LoadFunctionPointer("vkEnumerateDeviceLayerProperties");
			vkGetDeviceQueue_ptr = (delegate* unmanaged[Cdecl]<VkDevice, uint, uint, VkQueue*, void>)NativeLib.LoadFunctionPointer("vkGetDeviceQueue");
			vkQueueSubmit_ptr = (delegate* unmanaged[Cdecl]<VkQueue, uint, VkSubmitInfo*, VkFence, VkResult>)NativeLib.LoadFunctionPointer("vkQueueSubmit");
			vkQueueWaitIdle_ptr = (delegate* unmanaged[Cdecl]<VkQueue, VkResult>)NativeLib.LoadFunctionPointer("vkQueueWaitIdle");
			vkDeviceWaitIdle_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkResult>)NativeLib.LoadFunctionPointer("vkDeviceWaitIdle");
			vkAllocateMemory_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkMemoryAllocateInfo*, VkAllocationCallbacks*, VkDeviceMemory*, VkResult>)NativeLib.LoadFunctionPointer("vkAllocateMemory");
			vkFreeMemory_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDeviceMemory, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkFreeMemory");
			vkMapMemory_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDeviceMemory, ulong, ulong, VkMemoryMapFlags, void**, VkResult>)NativeLib.LoadFunctionPointer("vkMapMemory");
			vkUnmapMemory_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDeviceMemory, void>)NativeLib.LoadFunctionPointer("vkUnmapMemory");
			vkFlushMappedMemoryRanges_ptr = (delegate* unmanaged[Cdecl]<VkDevice, uint, VkMappedMemoryRange*, VkResult>)NativeLib.LoadFunctionPointer("vkFlushMappedMemoryRanges");
			vkInvalidateMappedMemoryRanges_ptr = (delegate* unmanaged[Cdecl]<VkDevice, uint, VkMappedMemoryRange*, VkResult>)NativeLib.LoadFunctionPointer("vkInvalidateMappedMemoryRanges");
			vkGetDeviceMemoryCommitment_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDeviceMemory, ulong*, void>)NativeLib.LoadFunctionPointer("vkGetDeviceMemoryCommitment");
			vkBindBufferMemory_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkBuffer, VkDeviceMemory, ulong, VkResult>)NativeLib.LoadFunctionPointer("vkBindBufferMemory");
			vkBindImageMemory_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkImage, VkDeviceMemory, ulong, VkResult>)NativeLib.LoadFunctionPointer("vkBindImageMemory");
			vkGetBufferMemoryRequirements_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkBuffer, VkMemoryRequirements*, void>)NativeLib.LoadFunctionPointer("vkGetBufferMemoryRequirements");
			vkGetImageMemoryRequirements_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkImage, VkMemoryRequirements*, void>)NativeLib.LoadFunctionPointer("vkGetImageMemoryRequirements");
			vkGetImageSparseMemoryRequirements_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkImage, uint*, VkSparseImageMemoryRequirements*, void>)NativeLib.LoadFunctionPointer("vkGetImageSparseMemoryRequirements");
			vkGetPhysicalDeviceSparseImageFormatProperties_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkFormat, VkImageType, VkSampleCountFlags, VkImageUsageFlags, VkImageTiling, uint*, VkSparseImageFormatProperties*, void>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceSparseImageFormatProperties");
			vkQueueBindSparse_ptr = (delegate* unmanaged[Cdecl]<VkQueue, uint, VkBindSparseInfo*, VkFence, VkResult>)NativeLib.LoadFunctionPointer("vkQueueBindSparse");
			vkCreateFence_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkFenceCreateInfo*, VkAllocationCallbacks*, VkFence*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateFence");
			vkDestroyFence_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkFence, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyFence");
			vkResetFences_ptr = (delegate* unmanaged[Cdecl]<VkDevice, uint, VkFence*, VkResult>)NativeLib.LoadFunctionPointer("vkResetFences");
			vkGetFenceStatus_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkFence, VkResult>)NativeLib.LoadFunctionPointer("vkGetFenceStatus");
			vkWaitForFences_ptr = (delegate* unmanaged[Cdecl]<VkDevice, uint, VkFence*, VkBool32, ulong, VkResult>)NativeLib.LoadFunctionPointer("vkWaitForFences");
			vkCreateSemaphore_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkSemaphoreCreateInfo*, VkAllocationCallbacks*, VkSemaphore*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateSemaphore");
			vkDestroySemaphore_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkSemaphore, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroySemaphore");
			vkCreateQueryPool_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkQueryPoolCreateInfo*, VkAllocationCallbacks*, VkQueryPool*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateQueryPool");
			vkDestroyQueryPool_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkQueryPool, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyQueryPool");
			vkGetQueryPoolResults_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkQueryPool, uint, uint, UIntPtr, void*, ulong, VkQueryResultFlags, VkResult>)NativeLib.LoadFunctionPointer("vkGetQueryPoolResults");
			vkCreateBuffer_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkBufferCreateInfo*, VkAllocationCallbacks*, VkBuffer*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateBuffer");
			vkDestroyBuffer_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkBuffer, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyBuffer");
			vkCreateImage_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkImageCreateInfo*, VkAllocationCallbacks*, VkImage*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateImage");
			vkDestroyImage_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkImage, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyImage");
			vkGetImageSubresourceLayout_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkImage, VkImageSubresource*, VkSubresourceLayout*, void>)NativeLib.LoadFunctionPointer("vkGetImageSubresourceLayout");
			vkCreateImageView_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkImageViewCreateInfo*, VkAllocationCallbacks*, VkImageView*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateImageView");
			vkDestroyImageView_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkImageView, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyImageView");
			vkCreateCommandPool_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkCommandPoolCreateInfo*, VkAllocationCallbacks*, VkCommandPool*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateCommandPool");
			vkDestroyCommandPool_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkCommandPool, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyCommandPool");
			vkResetCommandPool_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkCommandPool, VkCommandPoolResetFlags, VkResult>)NativeLib.LoadFunctionPointer("vkResetCommandPool");
			vkAllocateCommandBuffers_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkCommandBufferAllocateInfo*, VkCommandBuffer*, VkResult>)NativeLib.LoadFunctionPointer("vkAllocateCommandBuffers");
			vkFreeCommandBuffers_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkCommandPool, uint, VkCommandBuffer*, void>)NativeLib.LoadFunctionPointer("vkFreeCommandBuffers");
			vkBeginCommandBuffer_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCommandBufferBeginInfo*, VkResult>)NativeLib.LoadFunctionPointer("vkBeginCommandBuffer");
			vkEndCommandBuffer_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkResult>)NativeLib.LoadFunctionPointer("vkEndCommandBuffer");
			vkResetCommandBuffer_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCommandBufferResetFlags, VkResult>)NativeLib.LoadFunctionPointer("vkResetCommandBuffer");
			vkCmdCopyBuffer_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuffer, VkBuffer, uint, VkBufferCopy*, void>)NativeLib.LoadFunctionPointer("vkCmdCopyBuffer");
			vkCmdCopyImage_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkImage, VkImageLayout, VkImage, VkImageLayout, uint, VkImageCopy*, void>)NativeLib.LoadFunctionPointer("vkCmdCopyImage");
			vkCmdCopyBufferToImage_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuffer, VkImage, VkImageLayout, uint, VkBufferImageCopy*, void>)NativeLib.LoadFunctionPointer("vkCmdCopyBufferToImage");
			vkCmdCopyImageToBuffer_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkImage, VkImageLayout, VkBuffer, uint, VkBufferImageCopy*, void>)NativeLib.LoadFunctionPointer("vkCmdCopyImageToBuffer");
			vkCmdUpdateBuffer_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuffer, ulong, ulong, void*, void>)NativeLib.LoadFunctionPointer("vkCmdUpdateBuffer");
			vkCmdFillBuffer_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuffer, ulong, ulong, uint, void>)NativeLib.LoadFunctionPointer("vkCmdFillBuffer");
			vkCmdPipelineBarrier_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPipelineStageFlags, VkPipelineStageFlags, VkDependencyFlags, uint, VkMemoryBarrier*, uint, VkBufferMemoryBarrier*, uint, VkImageMemoryBarrier*, void>)NativeLib.LoadFunctionPointer("vkCmdPipelineBarrier");
			vkCmdBeginQuery_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkQueryPool, uint, VkQueryControlFlags, void>)NativeLib.LoadFunctionPointer("vkCmdBeginQuery");
			vkCmdEndQuery_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkQueryPool, uint, void>)NativeLib.LoadFunctionPointer("vkCmdEndQuery");
			vkCmdResetQueryPool_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkQueryPool, uint, uint, void>)NativeLib.LoadFunctionPointer("vkCmdResetQueryPool");
			vkCmdWriteTimestamp_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPipelineStageFlags, VkQueryPool, uint, void>)NativeLib.LoadFunctionPointer("vkCmdWriteTimestamp");
			vkCmdCopyQueryPoolResults_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkQueryPool, uint, uint, VkBuffer, ulong, ulong, VkQueryResultFlags, void>)NativeLib.LoadFunctionPointer("vkCmdCopyQueryPoolResults");
			vkCmdExecuteCommands_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkCommandBuffer*, void>)NativeLib.LoadFunctionPointer("vkCmdExecuteCommands");
			vkCreateEvent_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkEventCreateInfo*, VkAllocationCallbacks*, VkEvent*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateEvent");
			vkDestroyEvent_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkEvent, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyEvent");
			vkGetEventStatus_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkEvent, VkResult>)NativeLib.LoadFunctionPointer("vkGetEventStatus");
			vkSetEvent_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkEvent, VkResult>)NativeLib.LoadFunctionPointer("vkSetEvent");
			vkResetEvent_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkEvent, VkResult>)NativeLib.LoadFunctionPointer("vkResetEvent");
			vkCreateBufferView_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkBufferViewCreateInfo*, VkAllocationCallbacks*, VkBufferView*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateBufferView");
			vkDestroyBufferView_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkBufferView, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyBufferView");
			vkCreateShaderModule_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkShaderModuleCreateInfo*, VkAllocationCallbacks*, VkShaderModule*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateShaderModule");
			vkDestroyShaderModule_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkShaderModule, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyShaderModule");
			vkCreatePipelineCache_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkPipelineCacheCreateInfo*, VkAllocationCallbacks*, VkPipelineCache*, VkResult>)NativeLib.LoadFunctionPointer("vkCreatePipelineCache");
			vkDestroyPipelineCache_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkPipelineCache, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyPipelineCache");
			vkGetPipelineCacheData_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkPipelineCache, UIntPtr*, void*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPipelineCacheData");
			vkMergePipelineCaches_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkPipelineCache, uint, VkPipelineCache*, VkResult>)NativeLib.LoadFunctionPointer("vkMergePipelineCaches");
			vkCreateComputePipelines_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkPipelineCache, uint, VkComputePipelineCreateInfo*, VkAllocationCallbacks*, VkPipeline*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateComputePipelines");
			vkDestroyPipeline_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkPipeline, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyPipeline");
			vkCreatePipelineLayout_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkPipelineLayoutCreateInfo*, VkAllocationCallbacks*, VkPipelineLayout*, VkResult>)NativeLib.LoadFunctionPointer("vkCreatePipelineLayout");
			vkDestroyPipelineLayout_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkPipelineLayout, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyPipelineLayout");
			vkCreateSampler_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkSamplerCreateInfo*, VkAllocationCallbacks*, VkSampler*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateSampler");
			vkDestroySampler_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkSampler, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroySampler");
			vkCreateDescriptorSetLayout_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDescriptorSetLayoutCreateInfo*, VkAllocationCallbacks*, VkDescriptorSetLayout*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateDescriptorSetLayout");
			vkDestroyDescriptorSetLayout_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDescriptorSetLayout, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyDescriptorSetLayout");
			vkCreateDescriptorPool_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDescriptorPoolCreateInfo*, VkAllocationCallbacks*, VkDescriptorPool*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateDescriptorPool");
			vkDestroyDescriptorPool_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDescriptorPool, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyDescriptorPool");
			vkResetDescriptorPool_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDescriptorPool, uint, VkResult>)NativeLib.LoadFunctionPointer("vkResetDescriptorPool");
			vkAllocateDescriptorSets_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDescriptorSetAllocateInfo*, VkDescriptorSet*, VkResult>)NativeLib.LoadFunctionPointer("vkAllocateDescriptorSets");
			vkFreeDescriptorSets_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDescriptorPool, uint, VkDescriptorSet*, VkResult>)NativeLib.LoadFunctionPointer("vkFreeDescriptorSets");
			vkUpdateDescriptorSets_ptr = (delegate* unmanaged[Cdecl]<VkDevice, uint, VkWriteDescriptorSet*, uint, VkCopyDescriptorSet*, void>)NativeLib.LoadFunctionPointer("vkUpdateDescriptorSets");
			vkCmdBindPipeline_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPipelineBindPoint, VkPipeline, void>)NativeLib.LoadFunctionPointer("vkCmdBindPipeline");
			vkCmdBindDescriptorSets_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPipelineBindPoint, VkPipelineLayout, uint, uint, VkDescriptorSet*, uint, uint*, void>)NativeLib.LoadFunctionPointer("vkCmdBindDescriptorSets");
			vkCmdClearColorImage_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkImage, VkImageLayout, VkClearColorValue*, uint, VkImageSubresourceRange*, void>)NativeLib.LoadFunctionPointer("vkCmdClearColorImage");
			vkCmdDispatch_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, uint, void>)NativeLib.LoadFunctionPointer("vkCmdDispatch");
			vkCmdDispatchIndirect_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuffer, ulong, void>)NativeLib.LoadFunctionPointer("vkCmdDispatchIndirect");
			vkCmdSetEvent_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkEvent, VkPipelineStageFlags, void>)NativeLib.LoadFunctionPointer("vkCmdSetEvent");
			vkCmdResetEvent_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkEvent, VkPipelineStageFlags, void>)NativeLib.LoadFunctionPointer("vkCmdResetEvent");
			vkCmdWaitEvents_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkEvent*, VkPipelineStageFlags, VkPipelineStageFlags, uint, VkMemoryBarrier*, uint, VkBufferMemoryBarrier*, uint, VkImageMemoryBarrier*, void>)NativeLib.LoadFunctionPointer("vkCmdWaitEvents");
			vkCmdPushConstants_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPipelineLayout, VkShaderStageFlags, uint, uint, void*, void>)NativeLib.LoadFunctionPointer("vkCmdPushConstants");
			vkCreateGraphicsPipelines_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkPipelineCache, uint, VkGraphicsPipelineCreateInfo*, VkAllocationCallbacks*, VkPipeline*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateGraphicsPipelines");
			vkCreateFramebuffer_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkFramebufferCreateInfo*, VkAllocationCallbacks*, VkFramebuffer*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateFramebuffer");
			vkDestroyFramebuffer_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkFramebuffer, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyFramebuffer");
			vkCreateRenderPass_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkRenderPassCreateInfo*, VkAllocationCallbacks*, VkRenderPass*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateRenderPass");
			vkDestroyRenderPass_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkRenderPass, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyRenderPass");
			vkGetRenderAreaGranularity_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkRenderPass, VkExtent2D*, void>)NativeLib.LoadFunctionPointer("vkGetRenderAreaGranularity");
			vkCmdSetViewport_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkViewport*, void>)NativeLib.LoadFunctionPointer("vkCmdSetViewport");
			vkCmdSetScissor_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkRect2D*, void>)NativeLib.LoadFunctionPointer("vkCmdSetScissor");
			vkCmdSetLineWidth_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, float, void>)NativeLib.LoadFunctionPointer("vkCmdSetLineWidth");
			vkCmdSetDepthBias_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, float, float, float, void>)NativeLib.LoadFunctionPointer("vkCmdSetDepthBias");
			vkCmdSetBlendConstants_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, float*, void>)NativeLib.LoadFunctionPointer("vkCmdSetBlendConstants");
			vkCmdSetDepthBounds_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, float, float, void>)NativeLib.LoadFunctionPointer("vkCmdSetDepthBounds");
			vkCmdSetStencilCompareMask_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkStencilFaceFlags, uint, void>)NativeLib.LoadFunctionPointer("vkCmdSetStencilCompareMask");
			vkCmdSetStencilWriteMask_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkStencilFaceFlags, uint, void>)NativeLib.LoadFunctionPointer("vkCmdSetStencilWriteMask");
			vkCmdSetStencilReference_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkStencilFaceFlags, uint, void>)NativeLib.LoadFunctionPointer("vkCmdSetStencilReference");
			vkCmdBindIndexBuffer_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuffer, ulong, VkIndexType, void>)NativeLib.LoadFunctionPointer("vkCmdBindIndexBuffer");
			vkCmdBindVertexBuffers_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkBuffer*, ulong*, void>)NativeLib.LoadFunctionPointer("vkCmdBindVertexBuffers");
			vkCmdDraw_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, uint, uint, void>)NativeLib.LoadFunctionPointer("vkCmdDraw");
			vkCmdDrawIndexed_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, uint, int, uint, void>)NativeLib.LoadFunctionPointer("vkCmdDrawIndexed");
			vkCmdDrawIndirect_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuffer, ulong, uint, uint, void>)NativeLib.LoadFunctionPointer("vkCmdDrawIndirect");
			vkCmdDrawIndexedIndirect_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuffer, ulong, uint, uint, void>)NativeLib.LoadFunctionPointer("vkCmdDrawIndexedIndirect");
			vkCmdBlitImage_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkImage, VkImageLayout, VkImage, VkImageLayout, uint, VkImageBlit*, VkFilter, void>)NativeLib.LoadFunctionPointer("vkCmdBlitImage");
			vkCmdClearDepthStencilImage_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkImage, VkImageLayout, VkClearDepthStencilValue*, uint, VkImageSubresourceRange*, void>)NativeLib.LoadFunctionPointer("vkCmdClearDepthStencilImage");
			vkCmdClearAttachments_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkClearAttachment*, uint, VkClearRect*, void>)NativeLib.LoadFunctionPointer("vkCmdClearAttachments");
			vkCmdResolveImage_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkImage, VkImageLayout, VkImage, VkImageLayout, uint, VkImageResolve*, void>)NativeLib.LoadFunctionPointer("vkCmdResolveImage");
			vkCmdBeginRenderPass_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkRenderPassBeginInfo*, VkSubpassContents, void>)NativeLib.LoadFunctionPointer("vkCmdBeginRenderPass");
			vkCmdNextSubpass_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkSubpassContents, void>)NativeLib.LoadFunctionPointer("vkCmdNextSubpass");
			vkCmdEndRenderPass_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, void>)NativeLib.LoadFunctionPointer("vkCmdEndRenderPass");
			vkEnumerateInstanceVersion_ptr = (delegate* unmanaged[Cdecl]<uint*, VkResult>)NativeLib.LoadFunctionPointer("vkEnumerateInstanceVersion");
			vkBindBufferMemory2_ptr = (delegate* unmanaged[Cdecl]<VkDevice, uint, VkBindBufferMemoryInfo*, VkResult>)NativeLib.LoadFunctionPointer("vkBindBufferMemory2");
			vkBindImageMemory2_ptr = (delegate* unmanaged[Cdecl]<VkDevice, uint, VkBindImageMemoryInfo*, VkResult>)NativeLib.LoadFunctionPointer("vkBindImageMemory2");
			vkGetDeviceGroupPeerMemoryFeatures_ptr = (delegate* unmanaged[Cdecl]<VkDevice, uint, uint, uint, VkPeerMemoryFeatureFlags*, void>)NativeLib.LoadFunctionPointer("vkGetDeviceGroupPeerMemoryFeatures");
			vkCmdSetDeviceMask_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, void>)NativeLib.LoadFunctionPointer("vkCmdSetDeviceMask");
			vkEnumeratePhysicalDeviceGroups_ptr = (delegate* unmanaged[Cdecl]<VkInstance, uint*, VkPhysicalDeviceGroupProperties*, VkResult>)NativeLib.LoadFunctionPointer("vkEnumeratePhysicalDeviceGroups");
			vkGetImageMemoryRequirements2_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkImageMemoryRequirementsInfo2*, VkMemoryRequirements2*, void>)NativeLib.LoadFunctionPointer("vkGetImageMemoryRequirements2");
			vkGetBufferMemoryRequirements2_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkBufferMemoryRequirementsInfo2*, VkMemoryRequirements2*, void>)NativeLib.LoadFunctionPointer("vkGetBufferMemoryRequirements2");
			vkGetImageSparseMemoryRequirements2_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkImageSparseMemoryRequirementsInfo2*, uint*, VkSparseImageMemoryRequirements2*, void>)NativeLib.LoadFunctionPointer("vkGetImageSparseMemoryRequirements2");
			vkGetPhysicalDeviceFeatures2_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceFeatures2*, void>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceFeatures2");
			vkGetPhysicalDeviceProperties2_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceProperties2*, void>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceProperties2");
			vkGetPhysicalDeviceFormatProperties2_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkFormat, VkFormatProperties2*, void>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceFormatProperties2");
			vkGetPhysicalDeviceImageFormatProperties2_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceImageFormatInfo2*, VkImageFormatProperties2*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceImageFormatProperties2");
			vkGetPhysicalDeviceQueueFamilyProperties2_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint*, VkQueueFamilyProperties2*, void>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceQueueFamilyProperties2");
			vkGetPhysicalDeviceMemoryProperties2_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceMemoryProperties2*, void>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceMemoryProperties2");
			vkGetPhysicalDeviceSparseImageFormatProperties2_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceSparseImageFormatInfo2*, uint*, VkSparseImageFormatProperties2*, void>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceSparseImageFormatProperties2");
			vkTrimCommandPool_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkCommandPool, uint, void>)NativeLib.LoadFunctionPointer("vkTrimCommandPool");
			vkGetDeviceQueue2_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDeviceQueueInfo2*, VkQueue*, void>)NativeLib.LoadFunctionPointer("vkGetDeviceQueue2");
			vkGetPhysicalDeviceExternalBufferProperties_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceExternalBufferInfo*, VkExternalBufferProperties*, void>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceExternalBufferProperties");
			vkGetPhysicalDeviceExternalFenceProperties_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceExternalFenceInfo*, VkExternalFenceProperties*, void>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceExternalFenceProperties");
			vkGetPhysicalDeviceExternalSemaphoreProperties_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceExternalSemaphoreInfo*, VkExternalSemaphoreProperties*, void>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceExternalSemaphoreProperties");
			vkCmdDispatchBase_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, uint, uint, uint, uint, void>)NativeLib.LoadFunctionPointer("vkCmdDispatchBase");
			vkCreateDescriptorUpdateTemplate_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDescriptorUpdateTemplateCreateInfo*, VkAllocationCallbacks*, VkDescriptorUpdateTemplate*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateDescriptorUpdateTemplate");
			vkDestroyDescriptorUpdateTemplate_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDescriptorUpdateTemplate, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyDescriptorUpdateTemplate");
			vkUpdateDescriptorSetWithTemplate_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDescriptorSet, VkDescriptorUpdateTemplate, void*, void>)NativeLib.LoadFunctionPointer("vkUpdateDescriptorSetWithTemplate");
			vkGetDescriptorSetLayoutSupport_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDescriptorSetLayoutCreateInfo*, VkDescriptorSetLayoutSupport*, void>)NativeLib.LoadFunctionPointer("vkGetDescriptorSetLayoutSupport");
			vkCreateSamplerYcbcrConversion_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkSamplerYcbcrConversionCreateInfo*, VkAllocationCallbacks*, VkSamplerYcbcrConversion*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateSamplerYcbcrConversion");
			vkDestroySamplerYcbcrConversion_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkSamplerYcbcrConversion, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroySamplerYcbcrConversion");
			vkResetQueryPool_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkQueryPool, uint, uint, void>)NativeLib.LoadFunctionPointer("vkResetQueryPool");
			vkGetSemaphoreCounterValue_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkSemaphore, ulong*, VkResult>)NativeLib.LoadFunctionPointer("vkGetSemaphoreCounterValue");
			vkWaitSemaphores_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkSemaphoreWaitInfo*, ulong, VkResult>)NativeLib.LoadFunctionPointer("vkWaitSemaphores");
			vkSignalSemaphore_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkSemaphoreSignalInfo*, VkResult>)NativeLib.LoadFunctionPointer("vkSignalSemaphore");
			vkGetBufferDeviceAddress_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkBufferDeviceAddressInfo*, ulong>)NativeLib.LoadFunctionPointer("vkGetBufferDeviceAddress");
			vkGetBufferOpaqueCaptureAddress_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkBufferDeviceAddressInfo*, ulong>)NativeLib.LoadFunctionPointer("vkGetBufferOpaqueCaptureAddress");
			vkGetDeviceMemoryOpaqueCaptureAddress_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDeviceMemoryOpaqueCaptureAddressInfo*, ulong>)NativeLib.LoadFunctionPointer("vkGetDeviceMemoryOpaqueCaptureAddress");
			vkCmdDrawIndirectCount_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuffer, ulong, VkBuffer, ulong, uint, uint, void>)NativeLib.LoadFunctionPointer("vkCmdDrawIndirectCount");
			vkCmdDrawIndexedIndirectCount_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuffer, ulong, VkBuffer, ulong, uint, uint, void>)NativeLib.LoadFunctionPointer("vkCmdDrawIndexedIndirectCount");
			vkCreateRenderPass2_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkRenderPassCreateInfo2*, VkAllocationCallbacks*, VkRenderPass*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateRenderPass2");
			vkCmdBeginRenderPass2_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkRenderPassBeginInfo*, VkSubpassBeginInfo*, void>)NativeLib.LoadFunctionPointer("vkCmdBeginRenderPass2");
			vkCmdNextSubpass2_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkSubpassBeginInfo*, VkSubpassEndInfo*, void>)NativeLib.LoadFunctionPointer("vkCmdNextSubpass2");
			vkCmdEndRenderPass2_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkSubpassEndInfo*, void>)NativeLib.LoadFunctionPointer("vkCmdEndRenderPass2");
			vkGetPhysicalDeviceToolProperties_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint*, VkPhysicalDeviceToolProperties*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceToolProperties");
			vkCreatePrivateDataSlot_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkPrivateDataSlotCreateInfo*, VkAllocationCallbacks*, VkPrivateDataSlot*, VkResult>)NativeLib.LoadFunctionPointer("vkCreatePrivateDataSlot");
			vkDestroyPrivateDataSlot_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkPrivateDataSlot, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyPrivateDataSlot");
			vkSetPrivateData_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkObjectType, ulong, VkPrivateDataSlot, ulong, VkResult>)NativeLib.LoadFunctionPointer("vkSetPrivateData");
			vkGetPrivateData_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkObjectType, ulong, VkPrivateDataSlot, ulong*, void>)NativeLib.LoadFunctionPointer("vkGetPrivateData");
			vkCmdPipelineBarrier2_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDependencyInfo*, void>)NativeLib.LoadFunctionPointer("vkCmdPipelineBarrier2");
			vkCmdWriteTimestamp2_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, ulong, VkQueryPool, uint, void>)NativeLib.LoadFunctionPointer("vkCmdWriteTimestamp2");
			vkQueueSubmit2_ptr = (delegate* unmanaged[Cdecl]<VkQueue, uint, VkSubmitInfo2*, VkFence, VkResult>)NativeLib.LoadFunctionPointer("vkQueueSubmit2");
			vkCmdCopyBuffer2_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCopyBufferInfo2*, void>)NativeLib.LoadFunctionPointer("vkCmdCopyBuffer2");
			vkCmdCopyImage2_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCopyImageInfo2*, void>)NativeLib.LoadFunctionPointer("vkCmdCopyImage2");
			vkCmdCopyBufferToImage2_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCopyBufferToImageInfo2*, void>)NativeLib.LoadFunctionPointer("vkCmdCopyBufferToImage2");
			vkCmdCopyImageToBuffer2_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCopyImageToBufferInfo2*, void>)NativeLib.LoadFunctionPointer("vkCmdCopyImageToBuffer2");
			vkGetDeviceBufferMemoryRequirements_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDeviceBufferMemoryRequirements*, VkMemoryRequirements2*, void>)NativeLib.LoadFunctionPointer("vkGetDeviceBufferMemoryRequirements");
			vkGetDeviceImageMemoryRequirements_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDeviceImageMemoryRequirements*, VkMemoryRequirements2*, void>)NativeLib.LoadFunctionPointer("vkGetDeviceImageMemoryRequirements");
			vkGetDeviceImageSparseMemoryRequirements_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDeviceImageMemoryRequirements*, uint*, VkSparseImageMemoryRequirements2*, void>)NativeLib.LoadFunctionPointer("vkGetDeviceImageSparseMemoryRequirements");
			vkCmdSetEvent2_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkEvent, VkDependencyInfo*, void>)NativeLib.LoadFunctionPointer("vkCmdSetEvent2");
			vkCmdResetEvent2_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkEvent, ulong, void>)NativeLib.LoadFunctionPointer("vkCmdResetEvent2");
			vkCmdWaitEvents2_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkEvent*, VkDependencyInfo*, void>)NativeLib.LoadFunctionPointer("vkCmdWaitEvents2");
			vkCmdBlitImage2_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBlitImageInfo2*, void>)NativeLib.LoadFunctionPointer("vkCmdBlitImage2");
			vkCmdResolveImage2_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkResolveImageInfo2*, void>)NativeLib.LoadFunctionPointer("vkCmdResolveImage2");
			vkCmdBeginRendering_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkRenderingInfo*, void>)NativeLib.LoadFunctionPointer("vkCmdBeginRendering");
			vkCmdEndRendering_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, void>)NativeLib.LoadFunctionPointer("vkCmdEndRendering");
			vkCmdSetCullMode_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCullModeFlags, void>)NativeLib.LoadFunctionPointer("vkCmdSetCullMode");
			vkCmdSetFrontFace_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkFrontFace, void>)NativeLib.LoadFunctionPointer("vkCmdSetFrontFace");
			vkCmdSetPrimitiveTopology_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPrimitiveTopology, void>)NativeLib.LoadFunctionPointer("vkCmdSetPrimitiveTopology");
			vkCmdSetViewportWithCount_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkViewport*, void>)NativeLib.LoadFunctionPointer("vkCmdSetViewportWithCount");
			vkCmdSetScissorWithCount_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkRect2D*, void>)NativeLib.LoadFunctionPointer("vkCmdSetScissorWithCount");
			vkCmdBindVertexBuffers2_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkBuffer*, ulong*, ulong*, ulong*, void>)NativeLib.LoadFunctionPointer("vkCmdBindVertexBuffers2");
			vkCmdSetDepthTestEnable_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void>)NativeLib.LoadFunctionPointer("vkCmdSetDepthTestEnable");
			vkCmdSetDepthWriteEnable_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void>)NativeLib.LoadFunctionPointer("vkCmdSetDepthWriteEnable");
			vkCmdSetDepthCompareOp_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCompareOp, void>)NativeLib.LoadFunctionPointer("vkCmdSetDepthCompareOp");
			vkCmdSetDepthBoundsTestEnable_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void>)NativeLib.LoadFunctionPointer("vkCmdSetDepthBoundsTestEnable");
			vkCmdSetStencilTestEnable_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void>)NativeLib.LoadFunctionPointer("vkCmdSetStencilTestEnable");
			vkCmdSetStencilOp_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkStencilFaceFlags, VkStencilOp, VkStencilOp, VkStencilOp, VkCompareOp, void>)NativeLib.LoadFunctionPointer("vkCmdSetStencilOp");
			vkCmdSetRasterizerDiscardEnable_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void>)NativeLib.LoadFunctionPointer("vkCmdSetRasterizerDiscardEnable");
			vkCmdSetDepthBiasEnable_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void>)NativeLib.LoadFunctionPointer("vkCmdSetDepthBiasEnable");
			vkCmdSetPrimitiveRestartEnable_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void>)NativeLib.LoadFunctionPointer("vkCmdSetPrimitiveRestartEnable");
			vkMapMemory2_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkMemoryMapInfo*, void**, VkResult>)NativeLib.LoadFunctionPointer("vkMapMemory2");
			vkUnmapMemory2_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkMemoryUnmapInfo*, VkResult>)NativeLib.LoadFunctionPointer("vkUnmapMemory2");
			vkGetDeviceImageSubresourceLayout_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDeviceImageSubresourceInfo*, VkSubresourceLayout2*, void>)NativeLib.LoadFunctionPointer("vkGetDeviceImageSubresourceLayout");
			vkGetImageSubresourceLayout2_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkImage, VkImageSubresource2*, VkSubresourceLayout2*, void>)NativeLib.LoadFunctionPointer("vkGetImageSubresourceLayout2");
			vkCopyMemoryToImage_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkCopyMemoryToImageInfo*, VkResult>)NativeLib.LoadFunctionPointer("vkCopyMemoryToImage");
			vkCopyImageToMemory_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkCopyImageToMemoryInfo*, VkResult>)NativeLib.LoadFunctionPointer("vkCopyImageToMemory");
			vkCopyImageToImage_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkCopyImageToImageInfo*, VkResult>)NativeLib.LoadFunctionPointer("vkCopyImageToImage");
			vkTransitionImageLayout_ptr = (delegate* unmanaged[Cdecl]<VkDevice, uint, VkHostImageLayoutTransitionInfo*, VkResult>)NativeLib.LoadFunctionPointer("vkTransitionImageLayout");
			vkCmdPushDescriptorSet_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPipelineBindPoint, VkPipelineLayout, uint, uint, VkWriteDescriptorSet*, void>)NativeLib.LoadFunctionPointer("vkCmdPushDescriptorSet");
			vkCmdPushDescriptorSetWithTemplate_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDescriptorUpdateTemplate, VkPipelineLayout, uint, void*, void>)NativeLib.LoadFunctionPointer("vkCmdPushDescriptorSetWithTemplate");
			vkCmdBindDescriptorSets2_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBindDescriptorSetsInfo*, void>)NativeLib.LoadFunctionPointer("vkCmdBindDescriptorSets2");
			vkCmdPushConstants2_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPushConstantsInfo*, void>)NativeLib.LoadFunctionPointer("vkCmdPushConstants2");
			vkCmdPushDescriptorSet2_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPushDescriptorSetInfo*, void>)NativeLib.LoadFunctionPointer("vkCmdPushDescriptorSet2");
			vkCmdPushDescriptorSetWithTemplate2_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPushDescriptorSetWithTemplateInfo*, void>)NativeLib.LoadFunctionPointer("vkCmdPushDescriptorSetWithTemplate2");
			vkCmdSetLineStipple_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, ushort, void>)NativeLib.LoadFunctionPointer("vkCmdSetLineStipple");
			vkCmdBindIndexBuffer2_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuffer, ulong, ulong, VkIndexType, void>)NativeLib.LoadFunctionPointer("vkCmdBindIndexBuffer2");
			vkGetRenderingAreaGranularity_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkRenderingAreaInfo*, VkExtent2D*, void>)NativeLib.LoadFunctionPointer("vkGetRenderingAreaGranularity");
			vkCmdSetRenderingAttachmentLocations_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkRenderingAttachmentLocationInfo*, void>)NativeLib.LoadFunctionPointer("vkCmdSetRenderingAttachmentLocations");
			vkCmdSetRenderingInputAttachmentIndices_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkRenderingInputAttachmentIndexInfo*, void>)NativeLib.LoadFunctionPointer("vkCmdSetRenderingInputAttachmentIndices");
			vkGetCommandPoolMemoryConsumption_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkCommandPool, VkCommandBuffer, VkCommandPoolMemoryConsumption*, void>)NativeLib.LoadFunctionPointer("vkGetCommandPoolMemoryConsumption");
			vkGetFaultData_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkFaultQueryBehavior, VkBool32*, uint*, VkFaultData*, VkResult>)NativeLib.LoadFunctionPointer("vkGetFaultData");
			vkDestroySurfaceKHR_ptr = (delegate* unmanaged[Cdecl]<VkInstance, VkSurfaceKHR, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroySurfaceKHR");
			vkGetPhysicalDeviceSurfaceSupportKHR_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint, VkSurfaceKHR, VkBool32*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceSurfaceSupportKHR");
			vkGetPhysicalDeviceSurfaceCapabilitiesKHR_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkSurfaceKHR, VkSurfaceCapabilitiesKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceSurfaceCapabilitiesKHR");
			vkGetPhysicalDeviceSurfaceFormatsKHR_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkSurfaceKHR, uint*, VkSurfaceFormatKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceSurfaceFormatsKHR");
			vkGetPhysicalDeviceSurfacePresentModesKHR_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkSurfaceKHR, uint*, VkPresentModeKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceSurfacePresentModesKHR");
			vkCreateSwapchainKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkSwapchainCreateInfoKHR*, VkAllocationCallbacks*, VkSwapchainKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateSwapchainKHR");
			vkDestroySwapchainKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkSwapchainKHR, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroySwapchainKHR");
			vkGetSwapchainImagesKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkSwapchainKHR, uint*, VkImage*, VkResult>)NativeLib.LoadFunctionPointer("vkGetSwapchainImagesKHR");
			vkAcquireNextImageKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkSwapchainKHR, ulong, VkSemaphore, VkFence, uint*, VkResult>)NativeLib.LoadFunctionPointer("vkAcquireNextImageKHR");
			vkQueuePresentKHR_ptr = (delegate* unmanaged[Cdecl]<VkQueue, VkPresentInfoKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkQueuePresentKHR");
			vkGetDeviceGroupPresentCapabilitiesKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDeviceGroupPresentCapabilitiesKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkGetDeviceGroupPresentCapabilitiesKHR");
			vkGetDeviceGroupSurfacePresentModesKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkSurfaceKHR, VkDeviceGroupPresentModeFlagsKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkGetDeviceGroupSurfacePresentModesKHR");
			vkGetPhysicalDevicePresentRectanglesKHR_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkSurfaceKHR, uint*, VkRect2D*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPhysicalDevicePresentRectanglesKHR");
			vkAcquireNextImage2KHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkAcquireNextImageInfoKHR*, uint*, VkResult>)NativeLib.LoadFunctionPointer("vkAcquireNextImage2KHR");
			vkGetPhysicalDeviceDisplayPropertiesKHR_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint*, VkDisplayPropertiesKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceDisplayPropertiesKHR");
			vkGetPhysicalDeviceDisplayPlanePropertiesKHR_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint*, VkDisplayPlanePropertiesKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceDisplayPlanePropertiesKHR");
			vkGetDisplayPlaneSupportedDisplaysKHR_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint, uint*, VkDisplayKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkGetDisplayPlaneSupportedDisplaysKHR");
			vkGetDisplayModePropertiesKHR_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkDisplayKHR, uint*, VkDisplayModePropertiesKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkGetDisplayModePropertiesKHR");
			vkCreateDisplayModeKHR_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkDisplayKHR, VkDisplayModeCreateInfoKHR*, VkAllocationCallbacks*, VkDisplayModeKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateDisplayModeKHR");
			vkGetDisplayPlaneCapabilitiesKHR_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkDisplayModeKHR, uint, VkDisplayPlaneCapabilitiesKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkGetDisplayPlaneCapabilitiesKHR");
			vkCreateDisplayPlaneSurfaceKHR_ptr = (delegate* unmanaged[Cdecl]<VkInstance, VkDisplaySurfaceCreateInfoKHR*, VkAllocationCallbacks*, VkSurfaceKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateDisplayPlaneSurfaceKHR");
			vkCreateSharedSwapchainsKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, uint, VkSwapchainCreateInfoKHR*, VkAllocationCallbacks*, VkSwapchainKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateSharedSwapchainsKHR");
			vkCreateXlibSurfaceKHR_ptr = (delegate* unmanaged[Cdecl]<VkInstance, VkXlibSurfaceCreateInfoKHR*, VkAllocationCallbacks*, VkSurfaceKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateXlibSurfaceKHR");
			vkGetPhysicalDeviceXlibPresentationSupportKHR_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint, IntPtr, IntPtr, VkBool32>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceXlibPresentationSupportKHR");
			vkCreateXcbSurfaceKHR_ptr = (delegate* unmanaged[Cdecl]<VkInstance, VkXcbSurfaceCreateInfoKHR*, VkAllocationCallbacks*, VkSurfaceKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateXcbSurfaceKHR");
			vkGetPhysicalDeviceXcbPresentationSupportKHR_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint, IntPtr, IntPtr, VkBool32>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceXcbPresentationSupportKHR");
			vkCreateWaylandSurfaceKHR_ptr = (delegate* unmanaged[Cdecl]<VkInstance, VkWaylandSurfaceCreateInfoKHR*, VkAllocationCallbacks*, VkSurfaceKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateWaylandSurfaceKHR");
			vkGetPhysicalDeviceWaylandPresentationSupportKHR_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint, IntPtr, VkBool32>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceWaylandPresentationSupportKHR");
			vkCreateAndroidSurfaceKHR_ptr = (delegate* unmanaged[Cdecl]<VkInstance, VkAndroidSurfaceCreateInfoKHR*, VkAllocationCallbacks*, VkSurfaceKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateAndroidSurfaceKHR");
			vkCreateWin32SurfaceKHR_ptr = (delegate* unmanaged[Cdecl]<VkInstance, VkWin32SurfaceCreateInfoKHR*, VkAllocationCallbacks*, VkSurfaceKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateWin32SurfaceKHR");
			vkGetPhysicalDeviceWin32PresentationSupportKHR_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint, VkBool32>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceWin32PresentationSupportKHR");
			vkCreateDebugReportCallbackEXT_ptr = (delegate* unmanaged[Cdecl]<VkInstance, VkDebugReportCallbackCreateInfoEXT*, VkAllocationCallbacks*, VkDebugReportCallbackEXT*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateDebugReportCallbackEXT");
			vkDestroyDebugReportCallbackEXT_ptr = (delegate* unmanaged[Cdecl]<VkInstance, VkDebugReportCallbackEXT, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyDebugReportCallbackEXT");
			vkDebugReportMessageEXT_ptr = (delegate* unmanaged[Cdecl]<VkInstance, VkDebugReportFlagsEXT, VkDebugReportObjectTypeEXT, ulong, UIntPtr, int, byte*, byte*, void>)NativeLib.LoadFunctionPointer("vkDebugReportMessageEXT");
			vkDebugMarkerSetObjectTagEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDebugMarkerObjectTagInfoEXT*, VkResult>)NativeLib.LoadFunctionPointer("vkDebugMarkerSetObjectTagEXT");
			vkDebugMarkerSetObjectNameEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDebugMarkerObjectNameInfoEXT*, VkResult>)NativeLib.LoadFunctionPointer("vkDebugMarkerSetObjectNameEXT");
			vkCmdDebugMarkerBeginEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDebugMarkerMarkerInfoEXT*, void>)NativeLib.LoadFunctionPointer("vkCmdDebugMarkerBeginEXT");
			vkCmdDebugMarkerEndEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, void>)NativeLib.LoadFunctionPointer("vkCmdDebugMarkerEndEXT");
			vkCmdDebugMarkerInsertEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDebugMarkerMarkerInfoEXT*, void>)NativeLib.LoadFunctionPointer("vkCmdDebugMarkerInsertEXT");
			vkGetPhysicalDeviceVideoCapabilitiesKHR_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkVideoProfileInfoKHR*, VkVideoCapabilitiesKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceVideoCapabilitiesKHR");
			vkGetPhysicalDeviceVideoFormatPropertiesKHR_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceVideoFormatInfoKHR*, uint*, VkVideoFormatPropertiesKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceVideoFormatPropertiesKHR");
			vkCreateVideoSessionKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkVideoSessionCreateInfoKHR*, VkAllocationCallbacks*, VkVideoSessionKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateVideoSessionKHR");
			vkDestroyVideoSessionKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkVideoSessionKHR, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyVideoSessionKHR");
			vkGetVideoSessionMemoryRequirementsKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkVideoSessionKHR, uint*, VkVideoSessionMemoryRequirementsKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkGetVideoSessionMemoryRequirementsKHR");
			vkBindVideoSessionMemoryKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkVideoSessionKHR, uint, VkBindVideoSessionMemoryInfoKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkBindVideoSessionMemoryKHR");
			vkCreateVideoSessionParametersKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkVideoSessionParametersCreateInfoKHR*, VkAllocationCallbacks*, VkVideoSessionParametersKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateVideoSessionParametersKHR");
			vkUpdateVideoSessionParametersKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkVideoSessionParametersKHR, VkVideoSessionParametersUpdateInfoKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkUpdateVideoSessionParametersKHR");
			vkDestroyVideoSessionParametersKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkVideoSessionParametersKHR, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyVideoSessionParametersKHR");
			vkCmdBeginVideoCodingKHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkVideoBeginCodingInfoKHR*, void>)NativeLib.LoadFunctionPointer("vkCmdBeginVideoCodingKHR");
			vkCmdEndVideoCodingKHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkVideoEndCodingInfoKHR*, void>)NativeLib.LoadFunctionPointer("vkCmdEndVideoCodingKHR");
			vkCmdControlVideoCodingKHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkVideoCodingControlInfoKHR*, void>)NativeLib.LoadFunctionPointer("vkCmdControlVideoCodingKHR");
			vkCmdDecodeVideoKHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkVideoDecodeInfoKHR*, void>)NativeLib.LoadFunctionPointer("vkCmdDecodeVideoKHR");
			vkCmdBindTransformFeedbackBuffersEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkBuffer*, ulong*, ulong*, void>)NativeLib.LoadFunctionPointer("vkCmdBindTransformFeedbackBuffersEXT");
			vkCmdBeginTransformFeedbackEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkBuffer*, ulong*, void>)NativeLib.LoadFunctionPointer("vkCmdBeginTransformFeedbackEXT");
			vkCmdEndTransformFeedbackEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkBuffer*, ulong*, void>)NativeLib.LoadFunctionPointer("vkCmdEndTransformFeedbackEXT");
			vkCmdBeginQueryIndexedEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkQueryPool, uint, VkQueryControlFlags, uint, void>)NativeLib.LoadFunctionPointer("vkCmdBeginQueryIndexedEXT");
			vkCmdEndQueryIndexedEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkQueryPool, uint, uint, void>)NativeLib.LoadFunctionPointer("vkCmdEndQueryIndexedEXT");
			vkCmdDrawIndirectByteCountEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkBuffer, ulong, uint, uint, void>)NativeLib.LoadFunctionPointer("vkCmdDrawIndirectByteCountEXT");
			vkCreateCuModuleNVX_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkCuModuleCreateInfoNVX*, VkAllocationCallbacks*, VkCuModuleNVX*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateCuModuleNVX");
			vkCreateCuFunctionNVX_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkCuFunctionCreateInfoNVX*, VkAllocationCallbacks*, VkCuFunctionNVX*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateCuFunctionNVX");
			vkDestroyCuModuleNVX_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkCuModuleNVX, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyCuModuleNVX");
			vkDestroyCuFunctionNVX_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkCuFunctionNVX, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyCuFunctionNVX");
			vkCmdCuLaunchKernelNVX_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCuLaunchInfoNVX*, void>)NativeLib.LoadFunctionPointer("vkCmdCuLaunchKernelNVX");
			vkGetImageViewHandleNVX_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkImageViewHandleInfoNVX*, uint>)NativeLib.LoadFunctionPointer("vkGetImageViewHandleNVX");
			vkGetImageViewHandle64NVX_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkImageViewHandleInfoNVX*, ulong>)NativeLib.LoadFunctionPointer("vkGetImageViewHandle64NVX");
			vkGetImageViewAddressNVX_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkImageView, VkImageViewAddressPropertiesNVX*, VkResult>)NativeLib.LoadFunctionPointer("vkGetImageViewAddressNVX");
			vkGetDeviceCombinedImageSamplerIndexNVX_ptr = (delegate* unmanaged[Cdecl]<VkDevice, ulong, ulong, ulong>)NativeLib.LoadFunctionPointer("vkGetDeviceCombinedImageSamplerIndexNVX");
			vkGetShaderInfoAMD_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkPipeline, VkShaderStageFlags, VkShaderInfoTypeAMD, UIntPtr*, void*, VkResult>)NativeLib.LoadFunctionPointer("vkGetShaderInfoAMD");
			vkCreateStreamDescriptorSurfaceGGP_ptr = (delegate* unmanaged[Cdecl]<VkInstance, VkStreamDescriptorSurfaceCreateInfoGGP*, VkAllocationCallbacks*, VkSurfaceKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateStreamDescriptorSurfaceGGP");
			vkGetPhysicalDeviceExternalImageFormatPropertiesNV_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkFormat, VkImageType, VkImageTiling, VkImageUsageFlags, VkImageCreateFlags, VkExternalMemoryHandleTypeFlagsNV, VkExternalImageFormatPropertiesNV*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceExternalImageFormatPropertiesNV");
			vkGetMemoryWin32HandleNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDeviceMemory, VkExternalMemoryHandleTypeFlagsNV, IntPtr, VkResult>)NativeLib.LoadFunctionPointer("vkGetMemoryWin32HandleNV");
			vkCreateViSurfaceNN_ptr = (delegate* unmanaged[Cdecl]<VkInstance, VkViSurfaceCreateInfoNN*, VkAllocationCallbacks*, VkSurfaceKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateViSurfaceNN");
			vkGetMemoryWin32HandleKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkMemoryGetWin32HandleInfoKHR*, IntPtr, VkResult>)NativeLib.LoadFunctionPointer("vkGetMemoryWin32HandleKHR");
			vkGetMemoryWin32HandlePropertiesKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkExternalMemoryHandleTypeFlags, IntPtr, VkMemoryWin32HandlePropertiesKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkGetMemoryWin32HandlePropertiesKHR");
			vkGetMemoryFdKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkMemoryGetFdInfoKHR*, int*, VkResult>)NativeLib.LoadFunctionPointer("vkGetMemoryFdKHR");
			vkGetMemoryFdPropertiesKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkExternalMemoryHandleTypeFlags, int, VkMemoryFdPropertiesKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkGetMemoryFdPropertiesKHR");
			vkImportSemaphoreWin32HandleKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkImportSemaphoreWin32HandleInfoKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkImportSemaphoreWin32HandleKHR");
			vkGetSemaphoreWin32HandleKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkSemaphoreGetWin32HandleInfoKHR*, IntPtr, VkResult>)NativeLib.LoadFunctionPointer("vkGetSemaphoreWin32HandleKHR");
			vkImportSemaphoreFdKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkImportSemaphoreFdInfoKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkImportSemaphoreFdKHR");
			vkGetSemaphoreFdKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkSemaphoreGetFdInfoKHR*, int*, VkResult>)NativeLib.LoadFunctionPointer("vkGetSemaphoreFdKHR");
			vkCmdBeginConditionalRenderingEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkConditionalRenderingBeginInfoEXT*, void>)NativeLib.LoadFunctionPointer("vkCmdBeginConditionalRenderingEXT");
			vkCmdEndConditionalRenderingEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, void>)NativeLib.LoadFunctionPointer("vkCmdEndConditionalRenderingEXT");
			vkCmdSetViewportWScalingNV_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkViewportWScalingNV*, void>)NativeLib.LoadFunctionPointer("vkCmdSetViewportWScalingNV");
			vkReleaseDisplayEXT_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkDisplayKHR, VkResult>)NativeLib.LoadFunctionPointer("vkReleaseDisplayEXT");
			vkAcquireXlibDisplayEXT_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, IntPtr, VkDisplayKHR, VkResult>)NativeLib.LoadFunctionPointer("vkAcquireXlibDisplayEXT");
			vkGetRandROutputDisplayEXT_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, IntPtr, IntPtr, VkDisplayKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkGetRandROutputDisplayEXT");
			vkGetPhysicalDeviceSurfaceCapabilities2EXT_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkSurfaceKHR, VkSurfaceCapabilities2EXT*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceSurfaceCapabilities2EXT");
			vkDisplayPowerControlEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDisplayKHR, VkDisplayPowerInfoEXT*, VkResult>)NativeLib.LoadFunctionPointer("vkDisplayPowerControlEXT");
			vkRegisterDeviceEventEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDeviceEventInfoEXT*, VkAllocationCallbacks*, VkFence*, VkResult>)NativeLib.LoadFunctionPointer("vkRegisterDeviceEventEXT");
			vkRegisterDisplayEventEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDisplayKHR, VkDisplayEventInfoEXT*, VkAllocationCallbacks*, VkFence*, VkResult>)NativeLib.LoadFunctionPointer("vkRegisterDisplayEventEXT");
			vkGetSwapchainCounterEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkSwapchainKHR, VkSurfaceCounterFlagsEXT, ulong*, VkResult>)NativeLib.LoadFunctionPointer("vkGetSwapchainCounterEXT");
			vkGetRefreshCycleDurationGOOGLE_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkSwapchainKHR, VkRefreshCycleDurationGOOGLE*, VkResult>)NativeLib.LoadFunctionPointer("vkGetRefreshCycleDurationGOOGLE");
			vkGetPastPresentationTimingGOOGLE_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkSwapchainKHR, uint*, VkPastPresentationTimingGOOGLE*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPastPresentationTimingGOOGLE");
			vkCmdSetDiscardRectangleEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkRect2D*, void>)NativeLib.LoadFunctionPointer("vkCmdSetDiscardRectangleEXT");
			vkCmdSetDiscardRectangleEnableEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void>)NativeLib.LoadFunctionPointer("vkCmdSetDiscardRectangleEnableEXT");
			vkCmdSetDiscardRectangleModeEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDiscardRectangleModeEXT, void>)NativeLib.LoadFunctionPointer("vkCmdSetDiscardRectangleModeEXT");
			vkSetHdrMetadataEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, uint, VkSwapchainKHR*, VkHdrMetadataEXT*, void>)NativeLib.LoadFunctionPointer("vkSetHdrMetadataEXT");
			vkGetSwapchainStatusKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkSwapchainKHR, VkResult>)NativeLib.LoadFunctionPointer("vkGetSwapchainStatusKHR");
			vkImportFenceWin32HandleKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkImportFenceWin32HandleInfoKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkImportFenceWin32HandleKHR");
			vkGetFenceWin32HandleKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkFenceGetWin32HandleInfoKHR*, IntPtr, VkResult>)NativeLib.LoadFunctionPointer("vkGetFenceWin32HandleKHR");
			vkImportFenceFdKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkImportFenceFdInfoKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkImportFenceFdKHR");
			vkGetFenceFdKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkFenceGetFdInfoKHR*, int*, VkResult>)NativeLib.LoadFunctionPointer("vkGetFenceFdKHR");
			vkEnumeratePhysicalDeviceQueueFamilyPerformanceQueryCountersKHR_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint, uint*, VkPerformanceCounterKHR*, VkPerformanceCounterDescriptionKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkEnumeratePhysicalDeviceQueueFamilyPerformanceQueryCountersKHR");
			vkGetPhysicalDeviceQueueFamilyPerformanceQueryPassesKHR_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkQueryPoolPerformanceCreateInfoKHR*, uint*, void>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceQueueFamilyPerformanceQueryPassesKHR");
			vkAcquireProfilingLockKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkAcquireProfilingLockInfoKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkAcquireProfilingLockKHR");
			vkReleaseProfilingLockKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, void>)NativeLib.LoadFunctionPointer("vkReleaseProfilingLockKHR");
			vkGetPhysicalDeviceSurfaceCapabilities2KHR_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceSurfaceInfo2KHR*, VkSurfaceCapabilities2KHR*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceSurfaceCapabilities2KHR");
			vkGetPhysicalDeviceSurfaceFormats2KHR_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceSurfaceInfo2KHR*, uint*, VkSurfaceFormat2KHR*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceSurfaceFormats2KHR");
			vkGetPhysicalDeviceDisplayProperties2KHR_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint*, VkDisplayProperties2KHR*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceDisplayProperties2KHR");
			vkGetPhysicalDeviceDisplayPlaneProperties2KHR_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint*, VkDisplayPlaneProperties2KHR*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceDisplayPlaneProperties2KHR");
			vkGetDisplayModeProperties2KHR_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkDisplayKHR, uint*, VkDisplayModeProperties2KHR*, VkResult>)NativeLib.LoadFunctionPointer("vkGetDisplayModeProperties2KHR");
			vkGetDisplayPlaneCapabilities2KHR_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkDisplayPlaneInfo2KHR*, VkDisplayPlaneCapabilities2KHR*, VkResult>)NativeLib.LoadFunctionPointer("vkGetDisplayPlaneCapabilities2KHR");
			vkCreateIOSSurfaceMVK_ptr = (delegate* unmanaged[Cdecl]<VkInstance, VkIOSSurfaceCreateInfoMVK*, VkAllocationCallbacks*, VkSurfaceKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateIOSSurfaceMVK");
			vkCreateMacOSSurfaceMVK_ptr = (delegate* unmanaged[Cdecl]<VkInstance, VkMacOSSurfaceCreateInfoMVK*, VkAllocationCallbacks*, VkSurfaceKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateMacOSSurfaceMVK");
			vkSetDebugUtilsObjectNameEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDebugUtilsObjectNameInfoEXT*, VkResult>)NativeLib.LoadFunctionPointer("vkSetDebugUtilsObjectNameEXT");
			vkSetDebugUtilsObjectTagEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDebugUtilsObjectTagInfoEXT*, VkResult>)NativeLib.LoadFunctionPointer("vkSetDebugUtilsObjectTagEXT");
			vkQueueBeginDebugUtilsLabelEXT_ptr = (delegate* unmanaged[Cdecl]<VkQueue, VkDebugUtilsLabelEXT*, void>)NativeLib.LoadFunctionPointer("vkQueueBeginDebugUtilsLabelEXT");
			vkQueueEndDebugUtilsLabelEXT_ptr = (delegate* unmanaged[Cdecl]<VkQueue, void>)NativeLib.LoadFunctionPointer("vkQueueEndDebugUtilsLabelEXT");
			vkQueueInsertDebugUtilsLabelEXT_ptr = (delegate* unmanaged[Cdecl]<VkQueue, VkDebugUtilsLabelEXT*, void>)NativeLib.LoadFunctionPointer("vkQueueInsertDebugUtilsLabelEXT");
			vkCmdBeginDebugUtilsLabelEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDebugUtilsLabelEXT*, void>)NativeLib.LoadFunctionPointer("vkCmdBeginDebugUtilsLabelEXT");
			vkCmdEndDebugUtilsLabelEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, void>)NativeLib.LoadFunctionPointer("vkCmdEndDebugUtilsLabelEXT");
			vkCmdInsertDebugUtilsLabelEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDebugUtilsLabelEXT*, void>)NativeLib.LoadFunctionPointer("vkCmdInsertDebugUtilsLabelEXT");
			vkCreateDebugUtilsMessengerEXT_ptr = (delegate* unmanaged[Cdecl]<VkInstance, VkDebugUtilsMessengerCreateInfoEXT*, VkAllocationCallbacks*, VkDebugUtilsMessengerEXT*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateDebugUtilsMessengerEXT");
			vkDestroyDebugUtilsMessengerEXT_ptr = (delegate* unmanaged[Cdecl]<VkInstance, VkDebugUtilsMessengerEXT, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyDebugUtilsMessengerEXT");
			vkSubmitDebugUtilsMessageEXT_ptr = (delegate* unmanaged[Cdecl]<VkInstance, VkDebugUtilsMessageSeverityFlagsEXT, VkDebugUtilsMessageTypeFlagsEXT, VkDebugUtilsMessengerCallbackDataEXT*, void>)NativeLib.LoadFunctionPointer("vkSubmitDebugUtilsMessageEXT");
			vkGetAndroidHardwareBufferPropertiesANDROID_ptr = (delegate* unmanaged[Cdecl]<VkDevice, IntPtr, VkAndroidHardwareBufferPropertiesANDROID*, VkResult>)NativeLib.LoadFunctionPointer("vkGetAndroidHardwareBufferPropertiesANDROID");
			vkGetMemoryAndroidHardwareBufferANDROID_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkMemoryGetAndroidHardwareBufferInfoANDROID*, IntPtr, VkResult>)NativeLib.LoadFunctionPointer("vkGetMemoryAndroidHardwareBufferANDROID");
			vkCreateGpaSessionAMD_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkGpaSessionCreateInfoAMD*, VkAllocationCallbacks*, VkGpaSessionAMD*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateGpaSessionAMD");
			vkDestroyGpaSessionAMD_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkGpaSessionAMD, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyGpaSessionAMD");
			vkSetGpaDeviceClockModeAMD_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkGpaDeviceClockModeInfoAMD*, VkResult>)NativeLib.LoadFunctionPointer("vkSetGpaDeviceClockModeAMD");
			vkGetGpaDeviceClockInfoAMD_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkGpaDeviceGetClockInfoAMD*, VkResult>)NativeLib.LoadFunctionPointer("vkGetGpaDeviceClockInfoAMD");
			vkCmdBeginGpaSessionAMD_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkGpaSessionAMD, VkResult>)NativeLib.LoadFunctionPointer("vkCmdBeginGpaSessionAMD");
			vkCmdEndGpaSessionAMD_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkGpaSessionAMD, VkResult>)NativeLib.LoadFunctionPointer("vkCmdEndGpaSessionAMD");
			vkCmdBeginGpaSampleAMD_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkGpaSessionAMD, VkGpaSampleBeginInfoAMD*, uint*, VkResult>)NativeLib.LoadFunctionPointer("vkCmdBeginGpaSampleAMD");
			vkCmdEndGpaSampleAMD_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkGpaSessionAMD, uint, void>)NativeLib.LoadFunctionPointer("vkCmdEndGpaSampleAMD");
			vkGetGpaSessionStatusAMD_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkGpaSessionAMD, VkResult>)NativeLib.LoadFunctionPointer("vkGetGpaSessionStatusAMD");
			vkGetGpaSessionResultsAMD_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkGpaSessionAMD, uint, UIntPtr*, void*, VkResult>)NativeLib.LoadFunctionPointer("vkGetGpaSessionResultsAMD");
			vkResetGpaSessionAMD_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkGpaSessionAMD, VkResult>)NativeLib.LoadFunctionPointer("vkResetGpaSessionAMD");
			vkCmdCopyGpaSessionResultsAMD_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkGpaSessionAMD, void>)NativeLib.LoadFunctionPointer("vkCmdCopyGpaSessionResultsAMD");
			vkCreateExecutionGraphPipelinesAMDX_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkPipelineCache, uint, VkExecutionGraphPipelineCreateInfoAMDX*, VkAllocationCallbacks*, VkPipeline*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateExecutionGraphPipelinesAMDX");
			vkGetExecutionGraphPipelineScratchSizeAMDX_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkPipeline, VkExecutionGraphPipelineScratchSizeAMDX*, VkResult>)NativeLib.LoadFunctionPointer("vkGetExecutionGraphPipelineScratchSizeAMDX");
			vkGetExecutionGraphPipelineNodeIndexAMDX_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkPipeline, VkPipelineShaderStageNodeCreateInfoAMDX*, uint*, VkResult>)NativeLib.LoadFunctionPointer("vkGetExecutionGraphPipelineNodeIndexAMDX");
			vkCmdInitializeGraphScratchMemoryAMDX_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPipeline, ulong, ulong, void>)NativeLib.LoadFunctionPointer("vkCmdInitializeGraphScratchMemoryAMDX");
			vkCmdDispatchGraphAMDX_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, ulong, ulong, VkDispatchGraphCountInfoAMDX*, void>)NativeLib.LoadFunctionPointer("vkCmdDispatchGraphAMDX");
			vkCmdDispatchGraphIndirectAMDX_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, ulong, ulong, VkDispatchGraphCountInfoAMDX*, void>)NativeLib.LoadFunctionPointer("vkCmdDispatchGraphIndirectAMDX");
			vkCmdDispatchGraphIndirectCountAMDX_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, ulong, ulong, ulong, void>)NativeLib.LoadFunctionPointer("vkCmdDispatchGraphIndirectCountAMDX");
			vkWriteSamplerDescriptorsEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, uint, VkSamplerCreateInfo*, VkHostAddressRangeEXT*, VkResult>)NativeLib.LoadFunctionPointer("vkWriteSamplerDescriptorsEXT");
			vkWriteResourceDescriptorsEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, uint, VkResourceDescriptorInfoEXT*, VkHostAddressRangeEXT*, VkResult>)NativeLib.LoadFunctionPointer("vkWriteResourceDescriptorsEXT");
			vkCmdBindSamplerHeapEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBindHeapInfoEXT*, void>)NativeLib.LoadFunctionPointer("vkCmdBindSamplerHeapEXT");
			vkCmdBindResourceHeapEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBindHeapInfoEXT*, void>)NativeLib.LoadFunctionPointer("vkCmdBindResourceHeapEXT");
			vkCmdPushDataEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPushDataInfoEXT*, void>)NativeLib.LoadFunctionPointer("vkCmdPushDataEXT");
			vkGetImageOpaqueCaptureDataEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, uint, VkImage*, VkHostAddressRangeEXT*, VkResult>)NativeLib.LoadFunctionPointer("vkGetImageOpaqueCaptureDataEXT");
			vkGetPhysicalDeviceDescriptorSizeEXT_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkDescriptorType, ulong>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceDescriptorSizeEXT");
			vkRegisterCustomBorderColorEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkSamplerCustomBorderColorCreateInfoEXT*, VkBool32, uint*, VkResult>)NativeLib.LoadFunctionPointer("vkRegisterCustomBorderColorEXT");
			vkUnregisterCustomBorderColorEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, uint, void>)NativeLib.LoadFunctionPointer("vkUnregisterCustomBorderColorEXT");
			vkGetTensorOpaqueCaptureDataARM_ptr = (delegate* unmanaged[Cdecl]<VkDevice, uint, VkTensorARM*, VkHostAddressRangeEXT*, VkResult>)NativeLib.LoadFunctionPointer("vkGetTensorOpaqueCaptureDataARM");
			vkCmdSetSampleLocationsEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkSampleLocationsInfoEXT*, void>)NativeLib.LoadFunctionPointer("vkCmdSetSampleLocationsEXT");
			vkGetPhysicalDeviceMultisamplePropertiesEXT_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkSampleCountFlags, VkMultisamplePropertiesEXT*, void>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceMultisamplePropertiesEXT");
			vkCreateAccelerationStructureKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkAccelerationStructureCreateInfoKHR*, VkAllocationCallbacks*, VkAccelerationStructureKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateAccelerationStructureKHR");
			vkDestroyAccelerationStructureKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkAccelerationStructureKHR, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyAccelerationStructureKHR");
			vkCmdBuildAccelerationStructuresKHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkAccelerationStructureBuildGeometryInfoKHR*, VkAccelerationStructureBuildRangeInfoKHR**, void>)NativeLib.LoadFunctionPointer("vkCmdBuildAccelerationStructuresKHR");
			vkCmdBuildAccelerationStructuresIndirectKHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkAccelerationStructureBuildGeometryInfoKHR*, ulong*, uint*, uint**, void>)NativeLib.LoadFunctionPointer("vkCmdBuildAccelerationStructuresIndirectKHR");
			vkBuildAccelerationStructuresKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDeferredOperationKHR, uint, VkAccelerationStructureBuildGeometryInfoKHR*, VkAccelerationStructureBuildRangeInfoKHR**, VkResult>)NativeLib.LoadFunctionPointer("vkBuildAccelerationStructuresKHR");
			vkCopyAccelerationStructureKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDeferredOperationKHR, VkCopyAccelerationStructureInfoKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkCopyAccelerationStructureKHR");
			vkCopyAccelerationStructureToMemoryKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDeferredOperationKHR, VkCopyAccelerationStructureToMemoryInfoKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkCopyAccelerationStructureToMemoryKHR");
			vkCopyMemoryToAccelerationStructureKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDeferredOperationKHR, VkCopyMemoryToAccelerationStructureInfoKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkCopyMemoryToAccelerationStructureKHR");
			vkWriteAccelerationStructuresPropertiesKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, uint, VkAccelerationStructureKHR*, VkQueryType, UIntPtr, void*, UIntPtr, VkResult>)NativeLib.LoadFunctionPointer("vkWriteAccelerationStructuresPropertiesKHR");
			vkCmdCopyAccelerationStructureKHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCopyAccelerationStructureInfoKHR*, void>)NativeLib.LoadFunctionPointer("vkCmdCopyAccelerationStructureKHR");
			vkCmdCopyAccelerationStructureToMemoryKHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCopyAccelerationStructureToMemoryInfoKHR*, void>)NativeLib.LoadFunctionPointer("vkCmdCopyAccelerationStructureToMemoryKHR");
			vkCmdCopyMemoryToAccelerationStructureKHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCopyMemoryToAccelerationStructureInfoKHR*, void>)NativeLib.LoadFunctionPointer("vkCmdCopyMemoryToAccelerationStructureKHR");
			vkGetAccelerationStructureDeviceAddressKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkAccelerationStructureDeviceAddressInfoKHR*, ulong>)NativeLib.LoadFunctionPointer("vkGetAccelerationStructureDeviceAddressKHR");
			vkCmdWriteAccelerationStructuresPropertiesKHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkAccelerationStructureKHR*, VkQueryType, VkQueryPool, uint, void>)NativeLib.LoadFunctionPointer("vkCmdWriteAccelerationStructuresPropertiesKHR");
			vkGetDeviceAccelerationStructureCompatibilityKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkAccelerationStructureVersionInfoKHR*, VkAccelerationStructureCompatibilityKHR*, void>)NativeLib.LoadFunctionPointer("vkGetDeviceAccelerationStructureCompatibilityKHR");
			vkGetAccelerationStructureBuildSizesKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkAccelerationStructureBuildTypeKHR, VkAccelerationStructureBuildGeometryInfoKHR*, uint*, VkAccelerationStructureBuildSizesInfoKHR*, void>)NativeLib.LoadFunctionPointer("vkGetAccelerationStructureBuildSizesKHR");
			vkCmdTraceRaysKHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkStridedDeviceAddressRegionKHR*, VkStridedDeviceAddressRegionKHR*, VkStridedDeviceAddressRegionKHR*, VkStridedDeviceAddressRegionKHR*, uint, uint, uint, void>)NativeLib.LoadFunctionPointer("vkCmdTraceRaysKHR");
			vkCreateRayTracingPipelinesKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDeferredOperationKHR, VkPipelineCache, uint, VkRayTracingPipelineCreateInfoKHR*, VkAllocationCallbacks*, VkPipeline*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateRayTracingPipelinesKHR");
			vkGetRayTracingShaderGroupHandlesKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkPipeline, uint, uint, UIntPtr, void*, VkResult>)NativeLib.LoadFunctionPointer("vkGetRayTracingShaderGroupHandlesKHR");
			vkGetRayTracingCaptureReplayShaderGroupHandlesKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkPipeline, uint, uint, UIntPtr, void*, VkResult>)NativeLib.LoadFunctionPointer("vkGetRayTracingCaptureReplayShaderGroupHandlesKHR");
			vkCmdTraceRaysIndirectKHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkStridedDeviceAddressRegionKHR*, VkStridedDeviceAddressRegionKHR*, VkStridedDeviceAddressRegionKHR*, VkStridedDeviceAddressRegionKHR*, ulong, void>)NativeLib.LoadFunctionPointer("vkCmdTraceRaysIndirectKHR");
			vkGetRayTracingShaderGroupStackSizeKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkPipeline, uint, VkShaderGroupShaderKHR, ulong>)NativeLib.LoadFunctionPointer("vkGetRayTracingShaderGroupStackSizeKHR");
			vkCmdSetRayTracingPipelineStackSizeKHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, void>)NativeLib.LoadFunctionPointer("vkCmdSetRayTracingPipelineStackSizeKHR");
			vkGetImageDrmFormatModifierPropertiesEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkImage, VkImageDrmFormatModifierPropertiesEXT*, VkResult>)NativeLib.LoadFunctionPointer("vkGetImageDrmFormatModifierPropertiesEXT");
			vkCreateValidationCacheEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkValidationCacheCreateInfoEXT*, VkAllocationCallbacks*, VkValidationCacheEXT*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateValidationCacheEXT");
			vkDestroyValidationCacheEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkValidationCacheEXT, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyValidationCacheEXT");
			vkMergeValidationCachesEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkValidationCacheEXT, uint, VkValidationCacheEXT*, VkResult>)NativeLib.LoadFunctionPointer("vkMergeValidationCachesEXT");
			vkGetValidationCacheDataEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkValidationCacheEXT, UIntPtr*, void*, VkResult>)NativeLib.LoadFunctionPointer("vkGetValidationCacheDataEXT");
			vkCmdBindShadingRateImageNV_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkImageView, VkImageLayout, void>)NativeLib.LoadFunctionPointer("vkCmdBindShadingRateImageNV");
			vkCmdSetViewportShadingRatePaletteNV_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkShadingRatePaletteNV*, void>)NativeLib.LoadFunctionPointer("vkCmdSetViewportShadingRatePaletteNV");
			vkCmdSetCoarseSampleOrderNV_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCoarseSampleOrderTypeNV, uint, VkCoarseSampleOrderCustomNV*, void>)NativeLib.LoadFunctionPointer("vkCmdSetCoarseSampleOrderNV");
			vkCreateAccelerationStructureNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkAccelerationStructureCreateInfoNV*, VkAllocationCallbacks*, VkAccelerationStructureNV*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateAccelerationStructureNV");
			vkDestroyAccelerationStructureNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkAccelerationStructureNV, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyAccelerationStructureNV");
			vkGetAccelerationStructureMemoryRequirementsNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkAccelerationStructureMemoryRequirementsInfoNV*, VkMemoryRequirements2*, void>)NativeLib.LoadFunctionPointer("vkGetAccelerationStructureMemoryRequirementsNV");
			vkBindAccelerationStructureMemoryNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, uint, VkBindAccelerationStructureMemoryInfoNV*, VkResult>)NativeLib.LoadFunctionPointer("vkBindAccelerationStructureMemoryNV");
			vkCmdBuildAccelerationStructureNV_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkAccelerationStructureInfoNV*, VkBuffer, ulong, VkBool32, VkAccelerationStructureNV, VkAccelerationStructureNV, VkBuffer, ulong, void>)NativeLib.LoadFunctionPointer("vkCmdBuildAccelerationStructureNV");
			vkCmdCopyAccelerationStructureNV_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkAccelerationStructureNV, VkAccelerationStructureNV, VkCopyAccelerationStructureModeKHR, void>)NativeLib.LoadFunctionPointer("vkCmdCopyAccelerationStructureNV");
			vkCmdTraceRaysNV_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuffer, ulong, VkBuffer, ulong, ulong, VkBuffer, ulong, ulong, VkBuffer, ulong, ulong, uint, uint, uint, void>)NativeLib.LoadFunctionPointer("vkCmdTraceRaysNV");
			vkCreateRayTracingPipelinesNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkPipelineCache, uint, VkRayTracingPipelineCreateInfoNV*, VkAllocationCallbacks*, VkPipeline*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateRayTracingPipelinesNV");
			vkGetAccelerationStructureHandleNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkAccelerationStructureNV, UIntPtr, void*, VkResult>)NativeLib.LoadFunctionPointer("vkGetAccelerationStructureHandleNV");
			vkCmdWriteAccelerationStructuresPropertiesNV_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkAccelerationStructureNV*, VkQueryType, VkQueryPool, uint, void>)NativeLib.LoadFunctionPointer("vkCmdWriteAccelerationStructuresPropertiesNV");
			vkCompileDeferredNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkPipeline, uint, VkResult>)NativeLib.LoadFunctionPointer("vkCompileDeferredNV");
			vkGetMemoryHostPointerPropertiesEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkExternalMemoryHandleTypeFlags, void*, VkMemoryHostPointerPropertiesEXT*, VkResult>)NativeLib.LoadFunctionPointer("vkGetMemoryHostPointerPropertiesEXT");
			vkCmdWriteBufferMarkerAMD_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPipelineStageFlags, VkBuffer, ulong, uint, void>)NativeLib.LoadFunctionPointer("vkCmdWriteBufferMarkerAMD");
			vkCmdWriteBufferMarker2AMD_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, ulong, VkBuffer, ulong, uint, void>)NativeLib.LoadFunctionPointer("vkCmdWriteBufferMarker2AMD");
			vkGetPhysicalDeviceCalibrateableTimeDomainsKHR_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint*, VkTimeDomainKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceCalibrateableTimeDomainsKHR");
			vkGetCalibratedTimestampsKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, uint, VkCalibratedTimestampInfoKHR*, ulong*, ulong*, VkResult>)NativeLib.LoadFunctionPointer("vkGetCalibratedTimestampsKHR");
			vkCmdDrawMeshTasksNV_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, void>)NativeLib.LoadFunctionPointer("vkCmdDrawMeshTasksNV");
			vkCmdDrawMeshTasksIndirectNV_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuffer, ulong, uint, uint, void>)NativeLib.LoadFunctionPointer("vkCmdDrawMeshTasksIndirectNV");
			vkCmdDrawMeshTasksIndirectCountNV_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuffer, ulong, VkBuffer, ulong, uint, uint, void>)NativeLib.LoadFunctionPointer("vkCmdDrawMeshTasksIndirectCountNV");
			vkCmdSetExclusiveScissorEnableNV_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkBool32*, void>)NativeLib.LoadFunctionPointer("vkCmdSetExclusiveScissorEnableNV");
			vkCmdSetExclusiveScissorNV_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkRect2D*, void>)NativeLib.LoadFunctionPointer("vkCmdSetExclusiveScissorNV");
			vkCmdSetCheckpointNV_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, void*, void>)NativeLib.LoadFunctionPointer("vkCmdSetCheckpointNV");
			vkGetQueueCheckpointDataNV_ptr = (delegate* unmanaged[Cdecl]<VkQueue, uint*, VkCheckpointDataNV*, void>)NativeLib.LoadFunctionPointer("vkGetQueueCheckpointDataNV");
			vkGetQueueCheckpointData2NV_ptr = (delegate* unmanaged[Cdecl]<VkQueue, uint*, VkCheckpointData2NV*, void>)NativeLib.LoadFunctionPointer("vkGetQueueCheckpointData2NV");
			vkSetSwapchainPresentTimingQueueSizeEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkSwapchainKHR, uint, VkResult>)NativeLib.LoadFunctionPointer("vkSetSwapchainPresentTimingQueueSizeEXT");
			vkGetSwapchainTimingPropertiesEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkSwapchainKHR, VkSwapchainTimingPropertiesEXT*, ulong*, VkResult>)NativeLib.LoadFunctionPointer("vkGetSwapchainTimingPropertiesEXT");
			vkGetSwapchainTimeDomainPropertiesEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkSwapchainKHR, VkSwapchainTimeDomainPropertiesEXT*, ulong*, VkResult>)NativeLib.LoadFunctionPointer("vkGetSwapchainTimeDomainPropertiesEXT");
			vkGetPastPresentationTimingEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkPastPresentationTimingInfoEXT*, VkPastPresentationTimingPropertiesEXT*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPastPresentationTimingEXT");
			vkInitializePerformanceApiINTEL_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkInitializePerformanceApiInfoINTEL*, VkResult>)NativeLib.LoadFunctionPointer("vkInitializePerformanceApiINTEL");
			vkUninitializePerformanceApiINTEL_ptr = (delegate* unmanaged[Cdecl]<VkDevice, void>)NativeLib.LoadFunctionPointer("vkUninitializePerformanceApiINTEL");
			vkCmdSetPerformanceMarkerINTEL_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPerformanceMarkerInfoINTEL*, VkResult>)NativeLib.LoadFunctionPointer("vkCmdSetPerformanceMarkerINTEL");
			vkCmdSetPerformanceStreamMarkerINTEL_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPerformanceStreamMarkerInfoINTEL*, VkResult>)NativeLib.LoadFunctionPointer("vkCmdSetPerformanceStreamMarkerINTEL");
			vkCmdSetPerformanceOverrideINTEL_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPerformanceOverrideInfoINTEL*, VkResult>)NativeLib.LoadFunctionPointer("vkCmdSetPerformanceOverrideINTEL");
			vkAcquirePerformanceConfigurationINTEL_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkPerformanceConfigurationAcquireInfoINTEL*, VkPerformanceConfigurationINTEL*, VkResult>)NativeLib.LoadFunctionPointer("vkAcquirePerformanceConfigurationINTEL");
			vkReleasePerformanceConfigurationINTEL_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkPerformanceConfigurationINTEL, VkResult>)NativeLib.LoadFunctionPointer("vkReleasePerformanceConfigurationINTEL");
			vkQueueSetPerformanceConfigurationINTEL_ptr = (delegate* unmanaged[Cdecl]<VkQueue, VkPerformanceConfigurationINTEL, VkResult>)NativeLib.LoadFunctionPointer("vkQueueSetPerformanceConfigurationINTEL");
			vkGetPerformanceParameterINTEL_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkPerformanceParameterTypeINTEL, VkPerformanceValueINTEL*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPerformanceParameterINTEL");
			vkSetLocalDimmingAMD_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkSwapchainKHR, VkBool32, void>)NativeLib.LoadFunctionPointer("vkSetLocalDimmingAMD");
			vkCreateImagePipeSurfaceFUCHSIA_ptr = (delegate* unmanaged[Cdecl]<VkInstance, VkImagePipeSurfaceCreateInfoFUCHSIA*, VkAllocationCallbacks*, VkSurfaceKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateImagePipeSurfaceFUCHSIA");
			vkCreateMetalSurfaceEXT_ptr = (delegate* unmanaged[Cdecl]<VkInstance, VkMetalSurfaceCreateInfoEXT*, VkAllocationCallbacks*, VkSurfaceKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateMetalSurfaceEXT");
			vkGetPhysicalDeviceFragmentShadingRatesKHR_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint*, VkPhysicalDeviceFragmentShadingRateKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceFragmentShadingRatesKHR");
			vkCmdSetFragmentShadingRateKHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkExtent2D*, VkFragmentShadingRateCombinerOpKHR*, void>)NativeLib.LoadFunctionPointer("vkCmdSetFragmentShadingRateKHR");
			vkWaitForPresentKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkSwapchainKHR, ulong, ulong, VkResult>)NativeLib.LoadFunctionPointer("vkWaitForPresentKHR");
			vkGetPhysicalDeviceCooperativeMatrixPropertiesNV_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint*, VkCooperativeMatrixPropertiesNV*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceCooperativeMatrixPropertiesNV");
			vkGetPhysicalDeviceSupportedFramebufferMixedSamplesCombinationsNV_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint*, VkFramebufferMixedSamplesCombinationNV*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceSupportedFramebufferMixedSamplesCombinationsNV");
			vkGetPhysicalDeviceSurfacePresentModes2EXT_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceSurfaceInfo2KHR*, uint*, VkPresentModeKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceSurfacePresentModes2EXT");
			vkAcquireFullScreenExclusiveModeEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkSwapchainKHR, VkResult>)NativeLib.LoadFunctionPointer("vkAcquireFullScreenExclusiveModeEXT");
			vkReleaseFullScreenExclusiveModeEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkSwapchainKHR, VkResult>)NativeLib.LoadFunctionPointer("vkReleaseFullScreenExclusiveModeEXT");
			vkGetDeviceGroupSurfacePresentModes2EXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkPhysicalDeviceSurfaceInfo2KHR*, VkDeviceGroupPresentModeFlagsKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkGetDeviceGroupSurfacePresentModes2EXT");
			vkCreateHeadlessSurfaceEXT_ptr = (delegate* unmanaged[Cdecl]<VkInstance, VkHeadlessSurfaceCreateInfoEXT*, VkAllocationCallbacks*, VkSurfaceKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateHeadlessSurfaceEXT");
			vkCreateDeferredOperationKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkAllocationCallbacks*, VkDeferredOperationKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateDeferredOperationKHR");
			vkDestroyDeferredOperationKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDeferredOperationKHR, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyDeferredOperationKHR");
			vkGetDeferredOperationMaxConcurrencyKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDeferredOperationKHR, uint>)NativeLib.LoadFunctionPointer("vkGetDeferredOperationMaxConcurrencyKHR");
			vkGetDeferredOperationResultKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDeferredOperationKHR, VkResult>)NativeLib.LoadFunctionPointer("vkGetDeferredOperationResultKHR");
			vkDeferredOperationJoinKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDeferredOperationKHR, VkResult>)NativeLib.LoadFunctionPointer("vkDeferredOperationJoinKHR");
			vkGetPipelineExecutablePropertiesKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkPipelineInfoKHR*, uint*, VkPipelineExecutablePropertiesKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPipelineExecutablePropertiesKHR");
			vkGetPipelineExecutableStatisticsKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkPipelineExecutableInfoKHR*, uint*, VkPipelineExecutableStatisticKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPipelineExecutableStatisticsKHR");
			vkGetPipelineExecutableInternalRepresentationsKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkPipelineExecutableInfoKHR*, uint*, VkPipelineExecutableInternalRepresentationKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPipelineExecutableInternalRepresentationsKHR");
			vkReleaseSwapchainImagesKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkReleaseSwapchainImagesInfoKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkReleaseSwapchainImagesKHR");
			vkGetGeneratedCommandsMemoryRequirementsNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkGeneratedCommandsMemoryRequirementsInfoNV*, VkMemoryRequirements2*, void>)NativeLib.LoadFunctionPointer("vkGetGeneratedCommandsMemoryRequirementsNV");
			vkCmdPreprocessGeneratedCommandsNV_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkGeneratedCommandsInfoNV*, void>)NativeLib.LoadFunctionPointer("vkCmdPreprocessGeneratedCommandsNV");
			vkCmdExecuteGeneratedCommandsNV_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, VkGeneratedCommandsInfoNV*, void>)NativeLib.LoadFunctionPointer("vkCmdExecuteGeneratedCommandsNV");
			vkCmdBindPipelineShaderGroupNV_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPipelineBindPoint, VkPipeline, uint, void>)NativeLib.LoadFunctionPointer("vkCmdBindPipelineShaderGroupNV");
			vkCreateIndirectCommandsLayoutNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkIndirectCommandsLayoutCreateInfoNV*, VkAllocationCallbacks*, VkIndirectCommandsLayoutNV*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateIndirectCommandsLayoutNV");
			vkDestroyIndirectCommandsLayoutNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkIndirectCommandsLayoutNV, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyIndirectCommandsLayoutNV");
			vkCmdSetDepthBias2EXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDepthBiasInfoEXT*, void>)NativeLib.LoadFunctionPointer("vkCmdSetDepthBias2EXT");
			vkAcquireDrmDisplayEXT_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, int, VkDisplayKHR, VkResult>)NativeLib.LoadFunctionPointer("vkAcquireDrmDisplayEXT");
			vkGetDrmDisplayEXT_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, int, uint, VkDisplayKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkGetDrmDisplayEXT");
			vkGetPhysicalDeviceVideoEncodeQualityLevelPropertiesKHR_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceVideoEncodeQualityLevelInfoKHR*, VkVideoEncodeQualityLevelPropertiesKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceVideoEncodeQualityLevelPropertiesKHR");
			vkGetEncodedVideoSessionParametersKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkVideoEncodeSessionParametersGetInfoKHR*, VkVideoEncodeSessionParametersFeedbackInfoKHR*, UIntPtr*, void*, VkResult>)NativeLib.LoadFunctionPointer("vkGetEncodedVideoSessionParametersKHR");
			vkCmdEncodeVideoKHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkVideoEncodeInfoKHR*, void>)NativeLib.LoadFunctionPointer("vkCmdEncodeVideoKHR");
			vkQueueSetPerfHintQCOM_ptr = (delegate* unmanaged[Cdecl]<VkQueue, VkPerfHintInfoQCOM*, VkResult>)NativeLib.LoadFunctionPointer("vkQueueSetPerfHintQCOM");
			vkCreateCudaModuleNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkCudaModuleCreateInfoNV*, VkAllocationCallbacks*, VkCudaModuleNV*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateCudaModuleNV");
			vkGetCudaModuleCacheNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkCudaModuleNV, UIntPtr*, void*, VkResult>)NativeLib.LoadFunctionPointer("vkGetCudaModuleCacheNV");
			vkCreateCudaFunctionNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkCudaFunctionCreateInfoNV*, VkAllocationCallbacks*, VkCudaFunctionNV*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateCudaFunctionNV");
			vkDestroyCudaModuleNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkCudaModuleNV, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyCudaModuleNV");
			vkDestroyCudaFunctionNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkCudaFunctionNV, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyCudaFunctionNV");
			vkCmdCudaLaunchKernelNV_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCudaLaunchInfoNV*, void>)NativeLib.LoadFunctionPointer("vkCmdCudaLaunchKernelNV");
			vkCmdRefreshObjectsKHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkRefreshObjectListKHR*, void>)NativeLib.LoadFunctionPointer("vkCmdRefreshObjectsKHR");
			vkGetPhysicalDeviceRefreshableObjectTypesKHR_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint*, VkObjectType*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceRefreshableObjectTypesKHR");
			vkCmdDispatchTileQCOM_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDispatchTileInfoQCOM*, void>)NativeLib.LoadFunctionPointer("vkCmdDispatchTileQCOM");
			vkCmdBeginPerTileExecutionQCOM_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPerTileBeginInfoQCOM*, void>)NativeLib.LoadFunctionPointer("vkCmdBeginPerTileExecutionQCOM");
			vkCmdEndPerTileExecutionQCOM_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPerTileEndInfoQCOM*, void>)NativeLib.LoadFunctionPointer("vkCmdEndPerTileExecutionQCOM");
			vkSetLatencySleepModeLegacyNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkBool32, VkBool32, uint, void>)NativeLib.LoadFunctionPointer("vkSetLatencySleepModeLegacyNV");
			vkLatencySleepLegacyNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkSemaphore, ulong, void>)NativeLib.LoadFunctionPointer("vkLatencySleepLegacyNV");
			vkSetLatencyMarkerLegacyNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, ulong, uint, void>)NativeLib.LoadFunctionPointer("vkSetLatencyMarkerLegacyNV");
			vkGetLatencyTimingsLegacyNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, void*, void>)NativeLib.LoadFunctionPointer("vkGetLatencyTimingsLegacyNV");
			vkQueueNotifyOutOfBandLegacyNV_ptr = (delegate* unmanaged[Cdecl]<VkQueue, uint, void>)NativeLib.LoadFunctionPointer("vkQueueNotifyOutOfBandLegacyNV");
			vkGetSleepStatusLegacyNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkBool32*, void>)NativeLib.LoadFunctionPointer("vkGetSleepStatusLegacyNV");
			vkShutdownLatencyDeviceLegacyNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, void>)NativeLib.LoadFunctionPointer("vkShutdownLatencyDeviceLegacyNV");
			vkExportMetalObjectsEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkExportMetalObjectsInfoEXT*, void>)NativeLib.LoadFunctionPointer("vkExportMetalObjectsEXT");
			vkGetDescriptorSetLayoutSizeEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDescriptorSetLayout, ulong*, void>)NativeLib.LoadFunctionPointer("vkGetDescriptorSetLayoutSizeEXT");
			vkGetDescriptorSetLayoutBindingOffsetEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDescriptorSetLayout, uint, ulong*, void>)NativeLib.LoadFunctionPointer("vkGetDescriptorSetLayoutBindingOffsetEXT");
			vkGetDescriptorEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDescriptorGetInfoEXT*, UIntPtr, void*, void>)NativeLib.LoadFunctionPointer("vkGetDescriptorEXT");
			vkCmdBindDescriptorBuffersEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkDescriptorBufferBindingInfoEXT*, void>)NativeLib.LoadFunctionPointer("vkCmdBindDescriptorBuffersEXT");
			vkCmdSetDescriptorBufferOffsetsEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPipelineBindPoint, VkPipelineLayout, uint, uint, uint*, ulong*, void>)NativeLib.LoadFunctionPointer("vkCmdSetDescriptorBufferOffsetsEXT");
			vkCmdBindDescriptorBufferEmbeddedSamplersEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPipelineBindPoint, VkPipelineLayout, uint, void>)NativeLib.LoadFunctionPointer("vkCmdBindDescriptorBufferEmbeddedSamplersEXT");
			vkGetBufferOpaqueCaptureDescriptorDataEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkBufferCaptureDescriptorDataInfoEXT*, void*, VkResult>)NativeLib.LoadFunctionPointer("vkGetBufferOpaqueCaptureDescriptorDataEXT");
			vkGetImageOpaqueCaptureDescriptorDataEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkImageCaptureDescriptorDataInfoEXT*, void*, VkResult>)NativeLib.LoadFunctionPointer("vkGetImageOpaqueCaptureDescriptorDataEXT");
			vkGetImageViewOpaqueCaptureDescriptorDataEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkImageViewCaptureDescriptorDataInfoEXT*, void*, VkResult>)NativeLib.LoadFunctionPointer("vkGetImageViewOpaqueCaptureDescriptorDataEXT");
			vkGetSamplerOpaqueCaptureDescriptorDataEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkSamplerCaptureDescriptorDataInfoEXT*, void*, VkResult>)NativeLib.LoadFunctionPointer("vkGetSamplerOpaqueCaptureDescriptorDataEXT");
			vkGetAccelerationStructureOpaqueCaptureDescriptorDataEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkAccelerationStructureCaptureDescriptorDataInfoEXT*, void*, VkResult>)NativeLib.LoadFunctionPointer("vkGetAccelerationStructureOpaqueCaptureDescriptorDataEXT");
			vkCmdBindIndexBuffer3KHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBindIndexBuffer3InfoKHR*, void>)NativeLib.LoadFunctionPointer("vkCmdBindIndexBuffer3KHR");
			vkCmdBindVertexBuffers3KHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkBindVertexBuffer3InfoKHR*, void>)NativeLib.LoadFunctionPointer("vkCmdBindVertexBuffers3KHR");
			vkCmdDrawIndirect2KHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDrawIndirect2InfoKHR*, void>)NativeLib.LoadFunctionPointer("vkCmdDrawIndirect2KHR");
			vkCmdDrawIndexedIndirect2KHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDrawIndirect2InfoKHR*, void>)NativeLib.LoadFunctionPointer("vkCmdDrawIndexedIndirect2KHR");
			vkCmdDispatchIndirect2KHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDispatchIndirect2InfoKHR*, void>)NativeLib.LoadFunctionPointer("vkCmdDispatchIndirect2KHR");
			vkCmdCopyMemoryKHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCopyDeviceMemoryInfoKHR*, void>)NativeLib.LoadFunctionPointer("vkCmdCopyMemoryKHR");
			vkCmdCopyMemoryToImageKHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCopyDeviceMemoryImageInfoKHR*, void>)NativeLib.LoadFunctionPointer("vkCmdCopyMemoryToImageKHR");
			vkCmdCopyImageToMemoryKHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCopyDeviceMemoryImageInfoKHR*, void>)NativeLib.LoadFunctionPointer("vkCmdCopyImageToMemoryKHR");
			vkCmdUpdateMemoryKHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDeviceAddressRangeKHR*, VkAddressCommandFlagsKHR, ulong, void*, void>)NativeLib.LoadFunctionPointer("vkCmdUpdateMemoryKHR");
			vkCmdFillMemoryKHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDeviceAddressRangeKHR*, VkAddressCommandFlagsKHR, uint, void>)NativeLib.LoadFunctionPointer("vkCmdFillMemoryKHR");
			vkCmdCopyQueryPoolResultsToMemoryKHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkQueryPool, uint, uint, VkStridedDeviceAddressRangeKHR*, VkAddressCommandFlagsKHR, VkQueryResultFlags, void>)NativeLib.LoadFunctionPointer("vkCmdCopyQueryPoolResultsToMemoryKHR");
			vkCmdDrawIndirectCount2KHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDrawIndirectCount2InfoKHR*, void>)NativeLib.LoadFunctionPointer("vkCmdDrawIndirectCount2KHR");
			vkCmdDrawIndexedIndirectCount2KHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDrawIndirectCount2InfoKHR*, void>)NativeLib.LoadFunctionPointer("vkCmdDrawIndexedIndirectCount2KHR");
			vkCmdBeginConditionalRendering2EXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkConditionalRenderingBeginInfo2EXT*, void>)NativeLib.LoadFunctionPointer("vkCmdBeginConditionalRendering2EXT");
			vkCmdBindTransformFeedbackBuffers2EXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkBindTransformFeedbackBuffer2InfoEXT*, void>)NativeLib.LoadFunctionPointer("vkCmdBindTransformFeedbackBuffers2EXT");
			vkCmdBeginTransformFeedback2EXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkBindTransformFeedbackBuffer2InfoEXT*, void>)NativeLib.LoadFunctionPointer("vkCmdBeginTransformFeedback2EXT");
			vkCmdEndTransformFeedback2EXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkBindTransformFeedbackBuffer2InfoEXT*, void>)NativeLib.LoadFunctionPointer("vkCmdEndTransformFeedback2EXT");
			vkCmdDrawIndirectByteCount2EXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkBindTransformFeedbackBuffer2InfoEXT*, uint, uint, void>)NativeLib.LoadFunctionPointer("vkCmdDrawIndirectByteCount2EXT");
			vkCmdDrawMeshTasksIndirect2EXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDrawIndirect2InfoKHR*, void>)NativeLib.LoadFunctionPointer("vkCmdDrawMeshTasksIndirect2EXT");
			vkCmdDrawMeshTasksIndirectCount2EXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDrawIndirectCount2InfoKHR*, void>)NativeLib.LoadFunctionPointer("vkCmdDrawMeshTasksIndirectCount2EXT");
			vkCmdWriteMarkerToMemoryAMD_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkMemoryMarkerInfoAMD*, void>)NativeLib.LoadFunctionPointer("vkCmdWriteMarkerToMemoryAMD");
			vkCreateAccelerationStructure2KHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkAccelerationStructureCreateInfo2KHR*, VkAllocationCallbacks*, VkAccelerationStructureKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateAccelerationStructure2KHR");
			vkCmdSetFragmentShadingRateEnumNV_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkFragmentShadingRateNV, VkFragmentShadingRateCombinerOpKHR*, void>)NativeLib.LoadFunctionPointer("vkCmdSetFragmentShadingRateEnumNV");
			vkCmdDrawMeshTasksEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, uint, void>)NativeLib.LoadFunctionPointer("vkCmdDrawMeshTasksEXT");
			vkCmdDrawMeshTasksIndirectEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuffer, ulong, uint, uint, void>)NativeLib.LoadFunctionPointer("vkCmdDrawMeshTasksIndirectEXT");
			vkCmdDrawMeshTasksIndirectCountEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuffer, ulong, VkBuffer, ulong, uint, uint, void>)NativeLib.LoadFunctionPointer("vkCmdDrawMeshTasksIndirectCountEXT");
			vkGetDeviceFaultInfoEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDeviceFaultCountsEXT*, VkDeviceFaultInfoEXT*, VkResult>)NativeLib.LoadFunctionPointer("vkGetDeviceFaultInfoEXT");
			vkAcquireWinrtDisplayNV_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkDisplayKHR, VkResult>)NativeLib.LoadFunctionPointer("vkAcquireWinrtDisplayNV");
			vkGetWinrtDisplayNV_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint, VkDisplayKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkGetWinrtDisplayNV");
			vkCreateDirectFBSurfaceEXT_ptr = (delegate* unmanaged[Cdecl]<VkInstance, VkDirectFBSurfaceCreateInfoEXT*, VkAllocationCallbacks*, VkSurfaceKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateDirectFBSurfaceEXT");
			vkGetPhysicalDeviceDirectFBPresentationSupportEXT_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint, IntPtr, VkBool32>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceDirectFBPresentationSupportEXT");
			vkCmdSetVertexInputEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkVertexInputBindingDescription2EXT*, uint, VkVertexInputAttributeDescription2EXT*, void>)NativeLib.LoadFunctionPointer("vkCmdSetVertexInputEXT");
			vkGetMemoryZirconHandleFUCHSIA_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkMemoryGetZirconHandleInfoFUCHSIA*, IntPtr, VkResult>)NativeLib.LoadFunctionPointer("vkGetMemoryZirconHandleFUCHSIA");
			vkGetMemoryZirconHandlePropertiesFUCHSIA_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkExternalMemoryHandleTypeFlags, IntPtr, VkMemoryZirconHandlePropertiesFUCHSIA*, VkResult>)NativeLib.LoadFunctionPointer("vkGetMemoryZirconHandlePropertiesFUCHSIA");
			vkImportSemaphoreZirconHandleFUCHSIA_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkImportSemaphoreZirconHandleInfoFUCHSIA*, VkResult>)NativeLib.LoadFunctionPointer("vkImportSemaphoreZirconHandleFUCHSIA");
			vkGetSemaphoreZirconHandleFUCHSIA_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkSemaphoreGetZirconHandleInfoFUCHSIA*, IntPtr, VkResult>)NativeLib.LoadFunctionPointer("vkGetSemaphoreZirconHandleFUCHSIA");
			vkCreateBufferCollectionFUCHSIA_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkBufferCollectionCreateInfoFUCHSIA*, VkAllocationCallbacks*, VkBufferCollectionFUCHSIA*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateBufferCollectionFUCHSIA");
			vkSetBufferCollectionImageConstraintsFUCHSIA_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkBufferCollectionFUCHSIA, VkImageConstraintsInfoFUCHSIA*, VkResult>)NativeLib.LoadFunctionPointer("vkSetBufferCollectionImageConstraintsFUCHSIA");
			vkSetBufferCollectionBufferConstraintsFUCHSIA_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkBufferCollectionFUCHSIA, VkBufferConstraintsInfoFUCHSIA*, VkResult>)NativeLib.LoadFunctionPointer("vkSetBufferCollectionBufferConstraintsFUCHSIA");
			vkDestroyBufferCollectionFUCHSIA_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkBufferCollectionFUCHSIA, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyBufferCollectionFUCHSIA");
			vkGetBufferCollectionPropertiesFUCHSIA_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkBufferCollectionFUCHSIA, VkBufferCollectionPropertiesFUCHSIA*, VkResult>)NativeLib.LoadFunctionPointer("vkGetBufferCollectionPropertiesFUCHSIA");
			vkGetDeviceSubpassShadingMaxWorkgroupSizeHUAWEI_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkRenderPass, VkExtent2D*, VkResult>)NativeLib.LoadFunctionPointer("vkGetDeviceSubpassShadingMaxWorkgroupSizeHUAWEI");
			vkCmdSubpassShadingHUAWEI_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, void>)NativeLib.LoadFunctionPointer("vkCmdSubpassShadingHUAWEI");
			vkCmdBindInvocationMaskHUAWEI_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkImageView, VkImageLayout, void>)NativeLib.LoadFunctionPointer("vkCmdBindInvocationMaskHUAWEI");
			vkGetMemoryRemoteAddressNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkMemoryGetRemoteAddressInfoNV*, void*, VkResult>)NativeLib.LoadFunctionPointer("vkGetMemoryRemoteAddressNV");
			vkGetPipelinePropertiesEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkPipelineInfoKHR*, VkBaseOutStructure*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPipelinePropertiesEXT");
			vkGetFenceSciSyncFenceNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkFenceGetSciSyncInfoNV*, void*, VkResult>)NativeLib.LoadFunctionPointer("vkGetFenceSciSyncFenceNV");
			vkGetFenceSciSyncObjNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkFenceGetSciSyncInfoNV*, void*, VkResult>)NativeLib.LoadFunctionPointer("vkGetFenceSciSyncObjNV");
			vkImportFenceSciSyncFenceNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkImportFenceSciSyncInfoNV*, VkResult>)NativeLib.LoadFunctionPointer("vkImportFenceSciSyncFenceNV");
			vkImportFenceSciSyncObjNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkImportFenceSciSyncInfoNV*, VkResult>)NativeLib.LoadFunctionPointer("vkImportFenceSciSyncObjNV");
			vkGetPhysicalDeviceSciSyncAttributesNV_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkSciSyncAttributesInfoNV*, IntPtr, VkResult>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceSciSyncAttributesNV");
			vkGetSemaphoreSciSyncObjNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkSemaphoreGetSciSyncInfoNV*, void*, VkResult>)NativeLib.LoadFunctionPointer("vkGetSemaphoreSciSyncObjNV");
			vkImportSemaphoreSciSyncObjNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkImportSemaphoreSciSyncInfoNV*, VkResult>)NativeLib.LoadFunctionPointer("vkImportSemaphoreSciSyncObjNV");
			vkGetMemorySciBufNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkMemoryGetSciBufInfoNV*, IntPtr, VkResult>)NativeLib.LoadFunctionPointer("vkGetMemorySciBufNV");
			vkGetPhysicalDeviceExternalMemorySciBufPropertiesNV_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkExternalMemoryHandleTypeFlags, IntPtr, VkMemorySciBufPropertiesNV*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceExternalMemorySciBufPropertiesNV");
			vkGetPhysicalDeviceSciBufAttributesNV_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, IntPtr, VkResult>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceSciBufAttributesNV");
			vkCmdSetPatchControlPointsEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, void>)NativeLib.LoadFunctionPointer("vkCmdSetPatchControlPointsEXT");
			vkCmdSetLogicOpEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkLogicOp, void>)NativeLib.LoadFunctionPointer("vkCmdSetLogicOpEXT");
			vkCreateScreenSurfaceQNX_ptr = (delegate* unmanaged[Cdecl]<VkInstance, VkScreenSurfaceCreateInfoQNX*, VkAllocationCallbacks*, VkSurfaceKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateScreenSurfaceQNX");
			vkGetPhysicalDeviceScreenPresentationSupportQNX_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint, IntPtr, VkBool32>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceScreenPresentationSupportQNX");
			vkCmdSetColorWriteEnableEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkBool32*, void>)NativeLib.LoadFunctionPointer("vkCmdSetColorWriteEnableEXT");
			vkCmdTraceRaysIndirect2KHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, ulong, void>)NativeLib.LoadFunctionPointer("vkCmdTraceRaysIndirect2KHR");
			vkCmdDrawMultiEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkMultiDrawInfoEXT*, uint, uint, uint, void>)NativeLib.LoadFunctionPointer("vkCmdDrawMultiEXT");
			vkCmdDrawMultiIndexedEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkMultiDrawIndexedInfoEXT*, uint, uint, uint, int*, void>)NativeLib.LoadFunctionPointer("vkCmdDrawMultiIndexedEXT");
			vkCreateMicromapEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkMicromapCreateInfoEXT*, VkAllocationCallbacks*, VkMicromapEXT*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateMicromapEXT");
			vkDestroyMicromapEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkMicromapEXT, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyMicromapEXT");
			vkCmdBuildMicromapsEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkMicromapBuildInfoEXT*, void>)NativeLib.LoadFunctionPointer("vkCmdBuildMicromapsEXT");
			vkBuildMicromapsEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDeferredOperationKHR, uint, VkMicromapBuildInfoEXT*, VkResult>)NativeLib.LoadFunctionPointer("vkBuildMicromapsEXT");
			vkCopyMicromapEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDeferredOperationKHR, VkCopyMicromapInfoEXT*, VkResult>)NativeLib.LoadFunctionPointer("vkCopyMicromapEXT");
			vkCopyMicromapToMemoryEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDeferredOperationKHR, VkCopyMicromapToMemoryInfoEXT*, VkResult>)NativeLib.LoadFunctionPointer("vkCopyMicromapToMemoryEXT");
			vkCopyMemoryToMicromapEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDeferredOperationKHR, VkCopyMemoryToMicromapInfoEXT*, VkResult>)NativeLib.LoadFunctionPointer("vkCopyMemoryToMicromapEXT");
			vkWriteMicromapsPropertiesEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, uint, VkMicromapEXT*, VkQueryType, UIntPtr, void*, UIntPtr, VkResult>)NativeLib.LoadFunctionPointer("vkWriteMicromapsPropertiesEXT");
			vkCmdCopyMicromapEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCopyMicromapInfoEXT*, void>)NativeLib.LoadFunctionPointer("vkCmdCopyMicromapEXT");
			vkCmdCopyMicromapToMemoryEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCopyMicromapToMemoryInfoEXT*, void>)NativeLib.LoadFunctionPointer("vkCmdCopyMicromapToMemoryEXT");
			vkCmdCopyMemoryToMicromapEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCopyMemoryToMicromapInfoEXT*, void>)NativeLib.LoadFunctionPointer("vkCmdCopyMemoryToMicromapEXT");
			vkCmdWriteMicromapsPropertiesEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkMicromapEXT*, VkQueryType, VkQueryPool, uint, void>)NativeLib.LoadFunctionPointer("vkCmdWriteMicromapsPropertiesEXT");
			vkGetDeviceMicromapCompatibilityEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkMicromapVersionInfoEXT*, VkAccelerationStructureCompatibilityKHR*, void>)NativeLib.LoadFunctionPointer("vkGetDeviceMicromapCompatibilityEXT");
			vkGetMicromapBuildSizesEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkAccelerationStructureBuildTypeKHR, VkMicromapBuildInfoEXT*, VkMicromapBuildSizesInfoEXT*, void>)NativeLib.LoadFunctionPointer("vkGetMicromapBuildSizesEXT");
			vkCmdDrawClusterHUAWEI_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, uint, void>)NativeLib.LoadFunctionPointer("vkCmdDrawClusterHUAWEI");
			vkCmdDrawClusterIndirectHUAWEI_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuffer, ulong, void>)NativeLib.LoadFunctionPointer("vkCmdDrawClusterIndirectHUAWEI");
			vkSetDeviceMemoryPriorityEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDeviceMemory, float, void>)NativeLib.LoadFunctionPointer("vkSetDeviceMemoryPriorityEXT");
			vkCmdSetDispatchParametersARM_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDispatchParametersARM*, void>)NativeLib.LoadFunctionPointer("vkCmdSetDispatchParametersARM");
			vkGetDescriptorSetLayoutHostMappingInfoVALVE_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDescriptorSetBindingReferenceVALVE*, VkDescriptorSetLayoutHostMappingInfoVALVE*, void>)NativeLib.LoadFunctionPointer("vkGetDescriptorSetLayoutHostMappingInfoVALVE");
			vkGetDescriptorSetHostMappingVALVE_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDescriptorSet, void**, void>)NativeLib.LoadFunctionPointer("vkGetDescriptorSetHostMappingVALVE");
			vkCmdCopyMemoryIndirectNV_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, ulong, uint, uint, void>)NativeLib.LoadFunctionPointer("vkCmdCopyMemoryIndirectNV");
			vkCmdCopyMemoryToImageIndirectNV_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, ulong, uint, uint, VkImage, VkImageLayout, VkImageSubresourceLayers*, void>)NativeLib.LoadFunctionPointer("vkCmdCopyMemoryToImageIndirectNV");
			vkCmdDecompressMemoryNV_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkDecompressMemoryRegionNV*, void>)NativeLib.LoadFunctionPointer("vkCmdDecompressMemoryNV");
			vkCmdDecompressMemoryIndirectCountNV_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, ulong, ulong, uint, void>)NativeLib.LoadFunctionPointer("vkCmdDecompressMemoryIndirectCountNV");
			vkGetPipelineIndirectMemoryRequirementsNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkComputePipelineCreateInfo*, VkMemoryRequirements2*, void>)NativeLib.LoadFunctionPointer("vkGetPipelineIndirectMemoryRequirementsNV");
			vkCmdUpdatePipelineIndirectBufferNV_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPipelineBindPoint, VkPipeline, void>)NativeLib.LoadFunctionPointer("vkCmdUpdatePipelineIndirectBufferNV");
			vkGetPipelineIndirectDeviceAddressNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkPipelineIndirectDeviceAddressInfoNV*, ulong>)NativeLib.LoadFunctionPointer("vkGetPipelineIndirectDeviceAddressNV");
			vkGetNativeBufferPropertiesOHOS_ptr = (delegate* unmanaged[Cdecl]<VkDevice, IntPtr, VkNativeBufferPropertiesOHOS*, VkResult>)NativeLib.LoadFunctionPointer("vkGetNativeBufferPropertiesOHOS");
			vkGetMemoryNativeBufferOHOS_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkMemoryGetNativeBufferInfoOHOS*, IntPtr, VkResult>)NativeLib.LoadFunctionPointer("vkGetMemoryNativeBufferOHOS");
			vkCmdSetDepthClampEnableEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void>)NativeLib.LoadFunctionPointer("vkCmdSetDepthClampEnableEXT");
			vkCmdSetPolygonModeEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPolygonMode, void>)NativeLib.LoadFunctionPointer("vkCmdSetPolygonModeEXT");
			vkCmdSetRasterizationSamplesEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkSampleCountFlags, void>)NativeLib.LoadFunctionPointer("vkCmdSetRasterizationSamplesEXT");
			vkCmdSetSampleMaskEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkSampleCountFlags, uint*, void>)NativeLib.LoadFunctionPointer("vkCmdSetSampleMaskEXT");
			vkCmdSetAlphaToCoverageEnableEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void>)NativeLib.LoadFunctionPointer("vkCmdSetAlphaToCoverageEnableEXT");
			vkCmdSetAlphaToOneEnableEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void>)NativeLib.LoadFunctionPointer("vkCmdSetAlphaToOneEnableEXT");
			vkCmdSetLogicOpEnableEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void>)NativeLib.LoadFunctionPointer("vkCmdSetLogicOpEnableEXT");
			vkCmdSetColorBlendEnableEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkBool32*, void>)NativeLib.LoadFunctionPointer("vkCmdSetColorBlendEnableEXT");
			vkCmdSetColorBlendEquationEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkColorBlendEquationEXT*, void>)NativeLib.LoadFunctionPointer("vkCmdSetColorBlendEquationEXT");
			vkCmdSetColorWriteMaskEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkColorComponentFlags*, void>)NativeLib.LoadFunctionPointer("vkCmdSetColorWriteMaskEXT");
			vkCmdSetTessellationDomainOriginEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkTessellationDomainOrigin, void>)NativeLib.LoadFunctionPointer("vkCmdSetTessellationDomainOriginEXT");
			vkCmdSetRasterizationStreamEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, void>)NativeLib.LoadFunctionPointer("vkCmdSetRasterizationStreamEXT");
			vkCmdSetConservativeRasterizationModeEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkConservativeRasterizationModeEXT, void>)NativeLib.LoadFunctionPointer("vkCmdSetConservativeRasterizationModeEXT");
			vkCmdSetExtraPrimitiveOverestimationSizeEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, float, void>)NativeLib.LoadFunctionPointer("vkCmdSetExtraPrimitiveOverestimationSizeEXT");
			vkCmdSetDepthClipEnableEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void>)NativeLib.LoadFunctionPointer("vkCmdSetDepthClipEnableEXT");
			vkCmdSetSampleLocationsEnableEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void>)NativeLib.LoadFunctionPointer("vkCmdSetSampleLocationsEnableEXT");
			vkCmdSetColorBlendAdvancedEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkColorBlendAdvancedEXT*, void>)NativeLib.LoadFunctionPointer("vkCmdSetColorBlendAdvancedEXT");
			vkCmdSetProvokingVertexModeEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkProvokingVertexModeEXT, void>)NativeLib.LoadFunctionPointer("vkCmdSetProvokingVertexModeEXT");
			vkCmdSetLineRasterizationModeEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkLineRasterizationMode, void>)NativeLib.LoadFunctionPointer("vkCmdSetLineRasterizationModeEXT");
			vkCmdSetLineStippleEnableEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void>)NativeLib.LoadFunctionPointer("vkCmdSetLineStippleEnableEXT");
			vkCmdSetDepthClipNegativeOneToOneEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void>)NativeLib.LoadFunctionPointer("vkCmdSetDepthClipNegativeOneToOneEXT");
			vkCmdSetViewportWScalingEnableNV_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void>)NativeLib.LoadFunctionPointer("vkCmdSetViewportWScalingEnableNV");
			vkCmdSetViewportSwizzleNV_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkViewportSwizzleNV*, void>)NativeLib.LoadFunctionPointer("vkCmdSetViewportSwizzleNV");
			vkCmdSetCoverageToColorEnableNV_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void>)NativeLib.LoadFunctionPointer("vkCmdSetCoverageToColorEnableNV");
			vkCmdSetCoverageToColorLocationNV_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, void>)NativeLib.LoadFunctionPointer("vkCmdSetCoverageToColorLocationNV");
			vkCmdSetCoverageModulationModeNV_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCoverageModulationModeNV, void>)NativeLib.LoadFunctionPointer("vkCmdSetCoverageModulationModeNV");
			vkCmdSetCoverageModulationTableEnableNV_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void>)NativeLib.LoadFunctionPointer("vkCmdSetCoverageModulationTableEnableNV");
			vkCmdSetCoverageModulationTableNV_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, float*, void>)NativeLib.LoadFunctionPointer("vkCmdSetCoverageModulationTableNV");
			vkCmdSetShadingRateImageEnableNV_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void>)NativeLib.LoadFunctionPointer("vkCmdSetShadingRateImageEnableNV");
			vkCmdSetRepresentativeFragmentTestEnableNV_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void>)NativeLib.LoadFunctionPointer("vkCmdSetRepresentativeFragmentTestEnableNV");
			vkCmdSetCoverageReductionModeNV_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCoverageReductionModeNV, void>)NativeLib.LoadFunctionPointer("vkCmdSetCoverageReductionModeNV");
			vkCreateTensorARM_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkTensorCreateInfoARM*, VkAllocationCallbacks*, VkTensorARM*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateTensorARM");
			vkDestroyTensorARM_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkTensorARM, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyTensorARM");
			vkCreateTensorViewARM_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkTensorViewCreateInfoARM*, VkAllocationCallbacks*, VkTensorViewARM*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateTensorViewARM");
			vkDestroyTensorViewARM_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkTensorViewARM, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyTensorViewARM");
			vkGetTensorMemoryRequirementsARM_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkTensorMemoryRequirementsInfoARM*, VkMemoryRequirements2*, void>)NativeLib.LoadFunctionPointer("vkGetTensorMemoryRequirementsARM");
			vkBindTensorMemoryARM_ptr = (delegate* unmanaged[Cdecl]<VkDevice, uint, VkBindTensorMemoryInfoARM*, VkResult>)NativeLib.LoadFunctionPointer("vkBindTensorMemoryARM");
			vkGetDeviceTensorMemoryRequirementsARM_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDeviceTensorMemoryRequirementsARM*, VkMemoryRequirements2*, void>)NativeLib.LoadFunctionPointer("vkGetDeviceTensorMemoryRequirementsARM");
			vkCmdCopyTensorARM_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCopyTensorInfoARM*, void>)NativeLib.LoadFunctionPointer("vkCmdCopyTensorARM");
			vkGetPhysicalDeviceExternalTensorPropertiesARM_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceExternalTensorInfoARM*, VkExternalTensorPropertiesARM*, void>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceExternalTensorPropertiesARM");
			vkGetTensorOpaqueCaptureDescriptorDataARM_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkTensorCaptureDescriptorDataInfoARM*, void*, VkResult>)NativeLib.LoadFunctionPointer("vkGetTensorOpaqueCaptureDescriptorDataARM");
			vkGetTensorViewOpaqueCaptureDescriptorDataARM_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkTensorViewCaptureDescriptorDataInfoARM*, void*, VkResult>)NativeLib.LoadFunctionPointer("vkGetTensorViewOpaqueCaptureDescriptorDataARM");
			vkGetShaderModuleIdentifierEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkShaderModule, VkShaderModuleIdentifierEXT*, void>)NativeLib.LoadFunctionPointer("vkGetShaderModuleIdentifierEXT");
			vkGetShaderModuleCreateInfoIdentifierEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkShaderModuleCreateInfo*, VkShaderModuleIdentifierEXT*, void>)NativeLib.LoadFunctionPointer("vkGetShaderModuleCreateInfoIdentifierEXT");
			vkGetPhysicalDeviceOpticalFlowImageFormatsNV_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkOpticalFlowImageFormatInfoNV*, uint*, VkOpticalFlowImageFormatPropertiesNV*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceOpticalFlowImageFormatsNV");
			vkCreateOpticalFlowSessionNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkOpticalFlowSessionCreateInfoNV*, VkAllocationCallbacks*, VkOpticalFlowSessionNV*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateOpticalFlowSessionNV");
			vkDestroyOpticalFlowSessionNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkOpticalFlowSessionNV, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyOpticalFlowSessionNV");
			vkBindOpticalFlowSessionImageNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkOpticalFlowSessionNV, VkOpticalFlowSessionBindingPointNV, VkImageView, VkImageLayout, VkResult>)NativeLib.LoadFunctionPointer("vkBindOpticalFlowSessionImageNV");
			vkCmdOpticalFlowExecuteNV_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkOpticalFlowSessionNV, VkOpticalFlowExecuteInfoNV*, void>)NativeLib.LoadFunctionPointer("vkCmdOpticalFlowExecuteNV");
			vkAntiLagUpdateAMD_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkAntiLagDataAMD*, void>)NativeLib.LoadFunctionPointer("vkAntiLagUpdateAMD");
			vkWaitForPresent2KHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkSwapchainKHR, VkPresentWait2InfoKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkWaitForPresent2KHR");
			vkCreateShadersEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, uint, VkShaderCreateInfoEXT*, VkAllocationCallbacks*, VkShaderEXT*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateShadersEXT");
			vkDestroyShaderEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkShaderEXT, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyShaderEXT");
			vkGetShaderBinaryDataEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkShaderEXT, UIntPtr*, void*, VkResult>)NativeLib.LoadFunctionPointer("vkGetShaderBinaryDataEXT");
			vkCmdBindShadersEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkShaderStageFlags*, VkShaderEXT*, void>)NativeLib.LoadFunctionPointer("vkCmdBindShadersEXT");
			vkCmdSetDepthClampRangeEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDepthClampModeEXT, VkDepthClampRangeEXT*, void>)NativeLib.LoadFunctionPointer("vkCmdSetDepthClampRangeEXT");
			vkCreatePipelineBinariesKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkPipelineBinaryCreateInfoKHR*, VkAllocationCallbacks*, VkPipelineBinaryHandlesInfoKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkCreatePipelineBinariesKHR");
			vkDestroyPipelineBinaryKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkPipelineBinaryKHR, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyPipelineBinaryKHR");
			vkGetPipelineKeyKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkPipelineCreateInfoKHR*, VkPipelineBinaryKeyKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPipelineKeyKHR");
			vkGetPipelineBinaryDataKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkPipelineBinaryDataInfoKHR*, VkPipelineBinaryKeyKHR*, UIntPtr*, void*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPipelineBinaryDataKHR");
			vkReleaseCapturedPipelineDataKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkReleaseCapturedPipelineDataInfoKHR*, VkAllocationCallbacks*, VkResult>)NativeLib.LoadFunctionPointer("vkReleaseCapturedPipelineDataKHR");
			vkGetFramebufferTilePropertiesQCOM_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkFramebuffer, uint*, VkTilePropertiesQCOM*, VkResult>)NativeLib.LoadFunctionPointer("vkGetFramebufferTilePropertiesQCOM");
			vkGetDynamicRenderingTilePropertiesQCOM_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkRenderingInfo*, VkTilePropertiesQCOM*, VkResult>)NativeLib.LoadFunctionPointer("vkGetDynamicRenderingTilePropertiesQCOM");
			vkCreateSemaphoreSciSyncPoolNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkSemaphoreSciSyncPoolCreateInfoNV*, VkAllocationCallbacks*, VkSemaphoreSciSyncPoolNV*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateSemaphoreSciSyncPoolNV");
			vkDestroySemaphoreSciSyncPoolNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkSemaphoreSciSyncPoolNV, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroySemaphoreSciSyncPoolNV");
			vkGetPhysicalDeviceCooperativeVectorPropertiesNV_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint*, VkCooperativeVectorPropertiesNV*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceCooperativeVectorPropertiesNV");
			vkConvertCooperativeVectorMatrixNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkConvertCooperativeVectorMatrixInfoNV*, VkResult>)NativeLib.LoadFunctionPointer("vkConvertCooperativeVectorMatrixNV");
			vkCmdConvertCooperativeVectorMatrixNV_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkConvertCooperativeVectorMatrixInfoNV*, void>)NativeLib.LoadFunctionPointer("vkCmdConvertCooperativeVectorMatrixNV");
			vkSetLatencySleepModeNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkSwapchainKHR, VkLatencySleepModeInfoNV*, VkResult>)NativeLib.LoadFunctionPointer("vkSetLatencySleepModeNV");
			vkLatencySleepNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkSwapchainKHR, VkLatencySleepInfoNV*, VkResult>)NativeLib.LoadFunctionPointer("vkLatencySleepNV");
			vkSetLatencyMarkerNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkSwapchainKHR, VkSetLatencyMarkerInfoNV*, void>)NativeLib.LoadFunctionPointer("vkSetLatencyMarkerNV");
			vkGetLatencyTimingsNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkSwapchainKHR, VkGetLatencyMarkerInfoNV*, void>)NativeLib.LoadFunctionPointer("vkGetLatencyTimingsNV");
			vkQueueNotifyOutOfBandNV_ptr = (delegate* unmanaged[Cdecl]<VkQueue, VkOutOfBandQueueTypeInfoNV*, void>)NativeLib.LoadFunctionPointer("vkQueueNotifyOutOfBandNV");
			vkGetPhysicalDeviceCooperativeMatrixPropertiesKHR_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint*, VkCooperativeMatrixPropertiesKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceCooperativeMatrixPropertiesKHR");
			vkCreateDataGraphPipelinesARM_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDeferredOperationKHR, VkPipelineCache, uint, VkDataGraphPipelineCreateInfoARM*, VkAllocationCallbacks*, VkPipeline*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateDataGraphPipelinesARM");
			vkCreateDataGraphPipelineSessionARM_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDataGraphPipelineSessionCreateInfoARM*, VkAllocationCallbacks*, VkDataGraphPipelineSessionARM*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateDataGraphPipelineSessionARM");
			vkGetDataGraphPipelineSessionBindPointRequirementsARM_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDataGraphPipelineSessionBindPointRequirementsInfoARM*, uint*, VkDataGraphPipelineSessionBindPointRequirementARM*, VkResult>)NativeLib.LoadFunctionPointer("vkGetDataGraphPipelineSessionBindPointRequirementsARM");
			vkGetDataGraphPipelineSessionMemoryRequirementsARM_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDataGraphPipelineSessionMemoryRequirementsInfoARM*, VkMemoryRequirements2*, void>)NativeLib.LoadFunctionPointer("vkGetDataGraphPipelineSessionMemoryRequirementsARM");
			vkBindDataGraphPipelineSessionMemoryARM_ptr = (delegate* unmanaged[Cdecl]<VkDevice, uint, VkBindDataGraphPipelineSessionMemoryInfoARM*, VkResult>)NativeLib.LoadFunctionPointer("vkBindDataGraphPipelineSessionMemoryARM");
			vkDestroyDataGraphPipelineSessionARM_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDataGraphPipelineSessionARM, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyDataGraphPipelineSessionARM");
			vkCmdDispatchDataGraphARM_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDataGraphPipelineSessionARM, VkDataGraphPipelineDispatchInfoARM*, void>)NativeLib.LoadFunctionPointer("vkCmdDispatchDataGraphARM");
			vkGetDataGraphPipelineAvailablePropertiesARM_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDataGraphPipelineInfoARM*, uint*, VkDataGraphPipelinePropertyARM*, VkResult>)NativeLib.LoadFunctionPointer("vkGetDataGraphPipelineAvailablePropertiesARM");
			vkGetDataGraphPipelinePropertiesARM_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDataGraphPipelineInfoARM*, uint, VkDataGraphPipelinePropertyQueryResultARM*, VkResult>)NativeLib.LoadFunctionPointer("vkGetDataGraphPipelinePropertiesARM");
			vkGetPhysicalDeviceQueueFamilyDataGraphPropertiesARM_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint, uint*, VkQueueFamilyDataGraphPropertiesARM*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceQueueFamilyDataGraphPropertiesARM");
			vkGetPhysicalDeviceQueueFamilyDataGraphProcessingEnginePropertiesARM_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceQueueFamilyDataGraphProcessingEngineInfoARM*, VkQueueFamilyDataGraphProcessingEnginePropertiesARM*, void>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceQueueFamilyDataGraphProcessingEnginePropertiesARM");
			vkGetPhysicalDeviceQueueFamilyDataGraphEngineOperationPropertiesARM_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint, VkQueueFamilyDataGraphPropertiesARM*, VkBaseOutStructure*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceQueueFamilyDataGraphEngineOperationPropertiesARM");
			vkCmdSetAttachmentFeedbackLoopEnableEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkImageAspectFlags, void>)NativeLib.LoadFunctionPointer("vkCmdSetAttachmentFeedbackLoopEnableEXT");
			vkGetScreenBufferPropertiesQNX_ptr = (delegate* unmanaged[Cdecl]<VkDevice, IntPtr, VkScreenBufferPropertiesQNX*, VkResult>)NativeLib.LoadFunctionPointer("vkGetScreenBufferPropertiesQNX");
			vkCmdSetDescriptorBufferOffsets2EXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkSetDescriptorBufferOffsetsInfoEXT*, void>)NativeLib.LoadFunctionPointer("vkCmdSetDescriptorBufferOffsets2EXT");
			vkCmdBindDescriptorBufferEmbeddedSamplers2EXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBindDescriptorBufferEmbeddedSamplersInfoEXT*, void>)NativeLib.LoadFunctionPointer("vkCmdBindDescriptorBufferEmbeddedSamplers2EXT");
			vkCmdBindTileMemoryQCOM_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkTileMemoryBindInfoQCOM*, void>)NativeLib.LoadFunctionPointer("vkCmdBindTileMemoryQCOM");
			vkCmdCopyMemoryIndirectKHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCopyMemoryIndirectInfoKHR*, void>)NativeLib.LoadFunctionPointer("vkCmdCopyMemoryIndirectKHR");
			vkCmdCopyMemoryToImageIndirectKHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCopyMemoryToImageIndirectInfoKHR*, void>)NativeLib.LoadFunctionPointer("vkCmdCopyMemoryToImageIndirectKHR");
			vkCmdDecompressMemoryEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDecompressMemoryInfoEXT*, void>)NativeLib.LoadFunctionPointer("vkCmdDecompressMemoryEXT");
			vkCmdDecompressMemoryIndirectCountEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, ulong, ulong, ulong, uint, uint, void>)NativeLib.LoadFunctionPointer("vkCmdDecompressMemoryIndirectCountEXT");
			vkCreateExternalComputeQueueNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkExternalComputeQueueCreateInfoNV*, VkAllocationCallbacks*, VkExternalComputeQueueNV*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateExternalComputeQueueNV");
			vkDestroyExternalComputeQueueNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkExternalComputeQueueNV, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyExternalComputeQueueNV");
			vkGetExternalComputeQueueDataNV_ptr = (delegate* unmanaged[Cdecl]<VkExternalComputeQueueNV, VkExternalComputeQueueDataParamsNV*, void*, void>)NativeLib.LoadFunctionPointer("vkGetExternalComputeQueueDataNV");
			vkGetClusterAccelerationStructureBuildSizesNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkClusterAccelerationStructureInputInfoNV*, VkAccelerationStructureBuildSizesInfoKHR*, void>)NativeLib.LoadFunctionPointer("vkGetClusterAccelerationStructureBuildSizesNV");
			vkCmdBuildClusterAccelerationStructureIndirectNV_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkClusterAccelerationStructureCommandsInfoNV*, void>)NativeLib.LoadFunctionPointer("vkCmdBuildClusterAccelerationStructureIndirectNV");
			vkGetPartitionedAccelerationStructuresBuildSizesNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkPartitionedAccelerationStructureInstancesInputNV*, VkAccelerationStructureBuildSizesInfoKHR*, void>)NativeLib.LoadFunctionPointer("vkGetPartitionedAccelerationStructuresBuildSizesNV");
			vkCmdBuildPartitionedAccelerationStructuresNV_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuildPartitionedAccelerationStructureInfoNV*, void>)NativeLib.LoadFunctionPointer("vkCmdBuildPartitionedAccelerationStructuresNV");
			vkGetGeneratedCommandsMemoryRequirementsEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkGeneratedCommandsMemoryRequirementsInfoEXT*, VkMemoryRequirements2*, void>)NativeLib.LoadFunctionPointer("vkGetGeneratedCommandsMemoryRequirementsEXT");
			vkCmdPreprocessGeneratedCommandsEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkGeneratedCommandsInfoEXT*, VkCommandBuffer, void>)NativeLib.LoadFunctionPointer("vkCmdPreprocessGeneratedCommandsEXT");
			vkCmdExecuteGeneratedCommandsEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, VkGeneratedCommandsInfoEXT*, void>)NativeLib.LoadFunctionPointer("vkCmdExecuteGeneratedCommandsEXT");
			vkCreateIndirectCommandsLayoutEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkIndirectCommandsLayoutCreateInfoEXT*, VkAllocationCallbacks*, VkIndirectCommandsLayoutEXT*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateIndirectCommandsLayoutEXT");
			vkDestroyIndirectCommandsLayoutEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkIndirectCommandsLayoutEXT, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyIndirectCommandsLayoutEXT");
			vkCreateIndirectExecutionSetEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkIndirectExecutionSetCreateInfoEXT*, VkAllocationCallbacks*, VkIndirectExecutionSetEXT*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateIndirectExecutionSetEXT");
			vkDestroyIndirectExecutionSetEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkIndirectExecutionSetEXT, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyIndirectExecutionSetEXT");
			vkUpdateIndirectExecutionSetPipelineEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkIndirectExecutionSetEXT, uint, VkWriteIndirectExecutionSetPipelineEXT*, void>)NativeLib.LoadFunctionPointer("vkUpdateIndirectExecutionSetPipelineEXT");
			vkUpdateIndirectExecutionSetShaderEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkIndirectExecutionSetEXT, uint, VkWriteIndirectExecutionSetShaderEXT*, void>)NativeLib.LoadFunctionPointer("vkUpdateIndirectExecutionSetShaderEXT");
			vkGetDeviceFaultReportsKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, ulong, uint*, VkDeviceFaultInfoKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkGetDeviceFaultReportsKHR");
			vkGetDeviceFaultDebugInfoKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDeviceFaultDebugInfoKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkGetDeviceFaultDebugInfoKHR");
			vkCreateSurfaceOHOS_ptr = (delegate* unmanaged[Cdecl]<VkInstance, VkSurfaceCreateInfoOHOS*, VkAllocationCallbacks*, VkSurfaceKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateSurfaceOHOS");
			vkGetPhysicalDeviceCooperativeMatrixFlexibleDimensionsPropertiesNV_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint*, VkCooperativeMatrixFlexibleDimensionsPropertiesNV*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceCooperativeMatrixFlexibleDimensionsPropertiesNV");
			vkGetMemoryMetalHandleEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkMemoryGetMetalHandleInfoEXT*, void**, VkResult>)NativeLib.LoadFunctionPointer("vkGetMemoryMetalHandleEXT");
			vkGetMemoryMetalHandlePropertiesEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkExternalMemoryHandleTypeFlags, void*, VkMemoryMetalHandlePropertiesEXT*, VkResult>)NativeLib.LoadFunctionPointer("vkGetMemoryMetalHandlePropertiesEXT");
			vkEnumeratePhysicalDeviceQueueFamilyPerformanceCountersByRegionARM_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint, uint*, VkPerformanceCounterARM*, VkPerformanceCounterDescriptionARM*, VkResult>)NativeLib.LoadFunctionPointer("vkEnumeratePhysicalDeviceQueueFamilyPerformanceCountersByRegionARM");
			vkEnumeratePhysicalDeviceShaderInstrumentationMetricsARM_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint*, VkShaderInstrumentationMetricDescriptionARM*, VkResult>)NativeLib.LoadFunctionPointer("vkEnumeratePhysicalDeviceShaderInstrumentationMetricsARM");
			vkCreateShaderInstrumentationARM_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkShaderInstrumentationCreateInfoARM*, VkAllocationCallbacks*, VkShaderInstrumentationARM*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateShaderInstrumentationARM");
			vkDestroyShaderInstrumentationARM_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkShaderInstrumentationARM, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyShaderInstrumentationARM");
			vkCmdBeginShaderInstrumentationARM_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkShaderInstrumentationARM, void>)NativeLib.LoadFunctionPointer("vkCmdBeginShaderInstrumentationARM");
			vkCmdEndShaderInstrumentationARM_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, void>)NativeLib.LoadFunctionPointer("vkCmdEndShaderInstrumentationARM");
			vkGetShaderInstrumentationValuesARM_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkShaderInstrumentationARM, uint*, void*, uint, VkResult>)NativeLib.LoadFunctionPointer("vkGetShaderInstrumentationValuesARM");
			vkClearShaderInstrumentationMetricsARM_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkShaderInstrumentationARM, void>)NativeLib.LoadFunctionPointer("vkClearShaderInstrumentationMetricsARM");
			vkCmdEndRendering2KHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkRenderingEndInfoKHR*, void>)NativeLib.LoadFunctionPointer("vkCmdEndRendering2KHR");
			vkCmdBeginCustomResolveEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBeginCustomResolveInfoEXT*, void>)NativeLib.LoadFunctionPointer("vkCmdBeginCustomResolveEXT");
			vkGetPhysicalDeviceQueueFamilyDataGraphOpticalFlowImageFormatsARM_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint, VkQueueFamilyDataGraphPropertiesARM*, VkDataGraphOpticalFlowImageFormatInfoARM*, uint*, VkDataGraphOpticalFlowImageFormatPropertiesARM*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceQueueFamilyDataGraphOpticalFlowImageFormatsARM");
			vkCmdSetComputeOccupancyPriorityNV_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkComputeOccupancyPriorityParametersNV*, void>)NativeLib.LoadFunctionPointer("vkCmdSetComputeOccupancyPriorityNV");
			vkGetPhysicalDeviceCooperativeMatrixProperties2EXT_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceCooperativeMatrixInfo2EXT*, uint*, VkCooperativeMatrixProperties2EXT*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceCooperativeMatrixProperties2EXT");
			vkCreateUbmSurfaceSEC_ptr = (delegate* unmanaged[Cdecl]<VkInstance, VkUbmSurfaceCreateInfoSEC*, VkAllocationCallbacks*, VkSurfaceKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateUbmSurfaceSEC");
			vkGetPhysicalDeviceUbmPresentationSupportSEC_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint, IntPtr, VkBool32>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceUbmPresentationSupportSEC");
			vkGetPhysicalDeviceInternalHandleNV_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, IntPtr, void>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceInternalHandleNV");
			vkGetDeviceInternalHandleNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, IntPtr, void>)NativeLib.LoadFunctionPointer("vkGetDeviceInternalHandleNV");
			vkGetQueueInternalHandleNV_ptr = (delegate* unmanaged[Cdecl]<VkQueue, IntPtr, void>)NativeLib.LoadFunctionPointer("vkGetQueueInternalHandleNV");
			vkGetCommandBufferInternalHandleNV_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, IntPtr, void>)NativeLib.LoadFunctionPointer("vkGetCommandBufferInternalHandleNV");
			vkCmdSetPrimitiveRestartIndexEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, void>)NativeLib.LoadFunctionPointer("vkCmdSetPrimitiveRestartIndexEXT");
			vkCmdDrawIndirectCountAMD_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuffer, ulong, VkBuffer, ulong, uint, uint, void>)NativeLib.LoadFunctionPointer("vkCmdDrawIndirectCountAMD");
			vkCmdDrawIndexedIndirectCountAMD_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuffer, ulong, VkBuffer, ulong, uint, uint, void>)NativeLib.LoadFunctionPointer("vkCmdDrawIndexedIndirectCountAMD");
			vkCmdBeginRenderingKHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkRenderingInfo*, void>)NativeLib.LoadFunctionPointer("vkCmdBeginRenderingKHR");
			vkCmdEndRenderingKHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, void>)NativeLib.LoadFunctionPointer("vkCmdEndRenderingKHR");
			vkGetPhysicalDeviceFeatures2KHR_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceFeatures2*, void>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceFeatures2KHR");
			vkGetPhysicalDeviceProperties2KHR_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceProperties2*, void>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceProperties2KHR");
			vkGetPhysicalDeviceFormatProperties2KHR_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkFormat, VkFormatProperties2*, void>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceFormatProperties2KHR");
			vkGetPhysicalDeviceImageFormatProperties2KHR_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceImageFormatInfo2*, VkImageFormatProperties2*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceImageFormatProperties2KHR");
			vkGetPhysicalDeviceQueueFamilyProperties2KHR_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint*, VkQueueFamilyProperties2*, void>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceQueueFamilyProperties2KHR");
			vkGetPhysicalDeviceMemoryProperties2KHR_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceMemoryProperties2*, void>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceMemoryProperties2KHR");
			vkGetPhysicalDeviceSparseImageFormatProperties2KHR_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceSparseImageFormatInfo2*, uint*, VkSparseImageFormatProperties2*, void>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceSparseImageFormatProperties2KHR");
			vkGetDeviceGroupPeerMemoryFeaturesKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, uint, uint, uint, VkPeerMemoryFeatureFlags*, void>)NativeLib.LoadFunctionPointer("vkGetDeviceGroupPeerMemoryFeaturesKHR");
			vkCmdSetDeviceMaskKHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, void>)NativeLib.LoadFunctionPointer("vkCmdSetDeviceMaskKHR");
			vkCmdDispatchBaseKHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, uint, uint, uint, uint, void>)NativeLib.LoadFunctionPointer("vkCmdDispatchBaseKHR");
			vkTrimCommandPoolKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkCommandPool, uint, void>)NativeLib.LoadFunctionPointer("vkTrimCommandPoolKHR");
			vkEnumeratePhysicalDeviceGroupsKHR_ptr = (delegate* unmanaged[Cdecl]<VkInstance, uint*, VkPhysicalDeviceGroupProperties*, VkResult>)NativeLib.LoadFunctionPointer("vkEnumeratePhysicalDeviceGroupsKHR");
			vkGetPhysicalDeviceExternalBufferPropertiesKHR_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceExternalBufferInfo*, VkExternalBufferProperties*, void>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceExternalBufferPropertiesKHR");
			vkGetPhysicalDeviceExternalSemaphorePropertiesKHR_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceExternalSemaphoreInfo*, VkExternalSemaphoreProperties*, void>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceExternalSemaphorePropertiesKHR");
			vkCmdPushDescriptorSetKHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPipelineBindPoint, VkPipelineLayout, uint, uint, VkWriteDescriptorSet*, void>)NativeLib.LoadFunctionPointer("vkCmdPushDescriptorSetKHR");
			vkCmdPushDescriptorSetWithTemplateKHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDescriptorUpdateTemplate, VkPipelineLayout, uint, void*, void>)NativeLib.LoadFunctionPointer("vkCmdPushDescriptorSetWithTemplateKHR");
			vkCreateDescriptorUpdateTemplateKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDescriptorUpdateTemplateCreateInfo*, VkAllocationCallbacks*, VkDescriptorUpdateTemplate*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateDescriptorUpdateTemplateKHR");
			vkDestroyDescriptorUpdateTemplateKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDescriptorUpdateTemplate, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyDescriptorUpdateTemplateKHR");
			vkUpdateDescriptorSetWithTemplateKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDescriptorSet, VkDescriptorUpdateTemplate, void*, void>)NativeLib.LoadFunctionPointer("vkUpdateDescriptorSetWithTemplateKHR");
			vkCreateRenderPass2KHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkRenderPassCreateInfo2*, VkAllocationCallbacks*, VkRenderPass*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateRenderPass2KHR");
			vkCmdBeginRenderPass2KHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkRenderPassBeginInfo*, VkSubpassBeginInfo*, void>)NativeLib.LoadFunctionPointer("vkCmdBeginRenderPass2KHR");
			vkCmdNextSubpass2KHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkSubpassBeginInfo*, VkSubpassEndInfo*, void>)NativeLib.LoadFunctionPointer("vkCmdNextSubpass2KHR");
			vkCmdEndRenderPass2KHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkSubpassEndInfo*, void>)NativeLib.LoadFunctionPointer("vkCmdEndRenderPass2KHR");
			vkGetPhysicalDeviceExternalFencePropertiesKHR_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, VkPhysicalDeviceExternalFenceInfo*, VkExternalFenceProperties*, void>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceExternalFencePropertiesKHR");
			vkGetImageMemoryRequirements2KHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkImageMemoryRequirementsInfo2*, VkMemoryRequirements2*, void>)NativeLib.LoadFunctionPointer("vkGetImageMemoryRequirements2KHR");
			vkGetBufferMemoryRequirements2KHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkBufferMemoryRequirementsInfo2*, VkMemoryRequirements2*, void>)NativeLib.LoadFunctionPointer("vkGetBufferMemoryRequirements2KHR");
			vkGetImageSparseMemoryRequirements2KHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkImageSparseMemoryRequirementsInfo2*, uint*, VkSparseImageMemoryRequirements2*, void>)NativeLib.LoadFunctionPointer("vkGetImageSparseMemoryRequirements2KHR");
			vkCreateSamplerYcbcrConversionKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkSamplerYcbcrConversionCreateInfo*, VkAllocationCallbacks*, VkSamplerYcbcrConversion*, VkResult>)NativeLib.LoadFunctionPointer("vkCreateSamplerYcbcrConversionKHR");
			vkDestroySamplerYcbcrConversionKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkSamplerYcbcrConversion, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroySamplerYcbcrConversionKHR");
			vkBindBufferMemory2KHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, uint, VkBindBufferMemoryInfo*, VkResult>)NativeLib.LoadFunctionPointer("vkBindBufferMemory2KHR");
			vkBindImageMemory2KHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, uint, VkBindImageMemoryInfo*, VkResult>)NativeLib.LoadFunctionPointer("vkBindImageMemory2KHR");
			vkGetRayTracingShaderGroupHandlesNV_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkPipeline, uint, uint, UIntPtr, void*, VkResult>)NativeLib.LoadFunctionPointer("vkGetRayTracingShaderGroupHandlesNV");
			vkGetDescriptorSetLayoutSupportKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDescriptorSetLayoutCreateInfo*, VkDescriptorSetLayoutSupport*, void>)NativeLib.LoadFunctionPointer("vkGetDescriptorSetLayoutSupportKHR");
			vkCmdDrawIndirectCountKHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuffer, ulong, VkBuffer, ulong, uint, uint, void>)NativeLib.LoadFunctionPointer("vkCmdDrawIndirectCountKHR");
			vkCmdDrawIndexedIndirectCountKHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuffer, ulong, VkBuffer, ulong, uint, uint, void>)NativeLib.LoadFunctionPointer("vkCmdDrawIndexedIndirectCountKHR");
			vkGetPhysicalDeviceCalibrateableTimeDomainsEXT_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint*, VkTimeDomainKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceCalibrateableTimeDomainsEXT");
			vkGetCalibratedTimestampsEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, uint, VkCalibratedTimestampInfoKHR*, ulong*, ulong*, VkResult>)NativeLib.LoadFunctionPointer("vkGetCalibratedTimestampsEXT");
			vkGetSemaphoreCounterValueKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkSemaphore, ulong*, VkResult>)NativeLib.LoadFunctionPointer("vkGetSemaphoreCounterValueKHR");
			vkWaitSemaphoresKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkSemaphoreWaitInfo*, ulong, VkResult>)NativeLib.LoadFunctionPointer("vkWaitSemaphoresKHR");
			vkSignalSemaphoreKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkSemaphoreSignalInfo*, VkResult>)NativeLib.LoadFunctionPointer("vkSignalSemaphoreKHR");
			vkCmdSetRenderingAttachmentLocationsKHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkRenderingAttachmentLocationInfo*, void>)NativeLib.LoadFunctionPointer("vkCmdSetRenderingAttachmentLocationsKHR");
			vkCmdSetRenderingInputAttachmentIndicesKHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkRenderingInputAttachmentIndexInfo*, void>)NativeLib.LoadFunctionPointer("vkCmdSetRenderingInputAttachmentIndicesKHR");
			vkGetBufferDeviceAddressEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkBufferDeviceAddressInfo*, ulong>)NativeLib.LoadFunctionPointer("vkGetBufferDeviceAddressEXT");
			vkGetPhysicalDeviceToolPropertiesEXT_ptr = (delegate* unmanaged[Cdecl]<VkPhysicalDevice, uint*, VkPhysicalDeviceToolProperties*, VkResult>)NativeLib.LoadFunctionPointer("vkGetPhysicalDeviceToolPropertiesEXT");
			vkGetBufferDeviceAddressKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkBufferDeviceAddressInfo*, ulong>)NativeLib.LoadFunctionPointer("vkGetBufferDeviceAddressKHR");
			vkGetBufferOpaqueCaptureAddressKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkBufferDeviceAddressInfo*, ulong>)NativeLib.LoadFunctionPointer("vkGetBufferOpaqueCaptureAddressKHR");
			vkGetDeviceMemoryOpaqueCaptureAddressKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDeviceMemoryOpaqueCaptureAddressInfo*, ulong>)NativeLib.LoadFunctionPointer("vkGetDeviceMemoryOpaqueCaptureAddressKHR");
			vkCmdSetLineStippleEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, ushort, void>)NativeLib.LoadFunctionPointer("vkCmdSetLineStippleEXT");
			vkResetQueryPoolEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkQueryPool, uint, uint, void>)NativeLib.LoadFunctionPointer("vkResetQueryPoolEXT");
			vkCmdSetCullModeEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCullModeFlags, void>)NativeLib.LoadFunctionPointer("vkCmdSetCullModeEXT");
			vkCmdSetFrontFaceEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkFrontFace, void>)NativeLib.LoadFunctionPointer("vkCmdSetFrontFaceEXT");
			vkCmdSetPrimitiveTopologyEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPrimitiveTopology, void>)NativeLib.LoadFunctionPointer("vkCmdSetPrimitiveTopologyEXT");
			vkCmdSetViewportWithCountEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkViewport*, void>)NativeLib.LoadFunctionPointer("vkCmdSetViewportWithCountEXT");
			vkCmdSetScissorWithCountEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkRect2D*, void>)NativeLib.LoadFunctionPointer("vkCmdSetScissorWithCountEXT");
			vkCmdBindVertexBuffers2EXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, uint, VkBuffer*, ulong*, ulong*, ulong*, void>)NativeLib.LoadFunctionPointer("vkCmdBindVertexBuffers2EXT");
			vkCmdSetDepthTestEnableEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void>)NativeLib.LoadFunctionPointer("vkCmdSetDepthTestEnableEXT");
			vkCmdSetDepthWriteEnableEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void>)NativeLib.LoadFunctionPointer("vkCmdSetDepthWriteEnableEXT");
			vkCmdSetDepthCompareOpEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCompareOp, void>)NativeLib.LoadFunctionPointer("vkCmdSetDepthCompareOpEXT");
			vkCmdSetDepthBoundsTestEnableEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void>)NativeLib.LoadFunctionPointer("vkCmdSetDepthBoundsTestEnableEXT");
			vkCmdSetStencilTestEnableEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void>)NativeLib.LoadFunctionPointer("vkCmdSetStencilTestEnableEXT");
			vkCmdSetStencilOpEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkStencilFaceFlags, VkStencilOp, VkStencilOp, VkStencilOp, VkCompareOp, void>)NativeLib.LoadFunctionPointer("vkCmdSetStencilOpEXT");
			vkCopyMemoryToImageEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkCopyMemoryToImageInfo*, VkResult>)NativeLib.LoadFunctionPointer("vkCopyMemoryToImageEXT");
			vkCopyImageToMemoryEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkCopyImageToMemoryInfo*, VkResult>)NativeLib.LoadFunctionPointer("vkCopyImageToMemoryEXT");
			vkCopyImageToImageEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkCopyImageToImageInfo*, VkResult>)NativeLib.LoadFunctionPointer("vkCopyImageToImageEXT");
			vkTransitionImageLayoutEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, uint, VkHostImageLayoutTransitionInfo*, VkResult>)NativeLib.LoadFunctionPointer("vkTransitionImageLayoutEXT");
			vkGetImageSubresourceLayout2EXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkImage, VkImageSubresource2*, VkSubresourceLayout2*, void>)NativeLib.LoadFunctionPointer("vkGetImageSubresourceLayout2EXT");
			vkMapMemory2KHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkMemoryMapInfo*, void**, VkResult>)NativeLib.LoadFunctionPointer("vkMapMemory2KHR");
			vkUnmapMemory2KHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkMemoryUnmapInfo*, VkResult>)NativeLib.LoadFunctionPointer("vkUnmapMemory2KHR");
			vkReleaseSwapchainImagesEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkReleaseSwapchainImagesInfoKHR*, VkResult>)NativeLib.LoadFunctionPointer("vkReleaseSwapchainImagesEXT");
			vkCreatePrivateDataSlotEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkPrivateDataSlotCreateInfo*, VkAllocationCallbacks*, VkPrivateDataSlot*, VkResult>)NativeLib.LoadFunctionPointer("vkCreatePrivateDataSlotEXT");
			vkDestroyPrivateDataSlotEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkPrivateDataSlot, VkAllocationCallbacks*, void>)NativeLib.LoadFunctionPointer("vkDestroyPrivateDataSlotEXT");
			vkSetPrivateDataEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkObjectType, ulong, VkPrivateDataSlot, ulong, VkResult>)NativeLib.LoadFunctionPointer("vkSetPrivateDataEXT");
			vkGetPrivateDataEXT_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkObjectType, ulong, VkPrivateDataSlot, ulong*, void>)NativeLib.LoadFunctionPointer("vkGetPrivateDataEXT");
			vkCmdSetEvent2KHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkEvent, VkDependencyInfo*, void>)NativeLib.LoadFunctionPointer("vkCmdSetEvent2KHR");
			vkCmdResetEvent2KHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkEvent, ulong, void>)NativeLib.LoadFunctionPointer("vkCmdResetEvent2KHR");
			vkCmdWaitEvents2KHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, VkEvent*, VkDependencyInfo*, void>)NativeLib.LoadFunctionPointer("vkCmdWaitEvents2KHR");
			vkCmdPipelineBarrier2KHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkDependencyInfo*, void>)NativeLib.LoadFunctionPointer("vkCmdPipelineBarrier2KHR");
			vkCmdWriteTimestamp2KHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, ulong, VkQueryPool, uint, void>)NativeLib.LoadFunctionPointer("vkCmdWriteTimestamp2KHR");
			vkQueueSubmit2KHR_ptr = (delegate* unmanaged[Cdecl]<VkQueue, uint, VkSubmitInfo2*, VkFence, VkResult>)NativeLib.LoadFunctionPointer("vkQueueSubmit2KHR");
			vkCmdCopyBuffer2KHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCopyBufferInfo2*, void>)NativeLib.LoadFunctionPointer("vkCmdCopyBuffer2KHR");
			vkCmdCopyImage2KHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCopyImageInfo2*, void>)NativeLib.LoadFunctionPointer("vkCmdCopyImage2KHR");
			vkCmdCopyBufferToImage2KHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCopyBufferToImageInfo2*, void>)NativeLib.LoadFunctionPointer("vkCmdCopyBufferToImage2KHR");
			vkCmdCopyImageToBuffer2KHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkCopyImageToBufferInfo2*, void>)NativeLib.LoadFunctionPointer("vkCmdCopyImageToBuffer2KHR");
			vkCmdBlitImage2KHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBlitImageInfo2*, void>)NativeLib.LoadFunctionPointer("vkCmdBlitImage2KHR");
			vkCmdResolveImage2KHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkResolveImageInfo2*, void>)NativeLib.LoadFunctionPointer("vkCmdResolveImage2KHR");
			vkCmdSetRasterizerDiscardEnableEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void>)NativeLib.LoadFunctionPointer("vkCmdSetRasterizerDiscardEnableEXT");
			vkCmdSetDepthBiasEnableEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void>)NativeLib.LoadFunctionPointer("vkCmdSetDepthBiasEnableEXT");
			vkCmdSetPrimitiveRestartEnableEXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBool32, void>)NativeLib.LoadFunctionPointer("vkCmdSetPrimitiveRestartEnableEXT");
			vkGetDeviceBufferMemoryRequirementsKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDeviceBufferMemoryRequirements*, VkMemoryRequirements2*, void>)NativeLib.LoadFunctionPointer("vkGetDeviceBufferMemoryRequirementsKHR");
			vkGetDeviceImageMemoryRequirementsKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDeviceImageMemoryRequirements*, VkMemoryRequirements2*, void>)NativeLib.LoadFunctionPointer("vkGetDeviceImageMemoryRequirementsKHR");
			vkGetDeviceImageSparseMemoryRequirementsKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDeviceImageMemoryRequirements*, uint*, VkSparseImageMemoryRequirements2*, void>)NativeLib.LoadFunctionPointer("vkGetDeviceImageSparseMemoryRequirementsKHR");
			vkCmdBindIndexBuffer2KHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBuffer, ulong, ulong, VkIndexType, void>)NativeLib.LoadFunctionPointer("vkCmdBindIndexBuffer2KHR");
			vkGetRenderingAreaGranularityKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkRenderingAreaInfo*, VkExtent2D*, void>)NativeLib.LoadFunctionPointer("vkGetRenderingAreaGranularityKHR");
			vkGetDeviceImageSubresourceLayoutKHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkDeviceImageSubresourceInfo*, VkSubresourceLayout2*, void>)NativeLib.LoadFunctionPointer("vkGetDeviceImageSubresourceLayoutKHR");
			vkGetImageSubresourceLayout2KHR_ptr = (delegate* unmanaged[Cdecl]<VkDevice, VkImage, VkImageSubresource2*, VkSubresourceLayout2*, void>)NativeLib.LoadFunctionPointer("vkGetImageSubresourceLayout2KHR");
			vkCmdSetLineStippleKHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, uint, ushort, void>)NativeLib.LoadFunctionPointer("vkCmdSetLineStippleKHR");
			vkCmdBindDescriptorSets2KHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkBindDescriptorSetsInfo*, void>)NativeLib.LoadFunctionPointer("vkCmdBindDescriptorSets2KHR");
			vkCmdPushConstants2KHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPushConstantsInfo*, void>)NativeLib.LoadFunctionPointer("vkCmdPushConstants2KHR");
			vkCmdPushDescriptorSet2KHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPushDescriptorSetInfo*, void>)NativeLib.LoadFunctionPointer("vkCmdPushDescriptorSet2KHR");
			vkCmdPushDescriptorSetWithTemplate2KHR_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkPushDescriptorSetWithTemplateInfo*, void>)NativeLib.LoadFunctionPointer("vkCmdPushDescriptorSetWithTemplate2KHR");
			vkCmdEndRendering2EXT_ptr = (delegate* unmanaged[Cdecl]<VkCommandBuffer, VkRenderingEndInfoKHR*, void>)NativeLib.LoadFunctionPointer("vkCmdEndRendering2EXT");
		}
	}
}
