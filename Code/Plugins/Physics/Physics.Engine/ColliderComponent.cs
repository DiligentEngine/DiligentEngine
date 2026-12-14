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

/// An EXTRA shape on a descendant entity, folded into its ancestor body's compound when the scene
/// starts.
///
/// Its offset is its transform relative to the body's entity, captured at that moment: the
/// compound is built once, so moving the collider afterwards moves nothing.
[SerializableComponent("physics.Collider")]
[Reflect]
[DisplayName("Collider")]
[Category("Physics")]
[Description("Adds an extra collision shape to the nearest ancestor's rigid body.")]
public struct ColliderComponent : ISerializable, IComponentResources
{
    public ShapeKind Shape = ShapeKind.Box;

    [VisibleWhen("Shape=0")]
    public Float3 HalfExtents = new Float3(0.5f, 0.5f, 0.5f);

    [VisibleWhen("Shape=1,2")]
    public float Radius = 0.5f;

    [VisibleWhen("Shape=2")]
    public float HalfHeight = 0.5f;

    [VisibleWhen("Shape=4")]
    public float PlaneHalfExtent = 1000.0f;

    [VisibleWhen("Shape=3")]
    public Ref<CollisionShape> CollisionShape = new Ref<CollisionShape>(Guid.Empty);

    [VisibleWhen("Shape=5")]
    public Ref<Heightfield.Heightfield> Heightfield =
        new Ref<Heightfield.Heightfield>(Guid.Empty);

    public ColliderComponent()
    {
    }

    public void ResolveResources(ResourceManager manager)
    {
        CollisionShape.Bind(manager);
        Heightfield.Bind(manager);
    }

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        ar.Key("shape");
        SerializeEnum(ar, ref Shape);
        ar.Key("halfExtents");
        Serializing.Serialize(ar, ref HalfExtents);
        SerializeValue(ar, "radius", ref Radius);
        SerializeValue(ar, "halfHeight", ref HalfHeight);
        SerializeValue(ar, "planeHalfExtent", ref PlaneHalfExtent);
        SerializeValue(ar, "collisionShape", ref CollisionShape.Id);
        SerializeValue(ar, "heightfield", ref Heightfield.Id);
    }
}
