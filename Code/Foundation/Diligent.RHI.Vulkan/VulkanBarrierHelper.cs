using Evergine.Bindings.Vulkan;

namespace Diligent.RHI.Vulkan;

/// Turning a resource state into the stage, access and image layout a Vulkan barrier needs.
public static class VulkanBarrierHelper
{
    /// Stages every queue family can execute.
    private const VkPipelineStageFlags2 AnyFamilyStages =
        VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_TOP_OF_PIPE_BIT
        | VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_BOTTOM_OF_PIPE_BIT
        | VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_ALL_COMMANDS_BIT
        | VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_HOST_BIT
        | VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_ALL_TRANSFER_BIT
        | VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_COPY_BIT
        | VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_CLEAR_BIT;

    /// Those, and what a compute family adds.
    private const VkPipelineStageFlags2 ComputeStages = AnyFamilyStages
        | VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_COMPUTE_SHADER_BIT
        | VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_DRAW_INDIRECT_BIT
        | VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_ACCELERATION_STRUCTURE_BUILD_BIT_KHR
        | VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_RAY_TRACING_SHADER_BIT_KHR
        | VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_BLIT_BIT
        | VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_RESOLVE_BIT;

    /// Accesses every queue family can make.
    private const VkAccessFlags2 AnyFamilyAccess =
        VkAccessFlags2.VK_ACCESS_2_TRANSFER_READ_BIT
        | VkAccessFlags2.VK_ACCESS_2_TRANSFER_WRITE_BIT
        | VkAccessFlags2.VK_ACCESS_2_HOST_READ_BIT
        | VkAccessFlags2.VK_ACCESS_2_HOST_WRITE_BIT
        | VkAccessFlags2.VK_ACCESS_2_MEMORY_READ_BIT
        | VkAccessFlags2.VK_ACCESS_2_MEMORY_WRITE_BIT;

    /// Those, and what a compute family adds.
    private const VkAccessFlags2 ComputeAccess = AnyFamilyAccess
        | VkAccessFlags2.VK_ACCESS_2_INDIRECT_COMMAND_READ_BIT
        | VkAccessFlags2.VK_ACCESS_2_UNIFORM_READ_BIT
        | VkAccessFlags2.VK_ACCESS_2_SHADER_READ_BIT
        | VkAccessFlags2.VK_ACCESS_2_SHADER_WRITE_BIT
        | VkAccessFlags2.VK_ACCESS_2_SHADER_SAMPLED_READ_BIT
        | VkAccessFlags2.VK_ACCESS_2_SHADER_STORAGE_READ_BIT
        | VkAccessFlags2.VK_ACCESS_2_SHADER_STORAGE_WRITE_BIT
        | VkAccessFlags2.VK_ACCESS_2_ACCELERATION_STRUCTURE_READ_BIT_KHR
        | VkAccessFlags2.VK_ACCESS_2_ACCELERATION_STRUCTURE_WRITE_BIT_KHR;

    /// Cuts a stage mask down to what `queue`'s family can actually execute.
    ///
    /// GetStageAccess names ALL_GRAPHICS | COMPUTE_SHADER for shader access because it does
    /// not know the queue. A barrier recorded on a compute only or transfer only family
    /// with a graphics stage in it is INVALID
    /// (VUID-vkCmdPipelineBarrier2-srcStageMask-03849 and its siblings). A graphics family
    /// executes everything, so it is left alone. A mask the cut would empty, a render
    /// target state on a compute queue, becomes ALL_COMMANDS: valid on every family and
    /// merely stronger than needed.
    public static VkPipelineStageFlags2 MaskStagesForQueue(VkPipelineStageFlags2 stages,
        QueueType queue)
    {
        if ((queue == QueueType.Graphics) || (stages == 0))
        {
            return stages;
        }

        VkPipelineStageFlags2 allowed =
            (queue == QueueType.Compute) ? ComputeStages : AnyFamilyStages;
        VkPipelineStageFlags2 masked = stages & allowed;
        return (masked != 0)
            ? masked
            : VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_ALL_COMMANDS_BIT;
    }

    /// Cuts an access mask down the same way, to what the retained stages can support.
    ///
    /// Cutting the stages alone is NOT enough: VERTEX_ATTRIBUTE_READ left in an access mask
    /// whose stages were reduced to ALL_COMMANDS on a compute family is still rejected,
    /// because ALL_COMMANDS expands per family and the compute expansion has no stage that
    /// supports it (VUID-VkBufferMemoryBarrier2-srcAccessMask-03902 and its siblings). An
    /// empty result is legal and means an execution dependency with no memory dependency.
    public static VkAccessFlags2 MaskAccessForQueue(VkAccessFlags2 access, QueueType queue)
    {
        if ((queue == QueueType.Graphics) || (access == 0))
        {
            return access;
        }

        return access & ((queue == QueueType.Compute) ? ComputeAccess : AnyFamilyAccess);
    }

