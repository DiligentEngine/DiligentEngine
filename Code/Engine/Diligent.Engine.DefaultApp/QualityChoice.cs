using System;
using Diligent.Core.Logging;
using Diligent.Core.Serialization;
using Diligent.Engine.Project;
using Diligent.Engine.Render;
using Diligent.Engine.Run;
using Diligent.Resource;

using SettingsStore = Diligent.Settings.Settings;

namespace Diligent.Engine.DefaultApp;

/// The player's quality choice, a section of the game's user settings: the chosen level's id.
[Serialized(1)]
public sealed partial class RenderQualityUserSettings
{
    public Guid Level;
}

/// The quality levels a game's run offers, read from the project, and the player's saved choice
/// among them. The player and the editor's Game tab both fill their run's QualityLevels here; the
/// player also keeps a choice in the user's settings, so the next run starts at it.
///
/// THE NAME. The Beef called this `QualityLevels`, and so is the run's object it fills (the Beef's
/// `RenderQualityFacade`, renamed with the facade pass). Two types of that name in one tree, one
/// holding the levels and one filling it, would read as the same thing; this one is named for what
/// it does, which is settle the choice.
public static class QualityChoice
{
    /// Fills `levels` with the project's levels, in its order, each read through `resources`; a
    /// level that does not resolve is left out, with a warning. Returns the level the game starts
    /// at: `saved` (the player's choice) when the project lists it, else the preset's or the
    /// project's (ProjectSettings.StartupQuality); nil when that one was left out or the project
    /// lists none, for the engine's own level.
    public static Guid Offer(QualityLevels levels, ProjectSettings settings,
        ResourceManager? resources, Guid saved)
    {
        ArgumentNullException.ThrowIfNull(levels);
        ArgumentNullException.ThrowIfNull(settings);

        levels.Clear();
        bool startOffered = false;
        Guid start = settings.StartupQuality(saved);
        foreach (Guid id in settings.QualityLevelIds)
        {
            RenderQualityLevel? level = resources?.Bind<RenderQualityLevel>(id).Get;
            if (level == null)
            {
                GlobalLogger.Log(LogLevel.Warning,
                    $"Quality: the quality level {id} did not resolve; it is not offered");
                continue;
            }

            levels.Add(id, level.Values.Label);
            startOffered |= id == start;
        }

        levels.CurrentId = startOffered ? start : Guid.Empty;
        return levels.CurrentId;
    }

    /// The choice kept in `user` (nil: none).
    public static Guid Saved(SettingsStore user)
    {
        ArgumentNullException.ThrowIfNull(user);

        RenderQualityUserSettings? saved = user.Find<RenderQualityUserSettings>();
        return (saved != null) ? saved.Level : Guid.Empty;
    }

    /// Keeps `level` as the choice in `user`.
    public static void Keep(SettingsStore user, Guid level)
    {
        ArgumentNullException.ThrowIfNull(user);

        user.Section<RenderQualityUserSettings>().Level = level;
        user.MarkChanged<RenderQualityUserSettings>();
    }
}
