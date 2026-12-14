using System;
using Diligent.Core;
using Diligent.Core.Reflection;
using Diligent.Core.Serialization;
using Diligent.Physics;
using Diligent.Physics.Resource;
using Diligent.Resource;
using Diligent.Scenes;
using static Diligent.Core.Serialization.Serializing;

namespace Diligent.Engine.Physics;

/// A physics body on an entity.
///
/// Everything below the authored block is runtime state the scene system owns, and none of it is
/// serialized: a body handle names a slot in a world that no longer exists by the time a scene is
/// loaded again.
[SerializableComponent("physics.RigidBody")]
[Reflect]
[DisplayName("Rigid Body")]
[Category("Physics")]
[Description("Makes the entity a physics body, static, kinematic or dynamic, with a collision shape.")]
public struct RigidBodyComponent : ISerializable, IComponentResources
{
    // ---- authored ----

    public MotionKind Motion = MotionKind.Dynamic;

    public PhysicsLayer Layer = PhysicsLayer.Dynamic;

    public ShapeKind Shape = ShapeKind.Box;

    [VisibleWhen("Shape=0")]
    public Float3 HalfExtents = new Float3(0.5f, 0.5f, 0.5f);

    [VisibleWhen("Shape=1,2")]
    public float Radius = 0.5f;

    [VisibleWhen("Shape=2")]
    public float HalfHeight = 0.5f;

    /// A PLANE shape is the entity's local horizontal plane, solid below, and collides within
    /// this reach of the entity. Static and kinematic only.
    [VisibleWhen("Shape=4")]
    public float PlaneHalfExtent = 1000.0f;

    public float Friction = 0.5f;

    public float Restitution = 0.0f;

    public float LinearDamping = 0.05f;

    public float AngularDamping = 0.05f;

    public bool IsTrigger = false;

    /// Continuous collision, which stops a small fast body tunnelling through thin geometry.
    /// OPT IN, because it costs an extra cast per fast body per step.
    public bool ContinuousCollision = false;

    /// An explicit mass in kilograms, for a dynamic body. Nought derives one from the density;
    /// anything else overrides the scalar mass while the inertia stays derived.
    public float Mass = 0.0f;

    /// The designer's collision group. A pair collides when the scene's matrix allows it.
    public byte CollisionGroup = 0;

    /// A COOKED shape, for the shape kind that names one.
    public Ref<CollisionShape> CollisionShape = new Ref<CollisionShape>(Guid.Empty);

    /// A HEIGHTFIELD, which is a collision surface with no terrain renderer behind it. Static and
    /// kinematic only.
    [VisibleWhen("Shape=5")]
    public Ref<Heightfield.Heightfield> Heightfield =
        new Ref<Heightfield.Heightfield>(Guid.Empty);

    /// A surface override. When set it WINS over the inline friction and restitution.
    public Ref<PhysicalMaterial> Material = new Ref<PhysicalMaterial>(Guid.Empty);

    // ---- runtime ----

    [Hidden]
    public BodyId Body = new BodyId();

    /// How the body moves as made (IPhysicsWorld.MotionOf), which the scene system drives it by: a
    /// moving body over a static only shape (mesh, plane, heightfield) is static.
    [Hidden]
    public MotionKind EffectiveMotion = MotionKind.Static;

    /// An impulse applied BEFORE the body existed, which is what a caller that spawns a thing and
    /// launches it in the same frame produces. Accumulated while the handle is invalid, then
    /// flushed once the body is created.
    [Hidden]
    public Float3 PendingImpulse = new Float3(0, 0, 0);

    /// A velocity set BEFORE the body existed (SetVelocity on a prefab spawned this frame), set
    /// once when the body is created; dropped wherever the impulse queue is.
    [Hidden]
    public Float3 PendingVelocity = new Float3(0, 0, 0);

    [Hidden]
    public bool HasPendingVelocity = false;

    /// A steady force a caller holds on the body (SetForce), in newtons, applied every fixed step
    /// until set back to zero: the physics world clears a force after each step, and a behavior
    /// runs per frame, not per step. Run scoped (a stop clears it), never serialized.
    [Hidden]
    public Float3 HeldForce = new Float3(0, 0, 0);

    /// The effective active state this domain last reconciled against, which is what turns a
    /// change into an edge rather than a per frame comparison.
    [Hidden]
    public bool SimActive = false;

    [Hidden]
    public Float3 PrevPosition = new Float3(0, 0, 0);

    [Hidden]
    public Float3 CurrPosition = new Float3(0, 0, 0);

    [Hidden]
    public Quaternion PrevRotation = Quaternion.Identity;

    [Hidden]
    public Quaternion CurrRotation = Quaternion.Identity;

    /// The world pose the scene system last gave the entity: a different one at the next step was
    /// written by someone else (a caller, the editor), and the body is moved there.
    [Hidden]
    public Float3 WrittenPosition = new Float3(0, 0, 0);

    [Hidden]
    public Quaternion WrittenRotation = Quaternion.Identity;

    /// What the body was built from besides its entity's scale (the authored fields and
    /// resources): a change rebuilds it.
    [Hidden]
    public ulong BuiltSignature = 0;

    /// The entity's world scale the body was built at: a scale moved off it rebuilds the body.
    [Hidden]
    public Float3 BuiltScale = new Float3(1, 1, 1);

    public RigidBodyComponent()
    {
    }

    public void ResolveResources(ResourceManager manager)
    {
        CollisionShape.Bind(manager);
        Heightfield.Bind(manager);
        Material.Bind(manager);
    }

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        ar.Key("motion");
        SerializeEnum(ar, ref Motion);
        ar.Key("layer");
        SerializeEnum(ar, ref Layer);
        ar.Key("shape");
        SerializeEnum(ar, ref Shape);

        ar.Key("halfExtents");
        Serializing.Serialize(ar, ref HalfExtents);
        SerializeValue(ar, "radius", ref Radius);
        SerializeValue(ar, "halfHeight", ref HalfHeight);
        SerializeValue(ar, "planeHalfExtent", ref PlaneHalfExtent);
        SerializeValue(ar, "friction", ref Friction);
        SerializeValue(ar, "restitution", ref Restitution);
        SerializeValue(ar, "linearDamping", ref LinearDamping);
        SerializeValue(ar, "angularDamping", ref AngularDamping);
        SerializeValue(ar, "isTrigger", ref IsTrigger);
        SerializeValue(ar, "collisionGroup", ref CollisionGroup);
        SerializeValue(ar, "collisionShape", ref CollisionShape.Id);
        SerializeValue(ar, "material", ref Material.Id);
        SerializeValue(ar, "heightfield", ref Heightfield.Id);
        SerializeValue(ar, "continuousCollision", ref ContinuousCollision);
        SerializeValue(ar, "mass", ref Mass);
    }
}
