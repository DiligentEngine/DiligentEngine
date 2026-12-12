using System;
using System.Collections.Generic;
using Diligent.Core;
using Diligent.Core.Serialization;
using Diligent.Scenes;
using static Diligent.Core.Serialization.Serializing;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.Scene;

/// The per scene view toggles a scene page keeps: what the viewport overlays.
public struct SceneOverlaySettings
{
    public bool ShowGrid = true;
    public bool ShowLodOverlay;

    /// Edit time physics collider wireframes.
    public bool ShowColliders;

    /// The origin cross on every entity. Off by default: the viewport shows the scene, and the
    /// selected entity keeps its own cross; the Overlays menu turns them on.
    public bool ShowMarkers;

    /// The HUD's stats: the frame rate in the viewport's top end.
    public bool ShowFps;

    /// The plane the grid lies on.
    public GridPlane GridPlane = GridPlane.XZ;

    /// Debug lines instead of the shader grid, kept to compare the two.
    public bool GridLines;

    public SceneOverlaySettings()
    {
    }

    public SceneOverlaySettings(bool showGrid, bool showLodOverlay, bool showColliders = false,
        bool showMarkers = false, bool showFps = false)
    {
        ShowGrid = showGrid;
        ShowLodOverlay = showLodOverlay;
        ShowColliders = showColliders;
        ShowMarkers = showMarkers;
        ShowFps = showFps;
    }
}

/// Where a scene page's editor camera stood, as much of it as is worth storing.
///
/// The camera itself is a live object with input state; this is the orbit framing, which is all a
/// reopened page needs to come back where it was left.
public struct SceneViewCamera
{
    public Float3 Position = Float3.Zero;
    public float Yaw;
    public float Pitch;
    public float FocusDistance = 12.0f;

    /// Whether the view draws without perspective.
    public bool Orthographic;

    public SceneViewCamera()
    {
    }
}

/// What the camera preview should do this frame.
public struct CameraPreviewResolution
{
    /// The camera entity to preview; unassigned for none.
    public EntityHandle Target = EntityHandle.Invalid;

    /// Whether the preview renders this frame.
    public bool Visible;

    /// The caller should clear its pin: the pinned entity went stale.
    public bool Unpin;

    public CameraPreviewResolution()
    {
    }

    public CameraPreviewResolution(EntityHandle target, bool visible, bool unpin)
    {
        Target = target;
        Visible = visible;
        Unpin = unpin;
    }
}

/// A scene page's split positions: hierarchy | the rest, viewport column | inspector, and
/// viewport / bottom dock. The defaults are the page's own.
public struct SceneViewSplits
{
    public float Hierarchy = 0.2f;
    public float Inspector = 0.72f;
    public float BottomDock = 0.72f;

    public SceneViewSplits()
    {
    }

    public SceneViewSplits(float hierarchy, float inspector, float bottomDock)
    {
        Hierarchy = hierarchy;
        Inspector = inspector;
        BottomDock = bottomDock;
    }
}

/// One scene's stored view state, keyed by the scene asset's guid.
///
/// Version 2 adds the editor CAMERA and the entity SELECTION, so a scene reopens where it was left
/// rather than at the default framing with nothing picked; version 3 adds the entity marker toggle,
/// version 4 the frame rate readout and, appended to it, the page's split positions (a version 4
/// file saved before them reads none), then the grid's plane, the camera's projection and where the
/// tool panel was moved the same way. An older file is read by the gates below and re-saved at the
/// current version.
///
/// HAND WRITTEN rather than generated: the body has to branch on the stored version, which a field
/// walk cannot.
public sealed class SceneViewPref : ISerializable
{
    /// The same identity the generated attribute would have emitted, from the qualified name.
    public static readonly ulong TypeIdValue = TypeId.Of("Diligent.Editor.Scene.SceneViewPref");

    public const uint DataVersion = 4;

    /// The oldest layout the reader below still understands.
    public const uint MinReadDataVersion = 1;

    public Guid Scene;
    public bool ShowGrid = true;
    public bool ShowLodOverlay;
    public bool ShowColliders;

    /// Off unless saved on: a file from before version 3, without the key, reads the default.
    public bool ShowMarkers;
    public bool ShowFps;

    /// The grid's plane (GridPlane: 0 XZ, 1 XY, 2 YZ) and whether it draws as debug lines.
    public byte GridPlaneIndex;
    public bool GridLines;

    /// False until a page has saved one; the camera then keeps its default framing.
    public bool HasCamera;
    public SceneViewCamera Camera = new SceneViewCamera();

