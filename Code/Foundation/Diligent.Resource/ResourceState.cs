namespace Diligent.Resource;

/// Where a resource has got to.
public enum ResourceState : byte
{
    /// Never built.
    Unloaded,

    /// A build is in flight. The product is not there yet.
    Pending,

    Ready,

    /// No product yet, and the host says one is coming (an editor's cook has not made it). A
    /// reload once it is built makes it Ready.
    Unbuilt,

    /// No instance, no factory, or the build failed. Distinct from Unloaded: this one has been
    /// tried.
    Failed,
}
