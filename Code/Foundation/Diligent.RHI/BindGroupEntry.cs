namespace Diligent.RHI;

/// One resource filled into a bind group slot.
///
/// A flat struct with a field per kind rather than a union, so building one is a plain assignment
/// and the factories below say which kind was meant.
public struct BindGroupEntry
{
    public BufferHandle Buffer = BufferHandle.Invalid;
    public ulong BufferOffset = 0;
    public ulong BufferSize = 0;
    public TextureViewHandle TextureView = TextureViewHandle.Invalid;
    public SamplerHandle Sampler = SamplerHandle.Invalid;
    public AccelStructHandle AccelStruct = AccelStructHandle.Invalid;

    public BindGroupEntry()
    {
    }

    public static BindGroupEntry BufferEntry(BufferHandle buffer, ulong offset, ulong size)
    {
        BindGroupEntry e = new BindGroupEntry();
        e.Buffer = buffer;
        e.BufferOffset = offset;
        e.BufferSize = size;
        return e;
    }

    public static BindGroupEntry TextureEntry(TextureViewHandle view)
    {
        BindGroupEntry e = new BindGroupEntry();
        e.TextureView = view;
        return e;
    }

    public static BindGroupEntry SamplerEntry(SamplerHandle sampler)
    {
        BindGroupEntry e = new BindGroupEntry();
        e.Sampler = sampler;
        return e;
    }

    public static BindGroupEntry AccelStructEntry(AccelStructHandle accelStruct)
    {
        BindGroupEntry e = new BindGroupEntry();
        e.AccelStruct = accelStruct;
        return e;
    }
}
