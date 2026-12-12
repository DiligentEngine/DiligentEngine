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

/// A character's upright capsule, gated by Show Colliders.
public sealed class CharacterColliderGizmoRenderer : IGizmoRenderer
{
    public Type ComponentType => typeof(CharacterComponent);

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

        CharacterComponent ch = (CharacterComponent)component;
        Float3 position = WorldPosition(ctx.Scene!.GetWorldMatrix(owner));
        Color color = ctx.EntityEffectivelyActive
            ? new Color(0.2f, 0.9f, 0.9f, 1.0f)
            : new Color(0.45f, 0.45f, 0.45f, 1.0f);
        Float4x4 frame = new Transform(position, Quaternion.Identity, Float3.One).ToMatrix();
        ColliderShapeGizmo.DrawWireCapsule(ctx.Debug!, frame, ch.Radius, ch.HalfHeight, color);
    }
}
