using System;
using System.Collections.Generic;
using Diligent.Physics;
using Diligent.Physics.Resource;
using Diligent.Render;
using Diligent.Scenes;

namespace Diligent.Editor.Scene;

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
