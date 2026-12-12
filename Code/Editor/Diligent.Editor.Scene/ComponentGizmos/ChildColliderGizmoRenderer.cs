using System;
using Diligent.Core;
using Diligent.Engine.Physics;
using Diligent.Engine.Spline;
using Diligent.Render;
using Diligent.Scenes;
using Diligent.Spline;
using static Diligent.Core.Math;
using static Diligent.Editor.Scene.GizmoDrawHelpers;

namespace Diligent.Editor.Scene;

/// A child collider's shape, gated by Show Colliders.
public sealed class ChildColliderGizmoRenderer : IGizmoRenderer
{
    public Type ComponentType => typeof(ColliderComponent);

    public bool DrawWhenUnselected => true;

    public bool IsOn(GizmoContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        return ctx.ShowColliders;
    }

    public void Draw(object component, EntityHandle owner, GizmoContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        if (!ctx.ShowColliders)
        {
            return;
        }

        ColliderComponent collider = (ColliderComponent)component;
        Color color = ctx.EntityEffectivelyActive
            ? new Color(0.25f, 0.85f, 0.8f, 1.0f)
            : new Color(0.45f, 0.45f, 0.45f, 1.0f);

        ColliderShapeDraw s = new ColliderShapeDraw
        {
            Shape = collider.Shape,
            HalfExtents = collider.HalfExtents,
            Radius = collider.Radius,
            HalfHeight = collider.HalfHeight,
            PlaneHalfExtent = collider.PlaneHalfExtent,
            Cooked = collider.CollisionShape.Get,
            Heightfield = collider.Heightfield.Get,
        };

        ColliderShapeGizmo.DrawColliderShape(s, ctx.Scene!.GetWorldMatrix(owner), color,
            ctx.Debug!);
    }
}
