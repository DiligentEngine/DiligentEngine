using Diligent.Core;
using Evergine.Bindings.Vulkan;

namespace Diligent.RHI.Vulkan;

/// A compiled compute pipeline.
public sealed unsafe class VulkanComputePipeline : IComputePipeline
{
    /// The device's tables, BORROWED: the handles a descriptor names are looked up here.
    public VulkanTables? Tables;

    private VkPipeline m_pipeline;
    private VulkanPipelineLayout? m_layout;

    public IPipelineLayout Layout => m_layout!;

    public VkPipeline Handle => m_pipeline;

    public Result Initialize(VkDevice device, ComputePipelineDesc desc)
    {
        m_layout = VulkanTables.LookUp(Tables, desc.Layout);
        if (m_layout == null)
        {
            return ErrorCode.Unknown;
        }

        VulkanShaderModule? module = VulkanTables.LookUp(Tables, desc.Compute.Module);
        if (module == null)
        {
            return ErrorCode.Unknown;
        }

        string? resolved = desc.Compute.ResolvedEntryPoint(module.EntryPoint);
        if (string.IsNullOrEmpty(resolved))
        {
            return ErrorCode.Unknown; // no entry point named by the stage or its module
        }

        // Outlives the create call, which only holds a pointer to it.
        using VulkanStrings.Utf8 entryPoint = new VulkanStrings.Utf8(resolved);

        VkPipelineShaderStageCreateInfo stage = new VkPipelineShaderStageCreateInfo();
        stage.stage = VkShaderStageFlags.VK_SHADER_STAGE_COMPUTE_BIT;
        stage.module = module.Handle;
        stage.pName = entryPoint.Pointer;

        VkComputePipelineCreateInfo createInfo = new VkComputePipelineCreateInfo();
        createInfo.stage = stage;
        createInfo.layout = m_layout.Handle;

        VkPipelineCache cache = VkPipelineCache.Null;
        VulkanPipelineCache? pipelineCache = VulkanTables.LookUp(Tables, desc.Cache);
        if (pipelineCache != null)
        {
            cache = pipelineCache.Handle;
        }

        VkPipeline pipeline;
        if (VulkanNative.vkCreateComputePipelines(device, cache, 1, &createInfo, null,
            &pipeline) != VkResult.VK_SUCCESS)
        {
            return ErrorCode.Unknown;
        }

        m_pipeline = pipeline;
        return Result.Ok;
    }

    public void Cleanup(VkDevice device)
    {
        if (m_pipeline != VkPipeline.Null)
        {
            VulkanNative.vkDestroyPipeline(device, m_pipeline, null);
            m_pipeline = VkPipeline.Null;
        }
    }
}
