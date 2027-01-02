namespace Diligent.RenderGraph;

using Diligent.RHI;

/// A transient buffer the graph creates and destroys.
public struct RGBufferDesc
{
    public ulong Size = 0;
    public BufferUsage Usage = BufferUsage.None;

    public RGBufferDesc()
    {
    }

    public RGBufferDesc(ulong size, BufferUsage usage)
    {
        Size = size;
        Usage = usage;
    }
}
