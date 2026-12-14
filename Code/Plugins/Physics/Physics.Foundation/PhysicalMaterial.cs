namespace Diligent.Physics.Resource;

/// The runtime product a rigid body binds for its surface properties.
public sealed class PhysicalMaterial
{
    public float Friction { get; set; } = 0.5f;

    public float Restitution { get; set; }

    public float Density { get; set; } = 1000.0f;
}
