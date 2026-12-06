using System;
using Diligent.Core;
using Evergine.Bindings.Vulkan;

namespace Diligent.RHI.Vulkan;

/// A pipeline layout: the set layouts a pipeline binds, and its push constant ranges.
public sealed unsafe class VulkanPipelineLayout : IPipelineLayout
{
    /// The device's tables, BORROWED: the handles a descriptor names are looked up here.
    public VulkanTables? Tables;

    private VkPipelineLayout m_layout;

    public VkPipelineLayout Handle => m_layout;

    public Result Initialize(VkDevice device, PipelineLayoutDesc desc)
    {
        ReadOnlySpan<BindGroupLayoutHandle> layouts = desc.BindGroupLayouts.Span;
        int layoutCount = layouts.Length;
        VkDescriptorSetLayout* setLayouts =
            stackalloc VkDescriptorSetLayout[(layoutCount == 0) ? 1 : layoutCount];

        for (int i = 0; i < layoutCount; i++)
        {
            VulkanBindGroupLayout? layout = VulkanTables.LookUp(Tables, layouts[i]);

            // A null or foreign layout would leave a null handle in the array, which the
            // driver dereferences: refused here instead.
            if (layout == null)
            {
                return ErrorCode.Unknown;
            }

            setLayouts[i] = layout.Handle;
        }

        ReadOnlySpan<PushConstantRange> ranges = desc.PushConstantRanges.Span;
        int rangeCount = ranges.Length;
        VkPushConstantRange* pushRanges =
            stackalloc VkPushConstantRange[(rangeCount == 0) ? 1 : rangeCount];
        for (int i = 0; i < rangeCount; i++)
        {
            PushConstantRange range = ranges[i];
            pushRanges[i] = default;
            pushRanges[i].stageFlags = VulkanConversions.ToVkShaderStageFlags(range.Stages);
            pushRanges[i].offset = range.Offset;
            pushRanges[i].size = range.Size;
        }

        VkPipelineLayoutCreateInfo createInfo = new VkPipelineLayoutCreateInfo();
        createInfo.setLayoutCount = (uint)layoutCount;
        createInfo.pSetLayouts = (layoutCount > 0) ? setLayouts : null;
        createInfo.pushConstantRangeCount = (uint)rangeCount;
        createInfo.pPushConstantRanges = (rangeCount > 0) ? pushRanges : null;

        VkPipelineLayout layoutHandle;
        if (VulkanNative.vkCreatePipelineLayout(device, &createInfo, null, &layoutHandle)
            != VkResult.VK_SUCCESS)
        {
            return ErrorCode.Unknown;
        }

        m_layout = layoutHandle;
        return Result.Ok;
    }

    public void Cleanup(VkDevice device)
    {
        if (m_layout != VkPipelineLayout.Null)
        {
            VulkanNative.vkDestroyPipelineLayout(device, m_layout, null);
            m_layout = VkPipelineLayout.Null;
        }
    }
}
