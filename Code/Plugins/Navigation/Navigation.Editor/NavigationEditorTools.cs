using System;
using System.Runtime.CompilerServices;
using Diligent.Content;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.Editor.Mcp;
using Diligent.Editor.Scene;
using Diligent.Json;
using Diligent.Mcp;
using Diligent.Render;
using Diligent.Scenes;

namespace Navigation;

/// A zone's bake extents: the entity-oriented box of the component's half-extents. Read-only, as
/// the extents are edited in the inspector; drawn when the zone is selected.
public sealed class NavMeshZoneGizmoRenderer : IGizmoRenderer
{
    public Type ComponentType => typeof(NavMeshZoneComponent);

    public void Draw(object component, EntityHandle owner, GizmoContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        NavMeshZoneComponent zone = (NavMeshZoneComponent)component;
        Float4x4 world = ctx.Scene!.GetWorldMatrix(owner);
        ctx.Debug!.DrawTransformedBox(Float3.Zero - zone.Extents, zone.Extents, world,
            new Color(0.20f, 0.85f, 1.0f, 1.0f));
    }
}

/// What the navigation plugin adds to the scene editor: the zone's extents gizmo, the inspector's
/// Bake Navigation action, and the navigation_bake MCP tool on a scene page. The Editor part
/// registers each and takes it back as the plugin unloads.
public static class NavigationEditorTools
{
    /// The zone's gizmo, for GizmoRendererProviders.
    public static void AddGizmos(GizmoRendererRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);

