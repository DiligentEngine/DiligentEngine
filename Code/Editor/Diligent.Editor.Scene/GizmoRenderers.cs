using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Physics;
using Diligent.Physics.Resource;
using Diligent.Render;
using Diligent.Scenes;
using static Diligent.Core.Math;

namespace Diligent.Editor.Scene;

/// What a component gizmo draws with and against. Everything borrowed; the registry fills in the
/// per entity fields as it walks.
public sealed class GizmoContext
{
    public DebugDraw? Debug;
    public Diligent.Scenes.Scene? Scene;
    public Float3 CameraPosition = Float3.Zero;

    /// The view the LOD overlay judges coverage against; none hides the overlay.
    ///
    /// A NULLABLE VALUE where the Beef held a pointer to the caller's camera: the page hands over
    /// the camera it has, and the overlay reads the copy.
    public ViewCamera? ViewCamera;

    public bool LodOverlay;

    /// The editor's Show Colliders toggle; the runtime's debug draw is separate.
    public bool ShowColliders;

    /// Set per entity by the registry: an inactive entity draws dimmed, not skipped.
    public bool EntityEffectivelyActive = true;
}

/// Draws the viewport gizmo for one component type.
///
/// `component` is the LIVE component BOXED, where the Beef took its address in the manager's pool:
/// a C# pool is a managed array, so the manager hands out a box (see ComponentFieldAccess).
public interface IGizmoRenderer
{
    Type ComponentType { get; }

    /// Whether the gizmo shows on entities that are not selected: a collider outline does, a
    /// light's range sphere does not.
    bool DrawWhenUnselected => false;

    void Draw(object component, EntityHandle owner, GizmoContext ctx);

    /// Whether it draws anything at all this frame: off, it is not asked for a single component (a
    /// toggle driven overlay with its toggle off). The default is always on.
    bool IsOn(GizmoContext ctx) => true;
}

public static class GizmoDrawHelpers
{
    public static Float3 WorldPosition(Float4x4 world) =>
        new Float3(world.M[3][0], world.M[3][1], world.M[3][2]);

    /// The -Z basis row, normalised.
    public static Float3 WorldForward(Float4x4 world) =>
        Normalized(new Float3(-world.M[2][0], -world.M[2][1], -world.M[2][2]));

    public static void DrawCenterCross(DebugDraw dd, Float3 p, float r, Color color)
    {
        ArgumentNullException.ThrowIfNull(dd);

        dd.DrawLine(p - new Float3(r, 0, 0), p + new Float3(r, 0, 0), color);
        dd.DrawLine(p - new Float3(0, r, 0), p + new Float3(0, r, 0), color);
        dd.DrawLine(p - new Float3(0, 0, r), p + new Float3(0, 0, r), color);
    }
}

/// A collider's shape parameters, gathered from whichever component carries them.
public struct ColliderShapeDraw
{
    public ShapeKind Shape = ShapeKind.Box;
    public Float3 HalfExtents = new Float3(0.5f, 0.5f, 0.5f);
    public float Radius = 0.5f;
    public float HalfHeight = 0.5f;
    public float PlaneHalfExtent = 1000.0f;
    public CollisionShape? Cooked;
    public Diligent.Heightfield.Heightfield? Heightfield;

    public ColliderShapeDraw()
    {
    }
}

/// Wireframes for the physics shapes: what every collider bearing component draws.
public static class ColliderShapeGizmo
{
    /// Two cap spheres and four side lines, in `frame`.
    public static void DrawWireCapsule(DebugDraw dd, Float4x4 frame, float radius, float halfHeight,
        Color color)
    {
        ArgumentNullException.ThrowIfNull(dd);

        Float3 top = TransformPoint(new Float3(0, halfHeight, 0), frame);
        Float3 bottom = TransformPoint(new Float3(0, -halfHeight, 0), frame);
        dd.DrawWireSphere(top, radius, color);
        dd.DrawWireSphere(bottom, radius, color);
        foreach (Float3 o in (Float3[])[new Float3(radius, 0, 0), new Float3(-radius, 0, 0),
            new Float3(0, 0, radius), new Float3(0, 0, -radius)])
        {
            dd.DrawLine(TransformPoint(new Float3(o.X, -halfHeight, o.Z), frame),
                TransformPoint(new Float3(o.X, halfHeight, o.Z), frame), color);
        }
    }

