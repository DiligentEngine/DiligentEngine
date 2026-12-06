namespace Diligent.RHI;

/// One slot of a bindless array to rewrite.
///
/// LayoutIndex picks which bindless binding of the group, and ArrayIndex the slot within it,
/// which is the index a shader will use.
public struct BindlessUpdateEntry
{
    public uint LayoutIndex = 0;
    public uint ArrayIndex = 0;
    public BufferHandle Buffer = BufferHandle.Invalid;
    public ulong BufferOffset = 0;
    public ulong BufferSize = 0;
    public TextureViewHandle TextureView = TextureViewHandle.Invalid;
    public SamplerHandle Sampler = SamplerHandle.Invalid;

    public BindlessUpdateEntry()
    {
    }
}
