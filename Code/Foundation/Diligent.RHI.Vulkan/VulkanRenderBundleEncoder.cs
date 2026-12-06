using System;
using Diligent.Core;
using Evergine.Bindings.Vulkan;

namespace Diligent.RHI.Vulkan;

/// Records draws into a SECONDARY command buffer.
///
/// A bundle carries no pass level state and a Vulkan secondary does not inherit dynamic
/// state, so the viewport and scissor are recorded UP FRONT from the descriptor rather
/// than taken from the pass that later executes it.
public sealed unsafe class VulkanRenderBundleEncoder : IRenderBundleEncoder
{
    /// An end that failed is logged once for every bundle (ReportVkFailure).
    private static bool s_endFailureReported;

    /// The device's tables, BORROWED: a handle is looked up as it is recorded.
    public VulkanTables? Tables;

    /// What this recording has recorded, which the bundle counts each time it runs.
    private RecordedCounts m_recorded;

    private VkCommandBuffer m_commandBuffer;
    private VulkanRenderPipeline? m_pipeline;
    private VulkanRenderBundle? m_bundle;
    private bool m_finished;

    public VulkanRenderBundle? ProducedBundle => m_bundle;

    /// `inheritedStatistics` are the pipeline statistics a query active around the bundle
    /// counts, which Vulkan requires the bundle to inherit.
    public Result Initialize(VkDevice device, VkCommandBuffer commandBuffer,
        RenderBundleDesc desc, VkQueryPipelineStatisticFlags inheritedStatistics)
    {
        m_commandBuffer = commandBuffer;

        // The attachment signature this bundle may be replayed into. Under dynamic
        // rendering a secondary inherits nothing, so it states the formats itself and the
        // driver checks them against the pass at execute time.
        uint colorCount = uint.Min(desc.ColorFormatCount, RhiLimits.MaxColorAttachments);
        VkFormat* colorFormats = stackalloc VkFormat[RhiLimits.MaxColorAttachments];
        for (uint i = 0; i < colorCount; i++)
        {
            colorFormats[(int)i] = VulkanConversions.ToVkFormat(desc.ColorFormats[(int)i]);
        }

        bool hasDepth = desc.DepthStencilFormat != TextureFormat.Undefined;

        VkCommandBufferInheritanceRenderingInfo inheritRendering =
            new VkCommandBufferInheritanceRenderingInfo();
        inheritRendering.colorAttachmentCount = colorCount;
        inheritRendering.pColorAttachmentFormats = colorFormats;
        inheritRendering.depthAttachmentFormat = hasDepth
            ? VulkanConversions.ToVkFormat(desc.DepthStencilFormat)
            : VkFormat.VK_FORMAT_UNDEFINED;
        inheritRendering.stencilAttachmentFormat =
            (hasDepth && TextureFormats.HasStencil(desc.DepthStencilFormat))
                ? VulkanConversions.ToVkFormat(desc.DepthStencilFormat)
                : VkFormat.VK_FORMAT_UNDEFINED;
        inheritRendering.rasterizationSamples = VulkanConversions.ToVkSampleCount(
            (desc.SampleCount > 0) ? desc.SampleCount : 1);

        VkCommandBufferInheritanceInfo inheritance = new VkCommandBufferInheritanceInfo();
        inheritance.pNext = &inheritRendering;

        // A statistics query may be active around it.
        inheritance.pipelineStatistics = inheritedStatistics;

        VkCommandBufferBeginInfo beginInfo = new VkCommandBufferBeginInfo();
        beginInfo.flags =
            VkCommandBufferUsageFlags.VK_COMMAND_BUFFER_USAGE_RENDER_PASS_CONTINUE_BIT
            | VkCommandBufferUsageFlags.VK_COMMAND_BUFFER_USAGE_ONE_TIME_SUBMIT_BIT;
        beginInfo.pInheritanceInfo = &inheritance;

        if (VulkanNative.vkBeginCommandBuffer(m_commandBuffer, &beginInfo)
            != VkResult.VK_SUCCESS)
        {
            return ErrorCode.Unknown;
        }

        // The bundle's own viewport and scissor, which may be a sub rectangle of the target
        // rather than the whole of it, as split screen wants. Y IS FLIPPED the same way the
        // pass encoder flips it, so a bundle and an inline draw agree on which way is up.
        if ((desc.Width > 0) && (desc.Height > 0))
        {
            VkViewport viewport = new VkViewport();
            viewport.x = desc.ViewportX;
            viewport.y = desc.ViewportY + (float)desc.Height;
            viewport.width = desc.Width;
            viewport.height = -(float)desc.Height;
            viewport.minDepth = 0.0f;
            viewport.maxDepth = 1.0f;
            VulkanNative.vkCmdSetViewport(m_commandBuffer, 0, 1, &viewport);

            VkRect2D scissor = new VkRect2D();
            scissor.offset = new VkOffset2D { x = desc.ViewportX, y = desc.ViewportY };
            scissor.extent = new VkExtent2D { width = desc.Width, height = desc.Height };
            VulkanNative.vkCmdSetScissor(m_commandBuffer, 0, 1, &scissor);
        }

        return Result.Ok;
    }

