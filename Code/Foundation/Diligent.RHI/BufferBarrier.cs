namespace Diligent.RHI;

/// A transition of part of a buffer between two uses.
public struct BufferBarrier
{
    public BufferHandle Buffer = BufferHandle.Invalid;
    public ResourceState OldState = ResourceState.Undefined;
    public ResourceState NewState = ResourceState.Undefined;
    public ulong Offset = 0;

    /// The whole buffer from Offset, by default.
    public ulong Size = ulong.MaxValue;

    public BufferBarrier()
    {
    }
}