    /// Both halves of a StageAccess cut to one queue family, which is how a caller should
    /// reach for this: masking one without the other produces a mask pair the layers reject.
    public static StageAccess MaskForQueue(StageAccess stageAccess, QueueType queue)
    {
        StageAccess result = default;
        result.StageMask = MaskStagesForQueue(stageAccess.StageMask, queue);
        result.AccessMask = MaskAccessForQueue(stageAccess.AccessMask, queue);
        return result;
    }

    /// The stages and accesses a state covers.
    ///
    /// A state is a FLAG SET, so several reads combine and the masks accumulate: that is
    /// what makes one barrier into a combined read state cheaper than several separate ones.
    public static StageAccess GetStageAccess(ResourceState state)
    {
        StageAccess result = default;

        if (state.HasFlag(ResourceState.VertexBuffer))
        {
            result.StageMask |= VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_VERTEX_INPUT_BIT;
            result.AccessMask |= VkAccessFlags2.VK_ACCESS_2_VERTEX_ATTRIBUTE_READ_BIT;
        }

        if (state.HasFlag(ResourceState.IndexBuffer))
        {
            result.StageMask |= VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_INDEX_INPUT_BIT;
            result.AccessMask |= VkAccessFlags2.VK_ACCESS_2_INDEX_READ_BIT;
        }

        if (state.HasFlag(ResourceState.UniformBuffer))
        {
            result.StageMask |= VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_ALL_GRAPHICS_BIT
                | VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_COMPUTE_SHADER_BIT;
            result.AccessMask |= VkAccessFlags2.VK_ACCESS_2_UNIFORM_READ_BIT;
        }

        if (state.HasFlag(ResourceState.ShaderRead))
        {
            result.StageMask |= VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_ALL_GRAPHICS_BIT
                | VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_COMPUTE_SHADER_BIT;
            result.AccessMask |= VkAccessFlags2.VK_ACCESS_2_SHADER_READ_BIT;
        }

        if (state.HasFlag(ResourceState.ShaderWrite))
        {
            result.StageMask |= VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_ALL_GRAPHICS_BIT
                | VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_COMPUTE_SHADER_BIT;
            result.AccessMask |= VkAccessFlags2.VK_ACCESS_2_SHADER_WRITE_BIT;
        }

        if (state.HasFlag(ResourceState.RenderTarget))
        {
            result.StageMask |=
                VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_COLOR_ATTACHMENT_OUTPUT_BIT;
            result.AccessMask |= VkAccessFlags2.VK_ACCESS_2_COLOR_ATTACHMENT_WRITE_BIT
                | VkAccessFlags2.VK_ACCESS_2_COLOR_ATTACHMENT_READ_BIT;
        }

        if (state.HasFlag(ResourceState.DepthStencilWrite))
        {
            // Both fragment test stages: depth is touched before and after the fragment
            // shader, and naming only one leaves the other unordered.
            result.StageMask |=
                VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_EARLY_FRAGMENT_TESTS_BIT
                | VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_LATE_FRAGMENT_TESTS_BIT;
            result.AccessMask |=
                VkAccessFlags2.VK_ACCESS_2_DEPTH_STENCIL_ATTACHMENT_WRITE_BIT
                | VkAccessFlags2.VK_ACCESS_2_DEPTH_STENCIL_ATTACHMENT_READ_BIT;
        }

        if (state.HasFlag(ResourceState.DepthStencilRead))
        {
            result.StageMask |=
                VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_EARLY_FRAGMENT_TESTS_BIT
                | VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_LATE_FRAGMENT_TESTS_BIT;
            result.AccessMask |=
                VkAccessFlags2.VK_ACCESS_2_DEPTH_STENCIL_ATTACHMENT_READ_BIT;
        }

        if (state.HasFlag(ResourceState.IndirectArgument))
        {
            result.StageMask |= VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_DRAW_INDIRECT_BIT;
            result.AccessMask |= VkAccessFlags2.VK_ACCESS_2_INDIRECT_COMMAND_READ_BIT;
        }

        if (state.HasFlag(ResourceState.CopySrc))
        {
            result.StageMask |= VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_ALL_TRANSFER_BIT;
            result.AccessMask |= VkAccessFlags2.VK_ACCESS_2_TRANSFER_READ_BIT;
        }

        if (state.HasFlag(ResourceState.CopyDst))
        {
            result.StageMask |= VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_ALL_TRANSFER_BIT;
            result.AccessMask |= VkAccessFlags2.VK_ACCESS_2_TRANSFER_WRITE_BIT;
        }

        if (state.HasFlag(ResourceState.Present))
        {
            // Bottom of pipe and NO access: the presentation engine's read is not one the
            // application's access masks can describe.
            result.StageMask |= VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_BOTTOM_OF_PIPE_BIT;
        }

        // The synchronization2 spellings, not the legacy ones. They are numerically
        // identical, but Flags2 is a type of its own in both languages and will not take the
        // legacy names.
        if (state.HasFlag(ResourceState.AccelStructRead))
        {
            result.StageMask |= VkPipelineStageFlags2
                .VK_PIPELINE_STAGE_2_ACCELERATION_STRUCTURE_BUILD_BIT_KHR
                | VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_RAY_TRACING_SHADER_BIT_KHR;
            result.AccessMask |=
                VkAccessFlags2.VK_ACCESS_2_ACCELERATION_STRUCTURE_READ_BIT_KHR;
        }

        if (state.HasFlag(ResourceState.AccelStructWrite))
        {
            result.StageMask |= VkPipelineStageFlags2
                .VK_PIPELINE_STAGE_2_ACCELERATION_STRUCTURE_BUILD_BIT_KHR;
            result.AccessMask |=
                VkAccessFlags2.VK_ACCESS_2_ACCELERATION_STRUCTURE_WRITE_BIT_KHR;
        }

        if (state.HasFlag(ResourceState.General))
        {
            result.StageMask |= VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_ALL_COMMANDS_BIT;
            result.AccessMask |= VkAccessFlags2.VK_ACCESS_2_MEMORY_READ_BIT
                | VkAccessFlags2.VK_ACCESS_2_MEMORY_WRITE_BIT;
        }

        // A state that named no stage still needs one, and top of pipe is the safe end to
        // use: an empty stage mask is invalid and the layers reject it.
        if (result.StageMask == 0)
        {
            result.StageMask = VkPipelineStageFlags2.VK_PIPELINE_STAGE_2_TOP_OF_PIPE_BIT;
        }

        return result;
    }

