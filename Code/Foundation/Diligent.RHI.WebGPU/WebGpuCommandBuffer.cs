using Wgpu;

namespace Diligent.RHI.WebGPU;

/// A finished command buffer, waiting to be submitted.
///
/// Owns its handle until the queue TAKES it. A buffer that is never submitted releases on the
/// next adopt or when its owner releases it, so a recorded-then-abandoned frame does not leak.
public sealed unsafe class WebGpuCommandBuffer : ICommandBuffer
{
    private WGPUCommandBuffer* m_handle;

    public WGPUCommandBuffer* Handle => m_handle;

    /// TAKES ownership of a finished command buffer, releasing whatever was held before.
    public void Adopt(WGPUCommandBuffer* commandBuffer)
    {
        ReleaseHandle();
        m_handle = commandBuffer;
    }

    /// The queue takes the handle for submission and this wrapper forgets it, submission being
    /// what consumes a WebGPU command buffer.
    public WGPUCommandBuffer* Take()
    {
        WGPUCommandBuffer* taken = m_handle;
        m_handle = null;
        return taken;
    }

    /// Releases whatever is held. Called by the owner, where Beef had a destructor.
    public void ReleaseHandle()
    {
        if (m_handle != null)
        {
            WgpuNative.wgpuCommandBufferRelease(m_handle);
            m_handle = null;
        }
    }
}