    public void SetPipeline(RenderPipelineHandle pipeline)
    {
        m_recorded.PipelineBinds++;
        m_pipeline = VulkanTables.LookUp(Tables, pipeline);
        if (m_pipeline != null)
        {
            VulkanNative.vkCmdBindPipeline(m_commandBuffer,
                VkPipelineBindPoint.VK_PIPELINE_BIND_POINT_GRAPHICS, m_pipeline.Handle);
        }
    }

    /// The layout comes from the BOUND PIPELINE, so binding a group before a pipeline does
    /// nothing rather than binding against the wrong layout.
    public void SetBindGroup(uint index, BindGroupHandle group,
        ReadOnlySpan<uint> dynamicOffsets = default)
    {
        m_recorded.BindGroupBinds++;
        VulkanBindGroup? bindGroup = VulkanTables.LookUp(Tables, group);
        if ((bindGroup == null) || (m_pipeline == null))
        {
            return;
        }

        if (m_pipeline.Layout is not VulkanPipelineLayout layout)
        {
            return;
        }

        VkDescriptorSet set = bindGroup.Handle;
        fixed (uint* offsets = dynamicOffsets)
        {
            VulkanNative.vkCmdBindDescriptorSets(m_commandBuffer,
                VkPipelineBindPoint.VK_PIPELINE_BIND_POINT_GRAPHICS, layout.Handle, index, 1,
                &set, (uint)dynamicOffsets.Length,
                dynamicOffsets.IsEmpty ? null : offsets);
        }
    }

    public void SetPushConstants(ShaderStage stages, uint offset, uint size, void* data)
    {
        if (m_pipeline == null)
        {
            return;
        }

        if (m_pipeline.Layout is not VulkanPipelineLayout layout)
        {
            return;
        }

        VulkanNative.vkCmdPushConstants(m_commandBuffer, layout.Handle,
            VulkanConversions.ToVkShaderStageFlags(stages), offset, size, data);
    }

    public void SetVertexBuffer(uint slot, BufferHandle buffer, ulong offset = 0)
    {
        VulkanBuffer? vulkanBuffer = VulkanTables.LookUp(Tables, buffer);
        if (vulkanBuffer == null)
        {
            return;
        }

        VkBuffer handle = vulkanBuffer.Handle;
        ulong bufferOffset = offset;
        VulkanNative.vkCmdBindVertexBuffers(m_commandBuffer, slot, 1, &handle,
            &bufferOffset);
    }

    public void SetIndexBuffer(BufferHandle buffer, IndexFormat format, ulong offset = 0)
    {
        VulkanBuffer? vulkanBuffer = VulkanTables.LookUp(Tables, buffer);
        if (vulkanBuffer == null)
        {
            return;
        }

        VulkanNative.vkCmdBindIndexBuffer(m_commandBuffer, vulkanBuffer.Handle, offset,
            VulkanConversions.ToVkIndexType(format));
    }

    public void Draw(uint vertexCount, uint instanceCount = 1, uint firstVertex = 0,
        uint firstInstance = 0)
    {
        m_recorded.Draws++;
        VulkanNative.vkCmdDraw(m_commandBuffer, vertexCount, instanceCount, firstVertex,
            firstInstance);
    }

    public void DrawIndexed(uint indexCount, uint instanceCount = 1, uint firstIndex = 0,
        int baseVertex = 0, uint firstInstance = 0)
    {
        m_recorded.Draws++;
        VulkanNative.vkCmdDrawIndexed(m_commandBuffer, indexCount, instanceCount, firstIndex,
            baseVertex, firstInstance);
    }

    /// A stride of zero means tightly packed, which for an indirect draw command is twenty
    /// bytes, or sixteen for the non indexed form.
    public void DrawIndirect(BufferHandle buffer, ulong offset, uint drawCount = 1,
        uint stride = 0)
    {
        m_recorded.Draws += drawCount;
        VulkanBuffer? vulkanBuffer = VulkanTables.LookUp(Tables, buffer);
        if (vulkanBuffer == null)
        {
            return;
        }

        VulkanNative.vkCmdDrawIndirect(m_commandBuffer, vulkanBuffer.Handle, offset,
            drawCount, (stride > 0) ? stride : 16);
    }

    public void DrawIndexedIndirect(BufferHandle buffer, ulong offset, uint drawCount = 1,
        uint stride = 0)
    {
        m_recorded.Draws += drawCount;
        VulkanBuffer? vulkanBuffer = VulkanTables.LookUp(Tables, buffer);
        if (vulkanBuffer == null)
        {
            return;
        }

        VulkanNative.vkCmdDrawIndexedIndirect(m_commandBuffer, vulkanBuffer.Handle, offset,
            drawCount, (stride > 0) ? stride : 20);
    }

    /// Ends recording. Finishing twice returns the SAME bundle rather than ending an
    /// already ended buffer, which the driver would reject.
    public IRenderBundle Finish()
    {
        if (m_finished)
        {
            return m_bundle!;
        }

        m_finished = true;

        // A bundle whose recording failed is not executable; running it is the next failure,
        // so this one is logged where it happens.
        VkResult ended = VulkanNative.vkEndCommandBuffer(m_commandBuffer);
        if (ended != VkResult.VK_SUCCESS)
        {
            VulkanConversions.ReportVkFailure(ref s_endFailureReported,
                "vkEndCommandBuffer (bundle)", ended);
        }

        m_bundle = new VulkanRenderBundle(m_commandBuffer);
        m_bundle.Counts = m_recorded;
        return m_bundle;
    }
}
