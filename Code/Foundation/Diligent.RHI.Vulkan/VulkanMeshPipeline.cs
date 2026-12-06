using System;
using System.Collections.Generic;
using Diligent.Core;
using Evergine.Bindings.Vulkan;

namespace Diligent.RHI.Vulkan;

/// A compiled mesh shader pipeline.
///
/// A graphics pipeline like the render one, except there is NO vertex input and no input
/// assembly at all: a mesh shader produces its own primitives rather than reading a vertex
/// buffer, which is the point of it.
public sealed unsafe class VulkanMeshPipeline : IMeshPipeline
{
    /// The device's tables, BORROWED: the handles a descriptor names are looked up here.
    public VulkanTables? Tables;

    private VkPipeline m_pipeline;
    private VulkanPipelineLayout? m_layout;

    public IPipelineLayout Layout => m_layout!;

    public VkPipeline Handle => m_pipeline;

    public Result Initialize(VkDevice device, MeshPipelineDesc desc)
    {
        m_layout = VulkanTables.LookUp(Tables, desc.Layout);
        if (m_layout == null)
        {
            return ErrorCode.Unknown;
        }

        VulkanShaderModule? meshModule = VulkanTables.LookUp(Tables, desc.Mesh.Module);
        if (meshModule == null)
        {
            return ErrorCode.Unknown;
        }

        string? resolvedMesh = desc.Mesh.ResolvedEntryPoint(meshModule.EntryPoint);
        if (string.IsNullOrEmpty(resolvedMesh))
        {
            return ErrorCode.Unknown; // no entry point named by the stage or its module
        }

        // The names must outlive the create call, which only holds pointers into them. The
        // Beef declared all three `scope String`s up front for the same reason.
        List<VulkanStrings.Utf8> entryPoints = [];

        try
        {
            VkPipelineShaderStageCreateInfo* stages =
                stackalloc VkPipelineShaderStageCreateInfo[3];
            int stageCount = 0;

            // The task stage is optional: without it the mesh shader is dispatched directly.
            if (desc.Task.HasValue)
            {
                VulkanShaderModule? taskModule =
                    VulkanTables.LookUp(Tables, desc.Task.Value.Module);
                if (taskModule != null)
                {
                    VulkanStrings.Utf8 taskEntry = new VulkanStrings.Utf8(
                        desc.Task.Value.ResolvedEntryPoint(taskModule.EntryPoint)
                            ?? string.Empty);
                    entryPoints.Add(taskEntry);

                    VkPipelineShaderStageCreateInfo taskStage =
                        new VkPipelineShaderStageCreateInfo();
                    taskStage.stage = VkShaderStageFlags.VK_SHADER_STAGE_TASK_BIT_EXT;
                    taskStage.module = taskModule.Handle;
                    taskStage.pName = taskEntry.Pointer;
                    stages[stageCount] = taskStage;
                    stageCount++;
                }
            }

            VulkanStrings.Utf8 meshEntry = new VulkanStrings.Utf8(resolvedMesh);
            entryPoints.Add(meshEntry);

            VkPipelineShaderStageCreateInfo meshStage =
                new VkPipelineShaderStageCreateInfo();
            meshStage.stage = VkShaderStageFlags.VK_SHADER_STAGE_MESH_BIT_EXT;
            meshStage.module = meshModule.Handle;
            meshStage.pName = meshEntry.Pointer;
            stages[stageCount] = meshStage;
            stageCount++;

            if (desc.Fragment.HasValue)
            {
                VulkanShaderModule? fragmentModule =
                    VulkanTables.LookUp(Tables, desc.Fragment.Value.Shader.Module);
                if (fragmentModule != null)
                {
                    VulkanStrings.Utf8 fragmentEntry = new VulkanStrings.Utf8(
                        desc.Fragment.Value.Shader.ResolvedEntryPoint(
                            fragmentModule.EntryPoint) ?? string.Empty);
                    entryPoints.Add(fragmentEntry);

                    VkPipelineShaderStageCreateInfo fragmentStage =
                        new VkPipelineShaderStageCreateInfo();
                    fragmentStage.stage = VkShaderStageFlags.VK_SHADER_STAGE_FRAGMENT_BIT;
                    fragmentStage.module = fragmentModule.Handle;
                    fragmentStage.pName = fragmentEntry.Pointer;
                    stages[stageCount] = fragmentStage;
                    stageCount++;
                }
            }

            ReadOnlySpan<ColorTargetState> targets = desc.ColorTargets.Span;
            int targetCount = targets.Length;

            VkPipelineColorBlendAttachmentState[] blendAttachments =
                new VkPipelineColorBlendAttachmentState[(targetCount == 0) ? 1 : targetCount];
            VkFormat[] colorFormats = new VkFormat[(targetCount == 0) ? 1 : targetCount];

            for (int i = 0; i < targetCount; i++)
            {
                blendAttachments[i] = default;
                blendAttachments[i].colorWriteMask =
                    VulkanConversions.ToVkColorWriteMask(targets[i].WriteMask);
                if (targets[i].Blend.HasValue)
                {
                    BlendState blend = targets[i].Blend!.Value;
                    blendAttachments[i].blendEnable = true;
                    blendAttachments[i].srcColorBlendFactor =
                        VulkanConversions.ToVkBlendFactor(blend.Color.SrcFactor);
                    blendAttachments[i].dstColorBlendFactor =
                        VulkanConversions.ToVkBlendFactor(blend.Color.DstFactor);
                    blendAttachments[i].colorBlendOp =
                        VulkanConversions.ToVkBlendOp(blend.Color.Operation);
                    blendAttachments[i].srcAlphaBlendFactor =
                        VulkanConversions.ToVkBlendFactor(blend.Alpha.SrcFactor);
                    blendAttachments[i].dstAlphaBlendFactor =
                        VulkanConversions.ToVkBlendFactor(blend.Alpha.DstFactor);
                    blendAttachments[i].alphaBlendOp =
                        VulkanConversions.ToVkBlendOp(blend.Alpha.Operation);
                }

                colorFormats[i] = VulkanConversions.ToVkFormat(targets[i].Format);
            }

            VkPipeline pipeline;
            VkResult created;

            fixed (VkPipelineColorBlendAttachmentState* blendPtr = blendAttachments)
            fixed (VkFormat* formatPtr = colorFormats)
            {
                VkPipelineViewportStateCreateInfo viewportState =
                    new VkPipelineViewportStateCreateInfo();
                viewportState.viewportCount = 1;
                viewportState.scissorCount = 1;

                VkPipelineRasterizationStateCreateInfo rasterization =
                    new VkPipelineRasterizationStateCreateInfo();
                rasterization.depthClampEnable = !desc.Primitive.DepthClipEnabled;
                rasterization.polygonMode =
                    VulkanConversions.ToVkPolygonMode(desc.Primitive.FillMode);
                rasterization.cullMode =
                    VulkanConversions.ToVkCullMode(desc.Primitive.CullMode);
                rasterization.frontFace =
                    VulkanConversions.ToVkFrontFace(desc.Primitive.FrontFace);
                rasterization.lineWidth = 1.0f;

                uint sampleMask = desc.Multisample.Mask;
                VkPipelineMultisampleStateCreateInfo multisample =
                    new VkPipelineMultisampleStateCreateInfo();
                multisample.rasterizationSamples =
                    VulkanConversions.ToVkSampleCount(desc.Multisample.Count);
                multisample.alphaToCoverageEnable = desc.Multisample.AlphaToCoverageEnabled;
                multisample.pSampleMask = &sampleMask;

                VkPipelineColorBlendStateCreateInfo colorBlend =
                    new VkPipelineColorBlendStateCreateInfo();
                colorBlend.attachmentCount = (uint)targetCount;
                colorBlend.pAttachments = blendPtr;

                VkPipelineDepthStencilStateCreateInfo depthStencil =
                    new VkPipelineDepthStencilStateCreateInfo();
                if (desc.DepthStencil.HasValue)
                {
                    DepthStencilState source = desc.DepthStencil.Value;
                    depthStencil.depthTestEnable = source.DepthTestEnabled;
                    depthStencil.depthWriteEnable = source.DepthWriteEnabled;
                    depthStencil.depthCompareOp =
                        VulkanConversions.ToVkCompareOp(source.DepthCompare);
                    depthStencil.stencilTestEnable = source.StencilEnabled;
                }

                VkDynamicState* dynamicStates = stackalloc VkDynamicState[4]
                {
                    VkDynamicState.VK_DYNAMIC_STATE_VIEWPORT,
                    VkDynamicState.VK_DYNAMIC_STATE_SCISSOR,
                    VkDynamicState.VK_DYNAMIC_STATE_BLEND_CONSTANTS,
                    VkDynamicState.VK_DYNAMIC_STATE_STENCIL_REFERENCE,
                };

                VkPipelineDynamicStateCreateInfo dynamicState =
                    new VkPipelineDynamicStateCreateInfo();
                dynamicState.dynamicStateCount = 4;
                dynamicState.pDynamicStates = dynamicStates;

                VkPipelineRenderingCreateInfo renderingInfo =
                    new VkPipelineRenderingCreateInfo();
                renderingInfo.colorAttachmentCount = (uint)targetCount;
                renderingInfo.pColorAttachmentFormats = formatPtr;
                if (desc.DepthStencil.HasValue)
                {
                    TextureFormat format = desc.DepthStencil.Value.Format;
                    VkFormat vkFormat = VulkanConversions.ToVkFormat(format);
                    if (TextureFormats.HasDepth(format))
                    {
                        renderingInfo.depthAttachmentFormat = vkFormat;
                    }

                    if (TextureFormats.HasStencil(format))
                    {
                        renderingInfo.stencilAttachmentFormat = vkFormat;
                    }
                }

                VkGraphicsPipelineCreateInfo createInfo = new VkGraphicsPipelineCreateInfo();
                createInfo.pNext = &renderingInfo;
                createInfo.stageCount = (uint)stageCount;
                createInfo.pStages = stages;

                // Both NULL, which is what makes this a mesh pipeline: there is no vertex
                // stream to describe and nothing to assemble.
                createInfo.pVertexInputState = null;
                createInfo.pInputAssemblyState = null;
                createInfo.pViewportState = &viewportState;
                createInfo.pRasterizationState = &rasterization;
                createInfo.pMultisampleState = &multisample;
                createInfo.pDepthStencilState =
                    desc.DepthStencil.HasValue ? &depthStencil : null;
                createInfo.pColorBlendState = &colorBlend;
                createInfo.pDynamicState = &dynamicState;
                createInfo.layout = m_layout.Handle;

                VkPipelineCache cache = VkPipelineCache.Null;
                VulkanPipelineCache? pipelineCache =
                    VulkanTables.LookUp(Tables, desc.Cache);
                if (pipelineCache != null)
                {
                    cache = pipelineCache.Handle;
                }

                created = VulkanNative.vkCreateGraphicsPipelines(device, cache, 1,
                    &createInfo, null, &pipeline);
            }

            if (created != VkResult.VK_SUCCESS)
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

    public void Cleanup(VkDevice device)
    {
        if (m_pipeline != VkPipeline.Null)
        {
            VulkanNative.vkDestroyPipeline(device, m_pipeline, null);
            m_pipeline = VkPipeline.Null;
        }
    }
}