        registry.Register(new NavMeshZoneGizmoRenderer());
    }

    /// The inspector's Bake Navigation action on a navigation zone.
    public static void RegisterInspectorExtras() =>
        InspectorExtrasRegistry.Register(typeof(NavMeshZoneComponent), AddBake);

    public static void RemoveInspectorExtras() =>
        InspectorExtrasRegistry.Remove(typeof(NavMeshZoneComponent));

    /// navigation_bake: the inspector's Bake Navigation button for an agent, which could author
    /// a zone but not bake it. Into `tools`, a server the editor's plugin services serve.
    public static void RegisterBakeTool(PluginToolTarget tools, EditorContext context)
    {
        ArgumentNullException.ThrowIfNull(tools);
        ArgumentNullException.ThrowIfNull(context);

        SchemaBuilder schema = new SchemaBuilder();
        _ = schema.Str("page", SceneMcpTools.PageArgument);
        _ = schema.Str("entity",
            "the zone's entity: a guid, a name or a slash path (default: the scene's only navigation zone)");
        _ = tools.RegisterTool("navigation_bake",
            "Bake a scene page's navigation zone, as the inspector's Bake Navigation button does: "
            + "collect the static geometry inside the zone's box (static, non-trigger rigid bodies "
            + "and terrain; render meshes are not read) and write the navmesh into the zone's "
            + "Navigation Zone asset (the zone component's `Zone`; assign one first, with "
            + "component_set). `entity` names the zone's entity; without it, the scene's only "
            + "zone. The scene is not changed; cook (asset_cook) for the game to see the new "
            + "navmesh. Refused while the page simulates. Returns {page, entity, asset, baked, "
            + "triangles, message}: baked false with the reason when nothing walkable came out.",
            schema.Build(), ToolAnnotations.Adjusts,
            (JsonValue arguments, JsonValue outResult, out string outError) =>
                Bake(context, arguments, outResult, out outError));
    }

    private static ToolOutcome Bake(EditorContext context, JsonValue arguments,
        JsonValue outResult, out string outError)
    {
        EditorPage? page = SceneMcpTools.ResolveScenePage(context, arguments, out outError);
        if (page == null)
        {
            return ToolOutcome.Failed;
        }

        ISceneEditorPage scenePage = (ISceneEditorPage)page;
        if (scenePage.IsSimulating)
        {
            outError = $"page '{page.Title}' is simulating: stop it (simulate_stop) before baking";
            return ToolOutcome.Failed;
        }

        if (context.Project == null)
        {
            outError = "no project is open";
            return ToolOutcome.Failed;
        }

        SceneEditContext edit = scenePage.EditContext;
        Scene scene = edit.Scene;
        NavMeshZoneComponentManager? zones = scene.GetSystem<NavMeshZoneComponentManager>();
        EntityHandle zoneEntity = EntityHandle.Invalid;
        if (arguments.Has("entity"))
        {
            if (!SceneMcpTools.ResolveEntity(page, edit, arguments, out Guid id, out outError))
            {
                return ToolOutcome.Failed;
            }

            zoneEntity = edit.Resolve(id);
            if ((zones == null) || Unsafe.IsNullRef(in zones.Get(zoneEntity)))
            {
                outError =
                    $"'{arguments.Get("entity")?.AsString()}' has no navigation zone component";
                return ToolOutcome.Failed;
            }
        }
        else
        {
            int count = 0;
            if (zones != null)
            {
                foreach (EntityHandle owner in zones.Owners)
                {
                    zoneEntity = owner;
                    ++count;
                }
            }

            if (count != 1)
            {
                outError =
                    $"page '{page.Title}' has {count} navigation zones: name one with `entity`";
                return ToolOutcome.Failed;
            }
        }

        ref readonly NavMeshZoneComponent zone = ref zones!.Get(zoneEntity);
        Instance? target = (zone.Zone.Id == Guid.Empty)
            ? null
            : context.Project.SourceDb?.GetInstance(zone.Zone.Id);
        if (target == null)
        {
            outError = "the zone has no Navigation Zone asset: create one (asset_create) and set "
                + "it as the zone component's `Zone` (component_set) before baking";
            return ToolOutcome.Failed;
        }

        scene.UpdateTransforms();
        BakeResult result = NavigationBake.BakeNavigationZone(scene, zoneEntity, target,
            NavigationEditorPreferences.ParallelBakeEnabled(context));
        outResult.Set("page", SceneMcpTools.PageJson(page));
        outResult.Set("entity",
            JsonValue.MakeString(scene.GetEntityId(zoneEntity).ToString("D")));
        outResult.Set("asset", JsonValue.MakeString(zone.Zone.Id.ToString("D")));
        outResult.Set("baked", JsonValue.MakeBool(result.Baked));
        outResult.Set("triangles", JsonValue.MakeNumber(result.TriangleCount));
        outResult.Set("message", JsonValue.MakeString(NavigationBake.DescribeBake(result)));
        return ToolOutcome.Answered;
    }

    private static void AddBake(InspectorExtras extras)
    {
        ArgumentNullException.ThrowIfNull(extras);

        extras.AddAction("Navigation", "Bake Navigation",
            "Bake the zone's static geometry (static bodies, terrain) into its Navigation Zone asset; cook to apply it.",
            () =>
            {
                EditorContext? context = extras.Context;
                SceneEditContext edit = extras.Edit;
                if (context == null)
                {
                    return;
                }

                if (context.Project == null)
                {
                    context.Notify(NoticeKind.Error, "No project is open.");
                    return;
                }

                NavMeshZoneComponentManager? zones =
                    edit.Scene.GetSystem<NavMeshZoneComponentManager>();
                if (zones == null)
                {
                    return;
                }

                foreach (Guid id in extras.Entities)
                {
                    EntityHandle entity = edit.Resolve(id);
                    if (!entity.IsAssigned)
                    {
                        continue;
                    }

                    ref readonly NavMeshZoneComponent zone = ref zones.Get(entity);
                    if (Unsafe.IsNullRef(in zone))
                    {
                        continue;
                    }

                    Instance? target = (zone.Zone.Id == Guid.Empty)
                        ? null
                        : context.Project.SourceDb?.GetInstance(zone.Zone.Id);
                    if (target == null)
                    {
                        context.Notify(NoticeKind.Warning,
                            "Assign a Navigation Zone asset to this zone before baking.");
                        continue;
                    }

                    BakeResult result = NavigationBake.BakeNavigationZone(edit.Scene, entity,
                        target, NavigationEditorPreferences.ParallelBakeEnabled(context));
                    context.Notify(result.Baked ? NoticeKind.Success : NoticeKind.Warning,
                        NavigationBake.DescribeBake(result));
                }
            });
    }
}