    /// False until a page has saved them; the page's own split defaults then stand.
    public bool HasSplits;
    public SceneViewSplits Splits = new SceneViewSplits();

    /// Where the tool panel was moved to in the viewport: its top start corner, in pixels from the
    /// viewport's; HasToolPanelPlace false while it sits in its zone under the chips.
    public bool HasToolPanelPlace;
    public Float2 ToolPanelPlace = new Float2(0.0f, 0.0f);

    /// The entities selected at close, by PERSISTENT id. One the scene no longer has is dropped on
    /// restore rather than failing the load.
    public List<Guid> Selection { get; } = [];

    public SceneOverlaySettings State
    {
        get
        {
            SceneOverlaySettings state = new SceneOverlaySettings(ShowGrid, ShowLodOverlay,
                ShowColliders, ShowMarkers, ShowFps)
            {
                GridPlane = (GridPlaneIndex <= (byte)GridPlane.YZ)
                    ? (GridPlane)GridPlaneIndex
                    : GridPlane.XZ,
                GridLines = GridLines,
            };

            return state;
        }
    }

    public void Set(Guid scene, SceneOverlaySettings state)
    {
        Scene = scene;
        ShowGrid = state.ShowGrid;
        ShowLodOverlay = state.ShowLodOverlay;
        ShowColliders = state.ShowColliders;
        ShowMarkers = state.ShowMarkers;
        ShowFps = state.ShowFps;
        GridPlaneIndex = (byte)state.GridPlane;
        GridLines = state.GridLines;
    }

    public void Serialize(ISerializer ar)
    {
        ArgumentNullException.ThrowIfNull(ar);

        VersionedPayload.Begin(ar, TypeIdValue, DataVersion, MinReadDataVersion);
        ar.BeginObject();

        SerializeValue(ar, "scene", ref Scene);
        SerializeValue(ar, "showGrid", ref ShowGrid);
        SerializeValue(ar, "showLodOverlay", ref ShowLodOverlay);
        SerializeValue(ar, "showColliders", ref ShowColliders);

        // The version 2 keys. A keyed reader FAILS a section on a missing key, so a version 1 file
        // must never be asked for them.
        if (ar.Version >= 2)
        {
            SerializeValue(ar, "hasCamera", ref HasCamera);
            ar.Key("cameraPosition");
            Serializing.Serialize(ar, ref Camera.Position);
            SerializeValue(ar, "cameraYaw", ref Camera.Yaw);
            SerializeValue(ar, "cameraPitch", ref Camera.Pitch);
            SerializeValue(ar, "cameraFocusDistance", ref Camera.FocusDistance);
            ar.Key("selection");
            SerializeList(ar, Selection);
        }

        if (ar.Version >= 3)
        {
            SerializeValue(ar, "showMarkers", ref ShowMarkers);
        }

        if (ar.Version >= 4)
        {
            SerializeValue(ar, "showFps", ref ShowFps);

            // Appended keys: a file saved before them still loads, with the defaults.
            if ((ar.Mode != SerializeMode.Read) || ar.HasKey("hasSplits"))
            {
                SerializeValue(ar, "hasSplits", ref HasSplits);
                SerializeValue(ar, "hierarchySplit", ref Splits.Hierarchy);
                SerializeValue(ar, "inspectorSplit", ref Splits.Inspector);
                SerializeValue(ar, "bottomDockSplit", ref Splits.BottomDock);
            }

            if ((ar.Mode != SerializeMode.Read) || ar.HasKey("gridPlane"))
            {
                SerializeValue(ar, "gridPlane", ref GridPlaneIndex);
                SerializeValue(ar, "gridLines", ref GridLines);
            }

            if ((ar.Mode != SerializeMode.Read) || ar.HasKey("cameraOrthographic"))
            {
                SerializeValue(ar, "cameraOrthographic", ref Camera.Orthographic);
            }

            if ((ar.Mode != SerializeMode.Read) || ar.HasKey("hasToolPanelPlace"))
            {
                SerializeValue(ar, "hasToolPanelPlace", ref HasToolPanelPlace);
                ar.Key("toolPanelPlace");
                Serializing.Serialize(ar, ref ToolPanelPlace);
            }
        }

        ar.EndObject();
        VersionedPayload.End(ar);
    }
}

/// The settings section holding every scene's view state, one entry per scene edited.
[Serialized(3)]
public sealed partial class SceneViewSettings
{
    public List<SceneViewPref> Prefs = [];
}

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
