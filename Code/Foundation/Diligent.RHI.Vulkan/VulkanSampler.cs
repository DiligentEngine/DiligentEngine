using Diligent.Core;
using Evergine.Bindings.Vulkan;

namespace Diligent.RHI.Vulkan;

/// A Vulkan sampler.
public sealed unsafe class VulkanSampler : ISampler
{
    private SamplerDesc m_desc;
    private VkSampler m_sampler;

    public SamplerDesc Desc => m_desc;

    public VkSampler Handle => m_sampler;

    public Result Initialize(VkDevice device, SamplerDesc desc)
    {
        m_desc = desc;

        VkSamplerCreateInfo createInfo = new VkSamplerCreateInfo();
        createInfo.magFilter = VulkanConversions.ToVkFilter(desc.MagFilter);
        createInfo.minFilter = VulkanConversions.ToVkFilter(desc.MinFilter);
        createInfo.mipmapMode = VulkanConversions.ToVkMipmapMode(desc.MipmapFilter);
        createInfo.addressModeU = VulkanConversions.ToVkAddressMode(desc.AddressU);
        createInfo.addressModeV = VulkanConversions.ToVkAddressMode(desc.AddressV);
        createInfo.addressModeW = VulkanConversions.ToVkAddressMode(desc.AddressW);
        createInfo.mipLodBias = desc.MipLodBias;

        // Anisotropy is enabled by ASKING for more than one sample, so a caller need not
        // set a flag and a number that could disagree.
        createInfo.anisotropyEnable = desc.MaxAnisotropy > 1;
        createInfo.maxAnisotropy = (float)desc.MaxAnisotropy;
        createInfo.minLod = desc.MinLod;
        createInfo.maxLod = desc.MaxLod;
        createInfo.borderColor = VulkanConversions.ToVkBorderColor(desc.BorderColor);
        createInfo.unnormalizedCoordinates = false;

        // A comparison sampler, which is what shadow map filtering uses: the hardware
        // compares against a reference and filters the RESULT rather than the depth.
        if (desc.Compare.HasValue)
        {
            createInfo.compareEnable = true;
            createInfo.compareOp = VulkanConversions.ToVkCompareOp(desc.Compare.Value);
        }

        VkSampler sampler;
        if (VulkanNative.vkCreateSampler(device, &createInfo, null, &sampler)
            != VkResult.VK_SUCCESS)
        {
            return ErrorCode.Unknown;
        }

        m_sampler = sampler;
        return Result.Ok;
    }

    public void Cleanup(VkDevice device)
    {
        if (m_sampler != VkSampler.Null)
        {
            VulkanNative.vkDestroySampler(device, m_sampler, null);
            m_sampler = VkSampler.Null;
        }
    }
}
