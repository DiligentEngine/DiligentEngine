using System;
using System.Diagnostics.CodeAnalysis;
using Diligent.Content;
using Diligent.Core;
using Diligent.Editor.Core;
using Diligent.Resource;
using Diligent.Scenes.Resource;
using static Diligent.Core.Math;

namespace Diligent.Editor.Scene;

/// A scene document into a live scene, as the editor opens one: the document read, its resource
/// references bound to their cooked products (asynchronously: the content pops in over the next
/// frames, never stalling the UI thread), and its prefab instances respawned from the source
/// database (the edited payloads, not the cooked ones) and bound in turn. The scene page opens its
/// scene this way, and a profile page's preview loads the scene it previews on the same way, so
/// both show a scene alike.
public static class SceneLoading
{
    /// Loads `instance` (a scene document) into `scene`. NotFound for a scene with no stream yet (a
    /// new scene); another error when the document does not read.
    [RequiresUnreferencedCode("Reads a scene document's components by reflection.")]
    public static Result LoadEditorScene(EditorContext context, Instance instance,
        Diligent.Scenes.Scene scene)
    {
        ArgumentNullException.ThrowIfNull(context);

        Result loaded = SceneStorage.LoadScene(instance, scene);
        if (loaded.IsOk)
        {
            ResolveAll(context, scene);
        }

        return loaded;
    }

    /// Binds the scene's references on the async path, spawns any parked prefab instances from the
    /// source database, and binds what they brought.
    [RequiresUnreferencedCode("Resolves a scene's references by reflection.")]
    public static void ResolveAll(EditorContext context, Diligent.Scenes.Scene scene)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(scene);

        ResourceManager? resources = context.Resources;
        if (resources != null)
        {
            using AsyncBindScope async = new AsyncBindScope(resources);
            SceneResolve.ResolveSceneResources(scene, resources);
        }

        if ((scene.PendingPrefabInstanceCount > 0) && (context.Project != null))
        {
            ScenePrefabs.ResolveScenePrefabs(scene, ProjectPrefabResolver(context));
            if (resources != null)
            {
                using AsyncBindScope async = new AsyncBindScope(resources);
                SceneResolve.ResolveSceneResources(scene, resources);
            }
        }
    }

    /// The world bounds of everything the scene's systems measure (meshes, colliders), merged;
    /// false when nothing has a size. What a view frames to show the whole scene.
    public static bool SceneWorldBounds(Diligent.Scenes.Scene scene, out AABB outBounds)
    {
        ArgumentNullException.ThrowIfNull(scene);

        AABB bounds = new AABB();
        bool any = false;
        scene.ForEachEntity(entity =>
        {
            if (!scene.EntityWorldBounds(entity, out AABB part))
            {
                return;
            }

            bounds = any ? Merge(bounds, part) : part;
            any = true;
        });

        outBounds = bounds;
        return any;
    }

    /// A prefab payload resolver over the project's source database.
    public static ScenePrefabs.PayloadResolver ProjectPrefabResolver(EditorContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        return prefabId =>
        {
            Instance? prefab = context.Project?.SourceDb.GetInstance(prefabId);
            return prefab?.ReadData("scene");
        };
    }
}
