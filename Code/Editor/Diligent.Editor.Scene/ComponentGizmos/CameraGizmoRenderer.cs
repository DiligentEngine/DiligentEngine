using System;
using Diligent.Core;
using Diligent.Engine.Render;
using Diligent.Render;
using Diligent.Scenes;
using Diligent.Spline;
using static Diligent.Core.Math;
using static Diligent.Editor.Scene.GizmoDrawHelpers;

namespace Diligent.Editor.Scene;

/// A camera's frustum, capped at a few metres so a distant far plane does not swamp the viewport.
public sealed class CameraGizmoRenderer : IGizmoRenderer
{
    public Type ComponentType => typeof(CameraComponent);

    public void Draw(object component, EntityHandle owner, GizmoContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        CameraComponent camera = (CameraComponent)component;
        Float4x4 world = ctx.Scene!.GetWorldMatrix(owner);
        Float3 position = WorldPosition(world);
        Float3 forward = WorldForward(world);
        Float3 up = (System.Math.Abs(forward.Y) < 0.99f)
            ? new Float3(0, 1, 0)
            : new Float3(0, 0, 1);

        // A short frustum (clamped far) keeps scene cameras readable; an orthographic camera draws
        // as the box it sees.
        CameraComponent preview = camera;
        preview.NearZ = System.Math.Max(camera.NearZ, 0.01f);
        preview.FarZ = System.Math.Min(camera.FarZ, 8.0f);
        Float4x4 view = Float4x4.LookAtRH(position, position + forward, up);
        Float4x4 proj = preview.MakeProjection(camera.Aspect);
        ctx.Debug!.DrawFrustum(Inverse(view * proj), new Color(0.9f, 0.9f, 0.9f, 1.0f));
    }
}
