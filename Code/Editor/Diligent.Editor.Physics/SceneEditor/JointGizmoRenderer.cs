using System;
using Diligent.Core;
using Diligent.Editor.Scene;
using Diligent.Engine.Physics;
using Diligent.Render;
using Diligent.Scenes;
using Diligent.Physics;
using static Diligent.Core.Math;
using static Diligent.Editor.Scene.GizmoDrawHelpers;

namespace Diligent.Editor.Physics;

/// A joint's anchor, the link to its target, and the axis a hinge or slider works along. Gated by
/// Show Colliders.
public sealed class JointGizmoRenderer : IGizmoRenderer
{
    public Type ComponentType => typeof(JointComponent);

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

        JointComponent joint = (JointComponent)component;
        Float4x4 world = ctx.Scene!.GetWorldMatrix(owner);
        Float3 anchor = TransformPoint(joint.LocalAnchor, world);
        Color color = ctx.EntityEffectivelyActive
            ? new Color(1.0f, 0.5f, 0.1f, 1.0f)
            : new Color(0.45f, 0.45f, 0.45f, 1.0f);
        DebugDraw dd = ctx.Debug!;
        dd.DrawCross(anchor, 0.25f, color);

        if (joint.TargetEntity.Id != Guid.Empty)
        {
            EntityHandle target = ctx.Scene.FindEntity(joint.TargetEntity.Id);
            if (target.IsAssigned)
            {
                dd.DrawLine(anchor, WorldPosition(ctx.Scene.GetWorldMatrix(target)), color);
            }
        }

        if ((joint.Kind == JointKind.Hinge) || (joint.Kind == JointKind.Slider))
        {
            Float3 axisEnd = TransformPoint(joint.LocalAnchor + joint.LocalAxis, world);
            Float3 dir = axisEnd - anchor;
            float len = Length(dir);
            if (len > 1e-4f)
            {
                dir *= 1.0f / len;
                dd.DrawArrow(anchor - (dir * 0.5f), anchor + (dir * 0.5f), color, 0.1f);
            }
        }
    }
}
