using System;
using System.Collections.Generic;
using Diligent.Core;
using Evergine.Bindings.Vulkan;

namespace Diligent.RHI.Vulkan;

/// A compiled graphics pipeline.
///
/// Built for DYNAMIC RENDERING rather than a render pass object: the attachment formats
/// are declared here and a pass is begun against matching views, with no framebuffer or
/// VkRenderPass in between.
public sealed unsafe class VulkanRenderPipeline : IRenderPipeline
{
    /// The device's tables, BORROWED: the handles a descriptor names are looked up here.
    public VulkanTables? Tables;

    private VkPipeline m_pipeline;
    private VulkanPipelineLayout? m_layout;

    public IPipelineLayout Layout => m_layout!;

    public VkPipeline Handle => m_pipeline;

    public Result Initialize(VkDevice device, RenderPipelineDesc desc)
    {
        m_layout = VulkanTables.LookUp(Tables, desc.Layout);
        if (m_layout == null)
        {
            return ErrorCode.Unknown;
        }

        VulkanShaderModule? vertexModule =
            VulkanTables.LookUp(Tables, desc.Vertex.Shader.Module);
        if (vertexModule == null)
        {
            return ErrorCode.Unknown;
        }

        string? resolvedVertex =
            desc.Vertex.Shader.ResolvedEntryPoint(vertexModule.EntryPoint);
        if (string.IsNullOrEmpty(resolvedVertex))
        {
            return ErrorCode.Unknown; // no entry point named by the stage or its module
        }

        // The entry point names must OUTLIVE the create call, since the structures only
        // hold pointers into them.
        using VulkanStrings.Utf8 vertexEntry = new VulkanStrings.Utf8(resolvedVertex);

        VkPipelineShaderStageCreateInfo* stages =
            stackalloc VkPipelineShaderStageCreateInfo[2];
        int stageCount = 0;

        VkPipelineShaderStageCreateInfo vertexStage = new VkPipelineShaderStageCreateInfo();
        vertexStage.stage = VkShaderStageFlags.VK_SHADER_STAGE_VERTEX_BIT;
        vertexStage.module = vertexModule.Handle;
        vertexStage.pName = vertexEntry.Pointer;
        stages[stageCount] = vertexStage;
        stageCount++;

        // Declared out here so the name outlives the create call even though it is only
        // filled in inside the branch, as the Beef's `scope String()` did.
        using VulkanStrings.Utf8? fragmentEntry = FragmentEntryPoint(desc, out Result failed);
        if (failed.IsError)
        {
            return failed;
        }

        if (fragmentEntry != null)
        {
            VulkanShaderModule fragmentModule =
                VulkanTables.LookUp(Tables, desc.Fragment!.Value.Shader.Module)!;
            VkPipelineShaderStageCreateInfo fragmentStage =
                new VkPipelineShaderStageCreateInfo();
            fragmentStage.stage = VkShaderStageFlags.VK_SHADER_STAGE_FRAGMENT_BIT;
            fragmentStage.module = fragmentModule.Handle;
            fragmentStage.pName = fragmentEntry.Pointer;
            stages[stageCount] = fragmentStage;
            stageCount++;
        }

        // ---- vertex input ----
        //
        // The buffer's INDEX is its binding number, so the order of the layouts here is the
        // order a caller binds vertex buffers in.
        ReadOnlySpan<VertexBufferLayout> buffers = desc.Vertex.Buffers.Span;
        List<VkVertexInputBindingDescription> bindings = [];
        List<VkVertexInputAttributeDescription> attributes = [];

        for (int i = 0; i < buffers.Length; i++)
        {
            VertexBufferLayout buffer = buffers[i];

            VkVertexInputBindingDescription binding = default;
            binding.binding = (uint)i;
            binding.stride = buffer.Stride;
            binding.inputRate = (buffer.StepMode == VertexStepMode.Instance)
                ? VkVertexInputRate.VK_VERTEX_INPUT_RATE_INSTANCE
                : VkVertexInputRate.VK_VERTEX_INPUT_RATE_VERTEX;
            bindings.Add(binding);

            ReadOnlySpan<VertexAttribute> sources = buffer.Attributes.Span;
            for (int j = 0; j < sources.Length; j++)
            {
                VertexAttribute source = sources[j];
                VkVertexInputAttributeDescription attribute = default;
                attribute.location = source.ShaderLocation;
                attribute.binding = (uint)i;
                attribute.format = VulkanConversions.ToVkVertexFormat(source.Format);
                attribute.offset = source.Offset;
                attributes.Add(attribute);
            }
        }

        ReadOnlySpan<ColorTargetState> targets = desc.Fragment.HasValue
            ? desc.Fragment.Value.Targets.Span
            : [];
        int targetCount = targets.Length;

        // Everything the create info points at is pinned together, for the one call. The
        // Beef's `scope` arrays and List storage were already at fixed addresses; a managed
        // array is not, so each block the driver reads is fixed here rather than hoped about.
        VkPipelineColorBlendAttachmentState[] blendAttachments =
            new VkPipelineColorBlendAttachmentState[(targetCount == 0) ? 1 : targetCount];
        VkFormat[] colorFormats = new VkFormat[(targetCount == 0) ? 1 : targetCount];

        for (int i = 0; i < targetCount; i++)
        {
            blendAttachments[i] = default;
            blendAttachments[i].colorWriteMask =
                VulkanConversions.ToVkColorWriteMask(targets[i].WriteMask);

            // No blend state means the hardware skips the read entirely, which is not the
            // same as a blend that happens to pass through.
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

        fixed (VkVertexInputBindingDescription* bindingPtr = bindings.ToArray())
        fixed (VkVertexInputAttributeDescription* attributePtr = attributes.ToArray())
        fixed (VkPipelineColorBlendAttachmentState* blendPtr = blendAttachments)
        fixed (VkFormat* formatPtr = colorFormats)
        {
            VkPipelineVertexInputStateCreateInfo vertexInput =
                new VkPipelineVertexInputStateCreateInfo();
            vertexInput.vertexBindingDescriptionCount = (uint)bindings.Count;
            vertexInput.pVertexBindingDescriptions = bindingPtr;
            vertexInput.vertexAttributeDescriptionCount = (uint)attributes.Count;
            vertexInput.pVertexAttributeDescriptions = attributePtr;

            VkPipelineInputAssemblyStateCreateInfo inputAssembly =
                new VkPipelineInputAssemblyStateCreateInfo();
            inputAssembly.topology =
                VulkanConversions.ToVkTopology(desc.Primitive.Topology);

            // Counts only: the viewport and scissor are dynamic, so their values come from
            // the pass rather than being baked in.
            VkPipelineViewportStateCreateInfo viewportState =
                new VkPipelineViewportStateCreateInfo();
            viewportState.viewportCount = 1;
            viewportState.scissorCount = 1;

            VkPipelineRasterizationStateCreateInfo rasterization =
                new VkPipelineRasterizationStateCreateInfo();

            // The two are INVERSES: clipping enabled means clamping disabled.
            rasterization.depthClampEnable = !desc.Primitive.DepthClipEnabled;
            rasterization.polygonMode =
                VulkanConversions.ToVkPolygonMode(desc.Primitive.FillMode);
            rasterization.cullMode = VulkanConversions.ToVkCullMode(desc.Primitive.CullMode);
            rasterization.frontFace =
                VulkanConversions.ToVkFrontFace(desc.Primitive.FrontFace);
            rasterization.lineWidth = 1.0f;

            if (desc.DepthStencil.HasValue)
            {
                DepthStencilState depth = desc.DepthStencil.Value;

                // Enabled by either bias being non zero, so a caller sets the numbers and not
                // a flag that could disagree with them.
                rasterization.depthBiasEnable = (depth.DepthBias != 0)
                    || (depth.DepthBiasSlopeScale != 0);
                rasterization.depthBiasConstantFactor = depth.DepthBias;
                rasterization.depthBiasSlopeFactor = depth.DepthBiasSlopeScale;
                rasterization.depthBiasClamp = depth.DepthBiasClamp;
            }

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

            // ---- depth and stencil ----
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

                // The read and write masks are shared by both faces: the RHI keeps one pair
                // rather than one per face, which is what almost every use wants.
                depthStencil.front = new VkStencilOpState
                {
                    failOp = VulkanConversions.ToVkStencilOp(source.StencilFront.FailOp),
                    passOp = VulkanConversions.ToVkStencilOp(source.StencilFront.PassOp),
                    depthFailOp =
                        VulkanConversions.ToVkStencilOp(source.StencilFront.DepthFailOp),
                    compareOp =
                        VulkanConversions.ToVkCompareOp(source.StencilFront.Compare),
                    compareMask = source.StencilReadMask,
                    writeMask = source.StencilWriteMask,
                };
                depthStencil.back = new VkStencilOpState
                {
                    failOp = VulkanConversions.ToVkStencilOp(source.StencilBack.FailOp),
                    passOp = VulkanConversions.ToVkStencilOp(source.StencilBack.PassOp),
                    depthFailOp =
                        VulkanConversions.ToVkStencilOp(source.StencilBack.DepthFailOp),
                    compareOp = VulkanConversions.ToVkCompareOp(source.StencilBack.Compare),
                    compareMask = source.StencilReadMask,
                    writeMask = source.StencilWriteMask,
                };
            }

            // The four states the RHI lets a pass change. Baking these would mean recompiling
            // a pipeline for every viewport.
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

            // ---- dynamic rendering ----
            //
            // The attachment FORMATS are declared on the pipeline instead of a render pass
            // object, and a pass is begun directly against views that match.
            VkPipelineRenderingCreateInfo renderingInfo =
                new VkPipelineRenderingCreateInfo();
            renderingInfo.colorAttachmentCount = (uint)targetCount;
            renderingInfo.pColorAttachmentFormats = formatPtr;

            if (desc.DepthStencil.HasValue)
            {
                TextureFormat format = desc.DepthStencil.Value.Format;
                VkFormat vkFormat = VulkanConversions.ToVkFormat(format);

                // Set per ASPECT: a depth only format leaves the stencil slot undefined, and
                // naming it there would not match the attachment.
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
            createInfo.pVertexInputState = &vertexInput;
            createInfo.pInputAssemblyState = &inputAssembly;
            createInfo.pViewportState = &viewportState;
            createInfo.pRasterizationState = &rasterization;
            createInfo.pMultisampleState = &multisample;
            createInfo.pDepthStencilState =
                desc.DepthStencil.HasValue ? &depthStencil : null;
            createInfo.pColorBlendState = &colorBlend;
            createInfo.pDynamicState = &dynamicState;
            createInfo.layout = m_layout.Handle;

            VkPipelineCache cache = VkPipelineCache.Null;
            VulkanPipelineCache? pipelineCache = VulkanTables.LookUp(Tables, desc.Cache);
            if (pipelineCache != null)
            {
                cache = pipelineCache.Handle;
            }

            created = VulkanNative.vkCreateGraphicsPipelines(device, cache, 1, &createInfo,
                null, &pipeline);
        }

        if (created != VkResult.VK_SUCCESS)
        {
            return ErrorCode.Unknown;
        }

        m_pipeline = pipeline;
        return Result.Ok;
    }

    /// The fragment stage's entry point, or null when the pipeline has no fragment stage.
    ///
    /// `failed` is set when there IS a fragment stage whose entry point no one named, which the
    /// Beef refused in the middle of building the stage list.
    private VulkanStrings.Utf8? FragmentEntryPoint(RenderPipelineDesc desc, out Result failed)
    {
        failed = Result.Ok;

        if (!desc.Fragment.HasValue)
        {
            return null;
        }

        FragmentState fragment = desc.Fragment.Value;
        VulkanShaderModule? fragmentModule =
            VulkanTables.LookUp(Tables, fragment.Shader.Module);
        if (fragmentModule == null)
        {
            // A fragment state naming a module this device does not have is skipped, not
            // refused: the Beef's `if (let ...)` fell straight through, leaving a depth only
            // pipeline, and its own case checks exactly that.
            return null;
        }

        string? resolved = fragment.Shader.ResolvedEntryPoint(fragmentModule.EntryPoint);
        if (string.IsNullOrEmpty(resolved))
        {
            failed = ErrorCode.Unknown;
            return null;
        }

        return new VulkanStrings.Utf8(resolved);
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
