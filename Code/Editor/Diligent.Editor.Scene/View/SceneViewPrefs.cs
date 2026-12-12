using System;
using Diligent.Core;
using Diligent.Scenes;
using static Diligent.Core.Serialization.Serializing;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.Scene;

/// Reading and upserting a scene's view state in a settings store.
public static class SceneViewPrefs
{
    /// The stored pref for `scene`, or null when nothing was saved, the store is absent, or the
    /// scene has no identity yet.
    public static SceneViewPref? Find(SettingsStore? store, Guid scene)
    {
        if ((store == null) || (scene == Guid.Empty))
        {
            return null;
        }

        SceneViewSettings? section = store.Find<SceneViewSettings>();
        if (section != null)
        {
            foreach (SceneViewPref pref in section.Prefs)
            {
                if (pref.Scene == scene)
                {
                    return pref;
                }
            }
        }

        return null;
    }

    /// The stored state for `scene`, or `fallback` (the page's current state) when nothing was
    /// saved, the store is absent, or the scene has no identity yet.
    public static SceneOverlaySettings Load(SettingsStore? store, Guid scene,
        SceneOverlaySettings fallback)
    {
        SceneViewPref? pref = Find(store, scene);
        return (pref != null) ? pref.State : fallback;
    }

    /// Upserts `scene`'s state; false, nothing written, for a null store or a nil scene.
    public static bool Save(SettingsStore? store, Guid scene, SceneOverlaySettings state)
    {
        SceneViewPref? pref = Upsert(store, scene);
        if (pref == null)
        {
            return false;
        }

        pref.Set(scene, state);
        store!.MarkChanged<SceneViewSettings>();
        return true;
    }

    /// Upserts `scene`'s camera, selection and, when given, the page's split positions, leaving the
    /// view toggles alone.
    ///
    /// Written when a page closes, so the next open comes back where the scene was left.
    public static bool SaveView(SettingsStore? store, Guid scene, SceneViewCamera camera,
        ReadOnlySpan<Guid> selection, SceneViewSplits? splits = null,
        Float2? toolPanelPlace = null)
    {
        SceneViewPref? pref = Upsert(store, scene);
        if (pref == null)
        {
            return false;
        }

        pref.Scene = scene;
        pref.HasCamera = true;
        pref.Camera = camera;
        pref.Selection.Clear();
        foreach (Guid id in selection)
        {
            pref.Selection.Add(id);
        }

        if (splits.HasValue)
        {
            pref.HasSplits = true;
            pref.Splits = splits.Value;
        }

        pref.HasToolPanelPlace = toolPanelPlace.HasValue;
        pref.ToolPanelPlace = toolPanelPlace ?? new Float2(0.0f, 0.0f);
        store!.MarkChanged<SceneViewSettings>();
        return true;
    }

    /// The entry for `scene`, made if the section has none; null for a null store or a nil scene.
    /// The caller marks the section changed once it has written.
    private static SceneViewPref? Upsert(SettingsStore? store, Guid scene)
    {
        if ((store == null) || (scene == Guid.Empty))
        {
            return null;
        }

        SceneViewSettings section = store.Section<SceneViewSettings>();
        foreach (SceneViewPref pref in section.Prefs)
        {
            if (pref.Scene == scene)
            {
                return pref;
            }
        }

        SceneViewPref made = new SceneViewPref
        {
            Scene = scene,
        };

        section.Prefs.Add(made);
        return made;
    }
}
