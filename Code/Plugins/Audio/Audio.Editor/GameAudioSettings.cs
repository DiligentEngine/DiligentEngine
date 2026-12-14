using System;
using Diligent.Core.Serialization;
using Diligent.Editor.App;
using Diligent.Editor.Core;
using Diligent.Engine.Audio;

using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Editor.Audio;

/// The editor's game audio preference, a section of the per user store (the Preferences dialog's
/// Game audio category): with several Game tabs running, hear only the focused one (the default) or
/// every instance at once. It is audio's, so the Game tab names no audio type: the value goes to the
/// audio subsystem of the host the Game tabs play in when it registers and whenever it changes.
[Serialized(1)]
public sealed partial class GameAudioEditorSettings
{
    /// The Preferences category it adds.
    public const string Category = "Game audio";

    public bool HearAllInstances;

    /// The preference's value; the default when no store or section exists (headless, tests).
    public static bool HearAllRunsPreference(EditorContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        GameAudioEditorSettings? section = context.UserEditorSettings?
            .Find<GameAudioEditorSettings>();
        return (section != null) && section.HearAllInstances;
    }

    /// Registers the Game audio category into the Preferences dialog, and gives its value to the
    /// audio subsystem of the host `services` names (the one the Game tabs play in), now and on each
    /// change. `services` is borrowed and outlives the context.
    public static void Register(EditorContext context, AssetPageServicesSource services)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(services);
        Apply(services, HearAllRunsPreference(context));
        EditorSettingsContribution contribution = new EditorSettingsContribution(Category);
        contribution.Bools.Add(new EditorSettingsBoolField("Hear every Game tab",
            "With several Game tabs running, mix every instance's sound. Off (the default): only the focused tab is heard, the others run muted.",
            () => HearAllRunsPreference(context),
            value =>
            {
                SettingsStore? store = context.UserEditorSettings;
                if (store != null)
                {
                    store.Section<GameAudioEditorSettings>().HearAllInstances = value;
                    store.MarkChanged<GameAudioEditorSettings>();
                }

                Apply(services, value);
            }));
        context.RegisterEditorSettingsContribution(contribution);
    }

    private static void Apply(AssetPageServicesSource services, bool hearAll)
    {
        AssetPageServices made = services.Make();
        made.Host?.Subsystems.GetSubsystem<AudioSubsystem>()?.SetHearAllRuns(hearAll);
    }
}

/// Registers the audio editor's serializable types (the game audio preference), so a settings store
/// can rebuild them from a file.
[SerializableRegistry]
public static partial class AudioEditorSerializables
{
    /// The generated registration, and the rename: the game audio preference moved from
    /// Editor.Core, so the choice saved before the move still loads.
    public static void Register(SerializableRegistry? registry = null)
    {
        RegisterAll(registry);
        SerializableRenames.Register("Diligent.Editor.Core.GameAudioEditorSettings",
            "Diligent.Editor.Audio.GameAudioEditorSettings");
    }
}
