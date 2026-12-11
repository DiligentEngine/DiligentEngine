using Diligent.Core;
using Diligent.Physics;
using Diligent.Physics.Resource;
using Diligent.Scenes;
using static Diligent.Core.Math;

namespace Diligent.Engine.Physics;

/// What a body's or a collider's shape fills, for the managers measuring their entities for the
/// scene (ISceneEntityBounds).
public static class ShapeBounds
{
    /// The box a shape fills in its entity's own space, before the entity's world matrix: a box by
    /// its half extents, a sphere by its radius, a capsule along Y, a cooked shape by its
    /// outline's points. A plane is endless and a heightfield is the terrain's to measure, so
    /// neither answers.
    public static bool Local(ShapeKind kind, Float3 halfExtents, float radius, float halfHeight,
        CollisionShape? cooked, out AABB outBounds)
    {
        outBounds = AABB.Empty();
        switch (kind)
        {
            case ShapeKind.Box:
                outBounds = AABB.FromCenterExtents(Float3.Zero, halfExtents);
                return true;

            case ShapeKind.Sphere:
                outBounds = AABB.FromCenterExtents(Float3.Zero,
                    new Float3(radius, radius, radius));
                return true;

            case ShapeKind.Capsule:
                outBounds = AABB.FromCenterExtents(Float3.Zero,
                    new Float3(radius, halfHeight + radius, radius));
                return true;

            case ShapeKind.Cooked:
                if ((cooked == null) || (cooked.Outline.Count == 0))
                {
                    return false;
                }

                foreach (Float3 point in cooked.Outline)
                {
                    outBounds.Expand(point);
                }

                return true;

            default:
                return false;
        }
    }

    /// The local box through the entity's world matrix.
    public static bool World(Scene scene, EntityHandle entity, ShapeKind kind, Float3 halfExtents,
        float radius, float halfHeight, CollisionShape? cooked, out AABB outBounds)
    {
        System.ArgumentNullException.ThrowIfNull(scene);

        outBounds = AABB.Empty();
        if (!Local(kind, halfExtents, radius, halfHeight, cooked, out AABB local))
        {
            return false;
        }

        outBounds = TransformAABB(local, scene.GetWorldMatrix(entity));
        return true;
    }
}
