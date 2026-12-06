using System;
using Diligent.Core;
using Evergine.Bindings.Vulkan;

namespace Diligent.RHI.Vulkan;

/// Records dispatches. A compute pass is not a Vulkan object: it is a span of the command
/// buffer, so beginning and ending it only tracks what is bound.
public sealed unsafe class VulkanComputePassEncoder : IComputePassEncoder
{
    /// The device's tables, BORROWED: a handle is looked up as it is recorded.
    public VulkanTables? Tables;

    /// The device's counts, BORROWED, set by the command encoder; null counts nothing.
    public DeviceCounterBlock? Counters;

    private VkCommandBuffer m_commandBuffer;
    private VulkanComputePipeline? m_pipeline;

    public VulkanComputePassEncoder(VkCommandBuffer commandBuffer) =>
        m_commandBuffer = commandBuffer;

    /// Reused across passes on the same encoder, so each begin starts with nothing bound.
    public void Begin(VkCommandBuffer commandBuffer)
    {
        m_commandBuffer = commandBuffer;
        m_pipeline = null;
    }

    public void SetPipeline(ComputePipelineHandle pipeline)
    {
        Counters?.PipelineBinds();
        m_pipeline = VulkanTables.LookUp(Tables, pipeline);
        if (m_pipeline != null)
        {
            VulkanNative.vkCmdBindPipeline(m_commandBuffer,
                VkPipelineBindPoint.VK_PIPELINE_BIND_POINT_COMPUTE, m_pipeline.Handle);
        }
    }

    public void SetBindGroup(uint index, BindGroupHandle group,
        ReadOnlySpan<uint> dynamicOffsets = default)
    {
        Counters?.BindGroupBinds();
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
                VkPipelineBindPoint.VK_PIPELINE_BIND_POINT_COMPUTE, layout.Handle, index, 1,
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

    /// A grid of WORKGROUPS, not of threads: the total is this times the workgroup size the
    /// shader declared.
    public void Dispatch(uint x, uint y = 1, uint z = 1)
    {
        Counters?.Dispatches();
        VulkanNative.vkCmdDispatch(m_commandBuffer, x, y, z);
    }

    public void DispatchIndirect(BufferHandle buffer, ulong offset)
    {
        Counters?.Dispatches();
        VulkanBuffer? vulkanBuffer = VulkanTables.LookUp(Tables, buffer);
        if (vulkanBuffer == null)
        {
            return;
        }

        VulkanNative.vkCmdDispatchIndirect(m_commandBuffer, vulkanBuffer.Handle, offset);
    }

    /// Orders one dispatch's writes before the next dispatch's reads.
    ///
    /// A memory barrier naming no resource, because the dependency is between the two
    /// dispatches rather than attached to any one buffer.
    public void ComputeBarrier()
    {
        VkMemoryBarrier2 barrier = new VkMemoryBarrier2();
        barrier.srcStageMask =
            (ulong)VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_COMPUTE_SHADER_BIT;
        barrier.srcAccessMask = (ulong)VkAccessFlags2.VK_ACCESS_2_SHADER_WRITE_BIT;
        barrier.dstStageMask =
            (ulong)VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_COMPUTE_SHADER_BIT;

        // Both, because the next dispatch may read what the last wrote and write it again.
        barrier.dstAccessMask = (ulong)(VkAccessFlags2.VK_ACCESS_2_SHADER_READ_BIT
            | VkAccessFlags2.VK_ACCESS_2_SHADER_WRITE_BIT);

        VkDependencyInfo dependency = new VkDependencyInfo();
        dependency.memoryBarrierCount = 1;
        dependency.pMemoryBarriers = &barrier;

        VulkanNative.vkCmdPipelineBarrier2(m_commandBuffer, &dependency);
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

    public void End() => m_pipeline = null;
}