    /// Draws the shape in the RIGID part of `world`: a primitive ignores the entity's scale, as the
    /// simulation does; a cooked outline takes it.
    public static void DrawColliderShape(in ColliderShapeDraw s, Float4x4 world, Color color,
        DebugDraw dd)
    {
        ArgumentNullException.ThrowIfNull(dd);

        if (!Decompose(world, out Float3 position, out Quaternion rotation, out Float3 scale))
        {
            return;
        }

        Float4x4 rigid = new Transform(position, rotation, new Float3(1, 1, 1)).ToMatrix();
        switch (s.Shape)
        {
            case ShapeKind.Box:
                dd.DrawTransformedBox(Float3.Zero - s.HalfExtents, s.HalfExtents, rigid, color);
                break;

            case ShapeKind.Sphere:
                dd.DrawWireSphere(position, s.Radius, color);
                break;

            case ShapeKind.Capsule:
                DrawWireCapsule(dd, rigid, s.Radius, s.HalfHeight, color);
                break;

            case ShapeKind.Plane:
            {
                float extent = (s.PlaneHalfExtent < 25.0f) ? s.PlaneHalfExtent : 25.0f;
                const int Cells = 10;
                for (int g = -Cells; g <= Cells; g++)
                {
                    float off = extent * g / Cells;
                    dd.DrawLine(TransformPoint(new Float3(off, 0, -extent), rigid),
                        TransformPoint(new Float3(off, 0, extent), rigid), color);
                    dd.DrawLine(TransformPoint(new Float3(-extent, 0, off), rigid),
                        TransformPoint(new Float3(extent, 0, off), rigid), color);
                }

                break;
            }

            case ShapeKind.Heightfield:
                if (s.Heightfield != null)
                {
                    Float2 ws = s.Heightfield.WorldSize;
                    dd.DrawTransformedBox(
                        new Float3(-ws.X * 0.5f, s.Heightfield.MinY, -ws.Y * 0.5f),
                        new Float3(ws.X * 0.5f, s.Heightfield.MaxY, ws.Y * 0.5f), rigid, color);
                }

                break;

            case ShapeKind.Cooked:
                if (s.Cooked != null)
                {
                    Float4x4 shapeMatrix = new Transform(position, rotation, scale).ToMatrix();
                    List<Float3> outline = s.Cooked.Outline;
                    for (int t = 0; (t + 2) < outline.Count; t += 3)
                    {
                        Float3 a = TransformPoint(outline[t + 0], shapeMatrix);
                        Float3 b = TransformPoint(outline[t + 1], shapeMatrix);
                        Float3 d = TransformPoint(outline[t + 2], shapeMatrix);
                        dd.DrawLine(a, b, color);
                        dd.DrawLine(b, d, color);
                        dd.DrawLine(d, a, color);
                    }
                }

                break;

            default:
                break;
        }
    }
}

/// The gizmo renderers by component type.
public sealed class GizmoRendererRegistry
{
    private readonly List<IGizmoRenderer> m_renderers = [];

    public int Count => m_renderers.Count;

    public void Register(IGizmoRenderer? renderer)
    {
        if (renderer != null)
        {
            m_renderers.Add(renderer);
        }
    }

    public IGizmoRenderer? Find(Type componentType)
    {
        foreach (IGizmoRenderer r in m_renderers)
        {
            if (r.ComponentType == componentType)
            {
                return r;
            }
        }

        return null;
    }

