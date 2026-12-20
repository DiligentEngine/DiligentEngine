using Diligent.Core.Serialization;

using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.Core;

/// The editor level UI preferences, a settings section. UiScale multiplies the window's OS content
/// scale for the whole editor UI, layout, fonts and baked icons: an accessibility knob, and the way
/// to exercise the DPI path without a scaled monitor. The look's inputs sit beside it: the scheme,
/// the accent, the density and less motion.
///
/// The store is XML, so a field added later is [Appended] by its key: a file saved before it reads
/// with the field at its default, and the version stays (a bump would refuse those files).
[Serialized(1)]
public sealed partial class EditorUiSettings
{
    /// The range the slider offers and every clamp reads: 50%, a dense layout on a large monitor,
    /// up to 200%.
    public const float MinUiScale = 0.5f;

    public const float MaxUiScale = 2.0f;

    /// Clamped to [MinUiScale, MaxUiScale] on use.
    public float UiScale = 1.0f;

    /// Snapping a scene view to an axis (its orientation gizmo) turns it orthographic, and turning
    /// away turns it back.
    [Appended]
    public bool AutoOrthographic = true;

    /// "dark" or "light".
    [Appended]
    public string Scheme = "dark";

    /// A fill white text reads on, as #rrggbb (azure).
    [Appended]
    public string Accent = "#2f6fdf";

    /// "compact", "default" or "comfortable".
    [Appended]
    public string Density = "compact";

    /// What moves, still.
    [Appended]
    public bool ReduceMotion;

    /// How the editor's windows present: "vsync" (paced to the display), "mailbox" (uncapped,
    /// without tearing) or "immediate" (uncapped, tearing).
    [Appended]
    public string PresentMode = "vsync";

    /// The user's auto orthographic preference, on when there is no store or no section yet.
    public static bool AutoOrthographicViews(SettingsStore? user)
    {
        EditorUiSettings? ui = user?.Find<EditorUiSettings>();
        return (ui == null) || ui.AutoOrthographic;
    }
}
