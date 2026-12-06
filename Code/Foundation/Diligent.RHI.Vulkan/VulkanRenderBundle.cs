using Evergine.Bindings.Vulkan;

namespace Diligent.RHI.Vulkan;

/// A recorded secondary command buffer, replayable into a compatible pass.
///
/// The handle belongs to the POOL, which recycles it on reset. This only names it, so a
/// bundle outlives its encoder but not the pool's next reset.
public sealed class VulkanRenderBundle : IRenderBundle
{
    private readonly VkCommandBuffer m_commandBuffer;

    /// What it recorded, counted each time it is executed.
    public RecordedCounts Counts;

    public VulkanRenderBundle(VkCommandBuffer commandBuffer) =>
        m_commandBuffer = commandBuffer;

    public VkCommandBuffer Handle => m_commandBuffer;
}
