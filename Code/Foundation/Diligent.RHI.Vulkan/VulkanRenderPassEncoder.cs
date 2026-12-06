using System;
using Diligent.Core;
using Evergine.Bindings.Vulkan;

namespace Diligent.RHI.Vulkan;

/// Records draws inside a render pass, and the mesh shader stage where the device has it.
public sealed unsafe class VulkanRenderPassEncoder : IRenderPassEncoder, IMeshShaderPassExt
{
    /// The device's tables, BORROWED: a handle is looked up as it is recorded.
    public VulkanTables? Tables;

    /// The device's counts, BORROWED, set by the command encoder; null counts nothing.
    public DeviceCounterBlock? Counters;

    private VkCommandBuffer m_commandBuffer;
    private readonly VkDevice m_device;
    private VulkanRenderPipeline? m_pipeline;
    private VulkanMeshPipeline? m_meshPipeline;

    public VulkanRenderPassEncoder(VkCommandBuffer commandBuffer, VkDevice device)
    {
        m_commandBuffer = commandBuffer;
        m_device = device;
    }

    public void Begin(VkCommandBuffer commandBuffer)
    {
        m_commandBuffer = commandBuffer;
        m_pipeline = null;
        m_meshPipeline = null;
    }

    /// Whichever kind of pipeline is bound. Both draw through the same layout, so the
    /// binding calls do not care which one it is.
    private VulkanPipelineLayout? CurrentLayout()
    {
        if (m_pipeline != null)
        {
            return m_pipeline.Layout as VulkanPipelineLayout;
        }

        if (m_meshPipeline != null)
        {
            return m_meshPipeline.Layout as VulkanPipelineLayout;
        }

        return null;
    }

    public void SetPipeline(RenderPipelineHandle pipeline)
    {
        Counters?.PipelineBinds();
        m_pipeline = VulkanTables.LookUp(Tables, pipeline);
        m_meshPipeline = null;
        if (m_pipeline != null)
        {
            VulkanNative.vkCmdBindPipeline(m_commandBuffer,
                VkPipelineBindPoint.VK_PIPELINE_BIND_POINT_GRAPHICS, m_pipeline.Handle);
        }
    }

