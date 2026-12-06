using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using Diligent.Core;
using Evergine.Bindings.Vulkan;

namespace Diligent.RHI.Vulkan;

/// A Vulkan image and the memory behind it.
///
/// One allocation per texture, with no sub allocation, so the live count is tracked: it
/// trends toward the driver's maxMemoryAllocationCount, and knowing how many were
/// outstanding when an allocation failed is most of the diagnosis.
public sealed unsafe class VulkanTexture : ITexture
{
    private static int s_liveAllocations;
    private static int s_failureCount;

    /// How many texture allocations are outstanding across the process.
    public static int LiveAllocations => Volatile.Read(ref s_liveAllocations);

    private TextureDesc m_desc;
    private VkImage m_image;

    /// Per subresource layouts, used ONLY while they disagree.
    ///
    /// Empty is the common case and means CurrentLayout covers everything. Tracking per
    /// subresource is promoted to when part of an image is transitioned on its own, as
    /// generating mips does, and collapsed back the moment they all match again: an image
    /// that is uniform is far more common, and a barrier over a uniform image needs no
    /// per level bookkeeping.
    private readonly List<VkImageLayout> m_subresourceLayouts = [];

    private VkDeviceMemory m_memory;

    /// The bytes the driver allocated for it (IDevice.Counters); nought for an image it does
    /// not own, a swap chain's.
    private ulong m_allocationSize;

    /// False for a swap chain image, which the chain owns and this only describes.
    private bool m_ownsImage = true;

    /// The layout the whole image is in, when every subresource agrees.
    public VkImageLayout CurrentLayout = VkImageLayout.VK_IMAGE_LAYOUT_UNDEFINED;

    public TextureDesc Desc => m_desc;

    public ulong AllocationSize => m_allocationSize;

    public VkImage Handle => m_image;

    public Result Initialize(VkDevice device, VulkanAdapter adapter, TextureDesc desc)
    {
        m_desc = desc;
        m_ownsImage = true;

        VkImageCreateInfo createInfo = new VkImageCreateInfo();
        createInfo.imageType = VulkanConversions.ToVkImageType(desc.Dimension);
        createInfo.format = VulkanConversions.ToVkFormat(desc.Format);
        createInfo.extent = new VkExtent3D
        {
            width = desc.Width,
            height = desc.Height,
            depth = desc.Depth,
        };
        createInfo.mipLevels = desc.MipLevelCount;
        createInfo.arrayLayers = desc.ArrayLayerCount;
        createInfo.samples = VulkanConversions.ToVkSampleCount(desc.SampleCount);
        createInfo.tiling = VkImageTiling.VK_IMAGE_TILING_OPTIMAL;
        createInfo.usage = VulkanConversions.ToVkImageUsage(desc.Usage);
        createInfo.sharingMode = VkSharingMode.VK_SHARING_MODE_EXCLUSIVE;
        createInfo.initialLayout = VkImageLayout.VK_IMAGE_LAYOUT_UNDEFINED;

        // Six or more layers on a 2D texture is what a cube map is made from, and the flag
        // has to be set at CREATION for a cube view to be possible later.
        // Cube-compatible only where a cube can be: square, six layers or more. A non-square
        // array of six layers (a texture atlas, a shadow array) failed to create with it.
        if ((desc.ArrayLayerCount >= 6) && (desc.Dimension == TextureDimension.Texture2D)
            && (desc.Width == desc.Height))
        {
            createInfo.flags |= VkImageCreateFlags.VK_IMAGE_CREATE_CUBE_COMPATIBLE_BIT;
        }

        // A view may also take the format's sRGB or UNORM twin: mutable, listing exactly the
        // two so the driver keeps its compression for them (the Vulkan 1.2 core format list).
        VkFormat* viewFormats = stackalloc VkFormat[2]
        {
            createInfo.format,
            VkFormat.VK_FORMAT_UNDEFINED,
        };

        VkImageFormatListCreateInfo formatList = new VkImageFormatListCreateInfo();
        if (desc.AlternateViewFormat != TextureFormat.Undefined)
        {
            viewFormats[1] = VulkanConversions.ToVkFormat(desc.AlternateViewFormat);
            formatList.viewFormatCount = 2;
            formatList.pViewFormats = viewFormats;
            createInfo.pNext = &formatList;
            createInfo.flags |= VkImageCreateFlags.VK_IMAGE_CREATE_MUTABLE_FORMAT_BIT;
        }

        VkImage image;
        if (VulkanNative.vkCreateImage(device, &createInfo, null, &image)
            != VkResult.VK_SUCCESS)
        {
            return ErrorCode.Unknown;
        }

        m_image = image;

        VkMemoryRequirements requirements = default;
        VulkanNative.vkGetImageMemoryRequirements(device, m_image, &requirements);

        // Device local always: an image is never mapped, and tiling is opaque anyway.
        int memoryType = adapter.FindMemoryType(requirements.memoryTypeBits,
            VkMemoryPropertyFlags.VK_MEMORY_PROPERTY_DEVICE_LOCAL_BIT);
        if (memoryType < 0)
        {
            VulkanNative.vkDestroyImage(device, m_image, null);
            m_image = VkImage.Null;
            return ErrorCode.Unknown;
        }

        VkMemoryAllocateInfo allocateInfo = new VkMemoryAllocateInfo();
        allocateInfo.allocationSize = requirements.size;
        allocateInfo.memoryTypeIndex = (uint)memoryType;

        VkDeviceMemory memory;
        VkResult allocateResult =
            VulkanNative.vkAllocateMemory(device, &allocateInfo, null, &memory);
        if (allocateResult != VkResult.VK_SUCCESS)
        {
            // Throttled so a failure storm cannot flood the log, but the FIRST one always
            // reports. The result separates running out of memory from hitting the
            // allocation count ceiling, and the live count says which is likely.
            int failures = Interlocked.Increment(ref s_failureCount);
            if (((failures - 1) % 90) == 0)
            {
                RhiLog.Error($"VulkanTexture: vkAllocateMemory failed ({allocateResult}) "
                    + $"size={requirements.size} liveAllocations={LiveAllocations} "
                    + $"failure #{failures}");
            }

            VulkanNative.vkDestroyImage(device, m_image, null);
            m_image = VkImage.Null;
            return ErrorCode.Unknown;
        }

        m_memory = memory;
        m_allocationSize = requirements.size;

        Interlocked.Increment(ref s_liveAllocations);
        VulkanNative.vkBindImageMemory(device, m_image, m_memory, 0);
        return Result.Ok;
    }

