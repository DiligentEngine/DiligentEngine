using Evergine.Bindings.Vulkan;

namespace Diligent.RHI.Vulkan;

/// A finished recording, ready to submit.
///
/// The HANDLE belongs to the pool that allocated it; this only names it, and the pool
/// recycles it on reset.
public sealed class VulkanCommandBuffer : ICommandBuffer
{
    private readonly VkCommandBuffer m_commandBuffer;

    /// The recording it came from (its encoder's), ended when a queue submits it.
    ///
    /// A plain value where the Beef had `SubmissionTracker.Recording`: the tracker was ported
    /// with `Begin` answering the value itself, so there is no wrapper to name.
    public ulong Recording;

    public VulkanCommandBuffer(VkCommandBuffer commandBuffer) =>
        m_commandBuffer = commandBuffer;

    public VkCommandBuffer Handle => m_commandBuffer;
}
