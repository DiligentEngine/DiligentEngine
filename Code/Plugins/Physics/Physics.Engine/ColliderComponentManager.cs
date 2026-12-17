using System.Runtime.CompilerServices;
using Diligent.Core;
using Diligent.Scenes;

namespace Diligent.Engine.Physics;

/// The pool of extra collider shapes. It measures its entities as the body pool does.
public class ColliderComponentManager : ResourceBindingComponentManager<ColliderComponent>,
    ISceneEntityBounds
{
    public override ISceneEntityBounds AsEntityBounds => this;

    public bool EntityBounds(Scene scene, EntityHandle entity, out AABB outBounds)
    {
        outBounds = AABB.Empty();
        ref readonly ColliderComponent c = ref Get(entity);
        return !Unsafe.IsNullRef(in c)
            && ShapeBounds.World(scene, entity, c.Shape, c.HalfExtents, c.Radius, c.HalfHeight,
                c.CollisionShape.Get, out outBounds);
    }
}
