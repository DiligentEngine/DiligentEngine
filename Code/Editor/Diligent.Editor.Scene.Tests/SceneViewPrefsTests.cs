using System;
using System.Text;
using Diligent.Core;
using Diligent.Core.IO;
using Diligent.Core.Serialization;
using Xunit;
using static Diligent.Xml.Serialization.XmlFormat;
using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.Scene.Tests;

public class SceneViewPrefsTests
{
    [Fact]
    public void ThePerSceneViewStateRoundTripsThroughTheSettingsStore()
    {
        SceneEditorSerializables.Register();
        Guid sceneA = new Guid(1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2);
        Guid sceneB = new Guid(3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 4);

        SettingsStore store = new SettingsStore();

        // No entry yet: the caller's fallback (the page's current state) comes back untouched.
        SceneOverlaySettings fb = new SceneOverlaySettings(true, false);
        Assert.True(SceneViewPrefs.Load(store, sceneA, fb).ShowGrid);
        Assert.False(SceneViewPrefs.Load(store, sceneA, fb).ShowLodOverlay);

        // Upsert two scenes with different state; a nil guid or null store is a no-op.
        Assert.True(SceneViewPrefs.Save(store, sceneA, new SceneOverlaySettings(false, true, true)));
        Assert.True(SceneViewPrefs.Save(store, sceneB, new SceneOverlaySettings(true, false)));
        Assert.False(SceneViewPrefs.Save(store, Guid.Empty,
            new SceneOverlaySettings(false, false)));
        Assert.False(SceneViewPrefs.Save(null, sceneA, new SceneOverlaySettings(false, false)));

        // Each scene keeps its OWN state; the fallback is ignored once saved.
        Assert.False(SceneViewPrefs.Load(store, sceneA, fb).ShowGrid);
        Assert.True(SceneViewPrefs.Load(store, sceneA, fb).ShowLodOverlay);
        Assert.True(SceneViewPrefs.Load(store, sceneA, fb).ShowColliders);
        Assert.True(SceneViewPrefs.Load(store, sceneB, fb).ShowGrid);
        Assert.False(SceneViewPrefs.Load(store, sceneB, fb).ShowLodOverlay);

        // A second save of the same scene updates in place.
        Assert.True(SceneViewPrefs.Save(store, sceneA, new SceneOverlaySettings(true, true)));
        Assert.Equal(2, store.Section<SceneViewSettings>().Prefs.Count);

        // Persist as XML, the file the app writes, and reload: the state survives.
        SerializerFactory factory = XmlSerializerFactory();
        MemoryStream buffer = new MemoryStream();
        Assert.True(store.Save(buffer, factory).IsOk);
        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);

