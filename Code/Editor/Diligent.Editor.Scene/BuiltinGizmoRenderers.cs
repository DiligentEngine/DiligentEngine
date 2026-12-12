using System;
using Diligent.Core;
using Diligent.Engine.Physics;
using Diligent.Engine.Render;
using Diligent.Engine.Spline;
using Diligent.Render;
using Diligent.Scenes;
using Diligent.Physics;
using Diligent.Spline;
using static Diligent.Core.Math;
using static Diligent.Editor.Scene.GizmoDrawHelpers;

namespace Diligent.Editor.Scene;

/// A directional light's arrow, a point light's range sphere, a spot light's cone.
public sealed class LightGizmoRenderer : IGizmoRenderer
{
    public Type ComponentType => typeof(LightComponent);

    public void Draw(object component, EntityHandle owner, GizmoContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        LightComponent light = (LightComponent)component;
        Float4x4 world = ctx.Scene!.GetWorldMatrix(owner);
        Float3 position = WorldPosition(world);
        Float3 forward = WorldForward(world);
        DebugDraw dd = ctx.Debug!;
        Color color = new Color(System.Math.Clamp(light.Color.R, 0.0f, 1.0f),
            System.Math.Clamp(light.Color.G, 0.0f, 1.0f),
            System.Math.Clamp(light.Color.B, 0.0f, 1.0f), 1.0f);

        switch (light.Type)
        {
            case LightType.Directional:
            {
                DrawCenterCross(dd, position, 0.3f, color);
                Float3 tip = position + (forward * 1.5f);
                dd.DrawArrow(position, tip, color, 0.2f);
                break;
            }

            case LightType.Point:
                dd.DrawWireSphere(position, light.Range, color, 24);
                DrawCenterCross(dd, position, 0.15f, color);
                break;

            case LightType.Spot:
            {
                float tipDist = System.Math.Max(light.Range, 0.1f);
                Float3 tipCenter = position + (forward * tipDist);
                float tipRadius = tipDist * System.MathF.Tan(light.OuterAngle);

                Float3 up = (System.Math.Abs(forward.Y) < 0.99f)
                    ? new Float3(0, 1, 0)
                    : new Float3(0, 0, 1);
                Float3 right = Normalized(Cross(forward, up));
                Float3 trueUp = Cross(right, forward);

                dd.DrawCircle(tipCenter, right, trueUp, tipRadius, color, 24);
                dd.DrawLine(position, tipCenter + (right * tipRadius), color);
                dd.DrawLine(position, tipCenter - (right * tipRadius), color);
                dd.DrawLine(position, tipCenter + (trueUp * tipRadius), color);
                dd.DrawLine(position, tipCenter - (trueUp * tipRadius), color);
                break;
            }

            default:
                break;
        }
    }
}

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

/// The curve, sampled per segment, and a sphere at every control point.
public sealed class SplineGizmoRenderer : IGizmoRenderer
{
    public Type ComponentType => typeof(SplineComponent);

    public void Draw(object component, EntityHandle owner, GizmoContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        SplineComponent spline = (SplineComponent)component;
        SplineCurve? curve = spline.Curve;
        if (curve == null)
        {
            return;
        }

        Float4x4 world = ctx.Scene!.GetWorldMatrix(owner);
        Color curveColor = new Color(0.35f, 0.85f, 1.0f, 1.0f);
        uint segments = curve.SegmentCount;
        if (segments > 0)
        {
            uint steps = segments * SplineCurve.SamplesPerSegment;
            Float3 previous = TransformPoint(curve.Evaluate(0.0f), world);
            for (uint i = 1; i <= steps; i++)
            {
                float t = curve.MaxT * i / steps;
                Float3 position = TransformPoint(curve.Evaluate(t), world);
                ctx.Debug!.DrawLine(previous, position, curveColor);
                previous = position;
            }
        }

        foreach (SplinePoint point in curve.Points)
        {
            ctx.Debug!.DrawWireSphere(TransformPoint(point.Position, world), 0.1f,
                new Color(1.0f, 0.85f, 0.2f, 1.0f), 12);
        }
    }
}

public static class BuiltinGizmoRenderers
{
    /// Every renderer the scene page ships with.
    public static void Register(GizmoRendererRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);

        registry.Register(new LightGizmoRenderer());
        registry.Register(new ReflectionProbeGizmoRenderer());
        registry.Register(new CameraGizmoRenderer());
        registry.Register(new DecalGizmoRenderer());
        registry.Register(new LodOverlayGizmoRenderer());
        registry.Register(new PhysicsColliderGizmoRenderer());
        registry.Register(new ChildColliderGizmoRenderer());
        registry.Register(new CharacterColliderGizmoRenderer());
        registry.Register(new JointGizmoRenderer());
        registry.Register(new SplineGizmoRenderer());
        registry.Register(new TwoBoneIkGizmoRenderer());
        registry.Register(new AimIkGizmoRenderer());
        registry.Register(new FootIkGizmoRenderer());
    }
}
