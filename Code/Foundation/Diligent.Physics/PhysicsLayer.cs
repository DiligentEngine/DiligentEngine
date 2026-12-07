namespace Diligent.Physics;

/// The FIXED semantic table, with a hard coded collision matrix on top of it.
///
/// The four ARE the topology and the addressing model. A designer collision group is additive on
/// top rather than a replacement, and the semantic rules always win.
public enum PhysicsLayer : byte
{
    /// Immovable level geometry. Two statics never pair.
    Static = 0,

    /// Simulated bodies.
    Dynamic,

    /// Scene driven movers, such as a platform.
    Kinematic,

    /// A sensor: overlap events, and no collision response.
    Trigger,
}

public static class PhysicsLayerCount
{
    /// The Beef carried this as a member of the enum itself, which C# has no spelling for.
    public const int Count = 4;
}
