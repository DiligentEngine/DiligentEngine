namespace Diligent.RHI;

public struct BufferDesc
{
    public ulong Size = 0;
    public BufferUsage Usage = BufferUsage.None;
    public MemoryLocation Memory = MemoryLocation.GpuOnly;
    public string? Label = null;

    public BufferDesc()
    {
    }
}
