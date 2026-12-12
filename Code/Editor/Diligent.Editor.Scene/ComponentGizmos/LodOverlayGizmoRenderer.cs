using System;
using Diligent.Core;
using Diligent.Engine.Render;
using Diligent.Render;
using Diligent.Scenes;
using Diligent.Spline;
using static Diligent.Core.Math;

namespace Diligent.Editor.Scene;

/// The LOD overlay: every mesh with more than one level draws its bounds in the colour of the level
/// the view would pick. Draws unselected, gated by the overlay toggle.
public sealed class LodOverlayGizmoRenderer : IGizmoRenderer
{
    public Type ComponentType => typeof(MeshComponent);

    public bool DrawWhenUnselected => true;

    public bool IsOn(GizmoContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        return ctx.LodOverlay && ctx.ViewCamera.HasValue;
    }

    public void Draw(object component, EntityHandle owner, GizmoContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        if (!ctx.LodOverlay || !ctx.ViewCamera.HasValue)
        {
            return;
        }

        MeshComponent mc = (MeshComponent)component;
        Geometry.StaticMesh? mesh = mc.Mesh.Get;
        if ((mesh == null) || (mesh.LodCount <= 1))
        {
            return;
        }

        Float4x4 world = ctx.Scene!.GetWorldMatrix(owner);
        Float3 center = TransformPoint(mesh.Bounds.Center(), world);
        Float3 minCorner = center;
        Float3 maxCorner = center;
        Float3 lo = mesh.Bounds.Min;
        Float3 hi = mesh.Bounds.Max;
        for (uint corner = 0; corner < 8; corner++)
        {
            Float3 local = new Float3(((corner & 1) != 0) ? hi.X : lo.X,
                ((corner & 2) != 0) ? hi.Y : lo.Y, ((corner & 4) != 0) ? hi.Z : lo.Z);
            Float3 p = TransformPoint(local, world);
            minCorner = new Float3(System.Math.Min(minCorner.X, p.X),
                System.Math.Min(minCorner.Y, p.Y), System.Math.Min(minCorner.Z, p.Z));
            maxCorner = new Float3(System.Math.Max(maxCorner.X, p.X),
                System.Math.Max(maxCorner.Y, p.Y), System.Math.Max(maxCorner.Z, p.Z));
        }

        float radius = 0.5f * Length(maxCorner - minCorner);
        ViewCamera camera = ctx.ViewCamera.Value;
        float coverage = MeshLod.LodCoverageFor(camera, center, radius, mc.LodBias);
        uint maxLod = mesh.LodCount - 1;
        uint level = MeshLod.PickLodLevel(mesh, coverage);
        if (mc.ForceLod >= 0)
        {
            level = ((uint)mc.ForceLod < maxLod) ? (uint)mc.ForceLod : maxLod;
        }

        // Green is the finest, then yellow, orange, and red for three and beyond.
        Color color = level switch
        {
            0 => new Color(0.3f, 0.9f, 0.3f, 1.0f),
            1 => new Color(0.95f, 0.9f, 0.2f, 1.0f),
            2 => new Color(1.0f, 0.6f, 0.15f, 1.0f),
            _ => new Color(1.0f, 0.25f, 0.2f, 1.0f),
        };

        ctx.Debug!.DrawTransformedBox(mesh.Bounds.Min, mesh.Bounds.Max, world, color);
    }
}
