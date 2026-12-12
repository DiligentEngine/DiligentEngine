using System;
using Diligent.Core;
using Diligent.Engine.Render;
using Diligent.Render;
using Diligent.Scenes;
using Diligent.Spline;
using static Diligent.Core.Math;
using static Diligent.Editor.Scene.GizmoDrawHelpers;

namespace Diligent.Editor.Scene;

/// A probe's influence box and centre.
public sealed class ReflectionProbeGizmoRenderer : IGizmoRenderer
{
    public Type ComponentType => typeof(ReflectionProbeComponent);

    public void Draw(object component, EntityHandle owner, GizmoContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        ReflectionProbeComponent probe = (ReflectionProbeComponent)component;
        Float4x4 world = ctx.Scene!.GetWorldMatrix(owner);
        Float3 position = WorldPosition(world);
        Color color = new Color(0.4f, 0.8f, 1.0f, 1.0f);
        ctx.Debug!.DrawTransformedBox(Float3.Zero - probe.HalfExtents, probe.HalfExtents, world,
            color);
        DrawCenterCross(ctx.Debug, position, 0.2f, color);
    }
}
