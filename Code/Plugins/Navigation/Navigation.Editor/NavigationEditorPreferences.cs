using System;
using Diligent.Editor.Core;
using SettingsStore = Diligent.Settings.Settings;

namespace Navigation;

/// The Preferences contribution and the live toggle values.
public static class NavigationEditorPreferences
{
    public const string Category = "Navigation";

    /// Registers the Navigation category into the Preferences dialog; the Editor part's load.
    public static void Register(EditorContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        // An idempotent belt for odd boot orders.
        NavigationEditorSerializables.RegisterAll();

        EditorSettingsContribution contribution = new EditorSettingsContribution(Category);
        contribution.Bools.Add(new EditorSettingsBoolField("Parallel navmesh bake",
            "Bake navmesh tiles across worker threads. The output is byte-identical either way - this only trades bake latency.",
            () => ParallelBakeEnabled(context),
            value =>
            {
                SettingsStore? store = context.UserEditorSettings;
                if (store != null)
                {
                    store.Section<NavigationEditorSettings>().ParallelBake = value;
                    store.MarkChanged<NavigationEditorSettings>();
                }
            }));
        context.RegisterEditorSettingsContribution(contribution);
    }

    /// Removes the Navigation category (the plugin unloading).
    public static void Unregister(EditorContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        context.RemoveEditorSettingsContribution(Category);
    }

    /// The live toggle; the default applies when no store is wired, headless and in tests.
    public static bool ParallelBakeEnabled(EditorContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        SettingsStore? store = context.UserEditorSettings;
        if (store == null)
        {
            return true;
        }

        NavigationEditorSettings? section = store.Find<NavigationEditorSettings>();
        return (section == null) || section.ParallelBake;
    }
}
