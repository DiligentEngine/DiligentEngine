using System;
using System.Collections.Generic;
using Diligent.Core;
using Evergine.Bindings.Vulkan;

namespace Diligent.RHI.Vulkan;

/// A compiled ray tracing pipeline: its shaders, and the groups that address them.
public sealed unsafe class VulkanRayTracingPipeline : IRayTracingPipeline
{
    /// The device's tables, BORROWED: the handles a descriptor names are looked up here.
    public VulkanTables? Tables;

    private VkPipeline m_pipeline;
    private VulkanPipelineLayout? m_layout;

    public IPipelineLayout Layout => m_layout!;

    public VkPipeline Handle => m_pipeline;

    public Result Initialize(VkDevice device, RayTracingPipelineDesc desc)
    {
        m_layout = VulkanTables.LookUp(Tables, desc.Layout);
        if (m_layout == null)
        {
            return ErrorCode.Unknown;
        }

        ReadOnlySpan<ProgrammableStage> descStages = desc.Stages.Span;
        ReadOnlySpan<RayTracingShaderGroup> descGroups = desc.Groups.Span;
        int stageCount = descStages.Length;
        int groupCount = descGroups.Length;
        if ((stageCount == 0) || (groupCount == 0))
        {
            return ErrorCode.Unknown;
        }

        VkPipelineShaderStageCreateInfo* stages =
            stackalloc VkPipelineShaderStageCreateInfo[stageCount];

        // The names must outlive the create call, which only holds pointers.
        List<VulkanStrings.Utf8> entryPoints = [];

        try
        {
            for (int i = 0; i < stageCount; i++)
            {
                VulkanShaderModule? module = VulkanTables.LookUp(Tables, descStages[i].Module);
                if (module == null)
                {
                    return ErrorCode.Unknown;
                }

                VulkanStrings.Utf8 entry = new VulkanStrings.Utf8(
                    descStages[i].ResolvedEntryPoint(module.EntryPoint) ?? string.Empty);
                entryPoints.Add(entry);

                stages[i] = new VkPipelineShaderStageCreateInfo();
                stages[i].module = module.Handle;
                stages[i].pName = entry.Pointer;
                stages[i].stage = ToRayTracingStage(descStages[i].Stage);
            }

            VkRayTracingShaderGroupCreateInfoKHR* groups =
                stackalloc VkRayTracingShaderGroupCreateInfoKHR[groupCount];
            for (int i = 0; i < groupCount; i++)
            {
                RayTracingShaderGroup group = descGroups[i];
                groups[i] = new VkRayTracingShaderGroupCreateInfoKHR();
                groups[i].type = group.Type switch
                {
                    RayTracingShaderGroupType.General => VkRayTracingShaderGroupTypeKHR
                        .VK_RAY_TRACING_SHADER_GROUP_TYPE_GENERAL_KHR,
                    RayTracingShaderGroupType.TrianglesHitGroup =>
                        VkRayTracingShaderGroupTypeKHR
                            .VK_RAY_TRACING_SHADER_GROUP_TYPE_TRIANGLES_HIT_GROUP_KHR,
                    RayTracingShaderGroupType.ProceduralHitGroup =>
                        VkRayTracingShaderGroupTypeKHR
                            .VK_RAY_TRACING_SHADER_GROUP_TYPE_PROCEDURAL_HIT_GROUP_KHR,

                    // Beef's switch was exhaustive over the three. A fourth value is not a
                    // group type, and General is the one that needs no hit shaders, so a
                    // mislabelled group fails at creation with a driver message rather than
                    // being built as a hit group with nothing in it.
                    _ => VkRayTracingShaderGroupTypeKHR
                        .VK_RAY_TRACING_SHADER_GROUP_TYPE_GENERAL_KHR,
                };

                // An unused slot carries all ones, which is exactly VK_SHADER_UNUSED_KHR, so
                // the RHI's UnusedShader passes straight through.
                groups[i].generalShader = group.GeneralShaderIndex;
                groups[i].closestHitShader = group.ClosestHitShaderIndex;
                groups[i].anyHitShader = group.AnyHitShaderIndex;
                groups[i].intersectionShader = group.IntersectionShaderIndex;
            }

            VkRayTracingPipelineCreateInfoKHR createInfo =
                new VkRayTracingPipelineCreateInfoKHR();
            createInfo.stageCount = (uint)stageCount;
            createInfo.pStages = stages;
            createInfo.groupCount = (uint)groupCount;
            createInfo.pGroups = groups;

            // Declared up front because the driver sizes the traversal stack from it, and
            // exceeding it at runtime is undefined rather than diagnosed.
            createInfo.maxPipelineRayRecursionDepth = desc.MaxRecursionDepth;
            createInfo.layout = m_layout.Handle;

            VkPipelineCache cache = VkPipelineCache.Null;
            VulkanPipelineCache? pipelineCache = VulkanTables.LookUp(Tables, desc.Cache);
            if (pipelineCache != null)
            {
                cache = pipelineCache.Handle;
            }

            VkPipeline pipeline;
            if (VulkanNative.vkCreateRayTracingPipelinesKHR(device,
                VkDeferredOperationKHR.Null, cache, 1, &createInfo, null, &pipeline)
                != VkResult.VK_SUCCESS)
            {
                return ErrorCode.Unknown;
            }

            m_pipeline = pipeline;
            return Result.Ok;
        }
        finally
        {
            foreach (VulkanStrings.Utf8 entry in entryPoints)
            {
                entry.Dispose();
            }
        }
    }

    /// Anything that is not a ray tracing stage falls back to ray generation: a pipeline
    /// built from a mislabelled stage fails at creation with a driver message rather than
    /// silently doing something else.
    private static VkShaderStageFlags ToRayTracingStage(ShaderStage stage) => stage switch
    {
        ShaderStage.RayGen => VkShaderStageFlags.VK_SHADER_STAGE_RAYGEN_BIT_KHR,
        ShaderStage.Miss => VkShaderStageFlags.VK_SHADER_STAGE_MISS_BIT_KHR,
        ShaderStage.ClosestHit => VkShaderStageFlags.VK_SHADER_STAGE_CLOSEST_HIT_BIT_KHR,
        ShaderStage.AnyHit => VkShaderStageFlags.VK_SHADER_STAGE_ANY_HIT_BIT_KHR,
        ShaderStage.Intersection =>
            VkShaderStageFlags.VK_SHADER_STAGE_INTERSECTION_BIT_KHR,
        ShaderStage.Callable => VkShaderStageFlags.VK_SHADER_STAGE_CALLABLE_BIT_KHR,
        _ => VkShaderStageFlags.VK_SHADER_STAGE_RAYGEN_BIT_KHR,
    };

    public void Cleanup(VkDevice device)
    {
        if (m_pipeline != VkPipeline.Null)
        {
            VulkanNative.vkDestroyPipeline(device, m_pipeline, null);
            m_pipeline = VkPipeline.Null;
        }
    }
}
