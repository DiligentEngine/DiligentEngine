using System;
using Diligent.Core;
using Diligent.Engine.Physics;
using Diligent.Engine.Spline;
using Diligent.Render;
using Diligent.Scenes;
using Diligent.Physics;
using static Diligent.Core.Math;
using static Diligent.Editor.Scene.GizmoDrawHelpers;

namespace Diligent.Editor.Scene;

/// A rigid body's collider, gated by Show Colliders: green for dynamic, blue for the rest, yellow
/// for a trigger, grey when the entity is inactive.
public sealed class PhysicsColliderGizmoRenderer : IGizmoRenderer
{
    public Type ComponentType => typeof(RigidBodyComponent);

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

        RigidBodyComponent body = (RigidBodyComponent)component;

        Color color;
        if (!ctx.EntityEffectivelyActive)
        {
            // Dimmed: the simulation will skip it.
            color = new Color(0.45f, 0.45f, 0.45f, 1.0f);
        }
        else if (body.IsTrigger)
        {
            color = new Color(1.0f, 0.8f, 0.2f, 1.0f);
        }
        else if (body.Motion == MotionKind.Dynamic)
        {
            color = new Color(0.3f, 1.0f, 0.4f, 1.0f);
        }
        else
        {
            color = new Color(0.4f, 0.6f, 1.0f, 1.0f);
        }

        ColliderShapeDraw s = new ColliderShapeDraw
        {
            Shape = body.Shape,
            HalfExtents = body.HalfExtents,
            Radius = body.Radius,
            HalfHeight = body.HalfHeight,
            PlaneHalfExtent = body.PlaneHalfExtent,
            Cooked = body.CollisionShape.Get,
            Heightfield = body.Heightfield.Get,
        };

        ColliderShapeGizmo.DrawColliderShape(s, ctx.Scene!.GetWorldMatrix(owner), color,
            ctx.Debug!);
    }
}
