using System.Collections.Generic;

namespace Diligent.RHI.WebGPU;

/// The device's ledger of live shadow backed buffers.
///
/// The queue walks it before every submit and flushes any shadow whose mapping is still open,
/// which is what makes a held pointer behave like Vulkan's coherent one. See WebGpuBuffer for
/// the whole emulation.
///
/// BORROWS every buffer in it. Single threaded, by the same contract as the rest of the
/// backend.
public sealed class WebGpuBufferRegistry
{
    private readonly List<WebGpuBuffer> m_buffers = [];

    public void Add(WebGpuBuffer buffer) => m_buffers.Add(buffer);

    public void Remove(WebGpuBuffer buffer)
    {
        int index = m_buffers.IndexOf(buffer);
        if (index >= 0)
        {
            // Order carries nothing here, so the last one fills the hole.
            m_buffers[index] = m_buffers[^1];
            m_buffers.RemoveAt(m_buffers.Count - 1);
        }
    }

    public void FlushOutstanding()
    {
        foreach (WebGpuBuffer buffer in m_buffers)
        {
            buffer.FlushShadowIfOutstanding();
        }
    }
}
