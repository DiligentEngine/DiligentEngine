using System;
using Diligent.Core;
using Diligent.Engine.Render;
using Diligent.Render;
using Diligent.Scenes;
using Diligent.Spline;
using static Diligent.Core.Math;
using static Diligent.Editor.Scene.GizmoDrawHelpers;

namespace Diligent.Editor.Scene;

/// A decal's projection box and the direction it projects along.
public sealed class DecalGizmoRenderer : IGizmoRenderer
{
    public Type ComponentType => typeof(DecalComponent);

    public void Draw(object component, EntityHandle owner, GizmoContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        DecalComponent decal = (DecalComponent)component;
        Float4x4 world = ctx.Scene!.GetWorldMatrix(owner);
        Float3 position = WorldPosition(world);
        Color color = new Color(1.0f, 0.75f, 0.2f, 1.0f);

        Float3 he = decal.Size * 0.5f;
        ctx.Debug!.DrawTransformedBox(Float3.Zero - he, he, world, color);
        Float3 projDir = Float3.Zero - WorldForward(world);
        ctx.Debug.DrawArrow(position, position + (projDir * (he.Z + 0.35f)), color, 0.12f);
    }
}
