using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Diligent.Content;
using Diligent.Core;
using Diligent.Editor.Camera;
using Diligent.Editor.Core;
using Diligent.Resource;
using Diligent.Scenes.Resource;
using static Diligent.Core.Math;
using SettingsStore = Diligent.Settings.Settings;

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

/// The page's three panes' shares of its width.
public struct ScenePaneWeights
{
    public float Hierarchy = 0.2f;
    public float Viewport = 0.56f;
    public float Inspector = 0.24f;

    public ScenePaneWeights()
    {
    }

    public ScenePaneWeights(float hierarchy, float viewport, float inspector)
    {
        Hierarchy = hierarchy;
        Viewport = viewport;
        Inspector = inspector;
    }
}

// Where a scene was left, kept per scene in the project's editor settings (SceneViewPref): the
// overlays, the camera, the selection and the page's panes. The page reads it when it opens and
// writes the whole of it on a toggle and when it closes, so saving one part never brings back
// another's default. A scene with no saved view is shown whole (FrameWhole), as its thumbnail shows
// it. The panes are one splitter of three on the GUI (hierarchy, viewport, inspector) where the
// prefs keep the old page's nested ratios (hierarchy | the rest, then viewport | inspector), so the
// weights convert both ways and the prefs' format stands; the bottom dock's ratio is kept as it
// was.
public static class SceneViewState
{
    /// Places `camera` to show `bounds` (a scene's: SceneLoading.SceneWorldBounds) whole: in
    /// perspective, 30 degrees above the ground and turned a little, far enough back for its field
    /// of view to hold them. A shot of the place more than a plan of it. The near plane is left as
    /// it is: the page's camera keeps it all session, and one pushed out to the scene's front
    /// clipped everything nearer than metres once the view zoomed in. False, the camera untouched,
    /// when there are no bounds.
    public static bool FrameWhole(AABB bounds, EditorCamera camera)
    {
        ArgumentNullException.ThrowIfNull(camera);

        if (!bounds.IsValid())
        {
            return false;
        }

        Float3 center = bounds.Center();
        float radius = System.Math.Max(Length(bounds.Extents()), 0.05f);
        camera.SetOrthographic(false);
        camera.Yaw = 0.6f;
        camera.Pitch = -0.52f;

        float distance = radius / System.MathF.Sin(0.5f * camera.FovY);
        camera.Position = center - (camera.Forward * distance);

        // An orbit turns about the scene's middle.
        camera.FocusDistance = distance;
        camera.FarZ = System.Math.Max(camera.FarZ, distance + (2.0f * radius));
        return true;
    }

    /// The weights from the prefs' nested ratios: `hierarchy` of the whole, then `inspector` (the
    /// viewport's share) of the rest.
    public static ScenePaneWeights WeightsFromSplits(float hierarchy, float inspector)
    {
        float h = System.Math.Clamp(hierarchy, 0.0f, 1.0f);
        float i = System.Math.Clamp(inspector, 0.0f, 1.0f);
        return new ScenePaneWeights(h, (1.0f - h) * i, (1.0f - h) * (1.0f - i));
    }

    /// The prefs' nested ratios from the weights (any scale).
    public static void SplitsFromWeights(ScenePaneWeights weights, out float hierarchy,
        out float inspector)
    {
        float total = weights.Hierarchy + weights.Viewport + weights.Inspector;
        hierarchy = (total > 0.0f) ? (weights.Hierarchy / total) : 0.2f;
        float rest = weights.Viewport + weights.Inspector;
        inspector = (rest > 0.0f) ? (weights.Viewport / rest) : 0.72f;
    }

    /// This scene's overlays as saved; `current` where nothing is (an unsaved scene, a nil id).
    public static SceneOverlaySettings LoadOverlays(SettingsStore? store, Guid scene,
        SceneOverlaySettings current) => SceneViewPrefs.Load(store, scene, current);

    /// The whole pref as the page has it now: the overlays, the camera, the selection, where the
    /// tool panel was moved (null: under the chips) and, when given, the panes. False, nothing
    /// written, for a null store or a nil scene.
    public static bool Save(SettingsStore? store, Guid scene, SceneOverlaySettings overlays,
        EditorCamera camera, ScenePaneWeights? panes, ReadOnlySpan<Guid> selection,
        Float2? toolPanelPlace = null)
    {
        ArgumentNullException.ThrowIfNull(camera);

        if (!SceneViewPrefs.Save(store, scene, overlays))
        {
            return false;
        }

        SceneViewSplits? splits = null;
        if (panes.HasValue)
        {
            // The bottom dock's ratio as it was: the GUI page has no dock yet.
            SceneViewPref? stored = SceneViewPrefs.Find(store, scene);
            SceneViewSplits kept = ((stored != null) && stored.HasSplits)
                ? stored.Splits
                : new SceneViewSplits();
            SplitsFromWeights(panes.Value, out kept.Hierarchy, out kept.Inspector);
            splits = kept;
        }

        SceneViewCamera view = new SceneViewCamera
        {
            Position = camera.Position,
            Yaw = camera.Yaw,
            Pitch = camera.Pitch,
            FocusDistance = camera.FocusDistance,
            Orthographic = camera.Orthographic,
        };

        return SceneViewPrefs.SaveView(store, scene, view, selection, splits, toolPanelPlace);
    }

    /// The camera where the pref left it; false when no page saved one (the caller's framing
    /// stands).
    public static bool RestoreCamera(SceneViewPref? pref, EditorCamera camera)
    {
        ArgumentNullException.ThrowIfNull(camera);

        if ((pref == null) || !pref.HasCamera)
        {
            return false;
        }

        camera.Position = pref.Camera.Position;
        camera.Yaw = pref.Camera.Yaw;
        camera.Pitch = pref.Camera.Pitch;
        camera.FocusDistance = pref.Camera.FocusDistance;
        camera.SetOrthographic(pref.Camera.Orthographic);
        return true;
    }

    /// The saved selection's ids still in `scene`, appended to `outLive`: one deleted since, or
    /// spawned by a Simulate and selected at close, never comes back as a ghost.
    public static void LiveSelection(SceneViewPref? pref, Diligent.Scenes.Scene scene,
        List<Guid> outLive)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(outLive);

        if (pref == null)
        {
            return;
        }

        foreach (Guid id in pref.Selection)
        {
            if (scene.FindEntity(id).IsAssigned)
            {
                outLive.Add(id);
            }
        }
    }
}
