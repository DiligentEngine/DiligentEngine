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
