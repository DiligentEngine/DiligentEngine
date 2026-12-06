namespace Diligent.RHI;

/// A global ordering point, naming no resource.
///
/// For where the dependency is real but not attached to one object, such as ordering all shader
/// writes before all shader reads.
public struct MemoryBarrier
{
    public ResourceState OldState = ResourceState.Undefined;
    public ResourceState NewState = ResourceState.Undefined;

    public MemoryBarrier()
    {
    }
}