    /// Describes an image this does NOT own, which is what a swap chain back buffer is.
    public void InitializeFromExisting(VkImage image, TextureDesc desc)
    {
        m_image = image;
        m_desc = desc;
        m_ownsImage = false;
    }

    public VkImageLayout GetSubresourceLayout(uint mip, uint layer)
    {
        if (m_subresourceLayouts.Count == 0)
        {
            return CurrentLayout;
        }

        long index = (long)mip + ((long)layer * m_desc.MipLevelCount);
        if ((index < 0) || (index >= m_subresourceLayouts.Count))
        {
            return CurrentLayout;
        }

        return m_subresourceLayouts[(int)index];
    }

    /// Records that a range is now in `layout`.
    public void SetSubresourceLayout(uint baseMip, uint mipCount, uint baseLayer,
        uint layerCount, VkImageLayout layout)
    {
        uint totalMips = m_desc.MipLevelCount;
        uint totalLayers = uint.Max(m_desc.ArrayLayerCount, 1);
        uint mipEnd = (mipCount == uint.MaxValue)
            ? totalMips
            : uint.Min(baseMip + mipCount, totalMips);
        uint layerEnd = (layerCount == uint.MaxValue)
            ? totalLayers
            : uint.Min(baseLayer + layerCount, totalLayers);

        // The whole image, so collapse to a single layout and drop the per subresource
        // table entirely.
        if ((baseMip == 0) && (mipEnd >= totalMips) && (baseLayer == 0)
            && (layerEnd >= totalLayers))
        {
            CurrentLayout = layout;
            m_subresourceLayouts.Clear();
            return;
        }

        if (m_subresourceLayouts.Count == 0)
        {
            // Nothing changes, so stay uniform rather than paying for a table.
            if (layout == CurrentLayout)
            {
                return;
            }

            for (uint i = 0; i < (totalMips * totalLayers); i++)
            {
                m_subresourceLayouts.Add(CurrentLayout);
            }
        }

        Span<VkImageLayout> layouts = CollectionsMarshal.AsSpan(m_subresourceLayouts);
        for (uint layer = baseLayer; layer < layerEnd; layer++)
        {
            for (uint mip = baseMip; mip < mipEnd; mip++)
            {
                layouts[(int)(mip + (layer * totalMips))] = layout;
            }
        }

        // Back to uniform the moment they all agree again.
        VkImageLayout first = layouts[0];
        for (int i = 1; i < layouts.Length; i++)
        {
            if (layouts[i] != first)
            {
                return;
            }
        }

        CurrentLayout = first;
        m_subresourceLayouts.Clear();
    }

    public void Cleanup(VkDevice device)
    {
        if (m_memory != VkDeviceMemory.Null)
        {
            VulkanNative.vkFreeMemory(device, m_memory, null);
            m_memory = VkDeviceMemory.Null;
            Interlocked.Decrement(ref s_liveAllocations);
        }

        if (m_ownsImage && (m_image != VkImage.Null))
        {
            VulkanNative.vkDestroyImage(device, m_image, null);
        }

        m_image = VkImage.Null;
    }
}
