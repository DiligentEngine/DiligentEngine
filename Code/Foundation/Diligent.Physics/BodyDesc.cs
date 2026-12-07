using System.Collections.Generic;
using Diligent.Core;

namespace Diligent.Physics;

/// What one body asks for.
///
/// A class rather than a value, because it OWNS its shape list; every other desc in this module
/// is a plain value.
public sealed class BodyDesc
{
    public MotionKind Motion { get; set; } = MotionKind.Dynamic;

    public PhysicsLayer Layer { get; set; } = PhysicsLayer.Dynamic;

    /// One or more. More than one is a compound.
    public List<ShapeDesc> Shapes { get; } = [];

    public Float3 Position { get; set; } = new Float3(0, 0, 0);

    public Quaternion Rotation { get; set; } = Quaternion.Identity;

    /// Kilograms per cubic metre, which is the backend's own convention.
    public float Density { get; set; } = 1000.0f;

    public float Friction { get; set; } = 0.5f;

    public float Restitution { get; set; }

    public float LinearDamping { get; set; } = 0.05f;

    public float AngularDamping { get; set; } = 0.05f;

    /// A sensor, which forces the Trigger layer.
    public bool IsTrigger { get; set; }

    /// Continuous collision, so a fast small DYNAMIC body stops tunnelling through thin
    /// geometry. Opt in, since it costs an extra cast per fast body per step.
    public bool ContinuousCollision { get; set; }

    /// An explicit mass in kilograms for a DYNAMIC body, which is how a light looking prop shoves
    /// hard. Nought or less derives it from the density; above nought overrides the scalar mass
    /// while the inertia stays density derived.
    public float MassOverride { get; set; }

    /// The designer collision group, nought to thirty one. A pair collides only when the world's
    /// matrix allows it BOTH ways. The semantic layer rules still apply on top.
    public byte Group { get; set; }

    /// The scene entity's reverse map.
    public ulong UserData { get; set; }
}