    /// Draws every gizmo the entity's components have, honouring each renderer's unselected gate.
    public void DrawEntity(EntityHandle entity, bool selected, GizmoContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        if ((ctx.Scene == null) || (ctx.Debug == null) || !entity.IsAssigned)
        {
            return;
        }

        ctx.EntityEffectivelyActive = ctx.Scene.IsEffectivelyActive(entity);
        ctx.Scene.ForEachManager(manager =>
        {
            if (!manager.HasComponent(entity) || (manager.ComponentType == null))
            {
                return;
            }

            IGizmoRenderer? renderer = Find(manager.ComponentType);
            if ((renderer == null) || (!selected && !renderer.DrawWhenUnselected))
            {
                return;
            }

            object? component = manager.GetComponentBoxed(entity);
            if (component != null)
            {
                renderer.Draw(component, entity, ctx);
            }
        });
    }

    /// Draws a scene's gizmos: every component's of the `selected` entities (by id), then, for the
    /// rest, each renderer that draws unselected and is on, over its own component's owners only.
    /// What it costs follows what is drawn, not every entity times every component type: a scene of
    /// forty thousand meshes with no overlay on costs nothing.
    public void DrawScene(Diligent.Scenes.Scene scene, ReadOnlySpan<Guid> selected,
        GizmoContext ctx)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(ctx);

        if (ctx.Debug == null)
        {
            return;
        }

        ctx.Scene = scene;

        // The selection: every component's gizmo, as DrawEntity draws one entity.
        foreach (Guid id in selected)
        {
            EntityHandle entity = scene.FindEntity(id);
            if (entity.IsAssigned)
            {
                DrawEntity(entity, true, ctx);
            }
        }

        // The rest: only the renderers that draw unselected and are on, each over the owners of its
        // own component.
        HashSet<Guid>? chosen = null;
        foreach (IGizmoRenderer renderer in m_renderers)
        {
            if (!renderer.DrawWhenUnselected || !renderer.IsOn(ctx))
            {
                continue;
            }

            ComponentManagerBase? manager = scene.FindManagerByComponentType(
                renderer.ComponentType);
            if (manager == null)
            {
                continue;
            }

            if (chosen == null)
            {
                chosen = [];
                foreach (Guid id in selected)
                {
                    _ = chosen.Add(id);
                }
            }

            foreach (EntityHandle owner in manager.OwnerHandles)
            {
                // The raw pool holds components leaving this frame too: they are passed by.
                if (!manager.HasComponent(owner) || chosen.Contains(scene.GetEntityId(owner)))
                {
                    continue;
                }

                object? component = manager.GetComponentBoxed(owner);
                if (component != null)
                {
                    ctx.EntityEffectivelyActive = scene.IsEffectivelyActive(owner);
                    renderer.Draw(component, owner, ctx);
                }
            }
        }
    }
}

/// Gizmos a module outside the scene editor adds for its components (a plugin's): every scene page
/// asks each provider for its renderers as it opens, after the built-in ones.
public static class GizmoRendererProviders
{
    private static readonly List<System.Action<GizmoRendererRegistry>> Providers = [];

    public static int Count => Providers.Count;

    /// Adds a provider; the same one again changes nothing.
    public static void Register(System.Action<GizmoRendererRegistry>? provider)
    {
        if ((provider == null) || Providers.Contains(provider))
        {
            return;
        }

        Providers.Add(provider);
    }

    /// Removes a provider (its plugin unloading): pages opened after draw none of its gizmos.
    public static void Unregister(System.Action<GizmoRendererRegistry> provider) =>
        _ = Providers.Remove(provider);

    /// Every provider's renderers, into a page's registry.
    public static void AddTo(GizmoRendererRegistry registry)
    {
        foreach (System.Action<GizmoRendererRegistry> provider in Providers)
        {
            provider(registry);
        }
    }
}
