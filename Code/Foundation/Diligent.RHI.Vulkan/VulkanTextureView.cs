using Diligent.Core;
using Evergine.Bindings.Vulkan;

namespace Diligent.RHI.Vulkan;

/// A view onto part of an image.
public sealed unsafe class VulkanTextureView : ITextureView
{
    private TextureViewDesc m_desc;

    /// By handle: a view outlives its texture's destroy without pointing at freed memory.
    private TextureHandle m_texture;

    private VkImageView m_imageView;

    private uint m_width;
    private uint m_height;
    private TextureFormat m_format;

    public TextureViewDesc Desc => m_desc;

    public TextureHandle Texture => m_texture;

    public VkImageView Handle => m_imageView;

    /// The view's BASE MIP extent, which is not the texture's own size.
    public uint Width => m_width;

    public uint Height => m_height;

    public TextureFormat Format => m_format;

    /// `texture` is the object `handle` names, read here for the image and its size; only the
    /// handle is kept.
    public Result Initialize(VkDevice device, VulkanTexture texture, TextureHandle handle,
        TextureViewDesc desc)
    {
        m_desc = desc;
        m_texture = handle;

        // The extent of the mip this view STARTS at, halved per level, not the texture's
        // mip zero size. A render pass takes its render area from these, so a stale mip
        // zero size here overruns an attachment on any mip past the first and faults the
        // GPU. Shadow maps only ever target mip zero; a prefilter chain is the first thing
        // to render into a smaller one.
        m_width = uint.Max(1, texture.Desc.Width >> (int)desc.BaseMipLevel);
        m_height = uint.Max(1, texture.Desc.Height >> (int)desc.BaseMipLevel);

        // Undefined means the texture's own format. Naming a different one reinterprets,
        // which is how an sRGB target is written as linear.
        m_format = (desc.Format == TextureFormat.Undefined)
            ? texture.Desc.Format
            : desc.Format;

        VkImageViewCreateInfo createInfo = new VkImageViewCreateInfo();
        createInfo.image = texture.Handle;
        createInfo.viewType = VulkanConversions.ToVkImageViewType(desc.Dimension);
        createInfo.format = VulkanConversions.ToVkFormat(m_format);
        createInfo.components = new VkComponentMapping
        {
            r = VkComponentSwizzle.VK_COMPONENT_SWIZZLE_IDENTITY,
            g = VkComponentSwizzle.VK_COMPONENT_SWIZZLE_IDENTITY,
            b = VkComponentSwizzle.VK_COMPONENT_SWIZZLE_IDENTITY,
            a = VkComponentSwizzle.VK_COMPONENT_SWIZZLE_IDENTITY,
        };

        // Zero means "the rest", which is what a view of a whole texture asks for without
        // having to know how many levels or layers it has.
        uint mipCount = (desc.MipLevelCount > 0)
            ? desc.MipLevelCount
            : (texture.Desc.MipLevelCount - desc.BaseMipLevel);
        uint layerCount = (desc.ArrayLayerCount > 0)
            ? desc.ArrayLayerCount
            : (texture.Desc.ArrayLayerCount - desc.BaseArrayLayer);

        VkImageAspectFlags aspect = desc.Aspect switch
        {
            TextureAspect.DepthOnly => VkImageAspectFlags.VK_IMAGE_ASPECT_DEPTH_BIT,
            TextureAspect.StencilOnly => VkImageAspectFlags.VK_IMAGE_ASPECT_STENCIL_BIT,
            _ => VulkanConversions.GetAspectMask(m_format),
        };

        createInfo.subresourceRange = new VkImageSubresourceRange
        {
            aspectMask = aspect,
            baseMipLevel = desc.BaseMipLevel,
            levelCount = mipCount,
            baseArrayLayer = desc.BaseArrayLayer,
            layerCount = layerCount,
        };

        VkImageView imageView;
        if (VulkanNative.vkCreateImageView(device, &createInfo, null, &imageView)
            != VkResult.VK_SUCCESS)
        {
            return ErrorCode.Unknown;
        }

        m_imageView = imageView;
        return Result.Ok;
    }

    public void Cleanup(VkDevice device)
    {
        if (m_imageView != VkImageView.Null)
        {
            VulkanNative.vkDestroyImageView(device, m_imageView, null);
            m_imageView = VkImageView.Null;
        }
    }
}
