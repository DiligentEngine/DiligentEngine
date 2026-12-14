using System;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using Diligent.Physics;
using Diligent.Scenes;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Engine.Physics;

/// A joint on THIS entity's body.
///
/// How the other end resolves: an explicit entity when one is named, otherwise the nearest
/// ANCESTOR carrying a body, and the WORLD when there is no such ancestor. The hierarchy is the
/// fallback rather than a stored id because a prefab's ids are remapped per instance, which would
/// leave every copy pointing at the template.
[SerializableComponent("physics.Joint")]
[Reflect]
[DisplayName("Joint")]
[Category("Physics")]
[Description("Connects the entity's rigid body to another body or the world: fixed, point, hinge, slider or distance.")]
public struct JointComponent : ISerializable
{
    public JointKind Kind = JointKind.Fixed;

    /// Empty means the nearest ancestor body, or the world.
    public EntityRef TargetEntity = default;

    /// The pivot, in THIS entity's space.
    public Float3 LocalAnchor = new Float3(0.0f, 0.0f, 0.0f);

    /// The hinge or slider axis, in THIS entity's space.
    [VisibleWhen("Kind=2,3")]
    public Float3 LocalAxis = new Float3(0.0f, 1.0f, 0.0f);

    /// A minimum above the maximum means UNLIMITED, which is why the defaults look inverted.
    [VisibleWhen("Kind=2,3")]
    public float LimitMin = 1.0f;

    [VisibleWhen("Kind=2,3")]
    public float LimitMax = -1.0f;

    /// Negative means the distance the bodies started at.
    [VisibleWhen("Kind=4")]
    public float MinDistance = -1.0f;

    [VisibleWhen("Kind=4")]
    public float MaxDistance = -1.0f;

    [VisibleWhen("Kind=2,3")]
    public bool MotorEnabled = false;

    /// Radians a second for a hinge, metres a second for a slider.
    [VisibleWhen("MotorEnabled")]
    public float MotorTargetVelocity = 0.0f;

    /// The torque or force cap.
    [VisibleWhen("MotorEnabled")]
    public float MotorLimit = 1.0e6f;

    // ---- runtime ----

    [Hidden]
    public JointId Joint = default;

    /// The effective active state this domain last reconciled against.
    [Hidden]
    public bool SimActive = false;

    public JointComponent()
    {
    }

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        ar.Key("kind");
        SerializeEnum(ar, ref Kind);
        SerializeValue(ar, "targetEntity", ref TargetEntity.Id);
        ar.Key("localAnchor");
        Serializing.Serialize(ar, ref LocalAnchor);
        ar.Key("localAxis");
        Serializing.Serialize(ar, ref LocalAxis);
        SerializeValue(ar, "limitMin", ref LimitMin);
        SerializeValue(ar, "limitMax", ref LimitMax);
        SerializeValue(ar, "minDistance", ref MinDistance);
        SerializeValue(ar, "maxDistance", ref MaxDistance);
        SerializeValue(ar, "motorEnabled", ref MotorEnabled);
        SerializeValue(ar, "motorTargetVelocity", ref MotorTargetVelocity);
        SerializeValue(ar, "motorLimit", ref MotorLimit);
    }
}