    public void SetBindGroup(uint index, BindGroupHandle group,
        ReadOnlySpan<uint> dynamicOffsets = default)
    {
        Counters?.BindGroupBinds();
        VulkanBindGroup? bindGroup = VulkanTables.LookUp(Tables, group);
        VulkanPipelineLayout? layout = CurrentLayout();
        if ((bindGroup == null) || (layout == null))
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
        VulkanPipelineLayout? layout = CurrentLayout();
        if (layout == null)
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

    /// Y IS FLIPPED, through a negative height and an origin moved to the bottom.
    ///
    /// That puts Vulkan's clip space the same way up as DX12's, so one set of shaders and
    /// one projection matrix serve both. It also inverts the apparent triangle winding,
    /// which is why the front face is what it is rather than the reverse.
    public void SetViewport(float x, float y, float width, float height,
        float minDepth = 0.0f, float maxDepth = 1.0f)
    {
        VkViewport viewport = new VkViewport();
        viewport.x = x;
        viewport.y = y + height;
        viewport.width = width;
        viewport.height = -height;
        viewport.minDepth = minDepth;
        viewport.maxDepth = maxDepth;
        VulkanNative.vkCmdSetViewport(m_commandBuffer, 0, 1, &viewport);
    }

    public void SetScissor(int x, int y, uint width, uint height)
    {
        VkRect2D scissor = new VkRect2D();
        scissor.offset = new VkOffset2D { x = x, y = y };
        scissor.extent = new VkExtent2D { width = width, height = height };
        VulkanNative.vkCmdSetScissor(m_commandBuffer, 0, 1, &scissor);
    }

    public void SetBlendConstant(float r, float g, float b, float a)
    {
        float* constants = stackalloc float[4] { r, g, b, a };
        VulkanNative.vkCmdSetBlendConstants(m_commandBuffer, constants);
    }

    /// Set for BOTH faces: the RHI keeps one reference rather than one per facing, which is
    /// what almost every use wants.
    public void SetStencilReference(uint reference) =>
        VulkanNative.vkCmdSetStencilReference(m_commandBuffer,
            VkStencilFaceFlags.VK_STENCIL_FACE_FRONT_AND_BACK, reference);

    public void Draw(uint vertexCount, uint instanceCount = 1, uint firstVertex = 0,
        uint firstInstance = 0)
    {
        Counters?.Draws();
        VulkanNative.vkCmdDraw(m_commandBuffer, vertexCount, instanceCount, firstVertex,
            firstInstance);
    }

    public void DrawIndexed(uint indexCount, uint instanceCount = 1, uint firstIndex = 0,
        int baseVertex = 0, uint firstInstance = 0)
    {
        Counters?.Draws();
        VulkanNative.vkCmdDrawIndexed(m_commandBuffer, indexCount, instanceCount, firstIndex,
            baseVertex, firstInstance);
    }

    public void DrawIndirect(BufferHandle buffer, ulong offset, uint drawCount = 1,
        uint stride = 0)
    {
        Counters?.Draws(drawCount);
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
        Counters?.Draws(drawCount);
        VulkanBuffer? vulkanBuffer = VulkanTables.LookUp(Tables, buffer);
        if (vulkanBuffer == null)
        {
            return;
        }

        VulkanNative.vkCmdDrawIndexedIndirect(m_commandBuffer, vulkanBuffer.Handle, offset,
            drawCount, (stride > 0) ? stride : 20);
    }

    /// Replays bundles into this pass. They are SECONDARY command buffers, so the pass must
    /// have been begun with the secondary contents flag or the driver rejects them.
    public void ExecuteBundles(ReadOnlySpan<IRenderBundle> bundles)
    {
        if (bundles.IsEmpty)
        {
            return;
        }

        VkCommandBuffer* secondaries = stackalloc VkCommandBuffer[bundles.Length];
        int count = 0;
        for (int i = 0; i < bundles.Length; i++)
        {
            if (bundles[i] is VulkanRenderBundle bundle)
            {
                secondaries[count] = bundle.Handle;
                count++;

                // A bundle's recorded work counts each time it runs.
                if (Counters != null)
                {
                    bundle.Counts.AddTo(Counters);
                }
            }
        }

        if (count == 0)
        {
            return;
        }

        VulkanNative.vkCmdExecuteCommands(m_commandBuffer, (uint)count, secondaries);
    }

    public void WriteTimestamp(QuerySetHandle querySet, uint index)
    {
        VulkanQuerySet? query = VulkanTables.LookUp(Tables, querySet);
        if (query == null)
        {
            return;
        }

        VulkanNative.vkCmdWriteTimestamp(m_commandBuffer,
            VkPipelineStageFlags.VK_PIPELINE_STAGE_BOTTOM_OF_PIPE_BIT, query.Handle, index);
    }

    public void BeginOcclusionQuery(QuerySetHandle querySet, uint index)
    {
        VulkanQuerySet? query = VulkanTables.LookUp(Tables, querySet);
        if (query == null)
        {
            return;
        }

        VulkanNative.vkCmdBeginQuery(m_commandBuffer, query.Handle, index, default);
    }

    public void EndOcclusionQuery(QuerySetHandle querySet, uint index)
    {
        VulkanQuerySet? query = VulkanTables.LookUp(Tables, querySet);
        if (query == null)
        {
            return;
        }

        VulkanNative.vkCmdEndQuery(m_commandBuffer, query.Handle, index);
    }

    public void End()
    {
        VulkanNative.vkCmdEndRendering(m_commandBuffer);
        m_pipeline = null;
        m_meshPipeline = null;
    }

    // ---- IMeshShaderPassExt ----

    public void SetMeshPipeline(MeshPipelineHandle pipeline)
    {
        Counters?.PipelineBinds();
        m_meshPipeline = VulkanTables.LookUp(Tables, pipeline);
        m_pipeline = null;
        if (m_meshPipeline != null)
        {
            VulkanNative.vkCmdBindPipeline(m_commandBuffer,
                VkPipelineBindPoint.VK_PIPELINE_BIND_POINT_GRAPHICS, m_meshPipeline.Handle);
        }
    }

    public void DrawMeshTasks(uint groupCountX, uint groupCountY = 1, uint groupCountZ = 1)
    {
        Counters?.Draws();
        VulkanNative.vkCmdDrawMeshTasksEXT(m_commandBuffer, groupCountX, groupCountY,
            groupCountZ);
    }

    public void DrawMeshTasksIndirect(BufferHandle buffer, ulong offset, uint drawCount = 1,
        uint stride = 0)
    {
        Counters?.Draws(drawCount);
        VulkanBuffer? vulkanBuffer = VulkanTables.LookUp(Tables, buffer);
        if (vulkanBuffer == null)
        {
            return;
        }

        VulkanNative.vkCmdDrawMeshTasksIndirectEXT(m_commandBuffer, vulkanBuffer.Handle,
            offset, drawCount, (stride > 0) ? stride : 12);
    }

    /// The draw COUNT itself comes from a buffer, so the GPU decides how many dispatches
    /// happen and the CPU never learns the number.
    public void DrawMeshTasksIndirectCount(BufferHandle buffer, ulong offset,
        BufferHandle countBuffer, ulong countOffset, uint maxDrawCount, uint stride)
    {
        Counters?.Draws(maxDrawCount); // the count is on the GPU: at most this many
        VulkanBuffer? vulkanBuffer = VulkanTables.LookUp(Tables, buffer);
        VulkanBuffer? vulkanCount = VulkanTables.LookUp(Tables, countBuffer);
        if ((vulkanBuffer == null) || (vulkanCount == null))
        {
            return;
        }

        VulkanNative.vkCmdDrawMeshTasksIndirectCountEXT(m_commandBuffer,
            vulkanBuffer.Handle, offset, vulkanCount.Handle, countOffset, maxDrawCount,
            (stride > 0) ? stride : 12);
    }
}
