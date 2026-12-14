using Diligent.Core.Serialization;

namespace Diligent.Physics.Resource;

/// The cooked record for a surface's properties, which a rigid body references instead of
/// authoring them inline on every collider that shares them.
[Serialized(1)]
public sealed partial class PhysicalMaterialSource
{
    public float Friction = 0.5f;

    public float Restitution;

    /// Kilograms per cubic metre.
    public float Density = 1000.0f;
}
