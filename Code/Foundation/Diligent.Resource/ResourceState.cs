namespace Diligent.Resource;

/// Where a resource has got to.
public enum ResourceState : byte
{
    /// Never built.
    Unloaded,

    /// A build is in flight. The product is not there yet.
    Pending,

    Ready,

    /// No instance, no factory, or the build failed. Distinct from Unloaded: this one has been
    /// tried.
    Failed,
}
