using Diligent.RHI;

namespace Diligent.Render;

/// A sub allocation out of a pooled buffer: which buffer, and where in it.
public struct GpuBufferAlloc
{
    public BufferHandle Buffer = BufferHandle.Invalid;
    public ulong Offset = 0;
    public bool Ok = false;

    public GpuBufferAlloc()
    {
    }

    public GpuBufferAlloc(BufferHandle buffer, ulong offset)
    {
        Buffer = buffer;
        Offset = offset;
        Ok = true;
    }
}