        SettingsStore loaded = new SettingsStore();
        Assert.True(loaded.Load(buffer, factory).IsOk);
        Assert.True(SceneViewPrefs.Load(loaded, sceneA, fb).ShowGrid);
        Assert.True(SceneViewPrefs.Load(loaded, sceneA, fb).ShowLodOverlay);
        Assert.True(SceneViewPrefs.Load(loaded, sceneB, fb).ShowGrid);
        Assert.False(SceneViewPrefs.Load(loaded, sceneB, fb).ShowLodOverlay);
    }

    [Fact]
    public void TheCameraAndSelectionRoundTripAndLeaveTheTogglesAlone()
    {
        SceneEditorSerializables.Register();
        Guid scene = new Guid(5, 0, 0, 0, 0, 0, 0, 0, 0, 0, 6);
        Guid entityA = new Guid(7, 0, 0, 0, 0, 0, 0, 0, 0, 0, 8);
        Guid entityB = new Guid(9, 0, 0, 0, 0, 0, 0, 0, 0, 0, 10);

        SettingsStore store = new SettingsStore();

        // Nothing saved: no entry at all, so the page keeps its default framing.
        Assert.Null(SceneViewPrefs.Find(store, scene));
        Assert.False(SceneViewPrefs.SaveView(null, scene, new SceneViewCamera(), []));
        Assert.False(SceneViewPrefs.SaveView(store, Guid.Empty, new SceneViewCamera(), []));

        Assert.True(SceneViewPrefs.Save(store, scene, new SceneOverlaySettings(false, true, true)));

        // An entry with toggles but no camera still reads as unframed.
        Assert.False(SceneViewPrefs.Find(store, scene)!.HasCamera);

        Guid[] selection = [entityA, entityB];
        Assert.True(SceneViewPrefs.SaveView(store, scene, new SceneViewCamera
        {
            Position = new Float3(1.0f, 2.0f, 3.0f),
            Yaw = 0.5f,
            Pitch = -0.25f,
            FocusDistance = 7.5f,
            Orthographic = true,
        }, selection));

        MemoryStream buffer = new MemoryStream();
        SerializerFactory factory = XmlSerializerFactory();
        Assert.True(store.Save(buffer, factory).IsOk);
        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);

        SettingsStore loaded = new SettingsStore();
        Assert.True(loaded.Load(buffer, factory).IsOk);

        SceneViewPref? pref = SceneViewPrefs.Find(loaded, scene);
        Assert.NotNull(pref);
        Assert.True(pref.HasCamera);
        Assert.Equal(new Float3(1.0f, 2.0f, 3.0f), pref.Camera.Position);
        Assert.Equal(0.5f, pref.Camera.Yaw);
        Assert.Equal(-0.25f, pref.Camera.Pitch);
        Assert.Equal(7.5f, pref.Camera.FocusDistance);
        Assert.True(pref.Camera.Orthographic, "the projection comes back with the framing");
        Assert.Equal(2, pref.Selection.Count);
        Assert.Equal(entityA, pref.Selection[0]);
        Assert.Equal(entityB, pref.Selection[1]);

        // Saving the view never resurrects a toggle default, and the toggles never clear it.
        Assert.False(pref.ShowGrid);
        Assert.True(pref.ShowLodOverlay);
        Assert.True(pref.ShowColliders);
        Assert.True(SceneViewPrefs.Save(loaded, scene,
            new SceneOverlaySettings(true, false, false)));
        Assert.True(SceneViewPrefs.Find(loaded, scene)!.HasCamera);
        Assert.Equal(2, SceneViewPrefs.Find(loaded, scene)!.Selection.Count);
    }

    /// The page's split positions: saved with the camera by a closing page, restored on reopen,
    /// per scene; a file saved before the split keys existed still loads, with its camera and no
    /// splits (the page keeps its own).
    [Fact]
    public void TheSplitPositionsRoundTripPerSceneAndAnOlderFileLoads()
    {
        SceneEditorSerializables.Register();
        Guid sceneA = new Guid(11, 0, 0, 0, 0, 0, 0, 0, 0, 0, 12);
        Guid sceneB = new Guid(13, 0, 0, 0, 0, 0, 0, 0, 0, 0, 14);

        SettingsStore store = new SettingsStore();
        Assert.True(SceneViewPrefs.SaveView(store, sceneA, new SceneViewCamera
        {
            Position = new Float3(1.0f, 2.0f, 3.0f),
            Yaw = 0.75f,
            FocusDistance = 5.0f,
        }, [], new SceneViewSplits(0.31f, 0.64f, 0.55f)));

        Assert.True(SceneViewPrefs.SaveView(store, sceneB, new SceneViewCamera
        {
            FocusDistance = 5.0f,
        }, []));

        // The grid's plane and style, per scene, saved with the toggles.
        SceneOverlaySettings gridState = new SceneOverlaySettings
        {
            GridPlane = GridPlane.YZ,
            GridLines = true,
        };

        Assert.True(SceneViewPrefs.Save(store, sceneA, gridState));

        MemoryStream buffer = new MemoryStream();
        SerializerFactory factory = XmlSerializerFactory();
        Assert.True(store.Save(buffer, factory).IsOk);

        string saved = Encoding.UTF8.GetString(buffer.Bytes);
        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);

        SettingsStore loaded = new SettingsStore();
        Assert.True(loaded.Load(buffer, factory).IsOk);

        SceneViewPref? splits = SceneViewPrefs.Find(loaded, sceneA);
        Assert.NotNull(splits);
        Assert.True(splits.HasSplits);
        Assert.Equal(0.31f, splits.Splits.Hierarchy);
        Assert.Equal(0.64f, splits.Splits.Inspector);
        Assert.Equal(0.55f, splits.Splits.BottomDock);
        Assert.Equal(0.75f, splits.Camera.Yaw);
        Assert.False(SceneViewPrefs.Find(loaded, sceneB)!.HasSplits, "that page saved no splits");

        SceneOverlaySettings gridBack = SceneViewPrefs.Load(loaded, sceneA,
            new SceneOverlaySettings());
        Assert.Equal(GridPlane.YZ, gridBack.GridPlane);
        Assert.True(gridBack.GridLines);
        Assert.Equal(GridPlane.XZ,
            SceneViewPrefs.Load(loaded, sceneB, new SceneOverlaySettings()).GridPlane);

        // The same file with every split line removed: what a version 4 file saved before them is.
        StringBuilder older = new StringBuilder();
        foreach (string line in saved.Split('\n'))
        {
            if (!line.Contains("plit", StringComparison.OrdinalIgnoreCase)
                && !line.Contains("gridPlane", StringComparison.OrdinalIgnoreCase)
                && !line.Contains("gridLines", StringComparison.OrdinalIgnoreCase))
            {
                _ = older.Append(line).Append('\n');
            }
        }

        Assert.True(older.Length < saved.Length, "the split keys were there, and are gone");

        MemoryStream oldFile = new MemoryStream();
        _ = oldFile.Write(Encoding.UTF8.GetBytes(older.ToString()));
        _ = oldFile.Seek(0, System.IO.SeekOrigin.Begin);

        SettingsStore fromOld = new SettingsStore();
        Assert.True(fromOld.Load(oldFile, factory).IsOk);

        SceneViewPref? oldPref = SceneViewPrefs.Find(fromOld, sceneA);
        Assert.NotNull(oldPref);
        Assert.False(oldPref.HasSplits);
        Assert.True(oldPref.HasCamera);
        Assert.Equal(0.75f, oldPref.Camera.Yaw);

        // The ground, the shader grid.
        Assert.Equal(GridPlane.XZ, oldPref.State.GridPlane);
        Assert.False(oldPref.State.GridLines);
    }

    /// The entity origin crosses: off by default, and an on choice survives per scene while its
    /// siblings stay put.
    [Fact]
    public void TheMarkerToggleDefaultsOffAndSurvivesPerScene()
    {
        SceneEditorSerializables.Register();
        Guid sceneA = new Guid(11, 0, 0, 0, 0, 0, 0, 0, 0, 0, 12);
        Guid sceneB = new Guid(13, 0, 0, 0, 0, 0, 0, 0, 0, 0, 14);

        SceneOverlaySettings fb = new SceneOverlaySettings();
        Assert.False(fb.ShowMarkers);

        // A pref read from a file without the key (before version 3) keeps the field's default.
        Assert.False(new SceneViewPref().ShowMarkers);

        SettingsStore store = new SettingsStore();
        Assert.False(SceneViewPrefs.Load(store, sceneA, fb).ShowMarkers);
        Assert.True(SceneViewPrefs.Save(store, sceneA,
            new SceneOverlaySettings(true, true, true, true)));
        Assert.True(SceneViewPrefs.Save(store, sceneB, new SceneOverlaySettings(true, false)));

        MemoryStream buffer = new MemoryStream();
        SerializerFactory factory = XmlSerializerFactory();
        Assert.True(store.Save(buffer, factory).IsOk);
        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);

        SettingsStore loaded = new SettingsStore();
        Assert.True(loaded.Load(buffer, factory).IsOk);

        Assert.True(SceneViewPrefs.Load(loaded, sceneA, fb).ShowMarkers,
            "a saved on round-trips");
        Assert.True(SceneViewPrefs.Load(loaded, sceneA, fb).ShowColliders);

        // Untouched: the default.
        Assert.False(SceneViewPrefs.Load(loaded, sceneB, fb).ShowMarkers);
    }

    /// The frame rate readout: off by default, round tripping per scene beside its siblings.
    [Fact]
    public void TheFpsToggleDefaultsOffAndSurvivesPerScene()
    {
        SceneEditorSerializables.Register();
        Guid sceneA = new Guid(15, 0, 0, 0, 0, 0, 0, 0, 0, 0, 16);
        Guid sceneB = new Guid(17, 0, 0, 0, 0, 0, 0, 0, 0, 0, 18);

        SceneOverlaySettings fb = new SceneOverlaySettings();
        Assert.False(fb.ShowFps);

        SettingsStore store = new SettingsStore();
        Assert.True(SceneViewPrefs.Save(store, sceneA,
            new SceneOverlaySettings(true, true, true, false, true)));
        Assert.True(SceneViewPrefs.Save(store, sceneB, new SceneOverlaySettings(true, false)));

        MemoryStream buffer = new MemoryStream();
        SerializerFactory factory = XmlSerializerFactory();
        Assert.True(store.Save(buffer, factory).IsOk);
        _ = buffer.Seek(0, System.IO.SeekOrigin.Begin);

        SettingsStore loaded = new SettingsStore();
        Assert.True(loaded.Load(buffer, factory).IsOk);

        Assert.True(SceneViewPrefs.Load(loaded, sceneA, fb).ShowFps);

        // Siblings intact.
        Assert.False(SceneViewPrefs.Load(loaded, sceneA, fb).ShowMarkers);
        Assert.False(SceneViewPrefs.Load(loaded, sceneB, fb).ShowFps);
    }

    /// The readout itself: a window with no frames says so rather than dividing by nought.
    [Fact]
    public void TheFrameRateTextReadsTheWindowsRateAndMeanFrameTime()
    {
        Assert.Equal("-- fps", FrameRateOverlay.Text(0.0, 0));
        Assert.Equal("-- fps", FrameRateOverlay.Text(0.5, 0));
        Assert.Equal("60 fps  16.7 ms", FrameRateOverlay.Text(0.5, 30));
        Assert.Equal("144 fps  6.9 ms", FrameRateOverlay.Text(1.0, 144));
        Assert.Equal("24 fps  41.7 ms", FrameRateOverlay.Text(0.5, 12));
    }
}