    /// The image layout a texture should be in for a state.
    ///
    /// Ordered by PRIORITY rather than combined, because an image has exactly one layout:
    /// where a state names several uses, the most restrictive wins.
    public static VkImageLayout GetImageLayout(ResourceState state,
        TextureFormat format = TextureFormat.Undefined)
    {
        if (state.HasFlag(ResourceState.Present))
        {
            return VkImageLayout.VK_IMAGE_LAYOUT_PRESENT_SRC_KHR;
        }

        if (state.HasFlag(ResourceState.RenderTarget))
        {
            return VkImageLayout.VK_IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL;
        }

        if (state.HasFlag(ResourceState.DepthStencilWrite))
        {
            return VkImageLayout.VK_IMAGE_LAYOUT_DEPTH_STENCIL_ATTACHMENT_OPTIMAL;
        }

        if (state.HasFlag(ResourceState.DepthStencilRead))
        {
            return VkImageLayout.VK_IMAGE_LAYOUT_DEPTH_STENCIL_READ_ONLY_OPTIMAL;
        }

        // Before a read: a storage image read and written (ShaderRead | ShaderWrite, the
        // render graph's ReadWriteStorage) needs GENERAL, and took SHADER_READ_ONLY when read
        // came first.
        if (state.HasFlag(ResourceState.ShaderWrite))
        {
            return VkImageLayout.VK_IMAGE_LAYOUT_GENERAL;
        }

        if (state.HasFlag(ResourceState.ShaderRead))
        {
            // A sampled depth or stencil texture takes the DEPTH_STENCIL read only layout,
            // not the shader read only one, which is for colour alone.
            if (TextureFormats.IsDepthFormat(format))
            {
                return VkImageLayout.VK_IMAGE_LAYOUT_DEPTH_STENCIL_READ_ONLY_OPTIMAL;
            }

            return VkImageLayout.VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL;
        }

        if (state.HasFlag(ResourceState.CopySrc))
        {
            return VkImageLayout.VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL;
        }

        if (state.HasFlag(ResourceState.CopyDst))
        {
            return VkImageLayout.VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL;
        }

        if (state.HasFlag(ResourceState.General))
        {
            return VkImageLayout.VK_IMAGE_LAYOUT_GENERAL;
        }

        return VkImageLayout.VK_IMAGE_LAYOUT_UNDEFINED;
    }
}
